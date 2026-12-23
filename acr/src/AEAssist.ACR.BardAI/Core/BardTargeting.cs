using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>为即将提交的百首龙牙箭（12 码扇形）、绝峰/爆破箭（25 码直线）及范围溅射箭技挑选预期总威力最高的主目标（零堆分配）。</summary>
internal sealed class BardTargeting(BardAiRotationEntry entry, BardControl control)
{
    private const int PreferGcdWithinMs = 700;
    private const float LineLengthYalms = 25f;
    private const float LineHalfWidthYalms = 2f;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !RoutineGuard.TryActiveLevel(frame, JobId.Bard, 1, 100, out _))
        {
            return default;
        }

        var actions = BardActionTable.Actions;
        if (frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame)
            && BestTarget(frame, context, in targets, actions, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, actions, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame) =>
        IsEntryReady(frame, BardAction.PitchPerfect)
        || IsEntryReady(frame, BardAction.RainOfDeath);

    private static bool IsEntryReady(ICombatFrame frame, BardAction action)
    {
        ref readonly var catalogEntry = ref BardActions.EntryOf(action);
        return ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, catalogEntry.Key), in catalogEntry, frame.AoeDisabled, out var id)
            && id == catalogEntry.CanonicalId;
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

            var hasMultiHit = AoeTargetingHelper.CountCircleHits(
                position, BardTargetAnalyzer.AoeCircleRadiusYalms, enemies, requireCanBeHitByAoe: true) >= 2;
            if (!hasMultiHit && !weave && hasOrigin)
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                hasMultiHit = AoeTargetingHelper.CountConeHits(
                    origin, facing, BardTargetAnalyzer.AoeConeRangeYalms, BardTargetAnalyzer.AoeConeHalfAngleRadians, enemies, requireCanBeHitByAoe: true) >= 2
                    || AoeTargetingHelper.CountRectHits(
                        origin, facing, LineLengthYalms, LineHalfWidthYalms, enemies, requireCanBeHitByAoe: true) >= 2;
            }

            if (!hasMultiHit)
                continue;

            var entity = candidate.Entity;
            var intent = weave
                ? entry.PreviewOgcd(frame, context, control, in entity)
                : entry.PreviewGcd(frame, context, control, in entity);
            if (intent.Outcome != ResolverOutcome.Execute
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } id
                || !TryResolveBardAreaSpec(actions, id, out var action))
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

    private static bool TryResolveBardAreaSpec(
        IReadOnlyList<SimulatedActionSpec> actions,
        uint resolvedId,
        out SimulatedActionSpec spec)
    {
        if (!AoeTargetingHelper.TryFindAreaAction(actions, resolvedId, out spec, requireHostileOrigin: true))
            return false;

        // 诗人连珠箭/百首龙牙箭真实几何为 12 码 90° 扇形；本地覆写而不改动 BardActionTable 以保持模拟口径一致。
        if (resolvedId is BardActionIds.QuickNock or BardActionIds.Ladonsbite)
        {
            spec = spec with
            {
                RangeYalms = BardTargetAnalyzer.AoeConeRangeYalms,
                AoeRadiusYalms = BardTargetAnalyzer.AoeConeRangeYalms,
                AoeConeHalfAngleRadians = BardTargetAnalyzer.AoeConeHalfAngleRadians
            };
        }

        return true;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        var maxRange = key == BardActions.EntryOf(BardAction.Ladonsbite).Key
            || key == BardActions.EntryOf(BardAction.QuickNock).Key
            ? BardTargetAnalyzer.AoeConeRangeYalms
            : BardTargetAnalyzer.WeaponRangeYalms;
        return AoeTargetingHelper.CanAim(frame, in candidate, key, maxRange);
    }
}
