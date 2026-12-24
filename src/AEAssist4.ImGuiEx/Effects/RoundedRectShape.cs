using System.Numerics;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 圆角矩形轮廓的纯几何：周长，以及沿周长走过某段距离后落在轮廓上的点。供虚线描边按弧长均匀排布。
/// </summary>
public static class RoundedRectShape
{
    /// <summary>把圆角半径钳到矩形放得下的范围内。</summary>
    public static float ClampRadius(float halfWidth, float halfHeight, float radius)
        => MathF.Max(0f, MathF.Min(radius, MathF.Min(halfWidth, halfHeight)));

    /// <summary>圆角矩形的周长。</summary>
    public static float Perimeter(float halfWidth, float halfHeight, float radius)
    {
        var r = ClampRadius(halfWidth, halfHeight, radius);
        return 4f * (halfWidth - r) + 4f * (halfHeight - r) + 2f * MathF.PI * r;
    }

    /// <summary>
    /// 从上边直线段的左端出发，顺时针沿轮廓走 <paramref name="distance"/>（超过周长自动回绕），
    /// 返回落点相对矩形中心的偏移。
    /// </summary>
    public static Vector2 PointAt(float distance, float halfWidth, float halfHeight, float radius)
    {
        var r = ClampRadius(halfWidth, halfHeight, radius);
        var sx = halfWidth - r;
        var sy = halfHeight - r;
        var horizontal = sx * 2f;
        var vertical = sy * 2f;
        var arc = MathF.PI * 0.5f * r;
        var perimeter = 2f * horizontal + 2f * vertical + 4f * arc;
        if (!(perimeter > 0f) || !float.IsFinite(perimeter) || !float.IsFinite(distance))
            return Vector2.Zero;

        var d = distance % perimeter;
        if (d < 0f)
            d += perimeter;

        if (d < horizontal)
            return new Vector2(-sx + d, -halfHeight);
        d -= horizontal;
        if (d < arc)
            return Corner(sx, -sy, r, -MathF.PI * 0.5f + d / r);
        d -= arc;
        if (d < vertical)
            return new Vector2(halfWidth, -sy + d);
        d -= vertical;
        if (d < arc)
            return Corner(sx, sy, r, d / r);
        d -= arc;
        if (d < horizontal)
            return new Vector2(sx - d, halfHeight);
        d -= horizontal;
        if (d < arc)
            return Corner(-sx, sy, r, MathF.PI * 0.5f + d / r);
        d -= arc;
        if (d < vertical)
            return new Vector2(-halfWidth, sy - d);
        d -= vertical;
        return Corner(-sx, -sy, r, MathF.PI + d / MathF.Max(r, 0.0001f));
    }

    private static Vector2 Corner(float centerX, float centerY, float radius, float angle)
        => new(centerX + MathF.Cos(angle) * radius, centerY + MathF.Sin(angle) * radius);
}
