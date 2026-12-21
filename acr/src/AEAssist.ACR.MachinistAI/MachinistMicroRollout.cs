using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Machinist;

namespace AEAssist.ACR.MachinistAI;

/// <summary>机工士栈上确定性微前瞻只读状态快照（值类型，60 字节 ≤ 64 字节，零堆分配）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct MachinistMiniState
{
    private const byte FlagBurstDisabled = 1 << 0;
    private const byte FlagAoeDisabled = 1 << 1;
    private const byte FlagIsPack = 1 << 2;
    private const byte FlagSaveDyingTrash = 1 << 3;
    private const byte FlagHasPartyCoordination = 1 << 4;
    private const byte FlagInSupportWindow = 1 << 5;
    private const byte FlagTimelineBurstAllowed = 1 << 6;
    private const byte FlagFreeHeat = 1 << 7;

    private const byte FlagIsOverheated = 1 << 0;
    private const byte FlagWildfireUp = 1 << 1;
    private const byte FlagWildfireReady = 1 << 2;
    private const byte FlagReassembled = 1 << 3;
    private const byte FlagExcavatorReady = 1 << 4;
    private const byte FlagFullMetalReady = 1 << 5;
    private const byte FlagRobotActive = 1 << 6;
    private const byte FlagNextGcdIsTool = 1 << 7;

    public readonly int FightRemainingMs;
    public readonly int NextDowntimeInMs;
    public readonly int EffectiveRemainingMs;
    public readonly int SupportRemainingMs;
    public readonly int TimeToNextSupportMs;
    public readonly int WildfireCdMs;
    public readonly int FullMetalLeftMs;
    public readonly int ReassembleNextChargeMs;
    public readonly int DrillNextChargeMs;
    public readonly int AnchorCdMs;
    public readonly int ChainSawCdMs;
    public readonly short GcdMs;
    public readonly short GcdRemainingMs;
    public readonly byte Level;
    public readonly byte Heat;
    public readonly byte Battery;
    public readonly byte NextGcdBatteryGain;
    public readonly byte DrillCharges;
    public readonly byte ReassembleCharges;
    public readonly byte DoubleCheckCharges;
    public readonly byte CheckmateCharges;
    private readonly byte _flags1;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public MachinistMiniState(
        byte level,
        byte heat,
        byte battery,
        byte nextGcdBatteryGain,
        byte drillCharges,
        byte reassembleCharges,
        byte doubleCheckCharges,
        byte checkmateCharges,
        short gcdMs,
        short gcdRemainingMs,
        int fightRemainingMs,
        int nextDowntimeInMs,
        int effectiveRemainingMs,
        int supportRemainingMs,
        int timeToNextSupportMs,
        int wildfireCdMs,
        int fullMetalLeftMs,
        int reassembleNextChargeMs,
        int drillNextChargeMs,
        int anchorCdMs,
        int chainSawCdMs,
        bool burstDisabled,
        bool aoeDisabled,
        bool isPack,
        bool saveDyingTrash,
        bool hasPartyCoordination,
        bool inSupportWindow,
        bool timelineBurstAllowed,
        bool freeHeat,
        bool isOverheated,
        bool wildfireUp,
        bool wildfireReady,
        bool reassembled,
        bool excavatorReady,
        bool fullMetalReady,
        bool robotActive,
        bool nextGcdIsTool)
    {
        Level = level;
        Heat = heat;
        Battery = battery;
        NextGcdBatteryGain = nextGcdBatteryGain;
        DrillCharges = drillCharges;
        ReassembleCharges = reassembleCharges;
        DoubleCheckCharges = doubleCheckCharges;
        CheckmateCharges = checkmateCharges;
        GcdMs = gcdMs;
        GcdRemainingMs = gcdRemainingMs;
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        NextDowntimeInMs = Math.Max(0, nextDowntimeInMs);
        EffectiveRemainingMs = Math.Max(0, effectiveRemainingMs);
        SupportRemainingMs = Math.Max(0, supportRemainingMs);
        TimeToNextSupportMs = Math.Max(0, timeToNextSupportMs);
        WildfireCdMs = Math.Max(0, wildfireCdMs);
        FullMetalLeftMs = Math.Max(0, fullMetalLeftMs);
        ReassembleNextChargeMs = Math.Max(0, reassembleNextChargeMs);
        DrillNextChargeMs = Math.Max(0, drillNextChargeMs);
        AnchorCdMs = Math.Max(0, anchorCdMs);
        ChainSawCdMs = Math.Max(0, chainSawCdMs);
        _flags1 = (byte)(
            (burstDisabled ? FlagBurstDisabled : 0)
            | (aoeDisabled ? FlagAoeDisabled : 0)
            | (isPack ? FlagIsPack : 0)
            | (saveDyingTrash ? FlagSaveDyingTrash : 0)
            | (hasPartyCoordination ? FlagHasPartyCoordination : 0)
            | (inSupportWindow ? FlagInSupportWindow : 0)
            | (timelineBurstAllowed ? FlagTimelineBurstAllowed : 0)
            | (freeHeat ? FlagFreeHeat : 0));
        _flags2 = (byte)(
            (isOverheated ? FlagIsOverheated : 0)
            | (wildfireUp ? FlagWildfireUp : 0)
            | (wildfireReady ? FlagWildfireReady : 0)
            | (reassembled ? FlagReassembled : 0)
            | (excavatorReady ? FlagExcavatorReady : 0)
            | (fullMetalReady ? FlagFullMetalReady : 0)
            | (robotActive ? FlagRobotActive : 0)
            | (nextGcdIsTool ? FlagNextGcdIsTool : 0));
    }

    public bool BurstDisabled => (_flags1 & FlagBurstDisabled) != 0;
    public bool AoeDisabled => (_flags1 & FlagAoeDisabled) != 0;
    public bool IsPack => (_flags1 & FlagIsPack) != 0;
    public bool SaveDyingTrash => (_flags1 & FlagSaveDyingTrash) != 0;
    public bool HasPartyCoordination => (_flags1 & FlagHasPartyCoordination) != 0;
    public bool InSupportWindow => (_flags1 & FlagInSupportWindow) != 0;
    public bool TimelineBurstAllowed => (_flags1 & FlagTimelineBurstAllowed) != 0;
    public bool FreeHeat => (_flags1 & FlagFreeHeat) != 0;

    public bool IsOverheated => (_flags2 & FlagIsOverheated) != 0;
    public bool WildfireUp => (_flags2 & FlagWildfireUp) != 0;
    public bool WildfireReady => (_flags2 & FlagWildfireReady) != 0;
    public bool Reassembled => (_flags2 & FlagReassembled) != 0;
    public bool ExcavatorReady => (_flags2 & FlagExcavatorReady) != 0;
    public bool FullMetalReady => (_flags2 & FlagFullMetalReady) != 0;
    public bool RobotActive => (_flags2 & FlagRobotActive) != 0;
    public bool NextGcdIsTool => (_flags2 & FlagNextGcdIsTool) != 0;
}

