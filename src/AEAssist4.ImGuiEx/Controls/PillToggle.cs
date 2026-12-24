using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 无圆点胶囊开关控件：纯色圆角胶囊底 + 居中简洁标签，无内部滑块圆点。
/// 开启态使用主题强调色底 + 按底色亮度自动选的高对比度文字；关闭态使用深板岩灰底 + 细描边 + 弱化文字。
/// </summary>
public static class PillToggle
{
    private const float EstimatedAsciiCharWidth = 7.5f;
    private const float EstimatedWideCharWidth = 14f;

    /// <summary>计算胶囊圆角半径（高度的一半）。</summary>
    public static float ComputeRounding(float height) => MathF.Max(1f, height) * 0.5f;

    /// <summary>纯函数计算胶囊尺寸（保证宽度不小于高度且左右留足内边距）。</summary>
    public static Vector2 ComputePillSize(float textWidth, float height, float horizontalPadding)
    {
        var clampedHeight = MathF.Max(1f, height);
        var clampedWidth = MathF.Max(0f, textWidth);
        var clampedPad = MathF.Max(0f, horizontalPadding);
        var width = MathF.Max(clampedHeight, clampedWidth + clampedPad * 2f);
        return new Vector2(width, clampedHeight);
    }

    /// <summary>纯函数计算胶囊尺寸（重载，接收文本二维尺寸）。</summary>
    public static Vector2 ComputePillSize(Vector2 textSize, float height, float horizontalPadding)
        => ComputePillSize(textSize.X, height, horizontalPadding);

    /// <summary>无 ImGui 上下文时的估算测量（真实绘制请用 <see cref="MeasureScreen"/>）。</summary>
    public static Vector2 Measure(string label, float height, float horizontalPadding)
    {
        var visible = VisibleSpan(label);
        var estimatedWidth = 0f;
        for (var i = 0; i < visible.Length; i++)
            estimatedWidth += visible[i] > 0x7F ? EstimatedWideCharWidth : EstimatedAsciiCharWidth;
        return ComputePillSize(estimatedWidth, height, horizontalPadding);
    }

    /// <summary>在 ImGui 上下文中按当前字体与 DPI 缩放测量胶囊像素尺寸。</summary>
    public static Vector2 MeasureScreen(string label, float logicalHeight, float logicalHorizontalPadding)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var textWidth = ImGui.CalcTextSize(VisibleSpan(label)).X;
        return ComputePillSize(textWidth, logicalHeight * scale, logicalHorizontalPadding * scale);
    }

    /// <summary>绘制无圆点胶囊开关（零堆分配），返回本帧是否被点击。</summary>
    public static bool Draw(string id, string label, bool isOn, Vector4 accentColor, Vector2 size, bool enabled = true)
        => DrawWithRole(id, label, isOn, accentColor, size, UiWidgetRole.PillToggle, enabled);

    /// <summary>以指定语义角色绘制胶囊控件（供胶囊开关与三态控制栏复用）。</summary>
    internal static bool DrawWithRole(string id, string label, bool isOn, Vector4 accentColor, Vector2 size, UiWidgetRole role, bool enabled = true)
    {
        var clampedSize = new Vector2(MathF.Max(1f, size.X), MathF.Max(1f, size.Y));
        using var disabled = UiLayout.Disabled(!enabled);

        var pressed = ImGui.InvisibleButton(id, clampedSize) && enabled;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = enabled && ImGui.IsItemHovered();
        var active = enabled && ImGui.IsItemActive();

        var rounding = ComputeRounding(clampedSize.Y);
        var drawList = ImGui.GetWindowDrawList();

        var itemId = ImGuiP.GetItemID();
        var scale = ImGuiHelpers.GlobalScale;
        var hoverT = UiAnim.Toggle(itemId ^ 0x51ED270Bu, hovered);
        var pressT = UiAnim.Toggle(itemId ^ 0x2545F491u, active, 0.06f);
        var onT = UiAnim.Toggle(itemId ^ 0x9E3779B9u, isOn, UiAnim.StateSeconds);
        if (pressed)
            UiAnim.Kick(itemId);
        var bounce = UiAnim.Bounce(itemId);

        // 开：强调色实底 + 按底色亮度选的字色；关：暗底细描边 + 弱化字。
        // 两态之间、悬停与按下都是渐变，不是一帧跳变。
        var fill = UiColors.ReadableFill(accentColor with { W = 1f }, out var onText);
        var onBg = UiColors.Mix(UiColors.Mix(fill, UiColors.IslandText, 0.12f * hoverT), UiColors.IslandSurface, 0.15f * pressT);
        var offBg = UiColors.Mix(UiColors.Mix(UiColors.MutedPillBg, UiColors.MutedPillHovered, hoverT), UiColors.MutedPillActive, pressT);
        var bg = UiColors.Mix(offBg, onBg, onT);
        var border = UiColors.Mix(UiColors.MutedPillBorder, onBg, onT);
        var textColor = UiColors.Mix(UiColors.MutedPillText, onText, onT);

        // 点一下：整颗胶囊先缩一点再弹回来；按住时略微缩进。
        var grow = MathF.Round((bounce * 2.5f - pressT) * scale);
        var drawMin = min - new Vector2(grow, grow);
        var drawMax = max + new Vector2(grow, grow);
        drawList.AddRectFilled(drawMin, drawMax, ImGui.GetColorU32(bg), MathF.Max(0f, rounding + grow));
        drawList.AddRect(drawMin, drawMax, ImGui.GetColorU32(border), MathF.Max(0f, rounding + grow), ImDrawFlags.None, 1f);

        var visible = VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var textPos = new Vector2(
            min.X + MathF.Max(2f, (clampedSize.X - textSize.X) * 0.5f),
            min.Y + (clampedSize.Y - textSize.Y) * 0.5f);

        using (new ClipRectScope(drawList, min + new Vector2(2f, 0f), max - new Vector2(2f, 0f), true))
        {
            UiFont.Text(drawList, textPos, ImGui.GetColorU32(textColor), visible);
        }
        if (UiAutomationProbe.Enabled)
        {
            var raw = UiAutomationProbe.CombineRawId(label, id);
            UiAutomationProbe.RecordCustom(
                role,
                raw,
                min,
                max,
                ImGuiP.GetItemID(),
                hovered,
                active,
                ImGui.IsItemVisible(),
                enabled,
                isChecked: isOn);
        }

        return pressed;
    }

    private static ReadOnlySpan<char> VisibleSpan(string? label) => UiText.VisibleSpan(label);
}
