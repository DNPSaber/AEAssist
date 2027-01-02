using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist.ACR.DarkKnightAI.DarkKnightPolicy;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>单帧只读暗黑骑士 GCD 决策上下文（轻量帧核 + 按需只读属性，零堆分配栈结构体）。</summary>
internal readonly ref struct DarkKnightGcdContext(
    ICombatFrame frame,
    ICallbackContext? context,
    DarkKnightPolicy policy,
    AcrTimelineView? timeline,
    byte level,
    EntitySnapshot? target)
{
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly DarkKnightPolicy Policy = policy;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly byte Level = level;
    public readonly EntitySnapshot? Target = target;

    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinRangedReach => Distance is <= RangedReach;
    public (int Hits, bool PreferAreaSpenders) NearbyTargets => Policy.GetNearbyTargets(Frame);
    public int Hits => NearbyTargets.Hits;
    public bool PreferAreaSpenders => NearbyTargets.PreferAreaSpenders;

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => DarkKnightPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, Target.HasValue);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public DarkKnightGauge? Gauge => Frame.JobGauge?.DarkKnight;
    public byte Blood => Gauge?.Blood ?? 0;
    public long ShadowRemainingMs => Gauge?.ShadowRemainingMs ?? 0;

    public long? DeliriumNewRemainingMs =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, Delirium3836Status, out _, out var rem)
            ? (rem == long.MaxValue ? null : rem)
            : null;
    public int DeliriumNewStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, Delirium3836Status, out var stacks, out _)
            ? stacks
            : 0;
    public int DeliriumOldStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, Delirium1972Status, out var stacks, out _)
            ? stacks
            : 0;

    public bool InOwnBurst => DeliriumNewStacks > 0
        || DeliriumOldStacks > 0
        || HasStatus(Frame, BloodWeaponStatus)
        || HasStatus(Frame, ScornStatus)
        || ShadowRemainingMs > 0
        || FrameQuery.RecentlyUsedAction(Frame, LivingShadow.Key, 22_000)
        || FrameQuery.RecentlyUsedAction(Frame, BloodWeapon.Key, 16_000);

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public bool OpenerWaitingForBurst =>
        !DumpBeforeFightEnd
        && !BurstClock.HasOpenedBurst
        && BurstClock.RemainingMs <= 0
        && BurstClock.ExpectedInMs is > 0 and { } exp
        && exp <= Math.Max(2 * GcdMs, BurstOptions.OpenerDelayMs);
    public bool ExpectedSoon => !DumpBeforeFightEnd && (BurstClock.ExpectedSoon(GcdMs) || OpenerWaitingForBurst);
    public bool SoloCasualBurst => !RaidBuffQuery.HasPartyBuffer(Frame)
        && Frame.Encounter.IsHighEndDuty != true
        && InOwnBurst;

    public ActionCatalogEntry? Combo => PickCombo(Frame, Level, Target, WithinMeleeRange, Hits);
    public bool ComboBloodOverflow => Combo is { } nextCombo
        && Blood + DarkKnightActionTable.ComboBloodGain(nextCombo, Level) > BloodCap;

    public int BloodWeaponStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, BloodWeaponStatus, out var stacks, out _)
            ? stacks
            : 0;
    public bool BloodWeaponOverflow => Level >= BloodspillerLevel && BloodWeaponStacks > 0
        && Blood + BloodWeaponBloodGain > BloodCap;

    public bool DisesteemReady => HasStatus(Frame, ScornStatus)
        && ReadyOnTarget(Frame, Disesteem, Target, Distance is <= LineLength);
    public long ScornRemainingMs => Remaining(Frame, ScornStatus);

    public ActionCatalogEntry? Delirium3Step => DeliriumNewStacks > 0
        ? PickDelirium3Step(
            Frame,
            Gauge?.DeliriumStep ?? DarkKnightDeliriumStep.ScarletDelirium,
            Target,
            WithinMeleeRange,
            Hits,
            PreferAreaSpenders)
        : null;

    public ActionCatalogEntry? BloodSpender => DeliriumOldStacks > 0 || (Blood >= BloodCost && DeliriumNewStacks == 0)
        ? PickBloodSpender(Frame, Level, Target, WithinMeleeRange, Hits, PreferAreaSpenders)
        : null;

    public bool HasDeliriumOrBloodWeaponStatus => DeliriumNewStacks > 0
        || DeliriumOldStacks > 0
        || HasStatus(Frame, BloodWeaponStatus);

    public bool DeliriumPending => !HasDeliriumOrBloodWeaponStatus
        && PendingEffectQuery.IsTransitionPending(Frame, BloodWeapon.Key, 1_500);

    public DungeonPackMetrics Pack => Policy.GetPackMetrics(Frame, Target);
    public bool HoldBurstForDyingTrash => Target is { } t
        && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in t, Pack, FightRemainingMs);
    public bool RoomBeforeBurst => !HoldBurstForDyingTrash
        && NeedsBloodRoomBeforeDelirium(Frame, Level, Blood, GcdMs, ExpectedSoon);

    public bool AllowUnmend =>
        Target is { } target
        && Policy.MeleeEngagement.EvaluateRangedFiller(
            Frame,
            in target,
            new MeleeRangedFillerPolicy(
                Distance,
                DowntimeInMs,
                SettingQuery.ReadBoolOrDefault(Context, DarkKnightSettings.AutoRangedFiller, true),
                MeleeRange,
                RangedQueueCommitMs: MeleeEngagementSnapshot.ReadConfiguredQueueCommitMs(Context))).Allowed;

    public DarkKnightMiniState BuildMiniState() => DarkKnightMicroRollout.FromGcdContext(in this);
}

