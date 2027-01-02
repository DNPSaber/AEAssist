using Xunit;

namespace AEAssist4.DutyFlow.Tests;

public sealed partial class DutyCycleLoopTests
{
    private sealed partial class Ports
    {
        public Dictionary<byte, int> JobLevels { get; } = [];
        public Dictionary<byte, DutyLevelJobIssue> GearsetIssues { get; } = [];
        public List<byte> CheckedJobs { get; } = [];
        public List<byte> RequestedJobs { get; } = [];
        public byte RejectedJob { get; set; }
        public int? ReadJobLevel(byte jobId) => JobLevels.GetValueOrDefault(jobId, 30);
        public DutyLevelJobIssue CheckLevelJobGearset(byte jobId)
        {
            CheckedJobs.Add(jobId);
            return GearsetIssues.GetValueOrDefault(jobId);
        }
        public DutyFlowPortResult EquipLevelJob(byte jobId)
        {
            RequestedJobs.Add(jobId);
            if (jobId == RejectedJob) return DutyFlowPortResult.Failed("Rejected");
            return DutyFlowPortResult.Succeeded;
        }
    }

    private void JobFrame(byte job = 30, byte level = 100, float delta = 1)
    {
        _now += delta;
        _cycle.Tick(new DutyCycleContext
        {
            PlayerJobId = job, PlayerLevel = level, PlayerItemLevel = 500,
            FlowContext = new DutyFlowContext { NowSec = _now, TerritoryId = 1 }
        });
    }

    [Fact]
    public void TemporaryGearsetReadFailureWaitsAndNeverMarksTheJobAsSkipped()
    {
        _plan.LevelJobs = [new(23, 100), new(25, 100)];
        _ports.GearsetIssues[23] = DutyLevelJobIssue.Unavailable;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal(DutyCycleState.SwitchingJob, _cycle.State);
        Assert.Empty(_ports.RequestedJobs);
        Assert.Empty(_cycle.LevelJobIssues);
        _ports.GearsetIssues.Clear();
        JobFrame();
        Assert.Equal([23], _ports.RequestedJobs);
    }

