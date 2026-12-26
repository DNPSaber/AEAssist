using System.Numerics;
using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>后台战术求解触发优先级。</summary>
public enum ComputeTriggerPriority : byte
{
    /// <summary>P0 关键拓扑/危险边沿事件（仅在边沿触发抢占取消，禁止 60fps 重复抢占）。</summary>
    P0Critical = 0,
    /// <summary>P1 协同重排事件。</summary>
    P1Cooperative = 1,
    /// <summary>P2 稳态周期保鲜。</summary>
    P2Periodic = 2
}

/// <summary>轨迹段移动模式。</summary>
public enum TrajectoryMoveMode : byte
{
    /// <summary>常规跑动。</summary>
    Run = 0,
    /// <summary>原地等待。</summary>
    Wait = 1,
    /// <summary>急停驻留。</summary>
    Stop = 2,
    /// <summary>滑步微调。</summary>
    Slidecast = 3,
    /// <summary>强制移动锁向。</summary>
    ForcedMarch = 4,
    /// <summary>击退/吸引强制位移段。</summary>
    Knockback = 5,
    /// <summary>弹跳垫空中跃迁段。</summary>
    JumpPad = 6,
    /// <summary>传送门跨岛瞬移段。</summary>
    Portal = 7,
    /// <summary>场景物件/NPC 交互触发段。</summary>
    Interact = 8,
    /// <summary>副本特殊技能释放触发段。</summary>
    DutyAction = 9,
    /// <summary>走入状态区域（浮空/下沉/解除状态等）触发段。</summary>
    StateZone = 10
}

/// <summary>轨迹段语义与可视化标志位。</summary>
[Flags]
public enum TrajectorySegmentFlags : byte
{
    /// <summary>无特殊标记（常规当前执行段）。</summary>
    None = 0,
    /// <summary>后续前瞻预测段（3D 场景虚线渲染，不触发当前物理移动）。</summary>
    IsFutureLookahead = 1 << 0,
    /// <summary>读条职业待机预告段（仅视觉预览，不触发当前物理移动）。</summary>
    IsPreviewOnly = 1 << 1,
    /// <summary>无可行解时的应急逃生段。</summary>
    IsUnavoidableFallback = 1 << 2,
    /// <summary>本阶段终点段（绘制安全点圆环）。</summary>
    IsTerminalOfStage = 1 << 3,
    /// <summary>触发定向/径向弹跳垫前须锁定朝向。</summary>
    RequiresFacingLockForTrigger = 1 << 4,
    /// <summary>本段动作为主动解除/退出遍历状态（如落地取消浮空以规避对空技能）。</summary>
    IsStateDropAction = 1 << 5
}

/// <summary>非平面过渡动作的语义提示标签（供执行器与 3D/2D 场景引导渲染共用）。</summary>
public enum TraversalActionTag : byte
{
    /// <summary>无特殊过渡动作。</summary>
    None = 0,
    /// <summary>弹跳垫跃迁。</summary>
    Jump = 1,
    /// <summary>传送门跨岛。</summary>
    Portal = 2,
    /// <summary>交互场景物体或 NPC。</summary>
    Interact = 3,
    /// <summary>进入浮空状态。</summary>
    EnterLevitate = 4,
    /// <summary>退出/解除浮空状态。</summary>
    ExitLevitate = 5,
    /// <summary>进入潜伏/下沉状态。</summary>
    EnterSubmerge = 6,
    /// <summary>退出潜伏/下沉状态。</summary>
    ExitSubmerge = 7,
    /// <summary>通用副本特殊技能触发。</summary>
    DutyAction = 8
}

/// <summary>轨迹段携带的非平面过渡动作元数据（零分配纯值类型）。</summary>
public readonly struct TrajectoryActionMeta
{
    /// <summary>语义提示标签。</summary>
    public TraversalActionTag Tag { get; init; }
    /// <summary>对应交互物稳定 ID。</summary>
    public uint AffordanceId { get; init; }
    /// <summary>交互目标实体 ObjectId。</summary>
    public ulong TargetEntityId { get; init; }
    /// <summary>交互目标实体 DataId。</summary>
    public uint TargetDataId { get; init; }
    /// <summary>副本特殊技能 0-based 槽位（0 = 特殊技能 1，1 = 特殊技能 2）。</summary>
    public byte DutyActionSlot { get; init; }
    /// <summary>副本特殊技能 ActionId。</summary>
    public uint DutyActionId { get; init; }
    /// <summary>起点平台岛屿 ID。</summary>
    public byte FromIslandId { get; init; }
    /// <summary>终点平台岛屿 ID。</summary>
    public byte ToIslandId { get; init; }
    /// <summary>动作完成后的期望遍历状态位掩码。</summary>
    public TraversalStateMask ExpectedStateAfter { get; init; }
    /// <summary>动作对遍历状态执行的操作类型。</summary>
    public AffordanceStateOp StateOp { get; init; }
    /// <summary>触发有效半径（雅尔姆）。</summary>
    public float TriggerRadiusYalms { get; init; }
    /// <summary>最早允许触发的绝对时刻（秒）。</summary>
    public float EarliestTriggerSec { get; init; }
    /// <summary>空中飞行/传送耗时秒数。</summary>
    public float FlightDurationSec { get; init; }
    /// <summary>动作触发僵直/锁定秒数。</summary>
    public float ActionLockoutSec { get; init; }
}

/// <summary>特殊机制即时护栏标记位。</summary>
[Flags]
public enum TacticalSpecialModeFlags : ushort
{
    /// <summary>无特殊模式。</summary>
    None = 0,
    /// <summary>热病。</summary>
    Pyretic = 1 << 0,
    /// <summary>静止。</summary>
    Stillness = 1 << 1,
    /// <summary>冻结。</summary>
    DeepFreeze = 1 << 2,
    /// <summary>凝视禁止弧激活。</summary>
    GazeForbiddenArcActive = 1 << 3,
    /// <summary>强制移动锁向。</summary>
    ForcedMarchFacingLock = 1 << 4,
    /// <summary>回返定身前锁向。</summary>
    ReturnPreFacingLock = 1 << 5,
    /// <summary>抑制普通动作。</summary>
    SuppressActions = 1 << 6,
    /// <summary>暂停新读条。</summary>
    HoldCasts = 1 << 7,
    /// <summary>抑制朝向目标的动作。</summary>
    SuppressTargetFacingActions = 1 << 8,
    /// <summary>停止平 A。</summary>
    StopAutoAttack = 1 << 9
}

/// <summary>单个时间参数化轨迹段。</summary>
public readonly struct TrajectorySegment
{
    /// <summary>构造轨迹段并将起止高度默认置为 <see cref="float.NaN"/>（未显式提供高度时由渲染层回退至玩家当前 Y）。</summary>
    public TrajectorySegment()
    {
        StartY = float.NaN;
        EndY = float.NaN;
    }

    /// <summary>起点 XZ。</summary>
    public Vector2 StartXZ { get; init; }
    /// <summary>终点 XZ。</summary>
    public Vector2 EndXZ { get; init; }
    /// <summary>预计到达时刻（秒）。</summary>
    public float ArriveAtSec { get; init; }
    /// <summary>离开时刻（秒）。</summary>
    public float DepartAtSec { get; init; }
    /// <summary>移动模式。</summary>
    public TrajectoryMoveMode MoveMode { get; init; }
    /// <summary>是否锁定朝向。</summary>
    public bool HasFacingLock { get; init; }
    /// <summary>锁定朝向弧度。</summary>
    public float LockedFacingRad { get; init; }
    /// <summary>阶段序号。</summary>
    public byte StageIndex { get; init; }
    /// <summary>是否需要疾跑。</summary>
    public bool RequiresSprint { get; init; }
    /// <summary>本段关联的最早威胁/目标死线绝对时刻（秒；无威胁为正无穷或 0）。</summary>
    public float DeadlineSec { get; init; }
    /// <summary>本段宽裕秒数（无威胁为正无穷或 0）。</summary>
    public float SlackSec { get; init; }
    /// <summary>轨迹段语义与可视化标志位。</summary>
    public TrajectorySegmentFlags Flags { get; init; }
    /// <summary>起点高度 Y（雅尔姆；<see cref="float.NaN"/> 表示回退至玩家当前高度）。</summary>
    public float StartY { get; init; }
    /// <summary>终点高度 Y（雅尔姆；<see cref="float.NaN"/> 表示回退至玩家当前高度）。</summary>
    public float EndY { get; init; }
    /// <summary>弹跳抛物线额外弧顶抬升高度（雅尔姆；0 表示自动估算）。</summary>
    public float ArcApexLiftY { get; init; }
    /// <summary>非平面过渡动作元数据（常规步行/等待段为默认空值）。</summary>
    public TrajectoryActionMeta ActionMeta { get; init; }

    /// <summary>判断本段是否为非平面过渡动作段（弹跳/传送/交互/特殊技能/状态区域）。</summary>
    public bool IsTransitionAction =>
        MoveMode is TrajectoryMoveMode.JumpPad
            or TrajectoryMoveMode.Portal
            or TrajectoryMoveMode.Interact
            or TrajectoryMoveMode.DutyAction
            or TrajectoryMoveMode.StateZone;
}

