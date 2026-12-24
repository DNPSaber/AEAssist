namespace AEAssist4.DutyFlow;

/// <summary>流程文档校验问题严重级别。</summary>
public enum DutyFlowValidationSeverity : byte
{
    /// <summary>非阻塞警告。</summary>
    Warning = 0,

    /// <summary>阻止加载/执行的错误。</summary>
    Error = 1
}

/// <summary>单条流程文档校验问题。</summary>
public readonly record struct DutyFlowValidationIssue(
    DutyFlowValidationSeverity Severity,
    string Code,
    string NodeId,
    string Message);

/// <summary>流程文档校验结果。</summary>
public sealed class DutyFlowValidationResult
{
    /// <summary>构造校验结果。</summary>
    public DutyFlowValidationResult(IReadOnlyList<DutyFlowValidationIssue> issues)
    {
        Issues = issues;
        var valid = true;
        for (var i = 0; i < issues.Count; i++)
        {
            if (issues[i].Severity == DutyFlowValidationSeverity.Error)
            {
                valid = false;
                break;
            }
        }

        IsValid = valid;
    }

    /// <summary>是否不存在任何 Error 级别问题。</summary>
    public bool IsValid { get; }

    /// <summary>全部校验问题清单。</summary>
    public IReadOnlyList<DutyFlowValidationIssue> Issues { get; }
}

/// <summary>流程文档校验阈值配置。</summary>
public readonly struct DutyFlowValidationOptions
{
    /// <summary>默认严格校验参数。</summary>
    public static DutyFlowValidationOptions Default => new()
    {
        MaxAdjacentJumpYalms = 120f,
        ElevationZeroEpsilon = 0.01f,
        MinNodesForElevationCheck = 3
    };

    /// <summary>非传送/转场节点间允许的最大水平直连距离（雅尔姆）。</summary>
    public float MaxAdjacentJumpYalms { get; init; }

    /// <summary>判定海拔是否为 0 的绝对误差阈值。</summary>
    public float ElevationZeroEpsilon { get; init; }

    /// <summary>触发全图 Y=0 塌缩检查所需的最小节点数。</summary>
    public int MinNodesForElevationCheck { get; init; }
}

/// <summary>纯 JSON 副本流程文档严格校验器。</summary>
public static class DutyFlowValidator
{
    private const float SuspectFloorDeltaYalms = 5f;
    private const float LargeElevationStepYalms = 15f;
    private const float BacktrackDistanceThresholdYalms = 15f;

