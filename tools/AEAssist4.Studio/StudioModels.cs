using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>统一错误响应体。</summary>
public sealed record StudioErrorResponse(
    bool Ok,
    string Error,
    string ErrorCode);

/// <summary>三维坐标投影。</summary>
public sealed record Vec3Dto(float X, float Y, float Z);

/// <summary>二维坐标投影。</summary>
public sealed record Vec2Dto(float X, float Z);

/// <summary>场地边界投影。</summary>
public sealed record ArenaBoundsDto
{
    /// <summary>场地形状类别。</summary>
    public string Shape { get; init; } = "Unbounded";

    /// <summary>中心 X。</summary>
    public float CenterX { get; init; }

    /// <summary>中心 Z。</summary>
    public float CenterZ { get; init; }

    /// <summary>圆半径或矩形半宽。</summary>
    public float HalfWidthOrRadius { get; init; }

    /// <summary>矩形半长。</summary>
    public float HalfLength { get; init; }

    /// <summary>旋转弧度。</summary>
    public float RotationRad { get; init; }

    /// <summary>玩家边缘内缩量。</summary>
    public float EdgeInsetYalms { get; init; }

    /// <summary>多边形顶点（若为 ConvexPolygon）。</summary>
    public IReadOnlyList<Vec2Dto> Vertices { get; init; } = [];

    /// <summary>挖空洞中心 X（若为 CustomDiff）。</summary>
    public float CutoutCenterX { get; init; }

    /// <summary>挖空洞中心 Z（若为 CustomDiff）。</summary>
    public float CutoutCenterZ { get; init; }

    /// <summary>挖空洞半径或半宽。</summary>
    public float CutoutRadiusOrHalfWidth { get; init; }

    /// <summary>挖空洞半长。</summary>
    public float CutoutHalfLength { get; init; }
}

/// <summary>索引接口（<c>GET /api/index</c>）完整响应。</summary>
public sealed record TrustIndexResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>索引模式版本号。</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>生成时间。</summary>
    public string GeneratedAtUtc { get; init; } = string.Empty;

    /// <summary>当前用户可写 Packs 根目录。</summary>
    public string PacksDirectory { get; init; } = string.Empty;

    /// <summary>当前只读官方包 duties 目录（<c>Packs/_official/duties</c>）。</summary>
    public string OfficialDutiesDirectory { get; init; } = string.Empty;

    /// <summary>当前用户包可写 duties 目录（<c>Packs/&lt;PackId&gt;/duties</c>）。</summary>
    public string UserDutiesDirectory { get; init; } = string.Empty;

    /// <summary>当前用户覆写根目录。</summary>
    public string OverridesDirectory { get; init; } = string.Empty;

    /// <summary>副本总条目数。</summary>
    public int TotalDuties { get; init; }

    /// <summary>四人本流程总数。</summary>
    public int TotalFlows { get; init; }

    /// <summary>Boss 机制模块总数。</summary>
    public int TotalEncounters { get; init; }

    /// <summary>按难度分类的 Boss 模块计数。</summary>
    public IReadOnlyDictionary<string, int> CategoryCounts { get; init; } = new Dictionary<string, int>();

    /// <summary>全部四人本流程索引摘要。</summary>
    public IReadOnlyList<TrustFlowSummaryDto> Flows { get; init; } = [];

    /// <summary>全部 Boss 机制模块索引摘要。</summary>
    public IReadOnlyList<TrustEncounterSummaryDto> Encounters { get; init; } = [];

    /// <summary>全部已知副本摘要（含是否已有 flow.json，方便新建流程骨架）。</summary>
    public IReadOnlyList<StudioDutySummaryDto> Duties { get; init; } = [];
}

/// <summary>全部副本清单摘要项（用于流程编辑器「新建流程」列表与筛选）。</summary>
public sealed record StudioDutySummaryDto
{
    /// <summary>副本稳定键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>ContentFinderCondition ID。</summary>
    public uint ContentFinderConditionId { get; init; }

    /// <summary>副本显示名称。</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>多语言副本名称映射（如 zh/en/ja/de/fr）。</summary>
    public IReadOnlyDictionary<string, string>? LocalizedNames { get; init; }

    /// <summary>副本最低等级（从流程或元数据提取，未知时为 0）。</summary>
    public int MinLevel { get; init; }

    /// <summary>副本类型。</summary>
    public string ContentType { get; init; } = string.Empty;

    /// <summary>标准人数。</summary>
    public int PartySize { get; init; } = 4;

    /// <summary>是否已存在对应的 <c>duties/&lt;dutyKey&gt;/flow.json</c>。</summary>
    public bool HasFlow { get; init; }

    /// <summary>是否包含机制规则文件。</summary>
    public bool HasMechanics { get; init; }

    /// <summary>是否为脚本绝本。</summary>
    public bool HasCustomScript { get; init; }
}

/// <summary>四人本流程索引摘要项。</summary>
public sealed record TrustFlowSummaryDto
{
    /// <summary>副本稳定键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>ContentFinderCondition ID。</summary>
    public uint ContentFinderConditionId { get; init; }

    /// <summary>流程模块 CLR 类型名。</summary>
    public string FlowTypeName { get; init; } = string.Empty;

    /// <summary>流程相对源码路径。</summary>
    public string FlowSourcePath { get; init; } = string.Empty;

    /// <summary>副本显示名。</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>多语言副本名称映射（如 zh/en/ja/de/fr）。</summary>
    public IReadOnlyDictionary<string, string>? LocalizedNames { get; init; }

    /// <summary>最低等级。</summary>
    public int MinLevel { get; init; }