/// <summary>队友瞬时位姿与速度快照。</summary>
public readonly struct TacticalAllyPose
{
    /// <summary>实体 ID。</summary>
    public ulong EntityId { get; init; }
    /// <summary>位置 XZ。</summary>
    public Vector2 PositionXZ { get; init; }
    /// <summary>速度 XZ。</summary>
    public Vector2 VelocityXZ { get; init; }
    /// <summary>朝向弧度。</summary>
    public float FacingRad { get; init; }
    /// <summary>职能站位。</summary>
    public PartyPosition PartyPosition { get; init; }
    /// <summary>职能大类。</summary>
    public JobRole Role { get; init; }
    /// <summary>是否存活。</summary>
    public bool IsAlive { get; init; }
    /// <summary>是否失能。</summary>
    public bool IsIncapacitated { get; init; }
}

/// <summary>凝视禁止朝向弧段。</summary>
public readonly struct ForbiddenFacingArc
{
    /// <summary>中心角弧度。</summary>
    public float CenterAngleRad { get; init; }
    /// <summary>半角弧度。</summary>
    public float HalfAngleRad { get; init; }
    /// <summary>激活时刻。</summary>
    public float ActivateAtSec { get; init; }
    /// <summary>过期时刻。</summary>
    public float ExpireAtSec { get; init; }
    /// <summary>是否回返定身场景。</summary>
    public bool IsReturnStun { get; init; }
}

/// <summary>静止/热病/冻结急停窗。</summary>
public readonly struct StillnessWindowSpec
{
    /// <summary>是否激活。</summary>
    public bool IsActive { get; init; }
    /// <summary>机制类型。</summary>
    public WorldSpecialMode Mode { get; init; }
    /// <summary>起始时刻。</summary>
    public float StartSec { get; init; }
    /// <summary>预计结束时刻。</summary>
    public float ScheduledEndSec { get; init; }
    /// <summary>是否已真实观测到解除。</summary>
    public bool StatusRemovedOrResolved { get; init; }

    /// <summary>判定给定时刻是否处于禁止移动的静止保护窗内。</summary>
    public bool IsEnforcedAt(float nowSec, in LatencyBudgetModel budget) =>
        IsActive
        && nowSec >= StartSec - budget.ComputeStillnessPreCutSec()
        && !budget.ShouldReleaseStillness(StatusRemovedOrResolved, nowSec, ScheduledEndSec);
}

/// <summary>场地摘要。</summary>
public readonly struct TacticalArenaSummary
{
    /// <summary>场地边界。</summary>
    public ArenaBounds Arena { get; init; }
    /// <summary>是否有走廊滚动补丁。</summary>
    public bool HasCorridorPatch { get; init; }
    /// <summary>是否有动态地面物理拓扑网格。</summary>
    public bool HasFloorGrid { get; init; }
    /// <summary>运行时在线学习的逻辑即死边界（默认 Unbounded）。</summary>
    public ArenaBounds LearnedDeathwall { get; init; }
}

/// <summary>轨迹采样结果。</summary>
public readonly struct TrajectorySample
{
    /// <summary>是否有效。</summary>
    public bool IsValid { get; init; }
    /// <summary>期望坐标。</summary>
    public Vector2 PositionXZ { get; init; }
    /// <summary>期望速度。</summary>
    public Vector2 VelocityXZ { get; init; }
    /// <summary>移动模式。</summary>
    public TrajectoryMoveMode MoveMode { get; init; }
    /// <summary>是否处于原地等待。</summary>
    public bool IsWaiting { get; init; }
    /// <summary>是否锁向。</summary>
    public bool HasFacingLock { get; init; }
    /// <summary>锁定朝向。</summary>
    public float LockedFacingRad { get; init; }
    /// <summary>阶段序号。</summary>
    public byte StageIndex { get; init; }
    /// <summary>是否需疾跑。</summary>
    public bool RequiresSprint { get; init; }
    /// <summary>当前轨迹段终点（前瞻目标路点 XZ）。</summary>
    public Vector2 SegmentEndXZ { get; init; }
    /// <summary>当前命中的轨迹段索引。</summary>
    public int ActiveSegmentIndex { get; init; }
    /// <summary>是否已完成。</summary>
    public bool IsCompleted { get; init; }
    /// <summary>当前命中的非平面过渡动作元数据。</summary>
    public TrajectoryActionMeta ActionMeta { get; init; }
}

/// <summary>随机多分支机制（S2）的单个分支安全区描述（零分配纯值类型）。</summary>
public readonly struct BranchSafeRegion
{
    /// <summary>分支标识（0..7，对应 <c>ActiveBranchMask</c> 位序号）。</summary>
    public byte BranchId { get; init; }
    /// <summary>该分支是否包含有效安全区。</summary>
    public bool IsValid { get; init; }
    /// <summary>该分支允许用于抵消位移的滑步次数预算 K_b（0 默认视作 1）。</summary>
    public byte SlidecastAllowanceSteps { get; init; }
    /// <summary>安全区中心 XZ（X, Z）。</summary>
    public Vector2 SafeCenterXZ { get; init; }
    /// <summary>安全区外半径（雅尔姆；0 且内半径为 0 表示点安全锚点）。</summary>
    public float SafeRadiusYalms { get; init; }
    /// <summary>安全区内半径（雅尔姆；用于月环/外环安全带）。</summary>
    public float InnerRadiusYalms { get; init; }
    /// <summary>分支先验概率权重（未归一化时按活跃分支自动归一化）。</summary>
    public float Probability { get; init; }
    /// <summary>距该分支结算判定的剩余秒数（0 表示未指定）。</summary>
    public float ResolveInSec { get; init; }
    /// <summary>该分支估算所需瞬发 GCD 当量（0 表示按位移自动推算）。</summary>
    public float EstimatedInstantGcds { get; init; }

    /// <summary>计算点 <paramref name="p"/> 到该安全区的欧氏距离（区域内返回 0）。</summary>
    public float DistanceToSafeRegion(Vector2 p)
    {
        var d = Vector2.Distance(p, SafeCenterXZ);
        if (InnerRadiusYalms > 0f && d < InnerRadiusYalms)
            return InnerRadiusYalms - d;
        if (SafeRadiusYalms > 0f && d > SafeRadiusYalms)
            return d - SafeRadiusYalms;
        if (SafeRadiusYalms <= 0f && InnerRadiusYalms <= 0f)
            return d;
        return 0f;
    }

    /// <summary>将点 <paramref name="p"/> 投影到该安全区内或边界上的最近点。</summary>
    public Vector2 ProjectToSafeRegion(Vector2 p)
    {
        var delta = p - SafeCenterXZ;
        var len = delta.Length();
        if (len <= 1e-5f)
            return InnerRadiusYalms > 0f ? SafeCenterXZ + new Vector2(InnerRadiusYalms, 0f) : SafeCenterXZ;
        var dir = delta / len;
        if (InnerRadiusYalms > 0f && len < InnerRadiusYalms)
            return SafeCenterXZ + (dir * InnerRadiusYalms);
        if (SafeRadiusYalms > 0f && len > SafeRadiusYalms)
            return SafeCenterXZ + (dir * SafeRadiusYalms);
        if (SafeRadiusYalms <= 0f && InnerRadiusYalms <= 0f)
            return SafeCenterXZ;
        return p;
    }
}

/// <summary>定长 8 分支安全区内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct BranchSafeRegionBuffer8
{
    private BranchSafeRegion _element0;
}

/// <summary>预分配后台战术求解输入槽（支持计算边沿抢占指纹）。</summary>
public sealed class TacticalInputSlot
{
    /// <summary>最大队友数。</summary>
    public const int MaxAllies = 8;
    /// <summary>最大危险原语数。</summary>
    public const int MaxHazards = 64;
    /// <summary>最大未来前瞻危险原语数。</summary>
    public const int MaxFutureHazards = 32;
    /// <summary>最大后续阶段槽位锚点数。</summary>
    public const int MaxNextStageSlots = 4;
    /// <summary>最大禁止弧数。</summary>
    public const int MaxForbiddenArcs = 8;
    /// <summary>最大随机分支安全区数。</summary>
    public const int MaxBranches = 8;
    /// <summary>最大离散平台岛屿数。</summary>
    public const int MaxPlatformIslands = 12;
    /// <summary>最大并发非平面交互物数。</summary>
    public const int MaxAffordances = 16;

