using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Framework.Windows;

// 浮层与总览热键页共用的一颗"格子"：一个圆角方块，图标铺满（没有图标时是暗底上的两行小字），
// 键位角标贴在右下角并略微伸出格子。边长跟随 OverlayLayout.IconSize。
internal sealed class HotkeyIconSkin
{
    private const string FrameAtlas = "ui/uld/IconA_Frame_hr1.tex";
    private const string ChargeAtlas = "ui/uld/IconA_ChargeIcon_hr1.tex";
    private static readonly string[] ChargeLabels = ["0", "1", "2", "3"];
    // ABGR：中灰 0x80 + 半透明 0x99。冷却与禁用共用这一灰度，表示"当前不可用"。
    private const uint MutedTint = 0x99808080u;

    // 图集只传递当前绘制帧的句柄；UV 取子图内部，避免线性采样混入邻格。
    internal readonly record struct Sprite(ImTextureID Handle, Vector2 Uv0, Vector2 Uv1);

    // 格子圆角、角标伸出格子的距离与角标内边距（逻辑像素，取自设计稿）。
    internal const float TileRadius = 9f;
    internal const float BadgeOverhangX = 4f;
    internal const float BadgeOverhangY = 6f;
    private const float BadgePadX = 5f;
    private const float BadgePadY = 1f;
    private const float BadgeRadius = 4f;
    private const float LabelInset = 3f;
    private const float LabelLineHeight = 1.2f;
    private const float LabelMinRatio = 0.8f;
    // 普通/禁用框 88×88 子图：框体（含描边）占 (2,0)-(86,84)，其余是底部投影与边缘留白。
    // 绘制时把框体区域对齐格子，框体正好与图标同高；图标铺满格子完整显示，半透明投影落到格子下沿之外，不会压在图标上。
    private const float FrameImageSize = 88f;
    private const float FrameBodyLeft = 2f;
    private const float FrameBodySize = 84f;
    // 高亮框 128×128 子图：亮线框本体位于 (18,18)-(110,106)（宽 92、高 88），其余为外发光。
    // 绘制时把亮线框本体对齐格子（与普通框同尺寸，不再上下偏短或左右偏宽），外发光自然向四周溢出。
    private const float ActiveFrameImageSize = 128f;
    private const float ActiveFrameBodyLeft = 18f;
    private const float ActiveFrameBodyTop = 18f;
    private const float ActiveFrameBodyWidth = 92f;
    private const float ActiveFrameBodyHeight = 88f;
    private const int MaxSplitCacheEntries = 256;

    private readonly IMemApiIcon _icons;
    private readonly Dictionary<string, (string First, string Second)> _splitCache = new(StringComparer.Ordinal);

    public HotkeyIconSkin(IMemApiIcon icons) => _icons = icons;

    // 格子绘制返回结果：供调用方在不分配闭包的情况下直接叠加冷却与充能。
    internal readonly record struct TileDrawResult(bool Pressed, Vector2 IconMin, Vector2 IconMax);

    private readonly record struct BadgeMetrics(float FontSize, Vector2 Text, float PadX);

    // 框体贴图的对齐矩形（屏幕坐标）：由框体在子图内的区域映射到格子，整张子图含外发光与投影。
    internal readonly record struct FrameRect(Vector2 Min, Vector2 Max);

    // 禁用态永远不可交互；冷却中是否阻断点击由调用方按剩余冷却时长决定（短冷却保留误触保护与预输入的平衡）。
    internal static bool IsInteractive(bool enabled, bool clickBlocked) => enabled && !clickBlocked;

    // 只有可交互状态下的点击才算生效，禁用或点击被阻断时不触发回调、手型与按下动画。
    internal static bool IsClickAccepted(bool pressed, bool enabled, bool clickBlocked)
        => pressed && IsInteractive(enabled, clickBlocked);

    // 把框体贴图的不透明框体区域对齐到格子：普通/禁用框取 88×88 子图的 (2,0)-(86,84)，
    // 高亮框取 128×128 子图的 (18,18)-(110,106)；返回值是整张子图的绘制矩形，外发光与投影自然溢出格子。
    internal static FrameRect FrameRectFor(Vector2 drawMin, Vector2 drawMax, bool active)
    {
        var side = drawMax.X - drawMin.X;
        if (active)
        {
            var sx = side / ActiveFrameBodyWidth;
            var sy = side / ActiveFrameBodyHeight;
            var min = new Vector2(drawMin.X - ActiveFrameBodyLeft * sx, drawMin.Y - ActiveFrameBodyTop * sy);
            return new(min, min + new Vector2(ActiveFrameImageSize * sx, ActiveFrameImageSize * sy));
        }

        var frameMin = new Vector2(drawMin.X - side * FrameBodyLeft / FrameBodySize, drawMin.Y);
        var extent = side * FrameImageSize / FrameBodySize;
        return new(frameMin, frameMin + new Vector2(extent, extent));
    }

