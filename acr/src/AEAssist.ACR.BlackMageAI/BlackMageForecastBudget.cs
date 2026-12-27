using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>
/// 黑魔法师停手/读条预算唯一来源：先排除已撤回、不同目标或不同阶段的提示，再对时间轴下一停手与
/// <see cref="WorldHints.NextDowntimeInMs"/> 取较早者；仅一方有效用该方，两者皆未知用 <see cref="UnknownMs"/> 哨兵。
/// 储备、倾泻、读条上限、移动计划与 <c>UsingWorldDowntime</c> 全部消费本值。
/// </summary>
internal readonly record struct BlackMageDowntimeBudget(
    long NextDowntimeInMs,
    long NextDowntimeDurationMs,
    bool UsingWorldDowntime,
    bool AutoRelaxEligible)
{
    /// <summary>停手未知哨兵（不解释为 0ms 立即停手，也不解释为永不停手）。</summary>
    public const long UnknownMs = long.MaxValue;

    /// <summary>未知停手预算。</summary>
    public static BlackMageDowntimeBudget Unknown => new(UnknownMs, 0L, UsingWorldDowntime: false, AutoRelaxEligible: false);

    /// <summary>是否已知下一停手时刻。</summary>
    public bool IsKnown => NextDowntimeInMs != UnknownMs;

    /// <summary>是否已知停手在当前时刻立即生效（0ms）。</summary>
    public bool IsImmediate => IsKnown && NextDowntimeInMs == 0;

    /// <summary>是否已知停手将在给定预算毫秒内到来。</summary>
    public bool IsImminent(long budgetMs) => IsKnown && NextDowntimeInMs <= budgetMs;

    /// <summary>解析本帧唯一停手预算。</summary>
    /// <param name="frame">当前战斗帧。</param>
    /// <param name="timeline">已刷新到当前时间轴代次的只读时间轴视图；无时间轴为 null。</param>
    /// <param name="timelineNowMs">时间轴推进毫秒。</param>
    /// <param name="hasAttackTarget">当前是否存在可攻击目标（用于区分单目标退场与全局停手）。</param>
    public static BlackMageDowntimeBudget Resolve(
        ICombatFrame frame,
        AcrTimelineView? timeline,
        long timelineNowMs,
        bool hasAttackTarget)
    {
        var hints = frame.WorldHints;
        var plan = hints.MovementPlan;
        var planAvailable = plan.IsAvailable;
        // 目标可选中感知计划来自同一世界来源；与当前可攻击目标状态互证，避免不同目标/已撤回提示。
        var targetableNow = planAvailable
            ? plan.HasValidTarget && !plan.CurrentlyUntargetable
            : hasAttackTarget;

        var timelineMs = UnknownMs;
        var timelineDurationMs = 0L;
        if (timeline is not null)
        {
            timelineMs = timeline.NextDowntimeInMs(timelineNowMs);
            if (timelineMs < 0)
                timelineMs = UnknownMs;
            // 单个主目标退场（不可选中且无行动锁定）不等于全局停手：仍有可攻击目标时跳到下一段真正的停手窗口。
            if (timelineMs == 0 && targetableNow
                && timeline.IsUntargetableAt(timelineNowMs)
                && !timeline.IsActionLockedAt(timelineNowMs))
            {
                timelineMs = NextTimelineDowntimeAfter(timeline, timelineNowMs);
            }
            if (timelineMs != UnknownMs)
                timelineDurationMs = ReadTimelineDurationMs(timeline, timelineNowMs, timelineMs);
        }

        var hintsMs = UnknownMs;
        var hintsDurationMs = 0L;
        if (hints.IsAvailable && hints.NextDowntimeInMs is { } hintMs and >= 0)
        {
            // 结束时刻必须晚于开始时刻；否则视为已撤回/不完整提示。
            if (hints.NextDowntimeEndInMs is { } hintEnd && hintEnd <= hintMs)
            {
                hintsMs = UnknownMs;
            }
            else
            {
                hintsMs = hintMs;
                hintsDurationMs = hints.NextDowntimeEndInMs is { } end ? end - hintMs : 0L;
            }
        }

        // 已知仍有可攻击目标时，世界提示的 0ms 停手属于另一目标（单目标退场），不当作全局停手。
        if (hintsMs == 0 && targetableNow)
        {
            hintsMs = UnknownMs;
            hintsDurationMs = 0L;
        }

        var planMs = UnknownMs;
        var planDurationMs = 0L;
        if (planAvailable)
        {
            if (plan.CurrentlyUntargetable)
            {
                planMs = 0;
            }
            else if (plan.NextUntargetableInMs >= 0)
            {
                planMs = plan.NextUntargetableInMs;
                planDurationMs = plan.NextUntargetableDurationMs > 0 ? plan.NextUntargetableDurationMs : 0L;
            }
        }

        long worldMs;
        long worldDurationMs;
        if (planMs == UnknownMs || (hintsMs != UnknownMs && hintsMs < planMs))
        {
            worldMs = hintsMs;
            worldDurationMs = hintsDurationMs > 0 ? hintsDurationMs : planMs == hintsMs ? planDurationMs : 0L;
        }
        else if (planMs < hintsMs || hintsMs == UnknownMs)
        {
            worldMs = planMs;
            worldDurationMs = planDurationMs > 0 ? planDurationMs : hintsMs == planMs ? hintsDurationMs : 0L;
        }
        else
        {
            worldMs = hintsMs;
            worldDurationMs = hintsDurationMs > 0 ? hintsDurationMs : planDurationMs;
        }

        var useWorld = worldMs != UnknownMs && (timelineMs == UnknownMs || worldMs <= timelineMs);
        // 仅由 MovementPlan.NextUntargetableInMs 推出的停手不单独放宽自动储备（与时间轴/WorldHints 的显式停手区分）。
        var autoRelaxEligible = hintsMs != UnknownMs || timelineMs != UnknownMs;
        if (useWorld)
            return new BlackMageDowntimeBudget(worldMs, worldDurationMs, UsingWorldDowntime: true, autoRelaxEligible);
        if (timelineMs != UnknownMs)
            return new BlackMageDowntimeBudget(timelineMs, timelineDurationMs, UsingWorldDowntime: false, AutoRelaxEligible: true);
        return new BlackMageDowntimeBudget(UnknownMs, 0L, UsingWorldDowntime: false, AutoRelaxEligible: false);
    }

    private static long NextTimelineDowntimeAfter(AcrTimelineView timeline, long timelineNowMs)
    {
        var afterMs = timelineNowMs == long.MaxValue ? long.MaxValue : timelineNowMs + 1;
        if (timeline.NextDowntimeStartMs(timelineNowMs, afterMs) is not { } startMs || startMs <= timelineNowMs)
            return UnknownMs;
        return startMs - timelineNowMs;
    }

    private static long ReadTimelineDurationMs(AcrTimelineView timeline, long timelineNowMs, long downtimeInMs)
    {
        var atMs = timelineNowMs > long.MaxValue - downtimeInMs ? long.MaxValue : timelineNowMs + downtimeInMs;
        if (timeline.DowntimeEndMs(timelineNowMs, atMs) is { } endMs && endMs > atMs)
            return endMs - atMs;
        return 0L;
    }
}

