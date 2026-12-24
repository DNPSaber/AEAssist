using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>验证 <see cref="WorldDraw3D"/> 的纯数学颜色打包、7 档紧迫度视觉、3D 人字纹几何、世界虚线与近平面裁剪行为。</summary>
public sealed class WorldDraw3DMathTests
{
    [Fact]
    public void PackColorProducesImGuiAbgrOrderAndClampsInvalidInputs()
    {
        var packed = WorldDraw3D.PackColor(new Vector4(1f, 0.5f, 0f, 0.75f));

        Assert.Equal(255u, packed & 0xFFu);
        Assert.Equal(128u, (packed >> 8) & 0xFFu);
        Assert.Equal(0u, (packed >> 16) & 0xFFu);
        Assert.Equal(191u, (packed >> 24) & 0xFFu);

        var clamped = WorldDraw3D.PackColor(new Vector4(float.NaN, -1f, 2f, float.PositiveInfinity));
        Assert.Equal(0u, clamped & 0xFFu);
        Assert.Equal(0u, (clamped >> 8) & 0xFFu);
        Assert.Equal(255u, (clamped >> 16) & 0xFFu);
        Assert.Equal(0u, (clamped >> 24) & 0xFFu);
    }

    [Fact]
    public void ComputeOutlineColorScalesAlphaWithForegroundAndUsesCharcoalBase()
    {
        var opaqueFg = WorldDraw3D.PackColor(UiColors.Success);
        var halfFg = WorldDraw3D.PackColor(UiColors.Success with { W = 0.5f });
        var invisibleFg = WorldDraw3D.PackColor(UiColors.Success with { W = 0f });

        var outlineOpaque = WorldDraw3D.ComputeOutlineColor(opaqueFg);
        var outlineHalf = WorldDraw3D.ComputeOutlineColor(halfFg);
        var outlineZero = WorldDraw3D.ComputeOutlineColor(invisibleFg);

        Assert.Equal(0u, outlineZero);
        Assert.Equal((uint)MathF.Round(UiColors.IslandSurface.X * 255f), outlineOpaque & 0xFFu);
        Assert.Equal((uint)MathF.Round(UiColors.IslandSurface.Y * 255f), (outlineOpaque >> 8) & 0xFFu);
        Assert.Equal((uint)MathF.Round(UiColors.IslandSurface.Z * 255f), (outlineOpaque >> 16) & 0xFFu);

        var opaqueAlpha = (outlineOpaque >> 24) & 0xFFu;
        var halfAlpha = (outlineHalf >> 24) & 0xFFu;
        Assert.InRange(opaqueAlpha, 175u, 190u);
        Assert.True(halfAlpha < opaqueAlpha && halfAlpha >= 85u);
    }

    [Fact]
    public void ComputeUrgencyVisualCoversAllSevenTiersWithNonGlaringColorsAndSmoothBreathing()
    {
        // 0 = None
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyNone, 0.5f, 1.0f, out var noneCol, out var nonePulse, out var noneWidth);
        Assert.Equal(0u, noneCol);
        Assert.Equal(0f, nonePulse);
        Assert.Equal(1f, noneWidth);

