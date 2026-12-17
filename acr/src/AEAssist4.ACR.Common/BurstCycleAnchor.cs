using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 相对爆发时钟快照（零堆分配）：以最近一次实际观测到的爆发起点（团辅、时间轴允许窗或自身爆发锚点）为基准，
/// 描述距离上次爆发已过去多久与距离下次爆发还剩多久，替代对绝对战斗时刻取模的相位假设。
/// </summary>
public readonly record struct BurstRelativeClock(
    long? SinceLastBurstStartMs,
    long UntilNextBurstStartMs,
    int ObservedBurstCount,
    bool InActiveBurst,
    bool IsAnchored = false)
{
    /// <summary>当前战斗或上下文中是否已经观测到至少一次爆发窗口。</summary>
    public bool HasObservedBurst => ObservedBurstCount > 0;

    /// <summary>判断当前是否处于爆发窗口内（生效中、刚开启后 <paramref name="postStartMs"/> 毫秒内，或距下次开启不足 <paramref name="preStartMs"/> 毫秒）。</summary>
    public bool IsWithinBurstWindow(long postStartMs, long preStartMs = 0) =>
        InActiveBurst
        || (SinceLastBurstStartMs is { } since && since >= 0 && since <= postStartMs)
        || (preStartMs > 0 && UntilNextBurstStartMs <= preStartMs);

    /// <summary>判断当前是否接近或处于爆发窗口内（等同 <see cref="IsWithinBurstWindow"/>）。</summary>
    public bool IsNearOrInBurstWindow(long postStartMs, long preStartMs) =>
        IsWithinBurstWindow(postStartMs, preStartMs);

    /// <summary>判断距离上次爆发起点是否落在 [<paramref name="minMs"/>, <paramref name="maxMs"/>] 毫秒区间内。</summary>
    public bool IsWithinPostBurstWindow(long minMs, long maxMs) =>
        SinceLastBurstStartMs is { } since && since >= minMs && since <= maxMs;
}

/// <summary>
/// 相对爆发锚点追踪器（零堆分配标量结构体）：在团辅/时间轴/自身爆发开启上升沿按不应期重锚，
/// 在停手漂移后自动以实际重启时刻校准 120 秒爆发周期。
/// </summary>
public struct BurstAnchorTracker
{
    private bool _hasAnchor;
    private long _lastBurstStartSampledAtMs;
    private int _observedBurstCount;
    private bool _wasBurstAnchorActive;

    /// <summary>重置所有相对爆发锚点状态。</summary>
    public void Reset()
    {
        _hasAnchor = false;
        _lastBurstStartSampledAtMs = 0;
        _observedBurstCount = 0;
        _wasBurstAnchorActive = false;
    }

    /// <summary>在每帧观测爆发锚点信号：脱战清零；入战后在信号上升沿且超过不应期时重锚并递增观测计数。</summary>
    public void Observe(ICombatFrame frame, bool inBurstAnchorSignal, long refractoryMs = 30_000)
    {
        if (frame.Encounter.InCombat != true)
        {
            Reset();
            return;
        }

        if (inBurstAnchorSignal)
        {
            if (!_wasBurstAnchorActive
                && (!_hasAnchor || frame.Header.SampledAtMs - _lastBurstStartSampledAtMs >= refractoryMs))
            {
                _hasAnchor = true;
                _lastBurstStartSampledAtMs = frame.Header.SampledAtMs;
                _observedBurstCount++;
            }

            _wasBurstAnchorActive = true;
        }
        else
        {
            _wasBurstAnchorActive = false;
        }
    }

    /// <summary>
    /// 按优先级读取当前帧的相对爆发时钟：
    /// 1) 有时间轴爆发窗时直接以时间轴允许窗为权威；
    /// 2) 否则使用已追踪到的相对锚点推算距上次/下次爆发时长；
    /// 3) 尚未观测到首轮爆发或无状态单帧测试时，回退当前团辅/自身锚点/预期倒计时/120秒技能冷却。
    /// </summary>
    public readonly BurstRelativeClock Read(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        long activeRaidRemainingMs,
        long? raidExpectedInMs,
        bool ownAnchorActive,
        long? ownCycleCooldownRemainingMs = null,
        long standardBurstDurationMs = 20_000)
    {
        if (timeline is { HasBurstWindows: true })
        {
            var inActive = timeline.CurrentAllowedBurstEndMs(timelineNowMs) is not null;
            var lastStart = timeline.LastAllowedBurstStartMs(timelineNowMs);
            long? sinceLast = lastStart is { } ls
                ? Math.Max(0L, timelineNowMs - ls)
                : (activeRaidRemainingMs > 0 ? Math.Max(0L, standardBurstDurationMs - activeRaidRemainingMs) : null);
            var untilNext = inActive ? 0L : timeline.NextAllowedBurstInMs(timelineNowMs);
            var timelineCount = timeline.CountAllowedBurstsStartedBy(timelineNowMs);
            var observedCount = Math.Max(timelineCount, _observedBurstCount);
            if (observedCount == 0 && (sinceLast is not null || ownAnchorActive))
                observedCount = 1;
            return new(sinceLast, untilNext, observedCount, inActive, IsAnchored: true);
        }

        if (_hasAnchor)
        {
            var elapsed = Math.Max(0L, frame.Header.SampledAtMs - _lastBurstStartSampledAtMs);
            var inActive = activeRaidRemainingMs > 0 || ownAnchorActive || elapsed < standardBurstDurationMs;
            var untilNext = inActive
                ? 0L
                : (elapsed < RaidBuffQuery.CycleMs ? RaidBuffQuery.CycleMs - elapsed : 0L);
            return new(elapsed, untilNext, Math.Max(1, _observedBurstCount), inActive, IsAnchored: true);
        }

        if (activeRaidRemainingMs > 0)
            return new(Math.Max(0L, standardBurstDurationMs - activeRaidRemainingMs), 0L, 1, true, IsAnchored: false);

        if (ownAnchorActive)
            return new(0L, 0L, 1, true, IsAnchored: false);

        if (raidExpectedInMs is { } exp)
            return new(null, Math.Max(0L, exp), 0, false, IsAnchored: false);

        if (ownCycleCooldownRemainingMs is > 0 and var cd)
            return new(Math.Max(0L, RaidBuffQuery.CycleMs - cd), cd, 1, false, IsAnchored: false);

        if (frame.Encounter.CombatElapsedMs is >= 0 and var elapsedMs)
        {
            var phase = elapsedMs % RaidBuffQuery.CycleMs;
            if (phase >= 30_000)
                return new(phase, RaidBuffQuery.CycleMs - phase, 1, false, IsAnchored: false);
        }

        return new(null, 0L, 0, false, IsAnchored: false);
    }
}
