using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>响应宿主识别的团伤，按昏乱、现成护盾与可用插槽选择减伤。</summary>
internal static class PictomancerMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, in request, out var remaining)
            || remaining <= CasterMitigationQuery.MitigationApplicationMs
            || !RoutineGuard.TryActiveLevel(frame, JobId.Pictomancer, MinLevel, MaxLevel, out var level))
            return null;

        var self = frame.Player.ObjectId;
        if (RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, AddleStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, self, TemperaGrassaStatus, remaining))
            return null;

        var coatActive = FrameQuery.OwnedStatusRemaining(frame, self, TemperaCoatStatus) > 0;
        var canShieldParty = level >= TemperaGrassaLevel && HasNearbyAlly(frame);
        if (coatActive && canShieldParty
            && !PendingEffectQuery.IsActionOnDebounce(frame, TemperaGrassa.Key, 1_500)
            && PictomancerPolicy.Ready(frame, TemperaGrassa))
            return new(TemperaGrassa.Key, ActionTarget.Self);

        var addlePending = PendingEffectQuery.IsActionOnDebounce(frame, Addle.Key, 1_500, request.CasterObjectId);
        if (level >= AddleLevel
            && !addlePending
            && CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var addle))
            return addle;

        var canPrepareGrassa = canShieldParty && MitigationTiming.CanFollowUp(frame.ExecutionWindow, remaining);
        if (addlePending
            || coatActive
            || PendingEffectQuery.IsActionOnDebounce(frame, TemperaCoat.Key, 1_500)
            || (!canPrepareGrassa && !RangedMitigationQuery.TargetsLocalPlayer(frame, in request))
            || level < TemperaCoatLevel || !PictomancerPolicy.Ready(frame, TemperaCoat))
            return null;

        return new(TemperaCoat.Key, ActionTarget.Self)
        {
            IsPreparation = canPrepareGrassa
        };
    }

    private static bool HasNearbyAlly(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return false;
        var circle = new AoeCircle(origin, TemperaGrassaRadius);
        foreach (ref readonly var ally in frame.Party.Span)
            if (ally.ObjectId != 0 && ally.ObjectId != frame.Player.ObjectId && ally.IsDead != true
                && circle.Contains(ally))
                return true;
        return false;
    }
}
