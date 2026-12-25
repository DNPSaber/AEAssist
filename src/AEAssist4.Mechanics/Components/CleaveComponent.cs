namespace AEAssist4.Mechanics;

/// <summary>实时追踪目标朝向的顺劈（CleaveComponent）组件（零堆分配）。</summary>
public sealed class CleaveComponent : EncounterComponent
{
    private readonly Cleave _inner;

    /// <summary>构造实时追踪目标朝向的顺劈组件。</summary>
    public CleaveComponent(
        EncounterModule module,
        uint actionId,
        HazardShape shape,
        float param1,
        float param2,
        bool activeOnlyDuringCast = true)
        : base(module)
    {
        _inner = new Cleave(module, actionId, shape, param1, param2, activeOnlyDuringCast);
    }

    /// <summary>关联动作 ID。</summary>
    public uint ActionId => _inner.ActionId;

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