    // 默认图标本体的边长（屏幕像素）。
    internal static float TileSide => TileSideFor(OverlayLayoutLimits.DefaultIconSize);

    // 按指定逻辑边长计算当前 DPI 下的图标边长（屏幕像素）。
    internal static float TileSideFor(float logicalIconSize)
        => Math.Clamp(logicalIconSize, OverlayLayoutLimits.MinIconSize, OverlayLayoutLimits.MaxIconSize) * ImGuiHelpers.GlobalScale;

    // 一个格子的大小：有没有图标、键位多长都是同一个方块，整排才对得齐。
    internal static Vector2 CellSize(float logicalIconSize = OverlayLayoutLimits.DefaultIconSize)
    {
        var side = TileSideFor(logicalIconSize);
        return new Vector2(side, side);
    }

    // 画一个格子并返回是否被点及图标区域（便于调用方零分配叠加状态）。
    // unavailable 只影响不可用样式（冷却、未解锁或使用条件不满足）；clickBlocked 决定点击、手型与按下动画是否响应（禁用态始终不响应）。
    // allowFrameOverflow 仅在顶层浮层传 true 以放开窗口裁剪，嵌入卡片/滚动容器时保持默认裁剪。
    internal TileDrawResult Draw(string id, Vector2 cell, ImTextureID? icon, string? label, string badge, bool enabled,
        bool active, bool troubled, Vector4? face = null, bool unavailable = false, bool clickBlocked = false,
        bool allowFrameOverflow = false)
    {
        var buttonId = id.StartsWith("##", StringComparison.Ordinal) ? id : "##" + id;
        var pressed = ImGui.InvisibleButton(buttonId, cell);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        // 禁用（黑色禁用框）永远不可交互；不可用样式的点击是否阻断由上层按冷却阈值传入 clickBlocked。
        var interactive = IsInteractive(enabled, clickBlocked);
        if (hovered && interactive)
            UiMouse.Hand();
        var scale = ImGuiHelpers.GlobalScale;
        var rounding = TileRadius * scale;
        var drawList = ImGui.GetWindowDrawList();

        // 悬停、按下都是渐变；点一下整个格子先缩一点再弹回来。
        var itemId = ImGuiP.GetItemID();
        var hoverT = UiAnim.Toggle(itemId, hovered && interactive);
        var pressT = UiAnim.Toggle(itemId ^ 0x2545F491u, held && interactive, 0.06f);
        if (pressed && interactive)
            UiAnim.Kick(itemId);
        var grow = MathF.Round((UiAnim.Bounce(itemId) * 3f - pressT * 1.5f) * scale);
        var drawMin = min - new Vector2(grow, grow);
        var drawMax = max + new Vector2(grow, grow);

        var frame = icon.HasValue ? Frame(enabled, active) : null;
        var hasBadge = badge.Length > 0;
        var badgeMetrics = hasBadge ? MeasureBadge(badge, cell, scale, icon.HasValue) : default;
        if (icon is { } handle)
        {
            // 不可用或禁用的图标压暗并半透明；按住时逐渐压暗作为按下反馈。不可用样式优先于按下反馈，压过意图明确的灰。
            var shade = (uint)Math.Clamp(255f - 55f * pressT, 0f, 255f);
            var tint = unavailable || (!enabled && frame is null)
                ? MutedTint
                : 0xFF000000u | (shade << 16) | (shade << 8) | shade;
            // 图标铺满格子完整显示；框体贴图随后绘制在其上，底部投影已移到格子外，不会压在图标上透色。
            drawList.AddImageRounded(handle, drawMin, drawMax, Vector2.Zero, Vector2.One, ImGui.GetColorU32(tint), rounding); // 经 GetColorU32 才会跟着面板淡入淡出
        }
        else
        {
            var fill = face ?? UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hoverT);
            if (!enabled || unavailable)
                fill.W *= 0.6f;
            drawList.AddRectFilled(drawMin, drawMax, ImGui.GetColorU32(fill), rounding);
            if (!string.IsNullOrEmpty(label))
            {
                var covered = hasBadge
                    ? MathF.Max(0f, badgeMetrics.Text.Y + (2f * BadgePadY - BadgeOverhangY) * scale)
                    : 0f;
                DrawLabel(drawList, min, max - new Vector2(0f, covered), label, enabled && !unavailable, scale);
            }
        }

