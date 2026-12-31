using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    [Theory]
    [InlineData(null, DutyMateriaProvider.CrossSort)]
    [InlineData(DutyMateriaProvider.DailyRoutines, DutyMateriaProvider.DailyRoutines)]
    [InlineData(DutyMateriaProvider.CrossSort, DutyMateriaProvider.CrossSort)]
    public void MateriaSourceFollowsPhaseAndIsSubmittedOnlyOnce(DutyMateriaProvider? saved, DutyMateriaProvider expected)
    {
        var loop = _plan.LoopOptions;
        loop.MateriaPhases = DutyLoopPhase.Before;
        loop.Settings(DutyLoopPhase.Before).MateriaProvider = saved;
        loop.CopyPhase(DutyLoopPhase.Before, DutyLoopPhase.After);
        loop.Settings(DutyLoopPhase.After).MateriaProvider = DutyMateriaProvider.CrossSort;
        loop.MateriaPhases &= ~DutyLoopPhase.After;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Tick();
        Assert.Equal(expected, Assert.Single(_ports.Submitted).MateriaProvider);
        Assert.DoesNotContain("queue", _ports.Events);
        _ports.Result = DutyFlowPortResult.Succeeded;
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(DutyLoopAction.ExtractMateria, Assert.Single(_ports.Actions));
    }

    [Fact]
    public void OrderedWaitExcludesPausedTimeAndRequiresBothPluginsToBecomeIdle()
    {
        var loop = _plan.LoopOptions;
        loop.BeforeOrder = [DutyMaintenanceStep.Wait, DutyMaintenanceStep.Commands];
        loop.WaitPhases = loop.CommandPhases = DutyLoopPhase.Before;
        var first = loop.Settings(DutyLoopPhase.Before);
        first.WaitMs = 2500;
        first.WaitForLifestream = first.WaitForSnd = true;
        first.Commands = ["/plugin ready"];
        _cycle.Start(_plan, 0);
        Tick();
        Assert.Equal(DutyMaintenanceStep.Wait, _cycle.MaintenanceStep);
        Tick();
        _cycle.Pause(_now);
        Tick(delta: 90);
        _cycle.Resume(new DutyFlowContext { NowSec = _now });
        Tick();
        Assert.Equal(DutyMaintenanceStep.Wait, _cycle.MaintenanceStep);
        _ports.TravelBusy = _ports.MacroBusy = true;
        Tick(delta: 0.5f);
        _ports.TravelBusy = false;
        Tick();
        Assert.Equal(DutyMaintenanceStep.Wait, _cycle.MaintenanceStep);
        Assert.Empty(_ports.Commands);
        _ports.MacroBusy = false;
        Tick();
        Assert.Equal(DutyMaintenanceStep.Commands, _cycle.MaintenanceStep);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["/plugin ready"], _ports.Commands);
    }

    [Theory]
    [InlineData(true, null, "Lifestream status IPC")]
    [InlineData(false, null, "SND status IPC")]
    [InlineData(true, true, "Lifestream timed out")]
    [InlineData(false, true, "SND timed out")]
    public void OptionalWaitDistinguishesUnavailableAndBusy(bool travel, bool? busy, string reason)
    {
        var loop = _plan.LoopOptions;
        loop.WaitPhases = DutyLoopPhase.Before;
        var first = loop.Settings(DutyLoopPhase.Before);
        first.WaitForLifestream = travel;
        first.WaitForSnd = !travel;
        first.TimeoutSec = 2;
        first.WaitMs = 3000;
        _ports.TravelBusy = _ports.MacroBusy = busy;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick(delta: 2);
        Assert.NotEqual(DutyCycleState.Error, _cycle.State);
        AdvanceTo(DutyCycleState.Error);
        Assert.Contains(reason, _cycle.ErrorDetail);
        Assert.DoesNotContain("queue", _ports.Events);
    }

    [Fact]
    public void ConfiguredCommandsRequirePhaseSwitchAndDispatchOnlyOnePerTickEvenWithReentry()
    {
        var loop = _plan.LoopOptions;
        loop.Settings(DutyLoopPhase.Before).Commands = ["/plugin one", "/plugin two"];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Empty(_ports.Commands);
        loop.CommandPhases = DutyLoopPhase.Before;
        _ports.OnCommand = () => { Tick(delta: 0); return true; };
        _cycle.Start(_plan, _now);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Assert.Equal(["/plugin one"], _ports.Commands);
        Tick();
        Assert.Equal(["/plugin one", "/plugin two"], _ports.Commands);
        AdvanceTo(DutyCycleState.WaitingForMatch);
        Assert.Equal(["/plugin one", "/plugin two"], _ports.Commands);
    }

    [Theory]
    [InlineData("")]
    [InlineData("plain text")]
    [InlineData("/")]
    [InlineData("/plugin ok\n/plugin next")]
    [InlineData("/plugin\r/plugin")]
    [InlineData("/plugin\u2028/plugin")]
    public void InvalidLineRejectsWholeGroupBeforeFirstCommand(string badLine)
    {
        var loop = _plan.LoopOptions;
        loop.CommandPhases = DutyLoopPhase.Before;
        loop.Settings(DutyLoopPhase.Before).Commands = ["/plugin first", badLine];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Assert.Empty(_ports.Commands);
    }

    [Fact]
    public void CommandBoundsAndRejectedCommandNeverFallThrough()
    {
        var loop = _plan.LoopOptions;
        loop.CommandPhases = DutyLoopPhase.Before;
        var first = loop.Settings(DutyLoopPhase.Before);
        first.Commands = Enumerable.Repeat("/plugin", 17).ToArray();
        Assert.False(first.ValidCommands());
        first.Commands = ["/" + new string('a', 500)];
        Assert.False(first.ValidCommands());
        first.Commands = ["/" + new string('a', 499), "/plugin next"];
        _ports.OnCommand = () => false;
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.Error);
        Tick();
        Assert.Equal(first.Commands[0], Assert.Single(_ports.Commands));
    }

    [Fact]
    public void EditingPausedCommandsAbortsRemainingCommands()
    {
        var loop = _plan.LoopOptions;
        loop.CommandPhases = DutyLoopPhase.Before;
        var first = loop.Settings(DutyLoopPhase.Before);
        first.Commands = ["/plugin first", "/plugin next"];
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        _cycle.Pause(_now);
        first.Commands[1] = "/plugin changed";
        _cycle.UpdatePlan(_plan);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Tick();
        Assert.Equal(["/plugin first"], _ports.Commands);
    }

    [Fact]
    public void StopFromCommandDoesNotResumeOrFailStoppedCycle()
    {
        var loop = _plan.LoopOptions;
        loop.CommandPhases = DutyLoopPhase.Before;
        loop.Settings(DutyLoopPhase.Before).Commands = ["/plugin stop", "/plugin next"];
        _ports.OnCommand = () => { _cycle.Stop(); return false; };
        _cycle.Start(_plan, 0);
        AdvanceTo(DutyCycleState.LoopMaintenance);
        Tick();
        Tick();
        Assert.Equal(DutyCycleState.Stopped, _cycle.State);
        Assert.Equal(["/plugin stop"], _ports.Commands);
    }
}