    /// <summary>战斗/阶段纪元号。</summary>
    public ulong Epoch;
    /// <summary>提交代际号。</summary>
    public long Generation;
    /// <summary>取消代际号。</summary>
    public long CancelGeneration;
    /// <summary>采样时间戳（毫秒）。</summary>
    public long InputSampledAtMs;
    /// <summary>逻辑时间（秒）。</summary>
    public float NowSec;
    /// <summary>触发优先级。</summary>
    public ComputeTriggerPriority TriggerPriority;
    /// <summary>前向预测起算时刻。</summary>
    public float SolveOriginTimeSec;
    /// <summary>前向预测起点坐标。</summary>
    public Vector2 ExtrapolatedSelfXZ;
    /// <summary>是否显式设置了起算点。</summary>
    public bool HasExplicitSolveOrigin;
    /// <summary>估算求解耗时（秒）。</summary>
    public float EstimatedSolveLatencySec;
    /// <summary>自身位置。</summary>
    public Vector2 SelfPositionXZ;
    /// <summary>自身速度。</summary>
    public Vector2 SelfVelocityXZ;
    /// <summary>自身朝向。</summary>
    public float SelfFacingRad;
    /// <summary>自身移速。</summary>
    public float MoveSpeedYalmsPerSec = 6.0f;
    /// <summary>是否正在读条。</summary>
    public bool IsCasting;
    /// <summary>剩余读条秒数。</summary>
    public float RemainingCastSec;
    /// <summary>是否滑步窗口。</summary>
    public bool SlidecastWindowActive;
    /// <summary>是否已观测到防击退免疫。</summary>
    public bool HasObservedAntiKnockbackImmunity;
    /// <summary>防击退免疫剩余秒数。</summary>
    public float AntiKnockbackImmunityRemainingSec;
    /// <summary>当前有效 GCD 时长（秒）。</summary>
    public float EffectiveGcdSec = 2.5f;
    /// <summary>多槽并存空间价值区集合（统一表达自身驻留锚点、友方增益阵与软预站位引力）。</summary>
    public SpatialValueZoneSet ValueZones;
    /// <summary>当前读条总时长（秒，0 表示未知或瞬发）。</summary>
    public float CurrentCastTotalSec;
    /// <summary>下一步计划动作的读条时长（秒，null 表示未知，0 表示瞬发）。</summary>
    public float? NextCastDurationSec;
    /// <summary>下一发硬读条前的刹停冲刷余量（秒，0 表示采用默认 0.06s）。</summary>
    public float StopFlushMarginSec;
    /// <summary>当前目标规约。</summary>
    public GoalSpec Goal;
    /// <summary>分层硬约束多槽缓冲（非空时优先于单 <see cref="Goal"/> 生效，支持多硬约束求交集与优先级裁决）。</summary>
    public HardConstraintBuffer HardConstraints;
    /// <summary>全职业连续战斗输出价值场（<see cref="CombatValueField.IsActive"/> 为 true 时启用）。</summary>
    public CombatValueField CombatValue;
    /// <summary>可用离散位移能力定长缓冲（为空时与纯步行求解 100% 等价）。</summary>
    public MobilityOptionBuffer MobilityOptions;
    /// <summary>当前目标绝对截止时刻（秒；正无穷表示无截止死线）。</summary>
    public float GoalDeadlineSec = float.PositiveInfinity;
    /// <summary>延迟预算模型。</summary>
    public LatencyBudgetModel LatencyBudget;
    /// <summary>求解器配置。</summary>
    public SolverConfig SolverConfig;
    /// <summary>场地摘要。</summary>
    public TacticalArenaSummary ArenaSummary;
    /// <summary>可选走廊滚动可行走位图快照（预分配复用，避免跨线程争用）。</summary>
    public readonly RollingWalkablePatch CorridorPatch = new();
    /// <summary>可选动态地面物理拓扑网格快照（与三缓冲槽位 1:1 独占绑定，零跨槽撕裂）。</summary>
    public readonly DynamicFloorGrid FloorGrid = new();
    /// <summary>本槽已缓存的动态地面拓扑版本号（哨兵值 ulong.MaxValue 表示失效/待拷贝）。</summary>
    public ulong CachedFloorTopologyVersion = ulong.MaxValue;
    /// <summary>本槽已缓存的动态地面完整 64 位拓扑指纹。</summary>
    public ulong CachedFloorTopologyHash;
    /// <summary>本槽已缓存的走廊滚动位图版本号（哨兵值 int.MinValue 表示失效/待拷贝）。</summary>
    public int CachedCorridorPatchVersion = int.MinValue;
    /// <summary>调用方是否已预计算完整与核心抢占边沿哈希。</summary>
    public bool HasPrecomputedEdgeHash;
    /// <summary>预计算的完整抢占边沿哈希（含动态地面拓扑指纹）。</summary>
    public ulong PrecomputedEdgeHash;
    /// <summary>预计算的核心抢占边沿哈希（不含动态地面拓扑指纹）。</summary>
    public ulong PrecomputedCoreEdgeHash;
    /// <summary>静止/热病时间窗。</summary>
    public StillnessWindowSpec StillnessWindow;
    /// <summary>队友位姿缓冲。</summary>
    public readonly TacticalAllyPose[] Allies = new TacticalAllyPose[MaxAllies];
    /// <summary>有效队友数。</summary>
    public int AllyCount;
    /// <summary>危险原语缓冲。</summary>
    public readonly HazardPrimitive[] Hazards = new HazardPrimitive[MaxHazards];
    /// <summary>有效危险数。</summary>
    public int HazardCount;
    /// <summary>未来阶段/延迟串行队列危险原语缓冲（仅用于多段前瞻，不参与 P0 边沿抢占）。</summary>
    public readonly HazardPrimitive[] FutureHazards = new HazardPrimitive[MaxFutureHazards];
    /// <summary>有效未来前瞻危险数。</summary>
    public int FutureHazardCount;
    /// <summary>后续阶段槽位目标锚点缓冲（供多阶段前瞻使用）。</summary>
    public readonly Vector2[] NextStageSlotAnchors = new Vector2[MaxNextStageSlots];
    /// <summary>后续阶段槽位截止时刻缓冲（秒）。</summary>
    public readonly float[] NextStageSlotDeadlines = new float[MaxNextStageSlots];
    /// <summary>有效后续阶段槽位数。</summary>
    public int NextStageSlotCount;
    /// <summary>凝视禁止弧缓冲。</summary>
    public readonly ForbiddenFacingArc[] ForbiddenArcs = new ForbiddenFacingArc[MaxForbiddenArcs];
    /// <summary>有效禁止弧数。</summary>
    public int ForbiddenArcCount;
    /// <summary>随机分支安全区定长内联缓冲（最多 8 个）。</summary>
    public BranchSafeRegionBuffer8 BranchRegions;
    /// <summary>当前未排除的随机分支位掩码（bit b 对应 branch b）。</summary>
    public byte ActiveBranchMask;
    /// <summary>是否已显式坍缩锁定到 <see cref="ResolvedBranchId"/>（允许锁定分支 0）。</summary>
    public bool HasResolvedBranch;
    /// <summary>已坍缩锁定的分支 ID（仅当 <see cref="HasResolvedBranch"/> 为 true 时有效）。</summary>
    public byte ResolvedBranchId;
    /// <summary>是否存在外部权威已承诺安全目标（用于同步与异步核共享唯一迟滞承诺源）。</summary>
    public bool HasCommittedTarget;
    /// <summary>外部权威已承诺安全目标坐标 XZ。</summary>
    public Vector2 CommittedTargetXZ;
    /// <summary>外部权威已承诺安全目标时间戳（秒）。</summary>
    public float CommittedTargetTimestampSec;
    /// <summary>是否存在外部权威已承诺应急逃生目标。</summary>
    public bool HasCommittedEmergencyTarget;
    /// <summary>外部权威已承诺应急逃生目标坐标 XZ。</summary>
    public Vector2 CommittedEmergencyTargetXZ;
    /// <summary>外部权威已承诺应急逃生目标时间戳（秒）。</summary>
    public float CommittedEmergencyTimestampSec;
    /// <summary>离散平台岛屿缓冲（多岛/多层拓扑）。</summary>
    public readonly PlatformIslandSpec[] PlatformIslands = new PlatformIslandSpec[MaxPlatformIslands];
    /// <summary>有效平台岛屿数。</summary>
    public int PlatformIslandCount;
    /// <summary>非平面遍历/状态切换交互物缓冲。</summary>
    public readonly AffordanceSpec[] Affordances = new AffordanceSpec[MaxAffordances];
    /// <summary>有效交互物数。</summary>
    public int AffordanceCount;
    /// <summary>玩家当前非平面遍历状态、所在岛屿、高度及特殊技能快照。</summary>
    public TraversalStateSnapshot TraversalState;

