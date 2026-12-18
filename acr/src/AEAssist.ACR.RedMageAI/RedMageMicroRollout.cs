using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.RedMage.RedMageActions;
using static AEAssist4.Jobs.RedMage.RedMageJobFacts;

namespace AEAssist.ACR.RedMageAI;

/// <summary>赤魔法师栈上确定性微前瞻只读状态快照（值类型，48 字节 ≤ 64 字节，零堆分配）。</summary>
internal readonly struct RedMageMiniState
{
    private const byte FlagCannotHardcast = 1 << 0;
    private const byte FlagMoving = 1 << 1;
    private const byte FlagHasDualcast = 1 << 2;
    private const byte FlagHasSwift = 1 << 3;
    private const byte FlagHasAccel = 1 << 4;
    private const byte FlagManaficationRange = 1 << 5;
    private const byte FlagInCombo = 1 << 6;
    private const byte FlagBurstDisabled = 1 << 7;

    private const byte FlagRepeatBurst = 1 << 0;
    private const byte FlagCanReachMelee = 1 << 1;
    private const byte FlagCanReachRanged = 1 << 2;
    private const byte FlagDowntimeImminent = 1 << 3;
    private const byte FlagFightEnding = 1 << 4;
    private const byte FlagHasReadyInstant = 1 << 5;

    public readonly int FightRemainingMs;
    public readonly int NextDowntimeInMs;
    public readonly int EmboldenCdMs;
    public readonly int EmboldenLeftMs;
    public readonly int RaidBuffLeftMs;
    public readonly int SwordplayLeftMs;
    public readonly int GcdRemainingMs;
    public readonly int ThirdBladeLeadMs;
    public readonly short GcdDurationMs;
    public readonly byte Level;
    public readonly byte WhiteMana;
    public readonly byte BlackMana;
    public readonly byte ManaStacks;
    public readonly byte Swordplay;
    public readonly byte EntryManaCost;
    private readonly byte _flags1;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public RedMageMiniState(
        byte level,
        byte whiteMana,
        byte blackMana,
        byte manaStacks,
        byte swordplay,
        byte entryManaCost,
        short gcdDurationMs,
        int fightRemainingMs,
        int nextDowntimeInMs,
        int emboldenCdMs,
        int emboldenLeftMs,
        int raidBuffLeftMs,
        int swordplayLeftMs,
        int gcdRemainingMs,
        int thirdBladeLeadMs,
        bool cannotHardcast,
        bool moving,
        bool hasDualcast,
        bool hasSwift,
        bool hasAccel,
        bool manaficationRange,
        bool inCombo,
        bool burstDisabled,
        bool repeatBurst,
        bool canReachMelee,
        bool canReachRanged,
        bool downtimeImminent,
        bool fightEnding,
        bool hasReadyInstant)
    {
        Level = level;
        WhiteMana = whiteMana;
        BlackMana = blackMana;
        ManaStacks = manaStacks;
        Swordplay = swordplay;
        EntryManaCost = entryManaCost;
        GcdDurationMs = gcdDurationMs;
        FightRemainingMs = fightRemainingMs;
        NextDowntimeInMs = nextDowntimeInMs;
        EmboldenCdMs = Math.Max(0, emboldenCdMs);
        EmboldenLeftMs = Math.Max(0, emboldenLeftMs);
        RaidBuffLeftMs = Math.Max(0, raidBuffLeftMs);
        SwordplayLeftMs = Math.Max(0, swordplayLeftMs);
        GcdRemainingMs = Math.Max(0, gcdRemainingMs);
        ThirdBladeLeadMs = Math.Max(0, thirdBladeLeadMs);
        _flags1 = (byte)(
            (cannotHardcast ? FlagCannotHardcast : 0)
            | (moving ? FlagMoving : 0)
            | (hasDualcast ? FlagHasDualcast : 0)
            | (hasSwift ? FlagHasSwift : 0)
            | (hasAccel ? FlagHasAccel : 0)
            | (manaficationRange ? FlagManaficationRange : 0)
            | (inCombo ? FlagInCombo : 0)
            | (burstDisabled ? FlagBurstDisabled : 0));
        _flags2 = (byte)(
            (repeatBurst ? FlagRepeatBurst : 0)
            | (canReachMelee ? FlagCanReachMelee : 0)
            | (canReachRanged ? FlagCanReachRanged : 0)
            | (downtimeImminent ? FlagDowntimeImminent : 0)
            | (fightEnding ? FlagFightEnding : 0)
            | (hasReadyInstant ? FlagHasReadyInstant : 0));
    }

    public bool CannotHardcast => (_flags1 & FlagCannotHardcast) != 0;
    public bool Moving => (_flags1 & FlagMoving) != 0;
    public bool HasDualcast => (_flags1 & FlagHasDualcast) != 0;
    public bool HasSwift => (_flags1 & FlagHasSwift) != 0;
    public bool HasAccel => (_flags1 & FlagHasAccel) != 0;
    public bool ManaficationRange => (_flags1 & FlagManaficationRange) != 0;
    public bool InCombo => (_flags1 & FlagInCombo) != 0;
    public bool BurstDisabled => (_flags1 & FlagBurstDisabled) != 0;
    public bool RepeatBurst => (_flags2 & FlagRepeatBurst) != 0;
    public bool CanReachMelee => (_flags2 & FlagCanReachMelee) != 0;
    public bool CanReachRanged => (_flags2 & FlagCanReachRanged) != 0;
    public bool DowntimeImminent => (_flags2 & FlagDowntimeImminent) != 0;
    public bool FightEnding => (_flags2 & FlagFightEnding) != 0;
    public bool HasReadyInstant => (_flags2 & FlagHasReadyInstant) != 0;
}

