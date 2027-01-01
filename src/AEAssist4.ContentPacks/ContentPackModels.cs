namespace AEAssist4.ContentPacks;

/// <summary>内容包角色常量（Pack v2 固定 10 种角色；旧 <c>jobScript</c> 已折叠进 <c>jobAxis.files[]</c> 并移除；<c>overworldScript</c> 仅限官方包）。</summary>
public static class ContentPackRoles
{
    /// <summary>机制脚本编译组（一组文件一个条目）。</summary>
    public const string EncounterScript = "encounterScript";
    /// <summary>野外机制脚本编译组（仅官方包；一组文件一个条目）。</summary>
    public const string OverworldScript = "overworldScript";
    /// <summary>副本轴 v4。</summary>
    public const string EncounterAxis = "encounterAxis";
    /// <summary>职业对策轴 v4（含折叠阶段脚本清单 <c>files[]</c>）。</summary>
    public const string JobAxis = "jobAxis";
    /// <summary>可选预报伴随文件。</summary>
    public const string Forecast = "forecast";
    /// <summary>DutyFlow 流程 JSON。</summary>
    public const string Flow = "flow";
    /// <summary>DutyFlow 隔离流程脚本 C#。</summary>
    public const string FlowScript = "flowScript";
    /// <summary>多攻略预设。</summary>
    public const string Strategy = "strategy";
    /// <summary>标点预设。</summary>
    public const string Waymark = "waymark";
    /// <summary>全局静态表（保留作用域 @global）。</summary>
    public const string Static = "static";

    /// <summary>全部已知角色（10 项）。</summary>
    public static IReadOnlyList<string> All { get; } =
        [EncounterScript, OverworldScript, EncounterAxis, JobAxis, Forecast, Flow, FlowScript, Strategy, Waymark, Static];

    /// <summary>判断角色名是否为已知角色。</summary>
    public static bool IsKnown(string? role) => role is not null && All.Contains(role, StringComparer.Ordinal);
}

/// <summary>多文件编译组（<c>encounterScript</c>）或职业轴折叠脚本（<c>jobAxis</c>）内的单个文件（根内相对路径 + 小写 SHA-256 + 可选阶段集合）。</summary>
public sealed record ContentPackFile(string Path, string Sha256, IReadOnlyList<string>? PhaseIds = null)
{
    /// <summary>该文件声明覆盖的阶段集合（<c>encounterScript</c> 为空；<c>jobAxis</c> 折叠脚本可含阶段名）。</summary>
    public IReadOnlyList<string> EffectivePhaseIds => PhaseIds ?? [];
}

/// <summary>流程 Script 节点绑定（步骤、脚本键与超时秒数）。</summary>
public sealed record ContentPackFlowScriptNode(
    string Id,
    string ScriptKey,
    string ScriptStep,
    int? ScriptTimeoutSec);

/// <summary>内容包条目（已解析的只读视图；身份唯一键为 sourceId + dutyKey + role + variant）。</summary>
public sealed class ContentPackEntry
{
    /// <summary>来源标识（同一来源跨包合并时仍按 sourceId 判同源）。</summary>
    public required string SourceId { get; init; }
    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
    /// <summary>规范副本键（与目录/encounterId 一致，全局静态表为 <c>@global</c>）。</summary>
    public required string DutyKey { get; init; }
    /// <summary>条目角色。</summary>
    public required string Role { get; init; }
    /// <summary>角色内变体（encounterId / acrId / scriptKey / strategyId / main / default 等）。</summary>
    public required string Variant { get; init; }
    /// <summary>受限根别名：仅 <c>bundle</c>（包自身物理根）。</summary>
    public required string RootAlias { get; init; }
    /// <summary>根内相对路径（encounterScript / overworldScript 为编译组目录，其他角色为文件）。</summary>
    public required string Path { get; init; }
    /// <summary>文件哈希（含 jobAxis 的 .job.json 文件哈希）或 encounterScript 编译组聚合哈希（小写 SHA-256）。</summary>
    public required string Sha256 { get; init; }

