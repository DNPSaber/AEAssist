using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.CombatRoutine;

// 贴地身位提示绘在窗口下方，不创建可拦截鼠标的 ImGui 窗口。
[Service(typeof(IUiOverlayRenderer))]
internal sealed class MeleePositionalOverlay(CombatRoutineService combat, Configuration configuration) : IUiOverlayRenderer
{
    internal const int Segments = 24;
    private const float SectorExtension = 3.5f;

    public void Draw()
    {
        // 禁用 PVP：PVP 地图中隐藏所有游戏内浮层，只保留主窗口与恢复图标（默认开启）。
        if (configuration.ShouldDisableInPvp(combat.IsPvpArea))
            return;

        if (!configuration.CombatRoutine.ShowMeleePositionalIndicator
            || (combat.PositionalGuides is null && combat.PositionalHint is null))
            return;

        var style = configuration.CombatRoutine.MeleePositionalStyle;
        var viewport = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList(viewport);
        var scale = ImGuiHelpers.GlobalScale;
        DrawIndicators(draw, viewport.Pos, scale, combat.PositionalGuides, combat.PositionalHint, style);
    }

    // 先画距离圈，再画身位提示；最后标出玩家坐标，避免不透明的扇形遮住判定点。
    /// <summary>绘制目标攻击范围圈、长臂猿范围圈、身位提示与玩家判定点。</summary>
    /// <param name="draw">目标 ImGui 绘制列表。</param>
    /// <param name="origin">视口原点偏移。</param>
    /// <param name="scale">UI 缩放系数。</param>
    /// <param name="guides">当帧范围圈与判定点快照。</param>
    /// <param name="positional">当帧身位提示。</param>
    /// <param name="style">当前身位提示样式。</param>
    internal static void DrawIndicators(ImDrawListPtr draw, Vector2 origin, float scale,
        MeleePositionalGuides? guides, MeleePositionalHint? positional, MeleePositionalStyle style)
    {
        if (guides is { Target: { } target } rings)
        {
            DrawGuideRing(draw, origin, scale, in rings, target, rings.AttackRadius, style.AttackRange);
            if (style.HasGibbonRange)
                DrawGuideRing(draw, origin, scale, in rings, target,
                    GibbonRangeRadius(rings.AttackRadius, style.GibbonRangeExtraDistance), style.GibbonRange);
        }

        if (positional is { } hint)
            for (var i = 0; i < hint.SectorCount; i++)
                DrawSector(draw, origin, scale, in hint, i, style);

        if (!style.PlayerPoint.Enabled || guides is not { Player: { } player } marker
            || !marker.Projection.TryProject(player, out var point))
            return;

        var tint = ResolvePlayerPointTint(style, in marker, player);
        if (tint.W <= 0f)
            return;

        var radius = (1f + style.PlayerPoint.Thickness) * scale;
        draw.AddCircleFilled(point + origin, radius + scale, ShadowColor(tint.W), 16);
        draw.AddCircleFilled(point + origin, radius, ImGui.GetColorU32(tint), 16);
    }

    /// <summary>计算长臂猿范围圈的绘制半径。</summary>
    /// <param name="attackRadius">目标攻击范围圈半径。</param>
    /// <param name="extraDistance">长臂猿额外增加的距离。</param>
    internal static float GibbonRangeRadius(float attackRadius, float extraDistance) => attackRadius + extraDistance;

    /// <summary>按玩家所在范围圈决定判定点颜色，保留判定点自身不透明度。</summary>
    /// <param name="style">当前身位提示样式。</param>
    /// <param name="guides">当帧范围圈与判定点快照。</param>
    /// <param name="player">玩家世界坐标。</param>
    internal static Vector4 ResolvePlayerPointTint(MeleePositionalStyle style, in MeleePositionalGuides guides, Vector3 player)
    {
        var point = style.PlayerPoint.Tint();
        if (!style.PlayerPointAutoColor || guides.Target is not { } target)
            return point;

        var distance = Vector2.Distance(new Vector2(player.X, player.Z), new Vector2(target.X, target.Z));
        var color = point;
        if (style.HasGibbonRange
            && distance <= GibbonRangeRadius(guides.AttackRadius, style.GibbonRangeExtraDistance))
            color = style.GibbonRange.Tint();
        if (style.AttackRange.Enabled && distance <= guides.AttackRadius)
            color = style.AttackRange.Tint();

        return color with { W = point.W };
    }

