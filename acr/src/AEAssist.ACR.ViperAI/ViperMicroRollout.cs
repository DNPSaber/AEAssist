using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Viper.ViperActions;
using static AEAssist4.Jobs.Viper.ViperJobFacts;

namespace AEAssist.ACR.ViperAI;

/// <summary>
/// 蝰蛇剑士微前瞻紧凑值快照（栈上值类型，总尺寸不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct ViperMiniState
{
    private const byte FlagWithinMelee = 1 << 0;
    private const byte FlagMeleeReach = 1 << 1;
    private const byte FlagWithinRanged = 1 << 2;
    private const byte FlagHasBurstTarget = 1 << 3;
    private const byte FlagHasPartyOrTimelineBurst = 1 << 4;
    private const byte FlagTimelineBurstHold = 1 << 5;
    private const byte FlagHasPendingPoised = 1 << 6;
    private const byte FlagAoeDisabled = 1 << 7;

    public ViperMiniState(
        int baseGcdMs,
        int gcdRemainingMs,
        int huntersInstinctMs,
        int swiftscaledMs,
        int medicatedMs,
        int raidRemainingMs,
        int raidExpectedInMs,
        int viceNextChargeMs,
        int serpentsIreCdMs,
        int readyToReawakenMs,
        int reawakenedMs,
        int fightRemainingMs,
        int downtimeInMs,
        byte level,
        byte rattlingCoilStacks,
        byte serpentOffering,
        byte anguineTribute,
        byte viceCharges,
        byte aoeHits,
        bool withinMelee,
        bool meleeReach,
        bool withinRanged,
        bool hasBurstTarget,
        bool hasPartyOrTimelineBurst,
        bool timelineBurstHold,
        bool hasPendingPoised,
        bool aoeDisabled)
    {
        BaseGcdMs = Math.Max(1_000, baseGcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        HuntersInstinctMs = Math.Max(0, huntersInstinctMs);
        SwiftscaledMs = Math.Max(0, swiftscaledMs);
        MedicatedMs = Math.Max(0, medicatedMs);
        RaidRemainingMs = Math.Max(0, raidRemainingMs);
        RaidExpectedInMs = Math.Max(0, raidExpectedInMs);
        ViceNextChargeMs = Math.Max(0, viceNextChargeMs);
        SerpentsIreCdMs = Math.Max(0, serpentsIreCdMs);
        ReadyToReawakenMs = Math.Max(0, readyToReawakenMs);
        ReawakenedMs = Math.Max(0, reawakenedMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        Level = level;
        RattlingCoilStacks = rattlingCoilStacks;
        SerpentOffering = serpentOffering;
        AnguineTribute = anguineTribute;
        ViceCharges = viceCharges;
        AoeHits = aoeHits;
        Flags = (byte)((withinMelee ? FlagWithinMelee : 0)
            | (meleeReach ? FlagMeleeReach : 0)
            | (withinRanged ? FlagWithinRanged : 0)
            | (hasBurstTarget ? FlagHasBurstTarget : 0)
            | (hasPartyOrTimelineBurst ? FlagHasPartyOrTimelineBurst : 0)
            | (timelineBurstHold ? FlagTimelineBurstHold : 0)
            | (hasPendingPoised ? FlagHasPendingPoised : 0)
            | (aoeDisabled ? FlagAoeDisabled : 0));
    }

    public int BaseGcdMs { get; }
    public int GcdRemainingMs { get; }
    public int HuntersInstinctMs { get; }
    public int SwiftscaledMs { get; }
    public int MedicatedMs { get; }
    public int RaidRemainingMs { get; }
    public int RaidExpectedInMs { get; }
    public int ViceNextChargeMs { get; }
    public int SerpentsIreCdMs { get; }
    public int ReadyToReawakenMs { get; }
    public int ReawakenedMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public byte Level { get; }
    public byte RattlingCoilStacks { get; }
    public byte SerpentOffering { get; }
    public byte AnguineTribute { get; }
    public byte ViceCharges { get; }
    public byte AoeHits { get; }
    public byte Flags { get; }

    public byte CoilCap => Level >= EnhancedRattleLevel ? RattlingCoilCap : BaseRattlingCoilCap;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool MeleeReach => (Flags & FlagMeleeReach) != 0;
    public bool WithinRanged => (Flags & FlagWithinRanged) != 0;
    public bool HasBurstTarget => (Flags & FlagHasBurstTarget) != 0;
    public bool HasPartyOrTimelineBurst => (Flags & FlagHasPartyOrTimelineBurst) != 0;
    public bool TimelineBurstHold => (Flags & FlagTimelineBurstHold) != 0;
    public bool HasPendingPoised => (Flags & FlagHasPendingPoised) != 0;
    public bool AoeDisabled => (Flags & FlagAoeDisabled) != 0;
}

/// <summary>
/// 第 2 层蝰蛇剑士栈上确定性直线微前瞻器（零堆分配纯静态方法）：
/// 基于归一化 <c>BaseGcdMs</c> 无量纲尺度推演 <c>Vicewinder</c> 充能溢出与 <c>Reawaken</c> 窗前排布、
/// 爆发/灵巧爆发药期间 <c>Uncoiled Fury</c>（+ 双续击）高威替代、非溢出常规期保留 <c>RattlingCoil</c> 应对远离，
/// 以及终战/停手 <c>&lt;= 6 * BaseGcdMs</c> 的精确资源倾泻。
/// </summary>
internal static class ViperMicroRollout
{
    /// <summary>从当前帧上下文构造栈上紧凑微前瞻状态。</summary>
    public static ViperMiniState FromContext(
        in ViperContext ctx,
        ActionStateSnapshot? viceState,
        long ireCdMs,
        in BurstWindowSnapshot burst,
        int aoeHits,
        bool hasPendingPoised)
    {
        var baseGcd = ComputeBaseGcdMs(ctx.GcdMs, ctx.SwiftscaledMs);
        return new ViperMiniState(
            baseGcdMs: (int)baseGcd,
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            huntersInstinctMs: ClampMs(ctx.HuntersInstinctMs),
            swiftscaledMs: ClampMs(ctx.SwiftscaledMs),
            medicatedMs: ClampMs(ctx.MedicatedMs),
            raidRemainingMs: ClampMs(burst.RemainingMs),
            raidExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            viceNextChargeMs: ClampMs(viceState?.NextChargeRemainingMs ?? 0L),
            serpentsIreCdMs: ClampMs(ireCdMs),
            readyToReawakenMs: ClampMs(ctx.ReadyToReawakenMs),
            reawakenedMs: ClampMs(ctx.ReawakenedMs),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            level: ctx.Level,
            rattlingCoilStacks: ctx.Gauge.RattlingCoilStacks,
            serpentOffering: ctx.Gauge.SerpentOffering,
            anguineTribute: ctx.Gauge.AnguineTribute,
            viceCharges: viceState?.CurrentCharges ?? 0,
            aoeHits: (byte)Math.Clamp(aoeHits, 0, byte.MaxValue),
            withinMelee: ctx.WithinMelee,
            meleeReach: ctx.MeleeReach,
            withinRanged: ctx.WithinRanged,
            hasBurstTarget: !ctx.Frame.BurstDisabled && !ctx.PackDying,
            hasPartyOrTimelineBurst: ctx.HasPartyOrTimelineBurst,
            timelineBurstHold: ctx.TimelineBurstHold,
            hasPendingPoised: hasPendingPoised,
            aoeDisabled: ctx.Frame.AoeDisabled);
    }

    /// <summary>归一化当前实际标准基础 GCD（避免上一发飞蛇之尾 3.5s 或灵牙 2.0s 失真窗口尺度）。</summary>
    public static long ComputeBaseGcdMs(long rawGcdMs, long swiftscaledMs)
    {
        if (swiftscaledMs > 0)
        {
            if (rawGcdMs is >= 1_880 and <= 2_150)
                return rawGcdMs;
            return (long)(NormalRecastMs * SwiftscaledHaste);
        }

        if (rawGcdMs is >= 2_250 and <= 2_520)
            return rawGcdMs;
        return NormalRecastMs;
    }

    /// <summary>推演单轮祖灵降临完整连段所需毫秒数（随当前 BaseGcdMs 缩放）。</summary>
    public static long EstimateReawakenWindowMs(in ViperMiniState state) =>
        state.Level >= OuroborosLevel
            ? (state.BaseGcdMs * 53L) / 10L
            : (state.BaseGcdMs * 41L) / 10L;

    /// <summary>计算强碎灵蛇/强碎灵蝰充能距离完全满溢（两层上限）的剩余毫秒数。</summary>
    public static long ComputeViceTimeToCapMs(in ViperMiniState state)
    {
        if (state.Level < VicewinderLevel)
            return long.MaxValue;
        if (state.ViceCharges >= 2)
            return 0L;
        if (state.ViceCharges == 1)
            return state.ViceNextChargeMs;

        return (long)state.ViceNextChargeMs + ViceRecastMs;
    }

    /// <summary>推演强碎灵蛇/强碎灵蝰是否将在即将开启的祖灵降临连段期间充能溢出。</summary>
    public static bool WillViceCapInReawaken(in ViperMiniState state)
    {
        if (state.Level < VicewinderLevel || state.ViceCharges == 0 || state.AoeDisabled)
            return false;

        var reawakenDur = EstimateReawakenWindowMs(in state);
        if (state.ReadyToReawakenMs > 0 && state.SerpentOffering >= ReawakenCost)
            reawakenDur *= 2L;

        return ComputeViceTimeToCapMs(in state) <= reawakenDur;
    }

    /// <summary>
    /// 推演在满足祖灵降临入窗条件时，是否应先打出强碎灵蛇+双盘蛇以防止祖灵期间充能溢出。
    /// </summary>
    public static bool ShouldUseViceBeforeReawaken(
        in ViperMiniState state,
        bool viceAvailable,
        bool isSerpentsIrePending,
        bool saveTrashBurst)
    {
        if (!viceAvailable
            || isSerpentsIrePending
            || !state.HasBurstTarget
            || state.AoeDisabled
            || state.SerpentOffering > SerpentOfferingCap - 10
            || state.RattlingCoilStacks >= state.CoilCap
            || (saveTrashBurst && state.ViceCharges < 2))
        {
            return false;
        }

        if (state.FightRemainingMs <= 6L * state.BaseGcdMs
            || state.DowntimeInMs <= 6L * state.BaseGcdMs
            || state.SerpentsIreCdMs <= 15_000
            || (state.ReadyToReawakenMs > 0 && state.ReadyToReawakenMs <= 6L * state.BaseGcdMs))
        {
            return false;
        }

        if (state.ViceCharges < 2)
            return false;

        var reawakenDur = EstimateReawakenWindowMs(in state);
        var comboDur = (state.BaseGcdMs * 34L) / 10L;
        if (state.RaidRemainingMs > 0)
            return state.RaidRemainingMs >= reawakenDur + comboDur;

        return true;
    }

    /// <summary>
    /// 当飞蛇之尾与强碎灵蛇同时可用时，推演是否优先释放强碎灵蛇+双盘蛇：
    /// 防止飞蛇之魂溢出时优先飞蛇之尾；其余在整段盘蛇可落入团辅/爆发药或即将满层时优先强碎灵蛇。
    /// </summary>
    public static bool ShouldPreferViceOverUncoiled(
        in ViperMiniState state,
        bool viceAvailable,
        bool isSerpentsIrePending,
        bool saveTrashBurst,
        bool comboNearFinish)
    {
        if (!viceAvailable || isSerpentsIrePending)
            return false;

        if (!state.AoeDisabled && (state.RattlingCoilStacks >= state.CoilCap || state.SerpentOffering > SerpentOfferingCap - 10))
            return false;

        if (saveTrashBurst && state.ViceCharges < 2)
            return false;

        var comboDur = (state.BaseGcdMs * 34L) / 10L;
        if (state.FightRemainingMs < comboDur || state.DowntimeInMs < comboDur)
            return false;

        if (state.HuntersInstinctMs == 0 || state.SwiftscaledMs == 0)
            return true;

        if (comboNearFinish)
            return false;

        if (ComputeViceTimeToCapMs(in state) <= 3L * state.BaseGcdMs)
            return true;

        if (state.RaidRemainingMs >= (state.BaseGcdMs * 22L) / 10L)
            return true;

        if (state.RaidRemainingMs == 0 && state.MedicatedMs >= comboDur)
            return true;

        return false;
    }

    /// <summary>
    /// 推演当前是否应在近战/常规循环中优先消耗飞蛇之尾（+ 双飞蛇追击）：
    /// 爆发/爆发药期间主动替换低威基础连击；非增伤且未临近溢出时保留至少 1 层应对拉远。
    /// </summary>
    public static bool ShouldSpendUncoiledFury(
        in ViperMiniState state,
        bool viceAvailable,
        bool ireReadySoon,
        bool comboNearFinish,
        bool ireReadyWithoutOvercap)
    {
        if (state.RattlingCoilStacks == 0 || state.HasPendingPoised)
            return false;

        var needHunters = state.Level >= HuntersStingLevel && state.HuntersInstinctMs == 0;
        var needSwift = state.Level >= SwiftskinsStingLevel && state.SwiftscaledMs == 0;
        if (state.MeleeReach && (needHunters || needSwift))
            return false;

        var minBuffMs = Math.Min(
            state.Level >= HuntersStingLevel ? state.HuntersInstinctMs : int.MaxValue,
            state.Level >= SwiftskinsStingLevel ? state.SwiftscaledMs : int.MaxValue);
        if (state.MeleeReach && comboNearFinish && minBuffMs <= 2L * state.BaseGcdMs)
            return false;

        var coilAtCap = state.RattlingCoilStacks >= state.CoilCap;
        var viceTimeToCap = ComputeViceTimeToCapMs(in state);
        if (coilAtCap && (viceAvailable || ireReadySoon || viceTimeToCap <= 4L * state.BaseGcdMs))
            return true;

        if (state.FightRemainingMs <= 6L * state.BaseGcdMs || state.DowntimeInMs <= ViperPolicy.DowntimeDumpMs)
            return true;

        if (state.RaidRemainingMs >= 1_400 && minBuffMs >= 2L * state.BaseGcdMs)
            return true;

        if (state.MedicatedMs > 0 && minBuffMs >= 2L * state.BaseGcdMs)
            return true;

        if (!state.HasPartyOrTimelineBurst
            && minBuffMs >= 10_000
            && !comboNearFinish
            && !ireReadyWithoutOvercap
            && (state.RattlingCoilStacks >= 2
                || state.ReawakenedMs > 0
                || state.ReadyToReawakenMs > 0
                || state.SerpentsIreCdMs >= 100_000))
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// 推演当前是否允许消耗强碎灵蛇/强碎灵蝰开启双刃连段（兼顾防充能溢出、爆发药/团辅与终战倾泻）。
    /// </summary>
    public static bool ShouldUseViceCombo(
        in ViperMiniState state,
        bool saveTrashBurst,
        bool comboNearFinish)
    {
        var viceTimeToCap = ComputeViceTimeToCapMs(in state);
        var viceNearCap = viceTimeToCap <= 3L * state.BaseGcdMs;
        var needHunters = state.Level >= HuntersStingLevel && state.HuntersInstinctMs == 0;
        var needSwift = state.Level >= SwiftskinsStingLevel && state.SwiftscaledMs == 0;
        var needBuffs = needHunters || needSwift;

        if (saveTrashBurst && !viceNearCap)
            return false;

        if (!state.AoeDisabled && state.RattlingCoilStacks >= state.CoilCap)
            return false;

        if (!state.AoeDisabled && state.SerpentOffering > SerpentOfferingCap - 10)
            return false;

        if (comboNearFinish && !needBuffs)
            return false;

        if (needBuffs || viceNearCap)
            return true;

        if (state.FightRemainingMs <= 6L * state.BaseGcdMs && state.FightRemainingMs >= 2L * state.BaseGcdMs)
            return true;

        if (!state.HasPartyOrTimelineBurst)
            return true;

        if (state.RaidRemainingMs >= (state.BaseGcdMs * 22L) / 10L)
            return true;

        if (state.MedicatedMs >= (state.BaseGcdMs * 34L) / 10L && state.RaidExpectedInMs > 30_000)
            return true;

        return false;
    }

    private static int ClampMs(long ms) =>
        ms <= 0L ? 0 : ms >= int.MaxValue ? int.MaxValue : (int)ms;
}
