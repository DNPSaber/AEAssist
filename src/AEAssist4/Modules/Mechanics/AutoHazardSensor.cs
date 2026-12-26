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
    private const float UnmarkedRaidwideMinRadiusYalms = 35f;
    private const float CastSettlementWindowSec = 0.35f;
    private const float DefaultConeHalfAngleRad = MathF.PI / 4f;
    private const float DefaultHeadmarkerRadiusYalms = 5.0f;
    private const float DefaultHeadmarkerDurationSec = 5.0f;
    private const float DefaultTetherHalfWidthYalms = 2.0f;
    private const float DefaultTetherDurationSec = 6.0f;
    private const float DefaultMapEffectRadiusYalms = 6.0f;
    private const float DefaultMapEffectDurationSec = 4.5f;
    private const int MaxTrackedEvents = 32;
    private const int MaxTrackedLiveCasts = 32;
    private const int MaxTrailingCasts = 32;
    private const float CastRemainingZeroFallbackSec = 0.25f;
    private const float TrailingArmMaxRemainingSec = 0.65f;
    private const int MaxSourceTracks = 8;

    private struct SourceSeqEntry
    {
        public ushort Ordinal;
        public ulong LastSeq;
        public bool Used;
    }

    private struct LiveCastTrack
    {
        public ulong CasterId;
        public uint ActionId;
        public HazardPrimitive Hazard;
        public float LastRemainingSec;
        public bool SeenThisFrame;
    }

    private struct TrailingCastHazard
    {
        public ulong CasterId;
        public uint ActionId;
        public HazardPrimitive Hazard;
        public float ExpireAtSec;
    }

    private readonly IMemApiData _data;
    private readonly IMemApiCombatEventCapture? _eventCapture;
    private readonly CombatEvent[] _captureScratch = new CombatEvent[64];
    private readonly TrackedEventHazard[] _eventHazards = new TrackedEventHazard[MaxTrackedEvents];
    private readonly SourceSeqEntry[] _sourceSeqs = new SourceSeqEntry[MaxSourceTracks];
    private readonly LiveCastTrack[] _liveCasts = new LiveCastTrack[MaxTrackedLiveCasts];
    private readonly TrailingCastHazard[] _trailingCasts = new TrailingCastHazard[MaxTrailingCasts];
    private int _activeEventHazardCount;
    private int _liveCastCount;
    private int _trailingCastCount;

    /// <summary>Constructs the automatic hazard sensor.</summary>
    public AutoHazardSensor(IMemApiData data, IMemApiCombatEventCapture? eventCapture = null)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _eventCapture = eventCapture;
    }

    /// <summary>Current count of tracked transient event hazards.</summary>
    public int TrackedEventHazardCount => _activeEventHazardCount;

    /// <summary>Clears transient event hazards and per-source sequence cursors on zone change or wipe.</summary>
    public void ResetTransientEvents() => ResetTransientEvents(preserveSequenceCursors: false);

    /// <summary>
    /// 清理瞬态事件危险；<paramref name="preserveSequenceCursors"/> 为 true 时保留各来源序号游标，
    /// 避免单帧跳过或同区恢复后重复摄入捕获环形缓冲里的旧事件并重置倒计时。
    /// </summary>
    public void ResetTransientEvents(bool preserveSequenceCursors)
    {
        Array.Clear(_eventHazards);
        Array.Clear(_liveCasts);
        Array.Clear(_trailingCasts);
        if (!preserveSequenceCursors)
            Array.Clear(_sourceSeqs);
        _activeEventHazardCount = 0;
        _liveCastCount = 0;
        _trailingCastCount = 0;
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
        ReadOnlySpan<uint> engineOwnedActionIds = default) =>
        SenseHazards(
            in frame,
            destination,
            Span<HazardMetadata>.Empty,
            nowSec,
            suppressGenericEventHazards,
            onlineAoeActions,
            engineOwnedActionIds,
            ReadOnlySpan<uint>.Empty);

    /// <summary>
    /// 采集当前活跃危险原语及其成对元数据（零堆分配），支持按技能 ID、头标 ID、连线 ID
    /// 以及脚本已认领分摊目标/危险归属实体进行精确去重抑制。
    /// </summary>
    public int SenseHazards(
        in CombatFrame frame,
        Span<HazardPrimitive> destination,
        Span<HazardMetadata> metadataDestination,
        float nowSec,
        bool suppressGenericEventHazards = false,
        IReadOnlySet<uint>? onlineAoeActions = null,
        ReadOnlySpan<uint> engineOwnedActionIds = default,
        ReadOnlySpan<uint> engineOwnedHeadmarkerIds = default,
        ReadOnlySpan<uint> engineOwnedTetherIds = default,
        ulong activeStackGoalTargetId = 0UL,
        ReadOnlySpan<ulong> activeScriptHazardOwnerIds = default)
    {
        if (destination.IsEmpty)
            return 0;

        var playerId = frame.Player.ObjectId;
        var playerSnapshot = frame.Player;
        var entities = frame.Entities.Span;
        var party = frame.Party.Span;

        var suppressAllGeneric = suppressGenericEventHazards
            && engineOwnedActionIds.IsEmpty
            && engineOwnedHeadmarkerIds.IsEmpty
            && engineOwnedTetherIds.IsEmpty;
        if (!suppressAllGeneric)
        {
            IngestEvents(frame.Events.Events.Span, nowSec, playerId, party, engineOwnedActionIds, engineOwnedHeadmarkerIds, engineOwnedTetherIds);
            if (_eventCapture is not null)
            {
                var peeked = _eventCapture.CopyPendingEvents(_captureScratch, out _);
                if (peeked > 0)
                    IngestEvents(_captureScratch.AsSpan(0, peeked), nowSec, playerId, party, engineOwnedActionIds, engineOwnedHeadmarkerIds, engineOwnedTetherIds);
            }

            PruneExpiredEvents(nowSec);
        }
        else if (_activeEventHazardCount > 0)
        {
            ResetTransientEvents();
        }

        for (var i = 0; i < _liveCastCount; i++)
            _liveCasts[i].SeenThisFrame = false;

        var written = 0;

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

            // CastRemainingMs == 0 表示读条已走到服务端延迟末帧，按 0.25s 临近结算保活而非跳回 3.0s 误判宽裕。
            var castRemainingSec = entity.CastRemainingMs is { } remMs
                ? (remMs > 0 ? remMs / 1000f : CastRemainingZeroFallbackSec)
                : 3.0f;

            if (TryBuildGeometryHazard(in entity, in geom, actionId, castRemainingSec, nowSec, playerId, in playerSnapshot, entities, party, out var hazard))
            {
                UpsertLiveCast(entity.ObjectId, actionId, in hazard, castRemainingSec);
                RemoveTrailingCast(entity.ObjectId, actionId);
                if (written < metadataDestination.Length)
                    metadataDestination[written] = new HazardMetadata(actionId, 0u, HazardSourceKind.AutoCast);
                destination[written++] = hazard;
            }
        }

        // 1b. 对刚结束咏唱且尚未被 ActionEffect 确认的自动读条施加穿尾延迟余量，防近战提前踩入服务端延迟快照。
        PromoteFinishedLiveCastsToTrailing(nowSec, engineOwnedActionIds);
        for (var i = _trailingCastCount - 1; i >= 0; i--)
        {
            if (nowSec >= _trailingCasts[i].ExpireAtSec || IsEngineOwnedActionId(_trailingCasts[i].ActionId, engineOwnedActionIds))
            {
                _trailingCastCount--;
                if (i < _trailingCastCount)
                    _trailingCasts[i] = _trailingCasts[_trailingCastCount];
                _trailingCasts[_trailingCastCount] = default;
            }
        }

        for (var i = 0; i < _trailingCastCount && written < destination.Length; i++)
        {
            ref readonly var tc = ref _trailingCasts[i];
            if (written < metadataDestination.Length)
                metadataDestination[written] = new HazardMetadata(tc.ActionId, 0u, HazardSourceKind.AutoCast);
            destination[written++] = tc.Hazard with { StartSec = nowSec, EndSec = tc.ExpireAtSec };
        }

        // 2. Append generic event hazards (skipping engine-owned IDs, universal stack markers,
        //    and headmarkers whose target entity is already owned by an active script goal/hazard).
        if (!suppressAllGeneric)
        {
            if (activeStackGoalTargetId != 0UL || !activeScriptHazardOwnerIds.IsEmpty)
                PruneScriptClaimedHeadmarkers(activeStackGoalTargetId, activeScriptHazardOwnerIds);

            for (var i = 0; i < _activeEventHazardCount && written < destination.Length; i++)
            {
                ref readonly var ev = ref _eventHazards[i];
                if (ev.EventKind == CombatEventKind.Headmarker)
                {
                    if (ev.ActionId != 0u
                        && (IsKnownPartyStackHeadmarker(ev.ActionId)
                            || IsEngineOwnedActionId(ev.ActionId, engineOwnedHeadmarkerIds)))
                    {
                        continue;
                    }
                }
                else if (ev.EventKind == CombatEventKind.Tether)
                {
                    if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedTetherIds))
                        continue;
                }
                else if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedActionIds))
                {
                    continue;
                }

                if (TryMaterializeEventHazard(in ev, playerId, entities, party, in playerSnapshot, out var evHazard))
                {
                    if (written < metadataDestination.Length)
                        metadataDestination[written] = new HazardMetadata(ev.ActionId, 0u, HazardSourceKind.AutoEvent);
                    destination[written++] = evHazard;
                }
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

    private void IngestEvents(
        ReadOnlySpan<CombatEvent> events,
        float nowSec,
        ulong playerId,
        ReadOnlySpan<PartyMemberSnapshot> party,
        ReadOnlySpan<uint> engineOwnedActionIds,
        ReadOnlySpan<uint> engineOwnedHeadmarkerIds,
        ReadOnlySpan<uint> engineOwnedTetherIds)
    {
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (!TryAdvanceSourceSeq(ev.SourceOrdinal, ev.SourceSequence))
                continue;

            if (ev.Kind == CombatEventKind.TetherBroken)
            {
                RemoveTrackedTethers(ev.ActorObjectId, ev.ActionId);
                continue;
            }

            if (ev.Kind is CombatEventKind.ActionEffect or CombatEventKind.CastCancelled && ev.ActionId != 0u)
            {
                RemoveLiveCast(ev.ActorObjectId, ev.ActionId);
                RemoveTrailingCast(ev.ActorObjectId, ev.ActionId);
                continue;
            }

            if (ev.Kind == CombatEventKind.Headmarker)
            {
                if (ev.ActionId != 0u
                    && (IsKnownPartyStackHeadmarker(ev.ActionId)
                        || IsEngineOwnedActionId(ev.ActionId, engineOwnedHeadmarkerIds)))
                {
                    continue;
                }
            }
            else if (ev.Kind == CombatEventKind.Tether)
            {
                if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedTetherIds))
                    continue;
            }
            else if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedActionIds))
            {
                continue;
            }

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
                        nowSec + MathF.Max(0f, DefaultHeadmarkerDurationSec - CastSettlementWindowSec),
                        nowSec + DefaultHeadmarkerDurationSec));
                    break;
                }
                case CombatEventKind.Tether:
                {
                    var targetId = ev.TargetObjectId ?? 0UL;
                    if (ev.ActorObjectId == 0 || targetId == 0)
                        break;
                    if ((!IsPartyObject(ev.ActorObjectId, party) && !IsPartyObject(targetId, party))
                        || (playerId != 0UL && (ev.ActorObjectId == playerId || targetId == playerId)))
                    {
                        break;
                    }

                    UpsertEventHazard(new TrackedEventHazard(
                        CombatEventKind.Tether,
                        ComputeStableId(0x5445_0000u, ev.ActionId, (ev.ActorObjectId * 1_000_003UL) ^ (targetId + 0x9E37_79B9_7F4A_7C15UL)),
                        ev.ActionId,
                        ev.ActorObjectId,
                        targetId,
                        Vector2.Zero,
                        false,
                        DefaultTetherHalfWidthYalms,
                        nowSec + MathF.Max(0f, DefaultTetherDurationSec - CastSettlementWindowSec),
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
                        nowSec + MathF.Max(0f, DefaultMapEffectDurationSec - CastSettlementWindowSec),
                        nowSec + DefaultMapEffectDurationSec));
                    break;
                }
            }
        }
    }

    private void UpsertLiveCast(ulong casterId, uint actionId, in HazardPrimitive hazard, float remainingSec)
    {
        for (var i = 0; i < _liveCastCount; i++)
        {
            if (_liveCasts[i].CasterId == casterId && _liveCasts[i].ActionId == actionId)
            {
                _liveCasts[i].Hazard = hazard;
                _liveCasts[i].LastRemainingSec = remainingSec;
                _liveCasts[i].SeenThisFrame = true;
                return;
            }
        }

        if (_liveCastCount < _liveCasts.Length)
        {
            _liveCasts[_liveCastCount++] = new LiveCastTrack
            {
                CasterId = casterId,
                ActionId = actionId,
                Hazard = hazard,
                LastRemainingSec = remainingSec,
                SeenThisFrame = true
            };
        }
    }

    private void RemoveLiveCast(ulong casterId, uint actionId)
    {
        for (var i = _liveCastCount - 1; i >= 0; i--)
        {
            if (_liveCasts[i].CasterId == casterId && _liveCasts[i].ActionId == actionId)
            {
                _liveCastCount--;
                if (i < _liveCastCount)
                    _liveCasts[i] = _liveCasts[_liveCastCount];
                _liveCasts[_liveCastCount] = default;
            }
        }
    }

    private void RemoveTrailingCast(ulong casterId, uint actionId)
    {
        for (var i = _trailingCastCount - 1; i >= 0; i--)
        {
            if (_trailingCasts[i].CasterId == casterId && _trailingCasts[i].ActionId == actionId)
            {
                _trailingCastCount--;
                if (i < _trailingCastCount)
                    _trailingCasts[i] = _trailingCasts[_trailingCastCount];
                _trailingCasts[_trailingCastCount] = default;
            }
        }
    }

    private void PromoteFinishedLiveCastsToTrailing(float nowSec, ReadOnlySpan<uint> engineOwnedActionIds)
    {
        var trailingMarginSec = LatencyBudgetModel.Default.ComputeTrailingReentryMarginSec(confirmedByActionEffect: false);
        for (var i = _liveCastCount - 1; i >= 0; i--)
        {
            if (_liveCasts[i].SeenThisFrame)
                continue;

            var finished = _liveCasts[i];
            _liveCastCount--;
            if (i < _liveCastCount)
                _liveCasts[i] = _liveCasts[_liveCastCount];
            _liveCasts[_liveCastCount] = default;

            if (trailingMarginSec <= 0f
                || finished.LastRemainingSec > TrailingArmMaxRemainingSec
                || IsEngineOwnedActionId(finished.ActionId, engineOwnedActionIds))
            {
                continue;
            }

            var expireAt = nowSec + trailingMarginSec;
            var updated = false;
            for (var j = 0; j < _trailingCastCount; j++)
            {
                if (_trailingCasts[j].CasterId == finished.CasterId && _trailingCasts[j].ActionId == finished.ActionId)
                {
                    _trailingCasts[j].Hazard = finished.Hazard;
                    _trailingCasts[j].ExpireAtSec = MathF.Max(_trailingCasts[j].ExpireAtSec, expireAt);
                    updated = true;
                    break;
                }
            }

            if (!updated && _trailingCastCount < _trailingCasts.Length)
            {
                _trailingCasts[_trailingCastCount++] = new TrailingCastHazard
                {
                    CasterId = finished.CasterId,
                    ActionId = finished.ActionId,
                    Hazard = finished.Hazard,
                    ExpireAtSec = expireAt
                };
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

    /// <summary>
    /// 识别 FFXIV 通用全员分摊头顶标点（绝不可被通用传感转换为避让禁区）：
    /// 62 = 经典四向分摊、161 = 标准单段分摊、305 = 多段连击分摊。
    /// </summary>
    private static bool IsKnownPartyStackHeadmarker(uint headmarkerId) =>
        headmarkerId is 62u or 161u or 305u;

    private static bool IsOwnedEntityId(ulong entityId, ReadOnlySpan<ulong> ownedIds)
    {
        if (entityId == 0UL || ownedIds.IsEmpty)
            return false;
        for (var i = 0; i < ownedIds.Length; i++)
        {
            if (ownedIds[i] == entityId)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 移除目标实体已被当前帧脚本分摊目标或脚本危险归属认领的通用头顶标点，
    /// 同时消除重复/冲突禁区并避免脚本读条结束后残留头标幽灵复活。
    /// </summary>
    private void PruneScriptClaimedHeadmarkers(ulong activeStackGoalTargetId, ReadOnlySpan<ulong> activeScriptHazardOwnerIds)
    {
        var write = 0;
        for (var i = 0; i < _activeEventHazardCount; i++)
        {
            ref readonly var ev = ref _eventHazards[i];
            var claimed = ev.EventKind == CombatEventKind.Headmarker
                && ev.TargetEntityId != 0UL
                && ((activeStackGoalTargetId != 0UL && ev.TargetEntityId == activeStackGoalTargetId)
                    || IsOwnedEntityId(ev.TargetEntityId, activeScriptHazardOwnerIds));
            if (claimed)
                continue;
            if (write != i)
                _eventHazards[write] = ev;
            write++;
        }
        if (write < _activeEventHazardCount)
            Array.Clear(_eventHazards, write, _activeEventHazardCount - write);
        _activeEventHazardCount = write;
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

    private void RemoveTrackedTethers(ulong sourceEntityId, uint tetherId)
    {
        if (sourceEntityId == 0UL)
            return;

        var i = 0;
        while (i < _activeEventHazardCount)
        {
            ref readonly var h = ref _eventHazards[i];
            if (h.EventKind == CombatEventKind.Tether
                && h.SourceEntityId == sourceEntityId
                && (tetherId == 0u || h.ActionId == tetherId))
            {
                _activeEventHazardCount--;
                _eventHazards[i] = _eventHazards[_activeEventHazardCount];
                _eventHazards[_activeEventHazardCount] = default;
                continue;
            }

            i++;
        }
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

        if (!isOnlineAoe
            && geom.CastType == 2
            && geom.OmenId == 0
            && !geom.TargetArea
            && geom.EffectRange >= UnmarkedRaidwideMinRadiusYalms)
        {
            return false;
        }

        if (isOnlineAoe)
            return true;

        return geom.CastType is 2 or 3 or 4 or 5 or 7 or 8 or 10 or 11 or 12 or 13;
    }

    private static bool TryBuildGeometryHazard(
        in EntitySnapshot caster,
        in ActionGeometryInfo geom,
        uint actionId,
        float castRemainingSec,
        float nowSec,
        ulong playerId,
        in PlayerSnapshot player,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party,
        out HazardPrimitive hazard)
    {
        hazard = default;
        var resolvedTargetId = caster.CastTargetObjectId ?? caster.CurrentTargetObjectId ?? 0UL;
        var hasCastLoc = caster.CastLocation is { } castLoc && (geom.TargetArea || castLoc.LengthSquared() > 1e-4f);
        var isTargetCenteredCircle = geom.CastType == 2 && geom.Range > 0 && !geom.TargetArea && !hasCastLoc;

        Vector2 origin;
        if (hasCastLoc)
        {
            origin = new Vector2(caster.CastLocation!.Value.X, caster.CastLocation.Value.Z);
        }
        else if (isTargetCenteredCircle && resolvedTargetId != 0UL
            && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var targetOrigin))
        {
            origin = targetOrigin;
        }
        else if (caster.PositionYalms is { } pos)
        {
            origin = new Vector2(pos.X, pos.Z);
        }
        else
        {
            return false;
        }

        var facing = caster.CastRotation ?? caster.FacingRadians ?? 0f;
        var certainty = DetermineCastCertainty(in caster, in geom, hasCastLoc, isTargetCenteredCircle, playerId, entities, party);
        // 自身携带的动态圆无法通过走离自身来躲避，不作为自身避险障碍输出。
        if (certainty == HazardCertainty.SelfOwnedDynamic)
            return false;

        var ownerEntityId = certainty == HazardCertainty.AllyOwnedDynamic && resolvedTargetId != 0UL
            ? resolvedTargetId
            : caster.ObjectId;
        var startSec = nowSec + MathF.Max(0f, castRemainingSec - CastSettlementWindowSec);
        var endSec = nowSec + MathF.Max(0.15f, castRemainingSec);
        var id = ComputeStableId(0x4341_0000u, actionId, caster.ObjectId);
        var range = (float)geom.EffectRange;
        var halfWidth = MathF.Max(1.0f, geom.XAxisModifier * 0.5f);

        if (geom.CastType == 8
            && resolvedTargetId != 0UL
            && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var chargeEnd)
            && Vector2.DistanceSquared(origin, chargeEnd) > 1e-4f)
        {
            hazard = HazardPrimitive.CreateCapsule(origin, chargeEnd, halfWidth, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
            return true;
        }

        hazard = geom.CastType switch
        {
            3 or 13 => HazardPrimitive.CreateCone(origin, facing, range, DefaultConeHalfAngleRad, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id),
            4 or 8 => HazardPrimitive.CreateRect(origin, facing, range, halfWidth, 0f, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id),
            12 => HazardPrimitive.CreateRect(origin, facing, range, halfWidth, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id),
            10 => HazardPrimitive.CreateDonut(origin, MathF.Min(range * 0.45f, MathF.Max(2f, geom.XAxisModifier)), range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id),
            11 => HazardPrimitive.CreateCross(origin, facing, range, halfWidth, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id),
            _ => HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id)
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
            if (playerId != 0UL && (ev.TargetEntityId == playerId || ev.SourceEntityId == playerId))
                return false;
            if (!TryResolveEntityPos(ev.SourceEntityId, playerId, entities, party, in player, out var a)
                || !TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out var b))
            {
                return false;
            }

            var targetIsParty = IsPartyObject(ev.TargetEntityId, party);
            var sourceIsParty = IsPartyObject(ev.SourceEntityId, party);
            // 敌对/机关非小队实体间的连线属于机制预告或连结标识，并非物理 4y 伤害墙，跳过以免生成穿场硬障。
            if (!targetIsParty && !sourceIsParty)
                return false;
            var tetherOwner = targetIsParty ? ev.TargetEntityId : ev.SourceEntityId;
            hazard = HazardPrimitive.CreateCapsule(a, b, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, HazardCertainty.AllyOwnedDynamic, ownerEntityId: tetherOwner, id: ev.Id);
            return true;
        }

        // 自身头顶标点（如分散点名）随自身移动，不可当作阻挡自身的静态障碍。
        if (ev.EventKind == CombatEventKind.Headmarker && playerId != 0UL && ev.TargetEntityId == playerId)
            return false;

        Vector2 origin;
        if (ev.HasFixedOrigin)
            origin = ev.FixedOriginXZ;
        else if (!TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out origin))
            return false;

        var cert = playerId != 0UL && ev.TargetEntityId == playerId
            ? HazardCertainty.SelfOwnedDynamic
            : ev.TargetEntityId != 0UL && IsPartyObject(ev.TargetEntityId, party)
                ? HazardCertainty.AllyOwnedDynamic
                : HazardCertainty.DeterministicStatic;
        if (cert == HazardCertainty.SelfOwnedDynamic)
            return false;

        var ownerId = ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId;
        hazard = HazardPrimitive.CreateCircle(origin, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, cert, ownerEntityId: ownerId, id: ev.Id);
        return true;
    }

    private static HazardCertainty DetermineCastCertainty(
        in EntitySnapshot caster,
        in ActionGeometryInfo geom,
        bool hasCastLoc,
        bool isTargetCenteredCircle,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        // 地面定点落点 AoE 在地面固定位置结算，不随目标移动。
        if (hasCastLoc || geom.TargetArea)
            return HazardCertainty.DeterministicStatic;

        var resolvedTargetId = caster.CastTargetObjectId ?? caster.CurrentTargetObjectId;
        if (resolvedTargetId is not { } targetId || targetId == 0)
            return HazardCertainty.DeterministicStatic;
        if (targetId == caster.ObjectId)
            return HazardCertainty.DeterministicStatic;
        if (playerId != 0UL && targetId == playerId)
        {
            // 仅以自身为圆心跟随移动的点名圆才是 SelfOwnedDynamic；首领原地朝向自身的扇形/直线属于可躲避的静态判定。
            return isTargetCenteredCircle ? HazardCertainty.SelfOwnedDynamic : HazardCertainty.DeterministicStatic;
        }
        // 首领瞄准队友释放的非跟随类技能（正面扇形、直线、PBAoE、月环、十字）属于固定几何危险，绝不可误判为队友动态归属。
        if (!isTargetCenteredCircle && geom.CastType != 8)
            return HazardCertainty.DeterministicStatic;
        if (IsPartyObject(targetId, party))
            return HazardCertainty.AllyOwnedDynamic;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId
                && (entity.Category == CombatEntityCategory.PartyMember
                    || entity.ObjectKind == EntityObjectKind.Player
                    || entity.IsPlayerCharacter == true))
            {
                return HazardCertainty.AllyOwnedDynamic;
            }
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

    private bool TryAdvanceSourceSeq(ushort ordinal, ulong sequence)
    {
        var freeIndex = -1;
        for (var i = 0; i < _sourceSeqs.Length; i++)
        {
            if (_sourceSeqs[i].Used)
            {
                if (_sourceSeqs[i].Ordinal == ordinal)
                {
                    if (sequence != 0 && sequence <= _sourceSeqs[i].LastSeq)
                        return false;
                    if (sequence > _sourceSeqs[i].LastSeq)
                        _sourceSeqs[i].LastSeq = sequence;
                    return true;
                }
            }
            else if (freeIndex < 0)
            {
                freeIndex = i;
            }
        }

        if (freeIndex >= 0)
        {
            _sourceSeqs[freeIndex] = new SourceSeqEntry
            {
                Ordinal = ordinal,
                LastSeq = sequence,
                Used = true
            };
        }

        return true;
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
