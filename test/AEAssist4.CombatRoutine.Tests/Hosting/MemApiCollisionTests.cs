using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 验证 <see cref="MemApiCollision"/> 进程外安全降级以及 <see cref="MockMemApiCollision"/> 合成地面、挖洞、坡度、深坑截断与空气墙探测语义。
/// </summary>
public sealed class MemApiCollisionTests
{
    [Fact]
    public void RealMemApiCollisionMathHelpersComputeAndValidateNormals()
    {
        // 水平地面三角形按客户端绕序派生向上单位法线。
        Assert.True(MemApiCollision.TryComputeTriangleNormal(
            new Vector3(0f, 0f, 0f),
            new Vector3(0f, 0f, 2f),
            new Vector3(2f, 0f, 0f),
            out var floorNormal));
        Assert.Equal(0f, floorNormal.X, 4);
        Assert.Equal(1f, floorNormal.Y, 4);
        Assert.Equal(0f, floorNormal.Z, 4);

        // 45 度斜坡三角形法线归一化。
        Assert.True(MemApiCollision.TryComputeTriangleNormal(
            new Vector3(0f, 0f, 0f),
            new Vector3(0f, 1f, 1f),
            new Vector3(1f, 0f, 0f),
            out var slopeNormal));
        Assert.Equal(1f, slopeNormal.Length(), 4);
        Assert.True(slopeNormal.Y > 0.7f && slopeNormal.Y < 0.72f);

        // 竖直墙三角形法线水平。
        Assert.True(MemApiCollision.TryComputeTriangleNormal(
            new Vector3(5f, 0f, 0f),
            new Vector3(5f, 0f, 2f),
            new Vector3(5f, 2f, 0f),
            out var wallNormal));
        Assert.Equal(0f, wallNormal.Y, 4);
        Assert.Equal(1f, MathF.Abs(wallNormal.X), 4);

        // 共线退化与非有限顶点均应被拒绝。
        Assert.False(MemApiCollision.TryComputeTriangleNormal(
            Vector3.Zero,
            new Vector3(1f, 0f, 0f),
            new Vector3(3f, 0f, 0f),
            out var collinearNormal));
        Assert.Equal(default, collinearNormal);

        Assert.False(MemApiCollision.TryComputeTriangleNormal(
            new Vector3(float.NaN, 0f, 0f),
            Vector3.UnitZ,
            Vector3.UnitX,
            out var nanNormal));
        Assert.Equal(default, nanNormal);

        // 非单位法线归一化及零/非有限向量拒绝。
        Assert.True(MemApiCollision.TryNormalizeNormal(new Vector3(0f, 5f, 0f), out var unitY));
        Assert.Equal(Vector3.UnitY, unitY);
        Assert.False(MemApiCollision.TryNormalizeNormal(Vector3.Zero, out var zeroOut));
        Assert.Equal(default, zeroOut);
        Assert.False(MemApiCollision.TryNormalizeNormal(new Vector3(float.PositiveInfinity, 0f, 0f), out var infOut));
        Assert.Equal(default, infOut);
    }

