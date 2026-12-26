using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>时间轴对全局真北规划器的充能调度软策略模式。</summary>
public enum TimelineTrueNorthPolicy : byte
{
    /// <summary>默认：由全局真北规划器按实时可行性与时间轴锁窗均衡调度。</summary>
    Default = 0,
    /// <summary>保守：优先保留充能给未来高价值锁窗，仅在防溢出或高威力窗口交出。</summary>
    Conserve = 1,
    /// <summary>激进：更积极消耗多余充能覆盖次优身位。</summary>
    Greedy = 2,
    /// <summary>抑制：禁止自动触发真北（例如即将停手、全向阶段或特殊机制期间）。</summary>
    Suppress = 3,
}

/// <summary>时间轴声明的近战身位锁定范围模式。</summary>
public enum PositionalLockMode : byte
{
    /// <summary>任意身位（背与侧）均可能受限。</summary>
    AnyLocked = 0,
    /// <summary>仅背面身位受限（如挂墙或背后危险区）。</summary>
    RearLocked = 1,
    /// <summary>仅侧面身位受限（如两侧半场刀）。</summary>
    FlankLocked = 2,
    /// <summary>仅正面安全（如强制正面集合或面对面向机制，背与侧皆锁定）。</summary>
    FrontOnly = 3,
}

/// <summary>
/// 时间轴提交的单条近战身位锁定窗口（24 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct TimelinePositionalLockWindow
{
    /// <summary>构造一条近战身位锁定窗口。</summary>
    /// <param name="startPhaseOffsetMs">相对所属阶段（或战斗起点）的起始毫秒。</param>
    /// <param name="durationMs">锁窗持续毫秒。</param>
    /// <param name="mode">身位锁定模式。</param>
    /// <param name="requiredCharges">期望覆盖该锁窗所需的真北充能层数。</param>
    /// <param name="potencyWeight">该锁窗对应的威力优先级权重。</param>
    /// <param name="phaseBound">是否绑定当前阶段边界（切阶段自动清除）。</param>
    public TimelinePositionalLockWindow(
        long startPhaseOffsetMs,
        long durationMs,
        PositionalLockMode mode = PositionalLockMode.AnyLocked,
        byte requiredCharges = 1,
        ushort potencyWeight = 100,
        bool phaseBound = true)
    {
        StartPhaseOffsetMs = startPhaseOffsetMs;
        DurationMs = durationMs;
        PotencyWeight = potencyWeight;
        Mode = mode;
        RequiredCharges = requiredCharges;
        PhaseBound = phaseBound;
    }

    // Offset 0..7 (8 B)
    /// <summary>相对当前阶段（或战斗起点）的锁窗起始毫秒。</summary>
    public long StartPhaseOffsetMs { get; init; }

    // Offset 8..15 (8 B)
    /// <summary>锁窗预计持续毫秒。</summary>
    public long DurationMs { get; init; }

    // Offset 16..17 (2 B)
    /// <summary>锁窗对应的威力优先级权重（默认 100）。</summary>
    public ushort PotencyWeight { get; init; }

    // Offset 18 (1 B)
    /// <summary>身位锁定范围模式。</summary>
    public PositionalLockMode Mode { get; init; }

    // Offset 19 (1 B)
    /// <summary>期望覆盖该锁窗所需的真北充能层数。</summary>
    public byte RequiredCharges { get; init; }

    // Offset 20 (1 B)
    /// <summary>是否绑定当前阶段边界（切阶段自动清除）。</summary>
    public bool PhaseBound { get; init; }

    // Tail padding 21..23 (3 B, natural 8-byte alignment -> 24 B total)

    /// <summary>锁窗结束的相对阶段偏移毫秒（防溢出夹紧）。</summary>
    public long EndPhaseOffsetMs =>
        DurationMs > 0
            ? (StartPhaseOffsetMs >= 0
                ? StartPhaseOffsetMs + Math.Min(long.MaxValue - StartPhaseOffsetMs, DurationMs)
                : StartPhaseOffsetMs + DurationMs)
            : StartPhaseOffsetMs;

    /// <summary>该锁窗条目是否有效（持续时长大于 0）。</summary>
    public bool IsActive => DurationMs > 0;
}

