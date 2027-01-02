using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine;

/// <summary>帧内意图决策的来源分类，决定提交门规则、记账路径与状态反馈。</summary>
internal enum DecisionSource : byte
{
    None,
    ForcedRequest,
    ManualAction,
    Utility,
    ScheduledSprint,
    HardSprint,
    MechanicDutyAction,
    ScheduledMobility,
    HardMobility,
    Mitigation,
    TankBusterMitigation,
    FrameworkAction,
    DutyAction,
    Plan,
    HighRequest,
    Resolver,
    Pull
}

/// <summary>帧内意图决策结果：来源决定提交后的反馈路径（仅 Plan 来源能推进或失败 plan；优先级请求需记账）。</summary>
internal readonly record struct FrameDecision(
    ActionIntent? Intent,
    DecisionSource Source,
    PendingPriorityRequest? PrioritySource,
    bool StopFrame,
    IncomingMitigation? Mitigation = null,
    FrozenSubmission? FrozenAction = null,
    bool MitigationPreparation = false,
    bool ClipGcd = false,
    ResolverCandidateSelection? Candidate = null,
    bool OverwriteQueuedGcd = false,
    uint ManualBaseActionId = 0);

/// <summary>动作提交与日志流水线：负责窗口校验、冻结/实时核验、执行派发、账本登记及候选受理通知。</summary>
internal static class ActionSubmissionPipeline
{
    /// <summary>根据帧决策与意图解析执行历史条目的结构化来源。</summary>
    public static ExecutionOrigin ResolveOrigin(FrameDecision decision, in ActionIntent intent)
    {
        if (intent.Origin != ExecutionOrigin.Routine)
            return intent.Origin;
        if (decision.PrioritySource?.IsCustomHotkey == true)
            return ExecutionOrigin.HostCustomHotkey;
        if (decision.PrioritySource?.SourceKind == InvocationKind.Timeline)
            return ExecutionOrigin.Timeline;
        return decision.Source switch
        {
            DecisionSource.ManualAction => ExecutionOrigin.HostManual,
            DecisionSource.FrameworkAction or DecisionSource.DutyAction or DecisionSource.MechanicDutyAction
                or DecisionSource.Utility => ExecutionOrigin.HostFramework,
            DecisionSource.Mitigation or DecisionSource.TankBusterMitigation => ExecutionOrigin.HostMitigation,
            DecisionSource.ScheduledMobility or DecisionSource.HardMobility
                or DecisionSource.ScheduledSprint or DecisionSource.HardSprint => ExecutionOrigin.HostMobility,
            _ => ExecutionOrigin.Routine,
        };
    }

    /// <summary>整批候选被环境预检耗尽且首选是唯一超距证据时，向宿主一次性发布只读接敌需求。</summary>
    public static void PublishCandidateEngageNeed(
        in CombatFrame frame,
        IActionExecutionHost host,
        SchedulerDiagnostics diagnostics,
        CandidateEngageEvidence evidence)
    {
        if (evidence.TargetObjectId != frame.CurrentTarget.ObjectId)
            return;
        try
        {
            host.PublishCandidateEngageNeed(evidence.TargetObjectId, evidence.Kind, frame.Header.SampledAtMs);
        }
        catch (Exception exception)
        {
            diagnostics.RecordCandidateEngageNeedFailed(exception.GetType().Name);
            return;
        }
        diagnostics.RecordCandidateEngageNeed(evidence.Kind, evidence.TargetObjectId);
    }

