using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 零堆分配场地几何裁切引擎：将危险原语、视线阴影与场地底板按真实场地轮廓（含旋转矩形、凸多边形、带孔洞组合与复杂多边形）精确裁切。
/// 所有内部凸多边形统一遵守世界 <c>(X, Z)</c> 平面数学 CCW 绕序（<c>Cross(v1 - v0, v2 - v1) &gt; 0</c>）。
/// </summary>
public static class ArenaShapeClipper
{
    /// <summary>圆形场地离散化边数。</summary>
    public const int ArenaCircleSegments = 64;

    /// <summary>圆形孔洞抠除离散化边数（配合 AABB 预切兼顾雷达精度与片数控制）。</summary>
    public const int HoleCircleSegments = 32;

    /// <summary>圆形/月环危险原语离散化边数。</summary>
    public const int HazardCircleSegments = 48;

    private const float PlaneEps = 1e-5f;
    private const float DedupDistSq = 1e-8f;
    private const float MinArea2 = 1e-4f;
    private const float MinIntervalLen = 1e-4f;
    private const int ConeArcSegments = 28;
    private const int CapsuleCapSegments = 14;
    private const int LoSShadowArcSegments = 8;
    private const int MaxSegmentIntervals = 64;
    private const float UnionTouchEps = 1e-3f;
    private const int MaxUnionSteps = 512;
    private const float OuterEdgeProbeEps = 5e-3f;
    private const float MinOuterEdgeLenSq = 1e-6f;

