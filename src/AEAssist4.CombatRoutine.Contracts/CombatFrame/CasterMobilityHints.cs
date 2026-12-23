using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>求解器为读条职业输出的 4 态机动控制档位。</summary>
public enum CasterMovementRegime : byte
{
    /// <summary>原地木桩：安全窗充足，严禁无谓移动或锁死读条。</summary>
    TurretHold = 0,
    /// <summary>滑步棘轮：利用当前/后续读条末尾 450ms 滑步推进（步数见 SlidecastStepsPlanned）。</summary>
    SlidecastRatchet = 1,
    /// <summary>规划瞬发：需使用瞬发 GCD 或位移 oGCD 完成位移（不强打断当前已可完成读条）。</summary>
    PlannedInstant = 2,
    /// <summary>紧急打断：死线不足，必须立刻打断当前读条并疾跑/瞬移逃生。</summary>
    EmergencyBreak = 3,
}

/// <summary>读条职业机动与空间提示布尔位掩码。</summary>
[Flags]
public enum CasterMobilityFlags : byte
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>本帧已由活跃机制求解器或闭环回放器填充。</summary>
    IsAvailable = 1 << 0,
    /// <summary>ActiveLeyLinesCenterX/Z 与 Radius 有效（存在己方黑魔纹 0x179）。</summary>
    HasActiveLeyLinesCenter = 1 << 1,
    /// <summary>2.85y 收缩魔纹圆盘内存在至少一个安全点，可留在纹内。</summary>
    CanStayInLeyLines = 1 << 2,
    /// <summary>魔纹圆心本身在当前/快照后安全（可供 BetweenTheLines 7419 回跳）。</summary>
    IsLeyLinesCenterSafe = 1 << 3,
    /// <summary>从当前位置回到魔纹圆心的 BetweenTheLines 路径安全。</summary>
    IsBetweenTheLinesPathSafe = 1 << 4,
    /// <summary>RecommendedTeleportAllyObjectId 落点及飞行路径安全（可供 AM 155）。</summary>
    IsTeleportLandingSafe = 1 << 5,
    /// <summary>随机引导字段有效（由活跃 ITimelineTurretGuidanceChannel / ITimelineJobScript 引导或实时 S1-S5 分支集合填充）。</summary>
    HasStochasticPrior = 1 << 6,
    /// <summary>本次移动需求仅由非紧急小怪超射程引起，而非致命机制。</summary>
    IsMoveToAddOnly = 1 << 7,
}

