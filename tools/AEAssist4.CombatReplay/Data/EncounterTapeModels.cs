using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatReplay.Waymarks;

namespace AEAssist4.CombatReplay.Data;

/// <summary>回放数据忠实度等级。</summary>
public enum ReplayFidelityTier : byte
{
    /// <summary>L1：源自本地完整 <c>combat-log-v1</c> 真机日志（含 EventObj / MapEffect / Headmarker / NpcYell）。</summary>
    L1CombatLogFull = 0,

    /// <summary>L2：源自 FFLogs v2 并经副本专属反推合成器补齐关键客户端信号。</summary>
    L2FflogsSynthesized = 1,

    /// <summary>L3：仅使用 FFLogs v2 核心事件流（读条/结算/状态/坐标/转阶段）。</summary>
    L3FflogsCore = 2,
}

/// <summary>无死亡替身匹配级别。</summary>
public enum SubstitutionFidelity : byte
{
    /// <summary>同职业 0 死亡精准替换。</summary>
    ExactJob = 0,

    /// <summary>同子职能 0 死亡跨职业替换（如画家替召唤）。</summary>
    SameSubRole = 1,

    /// <summary>同大职能 0 死亡跨子职能替换（T/H/D）。</summary>
    SameRole = 2,

    /// <summary>用户显式指定替换目标。</summary>
    Explicit = 3,

    /// <summary>跨大职能兜底替换（无同职能可用目标时）。</summary>
    CrossRole = 4,
}

/// <summary>子职能分类（用于跨职业 0 死亡替身匹配）。</summary>
public enum JobSubRole : byte
{
    /// <summary>未知。</summary>
    None = 0,

    /// <summary>主坦 MT。</summary>
    MainTank = 1,

    /// <summary>副坦 ST。</summary>
    OffTank = 2,

    /// <summary>纯治疗 H1。</summary>
    PureHealer = 3,

    /// <summary>盾治疗 H2。</summary>
    BarrierHealer = 4,

    /// <summary>近战 DPS。</summary>
    MeleeDps = 5,

    /// <summary>物理远程 DPS。</summary>
    PhysicalRanged = 6,

    /// <summary>魔法远程 DPS。</summary>
    MagicRanged = 7,
}

/// <summary>FFLogs / 回放剧本中的转阶段标记。</summary>
public sealed record PhaseTransitionMarker(
    [property: JsonPropertyName("phaseId")] int PhaseId,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("atMs")] long AtMs,
    [property: JsonPropertyName("hpPercent")] float? HpPercent = null);

/// <summary>真实队友施放的团辅增益窗口（按 FFLogs 原始时间戳记录）。</summary>
public sealed record RaidBuffWindow(
    [property: JsonPropertyName("statusId")] uint StatusId,
    [property: JsonPropertyName("actionId")] uint ActionId,
    [property: JsonPropertyName("name")] string Name,
    [property: JsonPropertyName("sourceActorId")] long SourceActorId,
    [property: JsonPropertyName("sourcePartyPosition")] string SourcePartyPosition,
    [property: JsonPropertyName("startMs")] long StartMs,
    [property: JsonPropertyName("endMs")] long EndMs,
    [property: JsonPropertyName("damageMultiplier")] float DamageMultiplier,
    [property: JsonPropertyName("isTargetDebuff")] bool IsTargetDebuff = false);

/// <summary>坐标标定结果报告（不依赖场地标点即可独立完成标定）。</summary>
public sealed record ArenaCalibrationReport
{
    /// <summary>检测到的坐标缩放系数（常规为 1.0 或 0.01）。</summary>
    [JsonPropertyName("coordScale")]
    public float CoordScale { get; init; } = 1.0f;

    /// <summary>校准前估算的 X 质心。</summary>
    [JsonPropertyName("rawCentroidX")]
    public float RawCentroidX { get; init; }

    /// <summary>校准前估算的 Z 质心。</summary>
    [JsonPropertyName("rawCentroidZ")]
    public float RawCentroidZ { get; init; }

    /// <summary>施加的 X 平移偏移量。</summary>
    [JsonPropertyName("offsetX")]
    public float OffsetX { get; init; }

    /// <summary>施加的 Z 平移偏移量。</summary>
    [JsonPropertyName("offsetZ")]
    public float OffsetZ { get; init; }

    /// <summary>目标标准场地中心 X。</summary>
    [JsonPropertyName("targetCenterX")]
    public float TargetCenterX { get; init; }

