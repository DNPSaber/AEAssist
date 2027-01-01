using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Adjudication;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;
using AEAssist4.CombatReplay.Data;

namespace AEAssist4.CombatReplay.Engine;

/// <summary>零伤害裁判终止模式。</summary>
public enum AdjudicationMode : byte
{
    /// <summary>遇致死违例记账后继续跑完 P1–P5，一次暴露整场所有问题（默认）。</summary>
    ContinueAndPenalize = 0,

    /// <summary>遇首次致死违例立即终止回放（严格验收模式）。</summary>
    StrictWipeOnFatal = 1,
}

/// <summary>三引擎无伤害闭环回放配置。</summary>
public sealed record TriEngineReplayOptions
{
    /// <summary>期望测试的替身职业（留空则自动沿用所选 0 死亡目标职业）。</summary>
    public JobId? RequestedJobId { get; init; }

    /// <summary>显式指定替换的 ActorId（优先级高于自动 0 死亡匹配）。</summary>
    public long? ExplicitTargetActorId { get; init; }

    /// <summary>显式指定替换的小队站位（MT..D4）。</summary>
    public PartyPosition ExplicitPartyPosition { get; init; } = PartyPosition.None;

    /// <summary>是否启用 Trust Boss 机制自动应对引擎。</summary>
    public bool EnableTrust { get; init; } = true;

    /// <summary>是否启用 ACR 职业循环引擎（需要提供有效 <see cref="AcrDirectory"/>）。</summary>
    public bool EnableAcr { get; init; } = true;

    /// <summary>是否启用 Timeline 职业对策引擎（需要提供副本/职业轴文件）。</summary>
    public bool EnableTimeline { get; init; } = true;

    /// <summary>ACR 包 DLL 目录（如 <c>Output/Release/ACR</c> 或用户可写外部 ACR 目录）。</summary>
    public string? AcrDirectory { get; init; }

    /// <summary>可选内置只读 ACR 根目录（当 <see cref="AcrDirectory"/> 为用户目录时作为底座，用户同名包优先覆盖）。</summary>
    public string? BundledAcrDirectory { get; init; }

    /// <summary>可选指定 ACR RotationId（如 <c>AEAssist.ACR.PictomancerAI</c>）。</summary>
    public string? RotationId { get; init; }

    /// <summary>可选副本时间轴 JSON 文本或文件路径。</summary>
    public string? EncounterTimelineJson { get; init; }

    /// <summary>可选职业时间轴 JSON 文本或文件路径。</summary>
    public string? JobTimelineJson { get; init; }

    /// <summary>可选 Trust 机制模块实例（优先于包目录加载）。</summary>
    public EncounterModule? ModuleInstance { get; init; }

    /// <summary>Trust 机制模块键名。</summary>
    public string? ModuleKey { get; init; }

    /// <summary>副本纯数据目录（默认自动探测 <c>data/packs/_official/duties</c>）。</summary>
    public string? DutiesDirectory { get; init; }

    /// <summary>可选本地 FFXIV sqpack 目录（供离线填充真实 Lumina 敌方动作几何）。</summary>
    public string? LuminaSqpackPath { get; init; }

    /// <summary>可选机制位移执行策略覆写（为空时使用宿主默认 Conservative）。</summary>
    public MobilityExecutionPolicy? MobilityPolicy { get; init; }

    /// <summary>是否启用 DutyFlow 非首领战斗贴近（默认 false，保持机制避险隔离评估）。</summary>
    public bool EnableDutyFlowApproach { get; init; }

    /// <summary>是否在战斗中目标超出攻击距离时自动回贴（默认 true，对应 <c>MechanicsSettings.AutoApproachTargetInCombat</c>）。</summary>
    public bool AutoApproachTargetInCombat { get; init; } = true;

    /// <summary>是否启用基于时间轴与攻略 JSON 的阶段编排预站位（默认 true，对应 <c>MechanicsSettings.EnableTimelineChoreography</c>）。</summary>
    public bool EnableTimelineChoreography { get; init; } = true;

    /// <summary>可选用户覆写脚本目录（仅服务端受控传入）。</summary>
    public string? CustomScriptPath { get; init; }

    /// <summary>机制攻略预设 ID。</summary>
    public string? StrategyPresetId { get; init; }

    /// <summary>细粒度攻略选择。</summary>
    public DutyStrategySelection? StrategySelection { get; init; }

    /// <summary>是否强制关闭标点（验证无标点零影响运行）。</summary>
    public bool DisableWaymarks { get; init; }

