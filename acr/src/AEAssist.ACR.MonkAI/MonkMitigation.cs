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

        if (!RangedMitigationQuery.TryTimeToImpactMs(frame, request, out var remaining)
            || remaining <= MeleeMitigationQuery.MitigationApplicationMs)
        {
            return null;
        }

        var self = frame.Player.ObjectId;
        var riddlePending = PendingEffectQuery.IsActionOnDebounce(frame, RiddleOfEarth.Key, 1_500);
        var canRiddleOfEarth = RangedMitigationQuery.TargetsLocalPlayer(frame, in request)
            && level >= RiddleOfEarthLevel
            && remaining <= RiddleOfEarthDurationMs
            && !riddlePending
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, RiddleOfEarthStatus, remaining)
            && ActionReadyQuery.IsReady(frame, RiddleOfEarth);

        if (level >= FeintLevel
            && MeleeMitigationQuery.TrySelectFeint(
                frame,
                in request,
                in Feint,
                FeintRange,
                FeintStatus,
                out var feintAction,
                isPreparation: canRiddleOfEarth))
        {
            return feintAction;
        }

        // 队友或上一波团伤残留的牵制、以及无减伤效果的真言均不得阻断金刚极意（20% 个人减伤 + 金刚周天群疗）。
        if (canRiddleOfEarth)
            return new(RiddleOfEarth.Key, ActionTarget.Self);

        if (!riddlePending
            && level >= MantraLevel
            && remaining <= MantraLeadMs
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, RiddleOfEarthStatus, remaining)
            && !RangedMitigationQuery.IsStatusCoveringImpact(frame, self, MantraStatus, remaining)
            && !PendingEffectQuery.IsActionOnDebounce(frame, Mantra.Key, 1_500)
            && ActionReadyQuery.IsReady(frame, Mantra)
            && HasNearbyAlly(frame))
        {
            return new(Mantra.Key, ActionTarget.Self);
        }

        return null;
    }

    private static bool HasNearbyAlly(ICombatFrame frame)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return false;
        var circle = new AoeCircle(origin, MantraRadius);
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (member.ObjectId != 0
                && member.ObjectId != frame.Player.ObjectId
                && member.IsDead != true
                && circle.Contains(member))
            {
                return true;
            }
        }

        return false;
    }
}
