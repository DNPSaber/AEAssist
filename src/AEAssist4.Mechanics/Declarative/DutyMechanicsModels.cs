using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>声明式机制触发器类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MechanicTriggerKind>))]
public enum MechanicTriggerKind : byte
{
    /// <summary>开始咏唱。</summary>
    CastStarted = 0,
    /// <summary>结束咏唱。</summary>
    CastFinished = 1,
    /// <summary>技能结算（EventCast / ActionEffect）。</summary>
    EventCast = 2,
    /// <summary>头顶标点（Headmarker）。</summary>
    Headmarker = 3,
    /// <summary>实体连线（Tether）。</summary>
    Tether = 4,
    /// <summary>获得 Buff/Debuff。</summary>
    StatusGained = 5,
    /// <summary>失去 Buff/Debuff。</summary>
    StatusLost = 6,
    /// <summary>NPC 喊话。</summary>
    NpcYell = 7,
    /// <summary>场地机关变化（MapEffect）。</summary>
    MapEffect = 8,
    /// <summary>场内实体生成。</summary>
    ActorCreated = 9,
    /// <summary>副本导演更新。</summary>
    DirectorUpdate = 10,
    /// <summary>阶段超时触发。</summary>
    Timeout = 11
}

/// <summary>声明式机制形状类型（精确对应 6 类核心形状）。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MechanicShapeKind>))]
public enum MechanicShapeKind : byte
{
    /// <summary>圆形。</summary>
    Circle = 0,
    /// <summary>月环。</summary>
    Donut = 1,
    /// <summary>扇形。</summary>
    Cone = 2,
    /// <summary>矩形。</summary>
    Rect = 3,
    /// <summary>十字。</summary>
    Cross = 4,
    /// <summary>真实多边形。</summary>
    Polygon = 5
}

/// <summary>声明式机制动作类型。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MechanicActionKind>))]
public enum MechanicActionKind : byte
{
    /// <summary>危险区域（AOE）。</summary>
    Hazard = 0,
    /// <summary>分摊。</summary>
    Stack = 1,
    /// <summary>分散。</summary>
    Spread = 2,
    /// <summary>踩塔。</summary>
    Tower = 3,
    /// <summary>击退（支持径向/定向）。</summary>
    Knockback = 4,
    /// <summary>凝视背对。</summary>
    Gaze = 5,
    /// <summary>移动到锚点。</summary>
    MoveTo = 6,
    /// <summary>优先转火/打断目标。</summary>
    PriorityTarget = 7,
    /// <summary>全屏伤害减伤提示。</summary>
    RaidwideHint = 8,
    /// <summary>死刑坦克减伤提示。</summary>
    TankBusterHint = 9,
    /// <summary>康复驱散提示。</summary>
    CleanseHint = 10,
    /// <summary>切换阶段。</summary>
    PhaseTransition = 11
}

/// <summary>声明式规则原点来源。</summary>
[JsonConverter(typeof(JsonStringEnumConverter<MechanicOriginSource>))]
public enum MechanicOriginSource : byte
{
    /// <summary>施法者/事件来源实体位置。</summary>
    SourceActor = 0,
    /// <summary>咏唱地面落点（零向量自动回退至来源实体）。</summary>
    CastLocation = 1,
    /// <summary>目标实体位置。</summary>
    TargetActor = 2,
    /// <summary>固定坐标。</summary>
    FixedPoint = 3
}

/// <summary>纯 JSON 声明式副本机制文档（<c>*.mechanics.json</c>）。</summary>
public sealed class DutyMechanicsDocument
{
    /// <summary>schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DutyManifest.CurrentSchemaVersion;

    /// <summary>统一副本键。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>真实 TerritoryId。</summary>
    [JsonPropertyName("territoryId")]
    public uint TerritoryId { get; set; }

    /// <summary>默认场地边界。</summary>
    [JsonPropertyName("defaultArena")]
    public ArenaBoundsDto? DefaultArena { get; set; }

    /// <summary>声明式阶段列表（索引 0 为初始阶段）。</summary>
    [JsonPropertyName("stages")]
    public List<MechanicStageDef> Stages { get; set; } = [];

