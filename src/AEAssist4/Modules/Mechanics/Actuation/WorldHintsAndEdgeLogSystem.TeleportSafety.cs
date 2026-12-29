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

    /// <summary>校验指定位置是否满足全部活跃强制目标与 <see cref="HardConstraintPriority.Normal"/> 及以上空间硬约束（绝不按魔纹锚点放宽容差）。</summary>
    internal static bool AreMandatorySpatialConstraintsSatisfied(
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ,
        float nowSec)
    {
        var effGoal = objective.EffectiveGoal;
        var hc = objective.HardConstraints;
        return AreMandatorySpatialConstraintsSatisfied(in effGoal, objective.GoalIsMandatory, in hc, pointXZ, nowSec);
    }

    /// <summary>校验指定位置是否满足强制目标与 <see cref="HardConstraintPriority.Normal"/> 及以上空间硬约束（绝不按魔纹锚点放宽容差）。</summary>
    internal static bool AreMandatorySpatialConstraintsSatisfied(
        in GoalSpec effectiveGoal,
        bool goalIsMandatory,
        in HardConstraintBuffer hardConstraints,
        Vector2 pointXZ,
        float nowSec)
    {
        if (goalIsMandatory && !effectiveGoal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: false))
            return false;

        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var entry = hardConstraints[i];
            if (entry.Priority < HardConstraintPriority.Normal)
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
                && !entry.Goal.IsSatisfiedAt(pointXZ, inActiveStationAnchor: false))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 评估突进/瞬移/后跳落点是否遵守空间硬约束与活跃分支安全区：
    /// 严禁把玩家带离已满足的强制目标/硬约束/分支安全区；若起点尚未满足约束，仅在落点满足约束或取得严格推进（>= 1.0y）时放行。
    /// </summary>
    internal static bool IsDisplacementDestinationAllowedBySpatialConstraints(
        in CombatObjectiveFrameOutput objective,
        EncounterMechanicSink? sink,
        Vector2 startXZ,
        Vector2 destXZ,
        float nowSec,
        bool allowProgressTowardUnsatisfied = true)
    {
        var effGoal = objective.EffectiveGoal;
        var hc = objective.HardConstraints;
        var choreoRegions = objective.ChoreographyBranchRegions;
        return IsDisplacementDestinationAllowedBySpatialConstraints(
            in effGoal,
            objective.GoalIsMandatory,
            in hc,
            sink,
            objective.HasChoreographyBranchRegions,
            in choreoRegions,
            objective.ChoreographyBranchMask,
            startXZ,
            destXZ,
            nowSec,
            allowProgressTowardUnsatisfied);
    }

    /// <summary>评估突进/瞬移/后跳落点是否遵守指定目标、硬约束缓冲与活跃分支安全区。</summary>
    internal static bool IsDisplacementDestinationAllowedBySpatialConstraints(
        in GoalSpec effectiveGoal,
        bool goalIsMandatory,
        in HardConstraintBuffer hardConstraints,
        EncounterMechanicSink? sink,
        bool hasChoreographyBranchRegions,
        in BranchSafeRegionBuffer8 choreographyBranchRegions,
        byte choreographyBranchMask,
        Vector2 startXZ,
        Vector2 destXZ,
        float nowSec,
        bool allowProgressTowardUnsatisfied = true)
    {
        const float MinProgressTowardUnsatisfiedYalms = 1.0f;

        // 1. 活跃分支安全区校验：不得离开已满足的分支安全区。
        if (!AreActiveBranchesSatisfiedCore(sink, hasChoreographyBranchRegions, in choreographyBranchRegions, choreographyBranchMask, destXZ))
        {
            if (!allowProgressTowardUnsatisfied
                || AreActiveBranchesSatisfiedCore(sink, hasChoreographyBranchRegions, in choreographyBranchRegions, choreographyBranchMask, startXZ))
            {
                return false;
            }

            var startBranchDist = ComputeMaxActiveBranchDistance(sink, hasChoreographyBranchRegions, in choreographyBranchRegions, choreographyBranchMask, startXZ);
            var destBranchDist = ComputeMaxActiveBranchDistance(sink, hasChoreographyBranchRegions, in choreographyBranchRegions, choreographyBranchMask, destXZ);
            if (!(destBranchDist + MinProgressTowardUnsatisfiedYalms <= startBranchDist))
                return false;
        }

        // 2. 强制主目标校验：严禁离开已满足的强制目标；未满足时须满足或严格靠近。
        if (goalIsMandatory && effectiveGoal.Kind != GoalKind.None && !effectiveGoal.IsSatisfiedAt(destXZ, inActiveStationAnchor: false))
        {
            if (!allowProgressTowardUnsatisfied || effectiveGoal.IsSatisfiedAt(startXZ, inActiveStationAnchor: false))
                return false;

            var startDist = ComputeGoalDistance(in effectiveGoal, startXZ);
            var destDist = ComputeGoalDistance(in effectiveGoal, destXZ);
            if (!(destDist + MinProgressTowardUnsatisfiedYalms <= startDist))
                return false;
        }

        // 3. Normal 及以上硬约束校验（含分摊、踩塔、硬承诺、定向招架排斥扇区）。
        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var entry = hardConstraints[i];
            if (entry.Priority < HardConstraintPriority.Normal)
                continue;

            if (entry.HasForbiddenFacingArc && entry.EnforcePositionOutsideFacingArc)
            {
                var rel = destXZ - entry.FacingSourcePosition;
                if (rel.LengthSquared() > 1e-4f)
                {
                    var ang = MechanicsMath.FacingFromDirection(rel);
                    if (MathF.Abs(MechanicsMath.AngleDelta(entry.ForbiddenFacingArc.CenterAngleRad, ang)) <= entry.ForbiddenFacingArc.HalfAngleRad)
                        return false;
                }
            }

            var entryGoal = entry.Goal;
            if (entryGoal.Kind == GoalKind.None || entryGoal.IsSatisfiedAt(destXZ, inActiveStationAnchor: false))
                continue;

            if (!allowProgressTowardUnsatisfied || entryGoal.IsSatisfiedAt(startXZ, inActiveStationAnchor: false))
                return false;

            var startDist = ComputeGoalDistance(in entryGoal, startXZ);
            var destDist = ComputeGoalDistance(in entryGoal, destXZ);
            if (!(destDist + MinProgressTowardUnsatisfiedYalms <= startDist))
                return false;
        }

        return true;
    }

    /// <summary>判断落点是否落入并发多槽位机制中属于其他小队/队友的槽位区域（防双奶分摊误飞入另一组）。</summary>
    internal static bool IsLandingInsideOtherSlotAnchor(
        EncounterMechanicSink? sink,
        in GoalSpec effectiveGoal,
        in HardConstraintBuffer hardConstraints,
        Vector2 landingXZ)
    {
        if (sink is null || sink.SlotAssignments.IsEmpty)
            return false;

        var hasAssignedAnchor = TryGetPrimaryConstraintAnchor(in effectiveGoal, in hardConstraints, out var assignedAnchor);
        if (!hasAssignedAnchor)
            return false;

        var assignments = sink.SlotAssignments;
        for (var a = 0; a < assignments.Length; a++)
        {
            ref readonly var rule = ref assignments[a];
            if (rule.SlotCount < 2)
                continue;

            for (var s = 0; s < rule.SlotCount; s++)
            {
                var slot = rule.Slots[s];
                var slotRadius = MathF.Max(2.0f, slot.CoreRadiusYalms);
                if (Vector2.Distance(slot.AnchorXZ, assignedAnchor) <= slotRadius)
                    continue;
                if (Vector2.Distance(landingXZ, slot.AnchorXZ) <= MathF.Max(2.5f, slot.CoreRadiusYalms))
                    return true;
            }
        }

        return false;
    }

    /// <summary>判断两位职能站位是否分属不同轻锐小队（LP1: MT/H1/D1/D3 vs LP2: ST/H2/D2/D4）。</summary>
    internal static bool AreOppositeLightParties(PartyPosition a, PartyPosition b)
    {
        if (a == PartyPosition.None || b == PartyPosition.None)
            return false;
        var aGroup1 = a is PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3;
        var aGroup2 = a is PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4;
        var bGroup1 = b is PartyPosition.MT or PartyPosition.H1 or PartyPosition.D1 or PartyPosition.D3;
        var bGroup2 = b is PartyPosition.ST or PartyPosition.H2 or PartyPosition.D2 or PartyPosition.D4;
        return (aGroup1 && bGroup2) || (aGroup2 && bGroup1);
    }

    /// <summary>判断当前是否处于双奶/多组分组分摊机制窗内。</summary>
    internal static bool IsGroupedStackMechanicActive(EncounterMechanicSink? sink, in GoalSpec effectiveGoal, float nowSec)
    {
        if (effectiveGoal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor && effectiveGoal.TargetEntityId != 0UL)
            return true;
        if (sink is null)
            return false;
        if (sink.LastGoalHintKind is GoalHintKind.StackOnAlly or GoalHintKind.LineStack)
            return true;
        if (sink.IsExpectedSoakActive(nowSec))
            return true;
        var assignments = sink.SlotAssignments;
        for (var i = 0; i < assignments.Length; i++)
        {
            if (assignments[i].Mode == SlotAssignmentMode.RoleBalancedPairStack || assignments[i].SlotCount == 2)
                return true;
        }
        return false;
    }

    /// <summary>判断当前活跃或近期前瞻威胁中是否存在追踪/移动/连爆波次（禁止魔纹步盲目回跳）。</summary>
    internal static bool HasActiveChasingOrMovingHazard(
        EncounterMechanicSink? sink,
        ReadOnlySpan<HazardPrimitive> activeHazards,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        float nowSec)
    {
        if (sink is not null && sink.HasActiveTrailingOrChasingHazard(nowSec))
            return true;

        var horizonSec = nowSec + 4.0f;
        for (var i = 0; i < activeHazards.Length; i++)
        {
            ref readonly var h = ref activeHazards[i];
            if (h.Kind != HazardKind.KnockbackPreImage && h.DangerWeight > 0f && h.IsMovingOrRotating && h.EndSec > nowSec && h.StartSec <= horizonSec)
                return true;
        }
        for (var i = 0; i < futureHazards.Length; i++)
        {
            ref readonly var h = ref futureHazards[i];
            if (h.Kind != HazardKind.KnockbackPreImage && h.DangerWeight > 0f && h.IsMovingOrRotating && h.EndSec > nowSec && h.StartSec <= horizonSec)
                return true;
        }
        return false;
    }

    private static bool TryGetPrimaryConstraintAnchor(in GoalSpec effectiveGoal, in HardConstraintBuffer hardConstraints, out Vector2 anchorXZ)
    {
        if (effectiveGoal.Kind is GoalKind.PointAnchor or GoalKind.SoakDisk or GoalKind.SoakCorridor)
        {
            anchorXZ = effectiveGoal.TargetPosition;
            return true;
        }

        for (var i = 0; i < hardConstraints.Count; i++)
        {
            var entry = hardConstraints[i];
            if (entry.Priority >= HardConstraintPriority.Normal
                && entry.Goal.Kind is GoalKind.PointAnchor or GoalKind.SoakDisk or GoalKind.SoakCorridor)
            {
                anchorXZ = entry.Goal.TargetPosition;
                return true;
            }
        }

        anchorXZ = Vector2.Zero;
        return false;
    }

    private static float ComputeGoalDistance(in GoalSpec goal, Vector2 pos)
    {
        switch (goal.Kind)
        {
            case GoalKind.PointAnchor:
            case GoalKind.SoakDisk:
                return MathF.Max(0f, Vector2.Distance(pos, goal.TargetPosition) - MathF.Max(goal.DeadbandYalms, goal.MaxRangeYalms));
            case GoalKind.SoakCorridor:
            {
                var fwd = MechanicsMath.DirectionFromFacing(goal.TargetFacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var rel = pos - goal.TargetPosition;
                var along = Vector2.Dot(rel, fwd);
                var lateral = Vector2.Dot(rel, right);
                var dAlong = along < goal.MinRangeYalms
                    ? (goal.MinRangeYalms - along)
                    : (along > goal.CorridorLengthYalms ? (along - goal.CorridorLengthYalms) : 0f);
                var dLat = MathF.Max(0f, MathF.Abs(lateral) - goal.MaxRangeYalms);
                return MathF.Sqrt((dAlong * dAlong) + (dLat * dLat));
            }
            case GoalKind.StayOutside:
                return MathF.Max(0f, goal.MinRangeYalms - Vector2.Distance(pos, goal.TargetPosition));
            case GoalKind.NpcOracleGoal:
                return MathF.Max(0f, Vector2.Distance(pos, goal.TargetPosition) - goal.DeadbandYalms);
            case GoalKind.MeleeTargetRing:
            case GoalKind.RangedCircle:
            case GoalKind.PositionalSector:
            {
                var d = Vector2.Distance(pos, goal.TargetPosition);
                if (d > goal.MaxRangeYalms)
                    return d - goal.MaxRangeYalms;
                if (d < goal.MinRangeYalms)
                    return goal.MinRangeYalms - d;
                return 0f;
            }
            default:
                return 0f;
        }
    }

    /// <summary>校验指定位置是否满足当前所有活跃分支安全区。</summary>
    internal static bool AreActiveBranchesSatisfied(
        EncounterMechanicSink? sink,
        in CombatObjectiveFrameOutput objective,
        Vector2 pointXZ)
    {
        var choreoRegions = objective.ChoreographyBranchRegions;
        return AreActiveBranchesSatisfiedCore(
            sink,
            objective.HasChoreographyBranchRegions,
            in choreoRegions,
            objective.ChoreographyBranchMask,
            pointXZ);
    }

    private static bool AreActiveBranchesSatisfiedCore(
        EncounterMechanicSink? sink,
        bool hasChoreographyBranchRegions,
        in BranchSafeRegionBuffer8 choreographyBranchRegions,
        byte choreographyBranchMask,
        Vector2 pointXZ)
    {
        var sinkMask = sink?.ActiveBranchMask ?? (byte)0;
        var mask = sinkMask != 0 ? sinkMask : choreographyBranchMask;
        if (mask == 0)
            return true;

        var useChoreo = sinkMask == 0 && hasChoreographyBranchRegions;
        var regions = sink is not null ? sink.BranchRegions : ReadOnlySpan<BranchSafeRegion>.Empty;
        for (var b = 0; b < 8; b++)
        {
            if ((mask & (1 << b)) == 0)
                continue;
            if (useChoreo)
            {
                if (choreographyBranchRegions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
                    return false;
            }
            else if (b < regions.Length && regions[b].DistanceToSafeRegion(pointXZ) > 0.05f)
                return false;
        }

        return true;
    }

    private static float ComputeMaxActiveBranchDistance(
        EncounterMechanicSink? sink,
        bool hasChoreographyBranchRegions,
        in BranchSafeRegionBuffer8 choreographyBranchRegions,
        byte choreographyBranchMask,
        Vector2 pointXZ)
    {
        var sinkMask = sink?.ActiveBranchMask ?? (byte)0;
        var mask = sinkMask != 0 ? sinkMask : choreographyBranchMask;
        if (mask == 0)
            return 0f;

        var useChoreo = sinkMask == 0 && hasChoreographyBranchRegions;
        var regions = sink is not null ? sink.BranchRegions : ReadOnlySpan<BranchSafeRegion>.Empty;
        var maxDist = 0f;
        for (var b = 0; b < 8; b++)
        {
            if ((mask & (1 << b)) == 0)
                continue;
            var d = useChoreo
                ? choreographyBranchRegions[b].DistanceToSafeRegion(pointXZ)
                : (b < regions.Length ? regions[b].DistanceToSafeRegion(pointXZ) : 0f);
            if (d > maxDist)
                maxDist = d;
        }
        return maxDist;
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
