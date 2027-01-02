using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Gunbreaker;
using static AEAssist.ACR.GunbreakerAI.GunbreakerPolicy;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>单帧只读绝枪战士 GCD 决策上下文（轻量帧核 + 按需只读属性，零堆分配栈结构体）。</summary>
internal readonly ref struct GunbreakerGcdContext(
    ICombatFrame frame,
    ICallbackContext? context,
    GunbreakerPolicy policy,
    AcrTimelineView? timeline,
    byte level,
    EntitySnapshot? target)
{
    private static readonly uint[] BloodfestFollowUpIds =
    [
        ReignOfBeasts.CanonicalId,
        DoubleDown.CanonicalId,
        GnashingFang.CanonicalId,
        BurstStrike.CanonicalId,
        FatedCircle.CanonicalId
    ];
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? Context = context;
    public readonly GunbreakerPolicy Policy = policy;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly byte Level = level;
    public readonly EntitySnapshot? Target = target;

    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinRangedReach => Distance is <= RangedReach;
    public int Hits => Policy.GetNearbyTargets(Frame);

    public GunbreakerGauge? Gauge => Frame.JobGauge?.Gunbreaker;
    public byte Ammo => Gauge?.Ammo ?? 0;
    public byte AmmoStep => Gauge?.AmmoComboStep ?? 0;
    public int BaseCap => MaxAmmo(Level);
    public long BloodfestLeftMs => Remaining(Frame, BloodfestCapStatus);
    public int MaxAmmoCap => BloodfestLeftMs > 0 ? 2 * BaseCap : BaseCap;

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => GunbreakerPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, Target.HasValue);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public long NoMercyRemainingMs => Remaining(Frame, NoMercyStatus);
    public bool InNoMercy => NoMercyRemainingMs > 0;
    public long NoMercyCdMs => CooldownRemaining(Frame, NoMercy);
    public bool NoMercySoon => !Frame.BurstDisabled && NoMercyCdMs <= 2 * GcdMs && !InNoMercy && !DumpBeforeFightEnd;
    public long ReadyToBreakMs => Remaining(Frame, ReadyToBreakStatus);
    public long ReadyToReignMs => Remaining(Frame, ReadyToReignStatus);

    public bool InOwnBurst => InNoMercy
        || ReadyToBreakMs > 0
        || FrameQuery.RecentlyUsedAction(Frame, NoMercy.Key, 20_000);

    public bool NoMercyPending => !InNoMercy
        && PendingEffectQuery.IsTransitionPending(Frame, NoMercy.Key, 1_500);

    public bool BloodfestPending => BloodfestLeftMs <= 0
        && ReadyToReignMs <= 0
        && PendingEffectQuery.IsTransitionPending(Frame, Bloodfest.Key, 1_500, BloodfestFollowUpIds);

    public bool BurstTransitionPending => NoMercyPending || BloodfestPending;

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public bool ExpectedSoon => !DumpBeforeFightEnd && BurstClock.ExpectedSoon(GcdMs);

    public bool IsDotBlacklisted => Target is { } t && Timeline is { } tl && tl.IsDotBlacklisted(t.DataId);
    public long TargetUptimeMs => Math.Min(FightRemainingMs, DowntimeInMs);

    public bool SonicBreakReady => ReadyToBreakMs > 0
        && !IsDotBlacklisted
        && Hits < (Level >= FatedCircleLevel ? 6 : 7)
        && ReadyOnTarget(Frame, SonicBreak, Target, WithinMeleeRange);

    public ActionCatalogEntry? Combo => PickCombo(Frame, Level, Target, WithinMeleeRange, Hits);
    public bool ComboWouldOvercap => MaxAmmoCap > 0
        && Ammo >= MaxAmmoCap
        && (Combo == SolidBarrel || Combo == DemonSlaughter);

    // 音速破后的倍攻为自身 5 米圆形范围技，必须按真实圆形命中范围判定，避免开启长臂猿后在 5 米外空放。
    public bool HasCircleTarget => Hits > 0 || (Frame.AoeDisabled && HasHostileInCircle(Frame));

    public bool DoubleDownReady => Level >= DoubleDownLevel && AmmoStep < 3 && HasCircleTarget && Ammo >= 2 && Ready(Frame, DoubleDown);

    // 续剑、命运之环和近战精通分别改变烈牙三连的收益；只限制起手，已开连击照常接完。
    public int GnashingTargetLimit => Level switch
    {
        >= MeleeMasteryIILevel => 2,
        >= FatedCircleLevel => 3,
        >= ContinuationLevel => 5,
        _ => 3
    };

    public bool GnashingReady => Level >= GnashingFangLevel
        && Hits <= GnashingTargetLimit
        && Ammo >= 1
        && AmmoStep == 0
        && ReadyOnTarget(Frame, GnashingFang, Target, WithinMeleeRange);

    public bool ReignReady => ReadyToReignMs > 0
        && AmmoStep == 0
        && ReadyOnTarget(Frame, ReignOfBeasts, Target, WithinMeleeRange);

    public ActionCatalogEntry? Spender => AmmoStep < 3 && Ammo >= 1
        ? PickCartridgeSpender(Frame, Level, Target, WithinMeleeRange, Hits)
        : null;

    public bool AllowLightningShot =>
        Target is { } target
        && Policy.MeleeEngagement.EvaluateRangedFiller(
            Frame,
            in target,
            new MeleeRangedFillerPolicy(
                Distance,
                DowntimeInMs,
                SettingQuery.ReadBoolOrDefault(Context, GunbreakerSettings.AutoRangedFiller, true),
                MeleeRange,
                RangedQueueCommitMs: MeleeEngagementSnapshot.ReadConfiguredQueueCommitMs(Context))).Allowed;
}

