namespace AEAssist4.Mechanics;

/// <summary>
/// 零 Dalamud 微秒级帧事件表驱动回归夹具：直接断言 <c>Events -&gt; MechWorld Components</c>。
/// </summary>
public sealed class MechEventFixture
{
    private readonly MechWorld _world = new();
    private readonly MechPipeline _pipeline;

    /// <summary>构造夹具实例。</summary>
    public MechEventFixture(DutyEcsBlueprint blueprint, IDutyRuleTransformer? transformer = null, ulong playerEntityId = 1UL)
    {
        _pipeline = new MechPipeline(blueprint, transformer);
        _world.PlayerEntityId = playerEntityId;
        _world.PlayerSlot = 0;
    }

    /// <summary>当前机制世界只读访问。</summary>
    public MechWorld World => _world;

    /// <summary>推进至指定秒数并投喂单条事件与可选实体快照。</summary>
    public MechEventFixture At(float sec, in MechEvent ev, params ActorSeed[] actors)
    {
        _world.NowSec = sec;
        ReadOnlySpan<MechEvent> evSpan = [ev];
        _pipeline.Step(_world, actors, evSpan);
        return this;
    }

    /// <summary>推进至指定秒数并投喂批量事件与可选实体快照。</summary>
    public MechEventFixture AtBatch(float sec, ReadOnlySpan<MechEvent> events, ReadOnlySpan<ActorSeed> actors = default)
    {
        _world.NowSec = sec;
        _pipeline.Step(_world, actors, events);
        return this;
    }

    /// <summary>触发阶段切换。</summary>
    public MechEventFixture AdvancePhase()
    {
        _world.AdvancePhase();
        return this;
    }

    /// <summary>重置整场战斗。</summary>
    public MechEventFixture ResetRun()
    {
        _world.ResetRun();
        return this;
    }

    /// <summary>断言有效场地边界满足条件。</summary>
    public MechEventFixture AssertArena(Func<ArenaBoundsSpec, bool> predicate, string message)
    {
        if (!predicate(_world.EffectiveArenaBounds))
            throw new InvalidOperationException($"Arena assertion failed: {message}");
        return this;
    }

    /// <summary>断言存在指定 ActionId 与形状的活跃危险。</summary>
    public MechEventFixture AssertHasHazard(uint actionId, HazardShape shape)
    {
        var hz = _world.Hazards;
        for (var i = 0; i < hz.Count; i++)
        {
            if (hz.ActionId[i] == actionId && hz.Shape[i] == shape)
                return this;
        }
        throw new InvalidOperationException($"Expected hazard ActionId={actionId}, Shape={shape} not found.");
    }

    /// <summary>断言不存在指定 ActionId 的活跃危险。</summary>
    public MechEventFixture AssertNoHazard(uint actionId)
    {
        var hz = _world.Hazards;
        for (var i = 0; i < hz.Count; i++)
        {
            if (hz.ActionId[i] == actionId)
                throw new InvalidOperationException($"Unexpected lingering hazard ActionId={actionId}.");
        }
        return this;
    }

    /// <summary>断言当前独占选敌目标。</summary>
    public MechEventFixture AssertTargetExclusive(ulong entityId)
    {
        if (!_world.EffectiveTargets.HasExclusive || _world.EffectiveTargets.ExclusiveEntityId != entityId)
            throw new InvalidOperationException($"Expected exclusive target {entityId}, actual has={_world.EffectiveTargets.HasExclusive}, id={_world.EffectiveTargets.ExclusiveEntityId}.");
        return this;
    }

    /// <summary>断言不存在独占锁定。</summary>
    public MechEventFixture AssertNoExclusiveTarget()
    {
        if (_world.EffectiveTargets.HasExclusive)
            throw new InvalidOperationException($"Expected no exclusive target, actual={_world.EffectiveTargets.ExclusiveEntityId}.");
        return this;
    }

    /// <summary>断言某实体被标记为禁止攻击。</summary>
    public MechEventFixture AssertTargetForbidden(ulong entityId)
    {
        var entries = _world.EffectiveTargets.Entries;
        for (var i = 0; i < _world.EffectiveTargets.Count; i++)
        {
            if (entries[i].Kind == TargetDirectiveKind.Forbidden && entries[i].EntityId == entityId)
                return this;
        }
        throw new InvalidOperationException($"Expected target {entityId} to be forbidden.");
    }

    /// <summary>断言指定记忆令牌存在且字节值匹配。</summary>
    public MechEventFixture AssertTellToken(ushort tagId, byte expectedValue, byte partySlot = 255)
    {
        var idx = _world.TellTokens.Find(tagId, partySlot);
        if (idx < 0 || _world.TellTokens.ValueByte[idx] != expectedValue)
            throw new InvalidOperationException($"Expected TellToken tag={tagId}, slot={partySlot}, val={expectedValue}.");
        return this;
    }

    /// <summary>断言全表零溢出。</summary>
    public MechEventFixture AssertNoOverflow()
    {
        for (var i = 0; i < _world.OverflowCounts.Length; i++)
        {
            if (_world.OverflowCounts[i] != 0)
                throw new InvalidOperationException($"Unexpected overflow in store {(MechStoreKind)i}: {_world.OverflowCounts[i]}.");
        }
        return this;
    }
}
