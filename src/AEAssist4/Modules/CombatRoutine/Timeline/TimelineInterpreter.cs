using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Timeline.Scripting;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 阶段感知职业时间轴执行引擎：
/// 发布时将 <see cref="TimelineCompiledJobPlan"/> 按阶段分桶预编译为扁平数组，
/// 稳态 <see cref="Tick"/> 零托管堆分配；战斗相关时启动，脱战或切换会话自动复位。
/// </summary>
[Service]
public sealed class TimelineInterpreter(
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

    // 派发缓冲：按 _actionCapacity 预分配，计数消费。
    private TimelineTriggerAction[] _dispatched = [];
    private string?[] _dispatchedNodeIds = [];
    private int _dispatchedCount;

    // 声明标志/整数镜像（供 RotationFactStore.TryGet、EncounterPhaseTracker 与诊断读取）。
    private readonly Dictionary<string, TimelineValue> _variableValues = new(StringComparer.Ordinal);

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

    // 动态 HoldBurst 租约状态。
    private bool _dynamicHoldActive;
    private long _dynamicHoldDeadlineMs;
    private bool _dynamicHoldPhaseBound;
    private int _dynamicHoldEntryTransitionCount;

    private readonly EncounterPhaseTracker _phaseTracker = new();

    /// <summary>当前阶段状态机快照。</summary>
    public TimelinePhaseState PhaseState => _phaseTracker.CurrentState;

    /// <summary>向内部阶段追踪器投递台词文本线索，供 <see cref="TimelinePhaseTriggerKind.VoiceLine"/> 匹配。</summary>
    public void NotifyVoiceLine(string text) => _phaseTracker.NotifyVoiceLine(text);

    /// <summary>当前 run 的标志与整数只读镜像视图（供 <see cref="RotationFactStore"/> 与诊断读取）。</summary>
    public IReadOnlyDictionary<string, TimelineValue> Variables => _variableValues;

    /// <summary>当前 run 的 generation：随 <see cref="ResetRun"/> 递增，供 <see cref="RotationFactStore"/> 隔离跨战斗命名事实。</summary>
    public long RunGeneration => _runGeneration;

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
            _prebuiltActions = [];
            _prebuiltNodeIds = [];
            _phaseWatchBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
            _wildcardWatchIndices = [];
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
            _ownerSessionKey = currentSessionKey;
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

        var phaseWatchBuckets = BuildPhaseIndexBuckets(compiledWatches, static w => w.PhaseId, schedule?.PhaseGraph, out var wildcardWatches);
        var hasPhaseBursts = jobPlan.PhaseBurstWindows.Count > 0;
        TimelineBurstWindow[] wildcardBurstSpans;
        Dictionary<string, TimelineBurstWindow[]> phaseBurstSpans;
        if (hasPhaseBursts)
        {
            phaseBurstSpans = BuildPhaseBurstSpans(jobPlan.PhaseBurstWindows, schedule?.PhaseGraph, out wildcardBurstSpans);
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
        _prebuiltActions = prebuiltActions;
        _prebuiltNodeIds = prebuiltNodeIds;
        _phaseWatchBuckets = phaseWatchBuckets;
        _wildcardWatchIndices = wildcardWatches;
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
        _ownerSessionKey = currentSessionKey;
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
        _prebuiltActions = [];
        _prebuiltNodeIds = [];
        _phaseWatchBuckets = new Dictionary<string, int[]>(StringComparer.Ordinal);
        _wildcardWatchIndices = [];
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
        _ownerSessionKey = default;
        _phaseTracker.SetGraph(null);
        ResetRun("clear");
    }

    /// <summary>设置暂停。暂停期间不推进，恢复后也不重放错过的窗口或事件。</summary>
    public void SetPaused(bool paused) => _paused = paused;

    /// <summary>
    /// 推进一帧。战斗相关（在战斗中或倒计时进行中）时自动启动；脱战或会话切换时自动复位。
    /// </summary>
    public void Tick(
        in CombatFrame frame,
        ITimelineFactSource? facts = null,
        TimelineScriptHost? scriptHost = null,
        EncounterSensorHost? encounterSensorHost = null)
    {
        if (!_hasPublication)
            return;

        if (!IsCombatRelevant(in frame))
        {
            if (_running)
            {
                ResetRun("out_of_combat");
                scriptHost?.SyncRun(_runGeneration);
                encounterSensorHost?.SyncRun(_runGeneration, _variableValues);
            }
            return;
        }

        if (_paused)
            return;

        // 换运行时会话（换号 / 宿主重启）等于换一场：旧 run 的状态与标志/整数全部作废。
        if (_running && frame.Header.RuntimeSessionId != _lastRuntimeSessionId)
            ResetRun("session_changed");
        _lastRuntimeSessionId = frame.Header.RuntimeSessionId;
        _running = true;

        scriptHost?.SyncRun(_runGeneration);
        encounterSensorHost?.SyncRun(_runGeneration, _variableValues);

        var nowMs = frame.Header.SampledAtMs;
        var inCombat = frame.Encounter.InCombat == true;
        if (inCombat && !_combatStarted)
        {
            _combatStarted = true;
            _combatStartMs = nowMs;
        }

        if (inCombat)
        {
            var prePhaseState = _phaseTracker.CurrentState;
            encounterSensorHost?.BeginFrame(in frame, prePhaseState, _variableValues);

            if (_hadCombatPhaseEntry)
            {
                var preEffectivePhaseId = _hasPhaseGraph ? (prePhaseState.PhaseId ?? string.Empty) : "global";
                EvaluateEncounterSensors(
                    preEffectivePhaseId,
                    in frame,
                    includeOnPhaseEnter: false,
                    includeNonEnter: true,
                    encounterSensorHost);
            }
        }

        var phaseState = _phaseTracker.Tick(in frame, _variableValues);
        var effectivePhaseId = _hasPhaseGraph ? (phaseState.PhaseId ?? string.Empty) : "global";
        var phaseElapsedMs = _hasPhaseGraph
            ? phaseState.PhaseElapsedMs
            : (inCombat ? Math.Max(0L, nowMs - _combatStartMs) : 0L);

        // 1. 阶段进入 / 重入切换时复位当前阶段监听项与感知器的单次访问状态，并触发 OnPhaseEnter 感知器。
        if (inCombat)
        {
            var phaseEntered = !_hadCombatPhaseEntry
                || (_hasPhaseGraph && phaseState.TransitionCount != _lastObservedTransitionCount);
            if (phaseEntered)
            {
                var isInitialCombatEntry = !_hadCombatPhaseEntry;
                if (!isInitialCombatEntry && _lastEffectivePhaseId is { } exitedPhaseId)
                    EmitPhaseExitWatchExpirations(exitedPhaseId);
                _hadCombatPhaseEntry = true;
                _lastEffectivePhaseId = effectivePhaseId;
                _lastObservedTransitionCount = phaseState.TransitionCount;
                ResetPhaseVisitState(effectivePhaseId, resetWildcardPrevCondition: isInitialCombatEntry);
                ResetEncounterSensorVisitState(effectivePhaseId, resetWildcardPrevCondition: isInitialCombatEntry);

                encounterSensorHost?.UpdatePhaseState(phaseState);
                EvaluateEncounterSensors(
                    effectivePhaseId,
                    in frame,
                    includeOnPhaseEnter: true,
                    includeNonEnter: isInitialCombatEntry,
                    encounterSensorHost);
            }

            encounterSensorHost?.EndFrame();
        }

        // 2. 在评估新触发之前先结算在途动态爆发暂缓与命令确认（阶段边界优先于超时判定）。
        UpdateDynamicHoldLease(nowMs, phaseState.TransitionCount);
        UpdatePendingConfirmations(in frame, nowMs, phaseState.TransitionCount);

        // 3. 战斗中评估静态阶段爆发窗与监听项。
        var staticPhaseHold = false;
        if (inCombat)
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
                var effectiveNextIn = staticPolicy == TimelineBurstPolicy.Allowed && _dynamicHoldDeadlineMs > nowMs
                    ? Math.Min(nextWindowInMs, _dynamicHoldDeadlineMs - nowMs < windowRemainingMs ? _dynamicHoldDeadlineMs - nowMs : nextWindowInMs)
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
        else
        {
            BurstState = TimelineBurstState.Empty;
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

    private static bool IsCombatRelevant(in CombatFrame frame) =>
        frame.Encounter.InCombat == true || frame.Encounter.CountdownRemainingMs is not null;

    private void ResetPhaseVisitState(string effectivePhaseId, bool resetWildcardPrevCondition)
    {
        var watchIndices = ResolvePhaseWatchIndices(effectivePhaseId);
        for (var i = 0; i < watchIndices.Length; i++)
        {
            var idx = watchIndices[i];
            _watchCompletedThisVisit[idx] = false;
            _watchMatchCountThisVisit[idx] = 0;
            _watchPollingActive[idx] = false;
            if (_watches[idx].PhaseId != "*" || resetWildcardPrevCondition)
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

    private void EvaluateEncounterSensors(
        string effectivePhaseId,
        in CombatFrame frame,
        bool includeOnPhaseEnter,
        bool includeNonEnter,
        EncounterSensorHost? encounterSensorHost)
    {
        var sensorIndices = ResolvePhaseEncounterSensorIndices(effectivePhaseId);
        for (var i = 0; i < sensorIndices.Length; i++)
        {
            var idx = sensorIndices[i];
            var sensor = _encounterSensors[idx];
            if (sensor.Kind == TimelineWatchKind.PhaseEnter)
            {
                if (!includeOnPhaseEnter || _sensorCompletedThisVisit[idx])
                    continue;

                _sensorCompletedThisVisit[idx] = true;
                ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                continue;
            }

            if (!includeNonEnter)
                continue;

            EvaluateNonEnterEncounterSensor(idx, sensor, effectivePhaseId, in frame, encounterSensorHost);
        }
    }

    private void EvaluateNonEnterEncounterSensor(
        int idx,
        TimelineCompiledEncounterSensor sensor,
        string effectivePhaseId,
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost)
    {
        switch (sensor.Kind)
        {
            case TimelineWatchKind.PhaseFrame:
                ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;

            case TimelineWatchKind.StatusApplied:
            {
                var currMet = HasScopedStatus(in frame, sensor.StatusScope, sensor.StatusId, sensor.MinStacks, sensor.MinRemainingMs);
                var prevMet = _sensorPrevConditionMet[idx];
                _sensorPrevConditionMet[idx] = currMet;

                var edge = (!prevMet && currMet) || HasStatusAppliedEvent(in frame, sensor.StatusScope, sensor.StatusId, sensor.MinStacks);
                if (edge)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }

            case TimelineWatchKind.BossCast:
            {
                var matches = CountBossCastMatches(in frame, sensor.CastActionId, sensor.CastStage);
                var triggered = false;
                if (sensor.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_sensorCompletedThisVisit[idx] && matches > 0)
                {
                    _sensorMatchCountThisVisit[idx] += matches;
                    if (_sensorMatchCountThisVisit[idx] >= sensor.Occurrence)
                    {
                        _sensorCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (triggered)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }

            case TimelineWatchKind.CombatEvent:
            {
                var matches = CountCombatEventMatches(in frame, sensor.EventKind, sensor.CombatEventActionId, sensor.ActorDataId);
                var triggered = false;
                if (sensor.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_sensorCompletedThisVisit[idx] && matches > 0)
                {
                    _sensorMatchCountThisVisit[idx] += matches;
                    if (_sensorMatchCountThisVisit[idx] >= sensor.Occurrence)
                    {
                        _sensorCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (triggered)
                    ExecuteEncounterSensorAction(sensor, effectivePhaseId, in frame, encounterSensorHost);
                return;
            }
        }
    }

    private void ExecuteEncounterSensorAction(
        TimelineCompiledEncounterSensor sensor,
        string effectivePhaseId,
        in CombatFrame frame,
        EncounterSensorHost? encounterSensorHost)
    {
        if (CombatLog.IsActive)
        {
            var level = sensor.Kind == TimelineWatchKind.PhaseFrame ? CombatLogLevel.Debug : CombatLogLevel.Info;
            CombatLog.Write(
                level,
                CombatLogCategory.Enc,
                "enc.sensor.watch",
                nameof(TimelineInterpreter),
                null,
                CombatLog.Field("watchKind", sensor.Kind.ToString()),
                CombatLog.Field("watchId", FormatSensorId(sensor)),
                CombatLog.Field("phaseId", effectivePhaseId),
                CombatLog.Field("detail", FormatSensorDetail(sensor)));
        }

        switch (sensor.ActionKind)
        {
            case TimelineEncounterSensorActionKind.SetVariable:
                if (sensor.VariableName is { } varName && sensor.VariableValue is { } varValue)
                {
                    var oldVal = _variableValues.TryGetValue(varName, out var prevTv) ? prevTv.Utf8String : null;
                    _variableValues[varName] = TimelineValue.FromUtf8String(varValue);
                    if (encounterSensorHost is not null)
                    {
                        encounterSensorHost.ApplyDeclarativeVariable(varName, varValue);
                    }
                    else if (!string.Equals(oldVal, varValue, StringComparison.Ordinal) && CombatLog.IsActive)
                    {
                        CombatLog.Info(
                            CombatLogCategory.Enc,
                            "enc.sensor.var",
                            nameof(TimelineInterpreter),
                            null,
                            CombatLog.Field("key", varName),
                            oldVal is null ? CombatLog.FieldNull("oldVal") : CombatLog.Field("oldVal", oldVal),
                            CombatLog.Field("newVal", varValue),
                            CombatLog.Field("kind", "variable"),
                            CombatLog.Field("source", "declarative"));
                    }
                }
                return;

            case TimelineEncounterSensorActionKind.Observe:
                if (encounterSensorHost is not null && sensor.ObserveCallback is { } cb)
                    encounterSensorHost.InvokeObserve(cb, in frame);
                return;
        }
    }

    private void EvaluateStaticBurst(
        string effectivePhaseId,
        long phaseElapsedMs,
        long combatElapsedMs,
        out bool staticHold,
        out TimelineBurstPolicy policy,
        out long windowRemainingMs,
        out long nextWindowInMs,
        out long? windowElapsedMs)
    {
        TimelineBurstWindow[] spans;
        long evalTime;
        if (_hasPhaseBurstWindows)
        {
            spans = !string.IsNullOrEmpty(effectivePhaseId) && _phaseBurstSpans.TryGetValue(effectivePhaseId, out var bucket)
                ? bucket
                : _wildcardBurstSpans;
            evalTime = phaseElapsedMs;
        }
        else
        {
            spans = _scheduleBurstSpans;
            evalTime = combatElapsedMs;
        }

        staticHold = false;
        policy = _hasAnyAllowedBurstWindows ? TimelineBurstPolicy.Forbidden : TimelineBurstPolicy.Unspecified;
        windowRemainingMs = 0L;
        windowElapsedMs = null;
        nextWindowInMs = long.MaxValue;

        var foundFuture = false;
        for (var i = 0; i < spans.Length; i++)
        {
            var span = spans[i];
            if (evalTime >= span.StartMs && evalTime < span.EndMs)
            {
                if (span.Mode == TimelineBurstMode.Forbidden)
                {
                    staticHold = true;
                    policy = TimelineBurstPolicy.Forbidden;
                }
                else
                {
                    policy = TimelineBurstPolicy.Allowed;
                    windowRemainingMs = Math.Max(1L, span.EndMs - evalTime);
                    windowElapsedMs = Math.Max(0L, evalTime - span.StartMs);
                }
            }
            else if (!foundFuture && span.Mode == TimelineBurstMode.Allowed && span.StartMs > evalTime)
            {
                nextWindowInMs = span.StartMs - evalTime;
                foundFuture = true;
            }
        }

        if (!foundFuture
            && _hasPhaseBurstWindows
            && !string.IsNullOrEmpty(effectivePhaseId)
            && _phaseNextAllowedLookahead.TryGetValue(effectivePhaseId, out var lookahead))
        {
            nextWindowInMs = Math.Max(0L, lookahead.ExpectedDurationMs - evalTime) + lookahead.NextPhaseAllowedOffsetMs;
        }
    }

    private void EvaluateWatch(
        int idx,
        string effectivePhaseId,
        in CombatFrame frame,
        long nowMs,
        long phaseElapsedMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        var watch = _watches[idx];

        switch (watch.Kind)
        {
            case TimelineWatchKind.Mechanic:
            {
                if (_watchCompletedThisVisit[idx])
                    return;

                var startMs = watch.TriggerOffsetMs!.Value;
                var endMs = startMs + watch.WindowMs;
                if (phaseElapsedMs < startMs)
                    return;

                if (phaseElapsedMs >= endMs)
                {
                    _watchCompletedThisVisit[idx] = true;
                    _watchPollingActive[idx] = false;
                    EmitWatchExpire(idx, watch, effectivePhaseId, "window_elapsed");
                    return;
                }

                if (watch.ActionKind != TimelineWatchActionKind.Poll)
                    EmitWatchFire(idx, watch, effectivePhaseId);
                else if (!_watchPollingActive[idx])
                {
                    _watchPollingActive[idx] = true;
                    EmitWatchFire(idx, watch, effectivePhaseId);
                }

                if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                {
                    _watchCompletedThisVisit[idx] = true;
                    if (watch.ActionKind == TimelineWatchActionKind.Poll)
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                return;
            }

            case TimelineWatchKind.PhaseTime:
            {
                if (_watchCompletedThisVisit[idx])
                    return;

                var startMs = watch.OffsetMs;
                var endMs = startMs + watch.WindowMs;
                if (phaseElapsedMs < startMs)
                    return;

                if (phaseElapsedMs >= endMs)
                {
                    _watchCompletedThisVisit[idx] = true;
                    _watchPollingActive[idx] = false;
                    EmitWatchExpire(idx, watch, effectivePhaseId, "window_elapsed");
                    return;
                }

                if (watch.ActionKind != TimelineWatchActionKind.Poll)
                    EmitWatchFire(idx, watch, effectivePhaseId);
                else if (!_watchPollingActive[idx])
                {
                    _watchPollingActive[idx] = true;
                    EmitWatchFire(idx, watch, effectivePhaseId);
                }

                if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                {
                    _watchCompletedThisVisit[idx] = true;
                    if (watch.ActionKind == TimelineWatchActionKind.Poll)
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                return;
            }

            case TimelineWatchKind.PhaseEnter:
            {
                if (_watchCompletedThisVisit[idx])
                    return;

                if (watch.ActionKind != TimelineWatchActionKind.Poll)
                    EmitWatchFire(idx, watch, effectivePhaseId);
                else if (!_watchPollingActive[idx])
                {
                    _watchPollingActive[idx] = true;
                    EmitWatchFire(idx, watch, effectivePhaseId);
                }

                if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                {
                    _watchCompletedThisVisit[idx] = true;
                    if (watch.ActionKind == TimelineWatchActionKind.Poll)
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                return;
            }

            case TimelineWatchKind.PhaseFrame:
            {
                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (_watchCompletedThisVisit[idx])
                        return;
                    if (!_watchPollingActive[idx])
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchCompletedThisVisit[idx] = true;
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }

            case TimelineWatchKind.StatusApplied:
            {
                var currMet = HasScopedStatus(in frame, watch.StatusScope, watch.StatusId, watch.MinStacks, watch.MinRemainingMs);
                var prevMet = _watchPrevConditionMet[idx];
                _watchPrevConditionMet[idx] = currMet;

                var edge = (!prevMet && currMet) || HasStatusAppliedEvent(in frame, watch.StatusScope, watch.StatusId, watch.MinStacks);
                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (edge)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                    else if (prevMet && !currMet && !_watchPollingActive[idx])
                    {
                        EmitWatchExpire(idx, watch, effectivePhaseId, "status_lost");
                    }
                }
                else if (edge)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                else if (prevMet && !currMet)
                {
                    EmitWatchExpire(idx, watch, effectivePhaseId, "status_lost");
                }
                return;
            }

            case TimelineWatchKind.BossCast:
            {
                var matches = CountBossCastMatches(in frame, watch.CastActionId, watch.CastStage);
                var triggered = false;
                if (watch.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_watchCompletedThisVisit[idx] && matches > 0)
                {
                    _watchMatchCountThisVisit[idx] += matches;
                    if (_watchMatchCountThisVisit[idx] >= watch.Occurrence)
                    {
                        _watchCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (triggered)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else if (triggered)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }

            case TimelineWatchKind.CombatEvent:
            {
                var matches = CountCombatEventMatches(in frame, watch.EventKind, watch.CombatEventActionId, watch.ActorDataId);
                var triggered = false;
                if (watch.Occurrence == 0)
                {
                    triggered = matches > 0;
                }
                else if (!_watchCompletedThisVisit[idx] && matches > 0)
                {
                    _watchMatchCountThisVisit[idx] += matches;
                    if (_watchMatchCountThisVisit[idx] >= watch.Occurrence)
                    {
                        _watchCompletedThisVisit[idx] = true;
                        triggered = true;
                    }
                }

                if (watch.ActionKind == TimelineWatchActionKind.Poll)
                {
                    if (triggered)
                    {
                        _watchPollingActive[idx] = true;
                        EmitWatchFire(idx, watch, effectivePhaseId);
                    }
                    if (_watchPollingActive[idx] && ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost))
                    {
                        _watchPollingActive[idx] = false;
                        EmitWatchExpire(idx, watch, effectivePhaseId, "poll_completed");
                    }
                }
                else if (triggered)
                {
                    EmitWatchFire(idx, watch, effectivePhaseId);
                    ExecuteWatchAction(idx, effectivePhaseId, in frame, nowMs, transitionCount, scriptHost);
                }
                return;
            }
        }
    }

    private bool ExecuteWatchAction(
        int idx,
        string effectivePhaseId,
        in CombatFrame frame,
        long nowMs,
        int transitionCount,
        TimelineScriptHost? scriptHost)
    {
        var watch = _watches[idx];
        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
            case TimelineWatchActionKind.Mutation:
            case TimelineWatchActionKind.Hotkey:
            {
                if (_dispatchedCount < _dispatched.Length && _prebuiltActions[idx] is { } action)
                {
                    _dispatchedNodeIds[_dispatchedCount] = _prebuiltNodeIds[idx];
                    _dispatched[_dispatchedCount++] = action;
                }
                else if (_dispatchedCount >= _dispatched.Length && CombatLog.IsActive)
                {
                    CombatLog.Warning(
                        CombatLogCategory.Job,
                        "job.action.drop",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("target", watch.CommandName ?? watch.MutationKey ?? watch.HotkeyKey ?? string.Empty),
                        CombatLog.Field("reason", "action_capacity_exceeded"),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }

                if (watch.ActionKind == TimelineWatchActionKind.Command && watch.ConfirmActionKey is { } confirmKey)
                {
                    var history = frame.ExecutionHistory.Entries.Span;
                    var watermark = history.IsEmpty ? 0L : history[^1].Sequence;
                    ArmPendingConfirmation(
                        watch.CommandName,
                        new ActionCatalogKey(confirmKey),
                        nowMs,
                        nowMs + watch.ConfirmTimeoutMs,
                        watermark,
                        watch.ConfirmPhaseBound,
                        transitionCount);
                }
                return true;
            }

            case TimelineWatchActionKind.HoldBurst:
                ArmDynamicHold(nowMs, watch.HoldBurstMaxDurationMs, watch.HoldBurstPhaseBound, transitionCount);
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Job,
                        "job.action.dispatch",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("kind", "mutation"),
                        CombatLog.Field("target", "HoldBurst"),
                        CombatLog.Field("value", watch.HoldBurstMaxDurationMs.ToString(CultureInfo.InvariantCulture)),
                        CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }
                return true;

            case TimelineWatchActionKind.ReleaseBurst:
                _dynamicHoldActive = false;
                if (CombatLog.IsActive)
                {
                    CombatLog.Info(
                        CombatLogCategory.Job,
                        "job.action.dispatch",
                        nameof(TimelineInterpreter),
                        null,
                        CombatLog.Field("kind", "mutation"),
                        CombatLog.Field("target", "ReleaseBurst"),
                        CombatLog.Field("value", "false"),
                        CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                        CombatLog.Field("phaseId", effectivePhaseId));
                }
                return true;

            case TimelineWatchActionKind.Run:
                if (scriptHost is not null && watch.ActionCallback is { } cb)
                {
                    scriptHost.InvokeActionCallback(cb, in frame);
                    if (CombatLog.IsActive)
                    {
                        CombatLog.Info(
                            CombatLogCategory.Job,
                            "job.action.dispatch",
                            nameof(TimelineInterpreter),
                            null,
                            CombatLog.Field("kind", "script"),
                            CombatLog.Field("target", cb.Method.Name),
                            CombatLog.Field("value", "Run"),
                            CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                            CombatLog.Field("phaseId", effectivePhaseId));
                    }
                }
                return true;

            case TimelineWatchActionKind.Poll:
                if (scriptHost is not null && watch.PollingCallback is { } pollCb)
                {
                    var done = scriptHost.InvokePollingCallback(pollCb, in frame);
                    if (CombatLog.IsActive)
                    {
                        CombatLog.Write(
                            done ? CombatLogLevel.Info : CombatLogLevel.Debug,
                            CombatLogCategory.Job,
                            "job.action.dispatch",
                            nameof(TimelineInterpreter),
                            null,
                            CombatLog.Field("kind", "script"),
                            CombatLog.Field("target", pollCb.Method.Name),
                            CombatLog.Field("value", done ? "Poll:done" : "Poll:active"),
                            CombatLog.Field("nodeId", _prebuiltNodeIds[idx]),
                            CombatLog.Field("phaseId", effectivePhaseId));
                    }
                    return done;
                }
                return false;

            default:
                return true;
        }
    }

    private void ArmDynamicHold(long nowMs, long maxDurationMs, bool phaseBound, int transitionCount)
    {
        if (maxDurationMs <= 0)
            return;
        _dynamicHoldActive = true;
        _dynamicHoldDeadlineMs = nowMs + maxDurationMs;
        _dynamicHoldPhaseBound = phaseBound;
        _dynamicHoldEntryTransitionCount = transitionCount;
    }

    private void UpdateDynamicHoldLease(long nowMs, int transitionCount)
    {
        if (!_dynamicHoldActive)
            return;

        if (_dynamicHoldPhaseBound && transitionCount != _dynamicHoldEntryTransitionCount)
        {
            _dynamicHoldActive = false;
            PhaseBoundScopeExits++;
            return;
        }

        if (nowMs >= _dynamicHoldDeadlineMs)
        {
            _dynamicHoldActive = false;
            ScopeTimeouts++;
        }
    }

    private void ArmPendingConfirmation(
        string? commandName,
        ActionCatalogKey actionKey,
        long startedAtMs,
        long deadlineMs,
        long watermark,
        bool phaseBound,
        int entryTransitionCount)
    {
        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            if (!_pendingConfirms[i].Active)
            {
                _pendingConfirms[i] = new PendingConfirmSlot
                {
                    Active = true,
                    CommandName = commandName,
                    ActionKey = actionKey,
                    StartedAtMs = startedAtMs,
                    DeadlineMs = deadlineMs,
                    Watermark = watermark,
                    PhaseBound = phaseBound,
                    EntryTransitionCount = entryTransitionCount,
                    UndecidableReported = false,
                };
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "created",
                        commandName,
                        actionKey,
                        CountActiveConfirms(),
                        deadlineMs - startedAtMs);
                }
                return;
            }
        }

        if (CombatLog.IsActive)
        {
            EmitConfirm(
                "cap_reached",
                commandName,
                actionKey,
                _pendingConfirms.Length,
                deadlineMs - startedAtMs,
                CombatLogLevel.Warning,
                "capacity_64_reached");
        }
    }

    private void UpdatePendingConfirmations(in CombatFrame frame, long nowMs, int transitionCount)
    {
        var history = frame.ExecutionHistory.Entries.Span;
        var cutoffMs = frame.ExecutionHistory.CutoffMs;
        var playerId = frame.Player.ObjectId;

        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            ref var slot = ref _pendingConfirms[i];
            if (!slot.Active)
                continue;

            // 阶段边界判定优先于超时判定。
            if (slot.PhaseBound && transitionCount != slot.EntryTransitionCount)
            {
                slot.Active = false;
                PhaseBoundScopeExits++;
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "expired",
                        slot.CommandName,
                        slot.ActionKey,
                        CountActiveConfirms(),
                        nowMs - slot.StartedAtMs,
                        CombatLogLevel.Info,
                        "phase_bound");
                }
                continue;
            }

            switch (QueryConfirmation(history, cutoffMs, slot.ActionKey, playerId, slot.Watermark, slot.StartedAtMs))
            {
                case ConfirmationQuery.Confirmed:
                    if (slot.UndecidableReported)
                    {
                        slot.UndecidableReported = false;
                        UndecidableConfirmations--;
                    }
                    Confirmations++;
                    slot.Active = false;
                    if (CombatLog.IsActive)
                    {
                        EmitConfirm(
                            "confirmed",
                            slot.CommandName,
                            slot.ActionKey,
                            CountActiveConfirms(),
                            nowMs - slot.StartedAtMs);
                    }
                    continue;

                case ConfirmationQuery.Undecidable:
                    if (!slot.UndecidableReported)
                    {
                        slot.UndecidableReported = true;
                        UndecidableConfirmations++;
                    }
                    break;
            }

            if (nowMs >= slot.DeadlineMs)
            {
                ScopeTimeouts++;
                if (!slot.UndecidableReported)
                    UnconfirmedCommands++;
                slot.Active = false;
                if (CombatLog.IsActive)
                {
                    EmitConfirm(
                        "expired",
                        slot.CommandName,
                        slot.ActionKey,
                        CountActiveConfirms(),
                        nowMs - slot.StartedAtMs,
                        CombatLogLevel.Warning,
                        slot.UndecidableReported ? "undecidable_timeout" : "timeout");
                }
            }
        }
    }

    private static bool HasScopedStatus(
        in CombatFrame frame,
        TimelineStatusScope statusScope,
        uint statusId,
        int minStacks,
        long minRemainingMs)
    {
        switch (statusScope)
        {
            case TimelineStatusScope.Player:
                return HasStatusOnTarget(in frame, frame.Player.ObjectId, statusId, minStacks, minRemainingMs);

            case TimelineStatusScope.CurrentTarget:
                return frame.CurrentTarget.ObjectId is { } targetId
                    && targetId != 0
                    && HasStatusOnTarget(in frame, targetId, statusId, minStacks, minRemainingMs);

            case TimelineStatusScope.Boss:
            {
                var entities = frame.Entities.Span;
                for (var i = 0; i < entities.Length; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.IsBoss == true
                        && HasStatusOnTarget(in frame, entity.ObjectId, statusId, minStacks, minRemainingMs))
                    {
                        return true;
                    }
                }
                return false;
            }

            case TimelineStatusScope.AnyParty:
            {
                var playerId = frame.Player.ObjectId;
                if (HasStatusOnTarget(in frame, playerId, statusId, minStacks, minRemainingMs))
                    return true;

                var party = frame.Party.Span;
                for (var i = 0; i < party.Length; i++)
                {
                    var memberId = party[i].ObjectId;
                    if (memberId != 0
                        && memberId != playerId
                        && HasStatusOnTarget(in frame, memberId, statusId, minStacks, minRemainingMs))
                    {
                        return true;
                    }
                }
                return false;
            }

            default:
                return false;
        }
    }

    private static bool HasStatusAppliedEvent(
        in CombatFrame frame,
        TimelineStatusScope statusScope,
        uint statusId,
        int minStacks)
    {
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != CombatEventKind.StatusApplied || ev.ActionId != statusId)
                continue;
            if (minStacks > 1 && ev.AuxiliaryValue < minStacks)
                continue;

            var targetId = ev.TargetObjectId ?? ev.ActorObjectId;
            if (targetId == 0)
                continue;

            if (MatchesStatusScopeTarget(in frame, targetId, statusScope))
                return true;
        }
        return false;
    }

    private static bool MatchesStatusScopeTarget(in CombatFrame frame, ulong targetId, TimelineStatusScope scope)
    {
        switch (scope)
        {
            case TimelineStatusScope.Player:
                return targetId == frame.Player.ObjectId;

            case TimelineStatusScope.CurrentTarget:
                return frame.CurrentTarget.ObjectId is { } currentId && targetId == currentId;

            case TimelineStatusScope.Boss:
                return FrameQuery.TryFindEntity(frame, targetId, out var boss) && boss.IsBoss == true;

            case TimelineStatusScope.AnyParty:
            {
                if (targetId == frame.Player.ObjectId)
                    return true;
                var party = frame.Party.Span;
                for (var i = 0; i < party.Length; i++)
                {
                    if (party[i].ObjectId == targetId)
                        return true;
                }
                return false;
            }

            default:
                return false;
        }
    }

    private static bool HasStatusOnTarget(
        in CombatFrame frame,
        ulong targetObjectId,
        uint statusId,
        int minStacks,
        long minRemainingMs)
    {
        if (targetObjectId == 0 || statusId == 0)
            return false;

        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, targetObjectId, statusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;

                ref readonly var status = ref statuses[current];
                if (MatchesStatusThresholds(in status, minStacks, minRemainingMs))
                    return true;
            }
            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
            return false;

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == targetObjectId
                && status.StatusId == statusId
                && MatchesStatusThresholds(in status, minStacks, minRemainingMs))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesStatusThresholds(in StatusSnapshot status, int minStacks, long minRemainingMs)
    {
        if (minStacks > 1)
        {
            var stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
            if (stacks < (uint)minStacks)
                return false;
        }

        if (minRemainingMs > 0 && (status.RemainingMs is not { } rem || rem < minRemainingMs))
            return false;

        return true;
    }

    private int CountBossCastMatches(in CombatFrame frame, uint castActionId, TimelineCastStage castStage)
    {
        var events = frame.Events.Events.Span;
        if (castStage == TimelineCastStage.Finish)
        {
            var finished = 0;
            for (var i = 0; i < events.Length; i++)
            {
                ref readonly var ev = ref events[i];
                if (ev.Kind == CombatEventKind.CastFinished
                    && ev.ActionId == castActionId
                    && IsBossActor(in frame, ev.ActorObjectId))
                {
                    finished++;
                }
            }
            return finished;
        }

        var observed = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted
                && ev.ActionId == castActionId
                && IsBossActor(in frame, ev.ActorObjectId))
            {
                observed++;
            }
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsBoss != true || entity.IsCasting != true || entity.CastActionId != castActionId)
                continue;
            if (_prevBossCasts.Contains((entity.ObjectId, castActionId)))
                continue;

            var seenInEvents = false;
            for (var e = 0; e < events.Length; e++)
            {
                ref readonly var ev = ref events[e];
                if (ev.Kind == CombatEventKind.CastStarted
                    && ev.ActorObjectId == entity.ObjectId
                    && ev.ActionId == castActionId)
                {
                    seenInEvents = true;
                    break;
                }
            }

            if (!seenInEvents)
                observed++;
        }

        return observed;
    }

    private static bool IsBossActor(in CombatFrame frame, ulong actorObjectId)
    {
        if (FrameQuery.TryFindEntity(frame, actorObjectId, out var entity))
            return entity.IsBoss == true;

        return frame.Entities.IsEmpty;
    }

    private static int CountCombatEventMatches(
        in CombatFrame frame,
        CombatEventKind eventKind,
        uint combatEventActionId,
        uint? actorDataId)
    {
        var events = frame.Events.Events.Span;
        var count = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind != eventKind)
                continue;
            if (combatEventActionId != 0 && ev.ActionId != combatEventActionId)
                continue;
            if (actorDataId is { } dataId)
            {
                if (!FrameQuery.TryFindEntity(frame, ev.ActorObjectId, out var actor) || actor.DataId != dataId)
                    continue;
            }
            count++;
        }
        return count;
    }

    private void RefreshBossCastCache(in CombatFrame frame)
    {
        _currBossCasts.Clear();
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.IsBoss == true && entity.IsCasting == true && entity.CastActionId is { } actionId)
                _currBossCasts.Add((entity.ObjectId, actionId));
        }

        (_prevBossCasts, _currBossCasts) = (_currBossCasts, _prevBossCasts);
    }

    // 一次等待窗口的查询结论：能证明发生、确定还没发生、或证据被截断而无法判定。
    private enum ConfirmationQuery : byte { NotConfirmed, Confirmed, Undecidable }

    private static ConfirmationQuery QueryConfirmation(ReadOnlySpan<ExecutionHistoryEntry> entries, long cutoffMs,
        ActionCatalogKey key, ulong actor, long watermark, long enteredAtMs) =>
        HasConfirmed(entries, key, actor, watermark, enteredAtMs)
            ? ConfirmationQuery.Confirmed
            : IsWindowTruncated(cutoffMs, enteredAtMs) ? ConfirmationQuery.Undecidable : ConfirmationQuery.NotConfirmed;

    private static bool IsWindowTruncated(long cutoffMs, long enteredAtMs) => cutoffMs > 0 && cutoffMs >= enteredAtMs;

    private static bool HasConfirmed(ReadOnlySpan<ExecutionHistoryEntry> entries, ActionCatalogKey key,
        ulong actor, long watermark, long enteredAtMs)
    {
        for (var i = entries.Length - 1; i >= 0 && entries[i].Sequence > watermark; i--)
        {
            ref readonly var terminal = ref entries[i];
            if (terminal.State != ExecutionHistoryState.Confirmed || terminal.ActionKey != key || terminal.ActorObjectId != actor)
                continue;
            for (var j = i - 1; j >= 0 && entries[j].Sequence > watermark; j--)
            {
                ref readonly var start = ref entries[j];
                if (start.State == ExecutionHistoryState.Submitted && start.AttemptId == terminal.AttemptId
                    && start.ActorObjectId == actor && start.ActionKey == key && start.OccurredAtMs >= enteredAtMs)
                    return true;
            }
        }
        return false;
    }

    private void ResetRun(string reason = "reset")
    {
        var prevPhaseId = _phaseTracker.CurrentState.PhaseId;
        var prevTransitionCount = _lastObservedTransitionCount;
        _runGeneration++;
        ScopeHoldsBurst = false;
        BurstState = TimelineBurstState.Empty;
        Confirmations = ScopeTimeouts = PhaseBoundScopeExits = UnconfirmedCommands = UndecidableConfirmations = 0;
        _running = false;
        _combatStarted = false;
        _combatStartMs = 0;
        _hadCombatPhaseEntry = false;
        _lastEffectivePhaseId = null;
        _lastObservedTransitionCount = 0;
        _dispatchedCount = 0;
        _dynamicHoldActive = false;
        _dynamicHoldDeadlineMs = 0;
        _dynamicHoldPhaseBound = false;
        _dynamicHoldEntryTransitionCount = 0;

        Array.Clear(_pendingConfirms);
        _prevBossCasts.Clear();
        _currBossCasts.Clear();
        _phaseTracker.Reset();

        if (_watchCompletedThisVisit.Length > 0)
            Array.Clear(_watchCompletedThisVisit);
        if (_watchPrevConditionMet.Length > 0)
            Array.Clear(_watchPrevConditionMet);
        if (_watchMatchCountThisVisit.Length > 0)
            Array.Clear(_watchMatchCountThisVisit);
        if (_watchPollingActive.Length > 0)
            Array.Clear(_watchPollingActive);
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

    private static bool ValidateEncounterStateDeclarations(
        IReadOnlyList<TimelineDeclaredVariable> variables,
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints)
    {
        var seen = new HashSet<string>(variables.Count + flags.Count + ints.Count, StringComparer.Ordinal);
        for (var i = 0; i < variables.Count; i++)
        {
            var v = variables[i];
            if (string.IsNullOrWhiteSpace(v.Name)
                || !seen.Add(v.Name)
                || string.IsNullOrWhiteSpace(v.DefaultValue))
            {
                return false;
            }

            var hasDefaultInAllowed = false;
            for (var a = 0; a < v.AllowedValues.Count; a++)
            {
                if (string.IsNullOrWhiteSpace(v.AllowedValues[a]))
                    return false;
                if (string.Equals(v.AllowedValues[a], v.DefaultValue, StringComparison.Ordinal))
                    hasDefaultInAllowed = true;
            }
            if (!hasDefaultInAllowed)
                return false;
        }
        for (var i = 0; i < flags.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(flags[i].Name) || !seen.Add(flags[i].Name))
                return false;
        }
        for (var i = 0; i < ints.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(ints[i].Name) || !seen.Add(ints[i].Name))
                return false;
        }
        return true;
    }

    private static bool ValidateEncounterSensor(TimelineCompiledEncounterSensor sensor)
    {
        if (string.IsNullOrWhiteSpace(sensor.PhaseId)
            || !Enum.IsDefined(sensor.Kind)
            || !Enum.IsDefined(sensor.ActionKind))
        {
            return false;
        }

        switch (sensor.Kind)
        {
            case TimelineWatchKind.PhaseEnter:
            case TimelineWatchKind.PhaseFrame:
                break;

            case TimelineWatchKind.StatusApplied:
                if (sensor.StatusId == 0
                    || !Enum.IsDefined(sensor.StatusScope)
                    || sensor.MinStacks < 1
                    || sensor.MinRemainingMs < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.BossCast:
                if (sensor.CastActionId == 0
                    || !Enum.IsDefined(sensor.CastStage)
                    || sensor.Occurrence < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.CombatEvent:
                if (sensor.Occurrence < 0)
                    return false;
                break;

            default:
                return false;
        }

        switch (sensor.ActionKind)
        {
            case TimelineEncounterSensorActionKind.SetVariable:
                if (string.IsNullOrWhiteSpace(sensor.VariableName) || string.IsNullOrWhiteSpace(sensor.VariableValue))
                    return false;
                break;

            case TimelineEncounterSensorActionKind.Observe:
                if (sensor.ObserveCallback is null)
                    return false;
                break;

            default:
                return false;
        }

        return true;
    }

    private static bool ValidateStateDeclarations(
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints)
    {
        var seen = new HashSet<string>(flags.Count + ints.Count, StringComparer.Ordinal);
        for (var i = 0; i < flags.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(flags[i].Name) || !seen.Add(flags[i].Name))
                return false;
        }
        for (var i = 0; i < ints.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(ints[i].Name) || !seen.Add(ints[i].Name))
                return false;
        }
        return true;
    }

    private static bool ValidateBurstWindows(IReadOnlyList<TimelineDeclaredBurstWindow> windows)
    {
        for (var i = 0; i < windows.Count; i++)
        {
            var bw = windows[i];
            if (string.IsNullOrWhiteSpace(bw.PhaseId)
                || bw.StartMs < 0
                || bw.EndMs <= bw.StartMs
                || !Enum.IsDefined(bw.Mode))
            {
                return false;
            }
        }
        return true;
    }

    private static bool ValidateWatch(TimelineCompiledWatch watch, bool hasPhaseGraph)
    {
        if (string.IsNullOrWhiteSpace(watch.PhaseId)
            || !Enum.IsDefined(watch.Kind)
            || !Enum.IsDefined(watch.ActionKind))
        {
            return false;
        }

        switch (watch.Kind)
        {
            case TimelineWatchKind.Mechanic:
                if (watch.LeadMs < 0
                    || watch.WindowMs <= 0
                    || watch.TriggerOffsetMs is not >= 0
                    || string.IsNullOrWhiteSpace(watch.ResolvedPhaseId))
                {
                    return false;
                }
                break;

            case TimelineWatchKind.PhaseTime:
                if (watch.OffsetMs < 0 || watch.WindowMs <= 0)
                    return false;
                break;

            case TimelineWatchKind.StatusApplied:
                if (watch.StatusId == 0
                    || !Enum.IsDefined(watch.StatusScope)
                    || watch.MinStacks < 1
                    || watch.MinRemainingMs < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.BossCast:
                if (watch.CastActionId == 0
                    || !Enum.IsDefined(watch.CastStage)
                    || watch.Occurrence < 0)
                {
                    return false;
                }
                break;

            case TimelineWatchKind.CombatEvent:
                if (watch.Occurrence < 0)
                    return false;
                break;
        }

        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
                if (string.IsNullOrWhiteSpace(watch.CommandName))
                    return false;
                if (watch.ConfirmActionKey is not null)
                {
                    if (string.IsNullOrWhiteSpace(watch.ConfirmActionKey) || watch.ConfirmTimeoutMs <= 0)
                        return false;
                    if (watch.ConfirmPhaseBound && !hasPhaseGraph)
                        return false;
                }
                break;

            case TimelineWatchActionKind.Mutation:
                if (string.IsNullOrWhiteSpace(watch.MutationKey))
                    return false;
                break;

            case TimelineWatchActionKind.Hotkey:
                if (string.IsNullOrWhiteSpace(watch.HotkeyKey))
                    return false;
                break;

            case TimelineWatchActionKind.HoldBurst:
                if (watch.HoldBurstMaxDurationMs <= 0)
                    return false;
                if (watch.HoldBurstPhaseBound && !hasPhaseGraph)
                    return false;
                break;

            case TimelineWatchActionKind.Run:
                if (watch.ActionCallback is null)
                    return false;
                break;

            case TimelineWatchActionKind.Poll:
                if (watch.PollingCallback is null)
                    return false;
                break;
        }

        return true;
    }

    private static TimelineTriggerAction? BuildPrebuiltAction(TimelineCompiledWatch watch)
    {
        switch (watch.ActionKind)
        {
            case TimelineWatchActionKind.Command:
            {
                Dictionary<string, TimelineValue>? argMap = null;
                if (watch.CommandArgs.Count > 0)
                {
                    argMap = new Dictionary<string, TimelineValue>(watch.CommandArgs.Count, StringComparer.Ordinal);
                    for (var i = 0; i < watch.CommandArgs.Count; i++)
                        argMap[watch.CommandArgs[i].Name] = watch.CommandArgs[i].Value;
                }
                return new NamedCommandInvocationAction(watch.CommandName!, argMap);
            }

            case TimelineWatchActionKind.Mutation:
                return new SettingMutationAction(watch.MutationKey!);

            case TimelineWatchActionKind.Hotkey:
                return new HotkeyInvocationAction(watch.HotkeyKey!);

            default:
                return null;
        }
    }

    private static Dictionary<string, int[]> BuildPhaseIndexBuckets<T>(
        T[] items,
        Func<T, string> phaseSelector,
        TimelinePhaseGraph? phaseGraph,
        out int[] wildcardIndices)
    {
        var allPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        if (phaseGraph is not null)
        {
            for (var i = 0; i < phaseGraph.Phases.Count; i++)
                allPhaseIds.Add(phaseGraph.Phases[i].Id);
        }
        else
        {
            allPhaseIds.Add("global");
        }

        var wildcardList = new List<int>();
        for (var i = 0; i < items.Length; i++)
        {
            var phaseId = phaseSelector(items[i]);
            if (phaseId == "*")
                wildcardList.Add(i);
            else
                allPhaseIds.Add(phaseId);
        }

        wildcardIndices = wildcardList.ToArray();

        var buckets = new Dictionary<string, int[]>(allPhaseIds.Count, StringComparer.Ordinal);
        foreach (var phaseId in allPhaseIds)
        {
            var list = new List<int>();
            for (var i = 0; i < items.Length; i++)
            {
                var itemPhaseId = phaseSelector(items[i]);
                if (itemPhaseId == "*" || string.Equals(itemPhaseId, phaseId, StringComparison.Ordinal))
                    list.Add(i);
            }
            buckets[phaseId] = list.ToArray();
        }

        return buckets;
    }

    private static Dictionary<string, TimelineBurstWindow[]> BuildPhaseBurstSpans(
        IReadOnlyList<TimelineDeclaredBurstWindow> burstWindows,
        TimelinePhaseGraph? phaseGraph,
        out TimelineBurstWindow[] wildcardBurstSpans)
    {
        var allPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        if (phaseGraph is not null)
        {
            for (var i = 0; i < phaseGraph.Phases.Count; i++)
                allPhaseIds.Add(phaseGraph.Phases[i].Id);
        }
        else
        {
            allPhaseIds.Add("global");
        }

        var wildcardOrdered = new List<TimelineBurstWindow>();
        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.PhaseId == "*")
                wildcardOrdered.Add(new TimelineBurstWindow(bw.StartMs, bw.EndMs, bw.Mode));
            else
                allPhaseIds.Add(bw.PhaseId);
        }

        wildcardBurstSpans = PaintOrderedBurstSpans(wildcardOrdered);

        var buckets = new Dictionary<string, TimelineBurstWindow[]>(allPhaseIds.Count, StringComparer.Ordinal);
        var phaseOrdered = new List<TimelineBurstWindow>();
        foreach (var phaseId in allPhaseIds)
        {
            phaseOrdered.Clear();
            for (var i = 0; i < burstWindows.Count; i++)
            {
                var bw = burstWindows[i];
                if (bw.PhaseId == "*" || string.Equals(bw.PhaseId, phaseId, StringComparison.Ordinal))
                    phaseOrdered.Add(new TimelineBurstWindow(bw.StartMs, bw.EndMs, bw.Mode));
            }
            buckets[phaseId] = PaintOrderedBurstSpans(phaseOrdered);
        }

        return buckets;
    }

    private static TimelineBurstWindow[] PaintScheduleBurstSpans(IReadOnlyList<TimelineBurstWindow>? burstWindows)
    {
        if (burstWindows is null || burstWindows.Count == 0)
            return [];

        var ordered = new List<TimelineBurstWindow>(burstWindows.Count);
        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.Mode == TimelineBurstMode.Allowed && bw.StartMs >= 0 && bw.EndMs > bw.StartMs)
                ordered.Add(bw);
        }

        for (var i = 0; i < burstWindows.Count; i++)
        {
            var bw = burstWindows[i];
            if (bw.Mode == TimelineBurstMode.Forbidden && bw.StartMs >= 0 && bw.EndMs > bw.StartMs)
                ordered.Add(bw);
        }

        return PaintOrderedBurstSpans(ordered);
    }

    private static TimelineBurstWindow[] PaintOrderedBurstSpans(IReadOnlyList<TimelineBurstWindow> ordered)
    {
        if (ordered.Count == 0)
            return [];

        var cuts = new List<long>(ordered.Count * 2);
        for (var i = 0; i < ordered.Count; i++)
        {
            var bw = ordered[i];
            if (bw.StartMs < 0 || bw.EndMs <= bw.StartMs)
                continue;
            cuts.Add(bw.StartMs);
            cuts.Add(bw.EndMs);
        }

        if (cuts.Count < 2)
            return [];

        cuts.Sort();
        var uniqueCount = 1;
        for (var i = 1; i < cuts.Count; i++)
        {
            if (cuts[i] != cuts[uniqueCount - 1])
                cuts[uniqueCount++] = cuts[i];
        }

        if (uniqueCount < 2)
            return [];

        var merged = new List<TimelineBurstWindow>(uniqueCount);
        for (var i = 0; i < uniqueCount - 1; i++)
        {
            var s = cuts[i];
            var e = cuts[i + 1];
            TimelineBurstMode? mode = null;
            for (var j = ordered.Count - 1; j >= 0; j--)
            {
                var bw = ordered[j];
                if (bw.StartMs <= s && bw.EndMs >= e)
                {
                    mode = bw.Mode;
                    break;
                }
            }

            if (mode is not { } resolvedMode)
                continue;

            if (merged.Count > 0 && merged[^1].Mode == resolvedMode && merged[^1].EndMs == s)
                merged[^1] = new TimelineBurstWindow(merged[^1].StartMs, e, resolvedMode);
            else
                merged.Add(new TimelineBurstWindow(s, e, resolvedMode));
        }

        return merged.ToArray();
    }

    private static bool HasAllowedSpan(TimelineBurstWindow[] spans)
    {
        for (var i = 0; i < spans.Length; i++)
        {
            if (spans[i].Mode == TimelineBurstMode.Allowed)
                return true;
        }
        return false;
    }

    private static bool HasAnyAllowedPhaseSpan(Dictionary<string, TimelineBurstWindow[]> phaseSpans)
    {
        foreach (var kv in phaseSpans)
        {
            if (HasAllowedSpan(kv.Value))
                return true;
        }
        return false;
    }

    private static Dictionary<string, (long ExpectedDurationMs, long NextPhaseAllowedOffsetMs)> BuildPhaseNextAllowedLookahead(
        TimelinePhaseGraph? graph,
        Dictionary<string, TimelineBurstWindow[]> phaseSpans,
        TimelineBurstWindow[] wildcardSpans)
    {
        var result = new Dictionary<string, (long, long)>(StringComparer.Ordinal);
        if (graph is null || graph.Phases.Count == 0)
            return result;

        var phasesById = new Dictionary<string, TimelinePhase>(graph.Phases.Count, StringComparer.Ordinal);
        for (var i = 0; i < graph.Phases.Count; i++)
            phasesById[graph.Phases[i].Id] = graph.Phases[i];

        var dist = new Dictionary<string, long>(graph.Phases.Count, StringComparer.Ordinal);
        var queue = new PriorityQueue<string, long>(graph.Phases.Count);

        for (var i = 0; i < graph.Phases.Count; i++)
        {
            var startPhase = graph.Phases[i];
            if (startPhase.Transitions.Count == 0)
                continue;

            var startDur = EstimatePhaseDurationForLookahead(startPhase);
            dist.Clear();
            queue.Clear();

            for (var t = 0; t < startPhase.Transitions.Count; t++)
            {
                var targetId = startPhase.Transitions[t].TargetPhaseId;
                if (!string.Equals(targetId, startPhase.Id, StringComparison.Ordinal)
                    && (!dist.TryGetValue(targetId, out var existing) || 0L < existing))
                {
                    dist[targetId] = 0L;
                    queue.Enqueue(targetId, 0L);
                }
            }

            var bestAllowedOffset = long.MaxValue;
            while (queue.TryDequeue(out var currentId, out var currentOffset))
            {
                if (currentOffset >= bestAllowedOffset)
                    break;
                if (dist.TryGetValue(currentId, out var recorded) && currentOffset > recorded)
                    continue;

                var spans = phaseSpans.TryGetValue(currentId, out var phaseBucket)
                    ? phaseBucket
                    : wildcardSpans;
                for (var s = 0; s < spans.Length; s++)
                {
                    if (spans[s].Mode == TimelineBurstMode.Allowed)
                    {
                        var candidate = currentOffset + spans[s].StartMs;
                        if (candidate < bestAllowedOffset)
                            bestAllowedOffset = candidate;
                        break;
                    }
                }

                if (!phasesById.TryGetValue(currentId, out var currentPhase) || currentPhase.Transitions.Count == 0)
                    continue;

                var currentDur = EstimatePhaseDurationForLookahead(currentPhase);
                for (var t = 0; t < currentPhase.Transitions.Count; t++)
                {
                    var nextId = currentPhase.Transitions[t].TargetPhaseId;
                    var nextOffset = currentOffset + currentDur;
                    if (nextOffset < bestAllowedOffset
                        && (!dist.TryGetValue(nextId, out var existingNext) || nextOffset < existingNext))
                    {
                        dist[nextId] = nextOffset;
                        queue.Enqueue(nextId, nextOffset);
                    }
                }
            }

            if (bestAllowedOffset < long.MaxValue)
                result[startPhase.Id] = (startDur, bestAllowedOffset);
        }

        return result;
    }

    private static long EstimatePhaseDurationForLookahead(TimelinePhase phase)
    {
        if (phase.ExpectedDurationMs is { } expectedMs)
            return expectedMs;

        var maxEvent = 0L;
        for (var i = 0; i < phase.Events.Count; i++)
        {
            var ev = phase.Events[i];
            var end = ev.OffsetMs + Math.Max(1_000L, ev.CastMs);
            if (end > maxEvent)
                maxEvent = end;
        }

        var maxWin = 0L;
        for (var i = 0; i < phase.Windows.Count; i++)
        {
            var win = phase.Windows[i];
            var end = win.OffsetMs + win.DurationMs;
            if (end > maxWin)
                maxWin = end;
        }

        var maxTime = 0L;
        for (var i = 0; i < phase.Transitions.Count; i++)
        {
            var tr = phase.Transitions[i];
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.Time && tr.Trigger.AtMs > maxTime)
                maxTime = tr.Trigger.AtMs;
        }

        return Math.Max(1_000L, Math.Max(maxEvent, Math.Max(maxWin, maxTime)));
    }

    private void EmitPhaseExitWatchExpirations(string exitedPhaseId)
    {
        if (!CombatLog.IsActive)
            return;

        var indices = ResolvePhaseWatchIndices(exitedPhaseId);
        for (var i = 0; i < indices.Length; i++)
        {
            var idx = indices[i];
            var watch = _watches[idx];
            if (watch.PhaseId == "*")
                continue;

            var shouldExpire = _watchPollingActive[idx]
                || ((watch.Kind is TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime) && !_watchCompletedThisVisit[idx])
                || (_watchMatchCountThisVisit[idx] > 0 && !_watchCompletedThisVisit[idx]);
            if (shouldExpire)
                EmitWatchExpire(idx, watch, exitedPhaseId, "phase_exit");
        }
    }

    private void EmitWatchFire(int idx, TimelineCompiledWatch watch, string effectivePhaseId)
    {
        if (!CombatLog.IsActive)
            return;

        var level = watch.Kind == TimelineWatchKind.PhaseFrame && watch.ActionKind != TimelineWatchActionKind.Poll
            ? CombatLogLevel.Debug
            : CombatLogLevel.Info;
        CombatLog.Write(
            level,
            CombatLogCategory.Job,
            "job.watch.fire",
            nameof(TimelineInterpreter),
            null,
            CombatLog.Field("kind", watch.Kind.ToString()),
            CombatLog.Field("watchId", _prebuiltNodeIds[idx] ?? BuildWatchId(watch)),
            CombatLog.Field("phaseId", effectivePhaseId),
            CombatLog.Field("actionKind", watch.ActionKind.ToString()),
            CombatLog.Field("detail", FormatWatchDetail(watch)));
    }

    private void EmitWatchExpire(int idx, TimelineCompiledWatch watch, string effectivePhaseId, string reason)
    {
        if (!CombatLog.IsActive)
            return;

        CombatLog.Info(
            CombatLogCategory.Job,
            "job.watch.expire",
            nameof(TimelineInterpreter),
            null,
            CombatLog.Field("kind", watch.Kind.ToString()),
            CombatLog.Field("watchId", _prebuiltNodeIds[idx] ?? BuildWatchId(watch)),
            CombatLog.Field("phaseId", effectivePhaseId),
            CombatLog.Field("actionKind", watch.ActionKind.ToString()),
            CombatLog.Field("reason", reason));
    }

    private int CountActiveConfirms()
    {
        var count = 0;
        for (var i = 0; i < _pendingConfirms.Length; i++)
        {
            if (_pendingConfirms[i].Active)
                count++;
        }
        return count;
    }

    private static void EmitConfirm(
        string status,
        string? command,
        ActionCatalogKey actionKey,
        int activeLeases,
        long leaseMs,
        CombatLogLevel level = CombatLogLevel.Info,
        string? reason = null)
    {
        var cmdField = CombatLog.Field("command", command ?? actionKey.Value);
        var statusField = CombatLog.Field("status", status);
        var leasesField = CombatLog.Field("activeLeases", (long)activeLeases);
        var leaseMsField = CombatLog.Field("leaseMs", leaseMs);
        var keyField = CombatLog.Field("actionKey", actionKey.Value);
        if (reason is not null)
        {
            CombatLog.Write(
                level,
                CombatLogCategory.Job,
                "job.confirm",
                nameof(TimelineInterpreter),
                null,
                cmdField,
                statusField,
                leasesField,
                leaseMsField,
                keyField,
                CombatLog.Field("reason", reason));
        }
        else
        {
            CombatLog.Write(
                level,
                CombatLogCategory.Job,
                "job.confirm",
                nameof(TimelineInterpreter),
                null,
                cmdField,
                statusField,
                leasesField,
                leaseMsField,
                keyField);
        }
    }

    private static string BuildWatchId(TimelineCompiledWatch watch)
    {
        if (!string.IsNullOrEmpty(watch.ResolvedEventId))
            return watch.ResolvedEventId;
        return string.IsNullOrEmpty(watch.Note)
            ? string.Create(CultureInfo.InvariantCulture, $"{watch.ScriptClassName}#{watch.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"{watch.ScriptClassName}#{watch.Index}:{watch.Note}");
    }

    private static string FormatWatchDetail(TimelineCompiledWatch watch) => watch.Kind switch
    {
        TimelineWatchKind.Mechanic => string.Create(
            CultureInfo.InvariantCulture,
            $"{watch.ResolvedEventId ?? watch.RequestedEventId ?? "mech"}@{watch.TriggerOffsetMs ?? 0}+{watch.WindowMs}ms"),
        TimelineWatchKind.PhaseTime => string.Create(CultureInfo.InvariantCulture, $"@{watch.OffsetMs}+{watch.WindowMs}ms"),
        TimelineWatchKind.StatusApplied => string.Create(CultureInfo.InvariantCulture, $"status={watch.StatusId} scope={watch.StatusScope}"),
        TimelineWatchKind.BossCast => string.Create(CultureInfo.InvariantCulture, $"cast={watch.CastActionId}({watch.CastStage})x{watch.Occurrence}"),
        TimelineWatchKind.CombatEvent => string.Create(CultureInfo.InvariantCulture, $"ev={watch.EventKind}:{watch.CombatEventActionId}x{watch.Occurrence}"),
        TimelineWatchKind.PhaseEnter => "enter",
        TimelineWatchKind.PhaseFrame => "frame",
        _ => watch.Kind.ToString(),
    };

    private static string FormatSensorId(TimelineCompiledEncounterSensor sensor)
        => string.IsNullOrEmpty(sensor.Note)
            ? string.Create(CultureInfo.InvariantCulture, $"{sensor.ScriptClassName}#{sensor.Index}")
            : string.Create(CultureInfo.InvariantCulture, $"{sensor.ScriptClassName}#{sensor.Index}:{sensor.Note}");

    private static string FormatSensorDetail(TimelineCompiledEncounterSensor sensor) => sensor.Kind switch
    {
        TimelineWatchKind.StatusApplied => string.Create(CultureInfo.InvariantCulture, $"status={sensor.StatusId} scope={sensor.StatusScope}"),
        TimelineWatchKind.BossCast => string.Create(CultureInfo.InvariantCulture, $"cast={sensor.CastActionId}({sensor.CastStage})x{sensor.Occurrence}"),
        TimelineWatchKind.CombatEvent => string.Create(CultureInfo.InvariantCulture, $"ev={sensor.EventKind}:{sensor.CombatEventActionId}x{sensor.Occurrence}"),
        TimelineWatchKind.PhaseEnter => $"enter->{sensor.ActionKind}",
        TimelineWatchKind.PhaseFrame => $"frame->{sensor.ActionKind}",
        _ => sensor.ActionKind.ToString(),
    };

    private struct PendingConfirmSlot
    {
        public bool Active;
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
