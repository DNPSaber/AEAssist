using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow;

/// <summary>单人任务战流程描述（映射自 <c>data/packs/_official/duties/quest-battles/quest-flows.json</c>）。</summary>
public sealed class QuestBattleFlowDescriptor
{
    /// <summary>任务战类名标识。</summary>
    public string ClassName { get; set; } = string.Empty;

    /// <summary>导出源相对路径（可用于按资料片/职业目录检索）。</summary>
    public string SourcePath { get; set; } = string.Empty;

    /// <summary>基类类型（如 <c>QuestBattle</c>、<c>QuestBattleWithOpeningTarget</c>、<c>UnmanagedRotation</c>）。</summary>
    public string BaseType { get; set; } = string.Empty;

    /// <summary>NPC 循环或阶段方法签名列表。</summary>
    public List<string> Methods { get; set => field = value ?? []; } = [];

    /// <summary>任务战涉及的可交互场景物件 DataId 列表。</summary>
    public List<uint> InteractableIds { get; set => field = value ?? []; } = [];

    /// <summary>是否为 NPC 自定义循环类任务战。</summary>
    [JsonIgnore]
    public bool IsNpcRotationFlow =>
        string.Equals(BaseType, "UnmanagedRotation", StringComparison.OrdinalIgnoreCase);
}

/// <summary><c>quest-flows.json</c> 根结构。</summary>
public sealed class QuestBattleFlowsFile
{
    /// <summary>数据模式版本号。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>任务战流程总数。</summary>
    public int Count { get; set; }

    /// <summary>任务战流程条目集合。</summary>
    public List<QuestBattleFlowDescriptor> Flows { get; set => field = value ?? []; } = [];
}

/// <summary>角色扮演技能或状态条目。</summary>
public sealed class RoleplayIdEntry
{
    /// <summary>技能或状态 row ID。</summary>
    public uint Id { get; set; }

    /// <summary>枚举符号名称。</summary>
    public string Name { get; set; } = string.Empty;
}

/// <summary><c>roleplay-ids.json</c> 根结构。</summary>
public sealed class RoleplayIdsFile
{
    /// <summary>数据模式版本号。</summary>
    public int SchemaVersion { get; set; }

    /// <summary>角色扮演技能 ID 集合。</summary>
    public List<RoleplayIdEntry> ActionIds { get; set => field = value ?? []; } = [];

    /// <summary>角色扮演状态 ID 集合。</summary>
    public List<RoleplayIdEntry> StatusIds { get; set => field = value ?? []; } = [];
}

/// <summary>任务战目录源生成 JSON 序列化上下文（AOT 安全）。</summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    PropertyNameCaseInsensitive = true,
    ReadCommentHandling = JsonCommentHandling.Skip,
    AllowTrailingCommas = true,
    WriteIndented = true)]
[JsonSerializable(typeof(QuestBattleFlowsFile))]
[JsonSerializable(typeof(QuestBattleFlowDescriptor))]
[JsonSerializable(typeof(RoleplayIdsFile))]
[JsonSerializable(typeof(RoleplayIdEntry))]
public sealed partial class QuestBattleJsonContext : JsonSerializerContext
{
}

/// <summary>
/// 隔离的单人任务战与角色扮演数据目录：
/// 加载 <c>quest-flows.json</c> 与 <c>roleplay-ids.json</c>，与线性 DawnContent <see cref="DutyCycleOrchestrator"/> 严格解耦。
/// 零后台线程、零可变静态状态、零墙钟依赖。
/// </summary>
public sealed class QuestBattleDataCatalog
{
    /// <summary>任务战流程数据文件名。</summary>
    public const string FlowsFileName = "quest-flows.json";

    /// <summary>角色扮演 ID 数据文件名。</summary>
    public const string RoleplayIdsFileName = "roleplay-ids.json";

