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
        AssertVectorNear(forward, Vector2.Normalize(tail - center), Eps);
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
    public void RadarUiSettingsDefaultsKeepRangeRingsAndIssue247TogglesOff()
    {
        var settings = new RadarUiSettings();
        Assert.False(settings.Enabled);
        Assert.False(settings.ShowRangeRings);
        Assert.False(settings.ClickThrough);
        Assert.False(settings.LockPosition);
        Assert.Equal(OverlayVisibilityMode.Always, settings.Visibility);
        Assert.False(settings.TransparentBackground);
        Assert.True(settings.ShowBossHitboxRings);
        Assert.True(settings.ShowFieldWaymarks);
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
    public void ComputeRadarWindowFlagsAppliesClickThroughLockPositionAndTransparencyUnlessHudEditing()
    {
        var baseFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: false,
            lockPosition: false,
            transparentBackground: false,
            hudEditing: false);
        Assert.True((baseFlags & ImGuiWindowFlags.NoCollapse) != 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoTitleBar) != 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoMove) == 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoResize) == 0);
        Assert.True((baseFlags & ImGuiWindowFlags.NoBackground) == 0);

        var lockedOnlyFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: false,
            lockPosition: true,
            transparentBackground: false,
            hudEditing: false);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((lockedOnlyFlags & ImGuiWindowFlags.NoBackground) == 0);

        var lockedTransparentFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: false,
            lockPosition: true,
            transparentBackground: true,
            hudEditing: false);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((lockedTransparentFlags & ImGuiWindowFlags.NoBackground) != 0);

        var clickThroughFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: true,
            lockPosition: false,
            transparentBackground: false,
            hudEditing: false);
        Assert.True((clickThroughFlags & ImGuiWindowFlags.NoInputs) != 0);
        Assert.True((clickThroughFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((clickThroughFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((clickThroughFlags & ImGuiWindowFlags.NoBackground) == 0);

        var transparentFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: false,
            lockPosition: false,
            transparentBackground: true,
            hudEditing: false);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoBackground) != 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoTitleBar) != 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoInputs) == 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoMove) == 0);
        Assert.True((transparentFlags & ImGuiWindowFlags.NoResize) == 0);

        var allFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: true,
            lockPosition: true,
            transparentBackground: true,
            hudEditing: false);
        Assert.True((allFlags & ImGuiWindowFlags.NoInputs) != 0);
        Assert.True((allFlags & ImGuiWindowFlags.NoMove) != 0);
        Assert.True((allFlags & ImGuiWindowFlags.NoResize) != 0);
        Assert.True((allFlags & ImGuiWindowFlags.NoBackground) != 0);
        Assert.True((allFlags & ImGuiWindowFlags.NoTitleBar) != 0);

        var hudEditAllFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: true,
            lockPosition: true,
            transparentBackground: true,
            hudEditing: true);
        Assert.Equal(baseFlags, hudEditAllFlags);

        var hudEditLockedFlags = MechanicsRadarOverlayRenderer.ComputeRadarWindowFlags(
            clickThrough: false,
            lockPosition: true,
            transparentBackground: true,
            hudEditing: true);
        Assert.Equal(baseFlags, hudEditLockedFlags);
    }

    [Theory]
    [InlineData(false, false, false, false, true, true, false)]
    [InlineData(false, false, true, false, true, true, true)]
    [InlineData(false, true, false, false, true, false, false)]
    [InlineData(false, true, true, false, true, false, false)]
    [InlineData(true, false, false, false, false, false, false)]
    [InlineData(true, false, true, false, false, false, false)]
    [InlineData(true, true, true, false, false, false, false)]
    [InlineData(false, true, true, true, true, true, false)]
    [InlineData(true, true, true, true, true, true, false)]
    public void RadarInteractionGuardsDistinguishLockPositionFromClickThrough(
        bool clickThrough,
        bool lockPosition,
        bool transparentBackground,
        bool hudEditing,
        bool expectedCanClickButtons,
        bool expectedCanMoveOrResize,
        bool expectedTransparentCanvasDrag)
    {
        Assert.Equal(
            expectedCanClickButtons,
            MechanicsRadarOverlayRenderer.CanClickRadarHeaderButtons(clickThrough, hudEditing));
        Assert.Equal(
            expectedCanMoveOrResize,
            MechanicsRadarOverlayRenderer.CanMoveOrResizeRadar(clickThrough, lockPosition, hudEditing));
        Assert.Equal(
            expectedTransparentCanvasDrag,
            MechanicsRadarOverlayRenderer.ShouldEnableTransparentCanvasDrag(
                clickThrough,
                lockPosition,
                transparentBackground,
                hudEditing));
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
