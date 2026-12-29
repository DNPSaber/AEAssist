namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>工具侧内容包 v2 角色常量（10 个角色，jobScript 已折叠进 jobAxis.files[]，overworldScript 仅限官方包）。</summary>
internal static class ContentPackRoleIds
{
    public const string EncounterScript = "encounterScript";
    public const string OverworldScript = "overworldScript";
    public const string EncounterAxis = "encounterAxis";
    public const string JobAxis = "jobAxis";
    public const string Forecast = "forecast";
    public const string Flow = "flow";
    public const string FlowScript = "flowScript";
    public const string Strategy = "strategy";
    public const string Waymark = "waymark";
    public const string Static = "static";

    public static readonly string[] All =
    [
        EncounterScript, OverworldScript, EncounterAxis, JobAxis, Forecast, Flow, FlowScript, Strategy, Waymark, Static,
    ];

    public static bool IsKnown(string? role) => role is not null && Array.IndexOf(All, role) >= 0;
}

/// <summary>Pack v2 三层 Merkle 索引 schema 与根别名常量。</summary>
internal static class ContentPackSchema
{
    public const string Name = "aeassist4-content-pack-v2";
    public const int Version = 2;
    public const string DutyIndexSchemaName = "aeassist4-content-pack-duty-v2";
    public const int DutyIndexSchemaVersion = 2;
    public const string BucketIndexSchemaName = "aeassist4-content-pack-bucket-v2";
    public const int BucketIndexSchemaVersion = 2;
    public const string JobShardSchemaName = "aeassist4-content-pack-job-shard-v2";
    public const int JobShardSchemaVersion = 2;
    public const string BundleRootAlias = "bundle";
}

/// <summary>生成参数：包物理根（含 <c>global/</c> 与 <c>duties/</c>）与包元数据。</summary>
internal sealed record ContentPackIndexOptions(
    string PackDirectory,
    string PackId,
    string Origin,
    string SourceId,
    string Version,
    int Priority);

/// <summary>文件组内的单个文件（<c>encounterScript</c> 仅 path+sha256；<c>jobAxis</c> 含 phaseIds）。</summary>
internal sealed record ContentPackFileRef(
    string Path,
    string Sha256,
    IReadOnlyList<string>? PhaseIds = null);

/// <summary>流程 Script 节点（步骤、脚本键与超时秒数）。</summary>
internal sealed record ContentPackFlowNode(string Id, string ScriptKey, string ScriptStep, int? ScriptTimeoutSec);

/// <summary>生成出的单个索引条目（工具内部模型；写出顺序由 codec 固定）。</summary>
internal sealed class ContentPackIndexEntry
{
    public string PackId { get; init; } = string.Empty;
    public string DutyKey { get; init; } = string.Empty;
    public string Role { get; init; } = string.Empty;
    public string Variant { get; init; } = string.Empty;
    public string Root { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public uint? TerritoryId { get; init; }
    public uint? CfcId { get; init; }
    public string? EncounterId { get; init; }
    public string? AcrId { get; init; }
    public string? AxisId { get; init; }
    public string? EncounterHash { get; init; }
    public string? ScriptKey { get; init; }
    public string? ScriptStep { get; init; }
    public string? StrategyId { get; init; }
    public string? ScriptDirectory { get; init; }
    public uint? DataId { get; init; }
    public string? OverworldCategory { get; init; }
    public string? Maturity { get; init; }
    public string? TableId { get; init; }
    public uint? MapId { get; init; }
    public string? UnknownStepResult { get; init; }
    public IReadOnlyList<string> ScriptSteps { get; init; } = [];
    public IReadOnlyList<string> PhaseIds { get; init; } = [];
    public IReadOnlyList<string> BranchTargets { get; init; } = [];
    public IReadOnlyList<ContentPackFlowNode> ScriptNodes { get; init; } = [];
    public IReadOnlyList<ContentPackFileRef> Files { get; init; } = [];
}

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
    public string Schema { get; init; } = ContentPackSchema.DutyIndexSchemaName;
    public int SchemaVersion { get; init; } = ContentPackSchema.DutyIndexSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string DutyKey { get; init; } = string.Empty;
    public uint? TerritoryId { get; init; }
    public uint? CfcId { get; init; }
    public string? EncounterId { get; init; }
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; init; } = [];
    public IReadOnlyList<ContentPackJobShardDescriptor> JobShards { get; init; } = [];
}

/// <summary>L1 常规副本大版本桶文档（<c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
internal sealed class ContentPackDutyBucketDocument
{
    public string Schema { get; init; } = ContentPackSchema.BucketIndexSchemaName;
    public int SchemaVersion { get; init; } = ContentPackSchema.BucketIndexSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string BucketId { get; init; } = string.Empty;
    public string Expansion { get; init; } = string.Empty;
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; init; } = [];
}

/// <summary>L2 职业分片文档（<c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
internal sealed class ContentPackJobShardDocument
{
    public string Schema { get; init; } = ContentPackSchema.JobShardSchemaName;
    public int SchemaVersion { get; init; } = ContentPackSchema.JobShardSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string DutyKey { get; init; } = string.Empty;
    public string AcrId { get; init; } = string.Empty;
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; init; } = [];
}

