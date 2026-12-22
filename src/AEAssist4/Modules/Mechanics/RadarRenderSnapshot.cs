using System.Numerics;
using AEAssist4.ImGuiEx.Controls;

namespace AEAssist4.Mechanics;

/// <summary>Single hazard primitive snapshot copied for lock-free 2D radar and 3D scene rendering.</summary>
public readonly record struct RadarHazardItem(
    HazardPrimitive Primitive,
    float RemainingSec,
    uint ActionId = 0u,
    uint RuleId = 0u,
    HazardSourceKind Source = HazardSourceKind.Declarative,
    float AnchorY = 0f);

/// <summary>Single entity marker copied for 2D radar rendering.</summary>
public readonly record struct RadarEntityItem(
    Vector2 PositionXZ,
    float FacingRad,
    float HitboxRadius,
    bool IsBoss,
    bool IsSelf,
    bool IsParty);

/// <summary>Single knockback prediction guide copied for 2D radar and 3D scene rendering.</summary>
public readonly record struct KnockbackGuideItem(
    Vector2 OriginXZ,
    float DirectionRad,
    float DistanceYalms,
    bool IsRadial,
    float RemainingSec,
    bool ImmuneCanNegate);

/// <summary>Single slot anchor guide copied for debug overlays.</summary>
public readonly record struct SlotAnchorGuideItem(
    byte StageIndex,
    int SlotIndex,
    Vector2 AnchorXZ,
    bool IsSelf,
    bool IsLocked,
    RebindGatePhase GatePhase);

/// <summary>Immutable double-buffered snapshot consumed by 2D radar and 3D scene guide renderers.</summary>
public sealed class RadarRenderSnapshot
{
    /// <summary>Maximum hazards stored per visual frame.</summary>
    public const int MaxHazards = 64;

    /// <summary>Maximum entities stored per visual frame.</summary>
    public const int MaxEntities = 32;

    /// <summary>Maximum knockback guides stored per visual frame.</summary>
    public const int MaxKnockbacks = 8;

    /// <summary>Maximum slot anchor guides stored per visual frame.</summary>
    public const int MaxSlotAnchors = 8;

    /// <summary>Maximum refined waypoints stored per visual frame.</summary>
    public const int MaxWaypoints = SolverWorkspace.MaxWaypoints;

    /// <summary>Maximum SIPP corridor cell centers stored per visual frame.</summary>
    public const int MaxCorridorCenters = 64;

    /// <summary>Hazard buffer.</summary>
    public readonly RadarHazardItem[] Hazards = new RadarHazardItem[MaxHazards];

    /// <summary>Entity buffer.</summary>
    public readonly RadarEntityItem[] Entities = new RadarEntityItem[MaxEntities];

    /// <summary>Knockback guide buffer.</summary>
    public readonly KnockbackGuideItem[] Knockbacks = new KnockbackGuideItem[MaxKnockbacks];

    /// <summary>Slot anchor guide buffer.</summary>
    public readonly SlotAnchorGuideItem[] SlotAnchors = new SlotAnchorGuideItem[MaxSlotAnchors];

    /// <summary>Refined waypoint buffer (XZ).</summary>
    public readonly Vector2[] Waypoints = new Vector2[MaxWaypoints];

    /// <summary>L1 SIPP corridor cell center buffer (XZ).</summary>
    public readonly Vector2[] SippCorridorCenters = new Vector2[MaxCorridorCenters];

    /// <summary>Valid hazard count.</summary>
    public int HazardCount { get; set; }

    /// <summary>Valid entity count.</summary>
    public int EntityCount { get; set; }

    /// <summary>Valid knockback guide count.</summary>
    public int KnockbackCount { get; set; }

    /// <summary>Valid slot anchor guide count.</summary>
    public int SlotAnchorCount { get; set; }

    /// <summary>Valid waypoint count.</summary>
    public int WaypointCount { get; set; }

    /// <summary>Valid SIPP corridor center count.</summary>
    public int SippCorridorCount { get; set; }