/// <summary>赤魔法师栈上零分配确定性微前瞻与魔元对齐/移动/收尾推演工具。</summary>
internal static class RedMageMicroRollout
{
    private const int NaturalComboTotalMs = 2 * EnchantedMeleeShortRecastMs + EnchantedRedoublementRecastMs + 3 * StandardRecastMs;
    private const int FinisherWhiteOrBlackAvgGain = 13;

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static RedMageMiniState FromContext(in RedMageContext ctx, bool hasReadyInstant = false)
    {
        var window = ctx.Frame.ExecutionWindow;
        var gcdDuration = (short)Math.Clamp(window.GcdDurationMs ?? StandardRecastMs, 1500L, 2500L);
        return new RedMageMiniState(
            level: ctx.Level,
            whiteMana: ctx.WhiteMana,
            blackMana: ctx.BlackMana,
            manaStacks: ctx.ManaStacks,
            swordplay: (byte)Math.Clamp(ctx.Swordplay, 0, byte.MaxValue),
            entryManaCost: RedMagePolicy.MeleeEntryManaCost(ctx.Level),
            gcdDurationMs: gcdDuration,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            emboldenCdMs: ClampMs(ctx.EmboldenCdMs),
            emboldenLeftMs: ClampMs(ctx.EmboldenLeftMs),
            raidBuffLeftMs: ClampMs(ctx.RaidBuffLeftMs),
            swordplayLeftMs: ClampMs(ctx.SwordplayLeftMs),
            gcdRemainingMs: ClampMs(window.GcdRemainingMs ?? 0L),
            thirdBladeLeadMs: ClampMs(RedMagePolicy.ThirdBladeWeaveLeadMs(ctx.Frame)),
            cannotHardcast: ctx.CannotHardcast,
            moving: ctx.Moving,
            hasDualcast: ctx.Dualcast,
            hasSwift: ctx.Swift,
            hasAccel: ctx.Accel,
            manaficationRange: ctx.ManaficationRange,
            inCombo: ctx.InCombo,
            burstDisabled: ctx.Frame.BurstDisabled,
            repeatBurst: ctx.GcdDoubleWindow,
            canReachMelee: true,
            canReachRanged: true,
            downtimeImminent: ctx.DowntimeImminent,
            fightEnding: ctx.FightEnding,
            hasReadyInstant: hasReadyInstant);
    }

