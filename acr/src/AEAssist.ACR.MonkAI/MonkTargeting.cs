using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>为即将提交的范围必杀技、风之应对、火之应对与万象斗气圈/空鸣拳挑选预期总威力最高的主目标。</summary>
internal sealed class MonkTargeting(MonkPolicy policy)
{
    private const int PreferGcdWithinMs = 700;
    private const float MaxHostileAoeRange = 20f;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !MonkPolicy.TryState(frame, out var level, out var gauge))
        {
            return default;
        }

        var actions = MonkActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && gauge.Chakra >= ChakraCost
            && level >= HowlingFistLevel
            && MonkPolicy.Ready(frame, HowlingFist)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, actions, weave: false);
    }

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave)
    {
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? default;
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hasMultiHit = false;
            if (hasOrigin)
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                hasMultiHit = AoeTargetingHelper.CountRectHits(
                    origin, facing, EnlightenmentLineLength, EnlightenmentLineHalfWidth, enemies, requireCanBeHitByAoe: true) >= 2;
            }

            if (!hasMultiHit && !weave)
                hasMultiHit = AoeTargetingHelper.CountCircleHits(position, CircleRadius, enemies, requireCanBeHitByAoe: true) >= 2;

            if (!hasMultiHit)
                continue;

            var intent = weave
                ? policy.PickOgcd(frame, context, candidate.Entity, out _)
                : policy.PickGcd(frame, context, GcdEvalMode.ForecastConstrained, candidate.Entity, out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action, requireHostileOrigin: true))
            {
                continue;
            }

            var decision = AoeTargetingHelper.ScoreAreaSpec(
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

    internal static float MaxRangeFor(byte level, uint actionId)
    {
        var actions = MonkActionTable.ForLevel(level);
        for (var i = 0; i < actions.Count; i++)
        {
            if (actions[i].ActionId == actionId)
                return actions[i].RangeYalms;
        }

        return MaxHostileAoeRange;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        if (!MonkPolicy.TryState(frame, out var level, out _)
            || FrameQuery.Action(frame, key)?.ResolvedId is not { } id)
        {
            return false;
        }

        return AoeTargetingHelper.CanAim(frame, in candidate, key, MaxRangeFor(level, id));
    }
}
