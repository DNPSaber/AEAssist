namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 宿主时间轴解释器按实时 <see cref="TimelinePhaseState"/> 结算的爆发窗口状态（零堆分配只读值类型）。
/// </summary>
/// <param name="HasBurstWindows">当前时间轴是否声明了允许爆发窗口。</param>
/// <param name="Policy">当前帧生效的爆发政策。</param>
/// <param name="WindowRemainingMs">当前允许爆发窗剩余毫秒数（非允许状态时为 0）。</param>
/// <param name="NextWindowInMs">距离下一允许爆发窗开启的预估毫秒数（未知或无未来窗时为 <see cref="long.MaxValue"/>）。</param>
/// <param name="WindowElapsedMs">当前允许爆发窗已流逝毫秒数（非允许状态时为 null）。</param>
public readonly record struct TimelineBurstState(
    bool HasBurstWindows,
    TimelineBurstPolicy Policy,
    long WindowRemainingMs,
    long NextWindowInMs,
    long? WindowElapsedMs = null)
{
    /// <summary>空状态：未声明任何爆发约束。</summary>
    public static TimelineBurstState Empty => new(false, TimelineBurstPolicy.Unspecified, 0, long.MaxValue);

    /// <summary>宿主是否提供了有效的实时爆发状态（区别于仅静态桩实现的默认值）。</summary>
    public bool IsLive => HasBurstWindows || Policy != TimelineBurstPolicy.Unspecified;
}