    /// <summary>按给定场地轮廓裁切单个危险原语的填充片与可选轮廓线段。</summary>
    public static void ClipHazard<TConsumer>(
        in ArenaBounds arena,
        in HazardPrimitive prim,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (arena.IsUnbounded || !float.IsFinite(prim.Origin.X) || !float.IsFinite(prim.Origin.Y))
            return;

        switch (prim.Kind)
        {
            case HazardKind.Circle:
                ClipCircleHazard(in arena, prim.Origin, MathF.Max(0.1f, prim.Param1), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.Donut:
                ClipDonutHazard(in arena, prim.Origin, MathF.Max(0f, prim.Param2), MathF.Max(0.1f, prim.Param1), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.Cone:
                ClipConeHazard(in arena, prim.Origin, prim.FacingRadians, MathF.Max(0.1f, prim.Param1), Math.Clamp(prim.Param2, 0f, MathF.PI), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.DonutSector:
                ClipDonutSectorHazard(
                    in arena,
                    prim.Origin,
                    prim.FacingRadians,
                    MathF.Max(0f, prim.Param2),
                    MathF.Max(0.1f, prim.Param1),
                    Math.Clamp(prim.Param3, 0f, MathF.PI),
                    workspace,
                    ref consumer,
                    emitStroke);
                break;

            case HazardKind.Rect:
                ClipRectHazard(in arena, prim.Origin, prim.FacingRadians, MathF.Max(0f, prim.Param1), MathF.Max(0f, prim.Param3), MathF.Max(0f, prim.Param2), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.Cross:
                ClipCrossHazard(in arena, prim.Origin, prim.FacingRadians, MathF.Max(0f, prim.Param1), MathF.Max(0f, prim.Param2), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.Capsule:
                ClipCapsuleHazard(in arena, prim.Origin, prim.SecondaryPoint, MathF.Max(0.1f, prim.Param1), workspace, ref consumer, emitStroke);
                break;

            case HazardKind.Polygon when prim.VertexCount >= 3:
                ClipArbitraryHazardPolygon(in arena, in prim, workspace, ref consumer, emitStroke);
                break;

            case HazardKind.LineOfSight:
            {
                var maxRange = MathF.Max(0.5f, prim.Param1);
                if (prim.LoSMode == LineOfSightMode.Rect)
                {
                    var hw = prim.Param2 > 0f ? prim.Param2 : maxRange;
                    ClipRectHazard(in arena, prim.Origin, prim.FacingRadians, maxRange, 0f, hw, workspace, ref consumer, emitStroke);
                }
                else
                {
                    ClipCircleHazard(in arena, prim.Origin, maxRange, workspace, ref consumer, emitStroke);
                }
                break;
            }

            case HazardKind.ArcCapsule:
            {
                var halfW = MathF.Max(0.05f, prim.Param3);
                var innerR = MathF.Max(0f, prim.Param1 - halfW);
                var outerR = MathF.Max(0.1f, prim.Param1 + halfW);
                var halfAngle = Math.Clamp(prim.Param2, 0f, MathF.PI);
                ClipDonutSectorHazard(in arena, prim.Origin, prim.FacingRadians, innerR, outerR, halfAngle, workspace, ref consumer, emitStroke);
                break;
            }
        }
    }

    /// <summary>
    /// 将单个已裁切的 CCW 凸多边形与本帧已绘制的危险区凸片池做增量差集并输出互不重叠的残片，
    /// 使相邻或重叠的危险区自然无缝拼合且不产生半透明重叠加深分界。
    /// </summary>
    public static void EmitUnionConvexFill<TConsumer>(
        ReadOnlySpan<Vector2> polyCcw,
        int groupId,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        uint color = 0u)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (polyCcw.Length < 3 || ComputeSignedArea2(polyCcw) <= MinArea2)
            return;

        var snapshotCovCount = workspace.CoveredCount;
        if (snapshotCovCount == 0)
        {
            ComputeAabb(polyCcw, out var min, out var max);
            consumer.AcceptConvexFill(polyCcw);
            workspace.TryAddCovered(polyCcw, min, max, groupId, color);
            return;
        }

        workspace.ResetUnionStack();
        EmitOrPushUnionTask(polyCcw, 0, snapshotCovCount, groupId, color, workspace, ref consumer);

        var steps = 0;
        Span<Vector2> aabbRect = stackalloc Vector2[4];
        while (workspace.TryPopUnionStack(workspace.UnionActivePoly, out var activeCount, out var covIndex))
        {
            if (++steps > MaxUnionSteps)
            {
                // 极端弹幕超过步数护栏时直接输出剩余片，绝不静默丢片。
                consumer.AcceptConvexFill(workspace.UnionActivePoly.AsSpan(0, activeCount));
                while (workspace.TryPopUnionStack(workspace.UnionActivePoly, out var remPopCount, out _))
                    consumer.AcceptConvexFill(workspace.UnionActivePoly.AsSpan(0, remPopCount));
                return;
            }

            workspace.UnionActivePoly.AsSpan(0, activeCount).CopyTo(workspace.UnionRemA);
            var remSrc = workspace.UnionRemA;
            var remDst = workspace.UnionRemB;
            var remCount = activeCount;
            var nextCov = covIndex + 1;

            var covPoly = workspace.GetCoveredPolygon(covIndex);
            if (covPoly.Length > 6)
            {
                var cMin = workspace.CoveredMin[covIndex];
                var cMax = workspace.CoveredMax[covIndex];
                aabbRect[0] = new Vector2(cMin.X, cMin.Y);
                aabbRect[1] = new Vector2(cMax.X, cMin.Y);
                aabbRect[2] = new Vector2(cMax.X, cMax.Y);
                aabbRect[3] = new Vector2(cMin.X, cMax.Y);
                SubtractUnionEdges(aabbRect, nextCov, snapshotCovCount, groupId, color, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
                if (remCount < 3 || ComputeSignedArea2(remSrc.AsSpan(0, remCount)) <= MinArea2)
                    continue;
            }

            SubtractUnionEdges(covPoly, nextCov, snapshotCovCount, groupId, color, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
        }
    }

    /// <summary>
    /// 从当前已覆盖危险区凸片池提取所有真正裸露在最外层的边界线段（剔除与任意相邻/重叠凸片共享的内部拼接边），
    /// 供渲染器仅在外轮廓外侧绘制 1px 抗锯齿羽化裙边。
    /// </summary>
    public static void EmitCoveredOuterEdgeSegments<TConsumer>(
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IOuterEdgeConsumer
    {
        var covCount = workspace.CoveredCount;
        if (covCount <= 0)
            return;

        Span<(float T0, float T1)> intervals = stackalloc (float, float)[MaxSegmentIntervals];
        for (var p = 0; p < covCount; p++)
        {
            var poly = workspace.GetCoveredPolygon(p);
            var n = poly.Length;
            var color = workspace.GetCoveredColor(p);
            for (var e = 0; e < n; e++)
            {
                var a = poly[e];
                var b = poly[(e + 1) % n];
                var edge = b - a;
                var lenSq = edge.LengthSquared();
                if (lenSq < MinOuterEdgeLenSq)
                    continue;

                var invLen = 1f / MathF.Sqrt(lenSq);
                var outNormal = new Vector2(edge.Y * invLen, -edge.X * invLen);
                var pa = a + (outNormal * OuterEdgeProbeEps);
                var pb = b + (outNormal * OuterEdgeProbeEps);
                var eMin = Vector2.Min(pa, pb);
                var eMax = Vector2.Max(pa, pb);

                intervals[0] = (0f, 1f);
                var intCount = 1;
                for (var q = 0; q < covCount && intCount > 0; q++)
                {
                    if (q == p)
                        continue;

                    var cMin = workspace.CoveredMin[q];
                    var cMax = workspace.CoveredMax[q];
                    if (eMax.X < cMin.X || eMin.X > cMax.X || eMax.Y < cMin.Y || eMin.Y > cMax.Y)
                        continue;

                    if (TryClipSegmentConvex(pa, pb, workspace.GetCoveredPolygon(q), out var cut0, out var cut1)
                        && cut1 > cut0 + 1e-5f)
                    {
                        intCount = SubtractInterval(intervals, intCount, cut0, cut1);
                    }
                }

                for (var k = 0; k < intCount; k++)
                {
                    var iv = intervals[k];
                    if (iv.T1 - iv.T0 <= MinIntervalLen)
                        continue;

                    var s0 = Vector2.Lerp(a, b, iv.T0);
                    var s1 = Vector2.Lerp(a, b, iv.T1);
                    if (Vector2.DistanceSquared(s0, s1) > MinOuterEdgeLenSq)
                        consumer.AcceptOuterEdge(s0, s1, color);
                }
            }
        }
    }

    /// <summary>按场地轮廓裁切视线遮挡（LoS）单个遮挡体后方的安全阴影区。</summary>
    public static void ClipLineOfSightShadow<TConsumer>(
        in ArenaBounds arena,
        in HazardPrimitive prim,
        in LineOfSightBlocker blocker,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (arena.IsUnbounded
            || !float.IsFinite(prim.Origin.X) || !float.IsFinite(prim.Origin.Y)
            || !float.IsFinite(blocker.CenterXZ.X) || !float.IsFinite(blocker.CenterXZ.Y)
            || blocker.RadiusYalms <= 0.05f)
            return;

        var maxRange = MathF.Max(0.5f, prim.Param1);
        if (prim.LoSMode == LineOfSightMode.Rect)
        {
            var startOffset = prim.LoSSafeInsideHitbox ? -blocker.RadiusYalms : 0.1f;
            var rectDir = HazardPrimitive.DirectionFromFacing(prim.FacingRadians);
            var shadowOrigin = blocker.CenterXZ + (rectDir * startOffset);
            var shadowLen = MathF.Max(0.5f, maxRange + blocker.RadiusYalms);
            ClipRectHazard(in arena, shadowOrigin, prim.FacingRadians, shadowLen, 0f, blocker.RadiusYalms, workspace, ref consumer);
            return;
        }

        var toB = blocker.CenterXZ - prim.Origin;
        var distB = toB.Length();
        if (distB <= blocker.RadiusYalms + 1e-3f)
            return;

        var angleToB = MathF.Atan2(toB.X, toB.Y);
        var halfAngle = MathF.Asin(Math.Clamp(blocker.RadiusYalms / distB, 0f, 1f));
        var innerR = prim.LoSSafeInsideHitbox ? MathF.Max(0f, distB - blocker.RadiusYalms) : (distB + 0.1f);
        var outerR = MathF.Max(innerR + 0.5f, maxRange);
        ClipDonutSectorCore(in arena, prim.Origin, angleToB, innerR, outerR, halfAngle, LoSShadowArcSegments, workspace, ref consumer);
    }

    /// <summary>发出精确挖空后的场地底板填充凸多边形（专供带孔洞组合场地与复杂多边形场地使用）。</summary>
    public static void EmitArenaDeckFill<TConsumer>(
        in ArenaBounds arena,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        switch (arena.Kind)
        {
            case ArenaBoundsKind.Unbounded:
                return;

            case ArenaBoundsKind.Circle:
            {
                var count = BuildCirclePolygonCcw(arena.Center, arena.Param1, workspace.UnitCircle64, workspace.Subject);
                if (count >= 3)
                    consumer.AcceptConvexFill(workspace.Subject.AsSpan(0, count));
                break;
            }

            case ArenaBoundsKind.Rect:
            {
                arena.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                Span<Vector2> rect = stackalloc Vector2[4] { v0, v1, v2, v3 };
                consumer.AcceptConvexFill(rect);
                break;
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = arena.Vertices;
                if (!verts.IsDefaultOrEmpty && verts.Length >= 3)
                    consumer.AcceptConvexFill(verts.AsSpan());
                break;
            }

            case ArenaBoundsKind.Composite:
            {
                var parts = arena.Holes;
                if (parts.IsDefaultOrEmpty)
                    return;

                var outer = parts[0];
                var outerCount = BuildBoundsConvexPolygonCcw(in outer, workspace.UnitCircle64, workspace.Subject);
                if (outerCount < 3)
                    return;

                if (parts.Length == 1)
                {
                    consumer.AcceptConvexFill(workspace.Subject.AsSpan(0, outerCount));
                    return;
                }

                var holes = parts.AsSpan()[1..];
                PrepareCompositeHoleAabbs(holes, workspace);
                EmitWithoutCompositeHoles(workspace.Subject.AsSpan(0, outerCount), holes, workspace, ref consumer);
                break;
            }

            case ArenaBoundsKind.ComplexPolygon when arena.ComplexPolygon is { } complex:
            {
                var triCount = complex.TriangleCount;
                var holeTriCount = complex.HoleTriangleCount;
                if (holeTriCount > 0)
                    PrepareComplexHoleAabbs(complex, holeTriCount, workspace);

                Span<Vector2> tri = stackalloc Vector2[3];
                for (var t = 0; t < triCount; t++)
                {
                    complex.GetTriangle(t, out tri[0], out tri[1], out tri[2]);
                    if (holeTriCount == 0)
                    {
                        consumer.AcceptConvexFill(tri);
                        continue;
                    }

                    EmitWithoutComplexHoles(tri, complex, holeTriCount, workspace, ref consumer);
                }
                break;
            }
        }
    }

    /// <summary>按场地轮廓裁切任意世界坐标 CCW 凸多边形并提交填充片。</summary>
    public static void ClipConvexPolygon<TConsumer>(
        in ArenaBounds arena,
        ReadOnlySpan<Vector2> subjectCcw,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (subjectCcw.Length < 3 || arena.IsUnbounded)
            return;

        switch (arena.Kind)
        {
            case ArenaBoundsKind.Circle:
            {
                var n = ClipConvexAgainstCircle(subjectCcw, arena.Center, arena.Param1, workspace, workspace.TempA);
                if (n >= 3)
                    consumer.AcceptConvexFill(workspace.TempA.AsSpan(0, n));
                break;
            }

            case ArenaBoundsKind.Rect:
            {
                arena.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                Span<Vector2> rect = stackalloc Vector2[4] { v0, v1, v2, v3 };
                if (!BoundsOverlap(subjectCcw, rect))
                    return;
                var n = ClipConvexAgainstConvex(subjectCcw, rect, workspace.TempA, workspace.TempB);
                if (n >= 3 && MathF.Abs(ComputeSignedArea2(workspace.TempA.AsSpan(0, n))) > MinArea2)
                    consumer.AcceptConvexFill(workspace.TempA.AsSpan(0, n));
                break;
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = arena.Vertices;
                if (verts.IsDefaultOrEmpty || verts.Length < 3)
                    return;
                var clip = verts.AsSpan();
                if (!BoundsOverlap(subjectCcw, clip))
                    return;
                var n = ClipConvexAgainstConvex(subjectCcw, clip, workspace.TempA, workspace.TempB);
                if (n >= 3 && MathF.Abs(ComputeSignedArea2(workspace.TempA.AsSpan(0, n))) > MinArea2)
                    consumer.AcceptConvexFill(workspace.TempA.AsSpan(0, n));
                break;
            }

            case ArenaBoundsKind.Composite:
            {
                var parts = arena.Holes;
                if (parts.IsDefaultOrEmpty)
                    return;

                var outer = parts[0];
                var n = ClipConvexAgainstSingleConvexBounds(subjectCcw, in outer, workspace, workspace.TempA);
                if (n < 3)
                    return;

                if (parts.Length == 1)
                {
                    consumer.AcceptConvexFill(workspace.TempA.AsSpan(0, n));
                    return;
                }

                var holes = parts.AsSpan()[1..];
                PrepareCompositeHoleAabbs(holes, workspace);
                EmitWithoutCompositeHoles(workspace.TempA.AsSpan(0, n), holes, workspace, ref consumer);
                break;
            }

            case ArenaBoundsKind.ComplexPolygon when arena.ComplexPolygon is { } complex:
            {
                ComputeAabb(subjectCcw, out var sMin, out var sMax);
                if (sMax.X < complex.Min.X || sMin.X > complex.Max.X || sMax.Y < complex.Min.Y || sMin.Y > complex.Max.Y)
                    return;

                var triCount = complex.TriangleCount;
                var holeTriCount = complex.HoleTriangleCount;
                if (holeTriCount > 0)
                    PrepareComplexHoleAabbs(complex, holeTriCount, workspace);

                Span<Vector2> tri = stackalloc Vector2[3];
                for (var t = 0; t < triCount; t++)
                {
                    complex.GetTriangle(t, out tri[0], out tri[1], out tri[2]);
                    ComputeAabb(tri, out var tMin, out var tMax);
                    if (sMax.X < tMin.X || sMin.X > tMax.X || sMax.Y < tMin.Y || sMin.Y > tMax.Y)
                        continue;

                    var n = ClipConvexAgainstConvex(subjectCcw, tri, workspace.TempA, workspace.TempB);
                    if (n < 3 || MathF.Abs(ComputeSignedArea2(workspace.TempA.AsSpan(0, n))) <= MinArea2)
                        continue;

                    if (holeTriCount == 0)
                    {
                        consumer.AcceptConvexFill(workspace.TempA.AsSpan(0, n));
                        continue;
                    }

                    EmitWithoutComplexHoles(workspace.TempA.AsSpan(0, n), complex, holeTriCount, workspace, ref consumer);
                }
                break;
            }
        }
    }

    /// <summary>按场地轮廓裁切圆形轮廓描边（用于首领判定圈等纯线框圆，零堆分配）。</summary>
    public static void ClipCircleStroke<TConsumer>(
        in ArenaBounds arena,
        Vector2 center,
        float radius,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (arena.IsUnbounded
            || !float.IsFinite(center.X) || !float.IsFinite(center.Y)
            || !float.IsFinite(radius) || radius <= 1e-4f)
            return;

        var unit = radius >= 8f ? workspace.UnitCircle64 : workspace.UnitCircleHazard;
        var count = unit.Length;
        var first = center + (unit[0] * radius);
        var prev = first;
        for (var i = 1; i < count; i++)
        {
            var curr = center + (unit[i] * radius);
            ClipStrokeSegment(in arena, prev, curr, workspace, ref consumer);
            prev = curr;
        }
        ClipStrokeSegment(in arena, prev, first, workspace, ref consumer);
    }

    /// <summary>按场地轮廓裁切世界坐标线段并提交可见子线段。</summary>
    public static void ClipStrokeSegment<TConsumer>(
        in ArenaBounds arena,
        Vector2 a,
        Vector2 b,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        _ = workspace;
        if (arena.IsUnbounded
            || !float.IsFinite(a.X) || !float.IsFinite(a.Y)
            || !float.IsFinite(b.X) || !float.IsFinite(b.Y))
            return;

        switch (arena.Kind)
        {
            case ArenaBoundsKind.Circle:
                if (TryClipSegmentCircle(a, b, arena.Center, arena.Param1, out var ct0, out var ct1) && ct1 - ct0 > MinIntervalLen)
                    consumer.AcceptStrokeSegment(Vector2.Lerp(a, b, ct0), Vector2.Lerp(a, b, ct1));
                break;

            case ArenaBoundsKind.Rect:
            {
                arena.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                Span<Vector2> rect = stackalloc Vector2[4] { v0, v1, v2, v3 };
                if (TryClipSegmentConvex(a, b, rect, out var rt0, out var rt1) && rt1 - rt0 > MinIntervalLen)
                    consumer.AcceptStrokeSegment(Vector2.Lerp(a, b, rt0), Vector2.Lerp(a, b, rt1));
                break;
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = arena.Vertices;
                if (!verts.IsDefaultOrEmpty && verts.Length >= 3
                    && TryClipSegmentConvex(a, b, verts.AsSpan(), out var pt0, out var pt1)
                    && pt1 - pt0 > MinIntervalLen)
                    consumer.AcceptStrokeSegment(Vector2.Lerp(a, b, pt0), Vector2.Lerp(a, b, pt1));
                break;
            }

            case ArenaBoundsKind.Composite:
            {
                var parts = arena.Holes;
                if (parts.IsDefaultOrEmpty)
                    return;

                if (!TryClipSegmentSingleBounds(a, b, parts[0], out var t0, out var t1) || t1 - t0 <= MinIntervalLen)
                    return;

                Span<(float T0, float T1)> intervals = stackalloc (float, float)[32];
                intervals[0] = (t0, t1);
                var count = 1;

                for (var h = 1; h < parts.Length && count > 0; h++)
                {
                    if (!TryClipSegmentSingleBounds(a, b, parts[h], out var h0, out var h1) || h1 - h0 <= MinIntervalLen)
                        continue;
                    count = SubtractInterval(intervals, count, h0, h1);
                }

                for (var i = 0; i < count; i++)
                {
                    var seg = intervals[i];
                    if (seg.T1 - seg.T0 > MinIntervalLen)
                        consumer.AcceptStrokeSegment(Vector2.Lerp(a, b, seg.T0), Vector2.Lerp(a, b, seg.T1));
                }
                break;
            }

            case ArenaBoundsKind.ComplexPolygon when arena.ComplexPolygon is { } complex:
            {
                Span<(float T0, float T1)> intervals = stackalloc (float, float)[MaxSegmentIntervals];
                var count = 0;
                Span<Vector2> tri = stackalloc Vector2[3];
                var triCount = complex.TriangleCount;
                for (var t = 0; t < triCount; t++)
                {
                    complex.GetTriangle(t, out tri[0], out tri[1], out tri[2]);
                    if (TryClipSegmentConvex(a, b, tri, out var s0, out var s1) && s1 - s0 > MinIntervalLen)
                    {
                        if (count < intervals.Length)
                            intervals[count++] = (s0, s1);
                    }
                }

                if (count == 0)
                    return;

                count = MergeIntervals(intervals, count);

                var holeTriCount = complex.HoleTriangleCount;
                for (var h = 0; h < holeTriCount && count > 0; h++)
                {
                    complex.GetHoleTriangle(h, out tri[0], out tri[1], out tri[2]);
                    if (!TryClipSegmentConvex(a, b, tri, out var h0, out var h1) || h1 - h0 <= MinIntervalLen)
                        continue;
                    count = SubtractInterval(intervals, count, h0, h1);
                }

                for (var i = 0; i < count; i++)
                {
                    var seg = intervals[i];
                    if (seg.T1 - seg.T0 > MinIntervalLen)
                        consumer.AcceptStrokeSegment(Vector2.Lerp(a, b, seg.T0), Vector2.Lerp(a, b, seg.T1));
                }
                break;
            }
        }
    }

    private static void ClipCircleHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 center,
        float radius,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var count = BuildCirclePolygonCcw(center, radius, workspace.UnitCircleHazard, workspace.Subject);
        if (count < 3)
            return;

        var poly = workspace.Subject.AsSpan(0, count);
        ClipConvexPolygon(in arena, poly, workspace, ref consumer);
        if (emitStroke)
            EmitClosedPolylineStroke(in arena, poly, workspace, ref consumer);
    }

    private static void ClipDonutHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 center,
        float innerRadius,
        float outerRadius,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var inner = Math.Clamp(innerRadius, 0f, outerRadius);
        if (inner <= 0.05f)
        {
            ClipCircleHazard(in arena, center, outerRadius, workspace, ref consumer, emitStroke);
            return;
        }

        const int segs = HazardCircleSegments;
        var unit = workspace.UnitCircleHazard;
        Span<Vector2> quad = stackalloc Vector2[4];
        for (var s = 0; s < segs; s++)
        {
            var next = (s + 1) % segs;
            var u0 = unit[s];
            var u1 = unit[next];
            var o0 = center + (u0 * outerRadius);
            var o1 = center + (u1 * outerRadius);
            var i0 = center + (u0 * inner);
            var i1 = center + (u1 * inner);

            // UnitCircleHazard 按角度递增为 CCW，故 (inner[s], outer[s], outer[s+1], inner[s+1]) 严格 CCW。
            quad[0] = i0;
            quad[1] = o0;
            quad[2] = o1;
            quad[3] = i1;
            ClipConvexPolygon(in arena, quad, workspace, ref consumer);
            if (emitStroke)
            {
                ClipStrokeSegment(in arena, o0, o1, workspace, ref consumer);
                ClipStrokeSegment(in arena, i0, i1, workspace, ref consumer);
            }
        }
    }

    private static void ClipConeHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 origin,
        float facingRadians,
        float radius,
        float halfAngle,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (halfAngle <= 1e-4f)
            return;

        if (halfAngle >= MathF.PI - 1e-4f)
        {
            ClipCircleHazard(in arena, origin, radius, workspace, ref consumer, emitStroke);
            return;
        }

        // 注意：FFXIV DirectionFromFacing(ang) = (sin ang, cos ang) 在 (X,Z) 平面上随 ang 递减呈 CCW。
        const int segs = ConeArcSegments;
        var maxHalf = MathF.PI * 0.5f;
        if (halfAngle <= maxHalf)
        {
            var fan = workspace.Subject;
            fan[0] = origin;
            for (var s = 0; s <= segs; s++)
            {
                var ang = facingRadians + halfAngle * (1f - (2f * s / segs));
                fan[s + 1] = origin + (HazardPrimitive.DirectionFromFacing(ang) * radius);
            }
            var total = segs + 2;
            ClipConvexPolygon(in arena, fan.AsSpan(0, total), workspace, ref consumer);
            if (emitStroke)
                EmitClosedPolylineStroke(in arena, fan.AsSpan(0, total), workspace, ref consumer);
            return;
        }

        // 超过 180° 时从中心角劈为两个 <= 180° 的凸扇形填充，但描边不画中间劈分线。
        var halfSegs = segs / 2;
        var fan1 = workspace.Subject;
        fan1[0] = origin;
        for (var s = 0; s <= halfSegs; s++)
        {
            var ang = facingRadians + halfAngle * (1f - ((float)s / halfSegs));
            fan1[s + 1] = origin + (HazardPrimitive.DirectionFromFacing(ang) * radius);
        }
        var count1 = halfSegs + 2;
        ClipConvexPolygon(in arena, fan1.AsSpan(0, count1), workspace, ref consumer);

        if (emitStroke)
        {
            // 第一半侧边与弧。
            ClipStrokeSegment(in arena, fan1[0], fan1[1], workspace, ref consumer);
            for (var s = 1; s < count1 - 1; s++)
                ClipStrokeSegment(in arena, fan1[s], fan1[s + 1], workspace, ref consumer);
        }

        var fan2 = workspace.Subject;
        fan2[0] = origin;
        for (var s = 0; s <= halfSegs; s++)
        {
            var ang = facingRadians - halfAngle * ((float)s / halfSegs);
            fan2[s + 1] = origin + (HazardPrimitive.DirectionFromFacing(ang) * radius);
        }
        var count2 = halfSegs + 2;
        ClipConvexPolygon(in arena, fan2.AsSpan(0, count2), workspace, ref consumer);

        if (emitStroke)
        {
            // 第二半弧与另一侧边。
            for (var s = 1; s < count2 - 1; s++)
                ClipStrokeSegment(in arena, fan2[s], fan2[s + 1], workspace, ref consumer);
            ClipStrokeSegment(in arena, fan2[count2 - 1], fan2[0], workspace, ref consumer);
        }
    }

    private static void ClipDonutSectorHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 origin,
        float facingRadians,
        float innerRadius,
        float outerRadius,
        float halfAngle,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (halfAngle <= 1e-4f)
            return;

        if (innerRadius <= 0.05f)
        {
            ClipConeHazard(in arena, origin, facingRadians, outerRadius, halfAngle, workspace, ref consumer, emitStroke);
            return;
        }

        if (halfAngle >= MathF.PI - 1e-4f)
        {
            ClipDonutHazard(in arena, origin, innerRadius, outerRadius, workspace, ref consumer, emitStroke);
            return;
        }

        ClipDonutSectorCore(in arena, origin, facingRadians, innerRadius, outerRadius, halfAngle, ConeArcSegments, workspace, ref consumer, emitStroke);
    }

    private static void ClipDonutSectorCore<TConsumer>(
        in ArenaBounds arena,
        Vector2 origin,
        float facingRadians,
        float innerRadius,
        float outerRadius,
        float halfAngle,
        int segs,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var inner = Math.Clamp(innerRadius, 0f, outerRadius);
        var outerPts = workspace.RingOuter;
        var innerPts = workspace.RingInner;
        var safeSegs = Math.Clamp(segs, 4, HazardCircleSegments);

        // 角度从 facing + halfAngle 递减到 facing - halfAngle，(inner[s], outer[s], outer[s+1], inner[s+1]) 为严格 CCW。
        for (var s = 0; s <= safeSegs; s++)
        {
            var ang = facingRadians + halfAngle * (1f - (2f * s / safeSegs));
            var dir = HazardPrimitive.DirectionFromFacing(ang);
            outerPts[s] = origin + (dir * outerRadius);
            innerPts[s] = origin + (dir * inner);
        }

        Span<Vector2> quad = stackalloc Vector2[4];
        for (var s = 0; s < safeSegs; s++)
        {
            quad[0] = innerPts[s];
            quad[1] = outerPts[s];
            quad[2] = outerPts[s + 1];
            quad[3] = innerPts[s + 1];
            ClipConvexPolygon(in arena, quad, workspace, ref consumer);
            if (emitStroke)
            {
                ClipStrokeSegment(in arena, outerPts[s], outerPts[s + 1], workspace, ref consumer);
                ClipStrokeSegment(in arena, innerPts[s], innerPts[s + 1], workspace, ref consumer);
            }
        }
        if (emitStroke)
        {
            ClipStrokeSegment(in arena, innerPts[0], outerPts[0], workspace, ref consumer);
            ClipStrokeSegment(in arena, innerPts[safeSegs], outerPts[safeSegs], workspace, ref consumer);
        }
    }

    private static void ClipRectHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 origin,
        float facingRadians,
        float frontLen,
        float backLen,
        float halfWidth,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (halfWidth <= 1e-4f || (frontLen + backLen) <= 1e-4f)
            return;

        var fwd = HazardPrimitive.DirectionFromFacing(facingRadians);
        var right = new Vector2(fwd.Y, -fwd.X);
        var front = origin + (fwd * frontLen);
        var back = origin - (fwd * backLen);

        // Cross(right, fwd) = +1 => (back-right, back+right, front+right, front-right) 严格 CCW。
        Span<Vector2> rect = stackalloc Vector2[4]
        {
            back - (right * halfWidth),
            back + (right * halfWidth),
            front + (right * halfWidth),
            front - (right * halfWidth),
        };
        ClipConvexPolygon(in arena, rect, workspace, ref consumer);
        if (emitStroke)
            EmitClosedPolylineStroke(in arena, rect, workspace, ref consumer);
    }

    private static void ClipCrossHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 origin,
        float facingRadians,
        float armLength,
        float halfWidth,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (armLength <= 1e-4f || halfWidth <= 1e-4f)
            return;

        if (armLength <= halfWidth + 1e-4f)
        {
            ClipRectHazard(in arena, origin, facingRadians, armLength, armLength, armLength, workspace, ref consumer, emitStroke);
            return;
        }

        var fwd = HazardPrimitive.DirectionFromFacing(facingRadians);
        var right = new Vector2(fwd.Y, -fwd.X);
        var fLen = fwd * armLength;
        var fHw = fwd * halfWidth;
        var rLen = right * armLength;
        var rHw = right * halfWidth;

        // 拆为 3 个互不重叠 CCW 矩形消除中心双倍叠色。
        Span<Vector2> mainArm = stackalloc Vector2[4]
        {
            origin - fLen - rHw,
            origin - fLen + rHw,
            origin + fLen + rHw,
            origin + fLen - rHw,
        };
        ClipConvexPolygon(in arena, mainArm, workspace, ref consumer);

        Span<Vector2> rightArm = stackalloc Vector2[4]
        {
            origin - fHw + rHw,
            origin - fHw + rLen,
            origin + fHw + rLen,
            origin + fHw + rHw,
        };
        ClipConvexPolygon(in arena, rightArm, workspace, ref consumer);

        Span<Vector2> leftArm = stackalloc Vector2[4]
        {
            origin - fHw - rLen,
            origin - fHw - rHw,
            origin + fHw - rHw,
            origin + fHw - rLen,
        };
        ClipConvexPolygon(in arena, leftArm, workspace, ref consumer);

        if (emitStroke)
        {
            // 描边使用真实 12 顶点十字外轮廓，不画内部衔接线。
            Span<Vector2> contour = stackalloc Vector2[12]
            {
                origin + fLen - rHw,
                origin + fHw - rHw,
                origin + fHw - rLen,
                origin - fHw - rLen,
                origin - fHw - rHw,
                origin - fLen - rHw,
                origin - fLen + rHw,
                origin - fHw + rHw,
                origin - fHw + rLen,
                origin + fHw + rLen,
                origin + fHw + rHw,
                origin + fLen + rHw,
            };
            EmitClosedPolylineStroke(in arena, contour, workspace, ref consumer);
        }
    }

    private static void ClipCapsuleHazard<TConsumer>(
        in ArenaBounds arena,
        Vector2 start,
        Vector2 end,
        float radius,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        if (!float.IsFinite(end.X) || !float.IsFinite(end.Y) || !float.IsFinite(radius))
            return;

        var delta = end - start;
        var len = delta.Length();
        if (len < 1e-3f)
        {
            ClipCircleHazard(in arena, start, radius, workspace, ref consumer, emitStroke);
            return;
        }

        var dir = delta / len;
        var right = new Vector2(-dir.Y, dir.X); // dir 逆时针旋转 90°。
        var contour = workspace.Subject;
        var idx = 0;

        for (var s = 0; s <= CapsuleCapSegments; s++)
        {
            var ang = -MathF.PI * 0.5f + (MathF.PI * s / CapsuleCapSegments);
            var (sin, cos) = MathF.SinCos(ang);
            contour[idx++] = end + ((dir * cos) + (right * sin)) * radius;
        }
        for (var s = 0; s <= CapsuleCapSegments; s++)
        {
            var ang = MathF.PI * 0.5f + (MathF.PI * s / CapsuleCapSegments);
            var (sin, cos) = MathF.SinCos(ang);
            contour[idx++] = start + ((dir * cos) + (right * sin)) * radius;
        }

        var span = contour.AsSpan(0, idx);
        ClipConvexPolygon(in arena, span, workspace, ref consumer);
        if (emitStroke)
            EmitClosedPolylineStroke(in arena, span, workspace, ref consumer);
    }

    private static void ClipArbitraryHazardPolygon<TConsumer>(
        in ArenaBounds arena,
        in HazardPrimitive prim,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer,
        bool emitStroke = true)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var n = Math.Min((int)prim.VertexCount, 8);
        Span<Vector2> pts = stackalloc Vector2[8];
        for (var i = 0; i < n; i++)
        {
            var pv = prim.PolygonVertices[i];
            if (!float.IsFinite(pv.X) || !float.IsFinite(pv.Y))
                return;
            pts[i] = pv;
        }

        var poly = pts[..n];
        if (ComputeSignedArea2(poly) < 0f)
            poly.Reverse();

        if (IsConvexCcw(poly))
        {
            ClipConvexPolygon(in arena, poly, workspace, ref consumer);
        }
        else
        {
            TriangulateAndClipSmallPolygonCcw(in arena, poly, workspace, ref consumer);
        }

        if (emitStroke)
            EmitClosedPolylineStroke(in arena, poly, workspace, ref consumer);
    }