    /// <summary>TerritoryId（副本轴/职业轴/机制脚本/流程/流程脚本）。</summary>
    public uint? TerritoryId { get; init; }
    /// <summary>ContentFinderConditionId（副本轴/流程/标点）。</summary>
    public uint? CfcId { get; init; }
    /// <summary>副本轴 encounterId（职业轴/预报的绑定键）。</summary>
    public string? EncounterId { get; init; }
    /// <summary>ACR 包 id（如 ai.bard）。</summary>
    public string? AcrId { get; init; }
    /// <summary>职业轴自身稳定 id（如 bard-m10s）。</summary>
    public string? AxisId { get; init; }
    /// <summary>副本轴语义哈希（职业轴/预报绑定）。</summary>
    public string? EncounterHash { get; init; }
    /// <summary>流程脚本键（如 1062_snowcloak）。</summary>
    public string? ScriptKey { get; init; }
    /// <summary>单步骤流程脚本的唯一步骤键（多步骤时见 ScriptSteps）。</summary>
    public string? ScriptStep { get; init; }
    /// <summary>攻略/标点预设 id。</summary>
    public string? StrategyId { get; init; }
    /// <summary>机制脚本编译组目录（与 Path 相同）。</summary>
    public string? ScriptDirectory { get; init; }
    /// <summary>野外敌对目标 DataId/OID（overworldScript 角色）。</summary>
    public uint? DataId { get; init; }
    /// <summary>野外遭遇分类：fate / hunt / quest / goldsaucer / removed（overworldScript 角色）。</summary>
    public string? OverworldCategory { get; init; }
    /// <summary>野外脚本成熟度：Verified / Contributed / WIP（overworldScript 角色）。</summary>
    public string? Maturity { get; init; }
    /// <summary>全局静态表标识。</summary>
    public string? TableId { get; init; }
    /// <summary>标点预设的 CFC mapId（waymark 角色）。</summary>
    public uint? MapId { get; init; }
    /// <summary>流程脚本对未知步骤的失败分支语义（如 fail）。</summary>
    public string? UnknownStepResult { get; init; }
    /// <summary>流程 Script 节点绑定的全部步骤（按流程顺序）。</summary>
    public IReadOnlyList<string> ScriptSteps { get; init; } = [];
    /// <summary>已声明的阶段集合（副本轴 phaseIds）。</summary>
    public IReadOnlyList<string> PhaseIds { get; init; } = [];
    /// <summary>副本轴阶段转场的目标阶段集合（去重排序）。</summary>
    public IReadOnlyList<string> BranchTargets { get; init; } = [];
    /// <summary>流程 Script 节点（含 scriptTimeoutSec）。</summary>
    public IReadOnlyList<ContentPackFlowScriptNode> ScriptNodes { get; init; } = [];
    /// <summary>多文件编译组（encounterScript）或职业轴折叠阶段脚本（jobAxis）文件清单（按路径排序）。</summary>
    public IReadOnlyList<ContentPackFile> Files { get; init; } = [];

    /// <summary>角色/变体身份键（用于诊断）。</summary>
    public string IdentityLabel => $"(dutyKey={DutyKey}, role={Role}, variant={Variant})";
}

/// <summary>L0 <c>pack.json</c> 中声明的高难副本 L1 索引描述符（<c>index/duties/&lt;dutyKey&gt;.index.json</c>）。</summary>
public sealed class ContentPackDutyIndexDescriptor
{
    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
    /// <summary>所属来源标识。</summary>
    public required string SourceId { get; init; }
    /// <summary>规范副本键。</summary>
    public required string DutyKey { get; init; }
    /// <summary>副本 TerritoryId（可选）。</summary>
    public uint? TerritoryId { get; init; }
    /// <summary>副本 ContentFinderConditionId（可选）。</summary>
    public uint? CfcId { get; init; }
    /// <summary>副本轴 encounterId（可选）。</summary>
    public string? EncounterId { get; init; }
    /// <summary>L1 副本索引相对包根路径（<c>index/duties/&lt;dutyKey&gt;.index.json</c>）。</summary>
    public required string Path { get; init; }
    /// <summary>L1 文件字节的小写 SHA-256。</summary>
    public required string Sha256 { get; init; }
    /// <summary>L1 文件直接包含的非职业轴条目数量。</summary>
    public required int EntryCount { get; init; }
    /// <summary>L1 文件引用的 L2 职业轴分片数量。</summary>
    public required int JobShardCount { get; init; }
    /// <summary>该副本在 L1 与其 L2 分片中包含的全部角色并集。</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];
}

