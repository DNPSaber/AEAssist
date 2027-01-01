using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>Copies actor and mechanic facts without retaining borrowed combat frames.</summary>
internal sealed class RadarGuideBuilder
{
    // The host uses the same fallback lifetime when no break event is available.
    private const long TetherLifetimeMs = 6000;
    private readonly Link[] _links = new Link[RadarRenderSnapshot.MaxTethers];
    private int _count;
    private uint _territory;
    private ulong _player;
    private ulong _session;
    private long _lastTimeMs;

    private readonly record struct Link(ulong Source, ulong Target, uint Id, long StartMs);

    internal void Clear() => _count = 0;

    internal void Populate(in CombatFrame frame, EncounterMechanicSink sink, RadarRenderSnapshot snapshot,
        in PartyRosterSnapshot roster = default)
    {
        CopyActors(in frame, snapshot, in roster);
        CopyStack(sink, snapshot);
        CopyTethers(in frame, snapshot);
    }

    private static void CopyActors(in CombatFrame frame, RadarRenderSnapshot snapshot, in PartyRosterSnapshot roster)
    {
        var player = frame.Player;
        var count = 0;
        snapshot.Entities[count++] = new RadarEntityItem(
            snapshot.SelfPosition, player.FacingRadians ?? float.NaN, 0.5f, false, true, true);
        foreach (ref readonly var member in frame.Party.Span)
        {
            if (count == RadarRenderSnapshot.MaxEntities)
                break;
            if (member.ObjectId == 0 || member.ObjectId == player.ObjectId
                || member.IsDead == true
                || !TryFindPosition(in frame, member.ObjectId, member.PositionYalms, out var point))
                continue;
            snapshot.Entities[count++] = new RadarEntityItem(
                point, member.FacingRadians ?? float.NaN, member.HitboxRadiusYalms ?? 0.5f, false, false, true)
            {
                PartyPosition = roster.TryGetPosition(member.ObjectId, out var resolved) ? resolved : member.ResolvedPartyPosition,
                Role = PartyPositionResolver.InferRole(member.JobId, member.Role)
            };
        }

        // Keep bosses visible even when many adds appear first in the entity table.
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (count == RadarRenderSnapshot.MaxEntities)
                break;
            if (entity.ObjectId == player.ObjectId || entity.IsBoss != true
                || entity.IsDead == true || entity.IsTargetable != true
                || entity.Category != CombatEntityCategory.Hostile || !TryXZ(entity.PositionYalms, out var point))
                continue;
            snapshot.Entities[count++] = new RadarEntityItem(
                point, entity.FacingRadians ?? float.NaN, entity.HitboxRadiusYalms ?? 1f, true, false, false)
            {
                IsOmnidirectional = entity.IsOmnidirectional == true
            };
        }

        snapshot.EntityCount = count;
    }

    private static void CopyStack(EncounterMechanicSink sink, RadarRenderSnapshot snapshot)
    {
        snapshot.StackPoint = null;
        snapshot.StackRadius = 0f;
        if (!sink.HasGoal || sink.GoalDeadlineSec <= snapshot.NowSec
            || sink.LastGoalHintKind is not (GoalHintKind.StackOnAlly or GoalHintKind.LineStack))
            return;

        var goal = sink.Goal;
        Span<Vector2> point = stackalloc Vector2[1];
        if (goal.EmitGoalCandidates(snapshot.SelfPosition, point) == 0 || !IsFinite(point[0]))
            return;
        snapshot.StackPoint = point[0];
        // A corridor has no circular soak area. Only mark its nearest centerline point.
        if (goal.Kind == GoalKind.SoakDisk && float.IsFinite(goal.MaxRangeYalms))
            snapshot.StackRadius = goal.MaxRangeYalms;
    }

    private void CopyTethers(in CombatFrame frame, RadarRenderSnapshot snapshot)
    {
        var now = frame.Header.SampledAtMs;
        if (_territory != frame.Header.TerritoryId || _session != frame.Header.RuntimeSessionId
            || _player != frame.Player.ObjectId || _lastTimeMs > now
            || frame.Events.Loss.Kind != EventLossKind.Complete)
            Clear();
        _territory = frame.Header.TerritoryId;
        _session = frame.Header.RuntimeSessionId;
        _player = frame.Player.ObjectId;
        _lastTimeMs = now;

        for (var i = _count - 1; i >= 0; i--)
            if (now - _links[i].StartMs >= TetherLifetimeMs)
                _links[i] = _links[--_count];

        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind is not (CombatEventKind.Tether or CombatEventKind.TetherBroken) || ev.ActorObjectId == 0)
                continue;
            var target = ev.TargetObjectId.GetValueOrDefault();
            if (ev.Kind == CombatEventKind.Tether && (target == 0 || target == ev.ActorObjectId))
                continue;

            for (var i = _count - 1; i >= 0; i--)
            {
                var link = _links[i];
                if (ev.ActionId != 0 && link.Id != ev.ActionId)
                    continue;
                var remove = ev.Kind == CombatEventKind.Tether
                    ? link.Source == ev.ActorObjectId
                    : (link.Source == ev.ActorObjectId && (target == 0 || target == link.Target))
                      || (link.Target == ev.ActorObjectId && (target == 0 || target == link.Source));
                if (remove)
                    _links[i] = _links[--_count];
            }
            var observed = ev.ObservedAtMs > 0 ? Math.Min(now, ev.ObservedAtMs) : now;
            if (ev.Kind == CombatEventKind.Tether && now - observed < TetherLifetimeMs && _count < _links.Length)
                _links[_count++] = new Link(ev.ActorObjectId, target, ev.ActionId, observed);
        }

        var count = 0;
        for (var i = 0; i < _count; i++)
        {
            var link = _links[i];
            if (TryFindPosition(in frame, link.Source, null, out var source)
                && TryFindPosition(in frame, link.Target, null, out var target))
                snapshot.Tethers[count++] = new RadarTether(source, target);
        }
        snapshot.TetherCount = count;
    }

    private static bool TryFindPosition(in CombatFrame frame, ulong id, Vector3? position, out Vector2 point)
    {
        if (TryXZ(position, out point))
            return true;
        if (id == frame.Player.ObjectId)
            return TryXZ(frame.Player.PositionYalms, out point);
        foreach (ref readonly var member in frame.Party.Span)
            if (member.ObjectId == id && TryXZ(member.PositionYalms, out point))
                return true;
        return FrameQuery.TryFindEntity(in frame, id, out var entity) && TryXZ(entity.PositionYalms, out point);
    }

    private static bool TryXZ(Vector3? position, out Vector2 point)
    {
        var value = position.GetValueOrDefault();
        point = new Vector2(value.X, value.Z);
        return position.HasValue && IsFinite(point);
    }

    private static bool IsFinite(Vector2 point) => float.IsFinite(point.X) && float.IsFinite(point.Y);
}