    private static void TriangulateAndClipSmallPolygonCcw<TConsumer>(
        in ArenaBounds arena,
        ReadOnlySpan<Vector2> ccwPoly,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        Span<int> indices = stackalloc int[8];
        var count = ccwPoly.Length;
        for (var i = 0; i < count; i++)
            indices[i] = i;

        Span<Vector2> tri = stackalloc Vector2[3];
        var guard = count * count;
        while (count > 3 && guard-- > 0)
        {
            var clipped = false;
            for (var i = 0; i < count; i++)
            {
                var prevIdx = (i - 1 + count) % count;
                var nextIdx = (i + 1) % count;
                var prev = ccwPoly[indices[prevIdx]];
                var curr = ccwPoly[indices[i]];
                var next = ccwPoly[indices[nextIdx]];
                if (Cross(curr - prev, next - prev) <= 1e-6f)
                    continue;

                var hasInside = false;
                for (var j = 0; j < count; j++)
                {
                    if (j == i || j == prevIdx || j == nextIdx)
                        continue;
                    if (PointInTriangleCcw(ccwPoly[indices[j]], prev, curr, next))
                    {
                        hasInside = true;
                        break;
                    }
                }
                if (hasInside)
                    continue;

                tri[0] = prev;
                tri[1] = curr;
                tri[2] = next;
                ClipConvexPolygon(in arena, tri, workspace, ref consumer);

                for (var k = i; k < count - 1; k++)
                    indices[k] = indices[k + 1];
                count--;
                clipped = true;
                break;
            }
            if (!clipped)
                break;
        }

        if (count == 3)
        {
            tri[0] = ccwPoly[indices[0]];
            tri[1] = ccwPoly[indices[1]];
            tri[2] = ccwPoly[indices[2]];
            ClipConvexPolygon(in arena, tri, workspace, ref consumer);
        }
    }

