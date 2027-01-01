using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 不可变预烘焙复杂多边形场地几何（支持多外轮廓、多孔洞、凹多边形及 &gt;8 顶点，全部查询热路径零堆分配）。
/// </summary>
public sealed class ComplexPolygonArena
{
    private readonly struct PolyRange
    {
        public readonly int VertexStart;
        public readonly int VertexCount;
        public readonly int EdgeStart;
        public readonly int EdgeCount;
        public readonly bool IsHole;
        public readonly Vector2 Min;
        public readonly Vector2 Max;

        public PolyRange(int vStart, int vCount, int eStart, int eCount, bool isHole, Vector2 min, Vector2 max)
        {
            VertexStart = vStart;
            VertexCount = vCount;
            EdgeStart = eStart;
            EdgeCount = eCount;
            IsHole = isHole;
            Min = min;
            Max = max;
        }
    }

    private readonly struct BakedEdge
    {
        public readonly Vector2 A;
        public readonly Vector2 B;
        public readonly Vector2 AB;
        public readonly float InvLenSq;
        public readonly Vector2 InwardNormal;

        public BakedEdge(Vector2 a, Vector2 b, bool isHole)
        {
            A = a;
            B = b;
            AB = b - a;
            var lenSq = AB.LengthSquared();
            InvLenSq = lenSq > 1e-12f ? 1f / lenSq : 0f;
            var len = lenSq > 1e-12f ? MathF.Sqrt(lenSq) : 1f;
            // 外环规范化为 CCW，内法线为 (-AB.Y, AB.X)/len；孔洞环规范化为 CCW 后相对可行走域的外/内方向取反。
            var nx = -AB.Y / len;
            var ny = AB.X / len;
            InwardNormal = isHole ? new Vector2(-nx, -ny) : new Vector2(nx, ny);
        }
    }

    private readonly struct BakedTriangle
    {
        public readonly Vector2 A;
        public readonly Vector2 B;
        public readonly Vector2 C;

        public BakedTriangle(Vector2 a, Vector2 b, Vector2 c)
        {
            A = a;
            B = b;
            C = c;
        }
    }

    private readonly Vector2[] _vertices;
    private readonly BakedEdge[] _edges;
    private readonly PolyRange[] _parts;
    private readonly BakedTriangle[] _triangles;
    private readonly BakedTriangle[] _holeTriangles;

    /// <summary>外轮廓多部件数量。</summary>
    public int OuterPartCount { get; }
    /// <summary>内部孔洞数量。</summary>
    public int HoleCount { get; }
    /// <summary>全部部件数量（含外轮廓与孔洞）。</summary>
    public int PartCount => _parts.Length;
    /// <summary>全部顶点总数。</summary>
    public int TotalVertexCount => _vertices.Length;
    /// <summary>预烘焙外轮廓三角剖分数量。</summary>
    public int TriangleCount => _triangles.Length;
    /// <summary>预烘焙孔洞三角剖分数量。</summary>
    public int HoleTriangleCount => _holeTriangles.Length;
    /// <summary>全局包围盒最小角。</summary>
    public Vector2 Min { get; }
    /// <summary>全局包围盒最大角。</summary>
    public Vector2 Max { get; }
    /// <summary>场地几何质心。</summary>
    public Vector2 Centroid { get; }

    private ComplexPolygonArena(
        Vector2[] vertices,
        BakedEdge[] edges,
        PolyRange[] parts,
        BakedTriangle[] triangles,
        BakedTriangle[] holeTriangles,
        int outerPartCount,
        int holeCount,
        Vector2 min,
        Vector2 max,
        Vector2 centroid)
    {
        _vertices = vertices;
        _edges = edges;
        _parts = parts;
        _triangles = triangles;
        _holeTriangles = holeTriangles;
        OuterPartCount = outerPartCount;
        HoleCount = holeCount;
        Min = min;
        Max = max;
        Centroid = centroid;
    }

    /// <summary>从单个简单多边形（支持凹多边形及任意顶点数）构建不可变场地。</summary>
    public static ComplexPolygonArena FromPolygon(ReadOnlySpan<Vector2> outer)
    {
        var list = new Vector2[outer.Length];
        outer.CopyTo(list);
        return Create([list], null);
    }

