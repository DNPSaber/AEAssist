using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>宏观过渡规划器的边评估、落点朝向解析、状态过期推演与时空安全窗检查。</summary>
public static partial class TacticalTransitionPlanner
{
    private static bool TryEvaluateMacroEdge(
        MacroTransitionWorkspace macroWs,
        TacticalInputSlot input,
        int islandCount,
        ReadOnlySpan<HazardPrimitive> hazards,
        in WalkableDomain fromDomain,
        in TraversalStateSnapshot rootTraversalState,
        in MacroNode u,
        in AffordanceSpec aff,
        byte nextIsland,
        TraversalStateMask nextMask,
        float speed,
        float safetyMargin,
        float horizonEndSec,
        out MacroNode child)
    {
        child = default;
        var hasToIsland = TryGetIslandSpec(input, islandCount, nextIsland, out var toIslandSpec);
        var toElevationY = hasToIsland
            ? toIslandSpec.ElevationY
            : (aff.HasEndY && float.IsFinite(aff.EndY) ? aff.EndY : u.ElevationY);

        var isStateDrop = IsStateDropTransition(in aff, u.StateMask, nextMask);

        if (aff.TriggerKind == AffordanceTriggerKind.DutyAction)
        {
            var slot = rootTraversalState.GetDutyAction(aff.DutyActionSlot);
            if (!slot.IsActive)
                return false;
            if (aff.DutyActionId != 0u && slot.ActionId != 0u
                && slot.ActionId != aff.DutyActionId && slot.AdjustedActionId != aff.DutyActionId)
            {
                return false;
            }

            var readyIn = slot.ReadyInSec;
            if (!float.IsFinite(readyIn))
                return false;

            var earliestTrig = MathF.Max(MathF.Max(u.TimeSec, u.TimeSec + readyIn), aff.ValidFromSec);
            var validUntil = aff.ValidUntilSec > 0f && float.IsFinite(aff.ValidUntilSec)
                ? aff.ValidUntilSec
                : earliestTrig + ((MacroTransitionWorkspace.DepartureSampleCount - 1) * MacroTransitionWorkspace.DepartureSampleStepSec);
            if (earliestTrig > validUntil + 1e-4f)
                return false;

            var dirLock = false;
            var lockRad = 0f;
            var landingXZ = aff.IsIslandTransition
                ? ResolveLandingXZ(in aff, u.PositionXZ, hasToIsland, in toIslandSpec, out dirLock, out lockRad)
                : (aff.HasLandingXZ ? aff.LandingXZ : u.PositionXZ);
            var endPosXZ = aff.IsIslandTransition ? landingXZ : u.PositionXZ;

            var lockout = MathF.Max(0f, aff.ActionLockoutSec);
            var flight = MathF.Max(0f, aff.FlightDurationSec);
            var curStateSnap = BuildStateSnapshot(u.IslandId, u.StateMask, in u.StateExpirySec, u.ElevationY);

            var foundTrig = false;
            var chosenTrig = earliestTrig;
            StateExpiryBuffer8 chosenExpiry = default;
            var sampleCount = aff.GrantedStateDurationSec > 0f || aff.IsIslandTransition
                ? MacroTransitionWorkspace.DepartureSampleCount
                : 1;

            for (var s = 0; s < sampleCount; s++)
            {
                var tTrig = earliestTrig + (s * MacroTransitionWorkspace.DepartureSampleStepSec);
                if (tTrig > validUntil + 1e-4f)
                    break;

                if (tTrig > u.TimeSec + 1e-3f
                    && !IsPointSafeWindow(hazards, u.PositionXZ, u.TimeSec, tTrig, safetyMargin, in curStateSnap))
                {
                    break;
                }

                var tDone = tTrig + MathF.Max(lockout, flight);
                if (hasToIsland && !toIslandSpec.IsWalkableAt(tDone))
                    continue;

                var candExpiry = ComputeNextExpiries(in u.StateExpirySec, in aff, u.StateMask, nextMask, tTrig);
                var nextSnap = BuildStateSnapshot(nextIsland, nextMask, in candExpiry, toElevationY);

                // 若赋予有限时长状态，确认其能覆盖后续状态条件危险或落点窗口。
                var checkHorizonEnd = aff.GrantedStateDurationSec > 0f
                    ? MathF.Max(tDone + PostLandSafetyHorizonSec, horizonEndSec)
                    : tDone + PostLandSafetyHorizonSec;
                if (aff.IsIslandTransition)
                {
                    if (!IsPointSafeWindow(hazards, landingXZ, tDone, tDone + PostLandSafetyHorizonSec, safetyMargin, in nextSnap))
                        continue;
                }
                else if (aff.GrantedStateDurationSec > 0f)
                {
                    if (!IsPointSafeWindow(hazards, landingXZ, tTrig, checkHorizonEnd, safetyMargin, in nextSnap))
                        continue;
                }

                chosenTrig = tTrig;
                chosenExpiry = candExpiry;
                foundTrig = true;
                break;
            }

            if (!foundTrig)
                return false;

            var doneSec = chosenTrig + MathF.Max(0.15f, MathF.Max(lockout, flight));
            var goalDist = input.Goal.Kind == GoalKind.None ? 0f : Vector2.Distance(endPosXZ, input.Goal.TargetPosition);
            var estCost = u.EstimatedCost + (HopBasePenalty * 0.5f) + (doneSec - u.TimeSec) + (goalDist * 0.25f);

            child = new MacroNode
            {
                IslandId = nextIsland,
                StateMask = nextMask,
                StateExpirySec = chosenExpiry,
                PositionXZ = endPosXZ,
                ElevationY = toElevationY,
                TimeSec = doneSec,
                EstimatedCost = estCost,
                ArrivePadSec = u.TimeSec,
                DepartSec = chosenTrig,
                WaitPointXZ = u.PositionXZ,
                TriggerTargetXZ = u.PositionXZ,
                LandingXZ = landingXZ,
                NeedsPreWait = chosenTrig > u.TimeSec + PreWaitEpsilonSec,
                HasFacingLock = dirLock,
                LockedFacingRad = lockRad,
                IsStateDrop = isStateDrop
            };
            return true;
        }

        // WalkInZone 或 InteractActor。
        var triggerCenter = aff.TriggerXZ;
        var triggerRadius = MathF.Max(0.5f, aff.TriggerRadiusYalms);
        var distToCenter = Vector2.Distance(u.PositionXZ, triggerCenter);
        Vector2 triggerTargetXZ;
        if (distToCenter <= triggerRadius * 0.85f)
        {
            triggerTargetXZ = u.PositionXZ;
        }
        else if (aff.TriggerKind == AffordanceTriggerKind.InteractActor && triggerRadius > 1.0f)
        {
            var dirFromTarget = (u.PositionXZ - triggerCenter) / distToCenter;
            triggerTargetXZ = fromDomain.ClampWalkable(triggerCenter + (dirFromTarget * (triggerRadius * 0.65f)), u.TimeSec);
        }
        else
        {
            triggerTargetXZ = fromDomain.ClampWalkable(triggerCenter, u.TimeSec);
        }

        var walkDist = Vector2.Distance(u.PositionXZ, triggerTargetXZ);
        var walkSec = walkDist / speed;
        var arrivePadSec = u.TimeSec + walkSec;
        var earliestDepart = MathF.Max(arrivePadSec, aff.ValidFromSec);
        var edgeValidUntil = aff.ValidUntilSec > 0f && float.IsFinite(aff.ValidUntilSec)
            ? aff.ValidUntilSec
            : earliestDepart + ((MacroTransitionWorkspace.DepartureSampleCount - 1) * MacroTransitionWorkspace.DepartureSampleStepSec);
        if (earliestDepart > edgeValidUntil + 1e-4f)
            return false;

        var needsFacingLock = false;
        var lockedFacingRad = 0f;
        var resolvedLandingXZ = aff.IsIslandTransition
            ? ResolveLandingXZ(in aff, triggerTargetXZ, hasToIsland, in toIslandSpec, out needsFacingLock, out lockedFacingRad)
            : triggerTargetXZ;

        // 计算如需等待时的安全候机点（对 WalkInZone 站在触发圈外侧，防止提前误触弹跳垫/状态圈）。
        var waitPointXZ = triggerTargetXZ;
        if (aff.TriggerKind == AffordanceTriggerKind.WalkInZone)
        {
            var awayVec = u.PositionXZ - triggerCenter;
            var awayLen = awayVec.Length();
            var awayDir = awayLen > 1e-4f ? awayVec / awayLen : new Vector2(-1f, 0f);
            var candidateWait = fromDomain.ClampWalkable(triggerCenter + (awayDir * (triggerRadius + MinStepInMarginYalms)), u.TimeSec);
            if (Vector2.Distance(candidateWait, triggerCenter) > triggerRadius * 0.9f)
                waitPointXZ = candidateWait;
        }

        var curSnap = BuildStateSnapshot(u.IslandId, u.StateMask, in u.StateExpirySec, u.ElevationY);
        var flightSec = aff.IsIslandTransition ? MathF.Max(0.15f, aff.FlightDurationSec) : 0f;
        var lockoutSec = MathF.Max(0f, aff.ActionLockoutSec);
        var useOffsetScan = aff.IsIslandTransition || aff.GrantedStateDurationSec > 0f;
        var maxSamples = useOffsetScan ? MacroTransitionWorkspace.DepartureSampleCount : 1;

        var foundDep = false;
        var chosenDep = earliestDepart;
        StateExpiryBuffer8 chosenNextExp = default;

        for (var s = 0; s < maxSamples; s++)
        {
            var tDep = earliestDepart + (s * MacroTransitionWorkspace.DepartureSampleStepSec);
            if (tDep > edgeValidUntil + 1e-4f)
                break;

            var needsWaitHere = tDep > arrivePadSec + PreWaitEpsilonSec;
            var holdPt = needsWaitHere ? waitPointXZ : triggerTargetXZ;
            var holdStart = needsWaitHere
                ? u.TimeSec + (Vector2.Distance(u.PositionXZ, waitPointXZ) / speed)
                : arrivePadSec;

            // 检查等待期间候机点是否安全（以及起点岛屿未塌陷）。
            if (TryGetIslandSpec(input, islandCount, u.IslandId, out var fromIsl) && !fromIsl.IsWalkableAt(tDep))
                break;
            if (needsWaitHere && !IsPointSafeWindow(hazards, holdPt, holdStart, tDep, safetyMargin, in curSnap))
                break;
            if (!needsWaitHere && !IsPointSafeWindow(hazards, triggerTargetXZ, arrivePadSec, tDep + 0.05f, safetyMargin, in curSnap))
                continue;

            var tLand = tDep + MathF.Max(flightSec, lockoutSec);
            if (hasToIsland && !toIslandSpec.IsWalkableAt(tLand))
                continue;

            var candExp = ComputeNextExpiries(in u.StateExpirySec, in aff, u.StateMask, nextMask, tDep);
            var nextSnap = BuildStateSnapshot(nextIsland, nextMask, in candExp, toElevationY);

            if (aff.IsIslandTransition)
            {
                if (!IsPointSafeWindow(hazards, resolvedLandingXZ, tLand, tLand + PostLandSafetyHorizonSec, safetyMargin, in nextSnap))
                    continue;
            }
            else if (aff.GrantedStateDurationSec > 0f)
            {
                var checkEnd = MathF.Max(tLand + PostLandSafetyHorizonSec, horizonEndSec);
                if (!IsPointSafeWindow(hazards, resolvedLandingXZ, tDep, checkEnd, safetyMargin, in nextSnap))
                    continue;
            }

            chosenDep = tDep;
            chosenNextExp = candExp;
            foundDep = true;
            break;
        }

        if (!foundDep)
            return false;

        var finishSec = chosenDep + MathF.Max(0.10f, MathF.Max(flightSec, lockoutSec));
        var goalPenalty = input.Goal.Kind == GoalKind.None ? 0f : Vector2.Distance(resolvedLandingXZ, input.Goal.TargetPosition) * 0.25f;
        var totalCost = u.EstimatedCost + HopBasePenalty + walkDist + ((finishSec - u.TimeSec) * 1.5f) + goalPenalty;

        child = new MacroNode
        {
            IslandId = nextIsland,
            StateMask = nextMask,
            StateExpirySec = chosenNextExp,
            PositionXZ = resolvedLandingXZ,
            ElevationY = toElevationY,
            TimeSec = finishSec,
            EstimatedCost = totalCost,
            ArrivePadSec = arrivePadSec,
            DepartSec = chosenDep,
            WaitPointXZ = waitPointXZ,
            TriggerTargetXZ = triggerTargetXZ,
            LandingXZ = resolvedLandingXZ,
            NeedsPreWait = chosenDep > arrivePadSec + PreWaitEpsilonSec,
            HasFacingLock = needsFacingLock,
            LockedFacingRad = lockedFacingRad,
            IsStateDrop = isStateDrop
        };
        return true;
    }

