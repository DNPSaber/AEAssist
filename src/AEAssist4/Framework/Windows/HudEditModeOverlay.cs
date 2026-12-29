using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Framework.Windows;

/// <summary>
/// 统一 HUD 布局编辑模式覆盖层：绘制轻暗参考底图、屏幕中心十字线、吸附网格点阵与顶部浮动工具条（支持 Esc 退出）。
/// </summary>
[Service(typeof(IUiOverlayRenderer))]
internal sealed class HudEditModeOverlay : IUiOverlayRenderer
{
    private const string ToolbarWindowId = "###aeassist-hud-edit-toolbar";
    private const float ToolbarTopMargin = 18f;

    private readonly HudEditModeService _service;

    public HudEditModeOverlay(HudEditModeService service)
    {
        _service = service;
    }

    public void Draw()
    {
        if (!_service.IsActive)
            return;

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            _service.Exit();
            return;
        }

        DrawGridAndGuides();
        DrawToolbar();
    }

    private void DrawGridAndGuides()
    {
        var viewport = ImGui.GetMainViewport();
        var min = viewport.Pos;
        var max = viewport.Pos + viewport.Size;
        var center = (min + max) * 0.5f;
        var scale = ImGuiHelpers.GlobalScale;
        var drawList = ImGui.GetBackgroundDrawList(viewport);

        // 轻暗遮罩突出浮层边框与标签。
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(new Vector4(0.03f, 0.04f, 0.07f, 0.34f)));

        if (_service.SnapToGrid)
        {
            // 用 O(W+H) 条半透明网格线替代 O(W*H) 个填充圆点，避免 2K/4K 屏产生数万三角形。
            var step = MathF.Max(16f, _service.GridStep * scale * 2f);
            var gridColor = ImGui.GetColorU32(UiColors.TextPrimary with { W = 0.08f });
            var gridThick = MathF.Max(1f, scale);
            for (var x = min.X + step; x < max.X; x += step)
                drawList.AddLine(new Vector2(x, min.Y), new Vector2(x, max.Y), gridColor, gridThick);
            for (var y = min.Y + step; y < max.Y; y += step)
                drawList.AddLine(new Vector2(min.X, y), new Vector2(max.X, y), gridColor, gridThick);
        }

        var guideColor = ImGui.GetColorU32(UiColors.Accent() with { W = 0.45f });
        var thick = MathF.Max(1f, scale);
        drawList.AddLine(new Vector2(center.X, min.Y), new Vector2(center.X, max.Y), guideColor, thick);
        drawList.AddLine(new Vector2(min.X, center.Y), new Vector2(max.X, center.Y), guideColor, thick);
    }

    private void DrawToolbar()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        ImGui.SetNextWindowPos(
            new Vector2(viewport.Pos.X + viewport.Size.X * 0.5f, viewport.Pos.Y + ToolbarTopMargin * scale),
            ImGuiCond.Always,
            new Vector2(0.5f, 0f));

        var style = new IslandPanelStyle(UiGlass.SurfaceAlpha(1f, 0.94f), 14f, 12f, 8f, Border: UiColors.Accent() with { W = 0.7f }, Shadow: true);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        using var theme = IslandTheme.Push(UiColors.Accent());
        using var window = UiWindow.Begin(
            ToolbarWindowId,
            IslandPanel.WindowFlags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
        if (!window.Visible)
            return;

        using (IslandPanel.Begin(style))
        {
            var rowH = 28f * scale;
            var pos = ImGui.GetCursorScreenPos();
            var iconCenter = new Vector2(pos.X + 9f * scale, pos.Y + rowH * 0.5f);
            IslandButton.DrawGlyphIcon(ImGui.GetWindowDrawList(), iconCenter, 14f * scale, IslandGlyph.LayoutGrid, ImGui.GetColorU32(UiColors.Accent()));
            ImGui.Dummy(new Vector2(22f * scale, rowH));
            ImGui.SameLine(0f, 6f * scale);
            ImGui.AlignTextToFramePadding();
            UiText.Label(App.Loc("hud_edit.title")); // HUD 布局编辑

            ImGui.SameLine(0f, 12f * scale);
            var snapOn = _service.SnapToGrid;
            if (IslandButton.Draw("##hud-edit-snap", App.Loc("hud_edit.snap_grid"), IslandButtonKind.Check, UiColors.Accent(), isOn: snapOn, rowHeight: rowH)) // 网格吸附
                _service.SnapToGrid = !snapOn;
            SettingSearch.MarkLastItem("hud_edit.snap_grid");

            ImGui.SameLine(0f, 8f * scale);
            if (IslandButton.Draw("##hud-edit-reset", App.Loc("hud_edit.reset_all"), IslandButtonKind.Bordered, UiColors.Accent(), rowHeight: rowH)) // 重置全部位置
                _service.RequestResetAll();

            ImGui.SameLine(0f, 8f * scale);
            if (IslandButton.Draw("##hud-edit-done", App.Loc("hud_edit.done"), IslandButtonKind.Primary, UiColors.Accent(), rowHeight: rowH)) // 完成并锁定
                _service.Exit();
        }
    }
}