    /// <summary>跨阶段常驻全局规则列表。</summary>
    [JsonPropertyName("globalRules")]
    public List<MechanicRuleDef> GlobalRules { get; set; } = [];
}

/// <summary>声明式机制阶段定义。</summary>
public sealed class MechanicStageDef
{
    /// <summary>阶段 ID（如 <c>P1</c>、<c>P2</c>）。</summary>
    [JsonPropertyName("stageId")]
    public string StageId { get; set; } = "P1";

    /// <summary>本阶段场地边界覆盖（可选）。</summary>
    [JsonPropertyName("arena")]
    public ArenaBoundsDto? Arena { get; set; }

    /// <summary>本阶段规则列表。</summary>
    [JsonPropertyName("rules")]
    public List<MechanicRuleDef> Rules { get; set; } = [];
}

/// <summary>单条声明式机制规则定义（触发器 + 形状 + 动作）。</summary>
public sealed class MechanicRuleDef
{
    /// <summary>规则稳定唯一标识。</summary>
    [JsonPropertyName("ruleId")]
    public string RuleId { get; set; } = string.Empty;

    /// <summary>触发器配置。</summary>
    [JsonPropertyName("trigger")]
    public MechanicTriggerDef Trigger { get; set; } = new();

    /// <summary>动作类型。</summary>
    [JsonPropertyName("action")]
    public MechanicActionKind Action { get; set; } = MechanicActionKind.Hazard;

    /// <summary>几何形状（危险/塔/分摊/分散使用）。</summary>
    [JsonPropertyName("shape")]
    public MechanicShapeKind Shape { get; set; } = MechanicShapeKind.Circle;

    /// <summary>原点来源。</summary>
    [JsonPropertyName("originSource")]
    public MechanicOriginSource OriginSource { get; set; } = MechanicOriginSource.CastLocation;

    /// <summary>固定原点坐标（当 <see cref="OriginSource"/> 为 FixedPoint 时使用）。</summary>
    [JsonPropertyName("fixedOrigin")]
    public Vec2Dto? FixedOrigin { get; set; }

    /// <summary>多边形顶点（当 <see cref="Shape"/> 为 Polygon 时使用，最多 8 个）。</summary>
    [JsonPropertyName("polygon")]
    public List<Vec2Dto>? Polygon { get; set; }

    /// <summary>主尺寸：半径 / 外半径 / 前向长度 / 击退距离。</summary>
    [JsonPropertyName("param1")]
    public float Param1 { get; set; } = 5f;

    /// <summary>次尺寸：内半径 / 半角弧度 / 半宽。</summary>
    [JsonPropertyName("param2")]
    public float Param2 { get; set; }

    /// <summary>第三尺寸：矩形后向长度。</summary>
    [JsonPropertyName("param3")]
    public float Param3 { get; set; }

    /// <summary>持续或延时结算秒数（事件自带 EndSec 时优先用事件 EndSec）。</summary>
    [JsonPropertyName("durationSec")]
    public float DurationSec { get; set; } = 4f;

    /// <summary>是否使用固定朝向（定向击退 / 定向矩形）。</summary>
    [JsonPropertyName("fixedDirectionRad")]
    public float? FixedDirectionRad { get; set; }

    /// <summary>击退是否为径向（false 表示定向击退）。</summary>
    [JsonPropertyName("isRadial")]
    public bool IsRadial { get; set; } = true;

    /// <summary>击退是否可被防击退免疫。</summary>
    [JsonPropertyName("immuneCanNegate")]
    public bool ImmuneCanNegate { get; set; } = true;

    /// <summary>危险权重。</summary>
    [JsonPropertyName("dangerWeight")]
    public float DangerWeight { get; set; } = 1f;

    /// <summary>提示严重度（1..5）。</summary>
    [JsonPropertyName("severity")]
    public byte Severity { get; set; } = 3;

    /// <summary>优先目标权重（PriorityTarget 用）。</summary>
    [JsonPropertyName("priority")]
    public int Priority { get; set; } = 80;

