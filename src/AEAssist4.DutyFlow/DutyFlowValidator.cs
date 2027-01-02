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

    /// <summary>非传送/转场节点间允许的最大水平直连距离（yalms）。</summary>
    public float MaxAdjacentJumpYalms { get; init; }

    /// <summary>判定海拔是否为 0 的绝对误差阈值。</summary>
    public float ElevationZeroEpsilon { get; init; }

    /// <summary>触发全图 Y=0 塌缩检查所需的最小节点数。</summary>
    public int MinNodesForElevationCheck { get; init; }
}

/// <summary>纯 JSON 副本流程文档严格校验器。</summary>
public static class DutyFlowValidator
{
    /// <summary>节点到达容差下限（不低于运动仲裁最大到达死区，避免停步死区大于节点容差造成永久死锁）。</summary>
    public const float MinNodeToleranceYalms = 0.45f;

    private const float SuspectFloorDeltaYalms = 5f;
    private const float LargeElevationStepYalms = 15f;
    private const float SteepModerateElevationStepYalms = 25f;
    private const float ExtremeElevationStepYalms = 35f;
    private const float ShortRangeSteepDistanceYalms = 15f;
    private const float VerticalWallHorizontalThresholdYalms = 5f;
    private const float BacktrackDistanceThresholdYalms = 15f;
    private const float WaypointOvershootExtraYalms = 30f;
    private const float WaypointOvershootMinTailYalms = 35f;
    private const float PingPongReturnRadiusYalms = 2f;
    private const float PingPongMinExcursionYalms = 15f;
    private const float CopiedWarpPosThresholdYalms = 0.5f;
    private const float ArenaContainmentEpsilonYalms = 0.05f;
    private const uint EntranceShortcutDataId = 2000700u;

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
        if (document.RouteChests is { } chests && (chests.Count > 128 || chests.Any(p => !p.IsFinite)))
            issues.Add(Error("DF_ROUTE_CHESTS", string.Empty, "Expected at most 128 finite route chest positions."));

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

            if (!float.IsFinite(node.ToleranceYalms) || node.ToleranceYalms < MinNodeToleranceYalms)
                issues.Add(Error("DF_INVALID_TOLERANCE", node.Id, $"ToleranceYalms must be finite and at least {MinNodeToleranceYalms:F2} yalms."));

