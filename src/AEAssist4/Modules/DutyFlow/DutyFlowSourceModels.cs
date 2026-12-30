namespace AEAssist4.DutyFlow;

/// <summary>副本流程配置来源大类。</summary>
public enum DutyFlowSourceKind : byte
{
    /// <summary>随包内置官方内容包（<c>Packs/_official</c>）。</summary>
    BuiltIn = 0,

    /// <summary>已启用的第三方配置仓库包（<c>DutyFlowRepos/</c>）。</summary>
    Repository = 1,

    /// <summary>当前角色已授权的非官方内容包或本地稿（<c>Packs/</c>）。</summary>
    ContentPack = 2,

    /// <summary>显式配置的自定义目录覆盖（<c>CustomFlowsDirectory</c> / <c>CustomDutiesDirectory</c>）。</summary>
    Custom = 3
}

/// <summary>单个配置来源分组的不可变流程快照（用于多来源 Tab 浏览与按来源精确执行）。</summary>
public sealed class DutyFlowSourceGroup
{
    /// <summary>内置官方配置的稳定来源标识。</summary>
    public const string BuiltInSourceId = "builtin";

    /// <summary>自定义目录覆盖的稳定来源标识。</summary>
    public const string CustomSourceId = "custom";

    private readonly Dictionary<uint, DutyFlowDocument> _byTerritory;
    private readonly Dictionary<string, DutyFlowDocument> _byDutyKey;
    private readonly Dictionary<uint, DutyFlowDocument> _byConditionId;
    private readonly Dictionary<uint, string> _filePathByTerritory;
    private readonly Dictionary<uint, string?> _scriptRootByTerritory;

    internal DutyFlowSourceGroup(
        string sourceId,
        string displayName,
        DutyFlowSourceKind sourceKind,
        IReadOnlyList<DutyFlowDocument> flows,
        Dictionary<uint, DutyFlowDocument> byTerritory,
        Dictionary<string, DutyFlowDocument> byDutyKey,
        Dictionary<uint, DutyFlowDocument> byConditionId,
        Dictionary<uint, string> filePathByTerritory,
        Dictionary<uint, string?> scriptRootByTerritory)
    {
        SourceId = sourceId;
        DisplayName = displayName;
        SourceKind = sourceKind;
        Flows = flows;
        _byTerritory = byTerritory;
        _byDutyKey = byDutyKey;
        _byConditionId = byConditionId;
        _filePathByTerritory = filePathByTerritory;
        _scriptRootByTerritory = scriptRootByTerritory;
    }

    /// <summary>稳定来源标识（如 <c>builtin</c>、<c>repo:&lt;url&gt;</c>、<c>pkg:&lt;id&gt;</c>、<c>pack:&lt;id&gt;</c>、<c>custom</c>）。</summary>
    public string SourceId { get; }

    /// <summary>面向界面的来源显示名（内置与自定义类型可由 UI 按 <see cref="SourceKind"/> 本地化）。</summary>
    public string DisplayName { get; }

    /// <summary>来源大类。</summary>
    public DutyFlowSourceKind SourceKind { get; }

    /// <summary>该来源下全部通过校验的流程文档（只读列表）。</summary>
    public IReadOnlyList<DutyFlowDocument> Flows { get; }

    /// <summary>按 TerritoryId 查找该来源下的流程文档。</summary>
    public bool TryGetFlow(uint territoryId, out DutyFlowDocument document) =>
        _byTerritory.TryGetValue(territoryId, out document!);

    /// <summary>按 DutyKey 查找该来源下的流程文档。</summary>
    public bool TryGetFlowByDutyKey(string dutyKey, out DutyFlowDocument document) =>
        _byDutyKey.TryGetValue(dutyKey, out document!);

    /// <summary>按 ContentFinderConditionId 查找该来源下的流程文档。</summary>
    public bool TryGetFlowByConditionId(uint conditionId, out DutyFlowDocument document) =>
        _byConditionId.TryGetValue(conditionId, out document!);

    /// <summary>按 TerritoryId 获取该来源下对应的流程文件路径及脚本根目录提示。</summary>
    internal bool TryGetFileAndScriptRoot(uint territoryId, out string filePath, out string? scriptRoot)
    {
        if (_filePathByTerritory.TryGetValue(territoryId, out filePath!))
        {
            _scriptRootByTerritory.TryGetValue(territoryId, out scriptRoot);
            return true;
        }

        filePath = string.Empty;
        scriptRoot = null;
        return false;
    }
}

/// <summary>后台线程无锁构建单个配置来源分组所需的只读文件计划。</summary>
internal sealed record DutyFlowSourceBuildSpec(
    string SourceId,
    string DisplayName,
    DutyFlowSourceKind SourceKind,
    IReadOnlyList<(string FilePath, string? ScriptRoot)> Files);
