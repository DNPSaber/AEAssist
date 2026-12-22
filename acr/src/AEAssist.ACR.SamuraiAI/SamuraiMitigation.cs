using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Samurai.SamuraiActions;
using static AEAssist4.Jobs.Samurai.SamuraiJobFacts;

namespace AEAssist.ACR.SamuraiAI;

/// <summary>响应宿主识别的团队伤害，在牵制未覆盖且施法者可达时优先牵制，否则开启心眼/天眼通自保。</summary>
internal static class SamuraiMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.SamuraiMeditateStatus, Meditate.Key)
            || !SamuraiPolicy.TryLevel(frame, out var level))
            return null;

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var feintAction))
        {
            return feintAction;
        }

        var self = frame.Player.ObjectId;
        if (RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            && remaining > MeleeMitigationQuery.MitigationApplicationMs
            && level >= ThirdEyeLevel
            && remaining <= ThirdEyeDurationMs
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, ThirdEyeStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, TengentsuStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, ThirdEye.Key, 1_500)
            && SamuraiPolicy.Ready(frame, ThirdEye))
        {
            return new(ThirdEye.Key, ActionTarget.Self);
        }

        return null;
    }
}
