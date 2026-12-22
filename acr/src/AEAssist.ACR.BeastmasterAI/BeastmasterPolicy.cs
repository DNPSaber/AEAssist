using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Beastmaster;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>驯兽师 Lv 1–50 纯优先级循环：魔兽召唤、1-2-3 蓄力连击、兽心技属性协作循环与 TP/魔兽 TP 调度。</summary>
internal static class BeastmasterPolicy
{
    private const long PrePullBattlehornLeadMs = 3_000;
    internal const long TargetExitSafetyMs = 150;
    private const long KinshipSpendGuardMs = 1_500;
    internal const float PreQueueRangeBufferYalms = 0.75f;
    internal static readonly BurstWindowOptions BurstOptions = new(
        OpenerDelayMs: 9_000,
        SelfBurstDurationMs: 20_000,
        CarryHorizonMs: 15_000);

    public static ResolverResult Always(ICombatFrame frame, IResolverContext? context)
    {
        var window = frame.ExecutionWindow;
        var prePull = frame.Encounter.InCombat != true;
        if (prePull && window.PrePullOpenMs is not (> 0 and <= PrePullBattlehornLeadMs))
            return ResolverResult.NoDecision;

        if ((!window.CanSubmitOgcd && !window.CanSubmitIdleOgcd)
            || !TryLevel(frame, out _)
            || FrameQuery.CannotHardcast(frame)
            || !SettingQuery.ReadBoolOrDefault(context, BeastmasterSettings.AutoSummonBattlehorn, true)
            || frame.JobGauge?.Beastmaster is not { ActiveBattlehorn: 0 }
            || !Ready(frame, Battlehorn1))
        {
            return ResolverResult.NoDecision;
        }

        var summon = IntentBuild.Ogcd(Battlehorn1.Key, target: ActionTarget.Self, prePull: prePull);
        return prePull ? summon : ResolverResult.Execute(summon.Intent with { AllowIdleOgcd = true });
    }

