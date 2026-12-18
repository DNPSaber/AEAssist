using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;
using static AEAssist.ACR.PictomancerAI.PictomancerPolicy;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师栈上确定性微前瞻只读状态快照（值类型，40 字节 ≤ 64 字节，零堆分配）。</summary>
internal readonly struct PictomancerMiniState
{
    private const byte FlagHasPortrait = 1 << 0;
    private const byte FlagIsMadeen = 1 << 1;
    private const byte FlagHasSubtracting = 1 << 2;
    private const byte FlagHasInverted = 1 << 3;
    private const byte FlagCannotHardcast = 1 << 4;
    private const byte FlagHasSwift = 1 << 5;
    private const byte FlagInStarry = 1 << 6;
    private const byte FlagIsOpening = 1 << 7;

    private const byte FlagBurstDisabled = 1 << 0;
    private const byte FlagWaitForAllyStarry = 1 << 1;
    private const byte FlagAoe = 1 << 2;
    private const byte FlagCleave2 = 1 << 3;
    private const byte FlagOverwritesPortrait = 1 << 4;
    private const byte FlagHasWaitingOgcd = 1 << 5;
    private const byte FlagIsFinishingSubtractive = 1 << 6;
    private const byte FlagDowntimeImminent = 1 << 7;

    public readonly int FightRemainingMs;
    public readonly int NextDowntimeInMs;
    public readonly int StarryCdMs;
    public readonly int StarryLeftMs;
    public readonly int RaidBuffLeftMs;
    public readonly int NextCreatureChargeInMs;
    public readonly int HammerLeftMs;
    public readonly byte Level;
    public readonly byte Paint;
    public readonly byte CreatureCharges;
    public readonly byte CreatureMaxCharges;
    private readonly byte _flags1;
    private readonly byte _flags2;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public PictomancerMiniState(
        byte level,
        byte paint,
        byte creatureCharges,
        byte creatureMaxCharges,
        int nextCreatureChargeInMs,
        int fightRemainingMs,
        int nextDowntimeInMs,
        int starryCdMs,
        int starryLeftMs,
        int raidBuffLeftMs,
        int hammerLeftMs,
        bool hasPortrait,
        bool isMadeen,
        bool hasSubtracting,
        bool hasInverted,
        bool cannotHardcast,
        bool hasSwift,
        bool inStarry,
        bool isOpening,
        bool burstDisabled,
        bool waitForAllyStarry,
        bool aoe,
        bool cleave2,
        bool overwritesPortrait,
        bool hasWaitingOgcd,
        bool isFinishingSubtractive,
        bool downtimeImminent)
    {
        Level = level;
        Paint = paint;
        CreatureCharges = creatureCharges;
        CreatureMaxCharges = Math.Max((byte)1, creatureMaxCharges);
        NextCreatureChargeInMs = Math.Max(0, nextCreatureChargeInMs);
        FightRemainingMs = fightRemainingMs;
        NextDowntimeInMs = nextDowntimeInMs;
        StarryCdMs = Math.Max(0, starryCdMs);
        StarryLeftMs = Math.Max(0, starryLeftMs);
        RaidBuffLeftMs = Math.Max(0, raidBuffLeftMs);
        HammerLeftMs = Math.Max(0, hammerLeftMs);
        _flags1 = (byte)(
            (hasPortrait ? FlagHasPortrait : 0)
            | (isMadeen ? FlagIsMadeen : 0)
            | (hasSubtracting ? FlagHasSubtracting : 0)
            | (hasInverted ? FlagHasInverted : 0)
            | (cannotHardcast ? FlagCannotHardcast : 0)
            | (hasSwift ? FlagHasSwift : 0)
            | (inStarry ? FlagInStarry : 0)
            | (isOpening ? FlagIsOpening : 0));
        _flags2 = (byte)(
            (burstDisabled ? FlagBurstDisabled : 0)
            | (waitForAllyStarry ? FlagWaitForAllyStarry : 0)
            | (aoe ? FlagAoe : 0)
            | (cleave2 ? FlagCleave2 : 0)
            | (overwritesPortrait ? FlagOverwritesPortrait : 0)
            | (hasWaitingOgcd ? FlagHasWaitingOgcd : 0)
            | (isFinishingSubtractive ? FlagIsFinishingSubtractive : 0)
            | (downtimeImminent ? FlagDowntimeImminent : 0));
    }

    public bool HasPortrait => (_flags1 & FlagHasPortrait) != 0;
    public bool IsMadeen => (_flags1 & FlagIsMadeen) != 0;
    public bool HasSubtracting => (_flags1 & FlagHasSubtracting) != 0;
    public bool HasInverted => (_flags1 & FlagHasInverted) != 0;
    public bool CannotHardcast => (_flags1 & FlagCannotHardcast) != 0;
    public bool HasSwift => (_flags1 & FlagHasSwift) != 0;
    public bool InStarry => (_flags1 & FlagInStarry) != 0;
    public bool IsOpening => (_flags1 & FlagIsOpening) != 0;
    public bool BurstDisabled => (_flags2 & FlagBurstDisabled) != 0;
    public bool WaitForAllyStarry => (_flags2 & FlagWaitForAllyStarry) != 0;
    public bool Aoe => (_flags2 & FlagAoe) != 0;
    public bool Cleave2 => (_flags2 & FlagCleave2) != 0;
    public bool OverwritesPortrait => (_flags2 & FlagOverwritesPortrait) != 0;
    public bool HasWaitingOgcd => (_flags2 & FlagHasWaitingOgcd) != 0;
    public bool IsFinishingSubtractive => (_flags2 & FlagIsFinishingSubtractive) != 0;
    public bool DowntimeImminent => (_flags2 & FlagDowntimeImminent) != 0;
}

