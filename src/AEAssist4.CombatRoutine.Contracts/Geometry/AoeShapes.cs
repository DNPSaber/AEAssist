using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 世界空间封闭范围接口，通过到边界的有符号距离定义形状（结合 <see cref="AoeShapeExtensions"/> 使用）；
/// 热路径请使用泛型约束传值以避免装箱。
/// </summary>
public interface IAoeShape
{
    /// <summary>点到形状边界的有符号距离（负为形状内，不含实体 hitbox）；参数非法或非有限时返回 <see cref="float.NaN"/>，外部返回精确欧氏距离。</summary>
    float Distance(Vector3 point);
}

/// <summary>圆形范围。半径从 <paramref name="Origin"/> 算起，不含原点自己的 hitbox。</summary>
public readonly record struct AoeCircle(
    // 圆心（只用 X/Z；Y 被忽略）。
    Vector3 Origin,
    // 半径（yalms，非负）。
    float RadiusYalms) : IAoeShape
{
    /// <summary>点到圆边界的有符号距离：负 = 在圆内。这是精确 SDF，不是下界。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(RadiusYalms) || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point)) return float.NaN;
        var dx = point.X - Origin.X;
        var dz = point.Z - Origin.Z;
        return AoeShapeMath.Length(dx, dz) - RadiusYalms;
    }
}

/// <summary>圆环。内边界也算命中（闭区间），与"站在圈里不算被圈边打中"的直觉不同——这是游戏判定口径。</summary>
public readonly record struct AoeDonut(
    // 圆心（只用 X/Z）。
    Vector3 Origin,
    // 内半径（yalms，必须小于或等于外半径）。
    float InnerRadiusYalms,
    // 外半径（yalms，非负）。
    float OuterRadiusYalms) : IAoeShape
{
    /// <summary>点到环边界的有符号距离：负 = 在环的实心部分；在中间的洞里或环外都是正。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(InnerRadiusYalms) || !AoeShapeMath.ValidSize(OuterRadiusYalms)
            || InnerRadiusYalms > OuterRadiusYalms || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point))
            return float.NaN;
        var distance = AoeShapeMath.Length(point.X - Origin.X, point.Z - Origin.Z);
        // 两条边界各取一侧：外边界之外为正，内边界之内也为正，取较大者。
        return MathF.Max(distance - OuterRadiusYalms, InnerRadiusYalms - distance);
    }
}

/// <summary>以朝向定向的扇形（圆 ∩ 两侧边界）。</summary>
public readonly record struct AoeCone(
    // 顶点（只用 X/Z）。
    Vector3 Origin,
    // 中心朝向（弧度，游戏约定：方向 = (sin f, 0, cos f)）。
    float FacingRadians,
    // 半径（yalms，非负）。
    float RadiusYalms,
    // 半角（弧度，[0, π]；0 退化成一条射线，π 退化成整个圆）。
    float HalfAngleRadians) : IAoeShape
{
    /// <summary>点到扇形边界的精确有符号距离：负 = 在扇形内。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(RadiusYalms) || !AoeShapeMath.ValidHalfAngle(HalfAngleRadians)
            || !AoeShapeMath.ValidFacing(FacingRadians) || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point))
            return float.NaN;

        return AoeShapeMath.SectorSdf(Origin, FacingRadians, point, 0f, RadiusYalms, HalfAngleRadians, hasInnerBoundary: false);
    }
}

/// <summary>以朝向定向的环形扇区（圆环 ∩ 扇形）：近战打不到、远一点才吃到的扇形攻击。</summary>
public readonly record struct AoeDonutSector(
    // 顶点（只用 X/Z）。
    Vector3 Origin,
    // 中心朝向（弧度，游戏约定）。
    float FacingRadians,
    // 内半径（yalms，必须小于或等于外半径）。
    float InnerRadiusYalms,
    // 外半径（yalms，非负）。
    float OuterRadiusYalms,
    // 半角（弧度，[0, π]）。
    float HalfAngleRadians) : IAoeShape
{
    /// <summary>点到环形扇区边界的精确有符号距离：负 = 在里面。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(InnerRadiusYalms) || !AoeShapeMath.ValidSize(OuterRadiusYalms)
            || InnerRadiusYalms > OuterRadiusYalms || !AoeShapeMath.ValidHalfAngle(HalfAngleRadians)
            || !AoeShapeMath.ValidFacing(FacingRadians) || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point))
            return float.NaN;

        return AoeShapeMath.SectorSdf(Origin, FacingRadians, point, InnerRadiusYalms, OuterRadiusYalms, HalfAngleRadians, hasInnerBoundary: true);
    }
}

