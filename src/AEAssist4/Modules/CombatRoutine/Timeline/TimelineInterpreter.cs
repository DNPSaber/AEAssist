using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Scripting;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 阶段感知职业时间轴执行引擎：
/// 发布时将 <see cref="TimelineCompiledJobPlan"/> 按阶段分桶预编译为扁平数组，
/// 稳态 <see cref="Tick"/> 零托管堆分配；战斗相关时启动，脱战或切换会话自动复位。
/// </summary>
[Service]
public sealed partial class TimelineInterpreter(
    int watchCapacity = TimelineLimits.WatchCapacity,
    int actionCapacity = TimelineLimits.ActionCapacity,
    int stateCapacity = TimelineLimits.StateCapacity)
{
    private readonly int _watchCapacity = watchCapacity > 0 ? watchCapacity : TimelineLimits.WatchCapacity;
    private readonly int _actionCapacity = actionCapacity > 0 ? actionCapacity : TimelineLimits.ActionCapacity;
    private readonly int _stateCapacity = stateCapacity > 0 ? stateCapacity : TimelineLimits.StateCapacity;

    // 预编译监听项与阶段分桶（Publish 时一次性构造，稳态 Tick 只读数组下标）。
    private bool _hasPublication;
    private bool _hasPhaseGraph;
    private TimelineCompiledWatch[] _watches = [];
    private TimelineTriggerAction?[] _prebuiltActions = [];
    private string?[] _prebuiltNodeIds = [];
    private Dictionary<string, int[]> _phaseWatchBuckets = new(StringComparer.Ordinal);
    private int[] _wildcardWatchIndices = [];
    private int[] _countdownWatchIndices = [];
    private int[] _pullInitWatchIndices = [];

    private Dictionary<string, TimelineBurstWindow[]> _phaseBurstSpans = new(StringComparer.Ordinal);
    private TimelineBurstWindow[] _wildcardBurstSpans = [];
    private TimelineBurstWindow[] _scheduleBurstSpans = [];
    private Dictionary<string, (long ExpectedDurationMs, long NextPhaseAllowedOffsetMs)> _phaseNextAllowedLookahead = new(StringComparer.Ordinal);
    private bool _hasPhaseBurstWindows;
    private bool _hasAnyAllowedBurstWindows;

    private TimelineDeclaredFlag[] _flags = [];
    private TimelineDeclaredInt[] _ints = [];

    // 监听项运行态（与 _watches 等长）。
    private bool[] _watchCompletedThisVisit = [];
    private bool[] _watchPrevConditionMet = [];
    private int[] _watchMatchCountThisVisit = [];
    private bool[] _watchPollingActive = [];
    private bool[] _watchRetryFireLogged = [];
    private long[] _watchRetryArmedNowMs = [];
    private long[] _watchRetryArmedWatermark = [];
    private int[] _watchRetryArmedTransitionCount = [];

    // 副本机制感知器与阶段分桶（Publish 时一次性构造，稳态 Tick 只读数组下标）。
    private TimelineCompiledEncounterSensor[] _encounterSensors = [];
    private Dictionary<string, int[]> _phaseEncounterSensorBuckets = new(StringComparer.Ordinal);
    private int[] _wildcardEncounterSensorIndices = [];
    private TimelineDeclaredVariable[] _encounterVariables = [];
    private TimelineDeclaredFlag[] _encounterFlags = [];
    private TimelineDeclaredInt[] _encounterInts = [];

    // 感知器运行态（与 _encounterSensors 等长）。
    private bool[] _sensorCompletedThisVisit = [];
    private bool[] _sensorPrevConditionMet = [];
    private int[] _sensorMatchCountThisVisit = [];

    // 在途命令确认槽位（固定容量，零分配）。
    private readonly PendingConfirmSlot[] _pendingConfirms = new PendingConfirmSlot[TimelineLimits.PendingConfirmCapacity];

    // Boss 读条边沿跟踪集合（双缓冲交换，稳态零分配）。
    private HashSet<(ulong ActorObjectId, uint ActionId)> _prevBossCasts = new(64);
    private HashSet<(ulong ActorObjectId, uint ActionId)> _currBossCasts = new(64);
    private readonly HashSet<(ulong ActorObjectId, uint ActionId)> _frameCastStarted = new(32);
    private bool _frameCastStartedBuilt;

    // 派发缓冲：按 _actionCapacity 预分配，计数消费。
    private TimelineTriggerAction[] _dispatched = [];
    private string?[] _dispatchedNodeIds = [];
    private int[] _dispatchedWatchIndices = [];
    private int _dispatchedCount;

    // 声明标志/整数镜像（供 RotationFactStore.TryGet、EncounterPhaseTracker 与诊断读取）。
    private readonly Dictionary<string, TimelineValue> _variableValues = new(StringComparer.Ordinal);

    private const long CountdownRestartJumpThresholdMs = 1_000;

    private PackageSessionKey _ownerSessionKey;
    private bool _paused;
    private bool _running;
    private bool _combatStarted;
    private long _combatStartMs;
    private bool _hadCombatPhaseEntry;
    private string? _lastEffectivePhaseId;
    private int _lastObservedTransitionCount;
    private ulong _lastRuntimeSessionId;
    private long _runGeneration;
    private long? _lastCountdownRemainingMs;

    // 动态 HoldBurst 租约状态。
    private bool _dynamicHoldActive;
    private long _dynamicHoldDeadlineMs;
    private bool _dynamicHoldPhaseBound;
    private int _dynamicHoldEntryTransitionCount;

    // 单局专属跨阶段黑板（归属本解释器实例，随 RunGeneration 变更原子清空）。
    private readonly TimelineBlackboard _blackboard = new();

    private readonly EncounterPhaseTracker _phaseTracker = new();
    // 已由职业时间轴脚本以 mit.* 命令监听接管的机制事件（phaseId → eventId 集合），供宿主自动减伤避让。
    private Dictionary<string, HashSet<string>>? _mitigationCoveredEvents;
    // 单次有效更新共用的一份阶段/HP/预报观测：预推进产出，后置 Tick 消费；同一次 Update 不重复推进或派发。
    private bool _hasFrameObservation;
    private FrameObservationToken _frameObservationToken;
    private TimelinePhaseState _frameObservationPhaseState;
    private TimelineDowntimeForecast _frameObservationForecast;
    private bool _frameTicked;
    private FrameObservationToken _frameTickedToken;
    private readonly TimelineDowntimeForecaster _downtimeForecaster = new();
    private TimelineSchedule? _schedule;
    private TimelineEarlyPolicyDeclaration[] _earlyPolicies = [];
    private TimelineEarlyPolicyDiagnostic[] _earlyPolicyDiagnostics = [];

    /// <summary>当前阶段状态机快照。</summary>
    public TimelinePhaseState PhaseState => _phaseTracker.CurrentState;

    /// <summary>宿主时间轴层对下一停手窗的预测快照；未启用或无预测时为默认值。</summary>
    public TimelineDowntimeForecast DowntimeForecast { get; private set; }

    /// <summary>本帧是否发生了真实的阶段切换（不含首次进战进入初始阶段）。</summary>
    public bool PhaseTransitionedThisTick { get; private set; }

    /// <summary>通过装载期静态校验、当前启用的早期阶段策略（输入仅阶段/时间窗/槽位/感知对象）。</summary>
    public IReadOnlyList<TimelineEarlyPolicyDeclaration> EarlyPolicies => _earlyPolicies;

    /// <summary>早期阶段策略的装载期/运行期诊断；Reason 非 None 表示该声明被拒绝或已停用。</summary>
    public IReadOnlyList<TimelineEarlyPolicyDiagnostic> EarlyPolicyDiagnostics => _earlyPolicyDiagnostics;

    /// <summary>运行期停用某条早期策略：从启用列表移除并追加一条 <see cref="TimelineEarlyPolicyRejectionReason.RuntimeFailure"/> 诊断。</summary>
    internal void DisableEarlyPolicy(string policyId, string message)
    {
        if (string.IsNullOrEmpty(policyId) || _earlyPolicies.Length == 0)
            return;

        var index = -1;
        for (var i = 0; i < _earlyPolicies.Length; i++)
        {
            if (string.Equals(_earlyPolicies[i].Id, policyId, StringComparison.Ordinal))
            {
                index = i;
                break;
            }
        }
        if (index < 0)
            return;

        var remaining = new TimelineEarlyPolicyDeclaration[_earlyPolicies.Length - 1];
        for (var i = 0; i < index; i++)
            remaining[i] = _earlyPolicies[i];
        for (var i = index + 1; i < _earlyPolicies.Length; i++)
            remaining[i - 1] = _earlyPolicies[i];
        _earlyPolicies = remaining;

        var previous = _earlyPolicyDiagnostics;
        var diagnostics = new TimelineEarlyPolicyDiagnostic[previous.Length + 1];
        Array.Copy(previous, diagnostics, previous.Length);
        diagnostics[previous.Length] = new TimelineEarlyPolicyDiagnostic(
            policyId,
            TimelineEarlyPolicyRejectionReason.RuntimeFailure,
            message ?? "Runtime failure; early policy disabled.");
        _earlyPolicyDiagnostics = diagnostics;
    }

    /// <summary>向内部阶段追踪器投递台词文本线索，供 <see cref="TimelinePhaseTriggerKind.VoiceLine"/> 匹配。</summary>
    public void NotifyVoiceLine(string text) => _phaseTracker.NotifyVoiceLine(text);

    /// <summary>仅限调试或模拟器使用的手动阶段跳转，同时复位目标阶段监听状态并结算阶段绑定租约。</summary>
    public bool TryDebugJumpToPhase(string phaseId, long nowMs, long entryOffsetMs = 0)
    {
        if (!_hasPublication || !_hasPhaseGraph)
            return false;

        var exitedPhaseId = _lastEffectivePhaseId;
        if (!_phaseTracker.TryJumpToPhase(phaseId, nowMs, entryOffsetMs))
            return false;

        var phaseState = _phaseTracker.CurrentState;
        _hasFrameObservation = false;
        if (_hadCombatPhaseEntry && exitedPhaseId is not null)
            EmitPhaseExitWatchExpirations(exitedPhaseId);
        _downtimeForecaster.Reset();
        DowntimeForecast = default;

        _running = true;
        _combatStarted = true;
        _hadCombatPhaseEntry = true;
        _lastEffectivePhaseId = phaseState.PhaseId;
        _lastObservedTransitionCount = phaseState.TransitionCount;
        PhaseTransitionedThisTick = true;

        var effectivePhaseId = phaseState.PhaseId ?? string.Empty;
        ResetPhaseVisitState(effectivePhaseId, resetWildcardPrevCondition: false);
        ResetEncounterSensorVisitState(effectivePhaseId, resetWildcardPrevCondition: false);
        UpdateDynamicHoldLease(nowMs, phaseState.TransitionCount);
        return true;
    }

    /// <summary>当前 run 的标志与整数只读镜像视图（供 <see cref="RotationFactStore"/> 与诊断读取）。</summary>
    public IReadOnlyDictionary<string, TimelineValue> Variables => _variableValues;

    /// <summary>当前 run 的 generation：随 <see cref="ResetRun"/> 递增，供 <see cref="RotationFactStore"/> 隔离跨战斗命名事实。</summary>
    public long RunGeneration => _runGeneration;

    /// <summary>本解释器专属的单局跨阶段黑板读写面（随 <see cref="RunGeneration"/> 变更原子清空）。</summary>
    public ITimelineBlackboard Blackboard => _blackboard;

    /// <summary>本解释器专属的单局跨阶段黑板只读视图（供职业时间轴脚本消费）。</summary>
    public ITimelineBlackboardRead BlackboardReadView => _blackboard;

    /// <summary>本帧是否存在由脚本/时间轴持有的爆发暂缓（动态 <c>HoldBurst</c> 租约或静态阶段禁止爆发窗）。</summary>
    public bool ScopeHoldsBurst { get; private set; }

    /// <summary>本帧按实时阶段状态机与动态暂缓结算的爆发窗口状态。</summary>
    public TimelineBurstState BurstState { get; private set; } = TimelineBurstState.Empty;

    /// <summary>本场成功等到新动作确认的次数。</summary>
    public int Confirmations { get; private set; }

    /// <summary>本场因超时退出的确认或动态爆发暂缓次数，不计入成功确认。</summary>
    public int ScopeTimeouts { get; private set; }

    /// <summary>
    /// 本场因阶段代次（<see cref="TimelinePhaseState.TransitionCount"/>）变化而提前结束的 phaseBound 确认或爆发暂缓次数。
    /// 与 <see cref="ScopeTimeouts"/> 分开计数：同一个绑定只会落入其中一种终态。
    /// </summary>
    public int PhaseBoundScopeExits { get; private set; }

    /// <summary>显式命令带 <c>.Confirm</c> 但在收到确认之前超时的次数。</summary>
    public int UnconfirmedCommands { get; private set; }

    /// <summary>
    /// 本场确认等待的起点已被执行历史截断覆盖、查不到确认也无法证明其未发生的次数。
    /// 不计入成功确认，也不计入普通未确认；同一次等待之后拿到可证明的确认时撤销本计数。
    /// </summary>
    public int UndecidableConfirmations { get; private set; }

    /// <summary>当前挂起的确认槽位数（诊断与测试用）。</summary>
    internal int PendingConfirmations => CountActiveConfirms();

    /// <summary>原子发布一份时间轴（校验所有者、容量、结构与阶段绑定合法性；失败时完整保留上一份发布）。</summary>
    public TimelineRejectionReason Publish(TimelinePublication publication, PackageSessionKey currentSessionKey)
    {
        ArgumentNullException.ThrowIfNull(publication);

        if (publication.OwnerSessionKey != currentSessionKey)
            return TimelineRejectionReason.StaleOwner;

        var schedule = publication.Schedule;
        var hasPhaseGraph = schedule?.PhaseGraph is not null;
        var jobPlan = publication.JobPlan;
        var encounterPlan = publication.EncounterPlan;
        // 可选静态阶段策略的装载期校验：非法声明只停用该策略并记录原因，不拒绝整份时间轴。
        ValidateEarlyPolicies(schedule, out var earlyPolicies, out var earlyPolicyDiagnostics);

        TimelineCompiledEncounterSensor[] compiledSensors = [];
        Dictionary<string, int[]> phaseSensorBuckets;
        int[] wildcardSensors;
        TimelineDeclaredVariable[] encounterVariables = [];
        TimelineDeclaredFlag[] encounterFlags = [];
        TimelineDeclaredInt[] encounterInts = [];

        if (encounterPlan is not null)
        {
            if (encounterPlan.Sensors.Count > _watchCapacity
                || encounterPlan.Variables.Count + encounterPlan.Flags.Count + encounterPlan.Ints.Count > _stateCapacity)
            {
                return TimelineRejectionReason.CapacityExceeded;
            }

            if (!ValidateEncounterStateDeclarations(encounterPlan.Variables, encounterPlan.Flags, encounterPlan.Ints))
                return TimelineRejectionReason.InvalidValue;

            compiledSensors = new TimelineCompiledEncounterSensor[encounterPlan.Sensors.Count];
            for (var i = 0; i < encounterPlan.Sensors.Count; i++)
            {
                var sensor = encounterPlan.Sensors[i];
                if (!ValidateEncounterSensor(sensor))
                    return TimelineRejectionReason.InvalidValue;
                compiledSensors[i] = sensor;
            }

            phaseSensorBuckets = BuildPhaseIndexBuckets(compiledSensors, static s => s.PhaseId, schedule?.PhaseGraph, out wildcardSensors);
            encounterVariables = encounterPlan.Variables.ToArray();
            encounterFlags = encounterPlan.Flags.ToArray();
            encounterInts = encounterPlan.Ints.ToArray();
        }
        else
        {
            phaseSensorBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
            wildcardSensors = [];
        }

        if (jobPlan is null)
        {
            var emptyScheduleBurstSpans = PaintScheduleBurstSpans(schedule?.BurstWindows);
            _hasPublication = true;
            _hasPhaseGraph = hasPhaseGraph;
            _watches = [];
            _mitigationCoveredEvents = null;
            _prebuiltActions = [];
            _prebuiltNodeIds = [];
            _phaseWatchBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
            _wildcardWatchIndices = [];
            _countdownWatchIndices = [];
            _pullInitWatchIndices = [];
            _phaseBurstSpans = new Dictionary<string, TimelineBurstWindow[]>(StringComparer.Ordinal);
            _wildcardBurstSpans = [];
            _scheduleBurstSpans = emptyScheduleBurstSpans;
            _hasPhaseBurstWindows = false;
            _hasAnyAllowedBurstWindows = HasAllowedSpan(emptyScheduleBurstSpans);
            _phaseNextAllowedLookahead = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
            _flags = [];
            _ints = [];
            _watchCompletedThisVisit = [];
            _watchPrevConditionMet = [];
            _watchMatchCountThisVisit = [];
            _watchPollingActive = [];
            _watchRetryFireLogged = [];
            _watchRetryArmedNowMs = [];
            _watchRetryArmedWatermark = [];
            _watchRetryArmedTransitionCount = [];
            _encounterSensors = compiledSensors;
            _phaseEncounterSensorBuckets = phaseSensorBuckets;
            _wildcardEncounterSensorIndices = wildcardSensors;
            _encounterVariables = encounterVariables;
            _encounterFlags = encounterFlags;
            _encounterInts = encounterInts;
            _sensorCompletedThisVisit = compiledSensors.Length > 0 ? new bool[compiledSensors.Length] : [];
            _sensorPrevConditionMet = compiledSensors.Length > 0 ? new bool[compiledSensors.Length] : [];
            _sensorMatchCountThisVisit = compiledSensors.Length > 0 ? new int[compiledSensors.Length] : [];
            _dispatched = new TimelineTriggerAction[_actionCapacity];
            _dispatchedNodeIds = new string?[_actionCapacity];
            _dispatchedWatchIndices = new int[_actionCapacity];
            _ownerSessionKey = currentSessionKey;
            _schedule = schedule;
            _earlyPolicies = earlyPolicies;
            _earlyPolicyDiagnostics = earlyPolicyDiagnostics;
            _phaseTracker.SetGraph(schedule?.PhaseGraph);
            ResetRun("publish");
            return TimelineRejectionReason.None;
        }

        if (jobPlan.Watches.Count > _watchCapacity
            || jobPlan.Flags.Count + jobPlan.Ints.Count > _stateCapacity)
        {
            return TimelineRejectionReason.CapacityExceeded;
        }

        var actionWatchCount = 0;
        for (var i = 0; i < jobPlan.Watches.Count; i++)
        {
            if (jobPlan.Watches[i].ActionKind is TimelineWatchActionKind.Command
                or TimelineWatchActionKind.Mutation
                or TimelineWatchActionKind.Hotkey)
            {
                actionWatchCount++;
            }
        }
        if (actionWatchCount > _actionCapacity)
            return TimelineRejectionReason.CapacityExceeded;

        if (!ValidateStateDeclarations(jobPlan.Flags, jobPlan.Ints))
            return TimelineRejectionReason.InvalidValue;

        if (!ValidateBurstWindows(jobPlan.PhaseBurstWindows))
            return TimelineRejectionReason.InvalidValue;

        var compiledWatches = new TimelineCompiledWatch[jobPlan.Watches.Count];
        var prebuiltActions = new TimelineTriggerAction?[jobPlan.Watches.Count];
        var prebuiltNodeIds = new string?[jobPlan.Watches.Count];
        for (var i = 0; i < jobPlan.Watches.Count; i++)
        {
            var w = jobPlan.Watches[i];
            if (!ValidateWatch(w, hasPhaseGraph))
                return TimelineRejectionReason.InvalidValue;

            compiledWatches[i] = w;
            prebuiltActions[i] = BuildPrebuiltAction(w);
            prebuiltNodeIds[i] = BuildWatchId(w);
        }

        var phaseWatchBuckets = BuildJobWatchBuckets(
            compiledWatches,
            schedule?.PhaseGraph,
            out var wildcardWatches,
            out var countdownWatches,
            out var pullInitWatches);
        var hasPhaseBursts = jobPlan.PhaseBurstWindows.Count > 0;
        TimelineBurstWindow[] wildcardBurstSpans;
        Dictionary<string, TimelineBurstWindow[]> phaseBurstSpans;
        if (hasPhaseBursts)
        {
            phaseBurstSpans = BuildPhaseBurstSpans(jobPlan.PhaseBurstWindows, out wildcardBurstSpans);
        }
        else
        {
            phaseBurstSpans = new Dictionary<string, TimelineBurstWindow[]>(StringComparer.Ordinal);
            wildcardBurstSpans = [];
        }
        var scheduleBurstSpans = hasPhaseBursts ? [] : PaintScheduleBurstSpans(schedule?.BurstWindows);
        var hasAnyAllowed = hasPhaseBursts
            ? (HasAllowedSpan(wildcardBurstSpans) || HasAnyAllowedPhaseSpan(phaseBurstSpans))
            : HasAllowedSpan(scheduleBurstSpans);
        var lookahead = hasPhaseBursts
            ? BuildPhaseNextAllowedLookahead(schedule?.PhaseGraph, phaseBurstSpans, wildcardBurstSpans)
            : new Dictionary<string, (long, long)>(StringComparer.Ordinal);

        // 所有校验与预编译均已通过：执行原子切换。
        _hasPublication = true;
        _hasPhaseGraph = hasPhaseGraph;
        _watches = compiledWatches;
        _mitigationCoveredEvents = BuildMitigationCoveredEvents(compiledWatches);
        _prebuiltActions = prebuiltActions;
        _prebuiltNodeIds = prebuiltNodeIds;
        _phaseWatchBuckets = phaseWatchBuckets;
        _wildcardWatchIndices = wildcardWatches;
        _countdownWatchIndices = countdownWatches;
        _pullInitWatchIndices = pullInitWatches;
        _phaseBurstSpans = phaseBurstSpans;
        _wildcardBurstSpans = wildcardBurstSpans;
        _scheduleBurstSpans = scheduleBurstSpans;
        _hasPhaseBurstWindows = hasPhaseBursts;
        _hasAnyAllowedBurstWindows = hasAnyAllowed;
        _phaseNextAllowedLookahead = lookahead;
        _flags = jobPlan.Flags.ToArray();
        _ints = jobPlan.Ints.ToArray();
        _watchCompletedThisVisit = new bool[compiledWatches.Length];
        _watchPrevConditionMet = new bool[compiledWatches.Length];
        _watchMatchCountThisVisit = new int[compiledWatches.Length];
        _watchPollingActive = new bool[compiledWatches.Length];
        _watchRetryFireLogged = new bool[compiledWatches.Length];
        _watchRetryArmedNowMs = new long[compiledWatches.Length];
        _watchRetryArmedWatermark = new long[compiledWatches.Length];
        _watchRetryArmedTransitionCount = new int[compiledWatches.Length];
        _encounterSensors = compiledSensors;
        _phaseEncounterSensorBuckets = phaseSensorBuckets;
        _wildcardEncounterSensorIndices = wildcardSensors;
        _encounterVariables = encounterVariables;
        _encounterFlags = encounterFlags;
        _encounterInts = encounterInts;
        _sensorCompletedThisVisit = compiledSensors.Length > 0 ? new bool[compiledSensors.Length] : [];
        _sensorPrevConditionMet = compiledSensors.Length > 0 ? new bool[compiledSensors.Length] : [];
        _sensorMatchCountThisVisit = compiledSensors.Length > 0 ? new int[compiledSensors.Length] : [];
        _dispatched = new TimelineTriggerAction[_actionCapacity];
        _dispatchedNodeIds = new string?[_actionCapacity];
        _dispatchedWatchIndices = new int[_actionCapacity];
        _ownerSessionKey = currentSessionKey;
        _schedule = schedule;
        _earlyPolicies = earlyPolicies;
        _earlyPolicyDiagnostics = earlyPolicyDiagnostics;
        _phaseTracker.SetGraph(schedule?.PhaseGraph);
        ResetRun("publish");
        return TimelineRejectionReason.None;
    }

    /// <summary>卸载当前已发布的时间轴计划与状态，并通过 <see cref="ResetRun"/> 复位运行态与 generation。</summary>
    public void Clear()
    {
        _hasPublication = false;
        _hasPhaseGraph = false;
        _watches = [];
        _mitigationCoveredEvents = null;
        _prebuiltActions = [];
        _prebuiltNodeIds = [];
        _phaseWatchBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
        _wildcardWatchIndices = [];
        _countdownWatchIndices = [];
        _pullInitWatchIndices = [];
        _phaseBurstSpans = new Dictionary<string, TimelineBurstWindow[]>(StringComparer.Ordinal);
        _wildcardBurstSpans = [];
        _scheduleBurstSpans = [];
        _hasPhaseBurstWindows = false;
        _hasAnyAllowedBurstWindows = false;
        _phaseNextAllowedLookahead = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        _flags = [];
        _ints = [];
        _watchCompletedThisVisit = [];
        _watchPrevConditionMet = [];
        _watchMatchCountThisVisit = [];
        _watchPollingActive = [];
        _watchRetryFireLogged = [];
        _watchRetryArmedNowMs = [];
        _watchRetryArmedWatermark = [];
        _watchRetryArmedTransitionCount = [];
        _encounterSensors = [];
        _phaseEncounterSensorBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
        _wildcardEncounterSensorIndices = [];
        _encounterVariables = [];
        _encounterFlags = [];
        _encounterInts = [];
        _sensorCompletedThisVisit = [];
        _sensorPrevConditionMet = [];
        _sensorMatchCountThisVisit = [];
        _dispatched = [];
        _dispatchedNodeIds = [];
        _dispatchedWatchIndices = [];
        _ownerSessionKey = default;
        _schedule = null;
        _earlyPolicies = [];
        _earlyPolicyDiagnostics = [];
        _frameTicked = false;
        _frameTickedToken = default;
        _phaseTracker.SetGraph(null);
        ResetRun("clear");
    }

    /// <summary>设置暂停。暂停期间不推进，恢复后也不重放错过的窗口或事件。</summary>
    public void SetPaused(bool paused) => _paused = paused;

    /// <summary>
    /// 在主帧消费者（如 Trust、选敌、机制感知）之前推进本次有效更新唯一的一次阶段/HP 观测，
    /// 产出同一份 <c>(run, transitionCount, phaseId, forecast)</c> 供选前读取；随后的 <see cref="Tick"/> 只消费该观测，
    /// 不重复推进阶段状态机、不重复喂同批事件、不先清空共享预报，也不派发任何时间轴命令或开关。
    /// </summary>
    internal bool TryPreAdvancePhase(
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost,
        out TimelinePhaseState phaseState,
        out TimelineDowntimeForecast forecast)
    {
        phaseState = _phaseTracker.CurrentState;
        forecast = DowntimeForecast;
        if (!_hasPublication || !_hasPhaseGraph)
            return false;

        if (frame.Encounter.InCombat != true)
        {
            _hasFrameObservation = false;
            phaseState = _phaseTracker.CurrentState;
            forecast = DowntimeForecast;
            return true;
        }

        // 暂停（含用户暂停、死亡、过图、未启用）不推进、不采集 HP 样本；恢复时不重放错过的窗口。
        if (_paused)
            return false;

        var token = MakeFrameObservationToken(in frame);
        if (_hasFrameObservation && token == _frameObservationToken)
        {
            phaseState = _frameObservationPhaseState;
            forecast = _frameObservationForecast;
            return true;
        }

        PhaseTransitionedThisTick = false;
        PrepareCombatObservation(in frame);
        ObservePhaseAndForecast(in frame, encounterSensorHost, token, out phaseState, out forecast);
        return true;
    }

    /// <summary>本次更新的观测标识：同一 Update 作用域共用；无作用域（直接单元调用）按采样时刻与会话去重。</summary>
    private readonly record struct FrameObservationToken(long UpdateSeq, long SampledAtMs, ulong SessionId);

    private static FrameObservationToken MakeFrameObservationToken(in CombatFrame frame)
        => new(FrameworkUpdateScope.Current?.Sequence ?? 0L, frame.Header.SampledAtMs, frame.Header.RuntimeSessionId);

    private void PrepareCombatObservation(in CombatFrame frame)
    {
        // 换运行时会话（换号 / 宿主重启）等于换一场：旧 run 的状态与标志/整数全部作废。
        if (_running && frame.Header.RuntimeSessionId != _lastRuntimeSessionId)
            ResetRun("session_changed");
        _lastRuntimeSessionId = frame.Header.RuntimeSessionId;
        _running = true;
    }

    /// <summary>
    /// 一次有效更新的阶段与 HP 观测：先求值当前阶段感知器（非入段边沿），再推进阶段状态机并推导停手预报。
    /// 同一帧观测结果同时用于选前快照与后置监听；不触发任何命令/热键/开关派发。
    /// </summary>
    private void ObservePhaseAndForecast(
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost,
        FrameObservationToken token,
        out TimelinePhaseState phaseState,
        out TimelineDowntimeForecast forecast)
    {
        encounterSensorHost?.AttachBlackboard(_blackboard);
        encounterSensorHost?.SyncRun(_runGeneration, _variableValues);
        var prePhaseState = _phaseTracker.CurrentState;
        encounterSensorHost?.BeginFrame(in frame, prePhaseState, _variableValues);
        try
        {
            if (_hadCombatPhaseEntry)
            {
                var preEffectivePhaseId = prePhaseState.PhaseId ?? string.Empty;
                EvaluateEncounterSensors(
                    preEffectivePhaseId,
                    in frame,
                    includeOnPhaseEnter: false,
                    includeNonEnter: true,
                    encounterSensorHost);
            }

            phaseState = _phaseTracker.Tick(in frame, _variableValues);
        }
        finally
        {
            // 立即闭合感知帧，避免暂停/脱战/跳帧提前返回而导致 _inFrame 悬挂。
            encounterSensorHost?.EndFrame();
        }

        forecast = _downtimeForecaster.Observe(in frame, _schedule, phaseState);
        if (_hadCombatPhaseEntry && _hasPhaseGraph && phaseState.TransitionCount != _lastObservedTransitionCount)
            PhaseTransitionedThisTick = true;

        _hasFrameObservation = true;
        _frameObservationToken = token;
        _frameObservationPhaseState = phaseState;
        _frameObservationForecast = forecast;
    }

    /// <summary>
    /// 推进一帧。战斗相关（在战斗中或倒计时进行中）时自动启动；脱战或会话切换时自动复位。
    /// </summary>
    public void Tick(
        in CombatFrame frame,
        ITimelineFactSource? facts = null,
        TimelineScriptHost? scriptHost = null,
        EncounterSensorHost? encounterSensorHost = null)
    {
        _frameCastStartedBuilt = false;
        if (!_hasPublication)
            return;

        var token = MakeFrameObservationToken(in frame);
        // 同一次 Update（或同帧直接调用）重复 Tick 幂等：不重复推进状态机、不继续轮询或重派零偏移监听。
        if (_frameTicked && token == _frameTickedToken)
            return;

        if (!IsCombatRelevant(in frame))
        {
            _frameTicked = true;
            _frameTickedToken = token;
            PhaseTransitionedThisTick = false;
            _hasFrameObservation = false;
            if (_running)
            {
                ResetRun("out_of_combat");
                scriptHost?.AttachBlackboard(_blackboard);
                encounterSensorHost?.AttachBlackboard(_blackboard);
                scriptHost?.SyncRun(_runGeneration);
                encounterSensorHost?.SyncRun(_runGeneration, _variableValues);
            }
            _downtimeForecaster.Reset();
            DowntimeForecast = default;
            return;
        }

        // 暂停期间不推进阶段、不采集 HP 样本、不派发；恢复后不重放错过的窗口或事件。
        if (_paused)
            return;

        _frameTicked = true;
        _frameTickedToken = token;

        // 换运行时会话（换号 / 宿主重启）等于换一场：旧 run 的状态与标志/整数全部作废。
        PrepareCombatObservation(in frame);

        scriptHost?.AttachBlackboard(_blackboard);
        encounterSensorHost?.AttachBlackboard(_blackboard);
        scriptHost?.SyncRun(_runGeneration);
        encounterSensorHost?.SyncRun(_runGeneration, _variableValues);

        var nowMs = frame.Header.SampledAtMs;
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_combatStarted)
        {
            _combatStarted = true;
            _combatStartMs = nowMs;
        }

        if (!inCombat)
        {
            // 倒计时前导阶段：仅评估 OnPullInit 与 OnCountdown，绝不推进 EncounterPhaseTracker 战斗时钟。
            if (frame.Encounter.CountdownRemainingMs is >= 0 and var countdownMs)
            {
                if (_lastCountdownRemainingMs is { } prevCountdown
                    && countdownMs > prevCountdown + CountdownRestartJumpThresholdMs)
                {
                    ResetCountdownVisitState();
                }
                _lastCountdownRemainingMs = countdownMs;

                var prePullPhaseState = _phaseTracker.CurrentState;
                UpdateDynamicHoldLease(nowMs, prePullPhaseState.TransitionCount);
                UpdatePendingConfirmations(in frame, nowMs, prePullPhaseState.TransitionCount);

                scriptHost?.BeginFrame(in frame, prePullPhaseState, facts, _variableValues);

                for (var i = 0; i < _pullInitWatchIndices.Length; i++)
                    EvaluatePullInitWatch(_pullInitWatchIndices[i], in frame, nowMs, prePullPhaseState.TransitionCount, scriptHost);

                for (var i = 0; i < _countdownWatchIndices.Length; i++)
                    EvaluateCountdownWatch(_countdownWatchIndices[i], countdownMs, in frame, nowMs, prePullPhaseState.TransitionCount, scriptHost);

                if (scriptHost is not null && scriptHost.TryConsumePendingBurstHold(out var preHold, out var preMaxMs, out var prePhaseBound))
                {
                    if (preHold)
                        ArmDynamicHold(nowMs, preMaxMs, prePhaseBound, prePullPhaseState.TransitionCount);
                    else
                        _dynamicHoldActive = false;
                }

                scriptHost?.EndFrame();
            }

            BurstState = TimelineBurstState.Empty;
            ScopeHoldsBurst = _dynamicHoldActive;
            _downtimeForecaster.Reset();
            DowntimeForecast = default;
            return;
        }

        _lastCountdownRemainingMs = null;

        TimelinePhaseState phaseState;
        TimelineDowntimeForecast forecast;
        var sensorFrameOpen = false;
        if (_hasFrameObservation && token == _frameObservationToken)
        {
            // 预推进已产出本次更新唯一观测：这里只消费，不重复推进/喂事件，也不先清空共享预报。
            _hasFrameObservation = false;
            phaseState = _frameObservationPhaseState;
            forecast = _frameObservationForecast;
        }
        else
        {
            _hasFrameObservation = false;
            if (!_hasPhaseGraph)
            {
                // 无阶段图（global）沿用原路径：不推进阶段图，仅评估感知器与停手预报。
                encounterSensorHost?.BeginFrame(in frame, _phaseTracker.CurrentState, _variableValues);
                sensorFrameOpen = true;
                PhaseTransitionedThisTick = false;
                phaseState = _phaseTracker.Tick(in frame, _variableValues);
                forecast = _downtimeForecaster.Observe(in frame, _schedule, phaseState);
            }
            else
            {
                PhaseTransitionedThisTick = false;
                ObservePhaseAndForecast(in frame, encounterSensorHost, token, out phaseState, out forecast);
            }
        }
        var effectivePhaseId = _hasPhaseGraph ? (phaseState.PhaseId ?? string.Empty) : "global";
        var phaseElapsedMs = _hasPhaseGraph
            ? phaseState.PhaseElapsedMs
            : Math.Max(0L, nowMs - _combatStartMs);
        DowntimeForecast = forecast;

        // 1. 阶段进入 / 重入切换时复位当前阶段监听项与感知器的单次访问状态，并触发 OnPhaseEnter 感知器。
        try
        {
            var phaseEntered = !_hadCombatPhaseEntry
                || (_hasPhaseGraph && phaseState.TransitionCount != _lastObservedTransitionCount);
            if (phaseEntered)
            {
                var isInitialCombatEntry = !_hadCombatPhaseEntry;
                if (!isInitialCombatEntry)
                {
                    PhaseTransitionedThisTick = true;
                    if (_lastEffectivePhaseId is { } exitedPhaseId)
                        EmitPhaseExitWatchExpirations(exitedPhaseId);
                }
                _hadCombatPhaseEntry = true;
                _lastEffectivePhaseId = effectivePhaseId;
                _lastObservedTransitionCount = phaseState.TransitionCount;
                ResetPhaseVisitState(effectivePhaseId, resetWildcardPrevCondition: isInitialCombatEntry);
                ResetEncounterSensorVisitState(effectivePhaseId, resetWildcardPrevCondition: isInitialCombatEntry);

                if (!sensorFrameOpen && encounterSensorHost is not null)
                {
                    encounterSensorHost.BeginFrame(in frame, phaseState, _variableValues);
                    sensorFrameOpen = true;
                }
                else
                {
                    encounterSensorHost?.UpdatePhaseState(phaseState);
                }

                EvaluateEncounterSensors(
                    effectivePhaseId,
                    in frame,
                    includeOnPhaseEnter: true,
                    includeNonEnter: isInitialCombatEntry,
                    encounterSensorHost);
            }
        }
        finally
        {
            if (sensorFrameOpen)
                encounterSensorHost?.EndFrame();
        }

        // 2. 在评估新触发之前先结算在途动态爆发暂缓与命令确认（阶段边界优先于超时判定）。
        UpdateDynamicHoldLease(nowMs, phaseState.TransitionCount);
        UpdatePendingConfirmations(in frame, nowMs, phaseState.TransitionCount);

        // 3. 战斗中评估静态阶段爆发窗与监听项。
        var staticPhaseHold = false;
        {
            var combatElapsedMs = frame.Encounter.CombatElapsedMs is { } elapsed
                ? Math.Max(0L, elapsed)
                : Math.Max(0L, nowMs - _combatStartMs);
            EvaluateStaticBurst(
                effectivePhaseId,
                phaseElapsedMs,
                combatElapsedMs,
                out staticPhaseHold,
                out var staticPolicy,
                out var windowRemainingMs,
                out var nextWindowInMs,
                out var windowElapsedMs);

            scriptHost?.BeginFrame(in frame, phaseState, facts, _variableValues);

            // 若无倒计时直接进战，确保 OnPullInit 在进战首帧执行一次（已在倒计时触发过则跳过）。
            for (var i = 0; i < _pullInitWatchIndices.Length; i++)
                EvaluatePullInitWatch(_pullInitWatchIndices[i], in frame, nowMs, phaseState.TransitionCount, scriptHost);

            var watchIndices = ResolvePhaseWatchIndices(effectivePhaseId);
            for (var i = 0; i < watchIndices.Length; i++)
            {
                var idx = watchIndices[i];
                EvaluateWatch(idx, effectivePhaseId, in frame, nowMs, phaseElapsedMs, phaseState.TransitionCount, scriptHost);
            }

            RefreshBossCastCache(in frame);

            if (scriptHost is not null && scriptHost.TryConsumePendingBurstHold(out var hold, out var maxDurationMs, out var phaseBound))
            {
                if (hold)
                    ArmDynamicHold(nowMs, maxDurationMs, phaseBound, phaseState.TransitionCount);
                else
                    _dynamicHoldActive = false;
            }

            scriptHost?.EndFrame();

            if (_dynamicHoldActive)
            {
                var holdRemaining = _dynamicHoldDeadlineMs > nowMs ? _dynamicHoldDeadlineMs - nowMs : 0L;
                var effectiveNextIn = staticPolicy == TimelineBurstPolicy.Allowed && holdRemaining > 0
                    ? (holdRemaining < windowRemainingMs ? holdRemaining : Math.Max(holdRemaining, nextWindowInMs))
                    : nextWindowInMs;
                BurstState = new TimelineBurstState(
                    _hasAnyAllowedBurstWindows,
                    TimelineBurstPolicy.Forbidden,
                    0L,
                    effectiveNextIn,
                    null);
            }
            else if (_hasAnyAllowedBurstWindows || staticPolicy != TimelineBurstPolicy.Unspecified)
            {
                BurstState = new TimelineBurstState(
                    _hasAnyAllowedBurstWindows,
                    staticPolicy,
                    windowRemainingMs,
                    staticPolicy == TimelineBurstPolicy.Allowed ? 0L : nextWindowInMs,
                    windowElapsedMs);
            }
            else
            {
                BurstState = TimelineBurstState.Empty;
            }
        }

        ScopeHoldsBurst = _dynamicHoldActive || staticPhaseHold;
    }

    /// <summary>取走本帧派发的动作。返回的 span 只在本次调用到下一次调用之间有效。</summary>
    public ReadOnlySpan<TimelineTriggerAction> DrainDispatched()
    {
        var result = _dispatched.AsSpan(0, _dispatchedCount);
        _dispatchedCount = 0;
        return result;
    }

    internal string? GetDispatchedNodeId(int index)
        => (uint)index < (uint)_dispatchedNodeIds.Length ? _dispatchedNodeIds[index] : null;

    /// <summary>返回本帧第 <paramref name="index"/> 条已派发动作对应的监听下标（越界返回 -1），供 <see cref="ReportDispatchedCommandResult"/> 回报受理结果。</summary>
    public int GetDispatchedWatchIndex(int index)
        => (uint)index < (uint)_dispatchedWatchIndices.Length ? _dispatchedWatchIndices[index] : -1;

    /// <summary>
    /// 向解释器回报本帧已派发命名命令的受理结果：
    /// 窗口型监听（<see cref="TimelineWatchKind.Mechanic"/> / <see cref="TimelineWatchKind.PhaseTime"/>）与
    /// <c>RetryUntilWindowEnd</c> 统一延迟至受理（<paramref name="accepted"/> 为 true）后才挂载 <c>Confirm</c> 槽位，
    /// 派发被拒时仅留在窗口内逐帧重试而不刷 <c>job.confirm</c> 创建/取消日志。
    /// </summary>
    public void ReportDispatchedCommandResult(int watchIndex, bool accepted)
    {
        if ((uint)watchIndex >= (uint)_watches.Length)
            return;

        var watch = _watches[watchIndex];
        if (watch.ActionKind != TimelineWatchActionKind.Command)
            return;

        var isWindowedWatch = watch.Kind is TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime;
        if (!accepted)
        {
            if (isWindowedWatch)
                _watchCompletedThisVisit[watchIndex] = false;
            return;
        }

        if (!watch.RetryUntilWindowEnd && !isWindowedWatch)
            return;

        _watchCompletedThisVisit[watchIndex] = true;
        if (watch.ConfirmActionKey is { } confirmKey)
        {
            ArmPendingConfirmation(
                watchIndex,
                watch.CommandName,
                new ActionCatalogKey(confirmKey),
                _watchRetryArmedNowMs[watchIndex],
                SaturatingAdd(_watchRetryArmedNowMs[watchIndex], watch.ConfirmTimeoutMs),
                _watchRetryArmedWatermark[watchIndex],
                watch.ConfirmPhaseBound,
                _watchRetryArmedTransitionCount[watchIndex]);
        }
    }

    /// <summary>
    /// 该机制事件是否已由当前职业时间轴脚本的 <c>mit.*</c> 命名命令监听接管（且监听未限定队内位置）。
    /// 接管按机制事件粒度判定：脚本为该事件配置任一 <c>mit.*</c> 命令后整个事件都归脚本排布（团伤与死刑通道同理），
    /// 宿主自动减伤据此避让、不再补其它技能；未接管的机制仍走自动减伤兜底。
    /// </summary>
    public bool IsMitigationCoveredEvent(string? phaseId, string eventId)
        => phaseId is { Length: > 0 }
           && eventId.Length > 0
           && _mitigationCoveredEvents is { } coveredByPhase
           && coveredByPhase.TryGetValue(phaseId, out var coveredEvents)
           && coveredEvents.Contains(eventId);

    private static Dictionary<string, HashSet<string>>? BuildMitigationCoveredEvents(TimelineCompiledWatch[] watches)
    {
        Dictionary<string, HashSet<string>>? coveredByPhase = null;
        for (var i = 0; i < watches.Length; i++)
        {
            var watch = watches[i];
            if (watch.Kind != TimelineWatchKind.Mechanic
                || watch.ActionKind != TimelineWatchActionKind.Command
                || watch.AllowedPositions != PartyPositionMask.All
                || watch.CommandName is not { } commandName
                || !commandName.StartsWith("mit.", StringComparison.Ordinal)
                || watch.ResolvedEventId is not { Length: > 0 } eventId)
            {
                continue;
            }

            var phaseId = watch.ResolvedPhaseId is { Length: > 0 } resolvedPhase ? resolvedPhase : watch.PhaseId;
            if (string.IsNullOrEmpty(phaseId) || phaseId == "*")
                continue;

            coveredByPhase ??= new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
            if (!coveredByPhase.TryGetValue(phaseId, out var coveredEvents))
            {
                coveredEvents = new HashSet<string>(StringComparer.Ordinal);
                coveredByPhase.Add(phaseId, coveredEvents);
            }
            coveredEvents.Add(eventId);
        }

        return coveredByPhase;
    }

    private static bool IsCombatRelevant(in CombatFrame frame) =>
        frame.Encounter.InCombat == true || frame.Encounter.CountdownRemainingMs is >= 0;

    private void ResetCountdownVisitState()
    {
        for (var i = 0; i < _countdownWatchIndices.Length; i++)
        {
            var idx = _countdownWatchIndices[i];
            _watchCompletedThisVisit[idx] = false;
            _watchMatchCountThisVisit[idx] = 0;
            _watchPollingActive[idx] = false;
            _watchRetryFireLogged[idx] = false;
            _watchPrevConditionMet[idx] = false;
        }
        for (var i = 0; i < _pullInitWatchIndices.Length; i++)
        {
            var idx = _pullInitWatchIndices[i];
            _watchCompletedThisVisit[idx] = false;
            _watchMatchCountThisVisit[idx] = 0;
            _watchPollingActive[idx] = false;
            _watchRetryFireLogged[idx] = false;
            _watchPrevConditionMet[idx] = false;
        }
    }

    private void ResetPhaseVisitState(string effectivePhaseId, bool resetWildcardPrevCondition)
    {
        var watchIndices = ResolvePhaseWatchIndices(effectivePhaseId);
        for (var i = 0; i < watchIndices.Length; i++)
        {
            var idx = watchIndices[i];
            _watchCompletedThisVisit[idx] = false;
            _watchMatchCountThisVisit[idx] = 0;
            _watchPollingActive[idx] = false;
            _watchRetryFireLogged[idx] = false;
            if ((_watches[idx].PhaseId != "*" && _watches[idx].PhaseId.Length > 0) || resetWildcardPrevCondition)
                _watchPrevConditionMet[idx] = false;
        }
    }

    private void ResetEncounterSensorVisitState(string effectivePhaseId, bool resetWildcardPrevCondition)
    {
        var sensorIndices = ResolvePhaseEncounterSensorIndices(effectivePhaseId);
        for (var i = 0; i < sensorIndices.Length; i++)
        {
            var idx = sensorIndices[i];
            _sensorCompletedThisVisit[idx] = false;
            _sensorMatchCountThisVisit[idx] = 0;
            if (_encounterSensors[idx].PhaseId != "*" || resetWildcardPrevCondition)
                _sensorPrevConditionMet[idx] = false;
        }
    }

    private int[] ResolvePhaseWatchIndices(string effectivePhaseId)
    {
        if (!string.IsNullOrEmpty(effectivePhaseId)
            && _phaseWatchBuckets.TryGetValue(effectivePhaseId, out var bucket))
        {
            return bucket;
        }

        return _wildcardWatchIndices;
    }

    private int[] ResolvePhaseEncounterSensorIndices(string effectivePhaseId)
    {
        if (!string.IsNullOrEmpty(effectivePhaseId)
            && _phaseEncounterSensorBuckets.TryGetValue(effectivePhaseId, out var bucket))
        {
            return bucket;
        }

        return _wildcardEncounterSensorIndices;
    }


    private void ResetRun(string reason = "reset")
    {
        var prevPhaseId = _phaseTracker.CurrentState.PhaseId;
        var prevTransitionCount = _lastObservedTransitionCount;
        _runGeneration++;
        _blackboard.Reset(_runGeneration);
        ScopeHoldsBurst = false;
        BurstState = TimelineBurstState.Empty;
        _downtimeForecaster.Reset();
        DowntimeForecast = default;
        Confirmations = ScopeTimeouts = PhaseBoundScopeExits = UnconfirmedCommands = UndecidableConfirmations = 0;
        _running = false;
        _combatStarted = false;
        _combatStartMs = 0;
        _hadCombatPhaseEntry = false;
        _lastEffectivePhaseId = null;
        _lastObservedTransitionCount = 0;
        _lastCountdownRemainingMs = null;
        PhaseTransitionedThisTick = false;
        _dispatchedCount = 0;
        _dynamicHoldActive = false;
        _dynamicHoldDeadlineMs = 0;
        _dynamicHoldPhaseBound = false;
        _dynamicHoldEntryTransitionCount = 0;

        Array.Clear(_pendingConfirms);
        _prevBossCasts.Clear();
        _currBossCasts.Clear();
        _frameCastStarted.Clear();
        _frameCastStartedBuilt = false;
        _hasFrameObservation = false;
        _frameObservationToken = default;
        _frameObservationPhaseState = default;
        _frameObservationForecast = default;
        _phaseTracker.Reset();

        if (_watchCompletedThisVisit.Length > 0)
            Array.Clear(_watchCompletedThisVisit);
        if (_watchPrevConditionMet.Length > 0)
            Array.Clear(_watchPrevConditionMet);
        if (_watchMatchCountThisVisit.Length > 0)
            Array.Clear(_watchMatchCountThisVisit);
        if (_watchPollingActive.Length > 0)
            Array.Clear(_watchPollingActive);
        if (_watchRetryFireLogged.Length > 0)
            Array.Clear(_watchRetryFireLogged);
        if (_sensorCompletedThisVisit.Length > 0)
            Array.Clear(_sensorCompletedThisVisit);
        if (_sensorPrevConditionMet.Length > 0)
            Array.Clear(_sensorPrevConditionMet);
        if (_sensorMatchCountThisVisit.Length > 0)
            Array.Clear(_sensorMatchCountThisVisit);

        _variableValues.Clear();
        for (var i = 0; i < _encounterFlags.Length; i++)
            _variableValues[_encounterFlags[i].Name] = TimelineValue.FromBool(_encounterFlags[i].DefaultValue);
        for (var i = 0; i < _encounterInts.Length; i++)
            _variableValues[_encounterInts[i].Name] = TimelineValue.FromInt64(_encounterInts[i].DefaultValue);
        for (var i = 0; i < _encounterVariables.Length; i++)
            _variableValues[_encounterVariables[i].Name] = TimelineValue.FromUtf8String(_encounterVariables[i].DefaultValue);
        for (var i = 0; i < _flags.Length; i++)
            _variableValues[_flags[i].Name] = TimelineValue.FromBool(_flags[i].DefaultValue);
        for (var i = 0; i < _ints.Length; i++)
            _variableValues[_ints[i].Name] = TimelineValue.FromInt64(_ints[i].DefaultValue);

        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Job,
                "job.run_reset",
                nameof(TimelineInterpreter),
                null,
                CombatLog.Field("runGeneration", _runGeneration),
                CombatLog.Field("reason", reason),
                prevPhaseId is null ? CombatLog.FieldNull("prevPhaseId") : CombatLog.Field("prevPhaseId", prevPhaseId),
                CombatLog.Field("prevTransitionCount", (long)prevTransitionCount));
        }
    }


    private struct PendingConfirmSlot
    {
        public bool Active;
        public int WatchIndex;
        public string? CommandName;
        public ActionCatalogKey ActionKey;
        public long StartedAtMs;
        public long DeadlineMs;
        public long Watermark;
        public bool PhaseBound;
        public int EntryTransitionCount;
        public bool UndecidableReported;
    }
}
