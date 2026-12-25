namespace AEAssist4.Mechanics;

/// <summary>安全朝向求解强制移动（ForcedMarchComponent）组件（零堆分配）。</summary>
public sealed class ForcedMarchComponent : EncounterComponent
{
    private readonly ForcedMarch _inner;

    /// <summary>构造安全朝向求解强制移动组件。</summary>
    public ForcedMarchComponent(
        EncounterModule module,
        uint forwardStatusId,
        uint backwardStatusId = 0u,
        uint leftStatusId = 0u,
        uint rightStatusId = 0u,
        float marchDistanceYalms = 12f)
        : base(module)
    {
        _inner = new ForcedMarch(module, forwardStatusId, backwardStatusId, leftStatusId, rightStatusId, marchDistanceYalms);
    }

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec) => _inner.OnStatusGain(in actor, in status, nowSec);
    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec) => _inner.OnStatusLose(in actor, in status, nowSec);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
