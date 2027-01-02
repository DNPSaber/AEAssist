using System.Numerics;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.AstrologianAI.AstrologianPolicy;
using static AEAssist4.Jobs.Astrologian.AstrologianActions;
using static AEAssist4.Jobs.Astrologian.AstrologianJobFacts;

namespace AEAssist.ACR.AstrologianAI;

/// <summary>地星的自动放置与引爆规则。占卜模式下只预放，由游戏在 20 秒后自然引爆。</summary>
internal readonly record struct AstrologianStar(bool Linked, long? GiantRemainingMs, bool WaitOnTrash)
{
    // 约在占卜前 10 秒放置，令自然爆炸落在 20 秒增益的中段。
    private const long LeadMs = EarthlyStarTotalDurationMs - DivinationDurationMs / 2;
    private const float DamageHitMargin = 1.0f;
    private const float HealEffectiveRadius = EarthlyStarRadius - 0.5f;
    private const float HealComfortRadius = 14.0f;
    private const float LargeHitboxThreshold = 6.0f;
    private const float PartyCoverageRange = HealRange + EarthlyStarRadius;
    private const float MaxVerticalDelta = 15.0f;
    private const float DistanceTieEpsilon = 0.25f;

    private readonly record struct StarPlacementScore(
        int AllyCovered,
        int EnemyHits,
        int ComfortCovered,
        float WorstAllyDist,
        float SumAllyDist,
        float DistToTarget);

    public static Vector3? TargetPosition(ICombatFrame frame, bool waitOnTrash, bool forHealing = false)
    {
        if (!TargetQuery.TryHostileTarget(frame, out var target, out _, HealRange)
            || (target.IsInvincible && !forHealing)
            || (waitOnTrash && !TargetQuery.IsBossOrHighEndTarget(frame, in target))
            || target.IsHostile != true || target.PositionYalms is not { } targetPos || !Geometry.IsFinite(targetPos)
            || frame.Player.PositionYalms is not { } selfPos || !Geometry.IsFinite(selfPos))
            return null;

        var targetHitbox = ReadHitboxRadius(target.HitboxRadiusYalms);
        var maxTargetDist = EarthlyStarRadius + targetHitbox - DamageHitMargin;
        var requireHitTarget = !target.IsInvincible;

        var hasTarget = TryEvaluateCandidate(
            frame, selfPos, targetPos, maxTargetDist, requireHitTarget, targetPos,
            out var targetScore, out var totalAllies);

        var hasBestAlly = false;
        var bestAllyPos = default(Vector3);
        var bestAllyScore = default(StarPlacementScore);

        if (frame.Player.IsDead != true
            && TryEvaluateCandidate(
                frame, selfPos, targetPos, maxTargetDist, requireHitTarget, selfPos,
                out var selfScore, out _))
        {
            hasBestAlly = true;
            bestAllyPos = selfPos;
            bestAllyScore = selfScore;
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!IsCoverageAlly(frame, selfPos, in member) || PartyQuery.IsBlocked(frame, member.ObjectId))
                continue;

            var candidate = member.PositionYalms!.Value;
            if (!TryEvaluateCandidate(
                    frame, selfPos, targetPos, maxTargetDist, requireHitTarget, candidate,
                    out var candidateScore, out _))
                continue;

            if (!hasBestAlly || IsBetter(in candidateScore, in bestAllyScore))
            {
                hasBestAlly = true;
                bestAllyPos = candidate;
                bestAllyScore = candidateScore;
            }
        }

        if (!hasBestAlly)
            return hasTarget ? targetPos : null;
        if (!hasTarget)
            return bestAllyPos;

        // 常规体型目标若脚下已舒适覆盖全队且敌对命中不劣，保持原落点。
        if (targetHitbox < LargeHitboxThreshold
            && targetScore.AllyCovered >= bestAllyScore.AllyCovered
            && targetScore.ComfortCovered == totalAllies
            && targetScore.EnemyHits >= bestAllyScore.EnemyHits)
            return targetPos;

        return IsBetter(in bestAllyScore, in targetScore) ? bestAllyPos : targetPos;
    }

    private static bool TryEvaluateCandidate(
        ICombatFrame frame,
        Vector3 selfPos,
        Vector3 targetPos,
        float maxTargetDist,
        bool requireHitTarget,
        Vector3 candidate,
        out StarPlacementScore score,
        out int totalAllies)
    {
        score = default;
        totalAllies = 0;

        if (!Geometry.IsFinite(candidate)
            || Vector3.DistanceSquared(selfPos, candidate) > HealRange * HealRange)
            return false;

        var distToTarget = HorizontalDistance(candidate, targetPos);
        if (requireHitTarget && distToTarget > maxTargetDist)
            return false;

        var enemyHits = TargetQuery.CountHostileInCircle(frame.Entities.Span, candidate, EarthlyStarRadius);
        var allyCovered = 0;
        var comfortCovered = 0;
        var worstAllyDist = 0f;
        var sumAllyDist = 0f;

        if (frame.Player.IsDead != true)
        {
            totalAllies++;
            AccumulateAlly(
                candidate,
                selfPos,
                ReadHitboxRadius(frame.Player.HitboxRadiusYalms),
                ref allyCovered,
                ref comfortCovered,
                ref worstAllyDist,
                ref sumAllyDist);
        }

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (!IsCoverageAlly(frame, selfPos, in member))
                continue;

            totalAllies++;
            AccumulateAlly(
                candidate,
                member.PositionYalms!.Value,
                ReadHitboxRadius(member.HitboxRadiusYalms),
                ref allyCovered,
                ref comfortCovered,
                ref worstAllyDist,
                ref sumAllyDist);
        }

        score = new(allyCovered, enemyHits, comfortCovered, worstAllyDist, sumAllyDist, distToTarget);
        return true;
    }

    private static bool IsCoverageAlly(ICombatFrame frame, Vector3 selfPos, in PartyMemberSnapshot member) =>
        member.ObjectId != 0
        && member.ObjectId != frame.Player.ObjectId
        && member.IsDead == false
        && member.IsTargetable == true
        && member.PositionYalms is { } pos
        && Geometry.IsFinite(pos)
        && MathF.Abs(pos.Y - selfPos.Y) <= MaxVerticalDelta
        && Vector3.DistanceSquared(selfPos, pos) <= PartyCoverageRange * PartyCoverageRange;

    private static void AccumulateAlly(
        Vector3 candidate,
        Vector3 allyPos,
        float allyHitbox,
        ref int allyCovered,
        ref int comfortCovered,
        ref float worstAllyDist,
        ref float sumAllyDist)
    {
        var allyDist = MathF.Max(0f, HorizontalDistance(candidate, allyPos) - allyHitbox);
        if (allyDist <= HealEffectiveRadius)
            allyCovered++;
        if (allyDist <= HealComfortRadius)
            comfortCovered++;
        if (allyDist > worstAllyDist)
            worstAllyDist = allyDist;
        sumAllyDist += allyDist;
    }

    private static bool IsBetter(in StarPlacementScore a, in StarPlacementScore b)
    {
        if (a.AllyCovered != b.AllyCovered)
            return a.AllyCovered > b.AllyCovered;
        if (a.EnemyHits != b.EnemyHits)
            return a.EnemyHits > b.EnemyHits;
        if (a.ComfortCovered != b.ComfortCovered)
            return a.ComfortCovered > b.ComfortCovered;
        if (MathF.Abs(a.WorstAllyDist - b.WorstAllyDist) > DistanceTieEpsilon)
            return a.WorstAllyDist < b.WorstAllyDist;
        if (MathF.Abs(a.SumAllyDist - b.SumAllyDist) > DistanceTieEpsilon)
            return a.SumAllyDist < b.SumAllyDist;
        return a.DistToTarget < b.DistToTarget;
    }

    private static float HorizontalDistance(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return MathF.Sqrt(dx * dx + dz * dz);
    }

    private static float ReadHitboxRadius(float? radius) =>
        radius is { } value && float.IsFinite(value) && value > 0f ? value : 0f;

    public static bool CanPlace(ICombatFrame frame) =>
        !AstrologianHealing.HasStarStatus(frame)
        && !PendingEffectQuery.IsActionOnDebounce(frame, EarthlyStar.Key, 1_500)
        && Ready(frame, EarthlyStar)
        && FrameQuery.Action(frame, EarthlyStar.Key)?.ResolvedId == EarthlyStar.CanonicalId;

    public static ResolverResult? Preplace(ICombatFrame frame, AcrTimelineView timeline, long nowMs,
        long earliestDivinationMs, long countdownMs = 0)
    {
        if (frame.BurstDisabled || earliestDivinationMs > LeadMs
            || HasStatus(frame, frame.Player.ObjectId, DivinationStatus)
            || IsDivinationInFlight(frame)
            || FrameQuery.Action(frame, Divination.Key) is not { IsUnlocked: true }
            || !CanPlace(frame))
            return null;

        var start = nowMs + earliestDivinationMs;
        if (!timeline.IsBurstAllowed(start))
            start = timeline.NextAllowedBurstStartMs(start) ?? long.MaxValue;
        if (start - nowMs > LeadMs - countdownMs
            || timeline.FightRemainingMs(frame, nowMs) <= EarthlyStarTotalDurationMs - countdownMs
            || TargetPosition(frame, waitOnTrash: false) is not { } position
            || timeline.EffectiveDowntimeInMs(frame, nowMs, hasAttackableTarget: true) <= EarthlyStarTotalDurationMs - countdownMs)
            return null;

        return IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.ForLocation(position), prePull: countdownMs > 0);
    }

    public ResolverResult? TryDetonate(ICombatFrame frame)
    {
        if (Linked || GiantRemainingMs is not > 0)
            return null;
        if (Ready(frame, StellarDetonation))
            return IntentBuild.Ogcd(StellarDetonation.Key, target: ActionTarget.Self);
        if (ActionReadyQuery.TryReadyResolved(FrameQuery.Action(frame, EarthlyStar.Key), EarthlyStar, frame.AoeDisabled, out var resolved)
            && resolved == StellarDetonationId)
            return IntentBuild.Ogcd(EarthlyStar.Key, target: ActionTarget.Self);

        return null;
    }
}
