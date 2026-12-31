using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 分段 pill 页签控件，按 bar id 在静态字典中以索引保持选中态（避免同名标签冲突），无需调用方配对；也可以由调用方自己保管选中项。
/// 选中的高亮块用弹簧在页签之间滑动（有加速、减速和一点回弹），移动中会被拉长。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only bounded LRU cache for selected tab indices.")]
public static class SegmentedTabs
{
    private const int MaxTrackedTabs = 64;
    private const int StackWidthLimit = 16;

    private static readonly Dictionary<string, (int Index, LinkedListNode<string> Node)> Selected = new(StringComparer.Ordinal);
    private static readonly LinkedList<string> Recency = new();
    private static readonly string[] CachedSegIds =
    [
        "##seg-0", "##seg-1", "##seg-2", "##seg-3",
        "##seg-4", "##seg-5", "##seg-6", "##seg-7",
        "##seg-8", "##seg-9", "##seg-10", "##seg-11",
        "##seg-12", "##seg-13", "##seg-14", "##seg-15",
    ];

    /// <summary>当前选中的索引，钳制到 <c>[0, count)</c>。</summary>
    public static int ActiveIndex(string id, int count)
    {
        if (count <= 0)
            return 0;

        if (!Selected.TryGetValue(id, out var entry))
            return 0;
        if (!ReferenceEquals(Recency.First, entry.Node))
        {
            Recency.Remove(entry.Node);
            Recency.AddFirst(entry.Node);
        }
        return entry.Index >= 0 && entry.Index < count ? entry.Index : 0;
    }


    /// <summary>画出分段条并返回选中项的索引。选中项按 <paramref name="id"/> 记在控件内部。</summary>
    public static int Draw(string id, IReadOnlyList<string> labels)
    {
        if (labels.Count == 0)
            return 0;

        var active = ActiveIndex(id, labels.Count);
        var clicked = DrawCore(id, labels, active);
        if (clicked >= 0 && clicked != active)
        {
            active = clicked;
            RecordSelection(id, clicked);
        }

        return active;
    }

    /// <summary>画出分段条，选中项由调用方保管；点了别的页签时改写 <paramref name="active"/> 并返回 true。</summary>
    public static bool Draw(string id, IReadOnlyList<string> labels, ref int active)
        => Draw(id, labels, ref active, tooltips: null);

    /// <summary>画出分段条（可为每枚页签附带悬停说明），选中项由调用方保管；点了别的页签时改写 <paramref name="active"/> 并返回 true。</summary>
    public static bool Draw(string id, IReadOnlyList<string> labels, ref int active, IReadOnlyList<string?>? tooltips)
    {
        if (labels.Count == 0)
            return false;

        active = Math.Clamp(active, 0, labels.Count - 1);
        var clicked = DrawCore(id, labels, active, tooltips);
        if (clicked < 0 || clicked == active)
            return false;
        active = clicked;
        return true;
    }

    /// <summary>
    /// 纯函数：高亮块停在"第 position 个页签"（可以是小数，也可以略微越界）时的左右端，相对分段条左端。
    /// 在两个页签之间时左右端各自插值；越过首尾时按 <paramref name="overshootUnit"/> 往外多走一点（弹簧回弹用）。
    /// </summary>
    public static void HighlightSpan(ReadOnlySpan<float> lefts, ReadOnlySpan<float> widths, float position, float overshootUnit, out float left, out float right)
    {
        var last = widths.Length - 1;
        if (last < 0)
        {
            left = 0f;
            right = 0f;
            return;
        }

        var clamped = Math.Clamp(position, 0f, last);
        var lower = Math.Min((int)MathF.Floor(clamped), last);
        var upper = Math.Min(lower + 1, last);
        var fraction = clamped - lower;
        var overshoot = (position - clamped) * overshootUnit;
        left = lefts[lower] + (lefts[upper] - lefts[lower]) * fraction + overshoot;
        right = lefts[lower] + widths[lower] + (lefts[upper] + widths[upper] - lefts[lower] - widths[lower]) * fraction + overshoot;
    }

