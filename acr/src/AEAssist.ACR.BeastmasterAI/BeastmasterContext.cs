using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using static AEAssist.ACR.BeastmasterAI.BeastmasterPolicy;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师 GCD 优先级链只读帧上下文（轻量帧核与按需计算属性，栈上零堆分配）。</summary>
internal readonly ref struct BeastmasterGcdContext(
    ICombatFrame frame,
    IResolverContext? resolverContext,
    BeastmasterDefense defense,
    AcrTimelineView? timeline,
    TimelineSchedule? schedule)
{
    private const long PendingGraceMs = 1_500;
    private static readonly uint[] BorrowFollowUpIds = [BeastmasterActions.BeastTech.CanonicalId];

    public readonly ICombatFrame Frame = frame;
    public readonly IResolverContext? ResolverContext = resolverContext;
    public readonly BeastmasterDefense Defense = defense;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly TimelineSchedule? Schedule = schedule;

    public bool IsActiveLevel => TryLevel(Frame, out _);
    public byte Level => RoutineGuard.EffectiveLevel(Frame);
    public long TimelineNowMs => BeastmasterPolicy.TimelineNowMs(Frame);
    public bool IsDowntime => Timeline?.IsDowntimeAt(TimelineNowMs) == true;
    public EntitySnapshot? Target => AttackTarget(Frame);
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public long QueueLeadMs => BeastmasterPolicy.QueueLeadMs(Frame, ActionKind.Gcd);
    public bool ApplyPreQueueMargin => QueueLeadMs > 0 && Frame.Player.IsMoving == true;
    public float EffectiveMeleeRange => ApplyPreQueueMargin ? MathF.Max(0.5f, MeleeRange - PreQueueRangeBufferYalms) : MeleeRange;
    public float EffectiveCaptureRange => ApplyPreQueueMargin ? MathF.Max(0.5f, CaptureRange - PreQueueRangeBufferYalms) : CaptureRange;
    public bool WithinMeleeRange => Distance is { } meleeDistance && meleeDistance <= EffectiveMeleeRange;
    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public bool PackDying => IsDyingDungeonPack(Frame, ResolverContext, Target, Defense);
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
            if (Timeline?.IsDowntimeAt(nowMs) == true)
                return false;

            var queueLeadMs = QueueLeadMs;
            if (queueLeadMs == 0)
                return true;

            var targetAvailableMs = Target is { } liveTarget
                ? TargetAvailableRemainingMs(Timeline, Schedule, liveTarget, nowMs)
                : 0L;
            return targetAvailableMs > queueLeadMs + TargetExitSafetyMs;
        }
    }
}

/// <summary>驯兽师 oGCD 优先级链只读帧上下文（轻量帧核与按需计算属性，栈上零堆分配）。</summary>
internal readonly ref struct BeastmasterOgcdContext(
    ICombatFrame frame,
    IResolverContext? resolverContext,
    AcrTimelineView? timeline,
    TimelineSchedule? schedule,
    BeastmasterDefense? defense)
{
    public readonly ICombatFrame Frame = frame;
    public readonly IResolverContext? ResolverContext = resolverContext;
    public readonly AcrTimelineView? Timeline = timeline;
    public readonly TimelineSchedule? Schedule = schedule;
    public readonly BeastmasterDefense? Defense = defense;

    public bool IsActiveLevel => TryLevel(Frame, out _);
    public byte Level => RoutineGuard.EffectiveLevel(Frame);
    public EntitySnapshot? Target => AttackTarget(Frame);
    public float? Distance => Target is { } enemy ? FrameQuery.HitboxDistanceYalms(Frame.Player, enemy) : null;
    public bool Melee => CanReach(Frame, BeastmasterActions.Smash, Target, Distance is <= MeleeRange);
    public ActionTarget Hostile => Target is { } selected ? ActionTarget.ForObjectId(selected.ObjectId) : default;
    public int Hits => NearbyTargets(Frame, Target);
    public bool PackDying => IsDyingDungeonPack(Frame, ResolverContext, Target, Defense);
    public long GcdMs => GcdDuration(Frame);
    public long TimelineNowMs => BeastmasterPolicy.TimelineNowMs(Frame);
    public long FightRemainingMs => Timeline?.FightRemainingMs(TimelineNowMs) ?? long.MaxValue;
    public long DowntimeInMs => Timeline?.NextDowntimeInMs(TimelineNowMs) ?? long.MaxValue;
    public bool DumpBeforeFightEnd => FightRemainingMs <= 3 * GcdMs;
    public float RangeMargin => QueueLeadMs(Frame, ActionKind.Ogcd) > 0 && Frame.Player.IsMoving == true ? PreQueueRangeBufferYalms : 0f;
    public BeastmasterGauge? Gauge => Frame.JobGauge?.Beastmaster;
    public bool HasFamiliar => Gauge is { ActiveBattlehorn: > 0 };
    public bool InOwnBurst => HasActiveAffinity(Frame, Gauge) || FrameQuery.RecentlyUsedAction(Frame, BeastmasterActions.SignatureMove.Key, 15_000);
    private PartyBurstWindow ReadRawRaid() => PartyBurstWindow.Read(Frame, Target, Timeline, TimelineNowMs, InOwnBurst, in BurstOptions);

    public BurstRelativeClock BurstClock
    {
        get
        {
            if (Defense is null)
                return default;

            var rawRaid = ReadRawRaid();
            return Defense.ReadBurstClock(
                Frame,
                Timeline,
                TimelineNowMs,
                rawRaid.RemainingMs,
                rawRaid.ExpectedInMs,
                InOwnBurst);
        }
    }

    public PartyBurstWindow Raid =>
        Defense is not null
            ? PartyBurstWindow.Read(Frame, Target, Timeline, TimelineNowMs, InOwnBurst, in BurstOptions, burstClock: BurstClock)
            : ReadRawRaid();
    public bool ExpectedSoon => !DumpBeforeFightEnd && Raid.ExpectedSoon(GcdMs);
    public bool CanSpendKinship => HasFamiliar && BeastmasterPolicy.CanSpendKinship(Frame);

    public bool CanTargetHostileOgcd
    {
        get
        {
            var nowMs = TimelineNowMs;
            if (Timeline?.IsDowntimeAt(nowMs) == true)
                return false;

            var queueLeadMs = QueueLeadMs(Frame, ActionKind.Ogcd);
            if (queueLeadMs == 0)
                return true;

            var targetAvailableMs = Target is { } liveTarget
                ? TargetAvailableRemainingMs(Timeline, Schedule, liveTarget, nowMs)
                : 0L;
            return targetAvailableMs > queueLeadMs + TargetExitSafetyMs;
        }
    }
}
