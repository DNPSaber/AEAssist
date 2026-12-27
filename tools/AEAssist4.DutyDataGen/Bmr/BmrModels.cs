using System.Numerics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>Arena shape kinds extracted from BossModReborn modules.</summary>
internal enum BmrArenaKind : byte
{
    Unbounded = 0,
    Circle = 1,
    Square = 2,
    Rect = 3,
    Custom = 4,
}

/// <summary>Parsed arena definition from a BMR BossModule.</summary>
internal sealed class BmrArenaSpec
{
    public BmrArenaKind Kind { get; set; } = BmrArenaKind.Circle;
    public Vector2 CenterXZ { get; set; } = Vector2.Zero;
    public float HalfWidthOrRadius { get; set; } = 20f;
    public float HalfLength { get; set; } = 20f;
    public float RotationRad { get; set; }
    public bool IsDynamic { get; set; }
    public bool ArenaResolved { get; set; }
    public bool CenterResolved { get; set; }
    public bool IsSimpleBossModule { get; set; }
    public List<BmrCutoutSpec> Cutouts { get; } = [];
    public List<Vector2> OuterVertices { get; } = [];
    public List<List<Vector2>> OuterParts { get; } = [];
    public List<List<Vector2>> HolePolygons { get; } = [];
    public List<BmrMapEffectArenaRule> MapEffectArenaRules { get; } = [];
}

/// <summary>Static cutout extracted from BMR ArenaBoundsCustom.</summary>
internal readonly record struct BmrCutoutSpec(bool IsRect, Vector2 CenterXZ, float Param1, float Param2, float RotationRad);

/// <summary>Dynamic arena change extracted from BMR OnMapEffect switch cases.</summary>
internal sealed record BmrMapEffectArenaRule(
    byte Index,
    uint State,
    BmrArenaSpec Bounds,
    bool HasBounds,
    Vector2 CenterXZ,
    bool HasCenter,
    string SourceComponent);

/// <summary>Parsed shape extracted from BMR AOEShape* expressions or float radius arguments.</summary>
internal readonly record struct BmrAoeShape(
    string Kind,
    float Param1,
    float Param2,
    float Param3,
    bool IsCharge = false,
    bool IsFallback = false,
    float DirectionOffsetRad = 0f,
    bool InvertForbiddenZone = false);

/// <summary>Single combat hint entry extracted from BMR hint/raidwide/tankbuster/cleanse/interrupt components.</summary>
internal readonly record struct BmrHintEntry(string Kind, uint ActionId, uint StatusId, byte Severity, string HintCode);

/// <summary>A parsed BMR component with typed constructor extraction and custom-override flags.</summary>
internal sealed class BmrComponentSpec
{
    public string ClassName { get; init; } = string.Empty;
    public string BaseTypeName { get; set; } = string.Empty;
    public string SourceFile { get; init; } = string.Empty;
    public bool HasCustomLogic { get; set; }
    public List<string> CustomReasons { get; } = [];
    public List<BmrEmission> Emissions { get; } = [];
}

/// <summary>Typed code-generation emission targeting AEAssist4.Mechanics Phase 2 components.</summary>
internal sealed class BmrEmission
{
    public required string Kind { get; init; }
    public string SourceComponent { get; init; } = string.Empty;
    public uint[] ActionIds { get; init; } = [];
    public uint[] SecondaryActionIds { get; init; } = [];
    public uint[] DataIds { get; init; } = [];
    public uint[] IconIds { get; init; } = [];
    public uint[] StatusIds { get; init; } = [];
    public uint[] TetherIds { get; init; } = [];
    public string Shape { get; init; } = "Circle";
    public float Param1 { get; init; }
    public float Param2 { get; init; }
    public float Param3 { get; init; }
    public float DurationSec { get; init; }
    public float DelaySec { get; init; }
    public int IntParam1 { get; init; }
    public int IntParam2 { get; init; }
    public bool Flag1 { get; init; }
    public bool Flag2 { get; init; }
    public bool Flag3 { get; init; }
    public bool Flag4 { get; init; }
    public string StringParam { get; init; } = string.Empty;
    public List<BmrHintEntry> Hints { get; init; } = [];
    public uint[] SecondaryDataIds { get; init; } = [];
    public int MaxCasts { get; init; }
    public float RiskyWithSecondsLeft { get; init; }
    public bool StopAtWall { get; init; }
    public bool StopAfterWall { get; init; }
    public float MinDistance { get; init; }
    public float MoveHintLength { get; init; }
    public bool Inverted { get; init; }
    public bool SpreadChains { get; init; } = true;
    public bool OriginAtTarget { get; init; }
    public float ForwardOffsetRad { get; init; }
    public float DirectionOffsetRad { get; init; }
    public float IntervalSec { get; init; }
    public int NumHits { get; init; }
    public string Shape2 { get; init; } = string.Empty;
    public float Param1B { get; init; }
    public float Param2B { get; init; }
    public bool HasSafeWall { get; init; }
    public float SafeWallDirRad { get; init; }
    public (uint StatusId, StayMoveRole Role)[] StayMovePairs { get; init; } = [];
    public (int Slot, string Role)[] WildChargeRoles { get; init; } = [];
}

/// <summary>Parsed BossModReborn [ModuleInfo] boss module.</summary>
internal sealed class BmrParsedModule
{
    public string ClassName { get; init; } = string.Empty;
    public string Namespace { get; init; } = string.Empty;
    public string FilePath { get; init; } = string.Empty;
    public string RelativePath { get; init; } = string.Empty;
    public string GroupType { get; set; } = string.Empty;
    public uint GroupId { get; set; }
    public string HuntRankName { get; set; } = string.Empty;
    public uint NameId { get; set; }
    public int SortOrder { get; set; }
    public int? PlanLevel { get; set; }
    public string Maturity { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string Expansion { get; set; } = string.Empty;
    public uint PrimaryActorOid { get; set; }
    public List<uint> AdditionalBossOids { get; } = [];
    public BmrArenaSpec Arena { get; set; } = new();
    public bool IsTrivialPhase { get; set; } = true;
    public bool HasModuleCustomHints { get; set; }
    public bool HasModuleCustomUpdate { get; set; }
    public bool HasInteractWithTarget { get; set; }
    public bool HasTeleporters { get; set; }
    public bool HasTemporaryObstacles { get; set; }
    public List<string> ModuleCustomReasons { get; } = [];
    public List<BmrComponentSpec> Components { get; } = [];
    public Dictionary<string, Dictionary<string, uint>> Enums { get; } = new(StringComparer.Ordinal);
}

/// <summary>Per-duty transpilation outcome used for reporting.</summary>
internal sealed class BmrDutyOutcome
{
    public string DutyKey { get; init; } = string.Empty;
    public uint TerritoryId { get; init; }
    public uint ContentFinderConditionId { get; init; }
    public string ContentType { get; init; } = string.Empty;
    public bool IsHighEnd { get; init; }
    public bool HasFlow { get; init; }
    public bool IsDawnContent { get; init; }
    public bool Preserved { get; init; }
    public int BossCount { get; init; }
    public int EmissionCount { get; init; }
    public int TodoCount { get; init; }
    public List<string> TodoReasons { get; } = [];
    public List<string> BossNames { get; } = [];
    public string ScriptPath { get; init; } = string.Empty;
}
