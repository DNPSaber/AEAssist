using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 自己管开合的浮出面板：一扇普通窗口，不是 ImGui 弹出层。
/// 弹出层在别的窗口抢到焦点时会被 ImGui 自动关掉——面板里"显示某个浮层"的按钮一点，新窗口出现，面板自己就没了。
/// 这里改成：在面板里怎么点都不会关；点到面板和锚点（唤出它的那块控件）之外的任何地方、按 Esc、或再点一次唤出按钮才收起。
/// 面板贴着锚点展开：下方放得下就往下，放不下而上方更宽敞就往上；开合带淡入淡出，并从锚点一侧带一点回弹地滑到位。
/// </summary>
public sealed class IslandFlyout
{
    /// <summary>展开时滑过的距离（逻辑像素）。</summary>
    public const float SlideLogical = 10f;

    private readonly string _windowId;
    private float _progress;
    private float _lastHeight;
    private int _openedFrame = -1;

    /// <summary>创建一扇浮出面板；<paramref name="windowId"/> 是它的 ImGui 窗口标识。</summary>
    public IslandFlyout(string windowId)
    {
        _windowId = windowId;
    }

    /// <summary>面板是否处于展开状态（收起动画播放期间已经是 false）。</summary>
    public bool IsOpen { get; private set; }

    /// <summary>开合进度：0 完全收起，1 完全展开。唤出按钮上的箭头跟着它转。</summary>
    public float Progress => _progress;

    /// <summary>展开。</summary>
    public void Open()
    {
        if (IsOpen)
            return;
        IsOpen = true;
        _openedFrame = ImGui.GetFrameCount();
    }

    /// <summary>收起（播放收起动画）。</summary>
    public void Close() => IsOpen = false;

    /// <summary>展开 / 收起切换。</summary>
    public void Toggle()
    {
        if (IsOpen)
            Close();
        else
            Open();
    }

    /// <summary>立刻收起，不播动画（宿主把唤出它的控件藏起来时用）。</summary>
    public void Reset()
    {
        IsOpen = false;
        _progress = 0f;
    }

    /// <summary>
    /// 纯函数：开合进度为 <paramref name="progress"/> 时面板相对落点的位移（像素）。
    /// 往下展开时从上方（靠锚点一侧）滑下来，所以是负数回到 0；中途会略微冲过落点再弹回（回弹）。
    /// </summary>
    public static float SlideOffset(float progress, float slidePixels)
        => -(1f - UiAnim.EaseOutBack(progress, 1.6f)) * slidePixels;

    /// <summary>
    /// 纯函数：面板该往哪边展开，以及展开后的上边缘 Y。
    /// 锚点下方放得下就往下；放不下、而上方比下方宽敞，才往上。两边都放不下时选宽敞的一边并贴着视口边缘。
    /// </summary>
    public static float PlaceY(float anchorTop, float anchorBottom, float height, float viewTop, float viewBottom, float gap, float margin, out bool upward)
    {
        var roomBelow = viewBottom - margin - (anchorBottom + gap);
        var roomAbove = anchorTop - gap - (viewTop + margin);
        upward = height > roomBelow && roomAbove > roomBelow;
        var y = upward ? anchorTop - gap - height : anchorBottom + gap;
        var lowest = MathF.Max(viewTop + margin, viewBottom - margin - height);
        return Math.Clamp(y, viewTop + margin, lowest);
    }

    /// <summary>
    /// 纯函数：这一下点击该不该把面板收起。点在面板自己或锚点上不收；
    /// 面板里的下拉列表开着、且点在某个窗口上（多半就是那个列表）时也不收，其余一律收起。
    /// </summary>
    public static bool ShouldDismiss(bool insidePanel, bool insideAnchor, bool popupOpen, bool overAnyWindow)
        => !insidePanel && !insideAnchor && !(popupOpen && overAnyWindow);

