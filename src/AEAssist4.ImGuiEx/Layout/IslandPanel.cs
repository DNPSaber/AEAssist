using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 浮岛面板的外观参数（长度都是逻辑像素）。
/// </summary>
/// <param name="BackingAlpha">垫底不透明度（0 = 不画垫底）。</param>
/// <param name="Radius">垫底圆角。</param>
/// <param name="PaddingX">内容到垫底左右边缘的距离。</param>
/// <param name="PaddingY">内容到垫底上下边缘的距离。</param>
/// <param name="ExtraBottom">垫底下边缘额外多留的距离（给伸出格子的角标留位置）。</param>
/// <param name="Outline">解锁态的虚线框颜色；null = 不画。</param>
/// <param name="Border">实线描边颜色；null = 不画。</param>
/// <param name="Shadow">是否在垫底下方画一层柔和投影。</param>
public readonly record struct IslandPanelStyle(
    float BackingAlpha,
    float Radius = 16f,
    float PaddingX = 6f,
    float PaddingY = 6f,
    float ExtraBottom = 0f,
    Vector4? Outline = null,
    Vector4? Border = null,
    bool Shadow = false);

/// <summary>
/// 浮岛风格的浮层面板：窗口本身不画背景、标题和描边，由面板在内容后面垫一块大圆角底。
/// 锁定时只有这块底和内容；解锁时在底外面加一圈缓慢流动的虚线框，整块面板可以直接拖动（<see cref="DragSurface"/>）。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only active panel frame scope and last-bounds snapshot.")]
public static class IslandPanel
{
    /// <summary>解锁虚线框离垫底边缘的距离（逻辑像素）。</summary>
    public const float OutlineOffset = 3f;

    private const float OutlineFlowSpeed = 10f;
    private const float DashLength = 4f;
    private const float DashGap = 3f;

    private const int BackingChannel = 0;
    private const int ContentChannel = 1;
    private const int FxChannel = 2;

    private static bool _open;
    private static bool _ownsLayer;
    private static IslandPanelStyle _style;
    private static ImDrawListPtr _drawList;

    /// <summary>最近一次结束的面板的垫底矩形左上角（屏幕坐标）。</summary>
    public static Vector2 LastBackingMin { get; private set; }

    /// <summary>最近一次结束的面板的垫底矩形右下角（屏幕坐标）。</summary>
    public static Vector2 LastBackingMax { get; private set; }

    /// <summary>最近一次结束的面板的内容矩形左上角（屏幕坐标）。</summary>
    public static Vector2 LastContentMin { get; private set; }

    /// <summary>最近一次结束的面板的内容矩形右下角（屏幕坐标）。</summary>
    public static Vector2 LastContentMax { get; private set; }

    /// <summary>面板窗口须带的标志：不画标题、背景、滚动条，尺寸跟内容走。</summary>
    public const ImGuiWindowFlags WindowFlags =
        ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoCollapse
        | ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoResize
        | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;

