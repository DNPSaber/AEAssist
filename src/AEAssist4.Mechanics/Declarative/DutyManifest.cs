using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>
/// 机制数据目录单一真源索引清单（<c>manifest.json</c>），彻底消除多份索引漂移。
/// </summary>
public sealed class DutyManifest
{
    /// <summary>当前支持的 schema 主版本号。</summary>
    public const int CurrentSchemaVersion = 1;

    /// <summary>清单 schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = CurrentSchemaVersion;

    /// <summary>数据包版本标签。</summary>
    [JsonPropertyName("dataVersion")]
    public string DataVersion { get; set; } = "1.0.0";

    /// <summary>副本元数据总表相对路径（默认 <c>duties.json</c>）。</summary>
    [JsonPropertyName("dutiesFile")]
    public string DutiesFile { get; set; } = "duties.json";

    /// <summary>各副本机制/攻略/标点资产条目列表。</summary>
    [JsonPropertyName("entries")]
    public List<DutyManifestEntry> Entries { get; set; } = [];
}

/// <summary>清单中单个副本的资产索引项。</summary>
public sealed class DutyManifestEntry
{
    /// <summary>全仓统一副本唯一标识（如 <c>ucob</c>、<c>m5s</c>）。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>真实区域 TerritoryId。</summary>
    [JsonPropertyName("territoryId")]
    public uint TerritoryId { get; set; }

    /// <summary>真实 ContentFinderCondition ID。</summary>
    [JsonPropertyName("contentFinderConditionId")]
    public uint ContentFinderConditionId { get; set; }

    /// <summary>声明式机制规则 JSON 相对路径（可选）。</summary>
    [JsonPropertyName("mechanicsFile")]
    public string? MechanicsFile { get; set; }

    /// <summary>多攻略配置文件相对路径（可选）。</summary>
    [JsonPropertyName("strategiesFile")]
    public string? StrategiesFile { get; set; }

    /// <summary>标点预设文件相对路径（可选）。</summary>
    [JsonPropertyName("waymarksFile")]
    public string? WaymarksFile { get; set; }

    /// <summary>是否为仅含特殊 C# 脚本的绝本。</summary>
    [JsonPropertyName("hasCustomScript")]
    public bool HasCustomScript { get; set; }
}