    private static void EmitClosedPolylineStroke<TConsumer>(
        in ArenaBounds arena,
        ReadOnlySpan<Vector2> poly,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var n = poly.Length;
        for (var i = 0; i < n; i++)
            ClipStrokeSegment(in arena, poly[i], poly[(i + 1) % n], workspace, ref consumer);
    }

    private static int BuildCirclePolygonCcw(Vector2 center, float radius, Vector2[] unitCircle, Vector2[] output)
    {
        if (radius <= 1e-4f)
            return 0;
        var count = unitCircle.Length;
        for (var i = 0; i < count; i++)
            output[i] = center + (unitCircle[i] * radius);
        return count;
    }

    private static int BuildBoundsConvexPolygonCcw(in ArenaBounds bounds, Vector2[] unitCircle64, Vector2[] output)
    {
        switch (bounds.Kind)
        {
            case ArenaBoundsKind.Circle:
                return BuildCirclePolygonCcw(bounds.Center, bounds.Param1, unitCircle64, output);

            case ArenaBoundsKind.Rect:
            {
                bounds.GetRectCornersCcw(out output[0], out output[1], out output[2], out output[3]);
                return 4;
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = bounds.Vertices;
                if (verts.IsDefaultOrEmpty || verts.Length < 3)
                    return 0;
                var n = Math.Min(verts.Length, output.Length);
                verts.AsSpan(0, n).CopyTo(output);
                if (ComputeSignedArea2(output.AsSpan(0, n)) < 0f)
                    output.AsSpan(0, n).Reverse();
                return n;
            }

            default:
                return 0;
        }
    }

