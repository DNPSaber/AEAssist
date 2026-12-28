namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>工具侧内容包角色常量（与宿主 <c>AEAssist4.ContentPacks.ContentPackRoles</c> 对齐）。</summary>
internal static class ContentPackRoleIds
{
    public const string EncounterScript = "encounterScript";
    public const string EncounterAxis = "encounterAxis";
    public const string JobAxis = "jobAxis";
    public const string JobScript = "jobScript";
    public const string Forecast = "forecast";
    public const string Flow = "flow";
    public const string FlowScript = "flowScript";
    public const string Strategy = "strategy";
    public const string Waymark = "waymark";
    public const string Static = "static";

    public static readonly string[] All =
    [
        EncounterScript, EncounterAxis, JobAxis, JobScript, Forecast, Flow, FlowScript, Strategy, Waymark, Static,
    ];

    public static bool IsKnown(string? role) => role is not null && Array.IndexOf(All, role) >= 0;
}

/// <summary>逻辑索引清单 schema 与根别名常量。</summary>
internal static class ContentPackSchema
{
    public const string Name = "aeassist4-content-pack-v1";
    public const int Version = 1;
    public const string ShardSchemaName = "aeassist4-content-pack-shard-v1";
    public const int ShardSchemaVersion = 1;
    public const string DutiesRootAlias = "duties";
    public const string TimelineRootAlias = "timeline";
    public const string BundleRootAlias = "bundle";
}

/// <summary>生成参数：包物理根（唯一根，内含 duties/、timeline/）与包元数据。</summary>
internal sealed record ContentPackIndexOptions(
    string PackDirectory,
    string PackId,
    string Origin,
    string SourceId,
    string Version,
    int Priority);

/// <summary>多文件编译组内的单个文件（根内相对路径 + 小写 SHA-256）。</summary>
internal sealed record ContentPackFileRef(string Path, string Sha256);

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
    public string? TableId { get; init; }
    public uint? MapId { get; init; }
    public string? UnknownStepResult { get; init; }
    public IReadOnlyList<string> ScriptSteps { get; init; } = [];
    public IReadOnlyList<string> Scripts { get; init; } = [];
    public IReadOnlyList<string> PhaseIds { get; init; } = [];
    public IReadOnlyList<string> BranchTargets { get; init; } = [];
    public IReadOnlyList<ContentPackFlowNode> ScriptNodes { get; init; } = [];
    public IReadOnlyList<ContentPackFileRef> Files { get; init; } = [];
}

/// <summary>根 <c>pack.json</c> 中声明的单个分片路由描述符。</summary>
internal sealed class ContentPackShardDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string Path { get; init; } = string.Empty;
    public string Sha256 { get; init; } = string.Empty;
    public int EntryCount { get; init; }
    public IReadOnlyList<string> Roles { get; init; } = [];
    public IReadOnlyList<string> DutyKeys { get; init; } = [];
    public IReadOnlyList<uint> TerritoryIds { get; init; } = [];
    public IReadOnlyList<string> EncounterIds { get; init; } = [];
    public IReadOnlyList<string> AcrIds { get; init; } = [];
}

/// <summary>分片清单文件内容（写为 <c>shards/.../*.shard.json</c>）。</summary>
internal sealed class ContentPackShardDocument
{
    public string Schema { get; init; } = ContentPackSchema.ShardSchemaName;
    public int SchemaVersion { get; init; } = ContentPackSchema.ShardSchemaVersion;
    public string PackId { get; init; } = string.Empty;
    public string SourceId { get; init; } = string.Empty;
    public string ShardId { get; init; } = string.Empty;
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; init; } = [];
}

/// <summary>已序列化的分片产物（供自检与原子落盘）。</summary>
internal sealed record ContentPackShardFile(
    ContentPackShardDescriptor Descriptor,
    ContentPackShardDocument Document,
    string Json);

/// <summary>生成出的完整逻辑索引文档（写为 <c>pack.json</c>）。</summary>
internal sealed class ContentPackIndexDocument
{
    public string Schema { get; init; } = ContentPackSchema.Name;
    public int SchemaVersion { get; init; } = ContentPackSchema.Version;
    public string PackId { get; init; } = string.Empty;
    public string Origin { get; init; } = "official";
    public string SourceId { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public int Priority { get; init; }
    public IReadOnlyList<ContentPackShardDescriptor> Shards { get; init; } = [];
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; init; } = [];
    public IReadOnlyList<ContentPackShardFile> ShardFiles { get; init; } = [];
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
            var shardPrefix = string.IsNullOrWhiteSpace(ShardId) ? string.Empty : $"shard={ShardId} ";
            location = $"{shardPrefix}entries[{index}] (packId={PackId ?? "-"}, dutyKey={DutyKey ?? "-"}, role={Role ?? "-"}, variant={Variant ?? "-"}, path={Path ?? "-"})";
        }
        else if (!string.IsNullOrWhiteSpace(ShardId))
        {
            location = $"shard={ShardId} (packId={PackId ?? "-"}, path={Path ?? "-"})";
        }
        else
        {
            location = $"pack (packId={PackId ?? "-"})";
        }

        return $"{location}: {Code}: {Message}";
    }
}

/// <summary>工具侧根映射：仅 bundle=包目录；duties/timeline 只是包内物理子目录。</summary>
internal sealed record ContentPackRootMap(string BundleRoot)
{
    public string DutiesRoot => Path.Combine(BundleRoot, "duties");
    public string TimelineRoot => Path.Combine(BundleRoot, "timeline");

    public static bool IsAllowedAlias(string? alias) => alias == "bundle";

    public bool TryGetRoot(string? alias, out string rootDirectory)
    {
        if (alias == "bundle" && !string.IsNullOrWhiteSpace(BundleRoot))
        {
            rootDirectory = BundleRoot;
            return true;
        }

        rootDirectory = string.Empty;
        return false;
    }
}

/// <summary>工具侧 pack.json 校验结果（保留解析条目供定位与计数）。</summary>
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
        IReadOnlyList<ContentPackShardDescriptor>? shards = null)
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
        Shards = shards ?? [];
    }

    public string? Schema { get; }
    public int? SchemaVersion { get; }
    public string? PackId { get; }
    public string? Origin { get; }
    public string? SourceId { get; }
    public string? Version { get; }
    public int? Priority { get; }
    public IReadOnlyList<ContentPackShardDescriptor> Shards { get; }
    public IReadOnlyList<ContentPackIndexEntry> Entries { get; }
    public IReadOnlyList<ContentPackIssue> Issues { get; }
    public bool IsValid => Issues.Count == 0;
}
