using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Paladin;
using static AEAssist4.Jobs.Paladin.PaladinActions;
using static AEAssist4.Jobs.Paladin.PaladinJobFacts;

namespace AEAssist.ACR.PaladinAI;

/// <summary>
/// 骑士微前瞻紧凑值快照（栈上值类型，总尺寸 48 字节 ≤ 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct PaladinMiniState
{
    private const ushort FlagCannotHardcast = 1 << 0;
    private const ushort FlagWithinMelee = 1 << 1;
    private const ushort FlagWithinSpellRange = 1 << 2;
    private const ushort FlagInFightOrFlight = 1 << 3;
    private const ushort FlagHasDivineMight = 1 << 4;
    private const ushort FlagHasAnySwordProc = 1 << 5;
    private const ushort FlagHasGoringReady = 1 << 6;
    private const ushort FlagHasPendingEndWeave = 1 << 7;

    /// <summary>构造骑士微前瞻紧凑值快照。</summary>
    public PaladinMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int fofCdMs,
        int raidBurstExpectedInMs,
        int fightRemainingMs,
        int downtimeInMs,
        ushort mp,
        byte level,
        byte hits,
        byte comboStep,
        byte requiescatStacks,
        bool cannotHardcast,
        bool withinMelee,
        bool withinSpellRange,
        bool inFightOrFlight,
        bool hasDivineMight,
        bool hasAnySwordProc,
        bool hasGoringReady,
        bool hasPendingEndWeave = false)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        FofCdMs = Math.Max(0, fofCdMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        Mp = mp;
        Flags = (ushort)((cannotHardcast ? FlagCannotHardcast : 0)
            | (withinMelee ? FlagWithinMelee : 0)
            | (withinSpellRange ? FlagWithinSpellRange : 0)
            | (inFightOrFlight ? FlagInFightOrFlight : 0)
            | (hasDivineMight ? FlagHasDivineMight : 0)
            | (hasAnySwordProc ? FlagHasAnySwordProc : 0)
            | (hasGoringReady ? FlagHasGoringReady : 0)
            | (hasPendingEndWeave ? FlagHasPendingEndWeave : 0));
        Level = level;
        Hits = hits;
        ComboStep = comboStep;
        RequiescatStacks = requiescatStacks;
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int FofCdMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public ushort Mp { get; }
    public ushort Flags { get; }
    public byte Level { get; }
    public byte Hits { get; }
    public byte ComboStep { get; }
    public byte RequiescatStacks { get; }

    public bool CannotHardcast => (Flags & FlagCannotHardcast) != 0;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool WithinSpellRange => (Flags & FlagWithinSpellRange) != 0;
    public bool InFightOrFlight => (Flags & FlagInFightOrFlight) != 0;
    public bool HasDivineMight => (Flags & FlagHasDivineMight) != 0;
    public bool HasAnySwordProc => (Flags & FlagHasAnySwordProc) != 0;
    public bool HasGoringReady => (Flags & FlagHasGoringReady) != 0;
    public bool HasPendingEndWeave => (Flags & FlagHasPendingEndWeave) != 0;
}

/// <summary>
/// 骑士第 2 层栈上确定性微前瞻器（K &lt;= 6 步推演，零堆分配纯静态方法）：
/// 推演终战 &lt;= 6 GCD 无后续爆发倾泻窗口，以及终战/停手前站定读条圣灵（400p）替代低威力先锋剑/暴乱剑的收益。
/// </summary>
internal static class PaladinMicroRollout
{
    private const long DefaultGcdMs = 2_500;
    private const long HolySpiritCastMs = 1_500;
    private const ushort HolySpiritMpCost = 1_000;

