using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 静态危险原语与二维线段的连续最小有符号距离求值（零堆分配），消除离散步长采样对矩形尖角与窄危险区的漏检盲区。
/// </summary>
public static class HazardSegmentGeometry
{
    private const float DegenerateEps = 1e-8f;

    /// <summary>
    /// 计算线段 <c>[a, b]</c> 到静态危险原语 <paramref name="hazard"/> 的连续最小有符号距离
    /// （负值表示线段进入危险区内部，正值表示线段全程与危险区边界的最小欧氏距离；参数非法返回负无穷）。
    /// 调用方须保证 <c>!hazard.IsMovingOrRotating</c>（动态原语请先按时刻投影）。
    /// </summary>
    public static float ComputeMinSignedDistance(in HazardPrimitive hazard, Vector2 a, Vector2 b)
    {
        if (!float.IsFinite(a.X) || !float.IsFinite(a.Y) || !float.IsFinite(b.X) || !float.IsFinite(b.Y))
            return float.NegativeInfinity;

        if (Vector2.DistanceSquared(a, b) <= 1e-10f)
            return SanitizeSdf(hazard.SignedDistance(a));

        return hazard.Kind switch
        {
            HazardKind.Circle => ComputeCircleMinSdf(in hazard, a, b),
            HazardKind.Donut => ComputeDonutMinSdf(in hazard, a, b),
            HazardKind.Rect => ComputeRectMinSdf(in hazard, a, b),
            HazardKind.Cross => ComputeCrossMinSdf(in hazard, a, b),
            HazardKind.Capsule => ComputeCapsuleMinSdf(in hazard, a, b),
            HazardKind.Polygon => ComputePolygonMinSdf(in hazard, a, b),
            HazardKind.Cone => ComputeSectorMinSdf(in hazard, a, b, innerRadius: 0f, outerRadius: hazard.Param1, halfAngle: hazard.Param2),
            HazardKind.DonutSector => ComputeSectorMinSdf(in hazard, a, b, innerRadius: hazard.Param2, outerRadius: hazard.Param1, halfAngle: hazard.Param3),
            HazardKind.ArcCapsule => ComputeArcCapsuleMinSdf(in hazard, a, b),
            _ => ComputeFineSampledMinSdf(in hazard, a, b)
        };
    }

    private static float ComputeCircleMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        if (!ValidNonNegative(h.Param1) || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        if (h.IsInvertedSafeZone)
            return MathF.Min(SanitizeSdf(h.SignedDistance(a)), SanitizeSdf(h.SignedDistance(b)));

        return PointToSegmentDistance(h.Origin, a, b) - h.Param1;
    }

    private static float ComputeDonutMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        var inner = h.Param2;
        var outer = h.Param1;
        if (!ValidNonNegative(inner) || !ValidNonNegative(outer) || inner > outer || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        var rMin = PointToSegmentDistance(h.Origin, a, b);
        var rMax = MathF.Max(Vector2.Distance(a, h.Origin), Vector2.Distance(b, h.Origin));
        if (h.IsInvertedSafeZone)
            return MathF.Min(outer - rMax, rMin - inner);

        var rStar = Math.Clamp(0.5f * (inner + outer), rMin, rMax);
        return MathF.Max(rStar - outer, inner - rStar);
    }

    private static float ComputeRectMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        if (!ValidNonNegative(h.Param1) || !ValidNonNegative(h.Param2) || !ValidNonNegative(h.Param3)
            || !float.IsFinite(h.FacingRadians) || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        if (h.IsInvertedSafeZone)
            return MathF.Min(SanitizeSdf(h.SignedDistance(a)), SanitizeSdf(h.SignedDistance(b)));

        return ComputeRectMinSdf(a, b, h.Origin, h.FacingRadians, h.Param1, h.Param2, h.Param3);
    }

