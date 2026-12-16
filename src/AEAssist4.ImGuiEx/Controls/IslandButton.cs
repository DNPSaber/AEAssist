using System.Numerics;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>浮岛图标按钮上的矢量图形（直接用线和面画，不依赖图标字体）。</summary>
public enum IslandGlyph
{
    /// <summary>暂停：两条竖杠。</summary>
    Pause,

    /// <summary>运行：朝右的三角。</summary>
    Play,

    /// <summary>停止：方块。</summary>
    Stop,

    /// <summary>全部设置：三条横线。</summary>
    Menu,

    /// <summary>关闭：叉。</summary>
    Close,

    /// <summary>恢复默认：带箭头的圆弧。</summary>
    Reset,

    /// <summary>搜索：放大镜。</summary>
    Search,

    /// <summary>收起：朝左的尖角。</summary>
    ChevronLeft,

    /// <summary>展开：朝右的尖角。</summary>
    ChevronRight,

    /// <summary>GitHub 徽标。</summary>
    GitHub,

    /// <summary>Discord 徽标。</summary>
    Discord,

    /// <summary>赞助（闪电徽标）。</summary>
    Sponsor,

    /// <summary>外链箭头。</summary>
    ExternalLink,

    /// <summary>闪电：动作使用与控制。</summary>
    Bolt,

    /// <summary>烧瓶：道具使用与控制。</summary>
    Flask,

    /// <summary>手掌：动作拦截与停手控制。</summary>
    Hand,

    /// <summary>心形：治疗与恢复控制。</summary>
    Heart,

    /// <summary>安卡十字：复活使用与控制。</summary>
    Ankh,
}

/// <summary>浮岛文字按钮的样式。</summary>
public enum IslandButtonKind
{
    /// <summary>次级胶囊按钮：暗底、大圆角。</summary>
    Chip,

    /// <summary>带对勾的开关按钮：暗底细描边，开着时左侧有对勾。</summary>
    Check,

    /// <summary>描边按钮：强调色描边、无底色。</summary>
    Outline,

    /// <summary>主按钮：强调色实心底、深色粗体字。</summary>
    Primary,

    /// <summary>下拉按钮：暗底细描边，配合右侧小三角使用。</summary>
    Select,

    /// <summary>页签：选中时强调色实心底、深色粗体字，未选中时暗底。</summary>
    Tab,

    /// <summary>文字按钮：没有底色和描边，弱化文字。</summary>
    Ghost,

    /// <summary>细描边按钮：无底色、灰色描边；选中时描边与文字换成强调色。</summary>
    Bordered,
}

/// <summary>
/// 浮岛风格的按钮：状态胶囊、快捷面板与设置抽屉上的图标按钮和文字按钮。尺寸取自设计稿，全部按界面缩放换算。
/// </summary>
public static class IslandButton
{
    /// <summary>图标按钮默认边长（逻辑像素）。</summary>
    public const float IconSide = 32f;

    private const float IconRadius = 8f;
    private const float CheckMarkWidth = 10f;
    private const float ChevronWidth = 8f;
    private const float LinkGlyphSide = 14f;
    private const float LinkExternalSide = 11f;
    private const float InnerGap = 5f;

    /// <summary>纯函数：某种文字按钮的内边距与圆角（逻辑像素）。</summary>
    public static void Metrics(IslandButtonKind kind, out float padX, out float padY, out float radius)
    {
        switch (kind)
        {
            case IslandButtonKind.Chip:
                padX = 12f; padY = 5f; radius = 14f;
                break;
            case IslandButtonKind.Primary:
                padX = 14f; padY = 7f; radius = 8f;
                break;
            case IslandButtonKind.Select:
            case IslandButtonKind.Tab:
                padX = 12f; padY = 5f; radius = 8f;
                break;
            case IslandButtonKind.Ghost:
                padX = 2f; padY = 5f; radius = 8f;
                break;
            default:
                padX = 10f; padY = 5f; radius = 8f;
                break;
        }
    }

    /// <summary>纯函数：文字按钮的尺寸（<paramref name="textSize"/> 为屏幕像素）。对勾按钮无论开关都留出对勾的位置，切换时宽度不跳。</summary>
    public static Vector2 ComputeSize(Vector2 textSize, IslandButtonKind kind, bool chevron, float scale)
    {
        Metrics(kind, out var padX, out var padY, out _);
        var extra = 0f;
        if (kind == IslandButtonKind.Check)
            extra += CheckMarkWidth + InnerGap;
        if (chevron)
            extra += ChevronWidth + InnerGap;
        return new Vector2(textSize.X + (padX * 2f + extra) * scale, textSize.Y + padY * 2f * scale);
    }

