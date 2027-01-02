using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Mechanics;
using Dalamud.Bindings.ImGui;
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

    [Theory]
    [InlineData(RadarOrientationMode.NorthUp, 0f, 0f, 0f, 1f)]
    [InlineData(RadarOrientationMode.NorthUp, 0f, MathF.PI * 0.5f, 1f, 0f)]
    [InlineData(RadarOrientationMode.CameraUp, MathF.PI * 0.5f, MathF.PI * 0.5f, 0f, -1f)]
    [InlineData(RadarOrientationMode.CameraUp, MathF.PI * 0.5f, MathF.PI, -1f, 0f)]
    public void SelfFacingArrowPointsFromPlayerInRadarSpace(
        RadarOrientationMode mode, float cameraAzimuth, float facing, float dx, float dy)
    {
        var transform = RadarCanvasTransform.Create(
            Vector2.Zero, new Vector2(240f), Vector2.Zero, 5f, mode, cameraAzimuth);
        var center = transform.WorldToScreen(new Vector2(3f, -2f));
        var arrow = MechanicsRadarOverlayRenderer.ComputeSelfFacingArrow(in transform, center, facing);
        Assert.NotNull(arrow);

        var (tip, right, left) = arrow.Value;
        var forward = new Vector2(dx, dy);
        var side = new Vector2(-dy, dx);
        var tail = (right + left) * 0.5f;
        AssertVectorNear(forward, Vector2.Normalize(tip - center), Eps);
        AssertVectorNear(-forward, Vector2.Normalize(tail - center), Eps);
        Assert.True(Vector2.Dot(tip - tail, forward) > 0f);
        AssertVectorNear(side, Vector2.Normalize(right - left), Eps);
    }

    [Fact]
    public void SelfFacingArrowScalesWithDpiButNotMapZoom()
    {
        static (Vector2 Tip, Vector2 Right, Vector2 Left) Arrow(float zoom, float dpi)
        {
            var transform = RadarCanvasTransform.Create(
                Vector2.Zero, new Vector2(240f), Vector2.Zero, 5f, zoom: zoom, dpiScale: dpi);
            var arrow = MechanicsRadarOverlayRenderer.ComputeSelfFacingArrow(in transform, Vector2.Zero, 0.7f);
            Assert.NotNull(arrow);
            return arrow.Value;
        }

        var normal = Arrow(1f, 1f);
        Assert.Equal(normal, Arrow(3f, 1f));
        var scaled = Arrow(1f, 1.5f);
        AssertVectorNear(normal.Tip * 1.5f, scaled.Tip, Eps);
        AssertVectorNear(normal.Right * 1.5f, scaled.Right, Eps);
        AssertVectorNear(normal.Left * 1.5f, scaled.Left, Eps);
    }

    [Theory]
    [InlineData(float.NaN)]
    [InlineData(float.PositiveInfinity)]
    [InlineData(float.NegativeInfinity)]
    public void SelfFacingArrowIsOmittedForUnknownFacing(float facing)
    {
        var transform = RadarCanvasTransform.Create(Vector2.Zero, new Vector2(240f), Vector2.Zero, 5f);
        Assert.Null(MechanicsRadarOverlayRenderer.ComputeSelfFacingArrow(in transform, transform.CanvasCenter, facing));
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

        // 矩形 FitBounds 在相机旋转 0°..350° 下缩放严格恒定（不呼吸）且四个世界角点均落入画布内边距以内。
        var rectHalf = new Vector2(24f, 14f);
        var padPx = 8f * 1.5f - 0.1f;
        var worldCorners = new[]
        {
            new Vector2(76f, 86f), new Vector2(124f, 86f),
            new Vector2(124f, 114f), new Vector2(76f, 114f),
        };
        float? expectedCameraUpPpy = null;
        for (var deg = 0; deg < 360; deg += 10)
        {
            var azimuth = deg * MathF.PI / 180f;
            var rectFit = RadarCanvasTransform.FitBounds(
                Vector2.Zero, new Vector2(300f, 220f), new Vector2(100f, 100f), rectHalf,
                RadarOrientationMode.CameraUp, cameraAzimuthRadians: azimuth, zoom: 1f, dpiScale: 1.5f, paddingLogical: 8f);
            expectedCameraUpPpy ??= rectFit.PixelsPerYalm;
            Assert.Equal(expectedCameraUpPpy.Value, rectFit.PixelsPerYalm, 1e-4f);

            foreach (var corner in worldCorners)
            {
                var pt = rectFit.WorldToScreen(corner);
                Assert.InRange(pt.X, rectFit.CanvasMin.X + padPx, rectFit.CanvasMax.X - padPx);
                Assert.InRange(pt.Y, rectFit.CanvasMin.Y + padPx, rectFit.CanvasMax.Y - padPx);
            }
        }
    }

    [Fact]
    public void ComputeTransformFillsBoundedArenasAndStaysScaleConstantWhileRotating()
    {
        var canvasMin = new Vector2(20f, 30f);
        var screenSize = new Vector2(360f, 270f);
        const float dpi = 1.5f;
        const float padPx = MechanicsRadarOverlayRenderer.BoundedArenaPaddingLogical * dpi;

        // 1. 圆形场地：NorthUp 下精确贴满短边。
        var circleSnap = new RadarRenderSnapshot { Arena = ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f) };
        var circleNorth = MechanicsRadarOverlayRenderer.ComputeTransform(
            circleSnap, canvasMin, screenSize, RadarOrientationMode.NorthUp, 0f, 1f, dpi);
        Assert.Equal((screenSize.Y - padPx * 2f) / 40f, circleNorth.PixelsPerYalm, Eps);

        // 2. 多种有界场地：验证 NorthUp 满窗贴合，且 CameraUp 旋转 36 个角度缩放恒定并完整入画。
        var complex = ComplexPolygonArena.Create([
            [
                new Vector2(80f, 80f), new Vector2(120f, 80f), new Vector2(120f, 95f),
                new Vector2(95f, 95f), new Vector2(95f, 120f), new Vector2(80f, 120f),
            ]
        ]);
        var arenas = new[]
        {
            ArenaBounds.CreateCircle(new Vector2(100f, 100f), 20f),
            ArenaBounds.CreateRect(new Vector2(100f, 100f), 22f, 14f, rotationRadians: 0f),
            ArenaBounds.CreateRect(new Vector2(100f, 100f), 22f, 14f, rotationRadians: MathF.PI * 0.25f),
            ArenaBounds.CreateConvexPolygon([
                new Vector2(80f, 90f), new Vector2(100f, 75f), new Vector2(120f, 90f),
                new Vector2(115f, 118f), new Vector2(85f, 118f),
            ]),
            ArenaBounds.CreateComposite(
                ArenaBounds.CreateRect(new Vector2(100f, 100f), 20f, 20f),
                [ArenaBounds.CreateCircle(new Vector2(100f, 100f), 6f)]),
            ArenaBounds.CreateComplexPolygon(complex),
        };

        foreach (var arena in arenas)
        {
            var snap = new RadarRenderSnapshot { Arena = arena };
            Assert.True(arena.TryComputeAabb(out var min, out var max));
            var north = MechanicsRadarOverlayRenderer.ComputeTransform(
                snap, canvasMin, screenSize, RadarOrientationMode.NorthUp, 0f, 1f, dpi);

            var spanX = (max.X - min.X) * north.PixelsPerYalm;
            var spanZ = (max.Y - min.Y) * north.PixelsPerYalm;
            var availW = screenSize.X - padPx * 2f;
            var availH = screenSize.Y - padPx * 2f;
            Assert.True(MathF.Abs(spanX - availW) <= 0.1f || MathF.Abs(spanZ - availH) <= 0.1f,
                $"Arena {arena.Kind} should touch at least one canvas axis in NorthUp.");

            float? camPpy = null;
            for (var deg = 0; deg < 360; deg += 10)
            {
                var t = MechanicsRadarOverlayRenderer.ComputeTransform(
                    snap, canvasMin, screenSize, RadarOrientationMode.CameraUp, deg * MathF.PI / 180f, 1f, dpi);
                camPpy ??= t.PixelsPerYalm;
                Assert.Equal(camPpy.Value, t.PixelsPerYalm, 1e-4f);

                AssertArenaContainedInCanvas(in arena, in t, padPx - 0.5f);
            }
        }

        // 3. 多岛屿：CameraUp 下缩放恒定且所有岛屿角点均落入画布内。
        var islandSnap = new RadarRenderSnapshot { IslandCount = 2 };
        islandSnap.Islands[0] = new RadarIslandFootprint(0, ArenaBounds.CreateRect(new Vector2(85f, 100f), 8f, 12f), 0f, true);
        islandSnap.Islands[1] = new RadarIslandFootprint(1, ArenaBounds.CreateRect(new Vector2(115f, 100f), 8f, 12f), 0f, true);
        float? islPpy = null;
        for (var deg = 0; deg < 360; deg += 10)
        {
            var t = MechanicsRadarOverlayRenderer.ComputeTransform(
                islandSnap, canvasMin, screenSize, RadarOrientationMode.CameraUp, deg * MathF.PI / 180f, 1f, dpi);
            islPpy ??= t.PixelsPerYalm;
            Assert.Equal(islPpy.Value, t.PixelsPerYalm, 1e-4f);
            var isl0Bounds = islandSnap.Islands[0].Bounds;
            var isl1Bounds = islandSnap.Islands[1].Bounds;
            AssertArenaContainedInCanvas(in isl0Bounds, in t, padPx - 0.5f);
            AssertArenaContainedInCanvas(in isl1Bounds, in t, padPx - 0.5f);
        }
    }

    [Fact]
    public void ComputeArenaDeckStyleUsesHighContrastBlackWhitePaletteWhenTransparent()
    {
        var transparent = MechanicsRadarOverlayRenderer.ComputeArenaDeckStyle(transparentBackground: true, hasIslands: false, dpiScale: 1f);
        Assert.Equal(0xC00F0F0Fu, transparent.ArenaFillCol);
        Assert.Equal(0xFFFFFFFFu, transparent.ArenaBorderCol);
        Assert.True(transparent.BorderThickness >= 1.6f);

        var transparentIslands = MechanicsRadarOverlayRenderer.ComputeArenaDeckStyle(transparentBackground: true, hasIslands: true, dpiScale: 1.5f);
        Assert.Equal(0xC00F0F0Fu, transparentIslands.ArenaFillCol);
        Assert.Equal(0xFFFFFFFFu, transparentIslands.ArenaBorderCol);
        Assert.Equal(3.0f, transparentIslands.BorderThickness, Eps);

        var opaque = MechanicsRadarOverlayRenderer.ComputeArenaDeckStyle(transparentBackground: false, hasIslands: false, dpiScale: 1f);
        Assert.NotEqual(0xC00F0F0Fu, opaque.ArenaFillCol);
        Assert.NotEqual(0xFFFFFFFFu, opaque.ArenaBorderCol);
    }

    [Theory]
    [InlineData(true, false, 1f)]
    [InlineData(true, true, 1.5f)]
    [InlineData(false, false, 1f)]
    [InlineData(false, true, 2f)]
    public void ComputeArenaDeckStyleHighlightsArenaBorderRedWithGlowWhenDangerActive(
        bool transparentBackground, bool hasIslands, float dpiScale)
    {
        var normal = MechanicsRadarOverlayRenderer.ComputeArenaDeckStyle(transparentBackground, hasIslands, dpiScale, dangerHighlight: false);
        Assert.Equal(0u, normal.ArenaBorderGlowCol);
        Assert.Equal(0f, normal.BorderGlowThickness);

        var danger = MechanicsRadarOverlayRenderer.ComputeArenaDeckStyle(transparentBackground, hasIslands, dpiScale, dangerHighlight: true);
        Assert.Equal(MechanicsRadarOverlayRenderer.ArenaDangerBorderCol, danger.ArenaBorderCol);
        Assert.Equal(MechanicsRadarOverlayRenderer.ArenaDangerBorderGlowCol, danger.ArenaBorderGlowCol);
        Assert.True(danger.BorderThickness >= normal.BorderThickness);
        Assert.True(danger.BorderGlowThickness > danger.BorderThickness);
        Assert.Equal(normal.ArenaFillCol, danger.ArenaFillCol);
        Assert.Equal(normal.CollapsedFillCol, danger.CollapsedFillCol);
        Assert.Equal(normal.CollapsedBorderCol, danger.CollapsedBorderCol);
    }

    [Fact]
    public void HazardUrgencyBucketAndAlphaDecreaseMonotonicallyWithRemainingTime()
    {
        Assert.Equal(0, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(0.0f));
        Assert.Equal(0, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(1.49f));
        Assert.Equal(1, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(1.5f));
        Assert.Equal(1, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(3.99f));
        Assert.Equal(2, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(4.0f));
        Assert.Equal(2, MechanicsRadarOverlayRenderer.ComputeHazardUrgencyBucket(12.0f));

        var a0 = MechanicsRadarOverlayRenderer.ComputeHazardFillAlpha(0.5f);
        var a1 = MechanicsRadarOverlayRenderer.ComputeHazardFillAlpha(2.5f);
        var a2 = MechanicsRadarOverlayRenderer.ComputeHazardFillAlpha(6.0f);
        Assert.Equal(0x9E / 255f, a0, Eps);
        Assert.Equal(0x80 / 255f, a1, Eps);
        Assert.Equal(0x40 / 255f, a2, Eps);
        Assert.True(a0 > a1 && a1 > a2 && a2 > 0f);

        Assert.Equal(0x9E008080u, MechanicsRadarOverlayRenderer.ComputeHazardFillColor(0.5f));
        Assert.Equal(0x80008080u, MechanicsRadarOverlayRenderer.ComputeHazardFillColor(2.5f));
        Assert.Equal(0x40008080u, MechanicsRadarOverlayRenderer.ComputeHazardFillColor(6.0f));
    }

    [Fact]
    public void CardinalLabelPositionsAlignToBorderMidpointsAndFollowRotation()
    {
        var canvasMin = new Vector2(20f, 40f);
        var logicalSize = new Vector2(240f, 240f);
        const float dpi = 1.5f;
        const float inset = 12f;

        // 1. NorthUp：N/E/S/W 精确落在上/右/下/左四条边框正中。
        var northUp = RadarCanvasTransform.FitBounds(
            canvasMin, logicalSize, Vector2.Zero, 20f,
            RadarOrientationMode.NorthUp, cameraAzimuthRadians: 0f, zoom: 1f, dpiScale: dpi);
        var np = MechanicsRadarOverlayRenderer.ComputeCardinalLabelPositions(in northUp, inset);
        AssertVectorNear(new Vector2(northUp.CanvasCenter.X, northUp.CanvasMin.Y + inset), np.North, Eps);
        AssertVectorNear(new Vector2(northUp.CanvasMax.X - inset, northUp.CanvasCenter.Y), np.East, Eps);
        AssertVectorNear(new Vector2(northUp.CanvasCenter.X, northUp.CanvasMax.Y - inset), np.South, Eps);
        AssertVectorNear(new Vector2(northUp.CanvasMin.X + inset, northUp.CanvasCenter.Y), np.West, Eps);

        // 2. CameraUp 面向东（azimuth = π/2）：东在上，南在右，西在下，北在左。
        var facingEast = RadarCanvasTransform.FitBounds(
            canvasMin, logicalSize, Vector2.Zero, 20f,
            RadarOrientationMode.CameraUp, cameraAzimuthRadians: MathF.PI * 0.5f, zoom: 1f, dpiScale: dpi);
        var ep = MechanicsRadarOverlayRenderer.ComputeCardinalLabelPositions(in facingEast, inset);
        AssertVectorNear(new Vector2(facingEast.CanvasCenter.X, facingEast.CanvasMin.Y + inset), ep.East, Eps);
        AssertVectorNear(new Vector2(facingEast.CanvasMax.X - inset, facingEast.CanvasCenter.Y), ep.South, Eps);
        AssertVectorNear(new Vector2(facingEast.CanvasCenter.X, facingEast.CanvasMax.Y - inset), ep.West, Eps);
        AssertVectorNear(new Vector2(facingEast.CanvasMin.X + inset, facingEast.CanvasCenter.Y), ep.North, Eps);

        // 3. 任意角度旋转：四个方位严格落在内缩矩形边框上且成中心对称。
        var minX = northUp.CanvasMin.X + inset;
        var maxX = northUp.CanvasMax.X - inset;
        var minY = northUp.CanvasMin.Y + inset;
        var maxY = northUp.CanvasMax.Y - inset;
        for (var deg = 0; deg < 360; deg += 10)
        {
            var rot = RadarCanvasTransform.FitBounds(
                canvasMin, logicalSize, Vector2.Zero, 20f,
                RadarOrientationMode.CameraUp, cameraAzimuthRadians: deg * MathF.PI / 180f, zoom: 1f, dpiScale: dpi);
            var rp = MechanicsRadarOverlayRenderer.ComputeCardinalLabelPositions(in rot, inset);
            foreach (var p in new[] { rp.North, rp.East, rp.South, rp.West })
            {
                Assert.InRange(p.X, minX - Eps, maxX + Eps);
                Assert.InRange(p.Y, minY - Eps, maxY + Eps);
                var onEdge = MathF.Abs(p.X - minX) <= Eps || MathF.Abs(p.X - maxX) <= Eps
                    || MathF.Abs(p.Y - minY) <= Eps || MathF.Abs(p.Y - maxY) <= Eps;
                Assert.True(onEdge, $"Cardinal point {p} at {deg}° should lie on inset border.");
            }
            AssertVectorNear(rot.CanvasCenter, (rp.North + rp.South) * 0.5f, Eps);
            AssertVectorNear(rot.CanvasCenter, (rp.East + rp.West) * 0.5f, Eps);
        }

        // 4. 正北配色为不透明鲜红（ImGui ABGR）。
        var nCol = MechanicsRadarOverlayRenderer.CardinalNorthCol;
        var r = nCol & 0xFFu;
        var g = (nCol >> 8) & 0xFFu;
        var b = (nCol >> 16) & 0xFFu;
        var a = (nCol >> 24) & 0xFFu;
        Assert.Equal(255u, a);
        Assert.Equal(255u, r);
        Assert.True(g < 80u && b < 80u, $"Expected vivid red for north label, got RGBA=({r},{g},{b},{a}).");
    }

    private static void AssertArenaContainedInCanvas(in ArenaBounds arena, in RadarCanvasTransform transform, float minPadPx)
    {
        var minX = transform.CanvasMin.X + minPadPx;
        var maxX = transform.CanvasMax.X - minPadPx;
        var minY = transform.CanvasMin.Y + minPadPx;
        var maxY = transform.CanvasMax.Y - minPadPx;

        switch (arena.Kind)
        {
            case ArenaBoundsKind.Circle:
                for (var s = 0; s < 16; s++)
                {
                    var (sin, cos) = MathF.SinCos(MathF.Tau * s / 16f);
                    var pt = transform.WorldToScreen(arena.Center + new Vector2(cos * arena.Param1, sin * arena.Param1));
                    Assert.InRange(pt.X, minX, maxX);
                    Assert.InRange(pt.Y, minY, maxY);
                }
                break;
            case ArenaBoundsKind.Rect:
                arena.GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                foreach (var c in new[] { v0, v1, v2, v3 })
                {
                    var pt = transform.WorldToScreen(c);
                    Assert.InRange(pt.X, minX, maxX);
                    Assert.InRange(pt.Y, minY, maxY);
                }
                break;
            case ArenaBoundsKind.ConvexPolygon:
                foreach (var v in arena.Vertices)
                {
                    var pt = transform.WorldToScreen(v);
                    Assert.InRange(pt.X, minX, maxX);
                    Assert.InRange(pt.Y, minY, maxY);
                }
                break;
            case ArenaBoundsKind.Composite:
                var outer = arena.Holes[0];
                AssertArenaContainedInCanvas(in outer, in transform, minPadPx);
                break;
            case ArenaBoundsKind.ComplexPolygon when arena.ComplexPolygon is { } complex:
                for (var i = 0; i < complex.PartCount; i++)
                {
                    var ring = complex.GetPartVertices(i, out var isHole);
                    if (isHole)
                        continue;
                    foreach (var v in ring)
                    {
                        var pt = transform.WorldToScreen(v);
                        Assert.InRange(pt.X, minX, maxX);
                        Assert.InRange(pt.Y, minY, maxY);
                    }
                }
                break;
        }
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

    [Theory]
    [InlineData(RadarOrientationMode.NorthUp, 90f, 0f)]
    [InlineData(RadarOrientationMode.CameraUp, 0f, -90f)]
    public void FieldWaymarksUseWorldXZAndRotateWithTheRadar(RadarOrientationMode orientation, float dx, float dy)
    {
        var transform = RadarCanvasTransform.FitBounds(
            new Vector2(40f, 20f), new Vector2(216f), new Vector2(100f), 20f, orientation,
            cameraAzimuthRadians: MathF.PI * 0.5f, zoom: 1.5f, dpiScale: 1.5f, paddingLogical: 8f);
        var marks = default(FieldWaymarkSnapshot).With(FieldWaymarkSlot.Four, new Vector3(108f, -30f, 100f));
        Assert.True(MechanicsRadarOverlayRenderer.TryProjectFieldWaymark(in transform, in marks, (int)FieldWaymarkSlot.Four, out var point));
        AssertVectorNear(transform.CanvasCenter + new Vector2(dx, dy), point, Eps);
    }

    [Fact]
    public void FieldWaymarksRejectInactiveInvalidAndOffscreenPositionsButAllowWorldOrigin()
    {
        var transform = RadarCanvasTransform.FitBounds(Vector2.Zero, new Vector2(200f), Vector2.Zero, 20f);
        var marks = default(FieldWaymarkSnapshot)
            .With(FieldWaymarkSlot.A, Vector3.Zero)
            .With(FieldWaymarkSlot.B, new Vector3(float.NaN, 0f, 0f))
            .With(FieldWaymarkSlot.C, new Vector3(0f, float.PositiveInfinity, 0f))
            .With(FieldWaymarkSlot.D, new Vector3(0f, 0f, float.NaN))
            .With(FieldWaymarkSlot.One, new Vector3(0f, 0f, -50f));
        Assert.True(MechanicsRadarOverlayRenderer.TryProjectFieldWaymark(in transform, in marks, 0, out var origin));
        Assert.Equal(transform.CanvasCenter, origin);
        for (var slot = 1; slot < FieldWaymarkSnapshot.MaxSlots; slot++)
            Assert.False(MechanicsRadarOverlayRenderer.TryProjectFieldWaymark(in transform, in marks, slot, out _));
    }

    [Fact]
    public void RadarUiSettingsDefaultsKeepOptionalOverlayTogglesOff()
    {
        var settings = new RadarUiSettings();
        Assert.False(settings.Enabled);
        Assert.False(settings.LockPosition);
        Assert.Equal(OverlayVisibilityMode.Always, settings.Visibility);
        Assert.False(settings.TransparentBackground);
        Assert.True(settings.ShowBossHitboxRings);
        Assert.True(settings.ShowFieldWaymarks);

        // 旧配置若开启过 ClickThrough，反序列化后自动迁移为 LockPosition。
        var migrated = System.Text.Json.JsonSerializer.Deserialize<RadarUiSettings>("{\"ClickThrough\":true}")!;
        Assert.True(migrated.LockPosition);
    }

    [Theory]
    [InlineData(false, OverlayVisibilityMode.Always, true, false, false, false)]
    [InlineData(false, OverlayVisibilityMode.CombatOnly, false, false, true, false)]
    [InlineData(true, OverlayVisibilityMode.Always, false, false, false, true)]
    [InlineData(true, OverlayVisibilityMode.CombatOnly, false, false, false, false)]
    [InlineData(true, OverlayVisibilityMode.CombatOnly, true, false, false, true)]
    [InlineData(true, OverlayVisibilityMode.CombatOnly, false, false, true, true)]
    [InlineData(true, OverlayVisibilityMode.DutyOnly, false, true, false, true)]
    [InlineData(true, OverlayVisibilityMode.DutyOnly, true, false, false, false)]
    [InlineData(true, OverlayVisibilityMode.CombatOrDuty, false, true, false, true)]
    [InlineData(true, OverlayVisibilityMode.CombatOrDuty, true, false, false, true)]
    [InlineData(true, OverlayVisibilityMode.CombatOrDuty, false, false, false, false)]
    public void ShouldRenderRadarHonorsVisibilityCombatDutyAndHudEditMode(
        bool isRadarVisible,
        OverlayVisibilityMode visibility,
        bool inCombat,
        bool inDuty,
        bool hudEditing,
        bool expected)
    {
        Assert.Equal(
            expected,
            MechanicsRadarOverlayRenderer.ShouldRenderRadar(isRadarVisible, visibility, inCombat, inDuty, hudEditing));
    }

    [Fact]
    public void ComputeWindowSizeAlwaysProducesSquareAndScalesWithZoomAndDpi()
    {
        var defaultSize = MechanicsRadarOverlayRenderer.ComputeDefaultWindowSize(1f);
        Assert.Equal(defaultSize.X, defaultSize.Y);
        Assert.Equal(280f, defaultSize.X);

        Assert.Equal(RadarUiSettings.MinZoomScale, RadarUiSettings.NormalizeZoomScale(0.1f), Eps);
        Assert.Equal(RadarUiSettings.MaxZoomScale, RadarUiSettings.NormalizeZoomScale(9.0f), Eps);
        Assert.Equal(RadarUiSettings.DefaultZoomScale, RadarUiSettings.NormalizeZoomScale(float.NaN), Eps);

        foreach (var dpi in new[] { 1.0f, 1.25f, 1.5f })
        {
            var prevSide = 0f;
            foreach (var zoom in new[] { 0.5f, 1.0f, 1.5f, 3.0f })
            {
                var size = MechanicsRadarOverlayRenderer.ComputeWindowSize(zoom, dpi);
                Assert.Equal(size.X, size.Y);
                Assert.True(size.X > prevSide, $"Expected size to grow with zoom {zoom} at dpi {dpi}.");
                prevSide = size.X;
            }

            Assert.Equal(
                MechanicsRadarOverlayRenderer.ComputeWindowSize(RadarUiSettings.MinZoomScale, dpi),
                MechanicsRadarOverlayRenderer.ComputeWindowSize(0.1f, dpi));
            Assert.Equal(
                MechanicsRadarOverlayRenderer.ComputeWindowSize(RadarUiSettings.MaxZoomScale, dpi),
                MechanicsRadarOverlayRenderer.ComputeWindowSize(9.0f, dpi));
            Assert.Equal(
                MechanicsRadarOverlayRenderer.ComputeWindowSize(RadarUiSettings.DefaultZoomScale, dpi),
                MechanicsRadarOverlayRenderer.ComputeWindowSize(float.NaN, dpi));
        }
    }

    [Fact]
    public void ComputeRadarWindowFlagsAppliesLockPositionAndTransparencyUnlessHudEditing()
    {
        var baseFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: false,
            transparentBackground: false,
            hudEditing: false);
        Assert.True((baseFlags & ImGuiWindowFlags.NoCollapse) != 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoTitleBar) != 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoMove) == 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoBackground) == 0);

        var lockedOnlyFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: true,
            transparentBackground: false,
            hudEditing: false);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoInputs) != 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoBackground) == 0);

        var lockedBtnPassFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: true,
            transparentBackground: false,
            hudEditing: false,
            allowButtonPassThrough: true);
        Assert.True((lockedBtnPassFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((lockedBtnPassFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((lockedBtnPassFlags & ImGuiWindowFlags.NoResize) != 0);

        var lockedTransparentFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: true,
            transparentBackground: true,
            hudEditing: false);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoInputs) != 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoBackground) != 0);

        var transparentFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: false,
            transparentBackground: true,
            hudEditing: false);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoBackground) != 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoTitleBar) != 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoMove) == 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoResize) != 0);

        var hudEditLockedFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            lockPosition: true,
            transparentBackground: true,
            hudEditing: true);
        Assert.Equal(baseFlags, hudEditLockedFlags);
    }

    [Theory]
    [InlineData(false, false, false, true, false)]
    [InlineData(false, true, false, true, true)]
    [InlineData(true, false, false, false, false)]
    [InlineData(true, true, false, false, false)]
    [InlineData(true, true, true, true, false)]
    public void RadarInteractionGuardsHonorLockPositionAndHudEditing(
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing,
        bool expectedCanMove,
        bool expectedTransparentCanvasDrag)
    {
        Assert.Equal(
            expectedCanMove,
            MechanicsRadarOverlayRenderer.CanMoveRadar(lockPosition, hudEditing));
        Assert.Equal(
            expectedTransparentCanvasDrag,
            MechanicsRadarOverlayRenderer.ShouldEnableTransparentCanvasDrag(
                lockPosition,
                transparentBackground,
                hudEditing));
    }

    [Fact]
    public void ButtonPassThroughArmIgnoresExternalCameraDragAndTracksClickLifecycle()
    {
        var min = new Vector2(100f, 50f);
        var max = new Vector2(122f, 72f);
        Assert.True(MechanicsRadarOverlayRenderer.IsPointInRect(new Vector2(100f, 50f), min, max));
        Assert.True(MechanicsRadarOverlayRenderer.IsPointInRect(new Vector2(122f, 72f), min, max));
        Assert.True(MechanicsRadarOverlayRenderer.IsPointInRect(new Vector2(110f, 60f), min, max));
        Assert.False(MechanicsRadarOverlayRenderer.IsPointInRect(new Vector2(99.9f, 60f), min, max));
        Assert.False(MechanicsRadarOverlayRenderer.IsPointInRect(new Vector2(float.NaN, 60f), min, max));

        // 1. 空手悬停进入按钮 → 放行点击。
        Assert.True(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: false, hoveringButton: true, anyMouseDown: false, leftMouseDown: false));

        // 2. 游戏内按住鼠标拖拽视角扫过按钮 → 不截获焦点。
        Assert.False(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: false, hoveringButton: true, anyMouseDown: true, leftMouseDown: false));
        Assert.False(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: false, hoveringButton: true, anyMouseDown: true, leftMouseDown: true));

        // 3. 未悬停且未就绪 → 保持穿透。
        Assert.False(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: false, hoveringButton: false, anyMouseDown: false, leftMouseDown: false));

        // 4. 已就绪期间按下左键 → 维持放行；稍微滑出按钮但未松手 → 仍维持放行以完成点击。
        Assert.True(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: true, hoveringButton: true, anyMouseDown: true, leftMouseDown: true));
        Assert.True(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: true, hoveringButton: false, anyMouseDown: true, leftMouseDown: true));

        // 5. 松开左键且光标离开按钮 → 立即恢复画布穿透。
        Assert.False(MechanicsRadarOverlayRenderer.UpdateButtonPassThroughArm(
            currentlyArmed: true, hoveringButton: false, anyMouseDown: false, leftMouseDown: false));
    }

    [Fact]
    public void ToggleAutoMoveHandlesStandaloneAndActiveModes()
    {
        var settings = new MechanicsSettings { Enabled = false, ControlMovement = false };
        Assert.False(MechanicsRadarOverlayRenderer.IsAutoMoveActive(settings));

        // 独立开启雷达但主开关关闭时，点击开启自动移动应同时开启 Enabled 与 ControlMovement。
        Assert.True(MechanicsRadarOverlayRenderer.ToggleAutoMove(settings));
        Assert.True(settings.Enabled);
        Assert.True(settings.ControlMovement);
        Assert.True(MechanicsRadarOverlayRenderer.IsAutoMoveActive(settings));

        // 暂停自动移动仅关闭 ControlMovement，保留 Enabled（切回纯视觉辅助）。
        Assert.False(MechanicsRadarOverlayRenderer.ToggleAutoMove(settings));
        Assert.True(settings.Enabled);
        Assert.False(settings.ControlMovement);
        Assert.False(MechanicsRadarOverlayRenderer.IsAutoMoveActive(settings));

        // 再次点击恢复自动移动。
        Assert.True(MechanicsRadarOverlayRenderer.ToggleAutoMove(settings));
        Assert.True(settings.Enabled);
        Assert.True(settings.ControlMovement);
        Assert.True(MechanicsRadarOverlayRenderer.IsAutoMoveActive(settings));
    }

    [Fact]
    public void RadarEntityFilterSkipsUntargetableHelpersAndMapsPartyMembersCorrectly()
    {
        const ulong selfId = 100UL;
        var pos = new Vector3(123f, 0f, 80f);

        // 不可选中高血量友好辅助 NPC（如副本预埋机制塔）不得混入雷达实体。
        var helperTower = new EntitySnapshot(
            ObjectId: 201UL,
            DataId: 16154u,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: pos,
            HitboxRadiusYalms: 1.0f,
            FacingRadians: 0.5f,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 6_920_000u,
            MaxHp: 6_920_000u,
            CurrentMp: 0u,
            MaxMp: 0u,
            CurrentTargetObjectId: null)
        {
            IsBoss = true
        };
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in helperTower, selfId, out _));

        // 不可选中敌对首领与已死亡首领同样跳过。
        var untargetableBoss = helperTower with { ObjectId = 202UL, Category = CombatEntityCategory.Hostile, IsHostile = true, IsTargetable = false };
        var deadBoss = helperTower with { ObjectId = 203UL, Category = CombatEntityCategory.Hostile, IsHostile = true, IsTargetable = true, IsDead = true };
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in untargetableBoss, selfId, out _));
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in deadBoss, selfId, out _));

        // 非小队友好单位不得误标为队友绿点。
        var friendlyNpc = helperTower with { ObjectId = 204UL, IsTargetable = true, IsBoss = false };
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in friendlyNpc, selfId, out _));

        // 存活小队成员映射为 IsParty 且非首领。
        var partyMember = friendlyNpc with { ObjectId = 205UL, Category = CombatEntityCategory.PartyMember, HitboxRadiusYalms = 0.5f, FacingRadians = 1.25f };
        Assert.True(TacticalPlannerRuntime.TryBuildRadarEntity(in partyMember, selfId, out var partyItem));
        Assert.True(partyItem.IsParty);
        Assert.False(partyItem.IsBoss);
        Assert.False(partyItem.IsSelf);
        AssertVectorNear(new Vector2(123f, 80f), partyItem.PositionXZ, Eps);
        Assert.Equal(1.25f, partyItem.FacingRad, Eps);
        Assert.Equal(0.5f, partyItem.HitboxRadius, Eps);

        // 存活可选中敌对首领映射为 IsBoss 且非队友。
        var realBoss = helperTower with { ObjectId = 206UL, DataId = 16153u, Category = CombatEntityCategory.Hostile, IsHostile = true, IsTargetable = true, HitboxRadiusYalms = 6.0f };
        Assert.True(TacticalPlannerRuntime.TryBuildRadarEntity(in realBoss, selfId, out var bossItem));
        Assert.True(bossItem.IsBoss);
        Assert.False(bossItem.IsParty);
        Assert.False(bossItem.IsSelf);
        Assert.Equal(6.0f, bossItem.HitboxRadius, Eps);

        // 自身与已死亡队友跳过。
        var selfDup = partyMember with { ObjectId = selfId };
        var deadParty = partyMember with { ObjectId = 207UL, IsDead = true };
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in selfDup, selfId, out _));
        Assert.False(TacticalPlannerRuntime.TryBuildRadarEntity(in deadParty, selfId, out _));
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
