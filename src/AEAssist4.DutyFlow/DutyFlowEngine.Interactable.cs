using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private static bool IsWithinInteractApproach(in DutyFlowContext ctx, DutyFlowNode node, DutyInteractableKind kind, float maxInteractDist)
    {
        var anchorPos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, kind, anchorPos, node.SearchRadiusYalms, out var actor);
        var targetPos = hasActor ? actor.Position : anchorPos;
        var interactDist = ResolveInteractApproachDistance(maxInteractDist, in actor, hasActor);
        return IsWithin(ctx.PlayerPosition, targetPos, interactDist);
    }

    private DutyFlowStepResult ExecuteInteractable(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.InteractableKind == DutyInteractableKind.Chest && !WantsChest(node.Position.ToVector3()))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Chest disabled by duty settings.");

        if (!node.AllowInCombat && ctx.InCombat)
        {
            if (TryRunSetPosPullNpcCombatLanding(in ctx, out var interactCombatLanding))
                return interactCombatLanding;
            AbortActiveSetPosPullNpcIfNeeded();

            // 战斗会打断读条与确认框，战斗时长也不能计入交互超时。
            _node.Interact.ResetAttemptState();
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        var isTransport = IsTransportInteractable(node);
        if (isTransport)
        {
            EnsureNodeEntryRecorded(in ctx);
            if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
            {
                _lastReachedAnchorPos = ctx.PlayerPosition;
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);

        // 若正在等待 SelectYesno 弹窗确认，严格依赖端口三态结果，绝不假成功跳过。
        if (_node.Interact.AwaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: isTransport);

        if (_node.Transition.Submitted && isTransport)
            return PollTransportInteractCompletion(in ctx, node);

        if (_node.Interact.Submitted)
        {
            if (isTransport)
                return PollTransportInteractCompletion(in ctx, node);

            // 清怪后可能已离开物件：物件仍在且够不着时重新走过去，其余情况继续等待上次交互的结果。
            if (ctx.IsPlayerBusy
                || !TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var pending)
                || !pending.IsInteractable
                || IsWithin(ctx.PlayerPosition, pending.Position, ResolveEffectiveInteractApproachDistance(node.MaxInteractDistanceYalms, in pending, hasActor: true)))
            {
                return PollInteractCompletion(in ctx, node);
            }

            _node.Interact.Submitted = false;
            _node.Interact.StartTimer.Reset();
            _node.Interact.BusyTimer.Reset();
            _node.Interact.TightenedApproachDistYalms = float.NaN;
            _node.Interact.StepInTimer.Reset();
            _node.Interact.StepInBlocked = false;
        }

        // 查找真实 64 位 GameObjectId 目标。
        var anchorPos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, anchorPos, node.SearchRadiusYalms, out var targetActor);

        if (hasActor && targetActor.Kind == DutyFlowActorKind.Chest && !WantsChest(targetActor.Position))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Chest disabled by duty settings.");

        // 本局已经完成过的一次性机关/门/开关在团灭回跑后若已消失，直接跳过，避免 15s 报 InteractTargetMissing。
        if (!isTransport && !hasActor && _completedNodeIds.Contains(node.Id))
        {
            var skipCheckRadius = MathF.Max(node.SearchRadiusYalms, MathF.Max(1.0f, node.MaxInteractDistanceYalms));
            if (IsWithin(ctx.PlayerPosition, anchorPos, skipCheckRadius))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Interactable '{node.Id}' already completed earlier in this run");
        }

        var targetPos = hasActor ? targetActor.Position : anchorPos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = ResolveEffectiveInteractApproachDistance(node.MaxInteractDistanceYalms, in targetActor, hasActor);

        if (IsOptionalInteractable(node)
            && !isTransport
            && !_node.Interact.Submitted
            && !_node.Interact.AwaitingYesNoConfirm
            && !ctx.IsBetweenAreas
            && ShouldSkipUnreachableOptionalInteractable(in ctx, node, anchorPos, targetPos, interactDist, out var skipReason))
        {
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, skipReason);
        }

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            var blockedAtCollisionLimit = false;
            if (float.IsFinite(_node.Interact.TightenedApproachDistYalms))
            {
                if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
                {
                    if (IsOptionalInteractable(node))
                        return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) timed out after {node.InteractTimeoutSec:F1}s");

                    return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={targetActor.GameObjectId} had no effect before timeout.", abortDuty: false);
                }

                if (_node.Interact.StepInTimer.HasElapsed(ctx.NowSec, InteractStepInMaxMoveSec))
                {
                    _node.Interact.TightenedApproachDistYalms = MathF.Sqrt(distSq) + InteractStepInBlockedMarginYalms;
                    _node.Interact.StepInBlocked = true;
                    _node.Interact.StepInTimer.Reset();
                    blockedAtCollisionLimit = true;
                }
            }

            if (!blockedAtCollisionLimit)
            {
                if (!_node.Interact.Submitted
                    && !_node.Interact.AwaitingYesNoConfirm
                    && TryRunSetPosPullNpc(in ctx, node, waypointIndex: 0, targetPos, isCombatTarget: false, out var interactPullNpcResult))
                {
                    return interactPullNpcResult;
                }

                _node.Interact.Approached = true;
                _node.Interact.Settled = false;
                _node.Interact.SettleTimer.Reset();
                SetState(DutyFlowState.RunningNode);
                var stopFactor = float.IsFinite(_node.Interact.TightenedApproachDistYalms) ? 0.65f : 0.75f;
                var stopDist = Math.Clamp(interactDist * stopFactor, 0.45f, 3.8f);
                return IssueMoveWithWatchdog(
                    in ctx,
                    targetPos,
                    stopDist,
                    requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
            }
        }
        else
        {
            _node.Interact.StepInTimer.Reset();
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，防止残余 RMIWalk 惯性打断短读条交互（如升降梯）。
        if (!_node.Interact.Settled && (_node.Interact.Approached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _node.Interact.Approached = false;
            _node.Interact.Settled = true;
            _node.Interact.SettleTimer.Start(ctx.NowSec);
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_node.Interact.SettleTimer.IsRunning && !_node.Interact.SettleTimer.HasElapsed(ctx.NowSec, InteractStopSettleSec))
        {
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _node.Interact.SettleTimer.Reset();

        if (!hasActor || targetActor.GameObjectId == 0UL)
        {
            if (!isTransport && _completedNodeIds.Contains(node.Id))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Interactable '{node.Id}' already completed earlier in this run");

            _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

            SetState(DutyFlowState.Interacting);
            var missingTimeout = IsOptionalInteractable(node)
                ? (node.Optional
                    ? MathF.Min(node.InteractTimeoutSec, MathF.Max(0.5f, node.MissingSkipTimeoutSec))
                    : MathF.Min(node.InteractTimeoutSec, MissingChestSkipTimeoutSec))
                : node.InteractTimeoutSec;
            if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, missingTimeout))
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) not found within {missingTimeout:F1}s");

                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Interact target DataId={node.DataId} not found before timeout.", abortDuty: false);
            }

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _node.Interact.ActiveGameObjectId = targetActor.GameObjectId;
        _node.Interact.ActiveDataId = targetActor.DataId;
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

        SetState(DutyFlowState.Interacting);

        if (!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, DefaultInteractRetryIntervalSec))
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            if (isTransport)
                CapturePreInteractTransitionOrigin(in ctx);
            var res = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, node.InteractableKind);
            if (res.IsFailed)
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) failed: {res.Reason}");

                return Fail(DutyFlowFailureReason.InteractTimeout, res.Reason, abortDuty: false);
            }

            if (res.IsSucceeded)
            {
                _node.Interact.Submitted = true;
                if (node.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _node.Interact.AwaitingYesNoConfirm = true;
                    return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: isTransport);
                }

                if (isTransport)
                {
                    BeginTransitionWait(in ctx);
                    return PollTransportInteractCompletion(in ctx, node);
                }

                // 与 NPC 对话没有可观察的物件变化，以接受交互为准；其余物件须等到它消失或不可再交互。
                if (node.InteractableKind == DutyInteractableKind.Npc)
                {
                    _completedNodeIds.Add(node.Id);
                    AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                }
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
        {
            if (IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) timed out after {node.InteractTimeoutSec:F1}s");

            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={targetActor.GameObjectId} timed out.", abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>升降梯/传送门等带位移目标的交互物件：必须确认位移、切图或到达落点后才推进，不可仅凭物件消失判定。</summary>
    private DutyFlowStepResult PollTransportInteractCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (PauseTransitionTimerIfLoadingOrCutscene(in ctx))
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var dialogTimeout = MathF.Max(node.InteractTimeoutSec, node.TransitionTimeoutSec);
            return _node.Transition.TransitionTimer.HasElapsed(ctx.NowSec, dialogTimeout)
                ? Fail(DutyFlowFailureReason.TransitionTimeout, $"Transport interactable '{node.Id}' dialog timed out.", abortDuty: false)
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && HasTransitioned(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var timeout = MathF.Max(node.InteractTimeoutSec, node.TransitionTimeoutSec);
        if (_node.Transition.TransitionTimer.HasElapsed(ctx.NowSec, timeout))
            return Fail(DutyFlowFailureReason.TransitionTimeout, $"Transport interactable '{node.Id}' did not complete transition before timeout.", abortDuty: false);

        if (ctx.IsPlayerBusy || ctx.IsBetweenAreas)
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!node.RequiresYesNo
            && (!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, SubmittedInteractRetryIntervalSec))
            && TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            if (TryStepCloserOnNoEffect(in ctx, node, in actor, clearTransitionSubmitted: true, out var stepInResult))
                return stepInResult;

            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, node.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>交互提交只代表请求已发出：读条、拾取或开门完成后，物件才会消失或不可再交互。</summary>
    private DutyFlowStepResult PollInteractCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.Interacting);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);
        // 确认框打开时角色也算占用，但关不掉就必须计入超时。
        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            return _node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec)
                ? (IsOptionalInteractable(node)
                    ? SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno dialog timed out")
                    : Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false))
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
            return WaitForBusyInteraction(in ctx, node);

        _node.Interact.BusyTimer.Reset();

        if (!TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var target) || !target.IsInteractable)
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            _completedNodeIds.Add(node.Id);
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
        {
            if (IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}, GameObjectId={target.GameObjectId}) stayed interactable until timeout");

            return Fail(DutyFlowFailureReason.InteractTimeout, $"Interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);
        }

        // 读条被打断或距离偏远静默无反应时，先递进贴近再重试。
        if (!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, SubmittedInteractRetryIntervalSec))
        {
            if (TryStepCloserOnNoEffect(in ctx, node, in target, clearTransitionSubmitted: false, out var stepInResult))
                return stepInResult;

            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, node.InteractableKind);
            if (retry.IsFailed)
            {
                if (IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) retry failed: {retry.Reason}");

                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
            }
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult WaitForBusyInteraction(in DutyFlowContext ctx, DutyFlowNode node)
    {
        _node.Interact.BusyTimer.StartIfNotRunning(ctx.NowSec);

        // Let an active cast finish without extending the deadline for retries.
        var busyLimit = MathF.Max(node.InteractTimeoutSec, InteractBusyTimeoutMinSec);
        if (!_node.Interact.BusyTimer.HasElapsed(ctx.NowSec, busyLimit))
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (node.Kind == DutyFlowNodeKind.Interactable && IsOptionalInteractable(node))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) stayed busy for {busyLimit:F1}s");

        var label = node.Kind == DutyFlowNodeKind.Script ? "Script interaction" : "Interaction";
        return Fail(
            DutyFlowFailureReason.InteractTimeout,
            $"{label} with GameObjectId={_node.Interact.ActiveGameObjectId} remained busy for {busyLimit:F1}s without completing.",
            abortDuty: false);
    }

    private DutyFlowStepResult PollYesNoConfirmation(in DutyFlowContext ctx, DutyFlowNode node, bool beginTransitionOnConfirm = false)
    {
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

        SetState(DutyFlowState.Interacting);
        // 点击后确认框要过几帧才消失，逐帧重复点击没有意义。
        var confirmRes = DutyFlowPortResult.Waiting();
        if (!_node.Interact.DialogStepTimer.IsRunning || _node.Interact.DialogStepTimer.HasElapsed(ctx.NowSec, DialogStepIntervalSec))
        {
            _node.Interact.DialogStepTimer.Start(ctx.NowSec);
            confirmRes = _port.TryConfirmSelectYesNo(accept: true);
        }

        if (confirmRes.IsSucceeded)
        {
            _node.Interact.AwaitingYesNoConfirm = false;
            if (beginTransitionOnConfirm)
            {
                BeginTransitionWait(in ctx);
                return node.Kind == DutyFlowNodeKind.Interactable && IsTransportInteractable(node)
                    ? PollTransportInteractCompletion(in ctx, node)
                    : PollTransitionCompletion(in ctx, node);
            }

            _node.Interact.StartTimer.Start(ctx.NowSec);
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            if (node.InteractableKind == DutyInteractableKind.Npc
                || !_node.Interact.Submitted
                || !TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var target)
                || !target.IsInteractable)
            {
                _lastReachedAnchorPos = ctx.PlayerPosition;
                if (node.Kind == DutyFlowNodeKind.Interactable && !IsTransportInteractable(node))
                    _completedNodeIds.Add(node.Id);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            }
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (confirmRes.IsFailed)
        {
            var unavailable = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase);
            if (!unavailable && !beginTransitionOnConfirm && IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno failed: {confirmRes.Reason}");

            var reason = unavailable
                ? DutyFlowFailureReason.YesNoHandlerUnavailable
                : DutyFlowFailureReason.YesNoConfirmFailed;
            return Fail(reason, confirmRes.Reason, abortDuty: false);
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
        {
            if (!beginTransitionOnConfirm && IsOptionalInteractable(node))
                return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) SelectYesno confirmation timed out");

            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);
        }

        // 视线受阻或读条被打断时确认框不会出现，隔一段时间重新交互。
        if (ctx.IsPlayerBusy || ctx.IsYesNoOpen)
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
        }
        else if ((!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, SubmittedInteractRetryIntervalSec))
            && TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var retryKind = node.Kind == DutyFlowNodeKind.Shortcut
                ? DutyInteractableKind.Shortcut
                : node.InteractableKind;
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, retryKind);
            if (retry.IsFailed)
            {
                if (!beginTransitionOnConfirm && IsOptionalInteractable(node))
                    return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, $"Optional interactable '{node.Id}' (DataId={node.DataId}) retry failed: {retry.Reason}");

                return Fail(
                    beginTransitionOnConfirm ? DutyFlowFailureReason.TransitionTimeout : DutyFlowFailureReason.InteractTimeout,
                    retry.Reason,
                    abortDuty: false);
            }
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    /// <summary>流程没有写明会弹确认框时，仍要回答由本次交互弹出的确认框，否则角色会一直停在占用状态。</summary>
    private bool AnswerOpenDialog(in DutyFlowContext ctx, out DutyFlowStepResult? failure)
    {
        failure = null;
        if (!ctx.IsYesNoOpen)
            return false;

        if (!_node.Interact.DialogStepTimer.IsRunning || _node.Interact.DialogStepTimer.HasElapsed(ctx.NowSec, DialogStepIntervalSec))
        {
            _node.Interact.DialogStepTimer.Start(ctx.NowSec);
            var confirmRes = _port.TryConfirmSelectYesNo(accept: true);
            if (confirmRes.IsFailed)
            {
                var reason = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                    ? DutyFlowFailureReason.YesNoHandlerUnavailable
                    : DutyFlowFailureReason.YesNoConfirmFailed;
                failure = Fail(reason, confirmRes.Reason, abortDuty: false);
            }
        }

        return true;
    }

    private float ResolveEffectiveInteractApproachDistance(float maxInteractDistYalms, in DutyFlowActor actor, bool hasActor)
    {
        var baseDist = ResolveInteractApproachDistance(maxInteractDistYalms, in actor, hasActor);
        return float.IsFinite(_node.Interact.TightenedApproachDistYalms)
            ? MathF.Min(baseDist, _node.Interact.TightenedApproachDistYalms)
            : baseDist;
    }

    // 交互提交后无反应时按两档递进收紧接近半径；达到下限或受大型碰撞体阻挡后回退原地重试。
    private bool TryStepCloserOnNoEffect(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowActor target,
        bool clearTransitionSubmitted,
        out DutyFlowStepResult moveResult)
    {
        moveResult = default;
        if (_node.Interact.StepInBlocked)
            return false;

        var curDist = MathF.Sqrt(HorizontalDistanceSquared(ctx.PlayerPosition, target.Position));
        if (curDist <= InteractStepInMinDistanceYalms)
            return false;

        var firstTier = MathF.Max(
            InteractStepInMinDistanceYalms,
            MathF.Min(curDist - 0.8f, MathF.Min(node.MaxInteractDistanceYalms * 0.7f, InteractStepInFirstTierMaxYalms)));
        var nextLimit = !float.IsFinite(_node.Interact.TightenedApproachDistYalms)
            ? firstTier
            : InteractStepInMinDistanceYalms;
        if (nextLimit >= curDist - InteractStepInMinDeltaYalms)
            return false;

        _node.Interact.TightenedApproachDistYalms = nextLimit;
        _node.Interact.StepInTimer.Start(ctx.NowSec);
        _node.Interact.Submitted = false;
        if (clearTransitionSubmitted)
            _node.Transition.Submitted = false;
        _node.Interact.Approached = true;
        _node.Interact.Settled = false;
        _node.Interact.SettleTimer.Reset();
        SetState(DutyFlowState.RunningNode);
        var stopDist = Math.Clamp(nextLimit * 0.65f, 0.45f, 3.8f);
        moveResult = IssueMoveWithWatchdog(
            in ctx,
            target.Position,
            stopDist,
            requestSprint: false,
            bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, target.Position));
        return true;
    }

    private static float ResolveInteractApproachDistance(float maxInteractDistYalms, in DutyFlowActor actor, bool hasActor)
    {
        var baseDist = MathF.Max(1.0f, maxInteractDistYalms);
        if (!hasActor || !float.IsFinite(actor.HitboxRadiusYalms) || actor.HitboxRadiusYalms <= 0f)
            return baseDist;

        // 大型门/机关/装置的碰撞半径可能导致角色无法进入中心点 3.5y 内，叠加受限碰撞半径以便合法触达。
        return baseDist + Math.Clamp(actor.HitboxRadiusYalms, 0f, 4.0f);
    }

    private static bool IsOptionalInteractable(DutyFlowNode node) =>
        node.Optional || node.InteractableKind == DutyInteractableKind.Chest;

    private bool ShouldSkipUnreachableOptionalInteractable(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        Vector3 anchorPos,
        Vector3 targetPos,
        float interactDist,
        out string skipReason)
    {
        if (MathF.Abs(ctx.PlayerPosition.Y - anchorPos.Y) > CrossFloorDeltaYalms && _document is not null)
        {
            var cursor = ResolveNextIndex(node, _nodeIndex);
            for (var step = 0; step < 16 && (uint)cursor < (uint)_document.Nodes.Count; step++)
            {
                var cand = _document.Nodes[cursor];
                if (cand.Kind == DutyFlowNodeKind.Transition
                    && !cand.UseReturnSpell
                    && !IsVerticalLiftTransition(cand)
                    && cand.ExpectedDestination is { } dest
                    && IsLandedOnCrossFloorTransitionDestination(ctx.PlayerPosition, cand.Position.ToVector3(), dest.ToVector3()))
                {
                    skipReason = $"Optional interactable '{node.Id}' skipped: player already landed on cross-floor transition '{cand.Id}' destination.";
                    return true;
                }

                if (cand.Kind == DutyFlowNodeKind.BossArena && IsPlayerEnteredBossArena(in ctx, cand))
                {
                    skipReason = $"Optional interactable '{node.Id}' skipped: player already entered downstream boss arena '{cand.Id}'.";
                    return true;
                }

                if (cand.Kind == DutyFlowNodeKind.PullAnchor
                    && TryGetClosestSameFloorNodePoint(ctx.PlayerPosition, cand, out var nearestPtDist)
                    && nearestPtDist <= MathF.Max(cand.ClearRadiusYalms, 25f))
                {
                    skipReason = $"Optional interactable '{node.Id}' skipped: player already reached downstream lower-floor anchor '{cand.Id}'.";
                    return true;
                }

                var next = ResolveNextIndex(cand, cursor);
                if (next == cursor)
                    break;
                cursor = next;
            }
        }

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist)
            && !ctx.EnableSetPosPullNpc
            && ctx.MacroBlockKind == MacroNavigationBlockKind.NavexFailed
            && ctx.MacroNavConsecutiveFailures >= 3
            && MathF.Abs(ctx.PlayerPosition.Y - targetPos.Y) > CrossFloorDeltaYalms)
        {
            skipReason = $"Optional interactable '{node.Id}' skipped: unreachable across floors after {ctx.MacroNavConsecutiveFailures} navex failures.";
            return true;
        }

        skipReason = string.Empty;
        return false;
    }

    private static bool IsTransportInteractable(DutyFlowNode node) =>
        node.InteractableKind is DutyInteractableKind.Lift or DutyInteractableKind.Portal
        && (node.ExpectedDestination is not null || node.TransitionMinDisplacementYalms > 0f);

    private static bool TryFindInteractTarget(
        in DutyFlowContext ctx,
        uint dataId,
        DutyInteractableKind preferredKind,
        Vector3 anchorPos,
        float searchRadiusYalms,
        out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var maxDistSq = MathF.Max(1f, searchRadiusYalms);
        maxDistSq *= maxDistSq;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (!actor.IsInteractable || actor.GameObjectId == 0UL)
                continue;

            var matches = dataId != 0u
                ? actor.DataId == dataId
                : MatchesInteractableKind(actor.Kind, preferredKind);
            if (!matches)
                continue;
            if (MathF.Abs(anchorPos.Y - actor.Position.Y) > MaxArrivalHeightDeltaYalms)
                continue;

            var dSq = HorizontalDistanceSquared(anchorPos, actor.Position);
            if (dSq <= maxDistSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
            }
        }

        return hasFound;
    }

    private static bool MatchesInteractableKind(DutyFlowActorKind actorKind, DutyInteractableKind kind) => kind switch
    {
        DutyInteractableKind.Npc => actorKind == DutyFlowActorKind.Npc,
        DutyInteractableKind.Chest => actorKind == DutyFlowActorKind.Chest,
        DutyInteractableKind.Shortcut => actorKind is DutyFlowActorKind.Shortcut or DutyFlowActorKind.Interactable,
        _ => actorKind is DutyFlowActorKind.Interactable or DutyFlowActorKind.Npc or DutyFlowActorKind.Chest or DutyFlowActorKind.Shortcut
    };
}
