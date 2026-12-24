using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>Standalone DTO mirroring DutyFlowDocument schema v1 for validation and export.</summary>
internal sealed class FlowDocumentDto
{
    public int SchemaVersion { get; set; } = 1;
    public uint TerritoryId { get; set; }
    public uint ContentFinderConditionId { get; set; }
    public string DutyKey { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public int MinLevel { get; set; } = 1;
    public int PartySize { get; set; } = 4;
    public bool SupportsTrust { get; set; }
    public bool SupportsDutySupport { get; set; } = true;
    public bool SupportsDutyFinder { get; set; } = true;
    public bool AllowZeroElevation { get; set; }
    public List<RoleProfileDto> RoleProfiles { get; set; } = [];
    public List<FlowNodeDto> Nodes { get; set; } = [];
}

/// <summary>Role profile DTO matching DutyFlowRoleProfile.</summary>
internal sealed class RoleProfileDto
{
    public string Role { get; set; } = "Melee";
    public string PullPolicy { get; set; } = "NpcTankLead";
    public float MaxHealerDistanceYalms { get; set; } = 25f;
    public float FollowOffsetFromTankYalms { get; set; } = -2.5f;
    public bool DragAggroToTank { get; set; } = true;
    public float EngageDistanceYalms { get; set; } = 18f;
    public float WaitForHealerMpRatio { get; set; } = 0.2f;
    public bool UseSprintBetweenPulls { get; set; } = true;
}

/// <summary>Serializable 3D coordinate DTO matching DutyFlowVector3.</summary>
internal sealed class Vec3Dto
{
    public Vec3Dto() { }
    public Vec3Dto(float x, float y, float z)
    {
        X = MathF.Round(x, 3);
        Y = MathF.Round(y, 3);
        Z = MathF.Round(z, 3);
    }

    public float X { get; set; }
    public float Y { get; set; }
    public float Z { get; set; }

    [JsonIgnore]
    public bool IsFinite => float.IsFinite(X) && float.IsFinite(Y) && float.IsFinite(Z);

    public Vector3 ToVector3() => new(X, Y, Z);
}

/// <summary>Arena bounds DTO matching DutyFlowArenaBounds.</summary>
internal sealed class FlowArenaBoundsDto
{
    public string Shape { get; set; } = "Unbounded";
    public Vec3Dto Center { get; set; } = new();
    public float? Radius { get; set; }
    public float? HalfWidth { get; set; }
    public float? HalfDepth { get; set; }
    public float? RotationRad { get; set; }
    public List<Vec3Dto>? Vertices { get; set; }
}

/// <summary>Flow node DTO matching DutyFlowNode schema v1.</summary>
internal sealed class FlowNodeDto
{
    public string Id { get; set; } = string.Empty;
    public string Kind { get; set; } = "PullAnchor";
    public string? Label { get; set; }
    public Vec3Dto Position { get; set; } = new();
    public float ToleranceYalms { get; set; } = 2.5f;
    public string? NextNodeId { get; set; }
    public List<Vec3Dto>? Waypoints { get; set; }
    public float? ClearRadiusYalms { get; set; }
    public string? PullPolicy { get; set; }
    public uint? DataId { get; set; }
    public string? InteractableKind { get; set; }
    public bool? RequiresYesNo { get; set; }
    public bool? AllowInCombat { get; set; }
    public float? MaxInteractDistanceYalms { get; set; }
    public float? SearchRadiusYalms { get; set; }
    public float? InteractTimeoutSec { get; set; }
    public bool? Optional { get; set; }
    public float? MissingSkipTimeoutSec { get; set; }
    public bool? BypassNavmesh { get; set; }
    public float? DirectMoveDurationSec { get; set; }
    public float? PostCombatWaveGraceSec { get; set; }
    public string? BossKey { get; set; }
    public uint? PrimaryBossDataId { get; set; }
    public FlowArenaBoundsDto? ArenaBounds { get; set; }
    public bool? WaitForParty { get; set; }
    public float? PartyGatherDistanceYalms { get; set; }
    public Vec3Dto? ExpectedDestination { get; set; }
    public float? TransitionMinDisplacementYalms { get; set; }
    public float? TransitionTimeoutSec { get; set; }
    public bool? UseReturnSpell { get; set; }
    public string? WaitCondition { get; set; }
    public float? WaitThreshold { get; set; }
    public float? WaitTimeoutSec { get; set; }
    public string? ScriptKey { get; set; }
    public string? ScriptStep { get; set; }
    public float? ScriptTimeoutSec { get; set; }
    public bool? SkipArrivalBeforeScript { get; set; }
}

/// <summary>Validation issue emitted by the standalone self-validator.</summary>
internal readonly record struct SelfValidationIssue(bool IsError, string Code, string NodeId, string Message);

/// <summary>Standalone validator mirroring AEAssist4.DutyFlow.DutyFlowValidator.</summary>
internal static class FlowSelfValidator
{
    public const float MinNodeToleranceYalms = 0.45f;
    private const float MaxAdjacentJumpYalms = 120f;
    private const float ZeroEpsilon = 0.01f;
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
    private const float CollinearCrossEpsilon = 1e-5f;
    private const float DegenerateAreaEpsilon = 1e-3f;
    private const uint EntranceShortcutDataId = 2000700u;