    /// <summary>Current monotonic time in seconds.</summary>
    public float NowSec { get; set; }

    /// <summary>Player world XZ position.</summary>
    public Vector2 SelfPosition { get; set; }

    /// <summary>Player world Y elevation for 3D ground projection.</summary>
    public float SelfY { get; set; }

    /// <summary>Player facing angle in radians.</summary>
    public float SelfFacingRad { get; set; }

    /// <summary>Camera horizontal azimuth radians (FFXIV convention: forward = (sin a, cos a)).</summary>
    public float CameraAzimuthRadians { get; set; }

    /// <summary>Active arena bounds (Unbounded in corridors).</summary>
    public ArenaBounds Arena { get; set; } = ArenaBounds.CreateUnbounded();

    /// <summary>Whether the solver wants to move this frame.</summary>
    public bool NeedsMove { get; set; }

    /// <summary>Latest solver tier.</summary>
    public SolveTier LastTier { get; set; }

    /// <summary>Whether the solver reported no walkable escape path.</summary>
    public bool IsUnavoidable { get; set; }

    /// <summary>Solver final target point XZ.</summary>
    public Vector2 TargetPointXZ { get; set; }

    /// <summary>Solver immediate next waypoint XZ.</summary>
    public Vector2 NextWaypointXZ { get; set; }

    /// <summary>Whether the trajectory contains a SIPP wait segment.</summary>
    public bool HasSippWait { get; set; }

    /// <summary>SIPP wait position XZ.</summary>
    public Vector2 WaitPointXZ { get; set; }

    /// <summary>SIPP wait duration in seconds.</summary>
    public float WaitDurationSec { get; set; }

    /// <summary>Whether the module is actively controlling movement (false in pure visual-assist mode).</summary>
    public bool IsControlMovementActive { get; set; }

    /// <summary>Whether the encounter engine/script is active.</summary>
    public bool HasEncounterEngine { get; set; }

    /// <summary>Active duty key (empty if none).</summary>
    public string ActiveDutyKey { get; set; } = string.Empty;

    /// <summary>Resets transient counts before filling.</summary>
    public void Clear()
    {
        HazardCount = 0;
        EntityCount = 0;
        KnockbackCount = 0;
        SlotAnchorCount = 0;
        WaypointCount = 0;
        SippCorridorCount = 0;
        NeedsMove = false;
        LastTier = SolveTier.None;
        IsUnavoidable = false;
        HasSippWait = false;
        WaitPointXZ = Vector2.Zero;
        WaitDurationSec = 0f;
        NextWaypointXZ = Vector2.Zero;
        IsControlMovementActive = false;
        HasEncounterEngine = false;
        ActiveDutyKey = string.Empty;
        Arena = ArenaBounds.CreateUnbounded();
    }
}

/// <summary>Read-only state source powering 2D radar and 3D scene guide overlay renderers.</summary>
public interface IMechanicsRadarStateSource
{
    /// <summary>Whether the 2D radar window should render.</summary>
    bool IsRadarVisible { get; }

    /// <summary>Whether 3D ground scene guides should render.</summary>
    bool Is3DProjectionEnabled { get; }

    /// <summary>Current radar orientation mode.</summary>
    RadarOrientationMode OrientationMode { get; }

    /// <summary>Current manual zoom factor.</summary>
    float ZoomScale { get; }

    /// <summary>Attempts to obtain the latest published visual snapshot.</summary>
    bool TryGetSnapshot(out RadarRenderSnapshot snapshot);
}

/// <summary>Fallback no-op radar state source.</summary>
internal sealed class NullMechanicsRadarStateSource : IMechanicsRadarStateSource
{
    public static NullMechanicsRadarStateSource Instance { get; } = new();
    public bool IsRadarVisible => false;
    public bool Is3DProjectionEnabled => false;
    public RadarOrientationMode OrientationMode => RadarOrientationMode.NorthUp;
    public float ZoomScale => 1.0f;
    public bool TryGetSnapshot(out RadarRenderSnapshot snapshot)
    {
        snapshot = null!;
        return false;
    }
}
