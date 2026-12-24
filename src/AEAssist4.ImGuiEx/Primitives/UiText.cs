using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 静态文本封装，底层使用 <c>TextUnformatted</c> 避免文案中的 <c>%</c> 被当作 printf 格式符解析。
/// 参数须由调用点先经 <c>App.Loc(...)</c> 翻译。
/// </summary>
public static class UiText
{
    /// <summary>一行文本。</summary>
    public static void Label(string text)
    {
        ImGui.TextUnformatted(text);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, text, valueText: text, stripId: false);
    }

    /// <summary>一行自动换行到可用宽度的文本。</summary>
    public static void Wrapped(string text)
    {
        // 用 TextWrapPos(0) + TextUnformatted 替代 TextWrapped，避免 % 格式符解析。
        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextUnformatted(text);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, text, valueText: text, stripId: false);
    }

    /// <summary>次要/禁用样式的文本。颜色取主题的 <c>ImGuiCol.TextDisabled</c>，不写死灰度。</summary>
    public static void Disabled(string text)
    {
        // 从当前主题读取禁用文本色，随皮肤切换同步变化。
        var disabled = ImGui.GetStyle().Colors[(int)ImGuiCol.TextDisabled];
        using var color = ImRaii.PushColor(ImGuiCol.Text, disabled);
        ImGui.TextUnformatted(text);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, text, valueText: text, enabled: false, stripId: false);
    }

    /// <summary>返回剥离 <c>##</c>/<c>###</c> 控件标识后缀后的可见字符切片（零堆分配）。</summary>
    public static ReadOnlySpan<char> VisibleSpan(string? label)
    {
        if (string.IsNullOrEmpty(label))
            return ReadOnlySpan<char>.Empty;
        var span = label.AsSpan();
        var sep = span.IndexOf("##");
        return sep >= 0 ? span[..sep] : span;
    }

    /// <summary>列表条目：一个圆点 + 自动折行并对齐缩进的文本。</summary>
    public static void Bullet(string text)
    {
        // 圆点自己画在固定宽度的缩进里，文字通过 Indent 作用域从缩进之后开始，折行后续行同样保持缩进。
        // 不用 ImGui.Bullet：它把圆点画在"控件内边距 + 半个字宽"处，内边距一大圆点就压到第一个字上。
        var lineHeight = ImGui.GetTextLineHeight();
        var start = ImGui.GetCursorScreenPos();
        var indent = MathF.Floor(lineHeight * 0.95f);
        ImGui.GetWindowDrawList().AddCircleFilled(
            new Vector2(MathF.Floor(start.X + indent * 0.42f) + 0.5f, MathF.Floor(start.Y + lineHeight * 0.5f) + 0.5f),
            MathF.Max(1.5f, lineHeight * 0.11f),
            ImGui.GetColorU32(ImGuiCol.TextDisabled),
            12);
        using var indentScope = UiLayout.Indent(indent);
        using var wrap = ImRaii.TextWrapPos(0f);
        ImGui.TextUnformatted(text);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Text, text, valueText: text, stripId: false);
    }

    /// <summary>纯函数：将超长路径或字符串按最大字符数中间省略为 <c>开头…结尾</c>。</summary>
    public static string MiddleEllipsis(string text, int maxChars)
    {
        if (string.IsNullOrEmpty(text) || maxChars <= 4 || text.Length <= maxChars)
            return text ?? string.Empty;

        var keep = maxChars - 1;
        var head = Math.Max(2, keep / 3);
        var tail = Math.Max(2, keep - head);
        return string.Concat(text.AsSpan(0, head), "\u2026", text.AsSpan(text.Length - tail));
    }

    /// <summary>单行弱化路径文本：超出可用宽度时自动中间省略，悬停提示完整路径。</summary>
    public static void EllipsisPath(string path, float maxLogicalWidth = 0f)
    {
        if (string.IsNullOrEmpty(path))
            return;

        var maxWidth = maxLogicalWidth > 0f
            ? maxLogicalWidth * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale
            : MathF.Max(40f, ImGui.GetContentRegionAvail().X);
        var display = path;
        if (ImGui.CalcTextSize(path).X > maxWidth)
        {
            var avgCharW = MathF.Max(4f, ImGui.CalcTextSize(path).X / Math.Max(1, path.Length));
            var maxChars = Math.Clamp((int)MathF.Floor(maxWidth / avgCharW) - 1, 8, path.Length);
            display = MiddleEllipsis(path, maxChars);
        }

        Disabled(display);
        if (!string.Equals(display, path, StringComparison.Ordinal))
            UiTooltip.ForLast(path);
    }
}
