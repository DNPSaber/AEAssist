using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 真实多边形几何内核（支持凸/凹简单多边形的精确点在内部判定、1-Lipschitz 有符号距离与最短逃生投影，零堆分配）。
/// </summary>
public static class PolygonGeometry
{
    /// <summary>射线法判定点是否在简单多边形内（支持凸/凹多边形）。</summary>
    public static bool ContainsPoint(Vector2 p, ReadOnlySpan<Vector2> vertices)
    {
        var n = vertices.Length;
        if (n < 3)
            return false;

        var inside = false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var vi = vertices[i];
            var vj = vertices[j];
            var crosses = (vi.Y > p.Y) != (vj.Y > p.Y);
            if (!crosses)
                continue;

            var xIntersect = ((vj.X - vi.X) * (p.Y - vi.Y) / (vj.Y - vi.Y)) + vi.X;
            if (p.X < xIntersect)
                inside = !inside;
        }

        return inside;
    }

    /// <summary>
    /// 计算点到多边形边界的精确有符号距离：<b>负值 = 多边形内部（危险区内），正值 = 多边形外部（安全区外）</b>。
    /// 与 <see cref="HazardPrimitive.SignedDistance"/> 符号约定完全一致。
    /// </summary>
    public static float SignedDistanceOutside(Vector2 p, ReadOnlySpan<Vector2> vertices)
    {
        var n = vertices.Length;
        if (n < 3)
            return float.PositiveInfinity;

        var minDistSq = float.PositiveInfinity;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var dSq = PointToSegmentDistSq(p, vertices[j], vertices[i], out _);
            if (dSq < minDistSq)
                minDistSq = dSq;
        }

        var dist = MathF.Sqrt(minDistSq);
        return ContainsPoint(p, vertices) ? -dist : dist;
    }

    /// <summary>
    /// 将位于多边形内部（或距边不足 <paramref name="margin"/>）的点投影到最近的外部安全边界（带外法向安全裕度）。
    /// </summary>
    public static Vector2 ProjectOutside(Vector2 p, ReadOnlySpan<Vector2> vertices, float margin)
    {
        var n = vertices.Length;
        if (n < 3)
            return p;

        var m = MathF.Max(0f, margin);
        var bestDistSq = float.PositiveInfinity;
        var bestClosest = p;
        var bestOutward = new Vector2(1f, 0f);

        // 计算带符号面积确定绕序（CCW > 0, CW < 0）。
        var area2 = 0f;
        for (var i = 0; i < n; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % n];
            area2 += (a.X * b.Y) - (b.X * a.Y);
        }
        var isCcw = area2 >= 0f;

        for (var i = 0; i < n; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % n];
            var ab = b - a;
            var len = ab.Length();
            if (len < 1e-6f)
                continue;

            var dSq = PointToSegmentDistSq(p, a, b, out var closest);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestClosest = closest;
                // CCW 多边形外法线为 (ab.Y, -ab.X) / len；CW 取反。
                bestOutward = isCcw
                    ? new Vector2(ab.Y / len, -ab.X / len)
                    : new Vector2(-ab.Y / len, ab.X / len);
            }
        }

        var pushVec = p - bestClosest;
        var pushLen = pushVec.Length();
        if (!ContainsPoint(p, vertices) && pushLen > 1e-5f)
            return bestClosest + ((pushVec / pushLen) * MathF.Max(m, pushLen));

        return bestClosest + (bestOutward * m);
    }

    /// <summary>
    /// 将位于多边形外部（或距边不足 <paramref name="margin"/>）的点投影到最近的内部安全区域（供反转安全区使用）。
    /// </summary>
    public static Vector2 ProjectInside(Vector2 p, ReadOnlySpan<Vector2> vertices, float margin)
    {
        var n = vertices.Length;
        if (n < 3)
            return p;

        var m = MathF.Max(0f, margin);
        var bestDistSq = float.PositiveInfinity;
        var bestClosest = p;
        var bestInward = new Vector2(1f, 0f);

        var area2 = 0f;
        for (var i = 0; i < n; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % n];
            area2 += (a.X * b.Y) - (b.X * a.Y);
        }
        var isCcw = area2 >= 0f;

        for (var i = 0; i < n; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % n];
            var ab = b - a;
            var len = ab.Length();
            if (len < 1e-6f)
                continue;

            var dSq = PointToSegmentDistSq(p, a, b, out var closest);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestClosest = closest;
                bestInward = isCcw
                    ? new Vector2(-ab.Y / len, ab.X / len)
                    : new Vector2(ab.Y / len, -ab.X / len);
            }
        }

        if (ContainsPoint(p, vertices) && bestDistSq >= m * m)
            return p;

        return bestClosest + (bestInward * m);
    }

    /// <summary>计算多边形质心与包围盒。</summary>
    public static void ComputeAabb(ReadOnlySpan<Vector2> vertices, out Vector2 min, out Vector2 max, float expandMargin = 0f)
    {
        if (vertices.Length == 0)
        {
            min = Vector2.Zero;
            max = Vector2.Zero;
            return;
        }

        min = vertices[0];
        max = vertices[0];
        for (var i = 1; i < vertices.Length; i++)
        {
            min = Vector2.Min(min, vertices[i]);
            max = Vector2.Max(max, vertices[i]);
        }

        var pad = new Vector2(expandMargin, expandMargin);
        min -= pad;
        max += pad;
    }

    /// <summary>计算点到多边形质心的最大外接半径。</summary>
    public static float ComputeBoundingRadius(Vector2 center, ReadOnlySpan<Vector2> vertices)
    {
        var maxSq = 0f;
        for (var i = 0; i < vertices.Length; i++)
            maxSq = MathF.Max(maxSq, Vector2.DistanceSquared(center, vertices[i]));
        return MathF.Sqrt(maxSq);
    }

    private static float PointToSegmentDistSq(Vector2 p, Vector2 a, Vector2 b, out Vector2 closest)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        var t = lenSq > 1e-10f ? Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f) : 0f;
        closest = a + (ab * t);
        return Vector2.DistanceSquared(p, closest);
    }
}
