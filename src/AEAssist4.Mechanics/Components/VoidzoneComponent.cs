namespace AEAssist4.Mechanics;

/// <summary>持久地面毒池（VoidzoneComponent）组件（零堆分配，支持多 OID/多 ActionId、移动胶囊投影与反转安全区）。</summary>
public sealed class VoidzoneComponent : EncounterComponent
{
    private readonly Voidzone _inner;

    /// <summary>构造持久地面毒池组件。</summary>
    public VoidzoneComponent(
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
        _inner = new Voidzone(
            module,
            radiusYalms,
            entityDataId,
            dropActionId,
            dropDurationSec,
            dangerWeight,
            despawnEventState,
            requireZeroRenderFlags,
            moveHintLength,
            inverted,
            entityDataIds,
            dropActionIds);
    }

    /// <summary>当前活跃毒池数。</summary>
    public int ZoneCount => _inner.ZoneCount;
    /// <summary>当前正在读条中的落下预告数。</summary>
    public int ActiveCastCount => _inner.ActiveCastCount;
    /// <summary>是否要求实体 RenderFlags == 0 才视为有效地面危险区。</summary>
    public bool RequireZeroRenderFlags => _inner.RequireZeroRenderFlags;
    /// <summary>是否为反转安全区模式。</summary>
    public bool Inverted => _inner.Inverted;

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec) => _inner.OnActorCreated(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec) => _inner.OnActorEState(in actor, state, nowSec);
    /// <inheritdoc />
    public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) => _inner.OnActorEventStateChanged(in actor, oldState, newState, nowSec);
    /// <inheritdoc />
    public override void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec) => _inner.OnActorRenderFlagsChanged(in actor, oldFlags, newFlags, nowSec);
    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnEventCast(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
