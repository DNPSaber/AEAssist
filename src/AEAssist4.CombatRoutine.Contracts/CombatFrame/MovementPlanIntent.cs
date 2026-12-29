using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>单段未来强制位移的语义标志。</summary>
[Flags]
public enum MovementSegmentFlags : ushort
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>必须连续移动完成，不可分段停下读条。</summary>
    ContinuousRequired = 1 << 0,
    /// <summary>位移窗口与 Boss 不可选中/上天时段重叠。</summary>
    OverlapsUntargetable = 1 << 1,
    /// <summary>位移仅因追击小怪超出射程引起，并非致命机制。</summary>
    IsAddRangeOnly = 1 << 2,
    /// <summary>位移源自未揭晓随机分支先验。</summary>
    IsStochastic = 1 << 3,
    /// <summary>后续波次前瞻位移段（Stage +1/+2 预测移动）。</summary>
    IsFutureLookahead = 1 << 4,
    /// <summary>该段位移建议或需要冲刺覆盖。</summary>
    RequiresSprint = 1 << 5,
}

/// <summary>当前与前瞻目标可选中状态位掩码。</summary>
[Flags]
public enum TargetabilityFlags : byte
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>当前帧存在有效可攻击目标。</summary>
    HasValidTarget = 1 << 0,
    /// <summary>前瞻视界内即将进入不可选中/上天窗口。</summary>
    UntargetableSoon = 1 << 1,
    /// <summary>当前帧处于不可选中/上天窗口。</summary>
    CurrentlyUntargetable = 1 << 2,
}

/// <summary>移动计划意图总体标志位掩码。</summary>
[Flags]
public enum MovementIntentFlags : ushort
{
    /// <summary>无标志。</summary>
    None = 0,
    /// <summary>本帧移动计划意图已由活跃求解器填充。</summary>
    IsAvailable = 1 << 0,
    /// <summary>包含随机分支或概率加权位移段。</summary>
    HasStochasticBranches = 1 << 1,
    /// <summary>The host is driving a confirmed stack approach without manual input.</summary>
    IsAutoStackApproach = 1 << 2,
}

