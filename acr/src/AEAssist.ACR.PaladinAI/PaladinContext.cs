using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.PaladinAI.PaladinPolicy;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>
/// 单帧只读骑士 GCD 决策上下文（轻量帧核与按需只读属性，栈上零堆分配）。
/// </summary>
internal readonly ref struct PaladinGcdContext
{
    private readonly EntitySnapshot _target;

    /// <summary>构造轻量骑士单帧 GCD 求值上下文。</summary>
    public PaladinGcdContext(
        PaladinPolicy policy,
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        byte level,
        bool hasTarget,
        EntitySnapshot target)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        HasTarget = hasTarget;
        _target = target;
    }

    public PaladinPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public IResolverContext Context { get; }
    public AcrTimelineView? Timeline { get; }
    public byte Level { get; }
    public bool HasTarget { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinRangedReach => Distance is <= RangedReach;
    public bool WithinSpellRange => Distance is <= SpellRange;
    public int Hits => Policy.GetNearbyTargets(Frame);

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => PaladinPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;
    public long FightOrFlightRemainingMs => Remaining(Frame, FightOrFlightStatus);

    private StatusSnapshot? RequiescatStatusSnapshot => FrameQuery.Status(Frame, Frame.Player.ObjectId, RequiescatStatus);
    public long RequiescatRemainingMs => RequiescatStatusSnapshot?.RemainingMs ?? 0;
    public int RequiescatStacks => RequiescatStatusSnapshot is { RemainingMs: null or > 0 } req ? req.Stacks ?? 1 : 0;

    public bool InOwnBurst => FightOrFlightRemainingMs > 0
        || RequiescatStacks > 0
        || HasStatus(Frame, ConfiteorReadyStatus)
        || HasStatus(Frame, BladeOfHonorReadyStatus)
        || FrameQuery.RecentlyUsedAction(Frame, FightOrFlight.Key, 20_000);

    public bool FightOrFlightPending =>
        FightOrFlightRemainingMs <= 0
        && PendingEffectQuery.IsTransitionPending(Frame, FightOrFlight.Key, 1_500);

    public bool RequiescatPending =>
        RequiescatStacks == 0
        && !HasStatus(Frame, ConfiteorReadyStatus)
        && PendingEffectQuery.IsTransitionPending(Frame, Requiescat.Key, 1_500);

    public bool BurstTransitionPending => FightOrFlightPending || RequiescatPending;

    public PartyBurstWindow Raid => Policy.ReadPartyBurst(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public BurstRelativeClock BurstClock
    {
        get
        {
            var raid = Raid;
            return Policy.ReadBurstClock(Frame, Timeline, TimelineNowMs, raid.RemainingMs, raid.ExpectedInMs);
        }
    }
}

/// <summary>
/// 单帧只读骑士 oGCD 决策上下文（轻量帧核与按需只读属性，栈上零堆分配）。
/// </summary>
internal readonly ref struct PaladinOgcdContext
{
    private readonly EntitySnapshot _target;

    /// <summary>构造轻量骑士单帧 oGCD 求值上下文。</summary>
    public PaladinOgcdContext(
        PaladinPolicy policy,
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        byte level,
        bool hasTarget,
        EntitySnapshot target,
        MotionStateTracker? motion)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        HasTarget = hasTarget;
        _target = target;
        Motion = motion;
    }

    public PaladinPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public IResolverContext Context { get; }
    public AcrTimelineView? Timeline { get; }
    public byte Level { get; }
    public bool HasTarget { get; }
    public MotionStateTracker? Motion { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool Melee => CanReach(Frame, FastBlade, Target, WithinMeleeRange);
    public int Hits => Policy.GetNearbyTargets(Frame);
    public bool HasUptime => Melee || Hits > 0;
    public bool HasTargetOrUptime => HasTarget || Hits > 0;

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => PaladinPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;
    public long FightOrFlightRemainingMs => Remaining(Frame, FightOrFlightStatus);

    public int RequiescatStacks =>
        FrameQuery.Status(Frame, Frame.Player.ObjectId, RequiescatStatus) is { RemainingMs: null or > 0 } rel
            ? rel.Stacks ?? 1
            : 0;

    public bool InOwnBurst => FightOrFlightRemainingMs > 0
        || RequiescatStacks > 0
        || HasStatus(Frame, ConfiteorReadyStatus)
        || HasStatus(Frame, BladeOfHonorReadyStatus)
        || FrameQuery.RecentlyUsedAction(Frame, FightOrFlight.Key, 20_000);

    public bool FightOrFlightPending =>
        FightOrFlightRemainingMs <= 0
        && PendingEffectQuery.IsTransitionPending(Frame, FightOrFlight.Key, 1_500);

    public bool RequiescatPending =>
        RequiescatStacks == 0
        && !HasStatus(Frame, ConfiteorReadyStatus)
        && PendingEffectQuery.IsTransitionPending(Frame, Requiescat.Key, 1_500);

    public bool BurstTransitionPending => FightOrFlightPending || RequiescatPending;

    public PartyBurstWindow Raid => Policy.ReadPartyBurst(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public BurstRelativeClock BurstClock
    {
        get
        {
            var raid = Raid;
            return Policy.ReadBurstClock(Frame, Timeline, TimelineNowMs, raid.RemainingMs, raid.ExpectedInMs);
        }
    }
    public bool IsSettled => Motion?.IsSettled(Frame, 1_000) ?? (Frame.Player.IsMoving != true);

    public DungeonPackMetrics Pack
    {
        get
        {
            if (!HasTarget)
                return default;

            var target = _target;
            return Policy.GetPackMetrics(Frame, in target);
        }
    }

    public bool HoldBurstForDyingTrash =>
        SettingQuery.ReadBoolOrDefault(Context, PaladinSettings.DungeonSaveBurst, true) && Pack.IsDyingPack();
}
