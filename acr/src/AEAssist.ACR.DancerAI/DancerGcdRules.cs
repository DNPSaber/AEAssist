using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DancerAI.DancerPolicy;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DancerGcdRules
{
    private static long UrgentProcMs => (long)Math.Round(DancerTuning.Active.UrgentProcMs);
    private static long ComboUrgentMs => (long)Math.Round(DancerTuning.Active.ComboUrgentMs);

    private static readonly PriorityRule<DancerGcdContext>[] ChannelGuardRules =
    [
        new("dnc.gcd.improvised-finish", ImprovisedFinishIdleRule),
        new("dnc.gcd.channel-guard", ChannelGuardRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] PullRules =
    [
        new("dnc.gcd.pull-closed-position", PullClosedPositionRule),
        new("dnc.gcd.pull-dance-step", PullDanceStepRule),
        new("dnc.gcd.pull-standard-step", PullStandardStepRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] DanceStepRules =
    [
        new("dnc.gcd.dance", ActiveDanceStepRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] BurstFinisherRules =
    [
        new("dnc.gcd.urgent-starfall", UrgentStarfall),
        new("dnc.gcd.urgent-tillana", UrgentTillana),
        new("dnc.gcd.urgent-dawn", UrgentDawn),
        new("dnc.gcd.urgent-finishing-move", UrgentFinishingMove),
        new("dnc.gcd.urgent-last-dance", UrgentLastDance),
        new("dnc.gcd.technical-step", TechnicalStepRule),
        new("dnc.gcd.dance-of-the-dawn", DanceOfTheDawnRule),
        new("dnc.gcd.tillana", TillanaRule),
        new("dnc.gcd.starfall-dance", StarfallDanceRule),
        new("dnc.gcd.pre-tillana-saber", PreTillanaSaber),
        new("dnc.gcd.tillana-fallback", TillanaFallback),
        new("dnc.gcd.finishing-move", FinishingMoveRule),
        new("dnc.gcd.saber-dance-burst", BurstOrCapSaberDanceRule),
        new("dnc.gcd.last-dance", LastDanceRule),
        new("dnc.gcd.standard-step", StandardStepRule),
        new("dnc.gcd.saber-dance", SaberDanceRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] ProcAndComboRules =
    [
        new("dnc.gcd.urgent-flow", UrgentFlow),
        new("dnc.gcd.urgent-symmetry", UrgentSymmetry),
        new("dnc.gcd.urgent-combo", UrgentCombo),
        new("dnc.gcd.proc-flow", ProcFlow),
        new("dnc.gcd.proc-symmetry", ProcSymmetry),
        new("dnc.gcd.combo-finisher", ComboFinisher),
        new("dnc.gcd.aoe-filler", AoeFillerRule),
        new("dnc.gcd.filler", FillerRule),
    ];

    /// <summary>分层路由求值的静态 GCD 优先级阶段表。</summary>
    internal static readonly PriorityPhase<DancerGcdContext>[] Phases =
    [
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateChannelGuard, ChannelGuardRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluatePull, PullRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateDanceStep, DanceStepRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateCombatGcd, BurstFinisherRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateCombatGcd, ProcAndComboRules),
        PriorityPhase<DancerGcdContext>.SubChain(CanEvaluateIdleOgcdFallback, IdleOgcdFallback),
    ];

    /// <summary>按分层优先级阶段评估舞者 GCD 动作，并返回命中规则 ID。</summary>
    public static ResolverResult Evaluate(in DancerGcdContext ctx, out string? matchedRuleId) =>
        PriorityChain.EvaluatePhases<DancerGcdContext>(Phases, in ctx, out matchedRuleId);

    private static bool CanEvaluatePullCore(in DancerGcdContext ctx) =>
        ctx.Frame.Encounter.InCombat != true
        && TargetSelection.PhaseOf(ctx.Frame) != TargetSelectionPhase.Countdown
        && ctx.Frame.Player.IsDead != true
        && ctx.Frame.Encounter.IsBetweenAreas != true
        && ctx.Frame.Encounter.DutyState != DutyState.Complete;

    private static bool CanEvaluatePull(in DancerGcdContext ctx) =>
        ctx.IsPull && CanEvaluatePullCore(in ctx);

    private static bool CanEvaluateChannelGuard(in DancerGcdContext ctx)
    {
        if (ctx.Forecast)
            return false;
        if (ctx.IsPull)
            return CanEvaluatePullCore(in ctx);
        return ctx.IsCombatOrEngaged
            && !ctx.Gauge.IsDancing
            && (ctx.Frame.ExecutionWindow.CanSubmitGcd
                || ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false });
    }

    private static bool CanEvaluateDanceStep(in DancerGcdContext ctx) =>
        !ctx.IsPull
        && (ctx.Forecast || ctx.Frame.ExecutionWindow.CanSubmitGcd)
        && ctx.IsCombatOrEngaged
        && ctx.Gauge.IsDancing;

    private static bool CanEvaluateCombatGcd(in DancerGcdContext ctx) =>
        !ctx.IsPull
        && (ctx.Forecast || ctx.Frame.ExecutionWindow.CanSubmitGcd)
        && ctx.IsCombatOrEngaged
        && !ctx.Gauge.IsDancing
        && ctx.HasTarget;

    private static bool CanEvaluateIdleOgcdFallback(in DancerGcdContext ctx) =>
        !ctx.IsPull
        && !ctx.Forecast
        && ctx.IsCombatOrEngaged
        && !ctx.Gauge.IsDancing
        && ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false };

    // 通道引导保护：若仅空闲能力技窗口开放且可收尾即兴表演结束，则直接提交收尾；否则阻断常规战技避免打断引导。
    private static ResolverResult ImprovisedFinishIdleRule(in DancerGcdContext ctx) =>
        !ctx.IsPull
        && ctx.Frame.ExecutionWindow is { CanSubmitIdleOgcd: true, CanSubmitOgcd: false }
        && ctx.ImprovisationLeft > 0
        && (ctx.HasTarget || ctx.ImprovisationLeft <= ImprovisedFinishBeforeExpireMs)
        && PickImprovisedFinish(ctx.Frame) is { } improvisedFinish
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(improvisedFinish.Key, target: ActionTarget.Self).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    private static ResolverResult ChannelGuardRule(in DancerGcdContext ctx) =>
        (ctx.IsPull || ctx.Frame.ExecutionWindow.CanSubmitGcd)
        && !IsRecentlyFinishedImprovisation(ctx.Frame)
        && ChannelGuard.HoldIfChannelingOrStarting(ctx.Frame, ChannelGuard.DancerImprovisationStatus, Improvisation.Key) is { } channelHold
            ? channelHold
            : ResolverResult.NoDecision;

    // 脱战非倒计时期：自动闭式舞伴、续跳未完成舞步或预跳标准舞步。
    private static ResolverResult PullClosedPositionRule(in DancerGcdContext ctx) =>
        ctx.AutoPartner
        && ctx.Level >= ClosedPositionLevel
        && !ctx.Gauge.IsDancing
        && !HasStatus(ctx.Frame, ClosedPositionStatus)
        && (ctx.Frame.ExecutionWindow.CanSubmitOgcd || ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd)
        && Ready(ctx.Frame, ClosedPosition)
        && BestPartner(ctx.Frame) is { } partnerId
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(ClosedPosition.Key, target: ActionTarget.ForObjectId(partnerId)).Intent with { AllowIdleOgcd = true })
            : ResolverResult.NoDecision;

    private static ResolverResult PullDanceStepRule(in DancerGcdContext ctx)
    {
        if (!ctx.Gauge.IsDancing || !ctx.Frame.ExecutionWindow.CanSubmitGcd)
            return ResolverResult.NoDecision;

        var isTechnical = HasStatus(ctx.Frame, TechnicalStepStatus) || ctx.Gauge.CompletedSteps > StandardStepsRequired;
        var requiredSteps = isTechnical ? TechnicalStepsRequired : StandardStepsRequired;
        var gauge = ctx.Gauge;
        return ctx.Tracker.EffectiveCompletedSteps(ctx.Frame, in gauge) < requiredSteps
            && !ctx.Tracker.IsStepDispatchPending(ctx.Frame, in gauge, ctx.Gauge.NextStepActionId)
            && StepAction(ctx.Gauge.NextStepActionId) is { } step
            && Ready(ctx.Frame, step)
            ? LocalGcd(step)
            : ResolverResult.NoDecision;
    }

    private static ResolverResult PullStandardStepRule(in DancerGcdContext ctx) =>
        ctx.AutoPreDance
        && !ctx.Gauge.IsDancing
        && !ctx.Frame.AoeDisabled
        && ctx.Level >= StandardStepLevel
        && Remaining(ctx.Frame, StandardFinishStatus) <= 15_000
        && ctx.Frame.ExecutionWindow.CanSubmitGcd
        && CanStartStandardStep(ctx.Frame)
            ? SelfGcd(StandardStep)
            : ResolverResult.NoDecision;

    // 起舞状态机优先于一切普通战技：跳舞中绝对禁止插出普通战技。
    private static ResolverResult ActiveDanceStepRule(in DancerGcdContext ctx) =>
        ctx.Policy.PickDanceGcd(ctx.Frame, ctx.Gauge, in ctx.Tracker, ctx.Forecast);

    // 临期高威预备抢救（防止 proc 过期）
    private static ResolverResult UrgentStarfall(in DancerGcdContext ctx) =>
        ctx.StarfallLeft > ctx.NextGcdMs && ctx.StarfallLeft <= UrgentProcMs
        && ReadyOnTarget(ctx.Frame, StarfallDance, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(StarfallDance)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentTillana(in DancerGcdContext ctx) =>
        ctx.TillanaLeft > ctx.NextGcdMs && ctx.TillanaLeft <= UrgentProcMs && ctx.TargetInFinishRange
        && PickTillana(ctx.Frame, ctx.Forecast) is { } urgentTillana
            ? SelfGcd(urgentTillana)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentDawn(in DancerGcdContext ctx) =>
        ctx.Level >= DanceOfTheDawnLevel && ctx.Gauge.Esprit >= EspritCost
        && ctx.DawnLeft > ctx.NextGcdMs && ctx.DawnLeft <= UrgentProcMs
        && PickDanceOfTheDawn(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } urgentDawn
            ? Hit(urgentDawn)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentFinishingMove(in DancerGcdContext ctx) =>
        ctx.FinishingMoveLeft > ctx.NextGcdMs && ctx.FinishingMoveLeft <= UrgentProcMs && ctx.TargetInFinishRange
        && PickFinishingMove(ctx.Frame, ctx.Forecast) is { } urgentFinishing
            ? SelfGcd(urgentFinishing)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentLastDance(in DancerGcdContext ctx) =>
        ctx.LastDanceLeft > ctx.NextGcdMs && ctx.LastDanceLeft <= UrgentProcMs
        && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(LastDance)
            : ResolverResult.NoDecision;

    // 技巧舞步（120s 团辅）：存在可用目标、场上无同职技巧舞步结束覆盖且未受时间轴/停手/残血小怪抑制时优先开启
    private static ResolverResult TechnicalStepRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanStartTechnicalStep(in mini)
            && !HasActivePartyTechnicalFinish(ctx.Frame)
            && CanStartTechnicalStep(ctx.Frame, ctx.Forecast)
                ? SelfGcd(TechnicalStep)
                : ResolverResult.NoDecision;
    }

    // 满级爆发期核心循环：拂晓舞 -> 提拉纳（防灵光溢出） -> 流星舞 -> 结束动作 -> 剑舞 -> 落幕舞
    private static ResolverResult DanceOfTheDawnRule(in DancerGcdContext ctx) =>
        ctx.Level >= DanceOfTheDawnLevel && ctx.Gauge.Esprit >= EspritCost && ctx.DawnLeft > ctx.NextGcdMs
        && PickDanceOfTheDawn(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } dawn
            ? Hit(dawn)
            : ResolverResult.NoDecision;

    private static ResolverResult TillanaRule(in DancerGcdContext ctx) =>
        ctx.TillanaLeft > ctx.NextGcdMs && ctx.TargetInFinishRange
        && (ctx.Gauge.Esprit <= EspritCap - TillanaEspritGain || ctx.FightEnding || ctx.DowntimeImminent)
        && PickTillana(ctx.Frame, ctx.Forecast) is { } tillana
            ? SelfGcd(tillana)
            : ResolverResult.NoDecision;

    private static ResolverResult StarfallDanceRule(in DancerGcdContext ctx) =>
        ctx.StarfallLeft > ctx.NextGcdMs && ReadyOnTarget(ctx.Frame, StarfallDance, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(StarfallDance)
            : ResolverResult.NoDecision;

    private static ResolverResult PreTillanaSaber(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanSpendPreTillanaSaber(in mini)
            && PickSaberDance(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } preTillanaSaber
                ? Hit(preTillanaSaber)
                : ResolverResult.NoDecision;
    }

    private static ResolverResult TillanaFallback(in DancerGcdContext ctx) =>
        ctx.TillanaLeft > ctx.NextGcdMs && ctx.TargetInFinishRange
        && PickTillana(ctx.Frame, ctx.Forecast) is { } tillanaFallback
            ? SelfGcd(tillanaFallback)
            : ResolverResult.NoDecision;

    private static ResolverResult FinishingMoveRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        if (!DancerMicroRollout.ShouldSpendFinishingMove(in mini)
            || PickFinishingMove(ctx.Frame, ctx.Forecast) is not { } finishingMove)
        {
            return ResolverResult.NoDecision;
        }

        // 结束动作会重新授予落幕舞。先消耗上一次标准舞步留下的预备，临期抢救仍走上方分支。
        if (ctx.LastDanceLeft > ctx.NextGcdMs && Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs) > ctx.NextGcdMs + BaseGcdMs
            && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast))
        {
            return Hit(LastDance);
        }

        return SelfGcd(finishingMove);
    }

    // 爆发期、终战/停手或满灵光防溢出剑舞（>= 90 优先于标准舞步以免浪费触发灵光；80..85 留待标准舞步先转冷却）
    private static ResolverResult BurstOrCapSaberDanceRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanSpendBurstOrCapSaberDance(in mini)
            && PickSaberDance(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } saber
                ? Hit(saber)
                : ResolverResult.NoDecision;
    }

    // 常规防溢出剑舞（>= 80）
    private static ResolverResult SaberDanceRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanSpendSaberDance(in mini)
            && PickSaberDance(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } saber
                ? Hit(saber)
                : ResolverResult.NoDecision;
    }

    // 落幕舞：优先留在团辅内，或不覆盖下次标准舞步/结束动作
    private static ResolverResult LastDanceRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.ShouldSpendLastDance(in mini)
            && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast)
                ? Hit(LastDance)
                : ResolverResult.NoDecision;
    }

    // 标准舞步（30s）：不挤占即将到来的技巧舞步、百花/探戈刚提交后的落幕/结束动作过渡期、不覆盖现有落幕舞预备、不砸在残血小怪/极残血四人本 Boss 上且终战前有足够时间跳完时使用
    private static ResolverResult StandardStepRule(in DancerGcdContext ctx)
    {
        if (ctx.IsFlourishPending || ctx.IsDevilmentStarfallPending)
            return ResolverResult.NoDecision;

        var mini = DancerMicroRollout.FromContext(in ctx);
        if (!DancerMicroRollout.CanStartStandardStep(in mini, ctx.ComboRemainingMs)
            || !CanStartStandardStep(ctx.Frame, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        // 双色标准舞步结束会重新授予落幕舞；先消耗上一次留下的预备，避免 540 威力被覆盖。
        if (ctx.LastDanceLeft > ctx.NextGcdMs && Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs) > ctx.NextGcdMs + BaseGcdMs
            && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast))
        {
            return Hit(LastDance);
        }

        return SelfGcd(StandardStep);
    }

    // 临期对称/非对称触发与连击续段
    private static ResolverResult UrgentFlow(in DancerGcdContext ctx) =>
        ctx.FlowLeft > ctx.NextGcdMs && ctx.FlowLeft <= UrgentProcMs
            ? ResolveFlow(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentSymmetry(in DancerGcdContext ctx) =>
        ctx.SymmetryLeft > ctx.NextGcdMs && ctx.SymmetryLeft <= UrgentProcMs
            ? ResolveSymmetry(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentCombo(in DancerGcdContext ctx) =>
        ctx.ComboRemainingMs > 0 && ctx.ComboRemainingMs <= ComboUrgentMs
        && PickComboFinisher(ctx.Frame, ctx.AoeFiller, ctx.SelfHits, in ctx.Target, ctx.Native, ctx.Forecast) is { } urgentCombo
            ? urgentCombo.TargetCompatibility == ActionTargetCompatibility.Self ? SelfGcd(urgentCombo) : Hit(urgentCombo)
            : ResolverResult.NoDecision;

    // 常规触发（高威力优先）与 1-2 连击填充
    private static ResolverResult ProcFlow(in DancerGcdContext ctx) =>
        ctx.FlowLeft > ctx.NextGcdMs
            ? ResolveFlow(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult ProcSymmetry(in DancerGcdContext ctx) =>
        ctx.SymmetryLeft > ctx.NextGcdMs
            ? ResolveSymmetry(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult ComboFinisher(in DancerGcdContext ctx) =>
        PickComboFinisher(ctx.Frame, ctx.AoeFiller, ctx.SelfHits, in ctx.Target, ctx.Native, ctx.Forecast) is { } combo
            ? combo.TargetCompatibility == ActionTargetCompatibility.Self ? SelfGcd(combo) : Hit(combo)
            : ResolverResult.NoDecision;

    private static ResolverResult AoeFillerRule(in DancerGcdContext ctx) =>
        ctx.AoeFiller && Ready(ctx.Frame, Windmill, null, ctx.Forecast)
            ? SelfGcd(Windmill)
            : ResolverResult.NoDecision;

    private static ResolverResult FillerRule(in DancerGcdContext ctx) =>
        ReadyOnTarget(ctx.Frame, Cascade, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(Cascade)
            : ResolverResult.NoDecision;

    private static ResolverResult IdleOgcdFallback(in DancerGcdContext ctx, out string? matchedRuleId)
    {
        var idle = ctx.Policy.PickOgcd(ctx.Frame, ctx.CallbackContext, aimedAt: null, allowIdle: true, out matchedRuleId);
        if (idle.Outcome == ResolverOutcome.Execute)
            return ResolverResult.Execute(idle.Intent with { AllowIdleOgcd = true });

        matchedRuleId = null;
        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveFlow(in DancerGcdContext ctx)
    {
        if (ctx.AoeFiller && Ready(ctx.Frame, Bloodshower, null, ctx.Forecast))
            return SelfGcd(Bloodshower);
        if (ReadyOnTarget(ctx.Frame, Fountainfall, in ctx.Target, ctx.Native, ctx.Forecast))
            return Hit(Fountainfall);
        return ResolverResult.NoDecision;
    }

    private static ResolverResult ResolveSymmetry(in DancerGcdContext ctx)
    {
        if (ctx.AoeFiller && Ready(ctx.Frame, RisingWindmill, null, ctx.Forecast))
            return SelfGcd(RisingWindmill);
        if (ReadyOnTarget(ctx.Frame, ReverseCascade, in ctx.Target, ctx.Native, ctx.Forecast))
            return Hit(ReverseCascade);
        return ResolverResult.NoDecision;
    }
}
