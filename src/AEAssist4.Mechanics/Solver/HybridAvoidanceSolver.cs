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
    private const float DefaultStationRadiusYalms = 2.85f;
    private const float DefaultStationStayToleranceYalms = 0.02f;
    private const float DefaultStationCliffPenalty = 50.0f;
    private const float SlidecastBudgetPenalty = 15.0f;
    private const float BeyondRatchetPenalty = 6.0f;
    private const float PreferStaySoftSlackBonusSec = 0.25f;
    private const float UnsafeMoveThresholdYalms = 0.05f;
    private const float MinimaxWorstCaseAlpha = 0.65f;
    private const float MinimaxMovePenaltyWeight = 0.05f;
    private const float MinimaxTieBreakRawDistWeight = 0.01f;
    private const float StochasticCvarTailMass = 0.20f;
    private const float StochasticDistanceP95Quantile = 0.95f;
    private const int MaxL0Candidates = 128;
    private const int MaxAftermathCandidates = 24;
    private const int TopKLookaheadBudget = 20;
    private const int MaxBranchCandidates = 32;
    private const float EmergencyHysteresisMarginYalms = 1.25f;
    private const float EmergencyLargeJumpDistanceYalms = 6.0f;
    private const float EmergencyLargeJumpMarginYalms = 2.50f;
    private const float EmergencyMinCommitSec = 0.45f;
    private const float EmergencyHysteresisWindowSec = 1.25f;
    private const float EmergencyKeepCommittedMaxLossSdf = 0.50f;
    private const float SafeTargetHysteresisBonusYalms = 0.90f;
    private const float SafeTargetHysteresisMatchRadiusYalms = 0.75f;
    private const float SafeTargetHysteresisFadeRadiusYalms = 3.0f;
    private const float SafeTargetHysteresisDirBonusYalms = 0.45f;
    private const float SafeTargetHysteresisReversalPenaltyYalms = 1.25f;
    private const float SafeTargetHysteresisWindowSec = 1.5f;
    private const float SafeTargetMinCommitSec = 0.45f;
    private const float SafeTargetLargeJumpDistanceYalms = 3.5f;
    private const float SafeTargetLargeJumpMarginYalms = 2.0f;
    private const float SafeTargetCrossTierMarginYalms = 1.6f;
    private const float SafeTargetCommitOverrideCostYalms = 4.0f;
    private const float SafeTargetSwitchResetRadiusYalms = 1.0f;

    private static float ComputeSafeTargetHysteresisBonus(
        Vector2 candidate,
        Vector2 selfPos,
        Vector2 lastSafeTarget,
        bool useSafeHysteresis)
    {
        if (!useSafeHysteresis)
            return 0f;

        var d = Vector2.Distance(candidate, lastSafeTarget);
        float bonus;
        if (d <= SafeTargetHysteresisMatchRadiusYalms)
            bonus = SafeTargetHysteresisBonusYalms;
        else if (d < SafeTargetHysteresisFadeRadiusYalms)
            bonus = SafeTargetHysteresisBonusYalms * (1f - ((d - SafeTargetHysteresisMatchRadiusYalms) / (SafeTargetHysteresisFadeRadiusYalms - SafeTargetHysteresisMatchRadiusYalms)));
        else
            bonus = 0f;

        var prevVec = lastSafeTarget - selfPos;
        var candVec = candidate - selfPos;
        var prevLenSq = prevVec.LengthSquared();
        var candLenSq = candVec.LengthSquared();
        if (prevLenSq > 0.04f && candLenSq > 0.04f)
        {
            var invNorm = 1f / MathF.Sqrt(prevLenSq * candLenSq);
            var cos = Vector2.Dot(prevVec, candVec) * invNorm;
            if (cos >= 0.35f)
                bonus += SafeTargetHysteresisDirBonusYalms * cos;
            else if (cos < -0.40f)
                bonus -= SafeTargetHysteresisReversalPenaltyYalms;
        }

        return bonus;
    }

    private bool _hasLastEmergencyTarget;
    private Vector2 _lastEmergencyTarget;
    private float _lastEmergencySec;
    private float _lastEmergencySwitchSec;
    private bool _hasLastSafeTarget;
    private Vector2 _lastSafeTarget;
    private float _lastSafeTargetSec;
    private float _lastSafeSwitchSec;
    private SolveTier _lastSafeTier;

    // 预分配 Wave 0 阶段降级过滤缓冲（零堆分配），避免多波联合无解时回退至盲目 Unavoidable。
    private readonly HazardPrimitive[] _wave0Hazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardPrimitive[] _wave0FutureHazards = new HazardPrimitive[SolverWorkspace.MaxFutureHazards];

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
        _lastSafeSwitchSec = 0f;
        _lastSafeTier = SolveTier.None;
        _hasLastEmergencyTarget = false;
        _lastEmergencyTarget = Vector2.Zero;
        _lastEmergencySec = 0f;
        _lastEmergencySwitchSec = 0f;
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
            var changed = !_hasLastSafeTarget || Vector2.Distance(_lastSafeTarget, safeTargetXZ) > SafeTargetSwitchResetRadiusYalms;
            _hasLastSafeTarget = true;
            _lastSafeTarget = safeTargetXZ;
            _lastSafeTargetSec = safeTargetSec;
            if (changed)
                _lastSafeSwitchSec = safeTargetSec;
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
        public float StationDwellProb { get; init; }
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

    /// <summary>执行分层目标（多硬约束交集 + 全职业连续输出价值场 + 可选未来波次联合优化）单帧求解（零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        ReadOnlySpan<HazardPrimitive> futureHazards = default,
        IComputeClock? computeClock = null)
    {
        var defaultBudget = LatencyBudgetModel.Default;
        var deadline = hardConstraints.EarliestDeadlineSec;
        var primaryGoal = hardConstraints.PrimaryGoal;
        var noMobility = MobilityOptionBuffer.Empty;
        return SolveInternal(
            workspace, in domain, hazards, in primaryGoal, in hardConstraints, in combatValue,
            useLayeredObjective: true, futureHazards, in noMobility, in player, nowSec, in config,
            computeClock, ReadOnlySpan<BranchSafeRegion>.Empty, activeBranchMask: 0, resolvedBranchId: 0,
            deadline, in defaultBudget, updateHysteresis: true, hasResolvedBranch: false);
    }

    /// <summary>执行分层目标、多波前瞻与离散位移边联合求解（零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in MobilityOptionBuffer mobilityOptions,
        IComputeClock? computeClock = null)
    {
        var defaultBudget = LatencyBudgetModel.Default;
        var deadline = hardConstraints.EarliestDeadlineSec;
        var primaryGoal = hardConstraints.PrimaryGoal;
        return SolveInternal(
            workspace, in domain, hazards, in primaryGoal, in hardConstraints, in combatValue,
            useLayeredObjective: true, futureHazards, in mobilityOptions, in player, nowSec, in config,
            computeClock, ReadOnlySpan<BranchSafeRegion>.Empty, activeBranchMask: 0, resolvedBranchId: 0,
            deadline, in defaultBudget, updateHysteresis: true, hasResolvedBranch: false);
    }

    /// <summary>执行分层目标与随机多分支完整联合求解（支持多硬约束、输出价值场、未来波次与延迟预算模型，零堆分配）。</summary>
    public SolverResult Solve(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig config,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        IComputeClock? computeClock,
        ReadOnlySpan<BranchSafeRegion> branchRegions,
        byte activeBranchMask,
        byte resolvedBranchId,
        float goalDeadlineSec,
        in LatencyBudgetModel latencyBudget,
        bool updateHysteresis = true,
        bool hasResolvedBranch = false)
    {
        var primaryGoal = hardConstraints.PrimaryGoal;
        var effectiveDeadline = goalDeadlineSec;
        var hcDeadline = hardConstraints.EarliestDeadlineSec;
        if (float.IsFinite(hcDeadline))
            effectiveDeadline = float.IsFinite(effectiveDeadline) ? MathF.Min(effectiveDeadline, hcDeadline) : hcDeadline;
        var noMobility = MobilityOptionBuffer.Empty;
        return SolveInternal(
            workspace, in domain, hazards, in primaryGoal, in hardConstraints, in combatValue,
            useLayeredObjective: true, futureHazards, in noMobility, in player, nowSec, in config,
            computeClock, branchRegions, activeBranchMask, resolvedBranchId,
            effectiveDeadline, in latencyBudget, updateHysteresis, hasResolvedBranch);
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
        var hardConstraints = HardConstraintBuffer.FromGoal(in goal);
        var inactiveValue = CombatValueField.None;
        var noMobility = MobilityOptionBuffer.Empty;
        return SolveInternal(
            workspace, in domain, hazards, in goal, in hardConstraints, in inactiveValue,
            useLayeredObjective: false, ReadOnlySpan<HazardPrimitive>.Empty, in noMobility, in player, nowSec, in config,
            computeClock, branchRegions, activeBranchMask, resolvedBranchId,
            goalDeadlineSec, in latencyBudget, updateHysteresis, hasResolvedBranch);
    }

    internal SolverResult SolveInternal(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        ReadOnlySpan<HazardPrimitive> futureHazards,
        in MobilityOptionBuffer mobilityOptions,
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
        if (useLayeredObjective)
        {
            var hcDeadline = hardConstraints.EarliestDeadlineSec;
            if (float.IsFinite(hcDeadline))
                effectiveGoalDeadlineSec = float.IsFinite(effectiveGoalDeadlineSec)
                    ? MathF.Min(effectiveGoalDeadlineSec, hcDeadline)
                    : hcDeadline;
        }

        var extra = float.IsFinite(config.ExtraSafetyClearanceYalms) ? MathF.Max(0f, config.ExtraSafetyClearanceYalms) : 0f;
        SolverResult finalResult;
        if (extra <= 1e-3f)
        {
            finalResult = SolveWithEffectiveConfig(
                workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, futureHazards,
                in player, nowSec, in config,
                computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                effectiveGoalDeadlineSec, in latencyBudget);
        }
        else
        {
            var hardMargin = config.SafetyMarginYalms;
            var hardCfg = config with { ExtraSafetyClearanceYalms = 0f };
            // M-02 + 零 DPS 损失原则：当玩家在硬边距下已安全且满足硬约束与攻击环/读条要求，且无未完成逃生承诺时，直接走硬边距 L0Stay。
            var hasActiveEscapeCommitment = _hasLastSafeTarget
                && nowSec >= _lastSafeTargetSec - 0.1f
                && (nowSec - _lastSafeTargetSec) <= SafeTargetHysteresisWindowSec
                && Vector2.Distance(player.Position, _lastSafeTarget) > config.ArrivalDeadbandYalms
                && Vector2.Distance(player.Position, _lastSafeTarget) <= 30f;

            if (!hasActiveEscapeCommitment
                && CanStayAtHardMargin(workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, in player, nowSec, in hardCfg))
            {
                finalResult = SolveWithEffectiveConfig(
                    workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, futureHazards,
                    in player, nowSec, in hardCfg,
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
                    workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, futureHazards,
                    in player, nowSec, in prefCfg,
                    computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                    effectiveGoalDeadlineSec, in latencyBudget);

                var selfInStationAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor)
                    && primaryAnchor.Contains(player.Position, DefaultStationStayToleranceYalms);
                EvaluateRelaxationTriggers(
                    in res, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective, nowSec, selfInStationAnchor,
                    out var abandonedHard, out var abandonedStation, out var abandonedAttackRange,
                    out var abandonedCast, out var abandonedAnchor, out var tightDeadline);
                var needsRelax = res.Tier == SolveTier.Unavoidable
                    || abandonedHard || abandonedStation || abandonedAttackRange || abandonedCast || abandonedAnchor || tightDeadline;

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
                        workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, futureHazards,
                        in player, nowSec, in midCfg,
                        computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                        effectiveGoalDeadlineSec, in latencyBudget);
                    EvaluateRelaxationTriggers(
                        in midRes, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective, nowSec, selfInStationAnchor,
                        out var midAbandonedHard, out var midAbandonedStation, out var midAbandonedRange,
                        out var midAbandonedCast, out var midAbandonedAnchor, out var midTight);
                    if (midRes.Tier != SolveTier.Unavoidable
                        && !midAbandonedHard && !midAbandonedStation && !midAbandonedRange
                        && !midAbandonedCast && !midAbandonedAnchor && !midTight)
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
                        workspace, in domain, hazards, in goal, in hardConstraints, in combatValue, useLayeredObjective, futureHazards,
                        in player, nowSec, in hardCfg,
                        computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                        effectiveGoalDeadlineSec, in latencyBudget);
                    EvaluateRelaxationTriggers(
                        in hardRes, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective, nowSec, selfInStationAnchor,
                        out var hardAbandonedHard, out var hardAbandonedStation, out var hardAbandonedRange,
                        out var hardAbandonedCast, out var hardAbandonedAnchor, out _);
                    var hardRescuesDeadline = tightDeadline && hardRes.Tier != SolveTier.Unavoidable && !hardRes.MustInterruptCast && hardRes.SlackToDeadlineSec >= 0f;
                    var minStationRescueSlack = MathF.Min(0.25f, MathF.Max(0.15f, config.ArrivalDeadbandYalms * 0.75f));
                    var hardRescuesStationSafely = abandonedStation
                        && !hardAbandonedStation
                        && hardRes.TargetMinHazardSdf >= minStationRescueSlack;
                    var hardRescuesDps = (abandonedAttackRange && !hardAbandonedRange)
                        || (abandonedCast && !hardAbandonedCast)
                        || (abandonedAnchor && !hardAbandonedAnchor);

                    if (res.Tier == SolveTier.Unavoidable
                        || (hardRes.Tier != SolveTier.Unavoidable
                            && ((abandonedHard && !hardAbandonedHard)
                                || hardRescuesStationSafely
                                || hardRescuesDps
                                || hardRescuesDeadline)))
                    {
                        res = hardRes;
                    }
                    else
                    {
                        // 恢复先前更优档的工作区航点快照，避免冗余重求解（MECH-032）。
                        RestoreWorkspacePlanSnapshot(workspace);
                    }
                }

                finalResult = res;
            }
        }

        // 离散位移边规划（Evade-Edge / Re-engage-Edge / AnchorReturn）：空缓冲时零开销旁路。
        if (!mobilityOptions.IsEmpty)
        {
            var speed = player.MoveSpeedYalmsPerSec > 0.1f ? player.MoveSpeedYalmsPerSec : config.DefaultPlayerSpeedYalmsPerSec;
            var effectiveGcdSec = player.EffectiveGcdSec > 0.1f ? player.EffectiveGcdSec : 2.5f;
            var hardMobilityCfg = config with { ExtraSafetyClearanceYalms = 0f };
            var earliestThreatSec = finalResult.EarliestThreatSec;
            var stage0RefEndSec = float.IsFinite(earliestThreatSec)
                ? earliestThreatSec + 0.15f
                : nowSec + MathF.Min(config.L0MinDwellSec, 2.0f);
            var walkUnifiedCost = MultiWaveLookahead.EvaluateUnifiedCost(
                finalResult.TargetPoint,
                player.Position,
                finalResult.PlanNeedsMove ? finalResult.PathLengthYalms : 0f,
                finalResult.WaitDurationSec,
                finalResult.TargetMinHazardSdf,
                finalResult.Stage1CostToGoYalms,
                in goal,
                in hardConstraints,
                in combatValue,
                useLayeredObjective,
                in domain,
                in player,
                in hardMobilityCfg,
                nowSec,
                anyInStationAnchor: false,
                anyWithinSlidecast: false,
                singleStepCap: 0f,
                maxRatchetCap: float.PositiveInfinity,
                hysteresisBonus: 0f,
                out _);

            var isPlayerThreatenedAtHardMargin = IsPlayerThreatenedAtHardMargin(
                workspace,
                in domain,
                in goal,
                in hardConstraints,
                useLayeredObjective,
                in player,
                nowSec,
                in hardMobilityCfg);

            if (MobilityEdgePlanner.TryPlan(
                workspace,
                in domain,
                in player,
                in goal,
                in hardConstraints,
                in combatValue,
                useLayeredObjective,
                in mobilityOptions,
                in finalResult,
                walkUnifiedCost,
                earliestThreatSec,
                stage0RefEndSec,
                nowSec,
                speed,
                effectiveGcdSec,
                in hardMobilityCfg,
                isPlayerThreatenedAtHardMargin,
                out var plannedMob,
                out var mobMinSdf,
                out var mobCtg,
                out var mobCvCost,
                out var replacesCurrentMove))
            {
                if (replacesCurrentMove)
                {
                    var rescuedFromUnavoidable = finalResult.Tier == SolveTier.Unavoidable;
                    var distToLanding = Vector2.Distance(player.Position, plannedMob.LandingPosXZ);
                    var arrRel = MathF.Max(0.05f, distToLanding / MathF.Max(speed, 1f));
                    // 队友瞬移（TargetAlly Evade）与魔纹步回锚（AnchorReturn）在技能真正触发前绝不用远距目标点覆盖步行航点，
                    // 防止等待插技期间朝移动队友/远点直线跑偏或提前拉断已排队读条。
                    var preserveWalkFallback = plannedMob.EdgeKind == PlannedMobilityEdgeKind.AnchorReturn
                        || (plannedMob.EdgeKind == PlannedMobilityEdgeKind.Evade && plannedMob.TargetEntityId != 0UL);
                    var walkLineClear = !preserveWalkFallback && IsWalkLineClearForMobilityFallback(
                        workspace,
                        in domain,
                        player.Position,
                        plannedMob.LandingPosXZ,
                        nowSec,
                        nowSec + arrRel,
                        in hardMobilityCfg);

                    if (walkLineClear)
                    {
                        workspace.SetSingleWaypoint(plannedMob.LandingPosXZ, arrRel, arrRel, TrajectoryMoveMode.Run);
                        finalResult = finalResult with
                        {
                            Tier = rescuedFromUnavoidable ? SolveTier.L0Analytic : finalResult.Tier,
                            UrgencyTier = rescuedFromUnavoidable ? GuideUrgencyTier.Critical : finalResult.UrgencyTier,
                            PlanNeedsMove = true,
                            NeedsMove = true,
                            MovePermittedNow = true,
                            WantSprint = false,
                            TargetPoint = plannedMob.LandingPosXZ,
                            NextWaypoint = plannedMob.LandingPosXZ,
                            WaypointCount = 1,
                            TargetMinHazardSdf = mobMinSdf,
                            Stage1CostToGoYalms = mobCtg,
                            CombatValueCost = combatValue.IsActive ? mobCvCost : finalResult.CombatValueCost,
                            SatisfiedHardConstraintCount = useLayeredObjective
                                ? hardConstraints.CountSatisfiedAt(plannedMob.LandingPosXZ, player.HasActiveStationAnchor, nowSec)
                                : finalResult.SatisfiedHardConstraintCount,
                            PlannedMobility = plannedMob
                        };
                    }
                    else
                    {
                        // 瞬移（Blink）路径穿越致命危险，或队友/回锚位移待触发时，保留原安全步行/站桩回退结果，
                        // 绝不用远点覆盖 NextWaypoint，避免等待插技期间跑偏或拉断读条。
                        finalResult = finalResult with
                        {
                            Tier = rescuedFromUnavoidable ? SolveTier.L0Analytic : finalResult.Tier,
                            UrgencyTier = rescuedFromUnavoidable ? GuideUrgencyTier.Critical : finalResult.UrgencyTier,
                            WantSprint = false,
                            PlannedMobility = plannedMob
                        };
                    }
                }
                else
                {
                    finalResult = finalResult with { PlannedMobility = plannedMob };
                }
            }
        }

        if (updateHysteresis)
        {
            if (finalResult.Tier == SolveTier.Unavoidable && finalResult.PlanNeedsMove)
            {
                var targetChangedSignificantly = !_hasLastEmergencyTarget
                    || Vector2.Distance(_lastEmergencyTarget, finalResult.TargetPoint) > 1.0f;
                _hasLastEmergencyTarget = true;
                _lastEmergencyTarget = finalResult.TargetPoint;
                _lastEmergencySec = nowSec;
                if (targetChangedSignificantly)
                    _lastEmergencySwitchSec = nowSec;
            }
            else
            {
                _hasLastEmergencyTarget = false;
            }

            if (finalResult.PlanNeedsMove
                && finalResult.Tier is SolveTier.L0Analytic or SolveTier.L1CoarseSipp or SolveTier.L2AnalyticRefined
                && finalResult.TargetMinHazardSdf >= 0f)
            {
                var safeTargetChanged = !_hasLastSafeTarget
                    || Vector2.Distance(_lastSafeTarget, finalResult.TargetPoint) > SafeTargetSwitchResetRadiusYalms
                    || (_lastSafeTier != SolveTier.None && _lastSafeTier != finalResult.Tier);
                _hasLastSafeTarget = true;
                _lastSafeTarget = finalResult.TargetPoint;
                _lastSafeTargetSec = nowSec;
                _lastSafeTier = finalResult.Tier;
                if (safeTargetChanged)
                    _lastSafeSwitchSec = nowSec;
            }
            else if (!finalResult.PlanNeedsMove)
            {
                _hasLastSafeTarget = false;
                _lastSafeTier = SolveTier.None;
                _lastSafeSwitchSec = 0f;
            }
        }

        return finalResult;
    }

    private static void EvaluateRelaxationTriggers(
        in SolverResult res,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        bool selfInStationAnchor,
        out bool abandonedHard,
        out bool abandonedStationAnchor,
        out bool abandonedAttackRange,
        out bool abandonedCast,
        out bool abandonedAnchor,
        out bool tightDeadline)
    {
        abandonedHard = useLayeredObjective
            ? !hardConstraints.IsAllSatisfiedAt(res.TargetPoint, player.HasActiveStationAnchor, nowSec)
            : (legacyGoal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside && !legacyGoal.IsSatisfiedAt(res.TargetPoint, player.HasActiveStationAnchor));
        abandonedStationAnchor = selfInStationAnchor && !res.StayedInStationAnchor;
        abandonedAttackRange = combatValue.IsActive
            && combatValue.HasCombatTarget
            && !combatValue.IsWithinAttackRange(res.TargetPoint);
        abandonedAnchor = combatValue.DidLeavePrimarySelfAnchor(player.Position, res.TargetPoint, nowSec);
        abandonedCast = (player.IsCasting || (combatValue.IsActive && combatValue.IsCasting))
            && (res.MustInterruptCast
                || (combatValue.IsActive && combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f
                    && res.RequiredMoveDistanceYalms > combatValue.SlidecastReachYalms + 0.05f));
        tightDeadline = res.Tier != SolveTier.L0Stay && (res.MustInterruptCast || res.SlackToDeadlineSec < 0f);
    }

    private static bool IsContinuingSoakPullIn(
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        Vector2 selfPos,
        Vector2 lastSafeTarget,
        bool inActiveStationAnchor,
        float nowSec,
        float arrivalDeadbandYalms)
    {
        if (Vector2.Distance(selfPos, lastSafeTarget) <= arrivalDeadbandYalms)
            return false;

        if (useLayeredObjective)
        {
            if (!hardConstraints.IsAllSatisfiedAt(lastSafeTarget, inActiveStationAnchor, nowSec))
                return false;
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var g = hardConstraints[i].Goal;
                if (g.EntryRadiusYalms <= 0f)
                    continue;
                var selfPen = g.ComputeInnerPullPenalty(selfPos);
                if (selfPen > 0.05f && g.ComputeInnerPullPenalty(lastSafeTarget) < selfPen - 0.10f)
                    return true;
            }
            return false;
        }

        if (goal.EntryRadiusYalms <= 0f || !goal.IsSatisfiedAt(lastSafeTarget, inActiveStationAnchor))
            return false;
        var penSelf = goal.ComputeInnerPullPenalty(selfPos);
        return penSelf > 0.05f && goal.ComputeInnerPullPenalty(lastSafeTarget) < penSelf - 0.10f;
    }

    private static bool HasActiveInnerPullPenalty(
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        Vector2 pos)
    {
        if (useLayeredObjective)
        {
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var g = hardConstraints[i].Goal;
                if (g.EntryRadiusYalms > 0f && g.ComputeInnerPullPenalty(pos) > 0.05f)
                    return true;
            }
            return false;
        }

        return goal.EntryRadiusYalms > 0f && goal.ComputeInnerPullPenalty(pos) > 0.05f;
    }

    private static bool IsCombatValueSatisfiedAtSelf(
        in CombatValueField combatValue,
        Vector2 selfPos,
        bool includeSoftDrift = true)
    {
        if (!combatValue.IsActive)
            return true;
        if (combatValue.HasCombatTarget && !combatValue.IsWithinAttackRange(selfPos))
            return false;
        if (combatValue.HasDirectionalParry && combatValue.IsInsideDirectionalParry(selfPos))
            return false;
        var zonePenalty = includeSoftDrift
            ? combatValue.ValueZones.ComputeTotalLeavePenalty(selfPos, combatValue.TrueNorthAvailableWeight, 0f)
            : combatValue.ValueZones.ComputeAnchorPenalty(selfPos, 0f);
        if (zonePenalty > 0.01f)
            return false;
        if (combatValue.ComputeEffectivePositionalWeight() > 0.5f && !combatValue.IsWithinPositionalSector(selfPos))
            return false;
        if (combatValue.ComputeEffectiveSecondaryPositionalWeight() > 0.5f && !combatValue.IsWithinSecondaryPositionalSector(selfPos))
            return false;
        return true;
    }

    private static bool IsPlayerThreatenedAtHardMargin(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        bool useLayeredObjective,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig hardCfg)
    {
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(player.Position))
            return true;

        if (useLayeredObjective)
        {
            for (var i = 0; i < hardConstraints.Count; i++)
            {
                var entry = hardConstraints[i];
                if (entry.Priority < HardConstraintPriority.High)
                    continue;
                if (entry.Goal.Kind != GoalKind.None && !entry.Goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor))
                    return true;
            }
        }
        else if (goal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside
            && !goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor))
        {
            return true;
        }

        // 独立复查硬安全裕度：不修改 workspace 已有航点与活跃威胁状态。
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, hardCfg.L0HorizonSafeSec, in hardCfg, out _);
        return float.IsNaN(stayMinSdf) || stayMinSdf < 0f;
    }

    private static bool CanStayAtHardMargin(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        ReadOnlySpan<HazardPrimitive> hazards,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in SolverPlayerState player,
        float nowSec,
        in SolverConfig hardCfg)
    {
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(player.Position))
            return false;
        var hardOk = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(player.Position, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor);
        if (!hardOk || !IsCombatValueSatisfiedAtSelf(in combatValue, player.Position, includeSoftDrift: false))
            return false;

        workspace.BeginFrame();
        var traversalState = player.TraversalState;
        LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, hardCfg.L0HorizonSafeSec, in hardCfg, out _);
        return stayMinSdf >= 0f;
    }

    /// <summary>
    /// 安全优先的跨层（L0↔L2）与大跳（如月环近/远对侧）目标保持门控：
    /// 仅当上一帧已承诺目标仍完全安全、可达、满足硬约束与截止死线、且未损失攻击距离/核心锚点时，
    /// 才在最小承诺窗与切换阈值内抑制同等安全目标间的高频来回翻转（零堆分配）。
    /// </summary>
    private bool TryHoldPreviousSafeTarget(
        SolverWorkspace workspace,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        in SolverConfig config,
        in LatencyBudgetModel latencyBudget,
        float nowSec,
        float speed,
        float earliestThreatSec,
        float stage0RefEndSec,
        bool enforceJointHorizon,
        bool anyInStationAnchor,
        bool anyWithinSlidecast,
        float singleStepCap,
        float maxRatchetCap,
        Vector2 candTarget,
        SolveTier candTier,
        float candCost,
        bool candHasWait,
        out Vector2 heldPt,
        out float heldDist,
        out float heldSdf,
        out float heldCtg,
        out float heldCvCost)
    {
        heldPt = candTarget;
        heldDist = 0f;
        heldSdf = float.NegativeInfinity;
        heldCtg = 0f;
        heldCvCost = 0f;

        if (!_hasLastSafeTarget || candHasWait)
            return false;

        var jumpDist = Vector2.Distance(candTarget, _lastSafeTarget);
        var isCrossTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
            && candTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
            && _lastSafeTier != candTier;
        var isLargeJump = jumpDist > SafeTargetLargeJumpDistanceYalms;

        // 仅在跨层切换或大跳时介入；同层小幅收敛（<= 1.0y 或 <= 3.5y）保持自由平滑。
        if (!isLargeJump && (!isCrossTier || jumpDist <= SafeTargetSwitchResetRadiusYalms))
            return false;

        var prevClamped = domain.ClampWalkable(_lastSafeTarget, nowSec);
        if (!domain.ContainsWalkable(prevClamped, nowSec))
            return false;

        heldDist = Vector2.Distance(player.Position, prevClamped);
        if (heldDist <= MathF.Max(UnsafeMoveThresholdYalms, config.ArrivalDeadbandYalms))
            return false;

        var arrivePrevSec = nowSec + (heldDist / speed);
        var staySafetyFloorSec = enforceJointHorizon
            ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arrivePrevSec)
            : config.L0MinDwellSec;
        var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arrivePrevSec
            ? MathF.Max(staySafetyFloorSec, (earliestThreatSec - arrivePrevSec) + 0.1f)
            : staySafetyFloorSec;

        heldSdf = EvaluateHorizonMinSdf(workspace, prevClamped, arrivePrevSec, evalHorizon, config, out _);
        if (float.IsNaN(heldSdf) || heldSdf < 0f)
            return false;

        var prevHardOk = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(prevClamped, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(prevClamped, player.HasActiveStationAnchor);
        if (!prevHardOk)
            return false;

        if (!AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, prevClamped, nowSec, arrivePrevSec, config, allowDelayedSnapshotEscape: true))
            return false;

        // 截止死线安全检查：若旧目标已来不及跑达而新候选来得及，立即零延迟切换。
        var budgetSec = MathF.Max(config.SnapshotCushionSec, latencyBudget.ComputeExitMarginSec(willStopAtGoal: true));
        var prevTravelSec = MathF.Max(0f, heldDist - config.ArrivalDeadbandYalms) / speed;
        var prevSlack = float.IsFinite(earliestThreatSec)
            ? earliestThreatSec - nowSec - prevTravelSec - budgetSec
            : float.PositiveInfinity;
        if (prevSlack < 0f)
            return false;

        // 绝不因稳定门控阻断对攻击距离或主锚点（如黑魔纹）的恢复。
        if (combatValue.IsActive)
        {
            if (combatValue.HasCombatTarget
                && !combatValue.IsWithinAttackRange(prevClamped)
                && combatValue.IsWithinAttackRange(candTarget))
            {
                return false;
            }
            if (combatValue.DidLeavePrimarySelfAnchor(player.Position, prevClamped, nowSec)
                && !combatValue.DidLeavePrimarySelfAnchor(player.Position, candTarget, nowSec))
            {
                return false;
            }
        }

        heldCtg = workspace.ActiveFutureHazardCount > 0
            ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, prevClamped, arrivePrevSec, stage0RefEndSec, in combatValue, in config)
            : 0f;
        var prevHystBonus = ComputeSafeTargetHysteresisBonus(prevClamped, player.Position, _lastSafeTarget, useSafeHysteresis: true);
        var prevCost = MultiWaveLookahead.EvaluateUnifiedCost(
            prevClamped, player.Position, heldDist, waitDurationSec: 0f, heldSdf, heldCtg,
            in goal, in hardConstraints, in combatValue, useLayeredObjective,
            in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
            hysteresisBonus: prevHystBonus, out heldCvCost);

        var inMinCommitWindow = (nowSec - _lastSafeSwitchSec) >= 0f
            && (nowSec - _lastSafeSwitchSec) < SafeTargetMinCommitSec;
        var requiredMargin = inMinCommitWindow
            ? SafeTargetCommitOverrideCostYalms
            : MathF.Max(
                isLargeJump ? SafeTargetLargeJumpMarginYalms : 0f,
                isCrossTier ? SafeTargetCrossTierMarginYalms : 0f);

        if (candCost < prevCost - requiredMargin)
            return false;

        heldPt = prevClamped;
        return true;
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
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        ReadOnlySpan<HazardPrimitive> futureHazards,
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
        in LatencyBudgetModel latencyBudget,
        bool allowWave0Relaxation = true)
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
        var goalSatisfiedAtSelf = useLayeredObjective
            ? hardConstraints.IsAllSatisfiedAt(player.Position, player.HasActiveStationAnchor, nowSec)
            : goal.IsSatisfiedAt(player.Position, player.HasActiveStationAnchor);
        // 活跃威胁存在时软漂移区仅用于寻路代价打分，不破坏已安全站位的 L0Stay 判定。
        var combatValueSatisfiedAtSelf = IsCombatValueSatisfiedAtSelf(in combatValue, player.Position, includeSoftDrift: activeCount == 0);

        // L0 Stay：原地通过 Horizon-Safe 闸门且同时满足所有硬约束与输出价值要求。
        // 走廊（无界场地）下不以 1.5y 粗格中心的 CorridorPatch 探针否定玩家当前物理站位，避免贴墙/拐角时误触发避险抢占。
        var stayMinSdf = EvaluateHorizonMinSdf(workspace, player.Position, nowSec, config.L0HorizonSafeSec, config, out var earliestThreatSec);
        var stage0RefEndSec = float.IsFinite(earliestThreatSec)
            ? earliestThreatSec + 0.15f
            : nowSec + MathF.Min(config.L0MinDwellSec, 2.0f);
        MultiWaveLookahead.LoadFutureHazards(workspace, futureHazards, nowSec, stage0RefEndSec + 0.25f, in traversalState);
        var stayWithinArena = domain.Arena.IsUnbounded || domain.Arena.ContainsPlayer(player.Position);
        var continuingSoakPullIn = stayMinSdf >= 0f
            && stayWithinArena
            && goalSatisfiedAtSelf
            && useSafeHysteresis
            && (!player.IsCasting || player.SlidecastWindowActive)
            && IsContinuingSoakPullIn(
                in goal, in hardConstraints, useLayeredObjective,
                player.Position, _lastSafeTarget, player.HasActiveStationAnchor, nowSec, config.ArrivalDeadbandYalms);

        if (stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf && combatValueSatisfiedAtSelf && !continuingSoakPullIn)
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
                            expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch,
                            in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                    }

                    return BuildResult(
                        workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                        planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                        hasWait: false, waitPt: player.Position, waitDur: 0f,
                        deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                        goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                        expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in preStoch,
                        in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                }
            }

            var stayCtg = workspace.ActiveFutureHazardCount > 0
                ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, player.Position, nowSec, stage0RefEndSec, in combatValue, in config)
                : 0f;
            var stayCvCost = combatValue.IsActive
                ? combatValue.EvaluateCost(player.Position, player.Position, stayMinSdf, stayCtg)
                : 0f;
            var stayStoch = ComputeStochasticSummary(player.Position, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: false, target: player.Position, nextWp: player.Position, wpCount: 0,
                hasWait: false, waitPt: player.Position, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: float.PositiveInfinity,
                goalSatisfiedAtSelf: true, tier: SolveTier.L0Stay, minSdf: stayMinSdf, evaluated: evaluated,
                expanded: 0, retries: 0, startUs: startUs, clock: computeClock, in stayStoch,
                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: stayCtg, combatValueCost: stayCvCost);
        }

        // L0 Analytic：收集硬约束交集点、战斗价值环交点、魔纹边界交点、Stage 0 ∩ Stage +1 联合交集与解析逃生投影点。
        // 仅当原地已满足全部硬约束且仅因软输出价值（如近战身位/真北权衡）进入 L0 时才注入原地驻留候选，
        // 防止硬目标被毒池隔开时 L0 误把未满足目标的原地当成“可行直解”截断 L1 SIPP 绕障！
        Span<Vector2> candidates = stackalloc Vector2[MaxL0Candidates];
        var candCount = CollectL0Candidates(
            workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
            nowSec, config, candidates,
            includeSelfStayCandidate: stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf && (combatValue.IsActive || continuingSoakPullIn),
            useSafeHysteresis, _lastSafeTarget);
        Span<Vector2> feasiblePts = stackalloc Vector2[MaxL0Candidates];
        Span<float> feasibleSdfs = stackalloc float[MaxL0Candidates];
        Span<float> feasibleDists = stackalloc float[MaxL0Candidates];
        Span<float> feasibleBaseCosts = stackalloc float[MaxL0Candidates];
        var feasibleCount = 0;
        var hasPrimaryAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor);
        var anyInStationAnchor = false;
        var anyWithinSlidecast = false;
        var slideWin = ResolveSlideWindow(in config);
        ComputeRatchetStepCaps(in player, in config, speed, slideWin, effectiveGcdSec, out var singleStepCap, out var subsequentStepCap);
        var maxRatchetSteps = Math.Max(1, (int)config.MaxRatchetSteps);
        var maxRatchetCap = singleStepCap + ((maxRatchetSteps - 1) * subsequentStepCap);

        var hasUrgentUnsatisfiedHardGoal = !goalSatisfiedAtSelf
            && (useLayeredObjective
                ? float.IsFinite(hardConstraints.EarliestDeadlineSec) && hardConstraints.EarliestDeadlineSec < nowSec + config.L0HorizonSafeSec
                : goal.Kind is GoalKind.SoakDisk or GoalKind.SoakCorridor or GoalKind.StayOutside && float.IsFinite(goalDeadlineSec) && goalDeadlineSec < nowSec + config.L0HorizonSafeSec);
        // 首轮（allowWave0Relaxation=true）在无紧迫未满足硬目标时始终强制联合视界（nowSec + L0HorizonSafeSec），
        // 防止身处短读条 Wave 0 时遮蔽重叠的长读条 Wave 1 致死 AoE（如 15814+15822、15819+15815）；
        // 若确实无联合安全区，则自然跌落 TryBuildWave0RelaxedPass（allowWave0Relaxation=false）并借 FutureHazards Cost-to-Go 脱困。
        var enforceJointHorizon = (stayMinSdf >= 0f || allowWave0Relaxation) && !hasUrgentUnsatisfiedHardGoal;

        for (var i = 0; i < candCount; i++)
        {
            evaluated++;
            var c = domain.ClampWalkable(candidates[i], nowSec);
            var dist = Vector2.Distance(player.Position, c);
            var arriveSec = nowSec + (dist / speed);
            // L0 候选至少须跨过迫使离场的 earliestThreatSec，且首轮/原地已安全时不得迁入 L0HorizonSafeSec 内会变危险的位置。
            var staySafetyFloorSec = enforceJointHorizon
                ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arriveSec)
                : config.L0MinDwellSec;
            var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                ? MathF.Max(staySafetyFloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                : staySafetyFloorSec;
            var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, evalHorizon, config, out _);
            if (float.IsNaN(minSdf) || minSdf < 0f) continue;

            // 无论是否存在动态旋转/移动危险，始终执行线段清障校验，防止 L0 直线穿过毒池或场地空洞。
            if (!AnalyticRefiner.IsSegmentClear(workspace, in domain, player.Position, c, nowSec, arriveSec, config, allowDelayedSnapshotEscape: true))
                continue;

            feasiblePts[feasibleCount] = c;
            feasibleSdfs[feasibleCount] = minSdf;
            feasibleDists[feasibleCount] = dist;
            feasibleCount++;

            if (hasPrimaryAnchor && primaryAnchor.Contains(c, DefaultStationStayToleranceYalms))
                anyInStationAnchor = true;
            if (dist <= singleStepCap
                && !(continuingSoakPullIn && HasActiveInnerPullPenalty(in goal, in hardConstraints, useLayeredObjective, c)))
                anyWithinSlidecast = true;
        }

        // 第一轮：计算所有 L0 可行点的 Stage 0 基础代价。
        for (var i = 0; i < feasibleCount; i++)
        {
            var hystBonus = ComputeSafeTargetHysteresisBonus(feasiblePts[i], player.Position, _lastSafeTarget, useSafeHysteresis);
            feasibleBaseCosts[i] = MultiWaveLookahead.EvaluateUnifiedCost(
                feasiblePts[i], player.Position, feasibleDists[i], waitDurationSec: 0f,
                feasibleSdfs[i], stage1CostToGo: 0f, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                hysteresisBonus: hystBonus, out _);
        }

        var bestValid = false;
        var bestPt = player.Position;
        var bestCost = float.PositiveInfinity;
        var bestSdf = float.NegativeInfinity;
        var bestPathLen = 0f;
        var bestCtg = 0f;
        var bestCombatCost = 0f;
        var bestFromAftermath = false;
        var bestWaitPt = player.Position;
        var bestWaitDur = 0f;

        if (workspace.ActiveFutureHazardCount > 0 && feasibleCount > 0)
        {
            // 对 Stage 0 Top-K 安全候选点做 2-step Cost-to-Go 前瞻评分（同时保留直接落入下一波安全区的候选以防被裁剪）。
            Span<int> topIndices = stackalloc int[TopKLookaheadBudget];
            var topCount = SelectTopKForLookahead(workspace, feasiblePts, feasibleBaseCosts, feasibleCount, stage0RefEndSec, in config, topIndices);
            for (var ti = 0; ti < topCount; ti++)
            {
                var idx = topIndices[ti];
                var c = feasiblePts[idx];
                var minSdf = feasibleSdfs[idx];
                var dist = feasibleDists[idx];
                var arriveSec = nowSec + (dist / speed);
                var ctg = MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, c, arriveSec, stage0RefEndSec, in combatValue, in config);
                var hystBonus = ComputeSafeTargetHysteresisBonus(c, player.Position, _lastSafeTarget, useSafeHysteresis);
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    c, player.Position, dist, waitDurationSec: 0f, minSdf, ctg,
                    in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);
                if (cost < bestCost)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = c;
                    bestSdf = minSdf;
                    bestPathLen = dist;
                    bestCtg = ctg;
                    bestCombatCost = cvCost;
                }
            }
        }
        else
        {
            for (var i = 0; i < feasibleCount; i++)
            {
                var hystBonus = ComputeSafeTargetHysteresisBonus(feasiblePts[i], player.Position, _lastSafeTarget, useSafeHysteresis);
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    feasiblePts[i], player.Position, feasibleDists[i], waitDurationSec: 0f, feasibleSdfs[i], stage1CostToGo: 0f,
                    in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);
                if (cost < bestCost)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = feasiblePts[i];
                    bestSdf = feasibleSdfs[i];
                    bestPathLen = feasibleDists[i];
                    bestCtg = 0f;
                    bestCombatCost = cvCost;
                }
            }
        }

        // 火中取栗（Aftermath）时空候选：对短时间内结算（<= 2.2s）且腾出高价值近战/极短移动区域的威胁，生成“等待至结算后立刻跨入”候选同口径竞价。
        var isStaggeredOrMultiWave = MultiWaveLookahead.AnalyzeStaggeredWaves(workspace, nowSec, out var hasExpiringAftermath);
        if (hasExpiringAftermath && stayWithinArena)
        {
            EvaluateAftermathCandidates(
                workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                nowSec, speed, earliestThreatSec, stage0RefEndSec, in config,
                anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap, useSafeHysteresis, _lastSafeTarget,
                enforceJointHorizon,
                ref evaluated, ref bestValid, ref bestCost, ref bestPt, ref bestSdf, ref bestPathLen,
                ref bestCtg, ref bestCombatCost, ref bestFromAftermath, ref bestWaitPt, ref bestWaitDur);
        }

        // 取消 L0 找到任意解即盲目短路：存在多波/错峰威胁、硬约束未满或战斗输出价值明显受损时，放行 L1 SIPP 与 L0/Aftermath 同口径竞价。
        var bestViolatesHard = bestValid
            && (useLayeredObjective
                ? !hardConstraints.IsAllSatisfiedAt(bestPt, player.HasActiveStationAnchor, nowSec)
                : (goal.Kind != GoalKind.None && !goal.IsSatisfiedAt(bestPt, player.HasActiveStationAnchor)));
        var bestDamagesCombatValue = bestValid && combatValue.IsActive
            && (!combatValue.IsWithinAttackRange(bestPt)
                || combatValue.IsInsideDirectionalParry(bestPt)
                || combatValue.DidLeavePrimarySelfAnchor(player.Position, bestPt, nowSec)
                || (combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f && bestPathLen > combatValue.SlidecastReachYalms + 0.05f)
                || (combatValue.ComputeEffectivePositionalWeight() > (activeCount > 0 ? 2.8f : 0.5f)
                    && !(activeCount > 0 ? combatValue.IsWithinLegalPositionalSector(bestPt) : combatValue.IsWithinPositionalSector(bestPt)))
                || bestPathLen > 4.5f);
        var bestHasHighFutureCost = bestValid && workspace.ActiveFutureHazardCount > 0 && bestCtg > 1.5f;
        var shouldRunSipp = !bestValid
            || bestViolatesHard
            || bestDamagesCombatValue
            || bestHasHighFutureCost
            || (isStaggeredOrMultiWave && bestPathLen > 2.5f);

        var retries = 0;
        var expandedTotal = 0;

        if (shouldRunSipp)
        {
            // L1 Coarse SIPP + L2 Analytic Refine（最多 MaxNarrowGapRetries 次窄缝封边重搜），以同口径统一代价与 L0/Aftermath 竞价。
            CoarseSippPlanner.BuildGrid(workspace, in domain, player.Position, nowSec, config);
            var maxRetries = Math.Clamp(config.MaxNarrowGapRetries, 0, 4);

            for (var attempt = 0; attempt <= maxRetries; attempt++)
            {
                if (!CoarseSippPlanner.Search(
                    workspace, in domain, player.Position, in goal, in hardConstraints, in combatValue,
                    useLayeredObjective, player.HasActiveStationAnchor, speed, nowSec, config,
                    out var goalNode, out var expanded, earliestThreatSec,
                    hasPrevTarget: useSafeHysteresis, prevTarget: _lastSafeTarget,
                    enforceJointHorizon: enforceJointHorizon))
                {
                    expandedTotal += expanded;
                    break;
                }
                expandedTotal += expanded;
                CoarseSippPlanner.ExtractCorridor(workspace, goalNode);

                var wpCount = AnalyticRefiner.RefineCorridor(
                    workspace, in domain, player.Position, in goal, in hardConstraints, in combatValue,
                    useLayeredObjective, player.HasActiveStationAnchor, speed, nowSec, config,
                    out var failedNarrow, out var failFrom, out var failTo, earliestThreatSec,
                    minHorizonEndSec: enforceJointHorizon ? nowSec + config.L0HorizonSafeSec : float.NegativeInfinity);

                if (!failedNarrow && wpCount > 0)
                {
                    var nextWp = workspace.Waypoints[0];
                    var finalPt = workspace.Waypoints[wpCount - 1];
                    var pathLen = 0f;
                    var totalWaitRel = 0f;
                    var prevWp = player.Position;
                    for (var wi = 0; wi < wpCount; wi++)
                    {
                        pathLen += Vector2.Distance(prevWp, workspace.Waypoints[wi]);
                        totalWaitRel += MathF.Max(0f, workspace.WaypointDepartTimes[wi] - workspace.WaypointArriveTimes[wi]);
                        prevWp = workspace.Waypoints[wi];
                    }
                    var lastWpArriveRel = workspace.WaypointArriveTimes[wpCount - 1];
                    var arriveSec = nowSec + MathF.Max(
                        MathF.Max(workspace.CorridorArrivalTimes[workspace.CorridorLength - 1], lastWpArriveRel),
                        totalWaitRel + (pathLen / speed));
                    var l2FloorSec = enforceJointHorizon
                        ? MathF.Max(MathF.Max(0.1f, config.TerminalDwellSec), (nowSec + config.L0HorizonSafeSec) - arriveSec)
                        : MathF.Max(0.1f, config.TerminalDwellSec);
                    var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                        ? MathF.Max(l2FloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                        : l2FloorSec;
                    var finalSdf = EvaluateHorizonMinSdf(workspace, finalPt, arriveSec, evalHorizon, config, out _);
                    var l2ArrivedAfterEarliestThreat = float.IsFinite(earliestThreatSec)
                        && earliestThreatSec > nowSec + 0.05f
                        && arriveSec > earliestThreatSec + 0.05f;
                    if (finalSdf >= 0f && !l2ArrivedAfterEarliestThreat)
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

                        var alreadyMissedSnapshot = stayMinSdf < 0f
                            && float.IsFinite(earliestThreatSec)
                            && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
                        // 已错失快照窗口且计划要求原地等待时，拒绝该原地罚站计划，交由 ComputeEmergencyEscapePoint 立即向外逃生。
                        if (alreadyMissedSnapshot && hasWait && Vector2.Distance(player.Position, waitPt) <= UnsafeMoveThresholdYalms)
                            break;

                        var l2Ctg = workspace.ActiveFutureHazardCount > 0
                            ? MultiWaveLookahead.ComputeTwoStepCostToGo(workspace, in domain, finalPt, arriveSec, stage0RefEndSec, in combatValue, in config)
                            : 0f;
                        var l2HystBonus = ComputeSafeTargetHysteresisBonus(finalPt, player.Position, _lastSafeTarget, useSafeHysteresis);
                        var l2Cost = MultiWaveLookahead.EvaluateUnifiedCost(
                            finalPt, player.Position, pathLen, waitDur, finalSdf, l2Ctg,
                            in goal, in hardConstraints, in combatValue, useLayeredObjective,
                            in domain, in player, in config, nowSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                            hysteresisBonus: l2HystBonus, out var l2CombatCost);

                        // 跨层迟滞防抖：抑制 L0Analytic 与 L2AnalyticRefined 在代价接近的边界帧间高频来回切换。
                        var l2SwitchMargin = 0.05f;
                        if (bestValid && useSafeHysteresis)
                        {
                            if (_lastSafeTier == SolveTier.L0Analytic)
                            {
                                var jumpDist = Vector2.Distance(finalPt, bestPt);
                                l2SwitchMargin = jumpDist > SafeTargetLargeJumpDistanceYalms
                                    ? SafeTargetLargeJumpMarginYalms
                                    : (jumpDist > 0.50f ? SafeTargetCrossTierMarginYalms : 0.25f);
                            }
                            else if (_lastSafeTier == SolveTier.L2AnalyticRefined
                                && Vector2.Distance(finalPt, _lastSafeTarget) <= SafeTargetSwitchResetRadiusYalms
                                && Vector2.Distance(bestPt, _lastSafeTarget) > SafeTargetSwitchResetRadiusYalms)
                            {
                                l2SwitchMargin = -SafeTargetCrossTierMarginYalms;
                            }
                        }

                        if (!bestValid || l2Cost < bestCost - l2SwitchMargin)
                        {
                            var outOfAttackRange = combatValue.IsActive
                                && combatValue.HasCombatTarget
                                && !combatValue.IsWithinAttackRange(player.Position);
                            var needPositionalMicroStep = combatValue.ComputeEffectivePositionalWeight() > 0.5f
                                && !combatValue.IsWithinLegalPositionalSector(player.Position);
                            var moveThreshold = stayMinSdf < 0f
                                ? UnsafeMoveThresholdYalms
                                : ((outOfAttackRange || needPositionalMicroStep) ? 0.08f : config.ArrivalDeadbandYalms);
                            var planNeedsMove = pathLen > moveThreshold || Vector2.Distance(player.Position, finalPt) > moveThreshold;
                            var l2Tier = alreadyMissedSnapshot && planNeedsMove
                                ? SolveTier.Unavoidable
                                : (!planNeedsMove && stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf ? SolveTier.L0Stay : SolveTier.L2AnalyticRefined);
                            if (alreadyMissedSnapshot
                                && planNeedsMove
                                && l2Tier == SolveTier.Unavoidable
                                && TryHoldPreviousEmergencyTarget(
                                    workspace, in domain, player.Position, finalPt, nowSec, earliestThreatSec, in config,
                                    out var heldEmergPt, out var heldEmergDist, out var heldEmergSdf))
                            {
                                var heldArrRel = heldEmergDist / speed;
                                workspace.SetSingleWaypoint(heldEmergPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                                var heldStoch = ComputeStochasticSummary(heldEmergPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                                return BuildResult(
                                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                    planNeedsMove: true, target: heldEmergPt, nextWp: heldEmergPt, wpCount: 1,
                                    hasWait: false, waitPt: heldEmergPt, waitDur: 0f,
                                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: heldEmergSdf, evaluated: evaluated,
                                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
                            }
                            if (useSafeHysteresis
                                && !alreadyMissedSnapshot
                                && planNeedsMove
                                && l2Tier == SolveTier.L2AnalyticRefined
                                && TryHoldPreviousSafeTarget(
                                    workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                                    in config, in latencyBudget, nowSec, speed, earliestThreatSec, stage0RefEndSec,
                                    enforceJointHorizon, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                                    candTarget: finalPt, candTier: l2Tier, candCost: l2Cost, candHasWait: hasWait,
                                    out var heldPt, out var heldDist, out var heldSdf, out var heldCtg, out var heldCvCost))
                            {
                                var heldArrRel = heldDist / speed;
                                workspace.SetSingleWaypoint(heldPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                                var heldStoch = ComputeStochasticSummary(heldPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                                var heldTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined ? _lastSafeTier : SolveTier.L0Analytic;
                                return BuildResult(
                                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                    planNeedsMove: true, target: heldPt, nextWp: heldPt, wpCount: 1,
                                    hasWait: false, waitPt: heldPt, waitDur: 0f,
                                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: heldTier, minSdf: heldSdf, evaluated: evaluated,
                                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: heldCtg, combatValueCost: heldCvCost);
                            }
                            var l2Stoch = ComputeStochasticSummary(finalPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                            return BuildResult(
                                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                                planNeedsMove: planNeedsMove, target: finalPt, nextWp: planNeedsMove ? nextWp : player.Position, wpCount: wpCount,
                                hasWait: hasWait, waitPt: waitPt, waitDur: waitDur,
                                deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                                goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l2Tier, minSdf: finalSdf, evaluated: evaluated,
                                expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in l2Stoch,
                                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: hasWait && bestFromAftermath, stage1CostToGo: l2Ctg, combatValueCost: l2CombatCost);
                        }
                    }

                    break;
                }

                if (failedNarrow && attempt < maxRetries)
                {
                    workspace.AddBlockedEdge(failFrom, failTo);
                    retries++;
                }
            }
        }

        if (bestValid)
        {
            var dist = Vector2.Distance(player.Position, bestPt);
            var outOfAttackRange = combatValue.IsActive
                && combatValue.HasCombatTarget
                && !combatValue.IsWithinAttackRange(player.Position);
            var needPositionalMicroStep = combatValue.ComputeEffectivePositionalWeight() > 0.5f
                && !combatValue.IsWithinLegalPositionalSector(player.Position);
            var moveThreshold = stayMinSdf < 0f
                ? UnsafeMoveThresholdYalms
                : ((outOfAttackRange || needPositionalMicroStep) ? 0.08f : config.ArrivalDeadbandYalms);
            var planNeedsMove = dist > moveThreshold;
            var alreadyMissedSnapshot = stayMinSdf < 0f
                && float.IsFinite(earliestThreatSec)
                && earliestThreatSec <= nowSec + config.SnapshotCushionSec + 1e-4f;
            var stoch = ComputeStochasticSummary(bestPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);

            if (bestFromAftermath && planNeedsMove)
            {
                var moveSec = dist / speed;
                workspace.Waypoints[0] = bestWaitPt;
                workspace.WaypointArriveTimes[0] = 0f;
                workspace.WaypointDepartTimes[0] = bestWaitDur;
                workspace.WaypointModes[0] = TrajectoryMoveMode.Wait;
                workspace.Waypoints[1] = bestPt;
                workspace.WaypointArriveTimes[1] = bestWaitDur + moveSec;
                workspace.WaypointDepartTimes[1] = bestWaitDur + moveSec;
                workspace.WaypointModes[1] = TrajectoryMoveMode.Run;
                workspace.WaypointCount = 2;

                var afterTier = alreadyMissedSnapshot ? SolveTier.Unavoidable : SolveTier.L2AnalyticRefined;
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: bestPt, nextWp: bestWaitPt, wpCount: 2,
                    hasWait: true, waitPt: bestWaitPt, waitDur: bestWaitDur,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: afterTier, minSdf: bestSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in stoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: true, stage1CostToGo: bestCtg, combatValueCost: bestCombatCost);
            }

            var l0Tier = alreadyMissedSnapshot && planNeedsMove
                ? SolveTier.Unavoidable
                : (!planNeedsMove && stayMinSdf >= 0f && stayWithinArena && goalSatisfiedAtSelf ? SolveTier.L0Stay : SolveTier.L0Analytic);
            if (alreadyMissedSnapshot
                && planNeedsMove
                && l0Tier == SolveTier.Unavoidable
                && TryHoldPreviousEmergencyTarget(
                    workspace, in domain, player.Position, bestPt, nowSec, earliestThreatSec, in config,
                    out var heldEmergPt, out var heldEmergDist, out var heldEmergSdf))
            {
                var heldArrRel = heldEmergDist / speed;
                workspace.SetSingleWaypoint(heldEmergPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                var heldStoch = ComputeStochasticSummary(heldEmergPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: heldEmergPt, nextWp: heldEmergPt, wpCount: 1,
                    hasWait: false, waitPt: heldEmergPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: SolveTier.Unavoidable, minSdf: heldEmergSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
            }
            if (useSafeHysteresis
                && !alreadyMissedSnapshot
                && planNeedsMove
                && l0Tier == SolveTier.L0Analytic
                && TryHoldPreviousSafeTarget(
                    workspace, in domain, in player, in goal, in hardConstraints, in combatValue, useLayeredObjective,
                    in config, in latencyBudget, nowSec, speed, earliestThreatSec, stage0RefEndSec,
                    enforceJointHorizon, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    candTarget: bestPt, candTier: l0Tier, candCost: bestCost, candHasWait: false,
                    out var heldPt, out var heldDist, out var heldSdf, out var heldCtg, out var heldCvCost))
            {
                var heldArrRel = heldDist / speed;
                workspace.SetSingleWaypoint(heldPt, heldArrRel, heldArrRel, TrajectoryMoveMode.Run);
                var heldStoch = ComputeStochasticSummary(heldPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                var heldTier = _lastSafeTier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined ? _lastSafeTier : SolveTier.L0Analytic;
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: heldPt, nextWp: heldPt, wpCount: 1,
                    hasWait: false, waitPt: heldPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: heldTier, minSdf: heldSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in heldStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: heldCtg, combatValueCost: heldCvCost);
            }
            if (planNeedsMove)
            {
                var arrRel = dist / speed;
                workspace.SetSingleWaypoint(bestPt, arrRel, arrRel, TrajectoryMoveMode.Run);
            }
            else
            {
                workspace.WaypointCount = 0;
            }
            return BuildResult(
                workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                planNeedsMove: planNeedsMove, target: bestPt, nextWp: planNeedsMove ? bestPt : player.Position, wpCount: planNeedsMove ? 1 : 0,
                hasWait: false, waitPt: bestPt, waitDur: 0f,
                deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                goalSatisfiedAtSelf: goalSatisfiedAtSelf, tier: l0Tier, minSdf: bestSdf, evaluated: evaluated,
                expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in stoch,
                in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: bestCtg, combatValueCost: bestCombatCost);
        }

        // 多波阶段降级（Wave 0 优先求生）：当 Wave 0 与后续 Wave +1 联合视界无同时安全解时，
        // 将晚于 Wave 0 截止窗的远期威胁降级为 FutureHazards 做 Cost-to-Go 偏置，优先求解 Wave 0 安全落点，
        // 避免因 T+6s 的半场/月环而放弃 T+0.7s 的分散/点名求生并跌落盲目 Unavoidable。
        if (allowWave0Relaxation && activeCount > 1 && TryBuildWave0RelaxedPass(
            workspace, hazards, futureHazards, nowSec, earliestThreatSec,
            out var wave0Count, out var wave0FutureCount, out var wave0CutoffSec))
        {
            var wave0Cfg = config with
            {
                L0HorizonSafeSec = MathF.Max(0.5f, wave0CutoffSec - nowSec),
                L0MinDwellSec = MathF.Min(config.L0MinDwellSec, 0.5f),
                TerminalDwellSec = MathF.Min(config.TerminalDwellSec, 0.5f),
                ExtraSafetyClearanceYalms = 0f
            };
            var wave0Res = SolveWithEffectiveConfig(
                workspace, in domain, _wave0Hazards.AsSpan(0, wave0Count),
                in goal, in hardConstraints, in combatValue, useLayeredObjective,
                _wave0FutureHazards.AsSpan(0, wave0FutureCount),
                in player, nowSec, in wave0Cfg,
                computeClock, startUs, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch,
                goalDeadlineSec, in latencyBudget, allowWave0Relaxation: false);
            if (wave0Res.Tier != SolveTier.Unavoidable || wave0Res.TargetMinHazardSdf >= 0f)
                return wave0Res;

            // Wave 0 降级仍无安全解：恢复原活跃威胁供应急逃生点计算使用。
            workspace.BeginFrame();
            LoadActiveHazards(workspace, hazards, nowSec, in traversalState);
        }

        // 兜底非单调有限读条脱困：仅当常规单调 L0/L1/L2 与 Wave 0 降级均无可行解，
        // 且仍在快照缓冲窗外时，针对贴墙宽扇形外弧与圆形/月环交点尝试直线脱困。
        if (stayMinSdf < 0f
            && workspace.ActiveHazardCount <= 2
            && float.IsFinite(earliestThreatSec)
            && earliestThreatSec > nowSec + config.SnapshotCushionSec + 1e-4f)
        {
            Span<Vector2> trapped = stackalloc Vector2[32];
            var trappedEscapeMargin = ComputeEscapeMargin(in config);
            var trappedCount = EmitTrappedFallbackCandidates(workspace, earliestThreatSec, trappedEscapeMargin, config.SnapshotCushionSec, trapped);
            var fbFound = false;
            var fbPt = player.Position;
            var fbDist = float.PositiveInfinity;
            var fbMinSdf = float.NegativeInfinity;
            for (var i = 0; i < trappedCount; i++)
            {
                var c = domain.ClampWalkable(trapped[i], nowSec);
                var dist = Vector2.Distance(player.Position, c);
                if (dist >= fbDist)
                    continue;
                var arriveSec = nowSec + (dist / speed);
                var staySafetyFloorSec = enforceJointHorizon
                    ? MathF.Max(config.L0MinDwellSec, (nowSec + config.L0HorizonSafeSec) - arriveSec)
                    : config.L0MinDwellSec;
                var evalHorizon = MathF.Max(staySafetyFloorSec, (earliestThreatSec - arriveSec) + 0.1f);
                var minSdf = EvaluateHorizonMinSdf(workspace, c, arriveSec, evalHorizon, config, out _);
                if (float.IsNaN(minSdf) || minSdf < 0f)
                    continue;
                if (!AnalyticRefiner.IsSegmentClear(
                    workspace, in domain, player.Position, c, nowSec, arriveSec, config,
                    allowDelayedSnapshotEscape: true, allowNonMonotonicFiniteExit: true))
                {
                    continue;
                }
                fbFound = true;
                fbPt = c;
                fbDist = dist;
                fbMinSdf = minSdf;
            }
            if (fbFound)
            {
                var fbArrRel = fbDist / speed;
                workspace.SetSingleWaypoint(fbPt, fbArrRel, fbArrRel, TrajectoryMoveMode.Run);
                var fbStoch = ComputeStochasticSummary(fbPt, in player, speed, effectiveGcdSec, in config, branchRegions, activeBranchMask, resolvedBranchId, hasResolvedBranch);
                return BuildResult(
                    workspace, in domain, in player, in config, in latencyBudget, nowSec, speed,
                    planNeedsMove: true, target: fbPt, nextWp: fbPt, wpCount: 1,
                    hasWait: false, waitPt: fbPt, waitDur: 0f,
                    deadlineSec: earliestThreatSec, goalDeadlineSec: goalDeadlineSec,
                    goalSatisfiedAtSelf: goalSatisfiedAtSelf,
                    tier: SolveTier.L0Analytic,
                    minSdf: fbMinSdf, evaluated: evaluated,
                    expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in fbStoch,
                    in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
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
            evaluated: evaluated, expanded: expandedTotal, retries: retries, startUs: startUs, clock: computeClock, in emergStoch,
            in hardConstraints, in combatValue, useLayeredObjective, usedAftermath: false, stage1CostToGo: 0f, combatValueCost: 0f);
    }

    private bool TryBuildWave0RelaxedPass(
        SolverWorkspace ws,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> existingFutureHazards,
        float nowSec,
        float earliestThreatSec,
        out int wave0Count,
        out int wave0FutureCount,
        out float wave0CutoffSec)
    {
        wave0Count = 0;
        wave0FutureCount = 0;
        wave0CutoffSec = float.PositiveInfinity;

        var earliestAnyStart = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            var s = MathF.Max(nowSec, h.StartSec);
            if (s < earliestAnyStart)
                earliestAnyStart = s;
        }

        var refSec = float.IsFinite(earliestThreatSec)
            ? MathF.Max(nowSec, earliestThreatSec)
            : earliestAnyStart;
        if (!float.IsFinite(refSec))
            return false;

        wave0CutoffSec = refSec + 0.5f;
        var deferredCount = 0;
        for (var i = 0; i < rawHazards.Length; i++)
        {
            ref readonly var h = ref rawHazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            if (h.StartSec > wave0CutoffSec)
                deferredCount++;
        }

        if (deferredCount == 0)
            return false;

        var futureCap = _wave0FutureHazards.Length;
        for (var i = 0; i < existingFutureHazards.Length && wave0FutureCount < futureCap; i++)
            _wave0FutureHazards[wave0FutureCount++] = existingFutureHazards[i];

        var wave0Cap = _wave0Hazards.Length;
        for (var i = 0; i < rawHazards.Length; i++)
        {
            ref readonly var h = ref rawHazards[i];
            if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                continue;
            if (h.StartSec > wave0CutoffSec)
            {
                if (h.Kind != HazardKind.KnockbackPreImage && wave0FutureCount < futureCap)
                    _wave0FutureHazards[wave0FutureCount++] = h;
            }
            else if (wave0Count < wave0Cap)
            {
                _wave0Hazards[wave0Count++] = h;
            }
        }

        return wave0Count > 0;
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

    private static int SelectTopKForLookahead(
        SolverWorkspace ws,
        ReadOnlySpan<Vector2> feasiblePts,
        ReadOnlySpan<float> baseCosts,
        int feasibleCount,
        float stage0RefEndSec,
        in SolverConfig cfg,
        Span<int> topIndices)
    {
        if (feasibleCount <= topIndices.Length)
        {
            for (var i = 0; i < feasibleCount; i++)
                topIndices[i] = i;
            return feasibleCount;
        }

        // 先按 Stage 0 基础代价选前 12 名，再补充最多 8 个直接安全避开 Stage +1 的候选点，避免跨象限最优交集被裁剪。
        var primaryQuota = Math.Min(12, topIndices.Length);
        var selectedCount = 0;
        for (var i = 0; i < feasibleCount; i++)
        {
            var cost = baseCosts[i];
            if (selectedCount < primaryQuota)
            {
                var pos = selectedCount++;
                while (pos > 0 && baseCosts[topIndices[pos - 1]] > cost)
                {
                    topIndices[pos] = topIndices[pos - 1];
                    pos--;
                }
                topIndices[pos] = i;
            }
            else if (cost < baseCosts[topIndices[primaryQuota - 1]])
            {
                var pos = primaryQuota - 1;
                while (pos > 0 && baseCosts[topIndices[pos - 1]] > cost)
                {
                    topIndices[pos] = topIndices[pos - 1];
                    pos--;
                }
                topIndices[pos] = i;
            }
        }

        for (var i = 0; i < feasibleCount && selectedCount < topIndices.Length; i++)
        {
            var already = false;
            for (var j = 0; j < selectedCount; j++)
            {
                if (topIndices[j] == i)
                {
                    already = true;
                    break;
                }
            }
            if (already)
                continue;

            if (IsPointSafeAgainstEarliestFutureWave(ws, feasiblePts[i], stage0RefEndSec, cfg.SafetyMarginYalms))
                topIndices[selectedCount++] = i;
        }

        return selectedCount;
    }

    private static bool IsPointSafeAgainstEarliestFutureWave(SolverWorkspace ws, Vector2 p, float afterSec, float margin)
    {
        var t1 = float.PositiveInfinity;
        for (var i = 0; i < ws.ActiveFutureHazardCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.EndSec <= afterSec)
                continue;
            var s = MathF.Max(afterSec, fh.StartSec);
            if (s < t1) t1 = s;
        }
        if (!float.IsFinite(t1))
            return true;

        var winEnd = t1 + 1.35f;
        for (var i = 0; i < ws.ActiveFutureHazardCount; i++)
        {
            ref readonly var fh = ref ws.FutureHazards[i];
            if (fh.EndSec <= t1 || fh.StartSec > winEnd)
                continue;
            var evalSec = MathF.Max(t1, fh.StartSec);
            if (fh.SignedDistanceAt(p, evalSec) - margin < 0f)
                return false;
        }
        return true;
    }

    private static void EvaluateAftermathCandidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec legacyGoal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        float speed,
        float earliestThreatSec,
        float stage0RefEndSec,
        in SolverConfig cfg,
        bool anyInStationAnchor,
        bool anyWithinSlidecast,
        float singleStepCap,
        float maxRatchetCap,
        bool useSafeHysteresis,
        Vector2 lastSafeTarget,
        bool enforceJointHorizon,
        ref int evaluated,
        ref bool bestValid,
        ref float bestCost,
        ref Vector2 bestPt,
        ref float bestSdf,
        ref float bestPathLen,
        ref float bestCtg,
        ref float bestCombatCost,
        ref bool bestFromAftermath,
        ref Vector2 bestWaitPt,
        ref float bestWaitDur)
    {
        var waitPt = player.Position;
        var escapeMargin = combatValue.IsActive
            ? cfg.SafetyMarginYalms + 0.12f
            : ComputeEscapeMargin(in cfg);
        Span<Vector2> afterCands = stackalloc Vector2[MaxAftermathCandidates];

        for (var ei = 0; ei < ws.ActiveHazardCount; ei++)
        {
            ref readonly var expHz = ref ws.Hazards[ei];
            if (expHz.Kind == HazardKind.KnockbackPreImage || expHz.DangerWeight <= 0f)
                continue;
            if (expHz.EndSec <= nowSec + 0.05f || expHz.EndSec > nowSec + MultiWaveLookahead.AftermathMaxWaitSec)
                continue;

            var departSec = expHz.EndSec + MultiWaveLookahead.AftermathClearanceBufferSec;
            var waitDur = departSec - nowSec;
            if (waitDur <= 0.05f)
                continue;

            // 确认等待期间（[nowSec, departSec]）在当前站位严格安全（含快照缓冲）。
            var waitSdf = EvaluateHorizonMinSdf(ws, waitPt, nowSec, waitDur, cfg, out _);
            if (float.IsNaN(waitSdf) || waitSdf < 0f)
                continue;

            var candCount = 0;

            // 1. 将命中 waitPt 的后续威胁在 departSec 时刻向刚腾出的余波区投影逃生点。
            for (var ti = 0; ti < ws.ActiveHazardCount && candCount < afterCands.Length; ti++)
            {
                if (ti == ei)
                    continue;
                ref readonly var threatHz = ref ws.Hazards[ti];
                if (threatHz.Kind == HazardKind.KnockbackPreImage || threatHz.EndSec <= departSec)
                    continue;
                var evalThreatSec = MathF.Max(departSec, threatHz.StartSec);
                var atT = threatHz.AtTime(evalThreatSec);
                if (atT.SignedDistance(waitPt) < cfg.SafetyMarginYalms + 0.5f)
                    candCount += atT.EmitEscapeProjections(waitPt, escapeMargin, afterCands[candCount..]);
            }

            // 2. 补充刚结算威胁的原点（常见于地火/钢铁余波）以及硬约束交集/战斗输出价值点。
            if (candCount < afterCands.Length)
                afterCands[candCount++] = expHz.AtTime(expHz.EndSec).Origin;
            if (useLayeredObjective && candCount < afterCands.Length)
                candCount += hardConstraints.EmitIntersectionCandidates(waitPt, player.HasActiveStationAnchor, departSec, afterCands[candCount..]);
            if (combatValue.IsActive && candCount < afterCands.Length)
                candCount += combatValue.EmitValueCandidates(waitPt, afterCands[candCount..], cfg.ArrivalDeadbandYalms);

            for (var ci = 0; ci < candCount; ci++)
            {
                evaluated++;
                var c = domain.ClampWalkable(afterCands[ci], departSec);
                var moveDist = Vector2.Distance(waitPt, c);
                if (moveDist <= 0.05f)
                    continue;

                var arriveSec = departSec + (moveDist / speed);
                if (!domain.ContainsWalkable(c, arriveSec))
                    continue;

                // 若当前站位存在最早死线，须保证等待 + 跨步在快照缓冲前脱险并落位。
                if (float.IsFinite(earliestThreatSec)
                    && earliestThreatSec > nowSec
                    && arriveSec > earliestThreatSec - cfg.SnapshotCushionSec + 0.01f)
                {
                    continue;
                }

                // 校验 departSec..arriveSec 时空线段畅通（旧威胁已结束，后续威胁尚未快照）。
                if (!AnalyticRefiner.IsSegmentClear(ws, in domain, waitPt, c, departSec, arriveSec, cfg))
                    continue;

                var afterFloorSec = enforceJointHorizon
                    ? MathF.Max(cfg.L0MinDwellSec, (nowSec + cfg.L0HorizonSafeSec) - arriveSec)
                    : cfg.L0MinDwellSec;
                var evalHorizon = float.IsFinite(earliestThreatSec) && earliestThreatSec > arriveSec
                    ? MathF.Max(afterFloorSec, (earliestThreatSec - arriveSec) + 0.1f)
                    : afterFloorSec;
                var minSdf = EvaluateHorizonMinSdf(ws, c, arriveSec, evalHorizon, cfg, out _);
                if (float.IsNaN(minSdf) || minSdf < 0f)
                    continue;

                var ctg = ws.ActiveFutureHazardCount > 0
                    ? MultiWaveLookahead.ComputeTwoStepCostToGo(ws, in domain, c, arriveSec, stage0RefEndSec, in combatValue, in cfg)
                    : 0f;
                var hystBonus = ComputeSafeTargetHysteresisBonus(c, waitPt, lastSafeTarget, useSafeHysteresis);
                var cost = MultiWaveLookahead.EvaluateUnifiedCost(
                    c, waitPt, moveDist, waitDur, minSdf, ctg,
                    in legacyGoal, in hardConstraints, in combatValue, useLayeredObjective,
                    in domain, in player, in cfg, departSec, anyInStationAnchor, anyWithinSlidecast, singleStepCap, maxRatchetCap,
                    hysteresisBonus: hystBonus, out var cvCost);

                if (cost < bestCost)
                {
                    bestValid = true;
                    bestCost = cost;
                    bestPt = c;
                    bestSdf = minSdf;
                    bestPathLen = moveDist;
                    bestCtg = ctg;
                    bestCombatCost = cvCost;
                    bestFromAftermath = true;
                    bestWaitPt = waitPt;
                    bestWaitDur = waitDur;
                }
            }
        }
    }

    private static int CollectL0Candidates(
        SolverWorkspace ws,
        in WalkableDomain domain,
        in SolverPlayerState player,
        in GoalSpec goal,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        float nowSec,
        in SolverConfig cfg,
        Span<Vector2> dest,
        bool includeSelfStayCandidate = false,
        bool hasPrevSafeTarget = false,
        Vector2 prevSafeTarget = default)
    {
        var selfPos = player.Position;
        var count = 0;

        if (includeSelfStayCandidate && count < dest.Length)
            dest[count++] = selfPos;

        // 玩家已被击退或缩圈至有界场地外时，注入带安全内缩的最近返场点、场地边缘与中心点作为 L0 返场候选。
        if (!domain.Arena.IsUnbounded && !domain.Arena.ContainsPlayer(selfPos))
        {
            var insetReturn = domain.ClampWalkable(selfPos, nowSec, extraMargin: 0.25f);
            if (count < dest.Length)
                dest[count++] = insetReturn;

            var edgeReturn = domain.ClampWalkable(selfPos, nowSec);
            if (count < dest.Length && Vector2.DistanceSquared(edgeReturn, insetReturn) > 0.01f)
                dest[count++] = edgeReturn;

            var centerReturn = domain.ClampWalkable(domain.Arena.Center, nowSec);
            if (count < dest.Length
                && Vector2.DistanceSquared(centerReturn, insetReturn) > 0.01f
                && Vector2.DistanceSquared(centerReturn, edgeReturn) > 0.01f)
            {
                dest[count++] = centerReturn;
            }
        }

        if (useLayeredObjective)
            count += hardConstraints.EmitIntersectionCandidates(selfPos, player.HasActiveStationAnchor, nowSec, dest[count..]);
        else
            count += goal.EmitGoalCandidates(selfPos, dest[count..]);

        var stationSafeMargin = cfg.SafetyMarginYalms + MathF.Max(0.15f, cfg.ArrivalDeadbandYalms * 0.75f);
        var escapeMargin = ComputeEscapeMargin(in cfg);
        var tightCombatMargin = cfg.SafetyMarginYalms + 0.08f;

        if (hasPrevSafeTarget && count < dest.Length)
            dest[count++] = prevSafeTarget;

        if (combatValue.IsActive && count < dest.Length)
        {
            count += combatValue.EmitValueCandidates(selfPos, dest[count..], cfg.ArrivalDeadbandYalms);

            // 近战攻击环与活跃危险边界解析求交：精确捕捉贴着 hitbox + 3y 边缘零 DPS 损失的安全角点。
            if (combatValue.HasCombatTarget && combatValue.IsMelee)
            {
                var meleeRingR = MathF.Max(0.5f, combatValue.EffectiveMaxAttackRangeYalms - 0.06f);
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    var hz = ws.Hazards[i].AtTime(nowSec);
                    count += EmitHazardCircleIntersections(in hz, combatValue.TargetPositionXZ, meleeRingR, tightCombatMargin, dest[count..]);
                }
            }
        }

        // 通用数据驱动空间价值区边界采样（零职业特化：按 ZoneFlags 驱动圆环与危险交点采样）。
        for (var zi = 0; zi < player.ValueZones.Count && count < dest.Length; zi++)
        {
            var zone = player.ValueZones[zi];
            if (!zone.IsActiveAt(nowSec) || zone.Shape != ZoneShapeKind.Circle)
                continue;
            var wantRing = (zone.Flags & ZoneFlags.SampleBoundaryRing) != 0 && zone.BoundarySampleCount > 0;
            var wantIntersect = (zone.Flags & ZoneFlags.IntersectActiveHazards) != 0;
            if (!wantRing && !wantIntersect)
                continue;

            var zCenter = zone.CenterXZ;
            var zRadius = zone.Param1;
            var toSelf = selfPos - zCenter;
            var toSelfLen = toSelf.Length();
            if (count < dest.Length)
                dest[count++] = toSelfLen > zRadius
                    ? zCenter + (toSelf * (zRadius / toSelfLen))
                    : selfPos;
            if (count < dest.Length)
                dest[count++] = zCenter;

            if (wantIntersect)
            {
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    var hz = ws.Hazards[i].AtTime(nowSec);
                    count += EmitHazardCircleIntersections(in hz, zCenter, zRadius, stationSafeMargin, dest[count..]);
                }
            }

            if (wantRing)
            {
                var ringSamples = zone.BoundarySampleCount;
                var ringR = MathF.Max(0.1f, zRadius - 0.05f);
                for (var k = 0; k < ringSamples && count < dest.Length; k++)
                {
                    var angle = k * (2f * MathF.PI / ringSamples);
                    var (s, c) = MathF.SinCos(angle);
                    dest[count++] = zCenter + new Vector2(s * ringR, c * ringR);
                }
            }
        }

        var preHazardCount = count;
        var hasPrimaryAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchor);
        Span<Vector2> tightProjBuf = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            var hz = ws.Hazards[i].AtTime(nowSec);
            if (hz.SignedDistance(selfPos) < cfg.SafetyMarginYalms + 0.5f)
            {
                count += hz.EmitEscapeProjections(selfPos, escapeMargin, dest[count..]);
                if (combatValue.IsActive && count < dest.Length)
                {
                    if (cfg.TurretModeEnabled)
                    {
                        count += hz.EmitEscapeProjections(selfPos, tightCombatMargin, dest[count..]);
                    }
                    else
                    {
                        // 非炮台模式仅当紧贴安全边沿的投影能真实保留近战攻击环、驻留锚点或滑步可达性时才发射，
                        // 避免在纯大圈撤离场景中把逃生目标压回 ArrivalDeadband 以内。
                        var tightCount = hz.EmitEscapeProjections(selfPos, tightCombatMargin, tightProjBuf);
                        for (var k = 0; k < tightCount && count < dest.Length; k++)
                        {
                            var tp = tightProjBuf[k];
                            var preservesCombatValue = (combatValue.IsMelee && combatValue.HasCombatTarget && combatValue.IsWithinAttackRange(tp))
                                || (hasPrimaryAnchor && primaryAnchor.Contains(tp, DefaultStationStayToleranceYalms))
                                || (combatValue.IsCasting && combatValue.SlidecastReachYalms > 0.05f && Vector2.Distance(selfPos, tp) <= combatValue.SlidecastReachYalms + 0.05f);
                            if (preservesCombatValue)
                                dest[count++] = tp;
                        }
                    }
                }
            }
            if (count < dest.Length)
                count += hz.EmitAnalyticalFeaturePoints(selfPos, escapeMargin, dest[count..]);

            // 若存在活跃击退逆像，额外发射绕开落点并发毒池/AoE 的径向/定向逆像起跳候选点。
            if (hz.Kind == HazardKind.KnockbackPreImage && count < dest.Length)
                count += EmitKnockbackLandingAvoidanceCandidates(ws, in domain, in hz, selfPos, escapeMargin, dest[count..]);
        }

        // 若存在多硬约束且部分逃生投影点偏离约束交集，做一次交集投影以捕捉“避险 + 多约束交集”重叠区。
        if (useLayeredObjective && hardConstraints.Count >= 2)
        {
            var limit = Math.Min(count, preHazardCount + 10);
            for (var i = preHazardCount; i < limit && count < dest.Length; i++)
            {
                var proj = hardConstraints.ProjectOntoAll(dest[i], player.HasActiveStationAnchor, nowSec);
                if (Vector2.DistanceSquared(proj, dest[i]) > 0.04f)
                    dest[count++] = proj;
            }
        }

        // 若存在 Stage +1/+2 未来前瞻危险，补充 Stage 0 ∩ Stage +1 联合交集候选点。
        if (ws.ActiveFutureHazardCount > 0 && count < dest.Length)
        {
            count = MultiWaveLookahead.EmitStage0FutureIntersectionCandidates(
                ws, in domain, selfPos, in combatValue, nowSec, escapeMargin, dest, count);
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
        if (kbHazard.KnockbackMode == KnockbackPreImageMode.SplitLeftRight)
        {
            var dirPlus = MechanicsMath.DirectionFromFacing(kbHazard.FacingRadians + (MathF.PI * 0.5f));
            var safeHalfSpan = kbHazard.Param2 > kbHazard.Param1 + 1.0f
                ? MathF.Max(1.0f, kbHazard.Param2 - kbHazard.Param1 - escapeMargin)
                : 1.0f;
            Span<Vector2> proj = stackalloc Vector2[8];
            for (var sign = -1; sign <= 1 && count < dest.Length; sign += 2)
            {
                var pushDir = sign > 0 ? dirPlus : -dirPlus;
                var pushVec = pushDir * kbHazard.Param1;
                // 采样分界线两侧起跳点及中心弦外侧安全带，兼顾中心直线（如 Rush）与圆形边界击退逆像。
                var sideSeed = kbHazard.Origin + (pushDir * 1.0f);
                dest[count++] = domain.ClampWalkable(sideSeed, kbHazard.StartSec);
                if (count < dest.Length && safeHalfSpan > 1.5f)
                {
                    var bandSeed = kbHazard.SecondaryPoint + (pushDir * safeHalfSpan);
                    dest[count++] = domain.ClampWalkable(bandSeed, kbHazard.StartSec);
                }

                // 针对同时存在的非击退危险（如中心 Rush 矩形），以场地中心为参考点生成落入击退逆像内的两侧起跳候选。
                for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
                {
                    ref readonly var other = ref ws.Hazards[i];
                    if (other.Kind == HazardKind.KnockbackPreImage || other.EndSec <= kbHazard.StartSec - 0.1f || other.StartSec > kbHazard.StartSec + 0.6f)
                        continue;
                    var atImpact = other.AtTime(kbHazard.StartSec);
                    var centerSeed = kbHazard.SecondaryPoint + (pushDir * 0.5f);
                    if (atImpact.SignedDistance(centerSeed) < escapeMargin)
                    {
                        var cn = atImpact.EmitEscapeProjections(centerSeed, escapeMargin, proj);
                        for (var k = 0; k < cn && count < dest.Length; k++)
                            dest[count++] = domain.ClampWalkable(proj[k], kbHazard.StartSec);
                    }
                    var landing = selfPos + pushVec;
                    if (atImpact.SignedDistance(landing) < escapeMargin)
                    {
                        var n = atImpact.EmitEscapeProjections(landing, escapeMargin, proj);
                        for (var k = 0; k < n && count < dest.Length; k++)
                            dest[count++] = domain.ClampWalkable(proj[k] - pushVec, kbHazard.StartSec);
                    }
                }
            }
            return count;
        }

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

        // 径向击退：围绕击退源点按 8 个方位角采样安全起跳环（含贴近源点的内环），避开落点侧并发毒池。
        var origin = kbHazard.Origin;
        var toSelf = selfPos - origin;
        var baseDist = Math.Clamp(toSelf.Length(), 1.0f, MathF.Max(1.5f, kbHazard.Param2 - MathF.Abs(kbHazard.Param1) - escapeMargin));
        var innerDist = MathF.Min(baseDist, 2.5f);
        var baseAngle = toSelf.LengthSquared() > 1e-5f ? MathF.Atan2(toSelf.X, toSelf.Y) : 0f;
        const int RingCount = 8;
        for (var k = 1; k < RingCount && count < dest.Length; k++)
        {
            var ang = baseAngle + (k * (2f * MathF.PI / RingCount));
            var dir = HazardPrimitive.DirectionFromFacing(ang);
            dest[count++] = domain.ClampWalkable(origin + (dir * baseDist), kbHazard.StartSec);
            if (innerDist + 0.75f < baseDist && count < dest.Length)
                dest[count++] = domain.ClampWalkable(origin + (dir * innerDist), kbHazard.StartSec);
        }
        return count;
    }

    private static int EmitHazardCircleIntersections(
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

        if (player.ValueZones.TryGetPrimarySelfAnchor(out var primaryAnchorMm) && candCount < candidates.Length)
        {
            var delta = centroid - primaryAnchorMm.CenterXZ;
            var dLen = delta.Length();
            candidates[candCount++] = dLen > primaryAnchorMm.Param1
                ? primaryAnchorMm.CenterXZ + (delta * (primaryAnchorMm.Param1 / dLen))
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
        var hasMmAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var mmAnchor);
        var selfInStation = hasMmAnchor && mmAnchor.Contains(player.Position, DefaultStationStayToleranceYalms);
        var bestScore = float.PositiveInfinity;
        var found = false;

        for (var ci = 0; ci < candCount; ci++)
        {
            evaluatedCount++;
            var c = domain.ClampWalkable(candidates[ci], nowSec);
            if (!domain.ContainsWalkable(c, nowSec) || !goal.IsSatisfiedAt(c, player.HasActiveStationAnchor))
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

            if (cfg.TurretModeEnabled && selfInStation && !mmAnchor.Contains(c, DefaultStationStayToleranceYalms))
            {
                score += mmAnchor.LeaveCliffPenalty > 0f ? mmAnchor.LeaveCliffPenalty : DefaultStationCliffPenalty;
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

            if (player.ValueZones.TryGetPrimarySelfAnchor(out var stochAnchor))
            {
                var proj = r.ProjectToSafeRegion(stochAnchor.CenterXZ);
                if (stochAnchor.Contains(proj, DefaultStationStayToleranceYalms))
                    dwellProbMass += p;
            }
            else if (d <= DefaultStationRadiusYalms)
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
            StationDwellProb = Math.Clamp(dwellProbMass / probSum, 0f, 1f),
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

    /// <summary>
    /// 已错失快照窗口（L0/L2 降级为 <see cref="SolveTier.Unavoidable"/>）时的应急方向承诺保护：
    /// 防止因到达时刻晚于威胁结束时刻导致 <c>arriveSec &gt; EndSec</c> 的远端候选绕过 <see cref="ComputeEmergencyEscapePoint"/>
    /// 迟滞并在对称场地间大跳翻转；若候选在 <c>evalSec</c> 下已真正安全（SDF &gt;= 0）则立即零延迟放行。
    /// </summary>
    private bool TryHoldPreviousEmergencyTarget(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 candPt,
        float nowSec,
        float earliestThreatSec,
        in SolverConfig cfg,
        out Vector2 heldPt,
        out float heldDist,
        out float heldSdf)
    {
        heldPt = candPt;
        heldDist = 0f;
        heldSdf = float.NegativeInfinity;

        if (!_hasLastEmergencyTarget || MathF.Abs(nowSec - _lastEmergencySec) > EmergencyHysteresisWindowSec)
            return false;

        var evalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var committedClamped = domain.ClampWalkable(_lastEmergencyTarget, evalSec);
        if (!domain.ContainsWalkable(committedClamped, evalSec)
            || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, committedClamped, nowSec, evalSec))
        {
            return false;
        }

        var prevSdf = AnalyticRefiner.EvaluateMinSdf(ws, committedClamped, evalSec, cfg);
        var selfSdf = AnalyticRefiner.EvaluateMinSdf(ws, selfPos, evalSec, cfg);
        if (float.IsNaN(prevSdf) || prevSdf < (float.IsNaN(selfSdf) ? float.NegativeInfinity : selfSdf) - EmergencyKeepCommittedMaxLossSdf)
            return false;

        var candEvalSdf = AnalyticRefiner.EvaluateMinSdf(ws, candPt, evalSec, cfg);
        if (float.IsNaN(candEvalSdf))
            return false;

        // 若新候选在当前判定时刻本身已真正安全（SDF >= 0），绝不阻塞升级。
        if (candEvalSdf >= 0f && prevSdf < 0f)
            return false;

        var jumpDist = Vector2.Distance(candPt, committedClamped);
        if (jumpDist <= 1.0f)
            return false;

        var inMinCommitWindow = (nowSec - _lastEmergencySwitchSec) >= 0f
            && (nowSec - _lastEmergencySwitchSec) < EmergencyMinCommitSec;
        var requiredMargin = jumpDist > EmergencyLargeJumpDistanceYalms
            ? EmergencyLargeJumpMarginYalms
            : EmergencyHysteresisMarginYalms;
        if (!inMinCommitWindow && candEvalSdf >= prevSdf + requiredMargin)
            return false;

        heldDist = Vector2.Distance(selfPos, committedClamped);
        if (heldDist <= UnsafeMoveThresholdYalms)
            return false;

        heldPt = committedClamped;
        heldSdf = prevSdf;
        return true;
    }

    private Vector2 ComputeEmergencyEscapePoint(
        SolverWorkspace ws, in WalkableDomain domain, Vector2 selfPos, float nowSec, float earliestThreatSec, in SolverConfig cfg)
    {
        var evalSec = float.IsFinite(earliestThreatSec) ? MathF.Max(nowSec, earliestThreatSec) : nowSec;
        var best = selfPos;
        var bestSdf = AnalyticRefiner.EvaluateMinSdf(ws, selfPos, evalSec, cfg);
        if (float.IsNaN(bestSdf))
            bestSdf = float.NegativeInfinity;
        var minMoveDist = MathF.Max(0.35f, cfg.ArrivalDeadbandYalms);

        // 紧急回退承诺迟滞 + 大跳防抖（根治 T1208 56 Hz / 24-yalm 对称平局来回翻转）：
        // 1. 保持上一帧有效应急目标；
        // 2. 最小承诺窗（0.45s）内除找到真正安全点（sdf >= 0）外拒绝切换；
        // 3. 切换距离 > 6y 的远端候选需至少 +2.50y 显著 SDF 优势，近端需 +1.25y。
        var hasCommitted = _hasLastEmergencyTarget
            && MathF.Abs(nowSec - _lastEmergencySec) <= EmergencyHysteresisWindowSec;
        var committedClamped = selfPos;
        var committedSdf = float.NegativeInfinity;
        var inMinCommitWindow = false;
        var switchThresholdSdf = bestSdf;
        if (hasCommitted)
        {
            committedClamped = domain.ClampWalkable(_lastEmergencyTarget, evalSec);
            var committedValid = domain.ContainsWalkable(committedClamped, evalSec)
                && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, committedClamped, nowSec, evalSec);
            var prevSdf = committedValid
                ? AnalyticRefiner.EvaluateMinSdf(ws, committedClamped, evalSec, cfg)
                : float.NaN;
            if (committedValid && !float.IsNaN(prevSdf) && prevSdf >= bestSdf - EmergencyKeepCommittedMaxLossSdf)
            {
                best = committedClamped;
                bestSdf = prevSdf;
                committedSdf = prevSdf;
                inMinCommitWindow = (nowSec - _lastEmergencySwitchSec) >= 0f
                    && (nowSec - _lastEmergencySwitchSec) < EmergencyMinCommitSec;
                switchThresholdSdf = prevSdf + EmergencyHysteresisMarginYalms;
            }
            else
            {
                hasCommitted = false;
            }
        }

        var escapeMargin = ComputeEscapeMargin(in cfg) + 0.05f;
        var bestDistSq = Vector2.DistanceSquared(selfPos, best);
        Span<Vector2> proj = stackalloc Vector2[8];
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            // 严格按 evalSec 过滤活跃波次：禁止远期 Wave +1 危险将玩家投影进当前正在判定的 Wave 0 危险（如双分散致命叠伤）。
            if (h.EndSec <= evalSec || h.StartSec - cfg.SnapshotCushionSec > evalSec)
                continue;
            var count = h.AtTime(evalSec).EmitEscapeProjections(selfPos, escapeMargin, proj);
            for (var k = 0; k < count; k++)
            {
                if (!TryResolveEmergencyWalkableCandidate(in domain, selfPos, proj[k], nowSec, evalSec, out var c))
                    continue;
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf))
                    continue;

                // 绝不因迟滞锁死在不安全（bestSdf < 0）的旧应急目标上而拒绝真正安全（sdf >= 0）的候选点。
                var isSafeUpgrade = sdf >= 0f && bestSdf < 0f;
                if (!isSafeUpgrade && hasCommitted)
                {
                    if (inMinCommitWindow)
                        continue;

                    var jumpDist = Vector2.Distance(c, committedClamped);
                    var requiredMargin = jumpDist > EmergencyLargeJumpDistanceYalms
                        ? EmergencyLargeJumpMarginYalms
                        : EmergencyHysteresisMarginYalms;
                    if (sdf < committedSdf + requiredMargin)
                        continue;
                }

                var dSq = Vector2.DistanceSquared(selfPos, c);
                var isTieBreakCloser = MathF.Abs(sdf - bestSdf) <= 0.05f && dSq < bestDistSq - 0.01f;
                if (isSafeUpgrade || isTieBreakCloser || (sdf > switchThresholdSdf && sdf > bestSdf))
                {
                    bestSdf = sdf;
                    switchThresholdSdf = sdf;
                    best = c;
                    bestDistSq = dSq;
                }
            }
        }
        // 仅当常规投影均未能找到安全点（bestSdf < 0）时，补充贴墙宽扇形外弧与圆/月环交点兜底（仍受同口径迟滞约束）。
        if (bestSdf < 0f)
        {
            Span<Vector2> trapped = stackalloc Vector2[32];
            var trappedCount = EmitTrappedFallbackCandidates(ws, evalSec, escapeMargin, cfg.SnapshotCushionSec, trapped);
            for (var k = 0; k < trappedCount; k++)
            {
                if (!TryResolveEmergencyWalkableCandidate(in domain, selfPos, trapped[k], nowSec, evalSec, out var c))
                    continue;
                var sdf = AnalyticRefiner.EvaluateMinSdf(ws, c, evalSec, cfg);
                if (float.IsNaN(sdf))
                    continue;

                var isSafeUpgrade = sdf >= 0f && bestSdf < 0f;
                if (!isSafeUpgrade && hasCommitted)
                {
                    if (inMinCommitWindow)
                        continue;
                    var jumpDist = Vector2.Distance(c, committedClamped);
                    var requiredMargin = jumpDist > EmergencyLargeJumpDistanceYalms
                        ? EmergencyLargeJumpMarginYalms
                        : EmergencyHysteresisMarginYalms;
                    if (sdf < committedSdf + requiredMargin)
                        continue;
                }

                var dSq = Vector2.DistanceSquared(selfPos, c);
                var isTieBreakCloser = MathF.Abs(sdf - bestSdf) <= 0.05f && dSq < bestDistSq - 0.01f;
                if (isSafeUpgrade || isTieBreakCloser || (sdf > switchThresholdSdf && sdf > bestSdf))
                {
                    bestSdf = sdf;
                    switchThresholdSdf = sdf;
                    best = c;
                    bestDistSq = dSq;
                }
            }
        }
        _ = minMoveDist;
        if (!domain.ContainsWalkable(best, evalSec)
            || !AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, best, nowSec, evalSec))
        {
            if (AnalyticRefiner.TryClampSegmentToWalkable(in domain, selfPos, best, nowSec, evalSec, out var safePrefix)
                && domain.ContainsWalkable(safePrefix, evalSec))
            {
                best = safePrefix;
            }
            else if (TryFindNearbyWalkable(in domain, selfPos, best, nowSec, evalSec, out var safeBest))
            {
                best = safeBest;
            }
            else
            {
                var clampedBest = domain.ClampWalkable(best, evalSec);
                if (domain.ContainsWalkable(clampedBest, evalSec)
                    && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, clampedBest, nowSec, evalSec))
                {
                    best = clampedBest;
                }
                else
                {
                    best = selfPos;
                }
            }
        }
        return best;
    }

    private static bool TryResolveEmergencyWalkableCandidate(
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 rawCandidate,
        float nowSec,
        float evalSec,
        out Vector2 resolved)
    {
        var c = domain.ClampWalkable(rawCandidate, evalSec);
        if (domain.ContainsWalkable(c, evalSec)
            && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, c, nowSec, evalSec))
        {
            resolved = c;
            return true;
        }

        if (AnalyticRefiner.TryClampSegmentToWalkable(in domain, selfPos, rawCandidate, nowSec, evalSec, out var prefix)
            && Vector2.DistanceSquared(selfPos, prefix) > 0.04f
            && domain.ContainsWalkable(prefix, evalSec))
        {
            resolved = prefix;
            return true;
        }

        if (TryFindNearbyWalkable(in domain, selfPos, c, nowSec, evalSec, out var nearby))
        {
            resolved = nearby;
            return true;
        }

        resolved = selfPos;
        return false;
    }

    private static int EmitTrappedFallbackCandidates(
        SolverWorkspace ws,
        float evalSec,
        float escapeMargin,
        float snapshotCushionSec,
        Span<Vector2> dest)
    {
        if (dest.IsEmpty)
            return 0;

        var count = 0;
        for (var i = 0; i < ws.ActiveHazardCount && count < dest.Length; i++)
        {
            ref readonly var raw = ref ws.Hazards[i];
            if (raw.EndSec <= evalSec || raw.StartSec - snapshotCushionSec > evalSec)
                continue;
            var hz = raw.AtTime(evalSec);
            if (hz.Kind == HazardKind.Cone
                && hz.Param2 >= MathF.PI * 0.45f
                && hz.Param2 < MathF.PI - 0.05f
                && hz.Param1 > 0.5f
                && hz.Param1 <= 45f)
            {
                var outerSafeR = hz.Param1 + escapeMargin + 0.25f;
                dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians) * outerSafeR);
                if (count < dest.Length)
                    dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians + (hz.Param2 * 0.65f)) * outerSafeR);
                if (count < dest.Length)
                    dest[count++] = hz.Origin + (HazardPrimitive.DirectionFromFacing(hz.FacingRadians - (hz.Param2 * 0.65f)) * outerSafeR);
            }
        }

        if (ws.ActiveHazardCount >= 2 && count < dest.Length)
        {
            var pairLimit = Math.Min(ws.ActiveHazardCount, 6);
            for (var i = 0; i < pairLimit && count < dest.Length; i++)
            {
                ref readonly var rawI = ref ws.Hazards[i];
                if (rawI.EndSec <= evalSec || rawI.StartSec - snapshotCushionSec > evalSec)
                    continue;
                var hi = rawI.AtTime(evalSec);
                if (hi.Kind != HazardKind.Circle || hi.Param1 <= 0.1f)
                    continue;

                for (var j = 0; j < pairLimit && count < dest.Length; j++)
                {
                    if (j == i)
                        continue;
                    ref readonly var rawJ = ref ws.Hazards[j];
                    if (rawJ.EndSec <= evalSec || rawJ.StartSec - snapshotCushionSec > evalSec)
                        continue;
                    var hj = rawJ.AtTime(evalSec);
                    if (hj.Kind != HazardKind.Donut || hj.Param2 <= escapeMargin + 0.2f)
                        continue;
                    count += EmitCircleCircleIntersections(hi.Origin, hi.Param1 + escapeMargin, hj.Origin, hj.Param2 - escapeMargin, dest[count..]);
                }
            }
        }
        return count;
    }

    private static bool TryFindNearbyWalkable(
        in WalkableDomain domain,
        Vector2 selfPos,
        Vector2 origin,
        float startSec,
        float evalSec,
        out Vector2 walkable)
    {
        Span<float> radii = [0.75f, 1.5f, 3.0f, 5.0f, 7.5f];
        for (var rIdx = 0; rIdx < radii.Length; rIdx++)
        {
            var r = radii[rIdx];
            for (var d = 0; d < 8; d++)
            {
                var angle = d * (MathF.PI * 0.25f);
                var cand = origin + new Vector2(MathF.Cos(angle) * r, MathF.Sin(angle) * r);
                if (domain.ContainsWalkable(cand, evalSec)
                    && AnalyticRefiner.IsWalkableSegmentClear(in domain, selfPos, cand, startSec, evalSec))
                {
                    walkable = cand;
                    return true;
                }
            }
        }
        walkable = origin;
        return false;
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
        in StochasticSummary stochastic,
        in HardConstraintBuffer hardConstraints,
        in CombatValueField combatValue,
        bool useLayeredObjective,
        bool usedAftermath,
        float stage1CostToGo,
        float combatValueCost)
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
        // 物理坐标已越出有界场地原边界（如外圈出血区）时立即返场，禁止炮台模式继续原地读条；不影响 0.5y 软内缩带。
        if (planNeedsMove && !domain.Arena.IsUnbounded && !domain.Arena.ContainsRawPoint(player.Position))
        {
            effectiveDeadlineSec = float.IsFinite(effectiveDeadlineSec)
                ? MathF.Min(effectiveDeadlineSec, nowSec)
                : nowSec;
        }

        var budgetSec = MathF.Max(config.SnapshotCushionSec, latencyBudget.ComputeExitMarginSec(willStopAtGoal: true));
        var travelSec = planNeedsMove ? MathF.Max(0f, pathLen - config.ArrivalDeadbandYalms) / speed : 0f;
        var waitReserveSec = hasWait && usedAftermath ? MathF.Max(0f, waitDur) : 0f;
        var slackSec = float.IsFinite(effectiveDeadlineSec)
            ? effectiveDeadlineSec - nowSec - travelSec - waitReserveSec - budgetSec
            : float.PositiveInfinity;
        var sprintSpeed = MathF.Max(speed, config.SprintSpeedYalmsPerSec);
        var sprintTravelSec = planNeedsMove ? MathF.Max(0f, pathLen - config.ArrivalDeadbandYalms) / sprintSpeed : 0f;
        var slackWithSprint = float.IsFinite(effectiveDeadlineSec)
            ? effectiveDeadlineSec - nowSec - sprintTravelSec - waitReserveSec - budgetSec
            : float.PositiveInfinity;
        var wantSprint = tier == SolveTier.Unavoidable
            ? (planNeedsMove && pathLen >= 2.0f)
            : ComputeWantSprint(planNeedsMove, pathLen, effectiveDeadlineSec, nowSec + waitReserveSec, speed, budgetSec, in config);

        var slideWin = ResolveSlideWindow(in config);
        var castWaitSec = player.IsCasting ? MathF.Max(0f, player.RemainingCastSec - slideWin) : 0f;
        var sCur = slackSec - castWaitSec;
        var stayedInStationAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var finalAnchor)
            && finalAnchor.Contains(target, DefaultStationStayToleranceYalms);

        bool needsMove;
        bool movePermittedNow;
        bool mustInterrupt;
        float timeUntilMove;
        CasterMovementRegime regime;
        byte slideSteps = 0;

        if (!config.TurretModeEnabled)
        {
            // 仅当剩余读条超出宽裕时间时打断（修复 L2 无条件断条 RC-1），且不可因 tier == Unavoidable 豁免正在读条的近战（如武士居合）断条求生。
            mustInterrupt = player.IsCasting
                && !player.SlidecastWindowActive
                && planNeedsMove
                && float.IsFinite(slackSec)
                && castWaitSec > slackSec;
            var holdingNonEmergencyCast = combatValue.IsActive
                && combatValue.IsCasting
                && player.IsCasting
                && !player.SlidecastWindowActive
                && planNeedsMove
                && tier != SolveTier.Unavoidable
                && !mustInterrupt
                && slackSec >= castWaitSec;
            var emergencyDeadlineBreached = planNeedsMove
                && float.IsFinite(slackSec)
                && slackSec < 0f;
            needsMove = planNeedsMove && !holdingNonEmergencyCast;
            movePermittedNow = needsMove;
            timeUntilMove = holdingNonEmergencyCast
                ? (float.IsFinite(slackSec) ? MathF.Max(0f, slackSec + slideWin) : float.PositiveInfinity)
                : (!planNeedsMove || !float.IsFinite(effectiveDeadlineSec)
                    ? float.PositiveInfinity
                    : (tier == SolveTier.Unavoidable ? 0f : MathF.Max(0f, effectiveDeadlineSec - nowSec - budgetSec)));
            regime = holdingNonEmergencyCast || !planNeedsMove
                ? CasterMovementRegime.TurretHold
                : (tier == SolveTier.Unavoidable || mustInterrupt || emergencyDeadlineBreached)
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
                // 无截止死线的软走位（如安全回魔纹）保持 TimeUntilMandatoryMoveSec = +Infinity，禁止被误认作 0s 生存死线。
                regime = CasterMovementRegime.PlannedInstant;
                movePermittedNow = !player.IsCasting || player.SlidecastWindowActive;
                needsMove = movePermittedNow;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(effectiveDeadlineSec) ? 0f : float.PositiveInfinity;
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
            StayedInStationAnchor = stayedInStationAnchor,
            HasStochasticPrior = stochastic.HasPrior,
            StochasticMoveProb = stochastic.MoveProb,
            StochasticMoveDistanceP95Yalms = stochastic.MoveDistanceP95Yalms,
            StochasticMoveDemandCvarGcds = stochastic.MoveDemandCvarGcds,
            StochasticStationDwellProb = stochastic.StationDwellProb,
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
            ElapsedMicroseconds = clock is null ? 0L : Math.Max(0L, clock.ElapsedMicroseconds - startUs),
            UsedAftermathCandidate = usedAftermath,
            Stage1CostToGoYalms = stage1CostToGo,
            SatisfiedHardConstraintCount = useLayeredObjective
                ? hardConstraints.CountSatisfiedAt(target, player.HasActiveStationAnchor, nowSec)
                : (hardConstraints.IsEmpty ? 0 : (hardConstraints.IsAllSatisfiedAt(target, player.HasActiveStationAnchor, nowSec) ? 1 : 0)),
            TotalHardConstraintCount = hardConstraints.Count,
            CombatValueCost = combatValue.IsActive ? combatValueCost : 0f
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

    private static bool IsWalkLineClearForMobilityFallback(
        SolverWorkspace ws,
        in WalkableDomain domain,
        Vector2 startPos,
        Vector2 landingPos,
        float startTimeSec,
        float endTimeSec,
        in SolverConfig cfg)
    {
        if (!AnalyticRefiner.IsSegmentClear(ws, in domain, startPos, landingPos, startTimeSec, endTimeSec, in cfg))
            return false;

        var dist = Vector2.Distance(startPos, landingPos);
        if (!float.IsFinite(dist))
            return false;

        const float ClearThreshold = -0.01f;
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
        var hazardCount = ws.ActiveHazardCount;
        for (var i = 0; i < hazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.EndSec <= startTimeSec
                || h.StartSec > endTimeSec + 1.5f
                || h.StartSec - cfg.SnapshotCushionSec <= startTimeSec)
            {
                continue;
            }

            // 若玩家起点本身已在即将生效的危险内，不阻止其向安全落点撤离。
            if (h.SignedDistanceAt(startPos, h.StartSec) - cfg.SafetyMarginYalms < ClearThreshold)
                continue;

            for (var s = 0; s <= steps; s++)
            {
                var t = s / (float)steps;
                var p = Vector2.Lerp(startPos, landingPos, t);
                var evalSec = startTimeSec + ((endTimeSec - startTimeSec) * t);
                var checkSec = MathF.Max(evalSec, h.StartSec);
                if (h.SignedDistanceAt(p, checkSec) - cfg.SafetyMarginYalms < ClearThreshold)
                    return false;
            }
        }

        return true;
    }
}
