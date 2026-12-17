using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>各职业团辅对齐窗口判定的参数化配置。</summary>
public readonly record struct PartyBurstOptions(
    long ExpectedBuffStartMs = 9_000,
    long ReactiveBurstEndMs = 25_000,
    long CarryHorizonMs = 15_000,
    long TimelineSettledStartMs = 5_000,
    long MinSettledWindowMs = 15_000,
    long? AfterFirstMinuteExpectedStartMs = null,
    long? OnTimeBurstTailLimitMs = null,
    bool ExcludePlayerSource = false,
    bool AllowNullBossInHighEndDuty = false,
    bool RequireOwnBurstForPhaseFallback = true);

/// <summary>用统一团辅状态表、时间轴爆发窗与自身双数分钟窗口确认团辅状态（零堆分配）。</summary>
public readonly record struct PartyBurstWindow(long RemainingMs, long? ExpectedInMs)
{
    private const long CycleMs = RaidBuffQuery.CycleMs;

    // 7.0 木桩讨伐战（Stone, Sky, Sea）区域 TerritoryId。
    private const uint DawntrailStoneSkySeaTerritoryId = 1191;

    /// <summary>读取当前帧的团辅剩余时长与下次团辅预计开窗倒计时。</summary>
    public static PartyBurstWindow Read(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool inOwnBurst,
        in PartyBurstOptions options,
        long leadMs = 0,
        long? cachedRaidRemainingMs = null,
        BurstRelativeClock? burstClock = null)
    {
        var effectiveLeadMs = Math.Max(0L, leadMs);
        var remaining = cachedRaidRemainingMs
            ?? RaidBuffQuery.ActiveRemainingMs(frame, target?.ObjectId, options.ExcludePlayerSource);
        if (remaining > effectiveLeadMs)
            return new(remaining - effectiveLeadMs, null);

        var bossLike = target is { } t
            && (options.AllowNullBossInHighEndDuty
                ? TargetQuery.IsBossOrHighEndTarget(frame, in t)
                : t is ({ IsBoss: true } or { IsDummy: true }));
        var assumeStandardRaidBuffs = frame.Encounter.IsHighEndDuty == true
            && bossLike
            && frame.Party.Length <= 1
            && (frame.Encounter.DutyMode == CombatDutyMode.HighEnd
                || frame.Header.TerritoryId == DawntrailStoneSkySeaTerritoryId);
        if (!bossLike || (!RaidBuffQuery.HasPartyBuffer(frame) && !assumeStandardRaidBuffs && timeline is not { HasBurstWindows: true }))
            return new(0, null);

        var phase = timeline is not { HasBurstWindows: true }
            && burstClock is { IsAnchored: true, SinceLastBurstStartMs: >= 0 and var since }
            ? (since + effectiveLeadMs) % CycleMs
            : Phase(frame, effectiveLeadMs);
        if (timeline is { HasBurstWindows: true })
        {
            if (timeline.CurrentAllowedBurstEndMs(timelineNowMs) is { } burstEnd)
            {
                var windowRemaining = Math.Max(1L, burstEnd - timelineNowMs);
                if (phase is { } p
                    && p < options.TimelineSettledStartMs
                    && windowRemaining > options.MinSettledWindowMs)
                {
                    return new(0, options.TimelineSettledStartMs - p);
                }

                if (options.OnTimeBurstTailLimitMs is { } tailLimit)
                {
                    var endPhase = burstEnd % CycleMs;
                    if (phase is { } curPhase
                        && endPhase >= options.ReactiveBurstEndMs
                        && endPhase < tailLimit)
                    {
                        if (curPhase >= options.ReactiveBurstEndMs)
                        {
                            var nextAfterTail = timeline.NextAllowedBurstInMs(timelineNowMs);
                            return new(0, nextAfterTail <= options.CarryHorizonMs ? nextAfterTail : null);
                        }

                        windowRemaining = Math.Min(windowRemaining, options.ReactiveBurstEndMs - curPhase);
                    }
                }

                return new(windowRemaining, null);
            }

            var nextIn = timeline.NextAllowedBurstInMs(timelineNowMs);
            return new(0, nextIn <= options.CarryHorizonMs ? nextIn : null);
        }

        if (phase is not { } currentPhase)
            return new(0, null);

        var afterFirstMinuteWindow = frame.Encounter.CombatElapsedMs >= CycleMs / 2
            || burstClock is { IsAnchored: true, HasObservedBurst: true, ObservedBurstCount: >= 2 }
            || burstClock is { IsAnchored: true, HasObservedBurst: true, SinceLastBurstStartMs: >= CycleMs / 2 };
        var expectedStart = options.AfterFirstMinuteExpectedStartMs is { } afterFirstMinute
            && afterFirstMinuteWindow
            ? afterFirstMinute
            : options.ExpectedBuffStartMs;

        if ((!options.RequireOwnBurstForPhaseFallback || inOwnBurst || assumeStandardRaidBuffs)
            && currentPhase >= expectedStart
            && currentPhase < options.ReactiveBurstEndMs)
        {
            return new(options.ReactiveBurstEndMs - currentPhase, null);
        }

        var until = expectedStart - currentPhase;
        if (until <= 0)
            until += CycleMs;
        return new(0, until <= options.CarryHorizonMs ? until : null);
    }

    /// <summary>判断下次团辅是否将在 2 个 GCD 内到来。</summary>
    public bool ExpectedSoon(long gcdMs) => ExpectedInMs <= 2 * gcdMs;

    /// <summary>判断下次团辅是否将在指定时间窗（毫秒）内到来。</summary>
    public bool ExpectedWithin(long horizonMs) => ExpectedInMs is { } until && until <= horizonMs;

    /// <summary>判断指定持续时长的预备状态能否保留到下次团辅开窗后再打出。</summary>
    public bool CanCarry(long durationMs, long marginMs) =>
        ExpectedInMs is { } until && durationMs > until + marginMs;

    /// <summary>读取当前战斗 elapsed 在 120 秒周期内的相位毫秒数。</summary>
    public static long? Phase(ICombatFrame frame, long leadMs = 0) =>
        frame.Encounter.CombatElapsedMs is >= 0 and { } ms
            ? (ms + Math.Max(0L, leadMs)) % CycleMs
            : null;
}
