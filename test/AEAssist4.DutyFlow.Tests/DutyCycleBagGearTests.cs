using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>用真实阶段调度验证背包换装范围、超时及运行中切换策略。</summary>
public sealed partial class DutyCycleLoopTests
{
    [Fact]
    public void BagGearSelectionIsIndependentPerPhaseAndNeverRunsAfterExit()
    {
        _plan.TargetRunCount = 2;
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.LoopOptions.EquipPhases = All;
        _plan.LoopOptions.Settings(DutyLoopPhase.Between).EquipFromBags = true;
        _plan.LoopOptions.CopyPhase(DutyLoopPhase.Between, DutyLoopPhase.After);
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        AdvanceTo(DutyCycleState.WaitingForMatch);
        CompleteRun();
        AdvanceTo(DutyCycleState.Finished);
        Assert.Equal(["equip", "queue", "bag-equip", "queue"], _ports.Events);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangingGearSourceDuringPreparationStopsBeforeQueue(bool initial)
    {
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        var settings = _plan.LoopOptions.Settings(DutyLoopPhase.Before);
        settings.EquipFromBags = initial;
        _ports.HasUnconfirmedGearChange = true;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Preparing);
        Tick();
        settings.EquipFromBags = !initial;
        _cycle.UpdatePlan(_plan);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Empty(_ports.Events);
    }

    [Theory]
    [InlineData(false, "GearCheckFailed")]
    [InlineData(true, "GearNotConfirmed")]
    public void BagGearUsesStageTimeoutAndDoesNotSubmitOnTimeoutFrame(bool submitted, string expected)
    {
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        var settings = _plan.LoopOptions.Settings(DutyLoopPhase.Before);
        settings.EquipFromBags = true;
        settings.RepairMode = DutyRepairMode.SelfDarkMatter;
        settings.TimeoutSec = 20;
        _ports.DelayBagGear = true;
        _ports.HasUnconfirmedGearChange = submitted;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Preparing);
        Tick();
        Tick(delta: 11f);
        Assert.Equal(DutyCycleState.Preparing, _cycle.State);
        _ports.DelayBagGear = false;
        Tick(delta: 9f);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Contains(expected, _cycle.ErrorDetail);
        Assert.Empty(_ports.Events);
    }

    [Theory]
    [InlineData(55, DutyCycleState.WaitingForMatch)]
    [InlineData(45, DutyCycleState.Error)]
    public void BagGearRechecksItemLevelAfterMultiPieceUpgrade(int newLevel, DutyCycleState expected)
    {
        _plan.PrepOptions.AutoEquipRecommendedGear = true;
        _plan.LoopOptions.Settings(DutyLoopPhase.Before).EquipFromBags = true;
        _ports.DelayBagGear = true;
        _itemLevel = 40;
        _requiredLevel = 50;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Preparing);
        Tick();
        _ports.DelayBagGear = false;
        Tick(delta: 12f);
        _itemLevel = newLevel;
        AdvanceTo(expected);
        Assert.Equal("bag-equip", _ports.Events[0]);
        Assert.Equal(expected == DutyCycleState.WaitingForMatch, _ports.Events.Contains("queue"));
    }

    private sealed partial class Ports
    {
        public bool DelayBagGear { get; set; }

        public DutyFlowPortResult EquipRecommendedGear(bool fromBags, out bool equipped)
        {
            var result = !fromBags ? EquipRecommendedGear() :
                DelayBagGear || HasUnconfirmedGearChange ? DutyFlowPortResult.Waiting() : Record("bag-equip");
            equipped = result.IsSucceeded;
            return result;
        }
    }
}
