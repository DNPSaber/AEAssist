namespace AEAssist4.CombatRoutine;

// CombatRoutineService 的外部时间轴门面分段：将候选发现、加载、切换与复盘委托给 TimelineSessionCoordinator。
public sealed partial class CombatRoutineService
{
    public IReadOnlyList<string> TimelineCandidates => _timelineCoordinator?.CandidateNames ?? [];

    public IReadOnlyList<TimelineCandidate> TimelineCandidateEntries => _timelineCoordinator?.Candidates ?? [];

    public string? ActiveTimelineName => _timelineCoordinator?.ActiveTimelineName;

    public void SelectTimeline(string? candidateName) => _timelineCoordinator?.SelectTimeline(candidateName);

    /// <summary>同步运行时解析得到的时间轴根目录，并在目录变化时标记重载。</summary>
    internal void SetTimelinesDirectory(string directory) => _timelineCoordinator?.SetTimelinesDirectory(directory);

    public void ReloadTimeline() => _timelineCoordinator?.Reload();

    public TimelineRuntimeStatus TimelineStatus => _timelineCoordinator?.GetStatus() ?? default!;

    public string BuildTimelineRecapMarkdown() => _timelineCoordinator?.BuildRecapMarkdown() ?? string.Empty;

    public string BuildTimelineRecapMarkdown(Func<string, object?[], string>? localize, string? lang = null)
        => _timelineCoordinator?.BuildRecapMarkdown(localize, lang) ?? string.Empty;
}