/// <summary>机工士栈上零分配确定性微前瞻与资源/爆发对齐推演工具。</summary>
internal static class MachinistMicroRollout
{
    private const int EndgameGcdHorizon = 6;

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static MachinistMiniState FromContext(
        in MachinistContext ctx,
        ActionCatalogEntry? nextGcd = null,
        MachinistSupportWindow? precomputedSupport = null)
    {
        var support = precomputedSupport ?? ctx.SupportWindow;
        var drillState = FrameQuery.Action(ctx.Frame, MachinistActions.Drill.Key);
        var reassembleState = FrameQuery.Action(ctx.Frame, MachinistActions.Reassemble.Key);
        var anchorState = FrameQuery.Action(ctx.Frame, MachinistActions.Anchor.Key);
        var chainSawState = FrameQuery.Action(ctx.Frame, MachinistActions.ChainSaw.Key);
        var firstCharge = ctx.FirstCharge;
        var secondCharge = ctx.SecondCharge;
        var wfState = ctx.WildfireState;

        var gcdMs = (short)Math.Clamp(ctx.NormalGcdMs, 1_500L, 3_000L);
        var gcdRemMs = (short)Math.Clamp(ctx.OgcdNextGcdMs, 0L, short.MaxValue);
        var batteryGain = (byte)Math.Clamp(MachinistPolicy.BatteryGain(nextGcd), 0, 100);
        var excavatorReady = MachinistPolicy.HasSelfStatus(ctx.Frame, MachinistJobFacts.ExcavatorReady);

        return new MachinistMiniState(
            level: ctx.Level,
            heat: ctx.HasGauge ? ctx.Gauge.Heat : (byte)0,
            battery: ctx.HasGauge ? ctx.Gauge.Battery : (byte)0,
            nextGcdBatteryGain: batteryGain,
            drillCharges: (byte)Math.Clamp((int)(drillState?.CurrentCharges ?? 0), 0, (int)byte.MaxValue),
            reassembleCharges: (byte)Math.Clamp((int)(reassembleState?.CurrentCharges ?? 0), 0, (int)byte.MaxValue),
            doubleCheckCharges: (byte)Math.Clamp((int)(firstCharge?.CurrentCharges ?? 0), 0, (int)byte.MaxValue),
            checkmateCharges: (byte)Math.Clamp((int)(secondCharge?.CurrentCharges ?? 0), 0, (int)byte.MaxValue),
            gcdMs: gcdMs,
            gcdRemainingMs: gcdRemMs,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            effectiveRemainingMs: ClampMs(ctx.UptimeRemainingMs),
            supportRemainingMs: ClampMs(support.SupportRemainingMs),
            timeToNextSupportMs: ClampMs(support.TimeToNextSupportMs),
            wildfireCdMs: ClampMs(wfState?.CooldownRemainingMs ?? int.MaxValue),
            fullMetalLeftMs: ClampMs(ctx.FullMetalRemainingMs),
            reassembleNextChargeMs: ClampMs(reassembleState is { MaximumCharges: >= 2 } rState
                ? (rState.NextChargeRemainingMs ?? int.MaxValue)
                : (reassembleState?.CooldownRemainingMs ?? int.MaxValue)),
            drillNextChargeMs: ClampMs(drillState is { MaximumCharges: >= 2 } dState
                ? (dState.NextChargeRemainingMs ?? int.MaxValue)
                : (drillState?.CooldownRemainingMs ?? int.MaxValue)),
            anchorCdMs: ClampMs(anchorState?.CooldownRemainingMs ?? int.MaxValue),
            chainSawCdMs: ClampMs(chainSawState?.CooldownRemainingMs ?? int.MaxValue),
            burstDisabled: ctx.Frame.BurstDisabled,
            aoeDisabled: ctx.Frame.AoeDisabled,
            isPack: ctx.Coverage.IsPack,
            saveDyingTrash: ctx.SaveDyingTrash,
            hasPartyCoordination: support.HasPartyCoordination,
            inSupportWindow: support.InSupportWindow,
            timelineBurstAllowed: ctx.TimelineBurstAllowed,
            freeHeat: ctx.FreeHeat,
            isOverheated: ctx.IsOverheated,
            wildfireUp: ctx.WildfireUp,
            wildfireReady: ctx.WildfireReady,
            reassembled: ctx.EffectiveReassembled,
            excavatorReady: excavatorReady,
            fullMetalReady: ctx.OgcdFullMetal,
            robotActive: ctx.HasGauge && ctx.Gauge.IsRobotActive,
            nextGcdIsTool: MachinistPolicy.IsTool(nextGcd));
    }