    private static Vector2 ResolveLandingXZ(
        in AffordanceSpec aff,
        Vector2 triggerPt,
        bool hasToIsland,
        in PlatformIslandSpec toIsland,
        out bool needsFacingLock,
        out float lockedFacingRad)
    {
        needsFacingLock = false;
        lockedFacingRad = 0f;

        switch (aff.LaunchMode)
        {
            case AffordanceLaunchMode.FacingDirectional:
            case AffordanceLaunchMode.RadialFromCenter:
            {
                needsFacingLock = true;
                var refOrigin = aff.LaunchMode == AffordanceLaunchMode.RadialFromCenter ? aff.TriggerXZ : triggerPt;
                var aimTarget = aff.HasLandingXZ
                    ? aff.LandingXZ
                    : (hasToIsland ? toIsland.Bounds.CenterXZ : refOrigin + new Vector2(0f, 1f));
                var delta = aimTarget - refOrigin;
                var len = delta.Length();
                var dir = len > 1e-4f ? delta / len : new Vector2(0f, 1f);
                lockedFacingRad = MathF.Atan2(dir.X, dir.Y);
                if (aff.HasLandingXZ)
                    return aff.LandingXZ;
                var dist = aff.LaunchDistanceYalms > 0.1f ? aff.LaunchDistanceYalms : len;
                return refOrigin + (dir * dist);
            }
            default:
                return aff.HasLandingXZ
                    ? aff.LandingXZ
                    : (hasToIsland ? toIsland.Bounds.CenterXZ : triggerPt);
        }
    }

