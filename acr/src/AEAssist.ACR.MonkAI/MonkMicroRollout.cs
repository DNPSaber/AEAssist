using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Monk;
using static AEAssist4.Jobs.Monk.MonkJobFacts;

namespace AEAssist.ACR.MonkAI;

/// <summary>武僧终战/停手微搜索候选动作枚举。</summary>
internal enum MonkEndAction : byte
{
    None = 0,
    BlitzPhantomRush = 1,
    BlitzElixirBurst = 2,
    BlitzRisingPhoenix = 3,
    BlitzCelestial = 4,
    FiresReply = 5,
    WindsReply = 6,
    SixSidedStar = 7,
    DragonKick = 8,
    Bootshine = 9,
    TwinSnakes = 10,
    TrueStrike = 11,
    Demolish = 12,
    SnapPunch = 13,
}

/// <summary>武僧当前身形（用于终战/停手微前瞻模拟）。</summary>
internal enum MonkSimForm : byte
{
    None = 0,
    OpoOpo = 1,
    Raptor = 2,
    Coeurl = 3,
}

/// <summary>武僧终战/停手窗口不可变搜索环境参数（栈上只读结构体）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct MonkEndWindowInput
{
    public MonkEndWindowInput(
        int windowMs,
        int gcdMs,
        int rofRemainingMs,
        int bhRemainingMs,
        int medicatedRemainingMs,
        int raidBuffRemainingMs,
        byte level,
        byte hits,
        MonkOpenerBlitzPattern openerPattern,
        bool preferDoubleLunarOpener,
        bool continuesAfterWindow)
    {
        WindowMs = windowMs;
        GcdMs = Math.Max(1_000, gcdMs);
        RofRemainingMs = Math.Max(0, rofRemainingMs);
        BhRemainingMs = Math.Max(0, bhRemainingMs);
        MedicatedRemainingMs = Math.Max(0, medicatedRemainingMs);
        RaidBuffRemainingMs = Math.Max(0, raidBuffRemainingMs);
        Level = level;
        Hits = Math.Max((byte)1, hits);
        OpenerPattern = openerPattern;
        PreferDoubleLunarOpener = preferDoubleLunarOpener;
        ContinuesAfterWindow = continuesAfterWindow;
    }

    public int WindowMs { get; }
    public int GcdMs { get; }
    public int RofRemainingMs { get; }
    public int BhRemainingMs { get; }
    public int MedicatedRemainingMs { get; }
    public int RaidBuffRemainingMs { get; }
    public byte Level { get; }
    public byte Hits { get; }
    public MonkOpenerBlitzPattern OpenerPattern { get; }
    public bool PreferDoubleLunarOpener { get; }
    public bool ContinuesAfterWindow { get; }
}

