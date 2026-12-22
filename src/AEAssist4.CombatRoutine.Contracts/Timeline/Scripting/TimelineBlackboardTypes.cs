using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>时间轴单局跨阶段黑板的定长容量常量。</summary>
public static class TimelineBlackboardLimits
{
    /// <summary>空间地标注册表定长容量。</summary>
    public const int MaxSpatialMarkers = 32;

    /// <summary>数字字节序列通道数（0..7）。</summary>
    public const int MaxSequenceLanes = 8;

    /// <summary>命名字节序列槽位数。</summary>
    public const int MaxNamedSequences = 8;

    /// <summary>每条字节序列最大长度。</summary>
    public const int MaxSequenceLength = 16;

    /// <summary>每类标量/向量键值槽位定长容量。</summary>
    public const int MaxKeySlots = 64;
}

/// <summary>定长 8 槽时间轴空间地标内联栈缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct TimelineSpatialMarkerBuffer8
{
    private TimelineSpatialMarker _element0;
}

/// <summary>定长 32 槽时间轴空间地标内联栈缓冲（匹配 <see cref="TimelineBlackboardLimits.MaxSpatialMarkers"/>，零堆分配）。</summary>
[InlineArray(TimelineBlackboardLimits.MaxSpatialMarkers)]
public struct TimelineSpatialMarkerBuffer32
{
    private TimelineSpatialMarker _element0;
}

/// <summary>
/// 单局内跨阶段持久化的时间轴空间地标记录（供副本机制感知脚本与职业时间轴脚本读写）。
/// </summary>
public readonly struct TimelineSpatialMarker
{
    /// <summary>标签的确定性 64 位 FNV-1a 哈希。</summary>
    public ulong TagHash { get; init; }

    /// <summary>标签名（ASCII 标识，如 "neurolink"）。</summary>
    public string Tag { get; init; }

    /// <summary>关联实体 ObjectId（静态坐标点可为 0）。</summary>
    public ulong EntityId { get; init; }

    /// <summary>实体 DataId。</summary>
    public uint DataId { get; init; }

    /// <summary>世界 XZ 坐标。</summary>
    public Vector2 PosXZ { get; init; }

    /// <summary>记录时的朝向弧度。</summary>
    public float FacingRad { get; init; }

    /// <summary>全局递增生成序号（用于同方位排序稳定性）。</summary>
    public int SpawnOrder { get; init; }

    /// <summary>首次记录时所属阶段 ID。</summary>
    public string PhaseId { get; init; }

    /// <summary>记录时刻（秒）。</summary>
    public float RecordedAtSec { get; init; }

    /// <summary>自定义位标志。</summary>
    public uint Flags { get; init; }
}

/// <summary>
/// 64 位时间轴小队/实体槽位掩码值类型（零堆分配；标准 8 人小队使用低 8 位 0..7）。
/// </summary>
public readonly record struct TimelinePartyBitMask(ulong Bits)
{
    /// <summary>空掩码。</summary>
    public static TimelinePartyBitMask Empty => new(0UL);

    /// <summary>标准 8 人小队全员掩码（位 0..7）。</summary>
    public static TimelinePartyBitMask All8 => new(0xFFUL);

    /// <summary>掩码是否为空。</summary>
    public bool IsEmpty => Bits == 0UL;

    /// <summary>已置位数量。</summary>
    public int Count => BitOperations.PopCount(Bits);

    /// <summary>第一个置位的索引（0..63），为空时返回 -1。</summary>
    public int FirstSetSlot => Bits == 0UL ? -1 : BitOperations.TrailingZeroCount(Bits);

    /// <summary>由单个槽位索引（0..63）构造掩码；越界返回空掩码。</summary>
    public static TimelinePartyBitMask FromSlot(int slot) =>
        (uint)slot < 64u ? new TimelinePartyBitMask(1UL << slot) : Empty;

    /// <summary>判断指定槽位是否已置位。</summary>
    public bool Has(int slot) =>
        (uint)slot < 64u && (Bits & (1UL << slot)) != 0UL;

    /// <summary>返回置位指定槽位后的新掩码。</summary>
    public TimelinePartyBitMask With(int slot) =>
        (uint)slot < 64u ? new TimelinePartyBitMask(Bits | (1UL << slot)) : this;

    /// <summary>返回清除指定槽位后的新掩码。</summary>
    public TimelinePartyBitMask Without(int slot) =>
        (uint)slot < 64u ? new TimelinePartyBitMask(Bits & ~(1UL << slot)) : this;

    /// <summary>判断是否与另一掩码有交集。</summary>
    public bool Overlaps(TimelinePartyBitMask other) => (Bits & other.Bits) != 0UL;

    /// <summary>判断是否包含另一掩码的全部位。</summary>
    public bool Includes(TimelinePartyBitMask other) => (Bits & other.Bits) == other.Bits;

    /// <summary>按位或。</summary>
    public static TimelinePartyBitMask operator |(TimelinePartyBitMask a, TimelinePartyBitMask b) => new(a.Bits | b.Bits);

    /// <summary>按位与。</summary>
    public static TimelinePartyBitMask operator &(TimelinePartyBitMask a, TimelinePartyBitMask b) => new(a.Bits & b.Bits);

    /// <summary>按位异或。</summary>
    public static TimelinePartyBitMask operator ^(TimelinePartyBitMask a, TimelinePartyBitMask b) => new(a.Bits ^ b.Bits);

    /// <summary>按位取反。</summary>
    public static TimelinePartyBitMask operator ~(TimelinePartyBitMask a) => new(~a.Bits);
}

