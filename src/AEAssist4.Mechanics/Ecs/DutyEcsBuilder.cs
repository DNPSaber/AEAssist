namespace AEAssist4.Mechanics;

/// <summary>纯 C# 流式副本 ECS 蓝图构建器。</summary>
public sealed class DutyEcsBuilder
{
    private readonly DutyEcsBlueprint _blueprint;

    private DutyEcsBuilder(string dutyKey, uint territoryId, uint contentId)
    {
        _blueprint = new DutyEcsBlueprint
        {
            DutyKey = dutyKey,
            TerritoryId = territoryId,
            ContentId = contentId
        };
    }

    /// <summary>创建蓝图构建器。</summary>
    public static DutyEcsBuilder Create(string dutyKey, uint territoryId, uint contentId = 0u) =>
        new(dutyKey ?? string.Empty, territoryId, contentId);

    /// <summary>设置默认基础场地边界。</summary>
    public DutyEcsBuilder BaseArena(ArenaBoundsSpec bounds)
    {
        _arenaOverride = bounds;
        return this;
    }

    private ArenaBoundsSpec? _arenaOverride;
    private IDutyRuleTransformer? _transformer;
    private ushort _nextAutoTag = 50000;

    /// <summary>注册技能事实。</summary>
    public DutyEcsBuilder Action(
        uint actionId,
        ushort semanticTag,
        HazardShape shape = HazardShape.Circle,
        float param1 = 0f,
        float param2 = 0f,
        float param3 = 0f,
        AoeOriginSource origin = AoeOriginSource.CastLocation,
        bool isCharge = false,
        float defaultDurationSec = 4.0f,
        float dangerWeight = 1.0f)
    {
        _blueprint.Actions.Add(new ActionFact(actionId, semanticTag, shape, param1, param2, param3, origin, isCharge, defaultDurationSec, dangerWeight));
        return this;
    }

    /// <summary>快捷注册简单 AoE（自动生成语义标签与 BoundToCast 危险触发规则）。</summary>
    public DutyEcsBuilder SimpleAoe(
        uint actionId,
        HazardShape shape,
        float param1,
        float param2 = 0f,
        float param3 = 0f,
        AoeOriginSource origin = AoeOriginSource.CastLocation,
        bool isCharge = false,
        float defaultDurationSec = 4.0f,
        float dangerWeight = 1.0f)
    {
        var tag = _nextAutoTag++;
        _blueprint.Actions.Add(new ActionFact(actionId, tag, shape, param1, param2, param3, origin, isCharge, defaultDurationSec, dangerWeight));
        _blueprint.TriggerRules.Add(new TriggerRule
        {
            OnEvent = MechEventKind.CastStarted,
            MatchTag = tag,
            Action = TriggerActionKind.SpawnHazard,
            Scope = LifecycleScope.BoundToCast,
            DangerWeight = dangerWeight,
            DurationSec = defaultDurationSec
        });
        return this;
    }

    /// <summary>注册状态事实。</summary>
    public DutyEcsBuilder Status(
        uint statusId,
        ushort semanticTag,
        uint rangeLen = 1u,
        ushort groupId = 0,
        ushort pairGroupId = 0,
        StatusFactPolarity polarity = StatusFactPolarity.None)
    {
        _blueprint.Statuses.Add(new StatusFact(statusId, semanticTag, rangeLen, groupId, pairGroupId, polarity));
        return this;
    }

    /// <summary>快捷注册停手/静止/冻结控场状态（显式写入极性）。</summary>
    public DutyEcsBuilder StayMoveStatus(uint statusId, StatusFactPolarity polarity)
    {
        _blueprint.Statuses.Add(new StatusFact(statusId, _nextAutoTag++, 1u, 0, 0, polarity));
        return this;
    }

    /// <summary>注册实体 DataId 事实。</summary>
    public DutyEcsBuilder Oid(uint dataId, ushort semanticTag, bool isBoss = false, short priorityHint = 0)
    {
        _blueprint.Oids.Add(new OidFact(dataId, semanticTag, isBoss, priorityHint));
        return this;
    }

