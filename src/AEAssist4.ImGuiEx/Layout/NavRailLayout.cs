using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>左侧导航栏条目定义。</summary>
public readonly record struct NavRailItem(
    // 条目稳定键。
    string Key,
    // 已本地化的显示文本。
    string Label,
    // 可选尾部角标文本（如弹出状态提示）。
    string? Badge = null);

/// <summary>
/// 左侧导航栏 + 右侧内容区双栏布局容器，左右分别以 <c>ImRaii.Child</c> 隔离滚动与裁切。
/// 浮岛风格：两栏都不画边框，中间只有一条细竖线；导航条目是圆角行，选中的是亮底 + 左侧强调色竖条 + 粗体字。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only fixed-capacity active indicator bar cache.")]
public static class NavRailLayout
{
    /// <summary>两栏之间的间距（逻辑像素），竖线画在正中。</summary>
    public const float PaneGap = 16f;

    private const float ItemPadX = 12f;
    private const float ItemPadY = 7f;
    private const float ItemRadius = 8f;
    private const float ItemBarWidth = 3f;
    private const float ItemBarInset = 7f;
    private const float ItemIconSize = 14f;
    private const float ItemIconGap = 8f;
    private const int BarCacheCapacity = 64;

    private static bool _barPending;
    private static uint _barWindow;
    private static float _barMinX;
    private static float _barTop;
    private static float _barHeight;

    private static readonly BarSlot[] BarSlots = new BarSlot[BarCacheCapacity];

    /// <summary>
    /// 画出本栏的选中竖条：用弹簧从上一个选中项滑到当前项（有加速、减速和一点回弹）。在一栏条目全部画完之后调用一次；
    /// <see cref="Draw"/> 与 <see cref="DrawNavigation"/> 已经内置，自己逐个调 <see cref="Item"/> 的地方要在最后补一句。
    /// </summary>
    public static void FlushBar()
    {
        var window = ImGuiP.GetCurrentWindow();
        var id = window.ID;
        var frame = ImGui.GetFrameCount();
        var scale = ImGuiHelpers.GlobalScale;
        // 位置按"相对本栏顶部"记，窗口拖动或滚动时竖条跟着条目走。
        var origin = ImGui.GetWindowPos().Y - ImGui.GetScrollY();
        if (_barPending && id == _barWindow)
            StoreBar(id, new BarState(_barMinX - ImGui.GetWindowPos().X, _barTop - origin, _barHeight), frame, pending: true);
        _barPending = false;
        // 点了排在前面的条目时允许断 1 帧复用上次记录位置保持弹簧连续；若连续 2 帧以上无任何条目选中（如切到非列表页），则清除残影。
        if (!TryGetBar(id, frame, out var bar))
            return;
        var barY = origin + UiAnim.Spring(id ^ 0x4E617642u, bar.Top);
        var inset = ItemBarInset * scale;
        var x = ImGui.GetWindowPos().X + bar.OffsetX;
        ImGui.GetWindowDrawList().AddRectFilled(
            new Vector2(x, MathF.Floor(barY + inset)),
            new Vector2(x + ItemBarWidth * scale, MathF.Floor(barY + bar.Height - inset)),
            ImGui.GetColorU32(UiColors.Accent()),
            ItemBarWidth * scale * 0.5f);
    }

    private readonly record struct BarState(float OffsetX, float Top, float Height);

    private struct BarSlot
    {
        public bool Used;
        public uint Id;
        public int LastAccessFrame;
        public int LastPendingFrame;
        public BarState State;
    }

    private static bool TryGetBar(uint id, int frame, out BarState state)
    {
        for (var i = 0; i < BarSlots.Length; i++)
        {
            ref var slot = ref BarSlots[i];
            if (slot.Used && slot.Id == id)
            {
                if (frame - slot.LastPendingFrame > 1)
                {
                    slot.Used = false;
                    state = default;
                    return false;
                }

                slot.LastAccessFrame = frame;
                state = slot.State;
                return true;
            }
        }

        state = default;
        return false;
    }

