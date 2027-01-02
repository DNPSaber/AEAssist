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
        GcdEvalMode evalMode,
        EntitySnapshot? aimedAt = null)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        _gauge = gauge;
        _tracker = tracker;
        EvalMode = evalMode;

        var target = aimedAt ?? MonkPolicy.AttackTarget(frame);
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
        FightRemainingMs = timeline.FightRemainingMs(frame, TimelineNowMs);
        var actionLocked = timeline.IsActionLockedAt(TimelineNowMs);
        var inUntargetableWindow = timeline.IsUntargetableAt(TimelineNowMs);
        var hasAttackableTarget = target.HasValue
            || (!actionLocked && inUntargetableWindow && policy.ReadNearbyTargetsCached(frame) > 0);
        DowntimeInMs = MonkPolicy.EffectiveDowntimeInMs(
            frame, timeline, TimelineNowMs, hasAttackableTarget, actionLocked, inUntargetableWindow);
        IsDowntimeNow = actionLocked
            || (inUntargetableWindow && !hasAttackableTarget)
            || (queueLeadMs > 0 && DowntimeInMs <= queueLeadMs);
        if (queueLeadMs > 0
            && !IsDowntimeNow
            && target is { } preQueuedEnemy
            && policy.TargetAvailableRemainingMs(in preQueuedEnemy, TimelineNowMs) is > 0 and var targetAvailMs
            && targetAvailMs <= queueLeadMs)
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
    public long PbRemainingMs => MonkPolicy.Remaining(Frame, PerfectBalanceStatus);
    private bool PbExpiringOutOfMelee =>
        !MeleeReachable
        && PbStacks > 0
        && PbRemainingMs is > 0 and var pbRem
        && pbRem <= GcdMs + MonkPolicy.ProcMarginMs;
    private bool BlitzExpiringOutOfMelee =>
        !MeleeReachable
        && Level >= MasterfulBlitzLevel
        && _gauge.BlitzRemainingMs is > 0 and var blitzRem
        && blitzRem <= GcdMs + MonkPolicy.ProcMarginMs;
    public bool ProtectPerfectBalance =>
        !DumpSoon
        && ((PbStacks > 0 && !PbExpiringOutOfMelee)
            || (MonkPolicy.CountBeastChakras(in _gauge) < BeastChakraCount && MonkPolicy.IsPerfectBalanceRecentlyUsed(Frame))
            || (Level >= MasterfulBlitzLevel && _gauge.BlitzRemainingMs > 0 && !BlitzExpiringOutOfMelee));
    public bool HasFormless => MonkPolicy.HasStatus(Frame, FormlessFistStatus);
    public bool ApproachingMeleeSoon => HasTarget
        && _tracker.MeleeEngagement.IsApproachingMeleeSoon(in _target, Distance, MeleeRange);
    public bool AllowDowntimeFallback =>
        !HasTarget
        || _tracker.MeleeEngagement.EvaluateRangedFiller(
            Frame,
            in _target,
            new MeleeRangedFillerPolicy(Distance, DowntimeInMs, Enabled: true, MeleeRange)).Allowed;
    public bool AreaOnly => !Frame.AoeDisabled && Hits >= 2 && !MeleeReachable && !NativeMeleeBlocked && !ApproachingMeleeSoon;
    public bool UseAoeCombo => !Frame.AoeDisabled && (Hits >= 3 || AreaOnly);
    // 92 级起三目标仅魔猿用群攻，盗龙与猛豹仍按功力循环；近战够不到时保留群攻兜底。
    public bool UseAoeFinishers => !Frame.AoeDisabled && (AreaOnly || Hits >= (Level >= BeastChakraMasteryLevel ? 4 : 3));
    public bool PreferDoubleLunarOpener
    {
        get
        {
            if (!IsLunarNadiOpen
                || IsSolarNadiOpen
                || Frame.Encounter.IsDungeon == true
                || (!RaidBuffQuery.HasPartyBuffer(Frame) && !Timeline.HasBurstWindows)
                || FightRemainingMs <= 125_000)
            {
                return false;
            }

            var burst = BurstClock;
            var ownSince = _tracker.BurstCadence.SinceLastOwnBurstMs(Frame);
            return burst.OwnBurstCount <= 1
                && (ownSince is null || ownSince <= 15L * GcdMs)
                && (Timeline.LastAllowedBurstStartMs(TimelineNowMs) is not { } tlBurstStart
                    || TimelineNowMs - tlBurstStart <= 15L * GcdMs);
        }
    }

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(
        Frame,
        Target,
        TimelineNowMs,
        in _tracker,
        Level,
        Policy.ReadRaidBuffRemainingCached(Frame, HasTarget ? _target.ObjectId : null));
    public bool HoldWindsForRof
    {
        get
        {
            if (Frame.BurstDisabled || Level < RiddleOfFireLevel || MonkPolicy.HasStatus(Frame, RiddleOfFireStatus))
                return false;

            var rofCd = FrameQuery.Action(Frame, RiddleOfFire.Key)?.CooldownRemainingMs ?? long.MaxValue;
            var rofImminentOrReady = (rofCd > 0 && rofCd <= 6L * GcdMs)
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
            if (Frame.DungeonSaveBurstDisabled || !HasTarget)
                return false;

            var pack = Policy.MeasureTrashCached(Frame, in _target);
            return DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in _target, in pack, FightRemainingMs);
        }
    }

    public bool IsLunarNadiOpen => _tracker.IsLunarNadiOpen(in _gauge);
    public bool IsSolarNadiOpen => _tracker.IsSolarNadiOpen(in _gauge);
    public MonkOpenerBlitzPattern OpenerBlitzPattern => MonkSettings.ReadOpenerBlitzPattern(Context);
    public int OpenerBlitzCount => _tracker.OpenerBlitzCount;
    public bool WantDistinctBeastChakra =>
        Level >= MasterfulBlitzLevel
        && MonkOpenerBlitzPlan.WantDistinct(
            OpenerBlitzPattern,
            IsLunarNadiOpen,
            IsSolarNadiOpen,
            _tracker.OpenerBlitzCount,
            PreferDoubleLunarOpener);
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
        MonkTrackerSnapshot tracker,
        EntitySnapshot? aimedAt = null)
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
        GcdMs = MonkPolicy.GcdDuration(frame);
        FightRemainingMs = timeline.FightRemainingMs(frame, TimelineNowMs);

        var target = aimedAt ?? MonkPolicy.AttackTarget(frame);
        var actionLocked = timeline.IsActionLockedAt(TimelineNowMs);
        var inUntargetableWindow = timeline.IsUntargetableAt(TimelineNowMs);
        var hasAttackableTarget = target.HasValue
            || (!actionLocked && inUntargetableWindow && policy.ReadNearbyTargetsCached(frame) > 0);
        DowntimeInMs = MonkPolicy.EffectiveDowntimeInMs(
            frame, timeline, TimelineNowMs, hasAttackableTarget, actionLocked, inUntargetableWindow);
        IsDowntimeQueueBlocked = ogcdLeadMs > 0 && DowntimeInMs <= ogcdLeadMs;

        if (ogcdLeadMs > 0
            && !IsDowntimeQueueBlocked
            && !actionLocked
            && !(inUntargetableWindow && !hasAttackableTarget)
            && target is { } preQueuedOgcdEnemy
            && policy.TargetAvailableRemainingMs(in preQueuedOgcdEnemy, TimelineNowMs) is > 0 and var ogcdTargetAvailMs
            && ogcdTargetAvailMs <= ogcdLeadMs)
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
    public bool ApproachingMeleeSoon => HasTarget
        && _tracker.MeleeEngagement.IsApproachingMeleeSoon(in _target, Distance, MeleeRange);
    // 保留 5 码内非贴近中的核心爆发能力技可用性（与关闭群攻时的 5 码爆发契约一致），
    // 单目标超距空鸣拳由 PickChakraSpender 按 3s 停滞防抖与 2+ 目标规则独立门控。
    public bool HasUptime => MeleeReachable || (Hits > 0 && !NativeMeleeBlocked && !ApproachingMeleeSoon);
    public long RangedChakraStallMs => _tracker.RangedChakraStallMs(Frame);
    public int SinglePotency => Level >= ForbiddenChakraLevel ? (Level >= MeleeMasteryLevel ? 400 : 310) : 180;
    public int AoePotency => Level >= EnlightenmentLevel ? 160 : 100;
    public bool FightEnding => FightRemainingMs <= MonkPolicy.FightEndDumpGcds * GcdMs;
    public bool DowntimeSoon => DowntimeInMs is > 0 && DowntimeInMs <= MonkPolicy.DowntimeDumpGcds * GcdMs;
    public bool RofActive => MonkPolicy.HasStatus(Frame, RiddleOfFireStatus);
    public bool BrotherhoodActive => MonkPolicy.HasStatus(Frame, BrotherhoodStatus);
    public DungeonPackMetrics Pack => HasTarget ? Policy.MeasureTrashCached(Frame, in _target) : default;
    public bool SaveBurst => !Frame.DungeonSaveBurstDisabled;
    public bool TrashSave => Pack.IsDungeonTrash && SaveBurst;
    public bool BossNearlyDead =>
        HasTarget && DungeonTrashQuery.IsDyingDungeonBoss(Frame, in _target, FightRemainingMs);
    public bool HoldLongTrashBurst => (TrashSave && !Pack.HasHealthyPack()) || BossNearlyDead;
    public bool HoldShortTrashBurst => (TrashSave && Pack.IsDyingPack()) || BossNearlyDead;
    public bool IsDyingNonBossTarget => HasTarget && TargetQuery.IsDyingNonBossTarget(in _target);
    public long RofCd => FrameQuery.Action(Frame, RiddleOfFire.Key)?.CooldownRemainingMs ?? long.MaxValue;
    public long BrotherhoodCd => FrameQuery.Action(Frame, Brotherhood.Key)?.CooldownRemainingMs ?? long.MaxValue;

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(
        Frame,
        Target,
        TimelineNowMs,
        in _tracker,
        Level,
        Policy.ReadRaidBuffRemainingCached(Frame, HasTarget ? _target.ObjectId : null));

    public bool TimelineAllowsBurst =>
        Timeline.IsBurstAllowed(TimelineNowMs)
        || (Timeline.NextAllowedBurstInMs(TimelineNowMs) is var nextBurstIn
            && (nextBurstIn > MonkPolicy.TimelineBurstHoldLimitMs || FightRemainingMs <= nextBurstIn + 15_000));

    public bool TimelineAllowsPerfectBalancePreBurst =>
        TimelineAllowsBurst
        || Timeline.IsBurstAllowed(TimelineNowMs + 3 * GcdMs)
        || Timeline.NextAllowedBurstInMs(TimelineNowMs) <= 3 * GcdMs + MonkPolicy.ProcMarginMs;

    // 起手在双龙脚+双掌打(+破碎拳)之后对齐开场团辅窗（~2.4–3 GCD 或已步入后续 2 分钟循环）
    public bool OpenerSettled
    {
        get
        {
            if (RofCd > 0
                || BrotherhoodCd > 0
                || Level < TwinSnakesLevel
                || BrotherhoodActive
                || _tracker.EngagementGcdCount >= 3
                || MonkPolicy.CountBeastChakras(in _gauge) >= 2)
            {
                return true;
            }

            var burst = BurstClock;
            return burst.RemainingMs > 0
                || burst.OwnBurstCount >= 2
                || (burst.HasOpenedBurst && burst.SinceBurstStartMs is >= 30_000);
        }
    }

    public bool AllowBurstWindow => !Frame.BurstDisabled && HasUptime && !DowntimeSoon && TimelineAllowsBurst;

    public bool AllowPerfectBalancePreBurstWindow =>
        !Frame.BurstDisabled && HasUptime && !DowntimeSoon && TimelineAllowsPerfectBalancePreBurst;

    public bool WaitForExpectedSupport
    {
        get
        {
            if (FightEnding)
                return false;
            var burst = BurstClock;
            var maxWaitMs = burst.IsTimelineAllowed ? long.MaxValue : 5L * GcdMs / 4L;
            return burst.RemainingMs <= 0
                && burst.ExpectedInMs is > 0 and var expectedIn
                && expectedIn <= maxWaitMs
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

            var burst = BurstClock;
            return burst.RemainingMs <= 0
                && burst.ExpectedInMs is > 0 and var expectedIn
                && expectedIn <= yieldHorizonMs
                && FightRemainingMs > expectedIn + 8L * GcdMs
                && DowntimeInMs > expectedIn + 8L * GcdMs;
        }
    }
}
