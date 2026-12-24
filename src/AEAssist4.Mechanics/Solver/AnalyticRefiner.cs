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
        float earliestThreatSec = float.PositiveInfinity)
    {
        failedNarrowGap = false;
        failFromCell = -1;
        failToCell = -1;

        var len = ws.CorridorLength;
        if (len <= 0)
            return 0;

        var wpCount = 0;
        var anchor = startPos;
        var anchorTime = 0f;
        var hasLastClear = false;
        var lastClearPt = startPos;
        var lastClearRelT = 0f;

        for (var i = 1; i < len && wpCount < SolverWorkspace.MaxWaypoints; i++)
        {
            var isLast = i == len - 1;
            var relT = ws.CorridorArrivalTimes[i];
            var departT = ws.CorridorDepartTimes[i];
            var pt = domain.ClampWalkable(CoarseSippPlanner.GetCellCenter(ws, ws.CorridorCells[i]), nowSec + relT);
            // 中间走廊格保留 SIPP 格心做拉直，避免梯度精修把拐点拉入障碍边沿；仅终点格做解析精修。
            var candidate = isLast
                ? RefinePoint(ws, in domain, pt, startPos, in goal, nowSec + relT, cfg, earliestThreatSec)
                : pt;

            // 若 SIPP 在上一格插入了等待窗口，不得跨等待点做直线拉直，须先落位等待点再从 departT 出发校验。
            if (departT > ws.CorridorArrivalTimes[i - 1] + 0.05f)
            {
                if (hasLastClear)
                {
                    ws.Waypoints[wpCount++] = lastClearPt;
                    anchor = lastClearPt;
                    hasLastClear = false;
                    if (wpCount >= SolverWorkspace.MaxWaypoints)
                        break;
                }
                anchorTime = departT;
            }

            // 检查是否可通过直线切线跳过中间格，并记录最近可达拐点供拐弯处拉直使用。
            if (IsSegmentClear(ws, in domain, anchor, candidate, nowSec + anchorTime, nowSec + relT, cfg))
            {
                lastClearPt = candidate;
                lastClearRelT = relT;
                hasLastClear = true;
                if (isLast)
                {
                    ws.Waypoints[wpCount++] = candidate;
                    anchor = candidate;
                    anchorTime = relT;
                    hasLastClear = false;
                }
                continue;
            }

            if (hasLastClear)
            {
                ws.Waypoints[wpCount++] = lastClearPt;
                anchor = lastClearPt;
                anchorTime = lastClearRelT;
                hasLastClear = false;

                if (wpCount >= SolverWorkspace.MaxWaypoints)
                    break;

                if (IsSegmentClear(ws, in domain, anchor, candidate, nowSec + anchorTime, nowSec + relT, cfg))
                {
                    lastClearPt = candidate;
                    lastClearRelT = relT;
                    hasLastClear = true;
                    if (isLast)
                    {
                        ws.Waypoints[wpCount++] = candidate;
                        hasLastClear = false;
                    }
                    continue;
                }
            }

            // 终点经梯度精修后若被窄缝阻挡，回退至未精修的走廊终点格心，避免精修破坏可行 SIPP 走廊。
            if (isLast && candidate != pt && IsSegmentClear(ws, in domain, anchor, pt, nowSec + anchorTime, nowSec + relT, cfg))
            {
                ws.Waypoints[wpCount++] = pt;
                hasLastClear = false;
                continue;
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
            ws.Waypoints[wpCount++] = RefinePoint(ws, in domain, lastCenter, startPos, in goal, nowSec + ws.CorridorArrivalTimes[len - 1], cfg, earliestThreatSec);
        }

        _ = speed;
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
        float earliestThreatSec = float.PositiveInfinity)
    {
        var p = domain.ClampWalkable(seed, evalTimeSec);
        var horizonEndSec = float.IsFinite(earliestThreatSec) && earliestThreatSec > evalTimeSec
            ? MathF.Max(evalTimeSec + MathF.Max(0.1f, cfg.TerminalDwellSec), earliestThreatSec + 0.1f)
            : evalTimeSec + MathF.Max(0.1f, cfg.TerminalDwellSec);
        var pushMargin = cfg.SafetyMarginYalms + MathF.Max(0f, cfg.ArrivalDeadbandYalms) + 0.05f;
        var minAcceptSdf = MathF.Max(0f, cfg.ArrivalDeadbandYalms) + 0.05f;
        const float step = 0.25f;

        for (var iter = 0; iter < 6; iter++)
        {
            var grad = goal.ComputeGradient(p, selfPos);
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
        const int DynamicSubSamples = 4;
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= evalTimeSec || h.StartSec - cfg.SnapshotCushionSec > horizonEndSec)
                continue;

            if (h.IsMovingOrRotating && h.EndSec > h.StartSec + 1e-4f)
            {
                var winStart = MathF.Max(evalTimeSec, h.StartSec);
                var winEnd = MathF.Min(horizonEndSec, h.EndSec);
                if (winEnd > winStart + 1e-4f)
                {
                    var span = winEnd - winStart;
                    for (var k = 0; k < DynamicSubSamples; k++)
                    {
                        var t = winStart + (span * (k / (float)(DynamicSubSamples - 1)));
                        minSdf = MathF.Min(minSdf, h.SignedDistanceAt(p, t) - cfg.SafetyMarginYalms);
                    }
                    continue;
                }
            }

            var hEvalSec = MathF.Max(evalTimeSec, MathF.Min(h.StartSec, horizonEndSec));
            minSdf = MathF.Min(minSdf, h.SignedDistanceAt(p, hEvalSec) - cfg.SafetyMarginYalms);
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
        in SolverConfig cfg)
    {
        var dist = Vector2.Distance(a, b);
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 24);
        for (var s = 0; s <= steps; s++)
        {
            var t = s / (float)steps;
            var p = Vector2.Lerp(a, b, t);
            var evalSec = startTimeSec + ((endTimeSec - startTimeSec) * t);
            if (!domain.ContainsWalkable(p, evalSec))
                return false;
            if (EvaluateMinSdf(ws, p, evalSec, cfg) < -0.05f)
                return false;
        }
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
