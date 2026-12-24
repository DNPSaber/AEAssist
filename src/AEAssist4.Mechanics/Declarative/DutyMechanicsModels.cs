using System.Numerics;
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
    PhaseTransition = 11,
    /// <summary>动态生成非平面交互物/弹跳垫/状态圈。</summary>
    SpawnAffordance = 12,
    /// <summary>切换指定平台岛屿的可通行状态。</summary>
    IslandToggle = 13,
    /// <summary>要求或禁止特定遍历状态/所在岛屿。</summary>
    RequireState = 14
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

    /// <summary>全副本遍历状态与游戏 StatusId 绑定列表（可选）。</summary>
    [JsonPropertyName("stateBindings")]
    public List<StateBindingDef>? StateBindings { get; set; }

    /// <summary>全副本离散平台岛屿定义列表（可选）。</summary>
    [JsonPropertyName("islands")]
    public List<PlatformIslandDef>? Islands { get; set; }

    /// <summary>全副本非平面交互物/特殊技能定义列表（可选）。</summary>
    [JsonPropertyName("affordances")]
    public List<AffordanceDef>? Affordances { get; set; }
}

/// <summary>遍历状态掩码位与游戏内 StatusId 的声明式绑定定义。</summary>
public sealed class StateBindingDef
{
    /// <summary>目标遍历状态位。</summary>
    [JsonPropertyName("state")]
    public TraversalStateMask State { get; set; }

    /// <summary>对应的游戏 StatusId。</summary>
    [JsonPropertyName("statusId")]
    public uint StatusId { get; set; }
}

/// <summary>声明式离散平台岛屿定义（支持多层高度与 MapEffect 启停）。</summary>
public sealed class PlatformIslandDef
{
    /// <summary>岛屿编号（0..11）。</summary>
    [JsonPropertyName("islandId")]
    public byte IslandId { get; set; }

    /// <summary>本岛屿二维边界。</summary>
    [JsonPropertyName("arena")]
    public ArenaBoundsDto? Arena { get; set; }

    /// <summary>平台基准高度 Y（雅尔姆）。</summary>
    [JsonPropertyName("elevationY")]
    public float ElevationY { get; set; }

    /// <summary>高度归属判定容差（雅尔姆）。</summary>
    [JsonPropertyName("elevationToleranceY")]
    public float ElevationToleranceY { get; set; } = PlatformIslandSpec.DefaultElevationToleranceY;

    /// <summary>进入阶段时初始是否可行走。</summary>
    [JsonPropertyName("initiallyWalkable")]
    public bool InitiallyWalkable { get; set; } = true;

    /// <summary>可选 MapEffect 翻转开关状态 ID（0 表示不启用通用翻转）。</summary>
    [JsonPropertyName("toggleMapEffectId")]
    public uint ToggleMapEffectId { get; set; }

    /// <summary>可选 MapEffect 索引过滤（null 表示任意索引）。</summary>
    [JsonPropertyName("toggleMapEffectSubId")]
    public uint? ToggleMapEffectSubId { get; set; }

    /// <summary>收到该 MapEffect 状态值时启用本岛屿（0 表示不启用）。</summary>
    [JsonPropertyName("enableState")]
    public uint EnableState { get; set; }

    /// <summary>收到该 MapEffect 状态值时禁用/塌陷本岛屿（0 表示不启用）。</summary>
    [JsonPropertyName("disableState")]
    public uint DisableState { get; set; }
}

/// <summary>声明式非平面交互物/弹跳垫/传送门/特殊技能定义。</summary>
public sealed class AffordanceDef
{
    /// <summary>交互物稳定 ID。</summary>
    [JsonPropertyName("id")]
    public uint Id { get; set; }

    /// <summary>触发方式。</summary>
    [JsonPropertyName("triggerKind")]
    public AffordanceTriggerKind TriggerKind { get; set; } = AffordanceTriggerKind.WalkInZone;

    /// <summary>状态掩码操作类型。</summary>
    [JsonPropertyName("stateOp")]
    public AffordanceStateOp StateOp { get; set; } = AffordanceStateOp.None;

