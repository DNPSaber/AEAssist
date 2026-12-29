using System.Numerics;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.ImGuiEx.Layout;

/// <summary>
/// 浮岛主题：石墨灰底、细描边、大圆角、单一强调色。所有窗口在打开之前推入、结束之后释放，
/// 这样窗口本身、子窗口、弹层、提示和 ImGui 自带控件（按钮、输入框、下拉、勾选框、滚动条、表格）都是同一套配色，
/// 不再跟随宿主的默认样式。尺寸全部按界面缩放换算。
/// </summary>
public static class IslandTheme
{
    /// <summary>窗口圆角（逻辑像素）。</summary>
    public const float WindowRounding = 14f;

    /// <summary>窗口内边距默认值（逻辑像素）。</summary>
    public const float WindowPadding = 14f;

    /// <summary>控件圆角（逻辑像素）。</summary>
    public const float FrameRounding = 8f;

    /// <summary>
    /// 推入整套主题。<paramref name="accentColor"/> 为空时用全局强调色（<see cref="UiColors.Accent"/>）。
    /// 须在打开窗口之前调用，窗口结束之后释放。
    /// </summary>
    /// <param name="accentColor">强调色；为空时用全局强调色。</param>
    /// <param name="windowPaddingLogical">窗口内边距（逻辑像素）。</param>
    /// <param name="framePaddingYLogical">控件上下内边距（逻辑像素）。</param>
    /// <param name="fadeId">非 0 时这扇窗口带淡入：上一帧没画过（刚打开）就从透明匀速淡入。每扇窗口给一个固定的不同值。</param>
    /// <param name="borderless">为 true 时移除窗口边框并将最小窗口尺寸压到 1×1，供紧贴内容的无框悬浮窗（如恢复图标）使用。</param>
    public static Scope Push(Vector4? accentColor = null, float windowPaddingLogical = WindowPadding, float framePaddingYLogical = 5f, uint fadeId = 0, bool borderless = false)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var accent = (accentColor ?? UiColors.Accent()) with { W = 1f };
        var line = MathF.Max(1f, scale);
        var fadeAlpha = fadeId != 0
            ? ImGui.GetStyle().Alpha * MathF.Max(0.02f, AEAssist4.ImGuiEx.Effects.UiAnim.Enter(fadeId))
            : 0f;
        // 毛玻璃生效时窗口底色半透明，后面被模糊的游戏画面透上来；弹出层、悬停提示仍是不透明底。
        var surface = UiColors.IslandSurface with { W = AEAssist4.ImGuiEx.Effects.UiGlass.SurfaceAlpha(1f, AEAssist4.ImGuiEx.Effects.UiGlass.WindowSurfaceAlpha) };

        byte styleCount = 0;
        byte colorCount = 0;
        try
        {
            ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, WindowRounding * scale); styleCount++;
            if (fadeId != 0)
            {
                ImGui.PushStyleVar(ImGuiStyleVar.Alpha, fadeAlpha); styleCount++;
            }
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(windowPaddingLogical * scale, windowPaddingLogical * scale)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, borderless ? 0f : line); styleCount++;
            if (borderless)
            {
                ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(1f, 1f)); styleCount++;
            }
            ImGui.PushStyleVar(ImGuiStyleVar.WindowTitleAlign, new Vector2(0f, 0.5f)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ChildRounding, 12f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ChildBorderSize, line); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, 10f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, line); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, FrameRounding * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, new Vector2(10f * scale, framePaddingYLogical * scale)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.FrameBorderSize, 0f); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new Vector2(8f * scale, 6f * scale)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ItemInnerSpacing, new Vector2(6f * scale, 4f * scale)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new Vector2(8f * scale, 5f * scale)); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarSize, 10f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.ScrollbarRounding, 5f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.GrabMinSize, 10f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, 6f * scale); styleCount++;
            ImGui.PushStyleVar(ImGuiStyleVar.TabRounding, FrameRounding * scale); styleCount++;

            ImGui.PushStyleColor(ImGuiCol.Text, UiColors.IslandText); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TextDisabled, UiColors.IslandGrip); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.WindowBg, surface); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ChildBg, Vector4.Zero); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.PopupBg, UiColors.IslandSurface); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.Border, UiColors.IslandBorder); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.BorderShadow, Vector4.Zero); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.FrameBg, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, UiColors.IslandTileHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.FrameBgActive, UiColors.IslandChipOffHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TitleBg, surface); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TitleBgActive, surface); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TitleBgCollapsed, surface); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.MenuBarBg, UiColors.IslandRow); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarBg, Vector4.Zero); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrab, UiColors.IslandLine); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabHovered, UiColors.IslandChipOffBorder); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ScrollbarGrabActive, UiColors.IslandGrip); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.CheckMark, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.SliderGrab, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, UiColors.Mix(accent, UiColors.IslandText, 0.25f)); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.Button, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ButtonHovered, UiColors.IslandTileHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ButtonActive, UiColors.IslandChipOffHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.Header, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.HeaderHovered, UiColors.IslandTileHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.HeaderActive, UiColors.IslandChipOffHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.Separator, UiColors.IslandBorder); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.SeparatorHovered, UiColors.IslandLine); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.SeparatorActive, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGrip, UiColors.IslandLine with { W = 0.5f }); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGripHovered, accent with { W = 0.7f }); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ResizeGripActive, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.Tab, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TabHovered, UiColors.IslandTileHovered); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TabActive, UiColors.Mix(UiColors.IslandTile, accent, 0.35f)); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TabUnfocused, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TabUnfocusedActive, UiColors.Mix(UiColors.IslandTile, accent, 0.25f)); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.PlotLines, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.PlotHistogram, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TableHeaderBg, UiColors.IslandTile); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TableBorderStrong, UiColors.IslandLine); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TableBorderLight, UiColors.IslandBorder); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TableRowBg, Vector4.Zero); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, UiColors.IslandText with { W = 0.03f }); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.TextSelectedBg, accent with { W = 0.35f }); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.DragDropTarget, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.NavHighlight, accent); colorCount++;
            ImGui.PushStyleColor(ImGuiCol.ModalWindowDimBg, UiColors.ModalDimBg); colorCount++;
            return new Scope(styleCount, colorCount);
        }
        catch
        {
            if (colorCount > 0)
                ImGui.PopStyleColor(colorCount);
            if (styleCount > 0)
                ImGui.PopStyleVar(styleCount);
            throw;
        }
    }

    /// <summary><see cref="Push"/> 返回的零分配作用域；释放时按相反顺序弹出配色与样式。重复释放无副作用。</summary>
    public struct Scope : IDisposable
    {
        private byte _styleCount;
        private byte _colorCount;

        internal Scope(byte styleCount, byte colorCount)
        {
            _styleCount = styleCount;
            _colorCount = colorCount;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            if (_colorCount > 0)
            {
                ImGui.PopStyleColor(_colorCount);
                _colorCount = 0;
            }
            if (_styleCount > 0)
            {
                ImGui.PopStyleVar(_styleCount);
                _styleCount = 0;
            }
        }
    }
}