    /// <summary>仿真步长（毫秒，默认 50ms；高保真模式覆盖为 17ms）。</summary>
    public long StepMs { get; init; } = 50L;

    /// <summary>高保真模式默认仿真步长（毫秒，约 60Hz）。</summary>
    public const long HighFidelityStepMs = 17L;

    /// <summary>高保真模式停步冲刷延迟帧数。</summary>
    public const int HighFidelityStopFlushFrames = 2;

    /// <summary>是否启用高保真 60Hz 回放模式（StepMs=17ms、2 帧停步冲刷延迟、移除滑步窗外压制掩蔽）。</summary>
    public bool HighFidelity { get; init; }

    /// <summary>停步冲刷延迟帧数（默认 0；高保真模式默认为 2 帧）。</summary>
    public int StopFlushFrames { get; init; }

    /// <summary>解析当前配置实际生效的仿真步长（毫秒）。</summary>
    public long ResolveEffectiveStepMs() =>
        Math.Max(10L, HighFidelity ? HighFidelityStepMs : StepMs);

    /// <summary>解析当前配置实际生效的停步冲刷延迟帧数。</summary>
    public int ResolveEffectiveStopFlushFrames() =>
        StopFlushFrames > 0 ? StopFlushFrames : (HighFidelity ? HighFidelityStopFlushFrames : 0);

    /// <summary>最多仿真时长（毫秒，0 表示跑完剧本全长）。</summary>
    public long MaxSimDurationMs { get; init; }

    /// <summary>异步求解虚拟延迟（毫秒）。</summary>
    public long SimulatedComputeLatencyMs { get; init; } = DeterministicDelayedTacticalExecutor.DefaultSimulatedComputeLatencyMs;

    /// <summary>10Hz + 150ms 网络量化模型。</summary>
    public NetworkSimulationProfile NetworkProfile { get; init; } = NetworkSimulationProfile.Standard150Ms;

    /// <summary>是否开启异步求解器（离线虚拟时钟回放默认同步求解，保证并行评测 100% 确定性；可用 <c>--async-solver</c> 显式开启）。</summary>
    public bool AsyncSolverEnabled { get; init; } = false;

    /// <summary>是否开启真机录制决策对照模式（汇总 <see cref="LiveParitySummary"/>）。</summary>
    public bool DiffLive { get; init; }

    /// <summary>裁判模式（默认遇致死继续记账）。</summary>
    public AdjudicationMode AdjudicationMode { get; init; } = AdjudicationMode.ContinueAndPenalize;

    /// <summary>可选确定性队友对抗扰动。</summary>
    public AllyPerturbationSpec? Perturbation { get; init; }

    /// <summary>是否记录 2D 帧轨迹与 HumanGhost 姿态（供 Studio 回放）。</summary>
    public bool CaptureFrameTrace { get; init; } = true;

    /// <summary>轨迹抽样间隔（每 N 帧记 1 帧，默认 2 = 100ms 抽样控体积）。</summary>
    public int TraceSampleEveryTicks { get; init; } = 2;
}

/// <summary>单条 Gantt 异常或关键事件标记（支持 Studio 点击跳帧）。</summary>
public sealed record AnomalyMarker(
    [property: JsonPropertyName("atMs")] long AtMs,
    [property: JsonPropertyName("category")] string Category,
    [property: JsonPropertyName("severity")] string Severity,
    [property: JsonPropertyName("summary")] string Summary,
    [property: JsonPropertyName("playerX")] float PlayerX,
    [property: JsonPropertyName("playerZ")] float PlayerZ,
    [property: JsonPropertyName("ghostX")] float GhostX,
    [property: JsonPropertyName("ghostZ")] float GhostZ);

/// <summary>零伤害四维量化评分卡。</summary>
public sealed record FourDimScorecard
{
    /// <summary>维度①：可规避非预期受击次数（硬门禁）。</summary>
    [JsonPropertyName("unplannedHits")]
    public int UnplannedHits { get; init; }

    /// <summary>维度①：致死违例次数。</summary>
    [JsonPropertyName("fatalViolations")]
    public int FatalViolations { get; init; }

    /// <summary>维度①：多人协作违例（分摊漏人/分散炸队友/击退未免疫）。</summary>
    [JsonPropertyName("coopViolations")]
    public int CoopViolations { get; init; }

    /// <summary>维度①：全过程最小空间安全边距（yalms）。</summary>
    [JsonPropertyName("minSafetyMarginYalms")]
    public float MinSafetyMarginYalms { get; init; }

