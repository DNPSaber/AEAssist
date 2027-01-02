using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// L2 局部连续解析精修与切线拉直器（自 HybridAvoidanceSolver 拆离）。
/// </summary>
internal static class AnalyticRefiner
{
    public static int RefineCorridor(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        in GoalSpec goal,
        float speed,
        float nowSec,
        in SolverConfig cfg,
        out bool failedNarrowGap,
        out int failFromCell,
        out int failToCell,
        float earliestThreatSec = float.PositiveInfinity,
        float minHorizonEndSec = float.NegativeInfinity,
        bool allowPreActiveCrossing = false)
    {
        var emptyHard = HardConstraintBuffer.Empty;
        var inactiveValue = CombatValueField.None;
        return RefineCorridor(
            ws, in domain, startPos, in goal, in emptyHard, in inactiveValue,
            useLayeredObjective: false, inActiveStationAnchor: goal.IsInActiveStationAnchor,
            speed, nowSec, in cfg, out failedNarrowGap, out failFromCell, out failToCell, earliestThreatSec, minHorizonEndSec, allowPreActiveCrossing);
    }

    public static int RefineCorridor(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        bool inActiveStationAnchor,
        float speed,
        float nowSec,
        in SolverConfig cfg,
        out bool failedNarrowGap,
        out int failFromCell,
        out int failToCell,
        float earliestThreatSec = float.PositiveInfinity,
        float minHorizonEndSec = float.NegativeInfinity,
        bool allowPreActiveCrossing = false)
    {
        failedNarrowGap = false;
        failFromCell = -1;
        failToCell = -1;

        var len = ws.CorridorLength;
        if (len <= 0)
            return 0;

        var effSpeed = speed > 0.1f ? speed : cfg.DefaultPlayerSpeedYalmsPerSec;
        var wpCount = 0;
        var anchor = startPos;
        var anchorTime = 0f;
        var hasLastClear = false;
        var hasWaited = false;
        var hasObstacleDomain = domain.Arena.Kind == ArenaBoundsKind.Composite || domain.FloorGrid is { HasData: true };
        var startOccupiedDelayedMask = 0UL;
        var losHazardMask = 0UL;
        var hLim = Math.Min(ws.ActiveHazardCount, 64);
        for (var hi = 0; hi < hLim; hi++)
        {
            ref readonly var hz = ref ws.Hazards[hi];
            var hBit = 1UL << hi;
            if (hz.Kind == HazardKind.LineOfSight)
                losHazardMask |= hBit;
            if (!hz.IsMovingOrRotating
                && hz.Kind != HazardKind.KnockbackPreImage
                && !hz.IsInvertedSafeZone
                && hz.StartSec > nowSec + 1e-4f
                && (hz.SignedDistanceAt(startPos, hz.StartSec) - cfg.SafetyMarginYalms) < 0f)
            {
                startOccupiedDelayedMask |= hBit;
            }
        }
        var continueDelayedMask = startOccupiedDelayedMask | losHazardMask;
        var lastClearPt = startPos;
        var lastClearRelT = 0f;

        for (var i = 1; i < len && wpCount < SolverWorkspace.MaxWaypoints; i++)
        {
            var isLast = i == len - 1;
            var relT = ws.CorridorArrivalTimes[i];
            var departT = ws.CorridorDepartTimes[i];
            var cellCenter = CoarseSippPlanner.GetCellCenter(ws, ws.CorridorCells[i]);
            var isOutsideRecoveryIntermediate = !isLast && !domain.Arena.IsUnbounded && !ws.Cells[ws.CorridorCells[i]].IsWalkable;
            var pt = isOutsideRecoveryIntermediate ? cellCenter : domain.ClampWalkable(cellCenter, nowSec + relT);
            // 圆洞等内凹边界附近的中继格若紧贴边缘（<0.30y），相邻折线弦会切入不可通行域；尝试外推 0.30y 留出弧弦余量。
            if (!isLast && !isOutsideRecoveryIntermediate && !domain.ContainsWalkable(cellCenter, nowSec + relT, extraMargin: 0.30f))
            {
                var pushed = domain.ClampWalkable(cellCenter, nowSec + relT, extraMargin: 0.30f);
                if (domain.ContainsWalkable(pushed, nowSec + relT))
                    pt = pushed;
            }
            // 中间走廊格保留 SIPP 格心做拉直，避免梯度精修把拐点拉入障碍边沿；仅终点格做解析精修。
            var willWaitThisStep = departT > ws.CorridorArrivalTimes[i - 1] + 0.05f;
            var estRelT = (hasObstacleDomain && !hasWaited && !willWaitThisStep)
                ? anchorTime + (Vector2.Distance(anchor, pt) / effSpeed)
                : relT;
            var candidate = isLast
                ? RefinePoint(ws, in domain, pt, startPos, in goal, in hardConstraints, in combatValue, useLayeredObjective, inActiveStationAnchor, nowSec + estRelT, cfg, earliestThreatSec, minHorizonEndSec)
                : pt;

            // 若 SIPP 在上一格插入了等待窗口，不得跨等待点做直线拉直，须先落位等待点再从 departT 出发校验。
            if (willWaitThisStep)
            {
                hasWaited = true;
                // 仅当等待至 departT 后仍能在剩余时间 (relT - departT) 内以实际移速抵达 candidate 时，才允许把等待点拉回 anchor。
                var anchorToCandTravelSec = Vector2.Distance(anchor, candidate) / effSpeed;
                var canWaitAtAnchor = hasLastClear
                    && anchorToCandTravelSec <= MathF.Max(0f, relT - departT) + 0.05f
                    && domain.ContainsWalkable(anchor, nowSec + anchorTime)
                    && domain.ContainsWalkable(anchor, nowSec + departT)
                    && EvaluateMinSdfWithDynamicSweep(ws, anchor, nowSec + anchorTime, nowSec + departT, cfg) >= 0f
                    && IsSegmentClear(ws, in domain, anchor, candidate, nowSec + departT, nowSec + relT, cfg, requireEndWalkable: !isOutsideRecoveryIntermediate);

                if (canWaitAtAnchor)
                {
                    ws.Waypoints[wpCount] = anchor;
                    ws.WaypointArriveTimes[wpCount] = anchorTime;
                    ws.WaypointDepartTimes[wpCount] = departT;
                    ws.WaypointModes[wpCount] = TrajectoryMoveMode.Wait;
                    wpCount++;
                    hasLastClear = false;
                    if (wpCount >= SolverWorkspace.MaxWaypoints)
                        break;
                }
                else if (hasLastClear)
                {
                    ws.Waypoints[wpCount] = lastClearPt;
                    ws.WaypointArriveTimes[wpCount] = lastClearRelT;
                    ws.WaypointDepartTimes[wpCount] = departT;
                    ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
                    wpCount++;
                    anchor = lastClearPt;
                    hasLastClear = false;
                    if (wpCount >= SolverWorkspace.MaxWaypoints)
                        break;
                }
                else if (i == 1)
                {
                    var canWaitHere = domain.ContainsWalkable(anchor, nowSec + anchorTime)
                        && domain.ContainsWalkable(anchor, nowSec + departT)
                        && EvaluateMinSdfWithDynamicSweep(ws, anchor, nowSec + anchorTime, nowSec + departT, cfg) >= 0f;
                    if (!canWaitHere)
                    {
                        failedNarrowGap = true;
                        failFromCell = ws.CorridorCells[0];
                        failToCell = ws.CorridorCells[1];
                        return 0;
                    }
                    ws.Waypoints[wpCount] = anchor;
                    ws.WaypointArriveTimes[wpCount] = anchorTime;
                    ws.WaypointDepartTimes[wpCount] = departT;
                    ws.WaypointModes[wpCount] = TrajectoryMoveMode.Wait;
                    wpCount++;
                    if (wpCount >= SolverWorkspace.MaxWaypoints)
                        break;
                }
                else if (wpCount > 0)
                {
                    ws.WaypointDepartTimes[wpCount - 1] = MathF.Max(ws.WaypointDepartTimes[wpCount - 1], departT);
                }
                anchorTime = departT;
            }

            // 检查是否可通过直线切线跳过中间格，并记录最近可达拐点供拐弯处拉直使用。
            var allowDelayedHere = anchorTime <= 1e-4f
                || (!hasWaited && (hasObstacleDomain ? continueDelayedMask != 0UL : losHazardMask != 0UL));
            var delayedMaskHere = anchorTime <= 1e-4f || !hasObstacleDomain
                ? ulong.MaxValue
                : continueDelayedMask;
            var segEndRelT = hasObstacleDomain && !hasWaited ? anchorTime + (Vector2.Distance(anchor, candidate) / effSpeed) : relT;
            if (IsSegmentClear(ws, in domain, anchor, candidate, nowSec + anchorTime, nowSec + segEndRelT, cfg, requireEndWalkable: !isOutsideRecoveryIntermediate, allowDelayedSnapshotEscape: allowDelayedHere, allowPreActiveCrossing: allowPreActiveCrossing && anchorTime <= 1e-4f, requireExitDelayedByEnd: isLast || !hasObstacleDomain, allowedDelayedHazardMask: delayedMaskHere, obstacleDetourDelayedMask: startOccupiedDelayedMask, enforceCushionStartDeadline: anchorTime > 1e-4f))
            {
                lastClearPt = candidate;
                lastClearRelT = segEndRelT;
                hasLastClear = true;
                if (isLast)
                {
                    ws.Waypoints[wpCount] = candidate;
                    ws.WaypointArriveTimes[wpCount] = segEndRelT;
                    ws.WaypointDepartTimes[wpCount] = segEndRelT;
                    ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
                    wpCount++;
                    anchor = candidate;
                    anchorTime = segEndRelT;
                    hasLastClear = false;
                }
                continue;
            }

            if (hasLastClear)
            {
                ws.Waypoints[wpCount] = lastClearPt;
                ws.WaypointArriveTimes[wpCount] = lastClearRelT;
                ws.WaypointDepartTimes[wpCount] = lastClearRelT;
                ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
                wpCount++;
                anchor = lastClearPt;
                anchorTime = lastClearRelT;
                hasLastClear = false;

                if (wpCount >= SolverWorkspace.MaxWaypoints)
                    break;

                allowDelayedHere = anchorTime <= 1e-4f
                    || (!hasWaited && (hasObstacleDomain ? continueDelayedMask != 0UL : losHazardMask != 0UL));
                delayedMaskHere = anchorTime <= 1e-4f || !hasObstacleDomain
                    ? ulong.MaxValue
                    : continueDelayedMask;
                segEndRelT = hasObstacleDomain && !hasWaited ? anchorTime + (Vector2.Distance(anchor, candidate) / effSpeed) : relT;
                if (IsSegmentClear(ws, in domain, anchor, candidate, nowSec + anchorTime, nowSec + segEndRelT, cfg, requireEndWalkable: !isOutsideRecoveryIntermediate, allowDelayedSnapshotEscape: allowDelayedHere, allowPreActiveCrossing: allowPreActiveCrossing && anchorTime <= 1e-4f, requireExitDelayedByEnd: isLast || !hasObstacleDomain, allowedDelayedHazardMask: delayedMaskHere, obstacleDetourDelayedMask: startOccupiedDelayedMask, enforceCushionStartDeadline: anchorTime > 1e-4f))
                {
                    lastClearPt = candidate;
                    lastClearRelT = segEndRelT;
                    hasLastClear = true;
                    if (isLast)
                    {
                        ws.Waypoints[wpCount] = candidate;
                        ws.WaypointArriveTimes[wpCount] = segEndRelT;
                        ws.WaypointDepartTimes[wpCount] = segEndRelT;
                        ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
                        wpCount++;
                        hasLastClear = false;
                    }
                    continue;
                }
            }

            // 终点经梯度精修后若被窄缝阻挡，回退至未精修的走廊终点格心，避免精修破坏可行 SIPP 走廊。
            allowDelayedHere = anchorTime <= 1e-4f
                || (!hasWaited && (hasObstacleDomain ? continueDelayedMask != 0UL : losHazardMask != 0UL));
            delayedMaskHere = anchorTime <= 1e-4f || !hasObstacleDomain
                ? ulong.MaxValue
                : continueDelayedMask;
            if (isLast && candidate != pt)
            {
                var ptEndRelT = hasObstacleDomain && !hasWaited ? anchorTime + (Vector2.Distance(anchor, pt) / effSpeed) : relT;
                if (IsSegmentClear(ws, in domain, anchor, pt, nowSec + anchorTime, nowSec + ptEndRelT, cfg, allowDelayedSnapshotEscape: allowDelayedHere, allowPreActiveCrossing: allowPreActiveCrossing && anchorTime <= 1e-4f, requireExitDelayedByEnd: true, allowedDelayedHazardMask: delayedMaskHere, obstacleDetourDelayedMask: startOccupiedDelayedMask, enforceCushionStartDeadline: anchorTime > 1e-4f))
                {
                    ws.Waypoints[wpCount] = pt;
                    ws.WaypointArriveTimes[wpCount] = ptEndRelT;
                    ws.WaypointDepartTimes[wpCount] = ptEndRelT;
                    ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
                    wpCount++;
                    hasLastClear = false;
                    continue;
                }
            }

            failedNarrowGap = true;
            failFromCell = ws.CorridorCells[i - 1];
            failToCell = ws.CorridorCells[i];
            return 0;
        }

        if (wpCount == 0 && len > 0)
        {
            var lastCell = ws.CorridorCells[len - 1];
            var lastCenter = CoarseSippPlanner.GetCellCenter(ws, lastCell);
            var lastRelT = ws.CorridorArrivalTimes[len - 1];
            var refined = RefinePoint(ws, in domain, lastCenter, startPos, in goal, in hardConstraints, in combatValue, useLayeredObjective, inActiveStationAnchor, nowSec + lastRelT, cfg, earliestThreatSec, minHorizonEndSec);
            var chosen = refined;
            var fallbackRelT = hasObstacleDomain && !hasWaited ? Vector2.Distance(startPos, chosen) / effSpeed : lastRelT;
            if (!IsSegmentClear(ws, in domain, startPos, chosen, nowSec, nowSec + fallbackRelT, cfg, allowDelayedSnapshotEscape: true, allowPreActiveCrossing: allowPreActiveCrossing, obstacleDetourDelayedMask: startOccupiedDelayedMask))
            {
                var clampedCenter = domain.ClampWalkable(lastCenter, nowSec + lastRelT);
                var clampedRelT = hasObstacleDomain && !hasWaited ? Vector2.Distance(startPos, clampedCenter) / effSpeed : lastRelT;
                if (IsSegmentClear(ws, in domain, startPos, clampedCenter, nowSec, nowSec + clampedRelT, cfg, allowDelayedSnapshotEscape: true, allowPreActiveCrossing: allowPreActiveCrossing, obstacleDetourDelayedMask: startOccupiedDelayedMask))
                {
                    chosen = clampedCenter;
                    fallbackRelT = clampedRelT;
                }
                else
                {
                    failedNarrowGap = true;
                    failFromCell = lastCell;
                    failToCell = lastCell;
                    return 0;
                }
            }
            ws.Waypoints[wpCount] = chosen;
            ws.WaypointArriveTimes[wpCount] = fallbackRelT;
            ws.WaypointDepartTimes[wpCount] = fallbackRelT;
            ws.WaypointModes[wpCount] = TrajectoryMoveMode.Run;
            wpCount++;
        }

        ws.WaypointCount = wpCount;
        return wpCount;
    }

