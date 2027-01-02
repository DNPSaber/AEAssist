namespace AEAssist4.Mechanics;

/// <summary>
/// 混合避险求解器 L0 解析直解、多波前瞻、绕行放宽、最小极大与随机先验可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct L0Tuning
{
    /// <summary>默认 L0 参数（与历史硬编码常量严格一致）。</summary>
    public static L0Tuning Default => new()
    {
        OuterRimAvoidanceDistanceYalms = 5.0f,
        OuterRimAvoidanceWeight = 1.5f,
        GeneralOuterRimAvoidanceDistanceYalms = 3.0f,
        GeneralOuterRimAvoidanceWeight = 0.6f,
        OuterRimGoalSuppressMarginYalms = 5.5f,
        DefaultStationRadiusYalms = 2.85f,
        DefaultStationStayToleranceYalms = 0.02f,
        DefaultStationCliffPenalty = 50.0f,
        SlidecastBudgetPenalty = 15.0f,
        BeyondRatchetPenalty = 6.0f,
        UnsafeMoveThresholdYalms = 0.05f,
        MinimaxWorstCaseAlpha = 0.65f,
        MinimaxMovePenaltyWeight = 0.05f,
        MinimaxTieBreakRawDistWeight = 0.01f,
        StochasticCvarTailMass = 0.20f,
        StochasticDistanceP95Quantile = 0.95f,
        MaxL0Candidates = 128,
        MaxAftermathCandidates = 24,
        TopKLookaheadBudget = 20,
        MaxBranchCandidates = 32,
        AftermathOverrideL0MarginYalms = 0.85f,
        AftermathMaxWaitSec = 2.2f,
        AftermathClearanceBufferSec = 0.08f,
        WaitTimeCostWeight = 0.15f,
        StageTransitionOverheadYalms = 0.75f,
        Stage2Discount = 0.55f,
        LookaheadWindowSec = 8.5f,
        WaveClusterSpanSec = 1.35f,
        DefaultStage1CostToGoWeight = 0.85f,
        DefaultMaxLongCastHorizonSec = 12.0f,
        MinBaseHorizonForLongCastExpansionSec = 5.5f,
        DetourRelaxTriggerDistYalms = 6.0f,
        DetourRelaxMinSavingsYalms = 3.5f,
        DetourRelaxMaxDistRatio = 0.65f,
        DetourRelaxHardMinSlackYalms = 0.10f,
        DetourRelaxHardMassiveSavingsYalms = 5.0f,
        DetourRelaxHardMassiveDistRatio = 0.55f,
        DetourRelaxMinRimClearanceYalms = 3.0f,
        DetourRelaxRimRegressionToleranceYalms = 0.5f,
        ImminentEvictionWindowSec = 2.0f,
        ClearThreshold = -0.01f,
        KnockbackRingCount = 8,
        CircleExitRayCount = 4,
        CircleExitBoundarySlackYalms = 0.02f,
    };

    /// <summary>炮台职业场边回避起始距离（yalms）。</summary>
    public float OuterRimAvoidanceDistanceYalms { get; init; }
    /// <summary>炮台职业场边回避权重。</summary>
    public float OuterRimAvoidanceWeight { get; init; }
    /// <summary>非炮台职业温和场边回避起始距离（yalms）。</summary>
    public float GeneralOuterRimAvoidanceDistanceYalms { get; init; }
    /// <summary>非炮台职业温和场边回避权重。</summary>
    public float GeneralOuterRimAvoidanceWeight { get; init; }
    /// <summary>外圈目标抑制边缘惩罚的场地边界距阈值（yalms）。</summary>
    public float OuterRimGoalSuppressMarginYalms { get; init; }
    /// <summary>默认驻留锚点半径（yalms）。</summary>
    public float DefaultStationRadiusYalms { get; init; }
    /// <summary>默认驻留锚点边缘判定容差（yalms）。</summary>
    public float DefaultStationStayToleranceYalms { get; init; }
    /// <summary>离开自身驻留锚点的默认悬崖惩罚。</summary>
    public float DefaultStationCliffPenalty { get; init; }
    /// <summary>超出单步滑步预算的惩罚。</summary>
    public float SlidecastBudgetPenalty { get; init; }
    /// <summary>超出最大棘轮滑步预算的惩罚。</summary>
    public float BeyondRatchetPenalty { get; init; }
    /// <summary>处于不安全状态时的最小移动触发阈值（yalms）。</summary>
    public float UnsafeMoveThresholdYalms { get; init; }
    /// <summary>多分支最小极大最坏情形权重系数。</summary>
    public float MinimaxWorstCaseAlpha { get; init; }
    /// <summary>多分支最小极大位移惩罚权重。</summary>
    public float MinimaxMovePenaltyWeight { get; init; }
    /// <summary>多分支最小极大原始距离平局破缺权重。</summary>
    public float MinimaxTieBreakRawDistWeight { get; init; }
    /// <summary>随机先验 CVaR 尾部质量占比。</summary>
    public float StochasticCvarTailMass { get; init; }
    /// <summary>随机先验强制位移距离高分位点。</summary>
    public float StochasticDistanceP95Quantile { get; init; }
    /// <summary>L0 解析候选上限（运行时钳制于预分配栈容量 128）。</summary>
    public int MaxL0Candidates { get; init; }
    /// <summary>Aftermath 余波候选上限（运行时钳制于预分配栈容量 24）。</summary>
    public int MaxAftermathCandidates { get; init; }
    /// <summary>L0 候选 Top-K 前瞻评估预算（运行时钳制于预分配栈容量 20）。</summary>
    public int TopKLookaheadBudget { get; init; }
    /// <summary>多分支候选上限（运行时钳制于预分配栈容量 32）。</summary>
    public int MaxBranchCandidates { get; init; }
    /// <summary>已承诺等待方案时覆盖 L0 即时解的对称优待余量（yalms）。</summary>
    public float AftermathOverrideL0MarginYalms { get; init; }
    /// <summary>火中取栗（Aftermath）允许的最大等待结算窗口（秒）。</summary>
    public float AftermathMaxWaitSec { get; init; }
    /// <summary>等待旧威胁结算后的最小安全净空缓冲（秒）。</summary>
    public float AftermathClearanceBufferSec { get; init; }
    /// <summary>等待时间在统一代价中的平局权重。</summary>
    public float WaitTimeCostWeight { get; init; }
    /// <summary>Stage +1 二次起跑切换的基础惩罚（yalms）。</summary>
    public float StageTransitionOverheadYalms { get; init; }
    /// <summary>Stage +2 在 2-step Cost-to-Go 中的折扣因子。</summary>
    public float Stage2Discount { get; init; }
    /// <summary>Stage +1/+2 前瞻最大时间窗（秒）。</summary>
    public float LookaheadWindowSec { get; init; }
    /// <summary>同波次聚类宽容时间窗（秒）。</summary>
    public float WaveClusterSpanSec { get; init; }
    /// <summary>默认 Stage +1 Cost-to-Go 权重。</summary>
    public float DefaultStage1CostToGoWeight { get; init; }
    /// <summary>确定性长读条动态扩展视界默认值（秒）。</summary>
    public float DefaultMaxLongCastHorizonSec { get; init; }
    /// <summary>允许触发长读条视界扩展的最小基础视界（秒）。</summary>
    public float MinBaseHorizonForLongCastExpansionSec { get; init; }
    /// <summary>触发额外安全余量绕行放宽的距离阈值（yalms）。</summary>
    public float DetourRelaxTriggerDistYalms { get; init; }
    /// <summary>常规绕行放宽要求的最少节省距离（yalms）。</summary>
    public float DetourRelaxMinSavingsYalms { get; init; }
    /// <summary>常规绕行放宽允许的最大距离比。</summary>
    public float DetourRelaxMaxDistRatio { get; init; }
    /// <summary>硬边距常规绕行放宽要求的最少安全净余量（yalms）。</summary>
    public float DetourRelaxHardMinSlackYalms { get; init; }
    /// <summary>硬边距大幅绕行放宽要求的最少节省距离（yalms）。</summary>
    public float DetourRelaxHardMassiveSavingsYalms { get; init; }
    /// <summary>硬边距大幅绕行放宽允许的最大距离比。</summary>
    public float DetourRelaxHardMassiveDistRatio { get; init; }
    /// <summary>绕行放宽判定外圈窄带退化的最小边界净空（yalms）。</summary>
    public float DetourRelaxMinRimClearanceYalms { get; init; }
    /// <summary>绕行放宽允许的场边距离回退容差（yalms）。</summary>
    public float DetourRelaxRimRegressionToleranceYalms { get; init; }
    /// <summary>危险容量满额驱逐时视作即发危险的前置窗口（秒）。</summary>
    public float ImminentEvictionWindowSec { get; init; }
    /// <summary>线段与未来波次净空判定阈值（yalms）。</summary>
    public float ClearThreshold { get; init; }
    /// <summary>径向击退采样环方位角数量。</summary>
    public int KnockbackRingCount { get; init; }
    /// <summary>圆形逃生受阻时的备用射线数量（运行时钳制于预分配栈容量 4）。</summary>
    public int CircleExitRayCount { get; init; }
    /// <summary>圆形出口与场地边界求交时的内缩容差（yalms）。</summary>
    public float CircleExitBoundarySlackYalms { get; init; }
}

