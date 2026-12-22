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
}

/// <summary>Flow node DTO matching DutyFlowNode.</summary>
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
}

/// <summary>Validation issue emitted by the standalone self-validator.</summary>
internal readonly record struct SelfValidationIssue(bool IsError, string Code, string NodeId, string Message);

/// <summary>Standalone validator mirroring AEAssist4.DutyFlow.DutyFlowValidator strictly.</summary>
internal static class FlowSelfValidator
{
    private const float MaxAdjacentJumpYalms = 120f;
    private const float ZeroEpsilon = 0.01f;
    private const float SuspectFloorDeltaYalms = 5f;
    private const float LargeElevationStepYalms = 15f;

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
        if (doc.Nodes.Count == 0)
        {
            issues.Add(Err("DF_EMPTY_NODES", "", "Nodes must not be empty"));
            return issues;
        }

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        var totalCoords = 0;
        var nonZeroY = false;

        foreach (var (node, i) in doc.Nodes.Select((n, idx) => (n, idx)))
        {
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

            if (!float.IsFinite(node.ToleranceYalms) || node.ToleranceYalms <= 0f)
                issues.Add(Err("DF_INVALID_TOLERANCE", node.Id, "Invalid tolerance"));

            if (node.Kind is "Shortcut" or "Transition" && node.ExpectedDestination is null)
                issues.Add(Warn("DF_TRANSITION_MISSING_DEST", node.Id, $"Warp node '{node.Id}' lacks ExpectedDestination."));

            if (node.Kind == "BossArena" && node.ArenaBounds is { } ab)
            {
                if (ab.Shape == "Circle" && (!ab.Radius.HasValue || ab.Radius <= 0f))
                    issues.Add(Err("DF_INVALID_ARENA_RADIUS", node.Id, "Invalid circle radius"));
                if (ab.Shape == "Rect" && (!ab.HalfWidth.HasValue || ab.HalfWidth <= 0f || !ab.HalfDepth.HasValue || ab.HalfDepth <= 0f))
                    issues.Add(Err("DF_INVALID_ARENA_RECT", node.Id, "Invalid rect bounds"));
            }
        }

        var maxSq = MaxAdjacentJumpYalms * MaxAdjacentJumpYalms;
        for (var i = 1; i < doc.Nodes.Count; i++)
        {
            var prev = doc.Nodes[i - 1];
            var node = doc.Nodes[i];
            if (!string.IsNullOrWhiteSpace(prev.NextNodeId) && !string.Equals(prev.NextNodeId, node.Id, StringComparison.Ordinal))
                continue;

            var prevWarp = IsWarpNode(prev);
            var nodeWarp = IsWarpNode(node);
            var isSeparated = prevWarp || nodeWarp;

            if (!isSeparated && node.Kind == "BossArena" && MathF.Abs(node.Position.Y) <= ZeroEpsilon && MathF.Abs(prev.Position.Y) > SuspectFloorDeltaYalms)
                issues.Add(Warn("DF_SUSPECT_BOSS_FLOOR", node.Id, $"Boss Y=0 while prev Y={prev.Position.Y:F1}"));

            if (!isSeparated)
            {
                var hDistSq = HorizDistSq(prev.Position, node.Position);
                if (hDistSq > maxSq)
                    issues.Add(Err("DF_DISCONTINUOUS_NODES", node.Id, $"Horiz dist {MathF.Sqrt(hDistSq):F1}y > {MaxAdjacentJumpYalms}y from {prev.Id} to {node.Id}"));

                var dy = MathF.Abs(node.Position.Y - prev.Position.Y);
                if (dy > LargeElevationStepYalms && (!steepOnlyElevationWarning || dy * dy > hDistSq))
                    issues.Add(Warn("DF_LARGE_ELEVATION_STEP", node.Id, $"Elevation delta {dy:F1}y from {prev.Id} to {node.Id}"));
            }
            else if (prevWarp && prev.ExpectedDestination is { IsFinite: true } landing && !nodeWarp)
            {
                var hDistSq = HorizDistSq(landing, node.Position);
                if (hDistSq > maxSq)
                    issues.Add(Err("DF_DISCONTINUOUS_NODES", node.Id, $"Landing dist {MathF.Sqrt(hDistSq):F1}y > {MaxAdjacentJumpYalms}y from {prev.Id}.ExpectedDestination to {node.Id}"));
            }
        }

        if (!doc.AllowZeroElevation && doc.Nodes.Count >= 3 && totalCoords > 0 && !nonZeroY)
            issues.Add(Err("DF_ZERO_ELEVATION_COLLAPSE", "", $"All {totalCoords} coordinates have Y=0"));

        return issues;
    }

    public static bool IsWarpNode(FlowNodeDto node) =>
        node.Kind is "Shortcut" or "Transition"
        || (node.Kind == "Interactable" && node.InteractableKind is "Portal" or "Lift");

    private static float HorizDistSq(Vec3Dto a, Vec3Dto b)
    {
        var dx = a.X - b.X;
        var dz = a.Z - b.Z;
        return dx * dx + dz * dz;
    }

    private static SelfValidationIssue Err(string code, string nodeId, string msg) => new(true, code, nodeId, msg);
    private static SelfValidationIssue Warn(string code, string nodeId, string msg) => new(false, code, nodeId, msg);
}

/// <summary>Standard role profile defaults matching 1040.flow.json.</summary>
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

/// <summary>JSON serializer options aligned with DutyFlowJsonContext.</summary>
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
}
