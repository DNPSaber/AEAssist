using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

/// <summary>自由模式下按当前副本的装备目录选取收藏目标。只保存选择，不保存角色进度。</summary>
internal sealed partial class DutyFlowModule
{
    private bool _hasCollectionDetails;
    private ulong _collectionOwner;
    private uint _collectionDuty;
    private long _nextCollectionRead;
    private DutyCollectionItem[] _collectionItems = [];
    private readonly Dictionary<uint, string> _collectionGroups = [];
    private readonly DutyItemSearch<DutyCollectionItem> _collectionSearch = new(static item => item.Name);
    private IReadOnlyList<DutyCollectionItem> _collectionRows = [];
    private string _collectionQuery = "";
    private bool _resetCollection;
    private Action? _drawCollectionOptions, _drawCollectionList;
    private Action<int>? _collectionRow;

    private void DrawCollectionGoal(DutyRunPlan plan)
    {
        var options = plan.LoopOptions;
        var goal = options.CollectionGoal;
        var source = MemApiDutyLoop.ResolveCollectionProvider(options.CollectionProvider,
            _hasGlamourLog, _hasCrossSortCollection);
        if (goal == null && source != DutyCollectionProvider.CrossSort) return;
        var duty = plan.SelectionMode == DutySelectionMode.SpecificDuty ? plan.TargetConditionId : 0;
        if (!_hasCollectionDetails || duty == 0 || goal != null && goal.ConditionId != duty)
        {
            _nextCollectionRead = 0;
            if (goal == null) return;
            RuleNote(!_hasCollectionDetails
                ? App.Loc("dutyflow.loop.collection_requires_details") // 目标需要支持装备明细的 CrossSort。
                : App.Loc("dutyflow.loop.collection_changed")); // 已切换副本，请重新选择目标。
            ClearCollectionGoal();
            return;
        }

        RefreshCollectionItems(duty);
        if (_collectionItems.Length == 0)
        {
            RuleNote(App.Loc("dutyflow.loop.collection_unknown")); // 暂未读到本副本的收藏记录
            if (goal != null) ClearCollectionGoal();
            return;
        }

        var label = goal switch
        {
            null => App.Loc("dutyflow.loop.collection_full"), // 全副本
            { GroupId: 0 } => App.Loc("dutyflow.loop.collection_custom"), // 自选装备
            _ => _collectionGroups.GetValueOrDefault(goal.GroupId) ?? App.Loc("dutyflow.loop.collection_invalid") // 请重新选择
        };
        ImGui.AlignTextToFramePadding();
        UiText.Label(App.Loc("dutyflow.loop.collection_scope")); // 收集范围
        RuleRight(260f * ImGuiHelpers.GlobalScale);
        using (UiLayout.WithItemWidth(260f))
            UiSelect.Combo("##df-collection-goal", label, _drawCollectionOptions ??= DrawCollectionOptions);

        goal = options.CollectionGoal;
        if (goal is { GroupId: 0, ItemIds.Length: 0 })
            RuleNote(App.Loc("dutyflow.loop.collection_pick")); // 请至少选择一件装备
        else if (goal != null && !goal.TryProgress(duty, _collectionItems, out _, out _))
        {
            RuleNote(App.Loc("dutyflow.loop.collection_changed")); // 目标与当前副本不匹配
            ClearCollectionGoal();
            return;
        }
        else
        {
            var total = 0;
            var missing = 0;
            foreach (var item in _collectionItems)
            {
                if (goal != null && !goal.Includes(item)) continue;
                total++;
                if (!item.Collected) missing++;
            }
            RuleNote(App.Loc("dutyflow.loop.collection_count", total - missing, total, missing)); // 已收集 {0}/{1}，还缺 {2} 件
        }

        // 默认只列缺件；自选模式列出全部候选，已收集的也可选入。
        if (goal is { GroupId: 0 })
        {
            var filter = RuleSearch("##df-collection-search", App.Loc("dutyflow.loop.turn_search"), // 搜索装备名称、拼音或首字母
                ref _collectionQuery, ref _resetCollection);
            if (filter && !HasRuleMatches(_collectionSearch, _collectionItems, _collectionQuery,
                    App.Loc("dutyflow.loop.turn_no_match"))) return; // 没有匹配的装备
            _collectionRows = filter ? _collectionSearch.Results : _collectionItems;
        }
        else
        {
            _missingCollection.Clear();
            foreach (var item in _collectionItems)
                if (!item.Collected && (goal == null || goal.Includes(item))) _missingCollection.Add(item);
            _collectionRows = _missingCollection;
        }
        RuleList("##df-collection-list", _collectionRows.Count, 4,
            _drawCollectionList ??= DrawCollectionList, _collectionRow ??= DrawCollectionRow);
    }

