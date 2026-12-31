using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 悬停说明，一对一替换 <c>IsItemHovered() + SetTooltip</c> 的组合。
/// </summary>
/// <remarks>
/// 只作用于上一个画出的控件。文本为空时不弹框。
/// 不要把它当作"点击是否落在别处"的判据，那是另一种语义。
/// </remarks>
public static class UiTooltip
{
    /// <summary>上一个控件被悬停时显示说明。<paramref name="text"/> 是显示文本。</summary>
    public static void ForLast(string text) => ForLast(text, allowWhenDisabled: false);

    /// <summary>为不可用的控件解释原因时，可允许在禁用状态下悬停。</summary>
    public static void ForLast(string text, bool allowWhenDisabled)
    {
        var flags = allowWhenDisabled ? ImGuiHoveredFlags.AllowWhenDisabled : ImGuiHoveredFlags.None;
        if (string.IsNullOrEmpty(text) || !ImGui.IsItemHovered(flags))
            return;

        // 提示自己带浮岛主题（不依赖调用它的窗口推没推主题），小圆角、紧凑内边距；刚出现时淡入。
        // 淡入键优先绑定被悬停控件 ID，避免动态文案每秒刷新时反复重启淡入动画。
        var scale = Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale;
        var itemId = ImGuiP.GetItemID();
        var animKey = (itemId != 0 ? itemId : ImGui.GetID(text)) ^ 0x7001F1A5u;
        var shown = AEAssist4.ImGuiEx.Effects.UiAnim.Enter(animKey, AEAssist4.ImGuiEx.Effects.UiAnim.StateSeconds);
        using var theme = AEAssist4.ImGuiEx.Layout.IslandTheme.Push();
        using var style = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, 8f * scale);
        style.Push(ImGuiStyleVar.WindowPadding, new System.Numerics.Vector2(10f * scale, 6f * scale));
        style.Push(ImGuiStyleVar.Alpha, ImGui.GetStyle().Alpha * MathF.Max(0.02f, shown));

        // 使用 ImRaii.Tooltip + TextWrapPos 自动换行，并走 TextUnformatted 避免 % 格式化吞字。
        using var tooltip = ImRaii.Tooltip();
        using var wrap = ImRaii.TextWrapPos(ImGui.GetFontSize() * 28f);
        ImGui.TextUnformatted(text);
    }
}
