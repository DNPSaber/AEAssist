namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 面向受控职业时间轴脚本的只读帧查询扩展（零托管堆分配，不保留帧引用）。
/// </summary>
public static class TimelineFrameQuery
{
    /// <summary>检查本地玩家当前生效的队内位置是否等于指定位置（<see cref="PartyPosition.None"/> 恒返回 false）。</summary>
    public static bool IsPartyPosition(this in CombatFrame frame, PartyPosition position)
        => position != PartyPosition.None && frame.Player.PartyPosition == position;

    /// <summary>检查本地玩家当前生效的队内位置是否属于指定位掩码（<see cref="PartyPositionMask.All"/> 恒返回 true）。</summary>
    public static bool IsPartyPositionIn(this in CombatFrame frame, PartyPositionMask mask)
        => mask.Matches(frame.Player.PartyPosition);

    /// <summary>检查本地玩家身上是否存在指定状态（可选最小剩余持续毫秒数）。</summary>
    public static bool HasPlayerStatus(this in CombatFrame frame, uint statusId, long minRemainingMs = 0)
        => HasStatusOnTarget(in frame, frame.Player.ObjectId, statusId, minRemainingMs);

    /// <summary>获取本地玩家身上指定状态的剩余持续毫秒数（多条同 ID 状态取最大值；不存在或无剩余时间时返回 0）。</summary>
    public static long GetPlayerStatusRemainingMs(this in CombatFrame frame, uint statusId)
        => GetEntityStatusRemainingMs(in frame, frame.Player.ObjectId, statusId);

    /// <summary>获取指定实体身上指定状态的剩余持续毫秒数（多条同 ID 状态取最大值；不存在或无剩余时间时返回 0）。</summary>
    public static long GetEntityStatusRemainingMs(this in CombatFrame frame, ulong objectId, uint statusId)
    {
        if (objectId == 0 || statusId == 0)
            return 0L;

        var statuses = frame.Statuses.Span;
        var best = 0L;
        var slot = frame.StatusIndex.First(statuses, objectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (status.RemainingMs is { } remaining && remaining > best)
                    best = remaining;
            }

            return best;
        }

