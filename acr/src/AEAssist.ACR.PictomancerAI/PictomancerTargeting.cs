using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Pictomancer;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>为即将提交的范围魔法或能力技挑选有最高总威力的主目标。</summary>
internal sealed class PictomancerTargeting(PictomancerPolicy policy)
{
    // 给共享选择器留出至少一次重评的时间，赶在公共复唱队列打开前改为下一发魔法。
    private const int PreferGcdWithinMs = 700;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !PictomancerPolicy.TryState(frame, out var level, out _))
            return default;

        var actions = PictomancerActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, targets, actions, weave: true) is { IsValid: true } ogcd)
            return ogcd;

        return BestTarget(frame, context, targets, actions, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        PictomancerPolicy.Ready(frame, Moogle)
        || PictomancerPolicy.Ready(frame, Madeen)
        || PictomancerPolicy.Ready(frame, PomMuse)
        || PictomancerPolicy.Ready(frame, WingMuse)
        || PictomancerPolicy.Ready(frame, ClawMuse)
        || PictomancerPolicy.Ready(frame, MawMuse);

    private AoeTargetingDecision BestTarget(ICombatFrame frame, ICallbackContext context, in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions, bool weave)
    {
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? Vector3.Zero;
        var checkPortraitLine = weave && hasOrigin
            && (PictomancerPolicy.Ready(frame, Madeen) || PictomancerPolicy.Ready(frame, Moogle));
        var checkRainbowLine = !weave && hasOrigin
            && FrameQuery.OwnedStatusRemaining(frame, frame.Player.ObjectId, RainbowReady) > 0
            && PictomancerPolicy.Ready(frame, Rainbow, forecast: true);
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, SplashRadius, targets.Enemies.Span);
            var lineHits = 0;
            if (hits < 2 && (checkPortraitLine || checkRainbowLine))
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                lineHits = AoeTargetingHelper.CountRectHits(origin, facing, LineLength, LineHalfWidth, targets.Enemies.Span);
            }

            if (hits < 2 && lineHits < 2)
                continue;

            // 与实战复用同一套动作优先级，候选的聚怪程度也影响单体与群体彩色魔法的选择。
            var intent = weave
                ? policy.PickOgcd(frame, out _, candidate.Entity, hits, context: context)
                : policy.PickGcd(frame, out _, candidate.Entity, hits, forecast: true, context: context);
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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key) =>
        AoeTargetingHelper.CanAim(frame, in candidate, key, AttackRange);
}