/// <summary>以朝向定向的矩形。<paramref name="BackLengthYalms"/> 为 0 时只向朝向一侧延伸（游戏里最常见的线形）。</summary>
public readonly record struct AoeRect(
    // 原点（只用 X/Z）。
    Vector3 Origin,
    // 朝向（弧度，游戏约定；正长度沿此方向）。
    float FacingRadians,
    // 前向长度（yalms，非负）。
    float LengthYalms,
    // 半宽（yalms，非负）。
    float HalfWidthYalms,
    // 反向长度（yalms，非负，默认 0 = 不向后延伸）。
    float BackLengthYalms = 0) : IAoeShape
{
    /// <summary>点到矩形边界的精确有符号距离：负 = 在矩形内，四角外侧按到角点的欧氏距离计算。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(LengthYalms) || !AoeShapeMath.ValidSize(HalfWidthYalms) || !AoeShapeMath.ValidSize(BackLengthYalms)
            || !AoeShapeMath.ValidFacing(FacingRadians) || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point))
            return float.NaN;

        AoeShapeMath.Project(Origin, FacingRadians, point, out var forward, out var side);
        var df = MathF.Max(forward - LengthYalms, -forward - BackLengthYalms);
        var ds = MathF.Abs(side) - HalfWidthYalms;
        return AoeShapeMath.BoxSdf(df, ds);
    }
}

/// <summary>十字（两条互相垂直、共原点的矩形臂）。</summary>
public readonly record struct AoeCross(
    // 原点（只用 X/Z）。
    Vector3 Origin,
    // 朝向（弧度，游戏约定；一条臂沿此方向，另一条与之垂直）。
    float FacingRadians,
    // 臂长（yalms，非负）。
    float LengthYalms,
    // 臂的半宽（yalms，非负）。
    float HalfWidthYalms) : IAoeShape
{
    /// <summary>点到十字边界的有符号距离（负为臂内）；外侧返回到最近臂边或角点的精确欧氏距离。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(LengthYalms) || !AoeShapeMath.ValidSize(HalfWidthYalms)
            || !AoeShapeMath.ValidFacing(FacingRadians) || !Geometry.IsFinite(Origin) || !Geometry.IsFinite(point))
            return float.NaN;

        AoeShapeMath.Project(Origin, FacingRadians, point, out var forward, out var side);
        // 两条臂各是一个矩形（精确盒 SDF）；并集取 min，外侧给出精确欧氏距离。
        var alongForward = AoeShapeMath.BoxSdf(MathF.Abs(forward) - LengthYalms, MathF.Abs(side) - HalfWidthYalms);
        var alongSide = AoeShapeMath.BoxSdf(MathF.Abs(side) - LengthYalms, MathF.Abs(forward) - HalfWidthYalms);
        return MathF.Min(alongForward, alongSide);
    }
}

/// <summary>线段胶囊（线段外扩一个半径）。直线型机制、以及"从 A 到 B 这条走廊"都用它。</summary>
public readonly record struct AoeCapsule(
    // 线段起点（只用 X/Z）。
    Vector3 Start,
    // 线段终点（只用 X/Z）；与起点重合时退化成圆。
    Vector3 End,
    // 半径（yalms，非负）。
    float HalfWidthYalms) : IAoeShape
{
    /// <summary>点到胶囊边界的有符号距离：负 = 在胶囊内。这是精确 SDF（到线段的距离减去半径）。</summary>
    public float Distance(Vector3 point)
    {
        if (!AoeShapeMath.ValidSize(HalfWidthYalms) || !Geometry.IsFinite(point)
            || !Geometry.IsFinite(Start) || !Geometry.IsFinite(End))
            return float.NaN;

        var abx = End.X - Start.X;
        var abz = End.Z - Start.Z;
        var lengthSquared = (abx * abx) + (abz * abz);
        var px = point.X - Start.X;
        var pz = point.Z - Start.Z;
        // 退化成一个点（起点终点重合）时 lengthSquared 为 0，直接按到该点的距离算。
        var t = lengthSquared > 0 ? Math.Clamp(((px * abx) + (pz * abz)) / lengthSquared, 0f, 1f) : 0f;
        return AoeShapeMath.Length(px - (t * abx), pz - (t * abz)) - HalfWidthYalms;
    }
}