    private static int ClipConvexAgainstSingleConvexBounds(
        ReadOnlySpan<Vector2> subjectCcw,
        in ArenaBounds bounds,
        ArenaClipWorkspace workspace,
        Vector2[] output)
    {
        switch (bounds.Kind)
        {
            case ArenaBoundsKind.Circle:
                return ClipConvexAgainstCircle(subjectCcw, bounds.Center, bounds.Param1, workspace, output);

            case ArenaBoundsKind.Rect:
            {
                bounds.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                Span<Vector2> rect = stackalloc Vector2[4] { v0, v1, v2, v3 };
                if (!BoundsOverlap(subjectCcw, rect))
                    return 0;
                var n = ClipConvexAgainstConvex(subjectCcw, rect, output, workspace.TempB);
                return n >= 3 && MathF.Abs(ComputeSignedArea2(output.AsSpan(0, n))) > MinArea2 ? n : 0;
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = bounds.Vertices;
                if (verts.IsDefaultOrEmpty || verts.Length < 3)
                    return 0;
                var clip = verts.AsSpan();
                if (!BoundsOverlap(subjectCcw, clip))
                    return 0;
                var n = ClipConvexAgainstConvex(subjectCcw, clip, output, workspace.TempB);
                return n >= 3 && MathF.Abs(ComputeSignedArea2(output.AsSpan(0, n))) > MinArea2 ? n : 0;
            }

            default:
                return 0;
        }
    }