    /// <summary>节点数量。</summary>
    public int NodeCount { get; init; }

    /// <summary>同副本关联 Boss 数。</summary>
    public int BossCount { get; init; }

    /// <summary>当前是否存在用户覆写。</summary>
    public bool HasOverride { get; init; }
}

/// <summary>Boss 机制模块索引摘要项。</summary>
public sealed record TrustEncounterSummaryDto
{
    /// <summary>模块唯一键名。</summary>
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>所属副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>主 Boss DataId。</summary>
    public uint PrimaryDataId { get; init; }

    /// <summary>可选 EncounterId。</summary>
    public uint EncounterId { get; init; }

    /// <summary>副本难度分类。</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>模块 CLR 类型名。</summary>
    public string TypeName { get; init; } = string.Empty;

    /// <summary>编译所需相对源码路径列表。</summary>
    public IReadOnlyList<string> SourcePaths { get; init; } = [];

    /// <summary>已声明攻略预设 ID 列表。</summary>
    public IReadOnlyList<string> StrategyPresetIds { get; init; } = [];

    /// <summary>是否存在用户覆写。</summary>
    public bool HasOverride { get; init; }
}

/// <summary>源码文件投影。</summary>
public sealed record SourceFileDto
{
    /// <summary>文件名（含 <c>.cs</c>）。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>相对路径。</summary>
    public string RelativePath { get; init; } = string.Empty;

    /// <summary>是否已由用户覆写。</summary>
    public bool HasOverride { get; init; }

    /// <summary>覆写文件绝对路径（若存在）。</summary>
    public string? OverridePath { get; init; }

    /// <summary>源码文本。</summary>
    public string SourceText { get; init; } = string.Empty;
}

/// <summary>副本流程节点投影。</summary>
public sealed record FlowNodeDto
{
    /// <summary>节点序号。</summary>
    public int Index { get; init; }

    /// <summary>节点稳定 ID。</summary>
    public string NodeId { get; init; } = string.Empty;

    /// <summary>节点类型（PullAnchor/Interactable/BossArena/Shortcut/Transition/Wait）。</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>可选显示标签。</summary>
    public string? Label { get; init; }

    /// <summary>到达容差半径（yalms）。</summary>
    public float? ToleranceYalms { get; init; }

    /// <summary>默认后继节点 ID。</summary>
    public string NextNodeId { get; init; } = string.Empty;

    /// <summary>节点主三维坐标（若有）。</summary>
    public Vec3Dto? Position { get; init; }

    /// <summary>拉怪策略（Pull 节点）。</summary>
    public string? PullPolicy { get; init; }

    /// <summary>与 NPC 治疗最大距离（Pull 节点）。</summary>
    public float? MaxNpcHealerDistanceYalms { get; init; }

    /// <summary>是否拖仇恨回 NPC 坦克（Pull 节点）。</summary>
    public bool? DragAggroToNpcTank { get; init; }

    /// <summary>清怪扫描半径（Pull 节点）。</summary>
    public float? ClearRadiusYalms { get; init; }

    /// <summary>推进路点列表（Pull 节点）。</summary>
    public IReadOnlyList<Vec3Dto>? Waypoints { get; init; }

    /// <summary>交互目标 DataId（Interact 节点）。</summary>
    public uint? DataId { get; init; }

    /// <summary>动态黑板键（Interact 节点）。</summary>
    public string? BlackboardKey { get; init; }

    /// <summary>是否有静态交互坐标（Interact 节点）。</summary>
    public bool? HasStaticPos { get; init; }

    /// <summary>是否允许战斗中交互（Interact 节点）。</summary>
    public bool? InCombatAllowed { get; init; }

    /// <summary>是否需自动确认 Yes/No（Interact 节点）。</summary>
    public bool? RequiresYesNo { get; init; }

    /// <summary>最大交互距离（Interactable 节点）。</summary>
    public float? MaxInteractDistanceYalms { get; init; }

    /// <summary>交互物件类别（Interactable 节点）。</summary>
    public string? InteractableKind { get; init; }

    /// <summary>交互物件搜索半径（Interactable 节点）。</summary>
    public float? SearchRadiusYalms { get; init; }

    /// <summary>交互超时秒数（Interactable 节点）。</summary>
    public float? InteractTimeoutSec { get; init; }

    /// <summary>Boss 模块键（Boss 节点）。</summary>
    public string? BossModuleKey { get; init; }

    /// <summary>主 Boss DataId（Boss 节点）。</summary>
    public uint? PrimaryDataId { get; init; }

    /// <summary>Boss 场地边界（Boss 节点）。</summary>
    public ArenaBoundsDto? ArenaBounds { get; init; }

    /// <summary>是否等待亲信小队集结（Boss 节点）。</summary>
    public bool? WaitForNpcParty { get; init; }

    /// <summary>小队集合阈值距离（BossArena / Wait 节点）。</summary>
    public float? PartyGatherDistanceYalms { get; init; }

    /// <summary>跟随亲信 NPC 参考权重（Boss 节点）。</summary>
    public float? FollowNpcOracleWeight { get; init; }

    /// <summary>过场类型（Transition 节点）。</summary>
    public string? TransitionKind { get; init; }

    /// <summary>过场交互物件 DataId（Transition 节点）。</summary>
    public uint? InteractDataId { get; init; }

    /// <summary>过场预期落点（Transition 节点）。</summary>
    public Vec3Dto? ExpectedTargetPos { get; init; }

    /// <summary>转场确认最小位移距离（Shortcut / Transition 节点）。</summary>
    public float? TransitionMinDisplacementYalms { get; init; }

