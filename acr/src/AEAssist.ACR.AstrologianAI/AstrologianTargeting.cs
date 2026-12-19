using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Astrologian;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>为即将提交的重力与神谕挑选预期总威力最高的主目标。</summary>
internal sealed class AstrologianTargeting(
    AstrologianPolicy policy,
    Func<MotionStateTracker?>? motionProvider = null)
{
    private const int PreferGcdWithinMs = 700;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !AstrologianPolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = AstrologianActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && level >= OracleLevel
            && AstrologianPolicy.HasStatus(frame, frame.Player.ObjectId, DiviningStatus)
            && AstrologianPolicy.Ready(frame, Oracle)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        if (targets.Enemies.Length < 3 || level < 45)
            return default;

        var evalFrame = _forecastFrame.Prepare(frame, AstrologianActions.Catalog);
        try
        {
            return AstrologianPolicy.CanCast(evalFrame, Gravity)
                ? BestTarget(frame, context, in targets, actions, weave: false, evalFrame)
                : default;
        }
        finally
        {
            _forecastFrame.Clear();
        }
    }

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
        var radius = weave ? OracleRadius : GravityRadius;
        var minHits = weave ? 2 : 3;
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, radius, enemies, requireCanBeHitByAoe: true);
            if (hits < minHits)
                continue;

            var intent = weave
                ? policy.EvaluateOgcdCore(queryFrame, context, motion, observe: false, candidate.Entity, out _)
                : policy.EvaluateGcdCore(queryFrame, context, motion, observe: false, candidate.Entity, out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(queryFrame, intent.Intent.ActionKey)?.ResolvedId is not { } id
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
