using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay;

/// <summary>单场 FFLogs 战斗缓存中的 Actor 元数据（100% 兼容 <c>FflogsCachedFightBundle</c>）。</summary>
public sealed record FflogsEncounterActor(
    [property: JsonPropertyName("id")] long Id,
    [property: JsonPropertyName("gameID")] long GameId,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("type")] string? Type,
    [property: JsonPropertyName("subType")] string? SubType)
{
    /// <summary>可选的小队站位显式提示（MT/ST/H1/H2/D1/D2/D3/D4）。</summary>
    [JsonPropertyName("partyPosition")]
    public string? PartyPositionHint { get; init; }
}

/// <summary>FFLogs 嵌套技能描述。</summary>
public sealed record FflogsAbilityRef(
    [property: JsonPropertyName("guid")] uint Guid,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("type")] JsonElement? Type)
{
    /// <summary>统一技能伤害属性文本。</summary>
    [JsonIgnore]
    public string? TypeText => Type switch
    {
        { ValueKind: JsonValueKind.Number } element => element.GetRawText(),
        { ValueKind: JsonValueKind.String } element => element.GetString(),
        _ => null,
    };
}

/// <summary>FFLogs 嵌套资源快照（兼容血量与坐标字段）。</summary>
public sealed record FflogsResourceSnapshot(
    [property: JsonPropertyName("hitPoints")] long? HitPoints,
    [property: JsonPropertyName("maxHitPoints")] long? MaxHitPoints,
    [property: JsonPropertyName("x")] float? X = null,
    [property: JsonPropertyName("y")] float? Y = null,
    [property: JsonPropertyName("facing")] float? Facing = null);

/// <summary>单场 FFLogs 战斗日志中的事件记录，兼容扁平缓存字段与 GraphQL 嵌套字段。</summary>
public sealed record FflogsEncounterEvent
{
    /// <summary>事件时间戳（毫秒，相对报告起点）。</summary>
    [JsonPropertyName("timestamp")]
    public long Timestamp { get; init; }

    /// <summary>事件类型（<c>begincast</c>/<c>cast</c>/<c>applybuff</c>/<c>removebuff</c>/<c>damage</c>/<c>death</c>/<c>weather</c> 等）。</summary>
    [JsonPropertyName("type")]
    public string Type { get; init; } = string.Empty;

    /// <summary>来源 Actor ID。</summary>
    [JsonPropertyName("sourceID")]
    public long? SourceId { get; init; }

    /// <summary>目标 Actor ID。</summary>
    [JsonPropertyName("targetID")]
    public long? TargetId { get; init; }

    /// <summary>来源实例编号。</summary>
    [JsonPropertyName("sourceInstance")]
    public long? SourceInstance { get; init; }

    /// <summary>目标实例编号。</summary>
    [JsonPropertyName("targetInstance")]
    public long? TargetInstance { get; init; }

    /// <summary>扁平技能/状态 ID。</summary>
    [JsonPropertyName("abilityGameID")]
    public uint? AbilityGameId { get; init; }

    /// <summary>扁平技能名。</summary>
    [JsonPropertyName("abilityName")]
    public string? AbilityName { get; init; }

    /// <summary>扁平技能伤害类型。</summary>
    [JsonPropertyName("abilityType")]
    public string? AbilityType { get; init; }

    /// <summary>嵌套技能引用。</summary>
    [JsonPropertyName("ability")]
    public FflogsAbilityRef? Ability { get; init; }

    /// <summary>附加技能 ID（部分事件携带）。</summary>
    [JsonPropertyName("extraAbilityGameID")]
    public uint? ExtraAbilityGameId { get; init; }

    /// <summary>附加技能引用（部分事件携带）。</summary>
    [JsonPropertyName("extraAbility")]
    public FflogsAbilityRef? ExtraAbility { get; init; }

    /// <summary>伤害或数值量。</summary>
    [JsonPropertyName("amount")]
    public long? Amount { get; init; }

    /// <summary>未减伤伤害量。</summary>
    [JsonPropertyName("unmitigatedAmount")]
    public long? UnmitigatedAmount { get; init; }

    /// <summary>数据包编号。</summary>
    [JsonPropertyName("packetID")]
    public long? PacketId { get; init; }

