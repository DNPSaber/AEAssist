using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>延时旋风/脚下快照圈（TwisterComponent）组件（零堆分配，支持持久旋风实体 OID 追踪、生成延迟与提前预警）。</summary>
public sealed class TwisterComponent : EncounterComponent
{
    /// <summary>最大追踪旋风快照数量。</summary>
    public const int MaxTwisters = 16;

    private const byte DespawnedEventState = 7;

    private struct TwisterEntry
    {
        public ulong ActorEntityId;
        public uint HazardId;
        public Vector2 PosXZ;
        public float StartSec;
        public float EndSec;
        public bool IsPersistentActor;
    }

    private readonly TwisterEntry[] _entries = new TwisterEntry[MaxTwisters];
    private int _count;
    private bool _pendingSnapshot;
    private float _pendingSnapshotAtSec;
    private uint _nextSeq = 1u;

    /// <summary>构造延时脚下快照圈组件。</summary>
    public TwisterComponent(
        EncounterModule module,
        uint castActionId,
        float radiusYalms = 2f,
        float durationSec = 4f,
        uint twisterActorDataId = 0u,
        float spawnDelaySec = 0f,
        bool predictBeforeSpawn = false)
        : base(module)
    {
        CastActionId = castActionId;
        RadiusYalms = MathF.Max(0.5f, radiusYalms);
        DurationSec = MathF.Max(0.5f, durationSec);
        TwisterActorDataId = twisterActorDataId;
        SpawnDelaySec = MathF.Max(0f, spawnDelaySec);
        PredictBeforeSpawn = predictBeforeSpawn;
    }

    /// <summary>触发快照的咏唱动作 ID。</summary>
    public uint CastActionId { get; }
    /// <summary>旋风半径。</summary>
    public float RadiusYalms { get; }
    /// <summary>旋风持续秒数。</summary>
    public float DurationSec { get; }
    /// <summary>持久旋风实体 DataId/OID（0 表示仅按咏唱快照）。</summary>
    public uint TwisterActorDataId { get; }
    /// <summary>咏唱结束后到旋风落地的延迟秒数。</summary>
    public float SpawnDelaySec { get; }
    /// <summary>是否在生成延迟前提前发射预测圈。</summary>
    public bool PredictBeforeSpawn { get; }
    /// <summary>当前追踪旋风数量。</summary>
    public int ActiveTwisterCount => _count;

    /// <inheritdoc />
    public override void Reset()
    {
        Array.Clear(_entries, 0, _count);
        _count = 0;
        _pendingSnapshot = false;
        _pendingSnapshotAtSec = 0f;
        _nextSeq = 1u;
    }

    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink)
    {
        if (CastActionId != 0u)
            sink.RegisterOwnedActionId(CastActionId);
    }

    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != CastActionId)
            return;
        _pendingSnapshot = true;
        _pendingSnapshotAtSec = nowSec + (PredictBeforeSpawn ? 0f : SpawnDelaySec);
    }

    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (TwisterActorDataId == 0u || actor.DataId != TwisterActorDataId)
            return;
        if (actor.EventState == DespawnedEventState)
        {
            RemoveByActor(actor.EntityId);
            return;
        }
        UpsertActorTwister(actor.EntityId, actor.PosXZ, nowSec);
    }

    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != CastActionId)
            return;
        _pendingSnapshot = false;
    }

    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec)
    {
        if (TwisterActorDataId != 0u && actor.DataId == TwisterActorDataId)
            RemoveByActor(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (TwisterActorDataId != 0u && actor.DataId == TwisterActorDataId)
            RemoveByActor(actor.EntityId);
    }

    /// <inheritdoc />
    public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
    {
        if (TwisterActorDataId == 0u || actor.DataId != TwisterActorDataId)
            return;
        if (newState == DespawnedEventState)
            RemoveByActor(actor.EntityId);
        else
            UpsertActorTwister(actor.EntityId, actor.PosXZ, nowSec);
    }

    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        if (_pendingSnapshot && world.NowSec >= _pendingSnapshotAtSec)
        {
            _pendingSnapshot = false;
            var startSec = world.NowSec + (PredictBeforeSpawn ? 0f : 0f);
            var endSec = world.NowSec + DurationSec + (PredictBeforeSpawn ? SpawnDelaySec : 0f);
            for (var i = 0; i < world.Party.Length && _count < MaxTwisters; i++)
            {
                ref readonly var member = ref world.Party[i];
                if (member.IsDead)
                    continue;
                _entries[_count++] = new TwisterEntry
                {
                    HazardId = CastActionId ^ (_nextSeq++ * 2654435761u),
                    PosXZ = member.PosXZ,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }
        }

        if (TwisterActorDataId != 0u)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId != TwisterActorDataId)
                    continue;
                if (actor.EventState == DespawnedEventState)
                    RemoveByActor(actor.EntityId);
                else
                    UpsertActorTwister(actor.EntityId, actor.PosXZ, world.NowSec);
            }
        }

        for (var i = _count - 1; i >= 0; i--)
        {
            if (!_entries[i].IsPersistentActor && world.NowSec > _entries[i].EndSec)
                RemoveAt(i);
            else if (_entries[i].IsPersistentActor && _entries[i].ActorEntityId != 0UL
                && world.TryFindActor(_entries[i].ActorEntityId, out var actor))
            {
                if (actor.EventState == DespawnedEventState)
                    RemoveAt(i);
                else
                    _entries[i].PosXZ = actor.PosXZ;
            }
        }
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < _count; i++)
        {
            ref readonly var e = ref _entries[i];
            sink.SubmitHazard(HazardSpec.Circle(e.PosXZ, RadiusYalms, e.StartSec, e.EndSec,
                ownerEntityId: e.ActorEntityId, id: e.HazardId, dangerWeight: 5f, actionId: CastActionId));
        }
    }

    private void UpsertActorTwister(ulong entityId, Vector2 posXZ, float nowSec)
    {
        for (var i = 0; i < _count; i++)
        {
            if (_entries[i].IsPersistentActor && _entries[i].ActorEntityId == entityId)
            {
                _entries[i].PosXZ = posXZ;
                return;
            }
        }
        if (_count >= MaxTwisters)
            return;
        _entries[_count++] = new TwisterEntry
        {
            ActorEntityId = entityId,
            HazardId = TwisterActorDataId ^ unchecked((uint)entityId) ^ unchecked((uint)(entityId >> 32)),
            PosXZ = posXZ,
            StartSec = nowSec,
            EndSec = nowSec + 3600f,
            IsPersistentActor = true
        };
    }

    private void RemoveByActor(ulong entityId)
    {
        for (var i = _count - 1; i >= 0; i--)
        {
            if (_entries[i].IsPersistentActor && _entries[i].ActorEntityId == entityId)
                RemoveAt(i);
        }
    }

    private void RemoveAt(int index)
    {
        var remaining = _count - index - 1;
        if (remaining > 0) Array.Copy(_entries, index + 1, _entries, index, remaining);
        _entries[--_count] = default;
    }
}
