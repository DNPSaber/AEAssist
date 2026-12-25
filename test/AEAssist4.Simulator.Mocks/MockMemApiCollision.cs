using System.Numerics;
using AEAssist4.Framework.MemApi;
using AEAssist4.Mechanics;

namespace AEAssist4.Simulator.Mocks;

/// <summary>
/// <see cref="IMemApiCollision"/> 的离线模拟替身：默认不可用以保持存量测试零变更，启用后支持可编程地面、挖洞、竖直空气墙与自定义地面求值器。
/// </summary>
public sealed class MockMemApiCollision : IMemApiCollision
{
    private const float BarrierEndMarginYalms = 0.05f;
    private const float BarrierMaxAbsNormalY = 0.7f;
    private const float MinDirectionLengthSq = 1e-12f;

    private readonly record struct RectHole(Vector2 CenterXZ, float HalfW, float HalfH);
    private readonly record struct CircleHole(Vector2 CenterXZ, float Radius);
    private readonly record struct BarrierSegment(Vector2 A, Vector2 B);

    private readonly List<RectHole> _holeRects = [];
    private readonly List<CircleHole> _holeCircles = [];
    private readonly List<BarrierSegment> _barriers = [];
    private ArenaBounds? _arenaBounds;
    private float _arenaFloorY;
    private Func<Vector2, float, (bool HasFloor, float FloorY, Vector3 Normal, ulong Material)>? _floorEvaluator;

    /// <summary>模拟物理碰撞模块是否可用（默认 false，保证存量测试与模拟器行为不变）。</summary>
    public bool IsAvailable { get; set; }

    /// <summary>累计发出的有效物理射线检测次数。</summary>
    public int RaycastCount { get; private set; }

    /// <summary>配置合成平面竞技场地面及其高度。</summary>
    public void SetArenaFloor(ArenaBounds bounds, float floorY = 0f)
    {
        _arenaBounds = bounds;
        _arenaFloorY = floorY;
    }

    /// <summary>在合成地面中挖除一个轴对齐矩形洞。</summary>
    public void AddHoleRect(Vector2 centerXZ, float halfW, float halfH) =>
        _holeRects.Add(new RectHole(centerXZ, MathF.Max(0f, halfW), MathF.Max(0f, halfH)));

    /// <summary>在合成地面中挖除一个圆形洞。</summary>
    public void AddHoleCircle(Vector2 centerXZ, float radius) =>
        _holeCircles.Add(new CircleHole(centerXZ, MathF.Max(0f, radius)));

    /// <summary>清空全部矩形与圆形地面挖洞。</summary>
    public void ClearHoles()
    {
        _holeRects.Clear();
        _holeCircles.Clear();
    }

    /// <summary>添加一条全高度竖直空气墙或实体阻挡线段（XZ 平面）。</summary>
    public void AddBarrierSegment(Vector2 a, Vector2 b) =>
        _barriers.Add(new BarrierSegment(a, b));

    /// <summary>清空全部模拟空气墙线段。</summary>
    public void ClearBarriers() => _barriers.Clear();

    /// <summary>
    /// 设置自定义地面求值器（参数为 XZ 坐标与射线起点 Y）；非空时覆盖 <see cref="SetArenaFloor"/> 与挖洞判断。
    /// </summary>
    public void SetFloorEvaluator(Func<Vector2, float, (bool HasFloor, float FloorY, Vector3 Normal, ulong Material)>? evaluator) =>
        _floorEvaluator = evaluator;

    /// <summary>重置射线计数统计。</summary>
    public void ResetStats() => RaycastCount = 0;

    public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
    {
        hit = default;
        if (!IsAvailable
            || !IsFinite(origin)
            || !IsFinite(direction)
            || !float.IsFinite(maxDistance) || maxDistance <= 0f)
            return false;

        var dirLenSq = direction.LengthSquared();
        if (!float.IsFinite(dirLenSq) || dirLenSq <= MinDirectionLengthSq)
            return false;

        RaycastCount++;
        var dirUnit = direction / MathF.Sqrt(dirLenSq);
        var hasHit = false;
        var bestDist = maxDistance;
        CollisionRaycastHit bestHit = default;

        // 1. 检测地面命中（优先使用自定义求值器，否则使用竞技场平面减挖洞）。
        if (TryIntersectFloor(origin, dirUnit, bestDist, out var floorHit))
        {
            hasHit = true;
            bestDist = floorHit.Distance;
            bestHit = floorHit;
        }

        // 2. 检测竖直空气墙线段命中。
        var dirXZ = new Vector2(dirUnit.X, dirUnit.Z);
        if (dirXZ.LengthSquared() > MinDirectionLengthSq)
        {
            var originXZ = new Vector2(origin.X, origin.Z);
            for (var i = 0; i < _barriers.Count; i++)
            {
                var barrier = _barriers[i];
                if (!TryIntersectBarrier(originXZ, dirXZ, barrier.A, barrier.B, bestDist, out var dist, out var normal))
                    continue;

                hasHit = true;
                bestDist = dist;
                bestHit = new CollisionRaycastHit(origin + dirUnit * dist, normal, dist, 0UL);
            }
        }

        if (!hasHit)
            return false;

        hit = bestHit;
        return true;
    }