    public static Vector2 RefinePoint(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 seed,
        Vector2 selfPos,
        in GoalSpec goal,
        float evalTimeSec,
        in SolverConfig cfg,
        float earliestThreatSec = float.PositiveInfinity,
        float minHorizonEndSec = float.NegativeInfinity,
        bool allowPreActiveCrossing = false)
    {
        var emptyHard = HardConstraintBuffer.Empty;
        var inactiveValue = CombatValueField.None;
        return RefinePoint(
            ws, in domain, seed, selfPos, in goal, in emptyHard, in inactiveValue,
            useLayeredObjective: false, inActiveStationAnchor: goal.IsInActiveStationAnchor,
            evalTimeSec, in cfg, earliestThreatSec, minHorizonEndSec);
    }

    public static Vector2 RefinePoint(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 seed,
        Vector2 selfPos,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        bool inActiveStationAnchor,
        float evalTimeSec,
        in SolverConfig cfg,
        float earliestThreatSec = float.PositiveInfinity,
        float minHorizonEndSec = float.NegativeInfinity,
        bool allowPreActiveCrossing = false)
    {
        var p = domain.ClampWalkable(seed, evalTimeSec);
        var horizonEndSec = evalTimeSec + MathF.Max(0.1f, cfg.TerminalDwellSec);
        if (float.IsFinite(earliestThreatSec) && earliestThreatSec > evalTimeSec)
            horizonEndSec = MathF.Max(horizonEndSec, earliestThreatSec + 0.1f);
        if (float.IsFinite(minHorizonEndSec) && minHorizonEndSec > horizonEndSec)
            horizonEndSec = minHorizonEndSec;
        var deadbandPad = MathF.Max(0f, cfg.ArrivalDeadbandYalms);
        var selfInHazard = ws.ActiveHazardCount > 0
            && EvaluateMinSdfWithDynamicSweep(ws, selfPos, evalTimeSec, horizonEndSec, cfg) < 0f;
        var preserveTightCombatMargin = combatValue.IsActive && (!selfInHazard || cfg.TurretModeEnabled);
        var pushMargin = cfg.SafetyMarginYalms + (preserveTightCombatMargin ? 0.08f : deadbandPad + 0.05f);
        var minAcceptSdf = preserveTightCombatMargin ? 0.05f : deadbandPad + 0.05f;
        const float step = 0.25f;

        for (var iter = 0; iter < 6; iter++)
        {
            Vector2 grad;
            if (useLayeredObjective || combatValue.IsActive)
            {
                grad = hardConstraints.ComputeGradient(p, selfPos, inActiveStationAnchor, evalTimeSec)
                    + (combatValue.IsActive ? combatValue.ComputeGradient(p, selfPos) : goal.ComputeGradient(p, selfPos));
            }
            else
            {
                grad = goal.ComputeGradient(p, selfPos);
            }
            if (grad.LengthSquared() > 1e-6f)
            {
                var next = domain.ClampWalkable(p - (Vector2.Normalize(grad) * (step * (1f - (iter * 0.1f)))), evalTimeSec);
                if (EvaluateMinSdfWithDynamicSweep(ws, next, evalTimeSec, horizonEndSec, cfg) >= minAcceptSdf)
                    p = next;
            }

            // 若当前点在评估与威胁视界内侵入危险区，沿最短逃生投影推离（含即将生效的未来危险）。
            var worstSdf = float.PositiveInfinity;
            var worstIdx = -1;
            var worstEvalSec = evalTimeSec;
            for (var h = 0; h < ws.ActiveHazardCount; h++)
            {
                ref readonly var hz = ref ws.Hazards[h];
                if (hz.EndSec <= evalTimeSec || hz.StartSec - cfg.SnapshotCushionSec > horizonEndSec)
                    continue;
                var hEvalSec = MathF.Max(evalTimeSec, MathF.Min(hz.StartSec, horizonEndSec));
                var sdf = hz.SignedDistanceAt(p, hEvalSec) - cfg.SafetyMarginYalms;
                if (sdf < worstSdf) { worstSdf = sdf; worstIdx = h; worstEvalSec = hEvalSec; }
            }
            if (worstIdx >= 0 && worstSdf < 0f)
                p = domain.ClampWalkable(ws.Hazards[worstIdx].AtTime(worstEvalSec).ProjectOutside(p, pushMargin), worstEvalSec);
        }
        return p;
    }

