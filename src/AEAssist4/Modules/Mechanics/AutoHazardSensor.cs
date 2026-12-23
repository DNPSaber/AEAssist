using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Mechanics;

/// <summary>
/// Zero-allocation automatic hazard sensor converting hostile (and untargetable non-party BattleNpc) casts
/// and combat events into <see cref="HazardPrimitive"/> values.
/// <b>P0/P1 fixes</b>:
/// 1) Tracks deduplication cursors independently per <see cref="CombatEvent.SourceOrdinal"/> so
///    <see cref="CombatFrame.Events"/> and <see cref="IMemApiCombatEventCapture"/> never swallow each other;
/// 2) Accepts untargetable non-party BattleNpc casts;
/// 3) Suppresses generic Headmarker/Tether/MapEffect forbidden zones when a declarative duty engine or
///    custom script is active for the current duty.
/// </summary>
public sealed class AutoHazardSensor
{
    private const float AutoAoeMaxRadiusYalms = 44f;
    private const float CastSettlementWindowSec = 0.35f;
    private const float DefaultConeHalfAngleRad = MathF.PI / 4f;
    private const float DefaultHeadmarkerRadiusYalms = 5.0f;
    private const float DefaultHeadmarkerDurationSec = 5.0f;
    private const float DefaultTetherHalfWidthYalms = 2.0f;
    private const float DefaultTetherDurationSec = 6.0f;
    private const float DefaultMapEffectRadiusYalms = 6.0f;
    private const float DefaultMapEffectDurationSec = 4.5f;
    private const int MaxTrackedEvents = 32;
    private const int MaxSourceTracks = 8;

    private readonly IMemApiData _data;
    private readonly IMemApiCombatEventCapture? _eventCapture;
    private readonly CombatEvent[] _captureScratch = new CombatEvent[64];
    private readonly TrackedEventHazard[] _eventHazards = new TrackedEventHazard[MaxTrackedEvents];
    private readonly ulong[] _lastSeqBySource = new ulong[MaxSourceTracks];
    private int _activeEventHazardCount;

