using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>混合几何求解器最终命中的求解层级。</summary>
public enum SolveTier : byte
{
    /// <summary>未执行或无效求解。</summary>
    None = 0,
    /// <summary>L0 原地安全驻留。</summary>
    L0Stay = 1,
    /// <summary>L0 解析直解。</summary>
    L0Analytic = 2,
    /// <summary>L1 粗栅格 SIPP 时空走廊。</summary>
    L1CoarseSipp = 3,
    /// <summary>L2 局部解析精修与切线拉直。</summary>
    L2AnalyticRefined = 4,
    /// <summary>无可行步行逃生解。</summary>
    Unavoidable = 5
}

/// <summary>3D 场景引导路径紧迫度分级。</summary>
public enum GuideUrgencyTier : byte
{
    /// <summary>当前安全，无需移动。</summary>
    None = 0,
    /// <summary>读条职业站桩或滑步等待期，仅静默预告路径。</summary>
    PreviewHold = 1,
    /// <summary>时间宽裕（宽裕秒数大于 1.5s）。</summary>
    Comfortable = 2,
    /// <summary>余量收紧（0.35s &lt; 宽裕秒数 &lt;= 1.5s）。</summary>
    Tightening = 3,
    /// <summary>临界紧急（0 &lt;= 宽裕秒数 &lt;= 0.35s）。</summary>
    Critical = 4,
    /// <summary>常规移速不足但疾跑可救回。</summary>
    SprintRequired = 5,
    /// <summary>步行与疾跑均无法规避。</summary>
    Unavoidable = 6
}

/// <summary>混合求解器静态配置参数。</summary>
public readonly struct SolverConfig
{
    /// <summary>默认配置。</summary>
    public static SolverConfig Default => new()
    {
        SafetyMarginYalms = 0.25f,
        ExtraSafetyClearanceYalms = 0f,
        SoftMarginYalms = 0.75f,
        DefaultPlayerSpeedYalmsPerSec = 6.0f,
        SprintSpeedYalmsPerSec = 7.8f,
        SnapshotCushionSec = 0.45f,
        L0HorizonSafeSec = 6.0f,
        MaxLongCastHorizonSec = 12.0f,
        L0MinDwellSec = 1.5f,
        TerminalDwellSec = 1.5f,
        CoarseResolutionYalms = 1.5f,
        TimeStepSec = 0.25f,
        ArrivalDeadbandYalms = 0.25f,
        MaxNarrowGapRetries = 2,
        MaxSippExpandedNodes = 2048,
        SlidecastWindowSec = 0.45f,
        MaxRatchetSteps = 4,
        TurretModeEnabled = false,
        HoldPolicyMode = TimelineTurretHoldMode.Default
    };

    /// <summary>读条职业炮台模式配置（启用 4 态读条门控与滑步棘轮）。</summary>
    public static SolverConfig CasterTurret => Default with
    {
        TurretModeEnabled = true,
        SlidecastWindowSec = 0.45f,
        MaxRatchetSteps = 4
    };

    /// <summary>硬安全裕度。</summary>
    public float SafetyMarginYalms { get; init; }
    /// <summary>在危险区边缘外额外保留的期望安全距离（yalms，空间紧张时自动渐进回退至硬安全裕度）。</summary>
    public float ExtraSafetyClearanceYalms { get; init; }
    /// <summary>贴边软安全裕度。</summary>
    public float SoftMarginYalms { get; init; }
    /// <summary>常速（yalms/s）。</summary>
    public float DefaultPlayerSpeedYalmsPerSec { get; init; }
    /// <summary>疾跑速度（yalms/s）。</summary>
    public float SprintSpeedYalmsPerSec { get; init; }
    /// <summary>快照缓冲时长（秒）。</summary>
    public float SnapshotCushionSec { get; init; }
    /// <summary>L0 原地驻留安全视野（秒）。</summary>
    public float L0HorizonSafeSec { get; init; }
    /// <summary>命中当前站位的确定性静态长读条危险动态扩展上限（秒；默认 12.0s）。</summary>
    public float MaxLongCastHorizonSec { get; init; }
    /// <summary>L0 直解落点最小驻留（秒）。</summary>
    public float L0MinDwellSec { get; init; }
    /// <summary>L1/L2 终点最小驻留（秒）。</summary>
    public float TerminalDwellSec { get; init; }
    /// <summary>粗栅格基础步长（yalms）。</summary>
    public float CoarseResolutionYalms { get; init; }
    /// <summary>时空位图单 bit 时间步长（秒）。</summary>
    public float TimeStepSec { get; init; }
    /// <summary>到达死区半径（yalms）。</summary>
    public float ArrivalDeadbandYalms { get; init; }
    /// <summary>窄缝验证失败最大重搜次数。</summary>
    public int MaxNarrowGapRetries { get; init; }
    /// <summary>单次 SIPP 最大展开节点上限。</summary>
    public int MaxSippExpandedNodes { get; init; }
    /// <summary>滑步窗口时长（秒，默认 0.45s）。</summary>
    public float SlidecastWindowSec { get; init; }
    /// <summary>最大滑步棘轮步数（默认 4）。</summary>
    public byte MaxRatchetSteps { get; init; }
    /// <summary>是否启用读条职业 4 态炮台门控模式。</summary>
    public bool TurretModeEnabled { get; init; }
    /// <summary>时间轴对读条职业站桩与移动的软引导策略（默认 Default，绝不覆盖 EmergencyBreak）。</summary>
    public TimelineTurretHoldMode HoldPolicyMode { get; init; }

    private readonly SolverTuningProfile _tuning;
    private readonly bool _hasTuning;

    /// <summary>求解器全链路可调参数档案（未显式设置时回退 <see cref="SolverTuningProfile.Default"/>）。</summary>
    public SolverTuningProfile Tuning
    {
        get => _hasTuning ? _tuning : SolverTuningProfile.Default;
        init
        {
            _tuning = value;
            _hasTuning = true;
        }
    }

    /// <summary>安全读取有效调优档案（零堆分配，兼容 default(SolverConfig) 与局部初始化）。</summary>
    internal SolverTuningProfile EffectiveTuning => _hasTuning ? _tuning : SolverTuningProfile.Default;
}

