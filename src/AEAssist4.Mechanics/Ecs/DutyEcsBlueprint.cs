namespace AEAssist4.Mechanics;

/// <summary>
/// 无状态纯数据转换逃生舱接口：仅允许处理 ≤15% 无法由声明式规则表达的极端机制。
/// 经 Roslyn SemanticModel 静态强制为 <c>public sealed class</c>、零实例字段、零可变静态字段。
/// </summary>
public interface IDutyRuleTransformer
{
    /// <summary>在单帧管线 S5 阶段执行无状态规则转换。</summary>
    void Transform(ReadOnlySpan<MechEvent> events, MechWorld world, DutyEcsBlueprint blueprint);
}

/// <summary>纯 C# 声明式副本 ECS 蓝图（版本 ID 与机制拓扑彻底分离，零 System.Text.Json 依赖）。</summary>
public sealed class DutyEcsBlueprint
{
    /// <summary>全仓统一副本标识。</summary>
    public string DutyKey { get; init; } = string.Empty;
    /// <summary>真实地图 TerritoryId。</summary>
    public uint TerritoryId { get; init; }
    /// <summary>真实 ContentFinderCondition ID。</summary>
    public uint ContentId { get; init; }
    /// <summary>基础默认场地边界（直接使用强类型值对象）。</summary>
    public ArenaBoundsSpec BaseArena { get; init; } = ArenaBoundsSpec.Unbounded();
    /// <summary>技能事实行。</summary>
    public List<ActionFact> Actions { get; init; } = [];
    /// <summary>状态事实行（显式编码极性）。</summary>
    public List<StatusFact> Statuses { get; init; } = [];
    /// <summary>实体 DataId 事实行。</summary>
    public List<OidFact> Oids { get; init; } = [];
    /// <summary>头顶标点事实行。</summary>
    public List<IconFact> Icons { get; init; } = [];
    /// <summary>MapEffect 机关事实行。</summary>
    public List<MapEffectFact> MapEffects { get; init; } = [];
    /// <summary>DirectorUpdate 导演状态事实行。</summary>
    public List<DirectorUpdateFact> DirectorUpdates { get; init; } = [];
    /// <summary>32 格地砖网格定义。</summary>
    public List<TileGridDef> TileGrids { get; init; } = [];
    /// <summary>声明式机制触发规则（仅引用语义标签）。</summary>
    public List<TriggerRule> TriggerRules { get; init; } = [];
    /// <summary>通用配对选敌规则（ECS 管线直接消费）。</summary>
    public List<StatusPairTargetRule> TargetRules { get; init; } = [];
    /// <summary>共享统一副本选敌规则规约（供 Host TargetSelector 消费）。</summary>
    public List<DutyTargetRuleSpec> TargetRuleSpecs { get; init; } = [];
    /// <summary>可选战斗协同提示规则。</summary>
    public List<CombatHintRule> CombatHints { get; init; } = [];
    /// <summary>可选无状态逃生舱规则转换器。</summary>
    public IDutyRuleTransformer? Transformer { get; init; }

    /// <summary>按技能 ID 查找事实行。</summary>
    public bool TryFindAction(uint actionId, out ActionFact fact)
    {
        for (var i = 0; i < Actions.Count; i++)
        {
            if (Actions[i].ActionId == actionId)
            {
                fact = Actions[i];
                return true;
            }
        }
        fact = default;
        return false;
    }

    /// <summary>按状态 ID 查找事实行（支持连续范围区间）。</summary>
    public bool TryFindStatus(uint statusId, out StatusFact fact, out uint offset)
    {
        for (var i = 0; i < Statuses.Count; i++)
        {
            var s = Statuses[i];
            var len = s.RangeLen > 0u ? s.RangeLen : 1u;
            if (statusId >= s.StatusId && statusId < s.StatusId + len)
            {
                fact = s;
                offset = statusId - s.StatusId;
                return true;
            }
        }
        fact = default;
        offset = 0u;
        return false;
    }

    /// <summary>按实体 DataId 查找事实行。</summary>
    public bool TryFindOid(uint dataId, out OidFact fact)
    {
        for (var i = 0; i < Oids.Count; i++)
        {
            if (Oids[i].DataId == dataId)
            {
                fact = Oids[i];
                return true;
            }
        }
        fact = default;
        return false;
    }

