using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>
/// 忍者微前瞻紧凑值快照（栈上值类型，总尺寸不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct NinjaMiniState
{
    private const byte FlagInBurst = 1 << 0;
    private const byte FlagWithinMelee = 1 << 1;
    private const byte FlagMeleeReachable = 1 << 2;
    private const byte FlagHasBunshin = 1 << 3;
    private const byte FlagHasBurstTarget = 1 << 4;

    public NinjaMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int mudraNextChargeMs,
        int shadowWalkerRemainingMs,
        int effectiveKunaiWaitMs,
        int dokumoriCdMs,
        int raidBurstExpectedInMs,
        int fightRemainingMs,
        int downtimeInMs,
        byte mudraCharges,
        byte mudraMaxCharges,
        byte raijuStacks,
        byte effectiveNinki,
        byte nextGcdNinkiGain,
        bool inBurst,
        bool withinMeleeRange,
        bool meleeReachable,
        bool hasBunshin,
        bool hasBurstTarget)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        MudraNextChargeMs = Math.Max(0, mudraNextChargeMs);
        ShadowWalkerRemainingMs = Math.Max(0, shadowWalkerRemainingMs);
        EffectiveKunaiWaitMs = Math.Max(0, effectiveKunaiWaitMs);
        DokumoriCdMs = Math.Max(0, dokumoriCdMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        MudraCharges = mudraCharges;
        MudraMaxCharges = mudraMaxCharges;
        RaijuStacks = raijuStacks;
        EffectiveNinki = effectiveNinki;
        NextGcdNinkiGain = nextGcdNinkiGain;
        Flags = (byte)((inBurst ? FlagInBurst : 0)
            | (withinMeleeRange ? FlagWithinMelee : 0)
            | (meleeReachable ? FlagMeleeReachable : 0)
            | (hasBunshin ? FlagHasBunshin : 0)
            | (hasBurstTarget ? FlagHasBurstTarget : 0));
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int MudraNextChargeMs { get; }
    public int ShadowWalkerRemainingMs { get; }
    public int EffectiveKunaiWaitMs { get; }
    public int DokumoriCdMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public byte MudraCharges { get; }
    public byte MudraMaxCharges { get; }
    public byte RaijuStacks { get; }
    public byte EffectiveNinki { get; }
    public byte NextGcdNinkiGain { get; }
    public byte Flags { get; }

    public bool InBurst => (Flags & FlagInBurst) != 0;
    public bool WithinMeleeRange => (Flags & FlagWithinMelee) != 0;
    public bool MeleeReachable => (Flags & FlagMeleeReachable) != 0;
    public bool HasBunshin => (Flags & FlagHasBunshin) != 0;
    public bool HasBurstTarget => (Flags & FlagHasBurstTarget) != 0;
}

/// <summary>
/// 第 2 层忍者栈上确定性直线微前瞻器（K &lt;= 4 步推演，零堆分配纯静态方法）：
/// 基于实时 <c>GcdMs</c> 无量纲尺度推演忍术充能溢出与爆发对齐窗、忍气防溢出（含介毒/命水/下发战技增量）、
/// 远距脱战期间高威远程替代，以及终战/停手最后几 GCD 倾泻约束。
/// </summary>
internal static class NinjaMicroRollout
{
    private const int TenChiJinMinWindowMs = 3_200;

