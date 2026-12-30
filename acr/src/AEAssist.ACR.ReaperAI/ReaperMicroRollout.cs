using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客终战/停手最后几步 GCD 微搜索选定的优先动作枚举。</summary>
internal enum ReaperEndWindowAction : byte
{
    None = 0,
    Perfectio = 1,
    Communio = 2,
    PlentifulHarvest = 3,
    HarvestMoon = 4,
    Executioner = 5,
    SoulReaver = 6,
    Reaping = 7,
    SoulGenerator = 8,
    Combo = 9,
}

/// <summary>
/// 钐镰客微前瞻紧凑值快照（栈上值类型，总尺寸 56 字节 ≤ 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct ReaperMiniState
{
    private const ushort FlagInBurst = 1 << 0;
    private const ushort FlagWithinMelee = 1 << 1;
    private const ushort FlagWithinRanged = 1 << 2;
    private const ushort FlagMoving = 1 << 3;
    private const ushort FlagHasExecutioner = 1 << 4;
    private const ushort FlagHasSoulReaver = 1 << 5;
    private const ushort FlagHasIdealHost = 1 << 6;
    private const ushort FlagHasPerfectioOcculta = 1 << 7;
    private const ushort FlagHasPerfectioParata = 1 << 8;
    private const ushort FlagHasSoulsow = 1 << 9;
    private const ushort FlagHasEnhancedHarpe = 1 << 10;
    private const ushort FlagHasImmortalSacrifice = 1 << 11;
    private const ushort FlagBurstAllowed = 1 << 12;

    public ReaperMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int ddRemainingMs,
        int enshroudedRemainingMs,
        int arcaneCircleCdMs,
        int gluttonyCdMs,
        int soulSliceNextChargeMs,
        int movingDurationMs,
        int fightRemainingMs,
        int downtimeInMs,
        int raidBurstExpectedInMs,
        byte level,
        byte soul,
        byte shroud,
        byte lemureShroud,
        byte voidShroud,
        byte soulSliceCharges,
        byte soulSliceMaxCharges,
        byte comboStep,
        bool inBurst,
        bool withinMelee,
        bool withinRanged,
        bool moving,
        bool hasExecutioner,
        bool hasSoulReaver,
        bool hasIdealHost,
        bool hasPerfectioOcculta,
        bool hasPerfectioParata,
        bool hasSoulsow,
        bool hasEnhancedHarpe,
        bool hasImmortalSacrifice,
        bool burstAllowed)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        DdRemainingMs = Math.Max(0, ddRemainingMs);
        EnshroudedRemainingMs = Math.Max(0, enshroudedRemainingMs);
        ArcaneCircleCdMs = Math.Max(0, arcaneCircleCdMs);
        GluttonyCdMs = Math.Max(0, gluttonyCdMs);
        SoulSliceNextChargeMs = Math.Max(0, soulSliceNextChargeMs);
        MovingDurationMs = Math.Max(0, movingDurationMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        Level = level;
        Soul = soul;
        Shroud = shroud;
        LemureShroud = lemureShroud;
        VoidShroud = voidShroud;
        SoulSliceCharges = soulSliceCharges;
        SoulSliceMaxCharges = soulSliceMaxCharges;
        ComboStep = comboStep;
        Flags = (ushort)((inBurst ? FlagInBurst : 0)
            | (withinMelee ? FlagWithinMelee : 0)
            | (withinRanged ? FlagWithinRanged : 0)
            | (moving ? FlagMoving : 0)
            | (hasExecutioner ? FlagHasExecutioner : 0)
            | (hasSoulReaver ? FlagHasSoulReaver : 0)
            | (hasIdealHost ? FlagHasIdealHost : 0)
            | (hasPerfectioOcculta ? FlagHasPerfectioOcculta : 0)
            | (hasPerfectioParata ? FlagHasPerfectioParata : 0)
            | (hasSoulsow ? FlagHasSoulsow : 0)
            | (hasEnhancedHarpe ? FlagHasEnhancedHarpe : 0)
            | (hasImmortalSacrifice ? FlagHasImmortalSacrifice : 0)
            | (burstAllowed ? FlagBurstAllowed : 0));
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int DdRemainingMs { get; }
    public int EnshroudedRemainingMs { get; }
    public int ArcaneCircleCdMs { get; }
    public int GluttonyCdMs { get; }
    public int SoulSliceNextChargeMs { get; }
    public int MovingDurationMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public byte Level { get; }
    public byte Soul { get; }
    public byte Shroud { get; }
    public byte LemureShroud { get; }
    public byte VoidShroud { get; }
    public byte SoulSliceCharges { get; }
    public byte SoulSliceMaxCharges { get; }
    public byte ComboStep { get; }
    public ushort Flags { get; }

    public bool InBurst => (Flags & FlagInBurst) != 0;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool WithinRanged => (Flags & FlagWithinRanged) != 0;
    public bool Moving => (Flags & FlagMoving) != 0;
    public bool HasExecutioner => (Flags & FlagHasExecutioner) != 0;
    public bool HasSoulReaver => (Flags & FlagHasSoulReaver) != 0;
    public bool HasIdealHost => (Flags & FlagHasIdealHost) != 0;
    public bool HasPerfectioOcculta => (Flags & FlagHasPerfectioOcculta) != 0;
    public bool HasPerfectioParata => (Flags & FlagHasPerfectioParata) != 0;
    public bool HasSoulsow => (Flags & FlagHasSoulsow) != 0;
    public bool HasEnhancedHarpe => (Flags & FlagHasEnhancedHarpe) != 0;
    public bool HasImmortalSacrifice => (Flags & FlagHasImmortalSacrifice) != 0;
    public bool BurstAllowed => (Flags & FlagBurstAllowed) != 0;
}

