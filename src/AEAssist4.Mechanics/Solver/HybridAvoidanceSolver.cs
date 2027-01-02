using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 分层混合几何避险求解器（L0 原地/解析直解 → L1 粗栅格 SIPP 时空搜索 → L2 连续精修与切线拉直）。
/// 已拆分 <see cref="CoarseSippPlanner"/> 与 <see cref="AnalyticRefiner"/>，并内置 4 态读条职业炮台门控。
/// </summary>
public sealed partial class HybridAvoidanceSolver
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
    private const float SafeTargetWaitOverrideNonWaitMarginYalms = 2.8f;
    private const float SafeTargetImminentWaitBlockSec = 1.6f;
    private const float SafeTargetCommitOverrideCostYalms = 4.0f;
    private const float SafeTargetSwitchResetRadiusYalms = 1.0f;
    private const float AftermathOverrideL0MarginYalms = 0.85f;
    private const float DefaultMaxLongCastHorizonSec = 12.0f;
    private const float MinBaseHorizonForLongCastExpansionSec = 5.5f;
    private const float DetourRelaxTriggerDistYalms = 6.0f;
    private const float DetourRelaxMinSavingsYalms = 3.5f;
    private const float DetourRelaxMaxDistRatio = 0.65f;
    private const float DetourRelaxHardMinSlackYalms = 0.10f;
    private const float DetourRelaxHardMassiveSavingsYalms = 5.0f;
    private const float DetourRelaxHardMassiveDistRatio = 0.55f;
    private const float DetourRelaxMinRimClearanceYalms = 3.0f;
    private const float DetourRelaxRimRegressionToleranceYalms = 0.5f;

    private bool _hasLastEmergencyTarget;
    private Vector2 _lastEmergencyTarget;
    private float _lastEmergencySec;
    private float _lastEmergencySwitchSec;
    private bool _hasLastSafeTarget;
    private Vector2 _lastSafeTarget;
    private float _lastSafeTargetSec;
    private float _lastSafeSwitchSec;
    private SolveTier _lastSafeTier;
    private bool _lastSafeHadWait;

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
        _lastSafeHadWait = false;
        _hasLastEmergencyTarget = false;
        _lastEmergencyTarget = Vector2.Zero;
        _lastEmergencySec = 0f;
        _lastEmergencySwitchSec = 0f;
    }

    /// <summary>注入外部权威承诺目标，供同步/异步双核共享唯一目标迟滞源（含 Wait 与层级状态）。</summary>
    public void ApplyExternalCommitment(
        bool hasSafeTarget,
        Vector2 safeTargetXZ,
        float safeTargetSec,
        bool hasEmergencyTarget = false,
        Vector2 emergencyTargetXZ = default,
        float emergencyTargetSec = 0f,
        bool safeTargetHasWait = false,
        SolveTier safeTargetTier = SolveTier.None)
    {
        if (hasSafeTarget)
        {
            var tierChanged = safeTargetTier != SolveTier.None
                && _lastSafeTier != SolveTier.None
                && _lastSafeTier != safeTargetTier;
            var waitChanged = _hasLastSafeTarget && _lastSafeHadWait != safeTargetHasWait;
            var changed = !_hasLastSafeTarget
                || Vector2.Distance(_lastSafeTarget, safeTargetXZ) > SafeTargetSwitchResetRadiusYalms
                || tierChanged
                || waitChanged;
            _hasLastSafeTarget = true;
            _lastSafeTarget = safeTargetXZ;
            _lastSafeTargetSec = safeTargetSec;
            _lastSafeHadWait = safeTargetHasWait;
            if (safeTargetTier != SolveTier.None)
                _lastSafeTier = safeTargetTier;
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

    /// <summary>
    /// 计算本帧原地驻留感知有效视界：当存在命中玩家当前站位的确定性静态长读条危险（6s..MaxLongCastHorizonSec）
    /// 且允许长读条视界扩展时，动态扩展视界以避免 10s+ 覆盖半场/全场读条在前 3~4s 被误判为 L0Stay。
    /// </summary>
    internal static float ComputeEffectiveHorizonSec(
        SolverWorkspace ws,
        Vector2 playerPos,
        float nowSec,
        in SolverConfig cfg,
        bool allowLongCastExpansion)
    {
        var baseHorizon = MathF.Max(0.1f, cfg.L0HorizonSafeSec);
        if (!allowLongCastExpansion || baseHorizon < MinBaseHorizonForLongCastExpansionSec)
            return baseHorizon;

        var configuredMax = cfg.MaxLongCastHorizonSec > 0f ? cfg.MaxLongCastHorizonSec : DefaultMaxLongCastHorizonSec;
        var sippTimeCap = MathF.Max(baseHorizon, (63f * MathF.Max(0.1f, cfg.TimeStepSec)) - 0.5f);
        var maxHorizon = MathF.Min(MathF.Max(baseHorizon, configuredMax), sippTimeCap);
        if (maxHorizon <= baseHorizon + 1e-3f)
            return baseHorizon;

        var expanded = baseHorizon;
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (h.Certainty != HazardCertainty.DeterministicStatic
                || h.Kind == HazardKind.KnockbackPreImage
                || h.IsInvertedSafeZone
                || h.IsMovingOrRotating
                || h.DangerWeight <= 0f
                || h.EndSec <= nowSec)
            {
                continue;
            }

            var leadSec = h.StartSec - cfg.SnapshotCushionSec - nowSec;
            if (leadSec <= expanded || leadSec > maxHorizon)
                continue;

            var evalSec = MathF.Max(nowSec, h.StartSec);
            var sdf = h.SignedDistanceAt(playerPos, evalSec) - cfg.SafetyMarginYalms;
            if ((float.IsNaN(sdf) || sdf < 0f) && IsLargeOrDeepLongCastHazard(in h, sdf))
                expanded = MathF.Min(maxHorizon, MathF.Max(expanded, leadSec + 0.1f));
        }

        return expanded;
    }

    /// <summary>针对外部原语切片计算与求解器同口径的确定性长读条有效感知视界（零堆分配）。</summary>
    internal static float ComputeEffectiveHorizonSecForSpan(
        ReadOnlySpan<HazardPrimitive> hazards,
        Vector2 playerPos,
        float nowSec,
        float baseHorizonSec,
        float maxLongCastHorizonSec,
        float safetyMarginYalms,
        float snapshotCushionSec,
        in TraversalStateSnapshot traversalState)
    {
        var baseHorizon = MathF.Max(0.1f, baseHorizonSec);
        if (baseHorizon < MinBaseHorizonForLongCastExpansionSec)
            return baseHorizon;

        var maxHorizon = MathF.Max(baseHorizon, maxLongCastHorizonSec > 0f ? maxLongCastHorizonSec : DefaultMaxLongCastHorizonSec);
        if (maxHorizon <= baseHorizon + 1e-3f)
            return baseHorizon;

        var expanded = baseHorizon;
        for (var i = 0; i < hazards.Length; i++)
        {
            if (!TryFilterHazardForState(in hazards[i], nowSec, in traversalState, out var h))
                continue;
            if (h.Certainty != HazardCertainty.DeterministicStatic
                || h.Kind == HazardKind.KnockbackPreImage
                || h.IsInvertedSafeZone
                || h.IsMovingOrRotating
                || h.DangerWeight <= 0f
                || h.EndSec <= nowSec)
            {
                continue;
            }

            var leadSec = h.StartSec - snapshotCushionSec - nowSec;
            if (leadSec <= expanded || leadSec > maxHorizon)
                continue;

            var evalSec = MathF.Max(nowSec, h.StartSec);
            var sdf = h.SignedDistanceAt(playerPos, evalSec) - safetyMarginYalms;
            if ((float.IsNaN(sdf) || sdf < 0f) && IsLargeOrDeepLongCastHazard(in h, sdf))
                expanded = MathF.Min(maxHorizon, MathF.Max(expanded, leadSec + 0.1f));
        }

        return expanded;
    }

    // 仅对大尺度半场/全场 AoE 或已深陷其中（撤离深度 >= 12y）的静态长读条扩展视界，
    // 保留反转安全区与小半径普通技能默认的 6s 感知门槛，不提前干扰站位或法系节奏。
    private static bool IsLargeOrDeepLongCastHazard(in HazardPrimitive h, float signedDist)
    {
        if (float.IsFinite(signedDist) && signedDist <= -12f)
            return true;

        return h.Kind switch
        {
            HazardKind.Rect => h.Param1 >= 25f && h.Param2 >= 12f,
            HazardKind.Cone => h.Param1 >= 25f && h.Param2 >= 0.7f,
            HazardKind.Circle => h.Param1 >= 18f,
            HazardKind.Donut => h.Param2 >= 25f,
            HazardKind.Cross => h.Param1 >= 25f && h.Param2 >= 8f,
            HazardKind.Polygon => h.Param1 >= 20f,
            _ => false
        };
    }

    private readonly struct StochasticSummary
    {
        public bool HasPrior { get; init; }
        public float MoveProb { get; init; }
        public float MoveDistanceP95Yalms { get; init; }
        public float MoveDemandCvarGcds { get; init; }
        public float StationDwellProb { get; init; }
        public float ExpectedInstantDemandMeanGcds { get; init; }
        /// <summary>参与随机需求计算的各分支有效区间的共同可证视界（毫秒；0 表示未知/无有效窗口，保守不得放行）。</summary>
        public int HorizonMs { get; init; }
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
                var hasPrimaryTrigger = res.Tier == SolveTier.Unavoidable
                    || abandonedHard || abandonedStation || abandonedAttackRange || abandonedCast || abandonedAnchor || tightDeadline;
                var needsRelax = hasPrimaryTrigger || IsExcessiveDetour(in res);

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
                    var midClean = midRes.Tier != SolveTier.Unavoidable
                        && !midAbandonedHard && !midAbandonedStation && !midAbandonedRange
                        && !midAbandonedCast && !midAbandonedAnchor && !midTight;
                    var midRescuesPrimary = hasPrimaryTrigger && midClean;
                    var midRescuesUnavoidable = res.Tier == SolveTier.Unavoidable && midRes.Tier != SolveTier.Unavoidable;
                    var midRescuesDetour = IsExcessiveDetour(in res)
                        && midRes.Tier != SolveTier.Unavoidable
                        && !RegressesIntoOuterRimSliver(in domain, res.TargetPoint, midRes.TargetPoint)
                        && !RegressesRelaxationTriggers(
                            abandonedHard, abandonedStation, abandonedAttackRange, abandonedCast, abandonedAnchor, tightDeadline,
                            midAbandonedHard, midAbandonedStation, midAbandonedRange, midAbandonedCast, midAbandonedAnchor, midTight)
                        && QualifiesForDetourSavings(
                            GetEffectiveMoveDistance(in res), GetEffectiveMoveDistance(in midRes),
                            DetourRelaxMinSavingsYalms, DetourRelaxMaxDistRatio);

                    if (midRescuesPrimary || midRescuesUnavoidable || midRescuesDetour)
                    {
                        res = midRes;
                        abandonedHard = midAbandonedHard;
                        abandonedStation = midAbandonedStation;
                        abandonedAttackRange = midAbandonedRange;
                        abandonedCast = midAbandonedCast;
                        abandonedAnchor = midAbandonedAnchor;
                        tightDeadline = midTight;
                        hasPrimaryTrigger = res.Tier == SolveTier.Unavoidable
                            || abandonedHard || abandonedStation || abandonedAttackRange || abandonedCast || abandonedAnchor || tightDeadline;
                        needsRelax = hasPrimaryTrigger || IsExcessiveDetour(in res);
                        if (needsRelax)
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
                        out var hardAbandonedCast, out var hardAbandonedAnchor, out var hardTight);
                    var hardRescuesDeadline = tightDeadline && hardRes.Tier != SolveTier.Unavoidable && !hardRes.MustInterruptCast && hardRes.SlackToDeadlineSec >= 0f;
                    var minStationRescueSlack = MathF.Min(0.25f, MathF.Max(0.15f, config.ArrivalDeadbandYalms * 0.75f));
                    var hardRescuesStationSafely = abandonedStation
                        && !hardAbandonedStation
                        && hardRes.TargetMinHazardSdf >= minStationRescueSlack;
                    var hardRescuesDps = (abandonedAttackRange && !hardAbandonedRange)
                        || (abandonedCast && !hardAbandonedCast)
                        || (abandonedAnchor && !hardAbandonedAnchor);
                    var currentDist = GetEffectiveMoveDistance(in res);
                    var hardDist = GetEffectiveMoveDistance(in hardRes);
                    var hardNoRegress = !RegressesRelaxationTriggers(
                        abandonedHard, abandonedStation, abandonedAttackRange, abandonedCast, abandonedAnchor, tightDeadline,
                        hardAbandonedHard, hardAbandonedStation, hardAbandonedRange, hardAbandonedCast, hardAbandonedAnchor, hardTight);
                    var hardQualifiesNormalDetour = hardRes.TargetMinHazardSdf >= DetourRelaxHardMinSlackYalms
                        && QualifiesForDetourSavings(currentDist, hardDist, DetourRelaxMinSavingsYalms, DetourRelaxMaxDistRatio);
                    var hardQualifiesMassiveDetour = hardRes.TargetMinHazardSdf >= 0f
                        && QualifiesForDetourSavings(currentDist, hardDist, DetourRelaxHardMassiveSavingsYalms, DetourRelaxHardMassiveDistRatio);
                    var hardRescuesDetour = IsExcessiveDetour(in res)
                        && hardRes.Tier != SolveTier.Unavoidable
                        && hardNoRegress
                        && !RegressesIntoOuterRimSliver(in domain, res.TargetPoint, hardRes.TargetPoint)
                        && (hardQualifiesNormalDetour || hardQualifiesMassiveDetour);

                    if (res.Tier == SolveTier.Unavoidable
                        || (hardRes.Tier != SolveTier.Unavoidable
                            && ((abandonedHard && !hardAbandonedHard)
                                || hardRescuesStationSafely
                                || hardRescuesDps
                                || hardRescuesDeadline
                                || hardRescuesDetour)))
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
                        var keepSurvivalSprintForOptionalAlly = !plannedMob.IsSurvivalMandatory
                            && plannedMob.EdgeKind == PlannedMobilityEdgeKind.Evade
                            && plannedMob.TargetEntityId != 0UL;
                        finalResult = finalResult with
                        {
                            Tier = rescuedFromUnavoidable ? SolveTier.L0Analytic : finalResult.Tier,
                            UrgencyTier = rescuedFromUnavoidable ? GuideUrgencyTier.Critical : finalResult.UrgencyTier,
                            WantSprint = keepSurvivalSprintForOptionalAlly && finalResult.WantSprint,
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
                var finalHasWait = finalResult.HasSippWait || finalResult.UsedAftermathCandidate;
                var safeTargetChanged = !_hasLastSafeTarget
                    || Vector2.Distance(_lastSafeTarget, finalResult.TargetPoint) > SafeTargetSwitchResetRadiusYalms
                    || (_lastSafeTier != SolveTier.None && _lastSafeTier != finalResult.Tier)
                    || _lastSafeHadWait != finalHasWait;
                _hasLastSafeTarget = true;
                _lastSafeTarget = finalResult.TargetPoint;
                _lastSafeTargetSec = nowSec;
                _lastSafeTier = finalResult.Tier;
                _lastSafeHadWait = finalHasWait;
                if (safeTargetChanged)
                    _lastSafeSwitchSec = nowSec;
            }
            else if (!finalResult.PlanNeedsMove)
            {
                _hasLastSafeTarget = false;
                _lastSafeTier = SolveTier.None;
                _lastSafeHadWait = false;
                _lastSafeSwitchSec = 0f;
            }
        }

        return finalResult;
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

    private bool TryBuildWave0RelaxedPass(
        SolverWorkspace ws,
        ReadOnlySpan<HazardPrimitive> rawHazards,
        ReadOnlySpan<HazardPrimitive> existingFutureHazards,
        float nowSec,
        float earliestThreatSec,
        float snapshotCushionSec,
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

        // 当玩家当前仅被较晚波次（Wave 1）命中，而更早结算的 Wave 0（如挡路横扫/大黑手）暂未命中当前位置时，
        // earliestThreatSec 落在 Wave 1 导致无任何后续波次可降级；仅当先发波次早于 Wave 1 快照至少
        // max(0.75s, snapshotCushionSec + 0.35s) 结束（确保等先发波次消散后仍有充足窗口应对 Wave 1，
        // 不把紧邻交错子波误当成独立可等待波次）时，才回退到该先发波次作为 Wave 0 基准。
        if (deferredCount == 0 && float.IsFinite(earliestThreatSec))
        {
            var minInterWaveGapSec = MathF.Max(0.75f, snapshotCushionSec + 0.35f);
            var earlierWaveStart = float.PositiveInfinity;
            for (var i = 0; i < ws.ActiveHazardCount; i++)
            {
                ref readonly var h = ref ws.Hazards[i];
                if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                    continue;
                if (h.EndSec > earliestThreatSec - minInterWaveGapSec)
                    continue;
                var s = MathF.Max(nowSec, h.StartSec);
                if (s + 0.5f < earliestThreatSec && s < earlierWaveStart)
                    earlierWaveStart = s;
            }

            if (float.IsFinite(earlierWaveStart))
            {
                wave0CutoffSec = earlierWaveStart + 0.5f;
                for (var i = 0; i < rawHazards.Length; i++)
                {
                    ref readonly var h = ref rawHazards[i];
                    if (h.EndSec <= nowSec || h.DangerWeight <= 0f)
                        continue;
                    if (h.StartSec > wave0CutoffSec)
                        deferredCount++;
                }
            }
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

            // 超出容量上限 64 时优先保留当前活跃/即发危险（<= nowSec + 2.0s），同档内按 DangerWeight 降序、StartSec 升序保留（MECH-034）。
            var worstIdx = 0;
            for (var j = 1; j < count; j++)
            {
                if (IsHigherEvictionPriority(in ws.Hazards[worstIdx], in ws.Hazards[j], nowSec))
                    worstIdx = j;
            }
            if (IsHigherEvictionPriority(in filtered, in ws.Hazards[worstIdx], nowSec))
            {
                ws.Hazards[worstIdx] = filtered;
            }
        }
        ws.ActiveHazardCount = count;
        return count;
    }

    private const float ImminentEvictionWindowSec = 2.0f;

    private static bool IsHigherEvictionPriority(in HazardPrimitive candidate, in HazardPrimitive existing, float nowSec)
    {
        // 活跃/即发危险优先于远期危险，防止远期或泛化头标在 >64 上限时挤掉脚下持续毒池。
        var candImminent = candidate.StartSec <= nowSec + ImminentEvictionWindowSec;
        var existImminent = existing.StartSec <= nowSec + ImminentEvictionWindowSec;
        if (candImminent != existImminent)
            return candImminent;

        if (candidate.DangerWeight != existing.DangerWeight)
            return candidate.DangerWeight > existing.DangerWeight;
        return candidate.StartSec < existing.StartSec;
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
        // Start returning immediately; being outside a learned deathwall is an active urgent threat
        // (interrupt casts / allow sprint), while crossing a non-lethal script boundary preserves sprint unless another threat/goal is timed.
        float? arenaReturnThreatSec = null;
        var outsideScriptArena = !domain.Arena.IsUnbounded && !domain.Arena.ContainsRawPoint(player.Position);
        var outsideLearnedDeathwall = !domain.LearnedDeathwall.IsUnbounded && !domain.LearnedDeathwall.ContainsRawPoint(player.Position);
        if (planNeedsMove && (outsideScriptArena || outsideLearnedDeathwall))
        {
            if (!outsideLearnedDeathwall)
                arenaReturnThreatSec = effectiveDeadlineSec;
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
            ? (planNeedsMove && pathLen >= 2.0f && arenaReturnThreatSec != float.PositiveInfinity)
            : ComputeWantSprint(planNeedsMove, pathLen, arenaReturnThreatSec ?? effectiveDeadlineSec, nowSec + waitReserveSec, speed, budgetSec, in config);

        var slideWin = ResolveSlideWindow(in config);
        var castWaitSec = player.IsCasting ? MathF.Max(0f, player.RemainingCastSec - slideWin) : 0f;
        // 并发紧迫离散死线（脚下限时 AoE / 紧迫硬目标 / 已学致死墙）不可被常驻顺劈的 PlannedInstant 覆写降级，
        // 必须保留正常 EmergencyBreak/MustInterruptCast 与生存疾跑判定；纯常驻顺劈或无紧迫有限死线时仍立即 PlannedInstant 撤离。
        var hasUrgentDiscreteDeadline = float.IsFinite(effectiveDeadlineSec)
            && (slackSec < 0f
                || wantSprint
                || (player.IsCasting && !player.SlidecastWindowActive && castWaitSec > slackSec)
                || outsideLearnedDeathwall);
        var isContinuousEscapeMove = !hasUrgentDiscreteDeadline
            && planNeedsMove
            && tier is SolveTier.L0Analytic or SolveTier.L2AnalyticRefined
            && IsInsideActiveContinuousAvoidance(ws, player.Position, nowSec, in config);
        var sCur = slackSec - castWaitSec;
        var stayedInStationAnchor = player.ValueZones.TryGetPrimarySelfAnchor(out var finalAnchor)
            && finalAnchor.Contains(target, DefaultStationStayToleranceYalms);

        bool needsMove;
        bool movePermittedNow;
        bool mustInterrupt;
        float timeUntilMove;
        CasterMovementRegime regime;
        byte slideSteps = 0;

        if (isContinuousEscapeMove)
        {
            // 常驻无快照规避危险（如非读条常驻顺劈）无离散 PONR 死线：L0/L2 已给出单调脱出路径时立即按普通 PlannedInstant 撤离并禁起新读条，
            // 不进 TurretHold / 滑步棘轮等待 / EmergencyBreak，也不触发 survival 疾跑。
            regime = CasterMovementRegime.PlannedInstant;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = false;
            timeUntilMove = 0f;
        }
        else if (!config.TurretModeEnabled)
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
        else if (slackSec < 0f || tier == SolveTier.Unavoidable)
        {
            // R3 EmergencyBreak：死线已不足或已无完全安全解，任何 HoldPolicyMode 都绝不能覆盖逃生。
            regime = CasterMovementRegime.EmergencyBreak;
            movePermittedNow = true;
            needsMove = true;
            mustInterrupt = player.IsCasting && !player.SlidecastWindowActive && (!float.IsFinite(slackSec) || slackSec < 0f || castWaitSec > slackSec);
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
            else if (CanDelayMoveForKnownNextCast(in player, planNeedsMove, slackSec, slideWin))
            {
                // 有限死线的 R2：已知下一发可信读条（可滑步动作才计信用）能放进纯驻留预算时改为延迟移动，
                // 先完成读条再走；即时移动策略、强制脱离、越界与当前读条来不及仍走上面的逃生/即时分支。
                // 旧字段 TimeUntilMandatoryMoveSec 只发布纯驻留（不含滑步信用），旧包不会因此获得额外位置锁许可。
                regime = CasterMovementRegime.TurretHold;
                movePermittedNow = false;
                needsMove = false;
                mustInterrupt = false;
                timeUntilMove = float.IsFinite(effectiveDeadlineSec)
                    ? MathF.Max(0f, slackSec)
                    : float.PositiveInfinity;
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
        else if (isContinuousEscapeMove && (!float.IsFinite(effectiveDeadlineSec) || slackSec > 1.5f))
        {
            urgencyTier = GuideUrgencyTier.Comfortable;
            urgency01 = 0.5f;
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
            ArenaReturnThreatSec = arenaReturnThreatSec,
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
            StochasticWindowHorizonMs = stochastic.HorizonMs,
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

    private static bool IsInsideActiveContinuousAvoidance(SolverWorkspace ws, Vector2 point, float nowSec, in SolverConfig config)
    {
        for (var i = 0; i < ws.ActiveHazardCount; i++)
        {
            ref readonly var h = ref ws.Hazards[i];
            if (!h.IsContinuousAvoidance || h.DangerWeight <= 0f || nowSec >= h.EndSec)
                continue;
            if (h.StartSec > nowSec + 1e-4f)
                continue;
            if (h.SignedDistanceAt(point, nowSec) - config.SafetyMarginYalms < 0f)
                return true;
        }
        return false;
    }

    // 有限死线的 R2 延迟判据：只有可信下一发读条（并由承诺声明可滑步时才计滑步信用）能放进纯驻留预算才允许等待。
    private static bool CanDelayMoveForKnownNextCast(
        in SolverPlayerState player,
        bool planNeedsMove,
        float slackSec,
        float slideWin)
    {
        if (!planNeedsMove || player.IsCasting)
            return false;
        if (!float.IsFinite(slackSec) || slackSec < 0f)
            return false;
        if (player.NextCastDurationSec is not { } nextCastSec || !(nextCastSec > 0f))
            return false;
        var credit = player.NextCastSlidecastEligible ? MathF.Max(0f, slideWin) : 0f;
        var requiredStill = MathF.Max(0f, nextCastSec - credit);
        return requiredStill <= slackSec;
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
