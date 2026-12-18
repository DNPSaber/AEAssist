using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>
/// 忍者单帧 GCD 栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核与追踪器快照，
/// 其余状态、AoE 命中、小怪健康度与团辅窗口均按需通过 <c>readonly</c> 属性零堆分配读取。
/// </summary>
internal readonly ref struct NinjaGcdContext(
    NinjaPolicy policy,
    ICombatFrame frame,
    ICallbackContext? context,
    AcrTimelineView? timeline,
    MotionStateTracker? motion,
    byte level,
    EntitySnapshot? target,
    NinjaTrackerSnapshot tracker,
    GcdEvalMode evalMode)
{
    public NinjaPolicy Policy { get; } = policy;
    public ICombatFrame Frame { get; } = frame;
    public ICallbackContext? Context { get; } = context;
    public AcrTimelineView? Timeline { get; } = timeline;
    public MotionStateTracker? Motion { get; } = motion;
    public byte Level { get; } = level;
    public EntitySnapshot? Target { get; } = target;
    public NinjaTrackerSnapshot Tracker { get; } = tracker;
    public GcdEvalMode EvalMode { get; } = evalMode;

    public bool Forecast => EvalMode != GcdEvalMode.Execute;
    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;

    public int SelfHits => Policy.GetSelfHitsCached(Frame);
    public int TargetAoeHits => Policy.GetTargetAoeHitsCached(Frame, Target);

    public long? PrePullCountdown =>
        Frame.ExecutionWindow.PrePullOpenMs is > 0 and { } countdown && Target is not { InCombat: true }
            ? countdown
            : null;

    public bool IsPrePullWindow => PrePullCountdown is > 0;

    public bool IsPullWindowEngage =>
        Frame.ExecutionWindow.PullWindowOpen && Frame.ExecutionWindow.PrePullOpenMs is not > 0;

    public bool IsPrecombatIdle =>
        !IsPrePullWindow
        && !IsPullWindowEngage
        && Frame.Encounter.InCombat != true
        && !Frame.IsProactiveAttack
        && !FrameQuery.IsCurrentTargetInCombat(Frame);

    public bool IsPrePullOrPrecombat => IsPrePullWindow || IsPrecombatIdle;
    public bool IsCombatPhase => !IsPrePullWindow && (!IsPrecombatIdle || (!Forecast && Target is { InCombat: true }));

    public bool HasTenChiJin => NinjaPolicy.HasStatus(Frame, TenChiJinStatus);
    public bool IsTenChiJinPending => NinjaPolicy.IsTenChiJinPending(Frame);
    public bool HasMudra => NinjaPolicy.HasStatus(Frame, MudraStatus);
    public bool HasPendingMudra => NinjaPolicy.HasPendingMudra(Frame);
    public bool HasMudraOrPending => HasMudra || HasPendingMudra;
    public bool IsNinjutsuLocked => HasTenChiJin || IsTenChiJinPending || HasMudra || HasPendingMudra;
    public bool IsKassatsuPending => NinjaPolicy.IsKassatsuPending(Frame);
    public bool HasShadowWalker => NinjaPolicy.HasStatus(Frame, ShadowWalkerStatus);

    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(Context, NinjaSettings.DungeonSaveBurst, true);
    public DungeonPackMetrics Pack => Target is { } trashTarget ? Policy.MeasureTrashCached(Frame, trashTarget) : default;
    public bool TrashDyingSave => Pack.IsDungeonTrash && SaveBurst && Pack.IsDyingPack();
    public bool DotonStationaryOk =>
        Frame.Player.IsMoving != true
        && (!Pack.IsDungeonTrash || (NinjaPolicy.IsSettledForDoton(Frame, Motion) && !Pack.IsDyingPack()));

    public long GcdMs => NinjaPolicy.GcdDuration(Frame);
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => Timeline?.NextDowntimeInMs(TimelineNowMs) ?? long.MaxValue;
    public bool DumpBeforeFightEnd => FightRemainingMs <= 4 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public byte Ninki => Frame.JobGauge?.Ninja?.Ninki ?? 0;
    public byte Kazematoi => Frame.JobGauge?.Ninja?.Kazematoi ?? 0;
    public long ShadowWalker => NinjaPolicy.Remaining(Frame, ShadowWalkerStatus);
    public long Kassatsu => NinjaPolicy.Remaining(Frame, KassatsuStatus);
    public byte RaijuStacks => NinjaPolicy.ReadRaiju(Frame).Stacks;
    public long RaijuRemaining => NinjaPolicy.ReadRaiju(Frame).RemainingMs;
    public long KamaitachiRemaining => NinjaPolicy.Remaining(Frame, PhantomKamaitachiReadyStatus);
    public long KunaiCd => NinjaPolicy.CooldownRemaining(Frame, TrickAttack);
    public long DokumoriCd => NinjaPolicy.CooldownRemaining(Frame, Mug);
    public long EffectiveKunaiWaitMs => NinjaPolicy.EffectiveBurstWaitMs(Timeline, TimelineNowMs, KunaiCd);

    private BurstRelativeClock ReadAnchorOnlyBurstClock()
    {
        var activeRaidRemainingMs = Policy.ReadRaidBuffRemainingCached(Frame, Target?.ObjectId);
        return Tracker.ReadBurstClock(
            Frame,
            Timeline,
            TimelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs: null,
            ownAnchorActive: false,
            ownCycleCooldownRemainingMs: null);
    }

    public PartyBurstWindow RaidBurst => Policy.ReadPartyBurst(Frame, Target, Timeline, TimelineNowMs, ReadAnchorOnlyBurstClock());
    public BurstRelativeClock BurstClock
    {
        get
        {
            var activeRaidRemainingMs = Policy.ReadRaidBuffRemainingCached(Frame, Target?.ObjectId);
            long? ownCycleCd = DokumoriCd is > 0 and < long.MaxValue ? DokumoriCd : null;
            var rawClock = Tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raidExpectedInMs: null,
                Policy.HasOwn120Burst(Frame, Target),
                ownCycleCd);
            if (rawClock.HasObservedBurst || Timeline is { HasBurstWindows: true })
                return rawClock;

            var raid = RaidBurst;
            return Tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raid.ExpectedInMs,
                Policy.HasOwn120Burst(Frame, Target),
                ownCycleCd);
        }
    }
    public bool ExpectedSoon => !DumpBeforeFightEnd && RaidBurst.ExpectedSoon(GcdMs);
    public bool InBurst => Policy.HasOwnBurst(Frame, Target) || RaidBurst.RemainingMs > NinjaPolicy.ProcMarginMs;
    public uint Combo => Frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
    public NinjaMiniState BuildMiniState(ActionStateSnapshot? mudraState) =>
        NinjaMicroRollout.FromGcdContext(in this, mudraState);
}