/// <summary>
/// L1 粗栅格 SIPP 时空规划器可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct SippTuning
{
    /// <summary>默认 SIPP 参数（与历史硬编码常量严格一致）。</summary>
    public static SippTuning Default => new()
    {
        TimeBitCount = 64,
        SearchPaddingYalms = 18.0f,
        OutsideArenaInclusionMaxDistYalms = 30.0f,
        GridMinPaddingScale = 1.5f,
        ResolutionBumpStepYalms = 0.25f,
        MinResolutionYalms = 1.0f,
        MinTimeStepSec = 0.1f,
    };

    /// <summary>时空位图 bit 宽度（与 ulong SafeTimeMask 对齐，固定 64）。</summary>
    public int TimeBitCount { get; init; }
    /// <summary>搜索包围盒外扩半径（yalms）。</summary>
    public float SearchPaddingYalms { get; init; }
    /// <summary>玩家位于场外时纳入搜索包围盒的最大距边距离（yalms）。</summary>
    public float OutsideArenaInclusionMaxDistYalms { get; init; }
    /// <summary>粗栅格最小外扩比例（乘以网格分辨率）。</summary>
    public float GridMinPaddingScale { get; init; }
    /// <summary>单元格总数超上限时每次提升分辨率的步长（yalms）。</summary>
    public float ResolutionBumpStepYalms { get; init; }
    /// <summary>粗栅格分辨率下限（yalms）。</summary>
    public float MinResolutionYalms { get; init; }
    /// <summary>时间离散步长下限（秒）。</summary>
    public float MinTimeStepSec { get; init; }
}

