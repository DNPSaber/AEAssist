using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

// CombatRoutineService 的外部时间轴门面分段：将候选发现、加载、切换、选项与复盘委托给 TimelineSessionCoordinator。
public sealed partial class CombatRoutineService
{
    public IReadOnlyList<string> TimelineCandidates => _timelineCoordinator?.CandidateNames ?? [];

    public IReadOnlyList<TimelineCandidate> TimelineCandidateEntries => _timelineCoordinator?.Candidates ?? [];

    public string? ActiveTimelineName => _timelineCoordinator?.ActiveTimelineName;

    public IReadOnlyList<TimelineOptionDefinition> ActiveTimelineOptions => _timelineCoordinator?.ActiveOptions ?? [];

    public IReadOnlyList<string> ActiveTimelinePhaseIds => _timelineCoordinator?.ActivePhaseIds ?? [];

    public string GetTimelineOptionValue(string key) => _timelineCoordinator?.GetOptionValue(key) ?? string.Empty;

    public bool SetTimelineOptionValue(string key, string value) => _timelineCoordinator?.SetOptionValue(key, value) ?? false;

    public void SelectTimeline(string? candidateName)
    {
        FaceAwayController.Stop();
        _timelineCoordinator?.SelectTimeline(candidateName);
    }

    /// <summary>同步运行时解析得到的时间轴根目录，并在目录变化时标记重载。</summary>
    public void SetTimelinesDirectory(string directory) => _timelineCoordinator?.SetTimelinesDirectory(directory);

    public void ReloadTimeline()
    {
        FaceAwayController.Stop();
        _timelineCoordinator?.Reload();
    }

    public bool TryDebugJumpToPhase(string phaseId, long entryOffsetMs = 0)
    {
        var isDebugOrSimulator = _configuration.DebugRpc.Enabled
            || _source.GetType().FullName == "AEAssist4.Simulation.SimulatedCombatWorld";
        if (!isDebugOrSimulator || _timelineCoordinator is null || _lastTimelineInterpreter is null)
            return false;
        var nowMs = _source.MonotonicTimeMs;
        var jumped = _timelineCoordinator.TryDebugJumpToPhase(_lastTimelineInterpreter, phaseId, nowMs, entryOffsetMs, isDebugOrSimulator);
        if (jumped)
        {
            FaceAwayController.Stop();
            _execution.CancelPriorityRequestsBySource(InvocationKind.Timeline, nowMs);
        }
        return jumped;
    }

    public TimelineRuntimeStatus TimelineStatus => _timelineCoordinator?.GetStatus()
        ?? new(null, null, EncounterTimelineLoadOutcome.None, null, null, 0, TimelineScriptRuntimeState.None, null, string.Empty, 0);

    public string BuildTimelineRecapMarkdown() => _timelineCoordinator?.BuildRecapMarkdown() ?? string.Empty;

    public string BuildTimelineRecapMarkdown(Func<string, object?[], string>? localize, string? lang = null)
        => _timelineCoordinator?.BuildRecapMarkdown(localize, lang) ?? string.Empty;
}