    // 先收紧横向留白，仍放不下时按整枚页签换行。测量、命中和绘制共用同一组坐标。
    internal static Vector2 Arrange(Span<float> widths, Span<float> lefts, Span<float> tops,
        float available, float height, float scale)
    {
        var gap = 6f * scale;
        var textWidth = 0f;
        foreach (var width in widths)
            textWidth += width;
        var padding = (available - textWidth - (widths.Length - 1) * gap) / widths.Length;
        padding = padding < 8f * scale ? 24f * scale : MathF.Min(padding, 24f * scale);

        var x = 0f;
        var y = 0f;
        var widest = 0f;
        for (var i = 0; i < widths.Length; i++)
        {
            var width = MathF.Min(available, widths[i] + padding);
            if (x > 0f && x + width > available + 0.01f)
            {
                x = 0f;
                y += height + gap;
            }
            lefts[i] = x;
            tops[i] = y;
            widths[i] = width;
            widest = MathF.Max(widest, x + width);
            x += width + gap;
        }
        return new Vector2(widest, y + height);
    }

    // 画分段条；返回这一帧被点中的页签序号，没有点击返回 -1。
    private static int DrawCore(string id, IReadOnlyList<string> labels, int active, IReadOnlyList<string?>? tooltips = null)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var fontSize = ImGui.GetTextLineHeight();
        // 浮岛页签：每个页签是一块圆角 8 的按钮，间距 6；选中的是强调色实心底 + 深色字，其余是暗底。
        var segPadY = 5f * scale;
        var segRounding = 8f * scale;
        var segHeight = fontSize + segPadY * 2;

        // 小列表（<= 16 个页签）在栈上测量宽度，消除每帧堆数组分配；超出时平滑退回堆分配。
        Span<float> stackWidths = stackalloc float[StackWidthLimit];
        Span<float> stackLefts = stackalloc float[StackWidthLimit];
        Span<float> stackTops = stackalloc float[StackWidthLimit];
        Span<float> stackText = stackalloc float[StackWidthLimit];
        var widths = labels.Count <= StackWidthLimit ? stackWidths[..labels.Count] : new float[labels.Count];
        var lefts = labels.Count <= StackWidthLimit ? stackLefts[..labels.Count] : new float[labels.Count];
        var tops = labels.Count <= StackWidthLimit ? stackTops[..labels.Count] : new float[labels.Count];
        var textWidths = labels.Count <= StackWidthLimit ? stackText[..labels.Count] : new float[labels.Count];
        for (var i = 0; i < labels.Count; i++)
            textWidths[i] = widths[i] = ImGui.CalcTextSize(UiText.VisibleSpan(labels[i])).X;

        var barMin = ImGui.GetCursorScreenPos();
        var availX = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var drawList = ImGui.GetWindowDrawList();
        var barId = ImGui.GetID(id);
        var size = Arrange(widths, lefts, tops, availX, segHeight, scale);

        // 使用 InvisibleButton 做每段命中测试，原生尊重 DisabledStack、ActiveId 与重叠遮挡。
        var hovered = -1;
        var clicked = -1;
        var disabled = ImGui.GetCurrentContext().DisabledStackSize > 0;
        using (Dalamud.Interface.Utility.Raii.ImRaii.PushId(id))
        {
            for (var i = 0; i < labels.Count; i++)
            {
                ImGui.SetCursorScreenPos(barMin + new Vector2(lefts[i], tops[i]));
                bool pressed;
                if (i < CachedSegIds.Length)
                {
                    pressed = ImGui.InvisibleButton(CachedSegIds[i], new Vector2(widths[i], segHeight));
                }
                else
                {
                    ImGui.PushID(i);
                    try
                    {
                        pressed = ImGui.InvisibleButton("##seg", new Vector2(widths[i], segHeight));
                    }
                    finally
                    {
                        ImGui.PopID();
                    }
                }
                if (!disabled && ImGui.IsItemHovered())
                {
                    hovered = i;
                    UiMouse.Hand();
                }
                if (tooltips is not null && i < tooltips.Count)
                {
                    var tip = tooltips[i];
                    if (!string.IsNullOrEmpty(tip))
                        UiTooltip.ForLast(tip);
                }
                if (!disabled && pressed && i != active)
                {
                    clicked = i;
                    active = i;
                }
            }
        }
        ImGui.SetCursorScreenPos(barMin);
        ImGui.Dummy(size);

