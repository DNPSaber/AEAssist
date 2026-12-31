using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

/// <summary>按类别或指定单件分解。主背包与搜索共用筛选条件，执行时另行核对实际物品和保护状态。</summary>
internal sealed partial class DutyFlowModule
{
    private string[] _desynthModes = [];
    private readonly DutyItemSearch<DesynthItemInfo> _desynthSearch = new(static item => item.Name);
    private DutyLoopPhaseSettings? _desynthEditor;
    private string _desynthQuery = "";
    private uint[] _desynthBag = [];
    private bool _resetDesynth;
    private Action? _drawDesynthBag, _drawDesynthMatches;
    private Action<int>? _desynthRow;

    private bool CanDesynthTarget(DutyLoopPhaseSettings settings) =>
        settings.ValidDesynthRules() && (settings.DesynthByCategory ||
            _data.GetDesynthItem(settings.DesynthItemId) is { } item && MatchesDesynth(settings, item));

    private static bool MatchesDesynth(DutyLoopPhaseSettings settings, DesynthItemInfo item) =>
        item.ItemLevel >= settings.DesynthMinLevel && item.ItemLevel <= settings.DesynthMaxLevel &&
        (!settings.DesynthCommonOnly || item.Common);

    private void DrawDesynthRules(DutyLoopPhaseSettings settings)
    {
        if (!ReferenceEquals(_desynthEditor, settings))
        {
            _desynthEditor = settings;
            _desynthQuery = "";
            _resetDesynth = true;
        }

        var mode = settings.DesynthByCategory ? 1 : 0;
        if (SegmentedTabs.Draw("##df-desynth-mode", _desynthModes, ref mode))
        {
            settings.DesynthByCategory = mode == 1;
            _changed = true;
        }
        if (settings.DesynthByCategory)
            DrawDesynthCategories(settings);
        else
            DrawDesynthPicker(settings);

        UiLayout.Divider();
        if (settings.DesynthByCategory)
            settings.DesynthAllMatches = LoopFlag("dutyflow.loop.desynth_all", settings.DesynthAllMatches);
        if (!settings.DesynthByCategory || !settings.DesynthAllMatches)
            settings.DesynthLimit = RuleNumber("dutyflow.loop.desynth_limit", settings.DesynthLimit, 1, 99, "##df-desynth-limit");
        settings.DesynthMinLevel = RuleNumber("dutyflow.loop.turn_min", settings.DesynthMinLevel, 1, 9999, "##df-desynth-min");
        settings.DesynthMaxLevel = RuleNumber("dutyflow.loop.turn_max", settings.DesynthMaxLevel, 1, 9999, "##df-desynth-max");
        if (settings.DesynthMinLevel > settings.DesynthMaxLevel)
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_range_hint")); // 品级区间无效

        settings.DesynthCommonOnly = LoopFlag("dutyflow.loop.desynth_common", settings.DesynthCommonOnly);
        InlineLoopControl(App.Loc("dutyflow.loop.desynth_nq")); // 普通品质产物
        settings.DesynthGuaranteeNq = LoopFlag("dutyflow.loop.desynth_nq", settings.DesynthGuaranteeNq);
        UiTooltip.ForLast(App.Loc("dutyflow.loop.desynth_nq_hint")); // 控制产物品质
        DrawDesynthProtection(settings);
        RuleNote(App.Loc("dutyflow.loop.desynth_hint")); // 装备保护及不可撤销提示
    }

