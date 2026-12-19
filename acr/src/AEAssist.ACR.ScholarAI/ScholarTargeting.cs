using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Scholar;
using static AEAssist4.Jobs.Scholar.ScholarActions;
using static AEAssist4.Jobs.Scholar.ScholarJobFacts;

namespace AEAssist.ACR.ScholarAI;

/// <summary>为即将提交的埋伏之毒挑选预期 DoT 总威力最高的主目标。</summary>
internal sealed class ScholarTargeting(ScholarPolicy policy)
{
    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !ScholarPolicy.TryLevel(frame, out var level)
            || level < BanefulImpactionLevel
            || !ScholarPolicy.HasStatus(frame, frame.Player.ObjectId, ImpactImminentStatus)
            || !ScholarPolicy.Ready(frame, BanefulImpaction))
        {
            return default;
        }

        var actions = ScholarActionTable.ForLevel(level);
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, BanefulImpactionRadius, enemies, requireCanBeHitByAoe: true);
            if (hits < 2)
                continue;

            var intent = policy.EvaluateOgcdCore(frame, context, observe: false, recordCounters: false, candidate.Entity, out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || intent.Intent.ActionKey != BanefulImpaction.Key
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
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
}