    public static List<SelfValidationIssue> Validate(FlowDocumentDto doc, bool steepOnlyElevationWarning = false)
    {
        var issues = new List<SelfValidationIssue>();
        if (doc.SchemaVersion != 1)
            issues.Add(Err("DF_SCHEMA_VERSION", "", $"Unsupported schemaVersion {doc.SchemaVersion}"));
        if (doc.TerritoryId == 0)
            issues.Add(Err("DF_TERRITORY_ID", "", "TerritoryId must be > 0"));
        if (string.IsNullOrWhiteSpace(doc.DutyKey))
            issues.Add(Err("DF_DUTY_KEY", "", "DutyKey must not be empty"));
        if (doc.MinLevel is < 1 or > 100)
            issues.Add(Err("DF_MIN_LEVEL", "", $"Invalid MinLevel {doc.MinLevel}"));
        if (doc.PartySize is < 1 or > 24)
            issues.Add(Err("DF_PARTY_SIZE", "", $"Invalid PartySize {doc.PartySize}"));

        ValidateRoleProfiles(doc.RoleProfiles, issues);

        if (doc.Nodes.Count == 0)
        {
            issues.Add(Err("DF_EMPTY_NODES", "", "Nodes must not be empty"));
            return issues;
        }

        var ids = new Dictionary<string, int>(doc.Nodes.Count, StringComparer.Ordinal);
        var totalCoords = 0;
        var nonZeroY = false;

        for (var i = 0; i < doc.Nodes.Count; i++)
        {
            var node = doc.Nodes[i];
            if (string.IsNullOrWhiteSpace(node.Id))
                issues.Add(Err("DF_NODE_ID_EMPTY", $"#{i}", "Empty node Id"));
            else if (!ids.TryAdd(node.Id, i))
                issues.Add(Err("DF_NODE_ID_DUPLICATE", node.Id, $"Duplicate node Id '{node.Id}'"));

            if (!node.Position.IsFinite)
                issues.Add(Err("DF_NON_FINITE_POS", node.Id, "Non-finite position"));
            else
            {
                totalCoords++;
                if (MathF.Abs(node.Position.Y) > ZeroEpsilon) nonZeroY = true;
            }

            if (!float.IsFinite(node.ToleranceYalms) || node.ToleranceYalms < MinNodeToleranceYalms)
                issues.Add(Err("DF_INVALID_TOLERANCE", node.Id, $"ToleranceYalms must be finite and >= {MinNodeToleranceYalms:F2}."));

            ValidateNodeSpecificFields(node, ref totalCoords, ref nonZeroY, issues);
        }

        var maxSq = MaxAdjacentJumpYalms * MaxAdjacentJumpYalms;
        for (var i = 0; i < doc.Nodes.Count; i++)
        {
            var node = doc.Nodes[i];
            if (!string.IsNullOrWhiteSpace(node.NextNodeId))
            {
                if (!ids.ContainsKey(node.NextNodeId))
                    issues.Add(Err("DF_NEXT_NODE_MISSING", node.Id, $"NextNodeId '{node.NextNodeId}' does not exist."));
                else if (string.Equals(node.NextNodeId, node.Id, StringComparison.Ordinal))
                    issues.Add(Err("DF_SELF_LOOP", node.Id, $"Node '{node.Id}' references itself as NextNodeId."));
            }

            if (i == 0)
            {
                ValidateWaypointSegments(node, null, null, maxSq, steepOnlyElevationWarning, issues);
                if (node.Kind is "PullAnchor" or "Transition" && node.Waypoints is { Count: >= 2 } wps0 && wps0[0].IsFinite)
                    ValidateWaypointBacktrackAndOvershoot(node, $"{node.Id}.waypoints[0]", wps0[0], issues, startIndex: 1);
                continue;
            }

            var prev = doc.Nodes[i - 1];
            if (!prev.Position.IsFinite || !node.Position.IsFinite)
                continue;

            if (!string.IsNullOrWhiteSpace(prev.NextNodeId) && !string.Equals(prev.NextNodeId, node.Id, StringComparison.Ordinal))
            {
                ValidateWaypointSegments(node, null, null, maxSq, steepOnlyElevationWarning, issues);
                if (ids.TryGetValue(prev.NextNodeId, out var targetIdx) && doc.Nodes[targetIdx] is { Position.IsFinite: true } explicitTarget)
                {
                    var prevWarpExp = IsWarpNode(prev);
                    var targetWarpExp = IsWarpNode(explicitTarget);
                    if (!prevWarpExp && !targetWarpExp)
                    {
                        var expDistSq = HorizDistSq(prev.Position, explicitTarget.Position);
                        if (expDistSq > maxSq)
                            issues.Add(Err("DF_DISCONTINUOUS_NODES", explicitTarget.Id, $"Explicit jump {MathF.Sqrt(expDistSq):F1}y from {prev.Id} to {explicitTarget.Id}"));
                        if (explicitTarget.Waypoints is not { Count: > 0 })
                            ValidateElevationTransition(prev.Position, explicitTarget.Position, prev.Id, explicitTarget.Id, steepOnlyElevationWarning, issues);
                    }
                    else if (prevWarpExp && prev.ExpectedDestination is { IsFinite: true } expLanding && !targetWarpExp)
                    {
                        var expLandingDistSq = HorizDistSq(expLanding, explicitTarget.Position);
                        if (expLandingDistSq > maxSq)
                            issues.Add(Err("DF_DISCONTINUOUS_NODES", explicitTarget.Id, $"Explicit landing dist {MathF.Sqrt(expLandingDistSq):F1}y from {prev.Id} to {explicitTarget.Id}"));
                        if (explicitTarget.Waypoints is not { Count: > 0 })
                            ValidateElevationTransition(expLanding, explicitTarget.Position, prev.Id, explicitTarget.Id, steepOnlyElevationWarning, issues);
                    }
                }
                continue;
            }

            var prevWarp = IsWarpNode(prev);
            var nodeWarp = IsWarpNode(node);
            var isSeparated = prevWarp || nodeWarp;

            if (!doc.AllowZeroElevation && !isSeparated && node.Kind == "BossArena"
                && MathF.Abs(node.Position.Y) <= ZeroEpsilon && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms)
                issues.Add(Warn("DF_SUSPECT_BOSS_FLOOR", node.Id, $"Boss Y=0 while prev Y={prev.Position.Y:F1}"));

            if (!doc.AllowZeroElevation && !isSeparated && node.Kind != "BossArena"
                && i + 1 < doc.Nodes.Count
                && doc.Nodes[i + 1] is { Position.IsFinite: true } next
                && !IsWarpNode(next)
                && (string.IsNullOrWhiteSpace(node.NextNodeId) || string.Equals(node.NextNodeId, next.Id, StringComparison.Ordinal))
                && MathF.Abs(node.Position.Y) <= ZeroEpsilon
                && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms
                && MathF.Abs(next.Position.Y) > SuspectFloorDeltaYalms)
                issues.Add(Warn("DF_SUSPECT_ZERO_FLOOR", node.Id, $"Node '{node.Id}' has Y=0 between non-zero neighbors."));

            if (node.Kind == "Transition" && (node.DataId ?? 0u) == 0u && node.UseReturnSpell != true
                && prev.Kind is "BossArena" or "Interactable"
                && !string.Equals(node.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase)
                && HorizDistSq(prev.Position, node.Position) < CopiedWarpPosThresholdYalms * CopiedWarpPosThresholdYalms)
                issues.Add(Warn("DF_WARP_COPIED_BOSS_POS", node.Id, $"Walk-in transition '{node.Id}' copies preceding {prev.Kind} '{prev.Id}' position."));

            if (!isSeparated)
            {
                var hDistSq = HorizDistSq(prev.Position, node.Position);
                if (hDistSq > maxSq)
                    issues.Add(Err("DF_DISCONTINUOUS_NODES", node.Id, $"Horiz dist {MathF.Sqrt(hDistSq):F1}y > {MaxAdjacentJumpYalms}y from {prev.Id} to {node.Id}"));

                if (node.Waypoints is not { Count: > 0 })
                    ValidateElevationTransition(prev.Position, node.Position, prev.Id, node.Id, steepOnlyElevationWarning, issues);
            }
            else if (prevWarp && prev.ExpectedDestination is { IsFinite: true } landing && !nodeWarp)
            {
                var hDistSq = HorizDistSq(landing, node.Position);
                if (hDistSq > maxSq)
                    issues.Add(Err("DF_DISCONTINUOUS_NODES", node.Id, $"Landing dist {MathF.Sqrt(hDistSq):F1}y > {MaxAdjacentJumpYalms}y from {prev.Id}.ExpectedDestination to {node.Id}"));

                if (node.Waypoints is not { Count: > 0 })
                    ValidateElevationTransition(landing, node.Position, prev.Id, node.Id, steepOnlyElevationWarning, issues);
            }
            else if (!prevWarp && nodeWarp && node.UseReturnSpell != true
                && !string.Equals(node.Label, "cutscene_transition", StringComparison.OrdinalIgnoreCase)
                && node.Waypoints is not { Count: > 0 })
            {
                ValidateElevationTransition(prev.Position, node.Position, prev.Id, node.Id, steepOnlyElevationWarning, issues);
            }

            var hasReachablePrev = !prevWarp || prev.ExpectedDestination is { IsFinite: true };
            var prevAnchor = prevWarp ? prev.ExpectedDestination : prev.Position;
            ValidateWaypointSegments(node, hasReachablePrev ? prevAnchor : null, hasReachablePrev ? prev.Id : null, maxSq, steepOnlyElevationWarning, issues);

            if (node.Kind is "PullAnchor" or "Transition" && node.Waypoints is { Count: > 0 } && hasReachablePrev && prevAnchor is { IsFinite: true } pa)
                ValidateWaypointBacktrackAndOvershoot(node, prev.Id, pa, issues);

            if (i >= 2)
            {
                var prev2 = doc.Nodes[i - 2];
                if (prev2.Position.IsFinite
                    && (string.IsNullOrWhiteSpace(prev2.NextNodeId) || string.Equals(prev2.NextNodeId, prev.Id, StringComparison.Ordinal))
                    && !IsWarpNode(prev2) && !prevWarp && !nodeWarp
                    && prev.Kind is not ("Interactable" or "BossArena" or "Script"))
                {
                    var acSq = HorizDistSq(prev2.Position, node.Position);
                    var abSq = HorizDistSq(prev2.Position, prev.Position);
                    if (acSq < PingPongReturnRadiusYalms * PingPongReturnRadiusYalms
                        && MathF.Abs(prev2.Position.Y - node.Position.Y) <= SuspectFloorDeltaYalms
                        && abSq > PingPongMinExcursionYalms * PingPongMinExcursionYalms)
                        issues.Add(Warn("DF_PING_PONG_ROUTE", node.Id, $"Ping-pong route: '{prev2.Id}' -> '{prev.Id}' -> '{node.Id}'."));
                }
            }
        }

        if (!doc.AllowZeroElevation && doc.Nodes.Count >= 3 && totalCoords > 0 && !nonZeroY)
            issues.Add(Err("DF_ZERO_ELEVATION_COLLAPSE", "", $"All {totalCoords} coordinates have Y=0"));

        DetectCycles(doc.Nodes, ids, issues);
        DetectUnreachableNodes(doc.Nodes, ids, issues);

        return issues;
    }