    [Fact]
    public void RepairedGearsetIsRecheckedWhenItsTurnArrives()
    {
        _plan.LevelJobs = [new(25, 31), new(23, 100)];
        _ports.GearsetIssues[23] = DutyLevelJobIssue.MissingMainHand;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal([25], _ports.RequestedJobs);
        Assert.Equal(DutyLevelJobIssue.MissingMainHand, _cycle.LevelJobIssues[23]);
        _ports.GearsetIssues.Clear();
        _ports.JobLevels[25] = 31;
        JobFrame(25, 31);
        JobFrame(25, 31);
        Assert.Equal([25, 23], _ports.RequestedJobs);
        Assert.Empty(_cycle.LevelJobIssues);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void RejectedSwitchAdvancesOnNextFrameButUnconfirmedSwitchNeverDoes()
    {
        _plan.LevelJobs = [new(23, 100), new(25, 100), new(22, 100)];
        _ports.RejectedJob = 23;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal([23], _ports.RequestedJobs);
        JobFrame();
        Assert.Equal([23, 25], _ports.RequestedJobs);
        Assert.Equal(DutyLevelJobIssue.Rejected, _cycle.LevelJobIssues[23]);
        JobFrame(delta: 21);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal((byte)25, _cycle.FailedLevelJob?.JobId);
        Assert.Equal([23, 25], _ports.RequestedJobs);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void AllUnfinishedJobsSkippedReportsLastSkippedJobInsteadOfCompletion()
    {
        _plan.LevelJobs = [new(23, 100), new(25, 100), new(30, 100)];
        _ports.GearsetIssues[23] = DutyLevelJobIssue.MissingMainHand;
        _ports.JobLevels[25] = 0;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal(1, _cycle.LevelJobIndex);
        Assert.Equal((byte)25, _cycle.FailedLevelJob?.JobId);
        Assert.Equal(2, _cycle.LevelJobIssues.Count);
        Assert.Empty(_ports.RequestedJobs);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void StrictQueueChecksTheCurrentJobsGearsetBeforeSwitchingAway()
    {
        _plan.SkipUnavailableLevelJobs = false;
        _plan.LevelJobs = [new(25, 100), new(23, 100)];
        _ports.JobLevels[25] = 80;
        _ports.JobLevels[23] = 100; // 当前职业以本帧等级为准。
        _ports.GearsetIssues[23] = DutyLevelJobIssue.NoGearset;
        _cycle.Start(_plan, 0);
        JobFrame(23, 80);
        JobFrame(23, 80);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal((byte)23, _cycle.FailedLevelJob?.JobId);
        Assert.Equal(DutyLevelJobIssue.NoGearset, _cycle.LevelJobIssues[23]);
        Assert.Empty(_ports.RequestedJobs);
        Assert.Empty(_ports.Events);
    }

    [Fact]
    public void CompletedAndSkippedJobsDoNotRequireChangingBackToTheCurrentJob()
    {
        _plan.LevelJobs = [new(25, 80), new(22, 100), new(23, 100)];
        _ports.JobLevels[25] = 80;
        _ports.GearsetIssues[22] = DutyLevelJobIssue.MissingMainHand;
        _ports.GearsetIssues[23] = DutyLevelJobIssue.NoGearset;
        _cycle.Start(_plan, 0);
        JobFrame(23, 80);
        JobFrame(23, 80);
        Assert.Equal(DutyCycleState.SelectingDuty, _cycle.State);
        Assert.Equal((byte)23, _cycle.CurrentLevelJob?.JobId);
        Assert.DoesNotContain((byte)23, _ports.CheckedJobs);
        Assert.Empty(_ports.RequestedJobs);
    }

    [Fact]
    public void UnknownEarlierGearsetDefersTheDecisionToCheckTheCurrentJob()
    {
        _plan.SkipUnavailableLevelJobs = false;
        _plan.LevelJobs = [new(25, 100), new(23, 100)];
        _ports.GearsetIssues[25] = DutyLevelJobIssue.Unavailable;
        _ports.GearsetIssues[23] = DutyLevelJobIssue.NoGearset;
        _cycle.Start(_plan, 0);
        JobFrame(23, 80);
        JobFrame(23, 80);
        Assert.Equal(DutyCycleState.SwitchingJob, _cycle.State);
        Assert.Empty(_cycle.LevelJobIssues);
        _ports.GearsetIssues.Remove(25);
        JobFrame(23, 80);
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal((byte)23, _cycle.FailedLevelJob?.JobId);
        Assert.Empty(_ports.RequestedJobs);
    }

    [Fact]
    public void StrictQueueInspectsAllPendingJobsBeforeChangingGear()
    {
        _plan.SkipUnavailableLevelJobs = false;
        _plan.LevelJobs = [new(25, 100), new(23, 100), new(20, 85), new(38, 100), new(22, 100)];
        _ports.JobLevels[20] = 85;
        _ports.JobLevels[38] = 0;
        _ports.GearsetIssues[23] = DutyLevelJobIssue.NoGearset;
        _ports.GearsetIssues[22] = DutyLevelJobIssue.MissingGear;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal(DutyCycleState.Error, _cycle.State);
        Assert.Equal((byte)23, _cycle.FailedLevelJob?.JobId);
        Assert.Equal([25, 23, 22], _ports.CheckedJobs);
        Assert.Equal(DutyLevelJobIssue.Locked, _cycle.LevelJobIssues[38]);
        Assert.Equal(DutyLevelJobIssue.MissingGear, _cycle.LevelJobIssues[22]);
        Assert.Empty(_ports.RequestedJobs);
        Assert.Empty(_ports.Events);
        _cycle.Stop();
        Assert.Empty(_cycle.LevelJobIssues);
    }

    [Fact]
    public void LevelQueueSkipsMissingMainHandAndOnlySubmitsTheNextUsableJob()
    {
        _plan.LevelJobs = [new(30, 100), new(23, 100), new(25, 100)];
        _ports.GearsetIssues[23] = DutyLevelJobIssue.MissingMainHand;
        _cycle.Start(_plan, 0);
        JobFrame();
        JobFrame();
        Assert.Equal([25], _ports.RequestedJobs);
        Assert.Equal(2, _cycle.LevelJobIndex);
        Assert.Equal(DutyLevelJobIssue.MissingMainHand, _cycle.LevelJobIssues[23]);
        Assert.DoesNotContain((byte)30, _ports.CheckedJobs);
        Assert.Empty(_ports.Events);
    }
}
