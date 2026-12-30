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
    /// <summary>碰场地边缘是否停下（不掉崖出界）。</summary>
    public bool StopAtWall { get; init; }
    /// <summary>穿过安全墙或边界后是否立即终止位移。</summary>
    public bool StopAfterWall { get; init; }
    /// <summary>最小击退距离（yalms）。</summary>
    public float MinDistanceYalms { get; init; }
    /// <summary>安全墙阻挡线段缓冲（最多 8 条）。</summary>
    public SafeWallSegmentBuffer8 SafeWalls { get; init; }
    /// <summary>有效安全墙线段数量（0..8）。</summary>
    public byte SafeWallCount { get; init; }
    /// <summary>可选作用范围限制形状（仅在此形状内受击退影响）。</summary>
    public HazardSpec? ScopeShape { get; init; }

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

        if (preImage.ScopeShape is { } scope && scope.ToPrimitive().SignedDistance(originPlayerPos) > 0f)
        {
            predictedLanding = originPlayerPos;
            clampedLanding = arena.IsUnbounded
                ? originPlayerPos
                : arena.ClampInside(originPlayerPos, applyPlayerInset: true);
            return KnockbackLandingSafety.Safe;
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

        var rawLanding = ComputeEffectiveLandingPoint(
            in preImage,
            originPlayerPos,
            in arena,
            out var clampedBySafeWall,
            out var clampedByArenaWall);
        if (!float.IsFinite(rawLanding.X) || !float.IsFinite(rawLanding.Y))
        {
            predictedLanding = rawLanding;
            clampedLanding = rawLanding;
            return KnockbackLandingSafety.AmbiguousOrigin;
        }

        predictedLanding = rawLanding;
        clampedLanding = arena.IsUnbounded
            ? predictedLanding
            : arena.ClampInside(predictedLanding, applyPlayerInset: true);

        if (!arena.IsUnbounded && !clampedByArenaWall && !(clampedBySafeWall && arena.SignedDistanceInside(predictedLanding, applyPlayerInset: true) >= 0f))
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
        var hasSlideSegment = Vector2.DistanceSquared(originPlayerPos, predictedLanding) > 1e-6f;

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

            if (hasSlideSegment && BlocksTransitDuringKnockback(in h, impactSec))
            {
                var transitSdf = EvaluateTransitMinSdf(in h, originPlayerPos, predictedLanding, impactSec);
                if (!float.IsFinite(transitSdf) || transitSdf < margin)
                    return KnockbackLandingSafety.LandsInHazard;
            }
        }

        return KnockbackLandingSafety.Safe;
    }

    /// <summary>判断危险原语在击退滑行瞬间是否属于不可穿越的持续地面/毒池/屏障危险。</summary>
    internal static bool BlocksTransitDuringKnockback(in HazardPrimitive h, float impactSec)
    {
        if (h.Kind == HazardKind.KnockbackPreImage || h.DangerWeight <= 0f || h.IsInvertedSafeZone)
            return false;
        if (h.EndSec <= impactSec || h.StartSec > impactSec + 0.05f)
            return false;
        if (h.BlocksKnockbackTransit)
            return true;
        if (h.BlinkBarrier.IsDefined && h.BlinkBarrier.EndSec > impactSec && h.BlinkBarrier.StartSec <= impactSec + 0.35f)
            return true;
        return h.StartSec <= impactSec && (h.EndSec - h.StartSec) >= 5.0f;
    }

    /// <summary>计算击退/吸引连续滑行线段 <c>[start, landing]</c> 对持久地面危险的最小有符号距离（零堆分配）。</summary>
    internal static float EvaluateTransitMinSdf(in HazardPrimitive h, Vector2 start, Vector2 landing, float impactSec)
    {
        if (!h.IsMovingOrRotating)
            return HazardSegmentGeometry.ComputeMinSignedDistance(in h, start, landing);

        const float slideDurationSec = 0.35f;
        var minSdf = float.PositiveInfinity;
        for (var k = 0; k <= 2; k++)
        {
            var t = impactSec + (slideDurationSec * (k * 0.5f));
            var projected = h.AtTime(t);
            var sdf = HazardSegmentGeometry.ComputeMinSignedDistance(in projected, start, landing);
            if (!float.IsFinite(sdf))
                return float.NegativeInfinity;
            if (sdf < minSdf)
                minSdf = sdf;
        }
        return minSdf;
    }

    /// <summary>统一计算考虑 <see cref="ScopeShape"/>、<see cref="MinDistanceYalms"/>、<see cref="SafeWalls"/> 与 <see cref="StopAtWall"/>/<see cref="StopAfterWall"/> 的有效击退落点（零堆分配）。</summary>
    internal static Vector2 ComputeEffectiveLandingPoint(
        in KnockbackPreImage preImage,
        Vector2 originPlayerPos,
        in ArenaBounds arena,
        out bool clampedBySafeWall,
        out bool clampedByArenaWall)
    {
        clampedBySafeWall = false;
        clampedByArenaWall = false;
        if (preImage.ScopeShape is { } scope && scope.ToPrimitive().SignedDistance(originPlayerPos) > 0f)
            return originPlayerPos;

        var rawLanding = preImage.ComputeLandingPoint(originPlayerPos);
        if (!float.IsFinite(rawLanding.X) || !float.IsFinite(rawLanding.Y))
            return rawLanding;

        var moveVec = rawLanding - originPlayerPos;
        var moveDist = moveVec.Length();
        if (moveDist > 1e-5f)
        {
            var moveDir = moveVec / moveDist;
            if (preImage.SafeWallCount > 0 && TryRaycastSafeWalls(originPlayerPos, moveDir, moveDist, in preImage, out var wallHitDist))
            {
                var stopDist = preImage.StopAfterWall
                    ? MathF.Min(moveDist, wallHitDist)
                    : MathF.Max(0f, wallHitDist - MathF.Min(ArenaBounds.DefaultPlayerEdgeInsetYalms, wallHitDist));
                rawLanding = originPlayerPos + (moveDir * stopDist);
                moveDist = stopDist;
                clampedBySafeWall = true;
            }

            if ((preImage.StopAtWall || preImage.StopAfterWall) && !arena.IsUnbounded && moveDist > 1e-5f)
            {
                if (arena.TryRaycastExit(originPlayerPos, moveDir, moveDist, out _, out var exitPt, applyPlayerInset: true))
                {
                    rawLanding = exitPt;
                    clampedByArenaWall = true;
                }
                else if (arena.SignedDistanceInside(rawLanding, applyPlayerInset: true) < 0f)
                {
                    rawLanding = arena.ClampInside(rawLanding, applyPlayerInset: true);
                    clampedByArenaWall = true;
                }
            }
        }

        return rawLanding;
    }

    /// <summary>从 <see cref="HazardKind.KnockbackPreImage"/> 原语直接计算击退落点（保留安全墙、停墙与作用范围，供求解器与前瞻规划复用）。</summary>
    public static Vector2 ComputeLandingPointFromPrimitive(in HazardPrimitive kbHazard, Vector2 launchPoint)
    {
        if (kbHazard.Kind != HazardKind.KnockbackPreImage)
            return launchPoint;

        var preImage = kbHazard.ToKnockbackPreImage();
        var arena = kbHazard.PreImageArena;
        if (!arena.IsUnbounded && kbHazard.KnockbackExtras.HasAny)
            return ComputeEffectiveLandingPoint(in preImage, launchPoint, in arena, out _, out _);
        return preImage.ComputeLandingPoint(launchPoint);
    }

    /// <summary>严格免疫门控：仅当真实观测到免疫 Buff 上身且覆盖结算时刻才豁免。</summary>
    public bool IsExemptByImmunity(bool hasObservedImmunityBuff, float observedImmunityRemainingSec, float nowSec) =>
        CanBePreventedByAntiKnockback && hasObservedImmunityBuff &&
        observedImmunityRemainingSec >= MathF.Max(0f, ImpactSec - nowSec);

    /// <summary>计算击退或径向吸引精确落点（负距离径向吸引最多拉至源点，不会反向穿出；遵循 <see cref="MinDistanceYalms"/> 与 <see cref="SafeWalls"/>）。</summary>
    public Vector2 ComputeLandingPoint(Vector2 launchPoint)
    {
        if (ScopeShape is { } scope && scope.ToPrimitive().SignedDistance(launchPoint) > 0f)
            return launchPoint;

        var effDist = DistanceYalms >= 0f
            ? MathF.Max(DistanceYalms, MinDistanceYalms)
            : DistanceYalms;

        Vector2 raw;
        if (Kind == KnockbackKind.Directional)
            raw = launchPoint + (OriginOrPushDirection * effDist);
        else if (Kind == KnockbackKind.SplitLeftRight)
            raw = launchPoint + (ResolveSplitLeftRightDirection(OriginOrPushDirection, ReferenceFacingRad, launchPoint) * effDist);
        else
        {
            var delta = launchPoint - OriginOrPushDirection;
            var len = delta.Length();
            if (effDist < 0f)
            {
                var pullDist = -effDist;
                raw = len <= pullDist || len < 1e-6f
                    ? OriginOrPushDirection
                    : launchPoint - ((delta / len) * pullDist);
            }
            else
            {
                raw = launchPoint + ((len > 1e-6f ? delta / len : new Vector2(0f, 1f)) * effDist);
            }
        }

        if (SafeWallCount > 0)
        {
            var move = raw - launchPoint;
            var dist = move.Length();
            if (dist > 1e-5f)
            {
                var dir = move / dist;
                if (TryRaycastSafeWalls(launchPoint, dir, dist, in this, out var hitDist))
                {
                    var stopDist = StopAfterWall
                        ? MathF.Min(dist, hitDist)
                        : MathF.Max(0f, hitDist - MathF.Min(ArenaBounds.DefaultPlayerEdgeInsetYalms, hitDist));
                    return launchPoint + (dir * stopDist);
                }
            }
        }

        return raw;
    }

    /// <summary>尝试与安全墙线段缓冲求最近正向交点距离（零堆分配）。</summary>
    public static bool TryRaycastSafeWalls(
        Vector2 origin,
        Vector2 dirUnit,
        float maxDistance,
        in KnockbackPreImage preImage,
        out float hitDistance)
    {
        hitDistance = 0f;
        var count = Math.Min(preImage.SafeWallCount, (byte)8);
        if (count == 0 || maxDistance <= 0f)
            return false;

        var walls = preImage.SafeWalls;
        var hasHit = false;
        var bestT = maxDistance;
        for (var i = 0; i < count; i++)
        {
            var w = walls[i];
            var ab = w.B - w.A;
            var denom = (dirUnit.X * ab.Y) - (dirUnit.Y * ab.X);
            if (MathF.Abs(denom) < 1e-7f)
                continue;

            var oa = w.A - origin;
            var t = ((oa.X * ab.Y) - (oa.Y * ab.X)) / denom;
            var u = ((oa.X * dirUnit.Y) - (oa.Y * dirUnit.X)) / denom;
            if (t >= 0f && t <= bestT && u >= -1e-4f && u <= 1f + 1e-4f)
            {
                bestT = t;
                hasHit = true;
            }
        }

        if (hasHit)
            hitDistance = bestT;
        return hasHit;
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
        if (HazardPrimitive.IsDisjointMultiPartArena(in arena))
        {
            var effArena = arena.WithInset(arena.PlayerEdgeInsetYalms).WithPlayerEdgeInset(0f);
            return HazardPrimitive.ProjectDisjointMultiPartRadialKnockback(
                launchPoint, OriginOrPushDirection, dir, DistanceYalms, in effArena, safetyMarginYalms);
        }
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
        var hasExactArena = arena.Kind is ArenaBoundsKind.Composite or ArenaBoundsKind.ConvexPolygon or ArenaBoundsKind.ComplexPolygon;
        var prim = HazardPrimitive.CreateKnockbackPreImage(mode, OriginOrPushDirection, arena.Center,
            DistanceYalms, MathF.Max(0f, arena.Param1 - arena.PlayerEdgeInsetYalms),
            MathF.Max(0f, arena.Param2 - arena.PlayerEdgeInsetYalms), facing,
            ImpactSec, EndSec, id, dangerWeight);
        var extras = new KnockbackPreImageExtras
        {
            SafeWalls = SafeWalls,
            SafeWallCount = Math.Min(SafeWallCount, (byte)8),
            StopAtWall = StopAtWall,
            StopAfterWall = StopAfterWall,
            MinDistanceYalms = MathF.Max(0f, MinDistanceYalms),
            ScopeShape = ScopeShape
        };
        return hasExactArena || Kind == KnockbackKind.SplitLeftRight || extras.HasAny
            ? prim with { PreImageArena = arena, KnockbackExtras = extras }
            : prim;
    }
}
