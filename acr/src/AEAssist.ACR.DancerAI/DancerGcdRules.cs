using AEAssist4.ACR.Common;
using AEAssist4.CombatRoutine.Contracts;
using static AEAssist.ACR.DancerAI.DancerPolicy;
using static AEAssist4.Jobs.Dancer.DancerActions;
using static AEAssist4.Jobs.Dancer.DancerJobFacts;

namespace AEAssist.ACR.DancerAI;

/// <summary>舞者 GCD 分层纯优先级规则表（自顶向下静态求值，热路径零堆分配）。</summary>
internal static class DancerGcdRules
{
    internal const string SharedDanceWaitRuleId = "dnc.gcd.reserve-standard-step";
    private const double TechnicalAlignGcdFraction = 0.6;
    // 停手预告能给出回场时刻时，等到收尾能赶上回场的那段再起舞：
    // 起舞到可按收尾约 3.5 秒（StandardTimeToFinishMs），提前量取完整起舞+收尾占用的 5 秒再加 1 秒缓冲。
    private const long DowntimeDanceEndLeadMs = DancerMicroRollout.StandardTotalLockMs + 1_000;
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

    private static readonly PriorityRule<DancerGcdContext>[] DowntimeDanceRules =
    [
        new("dnc.gcd.downtime-standard-step", DowntimeStandardStepRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] BurstFinisherRules =
    [
        new("dnc.gcd.urgent-starfall", UrgentStarfall),
        new("dnc.gcd.urgent-tillana", UrgentTillana),
        new("dnc.gcd.urgent-dawn", UrgentDawn),
        new("dnc.gcd.urgent-finishing-move", UrgentFinishingMove),
        new("dnc.gcd.urgent-last-dance", UrgentLastDance),
        new("dnc.gcd.technical-step", TechnicalStepRule),
        new("dnc.gcd.post-technical-last-dance", PostTechnicalLastDance),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] RemainingBurstFinisherRules =
    [
        new("dnc.gcd.dance-of-the-dawn", DanceOfTheDawnRule),
        new("dnc.gcd.tillana", TillanaRule),
        new("dnc.gcd.starfall-dance", StarfallDanceRule),
        new("dnc.gcd.pre-tillana-saber", PreTillanaSaber),
        new("dnc.gcd.tillana-fallback", TillanaFallback),
        new("dnc.gcd.finishing-move", FinishingMoveRule),
        new("dnc.gcd.saber-dance-burst", BurstOrCapSaberDanceRule),
        new("dnc.gcd.standard-step", StandardStepRule),
        new("dnc.gcd.last-dance", LastDanceRule),
        new("dnc.gcd.saber-dance", SaberDanceRule),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] UrgentProcAndComboRules =
    [
        new("dnc.gcd.urgent-flow", UrgentFlow),
        new("dnc.gcd.urgent-symmetry", UrgentSymmetry),
        new("dnc.gcd.urgent-combo", UrgentCombo),
    ];

    private static readonly PriorityRule<DancerGcdContext>[] FillerRules =
    [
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
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateDowntimeGcd, DowntimeDanceRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateCombatGcd, BurstFinisherRules),
        PriorityPhase<DancerGcdContext>.SubChain(CanEvaluateCombatGcd, ReserveStandardStep, SharedDanceWaitRuleId),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateCombatGcd, RemainingBurstFinisherRules),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateCombatGcd, UrgentProcAndComboRules),
        PriorityPhase<DancerGcdContext>.Rule(SharedDanceWaitRuleId, ReserveTerminalFinishingMove, CanEvaluateCombatGcd),
        PriorityPhase<DancerGcdContext>.Table(CanEvaluateFiller, FillerRules),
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

    // 战斗中暂时没有可攻击目标（首领上天/转场）时，距离与选敌都不阻止起舞，回到可选中后直接收尾。
    // !HasTarget 只说明当前目标不可用，场上还有其他可攻击敌对目标时不算停手。
    private static bool CanEvaluateDowntimeGcd(in DancerGcdContext ctx) =>
        !ctx.IsPull
        && !ctx.Forecast
        && ctx.Frame.Encounter.InCombat == true
        && ctx.Frame.Encounter.DutyState != DutyState.Complete
        && ctx.Frame.Encounter.IsBetweenAreas != true
        && ctx.Frame.Player.IsDead != true
        && ctx.Frame.ExecutionWindow.CanSubmitGcd
        && !ctx.Gauge.IsDancing
        && !ctx.HasTarget
        && ctx.AutoDowntimeDance
        && (ctx.DowntimeRemainingMs is not { } downtimeLeft || downtimeLeft <= DowntimeDanceEndLeadMs)
        && !HasAttackableHostileInRange(in ctx);

    private static ResolverResult DowntimeStandardStepRule(in DancerGcdContext ctx) =>
        ctx.Level >= StandardStepLevel
        && !ctx.FightEnding
        && !ctx.IsFlourishPending
        && !ctx.IsDevilmentStarfallPending
        && ctx.FinishingMoveLeft <= ctx.GcdRemainingMs
        && CanStartStandardStep(ctx.Frame, ctx.Forecast)
            ? SelfGcd(StandardStep)
            : ResolverResult.NoDecision;

    private static bool HasAttackableHostileInRange(in DancerGcdContext ctx)
    {
        foreach (ref readonly var entity in ctx.Frame.Entities.Span)
        {
            if (entity.IsHostile == true
                && !entity.IsInvincible
                && entity.IsDead != true
                && entity.IsTargetable != false
                && FrameQuery.HitboxDistanceYalms(ctx.Frame.Player, entity) is not > AttackRange)
            {
                return true;
            }
        }

        return false;
    }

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
        && ctx.Frame.AutoMitigationEnabled
        && ctx.ImprovisationLeft > 0
        && (ctx.HasTarget || ctx.ImprovisationLeft <= ImprovisedFinishBeforeExpireMs)
        && PickImprovisedFinish(ctx.Frame) is { } improvisedFinish
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(improvisedFinish.Key, target: ActionTarget.Self).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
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
        && !PendingEffectQuery.IsActionOnDebounce(ctx.Frame, ClosedPosition.Key, TransitionGraceMs)
        && (ctx.Frame.ExecutionWindow.CanSubmitOgcd || ctx.Frame.ExecutionWindow.CanSubmitIdleOgcd)
        && BestPartner(ctx.Frame) is { } partnerId
            ? ResolverResult.Execute(
                IntentBuild.Ogcd(ClosedPosition.Key, target: ActionTarget.ForObjectId(partnerId)).Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle })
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

    private static bool IsInDutyForPreDance(in EncounterSnapshot encounter) =>
        encounter.DutyState != DutyState.Complete
        && (encounter.DutyState == DutyState.InProgress
            || encounter.InMission == true
            || encounter.IsDungeon == true
            || encounter.InDeepDungeon == true);

    private static ResolverResult PullStandardStepRule(in DancerGcdContext ctx) =>
        ctx.AutoPreDance
        && IsInDutyForPreDance(ctx.Frame.Encounter)
        && !ctx.Gauge.IsDancing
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
        ctx.StarfallLeft > ctx.GcdRemainingMs && ctx.StarfallLeft <= UrgentProcMs
        && ReadyOnTarget(ctx.Frame, StarfallDance, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(StarfallDance)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentTillana(in DancerGcdContext ctx) =>
        ctx.TillanaLeft > ctx.GcdRemainingMs && ctx.TillanaLeft <= UrgentProcMs && ctx.TargetInFinishRange
        && PickTillana(ctx.Frame, ctx.Forecast) is { } urgentTillana
            ? SelfGcd(urgentTillana)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentDawn(in DancerGcdContext ctx) =>
        ctx.Level >= DanceOfTheDawnLevel && ctx.Gauge.Esprit >= EspritCost
        && ctx.DawnLeft > ctx.GcdRemainingMs && ctx.DawnLeft <= UrgentProcMs
        && PickDanceOfTheDawn(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } urgentDawn
            ? Hit(urgentDawn)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentFinishingMove(in DancerGcdContext ctx) =>
        ctx.FinishingMoveLeft > ctx.GcdRemainingMs && ctx.FinishingMoveLeft <= UrgentProcMs && ctx.TargetInFinishRange
        && PickFinishingMove(ctx.Frame, ctx.Forecast) is { } urgentFinishing
            ? SelfGcd(urgentFinishing)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentLastDance(in DancerGcdContext ctx) =>
        ctx.LastDanceLeft > ctx.GcdRemainingMs && ctx.LastDanceLeft <= UrgentProcMs
        && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast)
            ? Hit(LastDance)
            : ResolverResult.NoDecision;

    // 起舞与提前预留共用条件，避免时间轴保留或目标太远时空等。
    private static bool CanPlanTechnicalStep(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanStartTechnicalStep(in mini);
    }

    private static ResolverResult TechnicalStepRule(in DancerGcdContext ctx) =>
        CanPlanTechnicalStep(in ctx) && CanStartTechnicalStep(ctx.Frame, ctx.Forecast)
            ? SelfGcd(TechnicalStep)
            : ResolverResult.NoDecision;

    // 从下个 GCD 可出手时算起最多等 0.6 个 GCD。首帧还没采到时长时使用职业基准。
    // 只让普通填充和常规剑舞让位，实际起舞仍走上面的就绪检查。
    private static bool ReserveTechnicalStep(in DancerGcdContext ctx) =>
        TechnicalStepWaitCooldown(in ctx, out _) is not null;

    internal static long? TechnicalStepWaitCooldown(in DancerGcdContext ctx, out long reserveWindowMs)
    {
        reserveWindowMs = ctx.GcdRemainingMs + (long)(ctx.WeaponskillGcdMs * TechnicalAlignGcdFraction);
        if (!CanEvaluateCombatGcd(in ctx) || ctx.Level < TechnicalStepLevel || ctx.Frame.Encounter.InCombat != true
            || !SettingQuery.ReadBoolOrDefault(ctx.CallbackContext, DancerSettings.StrongAlign, false)
            || !CanPlanTechnicalStep(in ctx))
            return null;

        var step = FrameQuery.Action(ctx.Frame, TechnicalStep.Key);
        if (!ActionReadyQuery.TryReadyByResolved(step, TechnicalStep, reserveWindowMs, ctx.Frame.AoeDisabled, out var resolved)
            || resolved != TechnicalStepId)
            return null;

        if (step is { CooldownRemainingMs: > 0 and var cooldown })
            return cooldown;

        // 冷却整数读数可能先归零，实际起舞仍等可用状态，且不能用零冷却持续续期。
        return step is { CooldownRemainingMs: 0, IsUsable: false }
            && ctx.Tracker.TechnicalStepWait is { } wait && wait.CanHoldAtZero(ctx.Frame)
            ? 0L
            : null;
    }

    private static bool CanEvaluateFiller(in DancerGcdContext ctx) =>
        CanEvaluateCombatGcd(in ctx) && !ReserveTechnicalStep(in ctx);

    // 标准舞步与结束动作共用复唱。兼容由标准舞步变招和独立采样的结束动作。
    internal static bool TrySharedRecast(in DancerGcdContext ctx, long deadline, out long cooldown, out uint resolved)
    {
        var entry = StandardStep;
        var state = FrameQuery.Action(ctx.Frame, entry.Key);
        if (ctx.FinishingMoveLeft > ctx.GcdRemainingMs && state?.ResolvedId != FinishingMoveId)
        {
            entry = FinishingMove;
            state = FrameQuery.Action(ctx.Frame, entry.Key);
        }

        cooldown = state?.CooldownRemainingMs ?? long.MaxValue;
        return ActionReadyQuery.TryReadyByResolved(state, entry, deadline, ctx.Frame.AoeDisabled, out resolved)
            && (resolved == FinishingMoveId
                ? ctx.FinishingMoveLeft > Math.Max(ctx.GcdRemainingMs, cooldown)
                : resolved == entry.CanonicalId);
    }

    // 大舞后仅在后续确实有机会重新获得落幕舞时，才提前消耗旧预备；若灵光 >= 80 且拂晓舞就绪，先打拂晓舞泄 50 灵光避免落幕舞产灵光溢出。
    private static ResolverResult PostTechnicalLastDance(in DancerGcdContext ctx)
    {
        var nextGcd = ctx.GcdRemainingMs;
        return ctx.LastDanceLeft > nextGcd && Remaining(ctx.Frame, TechnicalFinishStatus) > nextGcd
            && !(ctx.Level >= DanceOfTheDawnLevel && ctx.DawnLeft > nextGcd && ctx.Gauge.Esprit >= 80)
            && TrySharedRecast(in ctx, nextGcd + ctx.WeaponskillGcdMs * 14 / 10, out var cooldown, out var resolved)
            && CanSpendLastDanceFirst(in ctx, resolved, cooldown)
            ? Hit(LastDance)
            : ResolverResult.NoDecision;
    }

    private static bool CanSpendLastDanceFirst(in DancerGcdContext ctx, uint followUp, long cooldown = 0)
    {
        if (ctx.LastDanceLeft <= ctx.GcdRemainingMs)
            return false;
        // 落幕舞本身占一轮战技。结束动作只需赶在停手前打出，标准舞步还要留出起舞和收尾时间。
        var start = Math.Max(ctx.GcdRemainingMs + ctx.WeaponskillGcdMs, cooldown);
        var canFollowUp = followUp == FinishingMoveId
            ? Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs) > start && CanPlanFinishingMove(in ctx, start)
            : CanFitStandardStep(in ctx, start);
        return canFollowUp && ReadyOnTarget(ctx.Frame, LastDance, in ctx.Target, ctx.Native, ctx.Forecast);
    }

    // 从下次可出手时算起预留 0.4 个 GCD。旧落幕舞和百花变招过渡仍按各自的规则处理。
    private static ResolverResult ReserveStandardStep(in DancerGcdContext ctx, out string? matchedRuleId)
    {
        var result = PickStandardStepReservation(in ctx, out matchedRuleId);
        if (result.Outcome != ResolverOutcome.StopLane)
            return result;

        // 等待期间可以抢救临期触发和连击，由实际选中的规则记录诊断。
        var urgent = PriorityChain.Evaluate<DancerGcdContext>(UrgentProcAndComboRules, in ctx, out var urgentRuleId);
        if (urgent.Outcome == ResolverOutcome.NoDecision)
            return result;

        matchedRuleId = urgentRuleId;
        return urgent;
    }

    private static ResolverResult PickStandardStepReservation(in DancerGcdContext ctx, out string? matchedRuleId)
    {
        matchedRuleId = null;
        var nextGcd = ctx.GcdRemainingMs;
        if (ctx.Frame.Encounter.InCombat != true || ctx.LastDanceLeft > nextGcd
            || !TrySharedRecast(in ctx, ctx.SharedDanceDeadlineMs, out var cooldown, out var resolved))
            return ResolverResult.NoDecision;

        var start = Math.Max(nextGcd, cooldown);
        if (resolved == FinishingMoveId)
        {
            if (!CanPlanFinishingMove(in ctx, start) || Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs) <= start + ctx.WeaponskillGcdMs)
                return ResolverResult.NoDecision;
            if (PickFinishingMove(ctx.Frame, ctx.Forecast) is { } move)
            {
                matchedRuleId = "dnc.gcd.finishing-move";
                return SelfGcd(move);
            }
        }
        else
        {
            if (!CanPlanStandardStep(in ctx, start))
                return ResolverResult.NoDecision;
            if (CanStartStandardStep(ctx.Frame, ctx.Forecast))
            {
                matchedRuleId = "dnc.gcd.standard-step";
                return SelfGcd(StandardStep);
            }
        }

        // 复唱已好但技能不可用时不能一直等。
        return cooldown > 0 || (cooldown == 0 && ctx.IsSharedDanceReadinessReserved(resolved))
            ? ResolverResult.StopLane : ResolverResult.NoDecision;
    }

    // 最后一个 GCD 可等待结束动作就绪。
    private static ResolverResult ReserveTerminalFinishingMove(in DancerGcdContext ctx)
    {
        var nextGcd = ctx.GcdRemainingMs;
        var end = Math.Min(ctx.FightRemainingMs, ctx.NextDowntimeInMs);
        if (end > nextGcd + ctx.WeaponskillGcdMs
            || !TrySharedRecast(in ctx, ctx.SharedDanceDeadlineMs, out var cooldown, out var resolved)
            || resolved != FinishingMoveId
            || (cooldown <= 0 && !ctx.IsSharedDanceReadinessReserved(resolved)))
            return ResolverResult.NoDecision;

        var start = Math.Max(nextGcd, cooldown);
        return end > start && CanPlanFinishingMove(in ctx, start) ? ResolverResult.StopLane : ResolverResult.NoDecision;
    }

    // 起舞后不能穿插百花。若它最迟在第一步时转好，预留和直接起舞都应让位给可穿插的战技。
    private static bool ShouldWeaveFlourishBeforeStep(in DancerGcdContext ctx, long start)
    {
        if (ctx.Level < FlourishLevel
            || (Remaining(ctx.Frame, TechnicalFinishStatus) <= start && Remaining(ctx.Frame, DevilmentStatus) <= start)
            || ctx.Frame.BurstDisabled || ctx.TimelineBurstHold || ctx.FightRemainingMs <= 8_000
            || PendingEffectQuery.IsActionOnDebounce(ctx.Frame, Flourish.Key, TransitionGraceMs))
            return false;

        var state = FrameQuery.Action(ctx.Frame, Flourish.Key);
        return Ready(ctx.Frame, Flourish)
            || (state is { CooldownRemainingMs: > 0 }
                && ActionReadyQuery.TryReadyByResolved(state, Flourish, start + DanceStartGcdMs,
                    ctx.Frame.AoeDisabled, out var resolved) && resolved == FlourishId);
    }

    // 满级爆发期核心循环：拂晓舞 -> 提拉纳（防灵光溢出） -> 流星舞 -> 结束动作 -> 剑舞 -> 落幕舞
    private static ResolverResult DanceOfTheDawnRule(in DancerGcdContext ctx) =>
        ctx.Level >= DanceOfTheDawnLevel && ctx.Gauge.Esprit >= EspritCost && ctx.DawnLeft > ctx.GcdRemainingMs
        && PickDanceOfTheDawn(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } dawn
            ? Hit(dawn)
            : ResolverResult.NoDecision;

    private static ResolverResult TillanaRule(in DancerGcdContext ctx) =>
        ctx.TillanaLeft > ctx.GcdRemainingMs && ctx.TargetInFinishRange
        && (ctx.Gauge.Esprit <= EspritCap - TillanaEspritGain || ctx.FightEnding || ctx.DowntimeImminent)
        && PickTillana(ctx.Frame, ctx.Forecast) is { } tillana
            ? SelfGcd(tillana)
            : ResolverResult.NoDecision;

    private static ResolverResult StarfallDanceRule(in DancerGcdContext ctx) =>
        ctx.StarfallLeft > ctx.GcdRemainingMs && ReadyOnTarget(ctx.Frame, StarfallDance, in ctx.Target, ctx.Native, ctx.Forecast)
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
        ctx.TillanaLeft > ctx.GcdRemainingMs && ctx.TargetInFinishRange
        && PickTillana(ctx.Frame, ctx.Forecast) is { } tillanaFallback
            ? SelfGcd(tillanaFallback)
            : ResolverResult.NoDecision;

    private static bool CanPlanFinishingMove(in DancerGcdContext ctx, long start)
    {
        if (ctx.FinishingMoveLeft <= start)
            return false;

        var mini = DancerMicroRollout.FromContext(in ctx, start);
        return DancerMicroRollout.ShouldSpendFinishingMove(in mini)
            && (ctx.InBurst || ctx.FightEnding || ctx.DowntimeImminent || ctx.Frame.BurstDisabled
                || ctx.TechCd >= start + ctx.WeaponskillGcdMs);
    }

    private static ResolverResult FinishingMoveRule(in DancerGcdContext ctx)
    {
        if (!CanPlanFinishingMove(in ctx, ctx.GcdRemainingMs)
            || PickFinishingMove(ctx.Frame, ctx.Forecast) is not { } finishingMove)
        {
            return ResolverResult.NoDecision;
        }

        return CanSpendLastDanceFirst(in ctx, FinishingMoveId) ? Hit(LastDance) : SelfGcd(finishingMove);
    }

    // 爆发期、终战/停手或满灵光防溢出剑舞（>= 90 优先于标准舞步以免浪费触发灵光；80..85 留待标准舞步先转冷却）
    private static ResolverResult BurstOrCapSaberDanceRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        return DancerMicroRollout.CanSpendBurstOrCapSaberDance(in mini) && !ReserveTechnicalStep(in ctx)
            && PickSaberDance(ctx.Frame, in ctx.Target, ctx.Native, ctx.Forecast) is { } saber
                ? Hit(saber)
                : ResolverResult.NoDecision;
    }

    // 常规剑舞按自动或手动阈值判断，始终让出强对齐预留的技巧舞步窗口。
    private static ResolverResult SaberDanceRule(in DancerGcdContext ctx)
    {
        var mini = DancerMicroRollout.FromContext(in ctx);
        var threshold = ctx.Policy.SaberDanceThreshold.Read(ctx.Frame, ctx.CallbackContext);
        return DancerMicroRollout.CanSpendSaberDance(in mini, threshold) && !ReserveTechnicalStep(in ctx)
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

    // 起舞、两步和收尾锁都能在大舞前完成时允许起舞，预留时计入等待时间。
    private static bool CanFitStandardStep(in DancerGcdContext ctx, long start)
    {
        if (ctx.IsFlourishPending || ctx.IsDevilmentStarfallPending)
            return false;

        var mini = DancerMicroRollout.FromContext(in ctx, start);
        return DancerMicroRollout.CanStartStandardStep(in mini, ctx.ComboRemainingMs);
    }

    // 落幕舞本身可以穿插百花，只有准备起舞或为起舞等待时才需要额外让位。
    private static bool CanPlanStandardStep(in DancerGcdContext ctx, long start) =>
        CanFitStandardStep(in ctx, start) && !ShouldWeaveFlourishBeforeStep(in ctx, start)
        && !ShouldSpendBurstProcBeforeStandardStep(in ctx, start);

    private static bool ShouldSpendBurstProcBeforeStandardStep(in DancerGcdContext ctx, long start)
    {
        var next = ctx.GcdRemainingMs;
        var buff = Remaining(ctx.Frame, TechnicalFinishStatus);
        var afterDance = start + DancerMicroRollout.StandardTotalLockMs;
        if (buff <= next || buff > afterDance)
            return false;

        // 若连小舞收尾也赶不上团辅，先让仍能吃到团辅的高威技能出手。
        // 否则仅当已有预备会在收尾锁结束前过期时打破小舞节奏。
        var finishMissesBuff = buff <= start + DancerMicroRollout.StandardTimeToFinishMs;
        return (ctx.DawnLeft > next && (finishMissesBuff || ctx.DawnLeft <= afterDance)
                && DanceOfTheDawnRule(in ctx).Outcome == ResolverOutcome.Execute)
            || (ctx.TillanaLeft > next && (finishMissesBuff || ctx.TillanaLeft <= afterDance)
                && TillanaFallback(in ctx).Outcome == ResolverOutcome.Execute)
            || (ctx.StarfallLeft > next && (finishMissesBuff || ctx.StarfallLeft <= afterDance)
                && StarfallDanceRule(in ctx).Outcome == ResolverOutcome.Execute);
    }

    private static ResolverResult StandardStepRule(in DancerGcdContext ctx)
    {
        if (!CanPlanStandardStep(in ctx, ctx.GcdRemainingMs) || !CanStartStandardStep(ctx.Frame, ctx.Forecast))
        {
            return ResolverResult.NoDecision;
        }

        return CanSpendLastDanceFirst(in ctx, StandardStepId) ? Hit(LastDance) : SelfGcd(StandardStep);
    }

    // 临期对称/非对称触发与连击续段
    private static ResolverResult UrgentFlow(in DancerGcdContext ctx) =>
        ctx.FlowLeft > ctx.GcdRemainingMs && ctx.FlowLeft <= UrgentProcMs
            ? ResolveFlow(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentSymmetry(in DancerGcdContext ctx) =>
        ctx.SymmetryLeft > ctx.GcdRemainingMs && ctx.SymmetryLeft <= UrgentProcMs
            ? ResolveSymmetry(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult UrgentCombo(in DancerGcdContext ctx) =>
        ctx.ComboRemainingMs > 0 && ctx.ComboRemainingMs <= ComboUrgentMs
        && PickComboFinisher(ctx.Frame, ctx.AoeFiller, ctx.SelfHits, in ctx.Target, ctx.Native, ctx.Forecast) is { } urgentCombo
            ? urgentCombo.TargetCompatibility == ActionTargetCompatibility.Self ? SelfGcd(urgentCombo) : Hit(urgentCombo)
            : ResolverResult.NoDecision;

    // 常规触发（高威力优先）与 1-2 连击填充
    private static ResolverResult ProcFlow(in DancerGcdContext ctx) =>
        ctx.FlowLeft > ctx.GcdRemainingMs
            ? ResolveFlow(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult ProcSymmetry(in DancerGcdContext ctx) =>
        ctx.SymmetryLeft > ctx.GcdRemainingMs
            ? ResolveSymmetry(in ctx)
            : ResolverResult.NoDecision;

    private static ResolverResult ComboFinisher(in DancerGcdContext ctx) =>
        ctx.ComboRemainingMs > 0
        && PickComboFinisher(ctx.Frame, ctx.AoeFiller, ctx.SelfHits, in ctx.Target, ctx.Native, ctx.Forecast) is { } combo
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
            return ResolverResult.Execute(idle.Intent with { OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle });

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