/// <summary>时间轴单局黑板的变更事件类别。</summary>
public enum TimelineBlackboardChangeKind : byte
{
    /// <summary>离散字符串变量写入。</summary>
    Variable = 0,

    /// <summary>布尔标志写入。</summary>
    Flag = 1,

    /// <summary>64 位整数写入。</summary>
    Int = 2,

    /// <summary>单精度浮点写入。</summary>
    Float = 3,

    /// <summary>XZ 二维向量写入。</summary>
    Vec2 = 4,

    /// <summary>实体 ObjectId 写入。</summary>
    EntityId = 5,

    /// <summary>小队位掩码写入。</summary>
    Mask = 6,

    /// <summary>空间地标新增/更新/移除。</summary>
    Spatial = 7,

    /// <summary>字节序列压入/弹出/清空。</summary>
    Sequence = 8,

    /// <summary>Run 代次变更触发整体清空。</summary>
    Reset = 9,
}

/// <summary>时间轴单局黑板的低频边沿变更事件载荷（值类型，零堆分配）。</summary>
public readonly struct TimelineBlackboardChangeEvent
{
    /// <summary>事件发生时所属的 Run 代次。</summary>
    public long RunGeneration { get; init; }

    /// <summary>变更类别。</summary>
    public TimelineBlackboardChangeKind Kind { get; init; }

    /// <summary>写入来源标识（如 "enc"、"host"）。</summary>
    public string Source { get; init; }

    /// <summary>键的 64 位 FNV-1a 哈希（Reset 或纯通道号操作可为 0）。</summary>
    public ulong KeyHash { get; init; }

    /// <summary>键名或标签名（纯哈希写入时可为空字符串）。</summary>
    public string Key { get; init; }

    /// <summary>字符串载荷（Variable 写入或 Spatial 阶段信息）。</summary>
    public string? StringValue { get; init; }

    /// <summary>布尔载荷（Flag 写入）。</summary>
    public bool BoolValue { get; init; }

    /// <summary>64 位整数载荷（Int 写入或序列长度/地标序号）。</summary>
    public long IntValue { get; init; }

    /// <summary>浮点载荷（Float 写入）。</summary>
    public float FloatValue { get; init; }

    /// <summary>二维坐标载荷（Vec2 或 Spatial 写入）。</summary>
    public Vector2 Vec2Value { get; init; }

    /// <summary>64 位无符号整数载荷（EntityId、Mask 位图或 Spatial.EntityId）。</summary>
    public ulong UInt64Value { get; init; }

    /// <summary>数字序列通道号（0..7；非数字通道时为 -1）。</summary>
    public int SequenceLane { get; init; }

    /// <summary>序列压入或弹出的字节值。</summary>
    public byte SequenceByte { get; init; }

    /// <summary>是否为移除或清空操作。</summary>
    public bool Removed { get; init; }
}
