using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    private DutyLoopPhaseSettings? _turnInEditor;
    private readonly DutyItemSearch<GearItemInfo> _gearSearch = new(static item => item.Name);
    private string _gearQuery = "";
    private bool _resetGearScroll;
    private Action? _drawGearMatches, _drawBlocked;
    private Action<int>? _gearRow, _blockedRow;
    private bool _resetBlockedScroll;
    private int _removeBlocked;
    private int _blockedCount = -1;
    private string _blockedTitle = "";
    private readonly Dictionary<uint, string> _gearLabels = [];
    private uint[] _turnInBag = [];
    private readonly Dictionary<uint, string> _turnInNames = [];
    private Action? _drawBagGear;

    private void DrawTurnInRules(DutyLoopPhaseSettings settings)
    {
        if (!ReferenceEquals(_turnInEditor, settings))
        {
            _turnInEditor = settings;
            _gearQuery = "";
            _turnInBag = [];
            _resetBlockedScroll = _resetGearScroll = true;
            _turnInNames.Clear();
        }
        settings.TurnInLimit = RuleNumber("dutyflow.loop.turn_count", settings.TurnInLimit, 1, 140);
        settings.TurnInMinLevel = RuleNumber("dutyflow.loop.turn_min", settings.TurnInMinLevel, 1, 9999);
        settings.TurnInMaxLevel = RuleNumber("dutyflow.loop.turn_max", settings.TurnInMaxLevel, 1, 9999);
        RuleNote(App.Loc("dutyflow.loop.turn_hint")); // 主背包、黑名单与装备保护
        UiLayout.Divider();

        var blocked = settings.TurnInBlacklist;
        ImGui.AlignTextToFramePadding();
        UiText.Label(App.Loc("dutyflow.loop.blacklist")); // 交装黑名单
        if (blocked.Count >= 512)
            UiBanner.Warning(App.Loc("dutyflow.loop.turn_full_hint")); // 黑名单已满
        else
        {
            if (_hasCrossSortCompany)
            {
                SettingSearch.Mark("dutyflow.loop.turn_bag");
                RuleRight(220f * ImGuiHelpers.GlobalScale);
                using (UiLayout.WithItemWidth(220f))
                    UiSelect.Combo("##df-turn-bag", App.Loc("dutyflow.loop.turn_pick"), _drawBagGear ??= DrawTurnInBag); // 从主背包选择
            }
            DrawGearSearch();
        }
        if (!settings.ValidTurnInRules())
            UiBanner.Warning(App.Loc("dutyflow.loop.turn_invalid_hint")); // 规则无效，停止交装
        if (blocked.Count == 0)
        {
            RuleNote(App.Loc("dutyflow.loop.turn_empty_hint")); // 黑名单为空
            return;
        }
        if (_blockedCount != blocked.Count)
        {
            _blockedCount = blocked.Count;
            _blockedTitle = App.Loc("dutyflow.loop.turn_protected", blocked.Count); // 已保护的装备数量
        }
        UiLayout.Spacer();
        StatusBadge.Info(_blockedTitle);
        _removeBlocked = -1;
        RuleList("##df-blocked", blocked.Count, 4, _drawBlocked ??= DrawBlocked, _blockedRow ??= DrawBlockedRow);
        if (_removeBlocked >= 0) blocked.RemoveAt(_removeBlocked);
    }

    private void DrawBlocked() =>
        RuleVisibleRows(_turnInEditor!.TurnInBlacklist.Count, ref _resetBlockedScroll, _blockedRow!);

    private void DrawBlockedRow(int index)
    {
        using var row = ImRaii.PushId(index);
        var remove = App.Loc("dutyflow.loop.remove"); // 移除
        RuleItem(TurnInItemName(_turnInEditor!.TurnInBlacklist[index]), null, remove, IslandButtonKind.Ghost);
        if (IslandButton.Draw("##df-remove", remove, IslandButtonKind.Ghost,
                UiColors.Accent(), rowHeight: RuleRowHeight()))
        {
            _removeBlocked = index;
            _changed = true;
        }
    }

    private void DrawGearSearch()
    {
        var hint = App.Loc("dutyflow.loop.turn_search"); // 按名称、拼音或首字母搜索装备
        if (RuleSearch("##df-gear-search", hint, ref _gearQuery, ref _resetGearScroll) &&
            HasRuleMatches(_gearSearch, _data.GetGearItems(), _gearQuery, App.Loc("dutyflow.loop.turn_no_match"))) // 没有匹配的装备
            RuleList("##df-gear-results", _gearSearch.Results.Count, 5, _drawGearMatches ??= DrawGearMatches, _gearRow ??= DrawGearMatch);
    }

    private void DrawGearMatches() =>
        RuleVisibleRows(_gearSearch.Results.Count, ref _resetGearScroll, _gearRow!);

    private void DrawGearMatch(int index)
    {
        var item = _gearSearch.Results[index];
        using var row = ImRaii.PushId((int)item.ItemId);
        var blocked = _turnInEditor!.TurnInBlacklist;
        var listed = blocked.Contains(item.ItemId);
        var added = App.Loc("dutyflow.loop.turn_added"); // 已在黑名单
        var add = App.Loc("dutyflow.loop.turn_add"); // 加入黑名单
        var action = listed ? added : add;
        RuleItem(item.Name, GearLevelLabel(item.ItemId, item.ItemLevel), action, IslandButtonKind.Bordered, listed, listed ? add : added);
        if (IslandButton.Draw("##df-turn-add", action, IslandButtonKind.Bordered, UiColors.Accent(),
                rowHeight: RuleRowHeight(), enabled: !listed && blocked.Count < 512))
        {
            blocked.Add(item.ItemId);
            _changed = true;
        }
    }

    private void DrawTurnInBag()
    {
        // 仅打开下拉框时查询主背包。执行时仍由交装服务按实物复核。
        if (ImGui.IsWindowAppearing())
            _turnInBag = MemApiDutyLoop.CrossSortBagGear(_pluginInterface);
        if (_turnInBag.Length == 0)
            UiText.Disabled(App.Loc("dutyflow.loop.turn_no_gear")); // 未读到主背包装备
        foreach (var item in _turnInBag)
        {
            using var row = ImRaii.PushId((int)item);
            var blocked = _turnInEditor!.TurnInBlacklist;
            var listed = blocked.Contains(item);
            using var disabled = UiLayout.Disabled(listed || blocked.Count >= 512);
            if (!UiSelect.Selectable(TurnInItemName(item), listed)) continue;
            blocked.Add(item);
            _changed = true;
            break;
        }
    }

    private string TurnInItemName(uint id)
    {
        if (!_turnInNames.TryGetValue(id, out var label))
            _turnInNames[id] = label = _data.GetItemName(id) ?? App.Loc("dutyflow.loop.turn_unknown", id); // 无法识别时保留编号
        return label;
    }
}
