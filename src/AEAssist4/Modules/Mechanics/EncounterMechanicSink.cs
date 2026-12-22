using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>Origin source classification for an active hazard primitive.</summary>
public enum HazardSourceKind : byte
{
    /// <summary>Emitted by the declarative JSON encounter engine.</summary>
    Declarative = 0,
    /// <summary>Emitted by a custom C# encounter script.</summary>
    Script = 1,
    /// <summary>Sensed automatically from an entity cast.</summary>
    AutoCast = 2,
    /// <summary>Sensed automatically from a generic combat event.</summary>
    AutoEvent = 3
}

/// <summary>Lightweight diagnostic metadata paired with a <see cref="HazardPrimitive"/>.</summary>
public readonly record struct HazardMetadata(uint ActionId, uint RuleId, HazardSourceKind Source);

/// <summary>
/// Zero-allocation frame-local <see cref="IMechanicSink"/> collecting declarative engine and custom script outputs:
/// hazards, arena bounds, goals, facing locks / special modes, combat hints (raidwide / tank buster / cleanse masks),
/// priority target recommendations, sprint windows, and radar markers.
/// </summary>
public sealed class EncounterMechanicSink : IMechanicSink
{
    /// <summary>Maximum knockback specs retained per frame.</summary>
    public const int MaxKnockbacks = 8;

    private readonly HazardPrimitive[] _hazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _hazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly RadarMarkerSpec[] _radarMarkers = new RadarMarkerSpec[32];
    private readonly SlotAssignmentSpec[] _slotAssignments = new SlotAssignmentSpec[8];
    private readonly KinematicsSpec[] _knockbacks = new KinematicsSpec[MaxKnockbacks];
    private int _hazardCount;
    private int _radarMarkerCount;
    private int _slotAssignmentCount;
    private int _knockbackCount;
    private HazardSourceKind _activeSource = HazardSourceKind.Declarative;

    /// <summary>Current frame hazards emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<HazardPrimitive> Hazards => _hazards.AsSpan(0, _hazardCount);

    /// <summary>Parallel diagnostic metadata for <see cref="Hazards"/>.</summary>
    public ReadOnlySpan<HazardMetadata> HazardMeta => _hazardMeta.AsSpan(0, _hazardCount);

    /// <summary>Current frame radar markers emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<RadarMarkerSpec> RadarMarkers => _radarMarkers.AsSpan(0, _radarMarkerCount);

    /// <summary>Current frame slot assignments emitted by the encounter engine/script.</summary>
    public ReadOnlySpan<SlotAssignmentSpec> SlotAssignments => _slotAssignments.AsSpan(0, _slotAssignmentCount);

    /// <summary>Active knockback specs emitted this frame.</summary>
    public ReadOnlySpan<KinematicsSpec> Knockbacks => _knockbacks.AsSpan(0, _knockbackCount);

    /// <summary>Whether any arena bounds were submitted this frame.</summary>
    public bool HasArenaBounds { get; private set; }

    /// <summary>Latest arena bounds emitted this frame.</summary>
    public ArenaBounds ArenaBounds { get; private set; } = ArenaBounds.CreateUnbounded();

    /// <summary>Whether any explicit goal hint was submitted this frame.</summary>
    public bool HasGoal { get; private set; }

    /// <summary>Latest goal specification emitted this frame.</summary>
    public GoalSpec Goal { get; private set; } = GoalSpec.None();

    /// <summary>Whether the submitted goal is mandatory (stack/spread/tower/move-to).</summary>
    public bool GoalIsMandatory { get; private set; }

    /// <summary>Original goal hint kind submitted this frame.</summary>
    public GoalHintKind LastGoalHintKind { get; private set; }

    /// <summary>Locked facing direction (radians) emitted by gaze/forced-march/return mechanics.</summary>
    public float? LockedFacingRad { get; private set; }

    /// <summary>Whether actions should be suppressed (pyretic/freezing).</summary>
    public bool SuppressActions { get; private set; }