    /// <summary>维度①：全过程最小时间安全边距（毫秒）。</summary>
    [JsonPropertyName("minSafetyMarginMs")]
    public double MinSafetyMarginMs { get; init; }

    /// <summary>维度②：死刑/全屏伤害结算帧的减伤覆盖率（0.0..1.0）。</summary>
    [JsonPropertyName("mitigationCoverageRate")]
    public double MitigationCoverageRate { get; init; }

    /// <summary>维度②：击退机制防击退覆盖率（0.0..1.0）。</summary>
    [JsonPropertyName("knockbackImmunityRate")]
    public double KnockbackImmunityRate { get; init; }

    /// <summary>维度②：阶段同步最大偏差（毫秒）。</summary>
    [JsonPropertyName("phaseSyncDriftMs")]
    public long PhaseSyncDriftMs { get; init; }

    /// <summary>维度②：减伤/防击退判定总事件数。</summary>
    [JsonPropertyName("mitigationEventCount")]
    public int MitigationEventCount { get; init; }

    /// <summary>维度③：有效可攻击窗口内 GCD 运转率（0.0..1.0）。</summary>
    [JsonPropertyName("activeGcdUptime")]
    public double ActiveGcdUptime { get; init; }

    /// <summary>维度③：总提交有效动作数。</summary>
    [JsonPropertyName("totalActionsUsed")]
    public int TotalActionsUsed { get; init; }

    /// <summary>维度③：估算/实测 GCD 总数。</summary>
    [JsonPropertyName("totalGcdCount")]
    public int TotalGcdCount { get; init; }

    /// <summary>维度③：零方差标准化每秒有效威力（基础威力 × 实时队友团辅倍率）。</summary>
    [JsonPropertyName("effectivePotencyPerSec")]
    public double EffectivePotencyPerSec { get; init; }

    /// <summary>维度③：总基础威力。</summary>
    [JsonPropertyName("totalBasePotency")]
    public double TotalBasePotency { get; init; }

    /// <summary>维度③：总团辅加权威力。</summary>
    [JsonPropertyName("totalWeightedPotency")]
    public double TotalWeightedPotency { get; init; }

    /// <summary>维度③：因滑步窗外移动导致的真实读条打断数。</summary>
    [JsonPropertyName("castInterrupts")]
    public int CastInterrupts { get; init; }

    /// <summary>维度③：近战身位命中率（0.0..1.0）。</summary>
    [JsonPropertyName("positionalHitRate")]
    public double PositionalHitRate { get; init; }

    /// <summary>维度③：超出射程提交失败次数。</summary>
    [JsonPropertyName("outOfRangeFailures")]
    public int OutOfRangeFailures { get; init; }

    /// <summary>维度③：离开 Boss 输出圈累计毫秒数。</summary>
    [JsonPropertyName("outOfRangeLossMs")]
    public long OutOfRangeLossMs { get; init; }

    /// <summary>维度③：ACR 突进/后跳等位移技能实时回写次数。</summary>
    [JsonPropertyName("displacementActionsApplied")]
    public int DisplacementActionsApplied { get; init; }

    /// <summary>维度③：本机累计移动距离（yalms）。</summary>
    [JsonPropertyName("totalMoveDistanceYalms")]
    public double TotalMoveDistanceYalms { get; init; }

    /// <summary>维度③：疾跑激活次数。</summary>
    [JsonPropertyName("sprintActivations")]
    public int SprintActivations { get; init; }

    /// <summary>维度③：真实团辅窗口内施法占比（0.0..1.0）。</summary>
    [JsonPropertyName("actionsInRaidBuffRatio")]
    public double ActionsInRaidBuffRatio { get; init; }

    /// <summary>维度③：非紧急主动移动造成的读条打断次数。</summary>
    [JsonPropertyName("unforcedCastInterrupts")]
    public int UnforcedCastInterrupts { get; init; }

    /// <summary>维度③：落地进活跃危险区的浪费位移次数。</summary>
    [JsonPropertyName("wastedDisplacements")]
    public int WastedDisplacements { get; init; }

    /// <summary>维度③：整场保持静止的帧占比（0.0..1.0）。</summary>
    [JsonPropertyName("stationaryTimeRatio")]
    public double StationaryTimeRatio { get; init; }

