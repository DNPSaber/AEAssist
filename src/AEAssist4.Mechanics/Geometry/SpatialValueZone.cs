using System.Numerics;
using System.Runtime.CompilerServices;

namespace AEAssist4.Mechanics;

/// <summary>通用空间价值区几何形状类型。</summary>
public enum ZoneShapeKind : byte
{
    /// <summary>实心圆盘。</summary>
    Circle = 0,
    /// <summary>圆环。</summary>
    Ring = 1,
    /// <summary>扇形弧段（如近战身位扇区）。</summary>
    ArcSector = 2,
    /// <summary>定向矩形。</summary>
    OrientedRect = 3
}

/// <summary>空间价值区行为标志位（驱动求解器、采样器与执行层，零职业枚举分支）。</summary>
[Flags]
public enum ZoneFlags : ushort
{
    /// <summary>无特殊行为。</summary>
    None = 0,
    /// <summary>在 L0 阶段沿边界均匀采样（捕获窄安全月牙）。</summary>
    SampleBoundaryRing = 1 << 0,
    /// <summary>在 L0 阶段求活跃危险边界与区边界的交点。</summary>
    IntersectActiveHazards = 1 << 1,
    /// <summary>驻留期间抑制额外安全余量（避免无故拉离驻留区）。</summary>
    SuppressExtraClearance = 1 << 2,
    /// <summary>跟踪连续离区时长（供外部决策回锚或重开防抖）。</summary>
    TrackDisplacementTimer = 1 << 3,
    /// <summary>受零 DPS 损失上限约束的软预站位引力。</summary>
    AllowPrePosSoftDrift = 1 << 4,
    /// <summary>仅本地玩家本人拥有的锚点生效。</summary>
    RequireOwnerMatch = 1 << 5,
    /// <summary>权重按 (1 - TrueNorthAvailableWeight) 衰减。</summary>
    RespectTrueNorth = 1 << 6,
    /// <summary>视为高优先级自身驻留锚点（用于弛豫触发与离锚保护判定）。</summary>
    IsPrimarySelfAnchor = 1 << 7,
    /// <summary>驻留期间允许放宽非精确点位目标容差。</summary>
    RelaxNonExactGoal = 1 << 8
}

/// <summary>空间价值区优先级分层。</summary>
public enum ZonePriorityLayer : byte
{
    /// <summary>低优先级软预站位漂移。</summary>
    SoftDrift = 0,
    /// <summary>友方持续增益/减伤地面罩子。</summary>
    PartyBuff = 1,
    /// <summary>近战身位扇区。</summary>
    Positional = 2,
    /// <summary>自身核心驻留锚点。</summary>
    SelfAnchor = 3
}

