using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师第 2 层栈上确定性微前瞻只读状态快照（值类型，40 字节 ≤ 64 字节，零堆分配）。</summary>
internal readonly struct BlackMageMiniState
{
    private const byte FlagParadox = 1 << 0;
    private const byte FlagFirestarter = 1 << 1;
    private const byte FlagThunderhead = 1 << 2;
    private const byte FlagManafontReady = 1 << 3;
    private const byte FlagCannotHardcast = 1 << 4;
    private const byte FlagInstantReady = 1 << 5;
    private const byte FlagSuppressFinishers = 1 << 6;

    public readonly long WindowRemainingMs;
    public readonly uint Mp;
    public readonly int GcdMs;
    public readonly int FireIVCastMs;
    public readonly int FlareCastMs;
    public readonly int FlareStarCastMs;
    public readonly byte Level;
    public readonly byte UmbralHearts;
    public readonly byte AstralSoulStacks;
    public readonly byte AstralFireStacks;
    public readonly byte UmbralIceStacks;
    public readonly byte PolyglotStacks;
    private readonly byte _flags;

    /// <summary>构造栈上微前瞻只读状态。</summary>
    public BlackMageMiniState(
        byte level,
        uint mp,
        byte umbralHearts,
        byte astralSoulStacks,
        byte astralFireStacks,
        byte umbralIceStacks,
        bool hasParadox,
        bool hasFirestarter,
        bool hasThunderhead,
        byte polyglotStacks,
        bool manafontReady,
        int gcdMs,
        long windowRemainingMs,
        int fireIVCastMs,
        int flareCastMs,
        int flareStarCastMs,
        bool cannotHardcast = false,
        bool instantReady = false,
        bool suppressFinishers = false)
    {
        Level = level;
        Mp = mp;
        UmbralHearts = umbralHearts;
        AstralSoulStacks = astralSoulStacks;
        AstralFireStacks = astralFireStacks;
        UmbralIceStacks = umbralIceStacks;
        PolyglotStacks = polyglotStacks;
        GcdMs = Math.Clamp(gcdMs, 1_500, 3_000);
        WindowRemainingMs = windowRemainingMs;
        FireIVCastMs = Math.Max(0, fireIVCastMs);
        FlareCastMs = Math.Max(0, flareCastMs);
        FlareStarCastMs = Math.Max(0, flareStarCastMs);
        _flags = (byte)(
            (hasParadox ? FlagParadox : 0)
            | (hasFirestarter ? FlagFirestarter : 0)
            | (hasThunderhead ? FlagThunderhead : 0)
            | (manafontReady ? FlagManafontReady : 0)
            | (cannotHardcast ? FlagCannotHardcast : 0)
            | (instantReady ? FlagInstantReady : 0)
            | (suppressFinishers ? FlagSuppressFinishers : 0));
    }

    public bool HasParadox => (_flags & FlagParadox) != 0;
    public bool HasFirestarter => (_flags & FlagFirestarter) != 0;
    public bool HasThunderhead => (_flags & FlagThunderhead) != 0;
    public bool ManafontReady => (_flags & FlagManafontReady) != 0;
    public bool CannotHardcast => (_flags & FlagCannotHardcast) != 0;
    public bool InstantReady => (_flags & FlagInstantReady) != 0;
    public bool SuppressFinishers => (_flags & FlagSuppressFinishers) != 0;

    /// <summary>当前灵极心状态下下一发炽炎所需的魔力消耗。</summary>
    public uint NextFireIVCost => UmbralHearts > 0 ? FireIVMpCost : FireIVMpCost * 2;
}

/// <summary>黑魔法师第 2 层栈上零分配确定性微前瞻与无量纲 GCD 时间预算工具。</summary>
internal static class BlackMageMicroRollout
{
    private const int DefaultSpellCastMs = 2_000;
    private const int MaxRolloutSteps = 5;

    // 7.58 星极火 III 真实元素折算期望威力（去掉天语公共乘子）：火IV=540 (300*1.8)、核爆=432 (240*1.8)、耀星=900 (500*1.8)、悖论=540 (无属性 1.0)、绝望=630 (350*1.8)。
    private const int FireIVPotency = 540;
    private const int FlarePotency = 432;
    private const int FlareStarPotency = 900;
    private const int ParadoxPotency = 540;
    private const int DespairPotency = 630;

    private const uint FlareWithHeartsMpCost = 5_867;

    private static readonly PartyBurstOptions HighEndNullBossBurstOptions = new(
        ExpectedBuffStartMs: 9_000,
        AllowNullBossInHighEndDuty: true);