/// <summary>求解器输入的玩家瞬时状态。</summary>
public readonly struct SolverPlayerState
{
    /// <summary>当前世界坐标（X, Z）。</summary>
    public Vector2 Position { get; init; }
    /// <summary>有效移速。</summary>
    public float MoveSpeedYalmsPerSec { get; init; }
    /// <summary>是否正在读条。</summary>
    public bool IsCasting { get; init; }
    /// <summary>剩余读条秒数。</summary>
    public float RemainingCastSec { get; init; }
    /// <summary>是否处于滑步窗口。</summary>
    public bool SlidecastWindowActive { get; init; }
    /// <summary>是否已真实观测到防击退免疫 Buff。</summary>
    public bool HasObservedAntiKnockbackImmunity { get; init; }
    /// <summary>防击退免疫剩余秒数。</summary>
    public float AntiKnockbackImmunityRemainingSec { get; init; }
    /// <summary>当前有效 GCD 时长（秒，默认 2.5s）。</summary>
    public float EffectiveGcdSec { get; init; }
    /// <summary>多槽并存空间价值区集合（统一表达自身驻留锚点、友方增益阵与软预站位引力）。</summary>
    public SpatialValueZoneSet ValueZones { get; init; }
    /// <summary>是否存在活跃自身驻留锚点。</summary>
    public bool HasActiveStationAnchor => ValueZones.TryGetPrimarySelfAnchor(out _);

    /// <summary>当前读条总时长（秒，0 表示未知或瞬发）。</summary>
    public float CurrentCastTotalSec { get; init; }
    /// <summary>下一步计划动作的读条时长（秒，null 表示未知，0 表示瞬发）。</summary>
    public float? NextCastDurationSec { get; init; }
    /// <summary>下一步计划读条是否确认可滑步（仅此类动作允许把滑步信用计入纯驻留判定）。</summary>
    public bool NextCastSlidecastEligible { get; init; }
    /// <summary>下一发硬读条前的刹停冲刷余量（秒，0 表示采用默认 0.06s）。</summary>
    public float StopFlushMarginSec { get; init; }
    /// <summary>非平面遍历状态、所在岛屿、高度及特殊技能快照。</summary>
    public TraversalStateSnapshot TraversalState { get; init; }

    /// <summary>快速构造静止玩家状态。</summary>
    public static SolverPlayerState Standing(Vector2 position, float moveSpeedYalmsPerSec = 6.0f) =>
        new() { Position = position, MoveSpeedYalmsPerSec = moveSpeedYalmsPerSec, EffectiveGcdSec = 2.5f };
}

