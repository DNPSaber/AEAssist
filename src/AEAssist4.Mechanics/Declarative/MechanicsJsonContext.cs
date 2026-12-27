using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.Mechanics;

/// <summary>机制库 JSON 源生成序列化上下文（零反射、AOT/Trim 友好、高速加载）。</summary>
[JsonSourceGenerationOptions(
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(DutyManifest))]
[JsonSerializable(typeof(DutiesMetadataDocument))]
[JsonSerializable(typeof(OverworldRegistryDocument))]
[JsonSerializable(typeof(OverworldEntry))]
[JsonSerializable(typeof(DutyStrategiesDocument))]
[JsonSerializable(typeof(DutyWaymarksDocument))]
[JsonSerializable(typeof(StrategyChoreographyCueDto))]
[JsonSerializable(typeof(List<StrategyChoreographyCueDto>))]
[JsonSerializable(typeof(ChoreographyRoleAssignmentDto))]
[JsonSerializable(typeof(List<ChoreographyRoleAssignmentDto>))]
[JsonSerializable(typeof(ChoreographyAnchorDto))]
[JsonSerializable(typeof(List<ChoreographyAnchorDto>))]
public sealed partial class MechanicsJsonContext : JsonSerializerContext
{
}
