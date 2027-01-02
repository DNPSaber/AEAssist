using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using static AEAssist.ACR.WarriorAI.WarriorPolicy;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>
/// 单帧只读战士 GCD 决策上下文（轻量帧核与按需只读属性，栈上零堆分配）。
/// </summary>
internal readonly ref struct WarriorGcdContext
{
    private readonly EntitySnapshot _target;

    /// <summary>构造轻量战士单帧 GCD 求值上下文。</summary>
    public WarriorGcdContext(
        WarriorPolicy policy,
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        byte level,
        byte? beast,
        bool hasTarget,
        EntitySnapshot target)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        Beast = beast;
        HasTarget = hasTarget;
        _target = target;
    }

    public WarriorPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public ICallbackContext? Context { get; }
    public AcrTimelineView? Timeline { get; }
    public byte Level { get; }
    public byte? Beast { get; }
    public bool HasTarget { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinCombatReach => WithinMeleeRange
        || (Distance is <= CircleRadius && (Hits > 0 || (Frame.AoeDisabled && HasHostileInCircle(Frame))));
    public bool WithinRangedReach => Distance is <= RangedReach;

    public (int Hits, bool PreferAreaSpenders) NearbyTargets => Policy.GetNearbyTargets(Frame);
    public int Hits => NearbyTargets.Hits;
    public bool PreferAreaSpenders => NearbyTargets.PreferAreaSpenders;

    public long GcdMs => GcdDuration(Frame);
    public long GcdLeadMs => Frame.Encounter.InCombat == true && Frame.ExecutionWindow.GcdRemainingMs is > 0 and { } rem ? rem : 0L;
    public long TimelineNowMs => WarriorPolicy.TimelineNowMs(Frame);
    public long EffectiveNowMs => TimelineNowMs + GcdLeadMs;
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, EffectiveNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, EffectiveNowMs, FightRemainingMs, Frame, HasTarget);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public long? ReleaseRemainingMs =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, ReleaseStatus, out _, out var rem)
            ? (rem == long.MaxValue ? null : rem)
            : null;
    public int ReleaseStacks =>
        StatusQuery.TryGetActive(Frame, Frame.Player.ObjectId, ReleaseStatus, out var stacks, out _)
            ? stacks
            : 0;

    public bool InOwnBurst => ReleaseStacks > 0
        || HasStatus(Frame, RendReadyStatus)
        || HasStatus(Frame, RuinationReadyStatus)
        || HasStatus(Frame, WrathReadyStatus)
        || FrameQuery.RecentlyUsedAction(Frame, Burst.Key, 20_000);

    public bool BurstPending => ReleaseStacks == 0
        && !HasStatus(Frame, BerserkStatus)
        && PendingEffectQuery.IsTransitionPending(Frame, Burst.Key, 1_500, SpenderFollowUpIds);

    public bool InfuriatePending => Level >= ChaosLevel
        ? !HasStatus(Frame, NascentChaosStatus)
            && PendingEffectQuery.IsTransitionPending(Frame, Infuriate.Key, 1_500, ChaosFollowUpIds)
        : (Beast ?? 0) < BeastCost
            && PendingEffectQuery.IsTransitionPending(Frame, Infuriate.Key, 1_500, SpenderFollowUpIds);

    public bool BurstTransitionPending => BurstPending || InfuriatePending;

    public bool WillSpendPendingInfuriate
    {
        get
        {
            if (Level >= ChaosLevel)
            {
                if (Overflow || DumpBeforeFightEnd)
                    return true;

                if (TempestRemainingMs <= 0)
                    return false;

                var burst = BurstClock;
                return burst.RemainingMs > ProcMarginMs || !burst.CanCarry(NascentChaosDurationMs, GcdMs + ProcMarginMs);
            }

            return HasStatus(Frame, BerserkStatus)
                || Overflow
                || RoomBeforeRelease
                || DumpBeforeFightEnd
                || TempestRemainingMs > 0 && (BurstClock.RemainingMs > ProcMarginMs || !ExpectedSoon);
        }
    }

    public bool HoldComboForBurstTransition => BurstPending || (InfuriatePending && WillSpendPendingInfuriate);

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst, GcdLeadMs);
    public bool ExpectedSoon => !DumpBeforeFightEnd && BurstClock.ExpectedSoon(GcdMs);
    public long TempestRemainingMs => Remaining(Frame, TempestStatus);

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

    public bool AllowTomahawk
    {
        get
        {
            if (!HasTarget)
                return false;

            var enabled = SettingQuery.ReadBoolOrDefault(Context, WarriorSettings.AutoRangedFiller, true);
            var queueCommitMs = MeleeEngagementSnapshot.ReadConfiguredQueueCommitMs(Context);
            var target = _target;
            // <70 级狂暴（3 层必暴直）会被飞斧消耗：短暂离圈或靠近中且狂暴剩余充足时暂缓飞斧，避免浪费层数。
            if (HasStatus(Frame, BerserkStatus)
                && !DumpBeforeFightEnd
                && !DowntimeSoon
                && Remaining(Frame, BerserkStatus) > GcdMs + ProcMarginMs)
            {
                if (Distance is <= MeleeRange + MeleeEngagementSnapshot.MicroDisengageMaxGapYalms)
                    return false;

                return Policy.MeleeEngagement.EvaluateRangedFiller(
                    Frame,
                    in target,
                    new MeleeRangedFillerPolicy(
                        Distance,
                        DowntimeInMs,
                        enabled,
                        MeleeRange,
                        BaseHoldMs: 1_500,
                        ExtendedHoldMs: 2_000,
                        RangedQueueCommitMs: queueCommitMs)).Allowed;
            }

            return Policy.MeleeEngagement.EvaluateRangedFiller(
                Frame,
                in target,
                new MeleeRangedFillerPolicy(
                    Distance,
                    DowntimeInMs,
                    enabled,
                    MeleeRange,
                    RangedQueueCommitMs: queueCommitMs)).Allowed;
        }
    }

    public bool IsRendDashUnsafe =>
        Frame.WorldHints.IsDashSafe == false
        || Frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement;

    public bool HoldNonExpiringRend =>
        Frame.Player.IsMoving == true
        && SettingQuery.ReadBoolOrDefault(Context, WarriorSettings.HoldOnslaughtWhileMoving, true);

    public bool InfuriateNeedsRoom => NeedsInfuriateRoom(Frame, Beast, InfuriateCapHorizon(Level, GcdMs));
    public bool RoomBeforeRelease => !HoldBurstForDyingTrash && NeedsRoomBeforeRelease(Frame, Level, Beast, GcdMs);

    public bool SpendBeforeReleaseCombo =>
        !HoldBurstForDyingTrash && !Frame.BurstDisabled && Level >= ReleaseLevel
        && ReleaseStacks == 0 && !HasStatus(Frame, WrathReadyStatus)
        && !HasStatus(Frame, NascentChaosStatus)
        && Beast is >= BeastCost and <= BeastCap - BeastCost
        && Combo is { } next
        && Beast + WarriorActionTable.ComboBeastGain(next, Level) > BeastCap - BeastCost
        && (TempestRemainingMs > GcdMs + ProcMarginMs || (next != StormsEye && next != Tempest))
        && FrameQuery.ActionReadySoon(Frame, Burst.Key, GcdMs)
        && NearChargeCap(FrameQuery.Action(Frame, Infuriate.Key), ReleaseChargeHorizonMs);

    public bool ExtendWithRelease =>
        !Frame.BurstDisabled && !HoldBurstForDyingTrash && !RoomBeforeRelease && ReleaseStacks == 0
        && (Ready(Frame, Burst) && TempestRemainingMs > 4 * GcdMs + ProcMarginMs
            || FrameQuery.ActionReadySoon(Frame, Burst.Key, GcdMs) && TempestRemainingMs > 5 * GcdMs + ProcMarginMs);

    public bool RefreshTempest =>
        TempestRemainingMs <= Math.Clamp(5 * GcdMs, 10_000, 15_000)
        && !ExtendWithRelease
        && TempestRemainingMs <= FightRemainingMs;

    public ActionCatalogEntry? Combo => PickCombo(Frame, Level, Target, WithinMeleeRange, Hits, RefreshTempest);

    public bool Overflow =>
        Combo is { } next && Beast + WarriorActionTable.ComboBeastGain(next, Level) > BeastCap;

    public bool RuinationReady =>
        HasStatus(Frame, RuinationReadyStatus)
        && CanReach(Frame, HeavySwing, Target, WithinMeleeRange)
        && ReadyOnTarget(Frame, Ruination, Target, WithinMeleeRange);

    public bool RendReady =>
        !Frame.IsProactiveAttack
        && !IsRendDashUnsafe
        && DamageDashRangeGuard.Allows(Frame, Distance)
        && HasStatus(Frame, RendReadyStatus)
        && WithinCombatReach
        && CanReach(Frame, Rend, Target, WithinCombatReach)
        && ReadyOnTarget(Frame, Rend, Target, WithinCombatReach);

    public ActionCatalogEntry? Chaos =>
        Beast is >= BeastCost && HasStatus(Frame, NascentChaosStatus)
            ? PickChaos(Frame, Level, Target, WithinMeleeRange, Hits, PreferAreaSpenders)
            : null;

    public ActionCatalogEntry? Spender =>
        Beast is >= BeastCost || ReleaseStacks > 0
            ? PickSpender(Frame, Level, Target, WithinMeleeRange, Hits, PreferAreaSpenders)
            : null;

    public long ChaosRemainingMs => Math.Max(0L, Remaining(Frame, NascentChaosStatus) - GcdLeadMs);
    public long RuinationRemainingMs => Math.Max(0L, Remaining(Frame, RuinationReadyStatus) - GcdLeadMs);
    public long RendRemainingMs => Math.Max(0L, Remaining(Frame, RendReadyStatus) - GcdLeadMs);

    public bool InfuriateAtMax =>
        Beast is > BeastCap - BeastCost && !HasStatus(Frame, NascentChaosStatus)
        && FrameQuery.Action(Frame, Infuriate.Key) is { CurrentCharges: { } infCharges, MaximumCharges: > 1 and { } infMax }
        && infCharges >= infMax;
}

