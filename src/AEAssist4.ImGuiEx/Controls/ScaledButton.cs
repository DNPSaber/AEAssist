using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>
/// DPI 安全的 Button 封装。自动将逻辑像素乘以 GlobalScale。
/// 排版和文字仍由 ImGui 的按钮负责，底色由这里自己画：悬停、按下都是渐变，点一下会先缩一点再弹回来。
/// </summary>
public static class ScaledButton
{
    private const uint PressSalt = 0x2545F491u;

    /// <summary>绘制按 <c>GlobalScale</c> 缩放逻辑宽高的按钮（0 表示自适应）。</summary>
    public static bool Draw(string label, float widthLogical = 0, float heightLogical = 0)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(
            widthLogical > 0 ? widthLogical * scale : 0,
            heightLogical > 0 ? heightLogical * scale : 0);
        var clicked = DrawCore(label, size, small: false);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, label);
        return clicked;
    }

    /// <summary>绘制紧凑型小按钮（封装 ImGui.SmallButton）。</summary>
    public static bool Small(string label)
    {
        var clicked = DrawCore(label, Vector2.Zero, small: true);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, label);
        return clicked;
    }

    /// <summary>画一个指定屏幕尺寸的按钮（尺寸已含缩放；0 表示自适应），带同样的过渡与回弹。</summary>
    public static bool DrawSized(string label, Vector2 size)
    {
        var clicked = DrawCore(label, size, small: false);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, label);
        return clicked;
    }

    // 先按 ImGui 自己的规则算出按钮矩形并画底（用上一帧的悬停 / 按下进度），再让 ImGui 用透明底画按钮本体与文字，
    // 最后用这一帧的真实状态推进进度。晚一帧肉眼看不出来。
    private static bool DrawCore(string label, Vector2 size, bool small)
    {
        var style = ImGui.GetStyle();
        var scale = ImGuiHelpers.GlobalScale;
        var textSize = ImGui.CalcTextSize(label, true);
        var min = ImGui.GetCursorScreenPos();
        Vector2 itemSize;
        if (small)
        {
            // 小按钮没有上下内边距，并且跟着当前行的文字基线下移。
            min.Y += ImGuiP.GetCurrentWindow().DC.CurrLineTextBaseOffset;
            itemSize = new Vector2(textSize.X + style.FramePadding.X * 2f, textSize.Y);
        }
        else
        {
            var resolvedWidth = size.X > 0f
                ? size.X
                : size.X < 0f
                    ? MathF.Max(1f, ImGui.GetContentRegionAvail().X + size.X)
                    : textSize.X + style.FramePadding.X * 2f;
            itemSize = new Vector2(
                resolvedWidth,
                size.Y > 0f ? size.Y : textSize.Y + style.FramePadding.Y * 2f);
        }

        var id = ImGui.GetID(label);
        var hover = UiAnim.Peek(id);
        var press = UiAnim.Peek(id ^ PressSalt);
        var squash = MathF.Round((UiAnim.Bounce(id) * 2.5f - press) * scale);
        var styleColors = style.Colors;
        var fill = UiColors.Mix(
            UiColors.Mix(styleColors[(int)ImGuiCol.Button], styleColors[(int)ImGuiCol.ButtonHovered], hover),
            styleColors[(int)ImGuiCol.ButtonActive],
            press);
        ImGui.GetWindowDrawList().AddRectFilled(
            min - new Vector2(squash, squash),
            min + itemSize + new Vector2(squash, squash),
            ImGui.GetColorU32(fill),
            small ? MathF.Min(style.FrameRounding, itemSize.Y * 0.35f) : style.FrameRounding);

        bool clicked;
        using (var colors = ImRaii.PushColor(ImGuiCol.Button, Vector4.Zero))
        {
            colors.Push(ImGuiCol.ButtonHovered, Vector4.Zero);
            colors.Push(ImGuiCol.ButtonActive, Vector4.Zero);
            clicked = small ? ImGui.SmallButton(label) : ImGui.Button(label, size);
        }

        UiAnim.Toggle(id, ImGui.IsItemHovered());
        UiAnim.Toggle(id ^ PressSalt, ImGui.IsItemActive(), 0.06f);
        if (clicked)
            UiAnim.Kick(id);
        return clicked;
    }
}