            ValidateNodeSpecificFields(node, ref totalCoords, ref nonZeroElevationFound, zeroEps, issues);
        }

        var allowDirectTeleport = document.RequiresDirectTeleport;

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
            {
                // 首节点自带多个路点时同样校验路点链跳距、垂直墙与过冲折返（直接传送流程跳过步行连续性约束）。
                if (!allowDirectTeleport)
                {
                    ValidateWaypointSegments(node, prevAnchor: null, prevId: null, maxJump, maxJumpSq, issues);
                    if (node.Kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition
                        && node.Waypoints.Count >= 2
                        && node.Waypoints[0].IsFinite)
                    {
                        ValidateWaypointBacktrackAndOvershoot(node, $"{node.Id}.waypoints[0]", node.Waypoints[0], issues, startIndex: 1);
                    }
                }
                continue;
            }

            var prev = document.Nodes[i - 1];
            if (prev is null || !prev.Position.IsFinite || !node.Position.IsFinite)
                continue;

            if (allowDirectTeleport)
                continue;

            // 若上一个节点显式跳转到了别处，按显式目标节点检查跳距与高差，不按数组相邻检查。
            if (!string.IsNullOrWhiteSpace(prev.NextNodeId) &&
                !string.Equals(prev.NextNodeId, node.Id, StringComparison.Ordinal))
            {
                ValidateWaypointSegments(node, prevAnchor: null, prevId: null, maxJump, maxJumpSq, issues);
                if (nodeIds.TryGetValue(prev.NextNodeId, out var explicitTargetIndex)
                    && document.Nodes[explicitTargetIndex] is { Position.IsFinite: true } explicitTarget)
                {
                    var prevWarpExplicit = IsWarpNode(prev);
                    var targetWarpExplicit = IsWarpNode(explicitTarget);
                    if (!prevWarpExplicit && !targetWarpExplicit)
                    {
                        var expDistSq = DutyFlowGeometry.HorizontalDistanceSquared(prev.Position, explicitTarget.Position);
                        if (expDistSq > maxJumpSq)
                        {
                            issues.Add(Error(
                                "DF_DISCONTINUOUS_NODES",
                                explicitTarget.Id,
                                $"Explicit jump distance {MathF.Sqrt(expDistSq):F1}y from '{prev.Id}' to '{explicitTarget.Id}' exceeds MaxAdjacentJumpYalms ({maxJump:F1}y) without a Shortcut/Transition/Portal/Lift node."));
                        }

                        if (explicitTarget.Waypoints.Count == 0)
                            ValidateElevationTransition(prev.Position, explicitTarget.Position, prev.Id, explicitTarget.Id, issues, explicitTarget.TransitionKind);
                    }
                    else if (prevWarpExplicit && prev.ExpectedDestination is { IsFinite: true } explicitLanding && !targetWarpExplicit)
                    {
                        var expLandingDistSq = DutyFlowGeometry.HorizontalDistanceSquared(explicitLanding, explicitTarget.Position);
                        if (expLandingDistSq > maxJumpSq)
                        {
                            issues.Add(Error(
                                "DF_DISCONTINUOUS_NODES",
                                explicitTarget.Id,
                                $"Explicit jump distance {MathF.Sqrt(expLandingDistSq):F1}y from '{prev.Id}' ExpectedDestination to '{explicitTarget.Id}' exceeds MaxAdjacentJumpYalms ({maxJump:F1}y)."));
                        }

                        if (explicitTarget.Waypoints.Count == 0)
                            ValidateElevationTransition(explicitLanding, explicitTarget.Position, prev.Id, explicitTarget.Id, issues, explicitTarget.TransitionKind);
                    }
                }
                continue;
            }

            var prevIsWarp = IsWarpNode(prev);
            var nodeIsWarp = IsWarpNode(node);
            var isSeparatedByWarp = prevIsWarp || nodeIsWarp;

            // 首领房高度恰为 0、而直接相连的上一节点在另一层：多半是高度没采到。
            if (!document.AllowZeroElevation
                && !isSeparatedByWarp
                && node.Kind == DutyFlowNodeKind.BossArena
                && MathF.Abs(node.Position.Y) <= zeroEps
                && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms)
            {
                issues.Add(Warn(
                    "DF_SUSPECT_BOSS_FLOOR",
                    node.Id,
                    $"Boss node '{node.Id}' has Y=0 while the previous node is at Y={prev.Position.Y:F1}."));
            }

            // 非首领节点高度恰为 0、而前后非传送相邻节点均在另一层：多半是高度丢失。
            if (!document.AllowZeroElevation
                && !isSeparatedByWarp
                && node.Kind != DutyFlowNodeKind.BossArena
                && i + 1 < document.Nodes.Count
                && document.Nodes[i + 1] is { Position.IsFinite: true } next
                && !IsWarpNode(next)
                && (string.IsNullOrWhiteSpace(node.NextNodeId) || string.Equals(node.NextNodeId, next.Id, StringComparison.Ordinal))
                && MathF.Abs(node.Position.Y) <= zeroEps
                && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms
                && MathF.Abs(next.Position.Y) > SuspectFloorDeltaYalms)
            {
                issues.Add(Warn(
                    "DF_SUSPECT_ZERO_FLOOR",
                    node.Id,
                    $"Node '{node.Id}' has Y=0 while neighbors '{prev.Id}' (Y={prev.Position.Y:F1}) and '{next.Id}' (Y={next.Position.Y:F1}) are off zero."));
            }

            // 步行踩点转场若直接复制了前一个 Boss/交互节点坐标，多半未走到真实传送触发盒。
            if (node.Kind == DutyFlowNodeKind.Transition
                && node.DataId == 0u
                && !node.UseReturnSpell
                && node.TransitionKind is not (DutyTransitionKind.CliffDrop or DutyTransitionKind.VerticalLift or DutyTransitionKind.ReturnSpell)
                && prev.Kind is DutyFlowNodeKind.BossArena or DutyFlowNodeKind.Interactable
                && !string.Equals(node.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase)
                && DutyFlowVector3.HorizontalDistanceSquared(prev.Position, node.Position) < CopiedWarpPosThresholdYalms * CopiedWarpPosThresholdYalms)
            {
                issues.Add(Warn(
                    "DF_WARP_COPIED_BOSS_POS",
                    node.Id,
                    $"Walk-in transition '{node.Id}' copies preceding {prev.Kind} '{prev.Id}' position without cutscene_transition label."));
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

                if (node.Waypoints.Count == 0)
                    ValidateElevationTransition(prev.Position, node.Position, prev.Id, node.Id, issues, node.TransitionKind);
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

                if (node.Waypoints.Count == 0)
                    ValidateElevationTransition(landing, node.Position, prev.Id, node.Id, issues, node.TransitionKind);
            }
            else if (!prevIsWarp && nodeIsWarp && !node.UseReturnSpell && node.TransitionKind != DutyTransitionKind.ReturnSpell
                && !string.Equals(node.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase))
            {
                // 走向传送/捷径入口自身仍是地面步行，若没有路点则校验直连高差（CliffDrop 显式允许向下落差）。
                if (node.Waypoints.Count == 0)
                    ValidateElevationTransition(prev.Position, node.Position, prev.Id, node.Id, issues, node.TransitionKind);
            }

            var hasReachablePrevAnchor = !prevIsWarp || prev.ExpectedDestination is { IsFinite: true };
            var prevAnchorForWaypoints = prevIsWarp ? prev.ExpectedDestination : prev.Position;
            ValidateWaypointSegments(
                node,
                hasReachablePrevAnchor ? prevAnchorForWaypoints : null,
                hasReachablePrevAnchor ? prev.Id : null,
                maxJump,
                maxJumpSq,
                issues);

            // 检查跨节点折返与过冲路点：覆盖全部 waypoints（排除多层合法盘旋坡道）。
            if (node.Kind is DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Transition
                && node.Waypoints.Count > 0
                && hasReachablePrevAnchor
                && prevAnchorForWaypoints is { IsFinite: true } prevAnchor)
            {
                ValidateWaypointBacktrackAndOvershoot(node, prev.Id, prevAnchor, issues);
            }

            // 检测无交互目的的 A -> B -> A 往返乒乓节点。
            if (i >= 2)
            {
                var prev2 = document.Nodes[i - 2];
                if (prev2 is { Position.IsFinite: true }
                    && (string.IsNullOrWhiteSpace(prev2.NextNodeId) || string.Equals(prev2.NextNodeId, prev.Id, StringComparison.Ordinal))
                    && !IsWarpNode(prev2) && !prevIsWarp && !nodeIsWarp
                    && prev.Kind is not (DutyFlowNodeKind.Interactable or DutyFlowNodeKind.BossArena or DutyFlowNodeKind.Script))
                {
                    var acSq = DutyFlowVector3.HorizontalDistanceSquared(prev2.Position, node.Position);
                    var abSq = DutyFlowVector3.HorizontalDistanceSquared(prev2.Position, prev.Position);
                    if (acSq < PingPongReturnRadiusYalms * PingPongReturnRadiusYalms
                        && MathF.Abs(prev2.Position.Y - node.Position.Y) <= SuspectFloorDeltaYalms
                        && abSq > PingPongMinExcursionYalms * PingPongMinExcursionYalms)
                    {
                        var ab = MathF.Sqrt(abSq);
                        issues.Add(Warn(
                            "DF_PING_PONG_ROUTE",
                            node.Id,
                            $"Ping-pong route detected: '{prev2.Id}' -> '{prev.Id}' ({ab:F1}y) -> '{node.Id}' returns to origin without an Interactable detour."));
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

        // 检测 NextNodeId 构成的环路与从入口不可达的孤立节点。
        DetectCycles(document.Nodes, nodeIds, issues);
        DetectUnreachableNodes(document.Nodes, nodeIds, issues);

        return new DutyFlowValidationResult(issues);
    }

    private static void ValidateRoleProfiles(List<DutyFlowRoleProfile> profiles, List<DutyFlowValidationIssue> issues)
    {
        var seenRoles = new HashSet<DutyFlowRoleCategory>();
        for (var i = 0; i < profiles.Count; i++)
        {
            var p = profiles[i];
            if (p is null)
            {
                issues.Add(Error("DF_NULL_ROLE_PROFILE", $"role#{i}", "RoleProfile entry must not be null."));
                continue;
            }

            if (!seenRoles.Add(p.Role))
                issues.Add(Error("DF_DUPLICATE_ROLE_PROFILE", p.Role.ToString(), $"Duplicate RoleProfile entry for role '{p.Role}'."));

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

        if (node.DataId == EntranceShortcutDataId && !node.RequiresYesNo)
        {
            issues.Add(Warn(
                "DF_SHORTCUT_MISSING_YESNO",
                node.Id,
                $"Entrance shortcut node '{node.Id}' (DataId={EntranceShortcutDataId}) must set RequiresYesNo=true."));
        }

        if (IsWarpNode(node)
            && node.Position.IsFinite
            && node.ExpectedDestination is { IsFinite: true } warpDest
            && float.IsFinite(node.TransitionMinDisplacementYalms)
            && node.TransitionMinDisplacementYalms > 0f)
        {
            var dx = warpDest.X - node.Position.X;
            var dy = warpDest.Y - node.Position.Y;
            var dz = warpDest.Z - node.Position.Z;
            var dist3DSq = (dx * dx) + (dy * dy) + (dz * dz);
            if (dist3DSq < node.TransitionMinDisplacementYalms * node.TransitionMinDisplacementYalms)
            {
                issues.Add(Warn(
                    "DF_WARP_SELF_DEST",
                    node.Id,
                    $"Warp node '{node.Id}' ExpectedDestination is only {MathF.Sqrt(dist3DSq):F1}y from Position (< TransitionMinDisplacementYalms {node.TransitionMinDisplacementYalms:F1}y)."));
            }
        }

        if (!Enum.IsDefined(node.NavigationMode))
            issues.Add(Error("DF_UNKNOWN_NAV_MODE", node.Id, $"Unknown NavigationMode '{node.NavigationMode}'."));
        else if (node.BypassNavmesh && node.NavigationMode == DutyFlowNavigationMode.Navex)
            issues.Add(Warn("DF_CONFLICTING_NAV_MODE", node.Id, "BypassNavmesh=true conflicts with NavigationMode=Navex."));

        if (!Enum.IsDefined(node.TransitionKind))
        {
            issues.Add(Error("DF_UNKNOWN_TRANSITION_KIND", node.Id, $"Unknown TransitionKind '{node.TransitionKind}'."));
        }
        else if (node.TransitionKind == DutyTransitionKind.CliffDrop)
        {
            if (node.ExpectedDestination is null)
            {
                issues.Add(Error(
                    "DF_CLIFF_DROP_MISSING_DEST",
                    node.Id,
                    $"CliffDrop node '{node.Id}' must specify an explicit ExpectedDestination drop target."));
            }
            else if (node.ExpectedDestination.Value.IsFinite
                && node.Position.IsFinite
                && node.ExpectedDestination.Value.Y >= node.Position.Y)
            {
                issues.Add(Warn(
                    "DF_CLIFF_DROP_NOT_DOWNWARD",
                    node.Id,
                    $"CliffDrop node '{node.Id}' ExpectedDestination Y={node.ExpectedDestination.Value.Y:F1} is not below Position Y={node.Position.Y:F1}."));
            }
        }

        if (node.TransitionKind != DutyTransitionKind.Auto
            && node.Kind is not (DutyFlowNodeKind.Transition or DutyFlowNodeKind.Interactable or DutyFlowNodeKind.Shortcut))
        {
            issues.Add(Warn("DF_UNUSED_TRANSITION_KIND", node.Id, $"TransitionKind '{node.TransitionKind}' only applies to Transition, Interactable, or Shortcut nodes."));
        }

        var isReturnNode = node.UseReturnSpell || node.TransitionKind == DutyTransitionKind.ReturnSpell;
        var effectiveDirectWalk = node.BypassNavmesh || node.NavigationMode == DutyFlowNavigationMode.DirectWalk;
        if (!float.IsFinite(node.DirectMoveDurationSec) || node.DirectMoveDurationSec < 0f)
            issues.Add(Error("DF_INVALID_DIRECT_MOVE_DURATION", node.Id, "DirectMoveDurationSec must be finite and non-negative."));
        else if (node.DirectMoveDurationSec > 0f
            && (node.Kind != DutyFlowNodeKind.Transition || !effectiveDirectWalk || node.DataId != 0u || isReturnNode))
            issues.Add(Warn("DF_UNUSED_DIRECT_MOVE_DURATION", node.Id, "DirectMoveDurationSec only applies to walk-in Transition nodes with BypassNavmesh=true or NavigationMode=DirectWalk, DataId=0, and non-return transition."));

        if (!float.IsFinite(node.PostCombatWaveGraceSec) || node.PostCombatWaveGraceSec < 0f)
            issues.Add(Error("DF_INVALID_WAVE_GRACE", node.Id, "PostCombatWaveGraceSec must be finite and non-negative."));
        else if (node.PostCombatWaveGraceSec > 0f && node.Kind != DutyFlowNodeKind.PullAnchor)
            issues.Add(Warn("DF_UNUSED_WAVE_GRACE", node.Id, "PostCombatWaveGraceSec only applies to PullAnchor nodes."));

        if (node.Optional && node.Kind != DutyFlowNodeKind.Interactable)
            issues.Add(Warn("DF_UNUSED_OPTIONAL", node.Id, "Optional only applies to Interactable nodes."));

        if (node.ContinueOnTimeout && node.Kind != DutyFlowNodeKind.Wait)
            issues.Add(Warn("DF_UNUSED_CONTINUE_ON_TIMEOUT", node.Id, "ContinueOnTimeout only applies to Wait nodes."));

        if (node.HoldPositionDuringWait && node.Kind != DutyFlowNodeKind.Wait)
            issues.Add(Warn("DF_UNUSED_HOLD_POS_WAIT", node.Id, "HoldPositionDuringWait only applies to Wait nodes."));

        if (node.IgnoreCombat && node.Kind is not (DutyFlowNodeKind.PullAnchor or DutyFlowNodeKind.Wait))
            issues.Add(Warn("DF_UNUSED_IGNORE_COMBAT", node.Id, "IgnoreCombat only applies to PullAnchor and Wait nodes."));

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
                if (node.Optional && (!float.IsFinite(node.MissingSkipTimeoutSec) || node.MissingSkipTimeoutSec < 0.5f))
                    issues.Add(Error("DF_INVALID_SKIP_TIMEOUT", node.Id, "MissingSkipTimeoutSec must be finite and at least 0.5s when Optional is true."));
                if (IsWarpNode(node) && node.ExpectedDestination is null && node.TransitionKind != DutyTransitionKind.CliffDrop)
                    issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' does not specify ExpectedDestination."));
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
                if (node.ExpectedDestination is null && node.TransitionKind != DutyTransitionKind.CliffDrop)
                    issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' does not specify ExpectedDestination."));
                break;

            case DutyFlowNodeKind.Wait:
                if (!float.IsFinite(node.WaitTimeoutSec) || node.WaitTimeoutSec <= 0f)
                    issues.Add(Error("DF_INVALID_WAIT_TIMEOUT", node.Id, "WaitTimeoutSec must be finite and positive."));
                if (!float.IsFinite(node.WaitThreshold) || node.WaitThreshold < 0f)
                    issues.Add(Error("DF_INVALID_WAIT_THRESHOLD", node.Id, "WaitThreshold must be finite and non-negative."));
                break;

            case DutyFlowNodeKind.Script:
                if (string.IsNullOrWhiteSpace(node.ScriptKey))
                    issues.Add(Error("DF_SCRIPT_KEY_EMPTY", node.Id, "Script node requires a non-empty ScriptKey."));
                if (string.IsNullOrWhiteSpace(node.ScriptStep))
                    issues.Add(Error("DF_SCRIPT_STEP_EMPTY", node.Id, "Script node requires a non-empty ScriptStep."));
                if (!float.IsFinite(node.ScriptTimeoutSec) || node.ScriptTimeoutSec <= 0f)
                    issues.Add(Error("DF_INVALID_SCRIPT_TIMEOUT", node.Id, "ScriptTimeoutSec must be finite and positive."));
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
        {
            issues.Add(Error("DF_NON_FINITE_ARENA_CENTER", node.Id, "ArenaBounds.Center contains NaN or Infinity."));
            return;
        }

        var geometryValid = true;
        switch (bounds.Shape)
        {
            case DutyArenaShape.Unbounded:
                return;

            case DutyArenaShape.Circle:
                if (!float.IsFinite(bounds.Radius) || bounds.Radius <= 0f)
                {
                    issues.Add(Error("DF_INVALID_ARENA_RADIUS", node.Id, "Circle ArenaBounds.Radius must be finite and positive."));
                    geometryValid = false;
                }
                break;

            case DutyArenaShape.Rect:
                if (!float.IsFinite(bounds.HalfWidth) || bounds.HalfWidth <= 0f
                    || !float.IsFinite(bounds.HalfDepth) || bounds.HalfDepth <= 0f
                    || !float.IsFinite(bounds.RotationRad))
                {
                    issues.Add(Error("DF_INVALID_ARENA_RECT", node.Id, "Rect ArenaBounds HalfWidth/HalfDepth must be positive and finite, RotationRad finite."));
                    geometryValid = false;
                }
                break;

            case DutyArenaShape.ConvexPolygon:
                if (bounds.Vertices.Count < 3)
                {
                    issues.Add(Error("DF_INVALID_ARENA_POLY", node.Id, "ConvexPolygon ArenaBounds requires at least 3 vertices."));
                    geometryValid = false;
                }
                else
                {
                    for (var v = 0; v < bounds.Vertices.Count; v++)
                    {
                        if (!bounds.Vertices[v].IsFinite)
                        {
                            issues.Add(Error("DF_NON_FINITE_ARENA_VERTEX", node.Id, $"ArenaBounds.Vertices[{v}] contains NaN or Infinity."));
                            geometryValid = false;
                        }
                    }

                    if (geometryValid && !DutyFlowGeometry.IsPolygonNonDegenerateConvexXZ(bounds.Vertices))
                    {
                        issues.Add(Error("DF_INVALID_ARENA_POLY", node.Id, "ConvexPolygon ArenaBounds must have non-zero area and be convex in XZ."));
                        geometryValid = false;
                    }
                }
                break;

            default:
                issues.Add(Error("DF_UNKNOWN_ARENA_SHAPE", node.Id, $"Unknown ArenaBounds.Shape '{bounds.Shape}'."));
                geometryValid = false;
                break;
        }

        if (geometryValid && node.Position.IsFinite && !IsPositionInsideArenaBounds(node.Position, bounds))
        {
            issues.Add(Error(
                "DF_BOSS_POS_OUTSIDE_ARENA",
                node.Id,
                $"BossArena '{node.Id}' Position ({node.Position.X:F2}, {node.Position.Y:F2}, {node.Position.Z:F2}) lies outside its {bounds.Shape} ArenaBounds centered at ({bounds.Center.X:F2}, {bounds.Center.Y:F2}, {bounds.Center.Z:F2})."));
        }
    }

    private static bool IsPositionInsideArenaBounds(DutyFlowVector3 pos, DutyFlowArenaBounds bounds) =>
        bounds.Shape switch
        {
            DutyArenaShape.Circle =>
                MathF.Abs(pos.Y - bounds.Center.Y) <= SuspectFloorDeltaYalms + ArenaContainmentEpsilonYalms
                && DutyFlowGeometry.HorizontalDistanceSquared(pos, bounds.Center)
                    <= (bounds.Radius + ArenaContainmentEpsilonYalms) * (bounds.Radius + ArenaContainmentEpsilonYalms),
            DutyArenaShape.Rect =>
                DutyFlowGeometry.IsInsideRectBounds(
                    bounds,
                    pos.X,
                    pos.Y,
                    pos.Z,
                    insetYalms: 0f,
                    edgeEpsilonYalms: ArenaContainmentEpsilonYalms,
                    maxHeightDeltaYalms: SuspectFloorDeltaYalms),
            DutyArenaShape.ConvexPolygon =>
                DutyFlowGeometry.IsInsidePolygonBounds(
                    bounds,
                    pos.X,
                    pos.Y,
                    pos.Z,
                    insetYalms: 0f,
                    edgeEpsilonYalms: ArenaContainmentEpsilonYalms,
                    maxHeightDeltaYalms: SuspectFloorDeltaYalms),
            _ => MathF.Abs(pos.Y - bounds.Center.Y) <= SuspectFloorDeltaYalms + ArenaContainmentEpsilonYalms
        };

    private static void ValidateWaypointSegments(
        DutyFlowNode node,
        DutyFlowVector3? prevAnchor,
        string? prevId,
        float maxJump,
        float maxJumpSq,
        List<DutyFlowValidationIssue> issues)
    {
        if (node.Waypoints.Count == 0 || !node.Position.IsFinite)
            return;

        DutyFlowVector3? cursor = prevAnchor;
        var cursorLabel = prevId ?? "start";
        for (var w = 0; w < node.Waypoints.Count; w++)
        {
            var wp = node.Waypoints[w];
            if (!wp.IsFinite)
            {
                cursor = null;
                continue;
            }

            if (cursor is { IsFinite: true } from)
            {
                var segLabel = $"{node.Id}.waypoints[{w}]";
                var dSq = DutyFlowVector3.HorizontalDistanceSquared(from, wp);
                if (dSq > maxJumpSq)
                {
                    issues.Add(Error(
                        "DF_WAYPOINT_DISCONTINUOUS",
                        node.Id,
                        $"Waypoint segment {cursorLabel} -> {segLabel} distance {MathF.Sqrt(dSq):F1}y exceeds MaxAdjacentJumpYalms ({maxJump:F1}y)."));
                }

                ValidateElevationTransition(from, wp, cursorLabel, segLabel, issues, node.TransitionKind);
            }

            cursor = wp;
            cursorLabel = $"{node.Id}.waypoints[{w}]";
        }

        if (cursor is { IsFinite: true } lastWp)
        {
            var dSq = DutyFlowVector3.HorizontalDistanceSquared(lastWp, node.Position);
            if (dSq > maxJumpSq)
            {
                issues.Add(Error(
                    "DF_WAYPOINT_DISCONTINUOUS",
                    node.Id,
                    $"Waypoint segment {cursorLabel} -> {node.Id} distance {MathF.Sqrt(dSq):F1}y exceeds MaxAdjacentJumpYalms ({maxJump:F1}y)."));
            }

            ValidateElevationTransition(lastWp, node.Position, cursorLabel, node.Id, issues, node.TransitionKind);
        }
    }

    private static void ValidateElevationTransition(
        DutyFlowVector3 from,
        DutyFlowVector3 to,
        string fromLabel,
        string toNodeId,
        List<DutyFlowValidationIssue> issues,
        DutyTransitionKind transitionKind = DutyTransitionKind.Auto)
    {
        if (transitionKind == DutyTransitionKind.CliffDrop && to.Y < from.Y)
            return;
        if (transitionKind == DutyTransitionKind.VerticalLift)
            return;
        var distSq = DutyFlowVector3.HorizontalDistanceSquared(from, to);
        var deltaY = MathF.Abs(to.Y - from.Y);
        if (deltaY > SuspectFloorDeltaYalms && distSq < VerticalWallHorizontalThresholdYalms * VerticalWallHorizontalThresholdYalms)
        {
            issues.Add(Error(
                "DF_VERTICAL_WALL_STEP",
                toNodeId,
                $"Vertical jump |dY|={deltaY:F1}y over {MathF.Sqrt(distSq):F1}y horizontal from '{fromLabel}' to '{toNodeId}' exceeds {SuspectFloorDeltaYalms:F1}y without a warp."));
            return;
        }

        var hDist = MathF.Sqrt(distSq);
        if ((deltaY > LargeElevationStepYalms && deltaY > hDist)
            || (deltaY > SteepModerateElevationStepYalms && deltaY > 0.5f * hDist)
            || deltaY > ExtremeElevationStepYalms
            || (deltaY > SuspectFloorDeltaYalms && hDist < ShortRangeSteepDistanceYalms && deltaY > 0.75f * hDist))
        {
            issues.Add(Warn(
                "DF_LARGE_ELEVATION_STEP",
                toNodeId,
                $"Steep or oversized elevation change |dY|={deltaY:F1}y over {hDist:F1}y horizontal from '{fromLabel}' to '{toNodeId}'."));
        }
    }

    private static void ValidateWaypointBacktrackAndOvershoot(
        DutyFlowNode node,
        string prevId,
        DutyFlowVector3 prevAnchor,
        List<DutyFlowValidationIssue> issues,
        int startIndex = 0)
    {
        var dPrevPos = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(prevAnchor, node.Position));
        var sameFloor = MathF.Abs(node.Position.Y - prevAnchor.Y) <= SuspectFloorDeltaYalms;
        var minY = MathF.Min(prevAnchor.Y, node.Position.Y) - 1f;
        var maxY = MathF.Max(prevAnchor.Y, node.Position.Y) + 1f;

        for (var w = startIndex; w < node.Waypoints.Count; w++)
        {
            var wp = node.Waypoints[w];
            if (!wp.IsFinite)
                continue;

            var dPrevWp = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(prevAnchor, wp));
            var dWpPos = MathF.Sqrt(DutyFlowVector3.HorizontalDistanceSquared(wp, node.Position));
            var monotonicY = wp.Y >= minY && wp.Y <= maxY;
            if (!(sameFloor || dPrevPos <= 1f || !monotonicY))
                continue;

            var isClassicBacktrack = w == 0
                && dWpPos > dPrevPos + BacktrackDistanceThresholdYalms
                && dPrevWp > BacktrackDistanceThresholdYalms;
            var isSevereOvershoot = (dPrevWp + dWpPos) > (dPrevPos + WaypointOvershootExtraYalms)
                && dWpPos > WaypointOvershootMinTailYalms;

            if (isClassicBacktrack || isSevereOvershoot)
            {
                issues.Add(Warn(
                    "DF_BACKTRACK_WAYPOINT",
                    node.Id,
                    $"Waypoint[{w}] of '{node.Id}' backtracks or overshoots from '{prevId}' (dPrevPos={dPrevPos:F1}y, dPrevWp={dPrevWp:F1}y, dWpPos={dWpPos:F1}y)."));
                break;
            }
        }
    }

    private static void DetectUnreachableNodes(
        List<DutyFlowNode> nodes,
        Dictionary<string, int> nodeIds,
        List<DutyFlowValidationIssue> issues)
    {
        if (nodes.Count == 0)
            return;

        var visited = new bool[nodes.Count];
        var cursor = 0;
        while (cursor >= 0 && cursor < nodes.Count && !visited[cursor])
        {
            visited[cursor] = true;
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

        for (var i = 0; i < nodes.Count; i++)
        {
            if (!visited[i])
            {
                var node = nodes[i];
                issues.Add(Error(
                    "DF_UNREACHABLE_NODE",
                    node?.Id ?? $"#{i}",
                    $"Node '{node?.Id ?? $"#{i}"}' is unreachable from entry node '{nodes[0]?.Id ?? "#0"}'."));
            }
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
        || node.TransitionKind is DutyTransitionKind.CliffDrop
            or DutyTransitionKind.VerticalLift
            or DutyTransitionKind.InteractWarp
            or DutyTransitionKind.WalkThroughPortal
            or DutyTransitionKind.ReturnSpell
        || (node.Kind == DutyFlowNodeKind.Interactable
            && node.InteractableKind is DutyInteractableKind.Portal or DutyInteractableKind.Lift
            && (node.ExpectedDestination is not null || node.TransitionMinDisplacementYalms > 0f));

    private static DutyFlowValidationIssue Error(string code, string nodeId, string message) =>
        new(DutyFlowValidationSeverity.Error, code, nodeId, message);

    private static DutyFlowValidationIssue Warn(string code, string nodeId, string message) =>
        new(DutyFlowValidationSeverity.Warning, code, nodeId, message);
}
