using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>为即将提交的范围魔法挑选期望总威力最高的主目标。</summary>
internal sealed class BlackMageTargeting(BlackMagePolicy policy)
{
    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !BlackMagePolicy.TryState(frame, out var level, out _))
            return default;

        policy.RefreshTimeline();
        var actions = BlackMageActionTable.ForLevel(level);
        return BestTarget(frame, context, targets, actions);
    }

    private AoeTargetingDecision BestTarget(ICombatFrame frame, ICallbackContext context, in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions)
    {
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, SplashRadius, targets.Enemies.Span);
            if (hits < 2)
                continue;

            var intent = policy.PickGcd(
                frame,
                candidate.Entity,
                hits,
                GcdEvalMode.ForecastConstrained,
                context,
                ignoreWorldMaxCastTime: false,
                out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action))
                continue;

            var decision = AoeTargetingHelper.ScoreCircleSpec(
                frame, targets, candidate, position, intent.Intent.ActionKey, action);
            if (!AoeTargetingQuery.IsBetter(decision, candidate, best, priority, targets.CurrentTargetObjectId)
                || !CanAim(frame, candidate.Entity, intent.Intent.ActionKey))
                continue;
            best = decision;
            priority = candidate.PriorityScore;
        }
        return best;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key) =>
        AoeTargetingHelper.CanAim(frame, in candidate, key, AttackRange);
}