    private void DrawDesynthPicker(DutyLoopPhaseSettings settings)
    {
        ImGui.AlignTextToFramePadding();
        UiText.Label(App.Loc("dutyflow.loop.desynth_target")); // 分解目标
        if (_hasCrossSortCompany)
        {
            RuleRight(220f * ImGuiHelpers.GlobalScale);
            using (UiLayout.WithItemWidth(220f))
                UiSelect.Combo("##df-desynth-bag", App.Loc("dutyflow.loop.turn_pick"), _drawDesynthBag ??= DrawDesynthBag); // 从主背包选择
        }
        var id = settings.DesynthItemId;
        if (id != 0)
        {
            var item = _data.GetDesynthItem(id);
            var clear = App.Loc("dutyflow.loop.offer_clear"); // 清除选择
            RuleItem(item?.Name ?? TurnInItemName(id), item is { } known ? GearLevelLabel(id, known.ItemLevel) : null,
                clear, IslandButtonKind.Ghost, selected: true);
            if (IslandButton.Draw("##df-desynth-clear", clear, IslandButtonKind.Ghost, UiColors.Accent()))
                SelectDesynth(0);
        }
        if (settings.DesynthItemId == 0)
            RuleNote(App.Loc("dutyflow.loop.desynth_empty_hint")); // 先选择具体装备
        else if (!CanDesynthTarget(settings))
            UiBanner.Warning(App.Loc("dutyflow.loop.desynth_mismatch_hint")); // 所选装备不符合条件
        else if (_data.GetDesynthItem(settings.DesynthItemId) is { Common: false })
            RuleNote(App.Loc("dutyflow.loop.desynth_rare_hint")); // 绿蓝装备会自动确认分解

        var hint = App.Loc("dutyflow.loop.desynth_search"); // 搜索可分解装备
        if (RuleSearch("##df-desynth-search", hint, ref _desynthQuery, ref _resetDesynth) &&
            HasRuleMatches(_desynthSearch, _data.GetDesynthItems(), _desynthQuery, App.Loc("dutyflow.loop.desynth_none"))) // 无匹配
            RuleList("##df-desynth-results", _desynthSearch.Results.Count, 5,
                _drawDesynthMatches ??= DrawDesynthMatches, _desynthRow ??= DrawDesynthMatch);
    }

    private void SelectDesynth(uint id)
    {
        _desynthEditor!.DesynthItemId = id;
        _changed = true;
    }

    private void DrawDesynthBag()
    {
        if (ImGui.IsWindowAppearing())
            _desynthBag = MemApiDutyLoop.CrossSortBagGear(_pluginInterface);
        var any = false;
        foreach (var id in _desynthBag)
        {
            if (_data.GetDesynthItem(id) is not { } item || !MatchesDesynth(_desynthEditor!, item)) continue;
            any = true;
            using var row = ImRaii.PushId((int)id);
            if (!UiSelect.Selectable(item.Name, _desynthEditor!.DesynthItemId == id)) continue;
            SelectDesynth(id);
            break;
        }
        if (!any) RuleNote(App.Loc("dutyflow.loop.desynth_bag_empty_hint")); // 主背包无匹配项
    }

    private void DrawDesynthMatches() =>
        RuleVisibleRows(_desynthSearch.Results.Count, ref _resetDesynth, _desynthRow!);

    private void DrawDesynthMatch(int index)
    {
        var item = _desynthSearch.Results[index];
        using var row = ImRaii.PushId((int)item.ItemId);
        var selected = _desynthEditor!.DesynthItemId == item.ItemId;
        var matches = MatchesDesynth(_desynthEditor, item);
        var pick = App.Loc("dutyflow.loop.offer_pick"); // 选择
        var action = !matches ? App.Loc("dutyflow.loop.filtered") // 不符合
            : selected ? App.Loc("dutyflow.loop.offer_picked") : pick; // 已选
        RuleItem(item.Name, GearLevelLabel(item.ItemId, item.ItemLevel), action,
            IslandButtonKind.Bordered, selected, App.Loc("dutyflow.loop.filtered")); // 不符合
        if (IslandButton.Draw("##df-desynth-pick", action, IslandButtonKind.Bordered, UiColors.Accent(),
                rowHeight: RuleRowHeight(), enabled: matches && !selected))
            SelectDesynth(item.ItemId);
    }
}