        if (frame is { } border)
        {
            var rect = FrameRectFor(drawMin, drawMax, active);
            // 高亮框保持完全不透明，亮度压到 95%，避免亮边过曝；普通/禁用框纯白。
            var frameColor = ImGui.GetColorU32(active ? 0xFFF2F2F2u : 0xFFFFFFFFu);
            // 顶层浮层需要让外发光与投影越过面板内边距，放开窗口裁剪；嵌入卡片/滚动容器保持窗口裁剪。
            if (allowFrameOverflow)
            {
                using var clip = ClipRectScope.FullScreen(drawList);
                drawList.AddImage(border.Handle, rect.Min, rect.Max, border.Uv0, border.Uv1, frameColor);
            }
            else
                drawList.AddImage(border.Handle, rect.Min, rect.Max, border.Uv0, border.Uv1, frameColor);
        }
        else if (icon.HasValue && !active)
            drawList.AddRect(drawMin, drawMax, ImGui.GetColorU32(UiColors.IslandBorder), rounding);

        if (troubled)
            drawList.AddRect(drawMin, drawMax, ImGui.GetColorU32(UiColors.Warning), rounding, ImDrawFlags.None, 1.5f * scale);
        else if (active && frame is null)
            drawList.AddRect(min, max, ImGui.GetColorU32(ImGuiCol.ButtonActive), rounding, ImDrawFlags.None, 2f * scale);

        if (hasBadge)
            DrawBadge(drawList, max, badge, enabled, scale, badgeMetrics);

        if (UiAutomationProbe.Enabled)
        {
            var rawId = id.StartsWith("##", StringComparison.Ordinal) ? id[2..] : id;
            UiAutomationProbe.RecordCustom(
                UiWidgetRole.HotkeyTile,
                $"{label ?? string.Empty}##{rawId}",
                min,
                max,
                ImGuiP.GetItemID(),
                hovered,
                held,
                ImGui.IsItemVisible(),
                enabled,
                isChecked: active,
                valueText: badge);
        }