    /// <summary>目标阶段 ID（PhaseTransition 用）。</summary>
    [JsonPropertyName("targetStageId")]
    public string? TargetStageId { get; set; }

    /// <summary>ASCII 提示或原因编码。</summary>
    [JsonPropertyName("hintCode")]
    public string? HintCode { get; set; }

    /// <summary>仅当激活指定 strategyId 时启用（null/空表示全部攻略通用）。</summary>
    [JsonPropertyName("strategyFilter")]
    public string? StrategyFilter { get; set; }

    /// <summary>小队目标位掩码（默认 255 = 全员 8 人）。</summary>
    [JsonPropertyName("targetPartyMask")]
    public ulong TargetPartyMask { get; set; } = 0xFFUL;

    /// <summary>关联槽位阶段索引（0..7）。</summary>
    [JsonPropertyName("stageIndex")]
    public byte StageIndex { get; set; }

    /// <summary>咏唱结束后在地面残留的持续秒数（&gt; 0 时 <c>CastFinished</c> 转为残留危险而非立即移除）。</summary>
    [JsonPropertyName("persistAfterCastSec")]
    public float PersistAfterCastSec { get; set; }

    /// <summary>收到匹配的 <c>MapEffect</c> 动作/参数 ID 时提前清理该规则的活跃效果（0 表示不启用）。</summary>
    [JsonPropertyName("clearOnMapEffectId")]
    public uint ClearOnMapEffectId { get; set; }

    /// <summary>配合 <see cref="ClearOnMapEffectId"/> 使用的可选副 ID（0 表示匹配任意副 ID）。</summary>
    [JsonPropertyName("clearOnMapEffectSubId")]
    public uint ClearOnMapEffectSubId { get; set; }

    /// <summary>触发后延迟生效秒数（&gt; 0 表示预告型延迟结算机制，不会在预告咏唱结束时被删除）。</summary>
    [JsonPropertyName("delayAfterTriggerSec")]
    public float DelayAfterTriggerSec { get; set; }

    /// <summary>同一 <see cref="SequenceGroup"/> 中每多一条在途预告时扣减的延迟秒数。</summary>
    [JsonPropertyName("sequenceStepDeltaSec")]
    public float SequenceStepDeltaSec { get; set; }

    /// <summary>串行队列分组名（非空时同组按最早结算时刻 FIFO 仅发射队首一条危险，避免互相覆盖成全屏无解）。</summary>
    [JsonPropertyName("sequenceGroup")]
    public string? SequenceGroup { get; set; }

    /// <summary>收到指定 <c>ActionEffect</c>（不限施法实体）时按 FIFO 清理最早一条匹配的活跃效果（0 表示不启用）。</summary>
    [JsonPropertyName("clearOnActionId")]
    public uint ClearOnActionId { get; set; }

    /// <summary>规则生效阶段内一并抑制的通用头顶标点 ID（0 表示不抑制）。</summary>
    [JsonPropertyName("suppressHeadmarkerId")]
    public uint SuppressHeadmarkerId { get; set; }
}

/// <summary>声明式触发器定义。</summary>
public sealed class MechanicTriggerDef
{
    /// <summary>触发器类型。</summary>
    [JsonPropertyName("kind")]
    public MechanicTriggerKind Kind { get; set; } = MechanicTriggerKind.CastStarted;

    /// <summary>主匹配 ID（ActionId / StatusId / IconId / TetherId / YellId / DataId / DirectorUpdateId / MapEffectState）。</summary>
    [JsonPropertyName("id")]
    public uint Id { get; set; }

    /// <summary>可选副匹配值（如 MapEffect Index 或 Status 最小层数）。</summary>
    [JsonPropertyName("subId")]
    public uint SubId { get; set; }

    /// <summary>Timeout 触发器的阶段内超时秒数。</summary>
    [JsonPropertyName("afterSec")]
    public float AfterSec { get; set; }

    /// <summary>可匹配任意目标（Status/Headmarker 过滤）。</summary>
    [JsonPropertyName("selfOnly")]
    public bool SelfOnly { get; set; }
}
