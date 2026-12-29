using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>Studio 加载工作区文件请求载荷（支持单轴/双轴加载及仅副本轴清空职业轴）。</summary>
internal sealed record LoadRequest
{
    public string? EncounterPath { get; init; }
    public string? JobPath { get; init; }
    public bool? ClearJob { get; init; }
}

/// <summary>Studio 计算副本时间轴指纹哈希请求载荷。</summary>
internal sealed record ComputeHashRequest
{
    public string? EncounterJson { get; init; }
}

/// <summary>Studio 计算副本时间轴指纹哈希响应载荷。</summary>
internal sealed record ComputeHashResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("encounterHash")] string EncounterHash);

/// <summary>Studio 离线校验请求载荷（支持 <see cref="Fast"/> 快速预览与全量多路径校验）。</summary>
internal sealed record ValidateRequest
{
    public string? EncounterJson { get; init; }
    public string? JobJson { get; init; }
    public IReadOnlyList<ScriptDraftItem>? Scripts { get; init; }
    public string? Levels { get; init; }
    public bool? Fast { get; init; }
}

/// <summary>Studio 保存/部署请求载荷。</summary>
internal sealed record SaveRequest
{
    public string? Mode { get; init; }
    public string? EncounterJson { get; init; }
    public string? JobJson { get; init; }
    public string? EncounterPath { get; init; }
    public string? JobPath { get; init; }
    public IReadOnlyList<ScriptDraftItem>? Scripts { get; init; }
    public bool? Backup { get; init; }
    /// <summary>部署目标受管包 id（导出带 Pack v2 <c>pack.json</c> 的包；禁止 <c>local</c> 与 <c>_official</c>）。</summary>
    public string? PackId { get; init; }
    /// <summary>可选部署目标草稿 id（发布到 <c>Packs/local/&lt;draftId&gt;/draft.json</c>）。</summary>
    public string? DraftId { get; init; }
    /// <summary>可选基包 id（发布草稿时默认为 <c>_official</c>）。</summary>
    public string? BasePackId { get; init; }
    /// <summary>可选包版本号（导出受管包时默认为 <c>1.0.0</c>）。</summary>
    public string? Version { get; init; }
    /// <summary>可选导出目录或 <c>.zip</c> 路径。</summary>
    public string? OutputPath { get; init; }
    /// <summary>是否导出为 <c>.zip</c>。</summary>
    public bool? ExportAsZip { get; init; }
}

/// <summary>Studio 显式发布工作区为本地稿请求载荷。</summary>
internal sealed record TimelinePublishDraftRequest
{
    public string? BasePackId { get; init; }
    public string? DraftId { get; init; }
    public string? EncounterJson { get; init; }
    public string? JobJson { get; init; }
    public IReadOnlyList<ScriptDraftItem>? Scripts { get; init; }
}

/// <summary>Studio 显式导出工作区为受管内容包请求载荷。</summary>
internal sealed record TimelineExportPackRequest
{
    public string? PackId { get; init; }
    public string? Version { get; init; }
    public string? SourceId { get; init; }
    public string? DisplayName { get; init; }
    public string? OutputPath { get; init; }
    public bool? ExportAsZip { get; init; }
}

/// <summary>Studio 草稿附带的 C# 脚本条目。</summary>
internal sealed record ScriptDraftItem
{
    public string RelativePath { get; init; } = string.Empty;
    public string? Content { get; init; }
}