/// <summary>
/// L2 局部连续解析精修器可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct RefinerTuning
{
    /// <summary>默认精修参数（与历史硬编码常量严格一致）。</summary>
    public static RefinerTuning Default => new()
    {
        RefineStepYalms = 0.25f,
        RefineMaxIterations = 6,
        RefineStepDecayPerIter = 0.1f,
        ConcaveCornerExtraMarginYalms = 0.30f,
        TightCombatPushMarginYalms = 0.08f,
        DefaultPushMarginExtraYalms = 0.05f,
        TightCombatMinAcceptSdf = 0.05f,
    };

    /// <summary>梯度精修初始步长（yalms）。</summary>
    public float RefineStepYalms { get; init; }
    /// <summary>梯度精修最大迭代轮数。</summary>
    public int RefineMaxIterations { get; init; }
    /// <summary>每轮迭代的步长线性衰减系数。</summary>
    public float RefineStepDecayPerIter { get; init; }
    /// <summary>内凹边界中继格弧弦外推余量（yalms）。</summary>
    public float ConcaveCornerExtraMarginYalms { get; init; }
    /// <summary>紧凑战斗输出模式下推离安全边缘的附加余量（yalms）。</summary>
    public float TightCombatPushMarginYalms { get; init; }
    /// <summary>非紧凑模式下推离死区外的附加余量（yalms）。</summary>
    public float DefaultPushMarginExtraYalms { get; init; }
    /// <summary>紧凑战斗输出模式下接受梯度移动的最小 SDF（yalms）。</summary>
    public float TightCombatMinAcceptSdf { get; init; }
}

