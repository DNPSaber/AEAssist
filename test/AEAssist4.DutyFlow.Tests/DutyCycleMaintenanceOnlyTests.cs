using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    [Theory]
    [InlineData(DutyLoopPhase.Before, "/plugin first")]
    [InlineData(DutyLoopPhase.Between, "/plugin between")]
    [InlineData(DutyLoopPhase.After, "/plugin last")]
    public void StandaloneRunsOnlyRequestedPhaseIgnoringStopConditions(DutyLoopPhase phase, string expected)
    {
        var loop = _plan.LoopOptions;
        loop.StopLevel = 1;
        loop.StopFreeSlots = 139;
        loop.StopCollectionComplete = true;
        loop.CommandPhases = All;
        loop.Settings(DutyLoopPhase.Before).Commands = ["/plugin first"];
        loop.Settings(DutyLoopPhase.Between).Commands = ["/plugin between"];
        loop.Settings(DutyLoopPhase.After).Commands = ["/plugin last"];
        Assert.True(_cycle.StartMaintenanceOnly(_plan, phase, 0));
        Assert.True(_cycle.MaintenanceOnly);
        Assert.Equal(phase, _cycle.LoopPhase);
        Tick(level: 100);
        AdvanceTo(DutyCycleState.Finished);
        Tick();
        Assert.True(_cycle.MaintenanceOnly);
        Assert.Equal([expected], _ports.Commands);
        Assert.Empty(_ports.CollectionChecks);
        Assert.Empty(_ports.Events);
        Assert.Equal(0, _ports.DutyCalls);
        Assert.Null(_cycle.SelectedDocument);
        Assert.Equal(0, _cycle.CompletedRuns);
        _plan.LoopOptions = new();
        _cycle.Start(_plan, _now);
        Assert.False(_cycle.MaintenanceOnly);
        AdvanceTo(DutyCycleState.WaitingForMatch);
    }

    [Theory]
    [InlineData(DutyLoopAction.Exchange)]
    [InlineData(DutyLoopAction.TurnIn)]
    public void StandaloneCompanySubmitsOnlyOneChosenActionWithPhaseParameters(DutyLoopAction expected)
    {
        var loop = _plan.LoopOptions;
        loop.ExchangePhases = expected == DutyLoopAction.Exchange ? DutyLoopPhase.Between : DutyLoopPhase.After;
        loop.TurnInPhases = expected == DutyLoopAction.TurnIn ? DutyLoopPhase.Between : DutyLoopPhase.Before;
        var settings = loop.Settings(DutyLoopPhase.Between);
        settings.TurnInProvider = DutyTurnInProvider.CrossSort;
        settings.TurnInAtMostSlots = 7;
        settings.ExchangeAbove = 65000;
        settings.KeepSeals = 59000;
        settings.MaxExchangeQuantity = 3;
        settings.ExchangeItemId = 21072;
        _ports.Snapshot = new(7, 65000, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Between, 0));
        AdvanceTo(DutyCycleState.Finished);
        Tick();
        Assert.Equal(expected, Assert.Single(_ports.Actions));
        var submitted = Assert.Single(_ports.Submitted);
        Assert.Equal(DutyTurnInProvider.CrossSort, submitted.TurnInProvider);
        Assert.Equal(8, submitted.TurnInBelowSlots);
        Assert.Equal(65000, submitted.ExchangeAbove);
        Assert.Equal(59000, submitted.KeepSeals);
        Assert.Equal(3, submitted.MaxExchangeQuantity);
        Assert.Equal(21072u, submitted.ExchangeItemId);
        Assert.Equal(1, _ports.Polls);
        Assert.Equal(0, _ports.DutyCalls);
    }

    [Theory]
    [InlineData(139, DutyCycleState.Error)]
    [InlineData(140, DutyCycleState.Finished)]
    public void StandaloneInventoryRechecksAll140SlotsAfterOperation(int remaining, DutyCycleState expected)
    {
        var loop = _plan.LoopOptions;
        SetInventoryTargets(loop, DutyLoopPhase.Before);
        loop.InventoryPhases = loop.TurnInPhases = loop.RestockPhases = DutyLoopPhase.Before;
        loop.BeforeOrder = [DutyMaintenanceStep.Company, DutyMaintenanceStep.Restock];
        var settings = loop.Settings(DutyLoopPhase.Before);
        settings.MinimumFreeSlots = 140;
        settings.TurnInUseSlotLimit = false;
        _ports.Snapshot = new(140, 500, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Before, 0));
        Tick();
        Tick();
        Assert.Equal(DutyLoopAction.Restock, Assert.Single(_ports.Actions));
        _ports.Snapshot = new(remaining, 500, 90000);
        AdvanceTo(expected);
        if (remaining < 140) Assert.Contains("139/140", _cycle.ErrorDetail);
        Assert.Equal(["inventory", "inventory"], _ports.Events);
        Assert.Equal(0, _ports.DutyCalls);
    }

    [Fact]
    public void StandalonePreparationDoesNotSelectDutyOrRecheckLevelAfterEquipment()
    {
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.LoopOptions.Settings(DutyLoopPhase.Before).FoodItemId = 49240;
        _unlocked = false;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Before, 0));
        Tick(level: 100);
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["equip", "consumable"], _ports.Events);
        Assert.Equal(0, _ports.DutyCalls);
    }

    [Fact]
    public void StandalonePausePreservesProgressAndRejectsReentry()
    {
        var loop = _plan.LoopOptions;
        loop.CommandPhases = DutyLoopPhase.After;
        loop.Settings(DutyLoopPhase.After).Commands = ["/plugin first", "/plugin second"];
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.After, 0));
        Tick();
        _cycle.Pause(_now);
        Tick(delta: 60);
        var other = new DutyCyclePlan();
        Assert.False(_cycle.StartMaintenanceOnly(other, DutyLoopPhase.Before, _now));
        _cycle.Start(other, _now);
        Assert.False(_cycle.StartInDutyAtNode(_candidate, 0, new DutyFlowContext { InDuty = true }, other).IsValid);
        Assert.Same(_plan, _cycle.Plan);
        Assert.True(_cycle.IsPaused);
        Assert.Equal(["/plugin first"], _ports.Commands);
        _cycle.Resume(new DutyFlowContext { NowSec = _now });
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["/plugin first", "/plugin second"], _ports.Commands);
        Assert.Equal(0, _ports.DutyCalls);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void StandaloneStopOrDutyEntryCancelsExternalTaskOnce(bool enter)
    {
        SetInventoryTargets(_plan.LoopOptions, DutyLoopPhase.Between);
        _plan.LoopOptions.RestockPhases = DutyLoopPhase.Between;
        Assert.True(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Between, 0));
        Tick();
        if (enter) Tick(inside: true);
        else _cycle.Stop();
        Tick(inside: true);
        Assert.Equal(enter ? DutyCycleState.Error : DutyCycleState.Stopped, _cycle.State);
        Assert.Equal(enter, _cycle.MaintenanceOnly);
        Assert.Equal(1, _ports.Cancels);
        Assert.Equal(0, _ports.DutyCalls);
        Assert.Null(_cycle.SelectedDocument);
        _cycle.Start(_plan, _now);
        Assert.False(_cycle.MaintenanceOnly);
        AdvanceTo(DutyCycleState.WaitingForMatch);
    }

    [Fact]
    public void StandaloneRejectsInvalidDisabledAndBusyStarts()
    {
        _plan.LoopOptions.EnabledPhases = DutyLoopPhase.After;
        Assert.False(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.None, 0));
        Assert.False(_cycle.StartMaintenanceOnly(_plan, All, 0));
        Assert.False(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.Before, 0));
        Assert.False(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.After, float.NaN));
        Assert.Equal(DutyCycleState.Stopped, _cycle.State);
        _cycle.Start(_plan, 0);
        Assert.False(_cycle.StartMaintenanceOnly(_plan, DutyLoopPhase.After, 0));
        Assert.False(_cycle.MaintenanceOnly);
        AdvanceTo(DutyCycleState.WaitingForMatch);
    }
}
