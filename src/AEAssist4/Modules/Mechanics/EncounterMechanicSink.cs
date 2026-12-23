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
    /// <summary>Maximum engine-owned action IDs tracked for per-ID Layer A suppression.</summary>
    public const int MaxEngineOwnedActionIds = 32;
    /// <summary>Maximum coupled bands retained per frame.</summary>
    public const int MaxCoupledBands = 8;
    /// <summary>Maximum clone projections retained per frame.</summary>
    public const int MaxCloneProjections = 8;
    /// <summary>Maximum debuff waves retained per frame.</summary>
    public const int MaxDebuffWaves = 8;
    /// <summary>Maximum trailing waves retained per frame.</summary>
    public const int MaxTrailingWaves = 8;
    private const int MaxTrailingWaveStepsEmitted = 6;
    private const float TrailingWavePreSnapshotSec = 0.35f;
    private const float TrailingWavePostHitSec = 0.15f;

    private readonly HazardPrimitive[] _hazards = new HazardPrimitive[SolverWorkspace.MaxHazards];
    private readonly HazardMetadata[] _hazardMeta = new HazardMetadata[SolverWorkspace.MaxHazards];
    private readonly RadarMarkerSpec[] _radarMarkers = new RadarMarkerSpec[32];
    private readonly SlotAssignmentSpec[] _slotAssignments = new SlotAssignmentSpec[8];
    private readonly KinematicsSpec[] _knockbacks = new KinematicsSpec[MaxKnockbacks];
    private readonly CoupledBandSpec[] _coupledBands = new CoupledBandSpec[MaxCoupledBands];
    private readonly CloneProjectionSpec[] _cloneProjections = new CloneProjectionSpec[MaxCloneProjections];
    private readonly DebuffWaveSpec[] _debuffWaves = new DebuffWaveSpec[MaxDebuffWaves];
    private readonly TrailingWaveSpec[] _trailingWaves = new TrailingWaveSpec[MaxTrailingWaves];
    private readonly uint[] _engineOwnedActionIds = new uint[MaxEngineOwnedActionIds];
    private BranchSafeRegionBuffer8 _branchRegions;
    private int _hazardCount;
    private int _radarMarkerCount;
    private int _slotAssignmentCount;
    private int _knockbackCount;
    private int _coupledBandCount;
    private int _cloneProjectionCount;
    private int _debuffWaveCount;
    private int _trailingWaveCount;
    private int _engineOwnedActionIdCount;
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

    /// <summary>Active coupled band specs emitted this frame.</summary>
    public ReadOnlySpan<CoupledBandSpec> CoupledBands => _coupledBands.AsSpan(0, _coupledBandCount);

    /// <summary>Active clone projection specs emitted this frame.</summary>
    public ReadOnlySpan<CloneProjectionSpec> CloneProjections => _cloneProjections.AsSpan(0, _cloneProjectionCount);

    /// <summary>Active debuff wave specs emitted this frame.</summary>
    public ReadOnlySpan<DebuffWaveSpec> DebuffWaves => _debuffWaves.AsSpan(0, _debuffWaveCount);

    /// <summary>Active trailing wave specs emitted this frame.</summary>
    public ReadOnlySpan<TrailingWaveSpec> TrailingWaves => _trailingWaves.AsSpan(0, _trailingWaveCount);

    /// <summary>Fixed-capacity table of engine-owned ActionIds used for per-ID Layer A suppression.</summary>
    public ReadOnlySpan<uint> EngineOwnedActionIds => _engineOwnedActionIds.AsSpan(0, _engineOwnedActionIdCount);

    /// <summary>Active stochastic branch safe regions (fixed length 8).</summary>
    public ReadOnlySpan<BranchSafeRegion> BranchRegions => _branchRegions;

    /// <summary>Read-only reference to the inline branch safe region buffer.</summary>
    public ref readonly BranchSafeRegionBuffer8 BranchRegionBuffer => ref _branchRegions;

    /// <summary>Current unresolved stochastic branch bitmask (bit b corresponds to branch b).</summary>
    public byte ActiveBranchMask { get; private set; }

    /// <summary>Collapsed/resolved stochastic branch identifier (0 when unresolved).</summary>
    public byte ResolvedBranchId { get; private set; }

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

    /// <summary>Whether the submitted goal requires exact occupancy (defaults to true).</summary>
    public bool GoalRequiresExactOccupancy { get; private set; } = true;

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

    /// <summary>Registers a non-zero encounter-owned ActionId for per-ID suppression in Layer A sensing.</summary>
    public void RegisterEngineOwnedActionId(uint actionId)
    {
        if (actionId == 0u || _engineOwnedActionIdCount >= _engineOwnedActionIds.Length)
            return;

        for (var i = 0; i < _engineOwnedActionIdCount; i++)
        {
            if (_engineOwnedActionIds[i] == actionId)
                return;
        }

        _engineOwnedActionIds[_engineOwnedActionIdCount++] = actionId;
    }

    /// <summary>Clears all registered encounter-owned ActionIds.</summary>
    public void ClearEngineOwnedActionIds() => _engineOwnedActionIdCount = 0;

    /// <summary>Stores a safe region descriptor for a stochastic branch (0..7).</summary>
    public void SubmitBranchSafeRegion(in BranchSafeRegion region)
    {
        if (region.BranchId < TacticalInputSlot.MaxBranches)
            _branchRegions[region.BranchId] = region;
    }

    /// <summary>Clears all frame-local buffers before calling Emit/ProcessFrame.</summary>
    public void BeginFrame(float nowSec)
    {
        _nowSec = nowSec;
        _hazardCount = 0;
        _radarMarkerCount = 0;
        _slotAssignmentCount = 0;
        _knockbackCount = 0;
        _coupledBandCount = 0;
        _cloneProjectionCount = 0;
        _debuffWaveCount = 0;
        _trailingWaveCount = 0;
        _engineOwnedActionIdCount = 0;
        _branchRegions = default;
        ActiveBranchMask = 0;
        ResolvedBranchId = 0;
        _activeSource = HazardSourceKind.Declarative;
        HasArenaBounds = false;
        ArenaBounds = ArenaBounds.CreateUnbounded();
        HasGoal = false;
        Goal = GoalSpec.None();
        GoalIsMandatory = false;
        GoalRequiresExactOccupancy = true;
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
        GoalRequiresExactOccupancy = goal.RequiresExactOccupancy ?? true;
        LastGoalHintKind = goal.Kind;
        Goal = goal.Kind switch
        {
            GoalHintKind.SoakDisk => GoalSpec.CreateSoakDisk(goal.TargetXZ, MathF.Max(0.5f, goal.RadiusYalms), goal.Weight > 0f ? goal.Weight : 12f),
            GoalHintKind.StackOnAlly => GoalSpec.CreateSoakDisk(goal.TargetXZ, MathF.Max(1.0f, goal.RadiusYalms), goal.Weight > 0f ? goal.Weight : 8f),
            _ => GoalSpec.CreatePointAnchor(
                goal.TargetXZ,
                goal.DeadbandYalms > 0f ? goal.DeadbandYalms : 0.35f,
                goal.Weight > 0f ? goal.Weight : 2.5f,
                requiresExactOccupancy: GoalRequiresExactOccupancy)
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
        if (_coupledBandCount < _coupledBands.Length)
            _coupledBands[_coupledBandCount++] = band;

        var startSec = band.EndSec > band.StartSec ? band.StartSec : _nowSec;
        var endSec = band.EndSec > startSec ? band.EndSec : startSec + 1.0f;
        var dangerWeight = band.Weight > 0f ? band.Weight : 1f;

        var radius = band.Kind switch
        {
            CoupledBandKind.AllyCrystalMinkowski => band.ExclusionRadiusYalms > 0f
                ? band.ExclusionRadiusYalms
                : MathF.Max(0f, band.MinDistanceYalms),
            CoupledBandKind.ExtremumBait => MathF.Max(band.ExclusionRadiusYalms, band.MinDistanceYalms),
            _ => MathF.Max(0f, band.MinDistanceYalms) + MathF.Max(0f, band.ExclusionRadiusYalms)
        };

        if (radius > 0.05f)
        {
            SubmitHazard(HazardSpec.Circle(
                band.AnchorXZ,
                radius,
                startSec,
                endSec,
                certainty: band.PartnerEntityId != 0UL ? HazardCertainty.AllyOwnedDynamic : HazardCertainty.DeterministicStatic,
                ownerEntityId: band.PartnerEntityId,
                id: band.RuleId,
                dangerWeight: dangerWeight));
        }

        if (band.Kind == CoupledBandKind.PairDistanceBand && band.MaxDistanceYalms > radius + 0.1f && !HasGoal)
        {
            SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = band.AnchorXZ,
                RadiusYalms = band.MaxDistanceYalms,
                TargetEntityId = band.PartnerEntityId,
                Weight = dangerWeight,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = false
            });
        }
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
        if (_cloneProjectionCount < _cloneProjections.Length)
            _cloneProjections[_cloneProjectionCount++] = clone;

        var ownerId = clone.CloneEntityId != 0UL ? clone.CloneEntityId : clone.SourceEntityId;
        var id = unchecked((uint)(ownerId ^ (ownerId >> 32)) ^ 0x434C_0000u);
        var startSec = _nowSec;
        var endSec = clone.ResolveAtSec > startSec ? clone.ResolveAtSec : startSec + 0.5f;

        SubmitHazard(new HazardSpec
        {
            Id = id,
            Shape = clone.Shape,
            Certainty = HazardCertainty.DeterministicStatic,
            OriginXZ = clone.OriginXZ,
            FacingRad = clone.FacingRad,
            Param1 = MathF.Max(0f, clone.Param1),
            Param2 = MathF.Max(0f, clone.Param2),
            Param3 = MathF.Max(0f, clone.Param3),
            OwnerEntityId = ownerId,
            TargetPartyMask = PartyBitMask.All8,
            StartSec = startSec,
            EndSec = endSec,
            DangerWeight = 1f
        });
    }

    /// <inheritdoc />
    public void SubmitDebuffWave(in DebuffWaveSpec wave)
    {
        if (_debuffWaveCount < _debuffWaves.Length)
            _debuffWaves[_debuffWaveCount++] = wave;

        var startSec = _nowSec;
        var endSec = wave.ResolveAtSec > startSec ? wave.ResolveAtSec : startSec + 1.0f;

        if (wave.CleanseRequired)
            ShouldCleanseMask |= (byte)(wave.AffectedPartyMask.Bits & 0xFFu);

        if (wave.RequiresSpread && wave.RadiusYalms > 0f)
        {
            SubmitHazard(HazardSpec.Circle(
                wave.TargetXZ,
                wave.RadiusYalms,
                startSec,
                endSec,
                certainty: HazardCertainty.AllyOwnedDynamic,
                id: wave.WaveId,
                dangerWeight: 1f,
                targetPartyMask: wave.AffectedPartyMask));
        }

        if (wave.RequiresStack && !HasGoal)
        {
            SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = wave.TargetXZ,
                RadiusYalms = MathF.Max(1.0f, wave.RadiusYalms),
                TargetPartyMask = wave.AffectedPartyMask,
                Weight = 5f,
                StartSec = startSec,
                EndSec = endSec,
                IsMandatory = true
            });
        }
    }

    /// <inheritdoc />
    public void SubmitTrailingWave(in TrailingWaveSpec wave)
    {
        if (_trailingWaveCount < _trailingWaves.Length)
            _trailingWaves[_trailingWaveCount++] = wave;

        var steps = Math.Clamp(wave.RemainingSteps, 0, MaxTrailingWaveStepsEmitted);
        if (steps <= 0 || wave.RadiusYalms <= 0f)
            return;

        var dirLenSq = wave.DirectionXZ.LengthSquared();
        var dir = dirLenSq > 1e-6f ? wave.DirectionXZ / MathF.Sqrt(dirLenSq) : Vector2.UnitX;
        var radius = MathF.Max(0.5f, wave.RadiusYalms);
        var interval = MathF.Max(0.05f, wave.IntervalSec);
        var stepDist = MathF.Max(0f, wave.StepDistanceYalms);
        var confirmedSec = wave.ActionEffectConfirmedAtSec;

        for (var k = 0; k < steps && _hazardCount < _hazards.Length; k++)
        {
            var hitAtSec = wave.FirstHitAtSec + (interval * k);
            if (confirmedSec > 0f && hitAtSec <= confirmedSec)
                continue;

            var endSec = hitAtSec + TrailingWavePostHitSec;
            if (endSec <= _nowSec)
                continue;

            var startSec = MathF.Max(_nowSec, hitAtSec - TrailingWavePreSnapshotSec);
            var center = wave.OriginXZ + (dir * (stepDist * k));
            SubmitHazard(HazardSpec.Circle(
                center,
                radius,
                startSec,
                endSec,
                certainty: HazardCertainty.DeterministicStatic,
                id: unchecked(wave.WaveId + (uint)k),
                dangerWeight: 1f,
                isTrailingWave: true,
                actionEffectConfirmedAtSec: confirmedSec));
        }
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
        ResolvedBranchId = resolvedBranchId;
        var effectiveMask = resolvedBranchId != 0 && resolvedBranchId < TacticalInputSlot.MaxBranches
            ? (byte)(1 << resolvedBranchId)
            : activeBranchMask;
        ActiveBranchMask = effectiveMask;

        // Collapse stale branch regions that are no longer present in the effective mask.
        for (var b = 0; b < TacticalInputSlot.MaxBranches; b++)
        {
            if ((effectiveMask & (1 << b)) == 0)
                _branchRegions[b] = default;
        }
    }

    private static float? MinPositive(float? current, float candidate)
    {
        if (!float.IsFinite(candidate) || candidate < 0f)
            return current;

        return current.HasValue ? MathF.Min(current.Value, candidate) : candidate;
    }
}
