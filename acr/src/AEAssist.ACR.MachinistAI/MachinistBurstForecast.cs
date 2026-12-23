using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist.ACR.MachinistAI;

/// <summary>按当前帧的实时窗边界预测爆发许可。留资源可以等预告，推迟已能出手的动作则需要确定的窗口。</summary>
internal static class MachinistBurstForecast
{
    public static bool Allows(in MachinistContext ctx, long atMs) => AllowanceAt(in ctx, atMs) == true;

    public static bool MayOpen(in MachinistContext ctx, long atMs) => AllowanceAt(in ctx, atMs) != false;

    // 复唱可能落在禁止段里。只检查有机会重新开窗的边界，列表不要求按时间排序。
    public static long? FirstOpportunity(in MachinistContext ctx, long fromMs, long throughMs)
    {
        if (MayOpen(in ctx, fromMs))
            return fromMs;
        if (ctx.Policy.TimelineSource?.Current is not { PhaseGraph: null } schedule)
            return null;

        long? first = null;
        var windows = schedule.BurstWindows;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            var start = window.Mode == TimelineBurstMode.Allowed ? window.StartMs : window.EndMs;
            if (start > fromMs && start <= throughMs && start < (first ?? long.MaxValue) && MayOpen(in ctx, start))
                first = start;
        }
        return first;
    }

    private static bool? AllowanceAt(in MachinistContext ctx, long atMs)
    {
        var source = ctx.Policy.TimelineSource;
        if (source is null || source.BurstState is not { IsLive: true } live)
            return ctx.Timeline.IsBurstAllowed(atMs);

        var now = ctx.TimelineNowMs;
        var delay = atMs - now;
        if (delay <= 0)
            return live.Policy != TimelineBurstPolicy.Forbidden;

        if (live.Policy == TimelineBurstPolicy.Allowed)
        {
            if (delay <= live.WindowRemainingMs)
                return delay < live.WindowRemainingMs;
        }
        else if (live.Policy == TimelineBurstPolicy.Forbidden)
        {
            // 动态压爆发优先于静态表。下窗只预告起点，不能据此断言它能持续到任意时刻。
            if (live.NextWindowInMs == long.MaxValue || delay < live.NextWindowInMs)
                return false;
            if (delay == live.NextWindowInMs)
                return true;
        }

        // 阶段切换可能改变后续窗口。只用全局轴上可确认的独立区间，禁止窗优先。
        if (source.Current is not { PhaseGraph: null, BurstWindows: { Count: > 0 } windows })
            return null;

        var hasAllowed = false;
        var allowed = false;
        var newWindow = false;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (window.Mode == TimelineBurstMode.Forbidden)
            {
                if (atMs >= window.StartMs && atMs < window.EndMs)
                    return false;
                // 同一条全局允许窗可能被禁止段切开，解禁后是独立的新窗口。
                newWindow |= window.StartMs - now == live.WindowRemainingMs && atMs >= window.EndMs;
                continue;
            }
            hasAllowed = true;
            if (atMs < window.StartMs || atMs >= window.EndMs)
                continue;
            allowed = true;
            newWindow |= window.StartMs - now > live.WindowRemainingMs;
        }
        // 实时窗被截短后，静态表中原有的长窗不能单独证明还可继续使用。
        if (!hasAllowed)
            return null;
        return allowed && (live.Policy != TimelineBurstPolicy.Allowed || newWindow);
    }
}