/// <summary>
/// 安全目标与应急目标跨帧迟滞防抖可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct HysteresisTuning
{
    /// <summary>默认迟滞参数（与历史硬编码常量严格一致）。</summary>
    public static HysteresisTuning Default => new()
    {
        EmergencyHysteresisMarginYalms = 1.25f,
        EmergencyLargeJumpDistanceYalms = 6.0f,
        EmergencyLargeJumpMarginYalms = 2.50f,
        EmergencyMinCommitSec = 0.45f,
        EmergencyHysteresisWindowSec = 1.25f,
        EmergencyKeepCommittedMaxLossSdf = 0.50f,
        SafeTargetHysteresisBonusYalms = 0.90f,
        SafeTargetHysteresisMatchRadiusYalms = 0.75f,
        SafeTargetHysteresisFadeRadiusYalms = 3.0f,
        SafeTargetHysteresisDirBonusYalms = 0.45f,
        SafeTargetHysteresisReversalPenaltyYalms = 1.25f,
        SafeTargetHysteresisWindowSec = 1.5f,
        SafeTargetMinCommitSec = 0.45f,
        SafeTargetLargeJumpDistanceYalms = 3.5f,
        SafeTargetLargeJumpMarginYalms = 2.0f,
        SafeTargetCrossTierMarginYalms = 1.6f,
        SafeTargetWaitOverrideNonWaitMarginYalms = 2.8f,
        SafeTargetImminentWaitBlockSec = 1.6f,
        SafeTargetCommitOverrideCostYalms = 4.0f,
        SafeTargetSwitchResetRadiusYalms = 1.0f,
        SafeTargetFutureCostImproveYalms = 0.50f,
        SafeTargetFutureOverrideMarginYalms = 0.05f,
    };

    /// <summary>应急目标近端切换所需的 SDF 优势阈值（yalms）。</summary>
    public float EmergencyHysteresisMarginYalms { get; init; }
    /// <summary>判定为应急大跳的切换距离阈值（yalms）。</summary>
    public float EmergencyLargeJumpDistanceYalms { get; init; }
    /// <summary>应急大跳所需的 SDF 优势阈值（yalms）。</summary>
    public float EmergencyLargeJumpMarginYalms { get; init; }
    /// <summary>应急目标最小承诺保持时长（秒）。</summary>
    public float EmergencyMinCommitSec { get; init; }
    /// <summary>应急目标迟滞生效时间窗（秒）。</summary>
    public float EmergencyHysteresisWindowSec { get; init; }
    /// <summary>保留旧应急目标时允许的最大 SDF 劣化量（yalms）。</summary>
    public float EmergencyKeepCommittedMaxLossSdf { get; init; }
    /// <summary>安全目标命中旧目标半径内的最大迟滞奖励（yalms）。</summary>
    public float SafeTargetHysteresisBonusYalms { get; init; }
    /// <summary>安全目标完全匹配旧目标的半径（yalms）。</summary>
    public float SafeTargetHysteresisMatchRadiusYalms { get; init; }
    /// <summary>安全目标迟滞奖励线性衰减至零的半径（yalms）。</summary>
    public float SafeTargetHysteresisFadeRadiusYalms { get; init; }
    /// <summary>安全目标同向移动额外奖励（yalms）。</summary>
    public float SafeTargetHysteresisDirBonusYalms { get; init; }
    /// <summary>安全目标反向折返惩罚（yalms）。</summary>
    public float SafeTargetHysteresisReversalPenaltyYalms { get; init; }
    /// <summary>安全目标迟滞生效时间窗（秒）。</summary>
    public float SafeTargetHysteresisWindowSec { get; init; }
    /// <summary>安全目标最小承诺保持时长（秒）。</summary>
    public float SafeTargetMinCommitSec { get; init; }
    /// <summary>判定为安全目标大跳的切换距离阈值（yalms）。</summary>
    public float SafeTargetLargeJumpDistanceYalms { get; init; }
    /// <summary>安全目标大跳所需的代价优势阈值（yalms）。</summary>
    public float SafeTargetLargeJumpMarginYalms { get; init; }
    /// <summary>跨求解层（L0↔L2）切换所需的代价优势阈值（yalms）。</summary>
    public float SafeTargetCrossTierMarginYalms { get; init; }
    /// <summary>等待方案抢占即时逃生方案所需的代价优势阈值（yalms）。</summary>
    public float SafeTargetWaitOverrideNonWaitMarginYalms { get; init; }
    /// <summary>紧迫快照死线内禁止等待方案打断即时逃生的窗口（秒）。</summary>
    public float SafeTargetImminentWaitBlockSec { get; init; }
    /// <summary>最小承诺窗内允许覆盖旧目标的代价优势阈值（yalms）。</summary>
    public float SafeTargetCommitOverrideCostYalms { get; init; }
    /// <summary>重置承诺计时器的目标偏移半径（yalms）。</summary>
    public float SafeTargetSwitchResetRadiusYalms { get; init; }
    /// <summary>解除跨层/承诺窗高阈值所需的 Stage +1 前瞻代价改善量（yalms）。</summary>
    public float SafeTargetFutureCostImproveYalms { get; init; }
    /// <summary>前瞻显著改善时的最小切换代价优势（yalms）。</summary>
    public float SafeTargetFutureOverrideMarginYalms { get; init; }
}