    private static void StoreBar(uint id, BarState state, int frame, bool pending)
    {
        var victim = 0;
        for (var i = 0; i < BarSlots.Length; i++)
        {
            ref var slot = ref BarSlots[i];
            if (slot.Used && slot.Id == id)
            {
                slot.State = state;
                slot.LastAccessFrame = frame;
                if (pending)
                    slot.LastPendingFrame = frame;
                return;
            }

            if (!slot.Used)
            {
                victim = i;
                break;
            }

            if (BarSlots[victim].Used && (uint)(frame - slot.LastAccessFrame) > (uint)(frame - BarSlots[victim].LastAccessFrame))
                victim = i;
        }

        ref var target = ref BarSlots[victim];
        target.Used = true;
        target.Id = id;
        target.LastAccessFrame = frame;
        target.LastPendingFrame = pending ? frame : frame - 2;
        target.State = state;
    }

    private static void ClearBar(uint id)
    {
        for (var i = 0; i < BarSlots.Length; i++)
        {
            if (BarSlots[i].Used && BarSlots[i].Id == id)
            {
                BarSlots[i].Used = false;
                return;
            }
        }
    }

    /// <summary>绘制左导航栏的分组小标题（使用小字弱化色与顶部留白）。</summary>
    public static void SectionHeader(string label, float topGapLogical = 10f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        if (topGapLogical > 0f)
            UiLayout.Placeholder(new Vector2(1f, topGapLogical * scale));

        var pos = ImGui.GetCursorScreenPos();
        var fontSize = UiFont.CaptionSize;
        var drawList = ImGui.GetWindowDrawList();
        UiFont.DrawScaled(drawList, new Vector2(pos.X + ItemPadX * scale, pos.Y), ImGui.GetColorU32(UiColors.IslandGrip with { W = 0.72f }), label, fontSize);
        ImGui.Dummy(new Vector2(MathF.Max(1f, ImGui.GetContentRegionAvail().X), fontSize + 3f * scale));
    }

    /// <summary>返回单条导航项的屏幕高度，供固定底部排版计算留白。</summary>
    public static float ItemHeight(string label)
        => ImGui.CalcTextSize(UiText.VisibleSpan(label)).Y + ItemPadY * 2f * ImGuiHelpers.GlobalScale;

    /// <summary>
    /// 画一个导航条目并返回是否被点击。悬停与选中都匀速过渡；<paramref name="badge"/> 是可选的尾部弱化角标。
    /// <paramref name="role"/> 是登记给界面自动化的角色（主窗口的模块列表沿用 <see cref="UiWidgetRole.Selectable"/>）。
    /// </summary>
    public static bool Item(string id, string label, bool active, string? badge = null, UiWidgetRole role = UiWidgetRole.NavItem)
        => DrawItemCore(id, label, active, badge, role, probeKeySuffix: null, icon: null, statusDot: null);

    /// <summary>
    /// 画一个带左侧矢量图标与可选右侧状态点的导航条目并返回是否被点击。
    /// </summary>
    public static bool Item(string id, string label, bool active, AEAssist4.ImGuiEx.Controls.IslandGlyph? icon,
        Vector4? statusDot = null, string? badge = null, UiWidgetRole role = UiWidgetRole.NavItem)
        => DrawItemCore(id, label, active, badge, role, probeKeySuffix: null, icon, statusDot);

    private static bool DrawItemCore(
        string id,
        string label,
        bool active,
        string? badge,
        UiWidgetRole role,
        string? probeKeySuffix,
        AEAssist4.ImGuiEx.Controls.IslandGlyph? icon,
        Vector4? statusDot)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var visible = UiText.VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var size = new Vector2(MathF.Max(1f, ImGui.GetContentRegionAvail().X), textSize.Y + ItemPadY * 2f * scale);
        var pressed = ImGui.InvisibleButton(id, size);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var itemId = ImGui.GetID(id);
        var itemHovered = ImGui.IsItemHovered();
        if (itemHovered)
            UiMouse.Hand();
        var hover = UiAnim.Toggle(itemId, itemHovered);
        var on = UiAnim.Toggle(itemId ^ 0x9E3779B9u, active, UiAnim.StateSeconds);
        var drawList = ImGui.GetWindowDrawList();