/// <summary>L0 <c>pack.json</c> 中声明的常规副本资料片分桶 L1 索引描述符（<c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
public sealed class ContentPackBucketDescriptor
{
    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
    /// <summary>所属来源标识。</summary>
    public required string SourceId { get; init; }
    /// <summary>分桶唯一 id（<c>duties/bucket-&lt;exp&gt;</c>）。</summary>
    public required string Id { get; init; }
    /// <summary>资料片/专用分桶短名（arr/hw/sb/shb/ew/dt/global/overworld）。</summary>
    public required string Expansion { get; init; }
    /// <summary>L1 分桶文件相对包根路径（<c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
    public required string Path { get; init; }
    /// <summary>L1 分桶文件字节的小写 SHA-256。</summary>
    public required string Sha256 { get; init; }
    /// <summary>L1 分桶声明的条目数量。</summary>
    public required int EntryCount { get; init; }
    /// <summary>分桶包含的角色集合。</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];
    /// <summary>分桶覆盖的 TerritoryId 集合。</summary>
    public IReadOnlyList<uint> TerritoryIds { get; init; } = [];
    /// <summary>分桶覆盖的规范 <c>dutyKey</c> 集合。</summary>
    public IReadOnlyList<string> DutyKeys { get; init; } = [];
    /// <summary>分桶覆盖的 <c>flowScript</c> 脚本键集合（无流程脚本时为空）。</summary>
    public IReadOnlyList<string> ScriptKeys { get; init; } = [];
}

/// <summary>L1 高难副本索引中声明的 L2 职业轴分片描述符（<c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
public sealed class ContentPackJobShardDescriptor
{
    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
    /// <summary>所属来源标识。</summary>
    public required string SourceId { get; init; }
    /// <summary>所属副本规范键。</summary>
    public required string DutyKey { get; init; }
    /// <summary>ACR 包 id（如 ai.bard）。</summary>
    public required string AcrId { get; init; }
    /// <summary>L2 职业分片相对包根路径（<c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
    public required string Path { get; init; }
    /// <summary>L2 文件字节的小写 SHA-256。</summary>
    public required string Sha256 { get; init; }
    /// <summary>L2 分片声明的职业轴条目数量。</summary>
    public required int EntryCount { get; init; }
}

/// <summary>单条校验问题（带条目定位信息，CLI 与宿主错误信息共用同一格式）。</summary>
public sealed record ContentPackValidationIssue(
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
    /// <summary>面向日志/CLI 的单行定位文本。</summary>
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

    /// <inheritdoc />
    public override string ToString() => Format();
}