    public static ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext? context,
        BeastmasterDefense defense,
        AcrTimelineView? timeline = null,
        TimelineSchedule? schedule = null) =>
        Gcd(frame, context, defense, timeline, schedule, out _);

    private readonly ref struct AdviceEvalState(
        ICallbackContext? context,
        BeastmasterDefense? defense,
        AcrTimelineView? timeline,
        TimelineSchedule? schedule)
    {
        public readonly ICallbackContext? Context = context;
        public readonly BeastmasterDefense? Defense = defense;
        public readonly AcrTimelineView? Timeline = timeline;
        public readonly TimelineSchedule? Schedule = schedule;
    }

    private static readonly CandidateTargetEvaluator<AdviceEvalState> GcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            EvaluateGcdCore(frame, state.Context, state.Defense!, state.Timeline, state.Schedule, candidate, out ruleId);

    private static readonly CandidateTargetEvaluator<AdviceEvalState> OgcdAdviceEvaluator =
        static (ICombatFrame frame, in EntitySnapshot candidate, in AdviceEvalState state, out string? ruleId) =>
            EvaluateOgcdCore(frame, state.Context, state.Timeline, state.Schedule, state.Defense, candidate, out ruleId);

    private static readonly Func<ICombatFrame, EntitySnapshot, ActionCatalogKey, bool> AdviceCanAim =
        static (frame, candidate, key) => BeastmasterTargeting.CanAim(frame, in candidate, key);

    public static ResolverResult Gcd(
        ICombatFrame frame,
        IResolverContext? context,
        BeastmasterDefense defense,
        AcrTimelineView? timeline,
        TimelineSchedule? schedule,
        out string? matchedRuleId)
    {
        var state = new AdviceEvalState(context, defense, timeline, schedule);
        var result = AoeTargetingHelper.TryResolveAdvice(
                frame,
                FinalStingRange,
                in state,
                GcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim)
            ? suggested
            : EvaluateGcdCore(frame, context, defense, timeline, schedule, aimedAt: null, out matchedRuleId);
        if (result.Outcome == ResolverOutcome.NoDecision
            && frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false, OgcdQueueOpen: true }
            && !BeastmasterDefense.HasAnyBorrowedInstinct(frame))
        {
            var ogcdResult = Ogcd(frame, context, timeline, schedule, defense, out var ogcdRuleId);
            if (ogcdResult.Outcome == ResolverOutcome.Execute && ogcdResult.Intent.AllowIdleOgcd)
            {
                result = ogcdResult;
                matchedRuleId = ogcdRuleId;
            }
        }

        return result;
    }

    internal static ResolverResult EvaluateGcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        BeastmasterDefense defense,
        AcrTimelineView? timeline,
        TimelineSchedule? schedule,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId)
    {
        var ctx = new BeastmasterGcdContext(frame, context, defense, timeline, schedule, aimedAt);
        return BeastmasterGcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    public static ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext? context,
        AcrTimelineView? timeline = null,
        TimelineSchedule? schedule = null,
        BeastmasterDefense? defenseState = null) =>
        Ogcd(frame, context, timeline, schedule, defenseState, out _);

    public static ResolverResult Ogcd(
        ICombatFrame frame,
        IResolverContext? context,
        AcrTimelineView? timeline,
        TimelineSchedule? schedule,
        BeastmasterDefense? defenseState,
        out string? matchedRuleId)
    {
        var state = new AdviceEvalState(context, defenseState, timeline, schedule);
        if (AoeTargetingHelper.TryResolveAdvice(
                frame,
                FinalStingRange,
                in state,
                OgcdAdviceEvaluator,
                out var suggested,
                out matchedRuleId,
                AdviceCanAim))
        {
            return suggested;
        }

        return EvaluateOgcdCore(frame, context, timeline, schedule, defenseState, aimedAt: null, out matchedRuleId);
    }

    internal static ResolverResult EvaluateOgcdCore(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView? timeline,
        TimelineSchedule? schedule,
        BeastmasterDefense? defenseState,
        EntitySnapshot? aimedAt,
        out string? matchedRuleId)
    {
        var ctx = new BeastmasterOgcdContext(frame, context, timeline, schedule, defenseState, aimedAt);
        return BeastmasterOgcdRules.Evaluate(in ctx, out matchedRuleId);
    }

    internal static ActionCatalogEntry? PickInstinctualAxe(
        ICombatFrame frame,
        byte level,
        BeastmasterAffinity gaugeAffinity,
        EntitySnapshot? target,
        bool withinMeleeRange)
    {
        var activeAffinity = ResolveAffinity(frame, gaugeAffinity);
        // 满技力时用与协作技二式相反的属性接三式，优先不附带突进的两招。
        if (level >= MaxLevel && frame.JobGauge?.Beastmaster is { TpGauge: >= TpCap })
        {
            var finishLife = HasStatus(frame, CollaborationRuinStatus) || activeAffinity == BeastmasterAffinity.Moonstalker;
            var finisher = finishLife ? SpinningAxe : GaleAxe;
            if (ReadyOnTarget(frame, finisher, target, withinMeleeRange))
                return finisher;
            var alternate = finishLife ? MountainBuster : ColdWind;
            if (ReadyOnTarget(frame, alternate, target, withinMeleeRange))
                return alternate;
        }
        var preferred = activeAffinity switch
        {
            BeastmasterAffinity.Volant => MountainBuster,
            BeastmasterAffinity.Rampant => ColdWind,
            BeastmasterAffinity.Durant => SpinningAxe,
            BeastmasterAffinity.Eldritch => GaleAxe,
            _ => level >= GaleAxeLevel ? GaleAxe : MountainBuster
        };

        if (ReadyOnTarget(frame, preferred, target, withinMeleeRange))
            return preferred;

        if (ReadyOnTarget(frame, GaleAxe, target, withinMeleeRange))
            return GaleAxe;
        if (ReadyOnTarget(frame, SpinningAxe, target, withinMeleeRange))
            return SpinningAxe;
        if (ReadyOnTarget(frame, ColdWind, target, withinMeleeRange))
            return ColdWind;
        if (ReadyOnTarget(frame, MountainBuster, target, withinMeleeRange))
            return MountainBuster;

        return null;
    }

    internal static BeastmasterAffinity ResolveAffinity(ICombatFrame frame, BeastmasterAffinity gaugeAffinity)
    {
        if (HasStatus(frame, AffinityVolantStatus))
            return BeastmasterAffinity.Volant;
        if (HasStatus(frame, AffinityRampantStatus))
            return BeastmasterAffinity.Rampant;
        if (HasStatus(frame, AffinityDurantStatus))
            return BeastmasterAffinity.Durant;
        if (HasStatus(frame, AffinityEldritchStatus))
            return BeastmasterAffinity.Eldritch;
        return gaugeAffinity;
    }

    internal static bool HasActiveAffinity(ICombatFrame frame, BeastmasterGauge? gauge) =>
        ResolveAffinity(frame, gauge?.CurrentAffinity ?? BeastmasterAffinity.None) != BeastmasterAffinity.None;

    internal static long TimelineNowMs(ICombatFrame frame) =>
        frame.Encounter.InCombat == true && frame.Encounter.CombatElapsedMs is { } elapsed
            ? Math.Max(0L, elapsed)
            : 0L;

    internal static long GcdDuration(ICombatFrame frame) =>
        frame.ExecutionWindow.GcdDurationMs is > 0 and { } ms ? ms : NormalRecastMs;

    internal static bool TryLevel(ICombatFrame frame, out byte level) =>
        RoutineGuard.TryActiveLevel(frame, JobId.Beastmaster, MinLevel, MaxLevel, out level);

    internal static bool Ready(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, action.Key), action, frame.AoeDisabled, out var id)
        && Accepts(action, id);

    internal static bool CanSpendKinship(ICombatFrame frame) =>
        HasStatus(frame, KinshipStatus)
        && !FrameQuery.RecentlyUsedAction(frame, Borrow.Key, KinshipSpendGuardMs)
        && !FrameQuery.RecentlyUsedAction(frame, Release.Key, KinshipSpendGuardMs);

    internal static long QueueLeadMs(ICombatFrame frame, ActionKind kind)
    {
        var animLead = Math.Max(0L, frame.ExecutionWindow.AnimationLockRemainingMs ?? 0L);
        var castLead = frame.Player.IsCasting == true ? Math.Max(0L, frame.Player.CastRemainingMs ?? 0L) : 0L;
        var gcdLead = kind == ActionKind.Gcd ? Math.Max(0L, frame.ExecutionWindow.GcdRemainingMs ?? 0L) : 0L;
        return Math.Max(gcdLead, Math.Max(animLead, castLead));
    }

    internal static long TargetAvailableRemainingMs(
        AcrTimelineView? timeline,
        TimelineSchedule? schedule,
        in EntitySnapshot target,
        long nowMs)
    {
        var remaining = timeline?.NextDowntimeInMs(nowMs) ?? long.MaxValue;
        if (schedule?.Targets is not { Count: > 0 } targets)
            return remaining;

        for (var i = 0; i < targets.Count; i++)
        {
            var entry = targets[i];
            var matched = entry.ObjectId != 0 ? entry.ObjectId == target.ObjectId : entry.DataId == target.DataId;
            if (!matched)
                continue;

            if (entry.DespawnMs is { } despawn)
                remaining = Math.Min(remaining, Math.Max(0L, despawn - nowMs));

            var intervals = entry.Targetable;
            if (intervals.Count > 0)
            {
                var windowEnd = 0L;
                for (var j = 0; j < intervals.Count; j++)
                {
                    var interval = intervals[j];
                    if (nowMs >= interval.StartMs && nowMs < interval.EndMs)
                    {
                        windowEnd = interval.EndMs - nowMs;
                        break;
                    }
                }

                remaining = Math.Min(remaining, windowEnd);
            }
        }

        return remaining;
    }

    internal static bool IsDyingDungeonPack(
        ICombatFrame frame,
        ICallbackContext? context,
        EntitySnapshot? target,
        BeastmasterDefense? defense = null) =>
        target is { } packTarget
        && SettingQuery.ReadBoolOrDefault(context, BeastmasterSettings.DungeonSaveBurst, true)
        && (defense is not null
            ? defense.MeasurePack(frame, in packTarget)
            : DungeonTrashQuery.Measure(frame, packTarget)).IsDyingPack();

    internal static bool ReadyOnTarget(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        EntitySnapshot? target,
        bool withinRange) =>
        Ready(frame, action) && CanReach(frame, action, target, withinRange);

    internal static bool CanReach(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        EntitySnapshot? target,
        bool withinRange) =>
        target is { } enemy
        && (enemy.IsHostile == true || FrameQuery.Action(frame, action.Key)?.NativeAcceptedTargetObjectId == enemy.ObjectId)
        && TargetQuery.CanReach(frame, action.Key, enemy.ObjectId, withinRange);

    internal static ResolverResult SelfOgcd(in ActionCatalogEntry action, bool allowIdle = false) =>
        allowIdle
            ? ResolverResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true })
            : IntentBuild.Ogcd(action.Key, target: ActionTarget.Self);

    internal static bool HasStatus(ICombatFrame frame, uint statusId) =>
        FrameQuery.HasPlayerStatus(in frame, statusId);

    internal static EntitySnapshot? AttackTarget(ICombatFrame frame) =>
        TargetQuery.TryAttackTarget(frame, out var target, out _) ? target : null;

    internal static int NearbyTargets(ICombatFrame frame, EntitySnapshot? target)
    {
        if (frame.AoeDisabled)
            return 0;

        var center = target?.PositionYalms ?? frame.Player.PositionYalms;
        return TargetQuery.CountHostileInCircle(frame.Entities.Span, center, ShieldBashRadius);
    }
}