    private static float EvaluateMinSdfWithDynamicSweep(SolverWorkspace ws, Vector2 p, float evalTimeSec, float horizonEndSec, in SolverConfig cfg)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= evalTimeSec || h.StartSec - cfg.SnapshotCushionSec > horizonEndSec)
                continue;

            var winStart = MathF.Max(evalTimeSec, h.StartSec);
            var winEnd = MathF.Min(horizonEndSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                minSdf = MathF.Min(minSdf, HazardSweep.EvaluateMinSdf(in h, p, winStart, winEnd, cfg.SafetyMarginYalms) - cfg.SafetyMarginYalms);
                continue;
            }

            var hEvalSec = MathF.Max(evalTimeSec, MathF.Min(h.StartSec, horizonEndSec));
            var sdf = h.SignedDistanceAt(p, hEvalSec) - cfg.SafetyMarginYalms;
            minSdf = float.IsNaN(sdf) ? float.NegativeInfinity : MathF.Min(minSdf, sdf);
        }
        return minSdf;
    }

    public static bool IsSegmentClear(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 a,
        Vector2 b,
        float startTimeSec,
        float endTimeSec,
        in SolverConfig cfg,
        bool requireEndWalkable = true,
        bool allowDelayedSnapshotEscape = false,
        bool allowNonMonotonicFiniteExit = false,
        int boundaryExitCircle = -1,
        float? slideDurationSec = null,
        bool allowPreActiveCrossing = false,
        bool requireExitDelayedByEnd = true,
        ulong allowedDelayedHazardMask = ulong.MaxValue,
        ulong obstacleDetourDelayedMask = 0UL,
        bool enforceCushionStartDeadline = false)
    {
        var clearThreshold = slideDurationSec.HasValue ? 0f : -0.01f;
        var dist = Vector2.Distance(a, b);
        if (!float.IsFinite(dist))
            return false;
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var startWalkable = domain.ContainsWalkable(a, startTimeSec);
        if (startWalkable && CrossesRectangularHole(domain.Arena, a, b))
            return false;
        var enteredWalkable = startWalkable;
        var hasBoundedArena = !domain.Arena.IsUnbounded;
        var prevOutsideSigned = hasBoundedArena
            ? domain.Arena.SignedDistanceInside(a, applyPlayerInset: false)
            : 0f;
        var floorGrid = domain.FloorGrid is { HasData: true } activeFg ? activeFg : null;
        var isEffectiveUnbounded = domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded;
        if (floorGrid is not null && !floorGrid.IsSegmentClearOfTerrain(a, b, isEffectiveUnbounded, allowExitStartBlocked: !startWalkable))
            return false;
        var leftBlockedFloor = floorGrid is null || floorGrid.GetCellState(a) != DynamicFloorCellState.Blocked;
        var hazardCount = Math.Min(ws.ActiveHazardCount, 64);

        // 记录起点已身处其中的活跃危险（以及允许自当前站位出发的途中激活延迟快照 AoE）：
        // 1. 起点已处于快照窗内：允许沿 SDF 单调改善逃离，仍严禁踏入其他活跃危险；
        // 2. 途中才跨入快照缓冲窗（allowDelayedSnapshotEscape）：须持续单调远离且在真实快照 StartSec 前彻底脱出。
        var startOccupiedMask = 0UL;
        var startRawOutsideMask = 0UL;
        var delayedOccupiedMask = 0UL;
        var startCushionDeadlineMask = 0UL;
        var finiteExitAllowedMask = 0UL;
        var boundaryExitMask = 0UL;
        Span<float> startOccSdf = stackalloc float[64];
        Span<float> prevOccSdf = stackalloc float[64];
        var duration = endTimeSec - startTimeSec;
        var activationDuration = slideDurationSec ?? duration;
        for (var i = 0; i < hazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= startTimeSec || h.StartSec - cfg.SnapshotCushionSec > endTimeSec)
                continue;
            var bit = 1UL << i;
            var activeAtStart = h.StartSec - cfg.SnapshotCushionSec <= startTimeSec;
            var activatesMidWalk = allowDelayedSnapshotEscape
                && (allowedDelayedHazardMask & bit) != 0UL
                && !activeAtStart
                && h.StartSec - cfg.SnapshotCushionSec <= endTimeSec
                && h.StartSec > startTimeSec;

            if (activeAtStart || activatesMidWalk)
            {
                var checkSec0 = activeAtStart || !h.IsMovingOrRotating
                    ? startTimeSec
                    : MathF.Max(startTimeSec, h.StartSec - cfg.SnapshotCushionSec);
                var rawSdf0 = h.SignedDistanceAt(a, checkSec0);
                var sdf0 = rawSdf0 - cfg.SafetyMarginYalms;
                // 静态未来 AoE 若步行路径在快照缓冲窗起点（StartSec - SnapshotCushionSec）前已彻底脱出，
                // 则交给下方 [subA, subB] 活跃子段连续校验与活跃期步进校验即可，与起点在圈外时一致，不再在未激活期误拒直穿。
                var clearsBeforeActiveWindow = false;
                if (sdf0 < clearThreshold && activatesMidWalk && !slideDurationSec.HasValue && !h.IsMovingOrRotating && duration > 1e-4f)
                {
                    var activeStartSec = h.StartSec - cfg.SnapshotCushionSec;
                    if (activeStartSec > startTimeSec && activeStartSec <= endTimeSec)
                    {
                        var preFrac = Math.Clamp((activeStartSec - startTimeSec) / duration, 0f, 1f);
                        var prePos = Vector2.Lerp(a, b, preFrac);
                        var preSdf = h.SignedDistanceAt(prePos, activeStartSec) - cfg.SafetyMarginYalms;
                        if (float.IsFinite(preSdf) && preSdf >= clearThreshold)
                            clearsBeforeActiveWindow = true;
                    }
                }
                if (sdf0 < clearThreshold && !clearsBeforeActiveWindow)
                {
                    startOccupiedMask |= bit;
                    if (rawSdf0 >= 0f)
                        startRawOutsideMask |= bit;
                    if (activatesMidWalk)
                        delayedOccupiedMask |= bit;
                    if (enforceCushionStartDeadline
                        && activeAtStart
                        && startTimeSec < h.StartSec
                        && !h.IsInvertedSafeZone
                        && !h.IsContinuousAvoidance)
                    {
                        startCushionDeadlineMask |= bit;
                    }
                    if ((activatesMidWalk || slideDurationSec.HasValue) && h.StartSec > startTimeSec && h.StartSec <= endTimeSec)
                    {
                        var actFrac = activationDuration > 1e-4f
                            ? Math.Clamp((h.StartSec - startTimeSec) / activationDuration, 0f, 1f)
                            : 0f;
                        var actPos = Vector2.Lerp(a, b, actFrac);
                        var actSdf = h.SignedDistanceAt(actPos, h.StartSec) - cfg.SafetyMarginYalms;
                        if (float.IsNaN(actSdf) || actSdf < clearThreshold)
                            return false;
                    }
                    // 贴着弧形墙面时，通往出口的弦会先靠近圆心。仅放宽这个已踩中的静态圆，
                    // 其余危险的单调性、进入和折返限制仍然生效。
                    if (i == boundaryExitCircle && activeAtStart && h.Kind == HazardKind.Circle
                        && !h.IsMovingOrRotating && h.SignedDistance(b) >= cfg.SafetyMarginYalms)
                    {
                        boundaryExitMask = bit;
                        finiteExitAllowedMask |= bit;
                    }
                    if (allowNonMonotonicFiniteExit
                        && (h.EndSec - h.StartSec) <= 15.0f
                        && endTimeSec < h.EndSec - 1e-4f
                        && (h.SignedDistanceAt(b, endTimeSec) - cfg.SafetyMarginYalms) >= clearThreshold)
                    {
                        finiteExitAllowedMask |= bit;
                    }
                    startOccSdf[i] = sdf0;
                    prevOccSdf[i] = sdf0;
                }
                else if (activeAtStart && h.EndSec > startTimeSec && h.EndSec < endTimeSec && endTimeSec > startTimeSec + 1e-4f)
                {
                    // 防止均匀采样步长（约 0.35y / 58ms）跳过即将结束的活跃危险区，导致提前跨入其安全边距（如剩 50ms 的 AoE）。
                    var tEnd = (h.EndSec - startTimeSec) / (endTimeSec - startTimeSec);
                    var pAtEnd = Vector2.Lerp(a, b, tEnd);
                    var sdfAtEnd = h.SignedDistanceAt(pAtEnd, h.EndSec - 1e-4f) - cfg.SafetyMarginYalms;
                    if (sdfAtEnd < clearThreshold)
                        return false;
                }
            }

            if (!h.IsMovingOrRotating && h.Kind != HazardKind.KnockbackPreImage && h.DangerWeight > 0f)
            {
                var subA = a;
                var subB = b;
                if (duration > 1e-4f)
                {
                    var activeStart = MathF.Max(startTimeSec, h.StartSec - cfg.SnapshotCushionSec);
                    var activeEnd = MathF.Min(endTimeSec, h.EndSec);
                    if (activeEnd < activeStart)
                        continue;
                    subA = Vector2.Lerp(a, b, Math.Clamp((activeStart - startTimeSec) / duration, 0f, 1f));
                    subB = Vector2.Lerp(a, b, Math.Clamp((activeEnd - startTimeSec) / duration, 0f, 1f));
                }

                if ((startOccupiedMask & bit) == 0UL)
                {
                    if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, subA, subB) - cfg.SafetyMarginYalms < clearThreshold)
                        return false;
                }
                else if ((startRawOutsideMask & bit) != 0UL && (boundaryExitMask & bit) == 0UL)
                {
                    if (HazardSegmentGeometry.ComputeMinSignedDistance(in h, subA, subB) < 0f)
                        return false;
                }
            }
        }

        var activeOccupiedMask = startOccupiedMask;
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = s == 0 ? a : (s == steps ? b : Vector2.Lerp(a, b, t));
            var evalSec = s == 0 ? startTimeSec : (s == steps ? endTimeSec : startTimeSec + ((endTimeSec - startTimeSec) * t));
            if (enteredWalkable)
            {
                if (!domain.ContainsWalkable(p, evalSec))
                    return false;
            }
            else if (domain.ContainsWalkable(p, evalSec))
            {
                enteredWalkable = true;
                leftBlockedFloor = true;
            }
            else
            {
                if (s == steps)
                {
                    if (requireEndWalkable)
                        return false;
                    if (floorGrid is not null && floorGrid.GetCellState(p) == DynamicFloorCellState.Blocked)
                        return false;
                }
                if (s > 0)
                {
                    if (hasBoundedArena)
                    {
                        var curOutsideSigned = domain.Arena.SignedDistanceInside(p, applyPlayerInset: false);
                        if (curOutsideSigned < prevOutsideSigned - 0.05f)
                            return false;
                        prevOutsideSigned = curOutsideSigned;
                    }
                    if (floorGrid is not null)
                    {
                        var cellState = floorGrid.GetCellState(p);
                        if (cellState == DynamicFloorCellState.Blocked)
                        {
                            if (leftBlockedFloor)
                                return false;
                        }
                        else
                        {
                            leftBlockedFloor = true;
                        }
                    }
                }
            }

            if (activeOccupiedMask == 0UL)
            {
                if (EvaluateMinSdf(ws, p, evalSec, cfg) < clearThreshold)
                    return false;
                continue;
            }

            for (var i = 0; i < hazardCount; i++)
            {
                ref readonly var h = ref ws.Hazards[i];
                var bit = 1UL << i;
                if ((activeOccupiedMask & delayedOccupiedMask & bit) != 0UL)
                {
                    var delayCheckSec = h.IsMovingOrRotating
                        ? MathF.Max(evalSec, h.StartSec - cfg.SnapshotCushionSec)
                        : evalSec;
                    var sdfDelayed = h.SignedDistanceAt(p, delayCheckSec) - cfg.SafetyMarginYalms;
                    // 存在紧迫硬目标（如核心熔毁放完中心黄圈后去八方分散）时，允许步行在尚未进入快照缓冲窗（StartSec - SnapshotCushionSec）
                    // 前先直线穿过静态未来 AoE 集群，进入缓冲窗后再严格单调远离并在 StartSec 前彻底脱出；
                    // 绕不可通行掩体/圆洞外侧跑向 LoS 阴影时，在快照缓冲窗前同样允许 SDF 短暂非单调（仍须在 StartSec 时彻底安全脱出）。
                    var allowObstacleDetourBeforeCushion =
                        (domain.Arena.Kind == ArenaBoundsKind.Composite || domain.FloorGrid is { HasData: true })
                        && (obstacleDetourDelayedMask & bit) != 0UL;
                    var enforceMonotonic = !(h.Kind == HazardKind.LineOfSight && evalSec < (h.StartSec - cfg.SnapshotCushionSec) - 1e-4f)
                        && ((!allowPreActiveCrossing && !allowObstacleDetourBeforeCushion)
                            || slideDurationSec.HasValue
                            || h.IsMovingOrRotating
                            || evalSec >= (h.StartSec - cfg.SnapshotCushionSec) - 1e-4f);
                    if (s > 0 && enforceMonotonic && (finiteExitAllowedMask & bit) == 0UL && sdfDelayed < prevOccSdf[i] - 0.02f)
                        return false;
                    prevOccSdf[i] = sdfDelayed;
                    if (sdfDelayed >= clearThreshold)
                    {
                        activeOccupiedMask &= ~bit;
                        delayedOccupiedMask &= ~bit;
                    }
                    else if (evalSec >= h.StartSec - 1e-4f || evalSec >= h.EndSec)
                    {
                        return false;
                    }
                    continue;
                }

                if (h.EndSec <= evalSec || h.StartSec - cfg.SnapshotCushionSec > evalSec)
                    continue;

                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                if ((activeOccupiedMask & bit) == 0UL)
                {
                    if (sdf < clearThreshold)
                        return false;
                }
                else
                {
                    // 逃离已踩中的危险时须保持 SDF 单调不恶化；一旦脱出则立即清除位标志，禁止再次折返踩入。
                    if (s > 0 && (finiteExitAllowedMask & bit) == 0UL && sdf < prevOccSdf[i] - 0.02f)
                        return false;
                    prevOccSdf[i] = sdf;
                    if (sdf >= clearThreshold)
                    {
                        activeOccupiedMask &= ~bit;
                        startCushionDeadlineMask &= ~bit;
                    }
                    else if ((startCushionDeadlineMask & bit) != 0UL && evalSec >= h.StartSec - 1e-4f && h.EndSec > evalSec)
                    {
                        return false;
                    }
                }
            }
        }

        // 延迟快照途中逃生在走廊末段或单段直解时必须在段尾前彻底脱出，不得残留在快照缓冲窗内；
        // 多段走廊的中间拐点（requireExitDelayedByEnd == false）只要未越过 h.StartSec 且缓冲窗内单调远离，允许在下一段继续脱出。
        if (requireExitDelayedByEnd && (activeOccupiedMask & delayedOccupiedMask) != 0UL)
            return false;

        // 若终点仍未完全脱出某个起点已踩中的活跃危险，至少须有明确逃离进展。
        activeOccupiedMask &= ~boundaryExitMask;
        if (activeOccupiedMask != 0UL)
        {
            for (var i = 0; i < hazardCount; i++)
            {
                var bit = 1UL << i;
                if ((activeOccupiedMask & bit) != 0UL && prevOccSdf[i] <= startOccSdf[i] + 0.05f)
                    return false;
            }
        }

        return true;
    }

    internal static bool CrossesRectangularHole(in ArenaBounds arena, Vector2 a, Vector2 b)
    {
        if (arena.Kind != ArenaBoundsKind.Composite)
            return false;

        // 擦过圆角的弦可能落入离散采样间隙，此处按线段到矩形空洞的连续最短距离校验；允许切线贴边。
        var holes = arena.Holes.AsSpan();
        var min = Vector2.Min(a, b);
        var max = Vector2.Max(a, b);
        for (var i = 1; i < holes.Length; i++)
        {
            ref readonly var hole = ref holes[i];
            if (hole.Kind != ArenaBoundsKind.Rect)
                continue;
            if (hole.RotationRadians == 0f)
            {
                var gap = Vector2.Max(min - hole.Center, hole.Center - max);
                if (gap.X - hole.Param1 >= arena.PlayerEdgeInsetYalms || gap.Y - hole.Param2 >= arena.PlayerEdgeInsetYalms)
                    continue;
            }
            var clearance = HazardSegmentGeometry.ComputeRectMinSdf(
                a, b, hole.Center, hole.RotationRadians, hole.Param2, hole.Param1, hole.Param2);
            if (clearance < arena.PlayerEdgeInsetYalms - 1e-5f)
                return true;
        }
        return false;
    }

    /// <summary>仅校验线段在物理地形、场地边界与动态可行走域上是否直线畅通（不检验危险区 SDF，供紧急逃生点防跨崖校验）。</summary>
    public static bool IsWalkableSegmentClear(
        in WalkableDomain domain,
        Vector2 a,
        Vector2 b,
        float startTimeSec,
        float endTimeSec)
    {
        var dist = Vector2.Distance(a, b);
        if (!float.IsFinite(dist))
            return false;

        var startWalkable = domain.ContainsWalkable(a, startTimeSec);
        if (startWalkable && CrossesRectangularHole(domain.Arena, a, b))
            return false;
        var floorGrid = domain.FloorGrid is { HasData: true } activeFg ? activeFg : null;
        var isEffectiveUnbounded = domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded;
        if (floorGrid is not null && !floorGrid.IsSegmentClearOfTerrain(a, b, isEffectiveUnbounded, allowExitStartBlocked: !startWalkable))
            return false;

        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var enteredWalkable = startWalkable;
        var hasBoundedArena = !domain.Arena.IsUnbounded;
        var prevOutsideSigned = hasBoundedArena
            ? domain.Arena.SignedDistanceInside(a, applyPlayerInset: false)
            : 0f;
        var hasBoundedLearned = !domain.LearnedDeathwall.IsUnbounded;
        var prevLearnedOutsideSigned = hasBoundedLearned
            ? domain.LearnedDeathwall.SignedDistanceInside(a, applyPlayerInset: false)
            : 0f;
        var leftBlockedFloor = floorGrid is null || floorGrid.GetCellState(a) != DynamicFloorCellState.Blocked;

        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = s == 0 ? a : (s == steps ? b : Vector2.Lerp(a, b, t));
            var evalSec = s == 0 ? startTimeSec : (s == steps ? endTimeSec : startTimeSec + ((endTimeSec - startTimeSec) * t));
            if (enteredWalkable)
            {
                if (!domain.ContainsWalkable(p, evalSec))
                    return false;
            }
            else if (domain.ContainsWalkable(p, evalSec))
            {
                enteredWalkable = true;
                leftBlockedFloor = true;
            }
            else
            {
                if (s == steps)
                    return false;
                if (s > 0)
                {
                    if (hasBoundedArena)
                    {
                        var curOutsideSigned = domain.Arena.SignedDistanceInside(p, applyPlayerInset: false);
                        if (curOutsideSigned < prevOutsideSigned - 0.05f)
                            return false;
                        prevOutsideSigned = curOutsideSigned;
                    }
                    if (hasBoundedLearned)
                    {
                        var curLearnedSigned = domain.LearnedDeathwall.SignedDistanceInside(p, applyPlayerInset: false);
                        if (curLearnedSigned < prevLearnedOutsideSigned - 0.05f)
                            return false;
                        prevLearnedOutsideSigned = curLearnedSigned;
                    }
                    if (floorGrid is not null)
                    {
                        var cellState = floorGrid.GetCellState(p);
                        if (cellState == DynamicFloorCellState.Blocked)
                        {
                            if (leftBlockedFloor)
                                return false;
                        }
                        else
                        {
                            leftBlockedFloor = true;
                        }
                    }
                }
            }
        }

        return true;
    }

    /// <summary>沿 <paramref name="a"/> 指向 <paramref name="b"/> 的直线裁剪至首个物理悬崖/阻断格前的最远畅通可行走点。</summary>
    public static bool TryClampSegmentToWalkable(
        in WalkableDomain domain,
        Vector2 a,
        Vector2 b,
        float startTimeSec,
        float endTimeSec,
        out Vector2 clamped)
    {
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y))
        {
            clamped = a;
            return false;
        }

        var startWalkable = domain.ContainsWalkable(a, startTimeSec);
        if (!startWalkable)
        {
            var cand = domain.ClampWalkable(b, endTimeSec);
            if (domain.ContainsWalkable(cand, endTimeSec)
                && IsWalkableSegmentClear(in domain, a, cand, startTimeSec, endTimeSec))
            {
                clamped = cand;
                return true;
            }

            clamped = a;
            return false;
        }

        var dist = Vector2.Distance(a, b);
        if (dist <= 1e-4f)
        {
            clamped = a;
            return true;
        }

        var floorGrid = domain.FloorGrid is { HasData: true } activeFg ? activeFg : null;
        var isEffectiveUnbounded = domain.Arena.IsUnbounded && domain.LearnedDeathwall.IsUnbounded;
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var crossesHole = CrossesRectangularHole(domain.Arena, a, b);
        var lastGoodT = 0f;
        var lastGoodPt = a;

        for (var s = 1; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = s == steps ? b : Vector2.Lerp(a, b, t);
            var evalSec = s == steps ? endTimeSec : startTimeSec + ((endTimeSec - startTimeSec) * t);
            var stepOk = domain.ContainsWalkable(p, evalSec)
                && (!crossesHole || !CrossesRectangularHole(domain.Arena, lastGoodPt, p))
                && (floorGrid is null || floorGrid.IsSegmentClearOfTerrain(lastGoodPt, p, isEffectiveUnbounded, allowExitStartBlocked: false));
            if (stepOk)
            {
                lastGoodT = t;
                lastGoodPt = p;
                continue;
            }

            // 在最后一个可行走点与首个失败采样点间二分精修 4 次，贴近有效台面内缘而不越界。
            var lo = lastGoodT;
            var hi = t;
            for (var iter = 0; iter < 4; iter++)
            {
                var mid = (lo + hi) * 0.5f;
                var midPt = Vector2.Lerp(a, b, mid);
                var midSec = startTimeSec + ((endTimeSec - startTimeSec) * mid);
                var midOk = domain.ContainsWalkable(midPt, midSec)
                    && (!crossesHole || !CrossesRectangularHole(domain.Arena, lastGoodPt, midPt))
                    && (floorGrid is null || floorGrid.IsSegmentClearOfTerrain(lastGoodPt, midPt, isEffectiveUnbounded, allowExitStartBlocked: false));
                if (midOk)
                {
                    lo = mid;
                    lastGoodPt = midPt;
                }
                else
                {
                    hi = mid;
                }
            }
            break;
        }

        clamped = lastGoodPt;
        return true;
    }

    public static float EvaluateMinSdf(SolverWorkspace ws, Vector2 p, float evalTimeSec, in SolverConfig cfg)
    {
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= evalTimeSec || h.StartSec - cfg.SnapshotCushionSec > evalTimeSec)
                continue;
            minSdf = MathF.Min(minSdf, h.SignedDistanceAt(p, evalTimeSec) - cfg.SafetyMarginYalms);
        }
        return minSdf;
    }
}
