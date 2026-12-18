using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 核对三种提示样式的世界坐标、裁剪和进度路径。
public sealed class MeleePositionalOverlayTests
{
    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.5f, 2.75f)]
    [InlineData(1f, 5.5f)]
    public void SectorFillsFromCenterAtTheSameRateAsTheGcd(float progress, float expectedRadius)
    {
        var geometry = MeleePositionalOverlay.GeometryFor(MeleePositionalMode.Sector, 2f, 1f, progress);

        Assert.Equal(0f, geometry.Inner);
        Assert.Equal(expectedRadius, geometry.FillRadius);
        Assert.Equal(5.5f, geometry.Outer);
        Assert.InRange(geometry.MarkerRadius, 2.01f, geometry.Outer);
        Assert.False(geometry.ShowArcProgress);
    }

    [Theory]
    [InlineData(MeleePositionalMode.Arc, true)]
    [InlineData(MeleePositionalMode.Static, false)]
    public void BandStylesScaleOnlyTheWidthAndKeepTheSameOutlineThroughoutTheGcd(MeleePositionalMode mode, bool showArc)
    {
        var start = MeleePositionalOverlay.GeometryFor(mode, 2f, 1.5f, 0f);
        var middle = MeleePositionalOverlay.GeometryFor(mode, 2f, 1.5f, 0.5f);
        var end = MeleePositionalOverlay.GeometryFor(mode, 2f, 1.5f, 1f);

        Assert.Equal(start, middle);
        Assert.Equal(start, end);
        Assert.Equal(2.1f, start.Inner, 4);
        Assert.Equal(3.9f, start.Outer, 4);
        Assert.Equal(3f, start.MarkerRadius, 4);
        Assert.Equal(showArc, start.ShowArcProgress);
        Assert.Equal(0f, start.FillRadius);
    }

    [Fact]
    public void SectorSizeScalesOnlyItsExtensionBeyondTheHitbox()
    {
        var geometry = MeleePositionalOverlay.GeometryFor(MeleePositionalMode.Sector, 2f, 2f, 0.5f);

        Assert.Equal(9f, geometry.Outer);
        Assert.Equal(4.5f, geometry.FillRadius);
    }

    [Fact]
    public void GibbonRangeExtendsOnlyTheAttackRing()
    {
        Assert.Equal(5.5f, MeleePositionalOverlay.GibbonRangeRadius(5.5f, 0f));
        Assert.Equal(7.5f, MeleePositionalOverlay.GibbonRangeRadius(5.5f, 2f));
    }

    [Fact]
    public void PlayerPointColorMatchesTheRangeCircleItStandsIn()
    {
        var style = new MeleePositionalStyle();
        style.PlayerPoint.Enabled = true;
        style.PlayerPoint.Opacity = 0.5f;
        style.AttackRange.Enabled = true;
        style.GibbonRange.Enabled = true;
        style.GibbonRangeExtraDistance = 2f;
        var guides = new MeleePositionalGuides(
            new WorldProjection(Matrix4x4.Identity, new Vector2(100f, 100f)),
            null, Vector3.Zero, 4.5f);

        var inside = MeleePositionalOverlay.ResolvePlayerPointTint(style, in guides, new Vector3(4f, 0f, 0f));
        Assert.Equal(style.AttackRange.Tint() with { W = 0.5f }, inside);

        var outer = MeleePositionalOverlay.ResolvePlayerPointTint(style, in guides, new Vector3(5.5f, 0f, 0f));
        Assert.Equal(style.GibbonRange.Tint() with { W = 0.5f }, outer);

        var outside = MeleePositionalOverlay.ResolvePlayerPointTint(style, in guides, new Vector3(10f, 0f, 0f));
        Assert.Equal(style.PlayerPoint.Tint() with { W = 0.5f }, outside);

        style.PlayerPointAutoColor = false;
        var fixedColor = MeleePositionalOverlay.ResolvePlayerPointTint(style, in guides, new Vector3(4f, 0f, 0f));
        Assert.Equal(style.PlayerPoint.Tint() with { W = 0.5f }, fixedColor);
    }

    [Fact]
    public void GibbonRangeTintRequiresTheAttackRangeRing()
    {
        var style = new MeleePositionalStyle();
        style.PlayerPoint.Enabled = true;
        style.PlayerPoint.Opacity = 0.5f;
        style.GibbonRange.Enabled = true;
        var guides = new MeleePositionalGuides(
            new WorldProjection(Matrix4x4.Identity, new Vector2(100f, 100f)),
            null, Vector3.Zero, 4.5f);

        var tint = MeleePositionalOverlay.ResolvePlayerPointTint(style, in guides, new Vector3(5.5f, 0f, 0f));

        Assert.Equal(style.PlayerPoint.Tint() with { W = 0.5f }, tint);
    }

    [Fact]
    public void SectorSamplesKeepOffscreenPointsAndRejectInvalidDepth()
    {
        var view = new WorldProjection(Matrix4x4.Identity, new Vector2(100f, 100f));
        var hint = new MeleePositionalHint(view, new Vector3(1.2f, 0f, 0.5f), 0f, 2f,
            MeleePositionalAdvisor.Flank, false, 0.5f);
        const int middle = MeleePositionalOverlay.Segments / 2;

        Assert.True(MeleePositionalOverlay.TryProjectSectorSample(in hint, 0f, 0.25f, middle, out var offscreen));
        Assert.Equal(110f, offscreen.X, 4);
        Assert.Equal(50f, offscreen.Y, 4);
        Assert.False(MeleePositionalOverlay.TryProjectSectorSample(in hint, MathF.PI, 1f, middle, out _));
    }

    [Theory]
    [InlineData(0.25f)]
    [InlineData(0.37f)]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    [InlineData(1f)]
    public void FlanksLightUpFromFrontToRearAtTheSameRate(float progress)
    {
        const int segments = MeleePositionalOverlay.Segments;
        var right = MeleePositionalOverlay.ProgressPath(Samples(0, segments), 0, 0, progress);
        var left = MeleePositionalOverlay.ProgressPath(Samples(0, segments), 0, 1, progress);

        Assert.Equal(0f, right[0].X);
        Assert.Equal((float)segments, left[0].X);
        Assert.Equal(progress * segments, right[^1].X, 4);
        Assert.Equal((1f - progress) * segments, left[^1].X, 4);
        Assert.Equal(right.Length, left.Length);
        for (var i = 1; i < right.Length; i++)
        {
            Assert.True(right[i].X > right[i - 1].X);
            Assert.Equal(segments, left[i].X + right[i].X, 4);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void EmptyProgressDoesNotDrawAnInnerArc(int sector)
    {
        var points = Samples(0, MeleePositionalOverlay.Segments);
        Assert.True(MeleePositionalOverlay.ProgressPath(points, 0, sector, 0f).IsEmpty);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void GapsDoNotRestartTheProgressOnEachVisibleArc(int sector)
    {
        const int segments = MeleePositionalOverlay.Segments;
        // 两侧都缺少靠近目标正面的四分之一段，采样序号的起点不同。
        var start = sector == 0 ? segments / 4 : 0;
        var end = sector == 0 ? segments : 3 * segments / 4;
        Assert.True(MeleePositionalOverlay.ProgressPath(Samples(start, end), start, sector, 0.25f).IsEmpty);
        var half = MeleePositionalOverlay.ProgressPath(Samples(start, end), start, sector, 0.5f);
        Assert.Equal(sector == 0 ? (float)start : end, half[0].X);
        Assert.Equal(segments * 0.5f, half[^1].X);
    }

    private static Vector2[] Samples(int start, int end) =>
        Enumerable.Range(start, end - start + 1).Select(i => new Vector2(i, 0f)).ToArray();
}