    /// <summary>按头顶标点 ID 查找事实行。</summary>
    public bool TryFindIcon(uint iconId, out IconFact fact)
    {
        for (var i = 0; i < Icons.Count; i++)
        {
            if (Icons[i].IconId == iconId)
            {
                fact = Icons[i];
                return true;
            }
        }
        fact = default;
        return false;
    }

    /// <summary>按 MapEffect (Index, State) 查找事实行。</summary>
    public bool TryFindMapEffect(byte index, uint state, out MapEffectFact fact)
    {
        for (var i = 0; i < MapEffects.Count; i++)
        {
            var m = MapEffects[i];
            if (m.Index == index && m.State == state)
            {
                fact = m;
                return true;
            }
        }
        fact = default;
        return false;
    }

    /// <summary>按 DirectorUpdate (UpdateId, Param1) 查找事实行。</summary>
    public bool TryFindDirectorUpdate(uint updateId, uint param1, out DirectorUpdateFact fact)
    {
        for (var i = 0; i < DirectorUpdates.Count; i++)
        {
            var d = DirectorUpdates[i];
            if (d.UpdateId == updateId && d.Param1 == param1)
            {
                fact = d;
                return true;
            }
        }
        fact = default;
        return false;
    }
}

/// <summary>技能事实行（纯值类型）。</summary>
public readonly record struct ActionFact(
    uint ActionId,
    ushort SemanticTag,
    HazardShape Shape = HazardShape.Circle,
    float Param1 = 0f,
    float Param2 = 0f,
    float Param3 = 0f,
    AoeOriginSource Origin = AoeOriginSource.CastLocation,
    bool IsCharge = false,
    float DefaultDurationSec = 4.0f,
    float DangerWeight = 1.0f);

/// <summary>状态事实行（显式编码极性）。</summary>
public readonly record struct StatusFact(
    uint StatusId,
    ushort SemanticTag,
    uint RangeLen = 1u,
    ushort GroupId = 0,
    ushort PairGroupId = 0,
    StatusFactPolarity Polarity = StatusFactPolarity.None);

/// <summary>实体 DataId 事实行。</summary>
public readonly record struct OidFact(
    uint DataId,
    ushort SemanticTag,
    bool IsBoss = false,
    short PriorityHint = 0);

/// <summary>头顶标点事实行。</summary>
public readonly record struct IconFact(
    uint IconId,
    ushort SemanticTag,
    float RadiusYalms = 0f,
    float DurationSec = 5.0f,
    uint ClearActionId = 0u,
    bool IsStack = false);

/// <summary>MapEffect 机关事实行。</summary>
public readonly record struct MapEffectFact(byte Index, uint State, ushort SemanticTag);

/// <summary>DirectorUpdate 导演状态事实行。</summary>
public readonly record struct DirectorUpdateFact(uint UpdateId, uint Param1, ushort SemanticTag);

/// <summary>32 格地砖网格静态定义。</summary>
public sealed class TileGridDef
{
    /// <summary>网格 ID（0..3）。</summary>
    public ushort GridId { get; init; }
    /// <summary>预告状态字列表。</summary>
    public uint[] WarnStates { get; init; } = [];
    /// <summary>破坏状态字列表。</summary>
    public uint[] BrokenStates { get; init; } = [];
    /// <summary>修复状态字列表。</summary>
    public uint[] RestoreStates { get; init; } = [];
    /// <summary>预告持续秒数。</summary>
    public float WarnLeadTimeSec { get; init; } = 3.0f;
    /// <summary>格子几何列表（最多 32 格）。</summary>
    public TileGridCell[] Cells { get; init; } = [];
}

/// <summary>单个地砖格几何定义（纯值类型）。</summary>
public readonly record struct TileGridCell(
    byte MapEffectIndex,
    float CenterX,
    float CenterZ,
    float HalfWidth,
    float HalfHeight,
    float RotationRad = 0f);

