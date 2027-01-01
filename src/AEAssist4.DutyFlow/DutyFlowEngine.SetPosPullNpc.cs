using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    /// <summary>SetPos 模式自动高空拉取亲信 NPC 相对目标点的默认抬升高度（yalms）。</summary>
    public const float SetPosPullNpcHeightOffsetYalms = 60f;
    internal const float SetPosPullNpcTriggerDistanceYalms = 15f;
    internal const float SetPosPullNpcTransitTriggerDistanceYalms = 30f;
    internal const float SetPosPullNpcTriggerHeightYalms = 6f;
    internal const float SetPosPullNpcGatherRadiusYalms = 6f;
    internal const float SetPosPullNpcGatherHeightYalms = 6f;
    internal const float SetPosPullNpcPlayerArrivalRadiusYalms = 6f;
    internal const float SetPosPullNpcPlayerArrivalHeightYalms = 8f;
    internal const float SetPosPullNpcTimeoutSec = 10f;
    /// <summary>SetPos 高空拉取进战后的最大落地等待超时（秒）。</summary>
    public const float SetPosPullNpcLandingTimeoutSec = 3f;
    /// <summary>SetPos 模式到达 PullAnchor 终锚点后的最短地面同步观察窗（秒），等待服务器触发刷怪与亲信落地接敌。</summary>
    public const float SetPosPullNpcPostLandingSettleSec = 1.2f;
    /// <summary>SetPos 模式抵达关键中间路点后的短暂地面位置同步观察窗（秒），确保服务器收到地面坐标触发 EventRange 刷怪。</summary>
    public const float SetPosPullNpcWaypointSettleSec = 0.45f;
    /// <summary>SetPos 模式到达 PullAnchor 终锚点后若仍有亲信 NPC 尚在高空下落时的最大等待上限（秒）。</summary>
    public const float SetPosPullNpcPostLandingMaxWaitSec = 2.5f;
    private const float SetPosPullNpcWaypointSettleMinNextDistanceYalms = 5.0f;
    internal const float SetPosPullNpcElevatedNodeMinDeltaYalms = 30f;
    internal const float SetPosPullNpcSkyAbsoluteDeltaYalms = 100f;
    private const float SetPosPullNpcHostileSenseMinRadiusYalms = 18f;
    private const float SetPosPullNpcHoverStopDistanceYalms = 1.5f;

    private bool _documentHasManualSkyWait;

    /// <summary>当前活跃流程文档是否显式声明直接传送或自行编排了高空/集合等待（此时自动高空拉取亲信 NPC 旁路生效）。</summary>
    public bool IsSetPosPullNpcBypassedByDocument =>
        _document is not null && (_document.RequiresDirectTeleport || _documentHasManualSkyWait);

    private void ClearSetPosPullNpcLandingState()
    {
        _node.SetPosPullNpcPendingLanding = false;
        _node.SetPosPullNpcLandingTarget = Vector3.Zero;
        _node.SetPosPullNpcLandingStartSec = float.NegativeInfinity;
        _node.SetPosPullNpcLandingLastPauseTickSec = float.NegativeInfinity;
    }

    private void ClearSetPosPullNpcLandingIfLanded(Vector3 playerPos)
    {
        if (_node.SetPosPullNpcPendingLanding
            && !IsPlayerElevatedAboveSetPosPullNpcGround(playerPos, _node.SetPosPullNpcLandingTarget))
        {
            ClearSetPosPullNpcLandingState();
        }
    }

    private static bool IsPlayerElevatedAboveSetPosPullNpcGround(Vector3 playerPos, Vector3 groundTarget)
    {
        var deltaY = playerPos.Y - groundTarget.Y;
        if (deltaY <= MaxArrivalHeightDeltaYalms
            || deltaY > SetPosPullNpcHeightOffsetYalms + SetPosPullNpcPlayerArrivalHeightYalms + 12f)
        {
            return false;
        }

        var maxHoriz = SetPosPullNpcPlayerArrivalRadiusYalms + 6f;
        return HorizontalDistanceSquared(playerPos, groundTarget) <= maxHoriz * maxHoriz;
    }

    private bool IsPlayerWithinSetPosPullNpcHoverZone(Vector3 playerPos) =>
        _node.SetPosPullNpcActive
        && HorizontalDistanceSquared(playerPos, _node.SetPosPullNpcHoverPos) <= (SetPosPullNpcPlayerArrivalRadiusYalms + 6f) * (SetPosPullNpcPlayerArrivalRadiusYalms + 6f)
        && MathF.Abs(playerPos.Y - _node.SetPosPullNpcHoverPos.Y) <= SetPosPullNpcPlayerArrivalHeightYalms + 4f;

    private bool HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(Vector3 playerPos, Vector3 groundTarget)
    {
        if (!_node.SetPosPullNpcSawBetweenAreas)
            return false;

        if (IsPlayerWithinSetPosPullNpcHoverZone(playerPos))
            return false;

        return MathF.Abs(playerPos.Y - groundTarget.Y) > CrossFloorDeltaYalms
            || HorizontalDistanceSquared(playerPos, groundTarget) > 12f * 12f;
    }

    private bool IsWalkThroughTransitionApproachAnchor(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        if (node.Kind != DutyFlowNodeKind.PullAnchor || _document is null)
            return false;
        var nextIndex = ResolveNextIndex(node, _nodeIndex);
        if ((uint)nextIndex >= (uint)_document.Nodes.Count)
            return false;

        var nextNode = _document.Nodes[nextIndex];
        if (nextNode.Kind != DutyFlowNodeKind.Transition
            || nextNode.DataId != 0u
            || nextNode.UseReturnSpell
            || IsVerticalLiftTransition(nextNode))
        {
            return false;
        }

        var transPos = nextNode.Position.ToVector3();
        var approachRadius = MathF.Max(MathF.Max(node.ToleranceYalms, nextNode.ToleranceYalms), 6f);
        if (!IsWithinHeight(target, transPos, approachRadius, MaxArrivalHeightDeltaYalms))
            return false;

        return !HasHostileWithin(in ctx, target, MathF.Max(node.ClearRadiusYalms, SetPosPullNpcHostileSenseMinRadiusYalms));
    }

    private void CompleteSetPosPullNpc(int waypointIndex, bool armPendingLanding = false)
    {
        var groundTarget = _node.SetPosPullNpcGroundTarget;
        _node.SetPosPullNpcActive = false;
        _node.SetPosPullNpcWaypointIndex = -1;
        _node.SetPosPullNpcGroundTarget = Vector3.Zero;
        _node.SetPosPullNpcHoverPos = Vector3.Zero;
        _node.SetPosPullNpcStartSec = float.NegativeInfinity;
        _node.SetPosPullNpcLastPauseTickSec = float.NegativeInfinity;
        _node.SetPosPullNpcSawBetweenAreas = false;
        _node.SetPosPullNpcCompletedWaypointIndex = waypointIndex;
        if (armPendingLanding)
        {
            _node.SetPosPullNpcPendingLanding = true;
            _node.SetPosPullNpcLandingTarget = groundTarget;
            _node.SetPosPullNpcLandingStartSec = float.NegativeInfinity;
            _node.SetPosPullNpcLandingLastPauseTickSec = float.NegativeInfinity;
        }
        else
        {
            ClearSetPosPullNpcLandingState();
        }
    }

    private void AbortActiveSetPosPullNpcIfNeeded()
    {
        if (_node.SetPosPullNpcActive)
            CompleteSetPosPullNpc(_node.SetPosPullNpcWaypointIndex);
    }

    /// <summary>
    /// 高空拉取亲信 NPC 期间或刚结束尚未落回地面时若突然进战，必须先以 HoldPosition=false 立即 SetPos 落回原地面目标点，
    /// 再交还 CombatHold 与战斗走位；落地期间不产出非首领 CombatAnchor 且暂挂施法，防止 CombatPositioning 抢占或高空读条把玩家锁死在高空。
    /// </summary>
    private bool TryRunSetPosPullNpcCombatLanding(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        result = default;

        if ((_node.SetPosPullNpcActive || _node.SetPosPullNpcPendingLanding) && (ctx.IsBetweenAreas || ctx.SawBetweenAreas))
            _node.SetPosPullNpcSawBetweenAreas = true;

        if (_node.SetPosPullNpcActive)
        {
            var displacedAfterArea = !ctx.IsBetweenAreas
                && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPullNpcGroundTarget);
            CompleteSetPosPullNpc(_node.SetPosPullNpcWaypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead && !displacedAfterArea);
        }

        if (!_node.SetPosPullNpcPendingLanding)
            return false;

        if (!ctx.InDuty || ctx.IsDead)
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (!ctx.IsBetweenAreas && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPullNpcLandingTarget))
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (!IsPlayerElevatedAboveSetPosPullNpcGround(ctx.PlayerPosition, _node.SetPosPullNpcLandingTarget))
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.SetPosPullNpcLandingLastPauseTickSec)
                && float.IsFinite(ctx.NowSec)
                && ctx.NowSec > _node.SetPosPullNpcLandingLastPauseTickSec
                && !float.IsNegativeInfinity(_node.SetPosPullNpcLandingStartSec))
            {
                _node.SetPosPullNpcLandingStartSec += ctx.NowSec - _node.SetPosPullNpcLandingLastPauseTickSec;
            }
            _node.SetPosPullNpcLandingLastPauseTickSec = ctx.NowSec;
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        _node.SetPosPullNpcLandingLastPauseTickSec = float.NegativeInfinity;
        if (float.IsNegativeInfinity(_node.SetPosPullNpcLandingStartSec))
            _node.SetPosPullNpcLandingStartSec = ctx.NowSec;

        if ((ctx.NowSec - _node.SetPosPullNpcLandingStartSec) >= SetPosPullNpcLandingTimeoutSec)
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.RunningNode);
        var landMove = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: _node.SetPosPullNpcLandingTarget,
            StopDistanceYalms: SetPosPullNpcHoverStopDistanceYalms,
            RequestSprint: false,
            ShouldJump: false,
            DeflectDirectionXZ: Vector2.Zero,
            ShouldReplan: false,
            BypassNavmesh: true,
            HoldPosition: false);
        result = BuildResult(landMove, default, shouldAbort: false);
        return true;
    }

    /// <summary>
    /// 当前是否应旁路治疗等待：高空拉取进行中、等待落地、本路点刚完成高空拉取（落地前或刚落地）、
    /// 或玩家仍显著高于目标点（如刚结束高空等待尚未落回地面）时不得输出 MoveRequest.None 造成高空自由落体或 30s 假死。
    /// </summary>
    private bool ShouldBypassHealerWaitForSetPosPullNpc(in DutyFlowContext ctx, Vector3 target)
    {
        if (_node.SetPosPullNpcActive || _node.SetPosPullNpcPendingLanding)
            return true;

        if (_node.SetPosPullNpcCompletedWaypointIndex == _node.WaypointIndex)
            return true;

        if ((ctx.EnableSetPosPullNpc || _documentHasManualSkyWait)
            && (ctx.PlayerPosition.Y - target.Y) > MaxArrivalHeightDeltaYalms)
            return true;

        if (ctx.EnableSetPosPullNpc
            && !IsSetPosPullNpcBypassedByDocument
            && _document is not null
            && (uint)_nodeIndex < (uint)_document.Nodes.Count
            && IsWalkThroughTransitionApproachAnchor(in ctx, _document.Nodes[_nodeIndex], target))
        {
            return true;
        }

        return false;
    }

    private static bool ComputeDocumentHasManualSkyWait(DutyFlowDocument document)
    {
        var nodes = document.Nodes;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Kind == DutyFlowNodeKind.Wait
                && (node.HoldPositionDuringWait || node.WaitCondition == DutyFlowWaitCondition.PartyGathered))
            {
                return true;
            }
        }

        return false;
    }

    private bool IsTargetAlreadyElevatedForSetPosPullNpc(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        var nodePos = node.Position.ToVector3();
        if (IsSkyElevationJump(target, nodePos))
            return true;

        if (IsSkyElevationJump(target, ctx.PlayerPosition))
            return true;

        if (_lastReachedAnchorPos is { } lastAnchor && IsSkyElevationJump(target, lastAnchor))
            return true;

        return false;
    }

    private static bool IsSkyElevationJump(Vector3 candidateHigh, Vector3 referenceLow)
    {
        var deltaY = candidateHigh.Y - referenceLow.Y;
        if (deltaY < SetPosPullNpcElevatedNodeMinDeltaYalms)
            return false;

        if (deltaY >= SetPosPullNpcSkyAbsoluteDeltaYalms)
            return true;

        var hDistSq = HorizontalDistanceSquared(candidateHigh, referenceLow);
        return (deltaY * deltaY) > hDistSq;
    }

    /// <summary>
    /// 在 SetPos 传送模式下，落向战斗点位或长距离路点前先高空悬停拉取滞后的亲信 NPC，
    /// 待所有存活亲信 NPC 牵引至高空点位或超时后再落地推进，减少道中单人落怪堆暴毙。
    /// </summary>
    private bool TryRunSetPosPullNpc(
        in DutyFlowContext ctx,
        DutyFlowNode node,
        int waypointIndex,
        Vector3 target,
        bool isCombatTarget,
        out DutyFlowStepResult result)
    {
        result = default;

        if (_node.SetPosPullNpcActive)
        {
            if (ctx.IsBetweenAreas || ctx.SawBetweenAreas)
                _node.SetPosPullNpcSawBetweenAreas = true;

            if (_node.SetPosPullNpcWaypointIndex != waypointIndex)
            {
                // 路点已切换：仅结束旧路点的悬停状态，不污染新路点的完成标记。
                CompleteSetPosPullNpc(_node.SetPosPullNpcWaypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead);
                return false;
            }

            if (!ctx.IsBetweenAreas
                && !ctx.IsCutscene
                && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPullNpcGroundTarget))
            {
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: false);
                return false;
            }

            // 开关关闭、进入战斗、流程已显式声明直接传送/自行高空等待/忽略战斗或已无存活亲信 NPC 时立即结束悬停并交还常规流程/战斗处理。
            if (!ctx.EnableSetPosPullNpc
                || IsSetPosPullNpcBypassedByDocument
                || node.IgnoreCombat
                || !ctx.InDuty
                || ctx.IsDead
                || ctx.InCombat
                || HasAnyPartyMemberInCombat(in ctx)
                || !HasAnyAliveNpcBuddy(in ctx))
            {
                var displacedAfterArea = !ctx.IsBetweenAreas
                    && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPullNpcGroundTarget);
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead && !displacedAfterArea);
                return false;
            }

            if (ctx.IsBetweenAreas || ctx.IsCutscene)
            {
                if (!float.IsNegativeInfinity(_node.SetPosPullNpcLastPauseTickSec)
                    && float.IsFinite(ctx.NowSec)
                    && ctx.NowSec > _node.SetPosPullNpcLastPauseTickSec)
                {
                    _node.SetPosPullNpcStartSec += ctx.NowSec - _node.SetPosPullNpcLastPauseTickSec;
                }
                _node.SetPosPullNpcLastPauseTickSec = ctx.NowSec;
                ApplyCombatState(active: false, suspendAutoTarget: true);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.WaitingTransition);
                result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            _node.SetPosPullNpcLastPauseTickSec = float.NegativeInfinity;

            var playerAtHover = HorizontalDistanceSquared(ctx.PlayerPosition, _node.SetPosPullNpcHoverPos)
                <= SetPosPullNpcPlayerArrivalRadiusYalms * SetPosPullNpcPlayerArrivalRadiusYalms
                && MathF.Abs(ctx.PlayerPosition.Y - _node.SetPosPullNpcHoverPos.Y) <= SetPosPullNpcPlayerArrivalHeightYalms;
            if (playerAtHover
                && AreAliveNpcBuddiesWithin(
                    _node.SetPosPullNpcHoverPos,
                    in ctx,
                    SetPosPullNpcGatherRadiusYalms,
                    SetPosPullNpcGatherHeightYalms))
            {
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: true);
                return false;
            }

            if ((ctx.NowSec - _node.SetPosPullNpcStartSec) >= SetPosPullNpcTimeoutSec)
            {
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: true);
                return false;
            }

            result = BuildSetPosPullNpcHoverResult(in ctx, _node.SetPosPullNpcHoverPos);
            return true;
        }

        ClearSetPosPullNpcLandingIfLanded(ctx.PlayerPosition);

        if (!ctx.EnableSetPosPullNpc
            || IsSetPosPullNpcBypassedByDocument
            || node.IgnoreCombat
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, target)
            || IsTargetAlreadyElevatedForSetPosPullNpc(in ctx, node, target)
            || !ctx.InDuty
            || ctx.IsDead
            || ctx.IsBetweenAreas
            || ctx.IsCutscene
            || ctx.InCombat
            || HasAnyPartyMemberInCombat(in ctx)
            || _node.SetPosPullNpcCompletedWaypointIndex == waypointIndex
            || !HasAnyAliveNpcBuddy(in ctx))
        {
            return false;
        }

        var isCombatPoint = isCombatTarget
            || HasHostileWithin(in ctx, target, MathF.Max(node.ClearRadiusYalms, SetPosPullNpcHostileSenseMinRadiusYalms));
        var triggerDist = isCombatPoint
            ? SetPosPullNpcTriggerDistanceYalms
            : SetPosPullNpcTransitTriggerDistanceYalms;

        if (AreAliveNpcBuddiesWithin(target, in ctx, triggerDist, SetPosPullNpcTriggerHeightYalms))
            return false;

        _node.SetPosPullNpcActive = true;
        _node.SetPosPullNpcWaypointIndex = waypointIndex;
        _node.SetPosPullNpcGroundTarget = target;
        _node.SetPosPullNpcHoverPos = new Vector3(target.X, target.Y + SetPosPullNpcHeightOffsetYalms, target.Z);
        _node.SetPosPullNpcStartSec = ctx.NowSec;
        _node.SetPosPullNpcLastPauseTickSec = float.NegativeInfinity;
        _node.SetPosPullNpcSawBetweenAreas = false;
        ClearSetPosPullNpcLandingState();
        result = BuildSetPosPullNpcHoverResult(in ctx, _node.SetPosPullNpcHoverPos);
        return true;
    }

    private DutyFlowStepResult BuildSetPosPullNpcHoverResult(in DutyFlowContext ctx, Vector3 hoverPos)
    {
        ApplyCombatState(active: false, suspendAutoTarget: true);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.WaitingTransition);
        var move = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: hoverPos,
            StopDistanceYalms: SetPosPullNpcHoverStopDistanceYalms,
            RequestSprint: false,
            ShouldJump: false,
            DeflectDirectionXZ: Vector2.Zero,
            ShouldReplan: false,
            BypassNavmesh: true,
            HoldPosition: true);
        return BuildResult(move, default, shouldAbort: false);
    }

    private static bool HasAnyAliveNpcBuddy(in DutyFlowContext ctx)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var member = ref span[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead)
                continue;
            if (member.IsNpcBuddy)
                return true;
        }

        return false;
    }

    private void ClearSetPosPullNpcPostLandingTimer()
    {
        _node.SetPosPullNpcPostLandingStartSec = float.NegativeInfinity;
        _node.SetPosPullNpcPostLandingLastPauseTickSec = float.NegativeInfinity;
    }

    private void ClearSetPosPullNpcWaypointSettleTimer()
    {
        _node.SetPosPullNpcWaypointSettleStartSec = float.NegativeInfinity;
        _node.SetPosPullNpcWaypointSettleLastPauseTickSec = float.NegativeInfinity;
    }

    private bool ShouldUseSetPosLandingSettle(in DutyFlowContext ctx, Vector3 target) =>
        (ctx.EnableSetPosPullNpc && !IsSetPosPullNpcBypassedByDocument)
        || _node.SawMacroTeleportOnNode
        || ctx.WasMacroTeleportedLastFrame
        || (IsSetPosPullNpcBypassedByDocument && HasAliveNpcBuddyElevatedAbove(in ctx, target));

    private bool IsAwaitingSetPosLandingSettle(in DutyFlowContext ctx) =>
        ctx.WasMacroTeleportedLastFrame
        || !float.IsNegativeInfinity(_node.SetPosPullNpcPostLandingStartSec)
        || !float.IsNegativeInfinity(_node.SetPosPullNpcWaypointSettleStartSec);

    /// <summary>
    /// SetPos 模式（含自动高空拉取、手动高空等待/直接传送流程与纯 SetPos 落地）抵达关键中间路点（刚从高空落点或距下一路点/锚点 ≥ 5y）且周围暂无敌对时，
    /// 原地短暂停留等待位置同步包发往服务器以稳定触发 EventRange 刷怪。
    /// </summary>
    private bool ShouldWaitAfterSetPosWaypointArrival(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        if (!ShouldUseSetPosLandingSettle(in ctx, target)
            || node.IgnoreCombat
            || _node.HadCombatOnCurrentNode
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, target)
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, node.Position.ToVector3())
            || HasHostileWithin(in ctx, target, node.ClearRadiusYalms))
        {
            return false;
        }

        var nextTarget = (_node.WaypointIndex + 1) < node.Waypoints.Count
            ? node.Waypoints[_node.WaypointIndex + 1].ToVector3()
            : node.Position.ToVector3();
        var droppedFromHover = _node.SetPosPullNpcCompletedWaypointIndex == _node.WaypointIndex;
        var longHopToNext = HorizontalDistanceSquared(target, nextTarget)
            >= SetPosPullNpcWaypointSettleMinNextDistanceYalms * SetPosPullNpcWaypointSettleMinNextDistanceYalms;
        if (!droppedFromHover && !longHopToNext)
            return false;

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.SetPosPullNpcWaypointSettleLastPauseTickSec)
                && float.IsFinite(ctx.NowSec)
                && ctx.NowSec > _node.SetPosPullNpcWaypointSettleLastPauseTickSec
                && !float.IsNegativeInfinity(_node.SetPosPullNpcWaypointSettleStartSec))
            {
                _node.SetPosPullNpcWaypointSettleStartSec += ctx.NowSec - _node.SetPosPullNpcWaypointSettleLastPauseTickSec;
            }
            _node.SetPosPullNpcWaypointSettleLastPauseTickSec = ctx.NowSec;
            return true;
        }

        _node.SetPosPullNpcWaypointSettleLastPauseTickSec = float.NegativeInfinity;
        if (float.IsNegativeInfinity(_node.SetPosPullNpcWaypointSettleStartSec))
            _node.SetPosPullNpcWaypointSettleStartSec = ctx.NowSec;

        return (ctx.NowSec - _node.SetPosPullNpcWaypointSettleStartSec) < SetPosPullNpcWaypointSettleSec;
    }

    /// <summary>
    /// SetPos 模式（含自动高空拉取、手动高空等待/直接传送流程与纯 SetPos 落地）首次抵达未战斗的 PullAnchor 终锚点后保留最短地面同步观察窗，
    /// 防止落地 1 帧即跳走导致服务器未及时刷怪、客户端对象表未同步或高空亲信尚未落地接敌。
    /// </summary>
    private bool ShouldWaitAfterSetPosPullAnchorLanding(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        if (!ShouldUseSetPosLandingSettle(in ctx, target)
            || node.IgnoreCombat
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, target)
            || _node.HadCombatOnCurrentNode)
        {
            return false;
        }

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            if (!float.IsNegativeInfinity(_node.SetPosPullNpcPostLandingLastPauseTickSec)
                && float.IsFinite(ctx.NowSec)
                && ctx.NowSec > _node.SetPosPullNpcPostLandingLastPauseTickSec
                && !float.IsNegativeInfinity(_node.SetPosPullNpcPostLandingStartSec))
            {
                _node.SetPosPullNpcPostLandingStartSec += ctx.NowSec - _node.SetPosPullNpcPostLandingLastPauseTickSec;
            }
            _node.SetPosPullNpcPostLandingLastPauseTickSec = ctx.NowSec;
            return true;
        }

        _node.SetPosPullNpcPostLandingLastPauseTickSec = float.NegativeInfinity;
        if (float.IsNegativeInfinity(_node.SetPosPullNpcPostLandingStartSec))
            _node.SetPosPullNpcPostLandingStartSec = ctx.NowSec;

        var elapsed = ctx.NowSec - _node.SetPosPullNpcPostLandingStartSec;
        if (elapsed < SetPosPullNpcPostLandingSettleSec)
            return true;

        return elapsed < SetPosPullNpcPostLandingMaxWaitSec
            && HasAliveNpcBuddyElevatedAbove(in ctx, target);
    }

    private static bool HasAliveNpcBuddyElevatedAbove(in DutyFlowContext ctx, Vector3 groundTarget)
    {
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var member = ref span[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead || !member.IsNpcBuddy)
                continue;
            if ((member.Position.Y - groundTarget.Y) > MaxArrivalHeightDeltaYalms)
                return true;
        }

        return false;
    }

    private static bool AreAliveNpcBuddiesWithin(
        Vector3 referencePos,
        in DutyFlowContext ctx,
        float maxHorizontalYalms,
        float maxVerticalYalms)
    {
        var span = ctx.PartyActors.Span;
        var rSq = maxHorizontalYalms * maxHorizontalYalms;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var member = ref span[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead || !member.IsNpcBuddy)
                continue;

            if (HorizontalDistanceSquared(referencePos, member.Position) > rSq)
                return false;

            if (MathF.Abs(referencePos.Y - member.Position.Y) > maxVerticalYalms)
                return false;
        }

        return true;
    }
}
