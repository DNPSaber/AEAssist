using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using AEAssist4.Framework.MemApi;
using FFXIVClientStructs.FFXIV.Common.Component.BGCollision;
using Xunit;

namespace AEAssist4.NativeLayout.Tests;

/// <summary>
/// 验证 <see cref="MemApiCollision"/> 的原生材质过滤布局、角色实体掩码语义与 <c>RaycastHit</c> 法线派生契约。
/// </summary>
public sealed unsafe class MemApiCollisionNativeTests
{
    [Fact]
    public void CharacterSolidMaterialFilterLayoutAndMatchingSemantics()
    {
        var filter = MemApiCollision.CreateCharacterSolidMaterialFilter();

        Assert.Equal(16, sizeof(RaycastMaterialFilter));
        Assert.Equal(0, (int)Marshal.OffsetOf<RaycastMaterialFilter>(nameof(RaycastMaterialFilter.Mask)));
        Assert.Equal(8, (int)Marshal.OffsetOf<RaycastMaterialFilter>(nameof(RaycastMaterialFilter.Value)));
        Assert.Equal(0x2800UL, filter.Mask);
        Assert.Equal(0x2000UL, filter.Value);

        // T1200 P1 地板、P2 地板、边界空气墙、ColBox 与默认材质均须命中。
        Assert.True(MatchesFilter(0x7006UL, filter));
        Assert.True(MatchesFilter(0x27006UL, filter));
        Assert.True(MatchesFilter(0x02003404UL, filter));
        Assert.True(MatchesFilter(0x2000UL, filter));
        Assert.True(MatchesFilter(0x2400UL, filter));
        Assert.True(MatchesFilter(0x7000UL, filter));

        // 纯视线遮挡 (0x4000) 与水面/液体 (0x0800) 须被拒绝。
        Assert.False(MatchesFilter(0x4000UL, filter));
        Assert.False(MatchesFilter(0x0800UL, filter));
        Assert.False(MatchesFilter(0x2800UL, filter));
    }

    [Theory]
    [InlineData(ColliderType.Mesh)]
    [InlineData(ColliderType.Box)]
    [InlineData(ColliderType.Sphere)]
    [InlineData(ColliderType.Plane)]
    [InlineData(ColliderType.PlaneTwoSided)]
    public void TryConvertNativeHitDerivesUnitNormalFromWorldVerticesWhenStoredNormalIsZero(ColliderType colliderType)
    {
        var vtable = new Collider.ColliderVirtualTable
        {
            GetColliderType = GetColliderTypeCallback(colliderType)
        };
        var collider = new Collider
        {
            VirtualTable = &vtable
        };

        var floorRawHit = new RaycastHit
        {
            Point = new Vector3(100f, 0f, 118f),
            V1 = new Vector3(0f, 0f, 0f),
            V2 = new Vector3(0f, 0f, 1f),
            V3 = new Vector3(1f, 0f, 0f),
            Normal = Vector3.Zero,
            Material = 0x02003404UL,
            Distance = 1.5f,
            Object = &collider
        };

        Assert.True(MemApiCollision.TryConvertNativeHit(in floorRawHit, out var floorHit));
        Assert.Equal(floorRawHit.Point, floorHit.Point);
        Assert.Equal(1.5f, floorHit.Distance, 3);
        Assert.Equal(0x02003404UL, floorHit.MaterialFlags);
        Assert.Equal(0f, floorHit.Normal.X, 4);
        Assert.Equal(1f, floorHit.Normal.Y, 4);
        Assert.Equal(0f, floorHit.Normal.Z, 4);

        var wallRawHit = new RaycastHit
        {
            Point = new Vector3(10f, 0.9f, 0f),
            V1 = new Vector3(10f, 0f, 0f),
            V2 = new Vector3(10f, 0f, 2f),
            V3 = new Vector3(10f, 2f, 0f),
            Normal = Vector3.Zero,
            Material = 0x2000UL,
            Distance = 1.0f,
            Object = &collider
        };

        Assert.True(MemApiCollision.TryConvertNativeHit(in wallRawHit, out var wallHit));
        Assert.True(MathF.Abs(wallHit.Normal.Y) < 0.7f);
        Assert.Equal(1f, MathF.Abs(wallHit.Normal.X), 4);
        Assert.Equal(0x2000UL, wallHit.MaterialFlags);
    }

