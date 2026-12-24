using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Windowing;

namespace AEAssist4.Framework.Windows;

// 主界面关闭后留在屏幕上的小图标：只显示 AE2Logo，点击把主界面恢复回来。
// 由 WindowSystem 每帧调用 PreOpenCheck，因此主界面一关就出现、一开就消失，不需要额外轮询。
[Service]
internal sealed class MainWindowDock : Window
{
    private readonly Configuration _configuration;
    private readonly MainWindow _mainWindow;
    private readonly IMemApiIcon _icons;
    private bool _dragged;
    private bool _placed;
    private IslandTheme.Scope _theme;
    private uint _windowId;

    public MainWindowDock(MainWindow mainWindow, IMemApiIcon icons, Configuration configuration)
        : base("AEAssist4###MainWindowDock")
    {
        _mainWindow = mainWindow;
        _icons = icons;
        _configuration = configuration;

        // 只留图标本身：无标题栏/背景/边框/模糊，点击与拖动都由图标那一块区域处理。
        AllowBackgroundBlur = false;
        BgAlpha = 0f;
        ShowCloseButton = false;
        RespectCloseHotkey = false;
        IsTopMost = true;
        PositionCondition = ImGuiCond.FirstUseEver;
        Flags = ImGuiWindowFlags.NoTitleBar
            | ImGuiWindowFlags.NoBackground
            | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoScrollbar
            | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.AlwaysAutoResize;
    }

    public override void PreOpenCheck()
    {
        var shouldOpen = !_mainWindow.IsOpen && _configuration.ShowDockIcon;
        IsOpen = shouldOpen;
        if (!shouldOpen || _placed)
            return;

        // 第一次出现时贴着主界面原来的位置，用户拖过之后由 ImGui 记住新位置。
        Position = _mainWindow.LastPosition;
        _placed = true;
    }

    public override void PreDraw()
    {
        ForceMainWindow = UiWindow.KeepInViewport;
        UiWindow.ClampWindowToViewport(_windowId);
        _theme = IslandTheme.Push(windowPaddingLogical: 0f, borderless: true);
    }

    public override void PostDraw() => _theme.Dispose();

    public override void Draw()
    {
        _windowId = UiWindow.CurrentWindowId();
        var logicalSize = _configuration.DockIconSize;
        var size = new Vector2(logicalSize * ImGuiHelpers.GlobalScale);
        var topLeft = ImGui.GetCursorScreenPos();
        if (TryGetLogoHandle(out var handle))
            UiImage.Scaled(handle, logicalSize);
        else
            DrawFallback(topLeft, size);

        ImGui.SetCursorScreenPos(topLeft);
        var clicked = ImGui.InvisibleButton("##ae2-logo", size);
        // 悬停时外圈渐亮一道强调色的环，提示它点得动。
        var dockHover = UiAnim.Toggle(ImGui.GetID("##ae2-logo-hover"), ImGui.IsItemHovered());
        if (dockHover > 0f)
        {
            var thickness = MathF.Max(1f, 2f * ImGuiHelpers.GlobalScale);
            var inset = new Vector2(thickness * 0.5f);
            ImGui.GetWindowDrawList().AddRect(topLeft + inset, topLeft + size - inset, ImGui.GetColorU32(UiColors.Accent() with { W = 0.85f * dockHover }),
                ImGui.GetStyle().WindowRounding, ImDrawFlags.None, thickness);
        }

        if (ImGui.IsItemHovered())
            UiTooltip.ForLast(App.Loc("main.dock_tooltip")); // 点击恢复主界面

        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            _dragged = true;
            ImGui.SetWindowPos(UiWindow.ClampPositionToViewport(ImGui.GetWindowPos() + ImGui.GetIO().MouseDelta, ImGui.GetWindowSize()));
        }

        if (clicked && !_dragged)
        {
            _mainWindow.IsOpen = true;
            _mainWindow.BringToFront();
            _mainWindow.RequestFocus = true;
        }

        if (ImGui.IsMouseReleased(ImGuiMouseButton.Left))
            _dragged = false;

        UiWindow.ClampCurrentWindowToViewport();
    }

    private bool TryGetLogoHandle(out ImTextureID handle)
    {
        handle = default;
        if (!_icons.TryGetLogo(out var wrap) || wrap is null)
            return false;

        handle = wrap.Handle;
        return true;
    }

    private static void DrawFallback(Vector2 topLeft, Vector2 size)
    {
        var drawList = ImGui.GetWindowDrawList();
        var rounding = ImGui.GetStyle().WindowRounding;
        drawList.AddRectFilled(topLeft, topLeft + size, ImGui.GetColorU32(UiColors.IslandSurface with { W = 0.85f }), rounding);

        var text = "AE";
        var textSize = ImGui.CalcTextSize(text);
        drawList.AddText(
            UiFont.Snap(topLeft + (size - textSize) * 0.5f),
            ImGui.GetColorU32(UiColors.Accent()),
            text);
    }
}
