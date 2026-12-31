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
public sealed partial class AutoHazardSensor
{
    private const float MaxAutoCircleRadiusYalms = 50f;
    private const float AutoDirectionalOrDonutMaxRangeYalms = 100f;
    private const float MaxAutoLineHalfWidthYalms = 15f;
    private const float DefaultDonutInnerRadiusYalms = 5.0f;
    private const float UnmarkedRaidwideMinRadiusYalms = 30f;
    private const float UnboundedFarCasterCullMarginYalms = 40f;
    private const float DefaultAutoStackRadiusYalms = 5.0f;
    private const float CastSettlementWindowSec = 0.35f;
    private const float AutoGazeForbiddenHalfAngleRad = MathF.PI * 0.25f;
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
    private const int MaxAutoGazeHazards = 8;
    private const float CastRemainingZeroFallbackSec = 0.25f;
    private const float TrailingArmMaxRemainingSec = 0.65f;
    private const float TrailingMaxNpcFinishDelaySec = 0.35f;
    private const int MaxResolvedCastsPerFrame = 16;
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
        public bool HadPositiveRemainingMs;
        public bool SeenThisFrame;
    }

    private struct ResolvedCastKey
    {
        public ulong CasterId;
        public uint ActionId;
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
        public uint HeadmarkerId;
        public float StartSec;
        public float ExpireAtSec;
        public bool IsLineStack;
    }

    private readonly IMemApiData _data;
    private readonly IMemApiCombatEventCapture? _eventCapture;
    private readonly CombatEvent[] _captureScratch = new CombatEvent[64];
    private readonly TrackedEventHazard[] _eventHazards = new TrackedEventHazard[MaxTrackedEvents];
    private readonly SourceSeqEntry[] _sourceSeqs = new SourceSeqEntry[MaxSourceTracks];
    private readonly LiveCastTrack[] _liveCasts = new LiveCastTrack[MaxTrackedLiveCasts];
    private readonly TrailingCastHazard[] _trailingCasts = new TrailingCastHazard[MaxTrailingCasts];
    private readonly UniversalStackCarrier[] _stackCarriers = new UniversalStackCarrier[MaxTrackedStackCarriers];
    private readonly ForbiddenFacingArc[] _autoGazeArcs = new ForbiddenFacingArc[MaxAutoGazeHazards];
    private readonly KinematicsSpec[] _autoGazeSpecs = new KinematicsSpec[MaxAutoGazeHazards];
    private readonly ResolvedCastKey[] _resolvedCastsThisFrame = new ResolvedCastKey[MaxResolvedCastsPerFrame];
    private int _activeEventHazardCount;
    private int _liveCastCount;
    private int _trailingCastCount;
    private int _stackCarrierCount;
    private int _autoGazeCount;
    private int _resolvedCastCountThisFrame;

    /// <summary>Constructs the automatic hazard sensor.</summary>
    public AutoHazardSensor(IMemApiData data, IMemApiCombatEventCapture? eventCapture = null)
    {
        _data = data ?? throw new ArgumentNullException(nameof(data));
        _eventCapture = eventCapture;
    }

    /// <summary>Current count of tracked transient event hazards.</summary>
    public int TrackedEventHazardCount => _activeEventHazardCount;

    /// <summary>本帧由自动凝视读条检测生成的禁止朝向弧段切片（零堆分配）。</summary>
    public ReadOnlySpan<ForbiddenFacingArc> AutoGazeArcs => _autoGazeArcs.AsSpan(0, _autoGazeCount);

    /// <summary>本帧由自动凝视读条检测生成的运动学凝视规约切片（零堆分配）。</summary>
    public ReadOnlySpan<KinematicsSpec> AutoGazeSpecs => _autoGazeSpecs.AsSpan(0, _autoGazeCount);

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
        _autoGazeCount = 0;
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
        ReadOnlySpan<ulong> activeTankBusterTargetIds = default,
        bool cullFarCasters = false)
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
        _resolvedCastCountThisFrame = 0;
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

        _autoGazeCount = 0;
        var hasPlayerPos = playerSnapshot.PositionYalms.HasValue;
        var playerXZ = playerSnapshot.PositionYalms is { } playerPos3D
            ? new Vector2(playerPos3D.X, playerPos3D.Z)
            : Vector2.Zero;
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

            // CastRemainingMs == 0 表示读条已走到服务端延迟末帧，按 0.25s 临近结算保活而非跳回 3.0s 误判宽裕。
            var castRemainingSec = entity.CastRemainingMs is { } remMs
                ? (remMs > 0 ? remMs / 1000f : CastRemainingZeroFallbackSec)
                : 3.0f;

            // 无界野外/深宫场景裁掉远离玩家的超远施法者凝视，避免百米外 FATE 小怪污染本帧禁向弧。
            var isFarUnboundedGaze = cullFarCasters
                && hasPlayerPos
                && entity.PositionYalms is { } gazeCasterPos
                && IsDistanceBeyondCutoff(
                    new Vector2(gazeCasterPos.X, gazeCasterPos.Z),
                    playerXZ,
                    MathF.Max(50f, geom.EffectRange) + UnboundedFarCasterCullMarginYalms);

            // 未被脚本认领的自动凝视读条（如 Action.VFX == 25u）独立输出禁止朝向弧段与凝视规约，不依赖几何圆/扇过滤。
            if (geom.IsAutoGaze
                && !isFarUnboundedGaze
                && _autoGazeCount < _autoGazeArcs.Length
                && TryEmitAutoGazeHazard(in entity, actionId, geom.IsAutoGaze, castRemainingSec, nowSec, playerXZ, out var gazeArc, out var gazeSpec))
            {
                _autoGazeArcs[_autoGazeCount] = gazeArc;
                _autoGazeSpecs[_autoGazeCount] = gazeSpec;
                _autoGazeCount++;
            }

            var isOnlineAoe = onlineAoeActions is not null && onlineAoeActions.Contains(actionId);
            var hitboxRadius = entity.HitboxRadiusYalms is { } hr && float.IsFinite(hr) && hr > 0f ? hr : 0f;
            if (!ShouldEmitAutoGeometry(in geom, isOnlineAoe, hitboxRadius))
                continue;

            if (TryBuildGeometryHazard(in entity, in geom, actionId, castRemainingSec, nowSec, playerId, in playerSnapshot, entities, party, out var hazard))
            {
                if (cullFarCasters && hasPlayerPos && IsFarUnboundedHazard(in hazard, playerXZ))
                    continue;

                // 同帧已收到 ActionEffect/CastCancelled 时不再重新写入 _liveCasts，防止下帧误抬入穿尾缓冲。
                if (!WasCastResolvedThisFrame(entity.ObjectId, actionId))
                    UpsertLiveCast(entity.ObjectId, actionId, in hazard, castRemainingSec, hadPositiveRemainingMs: entity.CastRemainingMs is > 0L);
                RemoveTrailingCast(entity.ObjectId, actionId);
                if (written < metadataDestination.Length)
                    metadataDestination[written] = new HazardMetadata(actionId, hazard.Id, HazardSourceKind.AutoCast);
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
                metadataDestination[written] = new HazardMetadata(tc.ActionId, tc.Hazard.Id, HazardSourceKind.AutoCast);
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
                        && (IsKnownNonHazardHeadmarker(ev.ActionId)
                            || IsKnownPartyStackHeadmarker(ev.ActionId)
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
                        metadataDestination[written] = new HazardMetadata(ev.ActionId, evHazard.Id, HazardSourceKind.AutoEvent);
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
                RecordResolvedCastThisFrame(ev.ActorObjectId, ev.ActionId);
                RemoveLiveCast(ev.ActorObjectId, ev.ActionId);
                RemoveTrailingCast(ev.ActorObjectId, ev.ActionId);
                if (ev.Kind == CombatEventKind.ActionEffect
                    && ev.TargetObjectId is { } effectTargetId
                    && effectTargetId != 0UL
                    && ev.ActorObjectId != playerId
                    && !IsPartyObject(ev.ActorObjectId, party)
                    && ev.ActionId is not (7u or 8u or 870u or 871u or 872u or 873u)
                    && (!_data.TryGetActionGeometry(ev.ActionId, out var effectGeom) || effectGeom.CastType != 1))
                {
                    RemoveStackCarrier(effectTargetId);
                }
                continue;
            }

            // 明确脱战时不从通用头标/连线/MapEffect 新建临时 AoE 禁区（序号游标与清除事件仍正常推进）。
            if (!allowGenericEventHazards)
                continue;

            if (ev.Kind == CombatEventKind.Headmarker)
            {
                if (ev.ActionId != 0u && IsKnownNonHazardHeadmarker(ev.ActionId))
                    continue;

                if (ev.ActionId != 0u && IsEngineOwnedActionId(ev.ActionId, engineOwnedHeadmarkerIds))
                    continue;

                if (ev.ActionId != 0u && IsKnownPartyStackHeadmarker(ev.ActionId))
                {
                    var stackTargetId = ev.TargetObjectId ?? ev.ActorObjectId;
                    if (stackTargetId != 0UL)
                    {
                        UpsertUniversalStackCarrier(
                            stackTargetId,
                            ev.ActionId,
                            nowSec,
                            nowSec + UniversalStackCarrierDurationSec,
                            isLineStack: IsLinePartyStackHeadmarker(ev.ActionId));
                    }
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

    private void RecordResolvedCastThisFrame(ulong casterId, uint actionId)
    {
        if (casterId == 0UL || actionId == 0u)
            return;
        for (var i = 0; i < _resolvedCastCountThisFrame; i++)
        {
            if (_resolvedCastsThisFrame[i].CasterId == casterId && _resolvedCastsThisFrame[i].ActionId == actionId)
                return;
        }
        if (_resolvedCastCountThisFrame < _resolvedCastsThisFrame.Length)
            _resolvedCastsThisFrame[_resolvedCastCountThisFrame++] = new ResolvedCastKey { CasterId = casterId, ActionId = actionId };
    }

    private bool WasCastResolvedThisFrame(ulong casterId, uint actionId)
    {
        for (var i = 0; i < _resolvedCastCountThisFrame; i++)
        {
            if (_resolvedCastsThisFrame[i].CasterId == casterId && _resolvedCastsThisFrame[i].ActionId == actionId)
                return true;
        }
        return false;
    }

    private void UpsertLiveCast(ulong casterId, uint actionId, in HazardPrimitive hazard, float remainingSec, bool hadPositiveRemainingMs)
    {
        for (var i = 0; i < _liveCastCount; i++)
        {
            if (_liveCasts[i].CasterId == casterId && _liveCasts[i].ActionId == actionId)
            {
                _liveCasts[i].Hazard = hazard;
                _liveCasts[i].LastRemainingSec = remainingSec;
                _liveCasts[i].HadPositiveRemainingMs = hadPositiveRemainingMs;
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
                HadPositiveRemainingMs = hadPositiveRemainingMs,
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

            // 若读条结束前仍持有正向 CastRemainingMs（含服务端 ~0.30s 读条结算延迟），
            // 在未收到 ActionEffect/CastCancelled 前保留至原 EndSec（封顶 +0.35s），避免在服务端判定前提前撤圈。
            var expireAt = finished.HadPositiveRemainingMs && float.IsFinite(finished.Hazard.EndSec)
                ? MathF.Max(nowSec + trailingMarginSec, MathF.Min(finished.Hazard.EndSec, nowSec + TrailingMaxNpcFinishDelaySec))
                : nowSec + trailingMarginSec;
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
    /// 识别 FFXIV 通用非危险视觉反馈头顶标点（绝不可被通用传感转换为 5y 避让禁区）：
    /// 136 = 通用机制判定通过/解除特效头标（如运动检测通过、束缚解除）；
    /// 225 (0xE1) = Dawntrail 持续移动/防冻结提示头标（如艳翼蛇鸟 36177/36848 结冰尘）。
    /// </summary>
    private static bool IsKnownNonHazardHeadmarker(uint headmarkerId) =>
        headmarkerId is 136u or 225u;

    /// <summary>
    /// 识别 FFXIV 通用全员分摊头顶标点（绝不可被通用传感转换为避让禁区）：
    /// 圆形分摊：62 / 93 / 100 / 161 / 305 / 316 / 317 / 318 / 542 / 543 / 545 / 590 / 608 / 659；
    /// 直线分摊：525 / 527 / 568 / 719（均已对照官方副本脚本逐项核实无分散/死刑复用）。
    /// </summary>
    private static bool IsKnownPartyStackHeadmarker(uint headmarkerId) =>
        IsCirclePartyStackHeadmarker(headmarkerId) || IsLinePartyStackHeadmarker(headmarkerId);

    /// <summary>识别圆形分摊头顶标点（用于抑制同队友上的分摊读条圆并生成安全分摊目标）。</summary>
    private static bool IsCirclePartyStackHeadmarker(uint headmarkerId) =>
        headmarkerId is 62u or 93u or 100u or 161u or 305u or 316u or 317u or 318u
            or 542u or 543u or 545u or 590u or 608u or 659u;

    /// <summary>识别直线分摊头顶标点（用于抑制同队友上的 CastType 8 直线分摊读条，不误吞圆形分散）。</summary>
    private static bool IsLinePartyStackHeadmarker(uint headmarkerId) =>
        headmarkerId is 525u or 527u or 568u or 719u;

    /// <summary>
    /// 识别 FFXIV 通用非规避型圆形 Omen（绝不可作为硬不可穿行圆发射以免在无界场地驱使玩家掉崖或拒踩塔）：
    /// 27 = 距离衰减/陨石落地预警、487 = 踩塔/陨石承伤圈、558 = 多人分摊踩塔（<c>m0562_share_trap_o0g2</c>）、
    /// 638/639/640 = 1/2/3 人踩塔（<c>hori_*trap_o1v</c>）；
    /// 181 (<c>er_general_1f</c>) 为通用标准橙圈，同时被部分大范围视线掩体/衰减冲击（半径 ≥ 30y）复用，仅在超大半径时抑制。
    /// </summary>
    private static bool IsNonAvoidableCircleOmen(ushort omenId, float effectiveRadius) =>
        omenId is 27 or 487 or 558 or 638 or 639 or 640
        || (omenId == 181 && effectiveRadius >= UnmarkedRaidwideMinRadiusYalms);

    private void RemoveStackCarrier(ulong targetEntityId)
    {
        for (var i = _stackCarrierCount - 1; i >= 0; i--)
        {
            if (_stackCarriers[i].TargetEntityId == targetEntityId)
            {
                _stackCarrierCount--;
                if (i < _stackCarrierCount)
                    _stackCarriers[i] = _stackCarriers[_stackCarrierCount];
                _stackCarriers[_stackCarrierCount] = default;
            }
        }
    }

    private void UpsertUniversalStackCarrier(ulong targetEntityId, uint headmarkerId, float startSec, float expireAtSec, bool isLineStack)
    {
        for (var i = 0; i < _stackCarrierCount; i++)
        {
            if (_stackCarriers[i].TargetEntityId == targetEntityId && _stackCarriers[i].IsLineStack == isLineStack)
            {
                _stackCarriers[i].HeadmarkerId = headmarkerId;
                _stackCarriers[i].ExpireAtSec = MathF.Max(_stackCarriers[i].ExpireAtSec, expireAtSec);
                return;
            }
        }

        if (_stackCarrierCount < _stackCarriers.Length)
        {
            _stackCarriers[_stackCarrierCount++] = new UniversalStackCarrier
            {
                TargetEntityId = targetEntityId,
                HeadmarkerId = headmarkerId,
                StartSec = startSec,
                ExpireAtSec = expireAtSec,
                IsLineStack = isLineStack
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
            HeadmarkerId = headmarkerId,
            StartSec = startSec,
            ExpireAtSec = expireAtSec,
            IsLineStack = isLineStack
        };
    }

    private bool IsActiveCircleStackCarrier(ulong targetEntityId, float nowSec)
    {
        if (targetEntityId == 0UL || _stackCarrierCount == 0)
            return false;
        for (var i = 0; i < _stackCarrierCount; i++)
        {
            if (!_stackCarriers[i].IsLineStack
                && _stackCarriers[i].TargetEntityId == targetEntityId
                && _stackCarriers[i].ExpireAtSec > nowSec)
            {
                return true;
            }
        }
        return false;
    }

    private bool IsActiveLineStackCarrier(ulong targetEntityId, float nowSec)
    {
        if (targetEntityId == 0UL || _stackCarrierCount == 0)
            return false;
        for (var i = 0; i < _stackCarrierCount; i++)
        {
            if (_stackCarriers[i].IsLineStack
                && _stackCarriers[i].TargetEntityId == targetEntityId
                && _stackCarriers[i].ExpireAtSec > nowSec)
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 在无脚本目标接管时，为已观测到的通用分摊头标构造安全的 <see cref="GoalHintKind.StackOnAlly"/> 承伤目标（零堆分配）。
    /// </summary>
    public bool TryBuildAutoStackGoal(in CombatFrame frame, float nowSec, out GoalHintSpec goal)
        => TryBuildAutoStackGoal(in frame, nowSec, out goal, default, sink: null);

    /// <summary>
    /// 在无脚本目标接管时，结合小队职能站位快照为通用分摊头标构造分组安全的 <see cref="GoalHintKind.StackOnAlly"/> 目标（零堆分配）。
    /// </summary>
    public bool TryBuildAutoStackGoal(
        in CombatFrame frame,
        float nowSec,
        out GoalHintSpec goal,
        in PartyRosterSnapshot partyRoster,
        EncounterMechanicSink? sink = null)
    {
        goal = default;
        if (_stackCarrierCount == 0 || frame.Player.InCombat != true || frame.Player.IsDead == true)
            return false;

        var playerId = frame.Player.ObjectId;
        var entities = frame.Entities.Span;
        var party = frame.Party.Span;
        var player = frame.Player;
        var selfPartyPos = partyRoster.SelfPosition != PartyPosition.None
            ? partyRoster.SelfPosition
            : player.PartyPosition;

        var selfIdx = -1;
        var selfPos = default(Vector2);
        var bestAllyIdx = -1;
        var bestAllySameLp = false;
        var bestAllyExpire = float.PositiveInfinity;
        Vector2 bestAllyPos = default;

        Span<ulong> activeCarrierIds = stackalloc ulong[MaxTrackedStackCarriers];
        Span<Vector2> otherCarrierPositions = stackalloc Vector2[MaxTrackedStackCarriers];
        Span<int> otherCarrierIndices = stackalloc int[MaxTrackedStackCarriers];
        Span<PartyPosition> otherCarrierPartyPos = stackalloc PartyPosition[MaxTrackedStackCarriers];
        var activeCarrierCount = 0;
        var otherCarrierPosCount = 0;

        for (var i = 0; i < _stackCarrierCount; i++)
        {
            ref readonly var carrier = ref _stackCarriers[i];
            if (carrier.ExpireAtSec <= nowSec || carrier.TargetEntityId == 0UL)
                continue;
            if (IsEntityDead(carrier.TargetEntityId, playerId, in player, entities, party))
                continue;
            if (!TryResolveEntityPos(carrier.TargetEntityId, playerId, entities, party, in player, out var pos))
                continue;

            if (activeCarrierCount < activeCarrierIds.Length)
                activeCarrierIds[activeCarrierCount++] = carrier.TargetEntityId;

            if (carrier.TargetEntityId == playerId)
            {
                if (selfIdx < 0 || carrier.ExpireAtSec < _stackCarriers[selfIdx].ExpireAtSec)
                {
                    selfIdx = i;
                    selfPos = pos;
                }
                continue;
            }

            var carrierPartyPos = partyRoster.GetPosition(carrier.TargetEntityId);
            if (otherCarrierPosCount < otherCarrierPositions.Length)
            {
                otherCarrierPositions[otherCarrierPosCount] = pos;
                otherCarrierIndices[otherCarrierPosCount] = i;
                otherCarrierPartyPos[otherCarrierPosCount] = carrierPartyPos;
                otherCarrierPosCount++;
            }

            var sameLp = PartyGroupHelper.AreSameLightParty(selfPartyPos, carrierPartyPos);
            var better = bestAllyIdx < 0
                || (sameLp && !bestAllySameLp)
                || (sameLp == bestAllySameLp && carrier.ExpireAtSec < bestAllyExpire);
            if (better)
            {
                bestAllyIdx = i;
                bestAllySameLp = sameLp;
                bestAllyExpire = carrier.ExpireAtSec;
                bestAllyPos = pos;
            }
        }

        if (selfIdx >= 0)
        {
            if (sink is not null && otherCarrierPosCount > 0)
            {
                for (var k = 0; k < otherCarrierPosCount; k++)
                {
                    ref readonly var opp = ref _stackCarriers[otherCarrierIndices[k]];
                    var oppStart = MathF.Max(nowSec, opp.ExpireAtSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        otherCarrierPositions[k],
                        DefaultAutoStackRadiusYalms,
                        oppStart,
                        opp.ExpireAtSec,
                        HazardCertainty.DeterministicStatic,
                        opp.TargetEntityId,
                        0xA574_0000u ^ unchecked((uint)opp.TargetEntityId),
                        dangerWeight: 2f));
                }
            }

            ref readonly var selfCarrier = ref _stackCarriers[selfIdx];
            if (StackGatherHelper.TryResolveSelfGatherTarget(
                    playerId,
                    selfPos,
                    party,
                    DefaultAutoStackRadiusYalms,
                    activeCarrierIds[..activeCarrierCount],
                    otherCarrierPositions[..otherCarrierPosCount],
                    out var gatherCenter,
                    out var gatherRadius))
            {
                goal = new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = gatherCenter,
                    RadiusYalms = gatherRadius,
                    TargetEntityId = playerId,
                    Weight = 5f,
                    StartSec = selfCarrier.StartSec,
                    EndSec = selfCarrier.ExpireAtSec,
                    IsMandatory = false
                };
                return true;
            }

            // 若同时存在其他分摊携带者，切勿把自身引导去叠炸另一组分摊。
            if (otherCarrierPosCount > 0)
                return false;

            goal = new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = selfPos,
                RadiusYalms = DefaultAutoStackRadiusYalms,
                TargetEntityId = playerId,
                Weight = 5f,
                StartSec = selfCarrier.StartSec,
                EndSec = selfCarrier.ExpireAtSec,
                IsMandatory = false
            };
            return true;
        }

        if (bestAllyIdx < 0)
            return false;

        if (sink is not null && otherCarrierPosCount >= 2)
        {
            for (var k = 0; k < otherCarrierPosCount; k++)
            {
                var idx = otherCarrierIndices[k];
                if (idx == bestAllyIdx)
                    continue;
                if (bestAllySameLp && !PartyGroupHelper.AreOppositeLightParties(selfPartyPos, otherCarrierPartyPos[k]))
                    continue;
                ref readonly var opp = ref _stackCarriers[idx];
                var oppStart = MathF.Max(nowSec, opp.ExpireAtSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(
                    otherCarrierPositions[k],
                    DefaultAutoStackRadiusYalms,
                    oppStart,
                    opp.ExpireAtSec,
                    HazardCertainty.DeterministicStatic,
                    opp.TargetEntityId,
                    0xA574_0000u ^ unchecked((uint)opp.TargetEntityId),
                    dangerWeight: 2f));
            }
        }

        ref readonly var chosen = ref _stackCarriers[bestAllyIdx];
        goal = new GoalHintSpec
        {
            Kind = GoalHintKind.StackOnAlly,
            TargetXZ = bestAllyPos,
            RadiusYalms = DefaultAutoStackRadiusYalms,
            TargetEntityId = chosen.TargetEntityId,
            Weight = 5f,
            StartSec = chosen.StartSec,
            EndSec = chosen.ExpireAtSec,
            IsMandatory = false
        };
        return true;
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

    /// <summary>
    /// Emits a <see cref="ForbiddenFacingArc"/> (±45° toward the caster) and corresponding <see cref="KinematicsSpec"/>
    /// for an unscripted hostile auto-gaze cast (e.g. <c>Action.VFX == 25u</c>).
    /// Ready for 1-line hookup to <c>ActionGeometryInfo.IsAutoGaze</c> post-merge.
    /// </summary>
    public static bool TryEmitAutoGazeHazard(
        in EntitySnapshot caster,
        uint actionId,
        bool isAutoGaze,
        float castRemainingSec,
        float nowSec,
        Vector2 playerXZ,
        out ForbiddenFacingArc arc,
        out KinematicsSpec gazeSpec)
    {
        arc = default;
        gazeSpec = default;
        if (!isAutoGaze
            || actionId == 0u
            || caster.ObjectId == 0UL
            || caster.IsDead == true
            || caster.IsCasting != true
            || caster.PositionYalms is not { } casterPos3D)
        {
            return false;
        }

        var originXZ = new Vector2(casterPos3D.X, casterPos3D.Z);
        var toOrigin = originXZ - playerXZ;
        var angleToOrigin = toOrigin.LengthSquared() > 1e-6f
            ? MathF.Atan2(toOrigin.X, toOrigin.Y)
            : (caster.CastRotation ?? caster.FacingRadians ?? 0f);

        var clampedRemaining = float.IsFinite(castRemainingSec)
            ? MathF.Max(CastRemainingZeroFallbackSec, castRemainingSec)
            : 3.0f;
        var activateAtSec = nowSec + MathF.Max(0f, clampedRemaining - CastSettlementWindowSec);
        var endSec = nowSec + clampedRemaining;

        arc = new ForbiddenFacingArc
        {
            CenterAngleRad = MechanicsMath.WrapAngleRad(angleToOrigin),
            HalfAngleRad = AutoGazeForbiddenHalfAngleRad,
            ActivateAtSec = activateAtSec,
            ExpireAtSec = endSec + 0.25f,
            IsReturnStun = false
        };

        gazeSpec = new KinematicsSpec
        {
            Kind = KinematicsKind.Gaze,
            ActionId = actionId,
            SourceEntityId = caster.ObjectId,
            OriginXZ = originXZ,
            DirectionRad = arc.CenterAngleRad,
            StartSec = activateAtSec,
            EndSec = endSec,
            IsRadial = true,
            ImmuneCanNegate = false
        };
        return true;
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
}