/// <summary>单帧只读暗黑骑士 oGCD 决策上下文（轻量帧核 + 按需只读属性，零堆分配栈结构体）。</summary>
internal readonly ref struct DarkKnightOgcdContext(
    ICombatFrame frame,
    ICallbackContext? context,
    DarkKnightPolicy policy,
    AcrTimelineView? timeline,
    byte level,
    EntitySnapshot? target,
    bool isSettled,
    int? lineHits = null)
{
    private static readonly ActionCatalogKey[] DarksideTriggerKeys = [EdgeOfDarkness.Key, FloodOfDarkness.Key];
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly DarkKnightPolicy Policy = policy;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly byte Level = level;
    public readonly EntitySnapshot? Target = target;
    public readonly bool IsSettled = isSettled;
    public readonly int? LineHits = lineHits;

    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinRangedReach => Distance is <= RangedReach;
    public bool WithinLineLength => Distance is <= LineLength;
    public bool Melee => CanReach(Frame, HardSlash, Target, WithinMeleeRange);
    public (int Hits, bool PreferAreaSpenders) NearbyTargets => Policy.GetNearbyTargets(Frame);
    public int Hits => NearbyTargets.Hits;
    public bool PreferArea => NearbyTargets.PreferAreaSpenders;
    public bool HasCircleTarget => Hits > 0 || (Frame.AoeDisabled && DarkKnightPolicy.HasHostileInCircle(Frame));
    public bool HasUptime => Melee || WithinLineLength || HasCircleTarget;
    public bool HasSplashTarget => HasCircleTarget;

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => DarkKnightPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, Target.HasValue);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public DungeonPackMetrics Pack => Policy.GetPackMetrics(Frame, Target);
    public bool IsDungeonTrash => Pack.IsDungeonTrash;
    public bool HoldBurstForDyingTrash => Target is { } t
        && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in t, Pack, FightRemainingMs);

    public DarkKnightGauge? Gauge => Frame.JobGauge?.DarkKnight;
    public long DarksideMs => Gauge?.DarksideRemainingMs ?? 0;
    public bool HasDarkArts => Gauge?.HasDarkArts == true;
    public byte Blood => Gauge?.Blood ?? 0;
    public long ShadowRemainingMs => Gauge?.ShadowRemainingMs ?? 0;
    public uint Mp => Frame.Player.CurrentMp ?? 0;

    public bool InOwnBurst => HasStatus(Frame, Delirium3836Status)
        || HasStatus(Frame, Delirium1972Status)
        || HasStatus(Frame, BloodWeaponStatus)
        || HasStatus(Frame, ScornStatus)
        || ShadowRemainingMs > 0
        || FrameQuery.RecentlyUsedAction(Frame, LivingShadow.Key, 22_000)
        || FrameQuery.RecentlyUsedAction(Frame, BloodWeapon.Key, 16_000);

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public bool OpenerWaitingForBurst =>
        !DumpBeforeFightEnd
        && !BurstClock.HasOpenedBurst
        && BurstClock.RemainingMs <= 0
        && BurstClock.ExpectedInMs is > 0 and { } exp
        && exp <= Math.Max(2 * GcdMs, BurstOptions.OpenerDelayMs);
    public bool ExpectedSoon => !DumpBeforeFightEnd && (BurstClock.ExpectedSoon(GcdMs) || OpenerWaitingForBurst);
    public bool TimelineBurstHold => Timeline is { HasBurstWindows: true }
        && !Timeline.IsBurstAllowed(TimelineNowMs)
        && Timeline.NextAllowedBurstInMs(TimelineNowMs) <= TimelineBurstHoldLimitMs
        && (FightRemainingMs == long.MaxValue
            || FightRemainingMs > Timeline.NextAllowedBurstInMs(TimelineNowMs) + TimelineBurstHoldLimitMs);
    public bool SoloCasualBurst => !RaidBuffQuery.HasPartyBuffer(Frame)
        && Frame.Encounter.IsHighEndDuty != true
        && InOwnBurst;

    public ActionCatalogEntry? DarksideAction => PickDarksideSpender(
        Frame,
        Level,
        Target,
        WithinMeleeRange,
        Distance,
        LineHits is { } explicitLineHits ? Math.Max(Hits, explicitLineHits) : Hits,
        PreferArea);

    public bool DarksidePending => DarksideMs == 0
        && PendingEffectQuery.IsTransitionPending(Frame, DarksideTriggerKeys, 1_500);

    public bool NeedInitialDarkside => DarksideMs == 0 && (DarksideAction is not null || DarksidePending);
    public bool UrgentDarkside => (DarksideMs <= DarksideRefreshThresholdMs || (DowntimeSoon && DarksideMs <= 35_000))
        && DarksideAction is not null;
    public bool NearMpCap => DarkKnightMicroRollout.WillMpOvercap(BuildMiniState());

    public DarkKnightMiniState BuildMiniState() => DarkKnightMicroRollout.FromOgcdContext(in this);
}
