using System.Numerics;
using AEAssist4.Framework.Di;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using NativeFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace AEAssist4.Framework.MemApi;

// 世界物理碰撞（BGCollisionModule）MemApi 适配器：单线程主框架只读射线查询，零堆分配。
[Service(typeof(IMemApiCollision))]
internal sealed unsafe class MemApiCollision : IMemApiCollision
{
    private const float BarrierEndMarginYalms = 0.05f;
    private const float BarrierMaxAbsNormalY = 0.7f;
    private const float MinDirectionLengthSq = 1e-12f;

    public bool IsAvailable => IsModuleReady();

    public bool TryRaycast(Vector3 origin, Vector3 direction, float maxDistance, out CollisionRaycastHit hit)
    {
        hit = default;
        if (!IsFinite(origin) || !IsFinite(direction) || !float.IsFinite(maxDistance) || maxDistance <= 0f)
            return false;

        var dirLenSq = direction.LengthSquared();
        if (!float.IsFinite(dirLenSq) || dirLenSq <= MinDirectionLengthSq)
            return false;

        try
        {
            if (!IsModuleReadyCore())
                return false;

            var dirUnit = direction / MathF.Sqrt(dirLenSq);
            if (!BGCollisionModule.RaycastMaterialFilter(origin, dirUnit, out var rawHit, maxDistance))
                return false;

            if (!float.IsFinite(rawHit.Distance) || rawHit.Distance < 0f
                || !IsFinite(rawHit.Point) || !IsFinite(rawHit.Normal))
                return false;

            hit = new CollisionRaycastHit(rawHit.Point, rawHit.Normal, rawHit.Distance, rawHit.Material);
            return true;
        }
        catch (InvalidOperationException)
        {
            // 脱离游戏进程（无头测试 / 模拟器）时 Instance() 或原生地址解析抛 InvalidOperationException。
            return false;
        }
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

    private static bool IsModuleReady()
    {
        try
        {
            return IsModuleReadyCore();
        }
        catch (InvalidOperationException)
        {
            // 脱离游戏进程（无头测试 / 模拟器）时 Framework.Instance() 抛 InvalidOperationException。
            return false;
        }
    }

    private static bool IsModuleReadyCore()
    {
        var fw = NativeFramework.Instance();
        if (fw == null || fw->IsDestroying || fw->IsExiting || fw->IsFreed)
            return false;

        var bg = fw->BGCollisionModule;
        return bg != null && !bg->ShuttingDown && bg->SceneManager != null && bg->LoadInProgressCounter == 0;
    }

    private static bool IsFinite(Vector2 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
