using System.Numerics;
using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay;

/// <summary>
/// 确定性队友对抗扰动规约：
/// 支持注入队友移动迟疑（<see cref="DelayAllySec"/>）、队友错占本机位（<see cref="WrongSlotAllyPos"/>）与
/// 队友中途阵亡触发补位（<see cref="KillAllyAtMs"/>）。
/// </summary>
public sealed class AllyPerturbationSpec
{
    /// <summary>应用时间迟疑扰动的队友站位（留空表示对全部 7 名队友生效）。</summary>
    public PartyPosition? DelayAllyPosition { get; init; }

    /// <summary>队友轨迹延迟秒数（&gt; 0 表示队友走位滞后）。</summary>
    public float DelayAllySec { get; init; }

    /// <summary>错占本机位或指定槽位的队友站位。</summary>
    public PartyPosition? WrongSlotAllyPos { get; init; }

    /// <summary>错占目标坐标（留空时自动抢占本机视角当前记录轨道位置）。</summary>
    public Vector2? WrongSlotOverrideXZ { get; init; }

    /// <summary>错占开始时刻（相对开战毫秒）。</summary>
    public long WrongSlotStartMs { get; init; }

    /// <summary>错占结束时刻（相对开战毫秒，0 或负值表示持续至战斗结束）。</summary>
    public long WrongSlotEndMs { get; init; }

    /// <summary>被强制击杀以验证补位的队友站位。</summary>
    public PartyPosition? KillAllyPosition { get; init; }

    /// <summary>触发队友阵亡的时刻（相对开战毫秒，null 表示不注入阵亡）。</summary>
    public long? KillAllyAtMs { get; init; }
}

/// <summary>单次 FFLogs / 战斗日志闭环回放运行参数。</summary>
public sealed class CombatReplayOptions
{
    /// <summary>本机替身扮演的小队站位（默认 D1）。</summary>
    public PartyPosition PerspectivePosition { get; init; } = PartyPosition.D1;

    /// <summary>可选本机职业覆写（留空则优先使用日志原职业或该站位默认职业）。</summary>
    public JobId? PerspectiveJobId { get; init; }

    /// <summary>直接传入的机制模块实例（优先于 <see cref="ModuleKey"/> 按包加载）。</summary>
    public EncounterModule? ModuleInstance { get; init; }

    /// <summary>目标机制模块键名（从 <c>data/packs/_official/duties/</c> 加载，如 <c>ucob</c>）。</summary>
    public string? ModuleKey { get; init; }

    /// <summary>副本纯数据目录（默认自动探测 <c>data/packs/_official/duties</c>）。</summary>
    public string? DutiesDirectory { get; init; }

    /// <summary>可选用户覆写脚本文件或目录（注入离线 overlay 供 <see cref="EncounterHost"/> 编译执行）。</summary>
    public string? CustomScriptPath { get; init; }

    /// <summary>可选攻略方案选择（含预设 ID 与细粒度选项覆写）。</summary>
    public DutyStrategySelection? StrategySelection { get; init; }

    /// <summary>攻略预设 ID 简写（当 <see cref="StrategySelection"/> 为空时生效）。</summary>
    public string? StrategyPresetId { get; init; }

    /// <summary>仿真步长（毫秒，默认 50ms）。</summary>
    public long StepMs { get; init; } = 50L;

    /// <summary>异步战术求解器虚拟延迟（毫秒，默认 20ms）。</summary>
    public long SimulatedComputeLatencyMs { get; init; } = DeterministicDelayedTacticalExecutor.DefaultSimulatedComputeLatencyMs;

    /// <summary>网络 10Hz + 双向 150ms 延迟仿真配置。</summary>
    public NetworkSimulationProfile NetworkProfile { get; init; } = NetworkSimulationProfile.Standard150Ms;

    /// <summary>是否启用双轨异步求解器（虚拟时钟回放默认 false，避免真实后台线程与虚拟时钟竞态）。</summary>
    public bool AsyncSolverEnabled { get; init; } = false;

    /// <summary>常规跑速（yalms/s，默认 6.0）。</summary>
    public float MoveSpeedYalmsPerSec { get; init; } = 6.0f;

    /// <summary>疾跑跑速（yalms/s，默认 7.8）。</summary>
    public float SprintMoveSpeedYalmsPerSec { get; init; } = 7.8f;