/// <summary>形状内部的共用算式与参数校验。参数非法一律让 <c>Distance</c> 返回 NaN，
/// 由 <see cref="AoeShapeExtensions.Contains{TShape}(TShape, Vector3)"/> 体现为"没命中"——不猜、不静默取默认值。</summary>
internal static class AoeShapeMath
{
    /// <summary>尺寸类参数（半径/长度/半宽）：有限且非负。</summary>
    internal static bool ValidSize(float value) => float.IsFinite(value) && value >= 0f;

    /// <summary>朝向：有限。</summary>
    internal static bool ValidFacing(float radians) => float.IsFinite(radians);

    /// <summary>半角：有限且落在 [0, π]。</summary>
    internal static bool ValidHalfAngle(float radians) => float.IsFinite(radians) && radians >= 0f && radians <= MathF.PI;

    /// <summary>X/Z 平面上的向量长度（双精度中间量防止极值有限浮点溢出）。</summary>
    internal static float Length(float dx, float dz) => (float)Math.Sqrt(((double)dx * dx) + ((double)dz * dz));

    /// <summary>把点投到以朝向定向的局部坐标；与 <see cref="Geometry"/> 的投影同一套游戏约定。</summary>
    internal static void Project(Vector3 origin, float facing, Vector3 point, out float forward, out float side)
    {
        var dx = point.X - origin.X;
        var dz = point.Z - origin.Z;
        forward = (dx * MathF.Sin(facing)) + (dz * MathF.Cos(facing));
        side = (dx * MathF.Cos(facing)) - (dz * MathF.Sin(facing));
    }

    /// <summary>二维矩形有符号欧氏距离（四角外按角点欧氏距离计算）。</summary>
    internal static float BoxSdf(float df, float ds)
    {
        var outside = Length(MathF.Max(df, 0f), MathF.Max(ds, 0f));
        var inside = MathF.Min(MathF.Max(df, ds), 0f);
        return outside + inside;
    }

    /// <summary>有界扇形 / 环形扇区的精确二维欧氏有符号距离（径向边投影钳位到 [innerRadius, outerRadius]）。</summary>
    internal static float SectorSdf(
        Vector3 origin,
        float facing,
        Vector3 point,
        float innerRadius,
        float outerRadius,
        float halfAngleRadians,
        bool hasInnerBoundary)
    {
        Project(origin, facing, point, out var forward, out var side);
        var absSide = MathF.Abs(side);

        if (halfAngleRadians == 0f)
        {
            var clampedForward = Math.Clamp(forward, innerRadius, outerRadius);
            return Length(absSide, forward - clampedForward);
        }

        var radial = Length(absSide, forward);
        var radialDistance = hasInnerBoundary
            ? MathF.Max(radial - outerRadius, innerRadius - radial)
            : radial - outerRadius;

        if (halfAngleRadians >= MathF.PI)
            return radialDistance;

        var edgeSin = MathF.Sin(halfAngleRadians);
        var edgeCos = MathF.Cos(halfAngleRadians);
        var projected = Math.Clamp((absSide * edgeSin) + (forward * edgeCos), innerRadius, outerRadius);
        var edgeDistance = Length(absSide - (projected * edgeSin), forward - (projected * edgeCos));

        // 对称半平面 absSide >= 0 下，外向法线为 (cos α, -sin α)；点积 > 0 表示落在扇形角度之外。
        var wedgeNormalDot = (absSide * edgeCos) - (forward * edgeSin);
        return wedgeNormalDot > 0f ? edgeDistance : MathF.Max(radialDistance, -edgeDistance);
    }
}
