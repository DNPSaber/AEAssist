using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>持久地面毒池/火圈（Voidzone）组件（支持真实 (0, 0) 坐标、移动胶囊投影、反转安全区与多 OID/多 ActionId）。</summary>
public sealed class Voidzone : EncounterComponent
{
    /// <summary>最大追踪地面危险区数量。</summary>
    public const int MaxZones = 32;

    private const ulong SentinelEventObjId = 0xE0000000UL;
    private const float SentinelMatchDistSq = 0.01f;
    private const float DefaultCastDurationSec = 4.0f;
    private const float CastSnapshotLeadSec = 0.35f;

    private struct ZoneEntry
    {
        public ulong EntityId;
        public uint DataId;
        public uint ActionId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
        public uint LastSeenGen;
        public bool IsSentinelEventObj;
    }

    private struct ActiveCastEntry
    {
        public ulong CasterId;
        public ulong TargetEntityId;
        public uint ActionId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public float StartSec;
        public float EndSec;
        public bool TrackTarget;
    }

    private readonly ZoneEntry[] _zones = new ZoneEntry[MaxZones];
    private readonly ActiveCastEntry[] _activeCasts = new ActiveCastEntry[MaxZones];
    private readonly uint[] _entityDataIds;
    private readonly uint[] _dropActionIds;
    private uint _nextDropSeq = 1u;
    private uint _sentinelGen;
    private int _count;
    private int _castCount;

    /// <summary>构造持久地面危险区组件。</summary>
    public Voidzone(
        EncounterModule module,
        float radiusYalms,
        uint entityDataId = 0u,
        uint dropActionId = 0u,
        float dropDurationSec = 30f,
        float dangerWeight = 5.0f,
        ushort despawnEventState = 0x0004,
        bool requireZeroRenderFlags = false,
        float moveHintLength = 0f,
        bool inverted = false,
        uint[]? entityDataIds = null,
        uint[]? dropActionIds = null)
        : base(module)
    {
        RadiusYalms = MathF.Max(0.1f, radiusYalms);
        EntityDataId = entityDataId;
        DropActionId = dropActionId;
        _entityDataIds = entityDataIds ?? [];
        _dropActionIds = dropActionIds ?? [];
        DropDurationSec = MathF.Max(0.5f, dropDurationSec);
        DangerWeight = dangerWeight > 0f ? dangerWeight : 5.0f;
        DespawnEventState = despawnEventState;
        RequireZeroRenderFlags = requireZeroRenderFlags;
        MoveHintLength = MathF.Max(0f, moveHintLength);
        Inverted = inverted;
    }

    /// <summary>毒池半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>追踪实体 DataId。</summary>
    public uint EntityDataId { get; }
    /// <summary>落下技能 ActionId。</summary>
    public uint DropActionId { get; }
    /// <summary>技能落下持续秒数。</summary>
    public float DropDurationSec { get; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; }
    /// <summary>实体消失判定的 EventState 状态字。</summary>
    public ushort DespawnEventState { get; }
    /// <summary>是否要求实体 RenderFlags == 0 才视为有效地面危险区。</summary>
    public bool RequireZeroRenderFlags { get; }
    /// <summary>移动毒池前瞻胶囊延伸长度（&gt; 0 时提交 Capsule 投影）。</summary>
    public float MoveHintLength { get; }
    /// <summary>是否为反转安全区模式（true = 圈内安全、圈外危险）。</summary>
    public bool Inverted { get; }
    /// <summary>当前活跃毒池数。</summary>
    public int ZoneCount => _count;
    /// <summary>当前正在读条中的落下预告数。</summary>
    public int ActiveCastCount => _castCount;

    private bool HasAnyEntityFilter => EntityDataId != 0u || _entityDataIds.Length > 0;

    private bool MatchesEntityDataId(uint dataId)
    {
        if (dataId == 0u)
            return false;
        if (EntityDataId != 0u && EntityDataId == dataId)
            return true;
        for (var i = 0; i < _entityDataIds.Length; i++)
        {
            if (_entityDataIds[i] == dataId)
                return true;
        }
        return false;
    }