    private static void DrawGuideRing(ImDrawListPtr draw, Vector2 origin, float scale, in MeleePositionalGuides guides,
        Vector3 target, float radius, MeleePositionalPen pen)
    {
        if (!pen.Enabled || radius <= 0f)
            return;

        var tint = pen.Tint();
        if (tint.W <= 0f)
            return;

        const int segments = 4 * Segments;
        var shadow = ShadowColor(tint.W);
        var edge = ImGui.GetColorU32(tint);
        Span<Vector2> points = stackalloc Vector2[segments + 1];
        var count = 0;
        for (var i = 0; i <= segments; i++)
        {
            var direction = Geometry.Direction(MathF.Tau * (i % segments) / segments);
            if (guides.Projection.TryProject(target + radius * direction, out var point, out _))
            {
                points[count++] = point + origin;
                continue;
            }

            StrokeArc(draw, points[..count], shadow, edge, pen.Thickness, scale);
            count = 0;
        }

        StrokeArc(draw, points[..count], shadow, edge, pen.Thickness, scale);
    }

    private static void DrawSector(ImDrawListPtr draw, Vector2 origin, float scale, in MeleePositionalHint hint, int sector,
        MeleePositionalStyle style)
    {
        var tint = style.Tint(hint.Aligned);
        var opacity = style.Opacity(hint.Aligned);
        var edge = ImGui.GetColorU32(tint);
        var fill = ImGui.GetColorU32(tint with { W = opacity });
        var shadow = ShadowColor(tint.W);
        var borderTint = style.Border.Enabled ? style.Border.Tint() : tint;
        var border = ImGui.GetColorU32(borderTint);
        var borderShadow = ShadowColor(borderTint.W);
        var borderThickness = style.Border.Enabled ? style.Border.Thickness : style.LineThickness;
        var (inner, outer, fillRadius, markerRadius, showArcProgress) =
            GeometryFor(style.Mode, hint.Radius, style.SizeScale, hint.Progress);
        var isSector = style.Mode == MeleePositionalMode.Sector;
        var facing = hint.SectorFacing(sector);
        Span<Vector2> innerArc = stackalloc Vector2[Segments + 1];
        Span<Vector2> outerArc = stackalloc Vector2[Segments + 1];
        Span<bool> valid = stackalloc bool[Segments + 1];
        var center = Vector2.Zero;
        var centerVisible = isSector && hint.Projection.TryProject(hint.Center, out center, out _);
        center += origin;

        if (isSector && centerVisible && fillRadius > 0f && opacity > 0f)
            DrawSectorFill(draw, origin, in hint, facing, center, fillRadius, fill);

        for (var i = 0; i <= Segments; i++)
        {
            var direction = SampleDirection(facing, i);
            // 保留屏外端点供 ImGui 裁剪，不跨越相机背后或深度无效的点。
            valid[i] = hint.Projection.TryProject(hint.Center + outer * direction, out outerArc[i], out _)
                && (isSector || hint.Projection.TryProject(hint.Center + inner * direction, out innerArc[i], out _));
            if (!valid[i])
                continue;

            outerArc[i] += origin;
            if (isSector)
                continue;

            innerArc[i] += origin;
            if (opacity > 0f && i > 0 && valid[i - 1])
                draw.AddQuadFilled(innerArc[i - 1], outerArc[i - 1], outerArc[i], innerArc[i], fill);
        }

        // 每段连续弧线先画完整暗底，再画亮线，避免下一小段的阴影盖住前一段的端点。
        for (var start = 0; start <= Segments; start++)
        {
            if (!valid[start])
                continue;

            var end = start;
            while (end < Segments && valid[end + 1])
                end++;
            if (end == start)
                continue;

            var count = end - start + 1;
            if (borderTint.W > 0f)
            {
                StrokeArc(draw, outerArc.Slice(start, count), borderShadow, border, borderThickness, scale);
                if (!isSector || centerVisible)
                {
                    var capThickness = style.Border.Enabled ? borderThickness : 0.75f * borderThickness;
                    if (start == 0)
                        draw.AddLine(isSector ? center : innerArc[0], outerArc[0], border, capThickness * scale);
                    if (end == Segments)
                        draw.AddLine(isSector ? center : innerArc[end], outerArc[end], border, capThickness * scale);
                }
            }

            if (showArcProgress)
            {
                var progress = ProgressPath(innerArc.Slice(start, count), start, sector, hint.Progress);
                StrokeArc(draw, progress, shadow, edge, style.LineThickness, scale);
            }
            start = end;
        }

        if (!hint.Projection.TryProject(hint.Center + markerRadius * Geometry.Direction(facing), out var marker))
            return;

        // 用勾号和向下箭头区分站位结果，避免只依赖颜色。
        marker += origin;
        draw.AddCircleFilled(marker, 9f * scale, shadow, 20);
        var left = hint.Aligned ? new Vector2(-4.5f, 0) : new Vector2(-4.5f, -2);
        var middle = hint.Aligned ? new Vector2(-1, 3) : new Vector2(0, 2.5f);
        var right = hint.Aligned ? new Vector2(4.5f, -3.5f) : new Vector2(4.5f, -2);
        var markerThickness = 1.1f * style.LineThickness * scale;
        draw.AddLine(marker + left * scale, marker + middle * scale, edge, markerThickness);
        draw.AddLine(marker + middle * scale, marker + right * scale, edge, markerThickness);
    }