/// <summary>
/// 读条职业零分配机动与空间提示（88 字节，自然对齐，zero padding，default 安全降级）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct CasterMobilityHints
{
    // Offset 0..7 (8 B)
    /// <summary>推荐以太步目标队友 ObjectId；0 表示无推荐。</summary>
    public ulong RecommendedTeleportAllyObjectId { get; init; }

    // Offset 8..19 (12 B)
    /// <summary>己方黑魔纹圆心世界坐标 X。</summary>
    public float ActiveLeyLinesCenterX { get; init; }
    /// <summary>己方黑魔纹圆心世界坐标 Z。</summary>
    public float ActiveLeyLinesCenterZ { get; init; }
    /// <summary>黑魔纹有效求解半径（默认 2.85f，视觉/判定硬边界 3.0f）。</summary>
    public float ActiveLeyLinesRadiusYalms { get; init; }

    // Offset 20..27 (8 B)
    /// <summary>推荐滑步/预站位方向单位向量 X。</summary>
    public float PreferredSlidecastDirX { get; init; }
    /// <summary>推荐滑步/预站位方向单位向量 Z。</summary>
    public float PreferredSlidecastDirZ { get; init; }

    // Offset 28..55 (28 B)
    /// <summary>完成必需走位的最小位移距离（yalms）。</summary>
    public float RequiredMoveDistanceYalms { get; init; }
    /// <summary>推荐以太步相对徒步净节省距离（yalms）。</summary>
    public float TeleportGainYalms { get; init; }
    /// <summary>未来随机窗内发生强制走位的概率 p_move ∈ [0, 1]（来自实时分支集合或脚本引导）。</summary>
    public float StochasticMoveProb { get; init; }
    /// <summary>未来随机窗 CVaR-20% 尾部所需瞬发 GCD 当量 q_cvar20（由脚本引导或实时分支计算）。</summary>
    public float StochasticMoveDemandCvarGcds { get; init; }
    /// <summary>此刻落下黑魔纹能完整停留 20s（含纹内微调）的概率 P_LL_20s ∈ [0, 1]。</summary>
    public float StochasticLeyLinesDwellProb { get; init; }
    /// <summary>未来随机窗均值瞬发需求 q_mean（GCD 当量）。</summary>
    public float ExpectedInstantDemandMeanGcds { get; init; }
    /// <summary>未来随机窗 P95 强制位移距离 d_95（yalms）。</summary>
    public float StochasticMoveDistanceP95Yalms { get; init; }

    // Offset 56..83 (28 B)
    /// <summary>距必须启动物理移动的剩余毫秒（-1 表示视界内无强制移动）。</summary>
    public int TimeUntilMandatoryMoveMs { get; init; }
    /// <summary>按当前移速完成必需位移的估算耗时（毫秒）。</summary>
    public int RequiredMoveDurationMs { get; init; }
    /// <summary>当前脚下站位期望安全停留毫秒。</summary>
    public int ExpectedSafeDwellAtCurrentMs { get; init; }
    /// <summary>目标点（或纹内最优边缘点）期望安全停留毫秒。</summary>
    public int ExpectedSafeDwellAtTargetMs { get; init; }
    /// <summary>随机引导对应前瞻窗长度（毫秒）。</summary>
    public int StochasticWindowHorizonMs { get; init; }
    /// <summary>下一确定强制离纹机制截止毫秒（-1 表示无或未知）。</summary>
    public int UpcomingMoveDeadlineMs { get; init; }
    /// <summary>已连续被迫离开黑魔纹圆盘的毫秒数（供 Retrace 确认防抖）。</summary>
    public int LeyLinesDisplacedDurationMs { get; init; }

    // Offset 84..87 (4 B)
    /// <summary>当前帧 4 态机动档位。</summary>
    public CasterMovementRegime Regime { get; init; }
    /// <summary>布尔位掩码。</summary>
    public CasterMobilityFlags Flags { get; init; }
    /// <summary>已规划的滑步棘轮步数（0 / 1 / 2）。</summary>
    public byte SlidecastStepsPlanned { get; init; }
    /// <summary>宿主建议最低保留瞬发数（0 表示由 ACR 或脚本租约控制）。</summary>
    public byte RecommendedInstantFloor { get; init; }

    /// <summary>本帧提示是否可用。</summary>
    public bool IsAvailable => (Flags & CasterMobilityFlags.IsAvailable) != 0;
    /// <summary>是否存在有效黑魔纹圆心坐标。</summary>
    public bool HasActiveLeyLinesCenter => (Flags & CasterMobilityFlags.HasActiveLeyLinesCenter) != 0;
    /// <summary>是否可留在黑魔纹圆盘内。</summary>
    public bool CanStayInLeyLines => (Flags & CasterMobilityFlags.CanStayInLeyLines) != 0;
    /// <summary>魔纹圆心当前/快照后是否安全。</summary>
    public bool IsLeyLinesCenterSafe => (Flags & CasterMobilityFlags.IsLeyLinesCenterSafe) != 0;
    /// <summary>回到魔纹圆心的 BetweenTheLines 路径是否安全。</summary>
    public bool IsBetweenTheLinesPathSafe => (Flags & CasterMobilityFlags.IsBetweenTheLinesPathSafe) != 0;
    /// <summary>推荐以太步落点及路径是否安全。</summary>
    public bool IsTeleportLandingSafe => (Flags & CasterMobilityFlags.IsTeleportLandingSafe) != 0;
    /// <summary>随机引导字段是否有效。</summary>
    public bool HasStochasticPrior => (Flags & CasterMobilityFlags.HasStochasticPrior) != 0;
    /// <summary>本次移动需求是否仅由非紧急小怪超射程引起。</summary>
    public bool IsMoveToAddOnly => (Flags & CasterMobilityFlags.IsMoveToAddOnly) != 0;
}
