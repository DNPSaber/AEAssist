using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;
using static AEAssist.ACR.MachinistAI.MachinistPolicy;

namespace AEAssist.ACR.MachinistAI;

/// <summary>已知停手时比较全金属和免费超荷的最早消费时机，保留整场枪管次数。</summary>
internal static class MachinistBarrelPlanner
{
    public static bool ShouldDelay(in MachinistContext ctx, long minUptimeMs)
    {
        var stopMs = ctx.NextDowntimeInMs;
        if (ctx.CircleBlocked || ctx.Level < MachinistJobFacts.FullMetalFieldLevel
            || stopMs >= MachinistJobFacts.ReadyDurationMs
            || stopMs != ctx.UptimeRemainingMs || ctx.DowntimeEndInMs(stopMs) is not { } resumeMs)
            return false;

        var lockMs = ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
        var fullMetalMs = EarliestFullMetal(in ctx, stopMs);
        if (HeatWeave(in ctx, fullMetalMs, lockMs, stopMs) + DowntimeHeatMinMs <= stopMs)
            return false;

        var now = ctx.EffectiveNowMs;
        var endMs = ctx.FightRemainingMs;
        var firstGcd = ctx.OgcdNextGcdMs;
        while (resumeMs < endMs)
        {
            var nextStop = Math.Min(endMs, ctx.Timeline.NextDowntimeStartMs(now, now + resumeMs) - now ?? long.MaxValue);
            if (nextStop <= resumeMs)
                return false;
            var returnGcd = Math.Max(resumeMs, fullMetalMs);
            if (!ctx.Coverage.IsPack)
            {
                var gcd = ctx.NextNormalGcdDurationMs;
                var deadline = returnGcd + gcd + HeatSequenceMs + ctx.TimingMarginMs;
                // 普通战技间隔内转好的工具要等下一拍。过热中保留较早出手的可能。
                var lastSlot = !ctx.IsOverheated && firstGcd < stopMs
                    ? firstGcd + (stopMs - 1 - firstGcd) / gcd * gcd
                    : stopMs - 1;
                returnGcd = Math.Max(
                    ToolSlot(in ctx, MachinistActions.ChainSaw, lastSlot, returnGcd, deadline),
                    ToolSlot(in ctx, MachinistActions.Anchor, lastSlot, returnGcd, deadline));
            }
            var heatMs = HeatWeave(in ctx, returnGcd, lockMs, nextStop);
            if (heatMs + DowntimeHeatMinMs <= nextStop)
            {
                // 原免费状态能覆盖则不移动。若仅差一插，保留停手前的全金属和枪管复唱。
                if (heatMs < MachinistJobFacts.ReadyDurationMs)
                    return false;
                if (ctx.HasSecondWeave && lockMs + minUptimeMs <= stopMs
                    && heatMs < lockMs + MachinistJobFacts.ReadyDurationMs)
                    return KeepsFutureUses(in ctx, lockMs, minUptimeMs, nextStop);
            }

            var barrelMs = resumeMs + lockMs + ctx.TimingMarginMs;
            if (barrelMs + minUptimeMs <= nextStop)
                return KeepsFutureUses(in ctx, barrelMs, minUptimeMs, nextStop);

            // 短暂接敌未必容得下枪管或免费超荷。只有已知下次回场且时钟前进时才继续。
            if (nextStop >= endMs || ctx.DowntimeEndInMs(nextStop) is not { } next || next <= resumeMs)
                break;
            stopMs = nextStop;
            firstGcd = resumeMs;
            resumeMs = next;
        }
        return false;
    }

    // 停手前已有机会使用的工具不重复计算。停手期间转好的工具最快在回场第一拍使用。
    private static long ToolSlot(in MachinistContext ctx, ActionCatalogEntry tool, long lastSlot, long firstMs, long deadlineMs)
    {
        if (FrameQuery.Action(ctx.Frame, tool.Key)?.CooldownRemainingMs is not { } readyMs
            || readyMs <= lastSlot || !ReadyForGcd(ctx.Frame, tool, ctx.Attack.NativeTarget, deadlineMs))
            return firstMs;

        var gcd = ctx.NextNormalGcdDurationMs;
        var at = firstMs + (Math.Max(0, readyMs - firstMs) + gcd - 1) / gcd * gcd;
        // 飞锯会产生掘地预备，独立超荷要等掘地消耗后才有机会插入。
        if (tool == MachinistActions.ChainSaw && ctx.CanPlanExcavator
            && FrameQuery.Action(ctx.Frame, MachinistActions.Excavator.Key)?.IsUnlocked == true)
            at += gcd;
        return at;
    }

