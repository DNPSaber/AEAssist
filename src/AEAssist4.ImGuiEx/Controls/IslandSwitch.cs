using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// 浮岛风格的滑动开关（设置抽屉里的布尔项）：34×20 的轨道加一颗 14 的滑块。
/// 开 = 强调色轨道、滑块在右；关 = 灰色轨道、滑块在左——位置与颜色两重区分。翻转时滑块滑过去并略微回弹。
/// </summary>
public static class IslandSwitch
{
    /// <summary>轨道宽（逻辑像素）。</summary>
    public const float Width = 34f;

    /// <summary>轨道高（逻辑像素）。</summary>
    public const float Height = 20f;

    /// <summary>滑块滑动用时（秒）。</summary>
    public const float SlideSeconds = 0.18f;

    private const float KnobDiameter = 14f;
    private const float KnobInset = 3f;

    /// <summary>
    /// 纯函数：翻转后经过 <paramref name="age"/> 秒，滑块左边缘离轨道左边缘多远（逻辑像素）。
    /// 关在 3、开在 17；途中先快后慢，并冲过头一点再弹回。
    /// </summary>
    public static float KnobLeft(bool isOn, float age)
    {
        const float Off = KnobInset;
        const float On = Width - KnobInset - KnobDiameter;
        var to = isOn ? On : Off;
        if (age >= SlideSeconds || age < 0f)
            return to;
        var from = isOn ? Off : On;
        return from + (to - from) * UiFx.EaseOutBack(age / SlideSeconds);
    }

    /// <summary>画开关并返回本帧是否被点击（值由调用方写回）。<paramref name="label"/> 只用于界面自动化识别。</summary>
    public static bool Draw(string id, string label, bool isOn, Vector4 accentColor, bool enabled = true)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(Width * scale, Height * scale);
        using var disabled = UiLayout.Disabled(!enabled);

        var pressed = ImGui.InvisibleButton(id, size) && enabled;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = enabled && ImGui.IsItemHovered();
        var itemId = ImGuiP.GetItemID();
        var flippedAt = UiFx.Toggles.Observe(itemId, isOn, ImGui.GetTime(), ImGui.GetFrameCount());
        var age = flippedAt == ToggleFxTracker.NeverChanged ? float.MaxValue : (float)(ImGui.GetTime() - flippedAt);

        // 轨道与滑块的颜色跟着开合渐变；悬停渐亮；点一下滑块先胀一点再弹回。
        var onT = AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(itemId ^ 0x9E3779B9u, isOn, AEAssist4.ImGuiEx.Effects.UiAnim.StateSeconds);
        var hoverT = AEAssist4.ImGuiEx.Effects.UiAnim.Toggle(itemId, hovered);
        if (pressed)
            AEAssist4.ImGuiEx.Effects.UiAnim.Kick(itemId);
        var bounce = AEAssist4.ImGuiEx.Effects.UiAnim.Bounce(itemId);
        var onTrack = UiColors.ReadableFill(accentColor with { W = 1f }, out var onKnob);
        var track = UiColors.Mix(UiColors.Mix(UiColors.IslandLine, onTrack, onT), UiColors.IslandText, 0.12f * hoverT);
        var knob = UiColors.Mix(UiColors.IslandGrip, onKnob, onT);

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(track), size.Y * 0.5f);
        var radius = KnobDiameter * 0.5f * scale * (1f + 0.18f * bounce);
        var center = new Vector2(min.X + KnobLeft(isOn, age) * scale + KnobDiameter * 0.5f * scale, (min.Y + max.Y) * 0.5f);
        drawList.AddCircleFilled(center, radius, ImGui.GetColorU32(knob), 20);

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Checkbox, UiAutomationProbe.CombineRawId(label, id), isChecked: isOn);
        return pressed;
    }
}
