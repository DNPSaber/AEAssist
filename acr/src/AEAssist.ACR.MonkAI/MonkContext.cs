using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>
/// 武僧单帧 GCD 栈上求值上下文（<c>readonly ref struct</c>）：仅急切装载 O(1) 轻量帧核，
/// 范围命中与爆发状态按需惰性计算并复用 <see cref="MonkPolicy"/> 单帧缓存。
/// </summary>
internal readonly ref struct MonkGcdContext
{
    private readonly MonkGauge _gauge;
    private readonly MonkTrackerSnapshot _tracker;
    private readonly EntitySnapshot _target;

    /// <summary>构造当前帧武僧轻量 GCD 求值上下文。</summary>
    public MonkGcdContext(
        MonkPolicy policy,
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView timeline,
        byte level,
        MonkGauge gauge,
        MonkTrackerSnapshot tracker,
        GcdEvalMode evalMode)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        _gauge = gauge;
        _tracker = tracker;
        EvalMode = evalMode;

        var target = MonkPolicy.AttackTarget(frame);
        var inCountdown = TargetSelection.PhaseOf(frame) == TargetSelectionPhase.Countdown
            || frame.ExecutionWindow.PrePullOpenMs is > 0
            || frame.Encounter.CountdownRemainingMs is > 0;
        var pullWindowFallback = frame.ExecutionWindow.PullWindowOpen
            && frame.ExecutionWindow.PrePullOpenMs is not > 0;
        var targetEngagedOutsideCountdown = !inCountdown
            && (target is { InCombat: true } || FrameQuery.IsCurrentTargetInCombat(frame));
        IsPullOnlyPhase = !pullWindowFallback
            && frame.Encounter.InCombat != true
            && (inCountdown || (!frame.IsProactiveAttack && !targetEngagedOutsideCountdown));

        GcdMs = MonkPolicy.GcdDuration(frame);
        if (IsPullOnlyPhase)
        {
            TimelineNowMs = 0;
            FightRemainingMs = long.MaxValue;
            DowntimeInMs = long.MaxValue;
            IsDowntimeNow = false;
            HasTarget = target.HasValue;
            _target = target ?? default;
            Hostile = target is { } pullEnemy ? ActionTarget.ForObjectId(pullEnemy.ObjectId) : default;
            Distance = null;
            WithinMeleeRange = false;
            MeleeReachable = false;
            NativeMeleeBlocked = false;
            return;
        }

        TimelineNowMs = tracker.TimelineNowMs(frame);
        var queueLeadMs = MonkPolicy.QueueLeadMs(frame, ActionKind.Gcd);
        FightRemainingMs = timeline.FightRemainingMs(TimelineNowMs);
        DowntimeInMs = timeline.NextDowntimeInMs(TimelineNowMs);
        IsDowntimeNow = timeline.IsDowntimeAt(TimelineNowMs)
            || (queueLeadMs > 0 && DowntimeInMs <= queueLeadMs);
        if (queueLeadMs > 0
            && target is { } preQueuedEnemy
            && policy.TargetAvailableRemainingMs(in preQueuedEnemy, TimelineNowMs) <= queueLeadMs)
        {
            target = null;
        }

        HasTarget = target.HasValue;
        _target = target ?? default;
        Hostile = target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
        Distance = target is { } enemy ? FrameQuery.HitboxDistanceYalms(frame.Player, enemy) : null;
        WithinMeleeRange = Distance is <= MeleeRange;
        MeleeReachable = MonkPolicy.CanReach(frame, Bootshine, target, WithinMeleeRange);
        NativeMeleeBlocked = WithinMeleeRange
            && target is { } meleeTarget
            && frame.IsActionTargetReachable(Bootshine.Key, meleeTarget.ObjectId) == false;
    }

    public MonkPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public ICallbackContext? Context { get; }
    public AcrTimelineView Timeline { get; }
    public byte Level { get; }
    public MonkGauge Gauge => _gauge;
    public MonkTrackerSnapshot Tracker => _tracker;
    public GcdEvalMode EvalMode { get; }
    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public bool IsPullOnlyPhase { get; }
    public bool HasTarget { get; }
    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile { get; }
    public float? Distance { get; }
    public bool WithinMeleeRange { get; }
    public bool MeleeReachable { get; }
    public bool NativeMeleeBlocked { get; }
    public long GcdMs { get; }
    public long TimelineNowMs { get; }
    public long FightRemainingMs { get; }
    public long DowntimeInMs { get; }
    public bool IsDowntimeNow { get; }

    public int Hits => Policy.ReadNearbyTargetsCached(Frame);
    public bool IsDowntimePhase => !IsPullOnlyPhase && (IsDowntimeNow || (!HasTarget && Hits == 0));
    public bool IsCombatActive => !IsPullOnlyPhase && !IsDowntimePhase;

    public bool FightEnding => FightRemainingMs <= MonkPolicy.FightEndDumpGcds * GcdMs;
    public bool IsEndWindowActive
    {
        get
        {
            var windowMs = Math.Min(FightRemainingMs, DowntimeInMs);
            return windowMs is > 0 && windowMs <= 6L * GcdMs;
        }
    }
    public bool FinalGcdBeforeEndOrDowntime =>
        FightRemainingMs <= GcdMs + MonkPolicy.ProcMarginMs
        || (DowntimeInMs is > 0 && DowntimeInMs <= GcdMs + MonkPolicy.ProcMarginMs);
    public long FiresReplyLeft => MonkPolicy.Remaining(Frame, FiresRuminationStatus);
    public long WindsReplyLeft => MonkPolicy.Remaining(Frame, WindsRuminationStatus);
    public bool DumpSoon => FightEnding || (DowntimeInMs is > 0 && DowntimeInMs <= MonkPolicy.DowntimeDumpGcds * GcdMs);
    public byte PbStacks => MonkPolicy.ReadPerfectBalanceStacks(Frame);
    public bool ProtectPerfectBalance =>
        MeleeReachable
        && !DumpSoon
        && (PbStacks > 0
            || (MonkPolicy.CountBeastChakras(in _gauge) < BeastChakraCount && MonkPolicy.IsPerfectBalanceRecentlyUsed(Frame))
            || (Level >= MasterfulBlitzLevel && _gauge.BlitzRemainingMs > 0 && !Frame.AoeDisabled));
    public bool HasFormless => MonkPolicy.HasStatus(Frame, FormlessFistStatus);
    public bool AreaOnly => Hits > 0 && !MeleeReachable && !NativeMeleeBlocked;
    public bool UseAoeCombo => Hits >= 3 || AreaOnly;
    // 满级三目标仅魔猿用群攻，盗龙与猛豹仍按功力循环；近战够不到时保留群攻兜底。
    public bool UseAoeFinishers => AreaOnly || Hits >= (Level >= MeleeMasteryIILevel ? 4 : 3);
    public bool PreferDoubleLunarOpener =>
        IsLunarNadiOpen
        && !IsSolarNadiOpen
        && BurstClock.ObservedBurstCount <= 1
        && (BurstClock.SinceLastBurstStartMs is null || BurstClock.SinceLastBurstStartMs <= 15L * GcdMs)
        && Frame.Encounter.IsDungeon != true
        && (RaidBuffQuery.HasPartyBuffer(Frame) || Timeline.HasBurstWindows)
        && FightRemainingMs > 125_000;

    public BurstRelativeClock BurstClock
    {
        get
        {
            ulong? targetObjectId = HasTarget ? _target.ObjectId : null;
            var activeRaidRemainingMs = Policy.ReadRaidBuffRemainingCached(Frame, targetObjectId);
            var brotherhoodActive = MonkPolicy.HasStatus(Frame, BrotherhoodStatus);
            var brotherhoodCd = FrameQuery.Action(Frame, Brotherhood.Key)?.CooldownRemainingMs;
            long? ownCycleCd = brotherhoodCd is > 0 and < long.MaxValue ? brotherhoodCd : null;
            long? expectedInMs = null;
            long effectiveRaidRemainingMs = activeRaidRemainingMs;
            if (activeRaidRemainingMs <= 0 && HasTarget)
            {
                var inOwnBurst = brotherhoodActive || MonkPolicy.HasStatus(Frame, RiddleOfFireStatus);
                var raid = PartyBurstWindow.Read(
                    Frame,
                    Target,
                    Timeline,
                    TimelineNowMs,
                    inOwnBurst,
                    in MonkPolicy.BurstOptions,
                    cachedRaidRemainingMs: activeRaidRemainingMs);
                effectiveRaidRemainingMs = raid.RemainingMs;
                expectedInMs = raid.ExpectedInMs;
            }

            return _tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                effectiveRaidRemainingMs,
                expectedInMs,
                brotherhoodActive,
                ownCycleCd);
        }
    }
    public bool HoldWindsForRof
    {
        get
        {
            if (Frame.BurstDisabled || Level < RiddleOfFireLevel || MonkPolicy.HasStatus(Frame, RiddleOfFireStatus))
                return false;

            var rofCd = FrameQuery.Action(Frame, RiddleOfFire.Key)?.CooldownRemainingMs ?? long.MaxValue;
            var rofImminentOrReady = (rofCd > 0 && rofCd <= 5L * GcdMs)
                || (rofCd == 0 && Timeline.IsBurstAllowed(TimelineNowMs) && !IsHoldingDungeonBurst);
            return rofImminentOrReady
                && WindsReplyLeft > rofCd + GcdMs + MonkPolicy.ProcMarginMs
                && FightRemainingMs > rofCd + 2 * GcdMs
                && DowntimeInMs > rofCd + 2 * GcdMs;
        }
    }

    private bool IsHoldingDungeonBurst
    {
        get
        {
            if (!SettingQuery.ReadBoolOrDefault(Context, MonkSettings.DungeonSaveBurst, true) || !HasTarget)
                return false;

            if (Frame.Encounter.IsDungeon == true
                && FightRemainingMs == long.MaxValue
                && _target.IsDummy != true
                && FrameQuery.HpPercent(_target) is <= 5)
            {
                return true;
            }

            var pack = Policy.MeasureTrashCached(Frame, in _target);
            return pack.IsDungeonTrash && pack.IsDyingPack();
        }
    }

    public bool IsLunarNadiOpen => _tracker.IsLunarNadiOpen(in _gauge);
    public bool IsSolarNadiOpen => _tracker.IsSolarNadiOpen(in _gauge);
}

