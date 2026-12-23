using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 分层混合几何避险求解器（L0 原地/解析直解 → L1 粗栅格 SIPP 时空搜索 → L2 连续精修与切线拉直）。
/// 已拆分 <see cref="CoarseSippPlanner"/> 与 <see cref="AnalyticRefiner"/>，并内置 4 态读条职业炮台门控。
/// </summary>
public sealed class HybridAvoidanceSolver
{
    private const float MaxSingleSlidecastStepYalms = 2.60f;
    private const float MaxTwoStepRatchetDistYalms = 5.20f;
    private const float EffectiveLeyLinesRadiusYalms = 2.85f;
    private const float LeyLinesRingRadiusYalms = 2.80f;
    private const float LeyLinesStayToleranceYalms = 0.02f;
    private const float LeyLinesCliffPenalty = 50.0f;
    private const float LeyLinesEdgeSoftWeightScale = 0.15f;
    private const float SlidecastBudgetPenalty = 15.0f;
    private const float BeyondRatchetPenalty = 6.0f;
    private const float MinimaxWorstCaseAlpha = 0.65f;
    private const float MinimaxMovePenaltyWeight = 0.05f;
    private const float MinimaxTieBreakRawDistWeight = 0.01f;
    private const float StochasticCvarTailMass = 0.20f;
    private const float StochasticDistanceP95Quantile = 0.95f;
    private const int DynamicHazardSubSamples = 4;
    private const int MaxL0Candidates = 80;
    private const int MaxBranchCandidates = 32;
    private const int LeyLinesRingPointCount = 12;

    private readonly struct StochasticSummary
    {
        public bool HasPrior { get; init; }
        public float MoveProb { get; init; }
        public float MoveDistanceP95Yalms { get; init; }
        public float MoveDemandCvarGcds { get; init; }
        public float LeyLinesDwellProb { get; init; }
        public float ExpectedInstantDemandMeanGcds { get; init; }
    }

    /// <summary>执行单帧避险与目标协同求解（零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        IComputeClock? computeClock = null) =>
        Solve(workspace, in domain, hazards, in goal, in player, nowSec, in config, computeClock,
            ReadOnlySpan<BranchSafeRegion>.Empty, activeBranchMask: 0, resolvedBranchId: 0);

    /// <summary>执行单帧避险与随机多分支（S2）极小极大预站位求解（零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        IComputeClock? computeClock,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId = 0)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var startUs = computeClock?.ElapsedMicroseconds ?? 0L;

        workspace.BeginFrame();
        var activeCount = LoadActiveHazards(workspace, hazards, nowSec);
        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
        var effectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;

        var evaluated = 0;
        var hasDynamicHazard = false;
        for (var i = 0; i < activeCount; i++)
        {
            if (workspace.Hazards[i].IsMovingOrRotating) { hasDynamicHazard = true; break; }
        }