    /// <summary>从骑士 GCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static PaladinMiniState FromGcdContext(in PaladinGcdContext ctx)
    {
        var frame = ctx.Frame;
        var burst = ctx.BurstClock;
        var hasSwordProc = PaladinPolicy.HasStatus(frame, SepulchreReadyStatus)
            || PaladinPolicy.HasStatus(frame, SupplicationReadyStatus)
            || PaladinPolicy.HasStatus(frame, AtonementReadyStatus);

        var hasPendingEndWeave = ctx.WithinMeleeRange
            && (PaladinPolicy.Ready(frame, Intervene)
                || PaladinPolicy.Ready(frame, SpiritsWithin)
                || PaladinPolicy.Ready(frame, CircleOfScorn)
                || (PaladinPolicy.HasStatus(frame, BladeOfHonorReadyStatus) && PaladinPolicy.Ready(frame, BladeOfHonor)));

        return new PaladinMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            fofCdMs: ClampMs(PaladinPolicy.CooldownRemaining(frame, FightOrFlight)),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            mp: ClampMp(frame.Player.CurrentMp ?? 0u),
            level: ctx.Level,
            hits: (byte)Math.Min(byte.MaxValue, ctx.Hits),
            comboStep: ReadComboStep(frame),
            requiescatStacks: (byte)Math.Min(byte.MaxValue, ctx.RequiescatStacks),
            cannotHardcast: FrameQuery.CannotHardcast(frame),
            withinMelee: ctx.WithinMeleeRange,
            withinSpellRange: ctx.WithinSpellRange,
            inFightOrFlight: ctx.FightOrFlightRemainingMs > 0,
            hasDivineMight: PaladinPolicy.HasStatus(frame, DivineMightStatus),
            hasAnySwordProc: hasSwordProc,
            hasGoringReady: PaladinPolicy.HasStatus(frame, GoringBladeReadyStatus),
            hasPendingEndWeave: hasPendingEndWeave);
    }

    /// <summary>判断在残余 &lt;= 6 GCD 的终战收尾窗内是否已无后续战逃或团辅可等，应立即倾泻资源。</summary>
    public static bool ShouldDumpBeforeFightEnd(in PaladinMiniState state)
    {
        if (state.FightRemainingMs <= 3L * state.GcdMs)
            return true;

        if (state.FightRemainingMs > 6L * state.GcdMs)
            return false;

        var noFofBeforeEnd = state.FofCdMs >= state.FightRemainingMs;
        var noRaidBeforeEnd = state.RaidBurstExpectedInMs >= state.FightRemainingMs;
        return noFofBeforeEnd && noRaidBeforeEnd;
    }

    /// <summary>
    /// 推演终战或停手前最后 K &lt;= 4 个 GCD 内，是否应以站定读条圣灵（400p）替代低威力先锋剑（220p）/暴乱剑（330p）。
    /// </summary>
    public static bool ShouldHardcastHolySpiritInEndWindow(in PaladinMiniState state)
    {
        if (state.Level < HolySpiritLevel
            || state.CannotHardcast
            || !state.WithinSpellRange
            || state.Hits >= 3
            || state.Mp < HolySpiritMpCost
            || state.RequiescatStacks > 0
            || state.HasDivineMight
            || state.HasAnySwordProc
            || state.HasGoringReady
            || state.HasPendingEndWeave)
        {
            return false;
        }

        var windowMs = Math.Min((long)state.FightRemainingMs, state.DowntimeInMs);
        if (windowMs > 4L * state.GcdMs || windowMs <= state.GcdRemainingMs + HolySpiritCastMs + PaladinPolicy.ProcMarginMs)
            return false;

        var remainingGcds = (int)Math.Max(1L, (windowMs - state.GcdRemainingMs - HolySpiritCastMs) / state.GcdMs + 1);
        if (remainingGcds > 4)
            return false;

        // 已有暴乱剑连击段（下一步即王权剑 460p）时继续打王权剑。
        if (state.ComboStep == 2)
            return false;

        var hsPotency = PaladinActionTable.HolySpiritBasePotency(state.Level);
        var fastPotency = state.Level >= 94 ? 220 : state.Level >= 84 ? 200 : 150;
        var riotPotency = state.Level >= 94 ? 330 : state.Level >= 84 ? 300 : 260;
        var royalPotency = state.Level >= 94 ? 460 : state.Level >= 84 ? 400 : state.Level >= RoyalAuthorityLevel ? 360 : 330;
        var dmPotency = state.Level >= DivineMagicMasteryLevel ? PaladinActionTable.HolySpiritDivineMightPotency(state.Level) : fastPotency;

        if (state.ComboStep == 1)
        {
            // 下一步为暴乱剑：仅剩 1 GCD 时圣灵 400 > 暴乱 330；剩 2 GCD 时仅当 2*HS > 暴乱+王权且蓝够 2 发。
            if (remainingGcds == 1)
                return hsPotency > riotPotency;
            if (remainingGcds == 2)
                return state.Mp >= 2 * HolySpiritMpCost && 2 * hsPotency > riotPotency + royalPotency;
            return false;
        }

        // 无连击（下一步为先锋剑）：逐 K 对比全读条圣灵（受 MP 限制）与从先锋剑起步的连击序列。
        var comboTotal = remainingGcds switch
        {
            1 => fastPotency,
            2 => fastPotency + riotPotency,
            3 => fastPotency + riotPotency + royalPotency,
            _ => fastPotency + riotPotency + royalPotency + dmPotency,
        };

        var affordableHs = Math.Min(remainingGcds, state.Mp / HolySpiritMpCost);
        var fillerLeft = remainingGcds - affordableHs;
        var fillerPotency = fillerLeft switch
        {
            0 => 0,
            1 => fastPotency,
            2 => fastPotency + riotPotency,
            _ => fastPotency + riotPotency + royalPotency,
        };
        var hsTotal = affordableHs * hsPotency + fillerPotency;
        return hsTotal > comboTotal;
    }

    internal static byte ReadComboStep(ICombatFrame frame)
    {
        var combo = PaladinPolicy.ActiveCombo(frame);
        if (combo == FastBlade.CanonicalId)
            return 1;
        if (combo == RiotBlade.CanonicalId)
            return 2;
        if (combo == TotalEclipse.CanonicalId)
            return 3;
        return 0;
    }

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static ushort ClampMp(uint mp) =>
        mp >= ushort.MaxValue ? ushort.MaxValue : (ushort)mp;
}
