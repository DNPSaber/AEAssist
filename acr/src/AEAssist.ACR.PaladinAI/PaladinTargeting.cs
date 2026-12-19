using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Paladin;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>为即将提交的信念/荣耀剑系范围战技与能力技挑选预期总威力最高的主目标。</summary>
internal sealed class PaladinTargeting(
    PaladinPolicy policy,
    AcrTimelineView? timeline = null,
    Func<MotionStateTracker?>? motionProvider = null)
{
    private const int PreferGcdWithinMs = 700;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !PaladinPolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = PaladinActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame, level)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        var evalFrame = _forecastFrame.Prepare(frame, PaladinActions.Catalog);
        try
        {
            return HasReadyAreaGcd(evalFrame)
                ? BestTarget(frame, context, in targets, actions, weave: false, evalFrame)
                : default;
        }
        finally
        {
            _forecastFrame.Clear();
        }
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame, byte level) =>
        PaladinPolicy.Ready(frame, BladeOfHonor)
        || (level >= ImperatorLevel && PaladinPolicy.Ready(frame, Requiescat))
        || (level >= ExpiacionLevel && PaladinPolicy.Ready(frame, SpiritsWithin));

    private static bool HasReadyAreaGcd(ICombatFrame frame) =>
        PaladinPolicy.HasStatus(frame, ConfiteorReadyStatus)
        || PaladinPolicy.Ready(frame, BladeOfFaith)
        || PaladinPolicy.Ready(frame, BladeOfTruth)
        || PaladinPolicy.Ready(frame, BladeOfValor);

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave,
        ICombatFrame? evalFrame = null)
    {
        var queryFrame = evalFrame ?? frame;
        var motion = motionProvider?.Invoke();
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

            var intent = weave
                ? policy.EvaluateOgcdCore(queryFrame, context, timeline, out _, motion, candidate.Entity)
                : policy.EvaluateGcdCore(queryFrame, context, timeline, out _, candidate.Entity);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(queryFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action, requireHostileOrigin: true))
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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == SpiritsWithin.Key ? MeleeRange : SpellRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