    private static void ValidateRoleProfiles(List<RoleProfileDto> profiles, List<SelfValidationIssue> issues)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in profiles)
        {
            if (string.IsNullOrWhiteSpace(p.Role) || !seen.Add(p.Role))
                issues.Add(Err("DF_DUPLICATE_ROLE_PROFILE", p.Role, $"Duplicate or empty RoleProfile '{p.Role}'."));
            if (!float.IsFinite(p.MaxHealerDistanceYalms) || p.MaxHealerDistanceYalms <= 0f)
                issues.Add(Err("DF_ROLE_HEALER_DIST", p.Role, "MaxHealerDistanceYalms must be finite and positive."));
            if (!float.IsFinite(p.FollowOffsetFromTankYalms))
                issues.Add(Err("DF_ROLE_FOLLOW_OFFSET", p.Role, "FollowOffsetFromTankYalms must be finite."));
            if (!float.IsFinite(p.EngageDistanceYalms) || p.EngageDistanceYalms <= 0f)
                issues.Add(Err("DF_ROLE_ENGAGE_DIST", p.Role, "EngageDistanceYalms must be finite and positive."));
            if (!float.IsFinite(p.WaitForHealerMpRatio) || p.WaitForHealerMpRatio is < 0f or > 1f)
                issues.Add(Err("DF_ROLE_HEALER_MP", p.Role, "WaitForHealerMpRatio must be within 0..1."));
        }
    }

    private static void ValidateNodeSpecificFields(FlowNodeDto node, ref int totalCoords, ref bool nonZeroY, List<SelfValidationIssue> issues)
    {
        if (node.Waypoints is not null)
        {
            foreach (var wp in node.Waypoints)
            {
                if (!wp.IsFinite) issues.Add(Err("DF_NON_FINITE_WAYPOINT", node.Id, "Non-finite waypoint"));
                else
                {
                    totalCoords++;
                    if (MathF.Abs(wp.Y) > ZeroEpsilon) nonZeroY = true;
                }
            }
        }

        if (node.ExpectedDestination is { } dest)
        {
            if (!dest.IsFinite) issues.Add(Err("DF_NON_FINITE_DEST", node.Id, "Non-finite expectedDestination"));
            else
            {
                totalCoords++;
                if (MathF.Abs(dest.Y) > ZeroEpsilon) nonZeroY = true;
            }
        }

        if ((node.DataId ?? 0u) == EntranceShortcutDataId && node.RequiresYesNo != true)
            issues.Add(Warn("DF_SHORTCUT_MISSING_YESNO", node.Id, $"Entrance shortcut '{node.Id}' must set RequiresYesNo=true."));

        var minDisp = node.TransitionMinDisplacementYalms ?? 12f;
        if (IsWarpNode(node) && node.Position.IsFinite && node.ExpectedDestination is { IsFinite: true } wd
            && float.IsFinite(minDisp) && minDisp > 0f)
        {
            var d3Sq = Vector3.DistanceSquared(node.Position.ToVector3(), wd.ToVector3());
            if (d3Sq < minDisp * minDisp)
                issues.Add(Warn("DF_WARP_SELF_DEST", node.Id, $"Warp '{node.Id}' ExpectedDestination is only {MathF.Sqrt(d3Sq):F1}y from Position."));
        }

        var directMove = node.DirectMoveDurationSec ?? 0f;
        if (!float.IsFinite(directMove) || directMove < 0f)
            issues.Add(Err("DF_INVALID_DIRECT_MOVE_DURATION", node.Id, "DirectMoveDurationSec must be finite and non-negative."));

        var waveGrace = node.PostCombatWaveGraceSec ?? 0f;
        if (!float.IsFinite(waveGrace) || waveGrace < 0f)
            issues.Add(Err("DF_INVALID_WAVE_GRACE", node.Id, "PostCombatWaveGraceSec must be finite and non-negative."));

        switch (node.Kind)
        {
            case "PullAnchor":
                var clearR = node.ClearRadiusYalms ?? 18f;
                if (!float.IsFinite(clearR) || clearR <= 0f)
                    issues.Add(Err("DF_INVALID_CLEAR_RADIUS", node.Id, "ClearRadiusYalms must be finite and positive."));
                break;

            case "Interactable":
                var maxInt = node.MaxInteractDistanceYalms ?? 3.5f;
                var searchR = node.SearchRadiusYalms ?? 15f;
                var intTimeout = node.InteractTimeoutSec ?? 15f;
                var skipTimeout = node.MissingSkipTimeoutSec ?? 3f;
                if (!float.IsFinite(maxInt) || maxInt <= 0f)
                    issues.Add(Err("DF_INVALID_INTERACT_DIST", node.Id, "MaxInteractDistanceYalms must be finite and positive."));
                if (!float.IsFinite(searchR) || searchR <= 0f)
                    issues.Add(Err("DF_INVALID_SEARCH_RADIUS", node.Id, "SearchRadiusYalms must be finite and positive."));
                if (!float.IsFinite(intTimeout) || intTimeout <= 0f)
                    issues.Add(Err("DF_INVALID_INTERACT_TIMEOUT", node.Id, "InteractTimeoutSec must be finite and positive."));
                if (node.Optional == true && (!float.IsFinite(skipTimeout) || skipTimeout < 0.5f))
                    issues.Add(Err("DF_INVALID_SKIP_TIMEOUT", node.Id, "MissingSkipTimeoutSec must be finite and >= 0.5s when Optional=true."));
                if (IsWarpNode(node) && node.ExpectedDestination is null)
                    issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' lacks ExpectedDestination."));
                break;

            case "BossArena":
                ValidateArenaBounds(node, issues);
                var gather = node.PartyGatherDistanceYalms ?? 18f;
                if ((node.WaitForParty ?? true) && (!float.IsFinite(gather) || gather <= 0f))
                    issues.Add(Err("DF_INVALID_GATHER_DIST", node.Id, "PartyGatherDistanceYalms must be finite and positive."));
                break;

            case "Shortcut":
            case "Transition":
                var trTimeout = node.TransitionTimeoutSec ?? 20f;
                if (!float.IsFinite(trTimeout) || trTimeout <= 0f)
                    issues.Add(Err("DF_INVALID_TRANSITION_TIMEOUT", node.Id, "TransitionTimeoutSec must be finite and positive."));
                if (!float.IsFinite(minDisp) || minDisp < 0f)
                    issues.Add(Err("DF_INVALID_TRANSITION_DISP", node.Id, "TransitionMinDisplacementYalms must be finite and non-negative."));
                if (node.ExpectedDestination is null)
                    issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' lacks ExpectedDestination."));
                break;

            case "Wait":
                var waitTimeout = node.WaitTimeoutSec ?? 12f;
                var waitThreshold = node.WaitThreshold ?? 0f;
                if (!float.IsFinite(waitTimeout) || waitTimeout <= 0f)
                    issues.Add(Err("DF_INVALID_WAIT_TIMEOUT", node.Id, "WaitTimeoutSec must be finite and positive."));
                if (!float.IsFinite(waitThreshold) || waitThreshold < 0f)
                    issues.Add(Err("DF_INVALID_WAIT_THRESHOLD", node.Id, "WaitThreshold must be finite and non-negative."));
                break;

            case "Script":
                var scriptTimeout = node.ScriptTimeoutSec ?? 30f;
                if (string.IsNullOrWhiteSpace(node.ScriptKey))
                    issues.Add(Err("DF_SCRIPT_KEY_EMPTY", node.Id, "Script node requires ScriptKey."));
                if (string.IsNullOrWhiteSpace(node.ScriptStep))
                    issues.Add(Err("DF_SCRIPT_STEP_EMPTY", node.Id, "Script node requires ScriptStep."));
                if (!float.IsFinite(scriptTimeout) || scriptTimeout <= 0f)
                    issues.Add(Err("DF_INVALID_SCRIPT_TIMEOUT", node.Id, "ScriptTimeoutSec must be finite and positive."));
                break;

            default:
                issues.Add(Err("DF_UNKNOWN_NODE_KIND", node.Id, $"Unknown node Kind '{node.Kind}'."));
                break;
        }
    }

    private static void ValidateArenaBounds(FlowNodeDto node, List<SelfValidationIssue> issues)
    {
        var ab = node.ArenaBounds;
        if (ab is null) return;

        if (!ab.Center.IsFinite)
        {
            issues.Add(Err("DF_NON_FINITE_ARENA_CENTER", node.Id, "ArenaBounds.Center contains NaN or Infinity."));
            return;
        }

        var geometryValid = true;
        switch (ab.Shape)
        {
            case "Unbounded":
                return;

            case "Circle":
                if (ab.Radius is not { } r || !float.IsFinite(r) || r <= 0f)
                {
                    issues.Add(Err("DF_INVALID_ARENA_RADIUS", node.Id, "Invalid circle radius"));
                    geometryValid = false;
                }
                break;

            case "Rect":
                var rot = ab.RotationRad ?? 0f;
                if (ab.HalfWidth is not { } hw || !float.IsFinite(hw) || hw <= 0f
                    || ab.HalfDepth is not { } hd || !float.IsFinite(hd) || hd <= 0f
                    || !float.IsFinite(rot))
                {
                    issues.Add(Err("DF_INVALID_ARENA_RECT", node.Id, "Invalid rect bounds"));
                    geometryValid = false;
                }
                break;

            case "ConvexPolygon":
                if (ab.Vertices is null || ab.Vertices.Count < 3)
                {
                    issues.Add(Err("DF_INVALID_ARENA_POLY", node.Id, "ConvexPolygon requires at least 3 vertices."));
                    geometryValid = false;
                }
                else
                {
                    for (var v = 0; v < ab.Vertices.Count; v++)
                    {
                        if (!ab.Vertices[v].IsFinite)
                        {
                            issues.Add(Err("DF_NON_FINITE_ARENA_VERTEX", node.Id, $"ArenaBounds.Vertices[{v}] is non-finite."));
                            geometryValid = false;
                        }
                    }

                    if (geometryValid && !IsPolygonNonDegenerateConvexXZ(ab.Vertices))
                    {
                        issues.Add(Err("DF_INVALID_ARENA_POLY", node.Id, "ConvexPolygon must have non-zero area and be convex in XZ."));
                        geometryValid = false;
                    }
                }
                break;

            default:
                issues.Add(Err("DF_UNKNOWN_ARENA_SHAPE", node.Id, $"Unknown ArenaBounds.Shape '{ab.Shape}'."));
                geometryValid = false;
                break;
        }

        if (geometryValid && node.Position.IsFinite && !IsPositionInsideArenaBounds(node.Position, ab))
            issues.Add(Err("DF_BOSS_POS_OUTSIDE_ARENA", node.Id, $"BossArena '{node.Id}' Position lies outside its {ab.Shape} ArenaBounds."));
    }

    private static bool IsPositionInsideArenaBounds(Vec3Dto pos, FlowArenaBoundsDto ab)
    {
        var maxY = SuspectFloorDeltaYalms + ArenaContainmentEpsilonYalms;
        switch (ab.Shape)
        {
            case "Circle":
                var r = (ab.Radius ?? 0f) + ArenaContainmentEpsilonYalms;
                return MathF.Abs(pos.Y - ab.Center.Y) <= maxY && HorizDistSq(pos, ab.Center) <= r * r;

            case "Rect":
                if (MathF.Abs(pos.Y - ab.Center.Y) > maxY) return false;
                var dx = pos.X - ab.Center.X;
                var dz = pos.Z - ab.Center.Z;
                var rot = ab.RotationRad ?? 0f;
                var cos = MathF.Cos(rot);
                var sin = MathF.Sin(rot);
                var forward = (dx * sin) + (dz * cos);
                var side = (dx * cos) - (dz * sin);
                return MathF.Abs(side) <= (ab.HalfWidth ?? 0f) + ArenaContainmentEpsilonYalms
                    && MathF.Abs(forward) <= (ab.HalfDepth ?? 0f) + ArenaContainmentEpsilonYalms;

            case "ConvexPolygon":
                var verts = ab.Vertices!;
                if (MathF.Abs(pos.Y - verts[0].Y) > maxY && MathF.Abs(pos.Y - ab.Center.Y) > maxY) return false;
                var inside = false;
                for (int i = 0, j = verts.Count - 1; i < verts.Count; j = i++)
                {
                    var xi = verts[i].X;
                    var zi = verts[i].Z;
                    var xj = verts[j].X;
                    var zj = verts[j].Z;
                    if (((zi > pos.Z) != (zj > pos.Z)) && (pos.X < ((xj - xi) * (pos.Z - zi) / (zj - zi)) + xi))
                        inside = !inside;
                }
                return inside || IsNearAnyPolygonEdgeXZ(verts, pos.X, pos.Z, ArenaContainmentEpsilonYalms);

            default:
                return MathF.Abs(pos.Y - ab.Center.Y) <= maxY;
        }
    }

    private static bool IsPolygonNonDegenerateConvexXZ(List<Vec3Dto> vertices)
    {
        var count = vertices.Count;
        if (count < 3) return false;

        var area2 = 0f;
        for (var i = 0; i < count; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % count];
            area2 += (a.X * b.Z) - (b.X * a.Z);
        }
        if (MathF.Abs(0.5f * area2) <= DegenerateAreaEpsilon) return false;

        var sign = 0;
        for (var i = 0; i < count; i++)
        {
            var a = vertices[i];
            var b = vertices[(i + 1) % count];
            var c = vertices[(i + 2) % count];
            var cross = ((b.X - a.X) * (c.Z - b.Z)) - ((b.Z - a.Z) * (c.X - b.X));
            if (MathF.Abs(cross) <= CollinearCrossEpsilon) continue;
            var cur = cross > 0f ? 1 : -1;
            if (sign == 0) sign = cur;
            else if (sign != cur) return false;
        }
        return sign != 0;
    }

    private static bool IsNearAnyPolygonEdgeXZ(List<Vec3Dto> vertices, float px, float pz, float threshold)
    {
        var thSq = threshold * threshold;
        for (int i = 0, j = vertices.Count - 1; i < vertices.Count; j = i++)
        {
            var ax = vertices[j].X;
            var az = vertices[j].Z;
            var bx = vertices[i].X;
            var bz = vertices[i].Z;
            var abX = bx - ax;
            var abZ = bz - az;
            var abLenSq = (abX * abX) + (abZ * abZ);
            float dx, dz;
            if (abLenSq <= 1e-6f)
            {
                dx = px - ax;
                dz = pz - az;
            }
            else
            {
                var t = Math.Clamp((((px - ax) * abX) + ((pz - az) * abZ)) / abLenSq, 0f, 1f);
                dx = px - (ax + (abX * t));
                dz = pz - (az + (abZ * t));
            }
            if ((dx * dx) + (dz * dz) <= thSq) return true;
        }
        return false;
    }

    private static void ValidateWaypointSegments(
        FlowNodeDto node,
        Vec3Dto? prevAnchor,
        string? prevId,
        float maxSq,
        bool steepOnlyElevationWarning,
        List<SelfValidationIssue> issues)
    {
        if (node.Waypoints is not { Count: > 0 } wps || !node.Position.IsFinite)
            return;

        Vec3Dto? cursor = prevAnchor;
        var cursorLabel = prevId ?? "start";
        for (var w = 0; w < wps.Count; w++)
        {
            var wp = wps[w];
            if (!wp.IsFinite)
            {
                cursor = null;
                continue;
            }

            if (cursor is { IsFinite: true } from)
            {
                var segLabel = $"{node.Id}.waypoints[{w}]";
                var dSq = HorizDistSq(from, wp);
                if (dSq > maxSq)
                    issues.Add(Err("DF_WAYPOINT_DISCONTINUOUS", node.Id, $"Waypoint segment {cursorLabel} -> {segLabel} dist {MathF.Sqrt(dSq):F1}y > {MaxAdjacentJumpYalms}y"));
                ValidateElevationTransition(from, wp, cursorLabel, segLabel, steepOnlyElevationWarning, issues);
            }

            cursor = wp;
            cursorLabel = $"{node.Id}.waypoints[{w}]";
        }

        if (cursor is { IsFinite: true } lastWp)
        {
            var dSq = HorizDistSq(lastWp, node.Position);
            if (dSq > maxSq)
                issues.Add(Err("DF_WAYPOINT_DISCONTINUOUS", node.Id, $"Waypoint segment {cursorLabel} -> {node.Id} dist {MathF.Sqrt(dSq):F1}y > {MaxAdjacentJumpYalms}y"));
            ValidateElevationTransition(lastWp, node.Position, cursorLabel, node.Id, steepOnlyElevationWarning, issues);
        }
    }

    private static void ValidateElevationTransition(
        Vec3Dto from,
        Vec3Dto to,
        string fromLabel,
        string toNodeId,
        bool steepOnlyElevationWarning,
        List<SelfValidationIssue> issues)
    {
        var distSq = HorizDistSq(from, to);
        var deltaY = MathF.Abs(to.Y - from.Y);
        if (deltaY > SuspectFloorDeltaYalms && distSq < VerticalWallHorizontalThresholdYalms * VerticalWallHorizontalThresholdYalms)
        {
            issues.Add(Err("DF_VERTICAL_WALL_STEP", toNodeId, $"Vertical jump |dY|={deltaY:F1}y over {MathF.Sqrt(distSq):F1}y from {fromLabel} to {toNodeId}"));
            return;
        }

        var hDist = MathF.Sqrt(distSq);
        var isSteep = (deltaY > LargeElevationStepYalms && deltaY > hDist)
            || (deltaY > SteepModerateElevationStepYalms && deltaY > 0.5f * hDist)
            || deltaY > ExtremeElevationStepYalms
            || (deltaY > SuspectFloorDeltaYalms && hDist < ShortRangeSteepDistanceYalms && deltaY > 0.75f * hDist);
        if (isSteep || (!steepOnlyElevationWarning && deltaY > LargeElevationStepYalms))
            issues.Add(Warn("DF_LARGE_ELEVATION_STEP", toNodeId, $"Elevation delta |dY|={deltaY:F1}y over {hDist:F1}y from {fromLabel} to {toNodeId}"));
    }

    private static void ValidateWaypointBacktrackAndOvershoot(
        FlowNodeDto node,
        string prevId,
        Vec3Dto prevAnchor,
        List<SelfValidationIssue> issues,
        int startIndex = 0)
    {
        var wps = node.Waypoints;
        if (wps is null) return;
        var dPrevPos = MathF.Sqrt(HorizDistSq(prevAnchor, node.Position));
        var sameFloor = MathF.Abs(node.Position.Y - prevAnchor.Y) <= SuspectFloorDeltaYalms;
        var minY = MathF.Min(prevAnchor.Y, node.Position.Y) - 1f;
        var maxY = MathF.Max(prevAnchor.Y, node.Position.Y) + 1f;

        for (var w = startIndex; w < wps.Count; w++)
        {
            var wp = wps[w];
            if (!wp.IsFinite) continue;

            var dPrevWp = MathF.Sqrt(HorizDistSq(prevAnchor, wp));
            var dWpPos = MathF.Sqrt(HorizDistSq(wp, node.Position));
            var monotonicY = wp.Y >= minY && wp.Y <= maxY;
            if (!(sameFloor || dPrevPos <= 1f || !monotonicY)) continue;

            var isClassicBacktrack = w == 0 && dWpPos > dPrevPos + BacktrackDistanceThresholdYalms && dPrevWp > BacktrackDistanceThresholdYalms;
            var isSevereOvershoot = (dPrevWp + dWpPos) > (dPrevPos + WaypointOvershootExtraYalms) && dWpPos > WaypointOvershootMinTailYalms;
            if (isClassicBacktrack || isSevereOvershoot)
            {
                issues.Add(Warn("DF_BACKTRACK_WAYPOINT", node.Id, $"Waypoint[{w}] of '{node.Id}' backtracks or overshoots from '{prevId}'."));
                break;
            }
        }
    }

    private static void DetectUnreachableNodes(List<FlowNodeDto> nodes, Dictionary<string, int> nodeIds, List<SelfValidationIssue> issues)
    {
        var visited = new bool[nodes.Count];
        var cursor = 0;
        while (cursor >= 0 && cursor < nodes.Count && !visited[cursor])
        {
            visited[cursor] = true;
            var current = nodes[cursor];
            if (!string.IsNullOrWhiteSpace(current.NextNodeId))
            {
                if (!nodeIds.TryGetValue(current.NextNodeId, out cursor)) break;
            }
            else if (cursor + 1 < nodes.Count)
                cursor++;
            else
                break;
        }

        for (var i = 0; i < nodes.Count; i++)
        {
            if (!visited[i])
                issues.Add(Err("DF_UNREACHABLE_NODE", nodes[i].Id, $"Node '{nodes[i].Id}' is unreachable from '{nodes[0].Id}'."));
        }
    }

    private static void DetectCycles(List<FlowNodeDto> nodes, Dictionary<string, int> nodeIds, List<SelfValidationIssue> issues)
    {
        var state = new byte[nodes.Count];
        for (var start = 0; start < nodes.Count; start++)
        {
            if (state[start] != 0) continue;
            var cursor = start;
            var trail = new List<int>();
            while (cursor >= 0 && cursor < nodes.Count)
            {
                if (state[cursor] == 2) break;
                if (state[cursor] == 1)
                {
                    issues.Add(Err("DF_CYCLE_DETECTED", nodes[cursor].Id, "Node transition graph contains a cycle."));
                    break;
                }

                state[cursor] = 1;
                trail.Add(cursor);
                var current = nodes[cursor];
                if (!string.IsNullOrWhiteSpace(current.NextNodeId))
                {
                    if (!nodeIds.TryGetValue(current.NextNodeId, out cursor)) break;
                }
                else if (cursor + 1 < nodes.Count)
                    cursor++;
                else
                    break;
            }
            for (var t = 0; t < trail.Count; t++) state[trail[t]] = 2;
        }
    }

    public static bool IsWarpNode(FlowNodeDto node) =>
        node.Kind is "Shortcut" or "Transition"
        || (node.Kind == "Interactable"
            && node.InteractableKind is "Portal" or "Lift"
            && (node.ExpectedDestination is not null || (node.TransitionMinDisplacementYalms ?? 0f) > 0f));

    private static float HorizDistSq(Vec3Dto a, Vec3Dto b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private static SelfValidationIssue Err(string code, string nodeId, string msg) => new(true, code, nodeId, msg);
    private static SelfValidationIssue Warn(string code, string nodeId, string msg) => new(false, code, nodeId, msg);
}