    /// <summary>
    /// 计算顺序无关的拓扑/危险/场地/目标/禁止弧/静止窗/队友存活/多岛可通行性与交互物边沿指纹（零堆分配）。
    /// 不包含逐帧漂移的 <c>EndSec</c> 与未赋值前可能不同的 <c>Epoch</c>，
    /// 供 <see cref="AsyncTacticalComputeHost"/> 判断是否发生真实拓扑边沿变化。
    /// </summary>
    public ulong ComputePreemptionEdgeHash(bool includeFloorGrid = true)
    {
        const ulong basis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h = basis;

        // 1. 完整场地几何摘要（含中心、尺寸、旋转、凸多边形顶点、所有洞几何、走廊补丁标志与可选动态地面拓扑指纹）。
        var arena = ArenaSummary.Arena;
        h = (h ^ (ulong)arena.Kind) * prime;
        h = (h ^ (ArenaSummary.HasCorridorPatch ? 1UL : 0UL)) * prime;
        if (includeFloorGrid)
        {
            h = (h ^ (ArenaSummary.HasFloorGrid ? 1UL : 0UL)) * prime;
            h = (h ^ (ArenaSummary.HasFloorGrid ? FloorGrid.TopologyHash : 0UL)) * prime;
        }
        var learned = ArenaSummary.LearnedDeathwall;
        h = (h ^ (ulong)learned.Kind) * prime;
        if (!learned.IsUnbounded)
        {
            h = (h ^ PackQuantized2(learned.Center.X, learned.Center.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(learned.Param1, learned.Param2, 2f)) * prime;
            h = (h ^ Quantize(learned.RotationRadians, 5f)) * prime;
        }
        if (!arena.IsUnbounded)
        {
            h = (h ^ PackQuantized2(arena.Center.X, arena.Center.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(arena.Param1, arena.Param2, 2f)) * prime;
            h = (h ^ Quantize(arena.RotationRadians, 5f)) * prime;
            var outerVerts = arena.Vertices;
            h = (h ^ (ulong)outerVerts.Length) * prime;
            for (var v = 0; v < outerVerts.Length; v++)
                h = (h ^ PackQuantized2(outerVerts[v].X, outerVerts[v].Y, 2f)) * prime;
            var holes = arena.Holes;
            h = (h ^ (ulong)holes.Length) * prime;
            for (var hi = 0; hi < holes.Length; hi++)
            {
                var hole = holes[hi];
                h = (h ^ (ulong)hole.Kind) * prime;
                h = (h ^ PackQuantized2(hole.Center.X, hole.Center.Y, 2f)) * prime;
                h = (h ^ PackQuantized2(hole.Param1, hole.Param2, 2f)) * prime;
                h = (h ^ Quantize(hole.RotationRadians, 5f)) * prime;
                var hVerts = hole.Vertices;
                h = (h ^ (ulong)hVerts.Length) * prime;
                for (var hv = 0; hv < hVerts.Length; hv++)
                    h = (h ^ PackQuantized2(hVerts[hv].X, hVerts[hv].Y, 2f)) * prime;
            }
        }

        // 2. 目标规约核心参数（分摊/踩塔/槽位/近战环/多硬约束变更均应触发边沿）。
        h = (h ^ (ulong)Goal.Kind) * prime;
        if (Goal.Kind != GoalKind.None)
        {
            h = (h ^ PackQuantized2(Goal.TargetPosition.X, Goal.TargetPosition.Y, 2f)) * prime;
            h = (h ^ PackQuantized2(Goal.MinRangeYalms, Goal.MaxRangeYalms, 2f)) * prime;
            h = (h ^ Quantize(Goal.DeadbandYalms, 4f)) * prime;
            if (Goal.Kind == GoalKind.SoakCorridor)
            {
                h = (h ^ Quantize(Goal.TargetFacingRadians, 5f)) * prime;
                h = (h ^ Quantize(Goal.CorridorLengthYalms, 2f)) * prime;
            }
            var goalFlags = (Goal.RequiresExactOccupancy ? 1UL : 0UL)
                | ((ulong)Goal.DesiredPositional << 1);
            h = (h ^ goalFlags) * prime;
        }
        if (!HardConstraints.IsEmpty)
        {
            var hcCount = HardConstraints.Count;
            h = (h ^ (ulong)hcCount) * prime;
            for (var i = 0; i < hcCount; i++)
            {
                var e = HardConstraints[i];
                h = (h ^ (((ulong)e.Priority << 16) | ((ulong)e.Goal.Kind << 8) | (e.HasForbiddenFacingArc ? 1UL : 0UL) | (e.EnforcePositionOutsideFacingArc ? 2UL : 0UL))) * prime;
                h = (h ^ PackQuantized2(e.Goal.TargetPosition.X, e.Goal.TargetPosition.Y, 2f)) * prime;
                h = (h ^ PackQuantized2(e.Goal.MinRangeYalms, e.Goal.MaxRangeYalms, 2f)) * prime;
                if (e.Goal.Kind == GoalKind.SoakCorridor)
                {
                    h = (h ^ Quantize(e.Goal.TargetFacingRadians, 5f)) * prime;
                    h = (h ^ Quantize(e.Goal.CorridorLengthYalms, 2f)) * prime;
                }
                if (e.HasForbiddenFacingArc)
                {
                    h = (h ^ PackQuantized2(e.ForbiddenFacingArc.CenterAngleRad, e.ForbiddenFacingArc.HalfAngleRad, 5f)) * prime;
                    if (e.EnforcePositionOutsideFacingArc)
                        h = (h ^ PackQuantized2(e.FacingSourcePosition.X, e.FacingSourcePosition.Y, 2f)) * prime;
                }
            }
        }

        // 2b. 近战身位与目标朝向（>= 15° 桶量化）：Boss 显著转向或身位/预站位目标切换时触发异步重排，抑制 < 15° 面向微抖。
        if (CombatValue.IsActive
            && CombatValue.IsMelee
            && CombatValue.HasCombatTarget
            && !CombatValue.TargetIsOmnidirectional
            && (CombatValue.DesiredPositional != PositionalSide.Any || CombatValue.SecondaryPositional != PositionalSide.Any))
        {
            var posBits = ((ulong)CombatValue.DesiredPositional)
                | ((ulong)CombatValue.SecondaryPositional << 4)
                | (CombatValue.TrueNorthSuppressed ? (1UL << 8) : 0UL)
                | (CombatValue.TrueNorthAvailableWeight >= 0.99f ? (1UL << 9) : 0UL)
                | ((ulong)(CombatValue.PreferredCornerSign + 1) << 10);
            h = (h ^ posBits) * prime;

            if (float.IsFinite(CombatValue.TargetFacingRad))
            {
                var normFacing = MechanicsMath.NormalizePositiveAngle(CombatValue.TargetFacingRad);
                var facingBucket = (ulong)((int)MathF.Floor(normFacing * (12f / MathF.PI)) % 24);
                h = (h ^ (0x504F5300UL | facingBucket)) * prime;
            }
        }

        // 3. 静止/热病/冻结保护窗状态。
        var stillnessBits = (StillnessWindow.IsActive ? 1UL : 0UL)
            | ((ulong)StillnessWindow.Mode << 1)
            | (StillnessWindow.StatusRemovedOrResolved ? (1UL << 8) : 0UL);
        h = (h ^ stillnessBits) * prime;

        // 4. 活跃危险原语：顺序无关的双累加（sum + xor）归约，移除逐帧漂移的 EndSec；
        //    仅对移动队友携带型分散/点名圈（Circle/Capsule 且显式标记/AllyOwnedDynamic/归属小队成员）省略 0.5y 连续位移，
        //    防止 7 名移动队友反复打断在途 P0Critical 求解，同时对所有敌方读条与定向 AoE（即便 OwnerEntityId != 0）保留完整空间哈希。
        var hc = Math.Clamp(HazardCount, 0, MaxHazards);
        h = (h ^ (ulong)hc) * prime;
        var hzSum = 0UL;
        var hzXor = 0UL;
        for (var i = 0; i < hc; i++)
        {
            ref readonly var hz = ref Hazards[i];
            var item = basis;
            item = (item ^ hz.Id) * prime;
            item = (item ^ (((ulong)hz.Kind) | ((ulong)hz.Certainty << 8) | ((ulong)hz.KnockbackMode << 16))) * prime;
            var suppressMovingAllyJitter = hz.OwnerEntityId != 0UL
                && hz.Kind is HazardKind.Circle or HazardKind.Capsule
                && (hz.SuppressSpatialPreemptionJitter
                    || hz.Certainty == HazardCertainty.AllyOwnedDynamic
                    || IsOwnerInAllies(hz.OwnerEntityId));
            if (!suppressMovingAllyJitter)
            {
                if (hz.OwnerEntityId != 0UL)
                    item = (item ^ hz.OwnerEntityId) * prime;
                item = (item ^ PackQuantized2(hz.Origin.X, hz.Origin.Y, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.SecondaryPoint.X, hz.SecondaryPoint.Y, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.Param1, hz.Param2, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.FacingRadians, hz.Param3, 5f)) * prime;
                item = (item ^ PackQuantized2(hz.LinearVelocity.X, hz.LinearVelocity.Y, 4f)) * prime;
                item = (item ^ PackQuantized2(hz.AngularVelocityRadPerSec, hz.DangerWeight, 4f)) * prime;
            }
            else
            {
                item = (item ^ hz.OwnerEntityId) * prime;
                item = (item ^ PackQuantized2(hz.Param1, hz.Param2, 2f)) * prime;
                item = (item ^ PackQuantized2(hz.Param3, hz.DangerWeight, 4f)) * prime;
            }
            var sc = hz.StateCondition;
            item = (item ^ ((ulong)sc.ImmuneWhenAny | ((ulong)sc.VulnerableOnlyWhenAny << 8) | ((ulong)sc.IslandIdPlusOne << 16))) * prime;
            if (hz.Kind == HazardKind.Polygon && hz.VertexCount > 0)
            {
                var vc = Math.Min((int)hz.VertexCount, 8);
                item = (item ^ (ulong)vc) * prime;
                var pBuf = hz.PolygonVertices;
                for (var vi = 0; vi < vc; vi++)
                    item = (item ^ PackQuantized2(pBuf[vi].X, pBuf[vi].Y, 2f)) * prime;
            }
            var mixed = Mix64(item);
            hzSum = unchecked(hzSum + mixed);
            hzXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ hzSum) * prime;
        h = (h ^ hzXor) * prime;

        // 5. 凝视禁止弧（顺序无关归约）。
        var fc = Math.Clamp(ForbiddenArcCount, 0, MaxForbiddenArcs);
        h = (h ^ (ulong)fc) * prime;
        var arcSum = 0UL;
        var arcXor = 0UL;
        for (var i = 0; i < fc; i++)
        {
            ref readonly var arc = ref ForbiddenArcs[i];
            var item = basis;
            item = (item ^ PackQuantized2(arc.CenterAngleRad, arc.HalfAngleRad, 5f)) * prime;
            item = (item ^ (arc.IsReturnStun ? 1UL : 0UL)) * prime;
            var mixed = Mix64(item);
            arcSum = unchecked(arcSum + mixed);
            arcXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ arcSum) * prime;
        h = (h ^ arcXor) * prime;

        // 6. 队友存活掩码（按实体 ID 归约，避免顺序波动）。
        var aliveCount = 0UL;
        var aliveXor = 0UL;
        var ac = Math.Clamp(AllyCount, 0, MaxAllies);
        for (var i = 0; i < ac; i++)
        {
            if (!Allies[i].IsAlive) continue;
            aliveCount++;
            var key = Allies[i].EntityId != 0UL ? Allies[i].EntityId : (ulong)(i + 1);
            aliveXor ^= Mix64(key);
        }
        h = (h ^ ((aliveCount << 32) ^ aliveXor)) * prime;

        // 7. 随机分支状态。
        h = (h ^ ActiveBranchMask) * prime;
        h = (h ^ ((HasResolvedBranch ? 1UL : 0UL) | ((ulong)ResolvedBranchId << 1))) * prime;

        // 8. 多岛可通行性、当前遍历状态与非平面交互物（顺序无关归约）。
        var islandCount = Math.Clamp(PlatformIslandCount, 0, MaxPlatformIslands);
        var islandWalkableMask = 0UL;
        var islandSum = 0UL;
        var islandXor = 0UL;
        for (var i = 0; i < islandCount; i++)
        {
            ref readonly var isl = ref PlatformIslands[i];
            if (isl.IsWalkableNow)
                islandWalkableMask |= 1UL << (isl.IslandId & 63);
            var item = basis;
            item = (item ^ (isl.IslandId + 1UL)) * prime;
            item = (item ^ Quantize(isl.ElevationY, 2f)) * prime;
            item = (item ^ (ulong)isl.Bounds.Shape) * prime;
            item = (item ^ PackQuantized2(isl.Bounds.CenterXZ.X, isl.Bounds.CenterXZ.Y, 2f)) * prime;
            item = (item ^ PackQuantized2(isl.Bounds.HalfWidthOrRadius, isl.Bounds.HalfLength, 2f)) * prime;
            item = (item ^ Quantize(isl.Bounds.RotationRad, 5f)) * prime;
            var mixed = Mix64(item);
            islandSum = unchecked(islandSum + mixed);
            islandXor ^= Mix64(mixed ^ 0xA24BAED4963EE407UL);
        }
        h = (h ^ ((ulong)islandCount << 32 | islandWalkableMask)) * prime;
        h = (h ^ islandSum) * prime;
        h = (h ^ islandXor) * prime;
        h = (h ^ TraversalState.CurrentIslandIdPlusOne) * prime;
        h = (h ^ (ulong)TraversalState.ActiveMask) * prime;

        var affCount = Math.Clamp(AffordanceCount, 0, MaxAffordances);
        h = (h ^ (ulong)affCount) * prime;
        var affSum = 0UL;
        var affXor = 0UL;
        for (var i = 0; i < affCount; i++)
        {
            ref readonly var aff = ref Affordances[i];
            var item = basis;
            item = (item ^ aff.Id) * prime;
            item = (item ^ (((ulong)aff.TriggerKind << 24) | ((ulong)aff.StateOp << 16) | ((ulong)aff.FromIslandId << 8) | aff.ToIslandId)) * prime;
            item = (item ^ PackQuantized2(aff.TriggerXZ.X, aff.TriggerXZ.Y, 2f)) * prime;
            item = (item ^ PackQuantized2(aff.LandingXZ.X, aff.LandingXZ.Y, 2f)) * prime;
            item = (item ^ ((ulong)aff.LaunchMode | ((ulong)aff.StateDeltaMask << 8) | (aff.IsOneShotConsumable ? (1UL << 24) : 0UL) | (aff.HasLandingXZ ? (1UL << 25) : 0UL) | (aff.ForceExecute ? (1UL << 26) : 0UL))) * prime;
            var mixed = Mix64(item);
            affSum = unchecked(affSum + mixed);
            affXor ^= Mix64(mixed ^ 0x9E3779B97F4A7C15UL);
        }
        h = (h ^ affSum) * prime;
        h = (h ^ affXor) * prime;

        return h == 0UL ? 1UL : h;
    }

    private bool IsOwnerInAllies(ulong entityId)
    {
        var ac = Math.Clamp(AllyCount, 0, MaxAllies);
        for (var i = 0; i < ac; i++)
        {
            if (Allies[i].EntityId == entityId)
                return true;
        }
        return false;
    }

    private static ulong Quantize(float value, float scale) =>
        float.IsFinite(value) ? unchecked((uint)(int)MathF.Floor(value * scale)) : 0x7FFF_FFFFu;

    private static ulong PackQuantized2(float a, float b, float scale) =>
        (Quantize(a, scale) << 32) | Quantize(b, scale);

    private static ulong Mix64(ulong z)
    {
        unchecked
        {
            z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
            z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
            return z ^ (z >> 31);
        }
    }

    /// <summary>清空本槽每帧字段与计数，但保留 <see cref="FloorGrid"/>、<see cref="CorridorPatch"/> 及其版本缓存供增量复用。</summary>
    public void ClearForReuse()
    {
        Epoch = 0; Generation = 0; CancelGeneration = 0; InputSampledAtMs = 0; NowSec = 0f;
        TriggerPriority = ComputeTriggerPriority.P2Periodic;
        SolveOriginTimeSec = 0f; ExtrapolatedSelfXZ = Vector2.Zero; HasExplicitSolveOrigin = false; EstimatedSolveLatencySec = 0f;
        SelfPositionXZ = Vector2.Zero; SelfVelocityXZ = Vector2.Zero; SelfFacingRad = 0f; MoveSpeedYalmsPerSec = 6.0f;
        IsCasting = false; RemainingCastSec = 0f; SlidecastWindowActive = false;
        HasObservedAntiKnockbackImmunity = false; AntiKnockbackImmunityRemainingSec = 0f;
        EffectiveGcdSec = 2.5f; ValueZones = SpatialValueZoneSet.Empty;
        CurrentCastTotalSec = 0f; NextCastDurationSec = null; StopFlushMarginSec = 0f;
        Goal = GoalSpec.None(); HardConstraints = HardConstraintBuffer.Empty; CombatValue = CombatValueField.None; MobilityOptions = MobilityOptionBuffer.Empty; GoalDeadlineSec = float.PositiveInfinity; LatencyBudget = LatencyBudgetModel.Default; SolverConfig = SolverConfig.Default;
        ArenaSummary = new TacticalArenaSummary
        {
            Arena = ArenaBounds.CreateUnbounded(),
            LearnedDeathwall = ArenaBounds.CreateUnbounded()
        };
        HasPrecomputedEdgeHash = false;
        PrecomputedEdgeHash = 0UL;
        PrecomputedCoreEdgeHash = 0UL;
        StillnessWindow = default;
        AllyCount = 0; HazardCount = 0; FutureHazardCount = 0; NextStageSlotCount = 0; ForbiddenArcCount = 0;
        BranchRegions = default; ActiveBranchMask = 0; HasResolvedBranch = false; ResolvedBranchId = 0;
        HasCommittedTarget = false; CommittedTargetXZ = Vector2.Zero; CommittedTargetTimestampSec = 0f;
        HasCommittedEmergencyTarget = false; CommittedEmergencyTargetXZ = Vector2.Zero; CommittedEmergencyTimestampSec = 0f;
        PlatformIslandCount = 0; AffordanceCount = 0; TraversalState = default;
    }

    /// <summary>清空本槽全部字段、拓扑网格与版本缓存（不释放预分配数组）。</summary>
    public void Clear()
    {
        ClearForReuse();
        CorridorPatch.Reset();
        FloorGrid.Reset();
        CachedFloorTopologyVersion = ulong.MaxValue;
        CachedFloorTopologyHash = 0UL;
        CachedCorridorPatchVersion = int.MinValue;
    }

    /// <summary>转换为单帧 <see cref="SolverPlayerState"/>。</summary>
    public SolverPlayerState ToSolverPlayerState(bool useExtrapolatedPosition = false) => new()
    {
        Position = useExtrapolatedPosition ? ExtrapolatedSelfXZ : SelfPositionXZ,
        MoveSpeedYalmsPerSec = MoveSpeedYalmsPerSec > 0.1f ? MoveSpeedYalmsPerSec : 6.0f,
        IsCasting = IsCasting, RemainingCastSec = RemainingCastSec, SlidecastWindowActive = SlidecastWindowActive,
        HasObservedAntiKnockbackImmunity = HasObservedAntiKnockbackImmunity,
        AntiKnockbackImmunityRemainingSec = AntiKnockbackImmunityRemainingSec,
        EffectiveGcdSec = EffectiveGcdSec > 0.1f ? EffectiveGcdSec : 2.5f,
        ValueZones = ValueZones,
        CurrentCastTotalSec = CurrentCastTotalSec,
        NextCastDurationSec = NextCastDurationSec,
        StopFlushMarginSec = StopFlushMarginSec,
        TraversalState = TraversalState
    };
}

/// <summary>预分配已承诺时间参数化轨迹方案。</summary>
public sealed class CommittedTrajectoryPlan
{
    /// <summary>最大轨迹段数。</summary>
    public const int MaxSegments = 32;
    /// <summary>最大禁止弧数。</summary>
    public const int MaxForbiddenArcs = 8;
    /// <summary>最大诊断走廊中心点数。</summary>
    public const int MaxCorridorCenters = 64;

    /// <summary>轨迹段数组。</summary>
    public readonly TrajectorySegment[] Segments = new TrajectorySegment[MaxSegments];
    /// <summary>有效轨迹段数。</summary>
    public int SegmentCount;
    /// <summary>禁止弧数组。</summary>
    public readonly ForbiddenFacingArc[] ForbiddenArcs = new ForbiddenFacingArc[MaxForbiddenArcs];
    /// <summary>有效禁止弧数。</summary>
    public int ForbiddenArcCount;
    /// <summary>诊断用 L1 SIPP 走廊单元中心缓冲。</summary>
    public readonly Vector2[] CorridorCenters = new Vector2[MaxCorridorCenters];
    /// <summary>有效走廊单元中心数。</summary>
    public int CorridorCenterCount;
    /// <summary>最终目标安全点 XZ。</summary>
    public Vector2 TargetPointXZ;
    /// <summary>首步航点 XZ。</summary>
    public Vector2 NextWaypointXZ;
    /// <summary>是否包含 SIPP 原地等待。</summary>
    public bool HasSippWait;
    /// <summary>SIPP 等待点 XZ。</summary>
    public Vector2 WaitPointXZ;
    /// <summary>SIPP 等待秒数。</summary>
    public float WaitDurationSec;
    /// <summary>目标点最小危险 SDF。</summary>
    public float TargetMinHazardSdf;
    /// <summary>评估候选点数。</summary>
    public int EvaluatedCandidates;
    /// <summary>展开 SIPP 节点数。</summary>
    public int ExpandedSippNodes;
    /// <summary>窄缝重搜次数。</summary>
    public int NarrowGapRetries;
    /// <summary>是否需要移动。</summary>
    public bool NeedsMove;
    /// <summary>几何规划层是否需要位移。</summary>
    public bool PlanNeedsMove;
    /// <summary>当前帧是否允许立即开始物理移动。</summary>
    public bool MovePermittedNow;
    /// <summary>读条职业 4 态机动档位。</summary>
    public CasterMovementRegime Regime;
    /// <summary>已规划的滑步棘轮步数。</summary>
    public byte SlidecastStepsPlanned;
    /// <summary>距必须移动的宽裕秒数。</summary>
    public float TimeUntilMandatoryMoveSec = float.PositiveInfinity;
    /// <summary>距快照死线的宽裕秒数。</summary>
    public float SlackToDeadlineSec = float.PositiveInfinity;
    /// <summary>最早威胁或强制目标绝对死线时刻（秒；无威胁为正无穷）。</summary>
    public float EarliestThreatSec = float.PositiveInfinity;
    /// <summary>规划折线总路径长度（yalms）。</summary>
    public float PathLengthYalms;
    /// <summary>预计按当前移速完成折线路径的耗时（秒）。</summary>
    public float EstimatedTravelSec;
    /// <summary>3D 场景引导路径紧迫度分级。</summary>
    public GuideUrgencyTier UrgencyTier;
    /// <summary>归一化紧迫度 [0..1]。</summary>
    public float Urgency01;
    /// <summary>完成目标所需位移距离（yalms）。</summary>
    public float RequiredMoveDistanceYalms;
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir;
    /// <summary>目标点是否保持在活跃驻留锚点圆盘内。</summary>
    public bool StayedInStationAnchor;
    /// <summary>是否存在有效随机分支先验。</summary>
    public bool HasStochasticPrior;
    /// <summary>未来随机窗强制走位概率。</summary>
    public float StochasticMoveProb;
    /// <summary>未来随机窗 P95 强制位移距离（yalms）。</summary>
    public float StochasticMoveDistanceP95Yalms;
    /// <summary>未来随机窗 CVaR-20% 瞬发 GCD 当量需求。</summary>
    public float StochasticMoveDemandCvarGcds;
    /// <summary>驻留锚点 20s 驻留概率。</summary>
    public float StochasticStationDwellProb;
    /// <summary>未来随机窗均值瞬发 GCD 当量需求。</summary>
    public float ExpectedInstantDemandMeanGcds;
    /// <summary>特殊模式标记位。</summary>
    public TacticalSpecialModeFlags SpecialModeFlags;
    /// <summary>静止时间窗。</summary>
    public StillnessWindowSpec StillnessWindow;
    /// <summary>命中层级。</summary>
    public SolveTier Tier;
    /// <summary>是否建议防击退。</summary>
    public bool WantAntiKnockback;
    /// <summary>是否建议疾跑。</summary>
    public bool WantSprint;
    /// <summary>是否必须打断读条。</summary>
    public bool MustInterruptCast;
    /// <summary>求解输入时刻。</summary>
    public float SolvedAtSec;
    /// <summary>承诺切换时刻。</summary>
    public float CommitAtSec;
    /// <summary>所属纪元号。</summary>
    public ulong Epoch;
    /// <summary>提交代际号。</summary>
    public long Generation;
    /// <summary>采样时间戳（毫秒）。</summary>
    public long InputSampledAtMs;
    /// <summary>实际求解耗时（微秒）。</summary>
    public long SolveDurationMicroseconds;
    /// <summary>是否被抢占取消。</summary>
    public bool WasPreempted;
    /// <summary>是否有效。</summary>
    public bool IsValid;
    /// <summary>当前可执行阶段是否包含活跃非平面过渡动作（弹跳/传送/交互/特殊技能/状态区域）。</summary>
    public bool HasActiveTransitionAction;
    /// <summary>当前可执行阶段的首个非平面过渡动作段（仅 <see cref="HasActiveTransitionAction"/> 为 true 时有效）。</summary>
    public TrajectorySegment ActiveTransitionSegment;
    /// <summary>Stage 0 是否采用了「火中取栗（等待旧威胁结算后跨入）」时空解。</summary>
    public bool UsedAftermathCandidate;
    /// <summary>Stage 0 目标点对应的 Stage +1/+2 前瞻 Cost-to-Go 估计值（雅尔姆等效）。</summary>
    public float Stage1CostToGoYalms;
    /// <summary>Stage 0 目标点满足的硬约束条数。</summary>
    public int SatisfiedHardConstraintCount;
    /// <summary>参与求解的硬约束总条数。</summary>
    public int TotalHardConstraintCount;
    /// <summary>Stage 0 目标点对应的连续战斗输出价值代价。</summary>
    public float CombatValueCost;
    /// <summary>规划器选出的离散位移边执行方案（Evade / ReEngage / AnchorReturn）。</summary>
    public PlannedMobilityAction PlannedMobility;

    /// <summary>获取当前可执行阶段（Stage 0，排除后续虚线前瞻段）的轨迹段数量。</summary>
    public int GetStage0SegmentCount()
    {
        var total = Math.Clamp(SegmentCount, 0, MaxSegments);
        var count = 0;
        while (count < total && (Segments[count].Flags & TrajectorySegmentFlags.IsFutureLookahead) == 0)
            count++;
        return count;
    }

    /// <summary>当前轨迹方案的结束逻辑时刻（秒）。</summary>
    public float EndSec
    {
        get
        {
            var count = GetStage0SegmentCount();
            if (!IsValid || count == 0)
                return SolvedAtSec;
            ref readonly var last = ref Segments[count - 1];
            return MathF.Max(last.ArriveAtSec, last.DepartAtSec);
        }
    }

    /// <summary>清空本槽。</summary>
    public void Clear()
    {
        SegmentCount = 0; ForbiddenArcCount = 0; CorridorCenterCount = 0;
        TargetPointXZ = Vector2.Zero; NextWaypointXZ = Vector2.Zero;
        HasSippWait = false; WaitPointXZ = Vector2.Zero; WaitDurationSec = 0f;
        TargetMinHazardSdf = 0f; EvaluatedCandidates = 0; ExpandedSippNodes = 0; NarrowGapRetries = 0;
        NeedsMove = false;
        PlanNeedsMove = false;
        MovePermittedNow = false;
        Regime = CasterMovementRegime.TurretHold;
        SlidecastStepsPlanned = 0;
        TimeUntilMandatoryMoveSec = float.PositiveInfinity;
        SlackToDeadlineSec = float.PositiveInfinity;
        EarliestThreatSec = float.PositiveInfinity;
        PathLengthYalms = 0f;
        EstimatedTravelSec = 0f;
        UrgencyTier = GuideUrgencyTier.None;
        Urgency01 = 0f;
        RequiredMoveDistanceYalms = 0f;
        PreferredSlidecastDir = Vector2.Zero;
        StayedInStationAnchor = false;
        HasStochasticPrior = false;
        StochasticMoveProb = 0f;
        StochasticMoveDistanceP95Yalms = 0f;
        StochasticMoveDemandCvarGcds = 0f;
        StochasticStationDwellProb = 0f;
        ExpectedInstantDemandMeanGcds = 0f;
        SpecialModeFlags = TacticalSpecialModeFlags.None;
        StillnessWindow = default; Tier = SolveTier.None; WantAntiKnockback = false; WantSprint = false;
        MustInterruptCast = false; SolvedAtSec = 0f; CommitAtSec = 0f; Epoch = 0; Generation = 0;
        InputSampledAtMs = 0; SolveDurationMicroseconds = 0; WasPreempted = false; IsValid = false;
        HasActiveTransitionAction = false; ActiveTransitionSegment = default;
        UsedAftermathCandidate = false; Stage1CostToGoYalms = 0f;
        SatisfiedHardConstraintCount = 0; TotalHardConstraintCount = 0; CombatValueCost = 0f;
        PlannedMobility = PlannedMobilityAction.None;
    }

    /// <summary>原地深拷贝。</summary>
    public void CopyFrom(CommittedTrajectoryPlan source)
    {
        SegmentCount = Math.Clamp(source.SegmentCount, 0, MaxSegments);
        if (SegmentCount > 0) Array.Copy(source.Segments, Segments, SegmentCount);
        ForbiddenArcCount = Math.Clamp(source.ForbiddenArcCount, 0, MaxForbiddenArcs);
        if (ForbiddenArcCount > 0) Array.Copy(source.ForbiddenArcs, ForbiddenArcs, ForbiddenArcCount);
        CorridorCenterCount = Math.Clamp(source.CorridorCenterCount, 0, MaxCorridorCenters);
        if (CorridorCenterCount > 0) Array.Copy(source.CorridorCenters, CorridorCenters, CorridorCenterCount);
        TargetPointXZ = source.TargetPointXZ; NextWaypointXZ = source.NextWaypointXZ;
        HasSippWait = source.HasSippWait; WaitPointXZ = source.WaitPointXZ; WaitDurationSec = source.WaitDurationSec;
        TargetMinHazardSdf = source.TargetMinHazardSdf; EvaluatedCandidates = source.EvaluatedCandidates;
        ExpandedSippNodes = source.ExpandedSippNodes; NarrowGapRetries = source.NarrowGapRetries;
        NeedsMove = source.NeedsMove;
        PlanNeedsMove = source.PlanNeedsMove;
        MovePermittedNow = source.MovePermittedNow;
        Regime = source.Regime;
        SlidecastStepsPlanned = source.SlidecastStepsPlanned;
        TimeUntilMandatoryMoveSec = source.TimeUntilMandatoryMoveSec;
        SlackToDeadlineSec = source.SlackToDeadlineSec;
        EarliestThreatSec = source.EarliestThreatSec;
        PathLengthYalms = source.PathLengthYalms;
        EstimatedTravelSec = source.EstimatedTravelSec;
        UrgencyTier = source.UrgencyTier;
        Urgency01 = source.Urgency01;
        RequiredMoveDistanceYalms = source.RequiredMoveDistanceYalms;
        PreferredSlidecastDir = source.PreferredSlidecastDir;
        StayedInStationAnchor = source.StayedInStationAnchor;
        HasStochasticPrior = source.HasStochasticPrior;
        StochasticMoveProb = source.StochasticMoveProb;
        StochasticMoveDistanceP95Yalms = source.StochasticMoveDistanceP95Yalms;
        StochasticMoveDemandCvarGcds = source.StochasticMoveDemandCvarGcds;
        StochasticStationDwellProb = source.StochasticStationDwellProb;
        ExpectedInstantDemandMeanGcds = source.ExpectedInstantDemandMeanGcds;
        SpecialModeFlags = source.SpecialModeFlags; StillnessWindow = source.StillnessWindow;
        Tier = source.Tier; WantAntiKnockback = source.WantAntiKnockback; WantSprint = source.WantSprint;
        MustInterruptCast = source.MustInterruptCast; SolvedAtSec = source.SolvedAtSec; CommitAtSec = source.CommitAtSec;
        Epoch = source.Epoch; Generation = source.Generation; InputSampledAtMs = source.InputSampledAtMs;
        SolveDurationMicroseconds = source.SolveDurationMicroseconds; WasPreempted = source.WasPreempted; IsValid = source.IsValid;
        HasActiveTransitionAction = source.HasActiveTransitionAction;
        ActiveTransitionSegment = source.ActiveTransitionSegment;
        UsedAftermathCandidate = source.UsedAftermathCandidate;
        Stage1CostToGoYalms = source.Stage1CostToGoYalms;
        SatisfiedHardConstraintCount = source.SatisfiedHardConstraintCount;
        TotalHardConstraintCount = source.TotalHardConstraintCount;
        CombatValueCost = source.CombatValueCost;
        PlannedMobility = source.PlannedMobility;
    }

    /// <summary>O(1) 插值采样（仅评估当前可执行阶段，不驱动预览段或后续虚线前瞻段）。</summary>
    public bool EvaluateAt(float nowSec, out TrajectorySample sample)
    {
        var count = GetStage0SegmentCount();
        if (!IsValid || count == 0) { sample = default; return false; }
        ref readonly var first = ref Segments[0];
        if ((first.Flags & TrajectorySegmentFlags.IsPreviewOnly) != 0)
        {
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = first.StartXZ, SegmentEndXZ = first.StartXZ,
                ActiveSegmentIndex = 0, MoveMode = TrajectoryMoveMode.Stop,
                HasFacingLock = first.HasFacingLock, LockedFacingRad = first.LockedFacingRad,
                StageIndex = first.StageIndex, IsCompleted = true, ActionMeta = first.ActionMeta
            };
            return true;
        }
        if (nowSec <= CommitAtSec)
        {
            var dur = first.ArriveAtSec - CommitAtSec;
            var stationaryMode = first.MoveMode is TrajectoryMoveMode.Wait
                or TrajectoryMoveMode.Stop
                or TrajectoryMoveMode.DutyAction
                or TrajectoryMoveMode.Interact;
            var vel = dur > 1e-5f && !stationaryMode ? (first.EndXZ - first.StartXZ) / dur : Vector2.Zero;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = first.StartXZ, SegmentEndXZ = first.EndXZ,
                ActiveSegmentIndex = 0, VelocityXZ = vel, MoveMode = first.MoveMode,
                IsWaiting = first.MoveMode == TrajectoryMoveMode.Wait,
                HasFacingLock = first.HasFacingLock, LockedFacingRad = first.LockedFacingRad,
                StageIndex = first.StageIndex, RequiresSprint = first.RequiresSprint,
                ActionMeta = first.ActionMeta
            };
            return true;
        }
        int lo = 0, hi = count - 1, matched = count;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            if (nowSec <= MathF.Max(Segments[mid].ArriveAtSec, Segments[mid].DepartAtSec)) { matched = mid; hi = mid - 1; }
            else lo = mid + 1;
        }
        if (matched >= count)
        {
            ref readonly var last = ref Segments[count - 1];
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = last.EndXZ, SegmentEndXZ = last.EndXZ,
                ActiveSegmentIndex = count - 1, MoveMode = TrajectoryMoveMode.Stop,
                HasFacingLock = last.HasFacingLock, LockedFacingRad = last.LockedFacingRad,
                StageIndex = last.StageIndex, IsCompleted = true, ActionMeta = last.ActionMeta
            };
            return true;
        }
        ref readonly var active = ref Segments[matched];
        var segStart = matched == 0 ? CommitAtSec : MathF.Max(Segments[matched - 1].ArriveAtSec, Segments[matched - 1].DepartAtSec);
        if (active.MoveMode is TrajectoryMoveMode.DutyAction or TrajectoryMoveMode.Interact)
        {
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = active.EndXZ, SegmentEndXZ = active.EndXZ,
                ActiveSegmentIndex = matched, VelocityXZ = Vector2.Zero, MoveMode = active.MoveMode,
                IsWaiting = false, HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad,
                StageIndex = active.StageIndex, RequiresSprint = false, ActionMeta = active.ActionMeta
            };
            return true;
        }
        if (active.MoveMode is TrajectoryMoveMode.JumpPad or TrajectoryMoveMode.Portal)
        {
            var flightEnd = MathF.Max(active.ArriveAtSec, active.DepartAtSec);
            var dur = flightEnd - segStart;
            var alpha = dur > 1e-5f ? Math.Clamp((nowSec - segStart) / dur, 0f, 1f) : 1f;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = Vector2.Lerp(active.StartXZ, active.EndXZ, alpha),
                SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched,
                VelocityXZ = Vector2.Zero, MoveMode = active.MoveMode, IsWaiting = false,
                HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad,
                StageIndex = active.StageIndex, RequiresSprint = false, ActionMeta = active.ActionMeta
            };
            return true;
        }
        if (nowSec < active.ArriveAtSec && active.MoveMode != TrajectoryMoveMode.Wait)
        {
            var dur = active.ArriveAtSec - segStart;
            var alpha = dur > 1e-5f ? Math.Clamp((nowSec - segStart) / dur, 0f, 1f) : 1f;
            sample = new TrajectorySample
            {
                IsValid = true, PositionXZ = Vector2.Lerp(active.StartXZ, active.EndXZ, alpha),
                SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched,
                VelocityXZ = dur > 1e-5f ? (active.EndXZ - active.StartXZ) / dur : Vector2.Zero,
                MoveMode = active.MoveMode, HasFacingLock = active.HasFacingLock,
                LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex,
                RequiresSprint = active.RequiresSprint, ActionMeta = active.ActionMeta
            };
            return true;
        }
        var wait = active.MoveMode == TrajectoryMoveMode.Wait
            || (active.DepartAtSec > active.ArriveAtSec + 1e-4f && active.MoveMode != TrajectoryMoveMode.StateZone);
        sample = new TrajectorySample
        {
            IsValid = true, PositionXZ = active.EndXZ, SegmentEndXZ = active.EndXZ,
            ActiveSegmentIndex = matched, MoveMode = wait ? TrajectoryMoveMode.Wait : active.MoveMode,
            IsWaiting = wait, HasFacingLock = active.HasFacingLock,
            LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex,
            RequiresSprint = active.RequiresSprint, ActionMeta = active.ActionMeta
        };
        return true;
    }

    /// <summary>
    /// 结合当前玩家坐标的 O(1) 轨迹采样：在常规跑动/滑步段上沿折线执行单调空间投影推进，
    /// 跳过已落在玩家身后的短段终点，避免异步延迟期间玩家已前进却被拉回首航点折返抽搐。
    /// 遇等待或急停段绝不跨越。
    /// </summary>
    public bool EvaluateAt(float nowSec, Vector2 currentSelfXZ, out TrajectorySample sample, float maxProjectionCorridorYalms = 0.75f)
    {
        if (!EvaluateAt(nowSec, out sample))
            return false;

        if (sample.IsCompleted
            || sample.IsWaiting
            || sample.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch))
        {
            return true;
        }

        var count = GetStage0SegmentCount();
        var idx = sample.ActiveSegmentIndex;
        if ((uint)idx >= (uint)count)
            return true;

        const float WaypointPassRadiusSq = 0.30f * 0.30f;
        var corridorSq = maxProjectionCorridorYalms * maxProjectionCorridorYalms;
        while (idx + 1 < count)
        {
            ref readonly var cur = ref Segments[idx];
            ref readonly var next = ref Segments[idx + 1];
            if (next.MoveMode is not (TrajectoryMoveMode.Run or TrajectoryMoveMode.Slidecast or TrajectoryMoveMode.ForcedMarch)
                || (next.Flags & (TrajectorySegmentFlags.IsFutureLookahead | TrajectorySegmentFlags.IsPreviewOnly)) != 0)
            {
                break;
            }

            var segVec = cur.EndXZ - cur.StartXZ;
            var segLenSq = segVec.LengthSquared();
            var nearEnd = Vector2.DistanceSquared(currentSelfXZ, cur.EndXZ) <= WaypointPassRadiusSq;
            var passedEnd = segLenSq <= 1e-6f
                || (Vector2.Dot(currentSelfXZ - cur.EndXZ, segVec) >= 0f
                    && DistanceSquaredPointToSegment(currentSelfXZ, next.StartXZ, next.EndXZ) <= corridorSq);
            if (!nearEnd && !passedEnd)
                break;

            idx++;
        }

        if (idx == sample.ActiveSegmentIndex)
            return true;

        ref readonly var adv = ref Segments[idx];
        var segStart = idx == 0 ? CommitAtSec : MathF.Max(Segments[idx - 1].ArriveAtSec, Segments[idx - 1].DepartAtSec);
        var dur = adv.ArriveAtSec - segStart;
        var vel = dur > 1e-5f ? (adv.EndXZ - adv.StartXZ) / dur : Vector2.Zero;
        sample = sample with
        {
            ActiveSegmentIndex = idx,
            SegmentEndXZ = adv.EndXZ,
            VelocityXZ = vel,
            MoveMode = adv.MoveMode,
            HasFacingLock = adv.HasFacingLock,
            LockedFacingRad = adv.LockedFacingRad,
            StageIndex = adv.StageIndex,
            RequiresSprint = adv.RequiresSprint,
            ActionMeta = adv.ActionMeta
        };
        return true;
    }

    /// <summary>计算点到二维线段的最短距离平方（零分配）。</summary>
    internal static float DistanceSquaredPointToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq <= 1e-8f)
            return Vector2.DistanceSquared(p, a);
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        var proj = a + (ab * t);
        return Vector2.DistanceSquared(p, proj);
    }
}
