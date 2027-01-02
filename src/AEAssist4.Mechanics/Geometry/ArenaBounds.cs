using System.Collections.Immutable;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>场地边界形状类别。</summary>
public enum ArenaBoundsKind : byte
{
    /// <summary>无固定场地边界（例如迷宫走廊）。</summary>
    Unbounded = 0,
    /// <summary>圆形场地。</summary>
    Circle = 1,
    /// <summary>可旋转矩形场地。</summary>
    Rect = 2,
    /// <summary>凸多边形场地。</summary>
    ConvexPolygon = 3,
    /// <summary>组合场地（外边界减去若干内部挖空洞）。</summary>
    Composite = 4,
    /// <summary>预烘焙复杂多边形场地（支持多外轮廓、多孔洞、凹多边形及 &gt;8 顶点）。</summary>
    ComplexPolygon = 5
}

/// <summary>统一可行走域查询接口。</summary>
public interface IWalkableDomain
{
    /// <summary>判断玩家在给定时刻立于 <paramref name="point"/> 是否合法可行走。</summary>
    bool ContainsWalkable(Vector2 point, float nowSec, float extraMargin = 0f);

    /// <summary>将任意点投影到最近合法可行走位置。</summary>
    Vector2 ClampWalkable(Vector2 point, float nowSec, float extraMargin = 0f);

    /// <summary>查询包围盒；若无固定边界则以 <paramref name="fallbackCenter"/> 为中心外扩返回。</summary>
    void GetSearchAabb(Vector2 fallbackCenter, float fallbackHalfExtent, out Vector2 min, out Vector2 max);
}