    private readonly List<QuestBattleFlowDescriptor> _flows = [];
    private readonly Dictionary<string, QuestBattleFlowDescriptor> _byClassName = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, QuestBattleFlowDescriptor> _byInteractableId = [];
    private readonly List<RoleplayIdEntry> _roleplayActions = [];
    private readonly List<RoleplayIdEntry> _roleplayStatuses = [];
    private readonly Dictionary<uint, string> _roleplayActionNames = [];
    private readonly Dictionary<uint, string> _roleplayStatusNames = [];
    private readonly ReadOnlyCollection<QuestBattleFlowDescriptor> _flowsReadOnly;
    private readonly ReadOnlyCollection<RoleplayIdEntry> _roleplayActionsReadOnly;
    private readonly ReadOnlyCollection<RoleplayIdEntry> _roleplayStatusesReadOnly;

    /// <summary>构造空的任务战数据目录。</summary>
    public QuestBattleDataCatalog()
    {
        _flowsReadOnly = _flows.AsReadOnly();
        _roleplayActionsReadOnly = _roleplayActions.AsReadOnly();
        _roleplayStatusesReadOnly = _roleplayStatuses.AsReadOnly();
    }

    /// <summary><c>quest-flows.json</c> 模式版本号。</summary>
    public int FlowsSchemaVersion { get; private set; }

    /// <summary><c>roleplay-ids.json</c> 模式版本号。</summary>
    public int RoleplaySchemaVersion { get; private set; }

    /// <summary>已加载的任务战流程只读集合。</summary>
    public IReadOnlyList<QuestBattleFlowDescriptor> Flows => _flowsReadOnly;

    /// <summary>已加载的角色扮演技能只读集合。</summary>
    public IReadOnlyList<RoleplayIdEntry> RoleplayActions => _roleplayActionsReadOnly;

    /// <summary>已加载的角色扮演状态只读集合。</summary>
    public IReadOnlyList<RoleplayIdEntry> RoleplayStatuses => _roleplayStatusesReadOnly;

    /// <summary>是否已成功加载任务战或角色扮演数据。</summary>
    public bool IsLoaded => _flows.Count > 0 || _roleplayActionNames.Count > 0 || _roleplayStatusNames.Count > 0;

    /// <summary>清空全部已加载目录项。</summary>
    public void Clear()
    {
        FlowsSchemaVersion = 0;
        RoleplaySchemaVersion = 0;
        _flows.Clear();
        _byClassName.Clear();
        _byInteractableId.Clear();
        _roleplayActions.Clear();
        _roleplayStatuses.Clear();
        _roleplayActionNames.Clear();
        _roleplayStatusNames.Clear();
    }

    /// <summary>从指定目录加载 <c>quest-flows.json</c> 与 <c>roleplay-ids.json</c>。</summary>
    public void LoadFromDirectory(string questBattlesDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questBattlesDir);

        var flowsPath = Path.Combine(questBattlesDir, FlowsFileName);
        var roleplayPath = Path.Combine(questBattlesDir, RoleplayIdsFileName);

        Clear();