    /// <summary>判断候选决策是否满足当前执行窗口的提交门。</summary>
    public static bool AllowsByDecisionSource(
        FrameDecision decision,
        in ActionIntent intent,
        in ExecutionWindow currentWindow,
        in ExecutionHostState state,
        IMemApiAction? actions)
        => decision.Source switch
        {
            DecisionSource.ManualAction => ManualActionQueue.Allows(intent, currentWindow, state, decision.ClipGcd, decision.OverwriteQueuedGcd),
            DecisionSource.FrameworkAction or DecisionSource.DutyAction or DecisionSource.Mitigation or DecisionSource.TankBusterMitigation
                => ExecutionWindowGates.AllowsFrameworkAction(intent, currentWindow, state),
            DecisionSource.HardSprint or DecisionSource.HardMobility
                => currentWindow.OgcdQueueOpen && !currentWindow.ClosedForCycle && !currentWindow.ServerAckPending,
            DecisionSource.ScheduledMobility
                => ExecutionWindowGates.Allows(intent, currentWindow),
            DecisionSource.MechanicDutyAction
                => intent.Lane == ActionLane.Gcd
                    ? (currentWindow.CanSubmitGcd
                        || (!currentWindow.ClosedForCycle
                            && !currentWindow.ServerAckPending
                            && decision.FrozenAction is { ActualId: > 0 and var mechActionId, Target: { Kind: ResolvedActionTargetKind.ObjectId, ObjectId: > 0 } mechTarget }
                            && actions is not null
                            && actions.CanQueueGcd(mechActionId, actions.GetCooldownMs(mechActionId), mechTarget.ObjectId)))
                    : (currentWindow.OgcdQueueOpen && !currentWindow.ClosedForCycle && !currentWindow.ServerAckPending),
            _ => ExecutionWindowGates.Allows(intent, currentWindow, decision.Source == DecisionSource.Plan,
                forced: decision.Source == DecisionSource.ForcedRequest)
        };

    /// <summary>采集当前帧事件队列中各源序号的高水位边界，用于确认回执归属。</summary>
    public static AttemptSequenceBoundaries CaptureEventBoundaries(in CombatFrame frame, out ulong maxBoundary)
    {
        maxBoundary = 0;
        ulong ordinal0 = 0, ordinal1 = 0, ordinal2 = 0, ordinal3 = 0, otherMax = 0;
        var frameEvents = frame.Events.Events.Span;
        for (var i = 0; i < frameEvents.Length; i++)
        {
            ref readonly var ev = ref frameEvents[i];
            if (ev.SourceSequence > maxBoundary)
                maxBoundary = ev.SourceSequence;
            switch (ev.SourceOrdinal)
            {
                case 0:
                    if (ev.SourceSequence > ordinal0) ordinal0 = ev.SourceSequence;
                    break;
                case 1:
                    if (ev.SourceSequence > ordinal1) ordinal1 = ev.SourceSequence;
                    break;
                case 2:
                    if (ev.SourceSequence > ordinal2) ordinal2 = ev.SourceSequence;
                    break;
                case 3:
                    if (ev.SourceSequence > ordinal3) ordinal3 = ev.SourceSequence;
                    break;
                default:
                    if (ev.SourceSequence > otherMax) otherMax = ev.SourceSequence;
                    break;
            }
        }
        return new AttemptSequenceBoundaries(true, ordinal0, ordinal1, ordinal2, ordinal3, otherMax, maxBoundary);
    }

    /// <summary>向包侧投递获选候选的唯一一次受理通知；异常或失败不影响已发请求与账本。</summary>
    public static void NotifyCandidateAccepted(
        IRotationCallbackHost rotation,
        SchedulerDiagnostics diagnostics,
        ResolverCandidateSelection candidate,
        in FrozenSubmission frozen,
        AttemptId attemptId,
        long submittedAtMs)
    {
        if (frozen.Target is not { } target)
        {
            diagnostics.RecordCandidateAcceptNotificationFailed(candidate.ResolverKey, candidate.LocalId, "MissingTarget");
            return;
        }
        var frozenTarget = target.Kind == ResolvedActionTargetKind.ObjectId
            ? new FrozenTarget(target.ObjectId, null)
            : new FrozenTarget(0UL, target.Location);
        var accepted = new AcceptedCandidate(candidate.LocalId, attemptId, frozen.ActualId, frozenTarget, submittedAtMs)
        {
            Plan = candidate.Plan,
        };
        bool notified;
        try
        {
            notified = rotation.NotifyCandidateAccepted(candidate.ResolverKey, in accepted);
        }
        catch (Exception exception)
        {
            diagnostics.RecordCandidateAcceptNotificationFailed(candidate.ResolverKey, candidate.LocalId, exception.GetType().Name);
            return;
        }
        if (!notified)
        {
            diagnostics.RecordCandidateAcceptNotificationFailed(candidate.ResolverKey, candidate.LocalId, "Rejected");
            return;
        }
        diagnostics.RecordCandidateAccepted(candidate.ResolverKey, candidate.LocalId, attemptId);
    }

