using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>统一的攻击目标解析（含友好机制目标的原生准入回退）与范围命中查询。</summary>
public static class TargetQuery
{
    /// <summary>
    /// 尝试读取当前可攻击目标；当目标为敌对时 <paramref name="nativeTargetObjectId"/> 为 null，
    /// 当目标为 <see cref="CombatEntityCategory.Friendly"/> 且某条动作快照已原生接受时回退为该目标 ID。
    /// </summary>
    public static bool TryAttackTarget(
        ICombatFrame frame,
        out EntitySnapshot target,
        out ulong? nativeTargetObjectId,
        float? maxRangeYalms = null)
    {
        if (TryHostileTarget(frame, out target, out nativeTargetObjectId, maxRangeYalms) && !target.IsInvincible)
            return true;

        target = default;
        nativeTargetObjectId = null;
        return false;
    }

    /// <summary>Resolves a hostile utility target even during damage immunity.</summary>
    public static bool TryHostileTarget(
        ICombatFrame frame,
        out EntitySnapshot target,
        out ulong? nativeTargetObjectId,
        float? maxRangeYalms = null)
    {
        nativeTargetObjectId = null;
        if (!FrameQuery.TryCurrentEntity(frame, out target)
            || TargetSelection.Admit(frame, target.ObjectId) != TargetAdmission.Admitted)
        {
            target = default;
            return false;
        }

        if (maxRangeYalms is { } maxRange
            && FrameQuery.HitboxDistanceYalms(frame.Player, target) is { } distance
            && distance > maxRange)
        {
            target = default;
            return false;
        }

        if (target.IsHostile == true)
            return true;

        if (target.Category != CombatEntityCategory.Friendly)
        {
            target = default;
            return false;
        }

        // 无敌对标志的友好机制目标：只要存在原生接受的动作即建立攻击上下文，具体技能仍须逐项复核。
        foreach (ref readonly var action in frame.ActionStates.Span)
        {
            if (action.NativeAcceptedTargetObjectId != target.ObjectId)
                continue;

            nativeTargetObjectId = target.ObjectId;
            return true;
        }

        target = default;
        return false;
    }

    /// <summary>范围技能可命中的敌对实体。仇恨列表只参与指定主目标的准入。</summary>
    public static bool CanBeHitByAoe(in EntitySnapshot entity) =>
        entity is { IsHostile: true, IsTargetable: true, IsDead: false, IsInvincible: false };

    /// <summary>统计给定实体切片中碰撞箱与圆相交的敌对单位。</summary>
    public static int CountHostileInCircle(ReadOnlySpan<EntitySnapshot> entities, Vector3? center, float radiusYalms)
    {
        if (center is not { } origin)
            return 0;

        var circle = new AoeCircle(origin, radiusYalms);
        var count = 0;
        foreach (ref readonly var entity in entities)
        {
            if (CanBeHitByAoe(entity) && circle.Contains(entity))
                count++;
        }

        return count;
    }

    /// <summary>
    /// 统一判定目标对指定技能是否可达：优先信任游戏原生判定（<c>true</c> 放行、<c>false</c> 拦截），
    /// 仅当原生未知（<c>null</c>）时回退 hitbox-aware 几何距离。
    /// </summary>
    public static bool CanReach(ICombatFrame frame, ActionCatalogKey actionKey, in EntitySnapshot target, float maxRangeYalms) =>
        frame.IsActionTargetReachable(actionKey, target.ObjectId)
            ?? (FrameQuery.HitboxDistanceYalms(frame.Player, target) is { } distance && distance <= maxRangeYalms);

    /// <summary>
    /// 统一判定目标对指定技能是否可达：优先信任游戏原生判定（<c>true</c> 放行、<c>false</c> 拦截），
    /// 仅当原生未知（<c>null</c>）时回退调用方提供的几何距离布尔值。
    /// </summary>
    public static bool CanReach(ICombatFrame frame, ActionCatalogKey actionKey, ulong targetObjectId, bool withinGeometryRange) =>
        frame.IsActionTargetReachable(actionKey, targetObjectId) ?? withinGeometryRange;

    /// <summary>检查目标对指定技能是否未被游戏原生明确拒绝（即原生返回 <c>true</c> 或 <c>null</c>）。</summary>
    public static bool IsReachableOrUnknown(ICombatFrame frame, ActionCatalogKey actionKey, ulong targetObjectId) =>
        frame.IsActionTargetReachable(actionKey, targetObjectId) != false;

    /// <summary>
    /// 统一判定目标是否为首领/木桩，或在高难副本中 <see cref="EntitySnapshot.IsBoss"/> 未知（<c>null</c>）、
    /// 非 4 人本小怪且场上无其他已知首领实体的目标。
    /// </summary>
    public static bool IsBossOrHighEndTarget(ICombatFrame frame, in EntitySnapshot target)
    {
        if (target is ({ IsBoss: true } or { IsDummy: true }))
            return true;

        if (target.IsBoss is not null
            || frame.Encounter.IsHighEndDuty != true
            || DungeonTrashQuery.IsDungeonTrash(frame, in target))
        {
            return false;
        }

        foreach (ref readonly var e in frame.Entities.Span)
        {
            if (e.IsHostile == true && e.IsBoss == true)
                return false;
        }

        return true;
    }

    /// <summary>
    /// 统一判定可空目标是否为首领/木桩，或在高难副本中 <see cref="EntitySnapshot.IsBoss"/> 未知（<c>null</c>）且非 4 人本小怪的目标。
    /// </summary>
    public static bool IsBossOrHighEndTarget(ICombatFrame frame, EntitySnapshot? target) =>
        target is { } t && IsBossOrHighEndTarget(frame, in t);

    /// <summary>
    /// 统一判定目标是否为即将阵亡的非首领普通小怪（排除首领、木桩、玩家角色及血量未知目标），
    /// 覆盖高难/团本/四人本首领战内刷新的残血小怪（不局限于 <see cref="DungeonTrashQuery.IsDungeonTrash"/>）。
    /// </summary>
    public static bool IsDyingNonBossTarget(in EntitySnapshot target, int maxHpPercent = 10) =>
        target.IsBoss != true
        && target.IsDummy != true
        && target.IsPlayerCharacter != true
        && FrameQuery.HpPercent(target) is { } hp
        && hp <= maxHpPercent;
}