    /// <summary>推入面板窗口样式（内边距等于垫底内边距、无描边）；须在打开窗口之前调用。</summary>
    public static WindowStyleScope PushWindowStyle(in IslandPanelStyle panelStyle)
    {
        var scale = ImGuiHelpers.GlobalScale;
        byte count = 0;
        try
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(panelStyle.PaddingX * scale, panelStyle.PaddingY * scale)); count++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0f); count++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(1f, 1f)); count++;
            return new WindowStyleScope(count);
        }
        catch
        {
            if (count > 0)
                ImGui.PopStyleVar(count);
            throw;
        }
    }

    /// <summary>零分配窗口样式作用域。</summary>
    public struct WindowStyleScope : IDisposable
    {
        private byte _count;

        internal WindowStyleScope(byte count) => _count = count;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_count > 0)
            {
                ImGui.PopStyleVar(_count);
                _count = 0;
            }
        }
    }

    /// <summary>纯函数：垫底矩形 = 内容矩形向左右、上下各扩一个内边距，下边缘再多留 <paramref name="extraBottom"/>。</summary>
    public static void ComputeBacking(Vector2 contentMin, Vector2 contentMax, float paddingX, float paddingY, float extraBottom,
        out Vector2 min, out Vector2 max)
    {
        var pad = new Vector2(MathF.Max(0f, paddingX), MathF.Max(0f, paddingY));
        min = contentMin - pad;
        max = contentMax + pad + new Vector2(0f, MathF.Max(0f, extraBottom));
    }

    /// <summary>
    /// 开始面板内容。须在面板窗口内调用；返回值释放时在内容后面画垫底（以及描边、投影、解锁虚线框）。
    /// 范围内的翻转动效自动画在全部内容之上。范围不能嵌套。
    /// </summary>
    public static Scope Begin(in IslandPanelStyle style)
    {
        if (_open)
            throw new InvalidOperationException("IslandPanel.Begin cannot be nested.");

        _drawList = ImGui.GetWindowDrawList();
        _ownsLayer = !UiFx.LayerActive;
        _style = style;
        _open = true;
        var splitEntered = false;
        var layerEntered = false;
        try
        {
            if (_ownsLayer)
            {
                _drawList.ChannelsSplit(3);
                splitEntered = true;
                _drawList.ChannelsSetCurrent(ContentChannel);
                UiFx.EnterLayer(_drawList, FxChannel, ContentChannel);
                layerEntered = true;
            }

            ImGui.BeginGroup();
        }
        catch
        {
            if (layerEntered)
                UiFx.ExitLayer();
            if (splitEntered)
                _drawList.ChannelsMerge();
            _open = false;
            _ownsLayer = false;
            _drawList = default;
            throw;
        }

        return new Scope(active: true);
    }

    /// <summary>
    /// 在刚结束的面板内容上铺一块看不见的拖动区：按住内容里没有按钮的地方拖，就移动整个窗口。
    /// 须紧跟在面板范围结束之后调用；它排在全部控件之后，所以不会抢走按钮的点击。
    /// 返回当前是否正被按住；<paramref name="released"/> 在松手那一帧为 true。
    /// </summary>
    public static bool DragSurface(string id, out bool released)
    {
        var size = LastContentMax - LastContentMin;
        if (size.X <= 0f || size.Y <= 0f)
        {
            released = false;
            return false;
        }

        return DragSurfaceAt(id, LastContentMin, size, out released);
    }

    /// <summary>
    /// 在指定矩形上铺一块看不见的拖动区，按住就移动整个窗口。
    /// 在面板内容<b>之后</b>调用（矩形可取 <see cref="LastBackingMin"/>～<see cref="LastBackingMax"/>，连内边距一起算）：
    /// 它排在全部控件后面，开关、热键照常能点，只有按住空白处才拖。调用后光标回到原处，不影响后面的排版。
    /// </summary>
    public static bool DragSurfaceAt(string id, Vector2 min, Vector2 size, out bool released)
    {
        if (size.X <= 0f || size.Y <= 0f)
        {
            released = false;
            return false;
        }

        var cursor = ImGui.GetCursorScreenPos();
        ImGui.SetCursorScreenPos(min);
        ImGui.InvisibleButton(id, size);
        ImGui.SetCursorScreenPos(cursor);
        var active = ImGui.IsItemActive();
        // 拖动时，或鼠标真的停在这块拖动区上时，换成"移动"光标。IsItemHovered 只看矩形，压在拖动区上面的按钮也会算进来，
        // 所以改问"当前被悬停的控件是不是拖动区自己"：停在按钮上时保持按钮自己的光标。
        if (active || ImGuiP.GetHoveredID() == ImGuiP.GetItemID())
            ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        released = ImGui.IsItemDeactivated();
        if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left, 0f))
            ImGui.SetWindowPos(UiWindow.ClampPositionToViewport(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta, ImGui.GetWindowSize()));

        // 拖动区故意不登记进界面自动化：它盖在全部按钮上，登记了会被当成控件重叠。
        return active;
    }

    /// <summary>打开一个由 <see cref="Popup"/> 绘制的弹出面板；须与 <see cref="Popup"/> 在同一个窗口里调用。</summary>
    public static void OpenPopup(string id) => ImGui.OpenPopup(id);

    /// <summary>
    /// 绘制浮岛风格的弹出面板（不透明底、细描边、圆角 10、内边距 16）；没打开时什么都不做。
    /// <paramref name="position"/> 是面板出现时左上角的屏幕坐标。
    /// </summary>
    public static void Popup(string id, Vector2 position, Action content, float widthLogical = 0f, float paddingLogical = 16f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        ImGui.SetNextWindowPos(position, ImGuiCond.Appearing);
        if (widthLogical > 0f)
            ImGui.SetNextWindowSizeConstraints(new Vector2(widthLogical * scale, 0f), new Vector2(widthLogical * scale, float.MaxValue));
        using var style = ImRaii.PushStyle(ImGuiStyleVar.PopupRounding, 10f * scale);
        style.Push(ImGuiStyleVar.WindowPadding, new Vector2(paddingLogical * scale, paddingLogical * scale));
        style.Push(ImGuiStyleVar.PopupBorderSize, MathF.Max(1f, scale));
        using var color = ImRaii.PushColor(ImGuiCol.PopupBg, UiColors.IslandSurface);
        color.Push(ImGuiCol.Border, UiColors.IslandBorder);
        color.Push(ImGuiCol.Text, UiColors.IslandText);
        color.Push(ImGuiCol.Header, UiColors.IslandTile);
        color.Push(ImGuiCol.HeaderHovered, UiColors.IslandTileHovered);
        color.Push(ImGuiCol.HeaderActive, UiColors.IslandChipOffHovered);
        if (!ImGui.BeginPopup(id))
            return;

        try
        {
            if (UiAutomationProbe.Enabled)
            {
                var pos = ImGui.GetWindowPos();
                UiAutomationProbe.RecordCustom(UiWidgetRole.ContextMenu, id, pos, pos + ImGui.GetWindowSize(), isChecked: true);
            }

            content();
        }
        finally
        {
            ImGui.EndPopup();
        }
    }

    private static void EndCore()
    {
        if (!_open)
            return;
        _open = false;

        var drawList = _drawList;
        var ownsLayer = _ownsLayer;
        _ownsLayer = false;

        try
        {
            ImGui.EndGroup();
            var scale = ImGuiHelpers.GlobalScale;
            var contentMin = ImGui.GetItemRectMin();
            var contentMax = ImGui.GetItemRectMax();
            ComputeBacking(contentMin, contentMax, _style.PaddingX * scale, _style.PaddingY * scale, _style.ExtraBottom * scale,
                out var min, out var max);
            LastBackingMin = min;
            LastBackingMax = max;
            LastContentMin = contentMin;
            LastContentMax = contentMax;

            if (_style.ExtraBottom > 0f)
            {
                // 把多留的那段高度算进窗口内容，窗口才会跟着垫底一起变高。
                ImGui.SetCursorScreenPos(new Vector2(contentMin.X, MathF.Max(contentMax.Y, contentMax.Y + _style.ExtraBottom * scale - 1f)));
                ImGui.Dummy(new Vector2(1f, 1f));
            }

            if (ownsLayer)
                drawList.ChannelsSetCurrent(BackingChannel);

            // 垫底、投影与虚线框都贴着或越过窗口边缘，放开裁剪再画；仍在窗口自己的绘制列表里，层级跟着窗口。
            drawList.PushClipRectFullScreen();
            try
            {
                var radius = _style.Radius * scale;
                var alpha = Math.Clamp(_style.BackingAlpha, 0f, 1f);
                if (_style.Shadow && alpha > 0f)
                    DrawShadow(drawList, min, max, radius, scale, alpha);
                if (alpha > 0f)
                {
                    // 低透明度（<0.10）几乎全透明，跳过全屏模糊回调避免浪费 GPU Pass。
                    if (alpha >= 0.10f)
                        UiGlass.BlurBehind(drawList, min, max, radius, prepend: false);
                    drawList.AddRectFilled(min, max, ImGui.GetColorU32(UiColors.IslandSurface with { W = alpha }), radius);
                    UiGlass.HoverGlow(drawList, min, max, radius);
                }
                if (_style.Border is { } border)
                    drawList.AddRect(min, max, ImGui.GetColorU32(border), radius, ImDrawFlags.None, MathF.Max(1f, scale));

                if (_style.Outline is { } outline)
                {
                    var offset = new Vector2(OutlineOffset * scale);
                    UiFx.AddDashedRoundedRect(
                        drawList,
                        min - offset,
                        max + offset,
                        radius + OutlineOffset * scale,
                        ImGui.GetColorU32(outline),
                        DashLength * scale,
                        DashGap * scale,
                        MathF.Max(1f, scale),
                        // 虚线沿着框缓慢流动：一眼看出这块正处在"可以拖"的编辑状态。
                        (float)(ImGui.GetTime() * OutlineFlowSpeed % (DashLength + DashGap)) * scale);
                }
            }
            finally
            {
                drawList.PopClipRect();
            }
        }
        finally
        {
            if (ownsLayer)
            {
                try
                {
                    drawList.ChannelsSetCurrent(ContentChannel);
                }
                finally
                {
                    UiFx.ExitLayer();
                    drawList.ChannelsMerge();
                }
            }
        }
    }

    // 没有模糊可用：用几层逐渐变大、变淡的圆角矩形叠出柔和的投影，一共 4 个矩形；随背景不透明度同步淡出。
    private static void DrawShadow(ImDrawListPtr drawList, Vector2 min, Vector2 max, float radius, float scale, float alpha)
    {
        var drop = new Vector2(0f, 6f * scale);
        for (var layer = 4; layer >= 1; layer--)
        {
            var grow = layer * 4f * scale;
            var spread = new Vector2(grow, grow);
            var color = ImGui.GetColorU32(new Vector4(0f, 0f, 0f, (0.11f - layer * 0.02f) * alpha));
            drawList.AddRectFilled(min - spread + drop, max + spread + drop, color, radius + grow);
        }
    }

    /// <summary><see cref="Begin"/> 返回的作用域；释放时画垫底并合并绘制层。</summary>
    public readonly struct Scope : IDisposable
    {
        private readonly bool _active;

        internal Scope(bool active) => _active = active;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_active)
                EndCore();
        }
    }
}