/// <summary>
/// 第 2 层钐镰客栈上确定性直线微前瞻器（零堆分配纯静态方法）：
/// 基于实时 <c>GcdMs</c> 无量纲尺度推演长移动窗口夜游魂末段止损、8y–15y 脱离近战期间夜游魂护资源、
/// 灵魂切割充能溢出与 2 分钟神秘环双附体窗口对齐，以及终战/停手最后 6 GCD 倾泻策略。
/// </summary>
internal static class ReaperMicroRollout
{
    private const int CommunioMoveSalvageMarginMs = 1_800;
    private const int EnshroudHarpeSafeMarginMs = 4_000;
    private const long ArcaneCircleUsefulWindowMs = 5_000;

    /// <summary>从当前帧 GCD 上下文构造栈上紧凑推演状态。</summary>
    public static ReaperMiniState FromGcdContext(in ReaperGcdContext ctx, ActionStateSnapshot? soulSliceState)
    {
        var gauge = ctx.Gauge;
        var combo = ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: var lastId }
            ? EncodeComboStep(lastId)
            : (byte)0;
        var raidExpectedIn = ctx.BurstClock.UntilNextBurstMs >= 999_000L
            ? int.MaxValue
            : ClampMs(ctx.BurstClock.UntilNextBurstMs);

