using AEAssist4.ContentPacks;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>生成参数：包物理根（含 <c>global/</c> 与 <c>duties/</c>）与包元数据。</summary>
internal sealed record ContentPackIndexOptions(
    string PackDirectory,
    string PackId,
    string Origin,
    string SourceId,
    string Version,
    int Priority);

/// <summary>L0 <c>pack.json</c> 中的单个高难副本 L1 索引描述符。</summary>
internal sealed class ContentPackDutyIndexDescriptor
{
    public string DutyKey { get; init; } = string.Empty;
    public uint? TerritoryId { get; init; }
    public uint? CfcId { get; init; }
    public string? EncounterId { get; init; }
    public string Path { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public int EntryCount { get; init; }
    public int JobShardCount { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
}

/// <summary>L0 <c>pack.json</c> 中的单个常规副本大版本桶 L1 描述符。</summary>
internal sealed class ContentPackDutyBucketDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string Expansion { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public int EntryCount { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
    public IReadOnlyList<uint> TerritoryIds { get; init; } = [];
    public IReadOnlyList<string> DutyKeys { get; init; } = [];
    public IReadOnlyList<string> ScriptKeys { get; init; } = [];
}

/// <summary>L1 高难副本索引中的单个 L2 职业分片描述符。</summary>
internal sealed class ContentPackJobShardDescriptor
{
    public string AcrId { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public int EntryCount { get; init; }
}

/// <summary>L1 高难副本索引文档（<c>index/duties/&lt;dutyKey&gt;.index.json</c>）。</summary>
internal sealed class ContentPackDutyIndexDocument
{
    public string Schema { get; init; } = ContentPackValidator.ExpectedDutyIndexSchema;
    public int SchemaVersion { get; init; } = ContentPackValidator.ExpectedDutyIndexSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string DutyKey { get; init; } = string.Empty;
    public uint? TerritoryId { get; init; }
    public uint? CfcId { get; init; }
    public string? EncounterId { get; init; }
    public IReadOnlyList<ContentPackEntry> Entries { get; init; } = [];
    public IReadOnlyList<ContentPackJobShardDescriptor> JobShards { get; init; } = [];
}

/// <summary>L1 常规副本大版本桶文档（<c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
internal sealed class ContentPackDutyBucketDocument
{
    public string Schema { get; init; } = ContentPackValidator.ExpectedBucketIndexSchema;
    public int SchemaVersion { get; init; } = ContentPackValidator.ExpectedBucketIndexSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string BucketId { get; init; } = string.Empty;
    public string Expansion { get; init; } = string.Empty;
    public IReadOnlyList<ContentPackEntry> Entries { get; init; } = [];
}

/// <summary>L2 职业分片文档（<c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
internal sealed class ContentPackJobShardDocument
{
    public string Schema { get; init; } = ContentPackValidator.ExpectedJobShardSchema;
    public int SchemaVersion { get; init; } = ContentPackValidator.ExpectedJobShardSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string DutyKey { get; init; } = string.Empty;
    public string AcrId { get; init; } = string.Empty;
    public IReadOnlyList<ContentPackEntry> Entries { get; init; } = [];
}

/// <summary>单个已序列化的 L1/L2 索引文件产物（供暂存自检与原子落盘）。</summary>
internal sealed record ContentPackGeneratedIndexFile(
    string Kind,
    string Id,
    string Path,
    string Sha256,
    string Json,
    IReadOnlyList<ContentPackEntry> Entries);

/// <summary>生成出的 L0 薄 Merkle 根索引文档（写为 <c>pack.json</c>）及所有子索引文件。</summary>
internal sealed class ContentPackIndexDocument
{
    public string Schema { get; init; } = ContentPackValidator.ExpectedSchema;
    public int SchemaVersion { get; init; } = ContentPackValidator.ExpectedSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string Origin { get; init; } = "official";
    public string SourceId { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public int Priority { get; init; }
    public IReadOnlyList<ContentPackEntry> Static { get; init; } = [];
    public IReadOnlyList<ContentPackDutyIndexDescriptor> DutyIndexes { get; init; } = [];
    public IReadOnlyList<ContentPackDutyBucketDescriptor> DutyBuckets { get; init; } = [];
    public IReadOnlyList<ContentPackGeneratedIndexFile> IndexFiles { get; init; } = [];
}