/// <summary>一份 Pack v2 <c>pack.json</c> 的校验结果（含 L0 静态表、L1 副本索引/分桶与 Full 模式下展开的全部 L2 职业分片与条目）。</summary>
public sealed class ContentPackValidationResult
{
    /// <summary>构造校验结果。</summary>
    public ContentPackValidationResult(
        string? schema,
        int? schemaVersion,
        string? packId,
        string? origin,
        string? sourceId,
        string? version,
        int? priority,
        IReadOnlyList<ContentPackEntry> entries,
        IReadOnlyList<ContentPackValidationIssue> issues,
        IReadOnlyList<ContentPackEntry>? staticEntries = null,
        IReadOnlyList<ContentPackDutyIndexDescriptor>? dutyIndexes = null,
        IReadOnlyList<ContentPackBucketDescriptor>? dutyBuckets = null,
        IReadOnlyList<ContentPackJobShardDescriptor>? jobShards = null)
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
        StaticEntries = staticEntries ?? [];
        DutyIndexes = dutyIndexes ?? [];
        DutyBuckets = dutyBuckets ?? [];
        JobShards = jobShards ?? [];
    }

    /// <summary>清单 schema 字符串。</summary>
    public string? Schema { get; }
    /// <summary>清单 schema 版本。</summary>
    public int? SchemaVersion { get; }
    /// <summary>包 id。</summary>
    public string? PackId { get; }
    /// <summary>来源类型：official / managed / local。</summary>
    public string? Origin { get; }
    /// <summary>来源标识。</summary>
    public string? SourceId { get; }
    /// <summary>包版本。</summary>
    public string? Version { get; }
    /// <summary>优先级（仅同来源展示提示，不参与生效裁决）。</summary>
    public int? Priority { get; }
    /// <summary>L0 根声明的全局静态表条目。</summary>
    public IReadOnlyList<ContentPackEntry> StaticEntries { get; }
    /// <summary>L0 根声明的高难副本 L1 索引描述符集合。</summary>
    public IReadOnlyList<ContentPackDutyIndexDescriptor> DutyIndexes { get; }
    /// <summary>L0 根声明的常规副本资料片分桶 L1 索引描述符集合。</summary>
    public IReadOnlyList<ContentPackBucketDescriptor> DutyBuckets { get; }
    /// <summary>已校验的 L2 职业轴分片描述符集合（<see cref="ContentPackValidationMode.IndexOnly"/> 模式下为空）。</summary>
    public IReadOnlyList<ContentPackJobShardDescriptor> JobShards { get; }
    /// <summary>已解析条目（<see cref="ContentPackValidationMode.IndexOnly"/> 模式下仅含 L0 <see cref="StaticEntries"/>；<see cref="ContentPackValidationMode.Full"/> 下含全部 L0+L1+L2 条目）。</summary>
    public IReadOnlyList<ContentPackEntry> Entries { get; }
    /// <summary>校验问题列表。</summary>
    public IReadOnlyList<ContentPackValidationIssue> Issues { get; }
    /// <summary>校验是否全部通过。</summary>
    public bool IsValid => Issues.Count == 0;
}

/// <summary>内容包加载校验模式：全量物理文件校验或运行期仅校验 L0 根索引结构（命中条目时按需校验 L1/L2 与磁盘文件哈希）。</summary>
public enum ContentPackValidationMode : byte
{
    /// <summary>全量严格校验：校验 L0→L1→L2 Merkle 树、交叉引用及全部磁盘文件存在性、重解析点与 SHA-256（安装、工具与离线自检默认模式）。</summary>
    Full = 0,

    /// <summary>运行期索引校验：启动仅校验 L0 <c>pack.json</c> 结构与描述符词法边界（零 L1/L2 读盘），在查询命中时按需校验目标 L1/L2 与叶子文件。</summary>
    IndexOnly = 1,
}

/// <summary>解析结果类别：包内命中或未解析（无旧根回退）。</summary>
public enum ContentPackResolutionKind : byte
{
    /// <summary>未解析（含野外不可经包激活、包条目失效、来源歧义等）。</summary>
    NotFound = 0,
    /// <summary>命中的是内容包条目（路径/哈希在查询时已复核）。</summary>
    Pack = 1,
}

/// <summary>一次解析结果：来源、路径与原因；路径始终位于受控根内且已做符号链接/哈希检查（包命中时）。</summary>
public sealed record ContentPackResolution(
    ContentPackResolutionKind Kind,
    string DutyKey,
    string Role,
    string? Variant,
    string? SourceId,
    string? PackId,
    string? RootAlias,
    string? RelativePath,
    string? AbsolutePath,
    ContentPackEntry? Entry,
    string? Reason)
{
    /// <summary>是否解析出可用路径。</summary>
    public bool IsResolved => Kind != ContentPackResolutionKind.NotFound;

    /// <summary>构造未解析结果。</summary>
    public static ContentPackResolution NotFound(string dutyKey, string role, string? variant, string? reason) =>
        new(ContentPackResolutionKind.NotFound, dutyKey, role, variant, null, null, null, null, null, null, reason);
}

/// <summary>已加载的来源及其校验结果。</summary>
public sealed record ContentPackLoadedSource(
    ContentPackSource Source,
    ContentPackValidationResult Validation)
{
    /// <summary>该来源是否通过校验并参与解析。</summary>
    public bool IsLoaded => Validation.IsValid;
}