    /// <summary>过场超时秒数（Transition 节点）。</summary>
    public float? TimeoutSec { get; init; }

    /// <summary>是否使用 Return 技能触发转场。</summary>
    public bool? UseReturnSpell { get; init; }

    /// <summary>等待节点判定条件。</summary>
    public string? WaitCondition { get; init; }

    /// <summary>等待节点阈值。</summary>
    public float? WaitThreshold { get; init; }

    /// <summary>等待节点超时秒数。</summary>
    public float? WaitTimeoutSec { get; init; }

    /// <summary>分支键名（BranchGate 节点）。</summary>
    public string? BranchKey { get; init; }

    /// <summary>条件为真跳转目标（BranchGate 节点）。</summary>
    public string? TrueTargetNodeId { get; init; }

    /// <summary>条件为假跳转目标（BranchGate 节点）。</summary>
    public string? FalseTargetNodeId { get; init; }
}

/// <summary>副本流程有向边投影。</summary>
public sealed record FlowEdgeDto(string From, string To, string Label);

/// <summary>按职能定制的 NPC 副本行为矩阵投影。</summary>
public sealed record RoleProfileDto
{
    /// <summary>职能类别。</summary>
    public string Role { get; init; } = string.Empty;

    /// <summary>默认拉怪策略。</summary>
    public string PreferredPullPolicy { get; init; } = string.Empty;

    /// <summary>与 NPC 治疗最大距离。</summary>
    public float MaxNpcHealerDistanceYalms { get; init; }

    /// <summary>相对 NPC 坦克前后跟进偏移。</summary>
    public float FollowOffsetFromNpcTankYalms { get; init; }

    /// <summary>是否拉回仇恨给 NPC 坦克。</summary>
    public bool DragAggroToNpcTank { get; init; }

    /// <summary>Boss 战跟随亲信 NPC 参考权重。</summary>
    public float FollowNpcOracleWeight { get; init; }

    /// <summary>接敌触发距离。</summary>
    public float EngageDistanceYalms { get; init; }

    /// <summary>等待治疗最低蓝量比例。</summary>
    public float WaitForHealerMpRatio { get; init; }

    /// <summary>波次间隙是否自动疾跑。</summary>
    public bool UseSprintBetweenPulls { get; init; }
}

/// <summary>四人本流程投影响应（<c>GET /api/flow</c> 与 <c>GET /api/duty</c>）。</summary>
public sealed record FlowProjectionResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>ContentFinderCondition ID。</summary>
    public uint ContentFinderConditionId { get; init; }

    /// <summary>流程 CLR 类型名。</summary>
    public string FlowTypeName { get; init; } = string.Empty;

    /// <summary>流程基线相对路径。</summary>
    public string FlowSourcePath { get; init; } = string.Empty;

    /// <summary>流程源码文件名。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>当前是否存在用户覆写。</summary>
    public bool HasOverride { get; init; }

    /// <summary>覆写文件绝对路径（若存在）。</summary>
    public string? OverridePath { get; init; }

    /// <summary>编译/装载耗时（毫秒）。</summary>
    public double CompileElapsedMs { get; init; }

    /// <summary>是否命中磁盘缓存。</summary>
    public bool FromCache { get; init; }

    /// <summary>最低等级。</summary>
    public byte MinLevel { get; init; }

    /// <summary>最高等级。</summary>
    public byte MaxLevel { get; init; } = 100;

    /// <summary>是否支持亲信战友。</summary>
    public bool SupportsTrust { get; init; }

    /// <summary>是否支持剧情辅助器。</summary>
    public bool SupportsDutySupport { get; init; }

    /// <summary>是否支持随机匹配。</summary>
    public bool SupportsDutyFinder { get; init; }

    /// <summary>Schema 版本号。</summary>
    public int SchemaVersion { get; init; } = 1;

    /// <summary>副本显示名称。</summary>
    public string DisplayName { get; init; } = string.Empty;

    /// <summary>多语言副本名称映射（如 zh/en/ja/de/fr）。</summary>
    public IReadOnlyDictionary<string, string>? LocalizedNames { get; init; }

    /// <summary>小队人数。</summary>
    public int PartySize { get; init; } = 4;

    /// <summary>是否显式声明平坦地形允许全部坐标海拔为 Y=0。</summary>
    public bool AllowZeroElevation { get; init; }

    /// <summary>当前文档是否通过 <c>DutyFlowValidator</c> 严格校验。</summary>
    public bool ValidationIsValid { get; init; } = true;

    /// <summary>当前文档的校验问题列表。</summary>
    public IReadOnlyList<FlowValidationIssueDto> ValidationIssues { get; init; } = [];

    /// <summary>全部流程节点。</summary>
    public IReadOnlyList<FlowNodeDto> Nodes { get; init; } = [];

    /// <summary>全部流程有向边。</summary>
    public IReadOnlyList<FlowEdgeDto> Edges { get; init; } = [];

    /// <summary>T/H/D 五大职能行为参数矩阵。</summary>
    public IReadOnlyList<RoleProfileDto> RoleProfiles { get; init; } = [];

    /// <summary>同副本关联的 Boss 条目摘要。</summary>
    public IReadOnlyList<TrustEncounterSummaryDto> Encounters { get; init; } = [];

    /// <summary>流程主文件源码文本。</summary>
    public string SourceText { get; init; } = string.Empty;

    /// <summary>副本全部源码文件列表。</summary>
    public IReadOnlyList<SourceFileDto> SourceFiles { get; init; } = [];
}

/// <summary>单条流程文档校验问题 DTO。</summary>
public sealed record FlowValidationIssueDto(
    string Severity,
    string Code,
    string NodeId,
    string Message);

