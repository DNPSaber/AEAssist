using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Generation.Encounter;

namespace AEAssist4.Timeline.Validator.Generation.Job;

/// <summary>schema v4 职业时间轴脚本清单（<c>.job.json</c>）。</summary>
public sealed record JobTimelineDocument
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = TimelineDocumentValidator.SupportedSchemaVersion;

    [JsonPropertyName("kind")]
    public string Kind { get; init; } = "job";

    [JsonPropertyName("acrId")]
    public string AcrId { get; init; } = string.Empty;

    [JsonPropertyName("id")]
    public string Id { get; init; } = string.Empty;

    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    [JsonPropertyName("titleI18n")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, string>? TitleI18n { get; init; }

    [JsonPropertyName("territoryId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public uint? TerritoryId { get; init; }

    [JsonPropertyName("encounterId")]
    public string EncounterId { get; init; } = string.Empty;

    [JsonPropertyName("encounterHash")]
    public string EncounterHash { get; init; } = string.Empty;

    [JsonPropertyName("scripts")]
    public IReadOnlyList<string> Scripts { get; init; } = [];

    [JsonPropertyName("evidence")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EncounterEvidenceEntry>? Evidence { get; init; }

    [JsonPropertyName("unresolved")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<EncounterUnresolvedEntry>? Unresolved { get; init; }
}

/// <summary>职业时间轴清单 JSON 读写助手。</summary>
public static class JobTimelineSerializer
{
    /// <summary>共享序列化选项。</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>序列化职业时间轴清单为 JSON。</summary>
    public static string Serialize(JobTimelineDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return JsonSerializer.Serialize(document, JsonOptions);
    }

    /// <summary>从 JSON 反序列化职业时间轴清单。</summary>
    public static JobTimelineDocument Deserialize(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<JobTimelineDocument>(json, JsonOptions)
            ?? throw new FormatException("Invalid .job.json payload.");
    }
}
