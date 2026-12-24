using System.Numerics;

namespace AEAssist4.ImGuiEx.Effects;

/// <summary>
/// 胶囊（体育场形）轮廓的纯几何：按周长比例取轮廓上的点与外法线，让粒子从控件边缘精确发射。
/// </summary>
public static class StadiumShape
{
    /// <summary>
    /// 取胶囊轮廓上的一点。<paramref name="u"/> 是沿周长顺时针走过的比例（取小数部分），
    /// 起点在上边直线段的左端；<paramref name="offset"/> 是该点相对胶囊中心的偏移，
    /// <paramref name="normal"/> 是该点朝外的单位法线。
    /// </summary>
    public static void PointAt(float u, float halfWidth, float halfHeight, out Vector2 offset, out Vector2 normal)
    {
        var hw = float.IsFinite(halfWidth) ? MathF.Max(0.5f, halfWidth) : 0.5f;
        var hh = float.IsFinite(halfHeight) ? MathF.Max(0.5f, halfHeight) : 0.5f;
        var radius = MathF.Min(hh, hw);
        var safeU = float.IsFinite(u) ? u : 0f;
        var straight = hw - radius;
        var edge = straight * 2f;
        var arc = MathF.PI * radius;
        var perimeter = edge * 2f + arc * 2f;

        var fraction = safeU - MathF.Floor(safeU);
        var distance = fraction * perimeter;

        if (distance < edge)
        {
            offset = new Vector2(-straight + distance, -radius);
            normal = new Vector2(0f, -1f);
            return;
        }

        distance -= edge;
        if (distance < arc)
        {
            var angle = -MathF.PI * 0.5f + distance / radius;
            normal = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
            offset = new Vector2(straight, 0f) + normal * radius;
            return;
        }

        distance -= arc;
        if (distance < edge)
        {
            offset = new Vector2(straight - distance, radius);
            normal = new Vector2(0f, 1f);
            return;
        }

        distance -= edge;
        var leftAngle = MathF.PI * 0.5f + distance / radius;
        normal = new Vector2(MathF.Cos(leftAngle), MathF.Sin(leftAngle));
        offset = new Vector2(-straight, 0f) + normal * radius;
    }
}
