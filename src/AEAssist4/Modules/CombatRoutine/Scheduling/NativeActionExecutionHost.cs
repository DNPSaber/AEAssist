using AEAssist4.Actions;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;
using ResolvedActionTargetKind = AEAssist4.Framework.MemApi.ResolvedActionTargetKind;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 原生动作执行宿主：集中承担原生动作派发（<see cref="RequestAction"/>）、
/// 自定义热键解析与提交、动作目标信息回退、预排队 GCD 追踪以及超距/视线阻挡反馈状态。
/// </summary>
internal sealed class NativeActionExecutionHost
{
    internal const string CustomHotkeyKeyPrefix = "host.custom-hotkey.";

    private readonly CombatActionServices _api;
    private readonly CombatFrameInputs _inputs;
    private readonly Configuration _configuration;
    private readonly CombatScheduler _execution;
    private readonly Func<IReadOnlyDictionary<string, SettingValue>?> _readProbeSettings;

    private PendingQueuedGcd? _pendingQueuedGcd;
    private TrackedQueuedGcd? _trackedQueuedGcd;

    /// <summary>最近一次动作校验观测到的超距或视线阻挡反馈；敌对动作成功提交或目标变更后清零。</summary>
    public CombatRangeFeedback LatestRangeFeedback { get; set; }

    /// <summary>构造原生动作执行宿主。</summary>
    public NativeActionExecutionHost(
        CombatActionServices api,
        CombatFrameInputs inputs,
        Configuration configuration,
        CombatScheduler execution,
        Func<IReadOnlyDictionary<string, SettingValue>?> readProbeSettings)
    {
        _api = api;
        _inputs = inputs;
        _configuration = configuration;
        _execution = execution;
        _readProbeSettings = readProbeSettings;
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

    /// <summary>判断动作键是否来自宿主自定义热键。</summary>
    public static bool IsCustomHotkeyKey(ActionCatalogKey key) =>
        key.Value is not null && key.Value.StartsWith(CustomHotkeyKeyPrefix, StringComparison.Ordinal);

    /// <summary>解析自定义热键动作并提交至调度器（以游戏真实硬目标为准）。</summary>
    public PriorityRequestResult SubmitCustomHotkeyAction(
        LoadedRotation? rotation,
        CombatFrame? activeTimelineFrame,
        ulong? realCurrentTargetId,
        CustomHotkeyDefinition hotkey)
    {
        if (rotation is null || hotkey is null || hotkey.ActionId == 0)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);

        var frame = activeTimelineFrame ?? _execution.LastFrame;
        if (frame.Header.RuntimeSessionId == 0 || frame.Player.ObjectId == 0)
            return new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);