/// <summary>
/// 时间轴提交的单条真北充能保留约束（16 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly record struct TimelineTrueNorthReservation
{
    /// <summary>构造一条真北充能保留约束。</summary>
    /// <param name="minCharges">最低需保留的真北充能层数（通常为 1 或 2）。</param>
    /// <param name="untilPhaseOffsetMs">保留截止的阶段内偏移毫秒（0 表示整个当前阶段/直到清除）。</param>
    /// <param name="priorityPotency">保留门槛对应的威力权重。</param>
    /// <param name="phaseBound">是否绑定当前阶段边界（切阶段自动清除）。</param>
    public TimelineTrueNorthReservation(
        byte minCharges = 1,
        long untilPhaseOffsetMs = 0,
        ushort priorityPotency = 100,
        bool phaseBound = true)
    {
        UntilPhaseOffsetMs = untilPhaseOffsetMs;
        PriorityPotency = priorityPotency;
        MinCharges = minCharges;
        PhaseBound = phaseBound;
    }

    // Offset 0..7 (8 B)
    /// <summary>保留截止的阶段内偏移毫秒（0 表示持续至当前阶段结束或手动重置）。</summary>
    public long UntilPhaseOffsetMs { get; init; }

    // Offset 8..9 (2 B)
    /// <summary>保留门槛对应的威力权重（默认 100）。</summary>
    public ushort PriorityPotency { get; init; }

    // Offset 10 (1 B)
    /// <summary>最低需保留的真北充能层数。</summary>
    public byte MinCharges { get; init; }

    // Offset 11 (1 B)
    /// <summary>是否绑定当前阶段边界（切阶段自动清除）。</summary>
    public bool PhaseBound { get; init; }

    // Tail padding 12..15 (4 B, natural 8-byte alignment -> 16 B total)

    /// <summary>该保留约束是否有效（至少保留 1 层）。</summary>
    public bool IsActive => MinCharges > 0;
}

/// <summary>
/// 固定容量为 8 的身位锁定窗口内联数组缓冲区（192 字节，零堆分配）。
/// </summary>
[InlineArray(TimelinePositionalGuidanceSnapshot.MaxLockWindows)]
[StructLayout(LayoutKind.Sequential)]
public struct TimelinePositionalLockWindowBuffer8 : IEquatable<TimelinePositionalLockWindowBuffer8>
{
    private TimelinePositionalLockWindow _element0;