    /// <summary>位移弹射模式。</summary>
    [JsonPropertyName("launchMode")]
    public AffordanceLaunchMode LaunchMode { get; set; } = AffordanceLaunchMode.None;

    /// <summary>起点岛屿 ID（默认 255 = 任意岛屿）。</summary>
    [JsonPropertyName("fromIslandId")]
    public byte FromIslandId { get; set; } = HazardStateCondition.AnyIsland;

    /// <summary>目标岛屿 ID（默认 255 = 保持当前岛屿）。</summary>
    [JsonPropertyName("toIslandId")]
    public byte ToIslandId { get; set; } = HazardStateCondition.AnyIsland;

    /// <summary>静态触发点 XZ 坐标。</summary>
    [JsonPropertyName("triggerXZ")]
    public Vec2Dto? TriggerXZ { get; set; }

    /// <summary>触发有效半径（雅尔姆）。</summary>
    [JsonPropertyName("triggerRadius")]
    public float TriggerRadius { get; set; } = 2.0f;

    /// <summary>落点 XZ 坐标。</summary>
    [JsonPropertyName("landingXZ")]
    public Vec2Dto? LandingXZ { get; set; }

    /// <summary>定向/径向弹射距离（雅尔姆）。</summary>
    [JsonPropertyName("launchDistance")]
    public float LaunchDistance { get; set; }

    /// <summary>起点高度 Y（可选；null 表示未指定，0 表示真实高度 Y = 0）。</summary>
    [JsonPropertyName("startY")]
    public float? StartY { get; set; }

    /// <summary>终点高度 Y（可选；null 表示未指定，0 表示真实高度 Y = 0）。</summary>
    [JsonPropertyName("endY")]
    public float? EndY { get; set; }

    /// <summary>弹跳抛物线额外抬升高度（可选）。</summary>
    [JsonPropertyName("arcApexLiftY")]
    public float ArcApexLiftY { get; set; }

    /// <summary>动态追踪的 NPC/实体 DataId（0 表示非动态实体）。</summary>
    [JsonPropertyName("actorDataId")]
    public uint ActorDataId { get; set; }

    /// <summary>动态追踪的 EventObj DataId（0 表示非动态场景物件）。</summary>
    [JsonPropertyName("eventObjDataId")]
    public uint EventObjDataId { get; set; }

    /// <summary>动态场景物件消失判定的 EventState 状态值（默认 7）。</summary>
    [JsonPropertyName("despawnEventState")]
    public byte DespawnEventState { get; set; } = 7;

    /// <summary>副本特殊技能 0-based 槽位（0 = 槽位 1，1 = 槽位 2）。</summary>
    [JsonPropertyName("dutyActionSlot")]
    public byte DutyActionSlot { get; set; }

    /// <summary>副本特殊技能 ActionId。</summary>
    [JsonPropertyName("dutyActionId")]
    public uint DutyActionId { get; set; }

    /// <summary>触发前必须具备的遍历状态位掩码。</summary>
    [JsonPropertyName("requiredEntryState")]
    public TraversalStateMask RequiredEntryState { get; set; } = TraversalStateMask.None;

    /// <summary>触发时是否需要静止。</summary>
    [JsonPropertyName("requiresStillness")]
    public bool RequiresStillness { get; set; }

    /// <summary>变更的遍历状态位掩码。</summary>
    [JsonPropertyName("stateDelta")]
    public TraversalStateMask StateDelta { get; set; } = TraversalStateMask.None;

    /// <summary>赋予状态的持续秒数（0 表示不限时）。</summary>
    [JsonPropertyName("grantedDurationSec")]
    public float GrantedDurationSec { get; set; }

    /// <summary>触发僵直/锁定秒数。</summary>
    [JsonPropertyName("lockoutSec")]
    public float LockoutSec { get; set; }

    /// <summary>空中飞行/传送耗时秒数。</summary>
    [JsonPropertyName("flightSec")]
    public float FlightSec { get; set; }

