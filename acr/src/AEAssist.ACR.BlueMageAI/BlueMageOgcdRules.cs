using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.BlueMageAI.BlueMagePolicy;
using static AEAssist4.Jobs.BlueMage.BlueMageActions;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist.ACR.BlueMageAI;

/// <summary>青魔法师 oGCD 分阶段纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class BlueMageOgcdRules
{
    private static readonly PriorityPhaseGuard<BlueMageOgcdContext> CanRunSurpanakhaChainGuard =
        static (in BlueMageOgcdContext ctx) => ctx.CanRunSurpanakhaChain;

    private static readonly PriorityPhaseGuard<BlueMageOgcdContext> CanRunCombatOgcdGuard =
        static (in BlueMageOgcdContext ctx) => ctx.CanRunCombatOgcd;

    /// <summary>常规战斗能力技优先级表。</summary>
    internal static readonly PriorityRule<BlueMageOgcdContext>[] CombatOgcdRules =
    [
        new("blu.ogcd.potion", BurstPotionRule),
        new("blu.ogcd.major-120s", Major120sRule),
        new("blu.ogcd.surpanakha", SurpanakhaRule),
        new("blu.ogcd.mid-primals", MidPrimalsRule),
        new("blu.ogcd.short-primals", ShortPrimalsRule),
        new("blu.ogcd.phantom-flurry", PhantomFlurryRule),
        new("blu.ogcd.swiftcast", SwiftcastRule),
    ];

    /// <summary>分阶段静态 oGCD 优先级链。</summary>
    private static readonly PriorityPhase<BlueMageOgcdContext>[] Phases =
    [
        PriorityPhase<BlueMageOgcdContext>.Rule("blu.ogcd.swiftcast-raise", SwiftcastRaiseRule),
        PriorityPhase<BlueMageOgcdContext>.Rule("blu.ogcd.surpanakha-chain", SurpanakhaChainRule, CanRunSurpanakhaChainGuard),
        PriorityPhase<BlueMageOgcdContext>.Table(CanRunCombatOgcdGuard, CombatOgcdRules),
    ];

    /// <summary>按分阶段优先级链评估青魔法师 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in BlueMageOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases(Phases, in ctx, out matchedRuleId);

    private static ResolverResult SwiftcastRaiseRule(in BlueMageOgcdContext ctx) =>
        ctx.HealEnabled
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
        && BlueMageHealing.NeedsSwiftcastForRaise(ctx.Frame)
            ? IntentBuild.Ogcd(Swiftcast.Key, target: ActionTarget.Self)
            : ResolverResult.NoDecision;

    // 1. 穿甲散弹连击中优先续满 4 段，防止其他能力技/魔法破坏连击层数（含状态落地前防抖阻断）。
    private static ResolverResult SurpanakhaChainRule(in BlueMageOgcdContext ctx)
    {
        if (ctx.Frame.AoeDisabled || !IsTargetInSelfAoe(ctx.Frame, in ctx.Target, SurpanakhaRadius))
            return ResolverResult.NoDecision;

        var inChainOrStarting = HasStatus(ctx.Frame, SurpanakhaFuryStatus)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Surpanakha.Key, 1_500);
        if (!inChainOrStarting)
            return ResolverResult.NoDecision;

        if (Ready(ctx.Frame, Surpanakha))
            return IntentBuild.Ogcd(Surpanakha.Key, target: ActionTarget.Self);

        return FrameQuery.Action(ctx.Frame, Surpanakha.Key) is { IsUnlocked: true, CurrentCharges: > 0 }
            ? ResolverResult.StopLane
            : ResolverResult.NoDecision;
    }

    // 1b. 爆发药：在月之笛爆发前夕或狂战士化/大爆发期间使用意力药（仅首领与木桩）。
    private static ResolverResult BurstPotionRule(in BlueMageOgcdContext ctx)
    {
        if (ctx.HoldBurst || ctx.TimelineBurstHold || ctx.DowntimeBurstHold
            || !SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, BlueMageSettings.Potion, false))
        {
            return ResolverResult.NoDecision;
        }

        var inBurstWindow = ctx.WaxingLeft > 0
            || ctx.HoldForMoonFlute
            || (!ctx.MoonFluteAvailable && ctx.SpendMajorBurst && !ctx.FightEnding);
        if (!inBurstWindow)
            return ResolverResult.NoDecision;

        var target = ctx.Target;
        return BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 2. 120s 超级爆发能力技（月下彼岸花 / 如意大旋风 / 咕噜咕噜 / 终有一死）。
    private static ResolverResult Major120sRule(in BlueMageOgcdContext ctx)
    {
        if (ctx.HoldBurst || !ctx.SpendMajorBurst || !ctx.AoeEnabled)
            return ResolverResult.NoDecision;

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, NightbloomRadius) && Ready(ctx.Frame, Nightbloom))
        {
            // 终战或黑名单无法跳满 DoT 时切如意大旋风（600p 直伤）。
            if ((ctx.FightEnding || ctx.DotBlacklisted || ctx.NextDowntimeInMs is > 0 and <= 15_000)
                && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BothEndsRadius)
                && Ready(ctx.Frame, BothEnds))
            {
                return IntentBuild.Ogcd(BothEnds.Key, target: ActionTarget.Self);
            }

            if (!ctx.DotBlacklisted)
                return IntentBuild.Ogcd(Nightbloom.Key, target: ActionTarget.Self);
        }

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BothEndsRadius) && Ready(ctx.Frame, BothEnds)
            && (!IsSpellAvailable(ctx.Frame, Nightbloom) || !IsTargetInSelfAoe(ctx.Frame, in ctx.Target, NightbloomRadius)
                || ctx.DotBlacklisted || ctx.FightEnding))
        {
            return IntentBuild.Ogcd(BothEnds.Key, target: ActionTarget.Self);
        }

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, SeaShantyRadius) && Ready(ctx.Frame, SeaShanty))
            return IntentBuild.Ogcd(SeaShanty.Key, target: ActionTarget.Self);

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BeingMortalRadius) && Ready(ctx.Frame, BeingMortal))
            return IntentBuild.Ogcd(BeingMortal.Key, target: ActionTarget.Self);

        return ResolverResult.NoDecision;
    }

    // 3. 穿甲散弹（月之笛内高收益四连倾泻或常态防溢出，残血小怪波次保留）。
    private static ResolverResult SurpanakhaRule(in BlueMageOgcdContext ctx)
    {
        if (ctx.HoldBurst || !ctx.AoeEnabled
            || !IsTargetInSelfAoe(ctx.Frame, in ctx.Target, SurpanakhaRadius)
            || !Ready(ctx.Frame, Surpanakha))
        {
            return ResolverResult.NoDecision;
        }

        var charges = FrameQuery.Action(ctx.Frame, Surpanakha.Key)?.CurrentCharges ?? 0;
        var willCap = WillCap(ctx.Frame, Surpanakha, 6_000);
        return (ctx.WaxingLeft >= 3_000 && charges >= 2)
            || !ctx.MoonFluteAvailable
            || ctx.FightEnding
            || (!ctx.HoldForMoonFlute && (charges >= 4 || willCap))
                ? IntentBuild.Ogcd(Surpanakha.Key, target: ActionTarget.Self)
                : ResolverResult.NoDecision;
    }

    // 4. 60s / 90s 蛮神能力技（轰雷 / 冰雪乱舞 / 正义飞踢 / 类星体）。
    private static ResolverResult MidPrimalsRule(in BlueMageOgcdContext ctx)
    {
        if (!ctx.AoeEnabled)
            return ResolverResult.NoDecision;

        var holdMidOgcd = ctx.HoldBurst || ctx.HoldForMoonFlute
            || (ctx.MoonFluteAvailable && ctx.WaxingLeft == 0 && !ctx.FightEnding
                && !ctx.DotBlacklisted
                && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, NightbloomRadius)
                && IsSpellAvailable(ctx.Frame, Nightbloom)
                && CooldownRemaining(ctx.Frame, Nightbloom) <= 8_000);
        if (holdMidOgcd)
            return ResolverResult.NoDecision;

        if (Ready(ctx.Frame, ShockStrike, ctx.Native) && IsTargetReachable(ctx.Frame, ShockStrike, in ctx.Target, AttackRange))
            return IntentBuild.Ogcd(ShockStrike.Key);

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, GlassDanceRadius) && Ready(ctx.Frame, GlassDance)
            && (ctx.WaxingLeft > 0 || !ctx.MoonFluteAvailable || ctx.FightEnding || CooldownRemaining(ctx.Frame, Nightbloom) > 25_000))
        {
            return IntentBuild.Ogcd(GlassDance.Key, target: ActionTarget.Self);
        }

        if (ctx.Frame.WorldHints.IsDashSafe != false
            && ctx.Frame.WorldHints.ImminentSpecialMode != WorldSpecialMode.NoMovement
            && Ready(ctx.Frame, JKick, ctx.Native)
            && IsTargetReachable(ctx.Frame, JKick, in ctx.Target, AttackRange))
        {
            return IntentBuild.Ogcd(JKick.Key);
        }

        if (IsTargetInSelfAoe(ctx.Frame, in ctx.Target, QuasarRadius) && Ready(ctx.Frame, Quasar))
            return IntentBuild.Ogcd(Quasar.Key, target: ActionTarget.Self);

        return ResolverResult.NoDecision;
    }

    // 5. 30s 蛮神能力技（地火喷发 / 飞翎雨）。
    private static ResolverResult ShortPrimalsRule(in BlueMageOgcdContext ctx)
    {
        if (!ctx.AoeEnabled)
            return ResolverResult.NoDecision;

        var holdShortOgcd = ctx.HoldForMoonFlute && CooldownRemaining(ctx.Frame, MoonFlute) <= 3_000
            && HasMajorBurstReadySoon(ctx.Frame, in ctx.Target, ctx.DotBlacklisted, 4_000);
        if (holdShortOgcd || ctx.Target.PositionYalms is not { } targetPos || !Geometry.IsFinite(targetPos))
            return ResolverResult.NoDecision;

        var preferEruption = ctx.WaxingLeft > 0 || ctx.FightRemainingMs < 6_000 || ctx.DotBlacklisted
            || ctx.NextDowntimeInMs is > 0 and <= 6_000;
        if (preferEruption && Ready(ctx.Frame, Eruption) && TargetQuery.CanReach(ctx.Frame, Eruption.Key, in ctx.Target, AttackRange))
            return IntentBuild.Ogcd(Eruption.Key, target: ActionTarget.ForLocation(targetPos));

        if (Ready(ctx.Frame, FeatherRain) && TargetQuery.CanReach(ctx.Frame, FeatherRain.Key, in ctx.Target, FeatherRainRange))
            return IntentBuild.Ogcd(FeatherRain.Key, target: ActionTarget.ForLocation(targetPos));

        if (Ready(ctx.Frame, Eruption) && TargetQuery.CanReach(ctx.Frame, Eruption.Key, in ctx.Target, AttackRange))
            return IntentBuild.Ogcd(Eruption.Key, target: ActionTarget.ForLocation(targetPos));

        return ResolverResult.NoDecision;
    }

    // 6. 鬼宿脚收尾：月之笛结束前最后约 6 秒或其余爆发倾泻完毕后引导（移动或残血保留）。
    private static ResolverResult PhantomFlurryRule(in BlueMageOgcdContext ctx) =>
        !ctx.HoldBurst
        && ctx.Frame.Player.IsMoving != true
        && ctx.AoeEnabled
        && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, PhantomFlurryRadius)
        && Ready(ctx.Frame, PhantomFlurry)
        && (!ctx.MoonFluteAvailable || ctx.FightEnding || ctx.WaxingLeft is >= 1_500 and <= 6_500)
            ? IntentBuild.Ogcd(PhantomFlurry.Key, target: ActionTarget.Self)
            : ResolverResult.NoDecision;

    // 7. 即刻咏唱：移动无可用瞬发 GCD、瞬发开启月之笛或加速月之笛内高威力长读条魔法（经前瞻核验）。
    private static ResolverResult SwiftcastRule(in BlueMageOgcdContext ctx)
    {
        if (ctx.Level < SwiftcastLevel
            || HasStatus(ctx.Frame, SwiftcastStatus)
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Swiftcast.Key, 1_500)
            || !Ready(ctx.Frame, Swiftcast))
            return ResolverResult.NoDecision;

        var canApplyLongDot = !ctx.DotBlacklisted && !ctx.HoldBurst && ctx.FightRemainingMs >= 18_000 && ctx.NextDowntimeInMs > 12_000;
        var pendingBreath = canApplyLongDot
            && IsTargetInSelfAoe(ctx.Frame, in ctx.Target, BreathOfMagicRadius)
            && IsSpellAvailable(ctx.Frame, BreathOfMagic)
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, BreathOfMagic.Key, StatusLandGuardMs)
            && TargetStatusRemaining(ctx.Frame, ctx.Target.ObjectId, BreathOfMagicStatus) <= BreathRefreshMs;
        var pendingMortal = canApplyLongDot
            && ctx.FightRemainingMs >= 24_000
            && IsSpellAvailable(ctx.Frame, MortalFlame)
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, MortalFlame.Key, StatusLandGuardMs)
            && TargetStatusRemaining(ctx.Frame, ctx.Target.ObjectId, MortalFlameStatus) <= 0;
        var pendingWhistle = IsSpellAvailable(ctx.Frame, Whistle)
            && IsSpellAvailable(ctx.Frame, TripleTrident)
            && CooldownRemaining(ctx.Frame, TripleTrident) <= 5_000
            && IsTargetReachable(ctx.Frame, TripleTrident, in ctx.Target, MeleeRange)
            && !HasStatus(ctx.Frame, HarmonizeStatus)
            && !FrameQuery.RecentlyUsedAction(ctx.Frame, Whistle.Key, StatusLandGuardMs)
            && !HasStatus(ctx.Frame, BristleStatus);
        var swiftForMoonFlute = !ctx.HoldBurst
            && ctx.MoonFluteAvailable
            && ctx.WaxingLeft == 0
            && !ctx.TimelineBurstHold
            && !ctx.DowntimeBurstHold
            && ctx.FightRemainingMs > 18_000
            && !pendingBreath
            && !pendingMortal
            && !pendingWhistle
            && HasMajorBurstReady(ctx.Frame, in ctx.Target, ctx.DotBlacklisted);

        var moving = ctx.Frame.Player.IsMoving == true;
        var hasReadyInstantForMovement = false;
        var nextGcdNeedsCast = false;
        if (moving)
        {
            var instantGcd = ctx.Policy.PickGcd(
                ctx.Frame, ctx.Target, ctx.CircleHits, GcdEvalMode.ForecastLosslessInstant, ctx.CallbackContext, out _);
            hasReadyInstantForMovement = instantGcd.Outcome == ResolverOutcome.Execute
                && (FrameQuery.Action(ctx.Frame, instantGcd.Intent.ActionKey)?.CastTimeMs ?? 0) <= 0;
        }
        else
        {
            var nextGcd = ctx.Policy.PickGcd(
                ctx.Frame, ctx.Target, ctx.CircleHits, GcdEvalMode.ForecastConstrained, ctx.CallbackContext, out _);
            nextGcdNeedsCast = nextGcd.Outcome == ResolverOutcome.Execute
                && (FrameQuery.Action(ctx.Frame, nextGcd.Intent.ActionKey)?.CastTimeMs ?? 0) > 0;
        }

        var swiftForMoving = moving
            && !ctx.HoldBurst
            && (!hasReadyInstantForMovement || swiftForMoonFlute);
        var swiftForWaxingBurst = !moving
            && !ctx.HoldBurst
            && nextGcdNeedsCast
            && ctx.WaxingLeft is >= 2_000 and <= 8_000
            && ((Ready(ctx.Frame, MatraMagic, ctx.Native, forecast: true) && IsTargetReachable(ctx.Frame, MatraMagic, in ctx.Target, AttackRange))
                || (Ready(ctx.Frame, RoseOfDestruction, ctx.Native, forecast: true) && IsTargetReachable(ctx.Frame, RoseOfDestruction, in ctx.Target, AttackRange)));

        return swiftForMoving || (!moving && swiftForMoonFlute && nextGcdNeedsCast) || swiftForWaxingBurst
            ? ResolverResult.Execute(IntentBuild.Ogcd(Swiftcast.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;
    }
}