    /// <summary>从多外轮廓与多孔洞构建不可变预烘焙复杂多边形场地。</summary>
    public static ComplexPolygonArena Create(
        IReadOnlyList<Vector2[]> outerParts,
        IReadOnlyList<Vector2[]>? holes = null)
    {
        ArgumentNullException.ThrowIfNull(outerParts);

        var vertList = new List<Vector2>();
        var edgeList = new List<BakedEdge>();
        var partList = new List<PolyRange>();
        var triList = new List<BakedTriangle>();
        var holeTriList = new List<BakedTriangle>();

        var outerCount = 0;
        var holeCount = 0;
        var min = new Vector2(float.PositiveInfinity, float.PositiveInfinity);
        var max = new Vector2(float.NegativeInfinity, float.NegativeInfinity);
        var centroidSum = Vector2.Zero;
        var centroidWeight = 0;

        for (var p = 0; p < outerParts.Count; p++)
        {
            var raw = outerParts[p];
            if (raw is null || raw.Length < 3)
                continue;
            AppendRing(raw, isHole: false, vertList, edgeList, partList, triList, ref min, ref max, ref centroidSum, ref centroidWeight);
            outerCount++;
        }

        if (holes is not null)
        {
            for (var h = 0; h < holes.Count; h++)
            {
                var raw = holes[h];
                if (raw is null || raw.Length < 3)
                    continue;
                AppendRing(raw, isHole: true, vertList, edgeList, partList, holeTriList, ref min, ref max, ref centroidSum, ref centroidWeight);
                holeCount++;
            }
        }

        if (outerCount == 0)
        {
            min = Vector2.Zero;
            max = Vector2.Zero;
        }

        var centroid = centroidWeight > 0 ? centroidSum / centroidWeight : (min + max) * 0.5f;
        return new ComplexPolygonArena(
            vertList.ToArray(),
            edgeList.ToArray(),
            partList.ToArray(),
            triList.ToArray(),
            holeTriList.ToArray(),
            outerCount,
            holeCount,
            min,
            max,
            centroid);
    }

    /// <summary>获取指定部件的 CCW 顶点切片及是否为孔洞（零堆分配）。</summary>
    public ReadOnlySpan<Vector2> GetPartVertices(int partIndex, out bool isHole)
    {
        ref readonly var part = ref _parts[partIndex];
        isHole = part.IsHole;
        return _vertices.AsSpan(part.VertexStart, part.VertexCount);
    }

    /// <summary>读取指定索引的外轮廓预烘焙三角形（零堆分配）。</summary>
    public void GetTriangle(int triangleIndex, out Vector2 a, out Vector2 b, out Vector2 c)
    {
        ref readonly var tri = ref _triangles[triangleIndex];
        a = tri.A;
        b = tri.B;
        c = tri.C;
    }

    /// <summary>读取指定索引的孔洞预烘焙三角形（零堆分配）。</summary>
    public void GetHoleTriangle(int triangleIndex, out Vector2 a, out Vector2 b, out Vector2 c)
    {
        ref readonly var tri = ref _holeTriangles[triangleIndex];
        a = tri.A;
        b = tri.B;
        c = tri.C;
    }