    /// <summary>
    /// 推演当前自然魔元在进入双决断 2m 鼓励前是否允许提前打掉一轮魔法剑连击，
    /// 以消除满魔元溢出并在时间充裕时仍能凑齐 50/50 魔元对齐鼓励双连。
    /// </summary>
    public static bool CanSpendExtraMeleeBeforeBurst(in RedMageMiniState state)
    {
        if (state.Swordplay > 0 || state.BurstDisabled || state.FightEnding || state.DowntimeImminent)
            return false;

        var minMana = Math.Min(state.WhiteMana, state.BlackMana);
        var maxMana = Math.Max(state.WhiteMana, state.BlackMana);
        if (minMana < state.EntryManaCost)
            return false;

        ref readonly var tune = ref RedMageTuning.Active;
        var repeatHoldMax = (int)Math.Round(tune.RepeatMeleeHoldMaxCdMs);
        if (state.EmboldenCdMs > repeatHoldMax || state.EmboldenCdMs <= state.ThirdBladeLeadMs)
            return false;

        if (minMana >= ManaCap)
            return true;

        var moveBreakEnabled = tune.MoveInstantMode >= 1.5
            && state.CannotHardcast
            && !state.HasDualcast
            && !state.HasSwift
            && !state.HasAccel
            && !state.HasReadyInstant;
        if (moveBreakEnabled && state.EmboldenCdMs >= state.ThirdBladeLeadMs + NaturalComboTotalMs)
            return true;

        var rebuildMs = state.EmboldenCdMs - state.ThirdBladeLeadMs - NaturalComboTotalMs;
        if (rebuildMs < 0)
            return false;

        var gcdMs = Math.Max(1500, (int)state.GcdDurationMs);
        var rebuildGcds = rebuildMs / gcdMs;
        var avgPerColorGain = (rebuildGcds * 5) / 2;
        var postComboMin = minMana - state.EntryManaCost + FinisherWhiteOrBlackAvgGain + avgPerColorGain;
        var margin = (int)Math.Round(tune.RepeatRebuildMarginMana);
        if (postComboMin >= state.EntryManaCost + margin)
            return true;

        // 若继续等待将导致高魔元长时间溢出且距鼓励仍有回充时间，则在单边逼近上限时泄放。
        var waitGcds = (state.EmboldenCdMs - state.ThirdBladeLeadMs) / gcdMs;
        var projectedWaste = Math.Max(0, maxMana + waitGcds * 3 - ManaCap);
        return margin <= 20 && projectedWaste >= 15 && postComboMin >= state.EntryManaCost;
    }

    /// <summary>计算当前距终战或最近不可选中停手的有效剩余战斗窗口（毫秒）。</summary>
    public static int EffectiveActiveWindowMs(in RedMageContext ctx)
    {
        var fightMs = ClampMs(ctx.FightRemainingMs);
        var dtMs = ctx.NextDowntimeInMs > 0 ? ClampMs(ctx.NextDowntimeInMs) : int.MaxValue;
        return Math.Min(fightMs, dtMs);
    }

    /// <summary>判断在终战或停手前（≤ 6×GCD 以内最后阶段）读条是否来不及完成，需切瞬发魔续斩收尾。</summary>
    public static bool ShouldCutHardcastForReprise(in RedMageContext ctx, long castTimeMs = JoltCastMs)
    {
        if (ctx.IsPrecombatGcd || ctx.WhiteMana < RepriseManaCost || ctx.BlackMana < RepriseManaCost)
            return false;

        var windowMs = EffectiveActiveWindowMs(in ctx);
        if (windowMs == int.MaxValue)
            return false;

        var gcdDuration = Math.Clamp(ctx.Frame.ExecutionWindow.GcdDurationMs ?? StandardRecastMs, 1500L, 2500L);
        if (windowMs > 6L * gcdDuration)
            return false;

        var actualCastMs = FrameQuery.Action(ctx.Frame, JoltIII.Key)?.CastTimeMs ?? castTimeMs;
        return actualCastMs > 0 && windowMs < actualCastMs && ctx.CanUse(EnchantedReprise);
    }

    /// <summary>判断在移动且无无损瞬发时，是否允许破除爆发前攒层以换取高威瞬发魔法覆盖移动窗。</summary>
    public static bool ShouldReleaseMoveInstant(in RedMageContext ctx) =>
        RedMageTuning.Active.MoveInstantMode >= 0.5 && ctx.Moving;

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
