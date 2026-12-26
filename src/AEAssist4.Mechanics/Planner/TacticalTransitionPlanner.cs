using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>宏观状态/多岛图节点（值类型，预分配于 <see cref="MacroTransitionWorkspace"/>）。</summary>
internal struct MacroNode
{
    public byte IslandId;
    public TraversalStateMask StateMask;
    public StateExpiryBuffer8 StateExpirySec;
    public Vector2 PositionXZ;
    public float ElevationY;
    public float TimeSec;
    public float EstimatedCost;
    public sbyte ParentNodeIndex;
    public sbyte AffordanceIndex;
    public byte HopDepth;
    public uint ConsumedAffordanceMask;
    public float ArrivePadSec;
    public float DepartSec;
    public Vector2 WaitPointXZ;
    public Vector2 TriggerTargetXZ;
    public Vector2 LandingXZ;
    public bool NeedsPreWait;
    public bool HasFacingLock;
    public float LockedFacingRad;
    public bool IsStateDrop;
}

/// <summary>
/// 宏观过渡规划器预分配工作区（总占用 &lt; 8 KB，稳态热路径零堆分配）。
/// </summary>
public sealed class MacroTransitionWorkspace
{
    /// <summary>最大宏观搜索节点数。</summary>
    public const int MaxMacroNodes = 64;
    /// <summary>最大多跳深度。</summary>
    public const int MaxMacroHops = 3;
    /// <summary>最多执行微层验证的候选方案数。</summary>
    public const int MaxVerifiedCandidates = 3;
    /// <summary>离地/触发时机离散采样数（0.25s 步长覆盖 4.0s）。</summary>
    public const int DepartureSampleCount = 16;
    /// <summary>离散采样步长（秒）。</summary>
    public const float DepartureSampleStepSec = 0.25f;

    internal readonly MacroNode[] Nodes = new MacroNode[MaxMacroNodes];
    internal readonly int[] CandidateIndices = new int[MaxMacroNodes];
    internal readonly int[] ChainBuffer = new int[MaxMacroHops + 1];
    internal readonly ArenaBounds[] IslandBoundsCache = new ArenaBounds[TacticalInputSlot.MaxPlatformIslands];
    internal readonly bool[] IslandBoundsValid = new bool[TacticalInputSlot.MaxPlatformIslands];
    internal readonly TrajectorySegment[] ScratchSegments = new TrajectorySegment[CommittedTrajectoryPlan.MaxSegments];
    internal readonly TrajectorySegment[] BestSegments = new TrajectorySegment[CommittedTrajectoryPlan.MaxSegments];
    internal int NodeCount;
    internal int CandidateCount;
    internal int BestSegmentCount;
}

/// <summary>
/// 分层两级非平面过渡与状态切换规划器：
/// 在宏观图上搜索最多 3 跳的 <see cref="AffordanceSpec"/> 组合（弹跳垫、传送门、交互物、状态区域、副本特殊技能），
/// 对前 K &lt;= 3 个最优候选在隔离岛屿/状态作用域下调用 <see cref="HybridAvoidanceSolver"/> 微层校验并拼接轨迹。
/// </summary>
public static class TacticalTransitionPlanner
{
    private const float MinStepInMarginYalms = 0.45f;
    private const float PreWaitEpsilonSec = 0.05f;
    private const float PostLandSafetyHorizonSec = 0.60f;
    private const float HopBasePenalty = 4.0f;

