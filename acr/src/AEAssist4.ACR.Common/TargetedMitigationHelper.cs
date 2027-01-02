using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>近战牵制与法系昏乱共用的敌对目标减伤及职能命令辅助原语（零堆分配）。</summary>
internal static class TargetedMitigationHelper
{
    public static bool TrySelectHostileDebuff(
        ICombatFrame frame,
        in MitigationRequest request,
        in ActionCatalogEntry action,
        float rangeYalms,
        uint statusId,
        long applicationMs,
        out MitigationAction mitigation)
    {
        mitigation = default;
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= applicationMs
            || request.CasterObjectId == 0
            || PendingEffectQuery.IsActionOnDebounce(frame, action.Key, 1_500, request.CasterObjectId)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, statusId, remaining)
            || TargetSelection.Admit(frame, request.CasterObjectId) != TargetAdmission.Admitted
            || !TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster)
            || !TargetQuery.CanReach(frame, action.Key, caster, rangeYalms))
        {
            return false;
        }

        var native = caster.IsHostile == true ? (ulong?)null : request.CasterObjectId;
        var state = FrameQuery.Action(frame, action.Key);
        if (!ActionReadyQuery.TryReadyResolved(state, action, frame.AoeDisabled, out var resolvedId)
            || (!action.RequiresReplacementResolution && resolvedId != action.CanonicalId)
            || !ActionReadyQuery.AcceptsNativeTarget(state, native))
        {
            return false;
        }

        mitigation = new(action.Key, ActionTarget.ForObjectId(request.CasterObjectId));
        return true;
    }

    public static NamedCommandResult TryExecuteHostileCommand(
        ICombatFrame frame,
        in ActionCatalogEntry action,
        float rangeYalms)
    {
        if (!ActionReadyQuery.IsOffCooldownForCommand(frame, action)
            || !TargetQuery.TryHostileTarget(frame, out var target, out var native)
            || !TargetQuery.CanReach(frame, action.Key, target, rangeYalms)
            || !ActionReadyQuery.AcceptsNativeTarget(FrameQuery.Action(frame, action.Key), native))
        {
            return NamedCommandResult.Rejected;
        }

        return NamedCommandResult.Execute(
            IntentBuild.Ogcd(action.Key, target: ActionTarget.ForObjectId(target.ObjectId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });
    }

    public static NamedCommandResult TryExecuteSelfOgcd(ICombatFrame frame, in ActionCatalogEntry action) =>
        ActionReadyQuery.IsOffCooldownForCommand(frame, action)
            ? NamedCommandResult.Execute(IntentBuild.Ogcd(action.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : NamedCommandResult.Rejected;
}
