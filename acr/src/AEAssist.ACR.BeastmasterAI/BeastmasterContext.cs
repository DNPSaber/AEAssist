using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using static AEAssist.ACR.BeastmasterAI.BeastmasterPolicy;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师 GCD 优先级链只读帧上下文（轻量帧核与按需计算属性，栈上零堆分配）。</summary>
internal readonly ref struct BeastmasterGcdContext(
    ICombatFrame frame,
    ICallbackContext? resolverContext,
    BeastmasterDefense defense,
    AcrTimelineView? timeline,
    TimelineSchedule? schedule,
    EntitySnapshot? aimedAt = null)
{
    private const long PendingGraceMs = 1_500;
    private static readonly uint[] BorrowFollowUpIds = [BeastmasterActions.BeastTech.CanonicalId];

    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? ResolverContext = resolverContext;
    public readonly BeastmasterDefense Defense = defense;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly TimelineSchedule? Schedule = schedule;
    private readonly EntitySnapshot? _target = aimedAt ?? AttackTarget(frame);

    public bool IsActiveLevel => TryLevel(Frame, out _);
    public byte Level => RoutineGuard.EffectiveLevel(Frame);
    public long TimelineNowMs => BeastmasterPolicy.TimelineNowMs(Frame);
    public bool IsDowntime => Timeline?.IsGlobalDowntimeAt(TimelineNowMs, Target.HasValue) == true;
    public EntitySnapshot? Target => _target;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public long QueueLeadMs => BeastmasterPolicy.QueueLeadMs(Frame, ActionKind.Gcd);
    public bool ApplyPreQueueMargin => QueueLeadMs > 0 && Frame.Player.IsMoving == true;
    public float EffectiveMeleeRange => ApplyPreQueueMargin ? MathF.Max(0.5f, MeleeRange - PreQueueRangeBufferYalms) : MeleeRange;
    public float EffectiveCaptureRange => ApplyPreQueueMargin ? MathF.Max(0.5f, CaptureRange - PreQueueRangeBufferYalms) : CaptureRange;
    public bool WithinMeleeRange => Distance is { } meleeDistance && meleeDistance <= EffectiveMeleeRange;
    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public bool PackDying => IsDyingDungeonPack(Frame, ResolverContext, Target, Defense, FightRemainingMs);
    public BeastmasterGauge? Gauge => Frame.JobGauge?.Beastmaster;
    public uint ComboLastActionId => Frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
    public bool IsSignatureMovePending => Defense.IsSignatureMovePending(Frame, Gauge);
    public bool IsBorrowPending =>
        Level >= BeastmasterJobFacts.BeastTechLevel
        && !BeastmasterDefense.HasAnyBorrowedInstinct(Frame)
        && PendingEffectQuery.IsTransitionPending(Frame, BeastmasterActions.Borrow.Key, PendingGraceMs, BorrowFollowUpIds);

    public bool CanAttack
    {
        get
        {
            var nowMs = TimelineNowMs;
            if (Timeline?.IsGlobalDowntimeAt(nowMs, Target.HasValue) == true)
                return false;

            var queueLeadMs = QueueLeadMs;
            if (queueLeadMs == 0)
                return true;

            if (Target is not { } liveTarget)
                return false;

            var targetAvailableMs = TargetAvailableRemainingMs(frame, Timeline, Schedule, liveTarget, nowMs);
            return targetAvailableMs == 0L || targetAvailableMs > queueLeadMs + TargetExitSafetyMs;
        }
    }
}

/// <summary>驯兽师 oGCD 优先级链只读帧上下文（轻量帧核与按需计算属性，栈上零堆分配）。</summary>
internal readonly ref struct BeastmasterOgcdContext(
    ICombatFrame frame,
    ICallbackContext? resolverContext,
    AcrTimelineView? timeline,
    TimelineSchedule? schedule,
    BeastmasterDefense? defense,
    EntitySnapshot? aimedAt = null)
{
    public readonly ICombatFrame Frame = frame;
    public readonly ICallbackContext? ResolverContext = resolverContext;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly TimelineSchedule? Schedule = schedule;
    public readonly BeastmasterDefense? Defense = defense;
    private readonly EntitySnapshot? _target = aimedAt ?? AttackTarget(frame);

    public bool IsActiveLevel => TryLevel(Frame, out _);
    public byte Level => RoutineGuard.EffectiveLevel(Frame);
    public EntitySnapshot? Target => _target;
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool Melee => CanReach(Frame, BeastmasterActions.Smash, Target, Distance is <= MeleeRange);
    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public int Hits => NearbyTargets(Frame, Target);
    public bool PackDying => IsDyingDungeonPack(Frame, ResolverContext, Target, Defense, FightRemainingMs);
    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => BeastmasterPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(Frame, TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => Timeline?.EffectiveDowntimeInMs(Frame, TimelineNowMs, Target.HasValue) ?? long.MaxValue;
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public float RangeMargin => QueueLeadMs(Frame, ActionKind.Ogcd) > 0 && Frame.Player.IsMoving == true ? PreQueueRangeBufferYalms : 0f;
    public BeastmasterGauge? Gauge => Frame.JobGauge?.Beastmaster;
    public bool HasFamiliar => Gauge is { ActiveBattlehorn: > 0 };
    public bool InOwnBurst => HasActiveAffinity(Frame, Gauge) || FrameQuery.RecentlyUsedAction(Frame, BeastmasterActions.SignatureMove.Key, 15_000);

    public BurstWindowSnapshot Raid => BurstWindowSnapshot.Read(
        Frame,
        Target,
        Timeline,
        TimelineNowMs,
        Defense?.BurstCadence ?? default,
        InOwnBurst,
        ownMajorCdRemainingMs: null,
        in BurstOptions);
    public bool ExpectedSoon => !DumpBeforeFightEnd && Raid.ExpectedSoon(GcdMs);
    public bool CanSpendKinship => HasFamiliar && BeastmasterPolicy.CanSpendKinship(Frame);

    public bool CanTargetHostileOgcd
    {
        get
        {
            var nowMs = TimelineNowMs;
            if (Timeline?.IsGlobalDowntimeAt(nowMs, Target.HasValue) == true)
                return false;

            var queueLeadMs = QueueLeadMs(Frame, ActionKind.Ogcd);
            if (queueLeadMs == 0)
                return true;

            if (Target is not { } liveTarget)
                return false;

            var targetAvailableMs = TargetAvailableRemainingMs(frame, Timeline, Schedule, liveTarget, nowMs);
            return targetAvailableMs == 0L || targetAvailableMs > queueLeadMs + TargetExitSafetyMs;
        }
    }
}
