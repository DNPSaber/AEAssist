using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using ContractExecutionResult = AEAssist4.CombatRoutine.Contracts.ActionExecutionResult;

namespace AEAssist4.CombatRoutine;

/// <summary>供主窗口概览页每帧读取的零堆分配状态摘要。</summary>
public readonly record struct CombatRoutineOverviewState(
    bool IsEnabled,
    bool IsPaused,
    bool IsStopped,
    uint? NoCastingStatusId,
    FaultVerdict? LastFault,
    SubmitFailureVerdict? LastSubmitFailure);

// CombatRoutine 调度服务的公开 API（宿主侧）。
public interface ICombatRoutineService
{
    bool IsEnabled { get; set; }
    bool IsPaused { get; set; }
    bool IsStopped { get; set; }
    bool IsAutoMitigationEnabled { get; set; }
    bool IsBurstEnabled { get; set; }
    bool IsAoeEnabled { get; set; }
    bool IsAutoInterruptEnabled { get; set; }
    /// <summary>允许 ACR 在脱战且无倒计时时主动开怪；不改变调度运行状态。</summary>
    bool IsProactiveAttackEnabled { get; set; }
    /// <summary>副本战斗模式覆盖：自动识别、强制日常或强制高难。</summary>
    CombatDutyMode DutyMode { get; set; }
    /// <summary>当前生效的禁咏唱/临时停手状态 id；无停手状态时为 null（供用户面轻量查询，避免构造全量 Snapshot）。</summary>
    uint? NoCastingStatusId => null;
    /// <summary>最近一帧是否处于 PVP 区域（供浮层轻量查询，避免构造全量 Snapshot）。</summary>
    bool IsPvpArea => false;
    /// <summary>供主窗口概览页每帧读取的零堆分配状态摘要。</summary>
    CombatRoutineOverviewState OverviewState => new(IsEnabled, IsPaused, IsStopped, NoCastingStatusId, null, null);
    CombatRoutineSnapshot Snapshot { get; }
    ContractExecutionResult RequestSprint(string source = "ui-sprint");
    /// <summary>调用命名命令。<paramref name="invokerKey"/> 是触发它的把手名（热键 key 等），只用于诊断来源。</summary>
    bool InvokeNamedCommand(string name, string? invokerKey = null);
    /// <summary>调用命名命令并传入可选时间轴参数。</summary>
    bool InvokeNamedCommand(string name, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
        => InvokeNamedCommand(name, invokerKey);
    PriorityRequestResult SubmitPriorityRequest(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey) => new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);
    /// <summary>提交用户自定义技能热键动作请求（不要求该技能在 ACR 目录中声明）。</summary>
    PriorityRequestResult SubmitCustomHotkeyAction(CustomHotkeyDefinition hotkey) => new(PriorityRequestSubmitOutcome.Unavailable, null, PriorityRequestReason.Closing);
    /// <summary>当前场景下属于当前 ACR 的候选时间轴显示名（按名排序）。UI 用它渲染下拉；空表示这个场景没有可用时间轴。</summary>
    IReadOnlyList<string> TimelineCandidates => [];
    /// <summary>当前场景下属于当前 ACR 的完整候选时间轴元数据（含多语言标题与仓库来源）。</summary>
    IReadOnlyList<TimelineCandidate> TimelineCandidateEntries => [];
    /// <summary>当前生效的时间轴显示名；null 表示这个场景没有可用时间轴。</summary>
    string? ActiveTimelineName => null;
    /// <summary>临时指定本会话使用哪一份候选（null 或空串 = 回到自动挑第一份）。不落盘，换 rotation 或重载即失效。</summary>
    void SelectTimeline(string? candidateName) { }
    /// <summary>请求下一帧强制从磁盘重新加载当前场景时间轴。</summary>
    void ReloadTimeline() { }
    /// <summary>当前时间轴运行时状态快照（含加载结果、阶段、脚本状态与复盘事件数）。</summary>
    TimelineRuntimeStatus TimelineStatus => new(null, null, EncounterTimelineLoadOutcome.None, null, null, 0, TimelineScriptRuntimeState.None, null, string.Empty, 0);
    /// <summary>构建当前场次时间轴执行复盘的 Markdown 摘要（供复制到 AI 迭代）。</summary>
    string BuildTimelineRecapMarkdown() => string.Empty;
    /// <summary>按当前界面语言构建时间轴执行复盘的 Markdown 摘要。</summary>
    string BuildTimelineRecapMarkdown(Func<string, object?[], string>? localize, string? lang = null)
        => BuildTimelineRecapMarkdown();
    /// <summary>读取 BossModReborn 实时联动状态快照（供宿主界面展示）。</summary>
    BossModStatusSnapshot BossModStatus => default;
}

// 调度服务反向调用的宿主接口（设置当前 rotation）。
public interface ICombatRoutineHost
{
    /// <summary>设置当前生效的 rotation（可为 null 表示清空）。</summary>
    void SetCurrentRotation(LoadedRotation? rotation);
}