        // 禁用或点击被阻断时点击不生效，也不触发按下动画与回调。
        return new(IsClickAccepted(pressed, enabled, clickBlocked), min, max);
    }

    // 没有图标的格子：把标签拆成上下两行小字居中；一行放不下就等比缩小，仍放不下则按格子裁掉。
    private void DrawLabel(ImDrawListPtr drawList, Vector2 min, Vector2 max, string label, bool enabled, float scale)
    {
        if (!_splitCache.TryGetValue(label, out var lines))
        {
            UiFont.SplitTwoLines(label, out var first, out var second);
            lines = (first, second);
            if (_splitCache.Count < MaxSplitCacheEntries)
                _splitCache[label] = lines;
        }

        var lineCount = lines.Second.Length == 0 ? 1 : 2;
        var size = MathF.Min(UiFont.SmallSize, (max.Y - min.Y) / (1f + (lineCount - 1) * LabelLineHeight));
        var room = max.X - min.X - LabelInset * 2f * scale;
        var widest = MathF.Max(UiFont.Measure(lines.First, size).X, lines.Second.Length == 0 ? 0f : UiFont.Measure(lines.Second, size).X);
        size = UiFont.FitSize(size, widest, room, MathF.Min(size, UiFont.SmallLogicalSize * scale) * LabelMinRatio);

        var lineHeight = size * LabelLineHeight;
        var top = min.Y + (max.Y - min.Y - lineHeight * lineCount) * 0.5f + (lineHeight - size) * 0.5f;
        var color = ImGui.GetColorU32(enabled ? UiColors.IslandText : UiColors.IslandText with { W = 0.5f });

        using (new ClipRectScope(drawList, min, max, true))
        {
            DrawCentered(drawList, min.X, max.X, top, lines.First, size, color);
            if (lineCount == 2)
                DrawCentered(drawList, min.X, max.X, top + lineHeight, lines.Second, size, color);
        }
    }

    private static void DrawCentered(ImDrawListPtr drawList, float left, float right, float y, string text, float size, uint color)
    {
        var width = UiFont.Measure(text, size).X;
        UiFont.Draw(drawList, new Vector2(MathF.Floor(left + (right - left - width) * 0.5f), MathF.Floor(y)), color, text, size);
    }

    private static BadgeMetrics MeasureBadge(string badge, Vector2 cell, float scale, bool hasIcon)
    {
        var maxHeight = cell.Y * 0.4f;
        // 冷却秒数居中占半格高，角标只用底部四分之一和伸出格子的空间。
        if (hasIcon)
            maxHeight = MathF.Min(maxHeight, cell.Y * 0.25f + (BadgeOverhangY - 2f * BadgePadY) * scale);
        var size = MathF.Min(UiFont.TinySize, maxHeight);
        var text = UiFont.Measure(badge, size);
        // 角标伸出格子的部分留给内边距，键位文字超出格宽时再缩小字号。
        if (text.X > cell.X)
        {
            size *= cell.X / text.X;
            text = UiFont.Measure(badge, size);
        }
        var padX = Math.Clamp((cell.X + BadgeOverhangX * scale - text.X) * 0.5f, 0f, BadgePadX * scale);
        return new BadgeMetrics(size, text, padX);
    }

    private static void DrawBadge(ImDrawListPtr drawList, Vector2 tileMax, string badge, bool enabled, float scale, BadgeMetrics metrics)
    {
        var badgeMax = new Vector2(MathF.Floor(tileMax.X + BadgeOverhangX * scale), MathF.Floor(tileMax.Y + BadgeOverhangY * scale));
        var badgeMin = new Vector2(
            MathF.Floor(badgeMax.X - metrics.Text.X - metrics.PadX * 2f),
            MathF.Floor(badgeMax.Y - metrics.Text.Y - BadgePadY * 2f * scale));
        drawList.AddRectFilled(badgeMin, badgeMax, ImGui.GetColorU32(UiColors.IslandSurface), BadgeRadius * scale);
        drawList.AddRect(badgeMin, badgeMax, ImGui.GetColorU32(UiColors.IslandLine), BadgeRadius * scale, ImDrawFlags.None, MathF.Max(1f, scale));
        var ink = enabled ? UiColors.IslandGrip : UiColors.IslandGrip with { W = 0.5f };
        UiFont.Draw(drawList, new Vector2(badgeMin.X + metrics.PadX, badgeMin.Y + BadgePadY * scale), ImGui.GetColorU32(ink), badge, metrics.FontSize);
    }

    // 国服 IconA_Frame 高清图集为 852×288。左上两格分别是普通和禁用框（88×88），
    // 右侧是高亮框（128×128，含 20px 外发光边距，中心框体与普通框同比例）。
    internal Sprite? Frame(bool enabled, bool active)
    {
        if (!_icons.TryGetGameTexture(FrameAtlas, out var atlas) || atlas is null)
            return null;
        var origin = active ? new Vector2(488, 8) : new Vector2(enabled ? 4 : 100, 4);
        var extent = new Vector2(active ? 128 : 88);
        var size = new Vector2(852, 288);
        return new Sprite(atlas.Handle, origin / size, (origin + extent) / size);
    }

    // IconA_ChargeIcon 的两行各有五格，第一行 0..4；本控件只展示 0..3。
    internal Sprite? ChargePip(int charges)
    {
        if ((uint)charges >= (uint)ChargeLabels.Length
            || !_icons.TryGetGameTexture(ChargeAtlas, out var atlas) || atlas is null)
            return null;
        var start = new Vector2(charges * 40 + 1, 1);
        var size = new Vector2(200, 80);
        return new Sprite(atlas.Handle, start / size, (start + new Vector2(38)) / size);
    }

    internal void DrawCharge(ImDrawListPtr drawList, int charges, Vector2 min, float side)
    {
        if ((uint)charges >= (uint)ChargeLabels.Length)
            return;
        var max = min + new Vector2(side);
        if (ChargePip(charges) is { } sprite)
        {
            drawList.AddImage(sprite.Handle, min, max, sprite.Uv0, sprite.Uv1, ImGui.GetColorU32(0xFFFFFFFFu));
            return;
        }

        // 图集加载中或模拟器没有游戏数据时，保留可读的充能数字。
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(0xE0201814u), side * 0.25f);
        var fontSize = MathF.Min(UiFont.TinySize, side);
        DrawCentered(drawList, min.X, max.X, min.Y + (side - fontSize) * 0.5f, ChargeLabels[charges], fontSize,
            ImGui.GetColorU32(charges == 0 ? UiColors.Warning : UiColors.IslandText));
    }
}
