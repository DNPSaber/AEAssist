using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 空状态引导控件：居中显示弱化提示文本，并可选附带主行动按钮。
/// </summary>
public static class UiEmptyState
{
    /// <summary>纯函数计算居中水平偏移。</summary>
    public static float ComputeCenterOffset(float availableWidth, float contentWidth)
        => MathF.Max(0f, (MathF.Max(0f, availableWidth) - MathF.Max(0f, contentWidth)) * 0.5f);

    /// <summary>绘制居中的空状态提示与可选主行动按钮，返回按钮是否被点击。</summary>
    public static bool Draw(string message, string? actionLabel = null, float actionButtonWidthLogical = 150f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var padY = UiColors.SpaceLg * scale;
        var wrapW = MathF.Max(40f * scale, availW - UiColors.SpaceLg * 2f * scale);

        ImGui.Dummy(new Vector2(0f, padY));

        var singleLineSize = ImGui.CalcTextSize(message);
        if (singleLineSize.X <= wrapW)
        {
            var offset = ComputeCenterOffset(availW, singleLineSize.X);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                ImGui.TextUnformatted(message);
        }
        else
        {
            var wrappedSize = ImGui.CalcTextSize(message, false, wrapW);
            var offset = ComputeCenterOffset(availW, wrappedSize.X);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + offset);
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            {
                using var wrap = Dalamud.Interface.Utility.Raii.ImRaii.TextWrapPos(ImGui.GetCursorPosX() + wrapW);
                ImGui.TextUnformatted(message);
            }
        }

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, message, valueText: message, stripId: false);

        var clicked = false;
        if (!string.IsNullOrEmpty(actionLabel))
        {
            ImGui.Dummy(new Vector2(0f, UiColors.SpaceSm * scale));
            var btnW = MathF.Min(actionButtonWidthLogical * scale, availW);
            var btnOffset = ComputeCenterOffset(availW, btnW);
            ImGui.SetCursorPosX(ImGui.GetCursorPosX() + btnOffset);

            var accent = UiColors.ReadableFill(UiColors.Accent(), out var textColor);
            using var cBtn = UiColors.Push(ImGuiCol.Button, accent);
            using var cHov = UiColors.Push(ImGuiCol.ButtonHovered, UiColors.ScaleRgb(accent, 1.12f));
            using var cAct = UiColors.Push(ImGuiCol.ButtonActive, UiColors.ScaleRgb(accent, 0.88f));
            using var cTxt = UiColors.Push(ImGuiCol.Text, textColor);

            var safeScale = scale > 0f && float.IsFinite(scale) ? scale : 1f;
            clicked = ScaledButton.Draw(actionLabel, btnW / safeScale);
        }

        ImGui.Dummy(new Vector2(0f, padY));
        return clicked;
    }
}
