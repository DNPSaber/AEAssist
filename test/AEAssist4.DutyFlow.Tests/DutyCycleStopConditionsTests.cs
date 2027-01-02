using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    [Fact]
    public void DisabledStopConditionsNeverReadOptionalServicesOrBlockQueuing()
    {
        var loop = _plan.LoopOptions;
        loop.StopEnabled = false;
        loop.StopLevel = 1;
        loop.StopItemLevel = 1;
        loop.StopFreeSlots = 139;
        loop.StopItems = [new() { ItemId = 88, Quantity = 1 }];
        loop.StopNoRestedXp = loop.StopCollectionComplete = true;
        loop.StopBlueSpells = [5];
        _ports.Readable = false;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["queue"], _ports.Events);
        Assert.Empty(_ports.CollectionChecks);
    }

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(1, 0, false)]
    [InlineData(139, 139, true)]
    [InlineData(140, 139, false)]
    [InlineData(0, -1, false)]
    public void FreeSlotGoalIsInclusiveAndEndsNormallyBeforeMaintenance(int free, int limit, bool end)
    {
        _plan.LoopOptions.StopFreeSlots = limit;
        _ports.Snapshot = new(free, 0, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(end ? DutyCycleState.Finished : DutyCycleState.WaitingForMatch);
        Assert.Equal(!end, _ports.Events.Contains("queue"));
        Assert.Empty(_ports.Actions);
    }

    [Theory]
    [InlineData(false, 0, DutyCycleState.Finished)]
    [InlineData(true, 0, DutyCycleState.WaitingForMatch)]
    [InlineData(true, 2, DutyCycleState.Finished)]
    [InlineData(true, -1, DutyCycleState.Error)]
    [InlineData(false, -1, DutyCycleState.Finished)]
    public void ItemGoalsUseAnyOrAllAndRespectUnknownCounts(bool all, int second, DutyCycleState expected)
    {
        var loop = _plan.LoopOptions;
        loop.StopItemsAll = all;
        loop.StopItems = [new() { ItemId = 60, Quantity = 2 }, new() { ItemId = 49240, Quantity = 1 }, new()];
        if (second >= 0) _ports.Counts[60] = second;
        _ports.Count = 1;
        _cycle.Start(_plan, 0);
        AdvanceTo(expected);
        Assert.Equal(expected == DutyCycleState.WaitingForMatch, _ports.Events.Contains("queue"));
    }

    [Theory]
    [InlineData(false, false, DutyCycleState.Finished)]
    [InlineData(true, false, DutyCycleState.WaitingForMatch)]
    [InlineData(true, true, DutyCycleState.Finished)]
    [InlineData(true, null, DutyCycleState.Error)]
    public void BlueSpellGoalsUseJournalNumbers(bool all, bool? last, DutyCycleState expected)
    {
        var loop = _plan.LoopOptions;
        loop.StopBlueSpells = [1, 255];
        loop.StopBlueSpellsAll = all;
        _ports.Spells[1] = true;
        if (last.HasValue) _ports.Spells[255] = last.Value;
        _cycle.Start(_plan, 0);
        AdvanceTo(expected);
    }

    [Theory]
    [InlineData(null, DutyCycleState.Error)]
    [InlineData(false, DutyCycleState.Finished)]
    [InlineData(true, DutyCycleState.WaitingForMatch)]
    public void RestedXpMustBeReadBeforeNoRestedStop(bool? rested, DutyCycleState expected)
    {
        _plan.LoopOptions.StopNoRestedXp = true;
        _ports.Rested = rested;
        _cycle.Start(_plan, 0);
        AdvanceTo(expected);
    }

    [Theory]
    [InlineData(true, true, DutyCycleState.Finished)]
    [InlineData(false, true, DutyCycleState.Finished)]
    [InlineData(false, null, DutyCycleState.Error)]
    public void CollectionUsesSelectedDutyBeforeAnyMaintenance(bool specific, bool? complete, DutyCycleState expected)
    {
        if (specific)
        {
            _plan.SelectionMode = DutySelectionMode.SpecificDuty;
            _plan.TargetConditionId = 6;
        }
        _plan.LoopOptions.StopCollectionComplete = true;
        SetInventoryTargets(_plan.LoopOptions, DutyLoopPhase.Before);
        _plan.LoopOptions.RestockPhases = All;
        _ports.Collection = complete;
        _cycle.Start(_plan, 0);
        AdvanceTo(expected);
        Assert.NotEmpty(_ports.CollectionChecks);
        Assert.All(_ports.CollectionChecks, id => Assert.Equal(6u, id));
        Assert.Equal(DutyCollectionProvider.GlamourLog, _ports.CollectionSource);
        Assert.Empty(_ports.Actions);
        Assert.Empty(_ports.Events);
    }

    [Theory]
    [InlineData(true, DutyCycleState.Finished)]
    [InlineData(false, DutyCycleState.WaitingForMatch)]
    public void CrossSortWaitsForCollectionBeforeQueue(bool complete, DutyCycleState expected)
    {
        _plan.LoopOptions.StopCollectionComplete = true;
        _plan.LoopOptions.CollectionProvider = DutyCollectionProvider.CrossSort;
        _cycle.Start(_plan, 0);
        Tick();
        Tick();
        Assert.Equal(DutyCollectionProvider.CrossSort, _ports.CollectionSource);
        Assert.Empty(_ports.Events);
        Assert.Equal(DutyCycleState.SelectingDuty, _cycle.State);
        _ports.Collection = complete;
        AdvanceTo(expected);
        Assert.All(_ports.CollectionChecks, id => Assert.Equal(6u, id));
        Assert.Equal(!complete, _ports.Events.Contains("queue"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OnlyTheSelectedSetMustBeCompleteBeforeSkippingTheNextRun(bool group)
    {
        _plan.TargetRunCount = 2;
        var loop = _plan.LoopOptions;
        loop.StopCollectionComplete = true;
        loop.CollectionProvider = DutyCollectionProvider.CrossSort;
        loop.CollectionGoal = group
            ? new() { ConditionId = 6, GroupId = 3 }
            : new() { ConditionId = 6, ItemIds = [8, 9] };
        loop.CommandPhases = DutyLoopPhase.After | DutyLoopPhase.Between;
        loop.Settings(DutyLoopPhase.Between).Commands = ["/plugin between"];
        loop.Settings(DutyLoopPhase.After).Commands = ["/plugin after"];
        _ports.Collection = true;
        DutyCollectionItem[] inventory = [
            new(8, "Ring", 3, "Healing", true), new(9, "Helm", 3, "Healing", false),
            new(10, "Coat", 4, "Fending", false)
        ];
        _ports.CollectionItems = inventory;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        _ports.CollectionItems = null;
        Tick(loading: true);
        Tick();
        Tick();
        Assert.Empty(_ports.Commands);
        inventory[1] = inventory[1] with { Collected = true };
        _ports.CollectionItems = inventory;
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["/plugin after"], _ports.Commands);
        Assert.Empty(_ports.CollectionChecks);
        Assert.Equal(1, _cycle.CompletedRuns);
    }

    [Theory]
    [InlineData(6u, 0u)]
    [InlineData(6u, 0u, 8u, 99u)]
    [InlineData(6u, 3u, 8u)]
    [InlineData(6u, 99u)]
    [InlineData(7u, 3u)]
    public void InvalidOrMismatchedSelectionCannotFallBackToWholeDuty(uint duty, uint group, params uint[] ids)
    {
        _plan.LoopOptions.StopCollectionComplete = true;
        _plan.LoopOptions.CollectionGoal = new() { ConditionId = duty, GroupId = group, ItemIds = ids };
        _ports.Collection = true;
        _ports.CollectionItems = [new(8, "Ring", 3, "Healing", true)];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Empty(_ports.CollectionChecks);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void WaitingForQueueRetryThrottlesDetailsButRechecksAtSubmission()
    {
        _plan.QueueRetryIntervalSec = 1;
        _plan.LoopOptions.StopCollectionComplete = true;
        _plan.LoopOptions.CollectionGoal = new() { ConditionId = 6, ItemIds = [8] };
        _ports.CollectionItems = [new(8, "Ring", 3, "Healing", false)];
        _ports.QueuePending = true;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Queueing);
        Tick();
        var before = _ports.CollectionItemReads;
        for (var i = 0; i < 96; i++) Tick(delta: 1f / 128);
        Assert.InRange(_ports.CollectionItemReads - before, 0, 1);
        _ports.CollectionItems[0] = _ports.CollectionItems[0] with { Collected = true };
        Tick(delta: 0.25f);
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.Equal(1, _ports.Events.Count(e => e == "queue"));
    }

    [Fact]
    public void UnknownStopDataThrottlesDetailsWithoutAllowingQueue()
    {
        _plan.SelectionMode = DutySelectionMode.SpecificDuty;
        _plan.TargetConditionId = 6;
        _plan.LoopOptions.StopCollectionComplete = true;
        _plan.LoopOptions.CollectionGoal = new() { ConditionId = 6, ItemIds = [8] };
        _plan.LoopOptions.StopNoRestedXp = true;
        _ports.CollectionItems = [new(8, "Ring", 3, "Healing", false)];
        _cycle.Start(_plan, 0);
        for (var i = 0; i < 64; i++) Tick(delta: 1f / 128);
        Assert.Equal(1, _ports.CollectionItemReads);
        Assert.Empty(_ports.Events);
        _ports.Rested = true;
        AdvanceTo(DutyCycleState.WaitingForMatch);
    }

    [Fact]
    public void EmptyEquipmentSelectionFailsWithoutQueryingTheCatalog()
    {
        _plan.LoopOptions.StopCollectionComplete = true;
        _plan.LoopOptions.CollectionGoal = new() { ConditionId = 6 };
        _cycle.Start(_plan, 0);
        Tick();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Contains("collection goal", _cycle.ErrorDetail);
        Assert.Equal(0, _ports.CollectionItemReads);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void CrossSortWaitsForNewDropsBeforeBetweenRunActions()
    {
        _plan.TargetRunCount = 2;
        var loop = _plan.LoopOptions;
        loop.StopCollectionComplete = true;
        loop.CollectionProvider = DutyCollectionProvider.CrossSort;
        loop.CommandPhases = DutyLoopPhase.After | DutyLoopPhase.Between;
        loop.Settings(DutyLoopPhase.Between).Commands = ["/plugin between"];
        loop.Settings(DutyLoopPhase.After).Commands = ["/plugin after"];
        _ports.Collection = false;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        _ports.Collection = null;
        _ports.CollectionChecks.Clear();
        Tick(loading: true);
        Tick();
        Tick();
        Assert.NotEmpty(_ports.CollectionChecks);
        Assert.Equal(DutyCollectionProvider.CrossSort, _ports.CollectionSource);
        Assert.Empty(_ports.Commands);
        _ports.Collection = true;
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["/plugin after"], _ports.Commands);
        Assert.Equal(1, _cycle.CompletedRuns);
    }

    [Fact]
    public void LoadingCannotBypassFinalGoalCheckBeforeQueue()
    {
        _plan.LoopOptions.StopItems = [new() { ItemId = 49240, Quantity = 1 }];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Queueing);
        _ports.Count = 1;
        Tick(loading: true);
        Assert.Equal(DutyCycleState.Queueing, _cycle.State);
        Tick();
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Fact]
    public void FirstStableFrameAfterExitChecksStopBeforeLongCooldown()
    {
        _plan.TargetRunCount = 2;
        _plan.CooldownBetweenRunsSec = 600;
        var loop = _plan.LoopOptions;
        loop.StopFreeSlots = 0;
        loop.CommandPhases = DutyLoopPhase.After | DutyLoopPhase.Between;
        loop.Settings(DutyLoopPhase.Between).Commands = ["/plugin between"];
        loop.Settings(DutyLoopPhase.After).Commands = ["/plugin after"];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        _ports.Snapshot = new(0, 0, 90000);
        Tick(loading: true);
        Assert.Empty(_ports.Commands);
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["/plugin after"], _ports.Commands);
        Assert.Equal(1, _cycle.CompletedRuns);
    }
}