    /// <summary>在规则层补齐高难副本中时间轴生成目标（<c>IsBoss == null</c>）的团辅窗口识别。</summary>
    public static PartyBurstWindow ResolveEffectiveRaidBurst(in BlackMageContext ctx)
    {
        var raid = ctx.Raid;
        if (raid.RemainingMs > 0 || raid.ExpectedInMs is not null)
            return raid;
        if (!ctx.HasTarget || ctx.Target.IsBoss is not null || ctx.Frame.Encounter.IsHighEndDuty != true)
            return raid;
        return PartyBurstWindow.Read(
            ctx.Frame,
            ctx.Target,
            ctx.Timeline,
            ctx.NowMs,
            ctx.InOwnBurst,
            in HighEndNullBossBurstOptions,
            cachedRaidRemainingMs: 0);
    }

    /// <summary>判断目标是否为首领、木桩，或高难副本中未显式标注 <c>IsBoss</c> 的时间轴首领实体。</summary>
    public static bool IsBossOrHighEndTarget(in BlackMageContext ctx) =>
        ctx.HasTarget
        && (ctx.Target is ({ IsBoss: true } or { IsDummy: true })
            || (ctx.Target.IsBoss is null && ctx.Frame.Encounter.IsHighEndDuty == true && !ctx.IsDungeonTrash));

    /// <summary>从当前帧只读上下文采集栈上微前瞻状态（零堆分配）。</summary>
    public static BlackMageMiniState FromContext(in BlackMageContext ctx)
    {
        var gauge = ctx.Gauge;
        var windowRemaining = ctx.NextDowntimeInMs >= 0
            ? Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            : ctx.FightRemainingMs;
        var suppressFinishers = ctx.IsUntimedDungeonBossFinish
            || (ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);

        return new BlackMageMiniState(
            level: ctx.Level,
            mp: ctx.Mp ?? 0,
            umbralHearts: gauge.UmbralHearts,
            astralSoulStacks: (byte)Math.Clamp(gauge.AstralSoulStacks, 0, byte.MaxValue),
            astralFireStacks: gauge.AstralFireStacks,
            umbralIceStacks: gauge.UmbralIceStacks,
            hasParadox: ctx.Level >= ParadoxLevel && gauge.IsParadoxActive,
            hasFirestarter: ctx.Firestarter,
            hasThunderhead: ctx.Thunderhead,
            polyglotStacks: gauge.PolyglotStacks,
            manafontReady: ctx.Level >= ManafontLevel && ctx.Ready(Manafont),
            gcdMs: ctx.GcdMs,
            windowRemainingMs: windowRemaining,
            fireIVCastMs: ResolveBaseCastMs(ctx.Frame, FireIV, ctx.LeyLinesActive),
            flareCastMs: ResolveBaseCastMs(ctx.Frame, Flare, ctx.LeyLinesActive),
            flareStarCastMs: ResolveBaseCastMs(ctx.Frame, FlareStar, ctx.LeyLinesActive),
            cannotHardcast: ctx.CannotHardcast,
            instantReady: ctx.InstantReady,
            suppressFinishers: suppressFinishers);
    }

    private static int DefaultWindowSafetyMarginMs => (int)Math.Round(BlackMageTuning.Active.WindowSafetyMarginMs);

    /// <summary>按无量纲安全裕度判断指定读条耗时能否在停手或终战窗口前落定。</summary>
    public static bool CanFitCastBeforeWindowEnd(int castMs, long windowRemainingMs, int? safetyMarginMs = null)
    {
        var margin = safetyMarginMs ?? DefaultWindowSafetyMarginMs;
        if (windowRemainingMs == long.MaxValue)
            return true;
        if (windowRemainingMs <= 0)
            return false;
        return castMs <= 0 || castMs + margin <= windowRemainingMs;
    }

    /// <summary>判断在当前剩余窗口内是否足以咏唱指定基础读条耗时法术（瞬发就绪时恒为 true）。</summary>
    public static bool CanFitSpellInWindow(in BlackMageMiniState state, int baseCastMs) =>
        state.InstantReady || CanFitCastBeforeWindowEnd(baseCastMs, state.WindowRemainingMs);

    /// <summary>判断当前剩余窗口是否已不足以完成灵极冰回魔后转火输出，此时冰相优先打出瞬发悖论。</summary>
    public static bool ShouldPreferIceParadoxForWindowEnd(in BlackMageMiniState state, int blizzardIVCastMs) =>
        state.WindowRemainingMs != long.MaxValue
        && state.HasParadox
        && !CanFitCastBeforeWindowEnd(blizzardIVCastMs + state.GcdMs, state.WindowRemainingMs);

