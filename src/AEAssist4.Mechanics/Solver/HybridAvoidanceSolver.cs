using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 分层混合几何避险求解器（L0 原地/解析直解 → L1 粗栅格 SIPP 时空搜索 → L2 连续精修与切线拉直）。
/// 已拆分 <see cref="CoarseSippPlanner"/> 与 <see cref="AnalyticRefiner"/>，并内置 4 态读条职业炮台门控。
/// </summary>
public sealed class HybridAvoidanceSolver
{
    private const float OuterRimAvoidanceDistanceYalms = 5.0f;
    private const float OuterRimAvoidanceWeight = 1.5f;
    private const float DefaultStopFlushMarginSec = 0.060f;
    private const float MinStopFlushMarginSec = 0.035f;
    private const float MaxStopFlushMarginSec = 0.100f;
    private const float EffectiveLeyLinesRadiusYalms = 2.85f;
    private const float LeyLinesRingRadiusYalms = 2.80f;
    private const float LeyLinesStayToleranceYalms = 0.02f;
    private const float LeyLinesCliffPenalty = 50.0f;
    private const float LeyLinesEdgeSoftWeightScale = 0.15f;
    private const float SlidecastBudgetPenalty = 15.0f;
    private const float BeyondRatchetPenalty = 6.0f;
    private const float PreferStaySoftSlackBonusSec = 0.25f;
    private const float UnsafeMoveThresholdYalms = 0.05f;
    private const float MinimaxWorstCaseAlpha = 0.65f;
    private const float MinimaxMovePenaltyWeight = 0.05f;
    private const float MinimaxTieBreakRawDistWeight = 0.01f;
    private const float StochasticCvarTailMass = 0.20f;
    private const float StochasticDistanceP95Quantile = 0.95f;
    private const int MaxL0Candidates = 80;
    private const int MaxBranchCandidates = 32;
    private const int LeyLinesRingPointCount = 12;
    private const float EmergencyHysteresisMarginYalms = 0.75f;
    private const float EmergencyHysteresisWindowSec = 1.0f;
    private const float SafeTargetHysteresisBonusYalms = 0.35f;
    private const float SafeTargetHysteresisMatchRadiusYalms = 0.75f;
    private const float SafeTargetHysteresisWindowSec = 1.5f;

    private bool _hasLastEmergencyTarget;
    private Vector2 _lastEmergencyTarget;
    private float _lastEmergencySec;
    private bool _hasLastSafeTarget;
    private Vector2 _lastSafeTarget;
    private float _lastSafeTargetSec;

    // 预分配最优档航点快照缓冲，避免 ExtraSafetyClearance 回退时重复求解 chosenCfg（MECH-032，零堆分配）。
    private readonly Vector2[] _savedWaypoints = new Vector2[SolverWorkspace.MaxWaypoints];
    private readonly float[] _savedArriveTimes = new float[SolverWorkspace.MaxWaypoints];
    private readonly float[] _savedDepartTimes = new float[SolverWorkspace.MaxWaypoints];
    private readonly TrajectoryMoveMode[] _savedModes = new TrajectoryMoveMode[SolverWorkspace.MaxWaypoints];
    private int _savedWaypointCount;
    private readonly int[] _savedCorridorCells = new int[SolverWorkspace.MaxCorridorLength];
    private int _savedCorridorLength;

    /// <summary>清空安全目标与应急逃生目标的跨帧迟滞缓存。</summary>
    public void ResetHysteresis()
    {
        _hasLastSafeTarget = false;
        _lastSafeTarget = Vector2.Zero;
        _lastSafeTargetSec = 0f;
        _hasLastEmergencyTarget = false;
        _lastEmergencyTarget = Vector2.Zero;
        _lastEmergencySec = 0f;
    }

