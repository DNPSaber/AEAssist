using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>Safe ally and hitbox-adjusted endpoints for an ordinary party stack.</summary>
internal readonly record struct PartyStackLanding(
    ulong AllyId,
    Vector2 PredictedCenter,
    float Hitbox,
    Vector2 CurrentLanding,
    Vector2 PredictedLanding)
{
    internal const float ArrivalSec = 0.8f;

    internal static bool TrySelect(
        in CombatFrame frame,
        in WalkableDomain domain,
        in GoalSpec goal,
        bool goalIsMandatory,
        in HardConstraintBuffer constraints,
        EncounterMechanicSink? sink,
        AllyKinematicsTracker? tracker,
        ReadOnlySpan<HazardPrimitive> hazards,
        ReadOnlySpan<HazardPrimitive> raw,
        ReadOnlySpan<HazardPrimitive> future,
        Vector2 player,
        float maxRange,
        float nowSec,
        float untilSec,
        float margin,
        float cushion,
        out PartyStackLanding selected)
    {
        selected = default;
        var self = frame.Player.ObjectId;
        var arrival = nowSec + ArrivalSec;
        if (!goalIsMandatory || !goal.IsPartyStack || goal.Kind != GoalKind.SoakDisk
            || goal.TargetEntityId == 0 || goal.TargetEntityId == self
            || sink is not { Goal.IsPartyStack: true } || sink.Goal.TargetEntityId != goal.TargetEntityId
            || !float.IsFinite(goal.DeadlineSec) || goal.DeadlineSec <= arrival || sink.GoalDeadlineSec <= arrival
            || goal.HasIslandOrStateRequirement || constraints.HasIslandOrStateRequirement
            || sink.GoalIsKnockbackDependent || sink.ActiveBranchMask != 0 || !sink.SlotAssignments.IsEmpty
            || sink.SuppressActions || sink.ForbiddenDirectionsActive || sink.SuppressTargetFacingActions
            || self == 0 || frame.Player.IsDead == true || frame.Player.CurrentHp == 0
            || goal.IsSatisfiedAt(player, false) || sink.Goal.IsSatisfiedAt(player, false))
            return false;

        if (raw.IsEmpty)
            raw = hazards;
        if (sink.HasLocalSpreadMarker
            || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, self, player, nowSec, untilSec, margin))
            return false;

        var party = frame.Party.Span;
        var index = 0;
        while (index < party.Length && party[index].ObjectId != goal.TargetEntityId)
            index++;
        if (index == party.Length
            || !TryGetCenters(in party[index], tracker, out var carrier, out var projectedCarrier)
            || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, goal.TargetEntityId, carrier, nowSec, untilSec, margin))
            return false;

        var radiusSq = goal.MaxRangeYalms * goal.MaxRangeYalms;
        if (Vector2.DistanceSquared(player, carrier) <= radiusSq)
            return false;

        // Only use a substitute when the marked player is out of range.
        var direct = Vector2.DistanceSquared(player, carrier) <= maxRange * maxRange;
        var bestDistanceSq = float.PositiveInfinity;
        foreach (ref readonly var member in party)
        {
            if (member.ObjectId == 0 || member.ObjectId == self || direct != (member.ObjectId == goal.TargetEntityId))
                continue;
            var center = carrier;
            var predicted = projectedCarrier;
            if (!direct && (!TryGetCenters(in member, tracker, out center, out predicted)
                || Vector2.DistanceSquared(center, carrier) > radiusSq
                || Vector2.DistanceSquared(predicted, projectedCarrier) > radiusSq
                || WorldHintsAndEdgeLogSystem.HasEscapeMarker(sink, raw, member.ObjectId, center, nowSec, untilSec, margin)))
                continue;

            var hitbox = member.HitboxRadiusYalms ?? 0.5f;
            if (!float.IsFinite(hitbox) || hitbox < 0f
                || !WorldHintsAndEdgeLogSystem.TryGetSafeEscapeLanding(in domain, hazards, raw, future, player, center,
                    hitbox, maxRange, nowSec, untilSec, margin, cushion, out var currentEnd, allowOccupiedStart: true))
                continue;
            var predictedEnd = currentEnd;
            if (predicted != center && !WorldHintsAndEdgeLogSystem.TryGetSafeEscapeLanding(in domain, hazards, raw, future,
                player, predicted, hitbox, maxRange, nowSec, untilSec, margin, cushion, out predictedEnd, allowOccupiedStart: true))
                continue;

            // Either snapshot can determine the actual destination. Both must stay inside the moving disk.
            var distanceSq = MathF.Max(FurthestDistanceSquared(currentEnd, carrier, projectedCarrier),
                FurthestDistanceSquared(predictedEnd, carrier, projectedCarrier));
            if (!(distanceSq <= radiusSq) || distanceSq >= bestDistanceSq
                || !WorldHintsAndEdgeLogSystem.AreMandatorySpatialConstraintsSatisfied(in goal, true, in constraints, currentEnd, arrival)
                || (currentEnd != predictedEnd
                    && !WorldHintsAndEdgeLogSystem.AreMandatorySpatialConstraintsSatisfied(in goal, true, in constraints, predictedEnd, arrival)))
                continue;

            selected = new(member.ObjectId, predicted, hitbox, currentEnd, predictedEnd);
            bestDistanceSq = distanceSq;
            if (direct)
                return true;
        }
        return selected.AllyId != 0;
    }

    private static float FurthestDistanceSquared(Vector2 end, Vector2 carrier, Vector2 projectedCarrier) =>
        MathF.Max(Vector2.DistanceSquared(end, carrier), Vector2.DistanceSquared(end, projectedCarrier));

    private static bool TryGetCenters(
        in PartyMemberSnapshot member, AllyKinematicsTracker? tracker, out Vector2 center, out Vector2 predicted)
    {
        center = predicted = default;
        if (member.IsDead == true || member.CurrentHp == 0 || member.IsTargetable == false
            || member.PositionYalms is not { } pos || !float.IsFinite(pos.X) || !float.IsFinite(pos.Z))
            return false;
        center = predicted = new(pos.X, pos.Z);
        if (tracker is not null && tracker.TryGetKinematics(member.ObjectId, out var motion))
        {
            if (motion.IsIncapacitated)
                return false;
            if (motion.HasValidVelocity)
                predicted += motion.Velocity * ArrivalSec;
        }
        return true;
    }
}