    /// <summary>目标标准场地中心 Z。</summary>
    [JsonPropertyName("targetCenterZ")]
    public float TargetCenterZ { get; init; }

    /// <summary>标定置信度（0.0..1.0）。</summary>
    [JsonPropertyName("confidence")]
    public float Confidence { get; init; }

    /// <summary>标定来源说明。</summary>
    [JsonPropertyName("source")]
    public string Source { get; init; } = "centroid";

    /// <summary>若存在可选场地标点，记录标点质心与标定后场地中心的偏差（yalms）。</summary>
    [JsonPropertyName("waymarkCrossCheckErrorYalms")]
    public float? WaymarkCrossCheckErrorYalms { get; init; }

    /// <summary>采样点数量。</summary>
    [JsonPropertyName("sampleCount")]
    public int SampleCount { get; init; }
}

/// <summary>单个候选替换玩家（用于 0 死亡自动甄选）。</summary>
public sealed record SubstitutionCandidate
{
    /// <summary>原始日志 ActorId。</summary>
    [JsonPropertyName("actorId")]
    public long ActorId { get; init; }

    /// <summary>玩家显示名。</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>职业 ID。</summary>
    [JsonPropertyName("jobId")]
    public JobId JobId { get; init; }

    /// <summary>职能角色。</summary>
    [JsonPropertyName("role")]
    public JobRole Role { get; init; }

    /// <summary>子职能。</summary>
    [JsonPropertyName("subRole")]
    public JobSubRole SubRole { get; init; }

    /// <summary>推断的小队位置（MT..D4）。</summary>
    [JsonPropertyName("partyPosition")]
    public PartyPosition PartyPosition { get; init; }

    /// <summary>阵亡次数。</summary>
    [JsonPropertyName("deathCount")]
    public int DeathCount { get; init; }

    /// <summary>有效事件时间跨度占整场战斗时长的比例（0.0..1.0）。</summary>
    [JsonPropertyName("activeTimeRatio")]
    public double ActiveTimeRatio { get; init; }

    /// <summary>施法总事件数。</summary>
    [JsonPropertyName("castCount")]
    public int CastCount { get; init; }

    /// <summary>坐标采样点数。</summary>
    [JsonPropertyName("waypointCount")]
    public int WaypointCount { get; init; }

    /// <summary>是否满足 0 死亡且全程在场硬门禁。</summary>
    [JsonPropertyName("isEligible")]
    public bool IsEligible { get; init; }

    /// <summary>不满足硬门禁时的原因说明。</summary>
    [JsonPropertyName("disqualifyReason")]
    public string? DisqualifyReason { get; init; }
}

/// <summary>原 0 死亡被替换真人的只读对照基准（HumanGhost）。</summary>
public sealed record HumanGhostReference
{
    /// <summary>原始 ActorId。</summary>
    [JsonPropertyName("actorId")]
    public long ActorId { get; init; }

    /// <summary>原始玩家名。</summary>
    [JsonPropertyName("name")]
    public string Name { get; init; } = string.Empty;

    /// <summary>原始职业 ID。</summary>
    [JsonPropertyName("jobId")]
    public JobId JobId { get; init; }

    /// <summary>原始站位。</summary>
    [JsonPropertyName("partyPosition")]
    public PartyPosition PartyPosition { get; init; }

    /// <summary>原始施法事件数（估算 GCD 与能力技）。</summary>
    [JsonPropertyName("totalCastCount")]
    public int TotalCastCount { get; init; }

    /// <summary>原始估算 GCD 数。</summary>
    [JsonPropertyName("estimatedGcdCount")]
    public int EstimatedGcdCount { get; init; }

    /// <summary>原始活跃时间覆盖率。</summary>
    [JsonPropertyName("estimatedUptimeRatio")]
    public double EstimatedUptimeRatio { get; init; }

    /// <summary>原始总移动距离（yalms）。</summary>
    [JsonPropertyName("totalMoveDistanceYalms")]
    public double TotalMoveDistanceYalms { get; init; }

    /// <summary>原始落在队友团辅窗口内的施法占比。</summary>
    [JsonPropertyName("castsInRaidBuffRatio")]
    public double CastsInRaidBuffRatio { get; init; }

    /// <summary>原始轨迹采样点（非序列化时可由轨道直接读取）。</summary>
    [JsonIgnore]
    public ReplayActorTrack? OriginalTrack { get; init; }

    /// <summary>原始施法事件序列（用于 Gantt Ghost 轨）。</summary>
    [JsonPropertyName("castEvents")]
    public IReadOnlyList<GhostCastEntry> CastEvents { get; init; } = [];
}

