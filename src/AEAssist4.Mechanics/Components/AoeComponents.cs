using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>持久地面毒池/火圈（Voidzone）组件（支持真实 (0, 0) 坐标、可配置消失状态与稳定实体 ID）。</summary>
public sealed class Voidzone : EncounterComponent
{
    /// <summary>最大追踪地面危险区数量。</summary>
    public const int MaxZones = 32;

    private const ulong SentinelEventObjId = 0xE0000000UL;
    private const float SentinelMatchDistSq = 0.01f;

    private struct ZoneEntry
    {
        public ulong EntityId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public float StartSec;
        public float EndSec;
        public uint LastSeenGen;
        public bool IsSentinelEventObj;
    }

    private readonly ZoneEntry[] _zones = new ZoneEntry[MaxZones];
    private uint _nextDropSeq = 1u;
    private uint _sentinelGen;
    private int _count;

    /// <summary>构造持久地面危险区组件。</summary>
    public Voidzone(EncounterModule module, float radiusYalms, uint entityDataId = 0u,
        uint dropActionId = 0u, float dropDurationSec = 30f, float dangerWeight = 1.5f,
        ushort despawnEventState = 0x0004)
        : base(module)
    {
        RadiusYalms = MathF.Max(0.1f, radiusYalms);
        EntityDataId = entityDataId;
        DropActionId = dropActionId;
        DropDurationSec = MathF.Max(0.5f, dropDurationSec);
        DangerWeight = dangerWeight > 0f ? dangerWeight : 1.5f;
        DespawnEventState = despawnEventState;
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
    /// <summary>当前活跃毒池数。</summary>
    public int ZoneCount => _count;

    /// <inheritdoc />
    public override void Reset() { Array.Clear(_zones, 0, _count); _count = 0; _nextDropSeq = 1u; _sentinelGen = 0u; }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId == 0u || actor.DataId != EntityDataId || IsSentinelEntity(actor.EntityId)) return;
        if (DespawnEventState != 0 && actor.EventState == DespawnEventState) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId != 0u && actor.DataId == EntityDataId && !IsSentinelEntity(actor.EntityId))
            RemoveByEntity(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        if (EntityDataId == 0u || actor.DataId != EntityDataId || IsSentinelEntity(actor.EntityId)) return;
        if (DespawnEventState != 0 && state == DespawnEventState) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
    {
        if (EntityDataId == 0u || actor.DataId != EntityDataId || IsSentinelEntity(actor.EntityId)) return;
        if (DespawnEventState != 0 && newState == DespawnEventState) RemoveByEntity(actor.EntityId);
        else UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (DropActionId == 0u || cast.ActionId != DropActionId || _count >= MaxZones) return;
        // MECH-009：使用显式 HasLocation 标志，确保真实场地中心 (0, 0) 不被误回退至施法者坐标。
        var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
        var stableId = DropActionId ^ (_nextDropSeq++ * 2654435761u);
        _zones[_count++] = new ZoneEntry { EntityId = 0UL, HazardId = stableId, OriginXZ = origin, StartSec = nowSec, EndSec = nowSec + DropDurationSec };
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        var gen = 0u;
        if (EntityDataId != 0u)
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
                if (actor.DataId != EntityDataId || !IsSentinelEntity(actor.EntityId))
                    continue;
                if (DespawnEventState != 0 && actor.EventState == DespawnEventState)
                    continue;
                UpsertSentinelZone(actor.EntityId, actor.PosXZ, world.NowSec, gen);
            }
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            ref var z = ref _zones[i];
            if (world.NowSec >= z.EndSec || (EntityDataId != 0u && z.IsSentinelEventObj && z.LastSeenGen != gen))
                RemoveAt(i);
            else if (!z.IsSentinelEventObj && z.EntityId != 0UL && world.TryFindActor(z.EntityId, out var actor))
                z.OriginXZ = actor.PosXZ;
        }
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (DropActionId != 0u)
            sink.RegisterOwnedActionId(DropActionId);
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var z = ref _zones[i];
            sink.SubmitHazard(HazardSpec.Circle(z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                HazardCertainty.DeterministicStatic, z.EntityId, z.HazardId, DangerWeight, actionId: DropActionId));
        }
    }

    private static bool IsSentinelEntity(ulong entityId) => entityId is 0UL or SentinelEventObjId;

    private static uint ComputeSentinelHazardId(uint dataId, Vector2 posXZ)
    {
        var qx = unchecked((uint)(int)MathF.Round(posXZ.X * 100f));
        var qz = unchecked((uint)(int)MathF.Round(posXZ.Y * 100f));
        var h = dataId ^ (qx * 2654435761u) ^ (qz * 2246822519u);
        return h != 0u ? h : 1u;
    }

    private void UpsertSentinelZone(ulong entityId, Vector2 posXZ, float nowSec, uint gen)
    {
        for (var i = 0; i < _count; i++)
        {
            ref var z = ref _zones[i];
            if (!z.IsSentinelEventObj || z.LastSeenGen == gen)
                continue;
            if (Vector2.DistanceSquared(z.OriginXZ, posXZ) <= SentinelMatchDistSq)
            {
                z.OriginXZ = posXZ;
                z.LastSeenGen = gen;
                return;
            }
        }
        if (_count >= MaxZones) return;
        var hazardId = ComputeSentinelHazardId(EntityDataId, posXZ);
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
            HazardId = hazardId,
            OriginXZ = posXZ,
            StartSec = nowSec,
            EndSec = nowSec + 3600f,
            LastSeenGen = gen,
            IsSentinelEventObj = true
        };
    }

    private void UpsertEntityZone(ulong entityId, Vector2 posXZ, float startSec, float endSec)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_zones[i].EntityId == entityId)
            {
                _zones[i].OriginXZ = posXZ;
                return;
            }
        }
        if (_count < MaxZones)
        {
            var stableId = EntityDataId ^ unchecked((uint)entityId) ^ unchecked((uint)(entityId >> 32));
            _zones[_count++] = new ZoneEntry { EntityId = entityId, HazardId = stableId, OriginXZ = posXZ, StartSec = startSec, EndSec = endSec };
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