/// <summary>武僧终战/停手微搜索可变推演状态（值传递，零堆分配）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct MonkEndWindowState
{
    public int ElapsedMs;
    public int FiresReplyLeftMs;
    public int WindsReplyLeftMs;
    public int BlitzLeftMs;
    public byte PbStacks;
    public MonkBeastChakra Bc1;
    public MonkBeastChakra Bc2;
    public MonkBeastChakra Bc3;
    public byte BeastCount;
    public byte OpoFury;
    public byte RaptorFury;
    public byte CoeurlFury;
    public byte Chakra;
    public MonkSimForm Form;
    public bool LunarOpen;
    public bool SolarOpen;
    public bool HasFormless;
    public int OpenerBlitzCount;
}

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

    private const int EndSearchMaxDepth = 6;
    private const int EndSearchMaxNodes = 128;
    private const int EndSearchSafetyMarginMs = 50;
    private const byte DeepMeditationUnlockLevel = 38;
    private const byte EnhancedBrotherhoodUnlockLevel = 88;
    private const byte BrotherhoodChakraCap = 10;
    private const float GuaranteedCritRelativeMultiplier = 1.3925f;
    private const float MedicatedDamageMultiplier = 1.10f;
    private const float RaidBuffApproximateMultiplier = 1.15f;

    /// <summary>
    /// 终战/停手最后 1–6 GCD 栈上精确微搜索（零堆分配，&lt; 2 μs）：
    /// 仅当 <c>min(FightRemainingMs, DowntimeInMs) &lt;= 6 * GcdMs</c> 且近战可达单体路径时激活；
    /// 显式推演必杀技、双回应战技、残余震脚、三系功力战技与双倍冷却收尾的六合星导脚。
    /// </summary>
    public static MonkEndAction TryPickEndWindowAction(in MonkGcdContext ctx)
    {
        var windowLong = Math.Min(ctx.FightRemainingMs, ctx.DowntimeInMs);
        if (windowLong <= 0 || windowLong > 6L * ctx.GcdMs)
            return MonkEndAction.None;

        if (!ctx.IsCombatActive || !ctx.WithinMeleeRange || !ctx.MeleeReachable || ctx.UseAoeCombo)
            return MonkEndAction.None;

        var gauge = ctx.Gauge;
        var pbStacks = ctx.PbStacks;
        var beastCount = MonkPolicy.CountBeastChakras(in gauge);
        if (pbStacks == 0
            && beastCount < BeastChakraCount
            && MonkPolicy.IsPerfectBalanceRecentlyUsed(ctx.Frame)
            && !ctx.DumpSoon)
        {
            return MonkEndAction.None;
        }

        var gcdMs = ClampPositiveMs(ctx.GcdMs, BaseGcdMs);
        var gcdRemMs = ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L);
        var windowMs = ClampMs(windowLong);
        if (gcdRemMs > windowMs)
            return MonkEndAction.None;

        var rofRemMs = ClampMs(MonkPolicy.Remaining(ctx.Frame, RiddleOfFireStatus));
        var bhRemMs = ClampMs(MonkPolicy.Remaining(ctx.Frame, BrotherhoodStatus));
        var medicatedRemMs = ClampMs(MonkPolicy.Remaining(ctx.Frame, BurstPotionGuard.MedicatedStatusId));
        var raidBuffRemMs = ClampMs(ctx.Policy.ReadRaidBuffRemainingCached(ctx.Frame, ctx.Target?.ObjectId));
        var firesLeftMs = ctx.FiresReplyLeft > 0 ? ClampMs(ctx.FiresReplyLeft) : -1;
        var windsLeftMs = ctx.WindsReplyLeft > 0 ? ClampMs(ctx.WindsReplyLeft) : -1;
        var blitzLeftMs = beastCount >= BeastChakraCount || gauge.BlitzRemainingMs > 0
            ? (gauge.BlitzRemainingMs > 0 ? ClampMs(gauge.BlitzRemainingMs) : BlitzDurationMs)
            : -1;

        var form = MonkSimForm.None;
        if (MonkPolicy.HasStatus(ctx.Frame, CoeurlFormStatus))
            form = MonkSimForm.Coeurl;
        else if (MonkPolicy.HasStatus(ctx.Frame, RaptorFormStatus))
            form = MonkSimForm.Raptor;
        else if (MonkPolicy.HasStatus(ctx.Frame, OpoOpoFormStatus))
            form = MonkSimForm.OpoOpo;

        var input = new MonkEndWindowInput(
            windowMs: windowMs,
            gcdMs: gcdMs,
            rofRemainingMs: rofRemMs,
            bhRemainingMs: bhRemMs,
            medicatedRemainingMs: medicatedRemMs,
            raidBuffRemainingMs: raidBuffRemMs,
            level: ctx.Level,
            hits: (byte)Math.Clamp(ctx.Hits, 1, 2),
            openerPattern: ctx.OpenerBlitzPattern,
            preferDoubleLunarOpener: ctx.PreferDoubleLunarOpener,
            continuesAfterWindow: ctx.DowntimeInMs < ctx.FightRemainingMs);

        var initialState = new MonkEndWindowState
        {
            ElapsedMs = gcdRemMs,
            FiresReplyLeftMs = firesLeftMs,
            WindsReplyLeftMs = windsLeftMs,
            BlitzLeftMs = blitzLeftMs,
            PbStacks = pbStacks,
            Bc1 = gauge.BeastChakra1,
            Bc2 = gauge.BeastChakra2,
            Bc3 = gauge.BeastChakra3,
            BeastCount = beastCount,
            OpoFury = (byte)Math.Clamp(gauge.OpoOpoFury, 0, OpoOpoFuryCap),
            RaptorFury = (byte)Math.Clamp(gauge.RaptorFury, 0, RaptorFuryCap),
            CoeurlFury = (byte)Math.Clamp(gauge.CoeurlFury, 0, CoeurlFuryCap),
            Chakra = gauge.Chakra,
            Form = form,
            LunarOpen = ctx.IsLunarNadiOpen,
            SolarOpen = ctx.IsSolarNadiOpen,
            HasFormless = ctx.HasFormless,
            OpenerBlitzCount = ctx.OpenerBlitzCount,
        };

        var nodesVisited = 0;
        SearchEndWindow(in input, initialState, depth: 0, ref nodesVisited, out var bestAction);
        return bestAction;
    }

    private static float SearchEndWindow(
        in MonkEndWindowInput input,
        MonkEndWindowState state,
        int depth,
        ref int nodesVisited,
        out MonkEndAction bestAction)
    {
        bestAction = MonkEndAction.None;
        if (depth >= EndSearchMaxDepth || nodesVisited >= EndSearchMaxNodes)
            return 0f;

        if (depth > 0 && state.ElapsedMs + EndSearchSafetyMarginMs > input.WindowMs)
            return 0f;

        if (depth == 0 && state.ElapsedMs > input.WindowMs)
            return 0f;

        nodesVisited++;
        var bestScore = -1f;

        // 1. 必杀技（三枚兽形查克拉集齐时）
        if (state.BeastCount >= BeastChakraCount
            && input.Level >= MasterfulBlitzLevel
            && state.ElapsedMs < state.BlitzLeftMs)
        {
            var blitzAction = ResolveSearchBlitz(in state);
            if (blitzAction != MonkEndAction.BlitzElixirBurst && blitzAction != MonkEndAction.BlitzRisingPhoenix
                || input.Hits > 0)
            {
                ConsiderEndAction(in input, state, blitzAction, depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
        }

        // 2. 100/96 级高威爆发回应战技（乾坤未覆盖无相且绝空非更临期时优先乾坤，消除无关排列冗余）
        var firesReady = input.Level >= FiresReplyLevel
            && state.FiresReplyLeftMs > state.ElapsedMs;
        if (firesReady)
            ConsiderEndAction(in input, state, MonkEndAction.FiresReply, depth, ref nodesVisited, ref bestScore, ref bestAction);

        if (input.Level >= WindsReplyLevel
            && state.WindsReplyLeftMs > state.ElapsedMs
            && (!firesReady || state.HasFormless || state.WindsReplyLeftMs <= state.ElapsedMs + input.GcdMs + 250))
        {
            ConsiderEndAction(in input, state, MonkEndAction.WindsReply, depth, ref nodesVisited, ref bestScore, ref bestAction);
        }

        // 3. 震脚中：若剩余窗口能打完必杀技则沿目标命轮构建兽形查克拉，否则直接按最高即时威力枚举身形战技
        if (state.PbStacks > 0 && state.BeastCount < BeastChakraCount)
        {
            var neededForBlitz = BeastChakraCount - state.BeastCount;
            var canCompleteBlitz = input.Level >= MasterfulBlitzLevel
                && state.PbStacks >= neededForBlitz
                && state.ElapsedMs + neededForBlitz * input.GcdMs + EndSearchSafetyMarginMs <= input.WindowMs;
            if (canCompleteBlitz)
            {
                var wantDistinct = MonkOpenerBlitzPlan.WantDistinct(
                    input.OpenerPattern,
                    state.LunarOpen,
                    state.SolarOpen,
                    state.OpenerBlitzCount,
                    input.PreferDoubleLunarOpener);
                var pbAction = !wantDistinct
                    ? BestFormActionForChakra(input.Level, in state, DetermineSearchSameChakraTarget(in state))
                    : PickBestDistinctPbAction(input.Level, in state);
                if (pbAction != MonkEndAction.None)
                    ConsiderEndAction(in input, state, pbAction, depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
            else
            {
                ConsiderEndAction(in input, state, MonkEndAction.Bootshine, depth, ref nodesVisited, ref bestScore, ref bestAction);
                if (state.OpoFury == 0
                    && input.Level >= DragonKickLevel
                    && state.ElapsedMs + input.GcdMs + EndSearchSafetyMarginMs <= input.WindowMs)
                {
                    ConsiderEndAction(in input, state, MonkEndAction.DragonKick, depth, ref nodesVisited, ref bestScore, ref bestAction);
                }

                var rapAction = BestRaptorAction(input.Level, in state);
                if (rapAction != MonkEndAction.None)
                    ConsiderEndAction(in input, state, rapAction, depth, ref nodesVisited, ref bestScore, ref bestAction);

                var coeAction = BestCoeurlAction(input.Level, in state);
                if (coeAction != MonkEndAction.None)
                    ConsiderEndAction(in input, state, coeAction, depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
        }
        else if (state.BeastCount < BeastChakraCount)
        {
            // 4. 常规身形与无相身形战技分支
            if (state.HasFormless)
            {
                var opoBest = BestOpoAction(input.Level, in state);
                ConsiderEndAction(in input, state, opoBest, depth, ref nodesVisited, ref bestScore, ref bestAction);
                if (opoBest == MonkEndAction.DragonKick && state.OpoFury == 0)
                {
                    if (state.RaptorFury > 0 && input.Level >= TrueStrikeLevel)
                        ConsiderEndAction(in input, state, MonkEndAction.TrueStrike, depth, ref nodesVisited, ref bestScore, ref bestAction);
                    else if (state.CoeurlFury > 0 && input.Level >= SnapPunchLevel)
                        ConsiderEndAction(in input, state, MonkEndAction.SnapPunch, depth, ref nodesVisited, ref bestScore, ref bestAction);
                    else
                        ConsiderEndAction(in input, state, MonkEndAction.Bootshine, depth, ref nodesVisited, ref bestScore, ref bestAction);
                }
            }
            else if (state.Form == MonkSimForm.Coeurl)
            {
                var coeAction = BestCoeurlAction(input.Level, in state);
                if (coeAction != MonkEndAction.None)
                    ConsiderEndAction(in input, state, coeAction, depth, ref nodesVisited, ref bestScore, ref bestAction);
                else
                    ConsiderEndAction(in input, state, BestOpoAction(input.Level, in state), depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
            else if (state.Form == MonkSimForm.Raptor)
            {
                var rapAction = BestRaptorAction(input.Level, in state);
                if (rapAction != MonkEndAction.None)
                    ConsiderEndAction(in input, state, rapAction, depth, ref nodesVisited, ref bestScore, ref bestAction);
                else
                    ConsiderEndAction(in input, state, BestOpoAction(input.Level, in state), depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
            else
            {
                var opoBest = BestOpoAction(input.Level, in state);
                ConsiderEndAction(in input, state, opoBest, depth, ref nodesVisited, ref bestScore, ref bestAction);
                if (state.Form == MonkSimForm.OpoOpo && opoBest == MonkEndAction.DragonKick && state.OpoFury == 0)
                    ConsiderEndAction(in input, state, MonkEndAction.Bootshine, depth, ref nodesVisited, ref bestScore, ref bestAction);
            }
        }

        // 5. 六合星导脚（双倍 GCD 冷却：仅在剩余窗口 <= 2 GCD + 安全余量时纳入“提前收尾 vs 末跳收尾”对比）
        if (input.Level >= SixSidedStarLevel
            && state.ElapsedMs + 2 * input.GcdMs + EndSearchSafetyMarginMs > input.WindowMs)
        {
            ConsiderEndAction(in input, state, MonkEndAction.SixSidedStar, depth, ref nodesVisited, ref bestScore, ref bestAction);
        }

        return bestScore > 0f ? bestScore : 0f;
    }

    private static void ConsiderEndAction(
        in MonkEndWindowInput input,
        MonkEndWindowState state,
        MonkEndAction action,
        int depth,
        ref int nodesVisited,
        ref float bestScore,
        ref MonkEndAction bestAction)
    {
        var stepScore = ApplyEndAction(in input, ref state, action);
        var tailScore = SearchEndWindow(in input, state, depth + 1, ref nodesVisited, out _);
        var total = stepScore + tailScore;
        if (total > bestScore + 1e-3f)
        {
            bestScore = total;
            bestAction = action;
        }
    }

    private static float ApplyEndAction(
        in MonkEndWindowInput input,
        ref MonkEndWindowState state,
        MonkEndAction action)
    {
        var t = state.ElapsedMs;
        var mult = 1f;
        var inBrotherhood = t < input.BhRemainingMs;
        if (t < input.RofRemainingMs)
            mult *= RiddleOfFireDamageMultiplier;
        if (inBrotherhood)
            mult *= BrotherhoodDamageMultiplier;
        if (t < input.MedicatedRemainingMs)
            mult *= MedicatedDamageMultiplier;
        if (t < input.RaidBuffRemainingMs)
            mult *= RaidBuffApproximateMultiplier;

        var lvl = input.Level;
        var chakraCap = inBrotherhood ? BrotherhoodChakraCap : ChakraCap;
        var aoeScale = input.Hits > 1 ? 1f + (input.Hits - 1) * BlitzFalloffMultiplier : 1f;
        var potency = 0f;
        var recastMs = input.GcdMs;
        var isSss = false;
        var isInOpoBonus = state.Form == MonkSimForm.OpoOpo || state.HasFormless || state.PbStacks > 0;

        switch (action)
        {
            case MonkEndAction.BlitzPhantomRush:
                potency = (lvl >= MeleeMasteryIILevel ? 1500 : lvl >= PhantomRushLevel ? 1400 : 1200) * aoeScale;
                state.LunarOpen = false;
                state.SolarOpen = false;
                ClearBlitzAndGrantFormless(ref state);
                break;

            case MonkEndAction.BlitzElixirBurst:
                potency = (lvl >= BeastChakraMasteryLevel ? 900 : 800) * aoeScale;
                if (!state.LunarOpen && (input.ContinuesAfterWindow || input.WindowMs - t >= 4 * input.GcdMs))
                    potency += 150f;
                state.LunarOpen = true;
                ClearBlitzAndGrantFormless(ref state);
                break;

            case MonkEndAction.BlitzRisingPhoenix:
                potency = (lvl >= RisingPhoenixLevel ? 900 : 800) * aoeScale;
                if (!state.SolarOpen && (input.ContinuesAfterWindow || input.WindowMs - t >= 4 * input.GcdMs))
                    potency += 150f;
                state.SolarOpen = true;
                ClearBlitzAndGrantFormless(ref state);
                break;

            case MonkEndAction.BlitzCelestial:
                potency = 600f;
                if (!state.LunarOpen)
                    state.LunarOpen = true;
                else
                    state.SolarOpen = true;
                ClearBlitzAndGrantFormless(ref state);
                break;

            case MonkEndAction.FiresReply:
                potency = 1400f * aoeScale;
                state.FiresReplyLeftMs = -1;
                state.Form = MonkSimForm.None;
                state.HasFormless = true;
                break;

            case MonkEndAction.WindsReply:
                potency = 1040f * aoeScale;
                state.WindsReplyLeftMs = -1;
                break;

            case MonkEndAction.SixSidedStar:
                isSss = true;
                potency = (lvl >= MeleeMasteryIILevel ? 780 : 710) + state.Chakra * SixSidedStarBonusPerChakra;
                state.Chakra = 0;
                recastMs = 2 * input.GcdMs;
                break;

            case MonkEndAction.DragonKick:
                potency = lvl >= MeleeMasteryIILevel ? 320 : lvl >= MeleeMasteryLevel ? 280 : 240;
                if (isInOpoBonus)
                    state.OpoFury = OpoOpoFuryCap;
                AdvanceFormOrPb(ref state, MonkBeastChakra.OpoOpo, MonkSimForm.Raptor, t);
                break;

            case MonkEndAction.Bootshine:
            {
                var basePot = lvl >= BeastChakraMasteryLevel ? 260 : lvl >= MeleeMasteryLevel ? 220 : 180;
                if (state.OpoFury > 0)
                {
                    basePot += FuryOpoRaptorBonusPotency;
                    state.OpoFury--;
                }

                potency = isInOpoBonus ? basePot * GuaranteedCritRelativeMultiplier : basePot;
                if (isInOpoBonus && lvl >= DeepMeditationUnlockLevel && state.Chakra < chakraCap)
                    state.Chakra++;
                AdvanceFormOrPb(ref state, MonkBeastChakra.OpoOpo, MonkSimForm.Raptor, t);
                break;
            }

            case MonkEndAction.TwinSnakes:
                potency = lvl >= MeleeMasteryIILevel ? 420 : lvl >= MeleeMasteryLevel ? 380 : 340;
                state.RaptorFury = RaptorFuryCap;
                AdvanceFormOrPb(ref state, MonkBeastChakra.Raptor, MonkSimForm.Coeurl, t);
                break;

            case MonkEndAction.TrueStrike:
            {
                var basePot = lvl >= BeastChakraMasteryLevel ? 340 : lvl >= MeleeMasteryLevel ? 300 : 260;
                if (state.RaptorFury > 0)
                {
                    basePot += FuryOpoRaptorBonusPotency;
                    state.RaptorFury--;
                }

                potency = basePot;
                AdvanceFormOrPb(ref state, MonkBeastChakra.Raptor, MonkSimForm.Coeurl, t);
                break;
            }

            case MonkEndAction.Demolish:
                potency = lvl >= MeleeMasteryIILevel ? 420 : lvl >= MeleeMasteryLevel ? 380 : 340;
                state.CoeurlFury = CoeurlFuryCap;
                AdvanceFormOrPb(ref state, MonkBeastChakra.Coeurl, MonkSimForm.OpoOpo, t);
                break;

            case MonkEndAction.SnapPunch:
            {
                var basePot = lvl >= BeastChakraMasteryLevel ? 370 : lvl >= MeleeMasteryLevel ? 330 : 290;
                if (state.CoeurlFury > 0)
                {
                    basePot += FuryCoeurlBonusPotency;
                    state.CoeurlFury--;
                }

                potency = basePot;
                AdvanceFormOrPb(ref state, MonkBeastChakra.Coeurl, MonkSimForm.OpoOpo, t);
                break;
            }
        }

        // 义结金兰期间 88+ 战技稳定开脉 +1 斗气（计入 10 斗气上限），使终战微搜索准确权衡六合星导脚与阴阳斗气斩。
        if (!isSss && inBrotherhood && lvl >= EnhancedBrotherhoodUnlockLevel && state.Chakra < chakraCap)
            state.Chakra++;

        // 若当前不是六合星导脚且斗气 >= 5 且距离窗口结束足够织入能力技，结算铁山靠/阴阳斗气斩收益。
        var extraOgcd = 0f;
        if (!isSss && state.Chakra >= ChakraCost && lvl >= SteelPeakLevel && t + 700 <= input.WindowMs)
        {
            var chakraPotency = lvl >= ForbiddenChakraLevel ? (lvl >= MeleeMasteryLevel ? 400 : 310) : 180;
            extraOgcd = chakraPotency * mult;
            state.Chakra -= ChakraCost;
        }

        state.ElapsedMs = t + recastMs;
        return potency * mult + extraOgcd;
    }

    private static void ClearBlitzAndGrantFormless(ref MonkEndWindowState state)
    {
        state.BeastCount = 0;
        state.Bc1 = MonkBeastChakra.None;
        state.Bc2 = MonkBeastChakra.None;
        state.Bc3 = MonkBeastChakra.None;
        state.BlitzLeftMs = -1;
        state.Form = MonkSimForm.None;
        state.HasFormless = true;
        state.OpenerBlitzCount++;
    }

    private static void AdvanceFormOrPb(
        ref MonkEndWindowState state,
        MonkBeastChakra chakraKind,
        MonkSimForm nextForm,
        int t)
    {
        if (state.PbStacks > 0)
        {
            state.PbStacks--;
            state.Form = MonkSimForm.None;
            state.HasFormless = false;
            if (state.BeastCount == 0)
                state.Bc1 = chakraKind;
            else if (state.BeastCount == 1)
                state.Bc2 = chakraKind;
            else if (state.BeastCount == 2)
                state.Bc3 = chakraKind;

            if (state.BeastCount < BeastChakraCount)
            {
                state.BeastCount++;
                if (state.BeastCount == BeastChakraCount)
                    state.BlitzLeftMs = t + BlitzDurationMs;
            }
        }
        else
        {
            state.Form = nextForm;
            state.HasFormless = false;
        }
    }

    private static MonkEndAction ResolveSearchBlitz(in MonkEndWindowState state)
    {
        if (state.LunarOpen && state.SolarOpen)
            return MonkEndAction.BlitzPhantomRush;
        if (state.Bc1 != MonkBeastChakra.None && state.Bc1 == state.Bc2 && state.Bc2 == state.Bc3)
            return MonkEndAction.BlitzElixirBurst;
        if (state.Bc1 != MonkBeastChakra.None
            && state.Bc2 != MonkBeastChakra.None
            && state.Bc3 != MonkBeastChakra.None
            && state.Bc1 != state.Bc2
            && state.Bc2 != state.Bc3
            && state.Bc1 != state.Bc3)
        {
            return MonkEndAction.BlitzRisingPhoenix;
        }
        return MonkEndAction.BlitzCelestial;
    }

    private static MonkBeastChakra DetermineSearchSameChakraTarget(in MonkEndWindowState state)
    {
        if (state.Bc1 == MonkBeastChakra.None)
            return MonkBeastChakra.OpoOpo;
        if (state.Bc2 == MonkBeastChakra.None || state.Bc1 == state.Bc2)
            return state.Bc1;
        if (!state.SolarOpen)
        {
            if (state.Bc1 != MonkBeastChakra.OpoOpo && state.Bc2 != MonkBeastChakra.OpoOpo)
                return MonkBeastChakra.OpoOpo;
            if (state.Bc1 != MonkBeastChakra.Raptor && state.Bc2 != MonkBeastChakra.Raptor)
                return MonkBeastChakra.Raptor;
            return MonkBeastChakra.Coeurl;
        }
        return MonkBeastChakra.OpoOpo;
    }

    private static MonkEndAction PickBestDistinctPbAction(byte level, in MonkEndWindowState state)
    {
        var hasOpo = state.Bc1 == MonkBeastChakra.OpoOpo || state.Bc2 == MonkBeastChakra.OpoOpo || state.Bc3 == MonkBeastChakra.OpoOpo;
        var hasRaptor = state.Bc1 == MonkBeastChakra.Raptor || state.Bc2 == MonkBeastChakra.Raptor || state.Bc3 == MonkBeastChakra.Raptor;
        var hasCoeurl = state.Bc1 == MonkBeastChakra.Coeurl || state.Bc2 == MonkBeastChakra.Coeurl || state.Bc3 == MonkBeastChakra.Coeurl;

        if (!hasOpo && state.OpoFury > 0)
            return BestOpoAction(level, in state);
        if (!hasRaptor && state.RaptorFury > 0 && level >= TrueStrikeLevel)
            return BestRaptorAction(level, in state);
        if (!hasCoeurl && state.CoeurlFury > 0 && level >= SnapPunchLevel)
            return BestCoeurlAction(level, in state);
        if (!hasOpo)
            return BestOpoAction(level, in state);
        if (!hasRaptor && level >= TrueStrikeLevel)
            return BestRaptorAction(level, in state);
        if (!hasCoeurl && level >= SnapPunchLevel)
            return BestCoeurlAction(level, in state);
        return BestOpoAction(level, in state);
    }

    private static MonkEndAction BestFormActionForChakra(byte level, in MonkEndWindowState state, MonkBeastChakra kind) =>
        kind switch
        {
            MonkBeastChakra.OpoOpo => BestOpoAction(level, in state),
            MonkBeastChakra.Raptor => BestRaptorAction(level, in state),
            MonkBeastChakra.Coeurl => BestCoeurlAction(level, in state),
            _ => MonkEndAction.None,
        };

    private static MonkEndAction BestOpoAction(byte level, in MonkEndWindowState state) =>
        level >= DragonKickLevel && state.OpoFury == 0
            ? MonkEndAction.DragonKick
            : MonkEndAction.Bootshine;

    private static MonkEndAction BestRaptorAction(byte level, in MonkEndWindowState state)
    {
        if (level >= TwinSnakesLevel && state.RaptorFury == 0)
            return MonkEndAction.TwinSnakes;
        return level >= TrueStrikeLevel ? MonkEndAction.TrueStrike : MonkEndAction.None;
    }

    private static MonkEndAction BestCoeurlAction(byte level, in MonkEndWindowState state)
    {
        if (level >= DemolishLevel && state.CoeurlFury == 0)
            return MonkEndAction.Demolish;
        return level >= SnapPunchLevel ? MonkEndAction.SnapPunch : MonkEndAction.None;
    }
}
