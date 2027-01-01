using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private static bool IsWithinTransitionApproach(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var pos = node.Position.ToVector3();
        DutyFlowActor actor = default;
        var hasActor = node.DataId != 0u
            && TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, pos, node.SearchRadiusYalms, out actor);
        var targetPos = hasActor ? actor.Position : pos;
        var arrivalTolerance = node.DataId == 0u
            ? MathF.Min(node.ToleranceYalms, WalkThroughTransitionToleranceYalms)
            : ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in actor, hasActor);
        return IsWithin(ctx.PlayerPosition, targetPos, arrivalTolerance);
    }

    private DutyFlowStepResult ExecuteShortcut(in DutyFlowContext ctx, DutyFlowNode node)
    {
        EnsureNodeEntryRecorded(in ctx);

        // 若捷径在交互前或确认弹窗瞬间已完成传送落地，优先判定落地并推进，防止落地后反向跨图寻路。
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && !node.AllowInCombat && ctx.InCombat)
        {
            ResetInteractionAndTransitionAttemptTimers();
            return HoldForCombat(in ctx);
        }

        if (_node.TransitionSubmitted)
        {
            if (AnswerOpenDialog(in ctx, out var dialogFailure) && dialogFailure.HasValue)
                return dialogFailure.Value;
            RetryShortcutInteract(in ctx, node);
            return PollTransitionCompletion(in ctx, node);
        }

        if (_node.AwaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);

        var pos = node.Position.ToVector3();
        var hasActor = TryFindInteractTarget(in ctx, node.DataId, DutyInteractableKind.Shortcut, pos, node.SearchRadiusYalms, out var shortcutActor);
        var targetPos = hasActor ? shortcutActor.Position : pos;
        var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
        var interactDist = ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in shortcutActor, hasActor);

        if (!IsWithin(ctx.PlayerPosition, targetPos, interactDist))
        {
            _node.InteractApproached = true;
            _node.InteractSettled = false;
            _node.InteractSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var stopDist = Math.Clamp(interactDist * 0.75f, 0.45f, 3.8f);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                stopDist,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        // 走入交互距离或上一帧刚结束宏观移动后的首帧先停步静置 0.25s，避免残余移动惯性打断捷径交互。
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

        // 捷径可能在首领倒下后才出现，未出现前不能当作已经触发。
        if (!hasActor && node.DataId != 0u)
            return WaitForTransitionStart(in ctx, node, $"shortcut DataId={node.DataId} is not available");

        if (hasActor && shortcutActor.GameObjectId != 0UL)
        {
            _node.ActiveInteractGameObjectId = shortcutActor.GameObjectId;
            _node.ActiveInteractDataId = shortcutActor.DataId;
            if (float.IsNegativeInfinity(_node.InteractStartSec))
                _node.InteractStartSec = ctx.NowSec;

            if ((ctx.NowSec - _node.LastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
                return WaitForTransitionStart(in ctx, node, "shortcut interact throttle");

            _node.LastInteractAttemptSec = ctx.NowSec;
            CapturePreInteractTransitionOrigin(in ctx);
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(shortcutActor.GameObjectId, shortcutActor.DataId, DutyInteractableKind.Shortcut);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);

            if (node.RequiresYesNo || ctx.IsYesNoOpen)
            {
                _node.AwaitingYesNoConfirm = true;
                return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);
            }
        }

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    /// <summary>视线受阻或读条被打断时捷径不会生效，物件仍可交互就隔一段时间再试。</summary>
    private void RetryShortcutInteract(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (ctx.IsPlayerBusy || ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            _node.LastInteractAttemptSec = ctx.NowSec;
            return;
        }

        if (node.RequiresYesNo
            || (ctx.NowSec - _node.LastInteractAttemptSec) < SubmittedInteractRetryIntervalSec
            || !TryFindActor(in ctx, _node.ActiveInteractGameObjectId, out var actor)
            || !actor.IsInteractable)
        {
            return;
        }

        _node.LastInteractAttemptSec = ctx.NowSec;
        _port.TryInteract(actor.GameObjectId, actor.DataId, DutyInteractableKind.Shortcut);
    }

    private DutyFlowStepResult ExecuteTransition(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.UseReturnSpell)
            return ExecuteReturn(in ctx, node);

        EnsureNodeEntryRecorded(in ctx);

        // A transition may trigger before reaching the waypoint. Detect arrival before routing back.
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var allowCrossFloorWalkThrough = node.DataId == 0u && !node.UseReturnSpell && IsCrossFloorOnlyCombat(in ctx);
        if (!ctx.IsBetweenAreas && !node.AllowInCombat && ctx.InCombat && !allowCrossFloorWalkThrough)
        {
            ResetInteractionAndTransitionAttemptTimers();
            return HoldForCombat(in ctx);
        }

        if (_node.TransitionSubmitted)
        {
            if (AnswerOpenDialog(in ctx, out var dialogFailure) && dialogFailure.HasValue)
                return dialogFailure.Value;
            return PollTransitionCompletion(in ctx, node);
        }

        if (_node.AwaitingYesNoConfirm)
            return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);

        // 支持转场节点自带前置路点（例如先绕过走廊拐角，再垂直步入传送区）；同帧推进避免拐角处插入空停帧。
        if (node.Waypoints.Count > 0)
        {
            for (var wpStep = 0; wpStep < MaxSameTickAdvances && _node.WaypointIndex < node.Waypoints.Count; wpStep++)
            {
                SkipPassedWaypoints(ctx.PlayerPosition, node);
                if (_node.WaypointIndex >= node.Waypoints.Count)
                    break;

                var wp = node.Waypoints[_node.WaypointIndex].ToVector3();
                if (IsWithin(ctx.PlayerPosition, wp, node.ToleranceYalms))
                {
                    _lastReachedAnchorPos = wp;
                    _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                    _node.WaypointIndex++;
                    ResetAutoSlopeSegmentState();
                    continue;
                }

                ApplyCombatState(active: false, suspendAutoTarget: true);
                SetState(DutyFlowState.RunningNode);
                var wpDistSq = HorizontalDistanceSquared(ctx.PlayerPosition, wp);
                var wpOrigin = ResolveWaypointSegmentOrigin(node, _node.WaypointIndex);
                return IssueMoveWithWatchdog(in ctx, wp, Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f), requestSprint: wpDistSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, wp, wpOrigin), allowOffMeshTransition: IsOffMeshWalkThroughTransition(node));
            }
        }

        var pos = node.Position.ToVector3();
        DutyFlowActor actor = default;
        var hasActor = node.DataId != 0u
            && TryFindInteractTarget(in ctx, node.DataId, node.InteractableKind, pos, node.SearchRadiusYalms, out actor);
        var targetPos = hasActor ? actor.Position : pos;
        // 无 DataId 的步行踩点转场需要走到更贴近触发中心的位置（<= 0.5y），避免停在触发圈外空等超时。
        var arrivalTolerance = node.DataId == 0u
            ? MathF.Min(node.ToleranceYalms, WalkThroughTransitionToleranceYalms)
            : ResolveInteractApproachDistance(node.MaxInteractDistanceYalms, in actor, hasActor);
        if (!IsWithin(ctx.PlayerPosition, targetPos, arrivalTolerance))
        {
            if (!_node.HasDirectMoveApproachOrigin)
            {
                _node.HasDirectMoveApproachOrigin = true;
                _node.DirectMoveApproachOriginPos = ctx.PlayerPosition;
            }
            _node.InteractApproached = true;
            _node.InteractSettled = false;
            _node.InteractSettleUntilSec = float.NegativeInfinity;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            SetState(DutyFlowState.RunningNode);
            var distSq = HorizontalDistanceSquared(ctx.PlayerPosition, targetPos);
            var stopDist = node.DataId == 0u
                ? arrivalTolerance * StopDistanceFactor
                : Math.Clamp(arrivalTolerance * 0.75f, 0.45f, 3.8f);
            var transSegOrigin = ResolveWaypointSegmentOrigin(node, node.Waypoints.Count);
            return IssueMoveWithWatchdog(
                in ctx,
                targetPos,
                stopDist,
                requestSprint: distSq >= SprintRequestDistanceYalms * SprintRequestDistanceYalms,
                bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, targetPos, transSegOrigin),
                allowOffMeshTransition: IsOffMeshWalkThroughTransition(node));
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (node.DataId != 0u)
        {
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

            if (!hasActor || actor.GameObjectId == 0UL)
                return WaitForTransitionStart(in ctx, node, $"transition DataId={node.DataId} is not available");

            _node.ActiveInteractGameObjectId = actor.GameObjectId;
            _node.ActiveInteractDataId = actor.DataId;
            if (float.IsNegativeInfinity(_node.InteractStartSec))
                _node.InteractStartSec = ctx.NowSec;

            if ((ctx.NowSec - _node.LastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
                return WaitForTransitionStart(in ctx, node, "transition interact throttle");

            _node.LastInteractAttemptSec = ctx.NowSec;
            CapturePreInteractTransitionOrigin(in ctx);
            SetState(DutyFlowState.Interacting);
            var res = _port.TryInteract(actor.GameObjectId, actor.DataId, node.InteractableKind);
            if (res.IsWaiting)
                return WaitForTransitionStart(in ctx, node, res.Reason);
            if (res.IsFailed)
                return Fail(DutyFlowFailureReason.TransitionTimeout, res.Reason, abortDuty: false);

            if (node.RequiresYesNo || ctx.IsYesNoOpen)
            {
                _node.AwaitingYesNoConfirm = true;
                return PollYesNoConfirmation(in ctx, node, beginTransitionOnConfirm: true);
            }
        }

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    /// <summary>使用返回并等待落地；战斗中先清怪，读条被打断会重试，始终用不了且写明落点时改为步行。</summary>
    private DutyFlowStepResult ExecuteReturn(in DutyFlowContext ctx, DutyFlowNode node)
    {
        EnsureNodeEntryRecorded(in ctx);

        var destination = node.ExpectedDestination?.ToVector3();
        if (destination is { } walkTarget
            && (_node.WalkInsteadOfReturn || !_port.Capabilities.HasFlag(DutyFlowCapabilities.UseReturn)))
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            return WalkToTransitionDestination(in ctx, node, walkTarget);
        }

        // 未经弹窗确认或重试间隙提前完成传送落地时优先识别位移/切区，避免无 ExpectedDestination 时持续重复返回。
        if (!ctx.IsBetweenAreas && HasEarlyTransitionCompleted(in ctx, node))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (_node.TransitionSubmitted
            && (ctx.IsPlayerBusy
                || ctx.IsBetweenAreas
                || (ctx.NowSec - _node.LastInteractAttemptSec) < SubmittedInteractRetryIntervalSec
                || HasTransitioned(in ctx, node)))
        {
            // 读条期间不计入重试间隔，读条结束后仍未移动才说明被打断。
            if (ctx.IsPlayerBusy)
                _node.LastInteractAttemptSec = ctx.NowSec;
            return PollTransitionCompletion(in ctx, node);
        }

        _node.TransitionSubmitted = false;
        if (ctx.InCombat)
        {
            _node.ApproachStartSec = float.NegativeInfinity;
            _node.InteractSettled = false;
            _node.InteractSettleUntilSec = float.NegativeInfinity;
            return HoldForCombat(in ctx);
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (destination is { } landing && IsWithin(ctx.PlayerPosition, landing, MathF.Max(node.ToleranceYalms, 4f)))
        {
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        // 上一帧仍在宏观移动时先停步静置 0.25s 再施放返回，防止残余滑步惯性立即打断返回读条。
        if (!_node.InteractSettled && (ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _node.InteractSettled = true;
            _node.InteractSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!float.IsNegativeInfinity(_node.InteractSettleUntilSec) && ctx.NowSec < _node.InteractSettleUntilSec)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        _node.InteractSettleUntilSec = float.NegativeInfinity;

        if (float.IsNegativeInfinity(_node.ApproachStartSec))
            _node.ApproachStartSec = ctx.NowSec;
        if (destination is not null && (ctx.NowSec - _node.ApproachStartSec) >= node.TransitionTimeoutSec)
        {
            _node.WalkInsteadOfReturn = true;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if ((ctx.NowSec - _node.LastInteractAttemptSec) < DefaultInteractRetryIntervalSec)
            return WaitForTransitionStart(in ctx, node, "return is not ready");

        _node.LastInteractAttemptSec = ctx.NowSec;
        CapturePreInteractTransitionOrigin(in ctx);
        var result = _port.TryUseReturn();
        if (result.IsWaiting)
            return WaitForTransitionStart(in ctx, node, result.Reason);
        if (result.IsFailed)
            return Fail(DutyFlowFailureReason.TransitionTimeout, result.Reason, abortDuty: false);

        BeginTransitionWait(in ctx);
        return PollTransitionCompletion(in ctx, node);
    }

    private DutyFlowStepResult WalkToTransitionDestination(in DutyFlowContext ctx, DutyFlowNode node, Vector3 destination)
    {
        if (ctx.InCombat)
            return HoldForCombat(in ctx);

        var arrival = MathF.Max(node.ToleranceYalms, 4f);
        if (IsWithin(ctx.PlayerPosition, destination, arrival))
        {
            _lastReachedAnchorPos = destination;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        SetState(DutyFlowState.RunningNode);
        return IssueMoveWithWatchdog(in ctx, destination, arrival * StopDistanceFactor, requestSprint: true);
    }

    private DutyFlowStepResult WaitForTransitionStart(in DutyFlowContext ctx, DutyFlowNode node, string reason)
    {
        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (float.IsNegativeInfinity(_node.ApproachStartSec))
        {
            _node.ApproachStartSec = ctx.NowSec;
            _node.LastApproachTickSec = ctx.NowSec;
        }
        else if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.LastApproachTickSec) && float.IsFinite(ctx.NowSec))
                _node.ApproachStartSec += MathF.Max(0f, ctx.NowSec - _node.LastApproachTickSec);
            _node.LastApproachTickSec = ctx.NowSec;
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }
        else
        {
            _node.LastApproachTickSec = ctx.NowSec;
        }

        return (ctx.NowSec - _node.ApproachStartSec) >= node.TransitionTimeoutSec
            ? Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' could not start: {reason}", abortDuty: false)
            : BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private DutyFlowStepResult PollTransitionCompletion(in DutyFlowContext ctx, DutyFlowNode node)
    {
        SetState(DutyFlowState.WaitingTransition);

        if (PauseTransitionTimerIfLoadingOrCutscene(in ctx))
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (!ctx.IsBetweenAreas && HasTransitioned(in ctx, node))
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            _lastReachedAnchorPos = ctx.PlayerPosition;
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        var elapsed = ctx.NowSec - _node.TransitionStartSec;
        if (elapsed >= node.TransitionTimeoutSec)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return Fail(DutyFlowFailureReason.TransitionTimeout, $"Transition node '{node.Id}' timed out.", abortDuty: false);
        }

        // 启用绕过导航网格与定时直走的步行踩点转场：沿接近方向持续直走穿过传送触发面。
        var directWalkTransition = IsExplicitDirectWalk(node);
        if (node.DataId == 0u
            && !node.UseReturnSpell
            && directWalkTransition
            && node.DirectMoveDurationSec > 0f
            && elapsed < node.DirectMoveDurationSec)
        {
            var origin = node.Waypoints.Count > 0
                ? node.Waypoints[^1].ToVector3()
                : (_node.HasDirectMoveApproachOrigin
                    ? _node.DirectMoveApproachOriginPos
                    : (_node.HasNodeEntryPos ? _node.NodeEntryPos : _node.TransitionStartPos));
            var targetPos = node.Position.ToVector3();
            var dirXZ = new Vector2(targetPos.X - origin.X, targetPos.Z - origin.Z);
            if (dirXZ.LengthSquared() > 1e-4f)
            {
                var heading = Vector2.Normalize(dirXZ);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                var directMove = new DutyFlowMoveRequest(
                    IsActive: true,
                    TargetPosition: targetPos + new Vector3(heading.X * 10f, 0f, heading.Y * 10f),
                    StopDistanceYalms: 0.35f,
                    RequestSprint: false,
                    ShouldJump: false,
                    DeflectDirectionXZ: Vector2.Zero,
                    ShouldReplan: false,
                    BypassNavmesh: true,
                    DirectMoveDirectionXZ: heading,
                    AllowOffMeshTransition: true);
                return BuildResult(directMove, default, shouldAbort: false);
            }

            // 起点与目标重合（例如跳转/恢复直接落在节点上）时退回绕过导航的轻推移动，避免无声卡在原地。
            var fallbackTarget = ComputeWalkThroughNudgeTarget(node, ctx.PlayerPosition, elapsed);
            var fallbackDirXZ = new Vector2(fallbackTarget.X - ctx.PlayerPosition.X, fallbackTarget.Z - ctx.PlayerPosition.Z);
            var fallbackHeading = fallbackDirXZ.LengthSquared() > 1e-4f ? Vector2.Normalize(fallbackDirXZ) : Vector2.Zero;
            return IssueMoveWithWatchdog(
                in ctx,
                fallbackTarget,
                stopDist: 0.15f,
                requestSprint: false,
                bypassNavmesh: true,
                directMoveDirectionXZ: fallbackHeading,
                allowOffMeshTransition: true);
        }

        // 无 DataId 步行踩点转场若到位后超过 3 秒仍未进入过图读条，不再静止干等超时，重新贴近节点坐标并交替微步轻推。
        if (node.DataId == 0u && !node.UseReturnSpell && elapsed >= WalkThroughTransitionNudgeDelaySec)
        {
            var maxNudgeRadius = WalkThroughTransitionNudgeOffsetYalms + 0.5f;
            var isNearAnchor = HorizontalDistanceSquared(ctx.PlayerPosition, node.Position.ToVector3())
                <= maxNudgeRadius * maxNudgeRadius;
            var useDirectNudge = directWalkTransition || isNearAnchor;
            var nudgeTarget = ComputeWalkThroughNudgeTarget(node, ctx.PlayerPosition, elapsed);
            var nudgeDirXZ = new Vector2(nudgeTarget.X - ctx.PlayerPosition.X, nudgeTarget.Z - ctx.PlayerPosition.Z);
            var nudgeHeading = useDirectNudge && nudgeDirXZ.LengthSquared() > 1e-4f
                ? Vector2.Normalize(nudgeDirXZ)
                : Vector2.Zero;
            return IssueMoveWithWatchdog(
                in ctx,
                nudgeTarget,
                stopDist: 0.15f,
                requestSprint: false,
                bypassNavmesh: useDirectNudge,
                directMoveDirectionXZ: nudgeHeading,
                allowOffMeshTransition: useDirectNudge);
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool PauseTransitionTimerIfLoadingOrCutscene(in DutyFlowContext ctx)
    {
        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.LastTransitionTickSec) && float.IsFinite(ctx.NowSec))
                _node.TransitionStartSec += MathF.Max(0f, ctx.NowSec - _node.LastTransitionTickSec);
            _node.LastTransitionTickSec = ctx.NowSec;
            return true;
        }

        _node.LastTransitionTickSec = ctx.NowSec;
        return false;
    }

    private Vector3 ComputeWalkThroughNudgeTarget(DutyFlowNode node, Vector3 playerPos, float elapsed)
    {
        var anchor = node.Position.ToVector3();
        var maxNudgeRadius = WalkThroughTransitionNudgeOffsetYalms + 0.5f;
        if (HorizontalDistanceSquared(playerPos, anchor) > maxNudgeRadius * maxNudgeRadius)
            return anchor;

        var phase = (int)MathF.Floor((elapsed - WalkThroughTransitionNudgeDelaySec) / WalkThroughTransitionNudgeFlipIntervalSec);
        var approachOrigin = node.Waypoints.Count > 0
            ? node.Waypoints[^1].ToVector3()
            : (_node.HasNodeEntryPos ? _node.NodeEntryPos : anchor);
        var forward = new Vector2(anchor.X - approachOrigin.X, anchor.Z - approachOrigin.Z);
        if (forward.LengthSquared() < 1e-4f)
            forward = new Vector2(0f, 1f);
        else
            forward = Vector2.Normalize(forward);

        var right = new Vector2(-forward.Y, forward.X);
        // 经由中心零偏移中转，避免直接由 +right 跳到 -right（2.4y > 看门狗目标切换阈值 2.0y）引起无效重置。
        var offset = (phase % 6) switch
        {
            0 => forward * WalkThroughTransitionNudgeOffsetYalms,
            1 => Vector2.Zero,
            2 => right * WalkThroughTransitionNudgeOffsetYalms,
            3 => Vector2.Zero,
            4 => -right * WalkThroughTransitionNudgeOffsetYalms,
            _ => Vector2.Zero
        };
        return new Vector3(anchor.X + offset.X, anchor.Y, anchor.Z + offset.Y);
    }

    private void ResetInteractionAndTransitionAttemptTimers()
    {
        _node.AwaitingYesNoConfirm = false;
        _node.InteractApproached = false;
        _node.InteractSettled = false;
        _node.InteractSettleUntilSec = float.NegativeInfinity;
        _node.ApproachStartSec = float.NegativeInfinity;
        _node.LastApproachTickSec = float.NegativeInfinity;
        _node.InteractStartSec = float.NegativeInfinity;
        _node.InteractBusyStartSec = float.NegativeInfinity;
        _node.LastInteractAttemptSec = float.NegativeInfinity;
        _node.InteractTightenedApproachDistYalms = float.NaN;
        _node.InteractStepInStartSec = float.NegativeInfinity;
        _node.InteractStepInBlocked = false;
        _node.TransitionSubmitted = false;
        _node.TransitionStartSec = float.NegativeInfinity;
        _node.LastTransitionTickSec = float.NegativeInfinity;
        _node.HasPreTransitionOrigin = false;
        _node.PreTransitionOriginPos = Vector3.Zero;
        _node.PreTransitionOriginTerritoryId = 0u;
    }

    private bool HasTransitioned(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var territoryChanged = ctx.TerritoryId != 0u && _node.TransitionStartTerritoryId != 0u && ctx.TerritoryId != _node.TransitionStartTerritoryId;
        var isVerticalLift = IsVerticalLiftTransition(node);
        if (isVerticalLift && ctx.IsPlayerBusy)
            return false;

        var destHeightTol = isVerticalLift ? LiftDestinationHeightToleranceYalms : MaxArrivalHeightDeltaYalms;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithinHeight(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f), destHeightTol);

        // 垂直升降梯显式配置了预期落点时，严格按收紧高度容差确认已落底，防止悬空 5y 提前判到达绕过位移阈值。
        if (isVerticalLift && node.ExpectedDestination is not null)
            return territoryChanged || reachedDest;

        var displaced = Vector3.DistanceSquared(ctx.PlayerPosition, _node.TransitionStartPos)
            >= node.TransitionMinDisplacementYalms * node.TransitionMinDisplacementYalms;
        return territoryChanged || reachedDest || displaced;
    }

    private void CapturePreInteractTransitionOrigin(in DutyFlowContext ctx)
    {
        if (_node.HasPreTransitionOrigin)
            return;

        _node.HasPreTransitionOrigin = true;
        _node.PreTransitionOriginPos = ctx.PlayerPosition;
        _node.PreTransitionOriginTerritoryId = ctx.TerritoryId;
    }

    private void BeginTransitionWait(in DutyFlowContext ctx)
    {
        _node.TransitionSubmitted = true;
        if (float.IsNegativeInfinity(_node.TransitionStartSec))
            _node.TransitionStartSec = ctx.NowSec;
        _node.LastTransitionTickSec = ctx.NowSec;
        _node.LastInteractAttemptSec = ctx.NowSec;
        if (_node.HasPreTransitionOrigin)
        {
            _node.TransitionStartTerritoryId = _node.PreTransitionOriginTerritoryId;
            _node.TransitionStartPos = _node.PreTransitionOriginPos;
        }
        else
        {
            _node.TransitionStartTerritoryId = ctx.TerritoryId;
            _node.TransitionStartPos = ctx.PlayerPosition;
        }
        SetState(DutyFlowState.WaitingTransition);
    }

    private void EnsureNodeEntryRecorded(in DutyFlowContext ctx)
    {
        if (_node.HasNodeEntryPos)
            return;

        _node.HasNodeEntryPos = true;
        _node.NodeEntryPos = ctx.PlayerPosition;
        _node.NodeEntryTerritoryId = ctx.TerritoryId;
    }

    private bool HasEarlyTransitionCompleted(in DutyFlowContext ctx, DutyFlowNode node)
    {
        var isVerticalLift = IsVerticalLiftTransition(node);
        if (isVerticalLift && ctx.IsPlayerBusy)
            return false;

        var territoryChanged = _node.HasNodeEntryPos
            && ctx.TerritoryId != 0u
            && _node.NodeEntryTerritoryId != 0u
            && ctx.TerritoryId != _node.NodeEntryTerritoryId;
        var destHeightTol = isVerticalLift ? LiftDestinationHeightToleranceYalms : MaxArrivalHeightDeltaYalms;
        var reachedDest = node.ExpectedDestination is { } dest
            && IsWithinHeight(ctx.PlayerPosition, dest.ToVector3(), MathF.Max(node.ToleranceYalms, 4f), destHeightTol);
        if (isVerticalLift && node.ExpectedDestination is not null)
            return territoryChanged || reachedDest;

        // 跨楼层/副地图转场：玩家海拔已离开本节点所在楼层超过 CrossFloorDeltaYalms 且落在 ExpectedDestination 所在楼层，
        // 即使实际落点偏离配置的 ExpectedDestination 较远或处于斜坡低处（如 974 trans_18 / 1314 trans_5），也须立即确认转场完成。
        var landedOnDestinationFloor = node.ExpectedDestination is { } floorDest
            && IsLandedOnCrossFloorTransitionDestination(ctx.PlayerPosition, node.Position.ToVector3(), floorDest.ToVector3());

        var minDisp = MathF.Max(node.TransitionMinDisplacementYalms, 12f);
        var minDispSq = minDisp * minDisp;
        var displacedAfterBetweenAreas = _node.SawBetweenAreasOnNode
            && _node.HasNodeEntryPos
            && (Vector3.DistanceSquared(ctx.PlayerPosition, _node.NodeEntryPos) >= minDispSq
                || MathF.Abs(ctx.PlayerPosition.Y - _node.NodeEntryPos.Y) > CrossFloorDeltaYalms);
        var singleTickJump = !ctx.WasMacroTeleportedLastFrame
            && _node.HasLastNodePlayerPos
            && (MathF.Abs(ctx.PlayerPosition.Y - _node.LastNodePlayerPos.Y) > CrossFloorDeltaYalms
                || Vector3.DistanceSquared(ctx.PlayerPosition, _node.LastNodePlayerPos) >= minDispSq)
            && (node.ExpectedDestination is null || reachedDest || landedOnDestinationFloor);
        return territoryChanged || reachedDest || landedOnDestinationFloor || displacedAfterBetweenAreas || singleTickJump;
    }

    private static bool IsLandedOnCrossFloorTransitionDestination(Vector3 playerPos, Vector3 transPos, Vector3 destPos)
    {
        var floorSpanY = MathF.Abs(transPos.Y - destPos.Y);
        if (floorSpanY <= CrossFloorDeltaYalms)
            return false;

        if (MathF.Abs(playerPos.Y - transPos.Y) <= CrossFloorDeltaYalms)
            return false;

        var destFloorTolY = Math.Clamp(floorSpanY * 0.45f, MaxArrivalHeightDeltaYalms, CrossFloorDeltaYalms);
        return MathF.Abs(playerPos.Y - destPos.Y) <= destFloorTolY;
    }

    private static bool IsVerticalLiftTransition(DutyFlowNode node) =>
        node.InteractableKind == DutyInteractableKind.Lift
        || ((node.Kind == DutyFlowNodeKind.Interactable || node.DataId != 0u)
            && node.ExpectedDestination is { } dest
            && MathF.Abs(dest.Y - node.Position.Y) >= CrossFloorDeltaYalms
            && HorizontalDistanceSquared(node.Position.ToVector3(), dest.ToVector3()) <= 16f);
}