    internal static float ComputeRectMinSdf(
        Vector2 a, Vector2 b, Vector2 origin, float facingRadians, float length, float halfWidth, float backLength)
    {
        var (sin, cos) = MathF.SinCos(facingRadians);
        var aLocal = ToLocal(origin, sin, cos, a);
        var bLocal = ToLocal(origin, sin, cos, b);
        return SegmentToAabbMinSdf(aLocal, bLocal, -backLength, length, -halfWidth, halfWidth);
    }

    private static float ComputeCrossMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        if (!ValidNonNegative(h.Param1) || !ValidNonNegative(h.Param2)
            || !float.IsFinite(h.FacingRadians) || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        if (h.IsInvertedSafeZone)
            return ComputeCrossInvertedMinSdf(in h, a, b);

        var (sin, cos) = MathF.SinCos(h.FacingRadians);
        var aLocal = ToLocal(h.Origin, sin, cos, a);
        var bLocal = ToLocal(h.Origin, sin, cos, b);
        var arm1 = SegmentToAabbMinSdf(aLocal, bLocal, -h.Param1, h.Param1, -h.Param2, h.Param2);
        var arm2 = SegmentToAabbMinSdf(aLocal, bLocal, -h.Param2, h.Param2, -h.Param1, h.Param1);
        return MathF.Min(arm1, arm2);
    }