        if (!frame.StatusIndex.IsEmpty)
            return 0L;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == objectId
                && status.StatusId == statusId
                && status.RemainingMs is { } remaining
                && remaining > best)
            {
                best = remaining;
            }
        }

        return best;
    }

    /// <summary>检查小队任一成员（含本地玩家）身上是否存在指定状态（可选最小剩余持续毫秒数）。</summary>
    public static bool HasPartyStatus(this in CombatFrame frame, uint statusId, long minRemainingMs = 0)
    {
        var playerId = frame.Player.ObjectId;
        if (HasStatusOnTarget(in frame, playerId, statusId, minRemainingMs))
            return true;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            var memberId = party[i].ObjectId;
            if (memberId == 0 || memberId == playerId)
                continue;

            if (HasStatusOnTarget(in frame, memberId, statusId, minRemainingMs))
                return true;
        }

        return false;
    }

    /// <summary>检查任一 Boss 实体身上是否存在指定状态（可选最小剩余持续毫秒数）。</summary>
    public static bool HasBossStatus(this in CombatFrame frame, uint statusId, long minRemainingMs = 0)
    {
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsBoss == true && HasStatusOnTarget(in frame, entity.ObjectId, statusId, minRemainingMs))
                return true;
        }

        return false;
    }

    /// <summary>检查是否存在指定 <c>DataId</c>、存活且当前可选中的敌对实体。</summary>
    public static bool HasTargetableEnemy(this in CombatFrame frame, uint dataId)
        => TryFindEnemyByDataId(in frame, dataId, out _);

    /// <summary>查找首个匹配指定 <c>DataId</c>、存活且当前可选中的敌对实体快照（零分配）。</summary>
    public static bool TryFindEnemyByDataId(this in CombatFrame frame, uint dataId, out EntitySnapshot enemy)
    {
        if (dataId == 0)
        {
            enemy = default;
            return false;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.DataId == dataId
                && entity.IsTargetable == true
                && entity.IsHostile == true
                && entity.IsDead != true)
            {
                enemy = entity;
                return true;
            }
        }

        enemy = default;
        return false;
    }

    /// <summary>获取唯一匹配施法者的剩余读条时间。距离为玩家到施法者中心的三维距离减去施法者碰撞箱半径，达到阈值时计入。</summary>
    public static long? GetDistantCastRemainingMs(this in CombatFrame frame, uint casterDataId, uint actionId, float minDistanceYalms)
    {
        if (casterDataId == 0 || actionId == 0 || !float.IsFinite(minDistanceYalms) || minDistanceYalms < 0f
            || frame.Player.PositionYalms is not { } playerPosition || !Geometry.IsFinite(playerPosition))
            return null;

        EntitySnapshot? caster = null;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.DataId != casterDataId || entity.IsDead == true
                || entity.IsCasting != true || entity.CastActionId != actionId)
                continue;

            if (caster.HasValue)
                return null;

            caster = entity;
        }

        if (caster is not { PositionYalms: { } casterPosition, HitboxRadiusYalms: { } radius, CastRemainingMs: > 0 }
            || !Geometry.IsFinite(casterPosition) || !float.IsFinite(radius) || radius < 0f)
            return null;

        var distance = System.Numerics.Vector3.Distance(playerPosition, casterPosition) - radius;
        return float.IsFinite(distance) && distance >= minDistanceYalms ? caster.Value.CastRemainingMs : null;
    }

    /// <summary>获取指定 <c>ObjectId</c> 实体的当前血量百分比（0..100）；实体不存在或血量不可读时返回 null。</summary>
    public static double? GetEnemyHpPercent(this in CombatFrame frame, ulong objectId)
    {
        if (objectId == 0)
            return null;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId != objectId)
                continue;

            if (entity.CurrentHp is { } currentHp && entity.MaxHp is > 0 and var maxHp)
                return Math.Clamp((double)currentHp * 100.0 / maxHp, 0.0, 100.0);

            return null;
        }

        return null;
    }

    /// <summary>
    /// 统计血量比例低于 <paramref name="ratioThreshold"/> 的存活小队成员数（含玩家自身兜底），
    /// 并通过 <paramref name="hpSpread"/> 输出全队最高与最低血量比例之差（0..1）。
    /// </summary>
    public static int CountInjuredParty(this in CombatFrame frame, double ratioThreshold, out double hpSpread)
    {
        var injuredCount = 0;
        var validCount = 0;
        var minRatio = 1.0;
        var maxRatio = 0.0;

        var playerId = frame.Player.ObjectId;
        var seenPlayer = false;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == playerId)
                seenPlayer = true;

            if (member.IsDead == true
                || member.CurrentHp is not { } currentHp
                || member.MaxHp is not > 0)
            {
                continue;
            }

            var ratio = Math.Clamp((double)currentHp / member.MaxHp.Value, 0.0, 1.0);
            validCount++;
            if (ratio < minRatio)
                minRatio = ratio;
            if (ratio > maxRatio)
                maxRatio = ratio;
            if (ratio < ratioThreshold)
                injuredCount++;
        }

        if (!seenPlayer
            && frame.Player.IsDead != true
            && frame.Player.CurrentHp is { } playerHp
            && frame.Player.MaxHp is > 0)
        {
            var ratio = Math.Clamp((double)playerHp / frame.Player.MaxHp.Value, 0.0, 1.0);
            validCount++;
            if (ratio < minRatio)
                minRatio = ratio;
            if (ratio > maxRatio)
                maxRatio = ratio;
            if (ratio < ratioThreshold)
                injuredCount++;
        }

        hpSpread = validCount > 0 ? maxRatio - minRatio : 0.0;
        return injuredCount;
    }

    private static bool HasStatusOnTarget(in CombatFrame frame, ulong targetObjectId, uint statusId, long minRemainingMs)
    {
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (MatchesRemaining(in status, minRemainingMs))
                    return true;
            }

            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && MatchesRemaining(in status, minRemainingMs))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesRemaining(in StatusSnapshot status, long minRemainingMs)
    {
        if (minRemainingMs <= 0)
            return true;

        return status.RemainingMs is { } remaining && remaining >= minRemainingMs;
    }
}
