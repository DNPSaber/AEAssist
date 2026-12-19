using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.DarkKnight;
using static AEAssist4.Jobs.DarkKnight.DarkKnightActions;
using static AEAssist4.Jobs.DarkKnight.DarkKnightJobFacts;

namespace AEAssist.ACR.DarkKnightAI;

/// <summary>为即将提交的直线范围战技/能力技及吸血深渊挑选预期总威力最高的主目标。</summary>
internal sealed class DarkKnightTargeting(
    DarkKnightPolicy policy,
    AcrTimelineView? timeline = null,
    Func<MotionStateTracker?>? motionProvider = null)
{
    private const int PreferGcdWithinMs = 700;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !DarkKnightPolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = DarkKnightActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        if (!DarkKnightPolicy.HasStatus(frame, ScornStatus))
            return default;

        var evalFrame = _forecastFrame.Prepare(frame, DarkKnightActions.Catalog);
        try
        {
            return BestTarget(frame, context, in targets, actions, weave: false, evalFrame);
        }
        finally
        {
            _forecastFrame.Clear();
        }
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        DarkKnightPolicy.Ready(frame, Shadowbringer)
        || DarkKnightPolicy.Ready(frame, AbyssalDrain)
        || DarkKnightPolicy.Ready(frame, FloodOfDarkness);

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        bool weave,
        ICombatFrame? evalFrame = null)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return default;

        var queryFrame = evalFrame ?? frame;
        var motion = motionProvider?.Invoke();
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
            var lineHits = AoeTargetingHelper.CountRectHits(
                origin, facing, LineLength, LineHalfWidth, enemies, requireCanBeHitByAoe: true);
            var drainHits = weave
                ? AoeTargetingHelper.CountCircleHits(position, CircleRadius, enemies, requireCanBeHitByAoe: true)
                : 0;
            if (lineHits < 2 && drainHits < 2)
                continue;

            var intent = weave
                ? policy.EvaluateOgcdCore(queryFrame, context, timeline, out _, motion, candidate.Entity, lineHits)
                : policy.EvaluateGcdCore(queryFrame, context, timeline, out _, candidate.Entity);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(queryFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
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

    internal static int CountLineHits(ICombatFrame frame, in EntitySnapshot candidate)
    {
        if (frame.Player.PositionYalms is not { } origin || candidate.PositionYalms is not { } position)
            return 0;

        var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
        return AoeTargetingHelper.CountRectHits(
            origin, facing, LineLength, LineHalfWidth, frame.Entities.Span, requireCanBeHitByAoe: true);
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == AbyssalDrain.Key ? RangedReach : LineLength;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
