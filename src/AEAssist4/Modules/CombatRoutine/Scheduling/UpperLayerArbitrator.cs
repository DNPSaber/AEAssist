using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;

namespace AEAssist4.CombatRoutine;

/// <summary>可复用的宿主预约动作槽位（零堆分配），统一管理待提交请求、截止过期与按来源撤销语义。</summary>
internal struct ScheduledHostActionSlot<T> where T : struct
{
    private bool _hasValue;
    private T _value;
    private string? _source;
    private long _deadlineMs;

    /// <summary>当前是否存在挂起请求。</summary>
    public readonly bool HasValue => _hasValue;

    /// <summary>当前挂起请求（无值时返回 null）。</summary>
    public readonly T? Value => _hasValue ? _value : null;

    /// <summary>写入或覆盖当前槽位请求。</summary>
    public void Set(in T value, string? source, long deadlineMs)
    {
        _hasValue = true;
        _value = value;
        _source = source;
        _deadlineMs = deadlineMs;
    }

    /// <summary>若当前挂起请求已过截止时间则清空并返回 true。</summary>
    public bool Expire(long nowMs)
    {
        if (!_hasValue || nowMs <= _deadlineMs)
            return false;
        Clear();
        return true;
    }

    /// <summary>读取未过期请求；若已过期则自动清空并返回 false。</summary>
    public bool TryGetActive(long nowMs, out T value)
    {
        if (!_hasValue)
        {
            value = default;
            return false;
        }
        if (nowMs > _deadlineMs)
        {
            Clear();
            value = default;
            return false;
        }
        value = _value;
        return true;
    }

    /// <summary>撤销当前挂起请求；<paramref name="source"/> 非空时仅当来源完全一致才撤销。</summary>
    public bool Cancel(string? source = null)
    {
        if (!_hasValue)
            return false;
        if (source is not null && !string.Equals(_source, source, StringComparison.Ordinal))
            return false;
        Clear();
        return true;
    }

    /// <summary>无条件清空槽位。</summary>
    public void Clear()
    {
        _hasValue = false;
        _value = default;
        _source = null;
        _deadlineMs = 0L;
    }
}

