using System.Collections.Frozen;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Automation;

namespace AEAssist4.TargetSelector;

/// <summary>
/// 优雷卡 NM 与博兹雅单挑（Duel）预备怪选敌优先级辅助（零堆分配）：
/// 默认直接联动 <see cref="ForayActionCatalog"/> 的 64 个优雷卡 NM 与 6 个博兹雅/扎杜诺尔单挑前置怪静态表，
/// 同时保留显式 <c>NameId</c> 列表重载。
/// </summary>
public static class ForayPrepTargetHelper
{
    private static readonly uint[] EurekaNmPrepNameIds = BuildEurekaPrepNameIds();
    private static readonly uint[] BozjaDuelPrepNameIds = BuildBozjaPrepNameIds();
    private static readonly FrozenDictionary<uint, uint[]> PrepNameIdsByTerritory = BuildTerritoryPrepMap();

    /// <summary>预备怪命中基础加分。</summary>
    public const int PrepMobBaseBonus = 1000;

    /// <summary>已交战目标小幅优先加分。</summary>
    public const int EngagedBonus = 120;

    /// <summary>全部 64 个优雷卡 NM 的默认前置小怪 <c>BNpcNameId</c> 列表（零堆分配只读视图）。</summary>
    public static ReadOnlySpan<uint> DefaultEurekaNmPrepMobNameIds => EurekaNmPrepNameIds;

    /// <summary>全部 6 个博兹雅/扎杜诺尔单挑的默认前置小怪 <c>BNpcNameId</c> 列表（零堆分配只读视图）。</summary>
    public static ReadOnlySpan<uint> DefaultBozjaDuelPrepMobNameIds => BozjaDuelPrepNameIds;

    /// <summary>按区域 <paramref name="territoryId"/> 获取默认前置小怪 <c>BNpcNameId</c> 列表；非探索区域返回空跨度。</summary>
    public static ReadOnlySpan<uint> GetDefaultPrepMobNameIdsForTerritory(uint territoryId) =>
        territoryId != 0u && PrepNameIdsByTerritory.TryGetValue(territoryId, out var ids)
            ? ids
            : ReadOnlySpan<uint>.Empty;

    private static uint[] BuildEurekaPrepNameIds()
    {
        var preps = ForayActionCatalog.EurekaNmPreps;
        var ids = new uint[preps.Length];
        for (var i = 0; i < preps.Length; i++)
            ids[i] = preps[i].PrepMobNameId;
        return ids;
    }

    private static uint[] BuildBozjaPrepNameIds()
    {
        var preps = ForayActionCatalog.BozjaDuelPreps;
        var ids = new uint[preps.Length];
        for (var i = 0; i < preps.Length; i++)
            ids[i] = preps[i].PrepMobNameId;
        return ids;
    }

    private static FrozenDictionary<uint, uint[]> BuildTerritoryPrepMap()
    {
        var map = new Dictionary<uint, List<uint>>();
        foreach (var e in ForayActionCatalog.EurekaNmPreps)
        {
            if (!map.TryGetValue(e.TerritoryId, out var list))
                map[e.TerritoryId] = list = [];
            if (e.PrepMobNameId != 0u && !list.Contains(e.PrepMobNameId))
                list.Add(e.PrepMobNameId);
        }
        foreach (var b in ForayActionCatalog.BozjaDuelPreps)
        {
            if (!map.TryGetValue(b.TerritoryId, out var list))
                map[b.TerritoryId] = list = [];
            if (b.PrepMobNameId != 0u && !list.Contains(b.PrepMobNameId))
                list.Add(b.PrepMobNameId);
        }

        var frozen = new Dictionary<uint, uint[]>(map.Count);
        foreach (var (territoryId, list) in map)
            frozen[territoryId] = [.. list];
        return frozen.ToFrozenDictionary();
    }

    /// <summary>判断给定 <paramref name="nameId"/> 是否属于预备怪列表。</summary>
    public static bool IsPrepMob(uint nameId, ReadOnlySpan<uint> prepMobNameIds)
    {
        if (nameId == 0u || prepMobNameIds.IsEmpty)
            return false;

        for (var i = 0; i < prepMobNameIds.Length; i++)
        {
            if (prepMobNameIds[i] == nameId)
                return true;
        }
        return false;
    }

    /// <summary>为单个候选目标计算预备怪选敌评分（越低优先级越弱；非有效敌对目标返回负值）。</summary>
    public static float ScorePrepTarget(
        in EntitySnapshot entity,
        uint entityNameId,
        Vector3 playerPos,
        ReadOnlySpan<uint> prepMobNameIds)
    {
        if (entity.ObjectId == 0UL
            || entity.IsHostile != true
            || entity.IsDead == true
            || entity.IsTargetable == false)
        {
            return -1f;
        }

        if (!IsPrepMob(entityNameId, prepMobNameIds))
            return -1f;

        var score = (float)PrepMobBaseBonus;
        if (entity.InCombat == true)
            score += EngagedBonus;

        if (entity.PositionYalms is { } pos)
        {
            var dist = Vector3.Distance(playerPos, pos);
            score -= MathF.Min(dist, 200f);
        }

        return score;
    }

    /// <summary>从实体列表中选出得分最高的预备怪目标。</summary>
    public static bool TryPickBestPrepTarget(
        ReadOnlySpan<EntitySnapshot> entities,
        Vector3 playerPos,
        ReadOnlySpan<uint> prepMobNameIds,
        Func<ulong, uint> getNameId,
        out ulong targetObjectId)
    {
        targetObjectId = 0UL;
        if (entities.IsEmpty || prepMobNameIds.IsEmpty)
            return false;

        var bestScore = -1f;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            var nameId = getNameId(e.ObjectId);
            var score = ScorePrepTarget(in e, nameId, playerPos, prepMobNameIds);
            if (score > bestScore)
            {
                bestScore = score;
                targetObjectId = e.ObjectId;
            }
        }

        return targetObjectId != 0UL;
    }

    /// <summary>按区域默认前置怪静态表（直接读取 <see cref="EntitySnapshot.BattleNpcNameId"/>）选出最优预备怪目标。</summary>
    public static bool TryPickBestPrepTargetForTerritory(
        ReadOnlySpan<EntitySnapshot> entities,
        Vector3 playerPos,
        uint territoryId,
        out ulong targetObjectId)
    {
        targetObjectId = 0UL;
        var prepMobNameIds = GetDefaultPrepMobNameIdsForTerritory(territoryId);
        if (entities.IsEmpty || prepMobNameIds.IsEmpty)
            return false;

        var bestScore = -1f;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            var nameId = e.BattleNpcNameId ?? 0u;
            var score = ScorePrepTarget(in e, nameId, playerPos, prepMobNameIds);
            if (score > bestScore)
            {
                bestScore = score;
                targetObjectId = e.ObjectId;
            }
        }

        return targetObjectId != 0UL;
    }
}
