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
                targetPos = kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition && _node.WaypointIndex < totalWaypoints
                    ? node.Waypoints[_node.WaypointIndex].ToVector3()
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
            _node.WaypointIndex,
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
            _node.ActiveInteractGameObjectId,
            _node.ActiveInteractDataId,
            _node.InteractSubmitted,
            _node.AwaitingYesNoConfirm,
            _node.BossEngaged,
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
        if (_node.SetPosPullNpcActive)
            return (DutyFlowWaitPhase.SetPosPullNpc, Elapsed(_node.SetPosPullNpcStartSec, nowSec), SetPosPullNpcTimeoutSec);
        if (node.Kind == DutyFlowNodeKind.Script && !float.IsNegativeInfinity(_node.ScriptStartSec))
        {
            var evalScriptNow = !float.IsNegativeInfinity(_node.ScriptCombatHoldSinceSec) ? _node.ScriptCombatHoldSinceSec : nowSec;
            return (DutyFlowWaitPhase.ScriptExecution, Elapsed(_node.ScriptStartSec, evalScriptNow), node.ScriptTimeoutSec);
        }
        if (_node.AwaitingYesNoConfirm)
            return (DutyFlowWaitPhase.YesNoConfirm, Elapsed(_node.InteractStartSec, nowSec), node.InteractTimeoutSec);
        if (_node.InteractSubmitted && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractCompletion, Elapsed(_node.InteractStartSec, nowSec), node.InteractTimeoutSec);
        if (!float.IsNegativeInfinity(_node.InteractStartSec) && node.Kind == DutyFlowNodeKind.Interactable)
            return (DutyFlowWaitPhase.InteractTarget, Elapsed(_node.InteractStartSec, nowSec), node.InteractTimeoutSec);
        if (_node.TransitionSubmitted)
            return (DutyFlowWaitPhase.TransitionPoll, Elapsed(_node.TransitionStartSec, nowSec), node.TransitionTimeoutSec);
        if (!float.IsNegativeInfinity(_node.ApproachStartSec) && node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition)
            return (DutyFlowWaitPhase.TransitionStart, Elapsed(_node.ApproachStartSec, nowSec), node.TransitionTimeoutSec);
        if (!float.IsNegativeInfinity(_node.BossGoneSinceSec))
            return (DutyFlowWaitPhase.BossGoneConfirm, Elapsed(_node.BossGoneSinceSec, nowSec), BossGoneConfirmSec);
        if (!float.IsNegativeInfinity(_node.WaitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossGather, Elapsed(_node.WaitStartSec, nowSec), node.WaitTimeoutSec);
        if (!float.IsNegativeInfinity(_node.EngageWaitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, Elapsed(_node.EngageWaitStartSec, nowSec), BossEngageTimeoutSec);
        if (!float.IsNegativeInfinity(_node.NpcTankWaitStartSec) && node.Kind == DutyFlowNodeKind.BossArena)
            return (DutyFlowWaitPhase.BossEngage, Elapsed(_node.NpcTankWaitStartSec, nowSec), NpcTankEngageWaitTimeoutSec);
        if (!float.IsNegativeInfinity(_node.HealerWaitStartSec))
            return (DutyFlowWaitPhase.HealerWait, Elapsed(_node.HealerWaitStartSec, nowSec), HealerWaitTimeoutSec);
        if (!float.IsNegativeInfinity(_node.EngageWaitStartSec))
            return (DutyFlowWaitPhase.PullEngage, Elapsed(_node.EngageWaitStartSec, nowSec), PullEngageTimeoutSec);
        if (!float.IsNegativeInfinity(_node.WaitStartSec) && node.Kind == DutyFlowNodeKind.Wait)
            return (DutyFlowWaitPhase.WaitNode, Elapsed(_node.WaitStartSec, nowSec), node.WaitTimeoutSec);
        return (DutyFlowWaitPhase.None, 0f, 0f);
    }

    private static float Elapsed(float startSec, float nowSec) =>
        float.IsNegativeInfinity(startSec) || !float.IsFinite(startSec) || !float.IsFinite(nowSec)
            ? 0f
            : MathF.Max(0f, nowSec - startSec);
}
