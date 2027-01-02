using System.Numerics;
using Xunit;

namespace AEAssist4.Mechanics.Tests;

/// <summary>场地几何裁切引擎 <see cref="ArenaShapeClipper"/> 精度、孔洞挖空、边界约束与零堆分配测试。</summary>
public sealed class ArenaShapeClipperTests
{
    private const float InsideTol = 0.08f;

    private struct RecordingConsumer : IClippedGeometryConsumer
    {
        public int FillCount;
        public int StrokeCount;
        public float TotalFillArea;
        public float MaxOutsideDepth;
        public bool AnyPointInsideHole;
        public ArenaBounds Bounds;
        public ArenaBounds? HoleCheck;

        public void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
        {
            Assert.True(worldPolygon.Length >= 3);
            FillCount++;

            var origin = worldPolygon[0];
            var area2 = 0f;
            var centroid = origin;
            TrackPoint(origin);
            for (var i = 1; i < worldPolygon.Length; i++)
            {
                var p = worldPolygon[i];
                centroid += p;
                TrackPoint(p);
                if (i >= 2)
                {
                    var a = worldPolygon[i - 1] - origin;
                    var b = p - origin;
                    area2 += (a.X * b.Y) - (a.Y * b.X);
                }
            }

            Assert.True(area2 > 0f, $"Expected CCW polygon, got signed area2={area2}");
            TotalFillArea += area2 * 0.5f;

            centroid /= worldPolygon.Length;
            TrackPoint(centroid);
        }

        public void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd)
        {
            StrokeCount++;
            TrackPoint(worldStart);
            TrackPoint(worldEnd);
            TrackPoint(Vector2.Lerp(worldStart, worldEnd, 0.5f));
        }

