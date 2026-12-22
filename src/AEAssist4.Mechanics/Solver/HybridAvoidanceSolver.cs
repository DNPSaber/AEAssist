using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 分层混合几何避险求解器（L0 原地/解析直解 → L1 粗栅格 SIPP 时空搜索 → L2 连续精修与切线拉直）。
/// 已拆分 <see cref="CoarseSippPlanner"/> 与 <see cref="AnalyticRefiner"/>，保持编排简洁清晰。
/// </summary>
public sealed class HybridAvoidanceSolver
{
    /// <summary>执行单帧避险与目标协同求解（零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        IComputeClock? computeClock = null)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var startUs = computeClock?.ElapsedMicroseconds ?? 0L;

        workspace.BeginFrame();
        var activeCount = LoadActiveHazards(workspace, hazards, nowSec);
        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;

        var evaluated = 0;
        var hasDynamicHazard = false;
        for (var i = 0; i < activeCount; i++)
        {
            if (workspace.Hazards[i].IsMovingOrRotating) { hasDynamicHazard = true; break; }
        }

        // L0 Stay：原地通过 Horizon-Safe 闸门且满足目标。
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, config.L0HorizonSafeSec, config, out var earliestThreatSec);
        if (stayMinSdf >= 0f && domain.ContainsWalkable(player.Position, nowSec) && goal.IsSatisfiedAt(player.Position))
        {
            return BuildResult(false, player.Position, player.Position, 0, false, player.Position, 0f,
                float.PositiveInfinity, false, false, SolveTier.L0Stay, stayMinSdf, ++evaluated, 0, 0, startUs, computeClock);
        }

        // L0 Analytic：对目标理想点、各原语解析逃生投影点与特征点一步直解。
        Span<Vector2> candidates = stackalloc Vector2[48];
        var candCount = CollectL0Candidates(workspace, player.Position, in goal, nowSec, config, candidates);
        var bestValid = false;
        var bestPt = player.Position;
        var bestCost = float.PositiveInfinity;
        var bestSdf = float.NegativeInfinity;

        for (var i = 0; i < candCount; i++)
        {
            evaluated++;
            var c = domain.ClampWalkable(candidates[i], nowSec);
            var dist = Vector2.Distance(player.Position, c);
            var arriveSec = nowSec + (dist / speed);
            var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, config.L0MinDwellSec, config, out _);
            if (minSdf < 0f) continue;

            if (!hasDynamicHazard && !AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, c, nowSec, arriveSec, config))
                continue;

            var cost = goal.EvaluateCost(c, player.Position, minSdf);
            if (cost < bestCost)
            {
                bestValid = true; bestCost = cost; bestPt = c; bestSdf = minSdf;
            }
        }

        if (bestValid)
        {
            var dist = Vector2.Distance(player.Position, bestPt);
            var needsMove = dist > config.ArrivalDeadbandYalms;
            if (needsMove) { workspace.Waypoints[0] = bestPt; workspace.WaypointCount = 1; }
            var timeLeft = float.IsFinite(earliestThreatSec) ? MathF.Max(0f, earliestThreatSec - nowSec - config.SnapshotCushionSec) : float.PositiveInfinity;
            var wantSprint = needsMove && float.IsFinite(timeLeft) && (dist / speed) > timeLeft && (dist / config.SprintSpeedYalmsPerSec) <= timeLeft;
            var mustInterrupt = player.IsCasting && !player.SlidecastWindowActive && needsMove && float.IsFinite(timeLeft) && timeLeft < player.RemainingCastSec;
            return BuildResult(needsMove, bestPt, needsMove ? bestPt : player.Position, needsMove ? 1 : 0,
                false, bestPt, 0f, timeLeft, mustInterrupt, wantSprint, SolveTier.L0Analytic, bestSdf, evaluated, 0, 0, startUs, computeClock);
        }

        // L1 Coarse SIPP + L2 Analytic Refine（最多 MaxNarrowGapRetries 次窄缝封边重搜）。
        CoarseSippPlanner.BuildGrid(workspace, in domain, player.Position, nowSec, config);
        var retries = 0;
        var expandedTotal = 0;
        var maxRetries = Math.Clamp(config.MaxNarrowGapRetries, 0, 4);

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            if (!CoarseSippPlanner.Search(workspace, in domain, player.Position, in goal, speed, nowSec, config, out var goalNode, out var expanded))
            {
                expandedTotal += expanded;
                break;
            }
            expandedTotal += expanded;
            CoarseSippPlanner.ExtractCorridor(workspace, goalNode);

            var wpCount = AnalyticRefiner.RefineCorridor(workspace, in domain, player.Position, in goal, speed, nowSec, config,
                out var failedNarrow, out var failFrom, out var failTo);

            if (!failedNarrow && wpCount > 0)
            {
                var nextWp = workspace.Waypoints[0];
                var finalPt = workspace.Waypoints[wpCount - 1];
                var finalSdf = AnalyticRefiner.EvaluateMinSdf(workspace, finalPt, nowSec + workspace.CorridorArrivalTimes[workspace.CorridorLength - 1], config);
                var hasWait = workspace.CorridorLength > 1 && workspace.CorridorDepartTimes[1] > workspace.CorridorArrivalTimes[0] + 0.05f;
                var waitDur = hasWait ? workspace.CorridorDepartTimes[1] - workspace.CorridorArrivalTimes[0] : 0f;
                var waitPt = hasWait ? CoarseSippPlanner.GetCellCenter(workspace, workspace.CorridorCells[0]) : player.Position;
                var needsMove = Vector2.Distance(player.Position, finalPt) > config.ArrivalDeadbandYalms;
                return BuildResult(needsMove, finalPt, needsMove ? nextWp : player.Position, wpCount,
                    hasWait, waitPt, waitDur, float.IsFinite(earliestThreatSec) ? MathF.Max(0f, earliestThreatSec - nowSec) : float.PositiveInfinity,
                    player.IsCasting && !player.SlidecastWindowActive && needsMove, false, SolveTier.L2AnalyticRefined,
                    finalSdf, evaluated, expandedTotal, retries, startUs, computeClock);
            }

            if (failedNarrow && attempt < maxRetries)
            {
                workspace.AddBlockedEdge(failFrom, failTo);
                retries++;
            }
        }

        // 无可行解：返回 Unavoidable 并指向距离当前位置最近的最大 SDF 逃生方向。
        var fallbackTarget = ComputeEmergencyEscapePoint(workspace, in domain, player.Position, nowSec, config);
        var moveEmergency = Vector2.Distance(player.Position, fallbackTarget) > config.ArrivalDeadbandYalms;
        return BuildResult(moveEmergency, fallbackTarget, fallbackTarget, moveEmergency ? 1 : 0,
            false, fallbackTarget, 0f, 0f, false, moveEmergency, SolveTier.Unavoidable,
            AnalyticRefiner.EvaluateMinSdf(workspace, fallbackTarget, nowSec, config), evaluated, expandedTotal, retries, startUs, computeClock);
    }

    private static int LoadActiveHazards(SolverWorkspace ws, ReadOnlySpan<HazardPrimitive> hazards, float nowSec)
    {
        var count = 0;
        for (var i = 0; i < hazards.Length && count < SolverWorkspace.MaxHazards; i++)
        {
            if (hazards[i].DangerWeight > 0f && hazards[i].EndSec > nowSec)
                ws.Hazards[count++] = hazards[i];
        }
        ws.ActiveHazardCount = count;
        return count;
    }

    private static int CollectL0Candidates(SolverWorkspace ws, Vector2 selfPos, in GoalSpec goal, float nowSec, in SolverConfig cfg, Span<Vector2> dest)
    {
        var count = goal.EmitGoalCandidates(selfPos, dest);
        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            var hz = ws.Hazards[i].AtTime(nowSec);
            if (hz.SignedDistance(selfPos) < cfg.SafetyMarginYalms + 0.5f)
                count += hz.EmitEscapeProjections(selfPos, cfg.SafetyMarginYalms + 0.05f, dest[count..]);
            if (count < dest.Length)
                count += hz.EmitAnalyticalFeaturePoints(selfPos, cfg.SafetyMarginYalms + 0.05f, dest[count..]);
        }
        return count;
    }

    private static float EvaluateHorizonMinSdf(SolverWorkspace ws, Vector2 p, float fromSec, float horizonSec, in SolverConfig cfg, out float earliestThreatSec)
    {
        var minSdf = float.PositiveInfinity;
        var toSec = fromSec + MathF.Max(0.1f, horizonSec);
        earliestThreatSec = float.PositiveInfinity;

        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= fromSec || h.StartSec > toSec)
                continue;

            var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
            var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
            if (sdf < 0f && h.StartSec < earliestThreatSec)
                earliestThreatSec = h.StartSec;
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    private static Vector2 ComputeEmergencyEscapePoint(SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, in SolverConfig cfg)
    {
        var best = selfPos;
        var bestSdf = AnalyticRefiner.EvaluateMinSdf(ws, selfPos, nowSec, cfg);
        Span<Vector2> proj = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            var count = ws.Hazards[i].AtTime(nowSec).EmitEscapeProjections(selfPos, cfg.SafetyMarginYalms + 0.1f, proj);
            for (var k = 0; k < count; k++)
            {
                var c = domain.ClampWalkable(proj[k], nowSec);
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, nowSec, cfg);
                if (sdf > bestSdf) { bestSdf = sdf; best = c; }
            }
        }
        return best;
    }

    private static SolverResult BuildResult(bool needsMove, Vector2 target, Vector2 nextWp, int wpCount,
        bool hasWait, Vector2 waitPt, float waitDur, float timeUntilMove, bool mustInterrupt, bool wantSprint,
        SolveTier tier, float minSdf, int evaluated, int expanded, int retries, long startUs, IComputeClock? clock) =>
        new()
        {
            NeedsMove = needsMove, TargetPoint = target, NextWaypoint = nextWp, WaypointCount = wpCount,
            HasSippWait = hasWait, WaitPoint = waitPt, WaitDurationSec = waitDur,
            TimeUntilMandatoryMoveSec = timeUntilMove, MustInterruptCast = mustInterrupt, WantSprint = wantSprint,
            Tier = tier, TargetMinHazardSdf = minSdf, EvaluatedCandidates = evaluated,
            ExpandedSippNodes = expanded, NarrowGapRetries = retries,
            ElapsedMicroseconds = clock is null ? 0L : Math.Max(0L, clock.ElapsedMicroseconds - startUs)
        };
}
