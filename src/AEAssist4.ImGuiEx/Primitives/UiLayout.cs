using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// 排版积木封装（并排、留白、分隔线、子窗口、宽度与禁用/缩进作用域）。
/// </summary>
public static class UiLayout
{
    /// <summary>接在上一项同一行继续绘制后续控件（零闭包分配）。</summary>
    public static void SameLine(float offsetFromStartX = 0f, float spacing = -1f)
        => ImGui.SameLine(offsetFromStartX, spacing);

    /// <summary>接在上一项同一行绘制后续内容。</summary>
    public static void SameLine(Action content)
    {
        ImGui.SameLine();
        content();
    }

    /// <summary>竖直留白（一个空行）。</summary>
    public static void Spacer() => ImGui.Spacing();

    /// <summary>横向分隔线。</summary>
    public static void Divider() => ImGui.Separator();

    /// <summary>占位留白，避免动态行宽导致容器（如浮层窗格）抖动。</summary>
    public static void Placeholder(Vector2 size) => ImGui.Dummy(size);

    /// <summary>带边框子窗口（<c>0</c> 表示沿用该方向剩余空间），仅在展开时执行 <paramref name="content"/>。</summary>
    public static void Child(string id, Vector2 size, Action content)
    {
        using var child = ImRaii.Child(id, size, true, AEAssist4.ImGuiEx.Effects.UiScroll.Flags);
        if (child)
        {
            using var scroll = AEAssist4.ImGuiEx.Effects.UiScroll.Begin();
            content();
        }
    }