    /// <summary>Whether target-facing actions should be suppressed (gaze).</summary>
    public bool SuppressTargetFacingActions { get; private set; }

    /// <summary>Imminent special mode (pyretic/no-movement/freezing).</summary>
    public WorldSpecialMode ImminentSpecialMode { get; private set; }

    /// <summary>Whether forbidden directions (gaze) are active.</summary>
    public bool ForbiddenDirectionsActive { get; private set; }

    /// <summary>Whether an upcoming sprint window was requested.</summary>
    public bool WantSprint { get; private set; }

    /// <summary>Seconds until the next raidwide impact.</summary>
    public float? NextRaidwideInSec { get; private set; }

    /// <summary>Seconds until the next tank buster impact.</summary>
    public float? NextTankBusterInSec { get; private set; }

    /// <summary>Seconds until the next knockback impact.</summary>
    public float? NextKnockbackInSec { get; private set; }

    /// <summary>Bitmask of party slots requiring cleanse/Esuna.</summary>
    public byte ShouldCleanseMask { get; private set; }

    /// <summary>Bitmask of party slots targeted by an imminent tank buster.</summary>
    public byte TankBusterPlayersMask { get; private set; }

    /// <summary>Latest priority target recommendation emitted this frame.</summary>
    public PriorityTargetSpec? PriorityTarget { get; private set; }

    private float _nowSec;

    /// <summary>Sets the active source classification for subsequent submissions in this frame.</summary>
    public void SetActiveSource(HazardSourceKind source) => _activeSource = source;

    /// <summary>Clears all frame-local buffers before calling Emit/ProcessFrame.</summary>
    public void BeginFrame(float nowSec)
    {
        _nowSec = nowSec;
        _hazardCount = 0;
        _radarMarkerCount = 0;
        _slotAssignmentCount = 0;
        _knockbackCount = 0;
        _activeSource = HazardSourceKind.Declarative;
        HasArenaBounds = false;
        ArenaBounds = ArenaBounds.CreateUnbounded();
        HasGoal = false;
        Goal = GoalSpec.None();
        GoalIsMandatory = false;
        LastGoalHintKind = GoalHintKind.PointAnchor;
        LockedFacingRad = null;
        SuppressActions = false;
        SuppressTargetFacingActions = false;
        ImminentSpecialMode = WorldSpecialMode.None;
        ForbiddenDirectionsActive = false;
        WantSprint = false;
        NextRaidwideInSec = null;
        NextTankBusterInSec = null;
        NextKnockbackInSec = null;
        ShouldCleanseMask = 0;
        TankBusterPlayersMask = 0;
        PriorityTarget = null;
    }

    /// <inheritdoc />
    public void SubmitHazard(in HazardSpec hazard)
    {
        if (_hazardCount >= _hazards.Length)
            return;

        _hazards[_hazardCount] = hazard.ToPrimitive();
        _hazardMeta[_hazardCount] = new HazardMetadata(0u, hazard.Id, _activeSource);
        _hazardCount++;
    }

    /// <inheritdoc />
    public void SetArenaBounds(in ArenaBoundsSpec bounds)
    {
        HasArenaBounds = true;
        ArenaBounds = bounds.ToArenaBounds();
    }

    /// <inheritdoc />
    public void SubmitGoal(in GoalHintSpec goal)
    {
        HasGoal = true;
        GoalIsMandatory = goal.IsMandatory;
        LastGoalHintKind = goal.Kind;
        Goal = goal.Kind switch
        {
            GoalHintKind.SoakDisk => GoalSpec.CreateSoakDisk(goal.TargetXZ, MathF.Max(0.5f, goal.RadiusYalms), goal.Weight > 0f ? goal.Weight : 12f),
            GoalHintKind.StackOnAlly => GoalSpec.CreateSoakDisk(goal.TargetXZ, MathF.Max(1.0f, goal.RadiusYalms), goal.Weight > 0f ? goal.Weight : 8f),
            _ => GoalSpec.CreatePointAnchor(goal.TargetXZ, goal.DeadbandYalms > 0f ? goal.DeadbandYalms : 0.35f, goal.Weight > 0f ? goal.Weight : 2.5f)
        };
    }