/// <summary>声明式触发动作类型。</summary>
public enum TriggerActionKind : byte
{
    /// <summary>从 ActionFact 生成危险区。</summary>
    SpawnHazard = 0,
    /// <summary>设置/覆盖场地修改器。</summary>
    SetArenaModifier = 1,
    /// <summary>清除指定 ModifierId 场地修改器。</summary>
    ClearArenaModifier = 2,
    /// <summary>生成运动学控场效果。</summary>
    SpawnKinematics = 3,
    /// <summary>生成延迟波次/分身投影。</summary>
    SpawnDelayedWave = 4,
    /// <summary>写入跨阶段记忆令牌。</summary>
    SetTellToken = 5
}

/// <summary>声明式机制触发规则（仅引用 SemanticTag）。</summary>
public sealed class TriggerRule
{
    /// <summary>监听事件类型。</summary>
    public MechEventKind OnEvent { get; init; }
    /// <summary>匹配的语义标签。</summary>
    public ushort MatchTag { get; init; }
    /// <summary>可选直接匹配的实体 DataId（0 表示按语义标签匹配）。</summary>
    public uint MatchOidDataId { get; init; }
    /// <summary>触发动作类型。</summary>
    public TriggerActionKind Action { get; init; }
    /// <summary>生命周期作用域。</summary>
    public LifecycleScope Scope { get; init; } = LifecycleScope.BoundToCast;
    /// <summary>场地修改器幂等键。</summary>
    public ushort ModifierId { get; init; }
    /// <summary>场地修改器折叠优先级。</summary>
    public short Priority { get; init; }
    /// <summary>场地修改操作。</summary>
    public ArenaModifierOp ArenaOp { get; init; }
    /// <summary>场地目标边界（强类型直传）。</summary>
    public ArenaBoundsSpec? ArenaBounds { get; init; }
    /// <summary>高度阈值（NaN 或 null 无限制）。</summary>
    public float? RequiredPlayerYBelow { get; init; }
    /// <summary>危险权重。</summary>
    public float DangerWeight { get; init; } = 1.0f;
    /// <summary>运动学类型。</summary>
    public KinematicsKind KinematicsKind { get; init; }
    /// <summary>延迟生成波次数。</summary>
    public byte WaveCount { get; init; } = 1;
    /// <summary>多波间隔秒数。</summary>
    public float WaveIntervalSec { get; init; } = 1.0f;
    /// <summary>延迟生成快照模式。</summary>
    public MechSnapshotMode SnapshotMode { get; init; }
    /// <summary>是否由 EventCast 清除危险。</summary>
    public bool ClearOnEventCast { get; init; }
    /// <summary>可选关联清除标签。</summary>
    public ushort ClearOnTag { get; init; }
    /// <summary>记忆令牌标签。</summary>
    public ushort TokenTag { get; init; }
    /// <summary>记忆令牌字节值。</summary>
    public byte TokenValue { get; init; }
    /// <summary>附加持续秒数。</summary>
    public float DurationSec { get; init; }
}

/// <summary>纯 C# 副本 ECS 蓝图离线校验器。</summary>
public static class DutyEcsBlueprintValidator
{
    /// <summary>校验单份蓝图基本完整性，错误以纯 ASCII 写入列表。</summary>
    public static void Validate(DutyEcsBlueprint blueprint, List<string> errors)
    {
        ArgumentNullException.ThrowIfNull(blueprint);
        ArgumentNullException.ThrowIfNull(errors);

        var scope = string.IsNullOrWhiteSpace(blueprint.DutyKey) ? "<blueprint>" : blueprint.DutyKey;
        if (string.IsNullOrWhiteSpace(blueprint.DutyKey))
            errors.Add($"[{scope}] Missing dutyKey.");
        if (blueprint.TerritoryId == 0u)
            errors.Add($"[{scope}] TerritoryId must be non-zero.");
        if (blueprint.TileGrids.Count > MechWorld.MaxTileGrids)
            errors.Add($"[{scope}] TileGrids count {blueprint.TileGrids.Count} exceeds MaxTileGrids ({MechWorld.MaxTileGrids}).");

        for (var i = 0; i < blueprint.TileGrids.Count; i++)
        {
            var g = blueprint.TileGrids[i];
            if (g.Cells.Length > 32)
                errors.Add($"[{scope}] TileGrid {g.GridId} has {g.Cells.Length} cells (>32).");
        }
    }
}