    /// <summary>可选中状态更新（1=可选中，0=不可选中）。</summary>
    [JsonPropertyName("targetable")]
    public long? Targetable { get; init; }

    /// <summary>天气 ID。</summary>
    [JsonPropertyName("weatherID")]
    public byte? WeatherId { get; init; }

    /// <summary>头顶标点 ID（FFLogs headmarker 事件携带，十进制整数）。</summary>
    [JsonPropertyName("markerID")]
    public uint? MarkerId { get; init; }

    /// <summary>连线 ID（FFLogs tether 事件携带，十进制整数）。</summary>
    [JsonPropertyName("tetherID")]
    public uint? TetherId { get; init; }

    /// <summary>是否为周期跳伤。</summary>
    [JsonPropertyName("tick")]
    public bool? Tick { get; init; }

    /// <summary>是否为击退效果。</summary>
    [JsonPropertyName("knockback")]
    public bool? Knockback { get; init; }

    /// <summary>平面 X 坐标。</summary>
    [JsonPropertyName("x")]
    public float? X { get; init; }

    /// <summary>FFLogs 平面 Y 坐标（对应游戏世界 Z 轴）。</summary>
    [JsonPropertyName("y")]
    public float? Y { get; init; }

    /// <summary>可选 Z 坐标别名。</summary>
    [JsonPropertyName("z")]
    public float? Z { get; init; }

    /// <summary>朝向（弧度或 FFLogs 角度）。</summary>
    [JsonPropertyName("facing")]
    public float? Facing { get; init; }

    /// <summary>可选读条持续时长（毫秒）。</summary>
    [JsonPropertyName("duration")]
    public long? Duration { get; init; }

    /// <summary>可选状态层数（部分 applybuff/applydebuff/stack 事件携带）。</summary>
    [JsonPropertyName("stack")]
    public uint? Stack { get; init; }

    /// <summary>来源当前血量。</summary>
    [JsonPropertyName("sourceHitPoints")]
    public long? SourceHitPoints { get; init; }

    /// <summary>来源最大血量。</summary>
    [JsonPropertyName("sourceMaxHitPoints")]
    public long? SourceMaxHitPoints { get; init; }

    /// <summary>目标当前血量。</summary>
    [JsonPropertyName("targetHitPoints")]
    public long? TargetHitPoints { get; init; }

    /// <summary>目标最大血量。</summary>
    [JsonPropertyName("targetMaxHitPoints")]
    public long? TargetMaxHitPoints { get; init; }

    /// <summary>来源嵌套资源快照。</summary>
    [JsonPropertyName("sourceResources")]
    public FflogsResourceSnapshot? SourceResources { get; init; }

    /// <summary>目标嵌套资源快照。</summary>
    [JsonPropertyName("targetResources")]
    public FflogsResourceSnapshot? TargetResources { get; init; }

    /// <summary>解析统一技能 ID（优先扁平字段，其次嵌套 ability.guid）。</summary>
    [JsonIgnore]
    public uint ResolvedAbilityId => AbilityGameId ?? Ability?.Guid ?? 0u;

    /// <summary>解析统一附加技能 ID。</summary>
    [JsonIgnore]
    public uint ResolvedExtraAbilityId => ExtraAbilityGameId ?? ExtraAbility?.Guid ?? 0u;

    /// <summary>解析统一技能名。</summary>
    [JsonIgnore]
    public string? ResolvedAbilityName => AbilityName ?? Ability?.Name;

    /// <summary>解析来源当前血量。</summary>
    [JsonIgnore]
    public long? ResolvedSourceHp => SourceHitPoints ?? SourceResources?.HitPoints;

    /// <summary>解析来源最大血量。</summary>
    [JsonIgnore]
    public long? ResolvedSourceMaxHp => SourceMaxHitPoints ?? SourceResources?.MaxHitPoints;

    /// <summary>解析目标当前血量。</summary>
    [JsonIgnore]
    public long? ResolvedTargetHp => TargetHitPoints ?? TargetResources?.HitPoints;

    /// <summary>解析目标最大血量。</summary>
    [JsonIgnore]
    public long? ResolvedTargetMaxHp => TargetMaxHitPoints ?? TargetResources?.MaxHitPoints;

