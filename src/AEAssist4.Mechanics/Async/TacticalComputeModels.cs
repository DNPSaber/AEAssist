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
    /// <summary>触发有效半径（yalms）。</summary>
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
    /// <summary>起点高度 Y（yalms；<see cref="float.NaN"/> 表示回退至玩家当前高度）。</summary>
    public float StartY { get; init; }
    /// <summary>终点高度 Y（yalms；<see cref="float.NaN"/> 表示回退至玩家当前高度）。</summary>
    public float EndY { get; init; }
    /// <summary>弹跳抛物线额外弧顶抬升高度（yalms；0 表示自动估算）。</summary>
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
    /// <summary>安全区外半径（yalms；0 且内半径为 0 表示点安全锚点）。</summary>
    public float SafeRadiusYalms { get; init; }
    /// <summary>安全区内半径（yalms；用于月环/外环安全带）。</summary>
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
