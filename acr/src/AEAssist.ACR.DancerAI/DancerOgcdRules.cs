using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DancerAI.DancerPolicy;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DancerOgcdRules
{
    private const long ImprovisationDoubleWeaveGcdMs = 1_300;
    private static long UrgentProcMs => (long)Math.Round(DancerTuning.Active.UrgentProcMs);

    private static readonly PriorityRule<DancerOgcdContext>[] ChannelGuardRules =
    [
        new("dnc.ogcd.improvised-finish", ImprovisedFinishRule),
        new("dnc.ogcd.channel-guard", ChannelGuardRule),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] BurstDevilmentRules =
    [
        new("dnc.ogcd.devilment-burst", DevilmentRule),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] TechnicalAndDevilmentRules =
    [
        new("dnc.ogcd.devilment", DevilmentRule),
        new("dnc.ogcd.potion", BurstPotionRule),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] FanAndFlourishRules =
    [
        new("dnc.ogcd.flourish", FlourishRule),
        new("dnc.ogcd.urgent-fan-dance-iv", UrgentFanDanceIvRule),
        new("dnc.ogcd.fan-dance-iii", FanDanceIiiRule),
        new("dnc.ogcd.overcap-feather", OvercapFeatherRule),
        new("dnc.ogcd.fan-dance-iv", FanDanceIvRule),
        new("dnc.ogcd.feather-spender", FeatherSpenderRule),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] PartnerRules =
    [
        new("dnc.ogcd.closed-position", ClosedPositionRule),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] PartnerAndShieldRules =
    [
        new("dnc.ogcd.closed-position", ClosedPositionRule),
        new("dnc.ogcd.improvisation-downtime", ImprovisationDowntimeRule),
        new("dnc.ogcd.improvisation-weave", ImprovisationWeaveRule),
    ];

    /// <summary>分层路由求值的静态 oGCD 优先级阶段表。</summary>
    internal static readonly PriorityPhase<DancerOgcdContext>[] Phases =
    [
        PriorityPhase<DancerOgcdContext>.Table(CanEvaluateChannelGuard, ChannelGuardRules),
        PriorityPhase<DancerOgcdContext>.Table(CanEvaluateBurstDevilment, BurstDevilmentRules),
        PriorityPhase<DancerOgcdContext>.Table(null, PartnerRules),
        PriorityPhase<DancerOgcdContext>.Table(CanEvaluateCombatTargetOgcd, TechnicalAndDevilmentRules),
        PriorityPhase<DancerOgcdContext>.Table(CanEvaluateCombatTargetOgcd, FanAndFlourishRules),
        PriorityPhase<DancerOgcdContext>.Table(null, PartnerAndShieldRules),
    ];

    /// <summary>按分层优先级阶段评估舞者 oGCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in DancerOgcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<DancerOgcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluateBurstDevilment(in DancerOgcdContext ctx) =>
        ctx.CanRunCombatTargetOgcd && ctx.TechBuffLeft > 0;

    private static bool CanEvaluateChannelGuard(in DancerOgcdContext ctx) =>
        ctx.ImprovisationLeft > 0
        || (!IsRecentlyFinishedImprovisation(ctx.Frame)
            && ChannelGuard.IsChannelingOrStarting(ctx.Frame, ChannelGuard.DancerImprovisationStatus, Improvisation.Key));

    private static bool CanEvaluateCombatTargetOgcd(in DancerOgcdContext ctx) =>
        ctx.CanRunCombatTargetOgcd;

    // 即兴表演生效期间：有可攻击目标时立即转即兴表演结束套盾；停手空窗期则持续引导至临期再结束。
    private static ResolverResult ImprovisedFinishRule(in DancerOgcdContext ctx) =>
        ctx.ImprovisationLeft > 0
        && (ctx.HasTarget || ctx.ImprovisationLeft <= ImprovisedFinishBeforeExpireMs)
        && PickImprovisedFinish(ctx.Frame) is { } improvisedFinish
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(improvisedFinish.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    // 仍处于即兴表演引导中（或刚起手尚未落地）且尚不能/尚未决定收尾时，阻断其他能力技防止打断引导。
    private static ResolverResult ChannelGuardRule(in DancerOgcdContext ctx) =>
        (!IsRecentlyFinishedImprovisation(ctx.Frame)
            ? ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.DancerImprovisationStatus, Improvisation.Key)
            : null) ?? ResolverResult.NoDecision;

    // 1. 战斗中未指定舞伴时优先补上闭式舞姿（若当前战技窗正就绪且有可攻击目标，让位先起 GCD 并在其后无损穿插）
    private static ResolverResult ClosedPositionRule(in DancerOgcdContext ctx) =>
        ctx.AutoPartner && ctx.Level >= ClosedPositionLevel && !HasStatus(ctx.Frame, ClosedPositionStatus)
        && !(ctx.AllowIdle && ctx.HasTarget && ctx.Frame.ExecutionWindow.CanSubmitGcd)
        && FrameQuery.ActionReadyForExplicitTarget(ctx.Frame, ClosedPosition.Key)
        && BestPartner(ctx.Frame) is { } partnerId
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(ClosedPosition.Key, target: ActionTarget.ForObjectId(partnerId)).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    // 2. 进攻之探戈：70 级以上严格绑定在技巧舞步结束后的爆发窗内使用
    private static ResolverResult DevilmentRule(in DancerOgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled || ctx.DowntimeBurstHold || ctx.TimelineBurstHold || ctx.SaveDying
            || ctx.FightRemainingMs <= 10_000
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Devilment.Key, TransitionGraceMs)
            || !Ready(ctx.Frame, Devilment))
        {
            return ResolverResult.NoDecision;
        }

        var canDevilment = ctx.Level < TechnicalStepLevel
            || ctx.Frame.AoeDisabled
            || ctx.TechBuffLeft > 0
            || HasActivePartyTechnicalFinish(ctx.Frame, 5_000)
            || ctx.RawTechCd > 95_000;
        return canDevilment ? SelfOgcd(Devilment) : ResolverResult.NoDecision;
    }

    // 2b. 爆发药：在技巧舞步前夕或爆发窗口前段使用巧力药（仅首领与木桩）。
    private static ResolverResult BurstPotionRule(in DancerOgcdContext ctx)
    {
        if (ctx.TimelineDanceHold || ctx.DowntimeBurstHold || ctx.SaveDying
            || !SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, DancerSettings.Potion, false))
        {
            return ResolverResult.NoDecision;
        }

        var burstMeat = ctx.TechBuffLeft >= 10_000
            || Remaining(ctx.Frame, DevilmentStatus) >= 10_000
            || (ctx.HasTarget && ctx.Policy.GetAllyRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) >= 10_000)
            || (ctx.InBurst && ctx.FightRemainingMs <= 32_000);
        if (!ctx.TechReadySoon && !burstMeat)
            return ResolverResult.NoDecision;

        var target = ctx.Target;
        return BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 3. 百花争艳会覆盖已有的扇舞·急预备，先消耗可用的触发；技巧舞步即将就绪时留至爆发内对齐。
    private static ResolverResult FlourishRule(in DancerOgcdContext ctx)
    {
        if (ctx.Frame.BurstDisabled || ctx.DowntimeImminent || ctx.TimelineBurstHold || ctx.SaveDying
            || ctx.FightRemainingMs <= 8_000
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Flourish.Key, TransitionGraceMs)
            || !Ready(ctx.Frame, Flourish))
        {
            return ResolverResult.NoDecision;
        }

        var mini = DancerMicroRollout.FromContext(in ctx);
        if (DancerMicroRollout.ShouldHoldForImminentTech(in mini, (int)Math.Round(DancerTuning.Active.FlourishHoldBeforeTechMs)))
            return ResolverResult.NoDecision;

        return ctx.FanDanceReady ? StrikeOgcd(FanDanceIII) : SelfOgcd(Flourish);
    }

    // 4. 扇舞·终临期抢救优先
    private static ResolverResult UrgentFanDanceIvRule(in DancerOgcdContext ctx) =>
        ctx.FourfoldLeft > 0 && ctx.FourfoldLeft <= UrgentProcMs && ctx.FanDanceFourReady
            ? StrikeOgcd(FanDanceIV)
            : ResolverResult.NoDecision;

    // 5. 扇舞·急：先于扇舞·序/破消耗，防止后续幻扇覆盖预备状态
    private static ResolverResult FanDanceIiiRule(in DancerOgcdContext ctx) =>
        ctx.FanDanceReady
            ? StrikeOgcd(FanDanceIII)
            : ResolverResult.NoDecision;

    // 6. 4 羽毛防溢出优先倾泻：避免下一发触发战技浪费 50% 幻扇概率
    private static ResolverResult OvercapFeatherRule(in DancerOgcdContext ctx) =>
        ctx.EffectiveFeathers >= FeatherCap
        && ctx.Policy.PickFeatherSpender(ctx.Frame, ctx.Level, in ctx.Target, ctx.Native) is { } overcapFan
            ? overcapFan
            : ResolverResult.NoDecision;

    // 7. 常规扇舞·终
    private static ResolverResult FanDanceIvRule(in DancerOgcdContext ctx)
    {
        if (!ctx.FanDanceFourReady)
            return ResolverResult.NoDecision;

        var mini = DancerMicroRollout.FromContext(in ctx);
        if (!ctx.FightEnding && !ctx.DowntimeImminent
            && DancerMicroRollout.ShouldWaitForTechInEarlyAllyBuff(in mini)
            && ctx.FourfoldLeft > ctx.TechCd + 7_000)
        {
            return ResolverResult.NoDecision;
        }

        return StrikeOgcd(FanDanceIV);
    }

    // 8. 扇舞·序 / 扇舞·破：爆发期或低等级消耗（技巧舞步解锁后平稳期留三扇）
    private static ResolverResult FeatherSpenderRule(in DancerOgcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanSpendFeathers(in mini)
            && ctx.Policy.PickFeatherSpender(ctx.Frame, ctx.Level, in ctx.Target, ctx.Native) is { } fanSpender
                ? fanSpender
                : ResolverResult.NoDecision;
    }

    // 9. 无可攻击目标时的战斗中停手空窗：自动开启即兴表演
    private static ResolverResult ImprovisationDowntimeRule(in DancerOgcdContext ctx) =>
        !ctx.HasTarget
        && ctx.Frame.Encounter.InCombat == true
        && ctx.AutoImprovisation && !ctx.Frame.BurstDisabled && ctx.Level >= ImprovisationLevel
        && ctx.Frame.Player.IsMoving != true
        && ctx.ImprovisationLeft <= 0
        && Remaining(ctx.Frame, ImprovisedFinishStatus) <= 0
        && ctx.FightRemainingMs > 3_000
        && CanStartImprovisation(ctx.Frame)
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(Improvisation.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    // 10. 即兴表演（120s）：在非爆发且静止的干净双插填充窗自动开启，随后由第 2 插槽立刻转为即兴表演结束套团盾
    private static ResolverResult ImprovisationWeaveRule(in DancerOgcdContext ctx) =>
        ctx.CanRunCombatTargetOgcd
        && ctx.AutoImprovisation && !ctx.Frame.BurstDisabled && ctx.Level >= ImprovisationLevel
        && ctx.Frame.Player.IsMoving != true
        && !ctx.InBurst && !ctx.TechReadySoon && ctx.TechCd > 8_000
        && !ctx.FightEnding && !ctx.DowntimeImminent && !ctx.SaveDying
        && ctx.ImprovisationLeft <= 0 && Remaining(ctx.Frame, ImprovisedFinishStatus) <= 0
        && ctx.Frame.ExecutionWindow is
        {
            CanSubmitOgcd: true,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            RemainingWeaveCapacity: >= 2,
            GcdRemainingMs: >= ImprovisationDoubleWeaveGcdMs
        }
        && CanStartImprovisation(ctx.Frame)
            ? SelfOgcd(Improvisation)
            : ResolverResult.NoDecision;
}