    /// <summary>按当前字体量出某个文字按钮的尺寸（屏幕像素），用于先算宽度再靠右排。</summary>
    public static Vector2 Measure(string label, IslandButtonKind kind, bool chevron = false)
        => ComputeSize(ImGui.CalcTextSize(UiText.VisibleSpan(label)), kind, chevron, ImGuiHelpers.GlobalScale);

    /// <summary>纯函数：外链按钮的尺寸（<paramref name="textSize"/> 为屏幕像素）。</summary>
    public static Vector2 ComputeLinkSize(Vector2 textSize, bool hasLeadingGlyph, bool showExternalArrow, float scale)
    {
        const float PadX = 12f;
        const float PadY = 6f;
        var extra = 0f;
        if (hasLeadingGlyph)
            extra += LinkGlyphSide + InnerGap + 2f;
        if (showExternalArrow)
            extra += InnerGap + LinkExternalSide;
        return new Vector2(textSize.X + (PadX * 2f + extra) * scale, textSize.Y + PadY * 2f * scale);
    }

    /// <summary>按当前字体量出外链按钮的尺寸（屏幕像素）。</summary>
    public static Vector2 MeasureLink(string label, bool hasLeadingGlyph = true, bool showExternalArrow = true)
        => ComputeLinkSize(ImGui.CalcTextSize(UiText.VisibleSpan(label)), hasLeadingGlyph, showExternalArrow, ImGuiHelpers.GlobalScale);

    /// <summary>
    /// 画一个带矢量图标与可选外链箭头的浮岛链接按钮；返回本帧是否被点击。
    /// 传 <paramref name="tintColor"/> 时在暗底上柔和染色并带微弱强调边框，适合品牌入口（如 Discord）。
    /// </summary>
    public static bool Link(string id, string label, IslandGlyph leadingGlyph, Vector4? tintColor = null,
        bool showExternalArrow = true, float rowHeight = 0f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var visible = UiText.VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var size = ComputeLinkSize(textSize, hasLeadingGlyph: true, showExternalArrow, scale);

        var pressed = ImGui.InvisibleButton(id, new Vector2(size.X, MathF.Max(size.Y, rowHeight)));
        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        var held = ImGui.IsItemActive();
        if (hovered)
            UiMouse.Hand();

        var min = new Vector2(itemMin.X, MathF.Floor(itemMin.Y + (itemMax.Y - itemMin.Y - size.Y) * 0.5f));
        var max = min + size;
        var drawList = ImGui.GetWindowDrawList();
        var itemId = ImGui.GetID(id);
        var hover = UiAnim.Toggle(itemId, hovered);
        var press = UiAnim.Toggle(itemId ^ 0x2545F491u, held, 0.06f);
        if (pressed)
            UiAnim.Kick(itemId);
        var squash = MathF.Round((UiAnim.Bounce(itemId) * 2.5f - press) * scale);
        var fillMin = min - new Vector2(squash, squash);
        var fillMax = max + new Vector2(squash, squash);
        var rounding = IconRadius * scale;
        var line = MathF.Max(1f, scale);

        var baseFill = tintColor is { } tint
            ? UiColors.Mix(UiColors.IslandTile, tint with { W = 1f }, 0.24f)
            : UiColors.IslandTile;
        var hoverFill = tintColor is { } hoverTint
            ? UiColors.Mix(UiColors.IslandTileHovered, hoverTint with { W = 1f }, 0.36f)
            : UiColors.IslandTileHovered;
        var fill = held
            ? UiColors.Mix(hoverFill, UiColors.IslandSurface, 0.18f)
            : UiColors.Mix(baseFill, hoverFill, hover);
        var borderBase = tintColor is { } borderTint
            ? UiColors.Mix(UiColors.IslandLine, borderTint with { W = 1f }, 0.45f)
            : UiColors.IslandLine;
        var borderHover = tintColor is { } activeTint ? activeTint with { W = 1f } : UiColors.Accent();
        var border = UiColors.Mix(borderBase, borderHover, hover);

        drawList.AddRectFilled(fillMin, fillMax, ImGui.GetColorU32(fill), rounding);
        drawList.AddRect(fillMin, fillMax, ImGui.GetColorU32(border), rounding, ImDrawFlags.None, line);

        var inkColor = ImGui.GetColorU32(UiColors.IslandText);
        var mutedInk = ImGui.GetColorU32(UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, hover));
        var centerY = (min.Y + max.Y) * 0.5f;
        var x = min.X + 12f * scale;

