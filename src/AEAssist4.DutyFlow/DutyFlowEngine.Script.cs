using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult ExecuteScript(in DutyFlowContext ctx, DutyFlowNode node)
    {
        // 战斗保持：重置当前交互重试计时，但保留脚本实例与已累计的进度并暂停脚本超时计时。
        if (!node.AllowInCombat && ctx.InCombat)
        {
            if (float.IsNegativeInfinity(_node.ScriptCombatHoldSinceSec) && !float.IsNegativeInfinity(_node.ScriptStartSec))
                _node.ScriptCombatHoldSinceSec = ctx.NowSec;
            ResetScriptInteractState();
            ApplyCombatState(active: true, suspendAutoTarget: false);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.CombatHold);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
        }

        if (!float.IsNegativeInfinity(_node.ScriptCombatHoldSinceSec))
        {
            var holdDelta = ctx.NowSec - _node.ScriptCombatHoldSinceSec;
            if (holdDelta > 0f && float.IsFinite(holdDelta))
                Shift(ref _node.ScriptStartSec, holdDelta);
            _node.ScriptCombatHoldSinceSec = float.NegativeInfinity;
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

        if (float.IsNegativeInfinity(_node.ScriptStartSec))
            _node.ScriptStartSec = ctx.NowSec;

        var elapsedSec = Elapsed(_node.ScriptStartSec, ctx.NowSec);
        if (elapsedSec >= node.ScriptTimeoutSec)
            return Fail(DutyFlowFailureReason.ScriptFailed, "Script step timed out.", abortDuty: false);

        var scriptCtx = new DutyFlowScriptContext
        {
            Flow = ctx,
            NodeId = node.Id,
            StepKey = node.ScriptStep ?? string.Empty,
            NodePosition = node.Position.ToVector3(),
            ElapsedSec = elapsedSec,
            LastCompletedInteractDataId = _node.ScriptLastCompletedInteractDataId,
            CompletedInteractCount = _node.ScriptCompletedInteractCount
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
        if (_node.ScriptActiveTargetDataId != res.TargetDataId
            || _node.ScriptActiveTargetGameObjectId != res.TargetGameObjectId)
        {
            ResetScriptInteractState();
            _node.ScriptActiveTargetDataId = res.TargetDataId;
            _node.ScriptActiveTargetGameObjectId = res.TargetGameObjectId;
        }

        ApplyCombatState(active: res.AllowCombat, suspendAutoTarget: !res.AllowCombat);

        var maxInteractDist = MathF.Max(
            1.0f,
            float.IsFinite(res.MaxInteractDistanceYalms) && res.MaxInteractDistanceYalms > 0f
                ? res.MaxInteractDistanceYalms
                : node.MaxInteractDistanceYalms);

        if (_node.AwaitingYesNoConfirm)
            return PollScriptYesNoConfirmation(in ctx, node, in res);

        if (_node.InteractSubmitted)
        {
            if (ctx.IsPlayerBusy
                || !TryFindActor(in ctx, _node.ActiveInteractGameObjectId, out var pending)
                || !pending.IsInteractable
                || IsWithin(ctx.PlayerPosition, pending.Position, maxInteractDist))
            {
                return PollScriptInteractCompletion(in ctx, node, in res);
            }

            _node.InteractSubmitted = false;
            _node.InteractStartSec = float.NegativeInfinity;
            _node.InteractBusyStartSec = float.NegativeInfinity;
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
            _node.InteractApproached = true;
            _node.InteractSettled = false;
            _node.InteractSettleUntilSec = float.NegativeInfinity;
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
        if (!_node.InteractSettled && (_node.InteractApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _node.InteractApproached = false;
            _node.InteractSettled = true;
            _node.InteractSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_node.InteractSettleUntilSec) && ctx.NowSec < _node.InteractSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _node.InteractSettleUntilSec = float.NegativeInfinity;

        if (!hasActor || targetActor.GameObjectId == 0UL)
        {
            if (float.IsNegativeInfinity(_node.InteractStartSec))
                _node.InteractStartSec = ctx.NowSec;

            SetState(DutyFlowState.Interacting);
            if ((ctx.NowSec - _node.InteractStartSec) >= node.InteractTimeoutSec)
                return Fail(DutyFlowFailureReason.InteractTargetMissing, $"Script interact target DataId={res.TargetDataId} not found before timeout.", abortDuty: false);

            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        _node.ActiveInteractGameObjectId = targetActor.GameObjectId;
        _node.ActiveInteractDataId = targetActor.DataId;
        if (float.IsNegativeInfinity(_node.InteractStartSec))
            _node.InteractStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);

        if ((ctx.NowSec - _node.LastInteractAttemptSec) >= DefaultInteractRetryIntervalSec)
        {
            _node.LastInteractAttemptSec = ctx.NowSec;
            var portRes = _port.TryInteract(targetActor.GameObjectId, targetActor.DataId, res.InteractableKind);
            if (portRes.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, portRes.Reason, abortDuty: false);

            if (portRes.IsSucceeded)
            {
                _node.InteractSubmitted = true;
                if (res.RequiresYesNo || ctx.IsYesNoOpen)
                {
                    _node.AwaitingYesNoConfirm = true;
                    return PollScriptYesNoConfirmation(in ctx, node, in res);
                }

                // NPC 对话无物件消失信号，以接受交互为准；其余物件等消失或不可交互后上报完成。
                if (res.InteractableKind == DutyInteractableKind.Npc)
                    CompleteScriptInteract(_node.ActiveInteractDataId != 0u ? _node.ActiveInteractDataId : res.TargetDataId);

                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }
        }

        if ((ctx.NowSec - _node.InteractStartSec) >= node.InteractTimeoutSec)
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
        if (float.IsNegativeInfinity(_node.InteractStartSec))
            _node.InteractStartSec = ctx.NowSec;

        if (AnswerOpenDialog(in ctx, out var dialogFailure))
        {
            if (dialogFailure.HasValue)
                return dialogFailure.Value;

            _node.LastInteractAttemptSec = ctx.NowSec;
            return (ctx.NowSec - _node.InteractStartSec) >= node.InteractTimeoutSec
                ? Fail(DutyFlowFailureReason.InteractTimeout, "SelectYesno dialog did not close before timeout.", abortDuty: false)
                : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (ctx.IsPlayerBusy)
            return WaitForBusyInteraction(in ctx, node);

        _node.InteractBusyStartSec = float.NegativeInfinity;

        if (!TryFindActor(in ctx, _node.ActiveInteractGameObjectId, out var target) || !target.IsInteractable)
        {
            CompleteScriptInteract(_node.ActiveInteractDataId != 0u ? _node.ActiveInteractDataId : res.TargetDataId);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _node.InteractStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, $"Script interaction with GameObjectId={target.GameObjectId} had no effect before timeout.", abortDuty: false);

        if ((ctx.NowSec - _node.LastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec)
        {
            _node.LastInteractAttemptSec = ctx.NowSec;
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
        if (float.IsNegativeInfinity(_node.InteractStartSec))
            _node.InteractStartSec = ctx.NowSec;

        SetState(DutyFlowState.Interacting);
        var confirmRes = DutyFlowPortResult.Waiting();
        if (ctx.NowSec >= _node.NextDialogStepSec)
        {
            _node.NextDialogStepSec = ctx.NowSec + DialogStepIntervalSec;
            confirmRes = _port.TryConfirmSelectYesNo(accept: true);
        }

        if (confirmRes.IsSucceeded)
        {
            _node.AwaitingYesNoConfirm = false;
            _node.InteractStartSec = ctx.NowSec;
            _node.LastInteractAttemptSec = ctx.NowSec;
            if (res.InteractableKind == DutyInteractableKind.Npc
                || !_node.InteractSubmitted
                || !TryFindActor(in ctx, _node.ActiveInteractGameObjectId, out var target)
                || !target.IsInteractable)
            {
                CompleteScriptInteract(_node.ActiveInteractDataId != 0u ? _node.ActiveInteractDataId : res.TargetDataId);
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

        if ((ctx.NowSec - _node.InteractStartSec) >= node.InteractTimeoutSec)
            return Fail(DutyFlowFailureReason.InteractTimeout, "Timed out waiting for SelectYesno confirmation.", abortDuty: false);

        if (ctx.IsPlayerBusy || ctx.IsYesNoOpen)
        {
            _node.LastInteractAttemptSec = ctx.NowSec;
        }
        else if ((ctx.NowSec - _node.LastInteractAttemptSec) >= SubmittedInteractRetryIntervalSec
            && TryFindActor(in ctx, _node.ActiveInteractGameObjectId, out var actor)
            && actor.IsInteractable)
        {
            _node.LastInteractAttemptSec = ctx.NowSec;
            var retry = _port.TryInteract(actor.GameObjectId, actor.DataId, res.InteractableKind);
            if (retry.IsFailed)
                return Fail(DutyFlowFailureReason.InteractTimeout, retry.Reason, abortDuty: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private void CompleteScriptInteract(uint completedDataId)
    {
        _node.ScriptCompletedInteractCount++;
        _node.ScriptLastCompletedInteractDataId = completedDataId;
        ResetScriptInteractState();
    }

    private void ResetScriptInteractState()
    {
        _node.ActiveInteractGameObjectId = 0UL;
        _node.ActiveInteractDataId = 0u;
        _node.InteractSubmitted = false;
        _node.InteractApproached = false;
        _node.InteractSettled = false;
        _node.InteractSettleUntilSec = float.NegativeInfinity;
        _node.AwaitingYesNoConfirm = false;
        _node.NextDialogStepSec = float.NegativeInfinity;
        _node.InteractStartSec = float.NegativeInfinity;
        _node.InteractBusyStartSec = float.NegativeInfinity;
        _node.LastInteractAttemptSec = float.NegativeInfinity;
        _node.InteractTightenedApproachDistYalms = float.NaN;
        _node.InteractStepInStartSec = float.NegativeInfinity;
        _node.InteractStepInBlocked = false;
        _node.ScriptActiveTargetDataId = 0u;
        _node.ScriptActiveTargetGameObjectId = 0UL;
    }
}
