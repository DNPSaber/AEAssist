using System.Numerics;
using System.Runtime.InteropServices;
using AEAssist4.ImGuiEx.Automation;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Simulator.Automation;

// ImGui 内部上下文探查与操作器：只运行在模拟器离线自动化管线中（通过 ImGuiP 读取真实窗口几何、滚动、Z 序与上下文父窗）。
internal static unsafe class ImGuiWindowInspector
{
    /// <summary>供 <see cref="UiAutomationProbe"/> 在控件绘制瞬间读取所属根窗口与直属子窗口信息。</summary>
    public static UiWindowContext ProvideCurrentWindowContext()
    {
        var current = ImGuiP.GetCurrentWindowRead();
        if (current.Handle == null)
            return new UiWindowContext(string.Empty, string.Empty, Vector2.Zero, Vector2.Zero, false);

        var ownerName = ReadWindowName(current);
        var clipMin = current.InnerClipRect.Min;
        var clipMax = current.InnerClipRect.Max;

        // 仅沿 ChildWindow 链向上回溯根窗口并逐层对 InnerClipRect 求交，
        // 避免如 Card 这类无滚动条子窗口在视觉上已被外层滚动容器裁切、自身 InnerClipRect 却仍超出父容器的问题。
        var root = current;
        var guard = 0;
        while (root.Handle != null && (root.Flags & ImGuiWindowFlags.ChildWindow) != 0 && guard++ < 16)
        {
            var parent = root.ParentWindow;
            if (parent.Handle == null || parent.Handle == root.Handle)
                break;
            root = parent;
            clipMin = Vector2.Max(clipMin, root.InnerClipRect.Min);
            clipMax = Vector2.Min(clipMax, root.InnerClipRect.Max);
        }

        var rootName = ReadWindowName(root);
        var isPopup = (root.Flags & ImGuiWindowFlags.Popup) != 0 || (current.Flags & ImGuiWindowFlags.Popup) != 0;
        return new UiWindowContext(rootName, ownerName, clipMin, clipMax, isPopup);
    }

    /// <summary>采集当前帧所有 ImGui 窗口的几何、滚动、可见性与 Z 序快照。</summary>
    public static IReadOnlyList<ImGuiWindowSnapshot> Capture()
    {
        var ctx = ImGui.GetCurrentContext();
        if (ctx.Handle == null)
            return [];

        var focusMap = new Dictionary<nint, int>();
        ref var focusOrder = ref ctx.WindowsFocusOrder;
        for (var i = 0; i < focusOrder.Size; i++)
        {
            var win = focusOrder[i];
            if (win.Handle != null)
                focusMap[(nint)win.Handle] = i;
        }

        ref var windows = ref ctx.Windows;
        var list = new List<ImGuiWindowSnapshot>(windows.Size);
        for (var i = 0; i < windows.Size; i++)
        {
            var win = windows[i];
            if (win.Handle == null)
                continue;

            var name = ReadWindowName(win);
            if (string.IsNullOrEmpty(name))
                continue;

            var zOrder = focusMap.TryGetValue((nint)win.Handle, out var z) ? z : i;
            var isChild = (win.Flags & ImGuiWindowFlags.ChildWindow) != 0;
            var isPopup = (win.Flags & ImGuiWindowFlags.Popup) != 0;
            var visible = win.Active && !win.Hidden && !win.Collapsed;
            var parent = win.ParentWindow;
            var innerMax = win.InnerClipRect.Max;
            if (isChild && parent.Handle != null && parent.ScrollMax.Y > 0f)
                innerMax = ReachableMax(innerMax, win.InnerRect.Max.Y, parent.Scroll.Y, parent.ScrollMax.Y);

            list.Add(new ImGuiWindowSnapshot(
                name,
                UiAutomationProbe.StripLabel(name),
                ExtractStableId(name),
                win.Pos,
                win.Size,
                win.InnerClipRect.Min,
                innerMax,
                win.ContentSize,
                win.Scroll,
                win.ScrollMax,
                visible,
                win.Collapsed,
                isChild,
                isPopup,
                zOrder));
        }

        return list;
    }

    // 父窗还能向下滚动时，卡片底部可随之露出，但不能越过卡片自身底边。
    internal static Vector2 ReachableMax(Vector2 clipMax, float innerBottom, float scroll, float scrollMax)
        => new(clipMax.X, MathF.Min(innerBottom, clipMax.Y + MathF.Max(0f, scrollMax - scroll)));

