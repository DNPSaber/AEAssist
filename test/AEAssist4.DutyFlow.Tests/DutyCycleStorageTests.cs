using System.Text.Json;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    [Theory]
    [InlineData(DutyLoopPhase.Before, 9, DutyCycleState.Error)]
    [InlineData(DutyLoopPhase.Between, 10, DutyCycleState.Finished)]
    [InlineData(DutyLoopPhase.After, 20, DutyCycleState.Finished)]
    public void StorageWaitsForRealInventoryAndOnlyFinalMinimumDecidesPartialSuccess(
        DutyLoopPhase phase, int remaining, DutyCycleState expected)
    {
        var loop = _plan.LoopOptions;
        loop.StoragePhases = loop.InventoryPhases = phase;
        var settings = loop.Settings(phase);
        settings.StoreBelowFreeSlots = 8;
        settings.StorageTargetFreeSlots = 20;
        settings.MinimumFreeSlots = 10;
        _ports.Readable = false;
        _ports.Snapshot = new(5, 0, 0);
        Assert.True(_cycle.StartMaintenanceOnly(_plan, phase, 0));
        Tick();
        Assert.Empty(_ports.Actions);
        _ports.Readable = true;
        Tick();
        Assert.Equal(DutyLoopAction.StoreToFreeSlots, Assert.Single(_ports.Actions));
        Assert.Equal(20, Assert.Single(_ports.Submitted).ResolvedPhaseSettings()!.StorageTargetFreeSlots);
        _ports.Snapshot = new(8, 0, 0);
        Tick();
        Assert.Equal(1, _ports.Polls);
        Assert.Equal(DutyMaintenanceStep.StoreToFreeSlots, _cycle.MaintenanceStep);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _ports.Snapshot = new(remaining, 0, 0);
        AdvanceTo(expected);
        Assert.Single(_ports.Actions);
        Assert.Equal(2, _ports.Polls);
        Assert.Equal(0, _ports.DutyCalls);
    }

    [Theory]
    [InlineData(8)]
    [InlineData(140)]
    public void StorageDoesNotCallPluginWhenAtOrAboveTrigger(int free)
    {
        var loop = _plan.LoopOptions;
        loop.StoragePhases = DutyLoopPhase.Between;
        loop.Settings(DutyLoopPhase.Between).StoreBelowFreeSlots = 8;
        _ports.Snapshot = new(free, 0, 0);
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Between, 0));
        AdvanceTo(DutyCycleState.Finished);
        Assert.Empty(_ports.Actions);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void StorageRuleChangesCancelThePendingTask(int change)
    {
        var loop = _plan.LoopOptions;
        loop.StoragePhases = DutyLoopPhase.After;
        var settings = loop.Settings(DutyLoopPhase.After);
        _ports.Snapshot = new(0, 0, 0);
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.After, 0));
        Tick();
        Assert.Single(_ports.Actions);
        if (change == 0) loop.StoragePhases = DutyLoopPhase.None;
        else if (change == 1) settings.StoreBelowFreeSlots++;
        else settings.StorageTargetFreeSlots++;
        _cycle.UpdatePlan(_plan);
        Tick();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal(1, _ports.Cancels);
        Assert.Equal(0, _ports.Polls);
    }

    [Fact]
    public void StorageIsOptInAndDoesNotReplaceLegacyInventorySteps()
    {
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>("""{"BeforeOrder":[4,2,3,1]}""")!;
        loop.Normalize();
        Assert.Equal(DutyLoopPhase.None, loop.StoragePhases);
        Assert.Equal(DutyMaintenanceStep.Restock, loop.BeforeOrder[0]);
        Assert.Single(loop.BeforeOrder, x => x == DutyMaintenanceStep.StoreToFreeSlots);
        loop.StoragePhases = DutyLoopPhase.Before;
        var before = loop.Settings(DutyLoopPhase.Before);
        before.StorageTargetFreeSlots = 30;
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.Between);
        before.StoreBelowFreeSlots = 0;
        loop.Normalize();
        Assert.Equal(DutyLoopPhase.Between, loop.StoragePhases);
        Assert.Equal(30, loop.BetweenSettings!.StorageTargetFreeSlots);
        Assert.Equal(8, loop.BetweenSettings.StoreBelowFreeSlots);
        Assert.Equal(DutyLoopPhase.None, loop.RestockPhases | loop.DesynthPhases | loop.TurnInPhases);
    }
}
