using System.Numerics;
using AEAssist4.ImGuiEx.Controls;

namespace AEAssist4.Mechanics;

/// <summary>Single hazard primitive snapshot copied for lock-free 2D radar rendering.</summary>
public readonly record struct RadarHazardItem(
    HazardPrimitive Primitive,
    float RemainingSec);

/// <summary>Single entity marker copied for 2D radar rendering.</summary>
public readonly record struct RadarEntityItem(
    Vector2 PositionXZ,
    float FacingRad,
    float HitboxRadius,
    bool IsBoss,
    bool IsSelf,
    bool IsParty);

/// <summary>Immutable double-buffered snapshot consumed by <see cref="MechanicsRadarOverlayRenderer"/>.</summary>
public sealed class RadarRenderSnapshot
{
    /// <summary>Maximum hazards stored per radar frame.</summary>
    public const int MaxHazards = 64;

    /// <summary>Maximum entities stored per radar frame.</summary>
    public const int MaxEntities = 32;

    /// <summary>Hazard buffer.</summary>
    public readonly RadarHazardItem[] Hazards = new RadarHazardItem[MaxHazards];

    /// <summary>Entity buffer.</summary>
    public readonly RadarEntityItem[] Entities = new RadarEntityItem[MaxEntities];

    /// <summary>Valid hazard count.</summary>
    public int HazardCount { get; set; }

    /// <summary>Valid entity count.</summary>
    public int EntityCount { get; set; }

    /// <summary>Current monotonic time in seconds.</summary>
    public float NowSec { get; set; }

    /// <summary>Player world XZ position.</summary>
    public Vector2 SelfPosition { get; set; }

    /// <summary>Player facing angle in radians.</summary>
    public float SelfFacingRad { get; set; }

    /// <summary>Camera horizontal azimuth radians (FFXIV convention: forward = (sin a, cos a)).</summary>
    public float CameraAzimuthRadians { get; set; }

    /// <summary>Active arena bounds (Unbounded in corridors).</summary>
    public ArenaBounds Arena { get; set; } = ArenaBounds.CreateUnbounded();

    /// <summary>Whether the solver wants to move this frame.</summary>
    public bool NeedsMove { get; set; }

    /// <summary>Solver target point XZ.</summary>
    public Vector2 TargetPointXZ { get; set; }

    /// <summary>Whether the encounter engine/script is active.</summary>
    public bool HasEncounterEngine { get; set; }

    /// <summary>Active duty key (empty if none).</summary>
    public string ActiveDutyKey { get; set; } = string.Empty;

    /// <summary>Resets transient counts before filling.</summary>
    public void Clear()
    {
        HazardCount = 0;
        EntityCount = 0;
        NeedsMove = false;
        HasEncounterEngine = false;
        ActiveDutyKey = string.Empty;
        Arena = ArenaBounds.CreateUnbounded();
    }
}

/// <summary>Read-only state source powering <see cref="MechanicsRadarOverlayRenderer"/>.</summary>
public interface IMechanicsRadarStateSource
{
    /// <summary>Whether the 2D radar window should render.</summary>
    bool IsRadarVisible { get; }

    /// <summary>Whether minimal 3D ground projection is enabled.</summary>
    bool Is3DProjectionEnabled { get; }

    /// <summary>Current radar orientation mode.</summary>
    RadarOrientationMode OrientationMode { get; }

    /// <summary>Current manual zoom factor.</summary>
    float ZoomScale { get; }

    /// <summary>Attempts to obtain the latest published radar snapshot.</summary>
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
