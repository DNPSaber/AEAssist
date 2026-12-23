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
        out int failToCell)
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

        for (var i = 1; i < len && wpCount < SolverWorkspace.MaxWaypoints; i++)
        {
            var pt = CoarseSippPlanner.GetCellCenter(ws, ws.CorridorCells[i]);
            var relT = ws.CorridorArrivalTimes[i];
            var refined = RefinePoint(ws, in domain, pt, startPos, in goal, nowSec + relT, cfg);

            // 检查是否可通过直线切线跳过中间格。
            if (i + 1 < len && IsSegmentClear(ws, in domain, anchor, refined, nowSec + anchorTime, nowSec + relT, cfg))
            {
                if (i == len - 1)
                    ws.Waypoints[wpCount++] = refined;
                continue;
            }

            if (!IsSegmentClear(ws, in domain, anchor, refined, nowSec + anchorTime, nowSec + relT, cfg))
            {
                failedNarrowGap = true;
                failFromCell = ws.CorridorCells[i - 1];
                failToCell = ws.CorridorCells[i];
                return 0;
            }

            ws.Waypoints[wpCount++] = refined;
            anchor = refined;
            anchorTime = relT;
        }

        if (wpCount == 0 && len > 0)
        {
            var lastCell = ws.CorridorCells[len - 1];
            var lastCenter = CoarseSippPlanner.GetCellCenter(ws, lastCell);
            ws.Waypoints[wpCount++] = RefinePoint(ws, in domain, lastCenter, startPos, in goal, nowSec + ws.CorridorArrivalTimes[len - 1], cfg);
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
        in SolverConfig cfg)
    {
        var p = domain.ClampWalkable(seed, evalTimeSec);
        const float step = 0.25f;

        for (var iter = 0; iter < 6; iter++)
        {
            var grad = goal.ComputeGradient(p, selfPos);
            if (grad.LengthSquared() > 1e-6f)
            {
                var next = domain.ClampWalkable(p - (Vector2.Normalize(grad) * (step * (1f - (iter * 0.1f)))), evalTimeSec);
                if (EvaluateMinSdfWithDynamicSweep(ws, next, evalTimeSec, cfg) >= 0f)
                    p = next;
            }

            // 若当前点轻度侵入危险区，沿最短逃生投影推离。
            var worstSdf = float.PositiveInfinity;
            var worstIdx = -1;
            for (var h = 0; h < ws.ActiveHazardCount; h++)
            {
                ref readonly var hz = ref ws.Hazards[h];
                if (hz.EndSec <= evalTimeSec || hz.StartSec - cfg.SnapshotCushionSec > evalTimeSec)
                    continue;
                var sdf = hz.SignedDistanceAt(p, evalTimeSec) - cfg.SafetyMarginYalms;
                if (sdf < worstSdf) { worstSdf = sdf; worstIdx = h; }
            }
            if (worstIdx >= 0 && worstSdf < 0f)
                p = domain.ClampWalkable(ws.Hazards[worstIdx].AtTime(evalTimeSec).ProjectOutside(p, cfg.SafetyMarginYalms + 0.02f), evalTimeSec);
        }
        return p;
    }

    private static float EvaluateMinSdfWithDynamicSweep(SolverWorkspace ws, Vector2 p, float evalTimeSec, in SolverConfig cfg)
    {
        const int DynamicSubSamples = 4;
        var minSdf = float.PositiveInfinity;
        var horizonEnd = evalTimeSec + MathF.Max(0.1f, cfg.TerminalDwellSec);
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= evalTimeSec || h.StartSec - cfg.SnapshotCushionSec > horizonEnd)
                continue;

            if (h.IsMovingOrRotating && h.EndSec > h.StartSec + 1e-4f)
            {
                var winStart = MathF.Max(evalTimeSec, h.StartSec);
                var winEnd = MathF.Min(horizonEnd, h.EndSec);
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

            if (h.StartSec - cfg.SnapshotCushionSec <= evalTimeSec)
                minSdf = MathF.Min(minSdf, h.SignedDistanceAt(p, evalTimeSec) - cfg.SafetyMarginYalms);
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
