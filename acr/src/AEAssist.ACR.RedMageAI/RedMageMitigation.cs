using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>响应宿主识别的团伤，在昏乱与抗死之间选择最合适的团队减伤。</summary>
internal static class RedMageMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, in request, out var remaining)
            || remaining <= CasterMitigationQuery.MitigationApplicationMs
            || !RoutineGuard.TryActiveLevel(frame, JobId.RedMage, MinLevel, MaxLevel, out var level))
            return null;

        var self = frame.Player.ObjectId;
        if (RangedMitigationQuery.IsStatusCoveringImpact(frame, self, MagickBarrierStatus, remaining))
            return null;

        var addlePending = PendingEffectQuery.IsActionOnDebounce(frame, Addle.Key, 1_500, request.CasterObjectId);
        if (level >= AddleLevel
            && !addlePending
            && CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, SpellRange, out var addle))
            return addle;

        if (!addlePending
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, AddleStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, MagickBarrier.Key, 1_500)
            && level >= MagickBarrierLevel && RedMagePolicy.Ready(frame, MagickBarrier))
            return new(MagickBarrier.Key, ActionTarget.Self);

        return null;
    }
}