    public bool TryProbeFloor(
        Vector2 worldXZ,
        float referenceY,
        out CollisionRaycastHit hit,
        float probeUpYalms = 1.5f,
        float maxDropYalms = 4.0f,
        float minNormalY = 0.7f)
    {
        hit = default;
        if (!IsFinite(worldXZ)
            || !float.IsFinite(referenceY)
            || !float.IsFinite(probeUpYalms) || probeUpYalms < 0f
            || !float.IsFinite(maxDropYalms) || maxDropYalms < 0f
            || !float.IsFinite(minNormalY))
            return false;

        var maxDistance = probeUpYalms + maxDropYalms;
        if (maxDistance <= 0f)
            return false;

        var topY = referenceY + probeUpYalms;
        var bottomY = referenceY - maxDropYalms;
        var origin = new Vector3(worldXZ.X, topY, worldXZ.Y);
        if (!TryRaycast(origin, new Vector3(0f, -1f, 0f), maxDistance, out var candidate))
            return false;

        if (candidate.Normal.Y < minNormalY || candidate.Point.Y < bottomY || candidate.Point.Y > topY)
            return false;

        hit = candidate;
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
        if (!IsFinite(fromXZ)
            || !IsFinite(toXZ)
            || !float.IsFinite(referenceY)
            || !float.IsFinite(waistHeightYalms))
            return false;

        var delta = toXZ - fromXZ;
        var dist = delta.Length();
        if (!float.IsFinite(dist) || dist <= BarrierEndMarginYalms)
            return false;

        var origin = new Vector3(fromXZ.X, referenceY + waistHeightYalms, fromXZ.Y);
        var direction = new Vector3(delta.X / dist, 0f, delta.Y / dist);
        if (!TryRaycast(origin, direction, dist, out var candidate))
            return false;

        if (candidate.Distance >= dist - BarrierEndMarginYalms || MathF.Abs(candidate.Normal.Y) >= BarrierMaxAbsNormalY)
            return false;

        hit = candidate;
        return true;
    }

    private bool TryIntersectFloor(Vector3 origin, Vector3 dirUnit, float maxDistance, out CollisionRaycastHit hit)
    {
        hit = default;
        if (_floorEvaluator is { } evaluator)
        {
            var sampleXZ = new Vector2(origin.X, origin.Z);
            var eval = evaluator(sampleXZ, origin.Y);
            if (!eval.HasFloor || !float.IsFinite(eval.FloorY) || !IsFinite(eval.Normal))
                return false;

            if (MathF.Abs(dirUnit.Y) <= 1e-6f)
                return false;

            var t = (eval.FloorY - origin.Y) / dirUnit.Y;
            if (!float.IsFinite(t) || t < 0f || t > maxDistance)
                return false;

            var point = origin + dirUnit * t;
            // 若射线带水平分量，使用实际交点再求值一次以匹配倾斜射线落点高度。
            if (MathF.Abs(dirUnit.X) > 1e-6f || MathF.Abs(dirUnit.Z) > 1e-6f)
            {
                eval = evaluator(new Vector2(point.X, point.Z), origin.Y);
                if (!eval.HasFloor || !float.IsFinite(eval.FloorY) || !IsFinite(eval.Normal))
                    return false;
            }

            hit = new CollisionRaycastHit(point, eval.Normal, t, eval.Material);
            return true;
        }

        if (_arenaBounds is not { } bounds || MathF.Abs(dirUnit.Y) <= 1e-6f)
            return false;

        var hitDist = (_arenaFloorY - origin.Y) / dirUnit.Y;
        if (!float.IsFinite(hitDist) || hitDist < 0f || hitDist > maxDistance)
            return false;

        var hitPoint = origin + dirUnit * hitDist;
        var hitXZ = new Vector2(hitPoint.X, hitPoint.Z);
        if (!bounds.ContainsRawPoint(hitXZ) || IsInHole(hitXZ))
            return false;

        var normal = dirUnit.Y < 0f ? Vector3.UnitY : -Vector3.UnitY;
        hit = new CollisionRaycastHit(hitPoint, normal, hitDist, 0UL);
        return true;
    }

    private bool IsInHole(Vector2 pointXZ)
    {
        for (var i = 0; i < _holeRects.Count; i++)
        {
            var hole = _holeRects[i];
            if (MathF.Abs(pointXZ.X - hole.CenterXZ.X) <= hole.HalfW
                && MathF.Abs(pointXZ.Y - hole.CenterXZ.Y) <= hole.HalfH)
                return true;
        }

        for (var i = 0; i < _holeCircles.Count; i++)
        {
            var hole = _holeCircles[i];
            if (Vector2.DistanceSquared(pointXZ, hole.CenterXZ) <= hole.Radius * hole.Radius)
                return true;
        }

        return false;
    }

    private static bool TryIntersectBarrier(
        Vector2 originXZ,
        Vector2 dirXZ,
        Vector2 a,
        Vector2 b,
        float maxDistance,
        out float distance,
        out Vector3 normal)
    {
        distance = 0f;
        normal = default;

        var seg = b - a;
        var segLenSq = seg.LengthSquared();
        if (segLenSq <= MinDirectionLengthSq)
            return false;

        var denom = Cross(dirXZ, seg);
        if (MathF.Abs(denom) <= 1e-8f)
            return false;

        var diff = a - originXZ;
        var t = Cross(diff, seg) / denom;
        var u = Cross(diff, dirXZ) / denom;
        if (!float.IsFinite(t) || !float.IsFinite(u) || t < 0f || t > maxDistance || u < 0f || u > 1f)
            return false;

        var invSegLen = 1f / MathF.Sqrt(segLenSq);
        var nXZ = new Vector2(-seg.Y * invSegLen, seg.X * invSegLen);
        if (Vector2.Dot(nXZ, dirXZ) > 0f)
            nXZ = -nXZ;

        distance = t;
        normal = new Vector3(nXZ.X, 0f, nXZ.Y);
        return true;
    }

    private static float Cross(Vector2 a, Vector2 b) => a.X * b.Y - a.Y * b.X;

    private static bool IsFinite(Vector2 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