    /// <summary>注入外部权威承诺目标，供同步/异步双核共享唯一目标迟滞源。</summary>
    public void ApplyExternalCommitment(
        bool hasSafeTarget,
        Vector2 safeTargetXZ,
        float safeTargetSec,
        bool hasEmergencyTarget = false,
        Vector2 emergencyTargetXZ = default,
        float emergencyTargetSec = 0f)
    {
        if (hasSafeTarget)
        {
            _hasLastSafeTarget = true;
            _lastSafeTarget = safeTargetXZ;
            _lastSafeTargetSec = safeTargetSec;
        }
        if (hasEmergencyTarget)
        {
            _hasLastEmergencyTarget = true;
            _lastEmergencyTarget = emergencyTargetXZ;
            _lastEmergencySec = emergencyTargetSec;
        }
    }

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
        var defaultBudget = LatencyBudgetModel.Default;
        var goalDeadline = goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec)
            ? goal.DeadlineSec
            : float.PositiveInfinity;
        return Solve(
            workspace, in domain, hazards, in goal, in player, nowSec, in config,
            computeClock, branchRegions, activeBranchMask, resolvedBranchId,
            goalDeadline, in defaultBudget, updateHysteresis: true, hasResolvedBranch: false);
    }

    /// <summary>执行单帧避险与随机多分支求解（支持目标截止死线、延迟预算模型与显式分支锁定，零堆分配）。</summary>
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
        byte resolvedBranchId,
        float goalDeadlineSec,
        in LatencyBudgetModel latencyBudget,
        bool updateHysteresis = true,
        bool hasResolvedBranch = false)
    {
        ArgumentNullException.ThrowIfNull(workspace);
        var startUs = computeClock?.ElapsedMicroseconds ?? 0L;
        var effectiveGoalDeadlineSec = goalDeadlineSec;
        if (goal.DeadlineSec > 0f && float.IsFinite(goal.DeadlineSec))
            effectiveGoalDeadlineSec = float.IsFinite(effectiveGoalDeadlineSec)
                ? MathF.Min(effectiveGoalDeadlineSec, goal.DeadlineSec)
                : goal.DeadlineSec;

        var extra = float.IsFinite(config.ExtraSafetyClearanceYalms) ? MathF.Max(0f, config.ExtraSafetyClearanceYalms) : 0f;
        SolverResult finalResult;
        if (extra <= 1e-3f)
        {
            finalResult = SolveWithEffectiveConfig(
                workspace, in domain, hazards, in goal, in player, nowSec, in config,
                computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                effectiveGoalDeadlineSec, in latencyBudget);
        }
        else
        {
            var hardMargin = config.SafetyMarginYalms;
            var hardCfg = config with { ExtraSafetyClearanceYalms = 0f };
            // M-02: 解耦 ExtraSafetyClearance 与 L0Stay 进入危险门槛：
            // 当玩家已处于硬边距安全区且满足目标，并且没有未抵达的活跃逃生承诺时，直接走硬边距 L0Stay，
            // 防止 ExtraSafetyClearance 拉高进入门槛导致在安全清障带内原地死锁或与 Macro 乒乓。
            var hasActiveEscapeCommitment = _hasLastSafeTarget
                && nowSec >= _lastSafeTargetSec - 0.1f
                && (nowSec - _lastSafeTargetSec) <= SafeTargetHysteresisWindowSec
                && Vector2.Distance(player.Position, _lastSafeTarget) > config.ArrivalDeadbandYalms
                && Vector2.Distance(player.Position, _lastSafeTarget) <= 30f;

            if (!hasActiveEscapeCommitment
                && CanStayAtHardMargin(workspace, in domain, hazards, in goal, in player, nowSec, in hardCfg))
            {
                finalResult = SolveWithEffectiveConfig(
                    workspace, in domain, hazards, in goal, in player, nowSec, in hardCfg,
                    computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                    effectiveGoalDeadlineSec, in latencyBudget);
            }
            else
            {
                var preferredMargin = hardMargin + extra;
                var prefCfg = config with
                {
                    SafetyMarginYalms = preferredMargin,
                    SoftMarginYalms = MathF.Max(config.SoftMarginYalms, preferredMargin + 0.5f),
                    ExtraSafetyClearanceYalms = 0f
                };
                var res = SolveWithEffectiveConfig(
                    workspace, in domain, hazards, in goal, in player, nowSec, in prefCfg,
                    computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                    effectiveGoalDeadlineSec, in latencyBudget);

                var selfInLeyLines = player.HasActiveLeyLines
                    && Vector2.Distance(player.Position, player.ActiveLeyLinesCenterXZ) <= EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms;
                var abandonedSoak = goal.Kind == GoalKind.SoakDisk && !goal.IsSatisfiedAt(res.TargetPoint, player.HasActiveLeyLines);
                var abandonedLeyLines = selfInLeyLines && !res.StayedInLeyLines;
                var tightDeadline = res.Tier != SolveTier.L0Stay && (res.MustInterruptCast || res.SlackToDeadlineSec < 0f);
                var needsRelax = res.Tier == SolveTier.Unavoidable || abandonedSoak || abandonedLeyLines || tightDeadline;

                if (needsRelax)
                    SaveWorkspacePlanSnapshot(workspace);

                if (needsRelax && extra >= 0.4f)
                {
                    var midMargin = hardMargin + (extra * 0.5f);
                    var midCfg = config with
                    {
                        SafetyMarginYalms = midMargin,
                        SoftMarginYalms = MathF.Max(config.SoftMarginYalms, midMargin + 0.5f),
                        ExtraSafetyClearanceYalms = 0f
                    };
                    var midRes = SolveWithEffectiveConfig(
                        workspace, in domain, hazards, in goal, in player, nowSec, in midCfg,
                        computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                        effectiveGoalDeadlineSec, in latencyBudget);
                    var midAbandonedSoak = goal.Kind == GoalKind.SoakDisk && !goal.IsSatisfiedAt(midRes.TargetPoint, player.HasActiveLeyLines);
                    var midAbandonedLl = selfInLeyLines && !midRes.StayedInLeyLines;
                    var midTight = midRes.Tier != SolveTier.L0Stay && (midRes.MustInterruptCast || midRes.SlackToDeadlineSec < 0f);
                    if (midRes.Tier != SolveTier.Unavoidable && !midAbandonedSoak && !midAbandonedLl && !midTight)
                    {
                        res = midRes;
                        needsRelax = false;
                    }
                    else if (res.Tier == SolveTier.Unavoidable && midRes.Tier != SolveTier.Unavoidable)
                    {
                        res = midRes;
                        SaveWorkspacePlanSnapshot(workspace);
                    }
                }

                if (needsRelax)
                {
                    var hardRes = SolveWithEffectiveConfig(
                        workspace, in domain, hazards, in goal, in player, nowSec, in hardCfg,
                        computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                        effectiveGoalDeadlineSec, in latencyBudget);
                    var hardAbandonedSoak = goal.Kind == GoalKind.SoakDisk && !goal.IsSatisfiedAt(hardRes.TargetPoint, player.HasActiveLeyLines);
                    var hardAbandonedLl = selfInLeyLines && !hardRes.StayedInLeyLines;
                    var hardRescuesDeadline = tightDeadline && hardRes.Tier != SolveTier.Unavoidable && !hardRes.MustInterruptCast && hardRes.SlackToDeadlineSec >= 0f;

                    if (res.Tier == SolveTier.Unavoidable
                        || (hardRes.Tier != SolveTier.Unavoidable
                            && ((abandonedSoak && !hardAbandonedSoak)
                                || (abandonedLeyLines && !hardAbandonedLl)
                                || hardRescuesDeadline)))
                    {
                        res = hardRes;
                    }
                    else
                    {
                        // 恢复先前更优档的工作区航点快照，避免冗余第 5 次重求解（MECH-032）。
                        RestoreWorkspacePlanSnapshot(workspace);
                    }
                }

                finalResult = res;
            }
        }

        if (updateHysteresis)
        {
            if (finalResult.Tier == SolveTier.Unavoidable && finalResult.PlanNeedsMove)
            {
                _hasLastEmergencyTarget = true;
                _lastEmergencyTarget = finalResult.TargetPoint;
                _lastEmergencySec = nowSec;
            }
            else
            {
                _hasLastEmergencyTarget = false;
            }

            if (finalResult.PlanNeedsMove
                && finalResult.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined or SolveTier.Unavoidable
                && finalResult.TargetMinHazardSdf >= 0f)
            {
                _hasLastSafeTarget = true;
                _lastSafeTarget = finalResult.TargetPoint;
                _lastSafeTargetSec = nowSec;
            }
            else if (!finalResult.PlanNeedsMove)
            {
                _hasLastSafeTarget = false;
            }
        }

        return finalResult;
    }

    private static bool CanStayAtHardMargin(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig hardCfg)
    {
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(player.Position))
            return false;
        if (!goal.IsSatisfiedAt(player.Position, player.HasActiveLeyLines))
            return false;

        workspace.BeginFrame();
        var traversalState = player.TraversalState;
        LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, hardCfg.L0HorizonSafeSec, in hardCfg, out _);
        return stayMinSdf >= 0f;
    }

    private void SaveWorkspacePlanSnapshot(SolverWorkspace ws)
    {
        var wc = Math.Clamp(ws.WaypointCount, 0, SolverWorkspace.MaxWaypoints);
        _savedWaypointCount = wc;
        if (wc > 0)
        {
            Array.Copy(ws.Waypoints, _savedWaypoints, wc);
            Array.Copy(ws.WaypointArriveTimes, _savedArriveTimes, wc);
            Array.Copy(ws.WaypointDepartTimes, _savedDepartTimes, wc);
            Array.Copy(ws.WaypointModes, _savedModes, wc);
        }
        var cc = Math.Clamp(ws.CorridorLength, 0, SolverWorkspace.MaxCorridorLength);
        _savedCorridorLength = cc;
        if (cc > 0)
            Array.Copy(ws.CorridorCells, _savedCorridorCells, cc);
    }

    private void RestoreWorkspacePlanSnapshot(SolverWorkspace ws)
    {
        ws.WaypointCount = _savedWaypointCount;
        if (_savedWaypointCount > 0)
        {
            Array.Copy(_savedWaypoints, ws.Waypoints, _savedWaypointCount);
            Array.Copy(_savedArriveTimes, ws.WaypointArriveTimes, _savedWaypointCount);
            Array.Copy(_savedDepartTimes, ws.WaypointDepartTimes, _savedWaypointCount);
            Array.Copy(_savedModes, ws.WaypointModes, _savedWaypointCount);
        }
        ws.CorridorLength = _savedCorridorLength;
        if (_savedCorridorLength > 0)
            Array.Copy(_savedCorridorCells, ws.CorridorCells, _savedCorridorLength);
    }

    private SolverResult SolveWithEffectiveConfig(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        IComputeClock? computeClock,
        long startUs,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        bool hasResolvedBranch,
        float goalDeadlineSec,
        in LatencyBudgetModel latencyBudget)
    {
        workspace.BeginFrame();
        var traversalState = player.TraversalState;
        var activeCount = LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
        var effectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
        var useSafeHysteresis = _hasLastSafeTarget
            && nowSec >= _lastSafeTargetSec - 0.1f
            && (nowSec - _lastSafeTargetSec) <= SafeTargetHysteresisWindowSec
            && Vector2.Distance(player.Position, _lastSafeTarget) <= 30f;

        var evaluated = 0;
        var goalSatisfiedAtSelf = goal.IsSatisfiedAt(player.Position, player.HasActiveLeyLines);

        // L0 Stay：原地通过 Horizon-Safe 闸门且满足目标。
        // 走廊（无界场地）下不以 1.5y 粗格中心的 CorridorPatch 探针否定玩家当前物理站位，避免贴墙/拐角时误触发避险抢占。
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, config.L0HorizonSafeSec, config, out var earliestThreatSec);
        var stayWithinArena = domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(player.Position);
        if (stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf)
        {
            evaluated++;
            // Tier D 极小极大预站位：当 >=2 个未排除随机分支且无即时致死危险时，优化最差/CVaR 加权滑步超额损失。
            if (BitOperations.PopCount((uint)activeBranchMask) >= 2 && !branchRegions.IsEmpty)
            {
                if (TrySelectMinimaxPrePosition(
                    workspace, in domain, in player, in goal, nowSec, in config,
                    branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                    out var prePos, out var preSdf, out var branchDeadlineSec, out var branchEvals))
                {
                    evaluated += branchEvals;
                    var preDist = Vector2.Distance(player.Position, prePos);
                    var preStoch = ComputeStochasticSummary(prePos, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                    if (preDist > config.ArrivalDeadbandYalms)
                    {
                        var preArrRel = preDist / speed;
                        workspace.SetSingleWaypoint(prePos, preArrRel, preArrRel, TrajectoryMoveMode.Run);
                        var effDeadline = float.IsFinite(earliestThreatSec)
                            ? earliestThreatSec
                            : (float.IsFinite(branchDeadlineSec) ? branchDeadlineSec : float.PositiveInfinity);
                        return BuildResult(
                            workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                            planNeedsMove: true, target: prePos, nextWp: prePos, wpCount: 1,
                            hasWait: false, waitPt: prePos, waitDur: 0f,
                            deadlineSec: effDeadline, goalDeadlineSec: float.PositiveInfinity,
                            goalSatisfiedAtSelf: true, tier: SolveTier.L0Analytic, minSdf: preSdf, evaluated: evaluated,
                            expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch);
                    }

                    return BuildResult(
                        workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                        planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                        hasWait: false, waitPt: player.Position, waitDur: 0f,
                        deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                        goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                        expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch);
                }
            }

            var stayStoch = ComputeStochasticSummary(player.Position, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                hasWait: false, waitPt: player.Position, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in stayStoch);
        }

        // L0 Analytic：对目标理想点、各原语解析逃生投影点、魔纹边界交点与特征点一步直解。
        Span<Vector2> candidates = stackalloc Vector2[MaxL0Candidates];
        var candCount = CollectL0Candidates(workspace, in domain, in player, in goal, nowSec, config, candidates, useSafeHysteresis, _lastSafeTarget);
        Span<Vector2> feasiblePts = stackalloc Vector2[MaxL0Candidates];
        Span<float> feasibleSdfs = stackalloc float[MaxL0Candidates];
        Span<float> feasibleDists = stackalloc float[MaxL0Candidates];
        var feasibleCount = 0;
        var anyInLeyLines = false;
        var anyWithinSlidecast = false;
        var llRadiusWithTol = EffectiveLeyLinesRadiusYalms + LeyLinesStayToleranceYalms;
        var slideWin = ResolveSlideWindow(in config);
        ComputeRatchetStepCaps(in player, in config, speed, slideWin, effectiveGcdSec, out var singleStepCap, out var subsequentStepCap);
        var maxRatchetSteps = Math.Max(1, (int)config.MaxRatchetSteps);
        var maxRatchetCap = singleStepCap + ((maxRatchetSteps - 1) * subsequentStepCap);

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
            if (float.IsNaN(minSdf) || minSdf < 0f) continue;

            // 无论是否存在动态旋转/移动危险，始终执行线段清障校验，防止 L0 直线穿过毒池或场地空洞。
            if (!AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, c, nowSec, arriveSec, config))
                continue;

            feasiblePts[feasibleCount] = c;
            feasibleSdfs[feasibleCount] = minSdf;
            feasibleDists[feasibleCount] = dist;
            feasibleCount++;

            if (player.HasActiveLeyLines && Vector2.Distance(c, player.ActiveLeyLinesCenterXZ) <= llRadiusWithTol)
                anyInLeyLines = true;
            if (dist <= singleStepCap)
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
            var hystBonus = useSafeHysteresis && Vector2.Distance(c, _lastSafeTarget) <= SafeTargetHysteresisMatchRadiusYalms
                ? SafeTargetHysteresisBonusYalms
                : 0f;

            float cost;
            if (config.TurretModeEnabled)
            {
                var extra = 0f;
                if (player.HasActiveLeyLines && anyInLeyLines && !inLl)
                    extra += LeyLinesCliffPenalty;
                if (!inLl && !domain.Arena.IsUnbounded)
                {
                    var distToEdge = domain.Arena.SignedDistanceInside(c, applyPlayerInset: true);
                    if (distToEdge < OuterRimAvoidanceDistanceYalms)
                        extra += OuterRimAvoidanceWeight * (OuterRimAvoidanceDistanceYalms - distToEdge);
                }
                if (anyWithinSlidecast && dist > singleStepCap)
                    extra += SlidecastBudgetPenalty;
                if (dist > maxRatchetCap)
                    extra += BeyondRatchetPenalty;

                var evalGoal = inLl ? llGoal : (player.HasActiveLeyLines ? goal with { IsInActiveLeyLines = true } : goal);
                cost = evalGoal.EvaluateCost(c, player.Position, minSdf, extra) - hystBonus;
            }
            else
            {
                cost = goal.EvaluateCost(c, player.Position, minSdf) - hystBonus;
            }

            if (cost < bestCost)
            {
                bestValid = true; bestCost = cost; bestPt = c; bestSdf = minSdf;
            }
        }

        if (bestValid)
        {
            var dist = Vector2.Distance(player.Position, bestPt);
            var moveThreshold = stayMinSdf < 0f ? UnsafeMoveThresholdYalms : config.ArrivalDeadbandYalms;
            var planNeedsMove = dist > moveThreshold;
            if (planNeedsMove)
            {
                var arrRel = dist / speed;
                workspace.SetSingleWaypoint(bestPt, arrRel, arrRel, TrajectoryMoveMode.Run);
            }
            var alreadyMissedSnapshot = stayMinSdf < 0f
                && float.IsFinite(earliestThreatSec)
                && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
            var l0Tier = alreadyMissedSnapshot && planNeedsMove ? SolveTier.Unavoidable : SolveTier.L0Analytic;
            var l0Stoch = ComputeStochasticSummary(bestPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: planNeedsMove, target: bestPt, nextWp: planNeedsMove ? bestPt : player.Position, wpCount: planNeedsMove ? 1 : 0,
                hasWait: false, waitPt: bestPt, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l0Tier, minSdf: bestSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in l0Stoch);
        }

        // L1 Coarse SIPP + L2 Analytic Refine（最多 MaxNarrowGapRetries 次窄缝封边重搜）。
        CoarseSippPlanner.BuildGrid(workspace, in domain, player.Position, nowSec, config);
        var retries = 0;
        var expandedTotal = 0;
        var maxRetries = Math.Clamp(config.MaxNarrowGapRetries, 0, 4);

        for (var attempt = 0; attempt <= maxRetries; attempt++)
        {
            if (!CoarseSippPlanner.Search(
                workspace, in domain, player.Position, in goal, speed, nowSec, config,
                out var goalNode, out var expanded, earliestThreatSec,
                hasPrevTarget: useSafeHysteresis, prevTarget: _lastSafeTarget))
            {
                expandedTotal += expanded;
                break;
            }
            expandedTotal += expanded;
            CoarseSippPlanner.ExtractCorridor(workspace, goalNode);

            var wpCount = AnalyticRefiner.RefineCorridor(workspace, in domain, player.Position, in goal, speed, nowSec, config,
                out var failedNarrow, out var failFrom, out var failTo, earliestThreatSec);

            if (!failedNarrow && wpCount > 0)
            {
                var nextWp = workspace.Waypoints[0];
                var finalPt = workspace.Waypoints[wpCount - 1];
                var pathLen = 0f;
                var prevWp = player.Position;
                for (var wi = 0; wi < wpCount; wi++)
                {
                    pathLen += Vector2.Distance(prevWp, workspace.Waypoints[wi]);
                    prevWp = workspace.Waypoints[wi];
                }
                var arriveSec = nowSec + MathF.Max(workspace.CorridorArrivalTimes[workspace.CorridorLength - 1], pathLen / speed);
                var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                    ? MathF.Max(config.TerminalDwellSec, (earliestThreatSec - arriveSec) + 0.1f)
                    : MathF.Max(0.1f, config.TerminalDwellSec);
                var finalSdf = EvaluateHorizonMinSdf(workspace, finalPt, arriveSec, evalHorizon, config, out _);
                if (finalSdf >= 0f)
                {
                    var hasWait = false;
                    var waitDur = 0f;
                    var waitPt = player.Position;
                    for (var wi = 0; wi < wpCount; wi++)
                    {
                        var wd = workspace.WaypointDepartTimes[wi] - workspace.WaypointArriveTimes[wi];
                        if (wd > 0.05f || workspace.WaypointModes[wi] == TrajectoryMoveMode.Wait)
                        {
                            hasWait = true;
                            waitDur = MathF.Max(0f, wd);
                            waitPt = workspace.Waypoints[wi];
                            break;
                        }
                    }

                    var moveThreshold = stayMinSdf < 0f ? UnsafeMoveThresholdYalms : config.ArrivalDeadbandYalms;
                    var planNeedsMove = pathLen > moveThreshold || Vector2.Distance(player.Position, finalPt) > moveThreshold;
                    var alreadyMissedSnapshot = stayMinSdf < 0f
                        && float.IsFinite(earliestThreatSec)
                        && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
                    var l2Tier = alreadyMissedSnapshot && planNeedsMove ? SolveTier.Unavoidable : SolveTier.L2AnalyticRefined;
                    var l2Stoch = ComputeStochasticSummary(finalPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                    return BuildResult(
                        workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                        planNeedsMove: planNeedsMove, target: finalPt, nextWp: planNeedsMove ? nextWp : player.Position, wpCount: wpCount,
                        hasWait: hasWait, waitPt: waitPt, waitDur: waitDur,
                        deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                        goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l2Tier, minSdf: finalSdf, evaluated: evaluated,
                        expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in l2Stoch);
                }

                break;
            }

            if (failedNarrow && attempt < maxRetries)
            {
                workspace.AddBlockedEdge(failFrom, failTo);
                retries++;
            }
        }

        // 无可行解：返回 Unavoidable 并指向距离当前位置最近的最大 SDF 逃生方向。
        workspace.WaypointCount = 0;
        var fallbackTarget = ComputeEmergencyEscapePoint(workspace, in domain, player.Position, nowSec, earliestThreatSec, config);
        var emergencyMoveThreshold = stayMinSdf < 0f ? UnsafeMoveThresholdYalms : config.ArrivalDeadbandYalms;
        var moveEmergency = Vector2.Distance(player.Position, fallbackTarget) > emergencyMoveThreshold;
        if (moveEmergency)
        {
            var emergArrRel = Vector2.Distance(player.Position, fallbackTarget) / speed;
            workspace.SetSingleWaypoint(fallbackTarget, emergArrRel, emergArrRel, TrajectoryMoveMode.Run);
        }
        var emergencyEvalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var emergStoch = ComputeStochasticSummary(fallbackTarget, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
        return BuildResult(
            workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
            planNeedsMove: moveEmergency, target: fallbackTarget, nextWp: moveEmergency ? fallbackTarget : player.Position, wpCount: moveEmergency ? 1 : 0,
            hasWait: false, waitPt: fallbackTarget, waitDur: 0f,
            deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
            goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: AnalyticRefiner.EvaluateMinSdf(workspace, fallbackTarget, emergencyEvalSec, config),
            evaluated: evaluated, expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in emergStoch);
    }

    /// <summary>
    /// 按玩家当前遍历状态、状态过期时刻与所在岛屿对单条危险原语执行 O(1) 条件过滤与窗口裁剪。
    /// 返回 false 表示该危险在当前状态/岛屿下完全免疫或无作用；返回 true 时 <paramref name="filtered"/> 为有效危险窗口。
    /// </summary>
    internal static bool TryFilterHazardForState(
        in HazardPrimitive hazard,
        float nowSec,
        in TraversalStateSnapshot traversalState,
        out HazardPrimitive filtered)
    {
        if (hazard.DangerWeight <= 0f || hazard.EndSec <= nowSec)
        {
            filtered = default;
            return false;
        }

        if (!hazard.StateCondition.HasAnyCondition)
        {
            filtered = hazard;
            return true;
        }

        if (!hazard.StateCondition.MatchesIsland(traversalState.CurrentIslandId))
        {
            filtered = default;
            return false;
        }

        var h = hazard;
        var activeMask = traversalState.ActiveMask;

        if (h.StateCondition.VulnerableOnlyWhenAny != TraversalStateMask.None)
        {
            var vulnMatch = (byte)(activeMask & h.StateCondition.VulnerableOnlyWhenAny);
            if (vulnMatch == 0)
            {
                filtered = default;
                return false;
            }

            if (TryComputeMaxActiveExpiry(vulnMatch, in traversalState, out var maxVulnExpiry))
            {
                if (maxVulnExpiry <= h.StartSec || maxVulnExpiry <= nowSec)
                {
                    filtered = default;
                    return false;
                }
                if (maxVulnExpiry < h.EndSec)
                    h = h with { EndSec = maxVulnExpiry };
            }
        }

        if (h.StateCondition.ImmuneWhenAny != TraversalStateMask.None)
        {
            var immMatch = (byte)(activeMask & h.StateCondition.ImmuneWhenAny);
            if (immMatch != 0)
            {
                if (!TryComputeMaxActiveExpiry(immMatch, in traversalState, out var maxImmExpiry)
                    || maxImmExpiry >= h.EndSec)
                {
                    filtered = default;
                    return false;
                }
                if (maxImmExpiry > h.StartSec)
                    h = h with { StartSec = MathF.Max(h.StartSec, maxImmExpiry) };
            }
        }

        if (h.EndSec <= MathF.Max(nowSec, h.StartSec - 1e-5f))
        {
            filtered = default;
            return false;
        }

        filtered = h;
        return true;
    }

    private static bool TryComputeMaxActiveExpiry(byte matchingBits, in TraversalStateSnapshot state, out float maxFiniteExpiry)
    {
        maxFiniteExpiry = 0f;
        for (var bit = 0; bit < 8; bit++)
        {
            if ((matchingBits & (1 << bit)) == 0)
                continue;
            var exp = state.GetStateExpirySec(bit);
            if (exp <= 0f || !float.IsFinite(exp))
                return false;
            if (exp > maxFiniteExpiry)
                maxFiniteExpiry = exp;
        }
        return true;
    }

    private static int LoadActiveHazards(
        SolverWorkspace ws,
        ReadOnlySpan<HazardPrimitive> hazards,
        float nowSec,
        in TraversalStateSnapshot traversalState)
    {
        var count = 0;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var filtered))
                continue;
            if (count < SolverWorkspace.MaxHazards)
            {
                ws.Hazards[count++] = filtered;
                continue;
            }

            // 超出容量上限 64 时优先保留更高 DangerWeight 或更早 StartSec 的危险（MECH-034）。
            var worstIdx = 0;
            var worstWeight = ws.Hazards[0].DangerWeight;
            var worstStart = ws.Hazards[0].StartSec;
            for (var j = 1; j < count; j++)
            {
                var w = ws.Hazards[j].DangerWeight;
                var s = ws.Hazards[j].StartSec;
                if (w < worstWeight || (w == worstWeight && s > worstStart))
                {
                    worstIdx = j;
                    worstWeight = w;
                    worstStart = s;
                }
            }
            if (filtered.DangerWeight > worstWeight
                || (filtered.DangerWeight == worstWeight && filtered.StartSec < worstStart))
            {
                ws.Hazards[worstIdx] = filtered;
            }
        }
        ws.ActiveHazardCount = count;
        return count;
    }

    private static int CollectL0Candidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        float nowSec,
        in SolverConfig cfg,
        Span<Vector2> dest,
        bool hasPrevSafeTarget = false,
        Vector2 prevSafeTarget = default)
    {
        var selfPos = player.Position;
        var count = goal.EmitGoalCandidates(selfPos, dest);
        var leyLinesSafeMargin = cfg.SafetyMarginYalms + 0.05f;
        var escapeMargin = ComputeEscapeMargin(in cfg);

        if (hasPrevSafeTarget && count < dest.Length)
            dest[count++] = prevSafeTarget;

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
                count += EmitHazardLeyLinesIntersections(in hz, llCenter, EffectiveLeyLinesRadiusYalms, leyLinesSafeMargin, dest[count..]);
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
                count += hz.EmitEscapeProjections(selfPos, escapeMargin, dest[count..]);
            if (count < dest.Length)
                count += hz.EmitAnalyticalFeaturePoints(selfPos, escapeMargin, dest[count..]);

            // 若存在活跃击退逆像，额外发射绕开落点并发毒池/AoE 的径向/定向逆像起跳候选点。
            if (hz.Kind == HazardKind.KnockbackPreImage && count < dest.Length)
                count += EmitKnockbackLandingAvoidanceCandidates(ws, in domain, in hz, selfPos, escapeMargin, dest[count..]);
        }
        return count;
    }

    private static int EmitKnockbackLandingAvoidanceCandidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in HazardPrimitive kbHazard,
        Vector2 selfPos,
        float escapeMargin,
        Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;

        var count = 0;
        var isDirectional = kbHazard.KnockbackMode is KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect;
        if (isDirectional)
        {
            var pushVec = kbHazard.Origin * kbHazard.Param1;
            var landing = selfPos + pushVec;
            Span<Vector2> proj = stackalloc Vector2[8];
            for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
            {
                ref readonly var other = ref ws.Hazards[i];
                if (other.Kind == HazardKind.KnockbackPreImage || other.EndSec <= kbHazard.StartSec - 0.1f || other.StartSec > kbHazard.StartSec + 0.6f)
                    continue;
                var atImpact = other.AtTime(kbHazard.StartSec);
                if (atImpact.SignedDistance(landing) < escapeMargin)
                {
                    var n = atImpact.EmitEscapeProjections(landing, escapeMargin, proj);
                    for (var k = 0; k < n && count < dest.Length; k++)
                        dest[count++] = domain.ClampWalkable(proj[k] - pushVec, kbHazard.StartSec);
                }
            }
            return count;
        }

        // 径向击退：围绕击退源点按 8 个方位角采样贴近源点的安全起跳环，避开落点侧的并发毒池。
        var origin = kbHazard.Origin;
        var toSelf = selfPos - origin;
        var baseDist = Math.Clamp(toSelf.Length(), 1.0f, MathF.Max(1.5f, kbHazard.Param2 - MathF.Abs(kbHazard.Param1) - escapeMargin));
        var baseAngle = toSelf.LengthSquared() > 1e-5f ? MathF.Atan2(toSelf.X, toSelf.Y) : 0f;
        const int RingCount = 8;
        for (var k = 1; k < RingCount && count < dest.Length; k++)
        {
            var ang = baseAngle + (k * (2f * MathF.PI / RingCount));
            var dir = HazardPrimitive.DirectionFromFacing(ang);
            dest[count++] = domain.ClampWalkable(origin + (dir * baseDist), kbHazard.StartSec);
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
            if (h.EndSec <= fromSec || h.StartSec - cfg.SnapshotCushionSec > toSec)
                continue;

            var winStart = MathF.Max(fromSec, h.StartSec);
            var winEnd = MathF.Min(toSec, h.EndSec);
            if (h.IsMovingOrRotating && winEnd > winStart + 1e-4f)
            {
                var sdf = HazardSweep.EvaluateMinSdf(in h, p, winStart, winEnd, cfg.SafetyMarginYalms, out var firstHitSec) - cfg.SafetyMarginYalms;
                if (float.IsNaN(sdf))
                    sdf = float.NegativeInfinity;
                if (sdf < 0f && firstHitSec < earliestThreatSec)
                    earliestThreatSec = firstHitSec;
                if (sdf < minSdf)
                    minSdf = sdf;
            }
            else
            {
                var evalSec = MathF.Max(fromSec, MathF.Min(h.StartSec, toSec));
                var sdf = h.SignedDistanceAt(p, evalSec) - cfg.SafetyMarginYalms;
                if (float.IsNaN(sdf))
                    sdf = float.NegativeInfinity;
                var threatSec = MathF.Max(fromSec, h.StartSec);
                if (sdf < 0f && threatSec < earliestThreatSec)
                    earliestThreatSec = threatSec;
                if (sdf < minSdf)
                    minSdf = sdf;

                // 击退解析逆像除校验场地边界外，同步校验击退落点是否踩入并发非击退 AoE/毒池（含动态扫描）。
                if (h.Kind == HazardKind.KnockbackPreImage && h.StartSec >= fromSec - 0.1f && h.StartSec - cfg.SnapshotCushionSec <= toSec)
                {
                    var landing = KnockbackPreImage.ComputeLandingPointFromPrimitive(in h, p);
                    var landingSdf = CoarseSippPlanner.EvaluateLandingHazardsMinSdf(ws, landing, h.StartSec, cfg);
                    if (landingSdf < 0f && threatSec < earliestThreatSec)
                        earliestThreatSec = threatSec;
                    if (landingSdf < minSdf)
                        minSdf = landingSdf;
                }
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
        bool hasResolvedBranch,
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
            if (hasResolvedBranch && b != resolvedBranchId)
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

        var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : cfg.DefaultPlayerSpeedYalmsPerSec;
        var slideWin = ResolveSlideWindow(in cfg);
        var singleSlideAllowance = speed * slideWin;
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
            if (float.IsNaN(sdf) || sdf < 0f)
                continue;

            var arriveSec = nowSec + (Vector2.Distance(player.Position, c) / speed);
            if (!AnalyticRefiner.IsSegmentClear(ws, in domain, player.Position, c, nowSec, arriveSec, cfg))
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
                var dSc = singleSlideAllowance * scSteps;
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
        byte resolvedBranchId,
        bool hasResolvedBranch)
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
            if (hasResolvedBranch && b != resolvedBranchId)
                continue;
            ref readonly var r = ref branchRegions[b];
            if (!r.IsValid)
                continue;

            var d = r.DistanceToSafeRegion(evalPos);
            var p = r.Probability > 0f ? r.Probability : 1f;
            var scSteps = r.SlidecastAllowanceSteps > 0 ? r.SlidecastAllowanceSteps : (byte)1;
            var scAllowance = speed * ResolveSlideWindow(in cfg) * scSteps;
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

    private static float ComputeEscapeMargin(in SolverConfig cfg) =>
        cfg.SafetyMarginYalms + MathF.Max(0f, cfg.ArrivalDeadbandYalms) + 0.10f;

    private Vector2 ComputeEmergencyEscapePoint(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, float earliestThreatSec, in SolverConfig cfg)
    {
        var evalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var best = selfPos;
        var bestSdf = AnalyticRefiner.EvaluateMinSdf(ws, selfPos, evalSec, cfg);
        if (float.IsNaN(bestSdf))
            bestSdf = float.NegativeInfinity;
        var minMoveDist = MathF.Max(0.35f, cfg.ArrivalDeadbandYalms);

        // 紧急回退承诺迟滞：上一帧应急目标仍有效且未抵达时优先保持，只有显著更优（+0.75y）的候选才切换，避免每帧 NE/SE 往复抖动。
        var hasCommitted = _hasLastEmergencyTarget
            && MathF.Abs(nowSec - _lastEmergencySec) <= EmergencyHysteresisWindowSec;
        var switchThresholdSdf = bestSdf;
        if (hasCommitted)
        {
            var prevClamped = domain.ClampWalkable(_lastEmergencyTarget, evalSec);
            if (Vector2.Distance(selfPos, prevClamped) > minMoveDist)
            {
                var prevSdf = AnalyticRefiner.EvaluateMinSdf(ws, prevClamped, evalSec, cfg);
                if (!float.IsNaN(prevSdf) && prevSdf >= bestSdf - 0.15f)
                {
                    best = prevClamped;
                    bestSdf = prevSdf;
                    switchThresholdSdf = prevSdf + EmergencyHysteresisMarginYalms;
                }
            }
        }

        var escapeMargin = ComputeEscapeMargin(in cfg) + 0.05f;
        Span<Vector2> proj = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            var count = ws.Hazards[i].AtTime(evalSec).EmitEscapeProjections(selfPos, escapeMargin, proj);
            for (var k = 0; k < count; k++)
            {
                var c = domain.ClampWalkable(proj[k], evalSec);
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf))
                    continue;
                // 绝不因迟滞锁死在不安全（bestSdf < 0）的旧应急目标上而拒绝真正安全（sdf >= 0）的候选点。
                var isSafeUpgrade = sdf >= 0f && bestSdf < 0f;
                if (isSafeUpgrade || (sdf > switchThresholdSdf && sdf > bestSdf))
                {
                    bestSdf = sdf;
                    switchThresholdSdf = sdf;
                    best = c;
                }
            }
        }
        return best;
    }

    private static SolverResult BuildResult(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in SolverConfig config,
        in LatencyBudgetModel latencyBudget,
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
        float goalDeadlineSec,
        bool goalSatisfiedAtSelf,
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
        var chordDist = delta.Length();
        var preferredDir = chordDist > 1e-4f ? delta / chordDist : Vector2.Zero;

        // 按真实精修折线长度计算位移距离与耗时，避免绕行毒池时用欧氏弦长高估宽裕时间。
        var pathLen = 0f;
        if (planNeedsMove)
        {
            if (ws.WaypointCount > 0)
            {
                var prev = player.Position;
                for (var i = 0; i < ws.WaypointCount; i++)
                {
                    pathLen += Vector2.Distance(prev, ws.Waypoints[i]);
                    prev = ws.Waypoints[i];
                }
            }
            else
            {
                pathLen = chordDist;
            }
        }

        var effectiveDeadlineSec = deadlineSec;
        if (!goalSatisfiedAtSelf && float.IsFinite(goalDeadlineSec))
        {
            effectiveDeadlineSec = float.IsFinite(effectiveDeadlineSec)
                ? MathF.Min(effectiveDeadlineSec, goalDeadlineSec)
                : goalDeadlineSec;
        }

        var budgetSec = MathF.Max(config.SnapshotCushionSec, latencyBudget.ComputeExitMarginSec(willStopAtGoal: true));
        var travelSec = planNeedsMove ? MathF.Max(0f, pathLen - config.ArrivalDeadbandYalms) / speed : 0f;
        var slackSec = float.IsFinite(effectiveDeadlineSec)
            ? effectiveDeadlineSec - nowSec - travelSec - budgetSec
            : float.PositiveInfinity;
        var sprintSpeed = MathF.Max(speed, config.SprintSpeedYalmsPerSec);
        var sprintTravelSec = planNeedsMove ? MathF.Max(0f, pathLen - config.ArrivalDeadbandYalms) / sprintSpeed : 0f;
        var slackWithSprint = float.IsFinite(effectiveDeadlineSec)
            ? effectiveDeadlineSec - nowSec - sprintTravelSec - budgetSec
            : float.PositiveInfinity;
        var wantSprint = tier == SolveTier.Unavoidable
            ? planNeedsMove
            : ComputeWantSprint(planNeedsMove, pathLen, effectiveDeadlineSec, nowSec, speed, budgetSec, in config);

        var slideWin = ResolveSlideWindow(in config);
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
            timeUntilMove = !planNeedsMove || !float.IsFinite(effectiveDeadlineSec)
                ? float.PositiveInfinity
                : (tier == SolveTier.Unavoidable ? 0f : MathF.Max(0f, effectiveDeadlineSec - nowSec - budgetSec));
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
        else if (slackSec < 0f)
        {
            // R3 EmergencyBreak：死线已不足，任何 HoldPolicyMode 都绝不能覆盖逃生。
            regime = CasterMovementRegime.EmergencyBreak;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = player.IsCasting && !player.SlidecastWindowActive;
            timeUntilMove = 0f;
        }
        else if (config.HoldPolicyMode == TimelineTurretHoldMode.ImmediateMove)
        {
            // ImmediateMove：跳过站桩与滑步棘轮滞后，立即切入 PlannedInstant（仍不打断非紧急读条）。
            regime = CasterMovementRegime.PlannedInstant;
            movePermittedNow = !player.IsCasting || player.SlidecastWindowActive;
            needsMove = movePermittedNow;
            mustInterrupt = false;
            timeUntilMove = 0f;
        }
        else
        {
            var holdSlack = config.HoldPolicyMode == TimelineTurretHoldMode.PreferStay && slackSec > 0f
                ? sCur + PreferStaySoftSlackBonusSec
                : sCur;

            if (holdSlack >= 0f && TryPlanSlidecastRatchet(ws, in domain, in player, in config, nowSec, speed, slideWin, castWaitSec, pathLen, preferredDir, effectiveDeadlineSec, out slideSteps))
            {
                // R1 SlidecastRatchet：1..MaxRatchetSteps 步滑步棘轮可达；读条未进滑步窗时先锁移动、仅预报计划。
                regime = CasterMovementRegime.SlidecastRatchet;
                movePermittedNow = !player.IsCasting || player.SlidecastWindowActive;
                needsMove = movePermittedNow;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(slackSec) ? MathF.Max(0f, slackSec + slideWin) : float.PositiveInfinity;
            }
            else if (holdSlack >= 0f && player.IsCasting && !player.SlidecastWindowActive && slackSec > 0f)
            {
                // R0 TurretHold：正在读条且非滑步窗，剩余宽裕足够等待当前读条完成（且非 1-2 步滑步棘轮解）。
                regime = CasterMovementRegime.TurretHold;
                movePermittedNow = false;
                needsMove = false;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(slackSec) ? MathF.Max(0f, slackSec + slideWin) : float.PositiveInfinity;
            }
            else if (player.IsCasting && !player.SlidecastWindowActive && castWaitSec > slackSec)
            {
                // R3 EmergencyBreak：当前读条无法在死线前完成，立刻打断逃生。
                regime = CasterMovementRegime.EmergencyBreak;
                movePermittedNow = true;
                needsMove = true;
                mustInterrupt = true;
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
        }

        GuideUrgencyTier urgencyTier;
        float urgency01;
        var sprintRescues = float.IsFinite(slackWithSprint) && slackWithSprint >= 0f && minSdf >= 0f;
        if (!planNeedsMove)
        {
            urgencyTier = GuideUrgencyTier.None;
            urgency01 = 0f;
        }
        else if (!needsMove)
        {
            urgencyTier = GuideUrgencyTier.PreviewHold;
            urgency01 = float.IsFinite(slackSec) ? Math.Clamp(1f - (slackSec / 2.0f), 0f, 1f) : 0f;
        }
        else if (slackSec < 0f && wantSprint && sprintRescues)
        {
            urgencyTier = GuideUrgencyTier.SprintRequired;
            urgency01 = 1f;
        }
        else if (tier == SolveTier.Unavoidable || (float.IsFinite(slackWithSprint) && slackWithSprint < 0f))
        {
            urgencyTier = GuideUrgencyTier.Unavoidable;
            urgency01 = 1f;
        }
        else if (slackSec <= 0.35f)
        {
            urgencyTier = GuideUrgencyTier.Critical;
            urgency01 = Math.Clamp(1f - (slackSec / 2.0f), 0f, 1f);
        }
        else if (slackSec <= 1.5f)
        {
            urgencyTier = GuideUrgencyTier.Tightening;
            urgency01 = Math.Clamp(1f - (slackSec / 2.0f), 0f, 1f);
        }
        else
        {
            urgencyTier = GuideUrgencyTier.Comfortable;
            urgency01 = float.IsFinite(slackSec) ? Math.Clamp(1f - (slackSec / 2.0f), 0f, 1f) : 0f;
        }

        return new SolverResult
        {
            NeedsMove = needsMove,
            PlanNeedsMove = planNeedsMove,
            MovePermittedNow = movePermittedNow,
            Regime = regime,
            SlidecastStepsPlanned = slideSteps,
            SlackToDeadlineSec = slackSec,
            EarliestThreatSec = effectiveDeadlineSec,
            PathLengthYalms = pathLen,
            EstimatedTravelSec = travelSec,
            UrgencyTier = urgencyTier,
            Urgency01 = urgency01,
            RequiredMoveDistanceYalms = planNeedsMove ? pathLen : chordDist,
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

    /// <summary>计算单次读条周期内的锁定时间、可自由移动时间与单步可达距离（零堆分配）。</summary>
    public static void ComputeCastMoveBudget(
        float castSec,
        float gcdSec,
        float slideWinSec,
        float speedYps,
        out float lockedSec,
        out float freeMoveSec,
        out float stepReachYalms)
    {
        var safeCast = MathF.Max(0f, castSec);
        var safeGcd = MathF.Max(0f, gcdSec);
        var safeSlide = MathF.Max(0f, slideWinSec);
        var safeSpeed = MathF.Max(0f, speedYps);
        lockedSec = MathF.Max(0f, safeCast - safeSlide);
        freeMoveSec = safeCast <= 0f
            ? safeGcd
            : (safeCast >= safeGcd
                ? safeSlide
                : MathF.Min(safeGcd, safeGcd - safeCast + safeSlide));
        stepReachYalms = safeSpeed * freeMoveSec;
    }

    private static float ResolveSlideWindow(in SolverConfig config) =>
        Math.Clamp(config.SlidecastWindowSec > 0f ? config.SlidecastWindowSec : 0.45f, 0.25f, 0.50f);

    private static bool ComputeWantSprint(
        bool planNeedsMove,
        float pathDistance,
        float earliestThreatSec,
        float nowSec,
        float speed,
        float budgetSec,
        in SolverConfig config)
    {
        if (!planNeedsMove || !float.IsFinite(earliestThreatSec))
            return false;
        var effDist = MathF.Max(0f, pathDistance - config.ArrivalDeadbandYalms);
        var timeLeft = MathF.Max(0f, earliestThreatSec - nowSec - budgetSec);
        return (effDist / speed) > timeLeft && (effDist / config.SprintSpeedYalmsPerSec) <= timeLeft;
    }

    private static float ComputeStepReach(
        float castTotalSec,
        bool hasNextHardcast,
        float gcdSec,
        float slideWin,
        float speed,
        float stopFlushSec)
    {
        ComputeCastMoveBudget(castTotalSec, gcdSec, slideWin, speed, out _, out var rawFreeMoveSec, out _);
        if (!hasNextHardcast)
            return speed * rawFreeMoveSec;

        var postCastGap = MathF.Max(0f, rawFreeMoveSec - slideWin);
        var effFreeMoveSec = slideWin + MathF.Max(0f, postCastGap - stopFlushSec);
        return speed * effFreeMoveSec;
    }

    private static void ComputeRatchetStepCaps(
        in SolverPlayerState player,
        in SolverConfig config,
        float speed,
        float slideWin,
        float gcdSec,
        out float step1Cap,
        out float subsequentStepCap)
    {
        var pureSlideCap = speed * slideWin;
        var stopFlushSec = player.StopFlushMarginSec > 0f
            ? Math.Clamp(player.StopFlushMarginSec, MinStopFlushMarginSec, MaxStopFlushMarginSec)
            : DefaultStopFlushMarginSec;
        var hasNextHardcast = player.NextCastDurationSec is > 0f;

        step1Cap = player.CurrentCastTotalSec > 0f
            ? ComputeStepReach(player.CurrentCastTotalSec, hasNextHardcast, gcdSec, slideWin, speed, stopFlushSec)
            : pureSlideCap;

        subsequentStepCap = player.NextCastDurationSec is { } nextCastSec && nextCastSec > 0f
            ? ComputeStepReach(nextCastSec, hasNextHardcast: true, gcdSec, slideWin, speed, stopFlushSec)
            : pureSlideCap;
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
        var gcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
        ComputeRatchetStepCaps(in player, in config, speed, slideWin, gcdSec, out var step1Cap, out var subsequentStepCap);
        if (dist <= step1Cap)
        {
            steps = 1;
            return true;
        }

        var maxSteps = Math.Max(1, (int)config.MaxRatchetSteps);
        if (maxSteps < 2 || preferredDir.LengthSquared() <= 0.5f)
        {
            steps = 0;
            return false;
        }

        var maxTotalDist = step1Cap + ((maxSteps - 1) * subsequentStepCap);
        if (dist > maxTotalDist)
        {
            steps = 0;
            return false;
        }

        var effectiveDeadline = float.IsFinite(deadlineSec)
            ? deadlineSec - config.SnapshotCushionSec
            : float.PositiveInfinity;

        for (var k = 2; k <= maxSteps; k++)
        {
            var kCap = step1Cap + ((k - 1) * subsequentStepCap);
            if (dist > kCap)
                continue;

            var ok = true;
            var prevPt = player.Position;
            var travelled = 0f;
            var stepShare = dist / k;

            for (var j = 1; j <= k; j++)
            {
                var stepCap = j == 1 ? step1Cap : subsequentStepCap;
                var moveDist = j == k
                    ? MathF.Max(0f, dist - travelled)
                    : MathF.Min(stepCap, MathF.Min(stepShare, dist - travelled));
                var remainingAfterCap = (k - j) * subsequentStepCap;
                var minNeededNow = MathF.Max(0f, (dist - travelled) - remainingAfterCap);
                if (moveDist < minNeededNow)
                    moveDist = MathF.Min(stepCap, minNeededNow);

                var nextTravelled = travelled + moveDist;
                var nextPt = player.Position + (preferredDir * nextTravelled);
                var hopTime = nowSec + castWaitSec + ((j - 1) * gcdSec);
                var legEndTime = hopTime + (moveDist / speed);

                if (float.IsFinite(effectiveDeadline) && legEndTime > effectiveDeadline)
                {
                    ok = false;
                    break;
                }

                if (j < k && !IsPointSafeAt(ws, in domain, nextPt, hopTime + gcdSec, config))
                {
                    ok = false;
                    break;
                }

                if (!AnalyticRefiner.IsSegmentClear(ws, in domain, prevPt, nextPt, hopTime, legEndTime, config))
                {
                    ok = false;
                    break;
                }

                prevPt = nextPt;
                travelled = nextTravelled;
            }

            if (ok)
            {
                steps = (byte)k;
                return true;
            }
        }

        steps = 0;
        return false;
    }
}
