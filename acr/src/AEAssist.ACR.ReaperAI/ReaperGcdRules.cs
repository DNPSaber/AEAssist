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
    private const long DeathsDesignRefreshMs = 5_500;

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
    //    消耗技不可达或移动暂缓团契时，禁止穿透到普通战技以免破坏夜游魂附体。
    private static ResolverResult GcdEnshrouded(in ReaperGcdContext ctx)
    {
        if (!ctx.Enshrouded)
            return ResolverResult.NoDecision;

        if (!ctx.PackDying && ctx.DdRemaining == 0 && !ctx.RecentlyAppliedDd && ctx.FightRemainingMs > 4_000
            && ctx.Gauge.EnshroudedRemainingMs >= 7_000 && ctx.Gauge.LemureShroud >= 2
            && PickDeathsDesign(in ctx) is { } enshroudDd)
        {
            return ReaperPolicy.GcdIntent(enshroudDd, ctx.Hostile);
        }

        var mini = ctx.BuildMiniState();
        var communioUrgent = ctx.Gauge.EnshroudedRemainingMs <= 2_500
            || ctx.FightRemainingMs <= 3_000
            || ctx.DowntimeInMs is > 0 and <= 3_000;
        if (ctx.Level >= CommunioLevel && !ctx.Frame.AoeDisabled
            && (ctx.Gauge.LemureShroud == 1 || communioUrgent)
            && !ctx.Moving
            && ReaperPolicy.PickReplacement(ctx.Frame, Communio, Communio, ctx.Native, ctx.Forecast) is { } communio
            && ReaperPolicy.CanReach(ctx.Frame, communio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(communio, ctx.Hostile);
        }

        var reserveLastStackForCommunio = ctx.Level >= CommunioLevel
            && !ctx.Frame.AoeDisabled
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
                && ReaperMicroRollout.ShouldAllowGrimReapingOutOfMelee(in mini, Math.Max(ctx.ConeHits, ctx.CircleHits))
                && ReaperPolicy.PickReplacement(ctx.Frame, GrimReaping, Guillotine, ctx.Native, ctx.Forecast) is { } fallbackGrim
                && ReaperPolicy.CanReach(ctx.Frame, fallbackGrim, ctx.Target, ctx.Distance is <= ConeRange))
            {
                return ReaperPolicy.GcdIntent(fallbackGrim, ctx.Hostile);
            }
        }

        var allowEnshroudHarpe = !reserveLastStackForCommunio
            && ReaperMicroRollout.ShouldUseHarpeInEnshroudAtRange(in mini, ctx.Distance, Math.Max(ctx.ConeHits, ctx.CircleHits), ctx.Frame.AoeDisabled);
        return PickEnshroudFallback(
            in ctx,
            !reserveLastStackForCommunio && (ctx.HasSoulReaver || ctx.HasExecutioner),
            allowEnshroudHarpe,
            VoidReaping.Key);
    }

    // 2. 处刑人连段（暴食 96+）：不可被其他战技打断，超距时仅允许远程魔法或等待，禁止穿透普通战技。
    private static ResolverResult GcdExecutioner(in ReaperGcdContext ctx)
    {
        if (ctx.Enshrouded || !ctx.HasExecutioner)
            return ResolverResult.NoDecision;

        if (PreferGuillotine(ctx.Frame, ctx.Level, ctx.WithinMelee, ctx.ConeHits)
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

    // 3. 妖异之镰（隐匿/束缚挥割/76-95 暴食）：同样先泄完以免被普通战技顶掉，超距时禁止穿透普通战技。
    private static ResolverResult GcdSoulReaver(in ReaperGcdContext ctx)
    {
        if (ctx.Enshrouded || ctx.HasExecutioner || !ctx.HasSoulReaver)
            return ResolverResult.NoDecision;

        if (PreferGuillotine(ctx.Frame, ctx.Level, ctx.WithinMelee, ctx.ConeHits)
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

        if (ctx.PerfectioLeft > ctx.NextGcdMs && !ctx.Frame.AoeDisabled
            && (ctx.DdRemaining > ctx.GcdLeadMs + 200 || ctx.RecentlyAppliedDd || ctx.PackDying || ctx.FightRemainingMs <= 4_000
                || ctx.PerfectioLeft <= UrgentProcMs
                || PickDeathsDesign(in ctx) is null)
            && ReaperPolicy.PickReplacement(ctx.Frame, Perfectio, Communio, ctx.Native, ctx.Forecast) is { } perfectio
            && ReaperPolicy.CanReach(ctx.Frame, perfectio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(perfectio, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 5. 死亡烙印缺失或临期续期（停手/终战前若现有时长足以覆盖余量则跳过，4 人本残血小怪跳过）
    private static ResolverResult GcdDeathsDesign(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        var mini = ctx.BuildMiniState();
        if (!ctx.PackDying && !ctx.RecentlyAppliedDd && ctx.DdRemaining <= DeathsDesignRefreshMs
            && ctx.DdRemaining < ctx.FightRemainingMs && ctx.FightRemainingMs > 3_500
            && ctx.DowntimeInMs > ctx.DdRemaining
            && !ReaperMicroRollout.ShouldSkipDeathsDesignForEndWindow(in mini)
            && PickDeathsDesign(in ctx) is { } urgentDd)
        {
            return ReaperPolicy.GcdIntent(urgentDd, ctx.Hostile);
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
            && !ctx.Frame.AoeDisabled
            && ReaperPolicy.ReadyOnTarget(ctx.Frame, PlentifulHarvest, ctx.Target, ctx.Distance is <= PlentifulLineRange, ctx.Native, ctx.Forecast))
        {
            return ReaperPolicy.GcdIntent(PlentifulHarvest, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 7. 爆发、魂衣或暴食前提前垫满死亡烙印（最大可延长至 60s，避免长连段中途断档；4 人本残血小怪跳过）
    private static ResolverResult GcdPreBurstDeathsDesign(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        var burstApproach = !ctx.Frame.BurstDisabled
            && (ctx.ArcaneCircleCd <= 4_500 || ctx.NextAllowedBurst <= 5_000);
        if (!ctx.PackDying && !ctx.RecentlyAppliedDd && ctx.DdRemaining < ctx.FightRemainingMs && ctx.FightRemainingMs > 8_000
            && ctx.DowntimeInMs > 12_000
            && ((burstApproach && ctx.DdRemaining <= 20_000)
                || (ctx.Level >= EnshroudLevel && (ctx.Gauge.Shroud >= ShroudCost || ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)) && ctx.DdRemaining <= 12_000)
                || (ctx.Level >= GluttonyLevel && !ctx.Frame.AoeDisabled && ReaperPolicy.GluttonyCooldown(ctx.Frame) <= 2_500 && ctx.Gauge.Soul >= SoulCost && ctx.DdRemaining <= 8_000))
            && PickDeathsDesign(in ctx) is { } preBurstDd)
        {
            return ReaperPolicy.GcdIntent(preBurstDd, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 8. 收获月（800 威力瞬发）：爆发窗、双目标顺劈、终战/停手前或脱离近战时施放；起手 0..3s 未挂死亡烙印前走近战位优先补烙印，始终以 Hostile 的 HarvestMoon 键校验与提交。
    private static ResolverResult GcdHarvestMoon(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked)
            return ResolverResult.NoDecision;

        if (!ctx.PackDying && ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus) && !ctx.Frame.AoeDisabled
            && !ShouldHoldOpeningHarvestMoon(in ctx)
            && (ctx.InBurst || ctx.FightEnding || ctx.DowntimeSoon || !ctx.WithinMelee || ctx.CircleHits >= 2)
            && ReaperPolicy.IsHarvestMoonReady(ctx.Frame, ctx.Native, ctx.Forecast)
            && ReaperPolicy.CanReach(ctx.Frame, HarvestMoon, ctx.Target, ctx.WithinRanged))
        {
            return IntentBuild.Gcd(HarvestMoon.Key, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    private static bool ShouldHoldOpeningHarvestMoon(in ReaperGcdContext ctx) =>
        !ctx.WithinMelee
        && ctx.DdRemaining == 0
        && !ctx.RecentlyAppliedDd
        && ctx.BurstClock.ObservedBurstCount <= 1
        && (ctx.BurstClock.SinceLastBurstStartMs is null || ctx.BurstClock.SinceLastBurstStartMs < 3_000)
        && ctx.NowMs < 3_000
        && !ctx.FightEnding
        && !ctx.DowntimeSoon
        && ctx.CircleHits < 2;

    // 9. 灵魂切割 / 灵魂钐割（+50 灵魂）：防溢出同时在 2 分钟爆发前短暂留 1 层；4 人本小怪双充能满层/临溢出交 1 留 1。
    private static ResolverResult GcdSoulGenerator(in ReaperGcdContext ctx)
    {
        if (ctx.IsPostComboLocked || ctx.Gauge.Soul > SoulCap - SoulActionGain)
            return ResolverResult.NoDecision;

        var useSoulScythe = ctx.Level >= SoulScytheLevel && ctx.CircleHits >= 3;
        var soulAction = FrameQuery.Action(ctx.Frame, useSoulScythe ? SoulScythe.Key : SoulSlice.Key);
        var mini = ctx.BuildMiniState(soulAction);
        var nearCap = ReaperPolicy.NearChargeCap(soulAction, 6_000);
        var gluttonyNeedsSoul = ctx.Level >= GluttonyLevel && !ctx.Frame.AoeDisabled
            && FrameQuery.ActionReadySoon(ctx.Frame, Gluttony.Key, 2_500)
            && ctx.Gauge.Soul < SoulCost;
        var dumpWindow = ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini);
        var hasUpcomingBurst = ReaperMicroRollout.HasUpcomingBurstWindow(in mini, ctx.ArcaneCircleCd);
        var poolSoulCharge = !ctx.Frame.BurstDisabled && !dumpWindow && hasUpcomingBurst
            && !ctx.InBurst && ctx.ArcaneCircleCd <= 15_000 && !nearCap && !gluttonyNeedsSoul;
        var saveTrashSoulCharge = ctx.SaveTrashBurst && soulAction is { MaximumCharges: > 1 } && !nearCap;

        if (!poolSoulCharge && !saveTrashSoulCharge)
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

        return PickRangedFallback(in ctx, allowHardcastHarpe: true, allowHarvestMoon: !ctx.PackDying && !ShouldHoldOpeningHarvestMoon(in ctx));
    }

    private static bool PreferGuillotine(ICombatFrame frame, byte level, bool withinMelee, int coneHits)
    {
        // 被迫离开近战时仍可用 8y 扇形消耗已有层数，避免被勾刃等普通战技取消。
        if (!withinMelee)
            return coneHits > 0;

        // 94 级起三目标断首为 600（处刑人 780），强化身位单体为 620（处刑人 820）。
        var enhanced = level >= PotencyMastery3Level
            && (ReaperPolicy.HasStatus(frame, EnhancedGibbetStatus) || ReaperPolicy.HasStatus(frame, EnhancedGallowsStatus));
        return coneHits >= (enhanced ? 4 : 3);
    }

    private static ActionCatalogEntry? PickDeathsDesign(in ReaperGcdContext ctx)
    {
        var twoTargetBurst = ctx.CircleHits == 2
            && (ctx.InBurst
                || ctx.ArcaneCircleCd <= 4_500
                || ctx.NextAllowedBurst <= 5_000
                || ctx.PerfectioLeft > 0
                || ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                || ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
                || ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus));
        if ((ctx.CircleHits >= 3 || twoTargetBurst)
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
        var combo = ctx.Frame.Player.Combo is { RemainingMs: > 0 } active ? active.LastActionId : 0;
        var nightmareThreshold = ctx.Level >= PotencyMastery3Level ? 3 : 2;
        if (!ctx.Frame.AoeDisabled && ctx.CircleHits >= nightmareThreshold
            && combo == SpinningScytheId
            && ReaperPolicy.Ready(ctx.Frame, NightmareScythe, forecast: ctx.Forecast))
        {
            return NightmareScythe;
        }

        var aoeComboThreshold = ctx.Level >= PotencyMastery3Level ? 4 : ctx.Level >= InfernalSliceLevel ? 3 : 2;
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
        if (ctx.PerfectioLeft > ctx.NextGcdMs && !ctx.Frame.AoeDisabled
            && (ctx.DdRemaining > 0 || ctx.RecentlyAppliedDd || ctx.PackDying || ctx.FightRemainingMs <= 4_000 || ctx.PerfectioLeft <= UrgentProcMs)
            && ReaperPolicy.PickReplacement(ctx.Frame, Perfectio, Communio, ctx.Native, ctx.Forecast) is { } perfectio
            && ReaperPolicy.CanReach(ctx.Frame, perfectio, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.GcdIntent(perfectio, ctx.Hostile);
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
            && !ctx.Frame.AoeDisabled
            && ReaperPolicy.ReadyOnTarget(ctx.Frame, PlentifulHarvest, ctx.Target, ctx.Distance is <= PlentifulLineRange, ctx.Native, ctx.Forecast))
        {
            return ReaperPolicy.GcdIntent(PlentifulHarvest, ctx.Hostile);
        }

        var allowHarpeSustainedDisengage = !ctx.Moving
            && !ctx.HasExecutioner
            && ctx.HasSoulReaver
            && ctx.Distance is > ConeRange and <= RangedRange
            && ctx.OutOfConeDurationMs >= 2_500L;
        return PickEnshroudFallback(in ctx, ReaperPolicy.HasStatus(ctx.Frame, EnshroudedStatus), allowHardcastHarpe: allowHarpeSustainedDisengage, Gibbet.Key);
    }

    // 兜底防死锁：若因异常状态叠加（如魂衣与妖异之镰共存）导致近战可达时消耗技仍全部不可用，回退常规战技打破死锁。
    private static ResolverResult PickEnshroudFallback(
        in ReaperGcdContext ctx,
        bool canBreakDeadlock,
        bool allowHardcastHarpe,
        ActionCatalogKey reachabilityKey)
    {
        if (PickRangedFallback(in ctx, allowHardcastHarpe: allowHardcastHarpe, allowHarvestMoon: !ctx.PackDying) is { Outcome: ResolverOutcome.Execute } ranged)
            return ranged;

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
        bool allowHardcastHarpe,
        bool allowHarvestMoon)
    {
        if (allowHarvestMoon && ReaperPolicy.HasStatus(ctx.Frame, SoulsowStatus) && !ctx.Frame.AoeDisabled
            && ReaperPolicy.IsHarvestMoonReady(ctx.Frame, ctx.Native, ctx.Forecast)
            && ReaperPolicy.CanReach(ctx.Frame, HarvestMoon, ctx.Target, ctx.WithinRanged))
        {
            return IntentBuild.Gcd(HarvestMoon.Key, ctx.Hostile);
        }

        if ((!ctx.Moving && allowHardcastHarpe || ReaperPolicy.HasStatus(ctx.Frame, EnhancedHarpeStatus))
            && ReaperPolicy.ReadyOnTarget(ctx.Frame, Harpe, ctx.Target, ctx.WithinRanged, ctx.Native, ctx.Forecast))
        {
            return ReaperPolicy.GcdIntent(Harpe, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }
}
