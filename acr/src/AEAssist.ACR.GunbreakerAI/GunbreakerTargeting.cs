using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Gunbreaker;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>为即将提交的狮心三连范围战技挑选预期总威力最高的主目标。</summary>
internal sealed class GunbreakerTargeting(GunbreakerPolicy policy, AcrTimelineView? timeline = null)
{
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !GunbreakerPolicy.TryLevel(frame, out var level)
            || level < ReignOfBeastsLevel
            || (!GunbreakerPolicy.HasStatus(frame, ReadyToReignStatus)
                && frame.JobGauge?.Gunbreaker?.AmmoComboStep is not (3 or 4)))
        {
            return default;
        }

        var actions = GunbreakerActionTable.ForLevel(level);
        var evalFrame = _forecastFrame.Prepare(frame, GunbreakerActions.Catalog);
        try
        {
            var best = default(AoeTargetingDecision);
            var priority = double.NegativeInfinity;
            var enemies = targets.Enemies.Span;
            foreach (ref readonly var candidate in targets.Candidates.Span)
            {
                if (candidate.Entity.PositionYalms is not { } position)
                    continue;

                var hits = AoeTargetingHelper.CountCircleHits(position, CircleRadius, enemies, requireCanBeHitByAoe: true);
                if (hits < 2)
                    continue;

                var intent = policy.EvaluateGcdCore(evalFrame, context, timeline, out _, candidate.Entity);
                if (intent.Outcome != ResolverOutcome.Execute
                    || FrameQuery.Action(evalFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                    || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action, requireHostileOrigin: true))
                {
                    continue;
                }

                var decision = AoeTargetingHelper.ScoreCircleSpec(
                    frame, in targets, in candidate, position, intent.Intent.ActionKey, in action);
                if (!AoeTargetingQuery.IsBetter(decision, candidate, best, priority, targets.CurrentTargetObjectId)
                    || !AoeTargetingHelper.CanAim(frame, candidate.Entity, intent.Intent.ActionKey, MeleeRange))
                {
                    continue;
                }

                best = decision;
                priority = candidate.PriorityScore;
            }

            return best;
        }
        finally
        {
            _forecastFrame.Clear();
        }
    }
}
