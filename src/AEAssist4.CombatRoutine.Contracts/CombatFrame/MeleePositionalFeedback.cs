using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>Boss 周围四个身位扇区的可达/安全位掩码。</summary>
[Flags]
public enum PositionalSectorMask : byte
{
    /// <summary>无可用扇区。</summary>
    None = 0,
    /// <summary>背面扇区（相对面向 ±135°..180°）。</summary>
    Rear = 1 << 0,
    /// <summary>左翼侧面扇区（相对面向 +45°..+135°）。</summary>
    LeftFlank = 1 << 1,
    /// <summary>右翼侧面扇区（相对面向 -135°..-45°）。</summary>
    RightFlank = 1 << 2,
    /// <summary>正面扇区（相对面向 -45°..+45°）。</summary>
    Front = 1 << 3,
    /// <summary>任意侧面扇区（左翼或右翼）。</summary>
    Flank = LeftFlank | RightFlank,
    /// <summary>全部四个方向扇区。</summary>
    All = Rear | Flank | Front,
}

/// <summary><see cref="PositionalSectorMask"/> 与单字节身位常量（0=无, 1=背, 2=侧, 3=正）之间的纯静态换算辅助。</summary>
public static class PositionalSectorMaskExtensions
{
    /// <summary>将单字节身位常量映射为对应的 <see cref="PositionalSectorMask"/> 位掩码。</summary>
    public static PositionalSectorMask FromSide(byte side) => side switch
    {
        1 => PositionalSectorMask.Rear,
        2 => PositionalSectorMask.Flank,
        3 => PositionalSectorMask.Front,
        _ => PositionalSectorMask.None,
    };

    /// <summary>判断扇区掩码是否满足给定单字节身位要求（侧面仅需左翼或右翼任一安全即成立）。</summary>
    public static bool ContainsSide(this PositionalSectorMask mask, byte side)
    {
        var required = FromSide(side);
        return required != PositionalSectorMask.None && (mask & required) != 0;
    }
}

/// <summary>近战身位受限或无法通过走位满足的主要原因分类。</summary>
public enum PositionalLockReason : byte
{
    /// <summary>无限制。</summary>
    None = 0,
    /// <summary>当前地面活跃危险区封锁了目标身位。</summary>
    ActiveHazard = 1,
    /// <summary>未来即将判定的预警危险区封锁了目标身位。</summary>
    FutureHazard = 2,
    /// <summary>强制机制槽位（分摊/分散/引导/连线）硬约束覆盖了身位目标。</summary>
    HardConstraintSlot = 3,
    /// <summary>目标背面或侧面位于场地墙外或不可行走边界之外。</summary>
    ArenaWall = 4,
    /// <summary>定向格挡/反击护盾限制了可攻击扇区。</summary>
    DirectionalParry = 5,
    /// <summary>凝视/背对机制约束了站位或朝向。</summary>
    Gaze = 6,
    /// <summary>击退机制约束了当前站位。</summary>
    Knockback = 7,
    /// <summary>副本或职业时间轴显式声明了身位锁定窗口。</summary>
    Timeline = 8,
    /// <summary>目标本身为全向无身位（Boss 目标圈无前后左右区分）。</summary>
    BossOmnidirectional = 9,
}

/// <summary>宿主全局真北规划器输出给近战 ACR 与兜底调度器的协同指令模式。</summary>
public enum TrueNorthDirectiveMode : byte
{
    /// <summary>无指令：由消费方按既有反应式/常规逻辑判定。</summary>
    None = 0,
    /// <summary>暂缓真北：机制避险模块正在走位且预计能在落点前及时到位。</summary>
    HoldMechanicsWillArrive = 1,
    /// <summary>暂缓真北：当前层数已为即将到来的高价值硬锁窗口保留。</summary>
    HoldReservedForUpcomingLock = 2,
    /// <summary>立即按末段插槽窗口开启真北（尽可能延长 10s 覆盖后续身位）。</summary>
    WeaveNow = 3,
    /// <summary>提前穿插开启真北（锁窗已确定且插槽拥挤，首插槽即可交出以避免被爆发能力技饿死）。</summary>
    EarlyWeaveNow = 4,
    /// <summary>抑制自动真北（目标全向、几何全向、即将停手或时间轴策略抑制）。</summary>
    SuppressDowntimeOrOmni = 5,
}

