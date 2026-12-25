using System.Numerics;

namespace AEAssist4.Mechanics;

/// <summary>击退来源运动学模式。</summary>
public enum KnockbackKind : byte
{
    /// <summary>沿固定方向向量平移击退。</summary>
    Directional = 0,
    /// <summary>自击退源点沿径向推开。</summary>
    RadialFromOrigin = 1,
    /// <summary>左右分裂定向击退（以 <see cref="KnockbackPreImage.OriginOrPushDirection"/> 与 <see cref="KnockbackPreImage.ReferenceFacingRad"/> 为分界线，两半平面各推向 +90° / -90°）。</summary>
    SplitLeftRight = 2
}

/// <summary>玩家针对当前击退机制的免疫状态分级。</summary>
public enum KnockbackImmunityState : byte
{
    /// <summary>未持有防击退状态（可被防击退免疫）。</summary>
    NotImmune = 0,
    /// <summary>持有防击退状态且持续时间覆盖击退结算。</summary>
    ImmuneCovered = 1,
    /// <summary>持有防击退状态但将在击退结算前过期。</summary>
    ImmunityExpiringBeforeImpact = 2,
    /// <summary>无视防击退免疫的强制击退。</summary>
    Unblockable = 3
}

/// <summary>击退预测落点安全性分级。</summary>
public enum KnockbackLandingSafety : byte
{
    /// <summary>落点位于场地内且无并发危险。</summary>
    Safe = 0,
    /// <summary>落点超出场地边界（掉崖或触碰即死墙）。</summary>
    OutOfBounds = 1,
    /// <summary>落点位于活跃危险区或毒池内。</summary>
    LandsInHazard = 2,
    /// <summary>玩家几乎与径向击退原点重合，推开方向不稳定。</summary>
    AmbiguousOrigin = 3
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
    /// <summary>死斗（战士防击退）StatusId。</summary>
    public const uint HolmgangStatusId = 409;
    /// <summary>径向击退原点重合判定半径（yalms）。</summary>
    public const float AmbiguousRadialOriginRadiusYalms = 0.15f;

    /// <summary>击退类型。</summary>
    public KnockbackKind Kind { get; init; }
    /// <summary>径向源点或定向单位推力方向。</summary>
    public Vector2 OriginOrPushDirection { get; init; }
    /// <summary>左右分裂击退的参考分界朝向弧度（仅 <see cref="KnockbackKind.SplitLeftRight"/> 有效）。</summary>
    public float ReferenceFacingRad { get; init; }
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

    /// <summary>创建左右分裂定向击退解析逆像描述（如 D123 <c>ElectrifyingFlight</c> 47022）。</summary>
    public static KnockbackPreImage CreateSplitLeftRight(Vector2 lineOrigin, float referenceFacingRad, float distanceYalms, float impactSec,
        float durationSec = 0.5f, bool canBePreventedByAntiKnockback = true) => new()
    {
        Kind = KnockbackKind.SplitLeftRight, OriginOrPushDirection = lineOrigin,
        ReferenceFacingRad = referenceFacingRad,
        DistanceYalms = MathF.Max(0f, distanceYalms), ImpactSec = impactSec,
        EndSec = impactSec + MathF.Max(0.1f, durationSec), CanBePreventedByAntiKnockback = canBePreventedByAntiKnockback
    };

    /// <summary>根据分界线与起跳点计算左右分裂击退的单位推力方向（+90° 半平面推 +90°，-90° 半平面推 -90°）。</summary>
    public static Vector2 ResolveSplitLeftRightDirection(Vector2 lineOrigin, float referenceFacingRad, Vector2 launchPoint)
    {
        var dirPlus90 = MechanicsMath.DirectionFromFacing(referenceFacingRad + (MathF.PI * 0.5f));
        return Vector2.Dot(launchPoint - lineOrigin, dirPlus90) >= 0f ? dirPlus90 : -dirPlus90;
    }

