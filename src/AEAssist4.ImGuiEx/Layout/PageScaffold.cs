using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 统一页面骨架页头：主题强调竖条 + 大号标题 + 可选右侧主操作/状态区 + 灰色副标题说明。
/// </summary>
public static class PageScaffold
{
    /// <summary>绘制标准模块页头，统一各页面字阶、留白与右侧操作对齐。</summary>
    public static void DrawHeader(string title, string? subtitle = null, Action? rightAction = null, float rightActionWidthLogical = 0f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var titleSize = UiFont.MeasureTitle(title);
        var lineH = MathF.Max(titleSize.Y, ImGui.GetTextLineHeight());
        var barW = 3.5f * scale;
        var gap = UiColors.SpaceSm * scale;
        var pos = ImGui.GetCursorScreenPos();
        var drawList = ImGui.GetWindowDrawList();

        var barMin = new Vector2(pos.X, pos.Y + 2f * scale);
        var barMax = new Vector2(pos.X + barW, pos.Y + lineH - 2f * scale);
        drawList.AddRectFilled(barMin, barMax, ImGui.GetColorU32(UiColors.Accent()), 1.75f * scale);

        var textPos = new Vector2(pos.X + barW + gap, pos.Y + (lineH - titleSize.Y) * 0.5f);
        UiFont.DrawTitle(drawList, textPos, ImGui.GetColorU32(UiColors.TextDefault()), title);
        var titleW = barW + gap + titleSize.X;

        if (rightAction is not null)
        {
            var availW = ImGui.GetContentRegionAvail().X;
            ImGui.Dummy(new Vector2(titleW, lineH));
            if (UiAutomationProbe.Enabled)
                UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, title, valueText: title, stripId: false);

            if (rightActionWidthLogical > 0f)
            {
                var rightW = rightActionWidthLogical * scale;
                if (titleW + UiColors.SpaceMd * scale + rightW <= availW)
                    ImGui.SameLine(0f, 0f);
                ImGui.SetCursorPosX(pos.X - ImGui.GetWindowPos().X + ImGui.GetScrollX() + MathF.Max(0f, availW - rightW));
            }
            else
            {
                ImGui.SameLine(0f, UiColors.SpaceMd * scale);
            }

            rightAction();
            // 确保下一行从标题与右侧操作二者较低的底边开始。
            var nextY = MathF.Max(pos.Y + lineH, ImGui.GetItemRectMax().Y);
            if (ImGui.GetCursorScreenPos().Y < nextY)
                ImGui.SetCursorScreenPos(new Vector2(pos.X, nextY));
        }
        else
        {
            ImGui.Dummy(new Vector2(titleW, lineH));
            if (UiAutomationProbe.Enabled)
                UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, title, valueText: title, stripId: false);
        }

        if (!string.IsNullOrWhiteSpace(subtitle))
        {
            UiLayout.Placeholder(new Vector2(1f, 2f * scale));
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(subtitle);
        }

        UiLayout.Placeholder(new Vector2(1f, UiColors.SpaceSm * scale));
    }
}