/// <summary>Studio 通用 HTTP 错误响应载荷（含结构化错误码与模板参数，便于前端多语言展示）。</summary>
internal sealed record ApiErrorResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("errorCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = null,
    [property: JsonPropertyName("errorArgs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? ErrorArgs = null);

/// <summary>Studio 保存前置校验失败响应载荷。</summary>
internal sealed record SaveErrorResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("error")] string Error,
    [property: JsonPropertyName("validation")] ValidationReport Validation,
    [property: JsonPropertyName("errorCode"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ErrorCode = "STUDIO-SAVE-VALIDATION-FAILED",
    [property: JsonPropertyName("errorArgs"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? ErrorArgs = null);

/// <summary>Studio 保存或部署成功响应载荷（可选附带重读重解析后的最新脚本投影与诊断）。</summary>
internal sealed record SaveSuccessResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("savedPaths")] IReadOnlyList<string> SavedPaths,
    [property: JsonPropertyName("backupPaths")] IReadOnlyList<string> BackupPaths,
    [property: JsonPropertyName("validation")] ValidationReport Validation,
    [property: JsonPropertyName("projection"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] JobPlanProjection? Projection = null,
    [property: JsonPropertyName("parseDiagnostics"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<ParseJobDiagnosticProjection>? ParseDiagnostics = null,
    [property: JsonPropertyName("scripts"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<LoadedScriptState>? Scripts = null,
    [property: JsonPropertyName("jobJson"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? JobJson = null);

/// <summary>Studio 重新解析职业脚本并构建只读计划投影的请求载荷。</summary>
internal sealed record ParseJobRequest
{
    public string? EncounterJson { get; init; }
    public string? JobJson { get; init; }
    public string? JobPath { get; init; }
    public IReadOnlyList<ScriptDraftItem>? Scripts { get; init; }
    public bool? ReloadFromDisk { get; init; }
}

/// <summary>Studio 重新解析职业脚本响应载荷。</summary>
internal sealed record ParseJobResponse
{
    [JsonPropertyName("ok")]
    public bool Ok { get; init; }

    [JsonPropertyName("projection")]
    public JobPlanProjection? Projection { get; init; }

    [JsonPropertyName("scripts")]
    public IReadOnlyList<LoadedScriptState>? Scripts { get; init; }

    [JsonPropertyName("diagnostics")]
    public IReadOnlyList<ParseJobDiagnosticProjection> Diagnostics { get; init; } = [];

    [JsonPropertyName("jobJson")]
    public string? JobJson { get; init; }
}

/// <summary>Studio 工作区完整状态快照（用于 <c>/api/state</c> 与 <c>/api/load</c>）。</summary>
internal sealed record StudioStateResponse
{
    public bool Ok { get; init; }
    public string PacksDir { get; init; } = string.Empty;
    public string DefaultLang { get; init; } = TimelineLocale.En;
    public string LangSource { get; init; } = "os";
    public StudioLocalizationBundle? Localization { get; init; }
    public IReadOnlyList<DiscoveredEncounterItem> DiscoveredEncounters { get; init; } = [];
    public IReadOnlyList<DiscoveredJobItem> DiscoveredJobs { get; init; } = [];
    public LoadedEncounterState? Encounter { get; init; }
    public LoadedJobState? Job { get; init; }
    public IReadOnlyList<LoadedScriptState> Scripts { get; init; } = [];
    public JobPlanProjection? Projection { get; init; }
    public IReadOnlyList<ParseJobDiagnosticProjection>? ParseDiagnostics { get; init; }
    public IReadOnlyList<DiscoveredJobProfileInfo> JobProfiles { get; init; } = [];
    public IReadOnlyList<AcrCapabilityManifest> Capabilities { get; init; } = [];
}

/// <summary>Studio 前端统一多语言资源包（游戏词典、职业动作键映射、ACR 内嵌文案与控件标签键）。</summary>
internal sealed record StudioLocalizationBundle
{
    [JsonPropertyName("gameDict")]
    public StudioGameDictionary? GameDict { get; init; }

    [JsonPropertyName("actionKeys")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, uint>> ActionKeys { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, uint>>(StringComparer.Ordinal);

    [JsonPropertyName("commandActionKeys")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> CommandActionKeys { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("acrLoc")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>> AcrLoc { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>>>(StringComparer.Ordinal);

    [JsonPropertyName("mutationLabelKeys")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> MutationLabelKeys { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("hotkeyLabelKeys")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> HotkeyLabelKeys { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);
}

/// <summary>多语言游戏词典载荷（映射自 <c>global/i18n/game-dict.json</c>）。</summary>
internal sealed record StudioGameDictionary
{
    [JsonPropertyName("actions")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Actions { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("territories")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Territories { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("contents")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Contents { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("jobs")]
    public IReadOnlyDictionary<string, StudioGameJobEntry> Jobs { get; init; } =
        new Dictionary<string, StudioGameJobEntry>(StringComparer.Ordinal);

    [JsonPropertyName("roles")]
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Roles { get; init; } =
        new Dictionary<string, IReadOnlyDictionary<string, string>>(StringComparer.Ordinal);

    [JsonPropertyName("targets")]
    public IReadOnlyDictionary<string, StudioGameTargetEntry> Targets { get; init; } =
        new Dictionary<string, StudioGameTargetEntry>(StringComparer.Ordinal);
}

/// <summary>多语言游戏词典中的目标实体条目。</summary>
internal sealed record StudioGameTargetEntry
{
    [JsonPropertyName("zh-CN")]
    public string? ZhCn { get; init; }

    [JsonPropertyName("en")]
    public string? En { get; init; }

    [JsonPropertyName("bnpcNameId")]
    public uint? BnpcNameId { get; init; }
}

/// <summary>多语言游戏词典中的职业条目。</summary>
internal sealed record StudioGameJobEntry
{
    [JsonPropertyName("jobId")]
    public uint JobId { get; init; }

    [JsonPropertyName("role")]
    public string Role { get; init; } = string.Empty;

    [JsonPropertyName("zh-CN")]
    public string? ZhCn { get; init; }

    [JsonPropertyName("en")]
    public string? En { get; init; }
}

/// <summary>已扫描发现的副本时间轴摘要。</summary>
internal sealed record DiscoveredEncounterItem(
    string Name,
    string Path,
    uint? TerritoryId,
    string EncounterId,
    IReadOnlyDictionary<string, string>? TitleI18n = null,
    uint? ContentId = null,
    string Tier = "custom",
    bool ReadOnly = false,
    string? PackId = null);

/// <summary>已扫描发现的职业时间轴摘要。</summary>
internal sealed record DiscoveredJobItem(
    string Name,
    string Path,
    uint? TerritoryId,
    string? AcrId,
    string EncounterId,
    IReadOnlyDictionary<string, string>? TitleI18n = null,
    string Tier = "custom",
    bool ReadOnly = false,
    string? PackId = null);

/// <summary>当前会话已加载的副本时间轴状态。</summary>
internal sealed record LoadedEncounterState(string Path, string Json, string? EncounterId, string? EncounterHash);

/// <summary>当前会话已加载的职业时间轴状态。</summary>
internal sealed record LoadedJobState(string Path, string Json, string? AcrId, string? EncounterId);

/// <summary>当前会话已加载的 C# 扩展脚本内容。</summary>
internal sealed record LoadedScriptState(
    [property: JsonPropertyName("path")] string Path,
    [property: JsonPropertyName("relativePath")] string RelativePath,
    [property: JsonPropertyName("content")] string Content);

/// <summary>已加载的职业配置档案元信息。</summary>
internal sealed record DiscoveredJobProfileInfo(
    string Name,
    string Path,
    string AcrId,
    string JobName,
    string Role,
    BurstProfileSpec BurstProfile,
    IReadOnlyList<MitigationSkillSpec> MitigationProfile);