/// <summary>
/// 通用空间价值区组件（纯值类型、零堆分配）：
/// 统一表达自身施法驻留锚点、友方治疗/减伤阵、近战身位扇区与阶段编排软预站位引力。
/// </summary>
public readonly struct SpatialValueZone
{
    /// <summary>默认边界包含容差（yalms）。</summary>
    public const float DefaultContainToleranceYalms = 0.02f;

    /// <summary>来自职业/副本数据表的不透明标签 ID。</summary>
    public uint ZoneTagId { get; init; }
    /// <summary>中心世界坐标 XZ。</summary>
    public Vector2 CenterXZ { get; init; }
    /// <summary>主参数：半径（Circle/ArcSector）、外半径（Ring）或半宽（OrientedRect）。</summary>
    public float Param1 { get; init; }
    /// <summary>次参数：内半径（Ring/ArcSector）或半长（OrientedRect）。</summary>
    public float Param2 { get; init; }
    /// <summary>朝向弧度（游戏约定 <c>(sin f, cos f)</c>）。</summary>
    public float FacingRad { get; init; }
    /// <summary>扇区半角弧度（仅 ArcSector 有效）。</summary>
    public float HalfAngleRad { get; init; }
    /// <summary>离开区域时的阶跃惩罚代价（yalms 等效）。</summary>
    public float LeaveCliffPenalty { get; init; }
    /// <summary>区域内危险边缘软权重缩放因子（&lt;= 0 视为 1.0）。</summary>
    public float EdgeSoftWeightScale { get; init; }
    /// <summary>区域外线性斜率权重。</summary>
    public float SlopeWeight { get; init; }
    /// <summary>软惩罚上限（0 或非有限值表示不额外封顶）。</summary>
    public float MaxPenaltyCap { get; init; }
    /// <summary>安全视野前瞻时长（秒）。</summary>
    public float SafeHorizonSec { get; init; }
    /// <summary>失效绝对时刻（秒；0 或正无穷表示常驻）。</summary>
    public float ExpireAtSec { get; init; }
    /// <summary>L0 边界圆环采样点数（0 表示不采样）。</summary>
    public byte BoundarySampleCount { get; init; }
    /// <summary>几何形状类别。</summary>
    public ZoneShapeKind Shape { get; init; }
    /// <summary>优先级分层。</summary>
    public ZonePriorityLayer Layer { get; init; }
    /// <summary>行为标志位。</summary>
    public ZoneFlags Flags { get; init; }

    /// <summary>是否处于有效几何状态。</summary>
    public bool IsValid => Param1 > 0.05f && (LeaveCliffPenalty > 0f || SlopeWeight > 0f || Flags != ZoneFlags.None);

    /// <summary>是否为高优先级自身驻留锚点。</summary>
    public bool IsPrimarySelfAnchor => (Flags & ZoneFlags.IsPrimarySelfAnchor) != 0;

    /// <summary>计算点到该区域的符号距离（&lt;= 0 表示位于区域内部）。</summary>
    public float SignedDistance(Vector2 point)
    {
        var delta = point - CenterXZ;
        switch (Shape)
        {
            case ZoneShapeKind.Circle:
                return delta.Length() - Param1;

            case ZoneShapeKind.Ring:
            {
                var d = delta.Length();
                return MathF.Max(d - Param1, Param2 - d);
            }

            case ZoneShapeKind.ArcSector:
            {
                var d = delta.Length();
                var radialSdf = MathF.Max(d - Param1, Param2 - d);
                if (d <= 1e-4f || HalfAngleRad >= MathF.PI - 1e-4f)
                    return radialSdf;

                var fwd = HazardPrimitive.DirectionFromFacing(FacingRad);
                var cos = Math.Clamp(Vector2.Dot(fwd, delta / d), -1f, 1f);
                var angleErr = MathF.Acos(cos) - HalfAngleRad;
                var arcSdf = angleErr * d;
                return MathF.Max(radialSdf, arcSdf);
            }

            case ZoneShapeKind.OrientedRect:
            {
                var fwd = HazardPrimitive.DirectionFromFacing(FacingRad);
                var right = new Vector2(fwd.Y, -fwd.X);
                var localSide = MathF.Abs(Vector2.Dot(delta, right)) - Param1;
                var localFwd = MathF.Abs(Vector2.Dot(delta, fwd)) - Param2;
                var outsideX = MathF.Max(localSide, 0f);
                var outsideZ = MathF.Max(localFwd, 0f);
                return MathF.Sqrt((outsideX * outsideX) + (outsideZ * outsideZ)) + MathF.Min(MathF.Max(localSide, localFwd), 0f);
            }

            default:
                return 0f;
        }
    }

    /// <summary>判断候选点是否落在该价值区内部（含容差）。</summary>
    public bool Contains(Vector2 point, float tolerance = DefaultContainToleranceYalms) =>
        IsValid && SignedDistance(point) <= tolerance;

    /// <summary>判断在给定时刻该价值区是否尚未过期。</summary>
    public bool IsActiveAt(float nowSec) =>
        IsValid && (ExpireAtSec <= 0f || float.IsPositiveInfinity(ExpireAtSec) || nowSec <= ExpireAtSec);

    /// <summary>计算候选点离开该价值区时的加权惩罚（yalms 等效）。</summary>
    public float EvaluateLeavePenalty(Vector2 candidate, float trueNorthWeight, float nowSec)
    {
        if (!IsActiveAt(nowSec))
            return 0f;

        var sdf = SignedDistance(candidate);
        if (sdf <= DefaultContainToleranceYalms)
            return 0f;

        var excess = MathF.Max(0f, sdf);
        var raw = LeaveCliffPenalty + (SlopeWeight * excess);
        if ((Flags & ZoneFlags.RespectTrueNorth) != 0)
            raw *= Math.Clamp(1f - trueNorthWeight, 0f, 1f);
        if (MaxPenaltyCap > 0f && float.IsFinite(MaxPenaltyCap))
            raw = MathF.Min(raw, MaxPenaltyCap);
        return raw;
    }

    /// <summary>创建一个圆形驻留锚点或友方增益区。</summary>
    public static SpatialValueZone CreateCircle(
        uint zoneTagId,
        Vector2 centerXZ,
        float radiusYalms,
        float leaveCliffPenalty,
        ZonePriorityLayer layer,
        ZoneFlags flags,
        float slopeWeight = 0f,
        float maxPenaltyCap = 0f,
        float edgeSoftWeightScale = 1.0f,
        float safeHorizonSec = 0f,
        byte boundarySampleCount = 0,
        float expireAtSec = 0f) => new()
    {
        ZoneTagId = zoneTagId,
        CenterXZ = centerXZ,
        Param1 = MathF.Max(0.1f, radiusYalms),
        LeaveCliffPenalty = MathF.Max(0f, leaveCliffPenalty),
        SlopeWeight = MathF.Max(0f, slopeWeight),
        MaxPenaltyCap = MathF.Max(0f, maxPenaltyCap),
        EdgeSoftWeightScale = edgeSoftWeightScale > 0f ? edgeSoftWeightScale : 1.0f,
        SafeHorizonSec = MathF.Max(0f, safeHorizonSec),
        ExpireAtSec = expireAtSec,
        BoundarySampleCount = boundarySampleCount,
        Shape = ZoneShapeKind.Circle,
        Layer = layer,
        Flags = flags
    };
}