/// <summary>绘灵法师栈上零分配确定性微前瞻与资源/爆发排序推演工具。</summary>
internal static class PictomancerMicroRollout
{
    private const int CreatureChargeRecastMs = 40_000;
    private const int DowntimeCreatureCapWindowMs = 18_000;

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static PictomancerMiniState FromContext(
        in PictomancerContext ctx,
        ActionStateSnapshot? creatureAction = null,
        bool hasWaitingOgcd = false)
    {
        var action = creatureAction
            ?? (ctx.CreatureMuse is { } muse ? FrameQuery.Action(ctx.Frame, muse.Key) : null)
            ?? FrameQuery.Action(ctx.Frame, NextCreatureMuse(ctx.Gauge, ctx.Level).Key);

        var maxCharges = (byte)(action?.MaximumCharges ?? (ctx.Level >= MadeenLevel ? 3 : 2));
        var charges = (byte)Math.Clamp((int)(action?.CurrentCharges ?? 0), 0, (int)maxCharges);
        var nextInMs = ClampMs(action?.NextChargeRemainingMs ?? 0);

        return new PictomancerMiniState(
            level: ctx.Level,
            paint: ctx.Gauge.Paint,
            creatureCharges: charges,
            creatureMaxCharges: maxCharges,
            nextCreatureChargeInMs: nextInMs,
            fightRemainingMs: ClampMs(ctx.FightRemainingMs),
            nextDowntimeInMs: ClampMs(ctx.NextDowntimeInMs),
            starryCdMs: ClampMs(ctx.StarryCd),
            starryLeftMs: ClampMs(ctx.StarryLeft),
            raidBuffLeftMs: ClampMs(ctx.RaidBuffLeft),
            hammerLeftMs: ClampMs(ctx.HammerLeft),
            hasPortrait: ctx.HasPortrait,
            isMadeen: ctx.Portrait == Madeen,
            hasSubtracting: ctx.HasSubtracting,
            hasInverted: ctx.HasInverted,
            cannotHardcast: ctx.CannotHardcast,
            hasSwift: ctx.HasSwift,
            inStarry: ctx.StarryLeft > 0,
            isOpening: ctx.IsOpening,
            burstDisabled: ctx.Frame.BurstDisabled,
            waitForAllyStarry: ctx.WaitForAllyStarry,
            aoe: ctx.Aoe,
            cleave2: ctx.Cleave2,
            overwritesPortrait: ctx.OverwritesPortrait,
            hasWaitingOgcd: hasWaitingOgcd,
            isFinishingSubtractive: ctx.IsFinishingSubtractive,
            downtimeImminent: ctx.DowntimeImminent);
    }

    /// <summary>计算距离生物构想充能满层的剩余毫秒数（已满层返回 0）。</summary>
    public static int TimeToCreatureCapMs(in PictomancerMiniState state)
    {
        if (state.CreatureCharges >= state.CreatureMaxCharges)
            return 0;
        var remainingFullSteps = Math.Max(0, state.CreatureMaxCharges - 1 - state.CreatureCharges);
        return state.NextCreatureChargeInMs + remainingFullSteps * CreatureChargeRecastMs;
    }