    [Fact]
    public void RealMemApiCollisionReportsUnavailableAndReturnsFalseOutOfProcess()
    {
        var collision = new MemApiCollision();

        Assert.False(collision.IsAvailable);
        Assert.False(collision.TryRaycast(Vector3.Zero, -Vector3.UnitY, 10f, out var rayHit));
        Assert.Equal(default, rayHit);
        Assert.False(collision.TryProbeFloor(Vector2.Zero, 0f, out var floorHit));
        Assert.Equal(default, floorHit);
        Assert.False(collision.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(2f, 0f), 0f, out var barrierHit));
        Assert.Equal(default, barrierHit);
    }

    [Fact]
    public void MockMemApiCollisionDefaultsToUnavailableAndRejectsInvalidInputs()
    {
        var mock = new MockMemApiCollision();
        mock.SetArenaFloor(ArenaBounds.CreateRect(Vector2.Zero, 20f, 20f), floorY: 0f);

        Assert.False(mock.IsAvailable);
        Assert.False(mock.TryProbeFloor(Vector2.Zero, 0f, out _));
        Assert.Equal(0, mock.RaycastCount);

        mock.IsAvailable = true;
        Assert.False(mock.TryRaycast(new Vector3(float.NaN, 1f, 0f), -Vector3.UnitY, 5f, out _));
        Assert.False(mock.TryRaycast(Vector3.Zero, Vector3.Zero, 5f, out _));
        Assert.False(mock.TryRaycast(Vector3.Zero, -Vector3.UnitY, 0f, out _));
        Assert.False(mock.TryRaycast(Vector3.Zero, -Vector3.UnitY, float.PositiveInfinity, out _));
        Assert.Equal(0, mock.RaycastCount);
    }

    [Fact]
    public void MockMemApiCollisionSupportsArenaFloorHolesAndRestore()
    {
        var mock = new MockMemApiCollision { IsAvailable = true };
        mock.SetArenaFloor(ArenaBounds.CreateRect(Vector2.Zero, 15f, 15f), floorY: 2.0f);

        Assert.True(mock.TryProbeFloor(Vector2.Zero, 2.0f, out var hit));
        Assert.Equal(2.0f, hit.Point.Y, 3);
        Assert.Equal(1.0f, hit.Normal.Y, 3);
        Assert.Equal(1, mock.RaycastCount);

        // 竞技场边界外无地面。
        Assert.False(mock.TryProbeFloor(new Vector2(20f, 0f), 2.0f, out _));

        // 矩形洞与圆形洞均使地面探测返回 false。
        mock.AddHoleRect(new Vector2(4f, 0f), halfW: 2f, halfH: 2f);
        mock.AddHoleCircle(new Vector2(-5f, 0f), radius: 2.5f);
        Assert.False(mock.TryProbeFloor(new Vector2(4f, 0f), 2.0f, out _));
        Assert.False(mock.TryProbeFloor(new Vector2(-5f, 1f), 2.0f, out _));
        Assert.True(mock.TryProbeFloor(new Vector2(8f, 0f), 2.0f, out _));

        // ClearHoles 后地面恢复。
        mock.ClearHoles();
        Assert.True(mock.TryProbeFloor(new Vector2(4f, 0f), 2.0f, out _));
        Assert.True(mock.TryProbeFloor(new Vector2(-5f, 1f), 2.0f, out _));

        mock.ResetStats();
        Assert.Equal(0, mock.RaycastCount);
    }

    [Fact]
    public void MockMemApiCollisionFiltersSteepSlopesAndTruncatesDeepPits()
    {
        var mock = new MockMemApiCollision { IsAvailable = true };
        mock.SetFloorEvaluator((xz, _) =>
        {
            if (xz.X > 10f)
                return (true, -30f, Vector3.UnitY, 0x10UL); // 破洞下方 30y 深坑装饰地面
            if (xz.X > 0f)
                return (true, 0f, Vector3.Normalize(new Vector3(1f, 0.5f, 0f)), 0x20UL); // 过陡斜坡
            return (true, 0.5f, Vector3.UnitY, 0x01UL);
        });

        Assert.True(mock.TryProbeFloor(new Vector2(-1f, 0f), 0f, out var validHit));
        Assert.Equal(0.5f, validHit.Point.Y, 3);
        Assert.Equal(0x01UL, validHit.MaterialFlags);

        // 斜坡法线 Y 分量约 0.447 < 0.7，被过滤。
        Assert.False(mock.TryProbeFloor(new Vector2(2f, 0f), 0f, out _));

        // 深坑在默认 4.0y 最大落差下被垂直窗口截断；即使放大探测距离仍需满足下界检查。
        Assert.False(mock.TryProbeFloor(new Vector2(12f, 0f), 0f, out _));
        Assert.True(mock.TryRaycast(new Vector3(12f, 1.5f, 0f), -Vector3.UnitY, 40f, out var deepHit));
        Assert.Equal(-30f, deepHit.Point.Y, 3);
        Assert.Equal(0x10UL, deepHit.MaterialFlags);
    }

    [Fact]
    public void MockMemApiCollisionDetectsWaistHeightBarriersAndRespectsMargin()
    {
        var mock = new MockMemApiCollision { IsAvailable = true };
        mock.AddBarrierSegment(new Vector2(1.0f, -5f), new Vector2(1.0f, 5f));

        Assert.True(mock.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(2f, 0f), 0f, out var hit));
        Assert.Equal(1.0f, hit.Distance, 3);
        Assert.True(MathF.Abs(hit.Normal.Y) < 0.7f);
        Assert.True(hit.Normal.X < -0.9f);

        // 终点紧贴空气墙（距终点不足 0.05y 容差）不视为两邻格间提前阻挡。
        Assert.False(mock.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(1.02f, 0f), 0f, out _));

        // 不穿过空气墙线段时返回 false。
        Assert.False(mock.TryProbeHorizontalBarrier(new Vector2(0f, 6f), new Vector2(2f, 6f), 0f, out _));

        mock.ClearBarriers();
        Assert.False(mock.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(2f, 0f), 0f, out _));
    }

    [Fact]
    public void StairRiserCollisionClearsWhenUsingMaxElevationReference()
    {
        var stair = new StairRiserCollisionStub();

        // 错误使用较低端 Y=0.0 作为参考时（射线高度 Y=0.9）会误撞台阶立面。
        Assert.True(stair.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(1.25f, 0f), referenceY: 0.0f, out _));
        // 正确使用较高端 Y=1.0 作为参考时（射线高度 Y=1.9）不会误判为墙。
        Assert.False(stair.TryProbeHorizontalBarrier(Vector2.Zero, new Vector2(1.25f, 0f), referenceY: 1.0f, out _));
    }

    private sealed class StairRiserCollisionStub : IMemApiCollision
    {
        public bool IsAvailable => true;

        public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
        {
            hit = default;
            return false;
        }

        public bool TryProbeFloor(
            Vector2 worldXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float probeUpYalms = 1.5f,
            float maxDropYalms = 4.0f,
            float minNormalY = 0.7f)
        {
            var y = worldXZ.X >= 0.625f ? 1.0f : 0.0f;
            hit = new CollisionRaycastHit(new Vector3(worldXZ.X, y, worldXZ.Y), Vector3.UnitY, MathF.Max(0f, referenceY + probeUpYalms - y), 1UL);
            return true;
        }

        public bool TryProbeHorizontalBarrier(
            Vector2 fromXZ,
            Vector2 toXZ,
            float referenceY,
            out CollisionRaycastHit hit,
            float waistHeightYalms = 0.9f)
        {
            hit = default;
            var rayY = referenceY + waistHeightYalms;
            var crossesStep = (fromXZ.X < 0.625f && toXZ.X > 0.625f) || (fromXZ.X > 0.625f && toXZ.X < 0.625f);
            if (crossesStep && rayY <= 1.0f)
            {
                hit = new CollisionRaycastHit(new Vector3(0.625f, rayY, fromXZ.Y), new Vector3(-1f, 0f, 0f), 0.625f, 0UL);
                return true;
            }
            return false;
        }
    }
}
