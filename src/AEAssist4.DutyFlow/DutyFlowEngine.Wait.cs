using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult ExecuteWait(in DutyFlowContext ctx, DutyFlowNode node)
    {
        if (node.IgnoreCombat)
        {
            ApplyCombatState(active: false, suspendAutoTarget: true);
        }
        else
        {
            ApplyCombatState(
                active: node.WaitCondition == DutyFlowWaitCondition.InCombat
                    || (node.WaitCondition == DutyFlowWaitCondition.OutOfCombat && ctx.InCombat),
                suspendAutoTarget: false);
        }

        var pos = node.Position.ToVector3();
        if (!_node.ArrivedAtNode && !IsWithin(ctx.PlayerPosition, pos, node.ToleranceYalms))
        {
            SetState(DutyFlowState.RunningNode);
            return IssueMoveWithWatchdog(in ctx, pos, node.ToleranceYalms * StopDistanceFactor, requestSprint: false, bypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, pos));
        }

        if (!_node.ArrivedAtNode)
        {
            _node.ArrivedAtNode = true;
            _lastReachedAnchorPos = pos;
            _node.WaitStartSec = ctx.NowSec;
            _node.WaitStartTerritoryId = ctx.TerritoryId;
        }

        SetState(DutyFlowState.WaitingTransition);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);

        if (PauseWaitTimerIfLoadingOrCutscene(in ctx))
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);

        if (_node.WaitStartTerritoryId == 0u && ctx.TerritoryId != 0u)
            _node.WaitStartTerritoryId = ctx.TerritoryId;

        var elapsed = ctx.NowSec - _node.WaitStartSec;
        var satisfied = node.WaitCondition switch
        {
            DutyFlowWaitCondition.None => elapsed >= node.WaitTimeoutSec,
            DutyFlowWaitCondition.PartyGathered => ArePartyMembersWithin(
                in ctx,
                node.WaitThreshold > 0f ? node.WaitThreshold : node.PartyGatherDistanceYalms,
                checkHeight: node.HoldPositionDuringWait),
            DutyFlowWaitCondition.OutOfCombat => !ctx.InCombat,
            DutyFlowWaitCondition.AreaChanged => ctx.TerritoryId != 0u && _node.WaitStartTerritoryId != 0u && ctx.TerritoryId != _node.WaitStartTerritoryId && !ctx.IsBetweenAreas,
            DutyFlowWaitCondition.HealerMp => !TryGetHealer(in ctx, out var h) || h.MpRatio >= node.WaitThreshold,
            DutyFlowWaitCondition.DutyStarted => ctx.IsDutyStarted,
            DutyFlowWaitCondition.ManualSignal => ctx.ManualWaitSignal,
            DutyFlowWaitCondition.InCombat => ctx.InCombat,
            _ => false
        };

        if (satisfied)
        {
            AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec);
            return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
        }

        if (node.WaitCondition != DutyFlowWaitCondition.None && elapsed >= node.WaitTimeoutSec)
        {
            if (node.ContinueOnTimeout)
            {
                AdvanceToNextNode(node, ctx.PlayerPosition, ctx.NowSec, reached: false);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            }

            return Fail(DutyFlowFailureReason.WaitTimeout, $"Wait node '{node.Id}' timed out waiting for {node.WaitCondition}.", abortDuty: false);
        }

        if (node.HoldPositionDuringWait)
        {
            var holdStopDist = Math.Clamp(node.ToleranceYalms * StopDistanceFactor, 0.35f, 3.8f);
            var holdMove = new DutyFlowMoveRequest(
                IsActive: true,
                TargetPosition: pos,
                StopDistanceYalms: holdStopDist,
                RequestSprint: false,
                ShouldJump: false,
                DeflectDirectionXZ: Vector2.Zero,
                ShouldReplan: false,
                BypassNavmesh: ResolveBypassNavmesh(node, ctx.PlayerPosition, pos),
                HoldPosition: true);
            return BuildResult(holdMove, default, shouldAbort: false);
        }

        return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
    }

    private bool PauseWaitTimerIfLoadingOrCutscene(in DutyFlowContext ctx)
    {
        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.LastPauseTickSec))
            {
                var pauseDelta = MathF.Max(0f, ctx.NowSec - _node.LastPauseTickSec);
                Shift(ref _node.WaitStartSec, pauseDelta);
                Shift(ref _node.NpcTankWaitStartSec, pauseDelta);
            }
            _node.LastPauseTickSec = ctx.NowSec;
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            return true;
        }

        _node.LastPauseTickSec = float.NegativeInfinity;
        return false;
    }
}