/// <summary>
/// 读条职业炮台模式与刹停冲刷可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct TurretTuning
{
    /// <summary>默认炮台参数（与历史硬编码常量严格一致）。</summary>
    public static TurretTuning Default => new()
    {
        DefaultStopFlushMarginSec = 0.060f,
        MinStopFlushMarginSec = 0.035f,
        MaxStopFlushMarginSec = 0.100f,
        PreferStaySoftSlackBonusSec = 0.25f,
    };

    /// <summary>默认刹停冲刷余量（秒）。</summary>
    public float DefaultStopFlushMarginSec { get; init; }
    /// <summary>刹停冲刷余量下限（秒）。</summary>
    public float MinStopFlushMarginSec { get; init; }
    /// <summary>刹停冲刷余量上限（秒）。</summary>
    public float MaxStopFlushMarginSec { get; init; }
    /// <summary>PreferStay 软策略下给予的站桩宽裕加成（秒）。</summary>
    public float PreferStaySoftSlackBonusSec { get; init; }
}

/// <summary>
/// 离散位移边（Evade / ReEngage / AnchorReturn）规划器可调参数（只读值类型，零堆分配）。
/// </summary>
public readonly struct MobilityTuning
{
    /// <summary>默认离散位移参数（与历史硬编码常量严格一致）。</summary>
    public static MobilityTuning Default => new()
    {
        DefaultAnimationLockSec = 0.60f,
        AnimationLockCostRateYalms = 1.5f,
        EvadeMinImprovementYalms = 1.5f,
        EvadeMinWalkDistanceYalms = 6.0f,
        EvadeTargetAllyMinWalkDistanceYalms = 8.0f,
        EvadeMinDisplacementYalms = 5.0f,
        EvadeMinSavedWalkYalms = 4.5f,
        SurvivalMobilityMinWalkYalms = 1.5f,
        EvadeFixedDashMinWalkYalms = 6.0f,
        ReEngageMinSavedWalkYalms = 2.5f,
        ReEngageFixedDashMinSavedWalkYalms = 4.5f,
        ReEngageFixedDashInnerMarginYalms = 0.5f,
        ReEngageMinNetBenefitYalms = 1.0f,
        ReEngageGcdBonusYalms = 6.0f,
        DelayedReEngageMaxWaitSec = 3.0f,
        MaxOptionCandidates = 24,
        ClearThreshold = -0.01f,
    };

    /// <summary>默认技能动作僵直时长（秒）。</summary>
    public float DefaultAnimationLockSec { get; init; }
    /// <summary>动作僵直折算的等效距离惩罚速率（yalms/s）。</summary>
    public float AnimationLockCostRateYalms { get; init; }
    /// <summary>躲避边相对纯步行所需的最小净收益改善（yalms）。</summary>
    public float EvadeMinImprovementYalms { get; init; }
    /// <summary>常规躲避边触发所需的最小步行距离（yalms）。</summary>
    public float EvadeMinWalkDistanceYalms { get; init; }
    /// <summary>指向队友躲避边触发所需的最小步行距离（yalms）。</summary>
    public float EvadeTargetAllyMinWalkDistanceYalms { get; init; }
    /// <summary>躲避边要求的最小有效位移距离（yalms）。</summary>
    public float EvadeMinDisplacementYalms { get; init; }
    /// <summary>躲避边要求节省的最少步行距离（yalms）。</summary>
    public float EvadeMinSavedWalkYalms { get; init; }
    /// <summary>升级为生存必选位移的最小步行逃生距离（yalms）。</summary>
    public float SurvivalMobilityMinWalkYalms { get; init; }
    /// <summary>定长冲刺躲避边触发所需的最小步行距离（yalms）。</summary>
    public float EvadeFixedDashMinWalkYalms { get; init; }
    /// <summary>返场突进边要求节省的最少步行距离（yalms）。</summary>
    public float ReEngageMinSavedWalkYalms { get; init; }
    /// <summary>定长返场突进边要求节省的最少步行距离（yalms）。</summary>
    public float ReEngageFixedDashMinSavedWalkYalms { get; init; }
    /// <summary>定长返场突进落点内缩安全余量（yalms）。</summary>
    public float ReEngageFixedDashInnerMarginYalms { get; init; }
    /// <summary>返场突进边所需的最小净收益（yalms）。</summary>
    public float ReEngageMinNetBenefitYalms { get; init; }
    /// <summary>返场突进挽回完整 GCD 时的等效奖励（yalms）。</summary>
    public float ReEngageGcdBonusYalms { get; init; }
    /// <summary>延迟返场突进允许的最大等待时间（秒）。</summary>
    public float DelayedReEngageMaxWaitSec { get; init; }
    /// <summary>离散位移候选评估上限（运行时钳制于预分配栈容量 24）。</summary>
    public int MaxOptionCandidates { get; init; }
    /// <summary>未来波次位移线段净空判定阈值（yalms）。</summary>
    public float ClearThreshold { get; init; }
}

