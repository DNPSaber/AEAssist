namespace AEAssist4.Mechanics;

/// <summary>持久地面毒池（VoidzoneComponent）组件（零堆分配，同时追踪实时 EventObj/BattleNpc 与落点技能）。</summary>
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
        float dangerWeight = 1.5f,
        ushort despawnEventState = 0x0004)
        : base(module)
    {
        _inner = new Voidzone(module, radiusYalms, entityDataId, dropActionId, dropDurationSec, dangerWeight, despawnEventState);
    }

    /// <summary>当前活跃毒池数。</summary>
    public int ZoneCount => _inner.ZoneCount;

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec) => _inner.OnActorCreated(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec) => _inner.OnActorEState(in actor, state, nowSec);
    /// <inheritdoc />
    public override void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) => _inner.OnActorEventStateChanged(in actor, oldState, newState, nowSec);
    /// <inheritdoc />
    public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnEventCast(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