/// <summary>Conservative Duty Support role profile defaults matching 1040.flow.json.</summary>
internal static class DefaultRoleProfiles
{
    public static List<RoleProfileDto> Create() =>
    [
        new() { Role = "Tank", PullPolicy = "SinglePack", MaxHealerDistanceYalms = 20, FollowOffsetFromTankYalms = 4, DragAggroToTank = false, EngageDistanceYalms = 18, WaitForHealerMpRatio = 0.3f, UseSprintBetweenPulls = true },
        new() { Role = "Healer", PullPolicy = "NpcTankLead", MaxHealerDistanceYalms = 30, FollowOffsetFromTankYalms = -6, DragAggroToTank = true, EngageDistanceYalms = 22, WaitForHealerMpRatio = 0.2f, UseSprintBetweenPulls = true },
        new() { Role = "Melee", PullPolicy = "NpcTankLead", MaxHealerDistanceYalms = 22, FollowOffsetFromTankYalms = -2.5f, DragAggroToTank = true, EngageDistanceYalms = 15, WaitForHealerMpRatio = 0.2f, UseSprintBetweenPulls = true },
        new() { Role = "Ranged", PullPolicy = "NpcTankLead", MaxHealerDistanceYalms = 22, FollowOffsetFromTankYalms = -7, DragAggroToTank = true, EngageDistanceYalms = 24, WaitForHealerMpRatio = 0.2f, UseSprintBetweenPulls = true },
        new() { Role = "Caster", PullPolicy = "NpcTankLead", MaxHealerDistanceYalms = 22, FollowOffsetFromTankYalms = -8, DragAggroToTank = true, EngageDistanceYalms = 24, WaitForHealerMpRatio = 0.2f, UseSprintBetweenPulls = false }
    ];
}

/// <summary>JSON serializer options and atomic file write helper aligned with DutyFlowJsonContext.</summary>
internal static class FlowJsonOptions
{
    public static readonly JsonSerializerOptions Write = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    public static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public static void WriteTextAtomic(string path, string content)
    {
        var fullPath = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir ?? ".", $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, content, Utf8NoBom);
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* Best-effort cleanup. */ }
            throw;
        }
    }
}