        private void TrackPoint(Vector2 p)
        {
            var sd = Bounds.SignedDistanceInside(p, applyPlayerInset: false);
            if (sd < -MaxOutsideDepth)
                MaxOutsideDepth = -sd;

            if (HoleCheck is { } hole && hole.SignedDistanceInside(p, applyPlayerInset: false) > 0.1f)
                AnyPointInsideHole = true;
        }
    }

    [Fact]
    public void CircularArena_ClipsAllHazardKindsWithinBounds()
    {
        var arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var ws = new ArenaClipWorkspace();
        var blockers = default(LineOfSightBlockerBuffer16);
        blockers[0] = new LineOfSightBlocker(new Vector2(106f, 100f), 2.5f);

        var hazards = new[]
        {
            HazardPrimitive.CreateCircle(new Vector2(118f, 100f), 12f, 0f, 5f),
            HazardPrimitive.CreateDonut(new Vector2(100f, 100f), 14f, 30f, 0f, 5f),
            HazardPrimitive.CreateCone(new Vector2(100f, 100f), 0.3f, 40f, 0.6f, 0f, 5f),
            HazardPrimitive.CreateCone(new Vector2(100f, 100f), 0.3f, 40f, 2.2f, 0f, 5f), // > 180°
            HazardPrimitive.CreateDonutSector(new Vector2(100f, 100f), 1.0f, 10f, 35f, 0.7f, 0f, 5f),
            HazardPrimitive.CreateRect(new Vector2(100f, 100f), 0.4f, 35f, 6f, 10f, 0f, 5f),
            HazardPrimitive.CreateCross(new Vector2(100f, 100f), 0.25f, 35f, 4f, 0f, 5f),
            HazardPrimitive.CreateCapsule(new Vector2(80f, 95f), new Vector2(130f, 105f), 5f, 0f, 5f),
            HazardPrimitive.CreatePolygon([
                new Vector2(95f, 90f), new Vector2(128f, 92f), new Vector2(125f, 112f), new Vector2(98f, 108f)
            ], 0f, 5f),
            HazardPrimitive.CreatePolygon([
                // 凹 L 形多边形
                new Vector2(90f, 90f), new Vector2(128f, 90f), new Vector2(128f, 100f),
                new Vector2(105f, 100f), new Vector2(105f, 128f), new Vector2(90f, 128f),
            ], 0f, 5f),
            HazardPrimitive.CreateLineOfSight(new LineOfSightShelterSpec
            {
                Mode = LineOfSightMode.Radial,
                OriginXZ = new Vector2(100f, 100f),
                MaxRangeYalms = 15f,
                StartSec = 0f,
                EndSec = 5f,
                Blockers = blockers,
                BlockerCount = 1,
            }),
            HazardPrimitive.CreateArcCapsule(new Vector2(100f, 100f), 0.5f, 18f, 0.8f, 4f, 0f, 5f),
        };

        var arenaArea = MathF.PI * 20f * 20f;
        foreach (var h in hazards)
        {
            var consumer = new RecordingConsumer { Bounds = arena };
            ArenaShapeClipper.ClipHazard(in arena, in h, ws, ref consumer);

            Assert.True(consumer.FillCount > 0, $"Kind {h.Kind} should produce fill polygons.");
            Assert.True(consumer.StrokeCount > 0, $"Kind {h.Kind} should produce stroke segments.");
            Assert.True(consumer.MaxOutsideDepth <= InsideTol,
                $"Kind {h.Kind} leaked outside circular arena by {consumer.MaxOutsideDepth:F4}y.");
            Assert.InRange(consumer.TotalFillArea, 1f, arenaArea + 2f);
        }

        // 超大半径覆盖整个场地时：填充保留整个场地，而完全在场外的原始外圈描边被全部裁掉。
        var fullCoverLos = HazardPrimitive.CreateLineOfSight(new LineOfSightShelterSpec
        {
            Mode = LineOfSightMode.Radial,
            OriginXZ = new Vector2(100f, 100f),
            MaxRangeYalms = 40f,
            StartSec = 0f,
            EndSec = 5f,
            Blockers = blockers,
            BlockerCount = 1,
        });
        var fullCoverConsumer = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipHazard(in arena, in fullCoverLos, ws, ref fullCoverConsumer);
        Assert.True(fullCoverConsumer.FillCount > 0);
        Assert.Equal(0, fullCoverConsumer.StrokeCount);
        Assert.InRange(fullCoverConsumer.TotalFillArea, arenaArea * 0.98f, arenaArea * 1.01f);

        // LoS 阴影同样裁切在场地内。
        var shadowConsumer = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipLineOfSightShadow(in arena, in fullCoverLos, blockers[0], ws, ref shadowConsumer);
        Assert.True(shadowConsumer.FillCount > 0);
        Assert.True(shadowConsumer.MaxOutsideDepth <= InsideTol);
    }

    [Fact]
    public void OutsideHazardProducesNoGeometryAndInsideHazardPreservesArea()
    {
        var arena = ArenaBounds.CreateCircle(Vector2.Zero, 20f);
        var ws = new ArenaClipWorkspace();

        var outside = HazardPrimitive.CreateCircle(new Vector2(50f, 50f), 8f, 0f, 5f);
        var outConsumer = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipHazard(in arena, in outside, ws, ref outConsumer);
        Assert.Equal(0, outConsumer.FillCount);
        Assert.Equal(0, outConsumer.StrokeCount);

        var insideRect = HazardPrimitive.CreateRect(Vector2.Zero, 0.5f, 6f, 4f, 4f, 0f, 5f);
        var rectConsumer = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipHazard(in arena, in insideRect, ws, ref rectConsumer);
        var expectedRectArea = 10f * 8f;
        Assert.InRange(rectConsumer.TotalFillArea, expectedRectArea * 0.99f, expectedRectArea * 1.01f);

        var insideCircle = HazardPrimitive.CreateCircle(Vector2.Zero, 5f, 0f, 5f);
        var circleConsumer = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipHazard(in arena, in insideCircle, ws, ref circleConsumer);
        var expectedCircleArea = MathF.PI * 25f;
        Assert.InRange(circleConsumer.TotalFillArea, expectedCircleArea * 0.97f, expectedCircleArea * 1.01f);
    }

    [Fact]
    public void RotatedRectAndConvexPolygonArenas_ClipWithoutOverflow()
    {
        var ws = new ArenaClipWorkspace();
        var rotRect = ArenaBounds.CreateRect(new Vector2(100f, 100f), 18f, 12f, rotationRadians: 0.6f);
        var cone = HazardPrimitive.CreateCone(new Vector2(100f, 100f), 0.2f, 40f, 1.1f, 0f, 5f);
        var rectConsumer = new RecordingConsumer { Bounds = rotRect };
        ArenaShapeClipper.ClipHazard(in rotRect, in cone, ws, ref rectConsumer);
        Assert.True(rectConsumer.FillCount > 0);
        Assert.True(rectConsumer.MaxOutsideDepth <= InsideTol, $"Rotated rect leak: {rectConsumer.MaxOutsideDepth:F4}");

        var hex = ArenaBounds.CreateConvexPolygon([
            new Vector2(115f, 100f), new Vector2(108f, 114f), new Vector2(92f, 114f),
            new Vector2(85f, 100f), new Vector2(92f, 86f), new Vector2(108f, 86f),
        ]);
        var bigRect = HazardPrimitive.CreateRect(new Vector2(100f, 100f), 0.35f, 35f, 12f, 35f, 0f, 5f);
        var hexConsumer = new RecordingConsumer { Bounds = hex };
        ArenaShapeClipper.ClipHazard(in hex, in bigRect, ws, ref hexConsumer);
        Assert.True(hexConsumer.FillCount > 0);
        Assert.True(hexConsumer.MaxOutsideDepth <= InsideTol, $"ConvexPolygon leak: {hexConsumer.MaxOutsideDepth:F4}");
    }

    [Fact]
    public void CompositeArenaWithHole_SubtractsHoleFromFillAndStroke()
    {
        var outer = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f);
        var hole = ArenaBounds.CreateRect(new Vector2(100f, 100f), 6f, 6f);
        var composite = ArenaBounds.CreateComposite(outer, [hole]);
        var ws = new ArenaClipWorkspace();

        var fullRect = HazardPrimitive.CreateRect(new Vector2(100f, 100f), 0f, 20f, 20f, 20f, 0f, 5f);
        var consumer = new RecordingConsumer { Bounds = composite, HoleCheck = hole };
        ArenaShapeClipper.ClipHazard(in composite, in fullRect, ws, ref consumer);

        Assert.True(consumer.FillCount > 0);
        Assert.False(consumer.AnyPointInsideHole, "Clipped fill/stroke must not enter composite hole.");
        Assert.True(consumer.MaxOutsideDepth <= InsideTol);
        var expectedArea = (40f * 40f) - (12f * 12f);
        Assert.InRange(consumer.TotalFillArea, expectedArea * 0.98f, expectedArea * 1.02f);

        // 穿过中央孔洞的直线段应被切成左右两段，均不穿过孔洞内部。
        var lineConsumer = new RecordingConsumer { Bounds = composite, HoleCheck = hole };
        ArenaShapeClipper.ClipStrokeSegment(in composite, new Vector2(70f, 100f), new Vector2(130f, 100f), ws, ref lineConsumer);
        Assert.Equal(2, lineConsumer.StrokeCount);
        Assert.False(lineConsumer.AnyPointInsideHole);
    }

    [Fact]
    public void ComplexPolygonArenaWithHole_ClipsConcaveAndHoleCorrectly()
    {
        var outer = new[]
        {
            new Vector2(80f, 80f), new Vector2(120f, 80f), new Vector2(120f, 100f),
            new Vector2(100f, 100f), new Vector2(100f, 120f), new Vector2(80f, 120f),
        };
        var holeVerts = new[]
        {
            new Vector2(86f, 86f), new Vector2(94f, 86f), new Vector2(94f, 94f), new Vector2(86f, 94f),
        };
        var complex = ComplexPolygonArena.Create([outer], [holeVerts]);
        var arena = ArenaBounds.CreateComplexPolygon(complex);
        var holeBounds = ArenaBounds.CreateRect(new Vector2(90f, 90f), 4f, 4f);
        var ws = new ArenaClipWorkspace();

        var bigCircle = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 35f, 0f, 5f);
        var consumer = new RecordingConsumer { Bounds = arena, HoleCheck = holeBounds };
        ArenaShapeClipper.ClipHazard(in arena, in bigCircle, ws, ref consumer);

        Assert.True(consumer.FillCount > 0);
        Assert.False(consumer.AnyPointInsideHole, "Clipped complex polygon hazard entered hole.");
        Assert.True(consumer.MaxOutsideDepth <= InsideTol, $"ComplexPolygon leak: {consumer.MaxOutsideDepth:F4}");

        var deckConsumer = new RecordingConsumer { Bounds = arena, HoleCheck = holeBounds };
        ArenaShapeClipper.EmitArenaDeckFill(in arena, ws, ref deckConsumer);
        Assert.True(deckConsumer.FillCount > 0);
        Assert.False(deckConsumer.AnyPointInsideHole);
        var expectedArea = (40f * 20f) + (20f * 20f) - (8f * 8f);
        Assert.InRange(deckConsumer.TotalFillArea, expectedArea * 0.98f, expectedArea * 1.02f);
    }

    [Fact]
    public void ClipCircleStroke_ClipsBossHitboxRingToArenaAndHoles()
    {
        var ws = new ArenaClipWorkspace();
        var circleArena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var wallBossCenter = new Vector2(100f, 70f);
        Assert.False(circleArena.ContainsRawPoint(wallBossCenter));

        // 1. 场外大型首领判定圈弧线伸入圆形场地：只输出裁切后的线段，无填充且不越界。
        var circleConsumer = new RecordingConsumer { Bounds = circleArena };
        ArenaShapeClipper.ClipCircleStroke(in circleArena, wallBossCenter, 16f, ws, ref circleConsumer);
        Assert.True(circleConsumer.StrokeCount > 0);
        Assert.Equal(0, circleConsumer.FillCount);
        Assert.True(circleConsumer.MaxOutsideDepth <= InsideTol);

        // 2. 远离场地的首领：判定圈与场地不相交，零输出。
        var farConsumer = new RecordingConsumer { Bounds = circleArena };
        ArenaShapeClipper.ClipCircleStroke(in circleArena, new Vector2(100f, 40f), 10f, ws, ref farConsumer);
        Assert.Equal(0, farConsumer.StrokeCount);
        Assert.Equal(0, farConsumer.FillCount);

        // 3. 矩形场地裁切场外首领判定圈。
        var rectArena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 15f);
        var rectConsumer = new RecordingConsumer { Bounds = rectArena };
        ArenaShapeClipper.ClipCircleStroke(in rectArena, new Vector2(100f, 78f), 14f, ws, ref rectConsumer);
        Assert.True(rectConsumer.StrokeCount > 0);
        Assert.Equal(0, rectConsumer.FillCount);
        Assert.True(rectConsumer.MaxOutsideDepth <= InsideTol);

        // 4. 带孔洞组合场地中穿过中央孔洞的判定圈：孔洞内部无任何线段点。
        var hole = ArenaBounds.CreateRect(new Vector2(100f, 100f), 6f, 6f);
        var composite = ArenaBounds.CreateComposite(ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f), [hole]);
        var holeConsumer = new RecordingConsumer { Bounds = composite, HoleCheck = hole };
        ArenaShapeClipper.ClipCircleStroke(in composite, new Vector2(100f, 100f), 8f, ws, ref holeConsumer);
        Assert.True(holeConsumer.StrokeCount > 0);
        Assert.False(holeConsumer.AnyPointInsideHole);
        Assert.True(holeConsumer.MaxOutsideDepth <= InsideTol);

        // 5. 稳态零堆分配验证。
        var sink = default(NoopConsumer);
        for (var i = 0; i < 4; i++)
        {
            ArenaShapeClipper.ClipCircleStroke(in circleArena, wallBossCenter, 16f, ws, ref sink);
            ArenaShapeClipper.ClipCircleStroke(in composite, new Vector2(100f, 100f), 8f, ws, ref sink);
        }

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ArenaShapeClipper.ClipCircleStroke(in circleArena, wallBossCenter, 16f, ws, ref sink);
            ArenaShapeClipper.ClipCircleStroke(in composite, new Vector2(100f, 100f), 8f, ws, ref sink);
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    [Fact]
    public void ClipHazard_IsZeroAllocationInSteadyState()
    {
        var ws = new ArenaClipWorkspace();
        var circleArena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f);
        var rectArena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 16f, 0.3f);
        var compositeArena = ArenaBounds.CreateComposite(
            ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f),
            [ArenaBounds.CreateCircle(new Vector2(100f, 100f), 5f)]);
        var complexArena = ArenaBounds.CreateComplexPolygon(ComplexPolygonArena.Create(
            [[new Vector2(80f, 80f), new Vector2(120f, 80f), new Vector2(120f, 100f), new Vector2(100f, 100f), new Vector2(100f, 120f), new Vector2(80f, 120f)]],
            [[new Vector2(86f, 86f), new Vector2(92f, 86f), new Vector2(92f, 92f), new Vector2(86f, 92f)]]));
        var hazard = HazardPrimitive.CreateCone(new Vector2(100f, 100f), 0.4f, 35f, 1.2f, 0f, 5f);

        var sink = default(NoopConsumer);
        // 预热
        for (var i = 0; i < 4; i++)
        {
            ArenaShapeClipper.ClipHazard(in circleArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in rectArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in compositeArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in complexArena, in hazard, ws, ref sink);
        }

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ArenaShapeClipper.ClipHazard(in circleArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in rectArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in compositeArena, in hazard, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in complexArena, in hazard, ws, ref sink);
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAlloc);
    }

    [Fact]
    public void CompositeArenaWithManyCircularHoles_DeckFillAndHazardPreserveFullAreaWithoutOverflow()
    {
        var ws = new ArenaClipWorkspace();
        var outer4 = ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f, rotationRadians: -0.18f);
        var holes4 = new[]
        {
            ArenaBounds.CreateCircle(new Vector2(89f, 89f), 3.2f),
            ArenaBounds.CreateCircle(new Vector2(89f, 102f), 3.0f),
            ArenaBounds.CreateCircle(new Vector2(111f, 109f), 2.8f),
            ArenaBounds.CreateCircle(new Vector2(113f, 89f), 2.2f),
        };
        var composite4 = ArenaBounds.CreateComposite(outer4, holes4);
        var expectedArea4 = (40f * 40f) - (MathF.PI * ((3.2f * 3.2f) + (3.0f * 3.0f) + (2.8f * 2.8f) + (2.2f * 2.2f)));

        var deck4 = new RecordingConsumer { Bounds = composite4 };
        ArenaShapeClipper.EmitArenaDeckFill(in composite4, ws, ref deck4);
        Assert.True(deck4.FillCount > 0 && deck4.FillCount < 220, $"Unexpected convex piece count: {deck4.FillCount}");
        Assert.True(deck4.MaxOutsideDepth <= InsideTol, $"Deck leaked outside arena by {deck4.MaxOutsideDepth:F4}");
        Assert.InRange(deck4.TotalFillArea, expectedArea4 * 0.985f, expectedArea4 * 1.015f);

        var fullHazard = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 40f, 0f, 5f);
        var hazard4 = new RecordingConsumer { Bounds = composite4 };
        ArenaShapeClipper.ClipHazard(in composite4, in fullHazard, ws, ref hazard4);
        Assert.True(hazard4.FillCount > 0);
        Assert.True(hazard4.MaxOutsideDepth <= InsideTol, $"Hazard leaked outside arena by {hazard4.MaxOutsideDepth:F4}");
        Assert.InRange(hazard4.TotalFillArea, expectedArea4 * 0.985f, expectedArea4 * 1.015f);

        // 8 个圆孔洞压力场景（含 2 个互相重叠与 1 个越界圆洞）不得满溢丢片且保持稳态零堆分配。
        var outer8 = ArenaBounds.CreateRect(new Vector2(100f, 100f), 22f, 22f);
        var holes8 = new[]
        {
            ArenaBounds.CreateCircle(new Vector2(88f, 88f), 3.0f),
            ArenaBounds.CreateCircle(new Vector2(100f, 88f), 2.8f),
            ArenaBounds.CreateCircle(new Vector2(112f, 88f), 3.2f),
            ArenaBounds.CreateCircle(new Vector2(90f, 100f), 2.6f),
            ArenaBounds.CreateCircle(new Vector2(93f, 101f), 2.6f), // 重叠孔洞
            ArenaBounds.CreateCircle(new Vector2(112f, 100f), 2.4f),
            ArenaBounds.CreateCircle(new Vector2(96f, 114f), 3.0f),
            ArenaBounds.CreateCircle(new Vector2(121f, 116f), 4.0f), // 部分伸出场外
        };
        var composite8 = ArenaBounds.CreateComposite(outer8, holes8);
        var outerArea8 = 44f * 44f;

        var deck8 = new RecordingConsumer { Bounds = composite8 };
        ArenaShapeClipper.EmitArenaDeckFill(in composite8, ws, ref deck8);
        Assert.True(deck8.FillCount > 0);
        Assert.True(deck8.MaxOutsideDepth <= InsideTol);
        Assert.InRange(deck8.TotalFillArea, outerArea8 * 0.5f, outerArea8);

        var hazard8 = new RecordingConsumer { Bounds = composite8 };
        ArenaShapeClipper.ClipHazard(in composite8, in fullHazard, ws, ref hazard8);
        Assert.True(hazard8.FillCount > 0);
        Assert.True(hazard8.MaxOutsideDepth <= InsideTol);
        Assert.InRange(hazard8.TotalFillArea, outerArea8 * 0.5f, outerArea8);

        var sink = default(NoopConsumer);
        for (var i = 0; i < 4; i++)
        {
            ArenaShapeClipper.EmitArenaDeckFill(in composite8, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in composite8, in fullHazard, ws, ref sink);
        }

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ArenaShapeClipper.EmitArenaDeckFill(in composite8, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in composite8, in fullHazard, ws, ref sink);
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    [Fact]
    public void ComplexPolygonArenaWithMultipleCircularHoles_PreservesFullAreaAndZeroAlloc()
    {
        var ws = new ArenaClipWorkspace();
        var outer = new[]
        {
            new Vector2(80f, 80f), new Vector2(120f, 80f),
            new Vector2(120f, 120f), new Vector2(80f, 120f),
        };
        var centers = new[]
        {
            new Vector2(90f, 90f),
            new Vector2(110f, 90f),
            new Vector2(90f, 110f),
            new Vector2(110f, 110f),
        };
        const float holeRadius = 3.0f;
        const int segs = 16;
        var holes = new Vector2[centers.Length][];
        for (var h = 0; h < centers.Length; h++)
        {
            var ring = new Vector2[segs];
            for (var i = 0; i < segs; i++)
            {
                var (sin, cos) = MathF.SinCos(i * (MathF.Tau / segs));
                ring[i] = centers[h] + (new Vector2(cos, sin) * holeRadius);
            }
            holes[h] = ring;
        }

        var complex = ComplexPolygonArena.Create([outer], holes);
        var arena = ArenaBounds.CreateComplexPolygon(complex);
        var expectedHoleArea = segs * 0.5f * holeRadius * holeRadius * MathF.Sin(MathF.Tau / segs);
        var expectedArea = (40f * 40f) - (centers.Length * expectedHoleArea);

        var deck = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.EmitArenaDeckFill(in arena, ws, ref deck);
        Assert.True(deck.FillCount > 0);
        Assert.True(deck.MaxOutsideDepth <= InsideTol);
        Assert.InRange(deck.TotalFillArea, expectedArea * 0.98f, expectedArea * 1.02f);

        var fullHazard = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 40f, 0f, 5f);
        var hazard = new RecordingConsumer { Bounds = arena };
        ArenaShapeClipper.ClipHazard(in arena, in fullHazard, ws, ref hazard);
        Assert.True(hazard.FillCount > 0);
        Assert.True(hazard.MaxOutsideDepth <= InsideTol);
        Assert.InRange(hazard.TotalFillArea, expectedArea * 0.98f, expectedArea * 1.02f);

        var sink = default(NoopConsumer);
        for (var i = 0; i < 4; i++)
        {
            ArenaShapeClipper.EmitArenaDeckFill(in arena, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in arena, in fullHazard, ws, ref sink);
        }

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ArenaShapeClipper.EmitArenaDeckFill(in arena, ws, ref sink);
            ArenaShapeClipper.ClipHazard(in arena, in fullHazard, ws, ref sink);
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    private struct UnionConsumer(ArenaClipWorkspace workspace, int groupId, ArenaBounds bounds) : IClippedGeometryConsumer
    {
        public RecordingConsumer Inner = new() { Bounds = bounds };

        public void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
            => ArenaShapeClipper.EmitUnionConvexFill(worldPolygon, groupId, workspace, ref Inner);

        public void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd)
            => Inner.AcceptStrokeSegment(worldStart, worldEnd);
    }

    private struct NoopUnionConsumer(ArenaClipWorkspace workspace, int groupId) : IClippedGeometryConsumer
    {
        public NoopConsumer Inner;

        public void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
            => ArenaShapeClipper.EmitUnionConvexFill(worldPolygon, groupId, workspace, ref Inner);

        public void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd)
            => Inner.AcceptStrokeSegment(worldStart, worldEnd);
    }

    [Fact]
    public void EmitUnionConvexFill_MergesAdjacentAndOverlappingHazardsWithoutDoubleFillAndZeroAlloc()
    {
        var ws = new ArenaClipWorkspace();
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 40f, 40f);

        // 1. 两个贴边相邻矩形：不发生多余切分，输出精确 2 块，总面积 800。
        ws.ResetCovered();
        var adjRec = new RecordingConsumer { Bounds = arena };
        Span<Vector2> leftRect = [new(80f, 90f), new(100f, 90f), new(100f, 110f), new(80f, 110f)];
        Span<Vector2> rightRect = [new(100f, 90f), new(120f, 90f), new(120f, 110f), new(100f, 110f)];
        ArenaShapeClipper.EmitUnionConvexFill(leftRect, 0, ws, ref adjRec);
        ArenaShapeClipper.EmitUnionConvexFill(rightRect, 1, ws, ref adjRec);
        Assert.Equal(2, adjRec.FillCount);
        Assert.InRange(adjRec.TotalFillArea, 799f, 801f);

        // 2. 两个重叠矩形（各 500，重叠 200）：并集总面积 800。
        ws.ResetCovered();
        var ovRec = new RecordingConsumer { Bounds = arena };
        Span<Vector2> rA = [new(80f, 90f), new(105f, 90f), new(105f, 110f), new(80f, 110f)];
        Span<Vector2> rB = [new(95f, 90f), new(120f, 90f), new(120f, 110f), new(95f, 110f)];
        ArenaShapeClipper.EmitUnionConvexFill(rA, 0, ws, ref ovRec);
        ArenaShapeClipper.EmitUnionConvexFill(rB, 1, ws, ref ovRec);
        Assert.InRange(ovRec.TotalFillArea, 799f, 801f);

        // 3. 两个重叠圆形 AoE（半径 10，圆心距 10），emitStroke: false 无描边。
        ws.ResetCovered();
        var c1 = HazardPrimitive.CreateCircle(new Vector2(95f, 100f), 10f, 0f, 5f);
        var c2 = HazardPrimitive.CreateCircle(new Vector2(105f, 100f), 10f, 0f, 5f);
        var uc0 = new UnionConsumer(ws, 0, arena);
        ArenaShapeClipper.ClipHazard(in arena, in c1, ws, ref uc0, emitStroke: false);
        var uc1 = new UnionConsumer(ws, 1, arena);
        ArenaShapeClipper.ClipHazard(in arena, in c2, ws, ref uc1, emitStroke: false);
        const float r = 10f;
        var overlapArea = (2f * r * r * MathF.Acos(0.5f)) - (r * r * MathF.Sqrt(3f) * 0.5f);
        var expectedCircleUnion = (2f * MathF.PI * r * r) - overlapArea;
        Assert.Equal(0, uc0.Inner.StrokeCount + uc1.Inner.StrokeCount);
        Assert.InRange(uc0.Inner.TotalFillArea + uc1.Inner.TotalFillArea, expectedCircleUnion * 0.98f, expectedCircleUnion * 1.02f);

        // 4. 单个十字 AoE（groupId = -1）：交叉中心重叠面积被消除，总面积 = 2*(30*8) - 8*8 = 416。
        ws.ResetCovered();
        var cross = HazardPrimitive.CreateCross(new Vector2(100f, 100f), 0f, 15f, 4f, 0f, 5f);
        var crossConsumer = new UnionConsumer(ws, -1, arena);
        ArenaShapeClipper.ClipHazard(in arena, in cross, ws, ref crossConsumer, emitStroke: false);
        Assert.Equal(0, crossConsumer.Inner.StrokeCount);
        Assert.InRange(crossConsumer.Inner.TotalFillArea, 416f * 0.99f, 416f * 1.01f);

        // 5. 紧迫度优先级：紧急小圆先绘完整面积，远期大圆仅绘未覆盖环形残余。
        ws.ResetCovered();
        var urgentSmall = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 6f, 0f, 1f);
        var lateLarge = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 12f, 0f, 5f);
        var smallConsumer = new UnionConsumer(ws, 0, arena);
        ArenaShapeClipper.ClipHazard(in arena, in urgentSmall, ws, ref smallConsumer, emitStroke: false);
        var largeConsumer = new UnionConsumer(ws, 1, arena);
        ArenaShapeClipper.ClipHazard(in arena, in lateLarge, ws, ref largeConsumer, emitStroke: false);
        var expectedSmall = MathF.PI * 36f;
        var expectedRing = (MathF.PI * 144f) - expectedSmall;
        Assert.InRange(smallConsumer.Inner.TotalFillArea, expectedSmall * 0.97f, expectedSmall * 1.02f);
        Assert.InRange(largeConsumer.Inner.TotalFillArea, expectedRing * 0.96f, expectedRing * 1.04f);

        // 6. 稳态零堆分配校验。
        var mixed = new[]
        {
            HazardPrimitive.CreateCircle(new Vector2(94f, 100f), 9f, 0f, 1f),
            HazardPrimitive.CreateCircle(new Vector2(106f, 100f), 9f, 0f, 2f),
            HazardPrimitive.CreateRect(new Vector2(100f, 100f), 0.3f, 18f, 18f, 4f, 0f, 3f),
            HazardPrimitive.CreateCross(new Vector2(100f, 100f), 0.1f, 16f, 3f, 0f, 4f),
            HazardPrimitive.CreateDonut(new Vector2(100f, 100f), 8f, 15f, 0f, 5f),
            HazardPrimitive.CreateCircle(new Vector2(100f, 92f), 8f, 0f, 6f),
        };
        for (var w = 0; w < 4; w++)
        {
            ws.ResetCovered();
            for (var i = 0; i < mixed.Length; i++)
            {
                var noop = new NoopUnionConsumer(ws, mixed[i].Kind == HazardKind.Cross ? -1 : i);
                ArenaShapeClipper.ClipHazard(in arena, in mixed[i], ws, ref noop, emitStroke: false);
            }
        }

        var minAlloc = long.MaxValue;
        for (var iter = 0; iter < 8; iter++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ws.ResetCovered();
            for (var i = 0; i < mixed.Length; i++)
            {
                var noop = new NoopUnionConsumer(ws, mixed[i].Kind == HazardKind.Cross ? -1 : i);
                ArenaShapeClipper.ClipHazard(in arena, in mixed[i], ws, ref noop, emitStroke: false);
            }
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    private struct OuterEdgeRecorder : IOuterEdgeConsumer
    {
        public int SegmentCount;
        public float TotalLength;
        public bool AnyInternalAtX100;
        public bool HasUrgentColor;
        public bool HasFutureColor;
        public uint UrgentColor;
        public uint FutureColor;

        public void AcceptOuterEdge(Vector2 worldStart, Vector2 worldEnd, uint color)
        {
            SegmentCount++;
            TotalLength += Vector2.Distance(worldStart, worldEnd);
            var mid = Vector2.Lerp(worldStart, worldEnd, 0.5f);
            if (MathF.Abs(worldStart.X - 100f) < 0.05f && MathF.Abs(worldEnd.X - 100f) < 0.05f
                && mid.Y > 90.1f && mid.Y < 109.9f)
            {
                AnyInternalAtX100 = true;
            }
            if (color == UrgentColor)
                HasUrgentColor = true;
            if (color == FutureColor)
                HasFutureColor = true;
        }
    }

    private struct ColoredNoopUnionConsumer(ArenaClipWorkspace workspace, int groupId, uint color) : IClippedGeometryConsumer
    {
        public NoopConsumer Inner;

        public void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon)
            => ArenaShapeClipper.EmitUnionConvexFill(worldPolygon, groupId, workspace, ref Inner, color);

        public void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd)
            => Inner.AcceptStrokeSegment(worldStart, worldEnd);
    }

    private struct NoopOuterEdgeConsumer : IOuterEdgeConsumer
    {
        public int Count;

        public void AcceptOuterEdge(Vector2 worldStart, Vector2 worldEnd, uint color) => Count++;
    }

    [Fact]
    public void EmitCoveredOuterEdgeSegments_RemovesSharedInternalSeamsAndPreservesOuterPerimeterZeroAlloc()
    {
        var ws = new ArenaClipWorkspace();
        var arena = ArenaBounds.CreateRect(new Vector2(100f, 100f), 40f, 40f);
        var sink = default(NoopConsumer);

        // 1. 两个贴边相邻矩形：外周长严格等于 120，且 x = 100 内部共享边完全剔除。
        ws.ResetCovered();
        Span<Vector2> leftRect = [new(80f, 90f), new(100f, 90f), new(100f, 110f), new(80f, 110f)];
        Span<Vector2> rightRect = [new(100f, 90f), new(120f, 90f), new(120f, 110f), new(100f, 110f)];
        ArenaShapeClipper.EmitUnionConvexFill(leftRect, 0, ws, ref sink, 0x80008080u);
        ArenaShapeClipper.EmitUnionConvexFill(rightRect, 1, ws, ref sink, 0x80008080u);
        var adjEdges = new OuterEdgeRecorder();
        ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref adjEdges);
        Assert.InRange(adjEdges.TotalLength, 119.9f, 120.1f);
        Assert.False(adjEdges.AnyInternalAtX100);

        // 2. 两个重叠矩形：外周长严格等于 120，内部切割边全部剔除。
        ws.ResetCovered();
        Span<Vector2> rA = [new(80f, 90f), new(105f, 90f), new(105f, 110f), new(80f, 110f)];
        Span<Vector2> rB = [new(95f, 90f), new(120f, 90f), new(120f, 110f), new(95f, 110f)];
        ArenaShapeClipper.EmitUnionConvexFill(rA, 0, ws, ref sink, 0x80008080u);
        ArenaShapeClipper.EmitUnionConvexFill(rB, 1, ws, ref sink, 0x80008080u);
        var ovEdges = new OuterEdgeRecorder();
        ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref ovEdges);
        Assert.InRange(ovEdges.TotalLength, 119.9f, 120.1f);

        // 3. 单个十字 AoE（armLength=15, halfWidth=4）：外周长严格等于 8 * 15 = 120。
        ws.ResetCovered();
        var cross = HazardPrimitive.CreateCross(new Vector2(100f, 100f), 0f, 15f, 4f, 0f, 5f);
        var crossUnion = new ColoredNoopUnionConsumer(ws, -1, 0x9E008080u);
        ArenaShapeClipper.ClipHazard(in arena, in cross, ws, ref crossUnion, emitStroke: false);
        var crossEdges = new OuterEdgeRecorder();
        ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref crossEdges);
        Assert.InRange(crossEdges.TotalLength, 119.8f, 120.2f);

        // 4. 双紧迫度同心圆（紧急小圆完全在远期大圆内）：仅保留大圆外轮廓颜色，内部小圆交界被剔除。
        const uint urgentCol = 0x9E008080u;
        const uint futureCol = 0x40008080u;
        ws.ResetCovered();
        var innerCircle = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 6f, 0f, 1f);
        var outerCircle = HazardPrimitive.CreateCircle(new Vector2(100f, 100f), 12f, 0f, 5f);
        var innerUnion = new ColoredNoopUnionConsumer(ws, 0, urgentCol);
        var outerUnion = new ColoredNoopUnionConsumer(ws, 1, futureCol);
        ArenaShapeClipper.ClipHazard(in arena, in innerCircle, ws, ref innerUnion, emitStroke: false);
        ArenaShapeClipper.ClipHazard(in arena, in outerCircle, ws, ref outerUnion, emitStroke: false);
        var ringEdges = new OuterEdgeRecorder { UrgentColor = urgentCol, FutureColor = futureCol };
        ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref ringEdges);
        var expectedOuterPerimeter = MathF.Tau * 12f;
        Assert.InRange(ringEdges.TotalLength, expectedOuterPerimeter * 0.98f, expectedOuterPerimeter * 1.02f);
        Assert.False(ringEdges.HasUrgentColor);
        Assert.True(ringEdges.HasFutureColor);

        // 5. 稳态零堆分配校验。
        var noopEdges = default(NoopOuterEdgeConsumer);
        for (var i = 0; i < 4; i++)
            ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref noopEdges);

        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            ArenaShapeClipper.EmitCoveredOuterEdgeSegments(ws, ref noopEdges);
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    private struct NoopConsumer : IClippedGeometryConsumer
    {
        public int Count;

        public void AcceptConvexFill(ReadOnlySpan<Vector2> worldPolygon) => Count += worldPolygon.Length;

        public void AcceptStrokeSegment(Vector2 worldStart, Vector2 worldEnd) => Count++;
    }
}
