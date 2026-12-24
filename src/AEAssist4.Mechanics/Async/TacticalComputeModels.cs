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
    ForcedMarch = 4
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
}

/// <summary>场地摘要。</summary>
public readonly struct TacticalArenaSummary
{
    /// <summary>场地边界。</summary>
    public ArenaBounds Arena { get; init; }
    /// <summary>是否有走廊滚动补丁。</summary>
    public bool HasCorridorPatch { get; init; }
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
    /// <summary>最大禁止弧数。</summary>
    public const int MaxForbiddenArcs = 8;
    /// <summary>最大随机分支安全区数。</summary>
    public const int MaxBranches = 8;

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
    /// <summary>是否存在活跃己方黑魔纹。</summary>
    public bool HasActiveLeyLines;
    /// <summary>活跃己方黑魔纹圆心坐标（X, Z）。</summary>
    public Vector2 ActiveLeyLinesCenterXZ;
    /// <summary>当前目标规约。</summary>
    public GoalSpec Goal;
    /// <summary>延迟预算模型。</summary>
    public LatencyBudgetModel LatencyBudget;
    /// <summary>求解器配置。</summary>
    public SolverConfig SolverConfig;
    /// <summary>场地摘要。</summary>
    public TacticalArenaSummary ArenaSummary;
    /// <summary>可选走廊滚动可行走位图快照（预分配复用，避免跨线程争用）。</summary>
    public readonly RollingWalkablePatch CorridorPatch = new();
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
    /// <summary>凝视禁止弧缓冲。</summary>
    public readonly ForbiddenFacingArc[] ForbiddenArcs = new ForbiddenFacingArc[MaxForbiddenArcs];
    /// <summary>有效禁止弧数。</summary>
    public int ForbiddenArcCount;
    /// <summary>随机分支安全区定长内联缓冲（最多 8 个）。</summary>
    public BranchSafeRegionBuffer8 BranchRegions;
    /// <summary>当前未排除的随机分支位掩码（bit b 对应 branch b）。</summary>
    public byte ActiveBranchMask;
    /// <summary>已坍缩锁定的分支 ID（无锁定时为 0）。</summary>
    public byte ResolvedBranchId;

    /// <summary>
    /// 计算拓扑/危险增删/纪元/队友存活状态边沿指纹（FNV-1a 64 位，零堆分配）。
    /// 供 <see cref="AsyncTacticalComputeHost"/> 判断是否发生真实边沿变化，根除在途 P0 期间每帧重复抢占取消活锁！
    /// </summary>
    public ulong ComputePreemptionEdgeHash()
    {
        const ulong basis = 14695981039346656037UL;
        const ulong prime = 1099511628211UL;
        var h = basis;
        h = (h ^ Epoch) * prime;
        h = (h ^ (ulong)ArenaSummary.Arena.Kind) * prime;
        h = (h ^ (ulong)HazardCount) * prime;
        for (var i = 0; i < HazardCount; i++)
        {
            ref readonly var hz = ref Hazards[i];
            h = (h ^ hz.Id) * prime;
            h = (h ^ (ulong)hz.Kind) * prime;
            var qx = unchecked((uint)(int)MathF.Floor(hz.Origin.X * 2f));
            var qz = unchecked((uint)(int)MathF.Floor(hz.Origin.Y * 2f));
            var qf = unchecked((uint)(int)MathF.Floor(hz.FacingRadians * 5f));
            var qe = unchecked((uint)(int)MathF.Floor(hz.EndSec * 2f));
            h = (h ^ (((ulong)qx << 32) | qz)) * prime;
            h = (h ^ (((ulong)qf << 32) | qe)) * prime;
        }
        var aliveMask = 0UL;
        for (var i = 0; i < AllyCount && i < 64; i++)
        {
            if (Allies[i].IsAlive) aliveMask |= 1UL << i;
        }
        h = (h ^ aliveMask) * prime;
        h = (h ^ ActiveBranchMask) * prime;
        h = (h ^ ResolvedBranchId) * prime;
        return h == 0UL ? 1UL : h;
    }

    /// <summary>清空本槽字段与计数（不释放预分配数组）。</summary>
    public void Clear()
    {
        Epoch = 0; Generation = 0; CancelGeneration = 0; InputSampledAtMs = 0; NowSec = 0f;
        TriggerPriority = ComputeTriggerPriority.P2Periodic;
        SolveOriginTimeSec = 0f; ExtrapolatedSelfXZ = Vector2.Zero; HasExplicitSolveOrigin = false; EstimatedSolveLatencySec = 0f;
        SelfPositionXZ = Vector2.Zero; SelfVelocityXZ = Vector2.Zero; SelfFacingRad = 0f; MoveSpeedYalmsPerSec = 6.0f;
        IsCasting = false; RemainingCastSec = 0f; SlidecastWindowActive = false;
        HasObservedAntiKnockbackImmunity = false; AntiKnockbackImmunityRemainingSec = 0f;
        EffectiveGcdSec = 2.5f; HasActiveLeyLines = false; ActiveLeyLinesCenterXZ = Vector2.Zero;
        Goal = GoalSpec.None(); LatencyBudget = LatencyBudgetModel.Default; SolverConfig = SolverConfig.Default;
        ArenaSummary = new TacticalArenaSummary { Arena = ArenaBounds.CreateUnbounded() };
        CorridorPatch.Reset();
        StillnessWindow = default;
        AllyCount = 0; HazardCount = 0; ForbiddenArcCount = 0;
        BranchRegions = default; ActiveBranchMask = 0; ResolvedBranchId = 0;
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
        HasActiveLeyLines = HasActiveLeyLines,
        ActiveLeyLinesCenterXZ = ActiveLeyLinesCenterXZ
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
    /// <summary>完成目标所需位移距离（yalms）。</summary>
    public float RequiredMoveDistanceYalms;
    /// <summary>推荐滑步方向。</summary>
    public Vector2 PreferredSlidecastDir;
    /// <summary>目标点是否保持在黑魔纹圆盘内。</summary>
    public bool StayedInLeyLines;
    /// <summary>是否存在有效随机分支先验。</summary>
    public bool HasStochasticPrior;
    /// <summary>未来随机窗强制走位概率。</summary>
    public float StochasticMoveProb;
    /// <summary>未来随机窗 P95 强制位移距离（yalms）。</summary>
    public float StochasticMoveDistanceP95Yalms;
    /// <summary>未来随机窗 CVaR-20% 瞬发 GCD 当量需求。</summary>
    public float StochasticMoveDemandCvarGcds;
    /// <summary>黑魔纹 20s 驻留概率。</summary>
    public float StochasticLeyLinesDwellProb;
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

    /// <summary>当前轨迹方案的结束逻辑时刻（秒）。</summary>
    public float EndSec
    {
        get
        {
            var count = Math.Clamp(SegmentCount, 0, MaxSegments);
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
        RequiredMoveDistanceYalms = 0f;
        PreferredSlidecastDir = Vector2.Zero;
        StayedInLeyLines = false;
        HasStochasticPrior = false;
        StochasticMoveProb = 0f;
        StochasticMoveDistanceP95Yalms = 0f;
        StochasticMoveDemandCvarGcds = 0f;
        StochasticLeyLinesDwellProb = 0f;
        ExpectedInstantDemandMeanGcds = 0f;
        SpecialModeFlags = TacticalSpecialModeFlags.None;
        StillnessWindow = default; Tier = SolveTier.None; WantAntiKnockback = false; WantSprint = false;
        MustInterruptCast = false; SolvedAtSec = 0f; CommitAtSec = 0f; Epoch = 0; Generation = 0;
        InputSampledAtMs = 0; SolveDurationMicroseconds = 0; WasPreempted = false; IsValid = false;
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
        RequiredMoveDistanceYalms = source.RequiredMoveDistanceYalms;
        PreferredSlidecastDir = source.PreferredSlidecastDir;
        StayedInLeyLines = source.StayedInLeyLines;
        HasStochasticPrior = source.HasStochasticPrior;
        StochasticMoveProb = source.StochasticMoveProb;
        StochasticMoveDistanceP95Yalms = source.StochasticMoveDistanceP95Yalms;
        StochasticMoveDemandCvarGcds = source.StochasticMoveDemandCvarGcds;
        StochasticLeyLinesDwellProb = source.StochasticLeyLinesDwellProb;
        ExpectedInstantDemandMeanGcds = source.ExpectedInstantDemandMeanGcds;
        SpecialModeFlags = source.SpecialModeFlags; StillnessWindow = source.StillnessWindow;
        Tier = source.Tier; WantAntiKnockback = source.WantAntiKnockback; WantSprint = source.WantSprint;
        MustInterruptCast = source.MustInterruptCast; SolvedAtSec = source.SolvedAtSec; CommitAtSec = source.CommitAtSec;
        Epoch = source.Epoch; Generation = source.Generation; InputSampledAtMs = source.InputSampledAtMs;
        SolveDurationMicroseconds = source.SolveDurationMicroseconds; WasPreempted = source.WasPreempted; IsValid = source.IsValid;
    }

    /// <summary>O(1) 插值采样。</summary>
    public bool EvaluateAt(float nowSec, out TrajectorySample sample)
    {
        var count = Math.Clamp(SegmentCount, 0, MaxSegments);
        if (!IsValid || count == 0) { sample = default; return false; }
        ref readonly var first = ref Segments[0];
        if (nowSec <= CommitAtSec)
        {
            var dur = first.ArriveAtSec - CommitAtSec;
            var vel = dur > 1e-5f && first.MoveMode is not (TrajectoryMoveMode.Wait or TrajectoryMoveMode.Stop) ? (first.EndXZ - first.StartXZ) / dur : Vector2.Zero;
            sample = new TrajectorySample { IsValid = true, PositionXZ = first.StartXZ, SegmentEndXZ = first.EndXZ, ActiveSegmentIndex = 0, VelocityXZ = vel, MoveMode = first.MoveMode, IsWaiting = first.MoveMode == TrajectoryMoveMode.Wait, HasFacingLock = first.HasFacingLock, LockedFacingRad = first.LockedFacingRad, StageIndex = first.StageIndex, RequiresSprint = first.RequiresSprint };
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
            sample = new TrajectorySample { IsValid = true, PositionXZ = last.EndXZ, SegmentEndXZ = last.EndXZ, ActiveSegmentIndex = count - 1, MoveMode = TrajectoryMoveMode.Stop, HasFacingLock = last.HasFacingLock, LockedFacingRad = last.LockedFacingRad, StageIndex = last.StageIndex, IsCompleted = true };
            return true;
        }
        ref readonly var active = ref Segments[matched];
        var segStart = matched == 0 ? CommitAtSec : MathF.Max(Segments[matched - 1].ArriveAtSec, Segments[matched - 1].DepartAtSec);
        if (nowSec < active.ArriveAtSec && active.MoveMode != TrajectoryMoveMode.Wait)
        {
            var dur = active.ArriveAtSec - segStart;
            var alpha = dur > 1e-5f ? Math.Clamp((nowSec - segStart) / dur, 0f, 1f) : 1f;
            sample = new TrajectorySample { IsValid = true, PositionXZ = Vector2.Lerp(active.StartXZ, active.EndXZ, alpha), SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched, VelocityXZ = dur > 1e-5f ? (active.EndXZ - active.StartXZ) / dur : Vector2.Zero, MoveMode = active.MoveMode, HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex, RequiresSprint = active.RequiresSprint };
            return true;
        }
        var wait = active.MoveMode == TrajectoryMoveMode.Wait || active.DepartAtSec > active.ArriveAtSec + 1e-4f;
        sample = new TrajectorySample { IsValid = true, PositionXZ = active.EndXZ, SegmentEndXZ = active.EndXZ, ActiveSegmentIndex = matched, MoveMode = wait ? TrajectoryMoveMode.Wait : active.MoveMode, IsWaiting = wait, HasFacingLock = active.HasFacingLock, LockedFacingRad = active.LockedFacingRad, StageIndex = active.StageIndex, RequiresSprint = active.RequiresSprint };
        return true;
    }
}
