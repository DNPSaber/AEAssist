using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Bard;

namespace AEAssist.ACR.BardAI.Core;

/// <summary>单帧目标分析结果纯值：主目标、可选双目标 DoT 副目标及 5y 圆 / 12y 扇形群怪计数。</summary>
public readonly record struct BardTargetInfo(
    bool HasPrimary,
    EntitySnapshot Primary,
    ulong? NativeTargetObjectId,
    bool PrimaryDotBlacklisted,
    bool PrimaryDying,
    long PrimaryCausticRemainingMs,
    long PrimaryStormRemainingMs,
    bool HasSecondaryDotTarget,
    EntitySnapshot SecondaryDotTarget,
    long SecondaryCausticRemainingMs,
    long SecondaryStormRemainingMs,
    int AoeCircleCount,
    int AoeConeCount,
    DungeonPackMetrics Pack = default);

/// <summary>零分配目标分析器：准入主目标、筛选第二焦点 DoT 目标并统计诗人 5y 圆 / 12y 扇形命中数。</summary>
public static class BardTargetAnalyzer
{
    /// <summary>诗人远程战技与能力技基础射程（雅尔姆）。</summary>
    public const float WeaponRangeYalms = 25f;

    /// <summary>影噬箭 / 死亡箭雨圆形范围半径（雅尔姆）。</summary>
    public const float AoeCircleRadiusYalms = 5f;

    /// <summary>百首龙牙箭扇形射程（雅尔姆）。</summary>
    public const float AoeConeRangeYalms = 12f;

    /// <summary>百首龙牙箭扇形半角（90° 扇形 = π/4 弧度）。</summary>
    public const float AoeConeHalfAngleRadians = MathF.PI / 4f;

    private const int DyingHpPercentThreshold = 5;
    private const long MinDotLifeRemainingMs = 12_000;

    /// <summary>针对指定候选目标在栈上分析主目标、第二 DoT 焦点目标与 AoE 覆盖（零堆分配，不复用当前硬目标）。</summary>
    public static BardTargetInfo AnalyzeForTarget(
        ICombatFrame frame,
        in EntitySnapshot primary,
        AcrTimelineView timeline,
        long timelineNowMs) =>
        AnalyzeCore(frame, in primary, nativeTargetId: null, timeline, timelineNowMs);

    /// <summary>在单帧栈上分析主目标、第二 DoT 焦点目标与 AoE 覆盖（零堆分配）。</summary>
    public static BardTargetInfo Analyze(ICombatFrame frame, AcrTimelineView timeline, long timelineNowMs)
    {
        if (!TargetQuery.TryAttackTarget(frame, out var primary, out var nativeTargetId, WeaponRangeYalms))
            return default;

        return AnalyzeCore(frame, in primary, nativeTargetId, timeline, timelineNowMs);
    }

