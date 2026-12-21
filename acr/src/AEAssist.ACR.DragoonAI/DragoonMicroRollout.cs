using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dragoon.DragoonActions;
using static AEAssist4.Jobs.Dragoon.DragoonJobFacts;

namespace AEAssist.ACR.DragoonAI;

/// <summary>
/// 龙骑士微前瞻紧凑值快照（栈上值类型，总尺寸不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct DragoonMiniState
{
    private const byte FlagAoe = 1 << 0;
    private const byte FlagInHighBuff = 1 << 1;
    private const byte FlagInTwoMinuteBurst = 1 << 2;
    private const byte FlagDraconianFire = 1 << 3;
    private const byte FlagBurstDisabled = 1 << 4;

    public DragoonMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int lifeSurgeNextChargeMs,
        int lanceChargeCdMs,
        int battleLitanyCdMs,
        int geirskogulCdMs,
        int lifeRemainingMs,
        int raidBurstExpectedInMs,
        int fightRemainingMs,
        int downtimeInMs,
        byte comboStep,
        byte lifeSurgeCharges,
        byte lifeSurgeMaxCharges,
        byte firstmindsFocus,
        bool aoe,
        bool inHighBuff,
        bool inTwoMinuteBurst,
        bool draconianFire,
        bool burstDisabled)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        LifeSurgeNextChargeMs = Math.Max(0, lifeSurgeNextChargeMs);
        LanceChargeCdMs = Math.Max(0, lanceChargeCdMs);
        BattleLitanyCdMs = Math.Max(0, battleLitanyCdMs);
        GeirskogulCdMs = Math.Max(0, geirskogulCdMs);
        LifeRemainingMs = Math.Max(0, lifeRemainingMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        ComboStep = comboStep;
        LifeSurgeCharges = lifeSurgeCharges;
        LifeSurgeMaxCharges = lifeSurgeMaxCharges;
        FirstmindsFocus = firstmindsFocus;
        Flags = (byte)((aoe ? FlagAoe : 0)
            | (inHighBuff ? FlagInHighBuff : 0)
            | (inTwoMinuteBurst ? FlagInTwoMinuteBurst : 0)
            | (draconianFire ? FlagDraconianFire : 0)
            | (burstDisabled ? FlagBurstDisabled : 0));
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int LifeSurgeNextChargeMs { get; }
    public int LanceChargeCdMs { get; }
    public int BattleLitanyCdMs { get; }
    public int GeirskogulCdMs { get; }
    public int LifeRemainingMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public byte ComboStep { get; }
    public byte LifeSurgeCharges { get; }
    public byte LifeSurgeMaxCharges { get; }
    public byte FirstmindsFocus { get; }
    public byte Flags { get; }

    public bool Aoe => (Flags & FlagAoe) != 0;
    public bool InHighBuff => (Flags & FlagInHighBuff) != 0;
    public bool InTwoMinuteBurst => (Flags & FlagInTwoMinuteBurst) != 0;
    public bool DraconianFire => (Flags & FlagDraconianFire) != 0;
    public bool BurstDisabled => (Flags & FlagBurstDisabled) != 0;
}

/// <summary>
/// 第 2 层龙骑士栈上确定性微前瞻器（零堆分配纯静态方法）：
/// 基于实时 <c>GcdMs</c> 与连击相位推演龙剑防溢出与 1m/2m 爆发蓄层、天龙眼距下一发龙眼雷电/龙眼苍穹的精确 GCD 距离。
/// </summary>
internal static class DragoonMicroRollout
{
    private const byte StepNone = 0;
    private const byte StepStarter = 1;       // TrueThrust / RaidenThrust
    private const byte StepVorpal = 2;        // VorpalThrust / LanceBarrage (-> Heavens' Thrust)
    private const byte StepDisembowel = 3;    // Disembowel / SpiralBlow (-> Chaotic Spring)
    private const byte StepFullThrust = 4;    // FullThrust / Heavens' Thrust (-> Fang and Claw)
    private const byte StepChaosThrust = 5;   // ChaosThrust / ChaoticSpring (-> Wheeling Thrust)
    private const byte StepFangAndClaw = 6;   // FangAndClaw (-> Drakesbane, next 460 is 5 GCDs later)
    private const byte StepWheeling = 7;      // WheelingThrust (-> Drakesbane, next 460 is 3 GCDs later)
    private const byte StepDoomSpike = 8;     // DoomSpike / DraconianFury
    private const byte StepSonicThrust = 9;   // SonicThrust (-> Coerthan Torment)

