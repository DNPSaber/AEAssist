using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Beastmaster;
using static AEAssist4.Jobs.Beastmaster.BeastmasterActions;
using static AEAssist4.Jobs.Beastmaster.BeastmasterJobFacts;

namespace AEAssist.ACR.BeastmasterAI;

/// <summary>为即将提交的盾击、终极针及 50 级满技力范围强化斧挑选预期总威力最高的主目标。</summary>
internal sealed class BeastmasterTargeting(
    BeastmasterDefense defense,
    AcrTimelineView timeline,
    Func<TimelineSchedule?> scheduleProvider)
{
    private const int PreferGcdWithinMs = 700;
    private const float UpgradedAxeRadius = 5f;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !BeastmasterPolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var schedule = scheduleProvider();
        var actions = BeastmasterActionTable.ForLevel(level);
        var useFinalSting = SettingQuery.ReadBoolOrDefault(context, BeastmasterSettings.UseFinalSting, false);
        var hasOgcd = BeastmasterPolicy.Ready(frame, ShieldBash)
            || (useFinalSting && BeastmasterPolicy.Ready(frame, FinalSting));
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && hasOgcd
            && BestTarget(frame, context, in targets, actions, schedule, useFinalSting, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        if (level < MaxLevel || frame.JobGauge?.Beastmaster is not { TpGauge: >= TpCap })
            return default;

        var evalFrame = _forecastFrame.Prepare(frame, BeastmasterActions.Catalog);
        try
        {
            return BestTarget(frame, context, in targets, actions, schedule, useFinalSting, weave: false, evalFrame);
        }
        finally
        {
            _forecastFrame.Clear();
        }
    }

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        TimelineSchedule? schedule,
        bool useFinalSting,
        bool weave,
        ICombatFrame? evalFrame = null)
    {
        var queryFrame = evalFrame ?? frame;
        var prefilterRadius = weave
            ? (useFinalSting && BeastmasterPolicy.Ready(frame, FinalSting) ? FinalStingRadius : ShieldBashRadius)
            : UpgradedAxeRadius;
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, prefilterRadius, enemies, requireCanBeHitByAoe: true);
            if (hits < 2)
                continue;

            var intent = weave
                ? BeastmasterPolicy.EvaluateOgcdCore(queryFrame, context, timeline, schedule, defense, candidate.Entity, out _)
                : BeastmasterPolicy.EvaluateGcdCore(queryFrame, context, defense, timeline, schedule, candidate.Entity, out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(queryFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !TryResolveAreaSpec(actions, id, out var action))
            {
                continue;
            }

            var decision = AoeTargetingHelper.ScoreCircleSpec(
                frame, in targets, in candidate, position, intent.Intent.ActionKey, in action);
            if (!AoeTargetingQuery.IsBetter(decision, candidate, best, priority, targets.CurrentTargetObjectId)
                || !AoeTargetingHelper.CanAim(frame, candidate.Entity, intent.Intent.ActionKey, action.RangeYalms))
            {
                continue;
            }

            best = decision;
            priority = candidate.PriorityScore;
        }

        return best;
    }

    private static bool TryResolveAreaSpec(
        IReadOnlyList<SimulatedActionSpec> actions,
        uint resolvedId,
        out SimulatedActionSpec spec)
    {
        if (resolvedId is >= 44930u and <= 44933u)
        {
            spec = SimulatedActionSpec.Gcd(resolvedId, rangeYalms: MeleeRange) with
            {
                Potency = InstinctualFullTpPotency,
                AoeRadiusYalms = UpgradedAxeRadius,
                AoeFromSelf = false
            };
            return true;
        }

        return AoeTargetingHelper.TryFindAreaAction(actions, resolvedId, out spec, requireHostileOrigin: true);
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == FinalSting.Key
            ? FinalStingRange
            : key == ShieldBash.Key
                ? ShieldBashRange
                : MeleeRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
