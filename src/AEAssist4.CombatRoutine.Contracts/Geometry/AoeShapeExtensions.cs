using System.Numerics;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 形状族共用的语义。之所以放在泛型扩展里而不是各形状各写一遍：这些事实对全族是同一件事，
/// 各写一遍迟早会写歪一个。泛型约束 <c>struct</c> 保证是约束调用、不装箱，可以用在每帧热路径上。
/// </summary>
public static class AoeShapeExtensions
{
    /// <summary>点是否落在形状内（含边界）。等价于 <c>Distance(point) &lt;= 0</c>，两者不会打架。
    /// 参数非法或点非有限时 <c>Distance</c> 是 NaN，这里就是 false——宁少报不错报。</summary>
    public static bool Contains<TShape>(this TShape shape, Vector3 point) where TShape : struct, IAoeShape
        => shape.Distance(point) <= 0f;

    /// <summary>实体的 hitbox 是否与形状相交（相切也算命中）。位置或 hitbox 读不到时返回 false。
    /// 注意形状的半径从形状自身原点算起，<b>不含</b>原点自己的 hitbox——只有被判定方的 hitbox 参与外扩。</summary>
    public static bool Contains<TShape>(this TShape shape, in EntitySnapshot entity) where TShape : struct, IAoeShape
        => shape.TryDistance(entity, out var distanceYalms) && distanceYalms <= 0f;

    /// <summary>小队成员的 hitbox 是否与形状相交（相切也算命中）。位置读不到时返回 false；hitbox 缺失按 0 计。</summary>
    public static bool Contains<TShape>(this TShape shape, in PartyMemberSnapshot member) where TShape : struct, IAoeShape
        => member.PositionYalms is { } position
           && Geometry.IsFinite(position)
           && shape.Distance(position) is var shapeDistance
           && float.IsFinite(shapeDistance)
           && shapeDistance - (member.HitboxRadiusYalms is { } r && float.IsFinite(r) && r >= 0f ? r : 0f) <= 0f;

    /// <summary>实体 hitbox 到形状边界的有符号距离（= 点到边界的距离 − hitbox 半径）。
    /// 位置或 hitbox 读不到、或数值不合法时返回 false，调用方据此认为"判不了"，而不是当成 0。</summary>
    public static bool TryDistance<TShape>(this TShape shape, in EntitySnapshot entity, out float distanceYalms) where TShape : struct, IAoeShape
    {
        distanceYalms = float.NaN;
        if (entity.PositionYalms is not { } position || entity.HitboxRadiusYalms is not { } hitboxRadius)
            return false;
        if (!Geometry.IsFinite(position) || !float.IsFinite(hitboxRadius) || hitboxRadius < 0f)
            return false;
        var shapeDistance = shape.Distance(position);
        if (!float.IsFinite(shapeDistance))
            return false;
        distanceYalms = shapeDistance - hitboxRadius;
        return true;
    }
}