    /// <summary>解析 X 坐标（优先扁平字段，其次资源快照）。</summary>
    [JsonIgnore]
    public float? ResolvedX => X ?? SourceResources?.X;

    /// <summary>解析平面 Z 坐标（兼容 FFLogs 的 y 字段与 z 别名）。</summary>
    [JsonIgnore]
    public float? ResolvedPlaneZ => Z ?? Y ?? SourceResources?.Y;

    /// <summary>解析朝向。</summary>
    [JsonIgnore]
    public float? ResolvedFacing => Facing ?? SourceResources?.Facing;
}

/// <summary>单场完整 FFLogs 战斗样本缓存（100% 兼容现有 <c>fflogs-cn-data</c> 缓存字段）。</summary>
public sealed record FflogsCachedFightBundle
{
    /// <summary>当前支持的缓存 schema 版本。</summary>
    public const int CurrentCacheSchemaVersion = 2;

    /// <summary>缓存 schema 版本号。</summary>
    [JsonPropertyName("cacheSchemaVersion")]
    public int CacheSchemaVersion { get; init; } = CurrentCacheSchemaVersion;

    /// <summary>FFLogs 报告代码。</summary>
    [JsonPropertyName("reportCode")]
    public string ReportCode { get; init; } = string.Empty;

    /// <summary>报告内战斗序号。</summary>
    [JsonPropertyName("fightId")]
    public int FightId { get; init; }

    /// <summary>FFLogs 副本 EncounterId。</summary>
    [JsonPropertyName("encounterId")]
    public int EncounterId { get; init; }

    /// <summary>副本名称。</summary>
    [JsonPropertyName("encounterName")]
    public string? EncounterName { get; init; }

    /// <summary>FFLogs ZoneId。</summary>
    [JsonPropertyName("zoneId")]
    public int? ZoneId { get; init; }

    /// <summary>可选游戏 TerritoryType ID。</summary>
    [JsonPropertyName("territoryId")]
    public uint? TerritoryId { get; init; }

    /// <summary>战斗起点时间戳（毫秒）。</summary>
    [JsonPropertyName("startTime")]
    public long StartTime { get; init; }

    /// <summary>战斗终点时间戳（毫秒）。</summary>
    [JsonPropertyName("endTime")]
    public long EndTime { get; init; }

    /// <summary>是否为击杀日志。</summary>
    [JsonPropertyName("kill")]
    public bool Kill { get; init; } = true;

    /// <summary>击杀时长分桶标签。</summary>
    [JsonPropertyName("bucket")]
    public string? Bucket { get; init; }

    /// <summary>参战实体列表。</summary>
    [JsonPropertyName("actors")]
    public IReadOnlyList<FflogsEncounterActor> Actors { get; init; } = [];

    /// <summary>有序战斗事件流。</summary>
    [JsonPropertyName("events")]
    public IReadOnlyList<FflogsEncounterEvent> Events { get; init; } = [];

    /// <summary>FFLogs 阶段切换标记列表（含相对报告起点的 startTime）。</summary>
    [JsonPropertyName("phaseTransitions")]
    public IReadOnlyList<FflogsPhaseTransition> PhaseTransitions { get; init; } = [];

    /// <summary>整场战斗总时长（毫秒）。</summary>
    [JsonIgnore]
    public long DurationMs => Math.Max(0L, EndTime - StartTime);
}

/// <summary>FFLogs 战斗阶段切换记录。</summary>
public sealed record FflogsPhaseTransition(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("startTime")] long StartTime);

/// <summary>配套增补文件（<c>.replay-augment.json</c>）根文档，用于补充客户端私有事件与实体坐标。</summary>
public sealed record ReplayAugmentDocument
{
    /// <summary>游戏区域 TerritoryId 覆写。</summary>
    [JsonPropertyName("territoryId")]
    public uint? TerritoryId { get; init; }

    /// <summary>目标机制模块键名提示（如 <c>ucob</c>）。</summary>
    [JsonPropertyName("moduleKey")]
    public string? ModuleKey { get; init; }

    /// <summary>FFLogs 坐标缩放因子（留空时自动识别原值或 100x 整数坐标）。</summary>
    [JsonPropertyName("coordinateScale")]
    public float? CoordinateScale { get; init; }

