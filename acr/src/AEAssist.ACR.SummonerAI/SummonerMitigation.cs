using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Summoner.SummonerActions;
using static AEAssist4.Jobs.Summoner.SummonerJobFacts;

namespace AEAssist.ACR.SummonerAI;

/// <summary>响应宿主识别的团伤或点名，优先给可达目标施放昏乱，其次施放守护之光自保。</summary>
internal static class SummonerMitigation
{
    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, in request, out var remaining)
            || remaining <= CasterMitigationQuery.MitigationApplicationMs
            || !RoutineGuard.TryActiveLevel(frame, JobId.Summoner, MinLevel, MaxLevel, out var level))
            return null;

        var self = frame.Player.ObjectId;
        var addlePending = PendingEffectQuery.IsActionOnDebounce(frame, Addle.Key, 1_500, request.CasterObjectId);
        if (level >= AddleLevel
            && !addlePending
            && CasterMitigationQuery.TrySelectAddle(frame, in request, in Addle, AddleStatus, AttackRange, out var addle))
            return addle;

        if (!addlePending
            && RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, RadiantAegisStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, AddleStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, RadiantAegis.Key, 2_000)
            && level >= RadiantAegisLevel
            && frame.JobGauge?.Summoner is { SummonRemainingMs: <= 0 } pet && pet.HasCarbuncle
            && FrameQuery.OwnedStatusRemaining(frame, self, RadiantAegisStatus) is not > 0
            && SummonerPolicy.Ready(frame, RadiantAegis))
        {
            return new(RadiantAegis.Key, ActionTarget.Self);
        }

        return null;
    }
}