/// <summary>
/// 统一场地边界不可变值描述，支持圆形、旋转矩形、凸多边形与带洞组合场地。
/// </summary>
public readonly struct ArenaBounds : IWalkableDomain
{
    /// <summary>FFXIV 玩家角色与场地边缘碰撞的默认内缩半径（yalms）。</summary>
    public const float DefaultPlayerEdgeInsetYalms = 0.5f;

    private readonly ImmutableArray<Vector2> _vertices;
    private readonly ImmutableArray<ArenaBounds> _holes;
    private readonly ComplexPolygonArena? _complexPolygon;

    private ArenaBounds(
        ArenaBoundsKind kind,
        Vector2 center,
        float param1,
        float param2,
        float rotationRadians,
        float playerEdgeInsetYalms,
        ImmutableArray<Vector2> vertices,
        ImmutableArray<ArenaBounds> holes,
        ComplexPolygonArena? complexPolygon = null)
    {
        Kind = kind;
        Center = center;
        Param1 = param1;
        Param2 = param2;
        RotationRadians = rotationRadians;
        PlayerEdgeInsetYalms = playerEdgeInsetYalms;
        _vertices = vertices;
        _holes = holes;
        _complexPolygon = complexPolygon;
    }

    /// <summary>场地边界形状类别。</summary>
    public ArenaBoundsKind Kind { get; }

    /// <summary>场地中心（X, Z）。</summary>
    public Vector2 Center { get; }

    /// <summary>圆形半径或矩形半宽。</summary>
    public float Param1 { get; }

    /// <summary>矩形半长。</summary>
    public float Param2 { get; }

    /// <summary>旋转矩形朝向（弧度）。</summary>
    public float RotationRadians { get; }

    /// <summary>玩家碰撞边界内缩量（默认 0.5y）。</summary>
    public float PlayerEdgeInsetYalms { get; }

    /// <summary>凸多边形顶点。</summary>
    public ImmutableArray<Vector2> Vertices => _vertices.IsDefault ? ImmutableArray<Vector2>.Empty : _vertices;

    /// <summary>组合场地内部洞列表（索引 0 为外轮廓）。</summary>
    public ImmutableArray<ArenaBounds> Holes => _holes.IsDefault ? ImmutableArray<ArenaBounds>.Empty : _holes;

    /// <summary>预烘焙复杂多边形几何实例（仅 <see cref="ArenaBoundsKind.ComplexPolygon"/> 有效）。</summary>
    public ComplexPolygonArena? ComplexPolygon => _complexPolygon;

    /// <summary>是否为无界域。</summary>
    public bool IsUnbounded => Kind == ArenaBoundsKind.Unbounded;

    /// <summary>创建无固定边界的场地描述。</summary>
    public static ArenaBounds CreateUnbounded() =>
        new(ArenaBoundsKind.Unbounded, Vector2.Zero, 0f, 0f, 0f, 0f, default, default);

    /// <summary>创建圆形场地。</summary>
    public static ArenaBounds CreateCircle(
        Vector2 center,
        float radiusYalms,
        float playerEdgeInsetYalms = DefaultPlayerEdgeInsetYalms) =>
        new(ArenaBoundsKind.Circle, center, MathF.Max(0f, radiusYalms), 0f, 0f,
            MathF.Max(0f, playerEdgeInsetYalms), default, default);

    /// <summary>创建可旋转矩形场地。</summary>
    public static ArenaBounds CreateRect(
        Vector2 center,
        float halfWidthYalms,
        float halfLengthYalms,
        float rotationRadians = 0f,
        float playerEdgeInsetYalms = DefaultPlayerEdgeInsetYalms) =>
        new(ArenaBoundsKind.Rect, center, MathF.Max(0f, halfWidthYalms), MathF.Max(0f, halfLengthYalms),
            rotationRadians, MathF.Max(0f, playerEdgeInsetYalms), default, default);

    /// <summary>创建凸多边形场地（自动规范化为逆时针顺序）。</summary>
    public static ArenaBounds CreateConvexPolygon(
        ReadOnlySpan<Vector2> vertices,
        float playerEdgeInsetYalms = DefaultPlayerEdgeInsetYalms)
    {
        if (vertices.Length < 3)
            return CreateUnbounded();

        var centroid = Vector2.Zero;
        for (var i = 0; i < vertices.Length; i++)
            centroid += vertices[i];
        centroid /= vertices.Length;

        var copy = new Vector2[vertices.Length];
        vertices.CopyTo(copy);

        var signedArea2 = 0f;
        for (var i = 0; i < copy.Length; i++)
        {
            var a = copy[i];
            var b = copy[(i + 1) % copy.Length];
            signedArea2 += (a.X * b.Y) - (b.X * a.Y);
        }

        if (signedArea2 < 0f)
            Array.Reverse(copy);

        var maxRadius = PolygonGeometry.ComputeBoundingRadius(centroid, copy);
        return new ArenaBounds(ArenaBoundsKind.ConvexPolygon, centroid, maxRadius, 0f, 0f,
            MathF.Max(0f, playerEdgeInsetYalms), ImmutableArray.Create(copy), default);
    }

    /// <summary>创建带内部挖空区域的组合场地。</summary>
    public static ArenaBounds CreateComposite(
        ArenaBounds outer,
        ReadOnlySpan<ArenaBounds> holes,
        float? overrideEdgeInsetYalms = null)
    {
        var inset = overrideEdgeInsetYalms is { } v ? MathF.Max(0f, v) : outer.PlayerEdgeInsetYalms;
        var builder = ImmutableArray.CreateBuilder<ArenaBounds>(holes.Length + 1);
        builder.Add(outer.WithPlayerEdgeInset(inset));
        for (var i = 0; i < holes.Length; i++)
            builder.Add(holes[i]);

        return new ArenaBounds(ArenaBoundsKind.Composite, outer.Center, outer.Param1, outer.Param2,
            outer.RotationRadians, inset, default, builder.MoveToImmutable());
    }

    /// <summary>创建基于预烘焙 <see cref="ComplexPolygonArena"/> 的复杂多边形场地（支持多外轮廓、多孔洞与凹多边形）。</summary>
    public static ArenaBounds CreateComplexPolygon(
        ComplexPolygonArena complexPolygon,
        float playerEdgeInsetYalms = DefaultPlayerEdgeInsetYalms)
    {
        ArgumentNullException.ThrowIfNull(complexPolygon);
        var maxRadius = MathF.Max(
            Vector2.Distance(complexPolygon.Centroid, complexPolygon.Min),
            Vector2.Distance(complexPolygon.Centroid, complexPolygon.Max));
        return new ArenaBounds(ArenaBoundsKind.ComplexPolygon, complexPolygon.Centroid, maxRadius, 0f, 0f,
            MathF.Max(0f, playerEdgeInsetYalms), default, default, complexPolygon);
    }

    /// <summary>返回调整玩家边缘内缩后的副本。</summary>
    public ArenaBounds WithPlayerEdgeInset(float playerEdgeInsetYalms) =>
        new(Kind, Center, Param1, Param2, RotationRadians, MathF.Max(0f, playerEdgeInsetYalms), _vertices, _holes, _complexPolygon);

    /// <summary>返回整体内缩（正值）或外扩（负值）后的等效场地边界。</summary>
    public ArenaBounds WithInset(float insetDeltaYalms) =>
        Kind switch
        {
            ArenaBoundsKind.Circle => new(Kind, Center, MathF.Max(0f, Param1 - insetDeltaYalms), 0f, 0f, PlayerEdgeInsetYalms, default, default),
            ArenaBoundsKind.Rect => new(Kind, Center, MathF.Max(0f, Param1 - insetDeltaYalms), MathF.Max(0f, Param2 - insetDeltaYalms), RotationRadians, PlayerEdgeInsetYalms, default, default),
            _ => WithPlayerEdgeInset(MathF.Max(0f, PlayerEdgeInsetYalms + insetDeltaYalms))
        };

    /// <summary>精确有符号距离：正值在场地内，负值在场地外。</summary>
    public float SignedDistanceInside(Vector2 point, bool applyPlayerInset = true, float extraMargin = 0f)
    {
        var inset = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        return Kind switch
        {
            ArenaBoundsKind.Unbounded => float.PositiveInfinity,
            ArenaBoundsKind.Circle => (Param1 - inset) - Vector2.Distance(point, Center),
            ArenaBoundsKind.Rect => SignedDistanceInsideRect(point, inset),
            ArenaBoundsKind.ConvexPolygon => SignedDistanceInsidePolygon(point, inset),
            ArenaBoundsKind.Composite => SignedDistanceInsideComposite(point, applyPlayerInset, extraMargin),
            ArenaBoundsKind.ComplexPolygon => _complexPolygon is not null ? _complexPolygon.SignedDistance(point, inset) : float.PositiveInfinity,
            _ => float.PositiveInfinity
        };
    }

    /// <summary>判断玩家站立点是否在可行走场地内。</summary>
    public bool ContainsPlayer(Vector2 point, float extraMargin = 0f) =>
        SignedDistanceInside(point, applyPlayerInset: true, extraMargin: extraMargin) >= 0f;

    /// <summary>判断 0y 质点是否在原始场地几何内。</summary>
    public bool ContainsRawPoint(Vector2 point) =>
        SignedDistanceInside(point, applyPlayerInset: false, extraMargin: 0f) >= 0f;

    /// <summary>将点投影到场地合法区域内。</summary>
    public Vector2 ClampInside(Vector2 point, bool applyPlayerInset = true, float extraMargin = 0f)
    {
        var inset = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        return Kind switch
        {
            ArenaBoundsKind.Unbounded => point,
            ArenaBoundsKind.Circle => ClampInsideCircle(point, inset),
            ArenaBoundsKind.Rect => ClampInsideRect(point, inset),
            ArenaBoundsKind.ConvexPolygon => SignedDistanceInsidePolygon(point, inset) >= 0f ? point : ClampInsidePolygon(point, inset),
            ArenaBoundsKind.Composite => ClampInsideComposite(point, applyPlayerInset, extraMargin),
            ArenaBoundsKind.ComplexPolygon => _complexPolygon is not null ? _complexPolygon.Clamp(point, inset) : point,
            _ => point
        };
    }

    /// <summary>将点投影到最近场地边界上。</summary>
    public Vector2 ProjectToBoundary(Vector2 point, bool applyPlayerInset = true, float extraMargin = 0f)
    {
        var inset = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        switch (Kind)
        {
            case ArenaBoundsKind.Circle:
            {
                var effRadius = MathF.Max(0f, Param1 - inset);
                var delta = point - Center;
                var len = delta.Length();
                return len < 1e-6f ? Center + new Vector2(effRadius, 0f) : Center + (delta * (effRadius / len));
            }
            case ArenaBoundsKind.Rect:
            {
                ToRectLocal(point, out var forward, out var side);
                var effW = MathF.Max(0f, Param1 - inset);
                var effL = MathF.Max(0f, Param2 - inset);
                if (MathF.Abs(side) <= effW && MathF.Abs(forward) <= effL)
                {
                    if (effW - MathF.Abs(side) <= effL - MathF.Abs(forward))
                        side = side >= 0f ? effW : -effW;
                    else
                        forward = forward >= 0f ? effL : -effL;
                }
                else
                {
                    side = Math.Clamp(side, -effW, effW);
                    forward = Math.Clamp(forward, -effL, effL);
                }
                return FromRectLocal(forward, side);
            }
            case ArenaBoundsKind.ConvexPolygon:
                return ProjectToPolygonBoundary(point, inset);
            case ArenaBoundsKind.Composite when !_holes.IsDefaultOrEmpty:
            {
                var best = _holes[0].ProjectToBoundary(point, applyPlayerInset, extraMargin);
                var bestDistSq = Vector2.DistanceSquared(point, best);
                var holeInset = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
                for (var i = 1; i < _holes.Length; i++)
                {
                    var candidate = _holes[i].ProjectToBoundary(point, applyPlayerInset: false, extraMargin: -holeInset);
                    var dSq = Vector2.DistanceSquared(point, candidate);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        best = candidate;
                    }
                }
                return best;
            }
            case ArenaBoundsKind.ComplexPolygon when _complexPolygon is not null:
                return _complexPolygon.Clamp(point, inset);
            default:
                return point;
        }
    }

    /// <summary>沿单位方向射线求首次离开合法场地的交点距离。</summary>
    public bool TryRaycastExit(
        Vector2 origin,
        Vector2 dirUnit,
        float maxDistance,
        out float hitDistance,
        out Vector2 hitPoint,
        bool applyPlayerInset = true,
        float extraMargin = 0f)
    {
        hitDistance = 0f;
        hitPoint = origin;

        var dirLen = dirUnit.Length();
        if (dirLen < 1e-6f || maxDistance <= 0f || Kind == ArenaBoundsKind.Unbounded)
            return false;

        dirUnit /= dirLen;
        var inset = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;

        return Kind switch
        {
            ArenaBoundsKind.Circle => TryRaycastExitCircle(origin, dirUnit, maxDistance, inset, out hitDistance, out hitPoint),
            ArenaBoundsKind.Rect => TryRaycastExitRect(origin, dirUnit, maxDistance, inset, out hitDistance, out hitPoint),
            ArenaBoundsKind.ConvexPolygon => TryRaycastExitPolygon(origin, dirUnit, maxDistance, inset, out hitDistance, out hitPoint),
            ArenaBoundsKind.Composite when !_holes.IsDefaultOrEmpty => TryRaycastExitComposite(origin, dirUnit, maxDistance, applyPlayerInset, extraMargin, out hitDistance, out hitPoint),
            ArenaBoundsKind.ComplexPolygon when _complexPolygon is not null => _complexPolygon.TryRaycastExit(origin, dirUnit, maxDistance, out hitDistance, out hitPoint, inset),
            _ => false
        };
    }

    /// <summary>获取旋转矩形在世界 (X, Z) 平面上严格逆时针（CCW）排列的四个角点（零堆分配）。</summary>
    public void GetRectCornersCcw(out Vector2 v0, out Vector2 v1, out Vector2 v2, out Vector2 v3)
    {
        v0 = FromRectLocal(-Param2, -Param1);
        v1 = FromRectLocal(-Param2, Param1);
        v2 = FromRectLocal(Param2, Param1);
        v3 = FromRectLocal(Param2, -Param1);
    }

    /// <summary>计算场地外边界到给定中心点 <paramref name="origin"/> 的最大欧氏距离（无界返回 0，零堆分配）。</summary>
    public float ComputeMaxRadiusFrom(Vector2 origin)
    {
        switch (Kind)
        {
            case ArenaBoundsKind.Circle:
                return Vector2.Distance(origin, Center) + Param1;
            case ArenaBoundsKind.Rect:
            {
                GetRectCornersCcw(out var v0, out var v1, out var v2, out var v3);
                var maxSq = MathF.Max(
                    MathF.Max(Vector2.DistanceSquared(origin, v0), Vector2.DistanceSquared(origin, v1)),
                    MathF.Max(Vector2.DistanceSquared(origin, v2), Vector2.DistanceSquared(origin, v3)));
                return MathF.Sqrt(maxSq);
            }
            case ArenaBoundsKind.ConvexPolygon when !_vertices.IsDefaultOrEmpty:
            {
                var maxSq = 0f;
                for (var i = 0; i < _vertices.Length; i++)
                    maxSq = MathF.Max(maxSq, Vector2.DistanceSquared(origin, _vertices[i]));
                return MathF.Sqrt(maxSq);
            }
            case ArenaBoundsKind.Composite when !_holes.IsDefaultOrEmpty:
                return _holes[0].ComputeMaxRadiusFrom(origin);
            case ArenaBoundsKind.ComplexPolygon when _complexPolygon is not null:
                return _complexPolygon.ComputeMaxRadiusFrom(origin);
            default:
                return 0f;
        }
    }

    /// <summary>计算场地包围盒。</summary>
    public bool TryComputeAabb(out Vector2 min, out Vector2 max)
    {
        switch (Kind)
        {
            case ArenaBoundsKind.Circle:
                min = Center - new Vector2(Param1, Param1);
                max = Center + new Vector2(Param1, Param1);
                return true;
            case ArenaBoundsKind.Rect:
            {
                var sin = MathF.Abs(MathF.Sin(RotationRadians));
                var cos = MathF.Abs(MathF.Cos(RotationRadians));
                var ex = (Param2 * sin) + (Param1 * cos);
                var ez = (Param2 * cos) + (Param1 * sin);
                min = Center - new Vector2(ex, ez);
                max = Center + new Vector2(ex, ez);
                return true;
            }
            case ArenaBoundsKind.ConvexPolygon when !_vertices.IsDefaultOrEmpty:
                PolygonGeometry.ComputeAabb(_vertices.AsSpan(), out min, out max);
                return true;
            case ArenaBoundsKind.Composite when !_holes.IsDefaultOrEmpty:
                return _holes[0].TryComputeAabb(out min, out max);
            case ArenaBoundsKind.ComplexPolygon when _complexPolygon is not null:
                _complexPolygon.ComputeAabb(out min, out max);
                return true;
            default:
                min = Vector2.Zero;
                max = Vector2.Zero;
                return false;
        }
    }

    /// <inheritdoc />
    public bool ContainsWalkable(Vector2 point, float nowSec, float extraMargin = 0f) =>
        ContainsPlayer(point, extraMargin);

    /// <inheritdoc />
    public Vector2 ClampWalkable(Vector2 point, float nowSec, float extraMargin = 0f) =>
        ClampInside(point, applyPlayerInset: true, extraMargin: extraMargin);

    /// <inheritdoc />
    public void GetSearchAabb(Vector2 fallbackCenter, float fallbackHalfExtent, out Vector2 min, out Vector2 max)
    {
        if (!TryComputeAabb(out min, out max))
        {
            min = fallbackCenter - new Vector2(fallbackHalfExtent, fallbackHalfExtent);
            max = fallbackCenter + new Vector2(fallbackHalfExtent, fallbackHalfExtent);
        }
    }

    private float SignedDistanceInsideRect(Vector2 point, float inset)
    {
        var effW = MathF.Max(0f, Param1 - inset);
        var effL = MathF.Max(0f, Param2 - inset);
        var rect = new AoeRect(new Vector3(Center.X, 0f, Center.Y), RotationRadians, effL, effW, effL);
        return -rect.Distance(new Vector3(point.X, 0f, point.Y));
    }

    private float SignedDistanceInsidePolygon(Vector2 point, float inset)
    {
        if (_vertices.IsDefaultOrEmpty || _vertices.Length < 3)
            return float.PositiveInfinity;

        return -PolygonGeometry.SignedDistanceOutside(point, _vertices.AsSpan()) - inset;
    }

    private float SignedDistanceInsideComposite(Vector2 point, bool applyPlayerInset, float extraMargin)
    {
        if (_holes.IsDefaultOrEmpty)
            return float.PositiveInfinity;

        var best = _holes[0].SignedDistanceInside(point, applyPlayerInset, extraMargin);
        var holeMargin = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        for (var i = 1; i < _holes.Length; i++)
        {
            var holeInside = _holes[i].SignedDistanceInside(point, applyPlayerInset: false, extraMargin: 0f);
            var distOutsideHole = -holeInside - holeMargin;
            if (distOutsideHole < best)
                best = distOutsideHole;
        }
        return best;
    }

    private Vector2 ClampInsideCircle(Vector2 point, float inset)
    {
        var effRadius = MathF.Max(0f, Param1 - inset);
        var delta = point - Center;
        var lenSq = delta.LengthSquared();
        if (lenSq <= effRadius * effRadius)
            return point;
        var len = MathF.Sqrt(lenSq);
        return len < 1e-6f ? Center : Center + (delta * (effRadius / len));
    }

    private Vector2 ClampInsideRect(Vector2 point, float inset)
    {
        ToRectLocal(point, out var forward, out var side);
        var effW = MathF.Max(0f, Param1 - inset);
        var effL = MathF.Max(0f, Param2 - inset);
        return FromRectLocal(Math.Clamp(forward, -effL, effL), Math.Clamp(side, -effW, effW));
    }

    private Vector2 ClampInsidePolygon(Vector2 point, float inset)
    {
        if (_vertices.IsDefaultOrEmpty || _vertices.Length < 3)
            return point;

        var p = point;
        var n = _vertices.Length;
        for (var iter = 0; iter < 8; iter++)
        {
            var violated = false;
            for (var i = 0; i < n; i++)
            {
                var a = _vertices[i];
                var b = _vertices[(i + 1) % n];
                var ab = b - a;
                var abLen = ab.Length();
                if (abLen < 1e-6f)
                    continue;
                var inward = new Vector2(-ab.Y / abLen, ab.X / abLen);
                var dist = Vector2.Dot(p - a, inward);
                if (dist < inset)
                {
                    p += inward * (inset - dist);
                    violated = true;
                }
            }
            if (!violated)
                return p;
        }

        // 若多轮半空间投影仍未收敛（深外点或尖角），退化到最近边向内法向投影。
        return ProjectToPolygonBoundary(point, inset);
    }

    private Vector2 ProjectToPolygonBoundary(Vector2 point, float inset)
    {
        if (_vertices.IsDefaultOrEmpty || _vertices.Length < 3)
            return point;

        var verts = _vertices.AsSpan();
        // 当 inset < 0（典型场景：Composite 洞的外扩禁区，extraMargin = -holeMargin）时，
        // 必须将洞内/过近点沿着外法向推到多边形外部距离 |inset| 处。
        if (inset < 0f)
            return PolygonGeometry.ProjectOutside(point, verts, -inset);

        var n = verts.Length;
        var bestDistSq = float.PositiveInfinity;
        var bestClosest = point;
        var bestInward = new Vector2(1f, 0f);

        // 计算带符号面积确定绕序（CCW > 0, CW < 0）。
        var area2 = 0f;
        for (var i = 0; i < n; i++)
        {
            var a = verts[i];
            var b = verts[(i + 1) % n];
            area2 += (a.X * b.Y) - (b.X * a.Y);
        }
        var isCcw = area2 >= 0f;

        for (var i = 0; i < n; i++)
        {
            var a = verts[i];
            var b = verts[(i + 1) % n];
            var ab = b - a;
            var abLenSq = ab.LengthSquared();
            if (abLenSq < 1e-10f)
                continue;
            var abLen = MathF.Sqrt(abLenSq);
            var t = Math.Clamp(Vector2.Dot(point - a, ab) / abLenSq, 0f, 1f);
            var closest = a + (ab * t);
            var dSq = Vector2.DistanceSquared(point, closest);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestClosest = closest;
                bestInward = isCcw
                    ? new Vector2(-ab.Y / abLen, ab.X / abLen)
                    : new Vector2(ab.Y / abLen, -ab.X / abLen);
            }
        }

        return bestClosest + (bestInward * inset);
    }

    private Vector2 ClampInsideComposite(Vector2 point, bool applyPlayerInset, float extraMargin)
    {
        if (_holes.IsDefaultOrEmpty)
            return point;

        var p = _holes[0].ClampInside(point, applyPlayerInset, extraMargin);
        var holeMargin = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        var maxIterations = _holes.Length > 2 ? 3 : 1;
        for (var iter = 0; iter < maxIterations; iter++)
        {
            var adjusted = false;
            for (var i = 1; i < _holes.Length; i++)
            {
                var hole = _holes[i];
                if (hole.SignedDistanceInside(p, applyPlayerInset: false, extraMargin: 0f) > -holeMargin)
                {
                    var projected = hole.ProjectToBoundary(p, applyPlayerInset: false, extraMargin: -holeMargin);
                    var clamped = _holes[0].ClampInside(projected, applyPlayerInset, extraMargin);
                    // 贯穿外框整条边长的洞（如极永暗 MementoMoriSplitArena 中央裂谷）若按短轴投影到外框边缘，
                    // 再被外框夹回后会重新落回洞内；此时改沿非贯穿轴（矩形侧轴/前轴四向）推出并择最近合法点。
                    if (hole.SignedDistanceInside(clamped, applyPlayerInset: false, extraMargin: 0f) > -holeMargin + 1e-3f)
                    {
                        var outer = _holes[0];
                        clamped = ResolveSpanningHoleExit(in outer, in hole, p, applyPlayerInset, extraMargin, holeMargin);
                    }
                    p = clamped;
                    adjusted = true;
                }
            }
            if (!adjusted)
                break;
        }
        return p;
    }

    private static Vector2 ResolveSpanningHoleExit(
        in ArenaBounds outer,
        in ArenaBounds hole,
        Vector2 origin,
        bool applyPlayerInset,
        float extraMargin,
        float holeMargin)
    {
        var best = origin;
        var bestDistSq = float.PositiveInfinity;
        var found = false;

        if (hole.Kind == ArenaBoundsKind.Rect)
        {
            hole.ToRectLocal(origin, out var relFwd, out var relSide);
            var exitSide = MathF.Max(0f, hole.Param1 + holeMargin);
            var exitFwd = MathF.Max(0f, hole.Param2 + holeMargin);

            Span<Vector2> candidates =
            [
                hole.FromRectLocal(relFwd, -exitSide),
                hole.FromRectLocal(relFwd, exitSide),
                hole.FromRectLocal(-exitFwd, relSide),
                hole.FromRectLocal(exitFwd, relSide)
            ];
            for (var c = 0; c < candidates.Length; c++)
            {
                var clamped = outer.ClampInside(candidates[c], applyPlayerInset, extraMargin);
                if (hole.SignedDistanceInside(clamped, applyPlayerInset: false, extraMargin: 0f) > -holeMargin + 1e-3f)
                    continue;
                var dSq = Vector2.DistanceSquared(origin, clamped);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = clamped;
                    found = true;
                }
            }
        }
        else
        {
            var exitR = MathF.Max(0f, hole.Param1 + holeMargin);
            Span<Vector2> candidates =
            [
                hole.Center + new Vector2(-exitR, 0f),
                hole.Center + new Vector2(exitR, 0f),
                hole.Center + new Vector2(0f, -exitR),
                hole.Center + new Vector2(0f, exitR)
            ];
            for (var c = 0; c < candidates.Length; c++)
            {
                var clamped = outer.ClampInside(candidates[c], applyPlayerInset, extraMargin);
                if (hole.SignedDistanceInside(clamped, applyPlayerInset: false, extraMargin: 0f) > -holeMargin + 1e-3f)
                    continue;
                var dSq = Vector2.DistanceSquared(origin, clamped);
                if (dSq < bestDistSq)
                {
                    bestDistSq = dSq;
                    best = clamped;
                    found = true;
                }
            }
        }

        return found ? best : outer.ClampInside(hole.ProjectToBoundary(origin, applyPlayerInset: false, extraMargin: -holeMargin), applyPlayerInset, extraMargin);
    }

    private bool TryRaycastExitCircle(Vector2 origin, Vector2 dirUnit, float maxDistance, float inset, out float hitDistance, out Vector2 hitPoint)
    {
        var r = MathF.Max(0f, Param1 - inset);
        var oc = origin - Center;
        var b = Vector2.Dot(oc, dirUnit);
        var c = oc.LengthSquared() - (r * r);
        var disc = (b * b) - c;
        if (disc < 0f)
        {
            hitDistance = 0f;
            hitPoint = origin;
            return false;
        }

        var t = -b + MathF.Sqrt(disc);
        if (t < 0f || t > maxDistance)
        {
            hitDistance = 0f;
            hitPoint = origin;
            return false;
        }

        hitDistance = t;
        hitPoint = origin + (dirUnit * t);
        return true;
    }

    private bool TryRaycastExitRect(Vector2 origin, Vector2 dirUnit, float maxDistance, float inset, out float hitDistance, out Vector2 hitPoint)
    {
        var effW = MathF.Max(0f, Param1 - inset);
        var effL = MathF.Max(0f, Param2 - inset);
        ToRectLocal(origin, out var of, out var os);
        var (sin, cos) = MathF.SinCos(RotationRadians);
        var df = (dirUnit.X * sin) + (dirUnit.Y * cos);
        var ds = (dirUnit.X * cos) - (dirUnit.Y * sin);

        var tMin = 0f;
        var tMax = maxDistance;
        if (!ClipSlab(of, df, -effL, effL, ref tMin, ref tMax) || !ClipSlab(os, ds, -effW, effW, ref tMin, ref tMax) || tMax < 0f || tMax > maxDistance)
        {
            hitDistance = 0f;
            hitPoint = origin;
            return false;
        }

        hitDistance = tMax;
        hitPoint = origin + (dirUnit * tMax);
        return true;
    }

    private bool TryRaycastExitPolygon(Vector2 origin, Vector2 dirUnit, float maxDistance, float inset, out float hitDistance, out Vector2 hitPoint)
    {
        if (_vertices.IsDefaultOrEmpty || _vertices.Length < 3)
        {
            hitDistance = 0f;
            hitPoint = origin;
            return false;
        }

        var tMin = 0f;
        var tMax = maxDistance;
        var n = _vertices.Length;
        for (var i = 0; i < n; i++)
        {
            var a = _vertices[i];
            var b = _vertices[(i + 1) % n];
            var ab = b - a;
            var abLen = ab.Length();
            if (abLen < 1e-6f)
                continue;

            var inward = new Vector2(-ab.Y / abLen, ab.X / abLen);
            var num = Vector2.Dot(origin - a, inward) - inset;
            var den = Vector2.Dot(dirUnit, inward);
            if (MathF.Abs(den) < 1e-7f)
            {
                if (num < 0f)
                {
                    hitDistance = 0f;
                    hitPoint = origin;
                    return false;
                }
            }
            else if (den < 0f)
                tMax = MathF.Min(tMax, -num / den);
            else
                tMin = MathF.Max(tMin, -num / den);

            if (tMin > tMax)
            {
                hitDistance = 0f;
                hitPoint = origin;
                return false;
            }
        }

        hitDistance = tMax;
        hitPoint = origin + (dirUnit * tMax);
        return true;
    }

    private bool TryRaycastExitComposite(Vector2 origin, Vector2 dirUnit, float maxDistance, bool applyPlayerInset, float extraMargin, out float hitDistance, out Vector2 hitPoint)
    {
        var hasHit = _holes[0].TryRaycastExit(origin, dirUnit, maxDistance, out var bestT, out var bestPt, applyPlayerInset, extraMargin);
        var holeMargin = (applyPlayerInset ? PlayerEdgeInsetYalms : 0f) + extraMargin;
        for (var i = 1; i < _holes.Length; i++)
        {
            if (TryRaycastEnterHole(_holes[i], origin, dirUnit, hasHit ? bestT : maxDistance, holeMargin, out var holeT) && (!hasHit || holeT < bestT))
            {
                hasHit = true;
                bestT = holeT;
                bestPt = origin + (dirUnit * holeT);
            }
        }

        hitDistance = hasHit ? bestT : 0f;
        hitPoint = hasHit ? bestPt : origin;
        return hasHit;
    }

    private static bool TryRaycastEnterHole(in ArenaBounds hole, Vector2 origin, Vector2 dirUnit, float maxDistance, float expandMargin, out float hitDistance)
    {
        if (hole.Kind == ArenaBoundsKind.Circle)
        {
            var r = hole.Param1 + expandMargin;
            var oc = origin - hole.Center;
            var b = Vector2.Dot(oc, dirUnit);
            var c = oc.LengthSquared() - (r * r);
            if (c <= 0f)
            {
                hitDistance = 0f;
                return true;
            }

            var disc = (b * b) - c;
            if (disc < 0f)
            {
                hitDistance = 0f;
                return false;
            }

            var t = -b - MathF.Sqrt(disc);
            if (t >= 0f && t <= maxDistance)
            {
                hitDistance = t;
                return true;
            }

            hitDistance = 0f;
            return false;
        }

        if (hole.Kind == ArenaBoundsKind.Rect)
        {
            var effW = MathF.Max(0f, hole.Param1 + expandMargin);
            var effL = MathF.Max(0f, hole.Param2 + expandMargin);
            hole.ToRectLocal(origin, out var of, out var os);
            var (sin, cos) = MathF.SinCos(hole.RotationRadians);
            var df = (dirUnit.X * sin) + (dirUnit.Y * cos);
            var ds = (dirUnit.X * cos) - (dirUnit.Y * sin);

            var tMin = 0f;
            var tMax = maxDistance;
            if (!ClipSlab(of, df, -effL, effL, ref tMin, ref tMax)
                || !ClipSlab(os, ds, -effW, effW, ref tMin, ref tMax)
                || tMax < 0f)
            {
                hitDistance = 0f;
                return false;
            }

            var tEnd = MathF.Min(tMax, maxDistance);
            if (tMin == 0f && -hole.SignedDistanceInside(origin, applyPlayerInset: false, extraMargin: 0f) <= expandMargin)
            {
                hitDistance = 0f;
                return true;
            }

            var tRectWalk = tMin;
            for (var step = 0; step < 16 && tRectWalk <= tEnd; step++)
            {
                var distOutside = -hole.SignedDistanceInside(origin + (dirUnit * tRectWalk), applyPlayerInset: false, extraMargin: 0f) - expandMargin;
                if (distOutside <= 1e-3f)
                {
                    hitDistance = tRectWalk;
                    return true;
                }
                tRectWalk += MathF.Max(distOutside, 0.005f);
            }

            hitDistance = 0f;
            return false;
        }

        var tWalk = 0f;
        for (var step = 0; step < 128 && tWalk <= maxDistance; step++)
        {
            var distOutside = -hole.SignedDistanceInside(origin + (dirUnit * tWalk), applyPlayerInset: false, extraMargin: 0f) - expandMargin;
            if (distOutside <= 1e-3f)
            {
                hitDistance = tWalk;
                return true;
            }
            tWalk += MathF.Max(distOutside, 0.005f);
        }

        hitDistance = 0f;
        return false;
    }

    private static bool ClipSlab(float origin, float dir, float minVal, float maxVal, ref float tMin, ref float tMax)
    {
        if (MathF.Abs(dir) < 1e-7f)
            return origin >= minVal && origin <= maxVal;

        var inv = 1f / dir;
        var t1 = (minVal - origin) * inv;
        var t2 = (maxVal - origin) * inv;
        if (t1 > t2)
            (t1, t2) = (t2, t1);

        if (t1 > tMin) tMin = t1;
        if (t2 < tMax) tMax = t2;
        return tMin <= tMax;
    }

    private void ToRectLocal(Vector2 point, out float forward, out float side)
    {
        var dx = point.X - Center.X;
        var dz = point.Y - Center.Y;
        var (sin, cos) = MathF.SinCos(RotationRadians);
        forward = (dx * sin) + (dz * cos);
        side = (dx * cos) - (dz * sin);
    }

    /// <summary>判断给定圆形区域是否完全覆盖了本场地全部可行走区域（零堆分配）。</summary>
    public bool IsCompletelyCoveredByCircle(Vector2 circleCenter, float circleRadius, float extraMargin = 0f)
    {
        var effCircleR = circleRadius + extraMargin + 0.01f;
        switch (Kind)
        {
            case ArenaBoundsKind.Unbounded:
                return false;
            case ArenaBoundsKind.Circle:
            {
                var effR = MathF.Max(0f, Param1 - PlayerEdgeInsetYalms);
                return Vector2.Distance(circleCenter, Center) + effR <= effCircleR;
            }
            case ArenaBoundsKind.Rect:
            {
                var effW = MathF.Max(0f, Param1 - PlayerEdgeInsetYalms);
                var effL = MathF.Max(0f, Param2 - PlayerEdgeInsetYalms);
                return Vector2.Distance(FromRectLocal(effL, effW), circleCenter) <= effCircleR
                    && Vector2.Distance(FromRectLocal(effL, -effW), circleCenter) <= effCircleR
                    && Vector2.Distance(FromRectLocal(-effL, effW), circleCenter) <= effCircleR
                    && Vector2.Distance(FromRectLocal(-effL, -effW), circleCenter) <= effCircleR;
            }
            case ArenaBoundsKind.ConvexPolygon:
            {
                if (_vertices.IsDefaultOrEmpty)
                    return false;
                for (var i = 0; i < _vertices.Length; i++)
                {
                    if (Vector2.Distance(_vertices[i], circleCenter) > effCircleR)
                        return false;
                }
                return true;
            }
            case ArenaBoundsKind.Composite:
                return !_holes.IsDefaultOrEmpty && _holes[0].IsCompletelyCoveredByCircle(circleCenter, circleRadius, extraMargin);
            default:
                return false;
        }
    }

    /// <summary>
    /// 连续校验线段 <c>[a, b]</c> 是否穿过组合场地（Composite）或复杂多边形场地（ComplexPolygon）中的任意内部空洞
    /// （统一支持轴对齐/旋转矩形、圆形、凸多边形与复杂多边形空洞；允许切线贴边，零堆分配）。
    /// </summary>
    internal bool CrossesHole(Vector2 a, Vector2 b)
    {
        var inset = PlayerEdgeInsetYalms;
        var threshold = inset - 1e-5f;

        if (Kind == ArenaBoundsKind.ComplexPolygon && _complexPolygon is not null)
            return CrossesComplexPolygonHole(_complexPolygon, a, b, inset, threshold);

        if (Kind != ArenaBoundsKind.Composite || _holes.IsDefaultOrEmpty)
            return false;

        var holes = _holes.AsSpan();
        var segMin = Vector2.Min(a, b);
        var segMax = Vector2.Max(a, b);
        for (var i = 1; i < holes.Length; i++)
        {
            ref readonly var hole = ref holes[i];
            switch (hole.Kind)
            {
                case ArenaBoundsKind.Rect:
                {
                    if (hole.RotationRadians == 0f)
                    {
                        var gap = Vector2.Max(segMin - hole.Center, hole.Center - segMax);
                        if (gap.X - hole.Param1 >= inset || gap.Y - hole.Param2 >= inset)
                            continue;
                    }
                    var clearance = HazardSegmentGeometry.ComputeRectMinSdf(
                        a, b, hole.Center, hole.RotationRadians, hole.Param2, hole.Param1, hole.Param2);
                    if (clearance < threshold)
                        return true;
                    break;
                }
                case ArenaBoundsKind.Circle:
                {
                    var minDist = HazardSegmentGeometry.PointToSegmentDistance(hole.Center, a, b);
                    if (minDist - hole.Param1 < threshold)
                        return true;
                    break;
                }
                case ArenaBoundsKind.ConvexPolygon:
                {
                    if (CrossesPolygonContour(hole._vertices.AsSpan(), a, b, threshold))
                        return true;
                    break;
                }
                case ArenaBoundsKind.ComplexPolygon when hole._complexPolygon is not null:
                {
                    var cp = hole._complexPolygon;
                    if (cp.SignedDistance(a, 0f) > -threshold || cp.SignedDistance(b, 0f) > -threshold)
                        return true;
                    for (var p = 0; p < cp.PartCount; p++)
                    {
                        var verts = cp.GetPartVertices(p, out _);
                        if (CrossesPolygonEdges(verts, a, b, threshold))
                            return true;
                    }
                    break;
                }
                default:
                {
                    var dist = Vector2.Distance(a, b);
                    if (!float.IsFinite(dist))
                        return true;
                    var steps = Math.Clamp((int)MathF.Ceiling(dist / 0.35f), 2, 128);
                    for (var s = 0; s <= steps; s++)
                    {
                        var pt = s == 0 ? a : (s == steps ? b : Vector2.Lerp(a, b, s / (float)steps));
                        if (hole.SignedDistanceInside(pt, applyPlayerInset: false, extraMargin: 0f) > -threshold)
                            return true;
                    }
                    break;
                }
            }
        }
        return false;
    }

    private static bool CrossesComplexPolygonHole(ComplexPolygonArena cp, Vector2 a, Vector2 b, float inset, float threshold)
    {
        if (cp.HoleCount <= 0)
            return false;

        for (var p = 0; p < cp.PartCount; p++)
        {
            var verts = cp.GetPartVertices(p, out var isHole);
            if (!isHole)
                continue;
            if (CrossesPolygonContour(verts, a, b, threshold))
                return true;
        }
        return false;
    }

    private static bool CrossesPolygonContour(ReadOnlySpan<Vector2> verts, Vector2 a, Vector2 b, float threshold)
    {
        if (verts.Length < 3)
            return false;
        if (PolygonGeometry.SignedDistanceOutside(a, verts) < threshold
            || PolygonGeometry.SignedDistanceOutside(b, verts) < threshold)
            return true;
        return CrossesPolygonEdges(verts, a, b, threshold);
    }

    private static bool CrossesPolygonEdges(ReadOnlySpan<Vector2> verts, Vector2 a, Vector2 b, float threshold)
    {
        var n = verts.Length;
        if (n < 3)
            return false;
        for (int i = 0, j = n - 1; i < n; j = i++)
        {
            if (HazardSegmentGeometry.SegmentToSegmentDistance(a, b, verts[j], verts[i]) < threshold)
                return true;
        }
        return false;
    }

    /// <summary>
    /// 判断轴对齐粗格 <c>[cellMin, cellMax]</c> 是否完全被外边界外侧或组合场地内任意单个空洞完全覆盖（零堆分配）。
    /// 对于轴对齐/旋转矩形、圆形与凸多边形空洞，基于 Minkowski 凸性定理校验裁剪矩形四角即可得到充要结论。
    /// </summary>
    internal bool IsCellCompletelyBlockedByHole(Vector2 cellMin, Vector2 cellMax)
    {
        if (Kind != ArenaBoundsKind.Composite)
            return false;

        var parts = _holes.AsSpan();
        if (parts.Length < 2)
            return false;

        var min = cellMin;
        var max = cellMax;
        ref readonly var outer = ref parts[0];
        if (outer.Kind == ArenaBoundsKind.Rect && outer.RotationRadians == 0f)
        {
            var extent = Vector2.Max(Vector2.Zero, new Vector2(outer.Param1, outer.Param2) - new Vector2(outer.PlayerEdgeInsetYalms));
            min = Vector2.Max(cellMin, outer.Center - extent);
            max = Vector2.Min(cellMax, outer.Center + extent);
            if (min.X > max.X || min.Y > max.Y)
                return true;
        }

        var inset = PlayerEdgeInsetYalms;
        var c00 = min;
        var c10 = new Vector2(max.X, min.Y);
        var c01 = new Vector2(min.X, max.Y);
        var c11 = max;
        var mid = (min + max) * 0.5f;
        var halfDiag = Vector2.Distance(mid, max);

        for (var i = 1; i < parts.Length; i++)
        {
            ref readonly var hole = ref parts[i];
            switch (hole.Kind)
            {
                case ArenaBoundsKind.Rect when hole.RotationRadians == 0f:
                {
                    var farthest = new Vector2(mid.X < hole.Center.X ? min.X : max.X, mid.Y < hole.Center.Y ? min.Y : max.Y);
                    var offset = Vector2.Abs(farthest - hole.Center);
                    if (offset.X - hole.Param1 >= inset || offset.Y - hole.Param2 >= inset)
                        continue;
                    if (hole.SignedDistanceInside(farthest, applyPlayerInset: false) > -inset)
                        return true;
                    break;
                }
                case ArenaBoundsKind.Rect:
                case ArenaBoundsKind.Circle:
                case ArenaBoundsKind.ConvexPolygon:
                {
                    // 凸空洞与圆盘（半径 inset）的 Minkowski 和仍为凸集，四角全部落入禁区 ⟺ 整格不可通行。
                    if (hole.SignedDistanceInside(c00, applyPlayerInset: false) > -inset
                        && hole.SignedDistanceInside(c10, applyPlayerInset: false) > -inset
                        && hole.SignedDistanceInside(c01, applyPlayerInset: false) > -inset
                        && hole.SignedDistanceInside(c11, applyPlayerInset: false) > -inset)
                        return true;
                    break;
                }
                default:
                {
                    // 非凸复杂空洞采用保守内切盘判据，避免误杀仍含可行走边的格子。
                    if (hole.SignedDistanceInside(mid, applyPlayerInset: false) > halfDiag - inset)
                        return true;
                    break;
                }
            }
        }
        return false;
    }

    private Vector2 FromRectLocal(float forward, float side)
    {
        var (sin, cos) = MathF.SinCos(RotationRadians);
        return new Vector2(
            Center.X + (forward * sin) + (side * cos),
            Center.Y + (forward * cos) - (side * sin));
    }
}