    /// <summary>判断当前是否处于终战或停手前（≤ 6×GCD）的倾泻阶段。</summary>
    public static bool IsEndgameDumpWindow(in MachinistMiniState state) =>
        state.EffectiveRemainingMs <= EndgameGcdHorizon * state.GcdMs;

    /// <summary>判断目标支援窗口能否在战斗结束或下次停手之前到来。</summary>
    public static bool CanReachSupportWindow(in MachinistMiniState state) =>
        state.HasPartyCoordination
        && !state.InSupportWindow
        && state.TimeToNextSupportMs < state.EffectiveRemainingMs - state.GcdMs;

    /// <summary>推演自动模式下是否应立即召唤后式自走人偶／炮塔及防溢开关。</summary>
    public static MachinistQueenDispatch EvaluateAutomaticQueen(in MachinistMiniState state)
    {
        if (state.RobotActive || state.Battery < MachinistJobFacts.RobotMinimumBattery || state.SaveDyingTrash)
            return default;

        ref readonly var tune = ref MachinistTuning.Active;
        var endDumpMs = MachinistPolicy.DowntimeQueenDumpMs;
        // 已知终战不足 2.5s 时人偶来不及出伤且会挤占末拍 180p 能力技插槽；其余终战直接结清电量，短停手则保留。
        if (state.FightRemainingMs < 2_500)
            return default;
        if (state.FightRemainingMs <= endDumpMs)
            return new(true, true);
        if (state.EffectiveRemainingMs <= MachinistPolicy.DowntimeQueenHoldMs)
            return default;
        if (state.EffectiveRemainingMs <= endDumpMs)
            return new(true, true);

        var burst = !state.BurstDisabled;
        var inOwnBurst = state.FreeHeat || state.FullMetalReady || state.WildfireReady || state.WildfireUp;

        if (!state.HasPartyCoordination)
        {
            var soloSummon = state.Battery == MachinistJobFacts.GaugeMax || (burst && inOwnBurst);
            return new(true, soloSummon);
        }

        var holdMaxMs = (int)Math.Round(tune.QueenHoldForSupportMaxMs);
        var minBatteryInSupp = (byte)Math.Clamp((int)Math.Round(tune.QueenMinBatteryInSupport), MachinistJobFacts.RobotMinimumBattery, MachinistJobFacts.GaugeMax);
        var minSupportLeftMs = (int)Math.Round(tune.QueenMinSupportLeftMs);
        var leadDeferMs = (int)Math.Round(tune.SupportLeadDeferMs);

        if (state.InSupportWindow || state.WildfireUp)
        {
            var inBuffWindow = inOwnBurst
                || (state.InSupportWindow
                    && state.Battery >= minBatteryInSupp
                    && state.SupportRemainingMs >= minSupportLeftMs
                    && state.WildfireCdMs > 30_000);
            if (burst && inBuffWindow)
                return new(true, true);
        }

        var canReachSupport = CanReachSupportWindow(in state);
        var holdForImminentSupport = canReachSupport && state.TimeToNextSupportMs <= holdMaxMs;
        if (holdForImminentSupport)
        {
            // 若距团辅或爆发窗极近且下发非满溢技能仍可控，则保留至窗内；否则仅由过充规则在真会溢出时兜底。
            var strictHold = state.TimeToNextSupportMs <= leadDeferMs
                && state.Battery + state.NextGcdBatteryGain <= MachinistJobFacts.GaugeMax;
            return new(!strictHold, false);
        }

        return new(true, state.Battery == MachinistJobFacts.GaugeMax);
    }

