using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

// 优先用策动；策动不可用时，可对能选中且在射程内的施法者使用武装解除。
internal static class MachinistMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.MachinistFlamethrowerStatus, MachinistPolicy.FlamethrowerKey)
            || !MachinistPolicy.TryReadLevel(frame, out _)
            || !RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
            return null;

        var tacticianPending = PendingEffectQuery.IsActionOnDebounce(frame, MachinistActions.Tactician.Key, 1_500);
        var tacticianReady = !tacticianPending && FrameQuery.ActionReady(frame, MachinistActions.Tactician.Key);
        var dismantleReady = !PendingEffectQuery.IsActionOnDebounce(frame, MachinistActions.Dismantle.Key, 1_500, request.CasterObjectId)
            && FrameQuery.ActionReady(frame, MachinistActions.Dismantle.Key);
        if (tacticianPending
            || (!tacticianReady && !dismantleReady)
            || RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, MachinistJobFacts.DismantledStatus, remaining))
            return null;

        if (tacticianReady)
            return new(MachinistActions.Tactician.Key, ActionTarget.Self);

        if (dismantleReady
            && request.CasterObjectId != 0
            && TargetSelection.Admit(frame, request.CasterObjectId) == TargetAdmission.Admitted
            && TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster)
            && TargetQuery.CanReach(frame, MachinistActions.Dismantle.Key, in caster, MachinistJobFacts.WeaponRangeYalms)
            && ActionReadyQuery.AcceptsNativeTarget(
                FrameQuery.Action(frame, MachinistActions.Dismantle.Key),
                caster.IsHostile == true ? null : request.CasterObjectId))
            return new(MachinistActions.Dismantle.Key, ActionTarget.ForObjectId(request.CasterObjectId));
        return null;
    }
}