    /// <summary>
    /// 每帧调用：推进开合动画并在需要时画出面板。<paramref name="x"/> 是面板左边缘；
    /// <paramref name="anchorMin"/> / <paramref name="anchorMax"/> 是唤出它的那块控件（屏幕坐标），面板贴着它上下展开，点在它上面不会收起面板。
    /// </summary>
    public void Draw(float x, Vector2 anchorMin, Vector2 anchorMax, float widthLogical, Vector4 accentColor, Action content,
        float gapLogical = 8f, float paddingLogical = 16f)
    {
        _progress = UiAnim.Step(_progress, IsOpen ? 1f : 0f, ImGui.GetIO().DeltaTime, UiAnim.EnterSeconds);
        if (_progress <= 0f)
            return;

        var scale = ImGuiHelpers.GlobalScale;
        var width = MathF.Max(1f, widthLogical * scale);
        var gap = gapLogical * scale;
        var viewport = ImGui.GetMainViewport();
        var maxHeight = MathF.Max(1f, viewport.Size.Y - gap * 2f);
        var unmeasured = _lastHeight <= 0f;
        var clampedX = Math.Clamp(x, viewport.Pos.X, MathF.Max(viewport.Pos.X, viewport.Pos.X + viewport.Size.X - width));
        var y = PlaceY(anchorMin.Y, anchorMax.Y, _lastHeight, viewport.Pos.Y, viewport.Pos.Y + viewport.Size.Y,
            gap, gap, out var upward);
        var slide = SlideOffset(_progress, SlideLogical * scale) * (upward ? -1f : 1f);
        ImGui.SetNextWindowPos(new Vector2(MathF.Floor(clampedX), MathF.Floor(y + slide)), ImGuiCond.Always);
        ImGui.SetNextWindowSizeConstraints(new Vector2(width, 0f), new Vector2(width, maxHeight));

        // 首次未测量高度时先透明渲染 1 帧，避免锚点贴近底边时首帧朝下弹出再反跳。
        var windowAlpha = unmeasured ? 0.01f : Math.Clamp(_progress * 1.5f, 0.02f, 1f);
        using var alpha = ImRaii.PushStyle(ImGuiStyleVar.Alpha, windowAlpha);
        using var theme = IslandTheme.Push(accentColor, windowPaddingLogical: paddingLogical);
        const ImGuiWindowFlags Flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoMove
            | ImGuiWindowFlags.NoCollapse | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.AlwaysAutoResize;
        using var window = UiWindow.Begin(_windowId, Flags);
        if (!window.Visible)
            return;

        var windowMin = ImGui.GetWindowPos();
        var windowMax = windowMin + ImGui.GetWindowSize();
        _lastHeight = windowMax.Y - windowMin.Y;
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordCustom(UiWidgetRole.ContextMenu, _windowId, windowMin, windowMax, isChecked: IsOpen);

        content();

        if (!IsOpen || ImGui.GetFrameCount() == _openedFrame)
            return;

        // 点在游戏画面上的那一下 ImGui 收不到（Dalamud 只转交压在插件窗口上的点击），所以连系统鼠标键一起问。
        if (UiMouse.ClickedAnywhere())
        {
            var mouse = ImGui.GetMousePos();
            var popupOpen = ImGui.IsPopupOpen(string.Empty, ImGuiPopupFlags.AnyPopupId | ImGuiPopupFlags.AnyPopupLevel);
            var overAnyWindow = ImGui.IsWindowHovered(
                ImGuiHoveredFlags.AnyWindow | ImGuiHoveredFlags.AllowWhenBlockedByPopup | ImGuiHoveredFlags.AllowWhenBlockedByActiveItem);
            if (ShouldDismiss(Contains(windowMin, windowMax, mouse), Contains(anchorMin, anchorMax, mouse), popupOpen, overAnyWindow))
                Close();
        }
        else if (ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            Close();
        }
    }

    private static bool Contains(Vector2 min, Vector2 max, Vector2 point)
        => point.X >= min.X && point.X < max.X && point.Y >= min.Y && point.Y < max.Y;
}