    /// <summary>从当前帧 oGCD 上下文构造栈上紧凑推演状态。</summary>
    public static DragoonMiniState FromOgcdContext(
        in DragoonOgcdContext ctx,
        ActionStateSnapshot? lifeSurgeState)
    {
        var gcdMs = DragoonPolicy.GcdDuration(ctx.Frame);
        var draconianFire = DragoonPolicy.Remaining(ctx.Frame, DraconianFireStatus) > 0;
        var raidExpected = ctx.BurstClock.ExpectedInMs ?? long.MaxValue;
        return new DragoonMiniState(
            gcdMs: ClampPositiveMs(gcdMs, (int)BaseGcdMs),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            lifeSurgeNextChargeMs: ClampMs(lifeSurgeState?.NextChargeRemainingMs ?? 0L),
            lanceChargeCdMs: ctx.Level >= LanceChargeLevel ? ClampMs(ctx.LanceChargeCd) : int.MaxValue,
            battleLitanyCdMs: ctx.Level >= BattleLitanyLevel ? ClampMs(ctx.BattleLitanyCd) : int.MaxValue,
            geirskogulCdMs: ctx.Level >= GeirskogulLevel ? ClampMs(ctx.GeirskogulCd) : int.MaxValue,
            lifeRemainingMs: ClampMs(ctx.LifeLeft),
            raidBurstExpectedInMs: ClampMs(raidExpected),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            comboStep: EncodeComboStep(ctx.ComboAction),
            lifeSurgeCharges: lifeSurgeState?.CurrentCharges ?? 0,
            lifeSurgeMaxCharges: lifeSurgeState?.MaximumCharges ?? 1,
            firstmindsFocus: ctx.Gauge.FirstmindsFocus,
            aoe: ctx.Aoe,
            inHighBuff: ctx.InHighBuff,
            inTwoMinuteBurst: ctx.BattleLitanyLeft > 0 || ctx.RaidBuffLeft > 0,
            draconianFire: draconianFire,
            burstDisabled: ctx.Frame.BurstDisabled);
    }

    /// <summary>计算当前 460 威力战技之后到达下一发 460 威力战技（苍穹刺/云蒸龙变/山境酷刑）相隔的 GCD 数。</summary>
    public static int GcdsBetweenThisHeavyAndNext(in DragoonMiniState state)
    {
        if (state.Aoe)
            return 3;

        return state.ComboStep switch
        {
            StepVorpal => 2,        // HT -> F&C -> DB
            StepWheeling => 3,      // DB (CS branch) -> RT -> LB -> HT
            StepFangAndClaw => 5,   // DB (HT branch) -> RT -> SB -> CS -> WT -> DB
            _ => 3,
        };
    }

    /// <summary>计算距离下一发产天龙眼战技（龙眼雷电/龙眼苍穹）剩余的 GCD 数（0 表示下一发即产天龙眼）。</summary>
    public static int GcdsToNextFocusGrant(in DragoonMiniState state)
    {
        if (state.ComboStep == StepNone && state.DraconianFire)
            return 0;

        if (state.Aoe)
        {
            return state.ComboStep switch
            {
                StepSonicThrust => 1,
                StepDoomSpike => 2,
                _ => 3,
            };
        }

        return state.ComboStep switch
        {
            StepFangAndClaw or StepWheeling => 1,
            StepFullThrust or StepChaosThrust => 2,
            StepVorpal or StepDisembowel => 3,
            StepStarter => 4,
            _ => 5,
        };
    }