    private static TrajectoryMoveMode ResolveTransitionMoveMode(in AffordanceSpec aff)
    {
        if (aff.IsPortal)
            return TrajectoryMoveMode.Portal;
        if (aff.LaunchMode != AffordanceLaunchMode.None)
            return TrajectoryMoveMode.JumpPad;
        return aff.TriggerKind switch
        {
            AffordanceTriggerKind.InteractActor => TrajectoryMoveMode.Interact,
            AffordanceTriggerKind.DutyAction => TrajectoryMoveMode.DutyAction,
            _ => TrajectoryMoveMode.StateZone
        };
    }

    private static TrajectoryActionMeta BuildActionMeta(
        in AffordanceSpec aff,
        byte fromIslandId,
        byte toIslandId,
        TraversalStateMask beforeMask,
        TraversalStateMask afterMask,
        float earliestTriggerSec) =>
        new()
        {
            Tag = ResolveActionTag(in aff, beforeMask, afterMask),
            AffordanceId = aff.Id,
            TargetEntityId = aff.TargetEntityId,
            TargetDataId = aff.TargetDataId,
            DutyActionSlot = aff.DutyActionSlot,
            DutyActionId = aff.DutyActionId,
            FromIslandId = fromIslandId,
            ToIslandId = toIslandId,
            ExpectedStateAfter = afterMask,
            StateOp = aff.StateOp,
            TriggerRadiusYalms = aff.TriggerRadiusYalms,
            EarliestTriggerSec = earliestTriggerSec,
            FlightDurationSec = aff.FlightDurationSec,
            ActionLockoutSec = aff.ActionLockoutSec
        };