    private static int ClipConvexAgainstCircle(
        ReadOnlySpan<Vector2> subjectCcw,
        Vector2 center,
        float radius,
        ArenaClipWorkspace workspace,
        Vector2[] output)
    {
        if (radius <= 1e-4f || subjectCcw.Length < 3)
            return 0;

        ComputeAabb(subjectCcw, out var sMin, out var sMax);
        var cMin = center - new Vector2(radius, radius);
        var cMax = center + new Vector2(radius, radius);
        if (sMax.X < cMin.X || sMin.X > cMax.X || sMax.Y < cMin.Y || sMin.Y > cMax.Y)
            return 0;

        // 快速路径：全部顶点位于圆内时直接原样输出。
        var rSq = radius * radius;
        var allInside = true;
        for (var i = 0; i < subjectCcw.Length; i++)
        {
            if (Vector2.DistanceSquared(subjectCcw[i], center) > rSq + 1e-4f)
            {
                allInside = false;
                break;
            }
        }
        if (allInside)
        {
            subjectCcw.CopyTo(output);
            return subjectCcw.Length;
        }

        var clipCount = BuildCirclePolygonCcw(center, radius, workspace.UnitCircle64, workspace.ClipPoly);
        var n = ClipConvexAgainstConvex(subjectCcw, workspace.ClipPoly.AsSpan(0, clipCount), output, workspace.TempB);
        return n >= 3 && MathF.Abs(ComputeSignedArea2(output.AsSpan(0, n))) > MinArea2 ? n : 0;
    }

    private static int ClipConvexAgainstConvex(
        ReadOnlySpan<Vector2> subjectCcw,
        ReadOnlySpan<Vector2> clipCcw,
        Vector2[] output,
        Vector2[] scratch)
    {
        var count = Math.Min(subjectCcw.Length, output.Length);
        if (count < 3 || clipCcw.Length < 3)
            return 0;

        subjectCcw[..count].CopyTo(output);
        var src = output;
        var dst = scratch;
        var srcCount = count;

        for (var e = 0; e < clipCcw.Length; e++)
        {
            var a = clipCcw[e];
            var b = clipCcw[(e + 1) % clipCcw.Length];
            var dstCount = ClipHalfPlane(src.AsSpan(0, srcCount), a, b, keepLeft: true, dst);
            if (dstCount < 3)
                return 0;

            (src, dst) = (dst, src);
            srcCount = dstCount;
        }

        if (!ReferenceEquals(src, output))
            src.AsSpan(0, srcCount).CopyTo(output);

        return srcCount;
    }

    private static int ClipHalfPlane(
        ReadOnlySpan<Vector2> poly,
        Vector2 edgeStart,
        Vector2 edgeEnd,
        bool keepLeft,
        Vector2[] dst)
    {
        var n = poly.Length;
        if (n < 3)
            return 0;

        var edge = edgeEnd - edgeStart;
        var sign = keepLeft ? 1f : -1f;
        var outCount = 0;
        var cap = dst.Length;

        var prev = poly[n - 1];
        var prevDist = sign * Cross(edge, prev - edgeStart);
        var prevIn = prevDist >= -PlaneEps;

        for (var i = 0; i < n; i++)
        {
            var curr = poly[i];
            var currDist = sign * Cross(edge, curr - edgeStart);
            var currIn = currDist >= -PlaneEps;

            if (currIn)
            {
                if (!prevIn)
                {
                    var denom = prevDist - currDist;
                    if (MathF.Abs(denom) > 1e-9f)
                    {
                        var t = Math.Clamp(prevDist / denom, 0f, 1f);
                        AppendUniqueVertex(dst, ref outCount, cap, Vector2.Lerp(prev, curr, t));
                    }
                }
                AppendUniqueVertex(dst, ref outCount, cap, curr);
            }
            else if (prevIn)
            {
                var denom = prevDist - currDist;
                if (MathF.Abs(denom) > 1e-9f)
                {
                    var t = Math.Clamp(prevDist / denom, 0f, 1f);
                    AppendUniqueVertex(dst, ref outCount, cap, Vector2.Lerp(prev, curr, t));
                }
            }

            prev = curr;
            prevDist = currDist;
            prevIn = currIn;
        }

        while (outCount > 1 && Vector2.DistanceSquared(dst[outCount - 1], dst[0]) < DedupDistSq)
            outCount--;

        return outCount >= 3 ? outCount : 0;
    }

    private static void PrepareCompositeHoleAabbs(ReadOnlySpan<ArenaBounds> holes, ArenaClipWorkspace workspace)
    {
        workspace.EnsureHoleAabbCapacity(holes.Length);
        for (var i = 0; i < holes.Length; i++)
        {
            if (holes[i].TryComputeAabb(out var min, out var max))
            {
                workspace.HoleAabbMin[i] = min;
                workspace.HoleAabbMax[i] = max;
            }
            else
            {
                workspace.HoleAabbMin[i] = new Vector2(float.PositiveInfinity);
                workspace.HoleAabbMax[i] = new Vector2(float.NegativeInfinity);
            }
        }
    }

    private static void PrepareComplexHoleAabbs(ComplexPolygonArena complex, int holeTriCount, ArenaClipWorkspace workspace)
    {
        workspace.EnsureHoleAabbCapacity(holeTriCount);
        for (var h = 0; h < holeTriCount; h++)
        {
            complex.GetHoleTriangle(h, out var a, out var b, out var c);
            workspace.HoleAabbMin[h] = Vector2.Min(a, Vector2.Min(b, c));
            workspace.HoleAabbMax[h] = Vector2.Max(a, Vector2.Max(b, c));
        }
    }

    private static int FindNextIntersectingHole(
        ReadOnlySpan<Vector2> poly,
        int startIndex,
        int holeCount,
        ArenaClipWorkspace workspace)
    {
        ComputeAabb(poly, out var pMin, out var pMax);
        for (var i = startIndex; i < holeCount; i++)
        {
            var hMin = workspace.HoleAabbMin[i];
            var hMax = workspace.HoleAabbMax[i];
            if (pMax.X < hMin.X || pMin.X > hMax.X || pMax.Y < hMin.Y || pMin.Y > hMax.Y)
                continue;

            return i;
        }
        return -1;
    }

