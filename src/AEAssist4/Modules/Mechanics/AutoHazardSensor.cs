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
    private const float MaxAutoCircleRadiusYalms = 50f;
    private const float AutoDirectionalOrDonutMaxRangeYalms = 100f;
    private const float MaxAutoLineHalfWidthYalms = 15f;
    private const float DefaultDonutInnerRadiusYalms = 5.0f;
    private const float UnmarkedRaidwideMinRadiusYalms = 35f;
    private const float CastSettlementWindowSec = 0.35f;
    private const float DefaultConeHalfAngleRad = MathF.PI / 2f;
    private const float DefaultTriangleHalfAngleRad = MathF.PI / 4f;
    private const float DefaultHeadmarkerRadiusYalms = 5.0f;
    private const float DefaultHeadmarkerDurationSec = 5.0f;
    private const float UniversalStackCarrierDurationSec = 6.0f;
    private const float DefaultTetherHalfWidthYalms = 2.0f;
    private const float DefaultTetherDurationSec = 6.0f;
    private const float DefaultMapEffectRadiusYalms = 6.0f;
    private const float DefaultMapEffectDurationSec = 4.5f;
    private const int MaxTrackedEvents = 32;
    private const int MaxTrackedLiveCasts = 32;
    private const int MaxTrailingCasts = 32;
    private const int MaxTrackedStackCarriers = 8;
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

    private struct UniversalStackCarrier
    {
        public ulong TargetEntityId;
        public float ExpireAtSec;
    }

    private readonly IMemApiData _data;
    private readonly IMemApiCombatEventCapture? _eventCapture;
    private readonly CombatEvent[] _captureScratch = new CombatEvent[64];
    private readonly TrackedEventHazard[] _eventHazards = new TrackedEventHazard[MaxTrackedEvents];
    private readonly SourceSeqEntry[] _sourceSeqs = new SourceSeqEntry[MaxSourceTracks];
    private readonly LiveCastTrack[] _liveCasts = new LiveCastTrack[MaxTrackedLiveCasts];
    private readonly TrailingCastHazard[] _trailingCasts = new TrailingCastHazard[MaxTrailingCasts];
    private readonly UniversalStackCarrier[] _stackCarriers = new UniversalStackCarrier[MaxTrackedStackCarriers];
    private int _activeEventHazardCount;
    private int _liveCastCount;
    private int _trailingCastCount;
    private int _stackCarrierCount;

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
        Array.Clear(_stackCarriers);
        if (!preserveSequenceCursors)
            Array.Clear(_sourceSeqs);
        _activeEventHazardCount = 0;
        _liveCastCount = 0;
        _trailingCastCount = 0;
        _stackCarrierCount = 0;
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
        ReadOnlySpan<ulong> activeScriptHazardOwnerIds = default,
        ReadOnlySpan<ulong> activeTankBusterTargetIds = default)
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
        var allowGenericEventHazards = frame.Player.InCombat != false;
        if (!suppressAllGeneric)
        {
            IngestEvents(frame.Events.Events.Span, nowSec, playerId, party, engineOwnedActionIds, engineOwnedHeadmarkerIds, engineOwnedTetherIds, allowGenericEventHazards);
            if (_eventCapture is not null)
            {
                var peeked = _eventCapture.CopyPendingEvents(_captureScratch, out _);
                if (peeked > 0)
                    IngestEvents(_captureScratch.AsSpan(0, peeked), nowSec, playerId, party, engineOwnedActionIds, engineOwnedHeadmarkerIds, engineOwnedTetherIds, allowGenericEventHazards);
            }

            PruneExpiredEvents(nowSec, playerId, in playerSnapshot, entities, party);
        }
        else if (_activeEventHazardCount > 0 || _stackCarrierCount > 0)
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
        PromoteFinishedLiveCastsToTrailing(nowSec, entities, engineOwnedActionIds);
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
            if (activeStackGoalTargetId != 0UL || !activeScriptHazardOwnerIds.IsEmpty || !activeTankBusterTargetIds.IsEmpty)
                PruneScriptClaimedHeadmarkers(activeStackGoalTargetId, activeScriptHazardOwnerIds, activeTankBusterTargetIds);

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
        ReadOnlySpan<uint> engineOwnedTetherIds,
        bool allowGenericEventHazards)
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

            // 明确脱战时不从通用头标/连线/MapEffect 新建临时 AoE 禁区（序号游标与清除事件仍正常推进）。
            if (!allowGenericEventHazards)
                continue;

            if (ev.Kind == CombatEventKind.Headmarker)
            {
                if (ev.ActionId != 0u && IsKnownPartyStackHeadmarker(ev.ActionId))
                {
                    var stackTargetId = ev.TargetObjectId ?? ev.ActorObjectId;
                    if (stackTargetId != 0UL)
                        UpsertUniversalStackCarrier(stackTargetId, nowSec + UniversalStackCarrierDurationSec);
                    continue;
                }

                if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedHeadmarkerIds))
                    continue;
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
                    var sourceIsParty = IsPartyObject(ev.ActorObjectId, party);
                    var targetIsParty = IsPartyObject(targetId, party);
                    // 跳过 NPC-NPC 预告连线与小队成员间连线（如跳跃预告/配对/锁链），避免误生成穿场 4y 伤害墙。
                    if (sourceIsParty == targetIsParty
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

    private void PromoteFinishedLiveCastsToTrailing(float nowSec, ReadOnlySpan<EntitySnapshot> entities, ReadOnlySpan<uint> engineOwnedActionIds)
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
                || IsEngineOwnedActionId(finished.ActionId, engineOwnedActionIds)
                || IsEntityDead(finished.CasterId, entities))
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
    /// 62 = 经典四向分摊（com_share0c）、161 = 标准单段分摊、305 = 多段连击分摊（com_share4a1）、
    /// 318 = 7.x 陨石/六秒分摊（com_share3_6s0p）、527 = 7.x 直线分摊（share_laser）、719 = 7.x 多段直线分摊。
    /// </summary>
    private static bool IsKnownPartyStackHeadmarker(uint headmarkerId) =>
        headmarkerId is 62u or 161u or 305u or 318u or 527u or 719u;

    /// <summary>
    /// 识别 FFXIV 通用非规避型圆形 Omen（绝不可作为硬不可穿行圆发射以免在无界场地驱使玩家掉崖或拒踩塔）：
    /// 27 = 距离衰减/陨石落地预警、181 = 视线掩体/大范围衰减冲击、487 = 踩塔/陨石承伤圈。
    /// </summary>
    private static bool IsNonAvoidableCircleOmen(ushort omenId) =>
        omenId is 27 or 181 or 487;

    private void UpsertUniversalStackCarrier(ulong targetEntityId, float expireAtSec)
    {
        for (var i = 0; i < _stackCarrierCount; i++)
        {
            if (_stackCarriers[i].TargetEntityId == targetEntityId)
            {
                _stackCarriers[i].ExpireAtSec = MathF.Max(_stackCarriers[i].ExpireAtSec, expireAtSec);
                return;
            }
        }

        if (_stackCarrierCount < _stackCarriers.Length)
        {
            _stackCarriers[_stackCarrierCount++] = new UniversalStackCarrier
            {
                TargetEntityId = targetEntityId,
                ExpireAtSec = expireAtSec
            };
            return;
        }

        var oldestIdx = 0;
        for (var i = 1; i < _stackCarriers.Length; i++)
        {
            if (_stackCarriers[i].ExpireAtSec < _stackCarriers[oldestIdx].ExpireAtSec)
                oldestIdx = i;
        }
        _stackCarriers[oldestIdx] = new UniversalStackCarrier
        {
            TargetEntityId = targetEntityId,
            ExpireAtSec = expireAtSec
        };
    }

    private bool IsActiveUniversalStackCarrier(ulong targetEntityId, float nowSec)
    {
        if (targetEntityId == 0UL || _stackCarrierCount == 0)
            return false;
        for (var i = 0; i < _stackCarrierCount; i++)
        {
            if (_stackCarriers[i].TargetEntityId == targetEntityId && _stackCarriers[i].ExpireAtSec > nowSec)
                return true;
        }
        return false;
    }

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
    /// 移除目标实体已被当前帧脚本分摊目标、脚本危险归属或活跃 TankBuster 目标认领的通用头顶标点，
    /// 同时消除重复/冲突禁区并避免脚本读条结束后残留头标幽灵复活。
    /// </summary>
    private void PruneScriptClaimedHeadmarkers(
        ulong activeStackGoalTargetId,
        ReadOnlySpan<ulong> activeScriptHazardOwnerIds,
        ReadOnlySpan<ulong> activeTankBusterTargetIds)
    {
        var write = 0;
        for (var i = 0; i < _activeEventHazardCount; i++)
        {
            ref readonly var ev = ref _eventHazards[i];
            var claimed = ev.EventKind == CombatEventKind.Headmarker
                && ev.TargetEntityId != 0UL
                && ((activeStackGoalTargetId != 0UL && ev.TargetEntityId == activeStackGoalTargetId)
                    || IsOwnedEntityId(ev.TargetEntityId, activeScriptHazardOwnerIds)
                    || IsOwnedEntityId(ev.TargetEntityId, activeTankBusterTargetIds));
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

    private void RemoveTrackedTethers(ulong entityId, uint tetherId)
    {
        if (entityId == 0UL)
            return;

        var i = 0;
        while (i < _activeEventHazardCount)
        {
            ref readonly var h = ref _eventHazards[i];
            if (h.EventKind == CombatEventKind.Tether
                && (h.SourceEntityId == entityId || h.TargetEntityId == entityId)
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

    private void PruneExpiredEvents(
        float nowSec,
        ulong playerId,
        in PlayerSnapshot player,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        var i = 0;
        while (i < _activeEventHazardCount)
        {
            ref readonly var h = ref _eventHazards[i];
            var deadOwner = h.EventKind switch
            {
                CombatEventKind.Headmarker => IsEntityDead(h.TargetEntityId, playerId, in player, entities, party),
                CombatEventKind.Tether => IsEntityDead(h.SourceEntityId, playerId, in player, entities, party)
                    || IsEntityDead(h.TargetEntityId, playerId, in player, entities, party),
                _ => false
            };

            if (h.EndSec <= nowSec || deadOwner)
            {
                _activeEventHazardCount--;
                _eventHazards[i] = _eventHazards[_activeEventHazardCount];
                _eventHazards[_activeEventHazardCount] = default;
                continue;
            }

            i++;
        }

        var s = 0;
        while (s < _stackCarrierCount)
        {
            if (_stackCarriers[s].ExpireAtSec <= nowSec)
            {
                _stackCarrierCount--;
                _stackCarriers[s] = _stackCarriers[_stackCarrierCount];
                _stackCarriers[_stackCarrierCount] = default;
                continue;
            }

            s++;
        }
    }

    private static bool ShouldEmitAutoGeometry(in ActionGeometryInfo geom, bool isOnlineAoe)
    {
        if (geom.CastType is not (2 or 3 or 4 or 5 or 7 or 8 or 10 or 11 or 12 or 13 or 14))
            return false;

        // CastType 8（矩形至目标）在游戏 Action 表中 EffectRange 恒为 0，仅依赖 XAxisModifier 定义宽度。
        if (geom.CastType == 8)
            return (geom.XAxisModifier > 0 && geom.XAxisModifier * 0.5f <= MaxAutoLineHalfWidthYalms)
                || (geom.EffectRange > 0.5f && geom.EffectRange <= 44f);

        if (geom.EffectRange <= 0.5f)
            return false;

        if (geom.CastType is 2 or 5 or 7)
        {
            if (geom.EffectRange >= MaxAutoCircleRadiusYalms)
                return false;

            if (!isOnlineAoe && geom.CastType == 2 && IsNonAvoidableCircleOmen(geom.OmenId))
                return false;

            if (!isOnlineAoe
                && geom.CastType is 2 or 5
                && geom.OmenId == 0
                && !geom.HasOmenPath
                && !geom.TargetArea
                && geom.EffectRange >= UnmarkedRaidwideMinRadiusYalms)
            {
                return false;
            }
        }

        // 扇形/月环（CastType 3/10/13）在 7.x 副本中常见 60y~100y 射程（安全区在侧翼或内环），施加 100y 合理性上限。
        if (geom.CastType is 3 or 10 or 13 && geom.EffectRange > AutoDirectionalOrDonutMaxRangeYalms)
            return false;

        // 超长直线与十字能否侧移躲开取决于半宽，且须具备预警 Omen 或在线白名单依据。
        if (geom.CastType is 4 or 11 or 12 && geom.EffectRange > 44f)
        {
            return (geom.OmenId != 0 || geom.HasOmenPath || isOnlineAoe)
                && geom.XAxisModifier > 0
                && geom.XAxisModifier * 0.5f <= MaxAutoLineHalfWidthYalms;
        }

        return true;
    }

    private bool TryBuildGeometryHazard(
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
        var hasCasterPos = caster.PositionYalms is not null;
        var casterPosXZ = caster.PositionYalms is { } cp ? new Vector2(cp.X, cp.Z) : Vector2.Zero;
        var hitboxRadius = caster.HitboxRadiusYalms is { } hr && float.IsFinite(hr) && hr > 0f ? hr : 0f;

        var explicitCastTargetId = caster.CastTargetObjectId is { } ct && ct != 0UL ? ct : 0UL;
        var resolvedTargetId = explicitCastTargetId != 0UL
            ? explicitCastTargetId
            : (caster.CurrentTargetObjectId ?? 0UL);
        var hasCastLoc = caster.CastLocation is { } castLoc && (geom.TargetArea || castLoc.LengthSquared() > 1e-4f);
        var castLocXZ = hasCastLoc ? new Vector2(caster.CastLocation!.Value.X, caster.CastLocation.Value.Z) : Vector2.Zero;

        var startSec = nowSec + MathF.Max(0f, castRemainingSec - CastSettlementWindowSec);
        var endSec = nowSec + MathF.Max(0.15f, castRemainingSec);
        var id = ComputeStableId(0x4341_0000u, actionId, caster.ObjectId);
        var range = (float)geom.EffectRange;
        var halfWidth = MathF.Max(1.0f, geom.XAxisModifier * 0.5f);
        var facing = caster.CastRotation ?? caster.FacingRadians ?? 0f;

        // CastType 8：从施法者指向目标实体或落点的定向矩形（不加半圆帽、不误用 CastLocation 作起点）。
        if (geom.CastType == 8)
        {
            if (!hasCasterPos)
                return false;

            var chargeTargetId = explicitCastTargetId != 0UL && explicitCastTargetId != caster.ObjectId
                ? explicitCastTargetId
                : (resolvedTargetId != 0UL && resolvedTargetId != caster.ObjectId ? resolvedTargetId : 0UL);

            var chargeCertainty = chargeTargetId != 0UL && IsAllyTarget(chargeTargetId, playerId, entities, party)
                ? HazardCertainty.AllyOwnedDynamic
                : HazardCertainty.DeterministicStatic;
            var chargeOwnerId = chargeCertainty == HazardCertainty.AllyOwnedDynamic ? chargeTargetId : caster.ObjectId;

            Vector2 chargeEnd = default;
            var hasChargeEnd = false;
            if (chargeTargetId != 0UL
                && TryResolveEntityPos(chargeTargetId, playerId, entities, party, in player, out var resolvedEnd))
            {
                chargeEnd = resolvedEnd;
                hasChargeEnd = true;
            }
            else if (hasCastLoc)
            {
                chargeEnd = castLocXZ;
                hasChargeEnd = true;
            }

            if (hasChargeEnd)
            {
                var delta = chargeEnd - casterPosXZ;
                var dist = delta.Length();
                if (dist > 0.01f)
                {
                    hazard = HazardPrimitive.CreateRect(
                        casterPosXZ,
                        MathF.Atan2(delta.X, delta.Y),
                        dist,
                        halfWidth,
                        backLengthYalms: 0f,
                        startSec,
                        endSec,
                        chargeCertainty,
                        ownerEntityId: chargeOwnerId,
                        id: id);
                    return true;
                }
            }

            if (range > 0.5f)
            {
                hazard = HazardPrimitive.CreateRect(
                    casterPosXZ, facing, range, halfWidth, backLengthYalms: 0f,
                    startSec, endSec, chargeCertainty, ownerEntityId: chargeOwnerId, id: id);
                return true;
            }

            return false;
        }

        Vector2 origin;
        var certainty = HazardCertainty.DeterministicStatic;
        var ownerEntityId = caster.ObjectId;

        switch (geom.CastType)
        {
            case 2:
            {
                // 仅当 Range > 0 且非 TargetArea 时才是以非自身目标为圆心的圆形 AoE；Range == 0 是施法者自身中心 PBAoE。
                var isTargetCenteredCircle = !geom.TargetArea
                    && geom.Range > 0
                    && resolvedTargetId != 0UL
                    && resolvedTargetId != caster.ObjectId;

                if (geom.TargetArea)
                {
                    if (hasCastLoc)
                        origin = castLocXZ;
                    else if (hasCasterPos)
                        origin = casterPosXZ;
                    else
                        return false;
                }
                else if (isTargetCenteredCircle
                    && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var targetOrigin))
                {
                    if (playerId != 0UL && resolvedTargetId == playerId)
                        return false;

                    origin = targetOrigin;
                    if (IsAllyTarget(resolvedTargetId, playerId, entities, party))
                    {
                        // 若目标队友当前携带通用分摊头顶标点（如 62/161/305/318/527/719），绝不将其目标跟随圆误发射为避让禁区。
                        if (IsActiveUniversalStackCarrier(resolvedTargetId, nowSec))
                            return false;

                        certainty = HazardCertainty.AllyOwnedDynamic;
                        ownerEntityId = resolvedTargetId;
                    }
                }
                else if (hasCastLoc)
                {
                    origin = castLocXZ;
                }
                else if (hasCasterPos)
                {
                    origin = casterPosXZ;
                }
                else
                {
                    return false;
                }

                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 5:
            {
                if (geom.TargetArea && hasCastLoc)
                    origin = castLocXZ;
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else
                    return false;

                range += hitboxRadius;
                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 7:
            {
                if (hasCastLoc)
                    origin = castLocXZ;
                else if (resolvedTargetId != 0UL
                    && resolvedTargetId != caster.ObjectId
                    && TryResolveEntityPos(resolvedTargetId, playerId, entities, party, in player, out var targetOrigin))
                    origin = targetOrigin;
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else
                    return false;

                hazard = HazardPrimitive.CreateCircle(origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            default:
            {
                // CastType 3/4/10/11/12/13/14：非定点且明确瞄准非自身目标时以施法者为原点，避免 CastLocation 偏移。
                if (geom.TargetArea && hasCastLoc)
                    origin = castLocXZ;
                else if (explicitCastTargetId != 0UL && explicitCastTargetId != caster.ObjectId)
                {
                    if (hasCasterPos)
                        origin = casterPosXZ;
                    else if (hasCastLoc)
                        origin = castLocXZ;
                    else
                        return false;
                }
                else if (hasCastLoc)
                    origin = castLocXZ;
                else if (hasCasterPos)
                    origin = casterPosXZ;
                else
                    return false;

                // 若服务端未填 CastRotation 且有明确非自身目标，按施法者指向目标方向推导朝向。
                if (!caster.CastRotation.HasValue
                    && explicitCastTargetId != 0UL
                    && explicitCastTargetId != caster.ObjectId
                    && TryResolveEntityPos(explicitCastTargetId, playerId, entities, party, in player, out var aimTargetPos))
                {
                    var aimDelta = aimTargetPos - origin;
                    if (aimDelta.LengthSquared() > 1e-4f)
                        facing = MathF.Atan2(aimDelta.X, aimDelta.Y);
                }

                // 对齐 NyaDraw ProcessShapeSpecifics：CastType 3（扇形）与 4（前向矩形）叠加施法者碰撞体半径。
                if (geom.CastType is 3 or 4)
                    range += hitboxRadius;

                break;
            }
        }

        switch (geom.CastType)
        {
            case 3 or 13:
            {
                var halfAngle = geom.ConeHalfAngleRad > 0f ? geom.ConeHalfAngleRad : DefaultConeHalfAngleRad;
                if (geom.DonutInnerRatio is > 0f and < 1f)
                {
                    hazard = HazardPrimitive.CreateDonutSector(
                        origin, facing, range * geom.DonutInnerRatio, range, halfAngle,
                        startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else if (halfAngle >= MathF.PI - 1e-3f)
                {
                    hazard = HazardPrimitive.CreateCircle(
                        origin, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else
                {
                    hazard = HazardPrimitive.CreateCone(
                        origin, facing, range, halfAngle, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                return true;
            }
            case 10:
            {
                float innerRadius;
                if (geom.DonutInnerRatio is > 0f and < 1f)
                    innerRadius = range * geom.DonutInnerRatio;
                else if (geom.XAxisModifier > 0 && geom.XAxisModifier < range)
                    innerRadius = MathF.Min(range * 0.45f, geom.XAxisModifier);
                else
                    innerRadius = MathF.Min(range * 0.45f, DefaultDonutInnerRadiusYalms);

                if (geom.ConeHalfAngleRad is > 0f and < MathF.PI - 1e-3f)
                {
                    hazard = HazardPrimitive.CreateDonutSector(
                        origin, facing, innerRadius, range, geom.ConeHalfAngleRad,
                        startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                else
                {
                    hazard = HazardPrimitive.CreateDonut(
                        origin, innerRadius, range, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                }
                return true;
            }
            case 4 or 12:
            {
                var backLength = geom.IsBidirectionalRect ? range : 0f;
                hazard = HazardPrimitive.CreateRect(
                    origin, facing, range, halfWidth, backLength,
                    startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 11:
            {
                hazard = HazardPrimitive.CreateCross(
                    origin, facing, range, halfWidth, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            case 14:
            {
                var halfAngle = geom.ConeHalfAngleRad > 0f ? geom.ConeHalfAngleRad : DefaultTriangleHalfAngleRad;
                Span<Vector2> tri = stackalloc Vector2[3];
                tri[0] = origin;
                tri[1] = origin + (range * MechanicsMath.DirectionFromFacing(facing + halfAngle));
                tri[2] = origin + (range * MechanicsMath.DirectionFromFacing(facing - halfAngle));
                hazard = HazardPrimitive.CreatePolygon(
                    tri, startSec, endSec, certainty, ownerEntityId: ownerEntityId, id: id);
                return true;
            }
            default:
                return false;
        }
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
            if (IsEntityDead(ev.SourceEntityId, playerId, in player, entities, party)
                || IsEntityDead(ev.TargetEntityId, playerId, in player, entities, party))
            {
                return false;
            }
            if (!TryResolveEntityPos(ev.SourceEntityId, playerId, entities, party, in player, out var a)
                || !TryResolveEntityPos(ev.TargetEntityId, playerId, entities, party, in player, out var b))
            {
                return false;
            }

            var targetIsParty = IsPartyObject(ev.TargetEntityId, party);
            var sourceIsParty = IsPartyObject(ev.SourceEntityId, party);
            // 仅将敌对/机关与小队成员间的连线物化为避让胶囊；NPC-NPC 及小队成员间预告连线不构成物理 4y 伤害墙。
            if (sourceIsParty == targetIsParty)
                return false;
            var tetherOwner = targetIsParty ? ev.TargetEntityId : ev.SourceEntityId;
            hazard = HazardPrimitive.CreateCapsule(a, b, ev.RadiusOrHalfWidth, ev.StartSec, ev.EndSec, HazardCertainty.AllyOwnedDynamic, ownerEntityId: tetherOwner, id: ev.Id);
            return true;
        }

        // 自身头顶标点（如分散点名）随自身移动，不可当作阻挡自身的静态障碍；目标死亡则立即跳过。
        if (ev.EventKind == CombatEventKind.Headmarker
            && ((playerId != 0UL && ev.TargetEntityId == playerId)
                || IsEntityDead(ev.TargetEntityId, playerId, in player, entities, party)))
        {
            return false;
        }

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

    private static bool IsAllyTarget(
        ulong targetId,
        ulong playerId,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (targetId == 0UL || (playerId != 0UL && targetId == playerId))
            return false;
        if (IsPartyObject(targetId, party))
            return true;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId
                && (entity.Category == CombatEntityCategory.PartyMember
                    || entity.ObjectKind == EntityObjectKind.Player
                    || entity.IsPlayerCharacter == true))
            {
                return true;
            }
        }

        return false;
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

    private static bool IsEntityDead(ulong objectId, ReadOnlySpan<EntitySnapshot> entities)
    {
        if (objectId == 0UL)
            return false;

        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == objectId)
                return entities[i].IsDead == true;
        }

        return false;
    }

    private static bool IsEntityDead(
        ulong objectId,
        ulong playerId,
        in PlayerSnapshot player,
        ReadOnlySpan<EntitySnapshot> entities,
        ReadOnlySpan<PartyMemberSnapshot> party)
    {
        if (objectId == 0UL)
            return false;

        if (playerId != 0UL && objectId == playerId)
            return player.IsDead == true;

        for (var i = 0; i < entities.Length; i++)
        {
            if (entities[i].ObjectId == objectId)
                return entities[i].IsDead == true;
        }

        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return party[i].IsDead == true;
        }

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
