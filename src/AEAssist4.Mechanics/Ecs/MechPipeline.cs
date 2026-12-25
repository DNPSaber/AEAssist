namespace AEAssist4.Mechanics;

/// <summary>
/// 固定 8 阶段通用纯 ECS 管线（S1–S8）：绝不随副本数量增加新 System，每帧零堆分配。
/// </summary>
public sealed class MechPipeline
{
    private readonly DutyEcsBlueprint _blueprint;
    private readonly IDutyRuleTransformer? _transformer;

    /// <summary>构造绑定到指定纯 C# 副本蓝图与可选无状态逃生舱转换器的管线。</summary>
    public MechPipeline(DutyEcsBlueprint blueprint, IDutyRuleTransformer? transformer = null)
    {
        _blueprint = blueprint ?? throw new ArgumentNullException(nameof(blueprint));
        _transformer = transformer ?? blueprint.Transformer;
    }

    /// <summary>当前管线绑定的副本蓝图。</summary>
    public DutyEcsBlueprint Blueprint => _blueprint;

    /// <summary>推进单帧 S1–S8 管线。</summary>
    public void Step(
        MechWorld world,
        ReadOnlySpan<ActorSeed> actors,
        ReadOnlySpan<MechEvent> events,
        ReadOnlySpan<uint> legacyOwnedActionIds = default)
    {
        ArgumentNullException.ThrowIfNull(world);

        world.EffectiveTargets = default;

        LifetimeGcSystem.Run(world, ReadOnlySpan<MechEvent>.Empty, checkBoundToCastTimeExpiry: false);
        FrameIngestSystem.Run(world, _blueprint, actors, events, legacyOwnedActionIds);
        LifetimeGcSystem.Run(world, events, checkBoundToCastTimeExpiry: true);
        TriggerRuleSystem.Run(world, _blueprint, events);
        DelayedSpawnSystem.Run(world);
        DutyTransformerSystem.Run(world, _blueprint, events, _transformer);
        AutoSenseFallbackSystem.Run(world, events);
        ArenaCompositionSystem.Run(world, _blueprint);
        TargetDirectiveFoldSystem.Run(world);
    }
}