    /// <summary>判断是否属于 6 个防击退免疫状态之一（含战士死斗 409）。</summary>
    public static bool IsAntiKnockbackImmunityStatus(uint statusId) =>
        statusId is ArmsLengthStatusId or SurecastStatusId or InnerStrengthStatusId or DiamondbackStatusId or LostManawallStatusId or HolmgangStatusId;

    /// <summary>评估玩家针对当前击退机制的 4 态防击退免疫状态（纯计算、零堆分配）。</summary>
    public static KnockbackImmunityState EvaluateImmunityState(
        bool immuneCanNegate,
        bool hasImmunityBuff,
        float immunityRemainingSec,
        float kbRemainingSec,
        float latencyBufferSec = 0.30f)
    {
        if (!immuneCanNegate)
            return KnockbackImmunityState.Unblockable;
        if (!hasImmunityBuff)
            return KnockbackImmunityState.NotImmune;

        var neededSec = MathF.Max(0f, kbRemainingSec) + MathF.Max(0f, latencyBufferSec);
        return immunityRemainingSec >= neededSec
            ? KnockbackImmunityState.ImmuneCovered
            : KnockbackImmunityState.ImmunityExpiringBeforeImpact;
    }

    /// <summary>评估运动学击退规约的预测落点与安全性（支持径向推开/吸引、定向击退、出界与并发危险校验，零堆分配）。</summary>
    public static KnockbackLandingSafety EvaluateLandingSafety(
        in KinematicsSpec kb,
        Vector2 originPlayerPos,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        double nowSec,
        out Vector2 predictedLanding,
        out Vector2 clampedLanding,
        float safetyMarginYalms = 0.25f)
    {
        var preImage = kb.ToKnockbackPreImage();
        return EvaluateLandingSafety(
            in preImage,
            originPlayerPos,
            in arena,
            hazards,
            nowSec,
            out predictedLanding,
            out clampedLanding,
            safetyMarginYalms);
    }

    /// <summary>评估击退解析逆像的预测落点与安全性（零堆分配）。</summary>
    public static KnockbackLandingSafety EvaluateLandingSafety(
        in KnockbackPreImage preImage,
        Vector2 originPlayerPos,
        in ArenaBounds arena,
        ReadOnlySpan<HazardPrimitive> hazards,
        double nowSec,
        out Vector2 predictedLanding,
        out Vector2 clampedLanding,
        float safetyMarginYalms = 0.25f)
    {
        if (!float.IsFinite(originPlayerPos.X) || !float.IsFinite(originPlayerPos.Y)
            || !float.IsFinite(preImage.DistanceYalms)
            || !float.IsFinite(preImage.OriginOrPushDirection.X) || !float.IsFinite(preImage.OriginOrPushDirection.Y))
        {
            predictedLanding = originPlayerPos;
            clampedLanding = originPlayerPos;
            return KnockbackLandingSafety.AmbiguousOrigin;
        }

        if (preImage.Kind == KnockbackKind.RadialFromOrigin
            && preImage.DistanceYalms > 0f
            && Vector2.DistanceSquared(originPlayerPos, preImage.OriginOrPushDirection)
                < AmbiguousRadialOriginRadiusYalms * AmbiguousRadialOriginRadiusYalms)
        {
            predictedLanding = originPlayerPos;
            clampedLanding = arena.IsUnbounded
                ? originPlayerPos
                : arena.ClampInside(originPlayerPos, applyPlayerInset: true);
            return KnockbackLandingSafety.AmbiguousOrigin;
        }

        predictedLanding = preImage.ComputeLandingPoint(originPlayerPos);
        if (!float.IsFinite(predictedLanding.X) || !float.IsFinite(predictedLanding.Y))
        {
            clampedLanding = predictedLanding;
            return KnockbackLandingSafety.AmbiguousOrigin;
        }

        clampedLanding = arena.IsUnbounded
            ? predictedLanding
            : arena.ClampInside(predictedLanding, applyPlayerInset: true);

        if (!arena.IsUnbounded)
        {
            var arenaSdf = arena.SignedDistanceInside(predictedLanding, applyPlayerInset: true);
            if (!float.IsFinite(arenaSdf) || arenaSdf < 0f)
                return KnockbackLandingSafety.OutOfBounds;
        }

        var nowF = (float)nowSec;
        var impactSec = MathF.Max(nowF, preImage.ImpactSec);
        var winStart = MathF.Max(nowF, impactSec - 0.10f);
        var winEnd = impactSec + 0.60f;
        var margin = MathF.Max(0f, safetyMarginYalms);

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f)
                continue;
            if (h.EndSec <= winStart || h.StartSec > winEnd)
                continue;