    // 只挪用保住末轮后的余量。逐段检查推迟后的复唱是否撞上行动锁或停手，不逐拍模拟整场。
    private static bool KeepsFutureUses(in MachinistContext ctx, long delayMs, long minUptimeMs, long nextStop)
    {
        var now = ctx.EffectiveNowMs;
        if (!MachinistBurstForecast.Allows(in ctx, now + delayMs))
            return false;
        const long cycle = MachinistJobFacts.BurstRecastMs;
        var endMs = ctx.FightRemainingMs;
        if (endMs == long.MaxValue)
        {
            // 未知终战时只核对下一轮。若当前连续允许窗覆盖多轮，直接检查窗内最后一轮。
            var windowMs = ctx.Timeline.CurrentAllowedBurstEndMs(now) - now ?? 0;
            var lastCycle = Math.Max(1L, (windowMs - 1) / cycle);
            return KeepsBurstWindow(in ctx, now + lastCycle * cycle, delayMs);
        }

        var latest = endMs - minUptimeMs;
        if (delayMs > latest % cycle)
            return false;

        for (long i = 1; i <= latest / cycle; i++)
        {
            if (!KeepsBurstWindow(in ctx, now + i * cycle, delayMs))
                return false;
        }

        // 整批跳过停手前能完整使用的轮次。后续任一轮缺少执行窗口时保留原位。
        while (nextStop < endMs)
        {
            var nextUse = (nextStop - minUptimeMs - delayMs) / cycle + 1;
            if (nextUse > latest / cycle)
                break;
            if (ctx.DowntimeEndInMs(nextStop) is not { } restart || restart <= nextStop
                || restart > delayMs + nextUse * cycle)
                return false;
            nextStop = ctx.Timeline.NextDowntimeStartMs(now, now + restart) - now ?? endMs;
            if (nextStop <= restart)
                return false;
        }
        return true;
    }

    // 原位仍可能开出的枪管，顺延后必须有已知的允许窗承接。
    private static bool KeepsBurstWindow(in MachinistContext ctx, long original, long delayMs) =>
        MachinistBurstForecast.Allows(in ctx, original + delayMs)
        || MachinistBurstForecast.FirstOpportunity(in ctx, original, original + delayMs - 1) is null;

    private static long EarliestFullMetal(in MachinistContext ctx, long stopMs)
    {
        var at = ctx.OgcdNextGcdMs;
        if (ctx.IsOverheated && !ctx.IsLastOverheatStackSpent)
        {
            var stacks = StatusQuery.OwnedStacks(ctx.Frame, ctx.Frame.Player.ObjectId, MachinistJobFacts.OverheatedStatus) is > 0 and var ownedStacks
                ? ownedStacks
                : MachinistJobFacts.OverheatStacks;
            for (var i = 0; i < stacks && at < ctx.Gauge.OverheatRemainingMs; i++)
                at += MachinistJobFacts.BlazingGcdMs;
        }

        // 满钻仍优先。单体全金属尚未进入末段时也会先打可用的固定复唱工具。
        var gcd = ctx.NextNormalGcdDurationMs;
        if (!ctx.Coverage.IsPack &&
            (DrillCapsBy(ctx.Frame, ctx.Attack.NativeTarget, at + gcd - 1)
             || (stopMs - at > DowntimeFullMetalDumpMs && FixedToolReadyBy(ctx.Frame, ctx.Attack.NativeTarget, false, at))))
            at += gcd;
        return at;
    }

    // 这里只估算最早的插槽，实际开超荷仍须通过野火原始复唱、满钻和连击保护。
    private static long HeatWeave(in MachinistContext ctx, long gcdMs, long lockMs, long stopMs)
    {
        var firstMs = gcdMs + lockMs;
        var heatMs = Math.Max(firstMs, FrameQuery.Action(ctx.Frame, MachinistActions.Hypercharge.Key)?.CooldownRemainingMs ?? 0);
        if (ctx.WildfireState is { IsUnlocked: true, ResolvedId: MachinistJobFacts.Wildfire, CooldownRemainingMs: { } cd }
            && (ctx.Attack.Target.IsBoss == true || !ctx.WildfireBossOnly)
            && cd <= heatMs + HeatSequenceMs && Math.Max(firstMs, cd) + DowntimeWildfireMinMs <= stopMs)
        {
            var pairMs = Math.Max(firstMs, cd) + lockMs;
            if (!ctx.CanWeaveAfterNormalGcd || pairMs + lockMs + ctx.TimingMarginMs >= gcdMs + ctx.NextNormalGcdDurationMs)
                pairMs = Math.Max(pairMs, gcdMs + ctx.NextNormalGcdDurationMs + lockMs);
            heatMs = Math.Max(heatMs, pairMs);
        }
        return heatMs + ctx.TimingMarginMs;
    }
}