    private bool MatchesDropActionId(uint actionId)
    {
        if (actionId == 0u)
            return false;
        if (DropActionId != 0u && DropActionId == actionId)
            return true;
        for (var i = 0; i < _dropActionIds.Length; i++)
        {
            if (_dropActionIds[i] == actionId)
                return true;
        }
        return false;
    }

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_zones, 0, _count);
        Array.Clear(_activeCasts, 0, _castCount);
        _count = 0;
        _castCount = 0;
        _nextDropSeq = 1u;
        _sentinelGen = 0u;
    }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (!MatchesEntityDataId(actor.DataId) || IsSentinelEntity(actor.EntityId)) return;
        if (IsActorDespawned(in actor, actor.EventState)) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        RemoveCastsByCaster(actor.EntityId);
        if (MatchesEntityDataId(actor.DataId) && !IsSentinelEntity(actor.EntityId))
            RemoveByEntity(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        RemoveCastsByCaster(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!MatchesDropActionId(cast.ActionId) || _castCount >= MaxZones)
            return;

        // 若同一模块已注册显式读条处理组件（如 SimpleAoeComponent），跳过重复发射预告，仅负责落地持久毒池。
        if (Module.HasSiblingCastHandlerForAction(cast.ActionId, this))
            return;

        Vector2 origin;
        var targetId = 0UL;
        var trackTarget = false;
        if (cast.HasLocation)
        {
            origin = cast.LocationXZ;
            if (IsOutOfArenaZeroLocation(origin))
                return;
        }
        else if (cast.TargetEntityId != 0UL && !IsSentinelEntity(cast.TargetEntityId))
        {
            if (cast.TargetEntityId == caster.EntityId)
            {
                origin = caster.PosXZ;
            }
            else
            {
                origin = caster.PosXZ;
                targetId = cast.TargetEntityId;
                trackTarget = true;
            }
        }
        else
        {
            // 无地面坐标且无明确目标实体的裸快照读条不臆造脚下幽灵圈（兼容已有 EventObj/ActionEffect 驱动单测）。
            return;
        }

        var castEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultCastDurationSec;
        var startAt = MathF.Max(nowSec, castEnd - CastSnapshotLeadSec);

        // 同一施法者重同步更新，避免重复建槽。
        for (var i = 0; i < _castCount; i++)
        {
            if (_activeCasts[i].CasterId == caster.EntityId && _activeCasts[i].ActionId == cast.ActionId)
            {
                _activeCasts[i].OriginXZ = origin;
                _activeCasts[i].TargetEntityId = targetId;
                _activeCasts[i].TrackTarget = trackTarget;
                _activeCasts[i].StartSec = startAt;
                _activeCasts[i].EndSec = castEnd;
                return;
            }
        }

        var hazardId = cast.ActionId ^ (_nextDropSeq++ * 2654435761u) ^ 0x5A17_9C31u;
        _activeCasts[_castCount++] = new ActiveCastEntry
        {
            CasterId = caster.EntityId,
            TargetEntityId = targetId,
            ActionId = cast.ActionId,
            HazardId = hazardId != 0u ? hazardId : 1u,
            OriginXZ = origin,
            StartSec = startAt,
            EndSec = castEnd,
            TrackTarget = trackTarget
        };
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (MatchesDropActionId(cast.ActionId))
            RemoveCastByCasterAndAction(caster.EntityId, cast.ActionId);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (MatchesDropActionId(cast.ActionId))
            RemoveCastByCasterAndAction(caster.EntityId, cast.ActionId);
    }

    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        if (!MatchesEntityDataId(actor.DataId) || IsSentinelEntity(actor.EntityId)) return;
        if (IsActorDespawned(in actor, state)) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
    {
        if (!MatchesEntityDataId(actor.DataId) || IsSentinelEntity(actor.EntityId)) return;
        if (IsActorDespawned(in actor, newState)) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
    {
        if (!RequireZeroRenderFlags || !MatchesEntityDataId(actor.DataId) || IsSentinelEntity(actor.EntityId))
            return;
        if (newFlags != 0u || (DespawnEventState != 0 && actor.EventState == DespawnEventState))
            RemoveByEntity(actor.EntityId);
        else
            UpsertEntityZone(actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (!MatchesDropActionId(cast.ActionId)) return;
        RemoveCastByCasterAndAction(caster.EntityId, cast.ActionId);
        if (_count >= MaxZones) return;
        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;

        // 防御非地面技能全零默认坐标污染：当 (0,0) 显著落于有界场地外（如 E1N (100,100) 场地上的 (0,0)）时拒绝生成幽灵毒池。
        if (cast.HasLocation && IsOutOfArenaZeroLocation(origin))
            return;

        // 同点去重：若该位置已存在实测实体毒池或同点投放毒池（<= 0.5y），仅刷新持续时间而非重复叠加。
        for (var i = 0; i < _count; i++)
        {
            if (Vector2.DistanceSquared(_zones[i].OriginXZ, origin) <= 0.25f)
            {
                if (_zones[i].EntityId == 0UL && !_zones[i].IsSentinelEventObj)
                    _zones[i].EndSec = MathF.Max(_zones[i].EndSec, nowSec + DropDurationSec);
                return;
            }
        }

        var stableId = cast.ActionId ^ (_nextDropSeq++ * 2654435761u);
        _zones[_count++] = new ZoneEntry
        {
            EntityId = 0UL,
            ActionId = cast.ActionId,
            HazardId = stableId,
            OriginXZ = origin,
            FacingRad = cast.RotationRad,
            StartSec = nowSec,
            EndSec = nowSec + DropDurationSec
        };
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var gen = 0u;
        if (HasAnyEntityFilter)
        {
            gen = ++_sentinelGen;
            if (gen == 0u)
            {
                for (var i = 0; i < _count; i++)
                    if (_zones[i].IsSentinelEventObj) _zones[i].LastSeenGen = 0u;
                gen = _sentinelGen = 1u;
            }

            var actors = world.Actors;
            for (var i = 0; i < actors.Length; i++)
            {
                ref readonly var actor = ref actors[i];
                if (!MatchesEntityDataId(actor.DataId) || !IsSentinelEntity(actor.EntityId))
                    continue;
                if (IsActorDespawned(in actor, actor.EventState))
                    continue;
                UpsertSentinelZone(actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad, world.NowSec, gen);
            }
        }

        for (var i = _castCount - 1; i >= 0; i--)
        {
            ref var c = ref _activeCasts[i];
            if (world.NowSec >= c.EndSec)
            {
                RemoveCastAt(i);
            }
            else if (c.TrackTarget && c.TargetEntityId != 0UL && world.TryFindActor(c.TargetEntityId, out var target))
            {
                c.OriginXZ = target.PosXZ;
            }
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            ref var z = ref _zones[i];
            if (world.NowSec >= z.EndSec || (HasAnyEntityFilter && z.IsSentinelEventObj && z.LastSeenGen != gen))
                RemoveAt(i);
            else if (!z.IsSentinelEventObj && z.EntityId != 0UL && world.TryFindActor(z.EntityId, out var actor))
            {
                if (RequireZeroRenderFlags && actor.RenderFlags != 0u)
                    RemoveAt(i);
                else
                {
                    z.OriginXZ = actor.PosXZ;
                    z.FacingRad = actor.FacingRad;
                }
            }
        }
    }

    private bool IsActorDespawned(in EncounterActor actor, ushort eventState) =>
        (DespawnEventState != 0 && eventState == DespawnEventState)
        || (RequireZeroRenderFlags && actor.RenderFlags != 0u);

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (DropActionId != 0u)
            sink.RegisterOwnedActionId(DropActionId);
        for (var i = 0; i < _dropActionIds.Length; i++)
        {
            if (_dropActionIds[i] != 0u)
                sink.RegisterOwnedActionId(_dropActionIds[i]);
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var blocksTransit = !Inverted;
        for (var i = 0; i < _count; i++)
        {
            ref readonly var z = ref _zones[i];
            var actionId = z.ActionId != 0u ? z.ActionId : DropActionId;
            HazardSpec spec;
            if (MoveHintLength > 0.05f)
            {
                var endPos = z.OriginXZ + (MechanicsMath.DirectionFromFacing(z.FacingRad) * MoveHintLength);
                spec = new HazardSpec
                {
                    Id = z.HazardId,
                    ActionId = actionId,
                    Shape = HazardShape.Capsule,
                    Certainty = HazardCertainty.DeterministicStatic,
                    OriginXZ = z.OriginXZ,
                    SecondaryXZ = endPos,
                    Param1 = RadiusYalms,
                    OwnerEntityId = z.EntityId,
                    TargetPartyMask = PartyBitMask.All8,
                    StartSec = z.StartSec,
                    EndSec = z.EndSec,
                    DangerWeight = DangerWeight,
                    IsInvertedSafeZone = Inverted,
                    BlocksKnockbackTransit = blocksTransit
                };
            }
            else
            {
                spec = HazardSpec.Circle(z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                    HazardCertainty.DeterministicStatic, z.EntityId, z.HazardId, DangerWeight, actionId: actionId) with
                {
                    IsInvertedSafeZone = Inverted,
                    BlocksKnockbackTransit = blocksTransit
                };
            }
            sink.SubmitHazard(in spec);
        }

        // 发射仍在读条中的落下预告（避免 DropActionId 归属抑制 AutoHazardSensor 后读条期全盲）。
        for (var i = 0; i < _castCount; i++)
        {
            ref readonly var c = ref _activeCasts[i];
            if (world.NowSec >= c.EndSec)
                continue;

            var origin = c.OriginXZ;
            var certainty = HazardCertainty.DeterministicStatic;
            var ownerId = c.CasterId;
            if (c.TrackTarget && c.TargetEntityId != 0UL)
            {
                if (world.TryFindActor(c.TargetEntityId, out var target))
                    origin = target.PosXZ;
                ownerId = c.TargetEntityId;
                certainty = c.TargetEntityId == world.Player.EntityId
                    ? HazardCertainty.SelfOwnedDynamic
                    : HazardCertainty.AllyOwnedDynamic;
            }

            if (HasLiveZoneNear(origin))
                continue;

            var castSpec = HazardSpec.Circle(
                origin,
                RadiusYalms,
                c.StartSec,
                c.EndSec,
                certainty,
                ownerId,
                c.HazardId,
                DangerWeight,
                actionId: c.ActionId);
            if (Inverted)
                castSpec = castSpec with { IsInvertedSafeZone = true };
            sink.SubmitHazard(in castSpec);
        }
    }

    private bool IsOutOfArenaZeroLocation(Vector2 origin)
    {
        if (origin != Vector2.Zero)
            return false;
        var arena = Module.CurrentBounds.ToArenaBounds();
        return !arena.IsUnbounded && arena.SignedDistanceInside(Vector2.Zero, applyPlayerInset: false) < -MathF.Max(RadiusYalms + 5f, 15f);
    }

    private bool HasLiveZoneNear(Vector2 posXZ)
    {
        for (var i = 0; i < _count; i++)
        {
            if (Vector2.DistanceSquared(_zones[i].OriginXZ, posXZ) <= 0.25f)
                return true;
        }
        return false;
    }

    private void RemoveCastsByCaster(ulong casterId)
    {
        if (casterId == 0UL)
            return;
        for (var i = _castCount - 1; i >= 0; i--)
        {
            if (_activeCasts[i].CasterId == casterId)
                RemoveCastAt(i);
        }
    }

    private void RemoveCastByCasterAndAction(ulong casterId, uint actionId)
    {
        for (var i = _castCount - 1; i >= 0; i--)
        {
            if (_activeCasts[i].CasterId == casterId && _activeCasts[i].ActionId == actionId)
                RemoveCastAt(i);
        }
    }

    private void RemoveCastAt(int index)
    {
        var remaining = _castCount - index - 1;
        if (remaining > 0) Array.Copy(_activeCasts, index + 1, _activeCasts, index, remaining);
        _activeCasts[--_castCount] = default;
    }

    private static bool IsSentinelEntity(ulong entityId) => entityId is 0UL or SentinelEventObjId;

    private static uint ComputeSentinelHazardId(uint dataId, Vector2 posXZ)
    {
        var qx = unchecked((uint)(int)MathF.Round(posXZ.X * 100f));
        var qz = unchecked((uint)(int)MathF.Round(posXZ.Y * 100f));
        var h = dataId ^ (qx * 2654435761u) ^ (qz * 2246822519u);
        return h != 0u ? h : 1u;
    }

    private void UpsertSentinelZone(ulong entityId, uint dataId, Vector2 posXZ, float facingRad, float nowSec, uint gen)
    {
        RemoveSupersededDropZonesNear(posXZ);
        for (var i = 0; i < _count; i++)
        {
            ref var z = ref _zones[i];
            if (!z.IsSentinelEventObj || z.LastSeenGen == gen)
                continue;
            if (Vector2.DistanceSquared(z.OriginXZ, posXZ) <= SentinelMatchDistSq)
            {
                z.OriginXZ = posXZ;
                z.FacingRad = facingRad;
                z.LastSeenGen = gen;
                return;
            }
        }
        if (_count >= MaxZones) return;
        var hazardId = ComputeSentinelHazardId(dataId, posXZ);
        for (var i = 0; i < _count; i++)
        {
            if (_zones[i].HazardId == hazardId)
            {
                hazardId = hazardId == uint.MaxValue ? 1u : hazardId + 1u;
                i = -1;
            }
        }
        _zones[_count++] = new ZoneEntry
        {
            EntityId = entityId,
            DataId = dataId,
            HazardId = hazardId,
            OriginXZ = posXZ,
            FacingRad = facingRad,
            StartSec = nowSec,
            EndSec = nowSec + 3600f,
            LastSeenGen = gen,
            IsSentinelEventObj = true
        };
    }

    private void UpsertEntityZone(ulong entityId, uint dataId, Vector2 posXZ, float facingRad, float startSec, float endSec)
    {
        RemoveSupersededDropZonesNear(posXZ);
        for (var i = 0; i < _count; i++)
        {
            if (_zones[i].EntityId == entityId)
            {
                _zones[i].OriginXZ = posXZ;
                _zones[i].FacingRad = facingRad;
                return;
            }
        }
        if (_count < MaxZones)
        {
            var stableId = dataId ^ unchecked((uint)entityId) ^ unchecked((uint)(entityId >> 32));
            _zones[_count++] = new ZoneEntry
            {
                EntityId = entityId,
                DataId = dataId,
                HazardId = stableId,
                OriginXZ = posXZ,
                FacingRad = facingRad,
                StartSec = startSec,
                EndSec = endSec
            };
        }
    }

    private void RemoveSupersededDropZonesNear(Vector2 entityPosXZ)
    {
        var matchRadius = MathF.Max(1.5f, RadiusYalms * 0.5f);
        var matchRadiusSq = matchRadius * matchRadius;
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_zones[i].EntityId == 0UL
                && !_zones[i].IsSentinelEventObj
                && Vector2.DistanceSquared(_zones[i].OriginXZ, entityPosXZ) <= matchRadiusSq)
            {
                RemoveAt(i);
            }
        }
    }

    private void RemoveByEntity(ulong entityId)
    {
        for (var i = _count - 1; i >= 0; i--)
            if (_zones[i].EntityId == entityId) RemoveAt(i);
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_zones, index + 1, _zones, index, remaining);
        _zones[--_count] = default;
    }
}
