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
        new("blm.gcd.movement-paradox", MovementParadox),
        new("blm.gcd.movement-despair", MovementDespair),
        new("blm.gcd.movement-af-thunder", MovementAfThunder),
        new("blm.gcd.movement-firestarter", MovementFirestarter),
        new("blm.gcd.movement-thunder", MovementThunder),
        new("blm.gcd.movement-polyglot", MovementPolyglot),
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
            || ctx.AoeOrCleave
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
        var burst = ctx.BurstWindow;
        var ampSoon = ctx.AmplifierCd is { } ampCd && ampCd <= ampSoonWindowMs;
        var holdAmpForImminentBurst = burst.ExpectedInMs is { } ampExpMs and > 0 and <= 12_000
            && gauge.EnochianRemainingMs > ampExpMs + ctx.GcdMs;
        var ampOvercap = maxPoly > 0 && ampSoon && !holdAmpForImminentBurst
            && (gauge.PolyglotStacks >= maxPoly
                || (gauge.PolyglotStacks >= maxPoly - 1 && gauge.EnochianRemainingMs > 0 && gauge.EnochianRemainingMs <= overcapWindowMs))
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var inHighBuff = burst.RemainingMs > 0;
        var soloCasualBurst = !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && ctx.Frame.Encounter.IsHighEndDuty != true
            && (ctx.InBurstOpenPhase || ctx.LeyLinesActive || ctx.HasMedicated);
        var noDamageBuffSoloMobilityReserve = !RaidBuffQuery.HasPartyBuffer(ctx.Frame)
            && ctx.Frame.Encounter.IsHighEndDuty != true
            && !ctx.HasMedicated
            && ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) <= 0
            && gauge.PolyglotStacks <= 1;
        var potionReadyForNextWeave = !ctx.Frame.BurstDisabled
            && BlackMageMicroRollout.IsBossOrHighEndTarget(in ctx)
            && ctx.FightRemainingMs > BurstPotionGuard.DefaultMinRemainingMs
            && ctx.NextDowntimeInMs > BurstPotionGuard.DefaultMinRemainingMs
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, Potion.Key, BurstPotionGuard.HoldMs)
            && FrameQuery.ActionReady(ctx.Frame, Potion.Key);
        var canOpenPotionWeaveWithFireSpell = ctx.InstantReady
            || (ctx.Level >= TriplecastLevel && !ctx.Moving && ctx.Ready(Triplecast))
            || (ctx.Level >= ParadoxLevel && gauge.IsParadoxActive && ctx.Mp >= ParadoxAfMpCost && !ctx.AoeOrCleave);
        var potionImminent = ctx.Frame.AutoPotionEnabled
            && !ctx.HasMedicated
            && !ctx.TimelineBurstHold
            && ctx.InPotionBurstWindow
            && (inHighBuff || burst.ExpectedInMs is <= 0 || (burst.ExpectedInMs is { } expMs && expMs <= (long)Math.Round(tune.PotionExpectedInMaxMs)) || ctx.LeyLinesActive || ctx.InBurstOpenPhase)
            && potionReadyForNextWeave
            && (burst.RemainingMs > ctx.GcdMs * 2L || burst.ExpectedInMs is > 0)
            && ctx.Gauge.InAstralFire
            && canOpenPotionWeaveWithFireSpell
            && ctx.Mp >= ctx.NextFireIVCost;
        var hasExternalRaidBuff = ctx.Policy.GetRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) > 0;
        var reactiveOwnBurstOnly = burst.Source == BurstSource.SelfCadence && !hasExternalRaidBuff && ctx.InOwnBurst;
        var deferForFlareStar = ctx.Level >= FlareStarLevel
            && gauge.InAstralFire
            && !ctx.AoeOrCleave
            && ((gauge.AstralSoulStacks >= AstralSoulCap
                    && (ctx.RaidBuffLeftMs <= ctx.GcdMs * 2L || ctx.FightRemainingMs <= ctx.GcdMs * 2L || reactiveOwnBurstOnly))
                || (gauge.AstralSoulStacks >= 4 && reactiveOwnBurstOnly));
        var deferToExitIceFirst = gauge.InUmbralIce
            && (ctx.IceReadyToLeave || ctx.TransposePending)
            && ctx.RaidBuffLeftMs > ctx.GcdMs * 2L
            && !((ctx.AutoLeyLinesEnabled || ctx.TrackerSnapshot.TurretLease.LeyLinesRequested) && ctx.Ready(LeyLines) && !ctx.LeyLinesActive && !ctx.Moving && !gauge.IsParadoxActive);
        var deferToReachAf3First = gauge.InAstralFire
            && gauge.AstralFireStacks < ElementStackCap
            && !ctx.AoeOrCleave
            && (ctx.Firestarter || ctx.FirestarterPending || (ctx.Level >= ParadoxLevel && gauge.IsParadoxActive && ctx.Mp >= ParadoxAfMpCost))
            && ctx.RaidBuffLeftMs > ctx.GcdMs * 3L;
        var dumpForBuff = (inHighBuff || soloCasualBurst)
            && !noDamageBuffSoloMobilityReserve
            && !potionImminent
            && !deferForFlareStar
            && !deferToExitIceFirst
            && !deferToReachAf3First
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var dumpForExpiringMedicated = ctx.HasMedicated
            && ctx.MedicatedRemainingMs <= (long)Math.Round(ctx.GcdMs * 1.5)
            && !(ctx.Level >= FlareStarLevel && gauge.InAstralFire && gauge.AstralSoulStacks >= AstralSoulCap && ctx.CanCast(FlareStar))
            && !(ctx.NowMs < 42_000 && ctx.Level >= FlareStarLevel && gauge.InAstralFire && gauge.AstralSoulStacks >= 4 && !gauge.IsParadoxActive)
            && !(ctx.IsDungeonTrash && ctx.SaveBurst && ctx.PackDying);
        var endDumpWindowMs = Math.Max(overcapWindowMs, (long)gauge.PolyglotStacks * ctx.GcdMs + ctx.GcdMs);
        var holdPolyForImminentFlareStar = ctx.Level >= FlareStarLevel
            && gauge.AstralSoulStacks >= AstralSoulCap
            && gauge.InAstralFire
            && ctx.CanCast(FlareStar);
        var untimedBossFinishDump = ctx.FightRemainingMs == long.MaxValue
            && !ctx.IsDungeonTrash
            && ctx.Target.IsDummy != true
            && ctx.TargetHpPercent is > 0 and <= 3
            && !holdPolyForImminentFlareStar;
        var dumpForEnd = (ctx.FightRemainingMs <= endDumpWindowMs && !holdPolyForImminentFlareStar)
            || (ctx.FightEnding && gauge.PolyglotStacks > 0 && (!gauge.InAstralFire || ctx.Mp < FireIVMpCost))
            || untimedBossFinishDump;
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
            && !dumpForExpiringMedicated
            && !inHighBuff
            && !soloCasualBurst
            && burst.UntilNextBurstMs > 0
            && burst.UntilNextBurstMs <= (long)(tune.HoldPolyForImminentBurstGcds * ctx.GcdMs);
        var holdLastPolyForBuffTail = !polyOvercapping
            && !ampOvercap
            && !dumpForEnd
            && !dumpForDowntime
            && !dumpForExpiringMedicated
            && !dumpForAoeTrash
            && inHighBuff
            && !ctx.AoeOrCleave
            && gauge.PolyglotStacks == 1
            && ctx.RaidBuffLeftMs > ctx.GcdMs * 2L
            && gauge.InAstralFire
            && ctx.HasFireCastAhead
            && !ctx.Moving
            && !(ctx.Level >= ManafontLevel && ctx.Ready(Manafont))
            && !(ctx.Level >= AmplifierLevel && ctx.Ready(Amplifier))
            && !BlackMageOgcdRules.NeedsUrgentWeaveSlotInFire(in ctx);

        var polyFloor = Math.Max(ctx.TrackerSnapshot.TurretLease.CachedPolyFloor, ctx.SavePolyglotEnabled ? (byte)1 : (byte)0);
        var bypassPolyReserve = inHighBuff
            || polyOvercapping
            || ampOvercap
            || dumpForEnd
            || dumpForDowntime
            || dumpForExpiringMedicated
            || ctx.CastConstrained;
        var holdForReserve = !bypassPolyReserve && polyFloor > 0 && gauge.PolyglotStacks <= polyFloor;

        return !holdForImminentBurst
            && !holdLastPolyForBuffTail
            && !holdForReserve
            && (polyOvercapping || ampOvercap || dumpForBuff || dumpForExpiringMedicated || dumpForEnd || dumpForDowntime || dumpForAoeTrash)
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
            || ctx.ThunderAction is not { } thunderAction)
        {
            return ResolverResult.NoDecision;
        }

        // 当前目标处于边缘导致 CircleHits==1 时，优先改向可达且能命中 >=2 敌对的群体中心直接上高震雷，避免先误打单体高闪雷。
        if (!ctx.PrecombatEngaging
            && ctx.CircleHits == 1
            && !ctx.Frame.AoeDisabled
            && ctx.Level >= ThunderIVLevel)
        {
            if (ctx.AimedAt is null
                && TrySelectClusterThunder(in ctx, out var clusterResult))
            {
                return clusterResult;
            }

            // 四人本同波小怪错峰变可选中或开怪聚拢窗口内，暂缓单体高闪雷避免白占云砧。
            if (ctx.IsDungeonTrash && ShouldDeferSingleThunderForIncomingPack(in ctx))
                return ResolverResult.NoDecision;
        }

        if (!ctx.CanUse(thunderAction))
            return ResolverResult.NoDecision;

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
        var raidBuffLeftMs = ctx.RaidBuffLeftMs;
        if (raidBuffLeftMs > 0 && ctx.DotRemainingMs > 0 && !ctx.Gauge.InUmbralIce)
            thunderRefreshMs = Math.Min(thunderRefreshMs, 500L);
        var effectiveSurviveMs = Math.Min(ctx.TargetAliveMs, ctx.NextDowntimeInMs);
        var deferForBuffFlareStar = ctx.DotRemainingMs > 0
            && ctx.Gauge.InAstralFire
            && ctx.Level >= FlareStarLevel
            && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
            && raidBuffLeftMs is > 0
            && raidBuffLeftMs <= (long)(ctx.GcdMs * tune.DeferThunderForFlareStarGcds)
            && ctx.CanCast(FlareStar);
        return !deferForBuffFlareStar && ctx.DotRemainingMs <= thunderRefreshMs && effectiveSurviveMs >= minSurviveMs
            ? Hit(thunderAction)
            : ResolverResult.NoDecision;
    }

    private static bool TrySelectClusterThunder(in BlackMageContext ctx, out ResolverResult result)
    {
        result = ResolverResult.NoDecision;
        if (BlackMagePolicy.ThunderFor(ctx.Level, 2) is not { } probeThunder)
            return false;

        var entities = ctx.Frame.Entities.Span;
        var bestHits = 1;
        var bestTargetDotMs = long.MaxValue;
        EntitySnapshot bestTarget = default;
        var found = false;

        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (!TargetQuery.CanBeHitByAoe(entity)
                || !TargetQuery.CanReach(ctx.Frame, probeThunder.Key, in entity, AttackRange))
                continue;

            var hits = TargetQuery.CountHostileInCircle(entities, entity.PositionYalms, SplashRadius);
            if (hits < 2)
                continue;

            var dotMs = ctx.Policy.GetDotRemainingMs(ctx.Frame, entity.ObjectId);
            if (hits > bestHits || (hits == bestHits && dotMs < bestTargetDotMs))
            {
                bestHits = hits;
                bestTargetDotMs = dotMs;
                bestTarget = entity;
                found = true;
            }
        }

        if (!found)
            return false;

        if (BlackMagePolicy.ThunderFor(ctx.Level, bestHits) is not { } clusterThunder)
            return false;

        ref readonly var tune = ref BlackMageTuning.Active;
        var thunderRefreshMs = Math.Max(2_500L, (long)(ctx.GcdMs * tune.ThunderRefreshGcdMult));
        if (ctx.RaidBuffLeftMs > 0 && bestTargetDotMs > 0 && !ctx.Gauge.InUmbralIce)
            thunderRefreshMs = Math.Min(thunderRefreshMs, 500L);

        var clusterMinDotMs = bestTargetDotMs;
        if (bestTarget.PositionYalms is { } center)
        {
            var circle = new AoeCircle(center, SplashRadius);
            for (var i = 0; i < entities.Length; i++)
            {
                ref readonly var enemy = ref entities[i];
                if (!TargetQuery.CanBeHitByAoe(enemy) || !circle.Contains(enemy))
                    continue;
                var enemyDotMs = ctx.Policy.GetDotRemainingMs(ctx.Frame, enemy.ObjectId);
                if (enemyDotMs < clusterMinDotMs)
                    clusterMinDotMs = enemyDotMs;
            }
        }

        var effectiveSurviveMs = Math.Min(ctx.TargetAliveMs, ctx.NextDowntimeInMs);
        var deferForBuffFlareStar = bestTargetDotMs > 0
            && ctx.Gauge.InAstralFire
            && ctx.Level >= FlareStarLevel
            && ctx.Gauge.AstralSoulStacks >= AstralSoulCap
            && ctx.RaidBuffLeftMs is > 0
            && ctx.RaidBuffLeftMs <= (long)(ctx.GcdMs * tune.DeferThunderForFlareStarGcds)
            && ctx.CanCast(FlareStar);

        if (!deferForBuffFlareStar
            && clusterMinDotMs <= thunderRefreshMs
            && effectiveSurviveMs >= 14_000L
            && BlackMagePolicy.Ready(ctx.Frame, clusterThunder, targetObjectId: bestTarget.ObjectId))
        {
            result = IntentBuild.Gcd(clusterThunder.Key, ActionTarget.ForObjectId(bestTarget.ObjectId));
            return true;
        }

        return false;
    }

    private static bool ShouldDeferSingleThunderForIncomingPack(in BlackMageContext ctx)
    {
        if (ctx.AliveCombatEnemies >= 2 && ctx.NowMs < 2_500L && ctx.DotRemainingMs == 0)
            return true;

        if (ctx.Target.PositionYalms is not { } targetPos)
            return false;

        const float nearbyRadiusSq = 12f * 12f;
        var entities = ctx.Frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == ctx.Target.ObjectId
                || entity.ObjectKind is not (null or EntityObjectKind.BattleNpc)
                || entity.Category != CombatEntityCategory.Hostile
                || entity.IsDead != false
                || entity.IsTargetable != false
                || entity.IsHostile != true
                || entity.MaxHp is not > 0
                || entity.PositionYalms is not { } pos)
            {
                continue;
            }

            var dx = pos.X - targetPos.X;
            var dz = pos.Z - targetPos.Z;
            if ((dx * dx) + (dz * dz) <= nearbyRadiusSq)
                return true;
        }

        return false;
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
        if (ctx.HoldForLowLevelAoeTranspose)
            return ResolverResult.NoDecision;
        if (ctx.ShouldAoETransposeToIce || (ctx.Aoe && level >= FlareStarLevel && ctx.TransposePending))
        {
            return ctx.IsForecastWithTransposeLookahead && ctx.CanCast(Freeze)
                ? Hit(Freeze)
                : ResolverResult.NoDecision;
        }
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
        if (ctx.ShouldAoETransposeToIce || ctx.TransposePending)
        {
            return ctx.IsForecastWithTransposeLookahead && ctx.CanCast(Freeze)
                ? Hit(Freeze)
                : ResolverResult.NoDecision;
        }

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

        if (ctx.TransposePending)
            return ResolverResult.NoDecision;
        if (ctx.ShouldAoETransposeToIce)
        {
            return ctx.IsForecastWithTransposeLookahead && ctx.CanCast(Freeze)
                ? Hit(Freeze)
                : ResolverResult.NoDecision;
        }

        if (level >= FlareStarLevel && gauge.AstralSoulStacks >= AstralSoulCap && ctx.CanCast(FlareStar))
            return Hit(FlareStar);

        if (ctx.PrecombatEngaging && gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } prePoly && ctx.CanCast(prePoly))
            return Hit(prePoly);

        // 魔泉就绪但当前无插槽（或 1 GCD 内就绪）：先打无损瞬发（火苗爆炎/通晓/到期雷）开 2 插槽零卡顿织入魔泉，避免 600ms IdleOgcd 卡 GCD。
        if (!ctx.PrecombatEngaging && mp < DespairMinMp
            && ((ctx.CanUseManafontNow && !ctx.Frame.ExecutionWindow.CanSubmitOgcd) || ctx.ShouldBridgeShortManafontInFire))
        {
            if ((!ctx.Moving || ctx.ShouldBridgeShortManafontInFire || gauge.AstralFireStacks < ElementStackCap)
                && ctx.Firestarter && level >= ParadoxLevel && !ctx.AoeOrCleave && ctx.CanUse(FireIII))
                return Hit(FireIII);
            if (ctx.ShouldBridgeShortManafontInFire
                && ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash
                && ctx.DotRemainingMs <= 6_000
                && ctx.ThunderAction is { } bridgeTh && ctx.CanUse(bridgeTh))
                return Hit(bridgeTh);
            if (gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } mfPoly && ctx.CanCast(mfPoly))
                return Hit(mfPoly);
        }

        if (!ctx.PrecombatEngaging && ctx.Firestarter && mp >= DespairMinMp && gauge.AstralFireStacks < ElementStackCap
            && level >= FireIIILevel && ctx.CanUse(FireIII))
            return Hit(FireIII);

        // AF1/AF2 悖论刚出手、火苗状态尚未回包落地：前瞻按瞬发火苗爆炎评估（避免三连/即刻误判下发为读条火四），执行期短窗等待火苗落地，避免抢打 1 层火火四。
        if (!ctx.PrecombatEngaging
            && ctx.FirestarterPending
            && mp >= DespairMinMp
            && gauge.AstralFireStacks < ElementStackCap
            && level >= FireIIILevel)
        {
            return ctx.Forecast && ctx.CanUse(FireIII)
                ? Hit(FireIII)
                : ResolverResult.NoDecision;
        }

        // 7.58 无火苗出冰（UI3+3UH -> Transpose(AF1)）：即使持有三连/即刻，仍优先打 AF1 悖论（540p 固有瞬发，保 3 灵极心并赠火苗），下发接火苗爆炎进 AF3。
        if (!ctx.PrecombatEngaging
            && !ctx.Firestarter
            && gauge.AstralFireStacks < ElementStackCap
            && level >= ParadoxLevel
            && gauge.IsParadoxActive
            && mp >= ParadoxAfMpCost
            && ctx.CanUse(Paradox))
            return Hit(Paradox);

        if (!ctx.PrecombatEngaging && ctx.InstantReady && mp >= DespairMinMp && gauge.AstralFireStacks < ElementStackCap
            && level >= FireIIILevel && ctx.CanUse(FireIII))
            return Hit(FireIII);

        // AF1/AF2 兜底升级：无火苗、无悖论、无可用瞬发但蓝量充足时优先升满 AF3，避免整轮 1 层火读火四；
        // 若身上残留临期即刻/三连（不足覆盖当前排队窗），短等其过期以避免临期排队误按瞬发硬读火三（#362）。
        if (!ctx.PrecombatEngaging
            && gauge.AstralFireStacks < ElementStackCap
            && level >= FireIVLevel
            && mp is { } afUpgradeMp)
        {
            var afF3Cost = gauge.UmbralHearts > 0 ? FireIIIMpCost : FireIIIMpCost * 2;
            var nextF4CostAfterF3 = gauge.UmbralHearts > 1 ? FireIVMpCost : FireIVMpCost * 2;
            if (afUpgradeMp >= afF3Cost + nextF4CostAfterF3 + DespairMinMp)
            {
                if (!ctx.Forecast && (ctx.TriplecastActive || ctx.SwiftcastActive))
                    return ResolverResult.NoDecision;

                if (ctx.CanCast(FireIII))
                    return Hit(FireIII);
            }
        }

        if (level >= FireIVLevel)
        {
            var mini = ctx.MiniState;
            if (!ctx.PrecombatEngaging
                && BlackMageMicroRollout.ShouldUseInstantFinisherForWindowEnd(in mini)
                && level >= DespairLevel && level >= FlareStarLevel && mp >= DespairMinMp
                && ctx.CanCast(Despair))
                return Hit(Despair);

            if (!ctx.PrecombatEngaging
                && !ctx.Frame.AoeDisabled
                && !(ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel)
                && BlackMageMicroRollout.ShouldUseFlareToCompleteFlareStar(in mini)
                && ctx.CanCast(Flare))
                return Hit(Flare);

            var saveParadoxForLl2Weave = ctx.AutoLeyLinesEnabled
                && ctx.LeyLinesActive
                && ctx.FightRemainingMs > 20_000
                && FrameQuery.Action(ctx.Frame, LeyLines.Key) is { CurrentCharges: >= 1 };
            var earlyParadoxForUrgentWeave = !ctx.InstantReady
                && !ctx.Moving
                && gauge.AstralSoulStacks < AstralSoulCap
                && mp is { } curMp && curMp >= ParadoxAfMpCost
                && !(ctx.RaidBuffLeftMs > 0 && ctx.RaidBuffLeftMs <= mini.FireIVCastMs + 700)
                && BlackMageOgcdRules.NeedsUrgentWeaveSlotInFire(in ctx)
                && BlackMageMicroRollout.CanAffordFireIvStacks(curMp - ParadoxAfMpCost, gauge.UmbralHearts, AstralSoulCap - gauge.AstralSoulStacks)
                && IsDelayingFlareStarSafe(in ctx, in mini);

            if (!ctx.PrecombatEngaging
                && !(ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel)
                && level >= ParadoxLevel && gauge.IsParadoxActive && mp >= ParadoxAfMpCost
                && ((level < FlareStarLevel && mp < ctx.NextFireIVCost + ParadoxAfMpCost)
                    || (level >= FlareStarLevel && gauge.AstralSoulStacks == 0 && gauge.UmbralHearts == 0 && mp <= 3_200)
                    || mp < ctx.NextFireIVCost
                    || earlyParadoxForUrgentWeave
                    || (!saveParadoxForLl2Weave
                        && BlackMageMicroRollout.ShouldPreferParadoxForBuffExpiry(
                            in mini,
                            ctx.RaidBuffLeftMs,
                            ctx.Frame.ExecutionWindow.GcdRemainingMs ?? 0)))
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
            if (!ctx.PrecombatEngaging
                && (ctx.Firestarter || (ctx.InstantReady && gauge.AstralFireStacks < ElementStackCap))
                && level >= FireIIILevel && ctx.CanUse(FireIII))
                return Hit(FireIII);
            if (mp >= FireMpCost * 2 && ctx.CanCast(Fire))
                return Hit(Fire);
        }

        // 读条受限（如移动或窄 MaxCastTimeMs 介于冰三 1.75s 半读条与炽炎 2.0s 之间）且火相仍有未完成工作时，
        // 绝不因冰三半读条落入窗内而提前切冰丢蓝/丢星极魂，交由移动瞬发兜底或即刻/三连处理。
        var preserveAstralFire = ctx.PreserveFireMp
            || (ctx.CastConstrained
                && !ctx.InstantReady
                && !ctx.GcdDowntimeImminent
                && !BlackMageMicroRollout.ShouldUseInstantFinisherForWindowEnd(ctx.MiniState)
                && ((level >= FlareStarLevel && gauge.AstralSoulStacks >= AstralSoulCap)
                    || (level >= FireIVLevel && mp >= ctx.NextFireIVCost)));

        if (!preserveAstralFire && level >= BlizzardIIILevel && ctx.CanCast(BlizzardIII))
        {
            // 66–89 级没有瞬发绝望/悖论提供免费双插窗口：在 GCD 排队窗内先等，让宿主在 GCD 就绪时通过 Idle oGCD 织入星灵移位与三连。
            if (!ctx.Forecast
                && level >= TriplecastLevel
                && level < ParadoxLevel
                && ctx.Frame.ExecutionWindow.GcdRemainingMs is > 0
                && BlackMageOgcdRules.CanStartStarSpirit(in ctx))
            {
                return ResolverResult.NoDecision;
            }

            return ctx.ShouldWaitForManafont || ctx.ShouldDeferBlizzardIIIForManafont
                ? ResolverResult.NoDecision
                : Hit(BlizzardIII);
        }
        if (!preserveAstralFire && level < BlizzardIIILevel && ctx.CanCast(Blizzard))
            return ctx.ShouldWaitForManafont ? ResolverResult.NoDecision : Hit(Blizzard);

        return ResolverResult.NoDecision;
    }

    // 6. 2+/3+ 目标群体灵极冰阶段（100 级：星灵移位 -> 玄冰 -> 填充/星灵移位 -> 核爆；低等级保留高冰冻）。
    private static ResolverResult AoeUmbralIce(in BlackMageContext ctx)
    {
        if (!ctx.AoeOrCleave)
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var effectiveMp = ctx.EffectiveIceMp;
        var iceReady = ctx.AoeIceReadyToLeave;

        if (!iceReady)
        {
            if (level < FlareStarLevel
                && gauge.UmbralIceStacks < ElementStackCap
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

        if (iceReady || (!ctx.PrecombatEngaging && (ctx.FightEnding || ctx.GcdDowntimeImminent)) || ctx.TransposePending)
        {
            // 2 目标顺劈在冰相补齐后若无织入槽（如刚硬读完冰四）：先打秽浊或冰悖论开 2 插槽零卡顿织入星灵移位，消除 600ms IdleOgcd 卡 GCD。
            if (!ctx.Aoe && ctx.Cleave2 && level >= FlareStarLevel && iceReady && ctx.ShouldAoETranspose
                && !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            {
                if (gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } cleavePoly && ctx.CanCast(cleavePoly))
                    return Hit(cleavePoly);
                if (level >= ParadoxLevel && gauge.IsParadoxActive && ctx.CanUse(Paradox))
                    return Hit(Paradox);
            }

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
            if (level >= FlareStarLevel)
            {
                if (gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } aoeCdPoly && ctx.CanCast(aoeCdPoly))
                    return Hit(aoeCdPoly);
                if (ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash
                    && ctx.DotRemainingMs <= 12_000
                    && ctx.ThunderAction is { } aoeCdTh && ctx.CanUse(aoeCdTh))
                    return Hit(aoeCdTh);
                if (gauge.IsParadoxActive && ctx.CircleHits <= 5 && ctx.CanUse(Paradox))
                    return Hit(Paradox);
                if (ctx.CanCast(Freeze))
                    return Hit(Freeze);
            }
            if (level >= HighFireIILevel && ctx.CanCast(HighFireII))
                return Hit(HighFireII);
            if (level < HighFireIILevel && level >= FireIILevel && ctx.CanCast(FireII))
                return Hit(FireII);
            if (ctx.PrecombatEngaging && iceReady && gauge.PolyglotStacks > 0
                && BlackMagePolicy.PolyglotFor(level, cleave2: true, ctx.Frame.AoeDisabled) is { } aoePoly
                && ctx.CanCast(aoePoly))
                return Hit(aoePoly);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 单体/低等级2目标灵极冰阶段。
    private static ResolverResult SingleIce(in BlackMageContext ctx)
    {
        if ((ctx.Aoe && ctx.Level >= FireIILevel) || (ctx.Cleave2 && ctx.Level >= FlareStarLevel))
            return ResolverResult.NoDecision;

        var level = ctx.Level;
        var gauge = ctx.Gauge;
        var effectiveMp = ctx.EffectiveIceMp;

        // 星灵进冰链路：优先以瞬发冰封 III 升到灵极冰 III，再进入常规冰四/冰悖论/星灵回火；缺少瞬发时退化为 UI1 硬读冰三，避免先打冰四。
        if (ctx.StarSpiritEntryActive && gauge.UmbralIceStacks < ElementStackCap)
        {
            if (!ctx.InstantReady
                && (PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
                    || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Triplecast.Key, 1_500)
                    || ctx.Ready(Swiftcast)
                    || ctx.Ready(Triplecast)))
            {
                return ResolverResult.NoDecision;
            }

            return ctx.CanCast(BlizzardIII) ? Hit(BlizzardIII) : ResolverResult.NoDecision;
        }

        if (ctx.TransposePending)
        {
            if (ctx.IsForecastWithTransposeLookahead)
            {
                if (ctx.Cleave2 && level >= FlareStarLevel && ctx.CanUse(Flare))
                    return Hit(Flare);
                if (ctx.Firestarter && level >= FireIIILevel && ctx.CanUse(FireIII))
                    return Hit(FireIII);
                if (!ctx.Firestarter && level >= ParadoxLevel && ctx.CanUse(Paradox))
                    return Hit(Paradox);
                if (level < FireIIILevel && level >= FireLevel && ctx.CanUse(Fire))
                    return Hit(Fire);
            }
            return ResolverResult.NoDecision;
        }

        // 魔泉将好迷你冰（UI1 跳过冰三+冰四）：优先打冰悖论，其次到期雷与通晓滚星灵移位/魔泉 CD。
        if (ctx.InBeforeManafontMiniIce)
        {
            if (level >= ParadoxLevel && gauge.IsParadoxActive && ctx.CanUse(Paradox))
                return Hit(Paradox);

            // 与能力技共用回火判定。没有织入槽时先用可用的填充，只有允许空插时才保留排队窗。
            var transpose = BlackMageOgcdRules.TransposeBeforeManafont(in ctx);
            var window = ctx.Frame.ExecutionWindow;
            if (transpose.Outcome == ResolverOutcome.Execute
                && (window.CanSubmitOgcd
                    || (transpose.Intent.OgcdWeavePolicy >= OgcdWeavePolicy.AllowIdle && (window.CanSubmitIdleOgcd || window.GcdRemainingMs is > 0))))
                return ResolverResult.NoDecision;

            if (ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash
                && ctx.DotRemainingMs <= 10_000
                && ctx.ThunderAction is { } miniTh && ctx.CanUse(miniTh))
                return Hit(miniTh);

            if (gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } miniPoly && ctx.CanCast(miniPoly))
                return Hit(miniPoly);

            // 星灵移位虽已转好，魔泉未到衔接窗口且没有填充时，继续下方常规冰相。
        }

        if (!ctx.IceReadyToLeave)
        {
            if (level >= BlizzardIVLevel)
            {
                var mini = ctx.MiniState;
                // UI1/UI2 必须先打冰三升满 UI3，再打冰四回满 10000 MP + 3 灵极心；若无瞬发但手握冰悖论且即刻/三连就绪，先打冰悖论开织入槽。
                if (gauge.UmbralIceStacks < ElementStackCap)
                {
                    if (!ctx.InstantReady
                        && level >= ParadoxLevel
                        && gauge.IsParadoxActive
                        && ((level >= SwiftcastLevel && ctx.Ready(Swiftcast))
                            || (level >= TriplecastLevel && ctx.Ready(Triplecast)))
                        && ctx.CanUse(Paradox))
                        return Hit(Paradox);

                    if (ctx.CanCast(BlizzardIII))
                        return Hit(BlizzardIII);
                }

                if (((!ctx.IceHeartsPending && gauge.UmbralHearts < UmbralHeartCap)
                        || (!ctx.IceMpPending && effectiveMp < 9_000))
                    && !BlackMageMicroRollout.ShouldPreferIceParadoxForWindowEnd(in mini, mini.BlizzardIVCastMs)
                    && ctx.CanCast(BlizzardIV))
                    return Hit(BlizzardIV);
            }
            else
            {
                if (gauge.UmbralIceStacks < ElementStackCap && level >= BlizzardIIILevel && ctx.CanCast(BlizzardIII))
                    return Hit(BlizzardIII);
                if (level >= BlizzardIIILevel && gauge.UmbralIceStacks >= ElementStackCap
                    && ctx.InstantReady && ctx.CanCast(BlizzardIII))
                    return Hit(BlizzardIII);
                if (!ctx.Forecast
                    && level >= BlizzardIIILevel
                    && ctx.Frame.ExecutionWindow.GcdRemainingMs is > 0
                    && BlackMageOgcdRules.CanUseSwiftcastIceBlizzardIII(in ctx))
                    return ResolverResult.NoDecision;
                if (!ctx.PrecombatEngaging && effectiveMp < 9_000 && ctx.CanCast(Blizzard))
                    return Hit(Blizzard);
            }
        }

        // 2 目标顺劈在冰相补齐后若无织入槽（刚硬读完 B4）：先打秽浊或冰悖论开 2 插槽零卡顿织入星灵移位，消除 600ms IdleOgcd 卡 GCD。
        if (ctx.Cleave2 && !ctx.Aoe && level >= FlareStarLevel && ctx.IceReadyToLeave && ctx.ShouldAoETranspose
            && !ctx.Frame.ExecutionWindow.CanSubmitOgcd)
        {
            if (gauge.PolyglotStacks > 0 && ctx.PolyglotAction is { } cleavePoly && ctx.CanCast(cleavePoly))
                return Hit(cleavePoly);
            if (level >= ParadoxLevel && gauge.IsParadoxActive && ctx.CanUse(Paradox))
                return Hit(Paradox);
        }

        if (level >= ParadoxLevel && gauge.IsParadoxActive
            && !(ctx.Cleave2 && level >= FlareStarLevel && ctx.ShouldAoETranspose && ctx.Frame.ExecutionWindow.CanSubmitOgcd)
            && ctx.CanUse(Paradox))
            return Hit(Paradox);

        if (ctx.IceReadyToLeave || (!ctx.PrecombatEngaging && (ctx.FightEnding || ctx.GcdDowntimeImminent)))
        {
            if (ctx.Cleave2 && ctx.ShouldAoETranspose)
                return ctx.IsForecastWithTransposeLookahead && ctx.CanUse(Flare) ? Hit(Flare) : ResolverResult.NoDecision;

            if (ctx.ShouldTransposeIceExitWithoutFirestarter)
                return ctx.IsForecastWithTransposeLookahead && ctx.CanUse(Paradox) ? Hit(Paradox) : ResolverResult.NoDecision;

            // 持火苗且冰相刚硬读完冰四（如移动导致冰悖论先打）：优先以到期雷/通晓开零卡顿星灵移位插槽，否则留窗让星灵移位切 AF1 打 1.4x 火苗爆炎（+196p）。
            if (ctx.ShouldTransposeIceExitWithFirestarter)
            {
                if (ctx.IsForecastWithTransposeLookahead)
                    return ctx.CanUse(FireIII) ? Hit(FireIII) : ResolverResult.NoDecision;

                if (!ctx.Frame.ExecutionWindow.CanSubmitOgcd && ctx.HasZeroClipFirestarterTransposeFiller)
                {
                    if (ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash
                        && ctx.DotRemainingMs <= 6_000
                        && ctx.ThunderAction is { } iceExitTh && ctx.CanUse(iceExitTh))
                        return Hit(iceExitTh);
                    var iceExitPolyFloor = Math.Max(ctx.TrackerSnapshot.TurretLease.CachedPolyFloor, ctx.SavePolyglotEnabled ? 1 : 0);
                    if (gauge.PolyglotStacks > Math.Max(0, iceExitPolyFloor)
                        && ctx.PolyglotAction is { } iceExitPoly && ctx.CanCast(iceExitPoly))
                        return Hit(iceExitPoly);
                }

                return ResolverResult.NoDecision;
            }

            // 冰四刚出手、3 灵极心/满蓝尚未从服务端回包确认时：优先以零卡顿瞬发填充（到期雷苗/非保底异言）
            // 给服务端确认并开星灵移位插槽，否则在 GcdRemainingMs > 0 时等待确认（0ms 损失，避免 0.7x UI3 火三提前锁进 450ms 原生队列）。
            var pendingTransposeExit = !ctx.Forecast
                && !ctx.PrecombatEngaging
                && !ctx.AoeOrCleave
                && !ctx.Firestarter
                && level >= ParadoxLevel
                && level >= TransposeLevel
                && gauge.UmbralIceStacks >= ElementStackCap
                && !gauge.IsParadoxActive
                && (ctx.IceHeartsPending || ctx.IceMpPending)
                && !ctx.FightEnding
                && !ctx.GcdDowntimeImminent
                && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Transpose.Key, BlackMageTrackerSnapshot.TransposeEffectGraceMs)
                && BlackMagePolicy.Ready(ctx.Frame, Transpose);
            if (pendingTransposeExit)
            {
                if (ctx.Thunderhead && !ctx.DotBlacklisted && !ctx.SkipDotForDyingTrash
                    && ctx.DotRemainingMs <= 6_000
                    && ctx.ThunderAction is { } pendingTh && ctx.CanUse(pendingTh))
                    return Hit(pendingTh);

                if (!ctx.SavePolyglotEnabled)
                {
                    var pendingPolyFloor = Math.Max(1, ctx.TrackerSnapshot.TurretLease.CachedPolyFloor);
                    if (gauge.PolyglotStacks > pendingPolyFloor
                        && ctx.PolyglotAction is { } pendingPoly && ctx.CanCast(pendingPoly))
                        return Hit(pendingPoly);
                }

                if (ctx.Frame.ExecutionWindow.GcdRemainingMs is > 0)
                    return ResolverResult.NoDecision;
            }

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
        if (level is >= FireIILevel and < BlizzardIIILevel && mp < BlizzardIIMpCost)
            return mp >= BlizzardMpCost && ctx.CanCast(Blizzard) ? Hit(Blizzard) : ResolverResult.NoDecision;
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

    private static ResolverResult MovementDespair(in BlackMageContext ctx)
    {
        if (ctx.IsForecastLosslessInstant
            || ctx.Level < FlareStarLevel
            || !ctx.Gauge.InAstralFire
            || ctx.AoeOrCleave
            || ctx.PreserveFireMp
            || ctx.Mp is not { } mp
            || mp < DespairMinMp)
        {
            return ResolverResult.NoDecision;
        }

        var fireTailOrMaxSoul = mp < ctx.NextFireIVCost || ctx.Gauge.AstralSoulStacks >= AstralSoulCap;
        return fireTailOrMaxSoul && ctx.CanCast(Despair)
            ? Hit(Despair)
            : ResolverResult.NoDecision;
    }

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

        if (!ctx.PreserveFireMp
            && !(ctx.Gauge.InUmbralIce && !ctx.IceReadyToLeave)
            && !BlackMageOgcdRules.ShouldYieldScatheForMovementInstant(in ctx)
            && ctx.Level >= ScatheLevel
            && ctx.Mp >= ScatheMpCost
            && ctx.CanUse(Scathe))
            return Hit(Scathe);

        return ResolverResult.NoDecision;
    }

    private static bool IsDelayingFlareStarSafe(in BlackMageContext ctx, in BlackMageMiniState mini)
    {
        var gcdsToFs = (AstralSoulCap - ctx.Gauge.AstralSoulStacks) + 1;
        var buffLeftMs = ctx.RaidBuffLeftMs;
        if (buffLeftMs > 0
            && buffLeftMs >= gcdsToFs * (long)ctx.GcdMs
            && buffLeftMs < (gcdsToFs + 1) * (long)ctx.GcdMs)
            return false;

        return mini.WindowRemainingMs == long.MaxValue
            || mini.WindowRemainingMs >= (gcdsToFs + 1) * (long)ctx.GcdMs + 500;
    }

    private static ResolverResult SelfGcd(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key, ActionTarget.Self);
    private static ResolverResult Hit(ActionCatalogEntry action) => IntentBuild.Gcd(action.Key);
}
