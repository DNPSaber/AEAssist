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
        => new Contour(halfWidth, halfHeight, radius).PointAt(distance);

    /// <summary>预计算轮廓参数，供单帧内多次采样（虚线框、跑马灯）复用。</summary>
    public readonly struct Contour
    {
        public readonly float HalfWidth;
        public readonly float HalfHeight;
        public readonly float Radius;
        private readonly float _sx;
        private readonly float _sy;
        private readonly float _horizontal;
        private readonly float _vertical;
        private readonly float _arc;
        public readonly float Perimeter;

        public Contour(float halfWidth, float halfHeight, float radius)
        {
            HalfWidth = halfWidth;
            HalfHeight = halfHeight;
            Radius = ClampRadius(halfWidth, halfHeight, radius);
            _sx = halfWidth - Radius;
            _sy = halfHeight - Radius;
            _horizontal = _sx * 2f;
            _vertical = _sy * 2f;
            _arc = MathF.PI * 0.5f * Radius;
            Perimeter = 2f * _horizontal + 2f * _vertical + 4f * _arc;
        }

        public Vector2 PointAt(float distance)
        {
            if (!(Perimeter > 0f) || !float.IsFinite(Perimeter) || !float.IsFinite(distance))
                return Vector2.Zero;

            var d = distance % Perimeter;
            if (d < 0f)
                d += Perimeter;

            if (d < _horizontal)
                return new Vector2(-_sx + d, -HalfHeight);
            d -= _horizontal;
            if (d < _arc)
                return Corner(_sx, -_sy, Radius, -MathF.PI * 0.5f + d / Radius);
            d -= _arc;
            if (d < _vertical)
                return new Vector2(HalfWidth, -_sy + d);
            d -= _vertical;
            if (d < _arc)
                return Corner(_sx, _sy, Radius, d / Radius);
            d -= _arc;
            if (d < _horizontal)
                return new Vector2(_sx - d, HalfHeight);
            d -= _horizontal;
            if (d < _arc)
                return Corner(-_sx, _sy, Radius, MathF.PI * 0.5f + d / Radius);
            d -= _arc;
            if (d < _vertical)
                return new Vector2(-HalfWidth, _sy - d);
            d -= _vertical;
            return Corner(-_sx, -_sy, Radius, MathF.PI + d / MathF.Max(Radius, 0.0001f));
        }
    }

    private static Vector2 Corner(float centerX, float centerY, float radius, float angle)
        => new(centerX + MathF.Cos(angle) * radius, centerY + MathF.Sin(angle) * radius);
}