/// <summary>定长 8 槽空间价值区内联缓冲（零堆分配）。</summary>
[InlineArray(8)]
public struct SpatialValueZoneBuffer8
{
    private SpatialValueZone _element0;
}

/// <summary>
/// 固定 8 槽空间价值区集合（纯值类型、零堆分配）：
/// 支持自身驻留锚点、友方增益阵、近战身位扇区与阶段编排软预站位同时并存叠加，彻底消除单槽覆盖缺陷。
/// </summary>
public struct SpatialValueZoneSet
{
    /// <summary>最大并发空间价值区数量。</summary>
    public const int MaxZones = 8;

    private SpatialValueZoneBuffer8 _zones;
    private byte _count;

    /// <summary>空空间价值区集合。</summary>
    public static SpatialValueZoneSet Empty => default;

    /// <summary>当前有效区域数量（0..8）。</summary>
    public readonly int Count => _count;

    /// <summary>是否为空。</summary>
    public readonly bool IsEmpty => _count == 0;

    /// <summary>按索引读取第 <paramref name="index"/> 条价值区。</summary>
    public readonly SpatialValueZone this[int index]
    {
        get
        {
            if ((uint)index >= _count)
                throw new ArgumentOutOfRangeException(nameof(index));
            return _zones[index];
        }
    }

    /// <summary>清空集合。</summary>
    public void Clear() => _count = 0;

    /// <summary>追加一条空间价值区（若与现有标签且同层且中心极近则原地覆盖；满 8 槽时按最低优先级层替换）。</summary>
    public bool TryAdd(in SpatialValueZone zone)
    {
        if (!zone.IsValid)
            return false;

        for (var i = 0; i < _count; i++)
        {
            if (_zones[i].ZoneTagId == zone.ZoneTagId
                && _zones[i].Layer == zone.Layer
                && _zones[i].ZoneTagId != 0u)
            {
                _zones[i] = zone;
                return true;
            }
        }

        if (_count < MaxZones)
        {
            _zones[_count++] = zone;
            return true;
        }

        var lowestIdx = 0;
        var lowestLayer = _zones[0].Layer;
        for (var i = 1; i < MaxZones; i++)
        {
            if (_zones[i].Layer < lowestLayer)
            {
                lowestLayer = _zones[i].Layer;
                lowestIdx = i;
            }
        }

        if (zone.Layer >= lowestLayer)
        {
            _zones[lowestIdx] = zone;
            return true;
        }

        return false;
    }