    [Fact]
    public void TryConvertNativeHitUsesStoredNormalForCylinderAndNullObject()
    {
        var vtable = new Collider.ColliderVirtualTable
        {
            GetColliderType = &GetCylinderType
        };
        var collider = new Collider
        {
            VirtualTable = &vtable
        };

        var cylinderHit = new RaycastHit
        {
            Point = new Vector3(1f, 2f, 3f),
            V1 = Vector3.Zero,
            V2 = Vector3.Zero,
            V3 = Vector3.Zero,
            Normal = new Vector3(0f, 2f, 0f),
            Material = 0x7006UL,
            Distance = 2.0f,
            Object = &collider
        };

        Assert.True(MemApiCollision.TryConvertNativeHit(in cylinderHit, out var convertedCylinder));
        Assert.Equal(Vector3.UnitY, convertedCylinder.Normal);

        var cylinderZeroNormal = cylinderHit;
        cylinderZeroNormal.Normal = Vector3.Zero;
        Assert.False(MemApiCollision.TryConvertNativeHit(in cylinderZeroNormal, out var zeroCylinderResult));
        Assert.Equal(default, zeroCylinderResult);

        var nullObjectHit = cylinderHit;
        nullObjectHit.Object = null;
        nullObjectHit.Normal = new Vector3(3f, 0f, 0f);
        Assert.True(MemApiCollision.TryConvertNativeHit(in nullObjectHit, out var convertedNullObj));
        Assert.Equal(Vector3.UnitX, convertedNullObj.Normal);

        nullObjectHit.Normal = Vector3.Zero;
        Assert.False(MemApiCollision.TryConvertNativeHit(in nullObjectHit, out var zeroNullObjResult));
        Assert.Equal(default, zeroNullObjResult);
    }

    [Fact]
    public void TryConvertNativeHitRejectsDegenerateTrianglesAndInvalidFields()
    {
        var meshVtable = new Collider.ColliderVirtualTable
        {
            GetColliderType = &GetMeshType
        };
        var meshCollider = new Collider
        {
            VirtualTable = &meshVtable
        };

        var collinearHit = new RaycastHit
        {
            Point = Vector3.Zero,
            V1 = new Vector3(0f, 0f, 0f),
            V2 = new Vector3(1f, 0f, 0f),
            V3 = new Vector3(2f, 0f, 0f),
            Normal = Vector3.UnitY,
            Material = 0x7006UL,
            Distance = 1f,
            Object = &meshCollider
        };
        Assert.False(MemApiCollision.TryConvertNativeHit(in collinearHit, out var collinearResult));
        Assert.Equal(default, collinearResult);

        var streamedVtable = new Collider.ColliderVirtualTable
        {
            GetColliderType = &GetStreamedType
        };
        var streamedCollider = new Collider
        {
            VirtualTable = &streamedVtable
        };
        var streamedHit = collinearHit;
        streamedHit.V2 = new Vector3(0f, 0f, 1f);
        streamedHit.V3 = new Vector3(1f, 0f, 0f);
        streamedHit.Object = &streamedCollider;
        Assert.False(MemApiCollision.TryConvertNativeHit(in streamedHit, out var streamedResult));
        Assert.Equal(default, streamedResult);

        var nullVtableCollider = new Collider
        {
            VirtualTable = null
        };
        var nullVtableHit = streamedHit;
        nullVtableHit.Object = &nullVtableCollider;
        Assert.False(MemApiCollision.TryConvertNativeHit(in nullVtableHit, out var nullVtableResult));
        Assert.Equal(default, nullVtableResult);

        var negativeDistanceHit = streamedHit;
        negativeDistanceHit.Object = &meshCollider;
        negativeDistanceHit.Distance = -0.1f;
        Assert.False(MemApiCollision.TryConvertNativeHit(in negativeDistanceHit, out var negativeResult));
        Assert.Equal(default, negativeResult);

        var nanPointHit = streamedHit;
        nanPointHit.Object = &meshCollider;
        nanPointHit.Point = new Vector3(float.NaN, 0f, 0f);
        Assert.False(MemApiCollision.TryConvertNativeHit(in nanPointHit, out var nanResult));
        Assert.Equal(default, nanResult);
    }

    private static bool MatchesFilter(ulong material, RaycastMaterialFilter filter) =>
        (material & filter.Mask) == filter.Value;

    private static delegate* unmanaged<Collider*, ColliderType> GetColliderTypeCallback(ColliderType colliderType) =>
        colliderType switch
        {
            ColliderType.Streamed => &GetStreamedType,
            ColliderType.Mesh => &GetMeshType,
            ColliderType.Box => &GetBoxType,
            ColliderType.Cylinder => &GetCylinderType,
            ColliderType.Sphere => &GetSphereType,
            ColliderType.Plane => &GetPlaneType,
            ColliderType.PlaneTwoSided => &GetPlaneTwoSidedType,
            _ => throw new ArgumentOutOfRangeException(nameof(colliderType), colliderType, null)
        };

    [UnmanagedCallersOnly]
    private static ColliderType GetStreamedType(Collider* self) => ColliderType.Streamed;

    [UnmanagedCallersOnly]
    private static ColliderType GetMeshType(Collider* self) => ColliderType.Mesh;

    [UnmanagedCallersOnly]
    private static ColliderType GetBoxType(Collider* self) => ColliderType.Box;

    [UnmanagedCallersOnly]
    private static ColliderType GetCylinderType(Collider* self) => ColliderType.Cylinder;

    [UnmanagedCallersOnly]
    private static ColliderType GetSphereType(Collider* self) => ColliderType.Sphere;

    [UnmanagedCallersOnly]
    private static ColliderType GetPlaneType(Collider* self) => ColliderType.Plane;

    [UnmanagedCallersOnly]
    private static ColliderType GetPlaneTwoSidedType(Collider* self) => ColliderType.PlaneTwoSided;
}
