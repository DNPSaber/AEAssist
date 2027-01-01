namespace AEAssist4.Mechanics;

/// <summary>实时追踪目标朝向的顺劈（CleaveComponent）组件（零堆分配，支持多施法者、多 OID 与自动攻击顺劈）。</summary>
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
        bool activeOnlyDuringCast = true,
        uint[]? enemyOids = null,
        bool originAtTarget = false,
        bool activeWhileCasting = true)
        : base(module)
    {
        _inner = new Cleave(module, actionId, shape, param1, param2, activeOnlyDuringCast, enemyOids, originAtTarget, activeWhileCasting);
    }

    /// <summary>关联动作 ID。</summary>
    public uint ActionId => _inner.ActionId;
    /// <summary>当前活跃施法者数量。</summary>
    public int ActiveCasterCount => _inner.ActiveCasterCount;

    /// <summary>是否启用顺劈发射（默认 true；副本脚本可在特定机制窗口临时关闭，Reset 恢复）。</summary>
    public bool Enabled
    {
        get => _inner.Enabled;
        set => _inner.Enabled = value;
    }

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
