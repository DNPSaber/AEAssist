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

        var style = ImRaii.PushStyle(ImGuiStyleVar.WindowRounding, WindowRounding * scale);
        IDisposable? colorDisposable = null;
        try
        {
            if (fadeId != 0)
                style.Push(ImGuiStyleVar.Alpha, fadeAlpha);
            style.Push(ImGuiStyleVar.WindowPadding, new Vector2(windowPaddingLogical * scale, windowPaddingLogical * scale));
            style.Push(ImGuiStyleVar.WindowBorderSize, borderless ? 0f : line);
            if (borderless)
                style.Push(ImGuiStyleVar.WindowMinSize, new Vector2(1f, 1f));
            style.Push(ImGuiStyleVar.WindowTitleAlign, new Vector2(0f, 0.5f));
            style.Push(ImGuiStyleVar.ChildRounding, 12f * scale);
            style.Push(ImGuiStyleVar.ChildBorderSize, line);
            style.Push(ImGuiStyleVar.PopupRounding, 10f * scale);
            style.Push(ImGuiStyleVar.PopupBorderSize, line);
            style.Push(ImGuiStyleVar.FrameRounding, FrameRounding * scale);
            style.Push(ImGuiStyleVar.FramePadding, new Vector2(10f * scale, framePaddingYLogical * scale));
            style.Push(ImGuiStyleVar.FrameBorderSize, 0f);
            style.Push(ImGuiStyleVar.ItemSpacing, new Vector2(8f * scale, 6f * scale));
            style.Push(ImGuiStyleVar.ItemInnerSpacing, new Vector2(6f * scale, 4f * scale));
            style.Push(ImGuiStyleVar.CellPadding, new Vector2(8f * scale, 5f * scale));
            style.Push(ImGuiStyleVar.ScrollbarSize, 10f * scale);
            style.Push(ImGuiStyleVar.ScrollbarRounding, 5f * scale);
            style.Push(ImGuiStyleVar.GrabMinSize, 10f * scale);
            style.Push(ImGuiStyleVar.GrabRounding, 6f * scale);
            style.Push(ImGuiStyleVar.TabRounding, FrameRounding * scale);

            var color = ImRaii.PushColor(ImGuiCol.Text, UiColors.IslandText);
            colorDisposable = color;
            color.Push(ImGuiCol.TextDisabled, UiColors.IslandGrip);
            color.Push(ImGuiCol.WindowBg, surface);
            color.Push(ImGuiCol.ChildBg, Vector4.Zero);
            color.Push(ImGuiCol.PopupBg, UiColors.IslandSurface);
            color.Push(ImGuiCol.Border, UiColors.IslandBorder);
            color.Push(ImGuiCol.BorderShadow, Vector4.Zero);
            color.Push(ImGuiCol.FrameBg, UiColors.IslandTile);
            color.Push(ImGuiCol.FrameBgHovered, UiColors.IslandTileHovered);
            color.Push(ImGuiCol.FrameBgActive, UiColors.IslandChipOffHovered);
            color.Push(ImGuiCol.TitleBg, surface);
            color.Push(ImGuiCol.TitleBgActive, surface);
            color.Push(ImGuiCol.TitleBgCollapsed, surface);
            color.Push(ImGuiCol.MenuBarBg, UiColors.IslandRow);
            color.Push(ImGuiCol.ScrollbarBg, Vector4.Zero);
            color.Push(ImGuiCol.ScrollbarGrab, UiColors.IslandLine);
            color.Push(ImGuiCol.ScrollbarGrabHovered, UiColors.IslandChipOffBorder);
            color.Push(ImGuiCol.ScrollbarGrabActive, UiColors.IslandGrip);
            color.Push(ImGuiCol.CheckMark, accent);
            color.Push(ImGuiCol.SliderGrab, accent);
            color.Push(ImGuiCol.SliderGrabActive, UiColors.Mix(accent, UiColors.IslandText, 0.25f));
            color.Push(ImGuiCol.Button, UiColors.IslandTile);
            color.Push(ImGuiCol.ButtonHovered, UiColors.IslandTileHovered);
            color.Push(ImGuiCol.ButtonActive, UiColors.IslandChipOffHovered);
            color.Push(ImGuiCol.Header, UiColors.IslandTile);
            color.Push(ImGuiCol.HeaderHovered, UiColors.IslandTileHovered);
            color.Push(ImGuiCol.HeaderActive, UiColors.IslandChipOffHovered);
            color.Push(ImGuiCol.Separator, UiColors.IslandBorder);
            color.Push(ImGuiCol.SeparatorHovered, UiColors.IslandLine);
            color.Push(ImGuiCol.SeparatorActive, accent);
            color.Push(ImGuiCol.ResizeGrip, UiColors.IslandLine with { W = 0.5f });
            color.Push(ImGuiCol.ResizeGripHovered, accent with { W = 0.7f });
            color.Push(ImGuiCol.ResizeGripActive, accent);
            color.Push(ImGuiCol.Tab, UiColors.IslandTile);
            color.Push(ImGuiCol.TabHovered, UiColors.IslandTileHovered);
            color.Push(ImGuiCol.TabActive, UiColors.Mix(UiColors.IslandTile, accent, 0.35f));
            color.Push(ImGuiCol.TabUnfocused, UiColors.IslandTile);
            color.Push(ImGuiCol.TabUnfocusedActive, UiColors.Mix(UiColors.IslandTile, accent, 0.25f));
            color.Push(ImGuiCol.PlotLines, accent);
            color.Push(ImGuiCol.PlotHistogram, accent);
            color.Push(ImGuiCol.TableHeaderBg, UiColors.IslandTile);
            color.Push(ImGuiCol.TableBorderStrong, UiColors.IslandLine);
            color.Push(ImGuiCol.TableBorderLight, UiColors.IslandBorder);
            color.Push(ImGuiCol.TableRowBg, Vector4.Zero);
            color.Push(ImGuiCol.TableRowBgAlt, UiColors.IslandText with { W = 0.03f });
            color.Push(ImGuiCol.TextSelectedBg, accent with { W = 0.35f });
            color.Push(ImGuiCol.DragDropTarget, accent);
            color.Push(ImGuiCol.NavHighlight, accent);
            color.Push(ImGuiCol.ModalWindowDimBg, UiColors.ModalDimBg);
            return new Scope(style, color);
        }
        catch
        {
            colorDisposable?.Dispose();
            style.Dispose();
            throw;
        }
    }

    /// <summary><see cref="Push"/> 返回的作用域；释放时按相反顺序弹出配色与样式。重复释放无副作用。</summary>
    public struct Scope : IDisposable
    {
        private IDisposable? _style;
        private IDisposable? _color;

        internal Scope(IDisposable style, IDisposable color)
        {
            _style = style;
            _color = color;
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _color?.Dispose();
            _style?.Dispose();
            _color = null;
            _style = null;
        }
    }
}