/// <summary>流程 JSON 校验请求（<c>POST /api/flow/validate</c>）。</summary>
public sealed record FlowValidateRequest
{
    /// <summary>待校验的 <c>flow.json</c> 原始文本。</summary>
    public string? SourceText { get; init; }
}

/// <summary>流程 JSON 校验响应（<c>POST /api/flow/validate</c>）。</summary>
public sealed record FlowValidateResponse
{
    /// <summary>HTTP 请求是否成功处理。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>是否零 Error（可安全保存与运行）。</summary>
    public bool IsValid { get; init; }

    /// <summary>错误级别问题数。</summary>
    public int ErrorCount { get; init; }

    /// <summary>警告级别问题数。</summary>
    public int WarningCount { get; init; }

    /// <summary>全部诊断问题列表。</summary>
    public IReadOnlyList<FlowValidationIssueDto> Issues { get; init; } = [];

    /// <summary>规范化序列化后的 JSON（解析成功时非空）。</summary>
    public string? NormalizedJson { get; init; }

    /// <summary>错误摘要（解析失败时非空）。</summary>
    public string? Error { get; init; }

    /// <summary>错误码（解析失败时非空）。</summary>
    public string? ErrorCode { get; init; }
}

/// <summary>流程 JSON 保存请求（<c>POST /api/flow/save</c>）。</summary>
public sealed record FlowSaveRequest
{
    /// <summary>可选预期 TerritoryId（用于防误覆盖）。</summary>
    public uint? TerritoryId { get; init; }

    /// <summary>待保存的 <c>flow.json</c> 原始文本。</summary>
    public string? SourceText { get; init; }
}

/// <summary>流程 JSON 保存响应（<c>POST /api/flow/save</c>）。</summary>
public sealed record FlowSaveResponse
{
    /// <summary>是否保存成功。</summary>
    public bool Ok { get; init; }

    /// <summary>目标 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>目标副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>落盘文件名。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>落盘绝对路径。</summary>
    public string? FilePath { get; init; }

    /// <summary>校验是否通过。</summary>
    public bool IsValid { get; init; }

    /// <summary>错误级别问题数。</summary>
    public int ErrorCount { get; init; }

    /// <summary>警告级别问题数。</summary>
    public int WarningCount { get; init; }

    /// <summary>校验诊断问题列表。</summary>
    public IReadOnlyList<FlowValidationIssueDto> Issues { get; init; } = [];

    /// <summary>规范化后的 JSON。</summary>
    public string? NormalizedJson { get; init; }

    /// <summary>错误摘要（失败时非空）。</summary>
    public string? Error { get; init; }

    /// <summary>错误码（失败时非空）。</summary>
    public string? ErrorCode { get; init; }
}

/// <summary>Boss 状态机阶段摘要投影。</summary>
public sealed record EncounterPhaseDto(string PhaseId, int StateCount, float TotalDurationSec, IReadOnlyList<string> StateNames);

/// <summary>Boss 状态机单状态投影。</summary>
public sealed record EncounterStateDto
{
    /// <summary>状态 ID。</summary>
    public uint Id { get; init; }

    /// <summary>状态名称。</summary>
    public string Name { get; init; } = string.Empty;

    /// <summary>所属阶段 ID。</summary>
    public string PhaseId { get; init; } = string.Empty;

    /// <summary>预计超时持续时间（秒）。</summary>
    public float DurationSec { get; init; }

    /// <summary>默认后继状态 ID。</summary>
    public uint NextStateId { get; init; }

    /// <summary>触发类型。</summary>
    public string TriggerKind { get; init; } = "Timeout";

    /// <summary>触发技能 ActionId。</summary>
    public uint TriggerActionId { get; init; }

    /// <summary>状态边界覆写（若有）。</summary>
    public ArenaBoundsDto? BoundsOverride { get; init; }
}

/// <summary>细粒度机制选项投影。</summary>
public sealed record StrategyOptionDto
{
    /// <summary>选项键名。</summary>
    public string OptionKey { get; init; } = string.Empty;

    /// <summary>界面展示键。</summary>
    public string DisplayKey { get; init; } = string.Empty;

    /// <summary>允许取值集合。</summary>
    public IReadOnlyList<string> AllowedValues { get; init; } = [];

    /// <summary>默认取值。</summary>
    public string DefaultValue { get; init; } = string.Empty;
}

/// <summary>多攻略预设投影。</summary>
public sealed record StrategyPresetDto
{
    /// <summary>预设唯一标识。</summary>
    public string PresetId { get; init; } = string.Empty;

    /// <summary>展示代号。</summary>
    public string DisplayCode { get; init; } = string.Empty;

    /// <summary>8 人小队职能优先级顺序。</summary>
    public IReadOnlyList<string> RolePriorityOrder { get; init; } = [];

    /// <summary>旋转机制是否偏好顺时针。</summary>
    public bool PreferClockwise { get; init; } = true;

    /// <summary>预设默认机制选项值。</summary>
    public IReadOnlyDictionary<string, string> OptionValues { get; init; } = new Dictionary<string, string>();
}

/// <summary>多攻略目录投影。</summary>
public sealed record StrategyCatalogDto
{
    /// <summary>是否声明了自定义攻略。</summary>
    public bool HasStrategies { get; init; }

    /// <summary>默认预设 ID。</summary>
    public string? DefaultPresetId { get; init; }

    /// <summary>全部攻略预设。</summary>
    public IReadOnlyList<StrategyPresetDto> Presets { get; init; } = [];

    /// <summary>全部细粒度机制选项。</summary>
    public IReadOnlyList<StrategyOptionDto> Options { get; init; } = [];
}

