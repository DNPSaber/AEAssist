using System.Numerics;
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

        var isLethal = request.Severity == TimelineEventSeverity.Lethal
            || request.Forecast is { Lethal: true };
        var coveredByRanged = RangedMitigationQuery.IsCoveredByRangedPartyMitigation(frame, remaining);
        var sambaPending = PendingEffectQuery.IsActionOnDebounce(frame, ShieldSamba.Key, 1_500);
        if (!coveredByRanged
            && !sambaPending
            && (!gauge.IsDancing || isLethal)
            && level >= ShieldSambaLevel
            && FrameQuery.ActionReady(frame, ShieldSamba.Key))
        {
            return new(ShieldSamba.Key, ActionTarget.Self);
        }

        if (!gauge.IsDancing
            && DancerPolicy.HasStatus(frame, ImprovisationStatus)
            && DancerPolicy.PickImprovisedFinish(frame) is { } improvisedFinish)
        {
            return new(improvisedFinish.Key, ActionTarget.Self);
        }

        if (!coveredByRanged
            && !sambaPending
            && !gauge.IsDancing
            && SettingQuery.ReadBoolOrDefault(context, DancerSettings.AutoImprovisation, true)
            && frame.Player.IsMoving != true
            && level >= ImprovisationLevel
            && remaining <= ImprovisationLeadMs
            && !DancerPolicy.HasStatus(frame, ImprovisedFinishStatus)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Improvisation.Key, 1_500)
            && DancerPolicy.CanStartImprovisation(frame))
        {
            return new(Improvisation.Key, ActionTarget.Self)
            {
                IsPreparation = MitigationTiming.CanFollowUp(frame.ExecutionWindow, remaining)
            };
        }

        if ((!gauge.IsDancing || isLethal)
            && level >= CuringWaltzLevel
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

        AoeCircle? selfCircle = frame.Player.PositionYalms is { } origin
            ? new AoeCircle(origin, CuringWaltzRadius)
            : null;
        var partnerCircle = DancePartnerCircle(frame);
        if (selfCircle is null && partnerCircle is null)
            return false;

        foreach (ref readonly var member in frame.Party.Span)
        {
            var hpPercent = FrameQuery.HpPercent(member);
            if (member.ObjectId == 0 || member.IsDead == true || hpPercent is <= 0)
                continue;
            if (hpPercent is < 90)
            {
                if ((selfCircle is { } selfArea
                        && MemberInCuringWaltzCircle(frame, in member, in selfArea))
                    || (partnerCircle is { } partnerArea
                        && MemberInCuringWaltzCircle(frame, in member, in partnerArea)))
                    return true;
            }
        }

        return false;
    }

    // 治疗之华尔兹会同时以自身和舞伴为圆心各产生一次范围恢复，不能只检查自身 5 米。
    private static AoeCircle? DancePartnerCircle(ICombatFrame frame)
    {
        var player = frame.Player.ObjectId;
        ulong partnerId = 0;
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            if (status.StatusId != DancePartnerStatus || status.TargetObjectId == player
                || !FrameQuery.IsStatusActive(in status))
                continue;
            if (status.SourceObjectId == player)
            {
                partnerId = status.TargetObjectId;
                break;
            }
            var sourceId = status.SourceObjectId;
            if ((sourceId is null || sourceId == 0 || sourceId == 0xE0000000UL) && partnerId == 0)
                partnerId = status.TargetObjectId;
        }
        if (partnerId == 0)
            return null;

        Vector3? position = null;
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId == partnerId)
            {
                if (member.IsDead == true || FrameQuery.HpPercent(member) is <= 0)
                    return null;
                position = member.PositionYalms;
                break;
            }
        }
        if (position is null)
        {
            foreach (ref readonly var entity in frame.Entities.Span)
            {
                if (entity.ObjectId == partnerId)
                {
                    if (entity.IsDead == true)
                        return null;
                    position = entity.PositionYalms;
                    break;
                }
            }
        }

        return position is { } center ? new AoeCircle(center, CuringWaltzRadius) : null;
    }

    private static bool MemberInCuringWaltzCircle(
        ICombatFrame frame, in PartyMemberSnapshot member, in AoeCircle circle)
    {
        if (member.PositionYalms is not null)
            return circle.Contains(member);

        return FrameQuery.TryPartyEntity(frame, in member, out var entity)
            && circle.Contains(entity);
    }
}
