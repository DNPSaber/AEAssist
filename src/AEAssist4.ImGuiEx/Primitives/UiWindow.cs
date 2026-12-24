using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Primitives;

/// <summary>
/// ImGui 窗口作用域（值类型 <c>using</c>，避免每帧闭包分配，并保证 <c>Begin</c> 返回 false 时仍配对 <c>End</c>）。
/// </summary>
[System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0011", Justification = "UI-thread-only global viewport clamping toggle.")]
public static class UiWindow
{
    /// <summary>是否将插件窗口限制在主视口（游戏屏幕）内；默认开启。</summary>
    public static bool KeepInViewport { get; set; } = true;

    /// <summary>
    /// 纯函数：将窗口左上角坐标钳制在指定视口内。
    /// 视口尺寸无效或任一分量非有限数时原样返回；窗口宽/高于视口时对齐视口左上角以保持标题栏可操作。
    /// </summary>
    public static Vector2 ClampToViewport(Vector2 windowPos, Vector2 windowSize, Vector2 viewportPos, Vector2 viewportSize)
    {
        if (!IsFinite(windowPos) || !IsFinite(windowSize) || !IsFinite(viewportPos) || !IsFinite(viewportSize))
            return windowPos;
        if (viewportSize.X <= 0f || viewportSize.Y <= 0f)
            return windowPos;

        var width = MathF.Max(0f, windowSize.X);
        var height = MathF.Max(0f, windowSize.Y);
        var maxX = MathF.Max(viewportPos.X, viewportPos.X + viewportSize.X - width);
        var maxY = MathF.Max(viewportPos.Y, viewportPos.Y + viewportSize.Y - height);
        return new Vector2(
            Math.Clamp(windowPos.X, viewportPos.X, maxX),
            Math.Clamp(windowPos.Y, viewportPos.Y, maxY));
    }

    /// <summary>若启用 <see cref="KeepInViewport"/>，将指定窗口位置钳制到主视口内；否则原样返回。</summary>
    public static Vector2 ClampPositionToViewport(Vector2 windowPos, Vector2 windowSize)
    {
        if (!KeepInViewport)
            return windowPos;

        var viewport = ImGui.GetMainViewport();
        return ClampToViewport(windowPos, windowSize, viewport.Pos, viewport.Size);
    }

    /// <summary>返回当前绘制窗口的 ImGui ID；无有效窗口时返回 0。</summary>
    public static unsafe uint CurrentWindowId()
    {
        var window = ImGuiP.GetCurrentWindow();
        return window.IsNull ? 0u : window.ID;
    }

    /// <summary>在 <c>ImGui.Begin</c> 前按窗口 ID 将已存在的窗口钳制到主视口内，避免拖拽边缘时出现一帧越界抖动。</summary>
    public static unsafe void ClampWindowToViewport(uint windowId)
    {
        if (!KeepInViewport || windowId == 0u)
            return;

        var viewport = ImGui.GetMainViewport();
        if (!IsValidViewport(viewport.Pos, viewport.Size))
            return;

        var window = ImGuiP.FindWindowByID(windowId);
        if (!window.IsNull)
            ClampWindowPtr(window, viewport.Pos, viewport.Size);
    }

    /// <summary>在窗口正文绘制时将当前窗口钳制到主视口内。</summary>
    public static void ClampCurrentWindowToViewport()
    {
        if (!KeepInViewport)
            return;

        var viewport = ImGui.GetMainViewport();
        if (!IsValidViewport(viewport.Pos, viewport.Size))
            return;

        var pos = ImGui.GetWindowPos();
        var clamped = ClampToViewport(pos, ImGui.GetWindowSize(), viewport.Pos, viewport.Size);
        if (clamped != pos)
            ImGui.SetWindowPos(clamped, ImGuiCond.Always);
    }

    /// <summary>开始一个窗口。<c>Visible</c> 为假时调用方跳过正文，但仍必须让作用域结束。</summary>
    public static Scope Begin(string id, ImGuiWindowFlags flags)
    {
        PrepareViewportClamp(id);
        var visible = ImGui.Begin(id, flags | ImGuiWindowFlags.NoCollapse);
        try
        {
            Backdrop(visible, flags);
        }
        catch
        {
            ImGui.End();
            throw;
        }

        return new Scope(visible);
    }

    /// <summary>开始一个带关闭按钮的窗口；<paramref name="open"/> 由关闭按钮更新。</summary>
    public static Scope Begin(string id, ref bool open, ImGuiWindowFlags flags = ImGuiWindowFlags.None)
    {
        PrepareViewportClamp(id);
        var visible = ImGui.Begin(id, ref open, flags | ImGuiWindowFlags.NoCollapse);
        try
        {
            Backdrop(visible, flags);
        }
        catch
        {
            ImGui.End();
            throw;
        }

        return new Scope(visible);
    }

    private static unsafe void PrepareViewportClamp(string id)
    {
        if (!KeepInViewport)
            return;

        var viewport = ImGui.GetMainViewport();
        if (!IsValidViewport(viewport.Pos, viewport.Size))
            return;

        ImGui.SetNextWindowViewport(viewport.ID);

        var window = ImGuiP.FindWindowByName(id);
        var context = ImGui.GetCurrentContext();
        if (!context.IsNull && (context.NextWindowData.Flags & ImGuiNextWindowDataFlags.HasPos) != 0)
        {
            var cond = context.NextWindowData.PosCond;
            var appliesNow = cond is ImGuiCond.None or ImGuiCond.Always
                || (window.IsNull && cond is ImGuiCond.Once or ImGuiCond.FirstUseEver or ImGuiCond.Appearing)
                || (!window.IsNull && cond == ImGuiCond.Appearing && window.Hidden);
            if (appliesNow)
            {
                var hasSize = (context.NextWindowData.Flags & ImGuiNextWindowDataFlags.HasSize) != 0;
                var hasConstraint = (context.NextWindowData.Flags & ImGuiNextWindowDataFlags.HasSizeConstraint) != 0;
                var size = hasSize && context.NextWindowData.SizeCond is ImGuiCond.None or ImGuiCond.Always
                    ? context.NextWindowData.SizeVal
                    : !window.IsNull
                        ? window.Size
                        : hasSize
                            ? context.NextWindowData.SizeVal
                            : hasConstraint && IsFinite(context.NextWindowData.SizeConstraintRect.Min)
                                ? Vector2.Max(Vector2.Zero, context.NextWindowData.SizeConstraintRect.Min)
                                : Vector2.Zero;
                var pivot = context.NextWindowData.PosPivotVal;
                var desiredTopLeft = context.NextWindowData.PosVal - size * pivot;
                var clampedTopLeft = ClampToViewport(desiredTopLeft, size, viewport.Pos, viewport.Size);
                if (clampedTopLeft != desiredTopLeft)
                    context.NextWindowData.PosVal = clampedTopLeft + size * pivot;
                return;
            }
        }

        if (!window.IsNull)
            ClampWindowPtr(window, viewport.Pos, viewport.Size);
    }

    private static unsafe void ClampWindowPtr(ImGuiWindowPtr window, Vector2 viewportPos, Vector2 viewportSize)
    {
        var pos = window.Pos;
        var clamped = ClampToViewport(pos, window.Size, viewportPos, viewportSize);
        if (clamped != pos)
            ImGuiP.SetWindowPos(window, clamped, ImGuiCond.Always);
    }

    private static bool IsValidViewport(Vector2 pos, Vector2 size)
        => IsFinite(pos) && IsFinite(size) && size.X > 0f && size.Y > 0f;

    private static bool IsFinite(Vector2 value)
        => float.IsFinite(value.X) && float.IsFinite(value.Y);

    // 有自己底色的窗口：毛玻璃生效时模糊窗口后面的画面，并画鼠标背景光（自己画垫底的浮岛面板由 IslandPanel 处理）。
    private static void Backdrop(bool visible, ImGuiWindowFlags flags)
    {
        if (visible && (flags & ImGuiWindowFlags.NoBackground) == 0)
            AEAssist4.ImGuiEx.Effects.UiGlass.WindowBackdrop();
    }

    /// <summary>窗口作用域。用法：<c>using var window = UiWindow.Begin(id, flags); if (window.Visible) { … }</c></summary>
    public readonly struct Scope : IDisposable
    {
        private readonly bool _active;

        internal Scope(bool visible)
        {
            _active = true;
            Visible = visible;
        }

        /// <summary>这一帧窗口是否可见（= <c>ImGui.Begin</c> 的返回值）。为假时不要画正文。</summary>
        public bool Visible { get; }

        /// <summary>结束窗口。<c>Begin</c> 返回 false 时也要调。</summary>
        public void Dispose()
        {
            if (!_active)
                return;

            try
            {
                if (Visible && KeepInViewport)
                    ClampCurrentWindowToViewport();
            }
            finally
            {
                ImGui.End();
            }
        }
    }
}
