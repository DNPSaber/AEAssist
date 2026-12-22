using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 战术雷达无头单测：坐标双向映射、朝向对齐、FitBounds/Zoom/DPI 单次缩放、零分配几何采样、路径裁剪与 DrawListChannelsScope 契约。
public sealed class UiRadarCanvasTests
{
    private const float Eps = 1e-3f;

    [Fact]
    public void NorthUpMapsCardinalsAndRoundTripsAccurately()
    {
        var transform = RadarCanvasTransform.FitBounds(
            canvasMinScreen: new Vector2(100f, 50f),
            logicalSize: new Vector2(216f, 216f),
            worldCenter: new Vector2(100f, 100f),
            halfExtentYalms: 20f,
            orientation: RadarOrientationMode.NorthUp,
            zoom: 1f,
            dpiScale: 1f,
            paddingLogical: 8f);

        // 可用逻辑半径 = (216/2 - 8) = 100px，halfExtent = 20y => 5 px/yalm。
        Assert.Equal(5f, transform.PixelsPerYalm, Eps);
        Assert.Equal(new Vector2(208f, 158f), transform.CanvasCenter);

        // 世界中心落在画布中心；+X 东向右、+Z 南向下、-Z 北向上、-X 西向左。
        AssertVectorNear(transform.CanvasCenter, transform.WorldToScreen(new Vector2(100f, 100f)), Eps);
        AssertVectorNear(transform.CanvasCenter + new Vector2(50f, 0f), transform.WorldToScreen(new Vector2(110f, 100f)), Eps);
        AssertVectorNear(transform.CanvasCenter + new Vector2(0f, 50f), transform.WorldToScreen(new Vector2(100f, 110f)), Eps);
        AssertVectorNear(transform.CanvasCenter + new Vector2(0f, -50f), transform.WorldToScreen(new Vector2(100f, 90f)), Eps);
        AssertVectorNear(transform.CanvasCenter + new Vector2(-50f, 0f), transform.WorldToScreen(new Vector2(90f, 100f)), Eps);

        // 正反变换往返精度（含 Vector3 重载）。
        var samples = new[]
        {
            new Vector2(100f, 100f),
            new Vector2(113.7f, 84.2f),
            new Vector2(82.5f, 119.8f),
            new Vector2(120f, 120f),
        };
        foreach (var world in samples)
        {
            var screen = transform.WorldToScreen(world);
            var back = transform.ScreenToWorld(screen);
            AssertVectorNear(world, back, Eps);

            var screen3 = transform.WorldToScreen(new Vector3(world.X, 42.5f, world.Y));
            AssertVectorNear(screen, screen3, Eps);
            var back3 = transform.ScreenToWorld3(screen3, y: 42.5f);
            Assert.Equal(world.X, back3.X, Eps);
            Assert.Equal(42.5f, back3.Y, Eps);
            Assert.Equal(world.Y, back3.Z, Eps);
        }
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(MathF.PI * 0.5f)]
    [InlineData(MathF.PI)]
    [InlineData(-MathF.PI * 0.5f)]
    [InlineData(0.73f)]
    [InlineData(-2.15f)]
    public void CameraUpAlignsCameraForwardUpwardAndRoundTripsAccurately(float cameraAzimuth)
    {
        var center = new Vector2(100f, 100f);
        var transform = RadarCanvasTransform.FitBounds(
            canvasMinScreen: new Vector2(40f, 20f),
            logicalSize: new Vector2(240f, 240f),
            worldCenter: center,
            halfExtentYalms: 20f,
            orientation: RadarOrientationMode.CameraUp,
            cameraAzimuthRadians: cameraAzimuth,
            zoom: 1.25f,
            dpiScale: 1.5f,
            paddingLogical: 8f);

        // FFXIV 相机前向 = (sin a, cos a) 必须映射到屏幕正上方 (0, -1)；相机右向 = (-cos a, sin a) 必须映射到屏幕正右方 (+1, 0)。
        var camForward = new Vector2(MathF.Sin(cameraAzimuth), MathF.Cos(cameraAzimuth));
        var camRight = new Vector2(-MathF.Cos(cameraAzimuth), MathF.Sin(cameraAzimuth));

        var forwardScreen = transform.WorldToScreen(center + camForward * 10f) - transform.CanvasCenter;
        var rightScreen = transform.WorldToScreen(center + camRight * 10f) - transform.CanvasCenter;
        var expectedDist = transform.WorldLengthToPixels(10f);

        AssertVectorNear(new Vector2(0f, -expectedDist), forwardScreen, 1e-2f);
        AssertVectorNear(new Vector2(expectedDist, 0f), rightScreen, 1e-2f);

        // 任意点正反变换精度验证。
        var probe = new Vector2(117.3f, 88.6f);
        var roundTrip = transform.ScreenToWorld(transform.WorldToScreen(probe));
        AssertVectorNear(probe, roundTrip, Eps);
    }