    /// <summary>
    /// 推演当前是否应保留单层龙剑以送入即将到来的猛枪/武神枪/团辅爆发窗：
    /// 只要下层充能不会在到达下一发 460 威力战技前满溢，保留单层龙剑零冷却损失。
    /// </summary>
    public static bool ShouldHoldLifeSurgeForBurst(
        in DragoonMiniState state,
        long timelineNextBurstInMs,
        bool hasTimelineBurst,
        bool timelineBurstAllowed)
    {
        if (state.LifeSurgeMaxCharges < 2
            || state.LifeSurgeCharges >= state.LifeSurgeMaxCharges
            || state.BurstDisabled
            || state.InHighBuff
            || state.FightRemainingMs <= DragoonPolicy.FightEndDumpMs
            || (state.DowntimeInMs > 0 && state.DowntimeInMs <= DragoonPolicy.DowntimeDumpMs))
        {
            return false;
        }

        long nextBurstCd = Math.Min(state.LanceChargeCdMs, state.GeirskogulCdMs);
        if (state.RaidBurstExpectedInMs is > 0 and < int.MaxValue)
            nextBurstCd = Math.Min(nextBurstCd, state.RaidBurstExpectedInMs);
        if (hasTimelineBurst && !timelineBurstAllowed)
            nextBurstCd = Math.Max(nextBurstCd, timelineNextBurstInMs);

        if (nextBurstCd >= int.MaxValue)
            return false;

        if (state.DowntimeInMs > 0 && nextBurstCd >= state.DowntimeInMs)
            return false;

        if (state.FightRemainingMs < int.MaxValue && state.FightRemainingMs <= nextBurstCd + 5_000)
            return false;

        // 精确按连击相位判断跳过本发 460 战技是否会在下一发 460 战技前溢出第 2 层充能。
        var gapToNextHeavyMs = (long)GcdsBetweenThisHeavyAndNext(in state) * state.GcdMs + 500L;
        if (state.LifeSurgeNextChargeMs > 0
            && state.LifeSurgeNextChargeMs <= gapToNextHeavyMs
            && nextBurstCd > state.LifeSurgeNextChargeMs)
        {
            return false;
        }

        return nextBurstCd <= 20_000
            || (state.LifeSurgeNextChargeMs > 0 && state.LifeSurgeNextChargeMs + 5_000 >= nextBurstCd);
    }

    /// <summary>推演天龙眼满 2 层时是否应暂缓天龙点睛以对齐即将到来的爆发/团辅窗口（零溢出保证）。</summary>
    public static bool ShouldHoldWyrmwindForBurst(
        in DragoonMiniState state,
        long timelineNextBurstInMs,
        bool hasTimelineBurst,
        bool timelineBurstAllowed)
    {
        if (state.BurstDisabled
            || state.InHighBuff
            || state.FightRemainingMs <= DragoonPolicy.FightEndDumpMs
            || (state.DowntimeInMs > 0 && state.DowntimeInMs <= DragoonPolicy.DowntimeDumpMs))
        {
            return false;
        }

        var gcdsToFocus = GcdsToNextFocusGrant(in state);
        if (gcdsToFocus <= 0)
            return false;

        var safeHoldMs = (long)gcdsToFocus * state.GcdMs + state.GcdRemainingMs;
        long nextBurstCd = Math.Min(state.LanceChargeCdMs, state.GeirskogulCdMs);
        if (state.RaidBurstExpectedInMs is > 0 and < int.MaxValue)
            nextBurstCd = Math.Min(nextBurstCd, state.RaidBurstExpectedInMs);
        if (hasTimelineBurst && !timelineBurstAllowed)
            nextBurstCd = Math.Max(nextBurstCd, timelineNextBurstInMs);

        if (nextBurstCd >= int.MaxValue)
            return false;

        if (state.DowntimeInMs > 0 && nextBurstCd >= state.DowntimeInMs)
            return false;

        if (state.FightRemainingMs < int.MaxValue && state.FightRemainingMs <= nextBurstCd + 2_500)
            return false;

        return nextBurstCd <= safeHoldMs;
    }

    private static byte EncodeComboStep(uint comboAction) => comboAction switch
    {
        TrueThrustId or RaidenThrustId => StepStarter,
        VorpalThrustId or LanceBarrageId => StepVorpal,
        DisembowelId or SpiralBlowId => StepDisembowel,
        FullThrustId or HeavensThrustId => StepFullThrust,
        ChaosThrustId or ChaoticSpringId => StepChaosThrust,
        FangAndClawId => StepFangAndClaw,
        WheelingThrustId => StepWheeling,
        DoomSpikeId or DraconianFuryId => StepDoomSpike,
        SonicThrustId => StepSonicThrust,
        _ => StepNone,
    };

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;

    private static int ClampPositiveMs(long value, int fallback) =>
        value <= 0 ? fallback : value >= int.MaxValue ? int.MaxValue : (int)value;
}