    private static float ComputeCrossInvertedMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        var (sin, cos) = MathF.SinCos(h.FacingRadians);
        var aLocal = ToLocal(h.Origin, sin, cos, a);
        var bLocal = ToLocal(h.Origin, sin, cos, b);
        Span<float> ts = stackalloc float[16];
        var count = 0;
        AddCriticalT(ts, ref count, 0f);
        AddCriticalT(ts, ref count, 1f);
        var len = h.Param1;
        var hw = h.Param2;
        AddAxisCrossings(ts, ref count, aLocal.X, bLocal.X, -len, -hw, hw, len);
        AddAxisCrossings(ts, ref count, aLocal.Y, bLocal.Y, -len, -hw, hw, len);
        return EvaluateSortedCriticalIntervals(in h, a, b, ts[..count]);
    }

    private static float ComputeCapsuleMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        if (!ValidNonNegative(h.Param1) || !IsFinite(h.Origin) || !IsFinite(h.SecondaryPoint))
            return float.NegativeInfinity;

        if (h.IsInvertedSafeZone)
            return MathF.Min(SanitizeSdf(h.SignedDistance(a)), SanitizeSdf(h.SignedDistance(b)));

        return SegmentToSegmentDistance(a, b, h.Origin, h.SecondaryPoint) - h.Param1;
    }

    private static float ComputePolygonMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        var n = Math.Min((int)h.VertexCount, 8);
        if (n < 3)
            return float.PositiveInfinity;

        var buf = h.PolygonVertices;
        Span<Vector2> verts = stackalloc Vector2[n];
        for (var i = 0; i < n; i++)
        {
            var v = buf[i];
            if (!IsFinite(v))
                return float.NegativeInfinity;
            verts[i] = v;
        }

        Span<float> ts = stackalloc float[20];
        var count = 0;
        AddCriticalT(ts, ref count, 0f);
        AddCriticalT(ts, ref count, 1f);

        var minEdgeDist = float.PositiveInfinity;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            var e0 = verts[j];
            var e1 = verts[i];
            var d = SegmentToSegmentDistance(a, b, e0, e1);
            if (d < minEdgeDist)
                minEdgeDist = d;
            if (TrySegmentIntersectionT(a, b, e0, e1, out var tHit))
                AddCriticalT(ts, ref count, tHit);
            AddClosestPointT(ts, ref count, a, b, e0);
        }

        var intervalMin = EvaluateSortedCriticalIntervals(in h, a, b, ts[..count]);
        if (h.IsInvertedSafeZone || intervalMin < 0f)
            return intervalMin;
        return MathF.Min(intervalMin, minEdgeDist);
    }

    private static float ComputeSectorMinSdf(
        in HazardPrimitive h,
        Vector2 a,
        Vector2 b,
        float innerRadius,
        float outerRadius,
        float halfAngle)
    {
        if (!ValidNonNegative(innerRadius) || !ValidNonNegative(outerRadius) || innerRadius > outerRadius
            || !float.IsFinite(halfAngle) || halfAngle < 0f || halfAngle > MathF.PI
            || !float.IsFinite(h.FacingRadians) || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        var (sin, cos) = MathF.SinCos(h.FacingRadians);
        var aLocal = ToLocal(h.Origin, sin, cos, a);
        var bLocal = ToLocal(h.Origin, sin, cos, b);

        Span<float> ts = stackalloc float[20];
        var count = 0;
        AddCriticalT(ts, ref count, 0f);
        AddCriticalT(ts, ref count, 1f);
        AddClosestPointT(ts, ref count, aLocal, bLocal, Vector2.Zero);
        AddCircleIntersectionTs(ts, ref count, aLocal, bLocal, outerRadius);
        if (innerRadius > 0f)
            AddCircleIntersectionTs(ts, ref count, aLocal, bLocal, innerRadius);

        if (halfAngle < MathF.PI - 1e-5f)
        {
            var (edgeSin, edgeCos) = MathF.SinCos(halfAngle);
            // Local coordinates are (forward, side); boundary rays lie along (edgeCos, ±edgeSin).
            AddLineThroughOriginCrossingT(ts, ref count, aLocal, bLocal, -edgeSin, edgeCos);
            AddLineThroughOriginCrossingT(ts, ref count, aLocal, bLocal, edgeSin, edgeCos);
            AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(outerRadius * edgeCos, outerRadius * edgeSin));
            AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(outerRadius * edgeCos, -outerRadius * edgeSin));
            if (innerRadius > 0f)
            {
                AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(innerRadius * edgeCos, innerRadius * edgeSin));
                AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(innerRadius * edgeCos, -innerRadius * edgeSin));
            }
        }

        return EvaluateSortedCriticalIntervals(in h, a, b, ts[..count]);
    }

    private static float ComputeArcCapsuleMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        var arcRadius = h.Param1;
        var halfAngle = h.Param2;
        var halfWidth = h.Param3;
        if (!ValidNonNegative(arcRadius) || !ValidNonNegative(halfWidth)
            || !float.IsFinite(halfAngle) || halfAngle < 0f || halfAngle > MathF.PI
            || !float.IsFinite(h.FacingRadians) || !IsFinite(h.Origin))
            return float.NegativeInfinity;

        var (sin, cos) = MathF.SinCos(h.FacingRadians);
        var aLocal = ToLocal(h.Origin, sin, cos, a);
        var bLocal = ToLocal(h.Origin, sin, cos, b);

        Span<float> ts = stackalloc float[16];
        var count = 0;
        AddCriticalT(ts, ref count, 0f);
        AddCriticalT(ts, ref count, 1f);
        AddClosestPointT(ts, ref count, aLocal, bLocal, Vector2.Zero);
        AddCircleIntersectionTs(ts, ref count, aLocal, bLocal, arcRadius);

        var (edgeSin, edgeCos) = MathF.SinCos(halfAngle);
        AddLineThroughOriginCrossingT(ts, ref count, aLocal, bLocal, -edgeSin, edgeCos);
        AddLineThroughOriginCrossingT(ts, ref count, aLocal, bLocal, edgeSin, edgeCos);
        // The least clearance in an inverted arc can occur where the nearest end cap changes.
        if (h.IsInvertedSafeZone)
            AddLineThroughOriginCrossingT(ts, ref count, aLocal, bLocal, 0f, 1f);
        AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(arcRadius * edgeCos, arcRadius * edgeSin));
        AddClosestPointT(ts, ref count, aLocal, bLocal, new Vector2(arcRadius * edgeCos, -arcRadius * edgeSin));

        return EvaluateSortedCriticalIntervals(in h, a, b, ts[..count]);
    }

    private static float ComputeFineSampledMinSdf(in HazardPrimitive h, Vector2 a, Vector2 b)
    {
        var dist = Vector2.Distance(a, b);
        var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.1f), 4, 128);
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i <= steps; i++)
        {
            var sdf = SanitizeSdf(h.SignedDistance(Vector2.Lerp(a, b, i / (float)steps)));
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    /// <summary>
    /// 计算线段 <c>[a, b]</c> 到轴对齐矩形 <c>[minX, maxX] × [minY, maxY]</c> 的精确最小有符号距离。
    /// 线段与矩形相交时沿交集区间求精确负深度；不相交时在端点与四角之间取精确最小欧氏距离。
    /// </summary>
    private static float SegmentToAabbMinSdf(Vector2 a, Vector2 b, float minX, float maxX, float minY, float maxY)
    {
        var dx = b.X - a.X;
        var dy = b.Y - a.Y;
        var tMin = 0f;
        var tMax = 1f;
        var intersects = true;

        if (MathF.Abs(dx) <= DegenerateEps)
        {
            if (a.X < minX || a.X > maxX)
                intersects = false;
        }
        else
        {
            var invDx = 1f / dx;
            var tx0 = (minX - a.X) * invDx;
            var tx1 = (maxX - a.X) * invDx;
            if (tx0 > tx1)
                (tx0, tx1) = (tx1, tx0);
            tMin = MathF.Max(tMin, tx0);
            tMax = MathF.Min(tMax, tx1);
            if (tMin > tMax)
                intersects = false;
        }

        if (intersects)
        {
            if (MathF.Abs(dy) <= DegenerateEps)
            {
                if (a.Y < minY || a.Y > maxY)
                    intersects = false;
            }
            else
            {
                var invDy = 1f / dy;
                var ty0 = (minY - a.Y) * invDy;
                var ty1 = (maxY - a.Y) * invDy;
                if (ty0 > ty1)
                    (ty0, ty1) = (ty1, ty0);
                tMin = MathF.Max(tMin, ty0);
                tMax = MathF.Min(tMax, ty1);
                if (tMin > tMax)
                    intersects = false;
            }
        }

        if (intersects)
        {
            // 在闭矩形内 BoxSdf 是 4 个线性函数的最大值（凸函数），最小值必在端点或两面交线（角平分线/中线）处取得。
            var minSdf = MathF.Min(
                BoxSdf(Vector2.Lerp(a, b, tMin), minX, maxX, minY, maxY),
                BoxSdf(Vector2.Lerp(a, b, tMax), minX, maxX, minY, maxY));
            minSdf = MathF.Min(minSdf, BoxSdf(Vector2.Lerp(a, b, 0.5f * (tMin + tMax)), minX, maxX, minY, maxY));

            // L1: x - maxX, L2: minX - x, L3: y - maxY, L4: minY - y 的两两等值点。
            TrySampleBoxCandidate(a, b, dx - dy, (maxX - a.X) - (maxY - a.Y), tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            TrySampleBoxCandidate(a, b, dx + dy, (maxX - a.X) + (minY - a.Y), tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            TrySampleBoxCandidate(a, b, -dx - dy, (a.X - minX) - (maxY - a.Y), tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            TrySampleBoxCandidate(a, b, -dx + dy, (a.X - minX) + (minY - a.Y), tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            TrySampleBoxCandidate(a, b, dx, (0.5f * (minX + maxX)) - a.X, tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            TrySampleBoxCandidate(a, b, dy, (0.5f * (minY + maxY)) - a.Y, tMin, tMax, minX, maxX, minY, maxY, ref minSdf);
            return minSdf;
        }

        var d = MathF.Min(BoxSdf(a, minX, maxX, minY, maxY), BoxSdf(b, minX, maxX, minY, maxY));
        d = MathF.Min(d, PointToSegmentDistance(new Vector2(minX, minY), a, b));
        d = MathF.Min(d, PointToSegmentDistance(new Vector2(maxX, minY), a, b));
        d = MathF.Min(d, PointToSegmentDistance(new Vector2(minX, maxY), a, b));
        d = MathF.Min(d, PointToSegmentDistance(new Vector2(maxX, maxY), a, b));
        return d;
    }

    private static void TrySampleBoxCandidate(
        Vector2 a,
        Vector2 b,
        float denom,
        float numer,
        float tMin,
        float tMax,
        float minX,
        float maxX,
        float minY,
        float maxY,
        ref float minSdf)
    {
        if (MathF.Abs(denom) <= DegenerateEps)
            return;
        var t = numer / denom;
        if (t <= tMin || t >= tMax)
            return;
        var sdf = BoxSdf(Vector2.Lerp(a, b, t), minX, maxX, minY, maxY);
        if (sdf < minSdf)
            minSdf = sdf;
    }

    private static float BoxSdf(Vector2 p, float minX, float maxX, float minY, float maxY)
    {
        var dx = MathF.Max(p.X - maxX, minX - p.X);
        var dy = MathF.Max(p.Y - maxY, minY - p.Y);
        var ox = MathF.Max(dx, 0f);
        var oy = MathF.Max(dy, 0f);
        var outside = MathF.Sqrt((ox * ox) + (oy * oy));
        var inside = MathF.Min(MathF.Max(dx, dy), 0f);
        return outside + inside;
    }

    private static float EvaluateSortedCriticalIntervals(in HazardPrimitive h, Vector2 a, Vector2 b, Span<float> ts)
    {
        SortSmallSpan(ts);
        var minSdf = float.PositiveInfinity;
        for (var i = 0; i < ts.Length; i++)
        {
            var sdf = SanitizeSdf(h.SignedDistance(Vector2.Lerp(a, b, ts[i])));
            if (sdf < minSdf)
                minSdf = sdf;
            if (i + 1 < ts.Length && ts[i + 1] - ts[i] > 1e-6f)
            {
                var midSdf = SanitizeSdf(h.SignedDistance(Vector2.Lerp(a, b, 0.5f * (ts[i] + ts[i + 1]))));
                if (midSdf < minSdf)
                    minSdf = midSdf;
            }
        }
        return minSdf;
    }

    private static void SortSmallSpan(Span<float> values)
    {
        for (var i = 1; i < values.Length; i++)
        {
            var key = values[i];
            var j = i - 1;
            while (j >= 0 && values[j] > key)
            {
                values[j + 1] = values[j];
                j--;
            }
            values[j + 1] = key;
        }
    }

    private static void AddCriticalT(Span<float> ts, ref int count, float t)
    {
        if (!float.IsFinite(t) || t < 0f || t > 1f || count >= ts.Length)
            return;
        ts[count++] = t;
    }

    private static void AddClosestPointT(Span<float> ts, ref int count, Vector2 a, Vector2 b, Vector2 p)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        if (lenSq <= 1e-10f)
            return;
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f);
        AddCriticalT(ts, ref count, t);
    }

    private static void AddCircleIntersectionTs(Span<float> ts, ref int count, Vector2 a, Vector2 b, float radius)
    {
        var d = b - a;
        var qa = d.LengthSquared();
        if (qa <= 1e-10f)
            return;
        var qb = 2f * Vector2.Dot(a, d);
        var qc = a.LengthSquared() - (radius * radius);
        var disc = (qb * qb) - (4f * qa * qc);
        if (disc < 0f)
            return;
        var sqrtDisc = MathF.Sqrt(disc);
        var inv2A = 0.5f / qa;
        AddCriticalT(ts, ref count, (-qb - sqrtDisc) * inv2A);
        if (sqrtDisc > 1e-6f)
            AddCriticalT(ts, ref count, (-qb + sqrtDisc) * inv2A);
    }

    private static void AddLineThroughOriginCrossingT(Span<float> ts, ref int count, Vector2 a, Vector2 b, float nx, float ny)
    {
        var da = (a.X * nx) + (a.Y * ny);
        var db = (b.X * nx) + (b.Y * ny);
        var denom = db - da;
        if (MathF.Abs(denom) <= DegenerateEps)
            return;
        var t = -da / denom;
        if (t > 0f && t < 1f)
            AddCriticalT(ts, ref count, t);
    }

    private static void AddAxisCrossings(Span<float> ts, ref int count, float aCoord, float bCoord, float c0, float c1, float c2, float c3)
    {
        var delta = bCoord - aCoord;
        if (MathF.Abs(delta) <= DegenerateEps)
            return;
        var inv = 1f / delta;
        AddCriticalT(ts, ref count, (c0 - aCoord) * inv);
        AddCriticalT(ts, ref count, (c1 - aCoord) * inv);
        AddCriticalT(ts, ref count, (c2 - aCoord) * inv);
        AddCriticalT(ts, ref count, (c3 - aCoord) * inv);
    }

    private static Vector2 ToLocal(Vector2 origin, float sin, float cos, Vector2 p)
    {
        var dx = p.X - origin.X;
        var dz = p.Y - origin.Y;
        return new Vector2((dx * sin) + (dz * cos), (dx * cos) - (dz * sin));
    }

    internal static float PointToSegmentDistance(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var lenSq = ab.LengthSquared();
        var t = lenSq > 1e-10f ? Math.Clamp(Vector2.Dot(p - a, ab) / lenSq, 0f, 1f) : 0f;
        return Vector2.Distance(p, a + (ab * t));
    }

    internal static float SegmentToSegmentDistance(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1)
    {
        if (TrySegmentIntersectionT(a0, a1, b0, b1, out _))
            return 0f;

        var d0 = PointToSegmentDistance(a0, b0, b1);
        var d1 = PointToSegmentDistance(a1, b0, b1);
        var d2 = PointToSegmentDistance(b0, a0, a1);
        var d3 = PointToSegmentDistance(b1, a0, a1);
        return MathF.Min(MathF.Min(d0, d1), MathF.Min(d2, d3));
    }

    internal static bool TrySegmentIntersectionT(Vector2 a0, Vector2 a1, Vector2 b0, Vector2 b1, out float t)
    {
        t = 0f;
        var r = a1 - a0;
        var s = b1 - b0;
        var denom = Cross2D(r, s);
        var qp = b0 - a0;
        if (MathF.Abs(denom) <= 1e-8f)
        {
            if (MathF.Abs(Cross2D(qp, r)) > 1e-6f)
                return false;
            var rLenSq = r.LengthSquared();
            if (rLenSq <= 1e-10f)
                return PointToSegmentDistance(a0, b0, b1) <= 1e-6f;
            var t0 = Vector2.Dot(b0 - a0, r) / rLenSq;
            var t1 = Vector2.Dot(b1 - a0, r) / rLenSq;
            if (t0 > t1)
                (t0, t1) = (t1, t0);
            if (t1 < 0f || t0 > 1f)
                return false;
            t = Math.Clamp(0.5f * (MathF.Max(0f, t0) + MathF.Min(1f, t1)), 0f, 1f);
            return true;
        }

        var u = Cross2D(qp, s) / denom;
        var v = Cross2D(qp, r) / denom;
        if (u < -1e-6f || u > 1f + 1e-6f || v < -1e-6f || v > 1f + 1e-6f)
            return false;
        t = Math.Clamp(u, 0f, 1f);
        return true;
    }

    private static float Cross2D(Vector2 u, Vector2 v) => (u.X * v.Y) - (u.Y * v.X);

    private static bool ValidNonNegative(float value) => float.IsFinite(value) && value >= 0f;

    private static bool IsFinite(Vector2 v) => float.IsFinite(v.X) && float.IsFinite(v.Y);

    private static float SanitizeSdf(float sdf) => float.IsNaN(sdf) ? float.NegativeInfinity : sdf;
}