/// <summary>混合几何求解器单帧输出。</summary>
public readonly struct SolverResult
{
    /// <summary>当前帧是否允许/要求物理移动。</summary>
    public bool NeedsMove { get; init; }
    /// <summary>几何规划层是否需要位移（不受读条门控抑制）。</summary>
    public bool PlanNeedsMove { get; init; }
    /// <summary>当前帧是否允许立即开始物理移动。</summary>
    public bool MovePermittedNow { get; init; }
    /// <summary>读条职业 4 态机动控制档位。</summary>
    public CasterMovementRegime Regime { get; init; }
    /// <summary>已规划的滑步棘轮步数（0 / 1 / 2）。</summary>
    public byte SlidecastStepsPlanned { get; init; }
    /// <summary>距快照死线的宽裕秒数（扣除路程与快照缓冲；无威胁为正无穷）。</summary>
    public float SlackToDeadlineSec { get; init; }
    /// <summary>最早威胁或强制目标的绝对死线时刻（秒；无威胁为正无穷）。</summary>
    public float EarliestThreatSec { get; init; }
    /// <summary>Threat or goal deadline before an arena return forced immediate movement. Null for other moves.</summary>
    public float? ArenaReturnThreatSec { get; init; }
    /// <summary>规划折线总路径长度（yalms）。</summary>
    public float PathLengthYalms { get; init; }
    /// <summary>预计按当前移速完成折线路径的耗时（秒）。</summary>
    public float EstimatedTravelSec { get; init; }
    /// <summary>3D 场景引导路径紧迫度分级。</summary>
    public GuideUrgencyTier UrgencyTier { get; init; }
    /// <summary>归一化紧迫度 [0..1]（0 = 充裕/安全，1 = 临界/需疾跑/不可规避）。</summary>
    public float Urgency01 { get; init; }
    /// <summary>完成目标所需的水平移动距离（yalms）。</summary>
    public float RequiredMoveDistanceYalms { get; init; }
    /// <summary>目标点是否保持在活跃自身驻留锚点圆盘内。</summary>
    public bool StayedInStationAnchor { get; init; }
    /// <summary>是否存在有效随机分支先验。</summary>
    public bool HasStochasticPrior { get; init; }
    /// <summary>未来随机窗强制走位概率。</summary>
    public float StochasticMoveProb { get; init; }
    /// <summary>未来随机窗 P95 强制位移距离（yalms）。</summary>
    public float StochasticMoveDistanceP95Yalms { get; init; }
    /// <summary>未来随机窗 CVaR-20% 瞬发 GCD 当量需求。</summary>
    public float StochasticMoveDemandCvarGcds { get; init; }
    /// <summary>此刻落下驻留锚点 20s 驻留概率估算。</summary>
    public float StochasticStationDwellProb { get; init; }
    /// <summary>未来随机窗均值瞬发 GCD 当量需求。</summary>
    public float ExpectedInstantDemandMeanGcds { get; init; }
    /// <summary>
    /// 随机先验的共同可证视界（毫秒）：参与随机需求计算的各分支有效区间的交集；0 表示未知/无有效窗口，
    /// 读取方不得当作零覆盖或无限覆盖，也不得据此放宽保守约束。
    /// </summary>
    public int StochasticWindowHorizonMs { get; init; }
    /// <summary>最终目标安全点。</summary>
    public Vector2 TargetPoint { get; init; }
    /// <summary>第一步航点。</summary>
    public Vector2 NextWaypoint { get; init; }
    /// <summary>精修航点总数。</summary>
    public int WaypointCount { get; init; }
    /// <summary>是否包含原地等待。</summary>
    public bool HasSippWait { get; init; }
    /// <summary>等待点坐标。</summary>
    public Vector2 WaitPoint { get; init; }
    /// <summary>等待时长（秒）。</summary>
    public float WaitDurationSec { get; init; }
    /// <summary>距必须移动的宽裕秒数。</summary>
    public float TimeUntilMandatoryMoveSec { get; init; }
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir { get; init; }
    /// <summary>是否必须打断当前读条。</summary>
    public bool MustInterruptCast { get; init; }
    /// <summary>是否建议防击退。</summary>
    public bool WantAntiKnockback { get; init; }
    /// <summary>是否建议疾跑。</summary>
    public bool WantSprint { get; init; }
    /// <summary>命中层级。</summary>
    public SolveTier Tier { get; init; }
    /// <summary>目标点最小危险 SDF。</summary>
    public float TargetMinHazardSdf { get; init; }
    /// <summary>评估候选点数。</summary>
    public int EvaluatedCandidates { get; init; }
    /// <summary>展开 SIPP 节点数。</summary>
    public int ExpandedSippNodes { get; init; }
    /// <summary>窄缝重搜次数。</summary>
    public int NarrowGapRetries { get; init; }
    /// <summary>耗时（微秒）。</summary>
    public long ElapsedMicroseconds { get; init; }
    /// <summary>是否采用了「火中取栗（等待旧威胁结算后跨入）」时空候选解。</summary>
    public bool UsedAftermathCandidate { get; init; }
    /// <summary>目标点对应的 Stage +1/+2 前瞻 Cost-to-Go 估计值（yalms 等效）。</summary>
    public float Stage1CostToGoYalms { get; init; }
    /// <summary>目标点满足的硬约束条数。</summary>
    public int SatisfiedHardConstraintCount { get; init; }
    /// <summary>参与求解的硬约束总条数。</summary>
    public int TotalHardConstraintCount { get; init; }
    /// <summary>目标点对应的连续战斗输出价值代价（未启用时为 0）。</summary>
    public float CombatValueCost { get; init; }
    /// <summary>规划器选出的离散位移边动作（Evade / ReEngage / AnchorReturn；无建议时 <see cref="PlannedMobilityAction.HasAction"/> 为 false）。</summary>
    public PlannedMobilityAction PlannedMobility { get; init; }
}
