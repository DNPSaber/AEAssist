using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>持久地面毒池/火圈（Voidzone）组件（支持真实 (0, 0) 坐标、可配置消失状态与稳定实体 ID）。</summary>
public sealed class Voidzone : EncounterComponent
{
    /// <summary>最大追踪地面危险区数量。</summary>
    public const int MaxZones = 32;

    private struct ZoneEntry
    {
        public ulong EntityId;
        public uint HazardId;
        public Vector2 OriginXZ;
        public float StartSec;
        public float EndSec;
    }

    private readonly ZoneEntry[] _zones = new ZoneEntry[MaxZones];
    private uint _nextDropSeq = 1u;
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
    public override void Reset() { Array.Clear(_zones, 0, _count); _count = 0; _nextDropSeq = 1u; }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId != 0u && actor.DataId == EntityDataId)
            UpsertEntityZone(actor.EntityId, actor.PosXZ, nowSec, nowSec + 3600f);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (EntityDataId != 0u && actor.DataId == EntityDataId)
            RemoveByEntity(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        if (EntityDataId == 0u || actor.DataId != EntityDataId) return;
        if (DespawnEventState != 0 && state == DespawnEventState) RemoveByEntity(actor.EntityId);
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
        for (var i = _count - 1; i >= 0; i--)
        {
            if (world.NowSec >= _zones[i].EndSec)
                RemoveAt(i);
            else if (_zones[i].EntityId != 0UL && world.TryFindActor(_zones[i].EntityId, out var actor))
                _zones[i].OriginXZ = actor.PosXZ;
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var z = ref _zones[i];
            sink.SubmitHazard(HazardSpec.Circle(z.OriginXZ, RadiusYalms, z.StartSec, z.EndSec,
                HazardCertainty.DeterministicStatic, z.EntityId, z.HazardId, DangerWeight));
        }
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
