using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 勾选框。排版、点击与标签文字仍由 ImGui 的 Checkbox 负责，方框和对勾由这里自己画：
/// 勾上时底色渐变成强调色、对勾一笔画出、方框轻轻弹一下；悬停有渐变。
/// <see cref="Draw(string, bool, Action{bool})"/> 另带即时回调：值变更时通过 onSave 通知调用方持久化，自身不持有配置引用。
/// </summary>
public static class ConfigCheckbox
{
    private const uint OnSalt = 0x9E3779B9u;
    private const float BoxRadius = 6f;

    /// <summary>
    /// 绘制 Checkbox，值变更时调用 onSave。
    /// </summary>
    /// <param name="label">控件标签。</param>
    /// <param name="currentValue">当前布尔值。</param>
    /// <param name="onSave">值变更时的回调，参数为新值。</param>
    /// <returns>true 如果值发生了变更。</returns>
    public static bool Draw(string label, bool currentValue, Action<bool> onSave)
    {
        var value = currentValue;
        var pressed = Draw(label, ref value);
        if (pressed)
        {
            onSave(value);
            return true;
        }
        return false;
    }

    /// <summary>纯函数：对勾画到 progress（0..1）时，第一笔（短的那笔）与第二笔各画出多少。先画完第一笔再画第二笔。</summary>
    public static void CheckStrokes(float progress, out float first, out float second)
    {
        var clamped = Math.Clamp(progress, 0f, 1f);
        first = Math.Clamp(clamped / 0.4f, 0f, 1f);
        second = Math.Clamp((clamped - 0.4f) / 0.6f, 0f, 1f);
    }

    /// <summary>绘制勾选框并在被点击时翻转 <paramref name="value"/>；返回这一帧是否被点击。</summary>
    public static bool Draw(string label, ref bool value)
    {
        var style = ImGui.GetStyle();
        var scale = ImGuiHelpers.GlobalScale;
        var side = ImGui.GetFontSize() + style.FramePadding.Y * 2f;
        var min = ImGui.GetCursorScreenPos();
        var id = ImGui.GetID(label);
        var hover = UiAnim.Peek(id);
        var on = UiAnim.Peek(id ^ OnSalt, value ? 1f : 0f);
        var bounce = UiAnim.Bounce(id);
        var disabled = ImGui.GetCurrentContext().DisabledStackSize > 0;

        // 方框比 ImGui 的框略小一圈，四周留 2 像素，看着不那么笨重；点一下整个方框弹一下。
        var inset = MathF.Round(2f * scale - bounce * 2f * scale);
        var boxMin = min + new Vector2(inset, inset);
        var boxMax = min + new Vector2(side - inset, side - inset);
        var radius = BoxRadius * scale;
        var accent = UiColors.ReadableFill(UiColors.Accent() with { W = 1f }, out var ink);
        if (disabled)
            accent = UiColors.Mix(accent, UiColors.IslandLine, 0.55f);
        var off = UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover);
        var drawList = ImGui.GetWindowDrawList();
        var fill = UiColors.Mix(off, UiColors.Mix(accent, UiColors.IslandText, 0.1f * hover), on);
        var line = UiColors.Mix(UiColors.IslandLine, accent, MathF.Max(on, hover * 0.5f));
        drawList.AddRectFilled(boxMin, boxMax, ImGui.GetColorU32(fill), radius);
        drawList.AddRect(boxMin, boxMax, ImGui.GetColorU32(line), radius, ImDrawFlags.None, MathF.Max(1f, scale));

        if (on > 0f)
        {
            CheckStrokes(on, out var first, out var second);
            var center = (boxMin + boxMax) * 0.5f;
            var unit = (boxMax.X - boxMin.X) * 0.5f;
            var a = center + new Vector2(-0.48f, 0.02f) * unit;
            var b = center + new Vector2(-0.12f, 0.38f) * unit;
            var c = center + new Vector2(0.5f, -0.36f) * unit;
            var inkColor = ImGui.GetColorU32(ink);
            var thickness = MathF.Max(1.5f, 1.8f * scale);
            drawList.AddLine(a, Vector2.Lerp(a, b, first), inkColor, thickness);
            if (second > 0f)
                drawList.AddLine(b, Vector2.Lerp(b, c, second), inkColor, thickness);
        }

        bool pressed;
        using (var colors = ImRaii.PushColor(ImGuiCol.FrameBg, Vector4.Zero))
        {
            colors.Push(ImGuiCol.FrameBgHovered, Vector4.Zero);
            colors.Push(ImGuiCol.FrameBgActive, Vector4.Zero);
            colors.Push(ImGuiCol.CheckMark, Vector4.Zero);
            pressed = ImGui.Checkbox(label, ref value);
        }

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Checkbox, label, isChecked: value);

        UiAnim.Toggle(id, ImGui.IsItemHovered());
        UiAnim.Toggle(id ^ OnSalt, value, UiAnim.EnterSeconds);
        if (pressed)
            UiAnim.Kick(id);
        return pressed;
    }
}