/// <summary>
/// 忍者单帧 oGCD 栈上求值上下文（<c>readonly ref struct</c>）：仅承载轻量帧核与 <c>lane</c> 标志，
/// 射程、目标命中、小怪健康度、团辅窗口与冷却状态均按需通过 <c>readonly</c> 属性零堆分配读取。
/// </summary>
internal readonly ref struct NinjaOgcdContext(
    NinjaPolicy policy,
    ICombatFrame frame,
    ICallbackContext? context,
    AcrTimelineView? timeline,
    MotionStateTracker? motion,
    byte level,
    EntitySnapshot? target,
    NinjaTrackerSnapshot tracker,
    bool isPull)
{
    public NinjaPolicy Policy { get; } = policy;
    public ICombatFrame Frame { get; } = frame;
    public ICallbackContext? Context { get; } = context;
    public AcrTimelineView? Timeline { get; } = timeline;
    public MotionStateTracker? Motion { get; } = motion;
    public byte Level { get; } = level;
    public EntitySnapshot? Target { get; } = target;
    public NinjaTrackerSnapshot Tracker { get; } = tracker;
    public bool IsPull { get; } = isPull;

    public bool InCombat => Frame.Encounter.InCombat == true;
    public bool IsMudraOrTcjLocked => NinjaPolicy.IsMudraOrTcjLocked(Frame);

    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool MeleeReachable => NinjaPolicy.CanReach(Frame, SpinningEdge, Target, WithinMeleeRange);

    public int SelfHits => Policy.GetSelfHitsCached(Frame);
    public int TargetAoeHits => Policy.GetTargetAoeHitsCached(Frame, Target);
    public int FrogHits => Policy.GetFrogHitsCached(Frame, Target);

    public long GcdMs => NinjaPolicy.GcdDuration(Frame);
    public long TimelineNowMs => Tracker.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => Timeline?.NextDowntimeInMs(TimelineNowMs) ?? long.MaxValue;
    public bool DumpBeforeFightEnd => FightRemainingMs <= 4 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public byte Ninki => Frame.JobGauge?.Ninja?.Ninki ?? 0;
    public byte EffectiveNinki => (byte)Math.Max(0, Ninki - NinjaPolicy.PendingSubmittedNinkiCost(Frame));
    public long ShadowWalker => NinjaPolicy.Remaining(Frame, ShadowWalkerStatus);
    public bool HasHigi => NinjaPolicy.HasStatus(Frame, HigiStatus);
    public bool HasMeisui => NinjaPolicy.HasStatus(Frame, MeisuiStatus);
    public bool HasTenriReady => NinjaPolicy.HasStatus(Frame, TenriJindoReadyStatus);
    public bool IsTrickAttackPending =>
        PendingEffectQuery.IsTransitionPending(Frame, TrickAttack.Key, NinjaPolicy.TransitionGraceMs);
    public bool IsMeisuiPending =>
        PendingEffectQuery.IsTransitionPending(Frame, Meisui.Key, NinjaPolicy.TransitionGraceMs);

    private BurstRelativeClock ReadAnchorOnlyBurstClock()
    {
        var activeRaidRemainingMs = Policy.ReadRaidBuffRemainingCached(Frame, Target?.ObjectId);
        return Tracker.ReadBurstClock(
            Frame,
            Timeline,
            TimelineNowMs,
            activeRaidRemainingMs,
            raidExpectedInMs: null,
            ownAnchorActive: false,
            ownCycleCooldownRemainingMs: null);
    }

    public PartyBurstWindow RaidBurst => Policy.ReadPartyBurst(Frame, Target, Timeline, TimelineNowMs, ReadAnchorOnlyBurstClock());

    public BurstRelativeClock BurstClock
    {
        get
        {
            var activeRaidRemainingMs = Policy.ReadRaidBuffRemainingCached(Frame, Target?.ObjectId);
            long? ownCycleCd = DokumoriCd is > 0 and < long.MaxValue ? DokumoriCd : null;
            var rawClock = Tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raidExpectedInMs: null,
                Policy.HasOwn120Burst(Frame, Target),
                ownCycleCd);
            if (rawClock.HasObservedBurst || Timeline is { HasBurstWindows: true })
                return rawClock;

            var raid = RaidBurst;
            return Tracker.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                activeRaidRemainingMs,
                raid.ExpectedInMs,
                Policy.HasOwn120Burst(Frame, Target),
                ownCycleCd);
        }
    }
    public bool ExpectedSoon => !DumpBeforeFightEnd && RaidBurst.ExpectedSoon(GcdMs);
    public bool HoldBurstForRaid =>
        RaidBurst.ExpectedInMs is > NinjaPolicy.BurstHoldArriveThresholdMs and <= NinjaPolicy.BurstHoldWindowMs
        && !DumpBeforeFightEnd;
    public bool InBurst => Policy.HasOwnBurst(Frame, Target) || RaidBurst.RemainingMs > NinjaPolicy.ProcMarginMs;

    public long KunaiCd => NinjaPolicy.CooldownRemaining(Frame, TrickAttack);
    public long DokumoriCd => NinjaPolicy.CooldownRemaining(Frame, Mug);
    public long BunshinCd => NinjaPolicy.CooldownRemaining(Frame, Bunshin);
    public long KunaiOrTrickRemainingMs => NinjaPolicy.KunaiOrTrickRemaining(Frame, Target);
    public bool BurstAllowed => !Frame.BurstDisabled && (Timeline?.IsBurstAllowed(TimelineNowMs) ?? true);

    public bool SaveBurst => SettingQuery.ReadBoolOrDefault(Context, NinjaSettings.DungeonSaveBurst, true);
    public DungeonPackMetrics Pack => Target is { } targetEnemy ? Policy.MeasureTrashCached(Frame, targetEnemy) : default;
    public bool TrashSave => Pack.IsDungeonTrash && SaveBurst;
    public bool HoldLongTrashBurst => TrashSave && !Pack.HasHealthyPack();
    public bool HoldShortTrashBurst => TrashSave && Pack.IsDyingPack();

    public NinjaMiniState BuildMiniState() =>
        NinjaMicroRollout.FromOgcdContext(in this, FrameQuery.Action(Frame, Ten.Key));
}
