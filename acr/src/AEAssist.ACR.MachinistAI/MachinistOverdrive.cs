using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>按人偶已运行时间和目标在场窗口评估自然收尾与提前结算。</summary>
internal static class MachinistOverdrive
{
    // 旧版宿主的职业库没有超档字段。仅通过共享动作目录查询，避免加载规则时中断整条能力技链。
    internal static readonly ActionCatalogKey Key = new("queen-overdrive");

    // 从召唤确认计时的首击、打桩枪和王室对撞机估值，包含普通寻敌与动作调度余量。
    internal const long FirstHitMs = 6_000;
    internal const long PileBunkerMs = MachinistJobFacts.QueenDurationMs + 2_000;
    internal const long LastHitMs = MachinistJobFacts.QueenDurationMs + 4_000;

    // 最晚按一拳的调度时间、两次收尾间隔和额外余量估算提前结算，终战另留伤害生效时间。
    private const long PunchMs = 1_500;
    private const long FinisherGapMs = 2_000;
    private const long ForcedFinishMs = PunchMs + FinisherGapMs + 500;
    private const long DamageDelayMs = 2_000;

    // 自然对撞机通常在量谱结束 3.3 秒后命中。少打一拳时可能更早，不能保证每次都能挽回末击。
    private const long ColliderCutoffMs = 3_300;
    // 倒数第三拳可能晚于召唤后第 9 秒。为拳击调度预留半秒，避免按量谱低估截掉的拳数。
    private const long TwoPunchWindowMs = 2 * PunchMs - 500;