    // 保持命中圈半径，只按配置缩放外延。扇形进度以目标中心为起点。
    internal static (float Inner, float Outer, float FillRadius, float MarkerRadius, bool ShowArcProgress)
        GeometryFor(MeleePositionalMode mode, float radius, float sizeScale, float progress)
    {
        if (mode == MeleePositionalMode.Sector)
        {
            var extension = SectorExtension * sizeScale;
            var outer = radius + extension;
            return (0f, outer, outer * progress, radius + extension / 2f, false);
        }

        var inner = radius + 0.10f;
        var width = 1.20f * sizeScale;
        return (inner, inner + width, 0f, inner + width / 2f, mode == MeleePositionalMode.Arc);
    }

    private static void DrawSectorFill(ImDrawListPtr draw, Vector2 origin, in MeleePositionalHint hint, float facing,
        Vector2 center, float radius, uint fill)
    {
        Span<Vector2> points = stackalloc Vector2[Segments + 1];
        var count = 0;
        for (var i = 0; i <= Segments; i++)
        {
            if (TryProjectSectorSample(in hint, facing, radius, i, out var point))
            {
                points[count++] = point + origin;
                continue;
            }

            FillVisibleSector(draw, center, points[..count], fill);
            count = 0;
        }

        FillVisibleSector(draw, center, points[..count], fill);
    }

    // 保留屏外顶点供视口裁剪，深度失效时断开扇形。
    internal static bool TryProjectSectorSample(in MeleePositionalHint hint, float facing, float radius, int index,
        out Vector2 point)
    {
        return hint.Projection.TryProject(hint.Center + radius * SampleDirection(facing, index), out point, out _);
    }

    private static Vector3 SampleDirection(float facing, int index) =>
        Geometry.Direction(facing + MeleePositionalHint.HalfArc * (2f * index / Segments - 1f));

    private static void FillVisibleSector(ImDrawListPtr draw, Vector2 center, Span<Vector2> points, uint fill)
    {
        if (points.Length < 2)
            return;

        var start = points[0] - center;
        var end = points[^1] - center;
        var winding = start.X * end.Y - start.Y * end.X;
        if (winding == 0f)
            return;

        // ImGui 的凸多边形填充要求顺时针顶点，整段填充可避免三角拼缝。
        if (winding < 0f)
            points.Reverse();
        draw.PathLineTo(center);
        foreach (var point in points)
            draw.PathLineTo(point);
        draw.PathFillConvex(fill);
    }

    private static uint ShadowColor(float alpha) =>
        ImGui.GetColorU32(UiColors.ProgressTrack with { W = UiColors.ProgressTrack.W * alpha });

    private static void StrokeArc(ImDrawListPtr draw, Span<Vector2> points, uint shadow, uint edge, float thickness, float scale)
    {
        if (points.Length < 2)
            return;

        draw.AddPolyline(ref points[0], points.Length, shadow, ImDrawFlags.None, (thickness + 2f) * scale);
        draw.AddPolyline(ref points[0], points.Length, edge, ImDrawFlags.None, thickness * scale);
    }

    // 填充和封口完成后复用内弧缓冲。第二个侧面反向点亮，进度仍按完整扇区计算。
    internal static Span<Vector2> ProgressPath(Span<Vector2> points, int firstSample, int sector, float progress)
    {
        if (sector == 1)
        {
            firstSample = Segments - (firstSample + points.Length - 1);
            points.Reverse();
        }

        var extent = progress * Segments - firstSample;
        if (!float.IsFinite(extent) || extent <= 0f)
            return [];
        if (extent >= points.Length - 1)
            return points;

        var whole = (int)extent;
        var fraction = extent - whole;
        if (fraction == 0f)
            return points[..(whole + 1)];

        points[whole + 1] = Vector2.Lerp(points[whole], points[whole + 1], fraction);
        return points[..(whole + 2)];
    }
}