    /// <summary>是否为一次性消耗品。</summary>
    [JsonPropertyName("isOneShot")]
    public bool IsOneShot { get; set; }

    /// <summary>是否为传送门类型。</summary>
    [JsonPropertyName("isPortal")]
    public bool IsPortal { get; set; }

    /// <summary>转换为运行时值类型 <see cref="AffordanceSpec"/>。</summary>
    public AffordanceSpec ToSpec(
        ulong targetEntityId = 0UL,
        Vector2? overrideTriggerXZ = null,
        float? overrideStartY = null,
        float validFromSec = 0f,
        float validUntilSec = 0f,
        uint? overrideId = null) =>
        new()
        {
            Id = overrideId ?? Id,
            TriggerKind = TriggerKind,
            StateOp = StateOp,
            LaunchMode = LaunchMode,
            FromIslandId = FromIslandId,
            TriggerXZ = overrideTriggerXZ ?? (TriggerXZ?.ToVector2() ?? Vector2.Zero),
            TriggerRadiusYalms = MathF.Max(0.1f, TriggerRadius),
            TargetEntityId = targetEntityId,
            TargetDataId = EventObjDataId != 0u ? EventObjDataId : ActorDataId,
            DutyActionSlot = DutyActionSlot,
            DutyActionId = DutyActionId,
            RequiredEntryStateMask = RequiredEntryState,
            RequiresStillnessToTrigger = RequiresStillness,
            ToIslandId = ToIslandId,
            LandingXZ = LandingXZ?.ToVector2() ?? Vector2.Zero,
            HasLandingXZ = LandingXZ is not null,
            LaunchDistanceYalms = LaunchDistance,
            StartY = overrideStartY ?? StartY ?? 0f,
            HasStartY = overrideStartY.HasValue || StartY.HasValue,
            EndY = EndY ?? 0f,
            HasEndY = EndY.HasValue,
            ArcApexLiftY = ArcApexLiftY,
            StateDeltaMask = StateDelta,
            GrantedStateDurationSec = GrantedDurationSec,
            ActionLockoutSec = LockoutSec,
            FlightDurationSec = FlightSec,
            ValidFromSec = validFromSec,
            ValidUntilSec = validUntilSec,
            IsOneShotConsumable = IsOneShot,
            IsPortal = IsPortal
        };
}

/// <summary>由 MapEffect 触发的阶段场地边界变更定义。</summary>
public sealed class StageArenaChangeDef
{
    /// <summary>触发变更的 MapEffect 状态值（如 <c>0x00020001</c> = 131073）。</summary>
    [JsonPropertyName("mapEffectId")]
    public uint MapEffectId { get; set; }

    /// <summary>触发变更的 MapEffect 索引（null 表示匹配任意索引；0 表示索引 0）。</summary>
    [JsonPropertyName("mapEffectSubId")]
    public uint? MapEffectSubId { get; set; }

    /// <summary>变更后的场地边界。</summary>
    [JsonPropertyName("arena")]
    public ArenaBoundsDto? Arena { get; set; }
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

    /// <summary>本阶段需交由引擎抑制的假读条/无关技能 ActionId 列表（避免自动感知误判为危险）。</summary>
    [JsonPropertyName("suppressActionIds")]
    public List<uint>? SuppressActionIds { get; set; }

    /// <summary>本阶段由 MapEffect 触发的场地边界缩圈/变更列表（可选）。</summary>
    [JsonPropertyName("arenaChanges")]
    public List<StageArenaChangeDef>? ArenaChanges { get; set; }

    /// <summary>本阶段遍历状态与 StatusId 绑定列表（可选）。</summary>
    [JsonPropertyName("stateBindings")]
    public List<StateBindingDef>? StateBindings { get; set; }

    /// <summary>本阶段离散平台岛屿定义列表（可选）。</summary>
    [JsonPropertyName("islands")]
    public List<PlatformIslandDef>? Islands { get; set; }

    /// <summary>本阶段非平面交互物定义列表（可选）。</summary>
    [JsonPropertyName("affordances")]
    public List<AffordanceDef>? Affordances { get; set; }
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