    /// <summary>默认 Boss 目标圈半径（yalms，默认 4.0）。</summary>
    [JsonPropertyName("bossHitboxRadiusYalms")]
    public float? BossHitboxRadiusYalms { get; init; }

    /// <summary>FFLogs Actor ID 到小队站位（MT..D4）的显式映射。</summary>
    [JsonPropertyName("partyAssignments")]
    public Dictionary<long, string>? PartyAssignments { get; init; }

    /// <summary>补充的初始或定时生成实体（如 P1 拘束器 EventObj、Helper、Boss）。</summary>
    [JsonPropertyName("initialEntities")]
    public IReadOnlyList<ReplayAugmentEntitySpec> InitialEntities { get; init; } = [];

    /// <summary>补充的客户端私有事件（MapEffect/Headmarker/Tether/NpcYell/EventObj 等）。</summary>
    [JsonPropertyName("events")]
    public IReadOnlyList<ReplayAugmentEventSpec> Events { get; init; } = [];

    /// <summary>可选技能受击几何规则表（用于精确区分可规避与不可规避结算）。</summary>
    [JsonPropertyName("hitRules")]
    public IReadOnlyList<ReplayActionHitRule> HitRules { get; init; } = [];
}

/// <summary>增补实体声明（用于补充 EventObj、场地道具或固定位置 Boss/Helper）。</summary>
public sealed record ReplayAugmentEntitySpec
{
    /// <summary>实体唯一 Actor ID。</summary>
    [JsonPropertyName("actorId")]
    public long ActorId { get; init; }

    /// <summary>游戏内 DataId（例如拘束器 <c>0x1E88FF</c>）。</summary>
    [JsonPropertyName("dataId")]
    public uint DataId { get; init; }

    /// <summary>实体名称。</summary>
    [JsonPropertyName("name")]
    public string? Name { get; init; }

    /// <summary>实体类别（<c>Boss</c>/<c>Helper</c>/<c>EventObj</c>/<c>Player</c>）。</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "EventObj";

    /// <summary>X 坐标（yalms）。</summary>
    [JsonPropertyName("x")]
    public float X { get; init; }

    /// <summary>Z 坐标（yalms）。</summary>
    [JsonPropertyName("z")]
    public float Z { get; init; }

    /// <summary>朝向（弧度）。</summary>
    [JsonPropertyName("facing")]
    public float Facing { get; init; }

    /// <summary>目标圈半径（yalms）。</summary>
    [JsonPropertyName("hitboxRadius")]
    public float HitboxRadius { get; init; } = 1.5f;

    /// <summary>是否可选中。</summary>
    [JsonPropertyName("isTargetable")]
    public bool IsTargetable { get; init; }

    /// <summary>实体出现时刻（相对开战毫秒）。</summary>
    [JsonPropertyName("spawnAtMs")]
    public long SpawnAtMs { get; init; }

    /// <summary>实体消失时刻（相对开战毫秒，null 表示持续至战斗结束）。</summary>
    [JsonPropertyName("despawnAtMs")]
    public long? DespawnAtMs { get; init; }
}

/// <summary>增补客户端私有事件条目。</summary>
public sealed record ReplayAugmentEventSpec
{
    /// <summary>事件发生时刻（相对开战毫秒）。</summary>
    [JsonPropertyName("atMs")]
    public long AtMs { get; init; }

    /// <summary>事件种类（<c>MapEffect</c>/<c>Headmarker</c>/<c>Tether</c>/<c>NpcYell</c>/<c>EventObjSpawn</c>/<c>EventObjDespawn</c>/<c>ActorMove</c>/<c>CastStarted</c>/<c>ActionEffect</c>/<c>StatusApplied</c>/<c>StatusRemoved</c>/<c>PlayActionTimeline</c>/<c>WeatherChanged</c>/<c>Death</c>）。</summary>
    [JsonPropertyName("kind")]
    public string Kind { get; init; } = string.Empty;

    /// <summary>来源 Actor ID。</summary>
    [JsonPropertyName("sourceActorId")]
    public long SourceActorId { get; init; }

