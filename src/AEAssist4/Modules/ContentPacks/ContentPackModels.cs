namespace AEAssist4.ContentPacks;

/// <summary>内容包角色常量（与 content-packs.md §3 的角色表一致）。</summary>
public static class ContentPackRoles
{
    /// <summary>机制脚本编译组（一组文件一个条目）。</summary>
    public const string EncounterScript = "encounterScript";
    /// <summary>副本轴 v4。</summary>
    public const string EncounterAxis = "encounterAxis";
    /// <summary>职业对策轴 v4。</summary>
    public const string JobAxis = "jobAxis";
    /// <summary>职业阶段脚本 C#。</summary>
    public const string JobScript = "jobScript";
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

    /// <summary>全部已知角色。</summary>
    public static IReadOnlyList<string> All { get; } =
        [EncounterScript, EncounterAxis, JobAxis, JobScript, Forecast, Flow, FlowScript, Strategy, Waymark, Static];

    /// <summary>判断角色名是否为已知角色。</summary>
    public static bool IsKnown(string? role) => role is not null && All.Contains(role, StringComparer.Ordinal);
}

/// <summary>多文件编译组内的单个文件（根内相对路径 + 小写 SHA-256）。</summary>
public sealed record ContentPackFile(string Path, string Sha256);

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
    /// <summary>规范副本键（dsr 轴/职业轴归一到 dsw2）。</summary>
    public required string DutyKey { get; init; }
    /// <summary>条目角色。</summary>
    public required string Role { get; init; }
    /// <summary>角色内变体（encounterId / acrId / scriptKey / strategyId / main / default 等）。</summary>
    public required string Variant { get; init; }
    /// <summary>受限根别名：仅 <c>bundle</c>（包自身物理根）。</summary>
    public required string RootAlias { get; init; }
    /// <summary>根内相对路径（encounterScript 为编译组目录，其他角色为文件）。</summary>
    public required string Path { get; init; }
    /// <summary>文件哈希或编译组聚合哈希（小写 SHA-256）。</summary>
    public required string Sha256 { get; init; }

    /// <summary>TerritoryId（副本轴/流程）。</summary>
    public uint? TerritoryId { get; init; }
    /// <summary>ContentFinderConditionId（副本轴/流程/标点）。</summary>
    public uint? CfcId { get; init; }
    /// <summary>副本轴 encounterId（职业轴/职业脚本/预报的绑定键）。</summary>
    public string? EncounterId { get; init; }
    /// <summary>ACR 包 id（如 ai.sam）。</summary>
    public string? AcrId { get; init; }
    /// <summary>职业轴自身稳定 id（如 samurai-m10s）。</summary>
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
    /// <summary>全局静态表标识。</summary>
    public string? TableId { get; init; }
    /// <summary>标点预设的 CFC mapId（waymark 角色）。</summary>
    public uint? MapId { get; init; }
    /// <summary>流程脚本对未知步骤的失败分支语义（如 fail）。</summary>
    public string? UnknownStepResult { get; init; }
    /// <summary>流程 Script 节点绑定的全部步骤（按流程顺序）。</summary>
    public IReadOnlyList<string> ScriptSteps { get; init; } = [];
    /// <summary>职业轴 scripts[] 的相对路径列表（根内，供交叉校验 jobScript）。</summary>
    public IReadOnlyList<string> Scripts { get; init; } = [];
    /// <summary>已声明的阶段集合（副本轴 phaseIds / 职业脚本 phases）。</summary>
    public IReadOnlyList<string> PhaseIds { get; init; } = [];
    /// <summary>副本轴阶段转场的目标阶段集合（去重排序）。</summary>
    public IReadOnlyList<string> BranchTargets { get; init; } = [];
    /// <summary>流程 Script 节点（含 scriptTimeoutSec）。</summary>
    public IReadOnlyList<ContentPackFlowScriptNode> ScriptNodes { get; init; } = [];
    /// <summary>多文件编译组文件清单（按路径排序）。</summary>
    public IReadOnlyList<ContentPackFile> Files { get; init; } = [];

    /// <summary>角色/变体身份键（用于诊断）。</summary>
    public string IdentityLabel => $"(dutyKey={DutyKey}, role={Role}, variant={Variant})";
}

/// <summary>根 <c>pack.json</c> 中声明的单个分片路由描述符（含哈希与角色/副本/职业索引）。</summary>
public sealed class ContentPackShardDescriptor
{
    /// <summary>所属包 id。</summary>
    public required string PackId { get; init; }
    /// <summary>所属来源标识。</summary>
    public required string SourceId { get; init; }
    /// <summary>分片唯一 id（包内唯一，如 <c>timeline/uwu</c>）。</summary>
    public required string Id { get; init; }
    /// <summary>分片相对路径（位于包根 <c>shards/</c> 下）。</summary>
    public required string Path { get; init; }
    /// <summary>分片文件字节的小写 SHA-256。</summary>
    public required string Sha256 { get; init; }
    /// <summary>分片声明的条目数量。</summary>
    public required int EntryCount { get; init; }
    /// <summary>分片包含的角色集合。</summary>
    public IReadOnlyList<string> Roles { get; init; } = [];
    /// <summary>分片覆盖的规范 <c>dutyKey</c> 集合（空表示通配多副本）。</summary>
    public IReadOnlyList<string> DutyKeys { get; init; } = [];
    /// <summary>分片覆盖的 <c>territoryId</c> 集合（空表示通配）。</summary>
    public IReadOnlyList<uint> TerritoryIds { get; init; } = [];
    /// <summary>分片覆盖的 <c>encounterId</c> 集合（空表示通配）。</summary>
    public IReadOnlyList<string> EncounterIds { get; init; } = [];
    /// <summary>分片覆盖的 <c>acrId</c> 集合（空表示通配）。</summary>
    public IReadOnlyList<string> AcrIds { get; init; } = [];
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

/// <summary>一份 pack.json 的校验结果（条目按声明顺序返回，即使存在错误也保留供定位）。</summary>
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
    /// <summary>已声明的分片路由描述符列表。</summary>
    public IReadOnlyList<ContentPackShardDescriptor> Shards { get; }
    /// <summary>已解析条目（组内顺序保持 pack.json 顺序；IndexOnly 模式下仅含根条目）。</summary>
    public IReadOnlyList<ContentPackEntry> Entries { get; }
    /// <summary>校验问题列表。</summary>
    public IReadOnlyList<ContentPackValidationIssue> Issues { get; }
    /// <summary>校验是否全部通过。</summary>
    public bool IsValid => Issues.Count == 0;
}

/// <summary>内容包加载校验模式：全量物理文件校验或运行期仅校验索引结构（命中条目时按需校验磁盘文件与哈希）。</summary>
public enum ContentPackValidationMode : byte
{
    /// <summary>全量严格校验：校验 pack.json 结构、交叉引用及全部磁盘文件存在性、重解析点与 SHA-256（安装、工具与离线自检默认模式）。</summary>
    Full = 0,

    /// <summary>运行期索引校验：校验 pack.json 结构、词法路径越界、野外拒绝、声明聚合哈希与交叉引用；跳过启动期全量磁盘文件扫盘，在查询命中时再复核目标文件。</summary>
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