/// <summary>
/// 混合避险求解器全链路可调参数总档案（不可变只读值类型，零堆分配）。
/// </summary>
public readonly struct SolverTuningProfile
{
    /// <summary>默认调优档案（逐项精确匹配历史求解器常量，零行为漂移）。</summary>
    public static SolverTuningProfile Default => new()
    {
        L0 = L0Tuning.Default,
        Sipp = SippTuning.Default,
        Refiner = RefinerTuning.Default,
        Hysteresis = HysteresisTuning.Default,
        Turret = TurretTuning.Default,
        Mobility = MobilityTuning.Default,
    };

    /// <summary>L0 解析直解、多波前瞻与绕行放宽参数。</summary>
    public L0Tuning L0 { get; init; }
    /// <summary>L1 粗栅格 SIPP 规划器参数。</summary>
    public SippTuning Sipp { get; init; }
    /// <summary>L2 连续解析精修器参数。</summary>
    public RefinerTuning Refiner { get; init; }
    /// <summary>跨帧安全/应急目标迟滞防抖参数。</summary>
    public HysteresisTuning Hysteresis { get; init; }
    /// <summary>读条炮台模式与刹停冲刷参数。</summary>
    public TurretTuning Turret { get; init; }
    /// <summary>离散位移边规划器参数。</summary>
    public MobilityTuning Mobility { get; init; }
}
