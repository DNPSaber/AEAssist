using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs.Pictomancer;
using static AEAssist.ACR.PictomancerAI.PictomancerPolicy;
using static AEAssist4.Jobs.Pictomancer.PictomancerActions;
using static AEAssist4.Jobs.Pictomancer.PictomancerJobFacts;

namespace AEAssist.ACR.PictomancerAI;

/// <summary>绘灵法师 oGCD 分层优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class PictomancerOgcdRules
{
    /// <summary>战斗阶段 oGCD 优先级规则表。</summary>
    public static readonly PriorityRule<PictomancerContext>[] Rules =
    [
        new("pct.ogcd.starry-muse", StarryMuseRule),
        new("pct.ogcd.capping-creature-muse", CappingCreatureMuse),
        new("pct.ogcd.subtractive-palette", SubtractivePalette),
        new("pct.ogcd.potion", BurstPotion),
        new("pct.ogcd.portrait", PortraitRule),
        new("pct.ogcd.creature-muse", CreatureMuseRule),
        new("pct.ogcd.hammer-muse", HammerMuseRule),
        new("pct.ogcd.swiftcast", SwiftcastRule),
    ];

    private static readonly PriorityPhase<PictomancerContext>[] Phases =
    [
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => ctx.HasState && ctx.Frame.Encounter.InCombat == true && ctx.HasTarget,
            Rules),
    ];

    /// <summary>在给定单帧上下文中评估 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in PictomancerContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<PictomancerContext>(Phases, in ctx, out matchedRuleId);

    private static ResolverResult StarryMuseRule(in PictomancerContext ctx)
    {
        var stationaryForStarry = !ctx.Pack.IsDungeonTrash || IsSettledForStarry(ctx.Frame, ctx.Motion);
        return ctx.StarryReady && !ctx.StarryPending && !ctx.Moving && stationaryForStarry && !ctx.HoldDungeonBurst
            && !ctx.WaitForAllyStarry && !ctx.OpeningNeedsWing && !ctx.TimelineBurstHold && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > 8_000
            && (ctx.Frame.ExecutionWindow.SecondHalfOpen || ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd)
            ? Ability(StarryMuse, allowIdle: true)
            : ResolverResult.NoDecision;
    }

    // 1.5. 爆发药（可选开关，双数分钟星空爆发窗口开启）。
    private static ResolverResult BurstPotion(in PictomancerContext ctx)
    {
        if (!SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, PictomancerSettings.Potion, false)
            || ctx.HoldDungeonBurst
            || ctx.TimelineBurstHold
            || ctx.DowntimeBurstHold)
        {
            return ResolverResult.NoDecision;
        }

        var clock = ctx.BurstClock;
        var raid = ctx.RaidBurst;
        var inBurstWindow = clock.ObservedBurstCount == 0
            || clock.IsWithinBurstWindow(22_000, preStartMs: 2_500)
            || raid.RemainingMs > 0;
        if (!inBurstWindow)
            return ResolverResult.NoDecision;

        return (ctx.StarryLeft > 0
                || ctx.InHighBuff
                || (ctx.Level < 70 && ctx.HasSubtracting))
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 满层或即将溢出生物构想时优先消耗，避免停机恢复期后持续卡层数。
    private static ResolverResult CappingCreatureMuse(in PictomancerContext ctx) =>
        ctx.CanMuse && !ctx.HoldDungeonBurst && !ctx.OverwritesPortrait
        && ctx.CreatureMuse is { } cappingCreature && WillCap(ctx.Frame, cappingCreature, 4_500)
            ? Strike(cappingCreature)
            : ResolverResult.NoDecision;

    private static ResolverResult SubtractivePalette(in PictomancerContext ctx)
    {
        var freePalette = HasStatus(ctx.Frame, FreePalette);
        var spendBeforeStarry = ctx.StarryCd is > 0 and <= 3500
            && !ctx.TimelineBurstHold && !ctx.DowntimeBurstHold
            && (ctx.Level < CometLevel || ctx.Gauge.Paint > 0);
        var imminent = !ctx.Frame.BurstDisabled && ctx.StarryCd <= (ctx.Cleave2 ? 12_000 : PaletteReserveMs);

        return !ctx.StarryPending && !ctx.PalettePending
            && !ctx.HasSubtracting && (!ctx.HasInverted || ctx.Frame.AoeDisabled) && (freePalette || ctx.Gauge.Palette >= PaletteCost)
            && (!imminent || freePalette || spendBeforeStarry || ctx.Gauge.Palette == PaletteCap || ctx.SpendBurst)
            && (!ctx.FightEnding || ctx.FightRemainingMs >= 5_000 || ctx.Gauge.Paint > 0)
            && Ready(ctx.Frame, Palette)
            ? Ability(Palette)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult PortraitRule(in PictomancerContext ctx)
    {
        var portraitReserve = ctx.Portrait == Madeen ? MadeenReserveMs : PortraitReserveMs;
        return !ctx.StarryPending && ctx.CanPortrait && !ctx.HoldDungeonBurst
            && (ctx.OverwritesPortrait && ctx.SpendMuse || ctx.SpendBurst || ctx.Frame.BurstDisabled
                || ctx.StarryCd > portraitReserve || (ctx.InHighBuff && ctx.StarryCd > 8_000))
            ? Strike(ctx.Portrait)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult CreatureMuseRule(in PictomancerContext ctx) =>
        !ctx.StarryPending && ctx.SpendMuse && !ctx.OverwritesPortrait && ctx.CreatureMuse is { } creature
            ? Strike(creature)
            : ResolverResult.NoDecision;

    private static ResolverResult HammerMuseRule(in PictomancerContext ctx) =>
        !ctx.Frame.AoeDisabled && !ctx.HoldDungeonBurst
        && (ctx.Gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) != 0 && ctx.HammerLeft == 0 && !ctx.HammerPending
        && (!ctx.DowntimeImminent || ctx.Moving || ctx.FightEnding)
        && (ctx.SpendBurst || !ctx.Frame.BurstDisabled && ctx.StarryCd <= 3500 || ctx.Aoe
            || (ctx.Level >= HammerComboLevel && ctx.StarryCd > 30_000 && WillCap(ctx.Frame, HammerMuse, ctx.StarryCd))
            || ctx.Moving || ctx.Frame.BurstDisabled || ctx.Level < HammerComboLevel)
        && Ready(ctx.Frame, HammerMuse)
            ? Ability(HammerMuse, allowIdle: ctx.Moving)
            : ResolverResult.NoDecision;

    private static ResolverResult SwiftcastRule(in PictomancerContext ctx)
    {
        var movingWithoutInstant = ctx.Moving && (ctx.Frame.AoeDisabled || ctx.Gauge.Paint == 0
            && ctx.HammerLeft == 0 && !ctx.HammerPending && Remaining(ctx.Frame, RainbowReady) == 0 && Remaining(ctx.Frame, PrismReady) == 0);
        return !ctx.HoldDungeonBurst
            && movingWithoutInstant
            && Remaining(ctx.Frame, Swift) == 0
            && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            && Ready(ctx.Frame, Swiftcast)
            ? Ability(Swiftcast, allowIdle: true)
            : ResolverResult.NoDecision;
    }
}