    [Fact]
    public void CameraUpFacingNorthMatchesNorthUpIdentically()
    {
        var northUp = RadarCanvasTransform.FitBounds(
            new Vector2(10f, 20f), new Vector2(260f, 260f), new Vector2(100f, 100f), 20f,
            RadarOrientationMode.NorthUp, cameraAzimuthRadians: 0f, zoom: 1.1f, dpiScale: 1.25f);

        var cameraNorth = RadarCanvasTransform.FitBounds(
            new Vector2(10f, 20f), new Vector2(260f, 260f), new Vector2(100f, 100f), 20f,
            RadarOrientationMode.CameraUp, cameraAzimuthRadians: MathF.PI, zoom: 1.1f, dpiScale: 1.25f);

        var probe = new Vector2(112f, 91f);
        AssertVectorNear(northUp.WorldToScreen(probe), cameraNorth.WorldToScreen(probe), Eps);
        AssertVectorNear(northUp.WorldDirectionToScreen(0.9f), cameraNorth.WorldDirectionToScreen(0.9f), Eps);
    }

    [Theory]
    [InlineData(RadarOrientationMode.NorthUp, 0f)]
    [InlineData(RadarOrientationMode.CameraUp, 0f)]
    [InlineData(RadarOrientationMode.CameraUp, MathF.PI * 0.5f)]
    [InlineData(RadarOrientationMode.CameraUp, -1.23f)]
    public void FacingVectorMatchesGameSinCosConventionAndRoundTrips(RadarOrientationMode mode, float cameraAzimuth)
    {
        var transform = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(200f, 200f), Vector2.Zero, 20f,
            mode, cameraAzimuth, zoom: 1f, dpiScale: 1f);

        var facings = new[] { 0f, MathF.PI * 0.25f, MathF.PI * 0.5f, MathF.PI, -MathF.PI * 0.5f, -2.4f };
        foreach (var rot in facings)
        {
            // 与 Contracts.Geometry.Direction(rot) 保持一致：dir = (sin rot, 0, cos rot)。
            var gameDir3 = Geometry.Direction(rot);
            var gameDir2 = new Vector2(gameDir3.X, gameDir3.Z);

            var mappedDelta = transform.WorldToScreen(gameDir2) - transform.WorldToScreen(Vector2.Zero);
            var expectedDir = Vector2.Normalize(mappedDelta);
            var actualDir = transform.WorldDirectionToScreen(rot);
            var fromVecDir = transform.WorldDirectionToScreen(gameDir2);

            AssertVectorNear(expectedDir, actualDir, Eps);
            AssertVectorNear(expectedDir, fromVecDir, Eps);

            // ImGui 屏幕极角与方向向量一致。
            var screenAngle = transform.WorldFacingToScreenAngle(rot);
            AssertVectorNear(actualDir, new Vector2(MathF.Cos(screenAngle), MathF.Sin(screenAngle)), Eps);

            // 屏幕方向反算回游戏朝向角。
            Assert.True(transform.TryScreenDirectionToWorldFacing(actualDir, out var recovered));
            AssertVectorNear(gameDir2, new Vector2(MathF.Sin(recovered), MathF.Cos(recovered)), Eps);
        }