    /// <summary>从当前帧 GCD 上下文构造栈上紧凑推演状态。</summary>
    public static NinjaMiniState FromGcdContext(in NinjaGcdContext ctx, ActionStateSnapshot? mudraState)
    {
        var hasBunshin = NinjaPolicy.HasStatus(ctx.Frame, BunshinStatus);
        var nextNinki = EstimateNextGcdNinkiGainFromGcd(in ctx, hasBunshin);
        return new NinjaMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)HastedGcdRecastMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            mudraNextChargeMs: ClampMs(mudraState?.NextChargeRemainingMs ?? 0L),
            shadowWalkerRemainingMs: ClampMs(ctx.ShadowWalker),
            effectiveKunaiWaitMs: ClampMs(ctx.EffectiveKunaiWaitMs),
            dokumoriCdMs: ClampMs(NinjaPolicy.CooldownRemaining(ctx.Frame, Mug)),
            raidBurstExpectedInMs: ClampMs(ctx.BurstClock.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            mudraCharges: mudraState?.CurrentCharges ?? 0,
            mudraMaxCharges: mudraState?.MaximumCharges ?? 1,
            raijuStacks: ctx.RaijuStacks,
            effectiveNinki: ctx.Ninki,
            nextGcdNinkiGain: nextNinki,
            inBurst: ctx.InBurst,
            withinMeleeRange: ctx.WithinMeleeRange,
            meleeReachable: NinjaPolicy.CanReach(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange),
            hasBunshin: hasBunshin,
            hasBurstTarget: !ctx.Frame.BurstDisabled && !ctx.TrashDyingSave && !ctx.Pack.IsDungeonTrash);
    }

    /// <summary>从当前帧 oGCD 上下文构造栈上紧凑推演状态。</summary>
    public static NinjaMiniState FromOgcdContext(in NinjaOgcdContext ctx, ActionStateSnapshot? mudraState)
    {
        var hasBunshin = NinjaPolicy.HasStatus(ctx.Frame, BunshinStatus);
        var nextNinki = EstimateNextGcdNinkiGainFromOgcd(in ctx, hasBunshin);
        var kunaiWait = ctx.Policy.HasOwnBurst(ctx.Frame, ctx.Target)
            ? ctx.KunaiCd
            : NinjaPolicy.EffectiveBurstWaitMs(ctx.Timeline, ctx.TimelineNowMs, ctx.KunaiCd, ctx.FightRemainingMs);
        return new NinjaMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)HastedGcdRecastMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            mudraNextChargeMs: ClampMs(mudraState?.NextChargeRemainingMs ?? 0L),
            shadowWalkerRemainingMs: ClampMs(ctx.ShadowWalker),
            effectiveKunaiWaitMs: ClampMs(kunaiWait),
            dokumoriCdMs: ClampMs(ctx.DokumoriCd),
            raidBurstExpectedInMs: ClampMs(ctx.BurstClock.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            mudraCharges: mudraState?.CurrentCharges ?? 0,
            mudraMaxCharges: mudraState?.MaximumCharges ?? 1,
            raijuStacks: NinjaPolicy.ReadRaiju(ctx.Frame).Stacks,
            effectiveNinki: ctx.EffectiveNinki,
            nextGcdNinkiGain: nextNinki,
            inBurst: ctx.InBurst,
            withinMeleeRange: ctx.WithinMeleeRange,
            meleeReachable: ctx.MeleeReachable,
            hasBunshin: hasBunshin,
            hasBurstTarget: ctx.BurstAllowed && !ctx.HoldLongTrashBurst && !ctx.Pack.IsDungeonTrash);
    }

    /// <summary>计算结印充能距离完全满溢（两层上限）的剩余毫秒数。</summary>
    public static long ComputeMudraTimeToCapMs(in NinjaMiniState state)
    {
        if (state.MudraMaxCharges <= 1)
            return state.MudraCharges >= 1 ? 0L : state.MudraNextChargeMs;

        if (state.MudraCharges >= state.MudraMaxCharges)
            return 0L;

        var missingBeforeCap = state.MudraMaxCharges - 1 - state.MudraCharges;
        return (long)state.MudraNextChargeMs + (long)missingBeforeCap * MudraRecastMs;
    }

    /// <summary>
    /// 推演当前是否应当为即将到来的爆发窗口（起手团辅对齐、时间轴爆发窗或介毒/百雷铳）暂缓普通雷遁，
    /// 同时在近战不可达且爆发并非极临近（&gt; 2 GCD）时放行远程忍术以减少飞刀损耗。
    /// </summary>
    public static bool ShouldHoldMudraForBurst(
        in NinjaMiniState state,
        bool nearCap,
        int targetAoeHits,
        bool aoeDisabled,
        bool hasTimelineBurst,
        bool hasObservedBurst)
    {
        if (nearCap
            || state.InBurst
            || state.FightRemainingMs <= 4L * state.GcdMs
            || state.DowntimeInMs <= 2L * state.GcdMs)
        {
            return false;
        }

        if (!aoeDisabled && targetAoeHits >= 3)
            return false;

        var raidBurstSoon = state.RaidBurstExpectedInMs is > 0 and <= 15_000;
        var ownBurstImminent = state.HasBurstTarget
            && state.ShadowWalkerRemainingMs > 0
            && (state.EffectiveKunaiWaitMs <= 2L * state.GcdMs || state.DokumoriCdMs <= 2L * state.GcdMs);

        if (!state.WithinMeleeRange && !state.MeleeReachable)
        {
            // 远距脱离近战时仅在团辅/自身爆发极临近（<= 2 GCD）才保留非溢出结印，其余优先以雷遁+雷兽代替飞刀。
            var imminentInTwoGcds = (state.RaidBurstExpectedInMs > 0 && state.RaidBurstExpectedInMs <= 2L * state.GcdMs)
                || ownBurstImminent;
            return imminentInTwoGcds && ComputeMudraTimeToCapMs(in state) > 3L * state.GcdMs;
        }

        var timeToCap = ComputeMudraTimeToCapMs(in state);
        if (hasTimelineBurst && raidBurstSoon)
            return timeToCap > state.RaidBurstExpectedInMs + 4L * state.GcdMs;

        return false;
    }

    /// <summary>
    /// 推演近战脱离期间（且未处于高优先级水遁窗口）是否仍需要保留最后一层忍术给即将到来的百雷铳。
    /// </summary>
    public static bool ShouldReserveLastMudraForSuiton(in NinjaMiniState state, long nextAfterSpendMs, bool nearCap)
    {
        if (!state.HasBurstTarget
            || state.ShadowWalkerRemainingMs > 0
            || state.EffectiveKunaiWaitMs <= NinjaPolicy.SuitonPrepLeadMs
            || nearCap)
        {
            return false;
        }

        if (!state.WithinMeleeRange && !state.MeleeReachable)
            return state.EffectiveKunaiWaitMs < nextAfterSpendMs + 1_500L;

        return state.EffectiveKunaiWaitMs < nextAfterSpendMs + 4_000L;
    }

    /// <summary>推演在即将打出的介毒之术/夺取前，当前忍气是否会被 +40 忍气顶满溢出。</summary>
    public static bool WillDokumoriOvercapNinki(in NinjaMiniState state)
    {
        if (state.DokumoriCdMs <= state.GcdMs)
            return state.EffectiveNinki + 40 > NinkiCap;

        return false;
    }

    /// <summary>推演下一发 GCD 增量后是否会触及或溢出忍气上限。</summary>
    public static bool WillNinkiOvercapNextGcd(in NinjaMiniState state, int burstSafeCap)
    {
        if (state.EffectiveNinki >= burstSafeCap)
            return true;

        return state.EffectiveNinki + state.NextGcdNinkiGain > NinkiCap;
    }

    /// <summary>推演天地人三连忍术（3 秒站定）是否能在终战与下次停手前完整落地。</summary>
    public static bool CanFitTenChiJin(in NinjaMiniState state) =>
        state.FightRemainingMs >= TenChiJinMinWindowMs
        && state.DowntimeInMs >= TenChiJinMinWindowMs;

    /// <summary>
    /// 推演单目标脱离近战时是否允许降级释放通灵之术·大虾蟆/虾蟆仙（仅防忍气溢出或终战/停手倾泻，
    /// 避免平时以 250 威力大虾蟆贱卖 400 威力六道轮回或 700 威力是生灭法）。
    /// </summary>
    public static bool ShouldAllowSingleTargetRangedFrog(in NinjaMiniState state) =>
        state.EffectiveNinki >= 90
        || state.EffectiveNinki + state.NextGcdNinkiGain > NinkiCap
        || state.FightRemainingMs <= 3L * state.GcdMs
        || state.DowntimeInMs <= 4L * state.GcdMs;

    private static byte EstimateNextGcdNinkiGainFromGcd(in NinjaGcdContext ctx, bool hasBunshin)
    {
        if (ctx.Level < NinkiMasteryLevel)
            return 0;

        var bunshinBonus = hasBunshin ? 5 : 0;
        if (ctx.KamaitachiRemaining > 0 && ctx.InBurst)
            return (byte)(10 + bunshinBonus);

        if (ctx.RaijuStacks > 0 && ctx.InBurst)
            return (byte)(5 + bunshinBonus);

        if (ctx.Combo == GustSlash.CanonicalId)
        {
            var finisher = ctx.Level >= 84 ? 15 : ctx.Level >= 78 ? 10 : 5;
            return (byte)(finisher + bunshinBonus);
        }

        return (byte)(5 + bunshinBonus);
    }

    private static byte EstimateNextGcdNinkiGainFromOgcd(in NinjaOgcdContext ctx, bool hasBunshin)
    {
        if (ctx.Level < NinkiMasteryLevel)
            return 0;

        var bunshinBonus = hasBunshin ? 5 : 0;
        if (NinjaPolicy.Remaining(ctx.Frame, PhantomKamaitachiReadyStatus) > 0 && ctx.InBurst)
            return (byte)(10 + bunshinBonus);

        if (ctx.Frame.Player.Combo is { RemainingMs: > 0, LastActionId: var lastComboId }
            && lastComboId == GustSlash.CanonicalId)
        {
            var finisher = ctx.Level >= 84 ? 15 : ctx.Level >= 78 ? 10 : 5;
            return (byte)(finisher + bunshinBonus);
        }

        return (byte)(5 + bunshinBonus);
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;
}