        // 自定义热键以游戏真实硬目标为准，避免友方硬目标模式下误把后台虚拟敌对目标当作当前目标。
        var hotkeyFrame = realCurrentTargetId is { } realTargetId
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
            OgcdWeavePolicy = !isGcd ? OgcdWeavePolicy.AllowIdle : OgcdWeavePolicy.Standard,
            Origin = ExecutionOrigin.HostCustomHotkey,
        };
        var frozen = new FrozenSubmission(ContractErrorCode.None, actualId, frozenTarget)
        {
            ExpectedCastTimeMs = _api.Actions.GetCastTimeMs(actualId),
        };
        var requiresDeadTarget = actionInfo?.CanTargetDead == true || FrameworkRaiseDecision.RaiseActionIds.Contains(actualId);
        var isFriendlyTarget = actionInfo is { CanTargetHostile: false } info && (info.CanTargetParty || info.CanTargetAlly);
        var template = CombatRoutineService.CodePathRequest(hotkey.Key, intent);
        return _execution.SubmitCustomHotkeyAction(
            template,
            rotation.SessionKey,
            _execution.Epoch,
            new(rotation.Identity, InvocationKind.Hotkey, hotkey.Key),
            frame,
            rotation.Rotation,
            intent,
            frozen,
            requiresDeadTarget,
            isFriendlyTarget);
    }

    /// <summary>向底层 MemApi 派发原生动作并同步热键按压、预排队 GCD 追踪与探针采样。</summary>
    public bool RequestAction(
        ActionIntent intent,
        uint actualId,
        ResolvedActionTarget target,
        bool exact,
        ref HotbarPressSequence hotbarPresses,
        ref LogKeyPeriodicGate diagnosticGate)
    {
        var isAction = intent.Kind is Contracts.ActionKind.Gcd or Contracts.ActionKind.Ogcd;
        var state = _execution.LastHostState;
        var trackQueue = isAction && intent.Lane == ActionLane.Gcd && target.Kind == ResolvedActionTargetKind.ObjectId
            && HotbarPressSequence.InQueueWindow(state.GcdRemainingMs);
        var before = trackQueue ? _api.Actions.ReadActionQueue() : null;
        var adjusted = exact ? actualId : isAction ? _api.Actions.CheckActionChange(actualId) : 0u;
        var simulateHotbarPress = _configuration.CombatRoutine.SimulateHotbarPress;
        if (!exact && isAction && simulateHotbarPress)
            hotbarPresses.Pulse(_api.Actions, adjusted, state.NowMs);

        var nativeKind = exact ? NativeActionKind.ExactAction
            : intent.Kind is Contracts.ActionKind.Item or Contracts.ActionKind.Potion ? NativeActionKind.Item : NativeActionKind.Action;
        var result = _api.Actions.TryUseAction(actualId, nativeKind, target);
        if (exact && result.Succeeded && simulateHotbarPress)
            hotbarPresses.Pulse(_api.Actions, adjusted, state.NowMs);
        var expectedBaseDispatch = isAction && !exact && adjusted == actualId
            && result.NativeSubmittedActionId is { } submittedId
            && MemApiAction.IsExpectedBaseDispatchForAdjusted(submittedId, adjusted);
        if (!result.Succeeded || (isAction && (adjusted != actualId
            || (result.NativeSubmittedActionId is { } nativeId && nativeId != actualId && !expectedBaseDispatch))))
            LogNativeActionResult(ref diagnosticGate, intent.ActionKey, actualId, isAction && (!exact || result.Succeeded) ? adjusted : null,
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
                hotbarPresses.Track(before, after, queuedActionId, target.ObjectId, _execution.LastFrame, state);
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
        _inputs.Probe.ObserveUse(intent, actualId, target, result, _execution.LastFrame, _readProbeSettings());
        return result.Succeeded;
    }

    /// <summary>记录精确动作 ID 变更诊断。</summary>
    public void ReportExactActionIdChanged(ActionIntent intent, uint expectedId, uint observedId, ResolvedActionTarget target, ref LogKeyPeriodicGate diagnosticGate)
    {
        if (ActionUseResult.CheckExactActionId(NativeActionKind.ExactAction, expectedId, observedId) is { } result)
            LogNativeActionResult(ref diagnosticGate, intent.ActionKey, expectedId, null, in target, result, _execution.LastHostState.NowMs);
    }

    /// <summary>结算本帧挂起的预排队 GCD 追踪记录。</summary>
    public void FinalizePendingQueuedGcd(in ContractExecutionResult result)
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

    /// <summary>观察并清理本地丢失的预排队 GCD。</summary>
    public void ObserveQueuedGcdQueueState(
        in CombatFrame frame,
        in ExecutionHostState state,
        IRotationCallbackHost? rotation,
        bool deliver)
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
        if (nowQueue is { ActionId: 0 } current
            && current.Sequence == tracked.Queue.Sequence
            && !state.IsCasting
            && !_execution.IsEffectivelyAnimationLocked(in state)
            && state.GcdCycle == tracked.GcdCycle
            && state.GcdRemainingMs <= tracked.LastGcdRemainingMs)
        {
            _execution.CancelSubmittedAttempt(tracked.AttemptId, in frame, rotation, deliver, state.NowMs);
        }
    }

    /// <summary>清空预排队 GCD 追踪与射程反馈。</summary>
    public void ResetQueuedGcdTracking()
    {
        _pendingQueuedGcd = null;
        _trackedQueuedGcd = null;
        LatestRangeFeedback = CombatRangeFeedback.None;
    }

    /// <summary>判断是否存在除被阻挡目标外的其他可用敌对目标。</summary>
    public static bool HasAlternativeUnblockedHostile(in CombatFrame frame, ulong blockedTargetId)
    {
        var entities = frame.Entities.Span;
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

    public ActionTargetInfo? ResolveCustomActionTargetInfo(in CombatFrame frame, uint actualId)
        => _api.Data?.GetActionTargetInfo(actualId) ?? FallbackActionTargetInfo(in frame, actualId);

    private static ActionTargetInfo? FallbackActionTargetInfo(in CombatFrame frame, uint actualId)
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

    private static void LogNativeActionResult(ref LogKeyPeriodicGate diagnosticGate, ActionCatalogKey key, uint frozenId, uint? hotbarId,
        in ResolvedActionTarget target, ActionUseResult result, long nowMs)
    {
        var nativeId = result.NativeSubmittedActionId;
        var observedId = result.ObservedAdjustedActionId;
        ulong? targetId = target.Kind == ResolvedActionTargetKind.ObjectId ? target.ObjectId : null;
        var gateKey = HashCode.Combine(key, frozenId, hotbarId, nativeId, observedId, targetId, result.FailureKind, result.Succeeded);
        if (!diagnosticGate.ShouldLog(gateKey, nowMs, 2_000))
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
}