    /// <summary>判断在当前星极火尾窗下是否应以瞬发绝望收尾替代长读条炽炎。</summary>
    public static bool ShouldUseInstantFinisherForWindowEnd(in BlackMageMiniState state)
    {
        if (state.WindowRemainingMs == long.MaxValue)
            return false;

        ref readonly var tune = ref BlackMageTuning.Active;
        var firstCastMs = state.InstantReady ? 0 : state.FireIVCastMs;
        if (!CanFitCastBeforeWindowEnd(firstCastMs, state.WindowRemainingMs))
            return true;

        // 仅余约 1 个 GCD 窗口时（且无法打完炽炎->耀星收尾），瞬发绝望 (630) 严格高于单发炽炎 (540)。
        if (state.WindowRemainingMs <= state.GcdMs + (long)Math.Round(tune.InstantFinisherWindowSlackMs))
        {
            if (state.Level >= FlareStarLevel && state.AstralSoulStacks >= AstralSoulCap - 1)
            {
                var afterFireIv = state.WindowRemainingMs - Math.Max(state.GcdMs, firstCastMs);
                if (CanFitCastBeforeWindowEnd(state.FlareStarCastMs, afterFireIv))
                    return false;
            }

            return true;
        }

        return false;
    }

    /// <summary>
    /// 在 K ≤ 5 步无分配直线推演下比较「常规炽炎/悖论/绝望路线」与「核爆 (+3 星极魂) -> 耀星路线」，
    /// 仅当处于 Lv100 星极火、星极魂 3..5 层、可咏唱且核爆->耀星总期望威力与时间窗严格占优时返回 true。
    /// </summary>
    public static bool ShouldUseFlareToCompleteFlareStar(in BlackMageMiniState state)
    {
        if (state.Level < FlareStarLevel
            || state.AstralFireStacks <= 0
            || state.SuppressFinishers
            || state.AstralSoulStacks < 3
            || state.AstralSoulStacks >= AstralSoulCap
            || state.Mp < FlareMinMp)
        {
            return false;
        }

        if (state.CannotHardcast && !state.InstantReady)
            return false;

        var firstFlareCast = state.InstantReady ? 0 : state.FlareCastMs;
        if (!CanFitCastBeforeWindowEnd(firstFlareCast, state.WindowRemainingMs))
            return false;

        var timeAfterFlare = (long)Math.Max(state.GcdMs, firstFlareCast);
        if (!CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, timeAfterFlare)))
            return false;

        // 1. 推演路线 B：核爆 (+3 星极魂) -> 耀星，以及后续若仍余魔力时的收尾。
        SimulateFlareRoute(
            in state,
            firstFlareCast,
            out var potencyB,
            out var stepsB,
            out var timeB,
            out var firestarterB);

        // 2. 推演路线 A：常规炽炎 / 悖论 / 绝望路线。
        SimulateNormalRoute(
            in state,
            out var potencyA,
            out var stepsA,
            out var timeA,
            out var firestarterA);

        // 3. 在相同时间窗口内按循环均摊威力对齐较短分支的剩余 GCD，避免跨长度误判。
        var targetSteps = Math.Max(stepsA, stepsB);
        potencyA += PadRemainingGcds(in state, stepsA, targetSteps, timeA);
        potencyB += PadRemainingGcds(in state, stepsB, targetSteps, timeB);

        if (!state.HasFirestarter)
        {
            var fsBonus = (int)Math.Round(BlackMageTuning.Active.FirestarterTransitionBonus);
            if (firestarterA)
                potencyA += fsBonus;
            if (firestarterB)
                potencyB += fsBonus;
        }

        return potencyB > potencyA;
    }

    /// <summary>
    /// 在高伤团辅仅余不足一发炽炎读条时（扣除当前复唱排队余量，且当前无瞬发、后续仍能凑满耀星），优先瞬发悖论 (540) 抢入团辅。
    /// </summary>
    public static bool ShouldPreferParadoxForBuffExpiry(in BlackMageMiniState state, long raidBuffRemainingMs, long gcdRemainingMs = 0)
    {
        var effectiveRemainingMs = raidBuffRemainingMs - Math.Max(0L, gcdRemainingMs);
        if (state.Level < ParadoxLevel
            || state.AstralFireStacks <= 0
            || !state.HasParadox
            || state.Mp < ParadoxAfMpCost
            || state.AstralSoulStacks >= AstralSoulCap
            || state.InstantReady
            || effectiveRemainingMs is <= 0
            || effectiveRemainingMs >= state.FireIVCastMs + DefaultWindowSafetyMarginMs)
        {
            return false;
        }

        // 仅当打完悖论后仍可凭炽炎凑满 6 层星极魂（或已不足一发炽炎）时，才将悖论提前抢入即将结束的团辅；绝不为此牺牲炽炎/耀星。
        var remainingMp = state.Mp - ParadoxAfMpCost;
        var stacksNeeded = AstralSoulCap - state.AstralSoulStacks;
        return CanAffordFireIvStacks(remainingMp, state.UmbralHearts, stacksNeeded);
    }

    /// <summary>估算当前星极火阶段在时间窗内仍可打出的有效火相法术 GCD 数（用于黑魔纹防空放）。</summary>
    public static int EstimateUsefulFireGcdsRemaining(in BlackMageMiniState state)
    {
        if (state.AstralFireStacks <= 0)
            return 0;

        var mp = state.Mp;
        var uh = state.UmbralHearts;
        var soul = state.AstralSoulStacks;
        var paradox = state.HasParadox;
        long timeMs = 0;
        var count = 0;

        for (var step = 0; step < MaxRolloutSteps + 3; step++)
        {
            if (state.Level >= FlareStarLevel && soul >= AstralSoulCap)
            {
                if (!CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, timeMs)))
                    break;
                soul = 0;
                timeMs += Math.Max(state.GcdMs, state.FlareStarCastMs);
                count++;
                continue;
            }

            var f4Cost = uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
            if (state.Level >= FireIVLevel && mp >= f4Cost)
            {
                var castMs = step == 0 && state.InstantReady ? 0 : state.FireIVCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, RemainingWindow(state.WindowRemainingMs, timeMs)))
                    break;
                if (uh > 0)
                {
                    uh--;
                    mp -= FireIVMpCost;
                }
                else
                {
                    mp -= FireIVMpCost * 2;
                }

                if (state.Level >= FlareStarLevel)
                    soul = Math.Min(AstralSoulCap, (byte)(soul + 1));
                timeMs += Math.Max(state.GcdMs, castMs);
                count++;
                continue;
            }

            if (paradox && mp >= ParadoxAfMpCost)
            {
                paradox = false;
                mp -= ParadoxAfMpCost;
                timeMs += state.GcdMs;
                count++;
                continue;
            }

            if (state.Level >= DespairLevel && mp >= DespairMinMp)
            {
                mp = 0;
                timeMs += state.GcdMs;
                count++;
                continue;
            }

            break;
        }

        return count;
    }

    private static void SimulateNormalRoute(
        in BlackMageMiniState state,
        out int totalPotency,
        out int steps,
        out long elapsedMs,
        out bool gainedFirestarter)
    {
        var mp = state.Mp;
        var uh = state.UmbralHearts;
        var soul = state.AstralSoulStacks;
        var paradox = state.HasParadox;
        totalPotency = 0;
        steps = 0;
        elapsedMs = 0;
        gainedFirestarter = false;

        for (var i = 0; i < MaxRolloutSteps; i++)
        {
            var rem = RemainingWindow(state.WindowRemainingMs, elapsedMs);
            if (soul >= AstralSoulCap)
            {
                var castMs = i == 0 && state.InstantReady ? 0 : state.FlareStarCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, rem))
                    break;
                totalPotency += FlareStarPotency;
                soul = 0;
                elapsedMs += Math.Max(state.GcdMs, castMs);
                steps++;
                continue;
            }

            var f4Cost = uh > 0 ? FireIVMpCost : FireIVMpCost * 2;
            // 若后续步（i > 0）无法仅靠炽炎凑满 6 层星极魂，且再打一发炽炎会低于 800 MP（或已打不出炽炎），则在当前步转入核爆 -> 耀星。
            if (i > 0
                && soul >= 3
                && soul < AstralSoulCap
                && mp >= FlareMinMp
                && !CanAffordFireIvStacks(mp, uh, AstralSoulCap - soul)
                && (mp < f4Cost || (soul + 1 < AstralSoulCap && mp - f4Cost < FlareMinMp)))
            {
                var afterFlareRem = RemainingWindow(rem, Math.Max(state.GcdMs, state.FlareCastMs));
                if (CanFitCastBeforeWindowEnd(state.FlareCastMs, rem)
                    && CanFitCastBeforeWindowEnd(state.FlareStarCastMs, afterFlareRem))
                {
                    mp = uh > 0 ? (mp > FlareWithHeartsMpCost ? mp - FlareWithHeartsMpCost : 0u) : 0u;
                    uh = 0;
                    soul = (byte)Math.Min(AstralSoulCap, soul + 3);
                    totalPotency += FlarePotency;
                    elapsedMs += Math.Max(state.GcdMs, state.FlareCastMs);
                    steps++;
                    continue;
                }
            }

            if (paradox && mp >= ParadoxAfMpCost && ((soul == 0 && uh == 0 && mp <= 3_200) || mp < f4Cost))
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                totalPotency += ParadoxPotency;
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= f4Cost && soul < AstralSoulCap)
            {
                var castMs = i == 0 && state.InstantReady ? 0 : state.FireIVCastMs;
                if (!CanFitCastBeforeWindowEnd(castMs, rem))
                    break;
                if (uh > 0)
                {
                    uh--;
                    mp -= FireIVMpCost;
                }
                else
                {
                    mp -= FireIVMpCost * 2;
                }

                soul++;
                totalPotency += FireIVPotency;
                elapsedMs += Math.Max(state.GcdMs, castMs);
                steps++;
                continue;
            }

            if (paradox && mp >= ParadoxAfMpCost)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                totalPotency += ParadoxPotency;
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= DespairMinMp)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                totalPotency += DespairPotency;
                mp = 0;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            break;
        }
    }

    private static void SimulateFlareRoute(
        in BlackMageMiniState state,
        int firstFlareCastMs,
        out int totalPotency,
        out int steps,
        out long elapsedMs,
        out bool gainedFirestarter)
    {
        var mp = state.UmbralHearts > 0
            ? (state.Mp > FlareWithHeartsMpCost ? state.Mp - FlareWithHeartsMpCost : 0u)
            : 0u;
        var soul = (byte)Math.Min(AstralSoulCap, state.AstralSoulStacks + 3);
        var paradox = state.HasParadox;

        totalPotency = FlarePotency;
        elapsedMs = Math.Max(state.GcdMs, firstFlareCastMs);
        steps = 1;
        gainedFirestarter = false;

        if (soul >= AstralSoulCap
            && CanFitCastBeforeWindowEnd(state.FlareStarCastMs, RemainingWindow(state.WindowRemainingMs, elapsedMs)))
        {
            totalPotency += FlareStarPotency;
            soul = 0;
            elapsedMs += Math.Max(state.GcdMs, state.FlareStarCastMs);
            steps++;
        }

        for (var i = steps; i < MaxRolloutSteps; i++)
        {
            var rem = RemainingWindow(state.WindowRemainingMs, elapsedMs);
            if (paradox && mp >= ParadoxAfMpCost)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                totalPotency += ParadoxPotency;
                mp -= ParadoxAfMpCost;
                paradox = false;
                gainedFirestarter = true;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            if (mp >= DespairMinMp)
            {
                if (!CanFitCastBeforeWindowEnd(0, rem))
                    break;
                totalPotency += DespairPotency;
                mp = 0;
                elapsedMs += state.GcdMs;
                steps++;
                continue;
            }

            break;
        }
    }

    private static int PadRemainingGcds(in BlackMageMiniState state, int completedSteps, int targetSteps, long elapsedMs)
    {
        ref readonly var tune = ref BlackMageTuning.Active;
        var margin = (int)Math.Round(tune.WindowSafetyMarginMs);
        var baseline = (int)Math.Round(tune.CycleBaselinePotencyPerGcd);
        var bonus = 0;
        var time = elapsedMs;
        for (var s = completedSteps; s < targetSteps; s++)
        {
            if (state.WindowRemainingMs != long.MaxValue && time + margin > state.WindowRemainingMs)
                break;
            bonus += baseline;
            time += state.GcdMs;
        }

        return bonus;
    }

    private static bool CanAffordFireIvStacks(uint mp, byte umbralHearts, int stacksNeeded)
    {
        if (stacksNeeded <= 0)
            return true;

        var heartCasts = Math.Min(umbralHearts, stacksNeeded);
        var noHeartCasts = stacksNeeded - heartCasts;
        var requiredMp = (uint)(heartCasts * FireIVMpCost + noHeartCasts * FireIVMpCost * 2);
        return mp >= requiredMp;
    }

    private static long RemainingWindow(long totalWindowMs, long elapsedMs) =>
        totalWindowMs == long.MaxValue ? long.MaxValue : Math.Max(0L, totalWindowMs - elapsedMs);

    private static int ResolveBaseCastMs(ICombatFrame frame, ActionCatalogEntry action, bool leyLinesActive)
    {
        var raw = FrameQuery.Action(frame, action.Key)?.CastTimeMs;
        if (raw is > 0)
            return (int)raw;
        return leyLinesActive ? (int)(DefaultSpellCastMs * LeyLinesHasteMultiplier) : DefaultSpellCastMs;
    }
}
