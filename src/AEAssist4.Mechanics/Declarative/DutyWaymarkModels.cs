using System.Numerics;
using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>副本标点预设文档（<c>*.waymarks.json</c>，统一真实 CFC <c>mapId</c> 与 <c>strategyId</c>）。</summary>
public sealed class DutyWaymarksDocument
{
    /// <summary>schema 版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; set; } = DutyManifest.CurrentSchemaVersion;

    /// <summary>统一副本键。</summary>
    [JsonPropertyName("dutyKey")]
    public string DutyKey { get; set; } = string.Empty;

    /// <summary>真实 ContentFinderCondition MapID。</summary>
    [JsonPropertyName("mapId")]
    public uint MapId { get; set; }

    /// <summary>该副本下各攻略对应的标点预设集合。</summary>
    [JsonPropertyName("presets")]
    public List<DutyWaymarkPreset> Presets { get; set; } = [];
}

/// <summary>单套标点预设（严格绑定真实 CFC MapID 与 strategyId）。</summary>
public sealed class DutyWaymarkPreset
{
    /// <summary>真实 ContentFinderCondition MapID。</summary>
    [JsonPropertyName("mapId")]
    public uint MapId { get; set; }

    /// <summary>统一攻略标识（与 <c>*.strategies.json</c> 对齐）。</summary>
    [JsonPropertyName("strategyId")]
    public string StrategyId { get; set; } = "default";

    /// <summary>预设名称（ASCII）。</summary>
    [JsonPropertyName("name")]
    public string Name { get; set; } = "Default";

    /// <summary>标点 A..D 与 1..4 坐标列表。</summary>
    [JsonPropertyName("marks")]
    public Dictionary<string, WaymarkPointDto> Marks { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

/// <summary>单个场地标点三维坐标 DTO。</summary>
public sealed class WaymarkPointDto
{
    /// <summary>世界 X 坐标。</summary>
    [JsonPropertyName("x")]
    public float X { get; set; }
    /// <summary>世界 Y 坐标（高度）。</summary>
    [JsonPropertyName("y")]
    public float Y { get; set; }
    /// <summary>世界 Z 坐标。</summary>
    [JsonPropertyName("z")]
    public float Z { get; set; }

    /// <summary>转换为 <see cref="Vector3"/>。</summary>
    public Vector3 ToVector3() => new(X, Y, Z);
}