/// <summary>
/// 单段未来位移需求（24 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct MovementSegment
{
    // Offset 0..3 (4 B)
    /// <summary>允许开始位移的最早相对毫秒（相对当前帧）。</summary>
    public int StartEarliestMs { get; init; }

    // Offset 4..7 (4 B)
    /// <summary>必须完成位移的截止相对毫秒（相对当前帧）。</summary>
    public int DeadlineMs { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>需要移动的距离（yalms）。</summary>
    public float DistanceYalms { get; init; }

    // Offset 12..15 (4 B)
    /// <summary>段内允许单次停步读条的最大毫秒数（0 表示不能停）。</summary>
    public int MaxSingleStopMs { get; init; }

    // Offset 16..19 (4 B)
    /// <summary>该位移段实际发生的概率 ∈ [0, 1]。</summary>
    public float Probability { get; init; }

    // Offset 20..21 (2 B)
    /// <summary>关联的随机分支位掩码（确定性位移为 0）。</summary>
    public ushort BranchMask { get; init; }

    // Offset 22..23 (2 B)
    /// <summary>位移段语义标志。</summary>
    public MovementSegmentFlags Flags { get; init; }
}

/// <summary>
/// 固定容量为 4 的位移段内联数组缓冲区（96 字节，零堆分配）。
/// </summary>
[InlineArray(MovementPlanIntent.MaxSegments)]
[StructLayout(LayoutKind.Sequential)]
public struct MovementSegmentBuffer4 : IEquatable<MovementSegmentBuffer4>
{
    private MovementSegment _element0;

    /// <summary>按元素比较两个缓冲区（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public readonly bool Equals(MovementSegmentBuffer4 other)
    {
        for (var i = 0; i < MovementPlanIntent.MaxSegments; i++)
        {
            if (this[i] != other[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public readonly override bool Equals(object? obj) => obj is MovementSegmentBuffer4 other && Equals(other);

    /// <inheritdoc />
    public readonly override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < MovementPlanIntent.MaxSegments; i++)
            hash.Add(this[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(MovementSegmentBuffer4 left, MovementSegmentBuffer4 right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(MovementSegmentBuffer4 left, MovementSegmentBuffer4 right) => !left.Equals(right);
}

/// <summary>
/// 宿主向 ACR 发布的多段移动计划与可选中前瞻意图（严格 112 字节，零堆分配，default 安全降级）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct MovementPlanIntent : IEquatable<MovementPlanIntent>
{
    /// <summary>内联位移段最大容量。</summary>
    public const int MaxSegments = 4;

    // Offset 0..3 (4 B)
    /// <summary>距下次进入不可选中/上天窗口的相对毫秒（-1 表示未知或视界内无上天）。</summary>
    public int NextUntargetableInMs { get; init; }

    // Offset 4..7 (4 B)
    /// <summary>下次不可选中/上天窗口预计持续毫秒（0 表示未知或无上天）。</summary>
    public int NextUntargetableDurationMs { get; init; }

    // Offset 8..11 (4 B)
    /// <summary>本意图覆盖的前瞻时间视界毫秒。</summary>
    public int HorizonMs { get; init; }

    // Offset 12 (1 B)
    /// <summary>有效位移段数量（0..4）。</summary>
    public byte SegmentCount { get; init; }

    // Offset 13 (1 B)
    /// <summary>目标可选中状态位掩码。</summary>
    public TargetabilityFlags TargetabilityFlags { get; init; }

    // Offset 14..15 (2 B)
    /// <summary>移动计划意图总体标志。</summary>
    public MovementIntentFlags IntentFlags { get; init; }

    // Offset 16..111 (96 B)
    /// <summary>内联位移段缓冲区（最多 4 段，每段 24 字节）。</summary>
    public MovementSegmentBuffer4 Segments { get; init; }

    /// <summary>本帧移动计划意图是否可用。</summary>
    public bool IsAvailable => (IntentFlags & MovementIntentFlags.IsAvailable) != 0;

    /// <summary>是否包含随机分支位移段。</summary>
    public bool HasStochasticBranches => (IntentFlags & MovementIntentFlags.HasStochasticBranches) != 0;

    /// <summary>当前帧是否存在有效可攻击目标。</summary>
    public bool HasValidTarget => (TargetabilityFlags & TargetabilityFlags.HasValidTarget) != 0;

    /// <summary>前瞻视界内是否即将进入不可选中/上天窗口。</summary>
    public bool UntargetableSoon => (TargetabilityFlags & TargetabilityFlags.UntargetableSoon) != 0;

    /// <summary>当前帧是否处于不可选中/上天窗口。</summary>
    public bool CurrentlyUntargetable => (TargetabilityFlags & TargetabilityFlags.CurrentlyUntargetable) != 0;

    /// <summary>按索引读取位移段（零堆分配）。</summary>
    public MovementSegment GetSegment(int index)
    {
        if ((uint)index >= MaxSegments)
            throw new ArgumentOutOfRangeException(nameof(index));
        return Segments[index];
    }

    /// <summary>
    /// 使用给定最多 4 段位移构造 <see cref="MovementPlanIntent"/>（零堆分配）。
    /// </summary>
    public static MovementPlanIntent Create(
        int nextUntargetableInMs,
        int nextUntargetableDurationMs,
        int horizonMs,
        TargetabilityFlags targetabilityFlags,
        MovementIntentFlags intentFlags,
        ReadOnlySpan<MovementSegment> segments)
    {
        var count = Math.Min(segments.Length, MaxSegments);
        MovementSegmentBuffer4 buffer = default;
        for (int i = 0; i < count; i++)
            buffer[i] = segments[i];

        return new MovementPlanIntent
        {
            NextUntargetableInMs = nextUntargetableInMs,
            NextUntargetableDurationMs = nextUntargetableDurationMs,
            HorizonMs = horizonMs,
            SegmentCount = (byte)count,
            TargetabilityFlags = targetabilityFlags,
            IntentFlags = intentFlags,
            Segments = buffer,
        };
    }

    /// <summary>按字段比较两个移动计划意图（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public bool Equals(MovementPlanIntent other)
    {
        if (NextUntargetableInMs != other.NextUntargetableInMs
            || NextUntargetableDurationMs != other.NextUntargetableDurationMs
            || HorizonMs != other.HorizonMs
            || SegmentCount != other.SegmentCount
            || TargetabilityFlags != other.TargetabilityFlags
            || IntentFlags != other.IntentFlags)
        {
            return false;
        }

        var count = Math.Min((int)SegmentCount, MaxSegments);
        for (var i = 0; i < count; i++)
        {
            if (Segments[i] != other.Segments[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is MovementPlanIntent other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(NextUntargetableInMs);
        hash.Add(NextUntargetableDurationMs);
        hash.Add(HorizonMs);
        hash.Add(SegmentCount);
        hash.Add(TargetabilityFlags);
        hash.Add(IntentFlags);
        var count = Math.Min((int)SegmentCount, MaxSegments);
        for (var i = 0; i < count; i++)
            hash.Add(Segments[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(MovementPlanIntent left, MovementPlanIntent right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(MovementPlanIntent left, MovementPlanIntent right) => !left.Equals(right);
}
