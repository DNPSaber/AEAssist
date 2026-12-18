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
        var effectiveRemaining = remaining > effectiveLeadMs ? remaining - effectiveLeadMs : 0L;
        var (vulnActiveMs, vulnExpectedMs) = ReadWorldVulnerability(frame.WorldHints, effectiveLeadMs, options.CarryHorizonMs);
        var activeRemaining = Math.Max(effectiveRemaining, vulnActiveMs);
        if (activeRemaining > 0)
            return new(activeRemaining, null);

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
            return new(0, bossLike ? vulnExpectedMs : null);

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
                    return new(0, MinNullable(options.TimelineSettledStartMs - p, vulnExpectedMs));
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
                            return new(0, MinNullable(nextAfterTail <= options.CarryHorizonMs ? nextAfterTail : null, vulnExpectedMs));
                        }

                        windowRemaining = Math.Min(windowRemaining, options.ReactiveBurstEndMs - curPhase);
                    }
                }

                return new(windowRemaining, null);
            }

            var nextIn = timeline.NextAllowedBurstInMs(timelineNowMs);
            return new(0, MinNullable(nextIn <= options.CarryHorizonMs ? nextIn : null, vulnExpectedMs));
        }

        if (phase is not { } currentPhase)
            return new(0, vulnExpectedMs);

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
        return new(0, MinNullable(until <= options.CarryHorizonMs ? until : null, vulnExpectedMs));
    }

    /// <summary>读取 BMR/世界易伤窗口提示：正在易伤期返回剩余时长，临近开启返回倒计时（零堆分配）。</summary>
    internal static (long ActiveRemainingMs, long? ExpectedInMs) ReadWorldVulnerability(
        in WorldHints hints,
        long effectiveLeadMs,
        long carryHorizonMs)
    {
        if (!hints.IsAvailable)
            return (0L, null);

        if (hints.NextVulnerableInMs == 0)
        {
            return hints.NextVulnerableEndInMs is > 0 and var endMs && endMs > effectiveLeadMs
                ? (endMs - effectiveLeadMs, null)
                : (0L, null);
        }

        if (hints.NextVulnerableInMs is > 0 and var startMs)
        {
            if (startMs <= effectiveLeadMs)
            {
                var remaining = hints.NextVulnerableEndInMs is > 0 and var endMs && endMs > effectiveLeadMs
                    ? endMs - effectiveLeadMs
                    : 1L;
                return (remaining, null);
            }

            var until = startMs - effectiveLeadMs;
            return until > 0 && until <= carryHorizonMs
                ? (0L, until)
                : (0L, null);
        }

        return (0L, null);
    }

    private static long? MinNullable(long? first, long? second) => (first, second) switch
    {
        (null, _) => second,
        (_, null) => first,
        ({ } a, { } b) => Math.Min(a, b)
    };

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