/// <summary>Boss 机制模块投影响应（<c>GET /api/encounter</c>）。</summary>
public sealed record EncounterProjectionResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>模块键名。</summary>
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>所属副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>主 Boss DataId。</summary>
    public uint PrimaryDataId { get; init; }

    /// <summary>可选 EncounterId。</summary>
    public uint EncounterId { get; init; }

    /// <summary>副本难度分类。</summary>
    public string Category { get; init; } = string.Empty;

    /// <summary>模块 CLR 类型名。</summary>
    public string TypeName { get; init; } = string.Empty;

    /// <summary>主模块源码文件名。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>是否存在用户覆写。</summary>
    public bool HasOverride { get; init; }

    /// <summary>覆写文件绝对路径（若存在）。</summary>
    public string? OverridePath { get; init; }

    /// <summary>编译/装载耗时（毫秒）。</summary>
    public double CompileElapsedMs { get; init; }

    /// <summary>是否命中磁盘缓存。</summary>
    public bool FromCache { get; init; }

    /// <summary>默认场地边界。</summary>
    public ArenaBoundsDto DefaultBounds { get; init; } = new();

    /// <summary>状态机阶段列表。</summary>
    public IReadOnlyList<EncounterPhaseDto> Phases { get; init; } = [];

    /// <summary>状态机详细状态列表。</summary>
    public IReadOnlyList<EncounterStateDto> States { get; init; } = [];

    /// <summary>初始激活的组件类型名列表。</summary>
    public IReadOnlyList<string> ActiveComponents { get; init; } = [];

    /// <summary>声明的多攻略目录。</summary>
    public StrategyCatalogDto StrategyCatalog { get; init; } = new();

    /// <summary>主模块源码文本。</summary>
    public string SourceText { get; init; } = string.Empty;

    /// <summary>该模块全部关联源码文件。</summary>
    public IReadOnlyList<SourceFileDto> SourceFiles { get; init; } = [];
}

/// <summary>辅助编译文件输入项。</summary>
public sealed record SourceFileInput(string FileName, string SourceText);

/// <summary>编译安全校验请求（<c>POST /api/compile-check</c>）。</summary>
public sealed record CompileCheckRequest
{
    /// <summary>所属副本键名（可选；提供时自动联编同副本其他源码）。</summary>
    public string? DutyKey { get; init; }

    /// <summary>所属模块键名（可选；用于自动定位所属副本）。</summary>
    public string? ModuleKey { get; init; }

    /// <summary>正在编辑的源码文件名（如 <c>D01SastashaFlow.cs</c>）。</summary>
    public string? FileName { get; init; }

    /// <summary>待校验的 C# 源码全文。</summary>
    public string? SourceText { get; init; }

    /// <summary>可选附加内存草稿文件。</summary>
    public IReadOnlyList<SourceFileInput>? AdditionalFiles { get; init; }
}

/// <summary>单条编译或安全扫描诊断条目。</summary>
public sealed record CompileDiagnosticDto
{
    /// <summary>严重级别（Info/Warning/Error）。</summary>
    public string Severity { get; init; } = "Error";

    /// <summary>诊断码（如 <c>TRUSTSEC001</c> / <c>CS1002</c>）。</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>诊断描述消息。</summary>
    public string Message { get; init; } = string.Empty;

    /// <summary>诊断文件路径。</summary>
    public string FilePath { get; init; } = string.Empty;

    /// <summary>1-based 行号。</summary>
    public int Line { get; init; }

    /// <summary>1-based 列号。</summary>
    public int Column { get; init; }
}

/// <summary>编译安全校验响应。</summary>
public sealed record CompileCheckResponse
{
    /// <summary>HTTP 业务请求是否正常完成。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>安全扫描与 Roslyn 编译是否全部通过。</summary>
    public bool Passed { get; init; }

    /// <summary>是否因安全策略扫描被拦截。</summary>
    public bool SafetyBlocked { get; init; }

    /// <summary>耗时（毫秒）。</summary>
    public double ElapsedMs { get; init; }

    /// <summary>源码内容指纹哈希。</summary>
    public string ContentHash { get; init; } = string.Empty;

    /// <summary>首个错误摘要。</summary>
    public string? ErrorSummary { get; init; }

    /// <summary>全部安全与编译诊断列表。</summary>
    public IReadOnlyList<CompileDiagnosticDto> Diagnostics { get; init; } = [];
}

/// <summary>保存用户覆写请求（<c>POST /api/save-override</c>）。</summary>
public sealed record SaveOverrideRequest
{
    /// <summary>目标副本键名。</summary>
    public string? DutyKey { get; init; }

    /// <summary>可选目标模块键名（DutyKey 缺失时自动反查）。</summary>
    public string? ModuleKey { get; init; }

    /// <summary>目标源码文件名（如 <c>D01SastashaFlow.cs</c>）。</summary>
    public string? FileName { get; init; }

    /// <summary>待写入的 C# 源码全文。</summary>
    public string? SourceText { get; init; }
}

/// <summary>保存用户覆写响应。</summary>
public sealed record SaveOverrideResponse
{
    /// <summary>是否保存成功。</summary>
    public bool Ok { get; init; }

    /// <summary>副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>文件名。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>落盘覆写路径。</summary>
    public string? OverridePath { get; init; }

    /// <summary>错误描述（失败时非空）。</summary>
    public string? Error { get; init; }

    /// <summary>错误码（失败时非空）。</summary>
    public string? ErrorCode { get; init; }

    /// <summary>前置编译校验结果。</summary>
    public CompileCheckResponse? Compile { get; init; }
}

