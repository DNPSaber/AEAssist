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
    bool IsAutoPotionEnabled { get; set; }
    bool IsBurstEnabled { get; set; }
    bool IsAoeEnabled { get; set; }
    bool IsAutoInterruptEnabled { get; set; }
    /// <summary>四人本非首领残血小怪波次是否自动保留爆发与持续伤害。</summary>
    bool IsDungeonSaveBurstEnabled { get => true; set { } }
    /// <summary>远敏职业在非战斗移动时是否自动使用速行。</summary>
    bool IsAutoPelotonEnabled { get => false; set { } }
    /// <summary>允许 ACR 在脱战且无倒计时时主动开怪；不改变调度运行状态。</summary>
    bool IsProactiveAttackEnabled { get; set; }
    /// <summary>副本战斗模式覆盖：自动识别、强制日常或强制高难。</summary>
    CombatDutyMode DutyMode { get; set; }
    /// <summary>零分配读取指定全局战斗开关的玩家偏好与生效状态。</summary>
    bool TryReadHostToggleState(HostCombatToggle toggle, out HostToggleState state)
    {
        state = default;
        return false;
    }
    /// <summary>由 ACR 自绘面板请求修改指定全局战斗开关的玩家偏好；不得绕过时间轴或命令临时限制。</summary>
    HostSettingWriteResult SetHostToggleFromPanel(HostCombatToggle toggle, bool enabled, string? rotationKey = null)
        => new(HostSettingWriteOutcome.Unavailable);
    /// <summary>零分配读取当前副本战斗模式与实时生效的高难判定。</summary>
    HostDutyModeState ReadHostDutyModeState() => new(DutyMode, false);
    /// <summary>由 ACR 自绘面板请求修改副本战斗模式覆盖。</summary>
    HostSettingWriteResult SetDutyModeFromPanel(CombatDutyMode mode, string? rotationKey = null)
        => new(HostSettingWriteOutcome.Unavailable);
    /// <summary>当前生效的本地玩家队内位置标记（临时覆盖优先于职业偏好与内置默认）。</summary>
    PartyPosition PartyPosition => PartyPosition.None;
    /// <summary>本场战斗临时覆盖的队内位置（允许战斗中切换，不落盘，换职业/切图自动清空；null 表示跟随职业偏好）。</summary>
    PartyPosition? PartyPositionOverride { get => null; set { } }
    /// <summary>读取指定职业的长期偏好位置（优先用户持久化设置，缺失时回退内置默认）。</summary>
    PartyPosition GetPreferredPartyPosition(JobId job) => PartyPosition.None;
    /// <summary>判断指定职业是否存在用户自定义的持久化偏好位置。</summary>
    bool HasCustomPreferredPartyPosition(JobId job) => false;
    /// <summary>设置并持久化指定职业的偏好位置（传入 null 或 None 时恢复内置默认）。</summary>
    void SetPreferredPartyPosition(JobId job, PartyPosition? position) { }
    /// <summary>当前生效的禁咏唱/临时停手状态 id；无停手状态时为 null（供用户面轻量查询，避免构造全量 Snapshot）。</summary>
    uint? NoCastingStatusId => null;
    /// <summary>当前是否处于外部系统（如副本流程交互/返回/等待阶段）请求的动作抑制期。</summary>
    bool IsExternalCombatSuppressed => false;
    /// <summary>由外部系统（如副本流程端口）显式挂起或恢复战斗循环动作输出，不覆盖用户启停开关。</summary>
    void SetExternalCombatSuppressed(bool suppressed) { }
    /// <summary>最近一帧是否处于 PVP 区域（供浮层轻量查询，避免构造全量 Snapshot）。</summary>
    bool IsPvpArea => false;
    /// <summary>供主窗口概览页每帧读取的零堆分配状态摘要。</summary>
    CombatRoutineOverviewState OverviewState => new(IsEnabled, IsPaused, IsStopped, NoCastingStatusId, null, null);
    CombatRoutineSnapshot Snapshot { get; }
    ContractExecutionResult RequestSprint(string source = "ui-sprint");
    /// <summary>提交非阻塞疾跑预约请求（支持最早触发时刻、PONR、截止时刻与优先级）；等待 oGCD 窗时绝不阻塞下游减伤/防击退/GCD。</summary>
    ContractExecutionResult RequestSprintScheduled(in SprintScheduleRequest request)
        => ContractExecutionResult.Error(Contracts.ErrorCode.CapabilityDenied);
    /// <summary>撤销当前挂起的非阻塞疾跑预约（<paramref name="source"/> 为 null 时无条件撤销）。</summary>
    bool CancelScheduledSprint(string? source = null) => false;
    /// <summary>读取当前挂起的非阻塞疾跑预约状态；无挂起时返回 null。</summary>
    SprintScheduleRequest? PendingScheduledSprint => null;
    /// <summary>在战斗循环暂停或无活动 ACR 时安全直通执行疾跑（显式加闸拦截停手/热病/冻结/占用/死亡/读条/动画锁/冷却）。</summary>
    bool TryExecutePausedSprintDirect(in SprintScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction) => false;
    /// <summary>提交机制副本特殊技能的非阻塞预约请求（支持瞬发 oGCD、GCD、读条与地面目标技能）。</summary>
    ContractExecutionResult RequestMechanicActionScheduled(in MechanicActionScheduleRequest request)
        => ContractExecutionResult.Error(Contracts.ErrorCode.CapabilityDenied);
    /// <summary>撤销当前挂起的机制副本特殊技能预约（<paramref name="source"/> 为 null 时无条件撤销）。</summary>
    bool CancelScheduledMechanicAction(string? source = null) => false;
    /// <summary>读取当前挂起的机制副本特殊技能预约；无挂起时返回 null。</summary>
    MechanicActionScheduleRequest? PendingScheduledMechanicAction => null;
    /// <summary>在战斗循环暂停或无活动 ACR 时安全直通执行机制副本特殊技能（复核停手/热病/冻结/占用/切图/读条/动画锁/冷却）。</summary>
    bool TryExecutePausedMechanicActionDirect(in MechanicActionScheduleRequest request, bool actionsSuppressed, bool imminentSpecialBlocksAction) => false;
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
    /// <summary>当前生效时间轴声明的用户可配策略选项列表。</summary>
    IReadOnlyList<TimelineOptionDefinition> ActiveTimelineOptions => [];
    /// <summary>当前生效时间轴的阶段 ID 列表。</summary>
    IReadOnlyList<string> ActiveTimelinePhaseIds => [];
    /// <summary>读取当前生效时间轴指定策略选项的值。</summary>
    string GetTimelineOptionValue(string key) => string.Empty;
    /// <summary>设置并持久化当前生效时间轴指定策略选项的值。</summary>
    bool SetTimelineOptionValue(string key, string value) => false;
    /// <summary>选择当前场景与 ACR 使用的候选时间轴并持久化（null 或空串 = 回到自动挑第一份）。</summary>
    void SelectTimeline(string? candidateName) { }
    /// <summary>仅限调试模式或模拟器的手动阶段跳转入口。</summary>
    bool TryDebugJumpToPhase(string phaseId, long entryOffsetMs = 0) => false;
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
    /// <summary>读取状态胶囊下方实时决策提示的零堆分配快照。</summary>
    CombatActivitySnapshot ReadActivitySnapshot() => default;
    /// <summary>触发一条轮播示例提示，便于设置页预览与界面自动化校验。</summary>
    void TriggerActivityPreview() { }
}

// 调度服务反向调用的宿主接口（设置当前 rotation）。
public interface ICombatRoutineHost
{
    /// <summary>设置当前生效的 rotation（可为 null 表示清空）。</summary>
    void SetCurrentRotation(LoadedRotation? rotation);
}
