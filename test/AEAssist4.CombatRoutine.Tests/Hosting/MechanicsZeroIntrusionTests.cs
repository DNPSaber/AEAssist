using AEAssist4.Config;
using AEAssist4.Mechanics;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

// Verifies zero intrusion when Mechanics and Radar are both disabled:
// no background tactical solver thread spawned and no data/packs/_official/duties/ disk read or parsing.
public sealed class MechanicsZeroIntrusionTests
{
    private sealed class ZeroClock : IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    [Fact]
    public void DisabledMechanicsAndRadarSpawnNoSolverThreadAndDoNotLoadDutiesCatalog()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = false;
        config.Mechanics.Radar.Enabled = false;
        config.Mechanics.AsyncSolverEnabled = true;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        var hazardSensor = new AutoHazardSensor(data: new AEAssist4.Simulator.Mocks.MockMemApiData());
        var hintsChannel = new MechanicsWorldHintsChannel();
        var unplannedHits = new MechanicsUnplannedHitTracker();
        using var coordinator = new MechanicsCoordinator(
            config,
            encounterHost,
            hazardSensor,
            dispatcher,
            hintsChannel,
            unplannedHits);

        Assert.False(coordinator.RequiresFullFrameSampling);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(encounterHost.IsCatalogLoaded);
        Assert.Equal(0, encounterHost.LoadedDutyCount);
        Assert.False(dispatcher.IsAsyncThreadRunning);
        Assert.False(dispatcher.IsWorkspaceAllocated);

        // Sending a combat frame while both toggles are off must keep everything cold and lazy.
        var frame = new CombatRoutine.Contracts.CombatFrame
        {
            Header = new CombatRoutine.Contracts.CombatFrameHeader { SampledAtMs = 1000L }
        };
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(encounterHost.IsCatalogLoaded);
        Assert.Equal(0, encounterHost.LoadedDutyCount);
        Assert.False(dispatcher.IsAsyncThreadRunning);
        Assert.False(dispatcher.IsWorkspaceAllocated);

        // No background OS thread named AE4.Mechanics.TacticalSolver or AE4.Trust.TacticalSolver should exist.
        // Note: .NET does not expose managed Thread names globally, so we verify IsAsyncThreadRunning == false
        // and confirm AsyncTacticalComputeHost itself never starts on construction.
        using var directHost = new AsyncTacticalComputeHost(new TacticalPipelineKernel(clock), clock);
        Assert.False(directHost.IsRunning);
    }

    [Fact]
    public void EnabledWithAllOutputsDisabledRemainsStrictlyLazy()
    {
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = false;
        config.Mechanics.Radar.Enabled = false;
        config.Mechanics.Radar.ShowWorld3DOverlay = false;
        config.Mechanics.AsyncSolverEnabled = true;

        var clock = new ZeroClock();
        using var encounterHost = new EncounterHost(config, computeClock: clock);
        using var dispatcher = new MechanicsSolveDispatcher(config, clock);
        using var coordinator = new MechanicsCoordinator(
            config,
            encounterHost,
            new AutoHazardSensor(data: new AEAssist4.Simulator.Mocks.MockMemApiData()),
            dispatcher,
            new MechanicsWorldHintsChannel(),
            new MechanicsUnplannedHitTracker());

        Assert.False(config.Mechanics.ControlMovement);
        Assert.False(coordinator.RequiresFullFrameSampling);
        Assert.False(coordinator.IsRadarVisible);
        Assert.False(coordinator.Is3DProjectionEnabled);

        var frame = new CombatRoutine.Contracts.CombatFrame
        {
            Header = new CombatRoutine.Contracts.CombatFrameHeader { SampledAtMs = 1000L }
        };
        coordinator.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.False(encounterHost.IsCatalogLoaded);
        Assert.False(dispatcher.IsAsyncThreadRunning);
        Assert.False(dispatcher.IsWorkspaceAllocated);
    }
}
