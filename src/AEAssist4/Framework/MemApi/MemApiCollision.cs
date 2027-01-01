using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using NativeFramework = FFXIVClientStructs.FFXIV.Client.System.Framework.Framework;

namespace AEAssist4.Framework.MemApi;

// 世界物理碰撞（BGCollisionModule）MemApi 适配器：单线程主框架只读射线查询，零堆分配。
[Service(typeof(IMemApiCollision))]
internal sealed unsafe class MemApiCollision : IMemApiCollision
{
    internal const int DefaultRaycastLayerMask = 1;
    // 对齐 ffxiv_dx11.exe 角色实体物理碰撞探测：命中 bit 13 (0x2000)，排除 bit 11 (0x0800) 水面/液体表面。
    internal const ulong CharacterSolidMaterialMask = 0x2800UL;
    internal const ulong CharacterSolidMaterialValue = 0x2000UL;
    // 视线遮挡（LoS）专用材质掩码：bit 14 (0x4000)，与角色实体物理碰撞掩码相互独立。
    internal const ulong LineOfSightMaterialMask = 0x4000UL;
    internal const ulong LineOfSightMaterialValue = 0x4000UL;

    private const float BarrierEndMarginYalms = 0.05f;
    private const float BarrierMaxAbsNormalY = 0.7f;
    private const float MinDirectionLengthSq = 1e-12f;
    private const float MinNormalLengthSq = 1e-12f;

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
            var bg = TryGetReadyModule();
            if (bg == null)
                return false;

            var dirUnit = direction / MathF.Sqrt(dirLenSq);
            var filter = CreateCharacterSolidMaterialFilter();
            RaycastHit rawHit = default;
            // 直接调实例方法传入角色实体材质掩码，绕开静态重载硬编码的 0x4000 视线遮挡掩码。
            if (!bg->RaycastMaterialFilter(&rawHit, &origin, &dirUnit, maxDistance, DefaultRaycastLayerMask, (int*)&filter))
                return false;

            return TryConvertNativeHit(in rawHit, out hit);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 脱离游戏进程（无头测试 / 模拟器）时 Instance() 或原生地址解析抛 InvalidOperationException。
            return false;
        }
    }

    internal static RaycastMaterialFilter CreateCharacterSolidMaterialFilter() =>
        new()
        {
            Mask = CharacterSolidMaterialMask,
            Value = CharacterSolidMaterialValue
        };

    internal static RaycastMaterialFilter CreateLineOfSightMaterialFilter() =>
        new()
        {
            Mask = LineOfSightMaterialMask,
            Value = LineOfSightMaterialValue
        };

    public bool HasLineOfSight(Vector3 from, Vector3 to)
    {
        if (!IsFinite(from) || !IsFinite(to))
            return false;

        var delta = to - from;
        var distSq = delta.LengthSquared();
        if (!float.IsFinite(distSq))
            return false;

        try
        {
            var bg = TryGetReadyModule();
            if (bg == null)
                return false;

            if (distSq <= MinDirectionLengthSq)
                return true;

            var distance = MathF.Sqrt(distSq);
            var dirUnit = delta / distance;
            var filter = CreateLineOfSightMaterialFilter();
            RaycastHit rawHit = default;
            // 无阻挡命中即代表两点之间存在清晰视线。
            return !bg->RaycastMaterialFilter(&rawHit, &from, &dirUnit, distance, DefaultRaycastLayerMask, (int*)&filter);
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    internal static bool TryConvertNativeHit(in RaycastHit rawHit, out CollisionRaycastHit hit)
    {
        hit = default;
        if (!float.IsFinite(rawHit.Distance) || rawHit.Distance < 0f || !IsFinite(rawHit.Point))
            return false;

        if (!TryResolveNativeHitNormal(in rawHit, out var normal))
            return false;

        hit = new CollisionRaycastHit(rawHit.Point, normal, rawHit.Distance, rawHit.Material);
        return true;
    }

    // 对齐客户端 RaycastHit::GetNormal：仅 Cylinder 与空对象读取 hit.Normal，其余碰撞体由世界空间 V1/V2/V3 派生法线。
    internal static bool TryResolveNativeHitNormal(in RaycastHit rawHit, out Vector3 normal)
    {
        normal = default;
        if (rawHit.Object == null)
            return TryNormalizeNormal(rawHit.Normal, out normal);

        var vtable = rawHit.Object->VirtualTable;
        if (vtable == null || vtable->GetColliderType == null)
            return false;

        return rawHit.Object->GetColliderType() switch
        {
            ColliderType.Cylinder => TryNormalizeNormal(rawHit.Normal, out normal),
            ColliderType.Mesh
                or ColliderType.Box
                or ColliderType.Sphere
                or ColliderType.Plane
                or ColliderType.PlaneTwoSided => TryComputeTriangleNormal(rawHit.V1, rawHit.V2, rawHit.V3, out normal),
            _ => false
        };
    }

    internal static bool TryComputeTriangleNormal(Vector3 v1, Vector3 v2, Vector3 v3, out Vector3 normal)
    {
        normal = default;
        if (!IsFinite(v1) || !IsFinite(v2) || !IsFinite(v3))
            return false;

        var cross = Vector3.Cross(v2 - v1, v3 - v2);
        return TryNormalizeNormal(cross, out normal);
    }

    internal static bool TryNormalizeNormal(Vector3 rawNormal, out Vector3 normal)
    {
        normal = default;
        if (!IsFinite(rawNormal))
            return false;

        var lenSq = rawNormal.LengthSquared();
        if (!float.IsFinite(lenSq) || lenSq <= MinNormalLengthSq)
            return false;

        var normalized = rawNormal / MathF.Sqrt(lenSq);
        if (!IsFinite(normalized))
            return false;

        normal = normalized;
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

    private static bool IsModuleReady()
    {
        try
        {
            return TryGetReadyModule() != null;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 脱离游戏进程（无头测试 / 模拟器）时 Framework.Instance() 抛 InvalidOperationException。
            return false;
        }
    }

    private static BGCollisionModule* TryGetReadyModule()
    {
        var fw = NativeFramework.Instance();
        if (fw == null || fw->IsDestroying || fw->IsExiting || fw->IsFreed)
            return null;

        var bg = fw->BGCollisionModule;
        if (bg == null || bg->ShuttingDown || bg->SceneManager == null || bg->LoadInProgressCounter != 0)
            return null;

        return bg;
    }

    private static bool IsFinite(Vector2 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y);

    private static bool IsFinite(Vector3 value) =>
        float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);
}
