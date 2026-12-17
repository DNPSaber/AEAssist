using System.Numerics;
using AEAssist4.Framework.MemApi;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证游戏视口坐标和不可见世界坐标的处理。
public sealed class WorldProjectionTests
{
    [Fact]
    public void MapsNormalizedCoordinatesIntoViewportPixels()
    {
        var projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));

        Assert.True(projection.TryProject(new Vector3(0.5f, -0.5f, 0.5f), out var screen));
        Assert.Equal(new Vector2(600, 450), screen);
    }

    [Theory]
    [InlineData(-1.25f, 0f, -100f, 300f)]
    [InlineData(1.25f, 0f, 900f, 300f)]
    [InlineData(0f, 1.25f, 400f, -75f)]
    [InlineData(0f, -1.25f, 400f, 675f)]
    public void KeepsOffscreenVerticesForClippingButHidesMarkers(float x, float y, float px, float py)
    {
        var projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));
        var point = new Vector3(x, y, 0.5f);

        Assert.True(projection.TryProject(point, out var screen, out var inViewport));
        Assert.False(inViewport);
        Assert.Equal(new Vector2(px, py), screen);
        Assert.False(projection.TryProject(point, out _));
    }

    [Fact]
    public void KeepsBothEndpointsWhenRearBandCrossesBottomEdge()
    {
        // 目标半径 8 雅尔姆，内弧在画面内，外弧越过 1080 像素的下边界。
        var matrix = new Matrix4x4(1f / 16f, 0, 0, 0, 0, 0, 0, 0, 0, 1f / 9f, 0, 0, 0, 0, 0.5f, 1);
        var projection = new WorldProjection(matrix, new Vector2(1920, 1080));

        Assert.True(projection.TryProject(new Vector3(0, 0, -8.1f), out var inner, out var innerVisible));
        Assert.True(projection.TryProject(new Vector3(0, 0, -9.3f), out var outer, out var outerVisible));
        Assert.True(innerVisible);
        Assert.False(outerVisible);
        Assert.True(inner.Y < 1080 && outer.Y > 1080);
    }

    [Theory]
    [InlineData(0f, 0f, -0.1f)]
    [InlineData(0f, 0f, 1.1f)]
    [InlineData(float.NaN, 0f, 0.5f)]
    [InlineData(float.MaxValue, 0f, 0.5f)]
    public void RejectsInvalidDepthOrNonFinitePixelsEvenForClipping(float x, float y, float z)
    {
        var projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));
        Assert.False(projection.TryProject(new Vector3(x, y, z), out _, out var inViewport));
        Assert.False(inViewport);
    }

    [Fact]
    public void RejectsPointsBehindTheCamera()
    {
        var matrix = Matrix4x4.CreatePerspectiveFieldOfView(MathF.PI / 2, 1f, 0.1f, 10f);
        var projection = new WorldProjection(matrix, new Vector2(800, 600));

        Assert.True(projection.TryProject(new Vector3(0f, 0f, -1f), out var screen));
        Assert.Equal(new Vector2(400, 300), screen);
        Assert.False(projection.TryProject(new Vector3(0f, 0f, 1f), out _));
        Assert.False(projection.TryProject(new Vector3(0f, 0f, 1f), out _, out _));
        Assert.False(projection.TryProject(Vector3.Zero, out _, out _));
    }

    [Theory]
    [InlineData(2f, 0f, 0.5f)]
    [InlineData(0f, -2f, 0.5f)]
    [InlineData(0f, 0f, 2f)]
    [InlineData(float.NaN, 0f, 0.5f)]
    public void RejectsOffscreenAndInvalidPoints(float x, float y, float z)
    {
        var projection = new WorldProjection(Matrix4x4.Identity, new Vector2(800, 600));

        Assert.False(projection.TryProject(new Vector3(x, y, z), out _));
    }

    [Fact]
    public void RejectsInvalidViewport()
    {
        var projection = new WorldProjection(Matrix4x4.Identity, Vector2.Zero);

        Assert.False(projection.TryProject(new Vector3(0f, 0f, 0.5f), out _));
    }
}
