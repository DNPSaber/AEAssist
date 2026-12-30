using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>
/// 增强型击退/吸引（KnockbackComponent）组件（零堆分配）：
/// 支持最多 4 并发来源、径向/吸引/定向/左右分裂/反向拉扯、真实安全墙线段阻挡、停墙与作用范围限制。
/// </summary>
public sealed class KnockbackComponent : EncounterComponent
{
    private readonly Knockback _inner;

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
        : base(module)
    {
        _inner = new Knockback(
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
            scopeRectHalfWidthYalms);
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

    /// <summary>触发动作 ID。</summary>
    public uint ActionId => _inner.ActionId;
    /// <summary>是否为左右分裂定向击退。</summary>
    public bool IsSplitLeftRight => _inner.IsSplitLeftRight;
    /// <summary>是否已配置安全墙阻挡线段。</summary>
    public bool HasSafeWalls => _inner.SafeWallCount > 0;
    /// <summary>已配置安全墙线段数量（0..8）。</summary>
    public int SafeWallCount => _inner.SafeWallCount;
    /// <summary>碰场地边缘是否停下。</summary>
    public bool StopAtWall => _inner.StopAtWall;
    /// <summary>穿过墙体后是否立刻终止。</summary>
    public bool StopAfterWall => _inner.StopAfterWall;
    /// <summary>最小击退距离（yalms）。</summary>
    public float MinDistanceYalms => _inner.MinDistanceYalms;
    /// <summary>当前活跃击退来源数量。</summary>
    public int ActiveSourceCount => _inner.ActiveSourceCount;

    /// <summary>动态更新安全墙阻挡线段列表（最多 8 条，零堆分配）。</summary>
    public void SetSafeWalls(ReadOnlySpan<SafeWallSegment> segments) => _inner.SetSafeWalls(segments);
    /// <summary>清空安全墙阻挡线段。</summary>
    public void ClearSafeWalls() => _inner.ClearSafeWalls();

    /// <inheritdoc />
    public override void Reset() => _inner.Reset();
    /// <inheritdoc />
    public override void RegisterOwnedIds(IMechanicSink sink) => _inner.RegisterOwnedIds(sink);
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastStarted(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastFinished(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => _inner.OnCastCancelled(in caster, in cast, nowSec);
    /// <inheritdoc />
    public override void OnActorDeath(in EncounterActor actor, float nowSec) => _inner.OnActorDeath(in actor, nowSec);
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => _inner.OnActorDestroyed(in actor, nowSec);
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world) => _inner.Update(in world);
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
}
