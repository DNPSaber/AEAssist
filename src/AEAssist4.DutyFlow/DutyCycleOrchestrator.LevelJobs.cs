namespace AEAssist4.DutyFlow;

public sealed partial class DutyCycleOrchestrator
{
    private const float JobConfirmationTimeoutSec = 20f;
    private DutyLevelJob[]? _levelJobs;
    private bool _jobChangeSubmitted;
    private bool _jobReady;
    private float _confirmJobSince;
    private float _unknownJobSince;

    public DutyLevelJob? FailedLevelJob { get; private set; }

    /// <summary>当前职业的队列位置，从 0 开始。</summary>
    public int LevelJobIndex { get; private set; }

    public DutyLevelJob? CurrentLevelJob =>
        _levelJobs != null && (uint)LevelJobIndex < (uint)_levelJobs.Length ? _levelJobs[LevelJobIndex] : null;

    private void ClearJobWait()
    {
        _jobChangeSubmitted = _jobReady = false;
        _confirmJobSince = _unknownJobSince = float.NegativeInfinity;
    }

    private void ClearLevelJobs()
    {
        _levelJobs = null;
        LevelJobIndex = 0;
        FailedLevelJob = null;
        ClearJobWait();
    }

    private void ResetLevelJobs(DutyCyclePlan plan, bool maintenanceOnly)
    {
        ClearLevelJobs();
        if (maintenanceOnly || plan.SelectionMode == DutySelectionMode.SpecificDuty) return;
        _levelJobs = plan.LevelJobs;
        if (CurrentLevelJob is { } first)
            _plan = plan.ForLevelJob(first.TargetLevel);
    }

    private bool SameLevelJobs(DutyCyclePlan plan) =>
        _levelJobs == null ? plan.LevelJobs == null :
        plan.LevelJobs != null && _levelJobs.AsSpan().SequenceEqual(plan.LevelJobs);

    // 返回 true 表示本帧由职业队列接管，不能继续战备或登记副本。
    private bool TickLevelJobs(in DutyCycleContext ctx)
    {
        var flow = ctx.FlowContext;
        if (LoopPhase == DutyLoopPhase.After) return false;
        if (flow.InDuty)
            return _state == DutyCycleState.SwitchingJob && StopLevelJobs("Entered a duty during job change.");
        var now = flow.NowSec;
        // 先确认仍是本轮职业。手动换到高等级职业不能被当作当前职业达标。
        if (_state is DutyCycleState.Preparing or DutyCycleState.LoopMaintenance or DutyCycleState.OpeningPanel
            or DutyCycleState.Queueing or DutyCycleState.WaitingForMatch or DutyCycleState.EnteringDuty ||
            _state == DutyCycleState.SelectingDuty && _jobReady)
        {
            if (flow.IsBetweenAreas || flow.IsCutscene)
            {
                _unknownJobSince = float.NegativeInfinity;
                return false;
            }
            if (ctx.PlayerJobId == 0)
            {
                if (float.IsNegativeInfinity(_unknownJobSince)) _unknownJobSince = now;
                if (now - _unknownJobSince > JobConfirmationTimeoutSec)
                    return StopLevelJobs("Could not read the current job during duty preparation or matchmaking.");
                return true;
            }
            _unknownJobSince = float.NegativeInfinity;
            if (CurrentLevelJob?.JobId != ctx.PlayerJobId)
                return StopLevelJobs("Job changed during duty preparation or matchmaking.");
        }
        if (_state == DutyCycleState.SelectingDuty ||
            (_state is DutyCycleState.OpeningPanel or DutyCycleState.Queueing &&
             ReachedLevelCap(_plan, ctx.PlayerLevel) && _port.GetQueueState() == DutyQueueState.Idle))
        {
            if (_levelJobs!.Length == 0)
                return StopLevelJobs("The leveling job queue is empty.");
            if (!_jobReady || ctx.PlayerLevel == 0 || ReachedLevelCap(_plan, ctx.PlayerLevel))
            {
                ClearJobWait();
                TransitionTo(DutyCycleState.SwitchingJob, now);
                return true;
            }
        }
        if (_state != DutyCycleState.SwitchingJob) return false;

        if (flow.IsBetweenAreas || flow.IsCutscene)
        {
            _stateEnteredSec = now;
            _confirmJobSince = float.NegativeInfinity;
            return true;
        }
        if (now - _stateEnteredSec > JobConfirmationTimeoutSec)
            return StopLevelJobs($"Could not confirm job {CurrentLevelJob?.JobId}. Check the saved gear set and job level.");
        if (flow.IsDead || flow.InCombat || flow.IsPlayerBusy || flow.IsYesNoOpen || flow.IsRevivePromptOpen ||
            flow.ForceAbort || ctx.PlayerJobId == 0 || ctx.PlayerLevel == 0 || _port.GetQueueState() != DutyQueueState.Idle)
            return true;

        while (CurrentLevelJob is { } job)
        {
            var current = ctx.PlayerJobId == job.JobId;
            if (!current && _jobChangeSubmitted)
            {
                _confirmJobSince = float.NegativeInfinity;
                return true;
            }
            // 换职回包可能分多帧更新职业、等级与装等，确认前禁止沿用旧职业预选。
            if (_jobChangeSubmitted)
            {
                if (float.IsNegativeInfinity(_confirmJobSince)) _confirmJobSince = now;
                if (now - _confirmJobSince < 0.5f || ctx.PlayerItemLevel <= 0 ||
                    _port.ReadJobLevel(job.JobId) != ctx.PlayerLevel) return true;
            }
            var level = current ? ctx.PlayerLevel : _port.ReadJobLevel(job.JobId);
            if (level == null) return true;
            if (level <= 0)
                return StopLevelJobs($"Job {job.JobId} has not been unlocked.");
            if (level >= job.TargetLevel)
            {
                LevelJobIndex++;
                _jobChangeSubmitted = false;
                _confirmJobSince = float.NegativeInfinity;
                continue;
            }

            if (!current)
            {
                var result = _port.EquipLevelJob(job.JobId);
                if (result.IsFailed)
                    return StopLevelJobs($"Could not equip job {job.JobId}: {result.Reason}");
                _jobChangeSubmitted = result.IsSucceeded;
                return true;
            }

            _jobReady = true;
            _jobChangeSubmitted = false;
            _confirmJobSince = float.NegativeInfinity;
            _plan = _plan.ForLevelJob(job.TargetLevel);
            _selectedDocument = null;
            _selectedConditionId = 0;
            _selectedSourceId = string.Empty;
            TransitionTo(DutyCycleState.SelectingDuty, now);
            return true;
        }

        if (_completedRuns > 0 && _consecutiveAbortedRuns == 0)
            BeginMaintenance(DutyLoopPhase.After, now);
        else
            TransitionTo(DutyCycleState.Finished, now);
        return true;
    }

    private bool StopLevelJobs(string detail)
    {
        FailedLevelJob = CurrentLevelJob;
        EnterError(detail);
        return true;
    }
}
