using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 浮岛风格的紧凑胶囊开关。开与关用三样东西同时区分，不只靠颜色：
/// 开 = 强调色实心底 + 加粗深色字 + 实心圆点；关 = 暗底 + 细描边 + 弱化字 + 空心圆圈。
/// 翻转时底色短暂过渡，并向外扩散一圈描边、飞出几颗粒子。
/// </summary>
public static class ChipToggle
{
    /// <summary>左侧状态标记的直径（逻辑像素）。</summary>
    public const float MarkDiameter = 6f;

    /// <summary>状态标记与文字之间的间距（逻辑像素）。</summary>
    public const float MarkGap = 5f;

    /// <summary>默认左右内边距（逻辑像素）。</summary>
    public const float DefaultHorizontalPadding = 9f;

    /// <summary>纯函数计算胶囊尺寸：左右内边距 + 状态标记 + 间距 + 文字宽，且宽不小于高。各参数单位须一致。</summary>
    public static Vector2 ComputeSize(float textWidth, float height, float horizontalPadding, float markDiameter, float markGap)
    {
        var clampedHeight = MathF.Max(1f, height);
        var width = MathF.Max(0f, horizontalPadding) * 2f + MathF.Max(0f, markDiameter) + MathF.Max(0f, markGap) + MathF.Max(0f, textWidth);
        return new Vector2(MathF.Max(clampedHeight, width), clampedHeight);
    }

    /// <summary>在 ImGui 上下文中按当前字体与 DPI 缩放测量胶囊像素尺寸。</summary>
    public static Vector2 MeasureScreen(string label, float logicalHeight, float logicalHorizontalPadding = DefaultHorizontalPadding)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var textWidth = ImGui.CalcTextSize(UiText.VisibleSpan(label)).X;
        return ComputeSize(textWidth, logicalHeight * scale, logicalHorizontalPadding * scale, MarkDiameter * scale, MarkGap * scale);
    }

    /// <summary>
    /// 绘制胶囊开关（零堆分配），返回本帧是否被点击。<paramref name="size"/> 可以比测量值宽（同列对齐时），内容靠左排。
    /// </summary>
    public static bool Draw(string id, string label, bool isOn, Vector4 accentColor, Vector2 size,
        float logicalHorizontalPadding = DefaultHorizontalPadding, bool enabled = true, bool effects = true)
    {
        var clampedSize = new Vector2(MathF.Max(1f, size.X), MathF.Max(1f, size.Y));
        using var disabled = UiLayout.Disabled(!enabled);

        var pressed = ImGui.InvisibleButton(id, clampedSize) && enabled;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = enabled && ImGui.IsItemHovered();
        var active = enabled && ImGui.IsItemActive();
        var itemId = ImGuiP.GetItemID();

        var now = ImGui.GetTime();
        var changedAt = UiFx.Toggles.Observe(itemId, isOn, now, ImGui.GetFrameCount());
        var age = changedAt == ToggleFxTracker.NeverChanged ? float.PositiveInfinity : (float)(now - changedAt);

        // 文字色按未悬停的底色定一次，悬停提亮时不会来回跳。
        var onFill = UiColors.ReadableFill(accentColor with { W = 1f }, out var onText);
        // 悬停、按下都是渐变；点一下整颗胶囊先缩一点再弹回来。
        var hoverT = UiAnim.Toggle(itemId ^ 0x51ED270Bu, hovered);
        var pressT = UiAnim.Toggle(itemId ^ 0x2545F491u, active, 0.06f);
        if (pressed)
            UiAnim.Kick(itemId);
        var bounce = UiAnim.Bounce(itemId);
        var onBg = UiColors.ScaleRgb(onFill, 1f + 0.06f * hoverT - 0.12f * pressT, 1f);
        var offBg = UiColors.Mix(UiColors.IslandChipOff, UiColors.IslandChipOffHovered, hoverT);
        var blend = age < UiFx.ColorBlendSeconds ? age / UiFx.ColorBlendSeconds : 1f;
        var bg = UiColors.Mix(isOn ? offBg : onBg, isOn ? onBg : offBg, blend);
        var border = UiColors.Mix(isOn ? UiColors.IslandChipOffBorder : onBg, isOn ? onBg : UiColors.IslandChipOffBorder, blend);
        var textColor = UiColors.Mix(isOn ? UiColors.IslandChipOffText : onText, isOn ? onText : UiColors.IslandChipOffText, blend);

        var scale = ImGuiHelpers.GlobalScale;
        var rounding = clampedSize.Y * 0.5f;
        var drawList = ImGui.GetWindowDrawList();
        var grow = MathF.Round((bounce * 2.5f - pressT) * scale);
        var drawMin = min - new Vector2(grow, grow);
        var drawMax = max + new Vector2(grow, grow);
        drawList.AddRectFilled(drawMin, drawMax, ImGui.GetColorU32(bg), MathF.Max(0f, rounding + grow));
        drawList.AddRect(drawMin, drawMax, ImGui.GetColorU32(border), MathF.Max(0f, rounding + grow), ImDrawFlags.None, 1f);

        // 状态标记与文字都落在整数像素上，避免小字号下发虚。
        var padding = MathF.Max(0f, logicalHorizontalPadding) * scale;
        var markRadius = MarkDiameter * scale * 0.5f;
        var midY = MathF.Floor((min.Y + max.Y) * 0.5f) + 0.5f;
        var markCenter = new Vector2(MathF.Floor(min.X + padding + markRadius) + 0.5f, midY);
        if (isOn)
            drawList.AddCircleFilled(markCenter, markRadius * (1f + 0.6f * MathF.Max(0f, bounce)), ImGui.GetColorU32(textColor), 12);
        else
            drawList.AddCircle(markCenter, markRadius - 0.5f * scale, ImGui.GetColorU32(UiColors.IslandChipOffMark), 12, MathF.Max(1f, 1.5f * scale));

        var visible = UiText.VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var textPos = new Vector2(
            MathF.Floor(min.X + padding + MarkDiameter * scale + MarkGap * scale),
            MathF.Floor(min.Y + (clampedSize.Y - textSize.Y) * 0.5f));
        var textU32 = ImGui.GetColorU32(textColor);

        using (new ClipRectScope(drawList, min, max - new Vector2(MathF.Max(2f, padding * 0.5f), 0f), true))
        {
            UiFont.Text(drawList, textPos, textU32, visible);
        }

        if (effects && enabled)
            UiFx.DrawToggleBurst(drawList, min, max, isOn ? onBg : UiColors.IslandChipOffMark, age, itemId, withParticles: isOn);

        if (UiAutomationProbe.Enabled)
        {
            var raw = UiAutomationProbe.CombineRawId(label, id);
            UiAutomationProbe.RecordCustom(
                UiWidgetRole.PillToggle,
                raw,
                min,
                max,
                itemId,
                hovered,
                active,
                ImGui.IsItemVisible(),
                enabled,
                isChecked: isOn);
        }

        return pressed;
    }
}
