using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerActions;
using static AEAssist4.Jobs.Gunbreaker.GunbreakerJobFacts;

namespace AEAssist.ACR.GunbreakerAI;

/// <summary>
/// 绝枪战士微前瞻紧凑值快照（栈上值类型，总尺寸 40 字节 ≤ 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct GunbreakerMiniState
{
    private const ushort FlagInNoMercy = 1 << 0;
    private const ushort FlagHasSonicBreak = 1 << 1;
    private const ushort FlagHasReignReady = 1 << 2;
    private const ushort FlagDotBlacklisted = 1 << 3;

    /// <summary>构造绝枪战士微前瞻紧凑值快照。</summary>
    public GunbreakerMiniState(
        int gcdMs,
        int noMercyCdMs,
        int noMercyRemainingMs,
        int raidBurstExpectedInMs,
        int fightRemainingMs,
        int downtimeInMs,
        int gnashingNextChargeMs,
        byte level,
        byte ammo,
        byte ammoStep,
        byte hits,
        byte gnashingCharges,
        byte gnashingMaxCharges,
        bool inNoMercy,
        bool hasSonicBreak,
        bool hasReignReady,
        bool dotBlacklisted)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        NoMercyCdMs = Math.Max(0, noMercyCdMs);
        NoMercyRemainingMs = Math.Max(0, noMercyRemainingMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        GnashingNextChargeMs = Math.Max(0, gnashingNextChargeMs);
        Flags = (ushort)((inNoMercy ? FlagInNoMercy : 0)
            | (hasSonicBreak ? FlagHasSonicBreak : 0)
            | (hasReignReady ? FlagHasReignReady : 0)
            | (dotBlacklisted ? FlagDotBlacklisted : 0));
        Level = level;
        Ammo = ammo;
        AmmoStep = ammoStep;
        Hits = hits;
        GnashingCharges = gnashingCharges;
        GnashingMaxCharges = gnashingMaxCharges;
    }

    public int GcdMs { get; }
    public int NoMercyCdMs { get; }
    public int NoMercyRemainingMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public int GnashingNextChargeMs { get; }
    public ushort Flags { get; }
    public byte Level { get; }
    public byte Ammo { get; }
    public byte AmmoStep { get; }
    public byte Hits { get; }
    public byte GnashingCharges { get; }
    public byte GnashingMaxCharges { get; }

    public bool InNoMercy => (Flags & FlagInNoMercy) != 0;
    public bool HasSonicBreak => (Flags & FlagHasSonicBreak) != 0;
    public bool HasReignReady => (Flags & FlagHasReignReady) != 0;
    public bool DotBlacklisted => (Flags & FlagDotBlacklisted) != 0;
}

/// <summary>
/// 绝枪战士第 2 层栈上确定性微前瞻器（K &lt;= 6 步推演，零堆分配纯静态方法）：
/// 推演终战 &lt;= 6 GCD 无后续无情/团辅时的晶壤、烈牙与狮心连倾泻窗口。
/// </summary>
internal static class GunbreakerMicroRollout
{
    private const long DefaultGcdMs = 2_500;

    /// <summary>从绝枪战士 GCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static GunbreakerMiniState FromGcdContext(in GunbreakerGcdContext ctx)
    {
        var gfState = FrameQuery.Action(ctx.Frame, GnashingFang.Key);
        var burst = ctx.BurstClock;
        return new GunbreakerMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            noMercyCdMs: ClampMs(ctx.NoMercyCdMs),
            noMercyRemainingMs: ClampMs(ctx.NoMercyRemainingMs),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            gnashingNextChargeMs: ClampMs(gfState?.NextChargeRemainingMs ?? 0L),
            level: ctx.Level,
            ammo: ctx.Ammo,
            ammoStep: ctx.AmmoStep,
            hits: (byte)Math.Min(byte.MaxValue, ctx.Hits),
            gnashingCharges: gfState?.CurrentCharges ?? 0,
            gnashingMaxCharges: gfState?.MaximumCharges ?? 1,
            inNoMercy: ctx.InNoMercy,
            hasSonicBreak: ctx.ReadyToBreakMs > 0,
            hasReignReady: ctx.ReadyToReignMs > 0,
            dotBlacklisted: ctx.IsDotBlacklisted);
    }

    /// <summary>判断在残余 &lt;= 6 GCD 的终战收尾窗内是否已无后续无情与团辅可等，应立即倾泻资源。</summary>
    public static bool ShouldDumpBeforeFightEnd(in GunbreakerMiniState state)
    {
        if (state.FightRemainingMs <= 3L * state.GcdMs)
            return true;

        if (state.FightRemainingMs > 6L * state.GcdMs)
            return false;

        return state.NoMercyCdMs >= state.FightRemainingMs
            && state.RaidBurstExpectedInMs >= state.FightRemainingMs;
    }

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