/// <summary>单帧只读绝枪战士 oGCD 决策上下文（轻量帧核 + 按需只读属性，零堆分配栈结构体）。</summary>
internal readonly ref struct GunbreakerOgcdContext(
    ICombatFrame frame,
    IResolverContext context,
    GunbreakerPolicy policy,
    AcrTimelineView? timeline,
    byte level,
    EntitySnapshot? target,
    bool isSettled)
{
    private static readonly uint[] BloodfestFollowUpIds =
    [
        ReignOfBeasts.CanonicalId,
        DoubleDown.CanonicalId,
        GnashingFang.CanonicalId,
        BurstStrike.CanonicalId,
        FatedCircle.CanonicalId
    ];
    private static readonly uint[] ContinuationFollowUpIds =
    [
        JugularRip.CanonicalId,
        AbdomenTear.CanonicalId,
        EyeGouge.CanonicalId,
        Hypervelocity.CanonicalId,
        FatedBrand.CanonicalId
    ];
    private static readonly ActionCatalogKey[] ContinuationTriggerKeysLv96 =
        [GnashingFang.Key, SavageClaw.Key, WickedTalon.Key, BurstStrike.Key, FatedCircle.Key];
    private static readonly ActionCatalogKey[] ContinuationTriggerKeysLv86 =
        [GnashingFang.Key, SavageClaw.Key, WickedTalon.Key, BurstStrike.Key];
    private static readonly ActionCatalogKey[] ContinuationTriggerKeysLv70 =
        [GnashingFang.Key, SavageClaw.Key, WickedTalon.Key];
    public readonly ICombatFrame Frame = frame;
    public readonly IResolverContext Context = context;
    public readonly GunbreakerPolicy Policy = policy;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly byte Level = level;
    public readonly EntitySnapshot? Target = target;
    public readonly bool IsSettled = isSettled;

    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinBloodfestRange => Distance is <= BloodfestRange;
    public bool Melee => CanReach(Frame, KeenEdge, Target, WithinMeleeRange);
    public int Hits => Policy.GetNearbyTargets(Frame);
    public bool HasCircleTarget => Hits > 0 || (Frame.AoeDisabled && HasHostileInCircle(Frame));
    public bool HasUptime => Melee || HasCircleTarget;
    public bool HasSplashTarget => HasCircleTarget;
    public ResolverResult? Continuation => TryPickContinuation(Frame, Target, WithinMeleeRange, Hostile, Hits);

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => GunbreakerPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, Target.HasValue);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public GunbreakerGauge? Gauge => Frame.JobGauge?.Gunbreaker;
    public byte Ammo => Gauge?.Ammo ?? 0;
    public byte AmmoStep => Gauge?.AmmoComboStep ?? 0;
    public bool InNoMercy => HasStatus(Frame, NoMercyStatus);
    public long NoMercyCdMs => CooldownRemaining(Frame, NoMercy);
    public bool ReadyToReign => HasStatus(Frame, ReadyToReignStatus);

    public bool InOwnBurst => InNoMercy
        || HasStatus(Frame, ReadyToBreakStatus)
        || FrameQuery.RecentlyUsedAction(Frame, NoMercy.Key, 20_000);

    public bool NoMercyPending => !InNoMercy
        && PendingEffectQuery.IsTransitionPending(Frame, NoMercy.Key, 1_500);

    public bool BloodfestPending => !HasStatus(Frame, BloodfestCapStatus)
        && !ReadyToReign
        && PendingEffectQuery.IsTransitionPending(Frame, Bloodfest.Key, 1_500, BloodfestFollowUpIds);

    public bool HasAnyContinuationStatus => HasStatus(Frame, ReadyToRipStatus)
        || HasStatus(Frame, ReadyToTearStatus)
        || HasStatus(Frame, ReadyToGougeStatus)
        || HasStatus(Frame, ReadyToBlastStatus)
        || HasStatus(Frame, ReadyToRazeStatus);

    public bool ContinuationPending
    {
        get
        {
            if (Level < ContinuationLevel || HasAnyContinuationStatus)
                return false;

            var triggerKeys = Level >= FatedBrandLevel
                ? ContinuationTriggerKeysLv96
                : Level >= EnhancedContinuationLevel
                    ? ContinuationTriggerKeysLv86
                    : ContinuationTriggerKeysLv70;
            return PendingEffectQuery.IsTransitionPending(Frame, triggerKeys, 1_000, ContinuationFollowUpIds);
        }
    }

    public bool ReserveWeaveForContinuation =>
        !Frame.ExecutionWindow.CanSubmitGcd
        && Frame.ExecutionWindow.RemainingWeaveCapacity <= 1
        && ContinuationPending;

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);

    // 若小队有团辅职业且起手尚未打完第一套基础连击攒晶壤，或团辅将在 ~1 个 GCD 内落地，短暂延后无情对齐团辅。
    public bool OpenerWaitingForRaidBuff =>
        !BurstClock.HasOpenedBurst
        && Policy.OpenerElapsedMs(Frame) is >= 0 and < 7_000
        && BurstClock.RemainingMs == 0
        && RaidBuffQuery.HasPartyBuffer(Frame)
        && Ammo == 0
        && Level >= SolidBarrelLevel;

    public bool WaitingForImminentRaidBuff
    {
        get
        {
            if (DumpBeforeFightEnd)
                return false;

            var burst = BurstClock;
            return burst.RemainingMs == 0
                && burst.ExpectedInMs is > 0 and <= 5_000
                && burst.ExpectedInMs > Math.Max(1_200L, Frame.ExecutionWindow.GcdRemainingMs ?? 0);
        }
    }

    public bool TimelineBurstHold => Timeline is { HasBurstWindows: true }
        && !Timeline.IsBurstAllowed(TimelineNowMs)
        && Timeline.NextAllowedBurstInMs(TimelineNowMs) <= TimelineBurstHoldLimitMs
        && (FightRemainingMs == long.MaxValue
            || FightRemainingMs > Timeline.NextAllowedBurstInMs(TimelineNowMs) + TimelineBurstHoldLimitMs);

    public bool DowntimeBurstHold => DowntimeInMs is > 0 and <= TimelineBurstHoldLimitMs;

    public DungeonPackMetrics Pack => Policy.GetPackMetrics(Frame, Target);
    public bool HoldBurstForDyingTrash => Target is { } t
        && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in t, Pack, FightRemainingMs);
}
