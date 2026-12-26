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

    public static Vector3? TargetPosition(ICombatFrame frame, bool waitOnTrash, bool forHealing = false)
    {
        if (!TargetQuery.TryHostileTarget(frame, out var target, out _, HealRange)
            || (target.IsInvincible && !forHealing)
            || (waitOnTrash && !TargetQuery.IsBossOrHighEndTarget(frame, in target))
            || target.IsHostile != true || target.PositionYalms is not { } position || !Geometry.IsFinite(position)
            || frame.Player.PositionYalms is not { } self || !Geometry.IsFinite(self)
            || Vector3.DistanceSquared(self, position) > HealRange * HealRange)
            return null;

        return position;
    }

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
            || timeline.FightRemainingMs(nowMs) <= EarthlyStarTotalDurationMs - countdownMs
            || timeline.NextDowntimeInMs(nowMs) <= EarthlyStarTotalDurationMs - countdownMs
            || TargetPosition(frame, waitOnTrash: false) is not { } position)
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
