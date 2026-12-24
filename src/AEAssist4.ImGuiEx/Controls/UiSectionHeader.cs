using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 分节标题控件：左侧主题强调竖条 + 清晰标题文本 + 可选右侧操作回调。
/// </summary>
public static class UiSectionHeader
{
    /// <summary>绘制带左侧强调竖条的节标题，并可选在同行右侧绘制动作控件。</summary>
    public static void Draw(string text, Action? rightAction = null, float rightActionWidthLogical = 0f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var lineH = ImGui.GetTextLineHeight();
        var barW = 3f * scale;
        var gap = UiColors.SpaceSm * scale;
        var pos = ImGui.GetCursorScreenPos();
        var availTotalW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);

        var drawList = ImGui.GetWindowDrawList();
        var barMin = new Vector2(pos.X, pos.Y + 1f * scale);
        var barMax = new Vector2(pos.X + barW, pos.Y + lineH - 1f * scale);
        drawList.AddRectFilled(barMin, barMax, ImGui.GetColorU32(UiColors.Accent()), 1.5f * scale);

        ImGui.Dummy(new Vector2(barW + gap, lineH));
        ImGui.SameLine(0f, 0f);

        var titleMin = ImGui.GetCursorScreenPos();
        var rightReserve = rightAction is not null && rightActionWidthLogical > 0f
            ? rightActionWidthLogical * scale + gap
            : 0f;
        var titleClipMaxX = MathF.Max(titleMin.X + 1f, pos.X + availTotalW - rightReserve);
        using (new ClipRectScope(drawList, titleMin, new Vector2(titleClipMaxX, titleMin.Y + lineH), true))
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextDefault()))
        {
            ImGui.TextUnformatted(text);
        }

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, text, valueText: text, stripId: false);

        if (rightAction is not null)
        {
            if (rightActionWidthLogical > 0f)
            {
                ImGui.SameLine(0f, gap);
                var rightW = rightActionWidthLogical * scale;
                var availX = ImGui.GetContentRegionAvail().X;
                if (availX > rightW)
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + availX - rightW);
            }
            else
            {
                ImGui.SameLine(0f, UiColors.SpaceMd * scale);
            }

            rightAction();
        }

        ImGui.Dummy(new Vector2(0f, UiColors.SpaceXs * scale));
    }
}
