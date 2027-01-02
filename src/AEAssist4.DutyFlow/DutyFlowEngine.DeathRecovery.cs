using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private bool _recoveringFromDeath;
    private Vector3? _lastReachedAnchorPos;

    private bool _usingRecoveryShortcut;
    private ulong _recoveryShortcutObjectId;
    private Vector3 _recoveryShortcutStartPos;
    private float _recoveryShortcutStartSec = float.NegativeInfinity;
    private float _recoveryShortcutBusyStartSec = float.NegativeInfinity;
    private float _recoveryShortcutLastTickSec = float.NegativeInfinity;
    private bool _recoveryShortcutSubmitted;
    private bool _recoveryShortcutApproached;
    private bool _recoveryShortcutSettled;
    private float _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
    private float _recoveryShortcutLastInteractSec = float.NegativeInfinity;
    private bool _recoveryShortcutSawBetweenAreas;

    private float _nextReviveAttemptSec = float.NegativeInfinity;

    private bool TryHandleDeathRecovery(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        if (ctx.IsDead)
        {
            if (!_recoveringFromDeath)
            {
                BeginDeathRecovery();
                ResetChestSearch(clearHistory: false);
                ResetNodeProgressAfterDeath();
            }
            ResetRecoveryShortcutState();
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

            if (ctx.IsRevivePromptOpen)
                TryConfirmReviveThrottled(ctx.NowSec);

            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        _nextReviveAttemptSec = float.NegativeInfinity;

        if (!_recoveringFromDeath)
        {
            result = default;
            return false;
        }

        if (_usingRecoveryShortcut)
            return ExecuteRecoveryShortcut(in ctx, out result);

        if (ctx.IsBetweenAreas || ctx.IsCutscene || !DutyFlowVector3.FromVector3(ctx.PlayerPosition).IsFinite)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (_lastReachedAnchorPos is not { } returnPos)
        {
            _recoveringFromDeath = false;
            result = default;
            return false;
        }

        // 原地被复活且战斗仍在继续时，直接回到节点逻辑，不先跑回上一个锚点。
        if (ctx.InCombat || IsWithin(ctx.PlayerPosition, returnPos, DeathReturnArrivalYalms))
        {
            _recoveringFromDeath = false;
            _node.Pull.WaypointIndex = _preDeathWaypointIndex;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            result = default;
            return false;
        }

        var outsideSection = !IsWithin(ctx.PlayerPosition, returnPos, DeathSameSectionMaxDistanceYalms);
        if (outsideSection || LastReachedCheckpointNodeIndex >= 0)
        {
            // Ordinary forward portals share the shortcut actor kind.
            if (!IsAtRecoveryCheckpoint(ctx.PlayerPosition)
                && TryFindLiveRecoveryShortcut(in ctx, entranceOnly: !outsideSection, out var shortcutActor))
            {
                _usingRecoveryShortcut = true;
                _recoveryShortcutObjectId = shortcutActor.GameObjectId;
                _recoveryShortcutStartPos = ctx.PlayerPosition;
                _recoveryShortcutStartSec = ctx.NowSec;
                _recoveryShortcutBusyStartSec = float.NegativeInfinity;
                _recoveryShortcutLastTickSec = ctx.NowSec;
                return ExecuteRecoveryShortcut(in ctx, out result);
            }

            return ReanchorAfterDeath(in ctx, out result);
        }

        SetState(DutyFlowState.RunningNode);
        result = IssueMoveWithWatchdog(in ctx, returnPos, DeathReturnArrivalYalms * 0.8f, requestSprint: true);
        return true;
    }

    private bool ExecuteRecoveryShortcut(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        if (ctx.InCombat)
        {
            ResetRecoveryShortcutState();
            return ReanchorAfterDeath(in ctx, out result);
        }

        // 宿主可能只在两次流程更新之间观察到切图。只有提交捷径后的切图才属于本次传送。
        if (_recoveryShortcutSubmitted && (ctx.IsBetweenAreas || ctx.SawBetweenAreas))
            _recoveryShortcutSawBetweenAreas = true;

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
                _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);
            _recoveryShortcutLastTickSec = ctx.NowSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (ctx.IsPlayerBusy)
        {
            if (float.IsNegativeInfinity(_recoveryShortcutBusyStartSec))
                _recoveryShortcutBusyStartSec = ctx.NowSec;

            var busyLimit = MathF.Max(RecoveryShortcutTimeoutSec, InteractBusyTimeoutMinSec);
            if ((ctx.NowSec - _recoveryShortcutBusyStartSec) >= busyLimit)
            {
                ResetRecoveryShortcutState();
                return ReanchorAfterDeath(in ctx, out result);
            }

            if (!float.IsNegativeInfinity(_recoveryShortcutLastTickSec) && float.IsFinite(ctx.NowSec))
                _recoveryShortcutStartSec += MathF.Max(0f, ctx.NowSec - _recoveryShortcutLastTickSec);
        }
        else
        {
            _recoveryShortcutBusyStartSec = float.NegativeInfinity;
        }

        _recoveryShortcutLastTickSec = ctx.NowSec;

        // 切图结束时坐标可能仍在入口。只用提交交互后的实际位移确认落地，避免按旧坐标重选入口节点。
        var displacementSq = Vector3.DistanceSquared(ctx.PlayerPosition, _recoveryShortcutStartPos);
        var displaced = _recoveryShortcutSubmitted && float.IsFinite(displacementSq)
            && (displacementSq >= 12f * 12f
                || MathF.Abs(ctx.PlayerPosition.Y - _recoveryShortcutStartPos.Y) > MaxArrivalHeightDeltaYalms);
        if (displaced)
        {
            ResetRecoveryShortcutState();
            return ReanchorAfterDeath(in ctx, out result, landedViaShortcut: true);
        }

        var hasLiveActor = TryFindActor(in ctx, _recoveryShortcutObjectId, out var actor) && actor.IsInteractable;
        var isApproachingFarShortcut = !_recoveryShortcutSubmitted
            && hasLiveActor
            && (_recoveryShortcutApproached || !IsWithin(ctx.PlayerPosition, actor.Position, RecoveryShortcutInteractDistYalms));
        var effectiveTimeout = isApproachingFarShortcut ? RecoveryShortcutApproachTimeoutSec : RecoveryShortcutTimeoutSec;
        if ((ctx.NowSec - _recoveryShortcutStartSec) >= effectiveTimeout)
        {
            ResetRecoveryShortcutState();
            return ReanchorAfterDeath(in ctx, out result);
        }

        // 等待落地期间沿用交互超时，不再靠近或重复点击旧场景中的捷径。
        if (_recoveryShortcutSawBetweenAreas)
        {
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (ctx.IsYesNoOpen)
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            if (!_node.Interact.DialogStepTimer.IsRunning || _node.Interact.DialogStepTimer.HasElapsed(ctx.NowSec, DialogStepIntervalSec))
            {
                _node.Interact.DialogStepTimer.Start(ctx.NowSec);
                var confirmRes = _port.TryConfirmSelectYesNo(accept: true);
                if (confirmRes.IsFailed)
                {
                    ResetRecoveryShortcutState();
                    return ReanchorAfterDeath(in ctx, out result);
                }
            }
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (!hasLiveActor)
        {
            if (!_recoveryShortcutSubmitted)
            {
                ResetRecoveryShortcutState();
                return ReanchorAfterDeath(in ctx, out result);
            }

            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        var recoveryInteractDist = ResolveInteractApproachDistance(RecoveryShortcutInteractDistYalms, in actor, hasActor: true);
        ApplyCombatState(active: false, suspendAutoTarget: true);
        if (!IsWithin(ctx.PlayerPosition, actor.Position, recoveryInteractDist))
        {
            _recoveryShortcutApproached = true;
            _recoveryShortcutSettled = false;
            _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
            SetState(DutyFlowState.RunningNode);
            var stopDist = Math.Clamp(recoveryInteractDist * 0.75f, 0.45f, 3.8f);
            result = IssueMoveWithWatchdog(in ctx, actor.Position, stopDist, requestSprint: true);
            return true;
        }

        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        if (!_recoveryShortcutSettled && (_recoveryShortcutApproached || ctx.WasMacroMovingLastFrame || _emittedMoveRequestLastTick))
        {
            _recoveryShortcutApproached = false;
            _recoveryShortcutSettled = true;
            _recoveryShortcutSettleUntilSec = ctx.NowSec + InteractStopSettleSec;
            // 仅在首次提交交互前重置交互等待计时，防止提交后因位置抖动离开又回到 3.5y 内而无限续命。
            if (!_recoveryShortcutSubmitted)
                _recoveryShortcutStartSec = ctx.NowSec;
            SetState(DutyFlowState.Interacting);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        if (!float.IsNegativeInfinity(_recoveryShortcutSettleUntilSec) && ctx.NowSec < _recoveryShortcutSettleUntilSec)
        {
            SetState(DutyFlowState.Interacting);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }
        _recoveryShortcutSettleUntilSec = float.NegativeInfinity;

        if (!ctx.IsPlayerBusy)
        {
            var retryInterval = _recoveryShortcutSubmitted ? SubmittedInteractRetryIntervalSec : DefaultInteractRetryIntervalSec;
            if ((ctx.NowSec - _recoveryShortcutLastInteractSec) >= retryInterval)
            {
                _recoveryShortcutLastInteractSec = ctx.NowSec;
                var res = _port.TryInteract(actor.GameObjectId, actor.DataId, DutyInteractableKind.Shortcut);
                if (res.IsFailed)
                {
                    ResetRecoveryShortcutState();
                    return ReanchorAfterDeath(in ctx, out result);
                }

                if (res.IsSucceeded)
                {
                    _recoveryShortcutSubmitted = true;
                    _recoveryShortcutStartPos = ctx.PlayerPosition;
                }
            }
        }

        SetState(_recoveryShortcutSubmitted ? DutyFlowState.WaitingTransition : DutyFlowState.Interacting);
        result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        return true;
    }

    private bool ReanchorAfterDeath(in DutyFlowContext ctx, out DutyFlowStepResult result, bool landedViaShortcut = false)
    {
        var anchor = FindRecoveryAnchor(in ctx, landedViaShortcut);
        _recoveringFromDeath = false;
        if (anchor.RouteIndex < 0)
        {
            result = Fail(DutyFlowFailureReason.TransitionTimeout,
                "No previously travelled node is on the respawn floor.", abortDuty: false);
            return true;
        }

        var nodeIndex = _recoveryRoute[anchor.RouteIndex];
        if (nodeIndex != _nodeIndex)
        {
            ResetPerNodeState();
            EnterRouteNode(nodeIndex);
        }
        _node.Pull.WaypointIndex = anchor.WaypointIndex;
        _lastReachedAnchorPos = ctx.PlayerPosition;
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.RunningNode);
        result = default;
        return false;
    }

    private static bool TryFindLiveRecoveryShortcut(in DutyFlowContext ctx, bool entranceOnly, out DutyFlowActor found)
    {
        var span = ctx.NearbyActors.Span;
        var maxDistSq = RecoveryShortcutSearchRadiusYalms * RecoveryShortcutSearchRadiusYalms;
        var entranceMaxDistSq = EntranceShortcutRecoverySearchRadiusYalms * EntranceShortcutRecoverySearchRadiusYalms;
        var bestDistSq = float.MaxValue;
        var hasFound = false;
        var bestEntranceDistSq = float.MaxValue;
        var hasEntranceFallback = false;
        DutyFlowActor entranceFallback = default;
        found = default;

        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var actor = ref span[i];
            if (actor.Kind != DutyFlowActorKind.Shortcut
                || !actor.IsInteractable
                || actor.GameObjectId == 0UL
                || actor.DataId == DungeonExitPointDataId
                || (entranceOnly && actor.DataId != DungeonEntranceShortcutDataId))
            {
                continue;
            }

            var deltaY = MathF.Abs(ctx.PlayerPosition.Y - actor.Position.Y);
            var dSq = HorizontalDistanceSquared(ctx.PlayerPosition, actor.Position);
            if (deltaY <= MaxArrivalHeightDeltaYalms && dSq <= maxDistSq && dSq < bestDistSq)
            {
                bestDistSq = dSq;
                found = actor;
                hasFound = true;
                continue;
            }

            if (actor.DataId == DungeonEntranceShortcutDataId
                && deltaY <= EntranceShortcutRecoveryMaxHeightDeltaYalms
                && dSq <= entranceMaxDistSq
                && dSq < bestEntranceDistSq)
            {
                bestEntranceDistSq = dSq;
                entranceFallback = actor;
                hasEntranceFallback = true;
            }
        }

        if (hasFound)
            return true;

        if (hasEntranceFallback)
        {
            found = entranceFallback;
            return true;
        }

        return false;
    }

    private void TryConfirmReviveThrottled(float nowSec)
    {
        if (!float.IsNegativeInfinity(_nextReviveAttemptSec) && nowSec < _nextReviveAttemptSec)
            return;

        _nextReviveAttemptSec = nowSec + DialogStepIntervalSec;
        _port.TryConfirmRevive();
    }

    /// <summary>
    /// 玩家阵亡后必须重新到达并确认。已知首领 DataId（配置值或战斗中动态捕获值）时保留“曾开打”标记：
    /// 队友可能已击杀，到场后仍会核对首领是否存活；无任何可核对 DataId 时只能要求重新开打。
    /// </summary>
    private void ResetNodeProgressAfterDeath()
    {
        var preservedBossId = _node.Boss.ObservedDataId;
        var hasKnownBossId = (_document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count && _document.Nodes[_nodeIndex].PrimaryBossDataId != 0u)
            || preservedBossId != 0u;
        var keepEngaged = _node.Boss.Engaged && hasKnownBossId;
        ResetActiveScripts();
        ResetPerNodeState();
        _node.Boss.Engaged = keepEngaged;
        if (keepEngaged)
            _node.Boss.ObservedDataId = preservedBossId;
    }

    private void ResetRecoveryShortcutState()
    {
        _usingRecoveryShortcut = false;
        _recoveryShortcutObjectId = 0UL;
        _recoveryShortcutStartPos = Vector3.Zero;
        _recoveryShortcutStartSec = float.NegativeInfinity;
        _recoveryShortcutBusyStartSec = float.NegativeInfinity;
        _recoveryShortcutLastTickSec = float.NegativeInfinity;
        _recoveryShortcutSubmitted = false;
        _recoveryShortcutApproached = false;
        _recoveryShortcutSettled = false;
        _recoveryShortcutSettleUntilSec = float.NegativeInfinity;
        _recoveryShortcutLastInteractSec = float.NegativeInfinity;
        _recoveryShortcutSawBetweenAreas = false;
    }
}