    /// <summary>解析玩家当前所属平台岛屿 ID 与对应可行走域（按高度与 XZ 边界就近消歧垂直叠置岛屿；可复用 <paramref name="cacheWs"/> 避免多边形重复分配）。</summary>
    public static byte ResolveCurrentIsland(
        TacticalInputSlot input,
        Vector2 positionXZ,
        out WalkableDomain domain,
        out float elevationY,
        out bool hasIslandSpec,
        out PlatformIslandSpec matchedIsland,
        MacroTransitionWorkspace? cacheWs = null)
    {
        var islandCount = Math.Clamp(input.PlatformIslandCount, 0, TacticalInputSlot.MaxPlatformIslands);
        elevationY = input.TraversalState.ElevationY;
        hasIslandSpec = false;
        matchedIsland = default;

        if (islandCount == 0)
        {
            var corridor = input.ArenaSummary.HasCorridorPatch && input.CorridorPatch.HasAnchor ? input.CorridorPatch : null;
            var floorGrid = input.ArenaSummary.HasFloorGrid && input.FloorGrid.HasData ? input.FloorGrid : null;
            var learned = input.ArenaSummary.LearnedDeathwall;
            domain = corridor is not null || floorGrid is not null || !learned.IsUnbounded
                ? new WalkableDomain(input.ArenaSummary.Arena, corridor, floorGrid, learned)
                : WalkableDomain.FromArena(input.ArenaSummary.Arena);
            return input.TraversalState.CurrentIslandId;
        }

        if (cacheWs is not null)
        {
            for (var i = 0; i < islandCount; i++)
            {
                cacheWs.IslandBoundsCache[i] = input.PlatformIslands[i].Bounds.ToArenaBounds();
                cacheWs.IslandBoundsValid[i] = true;
            }
            for (var i = islandCount; i < TacticalInputSlot.MaxPlatformIslands; i++)
                cacheWs.IslandBoundsValid[i] = false;
        }

        if (input.TraversalState.HasExplicitIsland)
        {
            var explicitId = input.TraversalState.CurrentIslandId;
            for (var i = 0; i < islandCount; i++)
            {
                ref readonly var isl = ref input.PlatformIslands[i];
                if (isl.IslandId == explicitId)
                {
                    matchedIsland = isl;
                    hasIslandSpec = true;
                    elevationY = isl.ElevationY;
                    domain = WalkableDomain.FromArena(cacheWs is not null ? cacheWs.IslandBoundsCache[i] : isl.Bounds.ToArenaBounds());
                    return explicitId;
                }
            }
        }

        var bestIdx = -1;
        var bestScore = float.PositiveInfinity;
        for (var i = 0; i < islandCount; i++)
        {
            ref readonly var isl = ref input.PlatformIslands[i];
            var dy = MathF.Abs(elevationY - isl.ElevationY);
            if (dy > isl.EffectiveElevationToleranceY)
                continue;

            var bounds = cacheWs is not null ? cacheWs.IslandBoundsCache[i] : isl.Bounds.ToArenaBounds();
            var sdf = bounds.SignedDistanceInside(positionXZ, applyPlayerInset: false);
            var insideBonus = sdf >= 0f ? 0f : 50f - sdf;
            var walkablePenalty = isl.IsWalkableNow ? 0f : 25f;
            var score = insideBonus + walkablePenalty + (dy * 4f);
            if (score < bestScore)
            {
                bestScore = score;
                bestIdx = i;
            }
        }

        if (bestIdx < 0)
        {
            for (var i = 0; i < islandCount; i++)
            {
                ref readonly var isl = ref input.PlatformIslands[i];
                var bounds = cacheWs is not null ? cacheWs.IslandBoundsCache[i] : isl.Bounds.ToArenaBounds();
                var sdf = bounds.SignedDistanceInside(positionXZ, applyPlayerInset: false);
                var dy = MathF.Abs(elevationY - isl.ElevationY);
                var score = (sdf >= 0f ? 0f : -sdf) + (dy * 10f);
                if (score < bestScore)
                {
                    bestScore = score;
                    bestIdx = i;
                }
            }
        }

        if (bestIdx >= 0)
        {
            matchedIsland = input.PlatformIslands[bestIdx];
            hasIslandSpec = true;
            elevationY = matchedIsland.ElevationY;
            domain = WalkableDomain.FromArena(cacheWs is not null ? cacheWs.IslandBoundsCache[bestIdx] : matchedIsland.Bounds.ToArenaBounds());
            return matchedIsland.IslandId;
        }

        var fallbackLearned = input.ArenaSummary.LearnedDeathwall;
        domain = !fallbackLearned.IsUnbounded
            ? new WalkableDomain(input.ArenaSummary.Arena, null, null, fallbackLearned)
            : WalkableDomain.FromArena(input.ArenaSummary.Arena);
        return HazardStateCondition.AnyIsland;
    }

    /// <summary>检测是否存在因有限时长免疫状态将在危险结束前过期而触发的威胁。</summary>
    public static bool HasExpiringImmunityThreat(
        ReadOnlySpan<HazardPrimitive> hazards,
        byte currentIslandId,
        in TraversalStateSnapshot state,
        float nowSec,
        float horizonEndSec)
    {
        if (state.ActiveMask == TraversalStateMask.None)
            return false;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.DangerWeight <= 0f || h.EndSec <= nowSec || h.StartSec > horizonEndSec)
                continue;
            if (!h.StateCondition.MatchesIsland(currentIslandId))
                continue;
            if (h.StateCondition.ImmuneWhenAny == TraversalStateMask.None)
                continue;

            var matching = (byte)(state.ActiveMask & h.StateCondition.ImmuneWhenAny);
            if (matching == 0)
                continue;

            var infinite = false;
            var maxExpiry = 0f;
            for (var bit = 0; bit < 8; bit++)
            {
                if ((matching & (1 << bit)) == 0)
                    continue;
                var exp = state.GetStateExpirySec(bit);
                if (exp <= 0f || !float.IsFinite(exp))
                {
                    infinite = true;
                    break;
                }
                if (exp > maxExpiry)
                    maxExpiry = exp;
            }

