using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Ninja;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>为即将提交的范围忍术、镰鼬、百雷斩、毒盛、通灵之术与天地人后续挑选预期总威力最高的主目标。</summary>
internal sealed class NinjaTargeting(
    NinjaPolicy policy,
    AcrTimelineView? timeline = null,
    Func<MotionStateTracker?>? motionProvider = null)
{
    private const int PreferGcdWithinMs = 700;
    private const float KatonPotency = 350f;
    private const float HutonPotency = 240f;
    private const float GokaMekkyakuPotency = 850f;

    public AoeTargetingDecision Select(ICombatFrame frame, ICallbackContext context, AoeTargetingContext targets)
    {
        if (!AoeTargetingHelper.CanEvaluateAoe(frame, in targets)
            || !NinjaPolicy.TryLevel(frame, out var level))
        {
            return default;
        }

        var actions = NinjaActionTable.ForLevel(level);
        var motion = motionProvider?.Invoke();
        // 结印或天地人（含落地过渡期）严禁插入任何能力技，也不得预览 oGCD 切目标。
        if (!NinjaPolicy.IsMudraOrTcjLocked(frame)
            && frame.ExecutionWindow.GcdRemainingMs > PreferGcdWithinMs
            && HasReadyAreaOgcd(frame, level)
            && BestTarget(frame, context, in targets, actions, level, motion, weave: true) is { IsValid: true } ogcd)
        {
            return ogcd;
        }

        return BestTarget(frame, context, in targets, actions, level, motion, weave: false);
    }

    private static bool HasReadyAreaOgcd(ICombatFrame frame, byte level) =>
        (level >= KunaisBaneLevel && NinjaPolicy.Ready(frame, TrickAttack))
        || (level >= DokumoriLevel && NinjaPolicy.Ready(frame, Mug))
        || (level >= HellfrogMediumLevel && NinjaPolicy.Ready(frame, HellfrogMedium))
        || (level >= HigiLevel && NinjaPolicy.Ready(frame, DeathfrogMedium))
        || (level >= TenriJindoLevel && NinjaPolicy.Ready(frame, TenriJindo));

    private AoeTargetingDecision BestTarget(
        ICombatFrame frame,
        ICallbackContext context,
        in AoeTargetingContext targets,
        IReadOnlyList<SimulatedActionSpec> actions,
        byte level,
        MotionStateTracker? motion,
        bool weave)
    {
        var hasOrigin = frame.Player.PositionYalms is not null;
        var origin = frame.Player.PositionYalms ?? default;
        var checkDokumoriCone = weave && hasOrigin && level >= DokumoriLevel && NinjaPolicy.Ready(frame, Mug);
        var best = default(AoeTargetingDecision);
        var priority = double.NegativeInfinity;
        var enemies = targets.Enemies.Span;
        foreach (ref readonly var candidate in targets.Candidates.Span)
        {
            if (candidate.Entity.PositionYalms is not { } position)
                continue;

            var hasMultiHit = AoeTargetingHelper.CountCircleHits(position, HellfrogRadius, enemies, requireCanBeHitByAoe: true) >= 2;
            if (!hasMultiHit && checkDokumoriCone)
            {
                var facing = AoeTargetingHelper.FacingTowards(origin, position, frame.Player.FacingRadians);
                hasMultiHit = AoeTargetingHelper.CountConeHits(
                    origin, facing, DokumoriRange, MathF.PI / 2f, enemies, requireCanBeHitByAoe: true) >= 2;
            }

            if (!hasMultiHit)
                continue;

            var intent = weave
                ? policy.EvaluateOgcdCore(frame, context, timeline, motion, candidate.Entity, out _)
                : policy.EvaluateGcdCore(frame, context, timeline, motion, GcdEvalMode.ForecastConstrained, out _, candidate.Entity);
            if (intent.Outcome != ResolverOutcome.Execute
                || intent.Intent.Target.Kind != ActionTargetKind.ObjectId
                || FrameQuery.Action(frame, intent.Intent.ActionKey)?.ResolvedId is not { } resolvedId
                || !TryResolveNinjaAreaSpec(frame, actions, intent.Intent.ActionKey, resolvedId, out var action))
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

    private static bool TryResolveNinjaAreaSpec(
        ICombatFrame frame,
        IReadOnlyList<SimulatedActionSpec> actions,
        ActionCatalogKey key,
        uint resolvedId,
        out SimulatedActionSpec spec)
    {
        if (key == Ninjutsu.Key)
        {
            var effectiveId = resolvedId;
            if (effectiveId == Ninjutsu.CanonicalId)
            {
                var seals = NinjaPolicy.PredictMudraSeals(frame, out _, out _, out _);
                effectiveId = seals switch
                {
                    6 or 7 => NinjaPolicy.HasStatus(frame, KassatsuStatus) ? GokaMekkyakuId : KatonId,
                    27 or 30 => HutonId,
                    _ => 0u
                };
            }

            var potency = effectiveId switch
            {
                KatonId => KatonPotency,
                HutonId => HutonPotency,
                GokaMekkyakuId => GokaMekkyakuPotency,
                _ => 0f
            };
            if (potency <= 0f)
            {
                spec = default;
                return false;
            }

            spec = SimulatedActionSpec.Gcd(effectiveId, rangeYalms: RangedReach) with
            {
                Potency = potency,
                AoeRadiusYalms = AoeCircleRadius,
                AoeFromSelf = false
            };
            return true;
        }

        return AoeTargetingHelper.TryFindAreaAction(actions, resolvedId, out spec, requireHostileOrigin: true);
    }

    internal static float MaxRangeFor(byte level, ActionCatalogKey key, uint resolvedId)
    {
        if (key == Ninjutsu.Key)
            return RangedReach;

        var actions = NinjaActionTable.ForLevel(level);
        for (var i = 0; i < actions.Count; i++)
        {
            if (actions[i].ActionId == resolvedId)
                return actions[i].RangeYalms;
        }

        return RangedReach;
    }

    internal static bool CanAim(ICombatFrame frame, in EntitySnapshot candidate, ActionCatalogKey key)
    {
        if (!NinjaPolicy.TryLevel(frame, out var level)
            || FrameQuery.Action(frame, key)?.ResolvedId is not { } id)
        {
            return false;
        }

        return AoeTargetingHelper.CanAim(frame, in candidate, key, MaxRangeFor(level, key, id));
    }
}