            var hs = MathF.Max(winStart, h.StartSec);
            var he = MathF.Min(winEnd, h.EndSec);
            if (!HazardSweep.IsPointSafeAcross(in h, predictedLanding, hs, he, margin, margin))
                return KnockbackLandingSafety.LandsInHazard;
        }

        return KnockbackLandingSafety.Safe;
    }

    /// <summary>从 <see cref="HazardKind.KnockbackPreImage"/> 原语直接计算击退落点（供求解器与前瞻规划复用）。</summary>
    public static Vector2 ComputeLandingPointFromPrimitive(in HazardPrimitive kbHazard, Vector2 launchPoint)
    {
        if (kbHazard.Kind != HazardKind.KnockbackPreImage)
            return launchPoint;

        return kbHazard.KnockbackMode switch
        {
            KnockbackPreImageMode.DirectionalInCircle or KnockbackPreImageMode.DirectionalInRect
                => CreateDirectional(kbHazard.Origin, kbHazard.Param1, kbHazard.StartSec).ComputeLandingPoint(launchPoint),
            KnockbackPreImageMode.SplitLeftRight
                => CreateSplitLeftRight(kbHazard.Origin, kbHazard.FacingRadians, kbHazard.Param1, kbHazard.StartSec).ComputeLandingPoint(launchPoint),
            _ => CreateRadial(kbHazard.Origin, kbHazard.Param1, kbHazard.StartSec).ComputeLandingPoint(launchPoint)
        };
    }

    /// <summary>严格免疫门控：仅当真实观测到免疫 Buff 上身且覆盖结算时刻才豁免。</summary>
    public bool IsExemptByImmunity(bool hasObservedImmunityBuff, float observedImmunityRemainingSec, float nowSec) =>
        CanBePreventedByAntiKnockback && hasObservedImmunityBuff &&
        observedImmunityRemainingSec >= MathF.Max(0f, ImpactSec - nowSec);

    /// <summary>计算击退或径向吸引精确落点（负距离径向吸引最多拉至源点，不会反向穿出）。</summary>
    public Vector2 ComputeLandingPoint(Vector2 launchPoint)
    {
        if (Kind == KnockbackKind.Directional)
            return launchPoint + (OriginOrPushDirection * DistanceYalms);
        if (Kind == KnockbackKind.SplitLeftRight)
            return launchPoint + (ResolveSplitLeftRightDirection(OriginOrPushDirection, ReferenceFacingRad, launchPoint) * DistanceYalms);
        var delta = launchPoint - OriginOrPushDirection;
        var len = delta.Length();
        if (DistanceYalms < 0f)
        {
            var pullDist = -DistanceYalms;
            return len <= pullDist || len < 1e-6f
                ? OriginOrPushDirection
                : launchPoint - ((delta / len) * pullDist);
        }
        return launchPoint + ((len > 1e-6f ? delta / len : new Vector2(0f, 1f)) * DistanceYalms);
    }

    /// <summary>计算起跳点相对逆像安全域的有符号距离。</summary>
    public float SignedDistanceToSafePreImage(Vector2 launchPoint, in ArenaBounds arena, float extraMargin = 0f)
    {
        if (arena.IsUnbounded) return float.PositiveInfinity;
        if (Kind is KnockbackKind.Directional or KnockbackKind.SplitLeftRight)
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
        if (Kind == KnockbackKind.SplitLeftRight)
        {
            var pushVec = ResolveSplitLeftRightDirection(OriginOrPushDirection, ReferenceFacingRad, launchPoint) * DistanceYalms;
            var safeLanding = arena.ClampInside(launchPoint + pushVec, applyPlayerInset: true, extraMargin: safetyMarginYalms);
            return arena.ClampInside(safeLanding - pushVec, applyPlayerInset: true, extraMargin: 0f);
        }
        if (DistanceYalms < 0f)
        {
            var landing = ComputeLandingPoint(launchPoint);
            if (arena.SignedDistanceInside(landing, applyPlayerInset: true, extraMargin: safetyMarginYalms) >= 0f)
                return arena.ClampInside(launchPoint, applyPlayerInset: true, extraMargin: 0f);
            return arena.ClampInside(arena.Center, applyPlayerInset: true, extraMargin: safetyMarginYalms);
        }
        var delta = launchPoint - OriginOrPushDirection;
        var len = delta.Length();
        var dir = len > 1e-5f ? delta / len : new Vector2(0f, 1f);
        var maxRayDist = HazardPrimitive.ComputeRaycastMaxDistance(in arena, OriginOrPushDirection, DistanceYalms);
        if (!arena.TryRaycastExit(OriginOrPushDirection, dir, maxRayDist, out var exitDist, out _, applyPlayerInset: true, extraMargin: safetyMarginYalms))
            return arena.ClampInside(OriginOrPushDirection, applyPlayerInset: true, extraMargin: safetyMarginYalms);
        var maxLaunchDist = MathF.Max(0f, exitDist - DistanceYalms);
        return arena.ClampInside(len <= maxLaunchDist ? launchPoint : OriginOrPushDirection + (dir * maxLaunchDist), applyPlayerInset: true, extraMargin: 0f);
    }

    /// <summary>封装为 <see cref="HazardPrimitive"/> 接入求解器（无损保留 Composite/ConvexPolygon 场地与左右分裂模式）。</summary>
    public HazardPrimitive ToHazardPrimitive(in ArenaBounds arena, uint id = 0, float dangerWeight = 2.0f)
    {
        var mode = Kind == KnockbackKind.SplitLeftRight
            ? KnockbackPreImageMode.SplitLeftRight
            : (Kind, arena.Kind) switch
            {
                (KnockbackKind.Directional, ArenaBoundsKind.Rect) => KnockbackPreImageMode.DirectionalInRect,
                (KnockbackKind.Directional, _) => KnockbackPreImageMode.DirectionalInCircle,
                (KnockbackKind.RadialFromOrigin, ArenaBoundsKind.Rect) => KnockbackPreImageMode.RadialInRect,
                _ => KnockbackPreImageMode.RadialInCircle
            };

        var facing = Kind == KnockbackKind.SplitLeftRight ? ReferenceFacingRad : arena.RotationRadians;
        var hasExactArena = arena.Kind is ArenaBoundsKind.Composite or ArenaBoundsKind.ConvexPolygon;
        var prim = HazardPrimitive.CreateKnockbackPreImage(mode, OriginOrPushDirection, arena.Center,
            DistanceYalms, MathF.Max(0f, arena.Param1 - arena.PlayerEdgeInsetYalms),
            MathF.Max(0f, arena.Param2 - arena.PlayerEdgeInsetYalms), facing,
            ImpactSec, EndSec, id, dangerWeight);
        return hasExactArena || Kind == KnockbackKind.SplitLeftRight
            ? prim with { PreImageArena = arena }
            : prim;
    }
}