            if (!infinite && maxExpiry < h.EndSec)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 执行分层两级宏观过渡搜索与微层轨迹拼接。
    /// 若找到可行方案，将完整分段写入 <paramref name="output"/> 并返回 true；否则返回 false（保留外层原微层结果）。
    /// </summary>
    public static bool TryPlan(
        MacroTransitionWorkspace macroWs,
        HybridAvoidanceSolver microSolver,
        SolverWorkspace microWs,
        TacticalInputSlot input,
        ReadOnlySpan<HazardPrimitive> hazards,
        in SolverPlayerState basePlayer,
        byte currentIslandId,
        float currentElevationY,
        float startSec,
        CommittedTrajectoryPlan output,
        ref SolveCancellationToken cancel)
    {
        var affCount = Math.Clamp(input.AffordanceCount, 0, TacticalInputSlot.MaxAffordances);
        if (affCount == 0 || cancel.IsCancellationRequested)
            return false;

        var islandCount = Math.Clamp(input.PlatformIslandCount, 0, TacticalInputSlot.MaxPlatformIslands);
        for (var i = 0; i < islandCount; i++)
        {
            macroWs.IslandBoundsCache[i] = input.PlatformIslands[i].Bounds.ToArenaBounds();
            macroWs.IslandBoundsValid[i] = true;
        }
        for (var i = islandCount; i < TacticalInputSlot.MaxPlatformIslands; i++)
            macroWs.IslandBoundsValid[i] = false;

        var speed = basePlayer.MoveSpeedYalmsPerSec > 0.1f ? basePlayer.MoveSpeedYalmsPerSec : input.SolverConfig.DefaultPlayerSpeedYalmsPerSec;
        if (speed <= 0.1f)
            speed = 6.0f;

        var safetyMargin = input.SolverConfig.SafetyMarginYalms;
        var horizonSec = MathF.Max(input.SolverConfig.L0HorizonSafeSec, 6.0f);
        var horizonEndSec = startSec + horizonSec;

        macroWs.NodeCount = 1;
        macroWs.CandidateCount = 0;
        macroWs.BestSegmentCount = 0;

        macroWs.Nodes[0] = new MacroNode
        {
            IslandId = currentIslandId,
            StateMask = basePlayer.TraversalState.ActiveMask,
            StateExpirySec = basePlayer.TraversalState.StateExpiryBuffer,
            PositionXZ = basePlayer.Position,
            ElevationY = currentElevationY,
            TimeSec = startSec,
            EstimatedCost = 0f,
            ParentNodeIndex = -1,
            AffordanceIndex = -1,
            HopDepth = 0,
            ConsumedAffordanceMask = 0u
        };

        // 1. 广度优先展开宏观过渡图（最多 3 跳，最多 64 节点）。
        for (var expandIdx = 0; expandIdx < macroWs.NodeCount; expandIdx++)
        {
            if (cancel.IsCancellationRequested)
                return false;

            var u = macroWs.Nodes[expandIdx];
            if (u.HopDepth >= MacroTransitionWorkspace.MaxMacroHops)
                continue;

            var fromDomain = ResolveIslandDomain(macroWs, input, islandCount, u.IslandId);

            for (var aIdx = 0; aIdx < affCount; aIdx++)
            {
                if (macroWs.NodeCount >= MacroTransitionWorkspace.MaxMacroNodes)
                    break;

                ref readonly var aff = ref input.Affordances[aIdx];
                if ((aff.IsOneShotConsumable || aff.ForceExecute) && (u.ConsumedAffordanceMask & (1u << aIdx)) != 0u)
                    continue;

                if (!IsAffordanceIslandCompatible(in aff, u.IslandId, islandCount))
                    continue;

                if (aff.RequiredEntryStateMask != TraversalStateMask.None
                    && (u.StateMask & aff.RequiredEntryStateMask) != aff.RequiredEntryStateMask)
                {
                    continue;
                }

                var nextMask = aff.ApplyStateOp(u.StateMask);
                var nextIsland = aff.IsIslandTransition ? aff.ToIslandId : u.IslandId;

                // 若既不跨岛又不改变状态，仅当该交互物能刷新即将过期的有限状态时允许扩展。
                var refreshesExpiringBuff = aff.StateOp == AffordanceStateOp.Set
                    && aff.GrantedStateDurationSec > 0f
                    && HasFiniteExpiringBit(u.StateMask & aff.StateDeltaMask, in u.StateExpirySec, horizonEndSec);
                if (!aff.ForceExecute && nextIsland == u.IslandId && nextMask == u.StateMask && !refreshesExpiringBuff)
                    continue;

                if (nextIsland != HazardStateCondition.AnyIsland
                    && TryGetIslandSpec(input, islandCount, nextIsland, out var toIslandSpec)
                    && (!toIslandSpec.IsWalkableNow || !toIslandSpec.IsWalkableAt(startSec)))
                {
                    continue;
                }

                var rootTraversal = basePlayer.TraversalState;
                if (!TryEvaluateMacroEdge(
                    macroWs, input, islandCount, hazards, in fromDomain, in rootTraversal,
                    in u, in aff, nextIsland, nextMask, speed, safetyMargin, horizonEndSec,
                    out var child))
                {
                    continue;
                }

                child.ParentNodeIndex = (sbyte)expandIdx;
                child.AffordanceIndex = (sbyte)aIdx;
                child.HopDepth = (byte)(u.HopDepth + 1);
                child.ConsumedAffordanceMask = (aff.IsOneShotConsumable || aff.ForceExecute)
                    ? u.ConsumedAffordanceMask | (1u << aIdx)
                    : u.ConsumedAffordanceMask;

                var childIdx = macroWs.NodeCount++;
                macroWs.Nodes[childIdx] = child;

                var startIslandCollapsing = currentIslandId != HazardStateCondition.AnyIsland
                    && TryGetIslandSpec(input, islandCount, currentIslandId, out var startIslSpec)
                    && (!startIslSpec.IsWalkableNow || !startIslSpec.IsWalkableAt(startSec + MathF.Max(input.SolverConfig.L0HorizonSafeSec, 2.0f)));
                var goalOk = input.Goal.IsStateAndIslandSatisfied(child.IslandId, child.StateMask);
                if (goalOk && startIslandCollapsing && input.Goal.Kind == GoalKind.None
                    && TryGetIslandSpec(input, islandCount, child.IslandId, out var endIslSpec)
                    && !endIslSpec.IsWalkableAt(horizonEndSec))
                {
                    goalOk = false;
                }
                if (goalOk)
                {
                    macroWs.CandidateIndices[macroWs.CandidateCount++] = childIdx;
                }
            }
        }

        if (macroWs.CandidateCount == 0)
            return false;

        // 2. 按估算代价就地插入排序，取前 K <= 3 候选执行微层校验与轨迹拼接。
        for (var i = 1; i < macroWs.CandidateCount; i++)
        {
            var keyIdx = macroWs.CandidateIndices[i];
            var keyCost = macroWs.Nodes[keyIdx].EstimatedCost;
            var j = i - 1;
            while (j >= 0 && macroWs.Nodes[macroWs.CandidateIndices[j]].EstimatedCost > keyCost)
            {
                macroWs.CandidateIndices[j + 1] = macroWs.CandidateIndices[j];
                j--;
            }
            macroWs.CandidateIndices[j + 1] = keyIdx;
        }

        var bestFound = false;
        var bestVerifiedCost = float.PositiveInfinity;
        var bestFinalRes = default(SolverResult);
        var bestFinalTarget = basePlayer.Position;
        var bestNeedsWalkBeforeOrAfter = false;
        var verifiedCount = 0;

        for (var c = 0; c < macroWs.CandidateCount && verifiedCount < MacroTransitionWorkspace.MaxVerifiedCandidates; c++)
        {
            if (cancel.IsCancellationRequested)
                return false;

            var leafIdx = macroWs.CandidateIndices[c];
            if (TryVerifyAndStitchCandidate(
                macroWs, microSolver, microWs, input, islandCount, hazards, in basePlayer,
                leafIdx, startSec, speed,
                out var segCount, out var verifiedCost, out var finalRes, out var finalTarget, out var anyWalkMove))
            {
                verifiedCount++;
                if (verifiedCost < bestVerifiedCost)
                {
                    bestFound = true;
                    bestVerifiedCost = verifiedCost;
                    bestFinalRes = finalRes;
                    bestFinalTarget = finalTarget;
                    bestNeedsWalkBeforeOrAfter = anyWalkMove;
                    macroWs.BestSegmentCount = segCount;
                    Array.Copy(macroWs.ScratchSegments, macroWs.BestSegments, segCount);
                }
            }
        }

        if (!bestFound || macroWs.BestSegmentCount <= 0)
            return false;

        // 3. 将最优微层校验轨迹写入 CommittedTrajectoryPlan。
        var totalSegs = Math.Min(macroWs.BestSegmentCount, CommittedTrajectoryPlan.MaxSegments);
        Array.Copy(macroWs.BestSegments, output.Segments, totalSegs);
        output.Segments[totalSegs - 1] = output.Segments[totalSegs - 1] with
        {
            Flags = output.Segments[totalSegs - 1].Flags | TrajectorySegmentFlags.IsTerminalOfStage
        };
        output.SegmentCount = totalSegs;

        output.HasActiveTransitionAction = false;
        output.ActiveTransitionSegment = default;
        var firstWalkTarget = basePlayer.Position;
        var hasWalkSegment = false;
        var totalPathLen = 0f;
        var hasWait = false;
        var waitPt = basePlayer.Position;
        var waitDur = 0f;

        for (var i = 0; i < totalSegs; i++)
        {
            ref readonly var seg = ref output.Segments[i];
            if (!output.HasActiveTransitionAction && seg.IsTransitionAction)
            {
                output.HasActiveTransitionAction = true;
                output.ActiveTransitionSegment = seg;
            }
            if (seg.MoveMode == TrajectoryMoveMode.Run)
            {
                var segDist = Vector2.Distance(seg.StartXZ, seg.EndXZ);
                totalPathLen += segDist;
                if (!hasWalkSegment && segDist > 1e-3f)
                {
                    hasWalkSegment = true;
                    firstWalkTarget = seg.EndXZ;
                }
            }
            else if (seg.MoveMode == TrajectoryMoveMode.Wait && !hasWait)
            {
                hasWait = true;
                waitPt = seg.StartXZ;
                waitDur = MathF.Max(0f, seg.DepartAtSec - seg.ArriveAtSec);
            }
        }

        var planNeedsMove = bestNeedsWalkBeforeOrAfter || hasWalkSegment;
        output.Tier = hasWalkSegment ? SolveTier.L2AnalyticRefined : SolveTier.L0Analytic;
        output.PlanNeedsMove = planNeedsMove;
        output.NeedsMove = planNeedsMove;
        output.MovePermittedNow = planNeedsMove;
        output.TargetPointXZ = bestFinalTarget;
        output.NextWaypointXZ = hasWalkSegment ? firstWalkTarget : basePlayer.Position;
        output.PathLengthYalms = totalPathLen;
        output.EstimatedTravelSec = speed > 0.1f ? totalPathLen / speed : 0f;
        output.RequiredMoveDistanceYalms = totalPathLen;
        output.HasSippWait = hasWait;
        output.WaitPointXZ = waitPt;
        output.WaitDurationSec = waitDur;
        output.TargetMinHazardSdf = bestFinalRes.TargetMinHazardSdf;
        output.WantSprint = bestFinalRes.WantSprint;
        output.WantAntiKnockback = bestFinalRes.WantAntiKnockback;
        output.MustInterruptCast = false;
        output.CommitAtSec = startSec;
        output.SolvedAtSec = input.NowSec;
        output.IsValid = true;
        return true;
    }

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