    /// <summary>维度③：黑魔纹激活期间实际处于 3.0y 圈内享受到加速的时间占比（0.0..1.0）。</summary>
    [JsonPropertyName("leyLinesSpatialHasteEfficiency")]
    public double LeyLinesSpatialHasteEfficiency { get; init; } = 1.0;

    /// <summary>维度③：读条期间移动中成功利用滑步窗的占比（0.0..1.0）。</summary>
    [JsonPropertyName("slidecastCoverageRatio")]
    public double SlidecastCoverageRatio { get; init; } = 1.0;

    /// <summary>维度③：存在活跃空间危险原语的帧占比（0.0..1.0）。</summary>
    [JsonPropertyName("hazardActiveFrameRatio")]
    public double HazardActiveFrameRatio { get; init; }

    /// <summary>维度③：回放宿主压制移动请求的帧数（非高保真滑步窗外压制或策略拒移）。</summary>
    [JsonPropertyName("harnessSuppressedMoveFrames")]
    public long HarnessSuppressedMoveFrames { get; init; }

    /// <summary>维度①（独立遥测）：独立 Lumina 读条几何基准检测到的空间受击总数（不改变 <see cref="UnplannedHits"/> 口径）。</summary>
    [JsonPropertyName("independentGroundTruthHits")]
    public int IndependentGroundTruthHits { get; init; }

    /// <summary>维度①（独立遥测）：被独立 Lumina 几何捕获但未出现在 <c>previousHazards</c> 中的漏建模受击数。</summary>
    [JsonPropertyName("unmodeledGroundTruthHits")]
    public int UnmodeledGroundTruthHits { get; init; }

    /// <summary>生存门禁是否通过（零非预期受击且零致死违例）。</summary>
    [JsonPropertyName("passedSurvivalGate")]
    public bool PassedSurvivalGate => UnplannedHits == 0 && FatalViolations == 0;
}

/// <summary>三引擎替身相对原 0 死亡真人玩家（HumanGhost）的量化对照。</summary>
public sealed record HumanGhostComparison
{
    /// <summary>替身匹配级别。</summary>
    [JsonPropertyName("fidelity")]
    public SubstitutionFidelity Fidelity { get; init; }

    /// <summary>是否为跨职业替身仿真。</summary>
    [JsonPropertyName("isCrossJob")]
    public bool IsCrossJob { get; init; }

    /// <summary>原真人职业。</summary>
    [JsonPropertyName("ghostJob")]
    public string GhostJob { get; init; } = string.Empty;

    /// <summary>替身职业。</summary>
    [JsonPropertyName("substituteJob")]
    public string SubstituteJob { get; init; } = string.Empty;

    /// <summary>GCD 差值（替身 - 真人）。</summary>
    [JsonPropertyName("deltaGcdCount")]
    public int DeltaGcdCount { get; init; }

    /// <summary>Uptime 百分点差值（替身 - 真人）。</summary>
    [JsonPropertyName("deltaUptimePct")]
    public double DeltaUptimePct { get; init; }

    /// <summary>团辅内施法占比百分点差值（替身 - 真人）。</summary>
    [JsonPropertyName("deltaBurstInRaidBuffPct")]
    public double DeltaBurstInRaidBuffPct { get; init; }

    /// <summary>移动总距离差值（yalms，替身 - 真人）。</summary>
    [JsonPropertyName("deltaTravelDistanceYalms")]
    public double DeltaTravelDistanceYalms { get; init; }

    /// <summary>对照口径说明。</summary>
    [JsonPropertyName("comparisonScopeNote")]
    public string ComparisonScopeNote { get; init; } = "ExactJob";
}

/// <summary>5 轨联动甘特图单条区间条目。</summary>
public sealed record GanttBarItem(
    [property: JsonPropertyName("startMs")] long StartMs,
    [property: JsonPropertyName("endMs")] long EndMs,
    [property: JsonPropertyName("label")] string Label,
    [property: JsonPropertyName("id")] uint Id = 0,
    [property: JsonPropertyName("kind")] string Kind = "action",
    [property: JsonPropertyName("highlight")] bool Highlight = false);

/// <summary>统一复盘工作台 5 轨联动甘特图数据。</summary>
public sealed record GanttTimelineTrackData
{
    /// <summary>轨 1：Boss 读条与转阶段。</summary>
    [JsonPropertyName("bossTrack")]
    public IReadOnlyList<GanttBarItem> BossTrack { get; init; } = [];

    /// <summary>轨 2：7 名真实队友团辅窗口。</summary>
    [JsonPropertyName("raidBuffTrack")]
    public IReadOnlyList<GanttBarItem> RaidBuffTrack { get; init; } = [];