/// <summary>黑魔法师瞬发需求合并与覆盖判定（零分配纯函数）。</summary>
internal static class BlackMageForecastDemand
{
    /// <summary>
    /// 计算随机先验瞬发需求：CVaR-20%/均值加权需求与 P95 强制位移距离换算需求在重叠窗口取 <c>max</c>（不相加），
    /// 并夹在 <paramref name="maxReserveInstants"/> 内。先验无效时返回 0（由调用方按未知保守处理，不当作“无需保留”放宽）。
    /// </summary>
    public static int ComputeStochasticDemand(in CasterMobilityHints mob, int gcdMs, double alpha, int maxReserveInstants)
    {
        if (!mob.IsAvailable || !mob.HasStochasticPrior)
            return 0;

        var cvar = Math.Max(0f, mob.StochasticMoveDemandCvarGcds);
        var mean = Math.Max(0f, mob.ExpectedInstantDemandMeanGcds);
        var blended = (int)Math.Ceiling(alpha * cvar + (1.0 - alpha) * mean);

        var p95DistanceYalms = Math.Max(0f, mob.StochasticMoveDistanceP95Yalms);
        var p95MoveMs = p95DistanceYalms / BlackMageContext.PlayerMoveSpeedYps * 1_000.0;
        var p95Demand = p95MoveMs > 0.0
            ? (int)Math.Ceiling(p95MoveMs / Math.Max(1_500.0, gcdMs))
            : 0;

        return Math.Clamp(Math.Max(blended, p95Demand), 0, Math.Max(0, maxReserveInstants));
    }

    /// <summary>
    /// 合并短期移动计划需求（覆盖 <see cref="MovementPlanIntent.HorizonMs"/>）与随机先验需求
    /// （覆盖 <see cref="CasterMobilityHints.StochasticWindowHorizonMs"/>）：重叠取 <c>max</c> 不相加；
    /// 任一来源未覆盖的尾段按未知处理，不因另一来源较小而放松保守。
    /// </summary>
    public static int MergeInstantDemand(
        bool hasPlan, bool planAllDowntime, int planHorizonMs, int planDemandGcds,
        bool hasStoch, int stochHorizonMs, int stochDemandGcds,
        out bool coverageKnown)
    {
        if (planAllDowntime)
        {
            coverageKnown = true;
            return 0;
        }

        var planCovered = hasPlan && planHorizonMs > 0;
        var stochCovered = hasStoch && stochHorizonMs > 0;
        // 随机视界字段未由来源填充（生产当前为 0）时按未知处理；未知不能当作无限覆盖，也不能据此放宽保守。
        coverageKnown = hasStoch
            ? stochCovered && (!hasPlan || planCovered)
            : planCovered;

        var planDemand = hasPlan ? Math.Max(0, planDemandGcds) : 0;
        var stochDemand = hasStoch ? Math.Max(0, stochDemandGcds) : 0;
        if (hasPlan && hasStoch)
            return Math.Max(planDemand, stochDemand);
        return hasPlan ? planDemand : stochDemand;
    }
}