/// <summary>删除覆写还原默认请求（<c>DELETE /api/override</c>）。</summary>
public sealed record DeleteOverrideRequest
{
    /// <summary>副本键名。</summary>
    public string? DutyKey { get; init; }

    /// <summary>文件名。</summary>
    public string? FileName { get; init; }
}

/// <summary>删除覆写还原默认响应。</summary>
public sealed record DeleteOverrideResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>是否实际删除了覆写文件。</summary>
    public bool Deleted { get; init; }

    /// <summary>副本键名。</summary>
    public string DutyKey { get; init; } = string.Empty;

    /// <summary>文件名。</summary>
    public string FileName { get; init; } = string.Empty;

    /// <summary>还原后的基线源码文本。</summary>
    public string? RestoredSourceText { get; init; }
}

/// <summary>闭环回放与 A/B 对比请求（<c>POST /api/replay</c>）。</summary>
public sealed record ReplayRequest
{
    /// <summary>目标机制模块键名（如 <c>ucob</c>）。</summary>
    public string? ModuleKey { get; init; }

    /// <summary>可选区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>方案 A 攻略预设 ID。</summary>
    public string? StrategyPresetId { get; init; }

    /// <summary>方案 A 细粒度机制选项覆写。</summary>
    public Dictionary<string, string>? OptionOverrides { get; init; }

    /// <summary>方案 A 本机扮演站位（MT/ST/H1/H2/D1/D2/D3/D4）。</summary>
    public string? PartyPosition { get; init; }

    /// <summary>可选方案 B 攻略预设 ID（提供时自动触发 A/B 对比）。</summary>
    public string? CompareStrategyPresetId { get; init; }

    /// <summary>可选方案 B 选项覆写。</summary>
    public Dictionary<string, string>? CompareOptionOverrides { get; init; }

    /// <summary>可选方案 B 本机站位。</summary>
    public string? ComparePartyPosition { get; init; }

    /// <summary>输入数据格式（<c>fflogs</c> / <c>combatLog</c>）。</summary>
    public string? InputKind { get; init; }

    /// <summary>内联 FFLogs JSON 或 combat-log-v1 JSONL 文本。</summary>
    public string? InputContent { get; init; }

    /// <summary>可选白名单本地输入文件路径。</summary>
    public string? InputPath { get; init; }

    /// <summary>可选 FFLogs 增补 JSON 文本。</summary>
    public string? AugmentJson { get; init; }

    /// <summary>仿真步长毫秒（默认 50）。</summary>
    public long StepMs { get; init; } = 50L;

    /// <summary>是否采集 2D 轨迹帧（默认 true）。</summary>
    public bool CaptureFrameTrace { get; init; } = true;
}

/// <summary>闭环回放与 A/B 对比响应。</summary>
public sealed record ReplayApiResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>模式（<c>single</c> 或 <c>ab</c>）。</summary>
    public string Mode { get; init; } = "single";

    /// <summary>方案 A（或单次）完整回放报告。</summary>
    public CombatReplayReport? Report { get; init; }

    /// <summary>A/B 对比报告（仅 <c>ab</c> 模式非空）。</summary>
    public StrategyAbComparisonReport? Comparison { get; init; }

    /// <summary>供 2D 画布直接播放的轨迹文档。</summary>
    public ReplayTraceDocument? Trace { get; init; }
}

/// <summary>解析 <c>combat-log-v1</c> 日志请求（<c>POST /api/parse-combat-log</c>）。</summary>
public sealed record ParseCombatLogRequest
{
    /// <summary>内联 <c>combat-log-v1</c> <c>.jsonl</c> 文本。</summary>
    public string? JsonlContent { get; init; }

    /// <summary>可选本地日志文件路径（受 <see cref="StudioPathGuard"/> 白名单约束）。</summary>
    public string? FilePath { get; init; }
}

/// <summary>日志元数据摘要。</summary>
public sealed record CombatLogMetadataDto
{
    /// <summary>战斗唯一标识。</summary>
    public string FightId { get; init; } = string.Empty;

    /// <summary>区域 TerritoryId。</summary>
    public uint TerritoryId { get; init; }

    /// <summary>副本名称。</summary>
    public string DutyName { get; init; } = string.Empty;

    /// <summary>关联模块键名。</summary>
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>玩家职业。</summary>
    public string JobId { get; init; } = string.Empty;

    /// <summary>玩家小队站位。</summary>
    public string PartyPosition { get; init; } = string.Empty;

    /// <summary>攻略预设 ID。</summary>
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>日志总时长（毫秒）。</summary>
    public long DurationMs { get; init; }

    /// <summary>已解析总行数。</summary>
    public int TotalLines { get; init; }

    /// <summary>Trust 类别事件总数。</summary>
    public int TrustEventCount { get; init; }
}

/// <summary>通用 <c>cat="trust"</c> 事件投影。</summary>
public sealed record CombatLogTrustEventDto
{
    /// <summary>日志序号。</summary>
    public long Seq { get; init; }

    /// <summary>相对开战毫秒。</summary>
    public long AtMs { get; init; }

    /// <summary>帧号。</summary>
    public long Frame { get; init; }

    /// <summary>日志级别。</summary>
    public string Level { get; init; } = "inf";

    /// <summary>事件名称。</summary>
    public string Event { get; init; } = string.Empty;

    /// <summary>当前阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>来源模块。</summary>
    public string? Source { get; init; }

    /// <summary>附加消息。</summary>
    public string? Message { get; init; }

    /// <summary>原始事件数据字典。</summary>
    public JsonElement? Data { get; init; }
}