    /// <inheritdoc />
    public void SubmitSlotAssignment(in SlotAssignmentSpec assignment)
    {
        if (_slotAssignmentCount < _slotAssignments.Length)
            _slotAssignments[_slotAssignmentCount++] = assignment;
    }

    /// <inheritdoc />
    public void SubmitCoupledBand(in CoupledBandSpec band)
    {
    }

    /// <inheritdoc />
    public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor)
    {
        if (anchor.HasFacingLock && float.IsFinite(anchor.LockFacingRad))
            LockedFacingRad = anchor.LockFacingRad;
    }

    /// <inheritdoc />
    public void SubmitCloneProjection(in CloneProjectionSpec clone)
    {
    }

    /// <inheritdoc />
    public void SubmitDebuffWave(in DebuffWaveSpec wave)
    {
    }

    /// <inheritdoc />
    public void SubmitTrailingWave(in TrailingWaveSpec wave)
    {
    }

    /// <inheritdoc />
    public void SubmitKinematicsOverride(in KinematicsSpec kinematics)
    {
        switch (kinematics.Kind)
        {
            case KinematicsKind.Gaze:
                ForbiddenDirectionsActive = true;
                SuppressTargetFacingActions = true;
                if (float.IsFinite(kinematics.DirectionRad))
                    LockedFacingRad = kinematics.DirectionRad + MathF.PI;
                break;
            case KinematicsKind.ForcedMarch:
                if (float.IsFinite(kinematics.DirectionRad))
                    LockedFacingRad = kinematics.DirectionRad;
                break;
            case KinematicsKind.Knockback:
                NextKnockbackInSec = MinPositive(NextKnockbackInSec, kinematics.EndSec - _nowSec);
                if (_knockbackCount < _knockbacks.Length)
                    _knockbacks[_knockbackCount++] = kinematics;
                break;
            case KinematicsKind.Pyretic:
                ImminentSpecialMode = WorldSpecialMode.Pyretic;
                SuppressActions = true;
                break;
            case KinematicsKind.Freezing:
                ImminentSpecialMode = WorldSpecialMode.Freezing;
                SuppressActions = true;
                break;
            case KinematicsKind.Acceleration:
                ImminentSpecialMode = WorldSpecialMode.NoMovement;
                break;
        }
    }

    /// <inheritdoc />
    public void SubmitSprintWindow(in SprintWindowSpec sprintWindow)
    {
        WantSprint = true;
    }

    /// <inheritdoc />
    public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget)
    {
        if (!PriorityTarget.HasValue || priorityTarget.Priority > PriorityTarget.Value.Priority)
            PriorityTarget = priorityTarget;
    }

    /// <inheritdoc />
    public void SubmitRadarMarker(in RadarMarkerSpec marker)
    {
        if (_radarMarkerCount < _radarMarkers.Length)
            _radarMarkers[_radarMarkerCount++] = marker;
    }

    /// <inheritdoc />
    public void SubmitCombatHint(in CombatHintSpec hint)
    {
        switch (hint.Kind)
        {
            case CombatHintKind.Raidwide:
                NextRaidwideInSec = MinPositive(NextRaidwideInSec, hint.TriggerAtSec - _nowSec);
                break;
            case CombatHintKind.TankBuster:
                NextTankBusterInSec = MinPositive(NextTankBusterInSec, hint.TriggerAtSec - _nowSec);
                TankBusterPlayersMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
            case CombatHintKind.Cleanse:
                ShouldCleanseMask |= (byte)(hint.TargetPartyMask.Bits & 0xFFu);
                break;
        }
    }

    /// <inheritdoc />
    public void SetBranchState(byte activeBranchMask, byte resolvedBranchId = 0)
    {
    }

    private static float? MinPositive(float? current, float candidate)
    {
        if (!float.IsFinite(candidate) || candidate < 0f)
            return current;

        return current.HasValue ? MathF.Min(current.Value, candidate) : candidate;
    }
}
