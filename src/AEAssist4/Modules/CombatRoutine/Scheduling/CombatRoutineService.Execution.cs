using System.Numerics;
using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine;

// CombatRoutineService 的动作执行分段：处理外部请求、命名命令、优先级请求，以及
// IActionExecutionHost / IManualActionExecutionHost 的冻结、实时校验与动作提交。
public sealed partial class CombatRoutineService : IExactActionExecutionHost
{
    private const string CustomHotkeyKeyPrefix = "host.custom-hotkey.";
    private const string HostUtilityKeyPrefix = "host.utility.";
    private const string MechanicActionKeyPrefix = "host.mechanic-action.";
    // 代码路径的动作意图统一包装成 forced 请求再进调度：策略由宿主封闭，作者不在回调返回值里覆盖。
    private const long CodePathRequestTtlMs = 3_000;
    private const int CodePathRequestPriority = 100;
    private LogKeyPeriodicGate _nativeActionDiagnosticGate;

    internal static bool IsCustomHotkeyKey(ActionCatalogKey key) =>
        key.Value is not null && key.Value.StartsWith(CustomHotkeyKeyPrefix, StringComparison.Ordinal);

    internal static bool TryParseHostUtilityActionId(ActionCatalogKey key, out uint actionId)
    {
        actionId = 0;
        if (key.Value is not { } value || !value.StartsWith(HostUtilityKeyPrefix, StringComparison.Ordinal))
            return false;
        return uint.TryParse(
            value.AsSpan(HostUtilityKeyPrefix.Length),
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out actionId) && actionId > 0;
    }

    internal static bool TryParseMechanicActionId(ActionCatalogKey key, out uint actionId)
    {
        actionId = 0;
        if (key.Value is not { } value || !value.StartsWith(MechanicActionKeyPrefix, StringComparison.Ordinal))
            return false;
        return uint.TryParse(
            value.AsSpan(MechanicActionKeyPrefix.Length),
            System.Globalization.NumberStyles.None,
            System.Globalization.CultureInfo.InvariantCulture,
            out actionId) && actionId > 0;
    }

    internal static ActionIntent CreateMechanicActionIntent(in MechanicActionScheduleRequest request, bool inCombat)
        => new(
            new($"{MechanicActionKeyPrefix}{request.ActionId}"),
            request.IsGcd ? Contracts.ActionKind.Gcd : Contracts.ActionKind.Ogcd,
            request.IsGcd ? ActionLane.Gcd : ActionLane.Ogcd,
            request.IsTargetArea ? ActionTarget.ForLocation(request.TargetLocation) : ActionTarget.Self,
            DeadlineMs: request.DeadlineMs,
            Source: string.IsNullOrWhiteSpace(request.Source) ? "mechanic-duty-action" : request.Source)
        {
            AllowIdleOgcd = !request.IsGcd,
            PrePull = !inCombat
        };

    internal static ActionIntent CreateSprintIntent(string source, bool inCombat, long? deadlineMs = null)
        => new(
            new($"{HostUtilityKeyPrefix}{SharedCombatFacts.SprintActionId}"),
            Contracts.ActionKind.Ogcd,
            ActionLane.Ogcd,
            ActionTarget.Self,
            DeadlineMs: deadlineMs,
            Source: string.IsNullOrWhiteSpace(source) ? "sprint-scheduled" : source)
        {
            AllowIdleOgcd = true,
            PrePull = !inCombat
        };

    private PendingQueuedGcd? _pendingQueuedGcd;
    private TrackedQueuedGcd? _trackedQueuedGcd;

    /// <summary>最近一次动作校验观测到的超距或视线阻挡反馈；敌对动作成功提交或目标变更后清零。</summary>
    public CombatRangeFeedback LatestRangeFeedback { get; private set; }

    /// <inheritdoc />
    AEAssist4.Movement.CombatPositioningRangeFeedback AEAssist4.Movement.ICombatPositioningRangeFeedbackSource.LatestRangeFeedback
    {
        get
        {
            var feedback = LatestRangeFeedback;
            return new AEAssist4.Movement.CombatPositioningRangeFeedback(
                feedback.TargetObjectId,
                feedback.IsOutOfRange,
                feedback.IsLineOfSightBlocked,
                feedback.AtMs);
        }
    }

    private readonly record struct PendingQueuedGcd(
        ActionQueueRead Queue,
        long GcdCycle,
        float LastGcdRemainingMs,
        ulong SessionId,
        uint TerritoryId,
        JobId? JobId);

    private readonly record struct TrackedQueuedGcd(
        AttemptId AttemptId,
        ActionQueueRead Queue,
        long GcdCycle,
        float LastGcdRemainingMs,
        ulong SessionId,
        uint TerritoryId,
        JobId? JobId);

    public ContractExecutionResult RequestSprint(string source = "ui-sprint") => RequestUtility(new(UtilityKind.Sprint, "sprint", source));

    public ContractExecutionResult RequestSprintScheduled(in SprintScheduleRequest request)
        => _execution.RequestSprintScheduled(in request);

    public bool CancelScheduledSprint(string? source = null)
        => _execution.CancelScheduledSprint(source);

    public SprintScheduleRequest? PendingScheduledSprint
        => _execution.PendingScheduledSprint;