/// <summary>宿主与机制模块反馈给近战 ACR 的身位可行性标志位掩码。</summary>
[Flags]
public enum MeleePositionalFeedbackFlags : ushort
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>本帧反馈已由活跃宿主规划器或机制模块填充。</summary>
    IsAvailable = 1 << 0,
    /// <summary>机制避险模块当前正主动朝目标身位走位。</summary>
    IsActivelyMovingToPositional = 1 << 1,
    /// <summary>目标为挂墙 Boss 或几何全向（无有效背/侧可行走区）。</summary>
    IsWallOrGeometricallyOmni = 1 << 2,
    /// <summary>当前窗口已由活跃真北状态或已承诺开启的真北覆盖。</summary>
    TrueNorthActiveOrCommitted = 1 << 3,
    /// <summary>机制模块当前正在无身位填充 GCD 期间向后续身位预站位。</summary>
    IsPrePositioningNextSlot = 1 << 4,
    /// <summary>备选身位分支安全可达，ACR 可零真北无损重排。</summary>
    CanReorderSafely = 1 << 5,
    /// <summary>前瞻视界内存在即将到来的硬身位锁定窗口。</summary>
    HasUpcomingHardLock = 1 << 6,
}

/// <summary>
/// 宿主与机制模块向近战 ACR 发布的零分配身位可行性与真北指令反馈（40 字节，自然对齐，default 安全降级）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MeleePositionalFeedback
{
    // Offset 0..7 (8 B)
    /// <summary>本帧反馈对应的目标实体 ObjectId（0 表示无目标）。</summary>
    public ulong TargetObjectId { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>按当前移速与路径抵达主身位所需估算毫秒（-1 表示不可达/被封锁，0 表示已在目标扇区或不可用）。</summary>
    public int TimeToReachRequiredMs { get; init; }

    // Offset 12..15 (4 B)
    /// <summary>按当前移速与路径抵达备选身位所需估算毫秒（-1 表示不可达或无备选身位）。</summary>
    public int TimeToReachAlternateMs { get; init; }

    // Offset 16..19 (4 B)
    /// <summary>距下一次身位锁定窗口开始的相对毫秒（-1 表示视界内无已知锁窗）。</summary>
    public int NextPositionalLockInMs { get; init; }

    // Offset 20..23 (4 B)
    /// <summary>下一次身位锁定窗口的预计持续毫秒（0 表示无已知锁窗）。</summary>
    public int NextPositionalLockDurationMs { get; init; }

    // Offset 24..25 (2 B)
    /// <summary>反馈布尔状态标志位掩码。</summary>
    public MeleePositionalFeedbackFlags Flags { get; init; }

    // Offset 26 (1 B)
    /// <summary>当前时刻各身位扇区的安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsNowMask { get; init; }

    // Offset 27 (1 B)
    /// <summary>下一身位落点时刻各身位扇区的预测安全可达掩码。</summary>
    public PositionalSectorMask SafeSectorsAtNextPosMask { get; init; }

    // Offset 28 (1 B)
    /// <summary>当前或迫近身位锁定的主要原因分类。</summary>
    public PositionalLockReason LockReason { get; init; }

    // Offset 29 (1 B)
    /// <summary>机制侧推荐的优先身位分支（0=无建议, 1=背, 2=侧；用于引导 ACR 安全重排）。</summary>
    public byte RecommendedSide { get; init; }

    // Offset 30 (1 B)
    /// <summary>全局真北规划器输出的真北协同指令模式。</summary>
    public TrueNorthDirectiveMode TrueNorthDirective { get; init; }

    // Offset 31 (1 B)
    /// <summary>规划器当前为后续硬锁窗口保留的真北充能层数（0..2）。</summary>
    public byte ReservedTrueNorthCharges { get; init; }

    // Offset 32 (1 B)
    /// <summary>宿主最终采纳并向机制/浮层/IPC 广播的有效期望身位（0=无, 1=背, 2=侧）。</summary>
    public byte EffectiveDesiredSide { get; init; }

    // Offset 33 (1 B)
    /// <summary>下一个实际身位落点（<see cref="HorizonPositionalEtaMs"/>）处各身位扇区的预测安全可达掩码（含落点驻留安全窗）。</summary>
    public PositionalSectorMask SafeSectorsAtHorizonMask { get; init; }

    // Offset 34 (1 B)
    /// <summary>前瞻视界内（含 Step[0] 为非身位起手分支时）推荐优先选择的后续身位分支（0=无建议, 1=背, 2=侧）。</summary>
    public byte HorizonRecommendedSide { get; init; }

    // Offset 35 (1 B)
    /// <summary>前瞻身位计划 Steps[0..7] 各自在落点时刻安全可达的 8 位位掩码（bit i 置 1 表示第 i 步安全可达）。</summary>
    public byte StepSafeMask { get; init; }

    // Offset 36..37 (2 B)
    /// <summary><see cref="SafeSectorsAtHorizonMask"/> 对应的下一个实际身位落点预计毫秒（钳位至 <see cref="ushort.MaxValue"/>）。</summary>
    public ushort HorizonPositionalEtaMs { get; init; }

    // Tail padding 38..39 (2 B, natural 8-byte struct alignment -> 40 B total)

    /// <summary>空反馈默认值（<see cref="IsAvailable"/> 为 false，消费方安全降级）。</summary>
    public static MeleePositionalFeedback None => default;

    /// <summary>本帧近战身位反馈是否可用。</summary>
    public bool IsAvailable => (Flags & MeleePositionalFeedbackFlags.IsAvailable) != 0;

    /// <summary>机制避险模块当前是否正在主动朝身位移动。</summary>
    public bool IsActivelyMovingToPositional => (Flags & MeleePositionalFeedbackFlags.IsActivelyMovingToPositional) != 0;

    /// <summary>目标是否为挂墙 Boss 或几何全向。</summary>
    public bool IsWallOrGeometricallyOmni => (Flags & MeleePositionalFeedbackFlags.IsWallOrGeometricallyOmni) != 0;

    /// <summary>当前窗口是否已由活跃或承诺真北覆盖。</summary>
    public bool TrueNorthActiveOrCommitted => (Flags & MeleePositionalFeedbackFlags.TrueNorthActiveOrCommitted) != 0;

    /// <summary>机制模块当前是否正在向后续身位预站位。</summary>
    public bool IsPrePositioningNextSlot => (Flags & MeleePositionalFeedbackFlags.IsPrePositioningNextSlot) != 0;

    /// <summary>是否允许安全重排至备选身位分支。</summary>
    public bool CanReorderSafely => (Flags & MeleePositionalFeedbackFlags.CanReorderSafely) != 0;

    /// <summary>前瞻视界内是否存在硬身位锁定窗口。</summary>
    public bool HasUpcomingHardLock => (Flags & MeleePositionalFeedbackFlags.HasUpcomingHardLock) != 0;

    /// <summary>判断给定单字节身位在当前时刻是否安全可达。</summary>
    public bool IsSideSafeNow(byte side) => SafeSectorsNowMask.ContainsSide(side);

    /// <summary>判断给定单字节身位在下一身位落点时刻是否预测安全可达。</summary>
    public bool IsSideSafeAtNextPos(byte side) => SafeSectorsAtNextPosMask.ContainsSide(side);

    /// <summary>判断给定单字节身位在下一个实际身位前瞻落点时刻是否预测安全可达。</summary>
    public bool IsSideSafeAtHorizon(byte side) => SafeSectorsAtHorizonMask.ContainsSide(side);

    /// <summary>判断前瞻计划第 <paramref name="index"/> 步（0..7）在落点时刻是否预测安全可达。</summary>
    public bool IsStepSafe(int index) => (uint)index < MeleePositionalPlan.MaxSteps && (StepSafeMask & (1 << index)) != 0;
}
