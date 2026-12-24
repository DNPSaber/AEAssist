using System.Numerics;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.ImGuiEx.Controls;

/// <summary>浮岛图标矢量绘制器（直接用线与面绘制，不依赖图标字体）。</summary>
internal static class IslandGlyphs
{
    /// <summary>在指定中心绘制一枚矢量图标。</summary>
    public static void Draw(ImDrawListPtr drawList, IslandGlyph glyph, Vector2 center, float scale, uint color)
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
            case IslandGlyph.Bolt:
            {
                drawList.AddTriangleFilled(
                    center + new Vector2(1.2f, -6.1f) * scale,
                    center + new Vector2(-4.3f, 0.7f) * scale,
                    center + new Vector2(0.7f, 0.7f) * scale,
                    color);
                drawList.AddTriangleFilled(
                    center + new Vector2(-1.2f, 6.1f) * scale,
                    center + new Vector2(4.3f, -0.7f) * scale,
                    center + new Vector2(-0.7f, -0.7f) * scale,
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
            case IslandGlyph.Home:
            {
                drawList.AddLine(center + new Vector2(-6f, 0.2f) * scale, center + new Vector2(0f, -5.6f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(0f, -5.6f) * scale, center + new Vector2(6f, 0.2f) * scale, color, thickness);
                drawList.AddRect(center + new Vector2(-4.2f, -0.4f) * scale, center + new Vector2(4.2f, 5.6f) * scale, color, 1.2f * scale, ImDrawFlags.None, thickness);
                drawList.AddRectFilled(center + new Vector2(-1.4f, 1.8f) * scale, center + new Vector2(1.4f, 5.6f) * scale, color, 0.8f * scale);
                break;
            }
            case IslandGlyph.Swords:
            {
                drawList.AddLine(center + new Vector2(-5.4f, 5.4f) * scale, center + new Vector2(5.2f, -5.2f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(-5.2f, -5.2f) * scale, center + new Vector2(5.4f, 5.4f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(-5.2f, 1.6f) * scale, center + new Vector2(-1.6f, 5.2f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(5.2f, 1.6f) * scale, center + new Vector2(1.6f, 5.2f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.Crosshair:
            {
                drawList.AddCircle(center, 4.4f * scale, color, 20, thickness);
                drawList.AddLine(center + new Vector2(0f, -6.5f) * scale, center + new Vector2(0f, -3.0f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(0f, 3.0f) * scale, center + new Vector2(0f, 6.5f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(-6.5f, 0f) * scale, center + new Vector2(-3.0f, 0f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(3.0f, 0f) * scale, center + new Vector2(6.5f, 0f) * scale, color, thickness);
                drawList.AddCircleFilled(center, 1.3f * scale, color, 10);
                break;
            }
            case IslandGlyph.Shield:
            {
                drawList.PathLineTo(center + new Vector2(0f, -5.8f) * scale);
                drawList.PathLineTo(center + new Vector2(5.0f, -3.6f) * scale);
                drawList.PathLineTo(center + new Vector2(4.4f, 1.4f) * scale);
                drawList.PathLineTo(center + new Vector2(0f, 5.8f) * scale);
                drawList.PathLineTo(center + new Vector2(-4.4f, 1.4f) * scale);
                drawList.PathLineTo(center + new Vector2(-5.0f, -3.6f) * scale);
                drawList.PathStroke(color, ImDrawFlags.Closed, thickness);
                break;
            }
            case IslandGlyph.Route:
            {
                drawList.AddCircle(center + new Vector2(-4.0f, 4.0f) * scale, 1.8f * scale, color, 14, thickness);
                drawList.AddCircle(center + new Vector2(4.0f, -4.0f) * scale, 1.8f * scale, color, 14, thickness);
                drawList.PathLineTo(center + new Vector2(-2.2f, 4.0f) * scale);
                drawList.PathLineTo(center + new Vector2(1.4f, 4.0f) * scale);
                drawList.PathLineTo(center + new Vector2(-1.4f, -4.0f) * scale);
                drawList.PathLineTo(center + new Vector2(2.2f, -4.0f) * scale);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                break;
            }
            case IslandGlyph.Compass:
            {
                drawList.AddCircle(center, 5.6f * scale, color, 24, thickness);
                drawList.AddTriangleFilled(
                    center + new Vector2(2.8f, -2.8f) * scale,
                    center + new Vector2(-1.1f, -1.1f) * scale,
                    center + new Vector2(1.1f, 1.1f) * scale,
                    color);
                drawList.AddTriangle(
                    center + new Vector2(-2.8f, 2.8f) * scale,
                    center + new Vector2(-1.1f, -1.1f) * scale,
                    center + new Vector2(1.1f, 1.1f) * scale,
                    color,
                    1.0f * scale);
                break;
            }
            case IslandGlyph.Sliders:
            {
                var y1 = center.Y - 3.6f * scale;
                var y2 = center.Y;
                var y3 = center.Y + 3.6f * scale;
                drawList.AddLine(new Vector2(center.X - 5.8f * scale, y1), new Vector2(center.X + 5.8f * scale, y1), color, thickness);
                drawList.AddLine(new Vector2(center.X - 5.8f * scale, y2), new Vector2(center.X + 5.8f * scale, y2), color, thickness);
                drawList.AddLine(new Vector2(center.X - 5.8f * scale, y3), new Vector2(center.X + 5.8f * scale, y3), color, thickness);
                drawList.AddCircleFilled(new Vector2(center.X - 2.0f * scale, y1), 1.9f * scale, color, 12);
                drawList.AddCircleFilled(new Vector2(center.X + 2.4f * scale, y2), 1.9f * scale, color, 12);
                drawList.AddCircleFilled(new Vector2(center.X - 0.8f * scale, y3), 1.9f * scale, color, 12);
                break;
            }
            case IslandGlyph.Plug:
            {
                drawList.AddLine(center + new Vector2(-2.2f, -5.8f) * scale, center + new Vector2(-2.2f, -2.0f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(2.2f, -5.8f) * scale, center + new Vector2(2.2f, -2.0f) * scale, color, thickness);
                drawList.AddRect(center + new Vector2(-4.4f, -2.0f) * scale, center + new Vector2(4.4f, 2.2f) * scale, color, 2.4f * scale, ImDrawFlags.None, thickness);
                drawList.AddLine(center + new Vector2(0f, 2.2f) * scale, center + new Vector2(0f, 6.0f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.Database:
            {
                drawList.AddRect(center + new Vector2(-4.8f, -5.2f) * scale, center + new Vector2(4.8f, 5.2f) * scale, color, 2.6f * scale, ImDrawFlags.None, thickness);
                drawList.AddLine(center + new Vector2(-4.6f, -1.6f) * scale, center + new Vector2(4.6f, -1.6f) * scale, color, thickness);
                drawList.AddLine(center + new Vector2(-4.6f, 1.8f) * scale, center + new Vector2(4.6f, 1.8f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.Eye:
            {
                drawList.PathLineTo(center + new Vector2(-6.0f, 0f) * scale);
                drawList.PathBezierQuadraticCurveTo(center + new Vector2(0f, -5.2f) * scale, center + new Vector2(6.0f, 0f) * scale, 12);
                drawList.PathBezierQuadraticCurveTo(center + new Vector2(0f, 5.2f) * scale, center + new Vector2(-6.0f, 0f) * scale, 12);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                drawList.AddCircleFilled(center, 1.9f * scale, color, 14);
                break;
            }
            case IslandGlyph.EyeOff:
            {
                drawList.PathLineTo(center + new Vector2(-6.0f, 0f) * scale);
                drawList.PathBezierQuadraticCurveTo(center + new Vector2(0f, -5.0f) * scale, center + new Vector2(6.0f, 0f) * scale, 12);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                drawList.AddLine(center + new Vector2(-5.2f, 4.8f) * scale, center + new Vector2(5.2f, -4.8f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.LayoutGrid:
            {
                var r = 1.2f * scale;
                drawList.AddRect(center + new Vector2(-5.2f, -5.2f) * scale, center + new Vector2(-0.8f, -0.8f) * scale, color, r, ImDrawFlags.None, thickness);
                drawList.AddRect(center + new Vector2(0.8f, -5.2f) * scale, center + new Vector2(5.2f, -0.8f) * scale, color, r, ImDrawFlags.None, thickness);
                drawList.AddRect(center + new Vector2(-5.2f, 0.8f) * scale, center + new Vector2(-0.8f, 5.2f) * scale, color, r, ImDrawFlags.None, thickness);
                drawList.AddRect(center + new Vector2(0.8f, 0.8f) * scale, center + new Vector2(5.2f, 5.2f) * scale, color, r, ImDrawFlags.None, thickness);
                break;
            }
            case IslandGlyph.Copy:
            {
                drawList.AddRect(center + new Vector2(-2.2f, -5.2f) * scale, center + new Vector2(5.0f, 2.8f) * scale, color, 1.4f * scale, ImDrawFlags.None, thickness);
                drawList.AddRect(center + new Vector2(-5.0f, -2.4f) * scale, center + new Vector2(2.2f, 5.2f) * scale, color, 1.4f * scale, ImDrawFlags.None, thickness);
                break;
            }
            case IslandGlyph.Lock:
            {
                drawList.AddRect(center + new Vector2(-4.4f, -0.4f) * scale, center + new Vector2(4.4f, 5.4f) * scale, color, 1.6f * scale, ImDrawFlags.None, thickness);
                drawList.PathArcTo(center + new Vector2(0f, -0.4f) * scale, 2.8f * scale, MathF.PI, MathF.PI * 2f, 14);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                break;
            }
            case IslandGlyph.Unlock:
            {
                drawList.AddRect(center + new Vector2(-4.4f, -0.4f) * scale, center + new Vector2(4.4f, 5.4f) * scale, color, 1.6f * scale, ImDrawFlags.None, thickness);
                drawList.PathArcTo(center + new Vector2(1.4f, -1.6f) * scale, 2.8f * scale, MathF.PI, MathF.PI * 1.9f, 14);
                drawList.PathStroke(color, ImDrawFlags.None, thickness);
                break;
            }
            case IslandGlyph.Info:
            {
                drawList.AddCircle(center, 5.6f * scale, color, 24, thickness);
                drawList.AddCircleFilled(center + new Vector2(0f, -2.6f) * scale, 1.0f * scale, color, 10);
                drawList.AddLine(center + new Vector2(0f, -0.4f) * scale, center + new Vector2(0f, 3.6f) * scale, color, thickness);
                break;
            }
            case IslandGlyph.History:
            {
                drawList.AddCircle(center, 5.4f * scale, color, 24, thickness);
                drawList.AddLine(center, center + new Vector2(0f, -3.2f) * scale, color, thickness);
                drawList.AddLine(center, center + new Vector2(2.6f, 1.4f) * scale, color, thickness);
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
