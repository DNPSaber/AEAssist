using System.Runtime.InteropServices;
using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Warrior;
using static AEAssist4.Jobs.Warrior.WarriorActions;
using static AEAssist4.Jobs.Warrior.WarriorJobFacts;

namespace AEAssist.ACR.WarriorAI;

/// <summary>
/// 战士微前瞻紧凑值快照（栈上值类型，总尺寸 60 字节不超过 64 字节且零堆分配）。
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct WarriorMiniState
{
    private const ushort FlagInOwnBurst = 1 << 0;
    private const ushort FlagWithinMelee = 1 << 1;
    private const ushort FlagWithinCombatReach = 1 << 2;
    private const ushort FlagWithinRanged = 1 << 3;
    private const ushort FlagHasBerserk = 1 << 4;
    private const ushort FlagHasChaos = 1 << 5;
    private const ushort FlagHasRendReady = 1 << 6;
    private const ushort FlagHasRuinationReady = 1 << 7;
    private const ushort FlagHasWrathReady = 1 << 8;
    private const ushort FlagBurstAllowed = 1 << 9;
    private const ushort FlagHoldNonExpiringRend = 1 << 10;
    private const ushort FlagExpectedSoon = 1 << 11;
    private const ushort FlagIsMoving = 1 << 12;
    private const ushort FlagHasTarget = 1 << 13;
    private const ushort FlagRefreshTempest = 1 << 14;
    private const ushort FlagBurstTransitionPending = 1 << 15;

    /// <summary>构造战士微前瞻紧凑值快照。</summary>
    public WarriorMiniState(
        int gcdMs,
        int gcdRemainingMs,
        int tempestRemainingMs,
        int releaseRemainingMs,
        int burstCdMs,
        int infuriateNextChargeMs,
        int onslaughtNextChargeMs,
        int raidBurstRemainingMs,
        int raidBurstExpectedInMs,
        int fightRemainingMs,
        int downtimeInMs,
        int chaosRemainingMs,
        byte level,
        byte beast,
        byte releaseStacks,
        byte infuriateCharges,
        byte infuriateMaxCharges,
        byte onslaughtCharges,
        byte onslaughtMaxCharges,
        byte nextComboBeastGain,
        byte hits,
        byte comboStep,
        bool inOwnBurst,
        bool withinMelee,
        bool withinCombatReach,
        bool withinRanged,
        bool hasBerserk,
        bool hasChaos,
        bool hasRendReady,
        bool hasRuinationReady,
        bool hasWrathReady,
        bool burstAllowed,
        bool holdNonExpiringRend,
        bool expectedSoon,
        bool isMoving,
        bool hasTarget,
        bool refreshTempest,
        bool burstTransitionPending)
    {
        GcdMs = Math.Max(1_000, gcdMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        TempestRemainingMs = Math.Max(0, tempestRemainingMs);
        ReleaseRemainingMs = Math.Max(0, releaseRemainingMs);
        BurstCdMs = Math.Max(0, burstCdMs);
        InfuriateNextChargeMs = Math.Max(0, infuriateNextChargeMs);
        OnslaughtNextChargeMs = Math.Max(0, onslaughtNextChargeMs);
        RaidBurstRemainingMs = Math.Max(0, raidBurstRemainingMs);
        RaidBurstExpectedInMs = Math.Max(0, raidBurstExpectedInMs);
        FightRemainingMs = Math.Max(0, fightRemainingMs);
        DowntimeInMs = Math.Max(0, downtimeInMs);
        ChaosRemainingMs = Math.Max(0, chaosRemainingMs);
        Flags = (ushort)((inOwnBurst ? FlagInOwnBurst : 0)
            | (withinMelee ? FlagWithinMelee : 0)
            | (withinCombatReach ? FlagWithinCombatReach : 0)
            | (withinRanged ? FlagWithinRanged : 0)
            | (hasBerserk ? FlagHasBerserk : 0)
            | (hasChaos ? FlagHasChaos : 0)
            | (hasRendReady ? FlagHasRendReady : 0)
            | (hasRuinationReady ? FlagHasRuinationReady : 0)
            | (hasWrathReady ? FlagHasWrathReady : 0)
            | (burstAllowed ? FlagBurstAllowed : 0)
            | (holdNonExpiringRend ? FlagHoldNonExpiringRend : 0)
            | (expectedSoon ? FlagExpectedSoon : 0)
            | (isMoving ? FlagIsMoving : 0)
            | (hasTarget ? FlagHasTarget : 0)
            | (refreshTempest ? FlagRefreshTempest : 0)
            | (burstTransitionPending ? FlagBurstTransitionPending : 0));
        Level = level;
        Beast = beast;
        ReleaseStacks = releaseStacks;
        InfuriateCharges = infuriateCharges;
        InfuriateMaxCharges = infuriateMaxCharges;
        OnslaughtCharges = onslaughtCharges;
        OnslaughtMaxCharges = onslaughtMaxCharges;
        NextComboBeastGain = nextComboBeastGain;
        Hits = hits;
        ComboStep = comboStep;
    }

    public int GcdMs { get; }
    public int GcdRemainingMs { get; }
    public int TempestRemainingMs { get; }
    public int ReleaseRemainingMs { get; }
    public int BurstCdMs { get; }
    public int InfuriateNextChargeMs { get; }
    public int OnslaughtNextChargeMs { get; }
    public int RaidBurstRemainingMs { get; }
    public int RaidBurstExpectedInMs { get; }
    public int FightRemainingMs { get; }
    public int DowntimeInMs { get; }
    public int ChaosRemainingMs { get; }
    public ushort Flags { get; }
    public byte Level { get; }
    public byte Beast { get; }
    public byte ReleaseStacks { get; }
    public byte InfuriateCharges { get; }
    public byte InfuriateMaxCharges { get; }
    public byte OnslaughtCharges { get; }
    public byte OnslaughtMaxCharges { get; }
    public byte NextComboBeastGain { get; }
    public byte Hits { get; }
    public byte ComboStep { get; }

    public bool InOwnBurst => (Flags & FlagInOwnBurst) != 0;
    public bool WithinMelee => (Flags & FlagWithinMelee) != 0;
    public bool WithinCombatReach => (Flags & FlagWithinCombatReach) != 0;
    public bool WithinRanged => (Flags & FlagWithinRanged) != 0;
    public bool HasBerserk => (Flags & FlagHasBerserk) != 0;
    public bool HasChaos => (Flags & FlagHasChaos) != 0;
    public bool HasRendReady => (Flags & FlagHasRendReady) != 0;
    public bool HasRuinationReady => (Flags & FlagHasRuinationReady) != 0;
    public bool HasWrathReady => (Flags & FlagHasWrathReady) != 0;
    public bool BurstAllowed => (Flags & FlagBurstAllowed) != 0;
    public bool HoldNonExpiringRend => (Flags & FlagHoldNonExpiringRend) != 0;
    public bool ExpectedSoon => (Flags & FlagExpectedSoon) != 0;
    public bool IsMoving => (Flags & FlagIsMoving) != 0;
    public bool HasTarget => (Flags & FlagHasTarget) != 0;
    public bool RefreshTempest => (Flags & FlagRefreshTempest) != 0;
    public bool BurstTransitionPending => (Flags & FlagBurstTransitionPending) != 0;
}

/// <summary>
/// 战士第 2 层栈上确定性直线微前瞻器（K &lt;= 6 步推演，零堆分配纯静态方法）：
/// 推演战嚎与猛攻充能防溢出、原初的解放窗内蛮荒崩裂/原初的怒震与狂魂对齐次序、
/// 战场风暴脱离近战续期裕度，以及终战/停手 &lt;= 6 GCD 精确倾泻。
/// </summary>
internal static class WarriorMicroRollout
{
    private const long InfuriateRechargeMs = 60_000;
    private const long OnslaughtRechargeMs = 30_000;
    private const long DefaultGcdMs = 2_500;
    private const long ProcMarginMs = WarriorPolicy.ProcMarginMs;

    /// <summary>从战士 GCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static WarriorMiniState FromGcdContext(in WarriorGcdContext ctx)
    {
        var frame = ctx.Frame;
        var infuriateState = FrameQuery.Action(frame, Infuriate.Key);
        var onslaughtState = FrameQuery.Action(frame, Onslaught.Key);
        var burstState = FrameQuery.Action(frame, Burst.Key);
        var burst = ctx.BurstClock;
        var nextCombo = ctx.Combo;
        var comboGain = nextCombo is { } c ? (byte)Math.Clamp(WarriorActionTable.ComboBeastGain(c, ctx.Level), 0, 255) : (byte)0;

        return new WarriorMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(ctx.GcdLeadMs),
            tempestRemainingMs: ClampMs(ctx.TempestRemainingMs),
            releaseRemainingMs: ClampMs(ctx.ReleaseRemainingMs ?? 0L),
            burstCdMs: ClampMs(burstState?.CooldownRemainingMs ?? long.MaxValue),
            infuriateNextChargeMs: ClampMs(infuriateState?.NextChargeRemainingMs ?? 0L),
            onslaughtNextChargeMs: ClampMs(onslaughtState?.NextChargeRemainingMs ?? 0L),
            raidBurstRemainingMs: ClampMs(burst.RemainingMs),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            chaosRemainingMs: ClampMs(ctx.ChaosRemainingMs),
            level: ctx.Level,
            beast: ctx.Beast ?? 0,
            releaseStacks: (byte)Math.Clamp(ctx.ReleaseStacks, 0, 255),
            infuriateCharges: infuriateState?.CurrentCharges ?? 0,
            infuriateMaxCharges: infuriateState?.MaximumCharges ?? 1,
            onslaughtCharges: onslaughtState?.CurrentCharges ?? 0,
            onslaughtMaxCharges: onslaughtState?.MaximumCharges ?? 1,
            nextComboBeastGain: comboGain,
            hits: (byte)Math.Clamp(ctx.Hits, 0, 255),
            comboStep: ReadComboStep(frame),
            inOwnBurst: ctx.InOwnBurst,
            withinMelee: ctx.WithinMeleeRange,
            withinCombatReach: ctx.WithinCombatReach,
            withinRanged: ctx.WithinRangedReach,
            hasBerserk: WarriorPolicy.HasStatus(frame, BerserkStatus),
            hasChaos: WarriorPolicy.HasStatus(frame, NascentChaosStatus),
            hasRendReady: ctx.RendReady,
            hasRuinationReady: ctx.RuinationReady,
            hasWrathReady: WarriorPolicy.HasStatus(frame, WrathReadyStatus),
            burstAllowed: !frame.BurstDisabled && !ctx.HoldBurstForDyingTrash,
            holdNonExpiringRend: ctx.HoldNonExpiringRend,
            expectedSoon: ctx.ExpectedSoon,
            isMoving: frame.Player.IsMoving == true,
            hasTarget: ctx.HasTarget,
            refreshTempest: ctx.RefreshTempest,
            burstTransitionPending: ctx.BurstTransitionPending);
    }

    /// <summary>从战士 oGCD 上下文构造栈上紧凑推演状态（零堆分配）。</summary>
    public static WarriorMiniState FromOgcdContext(in WarriorOgcdContext ctx)
    {
        var frame = ctx.Frame;
        var infuriateState = FrameQuery.Action(frame, Infuriate.Key);
        var onslaughtState = FrameQuery.Action(frame, Onslaught.Key);
        var burstState = FrameQuery.Action(frame, Burst.Key);
        var hasRelease = StatusQuery.TryGetActive(frame, frame.Player.ObjectId, ReleaseStatus, out var rawReleaseStacks, out var releaseRemainingMs);
        var releaseStacks = hasRelease ? (byte)Math.Clamp(rawReleaseStacks, 0, 255) : (byte)0;
        var burst = ctx.BurstClock;

        return new WarriorMiniState(
            gcdMs: ClampPositiveMs(ctx.GcdMs, (int)DefaultGcdMs),
            gcdRemainingMs: ClampMs(frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            tempestRemainingMs: ClampMs(WarriorPolicy.Remaining(frame, TempestStatus)),
            releaseRemainingMs: ClampMs(hasRelease && releaseRemainingMs != long.MaxValue ? releaseRemainingMs : 0L),
            burstCdMs: ClampMs(burstState?.CooldownRemainingMs ?? long.MaxValue),
            infuriateNextChargeMs: ClampMs(infuriateState?.NextChargeRemainingMs ?? 0L),
            onslaughtNextChargeMs: ClampMs(onslaughtState?.NextChargeRemainingMs ?? 0L),
            raidBurstRemainingMs: ClampMs(burst.RemainingMs),
            raidBurstExpectedInMs: ClampMs(burst.ExpectedInMs ?? long.MaxValue),
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            downtimeInMs: ClampMs(ctx.DowntimeInMs),
            chaosRemainingMs: ClampMs(WarriorPolicy.Remaining(frame, NascentChaosStatus)),
            level: ctx.Level,
            beast: ctx.Beast ?? 0,
            releaseStacks: releaseStacks,
            infuriateCharges: infuriateState?.CurrentCharges ?? 0,
            infuriateMaxCharges: infuriateState?.MaximumCharges ?? 1,
            onslaughtCharges: onslaughtState?.CurrentCharges ?? 0,
            onslaughtMaxCharges: onslaughtState?.MaximumCharges ?? 1,
            nextComboBeastGain: 0,
            hits: (byte)Math.Clamp(ctx.Hits, 0, 255),
            comboStep: ReadComboStep(frame),
            inOwnBurst: ctx.InOwnBurst,
            withinMelee: ctx.WithinMeleeRange,
            withinCombatReach: ctx.WithinCombatReach,
            withinRanged: ctx.WithinRangedReach,
            hasBerserk: WarriorPolicy.HasStatus(frame, BerserkStatus),
            hasChaos: WarriorPolicy.HasStatus(frame, NascentChaosStatus),
            hasRendReady: WarriorPolicy.HasStatus(frame, RendReadyStatus),
            hasRuinationReady: WarriorPolicy.HasStatus(frame, RuinationReadyStatus),
            hasWrathReady: WarriorPolicy.HasStatus(frame, WrathReadyStatus),
            burstAllowed: !frame.BurstDisabled && !ctx.HoldBurstForDyingTrash,
            holdNonExpiringRend: false,
            expectedSoon: ctx.ExpectedSoon,
            isMoving: frame.Player.IsMoving == true,
            hasTarget: ctx.HasTarget,
            refreshTempest: false,
            burstTransitionPending: false);
    }

    /// <summary>计算战嚎充能满溢前的剩余毫秒数。</summary>
    public static long ComputeInfuriateTimeToCapMs(in WarriorMiniState state)
    {
        if (state.InfuriateMaxCharges <= 1)
            return state.InfuriateCharges >= 1 ? 0L : state.InfuriateNextChargeMs;

        if (state.InfuriateCharges >= state.InfuriateMaxCharges)
            return 0L;

        var missing = state.InfuriateMaxCharges - 1 - state.InfuriateCharges;
        return state.InfuriateNextChargeMs + missing * InfuriateRechargeMs;
    }

    /// <summary>计算猛攻充能满溢前的剩余毫秒数。</summary>
    public static long ComputeOnslaughtTimeToCapMs(in WarriorMiniState state)
    {
        if (state.OnslaughtMaxCharges <= 1)
            return state.OnslaughtCharges >= 1 ? 0L : state.OnslaughtNextChargeMs;

        if (state.OnslaughtCharges >= state.OnslaughtMaxCharges)
            return 0L;

        var missing = state.OnslaughtMaxCharges - 1 - state.OnslaughtCharges;
        return state.OnslaughtNextChargeMs + missing * OnslaughtRechargeMs;
    }

    /// <summary>判断战嚎是否已处于充能满溢或进入防溢出窗口（扣除原初的解放减 CD）。</summary>
    public static bool IsInfuriateNearCap(in WarriorMiniState state) =>
        state.InfuriateMaxCharges > 1
        && ComputeInfuriateTimeToCapMs(in state) <= WarriorPolicy.InfuriateCapHorizon(state.Level, state.GcdMs);

    /// <summary>判断在残余 <= 6 GCD 的终战收尾窗内是否已无后续团辅可等，应立即倾泻资源。</summary>
    public static bool ShouldDumpBeforeFightEnd(in WarriorMiniState state) =>
        state.FightRemainingMs <= 3L * state.GcdMs
        || (state.FightRemainingMs <= 6L * state.GcdMs && state.RaidBurstExpectedInMs >= state.FightRemainingMs);

    /// <summary>
    /// 推演团辅窗内当原初的解放余量足够完成剩余免费消费时，是否应抢先打出高威力蛮荒崩裂（720p）与尽毁（800p）
    /// 以防被战后移动/远离/团辅尾部截断；若战嚎已临近满层溢出则仍先泄狂魂让位战嚎。
    /// </summary>
    public static bool ShouldPrioritizeBurstPrimalOverSpenders(in WarriorMiniState state)
    {
        if (state.RaidBurstRemainingMs <= ProcMarginMs)
            return false;

        if (!state.HasRuinationReady && (!state.HasRendReady || state.HoldNonExpiringRend))
            return false;

        if (state.HasChaos && state.Beast >= BeastCost
            && (IsInfuriateNearCap(in state)
                || (state.Hits < 2 && state.InfuriateCharges >= 1 && state.InfuriateNextChargeMs > 55_000)))
            return false;

        if (state.ReleaseStacks == 0)
            return true;

        var primalGcds = state.HasRendReady && !state.HoldNonExpiringRend ? 2L : 1L;
        var requiredMs = (state.ReleaseStacks + primalGcds) * state.GcdMs + ProcMarginMs;
        return state.ReleaseRemainingMs > requiredMs;
    }

    /// <summary>判断当前携带原初的混沌时，战嚎是否已临近满层必须立即消耗混沌释放战嚎。</summary>
    public static bool ShouldSpendChaosForInfuriateCap(in WarriorMiniState state) =>
        state.HasChaos
        && state.Beast >= BeastCost
        && state.TempestRemainingMs > 0
        && IsInfuriateNearCap(in state);

    /// <summary>判断在团辅窗内或范围多目标/终战前猛攻满层时是否应优先交出 1 层防充能停转。</summary>
    public static bool ShouldWeaveOnslaughtCapGuardEarly(in WarriorMiniState state, bool holdBurstForDyingTrash)
    {
        if (!state.WithinCombatReach || state.TempestRemainingMs <= 0 || holdBurstForDyingTrash)
            return false;

        if (state.OnslaughtMaxCharges <= 1 || state.OnslaughtCharges < state.OnslaughtMaxCharges)
            return false;

        return state.RaidBurstRemainingMs > ProcMarginMs
            || (!state.ExpectedSoon && (state.Hits >= 2 || state.FightRemainingMs <= 3L * state.GcdMs));
    }

    internal static byte ReadComboStep(ICombatFrame frame)
    {
        if (frame.Player.Combo is not { RemainingMs: > 0, LastActionId: var lastId })
            return 0;

        if (lastId == HeavySwing.CanonicalId)
            return 1;
        if (lastId == Maim.CanonicalId)
            return 2;
        if (lastId == Overpower.CanonicalId)
            return 3;
        return 0;
    }

    private static int ClampMs(long value) =>
        value >= int.MaxValue ? int.MaxValue : (int)Math.Max(0L, value);

    private static int ClampPositiveMs(long value, int fallback) =>
        value > 0 && value < int.MaxValue ? (int)value : fallback;
}
