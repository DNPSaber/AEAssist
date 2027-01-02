using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DancerAI.DancerPolicy;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者 oGCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DancerOgcdRules
{
    private const long MaxBurstWeaveWaitMs = 100;
    internal const string BurstWeaveWaitRuleId = "dnc.ogcd.reserve-burst-weave";
    private const long HoldFeathersBeforeFlourishMs = 1_000;
    private const long ClearFanDanceBeforeFlourishMs = 5_000;
    private const int FlourishBurstAlignWindowMs = 15_000;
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
        new("dnc.ogcd.reserve-finish-devilment", ReserveFinishDevilment),
    ];

    private static readonly PriorityRule<DancerOgcdContext>[] FanAndFlourishRules =
    [
        new("dnc.ogcd.flourish", FlourishRule),
        new("dnc.ogcd.potion", BurstPotionRule),
        new("dnc.ogcd.urgent-fan-dance-iv", UrgentFanDanceIvRule),
        new(BurstWeaveWaitRuleId, ReserveBurstWeave),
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
        ctx.Frame.AutoMitigationEnabled
        && ctx.ImprovisationLeft > 0
        && (ctx.HasTarget || ctx.ImprovisationLeft <= ImprovisedFinishBeforeExpireMs)
        && PickImprovisedFinish(ctx.Frame) is { } improvisedFinish
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(improvisedFinish.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    // 仍处于即兴表演引导中（或刚起手尚未落地）且尚不能/尚未决定收尾时，阻断其他能力技防止打断引导。
    private static ResolverResult ChannelGuardRule(in DancerOgcdContext ctx) =>
        (!IsRecentlyFinishedImprovisation(ctx.Frame)
            ? ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.DancerImprovisationStatus, Improvisation.Key)
            : null) ?? ResolverResult.NoDecision;

    // 1. 战斗中未指定舞伴时优先补上闭式舞姿（若当前战技窗正就绪且有可攻击目标，让位先起 GCD 并在其后无损穿插）
    private static ResolverResult ClosedPositionRule(in DancerOgcdContext ctx) =>
        ctx.AutoPartner && ctx.Level >= ClosedPositionLevel && !HasStatus(ctx.Frame, ClosedPositionStatus)
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, ClosedPosition.Key, TransitionGraceMs)
        && !(ctx.AllowIdle && ctx.HasTarget && ctx.Frame.ExecutionWindow.CanSubmitGcd)
        && BestPartner(ctx.Frame) is { } partnerId
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(ClosedPosition.Key, target: ActionTarget.ForObjectId(partnerId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    // 预留与实际出手共用爆发、时间轴、停手和在途判断。
    private static bool CanPlanDevilment(in DancerOgcdContext ctx) =>
        ctx.Level >= DevilmentLevel && !ctx.Frame.BurstDisabled && !ctx.DowntimeBurstHold
        && !ctx.TimelineBurstHold && !ctx.SaveDying && ctx.FightRemainingMs > 10_000
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Devilment.Key, TransitionGraceMs)
        && (ctx.Level < TechnicalStepLevel || ctx.TechBuffLeft > 0 || ctx.RawTechCd > 95_000);

    private static bool CanPlanFlourish(in DancerOgcdContext ctx)
    {
        if (ctx.Level < FlourishLevel || ctx.Frame.BurstDisabled || ctx.DowntimeImminent
            || ctx.TimelineBurstHold || ctx.SaveDying || ctx.FightRemainingMs <= 8_000
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Flourish.Key, TransitionGraceMs))
            return false;

        var mini = DancerMicroRollout.FromContext(in ctx);
        if (DancerMicroRollout.ShouldHoldForImminentTech(in mini, (int)Math.Round(DancerTuning.Active.FlourishHoldBeforeTechMs)))
            return false;

        return !ShouldWaitForDevilmentInBurst(in ctx);
    }

    // 已进入 120s 爆发窗但探戈尚在冷却（超出同 GCD 双插预留上限 100ms、且将于本轮大舞内就绪）时，
    // 暂缓百花等待探戈开启后再施放，避免百花触发的结束动作/扇舞·终打在探戈之外。
    private static bool ShouldWaitForDevilmentInBurst(in DancerOgcdContext ctx)
    {
        if (Remaining(ctx.Frame, DevilmentStatus) > 0
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Devilment.Key, TransitionGraceMs)
            || !CanPlanDevilment(in ctx))
        {
            return false;
        }

        var devilmentState = FrameQuery.Action(ctx.Frame, Devilment.Key);
        return devilmentState is { IsUnlocked: true, CooldownRemainingMs: > MaxBurstWeaveWaitMs and <= FlourishBurstAlignWindowMs and var devCd }
            && (ctx.TechBuffLeft <= 0 || devCd < ctx.TechBuffLeft);
    }

    private static bool DueWithin(in DancerOgcdContext ctx, in ActionCatalogEntry action, long ms)
    {
        var state = FrameQuery.Action(ctx.Frame, action.Key);
        return state is { CooldownRemainingMs: > 0 }
            && ActionReadyQuery.TryReadyByResolved(state, action, ms, ctx.Frame.AoeDisabled, out var resolved)
            && resolved == action.CanonicalId;
    }

    // 宿主在动画锁解除后才开放能力技。扣除一次穿插的后摇、延迟和安全余量后再考虑等待。
    private static long BurstWeaveWaitMs(in DancerOgcdContext ctx)
    {
        var window = ctx.Frame.ExecutionWindow;
        if (ctx.Frame.Encounter.InCombat != true || !window.CanSubmitOgcd || window.RemainingWeaveCapacity < 1
            || window.AnimationLockRemainingMs is > 0
            || window.GcdRemainingMs is not > 0 || window.WeaveLockBudgetMs is not > 0
            || window.EstimatedLatencyMs is not >= 0 || window.SafetyMarginMs is not >= 0)
            return 0;

        return Math.Max(0, window.GcdRemainingMs.Value - window.WeaveLockBudgetMs.Value
            - window.EstimatedLatencyMs.Value - window.SafetyMarginMs.Value);
    }

    private static ResolverResult DevilmentRule(in DancerOgcdContext ctx) =>
        Ready(ctx.Frame, Devilment) && CanPlanDevilment(in ctx)
            ? SelfOgcd(Devilment)
            : ResolverResult.NoDecision;

    // 自身技巧舞步收尾的 1.5 秒内，优先把唯一的穿插机会留给即将就绪的探戈。
    private static ResolverResult ReserveFinishDevilment(in DancerOgcdContext ctx) =>
        ctx.Frame.ExecutionWindow.GcdDurationMs == FinishGcdMs
        && ctx.TechBuffLeft > TechnicalFinishDurationMs - FinishGcdMs
        && Math.Min(MaxBurstWeaveWaitMs, BurstWeaveWaitMs(in ctx)) is > 0 and var wait
        && DueWithin(in ctx, Devilment, wait) && CanPlanDevilment(in ctx)
        && !(ctx.FourfoldLeft > 0 && ctx.FourfoldLeft <= UrgentProcMs && ctx.FanDanceFourReady)
        && !(ctx.FanDanceReady && Remaining(ctx.Frame, ThreefoldFanDanceStatus) <= UrgentProcMs)
            ? ResolverResult.StopLane
            : ResolverResult.NoDecision;

    // 2b. 爆发药：在技巧舞步前夕或爆发窗口前段使用巧力药（仅首领与木桩）。
    private static ResolverResult BurstPotionRule(in DancerOgcdContext ctx)
    {
        if (ctx.TimelineDanceHold || ctx.DowntimeBurstHold || ctx.SaveDying
            || !ctx.Frame.AutoPotionEnabled)
        {
            return ResolverResult.NoDecision;
        }

        var burstMeat = ctx.TechBuffLeft >= 10_000
            || Remaining(ctx.Frame, DevilmentStatus) >= 10_000
            || (ctx.HasTarget && ctx.Policy.GetAllyRaidBuffRemainingMs(ctx.Frame, ctx.Target.ObjectId) >= 10_000)
            || ((ctx.InBurst || ctx.TechCd > ctx.FightRemainingMs) && ctx.FightRemainingMs <= 32_000);
        if (!ctx.TechReadySoon && !burstMeat)
            return ResolverResult.NoDecision;

        var target = ctx.Target;
        return BurstPotionGuard.CanUse(ctx.Frame, Potion.Key, in target, ctx.FightRemainingMs, ctx.NextDowntimeInMs)
            ? IntentBuild.Potion(Potion.Key)
            : ResolverResult.NoDecision;
    }

    // 3. 百花争艳会覆盖已有的扇舞·急预备，先消耗可用的触发。
    private static ResolverResult FlourishRule(in DancerOgcdContext ctx) =>
        Ready(ctx.Frame, Flourish) && CanPlanFlourish(in ctx)
            ? ctx.FanDanceReady ? StrikeOgcd(FanDanceIII) : SelfOgcd(Flourish)
            : ResolverResult.NoDecision;

    // 4. 扇舞·终临期抢救优先
    private static ResolverResult UrgentFanDanceIvRule(in DancerOgcdContext ctx) =>
        ctx.FourfoldLeft > 0 && ctx.FourfoldLeft <= UrgentProcMs && ctx.FanDanceFourReady
            ? StrikeOgcd(FanDanceIV)
            : ResolverResult.NoDecision;

    // 仅停止本帧能力技选择，下一帧重新检查。百花前 5 秒优先清掉已有的扇舞·急。
    private static ResolverResult ReserveBurstWeave(in DancerOgcdContext ctx)
    {
        var wait = BurstWeaveWaitMs(in ctx);
        if (wait == 0)
            return ResolverResult.NoDecision;

        var reserveDevilment = DueWithin(in ctx, Devilment, Math.Min(wait, MaxBurstWeaveWaitMs)) && CanPlanDevilment(in ctx);
        var reserveFlourish = FlourishWaitCooldown(in ctx, out _) is not null;
        if (!reserveDevilment && !reserveFlourish)
            return ResolverResult.NoDecision;

        if (ctx.FanDanceReady && (reserveFlourish || Remaining(ctx.Frame, ThreefoldFanDanceStatus) <= UrgentProcMs
            || (DueWithin(in ctx, Flourish, ClearFanDanceBeforeFlourishMs) && CanPlanFlourish(in ctx))))
            return ResolverResult.NoDecision;

        return ResolverResult.StopLane;
    }

    internal static long? FlourishWaitCooldown(in DancerOgcdContext ctx, out long weaveBudgetMs)
    {
        weaveBudgetMs = BurstWeaveWaitMs(in ctx);
        if (weaveBudgetMs <= 0 || !CanPlanFlourish(in ctx))
            return null;
        var state = FrameQuery.Action(ctx.Frame, Flourish.Key);
        if (!ActionReadyQuery.TryReadyByResolved(state, Flourish, Math.Min(weaveBudgetMs, MaxBurstWeaveWaitMs),
                ctx.Frame.AoeDisabled, out var resolved) || resolved != FlourishId)
            return null;
        if (state is { CooldownRemainingMs: > 0 and var cooldown })
            return cooldown;
        return state is { CooldownRemainingMs: 0, IsUsable: false }
            && ctx.Tracker.FlourishWait is { } wait && wait.Matches(ctx.Frame, resolved) && wait.CanHoldAtZero(ctx.Frame)
            ? 0L
            : null;
    }

    // 百花前 1 秒只拦会生成扇舞·急的序和破，不占用其他能力技的穿插机会。
    private static bool HoldFeathersForFlourish(in DancerOgcdContext ctx) =>
        DueWithin(in ctx, Flourish, HoldFeathersBeforeFlourishMs) && CanPlanFlourish(in ctx);

    // 5. 扇舞·急：先于扇舞·序/破消耗，防止后续幻扇覆盖预备状态
    private static ResolverResult FanDanceIiiRule(in DancerOgcdContext ctx) =>
        ctx.FanDanceReady
            ? StrikeOgcd(FanDanceIII)
            : ResolverResult.NoDecision;

    // 6. 平稳期满四层时，等到有产羽战技预备再腾出一层；爆发/收尾期若无产羽预备且扇舞·终就绪，让位给更高威力的扇舞·终（460p vs 180p）。
    private static ResolverResult OvercapFeatherRule(in DancerOgcdContext ctx) =>
        ctx.EffectiveFeathers >= FeatherCap
        && (ctx.HasFeatherProc || (ctx.SpendFeathersFreely && !ctx.FanDanceFourReady))
        && !HoldFeathersForFlourish(in ctx)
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
        return DancerMicroRollout.CanSpendFeathers(in mini) && !HoldFeathersForFlourish(in ctx)
            && ctx.Policy.PickFeatherSpender(ctx.Frame, ctx.Level, in ctx.Target, ctx.Native) is { } fanSpender
                ? fanSpender
                : ResolverResult.NoDecision;
    }

    // 9. 无可攻击目标时的战斗中停手空窗：自动开启即兴表演
    private static ResolverResult ImprovisationDowntimeRule(in DancerOgcdContext ctx) =>
        !ctx.HasTarget
        && ctx.Frame.Encounter.InCombat == true
        && ctx.Frame.AutoMitigationEnabled
        && ctx.AutoImprovisation && !ctx.Frame.BurstDisabled && ctx.Level >= ImprovisationLevel
        && ctx.Frame.Player.IsMoving != true
        && !HasStatus(ctx.Frame, ImprovisationStatus)
        && !HasStatus(ctx.Frame, ImprovisedFinishStatus)
        && ctx.FightRemainingMs > 3_000
        && CanStartImprovisation(ctx.Frame)
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(Improvisation.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
            : ResolverResult.NoDecision;

    // 10. 即兴表演（120s）：在非爆发且静止的干净双插填充窗自动开启，随后由第 2 插槽立刻转为即兴表演结束套团盾
    private static ResolverResult ImprovisationWeaveRule(in DancerOgcdContext ctx)
    {
        var window = ctx.Frame.ExecutionWindow;
        var minDoubleWeaveMs = Math.Max(
            ImprovisationDoubleWeaveGcdMs,
            2 * (window.WeaveLockBudgetMs ?? 600) + (window.EstimatedLatencyMs ?? 0) + (window.SafetyMarginMs ?? 0));
        return ctx.CanRunCombatTargetOgcd
            && ctx.Frame.AutoMitigationEnabled
            && ctx.AutoImprovisation && !ctx.Frame.BurstDisabled && ctx.Level >= ImprovisationLevel
            && ctx.Frame.Player.IsMoving != true
            && !ctx.InBurst && !ctx.TechReadySoon && ctx.TechCd > 8_000
            && !ctx.FightEnding && !ctx.DowntimeImminent && !ctx.SaveDying
            && !HasStatus(ctx.Frame, ImprovisationStatus) && !HasStatus(ctx.Frame, ImprovisedFinishStatus)
            && window is
            {
                CanSubmitOgcd: true,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                RemainingWeaveCapacity: >= 2,
                GcdRemainingMs: { } gcdRem
            }
            && gcdRem >= minDoubleWeaveMs
            && CanStartImprovisation(ctx.Frame)
                ? SelfOgcd(Improvisation)
                : ResolverResult.NoDecision;
    }
}