/// <summary>单个已序列化的 L1/L2 索引文件产物（供暂存自检与原子落盘）。</summary>
internal sealed record ContentPackGeneratedIndexFile(
    string Kind,
    string Id,
    string Path,
    string Sha256,
    string Json,
    IReadOnlyList<ContentPackIndexEntry> Entries);

/// <summary>生成出的 L0 薄 Merkle 根索引文档（写为 <c>pack.json</c>）及所有子索引文件。</summary>
internal sealed class ContentPackIndexDocument
{
    public string Schema { get; init; } = ContentPackSchema.Name;
    public int SchemaVersion { get; init; } = ContentPackSchema.Version;
    public string PackId { get; init; } = string.Empty;
    public string Origin { get; init; } = "official";
    public string SourceId { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public int Priority { get; init; }
    public IReadOnlyList<ContentPackIndexEntry> Static { get; init; } = [];
    public IReadOnlyList<ContentPackDutyIndexDescriptor> DutyIndexes { get; init; } = [];
    public IReadOnlyList<ContentPackDutyBucketDescriptor> DutyBuckets { get; init; } = [];
    public IReadOnlyList<ContentPackGeneratedIndexFile> IndexFiles { get; init; } = [];
}

/// <summary>工具侧校验问题（带条目定位）。</summary>
internal sealed record ContentPackIssue(
    string Code,
    string Message,
    int? EntryIndex = null,
    string? DutyKey = null,
    string? Role = null,
    string? Variant = null,
    string? Path = null,
    string? PackId = null,
    string? ShardId = null)
{
    public string Format()
    {
        string location;
        if (EntryIndex is { } index)
        {
            var shardPrefix = string.IsNullOrWhiteSpace(ShardId) ? string.Empty : $"index={ShardId} ";
            location = $"{shardPrefix}entries[{index}] (packId={PackId ?? "-"}, dutyKey={DutyKey ?? "-"}, role={Role ?? "-"}, variant={Variant ?? "-"}, path={Path ?? "-"})";
        }
        else if (!string.IsNullOrWhiteSpace(ShardId))
        {
            location = $"index={ShardId} (packId={PackId ?? "-"}, path={Path ?? "-"})";
        }
        else
        {
            location = $"pack (packId={PackId ?? "-"})";
        }

        return $"{location}: {Code}: {Message}";
    }
}

/// <summary>工具侧根映射：唯一根别名 <c>bundle</c>=包目录；<c>global/</c>、<c>duties/</c>、<c>index/</c> 为包内物理子目录。</summary>
internal sealed record ContentPackRootMap(string BundleRoot)
{
    public string GlobalRoot => Path.Combine(BundleRoot, "global");
    public string DutiesRoot => Path.Combine(BundleRoot, "duties");
    public string IndexRoot => Path.Combine(BundleRoot, "index");

    public static bool IsAllowedAlias(string? alias) => alias == ContentPackSchema.BundleRootAlias;

    public bool TryGetRoot(string? alias, out string rootDirectory)
    {
        if (alias == ContentPackSchema.BundleRootAlias && !string.IsNullOrWhiteSpace(BundleRoot))
        {
            rootDirectory = BundleRoot;
            return true;
        }

        rootDirectory = string.Empty;
        return false;
    }
}

/// <summary>工具侧 Pack v2 整包校验结果（保留解析条目与 L0/L1/L2 描述符计数）。</summary>
internal sealed class ContentPackPackValidationResult
{
    public ContentPackPackValidationResult(
        string? schema,
        int? schemaVersion,
        string? packId,
        string? origin,
        string? sourceId,
        string? version,
        int? priority,
        IReadOnlyList<ContentPackIndexEntry> entries,
        IReadOnlyList<ContentPackIssue> issues,
        IReadOnlyList<ContentPackDutyIndexDescriptor>? dutyIndexes = null,
        IReadOnlyList<ContentPackDutyBucketDescriptor>? dutyBuckets = null,
        int jobShardCount = 0)
    {
        Schema = schema;
        SchemaVersion = schemaVersion;
        PackId = packId;
        Origin = origin;
        SourceId = sourceId;
        Version = version;
        Priority = priority;
        Entries = entries;
        Issues = issues;
        DutyIndexes = dutyIndexes ?? [];
        DutyBuckets = dutyBuckets ?? [];
        JobShardCount = jobShardCount;
    }

    public string? Schema { get; }
    public int? SchemaVersion { get; }
    public string? PackId { get; }
    public string? Origin { get; }
    public string? SourceId { get; }
    public string? Version { get; }
    public int? Priority { get; }
    public IReadOnlyList<ContentPackDutyIndexDescriptor> DutyIndexes { get; }
    public IReadOnlyList<ContentPackDutyBucketDescriptor> DutyBuckets { get; }
    public int JobShardCount { get; }
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; }
    public IReadOnlyList<ContentPackIssue> Issues { get; }
    public bool IsValid => Issues.Count == 0;
}
