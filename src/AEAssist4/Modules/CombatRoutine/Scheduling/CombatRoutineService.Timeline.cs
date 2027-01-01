using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatRoutine;

// CombatRoutineService 的外部时间轴门面分段：将候选发现、加载、切换、选项与复盘委托给 TimelineSessionCoordinator。
public sealed partial class CombatRoutineService
{
    private EncounterForecastRuntime? _forecastRuntime;

    /// <summary>B07 预报投影运行时（标量缓存 + 唤醒重算）；供测试读取重建/命中次数。</summary>
    internal EncounterForecastRuntime ForecastRuntime => _forecastRuntime ??= new();

    void IEncounterForecastSource.ResolveDecisionForecast(ICombatFrame frame, long epoch, out EncounterForecastView forecast, out ActionConstraintView constraints)
    {
        var snapshot = _timelineSnapshot;
        if (snapshot is null)
        {
            _forecastRuntime?.Reset();
            forecast = default;
            constraints = MergeCurrentMotionConstraints(default);
            return;
        }

        var annotation = snapshot.Current is null
            ? _timelineCoordinator?.GetScriptForecast(frame.Header.TerritoryId)
            : snapshot.ForecastAnnotation;
        var revision = snapshot.Current is null ? annotation?.ContentRevision ?? 0 : snapshot.ForecastContentRevision;
        if (annotation?.LiveCasts is not null && (frame.Encounter.IsPvp == true
            || !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory)))
        {
            // A custom script directory bypasses the verified pack group.
            annotation = null;
            revision = 0;
        }

        ForecastRuntime.Resolve(
            frame,
            snapshot.Current,
            snapshot.PhaseState,
            snapshot.RunGeneration,
            snapshot.DowntimeForecast,
            annotation,
            revision,
            out forecast,
            out constraints);
        constraints = MergeCurrentMotionConstraints(constraints);
    }

    // 把同源当前运动约束（纯驻留/旧保守上限/停手/硬阻塞）合并进 v3 只读约束视图，供职业决策与提交门同源判断；
    // 只收紧不放宽：与预报约束取较小上限并合并停手标记，未知预算不伪造可用值。
    private ActionConstraintView MergeCurrentMotionConstraints(ActionConstraintView forecastConstraints)
    {
        var motion = _lastMotionConstraintSnapshot;
        var hasMotion = motion.IsKnown || motion.IsHardBlocked || motion.HoldCasts
            || motion.MaxStationaryMs.HasValue || motion.MaxCastTimeMs.HasValue;
        if (!hasMotion)
            return forecastConstraints;

        return forecastConstraints with
        {
            IsAvailable = true,
            MaxStationaryMs = MinNullable(forecastConstraints.MaxStationaryMs, motion.MaxStationaryMs),
            MaxCastTimeMs = MinNullable(forecastConstraints.MaxCastTimeMs, motion.MaxCastTimeMs),
            HoldCasts = forecastConstraints.HoldCasts || motion.HoldCasts || motion.IsHardBlocked
        };
    }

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
            || _inputs.Source.GetType().FullName == "AEAssist4.Simulation.SimulatedCombatWorld";
        if (!isDebugOrSimulator || _timelineCoordinator is null || _lastTimelineInterpreter is null)
            return false;
        var nowMs = _inputs.Source.MonotonicTimeMs;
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
