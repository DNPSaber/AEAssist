using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using static AEAssist4.Jobs.Reaper.ReaperActions;
using static AEAssist4.Jobs.Reaper.ReaperJobFacts;

namespace AEAssist.ACR.ReaperAI;

/// <summary>钐镰客 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class ReaperOgcdRules
{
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

    // 2a. 夜游魂附体期间能力技：祭牲（Lv92+，仅在尚未进入首轮收割前等待临近爆发，避免占用收割后唯四织入窗导致虚空魂溢出）
    private static ResolverResult OgcdEnshroudedSacrificium(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 5)) != 0)
            return ResolverResult.NoDecision;

        var burstWaitMs = BurstWaitMs(in ctx);
        var holdForArcaneCircle = ctx.Gauge.LemureShroud >= LemureShroudCap
            && burstWaitMs is > 0 and <= 3_000
            && !ctx.InBurst
            && !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > 10_000
            && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, ArcaneCircleStatus)
            && ctx.Gauge.EnshroudedRemainingMs > 4_000;
        if (ctx.Enshrouded
            && !holdForArcaneCircle
            && !ctx.Frame.AoeDisabled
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

        return ResolverResult.NoDecision;
    }

    // 3. 神秘环（120s 团辅）：死亡烙印就绪后（或夜游魂附体中）开启，与队友双数分钟团辅同步
    private static ResolverResult OgcdArcaneCircle(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 0)) != 0)
            return ResolverResult.NoDecision;

        if (!ctx.Frame.BurstDisabled
            && !ctx.PackDying
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > 10_000
            && (ctx.Enshrouded || ctx.DdRemaining > 0 || ctx.FightEnding)
            && ctx.Level >= ArcaneCircleLevel
            && !PartyBuffOverlapQuery.HasOtherPartyMemberBuff(ctx.Frame, ArcaneCircleStatus)
            && ReaperPolicy.Ready(ctx.Frame, ArcaneCircle))
        {
            return ReaperPolicy.SelfOgcd(ArcaneCircle);
        }

        return ResolverResult.NoDecision;
    }

    // 4. 爆发药（可选设置）
    private static ResolverResult OgcdPotion(in ReaperOgcdContext ctx) =>
        (GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 1)) == 0 && ShouldDrinkPotion(in ctx)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;

    // 5. 夜游魂衣：不与妖异之镰/处刑人/完人预备冲突；支持团辅前 3.5s 提前进魂衣打双附体（4 人本残血小怪保留）。
    private static ResolverResult OgcdEnshroud(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 2)) != 0)
            return ResolverResult.NoDecision;

        if (ctx.Enshrouded
            || ctx.PackDying
            || ctx.Level < EnshroudLevel
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || (!ctx.WithinMelee && ctx.CircleHits <= 0))
        {
            return ResolverResult.NoDecision;
        }

        var idealHostExpiring = ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
            && ReaperPolicy.Remaining(ctx.Frame, IdealHostStatus) <= 6_000;
        if ((ctx.DdRemaining < 9_000 && !ctx.FightEnding && !ctx.DowntimeSoon && !idealHostExpiring)
            || !ReaperPolicy.Ready(ctx.Frame, Enshroud))
        {
            return ResolverResult.NoDecision;
        }

        if (ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus))
            return ReaperPolicy.SelfOgcd(Enshroud);

        if (ctx.Gauge.Shroud >= ShroudCost)
        {
            var mini = ctx.BuildMiniState();
            var dumpWindow = ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini);
            var burstWaitMs = BurstWaitMs(in ctx);
            var hasUpcomingBurst = ReaperMicroRollout.HasUpcomingBurstWindow(in mini, burstWaitMs);
            var preBurstEnshroud = !ctx.Frame.BurstDisabled && !ctx.DowntimeBurstHold
                && hasUpcomingBurst
                && ctx.DowntimeInMs > 15_000
                && burstWaitMs is > 0 and <= 3_000 && ctx.DdRemaining >= 10_000
                && !ReaperPolicy.HasStatus(ctx.Frame, BloodsownCircleStatus)
                && !ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus);
            var poolShroudForBurst = !ctx.Frame.BurstDisabled && !dumpWindow && hasUpcomingBurst
                && (ctx.ArcaneCircleCd <= 22_000 || ctx.NextAllowedBurst <= 22_000);

            if (ctx.InBurst || preBurstEnshroud || dumpWindow || ctx.FightEnding || ctx.DowntimeSoon
                || ctx.Gauge.Shroud >= 80 || !poolShroudForBurst)
            {
                return ReaperPolicy.SelfOgcd(Enshroud);
            }
        }

        return ResolverResult.NoDecision;
    }

    // 6. 暴食（60s CD）：授予 2 层处刑人/妖异之镰，仅在近战或有效扇形目标范围内施放，避免远程触发后被勾刃顶掉；
    //    神秘环爆发中大丰收就绪（或死亡祭祀 <= 2.5s 即将解锁）/夜游魂衣预备就绪时让位，防止 2m 暴食把第二发团契与完人挤出神秘环。
    private static ResolverResult OgcdGluttony(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 3)) != 0)
            return ResolverResult.NoDecision;

        var holdForBurstFinisher = ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus)
            || (ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                && ReaperPolicy.Remaining(ctx.Frame, BloodsownCircleStatus) <= 2_500);
        if (ctx.Enshrouded
            || ctx.PackDying
            || ctx.Level < GluttonyLevel
            || ctx.Frame.AoeDisabled
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || ReaperPolicy.HasStatus(ctx.Frame, OblatioStatus)
            || holdForBurstFinisher
            || (!ctx.WithinMelee && ctx.ConeHits < 3)
            || ctx.Gauge.Soul < SoulCost
            || (ctx.Gauge.Shroud > ShroudCap - 20 && !ctx.FightEnding)
            || (ctx.DdRemaining < 5_500 && !ctx.FightEnding && !ctx.DowntimeSoon)
            || !ReaperPolicy.ReadyOnTarget(ctx.Frame, Gluttony, ctx.Target, ctx.WithinRanged, ctx.Native))
        {
            return ResolverResult.NoDecision;
        }

        var holdForArcaneCircle = !ctx.Frame.BurstDisabled && !ctx.InBurst && !ctx.FightEnding
            && ctx.ArcaneCircleCd <= 2_500 && ctx.Gauge.Soul < SoulCap;
        if (!holdForArcaneCircle && (!ctx.TimelineBurstHold || ctx.InBurst || ctx.FightEnding || ctx.ArcaneCircleCd > 10_000))
            return ReaperPolicy.OgcdIntent(Gluttony, ctx.Hostile);

        return ResolverResult.NoDecision;
    }

    // 7. 隐匿挥割 / 绞决爪 / 缢杀爪 / 束缚挥割：防止灵魂溢出并尽量对齐团辅；
    //    大丰收或夜游魂衣预备就绪时让位，防止插刀把第二发团契与完人挤出神秘环。
    private static ResolverResult OgcdBloodStalk(in ReaperOgcdContext ctx)
    {
        if ((GetEffectiveSuppressedOgcdMask(in ctx) & (1UL << 4)) != 0)
            return ResolverResult.NoDecision;

        var holdForBurstFinisher = (ctx.Level >= EnshroudLevel && ReaperPolicy.HasStatus(ctx.Frame, IdealHostStatus))
            || (ctx.Level >= PlentifulHarvestLevel && !ctx.Frame.AoeDisabled
                && ReaperPolicy.HasStatus(ctx.Frame, ImmortalSacrificeStatus)
                && ReaperPolicy.Remaining(ctx.Frame, BloodsownCircleStatus) <= 2_500);
        if (ctx.Enshrouded
            || ctx.Level < BloodStalkLevel
            || ctx.HasReaverOrExecutioner
            || ctx.HasPerfectio
            || holdForBurstFinisher
            || ctx.Gauge.Soul < SoulCost
            || (ctx.Gauge.Shroud > ShroudCap - 10 && !ctx.FightEnding)
            || (ctx.DdRemaining <= 0 && !ctx.FightEnding))
        {
            return ResolverResult.NoDecision;
        }

        var mini = ctx.BuildMiniState();
        var dumpWindow = ReaperMicroRollout.IsEndOrDowntimeDumpWindow(in mini);
        var gluttonyCd = ReaperPolicy.GluttonyCooldown(ctx.Frame);
        var gluttonySoon = ctx.Level >= GluttonyLevel && !ctx.Frame.AoeDisabled && gluttonyCd <= 4_500;
        var burstWaitMs = BurstWaitMs(in ctx);
        var hasUpcomingBurst = ReaperMicroRollout.HasUpcomingBurstWindow(in mini, burstWaitMs);
        var needShroudForBurst = ctx.Level >= EnshroudLevel
            && !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && hasUpcomingBurst
            && ctx.Gauge.Shroud < ShroudCost
            && burstWaitMs is >= 0 and <= 10_000;
        var poolSoulForBurst = !ctx.Frame.BurstDisabled && !dumpWindow && hasUpcomingBurst
            && (ctx.ArcaneCircleCd <= 18_000 || ctx.NextAllowedBurst <= 18_000);

        if ((!gluttonySoon || ctx.Gauge.Soul >= SoulCap || dumpWindow || ctx.FightEnding)
            && (ctx.Gauge.Soul >= 90 || ctx.InBurst || dumpWindow || ctx.FightEnding || ctx.DowntimeSoon || needShroudForBurst
                || (gluttonyCd > 8_000 && (!poolSoulForBurst || ctx.Gauge.Soul >= 80))))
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
        }

        return ResolverResult.NoDecision;
    }

    private static long BurstWaitMs(in ReaperOgcdContext ctx) =>
        ctx.TimelineBurstHold ? Math.Max(ctx.ArcaneCircleCd, ctx.NextAllowedBurst) : ctx.ArcaneCircleCd;

    internal static bool ShouldDrinkPotion(in ReaperOgcdContext ctx)
    {
        if (!SettingQuery.ReadBoolOrDefault(ctx.Context, ReaperSettings.Potion, false) || !ctx.WithinMelee)
            return false;

        var burstWaitMs = BurstWaitMs(in ctx);
        var preBurstPotion = !ctx.Enshrouded
            && !ctx.Frame.BurstDisabled
            && !ctx.DowntimeBurstHold
            && ctx.DowntimeInMs > 20_000
            && ctx.Level >= EnshroudLevel
            && ctx.Gauge.Shroud >= ShroudCost
            && burstWaitMs is > 0 and <= 4_500;

        var inBurstWindow = ctx.ArcaneCircleLeft > 12_000
            || (ctx.InBurst
                && ctx.BurstClock.IsWithinBurstWindow(postStartMs: 25_000, preStartMs: 5_000));

        return (preBurstPotion || inBurstWindow)
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in ctx.Target, ctx.FightRemainingMs, ctx.DowntimeInMs);
    }
}