    /// <summary>计算所有外轮廓顶点到 <paramref name="origin"/> 的最大距离（无外环返回 0，零堆分配）。</summary>
    public float ComputeMaxRadiusFrom(Vector2 origin)
    {
        var maxDistSq = 0f;
        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            if (part.IsHole)
                continue;
            var end = part.VertexStart + part.VertexCount;
            for (var v = part.VertexStart; v < end; v++)
            {
                var dSq = Vector2.DistanceSquared(origin, _vertices[v]);
                if (dSq > maxDistSq)
                    maxDistSq = dSq;
            }
        }
        return maxDistSq > 0f ? MathF.Sqrt(maxDistSq) : 0f;
    }

    /// <summary>计算场地包围盒（零堆分配）。</summary>
    public void ComputeAabb(out Vector2 min, out Vector2 max)
    {
        min = Min;
        max = Max;
    }

    /// <summary>判断点是否位于有效可行走区域内（正内缩 = 向边界内收缩；零堆分配）。</summary>
    public bool Contains(Vector2 point, float inset = 0f) =>
        SignedDistance(point, inset) >= 0f;

    /// <summary>计算点相对于合法区域的有符号距离（正值 = 区域内，负值 = 区域外；零堆分配）。</summary>
    public float SignedDistance(Vector2 point, float inset = 0f)
    {
        if (OuterPartCount == 0)
            return float.PositiveInfinity;

        var insideAnyOuter = false;
        var minDistSq = float.PositiveInfinity;
        var insideAnyHole = false;

        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            var verts = _vertices.AsSpan(part.VertexStart, part.VertexCount);
            var inRing = PointInRing(point, verts);
            if (!part.IsHole && inRing)
                insideAnyOuter = true;
            else if (part.IsHole && inRing)
                insideAnyHole = true;

            // 包围盒下界剪枝：若点到包围盒最近平方距离已大于当前最小边距离，跳过该部件的边遍历。
            var dx = point.X < part.Min.X ? part.Min.X - point.X : (point.X > part.Max.X ? point.X - part.Max.X : 0f);
            var dy = point.Y < part.Min.Y ? part.Min.Y - point.Y : (point.Y > part.Max.Y ? point.Y - part.Max.Y : 0f);
            if ((dx * dx) + (dy * dy) > minDistSq)
                continue;

            var edgeEnd = part.EdgeStart + part.EdgeCount;
            for (var e = part.EdgeStart; e < edgeEnd; e++)
            {
                var dSq = PointToEdgeDistSq(point, in _edges[e], out _);
                if (dSq < minDistSq)
                    minDistSq = dSq;
            }
        }

        var dist = MathF.Sqrt(minDistSq);
        var inside = insideAnyOuter && !insideAnyHole;
        return (inside ? dist : -dist) - inset;
    }

    /// <summary>将任意点钳制投影至合法可行走区域内（零堆分配）。</summary>
    public Vector2 Clamp(Vector2 point, float inset = 0f)
    {
        if (OuterPartCount == 0)
            return point;

        if (SignedDistance(point, inset) >= 0f)
            return point;

        var bestDistSq = float.PositiveInfinity;
        var bestPoint = Centroid;
        var found = false;

        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            var edgeEnd = part.EdgeStart + part.EdgeCount;
            for (var e = part.EdgeStart; e < edgeEnd; e++)
            {
                ref readonly var edge = ref _edges[e];
                var dSq = PointToEdgeDistSq(point, in edge, out var closest);
                if (dSq >= bestDistSq)
                    continue;

                var candidate = inset != 0f ? closest + (edge.InwardNormal * inset) : closest;
                if (inset <= 0f || SignedDistance(candidate, inset - 1e-3f) >= 0f)
                {
                    bestDistSq = dSq;
                    bestPoint = candidate;
                    found = true;
                }
            }
        }

        if (found)
            return bestPoint;

        // 兜底：返回到最近边的内偏投影（若为极窄区域或深凹尖角，则回退到最深内点近似）。
        for (var i = 0; i < _parts.Length; i++)
        {
            ref readonly var part = ref _parts[i];
            var edgeEnd = part.EdgeStart + part.EdgeCount;
            for (var e = part.EdgeStart; e < edgeEnd; e++)
            {
                ref readonly var edge = ref _edges[e];
                var dSq = PointToEdgeDistSq(point, in edge, out var closest);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    bestPoint = closest + (edge.InwardNormal * MathF.Max(0f, inset));
                }
            }
        }

        return bestPoint;
    }

    /// <summary>沿单位方向射线求首次离开合法可行走区域的边界交点（零堆分配）。</summary>
    public bool TryRaycastExit(
        Vector2 origin,
        Vector2 dirUnit,
        float maxDistance,
        out float hitDistance,
        out Vector2 hitPoint,
        float inset = 0f)
    {
        hitDistance = 0f;
        hitPoint = origin;

        var dirLen = dirUnit.Length();
        if (OuterPartCount == 0 || dirLen < 1e-6f || maxDistance <= 0f)
            return false;

        dirUnit /= dirLen;
        var hasHit = false;
        var bestT = maxDistance;
        var effInset = MathF.Max(0f, inset);

        for (var i = 0; i < _edges.Length; i++)
        {
            ref readonly var edge = ref _edges[i];
            var denom = Cross(dirUnit, edge.AB);
            if (MathF.Abs(denom) < 1e-7f)
                continue;

            var oa = edge.A - origin;
            var t = Cross(oa, edge.AB) / denom;
            var u = Cross(oa, dirUnit) / denom;
            if (t < 0f || t > bestT || u < -1e-5f || u > 1f + 1e-5f)
                continue;

            // 仅考虑朝向可行走域外部穿出的边（点乘内法线 < 0）。
            if (Vector2.Dot(dirUnit, edge.InwardNormal) >= 0f)
                continue;

            hasHit = true;
            bestT = t;
        }

        if (!hasHit)
            return false;

        if (effInset > 0f)
        {
            // 按边法向将击中距离适当回退，保证落点位于 inset 安全域内。
            var adjusted = MathF.Max(0f, bestT - effInset);
            while (adjusted > 0f && SignedDistance(origin + (dirUnit * adjusted), effInset) < 0f)
                adjusted = MathF.Max(0f, adjusted - 0.1f);
            bestT = adjusted;
        }

        hitDistance = bestT;
        hitPoint = origin + (dirUnit * bestT);
        return true;
    }

    private static void AppendRing(
        Vector2[] raw,
        bool isHole,
        List<Vector2> vertList,
        List<BakedEdge> edgeList,
        List<PolyRange> partList,
        List<BakedTriangle> triList,
        ref Vector2 globalMin,
        ref Vector2 globalMax,
        ref Vector2 centroidSum,
        ref int centroidWeight)
    {
        var copy = new List<Vector2>(raw.Length);
        for (var i = 0; i < raw.Length; i++)
        {
            var v = raw[i];
            if (!float.IsFinite(v.X) || !float.IsFinite(v.Y))
                continue;
            if (copy.Count > 0 && Vector2.DistanceSquared(copy[^1], v) < 1e-8f)
                continue;
            copy.Add(v);
        }
        if (copy.Count > 2 && Vector2.DistanceSquared(copy[^1], copy[0]) < 1e-8f)
            copy.RemoveAt(copy.Count - 1);
        if (copy.Count < 3)
            return;

        // 统一规范化为 CCW 绕序，使内/外法线符号完全确定。
        if (ComputeSignedArea2(copy) < 0f)
            copy.Reverse();

        var vStart = vertList.Count;
        var eStart = edgeList.Count;
        var rMin = copy[0];
        var rMax = copy[0];

        for (var i = 0; i < copy.Count; i++)
        {
            var v = copy[i];
            vertList.Add(v);
            rMin = Vector2.Min(rMin, v);
            rMax = Vector2.Max(rMax, v);
            if (!isHole)
            {
                centroidSum += v;
                centroidWeight++;
            }
        }

        for (var i = 0; i < copy.Count; i++)
        {
            var a = copy[i];
            var b = copy[(i + 1) % copy.Count];
            edgeList.Add(new BakedEdge(a, b, isHole));
        }

        globalMin = Vector2.Min(globalMin, rMin);
        globalMax = Vector2.Max(globalMax, rMax);
        partList.Add(new PolyRange(vStart, copy.Count, eStart, copy.Count, isHole, rMin, rMax));

        TriangulateEarClipping(copy, triList);
    }

    private static void TriangulateEarClipping(List<Vector2> ccwRing, List<BakedTriangle> outTris)
    {
        var n = ccwRing.Count;
        if (n < 3)
            return;
        if (n == 3)
        {
            outTris.Add(new BakedTriangle(ccwRing[0], ccwRing[1], ccwRing[2]));
            return;
        }

        var indices = new List<int>(n);
        for (var i = 0; i < n; i++)
            indices.Add(i);

        var guard = n * n;
        while (indices.Count > 3 && guard-- > 0)
        {
            var clipped = false;
            var count = indices.Count;
            for (var i = 0; i < count; i++)
            {
                var prev = ccwRing[indices[(i - 1 + count) % count]];
                var curr = ccwRing[indices[i]];
                var next = ccwRing[indices[(i + 1) % count]];

                if (Cross(curr - prev, next - prev) <= 1e-7f)
                    continue;

                var hasInside = false;
                for (var j = 0; j < count; j++)
                {
                    if (j == i || j == (i - 1 + count) % count || j == (i + 1) % count)
                        continue;
                    if (PointInTriangle(ccwRing[indices[j]], prev, curr, next))
                    {
                        hasInside = true;
                        break;
                    }
                }
                if (hasInside)
                    continue;

                outTris.Add(new BakedTriangle(prev, curr, next));
                indices.RemoveAt(i);
                clipped = true;
                break;
            }
            if (!clipped)
                break;
        }

        if (indices.Count == 3)
            outTris.Add(new BakedTriangle(ccwRing[indices[0]], ccwRing[indices[1]], ccwRing[indices[2]]));
    }

    private static bool PointInRing(Vector2 p, ReadOnlySpan<Vector2> verts) =>
        PolygonGeometry.ContainsPoint(p, verts);

    private static float PointToEdgeDistSq(Vector2 p, in BakedEdge edge, out Vector2 closest)
    {
        var t = edge.InvLenSq > 0f ? Math.Clamp(Vector2.Dot(p - edge.A, edge.AB) * edge.InvLenSq, 0f, 1f) : 0f;
        closest = edge.A + (edge.AB * t);
        return Vector2.DistanceSquared(p, closest);
    }

    private static bool PointInTriangle(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var c1 = Cross(b - a, p - a);
        var c2 = Cross(c - b, p - b);
        var c3 = Cross(a - c, p - c);
        return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
    }

    private static float ComputeSignedArea2(List<Vector2> verts)
    {
        var area2 = 0f;
        for (var i = 0; i < verts.Count; i++)
        {
            var a = verts[i];
            var b = verts[(i + 1) % verts.Count];
            area2 += (a.X * b.Y) - (b.X * a.Y);
        }
        return area2;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);
}
