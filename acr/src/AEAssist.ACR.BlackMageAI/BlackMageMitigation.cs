using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>响应宿主识别的伤害事件，优先对施法源上昏乱，不可达或冷却时开魔罩。</summary>
internal static class BlackMageMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, in request, out var remaining)
            || remaining <= CasterMitigationQuery.MitigationApplicationMs
            || !BlackMagePolicy.TryState(frame, out var level, out _))
            return null;

        var self = frame.Player.ObjectId;
        var addlePending = PendingEffectQuery.IsActionOnDebounce(frame, Addle.Key, 1_500, request.CasterObjectId);
        if (level >= AddleLevel
            && !addlePending
            && CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var addle))
            return addle;

        if (!addlePending
            && RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, ManawardStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, AddleStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Manaward.Key, 1_500)
            && level >= ManawardLevel && BlackMagePolicy.Ready(frame, Manaward))
            return new(Manaward.Key, ActionTarget.Self);

        return null;
    }
}
