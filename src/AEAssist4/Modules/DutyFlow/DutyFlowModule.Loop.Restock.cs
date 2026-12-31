using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

/// <summary>每个阶段独立维护背包目标，普通和优质下限均计入目标总数。</summary>
internal sealed partial class DutyFlowModule
{
    private readonly DutyItemSearch<RestockItemInfo> _restockSearch = new(static item => item.Name);
    private DutyLoopPhaseSettings? _restockEditor;
    private string _restockQuery = "";
    private bool _resetRestock;
    private Action? _drawRestockMatches;
    private Action<int>? _restockRow;

    private bool CanRestock(DutyLoopPhaseSettings settings)
    {
        if (!settings.ValidRestockRules()) return false;
        foreach (var target in settings.RestockItems)
            if (_data.GetRestockItem(target.ItemId) is not { } item || target.Hq > 0 && !item.CanBeHq)
                return false;
        return true;
    }

    private void DrawRestockRules(DutyLoopPhaseSettings settings)
    {
        if (!ReferenceEquals(_restockEditor, settings))
        {
            _restockEditor = settings;
            _restockQuery = "";
            _resetRestock = true;
        }

        settings.RestockFreeSlots = RuleNumber("dutyflow.loop.restock_slots", settings.RestockFreeSlots, 0, 140,
            "##df-restock-slots");
        RuleNote(App.Loc("dutyflow.loop.restock_hint")); // 雇员铃、只补缺口、保留空格
        UiLayout.Divider();
        var items = settings.RestockItems;
        if (items.Count >= 140)
            RuleNote(App.Loc("dutyflow.loop.restock_full_hint")); // 已达清单上限
        else if (RuleSearch("##df-restock-search", App.Loc("dutyflow.loop.restock_search"), // 搜索补货物品
                     ref _restockQuery, ref _resetRestock) &&
                 HasRuleMatches(_restockSearch, _data.GetRestockItems(), _restockQuery,
                     App.Loc("dutyflow.loop.restock_none"))) // 无匹配结果
            RuleList("##df-restock-results", _restockSearch.Results.Count, 4,
                _drawRestockMatches ??= DrawRestockMatches, _restockRow ??= DrawRestockMatch);

        if (items.Count == 0)
        {
            RuleNote(App.Loc("dutyflow.loop.restock_empty_hint")); // 添加物品后才能启用
            return;
        }
        UiLayout.Spacer();
        DrawRestockTargets(items);
        if (items.Count == 0) return;
        if (!CanRestock(settings))
            UiBanner.Warning(App.Loc("dutyflow.loop.restock_invalid_hint")); // 数量、品质或重复物品无效
        else
            RuleNote(App.Loc("dutyflow.loop.restock_quality_hint")); // 普通与优质下限计入目标总数
    }

    private void DrawRestockMatches() =>
        RuleVisibleRows(_restockSearch.Results.Count, ref _resetRestock, _restockRow!);

    private void DrawRestockMatch(int index)
    {
        var item = _restockSearch.Results[index];
        using var row = ImRaii.PushId((int)item.ItemId);
        var list = _restockEditor!.RestockItems;
        var added = false;
        foreach (var target in list)
            if (target.ItemId == item.ItemId) { added = true; break; }
        var add = App.Loc("dutyflow.loop.restock_add"); // 加入清单
        var exists = App.Loc("dutyflow.loop.restock_added"); // 已在清单
        var action = added ? exists : add;
        RuleItem(item.Name, null, action, IslandButtonKind.Bordered, added);
        if (!IslandButton.Draw("##df-restock-add", action, IslandButtonKind.Bordered, UiColors.Accent(),
                rowHeight: RuleRowHeight(), enabled: !added && list.Count < 140)) return;
        list.Add(new DutyRestockItem(item.ItemId, 1));
        _changed = true;
    }

    private void DrawRestockTargets(List<DutyRestockItem> items)
    {
        var remove = App.Loc("dutyflow.loop.remove"); // 移除
        var width = ImGui.GetContentRegionAvail().X;
        var action = IslandButton.Measure(remove, IslandButtonKind.Ghost).X;
        var number = MathF.Max(80f * ImGuiHelpers.GlobalScale,
            ImGui.CalcTextSize("999999").X + ImGui.GetStyle().FramePadding.X * 2);
        var compact = width < number * 3 + action + 11 * ImGui.GetFontSize();
        var flags = ImGuiTableFlags.NoSavedSettings | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp;
        var height = 0f;
        if (items.Count > (compact ? 2 : 5))
        {
            flags |= ImGuiTableFlags.ScrollY;
            height = ImGui.GetTextLineHeightWithSpacing() + 6 * ImGui.GetFrameHeightWithSpacing();
        }
        using var table = ImRaii.Table("##df-restock-targets", compact ? 2 : 5, flags, new Vector2(0, height));
        if (!table) return;
        if (height > 0) ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(App.Loc("dutyflow.loop.restock_name"), ImGuiTableColumnFlags.WidthStretch); // 补货物品
        if (!compact)
        {
            ImGui.TableSetupColumn(App.Loc("dutyflow.loop.restock_total"), ImGuiTableColumnFlags.WidthFixed, number); // 目标总量
            ImGui.TableSetupColumn(App.Loc("dutyflow.loop.restock_nq"), ImGuiTableColumnFlags.WidthFixed, number); // 普通下限
            ImGui.TableSetupColumn(App.Loc("dutyflow.loop.restock_hq"), ImGuiTableColumnFlags.WidthFixed, number); // 优质下限
        }
        ImGui.TableSetupColumn("##df-restock-actions", ImGuiTableColumnFlags.WidthFixed, action);
        ImGui.TableHeadersRow();
        for (var i = 0; i < items.Count; i++)
        {
            using var scope = ImRaii.PushId(i);
            var target = items[i];
            var item = _data.GetRestockItem(target.ItemId);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.AlignTextToFramePadding();
            DrawRuleName(item?.Name ?? App.Loc("dutyflow.loop.restock_unknown", target.ItemId), // 未知物品
                ImGui.GetContentRegionAvail().X, null);
            var total = RestockAmount(compact, "dutyflow.loop.restock_total", "##df-restock-total", target.Total, 1);
            var nq = RestockAmount(compact, "dutyflow.loop.restock_nq", "##df-restock-nq", target.Nq, 0);
            var hq = RestockAmount(compact, "dutyflow.loop.restock_hq", "##df-restock-hq", target.Hq, 0,
                item?.CanBeHq == true || target.Hq != 0);
            if (total != target.Total || nq != target.Nq || hq != target.Hq)
            {
                items[i] = new DutyRestockItem(target.ItemId, total, nq, hq);
                _changed = true;
            }
            ImGui.TableNextColumn();
            if (!IslandButton.Draw("##df-restock-remove", remove, IslandButtonKind.Ghost, UiColors.Accent())) continue;
            items.RemoveAt(i);
            _changed = true;
            break;
        }
    }

    private int RestockAmount(bool compact, string label, string id, int amount, int minimum, bool enabled = true)
    {
        if (!compact) ImGui.TableNextColumn();
        if (!enabled)
        {
            if (!compact)
            {
                ImGui.AlignTextToFramePadding();
                UiText.Disabled("—");
            }
            return amount;
        }
        if (compact) return RuleNumber(label, amount, minimum, 999999, id);
        using (UiLayout.WithItemWidth(RunCountInputWidth))
            UiInput.DigitsInt(id, ref amount, minimum, 999999);
        return amount;
    }
}
