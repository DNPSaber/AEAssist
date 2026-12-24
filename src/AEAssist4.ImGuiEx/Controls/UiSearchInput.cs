using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 带提示占位文本与内联清空按钮（×）的搜索输入框，适配 <see cref="UiAutomationProbe"/> 探针。
/// </summary>
public static class UiSearchInput
{
    /// <summary>纯函数计算输入框与清空按钮的布局宽度，避免窄容器下横向溢出。</summary>
    public static (float InputWidth, float ClearButtonWidth) ComputeWidths(
        float availableWidth,
        bool hasQuery,
        float frameHeight,
        float spacing,
        float minInputWidth = 40f)
    {
        var safeAvail = MathF.Max(1f, availableWidth);
        if (!hasQuery)
            return (safeAvail, 0f);

        var clearW = MathF.Max(16f, frameHeight);
        var safeSpacing = MathF.Max(0f, spacing);
        var availableForInput = safeAvail - clearW - safeSpacing;
        if (availableForInput < 1f)
        {
            clearW = MathF.Max(1f, MathF.Min(clearW, safeAvail * 0.5f));
            safeSpacing = MathF.Min(safeSpacing, MathF.Max(0f, safeAvail - clearW - 1f));
            availableForInput = MathF.Max(1f, safeAvail - clearW - safeSpacing);
        }

        var inputW = availableForInput;
        return (inputW, clearW);
    }

    /// <summary>绘制带提示词与内联清空按钮的搜索框；内容变更或被清空时返回 true。</summary>
    public static bool Draw(string id, string hint, ref string query, int maxLength = 256, float logicalWidth = 0f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var targetW = logicalWidth > 0f ? MathF.Min(logicalWidth * scale, availW) : availW;
        var hasQuery = !string.IsNullOrEmpty(query);
        var frameH = ImGui.GetFrameHeight();
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        var (inputW, clearW) = ComputeWidths(targetW, hasQuery, frameH, spacing, 40f * scale);

        var changed = false;
        using var idScope = ImRaii.PushId(id);

        ImGui.SetNextItemWidth(inputW);
        if (ImGui.InputTextWithHint("##search-input", hint, ref query, maxLength))
            changed = true;
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.TextInput, id, valueText: query);

        if (hasQuery)
        {
            ImGui.SameLine(0f, spacing);
            using var pad = ImRaii.PushStyle(ImGuiStyleVar.FramePadding, new Vector2(0f, ImGui.GetStyle().FramePadding.Y));
            using var muted = UiColors.Push(ImGuiCol.Text, UiColors.TextMuted());
            if (ScaledButton.DrawSized("\u00D7##clear", new Vector2(clearW, frameH)))
            {
                query = string.Empty;
                changed = true;
            }
            if (UiAutomationProbe.Enabled)
                UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, $"\u00D7##clear-{id}");
        }

        return changed;
    }
}