    /// <summary>法系/治疗视角下是否模拟周期读条以统计滑步外打断数。</summary>
    public bool SimulateCasterCasts { get; init; } = true;

    /// <summary>可选确定性队友对抗扰动配置。</summary>
    public AllyPerturbationSpec? Perturbation { get; init; }

    /// <summary>是否采集 2D 轨迹帧快照（用于导出 <c>replay-trace.json</c>）。</summary>
    public bool CaptureFrameTrace { get; init; } = true;

    /// <summary>是否执行稳态 0 B 堆分配探针。</summary>
    public bool MeasureSteadyStateAllocations { get; init; } = true;

    /// <summary>是否启用机制避险接管移动控制（默认 true；设 false 退化为纯视觉辅助）。</summary>
    public bool ControlMovement { get; init; } = true;

    /// <summary>可选本地 FFXIV sqpack 目录（供离线填充真实 Lumina 敌方动作几何）。</summary>
    public string? LuminaSqpackPath { get; init; }

    /// <summary>稳态堆分配探针前的预热帧数。</summary>
    public int SteadyStateWarmupIterations { get; init; } = 64;
}

/// <summary>单次 Boss 技能结算受击或惊险擦边判定记录。</summary>
public sealed record ReplayHitEvent
{
    /// <summary>结算时刻（相对开战毫秒）。</summary>
    [JsonPropertyName("atMs")]
    public long AtMs { get; init; }

    /// <summary>当前阶段 ID。</summary>
    [JsonPropertyName("phase")]
    public string? PhaseId { get; init; }

    /// <summary>技能 ActionId。</summary>
    [JsonPropertyName("actionId")]
    public uint ActionId { get; init; }

    /// <summary>技能名称（ASCII）。</summary>
    [JsonPropertyName("actionName")]
    public string? ActionName { get; init; }

    /// <summary>来源实体 DataId。</summary>
    [JsonPropertyName("sourceDataId")]
    public uint SourceDataId { get; init; }

    /// <summary>是否为不可规避伤害。</summary>
    [JsonPropertyName("isUnavoidable")]
    public bool IsUnavoidable { get; init; }

    /// <summary>是否判定命中。</summary>
    [JsonPropertyName("wasHit")]
    public bool WasHit { get; init; }

    /// <summary>服务端滞后观测玩家 X 坐标。</summary>
    [JsonPropertyName("serverPlayerX")]
    public float ServerPlayerX { get; init; }

    /// <summary>服务端滞后观测玩家 Z 坐标。</summary>
    [JsonPropertyName("serverPlayerZ")]
    public float ServerPlayerZ { get; init; }

    /// <summary>空间安全余量（yalms，负值表示处于危险区内）。</summary>
    [JsonPropertyName("safetyMarginYalms")]
    public float SafetyMarginYalms { get; init; }

    /// <summary>时间安全余量（毫秒，提前到位并稳定保持安全的时长）。</summary>
    [JsonPropertyName("safetyMarginMs")]
    public double SafetyMarginMs { get; init; }

    /// <summary>判定来源说明（ASCII）。</summary>
    [JsonPropertyName("reason")]
    public string Reason { get; init; } = string.Empty;
}

/// <summary>2D 回放画布单帧实体姿态记录。</summary>
public sealed record ReplayActorFramePose(
    [property: JsonPropertyName("id")] long ActorId,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("pos")] string? PartyPosition,
    [property: JsonPropertyName("x")] float X,
    [property: JsonPropertyName("z")] float Z,
    [property: JsonPropertyName("facing")] float FacingRad,
    [property: JsonPropertyName("alive")] bool IsAlive);