    private readonly List<DutyCollectionItem> _missingCollection = [];

    private void RefreshCollectionItems(uint duty)
    {
        var owner = _loopPlayer is { IsLoaded: true } ? _loopPlayer.ContentId : 0;
        var now = _clock.ElapsedMs;
        if (_collectionDuty == duty && _collectionOwner == owner && now < _nextCollectionRead) return;
        if (_collectionDuty != duty || _collectionOwner != owner)
        {
            _collectionQuery = "";
            _resetCollection = true;
        }
        _collectionDuty = duty;
        _collectionOwner = owner;
        _nextCollectionRead = now + 1000;
        MemApiDutyLoop.ReadCollectionItems(_pluginInterface, _loopPlayer, duty, out var items);
        if (_collectionItems.AsSpan().SequenceEqual(items)) return;
        _collectionItems = items;
        _collectionGroups.Clear();
        foreach (var item in items) _collectionGroups.TryAdd(item.Group, item.GroupName);
    }

    private void DrawCollectionOptions()
    {
        var goal = _loopEditor!.CollectionGoal;
        if (UiSelect.Selectable(App.Loc("dutyflow.loop.collection_full"), goal == null)) // 全副本
            SetCollectionGoal(null);
        if (UiSelect.Selectable(App.Loc("dutyflow.loop.collection_custom"), goal?.GroupId == 0) && goal?.GroupId != 0) // 自选装备
            SetCollectionGoal(new DutyCollectionGoal { ConditionId = _collectionDuty });
        UiLayout.Divider();
        UiText.Label(App.Loc("dutyflow.loop.collection_group")); // 职业组
        foreach (var (group, name) in _collectionGroups)
        {
            using var id = ImRaii.PushId((int)group);
            if (UiSelect.Selectable(name, goal?.GroupId == group))
                SetCollectionGoal(new DutyCollectionGoal { ConditionId = _collectionDuty, GroupId = group });
        }
    }

    private void ClearCollectionGoal()
    {
        if (IslandButton.Draw("##df-collection-clear", App.Loc("dutyflow.loop.collection_reset"), // 恢复全副本
                IslandButtonKind.Bordered, UiColors.Accent()))
            SetCollectionGoal(null);
    }

    private void SetCollectionGoal(DutyCollectionGoal? goal)
    {
        _loopEditor!.CollectionGoal = goal;
        if (goal != null) _loopEditor.CollectionProvider = DutyCollectionProvider.CrossSort;
        _collectionQuery = "";
        _resetCollection = true;
        _changed = true;
    }

    private void DrawCollectionList() => RuleVisibleRows(_collectionRows.Count, ref _resetCollection, _collectionRow!);

    private void DrawCollectionRow(int index)
    {
        var item = _collectionRows[index];
        using var id = ImRaii.PushId((int)item.Id);
        var state = item.Collected ? App.Loc("dutyflow.loop.collection_seen") : App.Loc("dutyflow.loop.collection_needed"); // 已收集、待收集
        if (_loopEditor!.CollectionGoal is not { GroupId: 0 } goal)
        {
            ImGui.AlignTextToFramePadding();
            DrawRuleName(item.Name, ImGui.GetContentRegionAvail().X, item.GroupName);
            return;
        }
        var selected = goal.Includes(item);
        var action = selected ? App.Loc("dutyflow.loop.remove") : App.Loc("dutyflow.loop.offer_pick"); // 移除、选择
        RuleItem(item.Name, state, action, IslandButtonKind.Bordered, selected);
        if (IslandButton.Draw("##df-collection-pick", action, IslandButtonKind.Bordered, UiColors.Accent(),
                rowHeight: RuleRowHeight()))
        {
            _loopEditor.CollectionGoal = goal with
            {
                ItemIds = selected ? goal.ItemIds.Where(i => i != item.Id).ToArray() : [..goal.ItemIds, item.Id]
            };
            _changed = true;
        }
    }
}
