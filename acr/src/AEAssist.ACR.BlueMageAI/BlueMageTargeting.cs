using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlueMage;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>为青魔法师范围魔法或能力技挑选预期总威力最高的主目标。</summary>
internal sealed class BlueMageTargeting(BlueMagePolicy policy)
{
    private const int PreferGcdWithinMs = 700;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !BlueMagePolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = BlueMageActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, targets, actions, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        BlueMagePolicy.Ready(frame, ShockStrike)
        || BlueMagePolicy.Ready(frame, JKick)
        || BlueMagePolicy.Ready(frame, Eruption)
        || BlueMagePolicy.Ready(frame, FeatherRain);

    private AoeTargetingDecision BestTarget(ICombatFrame frame, ICallbackContext context, in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions, bool weave)
    {
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? default;
        var checkLine = !weave && hasOrigin
            && (BlueMagePolicy.Ready(frame, WingedReprobation, forecast: true)
                || BlueMagePolicy.Ready(frame, ConvictionMarcato, forecast: true));
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var blazeHits = AoeTargetingHelper.CountCircleHits(position, BlazeRadius, targets.Enemies.Span);
            var hasMultiHit = blazeHits >= 2;
            if (!hasMultiHit && !weave)
            {
                hasMultiHit = AoeTargetingHelper.CountCircleHits(position, MagicHammerRadius, targets.Enemies.Span) >= 2;
                if (!hasMultiHit && checkLine)
                {
                    var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                    hasMultiHit = AoeTargetingHelper.CountRectHits(origin, facing, AttackRange, LineHalfWidth, targets.Enemies.Span) >= 2;
                }
            }
            if (!hasMultiHit)
                continue;

            var intent = weave
                ? policy.PickOgcd(frame, candidate.Entity, blazeHits, context)
                : policy.PickGcd(frame, candidate.Entity, blazeHits, GcdEvalMode.ForecastConstrained, context: context);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action, requireHostileOrigin: true))
            {
                continue;
            }

            var decision = AoeTargetingHelper.ScoreAreaSpec(
                frame, targets, candidate, position, intent.Intent.ActionKey, action, respectAoeFromSelf: true);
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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == Tingle.Key
            ? TingleRange
            : key == FeatherRain.Key
                ? FeatherRainRange
                : AttackRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