/// <summary>2D 回放画布单帧活跃危险原语摘要。</summary>
public sealed record ReplayHazardTraceItem(
    [property: JsonPropertyName("id")] uint Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("x")] float X,
    [property: JsonPropertyName("z")] float Z,
    [property: JsonPropertyName("param1")] float Param1,
    [property: JsonPropertyName("param2")] float Param2,
    [property: JsonPropertyName("facing")] float FacingRad)
{
    [JsonPropertyName("expiresAtMs")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public long? ExpiresAtMs { get; init; }
}

/// <summary>单帧 2D 轨迹快照（供 Trust Studio 2D 画布逐帧回放）。</summary>
public sealed record ReplayFrameSnapshot
{
    /// <summary>帧序号。</summary>
    [JsonPropertyName("frame")]
    public long FrameIndex { get; init; }

    /// <summary>相对开战毫秒。</summary>
    [JsonPropertyName("atMs")]
    public long AtMs { get; init; }

    /// <summary>当前副本阶段 ID。</summary>
    [JsonPropertyName("phase")]
    public string? PhaseId { get; init; }

    /// <summary>当前状态机状态名。</summary>
    [JsonPropertyName("state")]
    public string? StateName { get; init; }

    /// <summary>客户端玩家 X 坐标。</summary>
    [JsonPropertyName("clientX")]
    public float ClientX { get; init; }

    /// <summary>客户端玩家 Z 坐标。</summary>
    [JsonPropertyName("clientZ")]
    public float ClientZ { get; init; }

    /// <summary>10Hz + 150ms 滞后服务端玩家 X 坐标。</summary>
    [JsonPropertyName("serverX")]
    public float ServerX { get; init; }

    /// <summary>10Hz + 150ms 滞后服务端玩家 Z 坐标。</summary>
    [JsonPropertyName("serverZ")]
    public float ServerZ { get; init; }

    /// <summary>当前微观移动目标 X（无请求时 null）。</summary>
    [JsonPropertyName("targetX")]
    public float? MoveTargetX { get; init; }

    /// <summary>当前微观移动目标 Z（无请求时 null）。</summary>
    [JsonPropertyName("targetZ")]
    public float? MoveTargetZ { get; init; }

    /// <summary>当前是否处于疾跑状态。</summary>
    [JsonPropertyName("sprint")]
    public bool SprintActive { get; init; }

    /// <summary>当前帧活跃脚本耗时（微秒）。</summary>
    [JsonPropertyName("scriptUs")]
    public long ScriptFrameUs { get; init; }

    /// <summary>当前帧队友与 Boss 姿态集合。</summary>
    [JsonPropertyName("actors")]
    public IReadOnlyList<ReplayActorFramePose> Actors { get; init; } = [];

    /// <summary>当前帧活跃危险原语集合。</summary>
    [JsonPropertyName("hazards")]
    public IReadOnlyList<ReplayHazardTraceItem> Hazards { get; init; } = [];
}

/// <summary>单次闭环回放的核心量化指标汇总。</summary>
public sealed record CombatReplayMetrics
{
    /// <summary>可规避受击次数。</summary>
    [JsonPropertyName("avoidableHits")]
    public int AvoidableHits { get; init; }

    /// <summary>不可规避受击次数（全屏/必吃点名）。</summary>
    [JsonPropertyName("unavoidableHits")]
    public int UnavoidableHits { get; init; }

    /// <summary>全过程最小时间安全余量（毫秒）。</summary>
    [JsonPropertyName("minSafetyMarginMs")]
    public double MinSafetyMarginMs { get; init; }

    /// <summary>全过程最小空间安全余量（yalms）。</summary>
    [JsonPropertyName("minSafetyMarginYalms")]
    public float MinSafetyMarginYalms { get; init; }

    /// <summary>离开主 Boss Hitbox + 3.0y 输出圈的累计秒数。</summary>
    [JsonPropertyName("meleeOutOfRangeSec")]
    public double MeleeOutOfRangeSec { get; init; }

    /// <summary>存在可选中 Boss 的累计战斗秒数。</summary>
    [JsonPropertyName("bossTargetableSec")]
    public double BossTargetableSec { get; init; }

    /// <summary>近战输出圈保持率（0.0..1.0）。</summary>
    [JsonPropertyName("meleeUptimeRatio")]
    public double MeleeUptimeRatio { get; init; }

    /// <summary>法系/治疗因超滑步移动导致的模拟读条打断数。</summary>
    [JsonPropertyName("casterInterruptedCount")]
    public int CasterInterruptedCount { get; init; }

    /// <summary>本机累计移动总距离（yalms）。</summary>
    [JsonPropertyName("totalMoveDistanceYalms")]
    public double TotalMoveDistanceYalms { get; init; }

    /// <summary>疾跑激活次数。</summary>
    [JsonPropertyName("sprintActivationCount")]
    public int SprintActivationCount { get; init; }

    /// <summary>疾跑 63s 硬窗口预留违例次数。</summary>
    [JsonPropertyName("sprintReservationViolations")]
    public int SprintReservationViolations { get; init; }

    /// <summary>机制脚本平均单帧耗时（微秒）。</summary>
    [JsonPropertyName("avgScriptFrameUs")]
    public double AvgScriptFrameUs { get; init; }

    /// <summary>机制脚本峰值单帧耗时（微秒）。</summary>
    [JsonPropertyName("maxScriptFrameUs")]
    public long MaxScriptFrameUs { get; init; }

    /// <summary>稳态单帧堆分配字节数（验收目标为 0 B）。</summary>
    [JsonPropertyName("steadyStateAllocBytes")]
    public long SteadyStateAllocBytes { get; init; }

    /// <summary>累计发往服务端的 10Hz 位置数据包总数。</summary>
    [JsonPropertyName("totalPositionPackets")]
    public int TotalPositionPackets { get; init; }

    /// <summary>最大客户端-服务端位置滞后（yalms）。</summary>
    [JsonPropertyName("maxPositionLagYalms")]
    public float MaxPositionLagYalms { get; init; }

    /// <summary>异步延迟求解器成功交付方案数。</summary>
    [JsonPropertyName("asyncCompletedSolves")]
    public long AsyncCompletedSolves { get; init; }
}

/// <summary>单次 Trust 闭环回放的完整结构化报告。</summary>
public sealed class CombatReplayReport
{
    /// <summary>战斗唯一标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>激活的机制模块键名。</summary>
    [JsonPropertyName("moduleKey")]
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>游戏区域 TerritoryId。</summary>
    [JsonPropertyName("territoryId")]
    public uint TerritoryId { get; init; }

    /// <summary>扮演的小队站位。</summary>
    [JsonPropertyName("perspectivePosition")]
    public string PerspectivePosition { get; init; } = string.Empty;

    /// <summary>扮演的职业名称。</summary>
    [JsonPropertyName("perspectiveJob")]
    public string PerspectiveJob { get; init; } = string.Empty;

    /// <summary>生效的攻略预设 ID。</summary>
    [JsonPropertyName("strategyPresetId")]
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>回放总时长（毫秒）。</summary>
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; init; }

    /// <summary>回放总帧数。</summary>
    [JsonPropertyName("totalFrames")]
    public long TotalFrames { get; init; }

    /// <summary>机制模块是否发生耗时或异常熔断。</summary>
    [JsonPropertyName("isModuleTripped")]
    public bool IsModuleTripped { get; init; }

    /// <summary>熔断原因说明。</summary>
    [JsonPropertyName("tripReason")]
    public string? TripReason { get; init; }

    /// <summary>依次访问过的副本阶段列表。</summary>
    [JsonPropertyName("visitedPhases")]
    public IReadOnlyList<string> VisitedPhases { get; init; } = [];

    /// <summary>核心量化指标。</summary>
    [JsonPropertyName("metrics")]
    public CombatReplayMetrics Metrics { get; init; } = new();

    /// <summary>技能结算判定事件明细。</summary>
    [JsonPropertyName("hitEvents")]
    public IReadOnlyList<ReplayHitEvent> HitEvents { get; init; } = [];

    /// <summary>按需采集的 2D 帧轨迹快照。</summary>
    [JsonPropertyName("frameTrace")]
    public IReadOnlyList<ReplayFrameSnapshot> FrameTrace { get; init; } = [];

    /// <summary>统一四轴自动化评测报告（机制零失误、输出保持、极速转火、移动精简与位移收益）。</summary>
    [JsonPropertyName("fourAxisReport")]
    public FourAxisEvaluationReport? FourAxisReport { get; init; }

    /// <summary>内部记录的回放阶段/决策事件，用于生成标准 <c>combat-log-v1</c> 日志。</summary>
    [JsonIgnore]
    internal IReadOnlyList<ReplayLogAuditEntry> AuditEntries { get; init; } = [];
}

/// <summary>内部审计事件记录（用于回放结束后输出标准 <c>combat-log-v1</c> JSONL）。</summary>
internal sealed record ReplayLogAuditEntry(
    long AtMs,
    long FrameIndex,
    string Level,
    string Category,
    string EventId,
    string? PhaseId,
    long PhaseElapsedMs,
    string Source,
    string? Message,
    IReadOnlyDictionary<string, object?> Fields);