        var leadingCenter = new Vector2(x + LinkGlyphSide * 0.5f * scale, centerY);
        DrawGlyph(drawList, leadingGlyph, leadingCenter, scale * 0.92f, inkColor);
        x += (LinkGlyphSide + InnerGap + 2f) * scale;

        var textPos = new Vector2(MathF.Floor(x), MathF.Floor(centerY - textSize.Y * 0.5f));
        UiFont.Text(drawList, textPos, inkColor, visible);

        if (showExternalArrow)
        {
            var arrowCenter = new Vector2(textPos.X + textSize.X + (InnerGap + LinkExternalSide * 0.5f) * scale, centerY);
            DrawGlyph(drawList, IslandGlyph.ExternalLink, arrowCenter, scale * 0.80f, mutedInk);
        }

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, $"{label}{id}");
        return pressed;
    }

    /// <summary>
    /// 画一个图标按钮；返回本帧是否被点击。<paramref name="filled"/> 为 true 时带暗色底，否则只在悬停时出底。
    /// 给了 <paramref name="hoverColor"/> 时，悬停期间图形与底色染上这个颜色（暂停染琥珀、停止染红），点之前就看得出会变成什么状态。
    /// </summary>
    public static bool Icon(string id, IslandGlyph glyph, bool filled, string label, bool enabled = true, float sideLogical = IconSide, Vector4? hoverColor = null)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var size = new Vector2(sideLogical * scale);
        var pressed = ImGui.InvisibleButton(id, size) && enabled;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        if (hovered)
            UiMouse.Hand();
        var drawList = ImGui.GetWindowDrawList();
        // 悬停底色匀速淡入淡出，不一帧跳变。
        var itemId = ImGui.GetID(id);
        var hover = UiAnim.Toggle(itemId, hovered);
        // 点一下：底色与图形先缩一点再弹回来；按住时略微缩进。
        if (pressed)
            UiAnim.Kick(itemId);
        var bounce = UiAnim.Bounce(itemId);
        var press = UiAnim.Toggle(itemId ^ 0x2545F491u, held, 0.06f);
        var squash = MathF.Round((bounce * 2.5f - press) * scale);

        if (filled || hover > 0f)
        {
            var fill = UiColors.Mix(UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover), UiColors.IslandChipOffHovered, press);
            if (!filled)
                fill.W *= hover;
            if (hoverColor is { } tint)
                fill = UiColors.Mix(fill, tint with { W = fill.W }, 0.26f * hover);
            drawList.AddRectFilled(min - new Vector2(squash, squash), max + new Vector2(squash, squash), ImGui.GetColorU32(fill), IconRadius * scale);
        }

        var ink = filled ? UiColors.IslandText : UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, hover);
        if (hoverColor is { } inkTint)
            ink = UiColors.Mix(ink, inkTint with { W = 1f }, hover);
        if (!enabled)
            ink.W *= 0.4f;
        // 小号图标按钮（如 26 的恢复按钮）里的图形跟着按钮等比缩小。
        DrawGlyph(drawList, glyph, (min + max) * 0.5f, scale * MathF.Min(1f, sideLogical / IconSide + 0.1f) * (1f + 0.22f * bounce - 0.08f * press), ImGui.GetColorU32(ink));

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, $"{label}{id}");
        return pressed;
    }

    /// <summary>
    /// 画一个文字按钮；返回本帧是否被点击。<paramref name="rowHeight"/> 大于 0 时按钮占这么高的一行并在其中垂直居中
    /// （屏幕像素），用于和图标按钮排在同一行。
    /// </summary>
    public static bool Draw(string id, string label, IslandButtonKind kind, Vector4 accentColor, bool isOn = false,
        bool chevron = false, float rowHeight = 0f, bool enabled = true, float chevronTurn = 0f)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var visible = UiText.VisibleSpan(label);
        var textSize = ImGui.CalcTextSize(visible);
        var size = ComputeSize(textSize, kind, chevron, scale);
        Metrics(kind, out var padX, out _, out var radius);

        var pressed = ImGui.InvisibleButton(id, new Vector2(size.X, MathF.Max(size.Y, rowHeight))) && enabled;
        var itemMin = ImGui.GetItemRectMin();
        var itemMax = ImGui.GetItemRectMax();
        var hovered = enabled && ImGui.IsItemHovered();
        var held = enabled && ImGui.IsItemActive();
        if (hovered)
            UiMouse.Hand();
        var min = new Vector2(itemMin.X, MathF.Floor(itemMin.Y + (itemMax.Y - itemMin.Y - size.Y) * 0.5f));
        var max = min + size;
        var drawList = ImGui.GetWindowDrawList();
        var accent = accentColor with { W = 1f };
        var rounding = radius * scale;
        var line = MathF.Max(1f, scale);
        // 悬停与选中都匀速过渡：hover 是悬停进度，on 是"开 / 选中"进度。
        var itemId = ImGui.GetID(id);
        var hover = UiAnim.Toggle(itemId, hovered);
        var on = UiAnim.Toggle(itemId ^ 0x9E3779B9u, isOn, UiAnim.StateSeconds);

        // 点一下：底色先缩一点再弹回来；按住时略微缩进。文字不跟着动，免得抖。
        if (pressed)
            UiAnim.Kick(itemId);
        var squash = MathF.Round((UiAnim.Bounce(itemId) * 2.5f - UiAnim.Toggle(itemId ^ 0x2545F491u, held, 0.06f)) * scale);
        var fillMin = min - new Vector2(squash, squash);
        var fillMax = max + new Vector2(squash, squash);

        Vector4 ink;
        var solid = kind == IslandButtonKind.Primary || (kind == IslandButtonKind.Tab && (isOn || on > 0f));
        if (solid)
        {
            var fill = UiColors.ReadableFill(accent, out ink);
            if (held) fill = UiColors.Mix(fill, UiColors.IslandSurface, 0.15f);
            else fill = UiColors.Mix(fill, UiColors.IslandText, 0.12f * hover);
            if (kind == IslandButtonKind.Tab)
            {
                // 页签切换：底色从暗底过渡到强调色，字色跟着走。
                fill = UiColors.Mix(UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover), fill, on);
                ink = UiColors.Mix(UiColors.IslandText, ink, on);
            }

            drawList.AddRectFilled(fillMin, fillMax, ImGui.GetColorU32(fill), rounding);
        }
        else
        {
            switch (kind)
            {
                case IslandButtonKind.Outline:
                    if (hover > 0f || held)
                        drawList.AddRectFilled(fillMin, fillMax, ImGui.GetColorU32(accent with { W = held ? 0.22f : 0.12f * hover }), rounding);
                    drawList.AddRect(fillMin, fillMax, ImGui.GetColorU32(accent), rounding, ImDrawFlags.None, line);
                    ink = UiColors.Mix(accent, UiColors.IslandText, 0.35f);
                    break;
                case IslandButtonKind.Bordered:
                    if (hover > 0f || held)
                        drawList.AddRectFilled(fillMin, fillMax, ImGui.GetColorU32(UiColors.IslandTile with { W = held ? 1f : hover }), rounding);
                    drawList.AddRect(fillMin, fillMax, ImGui.GetColorU32(UiColors.Mix(UiColors.IslandLine, accent, on)), rounding, ImDrawFlags.None, line);
                    ink = UiColors.Mix(UiColors.IslandGrip, UiColors.Mix(accent, UiColors.IslandText, 0.35f), on);
                    break;
                case IslandButtonKind.Ghost:
                    ink = held ? UiColors.IslandText : UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, hover);
                    break;
                default:
                {
                    var fill = held ? UiColors.IslandChipOffHovered : UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover);
                    drawList.AddRectFilled(fillMin, fillMax, ImGui.GetColorU32(fill), rounding);
                    if (kind is IslandButtonKind.Check or IslandButtonKind.Select)
                        drawList.AddRect(fillMin, fillMax, ImGui.GetColorU32(UiColors.IslandLine), rounding, ImDrawFlags.None, line);
                    ink = kind == IslandButtonKind.Check ? UiColors.Mix(UiColors.IslandGrip, UiColors.IslandText, on) : UiColors.IslandText;
                    break;
                }
            }
        }

        if (!enabled)
            ink.W *= 0.45f;
        var inkColor = ImGui.GetColorU32(ink);
        var x = min.X + padX * scale;
        var centerY = (min.Y + max.Y) * 0.5f;
        if (kind == IslandButtonKind.Check)
        {
            if (on > 0f)
            {
                // 对勾：两段折线，按"开"的进度一笔画出来（先短的一段，再长的一段）。
                var w = CheckMarkWidth * scale;
                var a = new Vector2(x, centerY);
                var b = new Vector2(x + w * 0.38f, centerY + w * 0.36f);
                var c = new Vector2(x + w, centerY - w * 0.4f);
                var thickness = 1.6f * scale;
                var first = Math.Clamp(on / 0.4f, 0f, 1f);
                var second = Math.Clamp((on - 0.4f) / 0.6f, 0f, 1f);
                drawList.AddLine(a, Vector2.Lerp(a, b, first), inkColor, thickness);
                if (second > 0f)
                    drawList.AddLine(b, Vector2.Lerp(b, c, second), inkColor, thickness);
            }

            x += (CheckMarkWidth + InnerGap) * scale;
        }

        var textPos = new Vector2(MathF.Floor(x), MathF.Floor(centerY - textSize.Y * 0.5f));
        UiFont.Text(drawList, textPos, inkColor, visible);

        if (chevron)
        {
            // 朝下的小三角；chevronTurn 从 0 到 1 时绕自己的中心转半圈变成朝上（面板展开时用）。
            var w = ChevronWidth * scale;
            var pivot = new Vector2(textPos.X + textSize.X + InnerGap * scale + w * 0.5f, centerY);
            var angle = MathF.PI * Math.Clamp(chevronTurn, 0f, 1f);
            var cos = MathF.Cos(angle);
            var sin = MathF.Sin(angle);
            drawList.AddTriangleFilled(
                pivot + Turn(new Vector2(-w * 0.5f, -w * 0.25f), cos, sin),
                pivot + Turn(new Vector2(w * 0.5f, -w * 0.25f), cos, sin),
                pivot + Turn(new Vector2(0f, w * 0.3f), cos, sin),
                inkColor);
        }

        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, $"{label}{id}", isChecked: isOn);
        return pressed;
    }

    private static Vector2 Turn(Vector2 offset, float cos, float sin)
        => new(offset.X * cos - offset.Y * sin, offset.X * sin + offset.Y * cos);

    /// <summary>在指定中心画一个图形（供搜索框这类非按钮的地方复用）。</summary>
    public static void DrawGlyph(ImDrawListPtr drawList, IslandGlyph glyph, Vector2 center, float scale, uint color)
    {
        var thickness = 1.6f * scale;
        switch (glyph)
        {
            case IslandGlyph.Pause:
            {
                var half = new Vector2(1.75f * scale, 6f * scale);
                var offset = new Vector2(3.5f * scale, 0f);
                drawList.AddRectFilled(center - offset - half, center - offset + half, color, scale);
                drawList.AddRectFilled(center + offset - half, center + offset + half, color, scale);
                break;
            }
            case IslandGlyph.Play:
                drawList.AddTriangleFilled(
                    center + new Vector2(-4f, -6f) * scale,
                    center + new Vector2(-4f, 6f) * scale,
                    center + new Vector2(6.5f, 0f) * scale,
                    color);
                break;
            case IslandGlyph.Stop:
            {
                var half = new Vector2(5.5f * scale);
                drawList.AddRectFilled(center - half, center + half, color, 1.5f * scale);
                break;
            }
            case IslandGlyph.ChevronLeft:
            case IslandGlyph.ChevronRight:
            {
                var side = glyph == IslandGlyph.ChevronLeft ? -1f : 1f;
                var tip = center + new Vector2(2.5f * side, 0f) * scale;
                drawList.AddLine(center + new Vector2(-2.5f * side, -5f) * scale, tip, color, thickness);
                drawList.AddLine(center + new Vector2(-2.5f * side, 5f) * scale, tip, color, thickness);
                break;
            }
            case IslandGlyph.Close:
            {
                var reach = 5f * scale;
                drawList.AddLine(center + new Vector2(-reach, -reach), center + new Vector2(reach, reach), color, thickness);
                drawList.AddLine(center + new Vector2(-reach, reach), center + new Vector2(reach, -reach), color, thickness);
                break;
            }
            case IslandGlyph.Reset:
            {
                // 逆时针的四分之三圆弧，缺口在左上，弧的起点带一个箭头。
                var radius = 6f * scale;
                const float Start = -MathF.PI * 0.75f;
                drawList.PathArcTo(center, radius, Start, Start + MathF.PI * 1.5f, 20);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                var tip = center + new Vector2(MathF.Cos(Start), MathF.Sin(Start)) * radius;
                drawList.AddTriangleFilled(
                    tip + new Vector2(-3.6f, -0.4f) * scale,
                    tip + new Vector2(1.6f, -3.4f) * scale,
                    tip + new Vector2(1.4f, 2.6f) * scale,
                    color);
                break;
            }
            case IslandGlyph.Search:
            {
                var lens = center + new Vector2(-1.5f, -1.5f) * scale;
                drawList.AddCircle(lens, 5f * scale, color, 20, thickness);
                drawList.AddLine(lens + new Vector2(3.6f, 3.6f) * scale, lens + new Vector2(7.5f, 7.5f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.GitHub:
            {
                var head = center + new Vector2(0f, 0.6f) * scale;
                drawList.AddCircleFilled(head, 4.6f * scale, color, 20);
                drawList.AddTriangleFilled(
                    center + new Vector2(-4.0f, -1.5f) * scale,
                    center + new Vector2(-4.4f, -5.8f) * scale,
                    center + new Vector2(-1.0f, -3.4f) * scale,
                    color);
                drawList.AddTriangleFilled(
                    center + new Vector2(4.0f, -1.5f) * scale,
                    center + new Vector2(4.4f, -5.8f) * scale,
                    center + new Vector2(1.0f, -3.4f) * scale,
                    color);
                drawList.AddRectFilled(
                    center + new Vector2(-2.4f, 3.2f) * scale,
                    center + new Vector2(2.4f, 6.4f) * scale,
                    color,
                    1.6f * scale);
                break;
            }
            case IslandGlyph.Discord:
            {
                var min = center + new Vector2(-6.2f, -4.2f) * scale;
                var max = center + new Vector2(6.2f, 4.6f) * scale;
                drawList.AddRect(min, max, color, 3.4f * scale, ImDrawFlags.None, thickness);
                drawList.AddCircleFilled(center + new Vector2(-2.2f, 0.3f) * scale, 1.35f * scale, color, 12);
                drawList.AddCircleFilled(center + new Vector2(2.2f, 0.3f) * scale, 1.35f * scale, color, 12);
                break;
            }
            case IslandGlyph.Sponsor:
            {
                drawList.AddTriangleFilled(
                    center + new Vector2(1.2f, -6.2f) * scale,
                    center + new Vector2(-4.4f, 0.8f) * scale,
                    center + new Vector2(0.6f, 0.8f) * scale,
                    color);
                drawList.AddTriangleFilled(
                    center + new Vector2(-1.2f, 6.2f) * scale,
                    center + new Vector2(4.4f, -0.8f) * scale,
                    center + new Vector2(-0.6f, -0.8f) * scale,
                    color);
                break;
            }
            case IslandGlyph.ExternalLink:
            {
                var left = center.X - 4.5f * scale;
                var right = center.X + 4.5f * scale;
                var top = center.Y - 4.5f * scale;
                var bottom = center.Y + 4.5f * scale;
                drawList.AddLine(new Vector2(center.X - 0.5f * scale, top + 1.0f * scale), new Vector2(left, top + 1.0f * scale), color, thickness);
                drawList.AddLine(new Vector2(left, top + 1.0f * scale), new Vector2(left, bottom), color, thickness);
                drawList.AddLine(new Vector2(left, bottom), new Vector2(right - 1.0f * scale, bottom), color, thickness);
                drawList.AddLine(new Vector2(right - 1.0f * scale, bottom), new Vector2(right - 1.0f * scale, center.Y + 0.5f * scale), color, thickness);
                var tip = new Vector2(right, top);
                drawList.AddLine(center + new Vector2(-0.8f, 0.8f) * scale, tip, color, thickness);
                drawList.AddLine(tip, tip + new Vector2(-4.2f, 0f) * scale, color, thickness);
                drawList.AddLine(tip, tip + new Vector2(0f, 4.2f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.Bolt:
            {
                drawList.AddTriangleFilled(
                    center + new Vector2(1.2f, -6.0f) * scale,
                    center + new Vector2(-4.2f, 0.6f) * scale,
                    center + new Vector2(0.8f, 0.6f) * scale,
                    color);
                drawList.AddTriangleFilled(
                    center + new Vector2(-0.8f, -0.4f) * scale,
                    center + new Vector2(4.2f, -0.4f) * scale,
                    center + new Vector2(-1.2f, 6.0f) * scale,
                    color);
                break;
            }
            case IslandGlyph.Flask:
            {
                drawList.AddLine(center + new Vector2(-2.2f, -5.5f) * scale, center + new Vector2(2.2f, -5.5f) * scale, color, thickness);
                drawList.PathLineTo(center + new Vector2(-1.4f, -5.2f) * scale);
                drawList.PathLineTo(center + new Vector2(-1.4f, -1.6f) * scale);
                drawList.PathLineTo(center + new Vector2(-5.2f, 4.6f) * scale);
                drawList.PathLineTo(center + new Vector2(-4.4f, 5.6f) * scale);
                drawList.PathLineTo(center + new Vector2(4.4f, 5.6f) * scale);
                drawList.PathLineTo(center + new Vector2(5.2f, 4.6f) * scale);
                drawList.PathLineTo(center + new Vector2(1.4f, -1.6f) * scale);
                drawList.PathLineTo(center + new Vector2(1.4f, -5.2f) * scale);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                drawList.AddTriangleFilled(
                    center + new Vector2(-3.6f, 4.4f) * scale,
                    center + new Vector2(3.6f, 4.4f) * scale,
                    center + new Vector2(0f, 1.4f) * scale,
                    color);
                break;
            }
            case IslandGlyph.Hand:
            {
                drawList.AddRectFilled(
                    center + new Vector2(-3.4f, -0.6f) * scale,
                    center + new Vector2(3.4f, 5.2f) * scale,
                    color,
                    2.0f * scale);
                var fingerThick = 1.45f * scale;
                drawList.AddLine(center + new Vector2(-2.6f, -0.2f) * scale, center + new Vector2(-2.6f, -4.4f) * scale, color, fingerThick);
                drawList.AddLine(center + new Vector2(-0.85f, -0.2f) * scale, center + new Vector2(-0.85f, -5.6f) * scale, color, fingerThick);
                drawList.AddLine(center + new Vector2(0.9f, -0.2f) * scale, center + new Vector2(0.9f, -5.2f) * scale, color, fingerThick);
                drawList.AddLine(center + new Vector2(2.65f, -0.2f) * scale, center + new Vector2(2.65f, -3.8f) * scale, color, fingerThick);
                drawList.AddLine(center + new Vector2(-3.2f, 2.2f) * scale, center + new Vector2(-5.2f, 0.2f) * scale, color, fingerThick);
                break;
            }
            case IslandGlyph.Heart:
            {
                var r = 2.6f * scale;
                drawList.AddCircleFilled(center + new Vector2(-2.2f, -1.8f) * scale, r, color, 16);
                drawList.AddCircleFilled(center + new Vector2(2.2f, -1.8f) * scale, r, color, 16);
                drawList.AddTriangleFilled(
                    center + new Vector2(-4.7f, -0.9f) * scale,
                    center + new Vector2(4.7f, -0.9f) * scale,
                    center + new Vector2(0f, 5.2f) * scale,
                    color);
                break;
            }
            case IslandGlyph.Ankh:
            {
                drawList.AddCircle(center + new Vector2(0f, -2.6f) * scale, 2.4f * scale, color, 20, thickness);
                drawList.AddLine(center + new Vector2(0f, -0.2f) * scale, center + new Vector2(0f, 5.6f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(-3.6f, 1.5f) * scale, center + new Vector2(3.6f, 1.5f) * scale, color, thickness);
                break;
            }
            default:
            {
                var halfWidth = 7f * scale;
                for (var line = -1; line <= 1; line++)
                {
                    var y = center.Y + line * 5f * scale;
                    drawList.AddLine(new Vector2(center.X - halfWidth, y), new Vector2(center.X + halfWidth, y), color, thickness);
                }

                break;
            }
        }
    }
}