    private static bool TryVerifyAndStitchCandidate(
        MacroTransitionWorkspace macroWs,
        HybridAvoidanceSolver microSolver,
        SolverWorkspace microWs,
        TacticalInputSlot input,
        int islandCount,
        ReadOnlySpan<HazardPrimitive> hazards,
        in SolverPlayerState basePlayer,
        int leafIdx,
        float startSec,
        float speed,
        out int segCount,
        out float verifiedCost,
        out SolverResult finalRes,
        out Vector2 finalTarget,
        out bool anyWalkMove)
    {
        segCount = 0;
        verifiedCost = float.PositiveInfinity;
        finalRes = default;
        finalTarget = basePlayer.Position;
        anyWalkMove = false;

        // 还原从根节点到叶节点的跳链。
        var chainLen = 0;
        var cur = leafIdx;
        while (cur >= 0 && chainLen < macroWs.ChainBuffer.Length)
        {
            macroWs.ChainBuffer[chainLen++] = cur;
            cur = macroWs.Nodes[cur].ParentNodeIndex;
        }
        if (chainLen < 2)
            return false;

        // 反转得到根 -> 叶顺序。
        for (var l = 0; l < chainLen / 2; l++)
        {
            var r = chainLen - 1 - l;
            (macroWs.ChainBuffer[l], macroWs.ChainBuffer[r]) = (macroWs.ChainBuffer[r], macroWs.ChainBuffer[l]);
        }

        var microCfg = input.SolverConfig with
        {
            TurretModeEnabled = false,
            ExtraSafetyClearanceYalms = 0f,
            MaxSippExpandedNodes = Math.Min(input.SolverConfig.MaxSippExpandedNodes > 0 ? input.SolverConfig.MaxSippExpandedNodes : 512, 512),
            MaxNarrowGapRetries = Math.Min(input.SolverConfig.MaxNarrowGapRetries >= 0 ? input.SolverConfig.MaxNarrowGapRetries : 1, 1)
        };

        var curPos = basePlayer.Position;
        var curSec = startSec;
        var totalWalkDist = 0f;

        for (var hop = 0; hop < chainLen - 1; hop++)
        {
            ref readonly var fromNode = ref macroWs.Nodes[macroWs.ChainBuffer[hop]];
            ref readonly var toNode = ref macroWs.Nodes[macroWs.ChainBuffer[hop + 1]];
            ref readonly var aff = ref input.Affordances[toNode.AffordanceIndex];

            var fromDomain = ResolveIslandDomain(macroWs, input, islandCount, fromNode.IslandId);
            var fromY = ResolveStartY(input, islandCount, in aff, fromNode.IslandId, fromNode.ElevationY);
            var toY = ResolveEndY(input, islandCount, in aff, toNode.IslandId, toNode.ElevationY);
            var fromStateSnap = BuildStateSnapshot(fromNode.IslandId, fromNode.StateMask, in fromNode.StateExpirySec, fromNode.ElevationY);
            var legPlayer = basePlayer with
            {
                Position = curPos,
                IsCasting = false,
                RemainingCastSec = 0f,
                SlidecastWindowActive = false,
                TraversalState = fromStateSnap
            };

            if (aff.TriggerKind == AffordanceTriggerKind.DutyAction)
            {
                if (toNode.NeedsPreWait && toNode.DepartSec > curSec + PreWaitEpsilonSec && segCount < CommittedTrajectoryPlan.MaxSegments)
                {
                    macroWs.ScratchSegments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = curPos,
                        EndXZ = curPos,
                        ArriveAtSec = curSec,
                        DepartAtSec = toNode.DepartSec,
                        MoveMode = TrajectoryMoveMode.Wait,
                        StageIndex = 0,
                        StartY = fromY,
                        EndY = fromY,
                        DeadlineSec = float.PositiveInfinity,
                        SlackSec = float.PositiveInfinity
                    };
                    curSec = toNode.DepartSec;
                }

                var actionEndSec = MathF.Max(curSec + 0.15f, toNode.TimeSec);
                var flags = toNode.IsStateDrop ? TrajectorySegmentFlags.IsStateDropAction : TrajectorySegmentFlags.None;
                if (toNode.HasFacingLock)
                    flags |= TrajectorySegmentFlags.RequiresFacingLockForTrigger;

                if (segCount < CommittedTrajectoryPlan.MaxSegments)
                {
                    macroWs.ScratchSegments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = curPos,
                        EndXZ = toNode.LandingXZ,
                        ArriveAtSec = curSec,
                        DepartAtSec = actionEndSec,
                        MoveMode = TrajectoryMoveMode.DutyAction,
                        HasFacingLock = toNode.HasFacingLock,
                        LockedFacingRad = toNode.LockedFacingRad,
                        StageIndex = 0,
                        StartY = fromY,
                        EndY = toY,
                        ArcApexLiftY = aff.ArcApexLiftY,
                        DeadlineSec = float.PositiveInfinity,
                        SlackSec = float.PositiveInfinity,
                        Flags = flags,
                        ActionMeta = BuildActionMeta(in aff, fromNode.IslandId, toNode.IslandId, fromNode.StateMask, toNode.StateMask, toNode.DepartSec)
                    };
                }

                if (aff.IsIslandTransition)
                    curPos = toNode.LandingXZ;
                curSec = actionEndSec;
                continue;
            }

