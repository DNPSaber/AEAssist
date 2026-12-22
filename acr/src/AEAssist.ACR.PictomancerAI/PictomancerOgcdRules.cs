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

    // GCD 空闲帧（刚开星空还没出下一个 GCD）只评估可安全空插的自身能力技：
    // 先开星空，再补减色混合（未满 100 级没有瞬发终结技时），移动中补重锤构想。
    private static readonly PriorityRule<PictomancerContext>[] IdleRules =
    [
        new("pct.ogcd.idle-starry-muse", StarryMuseRule),
        new("pct.ogcd.idle-subtractive-palette", IdleSubtractivePalette),
        new("pct.ogcd.idle-hammer-muse", IdleHammerMuse),
        new("pct.ogcd.idle-swiftcast", SwiftcastRule),
    ];

    private static readonly PriorityPhase<PictomancerContext>[] IdlePhases =
    [
        PriorityPhase<PictomancerContext>.Table(
            static (in PictomancerContext ctx) => ctx.HasState && ctx.Frame.Encounter.InCombat == true && ctx.HasTarget,
            IdleRules),
    ];

    /// <summary>在给定单帧上下文中评估 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in PictomancerContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<PictomancerContext>(Phases, in ctx, out matchedRuleId);

    /// <summary>在 GCD 空闲帧评估可空插的自身能力技（意图仍须 AllowIdleOgcd）。</summary>
    public static ResolverResult EvaluateIdle(in PictomancerContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<PictomancerContext>(IdlePhases, in ctx, out matchedRuleId);

    // 空闲链只收确实带 AllowIdleOgcd 的分支：普通减色（量谱足够）与非移动重锤不在此命中，避免遮蔽后面的即刻咏唱。
    private static ResolverResult IdleSubtractivePalette(in PictomancerContext ctx) =>
        ctx.NeedsStarryPaletteWeave ? SubtractivePalette(in ctx) : ResolverResult.NoDecision;

    private static ResolverResult IdleHammerMuse(in PictomancerContext ctx) =>
        ctx.Moving ? HammerMuseRule(in ctx) : ResolverResult.NoDecision;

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
        if (ctx.NeedsHammerForPotionWeave
            || !SettingQuery.ReadBoolOrDefault(ctx.ResolverContext, PictomancerSettings.Potion, false)
            || ctx.HoldDungeonBurst
            || ctx.TimelineBurstHold
            || ctx.DowntimeBurstHold)
        {
            return ResolverResult.NoDecision;
        }

        var preStartMs = (long)Math.Round(PictomancerTuning.Active.PotionPreStartMs);
        var burst = ctx.BurstWindow;
        var inBurstWindow = burst.OwnBurstCount == 0
            || burst.IsWithinBurstWindow(22_000, preStartMs: preStartMs);
        if (!inBurstWindow)
            return ResolverResult.NoDecision;

        var canPreStarryPotion = !ctx.OpeningNeedsWing && !ctx.Frame.BurstDisabled && ctx.StarryCd <= preStartMs;
        return (ctx.StarryLeft > 0
                || ctx.InHighBuff
                || canPreStarryPotion
                || (ctx.Level < 70 && ctx.HasSubtracting))
            && BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, ctx.Target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 满层或即将溢出生物构想时优先消耗，避免停机恢复期后持续卡层数。
    private static ResolverResult CappingCreatureMuse(in PictomancerContext ctx) =>
        ctx.CanMuse && !ctx.HoldDungeonBurst && !ctx.OverwritesPortrait
        && ctx.CreatureMuse is { } cappingCreature
        && WillCap(ctx.Frame, cappingCreature, (long)Math.Round(PictomancerTuning.Active.CreatureOgcdCapGuardMs))
            ? Strike(cappingCreature)
            : ResolverResult.NoDecision;

    private static ResolverResult SubtractivePalette(in PictomancerContext ctx)
    {
        // 星空内爆发药尚未织入且仅有单插时，先开重锤构想借重锤 2.5s 复唱为减色 + 爆发药双插腾窗。
        if (ctx.NeedsHammerForPotionWeave)
            return ResolverResult.NoDecision;

        ref readonly var tune = ref PictomancerTuning.Active;
        var preStarryLeadMs = (long)Math.Round(tune.PreStarryPaletteLeadMs);
        var paletteReserveMs = (long)Math.Round(tune.PaletteReserveMs);
        var freePalette = HasStatus(ctx.Frame, FreePalette);
        var spendBeforeStarry = preStarryLeadMs > 0
            && ctx.StarryCd is > 0 && ctx.StarryCd <= preStarryLeadMs
            && !ctx.TimelineBurstHold && !ctx.DowntimeBurstHold
            && (ctx.Level < CometLevel || ctx.Gauge.Paint > 0);
        var imminent = !ctx.Frame.BurstDisabled && ctx.StarryCd <= (ctx.Cleave2 ? 12_000 : paletteReserveMs);

        return !ctx.StarryPending && !ctx.PalettePending
            && !ctx.HasSubtracting && !ctx.HasInverted && (freePalette || ctx.Gauge.Palette >= PaletteCost)
            && (!imminent || freePalette || spendBeforeStarry || ctx.Gauge.Palette == PaletteCap || ctx.SpendBurst)
            && (!ctx.FightEnding || ctx.FightRemainingMs >= 5_000 || ctx.Gauge.Paint > 0)
            && Ready(ctx.Frame, Palette)
            // GCD 空闲帧（刚开星空还没出下一个 GCD）允许先把这份白拿的减色混合插进去。
            ? Ability(Palette, allowIdle: ctx.NeedsStarryPaletteWeave)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult PortraitRule(in PictomancerContext ctx)
    {
        if (ctx.StarryPending || ctx.NeedsHammerForPotionWeave || !ctx.CanPortrait || ctx.HoldDungeonBurst)
            return ResolverResult.NoDecision;

        var state = PictomancerMicroRollout.FromContext(in ctx);
        return PictomancerMicroRollout.ShouldReleasePortrait(in state, ctx.CanMuse, ctx.SpendMuse)
            ? Strike(ctx.Portrait)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult CreatureMuseRule(in PictomancerContext ctx) =>
        !ctx.StarryPending && !ctx.NeedsHammerForPotionWeave && ctx.SpendMuse && !ctx.OverwritesPortrait && ctx.CreatureMuse is { } creature
            ? Strike(creature)
            : ResolverResult.NoDecision;

    private static ResolverResult HammerMuseRule(in PictomancerContext ctx) =>
        !ctx.HoldDungeonBurst
        && (ctx.Gauge.CanvasFlags & PictomancerCanvasFlags.Weapon) != 0 && ctx.HammerLeft == 0 && !ctx.HammerPending
        && (!ctx.DowntimeImminent || ctx.Moving || ctx.FightEnding)
        && (ctx.SpendBurst || !ctx.Frame.BurstDisabled && ctx.StarryCd <= (long)Math.Round(PictomancerTuning.Active.HammerHoldBeforeStarryMs) || ctx.Aoe
            || ctx.FillerHammer
            || ctx.Moving || ctx.Frame.BurstDisabled || ctx.Level < HammerComboLevel)
        && Ready(ctx.Frame, HammerMuse)
            ? Ability(HammerMuse, allowIdle: ctx.Moving)
            : ResolverResult.NoDecision;

    private static ResolverResult SwiftcastRule(in PictomancerContext ctx)
    {
        if (ctx.HoldDungeonBurst
            || Remaining(ctx.Frame, Swift) > 0
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || !Ready(ctx.Frame, Swiftcast))
        {
            return ResolverResult.NoDecision;
        }

        var paintLimit = ctx.HasSubtracting && !ctx.HasInverted
            ? (int)Math.Round(PictomancerTuning.Active.SwiftMoveMaxPaintWithSubtractive)
            : 0;
        var movingWithoutInstant = ctx.Moving
            && ctx.Gauge.Paint <= paintLimit && !ctx.IsCometReady
            && ctx.HammerLeft == 0 && !ctx.HammerPending && Remaining(ctx.Frame, RainbowReady) == 0 && Remaining(ctx.Frame, PrismReady) == 0;

        var finalGcdRainbow = ctx.IsFinalGcdForSwiftRainbow
            && Ready(ctx.Frame, Rainbow, ctx.NativeTarget, forecast: true);

        var fillerCastMs = FrameQuery.Action(ctx.Frame, ctx.Filler.Key)?.CastTimeMs ?? 0;
        var effectiveRemMs = ctx.EffectiveWindowRemainingMs;
        var castRescue = !ctx.Moving
            && !ctx.IsHolyReady
            && !ctx.IsPrismReady
            && !ctx.IsRainbowReady
            && !ctx.IsCometReady
            && ctx.Hammer is null
            && fillerCastMs > 0
            && effectiveRemMs > 150
            && effectiveRemMs <= fillerCastMs + 150;

        return movingWithoutInstant || finalGcdRainbow || castRescue
            ? Ability(Swiftcast, allowIdle: true)
            : ResolverResult.NoDecision;
    }
}
