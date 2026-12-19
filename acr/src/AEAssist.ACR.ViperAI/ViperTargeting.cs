using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Viper;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>为即将提交的祖灵降临系、盘蛇飞舞及对应续剑挑选预期总威力最高的主目标。</summary>
internal sealed class ViperTargeting(ViperPolicy policy)
{
    private const int PreferGcdWithinMs = 700;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !ViperPolicy.TryState(frame, out var level, out var gauge))
        {
            return default;
        }

        var actions = ViperActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyHostileSplashOgcd(frame, in gauge)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, actions, weave: false);
    }

    private static bool HasReadyHostileSplashOgcd(ICombatFrame frame, in ViperGauge gauge) =>
        gauge.SerpentCombo is >= ViperSerpentCombo.FirstLegacy and <= ViperSerpentCombo.FourthLegacy
        || ViperPolicy.Ready(frame, UncoiledTwinfang)
        || ViperPolicy.Ready(frame, UncoiledTwinblood);

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave)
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

            var intent = weave
                ? policy.PickOgcd(frame, context, candidate.Entity, out _)
                : policy.PickGcd(frame, context, GcdEvalMode.ForecastConstrained, candidate.Entity, out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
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

    internal static float MaxRangeForKey(ActionCatalogKey key)
    {
        if (key == UncoiledFury.Key || key == UncoiledTwinfang.Key || key == UncoiledTwinblood.Key)
            return RangedReach;
        if (key == FirstLegacy.Key || key == SecondLegacy.Key || key == ThirdLegacy.Key || key == FourthLegacy.Key)
            return FollowupRange;
        return MeleeRange;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key) =>
        AoeTargetingHelper.CanAim(frame, in candidate, key, MaxRangeForKey(key));
}