    /// <summary>对 <see cref="DutyFlowDocument"/> 执行完整静态校验。</summary>
    public static DutyFlowValidationResult Validate(
        DutyFlowDocument? document,
        DutyFlowValidationOptions? options = null)
    {
        var opt = options ?? DutyFlowValidationOptions.Default;
        var issues = new List<DutyFlowValidationIssue>();

        if (document is null)
        {
            issues.Add(Error("DF_NULL_DOCUMENT", string.Empty, "DutyFlowDocument must not be null."));
            return new DutyFlowValidationResult(issues);
        }

        if (document.SchemaVersion != DutyFlowDocument.CurrentSchemaVersion)
        {
            issues.Add(Error(
                "DF_SCHEMA_VERSION",
                string.Empty,
                $"Unsupported SchemaVersion {document.SchemaVersion}; expected {DutyFlowDocument.CurrentSchemaVersion}."));
        }

        if (document.TerritoryId == 0u)
            issues.Add(Error("DF_TERRITORY_ID", string.Empty, "TerritoryId must be greater than zero."));

        if (string.IsNullOrWhiteSpace(document.DutyKey))
            issues.Add(Error("DF_DUTY_KEY", string.Empty, "DutyKey must not be empty."));

        if (document.MinLevel is < 1 or > 100)
            issues.Add(Error("DF_MIN_LEVEL", string.Empty, $"MinLevel {document.MinLevel} must be within 1..100."));

        if (document.PartySize is < 1 or > 24)
            issues.Add(Error("DF_PARTY_SIZE", string.Empty, $"PartySize {document.PartySize} must be within 1..24."));

        ValidateRoleProfiles(document.RoleProfiles, issues);

        if (document.Nodes.Count == 0)
        {
            issues.Add(Error("DF_EMPTY_NODES", string.Empty, "Nodes list must contain at least one node."));
            return new DutyFlowValidationResult(issues);
        }

        var nodeIds = new Dictionary<string, int>(document.Nodes.Count, StringComparer.Ordinal);
        var maxJump = float.IsFinite(opt.MaxAdjacentJumpYalms) && opt.MaxAdjacentJumpYalms > 0f
            ? opt.MaxAdjacentJumpYalms
            : 120f;
        var maxJumpSq = maxJump * maxJump;
        var zeroEps = float.IsFinite(opt.ElevationZeroEpsilon) && opt.ElevationZeroEpsilon >= 0f
            ? opt.ElevationZeroEpsilon
            : 0.01f;

        var totalCoords = 0;
        var nonZeroElevationFound = false;

        for (var i = 0; i < document.Nodes.Count; i++)
        {
            var node = document.Nodes[i];
            if (node is null)
            {
                issues.Add(Error("DF_NULL_NODE", $"#{i}", "Node entry must not be null."));
                continue;
            }

            if (string.IsNullOrWhiteSpace(node.Id))
            {
                issues.Add(Error("DF_NODE_ID_EMPTY", $"#{i}", "Node Id must not be empty."));
            }
            else if (!nodeIds.TryAdd(node.Id, i))
            {
                issues.Add(Error("DF_NODE_ID_DUPLICATE", node.Id, $"Duplicate node Id '{node.Id}'."));
            }

            if (!node.Position.IsFinite)
            {
                issues.Add(Error("DF_NON_FINITE_POS", node.Id, "Node Position contains NaN or Infinity."));
            }
            else
            {
                totalCoords++;
                if (MathF.Abs(node.Position.Y) > zeroEps)
                    nonZeroElevationFound = true;
            }

            if (!float.IsFinite(node.ToleranceYalms) || node.ToleranceYalms <= 0f)
                issues.Add(Error("DF_INVALID_TOLERANCE", node.Id, "ToleranceYalms must be finite and greater than zero."));

            ValidateNodeSpecificFields(node, ref totalCoords, ref nonZeroElevationFound, zeroEps, issues);
        }

        // 检查相邻节点衔接与显式后继引用合法性。
        for (var i = 0; i < document.Nodes.Count; i++)
        {
            var node = document.Nodes[i];
            if (node is null)
                continue;

            if (!string.IsNullOrWhiteSpace(node.NextNodeId))
            {
                if (!nodeIds.ContainsKey(node.NextNodeId))
                {
                    issues.Add(Error(
                        "DF_NEXT_NODE_MISSING",
                        node.Id,
                        $"NextNodeId '{node.NextNodeId}' does not exist in document."));
                }
                else if (string.Equals(node.NextNodeId, node.Id, StringComparison.Ordinal))
                {
                    issues.Add(Error("DF_SELF_LOOP", node.Id, $"Node '{node.Id}' references itself as NextNodeId."));
                }
            }

            if (i == 0)
                continue;

            var prev = document.Nodes[i - 1];
            if (prev is null || !prev.Position.IsFinite || !node.Position.IsFinite)
                continue;

            // 若上一个节点显式跳转到了别处，不按数组相邻做跳距检查。
            if (!string.IsNullOrWhiteSpace(prev.NextNodeId) &&
                !string.Equals(prev.NextNodeId, node.Id, StringComparison.Ordinal))
                continue;

            var prevIsWarp = IsWarpNode(prev);
            var nodeIsWarp = IsWarpNode(node);
            var isSeparatedByWarp = prevIsWarp || nodeIsWarp;

            // 首领房高度恰为 0、而直接相连的上一节点在另一层：多半是高度没采到。
            if (!isSeparatedByWarp
                && node.Kind == DutyFlowNodeKind.BossArena
                && MathF.Abs(node.Position.Y) <= zeroEps
                && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms)
            {
                issues.Add(Warn(
                    "DF_SUSPECT_BOSS_FLOOR",
                    node.Id,
                    $"Boss node '{node.Id}' has Y=0 while the previous node is at Y={prev.Position.Y:F1}."));
            }

            if (!isSeparatedByWarp)
            {
                var distSq = DutyFlowVector3.HorizontalDistanceSquared(prev.Position, node.Position);
                if (distSq > maxJumpSq)
                {
                    var dist = MathF.Sqrt(distSq);
                    issues.Add(Error(
                        "DF_DISCONTINUOUS_NODES",
                        node.Id,
                        $"Distance {dist:F1}y from '{prev.Id}' to '{node.Id}' exceeds MaxAdjacentJumpYalms ({maxJump:F1}y) without a Shortcut/Transition/Portal/Lift node."));
                }

                // 仅在陡峭竖直落差（高差超过阈值且大于水平距离）时告警，避免误报正常楼梯步行。
                var deltaY = MathF.Abs(node.Position.Y - prev.Position.Y);
                if (deltaY > LargeElevationStepYalms && deltaY * deltaY > distSq)
                {
                    issues.Add(Warn(
                        "DF_LARGE_ELEVATION_STEP",
                        node.Id,
                        $"Steep elevation change {deltaY:F1}y from '{prev.Id}' to '{node.Id}' exceeds {LargeElevationStepYalms:F1}y and horizontal distance."));
                }
            }
            else if (prevIsWarp && prev.ExpectedDestination is { IsFinite: true } landing && !nodeIsWarp)
            {
                var landingDistSq = DutyFlowVector3.HorizontalDistanceSquared(landing, node.Position);
                if (landingDistSq > maxJumpSq)
                {
                    var landingDist = MathF.Sqrt(landingDistSq);
                    issues.Add(Error(
                        "DF_DISCONTINUOUS_NODES",
                        node.Id,
                        $"Distance {landingDist:F1}y from '{prev.Id}' ExpectedDestination to '{node.Id}' exceeds MaxAdjacentJumpYalms ({maxJump:F1}y)."));
                }
            }

            // 检查跨节点折返路点：上一节点落地/锚点到本节点第一个 waypoint 明显绕回或倒退（排除多层合法盘旋坡道）。
            if (node.Kind == DutyFlowNodeKind.PullAnchor && node.Waypoints.Count > 0 && node.Waypoints[0].IsFinite)
            {
                var prevAnchor = prev.ExpectedDestination is { IsFinite: true } dest ? dest : prev.Position;
                var wp0 = node.Waypoints[0];
                var dPrevWp0 = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(prevAnchor, wp0));
                var dPrevPos = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(prevAnchor, node.Position));
                var dWp0Pos = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(wp0, node.Position));
                if (dWp0Pos > dPrevPos + BacktrackDistanceThresholdYalms && dPrevWp0 > BacktrackDistanceThresholdYalms)
                {
                    var sameFloor = MathF.Abs(node.Position.Y - prevAnchor.Y) <= SuspectFloorDeltaYalms;
                    var minY = MathF.Min(prevAnchor.Y, node.Position.Y) - 1f;
                    var maxY = MathF.Max(prevAnchor.Y, node.Position.Y) + 1f;
                    var monotonicY = wp0.Y >= minY && wp0.Y <= maxY;
                    if (sameFloor || dPrevPos <= 1f || !monotonicY)
                    {
                        issues.Add(Warn(
                            "DF_BACKTRACK_WAYPOINT",
                            node.Id,
                            $"Waypoint[0] of '{node.Id}' backtracks {dPrevWp0:F1}y from '{prev.Id}' (dPrevPos={dPrevPos:F1}y, dWp0Pos={dWp0Pos:F1}y)."));
                    }
                }
            }
        }

        // 检查全图海拔异常塌缩为 Y=0。
        if (!document.AllowZeroElevation
            && document.Nodes.Count >= Math.Max(1, opt.MinNodesForElevationCheck)
            && totalCoords > 0
            && !nonZeroElevationFound)
        {
            issues.Add(Error(
                "DF_ZERO_ELEVATION_COLLAPSE",
                string.Empty,
                $"All {totalCoords} node coordinates have Y=0 (within {zeroEps}). Set AllowZeroElevation=true only for genuinely flat duties."));
        }

        // 检测 NextNodeId 构成的环路。
        DetectCycles(document.Nodes, nodeIds, issues);

        return new DutyFlowValidationResult(issues);
    }

    private static void ValidateRoleProfiles(List<DutyFlowRoleProfile> profiles, List<DutyFlowValidationIssue> issues)
    {
        for (var i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            if (p is null)
            {
                issues.Add(Error("DF_NULL_ROLE_PROFILE", $"role#{i}", "RoleProfile entry must not be null."));
                continue;
            }

            if (!float.IsFinite(p.MaxHealerDistanceYalms) || p.MaxHealerDistanceYalms <= 0f)
                issues.Add(Error("DF_ROLE_HEALER_DIST", p.Role.ToString(), "MaxHealerDistanceYalms must be finite and positive."));

            if (!float.IsFinite(p.FollowOffsetFromTankYalms))
                issues.Add(Error("DF_ROLE_FOLLOW_OFFSET", p.Role.ToString(), "FollowOffsetFromTankYalms must be finite."));

            if (!float.IsFinite(p.EngageDistanceYalms) || p.EngageDistanceYalms <= 0f)
                issues.Add(Error("DF_ROLE_ENGAGE_DIST", p.Role.ToString(), "EngageDistanceYalms must be finite and positive."));

            if (!float.IsFinite(p.WaitForHealerMpRatio) || p.WaitForHealerMpRatio is < 0f or > 1f)
                issues.Add(Error("DF_ROLE_HEALER_MP", p.Role.ToString(), "WaitForHealerMpRatio must be within 0..1."));
        }
    }

    private static void ValidateNodeSpecificFields(
        DutyFlowNode node,
        ref int totalCoords,
        ref bool nonZeroElevationFound,
        float zeroEps,
        List<DutyFlowValidationIssue> issues)
    {
        for (var w = 0; w < node.Waypoints.Count; w++)
        {
            var wp = node.Waypoints[w];
            if (!wp.IsFinite)
            {
                issues.Add(Error("DF_NON_FINITE_WAYPOINT", node.Id, $"Waypoint[{w}] contains NaN or Infinity."));
                continue;
            }

            totalCoords++;
            if (MathF.Abs(wp.Y) > zeroEps)
                nonZeroElevationFound = true;
        }

        if (node.ExpectedDestination is { } dest)
        {
            if (!dest.IsFinite)
            {
                issues.Add(Error("DF_NON_FINITE_DEST", node.Id, "ExpectedDestination contains NaN or Infinity."));
            }
            else
            {
                totalCoords++;
                if (MathF.Abs(dest.Y) > zeroEps)
                    nonZeroElevationFound = true;
            }
        }

        switch (node.Kind)
        {
            case DutyFlowNodeKind.PullAnchor:
                if (!float.IsFinite(node.ClearRadiusYalms) || node.ClearRadiusYalms <= 0f)
                    issues.Add(Error("DF_INVALID_CLEAR_RADIUS", node.Id, "ClearRadiusYalms must be finite and positive."));
                break;

            case DutyFlowNodeKind.Interactable:
                if (!float.IsFinite(node.MaxInteractDistanceYalms) || node.MaxInteractDistanceYalms <= 0f)
                    issues.Add(Error("DF_INVALID_INTERACT_DIST", node.Id, "MaxInteractDistanceYalms must be finite and positive."));
                if (!float.IsFinite(node.SearchRadiusYalms) || node.SearchRadiusYalms <= 0f)
                    issues.Add(Error("DF_INVALID_SEARCH_RADIUS", node.Id, "SearchRadiusYalms must be finite and positive."));
                if (!float.IsFinite(node.InteractTimeoutSec) || node.InteractTimeoutSec <= 0f)
                    issues.Add(Error("DF_INVALID_INTERACT_TIMEOUT", node.Id, "InteractTimeoutSec must be finite and positive."));
                break;

            case DutyFlowNodeKind.BossArena:
                ValidateArenaBounds(node, issues);
                if (node.WaitForParty && (!float.IsFinite(node.PartyGatherDistanceYalms) || node.PartyGatherDistanceYalms <= 0f))
                    issues.Add(Error("DF_INVALID_GATHER_DIST", node.Id, "PartyGatherDistanceYalms must be finite and positive."));
                break;

            case DutyFlowNodeKind.Shortcut:
            case DutyFlowNodeKind.Transition:
                if (!float.IsFinite(node.TransitionTimeoutSec) || node.TransitionTimeoutSec <= 0f)
                    issues.Add(Error("DF_INVALID_TRANSITION_TIMEOUT", node.Id, "TransitionTimeoutSec must be finite and positive."));
                if (!float.IsFinite(node.TransitionMinDisplacementYalms) || node.TransitionMinDisplacementYalms < 0f)
                    issues.Add(Error("DF_INVALID_TRANSITION_DISP", node.Id, "TransitionMinDisplacementYalms must be finite and non-negative."));
                if (node.ExpectedDestination is null)
                    issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' does not specify ExpectedDestination."));
                break;

            case DutyFlowNodeKind.Wait:
                if (!float.IsFinite(node.WaitTimeoutSec) || node.WaitTimeoutSec <= 0f)
                    issues.Add(Error("DF_INVALID_WAIT_TIMEOUT", node.Id, "WaitTimeoutSec must be finite and positive."));
                if (!float.IsFinite(node.WaitThreshold) || node.WaitThreshold < 0f)
                    issues.Add(Error("DF_INVALID_WAIT_THRESHOLD", node.Id, "WaitThreshold must be finite and non-negative."));
                break;

            default:
                issues.Add(Error("DF_UNKNOWN_NODE_KIND", node.Id, $"Unknown node Kind '{node.Kind}'."));
                break;
        }
    }

    private static void ValidateArenaBounds(DutyFlowNode node, List<DutyFlowValidationIssue> issues)
    {
        var bounds = node.ArenaBounds;
        if (bounds is null)
            return;

        if (!bounds.Center.IsFinite)
            issues.Add(Error("DF_NON_FINITE_ARENA_CENTER", node.Id, "ArenaBounds.Center contains NaN or Infinity."));

        switch (bounds.Shape)
        {
            case DutyArenaShape.Unbounded:
                break;

            case DutyArenaShape.Circle:
                if (!float.IsFinite(bounds.Radius) || bounds.Radius <= 0f)
                    issues.Add(Error("DF_INVALID_ARENA_RADIUS", node.Id, "Circle ArenaBounds.Radius must be finite and positive."));
                break;

            case DutyArenaShape.Rect:
                if (!float.IsFinite(bounds.HalfWidth) || bounds.HalfWidth <= 0f
                    || !float.IsFinite(bounds.HalfDepth) || bounds.HalfDepth <= 0f
                    || !float.IsFinite(bounds.RotationRad))
                {
                    issues.Add(Error("DF_INVALID_ARENA_RECT", node.Id, "Rect ArenaBounds HalfWidth/HalfDepth must be positive and finite, RotationRad finite."));
                }
                break;

            case DutyArenaShape.ConvexPolygon:
                if (bounds.Vertices.Count < 3)
                {
                    issues.Add(Error("DF_INVALID_ARENA_POLY", node.Id, "ConvexPolygon ArenaBounds requires at least 3 vertices."));
                }
                else
                {
                    for (var v = 0; v < bounds.Vertices.Count; v++)
                    {
                        if (!bounds.Vertices[v].IsFinite)
                            issues.Add(Error("DF_NON_FINITE_ARENA_VERTEX", node.Id, $"ArenaBounds.Vertices[{v}] contains NaN or Infinity."));
                    }
                }
                break;

            default:
                issues.Add(Error("DF_UNKNOWN_ARENA_SHAPE", node.Id, $"Unknown ArenaBounds.Shape '{bounds.Shape}'."));
                break;
        }
    }

    private static void DetectCycles(
        List<DutyFlowNode> nodes,
        Dictionary<string, int> nodeIds,
        List<DutyFlowValidationIssue> issues)
    {
        var state = new byte[nodes.Count]; // 0=unvisited, 1=visiting, 2=visited
        for (var start = 0; start < nodes.Count; start++)
        {
            if (state[start] != 0)
                continue;

            var cursor = start;
            var trail = new List<int>();
            while (cursor >= 0 && cursor < nodes.Count)
            {
                if (state[cursor] == 2)
                    break;

                if (state[cursor] == 1)
                {
                    var node = nodes[cursor];
                    issues.Add(Error("DF_CYCLE_DETECTED", node?.Id ?? $"#{cursor}", "Node transition graph contains a cycle."));
                    break;
                }

                state[cursor] = 1;
                trail.Add(cursor);

                var current = nodes[cursor];
                if (current is null)
                    break;

                if (!string.IsNullOrWhiteSpace(current.NextNodeId))
                {
                    if (!nodeIds.TryGetValue(current.NextNodeId, out cursor))
                        break;
                }
                else if (cursor + 1 < nodes.Count)
                {
                    cursor++;
                }
                else
                {
                    break;
                }
            }

            for (var t = 0; t < trail.Count; t++)
                state[trail[t]] = 2;
        }
    }

    private static bool IsWarpNode(DutyFlowNode node) =>
        node.Kind is DutyFlowNodeKind.Shortcut or DutyFlowNodeKind.Transition
        || (node.Kind == DutyFlowNodeKind.Interactable
            && node.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift);

    private static DutyFlowValidationIssue Error(string code, string nodeId, string message) =>
        new(DutyFlowValidationSeverity.Error, code, nodeId, message);

    private static DutyFlowValidationIssue Warn(string code, string nodeId, string message) =>
        new(DutyFlowValidationSeverity.Warning, code, nodeId, message);
}
