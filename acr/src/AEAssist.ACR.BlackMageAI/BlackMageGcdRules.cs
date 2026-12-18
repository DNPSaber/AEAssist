using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist4.Jobs.BlackMage.BlackMageActions;
using static AEAssist4.Jobs.BlackMage.BlackMageJobFacts;

namespace AEAssist.ACR.BlackMageAI;

/// <summary>黑魔法师 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BlackMageGcdRules
{
    private const uint UnattributedFireIIISafeMp = 4_000;

    private static readonly PriorityRule<BlackMageContext>[] UrgentPolyglotAndThunderRules =
    [
        new("blm.gcd.endgame-rollout", EndgameRollout),
        new("blm.gcd.polyglot", Polyglot),
        new("blm.gcd.thunder", Thunder),
    ];

    private static readonly PriorityRule<BlackMageContext>[] AstralFireRules =
    [
        new("blm.gcd.aoe-fire", AoeAstralFire),
        new("blm.gcd.cleave-fire", CleaveFire),
        new("blm.gcd.single-fire", SingleFire),
    ];

    private static readonly PriorityRule<BlackMageContext>[] UmbralIceRules =
    [
        new("blm.gcd.aoe-ice", AoeUmbralIce),
        new("blm.gcd.single-ice", SingleIce),
    ];

    private static readonly PriorityRule<BlackMageContext>[] UnattributedRules =
    [
        new("blm.gcd.aoe-unattributed", AoeUnattributed),
        new("blm.gcd.unattributed", Unattributed),
    ];

    private static readonly PriorityRule<BlackMageContext>[] MovementFallbackRules =
    [
        new("blm.gcd.movement-polyglot", MovementPolyglot),
        new("blm.gcd.movement-paradox", MovementParadox),
        new("blm.gcd.movement-af-thunder", MovementAfThunder),
        new("blm.gcd.movement-firestarter", MovementFirestarter),
        new("blm.gcd.movement-thunder", MovementThunder),
        new("blm.gcd.movement-umbral-soul", MovementUmbralSoul),
        new("blm.gcd.movement-thunder-fallback", MovementThunderFallback),
        new("blm.gcd.movement-scathe", MovementScathe),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<BlackMageContext>[] Phases =
    [
        PriorityPhase<BlackMageContext>.Rule(
            "blm.gcd.umbral-soul-no-target",
            UmbralSoulNoTarget,
            guard: static (in BlackMageContext ctx) => !ctx.IsPrecombat && !ctx.HasTarget),
        PriorityPhase<BlackMageContext>.Table(
            guard: static (in BlackMageContext ctx) => ctx.HasCombatTarget,
            UrgentPolyglotAndThunderRules),
        PriorityPhase<BlackMageContext>.Table(
            guard: static (in BlackMageContext ctx) =>
                ctx.HasCombatTarget && ctx.Gauge.InAstralFire && !ctx.ElementTransitionPending,
            AstralFireRules),
        PriorityPhase<BlackMageContext>.Table(
            guard: static (in BlackMageContext ctx) =>
                ctx.HasCombatTarget && ctx.Gauge.InUmbralIce && !ctx.ElementTransitionPending,
            UmbralIceRules),
        PriorityPhase<BlackMageContext>.Table(
            guard: static (in BlackMageContext ctx) =>
                ctx.HasCombatTarget
                && !ctx.Gauge.InAstralFire
                && !ctx.Gauge.InUmbralIce
                && !ctx.IsHoldingForOgcdTransition,
            UnattributedRules),
        PriorityPhase<BlackMageContext>.Table(
            guard: static (in BlackMageContext ctx) =>
                ctx.HasCombatTarget
                && ctx.CastConstrained
                && !ctx.IsHoldingForOgcdTransition
                && !ctx.ElementTransitionPending,
            MovementFallbackRules),
    ];

    /// <summary>按分层优先级阶段评估黑魔法师 GCD 动作，并输出命中的稳定规则标识。</summary>
    public static ResolverResult Evaluate(in BlackMageContext ctx, out string? matchedRuleId)
    {
        if ((!ctx.Forecast && !ctx.Frame.ExecutionWindow.CanSubmitGcd)
            || ctx.PrecombatGcdBlocked)
        {
            matchedRuleId = null;
            return ResolverResult.NoDecision;
        }

        return PriorityChain.EvaluatePhases<BlackMageContext>(Phases, in ctx, out matchedRuleId);
    }

    // 0. 无可达攻击目标但处于灵极冰：补充灵极冰/灵极心/魔力（灵极魂）。
    private static ResolverResult UmbralSoulNoTarget(in BlackMageContext ctx)
    {
        if (ctx.Gauge.InUmbralIce && ctx.Level >= UmbralSoulLevel
            && (ctx.Gauge.UmbralIceStacks < ElementStackCap
                || (ctx.Level >= BlizzardIVLevel && ctx.Gauge.UmbralHearts < UmbralHeartCap && !ctx.IceHeartsPending)
                || ctx.EffectiveIceMp < MaxMp)
            && ctx.CanUseSelf(UmbralSoul))
        {
            return SelfGcd(UmbralSoul);
        }

        return ResolverResult.NoDecision;
    }

    // 0.5. 终战/停手最后 5–6 GCD 精确微搜索：联合建模咏唱时长、瞬发来源、魔泉、核爆->耀星与绝望收尾。
    private static ResolverResult EndgameRollout(in BlackMageContext ctx)
    {
        if (ctx.PrecombatEngaging
            || ctx.IsHoldingForOgcdTransition
            || ctx.ElementTransitionPending
            || ctx.TransposePending
            || ctx.ShouldWaitForManafont)
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.MiniState;
        if (!BlackMageMicroRollout.TryPickEndgameGcd(in mini, out var action, out _))
            return ResolverResult.NoDecision;

        return action switch
        {
            BlackMageEndgameAction.FlareStar when ctx.CanCast(FlareStar) => Hit(FlareStar),
            BlackMageEndgameAction.FireIV when ctx.CanCast(FireIV) => Hit(FireIV),
            BlackMageEndgameAction.Flare when ctx.CanCast(Flare) => Hit(Flare),
            BlackMageEndgameAction.Despair when ctx.CanCast(Despair) => Hit(Despair),
            BlackMageEndgameAction.FireIII when ctx.CanCast(FireIII) => Hit(FireIII),
            BlackMageEndgameAction.Fire when ctx.CanCast(Fire) => Hit(Fire),
            BlackMageEndgameAction.Paradox when ctx.CanUse(Paradox) => Hit(Paradox),
            BlackMageEndgameAction.Xenoglossy when ctx.CanCast(Xenoglossy) => Hit(Xenoglossy),
            BlackMageEndgameAction.Foul when ctx.CanCast(Foul) => Hit(Foul),
            BlackMageEndgameAction.HighThunder when ctx.ThunderAction is { } th && ctx.CanUse(th) => Hit(th),
            BlackMageEndgameAction.BlizzardIII when ctx.CanCast(BlizzardIII) => Hit(BlizzardIII),
            BlackMageEndgameAction.BlizzardIV when ctx.CanCast(BlizzardIV) => Hit(BlizzardIV),
            _ => ResolverResult.NoDecision,
        };
    }

    // 1. 通晓防溢出、爆发倾泻与高血量小怪泄栈（Lv80+ 异言与秽浊均为瞬发；接战预拉态延后至星极火/AoE 子表）。
    private static ResolverResult Polyglot(in BlackMageContext ctx)
    {
        if (ctx.PrecombatEngaging || ctx.Gauge.PolyglotStacks <= 0 || ctx.PolyglotAction is not { } spendPoly)
            return ResolverResult.NoDecision;

        ref readonly var tune = ref BlackMageTuning.Active;
        var gauge = ctx.Gauge;
        var maxPoly = ctx.MaxPolyglot;
        var overcapWindowMs = Math.Max(5_000L, (long)(ctx.GcdMs * tune.PolyOvercapWindowGcds));
        var ampSoonWindowMs = Math.Max(4_500L, (long)(ctx.GcdMs * tune.AmpSoonWindowGcds));
        var polyOvercapping = maxPoly > 0 && gauge.PolyglotStacks >= maxPoly
            && gauge.EnochianRemainingMs > 0 && gauge.EnochianRemainingMs <= overcapWindowMs;
        var ampSoon = ctx.Level >= AmplifierLevel
            && (FrameQuery.Action(ctx.Frame, Amplifier.Key)?.CooldownRemainingMs ?? long.MaxValue) <= ampSoonWindowMs;
        var ampOvercap = maxPoly > 0 && ampSoon
            && (gauge.PolyglotStacks >= maxPoly
                || (gauge.PolyglotStacks >= maxPoly - 1 && gauge.EnochianRemainingMs > 0 && gauge.EnochianRemainingMs <= overcapWindowMs))
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var effectiveRaid = BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx);
        var inHighBuff = effectiveRaid.RemainingMs > 0;
        var soloCasualBurst = !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && ctx.Frame.Encounter.IsHighEndDuty != true
            && (ctx.InBurstOpenPhase || ctx.LeyLinesActive || ctx.HasMedicated);
        var potionReadyForNextWeave = !ctx.Frame.BurstDisabled
            && BlackMageMicroRollout.IsBossOrHighEndTarget(in ctx)
            && ctx.FightRemainingMs > BurstPotionGuard.DefaultMinRemainingMs
            && ctx.NextDowntimeInMs > BurstPotionGuard.DefaultMinRemainingMs
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, Potion.Key, BurstPotionGuard.HoldMs)
            && FrameQuery.ActionReady(ctx.Frame, Potion.Key);
        var potionImminent = SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, BlackMageSettings.Potion, false)
            && !ctx.HasMedicated
            && !ctx.TimelineBurstHold
            && ctx.InPotionBurstWindow
            && (inHighBuff || effectiveRaid.ExpectedInMs is <= 0 || (effectiveRaid.ExpectedInMs is { } expMs && expMs <= (long)Math.Round(tune.PotionExpectedInMaxMs)) || ctx.LeyLinesActive || ctx.InBurstOpenPhase)
            && potionReadyForNextWeave
            && (effectiveRaid.RemainingMs > ctx.GcdMs * 2L || effectiveRaid.ExpectedInMs is > 0)
            && ctx.Gauge.InAstralFire
            && (ctx.InstantReady || !ctx.CannotHardcast)
            && ctx.Mp >= ctx.NextFireIVCost;
        var dumpForBuff = (inHighBuff || soloCasualBurst)
            && !potionImminent
            && !(ctx.Level >= FlareStarLevel && gauge.AstralSoulStacks >= AstralSoulCap && ctx.FightRemainingMs <= ctx.GcdMs * 2L)
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var endDumpWindowMs = Math.Max(overcapWindowMs, (long)gauge.PolyglotStacks * ctx.GcdMs + ctx.GcdMs);
        var holdPolyForImminentFlareStar = ctx.Level >= FlareStarLevel
            && gauge.AstralSoulStacks >= AstralSoulCap
            && gauge.InAstralFire
            && ctx.CanCast(FlareStar);
        var dumpForEnd = (ctx.FightRemainingMs <= endDumpWindowMs && !holdPolyForImminentFlareStar)
            || (ctx.FightEnding && gauge.PolyglotStacks > 0 && (!gauge.InAstralFire || ctx.Mp < FireIVMpCost));
        var polyDowntimeMaxMs = (long)Math.Round(tune.PolyDowntimeDumpMaxMs);
        var dumpForDowntime = (ctx.GcdDowntimeImminent
                && ((maxPoly > 0 && gauge.PolyglotStacks >= maxPoly)
                    || (ctx.UsingWorldDowntime && gauge.PolyglotStacks > 0 && !holdPolyForImminentFlareStar)))
            || (maxPoly > 0
                && gauge.PolyglotStacks >= maxPoly
                && ctx.NextDowntimeInMs is > 0
                && ctx.NextDowntimeInMs <= polyDowntimeMaxMs
                && gauge.EnochianRemainingMs > 0
                && gauge.EnochianRemainingMs <= ctx.NextDowntimeInMs + 5_000);
        var dumpForAoeTrash = ctx.IsDungeonTrash && ctx.Aoe && ctx.HasHealthyPack && gauge.PolyglotStacks >= 2;
        var holdForImminentBurst = tune.HoldPolyForImminentBurstGcds > 0.0
            && !polyOvercapping
            && !ampOvercap
            && !dumpForEnd
            && !dumpForDowntime
            && !inHighBuff
            && !soloCasualBurst
            && ctx.BurstClock.UntilNextBurstStartMs > 0
            && ctx.BurstClock.UntilNextBurstStartMs <= (long)(tune.HoldPolyForImminentBurstGcds * ctx.GcdMs);

        return !holdForImminentBurst
            && (polyOvercapping || ampOvercap || dumpForBuff || dumpForEnd || dumpForDowntime || dumpForAoeTrash)
            && ctx.CanCast(spendPoly)
            ? Hit(spendPoly)
            : ResolverResult.NoDecision;
    }

    // 2. 云砧雷系 DoT 维护：遵守时间轴 DoT 黑名单、最短存活窗口与副本残血小怪跳过。
    private static ResolverResult Thunder(in BlackMageContext ctx)
    {
        if (!ctx.Thunderhead
            || ctx.DotBlacklisted
            || ctx.SkipDotForDyingTrash
            || ctx.ThunderAction is not { } thunderAction
            || !ctx.CanUse(thunderAction))
        {
            return ResolverResult.NoDecision;
        }

        if (ctx.PrecombatEngaging)
        {
            return ctx.Gauge.InAstralFire || ctx.Gauge.InUmbralIce
                ? Hit(thunderAction)
                : ResolverResult.NoDecision;
        }

        ref readonly var tune = ref BlackMageTuning.Active;
        var minSurviveMs = ctx.CircleHits >= 2 && ctx.Level >= ThunderIVLevel
            ? 14_000L
            : (ctx.Level >= HighThunderLevel ? (long)Math.Round(tune.ThunderMinSurviveSingleMs) : 9_000L);
        var thunderRefreshMs = Math.Max(2_500L, (long)(ctx.GcdMs * tune.ThunderRefreshGcdMult));
        var raidBuffLeftMs = BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx).RemainingMs;
        var deferForBuffFlareStar = ctx.DotRemainingMs > 0
            && ctx.Gauge.InAstralFire
            && ctx.Level >= FlareStarLevel
            && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
            && raidBuffLeftMs is > 0
            && raidBuffLeftMs <= (long)(ctx.GcdMs * tune.DeferThunderForFlareStarGcds)
            && ctx.CanCast(FlareStar);
        return !deferForBuffFlareStar && ctx.DotRemainingMs <= thunderRefreshMs && ctx.TargetAliveMs >= minSurviveMs
            ? Hit(thunderAction)
            : ResolverResult.NoDecision;
    }

    // 3. 3+ 目标群体星极火阶段。
    private static ResolverResult AoeAstralFire(in BlackMageContext ctx)
    {
        if (!ctx.Aoe)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var mp = ctx.Mp;
        var mini = ctx.MiniState;

        if (level >= FlareStarLevel
            && gauge.AstralSoulStacks >= AstralSoulCap
            && (ctx.InstantReady || BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareStarCastMs, mini.WindowRemainingMs))
            && ctx.CanCast(FlareStar))
            return Hit(FlareStar);
        if (level >= FlareLevel
            && mp >= FlareMinMp
            && (ctx.InstantReady || BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareCastMs, mini.WindowRemainingMs))
            && ctx.CanCast(Flare))
            return Hit(Flare);
        if (ctx.PrecombatEngaging && gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } prePoly && ctx.CanCast(prePoly))
            return Hit(prePoly);
        if (!ctx.PrecombatEngaging && level < FlareLevel && level >= FireIILevel && mp >= FireIIMpCost * 2 && ctx.CanCast(FireII))
            return Hit(FireII);
        if (level >= HighBlizzardIILevel && ctx.CanCast(HighBlizzardII))
            return ctx.ShouldWaitForManafont ? ResolverResult.NoDecision : Hit(HighBlizzardII);
        if (level < HighBlizzardIILevel && ctx.CanCast(BlizzardII))
            return ctx.ShouldWaitForManafont ? ResolverResult.NoDecision : Hit(BlizzardII);
        return ResolverResult.NoDecision;
    }

    // 4. 2 目标顺劈在星极火优先双核爆 + 耀星（高于单目标炽炎）。
    private static ResolverResult CleaveFire(in BlackMageContext ctx)
    {
        if (!ctx.Cleave2 || ctx.Aoe || ctx.Level < FlareStarLevel)
            return ResolverResult.NoDecision;

        var mini = ctx.MiniState;
        if (ctx.Gauge.AstralSoulStacks >= AstralSoulCap
            && (ctx.InstantReady || BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareStarCastMs, mini.WindowRemainingMs))
            && ctx.CanCast(FlareStar))
            return Hit(FlareStar);
        if (ctx.Mp >= FlareMinMp
            && ctx.Gauge.AstralSoulStacks < AstralSoulCap
            && (ctx.InstantReady || BlackMageMicroRollout.CanFitCastBeforeWindowEnd(mini.FlareCastMs, mini.WindowRemainingMs))
            && ctx.CanCast(Flare))
            return Hit(Flare);
        if (ctx.PrecombatEngaging && ctx.Gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } prePoly && ctx.CanCast(prePoly))
            return Hit(prePoly);

        return ResolverResult.NoDecision;
    }

    // 5. 单体星极火阶段。
    private static ResolverResult SingleFire(in BlackMageContext ctx)
    {
        if (ctx.Aoe && ctx.Level >= FireIILevel)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var mp = ctx.Mp;

        if (level >= FlareStarLevel && gauge.AstralSoulStacks >= AstralSoulCap && ctx.CanCast(FlareStar))
            return Hit(FlareStar);

        if (ctx.PrecombatEngaging && gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } prePoly && ctx.CanCast(prePoly))
            return Hit(prePoly);

        if (!ctx.PrecombatEngaging && ctx.Firestarter && mp >= DespairMinMp && gauge.AstralFireStacks < ElementStackCap
            && level >= FireIIILevel && ctx.CanUse(FireIII))
            return Hit(FireIII);

        if (level >= FireIVLevel)
        {
            var mini = ctx.MiniState;
            if (!ctx.PrecombatEngaging
                && BlackMageMicroRollout.ShouldUseInstantFinisherForWindowEnd(in mini)
                && level >= DespairLevel && level >= FlareStarLevel && mp >= DespairMinMp
                && ctx.CanCast(Despair))
                return Hit(Despair);

            if (!ctx.PrecombatEngaging
                && !(ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel)
                && BlackMageMicroRollout.ShouldUseFlareToCompleteFlareStar(in mini)
                && ctx.CanCast(Flare))
                return Hit(Flare);

            if (!ctx.PrecombatEngaging
                && !(ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel)
                && level >= ParadoxLevel && gauge.IsParadoxActive && mp >= ParadoxAfMpCost
                && (level < FlareStarLevel
                    || (gauge.AstralSoulStacks == 0 && gauge.UmbralHearts == 0 && mp <= 3_200)
                    || mp < ctx.NextFireIVCost
                    || BlackMageMicroRollout.ShouldPreferParadoxForBuffExpiry(
                        in mini,
                        BlackMageMicroRollout.ResolveEffectiveRaidBurst(in ctx).RemainingMs,
                        ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0))
                && ctx.CanUse(Paradox))
                return Hit(Paradox);

            if (mp >= ctx.NextFireIVCost && (ctx.PrecombatEngaging || level < FlareStarLevel || gauge.AstralSoulStacks < AstralSoulCap)
                && ctx.CanCast(FireIV))
                return Hit(FireIV);

            if ((!ctx.CannotHardcast || ctx.InstantReady || ctx.PrecombatEngaging)
                && !(!ctx.PrecombatEngaging && ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel)
                && level >= ParadoxLevel && gauge.IsParadoxActive && mp >= ParadoxAfMpCost && ctx.CanUse(Paradox))
                return Hit(Paradox);

            if (!ctx.PreserveFireMp && level >= DespairLevel && mp >= DespairMinMp && ctx.CanCast(Despair))
                return Hit(Despair);

            if (!ctx.PrecombatEngaging && level < DespairLevel && mp >= FireMpCost * 2 && ctx.CanCast(Fire))
                return Hit(Fire);
        }
        else
        {
            if (!ctx.PrecombatEngaging && ctx.Firestarter && level >= FireIIILevel && ctx.CanUse(FireIII))
                return Hit(FireIII);
            if (mp >= FireMpCost * 2 && ctx.CanCast(Fire))
                return Hit(Fire);
        }

        if (level >= BlizzardIIILevel && ctx.CanCast(BlizzardIII))
            return ctx.ShouldWaitForManafont ? ResolverResult.NoDecision : Hit(BlizzardIII);
        if (level < BlizzardIIILevel && ctx.CanCast(Blizzard))
            return ctx.ShouldWaitForManafont ? ResolverResult.NoDecision : Hit(Blizzard);

        return ResolverResult.NoDecision;
    }

    // 6. 3+ 目标群体灵极冰阶段（高冰冻 -> 星灵移位 -> 核爆）。
    private static ResolverResult AoeUmbralIce(in BlackMageContext ctx)
    {
        if (!ctx.Aoe)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var effectiveMp = ctx.EffectiveIceMp;

        if (!ctx.IceReadyToLeave)
        {
            if (gauge.UmbralIceStacks < ElementStackCap
                && (gauge.UmbralHearts >= UmbralHeartCap || ctx.IceHeartsPending)
                && (effectiveMp >= 9_000 || ctx.IceMpPending))
            {
                if (level >= HighBlizzardIILevel && ctx.CanCast(HighBlizzardII))
                    return Hit(HighBlizzardII);
                if (level < HighBlizzardIILevel && ctx.CanCast(BlizzardII))
                    return Hit(BlizzardII);
            }
            if (level >= FreezeLevel && !ctx.IceHeartsPending && !ctx.IceMpPending && ctx.CanCast(Freeze))
                return Hit(Freeze);
            if (!ctx.PrecombatEngaging && level < FreezeLevel && effectiveMp < 9_000 && ctx.CanCast(BlizzardII))
                return Hit(BlizzardII);
        }

        if (ctx.IceReadyToLeave || (!ctx.PrecombatEngaging && (ctx.FightEnding || ctx.GcdDowntimeImminent)) || ctx.TransposePending)
        {
            if (ctx.ShouldAoETranspose || ctx.TransposePending)
            {
                if (ctx.IsForecastWithTransposeLookahead)
                {
                    return ctx.CanUse(Flare)
                        ? Hit(Flare)
                        : (level >= HighFireIILevel && ctx.CanCast(HighFireII)
                            ? Hit(HighFireII)
                            : ResolverResult.NoDecision);
                }
                return ResolverResult.NoDecision;
            }
            if (level >= HighFireIILevel && ctx.CanCast(HighFireII))
                return Hit(HighFireII);
            if (level < HighFireIILevel && level >= FireIILevel && ctx.CanCast(FireII))
                return Hit(FireII);
            if (ctx.PrecombatEngaging && ctx.IceReadyToLeave && gauge.PolyglotStacks > 0
                && BlackMagePolicy.PolyglotFor(level, cleave2: true) is { } aoePoly
                && ctx.CanCast(aoePoly))
                return Hit(aoePoly);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 单体/2目标灵极冰阶段。
    private static ResolverResult SingleIce(in BlackMageContext ctx)
    {
        if (ctx.Aoe && ctx.Level >= FireIILevel)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var effectiveMp = ctx.EffectiveIceMp;

        if (ctx.TransposePending)
        {
            if (ctx.IsForecastWithTransposeLookahead)
            {
                if (ctx.Cleave2 && level >= FlareStarLevel && ctx.CanUse(Flare))
                    return Hit(Flare);
                if (ctx.Firestarter && level >= FireIIILevel && ctx.CanUse(FireIII))
                    return Hit(FireIII);
                if (level < FireIIILevel && level >= FireLevel && ctx.CanUse(Fire))
                    return Hit(Fire);
            }
            return ResolverResult.NoDecision;
        }

        if (!ctx.IceReadyToLeave)
        {
            if (level >= BlizzardIVLevel)
            {
                var mini = ctx.MiniState;
                if (((!ctx.IceHeartsPending && gauge.UmbralHearts < UmbralHeartCap)
                        || (!ctx.IceMpPending && effectiveMp < 9_000))
                    && !BlackMageMicroRollout.ShouldPreferIceParadoxForWindowEnd(in mini, mini.BlizzardIVCastMs)
                    && ctx.CanCast(BlizzardIV))
                    return Hit(BlizzardIV);
                if (gauge.UmbralIceStacks < ElementStackCap && ctx.CanCast(BlizzardIII))
                    return Hit(BlizzardIII);
            }
            else
            {
                if (gauge.UmbralIceStacks < ElementStackCap && level >= BlizzardIIILevel && ctx.CanCast(BlizzardIII))
                    return Hit(BlizzardIII);
                if (!ctx.PrecombatEngaging && effectiveMp < 9_000 && ctx.CanCast(Blizzard))
                    return Hit(Blizzard);
            }
        }

        if (level >= ParadoxLevel && gauge.IsParadoxActive
            && !(ctx.Cleave2 && level >= FlareStarLevel && ctx.ShouldAoETranspose)
            && ctx.CanUse(Paradox))
            return Hit(Paradox);

        if (ctx.IceReadyToLeave || (!ctx.PrecombatEngaging && (ctx.FightEnding || ctx.GcdDowntimeImminent)))
        {
            if (ctx.Cleave2 && ctx.ShouldAoETranspose)
                return ctx.IsForecastWithTransposeLookahead && ctx.CanUse(Flare) ? Hit(Flare) : ResolverResult.NoDecision;

            if (level >= FireIIILevel && (ctx.Firestarter || !ctx.CannotHardcast || ctx.InstantReady) && ctx.CanCast(FireIII))
                return Hit(FireIII);
            if (level < FireIIILevel && level >= FireLevel && ctx.CanCast(Fire))
                return Hit(Fire);
        }

        var holdingLowLevelIceMp = level >= FireLevel
            && effectiveMp >= 9_000
            && (ctx.PendingIceMpGain > 0
                || (level >= TransposeLevel && (ctx.Ready(Transpose) || ctx.TransposePending)));
        if (!ctx.PrecombatEngaging && level < BlizzardIIILevel && !holdingLowLevelIceMp && ctx.CanCast(Blizzard))
            return Hit(Blizzard);

        return ResolverResult.NoDecision;
    }

    // 8. 无属性群体起手回补。
    private static ResolverResult AoeUnattributed(in BlackMageContext ctx)
    {
        if (!ctx.Aoe)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var mp = ctx.Mp;

        if (level >= HighFireIILevel && mp >= FireIIMpCost * 2 && ctx.CanCast(HighFireII))
            return Hit(HighFireII);
        if (level < HighFireIILevel && level >= FireIILevel && mp >= FireIIMpCost * 2 && ctx.CanCast(FireII))
            return Hit(FireII);
        if (level >= HighBlizzardIILevel && ctx.CanCast(HighBlizzardII))
            return Hit(HighBlizzardII);
        if (level < HighBlizzardIILevel && ctx.CanCast(BlizzardII))
            return Hit(BlizzardII);

        return ResolverResult.NoDecision;
    }

    // 9. 无属性单体起手回补。
    private static ResolverResult Unattributed(in BlackMageContext ctx)
    {
        if (ctx.Aoe && ctx.Level >= FireIILevel)
            return ResolverResult.NoDecision;

        if (ctx.Level >= FireIIILevel
            && (ctx.Mp >= UnattributedFireIIISafeMp || (ctx.PrecombatEngaging && ctx.Firestarter))
            && ctx.CanCast(FireIII))
            return Hit(FireIII);
        if (ctx.Level >= BlizzardIIILevel && ctx.CanCast(BlizzardIII))
            return Hit(BlizzardIII);
        if (ctx.Level < FireIIILevel && ctx.Level >= FireLevel && ctx.Mp >= FireMpCost * 2 && ctx.CanCast(Fire))
            return Hit(Fire);
        if (ctx.Level < BlizzardIIILevel && ctx.CanCast(Blizzard))
            return Hit(Blizzard);

        return ResolverResult.NoDecision;
    }

    // 10. 移动/读条受限无损瞬发兜底与有损移动兜底（ForecastLosslessInstant 自动跳过有损项）。
    private static ResolverResult MovementPolyglot(in BlackMageContext ctx)
    {
        if (ctx.Gauge.PolyglotStacks > 0
            && ctx.PolyglotAction is { } movePoly
            && !(ctx.IsForecastLosslessInstant && ctx.Aoe && ctx.Gauge.InAstralFire && ctx.Mp >= FlareMinMp && !ctx.PackDying)
            && ctx.CanCast(movePoly))
            return Hit(movePoly);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult MovementParadox(in BlackMageContext ctx) =>
        ctx.Level >= ParadoxLevel
        && ctx.Gauge.IsParadoxActive
        && (!ctx.Gauge.InAstralFire || ctx.Mp >= ParadoxAfMpCost)
        && ctx.CanUse(Paradox)
            ? Hit(Paradox)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementAfThunder(in BlackMageContext ctx) =>
        !ctx.IsForecastLosslessInstant
        && ctx.Gauge.InAstralFire
        && ctx.Gauge.AstralFireStacks >= ElementStackCap
        && ctx.Thunderhead
        && !ctx.DotBlacklisted
        && !ctx.SkipDotForDyingTrash
        && ctx.DotRemainingMs <= (long)Math.Round(BlackMageTuning.Active.MoveThunderMaxRemainingMs)
        && ctx.ThunderAction is { } afMoveThunder
        && ctx.CanUse(afMoveThunder)
            ? Hit(afMoveThunder)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementFirestarter(in BlackMageContext ctx) =>
        ctx.Firestarter
        && ctx.Level >= FireIIILevel
        && !(ctx.Gauge.InUmbralIce && !ctx.IceReadyToLeave)
        && !(ctx.Gauge.InAstralFire && ctx.Mp < DespairMinMp)
        && (!ctx.IsForecastLosslessInstant || !(ctx.Gauge.InAstralFire && ctx.Gauge.AstralFireStacks >= ElementStackCap))
        && ctx.CanUse(FireIII)
            ? Hit(FireIII)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementThunder(in BlackMageContext ctx) =>
        !ctx.IsForecastLosslessInstant
        && ctx.Thunderhead
        && !ctx.DotBlacklisted
        && !ctx.SkipDotForDyingTrash
        && ctx.DotRemainingMs <= (long)Math.Round(BlackMageTuning.Active.MoveThunderMaxRemainingMs)
        && ctx.ThunderAction is { } moveThunder
        && ctx.CanUse(moveThunder)
            ? Hit(moveThunder)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementUmbralSoul(in BlackMageContext ctx) =>
        ctx.Gauge.InUmbralIce
        && !ctx.IceReadyToLeave
        && ctx.Level >= UmbralSoulLevel
        && (!ctx.IsForecastLosslessInstant || ctx.IsDungeonTrash || ctx.PrecombatEngaging)
        && ctx.CanUseSelf(UmbralSoul)
            ? SelfGcd(UmbralSoul)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementThunderFallback(in BlackMageContext ctx) =>
        !ctx.IsForecastLosslessInstant
        && ctx.Thunderhead
        && !ctx.DotBlacklisted
        && !ctx.SkipDotForDyingTrash
        && ctx.ThunderAction is { } fallbackThunder
        && ctx.CanUse(fallbackThunder)
            ? Hit(fallbackThunder)
            : ResolverResult.NoDecision;

    private static ResolverResult MovementScathe(in BlackMageContext ctx)
    {
        if (ctx.IsForecastLosslessInstant
            || (ctx.PrecombatEngaging && (ctx.Gauge.InAstralFire || ctx.Gauge.InUmbralIce)))
            return ResolverResult.NoDecision;

        var unattributedAwaitingInstant = !ctx.Gauge.InAstralFire && !ctx.Gauge.InUmbralIce && !ctx.InstantReady
            && ((ctx.Level >= SwiftcastLevel && ctx.Ready(Swiftcast))
                || (ctx.Level >= TriplecastLevel && ctx.Ready(Triplecast)));
        if (!ctx.PreserveFireMp
            && !(ctx.Gauge.InUmbralIce && !ctx.IceReadyToLeave)
            && !unattributedAwaitingInstant
            && ctx.Level >= ScatheLevel
            && ctx.Mp >= ScatheMpCost
            && ctx.CanUse(Scathe))
            return Hit(Scathe);

        return ResolverResult.NoDecision;
    }

    private static ResolverResult SelfGcd(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key, ActionTarget.Self);
    private static ResolverResult Hit(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
}
