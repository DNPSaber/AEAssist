using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    /// <summary>生成当前帧零墙钟只读调试快照。</summary>
    public DutyFlowDebugSnapshot GetDebugSnapshot(Vector3 playerPos, float nowSec)
    {
        var nodeId = string.Empty;
        var nodeLabel = string.Empty;
        var kind = DutyFlowNodeKind.PullAnchor;
        var nextNodeId = string.Empty;
        var total = 0;
        var totalWaypoints = 0;
        var targetPos = playerPos;
        var tolerance = 0f;
        var waitCond = DutyFlowWaitCondition.None;

        if (_document is not null)
        {
            total = _document.Nodes.Count;
            if ((uint)_nodeIndex < (uint)total)
            {
                var node = _document.Nodes[_nodeIndex];
                nodeId = node.Id;
                nodeLabel = node.Label ?? string.Empty;
                kind = node.Kind;
                nextNodeId = node.NextNodeId ?? string.Empty;
                totalWaypoints = node.Waypoints.Count;
                tolerance = node.ToleranceYalms;
                waitCond = node.WaitCondition;
                targetPos = kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition or DutyFlowNodeKind.BossArena && _node.Pull.WaypointIndex < totalWaypoints
                    ? node.Waypoints[_node.Pull.WaypointIndex].ToVector3()
                    : node.Position.ToVector3();
            }
        }

        var dx = playerPos.X - targetPos.X;
        var dy = playerPos.Y - targetPos.Y;
        var dz = playerPos.Z - targetPos.Z;
        var horizDist = MathF.Sqrt((dx * dx) + (dz * dz));
        var dist3D = MathF.Sqrt((dx * dx) + (dy * dy) + (dz * dz));
        var evalNow = _isPaused && float.IsFinite(_pausedAtSec) ? _pausedAtSec : nowSec;
        var (waitPhase, waitElapsed, waitTimeout) = ResolveWaitTelemetry(evalNow);
        var waitRemaining = waitTimeout > 0f ? MathF.Max(0f, waitTimeout - waitElapsed) : 0f;

        return new DutyFlowDebugSnapshot(
            _state,
            _isPaused,
            _nodeIndex,
            total,
            nodeId,
            nodeLabel,
            kind,
            nextNodeId,
            _node.Pull.WaypointIndex,
            totalWaypoints,
            targetPos,
            dist3D,
            horizDist,
            dy,
            tolerance,
            waitCond,
            waitPhase,
            waitElapsed,
            waitTimeout,
            waitRemaining,
            _node.Interact.ActiveGameObjectId,
            _node.Interact.ActiveDataId,
            _node.Interact.Submitted,
            _node.Interact.AwaitingYesNoConfirm,
            _node.Boss.Engaged,
            _recoveringFromDeath,
            _lastCombatActive,
            _lastSuspendAutoTarget,
            _failureReason,
            _failureDetail,
            _watchdog.GetSnapshot(evalNow))
        {
            LastReachedCheckpointNodeIndex = LastReachedCheckpointNodeIndex,
            LastPreDeathNodeIndex = LastPreDeathNodeIndex
        };
    }

    private (DutyFlowWaitPhase Phase, float ElapsedSec, float TimeoutSec) ResolveWaitTelemetry(float nowSec)
    {
        if (_document is null || (uint)_nodeIndex >= (uint)_document.Nodes.Count)
            return (DutyFlowWaitPhase.None, 0f, 0f);

        var node = _document.Nodes[_nodeIndex];
        if (_recoveringFromDeath)
            return (DutyFlowWaitPhase.DeathRecovery, 0f, 0f);
        if (_node.SetPosPull.IsHoverActive)
            return (DutyFlowWaitPhase.SetPosPullNpc, _node.SetPosPull.HoverTimer.Elapsed(nowSec), SetPosPullNpcTimeoutSec);
        if (node.Kind == DutyFlowNodeKind.Script && _node.Script.ExecutionTimer.IsRunning)
            return (DutyFlowWaitPhase.ScriptExecution, _node.Script.ExecutionTimer.Elapsed(nowSec), node.ScriptTimeoutSec);
        if (_node.Interact.AwaitingYesNoConfirm)
            return (DutyFlowWaitPhase.YesNoConfirm, _node.Interact.StartTimer.Elapsed(nowSec), node.InteractTimeoutSec);
        if (_node.Interact.Submitted && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractCompletion, _node.Interact.StartTimer.Elapsed(nowSec), node.InteractTimeoutSec);
        if (_node.Interact.StartTimer.IsRunning && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractTarget, _node.Interact.StartTimer.Elapsed(nowSec), node.InteractTimeoutSec);
        if (_node.Transition.Submitted)
            return (DutyFlowWaitPhase.TransitionPoll, _node.Transition.TransitionTimer.Elapsed(nowSec), node.TransitionTimeoutSec);
        if (_node.Transition.ApproachTimer.IsRunning && node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition)
            return (DutyFlowWaitPhase.TransitionStart, _node.Transition.ApproachTimer.Elapsed(nowSec), node.TransitionTimeoutSec);
        if (_node.Boss.GoneTimer.IsRunning)
            return (DutyFlowWaitPhase.BossGoneConfirm, _node.Boss.GoneTimer.Elapsed(nowSec), BossGoneConfirmSec);
        if (_node.Boss.GatherWaitTimer.IsRunning && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossGather, _node.Boss.GatherWaitTimer.Elapsed(nowSec), node.WaitTimeoutSec);
        if (_node.Boss.EngageWaitTimer.IsRunning && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, _node.Boss.EngageWaitTimer.Elapsed(nowSec), BossEngageTimeoutSec);
        if (_node.Boss.NpcTankWaitTimer.IsRunning && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, _node.Boss.NpcTankWaitTimer.Elapsed(nowSec), NpcTankEngageWaitTimeoutSec);
        if (_node.Pull.HealerWaitTimer.IsRunning)
            return (DutyFlowWaitPhase.HealerWait, _node.Pull.HealerWaitTimer.Elapsed(nowSec), HealerWaitTimeoutSec);
        if (_node.Pull.EngageWaitTimer.IsRunning)
            return (DutyFlowWaitPhase.PullEngage, _node.Pull.EngageWaitTimer.Elapsed(nowSec), PullEngageTimeoutSec);
        if (_node.WaitTimer.IsRunning && node.Kind == DutyFlowNodeKind.Wait)
            return (DutyFlowWaitPhase.WaitNode, _node.WaitTimer.Elapsed(nowSec), node.WaitTimeoutSec);
        return (DutyFlowWaitPhase.None, 0f, 0f);
    }
}