    internal static bool ShouldUse(in MachinistContext ctx)
    {
        var robotMs = ctx.Gauge.RobotRemainingMs;
        if (!ctx.HasGauge || !ctx.Gauge.IsRobotActive || ctx.Level < MachinistJobFacts.QueensGambitLevel
            || robotMs <= 0 || robotMs > MachinistJobFacts.QueenDurationMs - MachinistJobFacts.QueenRecastMs
            || !ctx.Burst || ctx.Frame.Encounter.InCombat != true || ctx.Frame.ExecutionWindow.RemainingWeaveCapacity < 1)
            return false;

        // 玩家受限时不能下令，人偶仍能输出。没有时间轴事实时沿用外部停手预告。
        var now = ctx.EffectiveNowMs;
        if (ctx.Timeline.IsGlobalDowntimeAt(now, hasAttackableTarget: ctx.Attack.Target.ObjectId != 0))
            return false;
        var targetLossMs = ctx.Timeline.HasFacts
            ? ctx.Timeline.NextUntargetableStartMs(now) - now ?? long.MaxValue
            : ctx.NextDowntimeInMs;
        var fightMs = ctx.FightRemainingMs;
        var stopMs = Math.Min(fightMs, targetLossMs);
        var finishMs = ForcedFinishMs + ctx.TimingMarginMs;
        if (stopMs < finishMs || fightMs < finishMs + DamageDelayMs || ctx.TargetDespawnRemainingMs < stopMs)
            return false;

        // 打桩枪预计能命中后，只对全场转场争取对撞机，最多换两拳。终战仍按打桩枪时点截止。
        var afterTimerMs = stopMs - robotMs;
        if (afterTimerMs >= FinisherGapMs)
        {
            if (stopMs == fightMs || afterTimerMs >= ColliderCutoffMs - ctx.TimingMarginMs || robotMs > TwoPunchWindowMs)
                return false;
        }
        // 更早的窗口按同电量对撞机 390–780、三拳 360–720 评估。
        else if (afterTimerMs >= 0 && robotMs > 3 * PunchMs)
            return false;
        if (stopMs < fightMs && !MissesNaturalFinish(in ctx, stopMs, robotMs))
            return false;

        // 下一插仍赶得上就多留一拳。不要把超档插到野火和配对超荷之间。
        var latestOrderMs = Math.Min(stopMs, fightMs - DamageDelayMs) - finishMs;
        if (CanWaitForNextWeave(in ctx, Math.Min(latestOrderMs, robotMs - 1L)))
            return false;

        if (!MachinistActions.Catalog.TryGetEntry(Key, out var action))
            return false;

        var state = FrameQuery.Action(ctx.Frame, action.Key);
        return state is { ResolvedId: MachinistJobFacts.QueenOverdrive }
            && MachinistPolicy.Ready(state, action, ctx.Attack.NativeTarget)
            && TargetQuery.CanReach(ctx.Frame, action.Key, ctx.Attack.Target, MachinistJobFacts.OverdriveRangeYalms)
            && MachinistPolicy.UsesAutomaticBattery(ctx.CallbackContext, out _)
            && !ctx.WildfirePairReady
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, action.Key, MachinistJobFacts.OverdriveRecastMs);
    }

    private static bool CanWaitForNextWeave(in MachinistContext ctx, long latestOrderMs)
    {
        if (!ctx.Timeline.HasFacts)
            return ctx.NextWeaveDelayMs(forWildfire: false) <= latestOrderMs;

        var lockMs = ctx.Frame.ExecutionWindow.WeaveLockBudgetMs ?? MachinistContext.DefaultWeaveLockBudgetMs;
        var gcdMs = ctx.OgcdNextGcdMs;

        // 同拍第二插遇到行动锁，解锁后仍要能放下超档的动作锁，不能挤掉下一拍战技。
        if (ctx.HasSecondWeave)
        {
            var secondMs = ctx.NextAvailableSample(lockMs, latestOrderMs);
            if (secondMs <= latestOrderMs && secondMs + lockMs + ctx.TimingMarginMs < gcdMs)
                return true;
        }

        // 跨拍先等战技实际可用，再从其动作锁结束处查连续停手，沿用当前阶段的时钟。
        var nextGcdMs = ctx.NextAvailableSample(gcdMs, latestOrderMs - lockMs);
        return nextGcdMs <= latestOrderMs - lockMs
            && ctx.NextAvailableSample(nextGcdMs + lockMs, latestOrderMs) <= latestOrderMs;
    }

    private static bool MissesNaturalFinish(in MachinistContext ctx, long stopMs, long robotMs)
    {
        var returnMs = ctx.DowntimeEndInMs(stopMs, targetOnly: true);
        if (returnMs is not { } restart)
            return false;
        if (restart >= ctx.FightRemainingMs)
            return true;
        var naturalEnd = robotMs + (LastHitMs - MachinistJobFacts.QueenDurationMs) + ctx.TimingMarginMs;
        var briefReturnMs = 0L;
        if (restart < naturalEnd)
        {
            // 短暂回场后，只有另一段目标失效覆盖整个预计末击窗口才结算。中间仍可能回电。
            var earliest = robotMs + ColliderCutoffMs - ctx.TimingMarginMs;
            if (!ctx.Timeline.HasFacts || stopMs < robotMs + FinisherGapMs || restart >= earliest
                || ctx.DowntimeEndInMs(earliest, targetOnly: true) is not { } nextReturn || nextReturn < naturalEnd)
                return false;
            briefReturnMs = earliest - restart;
            restart = nextReturn;
        }

        // 超档会把下一次召唤锁住 15 秒。若回场更早，按停手前与回场后最多可用的回电战技核对余量。
        if (briefReturnMs == 0 && restart >= MachinistJobFacts.OverdriveRecastMs)
            return true;
        var gcd = ctx.Frame.ExecutionWindow.GcdDurationMs is > MachinistJobFacts.BlazingGcdMs and var measured
            ? measured : MachinistJobFacts.BaseGcdMs;
        var before = Math.Max(0, stopMs - ctx.OgcdNextGcdMs + gcd - 1) / gcd;
        var between = (briefReturnMs + gcd - 1) / gcd;
        var after = (Math.Max(0, MachinistJobFacts.OverdriveRecastMs - restart) + gcd - 1) / gcd;
        return ctx.Gauge.Battery + (before + between + after) * MachinistJobFacts.ToolBattery <= MachinistJobFacts.GaugeMax;
    }
}