    /// <summary>推演在开启 5 发过热前是否会导致固定 CD 工具技或钻头充能溢出。</summary>
    public static bool WouldToolOrDrillCapDuringOverheat(
        in MachinistMiniState state,
        long heatDeadlineMs,
        bool anchorUnlocked,
        bool chainSawUnlocked,
        bool drillUnlocked)
    {
        if (state.IsPack)
            return false;

        if (state.ExcavatorReady)
            return true;

        if (anchorUnlocked && state.AnchorCdMs <= heatDeadlineMs)
            return true;

        if (chainSawUnlocked && state.Level >= MachinistJobFacts.ChainSawLevel && state.ChainSawCdMs <= heatDeadlineMs)
            return true;

        if (drillUnlocked && state.Level >= MachinistJobFacts.DrillLevel)
        {
            if (state.Level >= MachinistJobFacts.EnhancedDrillLevel)
            {
                if (state.DrillCharges >= 2 || (state.DrillCharges == 1 && state.DrillNextChargeMs <= heatDeadlineMs))
                    return true;
            }
            else if (state.DrillNextChargeMs <= heatDeadlineMs)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>推演是否应为即将进入的团辅窗暂缓对窗外工具技交出整备（不损失充能再生）。</summary>
    public static bool ShouldDeferReassembleForSupport(
        in MachinistMiniState state,
        bool nextGcdIsPreSupportTool)
    {
        if (!nextGcdIsPreSupportTool
            || state.BurstDisabled
            || state.SaveDyingTrash
            || !CanReachSupportWindow(in state))
        {
            return false;
        }

        var deferMs = (int)Math.Round(MachinistTuning.Active.ReassembleSupportDeferMs);
        if (deferMs <= 0 || state.TimeToNextSupportMs > deferMs)
            return false;

        // 满 2 层时 55s 冷却已停转，仅在距团辅 <= 1 个 GCD 时短等，避免白白损失整备冷却再生。
        if (state.ReassembleCharges >= 2)
        {
            if (state.TimeToNextSupportMs > state.GcdMs)
                return false;
            var hasUpcomingInSupportTool = state.AnchorCdMs <= state.TimeToNextSupportMs + state.GcdMs
                || (state.Level >= MachinistJobFacts.ChainSawLevel && state.ChainSawCdMs <= state.TimeToNextSupportMs + state.GcdMs)
                || state.ExcavatorReady
                || state.DrillCharges >= 1;
            return hasUpcomingInSupportTool;
        }

        return state.ReassembleNextChargeMs > state.TimeToNextSupportMs + state.GcdMs;
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