        return new ReaperMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)BaseGcdMs),
            gcdRemainingMs: ClampMs(ctx.GcdLeadMs),
            ddRemainingMs: ClampMs(ctx.DdRemaining),
            enshroudedRemainingMs: ClampMs(gauge.EnshroudedRemainingMs),
            arcaneCircleCdMs: ctx.Level >= ArcaneCircleLevel ? ClampMs(ctx.ArcaneCircleCd) : int.MaxValue,
            gluttonyCdMs: ctx.Level >= GluttonyLevel ? ClampMs(ctx.GluttonyCd) : int.MaxValue,
            soulSliceNextChargeMs: ClampMs(soulSliceState?.NextChargeRemainingMs ?? 0L),
            movingDurationMs: ClampMs(ctx.MovingDurationMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            raidBurstExpectedInMs: raidExpectedIn,
            level: ctx.Level,
            soul: gauge.Soul,
            shroud: gauge.Shroud,
            lemureShroud: gauge.LemureShroud,
            voidShroud: gauge.VoidShroud,
            soulSliceCharges: soulSliceState?.CurrentCharges ?? 0,
            soulSliceMaxCharges: soulSliceState?.MaximumCharges ?? 1,
            comboStep: combo,
            inBurst: ctx.InBurst,
            withinMelee: ctx.WithinMelee,
            withinRanged: ctx.WithinRanged,
            moving: ctx.CannotCastCommunio,
            hasExecutioner: ctx.HasExecutioner,
            hasSoulReaver: ctx.HasSoulReaver,
            hasIdealHost: ctx.HasIdealHost,
            hasPerfectioOcculta: ctx.HasPerfectioOcculta,
            hasPerfectioParata: ctx.PerfectioLeft > 0,
            hasSoulsow: ctx.HasSoulsow,
            hasEnhancedHarpe: ctx.HasEnhancedHarpe,
            hasImmortalSacrifice: ctx.HasImmortalSacrifice,
            burstAllowed: !ctx.Frame.BurstDisabled && !ctx.PackDying);
    }

    /// <summary>从当前帧 oGCD 上下文构造栈上紧凑推演状态。</summary>
    public static ReaperMiniState FromOgcdContext(in ReaperOgcdContext ctx, ActionStateSnapshot? soulSliceState)
    {
        var gauge = ctx.Gauge;
        var combo = ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: var lastId }
            ? EncodeComboStep(lastId)
            : (byte)0;
        var raidExpectedIn = ctx.BurstClock.UntilNextBurstMs >= 999_000L
            ? int.MaxValue
            : ClampMs(ctx.BurstClock.UntilNextBurstMs);

        return new ReaperMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)BaseGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            ddRemainingMs: ClampMs(ctx.DdRemaining),
            enshroudedRemainingMs: ClampMs(gauge.EnshroudedRemainingMs),
            arcaneCircleCdMs: ctx.Level >= ArcaneCircleLevel ? ClampMs(ctx.ArcaneCircleCd) : int.MaxValue,
            gluttonyCdMs: ctx.Level >= GluttonyLevel ? ClampMs(ctx.GluttonyCd) : int.MaxValue,
            soulSliceNextChargeMs: ClampMs(soulSliceState?.NextChargeRemainingMs ?? 0L),
            movingDurationMs: ClampMs(ctx.MovingDurationMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            raidBurstExpectedInMs: raidExpectedIn,
            level: ctx.Level,
            soul: gauge.Soul,
            shroud: gauge.Shroud,
            lemureShroud: gauge.LemureShroud,
            voidShroud: gauge.VoidShroud,
            soulSliceCharges: soulSliceState?.CurrentCharges ?? 0,
            soulSliceMaxCharges: soulSliceState?.MaximumCharges ?? 1,
            comboStep: combo,
            inBurst: ctx.InBurst,
            withinMelee: ctx.WithinMelee,
            withinRanged: ctx.WithinRanged,
            moving: ctx.Frame.Player.IsMoving == true,
            hasExecutioner: ReaperPolicy.HasStatus(ctx.Frame, ExecutionerStatus),
            hasSoulReaver: ReaperPolicy.HasStatus(ctx.Frame, SoulReaverStatus),
            hasIdealHost: ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus),
            hasPerfectioOcculta: ReaperPolicy.HasStatus(ctx.Frame, PerfectioOccultaStatus),
            hasPerfectioParata: ctx.HasPerfectio,
            hasSoulsow: ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus),
            hasEnhancedHarpe: ReaperPolicy.HasStatus(ctx.Frame, EnhancedHarpeStatus),
            hasImmortalSacrifice: ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus),
            burstAllowed: !ctx.Frame.BurstDisabled && !ctx.PackDying);
    }

    /// <summary>计算灵魂切割/灵魂钐割充能完全满溢前的剩余毫秒数。</summary>
    public static long ComputeSoulSliceTimeToCapMs(in ReaperMiniState state)
    {
        if (state.SoulSliceMaxCharges <= 1)
            return state.SoulSliceCharges >= 1 ? 0L : state.SoulSliceNextChargeMs;

        if (state.SoulSliceCharges >= state.SoulSliceMaxCharges)
            return 0L;

        var missingBeforeCap = state.SoulSliceMaxCharges - 1 - state.SoulSliceCharges;
        return (long)state.SoulSliceNextChargeMs + (long)missingBeforeCap * SoulActionRecastMs;
    }

    /// <summary>
    /// 推演移动中无法读条团契时是否已临近夜游魂/战斗/停手倒计时极限：
    /// 附体时间充裕时严格等待停步以保住团契与完人，仅在剩余附体或战斗/停手窗口已不足以读完 1.3s 团契时才释放最后 1 层瞬发收割止损。
    /// </summary>
    public static bool ShouldBreakCommunioHoldWhileMoving(in ReaperMiniState state, bool communioUrgent)
    {
        if (!state.Moving || state.LemureShroud != 1)
            return false;

        if (communioUrgent)
            return true;

        var communioMinWindowMs = (long)state.GcdRemainingMs + CommunioMoveSalvageMarginMs;
        return state.EnshroudedRemainingMs <= communioMinWindowMs
            || state.FightRemainingMs <= communioMinWindowMs
            || (state.DowntimeInMs > 0 && state.DowntimeInMs <= communioMinWindowMs);
    }

    /// <summary>
    /// 推演脱离近战范围且处于夜游魂附体（非 1 层团契或处于 8y–15y 无法近战收割）时，
    /// 是否应保留虚无/交错收割的高威力层数并改用勾刃填充以维持 GCD 运转（勾刃不打断夜游魂附体）。
    /// </summary>
    public static bool ShouldUseHarpeInEnshroudAtRange(
        in ReaperMiniState state,
        float? distance,
        int aoeHits,
        bool aoeDisabled)
    {
        if (state.WithinMelee || state.Moving || !state.WithinRanged)
            return false;

        if (state.LemureShroud <= 1 && state.Level >= CommunioLevel)
            return false;

        if (distance is <= ConeRange && !aoeDisabled && aoeHits >= 2)
            return false;

        if (distance is <= ConeRange && !aoeDisabled)
        {
            return state.EnshroudedRemainingMs > (long)state.LemureShroud * ReapingGcdMs + EnshroudHarpeSafeMarginMs
                && state.FightRemainingMs > 4L * state.GcdMs
                && state.DowntimeInMs > 4L * state.GcdMs;
        }

        // 8y 以上脱离扇形时仅在剩余附体时间足以打完“1 发勾刃 GCD + 1.3s 团契读条”时才用勾刃填充，
        // 避免末段勾刃锁死 2.5s GCD 导致 1100 威力团契（及后续完人）来不及收尾而过期。
        if (state.Level >= CommunioLevel
            && state.EnshroudedRemainingMs <= state.GcdMs + 2_200)
        {
            return false;
        }

        return true;
    }

    /// <summary>
    /// 推演单目标脱离近战且 6y–8y 可达扇形时，是否值得将夜游魂层数倾泻在 220 威力暴食/镰鼬范围技上；
    /// 平时保留高威力单体收割并在安全余裕内用勾刃替代，临过期或 3+ 目标时放行。
    /// </summary>
    public static bool ShouldAllowGrimReapingOutOfMelee(
        in ReaperMiniState state,
        int aoeHits)
    {
        if (aoeHits >= 2)
            return true;

        if (state.WithinMelee)
            return false;

        return state.EnshroudedRemainingMs <= (long)state.LemureShroud * ReapingGcdMs + EnshroudHarpeSafeMarginMs
            || state.FightRemainingMs <= 4L * state.GcdMs
            || state.DowntimeInMs <= 4L * state.GcdMs;
    }

    /// <summary>
    /// 推演当前是否仍有足够时间等到下一轮有效神秘环爆发窗（至少留出 10s 生效窗口）。
    /// </summary>
    public static bool HasUpcomingBurstWindow(in ReaperMiniState state, long waitMs)
    {
        if (!state.BurstAllowed || waitMs >= int.MaxValue)
            return false;

        return state.FightRemainingMs > waitMs + ArcaneCircleUsefulWindowMs;
    }

    /// <summary>
    /// 推演终战最后几步窗口中死亡烙印（300p + 10% 后续增益）是否已不回本，避免末段低威力补烙印。
    /// </summary>
    public static bool ShouldSkipDeathsDesignForEndWindow(in ReaperMiniState state) =>
        Math.Min(state.FightRemainingMs, state.DowntimeInMs) <= 3L * state.GcdMs;

    /// <summary>判定当前是否处于终战或停手前的倾泻窗。</summary>
    public static bool IsEndOrDowntimeDumpWindow(in ReaperMiniState state) =>
        state.FightRemainingMs <= ReaperPolicy.FightEndDumpMs
        || (state.DowntimeInMs > 0 && state.DowntimeInMs <= ReaperPolicy.DowntimeDumpMs);

    /// <summary>
    /// 终战/停手最后 1–6 GCD 快速优先级前瞻（零堆分配）：
    /// 在可直出高威终结技或近战/远程倾泻时返回清晰优先类别，供规则层与残差特征共用。
    /// </summary>
    public static ReaperEndWindowAction EvaluateEndWindowPriority(in ReaperMiniState state)
    {
        if (!IsEndOrDowntimeDumpWindow(in state))
            return ReaperEndWindowAction.None;

        if (state.Level >= PerfectioLevel && state.HasPerfectioParata && state.WithinRanged)
            return ReaperEndWindowAction.Perfectio;

        if (state.LemureShroud > 0)
        {
            if (state.Level >= CommunioLevel && !state.Moving && state.WithinRanged
                && (state.LemureShroud == 1 || Math.Min(state.FightRemainingMs, state.DowntimeInMs) <= 3_000))
            {
                return ReaperEndWindowAction.Communio;
            }

            if (state.WithinMelee)
                return ReaperEndWindowAction.Reaping;
        }

        if (state.HasExecutioner && state.WithinMelee)
            return ReaperEndWindowAction.Executioner;

        if (state.HasSoulReaver && state.WithinMelee)
            return ReaperEndWindowAction.SoulReaver;

        if (state.HasSoulsow && state.WithinRanged)
            return ReaperEndWindowAction.HarvestMoon;

        if (state.HasImmortalSacrifice && state.WithinRanged)
            return ReaperEndWindowAction.PlentifulHarvest;

        if (state.SoulSliceCharges > 0 && state.Soul <= SoulCap - SoulActionGain && state.WithinMelee)
            return ReaperEndWindowAction.SoulGenerator;

        return state.WithinMelee ? ReaperEndWindowAction.Combo : ReaperEndWindowAction.None;
    }

    private static byte EncodeComboStep(uint lastActionId)
    {
        if (lastActionId == SliceId)
            return 1;
        if (lastActionId == WaxingSliceId)
            return 2;
        if (lastActionId == SpinningScytheId)
            return 3;
        return 0;
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;
}
