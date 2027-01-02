using System.Text.Json;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>用合成快照驱动真实排队与进退本状态机，验证循环时机和不可重复提交的动作。</summary>
public sealed partial class DutyCycleLoopTests
{
    private const DutyLoopPhase All = DutyLoopPhase.Before | DutyLoopPhase.Between | DutyLoopPhase.After;
    private readonly Ports _ports = new();
    private readonly DutyCyclePlan _plan = new()
    {
        LevelBandRules = [new DutyLevelBandRule { TerritoryId = 1040, MinLevel = 28, MaxLevel = 40 }],
        PrepOptions = new DutyPrepOptions { RepairMode = DutyRepairMode.Disabled }
    };
    private readonly DutyCycleOrchestrator _cycle;
    private float _now;
    private int _itemLevel;
    private int _requiredLevel;
    private readonly DutyFlowDocument _candidate;
    private bool _unlocked = true;

    public DutyCycleLoopTests()
    {
        var catalog = new DutyFlowCatalog();
        var document = new DutyFlowDocument
        {
            TerritoryId = 1040, ContentFinderConditionId = 6, DutyKey = "loop", MinLevel = 28, PartySize = 4,
            Nodes = [new DutyFlowNode { Id = "p", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10, 1, 0) }]
        };
        _candidate = document;
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.flow.json");
        try
        {
            File.WriteAllText(path, JsonSerializer.Serialize(document, DutyFlowJsonContext.Default.DutyFlowDocument));
            Assert.True(catalog.TryUpsertFile(path, false, out _, out var error), error?.Message);
        }
        finally
        {
            File.Delete(path);
        }
        _cycle = new DutyCycleOrchestrator(catalog, _ports, new PrepAndRecoveryPlanner(_ports), new DutyFlowEngine(_ports), _ports);
    }

    [Fact]
    public void BetweenFoodDoesNotRunBeforeOrAfter()
    {
        _plan.TargetRunCount = 2;
        _plan.PrepOptions.FoodItemId = 49240;
        _plan.LoopOptions.FoodPhases = DutyLoopPhase.Between | DutyLoopPhase.After;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["queue"], _ports.Events);
        CompleteRun();
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["queue", "consumable", "queue"], _ports.Events);
        var used = _ports.Events.Count;
        CompleteRun();
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(used, _ports.Events.Count);
    }

    [Theory]
    [InlineData(55, false, DutyCycleState.WaitingForMatch)]
    [InlineData(49, false, DutyCycleState.Error)]
    [InlineData(55, true, DutyCycleState.WaitingForMatch)]
    [InlineData(49, true, DutyCycleState.Error)]
    [InlineData(0, true, DutyCycleState.Error)]
    public void AutomaticSelectionRechecksRealItemLevelAfterEquipping(int newLevel, bool withRule, DutyCycleState expected)
    {
        if (!withRule) _plan.LevelBandRules.Clear();
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.PrepOptions.RepairMode = DutyRepairMode.SelfDarkMatter;
        _plan.PrepOptions.FoodItemId = 49240;
        _itemLevel = 40;
        _requiredLevel = 50;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Preparing);
        Tick();
        _itemLevel = newLevel;
        AdvanceTo(expected);
        Assert.Equal(1, _ports.Events.Count(x => x == "equip"));
        Assert.Equal(expected == DutyCycleState.WaitingForMatch, _ports.Events.Contains("queue"));
        if (expected == DutyCycleState.Error) Assert.Equal(["equip"], _ports.Events);
    }

    [Theory]
    [InlineData(true, 55, DutyCycleState.WaitingForMatch)]
    [InlineData(true, 45, DutyCycleState.Error)]
    [InlineData(false, 55, DutyCycleState.Error)]
    public void GearPreviewKeepsCandidateSourceAndUnlockChecks(bool unlocked, int after, DutyCycleState expected)
    {
        _plan.SelectionMode = DutySelectionMode.AutoLevelCandidates;
        _plan.AutoLevelCandidates = [new("custom", 1040, 6, "loop")];
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _unlocked = unlocked;
        _itemLevel = 40;
        _requiredLevel = 50;
        _cycle.Start(_plan, 0);
        Tick();
        if (unlocked)
        {
            Assert.Equal(DutyCycleState.Preparing, _cycle.State);
            Tick();
            _itemLevel = after;
        }
        AdvanceTo(expected);
        Assert.Equal(unlocked, _ports.Events.Contains("equip"));
        if (expected == DutyCycleState.WaitingForMatch) Assert.Equal("custom", _cycle.SelectedSourceId);
    }

    [Fact]
    public void UnconfirmedGearStopsBeforeRepairAndQueue()
    {
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.PrepOptions.RepairMode = DutyRepairMode.SelfDarkMatter;
        _ports.HasUnconfirmedGearChange = true;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.DoesNotContain("repair", _ports.Events);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Fact]
    public void RunsEachPhaseOnceAndDoesNotMutateOriginalPrep()
    {
        _plan.TargetRunCount = 2;
        _plan.CooldownBetweenRunsSec = 3f;
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.PrepOptions.RepairMode = DutyRepairMode.SelfDarkMatter;
        _plan.LoopOptions.EquipPhases = DutyLoopPhase.Before | DutyLoopPhase.After;
        _plan.LoopOptions.RepairPhases = DutyLoopPhase.Between | DutyLoopPhase.After;
        _plan.LoopOptions.InventoryPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["equip", "inventory", "queue"], _ports.Events);
        CompleteRun();
        Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        Tick(loading: true, delta: 60);
        Tick();
        Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["equip", "inventory", "queue", "repair", "inventory", "queue"], _ports.Events);
        CompleteRun();
        Tick(loading: true);
        Assert.Equal(DutyLoopPhase.After, _cycle.LoopPhase);
        AdvanceTo(DutyCycleState.Finished);
        Tick();
        // 即便旧配置保存了 After，末轮仍执行修理与背包检查，但不再换装。
        Assert.Equal(["equip", "inventory", "queue", "repair", "inventory", "queue", "repair", "inventory"], _ports.Events);
        Assert.Equal(2, _cycle.CompletedRuns);
        Assert.True(_plan.PrepOptions.AutoEquipRecommendedGear);
        Assert.Equal(DutyRepairMode.SelfDarkMatter, _plan.PrepOptions.RepairMode);
    }

    [Theory]
    [InlineData("{}", true, 0)]
    [InlineData("{\"BetweenDelaySec\":3}", true, 3)]
    [InlineData("{\"BetweenDelaySec\":12}", true, 12)]
    [InlineData("{\"BetweenDelaySec\":12}", false, 12)]
    public void ExtraDelayStartsAfterLoadingOnlyWhenBetweenPhaseIsEnabled(string json, bool enabled, int saved)
    {
        _plan.TargetRunCount = 2;
        var options = JsonSerializer.Deserialize<DutyLoopOptions>(json)!;
        options.Normalize();
        if (!enabled) options.EnabledPhases &= ~DutyLoopPhase.Between;
        _plan.LoopOptions = options;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Tick(loading: true, delta: 60);
        Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        var delay = enabled ? saved : 0;
        if (delay > 0)
        {
            Tick(delta: delay - 0.5f);
            Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        }
        Tick(delta: delay > 0 ? 0.5f : 0f);
        Assert.Equal(DutyCycleState.SelectingDuty, _cycle.State);
        Assert.Equal(saved, options.BetweenDelaySec);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.Equal(2, _cycle.CompletedRuns);
    }

    [Fact]
    public void MissedLoadingFramesDoNotConsumeExtraDelay()
    {
        _plan.TargetRunCount = 2;
        _plan.LoopOptions.BetweenDelaySec = 3;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Tick(delta: 60, sawLoading: true);
        Tick(delta: 2);
        Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        Tick();
        Assert.Equal(DutyCycleState.SelectingDuty, _cycle.State);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FinalStepClockStartsOnLandingAndDoesNotRestartAfterSubmission(bool wait)
    {
        var loop = _plan.LoopOptions;
        var last = loop.Settings(DutyLoopPhase.After);
        last.WaitMs = 3000;
        last.TimeoutSec = 5;
        if (wait) loop.WaitPhases = DutyLoopPhase.After;
        else loop.MateriaPhases = DutyLoopPhase.After;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Tick(loading: true, delta: 8);
        Tick(sawLoading: true, delta: 8);
        Assert.Equal(DutyCycleState.LoopMaintenance, _cycle.State);
        if (wait)
        {
            Tick(delta: 3);
            Assert.Equal(DutyCycleState.Finished, _cycle.State);
            return;
        }
        Assert.Equal(DutyLoopAction.ExtractMateria, Assert.Single(_ports.Actions));
        Tick(loading: true, delta: 8);
        Tick(sawLoading: true);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Single(_ports.Actions);
    }

    [Fact]
    public void DisablingBetweenDuringPauseDropsDelayAndStillChecksFinalGoals()
    {
        _plan.TargetRunCount = 2;
        _plan.CooldownBetweenRunsSec = 90;
        _plan.LoopOptions.StopItemId = 49240;
        _plan.LoopOptions.StopItemQuantity = 1;
        _plan.LoopOptions.InventoryPhases = DutyLoopPhase.After;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Tick();
        Assert.Equal(DutyCycleState.CooldownBetweenRuns, _cycle.State);
        _cycle.Pause(_now);
        _plan.LoopOptions.EnabledPhases &= ~DutyLoopPhase.Between;
        _cycle.UpdatePlan(_plan);
        _cycle.Resume(new DutyFlowContext { NowSec = _now });
        Tick();
        Assert.Equal(DutyCycleState.SelectingDuty, _cycle.State);
        _ports.Count = 1;
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["queue", "inventory"], _ports.Events);
        Assert.Equal(1, _cycle.CompletedRuns);
    }

    [Fact]
    public void AttachingInsideSkipsBeforeAndCompletesAfterEvenAtLevelCap()
    {
        _plan.LoopOptions.InventoryPhases = All;
        _cycle.Start(_plan, 0);
        Tick(inside: true);
        Assert.Empty(_ports.Events);
        Tick(inside: true, over: true);
        Tick(level: 100, loading: true);
        Tick(level: 100, loading: true);
        Assert.Empty(_ports.Events);
        Tick(level: 100);
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.Equal(["inventory"], _ports.Events);
    }

    [Fact]
    public void LevelCapBecomesVisibleAfterLoadingAndStillRunsFinalMaintenance()
    {
        _plan.TargetRunCount = 0;
        _plan.LoopOptions.InventoryPhases = DutyLoopPhase.After;
        _cycle.Start(_plan, 0);
        Tick(inside: true);
        Tick(inside: true, over: true);
        Tick(loading: true, level: 0);
        Tick(level: 100);
        Tick(level: 100);
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.Equal(["inventory"], _ports.Events);
    }

    [Fact]
    public void LeavingEarlyDoesNotTriggerMaintenance()
    {
        _plan.LoopOptions.TurnInPhases = All;
        _ports.Snapshot = new(1, 0, 90000);
        _cycle.Start(_plan, 0);
        Tick(inside: true);
        Tick();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Empty(_ports.Events);
        Assert.Equal(0, _cycle.CompletedRuns);
    }

    [Fact]
    public void AbortedRunDoesNotCountOrRepeatInitialMaintenance()
    {
        _plan.PrepOptions.FoodItemId = 49240;
        _plan.LoopOptions.FoodPhases = DutyLoopPhase.Between;
        _plan.LoopOptions.InventoryPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Tick(inside: true);
        Tick(inside: true);
        Tick(inside: true, delta: 181);
        Assert.Equal(DutyCycleState.LeavingDuty, _cycle.State);
        Tick();
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(0, _cycle.CompletedRuns);
        Assert.Equal(["inventory", "queue", "queue"], _ports.Events);
    }

    [Fact]
    public void FailedExchangeIsNotRetriedOrTreatedAsCompleted()
    {
        SetActions();
        _ports.Snapshot = new(20, 80000, 90000);
        _ports.Result = DutyFlowPortResult.Failed("unconfirmed purchase");
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Tick(delta: 300);
        Assert.Contains("unconfirmed purchase", _cycle.ErrorDetail);
        Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void FullSealsSkipTurnInWithoutRetryingAnIneffectiveExchange(bool exchange)
    {
        _plan.LoopOptions.TurnInPhases = DutyLoopPhase.Before;
        if (exchange)
        {
            _plan.LoopOptions.ExchangePhases = DutyLoopPhase.Before;
            _plan.LoopOptions.ExchangeItemId = 21072;
        }
        _ports.Snapshot = new(1, 90000, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        if (exchange) Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
        else Assert.Empty(_ports.Actions);
        Assert.Single(_ports.Events, e => e == "queue");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void BetweenRunsWaitsForCapacitySkipToCloseThenQueuesWithoutAnotherPurchase(bool exchange)
    {
        _plan.TargetRunCount = 2;
        _plan.LoopOptions.TurnInPhases = DutyLoopPhase.Between;
        _plan.LoopOptions.TurnInBelowSlots = 51;
        if (exchange)
        {
            _plan.LoopOptions.ExchangePhases = DutyLoopPhase.Between;
            _plan.LoopOptions.ExchangeItemId = 21072;
        }
        _ports.Snapshot = new(38, 89869, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        if (exchange)
        {
            Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
            _ports.Snapshot = new(38, 89669, 90000);
            _ports.Result = DutyFlowPortResult.Succeeded;
            Tick();
            Tick();
        }
        _ports.Result = DutyFlowPortResult.Waiting();
        Tick();
        Assert.Equal(DutyCycleState.LoopMaintenance, _cycle.State);
        Assert.Single(_ports.Events, e => e == "queue");
        _ports.Result = DutyFlowPortResult.Succeeded;
        AdvanceTo(DutyCycleState.WaitingForMatch);
        if (exchange) Assert.Equal([DutyLoopAction.Exchange, DutyLoopAction.TurnIn], _ports.Actions);
        else Assert.Equal([DutyLoopAction.TurnIn], _ports.Actions);
        Assert.Equal(2, _ports.Events.Count(e => e == "queue"));
    }

    [Fact]
    public void SkippingTurnInAtSealCapStillEnforcesIndependentSpaceCheck()
    {
        _plan.LoopOptions.TurnInPhases = _plan.LoopOptions.InventoryPhases = DutyLoopPhase.Before;
        _ports.Snapshot = new(1, 90000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Contains("1/10", _cycle.ErrorDetail);
        Assert.Empty(_ports.Actions);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Fact]
    public void DefaultSettingsDoNotSubmitOrInspectInventoryEvenWhenFull()
    {
        _ports.Snapshot = new(0, 90000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        Assert.Equal(DutyCycleState.Finished, _cycle.State);
        Assert.Equal(["queue"], _ports.Events);
        Assert.Empty(_ports.Actions);
    }

    [Fact]
    public void ConfirmsPreExchangeThenTurnInThenPostExchangeAndRechecksSpace()
    {
        SetActions();
        _ports.Snapshot = new(3, 90000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Tick();
        Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
        _ports.Snapshot = new(2, 50000, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        Tick();
        Tick();
        Assert.Equal([DutyLoopAction.Exchange, DutyLoopAction.TurnIn], _ports.Actions);
        _ports.Snapshot = new(10, 70000, 90000);
        Tick();
        Tick();
        Assert.Equal([DutyLoopAction.Exchange, DutyLoopAction.TurnIn, DutyLoopAction.Exchange], _ports.Actions);
        _ports.Snapshot = new(9, 50000, 90000);
        AdvanceTo(DutyCycleState.Error);
        Assert.Contains("9/10", _cycle.ErrorDetail);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Fact]
    public void TurnInWithoutNewSealsDoesNotBuyTwice()
    {
        SetActions();
        _ports.Snapshot = new(1, 90000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        _ports.Snapshot = new(1, 80000, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        Tick();
        Tick();
        _ports.Snapshot = new(12, 80000, 90000);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal([DutyLoopAction.Exchange, DutyLoopAction.TurnIn], _ports.Actions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ReloadNeverResubmitsPendingExchangeAndHonorsRevocation(bool revoke)
    {
        SetActions();
        _ports.Snapshot = new(20, 75000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        _plan.LoopOptions = _plan.LoopOptions.Clone();
        if (revoke)
            _plan.LoopOptions.ExchangePhases = DutyLoopPhase.None;
        _cycle.UpdatePlan(_plan);
        _ports.Result = DutyFlowPortResult.Succeeded;
        AdvanceTo(revoke ? DutyCycleState.Error : DutyCycleState.WaitingForMatch);
        Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
        Assert.Equal(revoke ? 1 : 0, _ports.Cancels);
    }

    [Theory]
    [InlineData(0, 70000, 50000)]
    [InlineData(100, 70000, 50000)]
    [InlineData(1, -1, 50000)]
    [InlineData(1, 70000, -1)]
    public void InvalidPersistedOptionsNeverAuthorizePurchasesOrSubstituteProvider(int quantity, int above, int keep)
    {
        SetActions();
        _plan.LoopOptions.MaxExchangeQuantity = quantity;
        _plan.LoopOptions.ExchangeAbove = above;
        _plan.LoopOptions.KeepSeals = keep;
        _plan.LoopOptions.TurnInProvider = (DutyTurnInProvider)42;
        _plan.LoopOptions.Normalize();
        _ports.Snapshot = new(2, 80000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Contains("2/10", _cycle.ErrorDetail);
        Assert.Empty(_ports.Actions);
    }

    [Fact]
    public void FullBagCanBuyVentureBeforeDeliveryWhenAlmostSealCapped()
    {
        SetActions();
        _plan.LoopOptions.ExchangeItemId = 21072;
        _ports.Snapshot = new(0, 89999, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Assert.Equal([DutyLoopAction.Exchange], _ports.Actions);
    }

    [Fact]
    public void FullBagTurnsInBeforeExchangingAndCanRecover()
    {
        SetActions();
        _ports.Snapshot = new(0, 80000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Assert.Equal([DutyLoopAction.TurnIn], _ports.Actions);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _ports.Snapshot = new(12, 89000, 90000);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal([DutyLoopAction.TurnIn, DutyLoopAction.Exchange], _ports.Actions);
    }

    [Theory]
    [InlineData(70000, 50000, 1)]
    [InlineData(69999, 50000, 0)]
    [InlineData(70000, 70000, 0)]
    public void EnforcesThresholdAndReserveAndDoesNotRepeatExchange(int seals, int keep, int expected)
    {
        SetActions();
        _plan.LoopOptions.KeepSeals = keep;
        _ports.Snapshot = new(10, seals, 90000);
        _ports.Result = DutyFlowPortResult.Succeeded;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(expected, _ports.Actions.Count);
        Assert.DoesNotContain(DutyLoopAction.TurnIn, _ports.Actions);
    }

    [Fact]
    public void MissingExchangeItemNeverSpendsSeals()
    {
        SetActions();
        _plan.LoopOptions.ExchangeItemId = 0;
        _ports.Snapshot = new(10, 85000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Empty(_ports.Actions);
    }

    [Fact]
    public void PausingFreezesTimeoutAndLoadingSuspendsPollingUntilTimeoutCancelsOnce()
    {
        SetActions();
        _plan.LoopOptions.TimeoutSec = 10;
        _ports.Snapshot = new(1, 1000, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Assert.NotEmpty(_cycle.LoopStatus);
        _cycle.Pause(_now);
        Tick(delta: 30);
        _cycle.Resume(new DutyFlowContext { NowSec = _now });
        Tick(loading: true);
        Assert.Equal(0, _ports.Polls);
        Tick();
        Assert.Equal(1, _ports.Polls);
        Tick(delta: 10);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Contains("timed out", _cycle.ErrorDetail);
        _cycle.Stop();
        Assert.Equal(1, _ports.Cancels);
        Assert.Single(_ports.Actions);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void PendingActionIsCancelledOnStopOrDutyEntry(bool stop)
    {
        SetActions();
        _ports.Snapshot = new(1, 0, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        if (stop)
            _cycle.Stop();
        else
            Tick(inside: true);
        Assert.Equal(stop ? DutyCycleState.Stopped : DutyCycleState.RunningDuty, _cycle.State);
        Assert.Equal(1, _ports.Cancels);
        Assert.Equal(DutyLoopPhase.None, _cycle.LoopPhase);
        Assert.Empty(_cycle.LoopStatus);
    }

    [Fact]
    public void UnavailableInventoryNeverQueuesAndTimesOut()
    {
        _plan.LoopOptions.InventoryPhases = DutyLoopPhase.Before;
        _ports.Readable = false;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Tick(delta: 180);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.DoesNotContain("queue", _ports.Events);
        Assert.Empty(_ports.Actions);
    }

    private void SetActions()
    {
        _plan.LoopOptions.InventoryPhases = All;
        _plan.LoopOptions.TurnInPhases = All;
        _plan.LoopOptions.ExchangePhases = All;
        _plan.LoopOptions.ExchangeItemId = 1;
    }

    [Fact]
    public void OrderedTasksPollOnceAndInventoryRemainsLast()
    {
        var options = _plan.LoopOptions;
        SetInventoryTargets(options, DutyLoopPhase.Before);
        options.MateriaPhases = options.DesynthPhases = options.RestockPhases = All;
        options.BeforeOrder = [DutyMaintenanceStep.Restock, DutyMaintenanceStep.ExtractMateria,
            DutyMaintenanceStep.Restock, (DutyMaintenanceStep)255];
        options.InventoryPhases = All;
        _ports.Result = DutyFlowPortResult.Succeeded;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal([DutyLoopAction.Restock, DutyLoopAction.ExtractMateria, DutyLoopAction.Desynthesize], _ports.Actions);
        Assert.Equal(3, _ports.Polls);
        Assert.Equal(["inventory", "queue"], _ports.Events);
    }

    [Fact]
    public void OldCofferSettingsDoNotDispatchOrChangeRemainingActionIds()
    {
        var options = JsonSerializer.Deserialize<DutyLoopOptions>(
            """{"CofferPhases":7,"BeforeOrder":[4,2,3,1],"BetweenOrder":[2,5,8],"AfterOrder":[2,7,6]}""")!;
        options.Normalize();
        Assert.Equal([DutyMaintenanceStep.Restock, DutyMaintenanceStep.Desynthesize, DutyMaintenanceStep.ExtractMateria],
            options.BeforeOrder.Take(3));
        Assert.Equal([DutyMaintenanceStep.Supplies, DutyMaintenanceStep.Commands], options.BetweenOrder.Take(2));
        Assert.Equal([DutyMaintenanceStep.Wait, DutyMaintenanceStep.Company], options.AfterOrder.Take(2));
        foreach (var order in new[] { options.BeforeOrder, options.BetweenOrder, options.AfterOrder })
            Assert.DoesNotContain((DutyMaintenanceStep)2, order);
        Assert.DoesNotContain("CofferPhases", JsonSerializer.Serialize(options));
        Assert.Equal(4, (int)DutyLoopAction.Desynthesize);
        Assert.Equal(5, (int)DutyLoopAction.Restock);
        _plan.LoopOptions = options;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Empty(_ports.Actions);
    }

    [Fact]
    public void DisabledPhaseDoesNotTouchEquipmentInventoryOrOptionalPlugins()
    {
        var options = _plan.LoopOptions;
        SetInventoryTargets(options, DutyLoopPhase.Before);
        options.MateriaPhases = options.RestockPhases = options.InventoryPhases = All;
        options.TurnInPhases = options.ExchangePhases = options.PotionPhases = All;
        options.EnabledPhases = DutyLoopPhase.Between;
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Empty(_ports.Actions);
        Assert.Equal(["queue"], _ports.Events);
    }

    [Theory]
    [InlineData(DutyMaintenanceStep.Desynthesize)]
    [InlineData(DutyMaintenanceStep.Restock)]
    public void RevokingAfterSelectionButBeforeSubmissionSkipsRequest(DutyMaintenanceStep step)
    {
        var options = _plan.LoopOptions;
        SetInventoryTargets(options, DutyLoopPhase.Before);
        if (step == DutyMaintenanceStep.Desynthesize) options.DesynthPhases = All;
        else options.RestockPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        options.DesynthPhases = options.RestockPhases = 0;
        _cycle.UpdatePlan(_plan);
        Tick();
        Assert.Empty(_ports.Actions);
        AdvanceTo(DutyCycleState.WaitingForMatch);
    }

    [Theory]
    [InlineData(true, DutyCycleState.Error)]
    [InlineData(false, DutyCycleState.WaitingForMatch)]
    public void PausedSlotCheckUsesLatestThresholdAndSwitch(bool enabled, DutyCycleState expected)
    {
        _plan.LoopOptions.InventoryPhases = All;
        _plan.LoopOptions.MinimumFreeSlots = 1;
        _ports.Snapshot = new(3, 0, 90000);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        _cycle.Pause(_now);
        _plan.LoopOptions.MinimumFreeSlots = 10;
        _plan.LoopOptions.InventoryPhases = enabled ? All : 0;
        _cycle.UpdatePlan(_plan);
        _cycle.Resume(new DutyFlowContext { NowSec = _now });
        AdvanceTo(expected);
        Assert.Equal(enabled, _ports.Events.Contains("inventory"));
    }

    [Fact]
    public void PausingAnExternalJobCancelsImmediatelyWithoutResubmitting()
    {
        _ports.CancelOnPause = true;
        SetInventoryTargets(_plan.LoopOptions, DutyLoopPhase.Before);
        _plan.LoopOptions.RestockPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        _cycle.Pause(_now);
        Assert.Equal(1, _ports.Cancels);
        _cycle.Resume(new DutyFlowContext { NowSec = _now + 10 });
        Tick(delta: 10);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Single(_ports.Actions);
        Assert.Equal(0, _ports.Polls);
    }

    [Fact]
    public void RevokingRunningTaskCancelsOnce()
    {
        _plan.LoopOptions.MateriaPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        _plan.LoopOptions.MateriaPhases = 0;
        _cycle.UpdatePlan(_plan);
        Tick();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal(1, _ports.Cancels);
        Assert.Single(_ports.Actions);
    }

    [Fact]
    public void MissingOptionalProviderDoesNotRetryOrQueue()
    {
        SetInventoryTargets(_plan.LoopOptions, DutyLoopPhase.Before);
        _plan.LoopOptions.RestockPhases = All;
        _ports.Result = DutyFlowPortResult.Failed("CrossSort not loaded");
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Single(_ports.Actions);
        Assert.Empty(_ports.Events);
    }

    [Theory]
    [InlineData(30, 0, 0)]
    [InlineData(0, 280, 0)]
    [InlineData(0, 0, 5)]
    public void AnyReachedGoalSkipsBeforeAndQueue(int level, int itemLevel, int quantity)
    {
        _itemLevel = 280;
        _ports.Count = 5;
        var options = _plan.LoopOptions;
        options.StopLevel = level;
        options.StopItemLevel = itemLevel;
        options.StopItemId = 49240;
        options.StopItemQuantity = quantity;
        options.InventoryPhases = All;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Finished);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void ItemGoalAfterDutyOnlyRunsFinalMaintenance()
    {
        SetInventoryTargets(_plan.LoopOptions, DutyLoopPhase.Between);
        _plan.TargetRunCount = 2;
        _plan.LoopOptions.StopItemId = 49240;
        _plan.LoopOptions.StopItemQuantity = 2;
        _plan.LoopOptions.InventoryPhases = DutyLoopPhase.After;
        _plan.LoopOptions.RestockPhases = DutyLoopPhase.Between;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        _ports.Count = 2;
        CompleteRun();
        AdvanceTo(DutyCycleState.Finished);
        Assert.Empty(_ports.Actions);
        Assert.Equal(["queue", "inventory"], _ports.Events);
    }

    [Fact]
    public void UnreadableGoalHasBoundedWait()
    {
        _plan.LoopOptions.StopItemId = 49240;
        _plan.LoopOptions.StopItemQuantity = 1;
        _ports.Readable = false;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Empty(_ports.Events);
    }

    [Theory]
    [InlineData(DutyLoopPhase.Before, DutyLoopPhase.Between, DutyLoopPhase.Before | DutyLoopPhase.Between)]
    [InlineData(DutyLoopPhase.Before, DutyLoopPhase.After, DutyLoopPhase.Before | DutyLoopPhase.After)]
    [InlineData(DutyLoopPhase.Between | DutyLoopPhase.After, DutyLoopPhase.Between, DutyLoopPhase.After)]
    public void CopyAppliesActionsAndOrderButPreservesPhaseSwitches(
        DutyLoopPhase original, DutyLoopPhase destination, DutyLoopPhase expected)
    {
        var options = new DutyLoopOptions
        {
            EnabledPhases = DutyLoopPhase.Before,
            BeforeOrder = [DutyMaintenanceStep.Restock],
            RepairPhases = original, InventoryPhases = original,
            EquipPhases = original, FoodPhases = original,
            PotionPhases = original, ManualPhases = original,
            TurnInPhases = original, ExchangePhases = original,
            MateriaPhases = original,
            DesynthPhases = original, RestockPhases = original
        };
        SetInventoryTargets(options, DutyLoopPhase.Before);
        SetInventoryTargets(options, DutyLoopPhase.Between);
        SetInventoryTargets(options, DutyLoopPhase.After);
        options.Normalize();
        options.CopyPhase(DutyLoopPhase.Before, destination);

        Assert.Equal(DutyLoopPhase.Before, options.EnabledPhases);
        Assert.Equal(options.BeforeOrder, options.Order(destination));
        Assert.NotSame(options.BeforeOrder, options.Order(destination));
        Assert.Equal(expected, options.RepairPhases);
        Assert.Equal(expected, options.InventoryPhases);
        Assert.Equal(expected, options.TurnInPhases);
        Assert.Equal(expected, options.ExchangePhases);
        Assert.Equal(expected, options.MateriaPhases);
        Assert.Equal(expected, options.DesynthPhases);
        Assert.Equal(expected, options.RestockPhases);
        var prep = expected & ~DutyLoopPhase.After;
        Assert.Equal(prep, options.EquipPhases);
        Assert.Equal(prep, options.FoodPhases);
        Assert.Equal(prep, options.PotionPhases);
        Assert.Equal(prep, options.ManualPhases);
    }

    [Theory]
    [InlineData(7059u)]
    [InlineData(19885u)]
    [InlineData(27960u)]
    public void OptionalBuffsSubmitOnceAndSkipExistingEffects(uint id)
    {
        _plan.LoopOptions.PotionPhases = _plan.LoopOptions.ManualPhases = All;
        _plan.LoopOptions.PotionItemId = id;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal([id, 14948u], _ports.UsedItems);
        _ports.Buffs = true;
        _cycle.Start(_plan, _now);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(2, _ports.UsedItems.Count);
    }

    private void CompleteRun()
    {
        Tick(inside: true);
        Tick(inside: true, over: true);
        Tick();
    }

    private void AdvanceTo(DutyCycleState target)
    {
        for (var i = 0; i < 25 && _cycle.State != target; i++)
            Tick();
        Assert.Equal(target, _cycle.State);
    }

    private void Tick(bool inside = false, bool over = false, bool loading = false, float delta = 1, byte level = 30, bool sawLoading = false)
    {
        _now += delta;
        _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = level,
            PlayerItemLevel = _itemLevel,
            DutyItemLevelRequired = _ => _requiredLevel,
            IsDutyUnlocked = _ => _unlocked,
            ResolveCandidateFlow = spec => spec.SourceId == "custom" ? _candidate : null,
            Consumables = new DutyConsumableSnapshot(_ports.Events.Contains("consumable"), 1800, _ports.Buffs, _ports.Buffs),
            FlowContext = new DutyFlowContext
            {
                NowSec = _now, InDuty = inside, IsDutyStarted = inside && !over, IsDutyOver = over,
                TerritoryId = inside ? 1040u : 1u, PlayerRole = DutyFlowRoleCategory.Tank, IsBetweenAreas = loading, SawBetweenAreas = sawLoading
            }
        });
    }

    private sealed partial class Ports : IDutyLoopPort, IDutyPrepPort, IDutyCyclePort, IDutyFlowPort
    {
        public DutyLoopSnapshot Snapshot { get; set; } = new(20, 0, 90000);
        public DutyFlowPortResult Result { get; set; } = DutyFlowPortResult.Waiting();
        public bool Readable { get; set; } = true;
        public int Cancels { get; private set; }
        public int Polls { get; private set; }
        public List<DutyLoopAction> Actions { get; } = [];
        public List<string> Events { get; } = [];
        public List<uint> UsedItems { get; } = [];
        public int Count { get; set; }
        public bool Buffs { get; set; }
        public bool CancelOnPause { get; set; }
        public bool TryCount(uint itemId, out int count)
        {
            if (Counts.TryGetValue(itemId, out count)) return Readable;
            count = Count;
            return Readable && itemId == 49240;
        }

        public bool TryRead(out DutyLoopSnapshot snapshot)
        {
            Events.Add("inventory");
            snapshot = Snapshot;
            return Readable;
        }

        public DutyFlowPortResult Start(DutyLoopAction action, DutyLoopOptions options)
        {
            Actions.Add(action);
            Submitted.Add(options);
            return DutyFlowPortResult.Waiting();
        }

        public DutyFlowPortResult Poll()
        {
            Polls++;
            return Result;
        }

        public void Cancel() => Cancels++;

        private DutyFlowPortResult Record(string name)
        {
            Events.Add(name);
            return DutyFlowPortResult.Succeeded;
        }

        public DutyDurabilitySnapshot ReadDurability(int thresholdPercent)
        {
            Thresholds.Add(thresholdPercent);
            return new(10, 10, 2, false);
        }
        public bool HasUnconfirmedGearChange { get; set; }
        public DutyFlowPortResult EquipRecommendedGear() => HasUnconfirmedGearChange
            ? DutyFlowPortResult.Waiting() : Record("equip");
        public DutyFlowPortResult RequestSelfRepair() => Record("repair");
        public bool IsRepairConfirmed(in DutyDurabilitySnapshot before, in DutyDurabilitySnapshot after) => true;
        public DutyFlowPortResult AdvanceNpcRepair(ulong npcGameObjectId) => throw new NotSupportedException();
        public DutyFlowPortResult CloseNpcRepair() => throw new NotSupportedException();
        public bool HasExtractableMateria() => false;
        public DutyFlowPortResult RequestExtractMateria() => throw new NotSupportedException();
        public bool IsMateriaExtractionConfirmed() => false;
        public DutyFlowPortResult TryUseConsumable(uint itemId, ulong playerGameObjectId)
        {
            UsedItems.Add(itemId);
            return Record("consumable");
        }

        public bool IsLevelingDungeon(uint contentFinderConditionId) => true;
        public int DutyCalls { get; private set; }
        public DutyFlowPortResult OpenDutyPanel(DutyEntryMode entryMode) { DutyCalls++; return DutyFlowPortResult.Succeeded; }
        public bool QueuePending { get; set; }
        public DutyFlowPortResult QueueDuty(DutyEntryMode mode, uint id, ReadOnlySpan<byte> members, in DutyQueueOptions options)
        {
            DutyCalls++;
            Events.Add("queue");
            return QueuePending ? DutyFlowPortResult.Waiting() : DutyFlowPortResult.Succeeded;
        }
        public DutyQueueState GetQueueState() { DutyCalls++; return DutyQueueState.Idle; }
        public void CancelQueue() => DutyCalls++;
        public DutyFlowPortResult ConfirmDutyEntry() { DutyCalls++; return DutyFlowPortResult.Succeeded; }
        public DutyFlowPortResult LeaveDuty(bool forced) { DutyCalls++; return DutyFlowPortResult.Succeeded; }
        public int CopyPendingLoot(Span<DutyPendingLootItem> destination) => 0;
        public DutyFlowPortResult RollLoot(int slotIndex, DutyLootAction action) => throw new NotSupportedException();

        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.None;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind)
        {
            Interactions.Add((gameObjectId, dataId, kind));
            return DutyFlowPortResult.Succeeded;
        }
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => throw new NotSupportedException();
        public DutyFlowPortResult TryUseReturn() => throw new NotSupportedException();
        public DutyFlowPortResult TryConfirmRevive() => throw new NotSupportedException();
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => throw new NotSupportedException();
    }
}
