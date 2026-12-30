using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>多塔组合分配（TowerComponent）组件（零堆分配，支持非圆形塔、人数不足优先及 CombinatorialSlotSolver）。</summary>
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
        byte stageIndex = 0,
        HazardShape defaultShape = HazardShape.Circle,
        float defaultParam2 = 0f,
        bool prioritizeInsufficient = false,
        PartyPositionMask allowedPositions = PartyPositionMask.All,
        uint forbiddenStatusId = 0u)
        : base(module)
    {
        _inner = new Towers(module, actionId, defaultRadiusYalms, defaultMinSoakers, defaultMaxSoakers, stageIndex, defaultShape, defaultParam2, prioritizeInsufficient, allowedPositions, forbiddenStatusId);
    }

    /// <summary>触发动作 ID。</summary>
    public uint ActionId => _inner.ActionId;
    /// <summary>当前活跃塔数。</summary>
    public int TowerCount => _inner.TowerCount;
    /// <summary>默认塔形状。</summary>
    public HazardShape DefaultShape => _inner.DefaultShape;
    /// <summary>是否优先引导至当前人数不足的塔。</summary>
    public bool PrioritizeInsufficient => _inner.PrioritizeInsufficient;
    /// <summary>默认允许踩塔的职能位掩码。</summary>
    public PartyPositionMask AllowedPositions => _inner.AllowedPositions;
    /// <summary>持有该状态时自动禁止踩塔（0 表示不启用）。</summary>
    public uint ForbiddenStatusId => _inner.ForbiddenStatusId;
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
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
