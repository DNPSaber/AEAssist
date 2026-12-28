using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// <see cref="WorldHintsAndEdgeLogSystem"/> 的瞬移/滑步线段安全评估、严格逃生改善校验、窗口危险 SDF 与空间硬约束检查分部。
/// </summary>
internal static partial class WorldHintsAndEdgeLogSystem
{
    private const float DefaultBlinkTransitDurationSec = MobilityTransitModel.BlinkDurationSec;
    private const float MinSurvivalEscapeImprovementYalms = 1.5f;
    private const float MaxTransitRegressionYalms = 0.1f;
    private const float NormalEscapeWalkSpeedYps = 6.0f;

    /// <summary>评估瞬移/滑步落点地面可行性（Blink 放行物理实体地面以触达孤岛门控校验）。</summary>
    internal static bool IsLandingWalkable(in WalkableDomain domain, Vector2 point, float timeSec, bool isBlink) =>
        isBlink ? domain.ContainsLandingFloor(point, timeSec) : domain.ContainsConfirmedSlideLanding(point, timeSec);

    // 击退逆像描述结算瞬间的起飞点限制，不是持续覆盖整条路径的地火。
    // 已免疫的击退由 CombatObjectiveBuilder 过滤。StartSec 是生效时刻，EndSec 含展示余量。
    internal static bool IsKnockbackLaunchSafe(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 from,
        Vector2 to,
        float nowSec,
        float untilSec,
        float margin,
        bool isBlink = false,
        float snapshotCushionSec = 0f)
    {
        var deadline = MathF.Min(untilSec, nowSec + DashSafetyProbeHorizonSec);
        foreach (ref readonly var h in hazards)
        {
            if (h.Kind != HazardKind.KnockbackPreImage || h.DangerWeight <= 0f
                || h.StartSec < nowSec || h.StartSec > deadline)
                continue;

            // 实际位移可能比估计更早到达。即使临近结算，也始终复核终点，避免危险位移重新放行。
            if (!(h.SignedDistanceAt(to, h.StartSec) >= margin))
                return false;
            var early = PositionAtImpact(from, to, MathF.Max(0f, h.StartSec - nowSec - snapshotCushionSec), isBlink);
            if (early == to)
                continue;

            // 瞬移只可能在起点或终点。滑行复用普通位移的采样间距和步数上限。
            var steps = isBlink ? 1 : TransitSteps(Vector2.Distance(early, to));
            for (var i = 0; i < steps; i++)
            {
                var point = Vector2.Lerp(early, to, i / (float)steps);
                if (!(h.SignedDistanceAt(point, h.StartSec) >= margin))
                    return false;
            }
        }
        return true;
    }

    private static Vector2 PositionAtImpact(Vector2 from, Vector2 to, float lead, bool isBlink)
    {
        if (from == to)
            return to;
        if (isBlink)
            return lead < BlinkBarrier.TransitDurationSec ? from : to;
        var transit = DashTransitSec(Vector2.Distance(from, to));
        return lead >= transit ? to : Vector2.Lerp(from, to, lead / transit);
    }

    private static bool IsStationReturnBlink(JobId? jobId)
    {
        if (jobId is { } job)
        {
            foreach (ref readonly var ability in JobMobilityProfile.ForJob(job))
                if (ability.TargetMode == MobilityTargetMode.AnchorReturn)
                    return !ability.RequiresSegmentSafety;
        }
        return true;
    }

    private static float DashTransitSec(float distance) =>
        MobilityTransitModel.ComputeSlideDashDurationSec(distance);

    private static int TransitSteps(float distance) =>
        MobilityTransitModel.ComputeSegmentSampleSteps(distance);

