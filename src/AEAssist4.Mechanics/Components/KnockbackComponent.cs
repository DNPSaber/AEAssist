using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 增强型击退/吸引（KnockbackComponent）组件（零堆分配）：
/// 共享 <see cref="KnockbackComponentBase"/> 核心实现，支持最多 4 并发来源、径向/吸引/定向/左右分裂/反向拉扯、真实安全墙线段阻挡、停墙与作用范围限制。
/// </summary>
public sealed class KnockbackComponent : KnockbackComponentBase
{
    /// <summary>构造增强型击退组件。</summary>
    public KnockbackComponent(
        EncounterModule module,
        uint actionId,
        float distanceYalms,
        bool isRadial = true,
        bool ignoreImmunity = false,
        bool isDrawIn = false,
        float? fixedDirectionRad = null,
        bool isSplitLeftRight = false,
        Vector2? fixedOriginXZ = null,
        SafeWallSegment[]? safeWalls = null,
        bool stopAtWall = false,
        bool stopAfterWall = false,
        float minDistanceYalms = 0f,
        bool isPerpendicularPull = false,
        HazardSpec? scopeShape = null,
        float scopeRectLengthYalms = 0f,
        float scopeRectHalfWidthYalms = 0f)
        : base(
            module,
            actionId,
            distanceYalms,
            isRadial,
            ignoreImmunity,
            isDrawIn,
            fixedDirectionRad,
            isSplitLeftRight,
            fixedOriginXZ,
            safeWalls,
            stopAtWall,
            stopAfterWall,
            minDistanceYalms,
            isPerpendicularPull,
            scopeShape,
            scopeRectLengthYalms,
            scopeRectHalfWidthYalms)
    {
    }

    /// <summary>兼容旧版 <c>hasSafeWall</c>/<c>safeWallDirectionRad</c> 参数的工厂方法。</summary>
    public static KnockbackComponent CreateLegacy(
        EncounterModule module,
        uint actionId,
        float distanceYalms,
        bool isRadial = true,
        bool ignoreImmunity = false,
        bool isDrawIn = false,
        float? fixedDirectionRad = null,
        bool isSplitLeftRight = false,
        bool hasSafeWall = false,
        float safeWallDirectionRad = 0f,
        Vector2? fixedOriginXZ = null)
    {
        SafeWallSegment[]? walls = null;
        if (hasSafeWall)
        {
            var anchor = fixedOriginXZ ?? module.CurrentBounds.CenterXZ;
            var radius = MathF.Max(1f, module.CurrentBounds.HalfWidthOrRadius - ArenaBounds.DefaultPlayerEdgeInsetYalms);
            var normal = MechanicsMath.DirectionFromFacing(safeWallDirectionRad);
            var tangent = new Vector2(-normal.Y, normal.X) * radius;
            var center = anchor + (normal * radius);
            walls = [new SafeWallSegment(center - tangent, center + tangent)];
        }
        return new KnockbackComponent(
            module,
            actionId,
            distanceYalms,
            isRadial,
            ignoreImmunity,
            isDrawIn,
            fixedDirectionRad,
            isSplitLeftRight,
            fixedOriginXZ,
            walls,
            stopAtWall: hasSafeWall);
    }

    /// <summary>是否已配置安全墙阻挡线段。</summary>
    public bool HasSafeWalls => SafeWallCount > 0;
}
