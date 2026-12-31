using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客 GCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ReaperGcdRules
{
    private const long UrgentProcMs = 4_500;

    /// <summary>夜游魂附体阶段 GCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperGcdContext>[] EnshroudRules =
    [
        new("rpr.gcd.enshrouded", GcdEnshrouded),
    ];

    /// <summary>妖异之镰、处刑人与高优先级资源消耗阶段 GCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperGcdContext>[] SoulReaverAndHarvestRules =
    [
        new("rpr.gcd.executioner", GcdExecutioner),
        new("rpr.gcd.soul-reaver", GcdSoulReaver),
        new("rpr.gcd.perfectio", GcdPerfectio),
        new("rpr.gcd.deaths-design", GcdDeathsDesign),
        new("rpr.gcd.plentiful-harvest", GcdPlentifulHarvest),
        new("rpr.gcd.pre-burst-deaths-design", GcdPreBurstDeathsDesign),
        new("rpr.gcd.harvest-moon", GcdHarvestMoon),
    ];

    /// <summary>灵魂蓄积、基础连击与远程兜底阶段 GCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperGcdContext>[] ComboAndHarpeRules =
    [
        new("rpr.gcd.soul-generator", GcdSoulGenerator),
        new("rpr.gcd.combo", GcdCombo),
        new("rpr.gcd.ranged-fallback", GcdRangedFallback),
    ];

    private static readonly PriorityPhase<ReaperGcdContext>[] Phases =
    [
        PriorityPhase<ReaperGcdContext>.Rule(
            "rpr.gcd.residual-override",
            ReaperResidualOverride.EvaluateGcd,
            guard: static (in ReaperGcdContext ctx) => ReaperResidualOverride.IsActive && IsResidualGcdEnabled(in ctx)),
        PriorityPhase<ReaperGcdContext>.Table(
            static (in ReaperGcdContext ctx) => ctx.Enshrouded,
            EnshroudRules),
        PriorityPhase<ReaperGcdContext>.Table(
            static (in ReaperGcdContext ctx) => !ctx.Enshrouded && !ctx.PendingEnshroud && !ctx.PendingReaverOrExecutioner,
            SoulReaverAndHarvestRules),
        PriorityPhase<ReaperGcdContext>.Table(
            static (in ReaperGcdContext ctx) => !ctx.IsPostComboLocked && !ctx.PendingEnshroud && !ctx.PendingReaverOrExecutioner,
            ComboAndHarpeRules),
    ];

    private static bool IsResidualGcdEnabled(in ReaperGcdContext ctx) =>
        !ctx.Forecast
        && !ctx.PendingEnshroud
        && !ctx.PendingReaverOrExecutioner
        && ctx.Level >= MaxLevel
        && ctx.CircleHits <= 1
        && ctx.ConeHits <= 1
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying;

    /// <summary>按分层优先级阶段求值钐镰客 GCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in ReaperGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<ReaperGcdContext>(Phases, in ctx, out matchedRuleId);

    // 1. 夜游魂化身窗口：优先完成 4 发收割 + 团契，断档时仅在足够安全的前提下补死亡烙印；
    //    消耗技不可达或移动/剩余可读条窗不足暂缓团契时，禁止穿透到普通战技以免破坏夜游魂附体。
    private static ResolverResult GcdEnshrouded(in ReaperGcdContext ctx)
    {
        if (!ctx.Enshrouded)
            return ResolverResult.NoDecision;

        if (!ctx.PackDying && !ctx.IsDyingSingleNonBossAdd && ctx.DdRemaining == 0 && !ctx.RecentlyAppliedDd && ctx.FightRemainingMs > 4_000
            && ctx.Gauge.EnshroudedRemainingMs >= 7_000 && ctx.Gauge.LemureShroud >= 2
            && PickDeathsDesign(in ctx) is { } enshroudDd)
        {
            return ReaperPolicy.GcdIntent(enshroudDd, ctx.Hostile);
        }

        var mini = ctx.BuildMiniState();
        var communioFinishWindowMs = ctx.GcdLeadMs + 1_350;
        var canFinishCommunioCast = ctx.FightRemainingMs >= communioFinishWindowMs
            && (ctx.DowntimeInMs <= 0 || ctx.DowntimeInMs >= communioFinishWindowMs)
            && !(ctx.CannotCastCommunio && ctx.Gauge.EnshroudedRemainingMs <= ctx.GcdLeadMs + 1_800);
        var hasPerfectioOcculta = ctx.Level >= PerfectioLevel && ctx.HasPerfectioOcculta;
        var delayUrgentForOblatio = ctx.Gauge.LemureShroud >= 2
            && ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
            && !hasPerfectioOcculta;
        var urgentThresholdMs = hasPerfectioOcculta
            ? 3_900
            : delayUrgentForOblatio
                ? 1_800
                : 2_850;
        var communioUrgent = ctx.Gauge.EnshroudedRemainingMs <= (delayUrgentForOblatio ? 1_800 : 2_500)
            || ctx.FightRemainingMs <= urgentThresholdMs
            || (ctx.DowntimeInMs > 0 && ctx.DowntimeInMs <= urgentThresholdMs);
        if (ctx.Level >= CommunioLevel
            && canFinishCommunioCast
            && (ctx.Gauge.LemureShroud == 1 || communioUrgent)
            && !ctx.CannotCastCommunio
            && ReaperPolicy.PickReplacement(ctx.Frame, Communio, Communio, ctx.Native, ctx.Forecast) is { } communio
            && ReaperPolicy.CanReach(ctx.Frame, communio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(communio, ctx.Hostile);
        }

        var reserveLastStackForCommunio = ctx.Level >= CommunioLevel
            && canFinishCommunioCast
            && ctx.Gauge.LemureShroud <= 1
            && !ReaperMicroRollout.ShouldBreakCommunioHoldWhileMoving(in mini, communioUrgent);
        if (!reserveLastStackForCommunio)
        {
            if (ctx.ConeHits >= 3
                && ReaperPolicy.PickReplacement(ctx.Frame, GrimReaping, Guillotine, ctx.Native, ctx.Forecast) is { } grimReaping
                && ReaperPolicy.CanReach(ctx.Frame, grimReaping, ctx.Target, ctx.Distance is <= ConeRange))
            {
                return ReaperPolicy.GcdIntent(grimReaping, ctx.Hostile);
            }

            if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedCrossReapingStatus)
                && ReaperPolicy.PickReplacement(ctx.Frame, CrossReaping, Gallows, ctx.Native, ctx.Forecast) is { } cross
                && ReaperPolicy.CanReach(ctx.Frame, cross, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.GcdIntent(cross, ctx.Hostile);
            }

            if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedVoidReapingStatus)
                && ReaperPolicy.PickReplacement(ctx.Frame, VoidReaping, Gibbet, ctx.Native, ctx.Forecast) is { } @void
                && ReaperPolicy.CanReach(ctx.Frame, @void, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.GcdIntent(@void, ctx.Hostile);
            }

            if (ReaperPolicy.PickReplacement(ctx.Frame, VoidReaping, Gibbet, ctx.Native, ctx.Forecast) is { } defaultVoid
                && ReaperPolicy.CanReach(ctx.Frame, defaultVoid, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.GcdIntent(defaultVoid, ctx.Hostile);
            }

            if (ReaperPolicy.PickReplacement(ctx.Frame, CrossReaping, Gallows, ctx.Native, ctx.Forecast) is { } defaultCross
                && ReaperPolicy.CanReach(ctx.Frame, defaultCross, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.GcdIntent(defaultCross, ctx.Hostile);
            }

            if (!ctx.Frame.AoeDisabled
                && !ctx.ApproachingMeleeSoon
                && ReaperMicroRollout.ShouldAllowGrimReapingOutOfMelee(in mini, Math.Max(ctx.ConeHits, ctx.CircleHits))
                && ReaperPolicy.PickReplacement(ctx.Frame, GrimReaping, Guillotine, ctx.Native, ctx.Forecast) is { } fallbackGrim
                && ReaperPolicy.CanReach(ctx.Frame, fallbackGrim, ctx.Target, ctx.Distance is <= ConeRange))
            {
                return ReaperPolicy.GcdIntent(fallbackGrim, ctx.Hostile);
            }
        }

        // 夜游魂附体脱离近战与扇形且剩余时间已不足“2.5s 远程填充 GCD + 1.3s 团契读条”时，
        // 禁止再用勾刃/强化勾刃/收获月锁死 GCD，留出空窗确保临期团契准时读完。
        var reserveWindowForCommunio = ctx.Level >= CommunioLevel
            && canFinishCommunioCast
            && !ctx.CannotCastCommunio
            && ctx.WithinRanged
            && ctx.Gauge.EnshroudedRemainingMs <= ctx.GcdMs + 2_200;
        if (reserveWindowForCommunio)
            return ResolverResult.NoDecision;

        var allowEnshroudHarpe = !reserveLastStackForCommunio
            && ReaperMicroRollout.ShouldUseHarpeInEnshroudAtRange(in mini, ctx.Distance, Math.Max(ctx.ConeHits, ctx.CircleHits), ctx.Frame.AoeDisabled);
        return PickEnshroudFallback(
            in ctx,
            !reserveLastStackForCommunio && (ctx.HasSoulReaver || ctx.HasExecutioner),
            allowHarpe: !reserveLastStackForCommunio,
            allowHardcastHarpe: allowEnshroudHarpe,
            allowHarvestMoon: !reserveLastStackForCommunio && !ctx.PackDying,
            VoidReaping.Key);
    }

    // 2. 处刑人连段（暴食 96+）：会被任意其他战技或魔法打断，短暂脱离近战时等待进圈或扇形可达，严禁被远程战技/魔法顶掉。
    private static ResolverResult GcdExecutioner(in ReaperGcdContext ctx)
    {
        if (ctx.Enshrouded || !ctx.HasExecutioner)
            return ResolverResult.NoDecision;

        if (PreferGuillotine(in ctx, ExecutionerStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGuillotine, Guillotine, ctx.Native, ctx.Forecast) is { } execGuillotine
            && ReaperPolicy.CanReach(ctx.Frame, execGuillotine, ctx.Target, ctx.Distance is <= ConeRange))
        {
            return ReaperPolicy.GcdIntent(execGuillotine, ctx.Hostile);
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGallows, Gallows, ctx.Native, ctx.Forecast) is { } execGallows
            && ReaperPolicy.CanReach(ctx.Frame, execGallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(execGallows, ctx.Hostile);
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGibbet, Gibbet, ctx.Native, ctx.Forecast) is { } execGibbet
            && ReaperPolicy.CanReach(ctx.Frame, execGibbet, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(execGibbet, ctx.Hostile);
        }

        if (PreferRearWhenUnbuffed(in ctx)
            && ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGallows, Gallows, ctx.Native, ctx.Forecast) is { } smartExecGallows
            && ReaperPolicy.CanReach(ctx.Frame, smartExecGallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(smartExecGallows, ctx.Hostile);
        }

        if (ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGibbet, Gibbet, ctx.Native, ctx.Forecast) is { } defaultExecGibbet
            && ReaperPolicy.CanReach(ctx.Frame, defaultExecGibbet, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(defaultExecGibbet, ctx.Hostile);
        }

        if (ReaperPolicy.PickReplacement(ctx.Frame, ExecutionersGallows, Gallows, ctx.Native, ctx.Forecast) is { } defaultExecGallows
            && ReaperPolicy.CanReach(ctx.Frame, defaultExecGallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(defaultExecGallows, ctx.Hostile);
        }

        return PickReaverOutOfMeleeFallback(in ctx);
    }

    // 3. 妖异之镰（隐匿/束缚挥割/76-95 暴食）：同样会被任意其他战技或魔法打断，短暂超距时等待进圈，严禁被远程战技/魔法顶掉。
    private static ResolverResult GcdSoulReaver(in ReaperGcdContext ctx)
    {
        if (ctx.Enshrouded || ctx.HasExecutioner || !ctx.HasSoulReaver)
            return ResolverResult.NoDecision;

        if (PreferGuillotine(in ctx, SoulReaverStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, Guillotine, Guillotine, ctx.Native, ctx.Forecast) is { } guillotine
            && ReaperPolicy.CanReach(ctx.Frame, guillotine, ctx.Target, ctx.Distance is <= ConeRange))
        {
            return ReaperPolicy.GcdIntent(guillotine, ctx.Hostile);
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, Gallows, Gallows, ctx.Native, ctx.Forecast) is { } gallows
            && ReaperPolicy.CanReach(ctx.Frame, gallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(gallows, ctx.Hostile);
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, Gibbet, Gibbet, ctx.Native, ctx.Forecast) is { } gibbet
            && ReaperPolicy.CanReach(ctx.Frame, gibbet, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(gibbet, ctx.Hostile);
        }

        if (PreferRearWhenUnbuffed(in ctx)
            && ReaperPolicy.PickReplacement(ctx.Frame, Gallows, Gallows, ctx.Native, ctx.Forecast) is { } smartGallows
            && ReaperPolicy.CanReach(ctx.Frame, smartGallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(smartGallows, ctx.Hostile);
        }

        if (ReaperPolicy.PickReplacement(ctx.Frame, Gibbet, Gibbet, ctx.Native, ctx.Forecast) is { } defaultGibbet
            && ReaperPolicy.CanReach(ctx.Frame, defaultGibbet, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(defaultGibbet, ctx.Hostile);
        }

        if (ReaperPolicy.PickReplacement(ctx.Frame, Gallows, Gallows, ctx.Native, ctx.Forecast) is { } defaultGallows
            && ReaperPolicy.CanReach(ctx.Frame, defaultGallows, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.GcdIntent(defaultGallows, ctx.Hostile);
        }

        return PickReaverOutOfMeleeFallback(in ctx);
    }

    // 4. 完人（Lv100 1300 威力）：先确保死亡烙印+10%在身（若完人预备即将过期、残血小怪或远离无法补烙印则立即打出）
    private static ResolverResult GcdPerfectio(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        if (ctx.PerfectioLeft > ctx.NextGcdMs
            && (ctx.DdRemaining > ctx.GcdLeadMs + 200 || ctx.RecentlyAppliedDd || ctx.PackDying || ctx.IsDyingSingleNonBossAdd || ctx.FightRemainingMs <= 4_000
                || ctx.PerfectioLeft <= UrgentProcMs
                || PickDeathsDesign(in ctx) is null)
            && ReaperPolicy.PickReplacement(ctx.Frame, Perfectio, Communio, ctx.Native, ctx.Forecast) is { } perfectio
            && ReaperPolicy.CanReach(ctx.Frame, perfectio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(perfectio, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5. 死亡烙印缺失或低于自定义续期阈值时补齐（停手/终战前若现有时长足以覆盖余量则跳过，4 人本残血小怪跳过）
    private static ResolverResult GcdDeathsDesign(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        var refreshMs = Math.Clamp(SettingQuery.ReadIntOrDefault(ctx.CallbackContext, ReaperSettings.DeathsDesignRefreshMs, 4_500), 2_000, 8_000);
        if (ctx.InBurst)
            refreshMs = Math.Min(refreshMs, (int)Math.Min(8_000L, 2_600L + ctx.NextGcdMs));
        var hasHighValueFollowup = ctx.PerfectioLeft > 0
            || ctx.Gauge.Shroud >= ShroudCost
            || ctx.Gauge.Soul >= SoulCost
            || ctx.HasImmortalSacrifice
            || ctx.HasIdealHost
            || ctx.HasSoulsow;
        var effectiveHorizonMs = Math.Min(ctx.FightRemainingMs, ctx.DowntimeInMs);
        var minHorizonForDd = hasHighValueFollowup ? 4_500 : 10_000;
        if (!ctx.PackDying && !ctx.IsDyingSingleNonBossAdd && !ctx.RecentlyAppliedDd && ctx.DdRemaining <= refreshMs
            && ctx.DdRemaining < effectiveHorizonMs && effectiveHorizonMs > minHorizonForDd
            && (hasHighValueFollowup || !ReaperMicroRollout.ShouldSkipDeathsDesignForEndWindow(in mini))
            && PickDeathsDesign(in ctx) is { } urgentDd)
        {
            return ReaperPolicy.GcdIntent(urgentDd, ctx.Hostile);
        }

        // 双目标及以上爆发/高威力顺劈前（含奇数分钟暴食/填充附体），若 5 码内存在缺少死亡烙印的副首领目标（如双 Boss 战），用死亡之涡一次性补齐以覆盖大丰收/暴食/团契/完人顺劈；
        // 常规非首领小怪不额外消耗爆发期 GCD 补副目标烙印，避免把核心大技能挤出团辅与 Add 存活窗。
        if (!ctx.PackDying && !ctx.RecentlyAppliedDd && !ctx.Frame.AoeDisabled
            && ctx.CircleHits >= 2
            && ctx.FightRemainingMs > 8_000
            && ctx.DowntimeInMs > 8_000
            && (ctx.InBurst || ctx.PerfectioLeft > 0 || ctx.HasImmortalSacrifice || ctx.HasIdealHost)
            && HasNearbyHostileMissingDeathsDesign(ctx.Frame, ctx.Target.ObjectId, refreshMs, bossOnly: true)
            && ReaperPolicy.Ready(ctx.Frame, WhorlOfDeath, forecast: ctx.Forecast))
        {
            return ReaperPolicy.SelfGcd(WhorlOfDeath);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 大丰收（Lv88+ 720–1000 威力 + 夜游魂衣预备 + 补完）
    private static ResolverResult GcdPlentifulHarvest(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        if (ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
            && ReaperPolicy.ReadyOnTarget(ctx.Frame, PlentifulHarvest, ctx.Target, ctx.Distance is <= PlentifulLineRange, ctx.Native, ctx.Forecast))
        {
            return ReaperPolicy.GcdIntent(PlentifulHarvest, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 爆发、双/三附体或暴食前提前垫满死亡烙印（三附体窗垫至 >= 30s，双附体窗垫至 >= 24s，杜绝长连段中途断档；4 人本残血小怪跳过）
    private static ResolverResult GcdPreBurstDeathsDesign(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        var plan = ctx.EvaluatePlan();
        var preBurstDdThreshold = plan.TargetShroudForBurst >= 100 ? 30_000 : 24_000;
        var burstApproach = !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && plan.TimeToNextBurstMs <= 6_500;
        if (!ctx.PackDying && !ctx.IsDyingSingleNonBossAdd && !ctx.RecentlyAppliedDd && ctx.DdRemaining < ctx.FightRemainingMs && ctx.FightRemainingMs > 8_000
            && ctx.DowntimeInMs > 12_000
            && ((burstApproach && ctx.DdRemaining <= preBurstDdThreshold)
                || (ctx.Level >= EnshroudLevel && (ctx.Gauge.Shroud >= ShroudCost || ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)) && ctx.DdRemaining <= 12_000)
                || (ctx.Level >= GluttonyLevel && ctx.GluttonyCd <= 2_500 && ctx.Gauge.Soul >= SoulCost && ctx.DdRemaining <= 8_000))
            && PickDeathsDesign(in ctx) is { } preBurstDd)
        {
            return ReaperPolicy.GcdIntent(preBurstDd, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 8. 收获月（800 威力瞬发）：按策略克制使用，仅在双目标顺劈、脱离近战、停手或终战时施放；不在爆发空档/爆发后提前消耗，保留给后续机制止损。
    private static ResolverResult GcdHarvestMoon(in ReaperGcdContext ctx)
    {
        var expiringEnhancedHarpeAtRange = !ctx.WithinMelee
            && !ctx.FightEnding
            && !ctx.DowntimeSoon
            && !ctx.InBurst
            && ReaperPolicy.Remaining(ctx.Frame, EnhancedHarpeStatus) is > 0 and <= 3_000;
        if (ctx.IsPostComboLocked || ctx.PackDying
            || !ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus)
            || expiringEnhancedHarpeAtRange)
        {
            return ResolverResult.NoDecision;
        }

        if (CanCastHarvestMoonNow(in ctx)
            && ReaperPolicy.IsHarvestMoonReady(ctx.Frame, ctx.Native, ctx.Forecast)
            && ReaperPolicy.CanReach(ctx.Frame, HarvestMoon, ctx.Target, ctx.WithinRanged))
        {
            return IntentBuild.Gcd(HarvestMoon.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static bool CanCastHarvestMoonNow(in ReaperGcdContext ctx)
    {
        if (!ctx.WithinMelee)
            return !ShouldHoldOpeningHarvestMoon(in ctx);

        if (ctx.FightEnding || ctx.DowntimeSoon)
            return true;

        var mode = ReaperBudget.ParseHarvestMoonMode(SettingQuery.ReadOptionOrDefault(
            ctx.CallbackContext, ReaperSettings.HarvestMoonMode, ReaperSettings.HarvestMoonSmart));
        if (mode == ReaperHarvestMoonMode.RangedOnly)
            return false;

        if (ctx.CircleHits < 2 && mode != ReaperHarvestMoonMode.BurstGap)
            return false;

        var plan = ctx.EvaluatePlan();
        if (IsWaitingForBurstEnshroud(in ctx, in plan))
            return false;

        return ctx.CircleHits >= 2
            || (mode == ReaperHarvestMoonMode.BurstGap
                && (ctx.InBurst || IsPostBurstDumpWindow(in ctx, in plan)));
    }

    private static bool IsPostBurstDumpWindow(in ReaperGcdContext ctx, in ReaperBudgetPlan plan) =>
        !ctx.InBurst
        && plan.TimeToNextBurstMs > 90_000
        && ctx.Gauge.Soul <= SoulCap - ComboSoulGain;

    private static bool IsWaitingForBurstEnshroud(in ReaperGcdContext ctx, in ReaperBudgetPlan plan) =>
        ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
        || ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
        || plan.PreBurstEnshroudReady
        || (plan.TripleBurstActive && ctx.Gauge.Shroud >= ShroudCost);

    private static bool ShouldHoldOpeningHarvestMoon(in ReaperGcdContext ctx) =>
        !ctx.WithinMelee
        && ctx.DdRemaining == 0
        && !ctx.RecentlyAppliedDd
        && ctx.BurstClock.OwnBurstCount <= 1
        && (ctx.BurstClock.SinceBurstStartMs is null || ctx.BurstClock.SinceBurstStartMs < 3_000)
        && ctx.NowMs < 3_000
        && !ctx.FightEnding
        && !ctx.DowntimeSoon
        && ctx.CircleHits < 2;

    // 9. 灵魂切割 / 灵魂钐割（+50 灵魂）：防溢出同时在 2 分钟爆发前短暂留 1 层；支持 3G 起手顺延 1 GCD 让 2G 先打切割；4 人本小怪双充能留 1 层。
    private static ResolverResult GcdSoulGenerator(in ReaperGcdContext ctx)
    {
        var lastGcdSoulSliceDump = ctx.FightRemainingMs <= 2_600
            && ctx.Frame.Player.Combo is not { RemainingMs: > 0, LastActionId: WaxingSliceId };
        if (ctx.IsPostComboLocked || (ctx.Gauge.Soul > SoulCap - SoulActionGain && !lastGcdSoulSliceDump))
            return ResolverResult.NoDecision;

        var openerTiming = ReaperBudget.ParseOpenerTiming(SettingQuery.ReadOptionOrDefault(ctx.CallbackContext, ReaperSettings.OpenerArcaneGcd, ReaperSettings.OpenerGcd1));
        if (openerTiming == ReaperOpenerArcaneTiming.Gcd3
            && !ctx.Frame.BurstDisabled
            && ctx.Level >= ArcaneCircleLevel
            && ctx.CombatElapsedMs < 7_000
            && ctx.ArcaneCircleCd <= 0
            && ctx.DdRemaining > 0
            && ctx.Gauge.Soul < SoulCost
            && ctx.Frame.Player.Combo is not { RemainingMs: > 0, LastActionId: SliceId })
        {
            return ResolverResult.NoDecision;
        }

        var geometricMidRange = !ctx.WithinMelee && ctx.Distance is > MeleeRange;
        var useSoulScythe = ctx.Level >= SoulScytheLevel
            && !ctx.Frame.AoeDisabled
            && (ctx.CircleHits >= 3
                || (geometricMidRange && (ctx.CircleHits >= 2 || (ctx.CircleHits >= 1 && (ReaperPolicy.NearChargeCap(FrameQuery.Action(ctx.Frame, SoulScythe.Key), 6_000) || (ctx.Level >= GluttonyLevel && FrameQuery.ActionReadySoon(ctx.Frame, Gluttony.Key, 2_500) && ctx.Gauge.Soul < SoulCost))))));
        var soulAction = FrameQuery.Action(ctx.Frame, useSoulScythe ? SoulScythe.Key : SoulSlice.Key);
        var mini = ctx.BuildMiniState(soulAction);
        var nearCap = ReaperPolicy.NearChargeCap(soulAction, 6_000);
        var gluttonyNeedsSoul = ctx.Level >= GluttonyLevel
            && FrameQuery.ActionReadySoon(ctx.Frame, Gluttony.Key, 2_500)
            && ctx.Gauge.Soul < SoulCost;
        var plan = ctx.EvaluatePlan();
        var dumpWindow = ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini);
        var hasUpcomingBurst = ReaperMicroRollout.HasUpcomingBurstWindow(in mini, plan.TimeToNextBurstMs);
        var needSoulForPreBurstShroud = plan.TargetShroudForBurst > ctx.Gauge.Shroud && ctx.Gauge.Soul < SoulCost;
        var poolSoulCharge = !ctx.Frame.BurstDisabled && !dumpWindow && hasUpcomingBurst
            && !ctx.InBurst && !needSoulForPreBurstShroud && plan.TimeToNextBurstMs <= 15_000 && !nearCap && !gluttonyNeedsSoul;
        var saveTrashSoulCharge = ctx.SaveTrashBurst && soulAction is { MaximumCharges: > 1 } && !nearCap;
        // 停手复工后若勾刃 2 段连击（WaxingSlice -> 600p InfernalSlice）将在下发 GCD 前过期，且灵魂切割未近满层溢出，先收尾连击避免白损 180 威力。
        var preserveExpiringWaxingCombo = ctx.WithinMelee
            && !useSoulScythe
            && !nearCap
            && !gluttonyNeedsSoul
            && ctx.Level >= InfernalSliceLevel
            && ctx.Gauge.Soul <= SoulCap - ComboSoulGain
            && ctx.Frame.Player.Combo is { RemainingMs: > 0 and var comboRem, LastActionId: WaxingSliceId }
            && comboRem <= ctx.GcdMs + 300;

        if (!poolSoulCharge && !saveTrashSoulCharge && !preserveExpiringWaxingCombo)
        {
            if (useSoulScythe && ReaperPolicy.Ready(ctx.Frame, SoulScythe, forecast: ctx.Forecast))
                return ReaperPolicy.SelfGcd(SoulScythe);
            if (ReaperPolicy.ReadyOnTarget(ctx.Frame, SoulSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
                return ReaperPolicy.GcdIntent(SoulSlice, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 10. 常规 1-2-3 单体与 1-2 范围连击
    private static ResolverResult GcdCombo(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        return PickCombo(in ctx) is { } comboAction
            ? ReaperPolicy.GcdIntent(comboAction, ctx.Hostile)
            : ResolverResult.NoDecision;
    }

    // 11. 脱离近战范围或原生不可达时的远程填充
    private static ResolverResult GcdRangedFallback(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        return PickRangedFallback(in ctx, allowHarpe: true, allowHardcastHarpe: true, allowHarvestMoon: !ctx.PackDying);
    }

    private static bool PreferRearWhenUnbuffed(in ReaperGcdContext ctx)
    {
        var pref = ReaperBudget.ParseFirstPositional(SettingQuery.ReadOptionOrDefault(ctx.CallbackContext, ReaperSettings.FirstPositional, ReaperSettings.FirstPosAuto));
        return pref switch
        {
            ReaperFirstPositional.Rear => true,
            ReaperFirstPositional.Flank => false,
            _ => ReaperPolicy.ResolveUnbuffedPreferRear(ctx.Frame, in ctx.Target),
        };
    }

    private static bool PreferGuillotine(in ReaperGcdContext ctx, uint procStatusId)
    {
        // 离开近战时：
        // - 快速贴近近战圈时暂缓，等待进圈打高威力绞决/缢杀；
        // - 静止离圈且 2+ 目标在 8y 扇形或 5y 周围（如双 Boss 分立两侧）时放行断首，避免暴食/束缚挥割后的层数被大丰收/范围战技顶掉；
        // - 单目标仅在预备层数即将过期或终战/停手前止损兜底，绝不把满时长处刑人/妖异之镰浪费在低威力单目标断首上。
        if (!ctx.WithinMelee)
        {
            if (ctx.ApproachingMeleeSoon || ctx.ConeHits <= 0)
                return false;

            if (ctx.ConeHits >= 2 || ctx.CircleHits >= 2)
                return true;

            var procRemainingMs = ReaperPolicy.Remaining(ctx.Frame, procStatusId);
            return (procRemainingMs is > 0 and <= 4_000) || ctx.FightEnding || ctx.DowntimeSoon;
        }

        // 94 级起三目标断首为 600（处刑人 780），强化身位单体为 620（处刑人 820）。
        var enhanced = ctx.Level >= PotencyMastery3Level
            && (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus) || ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus));
        return ctx.ConeHits >= (enhanced ? 4 : 3);
    }

    private static bool HasNearbyHostileMissingDeathsDesign(
        ICombatFrame frame,
        ulong primaryTargetId,
        long minRemainingMs,
        bool bossOnly = false)
    {
        if (frame.Player.PositionYalms is not { } origin)
            return false;

        var circle = new AoeCircle(origin, CircleRadius);
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.ObjectId == primaryTargetId || !TargetQuery.CanBeHitByAoe(entity) || !circle.Contains(entity))
                continue;
            if (bossOnly && !TargetQuery.IsBossOrHighEndTarget(frame, in entity))
                continue;
            if (ReaperPolicy.RemainingOnTarget(frame, entity.ObjectId, DeathsDesignStatus) <= minRemainingMs)
                return true;
        }

        return false;
    }

    private static ActionCatalogEntry? PickDeathsDesign(in ReaperGcdContext ctx)
    {
        var circleHits = ctx.CircleHits;
        var twoTargetBurst = circleHits == 2
            && (ctx.InBurst
                || ctx.ArcaneCircleCd <= 4_500
                || ctx.NextAllowedBurst <= 5_000
                || ctx.PerfectioLeft > 0
                || ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                || ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
                || ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus)
                || (ctx.DowntimeInMs > 12_000
                    && (ctx.GluttonyCd <= 5_000 || ctx.Gauge.Shroud >= ShroudCost)
                    && HasNearbyHostileMissingDeathsDesign(ctx.Frame, ctx.Target.ObjectId, 6_000)));
        var twoTargetMidRangeWhorl = !ctx.WithinMelee
            && ctx.Distance is > MeleeRange
            && circleHits >= 2
            && !ctx.ApproachingMeleeSoon;
        var emergencySingleTargetWhorl = !ctx.WithinMelee
            && ctx.Distance is > MeleeRange
            && circleHits >= 1
            && ctx.DdRemaining == 0
            && !ctx.ApproachingMeleeSoon
            && ctx.AllowSingleTargetMidRangeWhorl;
        // 给主目标补烙印时，自身圆必须覆盖它的碰撞圈，不能只看周围敌人的数量。
        if ((circleHits >= 3 || twoTargetBurst || twoTargetMidRangeWhorl || emergencySingleTargetWhorl)
            && ctx.Frame.Player.PositionYalms is { } origin
            && new AoeCircle(origin, CircleRadius).Contains(ctx.Target)
            && ReaperPolicy.Ready(ctx.Frame, WhorlOfDeath, forecast: ctx.Forecast))
        {
            return WhorlOfDeath;
        }

        return ReaperPolicy.ReadyOnTarget(ctx.Frame, ShadowOfDeath, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast)
            ? ShadowOfDeath
            : null;
    }

    private static ActionCatalogEntry? PickCombo(in ReaperGcdContext ctx)
    {
        var combo = OpenerAndManualRecoveryPolicy.ComboAction(ctx.Frame,
            [SliceId, WaxingSliceId, InfernalSlice.CanonicalId, SpinningScytheId, NightmareScythe.CanonicalId]);
        var geometricMidRange = !ctx.WithinMelee && ctx.Distance is > MeleeRange && !ctx.ApproachingMeleeSoon;
        var nightmareThreshold = geometricMidRange ? 2 : ctx.Level >= PotencyMastery3Level ? 3 : 2;
        if (!ctx.Frame.AoeDisabled && ctx.CircleHits >= nightmareThreshold
            && combo == SpinningScytheId
            && ReaperPolicy.Ready(ctx.Frame, NightmareScythe, forecast: ctx.Forecast))
        {
            return NightmareScythe;
        }

        var aoeComboThreshold = geometricMidRange ? 2 : ctx.Level >= PotencyMastery3Level ? 4 : ctx.Level >= InfernalSliceLevel ? 3 : 2;
        if (!ctx.Frame.AoeDisabled && ctx.CircleHits >= aoeComboThreshold && ReaperPolicy.Ready(ctx.Frame, SpinningScythe, forecast: ctx.Forecast))
            return SpinningScythe;

        if (combo == WaxingSliceId && ReaperPolicy.ReadyOnTarget(ctx.Frame, InfernalSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
            return InfernalSlice;

        if (combo == SliceId && ReaperPolicy.ReadyOnTarget(ctx.Frame, WaxingSlice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast))
            return WaxingSlice;

        return ReaperPolicy.ReadyOnTarget(ctx.Frame, Slice, ctx.Target, ctx.WithinMelee, ctx.Native, ctx.Forecast)
            ? Slice
            : null;
    }

    private static ResolverResult PickReaverOutOfMeleeFallback(in ReaperGcdContext ctx)
    {
        // 妖异之镰 / 处刑人会被任意其他战技或魔法（含完人、大丰收、收获月、勾刃/强化勾刃）立即打断：
        // 短暂脱离近战时等待进圈或扇形可达，仅在完人临期、终战/停手或自身层数即将过期时才允许远程兜底。
        var procStatusId = ctx.HasExecutioner ? ExecutionerStatus : SoulReaverStatus;
        var procRemainingMs = ReaperPolicy.Remaining(ctx.Frame, procStatusId);
        var procExpiring = procRemainingMs > 0 && procRemainingMs <= ctx.GcdMs + 1_500;
        var canBreakProcForRanged = ctx.FightEnding || ctx.DowntimeSoon || procExpiring;

        var perfectioUrgent = ctx.PerfectioLeft > ctx.NextGcdMs
            && ctx.PerfectioLeft <= UrgentProcMs
            && (procRemainingMs <= 0 || ctx.PerfectioLeft < procRemainingMs);
        if ((canBreakProcForRanged || perfectioUrgent)
            && ctx.PerfectioLeft > ctx.NextGcdMs
            && (ctx.DdRemaining > 0 || ctx.RecentlyAppliedDd || ctx.PackDying || ctx.FightRemainingMs <= 4_000 || ctx.PerfectioLeft <= UrgentProcMs)
            && ReaperPolicy.PickReplacement(ctx.Frame, Perfectio, Communio, ctx.Native, ctx.Forecast) is { } perfectio
            && ReaperPolicy.CanReach(ctx.Frame, perfectio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(perfectio, ctx.Hostile);
        }

        if (canBreakProcForRanged
            && ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
            && ReaperPolicy.ReadyOnTarget(ctx.Frame, PlentifulHarvest, ctx.Target, ctx.Distance is <= PlentifulLineRange, ctx.Native, ctx.Forecast))
        {
            return ReaperPolicy.GcdIntent(PlentifulHarvest, ctx.Hostile);
        }

        if (!canBreakProcForRanged)
        {
            return PickEnshroudFallback(
                in ctx,
                ReaperPolicy.HasStatus(ctx.Frame, EnshroudedStatus),
                allowHarpe: false,
                allowHardcastHarpe: false,
                allowHarvestMoon: false,
                Gibbet.Key);
        }

        var allowHardcastHarpe = !ctx.Moving && ctx.Distance is > ConeRange and <= RangedRange;
        return PickEnshroudFallback(
            in ctx,
            ReaperPolicy.HasStatus(ctx.Frame, EnshroudedStatus),
            allowHarpe: true,
            allowHardcastHarpe: allowHardcastHarpe,
            allowHarvestMoon: !ctx.PackDying,
            Gibbet.Key);
    }

    // 兜底防死锁：若因异常状态叠加（如魂衣与妖异之镰共存）导致近战可达时消耗技仍全部不可用，回退常规战技打破死锁。
    private static ResolverResult PickEnshroudFallback(
        in ReaperGcdContext ctx,
        bool canBreakDeadlock,
        bool allowHarpe,
        bool allowHardcastHarpe,
        bool allowHarvestMoon,
        ActionCatalogKey reachabilityKey)
    {
        if (PickRangedFallback(in ctx, allowHarpe: allowHarpe, allowHardcastHarpe: allowHardcastHarpe, allowHarvestMoon: allowHarvestMoon)
            is { Outcome: ResolverOutcome.Execute } ranged)
        {
            return ranged;
        }

        if (canBreakDeadlock
            && ctx.WithinMelee
            && TargetQuery.IsReachableOrUnknown(ctx.Frame, reachabilityKey, ctx.Target.ObjectId)
            && (PickCombo(in ctx) ?? PickDeathsDesign(in ctx)) is { } breakLock)
        {
            return ReaperPolicy.GcdIntent(breakLock, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static ResolverResult PickRangedFallback(
        in ReaperGcdContext ctx,
        bool allowHarpe,
        bool allowHardcastHarpe,
        bool allowHarvestMoon)
    {
        if (allowHarpe)
        {
            var enhancedHarpeLeft = ReaperPolicy.Remaining(ctx.Frame, EnhancedHarpeStatus);
            var expiringEnhancedHarpe = enhancedHarpeLeft is > 0 and <= 3_000 && !ctx.FightEnding && !ctx.DowntimeSoon;
            if (expiringEnhancedHarpe
                && ReaperPolicy.ReadyOnTarget(ctx.Frame, Harpe, ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
            {
                return ReaperPolicy.GcdIntent(Harpe, ctx.Hostile);
            }
        }

        if (allowHarvestMoon && ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus)
            && CanCastHarvestMoonNow(in ctx)
            && ReaperPolicy.IsHarvestMoonReady(ctx.Frame, ctx.Native, ctx.Forecast)
            && ReaperPolicy.CanReach(ctx.Frame, HarvestMoon, ctx.Target, ctx.WithinRanged))
        {
            return IntentBuild.Gcd(HarvestMoon.Key, ctx.Hostile);
        }

        if (allowHarpe)
        {
            var hasEnhancedHarpe = ReaperPolicy.Remaining(ctx.Frame, EnhancedHarpeStatus) > 0
                || ReaperPolicy.HasStatus(ctx.Frame, EnhancedHarpeStatus);
            if (((!ctx.Moving && allowHardcastHarpe && ctx.AllowHardcastHarpe) || hasEnhancedHarpe)
                && ReaperPolicy.ReadyOnTarget(ctx.Frame, Harpe, ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
            {
                return ReaperPolicy.GcdIntent(Harpe, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }
}