    private static void EmitOrPushHoleTask<TConsumer>(
        ReadOnlySpan<Vector2> poly,
        int startHoleIndex,
        int holeCount,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var nextHole = FindNextIntersectingHole(poly, startHoleIndex, holeCount, workspace);
        if (nextHole < 0)
            consumer.AcceptConvexFill(poly);
        else
            workspace.PushStack(poly, nextHole);
    }

    private static void SubtractConvexEdges<TConsumer>(
        ReadOnlySpan<Vector2> holeCcw,
        int nextHoleIndex,
        int holeCount,
        ArenaClipWorkspace workspace,
        ref Vector2[] remSrc,
        ref Vector2[] remDst,
        ref int remCount,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var edgeCount = holeCcw.Length;
        for (var e = 0; e < edgeCount && remCount >= 3; e++)
        {
            var a = holeCcw[e];
            var b = holeCcw[(e + 1) % edgeCount];
            var remSpan = remSrc.AsSpan(0, remCount);

            var outsideCount = ClipHalfPlane(remSpan, a, b, keepLeft: false, workspace.CutOut);
            if (outsideCount >= 3)
            {
                var outsideSpan = workspace.CutOut.AsSpan(0, outsideCount);
                if (ComputeSignedArea2(outsideSpan) > MinArea2)
                    EmitOrPushHoleTask(outsideSpan, nextHoleIndex, holeCount, workspace, ref consumer);
            }

            var insideCount = ClipHalfPlane(remSpan, a, b, keepLeft: true, remDst);
            (remSrc, remDst) = (remDst, remSrc);
            remCount = insideCount;
        }
    }

