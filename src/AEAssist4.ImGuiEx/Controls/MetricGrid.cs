using System.Globalization;
using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 独立状态/调试面板复用的网格与行原语：键值指标行、进度条行、决策轨迹行。
/// </summary>
public static class MetricGrid
{
    private static readonly string[] CachedPercents = BuildCachedPercents();

    private static string[] BuildCachedPercents()
    {
        var table = new string[101];
        for (var i = 0; i <= 100; i++)
            table[i] = string.Concat(i.ToString(CultureInfo.InvariantCulture), "%");
        return table;
    }

    /// <summary>将进度比例安全钳制到 <c>[0, 1]</c>。</summary>
    public static float ClampFraction(float fraction)
        => float.IsFinite(fraction) ? Math.Clamp(fraction, 0f, 1f) : 0f;

    /// <summary>将比例格式化为整数百分比文本（如 <c>75%</c>，零每帧堆分配）。</summary>
    public static string FormatPercent(float fraction)
        => CachedPercents[Math.Clamp((int)MathF.Round(ClampFraction(fraction) * 100f), 0, 100)];

    /// <summary>绘制一行键值对指标。</summary>
    public static void MetricRow(string label, string value, Vector4? valueColor = null)
    {
        UiText.Disabled(label);
        var rowMin = ImGui.GetItemRectMin();
        ImGui.SameLine();
        if (valueColor is { } color)
        {
            using var push = UiColors.Push(ImGuiCol.Text, color);
            UiText.Wrapped(value);
        }
        else
        {
            UiText.Wrapped(value);
        }

        if (UiAutomationProbe.Enabled)
        {
            var valueMax = ImGui.GetItemRectMax();
            var rowMax = new Vector2(MathF.Max(rowMin.X, valueMax.X), MathF.Max(rowMin.Y, valueMax.Y));
            UiAutomationProbe.RecordCustom(UiWidgetRole.Metric, label, rowMin, rowMax, visible: ImGui.IsItemVisible(), valueText: value, stripId: false);
        }
    }

    /// <summary>绘制一行键值对指标，按 <paramref name="highlight"/> 决定是否高亮。</summary>
    public static void MetricRow(string label, string value, bool highlight)
        => MetricRow(label, value, highlight ? UiColors.Highlight : null);

    /// <summary>绘制带百分比/说明文本的横向进度条行。</summary>
    public static void ProgressRow(
        string label,
        float fraction,
        string? overlayText = null,
        float barLogicalWidth = 160f,
        Vector4? fillColor = null)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var clamped = ClampFraction(fraction);
        var text = overlayText ?? FormatPercent(clamped);
        var textSize = ImGui.CalcTextSize(text);

        UiText.Disabled(label);
        ImGui.SameLine();

        var avail = ImGui.GetContentRegionAvail().X;
        var baseWidth = barLogicalWidth > 0f
            ? barLogicalWidth * scale
            : MathF.Max(80f * scale, avail);
        var textFitsInside = textSize.X + 16f * scale <= MathF.Max(baseWidth, avail);
        var desiredWidth = MathF.Max(baseWidth, textSize.X + 16f * scale);
        var width = avail > 0f
            ? (textFitsInside ? MathF.Min(desiredWidth, MathF.Max(baseWidth, avail)) : MathF.Max(48f * scale, avail * 0.45f))
            : MathF.Max(1f, desiredWidth);
        var height = MathF.Max(14f * scale, ImGui.GetTextLineHeight() + 4f * scale);

        var min = ImGui.GetCursorScreenPos();
        var max = min + new Vector2(width, height);
        var rounding = height * 0.25f;
        var drawList = ImGui.GetWindowDrawList();

        drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.ProgressTrack), rounding);
        // 进度条的长度平滑跟随数值，不一格一格跳；文字仍显示真实数值。
        var shown = AEAssist4.ImGuiEx.Effects.UiAnim.Follow(ImGui.GetID(label) ^ 0x50A0C0DEu, clamped);
        if (shown > 0f)
        {
            var fillMax = new Vector2(min.X + width * shown, max.Y);
            drawList.AddRectFilled(min, fillMax, ImGui.GetColorU32(fillColor ?? UiColors.Info), rounding);
        }
        drawList.AddRect(min, max, ImGui.GetColorU32(UiColors.ProgressBorder), rounding);

        if (textFitsInside)
        {
            var textPos = new Vector2(
                MathF.Max(min.X + 4f * scale, min.X + (width - textSize.X) * 0.5f),
                min.Y + (height - textSize.Y) * 0.5f);
            // 为深浅交叉进度条上的文字垫一层极轻半透明暗衬，避免撞色。
            var pad = new Vector2(4f * scale, 1f * scale);
            drawList.AddRectFilled(textPos - pad, textPos + textSize + pad, ImGui.GetColorU32(UiColors.IslandSurface with { W = 0.55f }), 3f * scale);
            using (new ClipRectScope(drawList, min + new Vector2(2f, 0f), max - new Vector2(2f, 0f), true))
                UiFont.Text(drawList, textPos, ImGui.GetColorU32(UiColors.TextPrimary), text);
            ImGui.Dummy(new Vector2(width, height));
        }
        else
        {
            ImGui.Dummy(new Vector2(width, height));
            ImGui.SameLine(0f, 6f * scale);
            UiText.Label(text);
        }
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.Metric, label, min, max, valueText: text, stripId: false);
    }

    /// <summary>绘制一条紧凑的决策轨迹行（时间 + lane + 规则 + 动作）。</summary>
    public static void TraceRow(string timestamp, string lane, string ruleId, string actionText, Vector4? laneColor = null)
    {
        UiText.Disabled(timestamp);
        ImGui.SameLine();
        using (UiColors.Push(ImGuiCol.Text, laneColor ?? UiColors.Info))
            UiText.Label(lane);
        ImGui.SameLine();
        UiText.Label(ruleId);
        if (!string.IsNullOrEmpty(actionText))
        {
            ImGui.SameLine();
            UiText.Disabled(actionText);
        }
    }
}
