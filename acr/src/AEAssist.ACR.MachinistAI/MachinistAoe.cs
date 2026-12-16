using AEAssist4.ACR.Common;
using AEAssist4.Jobs.Machinist;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.MachinistAI;

/// <summary>按朝向当前目标的扇形统计AoE覆盖与自身毒菌状态，不保存借用帧。</summary>
internal static class MachinistAoe
{
    public static bool PreferCrossbow(ICombatFrame frame, in EntitySnapshot target,
        ReadOnlySpan<EntitySnapshot> enemies, byte level, int coneHits, ulong? nativeTarget)
    {
        var circleHits = target.PositionYalms is { } position
            ? TargetQuery.CountHostileInCircle(enemies, position, MachinistJobFacts.AbilityAoeRadiusYalms)
            : 1;
        return PreferCrossbow(frame, level, coneHits, circleHits, nativeTarget);
    }

    public static bool PreferCrossbow(ICombatFrame frame, byte level, int coneHits, int circleHits, ulong? nativeTarget)
    {
        var crossbow = CrossbowPotency(level);
        var shot = level < MachinistJobFacts.BlazingShotLevel ? MachinistJobFacts.HeatBlastPotency
            : level >= MachinistJobFacts.EnhancedDrillLevel ? MachinistJobFacts.BlazingPotency : MachinistJobFacts.BasicBlazingPotency;
        var splash = 1 + Math.Max(0, circleHits - 1) * MachinistJobFacts.ChargeShotSplashMultiplier;
        // 每次单体过热弹缩短两组各半层充能；升级后的两组能力技都带溅射。
        var renewedShots = (ChargeDamage(frame, MachinistActions.Gauss, splash, nativeTarget)
            + ChargeDamage(frame, MachinistActions.Ricochet, splash, nativeTarget))
            * MachinistJobFacts.BlazingRecastAdvanceMs / MachinistJobFacts.ChargeShotRecastMs;
        return crossbow * coneHits >= shot + MachinistJobFacts.OverheatedPotencyBonus + renewedShots;
    }

    public static int CrossbowPotency(byte level) => level >= MachinistJobFacts.EnhancedDrillLevel
        ? MachinistJobFacts.AutoCrossbowPotency : MachinistJobFacts.BasicAutoCrossbowPotency;

    private static float ChargeDamage(ICombatFrame frame, ActionCatalogEntry entry, float splash, ulong? nativeTarget)
    {
        if (!ActionReadyQuery.TryUnlockedResolved(FrameQuery.Action(frame, entry.Key), out var actual, nativeTarget)
            || !MachinistActions.Accepts(entry, actual))
            return 0;
        var upgraded = actual is MachinistJobFacts.DoubleCheck or MachinistJobFacts.Checkmate;
        var potency = upgraded ? MachinistJobFacts.ChargeShotPotency : MachinistJobFacts.BasicChargeShotPotency;
        return potency * (actual == MachinistJobFacts.GaussRound ? 1 : splash);
    }

    public static MachinistConeCoverage MeasureCone(ICombatFrame frame, in EntitySnapshot target,
        ReadOnlySpan<EntitySnapshot> enemies, in AoeCone cone, bool measureDots)
    {
        // 当前目标也必须在 12m 扇形内且可达，不能因近处杂怪而向远处/隔墙目标提交短射程技能。
        if (!TargetQuery.CanReach(frame, MachinistActions.Spread.Key, in target, MachinistJobFacts.AoeRangeYalms)
            || !cone.Contains(target))
            return default;

        var canMeasureDots = measureDots
            && TargetQuery.CanReach(frame, MachinistActions.Bioblaster.Key, in target, MachinistJobFacts.AoeRangeYalms);
        var hits = 0;
        var includesTarget = false;
        long missingDotMs = 0;
        // 第三个最早到期的毒菌决定何时有足够目标需要刷新。
        Span<long> earliest = stackalloc long[MachinistJobFacts.AoeMinimumTargets];
        earliest.Fill(long.MaxValue);
        foreach (ref readonly var entity in enemies)
        {
            if (!TargetQuery.CanBeHitByAoe(entity)
                || !cone.Contains(entity)
                || !TargetQuery.IsReachableOrUnknown(frame, MachinistActions.Spread.Key, entity.ObjectId))
                continue;
            hits++;
            includesTarget |= entity.ObjectId == target.ObjectId;
            if (!canMeasureDots)
                continue;
            var remaining = Math.Max(0, FrameQuery.OwnedStatusRemaining(frame, entity.ObjectId, MachinistJobFacts.BioblasterStatus) ?? 0);
            missingDotMs += Math.Max(0, MachinistJobFacts.BioblasterDurationMs - remaining);
            for (var index = 0; index < earliest.Length; index++)
            {
                if (remaining >= earliest[index])
                    continue;
                (earliest[index], remaining) = (remaining, earliest[index]);
            }
        }

        return new(hits, includesTarget, earliest[^1] == long.MaxValue ? null : earliest[^1], missingDotMs);
    }

    public static bool TryAim(in PlayerSnapshot player, in EntitySnapshot target, out AoeCone cone)
    {
        cone = default;
        if (player.PositionYalms is not { } origin || target.PositionYalms is not { } position)
            return false;

        var direction = position - origin;
        var facing = direction.X != 0 || direction.Z != 0
            ? MathF.Atan2(direction.X, direction.Z)
            : player.FacingRadians ?? float.NaN;
        cone = new(origin, facing, MachinistJobFacts.AoeRangeYalms, MachinistJobFacts.AoeHalfAngleRadians);
        return true;
    }
}
