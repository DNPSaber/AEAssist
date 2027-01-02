using System.Text.Json;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    private sealed partial class Ports
    {
        internal Dictionary<uint, int> Counts { get; } = [];
        internal List<DutyLoopOptions> Submitted { get; } = [];
        internal List<int> Thresholds { get; } = [];
        internal List<string> Commands { get; } = [];
        internal Func<bool>? OnCommand { get; set; }
        internal bool? TravelBusy { get; set; }
        internal bool? MacroBusy { get; set; }
        internal bool? Rested { get; set; }
        internal bool? Collection { get; set; }
        internal DutyCollectionItem[]? CollectionItems { get; set; }
        internal int CollectionItemReads { get; private set; }
        public bool TryCollectionItems(uint conditionId, out DutyCollectionItem[] items)
        {
            CollectionItemReads++;
            items = CollectionItems ?? [];
            return conditionId == 6 && CollectionItems != null;
        }
        internal List<uint> CollectionChecks { get; } = [];
        internal DutyCollectionProvider? CollectionSource { get; private set; }
        internal Dictionary<int, bool> Spells { get; } = [];

        public bool TryReadRested(out bool rested) { rested = Rested == true; return Rested.HasValue; }
        public bool TryLifestreamBusy(out bool busy) { busy = TravelBusy == true; return TravelBusy.HasValue; }
        public bool TrySndBusy(out bool busy) { busy = MacroBusy == true; return MacroBusy.HasValue; }
        public bool TryBlueSpell(int number, out bool learned) => Spells.TryGetValue(number, out learned);
        public bool TryCollectionComplete(uint id, DutyCollectionProvider preference, out bool complete)
        {
            CollectionChecks.Add(id);
            CollectionSource = preference;
            complete = Collection == true;
            return Collection.HasValue;
        }

        public bool TryRunCommand(string command)
        {
            Commands.Add(command);
            return OnCommand?.Invoke() ?? true;
        }
    }

    [Fact]
    public void SharedSettingsMigrateOnceAndCopiesAreIndependent()
    {
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>(
            """{"TurnInBelowSlots":10,"TurnInPhases":1,"StopItemId":42,"StopItemQuantity":7,"ExchangeItemId":21072}""")!;
        var prep = new DutyPrepOptions { FoodItemId = 567, RepairMode = DutyRepairMode.SelfDarkMatter };
        loop.EnsurePhaseSettings(prep);
        var first = loop.Settings(DutyLoopPhase.Before);
        Assert.Equal(9, first.TurnInAtMostSlots);
        Assert.Equal(567u, first.FoodItemId);
        Assert.Equal(DutyRepairMode.SelfDarkMatter, first.RepairMode);
        Assert.Equal(21072u, first.ExchangeItemId);
        Assert.Equal(42u, Assert.Single(loop.StopItems).ItemId);
        Assert.Equal(0u, loop.StopItemId);
        loop.CommandPhases = loop.WaitPhases = DutyLoopPhase.Before;
        first.Commands = ["/plugin a"];
        first.WaitMs = 1700;
        first.TurnInProvider = DutyTurnInProvider.AutoRetainer;
        loop.StopBlueSpells = [1, 5];
        loop.EnsurePhaseSettings(new DutyPrepOptions());
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.Between);
        var second = loop.Settings(DutyLoopPhase.Between);
        Assert.Equal(DutyTurnInProvider.AutoRetainer, second.TurnInProvider);
        Assert.Equal(1700, second.WaitMs);
        Assert.Equal(567u, second.FoodItemId);
        Assert.Equal(DutyLoopPhase.Before | DutyLoopPhase.Between, loop.CommandPhases);
        Assert.Equal(loop.CommandPhases, loop.WaitPhases);
        second.Commands[0] = "/plugin b";
        var clone = loop.Clone();
        clone.StopItems[0].Quantity = 23;
        clone.StopBlueSpells[0] = 19;
        clone.Settings(DutyLoopPhase.Before).Commands[0] = "/plugin c";
        var roundTrip = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop))!;
        Assert.Equal(7, Assert.Single(roundTrip.StopItems).Quantity);
        Assert.Equal(1u, roundTrip.StopBlueSpells[0]);
        Assert.Equal("/plugin a", roundTrip.Settings(DutyLoopPhase.Before).Commands[0]);
        Assert.Equal("/plugin b", roundTrip.Settings(DutyLoopPhase.Between).Commands[0]);
        loop.StopItems.Clear();
        loop.Normalize();
        Assert.Empty(loop.StopItems);
    }

    [Fact]
    public void OldCompanyRulesNeverEnableBlacklistDeliveryOrExchangeOnLoad()
    {
        var loop = JsonSerializer.Deserialize<DutyLoopOptions>(
            """{"TurnInPhases":7,"ExchangePhases":7,"BeforeSettings":{"TurnInProvider":0},"AfterSettings":{"TurnInProvider":1}}""")!;
        Assert.Equal(DutyLoopPhase.Before, loop.TurnInPhases);
        Assert.Equal(DutyLoopPhase.None, loop.ExchangePhases);
        loop.TurnInPhases = loop.ExchangePhases = DutyLoopPhase.Between;
        loop.Settings(DutyLoopPhase.Between).TurnInBlacklist = [34815];
        var saved = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop))!;
        saved.Normalize();
        Assert.Equal(DutyLoopPhase.Between, saved.TurnInPhases);
        Assert.Equal(DutyLoopPhase.Between, saved.ExchangePhases);
        Assert.Equal(34815u, Assert.Single(saved.Settings(DutyLoopPhase.Between).TurnInBlacklist));
    }

    [Fact]
    public void BlacklistIsIndependentAcrossCopiesAndSubmission()
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = DutyLoopPhase.Before;
        var before = loop.Settings(DutyLoopPhase.Before);
        before.TurnInBlacklist = [34815, 12345];
        before.TurnInLimit = 11;
        before.TurnInMinLevel = 500;
        before.TurnInMaxLevel = 555;
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.Between);
        loop.Settings(DutyLoopPhase.Between).TurnInBlacklist.Clear();
        _ports.Snapshot = new(1, 0, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        before.TurnInBlacklist.Clear();
        var request = Assert.Single(_ports.Submitted).ResolvedPhaseSettings()!;
        Assert.Equal([34815u, 12345u], request.TurnInBlacklist);
        Assert.Equal(11, request.TurnInLimit);
        Assert.Equal(500, request.TurnInMinLevel);
        Assert.Equal(555, request.TurnInMaxLevel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(6)]
    public void CorruptDeliveryRulesDisableOnlyCrossSortDelivery(int invalid)
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = loop.ExchangePhases = All;
        var first = loop.Settings(DutyLoopPhase.Before);
        switch (invalid)
        {
            case 0: first.TurnInBlacklist = null!; break;
            case 1: first.TurnInBlacklist = [34815, 0]; break;
            case 2: first.TurnInBlacklist = [1000000]; break;
            case 3: first.TurnInBlacklist = [42, 42]; break;
            case 4: first.TurnInBlacklist = Enumerable.Range(1, 513).Select(i => (uint)i).ToList(); break;
            case 5: first.TurnInLimit = 141; break;
            case 6: first.TurnInMinLevel = first.TurnInMaxLevel + 1; break;
        }
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.Between);
        loop.Settings(DutyLoopPhase.Between).TurnInProvider = DutyTurnInProvider.AutoRetainer;
        loop.Normalize();
        Assert.False(first.ValidTurnInRules());
        Assert.Equal(DutyLoopPhase.Between | DutyLoopPhase.After, loop.TurnInPhases);
        Assert.Equal(All, loop.ExchangePhases);
    }

    [Fact]
    public void ProtectingGearWhileDeliveryIsActiveCancelsTheOldRequest()
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = DutyLoopPhase.Before;
        var before = loop.Settings(DutyLoopPhase.Before);
        _ports.Snapshot = new(1, 0, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        before.TurnInBlacklist.Add(34815);
        _cycle.UpdatePlan(_plan);
        AdvanceTo(DutyCycleState.Error);
        Assert.Equal(1, _ports.Cancels);
        Assert.Empty(Assert.Single(_ports.Submitted).ResolvedPhaseSettings()!.TurnInBlacklist);
    }

    [Fact]
    public void InvalidPhaseSettingsDisableOnlyAffectedOperations()
    {
        var loop = _plan.LoopOptions;
        loop.EnsurePhaseSettings(_plan.PrepOptions);
        loop.TurnInPhases = loop.ExchangePhases = loop.PotionPhases = All;
        loop.Settings(DutyLoopPhase.Before).TurnInProvider = (DutyTurnInProvider)5;
        loop.Settings(DutyLoopPhase.Between).MaxExchangeQuantity = 100;
        loop.Settings(DutyLoopPhase.Between).PotionItemId = 1;
        loop.Settings(DutyLoopPhase.After).WaitMs = -1;
        loop.StopBlueSpells = [0, 1, 1, 255, 256];
        loop.Normalize();
        Assert.Equal(DutyLoopPhase.Between | DutyLoopPhase.After, loop.TurnInPhases);
        Assert.Equal(DutyLoopPhase.Before | DutyLoopPhase.After, loop.ExchangePhases);
        Assert.Equal(DutyLoopPhase.Before, loop.PotionPhases);
        Assert.Equal(0, loop.Settings(DutyLoopPhase.After).WaitMs);
        Assert.Equal(new uint[] { 1, 255 }, loop.StopBlueSpells);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(10, 9, true)]
    [InlineData(10, 10, false)]
    [InlineData(140, 139, true)]
    [InlineData(140, 140, false)]
    public void LegacyStrictSlotConditionSurvivesMigration(int threshold, int free, bool expected)
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = DutyLoopPhase.Before;
        loop.TurnInBelowSlots = threshold;
        loop.EnsurePhaseSettings(_plan.PrepOptions);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _ports.Snapshot = new(free, 1000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        if (expected) Assert.Equal(threshold, Assert.Single(_ports.Submitted).TurnInBelowSlots);
        else Assert.Empty(_ports.Submitted);
    }

    [Theory]
    [InlineData(true, 0, 0, 1)]
    [InlineData(true, 0, 1, 0)]
    [InlineData(true, 8, 8, 9)]
    [InlineData(true, 8, 9, 0)]
    [InlineData(false, 8, 139, 140)]
    [InlineData(true, 140, 139, 140)]
    [InlineData(false, 8, 140, 0)]
    public void OptionalInclusiveSlotLimitMapsToStrictPort(bool limited, int limit, int free, int sent)
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = DutyLoopPhase.Before;
        var phase = loop.Settings(DutyLoopPhase.Before);
        phase.TurnInUseSlotLimit = limited;
        phase.TurnInAtMostSlots = limit;
        _ports.Result = DutyFlowPortResult.Succeeded;
        _ports.Snapshot = new(free, 1000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        if (sent > 0) Assert.Equal(sent, Assert.Single(_ports.Submitted).TurnInBelowSlots);
        else Assert.Empty(_ports.Submitted);
    }

    [Fact]
    public void EveryPhaseResolvesItsOwnPreparationAndCompanySettings()
    {
        _plan.TargetRunCount = 2;
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = DutyLoopPhase.Before | DutyLoopPhase.Between;
        loop.RepairPhases = loop.ExchangePhases = DutyLoopPhase.After;
        loop.PotionPhases = DutyLoopPhase.Between;
        var first = loop.Settings(DutyLoopPhase.Before);
        first.FoodItemId = 49240;
        first.TurnInAtMostSlots = 12;
        var between = loop.Settings(DutyLoopPhase.Between);
        between.TurnInProvider = DutyTurnInProvider.AutoRetainer;
        between.TurnInUseSlotLimit = false;
        between.PotionItemId = 7059;
        var last = loop.Settings(DutyLoopPhase.After);
        last.RepairMode = DutyRepairMode.SelfDarkMatter;
        last.RepairThresholdPercent = 38;
        last.ExchangeItemId = 21072;
        last.KeepSeals = 42000;
        last.MaxExchangeQuantity = 8;
        _ports.Snapshot = new(12, 80000, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal([49240u, 7059u], _ports.UsedItems);
        Assert.Contains(38, _ports.Thresholds);
        Assert.Contains("repair", _ports.Events);
        Assert.Equal([DutyLoopAction.TurnIn, DutyLoopAction.TurnIn, DutyLoopAction.Exchange], _ports.Actions);
        Assert.Equal(DutyTurnInProvider.CrossSort, _ports.Submitted[0].TurnInProvider);
        Assert.Equal(13, _ports.Submitted[0].TurnInBelowSlots);
        Assert.Equal(DutyTurnInProvider.AutoRetainer, _ports.Submitted[1].TurnInProvider);
        Assert.Equal(140, _ports.Submitted[1].TurnInBelowSlots);
        Assert.Equal(21072u, _ports.Submitted[2].ExchangeItemId);
        Assert.Equal(42000, _ports.Submitted[2].KeepSeals);
        Assert.Equal(8, _ports.Submitted[2].MaxExchangeQuantity);
    }

    [Theory]
    [InlineData(DutyLoopPhase.Before, DutyCycleState.Error)]
    [InlineData(DutyLoopPhase.Between, DutyCycleState.WaitingForMatch)]
    public void ReloadCannotSwitchAnActiveProvider(DutyLoopPhase change, DutyCycleState expected)
    {
        var loop = _plan.LoopOptions;
        loop.TurnInPhases = All;
        loop.EnsurePhaseSettings(_plan.PrepOptions);
        _ports.Snapshot = new(1, 0, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        loop.Settings(change).TurnInProvider = DutyTurnInProvider.AutoRetainer;
        _cycle.UpdatePlan(_plan);
        _ports.Result = DutyFlowPortResult.Succeeded;
        AdvanceTo(expected);
        Assert.Equal(DutyTurnInProvider.CrossSort, Assert.Single(_ports.Submitted).TurnInProvider);
        Assert.Equal(change == DutyLoopPhase.Before ? 1 : 0, _ports.Cancels);
    }
}
