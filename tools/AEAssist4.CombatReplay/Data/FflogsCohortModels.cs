using System.Net;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Data;

/// <summary>FFLogs 服务端维护（HTTP 503）熔断异常，调用方应立即保存断点并退出。</summary>
public sealed class FflogsMaintenanceException : HttpRequestException
{
    /// <summary>构造维护熔断异常。</summary>
    public FflogsMaintenanceException(string message, TimeSpan? retryAfter = null, Exception? inner = null)
        : base(message, inner, HttpStatusCode.ServiceUnavailable)
    {
        RetryAfter = retryAfter;
    }

    /// <summary>服务端建议的重试等待时长（若响应头提供）。</summary>
    public TimeSpan? RetryAfter { get; }
}

/// <summary>FFLogs v2 GraphQL 速率限制配额快照。</summary>
public sealed record FflogsRateLimitSnapshot(
    [property: JsonPropertyName("limitPerHour")] double LimitPerHour,
    [property: JsonPropertyName("pointsSpentThisHour")] double PointsSpentThisHour,
    [property: JsonPropertyName("pointsResetIn")] int PointsResetInSec)
{
    /// <summary>当前小时已消耗配额占比（0.0..1.0+）。</summary>
    [JsonIgnore]
    public double UsageRatio => LimitPerHour > 0 ? PointsSpentThisHour / LimitPerHour : 0.0;
}

/// <summary>排行榜分页采集到的候选击杀战斗条目。</summary>
public sealed record FflogsRankedFightCandidate
{
    /// <summary>FFLogs 报告代码。</summary>
    [JsonPropertyName("reportCode")]
    public string ReportCode { get; init; } = string.Empty;

    /// <summary>报告内战斗编号。</summary>
    [JsonPropertyName("fightId")]
    public int FightId { get; init; }

    /// <summary>站点区域。</summary>
    [JsonPropertyName("realm")]
    public FflogsRealm Realm { get; init; } = FflogsRealm.Cn;

    /// <summary>战斗时长（毫秒）。</summary>
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; init; }

    /// <summary>排行榜上榜角色职业名（若返回）。</summary>
    [JsonPropertyName("jobClass")]
    public string? JobClass { get; init; }

    /// <summary>分层四分位桶标签（Q1..Q4）。</summary>
    [JsonPropertyName("bucket")]
    public string Bucket { get; init; } = "Q1";

    /// <summary>数据集切分标签（train / holdout）。</summary>
    [JsonPropertyName("split")]
    public string Split { get; init; } = "train";
}

/// <summary>分层队列清单中的单场战斗记录与断点状态。</summary>
public sealed record FflogsCohortEntry
{
    /// <summary>FFLogs 报告代码。</summary>
    [JsonPropertyName("reportCode")]
    public string ReportCode { get; init; } = string.Empty;

    /// <summary>报告内战斗编号。</summary>
    [JsonPropertyName("fightId")]
    public int FightId { get; init; }

    /// <summary>站点区域。</summary>
    [JsonPropertyName("realm")]
    public string Realm { get; init; } = "cn";

    /// <summary>四分位时长桶（Q1..Q4）。</summary>
    [JsonPropertyName("bucket")]
    public string Bucket { get; init; } = "Q1";

    /// <summary>切分标签（train / holdout）。</summary>
    [JsonPropertyName("split")]
    public string Split { get; init; } = "train";

    /// <summary>战斗时长（毫秒）。</summary>
    [JsonPropertyName("durationMs")]
    public long DurationMs { get; init; }

    /// <summary>采集状态（pending / fetched / skipped）。</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = "pending";

    /// <summary>本地缓存 JSON 路径。</summary>
    [JsonPropertyName("bundlePath")]
    public string? BundlePath { get; init; }

    /// <summary>本地缓存 schema 版本号。</summary>
    [JsonPropertyName("cacheSchemaVersion")]
    public int CacheSchemaVersion { get; init; }

    /// <summary>是否满足 0 死亡目标职能门禁。</summary>
    [JsonPropertyName("zeroDeathRolePassed")]
    public bool? ZeroDeathRolePassed { get; init; }

    /// <summary>命中的 0 死亡替身玩家名称。</summary>
    [JsonPropertyName("matchedActorName")]
    public string? MatchedActorName { get; init; }

    /// <summary>命中的 0 死亡替身职业。</summary>
    [JsonPropertyName("matchedJob")]
    public string? MatchedJob { get; init; }

    /// <summary>若被跳过，记录原因。</summary>
    [JsonPropertyName("skipReason")]
    public string? SkipReason { get; init; }
}

/// <summary>分层队列采样与断点续传清单（<c>cohort.json</c>）。</summary>
public sealed record FflogsCohortManifest
{
    /// <summary>清单 schema 版本号。</summary>
    public const int CurrentSchemaVersion = 2;

    /// <summary>清单 schema 版本号。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    /// <summary>FFLogs 副本 Encounter ID。</summary>
    [JsonPropertyName("encounterId")]
    public int EncounterId { get; init; }

    /// <summary>可选副本短键（如 fru / m12s）。</summary>
    [JsonPropertyName("encounterKey")]
    public string? EncounterKey { get; init; }

    /// <summary>站点区域（cn / global）。</summary>
    [JsonPropertyName("realm")]
    public string Realm { get; init; } = "cn";

    /// <summary>目标样本总数（硬下限 &gt;= 20）。</summary>
    [JsonPropertyName("requestedCount")]
    public int RequestedCount { get; init; }

    /// <summary>训练集比例（默认 0.70）。</summary>
    [JsonPropertyName("trainRatio")]
    public double TrainRatio { get; init; } = 0.70;

    /// <summary>单个报告最大收录场次（&lt;= 2）。</summary>
    [JsonPropertyName("maxPerReport")]
    public int MaxPerReport { get; init; } = 2;

    /// <summary>要求 0 死亡且高在场率的职能过滤条件（如 magic）。</summary>
    [JsonPropertyName("requireZeroDeathRole")]
    public string? RequireZeroDeathRole { get; init; }

    /// <summary>任务状态（in_progress / completed / interrupted_maintenance / interrupted_error）。</summary>
    [JsonPropertyName("status")]
    public string Status { get; init; } = "in_progress";

    /// <summary>最近更新时间（ISO-8601 UTC）。</summary>
    [JsonPropertyName("updatedAtUtc")]
    public string UpdatedAtUtc { get; init; } = DateTimeOffset.UtcNow.ToString("O");

    /// <summary>最后一次错误或熔断信息。</summary>
    [JsonPropertyName("lastError")]
    public string? LastError { get; init; }

    /// <summary>各桶已选入或跳过的战斗清单。</summary>
    [JsonPropertyName("entries")]
    public IReadOnlyList<FflogsCohortEntry> Entries { get; init; } = [];

    /// <summary>按四分位桶保存的候补候选池（供断点续传与同桶递补）。</summary>
    [JsonPropertyName("backfillPool")]
    public IReadOnlyDictionary<string, IReadOnlyList<FflogsRankedFightCandidate>> BackfillPool { get; init; }
        = new Dictionary<string, IReadOnlyList<FflogsRankedFightCandidate>>();
}
