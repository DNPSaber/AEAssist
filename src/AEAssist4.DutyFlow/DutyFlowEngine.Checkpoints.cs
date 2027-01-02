using System.Numerics;

namespace AEAssist4.DutyFlow;

public sealed partial class DutyFlowEngine
{
    // Keep actual route order across explicit links and automatic skips.
    private readonly List<int> _recoveryRoute = [];
    private Vector3 _checkpointPosition;
    private int _preDeathWaypointIndex;

    /// <summary>Last completed checkpoint in the current route, or -1.</summary>
    public int LastReachedCheckpointNodeIndex { get; private set; } = -1;

    /// <summary>Node active on the first dead frame, or -1 before the first death.</summary>
    public int LastPreDeathNodeIndex { get; private set; } = -1;

    private static bool IsRecoveryCheckpoint(DutyFlowNode node) =>
        node.IsCheckpoint || node.Kind is DutyFlowNodeKind.BossArena or DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut
        || (node.Kind == DutyFlowNodeKind.Interactable && IsTransportInteractable(node));

    private void ClearRecoveryRoute()
    {
        _recoveryRoute.Clear();
        LastReachedCheckpointNodeIndex = -1;
        LastPreDeathNodeIndex = -1;
        _preDeathWaypointIndex = 0;
        _checkpointPosition = default;
    }

    private int ResolveNextIndex(DutyFlowNode node, int index) =>
        !string.IsNullOrWhiteSpace(node.NextNodeId) && _nodeIndexById is not null
        && _nodeIndexById.TryGetValue(node.NextNodeId, out var target) ? target : index + 1;

    private void InitializeRecoveryRoute(DutyFlowDocument document, int index,
        DutyFlowNode? retainedCheckpoint = null, Vector3 checkpointPosition = default)
    {
        ClearRecoveryRoute();
        _recoveryRoute.EnsureCapacity(document.Nodes.Count);
        var cursor = 0;
        while ((uint)cursor < (uint)document.Nodes.Count && cursor != index && _recoveryRoute.Count < document.Nodes.Count)
        {
            _recoveryRoute.Add(cursor);
            cursor = ResolveNextIndex(document.Nodes[cursor], cursor);
        }
        if (cursor != index)
            _recoveryRoute.Clear();
        if (retainedCheckpoint is not null && _nodeIndexById is not null
            && _nodeIndexById.TryGetValue(retainedCheckpoint.Id, out var restored) && _recoveryRoute.Contains(restored))
        {
            var candidate = document.Nodes[restored];
            if (IsRecoveryCheckpoint(candidate) && candidate.Kind == retainedCheckpoint.Kind
                && candidate.Position.Equals(retainedCheckpoint.Position)
                && Nullable.Equals(candidate.ExpectedDestination, retainedCheckpoint.ExpectedDestination))
            {
                LastReachedCheckpointNodeIndex = restored;
                _checkpointPosition = checkpointPosition;
            }
        }
        _recoveryRoute.Add(index);
    }

    private void EnterRouteNode(int index)
    {
        var previous = _recoveryRoute.IndexOf(index);
        if (previous >= 0)
        {
            _recoveryRoute.RemoveRange(previous, _recoveryRoute.Count - previous);
            if (!_recoveryRoute.Contains(LastReachedCheckpointNodeIndex))
                LastReachedCheckpointNodeIndex = -1;
        }
        _recoveryRoute.Add(index);
        _nodeIndex = index;
    }

    private void BeginDeathRecovery()
    {
        _recoveringFromDeath = true;
        LastPreDeathNodeIndex = _nodeIndex;
        _preDeathWaypointIndex = _node.Pull.WaypointIndex;
    }

    private readonly record struct RecoveryAnchor(int RouteIndex, int WaypointIndex);

    private bool IsAtRecoveryCheckpoint(Vector3 playerPos)
    {
        if (_document is null || (uint)LastReachedCheckpointNodeIndex >= (uint)_document.Nodes.Count)
            return false;
        if (IsWithin(playerPos, _checkpointPosition, RecoveryShortcutSearchRadiusYalms))
            return true;

        var node = _document.Nodes[LastReachedCheckpointNodeIndex];
        return node.Kind == DutyFlowNodeKind.BossArena
            && MathF.Abs(playerPos.Y - _checkpointPosition.Y) <= MaxArrivalHeightDeltaYalms
            && IsInsideBossArena(node, playerPos);
    }