/// <summary>未规划受击诊断项（<c>trust.hit.unplanned</c>）。</summary>
public sealed record CombatLogUnplannedHitDto
{
    /// <summary>日志序号。</summary>
    public long Seq { get; init; }

    /// <summary>受击时刻（毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>所处阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>技能 ActionId。</summary>
    public uint ActionId { get; init; }

    /// <summary>技能名。</summary>
    public string ActionName { get; init; } = string.Empty;

    /// <summary>来源实体 ObjectId。</summary>
    public ulong SourceEntityId { get; init; }

    /// <summary>来源 DataId。</summary>
    public uint SourceDataId { get; init; }

    /// <summary>伤害值。</summary>
    public long Damage { get; init; }

    /// <summary>机制归类提示。</summary>
    public string? MechanicHint { get; init; }

    /// <summary>受击时玩家 X 坐标。</summary>
    public float? PlayerX { get; init; }

    /// <summary>受击时玩家 Z 坐标。</summary>
    public float? PlayerZ { get; init; }
}

/// <summary>主线程护栏熔断诊断项（<c>trust.guard.fallback</c>）。</summary>
public sealed record CombatLogGuardFallbackDto
{
    /// <summary>日志序号。</summary>
    public long Seq { get; init; }

    /// <summary>触发时刻（毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>所处阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>熔断原因。</summary>
    public string Reason { get; init; } = string.Empty;

    /// <summary>实际耗时（毫秒）。</summary>
    public double ElapsedMs { get; init; }

    /// <summary>预算上限（毫秒）。</summary>
    public double BudgetMs { get; init; }

    /// <summary>连续超预算次数。</summary>
    public int Breaches { get; init; }

    /// <summary>回退等级。</summary>
    public string? FallbackLevel { get; init; }
}

/// <summary>机制槽位重绑定诊断项（<c>trust.slot.rebind</c>）。</summary>
public sealed record CombatLogSlotRebindDto
{
    /// <summary>日志序号。</summary>
    public long Seq { get; init; }

    /// <summary>触发时刻（毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>所处阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>机制键名。</summary>
    public string Mechanic { get; init; } = string.Empty;

    /// <summary>旧槽位索引。</summary>
    public int OldSlot { get; init; }

    /// <summary>新槽位索引。</summary>
    public int NewSlot { get; init; }

    /// <summary>站位名称。</summary>
    public string? Spot { get; init; }

    /// <summary>重绑定原因。</summary>
    public string Reason { get; init; } = string.Empty;
}

/// <summary>黑板边沿写入记录与持久地标（如 <c>NL-1/2/3</c> / <c>CRYSTAL</c>）。</summary>
public sealed record CombatLogBlackboardLandmarkDto
{
    /// <summary>日志序号。</summary>
    public long Seq { get; init; }

    /// <summary>写入时刻（毫秒）。</summary>
    public long AtMs { get; init; }

    /// <summary>所处阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>写入类别（spatial/scalar/sequence/flag 等）。</summary>
    public string Kind { get; init; } = string.Empty;

    /// <summary>黑板键名。</summary>
    public string Key { get; init; } = string.Empty;

    /// <summary>雷达显示标签（如 NL-1、CRYSTAL）。</summary>
    public string Label { get; init; } = string.Empty;

    /// <summary>原始值摘要。</summary>
    public string? ValueSummary { get; init; }

    /// <summary>关联实体 ID。</summary>
    public ulong EntityId { get; init; }

    /// <summary>解析出的 X 坐标（若为空间地标）。</summary>
    public float? X { get; init; }

    /// <summary>解析出的 Z 坐标（若为空间地标）。</summary>
    public float? Z { get; init; }
}

/// <summary>日志 2D 回放单帧轨迹快照。</summary>
public sealed record CombatLogFrameDto
{
    /// <summary>帧序号。</summary>
    public long Frame { get; init; }

    /// <summary>相对开战毫秒。</summary>
    public long AtMs { get; init; }

    /// <summary>当前阶段。</summary>
    public string? Phase { get; init; }

    /// <summary>玩家客户端 X。</summary>
    public float ClientX { get; init; }

    /// <summary>玩家客户端 Z。</summary>
    public float ClientZ { get; init; }

    public long? ClientActorId { get; init; }
    public float? ClientFacingRad { get; init; }

    /// <summary>移动计划目标 X（若有）。</summary>
    public float? TargetX { get; init; }

    /// <summary>移动计划目标 Z（若有）。</summary>
    public float? TargetZ { get; init; }

    /// <summary>当前帧各实体姿态。</summary>
    public IReadOnlyList<ReplayActorFramePose> Actors { get; init; } = [];

    /// <summary>当前帧活跃读条/危险区。</summary>
    public IReadOnlyList<ReplayHazardTraceItem> Hazards { get; init; } = [];

    /// <summary>截至当前帧已建立的黑板持久地标。</summary>
    public IReadOnlyList<CombatLogBlackboardLandmarkDto> Landmarks { get; init; } = [];
}

/// <summary>Most recent solver intent before an observed incident.</summary>
public sealed record CombatLogSolverDecision(long AtMs, string Kind, string? Reason, float? X, float? Z);

/// <summary>A recorded interruption, unplanned hit or gap between GCD submissions.</summary>
public sealed record CombatLogReviewItem(long AtMs, string Kind, uint ActionId, string? Reason,
    long? GapMs, CombatLogSolverDecision? Decision, long? EndMs = null);

