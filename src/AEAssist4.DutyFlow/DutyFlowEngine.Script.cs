using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult ExecuteScript(in DutyFlowContext ctx, DutyFlowNode node)
    {
        // 战斗保持：重置当前交互重试计时，但保留脚本实例与已累计的进度并暂停脚本超时计时。
        if (!node.AllowInCombat && ctx.InCombat)
        {
            if (_node.Script.ExecutionTimer.IsRunning)
                _node.Script.ExecutionTimer.AccumulatePause(ctx.NowSec);
            ResetScriptInteractState();
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        if (_node.Script.ExecutionTimer.IsPaused)
        {
            _node.Script.ExecutionTimer.AccumulatePause(ctx.NowSec);
            _node.Script.ExecutionTimer.Resume();
        }

        // 除非显式跳过，否则先步行到达节点锚点坐标后再启动脚本步骤。
        if (!node.SkipArrivalBeforeScript && !_node.ArrivedAtNode)
        {
            var anchorPos = node.Position.ToVector3();
            if (!IsWithin(ctx.PlayerPosition, anchorPos, node.ToleranceYalms))
            {
                var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, anchorPos);
                SetState(DutyFlowState.RunningNode);
                return IssueMoveWithWatchdog(
                    in ctx,
                    anchorPos,
                    node.ToleranceYalms * StopDistanceFactor,
                    requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                    bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, anchorPos));
            }

            _node.ArrivedAtNode = true;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        }

        var scriptKey = node.ScriptKey ?? string.Empty;
        if (!_activeScripts.TryGetValue(scriptKey, out var script))
        {
            if (_scriptResolver is null)
                return Fail(DutyFlowFailureReason.ScriptUnavailable, $"No script resolver configured for '{scriptKey}'.", abortDuty: false);

            var resolveStatus = _scriptResolver.TryResolveNonBlocking(
                scriptKey,
                _document?.DutyKey,
                _document?.TerritoryId ?? 0u,
                out var resolved,
                out var resolveError);
            if (resolveStatus == DutyFlowScriptResolveStatus.Pending)
            {
                // 后台 Roslyn 预编译尚未完成：非阻塞等待并重置看门狗，就绪后下一帧自动继续执行。
                ApplyCombatState(active: false, suspendAutoTarget: true);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.WaitingTransition);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
            }

            if (resolveStatus != DutyFlowScriptResolveStatus.Ready || resolved is null)
            {
                var detail = string.IsNullOrWhiteSpace(resolveError)
                    ? $"Script '{scriptKey}' could not be resolved."
                    : resolveError;
                return Fail(DutyFlowFailureReason.ScriptUnavailable, detail, abortDuty: false);
            }

            resolved.Reset();
            _activeScripts[scriptKey] = resolved;
            script = resolved;
        }

        _node.Script.ExecutionTimer.StartIfNotRunning(ctx.NowSec);

        var elapsedSec = _node.Script.ExecutionTimer.Elapsed(ctx.NowSec);
        if (elapsedSec >= node.ScriptTimeoutSec)
            return Fail(DutyFlowFailureReason.ScriptFailed, "Script step timed out.", abortDuty: false);

        var scriptCtx = new DutyFlowScriptContext
        {
            Flow = ctx,
            NodeId = node.Id,
            StepKey = node.ScriptStep ?? string.Empty,
            NodePosition = node.Position.ToVector3(),
            ElapsedSec = elapsedSec,
            LastCompletedInteractDataId = _node.Script.LastCompletedInteractDataId,
            CompletedInteractCount = _node.Script.CompletedInteractCount
        };

        DutyFlowScriptResult res;
        try
        {
            res = script.TickStep(in scriptCtx);
        }
        catch (Exception ex)
        {
            return Fail(DutyFlowFailureReason.ScriptFailed, ex.Message, abortDuty: false);
        }

        switch (res.Command)
        {
            case DutyFlowScriptCommandKind.Wait:
                ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.RunningNode);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);

            case DutyFlowScriptCommandKind.MoveTo:
            {
                if (!float.IsFinite(res.TargetPosition.X)
                    || !float.IsFinite(res.TargetPosition.Y)
                    || !float.IsFinite(res.TargetPosition.Z))
                {
                    return Fail(DutyFlowFailureReason.ScriptFailed, "Script MoveTo target position contains NaN or Infinity.", abortDuty: false);
                }

                ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);
                SetState(DutyFlowState.RunningNode);
                var stopDist = float.IsFinite(res.StopDistanceYalms)
                    ? Math.Clamp(res.StopDistanceYalms, 0.35f, 5f)
                    : 1.5f;
                return IssueMoveWithWatchdog(in ctx, res.TargetPosition, stopDist, res.RequestSprint, res.ShouldJump, bypassNavmesh: res.BypassNavmesh);
            }

            case DutyFlowScriptCommandKind.Interact:
                return ExecuteScriptInteract(in ctx, node, in res);

            case DutyFlowScriptCommandKind.Complete:
                _completedNodeIds.Add(node.Id);
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

            case DutyFlowScriptCommandKind.SkipTo:
            {
                if (string.IsNullOrWhiteSpace(res.SkipToNodeId)
                    || _nodeIndexById is null
                    || !_nodeIndexById.TryGetValue(res.SkipToNodeId, out var targetIndex))
                {
                    return Fail(
                        DutyFlowFailureReason.ScriptFailed,
                        $"Script SkipTo target node '{res.SkipToNodeId}' was not found.",
                        abortDuty: false);
                }

                var maxSkips = Math.Max(8, _document!.Nodes.Count * 2);
                if (_scriptSkipCount >= maxSkips)
                {
                    return Fail(
                        DutyFlowFailureReason.ScriptFailed,
                        $"Script SkipTo exceeded hop budget ({maxSkips}); possible cycle targeting '{res.SkipToNodeId}'.",
                        abortDuty: false);
                }

                _scriptSkipCount++;
                _completedNodeIds.Add(node.Id);
                ResetPerNodeState();
                if (_lastSuspendAutoTarget)
                    ApplyCombatState(active: _lastCombatActive, suspendAutoTarget: false);
                EnterRouteNode(targetIndex);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.RunningNode);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            case DutyFlowScriptCommandKind.Fail:
                return Fail(DutyFlowFailureReason.ScriptFailed, res.FailureReason ?? "Script reported failure.", abortDuty: false);

            default:
                return Fail(DutyFlowFailureReason.ScriptFailed, $"Unsupported script command '{res.Command}'.", abortDuty: false);
        }
    }

    private DutyFlowStepResult ExecuteScriptInteract(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        if (_node.Script.ActiveTargetDataId != res.TargetDataId
            || _node.Script.ActiveTargetGameObjectId != res.TargetGameObjectId)
        {
            ResetScriptInteractState();
            _node.Script.ActiveTargetDataId = res.TargetDataId;
            _node.Script.ActiveTargetGameObjectId = res.TargetGameObjectId;
        }

        ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);

        var maxInteractDist = MathF.Max(
            1.0f,
            float.IsFinite(res.MaxInteractDistanceYalms) && res.MaxInteractDistanceYalms > 0f
                ? res.MaxInteractDistanceYalms
                : node.MaxInteractDistanceYalms);

        if (_node.Interact.AwaitingYesNoConfirm)
            return PollScriptYesNoConfirmation(in ctx, node, in res);

        if (_node.Interact.Submitted)
        {
            if (ctx.IsPlayerBusy
                || !TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var pending)
                || !pending.IsInteractable
                || IsWithin(ctx.PlayerPosition, pending.Position, maxInteractDist))
            {
                return PollScriptInteractCompletion(in ctx, node, in res);
            }

            _node.Interact.Submitted = false;
            _node.Interact.StartTimer.Reset();
            _node.Interact.BusyTimer.Reset();
        }

        var fallbackPos = res.FallbackPosition ?? node.Position.ToVector3();
        var searchRadius = float.IsFinite(res.SearchRadiusYalms) && res.SearchRadiusYalms > 0f
            ? res.SearchRadiusYalms
            : node.SearchRadiusYalms;

        DutyFlowActor targetActor;
        bool hasActor;
        if (res.TargetGameObjectId != 0UL)
            hasActor = TryFindActor(in ctx, res.TargetGameObjectId, out targetActor) && targetActor.IsInteractable;
        else
            hasActor = TryFindInteractTarget(in ctx, res.TargetDataId, res.InteractableKind, fallbackPos, searchRadius, out targetActor);

        var targetPos = hasActor ? targetActor.Position : fallbackPos;
        if ((res.InteractableKind == DutyInteractableKind.Chest || hasActor && targetActor.Kind == DutyFlowActorKind.Chest)
            && !WantsChest(targetPos))
            return SkipOptionalNode(node, ctx.PlayerPosition, ctx.NowSec, "Script chest disabled by duty settings.");
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);

        if (!IsWithin(ctx.PlayerPosition, targetPos, maxInteractDist))
        {
            _node.Interact.Approached = true;
            _node.Interact.Settled = false;
            _node.Interact.SettleTimer.Reset();
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                maxInteractDist * 0.75f,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                forceJump: res.ShouldJump,
                bypassNavmesh: res.BypassNavmesh || ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，防止残余惯性打断短读条交互。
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
            _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

            SetState(DutyFlowState.Interacting);
            if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Script interact target DataId={res.TargetDataId} not found before timeout.", abortDuty: false);

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _node.Interact.ActiveGameObjectId = targetActor.GameObjectId;
        _node.Interact.ActiveDataId = targetActor.DataId;
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

        SetState(DutyFlowState.Interacting);

        if (!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, DefaultInteractRetryIntervalSec))
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var portRes = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, res.InteractableKind);
            if (portRes.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, portRes.Reason, abortDuty: false);

            if (portRes.IsSucceeded)
            {
                _node.Interact.Submitted = true;
                if (res.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _node.Interact.AwaitingYesNoConfirm = true;
                    return PollScriptYesNoConfirmation(in ctx, node, in res);
                }

                // NPC 对话无物件消失信号，以接受交互为准；其余物件等消失或不可交互后上报完成。
                if (res.InteractableKind == DutyInteractableKind.Npc)
                    CompleteScriptInteract(_node.Interact.ActiveDataId != 0u ? _node.Interact.ActiveDataId : res.TargetDataId);

                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Script interaction with GameObjectId={targetActor.GameObjectId} timed out.", abortDuty: false);

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollScriptInteractCompletion(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        SetState(DutyFlowState.Interacting);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            return _node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec)
                ? Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false)
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
            return WaitForBusyInteraction(in ctx, node);

        _node.Interact.BusyTimer.Reset();

        if (!TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var target) || !target.IsInteractable)
        {
            CompleteScriptInteract(_node.Interact.ActiveDataId != 0u ? _node.Interact.ActiveDataId : res.TargetDataId);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Script interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);

        if (!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, SubmittedInteractRetryIntervalSec))
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var retry = _port.TryInteract(target.GameObjectId, target.DataId, res.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollScriptYesNoConfirmation(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        in DutyFlowScriptResult res)
    {
        _node.Interact.StartTimer.StartIfNotRunning(ctx.NowSec);

        SetState(DutyFlowState.Interacting);
        var confirmRes = DutyFlowPortResult.Waiting();
        if (!_node.Interact.DialogStepTimer.IsRunning || _node.Interact.DialogStepTimer.HasElapsed(ctx.NowSec, DialogStepIntervalSec))
        {
            _node.Interact.DialogStepTimer.Start(ctx.NowSec);
            confirmRes = _port.TryConfirmSelectYesNo(accept: true);
        }

        if (confirmRes.IsSucceeded)
        {
            _node.Interact.AwaitingYesNoConfirm = false;
            _node.Interact.StartTimer.Start(ctx.NowSec);
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            if (res.InteractableKind == DutyInteractableKind.Npc
                || !_node.Interact.Submitted
                || !TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var target)
                || !target.IsInteractable)
            {
                CompleteScriptInteract(_node.Interact.ActiveDataId != 0u ? _node.Interact.ActiveDataId : res.TargetDataId);
            }

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (confirmRes.IsFailed)
        {
            var reason = confirmRes.Reason.Contains("unavailable", StringComparison.OrdinalIgnoreCase)
                ? DutyFlowFailureReason.YesNoHandlerUnavailable
                : DutyFlowFailureReason.YesNoConfirmFailed;
            return Fail(reason, confirmRes.Reason, abortDuty: false);
        }

        if (_node.Interact.StartTimer.HasElapsed(ctx.NowSec, node.InteractTimeoutSec))
            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);

        if (ctx.IsPlayerBusy || ctx.IsYesNoOpen)
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
        }
        else if ((!_node.Interact.LastAttemptTimer.IsRunning || _node.Interact.LastAttemptTimer.HasElapsed(ctx.NowSec, SubmittedInteractRetryIntervalSec))
            && TryFindActor(in ctx, _node.Interact.ActiveGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            _node.Interact.LastAttemptTimer.Start(ctx.NowSec);
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, res.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private void CompleteScriptInteract(uint completedDataId)
    {
        _node.Script.CompletedInteractCount++;
        _node.Script.LastCompletedInteractDataId = completedDataId;
        ResetScriptInteractState();
    }

    private void ResetScriptInteractState()
    {
        _node.Interact.Reset();
        _node.Script.ActiveTargetDataId = 0u;
        _node.Script.ActiveTargetGameObjectId = 0UL;
    }
}
