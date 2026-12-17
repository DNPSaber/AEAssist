using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>
/// 武僧震脚微前瞻紧凑值快照（栈上值类型，总尺寸不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct MonkMiniState
{
    public MonkMiniState(
        int gcdMs,
        int gcdRemainingMs,
        byte pbCharges,
        byte pbMaxCharges,
        int pbNextChargeMs,
        byte pbStacks,
        byte beastChakraCount,
        int rofRemainingMs,
        int rofCdMs,
        int firesReplyLeftMs,
        int windsReplyLeftMs,
        int fightRemainingMs,
        int downtimeInMs)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        PbNextChargeMs = Math.Max(0, pbNextChargeMs);
        RofRemainingMs = Math.Max(0, rofRemainingMs);
        RofCdMs = Math.Max(0, rofCdMs);
        FiresReplyLeftMs = Math.Max(0, firesReplyLeftMs);
        WindsReplyLeftMs = Math.Max(0, windsReplyLeftMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        PbCharges = pbCharges;
        PbMaxCharges = pbMaxCharges;
        PbStacks = pbStacks;
        BeastChakraCount = beastChakraCount;
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int PbNextChargeMs { get; }
    public int RofRemainingMs { get; }
    public int RofCdMs { get; }
    public int FiresReplyLeftMs { get; }
    public int WindsReplyLeftMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public byte PbCharges { get; }
    public byte PbMaxCharges { get; }
    public byte PbStacks { get; }
    public byte BeastChakraCount { get; }
}

/// <summary>
/// 第 2 层武僧栈上确定性直线微前瞻器（K &lt;= 5 步因果推演，零堆分配纯静态方法）：
/// 以实时 <c>GcdMs</c> 无量纲尺度推演震脚必杀技是否落入当前红莲极意、充能是否可在下轮红莲前安全保留，
/// 以及红莲前预开震脚的最优提前窗口。
/// </summary>
internal static class MonkMicroRollout
{
    /// <summary>从当前帧 oGCD 上下文构造栈上紧凑推演状态。</summary>
    public static MonkMiniState FromOgcdContext(
        in MonkOgcdContext ctx,
        ActionStateSnapshot? pbState,
        long rofRemainingMs,
        byte beastChakraCount,
        byte pbStacks)
    {
        return new MonkMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, BaseGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            pbCharges: pbState?.CurrentCharges ?? 0,
            pbMaxCharges: pbState?.MaximumCharges ?? 1,
            pbNextChargeMs: ClampMs(pbState?.NextChargeRemainingMs ?? 0L),
            pbStacks: pbStacks,
            beastChakraCount: beastChakraCount,
            rofRemainingMs: ClampMs(rofRemainingMs),
            rofCdMs: ctx.Level >= RiddleOfFireLevel ? ClampMs(ctx.RofCd) : int.MaxValue,
            firesReplyLeftMs: ClampMs(MonkPolicy.Remaining(ctx.Frame, FiresRuminationStatus)),
            windsReplyLeftMs: ClampMs(MonkPolicy.Remaining(ctx.Frame, WindsRuminationStatus)),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs));
    }

    /// <summary>
    /// K &lt;= 5 步直线因果推演：从当前帧经 <c>GcdRemainingMs</c> 起手开震脚，
    /// 计入可能必需插队的临期回应战技（乾坤斗气弹/绝空拳），再推进 <c>3 - BeastChakraCount</c> 个震脚战技 GCD，
    /// 判断最终必杀技实际落地时刻是否仍在当前红莲极意有效期内（或终战前已无下一轮红莲可等）。
    /// </summary>
    public static bool CanCompleteBlitzInsideRof(in MonkMiniState state)
    {
        if (!HasNextRof(in state))
            return true;

        if (state.RofRemainingMs <= 0)
            return false;

        long elapsedMs = Math.Max(0, state.GcdRemainingMs);
        var urgentWindowMs = elapsedMs + 2L * state.GcdMs + MonkPolicy.ProcMarginMs;

        // 最多扣除 2 步即将过期的 100 级爆发回应战技，避免必杀链挤占临期高威收尾。
        if (state.FiresReplyLeftMs > elapsedMs && state.FiresReplyLeftMs <= urgentWindowMs)
            elapsedMs += state.GcdMs;

        if (state.WindsReplyLeftMs > elapsedMs && state.WindsReplyLeftMs <= urgentWindowMs)
            elapsedMs += state.GcdMs;

        var remainingPbGcds = Math.Max(0, BeastChakraCount - state.BeastChakraCount);
        for (var i = 0; i < remainingPbGcds; i++)
            elapsedMs += state.GcdMs;

        return elapsedMs <= state.RofRemainingMs;
    }

    /// <summary>
    /// 推演若当前不开震脚，等到下轮红莲极意预开窗（<c>RofCdMs - leadMs</c>）时充能是否会溢出，
    /// 以及届时距离停手与终战是否仍来得及开震脚并打出必杀技。
    /// </summary>
    public static bool CanHoldForNextRofWithoutOvercap(in MonkMiniState state)
    {
        if (!HasNextRof(in state))
            return false;

        var leadMs = ComputeOptimalPbPreBurstLeadMs(in state);
        var nextWindowAtMs = Math.Max(0L, (long)state.RofCdMs - leadMs);
        var timeToCapMs = ComputeTimeToChargeCapMs(in state);

        if (timeToCapMs <= nextWindowAtMs + state.GcdMs)
            return false;

        if ((long)state.FightRemainingMs <= nextWindowAtMs + 4L * state.GcdMs)
            return false;

        return state.DowntimeInMs <= nextWindowAtMs
            || (long)state.DowntimeInMs > nextWindowAtMs + 4L * state.GcdMs;
    }

    /// <summary>
    /// 基于 <c>GcdMs</c> 无量纲倍数计算红莲前预开震脚的最优提前量，
    /// 使第 3 枚兽形查克拉后的必杀技稳定落在红莲极意与团辅窗口内。
    /// </summary>
    public static long ComputeOptimalPbPreBurstLeadMs(in MonkMiniState state)
    {
        var remainingPbGcds = Math.Max(1, BeastChakraCount - state.BeastChakraCount);
        return ((2L * remainingPbGcds - 1L) * state.GcdMs) / 2L;
    }

    private static bool HasNextRof(in MonkMiniState state) =>
        state.RofCdMs < int.MaxValue
        && (long)state.FightRemainingMs > (long)state.RofCdMs + 4L * state.GcdMs
        && (long)state.DowntimeInMs > (long)state.RofCdMs + 4L * state.GcdMs;

    private static long ComputeTimeToChargeCapMs(in MonkMiniState state)
    {
        if (state.PbMaxCharges <= 1)
            return state.PbCharges >= 1 ? 0L : Math.Max(0L, state.PbNextChargeMs);

        if (state.PbCharges >= state.PbMaxCharges)
            return 0L;

        var missingBeforeCap = state.PbMaxCharges - 1 - state.PbCharges;
        return Math.Max(0L, (long)state.PbNextChargeMs)
            + (long)missingBeforeCap * PerfectBalanceRecastMs;
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;
}