/// <summary>日志解析完整响应（<c>POST /api/parse-combat-log</c>）。</summary>
public sealed record ParseCombatLogResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>战斗元数据摘要。</summary>
    public CombatLogMetadataDto Metadata { get; init; } = new();

    public IReadOnlyList<CombatLogReviewItem> Review { get; init; } = [];
    public IReadOnlyList<CombatLogSolverDecision> SolverDecisions { get; init; } = [];

    /// <summary>全部 <c>cat="trust"</c> 事件。</summary>
    public IReadOnlyList<CombatLogTrustEventDto> TrustEvents { get; init; } = [];

    /// <summary>全部未规划受击诊断项。</summary>
    public IReadOnlyList<CombatLogUnplannedHitDto> UnplannedHits { get; init; } = [];

    /// <summary>全部主线程护栏熔断项。</summary>
    public IReadOnlyList<CombatLogGuardFallbackDto> GuardFallbacks { get; init; } = [];

    /// <summary>全部机制槽位重绑定项。</summary>
    public IReadOnlyList<CombatLogSlotRebindDto> SlotRebinds { get; init; } = [];

    /// <summary>全部黑板写入与持久地标。</summary>
    public IReadOnlyList<CombatLogBlackboardLandmarkDto> Landmarks { get; init; } = [];

    /// <summary>按时间顺序构建的 2D 轨迹帧。</summary>
    public IReadOnlyList<CombatLogFrameDto> Frames { get; init; } = [];
}

/// <summary>标点查询响应（<c>GET /api/waymarks</c>）。</summary>
public sealed record WaymarksQueryResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>副本短键。</summary>
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>攻略策略名。</summary>
    public string StrategyId { get; init; } = "default";

    /// <summary>解析来源（built-in / user-override / none）。</summary>
    public string Source { get; init; } = "none";

    /// <summary>是否存在激活标点。</summary>
    public bool HasWaymarks { get; init; }

    /// <summary>当前生效的标点预设（无标点时为空预设）。</summary>
    public AEAssist4.CombatReplay.Waymarks.WaymarkPresetDocument? Preset { get; init; }

    /// <summary>该副本全部可用标点策略列表。</summary>
    public IReadOnlyList<string> AvailableStrategies { get; init; } = [];
}

/// <summary>标点导入请求（<c>POST /api/waymarks/import</c>）。</summary>
public sealed record ImportWaymarksRequest
{
    /// <summary>副本短键。</summary>
    public string EncounterKey { get; init; } = string.Empty;

    /// <summary>目标策略名。</summary>
    public string StrategyId { get; init; } = "custom";

    /// <summary>粘贴的 <c>Em-Six/FFXIVWaymarkPresets</c> JSON（单对象或数组）。</summary>
    public string? JsonText { get; init; }

    /// <summary>是否持久化到用户覆写目录。</summary>
    public bool Persist { get; init; }

    /// <summary>是否清空该覆写（恢复无标点/内置）。</summary>
    public bool Clear { get; init; }
}

/// <summary>剧本预检请求（<c>POST /api/tape/inspect</c>）。</summary>
public sealed record InspectTapeRequest
{
    /// <summary>FFLogs / CombatLog 文件路径。</summary>
    public string? InputPath { get; init; }

    /// <summary>直接提交的 JSON / JSONL 文本。</summary>
    public string? InputContent { get; init; }

    /// <summary>输入格式（auto / fflogs / combat-log）。</summary>
    public string InputKind { get; init; } = "auto";

    /// <summary>可选副本短键提示。</summary>
    public string? EncounterKey { get; init; }

    /// <summary>可选攻略预设 ID。</summary>
    public string? StrategyId { get; init; }

    /// <summary>是否禁用标点。</summary>
    public bool DisableWaymarks { get; init; }
}

/// <summary>三引擎闭环回放请求（<c>POST /api/tri-replay</c>）。</summary>
public sealed record TriReplayRequest
{
    /// <summary>FFLogs / CombatLog 文件路径。</summary>
    public string? InputPath { get; init; }

    /// <summary>直接提交的 JSON / JSONL 文本。</summary>
    public string? InputContent { get; init; }

    /// <summary>输入格式（auto / fflogs / combat-log）。</summary>
    public string InputKind { get; init; } = "auto";

    /// <summary>可选副本短键。</summary>
    public string? EncounterKey { get; init; }

    /// <summary>期望替身职业（如 Pictomancer / Viper）。</summary>
    public string? RequestedJob { get; init; }

    /// <summary>显式指定替换目标 ActorId。</summary>
    public long? ExplicitTargetActorId { get; init; }

    /// <summary>显式指定替换站位。</summary>
    public string? ExplicitPartyPosition { get; init; }

    /// <summary>Trust 攻略预设 ID。</summary>
    public string? StrategyPresetId { get; init; }

    /// <summary>可选 ACR 目录。</summary>
    public string? AcrDirectory { get; init; }

    /// <summary>是否禁用标点。</summary>
    public bool DisableWaymarks { get; init; }

    /// <summary>可选显式粘贴的标点 JSON。</summary>
    public string? ExplicitWaymarksJson { get; init; }

    /// <summary>最大仿真时长毫秒（0 表示跑全长）。</summary>
    public long MaxSimDurationMs { get; init; }
}

/// <summary>三引擎闭环回放响应（<c>POST /api/tri-replay</c>）。</summary>
public sealed record TriReplayResponse
{
    /// <summary>是否成功。</summary>
    public bool Ok { get; init; } = true;

    /// <summary>三引擎完整报告。</summary>
    public required AEAssist4.CombatReplay.Engine.TriEngineReplayReport Report { get; init; }

    /// <summary>本场生效的标点预设（无标点时为空预设）。</summary>
    public AEAssist4.CombatReplay.Waymarks.WaymarkPresetDocument? Waymarks { get; init; }
}