    private RecoveryAnchor FindRecoveryAnchor(in DutyFlowContext ctx, bool landedViaShortcut)
    {
        var playerPos = ctx.PlayerPosition;
        var last = _recoveryRoute.IndexOf(LastPreDeathNodeIndex);
        if (last < 0 || _document is null)
            return new(-1, 0);

        var checkpoint = _recoveryRoute.IndexOf(LastReachedCheckpointNodeIndex);
        if (checkpoint >= 0 && checkpoint < last && IsAtRecoveryCheckpoint(playerPos))
        {
            // The first leg can climb to a new floor or turn back towards the checkpoint.
            return ResumeFromCheckpoint(_document, in ctx, checkpoint + 1, last);
        }

        var nearest = new RecoveryAnchor(-1, 0);
        var nearestSq = float.PositiveInfinity;
        var shortcut = -1;
        var shortcutSq = RecoveryShortcutSearchRadiusYalms * RecoveryShortcutSearchRadiusYalms;
        for (var i = 0; i <= last; i++)
        {
            var node = _document.Nodes[_recoveryRoute[i]];
            var count = node.Kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition or DutyFlowNodeKind.BossArena
                ? node.Waypoints.Count : 0;
            var maxWaypoint = i == last ? Math.Min(count, _preDeathWaypointIndex) : count;
            for (var wp = 0; wp <= maxWaypoint; wp++)
            {
                var pos = wp == count ? node.Position.ToVector3() : node.Waypoints[wp].ToVector3();
                if (MathF.Abs(playerPos.Y - pos.Y) > MaxArrivalHeightDeltaYalms)
                    continue;

                var dSq = Vector3.DistanceSquared(playerPos, pos);
                if (!landedViaShortcut && node.Kind == DutyFlowNodeKind.Shortcut && dSq <= shortcutSq)
                {
                    shortcutSq = dSq;
                    shortcut = i;
                }
                if (dSq <= nearestSq)
                {
                    nearestSq = dSq;
                    nearest = new(i, wp);
                }
            }
        }

        if (shortcut >= 0)
            return new(shortcut, 0);
        if (nearest.RouteIndex >= 0)
            return nearest;

        // 直接传送或手动高空等待流程（如外置覆盖包）在复活回起点后若无同层已走节点：
        // 若已通过检查点则从检查点后首节点恢复，否则回到入口首节点重新拉取队友推进。
        if (IsSetPosPullNpcBypassedByDocument)
            return checkpoint >= 0 && checkpoint < last ? new(checkpoint + 1, 0) : new(0, 0);

        // 无跨楼层门控（Transition/Shortcut/传送交互物）的连续斜坡步行副本，放宽高度差上限至 CrossFloorDeltaYalms 就近重锚。
        if (!HasCrossFloorBarrierOnRoute(_document, last))
        {
            nearestSq = float.PositiveInfinity;
            for (var i = 0; i <= last; i++)
            {
                var node = _document.Nodes[_recoveryRoute[i]];
                var count = node.Kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition or DutyFlowNodeKind.BossArena
                    ? node.Waypoints.Count : 0;
                var maxWaypoint = i == last ? Math.Min(count, _preDeathWaypointIndex) : count;
                for (var wp = 0; wp <= maxWaypoint; wp++)
                {
                    var pos = wp == count ? node.Position.ToVector3() : node.Waypoints[wp].ToVector3();
                    if (MathF.Abs(playerPos.Y - pos.Y) > CrossFloorDeltaYalms)
                        continue;

                    var dSq = Vector3.DistanceSquared(playerPos, pos);
                    if (dSq <= nearestSq)
                    {
                        nearestSq = dSq;
                        nearest = new(i, wp);
                    }
                }
            }
        }

        return nearest;
    }

    private bool HasCrossFloorBarrierOnRoute(DutyFlowDocument document, int endRouteIndex)
    {
        for (var i = 0; i <= endRouteIndex; i++)
        {
            var node = document.Nodes[_recoveryRoute[i]];
            if (node.Kind is DutyFlowNodeKind.Transition or DutyFlowNodeKind.Shortcut
                || (node.Kind == DutyFlowNodeKind.Interactable && IsTransportInteractable(node)))
            {
                return true;
            }
        }

        return false;
    }

    private RecoveryAnchor ResumeFromCheckpoint(DutyFlowDocument document, in DutyFlowContext ctx, int start, int last)
    {
        var playerPos = ctx.PlayerPosition;
        // Only bypass cleared straight segments. Keep hand-authored turns, gates and new packs.
        var best = start;
        for (var i = best; i < last; i++)
        {
            var current = document.Nodes[_recoveryRoute[i]];
            var next = document.Nodes[_recoveryRoute[i + 1]];
            if (current.Kind != DutyFlowNodeKind.PullAnchor || current.Waypoints.Count > 0
                || IsExplicitDirectWalk(current) || IsExplicitDirectWalk(next)
                || HasHostileWithin(in ctx, current.Position.ToVector3(), current.ClearRadiusYalms))
                break;

            var target = next.Waypoints.Count > 0 ? next.Waypoints[0].ToVector3() : next.Position.ToVector3();
            if (!IsWithin(playerPos, target, DeathSameSectionMaxDistanceYalms)
                || !IsOnClearedSegment(playerPos, current.Position.ToVector3(), target))
                break;
            best = i + 1;
        }
        return new(best, 0);
    }

    private static bool IsOnClearedSegment(Vector3 origin, Vector3 point, Vector3 target)
    {
        var axis = target - origin;
        var lengthSq = axis.LengthSquared();
        if (lengthSq < 1f)
            return false;
        var t = Vector3.Dot(point - origin, axis) / lengthSq;
        return t is >= 0f and <= 1f
            && Vector3.DistanceSquared(point, origin + axis * t)
            <= MaxSkipWaypointLateralOffsetYalms * MaxSkipWaypointLateralOffsetYalms;
    }
}
