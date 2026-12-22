using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>4 人本小怪波次的零分配健康度快照。</summary>
public readonly record struct DungeonPackMetrics(
    bool IsDungeonTrash,
    int AliveCombatEnemies,
    float PackAvgHpPercent,
    float TargetHpPercent)
{
    /// <summary>判断当前怪群是否处于健康可交爆发阶段。</summary>
    public bool HasHealthyPack(float minSingleHp = 45f, float minPackAvgHp = 35f) =>
        (AliveCombatEnemies >= 3 && PackAvgHpPercent >= minPackAvgHp)
        || (AliveCombatEnemies >= 2 && PackAvgHpPercent >= 40f)
        || TargetHpPercent >= minSingleHp;

    /// <summary>判断当前小怪波次是否已进入残血收尾阶段（仅小怪战为真）。</summary>
    public bool IsDyingPack(float maxSingleHp = 25f, float maxPackAvgHp = 30f) =>
        IsDungeonTrash
        && ((AliveCombatEnemies <= 1 && TargetHpPercent <= maxSingleHp)
            || (AliveCombatEnemies >= 2 && PackAvgHpPercent <= maxPackAvgHp));
}

/// <summary>4 人本小怪场景识别与怪群血量统计查询（零堆分配）。</summary>
public static class DungeonTrashQuery
{
    /// <summary>宿主是否开启四人本道中残血留爆发。</summary>
    public static bool IsSaveBurstEnabled(ICombatFrame frame) => !frame.DungeonSaveBurstDisabled;

    /// <summary>判断当前目标是否处于 4 人本非 Boss 小怪战斗（高难、团本、Boss 与木桩均返回 false）。</summary>
    public static bool IsDungeonTrash(ICombatFrame frame, in EntitySnapshot target) =>
        frame.Encounter.IsDungeon == true
        && frame.Encounter.InBossBattle != true
        && target.IsBoss != true
        && target.IsDummy != true;

    /// <summary>单遍扫描 <see cref="ICombatFrame.Entities"/> 统计进战存活小怪数量与平均血量百分比。</summary>
    public static DungeonPackMetrics Measure(ICombatFrame frame, in EntitySnapshot target)
    {
        if (!IsDungeonTrash(frame, target))
            return new(false, 0, 100f, 100f);

        var targetHpPercent = ReadHpPercent(target);
        var count = 0;
        var hpSum = 0f;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsHostile == true
                && entity.IsTargetable == true
                && entity.IsDead != true
                && (entity.InCombat == true || entity.ObjectId == target.ObjectId))
            {
                count++;
                hpSum += ReadHpPercent(entity);
            }
        }

        if (count == 0)
            return new(true, 1, targetHpPercent, targetHpPercent);

        return new(true, count, hpSum / count, targetHpPercent);
    }

    private static float ReadHpPercent(in EntitySnapshot entity) =>
        entity.CurrentHp is { } currentHp && entity.MaxHp is { } maxHp && maxHp > 0
            ? Math.Clamp((float)currentHp / maxHp * 100f, 0f, 100f)
            : 100f;
}