/// <summary>HumanGhost 单条施法记录。</summary>
public sealed record GhostCastEntry(
    [property: JsonPropertyName("atMs")] long AtMs,
    [property: JsonPropertyName("actionId")] uint ActionId,
    [property: JsonPropertyName("label")] string? Label,
    [property: JsonPropertyName("inRaidBuff")] bool InRaidBuff);

/// <summary>替身目标选择结果。</summary>
public sealed record SubstitutionDecision
{
    /// <summary>选中的替换目标候选人。</summary>
    [JsonPropertyName("target")]
    public SubstitutionCandidate Target { get; init; } = new();

    /// <summary>替身实际使用的职业 ID。</summary>
    [JsonPropertyName("substituteJobId")]
    public JobId SubstituteJobId { get; init; }

    /// <summary>匹配级别。</summary>
    [JsonPropertyName("fidelity")]
    public SubstitutionFidelity Fidelity { get; init; }

    /// <summary>是否为跨职业替身仿真。</summary>
    [JsonPropertyName("isCrossJob")]
    public bool IsCrossJob => Target.JobId != SubstituteJobId;

    /// <summary>若强制选择了有死亡记录的目标，记录告警文本。</summary>
    [JsonPropertyName("dirtyReplayWarning")]
    public string? DirtyReplayWarning { get; init; }

    /// <summary>HumanGhost 对照基准。</summary>
    [JsonIgnore]
    public HumanGhostReference Ghost { get; init; } = new();
}

/// <summary>回放忠实度与缺失信号透明度报告。</summary>
public sealed record FidelityReport
{
    /// <summary>忠实度分级。</summary>
    [JsonPropertyName("tier")]
    public ReplayFidelityTier Tier { get; init; } = ReplayFidelityTier.L3FflogsCore;

    /// <summary>本次反推合成的事件数量。</summary>
    [JsonPropertyName("synthesizedEventCount")]
    public int SynthesizedEventCount { get; init; }

    /// <summary>合成事件类别摘要。</summary>
    [JsonPropertyName("synthesizedBreakdown")]
    public IReadOnlyDictionary<string, int> SynthesizedBreakdown { get; init; } = new Dictionary<string, int>();

    /// <summary>本场已具备输入信号的模块组件。</summary>
    [JsonPropertyName("activeModuleComponents")]
    public IReadOnlyList<string> ActiveModuleComponents { get; init; } = [];

    /// <summary>FFLogs 未提供且未被反推补齐的客户端专有信号类别。</summary>
    [JsonPropertyName("unsatisfiedClientOnlyComponents")]
    public IReadOnlyList<string> UnsatisfiedClientOnlyComponents { get; init; } = [];
}

/// <summary>
/// 标准化战斗剧本（<c>EncounterTape</c> v1）：
/// 收口 FFLogs v2 与 <c>combat-log-v1</c> 双输入源，封装坐标标定、可选场地标点、转阶段、
/// 真实队友团辅窗口、0 死亡候选人清单与忠实度报告，供三引擎闭环仿真与 Studio 统一消费。
/// </summary>
public sealed class EncounterTape
{
    /// <summary>剧本格式版本号。</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>规范化副本短键（如 ucob/uwu/tea/dsr/top/fru）。</summary>
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>底层统一回放时间线。</summary>
    public required ReplayFightTimeline Timeline { get; init; }

    /// <summary>坐标标定报告。</summary>
    public ArenaCalibrationReport Calibration { get; init; } = new();

    /// <summary>可选场地标点（无标点时为 <see cref="WaymarkPresetDocument.Empty"/>）。</summary>
    public WaymarkPresetDocument? Waymarks { get; init; }

    /// <summary>标点解析来源（如 built-in / user-override / explicit-json / none）。</summary>
    public string WaymarkSource { get; init; } = "none";

    /// <summary>转阶段边界标记。</summary>
    public IReadOnlyList<PhaseTransitionMarker> PhaseTransitions { get; init; } = [];

    /// <summary>真实队友施放的团辅窗口列表。</summary>
    public IReadOnlyList<RaidBuffWindow> PartyRaidBuffs { get; init; } = [];

    /// <summary>全场玩家候选替身评估表。</summary>
    public IReadOnlyList<SubstitutionCandidate> EligibleTargets { get; init; } = [];

    /// <summary>数据忠实度与缺失信号报告。</summary>
    public FidelityReport Fidelity { get; init; } = new();
}