/// <summary>
/// 单帧只读战士 oGCD 决策上下文（轻量帧核与按需只读属性，栈上零堆分配）。
/// </summary>
internal readonly ref struct WarriorOgcdContext
{
    private readonly EntitySnapshot _target;

    /// <summary>构造轻量战士单帧 oGCD 求值上下文。</summary>
    public WarriorOgcdContext(
        WarriorPolicy policy,
        ICombatFrame frame,
        IResolverContext context,
        AcrTimelineView? timeline,
        byte level,
        byte? beast,
        bool hasTarget,
        EntitySnapshot target,
        MotionStateTracker? motion)
    {
        Policy = policy;
        Frame = frame;
        Context = context;
        Timeline = timeline;
        Level = level;
        Beast = beast;
        HasTarget = hasTarget;
        _target = target;
        Motion = motion;
    }

    public WarriorPolicy Policy { get; }
    public ICombatFrame Frame { get; }
    public ICallbackContext? Context { get; }
    public AcrTimelineView? Timeline { get; }
    public byte Level { get; }
    public byte? Beast { get; }
    public bool HasTarget { get; }
    public MotionStateTracker? Motion { get; }

    public EntitySnapshot? Target => HasTarget ? _target : null;
    public ActionTarget Hostile => HasTarget ? ActionTarget.ForObjectId(_target.ObjectId) : default;
    public float? Distance => HasTarget ? FrameQuery.HitboxDistanceYalms(Frame.Player, _target) : null;
    public bool WithinMeleeRange => Distance is <= MeleeRange;
    public bool WithinCombatReach => WithinMeleeRange
        || (Distance is <= CircleRadius && (Hits > 0 || (Frame.AoeDisabled && HasHostileInCircle(Frame))));
    public bool WithinRangedReach => Distance is <= RangedReach;
    public bool Melee => CanReach(Frame, HeavySwing, Target, WithinMeleeRange);
    public int Hits => Policy.GetNearbyTargets(Frame).Hits;
    public bool HasCircleTarget => Hits > 0 || (Frame.AoeDisabled && HasHostileInCircle(Frame));
    public bool HasUptime => Melee || HasCircleTarget;
    public bool HasSplashTarget => HasCircleTarget;
    public bool HasTempest => HasStatus(Frame, TempestStatus);
    public bool CanApplyTempest => Level >= (Frame.AoeDisabled ? TempestSingleLevel : TempestAoeLevel);

    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => WarriorPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => ResolveDowntimeInMs(Timeline, TimelineNowMs, FightRemainingMs, Frame, HasTarget);
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public bool DowntimeSoon => DowntimeInMs <= 2 * GcdMs;

    public bool Releasing =>
        StatusQuery.HasActiveStatus(Frame, Frame.Player.ObjectId, ReleaseStatus);

    public bool InOwnBurst => Releasing
        || HasStatus(Frame, RendReadyStatus)
        || HasStatus(Frame, RuinationReadyStatus)
        || HasStatus(Frame, WrathReadyStatus)
        || FrameQuery.RecentlyUsedAction(Frame, Burst.Key, 20_000);

    public BurstWindowSnapshot BurstClock => Policy.ReadBurstWindow(Frame, Target, Timeline, TimelineNowMs, InOwnBurst);
    public bool ExpectedSoon => !DumpBeforeFightEnd && BurstClock.ExpectedSoon(GcdMs);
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

    public bool RoomBeforeRelease => NeedsRoomBeforeRelease(Frame, Level, Beast, GcdMs);
}
