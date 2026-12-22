using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>击退来源运动学模式。</summary>
public enum KnockbackKind : byte
{
    /// <summary>沿固定方向向量平移击退。</summary>
    Directional = 0,
    /// <summary>自击退源点沿径向推开。</summary>
    RadialFromOrigin = 1
}

/// <summary>击退解析逆像安全域计算器（支持定向与径向 + 严格免疫 Buff 上身门控）。</summary>
public readonly struct KnockbackPreImage
{
    /// <summary>亲疏自行 StatusId。</summary>
    public const uint ArmsLengthStatusId = 1209;
    /// <summary>沉稳咏唱 StatusId。</summary>
    public const uint SurecastStatusId = 160;
    /// <summary>原初的解放 StatusId。</summary>
    public const uint InnerStrengthStatusId = 2663;
    /// <summary>超硬化 StatusId。</summary>
    public const uint DiamondbackStatusId = 1722;
    /// <summary>失传坚壁 StatusId。</summary>
    public const uint LostManawallStatusId = 2345;

    /// <summary>击退类型。</summary>
    public KnockbackKind Kind { get; init; }
    /// <summary>径向源点或定向单位推力方向。</summary>
    public Vector2 OriginOrPushDirection { get; init; }
    /// <summary>击退距离（yalms）。</summary>
    public float DistanceYalms { get; init; }
    /// <summary>击退生效时刻（秒）。</summary>
    public float ImpactSec { get; init; }
    /// <summary>窗口结束时刻（秒）。</summary>
    public float EndSec { get; init; }
    /// <summary>是否可被防击退技能免疫。</summary>
    public bool CanBePreventedByAntiKnockback { get; init; }

    /// <summary>创建定向击退解析逆像描述。</summary>
    public static KnockbackPreImage CreateDirectional(Vector2 pushDirection, float distanceYalms, float impactSec,
        float durationSec = 0.5f, bool canBePreventedByAntiKnockback = true)
    {
        var len = pushDirection.Length();
        var unit = len > 1e-6f ? pushDirection / len : new Vector2(0f, 1f);
        return new KnockbackPreImage
        {
            Kind = KnockbackKind.Directional, OriginOrPushDirection = unit,
            DistanceYalms = MathF.Max(0f, distanceYalms), ImpactSec = impactSec,
            EndSec = impactSec + MathF.Max(0.1f, durationSec), CanBePreventedByAntiKnockback = canBePreventedByAntiKnockback
        };
    }

    /// <summary>创建径向击退解析逆像描述。</summary>
    public static KnockbackPreImage CreateRadial(Vector2 sourceOrigin, float distanceYalms, float impactSec,
        float durationSec = 0.5f, bool canBePreventedByAntiKnockback = true) => new()
    {
        Kind = KnockbackKind.RadialFromOrigin, OriginOrPushDirection = sourceOrigin,
        DistanceYalms = distanceYalms, ImpactSec = impactSec,
        EndSec = impactSec + MathF.Max(0.1f, durationSec), CanBePreventedByAntiKnockback = canBePreventedByAntiKnockback
    };

    /// <summary>判断是否属于 5 个防击退免疫状态之一。</summary>
    public static bool IsAntiKnockbackImmunityStatus(uint statusId) =>
        statusId is ArmsLengthStatusId or SurecastStatusId or InnerStrengthStatusId or DiamondbackStatusId or LostManawallStatusId;

    /// <summary>严格免疫门控：仅当真实观测到免疫 Buff 上身且覆盖结算时刻才豁免。</summary>
    public bool IsExemptByImmunity(bool hasObservedImmunityBuff, float observedImmunityRemainingSec, float nowSec) =>
        CanBePreventedByAntiKnockback && hasObservedImmunityBuff &&
        observedImmunityRemainingSec >= MathF.Max(0f, ImpactSec - nowSec);

    /// <summary>计算击退精确落点。</summary>
    public Vector2 ComputeLandingPoint(Vector2 launchPoint)
    {
        if (Kind == KnockbackKind.Directional)
            return launchPoint + (OriginOrPushDirection * DistanceYalms);
        var delta = launchPoint - OriginOrPushDirection;
        var len = delta.Length();
        return launchPoint + ((len > 1e-6f ? delta / len : new Vector2(0f, 1f)) * DistanceYalms);
    }

    /// <summary>计算起跳点相对逆像安全域的有符号距离。</summary>
    public float SignedDistanceToSafePreImage(Vector2 launchPoint, in ArenaBounds arena, float extraMargin = 0f)
    {
        if (arena.IsUnbounded) return float.PositiveInfinity;
        if (Kind == KnockbackKind.Directional)
            return arena.SignedDistanceInside(ComputeLandingPoint(launchPoint), applyPlayerInset: true, extraMargin: extraMargin);
        var effArena = arena.WithInset(arena.PlayerEdgeInsetYalms + extraMargin).WithPlayerEdgeInset(0f);
        return HazardPrimitive.EvaluateRadialKnockbackPreImageSdf(launchPoint, OriginOrPushDirection, DistanceYalms, in effArena);
    }

    /// <summary>将任意起跳点闭式投影至合法起跳逆像安全域内。</summary>
    public Vector2 ProjectToSafeLaunchPoint(Vector2 launchPoint, in ArenaBounds arena, float safetyMarginYalms = 0.25f)
    {
        if (arena.IsUnbounded) return launchPoint;
        if (Kind == KnockbackKind.Directional)
        {
            var pushVec = OriginOrPushDirection * DistanceYalms;
            var safeLanding = arena.ClampInside(launchPoint + pushVec, applyPlayerInset: true, extraMargin: safetyMarginYalms);
            return arena.ClampInside(safeLanding - pushVec, applyPlayerInset: true, extraMargin: 0f);
        }
        var delta = launchPoint - OriginOrPushDirection;
        var len = delta.Length();
        var dir = len > 1e-5f ? delta / len : new Vector2(0f, 1f);
        if (!arena.TryRaycastExit(OriginOrPushDirection, dir, 200f, out var exitDist, out _, applyPlayerInset: true, extraMargin: safetyMarginYalms))
            return arena.ClampInside(OriginOrPushDirection, applyPlayerInset: true, extraMargin: safetyMarginYalms);
        var maxLaunchDist = MathF.Max(0f, exitDist - DistanceYalms);
        return arena.ClampInside(len <= maxLaunchDist ? launchPoint : OriginOrPushDirection + (dir * maxLaunchDist), applyPlayerInset: true, extraMargin: 0f);
    }

    /// <summary>封装为 <see cref="HazardPrimitive"/> 接入求解器。</summary>
    public HazardPrimitive ToHazardPrimitive(in ArenaBounds arena, uint id = 0, float dangerWeight = 2.0f)
    {
        var mode = (Kind, arena.Kind) switch
        {
            (KnockbackKind.Directional, ArenaBoundsKind.Rect) => KnockbackPreImageMode.DirectionalInRect,
            (KnockbackKind.Directional, _) => KnockbackPreImageMode.DirectionalInCircle,
            (KnockbackKind.RadialFromOrigin, ArenaBoundsKind.Rect) => KnockbackPreImageMode.RadialInRect,
            _ => KnockbackPreImageMode.RadialInCircle
        };
        return HazardPrimitive.CreateKnockbackPreImage(mode, OriginOrPushDirection, arena.Center,
            DistanceYalms, MathF.Max(0f, arena.Param1 - arena.PlayerEdgeInsetYalms),
            MathF.Max(0f, arena.Param2 - arena.PlayerEdgeInsetYalms), arena.RotationRadians,
            ImpactSec, EndSec, id, dangerWeight);
    }
}