    internal static TraversalActionTag ResolveActionTag(
        in AffordanceSpec aff,
        TraversalStateMask beforeMask,
        TraversalStateMask afterMask)
    {
        if (aff.IsPortal)
            return TraversalActionTag.Portal;
        if (aff.LaunchMode != AffordanceLaunchMode.None)
            return TraversalActionTag.Jump;
        if (aff.TriggerKind == AffordanceTriggerKind.InteractActor)
            return TraversalActionTag.Interact;

        var gained = afterMask & ~beforeMask;
        var lost = beforeMask & ~afterMask;
        if ((gained & TraversalStateMask.Levitating) != 0)
            return TraversalActionTag.EnterLevitate;
        if ((lost & TraversalStateMask.Levitating) != 0)
            return TraversalActionTag.ExitLevitate;
        if ((gained & TraversalStateMask.Submerged) != 0)
            return TraversalActionTag.EnterSubmerge;
        if ((lost & TraversalStateMask.Submerged) != 0)
            return TraversalActionTag.ExitSubmerge;

        if (aff.StateOp == AffordanceStateOp.Set)
        {
            if ((aff.StateDeltaMask & TraversalStateMask.Levitating) != 0)
                return TraversalActionTag.EnterLevitate;
            if ((aff.StateDeltaMask & TraversalStateMask.Submerged) != 0)
                return TraversalActionTag.EnterSubmerge;
        }
        else if (aff.StateOp == AffordanceStateOp.Clear)
        {
            if ((aff.StateDeltaMask & TraversalStateMask.Levitating) != 0)
                return TraversalActionTag.ExitLevitate;
            if ((aff.StateDeltaMask & TraversalStateMask.Submerged) != 0)
                return TraversalActionTag.ExitSubmerge;
        }

        return aff.TriggerKind == AffordanceTriggerKind.DutyAction
            ? TraversalActionTag.DutyAction
            : TraversalActionTag.None;
    }