    private static void EmitWithoutCompositeHoles<TConsumer>(
        ReadOnlySpan<Vector2> initialPoly,
        ReadOnlySpan<ArenaBounds> holes,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var holeCount = holes.Length;
        workspace.ResetStack();
        EmitOrPushHoleTask(initialPoly, 0, holeCount, workspace, ref consumer);

        Span<Vector2> aabbRect = stackalloc Vector2[4];
        while (workspace.TryPopStack(workspace.ActivePoly, out var activeCount, out var holeIndex))
        {
            workspace.ActivePoly.AsSpan(0, activeCount).CopyTo(workspace.RemA);
            var remSrc = workspace.RemA;
            var remDst = workspace.RemB;
            var remCount = activeCount;
            var nextHole = holeIndex + 1;

            ref readonly var hole = ref holes[holeIndex];
            if (hole.Kind == ArenaBoundsKind.Circle)
            {
                var hMin = workspace.HoleAabbMin[holeIndex];
                var hMax = workspace.HoleAabbMax[holeIndex];
                aabbRect[0] = new Vector2(hMin.X, hMin.Y);
                aabbRect[1] = new Vector2(hMax.X, hMin.Y);
                aabbRect[2] = new Vector2(hMax.X, hMax.Y);
                aabbRect[3] = new Vector2(hMin.X, hMax.Y);

                SubtractConvexEdges(aabbRect, nextHole, holeCount, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
                if (remCount < 3 || MathF.Abs(ComputeSignedArea2(remSrc.AsSpan(0, remCount))) <= MinArea2)
                    continue;

                var circleCount = BuildCirclePolygonCcw(hole.Center, hole.Param1, workspace.UnitCircle32, workspace.ClipPoly);
                if (circleCount >= 3)
                    SubtractConvexEdges(workspace.ClipPoly.AsSpan(0, circleCount), nextHole, holeCount, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
                else
                    EmitOrPushHoleTask(remSrc.AsSpan(0, remCount), nextHole, holeCount, workspace, ref consumer);
            }
            else
            {
                var polyCount = BuildBoundsConvexPolygonCcw(in hole, workspace.UnitCircle32, workspace.ClipPoly);
                if (polyCount < 3)
                {
                    EmitOrPushHoleTask(remSrc.AsSpan(0, remCount), nextHole, holeCount, workspace, ref consumer);
                    continue;
                }

                if (polyCount > 6)
                {
                    var hMin = workspace.HoleAabbMin[holeIndex];
                    var hMax = workspace.HoleAabbMax[holeIndex];
                    aabbRect[0] = new Vector2(hMin.X, hMin.Y);
                    aabbRect[1] = new Vector2(hMax.X, hMin.Y);
                    aabbRect[2] = new Vector2(hMax.X, hMax.Y);
                    aabbRect[3] = new Vector2(hMin.X, hMax.Y);

                    SubtractConvexEdges(aabbRect, nextHole, holeCount, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
                    if (remCount < 3 || MathF.Abs(ComputeSignedArea2(remSrc.AsSpan(0, remCount))) <= MinArea2)
                        continue;
                }

                SubtractConvexEdges(workspace.ClipPoly.AsSpan(0, polyCount), nextHole, holeCount, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
            }
        }
    }

    private static void EmitWithoutComplexHoles<TConsumer>(
        ReadOnlySpan<Vector2> initialPoly,
        ComplexPolygonArena complex,
        int holeTriCount,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        workspace.ResetStack();
        EmitOrPushHoleTask(initialPoly, 0, holeTriCount, workspace, ref consumer);

        Span<Vector2> holeTri = stackalloc Vector2[3];
        while (workspace.TryPopStack(workspace.ActivePoly, out var activeCount, out var holeIndex))
        {
            workspace.ActivePoly.AsSpan(0, activeCount).CopyTo(workspace.RemA);
            var remSrc = workspace.RemA;
            var remDst = workspace.RemB;
            var remCount = activeCount;
            complex.GetHoleTriangle(holeIndex, out holeTri[0], out holeTri[1], out holeTri[2]);
            SubtractConvexEdges(holeTri, holeIndex + 1, holeTriCount, workspace, ref remSrc, ref remDst, ref remCount, ref consumer);
        }
    }

    private static bool TryClipSegmentSingleBounds(Vector2 a, Vector2 b, in ArenaBounds bounds, out float t0, out float t1)
    {
        switch (bounds.Kind)
        {
            case ArenaBoundsKind.Circle:
                return TryClipSegmentCircle(a, b, bounds.Center, bounds.Param1, out t0, out t1);

            case ArenaBoundsKind.Rect:
            {
                bounds.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                Span<Vector2> rect = stackalloc Vector2[4] { v0, v1, v2, v3 };
                return TryClipSegmentConvex(a, b, rect, out t0, out t1);
            }

            case ArenaBoundsKind.ConvexPolygon:
            {
                var verts = bounds.Vertices;
                if (!verts.IsDefaultOrEmpty && verts.Length >= 3)
                    return TryClipSegmentConvex(a, b, verts.AsSpan(), out t0, out t1);
                break;
            }
        }

        t0 = 0f;
        t1 = 0f;
        return false;
    }

    private static bool TryClipSegmentCircle(Vector2 a, Vector2 b, Vector2 center, float radius, out float t0, out float t1)
    {
        t0 = 0f;
        t1 = 0f;
        if (radius <= 1e-4f)
            return false;

        var d = b - a;
        var f = a - center;
        var qa = d.LengthSquared();
        if (qa < 1e-10f)
        {
            if (f.LengthSquared() <= radius * radius)
            {
                t0 = 0f;
                t1 = 1f;
                return true;
            }
            return false;
        }

        var qb = 2f * Vector2.Dot(f, d);
        var qc = f.LengthSquared() - (radius * radius);
        var disc = (qb * qb) - (4f * qa * qc);
        if (disc < 0f)
            return false;

        var sqrtDisc = MathF.Sqrt(disc);
        var inv2a = 0.5f / qa;
        var r0 = (-qb - sqrtDisc) * inv2a;
        var r1 = (-qb + sqrtDisc) * inv2a;
        t0 = Math.Clamp(r0, 0f, 1f);
        t1 = Math.Clamp(r1, 0f, 1f);
        return r1 >= 0f && r0 <= 1f && t1 >= t0;
    }

    private static bool TryClipSegmentConvex(Vector2 a, Vector2 b, ReadOnlySpan<Vector2> polyCcw, out float t0, out float t1)
    {
        t0 = 0f;
        t1 = 1f;
        var d = b - a;
        var n = polyCcw.Length;
        for (var i = 0; i < n; i++)
        {
            var e0 = polyCcw[i];
            var e1 = polyCcw[(i + 1) % n];
            var edge = e1 - e0;
            // CCW 多边形左内法线方向距离：num = Cross(edge, a - e0)，den = Cross(edge, d)。
            var num = Cross(edge, a - e0);
            var den = Cross(edge, d);
            if (MathF.Abs(den) < 1e-8f)
            {
                if (num < -PlaneEps)
                    return false;
                continue;
            }

            var t = -num / den;
            if (den > 0f)
                t0 = MathF.Max(t0, t);
            else
                t1 = MathF.Min(t1, t);

            if (t0 > t1)
                return false;
        }

        return true;
    }

    private static int MergeIntervals(Span<(float T0, float T1)> intervals, int count)
    {
        // 小数组插入排序按 T0 升序。
        for (var i = 1; i < count; i++)
        {
            var key = intervals[i];
            var j = i - 1;
            while (j >= 0 && intervals[j].T0 > key.T0)
            {
                intervals[j + 1] = intervals[j];
                j--;
            }
            intervals[j + 1] = key;
        }

        var write = 0;
        var curr = intervals[0];
        for (var i = 1; i < count; i++)
        {
            var next = intervals[i];
            if (next.T0 <= curr.T1 + 1e-4f)
                curr.T1 = MathF.Max(curr.T1, next.T1);
            else
            {
                intervals[write++] = curr;
                curr = next;
            }
        }
        intervals[write++] = curr;
        return write;
    }

    private static int SubtractInterval(Span<(float T0, float T1)> intervals, int count, float cut0, float cut1)
    {
        var i = 0;
        while (i < count)
        {
            var cur = intervals[i];
            if (cut1 <= cur.T0 || cut0 >= cur.T1)
            {
                i++;
                continue;
            }

            if (cut0 <= cur.T0 && cut1 >= cur.T1)
            {
                for (var k = i; k < count - 1; k++)
                    intervals[k] = intervals[k + 1];
                count--;
                continue;
            }

            if (cut0 <= cur.T0)
            {
                intervals[i] = (cut1, cur.T1);
                i++;
                continue;
            }

            if (cut1 >= cur.T1)
            {
                intervals[i] = (cur.T0, cut0);
                i++;
                continue;
            }

            // 中间分裂为两段。
            intervals[i] = (cur.T0, cut0);
            if (count < intervals.Length)
            {
                for (var k = count; k > i + 1; k--)
                    intervals[k] = intervals[k - 1];
                intervals[i + 1] = (cut1, cur.T1);
                count++;
                i += 2;
            }
            else
            {
                i++;
            }
        }
        return count;
    }

    private static void AppendUniqueVertex(Vector2[] dst, ref int count, int cap, Vector2 v)
    {
        if (count >= cap)
            return;
        if (count > 0 && Vector2.DistanceSquared(dst[count - 1], v) < DedupDistSq)
            return;
        dst[count++] = v;
    }

    private static void ComputeAabb(ReadOnlySpan<Vector2> poly, out Vector2 min, out Vector2 max)
    {
        min = poly[0];
        max = poly[0];
        for (var i = 1; i < poly.Length; i++)
        {
            min = Vector2.Min(min, poly[i]);
            max = Vector2.Max(max, poly[i]);
        }
    }

    private static bool BoundsOverlap(ReadOnlySpan<Vector2> a, ReadOnlySpan<Vector2> b)
    {
        ComputeAabb(a, out var aMin, out var aMax);
        ComputeAabb(b, out var bMin, out var bMax);
        return !(aMax.X < bMin.X || aMin.X > bMax.X || aMax.Y < bMin.Y || aMin.Y > bMax.Y);
    }

    private static bool IsConvexCcw(ReadOnlySpan<Vector2> poly)
    {
        var n = poly.Length;
        for (var i = 0; i < n; i++)
        {
            var a = poly[i];
            var b = poly[(i + 1) % n];
            var c = poly[(i + 2) % n];
            if (Cross(b - a, c - b) < -1e-5f)
                return false;
        }
        return true;
    }

    private static bool PointInTriangleCcw(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var c1 = Cross(b - a, p - a);
        var c2 = Cross(c - b, p - b);
        var c3 = Cross(a - c, p - c);
        return c1 >= -1e-6f && c2 >= -1e-6f && c3 >= -1e-6f;
    }

    private static int FindNextOverlappingCovered(
        ReadOnlySpan<Vector2> poly,
        int startIndex,
        int covCount,
        int groupId,
        ArenaClipWorkspace workspace,
        out Vector2 pMin,
        out Vector2 pMax)
    {
        ComputeAabb(poly, out pMin, out pMax);
        for (var i = startIndex; i < covCount; i++)
        {
            if (groupId >= 0 && workspace.GetCoveredGroupId(i) == groupId)
                continue;

            var cMin = workspace.CoveredMin[i];
            var cMax = workspace.CoveredMax[i];
            if (pMax.X <= cMin.X + UnionTouchEps || pMin.X >= cMax.X - UnionTouchEps
                || pMax.Y <= cMin.Y + UnionTouchEps || pMin.Y >= cMax.Y - UnionTouchEps)
                continue;

            return i;
        }
        return -1;
    }

    private static void EmitOrPushUnionTask<TConsumer>(
        ReadOnlySpan<Vector2> poly,
        int startCovIndex,
        int covCount,
        int groupId,
        uint color,
        ArenaClipWorkspace workspace,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var nextCov = FindNextOverlappingCovered(poly, startCovIndex, covCount, groupId, workspace, out var pMin, out var pMax);
        if (nextCov < 0)
        {
            consumer.AcceptConvexFill(poly);
            workspace.TryAddCovered(poly, pMin, pMax, groupId, color);
        }
        else
        {
            workspace.PushUnionStack(poly, nextCov);
        }
    }

    private static void SubtractUnionEdges<TConsumer>(
        ReadOnlySpan<Vector2> clipCcw,
        int nextCovIndex,
        int covCount,
        int groupId,
        uint color,
        ArenaClipWorkspace workspace,
        ref Vector2[] remSrc,
        ref Vector2[] remDst,
        ref int remCount,
        ref TConsumer consumer)
        where TConsumer : struct, IClippedGeometryConsumer
    {
        var edgeCount = clipCcw.Length;
        for (var e = 0; e < edgeCount && remCount >= 3; e++)
        {
            var a = clipCcw[e];
            var b = clipCcw[(e + 1) % edgeCount];
            var remSpan = remSrc.AsSpan(0, remCount);

            var outsideCount = ClipHalfPlane(remSpan, a, b, keepLeft: false, workspace.UnionCutOut);
            if (outsideCount >= 3)
            {
                var outsideSpan = workspace.UnionCutOut.AsSpan(0, outsideCount);
                if (ComputeSignedArea2(outsideSpan) > MinArea2)
                    EmitOrPushUnionTask(outsideSpan, nextCovIndex, covCount, groupId, color, workspace, ref consumer);
            }

            var insideCount = ClipHalfPlane(remSpan, a, b, keepLeft: true, remDst);
            (remSrc, remDst) = (remDst, remSrc);
            remCount = insideCount;
        }
    }

    private static float ComputeSignedArea2(ReadOnlySpan<Vector2> poly)
    {
        var n = poly.Length;
        if (n < 3)
            return 0f;

        // 平移到首顶点原点以消除大世界坐标下的单精度相消误差。
        var origin = poly[0];
        var area2 = 0f;
        var prev = poly[1] - origin;
        for (var i = 2; i < n; i++)
        {
            var curr = poly[i] - origin;
            area2 += (prev.X * curr.Y) - (prev.Y * curr.X);
            prev = curr;
        }
        return area2;
    }

    private static float Cross(Vector2 a, Vector2 b) => (a.X * b.Y) - (a.Y * b.X);
}