/// <summary>
/// 武僧单帧 oGCD 栈上求值上下文（<c>readonly ref struct</c>）：仅急切装载目标与时间轴核，
/// 团辅、小怪健康度与范围扫描按需惰性读取并复用 <see cref="MonkPolicy"/> 单帧缓存。
/// </summary>
internal readonly ref struct MonkOgcdContext
{
    private readonly MonkGauge _gauge;
    private readonly MonkTrackerSnapshot _tracker;
    private readonly EntitySnapshot _target;

    /// <summary>构造当前帧武僧轻量 oGCD 求值上下文。</summary>
    public MonkOgcdContext(
        MonkPolicy policy,
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView timeline,
        byte level,
        MonkGauge gauge,
        MonkTrackerSnapshot tracker)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        _gauge = gauge;
        _tracker = tracker;

        TimelineNowMs = tracker.TimelineNowMs(frame);
        var ogcdLeadMs = MonkPolicy.QueueLeadMs(frame, ActionKind.Ogcd);
        var target = MonkPolicy.AttackTarget(frame);
        if (ogcdLeadMs > 0
            && target is { } preQueuedOgcdEnemy
            && policy.TargetAvailableRemainingMs(in preQueuedOgcdEnemy, TimelineNowMs) <= ogcdLeadMs)
        {
            target = null;
        }

        HasTarget = target.HasValue;
        _target = target ?? default;
        Hostile = target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
        Distance = target is { } enemy ? FrameQuery.HitboxDistanceYalms(frame.Player, enemy) : null;
        WithinMeleeRange = Distance is <= MeleeRange;
        MeleeReachable = MonkPolicy.CanReach(frame, Bootshine, target, WithinMeleeRange);
        NativeMeleeBlocked = WithinMeleeRange
            && target is { } meleeTarget
            && frame.IsActionTargetReachable(Bootshine.Key, meleeTarget.ObjectId) == false;

        GcdMs = MonkPolicy.GcdDuration(frame);
        FightRemainingMs = timeline.FightRemainingMs(TimelineNowMs);
        DowntimeInMs = timeline.NextDowntimeInMs(TimelineNowMs);
        IsDowntimeQueueBlocked = ogcdLeadMs > 0 && DowntimeInMs <= ogcdLeadMs;
    }

    public MonkPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public ICallbackContext? Context { get; }
    public AcrTimelineView Timeline { get; }
    public byte Level { get; }
    public MonkGauge Gauge => _gauge;
    public MonkTrackerSnapshot Tracker => _tracker;
    public bool HasTarget { get; }
    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile { get; }
    public float? Distance { get; }
    public bool WithinMeleeRange { get; }
    public bool MeleeReachable { get; }
    public bool NativeMeleeBlocked { get; }
    public long TimelineNowMs { get; }
    public long GcdMs { get; }
    public long FightRemainingMs { get; }
    public long DowntimeInMs { get; }
    public bool IsDowntimeQueueBlocked { get; }

    public int Hits => Policy.ReadNearbyTargetsCached(Frame);
    public int ChakraLineHits => HasTarget ? Policy.ReadChakraLineHitsCached(Frame, in _target) : 0;
    public bool HasUptime => MeleeReachable || (Hits > 0 && !NativeMeleeBlocked);
    public long RangedChakraStallMs => _tracker.RangedChakraStallMs(Frame);
    public int SinglePotency => Level >= ForbiddenChakraLevel ? (Level >= MeleeMasteryLevel ? 400 : 310) : 180;
    public int AoePotency => Level >= EnlightenmentLevel ? 160 : 100;
    public bool FightEnding => FightRemainingMs <= MonkPolicy.FightEndDumpGcds * GcdMs;
    public bool DowntimeSoon => DowntimeInMs is > 0 && DowntimeInMs <= MonkPolicy.DowntimeDumpGcds * GcdMs;
    public bool RofActive => MonkPolicy.HasStatus(Frame, RiddleOfFireStatus);
    public bool BrotherhoodActive => MonkPolicy.HasStatus(Frame, BrotherhoodStatus);
    public DungeonPackMetrics Pack => HasTarget ? Policy.MeasureTrashCached(Frame, in _target) : default;
    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(Context, MonkSettings.DungeonSaveBurst, true);
    public bool TrashSave => Pack.IsDungeonTrash && SaveBurst;
    public bool BossNearlyDead =>
        SaveBurst
        && Frame.Encounter.IsDungeon == true
        && FightRemainingMs == long.MaxValue
        && HasTarget
        && _target.IsDummy != true
        && FrameQuery.HpPercent(_target) is <= 5;
    public bool HoldLongTrashBurst => (TrashSave && !Pack.HasHealthyPack()) || BossNearlyDead;
    public bool HoldShortTrashBurst => (TrashSave && Pack.IsDyingPack()) || BossNearlyDead;
    public long RofCd => FrameQuery.Action(Frame, RiddleOfFire.Key)?.CooldownRemainingMs ?? long.MaxValue;
    public long BrotherhoodCd => FrameQuery.Action(Frame, Brotherhood.Key)?.CooldownRemainingMs ?? long.MaxValue;

    public PartyBurstWindow ReadRaidWindow()
    {
        var inOwnBurst = RofActive || BrotherhoodActive || FrameQuery.RecentlyUsedAction(Frame, RiddleOfFire.Key, 20_000);
        ulong? targetObjectId = HasTarget ? _target.ObjectId : null;
        return PartyBurstWindow.Read(
            Frame,
            Target,
            Timeline,
            TimelineNowMs,
            inOwnBurst,
            in MonkPolicy.BurstOptions,
            cachedRaidRemainingMs: Policy.ReadRaidBuffRemainingCached(Frame, targetObjectId));
    }

    public BurstRelativeClock BurstClock
    {
        get
        {
            var raid = ReadRaidWindow();
            long? ownCycleCd = BrotherhoodCd is > 0 and < long.MaxValue ? BrotherhoodCd : null;
            return _tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                raid.RemainingMs,
                raid.ExpectedInMs,
                BrotherhoodActive,
                ownCycleCd);
        }
    }

    public bool TimelineAllowsBurst =>
        Timeline.IsBurstAllowed(TimelineNowMs)
        || (Timeline.NextAllowedBurstInMs(TimelineNowMs) is var nextBurstIn
            && (nextBurstIn > MonkPolicy.TimelineBurstHoldLimitMs || FightRemainingMs <= nextBurstIn + 15_000));

    public bool TimelineAllowsPerfectBalancePreBurst =>
        TimelineAllowsBurst
        || Timeline.IsBurstAllowed(TimelineNowMs + 3 * GcdMs)
        || Timeline.NextAllowedBurstInMs(TimelineNowMs) <= 3 * GcdMs + MonkPolicy.ProcMarginMs;

    // 起手在双龙脚+双掌打(+破碎拳)之后对齐开场团辅窗（~2.4–3 GCD 或已步入后续 2 分钟循环）
    public bool OpenerSettled =>
        RofCd > 0
        || BrotherhoodCd > 0
        || Level < TwinSnakesLevel
        || BrotherhoodActive
        || ReadRaidWindow().RemainingMs > 0
        || _tracker.EngagementGcdCount >= 3
        || MonkPolicy.CountBeastChakras(in _gauge) >= 2
        || BurstClock.ObservedBurstCount >= 2
        || (BurstClock.HasObservedBurst && BurstClock.SinceLastBurstStartMs is >= 30_000);

    public bool AllowBurstWindow => !Frame.BurstDisabled && HasUptime && !DowntimeSoon && TimelineAllowsBurst;

    public bool AllowPerfectBalancePreBurstWindow =>
        !Frame.BurstDisabled && HasUptime && !DowntimeSoon && TimelineAllowsPerfectBalancePreBurst;

    public bool WaitForExpectedSupport
    {
        get
        {
            if (FightEnding)
                return false;
            var raid = ReadRaidWindow();
            return raid.RemainingMs <= 0
                && raid.ExpectedInMs is > 0 and var expectedIn
                && expectedIn <= 5L * GcdMs / 4L
                && FightRemainingMs > expectedIn + 8L * GcdMs
                && DowntimeInMs > expectedIn + 8L * GcdMs;
        }
    }

    public bool WaitForBrotherhood =>
        Level >= BrotherhoodLevel
        && !BrotherhoodActive
        && BrotherhoodCd > 0
        && BrotherhoodCd <= 2L * GcdMs
        && FightRemainingMs > BrotherhoodCd + 6L * GcdMs;

    public bool WaitRowForRof =>
        !Frame.BurstDisabled
        && !HoldShortTrashBurst
        && Level >= RiddleOfFireLevel
        && !RofActive
        && TimelineAllowsBurst
        && RofCd <= MonkPolicy.RiddleOfWindAlignHorizon(GcdMs)
        && FightRemainingMs > RofCd + 8L * GcdMs
        && DowntimeInMs > RofCd + 8L * GcdMs;

    public bool YieldChakraForBurst
    {
        get
        {
            if (_gauge.Chakra >= MonkPolicy.ChakraHardOvercapThreshold || !AllowBurstWindow)
                return false;

            var yieldHorizonMs = MonkPolicy.ChakraBurstYieldHorizon(GcdMs);
            var rofImminent = !HoldShortTrashBurst
                && Level >= RiddleOfFireLevel
                && !RofActive
                && OpenerSettled
                && !WaitForExpectedSupport
                && !WaitForBrotherhood
                && FightRemainingMs > 4L * GcdMs
                && DowntimeInMs > 4L * GcdMs
                && RofCd > 0
                && RofCd <= yieldHorizonMs;
            if (rofImminent)
                return true;

            var brotherhoodImminent = !HoldLongTrashBurst
                && Level >= BrotherhoodLevel
                && !BrotherhoodActive
                && OpenerSettled
                && !WaitForExpectedSupport
                && FightRemainingMs > 5L * GcdMs
                && DowntimeInMs > 5L * GcdMs
                && BrotherhoodCd > 0
                && BrotherhoodCd <= yieldHorizonMs;
            if (brotherhoodImminent)
                return true;

            if (FightEnding)
                return false;

            var raid = ReadRaidWindow();
            return raid.RemainingMs <= 0
                && raid.ExpectedInMs is > 0 and var expectedIn
                && expectedIn <= yieldHorizonMs
                && FightRemainingMs > expectedIn + 8L * GcdMs
                && DowntimeInMs > expectedIn + 8L * GcdMs;
        }
    }
}