    private static bool IsStateDropTransition(in AffordanceSpec aff, TraversalStateMask beforeMask, TraversalStateMask afterMask)
    {
        if (aff.StateOp == AffordanceStateOp.Clear && (beforeMask & aff.StateDeltaMask) != 0)
            return true;
        if (aff.StateOp == AffordanceStateOp.Toggle
            && (beforeMask & aff.StateDeltaMask) != 0
            && (afterMask & aff.StateDeltaMask) == 0)
        {
            return true;
        }
        return false;
    }

    private static StateExpiryBuffer8 ComputeNextExpiries(
        in StateExpiryBuffer8 prev,
        in AffordanceSpec aff,
        TraversalStateMask prevMask,
        TraversalStateMask nextMask,
        float triggerSec)
    {
        var next = prev;
        var delta = (byte)aff.StateDeltaMask;
        if (delta == 0 || aff.StateOp == AffordanceStateOp.None)
            return next;

        var newExpiry = aff.GrantedStateDurationSec > 0f && float.IsFinite(aff.GrantedStateDurationSec)
            ? triggerSec + aff.GrantedStateDurationSec
            : 0f;

        for (var bit = 0; bit < 8; bit++)
        {
            var bitMask = (byte)(1 << bit);
            if ((delta & bitMask) == 0)
                continue;

            var nowActive = ((byte)nextMask & bitMask) != 0;
            if (!nowActive)
            {
                next[bit] = 0f;
            }
            else if (aff.StateOp == AffordanceStateOp.Set || ((byte)prevMask & bitMask) == 0)
            {
                next[bit] = newExpiry;
            }
        }
        return next;
    }