    /// <summary>注册头顶标点事实。</summary>
    public DutyEcsBuilder Icon(
        uint iconId,
        ushort semanticTag,
        float radiusYalms = 0f,
        float durationSec = 5.0f,
        uint clearActionId = 0u,
        bool isStack = false)
    {
        _blueprint.Icons.Add(new IconFact(iconId, semanticTag, radiusYalms, durationSec, clearActionId, isStack));
        return this;
    }

    /// <summary>注册 MapEffect 机关事实。</summary>
    public DutyEcsBuilder MapEffect(byte index, uint state, ushort semanticTag)
    {
        _blueprint.MapEffects.Add(new MapEffectFact(index, state, semanticTag));
        return this;
    }

    /// <summary>注册 DirectorUpdate 导演状态事实。</summary>
    public DutyEcsBuilder DirectorUpdate(uint updateId, uint param1, ushort semanticTag)
    {
        _blueprint.DirectorUpdates.Add(new DirectorUpdateFact(updateId, param1, semanticTag));
        return this;
    }

    /// <summary>注册 32 格地砖网格定义。</summary>
    public DutyEcsBuilder TileGrid(TileGridDef grid)
    {
        ArgumentNullException.ThrowIfNull(grid);
        _blueprint.TileGrids.Add(grid);
        return this;
    }

    /// <summary>开启一条基于事件与语义标签的触发规则配置。</summary>
    public TriggerRuleBuilder On(MechEventKind kind, ushort matchTag) => new(this, kind, matchTag, 0u);

    /// <summary>开启一条基于事件与实体 DataId 的触发规则配置。</summary>
    public TriggerRuleBuilder OnOid(MechEventKind kind, uint dataId) => new(this, kind, 0, dataId);

    /// <summary>注册共享统一副本选敌规则规约（同步展开其中的配对规则供 ECS 管线使用）。</summary>
    public DutyEcsBuilder TargetRule(DutyTargetRuleSpec spec)
    {
        ArgumentNullException.ThrowIfNull(spec);
        _blueprint.TargetRuleSpecs.Add(spec);
        for (var i = 0; i < spec.StatusPairs.Count; i++)
            _blueprint.TargetRules.Add(spec.StatusPairs[i]);
        return this;
    }

    /// <summary>直接注册状态配对选敌规则。</summary>
    public DutyEcsBuilder StatusPairTargetRule(StatusPairTargetRule rule)
    {
        ArgumentNullException.ThrowIfNull(rule);
        _blueprint.TargetRules.Add(rule);
        return this;
    }

    /// <summary>注册战斗协同提示规则。</summary>
    public DutyEcsBuilder CombatHint(
        CombatHintKind kind,
        uint actionId = 0u,
        uint statusId = 0u,
        byte severity = 3,
        string hintCode = "",
        uint resolveActionId = 0u)
    {
        _blueprint.CombatHints.Add(new CombatHintRule
        {
            Kind = kind,
            ActionId = actionId,
            ResolveActionId = resolveActionId,
            StatusId = statusId,
            Severity = severity,
            HintCode = hintCode ?? string.Empty
        });
        return this;
    }

    /// <summary>绑定无状态逃生舱规则转换器。</summary>
    public DutyEcsBuilder Transformer(IDutyRuleTransformer transformer)
    {
        _transformer = transformer;
        return this;
    }

    /// <summary>追加已构建的触发规则。</summary>
    internal void AddRule(TriggerRule rule) => _blueprint.TriggerRules.Add(rule);

    /// <summary>构建不可变语义副本 ECS 蓝图。</summary>
    public DutyEcsBlueprint Build() => new()
    {
        DutyKey = _blueprint.DutyKey,
        TerritoryId = _blueprint.TerritoryId,
        ContentId = _blueprint.ContentId,
        BaseArena = _arenaOverride ?? _blueprint.BaseArena,
        Actions = _blueprint.Actions,
        Statuses = _blueprint.Statuses,
        Oids = _blueprint.Oids,
        Icons = _blueprint.Icons,
        MapEffects = _blueprint.MapEffects,
        DirectorUpdates = _blueprint.DirectorUpdates,
        TileGrids = _blueprint.TileGrids,
        TriggerRules = _blueprint.TriggerRules,
        TargetRules = _blueprint.TargetRules,
        TargetRuleSpecs = _blueprint.TargetRuleSpecs,
        CombatHints = _blueprint.CombatHints,
        Transformer = _transformer
    };
}