    public bool TryExecutePausedSprintDirect(
        in SprintScheduleRequest request,
        bool actionsSuppressed,
        bool imminentSpecialBlocksAction)
    {
        // 直接调用时自成一次 Update；在 P5/P10/P11 管线内复用同一配额与直发选择。
        using var updateLease = FrameworkUpdateScope.Enter();
        if (!IsPaused && _rotation is not null)
            return false;
        if (actionsSuppressed || imminentSpecialBlocksAction)
            return false;

        var lastFrame = _execution.LastFrame;
        if (lastFrame.Encounter.IsPvp == true && _configuration.DisableInPvp)
            return false;
        if (_noCastingStatusId.HasValue
            || _execution.LastHostState.ActionsSuppressed
            || _execution.LastHostState.SuppressActions
            || _execution.LastHostState.ExternalNoCasting)
            return false;
        if (lastFrame.WorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic)
            return false;

        var nowMs = _inputs.Source.MonotonicTimeMs;
        if (nowMs < request.EarliestMs || nowMs > request.DeadlineMs)
            return false;
        // 暂停直发的明确选择逻辑：与同帧机关技比较硬截止（相同优先机关技；不同优先更早者），
        // 首次选择后本 Update 锁定，任何返回结果都不再发另一项，不依赖调用顺序。
        ResolveOtherPausedDirectCandidate(PausedDirectKind.Sprint, nowMs, out var otherKind, out var otherDeadlineMs);
        if (!FrameworkUpdateScope.SelectPausedDirect(PausedDirectKind.Sprint, request.DeadlineMs, otherKind, otherDeadlineMs))
            return false;

        var occupied = _api.Auras.IsPlayerOccupied();
        var isDead = _api.Client.IsDead;
        var betweenAreas = _api.Auras.IsBetweenAreas();
        var isCasting = _api.Actions.ReadCurrentCast() is not null || _api.Actions.CurrentCastingActionId() > 0;
        if (occupied || isDead || betweenAreas || isCasting)
            return false;
        if (_api.Actions.AnimationLock > 0f)
            return false;
        if (!_api.Actions.IsActionOffCooldown(SharedCombatFacts.SprintActionId)
            || _api.Actions.GetCooldownMs(SharedCombatFacts.SprintActionId) > 0f)
            return false;

        if (!request.IsInHardPonrWindow(nowMs) && SprintJobGuardrails.HasDisruptiveStatus(in lastFrame))
            return false;

        var playerId = lastFrame.Player.ObjectId != 0
            ? lastFrame.Player.ObjectId
            : (_api.Client.LocalPlayer?.EntityId ?? 0UL);
        if (playerId == 0)
            return false;

        if (!FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.CombatPausedDirect))
            return false;
        var result = _api.Actions.TryUseAction(
            SharedCombatFacts.SprintActionId,
            Framework.MemApi.NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(playerId));
        if (result.Succeeded)
            _execution.CancelScheduledSprint(null);
        return result.Succeeded;
    }

    public ContractExecutionResult RequestMechanicActionScheduled(in MechanicActionScheduleRequest request)
        => _execution.RequestMechanicActionScheduled(in request);

    public bool CancelScheduledMechanicAction(string? source = null)
        => _execution.CancelScheduledMechanicAction(source);

    public MechanicActionScheduleRequest? PendingScheduledMechanicAction
        => _execution.PendingScheduledMechanicAction;

    public bool TryExecutePausedMechanicActionDirect(
        in MechanicActionScheduleRequest request,
        bool actionsSuppressed,
        bool imminentSpecialBlocksAction)
    {
        // 直接调用时自成一次 Update；在 P5/P10/P11 管线内复用同一配额与直发选择。
        using var updateLease = FrameworkUpdateScope.Enter();
        if (!IsPaused && _rotation is not null)
            return false;
        if (request.ActionId == 0u || actionsSuppressed || imminentSpecialBlocksAction)
            return false;

        var lastFrame = _execution.LastFrame;
        if (lastFrame.Encounter.IsPvp == true && _configuration.DisableInPvp)
            return false;
        if (_noCastingStatusId.HasValue
            || _execution.LastHostState.ActionsSuppressed
            || _execution.LastHostState.SuppressActions
            || _execution.LastHostState.ExternalNoCasting)
            return false;
        if (lastFrame.WorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic)
            return false;

        var nowMs = _inputs.Source.MonotonicTimeMs;
        if (nowMs < request.EarliestMs || nowMs > request.DeadlineMs)
            return false;
        // 暂停直发的明确选择逻辑：与同帧必要疾跑比较硬截止（相同优先机关技；不同优先更早者），
        // 首次选择后本 Update 锁定，任何返回结果都不再发另一项，不依赖调用顺序。
        ResolveOtherPausedDirectCandidate(PausedDirectKind.Mechanic, nowMs, out var otherKind, out var otherDeadlineMs);
        if (!FrameworkUpdateScope.SelectPausedDirect(PausedDirectKind.Mechanic, request.DeadlineMs, otherKind, otherDeadlineMs))
            return false;

        var occupied = _api.Auras.IsPlayerOccupied();
        var isDead = _api.Client.IsDead;
        var betweenAreas = _api.Auras.IsBetweenAreas();
        var isCasting = _api.Actions.ReadCurrentCast() is not null || _api.Actions.CurrentCastingActionId() > 0;
        if (occupied || isDead || betweenAreas || isCasting)
            return false;
        if (_api.Actions.AnimationLock > 0f)
            return false;

        var gcdRemMs = _api.Actions.GetRemainingGCDMs();
        if (!request.IsInHardPonrWindow(nowMs, gcdRemMs) && SprintJobGuardrails.HasDisruptiveStatus(in lastFrame))
            return false;

        var playerId = lastFrame.Player.ObjectId != 0
            ? lastFrame.Player.ObjectId
            : (_api.Client.LocalPlayer?.EntityId ?? 0UL);
        var targetId = request.TargetObjectId != 0UL ? request.TargetObjectId : playerId;
        if (!request.IsTargetArea && targetId == 0UL)
            return false;

        var isReady = _api.Actions.CurrentCharges(request.ActionId) > 0u
            || (_api.Actions.IsActionOffCooldown(request.ActionId) && _api.Actions.GetCooldownMs(request.ActionId) <= 0f)
            || (request.IsGcd && !request.IsTargetArea && _api.Actions.CanQueueGcd(request.ActionId, _api.Actions.GetCooldownMs(request.ActionId), targetId));
        if (!isReady)
            return false;

        var resolvedTarget = request.IsTargetArea
            ? ResolvedActionTarget.ForLocation(request.TargetLocation)
            : ResolvedActionTarget.ForObjectId(targetId);

        if (!FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.CombatPausedDirect))
            return false;
        var result = _api.Actions.TryUseAction(
            request.ActionId,
            Framework.MemApi.NativeActionKind.Action,
            resolvedTarget);
        if (result.Succeeded)
            _execution.CancelScheduledMechanicAction(null);
        return result.Succeeded;
    }

    // 暂停/无 ACR 时，找出同一 Update 中另一类已授权且仍在窗口内的直发候选，供明确比较硬截止。
    private void ResolveOtherPausedDirectCandidate(
        PausedDirectKind self,
        long nowMs,
        out PausedDirectKind otherKind,
        out long otherDeadlineMs)
    {
        otherKind = PausedDirectKind.None;
        otherDeadlineMs = 0L;
        if (self == PausedDirectKind.Sprint)
        {
            if (_collaboration.Actuation?.PendingDutyActionRequest is { } mechanic
                && nowMs >= mechanic.EarliestMs && nowMs <= mechanic.DeadlineMs)
            {
                otherKind = PausedDirectKind.Mechanic;
                otherDeadlineMs = mechanic.DeadlineMs;
                return;
            }

            if (_execution.PendingScheduledMechanicAction is { } scheduledMechanic
                && nowMs >= scheduledMechanic.EarliestMs && nowMs <= scheduledMechanic.DeadlineMs)
            {
                otherKind = PausedDirectKind.Mechanic;
                otherDeadlineMs = scheduledMechanic.DeadlineMs;
            }
            return;
        }

        if (self == PausedDirectKind.Mechanic
            && _execution.PendingScheduledSprint is { } sprint
            && nowMs >= sprint.EarliestMs && nowMs <= sprint.DeadlineMs)
        {
            otherKind = PausedDirectKind.Sprint;
            otherDeadlineMs = sprint.DeadlineMs;
        }
    }

    public bool InvokeNamedCommand(string name, string? invokerKey = null)
        => InvokeNamedCommand(name, invokerKey, null);

    public bool InvokeNamedCommand(string name, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
    {
        if (_rotation is null || string.IsNullOrWhiteSpace(name))
            return false;

        if (string.Equals(name, FrameworkHostCommands.Sprint, StringComparison.Ordinal))
            return InvokeHostSprintCommand(invokerKey ?? FrameworkHostCommands.Sprint);

        if (string.Equals(name, FrameworkHostCommands.Potion, StringComparison.Ordinal))
            return InvokeHostPotionCommand(invokerKey ?? FrameworkHostCommands.Potion);

        if (string.Equals(name, FrameworkHostCommands.FaceAway, StringComparison.Ordinal))
            return InvokeHostFaceAwayCommand(arguments);

        try
        {
            var frame = _activeTimelineFrame ?? _execution.LastFrame;
            var result = _execution.InvokeNamedCommand(name, frame, _rotation.Rotation, arguments);
            if (result.Outcome == NamedCommandOutcome.SuppressBurst)
            {
                if (frame.Header.RuntimeSessionId == 0 || result.BurstSuppressionMs <= 0)
                    return false;
                _burstSuppressedUntilMs = Math.Max(_burstSuppressedUntilMs, checked(frame.Header.SampledAtMs + result.BurstSuppressionMs));
                _activity.Record(
                    CombatActivitySource.Host,
                    CombatActivityTone.Info,
                    CombatActivityKind.HostTimelineHoldBurst,
                    detail: null,
                    frame.Header.SampledAtMs,
                    countdownUntilMs: _burstSuppressedUntilMs);
                CoreLogger.Info($"ACR state: burst suppressed for {result.BurstSuppressionMs}ms");
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "sched.burst.suppress",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("command", name),
                        CombatLog.Field("durationMs", result.BurstSuppressionMs));
                }
                return true;
            }
            if (result.Outcome != NamedCommandOutcome.Execute)
            {
                if (result.Outcome == NamedCommandOutcome.Rejected)
                    CoreLogger.Info($"Named command rejected: {name}");
                // Completed（含"故意什么都不做"，如只打日志）与 RequestPlan 都算派发成功，只有 Rejected 不算。
                return result.Outcome != NamedCommandOutcome.Rejected;
            }

            var sourceKey = invokerKey ?? name;
            var sourceKind = _inTimelineDispatch ? InvocationKind.Timeline : InvocationKind.NamedCommand;
            return SubmitPriorityRequest(
                CodePathRequest(sourceKey, result.Intent),
                sourceKind,
                sourceKey,
                result.Intent.AllowIdleOgcd,
                result.Intent.PrePull).Outcome == PriorityRequestSubmitOutcome.Accepted;
        }
        catch (Exception exception)
        {
            CoreLogger.Warning($"Named command failed: {exception.GetType().Name}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Req,
                    "req.cmd.fault",
                    nameof(CombatRoutineService),
                    exception.Message,
                    CombatLog.Field("command", name),
                    CombatLog.Field("invoker", invokerKey),
                    CombatLog.Field("exception", exception.GetType().Name));
            }
            return false;
        }
    }

    private bool InvokeHostSprintCommand(string source)
    {
        if (!_api.Actions.IsActionOffCooldown(SharedCombatFacts.SprintActionId)
            || _api.Actions.GetCooldownMs(SharedCombatFacts.SprintActionId) > 0f)
        {
            return false;
        }

        return RequestSprint(source).Succeeded;
    }

    private bool InvokeHostFaceAwayCommand(IReadOnlyDictionary<string, TimelineValue>? arguments)
    {
        if (!FrameworkHostCommands.TryResolveFaceAwayDuration(arguments, out var durationMs))
            return false;
        return ArmFaceAway(durationMs);
    }

    bool IFaceAwayControl.FaceAway(long durationMs) => ArmFaceAway(durationMs);

    void IFaceAwayControl.StopFaceAway() => FaceAwayController.Stop();

    bool IFaceAwayControl.IsFaceAwayActive => FaceAwayController.IsActive;

    private bool ArmFaceAway(long durationMs)
    {
        if (durationMs < 0 || _rotation is null)
            return false;
        if (durationMs == 0)
        {
            FaceAwayController.Stop();
            return true;
        }
        var frame = _activeTimelineFrame ?? _execution.LastFrame;
        var nowMs = _activeTimelineFrame?.Header.SampledAtMs ?? _inputs.Source.MonotonicTimeMs;
        return FaceAwayController.Arm(nowMs, durationMs, frame.CurrentTarget.ObjectId);
    }

    private bool InvokeHostPotionCommand(string source)
    {
        if (_rotation is null || !IsBurstEnabled)
            return false;

        var frame = _activeTimelineFrame ?? _execution.LastFrame;
        if (frame.Player.ObjectId == 0)
            return false;

        var itemId = _api.Actions.ResolveUsableItemId(ResolveHostPotionItemId(in frame));
        if (itemId == 0)
            return false;

        var item = _api.Actions.ReadItemState(itemId);
        if (!item.Owned || item.RecastRemainingMs > 0f)
            return false;

        var inCombat = frame.Encounter.InCombat == true;
        var intent = new ActionIntent(
            new ActionCatalogKey(FrameworkHostCommands.Potion),
            Contracts.ActionKind.Potion,
            ActionLane.Ogcd,
            ActionTarget.Self,
            Source: source)
        {
            AllowIdleOgcd = true,
            PrePull = !inCombat,
        };
        var frozen = new FrozenSubmission(
            ContractErrorCode.None,
            itemId,
            ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));
        var template = CodePathRequest(source, intent);
        var sourceKind = _inTimelineDispatch ? InvocationKind.Timeline : InvocationKind.NamedCommand;
        var effectiveFrame = frame with
        {
            BurstDisabled = BurstDisabledAt(frame.Header.SampledAtMs),
            AoeDisabled = AoeDisabledAt(),
        };
        return _execution.SubmitHostAction(
            template,
            _rotation.SessionKey,
            _execution.Epoch,
            new(_rotation.Identity, sourceKind, source),
            effectiveFrame,
            _rotation.Rotation,
            intent,
            frozen,
            allowExplicitBurst: IsBurstEnabled).Outcome == PriorityRequestSubmitOutcome.Accepted;
    }

    private uint ResolveHostPotionItemId(in CombatFrame frame)
    {
        var job = frame.Player.JobId ?? _api.Client.CurrentJob;
        if (_potions.ResolveForJob(job) is > 0 and var configuredId)
            return configuredId;

        if (_rotation?.Rotation.ActionCatalog.Entries is { } entries)
        {
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.Kind != Contracts.ActionKind.Potion)
                    continue;
                if (FrameQuery.Action(frame, entry.Key)?.ResolvedId is > 0 and var frameId)
                    return frameId;
                if (entry.CanonicalId > 0)
                    return entry.CanonicalId;
            }
        }

        return 0u;
    }

    // 包装为 Forced 请求（含宿主默认 TTL 与打断 plan 策略）；internal 供单测直接验证策略。
    internal static PriorityRequestTemplate CodePathRequest(string sourceKey, ActionIntent intent) => new(
        SourceKey: sourceKey,
        ActionKey: intent.ActionKey,
        Lane: intent.Lane,
        PriorityClass: PriorityClass.Forced,
        Priority: CodePathRequestPriority,
        Target: intent.Target,
        Weave: intent.Weave,
        TtlMs: CodePathRequestTtlMs,
        DeadlineMs: intent.DeadlineMs,
        ReplacementKey: sourceKey,
        InterruptionPolicy: PriorityInterruptionPolicy.InterruptPlan,
        ConfirmPolicy: intent.ConfirmPolicy);

    public PriorityRequestResult SubmitPriorityRequest(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey)
        => SubmitPriorityRequest(template, sourceKind, sourceKey, allowIdleOgcd: false);

    public PriorityRequestResult SubmitCustomHotkeyAction(CustomHotkeyDefinition hotkey)
    {
        if (_rotation is null || hotkey is null || hotkey.ActionId == 0)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);

        var frame = _activeTimelineFrame ?? _execution.LastFrame;
        if (frame.Header.RuntimeSessionId == 0 || frame.Player.ObjectId == 0)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);

        // 自定义热键以游戏真实硬目标为准，避免友方硬目标模式下误把后台虚拟敌对目标当作当前目标。
        var hotkeyFrame = _realCurrentTargetId is { } realTargetId
            ? frame with
            {
                CurrentTarget = new CurrentTargetSnapshot(realTargetId),
                Player = frame.Player with { CurrentTargetObjectId = realTargetId }
            }
            : frame;

        var actualId = _api.Actions.CheckActionChange(hotkey.ActionId);
        if (actualId == 0)
            actualId = hotkey.ActionId;

        var actionInfo = ResolveCustomActionTargetInfo(in hotkeyFrame, actualId);
        var resolution = CustomHotkeyTargetResolver.Resolve(
            in hotkeyFrame,
            hotkey,
            actionInfo,
            _api.Targets?.FocusTargetObjectId,
            _api.Targets?.MouseOverTargetObjectId);
        if (!resolution.Succeeded || resolution.Target is not { } frozenTarget)
            return new(PriorityRequestSubmitOutcome.Rejected, null, PriorityRequestReason.InvalidTarget);

        var isGcd = actionInfo?.IsGcd
            ?? (_api.Actions.RecastGroup(actualId) == MemApiAction.GcdCooldownGroup - 1 || FrameworkRaiseDecision.RaiseActionIds.Contains(actualId));
        var actionKey = new ActionCatalogKey($"{CustomHotkeyKeyPrefix}{actualId}");
        var actionKind = isGcd ? Contracts.ActionKind.Gcd : Contracts.ActionKind.Ogcd;
        var lane = isGcd ? ActionLane.Gcd : ActionLane.Ogcd;
        var intentTarget = frozenTarget.Kind == ResolvedActionTargetKind.Location
            ? ActionTarget.ForLocation(frozenTarget.Location)
            : ActionTarget.ForObjectId(frozenTarget.ObjectId);
        var intent = new ActionIntent(actionKey, actionKind, lane, intentTarget, Source: hotkey.Key)
        {
            AllowIdleOgcd = !isGcd,
        };
        var frozen = new FrozenSubmission(ContractErrorCode.None, actualId, frozenTarget)
        {
            ExpectedCastTimeMs = _api.Actions.GetCastTimeMs(actualId),
        };
        var requiresDeadTarget = actionInfo?.CanTargetDead == true || FrameworkRaiseDecision.RaiseActionIds.Contains(actualId);
        var isFriendlyTarget = actionInfo is { CanTargetHostile: false } info && (info.CanTargetParty || info.CanTargetAlly);
        var template = CodePathRequest(hotkey.Key, intent);
        return _execution.SubmitCustomHotkeyAction(
            template,
            _rotation.SessionKey,
            _execution.Epoch,
            new(_rotation.Identity, InvocationKind.Hotkey, hotkey.Key),
            frame,
            _rotation.Rotation,
            intent,
            frozen,
            requiresDeadTarget,
            isFriendlyTarget);
    }

    private ActionTargetInfo? ResolveCustomActionTargetInfo(in CombatFrame frame, uint actualId)
        => _api.Data?.GetActionTargetInfo(actualId) ?? FallbackActionTargetInfo(in frame, actualId);

    private ActionTargetInfo? FallbackActionTargetInfo(in CombatFrame frame, uint actualId)
    {
        if (frame.Player.JobId is { } job && JobCatalog.For(job) is { } definition)
        {
            var actions = definition.World.Actions;
            for (var i = 0; i < actions.Count; i++)
            {
                var spec = actions[i];
                if (spec.ActionId != actualId && spec.CanonicalId != actualId)
                    continue;

                var requiresDead = spec.RequiresDeadPartyMember || spec.RequiresDeadPlayer || FrameworkRaiseDecision.RaiseActionIds.Contains(actualId);
                var friendlyOnly = requiresDead || spec.DispelsTargetStatus;
                return new ActionTargetInfo(
                    IsGcd: spec.Kind == SimulatedActionKind.Gcd,
                    TargetArea: false,
                    CanTargetSelf: spec.RangeYalms == 0 || spec.DispelsTargetStatus,
                    CanTargetHostile: spec.RangeYalms > 0 && !friendlyOnly,
                    CanTargetParty: friendlyOnly,
                    CanTargetAlly: friendlyOnly,
                    CanTargetDead: requiresDead);
            }
        }

        if (FrameworkRaiseDecision.RaiseActionIds.Contains(actualId))
        {
            return new ActionTargetInfo(
                IsGcd: true,
                TargetArea: false,
                CanTargetSelf: false,
                CanTargetHostile: false,
                CanTargetParty: true,
                CanTargetAlly: true,
                CanTargetDead: true);
        }

        return null;
    }

    // 命令转成强制请求时保留显式的空闲许可与预拉标记；普通模板仍须等待插槽，不改变公开契约。
    private PriorityRequestResult SubmitPriorityRequest(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, bool allowIdleOgcd, bool prePull = false)
    {
        if (_rotation is null) return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);
        var frame = _activeTimelineFrame ?? _execution.LastFrame;
        var allowExplicitBurst = template.PriorityClass == PriorityClass.Forced && IsBurstEnabled;
        frame = frame with
        {
            BurstDisabled = BurstDisabledAt(frame.Header.SampledAtMs),
            AoeDisabled = AoeDisabledAt(),
        };
        return _execution.SubmitPriorityRequest(
            template,
            _rotation.SessionKey,
            _execution.Epoch,
            new(_rotation.Identity, sourceKind, sourceKey),
            frame,
            this,
            _rotation.Rotation,
            allowIdleOgcd,
            prePull,
            allowExplicitBurst);
    }

    // 宿主通用动作请求；药水由 ACR catalog 声明 CanonicalId=0 并按用户配置解析。
    private ContractExecutionResult RequestUtility(UtilityRequest request)
    {
        var id = request.Kind switch
        {
            UtilityKind.Sprint => SharedCombatFacts.SprintActionId,
            _ => 0u
        };
        if (id == 0)
            return ContractExecutionResult.Error(ContractErrorCode.CapabilityDenied);

        var inCombat = _execution.LastFrame.Encounter.InCombat == true;
        var intent = id == SharedCombatFacts.SprintActionId
            ? CreateSprintIntent(request.Source, inCombat)
            : new ActionIntent(
                new($"{HostUtilityKeyPrefix}{id}"),
                Contracts.ActionKind.Ogcd,
                ActionLane.Ogcd,
                ActionTarget.Self,
                Source: request.Source)
            {
                AllowIdleOgcd = true,
                PrePull = !inCombat
            };
        return _execution.RequestUtility(intent);
    }

    FrozenSubmission IActionExecutionHost.Freeze(ActionIntent intent, CombatFrame frame)
    {
        if (LatestRangeFeedback.TargetObjectId != 0
            && frame.CurrentTarget.ObjectId != LatestRangeFeedback.TargetObjectId)
        {
            LatestRangeFeedback = CombatRangeFeedback.None;
        }

        if (FrameworkActionDecision.OwnsKey(intent.ActionKey) || DutyActionAutomation.OwnsKey(intent.ActionKey))
            return new(ContractErrorCode.CapabilityDenied, 0, null);

        if (TryParseHostUtilityActionId(intent.ActionKey, out var utilityActionId))
        {
            if (frame.Player.ObjectId == 0)
                return new(ContractErrorCode.TargetUnavailable, utilityActionId, null);
            return new(
                ContractErrorCode.None,
                utilityActionId,
                ResolvedActionTarget.ForObjectId(frame.Player.ObjectId));
        }

        var query = FrameQuery.Action(frame, intent.ActionKey);
        var actual = query is { ResolvedId: { } resolved } ? resolved : 0u;
        if (actual == 0)
        {
            // 区分"解析不出 id"与 ValidateLive 的"此刻不可用"。
            if (_resolveMissGate.ShouldLog(intent.ActionKey.Value, frame.Header.SampledAtMs, 2_000, out var missedSuppressed))
            {
                CoreLogger.Warning($"ACR action resolve miss: key={intent.ActionKey.Value} source={intent.Source} declared={query is not null} resolvedId={query?.ResolvedId} suppressed={missedSuppressed}");
                if (CombatLog.IsActive)
                {
                    CombatLog.Warning(
                        CombatLogCategory.Sched,
                        "sched.exec.resolve_miss",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("action", intent.ActionKey.Value),
                        CombatLog.Field("source", intent.Source),
                        CombatLog.Field("declared", query is not null),
                        CombatLog.Field("suppressed", missedSuppressed));
                }
            }
            return new(ContractErrorCode.ActionUnavailable, 0, null);
        }
        // 目录声明优先于作者意图（如声明 Self 的动作强制锁给自己）。
        var declared = ActionTargetResolver.DeclaredTarget(query, intent.Target);
        if (declared.Kind != intent.Target.Kind
            && _declaredTargetGate.ShouldLog((int)declared.Kind, frame.Header.SampledAtMs, 2_000, out var declaredSuppressed))
        {
            CoreLogger.Warning($"ACR target overridden by catalog: action={intent.ActionKey.Value} source={intent.Source} intentTarget={intent.Target.Kind} declaredTarget={declared.Kind} suppressed={declaredSuppressed}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Target,
                    "target.override",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("action", intent.ActionKey.Value),
                    CombatLog.Field("source", intent.Source),
                    CombatLog.Field("intentTarget", intent.Target.Kind.ToString()),
                    CombatLog.Field("declaredTarget", declared.Kind.ToString()),
                    CombatLog.Field("suppressed", declaredSuppressed));
            }
        }
        var target = ActionTargetResolver.Resolve(frame, declared,
            query?.TargetCompatibility == ActionTargetCompatibility.DeadPartyMember);
        if (!target.Succeeded)
        {
            // 用 (int)Kind 避免每帧枚举 ToString 装箱。
            if (_targetResolveGate.ShouldLog((int)intent.Target.Kind, frame.Header.SampledAtMs, 2_000, out var targetSuppressed))
            {
                CoreLogger.Warning($"ACR target resolve failed: code={target.ErrorCode} spec={intent.Target.Kind} action={intent.ActionKey.Value} source={intent.Source} suppressed={targetSuppressed}");
                if (CombatLog.IsActive)
                {
                    CombatLog.Warning(
                        CombatLogCategory.Target,
                        "target.resolve_fail",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("code", target.ErrorCode.ToString()),
                        CombatLog.Field("spec", intent.Target.Kind.ToString()),
                        CombatLog.Field("action", intent.ActionKey.Value),
                        CombatLog.Field("source", intent.Source),
                        CombatLog.Field("suppressed", targetSuppressed));
                }
            }
            return new(target.ErrorCode, actual, null);
        }

        // 目标准入否决：仅拒绝当前目标，不重解析为其他目标。与模拟器共用 HostileTargetAdmission。
        var admission = HostileTargetAdmission.Check(query, frame, target.Target, intent.DungeonTrash);
        if (admission != TargetAdmission.Admitted)
        {
            _targetAdmissionLog.Reject(frame.Header.SampledAtMs, intent, target.Target.GetValueOrDefault().ObjectId,
                admission, TargetSelection.PhaseOf(frame));
            _targetSelectionDiagnostics = _targetSelectionDiagnostics.RejectedAs(admission);
            return new(ContractErrorCode.TargetUnavailable, actual, null);
        }

        return new(ContractErrorCode.None, actual, target.Target)
        {
            // 读条动作的确认事件要等读条结束才来，截止时间必须加上它的读条时长，
            // 否则长读条（复活、LB 等）会在读条中途被误判超时。
            ExpectedCastTimeMs = _api.Actions.GetCastTimeMs(actual)
        };
    }

    // 目标型 GCD 可以通过游戏队列出手；地面动作直接使用坐标，没有原生排队路径。
    private bool IsActionPlayable(ActionIntent intent, uint actual, ResolvedActionTarget target, bool checkExplicitTarget,
        bool ignoreActionQueued = false)
        => _api.Actions.IsUnlocked(actual) && _api.Actions.IsLevelEnough(actual)
            && ((checkExplicitTarget ? _api.Actions.IsReadyOnTarget(actual, target.ObjectId) : _api.Actions.IsReady(actual))
                || (intent.Kind == Contracts.ActionKind.Gcd && target.Kind == ResolvedActionTargetKind.ObjectId
                    && _api.Actions.CanQueueGcd(actual, _api.Actions.GetCooldownMs(actual), target.ObjectId, ignoreActionQueued)));

    ContractErrorCode IManualActionExecutionHost.ValidateManualAction(ActionIntent intent, uint actual, ResolvedActionTarget target)
        => ValidateManualActionCore(intent, actual, target, allowOverwriteQueuedGcd: false);

    ContractErrorCode IManualActionExecutionHost.ValidateManualAction(ActionIntent intent, uint actual, ResolvedActionTarget target, bool allowOverwriteQueuedGcd)
        => ValidateManualActionCore(intent, actual, target, allowOverwriteQueuedGcd);

    private ContractErrorCode ValidateManualActionCore(ActionIntent intent, uint actual, ResolvedActionTarget target, bool allowOverwriteQueuedGcd)
    {
        if (!_inputs.Source.TryReadLiveEntity(target.ObjectId, out var live) || live.IsTargetable != true
            || live.DataId != target.FrozenDataId)
            return ContractErrorCode.TargetUnavailable;
        if (!allowOverwriteQueuedGcd && _api.Actions.ReadActionQueue() is { ActionId: > 0 })
            return ContractErrorCode.WindowUnavailable;
        if (!IsActionPlayable(intent, actual, target, checkExplicitTarget: true, ignoreActionQueued: allowOverwriteQueuedGcd))
            return ContractErrorCode.ActionUnavailable;
        var rangeCheck = _api.Actions.CheckActionRange(actual, target);
        if (rangeCheck != Framework.MemApi.ActionRangeCheck.Ok)
        {
            return rangeCheck switch
            {
                Framework.MemApi.ActionRangeCheck.OutOfRange => ContractErrorCode.OutOfRange,
                Framework.MemApi.ActionRangeCheck.LineOfSightBlocked => ContractErrorCode.LineOfSightBlocked,
                _ => ContractErrorCode.TargetUnavailable
            };
        }

        if (IsMovementActionHeldByWorldHints(_execution.LastFrame, actual))
        {
            if (CombatLog.IsActive)
            {
                CombatLog.Info(
                    CombatLogCategory.Sched,
                    "sched.hold_movement.blocked",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("source", "manual"),
                    CombatLog.Field("actionId", actual),
                    CombatLog.Field("targetId", target.ObjectId));
            }
            return ContractErrorCode.CapabilityDenied;
        }

        return ContractErrorCode.None;
    }

    ContractErrorCode IActionExecutionHost.ValidateCustomHotkeyCandidate(PendingPriorityRequest candidate)
        => candidate.Frozen.Target is { } target
            ? ValidateActionLive(candidate.Intent, candidate.Frozen.ActualId, target, candidate, recordDiagnostics: false)
            : ContractErrorCode.InvalidTarget;

    ContractErrorCode IActionExecutionHost.ValidateLive(ActionIntent intent, uint actual, ResolvedActionTarget target)
        => ValidateActionLive(intent, actual, target, customHotkeyCandidate: null, recordDiagnostics: true);

    // 候选正式解析前的纯只读射程/视线预览：只查询原生范围检查，不写拒绝记忆、射程反馈、探针或计数。
    CandidateRangePreview IActionExecutionHost.PreviewCandidateRange(uint actualId, ResolvedActionTarget target)
    {
        if (actualId == 0 || (target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId == 0))
            return CandidateRangePreview.Unknown;
        return _api.Actions.CheckActionRange(actualId, target) switch
        {
            Framework.MemApi.ActionRangeCheck.Ok => CandidateRangePreview.InRange,
            Framework.MemApi.ActionRangeCheck.OutOfRange => CandidateRangePreview.OutOfRange,
            Framework.MemApi.ActionRangeCheck.LineOfSightBlocked => CandidateRangePreview.LineOfSightBlocked,
            _ => CandidateRangePreview.Unknown,
        };
    }

    // 整批候选环境预检耗尽后的只读接敌需求：仅发布当前目标的射程/视线反馈供走位消费，不伪造请求或 attempt。
    void IActionExecutionHost.PublishCandidateEngageNeed(ulong targetObjectId, CandidateEngageNeedKind kind, long atMs)
    {
        if (targetObjectId == 0 || kind == CandidateEngageNeedKind.None)
            return;
        LatestRangeFeedback = new CombatRangeFeedback(
            targetObjectId,
            IsOutOfRange: kind == CandidateEngageNeedKind.OutOfRange,
            IsLineOfSightBlocked: kind == CandidateEngageNeedKind.LineOfSightBlocked,
            atMs);
    }

    private ContractErrorCode ValidateActionLive(
        ActionIntent intent,
        uint actual,
        ResolvedActionTarget target,
        PendingPriorityRequest? customHotkeyCandidate,
        bool recordDiagnostics)
    {
        var isCustomHotkey = customHotkeyCandidate is not null || IsCustomHotkeyKey(intent.ActionKey);
        var frame = _execution.LastFrame;
        if (_configuration.CombatRoutine.LivingDeadGuard
            && !isCustomHotkey
            && target.Kind == ResolvedActionTargetKind.ObjectId
            && LivingDeadGuard.ShouldBlockDirectHeal(in frame, actual, target.ObjectId))
        {
            if (recordDiagnostics)
                _inputs.Probe.ObserveBlocked(ContractErrorCode.LivingDeadProtected, intent, actual, target, frame,
                    Framework.MemApi.ActionRangeCheck.Ok, ProbeRotationSettings);
            return ContractErrorCode.LivingDeadProtected;
        }
        if (DutyActionAutomation.OwnsKey(intent.ActionKey))
            return _dutyActions.Validate(_execution.LastFrame, intent.ActionKey, actual, target, _inputs.Source);
        if (FrameworkActionDecision.IsRaise(intent.ActionKey) && OccultCrescentCatalog.RaiseActionIds.Contains(actual))
            return _dutyActions.ValidateOccultRaise(_execution.LastFrame, actual, target, _inputs.Source);
        if (TryParseHostUtilityActionId(intent.ActionKey, out var utilityActionId))
        {
            if (utilityActionId != actual)
                return ContractErrorCode.ActionUnavailable;
            if (target.Kind != ResolvedActionTargetKind.ObjectId || target.ObjectId == 0)
                return ContractErrorCode.InvalidTarget;
            if (!_api.Actions.IsActionOffCooldown(actual) || _api.Actions.GetCooldownMs(actual) > 0f)
                return ContractErrorCode.ActionUnavailable;
            return ContractErrorCode.None;
        }
        if (TryParseMechanicActionId(intent.ActionKey, out var mechanicActionId))
        {
            if (mechanicActionId != actual)
                return ContractErrorCode.ActionUnavailable;
            if (target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId == 0)
                return ContractErrorCode.InvalidTarget;
            var lastFrame = _execution.LastFrame;
            if (lastFrame.WorldHints.ImminentSpecialMode == WorldSpecialMode.Pyretic
                || _execution.LastHostState.ActionsSuppressed
                || _execution.LastHostState.SuppressActions)
            {
                return ContractErrorCode.ActionUnavailable;
            }
            if (MovementActionCatalog.TryGet(actual, out _)
                && !IsMovementActionSafeByWorldHints(in lastFrame, actual, target, liveTarget: null, out _, isMechanicAction: true))
            {
                return ContractErrorCode.ActionUnavailable;
            }
            var ready = _api.Actions.CurrentCharges(actual) > 0u
                || (_api.Actions.IsActionOffCooldown(actual) && _api.Actions.GetCooldownMs(actual) <= 0f)
                || (intent.Kind == Contracts.ActionKind.Gcd
                    && target.Kind == ResolvedActionTargetKind.ObjectId
                    && _api.Actions.CanQueueGcd(actual, _api.Actions.GetCooldownMs(actual), target.ObjectId));
            return ready ? ContractErrorCode.None : ContractErrorCode.ActionUnavailable;
        }
        if (_rotation is null && !FrameworkActionDecision.OwnsKey(intent.ActionKey))
            return ContractErrorCode.StaleSession;
        if (FrameworkActionDecision.IsTankStance(intent.ActionKey) && _api.Actions.CheckActionChange(actual) != actual)
            return ContractErrorCode.ActionUnavailable;
        if (intent.Kind is (Contracts.ActionKind.Gcd or Contracts.ActionKind.Ogcd)
            && _rotation?.Rotation.ActionCatalog is { } catalog
            && catalog.TryGetEntry(intent.ActionKey, out var catalogEntry)
            && (catalogEntry.AoeReplacementId != 0 || catalogEntry.AreaDamageReplacementId != 0)
            && !catalogEntry.HasAreaDamageAt(actual)
            && catalogEntry.HasAreaDamageAt(_api.Actions.CheckActionChange(actual)))
            return ContractErrorCode.ActionUnavailable;
        // 窗口已由 CombatScheduler.Submit 判定，此处不重复检查以避免覆盖 plan 第三插物理上限。
        // 道具/药水直接检查背包持有与复唱；缺任一立即失败并由 plan 按跳过处理。
        if (intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion)
        {
            var item = _api.Actions.ReadItemState(actual);
            if (item.Owned && item.RecastRemainingMs <= 0)
                return ContractErrorCode.None;
            // ItemUnavailable 一个码盖住了"背包里没有"和"正在复唱"两件事，处理方式却完全不同
            // （前者要换物品，后者只要等）。日志里必须分得开。
            if (recordDiagnostics && _itemNotUsableGate.ShouldLog((int)actual, _execution.LastFrame.Header.SampledAtMs, 2_000, out var itemSuppressed))
            {
                CoreLogger.Warning($"ACR item not usable: id={actual} owned={item.Owned} recastMs={item.RecastRemainingMs:F0} action={intent.ActionKey.Value} suppressed={itemSuppressed}");
                if (CombatLog.IsActive)
                {
                    CombatLog.Warning(
                        CombatLogCategory.Sched,
                        "sched.exec.not_usable",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("kind", "item"),
                        CombatLog.Field("actionId", actual),
                        CombatLog.Field("action", intent.ActionKey.Value),
                        CombatLog.Field("owned", item.Owned),
                        CombatLog.Field("recastMs", (long)item.RecastRemainingMs),
                        CombatLog.Field("suppressed", itemSuppressed));
                }
            }
            if (recordDiagnostics)
                _inputs.Probe.ObserveBlocked(ContractErrorCode.ItemUnavailable, intent, actual, target, _execution.LastFrame, Framework.MemApi.ActionRangeCheck.Ok);
            return ContractErrorCode.ItemUnavailable;
        }
        var frameworkRaise = FrameworkActionDecision.IsRaise(intent.ActionKey);
        var frameworkInterrupt = FrameworkInterruptDecision.OwnsKey(intent.ActionKey);
        var customTargetInfo = isCustomHotkey ? ResolveCustomActionTargetInfo(in frame, actual) : null;
        var compatibility = FrameQuery.Action(frame, intent.ActionKey)?.TargetCompatibility;
        var deadPartyMember = compatibility == ActionTargetCompatibility.DeadPartyMember;
        var targetsDead = frameworkRaise || deadPartyMember
            || (isCustomHotkey && (customHotkeyCandidate?.RequiresDeadTarget == true
                || FrameworkRaiseDecision.RaiseActionIds.Contains(actual) || customTargetInfo?.CanTargetDead == true));
        var friendlyTarget = isCustomHotkey
            ? (customHotkeyCandidate?.IsFriendlyCustomTarget == true
                || (customTargetInfo is { CanTargetHostile: false } info && (info.CanTargetParty || info.CanTargetAlly)))
                && target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId != _execution.LastFrame.Player.ObjectId
            : compatibility == ActionTargetCompatibility.Friendly
                && target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId != _execution.LastFrame.Player.ObjectId;
        // 自身中心的拉怪 AoE 锁定玩家，不能把施法者当作迷宫小怪校验。
        var dungeonTrashTarget = intent.DungeonTrash && compatibility != ActionTargetCompatibility.Self;
        var checkExplicitTarget = targetsDead || frameworkInterrupt || dungeonTrashTarget
            || (isCustomHotkey && target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId != _execution.LastFrame.Player.ObjectId);
        if (intent.Kind is (Contracts.ActionKind.Gcd or Contracts.ActionKind.Ogcd)
            && !friendlyTarget && !IsActionPlayable(intent, actual, target, checkExplicitTarget))
            return recordDiagnostics
                ? ReportUnavailableAction(intent, actual, target, checkExplicitTarget)
                : ContractErrorCode.ActionUnavailable;
        if (target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId == 0)
        {
            if (recordDiagnostics)
                _inputs.Probe.ObserveBlocked(ContractErrorCode.InvalidTarget, intent, actual, target, _execution.LastFrame, Framework.MemApi.ActionRangeCheck.TargetUnresolved, ProbeRotationSettings);
            return ContractErrorCode.InvalidTarget;
        }
        // 拆成两条早返回以满足 live 变量的定值分析（CS0165）。
        EntitySnapshot? liveTarget = null;
        if (target.Kind == ResolvedActionTargetKind.ObjectId)
        {
            if (!_inputs.Source.TryReadLiveEntity(target.ObjectId, out var live) || live.IsTargetable != true
                || live.IsDead != targetsDead
                || (frameworkRaise && !FrameworkRaiseDecision.AllowsTarget(_execution.LastFrame, live, _configuration.CombatRoutine.EffectiveRaiseScope))
                || (targetsDead && FrameworkRaiseDecision.RaiseActionIds.Contains(actual) && FrameworkRaiseDecision.HasPendingRaiseStatus(_execution.LastFrame, live.ObjectId))
                || (frameworkInterrupt && !FrameworkInterruptDecision.IsInterruptibleCast(live))
                || (dungeonTrashTarget && !TargetSelection.IsDungeonTrash(live))
                || (deadPartyMember && !ActionTargetResolver.IsDeadPartyMember(_execution.LastFrame, live)))
            {
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(ContractErrorCode.TargetUnavailable, intent, actual, target, _execution.LastFrame, Framework.MemApi.ActionRangeCheck.TargetUnresolved, ProbeRotationSettings);
                return ContractErrorCode.TargetUnavailable;
            }
            // 核对锁定时的 DataId，防止槽位回收后复用同 ObjectId 误击其他目标（不重解析）。
            if (target.FrozenDataId is { } expectedDataId && live.DataId != expectedDataId)
            {
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(ContractErrorCode.TargetUnavailable, intent, actual, target, _execution.LastFrame, Framework.MemApi.ActionRangeCheck.TargetUnresolved, ProbeRotationSettings);
                return ContractErrorCode.TargetUnavailable;
            }
            liveTarget = live;
        }
        // 射程与视线分开报：合成一个 OutOfRange 会让"隔着墙"在诊断里永远显示成"太远了"。
        if (intent.Kind is Contracts.ActionKind.Gcd or Contracts.ActionKind.Ogcd)
        {
            var rangeCheck = _api.Actions.CheckActionRange(actual, target);
            var lastHostState = _execution.LastHostState;
            var isHostileObjectTarget = !friendlyTarget
                && target.Kind == ResolvedActionTargetKind.ObjectId
                && target.ObjectId != 0
                && target.ObjectId != frame.Player.ObjectId;
            if (rangeCheck != Framework.MemApi.ActionRangeCheck.Ok)
            {
                var blockedCode = rangeCheck == Framework.MemApi.ActionRangeCheck.LineOfSightBlocked
                    ? ContractErrorCode.LineOfSightBlocked
                    : ContractErrorCode.OutOfRange;
                if (recordDiagnostics)
                {
                    if (isHostileObjectTarget)
                    {
                        LatestRangeFeedback = new CombatRangeFeedback(
                            target.ObjectId,
                            IsOutOfRange: blockedCode == ContractErrorCode.OutOfRange,
                            IsLineOfSightBlocked: blockedCode == ContractErrorCode.LineOfSightBlocked,
                            frame.Header.SampledAtMs);
                    }
                    // 视线被挡是游戏给的权威答案，记一小段：下一帧的选择不再挑它。
                    // 但若整波敌人都被拐角遮挡（无其他未拉黑的存活敌对目标），则不把最后目标也拉黑，避免选敌与追击走位双饿死。
                    // 超距不记——那是"正在靠近"的正常状态，记了会形成"靠近→被排除→没有目标→不动"的自锁。
                    if (blockedCode == ContractErrorCode.LineOfSightBlocked
                        && HasAlternativeUnblockedHostile(in frame, target.ObjectId))
                        _rejections.Observe(target.ObjectId, _execution.LastFrame.Header.SampledAtMs);
                    _inputs.Probe.ObserveBlocked(blockedCode, intent, actual, target, _execution.LastFrame, rangeCheck, ProbeRotationSettings);
                }
            }
            else if (recordDiagnostics && isHostileObjectTarget && LatestRangeFeedback.TargetObjectId != 0)
            {
                LatestRangeFeedback = CombatRangeFeedback.None;
            }
            // 先记录友方目标的射程与视线，再向原生入口查询该队友的动作可用性。
            if (rangeCheck == Framework.MemApi.ActionRangeCheck.Ok && friendlyTarget
                && !IsActionPlayable(intent, actual, target, checkExplicitTarget: true))
                return recordDiagnostics
                    ? ReportUnavailableAction(intent, actual, target, checkExplicitTarget: true)
                    : ContractErrorCode.ActionUnavailable;
            if (rangeCheck == Framework.MemApi.ActionRangeCheck.Ok
                && FacingGateEvaluator.BlocksTargetFacing(
                    in frame,
                    in lastHostState,
                    intent.Target,
                    target,
                    FrameQuery.Action(frame, intent.ActionKey)?.CastTimeMs,
                    intent.Kind))
            {
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "sched.mechanic.gaze_blocked",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("actionId", actual),
                        CombatLog.Field("targetId", target.ObjectId));
                }
                // 凝视/强制移动退出帧的朝向抑制属于临时关窗等待，返回 WindowUnavailable 以按 Info 记录而非误报 ActionUnavailable 告警。
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(ContractErrorCode.WindowUnavailable, intent, actual, target, frame, rangeCheck, ProbeRotationSettings);
                return ContractErrorCode.WindowUnavailable;
            }
            if (rangeCheck == Framework.MemApi.ActionRangeCheck.Ok
                && IsMovementActionHeldByWorldHints(in frame, actual))
            {
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "sched.hold_movement.blocked",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("source", isCustomHotkey ? "hotkey" : "auto"),
                        CombatLog.Field("actionId", actual),
                        CombatLog.Field("targetId", target.ObjectId));
                }
                var blockedCode = isCustomHotkey ? ContractErrorCode.CapabilityDenied : ContractErrorCode.ActionUnavailable;
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(blockedCode, intent, actual, target, frame, rangeCheck, ProbeRotationSettings);
                return blockedCode;
            }
            if (rangeCheck == Framework.MemApi.ActionRangeCheck.Ok
                && !isCustomHotkey
                && !IsMovementActionSafeByWorldHints(in frame, actual, target, liveTarget, out _))
            {
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "sched.mechanic.dash_blocked",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("source", "auto"),
                        CombatLog.Field("actionId", actual),
                        CombatLog.Field("targetId", target.ObjectId));
                }
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(ContractErrorCode.ActionUnavailable, intent, actual, target, frame, rangeCheck, ProbeRotationSettings);
                return ContractErrorCode.ActionUnavailable;
            }
            if (rangeCheck == Framework.MemApi.ActionRangeCheck.Ok
                && !isCustomHotkey
                && MovementActionCatalog.TryGet(actual, out var damageDashSpec)
                && damageDashSpec is { Kind: MovementActionKind.TargetDash, DealsDamage: true }
                && _configuration.CombatRoutine.EffectiveDamageDashMaxRangeYalms(frame.Player.Role) is > 0f and var damageDashMaxRange
                && IsTargetBeyondDamageDashRange(in frame, liveTarget, damageDashMaxRange))
            {
                // 带伤害的目标突进技能只在合理距离内自动使用；手动热键与手动队列不走这里。
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Sched,
                        "sched.damage_dash_range.blocked",
                        nameof(CombatRoutineService),
                        null,
                        CombatLog.Field("source", "auto"),
                        CombatLog.Field("actionId", actual),
                        CombatLog.Field("targetId", target.ObjectId));
                }
                if (recordDiagnostics)
                    _inputs.Probe.ObserveBlocked(ContractErrorCode.ActionUnavailable, intent, actual, target, frame, rangeCheck, ProbeRotationSettings);
                return ContractErrorCode.ActionUnavailable;
            }
            return rangeCheck switch
            {
                Framework.MemApi.ActionRangeCheck.Ok => ContractErrorCode.None,
                Framework.MemApi.ActionRangeCheck.OutOfRange => ContractErrorCode.OutOfRange,
                Framework.MemApi.ActionRangeCheck.LineOfSightBlocked => ContractErrorCode.LineOfSightBlocked,
                _ => ContractErrorCode.TargetUnavailable
            };
        }
        return ContractErrorCode.None;
    }

    bool IActionExecutionHost.TrackSubmittedMovement(
        in CombatFrame frame,
        in ActionAttempt attempt,
        in ResolvedActionTarget target,
        IMobilityScheduleSource source)
    {
        if (frame.Player.PositionYalms is not { } origin
            || !IsMovementActionSafeByWorldHints(in frame, attempt.ActualId, target, null, out var projected)
            || projected is not { } landing)
        {
            return false;
        }

        source.ConfirmUnscheduledMovement(in attempt, unchecked((long)frame.Header.RuntimeSessionId),
            new(origin.X, origin.Z), new(landing.X, landing.Z),
            isBlink: !MovementActionCatalog.RequiresSegmentPathSafety(attempt.ActualId));
        return true;
    }

    private bool IsMovementActionSafeByWorldHints(
        in CombatFrame frame,
        uint actual,
        ResolvedActionTarget target,
        EntitySnapshot? liveTarget,
        out Vector3? projectedLanding,
        bool isMechanicAction = false)
    {
        projectedLanding = null;
        if (frame.Encounter.IsPvp != true
            && frame.WorldHints.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing
            && MovementActionCatalog.TryGet(actual, out _))
        {
            return false;
        }

        if (_collaboration.WorldHints is CompositeWorldHintsProvider { IsMechanicsSolverActive: true } trustProvider)
        {
            if (frame.Encounter.IsPvp == true
                || !MovementActionCatalog.TryGet(actual, out var spec))
            {
                return true;
            }

            if (frame.WorldHints.ImminentSpecialMode == WorldSpecialMode.NoMovement)
                return false;

            var isBlink = !MovementActionCatalog.RequiresSegmentPathSafety(actual);
            switch (spec.Kind)
            {
                case MovementActionKind.TargetDash:
                    if (frame.Player.PositionYalms is { } playerPos)
                    {
                        EntitySnapshot? resolvedEntity = liveTarget;
                        if (resolvedEntity is null
                            && target.Kind == ResolvedActionTargetKind.ObjectId
                            && FrameQuery.TryFindEntity(in frame, target.ObjectId, out var foundEntity))
                        {
                            resolvedEntity = foundEntity;
                        }

                        var position = resolvedEntity?.PositionYalms;
                        var hitbox = resolvedEntity?.HitboxRadiusYalms;
                        var allowOccupiedCircleExit = false;
                        if (actual is 155u or 34646u or 25762u or 24295u
                            && target.Kind == ResolvedActionTargetKind.ObjectId && target.ObjectId != frame.Player.ObjectId
                            && resolvedEntity?.IsHostile != true)
                        {
                            // A party member can be absent from the general entity list.
                            foreach (ref readonly var member in frame.Party.Span)
                            {
                                if (member.ObjectId != target.ObjectId)
                                    continue;

                                position ??= member.PositionYalms;
                                hitbox ??= member.HitboxRadiusYalms ?? 0.5f;
                                if (position is null || member.IsDead == true || member.CurrentHp == 0 || member.IsTargetable == false
                                    || resolvedEntity is { IsDead: true } or { CurrentHp: 0 } or { IsTargetable: false })
                                    return false;

                                allowOccupiedCircleExit = member.IsDead == false || member.CurrentHp is > 0
                                    || resolvedEntity is { IsDead: false } or { CurrentHp: > 0 };
                                break;
                            }
                        }

                        if (position is { } resolvedPos)
                        {
                            var dest = trustProvider.ResolveTargetDashDestination(playerPos, resolvedPos, hitbox ?? 0f);
                            projectedLanding = dest;
                            return trustProvider.IsDashSafe(in frame, playerPos, dest, isBlink, allowOccupiedCircleExit);
                        }
                    }
                    return !isMechanicAction;

                case MovementActionKind.BackdashFromTarget:
                    if (frame.Player.PositionYalms is { } backPlayerPos)
                    {
                        var enemyPos = liveTarget?.PositionYalms
                            ?? (target.Kind == ResolvedActionTargetKind.ObjectId && FrameQuery.TryFindEntity(in frame, target.ObjectId, out var e)
                                ? e.PositionYalms
                                : null);
                        if (enemyPos is { } resolvedEnemyPos)
                        {
                            var dest = MovementActionCatalog.ComputeBackdashFromTargetDestination(
                                backPlayerPos,
                                resolvedEnemyPos,
                                spec.RangeYalms,
                                frame.Player.FacingRadians ?? 0f);
                            projectedLanding = dest;
                            return trustProvider.IsDashSafe(in frame, backPlayerPos, dest, isBlink);
                        }
                    }
                    return true;

                case MovementActionKind.FixedDash:
                    if (frame.Player.PositionYalms is { } fixedPlayerPos
                        && frame.Player.FacingRadians is { } facing
                        && float.IsFinite(facing))
                    {
                        var dest = MovementActionCatalog.ComputeFixedDashDestination(
                            fixedPlayerPos,
                            facing,
                            spec.RangeYalms,
                            spec.Backwards);
                        projectedLanding = dest;
                        return trustProvider.IsDashSafe(in frame, fixedPlayerPos, dest, isBlink);
                    }
                    return true;

                case MovementActionKind.ObjectTeleport:
                    if (_inputs.Source.TryReadOwnedObjectPosition(spec.OwnedObjectDataId, out var objPos))
                    {
                        projectedLanding = objPos;
                        if (!trustProvider.IsPositionSafe(in frame, objPos))
                            return false;
                        return frame.Player.PositionYalms is not { } objPlayerPos
                            || trustProvider.IsDashSafe(in frame, objPlayerPos, objPos, isBlink);
                    }
                    // 机制求解器活跃时无法确认黑魔纹/锚点实体位置必须 fail-closed，避免盲跳入危险。
                    return false;

                case MovementActionKind.GroundTeleport:
                    if (target.Kind != ResolvedActionTargetKind.Location || frame.Player.PositionYalms is not { } groundPlayerPos)
                        return true;
                    projectedLanding = target.Location;
                    return trustProvider.IsDashSafe(in frame, groundPlayerPos, target.Location, isBlink);

                default:
                    return true;
            }
        }

        return true;
    }

    private static bool IsTargetBeyondDamageDashRange(in CombatFrame frame, EntitySnapshot? liveTarget, float maxRangeYalms)
        => liveTarget is { } target
        && FrameQuery.HitboxDistanceYalms(frame.Player, target) is { } distance
        && distance > maxRangeYalms;

    private ContractErrorCode ReportUnavailableAction(ActionIntent intent, uint actual, ResolvedActionTarget target, bool checkExplicitTarget)
    {
        // 等级、解锁和游戏就绪原因只在确实需要写日志时补读。
        if (_actionNotUsableGate.ShouldLog((int)actual, _execution.LastFrame.Header.SampledAtMs, 2_000, out var suppressed))
        {
            var unlocked = _api.Actions.IsUnlocked(actual);
            var levelEnough = _api.Actions.IsLevelEnough(actual);
            var ready = checkExplicitTarget ? _api.Actions.IsReadyOnTarget(actual, target.ObjectId) : _api.Actions.IsReady(actual);
            CoreLogger.Warning($"ACR action not usable: id={actual} unlocked={unlocked} levelEnough={levelEnough} ready={ready} key={intent.ActionKey.Value} suppressed={suppressed}");
            if (CombatLog.IsActive)
            {
                CombatLog.Warning(
                    CombatLogCategory.Sched,
                    "sched.exec.not_usable",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("kind", "action"),
                    CombatLog.Field("actionId", actual),
                    CombatLog.Field("action", intent.ActionKey.Value),
                    CombatLog.Field("unlocked", unlocked),
                    CombatLog.Field("levelEnough", levelEnough),
                    CombatLog.Field("ready", ready),
                    CombatLog.Field("suppressed", suppressed));
            }
        }
        _inputs.Probe.ObserveBlocked(ContractErrorCode.ActionUnavailable, intent, actual, target, _execution.LastFrame, Framework.MemApi.ActionRangeCheck.Ok, ProbeRotationSettings);
        return ContractErrorCode.ActionUnavailable;
    }

    bool IActionExecutionHost.Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        => RequestAction(intent, actualId, target, exact: false);

    bool IExactActionExecutionHost.RequestExactAction(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        => RequestAction(intent, actualId, target, exact: true);

    void IExactActionExecutionHost.ReportExactActionIdChanged(ActionIntent intent, uint expectedId, uint observedId, ResolvedActionTarget target)
    {
        if (ActionUseResult.CheckExactActionId(NativeActionKind.ExactAction, expectedId, observedId) is { } result)
            LogNativeActionResult(intent.ActionKey, expectedId, null, in target, result, _execution.LastHostState.NowMs);
    }

    private bool RequestAction(ActionIntent intent, uint actualId, ResolvedActionTarget target, bool exact)
    {
        var isAction = intent.Kind is Contracts.ActionKind.Gcd or Contracts.ActionKind.Ogcd;
        var state = _execution.LastHostState;
        var trackQueue = isAction && intent.Lane == ActionLane.Gcd && target.Kind == ResolvedActionTargetKind.ObjectId
            && HotbarPressSequence.InQueueWindow(state.GcdRemainingMs);
        var before = trackQueue ? _api.Actions.ReadActionQueue() : null;
        var adjusted = exact ? actualId : isAction ? _api.Actions.CheckActionChange(actualId) : 0u;
        var simulateHotbarPress = _configuration.CombatRoutine.SimulateHotbarPress;
        if (!exact && isAction && simulateHotbarPress)
            _hotbarPresses.Pulse(_api.Actions, adjusted, state.NowMs);

        var nativeKind = exact ? NativeActionKind.ExactAction
            : intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion ? NativeActionKind.Item : NativeActionKind.Action;
        var result = _api.Actions.TryUseAction(actualId, nativeKind, target);
        if (exact && result.Succeeded && simulateHotbarPress)
            _hotbarPresses.Pulse(_api.Actions, adjusted, state.NowMs);
        var expectedBaseDispatch = isAction && !exact && adjusted == actualId
            && result.NativeSubmittedActionId is { } submittedId
            && MemApiAction.IsExpectedBaseDispatchForAdjusted(submittedId, adjusted);
        if (!result.Succeeded || (isAction && (adjusted != actualId
            || (result.NativeSubmittedActionId is { } nativeId && nativeId != actualId && !expectedBaseDispatch))))
            LogNativeActionResult(intent.ActionKey, actualId, isAction && (!exact || result.Succeeded) ? adjusted : null,
                in target, result, state.NowMs);
        if (result.Succeeded && intent.PrePull && actualId == AEAssist4.Jobs.RedMage.RedMageActions.Acceleration.CanonicalId)
            _api.Actions.ScheduleOwnedStatusRemoval(
                AEAssist4.Jobs.RedMage.RedMageJobFacts.AccelerationStatus,
                Math.Max(0L, (_execution.LastFrame.Encounter.CountdownRemainingMs ?? 15_000) - 10_000));
        if (result.Succeeded && before is not null)
        {
            var after = _api.Actions.ReadActionQueue();
            var queuedActionId = result.NativeSubmittedActionId is { } submitted
                && after is { ActionId: var afterId } && afterId == submitted
                ? submitted
                : adjusted;
            if (simulateHotbarPress)
                _hotbarPresses.Track(before, after, queuedActionId, target.ObjectId, _execution.LastFrame, state);
            TrackPendingQueuedGcd(before, after, queuedActionId, target.ObjectId, _execution.LastFrame, state);
        }
        if (result.Succeeded)
        {
            if (target.Kind == ResolvedActionTargetKind.ObjectId
                && target.ObjectId != 0
                && target.ObjectId != _execution.LastFrame.Player.ObjectId)
            {
                LatestRangeFeedback = CombatRangeFeedback.None;
            }
            _inputs.TargetOutlineController?.ObserveSubmitted(_execution.LastFrame, intent, target, state.NowMs);
            if (CombatLog.IsActive && intent.ActionKey.Value is "host.action.arms-length" or "host.action.surecast")
            {
                CombatLog.Info(
                    CombatLogCategory.Req,
                    "req.kb.trigger",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("action", intent.ActionKey.Value),
                    CombatLog.Field("actionId", actualId),
                    state.KnockbackAtMs.HasValue
                        ? CombatLog.Field("knockbackAtMs", state.KnockbackAtMs.Value)
                        : CombatLog.FieldNull("knockbackAtMs"));
            }
        }
        // 探针在 `TryUseAction` 之后读：提交瞬间的"可用性/复唱/射程"读数与动作结果必须在同一行里，
        // 否则事后对不上"这一发是为什么出去的"。`LastFrame` 就是本帧 ACR 看过的那份帧。
        _inputs.Probe.ObserveUse(intent, actualId, target, result, _execution.LastFrame, ProbeRotationSettings);
        return result.Succeeded;
    }

    private void LogNativeActionResult(ActionCatalogKey key, uint frozenId, uint? hotbarId,
        in ResolvedActionTarget target, ActionUseResult result, long nowMs)
    {
        var nativeId = result.NativeSubmittedActionId;
        var observedId = result.ObservedAdjustedActionId;
        ulong? targetId = target.Kind == ResolvedActionTargetKind.ObjectId ? target.ObjectId : null;
        var gateKey = HashCode.Combine(key, frozenId, hotbarId, nativeId, observedId, targetId, result.FailureKind, result.Succeeded);
        if (!_nativeActionDiagnosticGate.ShouldLog(gateKey, nowMs, 2_000))
            return;

        var failure = result.FailureKind.ToString();
        var observedText = observedId is { } observed ? $" observedId={observed}" : string.Empty;
        CoreLogger.Warning($"ACR native action: key={key.Value} frozenId={frozenId} nativeId={nativeId?.ToString() ?? "unknown"} hotbarId={hotbarId?.ToString() ?? "unknown"} target={targetId?.ToString() ?? "none"} accepted={result.Succeeded} failure={failure}{observedText}");
        if (!CombatLog.IsActive)
            return;

        CombatLog.Warning(
            CombatLogCategory.Sched,
            "sched.exec.native_action",
            nameof(CombatRoutineService),
            null,
            CombatLog.Field("action", key.Value),
            CombatLog.Field("frozenId", frozenId),
            nativeId is { } submitted ? CombatLog.Field("nativeId", submitted) : CombatLog.FieldNull("nativeId"),
            observedId is { } observedAdjusted ? CombatLog.Field("observedId", observedAdjusted) : CombatLog.FieldNull("observedId"),
            hotbarId is { } hotbar ? CombatLog.Field("hotbarId", hotbar) : CombatLog.FieldNull("hotbarId"),
            targetId is { } actor ? CombatLog.Field("targetId", actor) : CombatLog.FieldNull("targetId"),
            CombatLog.Field("accepted", result.Succeeded),
            CombatLog.Field("failure", failure));
    }

    private void TrackPendingQueuedGcd(ActionQueueRead? before, ActionQueueRead? after, uint actionId, ulong targetId,
        in CombatFrame frame, in ExecutionHostState state)
    {
        if (before is not { } previous || after is not { } current || current == previous
            || current.Sequence != previous.Sequence || current.ActionId == 0
            || current.ActionId != actionId || current.TargetObjectId != targetId
            || !HotbarPressSequence.InQueueWindow(state.GcdRemainingMs))
            return;

        _pendingQueuedGcd = new PendingQueuedGcd(
            current,
            state.GcdCycle,
            state.GcdRemainingMs,
            frame.Header.RuntimeSessionId,
            frame.Header.TerritoryId,
            frame.Player.JobId);
    }

    private void FinalizePendingQueuedGcd(in ContractExecutionResult result)
    {
        if (_pendingQueuedGcd is not { } pending)
            return;

        _pendingQueuedGcd = null;
        if (result is { Succeeded: true, AttemptId: { } attemptId })
        {
            _trackedQueuedGcd = new TrackedQueuedGcd(
                attemptId,
                pending.Queue,
                pending.GcdCycle,
                pending.LastGcdRemainingMs,
                pending.SessionId,
                pending.TerritoryId,
                pending.JobId);
        }
    }

    private void ObserveQueuedGcdQueueState(in CombatFrame frame, in ExecutionHostState state, bool deliver)
    {
        if (_trackedQueuedGcd is not { } tracked)
            return;

        if (frame.Header.RuntimeSessionId != tracked.SessionId
            || frame.Header.TerritoryId != tracked.TerritoryId
            || frame.Player.JobId != tracked.JobId
            || !_execution.IsAttemptSubmitted(tracked.AttemptId))
        {
            _trackedQueuedGcd = null;
            return;
        }

        var nowQueue = _api.Actions.ReadActionQueue();
        if (nowQueue == tracked.Queue)
        {
            var lowestRemaining = Math.Min(tracked.LastGcdRemainingMs, state.GcdRemainingMs);
            if (lowestRemaining != tracked.LastGcdRemainingMs)
                _trackedQueuedGcd = tracked with { LastGcdRemainingMs = lowestRemaining };
            return;
        }

        _trackedQueuedGcd = null;
        // 仅当队列清零且序号未推进（未真正出手/起读/进入动画锁，且仍处同一 GCD 周期）时取消本地丢失的预排队。
        if (nowQueue is { ActionId: 0 } current
            && current.Sequence == tracked.Queue.Sequence
            && !state.IsCasting
            && !_execution.IsEffectivelyAnimationLocked(in state)
            && state.GcdCycle == tracked.GcdCycle
            && state.GcdRemainingMs <= tracked.LastGcdRemainingMs)
        {
            _execution.CancelSubmittedAttempt(tracked.AttemptId, in frame, _rotation?.Rotation, deliver, state.NowMs);
        }
    }

    private static bool HasAlternativeUnblockedHostile(in CombatFrame frame, ulong blockedTargetId)
    {
        var entities = frame.Entities.Span;
        // 离线夹具未发布完整实体帧时沿用原有视线拒绝记忆语义。
        if (entities.IsEmpty)
            return true;

        var nowMs = frame.Header.SampledAtMs;
        var playerId = frame.Player.ObjectId;
        var blocked = frame.BlockedTargets.Span;
        var enemyList = frame.EnemyList;
        var hasEnemyListEntries = enemyList.IsAvailable && !enemyList.Entries.IsEmpty;
        var inCombat = (frame.Encounter.InCombat ?? frame.Player.InCombat) == true;

        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            var id = entity.ObjectId;
            if (id == 0 || id == playerId || id == blockedTargetId)
                continue;
            if (entity.Category != CombatEntityCategory.Hostile
                || entity.IsHostile != true
                || entity.IsDead != false
                || entity.CurrentHp is 0 or 1
                || entity.IsTargetable != true
                || entity.HasIgnoreMarker)
            {
                continue;
            }

            if (hasEnemyListEntries)
            {
                if (!enemyList.Contains(id) && entity.InCombat != true)
                    continue;
            }
            else if (inCombat && entity.InCombat != true)
            {
                continue;
            }

            var alreadyBlocked = false;
            for (var j = 0; j < blocked.Length; j++)
            {
                if (blocked[j].ObjectId == id && blocked[j].ExpiresAtMs > nowMs)
                {
                    alreadyBlocked = true;
                    break;
                }
            }

            if (!alreadyBlocked)
                return true;
        }

        return false;
    }

    private void ResetQueuedGcdTracking()
    {
        _pendingQueuedGcd = null;
        _trackedQueuedGcd = null;
        LatestRangeFeedback = CombatRangeFeedback.None;
    }
}
