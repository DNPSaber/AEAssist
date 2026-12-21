using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>当前爆发窗口判定的主导来源。</summary>
public enum BurstSource : byte
{
    /// <summary>无时间轴爆发窗约束，由自身核心节拍与当前帧瞬时团辅驱动。</summary>
    SelfCadence = 0,

    /// <summary>由副本/职业时间轴实时阶段状态或静态时间轴窗口权威控制。</summary>
    Timeline = 1,
}

/// <summary>各职业爆发窗口与瞬时团辅查询的参数化配置。</summary>
public readonly record struct BurstWindowOptions(
    long OpenerDelayMs = 5_000,
    long SelfBurstDurationMs = 20_000,
    long CarryHorizonMs = 15_000,
    bool ExcludePlayerSource = false,
    bool AllowNullBossInHighEndDuty = false,
    bool RequireOwnBurstForSoloDummy = false,
    long TimelineSettleDelayMs = 0,
    long MinSettledWindowMs = 15_000,
    long OwnBurstLeadDelayMs = 0);

/// <summary>
/// 统一爆发窗口只读快照（零堆分配）：
/// 严格分层「实时时间轴权威」与「无轴自主节拍 + 当前帧瞬时团辅」，
/// 消除原点坐标系错位、逾期取模假阳性及双重抽象循环互喂。
/// </summary>
public readonly record struct BurstWindowSnapshot(
    BurstSource Source,
    TimelineBurstPolicy Policy,
    long TimelineWindowRemainingMs,
    long NextTimelineBurstInMs,
    long ActiveRaidBuffRemainingMs,
    long? NextVulnerableInMs,
    long RemainingMs,
    long? ExpectedInMs,
    long? SinceBurstStartMs,
    long UntilNextBurstMs,
    bool InActiveBurst,
    int OwnBurstCount)
{
    private const long CycleMs = RaidBuffQuery.CycleMs;

    // 7.0 木桩讨伐战（Stone, Sky, Sea）区域 TerritoryId。
    private const uint DawntrailStoneSkySeaTerritoryId = 1191;

    /// <summary>当前时间轴是否明确禁止爆发（含显式 HoldBurstWindow、动态暂缓及允许窗外等待）。</summary>
    public bool IsTimelineForbidden => Source == BurstSource.Timeline && Policy == TimelineBurstPolicy.Forbidden;

    /// <summary>当前是否处于时间轴明确允许的爆发窗口内。</summary>
    public bool IsTimelineAllowed => Source == BurstSource.Timeline && Policy == TimelineBurstPolicy.Allowed;

    /// <summary>当前战斗中自身核心爆发是否已至少开启过一次。</summary>
    public bool HasOpenedBurst => OwnBurstCount > 0;

    /// <summary>
    /// 判断当前是否处于可爆发窗内（允许爆发后 <paramref name="postStartMs"/> 毫秒或临近开启 <paramref name="preStartMs"/> 毫秒）；
    /// 时间轴禁止期强制返回 <c>false</c>。
    /// </summary>
    public bool IsWithinBurstWindow(long postStartMs, long preStartMs = 0)
    {
        if (IsTimelineForbidden)
            return false;

        return InActiveBurst
            || (SinceBurstStartMs is { } since && since >= 0 && since <= postStartMs)
            || (preStartMs > 0 && UntilNextBurstMs <= preStartMs);
    }

    /// <summary>判断距离爆发起点是否落在 [<paramref name="minMs"/>, <paramref name="maxMs"/>] 毫秒区间内；时间轴禁止期返回 <c>false</c>。</summary>
    public bool IsWithinPostBurstWindow(long minMs, long maxMs) =>
        !IsTimelineForbidden
        && SinceBurstStartMs is { } since
        && since >= minMs
        && since <= maxMs;

    /// <summary>判断下次爆发或易伤是否将在 2 个 GCD 内到来。</summary>
    public bool ExpectedSoon(long gcdMs) => ExpectedInMs <= 2 * gcdMs;

    /// <summary>判断下次爆发或易伤是否将在指定时间窗（毫秒）内到来。</summary>
    public bool ExpectedWithin(long horizonMs) => ExpectedInMs is { } until && until <= horizonMs;

    /// <summary>判断指定持续时长的预备状态能否保留到下次爆发或易伤开启后再打出。</summary>
    public bool CanCarry(long durationMs, long marginMs) =>
        ExpectedInMs is { } until && durationMs > until + marginMs;

    /// <summary>
    /// 判断当前是否仍处于起手爆发铺垫延迟期（含时间轴已声明爆发窗的场景，消除 <c>!timeline.HasBurstWindows</c> 旁路）：
    /// 仅当尚未开启过自身核心爆发且当前无生效团辅时生效；
    /// 时间轴存在爆发窗时，即使开场即允许爆发（如 0–20s），只要未到 <paramref name="openerDelayMs"/> 且允许窗未被压短（剩余窗长超过 <paramref name="minSettledWindowMs"/>），
    /// 或处于未进窗的短临近/入窗沉降等待期，仍返回 <c>true</c>。
    /// </summary>
    public bool IsWaitingForOpenerBurst(
        AcrTimelineView timeline,
        long timelineNowMs,
        long openerDelayMs,
        bool hasOpenedOwnBurst,
        long leadMs = 0,
        long minSettledWindowMs = 15_000,
        bool treatForbiddenAsWaiting = false)
    {
        var effectiveNowMs = timelineNowMs + Math.Max(0L, leadMs);
        if (timeline.HasBurstWindows)
        {
            if (IsTimelineForbidden)
                return treatForbiddenAsWaiting
                    || (ExpectedInMs is > 0 and var nextIn && (openerDelayMs <= 0 || nextIn <= openerDelayMs));

            if (hasOpenedOwnBurst || ActiveRaidBuffRemainingMs > 0)
                return false;

            if (IsTimelineAllowed
                && openerDelayMs > 0
                && effectiveNowMs < openerDelayMs
                && (TimelineWindowRemainingMs > minSettledWindowMs || TimelineWindowRemainingMs <= 0))
            {
                return true;
            }

            return RemainingMs <= 0
                && ExpectedInMs is > 0 and var settleIn
                && (openerDelayMs <= 0 || settleIn <= openerDelayMs);
        }

        return !hasOpenedOwnBurst
            && ActiveRaidBuffRemainingMs == 0
            && openerDelayMs > 0
            && effectiveNowMs < openerDelayMs;
    }

    /// <summary>计算当前仍需等待的起手爆发铺垫剩余毫秒数；不在起手等待期时返回 <c>0</c>。</summary>
    public long RemainingOpenerDelayMs(
        AcrTimelineView timeline,
        long timelineNowMs,
        long openerDelayMs,
        bool hasOpenedOwnBurst,
        long leadMs = 0,
        long minSettledWindowMs = 15_000)
    {
        var effectiveNowMs = timelineNowMs + Math.Max(0L, leadMs);
        if (timeline.HasBurstWindows)
        {
            if (IsTimelineForbidden)
                return ExpectedInMs ?? timeline.NextAllowedBurstInMs(effectiveNowMs);

            if (hasOpenedOwnBurst || ActiveRaidBuffRemainingMs > 0)
                return 0L;

            var settleWait = RemainingMs <= 0 ? (ExpectedInMs ?? 0L) : 0L;
            if (IsTimelineAllowed
                && openerDelayMs > 0
                && effectiveNowMs < openerDelayMs
                && (TimelineWindowRemainingMs > minSettledWindowMs || TimelineWindowRemainingMs <= 0))
            {
                return Math.Max(openerDelayMs - effectiveNowMs, settleWait);
            }

            return settleWait;
        }

        if (hasOpenedOwnBurst || ActiveRaidBuffRemainingMs > 0 || openerDelayMs <= 0)
            return 0L;

        return Math.Max(0L, openerDelayMs - effectiveNowMs);
    }

    /// <summary>
    /// 判断当前是否处于首轮 2 分钟起手爆发阶段（含已加载时间轴爆发窗的场景，避免起手窗前夕或刚入窗沉降期产生假阴性）。
    /// </summary>
    public bool IsInOpenerTwoMinutePhase(
        AcrTimelineView timeline,
        bool hasOpenedOwnBurst,
        long preStartMs = 3_000)
    {
        if (hasOpenedOwnBurst)
            return false;

        if (!timeline.HasBurstWindows)
            return !HasOpenedBurst;

        return IsTimelineAllowed
            || (IsTimelineForbidden && preStartMs > 0 && NextTimelineBurstInMs <= preStartMs);
    }

    /// <summary>判断当前是否处于任意一轮 2 分钟爆发阶段（含首轮起手期与后续 2 分钟窗口）。</summary>
    public bool IsInTwoMinuteBurstPhase(
        AcrTimelineView timeline,
        bool hasOpenedOwnBurst,
        long postStartMs = 22_000,
        long preStartMs = 3_000) =>
        IsInOpenerTwoMinutePhase(timeline, hasOpenedOwnBurst, preStartMs)
        || IsWithinBurstWindow(postStartMs, preStartMs);

    /// <summary>
    /// 无环单一求值入口：结合实时阶段时间轴、当前帧瞬时团辅/易伤、世界提示与自身节拍构建当前帧爆发快照。
    /// </summary>
    public static BurstWindowSnapshot Read(
        ICombatFrame frame,
        EntitySnapshot? target,
        AcrTimelineView? timeline,
        long timelineNowMs,
        in SelfBurstCadenceSnapshot cadence,
        bool inOwnBurst,
        long? ownMajorCdRemainingMs,
        in BurstWindowOptions options,
        long leadMs = 0,
        long? cachedRaidRemainingMs = null,
        long ownCycleMs = CycleMs,
        bool isCurrentOwnBurstMajor = true)
    {
        var effectiveLeadMs = Math.Max(0L, leadMs);
        var rawRaidMs = cachedRaidRemainingMs
            ?? RaidBuffQuery.ActiveRemainingMs(frame, target?.ObjectId, options.ExcludePlayerSource);
        var effectiveRaidMs = rawRaidMs > effectiveLeadMs ? rawRaidMs - effectiveLeadMs : 0L;
        var (vulnActiveMs, vulnExpectedMs) = ReadWorldVulnerability(frame.WorldHints, effectiveLeadMs, options.CarryHorizonMs);
        var activeRaidBuffMs = Math.Max(effectiveRaidMs, vulnActiveMs);

        var bossLike = target is { } t
            && (options.AllowNullBossInHighEndDuty
                ? TargetQuery.IsBossOrHighEndTarget(frame, in t)
                : t is ({ IsBoss: true } or { IsDummy: true }));

        var timelineState = timeline?.ReadBurstState(timelineNowMs) ?? TimelineBurstState.Empty;
        if (timelineState.HasBurstWindows || timelineState.Policy == TimelineBurstPolicy.Forbidden)
        {
            if (timelineState.Policy == TimelineBurstPolicy.Forbidden)
            {
                var nextTimelineIn = timelineState.NextWindowInMs == long.MaxValue
                    ? long.MaxValue
                    : Math.Max(0L, timelineState.NextWindowInMs - effectiveLeadMs);
                var expectedIn = MinNullable(
                    nextTimelineIn <= options.CarryHorizonMs ? nextTimelineIn : null,
                    vulnExpectedMs);
                return new BurstWindowSnapshot(
                    Source: BurstSource.Timeline,
                    Policy: TimelineBurstPolicy.Forbidden,
                    TimelineWindowRemainingMs: 0L,
                    NextTimelineBurstInMs: nextTimelineIn,
                    ActiveRaidBuffRemainingMs: activeRaidBuffMs,
                    NextVulnerableInMs: vulnExpectedMs,
                    RemainingMs: 0L,
                    ExpectedInMs: expectedIn,
                    SinceBurstStartMs: null,
                    UntilNextBurstMs: nextTimelineIn,
                    InActiveBurst: false,
                    OwnBurstCount: cadence.OwnBurstCount);
            }

            if (timelineState.Policy == TimelineBurstPolicy.Allowed)
            {
                var tlRemaining = timelineState.WindowRemainingMs > effectiveLeadMs
                    ? timelineState.WindowRemainingMs - effectiveLeadMs
                    : 0L;
                var totalRemaining = Math.Max(tlRemaining, activeRaidBuffMs);
                long? tlSince = timelineState.WindowElapsedMs is { } el
                    ? el + effectiveLeadMs
                    : (activeRaidBuffMs > 0 ? Math.Max(0L, options.SelfBurstDurationMs - rawRaidMs) : null);

                if (totalRemaining > 0)
                {
                    if (tlRemaining > 0
                        && activeRaidBuffMs == 0
                        && !inOwnBurst
                        && options.TimelineSettleDelayMs > 0
                        && tlRemaining > options.MinSettledWindowMs
                        && timelineState.WindowElapsedMs is { } windowElapsed
                        && windowElapsed + effectiveLeadMs < options.TimelineSettleDelayMs)
                    {
                        var settleInMs = options.TimelineSettleDelayMs - (windowElapsed + effectiveLeadMs);
                        return new BurstWindowSnapshot(
                            Source: BurstSource.Timeline,
                            Policy: TimelineBurstPolicy.Allowed,
                            TimelineWindowRemainingMs: tlRemaining,
                            NextTimelineBurstInMs: settleInMs,
                            ActiveRaidBuffRemainingMs: 0L,
                            NextVulnerableInMs: vulnExpectedMs,
                            RemainingMs: 0L,
                            ExpectedInMs: MinNullable(settleInMs <= options.CarryHorizonMs ? settleInMs : null, vulnExpectedMs),
                            SinceBurstStartMs: null,
                            UntilNextBurstMs: settleInMs,
                            InActiveBurst: false,
                            OwnBurstCount: cadence.OwnBurstCount);
                    }

                    return new BurstWindowSnapshot(
                        Source: BurstSource.Timeline,
                        Policy: TimelineBurstPolicy.Allowed,
                        TimelineWindowRemainingMs: tlRemaining,
                        NextTimelineBurstInMs: 0L,
                        ActiveRaidBuffRemainingMs: activeRaidBuffMs,
                        NextVulnerableInMs: vulnExpectedMs,
                        RemainingMs: totalRemaining,
                        ExpectedInMs: null,
                        SinceBurstStartMs: tlSince,
                        UntilNextBurstMs: 0L,
                        InActiveBurst: true,
                        OwnBurstCount: Math.Max(1, cadence.OwnBurstCount));
                }

                var rawAfterEndNext = timeline!.NextAllowedBurstInMs(timelineNowMs + effectiveLeadMs);
                var afterEndNext = rawAfterEndNext > 0 ? rawAfterEndNext : long.MaxValue;
                var expectedAfterEnd = MinNullable(
                    afterEndNext <= options.CarryHorizonMs ? afterEndNext : null,
                    vulnExpectedMs);
                return new BurstWindowSnapshot(
                    Source: BurstSource.Timeline,
                    Policy: TimelineBurstPolicy.Forbidden,
                    TimelineWindowRemainingMs: 0L,
                    NextTimelineBurstInMs: afterEndNext,
                    ActiveRaidBuffRemainingMs: activeRaidBuffMs,
                    NextVulnerableInMs: vulnExpectedMs,
                    RemainingMs: 0L,
                    ExpectedInMs: expectedAfterEnd,
                    SinceBurstStartMs: null,
                    UntilNextBurstMs: afterEndNext,
                    InActiveBurst: false,
                    OwnBurstCount: cadence.OwnBurstCount);
            }
        }

        // Branch 2: 无时间轴爆发窗限制 -> 自身核心节拍 + 当前帧瞬时团辅/易伤。
        if (activeRaidBuffMs > 0)
        {
            long sinceActive;
            if (cadence.HasOwnBurst
                && cadence.SinceLastOwnBurstMs(frame) is { } ownSince
                && ownSince <= 30_000)
            {
                sinceActive = ownSince + effectiveLeadMs;
            }
            else
            {
                sinceActive = Math.Max(0L, options.SelfBurstDurationMs - Math.Min(options.SelfBurstDurationMs, activeRaidBuffMs));
            }

            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: activeRaidBuffMs,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: activeRaidBuffMs,
                ExpectedInMs: null,
                SinceBurstStartMs: sinceActive,
                UntilNextBurstMs: 0L,
                InActiveBurst: true,
                OwnBurstCount: Math.Max(1, cadence.OwnBurstCount));
        }

        if (!bossLike)
        {
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: inOwnBurst ? options.SelfBurstDurationMs : 0L,
                ExpectedInMs: inOwnBurst ? null : vulnExpectedMs,
                SinceBurstStartMs: cadence.SinceLastOwnBurstMs(frame),
                UntilNextBurstMs: inOwnBurst ? 0L : (ownMajorCdRemainingMs is >= 0 and < long.MaxValue ? Math.Max(0L, ownMajorCdRemainingMs.Value - effectiveLeadMs) : 0L),
                InActiveBurst: inOwnBurst,
                OwnBurstCount: cadence.OwnBurstCount);
        }

        var hasPartyBuffer = RaidBuffQuery.HasPartyBuffer(frame);
        var assumeSoloHighEndDummy = frame.Encounter.IsHighEndDuty == true
            && frame.Party.Length <= 1
            && (frame.Encounter.DutyMode == CombatDutyMode.HighEnd
                || frame.Header.TerritoryId == DawntrailStoneSkySeaTerritoryId);

        // 2c. 仅开场前几秒（未开启过首轮爆发且存在团辅队友或高难木桩假设时）尊重起手 2~3 GCD 铺垫延迟。
        if (!cadence.HasOwnBurst
            && !inOwnBurst
            && (hasPartyBuffer || assumeSoloHighEndDummy)
            && options.OpenerDelayMs > 0
            && frame.Encounter.CombatElapsedMs is >= 0 and var combatMs
            && combatMs + effectiveLeadMs < options.OpenerDelayMs)
        {
            var untilOpener = options.OpenerDelayMs - (combatMs + effectiveLeadMs);
            var expectedOpener = MinNullable(
                untilOpener <= options.CarryHorizonMs ? untilOpener : null,
                vulnExpectedMs);
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: 0L,
                ExpectedInMs: expectedOpener,
                SinceBurstStartMs: null,
                UntilNextBurstMs: untilOpener,
                InActiveBurst: false,
                OwnBurstCount: cadence.OwnBurstCount);
        }

        // 2d. 单人高难 / 木桩讨伐战（1191）虚拟团辅练习契约：仅此模式保留标准 120s 模拟团辅节奏。
        if (assumeSoloHighEndDummy
            && !options.RequireOwnBurstForSoloDummy
            && frame.Encounter.CombatElapsedMs is >= 0 and var dummyElapsedMs)
        {
            var soloPhase = (dummyElapsedMs + effectiveLeadMs) % CycleMs;
            var soloEnd = options.OpenerDelayMs + options.SelfBurstDurationMs;
            if (soloPhase >= options.OpenerDelayMs && soloPhase < soloEnd)
            {
                return new BurstWindowSnapshot(
                    Source: BurstSource.SelfCadence,
                    Policy: TimelineBurstPolicy.Unspecified,
                    TimelineWindowRemainingMs: 0L,
                    NextTimelineBurstInMs: long.MaxValue,
                    ActiveRaidBuffRemainingMs: 0L,
                    NextVulnerableInMs: vulnExpectedMs,
                    RemainingMs: Math.Max(1L, soloEnd - soloPhase),
                    ExpectedInMs: null,
                    SinceBurstStartMs: soloPhase - options.OpenerDelayMs,
                    UntilNextBurstMs: 0L,
                    InActiveBurst: true,
                    OwnBurstCount: Math.Max(1, cadence.OwnBurstCount));
            }

            var untilSolo = options.OpenerDelayMs - soloPhase;
            if (untilSolo <= 0)
                untilSolo += CycleMs;
            var expectedSolo = MinNullable(
                untilSolo <= options.CarryHorizonMs ? untilSolo : null,
                vulnExpectedMs);
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: 0L,
                ExpectedInMs: expectedSolo,
                SinceBurstStartMs: soloPhase >= options.OpenerDelayMs ? soloPhase - options.OpenerDelayMs : null,
                UntilNextBurstMs: untilSolo,
                InActiveBurst: false,
                OwnBurstCount: cadence.OwnBurstCount);
        }

        // 2e. 真实无时间轴副本/野队：纯粹基于自身核心爆发状态与 CD，零取模与零队友周期猜测。
        var ownSinceBurst = cadence.SinceLastOwnBurstMs(frame);
        var burstLeadDelay = hasPartyBuffer ? Math.Max(0L, options.OwnBurstLeadDelayMs) : 0L;
        var leadDelay = inOwnBurst ? 0L : burstLeadDelay;
        if (inOwnBurst)
        {
            var elapsedInOwn = ownSinceBurst is { } s
                ? Math.Max(0L, s + effectiveLeadMs - burstLeadDelay)
                : 0L;
            var ownRemaining = ownSinceBurst is not null
                ? Math.Max(1L, options.SelfBurstDurationMs - Math.Min(options.SelfBurstDurationMs, elapsedInOwn))
                : Math.Max(1L, options.SelfBurstDurationMs - effectiveLeadMs);
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: ownRemaining,
                ExpectedInMs: null,
                SinceBurstStartMs: elapsedInOwn,
                UntilNextBurstMs: 0L,
                InActiveBurst: true,
                OwnBurstCount: Math.Max(1, cadence.OwnBurstCount));
        }

        if (isCurrentOwnBurstMajor && ownSinceBurst is { } trackedSince)
        {
            if (leadDelay > 0 && trackedSince + effectiveLeadMs < leadDelay)
            {
                var untilLead = leadDelay - (trackedSince + effectiveLeadMs);
                return new BurstWindowSnapshot(
                    Source: BurstSource.SelfCadence,
                    Policy: TimelineBurstPolicy.Unspecified,
                    TimelineWindowRemainingMs: 0L,
                    NextTimelineBurstInMs: long.MaxValue,
                    ActiveRaidBuffRemainingMs: 0L,
                    NextVulnerableInMs: vulnExpectedMs,
                    RemainingMs: 0L,
                    ExpectedInMs: MinNullable(untilLead <= options.CarryHorizonMs ? untilLead : null, vulnExpectedMs),
                    SinceBurstStartMs: null,
                    UntilNextBurstMs: untilLead,
                    InActiveBurst: false,
                    OwnBurstCount: cadence.OwnBurstCount);
            }

            if (trackedSince + effectiveLeadMs < leadDelay + options.SelfBurstDurationMs)
            {
                var elapsedAfterLead = (trackedSince + effectiveLeadMs) - leadDelay;
                var rem = Math.Max(1L, options.SelfBurstDurationMs - elapsedAfterLead);
                return new BurstWindowSnapshot(
                    Source: BurstSource.SelfCadence,
                    Policy: TimelineBurstPolicy.Unspecified,
                    TimelineWindowRemainingMs: 0L,
                    NextTimelineBurstInMs: long.MaxValue,
                    ActiveRaidBuffRemainingMs: 0L,
                    NextVulnerableInMs: vulnExpectedMs,
                    RemainingMs: rem,
                    ExpectedInMs: null,
                    SinceBurstStartMs: elapsedAfterLead,
                    UntilNextBurstMs: 0L,
                    InActiveBurst: true,
                    OwnBurstCount: Math.Max(1, cadence.OwnBurstCount));
            }
        }

        if (ownMajorCdRemainingMs is > 0 and < long.MaxValue and var ownCd)
        {
            var untilOwn = Math.Max(0L, ownCd + leadDelay - effectiveLeadMs);
            var sinceOwn = ownSinceBurst ?? Math.Max(0L, ownCycleMs - ownCd);
            var expectedOwn = MinNullable(
                untilOwn <= options.CarryHorizonMs ? untilOwn : null,
                vulnExpectedMs);
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: 0L,
                ExpectedInMs: expectedOwn,
                SinceBurstStartMs: sinceOwn,
                UntilNextBurstMs: untilOwn,
                InActiveBurst: false,
                OwnBurstCount: cadence.OwnBurstCount);
        }

        if (ownMajorCdRemainingMs == 0 && leadDelay > 0)
        {
            var untilReady = Math.Max(0L, leadDelay - effectiveLeadMs);
            return new BurstWindowSnapshot(
                Source: BurstSource.SelfCadence,
                Policy: TimelineBurstPolicy.Unspecified,
                TimelineWindowRemainingMs: 0L,
                NextTimelineBurstInMs: long.MaxValue,
                ActiveRaidBuffRemainingMs: 0L,
                NextVulnerableInMs: vulnExpectedMs,
                RemainingMs: 0L,
                ExpectedInMs: MinNullable(untilReady <= options.CarryHorizonMs ? untilReady : null, vulnExpectedMs),
                SinceBurstStartMs: ownSinceBurst,
                UntilNextBurstMs: untilReady,
                InActiveBurst: false,
                OwnBurstCount: cadence.OwnBurstCount);
        }

        // 自身核心爆发已就绪（或停手错轴后 CD 已转好）：立即可开爆发（UntilNextBurstMs = 0），不等待任何假想外部周期。
        var readyExpected = ownMajorCdRemainingMs == 0
            ? MinNullable(0L, vulnExpectedMs)
            : vulnExpectedMs;
        return new BurstWindowSnapshot(
            Source: BurstSource.SelfCadence,
            Policy: TimelineBurstPolicy.Unspecified,
            TimelineWindowRemainingMs: 0L,
            NextTimelineBurstInMs: long.MaxValue,
            ActiveRaidBuffRemainingMs: 0L,
            NextVulnerableInMs: vulnExpectedMs,
            RemainingMs: 0L,
            ExpectedInMs: readyExpected,
            SinceBurstStartMs: ownSinceBurst,
            UntilNextBurstMs: 0L,
            InActiveBurst: false,
            OwnBurstCount: cadence.OwnBurstCount);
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
}
