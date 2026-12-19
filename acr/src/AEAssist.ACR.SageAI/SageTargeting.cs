using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Sage;
using static AEAssist4.Jobs.Sage.SageActions;
using static AEAssist4.Jobs.Sage.SageJobFacts;

namespace AEAssist.ACR.SageAI;

/// <summary>为即将提交的发炎、箭毒、魂灵风息与心神风息挑选预期总威力最高的主目标。</summary>
internal sealed class SageTargeting(SagePolicy policy)
{
    private const int PreferGcdWithinMs = 700;
    private readonly GcdForecastFrame _forecastFrame = new();

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !SagePolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = SageActionTable.ForLevel(level);
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && level >= PsycheLevel
            && SagePolicy.Ready(frame, Psyche)
            && BestTarget(frame, context, in targets, actions, level, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        var evalFrame = _forecastFrame.Prepare(frame, SageActions.Catalog);
        try
        {
            var gauge = frame.JobGauge?.Sage;
            var hasGcdAoe = SagePolicy.CanCast(evalFrame, Phlegma)
                || (gauge is { Addersting: > 0 } && SagePolicy.CanCast(evalFrame, Toxikon))
                || (level >= PneumaLevel && SagePolicy.CanCast(evalFrame, Pneuma));
            return hasGcdAoe
                ? BestTarget(frame, context, in targets, actions, level, weave: false, evalFrame)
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
        byte level,
        bool weave,
        ICombatFrame? evalFrame = null)
    {
        var queryFrame = evalFrame ?? frame;
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? Vector3.Zero;
        var checkPneumaLine = !weave && hasOrigin && level >= PneumaLevel && SagePolicy.CanCast(queryFrame, Pneuma);
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, PhlegmaRadius, enemies, requireCanBeHitByAoe: true);
            if (hits < 2 && checkPneumaLine)
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                hits = AoeTargetingHelper.CountRectHits(
                    origin, facing, PneumaRange, PneumaLineHalfWidth, enemies, requireCanBeHitByAoe: true);
            }

            if (hits < 2)
                continue;

            var intent = weave
                ? policy.EvaluateOgcdCore(queryFrame, context, observe: false, candidate.Entity, out _)
                : policy.EvaluateGcdCore(queryFrame, context, observe: false, candidate.Entity, out _);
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

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == Phlegma.Key ? PhlegmaRange : AttackRange;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
