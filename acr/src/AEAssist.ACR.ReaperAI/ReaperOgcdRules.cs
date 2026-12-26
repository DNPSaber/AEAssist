using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ReaperOgcdRules
{
    private const long ArcaneCrestMinLeadMs = 450;
    private const long ArcaneCrestMaxLeadMs = 4_400;
    private const long ArcaneCrestDebounceMs = 1_500;

    /// <summary>团辅与爆发药阶段 oGCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperOgcdContext>[] BurstUtilityRules =
    [
        new("rpr.ogcd.arcane-circle", OgcdArcaneCircle),
        new("rpr.ogcd.potion", OgcdPotion),
    ];

    /// <summary>夜游魂附体阶段 oGCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperOgcdContext>[] EnshroudedRules =
    [
        new("rpr.ogcd.enshrouded-sacrificium", OgcdEnshroudedSacrificium),
        new("rpr.ogcd.enshrouded-lemure", OgcdEnshroudedLemure),
    ];

    /// <summary>魂衣与灵魂消耗阶段 oGCD 优先级规则表。</summary>
    internal static readonly PriorityRule<ReaperOgcdContext>[] SoulAndShroudRules =
    [
        new("rpr.ogcd.enshroud", OgcdEnshroud),
        new("rpr.ogcd.gluttony", OgcdGluttony),
        new("rpr.ogcd.blood-stalk", OgcdBloodStalk),
    ];

    private static readonly PriorityPhase<ReaperOgcdContext>[] Phases =
    [
        PriorityPhase<ReaperOgcdContext>.Rule(
            "rpr.ogcd.residual-override",
            ReaperResidualOverride.EvaluateOgcd,
            guard: static (in ReaperOgcdContext ctx) => ReaperResidualOverride.IsActive && IsResidualOgcdEnabled(in ctx)),
        PriorityPhase<ReaperOgcdContext>.Rule("rpr.ogcd.arcane-circle", OgcdArcaneCircle),
        PriorityPhase<ReaperOgcdContext>.Rule(
            "rpr.ogcd.true-north-early",
            OgcdEarlyTrueNorth,
            static (in ReaperOgcdContext ctx) => !ctx.Enshrouded),
        PriorityPhase<ReaperOgcdContext>.Table(
            static (in ReaperOgcdContext ctx) => ctx.Enshrouded,
            EnshroudedRules),
        PriorityPhase<ReaperOgcdContext>.Rule("rpr.ogcd.potion", OgcdPotion),
        PriorityPhase<ReaperOgcdContext>.Table(
            static (in ReaperOgcdContext ctx) =>
                !ctx.Enshrouded
                && !ctx.HasReaverOrExecutioner
                && !ctx.HasPerfectio
                && !ctx.PendingSoulOrShroudTransition,
            SoulAndShroudRules),
        PriorityPhase<ReaperOgcdContext>.Rule(
            "rpr.ogcd.true-north",
            OgcdTrueNorth,
            static (in ReaperOgcdContext ctx) => !ctx.Enshrouded),
        PriorityPhase<ReaperOgcdContext>.Rule(
            "rpr.ogcd.arcane-crest",
            OgcdArcaneCrest,
            static (in ReaperOgcdContext ctx) => !ctx.Enshrouded),
    ];

    private static bool IsResidualOgcdEnabled(in ReaperOgcdContext ctx) =>
        !ctx.PendingSoulOrShroudTransition
        && ctx.Level >= MaxLevel
        && ctx.CircleHits <= 1
        && ctx.ConeHits <= 1
        && !ctx.Frame.BurstDisabled
        && !ctx.PackDying;

    private static ulong GetEffectiveSuppressedOgcdMask(in ReaperOgcdContext ctx)
    {
        if (!ReaperResidualOverride.HasSuppressRules || !IsResidualOgcdEnabled(in ctx))
            return 0UL;

        return ReaperResidualOverride.GetSuppressedOgcdMask(in ctx);
    }

    /// <summary>按分层优先级阶段求值钐镰客 oGCD 动作并输出命中规则标识。</summary>
    public static ResolverResult Evaluate(in ReaperOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<ReaperOgcdContext>(Phases, in ctx, out matchedRuleId);

    // 2a. 夜游魂附体期间能力技：祭牲（Lv92+，仅在尚未进入首轮收割前等待临近爆发，避免占用收割后唯四单插窗导致漏打夜游魂切割）
    private static ResolverResult OgcdEnshroudedSacrificium(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        var burstWaitMs = BurstWaitMs(in ctx);
        var holdForArcaneCircle = ctx.Gauge.LemureShroud >= LemureShroudCap
            && burstWaitMs is > 0 and <= 4_500
            && !ctx.InBurst
            && !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > 10_000
            && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, ArcaneCircleStatus)
            && ctx.Gauge.EnshroudedRemainingMs > 4_000;
        var waitForEnshroudDd = ctx.DdRemaining == 0
            && !ctx.FightEnding
            && !ctx.PackDying
            && !ctx.IsDyingSingleNonBossAdd
            && ctx.Gauge.LemureShroud >= 2
            && ctx.Gauge.EnshroudedRemainingMs >= 7_000;
        if (ctx.Enshrouded
            && !holdForArcaneCircle
            && !waitForEnshroudDd
            && ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
            && ReaperPolicy.PickReplacement(ctx.Frame, Sacrificium, Gluttony, ctx.Native) is { } sacrificium
            && ReaperPolicy.CanReach(ctx.Frame, sacrificium, ctx.Target, ctx.WithinRanged))
        {
            return ReaperPolicy.OgcdIntent(sacrificium, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 2b. 夜游魂附体期间能力技：夜游魂切割/钐割（虚空魂 >= 2）
    private static ResolverResult OgcdEnshroudedLemure(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 6)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Enshrouded || ctx.Gauge.VoidShroud < VoidShroudCost)
            return ResolverResult.NoDecision;

        if (ctx.ConeHits >= 3
            && ReaperPolicy.PickReplacement(ctx.Frame, LemuresScythe, GrimSwathe, ctx.Native) is { } lemureScythe
            && ReaperPolicy.CanReach(ctx.Frame, lemureScythe, ctx.Target, ctx.Distance is <= ConeRange))
        {
            return ReaperPolicy.OgcdIntent(lemureScythe, ctx.Hostile);
        }

        if (ReaperPolicy.PickReplacement(ctx.Frame, LemuresSlice, BloodStalk, ctx.Native) is { } lemureSlice
            && ReaperPolicy.CanReach(ctx.Frame, lemureSlice, ctx.Target, ctx.WithinMelee))
        {
            return ReaperPolicy.OgcdIntent(lemureSlice, ctx.Hostile);
        }

        // 脱离 3 码近战但仍处于 8 码扇形范围内时，用夜游魂钐割消耗虚空魂避免溢出浪费。
        if (!ctx.WithinMelee
            && !ctx.Frame.AoeDisabled
            && ReaperPolicy.PickReplacement(ctx.Frame, LemuresScythe, GrimSwathe, ctx.Native) is { } fallbackScythe
            && ReaperPolicy.CanReach(ctx.Frame, fallbackScythe, ctx.Target, ctx.Distance is <= ConeRange))
        {
            return ReaperPolicy.OgcdIntent(fallbackScythe, ctx.Hostile);
        }

        return ResolverResult.NoDecision;
    }

    // 3. 神秘环（120s 团辅）：死亡烙印就绪后（或夜游魂附体中）开启，支持 1G/2G/3G 起手拍数与暴食工整轴对齐。
    private static ResolverResult OgcdArcaneCircle(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Frame.BurstDisabled
            || ctx.PackDying
            || ctx.TimelineBurstHold
            || ctx.DowntimeBurstHold
            || ctx.FightRemainingMs <= 10_000
            || (!ctx.Enshrouded && ctx.DdRemaining <= 0 && !ctx.FightEnding)
            || ctx.Level < ArcaneCircleLevel
            || PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, ArcaneCircleStatus)
            || !ReaperPolicy.Ready(ctx.Frame, ArcaneCircle))
        {
            return ResolverResult.NoDecision;
        }

        // 开场起手神秘环拍数对齐（仅非附体且进战前 10s 内生效）
        if (!ctx.Enshrouded && ctx.CombatElapsedMs < 10_000 && ctx.Gauge.Shroud < ShroudCost)
        {
            var openerTiming = ReaperBudget.ParseOpenerTiming(SettingQuery.ReadOptionOrDefault(ctx.Context, ReaperSettings.OpenerArcaneGcd, ReaperSettings.OpenerGcd1));
            if (openerTiming == ReaperOpenerArcaneTiming.Gcd2
                && ctx.Gauge.Soul < SoulCost
                && ctx.CombatElapsedMs < 5_000)
            {
                return ResolverResult.NoDecision;
            }

            if (openerTiming == ReaperOpenerArcaneTiming.Gcd3
                && ctx.CombatElapsedMs < 7_500
                && ctx.Gauge.Soul < SoulCost)
            {
                return ResolverResult.NoDecision;
            }
        }

        // 错峰停手后复工双附体保护：已蓄满 50+ 魂衣且未在附体/连段中时，先让位给夜游魂衣开启一附体，使神秘环落在首格收割后并覆盖完整双附体 + 完人。
        var burstMode = ReaperBudget.ParseBurstMode(SettingQuery.ReadOptionOrDefault(ctx.Context, ReaperSettings.BurstMode, ReaperSettings.BurstModeAuto));
        if (!ctx.Enshrouded
            && ctx.CombatElapsedMs > 15_000
            && burstMode != ReaperBurstMode.StandardGluttony
            && ctx.Level >= PlentifulHarvestLevel
            && !ctx.FightEnding
            && !ctx.DowntimeSoon
            && ctx.DowntimeInMs > 15_000
            && !ctx.HasReaverOrExecutioner
            && !ctx.HasPerfectio
            && !ctx.PendingSoulOrShroudTransition
            && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
            && ctx.Gauge.Shroud >= ShroudCost
            && ctx.DdRemaining >= 10_000
            && (ctx.WithinMelee || ctx.HasNearbyHostileInCircle || ctx.ConeHits >= 2)
            && SettingQuery.ReadBoolOrDefault(ctx.Context, ReaperSettings.AutoEnshroud, true)
            && ReaperPolicy.Ready(ctx.Frame, Enshroud))
        {
            return ResolverResult.NoDecision;
        }

        // 暴食工整轴模式：常规期若暴食即将就绪且灵魂足够则略等齐开
        if (burstMode == ReaperBurstMode.StandardGluttony
            && !ctx.Enshrouded
            && ctx.Level >= GluttonyLevel
            && ctx.GluttonyCd is > 0 and <= 2_500
            && ctx.Gauge.Soul >= SoulCost)
        {
            return ResolverResult.NoDecision;
        }

        return ReaperPolicy.SelfOgcd(ArcaneCircle);
    }

    // 4. 力量爆发药（支持 0-6 / 2-8 节奏与夜游魂附体 1.5s GCD 内 800ms 织入窗，覆盖完整三附体爆发）
    private static ResolverResult OgcdPotion(in ReaperOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) == 0 && ShouldDrinkPotion(in ctx)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;

    // 5. 夜游魂衣：受 auto-enshroud 开关与魂衣数学预算引擎驱动；支持双/三附体提前进窗、Order B 三附体与停手止损。
    private static ResolverResult OgcdEnshroud(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Enshrouded
            || ctx.PackDying
            || ctx.Level < EnshroudLevel
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || (!ctx.WithinMelee && !ctx.HasNearbyHostileInCircle && ctx.ConeHits < 2)
            || !SettingQuery.ReadBoolOrDefault(ctx.Context, ReaperSettings.AutoEnshroud, true))
        {
            return ResolverResult.NoDecision;
        }

        var hasIdealHost = ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus);
        var idealHostExpiring = hasIdealHost && ReaperPolicy.Remaining(ctx.Frame, IdealHostStatus) <= 6_000;
        if ((ctx.DdRemaining < 9_000 && !ctx.FightEnding && !ctx.DowntimeSoon && !idealHostExpiring)
            || !ReaperPolicy.Ready(ctx.Frame, Enshroud))
        {
            return ResolverResult.NoDecision;
        }

        // 终战前至少留足 1.6s（可打出收割 + 700 威力祭牲或团契）；非终战停手前仍需 >= 4.5s 避免白耗魂衣
        var tooShortForAnyEnshroud = ctx.FightRemainingMs < 1_600
            || (!ctx.FightEnding && ctx.DowntimeInMs is > 0 and < 4_500);

        if (hasIdealHost)
            return (!tooShortForAnyEnshroud || idealHostExpiring) ? ReaperPolicy.SelfOgcd(Enshroud) : ResolverResult.NoDecision;

        if (ctx.Gauge.Shroud < ShroudCost || tooShortForAnyEnshroud || ctx.IsDyingSingleNonBossAdd)
            return ResolverResult.NoDecision;

        var plan = ctx.EvaluatePlan();

        // 三附体 Order B 顺序保护：大丰收已解锁（死亡祭祀已结束）时，常规/三附体窗先打大丰收 → 免费二附体 → 完人再接 50 魂衣附体；
        // 终战最后 23s 内（非三附体）改用 Order A（50 魂衣附体 → 大丰收 → 免费附体 → 瞬发完人收尾），省去完人后 2.5s GCD 拖尾避免末轮附体被截断。
        if (ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
            && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
            && (plan.TripleBurstActive || ctx.FightRemainingMs > 23_000))
        {
            return ResolverResult.NoDecision;
        }

        if (plan.PreBurstEnshroudReady
            || ctx.InBurst
            || plan.TripleBurstActive
            || plan.CanAffordFillerEnshroud)
        {
            return ReaperPolicy.SelfOgcd(Enshroud);
        }

        return ResolverResult.NoDecision;
    }

    // 6. 暴食（60s CD）：授予 2 层处刑人/妖异之镰与 +20 魂衣；大丰收/夜游魂衣预备/停手前与双附体让位保护。
    private static ResolverResult OgcdGluttony(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        // 1–2 目标下仅在死亡祭祀 <= 2.5s 时让位大丰收（保障起手 1G 神秘环后立即接暴食）；3+ 目标群攻下提前至 < 4.5s 让位以最大化顺劈团辅覆盖
        var bloodsownYieldMs = ctx.ConeHits >= 3 ? 4_500 : 2_500;
        var holdForBurstFinisher = ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
            || (ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                && ReaperPolicy.Remaining(ctx.Frame, BloodsownCircleStatus) <= bloodsownYieldMs);
        if (ctx.Enshrouded
            || ctx.PackDying
            || ctx.IsDyingSingleNonBossAdd
            || ctx.Level < GluttonyLevel
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
            || holdForBurstFinisher
            || (!ctx.WithinMelee && ctx.ConeHits < 2 && !(ctx.ConeHits >= 1 && (ctx.Gauge.Soul >= 90 || ctx.FightEnding)))
            || ctx.Gauge.Soul < SoulCost
            || (ctx.Gauge.Shroud > ShroudCap - 20 && !ctx.FightEnding)
            || (ctx.DdRemaining < 5_500 && !ctx.FightEnding && !ctx.DowntimeSoon)
            || (!ctx.FightEnding && ctx.DowntimeInMs is > 0 and < 2_800)
            || !ReaperPolicy.ReadyOnTarget(ctx.Frame, Gluttony, ctx.Target, ctx.WithinRanged, ctx.Native))
        {
            return ResolverResult.NoDecision;
        }

        // 3G 神秘环起手未开启前暂缓暴食以便对齐
        var openerTiming = ReaperBudget.ParseOpenerTiming(SettingQuery.ReadOptionOrDefault(ctx.Context, ReaperSettings.OpenerArcaneGcd, ReaperSettings.OpenerGcd1));
        if (!ctx.Frame.BurstDisabled && ctx.CombatElapsedMs < 7_500
            && openerTiming == ReaperOpenerArcaneTiming.Gcd3
            && ctx.ArcaneCircleCd <= 0)
        {
            return ResolverResult.NoDecision;
        }

        var plan = ctx.EvaluatePlan();
        if (plan.ShouldHoldGluttonyForBurst)
            return ResolverResult.NoDecision;

        if (!ctx.TimelineBurstHold || ctx.InBurst || ctx.FightEnding || ctx.ArcaneCircleCd > 10_000)
            return ReaperPolicy.OgcdIntent(Gluttony, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 7. 隐匿挥割 / 绞决爪 / 缢杀爪 / 束缚挥割：防止灵魂溢出并按目标魂衣（50/100）在爆发前及时补齐魂衣。
    private static ResolverResult OgcdBloodStalk(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        var holdForBurstFinisher = (ctx.Level >= EnshroudLevel && ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus))
            || (ctx.Level >= PlentifulHarvestLevel
                && ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                && ReaperPolicy.Remaining(ctx.Frame, BloodsownCircleStatus) <= 2_500);
        var ddTooShortForReaver = ctx.DdRemaining <= 0
            || (ctx.DdRemaining < ctx.GcdRemainingMs
                && !ctx.DowntimeSoon
                && !ctx.PackDying
                && !ctx.IsDyingSingleNonBossAdd
                && ctx.Gauge.Soul < SoulCap);
        if (ctx.Enshrouded
            || ctx.Level < BloodStalkLevel
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || holdForBurstFinisher
            || ctx.Gauge.Soul < SoulCost
            || (ctx.Gauge.Shroud > ShroudCap - 10 && !ctx.FightEnding)
            || (ddTooShortForReaver && !ctx.FightEnding))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.BuildMiniState();
        var dumpWindow = ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini);
        var gluttonyCd = ctx.GluttonyCd;
        var gluttonySoon = ctx.Level >= GluttonyLevel && gluttonyCd <= 4_500;
        var soulAction = FrameQuery.Action(ctx.Frame, SoulSlice.Key);
        var soulSliceBeforeGluttony = soulAction is { CurrentCharges: >= 1 }
            || (soulAction?.NextChargeRemainingMs is { } nextSoulMs && nextSoulMs <= gluttonyCd);
        var gluttonyNeedsCurrentSoul = ctx.Level >= GluttonyLevel
            && gluttonyCd <= 14_000
            && !soulSliceBeforeGluttony
            && ctx.Gauge.Soul < 90;
        var plan = ctx.EvaluatePlan();
        var hasUpcomingBurst = ReaperMicroRollout.HasUpcomingBurstWindow(in mini, plan.TimeToNextBurstMs);
        var needShroudForBurst = ctx.Level >= EnshroudLevel
            && !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && hasUpcomingBurst
            && plan.TargetShroudForBurst > ctx.Gauge.Shroud
            && plan.TimeToNextBurstMs <= 20_000;
        var poolSoulForBurst = !ctx.Frame.BurstDisabled && !dumpWindow && hasUpcomingBurst
            && !needShroudForBurst && plan.TimeToNextBurstMs <= 18_000;

        var medicatedActive = ReaperPolicy.Remaining(ctx.Frame, BurstPotionGuard.MedicatedStatusId) > 0;
        var soulAtOrNearCap = ctx.Gauge.Soul >= SoulCap
            || (ctx.Gauge.Soul >= 90 && (!poolSoulForBurst || plan.TimeToNextBurstMs > 3_500));

        if ((!gluttonySoon || ctx.Gauge.Soul >= SoulCap || dumpWindow || ctx.FightEnding)
            && (soulAtOrNearCap || ctx.InBurst || (medicatedActive && !poolSoulForBurst) || dumpWindow || ctx.FightEnding || ctx.DowntimeSoon || needShroudForBurst
                || (gluttonyCd > 8_000 && !gluttonyNeedsCurrentSoul && !poolSoulForBurst)))
        {
            var hasUnveiled = ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
                || ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus);
            if (ctx.ConeHits >= (hasUnveiled ? 4 : 3)
                && ReaperPolicy.ReadyOnTarget(ctx.Frame, GrimSwathe, ctx.Target, ctx.Distance is <= ConeRange, ctx.Native))
            {
                return ReaperPolicy.OgcdIntent(GrimSwathe, ctx.Hostile);
            }

            if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGallowsStatus)
                && ReaperPolicy.PickReplacement(ctx.Frame, UnveiledGallows, BloodStalk, ctx.Native) is { } unveiledGallows
                && ReaperPolicy.CanReach(ctx.Frame, unveiledGallows, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.OgcdIntent(unveiledGallows, ctx.Hostile);
            }

            if (ReaperPolicy.HasStatus(ctx.Frame, EnhancedGibbetStatus)
                && ReaperPolicy.PickReplacement(ctx.Frame, UnveiledGibbet, BloodStalk, ctx.Native) is { } unveiledGibbet
                && ReaperPolicy.CanReach(ctx.Frame, unveiledGibbet, ctx.Target, ctx.WithinMelee))
            {
                return ReaperPolicy.OgcdIntent(unveiledGibbet, ctx.Hostile);
            }

            if (ReaperPolicy.ReadyOnTarget(ctx.Frame, BloodStalk, ctx.Target, ctx.WithinMelee, ctx.Native))
                return ReaperPolicy.OgcdIntent(BloodStalk, ctx.Hostile);

            // 脱离 3 码近战但在 8 码扇形内且未快速贴近时，仅在双目标顺劈或终战收尾才回退束缚挥割；
            // 单目标非终战禁止用 140 威力束缚挥割生成无法用断首消耗的妖异之镰（避免离圈后被勾刃顶掉浪费灵魂与魂衣）。
            if (!ctx.WithinMelee
                && !ctx.Frame.AoeDisabled
                && !ctx.ApproachingMeleeSoon
                && (ctx.ConeHits >= 2 || ctx.FightEnding)
                && ReaperPolicy.ReadyOnTarget(ctx.Frame, GrimSwathe, ctx.Target, ctx.Distance is <= ConeRange, ctx.Native))
            {
                return ReaperPolicy.OgcdIntent(GrimSwathe, ctx.Hostile);
            }
        }

        return ResolverResult.NoDecision;
    }

    // 4b. 爆发拥挤提前真北：仅当宿主全局真北规划器确认身位锁窗并下发 EarlyWeaveNow 时抢先穿插。
    private static ResolverResult OgcdEarlyTrueNorth(in ReaperOgcdContext ctx)
    {
        if (!MeleePositionalQuery.IsEarlyWeaveTrueNorthRequested(ctx.Frame, in ctx.Target, ctx.Frame.WorldHints.MeleePositional))
            return ResolverResult.NoDecision;

        return EvaluateTrueNorthCore(in ctx);
    }

    // 8. 精准自动真北：目标非全向、下一发真实 GCD 需要背/侧身位（已持有或在途妖异之镰/处刑人），
    //    遵循宿主全局真北协同指令，无反馈时回退末段插槽几何判定；未持且未在途时不误抢真北。
    private static ResolverResult OgcdTrueNorth(in ReaperOgcdContext ctx)
    {
        if (!ctx.HasReaverOrExecutioner && !ReaperPolicy.IsReaverOrExecutionerPending(ctx.Frame))
            return ResolverResult.NoDecision;

        return EvaluateTrueNorthCore(in ctx);
    }

    private static ResolverResult EvaluateTrueNorthCore(in ReaperOgcdContext ctx)
    {
        if (ctx.Level < TrueNorthLevel)
            return ResolverResult.NoDecision;

        var feedback = ctx.Frame.WorldHints.MeleePositional;
        if (!MeleePositionalQuery.CanWeaveSelfBuffTrueNorthInRange(
            ctx.WithinMelee,
            ctx.Distance,
            ctx.ApproachingMeleeSoon,
            in feedback,
            ctx.Target.ObjectId))
        {
            return ResolverResult.NoDecision;
        }

        var plan = ctx.Policy.EvaluatePositionalPlan(ctx.Frame, ctx.Context);
        if (ReaperPositional.ShouldWeaveTrueNorth(
            ctx.Frame,
            TrueNorth,
            in ctx.Target,
            in plan,
            in feedback,
            ctx.DowntimeInMs))
        {
            return ReaperPolicy.SelfOgcd(TrueNorth);
        }

        return ResolverResult.NoDecision;
    }

    // 9. 常规主动神秘纹：严格排在全部进攻能力技与真北之后（零进攻抢占），无威力损失获取 10% 护盾与破盾后 250 威力全队 HoT。
    private static ResolverResult OgcdArcaneCrest(in ReaperOgcdContext ctx) =>
        ctx.AutoArcaneCrestEnabled
        && TrySelectProactiveArcaneCrest(ctx.Frame, ctx.Policy.RefreshTimeline(), ctx.NowMs, ctx.Level)
            ? ReaperPolicy.SelfOgcd(ArcaneCrest)
            : ResolverResult.NoDecision;

    /// <summary>无目标停手/转场期间的主动神秘纹兜底（独立于自动减伤开关，用于接住转场全屏 AoE 并触发全队 HoT）。</summary>
    internal static ResolverResult TrySelectUntargetableArcaneCrest(
        ICombatFrame frame,
        ICallbackContext? context,
        AcrTimelineView timeline,
        long nowMs,
        byte level) =>
        SettingQuery.ReadBoolOrDefault(context, ReaperSettings.AutoArcaneCrest, true)
        && TrySelectProactiveArcaneCrest(frame, timeline, nowMs, level)
            ? ReaperPolicy.SelfOgcd(ArcaneCrest)
            : ResolverResult.NoDecision;

    private static bool TrySelectProactiveArcaneCrest(
        ICombatFrame frame,
        AcrTimelineView timeline,
        long nowMs,
        byte level) =>
        level >= ArcaneCrestLevel
        && !ReaperPolicy.HasStatus(frame, CrestOfTimeBorrowedStatus)
        && !ReaperPolicy.HasStatus(frame, CrestOfTimeBorrowedAltStatus)
        && !PendingEffectQuery.IsActionOnDebounce(frame, ArcaneCrest.Key, ArcaneCrestDebounceMs)
        && ReaperPolicy.Ready(frame, ArcaneCrest)
        && MeleeMitigationQuery.TryGetGuaranteedIncomingHitMs(
            frame,
            timeline,
            nowMs,
            ArcaneCrestMinLeadMs,
            ArcaneCrestMaxLeadMs,
            out _);

    private static long BurstWaitMs(in ReaperOgcdContext ctx) =>
        ctx.TimelineBurstHold ? Math.Max(ctx.ArcaneCircleCd, ctx.NextAllowedBurst) : ctx.ArcaneCircleCd;

    internal static bool ShouldDrinkPotion(in ReaperOgcdContext ctx)
    {
        if (!ctx.Frame.AutoPotionEnabled
            || (!ctx.WithinMelee && ctx.Distance is not <= ConeRange))
            return false;

        var plan = ctx.EvaluatePlan();
        return plan.ShouldDrinkPotionNow
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);
    }
}
