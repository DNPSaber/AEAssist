namespace AEAssist4.Mechanics;

/// <summary>多塔组合分配（TowerComponent）组件（零堆分配，自动注册 ActionId 并接入 CombinatorialSlotSolver）。</summary>
public sealed class TowerComponent : EncounterComponent
{
    private readonly Towers _inner;

    /// <summary>构造多塔组合分配组件。</summary>
    public TowerComponent(
        EncounterModule module,
        uint actionId = 0u,
        float defaultRadiusYalms = 3f,
        int defaultMinSoakers = 1,
        int defaultMaxSoakers = 1,
        byte stageIndex = 0)
        : base(module)
    {
        _inner = new Towers(module, actionId, defaultRadiusYalms, defaultMinSoakers, defaultMaxSoakers, stageIndex);
    }

    /// <summary>当前活跃塔数。</summary>
    public int TowerCount => _inner.TowerCount;
    /// <summary>添加一座塔。</summary>
    public bool AddTower(in TowerSpec tower) => _inner.AddTower(in tower);
    /// <summary>清空全部活跃塔。</summary>
    public void ClearTowers() => _inner.ClearTowers();

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
