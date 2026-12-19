using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.RedMage;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>为即将提交的范围魔法、扇形/直线魔法或范围能力技挑选最高总威力的主目标。</summary>
internal sealed class RedMageTargeting(RedMagePolicy policy)
{
    private const int PreferGcdWithinMs = 700;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !RedMagePolicy.TryState(frame, out var level, out _))
            return default;

        var actions = RedMageActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, targets, actions, weave: true) is { IsValid: true } ogcd)
            return ogcd;

        return BestTarget(frame, context, targets, actions, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        RedMagePolicy.Ready(frame, ContreSixte)
        || RedMagePolicy.Ready(frame, ViceOfThorns)
        || RedMagePolicy.Ready(frame, Prefulgence);

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave)
    {
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? Vector3.Zero;
        var checkContreSixte = weave && RedMagePolicy.Ready(frame, ContreSixte);
        var checkResolutionLine = !weave && hasOrigin && RedMagePolicy.Ready(frame, Resolution, forecast: true);

        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var circleHits = AoeTargetingHelper.CountCircleHits(position, SplashRadius, targets.Enemies.Span);
            var coneHits = circleHits;
            var hasMultiHit = circleHits >= 2;
            if (hasOrigin)
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians ?? 0f);
                coneHits = AoeTargetingHelper.CountConeHits(
                    origin, facing, MoulinetRange, MoulinetConeHalfAngleRadians, targets.Enemies.Span);
                hasMultiHit |= coneHits >= 2;
                if (!hasMultiHit && checkResolutionLine)
                {
                    hasMultiHit = AoeTargetingHelper.CountRectHits(
                        origin, facing, ResolutionLength, ResolutionLineHalfWidth, targets.Enemies.Span) >= 2;
                }
            }

            if (!hasMultiHit && checkContreSixte)
            {
                hasMultiHit = AoeTargetingHelper.CountCircleHits(position, ContreSixteRadius, targets.Enemies.Span) >= 2;
            }

            if (!hasMultiHit)
                continue;

            var intent = weave
                ? policy.PickOgcd(frame, candidate.Entity, circleHits, context: context)
                : policy.ForecastGcd(
                    frame,
                    GcdEvalMode.ForecastConstrained,
                    candidate.Entity,
                    circleHits,
                    coneHits,
                    context);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action))
                continue;

            var decision = AoeTargetingHelper.ScoreAreaSpec(
                frame, targets, candidate, position, intent.Intent.ActionKey, action);
            if (!AoeTargetingQuery.IsBetter(decision, candidate, best, priority, targets.CurrentTargetObjectId)
                || !CanAim(frame, candidate.Entity, intent.Intent.ActionKey))
                continue;

            best = decision;
            priority = candidate.PriorityScore;
        }

        return best;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == Moulinet.Key
            || key == EnchantedMoulinet.Key
            || key == EnchantedMoulinetDeux.Key
            || key == EnchantedMoulinetTrois.Key
            ? MoulinetRange
            : SpellRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