    /// <summary>折叠树节点封装（由 <c>ImRaii.TreeNode</c> 保证配对 <c>TreePop</c>）。</summary>
    public static void TreeNode(string label, Action drawContent, ImGuiTreeNodeFlags flags = ImGuiTreeNodeFlags.None)
    {
        using var node = ImRaii.TreeNode(label, flags);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.TreeNode, label, isChecked: (bool)node);
        if (node)
            drawContent();
    }

    /// <summary>纯函数：将控件逻辑宽度按缩放与当前可用宽度钳制，避免窄窗口或高缩放下控件（及可选右侧标签）越界。</summary>
    public static float ComputeClampedItemWidth(
        float logicalWidth,
        float scale,
        float availableWidth,
        float reservedRightWidth = 0f,
        float minLogicalWidth = 48f)
    {
        if (!float.IsFinite(logicalWidth) || logicalWidth <= 0f)
            return logicalWidth;

        var safeScale = float.IsFinite(scale) && scale > 0f ? scale : 1f;
        var desired = logicalWidth * safeScale;
        if (!float.IsFinite(availableWidth) || availableWidth <= 0f)
            return desired;

        var reserved = float.IsFinite(reservedRightWidth) && reservedRightWidth > 0f
            ? reservedRightWidth
            : 0f;
        var minWidth = MathF.Min(availableWidth, MathF.Max(1f, minLogicalWidth * safeScale));
        var budget = MathF.Max(minWidth, availableWidth - reserved);
        return MathF.Min(desired, MathF.Min(availableWidth, budget));
    }

    private static float MeasureLabeledRightReserve(string? label, float extraRightScreen)
    {
        var visible = UiText.VisibleSpan(label);
        var labelReserve = visible.IsEmpty
            ? 0f
            : ImGui.CalcTextSize(visible).X + ImGui.GetStyle().ItemInnerSpacing.X;
        var extra = float.IsFinite(extraRightScreen) && extraRightScreen > 0f ? extraRightScreen : 0f;
        return labelReserve + extra;
    }

    /// <summary>约束下一个控件的逻辑宽度（内部按 <c>GlobalScale</c> 缩放，并限制在当前可用宽度内）。</summary>
    public static void Width(float logicalWidth, Action control)
    {
        ImGui.SetNextItemWidth(ComputeClampedItemWidth(logicalWidth, ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        control();
    }

    /// <summary>约束带右侧标签的下一个控件宽度，为可见标签与可选同行后缀控件预留空间。</summary>
    public static void WidthForLabeled(float logicalWidth, string? label, Action control, float extraRightScreen = 0f)
    {
        var reserved = MeasureLabeledRightReserve(label, extraRightScreen);
        ImGui.SetNextItemWidth(ComputeClampedItemWidth(logicalWidth, ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X, reserved));
        control();
    }

    /// <summary>控件宽度作用域（基于值类型 <c>using</c>，避免每帧闭包分配，并限制在当前可用宽度内）。</summary>
    public static ItemWidthScope WithItemWidth(float logicalWidth)
    {
        ImGui.PushItemWidth(ComputeClampedItemWidth(logicalWidth, ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X));
        return new ItemWidthScope(active: true);
    }

    /// <summary>带右侧标签的控件宽度作用域（零堆分配，为可见标签与可选同行后缀控件预留空间）。</summary>
    public static ItemWidthScope WithLabeledItemWidth(float logicalWidth, string? label, float extraRightScreen = 0f)
    {
        var reserved = MeasureLabeledRightReserve(label, extraRightScreen);
        ImGui.PushItemWidth(ComputeClampedItemWidth(logicalWidth, ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X, reserved));
        return new ItemWidthScope(active: true);
    }

    /// <summary>禁用态作用域（<paramref name="disabled"/> 为 <c>false</c> 时不压栈）。</summary>
    public static DisabledScope Disabled(bool disabled = true)
    {
        if (disabled)
            ImGui.BeginDisabled(true);
        return new DisabledScope(disabled);
    }

    /// <summary>缩进作用域（基于值类型 <c>using</c> 保证早退或异常时恢复缩进）。</summary>
    public static IndentScope Indent(float width = 0f)
    {
        ImGui.Indent(width);
        return new IndentScope(width);
    }

    /// <summary>临时覆盖项间距的作用域。</summary>
    public static StyleVarScope WithItemSpacing(Vector2 spacing)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, spacing);
        return new StyleVarScope(active: true);
    }

    /// <summary>Sets the padding in screen pixels for windows opened in this scope.</summary>
    public static StyleVarScope WithWindowPadding(Vector2 padding)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, padding);
        return new StyleVarScope(active: true);
    }

    /// <summary>
    /// 换页过渡：同一个 <paramref name="id"/> 下 <paramref name="key"/> 变了（切了导航项或页签），
    /// 之后画的内容就淡入并从下方 12 像素滑到位。在页面内容开始之前调用，作用域结束时恢复不透明度。
    /// </summary>
    public static StyleVarScope PageEnter(string id, int key)
    {
        var enter = AEAssist4.ImGuiEx.Effects.UiAnim.EaseOutCubic(AEAssist4.ImGuiEx.Effects.UiAnim.Switch(ImGui.GetID(id), key, 0.24f));
        if (enter < 1f)
        {
            var offset = MathF.Floor((1f - enter) * 12f * Dalamud.Interface.Utility.ImGuiHelpers.GlobalScale);
            if (offset > 0f)
                ImGui.Dummy(new Vector2(0f, offset));
        }
        return WithAlpha(ImGui.GetStyle().Alpha * MathF.Max(0.02f, enter));
    }

    /// <summary>临时覆盖整体不透明度的作用域（面板淡入淡出用；须在打开窗口之前调用才会连窗口底一起淡）。</summary>
    public static StyleVarScope WithAlpha(float alpha)
    {
        var safe = float.IsFinite(alpha) ? Math.Clamp(alpha, 0.01f, 1f) : 1f;
        ImGui.PushStyleVar(ImGuiStyleVar.Alpha, safe);
        return new StyleVarScope(active: true);
    }

    /// <summary><see cref="WithItemSpacing"/> / <see cref="WithAlpha"/> 返回的样式作用域。</summary>
    public readonly struct StyleVarScope : IDisposable
    {
        private readonly bool _active;

        internal StyleVarScope(bool active) => _active = active;

        /// <summary>弹出当前样式变量。</summary>
        public void Dispose()
        {
            if (_active)
                ImGui.PopStyleVar();
        }
    }

    /// <summary><see cref="WithItemWidth"/> 返回的控件宽度作用域。</summary>
    public readonly struct ItemWidthScope : IDisposable
    {
        private readonly bool _active;

        internal ItemWidthScope(bool active) => _active = active;

        /// <summary>弹出当前控件宽度。</summary>
        public void Dispose()
        {
            if (_active)
                ImGui.PopItemWidth();
        }
    }

    /// <summary><see cref="Disabled"/> 返回的禁用态作用域。</summary>
    public readonly struct DisabledScope : IDisposable
    {
        private readonly bool _active;

        internal DisabledScope(bool active) => _active = active;

        /// <summary>退出禁用态作用域。</summary>
        public void Dispose()
        {
            if (_active)
                ImGui.EndDisabled();
        }
    }

    /// <summary><see cref="Indent"/> 返回的缩进作用域。</summary>
    public readonly struct IndentScope : IDisposable
    {
        private readonly float _width;
        private readonly bool _active;

        internal IndentScope(float width)
        {
            _width = width;
            _active = true;
        }

        /// <summary>恢复缩进。</summary>
        public void Dispose()
        {
            if (_active)
                ImGui.Unindent(_width);
        }
    }
}
