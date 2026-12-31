using System.Numerics;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

/// <summary>循环维护中共用的参数、选品和滚动列表布局。</summary>
internal sealed partial class DutyFlowModule
{
    private static void RuleNote(string text)
    {
        using var color = UiColors.Push(ImGuiCol.Text, UiColors.TextMuted());
        UiText.Wrapped(text);
    }

    // 以当前缩进或子窗的右边缘为准。窄窗放不下时让右侧控件换行。
    private static void RuleRight(float width)
    {
        var end = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= end)
            UiLayout.SameLine();
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + MathF.Max(0, ImGui.GetContentRegionAvail().X - width));
    }

    private int RuleNumber(string key, int value, int min, int max, string idLabel = "##df-company-number")
    {
        using var id = ImRaii.PushId(key);
        ImGui.AlignTextToFramePadding();
        UiText.Label(SettingSearch.Label(key));
        RuleRight(SettingRow.ComputeRightColumnWidth(ImGui.GetContentRegionAvail().X,
            RunCountInputWidth, ImGuiHelpers.GlobalScale));
        using (UiLayout.WithItemWidth(RunCountInputWidth))
            if (UiInput.DigitsInt(idLabel, ref value, min, max)) _changed = true;
        return value;
    }

    private static float RuleRowHeight() => MathF.Max(ImGui.GetFrameHeight(),
        IslandButton.Measure(App.Loc("dutyflow.loop.offer_pick"), IslandButtonKind.Bordered).Y); // 选择

    private static bool RuleSearch(string id, string hint, ref string query, ref bool reset)
    {
        if (IslandSearchBox.Draw(id, hint, ref query, ImGui.GetContentRegionAvail().X))
            reset = true;
        return !string.IsNullOrWhiteSpace(query);
    }

    private static bool HasRuleMatches<T>(DutyItemSearch<T> search, IReadOnlyList<T> items, string query, string empty)
    {
        if (!search.Update(items, query))
            RuleNote(App.Loc("dutyflow.loop.turn_indexing")); // 正在准备拼音搜索
        else if (search.Results.Count == 0)
            RuleNote(empty);
        else
            return true;
        return false;
    }

    private string GearLevelLabel(uint id, uint level)
    {
        if (!_gearLabels.TryGetValue(id, out var label))
            _gearLabels[id] = label = App.Loc("dutyflow.loop.turn_result", level); // 装备品级
        return label;
    }

    // 让装备、商品与已保护列表共用同一行高，长物品名不可挤走单价或操作。
    private void RuleItem(string name, string? detail, string action, IslandButtonKind kind, bool selected = false,
        string? alternate = null)
    {
        var gap = ImGui.GetStyle().ItemSpacing.X * 2;
        var actionWidth = IslandButton.Measure(action, kind).X;
        var column = alternate == null ? actionWidth : MathF.Max(actionWidth, IslandButton.Measure(alternate, kind).X);
        var nameWidth = ImGui.GetContentRegionAvail().X - column - gap;
        var detailWidth = detail == null ? 0f : ImGui.CalcTextSize(detail).X;
        var showDetail = detail != null && nameWidth >= detailWidth + gap + 5 * ImGui.GetFontSize();
        if (showDetail) nameWidth -= detailWidth + gap;

        ImGui.AlignTextToFramePadding();
        using (UiColors.Push(ImGuiCol.Text, selected ? UiColors.Info : UiColors.TextDefault()))
            DrawRuleName(name, nameWidth, showDetail ? null : detail);
        if (showDetail)
        {
            RuleRight(detailWidth + gap + column);
            using var color = UiColors.Push(ImGuiCol.Text, UiColors.TextMuted());
            UiText.Label(detail!);
        }
        RuleRight(actionWidth);
    }

    private readonly Dictionary<string, (float Width, float FontSize, string Text)> _shortNames = [];

    private void DrawRuleName(string name, float width, string? hiddenDetail)
    {
        if (ImGui.CalcTextSize(name).X <= width)
        {
            UiText.Label(name);
            if (hiddenDetail != null) UiTooltip.ForLast(hiddenDetail);
            return;
        }
        if (!_shortNames.TryGetValue(name, out var cached) || cached.Width != width || cached.FontSize != ImGui.GetFontSize())
        {
            var shortName = "…";
            for (var i = name.Length - 1; i >= 5; i--)
            {
                var display = UiText.MiddleEllipsis(name, i);
                if (ImGui.CalcTextSize(display).X > width) continue;
                shortName = display;
                break;
            }
            if (_shortNames.Count >= 128) _shortNames.Clear();
            _shortNames[name] = cached = (width, ImGui.GetFontSize(), shortName);
        }
        UiText.Label(cached.Text);
        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(hiddenDetail == null ? name : string.Concat(name, " · ", hiddenDetail));
    }

    private static void RuleList(string id, int count, int visible, Action draw, Action<int> row)
    {
        if (count > visible)
        {
            var style = ImGui.GetStyle();
            var inset = Vector2.Max(style.WindowPadding, style.FramePadding);
            using var padding = UiLayout.WithWindowPadding(inset);
            var height = (RuleRowHeight() + style.ItemSpacing.Y) * visible - style.ItemSpacing.Y
                + 2 * inset.Y;
            UiLayout.Child(id, new Vector2(0, height), draw);
            return;
        }
        for (var i = 0; i < count; i++) row(i);
    }

    private static void RuleVisibleRows(int count, ref bool reset, Action<int> row)
    {
        if (reset)
        {
            ImGui.SetScrollY(0);
            reset = false;
        }
        var clipper = ImGui.ImGuiListClipper();
        try
        {
            clipper.Begin(count, RuleRowHeight() + ImGui.GetStyle().ItemSpacing.Y);
            while (clipper.Step())
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++) row(i);
        }
        finally { clipper.Destroy(); }
    }
}