    /// <summary>判断在当前剩余充能与星空冷却推演下是否应立即释放已绘生物构想。</summary>
    public static bool ShouldSpendCreatureMuse(in PictomancerMiniState state, bool isPomMuse)
    {
        ref readonly var tune = ref PictomancerTuning.Active;
        var fightEndMs = (long)Math.Round(tune.FightEndPaintCutoffMs);
        var reserveMs = (long)Math.Round(tune.CreatureReserveMs);
        var highBuffMinCdMs = (long)Math.Round(tune.HighBuffHoldStarryMinCdMs);

        if (state.InStarry || state.WaitForAllyStarry || state.FightRemainingMs <= fightEndMs)
            return true;
        if (state.IsOpening && isPomMuse)
            return true;
        if (state.BurstDisabled || state.StarryCdMs > reserveMs)
            return true;

        var timeToCap = TimeToCreatureCapMs(in state);
        if (timeToCap <= state.StarryCdMs + MotifRecastMs)
            return true;
        if (state.DowntimeImminent && timeToCap <= DowntimeCreatureCapWindowMs)
            return true;
        if (state.RaidBuffLeftMs > 0 && state.StarryCdMs > highBuffMinCdMs)
            return true;

        return false;
    }

    /// <summary>判断当前是否应释放蓄能肖像（含防止覆盖或阻塞满层生物构想的及时泄放）。</summary>
    public static bool ShouldReleasePortrait(in PictomancerMiniState state, bool canMuse, bool spendMuse)
    {
        ref readonly var tune = ref PictomancerTuning.Active;
        var portraitReserve = state.IsMadeen
            ? (long)Math.Round(tune.MadeenReserveMs)
            : (long)Math.Round(tune.PortraitReserveMs);
        var fightEndMs = (long)Math.Round(tune.FightEndPaintCutoffMs);
        var ogcdCapGuard = (long)Math.Round(tune.CreatureOgcdCapGuardMs);
        var highBuffMinCdMs = (long)Math.Round(tune.HighBuffHoldStarryMinCdMs);

        var creatureCapping = canMuse && TimeToCreatureCapMs(in state) <= ogcdCapGuard;
        if (state.OverwritesPortrait && (spendMuse || creatureCapping))
            return true;

        return state.InStarry
            || state.WaitForAllyStarry
            || state.FightRemainingMs <= fightEndMs
            || state.BurstDisabled
            || state.StarryCdMs > portraitReserve
            || (state.RaidBuffLeftMs > 0 && state.StarryCdMs > highBuffMinCdMs);
    }

    /// <summary>判断星空内是否应将高威瞬发彗星之黑提前至减色读条填充前打出（仅在急需开爆发药插槽或团辅临近结束时提前，保留常规移动兜底）。</summary>
    public static bool ShouldUseCometEarlyInStarry(in PictomancerContext ctx)
    {
        ref readonly var tune = ref PictomancerTuning.Active;
        var mode = tune.CometEarlyInStarryMode;
        if (mode < 0.5)
            return false;
        if (mode >= 1.5)
            return true;

        var potionReady = SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, PictomancerSettings.Potion, false)
            && !ctx.HoldDungeonBurst
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.NextDowntimeInMs);

        return potionReady
            || (ctx.RaidBuffLeft is > 0 and <= 5_000 && !ctx.IsFinishingSubtractive);
    }

    /// <summary>判断当前是否应为避免生物构想溢出而立即补绘动物彩绘（规避停机前无效长读条）。</summary>
    public static bool CanPaintCreatureCapSafely(in PictomancerContext ctx)
    {
        if (ctx.NextDowntimeInMs > 0 && ctx.NextDowntimeInMs <= MotifRecastMs + 500)
            return false;
        var capGuardMs = (long)Math.Round(PictomancerTuning.Active.CreatureCapGuardMs);
        return WillCap(ctx.Frame, NextCreatureMuse(ctx.Gauge, ctx.Level), capGuardMs);
    }

    private static int ClampMs(long value) =>
        value <= 0 ? 0 : value >= int.MaxValue ? int.MaxValue : (int)value;
}