    /// <summary>目标 Actor ID（可选）。</summary>
    [JsonPropertyName("targetActorId")]
    public long? TargetActorId { get; init; }

    /// <summary>来源 DataId（可选）。</summary>
    [JsonPropertyName("sourceDataId")]
    public uint SourceDataId { get; init; }

    /// <summary>技能 ID、头标 ID、连线 ID、台词 ID 或状态 ID。</summary>
    [JsonPropertyName("actionOrIconId")]
    public uint ActionOrIconId { get; init; }

    /// <summary>附加数值（如状态层数或天气 ID）。</summary>
    [JsonPropertyName("auxValue")]
    public uint AuxValue { get; init; }

    /// <summary>事件或实体 X 坐标。</summary>
    [JsonPropertyName("x")]
    public float? X { get; init; }

    /// <summary>事件或实体 Z 坐标。</summary>
    [JsonPropertyName("z")]
    public float? Z { get; init; }

    /// <summary>事件朝向（弧度）。</summary>
    [JsonPropertyName("facing")]
    public float? Facing { get; init; }

    /// <summary>读条持续时长（毫秒）。</summary>
    [JsonPropertyName("castDurationMs")]
    public long? CastDurationMs { get; init; }

    /// <summary>状态持续时长（毫秒）。</summary>
    [JsonPropertyName("durationMs")]
    public long? DurationMs { get; init; }

    /// <summary>MapEffect 槽位索引。</summary>
    [JsonPropertyName("mapEffectIndex")]
    public byte MapEffectIndex { get; init; }

    /// <summary>MapEffect 状态码。</summary>
    [JsonPropertyName("mapEffectState")]
    public uint MapEffectState { get; init; }

    /// <summary>是否标记为不可规避伤害（如全屏 AoE）。</summary>
    [JsonPropertyName("isUnavoidable")]
    public bool IsUnavoidable { get; init; }

    /// <summary>事件关联的名称或标签（仅 ASCII）。</summary>
    [JsonPropertyName("label")]
    public string? Label { get; init; }
}

/// <summary>技能结算受击几何规则类别。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ReplayHitRuleKind : byte
{
    /// <summary>复用模块当帧提交的危险原语判定。</summary>
    FromActiveHazards = 0,

    /// <summary>不可规避伤害（全屏/点名必吃）。</summary>
    Unavoidable = 1,

    /// <summary>圆形范围（距离来源 &lt;= OuterRadius 判受击）。</summary>
    Circle = 2,

    /// <summary>月环范围（InnerRadius &lt;= 距离 &lt;= OuterRadius 判受击）。</summary>
    Donut = 3,

    /// <summary>定向扇形范围。</summary>
    Cone = 4,

    /// <summary>定向矩形范围。</summary>
    Rect = 5,

    /// <summary>强制站入安全圈（例如拘束器/分摊，未在圈内判受击）。</summary>
    SoakMandatoryGoal = 6,

    /// <summary>击退机制结算（评估防击退免疫状态）。</summary>
    Knockback = 7,
}

/// <summary>显式技能受击判定规则。</summary>
public sealed record ReplayActionHitRule
{
    /// <summary>对应技能 ActionId。</summary>
    [JsonPropertyName("actionId")]
    public uint ActionId { get; init; }

    /// <summary>判定形状类型。</summary>
    [JsonPropertyName("kind")]
    public ReplayHitRuleKind Kind { get; init; } = ReplayHitRuleKind.FromActiveHazards;

    /// <summary>外半径或长度（yalms）。</summary>
    [JsonPropertyName("outerRadius")]
    public float OuterRadius { get; init; }

    /// <summary>内半径、半宽或半角（弧度）。</summary>
    [JsonPropertyName("innerRadiusOrHalfWidth")]
    public float InnerRadiusOrHalfWidth { get; init; }

    /// <summary>可选固定圆心 X（留空则使用施法者/事件坐标）。</summary>
    [JsonPropertyName("centerX")]
    public float? CenterX { get; init; }

    /// <summary>可选固定圆心 Z。</summary>
    [JsonPropertyName("centerZ")]
    public float? CenterZ { get; init; }

    /// <summary>可选技能名称（仅 ASCII）。</summary>
    [JsonPropertyName("actionName")]
    public string? ActionName { get; init; }
}
