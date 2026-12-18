using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>响应宿主识别的团伤：优先防守之桑巴，其次在适当时机补即兴表演或治疗之华尔兹。</summary>
internal static class DancerMitigation
{
    private const long MitigationApplicationMs = 650;
    private const long CuringWaltzLeadMs = 1_800;
    private const long ImprovisationLeadMs = 5_000;

    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MitigationApplicationMs
            || !DancerPolicy.TryState(frame, out var level, out var gauge))
        {
            return null;
        }

        var self = frame.Player.ObjectId;
        if (ChannelGuard.IsChanneling(frame, ChannelGuard.DancerImprovisationStatus))
        {
            return !gauge.IsDancing && DancerPolicy.PickImprovisedFinish(frame) is { } channelFinish
                ? new(channelFinish.Key, ActionTarget.Self)
                : null;
        }
        if (!DancerPolicy.IsRecentlyFinishedImprovisation(frame)
            && ChannelGuard.IsChannelingOrStarting(frame, ChannelGuard.DancerImprovisationStatus, Improvisation.Key))
        {
            return null;
        }

        var coveredByRanged = RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, remaining);
        if (!coveredByRanged
            && level >= ShieldSambaLevel
            && FrameQuery.ActionReady(frame, ShieldSamba.Key))
        {
            return new(ShieldSamba.Key, ActionTarget.Self);
        }

        if (!gauge.IsDancing
            && FrameQuery.OwnedStatusRemaining(frame, self, ImprovisationStatus) > 0
            && DancerPolicy.PickImprovisedFinish(frame) is { } improvisedFinish)
        {
            return new(improvisedFinish.Key, ActionTarget.Self);
        }

        if (!coveredByRanged
            && !gauge.IsDancing
            && SettingQuery.ReadBoolOrDefault(context, DancerSettings.AutoImprovisation, true)
            && frame.Player.IsMoving != true
            && level >= ImprovisationLevel
            && remaining <= ImprovisationLeadMs
            && FrameQuery.OwnedStatusRemaining(frame, self, ImprovisedFinishStatus) is not > 0
            && DancerPolicy.CanStartImprovisation(frame))
        {
            return new(Improvisation.Key, ActionTarget.Self)
            {
                IsPreparation = MitigationTiming.CanFollowUp(frame.ExecutionWindow, remaining)
            };
        }

        if (level >= CuringWaltzLevel
            && remaining <= CuringWaltzLeadMs
            && FrameQuery.ActionReady(frame, CuringWaltz.Key)
            && NeedsCuringWaltz(frame))
        {
            return new(CuringWaltz.Key, ActionTarget.Self);
        }

        return null;
    }

    private static bool NeedsCuringWaltz(ICombatFrame frame)
    {
        if (FrameQuery.HpPercent(frame.Player) is < 90)
            return true;

        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == 0 || member.IsDead == true)
                continue;
            if (FrameQuery.HpPercent(member) is < 90)
            {
                var distance = FrameQuery.HitboxDistanceYalms(frame.Player, member)
                    ?? (FrameQuery.TryPartyEntity(frame, in member, out var entity)
                        ? FrameQuery.HitboxDistanceYalms(frame.Player, entity)
                        : null);
                if (distance is <= CuringWaltzRadius)
                    return true;
            }
        }

        return false;
    }
}