        // 高亮块用弹簧追向选中的页签：起步加速、到位前减速并略微回弹，隔几个页签跳也是同样的时长。
        // 再让一个更"懒"的影子跟在后面，高亮块横跨两者——移动时被拉长，停下时收回原宽，像一滴被拖着走的水。
        var lead = UiAnim.Spring(barId, active, stiffness: 460f, dampingRatio: 0.88f);
        var trail = UiAnim.Spring(barId ^ 0x5BD1E995u, lead, stiffness: 1200f, dampingRatio: 1.0f);
        // 换行处左右坐标不连续，跨行时直接落在新页签上。
        var activeY = barMin.Y + tops[active];
        if (tops[Math.Clamp((int)MathF.Floor(MathF.Min(lead, trail)), 0, active)] != tops[active]
            || tops[Math.Clamp((int)MathF.Ceiling(MathF.Max(lead, trail)), active, labels.Count - 1)] != tops[active])
            lead = trail = active;
        var overshootUnit = 10f * scale;
        HighlightSpan(lefts, widths, lead, overshootUnit, out var leadLeft, out var leadRight);
        HighlightSpan(lefts, widths, trail, overshootUnit, out var trailLeft, out var trailRight);
        var activeFill = UiColors.ReadableFill(UiColors.Accent(), out var activeInk);

        using (new ClipRectScope(drawList, barMin, barMin + size, true))
        {
            // 先画各页签的暗底（悬停渐亮）。
            for (var i = 0; i < labels.Count; i++)
            {
                var segMin = barMin + new Vector2(lefts[i], tops[i]);
                var hover = UiAnim.Toggle(barId + (uint)i + 1u, i == hovered);
                drawList.AddRectFilled(segMin, segMin + new Vector2(widths[i], segHeight), ImGui.GetColorU32(UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover)), segRounding, ImDrawFlags.None);
            }

            drawList.AddRectFilled(
                new Vector2(MathF.Floor(barMin.X + MathF.Min(leadLeft, trailLeft)), activeY),
                new Vector2(MathF.Ceiling(barMin.X + MathF.Max(leadRight, trailRight)), activeY + segHeight),
                ImGui.GetColorU32(activeFill),
                segRounding,
                ImDrawFlags.None);

            // 再画文字：离高亮块越近，字色越接近"实心底上的字"。
            for (var i = 0; i < labels.Count; i++)
            {
                var segMin = barMin + new Vector2(lefts[i], tops[i]);
                var segMax = segMin + new Vector2(widths[i], segHeight);
                var visible = UiText.VisibleSpan(labels[i]);
                var weight = Math.Clamp(1f - MathF.Abs(lead - i), 0f, 1f);
                var ink = ImGui.GetColorU32(UiColors.Mix(UiColors.IslandText, activeInk, weight));
                var textWidth = textWidths[i];
                if (textWidth <= widths[i])
                    UiFont.Text(drawList, segMin + new Vector2((widths[i] - textWidth) * 0.5f, segPadY), ink, visible);
                else
                {
                    var sizePx = fontSize * widths[i] / textWidth;
                    UiFont.DrawScaled(drawList, segMin + new Vector2(0f, (segHeight - sizePx) * 0.5f), ink, visible, sizePx);
                }

                if (UiAutomationProbe.Enabled)
                    UiAutomationProbe.RecordCustom(UiWidgetRole.Tab, UiAutomationProbe.CombineRawId(visible.ToString(), $"{id}-{i}"), segMin, segMax, hovered: i == hovered, enabled: !disabled, isChecked: i == active);
            }
        }

        return clicked;
    }
    private static void RecordSelection(string id, int index)
    {
        if (Selected.TryGetValue(id, out var entry))
        {
            Selected[id] = (index, entry.Node);
            if (!ReferenceEquals(Recency.First, entry.Node))
            {
                Recency.Remove(entry.Node);
                Recency.AddFirst(entry.Node);
            }
            return;
        }

        LinkedListNode<string> node;
        if (Selected.Count >= MaxTrackedTabs && Recency.Last is { } oldest)
        {
            Recency.RemoveLast();
            Selected.Remove(oldest.Value);
            oldest.Value = id;
            node = oldest;
        }
        else
        {
            node = new LinkedListNode<string>(id);
        }

        Recency.AddFirst(node);
        Selected[id] = (index, node);
    }
}
