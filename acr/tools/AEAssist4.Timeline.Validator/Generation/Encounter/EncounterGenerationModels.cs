using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

/// <summary>副本轴分析选项。</summary>
public sealed record EncounterAnalysisOptions
{
    /// <summary>生成的副本轴 ID（如 <c>m2s</c>）。</summary>
    public string EncounterId { get; init; } = "encounter";

    /// <summary>可选显示标题。</summary>
    public string? Title { get; init; }

    /// <summary>可选 TerritoryId。</summary>
    public uint? TerritoryId { get; init; }

    /// <summary>可选 ContentId。</summary>
    public uint? ContentId { get; init; }

    /// <summary>可选 FFLogs Encounter ID。</summary>
    public int? FflogsEncounterId { get; init; }

    /// <summary>可选 FFLogs Zone ID。</summary>
    public int? ZoneId { get; init; }

    /// <summary>可选版本补丁标签。</summary>
    public string? Patch { get; init; }

    /// <summary>机制名覆盖表（技能 ID → 显示名）：用于游戏数据与 FFLogs 都缺名字、只剩 <c>unknown_&lt;hex&gt;</c> 占位名的技能。</summary>
    public IReadOnlyDictionary<uint, string>? NameOverrides { get; init; }

    /// <summary>无 <c>targetabilityupdate</c> 时基于全队攻击间隙推断停手的阈值（毫秒）。</summary>
    public long DowntimeGapThresholdMs { get; init; } = 4_000;

    /// <summary>固定时间收敛标准差上限（毫秒）。</summary>
    public double StableTimeStdDevMs { get; init; } = 1_500.0;

    /// <summary>触发阶段切分的绝对时间发散阈值（毫秒）。</summary>
    public double DivergentTimeStdDevMs { get; init; } = 5_000.0;

    /// <summary>血量切分阈值收敛标准差上限（百分比）。</summary>
    public double StableHpStdDevPercent { get; init; } = 2.0;

    /// <summary>机制事件蒸馏模式（默认 Auto：v2 缓存或有玩家防御施法时启用 4 信号玩家响应锚定蒸馏）。</summary>
    public EncounterEventFilterMode EventFilterMode { get; init; } = EncounterEventFilterMode.Auto;

    /// <summary>是否在 Lumina 与内置词典均缺失时，回退使用 FFLogs <c>actor.gameID</c> 作为 <c>DataId</c>（并写 unresolved 提醒复核）。</summary>
    public bool AllowUnverifiedGameIdFallback { get; init; }
}

/// <summary>副本轴证据条目。</summary>
public sealed record EncounterEvidenceEntry(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("claim")] string Claim,
    [property: JsonPropertyName("sources")] IReadOnlyList<string>? Sources = null,
    [property: JsonPropertyName("metrics")] IReadOnlyDictionary<string, double>? Metrics = null);

/// <summary>副本轴未决项条目（诚实记录无法从日志确定的信息）。</summary>
public sealed record EncounterUnresolvedEntry(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("detail")] string Detail,
    [property: JsonPropertyName("currentDefault")] string? CurrentDefault = null);

/// <summary>完整生成的 schema v4 副本轴分析产物。</summary>
public sealed record EncounterGenerationResult(
    string EncounterId,
    string Title,
    uint? TerritoryId,
    uint? ContentId,
    int? FflogsEncounterId,
    int? ZoneId,
    string? Patch,
    TimelineSchedule Schedule,
    IReadOnlyList<EncounterEvidenceEntry> Evidence,
    IReadOnlyList<EncounterUnresolvedEntry> Unresolved,
    IReadOnlyDictionary<string, string>? TitleI18n = null);