    /// <summary>按不透明标签查询首个匹配的空间价值区。</summary>
    public readonly bool TryGetByTag(uint zoneTagId, out SpatialValueZone zone)
    {
        if (zoneTagId != 0u)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_zones[i].ZoneTagId == zoneTagId && _zones[i].IsValid)
                {
                    zone = _zones[i];
                    return true;
                }
            }
        }

        zone = default;
        return false;
    }

    /// <summary>查询最高优先级自身驻留锚点（替代分散的 HasActiveLeyLines/ActiveLeyLinesCenterXZ 字段）。</summary>
    public readonly bool TryGetPrimarySelfAnchor(out SpatialValueZone anchor)
    {
        var found = false;
        anchor = default;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (!z.IsValid || !z.IsPrimarySelfAnchor)
                continue;
            if (!found || z.Layer > anchor.Layer || (z.Layer == anchor.Layer && z.LeaveCliffPenalty > anchor.LeaveCliffPenalty))
            {
                anchor = z;
                found = true;
            }
        }

        return found;
    }

    /// <summary>查询任意高优先级增益区（SelfAnchor 或 PartyBuff，按层从高到低）。</summary>
    public readonly bool TryGetHighestPriorityBuffZone(out SpatialValueZone zone)
    {
        var found = false;
        zone = default;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (!z.IsValid || z.Layer is not (ZonePriorityLayer.SelfAnchor or ZonePriorityLayer.PartyBuff))
                continue;
            if (!found || z.Layer > zone.Layer || (z.Layer == zone.Layer && z.LeaveCliffPenalty > zone.LeaveCliffPenalty))
            {
                zone = z;
                found = true;
            }
        }

        return found;
    }

    /// <summary>查询软预站位引力区。</summary>
    public readonly bool TryGetSoftDriftZone(out SpatialValueZone zone)
    {
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (z.IsValid && (z.Flags & ZoneFlags.AllowPrePosSoftDrift) != 0)
            {
                zone = z;
                return true;
            }
        }

        zone = default;
        return false;
    }

    /// <summary>判断候选点是否位于任意启用了 <see cref="ZoneFlags.SuppressExtraClearance"/> 的区域内。</summary>
    public readonly bool IsInsideAnyClearanceSuppressingZone(Vector2 point, float nowSec)
    {
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if ((z.Flags & ZoneFlags.SuppressExtraClearance) != 0 && z.IsActiveAt(nowSec) && z.Contains(point))
                return true;
        }

        return false;
    }

    /// <summary>判断候选点是否位于任意启用了 <see cref="ZoneFlags.RelaxNonExactGoal"/> 的区域内。</summary>
    public readonly bool IsInsideAnyGoalRelaxingZone(Vector2 point, float nowSec)
    {
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if ((z.Flags & ZoneFlags.RelaxNonExactGoal) != 0 && z.IsActiveAt(nowSec) && z.Contains(point))
                return true;
        }

        return false;
    }

    /// <summary>计算候选点在所有激活空间价值区上的最小边缘软权重缩放系数（默认 1.0）。</summary>
    public readonly float ComputeMinEdgeSoftWeightScale(Vector2 point, float nowSec)
    {
        var scale = 1.0f;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (!z.IsActiveAt(nowSec) || z.EdgeSoftWeightScale <= 0f || z.EdgeSoftWeightScale >= scale)
                continue;
            if (z.Contains(point))
                scale = z.EdgeSoftWeightScale;
        }

        return scale;
    }

    /// <summary>判断候选点相对于起点是否离开了任意活跃自身驻留锚点。</summary>
    public readonly bool DidLeaveAnyPrimarySelfAnchor(Vector2 startPos, Vector2 candidatePos, float nowSec)
    {
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (!z.IsPrimarySelfAnchor || !z.IsActiveAt(nowSec))
                continue;
            if (z.Contains(startPos) && !z.Contains(candidatePos))
                return true;
        }

        return false;
    }

    /// <summary>计算候选点在全部活跃价值区下的总离区阶跃与斜率惩罚（可叠加）。</summary>
    public readonly float ComputeTotalLeavePenalty(Vector2 candidate, float trueNorthWeight, float nowSec)
    {
        var total = 0f;
        for (var i = 0; i < _count; i++)
            total += _zones[i].EvaluateLeavePenalty(candidate, trueNorthWeight, nowSec);
        return total;
    }

    /// <summary>仅计算软预站位引力区的有界惩罚。</summary>
    public readonly float ComputeSoftDriftPenalty(Vector2 candidate, float nowSec)
    {
        var total = 0f;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if ((z.Flags & ZoneFlags.AllowPrePosSoftDrift) != 0)
                total += z.EvaluateLeavePenalty(candidate, 0f, nowSec);
        }

        return total;
    }

    /// <summary>计算非软漂移增益锚点/阵地的总离开惩罚（兼容价值场分项统计）。</summary>
    public readonly float ComputeAnchorPenalty(Vector2 candidate, float nowSec)
    {
        var total = 0f;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (z.Layer is ZonePriorityLayer.SelfAnchor or ZonePriorityLayer.PartyBuff)
                total += z.EvaluateLeavePenalty(candidate, 0f, nowSec);
        }

        return total;
    }

    /// <summary>叠加全部活跃价值区对候选点的回拉次梯度。</summary>
    public readonly Vector2 ComputeTotalPullGradient(Vector2 p, float nowSec)
    {
        var grad = Vector2.Zero;
        for (var i = 0; i < _count; i++)
        {
            var z = _zones[i];
            if (!z.IsActiveAt(nowSec))
                continue;
            var sdf = z.SignedDistance(p);
            if (sdf <= 0f)
                continue;
            var diff = p - z.CenterXZ;
            var dist = diff.Length();
            if (dist <= 1e-4f)
                continue;
            var w = z.Layer == ZonePriorityLayer.SoftDrift
                ? MathF.Min(4.0f, MathF.Max(0.5f, z.SlopeWeight))
                : MathF.Min(10.0f, MathF.Max(2.0f, z.LeaveCliffPenalty * 0.25f));
            grad += (diff / dist) * w;
        }

        return grad;
    }
}
