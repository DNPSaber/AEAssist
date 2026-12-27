namespace AEAssist4.Mechanics;

/// <summary>安全朝向求解强制移动（ForcedMarchComponent）组件（零堆分配，支持最多 4 段连续 Debuff 与停墙）。</summary>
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
        float marchDistanceYalms = 12f,
        bool stopAtWall = false,
        bool stopAfterWall = false)
        : base(module)
    {
        _inner = new ForcedMarch(module, forwardStatusId, backwardStatusId, leftStatusId, rightStatusId, marchDistanceYalms, stopAtWall, stopAfterWall);
    }

    /// <summary>当前待执行强制移动段数。</summary>
    public int PendingCount => _inner.PendingCount;

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec) => _inner.OnStatusGain(in actor, in status, nowSec);
    /// <inheritdoc />
    public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec) => _inner.OnStatusLose(in actor, in status, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