            // WalkInZone / InteractActor：先用微层校验安全抵达触发点（或候机等待点）。
            var firstApproachTarget = toNode.NeedsPreWait ? toNode.WaitPointXZ : toNode.TriggerTargetXZ;
            var approachDeadband = toNode.NeedsPreWait ? 0.35f : MathF.Max(0.35f, aff.TriggerRadiusYalms * 0.5f);
            if (Vector2.Distance(curPos, firstApproachTarget) > approachDeadband)
            {
                var approachGoal = GoalSpec.CreatePointAnchor(firstApproachTarget, deadbandYalms: approachDeadband, anchorWeight: 8.0f);
                var legCfg = microCfg with
                {
                    L0HorizonSafeSec = MathF.Max(1.0f, (toNode.DepartSec - curSec) + 0.5f),
                    L0MinDwellSec = 0.25f,
                    TerminalDwellSec = 0.25f
                };
                var legRes = microSolver.Solve(
                    microWs,
                    in fromDomain,
                    hazards,
                    in approachGoal,
                    in legPlayer,
                    curSec,
                    in legCfg,
                    computeClock: null,
                    ReadOnlySpan<BranchSafeRegion>.Empty,
                    activeBranchMask: 0,
                    resolvedBranchId: 0,
                    toNode.DepartSec,
                    in input.LatencyBudget,
                    updateHysteresis: false);

                if (legRes.Tier == SolveTier.Unavoidable)
                    return false;

                segCount = AppendMicroLegSegments(
                    microWs, macroWs.ScratchSegments, segCount, curPos, curSec, speed,
                    fromY, legRes.WantSprint, legRes.EarliestThreatSec, legRes.SlackToDeadlineSec,
                    applyFacingLockOnLast: !toNode.NeedsPreWait && toNode.HasFacingLock,
                    lockedFacingRad: toNode.LockedFacingRad,
                    out var afterApproachPos, out var afterApproachSec, out var legDist);

                // 如果微层停在 deadband 外侧未足够接近触发点，直接拒绝或补短步。
                if (Vector2.Distance(afterApproachPos, firstApproachTarget) > MathF.Max(1.0f, aff.TriggerRadiusYalms))
                    return false;

                curPos = afterApproachPos;
                curSec = afterApproachSec;
                totalWalkDist += legDist;
                if (legDist > 1e-3f)
                    anyWalkMove = true;
            }