        if (File.Exists(flowsPath))
            LoadFlowsFromFile(flowsPath);
        if (File.Exists(roleplayPath))
            LoadRoleplayIdsFromFile(roleplayPath);
    }

    /// <summary>从两个 JSON 字符串直接加载任务战流程与角色扮演 ID。</summary>
    public void LoadFromJson(string questFlowsJson, string roleplayIdsJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(questFlowsJson);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleplayIdsJson);

        Clear();
        LoadFlowsCore(questFlowsJson);
        LoadRoleplayIdsCore(roleplayIdsJson);
    }

    /// <summary>从指定路径加载 <c>quest-flows.json</c>。</summary>
    public void LoadFlowsFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        LoadFlowsCore(File.ReadAllText(filePath));
    }

    /// <summary>从指定路径加载 <c>roleplay-ids.json</c>。</summary>
    public void LoadRoleplayIdsFromFile(string filePath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(filePath);
        LoadRoleplayIdsCore(File.ReadAllText(filePath));
    }

    /// <summary>按类名查找任务战流程（忽略大小写）。</summary>
    public bool TryGetFlowByClassName(string className, out QuestBattleFlowDescriptor flow)
    {
        if (string.IsNullOrWhiteSpace(className))
        {
            flow = null!;
            return false;
        }

        return _byClassName.TryGetValue(className, out flow!);
    }

    /// <summary>按可交互物件 DataId 反查首个关联任务战流程。</summary>
    public bool TryGetFlowByInteractableId(uint interactableId, out QuestBattleFlowDescriptor flow)
    {
        if (interactableId == 0u)
        {
            flow = null!;
            return false;
        }

        return _byInteractableId.TryGetValue(interactableId, out flow!);
    }

    /// <summary>按源路径片段筛选任务战流程。</summary>
    public IReadOnlyList<QuestBattleFlowDescriptor> FindFlowsBySourcePathContains(string fragment)
    {
        if (string.IsNullOrWhiteSpace(fragment))
            return [];

        var matches = new List<QuestBattleFlowDescriptor>();
        for (var i = 0; i < _flows.Count; i++)
        {
            if (_flows[i].SourcePath.Contains(fragment, StringComparison.OrdinalIgnoreCase))
                matches.Add(_flows[i]);
        }

        return matches;
    }

    /// <summary>判断给定技能 ID 是否属于角色扮演技能。</summary>
    public bool IsRoleplayAction(uint actionId) => actionId != 0u && _roleplayActionNames.ContainsKey(actionId);

    /// <summary>判断给定状态 ID 是否属于角色扮演状态。</summary>
    public bool IsRoleplayStatus(uint statusId) => statusId != 0u && _roleplayStatusNames.ContainsKey(statusId);

    /// <summary>按技能 ID 查询角色扮演技能名称。</summary>
    public bool TryGetRoleplayActionName(uint actionId, out string name)
    {
        if (actionId == 0u)
        {
            name = string.Empty;
            return false;
        }

        return _roleplayActionNames.TryGetValue(actionId, out name!);
    }

    /// <summary>按状态 ID 查询角色扮演状态名称。</summary>
    public bool TryGetRoleplayStatusName(uint statusId, out string name)
    {
        if (statusId == 0u)
        {
            name = string.Empty;
            return false;
        }

        return _roleplayStatusNames.TryGetValue(statusId, out name!);
    }

    private void LoadFlowsCore(string json)
    {
        var parsed = JsonSerializer.Deserialize(json, QuestBattleJsonContext.Default.QuestBattleFlowsFile)
            ?? throw new InvalidDataException("Invalid quest-flows.json payload.");

        FlowsSchemaVersion = parsed.SchemaVersion;
        _flows.Clear();
        _byClassName.Clear();
        _byInteractableId.Clear();

        if (parsed.Flows is { } flows)
        {
            for (var i = 0; i < flows.Count; i++)
            {
                var flow = flows[i];
                if (flow is null || string.IsNullOrWhiteSpace(flow.ClassName))
                    continue;

                _flows.Add(flow);
                _byClassName[flow.ClassName] = flow;

                if (flow.InteractableIds is { } interactableIds)
                {
                    for (var j = 0; j < interactableIds.Count; j++)
                    {
                        var oid = interactableIds[j];
                        if (oid != 0u)
                            _byInteractableId.TryAdd(oid, flow);
                    }
                }
            }
        }
    }

    private void LoadRoleplayIdsCore(string json)
    {
        var parsed = JsonSerializer.Deserialize(json, QuestBattleJsonContext.Default.RoleplayIdsFile)
            ?? throw new InvalidDataException("Invalid roleplay-ids.json payload.");

        RoleplaySchemaVersion = parsed.SchemaVersion;
        _roleplayActions.Clear();
        _roleplayStatuses.Clear();
        _roleplayActionNames.Clear();
        _roleplayStatusNames.Clear();

        if (parsed.ActionIds is { } actionIds)
        {
            for (var i = 0; i < actionIds.Count; i++)
            {
                var entry = actionIds[i];
                if (entry is null || entry.Id == 0u)
                    continue;

                _roleplayActions.Add(entry);
                _roleplayActionNames[entry.Id] = entry.Name;
            }
        }

        if (parsed.StatusIds is { } statusIds)
        {
            for (var i = 0; i < statusIds.Count; i++)
            {
                var entry = statusIds[i];
                if (entry is null || entry.Id == 0u)
                    continue;

                _roleplayStatuses.Add(entry);
                _roleplayStatusNames[entry.Id] = entry.Name;
            }
        }
    }
}
