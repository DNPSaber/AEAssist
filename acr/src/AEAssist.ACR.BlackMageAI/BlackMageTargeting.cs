using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>为即将提交的范围魔法挑选期望总威力最高的主目标。</summary>
internal sealed class BlackMageTargeting(BlackMagePolicy policy)
{
    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !BlackMagePolicy.TryState(frame, out var level, out _))
            return default;

        var gauge = frame.JobGauge?.BlackMage ?? default;
        var retargetMode = policy.GetActiveAddRetargetMode(frame);
        if (retargetMode == BlmAddRetargetMode.Lazy
            && ShouldHoldCurrentTargetForFireFinish(frame, level, in gauge, in targets))
            return default;

        policy.RefreshTimeline();
        var actions = BlackMageActionTable.ForLevel(level);
        return BestTarget(frame, context, targets, actions, retargetMode);
    }

    private bool ShouldHoldCurrentTargetForFireFinish(
        ICombatFrame frame,
        byte level,
        in BlackMageGauge gauge,
        in AoeTargetingContext targets)
    {
        if (targets.CurrentTargetObjectId == 0 || !gauge.InAstralFire)
            return false;

        var inFireFinish = (level >= FlareStarLevel && gauge.AstralSoulStacks >= AstralSoulCap)
            || (gauge.UmbralHearts == 0 && (frame.Player.CurrentMp ?? 0) >= FlareMinMp);
        if (!inFireFinish)
            return false;

        var found = false;
        uint currentDataId = 0;
        foreach (ref readonly var enemy in targets.Enemies.Span)
        {
            if (enemy.ObjectId != targets.CurrentTargetObjectId)
                continue;
            if (enemy.IsDead != false || enemy.IsTargetable != true)
                return false;
            currentDataId = enemy.DataId;
            found = true;
            break;
        }

        if (!found)
            return false;

        var timeline = policy.RefreshTimeline();
        var nowMs = frame.Encounter.CombatElapsedMs ?? 0L;
        var despawnMs = timeline.TargetDespawnMs(currentDataId, nowMs);
        if (despawnMs is null)
            return true;

        var gcdMs = frame.ExecutionWindow.GcdDurationMs is > 0 and var raw
            ? Math.Clamp(raw, 1_500L, 3_000L)
            : 2_500L;
        return despawnMs.Value - nowMs > gcdMs * 2L;
    }

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        BlmAddRetargetMode retargetMode)
    {
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (retargetMode == BlmAddRetargetMode.BossOnly
                && candidate.Entity.IsBoss != true
                && candidate.Entity.ObjectId != targets.CurrentTargetObjectId)
                continue;

            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hits = AoeTargetingHelper.CountCircleHits(position, SplashRadius, targets.Enemies.Span);
            if (hits < 2)
                continue;

            var intent = policy.PickGcd(
                frame,
                candidate.Entity,
                hits,
                GcdEvalMode.ForecastConstrained,
                context,
                ignoreWorldMaxCastTime: false,
                out _);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !AoeTargetingHelper.TryFindAreaAction(actions, id, out var action))
                continue;

            var decision = AoeTargetingHelper.ScoreCircleSpec(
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