    private static bool HasFiniteExpiringBit(TraversalStateMask mask, in StateExpiryBuffer8 expiries, float horizonEndSec)
    {
        var bits = (byte)mask;
        for (var bit = 0; bit < 8; bit++)
        {
            if ((bits & (1 << bit)) == 0)
                continue;
            var exp = expiries[bit];
            if (exp > 0f && float.IsFinite(exp) && exp < horizonEndSec)
                return true;
        }
        return false;
    }

    private static bool IsAffordanceIslandCompatible(in AffordanceSpec aff, byte curIslandId, int islandCount)
    {
        if (aff.FromIslandId == HazardStateCondition.AnyIsland || curIslandId == HazardStateCondition.AnyIsland)
            return true;
        if (islandCount == 0 && aff.TriggerKind == AffordanceTriggerKind.DutyAction && !aff.IsIslandTransition)
            return true;
        return aff.FromIslandId == curIslandId;
    }

    private static WalkableDomain ResolveIslandDomain(
        MacroTransitionWorkspace macroWs,
        TacticalInputSlot input,
        int islandCount,
        byte islandId)
    {
        if (islandId != HazardStateCondition.AnyIsland)
        {
            for (var i = 0; i < islandCount; i++)
            {
                if (input.PlatformIslands[i].IslandId == islandId && macroWs.IslandBoundsValid[i])
                    return WalkableDomain.FromArena(macroWs.IslandBoundsCache[i]);
            }
        }
        var fallbackLearned = input.ArenaSummary.LearnedDeathwall;
        return !fallbackLearned.IsUnbounded
            ? new WalkableDomain(input.ArenaSummary.Arena, null, null, fallbackLearned)
            : WalkableDomain.FromArena(input.ArenaSummary.Arena);
    }

    private static bool TryGetIslandSpec(TacticalInputSlot input, int islandCount, byte islandId, out PlatformIslandSpec spec)
    {
        for (var i = 0; i < islandCount; i++)
        {
            if (input.PlatformIslands[i].IslandId == islandId)
            {
                spec = input.PlatformIslands[i];
                return true;
            }
        }
        spec = default;
        return false;
    }

    private static float ResolveStartY(TacticalInputSlot input, int islandCount, in AffordanceSpec aff, byte fromIslandId, float fallbackY)
    {
        if (aff.HasStartY && float.IsFinite(aff.StartY))
            return aff.StartY;
        if (TryGetIslandSpec(input, islandCount, fromIslandId, out var isl))
            return isl.ElevationY;
        return islandCount > 0 ? fallbackY : float.NaN;
    }

    private static float ResolveEndY(TacticalInputSlot input, int islandCount, in AffordanceSpec aff, byte toIslandId, float fallbackY)
    {
        if (aff.HasEndY && float.IsFinite(aff.EndY))
            return aff.EndY;
        if (TryGetIslandSpec(input, islandCount, toIslandId, out var isl))
            return isl.ElevationY;
        return islandCount > 0 ? fallbackY : float.NaN;
    }

    private static TraversalStateSnapshot BuildStateSnapshot(
        byte islandId,
        TraversalStateMask activeMask,
        in StateExpiryBuffer8 expiries,
        float elevationY)
    {
        var snap = new TraversalStateSnapshot
        {
            ActiveMask = activeMask,
            CurrentIslandId = islandId,
            ElevationY = elevationY
        };
        snap.SetStateExpiryBuffer(in expiries);
        return snap;
    }

    private static bool IsPointSafeWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 point,
        float fromSec,
        float toSec,
        float safetyMargin,
        in TraversalStateSnapshot state)
    {
        var end = MathF.Max(fromSec, toSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!HybridAvoidanceSolver.TryFilterHazardForState(in hazards[i], fromSec, in state, out var h))
                continue;
            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(end, h.EndSec);
            if (winEnd < winStart)
                continue;

            if (!HazardSweep.IsPointSafeAcross(in h, point, winStart, winEnd, safetyMargin, safetyMargin))
                return false;
        }
        return true;
    }
}
