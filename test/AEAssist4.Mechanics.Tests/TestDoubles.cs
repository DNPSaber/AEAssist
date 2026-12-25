using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.Mechanics.Tests;

// Pure test doubles for AEAssist4.Mechanics unit tests (zero Dalamud/Core dependencies).
internal sealed class StubComputeClock : IComputeClock
{
    public long ElapsedMicroseconds { get; set; }
}

internal sealed class RecordingMechanicSink : IMechanicSink
{
    public List<HazardSpec> Hazards { get; } = [];
    public List<HazardSpec> FutureHazards { get; } = [];
    public List<TrailingWaveSpec> TrailingWaves { get; } = [];
    public List<GoalHintSpec> Goals { get; } = [];
    public List<SlotAssignmentSpec> SlotAssignments { get; } = [];
    public List<CoupledBandSpec> CoupledBands { get; } = [];
    public List<KinematicsSpec> Kinematics { get; } = [];
    public List<PriorityTargetSpec> PriorityTargets { get; } = [];
    public List<RadarMarkerSpec> RadarMarkers { get; } = [];
    public List<CombatHintSpec> CombatHints { get; } = [];
    public List<SprintWindowSpec> SprintWindows { get; } = [];
    public List<LineOfSightShelterSpec> LineOfSightShelters { get; } = [];
    public List<uint> OwnedActionIds { get; } = [];
    public List<uint> OwnedHeadmarkerIds { get; } = [];
    public List<uint> OwnedTetherIds { get; } = [];
    public ArenaBoundsSpec LastArena { get; private set; }
    public byte ActiveBranchMask { get; private set; }
    public bool HasResolvedBranch { get; private set; }
    public byte ResolvedBranchId { get; private set; }

    public void Clear()
    {
        Hazards.Clear();
        FutureHazards.Clear();
        TrailingWaves.Clear();
        Goals.Clear();
        SlotAssignments.Clear();
        CoupledBands.Clear();
        Kinematics.Clear();
        PriorityTargets.Clear();
        RadarMarkers.Clear();
        CombatHints.Clear();
        SprintWindows.Clear();
        LineOfSightShelters.Clear();
        OwnedActionIds.Clear();
        OwnedHeadmarkerIds.Clear();
        OwnedTetherIds.Clear();
    }

    public void SubmitHazard(in HazardSpec hazard) => Hazards.Add(hazard);
    public void SubmitFutureHazard(in HazardSpec hazard) => FutureHazards.Add(hazard);
    public void SetArenaBounds(in ArenaBoundsSpec bounds) => LastArena = bounds;
    public void SubmitGoal(in GoalHintSpec goal) => Goals.Add(goal);
    public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) => SlotAssignments.Add(assignment);
    public void SubmitCoupledBand(in CoupledBandSpec band) => CoupledBands.Add(band);
    public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
    public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
    public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
    public void SubmitTrailingWave(in TrailingWaveSpec wave) => TrailingWaves.Add(wave);
    public void SubmitKinematicsOverride(in KinematicsSpec kinematics) => Kinematics.Add(kinematics);
    public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) => SprintWindows.Add(sprintWindow);
    public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) => PriorityTargets.Add(priorityTarget);
    public void SubmitRadarMarker(in RadarMarkerSpec marker) => RadarMarkers.Add(marker);
    public void SubmitCombatHint(in CombatHintSpec hint) => CombatHints.Add(hint);

    public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId)
    {
        ActiveBranchMask = activeBranchMask;
        HasResolvedBranch = hasResolvedBranch;
        ResolvedBranchId = resolvedBranchId;
    }

    public void RegisterOwnedActionId(uint actionId) => OwnedActionIds.Add(actionId);
    public void RegisterOwnedHeadmarkerId(uint headmarkerId) => OwnedHeadmarkerIds.Add(headmarkerId);
    public void RegisterOwnedTetherId(uint tetherId) => OwnedTetherIds.Add(tetherId);
    public void SubmitLineOfSightShelter(in LineOfSightShelterSpec spec) => LineOfSightShelters.Add(spec);
}

internal sealed class TestEncounterModule : EncounterModule
{
    public TestEncounterModule(ArenaBoundsSpec? bounds = null)
        : base(bounds ?? ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
    {
    }

    protected override EncounterStateMachine BuildStateMachine()
    {
        var builder = new EncounterStateMachineBuilder();
        builder.Phase("P1", b => b.Timeout(1u, 999f, "p1_idle"));
        builder.Phase("P2", b => b.Timeout(2u, 999f, "p2_idle"));
        return builder.Build();
    }
}

internal sealed class NoOpMechanicSink : IMechanicSink
{
    public static readonly NoOpMechanicSink Instance = new();
    public void SubmitHazard(in HazardSpec hazard) { }
    public void SetArenaBounds(in ArenaBoundsSpec bounds) { }
    public void SubmitGoal(in GoalHintSpec goal) { }
    public void SubmitSlotAssignment(in SlotAssignmentSpec assignment) { }
    public void SubmitCoupledBand(in CoupledBandSpec band) { }
    public void SubmitTemporalAnchor(in TemporalAnchorSpec anchor) { }
    public void SubmitCloneProjection(in CloneProjectionSpec clone) { }
    public void SubmitDebuffWave(in DebuffWaveSpec wave) { }
    public void SubmitTrailingWave(in TrailingWaveSpec wave) { }
    public void SubmitKinematicsOverride(in KinematicsSpec kinematics) { }
    public void SubmitSprintWindow(in SprintWindowSpec sprintWindow) { }
    public void SubmitPriorityTarget(in PriorityTargetSpec priorityTarget) { }
    public void SubmitRadarMarker(in RadarMarkerSpec marker) { }
    public void SubmitCombatHint(in CombatHintSpec hint) { }
    public void SetBranchState(byte activeBranchMask, bool hasResolvedBranch, byte resolvedBranchId) { }
}
