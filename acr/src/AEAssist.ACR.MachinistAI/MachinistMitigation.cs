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

        var isLethal = request.Severity == TimelineEventSeverity.Lethal
            || request.Forecast is { Lethal: true };

        if (tacticianReady)
        {
            return !isLethal && ShouldDeferDuringOverheat(frame, remaining, MachinistActions.Tactician.CanonicalId)
                ? null
                : new(MachinistActions.Tactician.Key, ActionTarget.Self);
        }

        if (dismantleReady
            && request.CasterObjectId != 0
            && TargetSelection.Admit(frame, request.CasterObjectId) == TargetAdmission.Admitted
            && TargetSelection.TryFindEntity(frame, request.CasterObjectId, out var caster)
            && TargetQuery.CanReach(frame, MachinistActions.Dismantle.Key, in caster, MachinistJobFacts.WeaponRangeYalms)
            && ActionReadyQuery.AcceptsNativeTarget(
                FrameQuery.Action(frame, MachinistActions.Dismantle.Key),
                caster.IsHostile == true ? null : request.CasterObjectId))
        {
            return !isLethal && ShouldDeferDuringOverheat(frame, remaining, MachinistActions.Dismantle.CanonicalId)
                ? null
                : new(MachinistActions.Dismantle.Key, ActionTarget.ForObjectId(request.CasterObjectId));
        }

        return null;
    }

    // 过热 1.5s 单插窗口内，若双炎弹/将死即将溢层或野火亟待插入，且减伤可安全延后一拍再覆盖命中，则让位给核心输出能力技。
    private static bool ShouldDeferDuringOverheat(ICombatFrame frame, long remainingMs, uint actionId)
    {
        if (frame.JobGauge?.Machinist is not { OverheatRemainingMs: > 0 }
            || !MitigationTiming.CanDeferOneGcdForAction(frame.ExecutionWindow, remainingMs, actionId))
        {
            return false;
        }

        return IsChargeShotOvercapping(frame, MachinistActions.Gauss)
            || IsChargeShotOvercapping(frame, MachinistActions.Ricochet)
            || (!frame.BurstDisabled && FrameQuery.ActionReady(frame, MachinistActions.Wildfire.Key));
    }

    private static bool IsChargeShotOvercapping(ICombatFrame frame, in ActionCatalogEntry entry)
    {
        if (FrameQuery.Action(frame, entry.Key) is not
            {
                Availability: Availability.Available,
                IsUnlocked: true,
                IsUsable: true,
                MaximumCharges: > 0 and var max,
                CurrentCharges: > 0 and var charges,
                NextChargeRemainingMs: var nextChargeMs,
            })
        {
            return false;
        }

        const long overcapHorizonMs = MachinistJobFacts.BlazingRecastAdvanceMs + MachinistJobFacts.BlazingGcdMs;
        return charges >= max
            || (charges == max - 1 && nextChargeMs is > 0 and <= overcapHorizonMs);
    }
}