        Assert.False(transform.TryScreenDirectionToWorldFacing(Vector2.Zero, out _));
        Assert.False(transform.TryScreenDirectionToWorldFacing(new Vector2(float.NaN, 1f), out _));
    }

    [Fact]
    public void FitBoundsZoomAndSingleDpiScalingNeverDoubleScale()
    {
        var logicalSize = new Vector2(216f, 216f);
        var dpis = new[] { 1f, 1.25f, 1.5f, 2f };

        var baseline = RadarCanvasTransform.FitBounds(
            new Vector2(10f, 20f), logicalSize, new Vector2(100f, 100f), halfExtentYalms: 20f,
            zoom: 1f, dpiScale: 1f, paddingLogical: 8f);

        foreach (var dpi in dpis)
        {
            var scaled = RadarCanvasTransform.FitBounds(
                new Vector2(10f, 20f), logicalSize, new Vector2(100f, 100f), halfExtentYalms: 20f,
                zoom: 1f, dpiScale: dpi, paddingLogical: 8f);

            // DPI 严格仅乘一次：ScreenSize、PixelsPerYalm、ScaleLogical 均与 dpi 呈线性关系而非平方关系。
            AssertVectorNear(logicalSize * dpi, scaled.ScreenSize, Eps);
            Assert.Equal(baseline.LogicalPixelsPerYalm, scaled.LogicalPixelsPerYalm, Eps);
            Assert.Equal(baseline.PixelsPerYalm * dpi, scaled.PixelsPerYalm, Eps);
            Assert.Equal(2f * dpi, scaled.ScaleLogical(2f), Eps);

            // 世界边界点落于画布内距边缘恰好 paddingLogical * dpi 处。
            var eastEdge = scaled.WorldToScreen(new Vector2(120f, 100f));
            Assert.Equal(scaled.CanvasMax.X - 8f * dpi, eastEdge.X, Eps);

            // FitScreenRect 接收已缩放屏幕尺寸时与 FitBounds 完全一致，绝不二次乘 DPI。
            var fromScreenRect = RadarCanvasTransform.FitScreenRect(
                new Vector2(10f, 20f), logicalSize * dpi, new Vector2(100f, 100f), halfExtentYalms: 20f,
                zoom: 1f, dpiScale: dpi, paddingLogical: 8f);
            AssertVectorNear(scaled.LogicalSize, fromScreenRect.LogicalSize, Eps);
            AssertVectorNear(scaled.ScreenSize, fromScreenRect.ScreenSize, Eps);
            Assert.Equal(scaled.PixelsPerYalm, fromScreenRect.PixelsPerYalm, Eps);
            AssertVectorNear(scaled.WorldToScreen(new Vector2(115f, 92f)), fromScreenRect.WorldToScreen(new Vector2(115f, 92f)), Eps);
        }

        // 手动缩放与钳制验证。
        var zoomed = baseline.WithZoom(2f);
        Assert.Equal(baseline.PixelsPerYalm * 2f, zoomed.PixelsPerYalm, Eps);
        Assert.Equal(RadarCanvasTransform.MinZoom, baseline.WithZoom(0.001f).Zoom, Eps);
        Assert.Equal(RadarCanvasTransform.MaxZoom, baseline.WithZoom(999f).Zoom, Eps);
        Assert.Equal(1f, baseline.WithZoom(float.NaN).Zoom, Eps);

        // 矩形 FitBounds 在相机旋转 35° 下四个世界角点仍全部落入画布内边距以内。
        var rectFit = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(300f, 220f), new Vector2(100f, 100f), new Vector2(24f, 14f),
            RadarOrientationMode.CameraUp, cameraAzimuthRadians: 0.61f, zoom: 1f, dpiScale: 1.5f, paddingLogical: 8f);
        var padPx = 8f * 1.5f - 0.1f;
        var worldCorners = new[]
        {
            new Vector2(76f, 86f), new Vector2(124f, 86f),
            new Vector2(124f, 114f), new Vector2(76f, 114f),
        };
        foreach (var corner in worldCorners)
        {
            var pt = rectFit.WorldToScreen(corner);
            Assert.InRange(pt.X, rectFit.CanvasMin.X + padPx, rectFit.CanvasMax.X - padPx);
            Assert.InRange(pt.Y, rectFit.CanvasMin.Y + padPx, rectFit.CanvasMax.Y - padPx);
        }
    }

    [Fact]
    public void SampleCircleAndConeProduceExpectedGeometryWindingAndRespectBufferBounds()
    {
        var transform = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(216f, 216f), Vector2.Zero, 20f,
            RadarOrientationMode.CameraUp, cameraAzimuthRadians: MathF.PI * 0.5f, zoom: 1f, dpiScale: 1f, paddingLogical: 8f);

        // 1. 圆形：固定段数、精确半径、CW 绕序、缓冲安全。
        Span<Vector2> circle = stackalloc Vector2[24];
        var circleCount = UiRadarCanvas.SampleCircle(transform, new Vector2(4f, -2f), 6f, circle, segments: 16);
        Assert.Equal(16, circleCount);
        var screenCenter = transform.WorldToScreen(new Vector2(4f, -2f));
        var expectedRadiusPx = transform.WorldLengthToPixels(6f);
        for (var i = 0; i < circleCount; i++)
            Assert.Equal(expectedRadiusPx, Vector2.Distance(circle[i], screenCenter), 1e-2f);
        Assert.True(UiRadarCanvas.ComputeSignedArea2(circle[..circleCount]) > 0f);

        // 缓冲不足安全退化且不越界。
        Span<Vector2> tiny = stackalloc Vector2[2];
        Assert.Equal(0, UiRadarCanvas.SampleCircle(transform, Vector2.Zero, 5f, tiny));
        Span<Vector2> small = stackalloc Vector2[5];
        Assert.Equal(5, UiRadarCanvas.SampleCircle(transform, Vector2.Zero, 5f, small, segments: 32));

        // 2. 扇形：顶点 0 为原点、中点对齐朝向向量、CW 绕序。
        Span<Vector2> cone = stackalloc Vector2[32];
        const float facing = 0.8f;
        const float halfAngle = MathF.PI / 4f;
        var coneCount = UiRadarCanvas.SampleCone(transform, new Vector2(2f, 3f), facing, 10f, halfAngle, cone, arcSegments: 8);
        Assert.Equal(10, coneCount);
        var originScreen = transform.WorldToScreen(new Vector2(2f, 3f));
        AssertVectorNear(originScreen, cone[0], Eps);

        var midArc = cone[1 + 4];
        var expectedMid = originScreen + transform.WorldDirectionToScreen(facing) * transform.WorldLengthToPixels(10f);
        AssertVectorNear(expectedMid, midArc, 1e-2f);
        Assert.True(UiRadarCanvas.ComputeSignedArea2(cone[..coneCount]) > 0f);

        // 整圆半角（π）退化为圆周采样。
        var fullConeCount = UiRadarCanvas.SampleCone(transform, Vector2.Zero, facing, 10f, MathF.PI, cone, arcSegments: 16);
        Assert.Equal(16, fullConeCount);
        Assert.Equal(0, UiRadarCanvas.SampleCone(transform, Vector2.Zero, facing, 10f, halfAngle, tiny));
    }

    [Fact]
    public void SampleDonutAndDonutSectorMaintainRadialAlignmentAndClosedContours()
    {
        var transform = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(216f, 216f), Vector2.Zero, 20f,
            RadarOrientationMode.NorthUp, zoom: 1f, dpiScale: 1f, paddingLogical: 8f);

        Span<Vector2> outer = stackalloc Vector2[20];
        Span<Vector2> inner = stackalloc Vector2[20];
        var ringCount = UiRadarCanvas.SampleDonutRings(transform, Vector2.Zero, innerRadiusYalms: 5f, outerRadiusYalms: 12f, outer, inner, segments: 16);
        Assert.Equal(16, ringCount);

        var outerPx = transform.WorldLengthToPixels(12f);
        var innerPx = transform.WorldLengthToPixels(5f);
        for (var i = 0; i < ringCount; i++)
        {
            Assert.Equal(outerPx, Vector2.Distance(outer[i], transform.CanvasCenter), 1e-2f);
            Assert.Equal(innerPx, Vector2.Distance(inner[i], transform.CanvasCenter), 1e-2f);
            // 内外顶点共射线。
            var dirOuter = Vector2.Normalize(outer[i] - transform.CanvasCenter);
            var dirInner = Vector2.Normalize(inner[i] - transform.CanvasCenter);
            AssertVectorNear(dirOuter, dirInner, Eps);
        }
        Assert.True(UiRadarCanvas.ComputeSignedArea2(outer[..ringCount]) > 0f);
        Assert.Equal(0, UiRadarCanvas.SampleDonutRings(transform, Vector2.Zero, 10f, 10f, outer, inner));

        // 扇环闭合轮廓：前半段外弧 CW，后半段内弧逆序回归，零越界。
        Span<Vector2> sector = stackalloc Vector2[24];
        var sectorCount = UiRadarCanvas.SampleDonutSector(
            transform, Vector2.Zero, facingRadians: MathF.PI, innerRadiusYalms: 4f, outerRadiusYalms: 10f,
            halfAngleRadians: MathF.PI / 3f, sector, arcSegments: 6);
        Assert.Equal(14, sectorCount);
        for (var i = 0; i < 7; i++)
            Assert.Equal(transform.WorldLengthToPixels(10f), Vector2.Distance(sector[i], transform.CanvasCenter), 1e-2f);
        for (var i = 7; i < 14; i++)
            Assert.Equal(transform.WorldLengthToPixels(4f), Vector2.Distance(sector[i], transform.CanvasCenter), 1e-2f);
        Assert.True(UiRadarCanvas.ComputeSignedArea2(sector[..sectorCount]) > 0f);

        Span<Vector2> tooSmall = stackalloc Vector2[3];
        Assert.Equal(0, UiRadarCanvas.SampleDonutSector(transform, Vector2.Zero, 0f, 4f, 10f, 0.5f, tooSmall));
    }

    [Fact]
    public void SampleRectCrossAndPolygonMatchWorldGeometryAndClockwiseWinding()
    {
        var transform = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(216f, 216f), Vector2.Zero, 20f,
            RadarOrientationMode.NorthUp, zoom: 1f, dpiScale: 1f, paddingLogical: 8f);

        // 矩形：朝向正北 (π)，前长 10y、后长 2y、半宽 3y。
        Span<Vector2> rect = stackalloc Vector2[4];
        Assert.Equal(4, UiRadarCanvas.SampleRect(transform, Vector2.Zero, MathF.PI, lengthYalms: 10f, halfWidthYalms: 3f, backLengthYalms: 2f, rect));
        Assert.True(UiRadarCanvas.ComputeSignedArea2(rect) > 0f);

        // 验证 4 角点在世界坐标系中的精确坐标。
        AssertVectorNear(new Vector2(-3f, -10f), transform.ScreenToWorld(rect[0]), Eps);
        AssertVectorNear(new Vector2(3f, -10f), transform.ScreenToWorld(rect[1]), Eps);
        AssertVectorNear(new Vector2(3f, 2f), transform.ScreenToWorld(rect[2]), Eps);
        AssertVectorNear(new Vector2(-3f, 2f), transform.ScreenToWorld(rect[3]), Eps);

        Span<Vector2> rectTooSmall = stackalloc Vector2[3];
        Assert.Equal(0, UiRadarCanvas.SampleRect(transform, Vector2.Zero, 0f, 10f, 3f, 0f, rectTooSmall));

        // 十字：12 顶点无自交 CW 轮廓，且面积 = 4*L*W - 4*W^2 = 2 * Area2 / 2。
        Span<Vector2> cross = stackalloc Vector2[12];
        Assert.Equal(12, UiRadarCanvas.SampleCross(transform, Vector2.Zero, facingRadians: 0.45f, lengthYalms: 12f, halfWidthYalms: 3f, cross));
        var crossAreaWorld = UiRadarCanvas.ComputeSignedArea2(cross) * 0.5f / (transform.PixelsPerYalm * transform.PixelsPerYalm);
        var expectedCrossArea = (4f * 12f * 3f) + (4f * 12f * 3f) - (4f * 3f * 3f); // 两条 24x6 臂减去重叠 6x6 中心 = 252
        Assert.Equal(expectedCrossArea, crossAreaWorld, 1e-1f);

        // 臂长等于半宽退化为 4 顶点正方形；缓冲不足 12 时返回 0。
        Span<Vector2> crossSmall = stackalloc Vector2[11];
        Assert.Equal(0, UiRadarCanvas.SampleCross(transform, Vector2.Zero, 0f, 12f, 3f, crossSmall));
        Assert.Equal(4, UiRadarCanvas.SampleCross(transform, Vector2.Zero, 0f, 5f, 5f, rect));

        // 多边形：自动修正 CCW 为 CW，并拒绝 NaN 顶点。
        ReadOnlySpan<Vector2> ccwWorld = [new(0f, 0f), new(0f, 10f), new(10f, 10f)]; // 屏幕下为 CCW
        Span<Vector2> poly = stackalloc Vector2[4];
        Assert.Equal(3, UiRadarCanvas.SamplePolygon(transform, ccwWorld, poly, ensureClockwise: true));
        Assert.True(UiRadarCanvas.ComputeSignedArea2(poly[..3]) > 0f);

        ReadOnlySpan<Vector2> invalidWorld = [new(0f, 0f), new(float.NaN, 1f), new(2f, 2f)];
        Assert.Equal(0, UiRadarCanvas.SamplePolygon(transform, invalidWorld, poly));
    }

    [Fact]
    public void PathClippingAndVisibilityCullingHandleBoundaryCrossingsAndReentry()
    {
        var transform = RadarCanvasTransform.FitBounds(
            new Vector2(0f, 0f), new Vector2(200f, 200f), Vector2.Zero, halfExtentYalms: 20f,
            RadarOrientationMode.NorthUp, zoom: 1f, dpiScale: 1f, paddingLogical: 0f);

        // 画布屏幕范围 [0, 200] x [0, 200]，世界范围 [-20, 20] x [-20, 20]。
        Assert.True(transform.IsWorldPointVisible(new Vector2(0f, 0f)));
        Assert.False(transform.IsWorldPointVisible(new Vector2(25f, 0f)));
        // 圆心在画布外 25y，半径 6y 仍与画布边界 20y 相交 => 可见；半径 4y => 不可见。
        Assert.True(transform.IsWorldCircleVisible(new Vector2(25f, 0f), 6f));
        Assert.False(transform.IsWorldCircleVisible(new Vector2(25f, 0f), 4f));

        // 线段裁剪：完全在外返回 false；斜穿画布精确裁剪到边界。
        Assert.False(UiRadarCanvas.TryClipSegmentToCanvas(transform, new Vector2(-50f, -50f), new Vector2(-10f, 50f), out _, out _));
        Assert.True(UiRadarCanvas.TryClipSegmentToCanvas(transform, new Vector2(-50f, 100f), new Vector2(250f, 100f), out var ca, out var cb));
        AssertVectorNear(new Vector2(0f, 100f), ca, Eps);
        AssertVectorNear(new Vector2(200f, 100f), cb, Eps);

        // 折线出界后再次入界：应拆分为 2 段连续可见子折线，无越界写入。
        ReadOnlySpan<Vector2> worldPath =
        [
            new(-10f, 0f),  // 在内
            new(30f, 0f),   // 出右界
            new(30f, 10f),  // 在右界外
            new(10f, 10f),  // 从右界重新入内
            new(0f, 10f),   // 在内延续
        ];
        Span<Vector2> clippedVerts = stackalloc Vector2[16];
        Span<Range> runs = stackalloc Range[4];
        var total = UiRadarCanvas.ClipWorldPolylineToCanvas(transform, worldPath, clippedVerts, runs, out var runCount);

        Assert.Equal(2, runCount);
        Assert.Equal(5, total);

        var run0 = clippedVerts[runs[0]];
        Assert.Equal(2, run0.Length);
        AssertVectorNear(transform.WorldToScreen(new Vector2(-10f, 0f)), run0[0], Eps);
        AssertVectorNear(new Vector2(200f, 100f), run0[1], Eps);

        var run1 = clippedVerts[runs[1]];
        Assert.Equal(3, run1.Length);
        AssertVectorNear(new Vector2(200f, 150f), run1[0], Eps);
        AssertVectorNear(transform.WorldToScreen(new Vector2(10f, 10f)), run1[1], Eps);
        AssertVectorNear(transform.WorldToScreen(new Vector2(0f, 10f)), run1[2], Eps);
    }

    [Fact]
    public void GeometrySamplersAndPathClippingAllocateZeroBytes()
    {
        var transform = RadarCanvasTransform.FitBounds(
            Vector2.Zero, new Vector2(240f, 240f), new Vector2(100f, 100f), 20f,
            RadarOrientationMode.CameraUp, cameraAzimuthRadians: 0.7f, zoom: 1.1f, dpiScale: 1.5f);

        Span<Vector2> poly = stackalloc Vector2[64];
        Span<Vector2> outer = stackalloc Vector2[64];
        Span<Vector2> inner = stackalloc Vector2[64];
        Span<Vector2> clipped = stackalloc Vector2[32];
        Span<Range> runs = stackalloc Range[8];
        ReadOnlySpan<Vector2> path = [new(70f, 100f), new(100f, 100f), new(130f, 110f)];

        // 预热 JIT。
        _ = UiRadarCanvas.SampleCircle(transform, new Vector2(100f, 100f), 8f, poly);
        _ = UiRadarCanvas.SampleCone(transform, new Vector2(100f, 100f), 0.5f, 10f, 0.7f, poly);
        _ = UiRadarCanvas.SampleDonutRings(transform, new Vector2(100f, 100f), 4f, 10f, outer, inner);
        _ = UiRadarCanvas.SampleDonutSector(transform, new Vector2(100f, 100f), 0.5f, 4f, 10f, 0.7f, poly);
        _ = UiRadarCanvas.SampleRect(transform, new Vector2(100f, 100f), 0.5f, 10f, 3f, 2f, poly);
        _ = UiRadarCanvas.SampleCross(transform, new Vector2(100f, 100f), 0.5f, 10f, 3f, poly);
        _ = UiRadarCanvas.ClipWorldPolylineToCanvas(transform, path, clipped, runs, out _);

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            _ = UiRadarCanvas.SampleCircle(transform, new Vector2(100f, 100f), 8f, poly);
            _ = UiRadarCanvas.SampleCone(transform, new Vector2(100f, 100f), 0.5f, 10f, 0.7f, poly);
            _ = UiRadarCanvas.SampleDonutRings(transform, new Vector2(100f, 100f), 4f, 10f, outer, inner);
            _ = UiRadarCanvas.SampleDonutSector(transform, new Vector2(100f, 100f), 0.5f, 4f, 10f, 0.7f, poly);
            _ = UiRadarCanvas.SampleRect(transform, new Vector2(100f, 100f), 0.5f, 10f, 3f, 2f, poly);
            _ = UiRadarCanvas.SampleCross(transform, new Vector2(100f, 100f), 0.5f, 10f, 3f, poly);
            _ = UiRadarCanvas.ClipWorldPolylineToCanvas(transform, path, clipped, runs, out _);
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }

        Assert.Equal(0, minAllocated);
    }

    [Fact]
    public void DrawListChannelsScopeEnforcesSplitSetMergeIdempotencyAndExceptionSafety()
    {
        // 1. 参数校验：非法通道数或初始通道在拆分前直接拒绝。
        var sink = new RecordingChannelSink();
        Assert.Throws<ArgumentOutOfRangeException>(() => { using var _ = new DrawListChannelsScope(sink, 0); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { using var _ = new DrawListChannelsScope(sink, 5, -1); });
        Assert.Throws<ArgumentOutOfRangeException>(() => { using var _ = new DrawListChannelsScope(sink, 5, 5); });
        Assert.Equal(0, sink.SplitCount);
        Assert.Equal(0, sink.MergeCount);

        // 2. 正常 5 层雷达分层绘制生命周期：同通道去重切换 + 幂等 Dispose。
        {
            var scope = new DrawListChannelsScope(sink, channelCount: 5, initialChannel: 0);
            Assert.True(scope.IsActive);
            Assert.Equal(5, scope.ChannelCount);
            Assert.Equal(0, scope.CurrentChannel);
            Assert.Equal(1, sink.SplitCount);
            Assert.Equal(5, sink.LastSplitChannelCount);

            scope.SetCurrentChannel(0); // 相同通道无冗余调用
            Assert.Empty(sink.SetHistory);

            scope.SetCurrentChannel(2);
            scope.SetCurrentChannel(4);
            Assert.Equal([2, 4], sink.SetHistory);
            Assert.Equal(4, scope.CurrentChannel);

            AssertThrowsOutOfRange(ref scope, -1);
            AssertThrowsOutOfRange(ref scope, 5);

            scope.Dispose();
            scope.Dispose(); // 二次释放幂等，绝不重复 Merge
            Assert.True(scope.IsDisposed);
            Assert.False(scope.IsActive);
            Assert.Equal(1, sink.MergeCount);

            var threwDisposed = false;
            try
            {
                scope.SetCurrentChannel(1);
            }
            catch (ObjectDisposedException)
            {
                threwDisposed = true;
            }
            Assert.True(threwDisposed);
        }

        // 3. using 块内业务抛异常时仍无条件 Merge。
        var excSink = new RecordingChannelSink();
        Assert.Throws<InvalidOperationException>((Action)(() =>
        {
            using var scope = new DrawListChannelsScope(excSink, channelCount: 3, initialChannel: 1);
            scope.SetCurrentChannel(2);
            throw new InvalidOperationException("Simulated draw failure");
        }));
        Assert.Equal(1, excSink.SplitCount);
        Assert.Equal(1, excSink.MergeCount);

        // 4. 构造期 initialChannel 切换失败时立即回滚 Merge 并重抛异常（异常安全）。
        var ctorFailSink = new RecordingChannelSink { ThrowOnSet = true };
        Assert.Throws<InvalidOperationException>(() =>
        {
            using var _ = new DrawListChannelsScope(ctorFailSink, channelCount: 4, initialChannel: 2);
        });
        Assert.Equal(1, ctorFailSink.SplitCount);
        Assert.Equal(1, ctorFailSink.MergeCount);

        // 5. Merge 抛异常后再次 Dispose 不重入。
        var mergeFailSink = new RecordingChannelSink { ThrowOnMerge = true };
        var failingScope = new DrawListChannelsScope(mergeFailSink, channelCount: 2);
        var threwMerge = false;
        try
        {
            failingScope.Dispose();
        }
        catch (InvalidOperationException)
        {
            threwMerge = true;
        }
        Assert.True(threwMerge);
        failingScope.Dispose();
        Assert.Equal(1, mergeFailSink.MergeCount);

        // 6. 单通道（count == 1）与空 ImDrawListPtr / default 结构体均安全无原生调用且零堆分配。
        var singleSink = new RecordingChannelSink();
        using (var single = new DrawListChannelsScope(singleSink, channelCount: 1))
        {
            Assert.False(single.IsActive);
            single.SetCurrentChannel(0);
        }
        Assert.Equal(0, singleSink.SplitCount);
        Assert.Equal(0, singleSink.MergeCount);

        var uninitialized = default(DrawListChannelsScope);
        var threwInvalid = false;
        try
        {
            uninitialized.SetCurrentChannel(0);
        }
        catch (InvalidOperationException)
        {
            threwInvalid = true;
        }
        Assert.True(threwInvalid);
        uninitialized.Dispose();

        // 空指针路径零堆分配校验。
        var minAlloc = long.MaxValue;
        for (var i = 0; i < 8; i++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            using (var scope = DrawListChannelsScope.Split(default, channelCount: 5, initialChannel: 1))
            {
                scope.SetCurrentChannel(3);
                scope.SetCurrentChannel(4);
            }
            minAlloc = Math.Min(minAlloc, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAlloc);
    }

    private static void AssertThrowsOutOfRange(ref DrawListChannelsScope scope, int invalidChannel)
    {
        var threw = false;
        try
        {
            scope.SetCurrentChannel(invalidChannel);
        }
        catch (ArgumentOutOfRangeException)
        {
            threw = true;
        }
        Assert.True(threw, $"Expected ArgumentOutOfRangeException for channel {invalidChannel}.");
    }

    private static void AssertVectorNear(Vector2 expected, Vector2 actual, float tolerance)
    {
        Assert.True(
            MathF.Abs(expected.X - actual.X) <= tolerance && MathF.Abs(expected.Y - actual.Y) <= tolerance,
            $"Expected ({expected.X:F4}, {expected.Y:F4}) +/- {tolerance}, got ({actual.X:F4}, {actual.Y:F4}).");
    }

    private sealed class RecordingChannelSink : DrawListChannelsScope.IChannelSink
    {
        public int SplitCount { get; private set; }
        public int LastSplitChannelCount { get; private set; }
        public int MergeCount { get; private set; }
        public List<int> SetHistory { get; } = [];
        public bool ThrowOnSet { get; init; }
        public bool ThrowOnMerge { get; init; }

        public void ChannelsSplit(int count)
        {
            SplitCount++;
            LastSplitChannelCount = count;
        }

        public void ChannelsSetCurrent(int channel)
        {
            if (ThrowOnSet)
                throw new InvalidOperationException("Simulated ChannelsSetCurrent failure");
            SetHistory.Add(channel);
        }

        public void ChannelsMerge()
        {
            MergeCount++;
            if (ThrowOnMerge)
                throw new InvalidOperationException("Simulated ChannelsMerge failure");
        }
    }
}