    /// <summary>按全名、标题、###ID 或子串查找最匹配的窗口（优先返回非子窗口与最近激活窗口）。</summary>
    public static ImGuiWindowSnapshot? FindWindow(IReadOnlyList<ImGuiWindowSnapshot> windows, string selector)
    {
        if (string.IsNullOrWhiteSpace(selector))
            return null;

        // 1. 精确全名 / 精确标题 / 精确 StableId
        for (var i = windows.Count - 1; i >= 0; i--)
        {
            var win = windows[i];
            if (string.Equals(win.Name, selector, StringComparison.Ordinal)
                || string.Equals(win.StableId, selector, StringComparison.Ordinal)
                || string.Equals(win.Title, selector, StringComparison.Ordinal))
            {
                return win;
            }
        }

        // 2. 非子窗口可见子串匹配（按 Z 序从高到低）
        ImGuiWindowSnapshot? best = null;
        for (var i = 0; i < windows.Count; i++)
        {
            var win = windows[i];
            if (win.IsChild)
                continue;
            if (!win.Name.Contains(selector, StringComparison.OrdinalIgnoreCase)
                && !win.Title.Contains(selector, StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }
            if (best is null || (win.Visible && !best.Visible) || (win.Visible == best.Visible && win.ZOrder > best.ZOrder))
                best = win;
        }
        if (best is not null)
            return best;

        // 3. 回退允许匹配子窗口
        for (var i = windows.Count - 1; i >= 0; i--)
        {
            var win = windows[i];
            if (win.Name.Contains(selector, StringComparison.OrdinalIgnoreCase))
                return win;
        }

        return null;
    }

    /// <summary>按完整窗口名在 ImGuiContext.Windows 中精确查找（绕开 ChildWindow ### ID 哈希失配问题）。</summary>
    private static ImGuiWindowPtr FindWindowByExactName(string windowName)
    {
        var ctx = ImGui.GetCurrentContext();
        if (ctx.Handle != null && !string.IsNullOrEmpty(windowName))
        {
            ref var windows = ref ctx.Windows;
            for (var i = windows.Size - 1; i >= 0; i--)
            {
                var win = windows[i];
                if (win.Handle != null && string.Equals(ReadWindowName(win), windowName, StringComparison.Ordinal))
                    return win;
            }
        }
        return ImGuiP.FindWindowByName(windowName);
    }

    /// <summary>将目标窗口聚焦并推到最前显示层级。</summary>
    public static bool BringToFront(string windowName)
    {
        var win = FindWindowByExactName(windowName);
        if (win.Handle == null)
            return false;
        ImGuiP.FocusWindow(win);
        ImGuiP.BringWindowToDisplayFront(win);
        return true;
    }

    /// <summary>确定性设置目标窗口屏幕位置与可选尺寸（不依赖 imgui.ini 记忆）。</summary>
    public static bool SetWindowGeometry(string windowName, Vector2 pos, Vector2? size = null)
    {
        var win = FindWindowByExactName(windowName);
        if (win.Handle == null)
            return false;
        ImGuiP.SetWindowPos(win, pos, ImGuiCond.Always);
        if (size is { } sz)
            ImGuiP.SetWindowSize(win, sz, ImGuiCond.Always);
        return true;
    }

    /// <summary>沿 ChildWindow 父链向上查找首个可纵向滚动的祖先窗口并滚动使目标纵坐标进入可见裁切区中心。</summary>
    public static bool ScrollAncestorsToReveal(string ownerWindowName, float itemCenterY)
    {
        var current = FindWindowByExactName(ownerWindowName);
        if (current.Handle == null)
            return false;

        var guard = 0;
        var adjusted = false;
        while (current.Handle != null && guard++ < 16)
        {
            if (current.ScrollMax.Y > 0f)
            {
                var clipMinY = current.InnerClipRect.Min.Y;
                var clipMaxY = current.InnerClipRect.Max.Y;
                var clipH = clipMaxY - clipMinY;
                var margin = MathF.Min(16f, MathF.Max(4f, clipH * 0.15f));
                if (itemCenterY < clipMinY + margin || itemCenterY > clipMaxY - margin)
                {
                    var targetScreenY = (clipMinY + clipMaxY) * 0.5f;
                    var nextScrollY = Math.Clamp(current.Scroll.Y + (itemCenterY - targetScreenY), 0f, current.ScrollMax.Y);
                    if (MathF.Abs(nextScrollY - current.Scroll.Y) > 0.5f)
                    {
                        ImGuiP.SetScrollY(current, nextScrollY);
                        adjusted = true;
                    }
                }
            }

            if ((current.Flags & ImGuiWindowFlags.ChildWindow) == 0)
                break;
            var parent = current.ParentWindow;
            if (parent.Handle == null || parent.Handle == current.Handle)
                break;
            current = parent;
        }

        return adjusted;
    }

    private static string ReadWindowName(ImGuiWindowPtr win)
        => win.Handle != null && win.Name != null
            ? Marshal.PtrToStringUTF8((IntPtr)win.Name) ?? string.Empty
            : string.Empty;

    private static string ExtractStableId(string name)
    {
        var triple = name.IndexOf("###", StringComparison.Ordinal);
        if (triple >= 0)
            return name[(triple + 3)..];
        var dbl = name.IndexOf("##", StringComparison.Ordinal);
        return dbl >= 0 ? name[(dbl + 2)..] : name;
    }
}