    /// <summary>轨 3：职业时间轴对策指令（减伤/防击退/疾跑/爆发）。</summary>
    [JsonPropertyName("timelineCommandTrack")]
    public IReadOnlyList<GanttBarItem> TimelineCommandTrack { get; init; } = [];

    /// <summary>轨 4：三引擎替身 ACR 实际施法。</summary>
    [JsonPropertyName("substituteCastTrack")]
    public IReadOnlyList<GanttBarItem> SubstituteCastTrack { get; init; } = [];

    /// <summary>轨 5：原 0 死亡真人 HumanGhost 施法。</summary>
    [JsonPropertyName("ghostCastTrack")]
    public IReadOnlyList<GanttBarItem> GhostCastTrack { get; init; } = [];
}

/// <summary>含 HumanGhost 双影姿态的单帧 2D 回放快照。</summary>
public sealed record TriReplayFrameSnapshot
{
    /// <summary>相对开战毫秒。</summary>
    [JsonPropertyName("atMs")]
    public long AtMs { get; init; }

    /// <summary>当前阶段 ID。</summary>
    [JsonPropertyName("phase")]
    public string? PhaseId { get; init; }

    /// <summary>客户端替身 X 坐标。</summary>
    [JsonPropertyName("clientX")]
    public float ClientX { get; init; }

    /// <summary>客户端替身 Z 坐标。</summary>
    [JsonPropertyName("clientZ")]
    public float ClientZ { get; init; }

    /// <summary>替身朝向弧度。</summary>
    [JsonPropertyName("clientFacing")]
    public float ClientFacingRad { get; init; }

    /// <summary>10Hz + 150ms 滞后服务端替身 X 坐标。</summary>
    [JsonPropertyName("serverX")]
    public float ServerX { get; init; }

    /// <summary>10Hz + 150ms 滞后服务端替身 Z 坐标。</summary>
    [JsonPropertyName("serverZ")]
    public float ServerZ { get; init; }

    /// <summary>原 0 死亡真人 HumanGhost 同期 X 坐标。</summary>
    [JsonPropertyName("ghostX")]
    public float GhostX { get; init; }

    /// <summary>原 0 死亡真人 HumanGhost 同期 Z 坐标。</summary>
    [JsonPropertyName("ghostZ")]
    public float GhostZ { get; init; }

    /// <summary>HumanGhost 同期朝向。</summary>
    [JsonPropertyName("ghostFacing")]
    public float GhostFacingRad { get; init; }

    /// <summary>当前移动目标 X。</summary>
    [JsonPropertyName("targetX")]
    public float? MoveTargetX { get; init; }

    /// <summary>当前移动目标 Z。</summary>
    [JsonPropertyName("targetZ")]
    public float? MoveTargetZ { get; init; }

    /// <summary>疾跑状态。</summary>
    [JsonPropertyName("sprint")]
    public bool SprintActive { get; init; }

    /// <summary>防击退状态。</summary>
    [JsonPropertyName("knockbackImmune")]
    public bool KnockbackImmune { get; init; }

    /// <summary>当前帧其他 7 名队友与 Boss 姿态。</summary>
    [JsonPropertyName("actors")]
    public IReadOnlyList<ReplayActorFramePose> Actors { get; init; } = [];

    /// <summary>当前帧活跃危险原语。</summary>
    [JsonPropertyName("hazards")]
    public IReadOnlyList<ReplayHazardTraceItem> Hazards { get; init; } = [];
}

/// <summary>三引擎无伤害闭环回放完整报告。</summary>
public sealed class TriEngineReplayReport
{
    /// <summary>Host frames published independently of trace sampling.</summary>
    [JsonPropertyName("publishedFrames")]
    public long PublishedFrames { get; init; }

    /// <summary>Frames rejected before reaching the combat scheduler.</summary>
    [JsonPropertyName("skippedFrames")]
    public long SkippedFrames { get; init; }

    /// <summary>战斗唯一标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>副本短键。</summary>
    [JsonPropertyName("encounterKey")]
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>激活的 Trust 机制模块键名。</summary>
    [JsonPropertyName("moduleKey")]
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>生效的攻略预设 ID。</summary>
    [JsonPropertyName("strategyPresetId")]
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>标点解析来源（none 表示无标点运行）。</summary>
    [JsonPropertyName("waymarkSource")]
    public string WaymarkSource { get; init; } = "none";

