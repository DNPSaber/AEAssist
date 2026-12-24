using System.Numerics;

namespace AEAssist4.DutyFlow;

/// <summary>副本流程共享几何计算辅助（零分配、无状态）。</summary>
internal static class DutyFlowGeometry
{
    private const float CollinearCrossEpsilon = 1e-5f;
    private const float DegenerateAreaEpsilon = 1e-3f;
    private const float ArenaCenterEscapeRadiusSq = 4.0f;

    /// <summary>计算两个 <see cref="DutyFlowVector3"/> 的水平距离平方。</summary>
    public static float HorizontalDistanceSquared(DutyFlowVector3 a, DutyFlowVector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    /// <summary>计算两个 <see cref="Vector3"/> 的水平距离平方。</summary>
    public static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }

    /// <summary>计算平面两点间的距离平方。</summary>
    public static float HorizontalDistanceSquared(float ax, float az, float bx, float bz)
    {
        var dx = ax - bx;
        var dz = az - bz;
        return (dx * dx) + (dz * dz);
    }

    /// <summary>判定三维点是否位于旋转矩形场地边界内。</summary>
    public static bool IsInsideRectBounds(
        DutyFlowArenaBounds bounds,
        float px,
        float py,
        float pz,
        float insetYalms,
        float edgeEpsilonYalms,
        float maxHeightDeltaYalms)
    {
        if (MathF.Abs(py - bounds.Center.Y) > maxHeightDeltaYalms + edgeEpsilonYalms)
            return false;

        var dx = px - bounds.Center.X;
        var dz = pz - bounds.Center.Z;
        var cos = MathF.Cos(bounds.RotationRad);
        var sin = MathF.Sin(bounds.RotationRad);
        // 与游戏朝向及 ArenaBounds 约定一致：前向=(sin f, cos f) 对应 HalfDepth，侧向=(cos f, -sin f) 对应 HalfWidth。
        var forward = (dx * sin) + (dz * cos);
        var side = (dx * cos) - (dz * sin);
        var effHalfW = insetYalms > 0f
            ? MathF.Min(bounds.HalfWidth, MathF.Max(2.0f, bounds.HalfWidth - insetYalms))
            : bounds.HalfWidth + edgeEpsilonYalms;
        var effHalfD = insetYalms > 0f
            ? MathF.Min(bounds.HalfDepth, MathF.Max(2.0f, bounds.HalfDepth - insetYalms))
            : bounds.HalfDepth + edgeEpsilonYalms;
        return MathF.Abs(side) <= effHalfW && MathF.Abs(forward) <= effHalfD;
    }

    /// <summary>判定三维点是否位于凸多边形场地边界内（无符号除零风险，兼容顺/逆时针顶点序）。</summary>
    public static bool IsInsidePolygonBounds(
        DutyFlowArenaBounds bounds,
        float px,
        float py,
        float pz,
        float insetYalms,
        float edgeEpsilonYalms,
        float maxHeightDeltaYalms)
    {
        var vertices = bounds.Vertices;
        var count = vertices.Count;
        if (count < 3)
            return false;

        var refY = vertices[0].Y;
        var maxYDelta = maxHeightDeltaYalms + edgeEpsilonYalms;
        if (MathF.Abs(py - refY) > maxYDelta && MathF.Abs(py - bounds.Center.Y) > maxYDelta)
            return false;

        // 射线法：条件 (zi > pz) != (zj > pz) 已严格保证 zi != zj，无需添加有符号偏置。
        var inside = false;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            var xi = vertices[i].X;
            var zi = vertices[i].Z;
            var xj = vertices[j].X;
            var zj = vertices[j].Z;
            var intersects = ((zi > pz) != (zj > pz))
                && (px < ((xj - xi) * (pz - zi) / (zj - zi)) + xi);
            if (intersects)
                inside = !inside;
        }

        if (!inside)
            return edgeEpsilonYalms > 0f && IsNearAnyPolygonEdgeXZ(vertices, px, pz, edgeEpsilonYalms);

        if (insetYalms <= 0f)
            return true;

        if (HorizontalDistanceSquared(px, pz, bounds.Center.X, bounds.Center.Z) <= ArenaCenterEscapeRadiusSq)
            return true;

        return !IsNearAnyPolygonEdgeXZ(vertices, px, pz, insetYalms);
    }

    /// <summary>计算多边形在 XZ 平面的有符号面积（鞋带公式）。</summary>
    public static float ComputePolygonSignedAreaXZ(IReadOnlyList<DutyFlowVector3> vertices)
    {
        var count = vertices.Count;
        if (count < 3)
            return 0f;

        var area2 = 0f;
        for (var i = 0; i < count; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % count];
            area2 += (a.X * b.Z) - (b.X * a.Z);
        }

        return 0.5f * area2;
    }

    /// <summary>检查多边形在 XZ 平面上是否非退化且为凸多边形。</summary>
    public static bool IsPolygonNonDegenerateConvexXZ(IReadOnlyList<DutyFlowVector3> vertices)
    {
        var count = vertices.Count;
        if (count < 3)
            return false;

        if (MathF.Abs(ComputePolygonSignedAreaXZ(vertices)) <= DegenerateAreaEpsilon)
            return false;

        var sign = 0;
        for (var i = 0; i < count; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % count];
            var c = vertices[(i + 2) % count];
            var abX = b.X - a.X;
            var abZ = b.Z - a.Z;
            var bcX = c.X - b.X;
            var bcZ = c.Z - b.Z;
            var cross = (abX * bcZ) - (abZ * bcX);
            if (MathF.Abs(cross) <= CollinearCrossEpsilon)
                continue;

            var currSign = cross > 0f ? 1 : -1;
            if (sign == 0)
                sign = currSign;
            else if (sign != currSign)
                return false;
        }

        return sign != 0;
    }

    private static bool IsNearAnyPolygonEdgeXZ(IReadOnlyList<DutyFlowVector3> vertices, float px, float pz, float distanceThreshold)
    {
        var thresholdSq = distanceThreshold * distanceThreshold;
        var count = vertices.Count;
        for (int i = 0, j = count - 1; i < count; j = i++)
        {
            var ax = vertices[j].X;
            var az = vertices[j].Z;
            var bx = vertices[i].X;
            var bz = vertices[i].Z;
            var abX = bx - ax;
            var abZ = bz - az;
            var abLenSq = (abX * abX) + (abZ * abZ);
            if (abLenSq <= 1e-6f)
            {
                if (HorizontalDistanceSquared(px, pz, ax, az) <= thresholdSq)
                    return true;
                continue;
            }

            var t = Math.Clamp((((px - ax) * abX) + ((pz - az) * abZ)) / abLenSq, 0f, 1f);
            var projX = ax + (abX * t);
            var projZ = az + (abZ * t);
            if (HorizontalDistanceSquared(px, pz, projX, projZ) <= thresholdSq)
                return true;
        }

        return false;
    }
}