            if (toNode.NeedsPreWait)
            {
                var stepInDist = Vector2.Distance(curPos, toNode.TriggerTargetXZ);
                var stepInSec = stepInDist / speed;
                var waitEndSec = MathF.Max(curSec, toNode.DepartSec - stepInSec);

                if (waitEndSec > curSec + PreWaitEpsilonSec && segCount < CommittedTrajectoryPlan.MaxSegments)
                {
                    macroWs.ScratchSegments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = curPos,
                        EndXZ = curPos,
                        ArriveAtSec = curSec,
                        DepartAtSec = waitEndSec,
                        MoveMode = TrajectoryMoveMode.Wait,
                        StageIndex = 0,
                        StartY = fromY,
                        EndY = fromY,
                        DeadlineSec = toNode.DepartSec,
                        SlackSec = MathF.Max(0f, waitEndSec - curSec)
                    };
                    curSec = waitEndSec;
                }

                if (stepInDist > 1e-3f && segCount < CommittedTrajectoryPlan.MaxSegments)
                {
                    var stepArriveSec = curSec + stepInSec;
                    var stepFlags = toNode.HasFacingLock ? TrajectorySegmentFlags.RequiresFacingLockForTrigger : TrajectorySegmentFlags.None;
                    macroWs.ScratchSegments[segCount++] = new TrajectorySegment
                    {
                        StartXZ = curPos,
                        EndXZ = toNode.TriggerTargetXZ,
                        ArriveAtSec = stepArriveSec,
                        DepartAtSec = stepArriveSec,
                        MoveMode = TrajectoryMoveMode.Run,
                        HasFacingLock = toNode.HasFacingLock,
                        LockedFacingRad = toNode.LockedFacingRad,
                        StageIndex = 0,
                        StartY = fromY,
                        EndY = fromY,
                        DeadlineSec = toNode.DepartSec,
                        SlackSec = 0f,
                        Flags = stepFlags
                    };
                    curPos = toNode.TriggerTargetXZ;
                    curSec = stepArriveSec;
                    totalWalkDist += stepInDist;
                    anyWalkMove = true;
                }
            }
            else if (toNode.HasFacingLock && segCount > 0 && macroWs.ScratchSegments[segCount - 1].MoveMode == TrajectoryMoveMode.Run)
            {
                macroWs.ScratchSegments[segCount - 1] = macroWs.ScratchSegments[segCount - 1] with
                {
                    HasFacingLock = true,
                    LockedFacingRad = toNode.LockedFacingRad,
                    Flags = macroWs.ScratchSegments[segCount - 1].Flags | TrajectorySegmentFlags.RequiresFacingLockForTrigger
                };
            }

            // 发射非平面过渡段（JumpPad / Portal / Interact / StateZone）。
            var transMode = ResolveTransitionMoveMode(in aff);
            var transFlags = TrajectorySegmentFlags.None;
            if (toNode.IsStateDrop)
                transFlags |= TrajectorySegmentFlags.IsStateDropAction;
            if (toNode.HasFacingLock)
                transFlags |= TrajectorySegmentFlags.RequiresFacingLockForTrigger;

            var transStartSec = MathF.Max(curSec, toNode.DepartSec);
            var transDuration = aff.IsIslandTransition
                ? MathF.Max(0.15f, aff.FlightDurationSec)
                : MathF.Max(0.10f, aff.ActionLockoutSec);
            var transEndSec = transStartSec + transDuration;

            if (segCount < CommittedTrajectoryPlan.MaxSegments)
            {
                macroWs.ScratchSegments[segCount++] = new TrajectorySegment
                {
                    StartXZ = curPos,
                    EndXZ = toNode.LandingXZ,
                    ArriveAtSec = transEndSec,
                    DepartAtSec = transEndSec,
                    MoveMode = transMode,
                    HasFacingLock = toNode.HasFacingLock,
                    LockedFacingRad = toNode.LockedFacingRad,
                    StageIndex = 0,
                    StartY = fromY,
                    EndY = toY,
                    ArcApexLiftY = aff.ArcApexLiftY,
                    DeadlineSec = float.PositiveInfinity,
                    SlackSec = float.PositiveInfinity,
                    Flags = transFlags,
                    ActionMeta = BuildActionMeta(in aff, fromNode.IslandId, toNode.IslandId, fromNode.StateMask, toNode.StateMask, transStartSec)
                };
            }

            curPos = toNode.LandingXZ;
            curSec = transEndSec;
        }

        // 最后一跳后在目标岛屿与新状态下执行微层安全验证与落地后走位拼接。
        ref readonly var finalNode = ref macroWs.Nodes[macroWs.ChainBuffer[chainLen - 1]];
        var finalDomain = ResolveIslandDomain(macroWs, input, islandCount, finalNode.IslandId);
        var finalStateSnap = BuildStateSnapshot(finalNode.IslandId, finalNode.StateMask, in finalNode.StateExpirySec, finalNode.ElevationY);
        var finalPlayer = basePlayer with
        {
            Position = curPos,
            IsCasting = false,
            RemainingCastSec = 0f,
            SlidecastWindowActive = false,
            TraversalState = finalStateSnap
        };

        finalRes = microSolver.Solve(
            microWs,
            in finalDomain,
            hazards,
            in input.Goal,
            in finalPlayer,
            curSec,
            in microCfg,
            computeClock: null,
            ReadOnlySpan<BranchSafeRegion>.Empty,
            activeBranchMask: 0,
            resolvedBranchId: 0,
            input.GoalDeadlineSec,
            in input.LatencyBudget,
            updateHysteresis: false);

        if (finalRes.Tier == SolveTier.Unavoidable)
            return false;

        var finalY = finalNode.ElevationY;
        if (!TryGetIslandSpec(input, islandCount, finalNode.IslandId, out _) && finalY == 0f)
            finalY = float.NaN;

        finalTarget = finalRes.TargetPoint;
        if (finalRes.PlanNeedsMove && Vector2.Distance(curPos, finalRes.TargetPoint) > 0.1f)
        {
            segCount = AppendMicroLegSegments(
                microWs, macroWs.ScratchSegments, segCount, curPos, curSec, speed,
                finalY, finalRes.WantSprint, finalRes.EarliestThreatSec, finalRes.SlackToDeadlineSec,
                applyFacingLockOnLast: false, lockedFacingRad: 0f,
                out finalTarget, out curSec, out var postDist);
            totalWalkDist += postDist;
            if (postDist > 1e-3f)
                anyWalkMove = true;
        }

        if (segCount == 0)
            return false;

        verifiedCost = ((chainLen - 1) * HopBasePenalty) + totalWalkDist + ((curSec - startSec) * 1.25f);
        return true;
    }

    private static int AppendMicroLegSegments(
        SolverWorkspace ws,
        TrajectorySegment[] dest,
        int segCount,
        Vector2 startPt,
        float startSec,
        float speed,
        float elevationY,
        bool requiresSprint,
        float deadlineSec,
        float slackSec,
        bool applyFacingLockOnLast,
        float lockedFacingRad,
        out Vector2 endPt,
        out float endSec,
        out float totalDist)
    {
        var prevPt = startPt;
        var curSec = startSec;
        totalDist = 0f;
        var firstAdded = segCount;

        for (var i = 0; i < ws.WaypointCount && segCount < CommittedTrajectoryPlan.MaxSegments; i++)
        {
            var wp = ws.Waypoints[i];
            var wpArrAbs = startSec + ws.WaypointArriveTimes[i];
            var wpDepAbs = startSec + ws.WaypointDepartTimes[i];
            var wpMode = ws.WaypointModes[i];
            var dist = Vector2.Distance(prevPt, wp);

            if (wpMode == TrajectoryMoveMode.Wait && dist <= 1e-3f)
            {
                var waitEnd = MathF.Max(curSec, wpDepAbs);
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = prevPt,
                    EndXZ = prevPt,
                    ArriveAtSec = curSec,
                    DepartAtSec = waitEnd,
                    MoveMode = TrajectoryMoveMode.Wait,
                    StageIndex = 0,
                    StartY = elevationY,
                    EndY = elevationY,
                    DeadlineSec = deadlineSec,
                    SlackSec = slackSec
                };
                curSec = waitEnd;
                continue;
            }

            var moveSec = dist / speed;
            var arriveSec = MathF.Max(curSec + moveSec, wpArrAbs);
            var departSec = MathF.Max(arriveSec, wpDepAbs);
            var hasWaitAfter = departSec > arriveSec + PreWaitEpsilonSec;

            dest[segCount++] = new TrajectorySegment
            {
                StartXZ = prevPt,
                EndXZ = wp,
                ArriveAtSec = arriveSec,
                DepartAtSec = hasWaitAfter ? arriveSec : departSec,
                MoveMode = TrajectoryMoveMode.Run,
                StageIndex = 0,
                RequiresSprint = requiresSprint,
                StartY = elevationY,
                EndY = elevationY,
                DeadlineSec = deadlineSec,
                SlackSec = slackSec
            };

            if (hasWaitAfter && segCount < CommittedTrajectoryPlan.MaxSegments)
            {
                dest[segCount++] = new TrajectorySegment
                {
                    StartXZ = wp,
                    EndXZ = wp,
                    ArriveAtSec = arriveSec,
                    DepartAtSec = departSec,
                    MoveMode = TrajectoryMoveMode.Wait,
                    StageIndex = 0,
                    StartY = elevationY,
                    EndY = elevationY,
                    DeadlineSec = deadlineSec,
                    SlackSec = slackSec
                };
            }

            totalDist += dist;
            prevPt = wp;
            curSec = departSec;
        }

        if (applyFacingLockOnLast && segCount > firstAdded)
        {
            var lastIdx = segCount - 1;
            dest[lastIdx] = dest[lastIdx] with
            {
                HasFacingLock = true,
                LockedFacingRad = lockedFacingRad,
                Flags = dest[lastIdx].Flags | TrajectorySegmentFlags.RequiresFacingLockForTrigger
            };
        }

        endPt = prevPt;
        endSec = curSec;
        return segCount;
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
