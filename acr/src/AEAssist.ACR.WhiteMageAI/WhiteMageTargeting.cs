using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.WhiteMage;
using static AEAssist4.Jobs.WhiteMage.WhiteMageJobFacts;

namespace AEAssist.ACR.WhiteMageAI;

/// <summary>为即将提交的闪耀 IV 与苦难之心挑选预期总威力最高的主目标。</summary>
internal sealed class WhiteMageTargeting(WhiteMagePolicy policy)
{
    private const float SplashRadius = 5f;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !WhiteMagePolicy.TryLevel(frame, out var level)
            || !((level >= BloodLilyLevel && frame.JobGauge?.WhiteMage?.BloodLily >= LilyCap)
                || (level >= SacredSightLevel && WhiteMagePolicy.HasStatus(frame, frame.Player.ObjectId, SacredSightStatus))))
        {
            return default;
        }

        var actions = WhiteMageActionTable.ForLevel(level);
        var evalFrame = _forecastFrame.Prepare(frame, WhiteMageActions.Catalog);
        try
        {
            var best = default(AoeTargetingDecision);
            var priority = double.NegativeInfinity;
            var enemies = targets.Enemies.Span;
            foreach (ref readonly var candidate in targets.Candidates.Span)
            {
                if (candidate.Entity.PositionYalms is not { } position)
                    continue;

                var hits = AoeTargetingHelper.CountCircleHits(position, SplashRadius, enemies, requireCanBeHitByAoe: true);
                if (hits < 2)
                    continue;

                var intent = policy.EvaluateGcdCore(evalFrame, context, observe: false, candidate.Entity, out _);
                if (intent.Outcome != ResolverOutcome.Execute
                    || FrameQuery.Action(evalFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                    || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action, requireHostileOrigin: true))
                {
                    continue;
                }

                var decision = AoeTargetingHelper.ScoreCircleSpec(
                    frame, in targets, in candidate, position, intent.Intent.ActionKey, in action);
                if (!AoeTargetingQuery.IsBetter(decision, candidate, best, priority, targets.CurrentTargetObjectId)
                    || !AoeTargetingHelper.CanAim(frame, candidate.Entity, intent.Intent.ActionKey, AttackRange))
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