    /// <summary>Constructs the automatic hazard sensor.</summary>
    public AutoHazardSensor(IMemApiData data, IMemApiCombatEventCapture? eventCapture = null)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _eventCapture = eventCapture;
    }

    /// <summary>Current count of tracked transient event hazards.</summary>
    public int TrackedEventHazardCount => _activeEventHazardCount;

    /// <summary>Clears transient event hazards and per-source sequence cursors on zone change or wipe.</summary>
    public void ResetTransientEvents()
    {
        Array.Clear(_eventHazards);
        Array.Clear(_lastSeqBySource);
        _activeEventHazardCount = 0;
    }

    /// <summary>
    /// Collects active hazard primitives into <paramref name="destination"/>.
    /// When <paramref name="engineOwnedActionIds"/> is non-empty, suppression operates per-ID (only
    /// engine-owned casts/events are skipped so non-engine-owned generic hazards remain active).
    /// When <paramref name="suppressGenericEventHazards"/> is true and <paramref name="engineOwnedActionIds"/> is empty,
    /// all generic headmarker/tether/MapEffect forbidden zones are disabled (legacy behavior).
    /// </summary>
    public int SenseHazards(
        in CombatFrame frame,
        Span<HazardPrimitive> destination,
        float nowSec,
        bool suppressGenericEventHazards = false,
        IReadOnlySet<uint>? onlineAoeActions = null,
        ReadOnlySpan<uint> engineOwnedActionIds = default)
    {
        if (destination.IsEmpty)
            return 0;

        var suppressAllGeneric = suppressGenericEventHazards && engineOwnedActionIds.IsEmpty;
        if (!suppressAllGeneric)
        {
            IngestEvents(frame.Events.Events.Span, nowSec, engineOwnedActionIds);
            if (_eventCapture is not null)
            {
                var peeked = _eventCapture.CopyPendingEvents(_captureScratch, out _);
                if (peeked > 0)
                    IngestEvents(_captureScratch.AsSpan(0, peeked), nowSec, engineOwnedActionIds);
            }

            PruneExpiredEvents(nowSec);
        }
        else if (_activeEventHazardCount > 0)
        {
            ResetTransientEvents();
        }

        var written = 0;
        var playerId = frame.Player.ObjectId;
        var entities = frame.Entities.Span;
        var party = frame.Party.Span;

        // 1. Scan hostile entities AND untargetable non-party BattleNpc casters.
        for (var i = 0; i < entities.Length && written < destination.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (!IsHazardCasterCandidate(in entity, party)
                || entity.IsDead == true
                || entity.IsCasting != true
                || entity.CastActionId is not { } actionId
                || actionId == 0)
            {
                continue;
            }

            if (IsEngineOwnedActionId(actionId, engineOwnedActionIds))
                continue;

            if (!_data.TryGetActionGeometry(actionId, out var geom))
                continue;

            var isOnlineAoe = onlineAoeActions is not null && onlineAoeActions.Contains(actionId);
            if (!ShouldEmitAutoGeometry(in geom, isOnlineAoe))
                continue;

            var castRemainingSec = entity.CastRemainingMs is { } remMs && remMs > 0
                ? remMs / 1000f
                : 3.0f;

            if (TryBuildGeometryHazard(in entity, in geom, actionId, castRemainingSec, nowSec, playerId, entities, party, out var hazard))
                destination[written++] = hazard;
        }

        // 2. Append generic event hazards (skipping engine-owned IDs in per-ID mode).
        if (!suppressAllGeneric)
        {
            var playerSnapshot = frame.Player;
            for (var i = 0; i < _activeEventHazardCount && written < destination.Length; i++)
            {
                ref readonly var ev = ref _eventHazards[i];
                if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedActionIds))
                    continue;

                if (TryMaterializeEventHazard(in ev, playerId, entities, party, in playerSnapshot, out var evHazard))
                    destination[written++] = evHazard;
            }
        }

        return written;
    }

    private static bool IsHazardCasterCandidate(in EntitySnapshot entity, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (entity.Category == CombatEntityCategory.Hostile)
            return true;

        // Untargetable non-party BattleNpc casters (invisible mechanic helpers).
        if (entity.Category == CombatEntityCategory.Friendly
            && entity.ObjectKind == EntityObjectKind.BattleNpc
            && entity.IsTargetable == false
            && !IsPartyObject(entity.ObjectId, party))
        {
            return true;
        }

        return false;
    }

    private static bool IsPartyObject(ulong objectId, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (objectId == 0)
            return false;

        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }

        return false;
    }

    private void IngestEvents(ReadOnlySpan<CombatEvent> events, float nowSec, ReadOnlySpan<uint> engineOwnedActionIds)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            var track = (int)(ev.SourceOrdinal % MaxSourceTracks);
            if (ev.SourceSequence != 0 && ev.SourceSequence <= _lastSeqBySource[track])
                continue;
            if (ev.SourceSequence > _lastSeqBySource[track])
                _lastSeqBySource[track] = ev.SourceSequence;

            if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedActionIds))
                continue;

            switch (ev.Kind)
            {
                case CombatEventKind.Headmarker:
                {
                    var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
                    if (targetId == 0)
                        break;

                    UpsertEventHazard(new TrackedEventHazard(
                        CombatEventKind.Headmarker,
                        ComputeStableId(0x484D_0000u, ev.ActionId, targetId),
                        ev.ActionId,
                        ev.ActorObjectId,
                        targetId,
                        ev.EffectPositionYalms is { } pos ? new Vector2(pos.X, pos.Z) : Vector2.Zero,
                        ev.EffectPositionYalms.HasValue,
                        DefaultHeadmarkerRadiusYalms,
                        nowSec,
                        nowSec + DefaultHeadmarkerDurationSec));
                    break;
                }
                case CombatEventKind.Tether:
                {
                    var targetId = ev.TargetObjectId ?? 0UL;
                    if (ev.ActorObjectId == 0 || targetId == 0)
                        break;

                    UpsertEventHazard(new TrackedEventHazard(
                        CombatEventKind.Tether,
                        ComputeStableId(0x5445_0000u, ev.ActionId, ev.ActorObjectId ^ targetId),
                        ev.ActionId,
                        ev.ActorObjectId,
                        targetId,
                        Vector2.Zero,
                        false,
                        DefaultTetherHalfWidthYalms,
                        nowSec,
                        nowSec + DefaultTetherDurationSec));
                    break;
                }
                case CombatEventKind.MapEffect:
                {
                    if (ev.EffectPositionYalms is not { } mapPos)
                        break;

                    UpsertEventHazard(new TrackedEventHazard(
                        CombatEventKind.MapEffect,
                        ComputeStableId(0x4D45_0000u, ev.ActionId, (ulong)ev.AuxiliaryValue),
                        ev.ActionId,
                        ev.ActorObjectId,
                        0UL,
                        new Vector2(mapPos.X, mapPos.Z),
                        true,
                        DefaultMapEffectRadiusYalms,
                        nowSec,
                        nowSec + DefaultMapEffectDurationSec));
                    break;
                }
            }
        }
    }

    private static bool IsEngineOwnedActionId(uint actionId, ReadOnlySpan<uint> engineOwnedActionIds)
    {
        if (actionId == 0u || engineOwnedActionIds.IsEmpty)
            return false;
        for (var i = 0; i < engineOwnedActionIds.Length; i++)
        {
            if (engineOwnedActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    private void UpsertEventHazard(in TrackedEventHazard hazard)
    {
        for (var i = 0; i < _activeEventHazardCount; i++)
        {
            if (_eventHazards[i].Id == hazard.Id)
            {
                _eventHazards[i] = hazard;
                return;
            }
        }

        if (_activeEventHazardCount < _eventHazards.Length)
        {
            _eventHazards[_activeEventHazardCount++] = hazard;
            return;
        }

        var oldestIndex = 0;
        for (var i = 1; i < _eventHazards.Length; i++)
        {
            if (_eventHazards[i].EndSec < _eventHazards[oldestIndex].EndSec)
                oldestIndex = i;
        }

        _eventHazards[oldestIndex] = hazard;
    }

    private void PruneExpiredEvents(float nowSec)
    {
        var i = 0;
        while (i < _activeEventHazardCount)
        {
            if (_eventHazards[i].EndSec <= nowSec)
            {
                _activeEventHazardCount--;
                _eventHazards[i] = _eventHazards[_activeEventHazardCount];
                _eventHazards[_activeEventHazardCount] = default;
                continue;
            }

            i++;
        }
    }

    private static bool ShouldEmitAutoGeometry(in ActionGeometryInfo geom, bool isOnlineAoe)
    {
        if (geom.EffectRange <= 0.5f || geom.EffectRange > AutoAoeMaxRadiusYalms)
            return false;

        if (isOnlineAoe)
            return true;

        return geom.CastType is 2 or 3 or 4 or 5 or 8 or 10 or 11 or 12 or 13;
    }

    private static bool TryBuildGeometryHazard(
        in EntitySnapshot caster,
        in ActionGeometryInfo geom,
        uint actionId,
        float castRemainingSec,
        float nowSec,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        out HazardPrimitive hazard)
    {
        hazard = default;
        Vector2 origin;
        if (caster.CastLocation is { } castLoc)
            origin = new Vector2(castLoc.X, castLoc.Z);
        else if (caster.PositionYalms is { } pos)
            origin = new Vector2(pos.X, pos.Z);
        else
            return false;

        var facing = caster.CastRotation ?? caster.FacingRadians ?? 0f;
        var certainty = DetermineCastCertainty(in caster, playerId, entities, party);
        var startSec = nowSec + MathF.Max(0f, castRemainingSec - CastSettlementWindowSec);
        var endSec = nowSec + MathF.Max(0.15f, castRemainingSec);
        var id = ComputeStableId(0x4341_0000u, actionId, caster.ObjectId);
        var range = (float)geom.EffectRange;
        var halfWidth = MathF.Max(1.0f, geom.XAxisModifier * 0.5f);

        hazard = geom.CastType switch
        {
            3 or 13 => HazardPrimitive.CreateCone(origin, facing, range, DefaultConeHalfAngleRad, startSec, endSec, certainty, id: id),
            4 or 8 => HazardPrimitive.CreateRect(origin, facing, range, halfWidth, 0f, startSec, endSec, certainty, id: id),
            10 => HazardPrimitive.CreateDonut(origin, MathF.Min(range * 0.45f, MathF.Max(2f, geom.XAxisModifier)), range, startSec, endSec, certainty, id: id),
            11 => HazardPrimitive.CreateCross(origin, facing, range, halfWidth, startSec, endSec, certainty, id: id),
            _ => HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, id: id)
        };
        return true;
    }

    private static bool TryMaterializeEventHazard(
        in TrackedEventHazard ev,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        in PlayerSnapshot player,
        out HazardPrimitive hazard)
    {
        hazard = default;
        if (ev.EventKind == CombatEventKind.Tether)
        {
            if (!TryResolveEntityPos(ev.SourceEntityId, playerId, entities, party, in player, out var a)
                || !TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out var b))
            {
                return false;
            }

            var certainty = ev.TargetEntityId == playerId || ev.SourceEntityId == playerId
                ? HazardCertainty.SelfOwnedDynamic
                : HazardCertainty.AllyOwnedDynamic;
            hazard = HazardPrimitive.CreateCapsule(a, b, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, certainty, id: ev.Id);
            return true;
        }

        Vector2 origin;
        if (ev.HasFixedOrigin)
            origin = ev.FixedOriginXZ;
        else if (!TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out origin))
            return false;

        var cert = ev.TargetEntityId == playerId
            ? HazardCertainty.SelfOwnedDynamic
            : ev.TargetEntityId != 0UL && IsPartyObject(ev.TargetEntityId, party)
                ? HazardCertainty.AllyOwnedDynamic
                : HazardCertainty.DeterministicStatic;
        hazard = HazardPrimitive.CreateCircle(origin, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, cert, id: ev.Id);
        return true;
    }

    private static HazardCertainty DetermineCastCertainty(
        in EntitySnapshot caster,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        var resolvedTargetId = caster.CastTargetObjectId ?? caster.CurrentTargetObjectId;
        if (resolvedTargetId is not { } targetId || targetId == 0)
            return HazardCertainty.DeterministicStatic;
        if (targetId == playerId)
            return HazardCertainty.SelfOwnedDynamic;
        if (IsPartyObject(targetId, party))
            return HazardCertainty.AllyOwnedDynamic;
        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == targetId && entities[i].Category == CombatEntityCategory.Friendly)
                return HazardCertainty.AllyOwnedDynamic;
        }

        return HazardCertainty.DeterministicStatic;
    }

    private static bool TryResolveEntityPos(
        ulong objectId,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        in PlayerSnapshot player,
        out Vector2 posXZ)
    {
        if (objectId == playerId && player.PositionYalms is { } pp)
        {
            posXZ = new Vector2(pp.X, pp.Z);
            return true;
        }

        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == objectId && entities[i].PositionYalms is { } ep)
            {
                posXZ = new Vector2(ep.X, ep.Z);
                return true;
            }
        }

        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId && party[i].PositionYalms is { } mp)
            {
                posXZ = new Vector2(mp.X, mp.Z);
                return true;
            }
        }

        posXZ = Vector2.Zero;
        return false;
    }

    private static uint ComputeStableId(uint tag, uint actionId, ulong entityId)
    {
        unchecked
        {
            var h = tag ^ (actionId * 16777619u);
            h ^= (uint)(entityId ^ (entityId >> 32)) * 2166136261u;
            return h == 0 ? tag : h;
        }
    }

    private readonly record struct TrackedEventHazard(
        CombatEventKind EventKind,
        uint Id,
        uint ActionId,
        ulong SourceEntityId,
        ulong TargetEntityId,
        Vector2 FixedOriginXZ,
        bool HasFixedOrigin,
        float RadiusOrHalfWidth,
        float StartSec,
        float EndSec);
}
