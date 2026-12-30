using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>响应宿主识别的团队伤害，在牵制未覆盖且施法者可达时优先牵制，否则开启心眼/天眼通自保。</summary>
internal static class SamuraiMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request, SamuraiExperimentState? experiments = null)
    {
        // 必要减伤请求到达时，自动实验默想让权（释放通道守卫并由本次动作结束引导）；手动默想仍受 ChannelGuard 保护。
        var autoMeditateYielded = experiments?.RequestExitForMitigation() == true;
        if ((!autoMeditateYielded && ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key))
            || !SamuraiPolicy.TryLevel(frame, out var level)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        var self = frame.Player.ObjectId;
        var canUseThirdEye = level >= ThirdEyeLevel
            && RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && remaining <= ThirdEyeDurationMs
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, ThirdEyeStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, TengentsuStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, ThirdEye.Key, 1_500)
            && SamuraiPolicy.Ready(frame, ThirdEye);
        var feintPreparation = canUseThirdEye
            && MitigationTiming.CanFollowUp(frame.ExecutionWindow, remaining, ThirdEye.CanonicalId);

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var feintAction, isPreparation: feintPreparation))
        {
            return feintAction;
        }

        if (canUseThirdEye)
        {
            // 距必吃伤害尚余 > 1.8s、有后续插槽兜底且有效剑气 >= 95、血量健康时，先让位给震天/九天泄气防 100 剑气溢出，再于下插槽开天眼通。
            var effectiveKenki = Math.Max(0, (frame.JobGauge?.Samurai?.Kenki ?? 0) - SamuraiPolicy.PendingSubmittedKenkiCost(frame));
            var hpPercent = FrameQuery.HpPercent(frame.Player) ?? 100;
            var canDumpKenkiFirst = remaining > 1_800
                && MitigationTiming.CanDeferOneGcdForAction(frame.ExecutionWindow, remaining, ThirdEye.CanonicalId)
                && effectiveKenki >= KenkiCap - 5
                && hpPercent > 70
                && ((!frame.AoeDisabled
                        && SamuraiPolicy.Ready(frame, Kyuten)
                        && TargetQuery.CountHostileInCircle(frame.Entities.Span, frame.Player.PositionYalms, CircleRadius) >= 3)
                    || (TargetQuery.TryAttackTarget(frame, out var attackTarget, out _, MeleeRange)
                        && SamuraiPolicy.ReadyOnTarget(frame, Shinten, attackTarget, withinRange: true)));
            if (!canDumpKenkiFirst)
                return new(ThirdEye.Key, ActionTarget.Self);
        }

        return null;
    }
}