    private static BardTargetInfo AnalyzeCore(
        ICombatFrame frame,
        in EntitySnapshot primary,
        ulong? nativeTargetId,
        AcrTimelineView timeline,
        long timelineNowMs)
    {

        var primaryBlacklisted = timeline.IsDotBlacklisted(primary.DataId);
        var primaryDying = IsDyingTarget(frame, in primary, timeline, timelineNowMs);
        var primaryCaustic = ReadCausticRemainingMs(frame, primary.ObjectId);
        var primaryStorm = ReadStormRemainingMs(frame, primary.ObjectId);

        var entities = frame.Entities.Span;
        var circleCount = primary.PositionYalms is not null
            ? TargetQuery.CountHostileInCircle(entities, primary.PositionYalms, AoeCircleRadiusYalms)
            : 1;
        if (circleCount == 0 && primary.IsHostile == true)
            circleCount = 1;

        var coneCount = CountConeHits(frame, in primary, entities);
        var pack = DungeonTrashQuery.Measure(frame, in primary);

        var hasSecondary = false;
        EntitySnapshot secondary = default;
        var secondaryCaustic = 0L;
        var secondaryStorm = 0L;

        var allowBossPairScan = false;
        if (circleCount > 2 && primary.IsBoss == true)
        {
            var bossCount = 0;
            foreach (ref readonly var entity in entities)
            {
                if (entity.IsHostile == true && entity.IsTargetable == true && entity.IsDead == false && entity.IsBoss == true)
                    bossCount++;
            }

            allowBossPairScan = bossCount == 2;
        }

        // 仅在 <= 2 目标顺劈窗口、关闭群攻或双 Boss 共存（忽略近身临时小怪干扰）时寻找第二 DoT 焦点；其余 3+ 群怪由 AoE 技能主导。
        if (frame.AoeDisabled || circleCount <= 2 || allowBossPairScan)
        {
            // 64 级起风暴/毒咬升级为狂风蚀箭/烈毒咬箭；按有效等级查对应形态，避免低等级拿 64 级键做原生可达判定。
            var effectiveLevel = RoutineGuard.EffectiveLevel(frame);
            var stormKey = BardActions.EntryOf(effectiveLevel >= 64 ? BardAction.Stormbite : BardAction.Windbite).Key;
            var causticKey = BardActions.EntryOf(effectiveLevel >= 64 ? BardAction.CausticBite : BardAction.VenomousBite).Key;
            var ironJawsKey = BardActions.EntryOf(BardAction.IronJaws).Key;
            Span<ulong> candidateIds = stackalloc ulong[8];
            var candidateCount = TargetSelection.Collect(frame, candidateIds);
            for (var i = 0; i < candidateCount; i++)
            {
                var id = candidateIds[i];
                if (id == 0 || id == primary.ObjectId)
                    continue;
                if (!FrameQuery.TryFindEntity(frame, id, out var candidate))
                    continue;
                if (candidate.IsHostile != true || candidate.IsTargetable != true || candidate.IsDead != false)
                    continue;
                if (circleCount > 2 && candidate.IsBoss != true)
                    continue;
            if (!TargetQuery.CanReach(frame, stormKey, in candidate, WeaponRangeYalms)
                || !TargetQuery.CanReach(frame, causticKey, in candidate, WeaponRangeYalms)
                || (effectiveLevel >= 56 && !TargetQuery.CanReach(frame, ironJawsKey, in candidate, WeaponRangeYalms)))
                continue;
                if (timeline.IsDotBlacklisted(candidate.DataId) || IsDyingTarget(frame, in candidate, timeline, timelineNowMs))
                    continue;

                hasSecondary = true;
                secondary = candidate;
                secondaryCaustic = ReadCausticRemainingMs(frame, candidate.ObjectId);
                secondaryStorm = ReadStormRemainingMs(frame, candidate.ObjectId);
                break;
            }
        }

        return new BardTargetInfo(
            HasPrimary: true,
            Primary: primary,
            NativeTargetObjectId: nativeTargetId,
            PrimaryDotBlacklisted: primaryBlacklisted,
            PrimaryDying: primaryDying,
            PrimaryCausticRemainingMs: primaryCaustic,
            PrimaryStormRemainingMs: primaryStorm,
            HasSecondaryDotTarget: hasSecondary,
            SecondaryDotTarget: secondary,
            SecondaryCausticRemainingMs: secondaryCaustic,
            SecondaryStormRemainingMs: secondaryStorm,
            AoeCircleCount: circleCount,
            AoeConeCount: coneCount,
            Pack: pack);
    }

    private static long ReadCausticRemainingMs(ICombatFrame frame, ulong objectId) =>
        Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, objectId, BardJobStatusIds.CausticBite, BardJobStatusIds.VenomousBite) ?? 0L);

    private static long ReadStormRemainingMs(ICombatFrame frame, ulong objectId) =>
        Math.Max(0L, FrameQuery.OwnedStatusRemaining(frame, objectId, BardJobStatusIds.Stormbite, BardJobStatusIds.Windbite) ?? 0L);

    private static bool IsDyingTarget(ICombatFrame frame, in EntitySnapshot entity, AcrTimelineView timeline, long timelineNowMs)
    {
        if (entity.IsDummy == true)
            return false;

        if (timeline.FightEndMs is { } fightEnd && fightEnd - timelineNowMs < MinDotLifeRemainingMs)
            return true;

        if (timeline.TargetDespawnMs(entity.DataId) is { } despawn && despawn - timelineNowMs < MinDotLifeRemainingMs)
            return true;

        if (!TargetQuery.IsBossOrHighEndTarget(frame, in entity) && FrameQuery.HpPercent(in entity) is <= DyingHpPercentThreshold)
            return true;

        return false;
    }

    private static int CountConeHits(ICombatFrame frame, in EntitySnapshot primary, ReadOnlySpan<EntitySnapshot> entities)
    {
        var coneKey = BardActions.EntryOf(BardAction.Ladonsbite).Key;
        var player = frame.Player;
        if (player.PositionYalms is not { } origin || primary.PositionYalms is not { } targetPos)
        {
            return primary.IsHostile == true && TargetQuery.IsReachableOrUnknown(frame, coneKey, primary.ObjectId)
                ? 1
                : 0;
        }

        var delta = targetPos - origin;
        var facing = delta.X != 0f || delta.Z != 0f
            ? MathF.Atan2(delta.X, delta.Z)
            : player.FacingRadians ?? 0f;

        var cone = new AoeCone(origin, facing, AoeConeRangeYalms, AoeConeHalfAngleRadians);
        if (!TargetQuery.CanReach(frame, coneKey, primary.ObjectId, cone.Contains(primary)))
            return 0;

        var count = 0;
        foreach (ref readonly var entity in entities)
        {
            if (TargetQuery.CanBeHitByAoe(entity)
                && cone.Contains(entity)
                && TargetQuery.IsReachableOrUnknown(frame, coneKey, entity.ObjectId))
            {
                count++;
            }
        }

        return count;
    }
}