        // 1 = PreviewHold: 稳定低透明预告，不随时间闪烁
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyPreviewHold, 0.8f, 0.0f, out var prevCol0, out var prevPulse0, out var prevW);
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyPreviewHold, 0.8f, 0.2f, out var prevCol1, out var prevPulse1, out _);
        Assert.Equal(prevCol0, prevCol1);
        Assert.Equal(0f, prevPulse0);
        Assert.Equal(0f, prevPulse1);
        Assert.True(prevW < 1f);
        Assert.InRange((prevCol0 >> 24) & 0xFFu, 110u, 150u);

        // 2 = Comfortable: 翡翠绿基调，无脉动
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyComfortable, 0f, 1.0f, out var comfCol, out var comfPulse, out var comfW);
        Assert.Equal(0f, comfPulse);
        Assert.Equal(1f, comfW);
        Assert.True(((comfCol >> 8) & 0xFFu) > (comfCol & 0xFFu)); // G > R

        // 3 = Tightening: 琥珀过渡到柔和珊瑚红，无脉动且非纯刺眼红 (#FF0000)
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyTightening, 0f, 1.0f, out var tightLow, out var tightPulse, out _);
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyTightening, 1f, 1.0f, out var tightHigh, out _, out _);
        Assert.Equal(0f, tightPulse);
        Assert.NotEqual(tightLow, tightHigh);
        Assert.True(((tightHigh >> 16) & 0xFFu) >= 90u); // 保留蓝通道形成柔和珊瑚色

        // 4 = Critical & 5 = SprintRequired: 平滑呼吸脉动，永不归零硬闪
        var minCritAlpha = 255u;
        var maxCritAlpha = 0u;
        var minSprintAlpha = 255u;
        var maxSprintAlpha = 0u;
        for (var i = 0; i < 40; i++)
        {
            var now = i * 0.025f;
            WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyCritical, 0.9f, now, out var critCol, out var critPulse, out var critW);
            var critAlpha = (critCol >> 24) & 0xFFu;
            minCritAlpha = Math.Min(minCritAlpha, critAlpha);
            maxCritAlpha = Math.Max(maxCritAlpha, critAlpha);
            Assert.InRange(critPulse, 0f, 1f);
            Assert.True(critW >= 1.05f);
            Assert.True(((critCol >> 16) & 0xFFu) >= 100u); // 柔和珊瑚玫红，非纯红

            WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencySprintRequired, 1.0f, now, out var sprintCol, out var sprintPulse, out var sprintW);
            var sprintAlpha = (sprintCol >> 24) & 0xFFu;
            minSprintAlpha = Math.Min(minSprintAlpha, sprintAlpha);
            maxSprintAlpha = Math.Max(maxSprintAlpha, sprintAlpha);
            Assert.InRange(sprintPulse, 0f, 1f);
            Assert.True(sprintW >= 1.12f);
        }

        Assert.True(minCritAlpha >= 140u, $"Critical alpha dropped too low ({minCritAlpha}), causing hard blink.");
        Assert.True(maxCritAlpha - minCritAlpha >= 70u, "Critical breathing pulse range too narrow.");
        Assert.True(minSprintAlpha >= 135u, $"Sprint alpha dropped too low ({minSprintAlpha}), causing hard blink.");
        Assert.True(maxSprintAlpha - minSprintAlpha >= 80u, "Sprint breathing pulse range too narrow.");

        // 6 = Unavoidable 与非有限输入安全处理
        WorldDraw3D.ComputeUrgencyVisual(WorldDraw3D.UrgencyUnavoidable, float.NaN, float.PositiveInfinity, out var unavCol, out var unavPulse, out var unavW);
        Assert.NotEqual(0u, unavCol);
        Assert.True(float.IsFinite(unavPulse) && float.IsFinite(unavW));
    }

    [Fact]
    public void ComputeChevronGeometryAlignsWithPushAndPullDirectionsWithinBounds()
    {
        var start = new Vector2(2f, -3f);
        var end = new Vector2(12f, -3f); // 正东 10y 击退
        var count = WorldDraw3D.ComputeChevronLayout(start, end, spacingYalms: 1.1f, maxChevrons: 24, out var dir, out var right, out var totalLen, out var step);

        Assert.Equal(10f, totalLen, precision: 3);
        Assert.Equal(9, count);
        Assert.Equal(new Vector2(1f, 0f), dir);

        const float groundY = 4.5f;
        for (var i = 0; i < count; i++)
        {
            WorldDraw3D.ComputeChevronGeometry(
                start, dir, right, groundY, i, count, step,
                halfWidthYalms: 0.55f, chevronLengthYalms: 0.45f, nowSec: 0.25f, waveHz: 2.5f,
                out var left, out var tip, out var rightPt, out var wave);

            Assert.Equal(groundY + WorldDraw3D.GroundLiftY, left.Y, precision: 4);
            Assert.Equal(groundY + WorldDraw3D.GroundLiftY, tip.Y, precision: 4);
            Assert.Equal(groundY + WorldDraw3D.GroundLiftY, rightPt.Y, precision: 4);

            // 尖端严格在基边前方，且不越出 [start.X, end.X]。
            Assert.True(tip.X > left.X && tip.X > rightPt.X);
            Assert.InRange(tip.X, start.X, end.X);
            Assert.InRange(left.X, start.X, end.X);

            // 左右翼严格对称于中轴线 Z = -3。
            Assert.Equal(left.X, rightPt.X, precision: 4);
            Assert.Equal(start.Y, (left.Z + rightPt.Z) * 0.5f, precision: 4);
            Assert.Equal(1.10f, MathF.Abs(rightPt.Z - left.Z), precision: 3);
            Assert.InRange(wave, 0f, 1f);
        }

        // 反向拉拽（end -> start）：尖端指向 -X 方向。
        var pullCount = WorldDraw3D.ComputeChevronLayout(end, start, spacingYalms: 1.1f, maxChevrons: 24, out var pullDir, out var pullRight, out _, out var pullStep);
        Assert.Equal(count, pullCount);
        WorldDraw3D.ComputeChevronGeometry(
            end, pullDir, pullRight, groundY, 0, pullCount, pullStep,
            0.55f, 0.45f, 0f, 2.5f,
            out var pLeft, out var pTip, out var pRight, out _);
        Assert.True(pTip.X < pLeft.X && pTip.X < pRight.X);
    }

    [Fact]
    public void ComputeChevronWaveTravelsForwardFromStartToEnd()
    {
        var start = Vector2.Zero;
        var end = new Vector2(0f, 12f);
        var count = WorldDraw3D.ComputeChevronLayout(start, end, spacingYalms: 1.0f, maxChevrons: 24, out var dir, out var right, out _, out var step);
        Assert.Equal(12, count);

        int PeakIndexAt(float t)
        {
            var bestIdx = 0;
            var bestVal = -1f;
            for (var i = 0; i < count; i++)
            {
                WorldDraw3D.ComputeChevronGeometry(start, dir, right, 0f, i, count, step, 0.5f, 0.4f, t, waveHz: 2.0f, out _, out _, out _, out var wave);
                if (wave > bestVal)
                {
                    bestVal = wave;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        var peakEarly = PeakIndexAt(0.05f);
        var peakLater = PeakIndexAt(0.20f);
        Assert.True(peakLater > peakEarly, $"Expected wave peak to advance forward, got {peakEarly} -> {peakLater}.");
    }

    [Fact]
    public void ComputeChevronLayoutHandlesShortDegenerateAndCappedChains()
    {
        Assert.Equal(0, WorldDraw3D.ComputeChevronLayout(Vector2.Zero, new Vector2(0.05f, 0f), 1.1f, 24, out _, out _, out _, out _));
        Assert.Equal(0, WorldDraw3D.ComputeChevronLayout(new Vector2(float.NaN, 0f), Vector2.One, 1.1f, 24, out _, out _, out _, out _));

        // 短于单步距但大于阈值时仍保留 1 枚居中箭头。
        Assert.Equal(1, WorldDraw3D.ComputeChevronLayout(Vector2.Zero, new Vector2(0.6f, 0f), 1.1f, 24, out _, out _, out _, out _));

        // 超长击退钳制到 maxChevrons 上限。
        Assert.Equal(24, WorldDraw3D.ComputeChevronLayout(Vector2.Zero, new Vector2(100f, 0f), 1.1f, 32, out _, out _, out _, out _));
    }

    [Fact]
    public void ComputeDashedSubdivisionsPreservesUniformWorldSpacingAndCapsLongSegments()
    {
        var shortCount = WorldDraw3D.ComputeDashedSubdivisions(Vector3.Zero, new Vector3(3.6f, 0f, 0f), 0.7f, 0.5f, out var ratio);
        Assert.Equal(3, shortCount);
        Assert.InRange(ratio, 0.55f, 0.62f);

        var longCount = WorldDraw3D.ComputeDashedSubdivisions(Vector3.Zero, new Vector3(120f, 0f, 0f), 0.7f, 0.5f, out _);
        Assert.Equal(WorldDraw3D.MaxDashedSubdivisions, longCount);

        Assert.Equal(0, WorldDraw3D.ComputeDashedSubdivisions(Vector3.Zero, new Vector3(0.01f, 0f, 0f), 0.7f, 0.5f, out _));
    }

    [Fact]
    public void WorldProjectionClipsGroundSegmentCrossingBehindCameraNearPlane()
    {
        // 相机位于 (0, 5, -10) 看向 +Z 原点，视口 1920x1080。
        var view = Matrix4x4.CreateLookAt(new Vector3(0f, 5f, -10f), new Vector3(0f, 0f, 0f), Vector3.UnitY);
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3f, 16f / 9f, 0.1f, 200f);
        var wp = new WorldProjection(view * proj, new Vector2(1920f, 1080f));

        var behindCamera = new Vector3(0f, 0f, -20f);
        var inFront = new Vector3(0f, 0f, 5f);

        // 单点投影对相机后方端点失败，但 TryProjectSegment 会沿近平面裁剪并保留可见部分。
        Assert.False(wp.TryProject(behindCamera, out _));
        Assert.True(wp.TryProjectSegment(behindCamera, inFront, out var sa, out var sb, out var clippedStart, out var clippedEnd));
        Assert.True(clippedStart);
        Assert.False(clippedEnd);
        Assert.True(float.IsFinite(sa.X) && float.IsFinite(sa.Y) && float.IsFinite(sb.X) && float.IsFinite(sb.Y));
    }

    [Fact]
    public void FormatCountdownSecondsFormatsZeroAllocAndRejectsInvalidValues()
    {
        Span<char> buf = stackalloc char[16];

        var len1 = WorldDraw3D.FormatCountdownSeconds(1.44f, buf);
        Assert.Equal("1.4s", buf[..len1].ToString());

        var len2 = WorldDraw3D.FormatCountdownSeconds(0f, buf);
        Assert.Equal("0.0s", buf[..len2].ToString());

        var len3 = WorldDraw3D.FormatCountdownSeconds(150f, buf);
        Assert.Equal("99.9s", buf[..len3].ToString());

        Assert.Equal(0, WorldDraw3D.FormatCountdownSeconds(-0.1f, buf));
        Assert.Equal(0, WorldDraw3D.FormatCountdownSeconds(float.NaN, buf));
        Assert.Equal(0, WorldDraw3D.FormatCountdownSeconds(float.PositiveInfinity, buf));
        Assert.Equal(0, WorldDraw3D.FormatCountdownSeconds(1.2f, buf[..3]));
    }

    [Fact]
    public void ComputeDefaultArcApexLiftYScalesWithHorizontalDistanceAndClampsBounds()
    {
        // 短距水平 4y -> 4 * 0.28 = 1.12，钳制到下限 2.5。
        Assert.Equal(2.5f, WorldDraw3D.ComputeDefaultArcApexLiftY(new Vector3(0f, 0f, 0f), new Vector3(4f, 10f, 0f)), precision: 4);

        // 中距水平 15y（Y 轴差不干扰水平距离计算）-> 15 * 0.28 = 4.2。
        Assert.Equal(4.2f, WorldDraw3D.ComputeDefaultArcApexLiftY(new Vector3(0f, -2f, 0f), new Vector3(9f, 6f, 12f)), precision: 4);

        // 远距水平 40y -> 40 * 0.28 = 11.2，钳制到上限 7.5。
        Assert.Equal(7.5f, WorldDraw3D.ComputeDefaultArcApexLiftY(new Vector3(0f, 0f, 0f), new Vector3(40f, 0f, 0f)), precision: 4);

        // 非有限坐标回退下限 2.5。
        Assert.Equal(2.5f, WorldDraw3D.ComputeDefaultArcApexLiftY(new Vector3(float.NaN, 0f, 0f), Vector3.Zero), precision: 4);
    }

    [Fact]
    public void ComputeParabolicArcPointHitsStartApexAndEndWithElevationDelta()
    {
        var start = new Vector3(-5f, 1.0f, 2f);
        var end = new Vector3(15f, 5.0f, 2f);
        const float apex = 4.5f;

        var pStart = WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 0f);
        var pMid = WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 0.5f);
        var pEnd = WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 1f);

        Assert.Equal(start.X, pStart.X, precision: 4);
        Assert.Equal(start.Y, pStart.Y, precision: 4);
        Assert.Equal(start.Z, pStart.Z, precision: 4);

        // 中点 u=0.5：线性中点 Y=3.0，叠加 4*0.5*0.5*4.5 = 4.5 -> 7.5。
        Assert.Equal(5f, pMid.X, precision: 4);
        Assert.Equal(7.5f, pMid.Y, precision: 4);
        Assert.Equal(2f, pMid.Z, precision: 4);

        Assert.Equal(end.X, pEnd.X, precision: 4);
        Assert.Equal(end.Y, pEnd.Y, precision: 4);
        Assert.Equal(end.Z, pEnd.Z, precision: 4);

        // 对称采样验证：u=0.25 与 u=0.75 拥有相同的垂直拱起增量 0.75 * apex。
        var pQuarter = WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 0.25f);
        var pThreeQuarter = WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 0.75f);
        Assert.Equal(2.0f + (0.75f * apex), pQuarter.Y, precision: 4);
        Assert.Equal(4.0f + (0.75f * apex), pThreeQuarter.Y, precision: 4);

        // 越界与非有限参数安全钳制。
        Assert.Equal(start, WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, -0.5f));
        Assert.Equal(end, WorldDraw3D.ComputeParabolicArcPoint(start, end, apex, 1.5f));
        Assert.Equal(start, WorldDraw3D.ComputeParabolicArcPoint(start, end, float.NaN, float.NaN));
    }

    [Fact]
    public void ExtractCameraRightXZAlignsWithViewportHorizontalAxisAcrossCameraYaws()
    {
        var proj = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 3f, 16f / 9f, 0.1f, 200f);

        // 相机看 +Z：世界右向应为 -X。
        var viewPlusZ = Matrix4x4.CreateLookAt(new Vector3(0f, 5f, -10f), Vector3.Zero, Vector3.UnitY);
        var vpPlusZ = viewPlusZ * proj;
        var rightPlusZ = WorldDraw3D.ExtractCameraRightXZ(in vpPlusZ);
        Assert.Equal(-1f, rightPlusZ.X, precision: 4);
        Assert.Equal(0f, rightPlusZ.Y, precision: 4);

        // 相机看 +X：世界右向应为 +Z。
        var viewPlusX = Matrix4x4.CreateLookAt(new Vector3(-10f, 5f, 0f), Vector3.Zero, Vector3.UnitY);
        var vpPlusX = viewPlusX * proj;
        var rightPlusX = WorldDraw3D.ExtractCameraRightXZ(in vpPlusX);
        Assert.Equal(0f, rightPlusX.X, precision: 4);
        Assert.Equal(1f, rightPlusX.Y, precision: 4);

        // 退化零矩阵安全回退到 UnitX。
        var zero = default(Matrix4x4);
        Assert.Equal(Vector2.UnitX, WorldDraw3D.ExtractCameraRightXZ(in zero));
    }

    [Fact]
    public void ComputeVerticalChevronGeometryOrientsRisingAndDescendingTipsAndWaves()
    {
        var center = new Vector2(3f, -4f);
        const float groundY = 2.0f;
        var camRight = new Vector2(0f, 2f); // 未归一化，验证自动归一化

        // Rising (^): 尖端高于左右翼，且随 index 增高；水平展开沿 camRight（+Z）。
        var prevTipY = float.NegativeInfinity;
        for (var i = 0; i < 3; i++)
        {
            WorldDraw3D.ComputeVerticalChevronGeometry(
                center, groundY, camRight, i, count: 3, rising: true, nowSec: 0f,
                halfWidthYalms: 0.32f, heightStepYalms: 0.36f, chevronHeightYalms: 0.22f, waveHz: 2.0f,
                out var left, out var tip, out var right, out var wave);

            Assert.True(tip.Y > left.Y && tip.Y > right.Y, "Rising chevron tip must be above its wings.");
            Assert.Equal(left.Y, right.Y, precision: 4);
            Assert.True(tip.Y > prevTipY, "Higher stacked chevron must have higher Y.");
            Assert.Equal(center.X, tip.X, precision: 4);
            Assert.Equal(center.Y, tip.Z, precision: 4);
            Assert.Equal(0.64f, Vector2.Distance(new Vector2(left.X, left.Z), new Vector2(right.X, right.Z)), precision: 4);
            Assert.InRange(wave, 0f, 1f);
            prevTipY = tip.Y;
        }

        // Descending (v): 尖端低于左右翼；零向量 cameraRightXZ 回退至 X 轴。
        WorldDraw3D.ComputeVerticalChevronGeometry(
            center, groundY, Vector2.Zero, index: 1, count: 3, rising: false, nowSec: 0f,
            halfWidthYalms: 0.32f, heightStepYalms: 0.36f, chevronHeightYalms: 0.22f, waveHz: 2.0f,
            out var dLeft, out var dTip, out var dRight, out _);

        Assert.True(dTip.Y < dLeft.Y && dTip.Y < dRight.Y, "Descending chevron tip must be below its wings.");
        Assert.Equal(dLeft.Y, dRight.Y, precision: 4);
        Assert.Equal(center.X - 0.32f, dLeft.X, precision: 4);
        Assert.Equal(center.X + 0.32f, dRight.X, precision: 4);

        // 验证波峰行进方向：rising 向上（0 -> 2），descending 向下（2 -> 0）。
        int PeakIndex(bool rising, float t)
        {
            var bestIdx = 0;
            var bestVal = -1f;
            for (var i = 0; i < 3; i++)
            {
                WorldDraw3D.ComputeVerticalChevronGeometry(
                    center, groundY, Vector2.UnitX, i, count: 3, rising, t,
                    0.32f, 0.36f, 0.22f, waveHz: 2.0f,
                    out _, out _, out _, out var wave);
                if (wave > bestVal)
                {
                    bestVal = wave;
                    bestIdx = i;
                }
            }

            return bestIdx;
        }

        Assert.Equal(0, PeakIndex(rising: true, t: 0.00f));
        Assert.Equal(1, PeakIndex(rising: true, t: 0.14f));
        Assert.Equal(2, PeakIndex(rising: true, t: 0.28f));

        Assert.Equal(2, PeakIndex(rising: false, t: 0.00f));
        Assert.Equal(1, PeakIndex(rising: false, t: 0.14f));
        Assert.Equal(0, PeakIndex(rising: false, t: 0.28f));
    }

    [Fact]
    public void FormatActionBadgeTextHandlesCountdownBoundsEmptyTagAndSafeTruncation()
    {
        Span<char> buf = stackalloc char[40];

        // 有效倒计时 (0, 9.9]：输出 "<tag> 1.4s"。
        var lenWithSec = WorldDraw3D.FormatActionBadgeText("Jump".AsSpan(), 1.44f, buf);
        Assert.Equal("Jump 1.4s", buf[..lenWithSec].ToString());

        var lenAtUpperBound = WorldDraw3D.FormatActionBadgeText("Duty [1]".AsSpan(), 9.9f, buf);
        Assert.Equal("Duty [1] 9.9s", buf[..lenAtUpperBound].ToString());

        // 非有限、<=0 或 >9.9：仅输出 "<tag>"。
        Assert.Equal("Portal", buf[..WorldDraw3D.FormatActionBadgeText("Portal".AsSpan(), 0f, buf)].ToString());
        Assert.Equal("Portal", buf[..WorldDraw3D.FormatActionBadgeText("Portal".AsSpan(), -1.5f, buf)].ToString());
        Assert.Equal("Portal", buf[..WorldDraw3D.FormatActionBadgeText("Portal".AsSpan(), 10.0f, buf)].ToString());
        Assert.Equal("Portal", buf[..WorldDraw3D.FormatActionBadgeText("Portal".AsSpan(), float.NaN, buf)].ToString());
        Assert.Equal("Portal", buf[..WorldDraw3D.FormatActionBadgeText("Portal".AsSpan(), float.PositiveInfinity, buf)].ToString());

        // 空标签：有效倒计时输出纯倒计时，无效倒计时返回 0。
        Assert.Equal("2.3s", buf[..WorldDraw3D.FormatActionBadgeText(ReadOnlySpan<char>.Empty, 2.3f, buf)].ToString());
        Assert.Equal(0, WorldDraw3D.FormatActionBadgeText(ReadOnlySpan<char>.Empty, 0f, buf));

        // 截断安全：缓冲区恰好可保留部分标签 + 完整倒计时时优先保留完整秒数，不越界。
        var tightLen = WorldDraw3D.FormatActionBadgeText("LongActionTag".AsSpan(), 2.5f, buf[..10]);
        Assert.Equal("LongA 2.5s", buf[..tightLen].ToString());

        // 极短缓冲区：退化为安全截断标签本身，不输出半截数字。
        var tinyLen = WorldDraw3D.FormatActionBadgeText("Interact".AsSpan(), 2.5f, buf[..4]);
        Assert.Equal("Inte", buf[..tinyLen].ToString());

        // 零长度目标缓冲区返回 0。
        Assert.Equal(0, WorldDraw3D.FormatActionBadgeText("Jump".AsSpan(), 1.2f, Span<char>.Empty));
    }
}