    /// <summary>配合 <see cref="ClearOnMapEffectId"/> 使用的精确副 ID 过滤（null 回退至 <see cref="ClearOnMapEffectSubId"/>；0 表示精确匹配索引 0）。</summary>
    [JsonPropertyName("clearOnMapEffectSubIdFilter")]
    public uint? ClearOnMapEffectSubIdFilter { get; set; }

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

    /// <summary>实时追踪的地面残留区域 EventObj DataId（如 <c>0x1E9E3C</c>，0 表示不启用）。</summary>
    [JsonPropertyName("voidzoneObjectDataId")]
    public uint VoidzoneObjectDataId { get; set; }

    /// <summary>地面残留区域 EventObj 视为消失的 <c>EventState</c> 状态值（默认 7）。</summary>
    [JsonPropertyName("voidzoneDespawnEventState")]
    public byte VoidzoneDespawnEventState { get; set; } = 7;

    /// <summary>实时追踪的移动型实体残留区域 Actor DataId（如 <c>0x3AEC</c>/<c>0x3F47</c>，0 表示不启用）。</summary>
    [JsonPropertyName("voidzoneActorDataId")]
    public uint VoidzoneActorDataId { get; set; }

    /// <summary>击退规则是否为拉近/吸引（true 表示向原点吸引，配合正值 <see cref="Param1"/> 使用）。</summary>
    [JsonPropertyName("isPull")]
    public bool IsPull { get; set; }

    /// <summary>危险原语免疫状态位掩码（任意一位激活时免疫）。</summary>
    [JsonPropertyName("immuneWhenAny")]
    public TraversalStateMask? ImmuneWhenAny { get; set; }

    /// <summary>危险原语条件易伤状态位掩码（仅任意一位激活时受影响）。</summary>
    [JsonPropertyName("vulnerableOnlyWhenAny")]
    public TraversalStateMask? VulnerableOnlyWhenAny { get; set; }

    /// <summary>危险/岛屿切换/状态要求关联的平台岛屿 ID（null 表示全部岛屿）。</summary>
    [JsonPropertyName("islandId")]
    public byte? IslandId { get; set; }

    /// <summary>动态生成交互物定义（<see cref="MechanicActionKind.SpawnAffordance"/> 使用）。</summary>
    [JsonPropertyName("affordance")]
    public AffordanceDef? Affordance { get; set; }

    /// <summary>目标岛屿可通行状态（<see cref="MechanicActionKind.IslandToggle"/> 使用；null 表示翻转当前状态）。</summary>
    [JsonPropertyName("targetIslandWalkable")]
    public bool? TargetIslandWalkable { get; set; }

    /// <summary>要求具备的遍历状态位掩码（<see cref="MechanicActionKind.RequireState"/> 使用）。</summary>
    [JsonPropertyName("requiredState")]
    public TraversalStateMask? RequiredState { get; set; }

    /// <summary>禁止具备的遍历状态位掩码（<see cref="MechanicActionKind.RequireState"/> 使用）。</summary>
    [JsonPropertyName("forbiddenState")]
    public TraversalStateMask? ForbiddenState { get; set; }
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

    /// <summary>可选副匹配值（如 MapEffect Index 或 Status 最小层数；0 表示匹配任意）。</summary>
    [JsonPropertyName("subId")]
    public uint SubId { get; set; }

    /// <summary>可选精确副匹配过滤（null 回退至 <see cref="SubId"/>；0 表示精确匹配索引 0，用于 MECH-015）。</summary>
    [JsonPropertyName("subIdFilter")]
    public uint? SubIdFilter { get; set; }

    /// <summary>Timeout 触发器的阶段内超时秒数。</summary>
    [JsonPropertyName("afterSec")]
    public float AfterSec { get; set; }

    /// <summary>可匹配任意目标（Status/Headmarker 过滤）。</summary>
    [JsonPropertyName("selfOnly")]
    public bool SelfOnly { get; set; }
}