/// <summary>上层宿主动作仲裁器：统一管理冲刺、机制副本技能与主动位移槽位、在途防重锁、硬断条检查及上层抢占选择。</summary>
internal sealed class UpperLayerArbitrator(
    PriorityRequestFacade priority,
    AttemptLedger attempts,
    IMemApiAction? actions,
    IMobilityScheduleSource? mobilitySource,
    Func<IReadOnlyList<TimelineEncounterEvent>?>? timelineEvents,
    Func<(TimelineSchedule? Schedule, TimelinePhaseState PhaseState)>? timelineContext,
    Action<uint, long>? onMechanicActionSubmitted,
    ViperFollowupTracker viperFollowups,
    Func<bool> isLiveManualMovementActive,
    Func<long> getEpoch)
{
    // 冲刺冷却 60s + 3s 裕量：非必死级冲刺请求须遵守时间轴 63s 预留。
    internal const long TimelineSprintReservationWindowMs = 63_000L;
    // 冲刺战中持续 10s，保留 2s 提前量：8s 内即将到达的时间轴冲刺点允许 ContingencySafety 提前开启覆盖。
    internal const long TimelineSprintActiveOverlapMs = 8_000L;
    internal const long HardPonrSlidecastWindowMaxMs = 450L;

    private ScheduledHostActionSlot<MobilityScheduleRequest> _mobilitySlot;
    private uint _inFlightMobilityActionId;
    private AttemptId _inFlightMobilityAttemptId;
    private AttemptId _jobMovementAttemptId;
    private long _inFlightMobilityLockUntilMs = long.MinValue;

    /// <summary>当前挂起的主动离散位移预约请求。</summary>
    public MobilityScheduleRequest? PendingMobility => _mobilitySlot.Value;

    /// <summary>当前挂起的疾跑预约请求。</summary>
    public SprintScheduleRequest? PendingSprint => priority.PendingSprint;

    /// <summary>当前挂起的机制副本特殊技能预约请求。</summary>
    public MechanicActionScheduleRequest? PendingMechanicAction => priority.PendingMechanicAction;

    /// <summary>记录一个由普通职业循环提交的位移尝试，便于终态回传。</summary>
    public void SetJobMovementAttempt(AttemptId attemptId) => _jobMovementAttemptId = attemptId;

    /// <summary>提交疾跑非阻塞预约请求。</summary>
    public ContractExecutionResult RequestSprint(in SprintScheduleRequest request, bool stopped)
    {
        if (stopped || request.DeadlineMs < request.EarliestMs)
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);
        if (priority.PendingSprint is { } existing
            && existing.Priority > request.Priority
            && !string.Equals(existing.Source, request.Source, StringComparison.Ordinal))
        {
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);
        }
        priority.PendingSprint = request;
        return new(true, ContractErrorCode.None, null);
    }

    /// <summary>撤销挂起的疾跑预约。</summary>
    public bool CancelSprint(string? source = null)
    {
        if (priority.PendingSprint is not { } existing)
            return false;
        if (source is not null && !string.Equals(existing.Source, source, StringComparison.Ordinal))
            return false;
        priority.PendingSprint = null;
        return true;
    }

    /// <summary>提交机制副本特殊技能非阻塞预约请求。</summary>
    public ContractExecutionResult RequestMechanicAction(in MechanicActionScheduleRequest request, bool stopped)
    {
        if (stopped || request.ActionId == 0u || request.DeadlineMs < request.EarliestMs)
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);
        if (priority.PendingMechanicAction is { } existing
            && existing.Priority > request.Priority
            && !string.Equals(existing.Source, request.Source, StringComparison.Ordinal))
        {
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);
        }
        priority.PendingMechanicAction = request;
        return new(true, ContractErrorCode.None, null);
    }

    /// <summary>撤销挂起的机制副本特殊技能预约。</summary>
    public bool CancelMechanicAction(string? source = null)
    {
        if (priority.PendingMechanicAction is not { } existing)
            return false;
        if (source is not null && !string.Equals(existing.Source, source, StringComparison.Ordinal))
            return false;
        priority.PendingMechanicAction = null;
        return true;
    }

    /// <summary>提交机制避险规划器的主动离散位移非阻塞预约请求。</summary>
    public ContractExecutionResult RequestMobility(in MobilityScheduleRequest request, bool stopped)
    {
        if (stopped || request.ActionId == 0u || request.DeadlineMs < request.EarliestMs || !request.IsAuthorizedByPolicy())
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);

        if (_mobilitySlot.Value is { } existing
            && existing.IsSurvivalMandatory
            && !request.IsSurvivalMandatory
            && !string.Equals(existing.Source, request.Source, StringComparison.Ordinal))
        {
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);
        }

        _mobilitySlot.Set(in request, request.Source, request.DeadlineMs);
        return new(true, ContractErrorCode.None, null);
    }

    /// <summary>撤销挂起的主动离散位移预约。</summary>
    public bool CancelMobility(string? source = null) => _mobilitySlot.Cancel(source);

    /// <summary>按当前时间统一清理全部过期的上层宿主预约项。</summary>
    public void ExpireAll(long nowMs)
    {
        if (priority.PendingSprint is { } pendingSprint && nowMs > pendingSprint.DeadlineMs)
            priority.PendingSprint = null;
        if (priority.PendingMechanicAction is { } pendingMech && nowMs > pendingMech.DeadlineMs)
            priority.PendingMechanicAction = null;
        _mobilitySlot.Expire(nowMs);
        if (priority.PendingUtility is { DeadlineMs: { } utilityDeadline } && nowMs > utilityDeadline)
            priority.PendingUtility = null;
    }

    /// <summary>清空全部挂起槽位与在途位移锁定状态（停止/换 scope 时调用）。</summary>
    public void ClearAll(bool includeUtility = true)
    {
        if (includeUtility)
            priority.PendingUtility = null;
        priority.PendingSprint = null;
        priority.PendingMechanicAction = null;
        _mobilitySlot.Clear();
        _inFlightMobilityActionId = 0u;
        _inFlightMobilityAttemptId = default;
        _jobMovementAttemptId = default;
        _inFlightMobilityLockUntilMs = long.MinValue;
    }

    /// <summary>判断指定位移技当前是否处于在途防重锁定窗口或尚有未结算提交。</summary>
    public bool IsMobilityInFlight(uint actionId, long nowMs) =>
        (_inFlightMobilityActionId == actionId && nowMs < _inFlightMobilityLockUntilMs)
        || attempts.HasSubmittedAction(actionId);

    /// <summary>通知上层槽位提交结果并更新在途锁定与回调。</summary>
    public void OnSubmitted(
        DecisionSource source,
        ContractExecutionResult result,
        uint submittedActionId,
        long nowMs)
    {
        if (source == DecisionSource.Utility
            && (result.Succeeded
                || result.ErrorCode is ContractErrorCode.DeadlineExpired or ContractErrorCode.InvalidTarget
                || priority.PendingUtility is { DeadlineMs: null }))
            priority.PendingUtility = null;

        if (source is DecisionSource.ScheduledSprint or DecisionSource.HardSprint
            && (result.Succeeded || result.ErrorCode == ContractErrorCode.DeadlineExpired))
            priority.PendingSprint = null;

        if (source == DecisionSource.MechanicDutyAction)
        {
            if (result.Succeeded)
            {
                priority.PendingMechanicAction = null;
                onMechanicActionSubmitted?.Invoke(submittedActionId, nowMs);
            }
            else if (result.ErrorCode == ContractErrorCode.DeadlineExpired)
            {
                priority.PendingMechanicAction = null;
            }
        }

        if (source is DecisionSource.ScheduledMobility or DecisionSource.HardMobility)
        {
            if (result.Succeeded)
            {
                var animLockMs = _mobilitySlot.Value?.AnimationLockMs ?? 600;
                var dedupLockMs = Math.Clamp((long)animLockMs + 300L, 650L, 1_200L);
                _mobilitySlot.Clear();
                _inFlightMobilityActionId = submittedActionId;
                _inFlightMobilityLockUntilMs = checked(nowMs + dedupLockMs);
                var mobilityAttemptId = result.AttemptId ?? default;
                _inFlightMobilityAttemptId = mobilityAttemptId;
                mobilitySource?.ConfirmMobilityActionSubmitted(submittedActionId, nowMs, mobilityAttemptId);
            }
            else if (result.ErrorCode == ContractErrorCode.DeadlineExpired)
            {
                _mobilitySlot.Clear();
            }
        }
    }

    /// <summary>在动作尝试到达终态时清理在途位移锁并回传终态通知。</summary>
    public void OnAttemptTerminal(AttemptId attemptId, ActionAttemptState state, long settleAtMs)
    {
        if (_inFlightMobilityAttemptId != default && attemptId == _inFlightMobilityAttemptId)
        {
            _inFlightMobilityAttemptId = default;
            if (state is ActionAttemptState.Rejected or ActionAttemptState.TimedOut or ActionAttemptState.Cancelled)
            {
                _inFlightMobilityActionId = 0u;
                _inFlightMobilityLockUntilMs = long.MinValue;
            }
            mobilitySource?.NotifyMobilityAttemptTerminal(attemptId, state, settleAtMs);
        }
        else if (_jobMovementAttemptId != default && attemptId == _jobMovementAttemptId)
        {
            _jobMovementAttemptId = default;
            mobilitySource?.NotifyMobilityAttemptTerminal(attemptId, state, settleAtMs);
        }
    }

    /// <summary>判断是否需要因挂起的 Hard PONR 疾跑、机制技能或救命位移立即打断读条。</summary>
    public bool RequiresHardPonrCastCancel(in CombatFrame frame, bool stopped, float gcdRemainingMs = 0f)
    {
        if (stopped)
            return false;
        var inSlidecastWindow = frame.Player.IsCasting == true
            && frame.Player.CastRemainingMs is > 0 and <= HardPonrSlidecastWindowMaxMs;
        if (!inSlidecastWindow
            && priority.PendingSprint is { } sprint
            && sprint.IsInHardPonrWindow(frame.Header.SampledAtMs)
            && IsSprintReadyForSchedule())
        {
            return true;
        }
        if (priority.PendingMechanicAction is { } mechAction
            && mechAction.IsInHardPonrWindow(frame.Header.SampledAtMs, gcdRemainingMs)
            && IsMechanicActionReadyForSchedule(in mechAction, frame.Player.ObjectId))
        {
            return true;
        }
        if (!inSlidecastWindow
            && _mobilitySlot.Value is { IsSurvivalMandatory: true } mobility
            && !isLiveManualMovementActive()
            && mobility.IsInHardPonrWindow(frame.Header.SampledAtMs)
            && IsMobilityActionReadyForSchedule(in mobility, frame.Header.SampledAtMs, in frame))
        {
            return true;
        }
        return false;
    }

    /// <summary>尝试选择挂起的软/硬疾跑预约。</summary>
    public bool TrySelectScheduledSprint(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        out FrameDecision decision)
    {
        decision = default;
        if (priority.PendingSprint is not { } sprint)
            return false;

        var nowMs = hostState.NowMs;
        if (nowMs > sprint.DeadlineMs)
        {
            priority.PendingSprint = null;
            return false;
        }

        if (nowMs < sprint.EarliestMs || !IsSprintReadyForSchedule())
            return false;

        var inHardPonr = sprint.IsInHardPonrWindow(nowMs);
        if (inHardPonr)
        {
            // Hard PONR 抢救窗：若仍在读条（且未进入滑步末窗）则触发强制断条，并在下一无锁可用帧无视全部职业护栏强交疾跑。
            if (hostState.IsCasting)
            {
                var inSlidecastWindow = frame.Player.CastRemainingMs is > 0 and <= HardPonrSlidecastWindowMaxMs;
                if (!hostState.ForceCancelCast && !inSlidecastWindow)
                    actions?.TryCancelCast(frame.Player.ObjectId);
                return false;
            }

            if (!lastWindow.OgcdQueueOpen || lastWindow.ClosedForCycle || lastWindow.ServerAckPending)
                return false;

            var hardIntent = CombatRoutineService.CreateSprintIntent(sprint.Source, frame.Encounter.InCombat == true, sprint.DeadlineMs);
            decision = new(hardIntent, DecisionSource.HardSprint, null, false);
            return true;
        }

        // Soft 预约窗：遵守时间轴 63s 冲刺预留，保护 RDM 连咏、NIN 结印/天地人、引导技与活跃读条；未开自然 oGCD 窗时绝不阻塞下游动作。
        if (HasUpcomingTimelineSprintReservation(in frame, sprint.Priority))
            return false;

        if (SprintJobGuardrails.HasDisruptiveState(in frame, hostState.IsCasting))
            return false;

        var softIntent = CombatRoutineService.CreateSprintIntent(sprint.Source, frame.Encounter.InCombat == true, sprint.DeadlineMs);
        if (!ExecutionWindowGates.Allows(softIntent, lastWindow))
            return false;

        decision = new(softIntent, DecisionSource.ScheduledSprint, null, false);
        return true;
    }

    /// <summary>查询当前时间轴在未来预留窗内是否已为疾跑保留了强制使用点。</summary>
    public bool HasUpcomingTimelineSprintReservation(in CombatFrame frame, SprintSchedulePriority priorityLevel)
    {
        if (priorityLevel == SprintSchedulePriority.MandatoryHard)
            return false;

        var minDeltaExclusiveMs = priorityLevel == SprintSchedulePriority.ContingencySafety
            ? TimelineSprintActiveOverlapMs
            : 0L;

        TimelineSchedule? schedule = null;
        TimelinePhaseState phaseState = default;
        if (timelineContext is not null)
            (schedule, phaseState) = timelineContext();

        if (schedule?.PhaseGraph is { Phases: { Count: > 0 } phases }
            && !string.IsNullOrWhiteSpace(phaseState.PhaseId)
            && phaseState.PhaseElapsedMs >= 0)
        {
            for (var i = 0; i < phases.Count; i++)
            {
                var phase = phases[i];
                if (!string.Equals(phase.Id, phaseState.PhaseId, StringComparison.Ordinal))
                    continue;
                if (HasReservedSprintInEvents(phase.Events, phaseState.PhaseElapsedMs, minDeltaExclusiveMs))
                    return true;
                break;
            }
        }

        if (frame.Encounter.CombatElapsedMs is { } combatElapsedMs && combatElapsedMs >= 0)
        {
            var globalEvents = schedule?.Events ?? timelineEvents?.Invoke();
            if (globalEvents is not null && HasReservedSprintInEvents(globalEvents, combatElapsedMs, minDeltaExclusiveMs))
                return true;
        }

        return false;
    }

    /// <summary>尝试选择挂起的机制副本特殊技能预约。</summary>
    public bool TrySelectMechanicDutyAction(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        out FrameDecision decision)
    {
        decision = default;
        if (priority.PendingMechanicAction is not { } req)
            return false;

        var nowMs = hostState.NowMs;
        if (nowMs > req.DeadlineMs)
        {
            priority.PendingMechanicAction = null;
            return false;
        }

        if (nowMs < req.EarliestMs || !IsMechanicActionReadyForSchedule(in req, frame.Player.ObjectId))
            return false;

        var targetId = req.TargetObjectId != 0UL ? req.TargetObjectId : frame.Player.ObjectId;
        if (!req.IsTargetArea && targetId == 0UL)
            return false;

        var resolvedTarget = req.IsTargetArea
            ? ResolvedActionTarget.ForLocation(req.TargetLocation)
            : ResolvedActionTarget.ForObjectId(targetId);

        var inHardPonr = req.IsInHardPonrWindow(nowMs, hostState.GcdRemainingMs);
        if (inHardPonr && hostState.IsCasting)
        {
            if (!hostState.ForceCancelCast)
                actions?.TryCancelCast(frame.Player.ObjectId);
            return false;
        }

        if (!inHardPonr && SprintJobGuardrails.HasDisruptiveState(in frame, hostState.IsCasting))
            return false;

        if (req.IsGcd)
        {
            var canQueue = !lastWindow.ClosedForCycle
                && !lastWindow.ServerAckPending
                && !req.IsTargetArea
                && actions is not null
                && actions.CanQueueGcd(req.ActionId, actions.GetCooldownMs(req.ActionId), targetId);
            if (!lastWindow.CanSubmitGcd && !canQueue)
                return false;
        }
        else
        {
            if (hostState.IsCasting)
                return false;
            if (!lastWindow.OgcdQueueOpen || lastWindow.ClosedForCycle || lastWindow.ServerAckPending)
                return false;
        }

        var intent = CombatRoutineService.CreateMechanicActionIntent(in req, frame.Encounter.InCombat == true);
        var frozen = new FrozenSubmission(ContractErrorCode.None, req.ActionId, resolvedTarget)
        {
            ExpectedCastTimeMs = req.HasCastTime ? (long)MathF.Ceiling(req.CastTimeMs) : 0L
        };
        decision = new(intent, DecisionSource.MechanicDutyAction, null, false, FrozenAction: frozen);
        return true;
    }

    /// <summary>判断当前剩余 GCD 插槽容量是否足以安全插入主动位移技而不挤占必插追击能力技。</summary>
    public bool CanFitMobilityWeave(
        in CombatFrame frame,
        in ExecutionHostState state,
        in ExecutionWindow lastWindow,
        in MobilityScheduleRequest request,
        long actionQueueWindowMs)
    {
        if (!lastWindow.CanSubmitOgcd || state.GcdDurationMs <= 0f)
            return false;

        var followups = viperFollowups.CountPendingFollowupsForMobility(
            request.ActionId,
            in frame,
            in state,
            in lastWindow,
            attempts,
            getEpoch(),
            actionQueueWindowMs);
        if (lastWindow.RemainingWeaveCapacity <= followups)
            return false;
        var lockMs = Math.Max(request.AnimationLockMs, state.WeaveLockBudgetMs) + followups * state.WeaveLockBudgetMs;
        return state.GcdRemainingMs >= lockMs + state.LatencyMs + state.SafetyMarginMs;
    }

    /// <summary>尝试选择挂起的主动离散位移预约。</summary>
    public bool TrySelectScheduledMobilityAction(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        out FrameDecision decision)
    {
        decision = default;
        if (_mobilitySlot.Value is not { } req)
            return false;

        // 同帧实时复核原生手动移动输入，消除 P5（CombatRoutine）先于 P11（MovementArbitration）产生的 1 帧滞后误发。
        if (isLiveManualMovementActive())
        {
            _mobilitySlot.Clear();
            return false;
        }

        var nowMs = hostState.NowMs;
        if (nowMs > req.DeadlineMs || !req.IsAuthorizedByPolicy())
        {
            _mobilitySlot.Clear();
            return false;
        }

        if (nowMs < req.EarliestMs)
            return false;

        if (hostState.ActionsSuppressed
            || hostState.SuppressActions
            || frame.WorldHints.ImminentSpecialMode is WorldSpecialMode.NoMovement or WorldSpecialMode.Pyretic)
        {
            return false;
        }

        if (!IsMobilityActionReadyForSchedule(in req, nowMs, in frame))
            return false;

        var targetId = req.TargetObjectId != 0UL ? req.TargetObjectId : frame.Player.ObjectId;
        if (!req.IsTargetArea && targetId == 0UL)
            return false;

        var resolvedTarget = req.IsTargetArea
            ? ResolvedActionTarget.ForLocation(req.TargetLocation)
            : ResolvedActionTarget.ForObjectId(targetId);

        var inHardPonr = req.IsInHardPonrWindow(nowMs);
        if (inHardPonr)
        {
            if (hostState.IsCasting)
            {
                var inSlidecastWindow = frame.Player.CastRemainingMs is > 0 and <= HardPonrSlidecastWindowMaxMs;
                if (!hostState.ForceCancelCast && !inSlidecastWindow)
                    actions?.TryCancelCast(frame.Player.ObjectId);
                return false;
            }

            if (!lastWindow.OgcdQueueOpen || lastWindow.ClosedForCycle || lastWindow.ServerAckPending)
                return false;

            var hardIntent = CreateMobilityActionIntent(in req, frame.Encounter.InCombat == true);
            var hardFrozen = new FrozenSubmission(ContractErrorCode.None, req.ActionId, resolvedTarget);
            decision = new(hardIntent, DecisionSource.HardMobility, null, false, FrozenAction: hardFrozen);
            return true;
        }

        // 非救命软窗：严格遵守读条与职业破坏态护栏（绝不在读条不可打断/连续咏唱/结印/天地人/引导技期间盲目插队）。
        if (SprintJobGuardrails.HasDisruptiveState(in frame, hostState.IsCasting))
            return false;

        var softIntent = CreateMobilityActionIntent(in req, frame.Encounter.InCombat == true);
        if (!ExecutionWindowGates.Allows(softIntent, lastWindow))
            return false;

        var softFrozen = new FrozenSubmission(ContractErrorCode.None, req.ActionId, resolvedTarget);
        decision = new(softIntent, DecisionSource.ScheduledMobility, null, false, FrozenAction: softFrozen);
        return true;
    }

    private bool IsSprintReadyForSchedule()
        => actions is null
           || (actions.IsActionOffCooldown(SharedCombatFacts.SprintActionId)
               && actions.GetCooldownMs(SharedCombatFacts.SprintActionId) <= 0f);

    private static bool HasReservedSprintInEvents(
        IReadOnlyList<TimelineEncounterEvent> events,
        long elapsedMs,
        long minDeltaExclusiveMs)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Skippable || !IsTimelineSprintReservedEvent(ev))
                continue;

            var deltaMs = ev.OffsetMs - elapsedMs;
            if (deltaMs > minDeltaExclusiveMs && deltaMs <= TimelineSprintReservationWindowMs)
                return true;
        }

        return false;
    }

    private static bool IsTimelineSprintReservedEvent(TimelineEncounterEvent ev)
    {
        var tags = ev.Tags;
        for (var i = 0; i < tags.Count; i++)
        {
            var tag = tags[i];
            if (tag.Contains("sprint", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private bool IsMechanicActionReadyForSchedule(in MechanicActionScheduleRequest request, ulong playerObjectId)
    {
        if (actions is null)
            return true;

        var actionId = request.ActionId;
        if (actions.CurrentCharges(actionId) > 0u)
            return true;
        if (actions.IsActionOffCooldown(actionId) && actions.GetCooldownMs(actionId) <= 0f)
            return true;
        if (request.IsGcd && !request.IsTargetArea)
        {
            var targetId = request.TargetObjectId != 0UL ? request.TargetObjectId : playerObjectId;
            if (targetId != 0UL && actions.CanQueueGcd(actionId, actions.GetCooldownMs(actionId), targetId))
                return true;
        }
        return false;
    }

    private bool IsMobilityActionReadyForSchedule(in MobilityScheduleRequest request, long nowMs, in CombatFrame frame)
    {
        if (request.ActionId == 0u || !request.IsAuthorizedByPolicy() || IsMobilityInFlight(request.ActionId, nowMs))
            return false;

        // 预约可能早于开关变更或手动突进，按本帧保留要求重新检查，只有强制救命可用最后一层。
        var reserveDash = request.ActionId == frame.ReservedDashActionId && !request.IsSurvivalMandatory;
        var freeWeave = request.RequiresFreeWeave && !request.IsSurvivalMandatory;
        if (actions is null)
            return !freeWeave && (!reserveDash || JobMobilityProfile.HasSpareDashCharge(in frame));

        var actionId = request.ActionId;
        if (!actions.IsUnlocked(actionId) || !actions.IsLevelEnough(actionId))
            return false;

        var charges = actions.CurrentCharges(actionId);
        if ((reserveDash || freeWeave) && charges <= 1u)
            return false;
        if (freeWeave && actions.GetCooldownMs(actionId) is not <= 0f)
            return false;
        if (charges > 0u)
        {
            var reserveFloor = (request.IsSurvivalMandatory || request.AllowLastCharge)
                ? (byte)0
                : request.MinChargesToReserve;
            return charges > reserveFloor;
        }

        return actions.IsActionOffCooldown(actionId) && actions.GetCooldownMs(actionId) <= 0f;
    }

    private static ActionIntent CreateMobilityActionIntent(in MobilityScheduleRequest request, bool inCombat)
        => new(
            new($"host.mechanic-action.{request.ActionId}"),
            ActionKind.Ogcd,
            ActionLane.Ogcd,
            request.IsTargetArea
                ? ActionTarget.ForLocation(request.TargetLocation)
                : (request.TargetObjectId != 0UL ? ActionTarget.ForObjectId(request.TargetObjectId) : ActionTarget.Self),
            DeadlineMs: request.DeadlineMs,
            Source: string.IsNullOrWhiteSpace(request.Source) ? MobilityScheduleRequest.DefaultMechanicsSource : request.Source)
        {
            OgcdWeavePolicy = OgcdWeavePolicy.AllowIdle,
            PrePull = !inCombat
        };

    /// <summary>尝试选择抢占 Plan/Resolver 的上层宿主意图（Forced、手动、utility、防击退、疾跑、机制技、位移、减伤、框架技、盾姿、副本技）。</summary>
    public bool TrySelectUpperLayerIntent(
        in CombatFrame frame,
        in CombatFrame packageFrame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        IActionExecutionHost host,
        IRotationCallbackHost? rotation,
        ICombatFrame callbackFrame,
        CastSubmissionGate castGate,
        ManualActionQueue manualActions,
        FrameworkActionDecision? frameworkActionDecision,
        DutyActionAutomation? dutyActions,
        IncomingDamageMitigation? mitigation,
        IncomingDamageForecastTracker? damageForecast,
        CombatRoutineSettings? settings,
        Func<uint, bool> hasSubmittedAction,
        bool stopped,
        long epoch,
        bool planActive,
        bool acrDeclaresSwiftcast,
        long actionQueueWindowMs,
        Action<long> interruptPlan,
        out FrameDecision decision,
        out bool holdManualGcdLane)
    {
        holdManualGcdLane = false;
        // Forced：外部强制动作，赢过一切（选择时已按窗口过滤）；InterruptPlan 策略下立即打断激活中的 plan。
        var forced = priority.Queue.Select(PriorityClass.Forced, lastWindow, callbackFrame, castGate, host, hostState.NowMs, actions);
        if (forced is not null)
        {
            if (forced.Template.InterruptionPolicy == PriorityInterruptionPolicy.InterruptPlan)
                interruptPlan(hostState.NowMs);
            decision = new(forced.Intent, DecisionSource.ForcedRequest, forced, false);
            return true;
        }

        var canOverwriteQueuedGcd = !stopped
            && !hostState.ActionsSuppressed
            && !lastWindow.ClosedForCycle
            && !hostState.IsCasting
            && !lastWindow.ServerAckPending
            && hostState.AnimationLockMs <= 0
            && lastWindow.AnimationLockRemainingMs <= 0
            && lastWindow.PrePullOpenMs is not > 0
            && hostState.GcdRemainingMs > 0 && hostState.GcdRemainingMs <= actionQueueWindowMs
            && attempts.HasSupersedeableQueuedGcd(epoch, hostState.GcdCycle);

        if (host is IManualActionExecutionHost manualHost
            && manualActions.Select(lastWindow, hostState, manualHost, attempts, actions,
                out holdManualGcdLane,
                castGate.ForManualHotbar(in frame, in hostState),
                allowClipGcd: settings?.ClipGcdOnManualMovement == true,
                canOverwriteQueuedGcd: canOverwriteQueuedGcd) is { } manual)
        {
            decision = new(manual.Intent, DecisionSource.ManualAction, null, false, FrozenAction: manual.Frozen,
                ClipGcd: manual.ClipGcd, OverwriteQueuedGcd: manual.OverwriteQueuedGcd,
                ManualBaseActionId: manual.BaseActionId);
            return true;
        }

        // 宿主 utility：非阻塞等待——窗口未开放时绝不阻塞下游减伤、防击退框架技与正常 GCD。
        if (priority.PendingUtility is { } utility)
        {
            if (utility.DeadlineMs is { } utilityDeadline && hostState.NowMs > utilityDeadline)
            {
                priority.PendingUtility = null;
            }
            else if (!castGate.Blocks(callbackFrame, utility)
                && ExecutionWindowGates.Allows(utility, lastWindow)
                && (actions is null
                    || !CombatRoutineService.TryParseHostUtilityActionId(utility.ActionKey, out var utilActionId)
                    || (actions.IsActionOffCooldown(utilActionId) && actions.GetCooldownMs(utilActionId) <= 0f)))
            {
                decision = new(utility, DecisionSource.Utility, null, false);
                return true;
            }
        }

        // 可防击退处于触发窗口时，防击退（亲疏自行/沉稳咏唱）优先级高于救命疾跑：
        // 避免 Plan B 回退期 HardSprint 抢占唯一 oGCD 窗并锁死动画锁，导致错过防击退窗被击退坠崖。
        if (frameworkActionDecision is { } urgentFramework && lastWindow.PrePullOpenMs is not > 0
            && hostState.KnockbackAtMs.HasValue
            && ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, hostState))
        {
            var antiKb = urgentFramework.SelectUrgentAntiKnockback(packageFrame, hostState.KnockbackAtMs, hasSubmittedAction);
            if (antiKb is { } antiKbAction
                && !castGate.Blocks(antiKbAction.Intent.Kind, antiKbAction.CastTimeMs, antiKbAction.Intent.ActionKey, antiKbAction.ActionId)
                && PrepareFrameworkAction(frame, antiKbAction) is { Intent: not null } preparedAntiKb)
            {
                decision = preparedAntiKb;
                return true;
            }
        }

        // 非阻塞疾跑预约器：支持 Soft 双阶段职业破坏护栏与 Hard PONR 抢救强交，窗口未开时绝不阻塞下游动作。
        if (TrySelectScheduledSprint(in frame, in hostState, in lastWindow, out decision))
            return true;

        // 机制驱动的副本特殊技能预约器：与冲刺预约同级、高于常规减伤/副本技能/Plan/Resolver。
        if (TrySelectMechanicDutyAction(in frame, in hostState, in lastWindow, out decision))
            return true;

        // 机制避险主动离散位移预约器：支持保守策略门控、职业护栏、在途防重复锁与救命 Hard PONR 越权。
        if (_mobilitySlot.Value is not { RequiresFreeWeave: true, IsSurvivalMandatory: false }
            && TrySelectScheduledMobilityAction(in frame, in hostState, in lastWindow, out decision))
            return true;

        // 减伤有明确截止时间；激活中的 plan 留到下一帧继续推进。
        var mitigationDecision = SelectMitigation(packageFrame, hostState, lastWindow, rotation, callbackFrame, castGate,
            mitigation, damageForecast, dutyActions, hasSubmittedAction, epoch);
        if (mitigationDecision.Intent is not null)
        {
            decision = mitigationDecision;
            return true;
        }

        if (frameworkActionDecision is { } framework && lastWindow.PrePullOpenMs is not > 0)
        {
            var allowOgcd = ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, hostState);
            var raiseMode = FrameworkRaiseDecision.IsHealerPlayer(packageFrame.Player)
                ? RaiseSelectionMode.InstantOnly
                : RaiseSelectionMode.All;
            var deferNonUrgentUtility = planActive
                || (rotation is not null && HostActionDisruptionGuard.ShouldDeferNonUrgentUtility(in packageFrame, lastWindow));
            var selection = framework.Select(packageFrame, allowOgcd, out var holdFrame,
                hostState.HoldCasts || hostState.ForceCancelCast, hostState.KnockbackAtMs, hasSubmittedAction,
                suppressInterrupt: hostState.HoldInterrupt || rotation?.HasDeclaredSetting("auto-interrupt") == true,
                suppressCleanse: rotation?.HasDeclaredSetting("esuna") == true,
                urgentOnly: deferNonUrgentUtility,
                acrUsesSwiftcast: acrDeclaresSwiftcast,
                cleansePartyMask: hostState.CleansePartyMask,
                raiseMode: raiseMode,
                raidwideAtMs: hostState.RaidwideAtMs,
                tankBusterAtMs: hostState.TankBusterAtMs,
                suppressRaise: rotation?.HasDeclaredSetting("auto-raise") == true);
            if (selection is { } action && !castGate.Blocks(action.Intent.Kind, action.CastTimeMs, action.Intent.ActionKey, action.ActionId)
                && PrepareFrameworkAction(frame, action) is { Intent: not null } prepared)
            {
                decision = prepared;
                return true;
            }
            if (holdFrame)
            {
                decision = new(null, DecisionSource.FrameworkAction, null, true);
                return true;
            }
        }

        var stance = SelectTankStance(packageFrame, hostState, lastWindow, frameworkActionDecision);
        if (stance.Intent is not null)
        {
            decision = stance;
            return true;
        }

        if (dutyActions is { } duty && !lastWindow.ClosedForCycle && lastWindow.PrePullOpenMs is not > 0
            && duty.Select(packageFrame, !holdManualGcdLane && lastWindow.CanSubmitGcd,
                 ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, hostState), hostState.GcdRemainingMs, hasSubmittedAction,
                 castGate: castGate) is { } dutyAction)
        {
            decision = DutyDecision(dutyAction);
            return true;
        }

        decision = default;
        return false;
    }

    /// <summary>尝试选择治疗后置硬读条复活兜底。</summary>
    public bool TrySelectDeferredHardcastRaise(
        in CombatFrame frame,
        in CombatFrame packageFrame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        FrameworkActionDecision? frameworkActionDecision,
        bool acrDeclaresSwiftcast,
        CastSubmissionGate castGate,
        OutlookPreviewCoordinator outlook,
        out FrameDecision decision,
        bool suppressRaise = false)
    {
        decision = default;
        if (frameworkActionDecision is not { } framework
            || lastWindow.PrePullOpenMs is > 0
            || !FrameworkRaiseDecision.IsHealerPlayer(packageFrame.Player))
            return false;

        var allowOgcd = ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, hostState);
        var selection = framework.SelectDeferredHardcastRaise(
            packageFrame,
            allowOgcd,
            out var holdFrame,
            hostState.HoldCasts || hostState.ForceCancelCast,
            acrDeclaresSwiftcast,
            hostState.RaidwideAtMs,
            hostState.TankBusterAtMs,
            suppressRaise: suppressRaise);
        if (selection is { } action
            && !castGate.Blocks(action.Intent.Kind, action.CastTimeMs, action.Intent.ActionKey, action.ActionId)
            && PrepareFrameworkAction(frame, action) is { Intent: not null } prepared)
        {
            outlook.Revoke("HardcastRaise");
            decision = prepared;
            return true;
        }
        if (holdFrame)
        {
            outlook.Revoke("HardcastRaise");
            decision = new(null, DecisionSource.FrameworkAction, null, true);
            return true;
        }
        return false;
    }

    /// <summary>判断意图是否为治疗进攻动作（供后置硬读条复活让位判定复用）。</summary>
    public static bool IsHealerOffensiveIntent(IRotationCallbackHost? rotation, in CombatFrame frame,
        in ActionIntent intent, in ExecutionHostState hostState)
    {
        const uint SageEukrasiaId = 24290u;
        const long EukrasiaRaidwideProtectMs = 6_000L;

        if (intent.Kind == ActionKind.Potion)
            return true;

        if (rotation is not null && rotation.ActionCatalog.TryGetEntry(intent.ActionKey, out var entry))
        {
            if (entry.TargetCompatibility == ActionTargetCompatibility.Hostile)
                return true;
            if (entry.IsOffensiveAoe || entry.StartsBurst)
                return true;
            if (entry.CanonicalId == SageEukrasiaId)
            {
                return !FrameworkRaiseDecision.IsThreatImminent(
                    frame.Header.SampledAtMs,
                    hostState.RaidwideAtMs,
                    frame.WorldHints.NextRaidwideInMs,
                    EukrasiaRaidwideProtectMs);
            }
            if (entry.TargetCompatibility == ActionTargetCompatibility.Any)
                return TargetsHostileEntity(in frame, in intent);
            return false;
        }

        return TargetsHostileEntity(in frame, in intent);
    }

    private static bool TargetsHostileEntity(in CombatFrame frame, in ActionIntent intent)
    {
        if (intent.Target.Kind == ActionTargetKind.CurrentTarget)
            return FrameQuery.HasAttackableTarget(in frame);
        if (intent.Target.Kind == ActionTargetKind.ObjectId && intent.Target.Value != 0)
            return TargetSelection.TryFindEntity(frame, intent.Target.Value, out var entity) && entity.IsHostile == true;
        return false;
    }

    /// <summary>准备框架动作提交决策。</summary>
    public FrameDecision PrepareFrameworkAction(in CombatFrame frame, in FrameworkActionChoice action)
    {
        if (attempts.HasSubmittedAction(action.ActionId)
            || (action.Target ?? ActionTargetResolver.Resolve(frame, action.Intent.Target).Target) is not { } target)
            return default;
        return new(action.Intent, DecisionSource.FrameworkAction, null, false,
            FrozenAction: new(ContractErrorCode.None, action.ActionId, target) { ExpectedCastTimeMs = action.CastTimeMs });
    }

    /// <summary>构建副本特殊技能决策。</summary>
    public static FrameDecision DutyDecision(DutyActionChoice action, IncomingMitigation? damage = null) =>
        new(action.Intent, DecisionSource.DutyAction, null, false, damage,
            new(ContractErrorCode.None, action.ActionId, action.Target) { ExpectedCastTimeMs = action.CastTimeMs });

    private FrameDecision SelectMitigation(
        in CombatFrame frame,
        in ExecutionHostState hostState,
        in ExecutionWindow lastWindow,
        IRotationCallbackHost? rotation,
        ICombatFrame callbackFrame,
        CastSubmissionGate castGate,
        IncomingDamageMitigation? mitigation,
        IncomingDamageForecastTracker? damageForecast,
        DutyActionAutomation? dutyActions,
        Func<uint, bool> hasSubmittedAction,
        long epoch)
    {
        if (mitigation is null)
            return default;

        var ogcdOpen = ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, hostState);
        var allowDuty = !lastWindow.ClosedForCycle && lastWindow.PrePullOpenMs is not > 0
            && (lastWindow.CanSubmitGcd || ogcdOpen) && dutyActions?.IsMitigationEnabled(frame) == true;
        var allowRotation = frame.AutoMitigationEnabled && IncomingDamageMitigation.CanObserve(frame);
        var allowAoe = allowRotation && rotation?.SupportsMitigation == true && ogcdOpen;
        var allowTankBuster = allowRotation && rotation?.SupportsTankBusterMitigation == true && ogcdOpen;
        if (!allowAoe && !allowTankBuster && !allowDuty)
            return default;

        var (tankBuster, aoe, allyTankBuster) = mitigation.Find(frame, allowAoe || allowDuty, allowTankBuster || allowDuty,
            allowDuty || rotation?.IncludePartyTankBusterTargets == true,
            allowDuty ? IncomingDamageMitigation.PhantomLeadMs : IncomingDamageMitigation.LeadMs,
            hostState.RaidwideAtMs, hostState.TankBusterAtMs,
            allowTankBuster ? IncomingDamageMitigation.TankBusterLeadMs : (allowDuty ? IncomingDamageMitigation.PhantomLeadMs : IncomingDamageMitigation.LeadMs),
            hostState.TankBusterPlayersMask);
        var aoeFirst = aoe is { } party && (tankBuster is not { } personal || party.Request.ImpactAtMs < personal.Request.ImpactAtMs);
        return ResolveIncomingDamage(frame, hostState, lastWindow, rotation, callbackFrame, aoeFirst ? aoe : tankBuster,
                allowAoe, allowTankBuster, allowDuty, castGate, mitigation, damageForecast, dutyActions, hasSubmittedAction, epoch)
            ?? ResolveIncomingDamage(frame, hostState, lastWindow, rotation, callbackFrame, aoeFirst ? tankBuster : aoe,
                allowAoe, allowTankBuster, allowDuty, castGate, mitigation, damageForecast, dutyActions, hasSubmittedAction, epoch)
            ?? ResolveIncomingDamage(frame, hostState, lastWindow, rotation, callbackFrame, allyTankBuster,
                allowAoe, allowTankBuster, allowDuty, castGate, mitigation, damageForecast, dutyActions, hasSubmittedAction, epoch)
            ?? default;
    }

    private FrameDecision? ResolveIncomingDamage(
        in CombatFrame frame,
        in ExecutionHostState state,
        in ExecutionWindow lastWindow,
        IRotationCallbackHost? rotation,
        ICombatFrame callbackFrame,
        IncomingMitigation? candidate,
        bool allowAoe,
        bool allowTankBuster,
        bool allowDuty,
        CastSubmissionGate castGate,
        IncomingDamageMitigation mitigation,
        IncomingDamageForecastTracker? damageForecast,
        DutyActionAutomation? dutyActions,
        Func<uint, bool> hasSubmittedAction,
        long epoch)
    {
        if (candidate is not { } incoming)
            return null;
        var request = incoming.Request;
        var tankBuster = request.TargetObjectId != 0;
        var allowRotation = tankBuster
            ? allowTankBuster && (request.TargetObjectId == frame.Player.ObjectId || rotation?.IncludePartyTankBusterTargets == true)
            : allowAoe;
        var rotationLeadMs = tankBuster ? IncomingDamageMitigation.TankBusterLeadMs : IncomingDamageMitigation.LeadMs;
        if (allowRotation && rotation is not null && request.ImpactAtMs - frame.Header.SampledAtMs <= rotationLeadMs)
        {
            if (damageForecast is not null && (request.TargetObjectId == 0 || request.TargetObjectId == frame.Player.ObjectId)
                && damageForecast.Predict(in frame, request) is { } forecast)
                incoming = incoming with { Request = request with { Forecast = forecast } };
            if (ResolveMitigation(frame, rotation, callbackFrame, incoming,
                    tankBuster ? DecisionSource.TankBusterMitigation : DecisionSource.Mitigation,
                    castGate, mitigation, epoch) is { } decision)
                return decision;
        }
        if (allowDuty && dutyActions?.Select(frame, lastWindow.CanSubmitGcd,
                 ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, state), state.GcdRemainingMs, hasSubmittedAction, incoming.Request,
                 castGate) is { } action)
            return DutyDecision(action, incoming);
        return null;
    }

    private static FrameDecision? ResolveMitigation(
        in CombatFrame frame,
        IRotationCallbackHost rotation,
        ICombatFrame callbackFrame,
        IncomingMitigation incoming,
        DecisionSource source,
        CastSubmissionGate castGate,
        IncomingDamageMitigation mitigation,
        long epoch)
    {
        var request = incoming.Request;
        var tankBuster = source == DecisionSource.TankBusterMitigation;
        var selection = tankBuster
            ? rotation.ResolveTankBusterMitigation(callbackFrame, request, epoch)
            : rotation.ResolveMitigation(callbackFrame, request, epoch);
        if (selection is not { } action)
        {
            mitigation.LogSkip(frame.Header.SampledAtMs, "rotation_declined", request.EnemyActionId, request.TargetObjectId);
            return null;
        }

        if (!rotation.ActionCatalog.TryGetEntry(action.ActionKey, out var entry) || entry.Kind != ActionKind.Ogcd)
        {
            mitigation.LogSkip(frame.Header.SampledAtMs, "not_ogcd", request.EnemyActionId, request.TargetObjectId);
            return null;
        }
        var ready = entry.TargetCompatibility == ActionTargetCompatibility.Friendly && action.Target.Kind == ActionTargetKind.ObjectId
            ? FrameQuery.ActionReadyForExplicitTarget(frame, action.ActionKey)
            : FrameQuery.ActionReady(frame, action.ActionKey);
        if (!ready)
        {
            mitigation.LogSkip(frame.Header.SampledAtMs, "not_ready", request.EnemyActionId, request.TargetObjectId);
            return null;
        }
        var intent = new ActionIntent(action.ActionKey, ActionKind.Ogcd, ActionLane.Ogcd, action.Target,
            DeadlineMs: IncomingDamageMitigation.Deadline(request),
            Source: tankBuster ? "tank-buster-mitigation" : "mitigation");
        if (castGate.Blocks(callbackFrame, intent))
        {
            mitigation.LogSkip(frame.Header.SampledAtMs, "cast_gate", request.EnemyActionId, request.TargetObjectId);
            return null;
        }
        return new(intent, source, null, false, incoming, MitigationPreparation: action.IsPreparation);
    }

    private FrameDecision SelectTankStance(
        in CombatFrame frame,
        in ExecutionHostState state,
        in ExecutionWindow lastWindow,
        FrameworkActionDecision? frameworkActionDecision) =>
        ExecutionWindowGates.AllowsFrameworkOgcd(lastWindow, state, allowPrePull: true)
        && frameworkActionDecision?.SelectTankStance(frame) is { } action
            ? PrepareFrameworkAction(frame, action) : default;

    // End of UpperLayerArbitrator
}
