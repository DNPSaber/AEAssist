using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>响应宿主识别的团伤：优先对施法者施加牵制，不可用或已覆盖时补充神秘纹。</summary>
internal static class ReaperMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Reaper, MinLevel, MaxLevel, out var level)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        var self = frame.Player.ObjectId;
        var canUseArcaneCrest = level >= ArcaneCrestLevel
            && RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && remaining <= ArcaneCrestDurationMs
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, CrestOfTimeBorrowedStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, CrestOfTimeBorrowedAltStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, ArcaneCrest.Key, 1_500)
            && ReaperPolicy.Ready(frame, ArcaneCrest);
        var feintPreparation = canUseArcaneCrest
            && MitigationTiming.CanFollowUp(frame.ExecutionWindow, remaining);

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var feintAction, isPreparation: feintPreparation))
        {
            return feintAction;
        }

        if (canUseArcaneCrest)
            return new(ArcaneCrest.Key, ActionTarget.Self);

        return null;
    }
}
