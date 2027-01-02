using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    /// <summary>SetPos 模式自动高空拉取亲信 NPC 相对目标点的默认抬升高度（yalms）。</summary>
    public const float SetPosPullNpcHeightOffsetYalms = 60f;
    internal const float SetPosPullNpcMinHoverHeightOffsetYalms = 8f;
    internal const float SetPosPullNpcUpperFloorSearchRadiusYalms = 35f;
    internal const float SetPosPullNpcUpperFloorMinDeltaYalms = 12f;
    internal const float SetPosPullNpcUpperFloorMaxDeltaYalms = SetPosPullNpcHeightOffsetYalms + 15f;
    internal const float SetPosPullNpcUpperFloorRatio = 0.45f;
    internal const float SetPosPullNpcCeilingClearanceYalms = 2.5f;
    internal const float SetPosPullNpcGroundGatherRadiusYalms = 10f;
    internal const float SetPosPullNpcTrappedRetryAfterSec = 3.0f;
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

    private void ClearSetPosPullNpcLandingState() => _node.SetPosPull.ClearLandingState();

    private void ClearSetPosPullNpcLandingIfLanded(Vector3 playerPos)
    {
        if (_node.SetPosPull.IsPendingCombatLanding
            && !IsPlayerElevatedAboveSetPosPullNpcGround(playerPos, _node.SetPosPull.GroundTarget))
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
        _node.SetPosPull.IsHoverActive
        && HorizontalDistanceSquared(playerPos, _node.SetPosPull.HoverPos) <= (SetPosPullNpcPlayerArrivalRadiusYalms + 6f) * (SetPosPullNpcPlayerArrivalRadiusYalms + 6f)
        && MathF.Abs(playerPos.Y - _node.SetPosPull.HoverPos.Y) <= SetPosPullNpcPlayerArrivalHeightYalms + 4f;

    private bool HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(Vector3 playerPos, Vector3 groundTarget)
    {
        if (!_node.SetPosPull.SawBetweenAreas)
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
            || IsReturnTransition(nextNode)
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

    /// <summary>获取当前待进行或正在进行的 SetPos 拉取亲信目标地面坐标（供宿主单次向上射线探测天花板高度）。</summary>
    public bool TryGetCurrentSetPosPullTarget(out Vector3 target)
    {
        if (_node.SetPosPull.IsHoverActive)
        {
            target = _node.SetPosPull.GroundTarget;
            return true;
        }

        if (_document is not null && (uint)_nodeIndex < (uint)_document.Nodes.Count)
        {
            var node = _document.Nodes[_nodeIndex];
            if (node.Kind == DutyFlowNodeKind.PullAnchor)
            {
                target = _node.Pull.WaypointIndex < node.Waypoints.Count
                    ? node.Waypoints[_node.Pull.WaypointIndex].ToVector3()
                    : node.Position.ToVector3();
                return true;
            }

            if (node.Kind == DutyFlowNodeKind.BossArena)
            {
                target = _node.Pull.WaypointIndex < node.Waypoints.Count
                    ? node.Waypoints[_node.Pull.WaypointIndex].ToVector3()
                    : node.Position.ToVector3();
                return true;
            }

            if (node.Kind == DutyFlowNodeKind.Interactable)
            {
                target = node.Position.ToVector3();
                return true;
            }
        }

        target = Vector3.Zero;
        return false;
    }

    private float ComputeSetPosPullNpcHoverOffset(in DutyFlowContext ctx, Vector3 target)
    {
        var offset = SetPosPullNpcHeightOffsetYalms;

        // 防线 1：若路线文档中目标水平附近存在上层节点/路点/宝箱（如盘山二层悬崖），按其最小高差比例压低悬停高度。
        if (_document is not null)
        {
            var maxHorizSq = SetPosPullNpcUpperFloorSearchRadiusYalms * SetPosPullNpcUpperFloorSearchRadiusYalms;
            var minUpperDeltaY = float.PositiveInfinity;

            void ConsiderCandidate(DutyFlowVector3 candidate)
            {
                var pos = candidate.ToVector3();
                var deltaY = pos.Y - target.Y;
                if (deltaY < SetPosPullNpcUpperFloorMinDeltaYalms || deltaY > SetPosPullNpcUpperFloorMaxDeltaYalms)
                    return;
                if (HorizontalDistanceSquared(pos, target) > maxHorizSq)
                    return;
                if (deltaY < minUpperDeltaY)
                    minUpperDeltaY = deltaY;
            }

            var nodes = _document.Nodes;
            for (var i = 0; i < nodes.Count; i++)
            {
                var n = nodes[i];
                ConsiderCandidate(n.Position);
                var wps = n.Waypoints;
                for (var j = 0; j < wps.Count; j++)
                    ConsiderCandidate(wps[j]);
            }

            if (_document.RouteChests is { } chests)
            {
                for (var i = 0; i < chests.Count; i++)
                    ConsiderCandidate(chests[i]);
            }

            if (float.IsFinite(minUpperDeltaY))
            {
                var clamped = Math.Clamp(
                    minUpperDeltaY * SetPosPullNpcUpperFloorRatio,
                    SetPosPullNpcMinHoverHeightOffsetYalms,
                    SetPosPullNpcHeightOffsetYalms);
                if (clamped < offset)
                    offset = clamped;
            }
        }

        // 防线 2：若宿主物理碰撞向上射线命中实体天花板/悬崖底面，保留净空压低悬停点。
        if (ctx.SetPosPullNpcCeilingY is { } ceilingY && float.IsFinite(ceilingY))
        {
            var ceilDeltaY = ceilingY - target.Y;
            if (ceilDeltaY >= 4f)
            {
                var clamped = Math.Clamp(
                    ceilDeltaY - SetPosPullNpcCeilingClearanceYalms,
                    3f,
                    SetPosPullNpcHeightOffsetYalms);
                if (clamped < offset)
                    offset = clamped;
            }
        }

        return offset;
    }

    private static bool TryFindTrappedIntermediateNpcY(
        in DutyFlowContext ctx,
        Vector3 groundTarget,
        Vector3 hoverPos,
        out float trappedNpcY)
    {
        trappedNpcY = float.PositiveInfinity;
        var minY = groundTarget.Y + SetPosPullNpcGatherHeightYalms;
        var maxY = hoverPos.Y - SetPosPullNpcGatherHeightYalms;
        if (maxY <= minY)
            return false;

        var hoverHorizSq = SetPosPullNpcGatherRadiusYalms * SetPosPullNpcGatherRadiusYalms;
        var span = ctx.PartyActors.Span;
        for (var i = 0; i < span.Length; i++)
        {
            ref readonly var member = ref span[i];
            if (member.GameObjectId == ctx.PlayerGameObjectId || member.IsDead || !member.IsNpcBuddy)
                continue;

            var y = member.Position.Y;
            if (y <= minY || y >= maxY)
                continue;

            if (HorizontalDistanceSquared(member.Position, hoverPos) <= hoverHorizSq
                && MathF.Abs(y - hoverPos.Y) <= SetPosPullNpcGatherHeightYalms)
            {
                continue;
            }

            if (y < trappedNpcY)
                trappedNpcY = y;
        }

        return float.IsFinite(trappedNpcY);
    }

    private void CompleteSetPosPullNpc(int waypointIndex, bool armPendingLanding = false) =>
        _node.SetPosPull.CompleteHover(waypointIndex, armPendingLanding);

    private void AbortActiveSetPosPullNpcIfNeeded()
    {
        if (_node.SetPosPull.IsHoverActive)
            CompleteSetPosPullNpc(_node.SetPosPull.WaypointIndex);
    }

    /// <summary>
    /// 高空拉取亲信 NPC 期间或刚结束尚未落回地面时若突然进战，必须先以 DirectWalkExplicit 立即 SetPos 落回原地面目标点，
    /// 再交还 CombatHold 与战斗走位；落地期间不产出非首领 CombatAnchor 且暂挂施法，防止 CombatPositioning 抢占或高空读条把玩家锁死在高空。
    /// </summary>
    private bool TryRunSetPosPullNpcCombatLanding(in DutyFlowContext ctx, out DutyFlowStepResult result)
    {
        result = default;

        if ((_node.SetPosPull.IsHoverActive || _node.SetPosPull.IsPendingCombatLanding) && (ctx.IsBetweenAreas || ctx.SawBetweenAreas))
            _node.SetPosPull.SawBetweenAreas = true;

        if (_node.SetPosPull.IsHoverActive)
        {
            var displacedAfterArea = !ctx.IsBetweenAreas
                && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPull.GroundTarget);
            CompleteSetPosPullNpc(_node.SetPosPull.WaypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead && !displacedAfterArea);
        }

        if (!_node.SetPosPull.IsPendingCombatLanding)
            return false;

        if (!ctx.InDuty || ctx.IsDead)
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (!ctx.IsBetweenAreas && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPull.GroundTarget))
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (!IsPlayerElevatedAboveSetPosPullNpcGround(ctx.PlayerPosition, _node.SetPosPull.GroundTarget))
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            _node.SetPosPull.LandingTimer.AccumulatePause(ctx.NowSec);
            ApplyCombatState(active: false, suspendAutoTarget: true);
            _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
            SetState(DutyFlowState.WaitingTransition);
            result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
            return true;
        }

        _node.SetPosPull.LandingTimer.Resume();
        _node.SetPosPull.LandingTimer.StartIfNotRunning(ctx.NowSec);

        if (_node.SetPosPull.LandingTimer.HasElapsed(ctx.NowSec, SetPosPullNpcLandingTimeoutSec))
        {
            ClearSetPosPullNpcLandingState();
            return false;
        }

        ApplyCombatState(active: false, suspendAutoTarget: true);
        _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
        SetState(DutyFlowState.RunningNode);
        var landMove = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: _node.SetPosPull.GroundTarget,
            StopDistanceYalms: SetPosPullNpcHoverStopDistanceYalms,
            RequestSprint: false,
            ShouldJump: false,
            DeflectDirectionXZ: Vector2.Zero,
            ShouldReplan: false,
            TravelMode: DutyFlowTravelMode.DirectWalkExplicit);
        result = BuildResult(landMove, default, shouldAbort: false);
        return true;
    }

    /// <summary>
    /// 当前是否应旁路治疗等待：高空拉取进行中、等待落地、本路点刚完成高空拉取（落地前或刚落地）、
    /// 或玩家仍显著高于目标点（如刚结束高空等待尚未落回地面）时不得输出 MoveRequest.None 造成高空自由落体或 30s 假死。
    /// </summary>
    private bool ShouldBypassHealerWaitForSetPosPullNpc(in DutyFlowContext ctx, Vector3 target)
    {
        if (_node.SetPosPull.SuppressesHealerWait)
            return true;

        if (_node.SetPosPull.CompletedWaypointIndex == _node.Pull.WaypointIndex)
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

        if (_node.SetPosPull.IsHoverActive)
        {
            if (ctx.IsBetweenAreas || ctx.SawBetweenAreas)
                _node.SetPosPull.SawBetweenAreas = true;

            if (_node.SetPosPull.WaypointIndex != waypointIndex)
            {
                // 路点已切换：仅结束旧路点的悬停状态，不污染新路点的完成标记。
                CompleteSetPosPullNpc(_node.SetPosPull.WaypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead);
                return false;
            }

            if (!ctx.IsBetweenAreas
                && !ctx.IsCutscene
                && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPull.GroundTarget))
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
                    && HasDisplacedAwayFromSetPosPullNpcAfterBetweenAreas(ctx.PlayerPosition, _node.SetPosPull.GroundTarget);
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: ctx.InDuty && !ctx.IsDead && !displacedAfterArea);
                return false;
            }

            if (ctx.IsBetweenAreas || ctx.IsCutscene)
            {
                _node.SetPosPull.HoverTimer.AccumulatePause(ctx.NowSec);
                ApplyCombatState(active: false, suspendAutoTarget: true);
                _watchdog.Reset(ctx.PlayerPosition, ctx.NowSec);
                SetState(DutyFlowState.WaitingTransition);
                result = BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false);
                return true;
            }

            _node.SetPosPull.HoverTimer.Resume();

            var hoverDeltaY = MathF.Max(0f, _node.SetPosPull.HoverPos.Y - _node.SetPosPull.GroundTarget.Y);
            var allowGroundGather = hoverDeltaY < (SetPosPullNpcHeightOffsetYalms - 1f);
            var arrivalHeightTol = MathF.Min(SetPosPullNpcPlayerArrivalHeightYalms, MathF.Max(2f, hoverDeltaY * 0.4f));
            var playerAtHover = HorizontalDistanceSquared(ctx.PlayerPosition, _node.SetPosPull.HoverPos)
                <= SetPosPullNpcPlayerArrivalRadiusYalms * SetPosPullNpcPlayerArrivalRadiusYalms
                && MathF.Abs(ctx.PlayerPosition.Y - _node.SetPosPull.HoverPos.Y) <= arrivalHeightTol;
            if (playerAtHover
                && (AreAliveNpcBuddiesWithin(
                        _node.SetPosPull.HoverPos,
                        in ctx,
                        SetPosPullNpcGatherRadiusYalms,
                        SetPosPullNpcGatherHeightYalms)
                    || (allowGroundGather
                        && AreAliveNpcBuddiesWithin(
                            _node.SetPosPull.GroundTarget,
                            in ctx,
                            SetPosPullNpcGroundGatherRadiusYalms,
                            SetPosPullNpcGatherHeightYalms))))
            {
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: true);
                return false;
            }

            // 防线 3：悬停满 3s 若仍有亲信被截胡在玩家与地面之间的夹层平台，自动降高至夹层下方重拉一次。
            var elapsed = _node.SetPosPull.HoverTimer.Elapsed(ctx.NowSec);
            if (playerAtHover
                && !_node.SetPosPull.HasRelowered
                && elapsed >= SetPosPullNpcTrappedRetryAfterSec
                && TryFindTrappedIntermediateNpcY(in ctx, _node.SetPosPull.GroundTarget, _node.SetPosPull.HoverPos, out var trappedY))
            {
                var lowerOffset = Math.Clamp(
                    (trappedY - _node.SetPosPull.GroundTarget.Y) * 0.40f,
                    SetPosPullNpcMinHoverHeightOffsetYalms,
                    18f);
                var loweredHoverY = _node.SetPosPull.GroundTarget.Y + lowerOffset;
                if (loweredHoverY < _node.SetPosPull.HoverPos.Y - 2f)
                {
                    var loweredHoverPos = new Vector3(
                        _node.SetPosPull.GroundTarget.X,
                        loweredHoverY,
                        _node.SetPosPull.GroundTarget.Z);
                    _node.SetPosPull.BeginRelower(loweredHoverPos, ctx.NowSec);
                    result = BuildSetPosPullNpcHoverResult(in ctx, _node.SetPosPull.HoverPos);
                    return true;
                }
            }

            if (elapsed >= SetPosPullNpcTimeoutSec)
            {
                CompleteSetPosPullNpc(waypointIndex, armPendingLanding: true);
                return false;
            }

            result = BuildSetPosPullNpcHoverResult(in ctx, _node.SetPosPull.HoverPos);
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
            || _node.SetPosPull.CompletedWaypointIndex == waypointIndex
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

        var hoverOffset = ComputeSetPosPullNpcHoverOffset(in ctx, target);
        var hoverPos = new Vector3(target.X, target.Y + hoverOffset, target.Z);
        _node.SetPosPull.BeginHover(waypointIndex, target, hoverPos, ctx.NowSec);
        result = BuildSetPosPullNpcHoverResult(in ctx, hoverPos);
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
            TravelMode: DutyFlowTravelMode.HoldPosition);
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

    private void ClearSetPosPullNpcPostLandingTimer() => _node.SetPosPull.ClearPostLandingTimer();

    private void ClearSetPosPullNpcWaypointSettleTimer() => _node.SetPosPull.ClearWaypointSettleTimer();

    private bool ShouldUseSetPosLandingSettle(in DutyFlowContext ctx, Vector3 target) =>
        (ctx.EnableSetPosPullNpc && !IsSetPosPullNpcBypassedByDocument)
        || _node.SawMacroTeleportOnNode
        || ctx.WasMacroTeleportedLastFrame
        || (IsSetPosPullNpcBypassedByDocument && HasAliveNpcBuddyElevatedAbove(in ctx, target));

    /// <summary>
    /// SetPos 模式（含自动高空拉取、手动高空等待/直接传送流程与纯 SetPos 落地）抵达关键中间路点（刚从高空落点或距下一路点/锚点 ≥ 5y）且周围暂无敌对时，
    /// 原地短暂停留等待位置同步包发往服务器以稳定触发 EventRange 刷怪。
    /// </summary>
    private bool ShouldWaitAfterSetPosWaypointArrival(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        var hostileRadius = node.Kind == DutyFlowNodeKind.BossArena
            ? MathF.Max(node.ClearRadiusYalms, 15f)
            : node.ClearRadiusYalms;
        if (!ShouldUseSetPosLandingSettle(in ctx, target)
            || node.IgnoreCombat
            || _node.Pull.HadCombatOnCurrentNode
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, target)
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, node.Position.ToVector3())
            || HasHostileWithin(in ctx, target, hostileRadius))
        {
            return false;
        }

        var nextTarget = (_node.Pull.WaypointIndex + 1) < node.Waypoints.Count
            ? node.Waypoints[_node.Pull.WaypointIndex + 1].ToVector3()
            : node.Position.ToVector3();
        var droppedFromHover = _node.SetPosPull.CompletedWaypointIndex == _node.Pull.WaypointIndex;
        var longHopToNext = HorizontalDistanceSquared(target, nextTarget)
            >= SetPosPullNpcWaypointSettleMinNextDistanceYalms * SetPosPullNpcWaypointSettleMinNextDistanceYalms;
        if (!droppedFromHover && !longHopToNext)
            return false;

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            _node.SetPosPull.WaypointSettleTimer.AccumulatePause(ctx.NowSec);
            return true;
        }

        _node.SetPosPull.WaypointSettleTimer.Resume();
        if (!_node.SetPosPull.WaypointSettleTimer.IsRunning)
        {
            _node.SetPosPull.Phase = SetPosPullPhase.WaypointSettle;
            _node.SetPosPull.WaypointSettleTimer.Start(ctx.NowSec);
        }

        return !_node.SetPosPull.WaypointSettleTimer.HasElapsed(ctx.NowSec, SetPosPullNpcWaypointSettleSec);
    }

    /// <summary>
    /// SetPos 模式（含自动高空拉取、手动高空等待/直接传送流程与纯 SetPos 落地）首次抵达未战斗的 PullAnchor 终锚点后保留最短地面同步观察窗，
    /// 防止落地 1 帧即跳走导致服务器未及时刷怪或客户端对象表未同步；若亲信 NPC 尚在高空或跨区远端未汇合至锚点，延长等待至 <see cref="SetPosPullNpcPostLandingMaxWaitSec"/>。
    /// </summary>
    private bool ShouldWaitAfterSetPosPullAnchorLanding(in DutyFlowContext ctx, DutyFlowNode node, Vector3 target)
    {
        if (!ShouldUseSetPosLandingSettle(in ctx, target)
            || node.IgnoreCombat
            || IsWalkThroughTransitionApproachAnchor(in ctx, node, target)
            || _node.Pull.HadCombatOnCurrentNode)
        {
            return false;
        }

        if (ctx.IsBetweenAreas || ctx.IsCutscene)
        {
            _node.SetPosPull.PostLandingTimer.AccumulatePause(ctx.NowSec);
            return true;
        }

        _node.SetPosPull.PostLandingTimer.Resume();
        if (!_node.SetPosPull.PostLandingTimer.IsRunning)
        {
            _node.SetPosPull.Phase = SetPosPullPhase.PostLandingSettle;
            _node.SetPosPull.PostLandingTimer.Start(ctx.NowSec);
        }

        var elapsed = _node.SetPosPull.PostLandingTimer.Elapsed(ctx.NowSec);
        if (elapsed < SetPosPullNpcPostLandingSettleSec)
            return true;

        return elapsed < SetPosPullNpcPostLandingMaxWaitSec
            && HasAnyAliveNpcBuddy(in ctx)
            && !AreAliveNpcBuddiesWithin(target, in ctx, SetPosPullNpcGroundGatherRadiusYalms, MaxArrivalHeightDeltaYalms);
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