/// <summary>流式触发规则子构建器。</summary>
public sealed class TriggerRuleBuilder
{
    private readonly DutyEcsBuilder _owner;
    private readonly MechEventKind _onEvent;
    private readonly ushort _matchTag;
    private readonly uint _matchOidDataId;

    internal TriggerRuleBuilder(DutyEcsBuilder owner, MechEventKind onEvent, ushort matchTag, uint matchOidDataId)
    {
        _owner = owner;
        _onEvent = onEvent;
        _matchTag = matchTag;
        _matchOidDataId = matchOidDataId;
    }

    /// <summary>生成危险区。</summary>
    public DutyEcsBuilder SpawnHazard(
        LifecycleScope scope = LifecycleScope.BoundToCast,
        float dangerWeight = 1.0f,
        float durationSec = 0f,
        bool clearOnEventCast = false)
    {
        _owner.AddRule(new TriggerRule
        {
            OnEvent = _onEvent,
            MatchTag = _matchTag,
            MatchOidDataId = _matchOidDataId,
            Action = TriggerActionKind.SpawnHazard,
            Scope = scope,
            DangerWeight = dangerWeight,
            DurationSec = durationSec,
            ClearOnEventCast = clearOnEventCast
        });
        return _owner;
    }

    /// <summary>幂等设置或覆写场地修改器。</summary>
    public DutyEcsBuilder SetArenaModifier(
        ushort modifierId,
        short priority,
        ArenaModifierOp op,
        ArenaBoundsSpec bounds,
        float? requiredPlayerYBelow = null,
        LifecycleScope scope = LifecycleScope.RunPersistent)
    {
        _owner.AddRule(new TriggerRule
        {
            OnEvent = _onEvent,
            MatchTag = _matchTag,
            MatchOidDataId = _matchOidDataId,
            Action = TriggerActionKind.SetArenaModifier,
            Scope = scope,
            ModifierId = modifierId,
            Priority = priority,
            ArenaOp = op,
            ArenaBounds = bounds,
            RequiredPlayerYBelow = requiredPlayerYBelow
        });
        return _owner;
    }

    /// <summary>清除指定 ModifierId 的场地修改器。</summary>
    public DutyEcsBuilder ClearArenaModifier(ushort modifierId)
    {
        _owner.AddRule(new TriggerRule
        {
            OnEvent = _onEvent,
            MatchTag = _matchTag,
            MatchOidDataId = _matchOidDataId,
            Action = TriggerActionKind.ClearArenaModifier,
            ModifierId = modifierId
        });
        return _owner;
    }

    /// <summary>生成延迟波次/分身投影。</summary>
    public DutyEcsBuilder SpawnDelayedWave(
        byte waveCount = 1,
        float waveIntervalSec = 1.0f,
        float durationSec = 1.0f,
        MechSnapshotMode snapshotMode = MechSnapshotMode.CaptureAtSpawn,
        float dangerWeight = 1.0f)
    {
        _owner.AddRule(new TriggerRule
        {
            OnEvent = _onEvent,
            MatchTag = _matchTag,
            MatchOidDataId = _matchOidDataId,
            Action = TriggerActionKind.SpawnDelayedWave,
            WaveCount = waveCount,
            WaveIntervalSec = waveIntervalSec,
            DurationSec = durationSec,
            SnapshotMode = snapshotMode,
            DangerWeight = dangerWeight
        });
        return _owner;
    }

    /// <summary>写入跨阶段记忆令牌。</summary>
    public DutyEcsBuilder SetTellToken(ushort tokenTag, byte tokenValue, LifecycleScope scope = LifecycleScope.RunPersistent)
    {
        _owner.AddRule(new TriggerRule
        {
            OnEvent = _onEvent,
            MatchTag = _matchTag,
            MatchOidDataId = _matchOidDataId,
            Action = TriggerActionKind.SetTellToken,
            Scope = scope,
            TokenTag = tokenTag,
            TokenValue = tokenValue
        });
        return _owner;
    }
}