    /// <summary>将已受理提交映射为活动流通知。</summary>
    public static void NotifyCommittedAction(
        Action<CommittedActionNotice>? sink,
        FrameDecision decision,
        in ActionIntent intent,
        uint actualActionId,
        long nowMs)
    {
        if (sink is null)
            return;

        CombatActivitySource source;
        CombatActivityTone tone;
        CombatActivityKind kind;
        long? countdownUntilMs = null;

        switch (decision.Source)
        {
            case DecisionSource.FrameworkAction:
                source = CombatActivitySource.Host;
                if (FrameworkActionDecision.IsAntiKnockback(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostAntiKnockback;
                    tone = CombatActivityTone.Warning;
                }
                else if (FrameworkActionDecision.IsInterrupt(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostInterrupt;
                    tone = CombatActivityTone.Warning;
                }
                else if (FrameworkActionDecision.IsRaise(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostRaise;
                    tone = CombatActivityTone.Info;
                }
                else if (FrameworkActionDecision.IsCleanse(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostCleanse;
                    tone = CombatActivityTone.Info;
                }
                else if (FrameworkActionDecision.IsTrueNorth(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostTrueNorth;
                    tone = CombatActivityTone.Info;
                }
                else if (FrameworkActionDecision.IsTankStance(intent.ActionKey))
                {
                    kind = CombatActivityKind.HostTankStance;
                    tone = CombatActivityTone.Info;
                }
                else
                {
                    kind = CombatActivityKind.HostFrameworkUtility;
                    tone = CombatActivityTone.Info;
                }
                break;

            case DecisionSource.DutyAction:
            case DecisionSource.MechanicDutyAction:
                source = CombatActivitySource.Host;
                tone = decision.Source == DecisionSource.MechanicDutyAction ? CombatActivityTone.Warning : CombatActivityTone.Info;
                kind = CombatActivityKind.HostDutyAction;
                break;

            case DecisionSource.Utility:
            case DecisionSource.ScheduledSprint:
            case DecisionSource.HardSprint:
            case DecisionSource.ScheduledMobility:
            case DecisionSource.HardMobility:
                source = CombatActivitySource.Host;
                tone = decision.Source is DecisionSource.HardSprint or DecisionSource.HardMobility
                    ? CombatActivityTone.Warning
                    : CombatActivityTone.Info;
                kind = CombatActivityKind.HostUtilityAction;
                break;

            case DecisionSource.ManualAction:
                source = CombatActivitySource.Host;
                tone = CombatActivityTone.Info;
                kind = CombatActivityKind.HostManualQueue;
                break;

            case DecisionSource.ForcedRequest:
            case DecisionSource.HighRequest:
                source = CombatActivitySource.Host;
                if (decision.PrioritySource?.SourceKind == InvocationKind.Timeline)
                {
                    tone = CombatActivityTone.Info;
                    kind = CombatActivityKind.HostTimelineCommand;
                }
                else
                {
                    tone = CombatActivityTone.Info;
                    kind = CombatActivityKind.HostHotkeyQueue;
                }
                break;

            case DecisionSource.Mitigation:
                source = CombatActivitySource.Acr;
                tone = CombatActivityTone.Accent;
                kind = CombatActivityKind.AcrMitigation;
                countdownUntilMs = decision.Mitigation?.Request.ImpactAtMs;
                break;

            case DecisionSource.TankBusterMitigation:
                source = CombatActivitySource.Acr;
                tone = CombatActivityTone.Warning;
                kind = CombatActivityKind.AcrTankBusterMitigation;
                countdownUntilMs = decision.Mitigation?.Request.ImpactAtMs;
                break;

            case DecisionSource.Plan:
                source = CombatActivitySource.Acr;
                tone = CombatActivityTone.Accent;
                kind = CombatActivityKind.AcrPlanStep;
                break;

            case DecisionSource.Pull:
                source = CombatActivitySource.Acr;
                tone = CombatActivityTone.Accent;
                kind = CombatActivityKind.AcrPullPrep;
                break;

            case DecisionSource.Resolver:
                if (intent.Kind == ActionKind.Potion)
                {
                    source = CombatActivitySource.Acr;
                    tone = CombatActivityTone.Accent;
                    kind = CombatActivityKind.AcrPotion;
                    break;
                }
                return;

            default:
                return;
        }

        sink(new CommittedActionNotice(source, tone, kind, actualActionId, intent.ActionKey, nowMs, countdownUntilMs));
    }

    /// <summary>生成目标的紧凑日志表示。</summary>
    public static string DescribeTarget(in ResolvedActionTarget target) => target.Kind == ResolvedActionTargetKind.ObjectId
        ? $"object:{target.ObjectId}"
        : $"location:{target.Location.X:F2},{target.Location.Y:F2},{target.Location.Z:F2}";

    /// <summary>输出提交成功的结构化战斗日志。</summary>
    public static void EmitSubmitOkCombatLog(
        in ActionIntent intent,
        uint actualId,
        in ResolvedActionTarget target,
        in ExecutionHostState state,
        AttemptId id,
        DecisionSource decisionSource,
        ConfirmPolicy confirmPolicy)
    {
        var targetField = target.Kind == ResolvedActionTargetKind.ObjectId
            ? CombatLog.Field("targetId", target.ObjectId)
            : CombatLog.FieldObj(
                "targetLoc",
                CombatLogField.Float("x", target.Location.X),
                CombatLogField.Float("y", target.Location.Y),
                CombatLogField.Float("z", target.Location.Z));

        CombatLog.Info(
            CombatLogCategory.Sched,
            "sched.submit.ok",
            nameof(CombatScheduler),
            null,
            CombatLog.Field("action", intent.ActionKey.Value),
            CombatLog.Field("actionId", actualId),
            CombatLog.Field("kind", ActionKindName(intent.Kind)),
            CombatLog.Field("lane", intent.Lane == ActionLane.Gcd ? "Gcd" : "Ogcd"),
            CombatLog.Field("weave", intent.Weave.ToString()),
            CombatLog.Field("targetKind", target.Kind == ResolvedActionTargetKind.ObjectId ? "ObjectId" : "Location"),
            targetField,
            CombatLog.Field("source", intent.Source),
            CombatLog.Field("decisionSource", DecisionSourceName(decisionSource)),
            CombatLog.Field("cycle", state.GcdCycle),
            CombatLog.Field("gcdRemainMs", (long)state.GcdRemainingMs),
            CombatLog.Field("attemptEpoch", id.Epoch),
            CombatLog.Field("attemptSeq", id.Sequence),
            CombatLog.Field("confirmPolicy", confirmPolicy switch
            {
                ConfirmPolicy.FireAndForget => "FireAndForget",
                ConfirmPolicy.LocalDispatch => "LocalDispatch",
                _ => "EventOrTimeout"
            }));
    }

    /// <summary>返回动作种类的静态字符串名。</summary>
    public static string ActionKindName(ActionKind kind) => kind switch
    {
        ActionKind.Gcd => "Gcd",
        ActionKind.Ogcd => "Ogcd",
        ActionKind.Item => "Item",
        ActionKind.Potion => "Potion",
        _ => "Virtual",
    };

    /// <summary>返回决策来源的静态字符串名。</summary>
    public static string DecisionSourceName(DecisionSource source) => source switch
    {
        DecisionSource.ForcedRequest => "ForcedRequest",
        DecisionSource.ManualAction => "ManualAction",
        DecisionSource.Utility => "Utility",
        DecisionSource.ScheduledSprint => "ScheduledSprint",
        DecisionSource.HardSprint => "HardSprint",
        DecisionSource.MechanicDutyAction => "MechanicDutyAction",
        DecisionSource.ScheduledMobility => "ScheduledMobility",
        DecisionSource.HardMobility => "HardMobility",
        DecisionSource.Mitigation => "Mitigation",
        DecisionSource.TankBusterMitigation => "TankBusterMitigation",
        DecisionSource.FrameworkAction => "FrameworkAction",
        DecisionSource.DutyAction => "DutyAction",
        DecisionSource.Plan => "Plan",
        DecisionSource.HighRequest => "HighRequest",
        DecisionSource.Resolver => "Resolver",
        DecisionSource.Pull => "Pull",
        _ => "None",
    };

    /// <summary>返回尝试终态的静态字符串名。</summary>
    public static string AttemptStateName(ActionAttemptState state) => state switch
    {
        ActionAttemptState.Submitted => "Submitted",
        ActionAttemptState.Confirmed => "Confirmed",
        ActionAttemptState.Rejected => "Rejected",
        ActionAttemptState.TimedOut => "TimedOut",
        ActionAttemptState.Cancelled => "Cancelled",
        _ => "Unknown",
    };

    /// <summary>校验冻结目标是否因无敌或保留突进层数应被拒绝。</summary>
    public static ContractErrorCode ValidateTargetAndReservedDash(
        in CombatFrame frame,
        in ExecutionHostState state,
        in ActionIntent intent,
        FrameDecision decision,
        in FrozenSubmission frozen,
        IRotationCallbackHost? rotation,
        MobilityScheduleRequest? pendingMobility,
        UpperLayerArbitrator upperLayer,
        IMemApiAction? actions,
        out ulong? targetObjectId,
        out bool isHostileTarget)
    {
        targetObjectId = frozen.Target!.Value.Kind == ResolvedActionTargetKind.ObjectId
            ? frozen.Target.Value.ObjectId
            : null;
        isHostileTarget = false;
        if (targetObjectId is { } enemyId && enemyId != state.ActorId
            && FrameQuery.TryFindEntity(in frame, enemyId, out var enemy))
        {
            isHostileTarget = enemy.IsHostile == true;
            var isDamagingMobility = decision.Source is DecisionSource.ScheduledMobility or DecisionSource.HardMobility
                && (pendingMobility?.Tier == MobilityTier.Tier2Damaging
                    || (JobMobilityProfile.TryGetAbility(frozen.ActualId, out var mobSpec) && mobSpec.DealsDamage));
            if (enemy.IsInvincible && !intent.AllowInvincibleTarget
                && (decision.Source is DecisionSource.Resolver or DecisionSource.Pull or DecisionSource.Plan
                    || decision.PrioritySource?.SourceKind == InvocationKind.Resolver
                    || isDamagingMobility)
                && (isHostileTarget || enemy.Category == CombatEntityCategory.Hostile
                    || enemy.Category == CombatEntityCategory.Friendly
                        && rotation?.ActionCatalog.TryGetEntry(intent.ActionKey, out var entry) == true
                        && entry.TargetCompatibility == ActionTargetCompatibility.Hostile))
                return ContractErrorCode.TargetUnavailable;
        }
        // ACR 输出突进不经过机制预约。冻结后按实际技能与原生充能复核，手动和时间轴请求不受影响。
        if (frame.ReservedDashActionId != 0 && frozen.ActualId == frame.ReservedDashActionId
            && decision.Source is DecisionSource.Resolver or DecisionSource.Pull
            && (upperLayer.IsMobilityInFlight(frozen.ActualId, state.NowMs)
                || (actions is null ? !JobMobilityProfile.HasSpareDashCharge(in frame) : actions.CurrentCharges(frozen.ActualId) <= 1u)))
            return ContractErrorCode.ActionUnavailable;

        return ContractErrorCode.None;
    }

    /// <summary>输出减伤触发的结构化战斗日志。</summary>
    public static void EmitMitigationTriggerLog(
        in CombatFrame frame,
        in ActionIntent intent,
        uint actualId,
        IncomingMitigation mitigation,
        bool isPreparation)
    {
        CombatLog.Info(
            CombatLogCategory.Req,
            "req.mit.trigger",
            nameof(CombatScheduler),
            null,
            CombatLog.Field("action", intent.ActionKey.Value),
            CombatLog.Field("actionId", actualId),
            CombatLog.Field("hintSource", MitigationHintSourceName(mitigation.Source)),
            CombatLog.Field("enemyActionId", mitigation.Request.EnemyActionId),
            CombatLog.Field("casterId", mitigation.Request.CasterObjectId),
            CombatLog.Field("targetId", mitigation.Request.TargetObjectId),
            CombatLog.Field("impactAtMs", mitigation.Request.ImpactAtMs),
            CombatLog.Field("leadMs", mitigation.Request.ImpactAtMs - frame.Header.SampledAtMs),
            CombatLog.Field("isPreparation", isPreparation));
    }

    /// <summary>返回减伤提示来源的静态字符串名。</summary>
    public static string MitigationHintSourceName(MitigationHintSource source) => source switch
    {
        MitigationHintSource.EnemyCast => "EnemyCast",
        MitigationHintSource.DamageMarker => "DamageMarker",
        MitigationHintSource.WorldRaidwide => "WorldRaidwide",
        MitigationHintSource.WorldTankBuster => "WorldTankBuster",
        MitigationHintSource.TimelineEvent => "TimelineEvent",
        MitigationHintSource.BossCast => "BossCast",
        _ => "Unknown",
    };
}
