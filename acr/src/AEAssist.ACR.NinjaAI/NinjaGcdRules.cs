using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Ninja.NinjaActions;
using static AEAssist4.Jobs.Ninja.NinjaJobFacts;

namespace AEAssist.ACR.NinjaAI;

/// <summary>忍者 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配且无副作用）。</summary>
internal static class NinjaGcdRules
{
    private const long ProcMarginMs = 250;
    private const long PrePullMudraLeadMs = 3_500;
    private const long PrePullSuitonReleaseMs = 1_300;
    private const byte MeleeComboMasteryLevel = 94;
    private const uint RabbitMediumId = 2272;

    private static readonly PriorityRule<NinjaGcdContext>[] TenChiJinRules =
    [
        new("nin.gcd.ten-chi-jin", GcdTenChiJin),
    ];

    private static readonly PriorityRule<NinjaGcdContext>[] ActiveMudraRules =
    [
        new("nin.gcd.continue-mudra", GcdContinueMudra),
        new("nin.gcd.kassatsu-mudra", GcdKassatsuMudra),
    ];

    private static readonly PriorityRule<NinjaGcdContext>[] BurstFinisherRules =
    [
        new("nin.gcd.urgent-raiju", GcdUrgentRaiju),
        new("nin.gcd.phantom-kamaitachi", GcdPhantomKamaitachi),
    ];

    private static readonly PriorityRule<NinjaGcdContext>[] MudraStartRules =
    [
        new("nin.gcd.mudra-start", GcdMudraStart),
    ];

