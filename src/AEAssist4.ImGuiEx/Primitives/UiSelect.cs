using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 可点选行与下拉框封装（必传 <c>selected</c>，防止漏传导致选中不高亮）。
/// </summary>
public static class UiSelect
{
    /// <summary>画一行可点选项；<paramref name="selected"/> 为真时高亮。<paramref name="label"/> 是显示文本。</summary>
    /// <returns>true 表示这一帧点了它。</returns>
    public static bool Selectable(string label, bool selected)
        => SelectableWithRole(label, selected, UiWidgetRole.Selectable);

    /// <summary>以下拉列表等语义角色画一行可点选项。</summary>
    internal static bool SelectableWithRole(string label, bool selected, UiWidgetRole role)
    {
        // 高亮底自己画（圆角 + 渐变）：悬停淡入淡出，选中时带一点强调色。排版和文字仍交给 ImGui。
        var style = ImGui.GetStyle();
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var id = ImGui.GetID(label);
        var hover = AEAssist4.ImGuiEx.Effects.UiAnim.Peek(id);
        var chosen = AEAssist4.ImGuiEx.Effects.UiAnim.Peek(id ^ 0x9E3779B9u, selected ? 1f : 0f);
        if (hover > 0f || chosen > 0f)
        {
            var min = ImGui.GetCursorScreenPos();
            var half = new System.Numerics.Vector2(MathF.Floor(style.ItemSpacing.X * 0.5f), MathF.Floor(style.ItemSpacing.Y * 0.5f));
            var height = MathF.Max(ImGui.GetTextLineHeight(), ImGui.CalcTextSize(label, true).Y);
            var max = new System.Numerics.Vector2(min.X + ImGui.GetContentRegionAvail().X, min.Y + height);
            var fill = AEAssist4.ImGuiEx.Safety.UiColors.Mix(
                AEAssist4.ImGuiEx.Safety.UiColors.IslandTileHovered with { W = hover },
                AEAssist4.ImGuiEx.Safety.UiColors.Mix(AEAssist4.ImGuiEx.Safety.UiColors.IslandTile, AEAssist4.ImGuiEx.Safety.UiColors.Accent(), 0.28f + 0.1f * hover),
                chosen);
            ImGui.GetWindowDrawList().AddRectFilled(min - half, max + half, ImGui.GetColorU32(fill), 6f * scale);
        }

        bool clicked;
        using (var colors = ImRaii.PushColor(ImGuiCol.Header, System.Numerics.Vector4.Zero))
        {
            colors.Push(ImGuiCol.HeaderHovered, System.Numerics.Vector4.Zero);
            colors.Push(ImGuiCol.HeaderActive, System.Numerics.Vector4.Zero);
            clicked = ImGui.Selectable(label, selected);
        }

        AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(id, ImGui.IsItemHovered());
        AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(id ^ 0x9E3779B9u, selected, AEAssist4.ImGuiEx.Effects.UiAnim.StateSeconds);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(role, label, isChecked: selected);
        return clicked;
    }

    /// <summary>下拉选择框封装（由 <c>ImRaii.Combo</c> 保证配对 <c>EndCombo</c>）。</summary>
    public static void Combo(string label, string preview, Action drawOptions, ImGuiComboFlags flags = ImGuiComboFlags.None)
    {
        // Combo popups inherit the card's vertical padding. Selectables extend into half the row spacing.
        var style = ImGui.GetStyle();
        var padding = style.WindowPadding;
        var minimumY = MathF.Ceiling(style.ItemSpacing.Y * 0.5f) + style.PopupBorderSize;
        using var inset = padding.Y < minimumY
            ? ImRaii.PushStyle(ImGuiStyleVar.WindowPadding, padding with { Y = MathF.Max(style.FramePadding.X, minimumY) })
            : default;
        using var combo = ImRaii.Combo(label, preview, flags);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Combo, label, isChecked: (bool)combo, valueText: preview);
        if (combo)
            drawOptions();
    }
}