    /// <summary>按元素比较两个缓冲区（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public readonly bool Equals(TimelinePositionalLockWindowBuffer8 other)
    {
        for (var i = 0; i < TimelinePositionalGuidanceSnapshot.MaxLockWindows; i++)
        {
            if (this[i] != other[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public readonly override bool Equals(object? obj) => obj is TimelinePositionalLockWindowBuffer8 other && Equals(other);

    /// <inheritdoc />
    public readonly override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < TimelinePositionalGuidanceSnapshot.MaxLockWindows; i++)
            hash.Add(this[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(TimelinePositionalLockWindowBuffer8 left, TimelinePositionalLockWindowBuffer8 right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(TimelinePositionalLockWindowBuffer8 left, TimelinePositionalLockWindowBuffer8 right) => !left.Equals(right);
}

/// <summary>
/// 固定容量为 4 的真北充能保留约束内联数组缓冲区（64 字节，零堆分配）。
/// </summary>
[InlineArray(TimelinePositionalGuidanceSnapshot.MaxReservations)]
[StructLayout(LayoutKind.Sequential)]
public struct TimelineTrueNorthReservationBuffer4 : IEquatable<TimelineTrueNorthReservationBuffer4>
{
    private TimelineTrueNorthReservation _element0;

    /// <summary>按元素比较两个缓冲区（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public readonly bool Equals(TimelineTrueNorthReservationBuffer4 other)
    {
        for (var i = 0; i < TimelinePositionalGuidanceSnapshot.MaxReservations; i++)
        {
            if (this[i] != other[i])
                return false;
        }
        return true;
    }

    /// <inheritdoc />
    public readonly override bool Equals(object? obj) => obj is TimelineTrueNorthReservationBuffer4 other && Equals(other);

    /// <inheritdoc />
    public readonly override int GetHashCode()
    {
        var hash = new HashCode();
        for (var i = 0; i < TimelinePositionalGuidanceSnapshot.MaxReservations; i++)
            hash.Add(this[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(TimelineTrueNorthReservationBuffer4 left, TimelineTrueNorthReservationBuffer4 right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(TimelineTrueNorthReservationBuffer4 left, TimelineTrueNorthReservationBuffer4 right) => !left.Equals(right);
}

/// <summary>
/// 时间轴向全局真北规划器发布的零分配身位与真北引导只读快照（严格 280 字节，自然对齐，零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
public readonly struct TimelinePositionalGuidanceSnapshot : IEquatable<TimelinePositionalGuidanceSnapshot>
{
    /// <summary>内联身位锁窗最大容量。</summary>
    public const int MaxLockWindows = 8;

    /// <summary>内联真北充能保留约束最大容量。</summary>
    public const int MaxReservations = 4;

    // Offset 0..7 (8 B)
    /// <summary>当前真北策略覆写的过期时间戳（毫秒；未激活或过期时为 0）。</summary>
    public long PolicyExpiresAtMs { get; init; }

    // Offset 8..15 (8 B)
    /// <summary>该快照所属时间轴运行代次。</summary>
    public long RunGeneration { get; init; }

    // Offset 16 (1 B)
    /// <summary>当前生效的真北调度软策略模式。</summary>
    public TimelineTrueNorthPolicy Policy { get; init; }

    // Offset 17 (1 B)
    /// <summary>当前真北策略覆写是否绑定阶段边界。</summary>
    public bool PolicyPhaseBound { get; init; }

    // Offset 18 (1 B)
    /// <summary>有效身位锁定窗口数量（0..8）。</summary>
    public byte LockWindowCount { get; init; }

    // Offset 19 (1 B)
    /// <summary>有效真北保留约束数量（0..4）。</summary>
    public byte ReservationCount { get; init; }

    // Offset 20..23 (4 B)
    /// <summary>显式对齐保留字段，确保内联数组起始于 24 字节对齐边界且总长严格 280 字节。</summary>
    public int Reserved { get; init; }

    // Offset 24..215 (192 B)
    /// <summary>内联身位锁定窗口缓冲区（最多 8 条，每条 24 字节）。</summary>
    public TimelinePositionalLockWindowBuffer8 LockWindows { get; init; }

    // Offset 216..279 (64 B)
    /// <summary>内联真北充能保留约束缓冲区（最多 4 条，每条 16 字节）。</summary>
    public TimelineTrueNorthReservationBuffer4 Reservations { get; init; }

    /// <summary>空引导快照默认值。</summary>
    public static TimelinePositionalGuidanceSnapshot Empty => default;

    /// <summary>快照中是否存在任何活跃引导（非默认策略、锁窗或保留约束）。</summary>
    public bool HasGuidance => Policy != TimelineTrueNorthPolicy.Default || LockWindowCount > 0 || ReservationCount > 0;

    /// <summary>按索引读取身位锁定窗口（0..7，越界抛异常，零堆分配）。</summary>
    public TimelinePositionalLockWindow GetLockWindow(int index)
    {
        if ((uint)index >= MaxLockWindows)
            throw new ArgumentOutOfRangeException(nameof(index));
        return LockWindows[index];
    }

    /// <summary>按索引读取真北充能保留约束（0..3，越界抛异常，零堆分配）。</summary>
    public TimelineTrueNorthReservation GetReservation(int index)
    {
        if ((uint)index >= MaxReservations)
            throw new ArgumentOutOfRangeException(nameof(index));
        return Reservations[index];
    }

    /// <summary>构造一份零分配的时间轴身位与真北引导快照。</summary>
    public static TimelinePositionalGuidanceSnapshot Create(
        TimelineTrueNorthPolicy policy,
        long policyExpiresAtMs,
        bool policyPhaseBound,
        long runGeneration,
        ReadOnlySpan<TimelinePositionalLockWindow> lockWindows,
        ReadOnlySpan<TimelineTrueNorthReservation> reservations)
    {
        var lockCount = Math.Min(lockWindows.Length, MaxLockWindows);
        TimelinePositionalLockWindowBuffer8 lockBuffer = default;
        for (var i = 0; i < lockCount; i++)
            lockBuffer[i] = lockWindows[i];

        var resCount = Math.Min(reservations.Length, MaxReservations);
        TimelineTrueNorthReservationBuffer4 resBuffer = default;
        for (var i = 0; i < resCount; i++)
            resBuffer[i] = reservations[i];

        return new TimelinePositionalGuidanceSnapshot
        {
            PolicyExpiresAtMs = policyExpiresAtMs,
            RunGeneration = runGeneration,
            Policy = policy,
            PolicyPhaseBound = policyPhaseBound,
            LockWindowCount = (byte)lockCount,
            ReservationCount = (byte)resCount,
            Reserved = 0,
            LockWindows = lockBuffer,
            Reservations = resBuffer,
        };
    }

    /// <summary>按字段及有效条目比较两份引导快照（零堆分配，避免 InlineArray 内建 Equals 抛 NotSupportedException）。</summary>
    public bool Equals(TimelinePositionalGuidanceSnapshot other)
    {
        if (PolicyExpiresAtMs != other.PolicyExpiresAtMs
            || RunGeneration != other.RunGeneration
            || Policy != other.Policy
            || PolicyPhaseBound != other.PolicyPhaseBound
            || LockWindowCount != other.LockWindowCount
            || ReservationCount != other.ReservationCount
            || Reserved != other.Reserved)
        {
            return false;
        }

        var lockCount = Math.Min((int)LockWindowCount, MaxLockWindows);
        for (var i = 0; i < lockCount; i++)
        {
            if (LockWindows[i] != other.LockWindows[i])
                return false;
        }

        var resCount = Math.Min((int)ReservationCount, MaxReservations);
        for (var i = 0; i < resCount; i++)
        {
            if (Reservations[i] != other.Reservations[i])
                return false;
        }

        return true;
    }

    /// <inheritdoc />
    public override bool Equals(object? obj) => obj is TimelinePositionalGuidanceSnapshot other && Equals(other);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(PolicyExpiresAtMs);
        hash.Add(RunGeneration);
        hash.Add(Policy);
        hash.Add(PolicyPhaseBound);
        hash.Add(LockWindowCount);
        hash.Add(ReservationCount);
        hash.Add(Reserved);
        var lockCount = Math.Min((int)LockWindowCount, MaxLockWindows);
        for (var i = 0; i < lockCount; i++)
            hash.Add(LockWindows[i]);
        var resCount = Math.Min((int)ReservationCount, MaxReservations);
        for (var i = 0; i < resCount; i++)
            hash.Add(Reservations[i]);
        return hash.ToHashCode();
    }

    /// <summary>相等比较运算符。</summary>
    public static bool operator ==(TimelinePositionalGuidanceSnapshot left, TimelinePositionalGuidanceSnapshot right) => left.Equals(right);

    /// <summary>不等比较运算符。</summary>
    public static bool operator !=(TimelinePositionalGuidanceSnapshot left, TimelinePositionalGuidanceSnapshot right) => !left.Equals(right);
}

/// <summary>
/// 时间轴与全局真北规划器之间的零分配近战身位/真北引导叶节点通道（避免宿主 DI 循环依赖）。
/// </summary>
public interface ITimelinePositionalGuidanceChannel
{
    /// <summary>最近一次清空是否由熔断器触发。</summary>
    bool ClearedByCircuitBreaker { get; }

    /// <summary>最近一次写入引导的时间戳（毫秒）。</summary>
    long LastWrittenAtMs { get; }

    /// <summary>当前引导对应的运行代次。</summary>
    long RunGeneration { get; }

    /// <summary>写入或更新一条真北充能保留约束。</summary>
    void ReserveTrueNorth(in TimelineTrueNorthReservation reservation, long nowMs, long runGeneration);

    /// <summary>写入一条已知的近战身位锁定窗口。</summary>
    void PlanTrueNorthWindow(in TimelinePositionalLockWindow window, long nowMs, long runGeneration);

    /// <summary>写入自动真北调度软策略覆写及其过期时间戳。</summary>
    void SetTrueNorthPolicy(TimelineTrueNorthPolicy mode, long expiresAtMs, bool phaseBound, long nowMs, long runGeneration);

    /// <summary>读取当前时刻有效的零分配引导快照（已过期策略自动退回默认）。</summary>
    TimelinePositionalGuidanceSnapshot GetSnapshot(long nowMs);

    /// <summary>响应阶段切换：清除全部绑定当前阶段边界（<c>PhaseBound == true</c>）的锁窗、保留约束与策略。</summary>
    void OnPhaseChanged(int transitionCount = 0);

    /// <summary>清除全部绑定当前阶段边界的引导项。</summary>
    void ClearPhaseBound();

    /// <summary>重置本局全部近战身位与真北引导状态（可选标记是否由熔断器触发）。</summary>
    void ResetRun(bool clearedByCircuitBreaker = false);
}