    private static readonly PriorityRule<NinjaGcdContext>[] ComboAndRangedRules =
    [
        new("nin.gcd.raiju", GcdRaiju),
        new("nin.gcd.combo", GcdCombo),
        new("nin.gcd.throwing-dagger", GcdThrowingDagger),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    public static readonly PriorityPhase<NinjaGcdContext>[] Phases =
    [
        PriorityPhase<NinjaGcdContext>.Rule(
            "nin.gcd.prepull-suiton",
            GcdPrePullSuiton,
            guard: static (in NinjaGcdContext ctx) => ctx.IsPrePullOrPrecombat),
        PriorityPhase<NinjaGcdContext>.Table(
            guard: static (in NinjaGcdContext ctx) => ctx.IsCombatPhase && ctx.HasTenChiJin,
            TenChiJinRules),
        PriorityPhase<NinjaGcdContext>.Table(
            guard: static (in NinjaGcdContext ctx) =>
                ctx.IsCombatPhase && !ctx.HasTenChiJin && !ctx.IsTenChiJinPending && (ctx.HasMudraOrPending || ctx.Kassatsu > 0),
            ActiveMudraRules),
        PriorityPhase<NinjaGcdContext>.Rule(
            "nin.gcd.residual-override",
            NinjaResidualOverride.EvaluateGcd,
            guard: static (in NinjaGcdContext ctx) => NinjaResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<NinjaGcdContext>.Table(
            guard: static (in NinjaGcdContext ctx) => ctx.IsCombatPhase && !ctx.IsNinjutsuLocked,
            BurstFinisherRules),
        PriorityPhase<NinjaGcdContext>.Table(
            guard: static (in NinjaGcdContext ctx) => ctx.IsCombatPhase && !ctx.IsNinjutsuLocked && ctx.Level >= NinjutsuLevel,
            MudraStartRules),
        PriorityPhase<NinjaGcdContext>.Table(
            guard: static (in NinjaGcdContext ctx) => ctx.IsCombatPhase && !ctx.IsNinjutsuLocked,
            ComboAndRangedRules),
    ];

    private static bool IsResidualGcdEnabled(in NinjaGcdContext ctx) =>
        !ctx.Forecast
        && ctx.IsCombatPhase
        && !ctx.IsNinjutsuLocked
        && ctx.Level >= MaxLevel
        && ctx.SelfHits <= 1
        && ctx.TargetAoeHits <= 1
        && !ctx.Frame.BurstDisabled
        && !ctx.DumpBeforeFightEnd
        && ctx.Target is { } resTarget
        && (resTarget.IsDummy == true || !ctx.Pack.IsDungeonTrash);

    /// <summary>按分层优先级阶段求值忍者 GCD 动作并输出命中规则标识（纯函数，不改写追踪器状态）。</summary>
    public static ResolverResult Evaluate(in NinjaGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<NinjaGcdContext>(Phases, in ctx, out matchedRuleId);

    /// <summary>由外层提交阶段调用：根据命中规则与决策结果纯推导新开启的结印意图。</summary>
    internal static MudraGoal ResolveStartedMudraGoal(
        in NinjaGcdContext ctx,
        string? matchedRuleId,
        in ResolverResult result)
    {
        if (result.Outcome != ResolverOutcome.Execute)
            return MudraGoal.None;

        return matchedRuleId switch
        {
            "nin.gcd.prepull-suiton" when !ctx.HasMudraOrPending => MudraGoal.Suiton,
            "nin.gcd.kassatsu-mudra" => ChooseKassatsuGoal(ctx.Frame, ctx.Level, ctx.TargetAoeHits),
            "nin.gcd.mudra-start" when TryResolveMudraStartGoal(in ctx, out var goal) => goal,
            "nin.gcd.residual-override" => NinjaResidualOverride.ResolveMatchedMudraGoal(in ctx, matchedRuleId, in result),
            _ => MudraGoal.None,
        };
    }

    // 0. 倒计时预备水遁开怪：仅在启用倒计时开关且面对首领/训练假人时于开怪前结印释放。
    private static ResolverResult GcdPrePullSuiton(in NinjaGcdContext ctx)
    {
        if (ctx.Forecast)
            return ResolverResult.NoDecision;

        if (ctx.PrePullCountdown is { } countdown)
        {
            if (!TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target))
            {
                return ResolverResult.NoDecision;
            }

            if (ctx.HasMudraOrPending)
            {
                return ContinuePrePullSuiton(
                    ctx.Frame,
                    ctx.Level,
                    ctx.Target,
                    ctx.Distance,
                    ctx.Hostile,
                    ctx.Tracker.MudraGoal,
                    countdown);
            }

            if (countdown <= PrePullMudraLeadMs
                && ctx.Target is { } prePullTarget
                && TargetQuery.CanReach(ctx.Frame, Ninjutsu.Key, prePullTarget.ObjectId, ctx.Distance is <= RangedReach)
                && ctx.Frame.ExecutionWindow.AnimationLockRemainingMs is not > 0
                && HasSuitonUnlocked(ctx.Frame, ctx.Level)
                && !ctx.HasShadowWalker
                && !ctx.HasTenChiJin
                && !ctx.IsTenChiJinPending
                && NinjaPolicy.Ready(ctx.Frame, Ten))
            {
                return LocalGcd(Ten, ActionTarget.Self, prePull: true);
            }

            return ResolverResult.NoDecision;
        }

        if (ctx.Tracker.MudraGoal == MudraGoal.Suiton
            && ctx.Tracker.LastPrePullCountdownMs is <= NinjaTracker.CountdownCancelThresholdMs
            && ctx.HasMudraOrPending
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target))
        {
            return ContinuePrePullSuiton(
                ctx.Frame,
                ctx.Level,
                ctx.Target,
                ctx.Distance,
                ctx.Hostile,
                ctx.Tracker.MudraGoal,
                0);
        }

        return ResolverResult.NoDecision;
    }

    // 1. 天地人连发阶段：严格按 1 -> 2 -> 3 步完成，绝不穿插其他技能打断。
    private static ResolverResult GcdTenChiJin(in NinjaGcdContext ctx)
    {
        if (!ctx.HasTenChiJin)
            return ResolverResult.NoDecision;

        return PickTenChiJinStep(
            ctx.Frame,
            ctx.Target,
            ctx.Distance,
            ctx.SelfHits,
            ctx.TargetAoeHits,
            ctx.Hostile,
            ctx.DotonStationaryOk,
            ctx.Forecast);
    }

    // 2. 已进入结印状态：必须完成当前忍术手势并施放忍术。
    private static ResolverResult GcdContinueMudra(in NinjaGcdContext ctx)
    {
        if (ctx.HasTenChiJin || ctx.IsTenChiJinPending || !ctx.HasMudraOrPending)
            return ResolverResult.NoDecision;

        return ContinueMudra(
            ctx.Frame,
            ctx.Level,
            ctx.Target,
            ctx.Distance,
            ctx.SelfHits,
            ctx.TargetAoeHits,
            ctx.DotonStationaryOk,
            ctx.Hostile,
            ctx.FightRemainingMs,
            ctx.Tracker.MudraGoal,
            ctx.Forecast);
    }

    // 3. 生杀予夺期间优先打出强化忍术（冰晶乱流/劫火灭却）。
    private static ResolverResult GcdKassatsuMudra(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked || ctx.Kassatsu <= 0 || !NinjaPolicy.Ready(ctx.Frame, Ten, ctx.Forecast))
            return ResolverResult.NoDecision;

        var goal = ChooseKassatsuGoal(ctx.Frame, ctx.Level, ctx.TargetAoeHits);
        if (CanStartGoal(ctx.Frame, goal, ctx.Target, ctx.Distance, ctx.SelfHits))
            return TryStartMudra(ctx.Frame, goal, ctx.Forecast);

        return ResolverResult.NoDecision;
    }

    // 4. 满层月影雷兽或临期预备：优先消耗以防与下一发雷遁互相覆盖。
    private static ResolverResult GcdUrgentRaiju(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked || ctx.RaijuStacks == 0)
            return ResolverResult.NoDecision;

        var urgentRaiju = ctx.RaijuRemaining <= 2 * ctx.GcdMs + ProcMarginMs
            || ctx.RaijuStacks >= 3
            || ctx.DowntimeSoon
            || ctx.DumpBeforeFightEnd;
        if ((urgentRaiju || (ctx.InBurst && ctx.Kassatsu == 0))
            && TryPickRaiju(in ctx, out var raijuResult))
        {
            return raijuResult;
        }

