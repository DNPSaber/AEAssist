namespace AEAssist4.DutyFlow;

/// <summary>当前激活任务战目标与交互进度的只读快照。</summary>
public readonly record struct QuestBattleObjectiveSnapshot(
    string ClassName,
    string BaseType,
    string SourcePath,
    int ActiveInteractableIndex,
    uint ActiveInteractableId,
    int InteractableCount,
    bool IsNpcRotationFlow,
    bool HasPendingInteractable);

/// <summary>
/// 单人任务战只读查询与进度适配器：
/// 按 CFC / TerritoryId / 名称匹配任务战流程，提供当前交互目标游标与角色扮演技能/状态判定，
/// 与线性 DawnContent <see cref="DutyCycleOrchestrator"/> 严格隔离。
/// </summary>
public sealed class QuestBattleRuntimeAdapter
{
    private readonly QuestBattleDataCatalog _catalog;
    private readonly Dictionary<uint, string> _classNameByTerritory = [];
    private readonly Dictionary<uint, string> _classNameByCfc = [];

    private QuestBattleFlowDescriptor? _activeFlow;
    private int _activeInteractableIndex;

    /// <summary>构造任务战运行时适配器。</summary>
    public QuestBattleRuntimeAdapter(QuestBattleDataCatalog catalog)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        _catalog = catalog;
    }

    /// <summary>底层只读任务战数据目录。</summary>
    public QuestBattleDataCatalog Catalog => _catalog;

    /// <summary>当前是否存在激活中的任务战流程。</summary>
    public bool HasActiveFlow => _activeFlow is not null;

    /// <summary>登记 <c>TerritoryId</c> 到任务战类名的映射。</summary>
    public void BindTerritory(uint territoryId, string className)
    {
        if (territoryId == 0u || string.IsNullOrWhiteSpace(className))
            return;

        _classNameByTerritory[territoryId] = className;
    }

    /// <summary>登记 <c>ContentFinderConditionId</c> 到任务战类名的映射。</summary>
    public void BindContentFinderCondition(uint contentFinderConditionId, string className)
    {
        if (contentFinderConditionId == 0u || string.IsNullOrWhiteSpace(className))
            return;

        _classNameByCfc[contentFinderConditionId] = className;
    }

    /// <summary>清空当前激活的任务战上下文与游标（不影响已注册映射与目录）。</summary>
    public void Reset()
    {
        _activeFlow = null;
        _activeInteractableIndex = 0;
    }

    /// <summary>按 CFC → TerritoryId → 精确类名 → 源路径片段优先级匹配任务战流程。</summary>
    public bool TryMatchFlow(
        uint territoryId,
        uint contentFinderConditionId,
        string? dutyName,
        out QuestBattleFlowDescriptor flow)
    {
        if (contentFinderConditionId != 0u
            && _classNameByCfc.TryGetValue(contentFinderConditionId, out var cfcClassName)
            && _catalog.TryGetFlowByClassName(cfcClassName, out flow))
        {
            return true;
        }

        if (territoryId != 0u
            && _classNameByTerritory.TryGetValue(territoryId, out var terrClassName)
            && _catalog.TryGetFlowByClassName(terrClassName, out flow))
        {
            return true;
        }

        if (!string.IsNullOrWhiteSpace(dutyName))
        {
            var trimmed = dutyName.Trim();
            if (_catalog.TryGetFlowByClassName(trimmed, out flow))
                return true;

            var compact = StripSpacesAndPunctuation(trimmed);
            if (compact.Length > 0 && _catalog.TryGetFlowByClassName(compact, out flow))
                return true;

            var flows = _catalog.Flows;
            for (var i = 0; i < flows.Count; i++)
            {
                var candidate = flows[i];
                if (candidate.ClassName.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
                    || (compact.Length >= 4 && candidate.ClassName.Contains(compact, StringComparison.OrdinalIgnoreCase))
                    || candidate.SourcePath.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
                {
                    flow = candidate;
                    return true;
                }
            }
        }

        flow = null!;
        return false;
    }

    /// <summary>匹配并激活任务战只读上下文，返回初始目标快照。</summary>
    public bool TryActivate(
        uint territoryId,
        uint contentFinderConditionId,
        string? dutyName,
        out QuestBattleObjectiveSnapshot snapshot)
    {
        if (!TryMatchFlow(territoryId, contentFinderConditionId, dutyName, out var flow))
        {
            Reset();
            snapshot = default;
            return false;
        }

        _activeFlow = flow;
        _activeInteractableIndex = 0;
        snapshot = BuildSnapshot(flow, _activeInteractableIndex);
        return true;
    }

    /// <summary>获取当前激活任务战的目标与交互进度快照。</summary>
    public bool TryGetActiveObjective(out QuestBattleObjectiveSnapshot snapshot)
    {
        if (_activeFlow is null)
        {
            snapshot = default;
            return false;
        }

        snapshot = BuildSnapshot(_activeFlow, _activeInteractableIndex);
        return true;
    }

    /// <summary>推进至下一个交互目标；已无待交互物件时返回 false。</summary>
    public bool AdvanceInteractable()
    {
        if (_activeFlow is null)
            return false;

        if (_activeInteractableIndex >= _activeFlow.InteractableIds.Count)
            return false;

        _activeInteractableIndex++;
        return _activeInteractableIndex < _activeFlow.InteractableIds.Count;
    }

    /// <summary>获取当前激活任务战的全部可交互物件 DataId 只读视图。</summary>
    public IReadOnlyList<uint> GetActiveInteractableIds() =>
        _activeFlow is null ? [] : _activeFlow.InteractableIds;

    /// <summary>判断技能 ID 是否属于角色扮演技能。</summary>
    public bool IsRoleplayAction(uint actionId) => _catalog.IsRoleplayAction(actionId);

    /// <summary>判断状态 ID 是否属于角色扮演状态。</summary>
    public bool IsRoleplayStatus(uint statusId) => _catalog.IsRoleplayStatus(statusId);

    private static QuestBattleObjectiveSnapshot BuildSnapshot(QuestBattleFlowDescriptor flow, int index)
    {
        var count = flow.InteractableIds.Count;
        var hasPending = index >= 0 && index < count;
        var activeId = hasPending ? flow.InteractableIds[index] : 0u;

        return new QuestBattleObjectiveSnapshot(
            ClassName: flow.ClassName,
            BaseType: flow.BaseType,
            SourcePath: flow.SourcePath,
            ActiveInteractableIndex: index,
            ActiveInteractableId: activeId,
            InteractableCount: count,
            IsNpcRotationFlow: flow.IsNpcRotationFlow,
            HasPendingInteractable: hasPending);
    }

    private static string StripSpacesAndPunctuation(string text)
    {
        Span<char> buffer = text.Length <= 128 ? stackalloc char[text.Length] : new char[text.Length];
        var len = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (char.IsLetterOrDigit(c))
                buffer[len++] = c;
        }

        return len == 0 ? string.Empty : new string(buffer[..len]);
    }
}
