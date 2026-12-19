using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Warrior;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>为即将提交的蛮荒崩裂与尽毁挑选预期总威力最高且不跨场突进的主目标。</summary>
internal sealed class WarriorTargeting(WarriorPolicy policy, AcrTimelineView? timeline = null)
{
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !WarriorPolicy.TryLevel(frame, out var level)
            || (!WarriorPolicy.HasStatus(frame, RendReadyStatus) && !WarriorPolicy.HasStatus(frame, RuinationReadyStatus)))
        {
            return default;
        }

        var actions = WarriorActionTable.ForLevel(level);
        var evalFrame = _forecastFrame.Prepare(frame, WarriorActions.Catalog);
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
                    || !CanAim(frame, candidate.Entity, intent.Intent.ActionKey))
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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        // 蛮荒崩裂在策略内限制为近战交战距离（5 码内），避免跨场 20 码突进。
        var maxRange = key == Rend.Key ? CircleRadius : MeleeRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
