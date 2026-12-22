using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.Mechanics;

/// <summary>
/// 计算预算专用单调时钟接口（微秒精度，不受系统时钟或虚拟帧时钟影响）。
/// </summary>
public interface IComputeClock
{
    /// <summary>自时钟启动以来经过的微秒数（单调递增）。</summary>
    long ElapsedMicroseconds { get; }
}

/// <summary>
/// 基于 <see cref="Stopwatch"/> 的默认单调微秒时钟实现（零堆分配）。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0008",
    Justification = "Sanctioned monotonic compute-budget clock wrapper for AEAssist4.Mechanics (pure library without Core IClock).")]
public sealed class StopwatchComputeClock : IComputeClock
{
    private static readonly long StartTimestamp = Stopwatch.GetTimestamp();
    private static readonly double TicksToMicroseconds = 1_000_000.0 / Stopwatch.Frequency;

    /// <summary>共享单例实例。</summary>
    public static StopwatchComputeClock Shared { get; } = new();

    /// <inheritdoc />
    public long ElapsedMicroseconds =>
        (long)((Stopwatch.GetTimestamp() - StartTimestamp) * TicksToMicroseconds);
}