    /// <summary>是否加载了激活标点。</summary>
    [JsonPropertyName("hasWaymarks")]
    public bool HasWaymarks { get; init; }

    /// <summary>坐标标定摘要。</summary>
    [JsonPropertyName("calibration")]
    public ArenaCalibrationReport Calibration { get; init; } = new();

    /// <summary>忠实度与缺失信号报告。</summary>
    [JsonPropertyName("fidelity")]
    public FidelityReport Fidelity { get; init; } = new();

    /// <summary>0 死亡替身选择结果。</summary>
    [JsonPropertyName("substitution")]
    public SubstitutionDecision Substitution { get; init; } = new();

    /// <summary>ACR 是否成功加载并参与本场闭环。</summary>
    [JsonPropertyName("acrLoaded")]
    public bool AcrLoaded { get; init; }

    /// <summary>ACR 加载名称（若加载）。</summary>
    [JsonPropertyName("loadedRotationId")]
    public string? LoadedRotationId { get; init; }

    /// <summary>Timeline 是否成功加载并参与本场闭环。</summary>
    [JsonPropertyName("timelineLoaded")]
    public bool TimelineLoaded { get; init; }

    /// <summary>Timeline 职业 C# 脚本是否已成功加载。</summary>
    [JsonPropertyName("timelineScriptLoaded")]
    public bool TimelineScriptLoaded { get; init; }

    /// <summary>Timeline 职业 C# 脚本是否发生熔断跳闸。</summary>
    [JsonPropertyName("timelineScriptTripped")]
    public bool TimelineScriptTripped { get; init; }

    /// <summary>是否因 StrictWipeOnFatal 提前终止。</summary>
    [JsonPropertyName("wipedEarly")]
    public bool WipedEarly { get; init; }

    /// <summary>提前终止时刻（毫秒）。</summary>
    [JsonPropertyName("wipedAtMs")]
    public long? WipedAtMs { get; init; }

    /// <summary>仿真耗时（毫秒）。</summary>
    [JsonPropertyName("elapsedWallMs")]
    public long ElapsedWallMs { get; init; }

    /// <summary>四维零伤害评分卡。</summary>
    [JsonPropertyName("scorecard")]
    public FourDimScorecard Scorecard { get; init; } = new();

    /// <summary>相对原 0 死亡真人对照。</summary>
    [JsonPropertyName("ghostComparison")]
    public HumanGhostComparison GhostComparison { get; init; } = new();

    /// <summary>异常与关键事件打点（Studio 可点击跳转）。</summary>
    [JsonPropertyName("anomalies")]
    public IReadOnlyList<AnomalyMarker> Anomalies { get; init; } = [];

    /// <summary>受击判定明细。</summary>
    [JsonPropertyName("hitEvents")]
    public IReadOnlyList<ReplayHitEvent> HitEvents { get; init; } = [];

    /// <summary>5 轨联动甘特图数据。</summary>
    [JsonPropertyName("gantt")]
    public GanttTimelineTrackData Gantt { get; init; } = new();

    /// <summary>含 HumanGhost 双影姿态的 2D 回放帧轨迹。</summary>
    [JsonPropertyName("frames")]
    public IReadOnlyList<TriReplayFrameSnapshot> Frames { get; init; } = [];

    /// <summary>统一四轴自动化评测报告（机制零失误、输出保持、极速转火、移动精简与位移收益）。</summary>
    [JsonPropertyName("fourAxisReport")]
    public FourAxisEvaluationReport? FourAxisReport { get; init; }

    /// <summary>真机录制决策与回放仿真一致性对比汇总（仅开启 <see cref="TriEngineReplayOptions.DiffLive"/> 或日志包含 <c>trust.*</c> 记录时生成）。</summary>
    [JsonPropertyName("liveParity")]
    public LiveParitySummary? LiveParity { get; init; }

    /// <summary>多人协作分项违例明细（塔/分摊/分散/连线/死墙）。</summary>
    [JsonPropertyName("coopBreakdown")]
    public CoopViolationBreakdown? CoopBreakdown { get; init; }
}

/// <summary>多人协作分项违例明细统计。</summary>
public sealed record CoopViolationBreakdown(
    [property: JsonPropertyName("tower")] int Tower,
    [property: JsonPropertyName("stack")] int Stack,
    [property: JsonPropertyName("spread")] int Spread,
    [property: JsonPropertyName("tether")] int Tether,
    [property: JsonPropertyName("deathwall")] int Deathwall);