        // L0 Stay：原地通过 Horizon-Safe 闸门且满足目标。
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, config.L0HorizonSafeSec, config, out var earliestThreatSec);
        if (stayMinSdf >= 0f && domain.ContainsWalkable(player.Position, nowSec) && goal.IsSatisfiedAt(player.Position, player.HasActiveLeyLines))
        {
            evaluated++;
            // Tier D 极小极大预站位：当 >=2 个未排除随机分支且无即时致死危险时，优化最差/CVaR 加权滑步超额损失。
            if (BitOperations.PopCount((uint)activeBranchMask) >= 2 && !branchRegions.IsEmpty)
            {
                if (TrySelectMinimaxPrePosition(
                    workspace, in domain, in player, in goal, nowSec, in config,
                    branchRegions, activeBranchMask, resolvedBranchId,
                    out var prePos, out var preSdf, out var branchDeadlineSec, out var branchEvals))
                {
                    evaluated += branchEvals;
                    var preDist = Vector2.Distance(player.Position, prePos);
                    var preStoch = ComputeStochasticSummary(prePos, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId);
                    if (preDist > config.ArrivalDeadbandYalms)
                    {
                        workspace.Waypoints[0] = prePos;
                        workspace.WaypointCount = 1;
                        var effDeadline = float.IsFinite(earliestThreatSec)
                            ? earliestThreatSec
                            : (float.IsFinite(branchDeadlineSec) ? branchDeadlineSec : float.PositiveInfinity);
                        return BuildResult(
                            workspace, in domain, in player, in config, nowSec, speed,
                            planNeedsMove: true, target: prePos, nextWp: prePos, wpCount: 1,
                            hasWait: false, waitPt: prePos, waitDur: 0f,
                            deadlineSec: effDeadline, wantSprint: false,
                            tier: SolveTier.L0Analytic, minSdf: preSdf, evaluated: evaluated,
                            expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch);
                    }

                    return BuildResult(
                        workspace, in domain, in player, in config, nowSec, speed,
                        planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                        hasWait: false, waitPt: player.Position, waitDur: 0f,
                        deadlineSec: earliestThreatSec, wantSprint: false,
                        tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                        expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch);
                }
            }

            var stayStoch = ComputeStochasticSummary(player.Position, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId);
            return BuildResult(
                workspace, in domain, in player, in config, nowSec, speed,
                planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                hasWait: false, waitPt: player.Position, waitDur: 0f,
                deadlineSec: earliestThreatSec, wantSprint: false,
                tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in stayStoch);
        }

        // L0 Analytic：对目标理想点、各原语解析逃生投影点、魔纹边界交点与特征点一步直解。
        Span<Vector2> candidates = stackalloc Vector2[MaxL0Candidates];
        var candCount = CollectL0Candidates(workspace, in player, in goal, nowSec, config, candidates);
        Span<Vector2> feasiblePts = stackalloc Vector2[MaxL0Candidates];
        Span<float> feasibleSdfs = stackalloc float[MaxL0Candidates];
        Span<float> feasibleDists = stackalloc float[MaxL0Candidates];
        var feasibleCount = 0;
        var anyInLeyLines = false;
        var anyWithinSlidecast = false;
        var llRadiusWithTol = EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms;

        for (var i = 0; i < candCount; i++)
        {
            evaluated++;
            var c = domain.ClampWalkable(candidates[i], nowSec);
            var dist = Vector2.Distance(player.Position, c);
            var arriveSec = nowSec + (dist / speed);
            // L0 候选至少须跨过迫使离场的 earliestThreatSec，避免 StartSec > L0MinDwellSec 时原地/魔纹中心点误判安全。
            var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                ? MathF.Max(config.L0MinDwellSec, (earliestThreatSec - arriveSec) + 0.1f)
                : config.L0MinDwellSec;
            var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, evalHorizon, config, out _);
            if (minSdf < 0f) continue;

            if (!hasDynamicHazard && !AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, c, nowSec, arriveSec, config))
                continue;

            feasiblePts[feasibleCount] = c;
            feasibleSdfs[feasibleCount] = minSdf;
            feasibleDists[feasibleCount] = dist;
            feasibleCount++;

            if (player.HasActiveLeyLines && Vector2.Distance(c, player.ActiveLeyLinesCenterXZ) <= llRadiusWithTol)
                anyInLeyLines = true;
            if (dist <= MaxSingleSlidecastStepYalms)
                anyWithinSlidecast = true;
        }

        var bestValid = false;
        var bestPt = player.Position;
        var bestCost = float.PositiveInfinity;
        var bestSdf = float.NegativeInfinity;
        var llGoal = player.HasActiveLeyLines
            ? goal with { IsInActiveLeyLines = true, EdgeSoftWeight = goal.EdgeSoftWeight * LeyLinesEdgeSoftWeightScale }
            : goal;

        for (var i = 0; i < feasibleCount; i++)
        {
            var c = feasiblePts[i];
            var minSdf = feasibleSdfs[i];
            var dist = feasibleDists[i];
            var inLl = player.HasActiveLeyLines && Vector2.Distance(c, player.ActiveLeyLinesCenterXZ) <= llRadiusWithTol;

            float cost;
            if (config.TurretModeEnabled)
            {
                var extra = 0f;
                if (player.HasActiveLeyLines && anyInLeyLines && !inLl)
                    extra += LeyLinesCliffPenalty;
                if (anyWithinSlidecast && dist > MaxSingleSlidecastStepYalms)
                    extra += SlidecastBudgetPenalty;
                if (dist > MaxTwoStepRatchetDistYalms)
                    extra += BeyondRatchetPenalty;

                var evalGoal = inLl ? llGoal : (player.HasActiveLeyLines ? goal with { IsInActiveLeyLines = true } : goal);
                cost = evalGoal.EvaluateCost(c, player.Position, minSdf, extra);
            }
            else
            {
                cost = goal.EvaluateCost(c, player.Position, minSdf);
            }

            if (cost < bestCost)
            {
                bestValid = true; bestCost = cost; bestPt = c; bestSdf = minSdf;
            }
        }

        if (bestValid)
        {
            var dist = Vector2.Distance(player.Position, bestPt);
            var planNeedsMove = dist > config.ArrivalDeadbandYalms;
            if (planNeedsMove) { workspace.Waypoints[0] = bestPt; workspace.WaypointCount = 1; }
            var timeLeft = float.IsFinite(earliestThreatSec) ? MathF.Max(0f, earliestThreatSec - nowSec - config.SnapshotCushionSec) : float.PositiveInfinity;
            var wantSprint = planNeedsMove && float.IsFinite(timeLeft) && (dist / speed) > timeLeft && (dist / config.SprintSpeedYalmsPerSec) <= timeLeft;
            var l0Stoch = ComputeStochasticSummary(bestPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId);
            return BuildResult(
                workspace, in domain, in player, in config, nowSec, speed,
                planNeedsMove: planNeedsMove, target: bestPt, nextWp: planNeedsMove ? bestPt : player.Position, wpCount: planNeedsMove ? 1 : 0,
                hasWait: false, waitPt: bestPt, waitDur: 0f,
                deadlineSec: earliestThreatSec, wantSprint: wantSprint,
                tier: SolveTier.L0Analytic, minSdf: bestSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in l0Stoch);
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
                var planNeedsMove = Vector2.Distance(player.Position, finalPt) > config.ArrivalDeadbandYalms;
                var l2Stoch = ComputeStochasticSummary(finalPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId);
                return BuildResult(
                    workspace, in domain, in player, in config, nowSec, speed,
                    planNeedsMove: planNeedsMove, target: finalPt, nextWp: planNeedsMove ? nextWp : player.Position, wpCount: wpCount,
                    hasWait: hasWait, waitPt: waitPt, waitDur: waitDur,
                    deadlineSec: earliestThreatSec, wantSprint: false,
                    tier: SolveTier.L2AnalyticRefined, minSdf: finalSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in l2Stoch);
            }

            if (failedNarrow && attempt < maxRetries)
            {
                workspace.AddBlockedEdge(failFrom, failTo);
                retries++;
            }
        }

        // 无可行解：返回 Unavoidable 并指向距离当前位置最近的最大 SDF 逃生方向。
        var fallbackTarget = ComputeEmergencyEscapePoint(workspace, in domain, player.Position, nowSec, earliestThreatSec, config);
        var moveEmergency = Vector2.Distance(player.Position, fallbackTarget) > config.ArrivalDeadbandYalms;
        var emergencyDeadline = moveEmergency ? nowSec : earliestThreatSec;
        var emergStoch = ComputeStochasticSummary(fallbackTarget, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId);
        return BuildResult(
            workspace, in domain, in player, in config, nowSec, speed,
            planNeedsMove: moveEmergency, target: fallbackTarget, nextWp: fallbackTarget, wpCount: moveEmergency ? 1 : 0,
            hasWait: false, waitPt: fallbackTarget, waitDur: 0f,
            deadlineSec: emergencyDeadline, wantSprint: moveEmergency,
            tier: SolveTier.Unavoidable, minSdf: AnalyticRefiner.EvaluateMinSdf(workspace, fallbackTarget, nowSec, config),
            evaluated: evaluated, expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in emergStoch);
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

    private static int CollectL0Candidates(
        SolverWorkspace ws,
        in SolverPlayerState player,
        in GoalSpec goal,
        float nowSec,
        in SolverConfig cfg,
        Span<Vector2> dest)
    {
        var selfPos = player.Position;
        var count = goal.EmitGoalCandidates(selfPos, dest);
        var safeMargin = cfg.SafetyMarginYalms + 0.05f;

        if (player.HasActiveLeyLines)
        {
            var llCenter = player.ActiveLeyLinesCenterXZ;
            var toSelf = selfPos - llCenter;
            var toSelfLen = toSelf.Length();
            if (count < dest.Length)
                dest[count++] = toSelfLen > EffectiveLeyLinesRadiusYalms
                    ? llCenter + (toSelf * (EffectiveLeyLinesRadiusYalms / toSelfLen))
                    : selfPos;
            if (count < dest.Length)
                dest[count++] = llCenter;

            // 主动危险边界与魔纹圆边界 ||p - c_LL|| = 2.85y 的解析交点。
            for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
            {
                var hz = ws.Hazards[i].AtTime(nowSec);
                count += EmitHazardLeyLinesIntersections(in hz, llCenter, EffectiveLeyLinesRadiusYalms, safeMargin, dest[count..]);
            }

            // 2.80y 均匀 12 点圆周环，捕捉纹内窄安全月牙。
            for (var k = 0; k < LeyLinesRingPointCount && count < dest.Length; k++)
            {
                var angle = k * (2f * MathF.PI / LeyLinesRingPointCount);
                var (s, c) = MathF.SinCos(angle);
                dest[count++] = llCenter + new Vector2(s * LeyLinesRingRadiusYalms, c * LeyLinesRingRadiusYalms);
            }
        }

        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            var hz = ws.Hazards[i].AtTime(nowSec);
            if (hz.SignedDistance(selfPos) < cfg.SafetyMarginYalms + 0.5f)
                count += hz.EmitEscapeProjections(selfPos, safeMargin, dest[count..]);
            if (count < dest.Length)
                count += hz.EmitAnalyticalFeaturePoints(selfPos, safeMargin, dest[count..]);
        }
        return count;
    }

    private static int EmitHazardLeyLinesIntersections(
        in HazardPrimitive hz,
        Vector2 llCenter,
        float llRadius,
        float margin,
        Span<Vector2> dest)
    {
        var count = 0;
        switch (hz.Kind)
        {
            case HazardKind.Circle:
                count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param1 + margin, dest);
                break;
            case HazardKind.Donut:
                count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param1 + margin, dest);
                if (hz.Param2 > margin + 0.05f && count < dest.Length)
                    count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param2 - margin, dest[count..]);
                break;
            case HazardKind.Rect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(hz.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var hw = hz.Param2 + margin;
                var fl = hz.Param1 + margin;
                var bl = hz.Param3 + margin;
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (right * hw), fwd, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (right * hw), fwd, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (fwd * fl), right, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (fwd * bl), right, dest[count..]);
                break;
            }
            case HazardKind.Cross:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(hz.FacingRadians);
                var right = new Vector2(fwd.Y, -fwd.X);
                var hw = hz.Param2 + margin;
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (right * hw), fwd, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (right * hw), fwd, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (fwd * hw), right, dest[count..]);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin - (fwd * hw), right, dest[count..]);
                break;
            }
            case HazardKind.Cone:
            {
                var halfAngle = hz.Param2;
                var dir1 = HazardPrimitive.DirectionFromFacing(hz.FacingRadians + halfAngle);
                var dir2 = HazardPrimitive.DirectionFromFacing(hz.FacingRadians - halfAngle);
                var n1 = new Vector2(dir1.Y, -dir1.X);
                var n2 = new Vector2(-dir2.Y, dir2.X);
                count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (n1 * margin), dir1, dest);
                if (count < dest.Length)
                    count += EmitLineCircleIntersections(llCenter, llRadius, hz.Origin + (n2 * margin), dir2, dest[count..]);
                if (count < dest.Length)
                    count += EmitCircleCircleIntersections(llCenter, llRadius, hz.Origin, hz.Param1 + margin, dest[count..]);
                break;
            }
        }
        return count;
    }

    private static int EmitCircleCircleIntersections(Vector2 c0, float r0, Vector2 c1, float r1, Span<Vector2> dest)
    {
        if (dest.IsEmpty || r0 <= 0f || r1 <= 0f)
            return 0;

        var dVec = c1 - c0;
        var d = dVec.Length();
        if (d < 1e-5f || d > r0 + r1 || d < MathF.Abs(r0 - r1))
            return 0;

        var a = ((r0 * r0) - (r1 * r1) + (d * d)) / (2f * d);
        var hSq = (r0 * r0) - (a * a);
        var unit = dVec / d;
        var mid = c0 + (unit * a);
        if (hSq <= 1e-6f)
        {
            dest[0] = mid;
            return 1;
        }

        var h = MathF.Sqrt(hSq);
        var perp = new Vector2(-unit.Y, unit.X) * h;
        var count = 0;
        dest[count++] = mid + perp;
        if (count < dest.Length)
            dest[count++] = mid - perp;
        return count;
    }

    private static int EmitLineCircleIntersections(Vector2 circleCenter, float radius, Vector2 linePt, Vector2 lineDir, Span<Vector2> dest)
    {
        if (dest.IsEmpty || radius <= 0f)
            return 0;

        var lenSq = lineDir.LengthSquared();
        if (lenSq < 1e-6f)
            return 0;

        var dir = lineDir / MathF.Sqrt(lenSq);
        var m = linePt - circleCenter;
        var b = Vector2.Dot(m, dir);
        var c = m.LengthSquared() - (radius * radius);
        var disc = (b * b) - c;
        if (disc < 0f)
            return 0;

        if (disc <= 1e-6f)
        {
            dest[0] = linePt - (dir * b);
            return 1;
        }

        var sqrtDisc = MathF.Sqrt(disc);
        var count = 0;
        dest[count++] = linePt + (dir * (-b + sqrtDisc));
        if (count < dest.Length)
            dest[count++] = linePt + (dir * (-b - sqrtDisc));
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

            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(toSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                // 动态旋转/移动危险：在重叠窗口内均匀采样 4 个子时刻（零堆分配）。
                var span = winEnd - winStart;
                for (var k = 0; k < DynamicHazardSubSamples; k++)
                {
                    var evalSec = winStart + (span * (k / (float)(DynamicHazardSubSamples - 1)));
                    var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                    if (sdf < 0f && evalSec < earliestThreatSec)
                        earliestThreatSec = evalSec;
                    if (sdf < minSdf)
                        minSdf = sdf;
                }
            }
            else
            {
                var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                if (sdf < 0f && h.StartSec < earliestThreatSec)
                    earliestThreatSec = h.StartSec;
                if (sdf < minSdf)
                    minSdf = sdf;
            }
        }
        return minSdf;
    }

    private static bool TrySelectMinimaxPrePosition(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        float nowSec,
        in SolverConfig cfg,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        out Vector2 bestPos,
        out float bestSdf,
        out float earliestBranchDeadlineSec,
        out int evaluatedCount)
    {
        bestPos = player.Position;
        bestSdf = float.NegativeInfinity;
        earliestBranchDeadlineSec = float.PositiveInfinity;
        evaluatedCount = 0;

        Span<int> activeIdx = stackalloc int[8];
        Span<Vector2> projPts = stackalloc Vector2[8];
        var activeCount = 0;
        var centroid = Vector2.Zero;
        var minResolveInSec = float.PositiveInfinity;
        var countLimit = Math.Min(branchRegions.Length, 8);

        for (var b = 0; b < countLimit; b++)
        {
            if ((activeBranchMask & (1 << b)) == 0)
                continue;
            if (resolvedBranchId != 0 && b != resolvedBranchId)
                continue;
            ref readonly var r = ref branchRegions[b];
            if (!r.IsValid)
                continue;

            var proj = r.ProjectToSafeRegion(player.Position);
            activeIdx[activeCount] = b;
            projPts[activeCount] = proj;
            centroid += proj;
            activeCount++;
            if (r.ResolveInSec > 0f && r.ResolveInSec < minResolveInSec)
                minResolveInSec = r.ResolveInSec;
        }

        if (activeCount < 2)
            return false;

        if (float.IsFinite(minResolveInSec))
            earliestBranchDeadlineSec = nowSec + minResolveInSec;

        centroid /= activeCount;
        Span<Vector2> candidates = stackalloc Vector2[MaxBranchCandidates];
        var candCount = 0;
        candidates[candCount++] = player.Position;
        if (candCount < candidates.Length)
            candidates[candCount++] = centroid;

        if (player.HasActiveLeyLines && candCount < candidates.Length)
        {
            var delta = centroid - player.ActiveLeyLinesCenterXZ;
            var dLen = delta.Length();
            candidates[candCount++] = dLen > EffectiveLeyLinesRadiusYalms
                ? player.ActiveLeyLinesCenterXZ + (delta * (EffectiveLeyLinesRadiusYalms / dLen))
                : centroid;
        }

        for (var i = 0; i < activeCount && candCount < candidates.Length; i++)
        {
            candidates[candCount++] = projPts[i];
            if (candCount < candidates.Length)
                candidates[candCount++] = branchRegions[activeIdx[i]].SafeCenterXZ;
        }

        for (var i = 0; i < activeCount && candCount < candidates.Length; i++)
        {
            for (var j = i + 1; j < activeCount && candCount < candidates.Length; j++)
                candidates[candCount++] = (projPts[i] + projPts[j]) * 0.5f;
        }

        var selfInLl = player.HasActiveLeyLines
            && Vector2.Distance(player.Position, player.ActiveLeyLinesCenterXZ) <= EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms;
        var bestScore = float.PositiveInfinity;
        var found = false;

        for (var ci = 0; ci < candCount; ci++)
        {
            evaluatedCount++;
            var c = domain.ClampWalkable(candidates[ci], nowSec);
            if (!domain.ContainsWalkable(c, nowSec) || !goal.IsSatisfiedAt(c, player.HasActiveLeyLines))
                continue;

            var sdf = EvaluateHorizonMinSdf(ws, c, nowSec, cfg.L0HorizonSafeSec, cfg, out _);
            if (sdf < 0f)
                continue;

            var maxExcess = 0f;
            var weightedExcess = 0f;
            var maxRawDist = 0f;
            var weightedRawDist = 0f;
            var probSum = 0f;

            for (var bi = 0; bi < activeCount; bi++)
            {
                ref readonly var r = ref branchRegions[activeIdx[bi]];
                var dist = r.DistanceToSafeRegion(c);
                var scSteps = r.SlidecastAllowanceSteps > 0 ? r.SlidecastAllowanceSteps : (byte)1;
                var dSc = MaxSingleSlidecastStepYalms * scSteps;
                var excess = MathF.Max(0f, dist - dSc);
                var prob = r.Probability > 0f ? r.Probability : 1f;

                if (excess > maxExcess) maxExcess = excess;
                if (dist > maxRawDist) maxRawDist = dist;
                weightedExcess += prob * excess;
                weightedRawDist += prob * dist;
                probSum += prob;
            }

            if (probSum <= 0f)
                continue;

            weightedExcess /= probSum;
            weightedRawDist /= probSum;

            var score = (MinimaxWorstCaseAlpha * maxExcess)
                + ((1f - MinimaxWorstCaseAlpha) * weightedExcess)
                + (MinimaxMovePenaltyWeight * Vector2.Distance(c, player.Position))
                + (MinimaxTieBreakRawDistWeight * ((MinimaxWorstCaseAlpha * maxRawDist) + ((1f - MinimaxWorstCaseAlpha) * weightedRawDist)));

            if (cfg.TurretModeEnabled && selfInLl
                && Vector2.Distance(c, player.ActiveLeyLinesCenterXZ) > EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms)
            {
                score += LeyLinesCliffPenalty;
            }

            if (score < bestScore)
            {
                bestScore = score;
                bestPos = c;
                bestSdf = sdf;
                found = true;
            }
        }

        return found;
    }

    private static StochasticSummary ComputeStochasticSummary(
        Vector2 evalPos,
        in SolverPlayerState player,
        float speed,
        float effectiveGcdSec,
        in SolverConfig cfg,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId)
    {
        if (activeBranchMask == 0 || branchRegions.IsEmpty)
            return default;

        Span<float> dists = stackalloc float[8];
        Span<float> probs = stackalloc float[8];
        Span<float> gcds = stackalloc float[8];
        var count = 0;
        var probSum = 0f;
        var moveProbMass = 0f;
        var dwellProbMass = 0f;
        var meanGcdSum = 0f;
        var distPerGcd = MathF.Max(1f, speed * effectiveGcdSec);
        var limit = Math.Min(branchRegions.Length, 8);

        for (var b = 0; b < limit; b++)
        {
            if ((activeBranchMask & (1 << b)) == 0)
                continue;
            if (resolvedBranchId != 0 && b != resolvedBranchId)
                continue;
            ref readonly var r = ref branchRegions[b];
            if (!r.IsValid)
                continue;

            var d = r.DistanceToSafeRegion(evalPos);
            var p = r.Probability > 0f ? r.Probability : 1f;
            var scSteps = r.SlidecastAllowanceSteps > 0 ? r.SlidecastAllowanceSteps : (byte)1;
            var scAllowance = MaxSingleSlidecastStepYalms * scSteps;
            var reqGcds = r.EstimatedInstantGcds > 0f
                ? r.EstimatedInstantGcds
                : (d <= scAllowance ? 0f : (d - scAllowance) / distPerGcd);

            dists[count] = d;
            probs[count] = p;
            gcds[count] = reqGcds;
            count++;

            probSum += p;
            if (d > cfg.ArrivalDeadbandYalms)
                moveProbMass += p;

            if (player.HasActiveLeyLines)
            {
                var proj = r.ProjectToSafeRegion(player.ActiveLeyLinesCenterXZ);
                if (Vector2.Distance(proj, player.ActiveLeyLinesCenterXZ) <= EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms)
                    dwellProbMass += p;
            }
            else if (d <= EffectiveLeyLinesRadiusYalms)
            {
                dwellProbMass += p;
            }

            meanGcdSum += p * reqGcds;
        }

        if (count == 0 || probSum <= 0f)
            return default;

        // 归一化概率并就地插入排序（n <= 8，零堆分配）。
        for (var i = 0; i < count; i++)
            probs[i] /= probSum;

        // P95 强制位移距离（按 dist 升序累积）。
        Span<float> sortDists = stackalloc float[8];
        Span<float> sortDistProbs = stackalloc float[8];
        for (var i = 0; i < count; i++)
        {
            sortDists[i] = dists[i];
            sortDistProbs[i] = probs[i];
        }
        for (var i = 1; i < count; i++)
        {
            var kd = sortDists[i];
            var kp = sortDistProbs[i];
            var j = i - 1;
            while (j >= 0 && sortDists[j] > kd)
            {
                sortDists[j + 1] = sortDists[j];
                sortDistProbs[j + 1] = sortDistProbs[j];
                j--;
            }
            sortDists[j + 1] = kd;
            sortDistProbs[j + 1] = kp;
        }
        var cum = 0f;
        var p95Dist = sortDists[count - 1];
        for (var i = 0; i < count; i++)
        {
            cum += sortDistProbs[i];
            if (cum >= StochasticDistanceP95Quantile)
            {
                p95Dist = sortDists[i];
                break;
            }
        }

        // CVaR-20% 瞬发 GCD 当量需求（按 gcd 降序积分前 20% 尾部质量）。
        for (var i = 1; i < count; i++)
        {
            var kg = gcds[i];
            var kp = probs[i];
            var j = i - 1;
            while (j >= 0 && gcds[j] < kg)
            {
                gcds[j + 1] = gcds[j];
                probs[j + 1] = probs[j];
                j--;
            }
            gcds[j + 1] = kg;
            probs[j + 1] = kp;
        }
        var tailRem = StochasticCvarTailMass;
        var tailWeighted = 0f;
        for (var i = 0; i < count && tailRem > 1e-6f; i++)
        {
            var take = MathF.Min(tailRem, probs[i]);
            tailWeighted += take * gcds[i];
            tailRem -= take;
        }
        var cvarGcds = tailWeighted / StochasticCvarTailMass;

        return new StochasticSummary
        {
            HasPrior = true,
            MoveProb = Math.Clamp(moveProbMass / probSum, 0f, 1f),
            MoveDistanceP95Yalms = p95Dist,
            MoveDemandCvarGcds = cvarGcds,
            LeyLinesDwellProb = Math.Clamp(dwellProbMass / probSum, 0f, 1f),
            ExpectedInstantDemandMeanGcds = meanGcdSum / probSum
        };
    }

    private static bool IsPointSafeAt(SolverWorkspace ws, in WalkableDomain domain, Vector2 p, float timeSec, in SolverConfig cfg)
    {
        if (!domain.ContainsWalkable(p, timeSec))
            return false;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= timeSec || h.StartSec - cfg.SnapshotCushionSec > timeSec)
                continue;
            if (h.SignedDistanceAt(p, timeSec) - cfg.SafetyMarginYalms < 0f)
                return false;
        }
        return true;
    }

    private static Vector2 ComputeEmergencyEscapePoint(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, float earliestThreatSec, in SolverConfig cfg)
    {
        var evalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var best = selfPos;
        var bestSdf = AnalyticRefiner.EvaluateMinSdf(ws, selfPos, evalSec, cfg);
        Span<Vector2> proj = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            var count = ws.Hazards[i].AtTime(evalSec).EmitEscapeProjections(selfPos, cfg.SafetyMarginYalms + 0.1f, proj);
            for (var k = 0; k < count; k++)
            {
                var c = domain.ClampWalkable(proj[k], evalSec);
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (sdf > bestSdf) { bestSdf = sdf; best = c; }
            }
        }
        return best;
    }

    private static SolverResult BuildResult(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in SolverConfig config,
        float nowSec,
        float speed,
        bool planNeedsMove,
        Vector2 target,
        Vector2 nextWp,
        int wpCount,
        bool hasWait,
        Vector2 waitPt,
        float waitDur,
        float deadlineSec,
        bool wantSprint,
        SolveTier tier,
        float minSdf,
        int evaluated,
        int expanded,
        int retries,
        long startUs,
        IComputeClock? clock,
        in StochasticSummary stochastic)
    {
        var delta = target - player.Position;
        var dist = delta.Length();
        var preferredDir = dist > 1e-4f ? delta / dist : Vector2.Zero;
        var travelSec = MathF.Max(0f, dist - config.ArrivalDeadbandYalms) / speed;
        var slackSec = float.IsFinite(deadlineSec)
            ? deadlineSec - nowSec - config.SnapshotCushionSec - travelSec
            : float.PositiveInfinity;
        var slideWin = Math.Clamp(config.SlidecastWindowSec > 0f ? config.SlidecastWindowSec : 0.45f, 0.25f, 0.50f);
        var castWaitSec = player.IsCasting ? MathF.Max(0f, player.RemainingCastSec - slideWin) : 0f;
        var sCur = slackSec - castWaitSec;
        var stayedInLeyLines = player.HasActiveLeyLines
            && Vector2.Distance(target, player.ActiveLeyLinesCenterXZ) <= EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms;

        bool needsMove;
        bool movePermittedNow;
        bool mustInterrupt;
        float timeUntilMove;
        CasterMovementRegime regime;
        byte slideSteps = 0;

        if (!config.TurretModeEnabled)
        {
            needsMove = planNeedsMove;
            movePermittedNow = planNeedsMove;
            timeUntilMove = !planNeedsMove || !float.IsFinite(deadlineSec)
                ? float.PositiveInfinity
                : (tier == SolveTier.Unavoidable ? 0f : MathF.Max(0f, deadlineSec - nowSec - config.SnapshotCushionSec));
            // 仅当剩余读条超出宽裕时间时打断（修复 L2 无条件断条 RC-1）。
            mustInterrupt = tier != SolveTier.Unavoidable
                && player.IsCasting
                && !player.SlidecastWindowActive
                && planNeedsMove
                && float.IsFinite(slackSec)
                && castWaitSec > slackSec;
            regime = !planNeedsMove
                ? CasterMovementRegime.TurretHold
                : (tier == SolveTier.Unavoidable || mustInterrupt)
                    ? CasterMovementRegime.EmergencyBreak
                    : CasterMovementRegime.PlannedInstant;
        }
        else if (!planNeedsMove)
        {
            regime = CasterMovementRegime.TurretHold;
            movePermittedNow = false;
            needsMove = false;
            mustInterrupt = false;
            timeUntilMove = float.PositiveInfinity;
        }
        else if (sCur >= 0f && TryPlanSlidecastRatchet(ws, in domain, in player, in config, nowSec, speed, slideWin, castWaitSec, dist, preferredDir, deadlineSec, out slideSteps))
        {
            // R1 SlidecastRatchet：1 步或 2 步滑步棘轮可达；读条未进滑步窗时先锁移动、仅预报计划。
            regime = CasterMovementRegime.SlidecastRatchet;
            movePermittedNow = !player.IsCasting || player.SlidecastWindowActive;
            needsMove = movePermittedNow;
            mustInterrupt = false;
            timeUntilMove = float.IsFinite(slackSec) ? MathF.Max(0f, slackSec + slideWin) : float.PositiveInfinity;
        }
        else if (sCur >= 0f && player.IsCasting && !player.SlidecastWindowActive && slackSec > 0f)
        {
            // R0 TurretHold：正在读条且非滑步窗，剩余宽裕足够等待当前读条完成（且非 1-2 步滑步棘轮解）。
            regime = CasterMovementRegime.TurretHold;
            movePermittedNow = false;
            needsMove = false;
            mustInterrupt = false;
            timeUntilMove = float.IsFinite(slackSec) ? MathF.Max(0f, slackSec + slideWin) : float.PositiveInfinity;
        }
        else if (slackSec < 0f || (player.IsCasting && !player.SlidecastWindowActive && castWaitSec > slackSec))
        {
            // R3 EmergencyBreak：死线不足或当前读条无法完成，立刻打断逃生。
            regime = CasterMovementRegime.EmergencyBreak;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = player.IsCasting && !player.SlidecastWindowActive;
            timeUntilMove = 0f;
        }
        else
        {
            // R2 PlannedInstant：宽裕非负但不适合滑步棘轮，规划瞬发 GCD/位移。
            regime = CasterMovementRegime.PlannedInstant;
            movePermittedNow = !player.IsCasting || player.SlidecastWindowActive;
            needsMove = movePermittedNow;
            mustInterrupt = false;
            timeUntilMove = 0f;
        }

        return new SolverResult
        {
            NeedsMove = needsMove,
            PlanNeedsMove = planNeedsMove,
            MovePermittedNow = movePermittedNow,
            Regime = regime,
            SlidecastStepsPlanned = slideSteps,
            SlackToDeadlineSec = slackSec,
            RequiredMoveDistanceYalms = dist,
            StayedInLeyLines = stayedInLeyLines,
            HasStochasticPrior = stochastic.HasPrior,
            StochasticMoveProb = stochastic.MoveProb,
            StochasticMoveDistanceP95Yalms = stochastic.MoveDistanceP95Yalms,
            StochasticMoveDemandCvarGcds = stochastic.MoveDemandCvarGcds,
            StochasticLeyLinesDwellProb = stochastic.LeyLinesDwellProb,
            ExpectedInstantDemandMeanGcds = stochastic.ExpectedInstantDemandMeanGcds,
            TargetPoint = target,
            NextWaypoint = needsMove ? nextWp : player.Position,
            WaypointCount = needsMove ? wpCount : 0,
            HasSippWait = hasWait,
            WaitPoint = waitPt,
            WaitDurationSec = waitDur,
            TimeUntilMandatoryMoveSec = timeUntilMove,
            PreferredSlidecastDir = preferredDir,
            MustInterruptCast = mustInterrupt,
            WantSprint = wantSprint && needsMove,
            Tier = tier,
            TargetMinHazardSdf = minSdf,
            EvaluatedCandidates = evaluated,
            ExpandedSippNodes = expanded,
            NarrowGapRetries = retries,
            ElapsedMicroseconds = clock is null ? 0L : Math.Max(0L, clock.ElapsedMicroseconds - startUs)
        };
    }

    private static bool TryPlanSlidecastRatchet(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in SolverConfig config,
        float nowSec,
        float speed,
        float slideWin,
        float castWaitSec,
        float dist,
        Vector2 preferredDir,
        float deadlineSec,
        out byte steps)
    {
        var singleStepCap = MathF.Min(speed * slideWin, MaxSingleSlidecastStepYalms);
        if (dist <= singleStepCap)
        {
            steps = 1;
            return true;
        }

        if (config.MaxRatchetSteps >= 2 && dist <= MaxTwoStepRatchetDistYalms && preferredDir.LengthSquared() > 0.5f)
        {
            var gcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
            var step1Dist = MathF.Min(dist * 0.5f, singleStepCap);
            var remainingDist = MathF.Max(0f, dist - step1Dist);
            var midPt = player.Position + (preferredDir * step1Dist);
            var midTime = nowSec + castWaitSec + gcdSec;
            var totalTime = castWaitSec + gcdSec + (remainingDist / speed);
            var fitsDeadline = !float.IsFinite(deadlineSec) || (nowSec + totalTime <= deadlineSec - config.SnapshotCushionSec);

            if (fitsDeadline && IsPointSafeAt(ws, in domain, midPt, midTime, config))
            {
                steps = 2;
                return true;
            }
        }

        steps = 0;
        return false;
    }
}
