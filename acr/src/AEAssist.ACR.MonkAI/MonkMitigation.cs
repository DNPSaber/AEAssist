using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Monk.MonkActions;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>响应宿主识别的团伤：按牵制、金刚极意与真言优先级选择减伤。</summary>
internal static class MonkMitigation
{
    private const long MantraLeadMs = 3_000;

    public static MitigationAction? Select(ICombatFrame frame, ICallbackContext context, MitigationRequest request)
    {
        if (!RoutineGuard.TryActiveLevel(frame, JobId.Monk, MinLevel, MaxLevel, out var level))
            return null;

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(frame, in request, in Feint, FeintRange, FeintStatus, out var feintAction))
        {
            return feintAction;
        }

        var self = frame.Player.ObjectId;
        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, request.CasterObjectId, FeintStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, self, RiddleOfEarthStatus, remaining)
            || RangedMitigationQuery.IsStatusCoveringImpact(frame, self, MantraStatus, remaining))
        {
            return null;
        }

        if (RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && level >= RiddleOfEarthLevel
            && ActionReadyQuery.IsReady(frame, RiddleOfEarth))
        {
            return new(RiddleOfEarth.Key, ActionTarget.Self);
        }

        if (level >= MantraLevel
            && remaining <= MantraLeadMs
            && ActionReadyQuery.IsReady(frame, Mantra)
            && HasNearbyAlly(frame))
        {
            return new(Mantra.Key, ActionTarget.Self);
        }

        return null;
    }

    private static bool HasNearbyAlly(ICombatFrame frame)
    {
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0
                && member.ObjectId != frame.Player.ObjectId
                && member.IsDead != true
                && FrameQuery.HitboxDistanceYalms(frame.Player, member) is <= MantraRadius)
            {
                return true;
            }
        }

        return false;
    }
}