    /// <summary>
    /// 评估位移/瞬移线段安全性（修复 P1 #5）：
    /// 严格分离「穿越路径时间窗（短）」与「落点驻留时间窗（<paramref name="landingToSec"/>）」，
    /// 防止 9.9s 后的未来机制误杀当前突进/瞬移，并按步长校验中间点可行走性。
    /// </summary>
    internal static bool IsSegmentSafeForTeleport(
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float landingToSec,
        float margin,
        float snapshotCushionSec = 0f,
        bool isBlink = false,
        bool allowStrictSurvivalProgress = false,
        bool allowOccupiedCircleExit = false)
    {
        if (!IsLandingWalkable(in domain, endXZ, fromSec, isBlink) || !IsLandingWalkable(in domain, endXZ, landingToSec, isBlink))
            return false;

        if (!IsKnockbackLaunchSafe(hazards, startXZ, endXZ, fromSec, landingToSec, margin, isBlink, snapshotCushionSec)
            || !IsKnockbackLaunchSafe(futureHazards, startXZ, endXZ, fromSec, landingToSec, margin, isBlink, snapshotCushionSec))
            return false;

        // 1. 落点在完整驻留窗 [fromSec, landingToSec] 内校验未来塌陷与危险覆盖。
        var timeSteps = Math.Clamp((int)MathF.Ceiling((landingToSec - fromSec) / 1.0f), 1, 12);
        for (var ti = 1; ti <= timeSteps; ti++)
        {
            var tCheck = fromSec + ((landingToSec - fromSec) * (ti / (float)timeSteps));
            if (!IsLandingWalkable(in domain, endXZ, tCheck, isBlink))
                return false;
        }

        var landingHazardsSafe = EvaluateMinHazardSdfOverWindow(hazards, endXZ, fromSec, landingToSec, margin, snapshotCushionSec) >= 0f
            && (futureHazards.IsEmpty
                || EvaluateMinHazardSdfOverWindow(futureHazards, endXZ, fromSec, landingToSec, margin, snapshotCushionSec) >= 0f);
        if (!landingHazardsSafe && !allowStrictSurvivalProgress)
            return false;

        // 2. 瞬移可以跨地火，但即使是紧急逃生也不能穿过生效的屏障。
        if (isBlink)
        {
            var blinkTransitEndSec = MathF.Min(landingToSec, fromSec + BlinkBarrier.TransitDurationSec);
            if (!BlinkBarrier.IsPathClear(hazards, futureHazards, startXZ, endXZ, fromSec, blinkTransitEndSec, margin))
                return false;
            return landingHazardsSafe
                || EvaluateStrictSurvivalEscapeLanding(hazards, futureHazards, startXZ, endXZ, fromSec, landingToSec, blinkTransitEndSec, margin, snapshotCushionSec);
        }

        var dist = Vector2.Distance(startXZ, endXZ);
        if (!float.IsFinite(dist))
            return false;
        var transitDuration = DashTransitSec(dist);
        var transitEndSec = MathF.Min(landingToSec, fromSec + transitDuration);

        if (domain.FloorGrid is { HasData: true } floorGrid && !floorGrid.IsSegmentClearOfWalls(startXZ, endXZ))
            return false;

        if (!landingHazardsSafe
            && !EvaluateStrictSurvivalEscapeLanding(hazards, futureHazards, startXZ, endXZ, fromSec, landingToSec, transitEndSec, margin, snapshotCushionSec))
        {
            return false;
        }

        var steps = TransitSteps(dist);
        var cushion = MathF.Max(0f, snapshotCushionSec);
        var startOccupiedMask = 0UL;
        var startRawOutsideMask = 0UL;
        var delayedOccupiedMask = 0UL;
        Span<float> startOccSdf = stackalloc float[64];
        Span<float> maxOccSdf = stackalloc float[64];
        if (landingHazardsSafe)
        {
            for (var hi = 0; hi < hazards.Length; hi++)
            {
                ref readonly var h = ref hazards[hi];
                if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec <= fromSec || (h.StartSec - cushion) > transitEndSec)
                    continue;

                var bit = hi < 64 ? (1UL << hi) : 0UL;
                if (allowOccupiedCircleExit && bit != 0UL)
                {
                    var activeAtStart = h.StartSec <= fromSec;
                    var checkSec0 = activeAtStart || !h.IsMovingOrRotating
                        ? fromSec
                        : MathF.Max(fromSec, h.StartSec - cushion);
                    var rawSdf0 = h.SignedDistanceAt(startXZ, checkSec0);
                    var sdf0 = rawSdf0 - margin;
                    if (float.IsNaN(sdf0))
                        return false;
                    if (sdf0 < 0f)
                    {
                        startOccupiedMask |= bit;
                        if (rawSdf0 >= 0f)
                            startRawOutsideMask |= bit;
                        if (!activeAtStart)
                        {
                            delayedOccupiedMask |= bit;
                            // Check the exact interpolated position at snapshot activation so sub-step crossings cannot slip through.
                            if (h.StartSec <= fromSec + transitDuration)
                            {
                                var actPos = PositionAtImpact(startXZ, endXZ, h.StartSec - fromSec, isBlink: false);
                                if (!domain.ContainsWalkable(actPos, h.StartSec))
                                    return false;
                                var actSdf = h.SignedDistanceAt(actPos, h.StartSec) - margin;
                                if (float.IsNaN(actSdf) || actSdf < 0f)
                                    return false;
                            }
                        }
                        startOccSdf[hi] = sdf0;
                        maxOccSdf[hi] = sdf0;
                    }
                }

                if (!h.IsMovingOrRotating)
                {
                    if (bit == 0UL || (startOccupiedMask & bit) == 0UL)
                    {
                        if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, startXZ, endXZ) - margin < 0f)
                            return false;
                    }
                    else if ((startRawOutsideMask & bit) != 0UL)
                    {
                        if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, startXZ, endXZ) < 0f)
                            return false;
                    }
                }
            }

            if (!futureHazards.IsEmpty
                && !AreUnoccupiedStaticHazardsClearOnSegment(futureHazards, startXZ, endXZ, fromSec, transitEndSec, margin, cushion, allowStartOccupied: false))
            {
                return false;
            }
        }
        else
        {
            if (!AreUnoccupiedStaticHazardsClearOnSegment(hazards, startXZ, endXZ, fromSec, transitEndSec, margin, cushion, allowStartOccupied: true))
                return false;
            if (!futureHazards.IsEmpty
                && !AreUnoccupiedStaticHazardsClearOnSegment(futureHazards, startXZ, endXZ, fromSec, transitEndSec, margin, cushion, allowStartOccupied: true))
            {
                return false;
            }
        }

        var activeOccupiedMask = startOccupiedMask;
        for (var i = 0; i <= steps; i++)
        {
            var t = i / (float)steps;
            var p = Vector2.Lerp(startXZ, endXZ, t);
            var evalSec = fromSec + ((transitEndSec - fromSec) * t);
            if (!domain.ContainsWalkable(p, evalSec))
                return false;

            if (landingHazardsSafe)
            {
                if (startOccupiedMask == 0UL)
                {
                    if (EvaluateMinHazardSdfOverWindow(hazards, p, fromSec, transitEndSec, margin, snapshotCushionSec) < 0f)
                        return false;
                }
                else
                {
                    for (var hi = 0; hi < hazards.Length; hi++)
                    {
                        ref readonly var h = ref hazards[hi];
                        if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                            continue;
                        if (h.EndSec <= fromSec || (h.StartSec - cushion) > transitEndSec)
                            continue;

                        var bit = hi < 64 ? (1UL << hi) : 0UL;
                        if ((activeOccupiedMask & bit) == 0UL)
                        {
                            if (!h.IsMovingOrRotating)
                                continue;
                            var sdf = EvaluateSingleHazardMinSdf(in h, p, fromSec, transitEndSec, margin);
                            if (float.IsNaN(sdf) || sdf < 0f)
                                return false;
                            continue;
                        }

                        var isDelayed = (delayedOccupiedMask & bit) != 0UL;
                        var checkSec = isDelayed
                            ? (h.IsMovingOrRotating ? MathF.Max(evalSec, h.StartSec - cushion) : evalSec)
                            : (h.IsMovingOrRotating ? evalSec : MathF.Max(fromSec, h.StartSec));
                        var rawSdf = h.SignedDistanceAt(p, checkSec);
                        var occSdf = rawSdf - margin;
                        if (float.IsNaN(occSdf))
                            return false;
                        if (i > 0)
                        {
                            // Never cross from outside the actual hazard geometry into the hazard, and bound cumulative regression against maxOccSdf.
                            if ((startRawOutsideMask & bit) != 0UL && rawSdf < 0f)
                                return false;
                            if (occSdf < maxOccSdf[hi] - 0.02f)
                                return false;
                            if (!isDelayed && !h.IsMovingOrRotating && rawSdf < 0f
                                && (dist * t) >= 2.0f && occSdf <= startOccSdf[hi] + 0.05f)
                                return false;
                        }
                        if (occSdf > maxOccSdf[hi])
                            maxOccSdf[hi] = occSdf;
                        if (occSdf >= 0f)
                        {
                            activeOccupiedMask &= ~bit;
                            delayedOccupiedMask &= ~bit;
                            if (i < steps && !h.IsMovingOrRotating
                                && HazardSegmentGeometry.ComputeMinSignedDistance(in h, p, endXZ) - margin < 0f)
                            {
                                return false;
                            }
                        }
                        else if (isDelayed && (evalSec >= h.StartSec - 1e-4f || evalSec >= h.EndSec))
                        {
                            return false;
                        }
                    }
                }
                if (!futureHazards.IsEmpty
                    && EvaluateMinHazardSdfOverWindow(futureHazards, p, fromSec, transitEndSec, margin, snapshotCushionSec) < 0f)
                {
                    return false;
                }
            }
            else
            {
                if (!AreTransitPointHazardsNonRegressing(hazards, startXZ, p, fromSec, transitEndSec, margin, snapshotCushionSec))
                    return false;
                if (!futureHazards.IsEmpty
                    && !AreTransitPointHazardsNonRegressing(futureHazards, startXZ, p, fromSec, transitEndSec, margin, snapshotCushionSec))
                {
                    return false;
                }
            }
        }

        return true;
    }

    private static bool AreUnoccupiedStaticHazardsClearOnSegment(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float transitEndSec,
        float margin,
        float cushion,
        bool allowStartOccupied)
    {
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.IsMovingOrRotating || h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > transitEndSec)
                continue;
            if (allowStartOccupied)
            {
                var startSdf = h.SignedDistance(startXZ) - margin;
                if (float.IsNaN(startSdf))
                    return false;
                if (startSdf < 0f)
                    continue;
            }

            if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, startXZ, endXZ) - margin < 0f)
                return false;
        }
        return true;
    }

    private static bool EvaluateStrictSurvivalEscapeLanding(
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float transitEndSec,
        float margin,
        float snapshotCushionSec)
    {
        var improvedAny = false;
        if (!CheckStrictSurvivalEscapeSpan(hazards, startXZ, endXZ, fromSec, toSec, transitEndSec, margin, snapshotCushionSec, ref improvedAny))
            return false;
        if (!futureHazards.IsEmpty
            && !CheckStrictSurvivalEscapeSpan(futureHazards, startXZ, endXZ, fromSec, toSec, transitEndSec, margin, snapshotCushionSec, ref improvedAny))
        {
            return false;
        }
        return improvedAny;
    }

    private static bool CheckStrictSurvivalEscapeSpan(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 endXZ,
        float fromSec,
        float toSec,
        float transitEndSec,
        float margin,
        float snapshotCushionSec,
        ref bool improvedAny)
    {
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var endSdf = EvaluateSingleHazardMinSdf(in h, endXZ, fromSec, toSec, margin);
            if (float.IsNaN(endSdf) || float.IsNegativeInfinity(endSdf))
                return false;
            if (endSdf >= 0f)
                continue;

            var startSdf = EvaluateSingleHazardMinSdf(in h, startXZ, fromSec, toSec, margin);
            if (float.IsNaN(startSdf) || startSdf >= 0f)
                return false;
            if (endSdf < startSdf + MinSurvivalEscapeImprovementYalms)
                return false;

            // 落点仍处于威胁内部时，剩余距离 -endSdf 必须在快照死线（未到快照取 StartSec-cushion，已进入读条窗取 EndSec）前可步行逃出。
            var escapeDeadlineSec = (h.StartSec - cushion) > fromSec ? (h.StartSec - cushion) : h.EndSec;
            var remainingEscapeSec = escapeDeadlineSec - transitEndSec;
            if (remainingEscapeSec <= 0f || -endSdf > remainingEscapeSec * NormalEscapeWalkSpeedYps)
                return false;

            improvedAny = true;
        }

        return true;
    }

    private static bool AreTransitPointHazardsNonRegressing(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 startXZ,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec)
    {
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var pointSdf = EvaluateSingleHazardMinSdf(in h, pointXZ, fromSec, toSec, margin);
            if (float.IsNaN(pointSdf) || float.IsNegativeInfinity(pointSdf))
                return false;
            if (pointSdf >= 0f)
                continue;

            var startSdf = EvaluateSingleHazardMinSdf(in h, startXZ, fromSec, toSec, margin);
            if (float.IsNaN(startSdf) || startSdf >= 0f || pointSdf < startSdf - MaxTransitRegressionYalms)
                return false;
        }

        return true;
    }

    internal static float EvaluateSingleHazardMinSdf(
        in HazardPrimitive h,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin)
    {
        var tStart = MathF.Max(fromSec, h.StartSec);
        var tEnd = MathF.Min(toSec, h.EndSec);
        return h.IsMovingOrRotating && tEnd > tStart + 1e-4f
            ? EvaluateDynamicHazardMinSdf(in h, pointXZ, tStart, tEnd, margin, out _)
            : h.SignedDistanceAt(pointXZ, tStart) - margin;
    }

    /// <summary>评估指定点在时间窗内的最小危险 SDF（显式跳过 <see cref="HazardKind.KnockbackPreImage"/>，修 P1 #6）。</summary>
    internal static float EvaluateMinHazardSdfOverWindow(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 pointXZ,
        float fromSec,
        float toSec,
        float margin,
        float snapshotCushionSec = 0f)
    {
        var minSdf = float.PositiveInfinity;
        var cushion = MathF.Max(0f, snapshotCushionSec);
        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= fromSec || (h.StartSec - cushion) > toSec)
                continue;

            var sdf = EvaluateSingleHazardMinSdf(in h, pointXZ, fromSec, toSec, margin);
            if (float.IsNaN(sdf))
                return float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }

    /// <summary>检查给定朝向是否落入任意活跃凝视禁止弧。</summary>
    internal static bool IsDirectionInsideActiveForbiddenArc(
        float directionRad,
        ReadOnlySpan<ForbiddenFacingArc> arcs,
        float nowSec,
        in LatencyBudgetModel budget)
    {
        for (var i = 0; i < arcs.Length; i++)
        {
            ref readonly var arc = ref arcs[i];
            if (arc.HalfAngleRad <= 1e-5f)
                continue;
            var preLockSec = budget.ComputeFacingPreLockSec(arc.IsReturnStun);
            if (nowSec < arc.ActivateAtSec - preLockSec || nowSec > arc.ExpireAtSec)
                continue;
            var delta = MathF.Abs(MechanicsMath.WrapAngleRad(directionRad - arc.CenterAngleRad));
            if (delta <= arc.HalfAngleRad)
                return true;
        }

        return false;
    }

    private static bool IsTargetReachableOrSatisfiesMandatory(
        in WalkableDomain domain,
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ,
        float nowSec)
    {
        if (domain.FloorGrid is not { HasData: true, HasConnectivity: true } floorGrid)
            return true;
        if (!floorGrid.TryWorldToCell(pointXZ, out var gx, out var gz))
            return true;

        var reach = floorGrid.ReachabilityMap[(gz * DynamicFloorGrid.GridSide) + gx];
        if (reach != FloorReachability.DisconnectedIsland)
            return true;

        return objective.GoalIsMandatory
            && objective.HardConstraints.IsAllSatisfiedAt(pointXZ, inActiveStationAnchor: true, nowSec);
    }

    private static bool AreMandatorySpatialConstraintsSatisfied(
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ,
        float nowSec)
    {
        if (objective.GoalIsMandatory && !objective.EffectiveGoal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: true))
            return false;

        var hc = objective.HardConstraints;
        for (var i = 0; i < hc.Count; i++)
        {
            var entry = hc[i];
            if (entry.Priority < HardConstraintPriority.High)
                continue;
            if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc)
            {
                var rel = pointXZ - entry.FacingSourcePosition;
                if (rel.LengthSquared() > 1e-4f)
                {
                    var ang = MechanicsMath.FacingFromDirection(rel);
                    if (MathF.Abs(MechanicsMath.AngleDelta(entry.ForbiddenFacingArc.CenterAngleRad, ang)) <= entry.ForbiddenFacingArc.HalfAngleRad)
                        return false;
                }
            }
            if (entry.Goal.Kind != GoalKind.None
                && !entry.Goal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: true))
            {
                return false;
            }
        }

        return true;
    }

    private static bool AreActiveBranchesSatisfied(
        EncounterMechanicSink sink,
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ)
    {
        var mask = sink.ActiveBranchMask != 0 ? sink.ActiveBranchMask : objective.ChoreographyBranchMask;
        if (mask == 0)
            return true;

        var useChoreo = sink.ActiveBranchMask == 0 && objective.HasChoreographyBranchRegions;
        var regions = sink.BranchRegions;
        for (var b = 0; b < 8; b++)
        {
            if ((mask & (1 << b)) == 0)
                continue;
            if (useChoreo)
            {
                if (objective.ChoreographyBranchRegions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
                    return false;
            }
            else if (b < regions.Length && regions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
                return false;
        }

        return true;
    }

    private static float EvaluateDynamicHazardMinSdf(
        in HazardPrimitive h,
        Vector2 pointXZ,
        float tStart,
        float tEnd,
        float margin,
        out float firstHitSec)
    {
        firstHitSec = tEnd;
        var span = tEnd - tStart;
        var steps = Math.Clamp((int)MathF.Ceiling(span / 0.15f), 2, 32);
        var minSdf = float.PositiveInfinity;
        for (var s = 0; s <= steps; s++)
        {
            var t = tStart + (span * (s / (float)steps));
            var sdf = h.SignedDistanceAt(pointXZ, t) - margin;
            if (float.IsNaN(sdf))
            {
                firstHitSec = t;
                return float.NegativeInfinity;
            }
            if (sdf < 0f && t < firstHitSec)
                firstHitSec = t;
            if (sdf < minSdf)
                minSdf = sdf;
        }

        return minSdf;
    }
}
