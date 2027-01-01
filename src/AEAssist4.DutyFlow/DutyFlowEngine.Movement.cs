using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    private DutyFlowStepResult IssueMoveWithWatchdog(
        in DutyFlowContext ctx,
        Vector3 target,
        float stopDist,
        bool requestSprint,
        bool forceJump = false,
        bool bypassNavmesh = false,
        Vector2 directMoveDirectionXZ = default,
        bool allowOffMeshTransition = false)
    {
        if (ctx.IsPlayerBusy)
        {
            if (float.IsNegativeInfinity(_node.MoveBusyStartSec))
                _node.MoveBusyStartSec = ctx.NowSec;

            if ((ctx.NowSec - _node.MoveBusyStartSec) < MoveBusyFreezeLimitSec)
            {
                _watchdog.Freeze(ctx.NowSec);
                return BuildResult(DutyFlowMoveRequest.None, default, shouldAbort: false, in ctx);
            }

            // 持续占用超过独立上限：解除冻结放行看门狗计时，防止非读条占用永久挂死，同时仍不发移动请求。
            var busyStuck = _watchdog.Evaluate(ctx.PlayerPosition, target - ctx.PlayerPosition, isSupposedToMove: true, ctx.NowSec, isExternallyPaused: false);
            if (busyStuck.ShouldAbortDuty)
                return Fail(DutyFlowFailureReason.StuckAbort, $"Watchdog aborted after {busyStuck.StuckDurationSec:F1}s stuck while player remained busy.", abortDuty: true, stuck: busyStuck);

            return BuildResult(DutyFlowMoveRequest.None, busyStuck, shouldAbort: false, in ctx);
        }

        _node.MoveBusyStartSec = float.NegativeInfinity;
        var externallyPaused = IsExternallyPausedForWatchdog(in ctx);
        var isMacroNavFailing = ctx.MacroBlockKind == MacroNavigationBlockKind.NavexFailed
            && ctx.MacroNavConsecutiveFailures >= 2;
        var stuck = _watchdog.Evaluate(
            ctx.PlayerPosition,
            target - ctx.PlayerPosition,
            isSupposedToMove: !externallyPaused,
            ctx.NowSec,
            isExternallyPaused: externallyPaused,
            isMacroNavFailing: isMacroNavFailing);
        if (stuck.ShouldAbortDuty)
            return Fail(DutyFlowFailureReason.StuckAbort, $"Watchdog aborted after {stuck.StuckDurationSec:F1}s stuck.", abortDuty: true, stuck: stuck);

        // Auto 启发式斜坡直走若在直走本身执行期间被看门狗升阶至 NavexReplan（例如折返楼梯或带护栏坡道）：
        // 解除当前目标段的自动直走锁存并回退至 Navex 寻路脱困（显式 DirectWalk / BypassNavmesh 节点不受影响）。
        // 严禁在 Navex 失败触发的 MicroDeflect 恢复（Stage==Normal）首帧误置抑制标记，避免永久锁死回失败的 Navex。
        var effectiveBypass = bypassNavmesh;
        if (effectiveBypass
            && stuck.ShouldReplan
            && stuck.Stage == StuckRecoveryStage.NavexReplan
            && _node.WasAutoSlopeBypassLastTick
            && ctx.MacroBlockKind != MacroNavigationBlockKind.NavexFailed
            && _node.HasLatchedSlopeBypass
            && Vector3.DistanceSquared(_node.LatchedSlopeBypassTarget, target) <= 0.25f
            && !IsCurrentNodeExplicitDirectWalk())
        {
            _node.HasLatchedSlopeBypass = false;
            _node.HasSuppressedAutoSlopeBypass = true;
            _node.SuppressedAutoSlopeTarget = target;
            effectiveBypass = false;
        }

        var isAutoSlopeBypass = effectiveBypass
            && _node.HasLatchedSlopeBypass
            && Vector3.DistanceSquared(_node.LatchedSlopeBypassTarget, target) <= 0.25f
            && !IsCurrentNodeExplicitDirectWalk();
        _node.WasAutoSlopeBypassLastTick = isAutoSlopeBypass;

        var move = new DutyFlowMoveRequest(
            IsActive: true,
            TargetPosition: target,
            StopDistanceYalms: stopDist,
            RequestSprint: requestSprint,
            ShouldJump: stuck.ShouldJump || forceJump,
            DeflectDirectionXZ: stuck.ShouldDeflect ? stuck.DeflectDirectionXZ : Vector2.Zero,
            ShouldReplan: stuck.ShouldReplan,
            BypassNavmesh: effectiveBypass,
            DirectMoveDirectionXZ: directMoveDirectionXZ,
            AllowOffMeshTransition: allowOffMeshTransition,
            IsAutoSlopeBypass: isAutoSlopeBypass);

        return BuildResult(move, stuck, shouldAbort: false, in ctx);
    }

    private static bool IsExternallyPausedForWatchdog(in DutyFlowContext ctx)
    {
        // 严禁把 NavexPlanning / NavexFailed / NavexPartialArrived 视作外部暂停，否则 3s/7s/180s 自救将被持续冻结或清零。
        if (ctx.MacroBlockKind != MacroNavigationBlockKind.None)
            return ctx.MacroBlockKind == MacroNavigationBlockKind.ExternalPreemption;

        return ctx.IsMovementBlockedExternally;
    }

    private void SkipPassedWaypoints(Vector3 playerPos, DutyFlowNode node)
    {
        if (_document?.RequiresDirectTeleport == true)
            return;

        var strictDirectWalk = IsExplicitDirectWalk(node);
        while (_node.WaypointIndex < node.Waypoints.Count)
        {
            var wp = node.Waypoints[_node.WaypointIndex].ToVector3();
            var next = (_node.WaypointIndex + 1) < node.Waypoints.Count
                ? node.Waypoints[_node.WaypointIndex + 1].ToVector3()
                : node.Position.ToVector3();

            var maxHeightDelta = MathF.Max(
                MaxArrivalHeightDeltaYalms,
                MathF.Min(CrossFloorDeltaYalms, MathF.Abs(next.Y - wp.Y) + 2f));
            if (MathF.Abs(playerPos.Y - next.Y) > maxHeightDelta)
                break;

            var segX = next.X - wp.X;
            var segZ = next.Z - wp.Z;
            var segLenSq = (segX * segX) + (segZ * segZ);
            if (segLenSq <= 1e-4f)
            {
                _node.WaypointIndex++;
                ResetAutoSlopeSegmentState();
                continue;
            }

            // 距当前路点过远或横向偏离走廊过远时不跳过，防止发卡弯/平行走廊隔薄墙误跳拐角路点。
            var relX = playerPos.X - wp.X;
            var relZ = playerPos.Z - wp.Z;
            var distToWpSq = (relX * relX) + (relZ * relZ);
            var maxSkipDist = MathF.Max(node.ToleranceYalms * 2f, MaxSkipWaypointDistanceYalms);
            if (distToWpSq > maxSkipDist * maxSkipDist)
                break;

            var dot = (relX * segX) + (relZ * segZ);
            if (dot <= 0f)
                break;

            var segLen = MathF.Sqrt(segLenSq);
            var projT = Math.Clamp(dot / segLenSq, 0f, 1f);
            if (strictDirectWalk && (projT < 0.25f || distToWpSq >= segLenSq))
                break;

            var projX = wp.X + (segX * projT);
            var projZ = wp.Z + (segZ * projT);
            var latDx = playerPos.X - projX;
            var latDz = playerPos.Z - projZ;
            var latDistSq = (latDx * latDx) + (latDz * latDz);
            var maxLat = strictDirectWalk
                ? MathF.Min(2.0f, MathF.Max(0.75f, node.ToleranceYalms))
                : MathF.Min(MaxSkipWaypointLateralOffsetYalms, MathF.Max(node.ToleranceYalms, segLen * 0.35f));
            if (latDistSq > maxLat * maxLat)
                break;

            var distPlayerToNext = MathF.Sqrt(HorizontalDistanceSquared(playerPos, next));
            if (distPlayerToNext + 2.0f < segLen)
            {
                _node.WaypointIndex++;
                ResetAutoSlopeSegmentState();
                continue;
            }

            break;
        }
    }

    private static bool IsExplicitDirectWalk(DutyFlowNode node) =>
        node.BypassNavmesh || node.NavigationMode == DutyFlowNavigationMode.DirectWalk;

    private static bool IsOffMeshWalkThroughTransition(DutyFlowNode node) =>
        node.Kind == DutyFlowNodeKind.Transition
        && node.DataId == 0u
        && !node.UseReturnSpell
        && IsExplicitDirectWalk(node);

    private bool IsCurrentNodeExplicitDirectWalk() =>
        _document is not null
        && (uint)_nodeIndex < (uint)_document.Nodes.Count
        && IsExplicitDirectWalk(_document.Nodes[_nodeIndex]);

    private void ResetAutoSlopeSegmentState()
    {
        _node.HasLatchedSlopeBypass = false;
        _node.LatchedSlopeBypassTarget = Vector3.Zero;
        _node.HasSuppressedAutoSlopeBypass = false;
        _node.SuppressedAutoSlopeTarget = Vector3.Zero;
        _node.WasAutoSlopeBypassLastTick = false;
    }

    private Vector3? ResolveWaypointSegmentOrigin(DutyFlowNode node, int targetWaypointIndex)
    {
        if (targetWaypointIndex > 0 && targetWaypointIndex - 1 < node.Waypoints.Count)
            return node.Waypoints[targetWaypointIndex - 1].ToVector3();
        if (_lastReachedAnchorPos is { } prevAnchor)
            return prevAnchor;
        if (_node.HasNodeEntryPos)
            return _node.NodeEntryPos;
        return null;
    }

    private bool ResolveBypassNavmesh(DutyFlowNode node, Vector3 playerPos, Vector3 targetPos, Vector3? segmentOrigin = null)
    {
        if (IsExplicitDirectWalk(node))
            return true;

        if (node.NavigationMode == DutyFlowNavigationMode.Navex)
            return false;

        if (_node.HasSuppressedAutoSlopeBypass && Vector3.DistanceSquared(_node.SuppressedAutoSlopeTarget, targetPos) <= 0.25f)
            return false;

        if (_node.HasLatchedSlopeBypass && Vector3.DistanceSquared(_node.LatchedSlopeBypassTarget, targetPos) <= 0.25f)
            return true;

        var isSlope = IsSlopeSegmentForDirectWalk(playerPos, targetPos)
            || (segmentOrigin is { } origin && IsSlopeSegmentForDirectWalk(origin, targetPos));
        if (isSlope)
        {
            _node.HasLatchedSlopeBypass = true;
            _node.LatchedSlopeBypassTarget = targetPos;
            return true;
        }

        _node.HasLatchedSlopeBypass = false;
        return false;
    }

    /// <summary>判定给定路径段是否为适合直走路径点、跳过 Navex 寻路的斜坡段。</summary>
    internal static bool IsSlopeSegmentForDirectWalk(Vector3 from, Vector3 to)
    {
        if (!float.IsFinite(from.X) || !float.IsFinite(from.Y) || !float.IsFinite(from.Z)
            || !float.IsFinite(to.X) || !float.IsFinite(to.Y) || !float.IsFinite(to.Z))
        {
            return false;
        }

        var absDy = MathF.Abs(to.Y - from.Y);
        if (absDy < SlopeDirectWalkMinDeltaYalms || absDy > SlopeDirectWalkMaxDeltaYalms)
            return false;

        var horizDist = MathF.Sqrt(HorizontalDistanceSquared(from, to));
        if (!float.IsFinite(horizDist)
            || horizDist < SlopeDirectWalkMinHorizDistYalms
            || horizDist > SlopeDirectWalkMaxHorizDistYalms)
        {
            return false;
        }

        return (absDy / horizDist) >= SlopeDirectWalkMinGrade;
    }

    private static bool IsWithin(Vector3 position, Vector3 target, float rangeYalms) =>
        IsWithinHeight(position, target, rangeYalms, MaxArrivalHeightDeltaYalms);

    private static bool IsWithinHeight(Vector3 position, Vector3 target, float rangeYalms, float maxHeightDeltaYalms) =>
        HorizontalDistanceSquared(position, target) <= rangeYalms * rangeYalms
        && MathF.Abs(position.Y - target.Y) <= maxHeightDeltaYalms;

    private static float HorizontalDistanceSquared(Vector3 a, Vector3 b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return (dx * dx) + (dz * dz);
    }
}
