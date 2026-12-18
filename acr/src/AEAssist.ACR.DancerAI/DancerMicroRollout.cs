using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者栈上确定性微前瞻只读状态快照（值类型，48 字节 ≤ 64 字节，零堆分配）。</summary>
[StructLayout(LayoutKind.Sequential)]
internal readonly struct DancerMiniState
{
    private const byte FlagBurstDisabled = 1 << 0;
    private const byte FlagAoeDisabled = 1 << 1;
    private const byte FlagTimelineDanceHold = 1 << 2;
    private const byte FlagTimelineBurstHold = 1 << 3;
    private const byte FlagSaveDying = 1 << 4;
    private const byte FlagIsDancing = 1 << 5;
    private const byte FlagHasTarget = 1 << 6;
    private const byte FlagTargetInFinishRange = 1 << 7;

    private const byte FlagInBurst = 1 << 0;
    private const byte FlagHasTillana = 1 << 1;
    private const byte FlagHasStarfall = 1 << 2;
    private const byte FlagHasDawn = 1 << 3;
    private const byte FlagHasFourfold = 1 << 4;
    private const byte FlagDowntimeImminent = 1 << 5;
    private const byte FlagFightEnding = 1 << 6;

    public readonly int FightRemainingMs;
    public readonly int NextDowntimeInMs;
    public readonly int TechCdMs;
    public readonly int TechBuffLeftMs;
    public readonly int DevilmentLeftMs;
    public readonly int RaidBuffLeftMs;
    public readonly int StandardCdMs;
    public readonly int LastDanceLeftMs;
    public readonly int FinishingMoveLeftMs;
    public readonly int GcdRemainingMs;
    public readonly short GcdDurationMs;
    public readonly byte Level;
    public readonly byte Esprit;
    public readonly byte Feathers;
    public readonly byte SelfHits;
    private readonly byte _flags1;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public DancerMiniState(
        byte level,
        byte esprit,
        byte feathers,
        byte selfHits,
        short gcdDurationMs,
        int fightRemainingMs,
        int nextDowntimeInMs,
        int techCdMs,
        int techBuffLeftMs,
        int devilmentLeftMs,
        int raidBuffLeftMs,
        int standardCdMs,
        int lastDanceLeftMs,
        int finishingMoveLeftMs,
        int gcdRemainingMs,
        bool burstDisabled,
        bool aoeDisabled,
        bool timelineDanceHold,
        bool timelineBurstHold,
        bool saveDying,
        bool isDancing,
        bool hasTarget,
        bool targetInFinishRange,
        bool inBurst,
        bool hasTillana,
        bool hasStarfall,
        bool hasDawn,
        bool hasFourfold,
        bool downtimeImminent,
        bool fightEnding)
    {
        Level = level;
        Esprit = esprit;
        Feathers = feathers;
        SelfHits = selfHits;
        GcdDurationMs = gcdDurationMs;
        FightRemainingMs = fightRemainingMs;
        NextDowntimeInMs = nextDowntimeInMs;
        TechCdMs = Math.Max(0, techCdMs);
        TechBuffLeftMs = Math.Max(0, techBuffLeftMs);
        DevilmentLeftMs = Math.Max(0, devilmentLeftMs);
        RaidBuffLeftMs = Math.Max(0, raidBuffLeftMs);
        StandardCdMs = Math.Max(0, standardCdMs);
        LastDanceLeftMs = Math.Max(0, lastDanceLeftMs);
        FinishingMoveLeftMs = Math.Max(0, finishingMoveLeftMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        _flags1 = (byte)(
            (burstDisabled ? FlagBurstDisabled : 0)
            | (aoeDisabled ? FlagAoeDisabled : 0)
            | (timelineDanceHold ? FlagTimelineDanceHold : 0)
            | (timelineBurstHold ? FlagTimelineBurstHold : 0)
            | (saveDying ? FlagSaveDying : 0)
            | (isDancing ? FlagIsDancing : 0)
            | (hasTarget ? FlagHasTarget : 0)
            | (targetInFinishRange ? FlagTargetInFinishRange : 0));
        _flags2 = (byte)(
            (inBurst ? FlagInBurst : 0)
            | (hasTillana ? FlagHasTillana : 0)
            | (hasStarfall ? FlagHasStarfall : 0)
            | (hasDawn ? FlagHasDawn : 0)
            | (hasFourfold ? FlagHasFourfold : 0)
            | (downtimeImminent ? FlagDowntimeImminent : 0)
            | (fightEnding ? FlagFightEnding : 0));
    }

    public bool BurstDisabled => (_flags1 & FlagBurstDisabled) != 0;
    public bool AoeDisabled => (_flags1 & FlagAoeDisabled) != 0;
    public bool TimelineDanceHold => (_flags1 & FlagTimelineDanceHold) != 0;
    public bool TimelineBurstHold => (_flags1 & FlagTimelineBurstHold) != 0;
    public bool SaveDying => (_flags1 & FlagSaveDying) != 0;
    public bool IsDancing => (_flags1 & FlagIsDancing) != 0;
    public bool HasTarget => (_flags1 & FlagHasTarget) != 0;
    public bool TargetInFinishRange => (_flags1 & FlagTargetInFinishRange) != 0;
    public bool InBurst => (_flags2 & FlagInBurst) != 0;
    public bool HasTillana => (_flags2 & FlagHasTillana) != 0;
    public bool HasStarfall => (_flags2 & FlagHasStarfall) != 0;
    public bool HasDawn => (_flags2 & FlagHasDawn) != 0;
    public bool HasFourfold => (_flags2 & FlagHasFourfold) != 0;
    public bool DowntimeImminent => (_flags2 & FlagDowntimeImminent) != 0;
    public bool FightEnding => (_flags2 & FlagFightEnding) != 0;
}

/// <summary>舞者栈上零分配确定性微前瞻与爆发对齐/舞步截断推演工具。</summary>
internal static class DancerMicroRollout
{
    /// <summary>从 GCD 上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static DancerMiniState FromContext(in DancerGcdContext ctx)
    {
        var gcdDuration = (short)Math.Clamp(ctx.Frame.ExecutionWindow.GcdDurationMs ?? BaseGcdMs, 1500L, 2500L);
        var techBuffLeft = DancerPolicy.Remaining(ctx.Frame, TechnicalFinishStatus);
        var devilmentLeft = DancerPolicy.Remaining(ctx.Frame, DevilmentStatus);
        var raidBuffLeft = ctx.HasTarget ? ctx.Policy.GetAllyRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) : 0L;
        var stdCd = FrameQuery.Action(ctx.Frame, StandardStep.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms } ? ms : StandardStepRecastMs;

        return new DancerMiniState(
            level: ctx.Level,
            esprit: ctx.Gauge.Esprit,
            feathers: ctx.EffectiveFeathers,
            selfHits: (byte)Math.Clamp(ctx.SelfHits, 0, byte.MaxValue),
            gcdDurationMs: gcdDuration,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            techCdMs: ClampMs(ctx.TechCd),
            techBuffLeftMs: ClampMs(techBuffLeft),
            devilmentLeftMs: ClampMs(devilmentLeft),
            raidBuffLeftMs: ClampMs(raidBuffLeft),
            standardCdMs: ClampMs(stdCd),
            lastDanceLeftMs: ClampMs(ctx.LastDanceLeft),
            finishingMoveLeftMs: ClampMs(ctx.FinishingMoveLeft),
            gcdRemainingMs: ClampMs(ctx.NextGcdMs),
            burstDisabled: ctx.Frame.BurstDisabled,
            aoeDisabled: ctx.Frame.AoeDisabled,
            timelineDanceHold: ctx.TimelineDanceHold,
            timelineBurstHold: ctx.TimelineBurstHold,
            saveDying: ctx.SaveDying,
            isDancing: ctx.Gauge.IsDancing,
            hasTarget: ctx.HasTarget,
            targetInFinishRange: ctx.TargetInFinishRange,
            inBurst: ctx.InBurst,
            hasTillana: ctx.TillanaLeft > ctx.NextGcdMs,
            hasStarfall: ctx.StarfallLeft > ctx.NextGcdMs || ctx.IsDevilmentStarfallPending,
            hasDawn: ctx.DawnLeft > ctx.NextGcdMs,
            hasFourfold: DancerPolicy.Remaining(ctx.Frame, FourfoldFanDanceStatus) > ctx.NextGcdMs,
            downtimeImminent: ctx.DowntimeImminent,
            fightEnding: ctx.FightEnding);
    }

    /// <summary>从 oGCD 上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static DancerMiniState FromContext(in DancerOgcdContext ctx)
    {
        var gcdDuration = (short)Math.Clamp(ctx.Frame.ExecutionWindow.GcdDurationMs ?? BaseGcdMs, 1500L, 2500L);
        var devilmentLeft = DancerPolicy.Remaining(ctx.Frame, DevilmentStatus);
        var raidBuffLeft = ctx.HasTarget ? ctx.Policy.GetAllyRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) : 0L;
        var stdCd = FrameQuery.Action(ctx.Frame, StandardStep.Key) is { IsUnlocked: true, CooldownRemainingMs: { } ms } ? ms : StandardStepRecastMs;

        return new DancerMiniState(
            level: ctx.Level,
            esprit: ctx.Gauge.Esprit,
            feathers: ctx.EffectiveFeathers,
            selfHits: 1,
            gcdDurationMs: gcdDuration,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            techCdMs: ClampMs(ctx.TechCd),
            techBuffLeftMs: ClampMs(ctx.TechBuffLeft),
            devilmentLeftMs: ClampMs(devilmentLeft),
            raidBuffLeftMs: ClampMs(raidBuffLeft),
            standardCdMs: ClampMs(stdCd),
            lastDanceLeftMs: ClampMs(DancerPolicy.Remaining(ctx.Frame, LastDanceReadyStatus)),
            finishingMoveLeftMs: ClampMs(DancerPolicy.Remaining(ctx.Frame, FinishingMoveReadyStatus)),
            gcdRemainingMs: ClampMs(ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0L),
            burstDisabled: ctx.Frame.BurstDisabled,
            aoeDisabled: ctx.Frame.AoeDisabled,
            timelineDanceHold: ctx.TimelineDanceHold,
            timelineBurstHold: ctx.TimelineBurstHold,
            saveDying: ctx.SaveDying,
            isDancing: ctx.Gauge.IsDancing,
            hasTarget: ctx.HasTarget,
            targetInFinishRange: ctx.HasTarget && DancerPolicy.IsInFinishRange(ctx.Frame, in ctx.Target),
            inBurst: ctx.InBurst,
            hasTillana: DancerPolicy.Remaining(ctx.Frame, FlourishingFinishStatus) > 0,
            hasStarfall: DancerPolicy.Remaining(ctx.Frame, FlourishingStarfallStatus) > 0,
            hasDawn: DancerPolicy.DanceOfTheDawnRemaining(ctx.Frame) > 0,
            hasFourfold: ctx.FourfoldLeft > 0,
            downtimeImminent: ctx.DowntimeImminent,
            fightEnding: ctx.FightEnding);
    }

    /// <summary>计算当前距终战或最近不可选中停手的有效剩余战斗窗口（毫秒）。</summary>
    public static int EffectiveActiveWindowMs(in DancerMiniState state) =>
        Math.Min(state.FightRemainingMs, state.NextDowntimeInMs);

    /// <summary>计算扣除当前 GCD 剩余等待时间后的有效可操作窗口（毫秒）。</summary>
    public static int WindowAfterNextGcdMs(in DancerMiniState state)
    {
        var active = EffectiveActiveWindowMs(in state);
        return active == int.MaxValue ? int.MaxValue : Math.Max(0, active - state.GcdRemainingMs);
    }

    /// <summary>计算技巧舞步从起跳到四色结束命中目标所需的最小毫秒数（GCD + 4×1000ms）。</summary>
    public static int TechTimeToFinishMs(in DancerMiniState state) =>
        state.GcdDurationMs + (int)(TechnicalStepsRequired * StepGcdMs);

    /// <summary>计算标准舞步从起跳到双色结束命中目标所需的最小毫秒数（GCD + 2×1000ms）。</summary>
    public static int StandardTimeToFinishMs(in DancerMiniState state) =>
        state.GcdDurationMs + (int)(StandardStepsRequired * StepGcdMs);

    /// <summary>计算完整跳完标准舞步直至下一发常规战技就绪的总锁死时间（GCD + 2×1000ms + 1500ms）。</summary>
    public static int StandardTotalLockMs(in DancerMiniState state) =>
        StandardTimeToFinishMs(in state) + (int)FinishGcdMs;

    /// <summary>判断在终战/停手与时间轴约束下是否允许开启技巧舞步。</summary>
    public static bool CanStartTechnicalStep(in DancerMiniState state)
    {
        if (state.BurstDisabled || state.AoeDisabled || state.TimelineDanceHold || state.SaveDying || !state.TargetInFinishRange)
            return false;

        ref readonly var tune = ref DancerTuning.Active;
        if (state.FightRemainingMs <= (int)Math.Round(tune.TechMinRemainingMs))
            return false;
        if (state.NextDowntimeInMs != int.MaxValue && state.NextDowntimeInMs <= (int)Math.Round(tune.DowntimeDanceHoldMs))
            return false;

        return WindowAfterNextGcdMs(in state) > TechTimeToFinishMs(in state) + (int)FinishGcdMs;
    }

    /// <summary>判断在终战/停手（≤ 6×GCD）、技巧对齐与爆发尾窗约束下是否允许开启标准舞步。</summary>
    public static bool CanStartStandardStep(in DancerMiniState state, long comboRemainingMs)
    {
        if (state.AoeDisabled || !state.TargetInFinishRange || state.SaveDying || state.FinishingMoveLeftMs > state.GcdRemainingMs)
            return false;

        var windowAfter = WindowAfterNextGcdMs(in state);
        var stdLandMs = StandardTimeToFinishMs(in state);
        var stdTotalMs = StandardTotalLockMs(in state);
        ref readonly var tune = ref DancerTuning.Active;

        // 终战或停手前若双色结束来不及命中则直接止损放弃标准舞步。
        var safetyMs = (int)Math.Round(tune.StandardFinishSafetyMs);
        if (windowAfter != int.MaxValue && windowAfter <= stdLandMs + safetyMs)
            return false;

        // 不挤占即将就绪的技巧舞步：扣减当前 GCD 余量与完整标准舞步占用的总时间。
        var holdBufferMs = (int)Math.Round(tune.StandardHoldBeforeTechBufferMs);
        if (!state.BurstDisabled
            && !state.TimelineDanceHold
            && state.FightRemainingMs > (int)Math.Round(tune.TechMinRemainingMs)
            && state.TechCdMs <= state.GcdRemainingMs + stdTotalMs + holdBufferMs)
        {
            return false;
        }

        return true;
    }

    /// <summary>判断在当前战况下是否应为即将到来的技巧舞步保留爆发资源（百花/结束动作/落幕舞/扇舞·终）。</summary>
    public static bool ShouldHoldForImminentTech(in DancerMiniState state, int holdTechThresholdMs) =>
        !state.BurstDisabled
        && !state.AoeDisabled
        && !state.TimelineDanceHold
        && !state.SaveDying
        && state.FightRemainingMs > (int)Math.Round(DancerTuning.Active.TechMinRemainingMs)
        && (state.NextDowntimeInMs == int.MaxValue || state.NextDowntimeInMs > (int)Math.Round(DancerTuning.Active.DowntimeDanceHoldMs))
        && state.TechCdMs <= holdTechThresholdMs;

    /// <summary>判断队友团辅已先于自身技巧舞步开启时，是否应短暂等待技巧舞步+探戈合流后再泄放资源。</summary>
    public static bool ShouldWaitForTechInEarlyAllyBuff(in DancerMiniState state)
    {
        if (state.TechBuffLeftMs > state.GcdRemainingMs || state.DevilmentLeftMs > state.GcdRemainingMs || state.RaidBuffLeftMs <= state.GcdRemainingMs)
            return false;

        var maxWaitMs = (int)Math.Round(DancerTuning.Active.AllyBuffWaitTechMaxMs);
        if (!ShouldHoldForImminentTech(in state, maxWaitMs))
            return false;

        return state.RaidBuffLeftMs > state.GcdRemainingMs + state.TechCdMs + TechTimeToFinishMs(in state) + state.GcdDurationMs;
    }

    /// <summary>判断当前是否应释放落幕舞（融入团辅对齐与防过期保护）。</summary>
    public static bool ShouldSpendLastDance(in DancerMiniState state)
    {
        if (state.LastDanceLeftMs <= state.GcdRemainingMs)
            return false;

        if ((state.InBurst && !ShouldWaitForTechInEarlyAllyBuff(in state))
            || state.FightEnding
            || state.DowntimeImminent
            || state.BurstDisabled)
        {
            return true;
        }

        if (state.LastDanceLeftMs <= state.GcdRemainingMs + state.TechCdMs + TechTimeToFinishMs(in state) + state.GcdDurationMs)
            return true;

        var holdMs = (int)Math.Round(DancerTuning.Active.LastDanceTechHoldMs);
        return !ShouldHoldForImminentTech(in state, holdMs);
    }

    /// <summary>判断当前是否应释放结束动作（优先对齐技巧舞步+探戈，防止过期）。</summary>
    public static bool ShouldSpendFinishingMove(in DancerMiniState state)
    {
        if (state.FinishingMoveLeftMs <= state.GcdRemainingMs || !state.TargetInFinishRange || state.SaveDying)
            return false;

        if ((state.InBurst && !ShouldWaitForTechInEarlyAllyBuff(in state))
            || state.FightEnding
            || state.DowntimeImminent
            || state.BurstDisabled)
        {
            return true;
        }

        var holdMs = (int)Math.Round(DancerTuning.Active.FinishingMoveHoldTechMs);
        if (!ShouldHoldForImminentTech(in state, holdMs))
            return true;

        return state.FinishingMoveLeftMs <= state.GcdRemainingMs + state.TechCdMs + TechTimeToFinishMs(in state) + state.GcdDurationMs;
    }

    /// <summary>判断当前是否允许在提拉纳前先打一发剑舞泄放灵光（终战最后 1–2 个 GCD 优先直出高威收尾技）。</summary>
    public static bool CanSpendPreTillanaSaber(in DancerMiniState state)
    {
        if (!state.HasTillana || state.Esprit < EspritCost)
            return false;

        var windowAfter = WindowAfterNextGcdMs(in state);
        if (windowAfter != int.MaxValue && windowAfter <= state.GcdDurationMs + 500)
            return false;
        if (windowAfter != int.MaxValue && state.FinishingMoveLeftMs > state.GcdRemainingMs && windowAfter <= 2 * state.GcdDurationMs)
            return false;

        return true;
    }

    /// <summary>判断当前是否应高优先级释放剑舞（爆发期或终战/停手倾泻）。</summary>
    public static bool CanSpendBurstOrCapSaberDance(in DancerMiniState state)
    {
        if (state.Level < SaberDanceLevel || state.Esprit < EspritCost)
            return false;

        var effectiveInBurst = state.InBurst && !ShouldWaitForTechInEarlyAllyBuff(in state);
        var noMoreTechBeforeEnd = state.FightRemainingMs < int.MaxValue
            && state.FightRemainingMs <= 6 * state.GcdDurationMs
            && state.TechCdMs + TechTimeToFinishMs(in state) >= state.FightRemainingMs;

        return state.Esprit >= 90
            || effectiveInBurst
            || state.FightEnding
            || state.DowntimeImminent
            || noMoreTechBeforeEnd;
    }

    /// <summary>判断当前是否允许释放剑舞（防溢出、爆发对齐与终战无后续爆发时倾泻）。</summary>
    public static bool CanSpendSaberDance(in DancerMiniState state)
    {
        if (state.Level < SaberDanceLevel || state.Esprit < EspritCost)
            return false;

        if (CanSpendBurstOrCapSaberDance(in state))
            return true;

        var preTechHoldMs = (int)Math.Round(DancerTuning.Active.PreTechEspritHoldMs);
        var holdBeforeTech = preTechHoldMs > 0 && ShouldHoldForImminentTech(in state, preTechHoldMs);
        var threshold = holdBeforeTech
            ? (byte)90
            : (byte)Math.Clamp((int)Math.Round(DancerTuning.Active.EspritSpendOutsideBurst), 50, 100);

        return state.Esprit >= threshold
            || (state.BurstDisabled && state.Esprit >= 70);
    }

    /// <summary>判断当前是否允许消耗非溢出幻扇（爆发对齐与终战无后续爆发时倾泻）。</summary>
    public static bool CanSpendFeathers(in DancerMiniState state)
    {
        if (state.Feathers == 0)
            return false;

        var effectiveInBurst = state.InBurst && !ShouldWaitForTechInEarlyAllyBuff(in state);
        var noMoreTechBeforeEnd = state.FightRemainingMs < int.MaxValue
            && state.FightRemainingMs <= 6 * state.GcdDurationMs
            && state.TechCdMs + TechTimeToFinishMs(in state) >= state.FightRemainingMs;

        return effectiveInBurst
            || state.FightEnding
            || state.DowntimeImminent
            || noMoreTechBeforeEnd
            || state.BurstDisabled
            || state.AoeDisabled
            || state.Level < TechnicalStepLevel;
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
