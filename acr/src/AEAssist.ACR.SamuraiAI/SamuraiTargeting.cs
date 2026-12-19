using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Samurai;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>为即将提交的扇形范围战技、残心及直线能力技挑选预期总威力最高的主目标。</summary>
internal sealed class SamuraiTargeting(SamuraiPolicy policy)
{
    private const int PreferGcdWithinMs = 700;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !SamuraiPolicy.TryLevel(frame, out var level)
            || ChannelGuard.HoldIfChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key) is not null)
        {
            return default;
        }

        var actions = SamuraiActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame, level)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, actions, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame, byte level)
    {
        var gauge = frame.JobGauge?.Samurai;
        return (level >= GurenLevel && gauge?.Kenki >= SeneiGurenCost && SamuraiPolicy.Ready(frame, Guren))
            || (level >= ZanshinLevel && gauge?.Kenki >= ZanshinCost
                && FrameQuery.HasPlayerStatus(in frame, ZanshinReadyStatus) && SamuraiPolicy.Ready(frame, Zanshin))
            || (level >= ShohaLevel && gauge?.MeditationStacks >= 3 && SamuraiPolicy.Ready(frame, Shoha));
    }

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return default;

        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
            var hasMultiHit = AoeTargetingHelper.CountConeHits(
                origin, facing, ConeRadius, ConeHalfAngleRadians, enemies, requireCanBeHitByAoe: true) >= 2;
            if (!hasMultiHit && weave)
            {
                hasMultiHit = AoeTargetingHelper.CountRectHits(
                    origin, facing, LineLength, LineHalfWidth, enemies, requireCanBeHitByAoe: true) >= 2;
            }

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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == Guren.Key || key == Shoha.Key ? LineLength : ConeRadius;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
