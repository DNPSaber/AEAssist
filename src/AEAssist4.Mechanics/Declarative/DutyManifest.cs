using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>
/// 机制数据目录单一真源索引清单（<c>global/duties/manifest.json</c>，所有路径均相对包根），彻底消除多份索引漂移。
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

    /// <summary>副本元数据总表相对包根路径（默认 <c>global/duties/metadata.json</c>）。</summary>
    [JsonPropertyName("dutiesFile")]
    public string DutiesFile { get; set; } = "global/duties/metadata.json";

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

    /// <summary>多攻略配置文件相对路径（可选）。</summary>
    [JsonPropertyName("strategiesFile")]
    public string? StrategiesFile { get; set; }

    /// <summary>标点预设文件相对路径（可选）。</summary>
    [JsonPropertyName("waymarksFile")]
    public string? WaymarksFile { get; set; }

    /// <summary>是否为包含自定义 C# 机制脚本的副本。</summary>
    [JsonPropertyName("hasCustomScript")]
    public bool HasCustomScript { get; set; }

    /// <summary>自定义脚本相对包根目录（可选；默认 <c>duties/&lt;dutyKey&gt;/scripts</c>）。</summary>
    [JsonPropertyName("scriptDirectory")]
    public string? ScriptDirectory { get; set; }

    /// <summary>解析生效的脚本相对包根目录。</summary>
    public string GetEffectiveScriptDirectory() =>
        !string.IsNullOrWhiteSpace(ScriptDirectory)
            ? ScriptDirectory.Trim()
            : $"duties/{DutyKey}/scripts";
}
