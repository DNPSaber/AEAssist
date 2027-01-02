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
        ICallbackContext? context,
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
    public ICallbackContext? Context { get; }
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
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, HasTarget);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;
    public long FightOrFlightRemainingMs => Remaining(Frame, FightOrFlightStatus);

    public long RequiescatRemainingMs =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, RequiescatStatus, out _, out var rem) && rem != long.MaxValue
            ? rem
            : 0;
    public int RequiescatStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, RequiescatStatus, out var stacks, out _)
            ? stacks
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

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);

    public bool AllowShieldLob =>
        HasTarget
        && Policy.MeleeEngagement.EvaluateRangedFiller(
            Frame,
            in _target,
            new MeleeRangedFillerPolicy(
                Distance,
                DowntimeInMs,
                SettingQuery.ReadBoolOrDefault(Context, PaladinSettings.AutoRangedFiller, true),
                MeleeRange,
                RangedQueueCommitMs: MeleeEngagementSnapshot.ReadConfiguredQueueCommitMs(Context))).Allowed;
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
        ICallbackContext? context,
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
    public ICallbackContext? Context { get; }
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
    public bool HasCircleTarget => Hits > 0 || (Frame.AoeDisabled && PaladinPolicy.HasHostileInCircle(Frame));
    public bool HasUptime => Melee || HasCircleTarget;
    public bool HasTargetOrUptime => HasTarget || HasCircleTarget;

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => PaladinPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, HasTarget);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;
    public long FightOrFlightRemainingMs => Remaining(Frame, FightOrFlightStatus);

    public int RequiescatStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, RequiescatStatus, out var stacks, out _)
            ? stacks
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

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public bool IsSettled => Motion?.IsSettled(Frame, 1_000) ?? (Frame.Player.IsMoving != true);

    public bool TimelineBurstHold => Timeline is { HasBurstWindows: true }
        && !Timeline.IsBurstAllowed(TimelineNowMs)
        && Timeline.NextAllowedBurstInMs(TimelineNowMs) <= TimelineBurstHoldLimitMs
        && (FightRemainingMs == long.MaxValue
            || FightRemainingMs > Timeline.NextAllowedBurstInMs(TimelineNowMs) + TimelineBurstHoldLimitMs);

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
        HasTarget && DungeonTrashQuery.IsDyingDungeonPackOrBoss(Frame, in _target, Pack, FightRemainingMs);
}