        return ResolverResult.NoDecision;
    }

    // 5. 残影镰鼬：爆发期内或临期倾泻（含 +10 忍气，不破坏普通连击；起手对齐 FFLogs 残影镰鼬后织入百雷铳）。
    private static ResolverResult GcdPhantomKamaitachi(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked)
            return ResolverResult.NoDecision;

        if (ctx.KamaitachiRemaining > 0
            && (ctx.InBurst
                || ctx.KamaitachiRemaining <= 2 * ctx.GcdMs + ProcMarginMs
                || ctx.DowntimeSoon
                || ctx.DumpBeforeFightEnd
                || (!ctx.WithinMeleeRange && !NinjaPolicy.CanReach(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange))
                || (!ctx.ExpectedSoon
                    && !ctx.BurstClock.CanCarry(ctx.KamaitachiRemaining, ctx.GcdMs)
                    && ctx.KamaitachiRemaining <= 12_000
                    && ctx.Ninki <= NinkiCap - 10))
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, PhantomKamaitachi, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast))
        {
            return IntentBuild.Gcd(PhantomKamaitachi.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 忍术结印决策：水遁预备百雷铳、多目标土遁/火遁、或防充能溢出/爆发期雷遁。
    private static ResolverResult GcdMudraStart(in NinjaGcdContext ctx)
    {
        if (TryResolveMudraStartGoal(in ctx, out var goal))
            return TryStartMudra(ctx.Frame, goal, ctx.Forecast);

        return ResolverResult.NoDecision;
    }

    private static bool TryResolveMudraStartGoal(in NinjaGcdContext ctx, out MudraGoal goal)
    {
        goal = MudraGoal.None;
        if (ctx.IsNinjutsuLocked || ctx.IsKassatsuPending || ctx.Level < NinjutsuLevel || !NinjaPolicy.Ready(ctx.Frame, Ten, ctx.Forecast))
            return false;

        var mudraState = FrameQuery.Action(ctx.Frame, Ten.Key);
        var effectiveKunaiWait = ctx.EffectiveKunaiWaitMs;
        var mudraCharges = mudraState?.CurrentCharges ?? 0;
        var mudraNextChargeMs = mudraState?.NextChargeRemainingMs ?? 0L;
        var canSuiton = HasSuitonUnlocked(ctx.Frame, ctx.Level);
        var hasKnownFightEnd = ctx.FightRemainingMs < long.MaxValue;
        var allowKunaiTarget = !ctx.Pack.IsDungeonTrash || ctx.CanUseKunaiInTrash;
        var preferHutonForShadowWalker = !ctx.Frame.AoeDisabled && ctx.TargetAoeHits >= 3;
        var suitonPreventsCap = hasKnownFightEnd
            && !ctx.Frame.BurstDisabled
            && !ctx.TrashDyingSave
            && allowKunaiTarget
            && canSuiton
            && ctx.ShadowWalker == 0
            && !NinjaPolicy.HasStatus(ctx.Frame, HideStatus)
            && mudraCharges == 1
            && effectiveKunaiWait > NinjaPolicy.SuitonPrepLeadMs
            && (effectiveKunaiWait - NinjaPolicy.SuitonPrepLeadMs) + ctx.GcdMs < mudraNextChargeMs;
        var nearCapHorizon = hasKnownFightEnd ? ctx.GcdMs + 1_500 : 2L * ctx.GcdMs + 1_500;
        var nearCap = !suitonPreventsCap && NinjaPolicy.NearChargeCap(mudraState, nearCapHorizon);
        var needShadowWalkerForKunai = !ctx.Frame.BurstDisabled
            && !ctx.TrashDyingSave
            && allowKunaiTarget
            && !ctx.IsDyingNonBossTarget
            && canSuiton
            && ctx.ShadowWalker == 0
            && !NinjaPolicy.HasStatus(ctx.Frame, HideStatus)
            && effectiveKunaiWait <= NinjaPolicy.SuitonPrepLeadMs
            && ctx.FightRemainingMs > 10_000
            && !ctx.DowntimeSoon;

        if (needShadowWalkerForKunai)
        {
            var shadowWalkerGoal = preferHutonForShadowWalker ? MudraGoal.Huton : MudraGoal.Suiton;
            if (CanStartGoal(ctx.Frame, shadowWalkerGoal, ctx.Target, ctx.Distance, ctx.SelfHits))
            {
                goal = shadowWalkerGoal;
                return true;
            }
        }

        var mini = ctx.BuildMiniState(mudraState);
        var nextAfterSpendMs = mudraState switch
        {
            { CurrentCharges: 0, CooldownRemainingMs: { } readyIn } => Math.Max(0, readyIn) + MudraRecastMs,
            { CurrentCharges: 1, MaximumCharges: > 1, NextChargeRemainingMs: { } next } => next,
            { MaximumCharges: <= 1 } => MudraRecastMs,
            _ => 0,
        };
        // 只剩可用一层（含预输入队列中即将就绪的第一层）且下一层赶不上百雷铳时，留给水遁，不提前打空。
        var reserveSuiton = canSuiton && NinjaMicroRollout.ShouldReserveLastMudraForSuiton(in mini, nextAfterSpendMs, nearCap);
        var potionActiveOrReady = FrameQuery.ActionReady(ctx.Frame, Potion.Key)
            || NinjaPolicy.HasStatus(ctx.Frame, BurstPotionGuard.MedicatedStatusId);
        var burst = ctx.BurstClock;
        var holdMudraForPotionOpener = !nearCap
            && !ctx.InBurst
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon
            && !burst.HasOpenedBurst
            && ctx.ShadowWalker > 0
            && ctx.Frame.AutoPotionEnabled
            && potionActiveOrReady
            && TargetQuery.IsBossOrHighEndTarget(ctx.Frame, ctx.Target)
            && (ctx.Frame.AoeDisabled || ctx.TargetAoeHits < 3)
            && (burst.ExpectedInMs is > 0 and <= 15_000 || ctx.DokumoriCd <= 2 * ctx.GcdMs || effectiveKunaiWait <= 2 * ctx.GcdMs);
        var holdMudraForBurst = holdMudraForPotionOpener
            || NinjaMicroRollout.ShouldHoldMudraForBurst(
                in mini,
                nearCap,
                ctx.TargetAoeHits,
                ctx.Frame.AoeDisabled,
                ctx.Timeline is { HasBurstWindows: true },
                burst.HasOpenedBurst);
        var isAreaMudra = !ctx.Frame.AoeDisabled && ctx.TargetAoeHits >= 3;
        var hasMultiChargePool = hasKnownFightEnd
            && (mudraState?.MaximumCharges ?? 1) >= 2
            && ctx.Level >= TrickAttackLevel
            && !ctx.Frame.BurstDisabled
            && !ctx.TrashDyingSave;
        var waitForKunaiMudra = ctx.WaitForKunaiHead && !nearCap && !isAreaMudra;
        var expectedHold = ctx.ExpectedSoon && !isAreaMudra && (burst.HasOpenedBurst || holdMudraForPotionOpener);
        // 双充能结印在近战平伤期蓄层至临满再泄：既将双雷遁+月影雷兽集中送入每轮 1m/2m 百雷铳爆发窗，也为拉远脱离储备高威远程手段。
        var shouldSpendMudra = !holdMudraForBurst
            && !waitForKunaiMudra
            && (ctx.InBurst
                || nearCap
                || isAreaMudra
                || ctx.DumpBeforeFightEnd
                || ctx.DowntimeSoon
                || (!ctx.WithinMeleeRange && !mini.MeleeReachable && ctx.RaijuStacks < 3)
                || (!hasMultiChargePool
                    && !expectedHold
                    && (ctx.ShadowWalker > 0 || effectiveKunaiWait > NinjaPolicy.SuitonPrepLeadMs || ctx.Frame.BurstDisabled)
                    && ctx.RaijuStacks < 3));

        if (shouldSpendMudra && (!reserveSuiton || isAreaMudra || ctx.DumpBeforeFightEnd))
        {
            var needHutonForTrashMeisui = ctx.Pack.IsDungeonTrash
                && !ctx.Frame.BurstDisabled
                && !ctx.HoldLongTrashBurst
                && !ctx.IsDyingNonBossTarget
                && ctx.Level >= MeisuiLevel
                && canSuiton
                && ctx.ShadowWalker == 0
                && !NinjaPolicy.HasStatus(ctx.Frame, HideStatus)
                && (!allowKunaiTarget || ctx.KunaiCd > 14_000)
                && ctx.MeisuiCd <= 3_000
                && ctx.Ninki <= NinkiCap - 50
                && ctx.FightRemainingMs > 10_000
                && !ctx.DowntimeSoon;
            var standardGoal = ChooseStandardMudraGoal(
                ctx.Frame,
                ctx.Level,
                ctx.SelfHits,
                ctx.TargetAoeHits,
                ctx.DotonStationaryOk,
                ctx.FightRemainingMs,
                ctx.DowntimeInMs,
                needHutonForTrashMeisui);
            if (standardGoal != MudraGoal.None
                && CanStartGoal(ctx.Frame, standardGoal, ctx.Target, ctx.Distance, ctx.SelfHits))
            {
                goal = standardGoal;
                return true;
            }
        }

        return false;
    }

    // 7. 近身战技会清空全部雷兽预备。忍术与镰鼬之后、普通连击之前必须先用雷兽。
    private static ResolverResult GcdRaiju(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked || ctx.RaijuStacks == 0)
            return ResolverResult.NoDecision;

        return TryPickRaiju(in ctx, out var regularRaiju)
            ? regularRaiju
            : ResolverResult.NoDecision;
    }

    // 8. 基础连击：按等级和土遁追加攻击选择单体或范围。
    private static ResolverResult GcdCombo(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked)
            return ResolverResult.NoDecision;

        var comboAction = PickCombo(in ctx);
        return comboAction is { } selectedCombo
            ? NinjaPolicy.WeaponSkill(selectedCombo, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 9. 远离近战且无忍术/雷兽/镰鼬可用时以飞刀保持 GCD 运转。
    private static ResolverResult GcdThrowingDagger(in NinjaGcdContext ctx)
    {
        if (ctx.IsNinjutsuLocked || !ctx.AllowLowPotencyRangedFiller)
            return ResolverResult.NoDecision;

        return NinjaPolicy.ReadyOnTarget(ctx.Frame, ThrowingDagger, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast)
            ? IntentBuild.Gcd(ThrowingDagger.Key, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult ContinuePrePullSuiton(
        ICombatFrame frame,
        byte level,
        EntitySnapshot? target,
        float? distance,
        ActionTarget hostile,
        MudraGoal currentGoal,
        long countdown)
    {
        if (!HasSuitonUnlocked(frame, level) || currentGoal != MudraGoal.Suiton)
            return ResolverResult.NoDecision;

        return ResolveMudra(frame, MudraGoal.Suiton, target, distance, hostile, countdown);
    }

    internal static ResolverResult TryStartMudra(ICombatFrame frame, MudraGoal goal, bool forecast)
    {
        var firstMudra = goal is MudraGoal.Katon or MudraGoal.Goka or MudraGoal.Huton ? Chi : Ten;
        if (!NinjaPolicy.Ready(frame, firstMudra, forecast)
            || (!forecast && frame.ExecutionWindow.AnimationLockRemainingMs is > 0))
        {
            return ResolverResult.NoDecision;
        }

        return LocalGcd(firstMudra, ActionTarget.Self);
    }

    private static ResolverResult ContinueMudra(
        ICombatFrame frame,
        byte level,
        EntitySnapshot? target,
        float? distance,
        int selfHits,
        int targetAoeHits,
        bool dotonStationaryOk,
        ActionTarget hostile,
        long fightRemainingMs,
        MudraGoal trackedGoal,
        bool forecast)
    {
        var goal = trackedGoal != MudraGoal.None
            ? trackedGoal
            : NinjaPolicy.HasStatus(frame, KassatsuStatus)
                ? ChooseKassatsuGoal(frame, level, targetAoeHits)
                : ChooseStandardMudraGoal(frame, level, selfHits, targetAoeHits, dotonStationaryOk, fightRemainingMs, long.MaxValue);

        return ResolveMudra(frame, goal, target, distance, hostile, forecast: forecast);
    }

    private static ResolverResult ResolveMudra(
        ICombatFrame frame,
        MudraGoal goal,
        EntitySnapshot? target,
        float? distance,
        ActionTarget hostile,
        long? countdown = null,
        bool forecast = false)
    {
        // 真机 496 从低位开始每两位一印；结合本地派发（900ms 回滚窗）推进手势，并在变兔子时立即清兔避免 6 秒卡死。
        var seals = NinjaPolicy.PredictMudraSeals(frame, out var realSeals, out _, out var hasPendingNinjutsu);
        var resolved = FrameQuery.Action(frame, Ninjutsu.Key)?.ResolvedId;
        var current = seals switch
        {
            1 or 2 or 3 => FumaShurikenId,
            6 or 7 => NinjaPolicy.HasStatus(frame, KassatsuStatus) && goal == MudraGoal.Goka ? GokaMekkyakuId : KatonId,
            9 or 11 => RaitonId,
            13 or 14 => NinjaPolicy.HasStatus(frame, KassatsuStatus) && goal == MudraGoal.Hyosho ? HyoshoRanryuId : HyotonId,
            30 or 27 => HutonId,
            45 or 39 => DotonId,
            57 or 54 => SuitonId,
            _ => 0u
        };
        if (NinjaPolicy.HasStatus(frame, MudraStatus) && (current == 0 || resolved == RabbitMediumId))
        {
            return hasPendingNinjutsu
                ? ResolverResult.NoDecision
                : TryClearRabbitNinjutsu(frame, target, distance, hostile, resolved, countdown, forecast);
        }

        if (current == 0)
            return ResolverResult.NoDecision;

        ActionCatalogEntry? next = (seals, goal) switch
        {
            (1, MudraGoal.Suiton or MudraGoal.Raiton) => Chi,
            (1, MudraGoal.Doton or MudraGoal.Hyosho) => Jin,
            (2, MudraGoal.Katon or MudraGoal.Goka) => Ten,
            (2, MudraGoal.Huton) => Jin,
            (3, MudraGoal.Huton) => Chi,
            (9, MudraGoal.Suiton) => Jin,
            (11, MudraGoal.Huton) => Ten,
            (13, MudraGoal.Doton) => Chi,
            (14, MudraGoal.Huton) => Ten,
            _ => null
        };
        if (next is { } seal)
        {
            if (IsSealUnlocked(frame, seal))
            {
                if (NinjaPolicy.Ready(frame, seal, forecast))
                    return LocalGcd(seal, ActionTarget.Self, prePull: countdown > 0);
                if (!IsSealBlockedInReadyMudra(frame, seal, realSeals, seals, hasPendingNinjutsu, forecast))
                    return ResolverResult.NoDecision;
            }
            // 下一手印未解锁（如未做地/人印职业任务，或宿主误报已解锁但空窗仍不可用）：立即回退释放当前已成形的有效忍术，避免在结印态干等 6 秒超时。
        }

        if (hasPendingNinjutsu
            || !NinjaPolicy.HasStatus(frame, MudraStatus)
            || realSeals != seals
            || (resolved != Ninjutsu.CanonicalId && resolved != current))
        {
            return ResolverResult.NoDecision;
        }

        if (countdown is { } remaining && (remaining > PrePullSuitonReleaseMs || current != SuitonId))
            return ResolverResult.NoDecision;
        if (current == DotonId)
            return NinjaPolicy.Ready(frame, Ninjutsu, forecast) ? IntentBuild.Gcd(Ninjutsu.Key, ActionTarget.Self) : ResolverResult.NoDecision;
        var range = current is FumaShurikenId or HyoshoRanryuId ? NinjutsuLongReach : RangedReach;
        return NinjaPolicy.ReadyOnTarget(frame, Ninjutsu, target, distance <= range, forecast)
            ? IntentBuild.Gcd(Ninjutsu.Key, hostile, prePull: countdown > 0)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult TryClearRabbitNinjutsu(
        ICombatFrame frame,
        EntitySnapshot? target,
        float? distance,
        ActionTarget hostile,
        uint? resolved,
        long? countdown,
        bool forecast)
    {
        var state = FrameQuery.Action(frame, Ninjutsu.Key);
        if (resolved == RabbitMediumId)
        {
            var rabbitReady = ActionReadyQuery.TryReadyResolved(state, Ninjutsu, frame.AoeDisabled, out _)
                || (forecast && ActionReadyQuery.TryReadyByResolved(state, Ninjutsu,
                    Math.Max(0, frame.ExecutionWindow.GcdRemainingMs ?? 0), frame.AoeDisabled, out _));
            return rabbitReady
                ? IntentBuild.Gcd(Ninjutsu.Key, ActionTarget.Self, prePull: countdown > 0)
                : ResolverResult.NoDecision;
        }

        if (!NinjaPolicy.Ready(frame, Ninjutsu, forecast))
            return ResolverResult.NoDecision;

        if (target is not null && NinjaPolicy.CanReach(frame, Ninjutsu, target, distance <= NinjutsuLongReach))
            return IntentBuild.Gcd(Ninjutsu.Key, hostile, prePull: countdown > 0);

        return resolved == Ninjutsu.CanonicalId
            ? IntentBuild.Gcd(Ninjutsu.Key, ActionTarget.Self, prePull: countdown > 0)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult LocalGcd(in ActionCatalogEntry action, ActionTarget target, bool prePull = false)
    {
        var gcd = IntentBuild.Gcd(action.Key, target, prePull);
        return ResolverResult.Execute(gcd.Intent with { ConfirmPolicy = ConfirmPolicy.LocalDispatch });
    }

    private static bool IsSealUnlocked(ICombatFrame frame, in ActionCatalogEntry seal)
    {
        var state = FrameQuery.Action(frame, seal.Key);
        if (!ActionReadyQuery.TryUnlockedResolved(state, out _))
            return false;

        // 未进入结印/天地人且天之印当下可直接施放时，地/人印与天之印共享同一套无目标无资源前置；
        // 若此时目标印位被客户端判为不可用（如未完成 35/45 级职业任务但宿主未识别 UnlockLink），按未解锁降级。
        if (!NinjaPolicy.IsMudraOrTcjLocked(frame)
            && FrameQuery.Action(frame, Ten.Key) is { Availability: Availability.Available, IsUnlocked: true, IsUsable: true }
            && state is { IsUsable: false })
        {
            return false;
        }

        return true;
    }

    private static bool IsSealBlockedInReadyMudra(
        ICombatFrame frame,
        in ActionCatalogEntry seal,
        byte realSeals,
        byte predictedSeals,
        bool hasPendingNinjutsu,
        bool forecast) =>
        !forecast
        && !hasPendingNinjutsu
        && NinjaPolicy.HasStatus(frame, MudraStatus)
        && realSeals == predictedSeals
        && frame.ExecutionWindow.GcdRemainingMs is null or <= 0
        && frame.ExecutionWindow.AnimationLockRemainingMs is null or <= 0
        && FrameQuery.Action(frame, seal.Key) is { Availability: Availability.Available, IsUsable: false };

    private static bool HasChiUnlocked(ICombatFrame frame, byte level) =>
        level >= ChiLevel && IsSealUnlocked(frame, Chi);

    private static bool HasJinUnlocked(ICombatFrame frame, byte level) =>
        level >= JinLevel && IsSealUnlocked(frame, Jin);

    private static bool HasSuitonUnlocked(ICombatFrame frame, byte level) =>
        HasChiUnlocked(frame, level) && HasJinUnlocked(frame, level);

    internal static MudraGoal ChooseKassatsuGoal(ICombatFrame frame, byte level, int targetAoeHits)
    {
        var hasChi = HasChiUnlocked(frame, level);
        var hasJin = HasJinUnlocked(frame, level);
        if (!frame.AoeDisabled && targetAoeHits >= 2)
            return hasChi
                ? (level >= EnhancedKassatsuLevel ? MudraGoal.Goka : MudraGoal.Katon)
                : MudraGoal.Fuma;

        if (level >= EnhancedKassatsuLevel && hasJin)
            return MudraGoal.Hyosho;

        return hasChi ? MudraGoal.Raiton : MudraGoal.Fuma;
    }

    private static MudraGoal ChooseStandardMudraGoal(
        ICombatFrame frame,
        byte level,
        int selfHits,
        int targetAoeHits,
        bool dotonStationaryOk,
        long fightRemainingMs,
        long downtimeInMs,
        bool preferHutonForMeisui = false)
    {
        if (!HasChiUnlocked(frame, level))
            return MudraGoal.Fuma;

        if (!frame.AoeDisabled)
        {
            var dotonMinMs = level >= HollowNozuchiLevel ? 12_000L : 15_000L;
            if (selfHits >= 3 && dotonStationaryOk && HasJinUnlocked(frame, level) && !NinjaPolicy.HasStatus(frame, DotonStatus)
                && fightRemainingMs >= dotonMinMs && downtimeInMs >= dotonMinMs)
                return MudraGoal.Doton;
            if (targetAoeHits >= 3)
                return preferHutonForMeisui && HasJinUnlocked(frame, level) ? MudraGoal.Huton : MudraGoal.Katon;
        }

        return MudraGoal.Raiton;
    }

    internal static bool CanStartGoal(
        ICombatFrame frame,
        MudraGoal goal,
        EntitySnapshot? target,
        float? distance,
        int selfHits) => goal switch
    {
        MudraGoal.Doton => selfHits > 0 && !frame.AoeDisabled,
        MudraGoal.Hyosho or MudraGoal.Fuma => target is { } longTarget
            && TargetQuery.CanReach(frame, Ninjutsu.Key, longTarget.ObjectId, distance is <= NinjutsuLongReach)
            && TargetQuery.IsReachableOrUnknown(frame, HellfrogMedium.Key, longTarget.ObjectId),
        MudraGoal.Katon or MudraGoal.Goka or MudraGoal.Huton or MudraGoal.Raiton or MudraGoal.Suiton => target is { } rangedTarget
            && TargetQuery.CanReach(frame, Ninjutsu.Key, rangedTarget.ObjectId, distance is <= RangedReach)
            && TargetQuery.IsReachableOrUnknown(frame, ThrowingDagger.Key, rangedTarget.ObjectId),
        _ => false
    };

    private static ResolverResult PickTenChiJinStep(
        ICombatFrame frame,
        EntitySnapshot? target,
        float? distance,
        int selfHits,
        int targetAoeHits,
        ActionTarget hostile,
        bool dotonStationaryOk,
        bool forecast)
    {
        // 真机各忍术可同时显示可用，不能靠 Ready 顺序推断进度。按已结印与本地派发预测锁定后续路线。
        // 3+ 目标且土遁未生效走 飞镖(人)→火遁→土遁；土遁已生效时改走 飞镖(地)→火遁→水遁，保底 +310p+ 且不丢命水。
        var useDotonRoute = selfHits >= 3 && !frame.AoeDisabled && !NinjaPolicy.HasStatus(frame, DotonStatus) && dotonStationaryOk;
        var useKatonSuitonRoute = !useDotonRoute
            && !frame.AoeDisabled
            && NinjaPolicy.HasStatus(frame, DotonStatus)
            && (selfHits >= 3 || targetAoeHits >= 3);
        var seals = NinjaPolicy.PredictTenChiJinSeals(frame, out var isFinishedLocally);
        if (isFinishedLocally)
            return ResolverResult.NoDecision;

        ActionCatalogEntry? step = seals switch
        {
            0 => useDotonRoute ? TcjFumaJin : useKatonSuitonRoute ? TcjFumaChi : TcjFuma,
            1 => TcjRaiton,
            2 or 3 => TcjKaton,
            9 or 6 => TcjSuiton,
            7 or 13 => TcjDoton,
            _ => null
        };
        if (step is not { } action || !NinjaPolicy.Ready(frame, action, forecast))
            return ResolverResult.NoDecision;
        if (action == TcjDoton)
            return LocalGcd(action, ActionTarget.Self);
        var range = action == TcjFuma || action == TcjFumaChi || action == TcjFumaJin ? NinjutsuLongReach : RangedReach;
        return NinjaPolicy.CanReach(frame, action, target, distance <= range)
            ? LocalGcd(action, hostile)
            : ResolverResult.NoDecision;
    }

    private static bool TryPickRaiju(in NinjaGcdContext ctx, out ResolverResult result)
    {
        if (NinjaPolicy.ReadyOnTarget(ctx.Frame, FleetingRaiju, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
        {
            result = IntentBuild.Gcd(FleetingRaiju.Key, ctx.Hostile);
            return true;
        }

        // 已紧贴近战圈外且正快速入圈时，不强行交 800ms 突进锁位，稍候入圈打爪/牙无位移版。
        var closeApproachWait = ctx.ApproachingMeleeSoon
            && ctx.Distance is <= MeleeRange + 1.5f
            && ctx.RaijuRemaining > ctx.GcdMs
            && !ctx.DumpBeforeFightEnd
            && !ctx.DowntimeSoon;

        if (!ctx.WithinMeleeRange
            && !closeApproachWait
            && ctx.AutoDamageDashEnabled
            && !ctx.Frame.IsProactiveAttack
            && ctx.Frame.WorldHints.IsDashSafe != false
            && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
            && DamageDashRangeGuard.Allows(ctx.Frame, ctx.Distance)
            && !PendingEffectQuery.WasActionRecentlyRejected(ctx.Frame, ForkedRaiju.Key, 500)
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, ForkedRaiju, ctx.Target, ctx.Distance is <= RangedReach, ctx.Forecast))
        {
            result = IntentBuild.Gcd(ForkedRaiju.Key, ctx.Hostile);
            return true;
        }

        result = ResolverResult.NoDecision;
        return false;
    }

    private static ActionCatalogEntry? PickCombo(in NinjaGcdContext ctx)
    {
        // 月影雷兽牙被危险区/开关拦截时，低目标数下禁止误打血花/八卦清空 700 威力雷兽预备（改为后续飞刀保 GCD）。
        var protectRaijuFromAoeWipe = ctx.RaijuStacks > 0
            && ctx.SelfHits < 5
            && ctx.RaijuRemaining > ctx.GcdMs;

        var allowAreaComboContinue = !protectRaijuFromAoeWipe
            && (ctx.SelfHits >= 2
                || (ctx.SelfHits > 0 && ctx.WithinMeleeRange && ctx.Target is { } enemy && !TargetQuery.IsBossOrHighEndTarget(ctx.Frame, in enemy)));
        if (allowAreaComboContinue && ctx.Level >= HakkeMujinsatsuLevel && ctx.Combo == DeathBlossom.CanonicalId
            && NinjaPolicy.Ready(ctx.Frame, HakkeMujinsatsu, ctx.Forecast))
        {
            return HakkeMujinsatsu;
        }

        // 94 级单体连击强化后，三目标无土遁时仍以单体为优。够不到单体时仅在 2+ 目标且非临近入圈时保留范围输出。
        var areaThreshold = ctx.Level >= MeleeComboMasteryLevel && !NinjaPolicy.HasStatus(ctx.Frame, DotonStatus) ? 4 : 3;
        var preferAreaCombo = !protectRaijuFromAoeWipe
            && !ctx.Frame.AoeDisabled && ctx.Level >= DeathBlossomLevel
            && (ctx.SelfHits >= areaThreshold
                || (ctx.SelfHits >= 2 && !ctx.ApproachingMeleeSoon
                    && !NinjaPolicy.CanReach(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange)));
        if (preferAreaCombo && NinjaPolicy.Ready(ctx.Frame, DeathBlossom, ctx.Forecast))
            return DeathBlossom;

        if (ctx.Combo == GustSlash.CanonicalId)
        {
            var needKazematoi = ctx.Level >= ArmorCrushLevel
                && (ctx.Kazematoi == 0
                    || (ctx.Kazematoi == 1 && !ctx.InBurst && ctx.FightRemainingMs > 5 * ctx.GcdMs)
                    || (ctx.Kazematoi <= 2 && !ctx.InBurst && ctx.FightRemainingMs > 18_000));

            // 风缠处于安全中段（1–3 层，不会清零也不会溢出 5 层上限）时，若机制反馈推荐安全扇区，无损重排旋风刃↔强甲破点突。
            if (ctx.Level >= ArmorCrushLevel
                && ctx.Kazematoi is >= 1 and <= 3
                && ctx.Target is { } finishEnemy)
            {
                var defaultSide = needKazematoi ? JobActionPositional.Flank : JobActionPositional.Rear;
                var feedback = ctx.Frame.WorldHints.MeleePositional;
                if (MeleePositionalQuery.TryGetRecommendedSide(
                    in feedback,
                    finishEnemy.ObjectId,
                    defaultSide,
                    JobActionPositional.OppositePositionalSide(defaultSide),
                    out var chosenSide))
                {
                    needKazematoi = chosenSide == JobActionPositional.Flank;
                }
            }

            if (needKazematoi && NinjaPolicy.ReadyOnTarget(ctx.Frame, ArmorCrush, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                return ArmorCrush;

            if (NinjaPolicy.ReadyOnTarget(ctx.Frame, AeolianEdge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                return AeolianEdge;

            if (NinjaPolicy.ReadyOnTarget(ctx.Frame, ArmorCrush, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
                return ArmorCrush;
        }

        if (ctx.Combo == SpinningEdge.CanonicalId && ctx.Level >= GustSlashLevel
            && NinjaPolicy.ReadyOnTarget(ctx.Frame, GustSlash, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast))
        {
            return GustSlash;
        }

        return NinjaPolicy.ReadyOnTarget(ctx.Frame, SpinningEdge, ctx.Target, ctx.WithinMeleeRange, ctx.Forecast)
            ? SpinningEdge
            : null;
    }
}