        var fillAlpha = MathF.Max(on, hover * 0.6f);
        if (fillAlpha > 0f)
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.IslandTile with { W = fillAlpha }), ItemRadius * scale);
        if (active)
        {
            // 左侧强调色竖条整栏共用一根。这里只记下选中项的位置，等整栏条目都画完再画（见 FlushBar）。
            _barPending = true;
            _barWindow = ImGuiP.GetCurrentWindow().ID;
            _barMinX = min.X;
            _barTop = min.Y;
            _barHeight = max.Y - min.Y;
        }

        var inkVec = UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, MathF.Max(on, hover));
        var ink = ImGui.GetColorU32(inkVec);
        var padX = ItemPadX * scale;
        var textOffsetX = padX;
        if (icon is { } glyph)
        {
            var iconColor = ImGui.GetColorU32(active ? UiColors.Accent() : inkVec);
            var iconCenter = new Vector2(min.X + textOffsetX + ItemIconSize * 0.5f * scale, (min.Y + max.Y) * 0.5f);
            AEAssist4.ImGuiEx.Controls.IslandButton.DrawGlyphIcon(drawList, iconCenter, ItemIconSize * scale, glyph, iconColor);
            textOffsetX += (ItemIconSize + ItemIconGap) * scale;
        }

        var textPos = new Vector2(MathF.Floor(min.X + textOffsetX), MathF.Floor(min.Y + ItemPadY * scale));
        var tailX = max.X - padX;
        if (statusDot is { } dotColor)
        {
            var dotRadius = 3f * scale;
            drawList.AddCircleFilled(new Vector2(tailX - dotRadius, (min.Y + max.Y) * 0.5f), dotRadius, ImGui.GetColorU32(dotColor), 12);
            tailX -= dotRadius * 2f + 6f * scale;
        }

        var hasBadge = !string.IsNullOrEmpty(badge);
        var visibleBadge = hasBadge ? UiText.VisibleSpan(badge) : ReadOnlySpan<char>.Empty;
        var badgeSize = hasBadge ? ImGui.CalcTextSize(visibleBadge) : Vector2.Zero;
        var labelRight = hasBadge
            ? MathF.Max(min.X + textOffsetX + 1f, tailX - badgeSize.X - 6f * scale)
            : (statusDot.HasValue ? MathF.Max(min.X + textOffsetX + 1f, tailX) : max.X);

        using (new ClipRectScope(drawList, min, new Vector2(labelRight, max.Y), true))
        {
            UiFont.Text(drawList, textPos, ink, visible);
        }

        if (hasBadge)
        {
            using (new ClipRectScope(drawList, min, max, true))
            {
                UiFont.Text(
                    drawList,
                    new Vector2(MathF.Floor(tailX - badgeSize.X), textPos.Y),
                    ImGui.GetColorU32(UiColors.IslandGrip),
                    visibleBadge);
            }
        }

        if (UiAutomationProbe.Enabled)
        {
            var probeRaw = probeKeySuffix is not null ? $"{label}##nav-{probeKeySuffix}" : UiAutomationProbe.CombineRawId(label, id);
            UiAutomationProbe.RecordLastItem(role, probeRaw, isChecked: active);
        }

        return pressed;
    }

    /// <summary>
    /// 纯函数计算左右两栏宽度（保证内容区不低于 <paramref name="minContentWidth"/>，默认最小导航栏宽 80）。
    /// </summary>
    public static (float RailWidth, float ContentWidth) ComputePaneWidths(
        float availableWidth,
        float railWidth,
        float minContentWidth = 220f,
        float spacing = 8f)
        => ComputePaneWidths(availableWidth, railWidth, minContentWidth, spacing, minRailWidth: 80f);

    /// <summary>
    /// 纯函数计算左右两栏宽度（支持按 DPI 缩放后的 <paramref name="minRailWidth"/>）。
    /// </summary>
    public static (float RailWidth, float ContentWidth) ComputePaneWidths(
        float availableWidth,
        float railWidth,
        float minContentWidth,
        float spacing,
        float minRailWidth)
    {
        var safeAvail = MathF.Max(1f, availableWidth);
        var safeSpacing = MathF.Max(0f, spacing);
        var safeMinRail = MathF.Max(1f, minRailWidth);
        var maxRail = MathF.Max(safeMinRail, safeAvail - MathF.Max(0f, minContentWidth) - safeSpacing);
        var actualRail = Math.Clamp(railWidth, safeMinRail, maxRail);
        var actualContent = MathF.Max(1f, safeAvail - actualRail - safeSpacing);
        return (actualRail, actualContent);
    }

    /// <summary>将选中索引钳制到合法区间 <c>[0, itemCount)</c>。</summary>
    public static int ClampSelectedIndex(int selectedIndex, int itemCount)
    {
        if (itemCount <= 0)
            return 0;
        return Math.Clamp(selectedIndex, 0, itemCount - 1);
    }

    /// <summary>绘制左导航 + 右内容双栏布局。</summary>
    public static void Draw(string id, float railLogicalWidth, Action drawRail, Action drawContent)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var avail = ImGui.GetContentRegionAvail();
        var spacing = PaneGap * scale;
        var (railW, contentW) = ComputePaneWidths(avail.X, railLogicalWidth * scale, 200f * scale, spacing, 80f * scale);
        var height = MathF.Max(1f, avail.Y);

        using var scopeId = ImRaii.PushId(id);

        // 条目之间只留 2 像素，导航才像一组；内容区恢复主题默认间距。
        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(8f * scale, 2f * scale)))
        using (var railChild = ImRaii.Child("##nav-rail", new Vector2(railW, height), false, UiScroll.Flags))
        {
            if (railChild)
            {
                using var railScroll = UiScroll.Begin();
                drawRail();
                FlushBar();
            }
        }

        DrawPaneDivider(spacing, height, scale);

        using var contentChild = ImRaii.Child("##nav-content", new Vector2(contentW, height), false, UiScroll.Flags);
        if (contentChild)
        {
            using var contentScroll = UiScroll.Begin();
            drawContent();
        }
    }

    /// <summary>使用标准条目集合绘制左导航栏并渲染选中项内容（零每帧闭包与字符串分配）。</summary>
    public static void DrawNavigation(
        string id,
        IReadOnlyList<NavRailItem> items,
        ref int selectedIndex,
        float railLogicalWidth,
        Action<int> drawContent)
    {
        var updatedIndex = ClampSelectedIndex(selectedIndex, items.Count);
        var scale = ImGuiHelpers.GlobalScale;
        var avail = ImGui.GetContentRegionAvail();
        var spacing = PaneGap * scale;
        var (railW, contentW) = ComputePaneWidths(avail.X, railLogicalWidth * scale, 200f * scale, spacing, 80f * scale);
        var height = MathF.Max(1f, avail.Y);

        using var scopeId = ImRaii.PushId(id);

        using (ImRaii.PushStyle(ImGuiStyleVar.ItemSpacing, new Vector2(8f * scale, 2f * scale)))
        using (var railChild = ImRaii.Child("##nav-rail", new Vector2(railW, height), false, UiScroll.Flags))
        {
            if (railChild)
            {
                using var railScroll = UiScroll.Begin();
                if (items.Count == 0)
                    ClearBar(ImGuiP.GetCurrentWindow().ID);
                for (var i = 0; i < items.Count; i++)
                {
                    var item = items[i];
                    var active = i == updatedIndex;
                    using var itemScope = ImRaii.PushId(item.Key);
                    if (DrawItemCore("##nav", item.Label, active, item.Badge, UiWidgetRole.NavItem, item.Key, icon: null, statusDot: null))
                        updatedIndex = i;
                }

                FlushBar();
            }
        }

        DrawPaneDivider(spacing, height, scale);

        using (var contentChild = ImRaii.Child("##nav-content", new Vector2(contentW, height), false, UiScroll.Flags))
        {
            if (contentChild)
            {
                if (items.Count > 0)
                {
                    using var contentScroll = UiScroll.Begin();
                    using var page = UiLayout.PageEnter("##nav-page", updatedIndex);
                    drawContent(updatedIndex);
                }
            }
        }

        selectedIndex = updatedIndex;
    }

    private static void DrawPaneDivider(float spacing, float height, float scale)
    {
        var railMax = ImGui.GetItemRectMax();
        var dividerX = MathF.Floor(railMax.X + spacing * 0.5f);
        ImGui.GetWindowDrawList().AddLine(
            new Vector2(dividerX, railMax.Y - height),
            new Vector2(dividerX, railMax.Y),
            ImGui.GetColorU32(UiColors.IslandBorder),
            MathF.Max(1f, scale));
        ImGui.SameLine(0f, spacing);
    }
}
