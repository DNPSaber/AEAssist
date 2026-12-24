using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 运行时阶段图状态机：根据 <see cref="TimelinePhaseGraph"/> 与每帧 <see cref="CombatFrame"/> 追踪当前阶段、
/// 优先级转移边与校准点；稳态 <see cref="Tick"/> 零堆分配。
/// </summary>
[Service]
public sealed class EncounterPhaseTracker
{
    // 实体缓存初始容量；容器按需自动扩容，避免固定 256 上限截断大场次或机制演员。
    private const int InitialEntityCacheCapacity = 1024;
    private const int MaxVoiceLines = 64;

    private TimelinePhaseGraph? _graph;
    private CompiledPhase[] _phases = [];
    private bool[] _visitedPhases = [];
    private Dictionary<string, int> _doneVariablePhaseIndex = new(StringComparer.Ordinal);
    private int _initialPhaseIndex = -1;
    private int _phaseIndex = -1;
    private long _phaseStartMs;
    private long _clockOffsetMs;
    private int _transitionCount;
    private bool _running;
    private ulong _lastRuntimeSessionId;

    private bool[] _syncFired = [];

    private readonly HashSet<(ulong Actor, uint Action)> _activeCasts = new(InitialEntityCacheCapacity);
    private readonly HashSet<(ulong Actor, uint Action)> _frameCastStarted = new(32);
    private bool _frameCastStartedBuilt;
    private readonly HashSet<ulong> _knownActors = new(InitialEntityCacheCapacity);
    private readonly Dictionary<ulong, bool> _targetability = new(InitialEntityCacheCapacity);
    private readonly Dictionary<ulong, (uint DataId, uint? BattleNpcNameId)> _phaseSeenActors = new(InitialEntityCacheCapacity);
    private Dictionary<(ulong TargetObjectId, uint StatusId), uint> _prevStatuses = new(InitialEntityCacheCapacity);
    private Dictionary<(ulong TargetObjectId, uint StatusId), uint> _currStatuses = new(InitialEntityCacheCapacity);
    private readonly HashSet<ulong> _statusDiffDedup = new(64);
    private readonly List<string> _voiceLines = new(8);
    private byte? _lastWeatherId;

    // 阶段图触发器能力标记（SetGraph 预计算，避免每帧无意义重建未使用的实体/状态缓存）。
    private bool _graphUsesStatusChanged;
    private bool _graphUsesActorSpawn;
    private bool _graphUsesActorDespawn;
    private bool _graphUsesTargetableChanged;
    private bool _graphUsesAbilityCast;

    /// <summary>当前阶段状态快照。</summary>
    public TimelinePhaseState CurrentState { get; private set; }

    /// <summary>装载新的阶段图并预编译转移与索引；传入 null 时清空阶段追踪。</summary>
    public void SetGraph(TimelinePhaseGraph? graph)
    {
        _graph = graph;
        if (graph is null || graph.Phases.Count == 0)
        {
            _phases = [];
            _visitedPhases = [];
            _doneVariablePhaseIndex.Clear();
            _initialPhaseIndex = -1;
            _syncFired = [];
            _graphUsesStatusChanged = false;
            _graphUsesActorSpawn = false;
            _graphUsesActorDespawn = false;
            _graphUsesTargetableChanged = false;
            _graphUsesAbilityCast = false;
            Reset();
            return;
        }

        var count = graph.Phases.Count;
        var indexById = new Dictionary<string, int>(count, StringComparer.Ordinal);
        var doneMap = new Dictionary<string, int>(count, StringComparer.Ordinal);
        for (var index = 0; index < count; index++)
        {
            var id = graph.Phases[index].Id;
            indexById[id] = index;
            doneMap["done_" + id] = index;
        }

        _initialPhaseIndex = indexById[graph.InitialPhaseId];
        var compiled = new CompiledPhase[count];
        var maxSyncPoints = 0;
        var usesStatusChanged = false;
        var usesActorSpawn = false;
        var usesActorDespawn = false;
        var usesTargetableChanged = false;
        var usesAbilityCast = false;

        for (var index = 0; index < count; index++)
        {
            var phase = graph.Phases[index];
            var transitionCount = phase.Transitions.Count;
            var sortedTransitions = new TimelinePhaseTransition[transitionCount];
            for (var t = 0; t < transitionCount; t++)
                sortedTransitions[t] = phase.Transitions[t];

            // 稳定插入排序：按 Priority 降序，同优先级保持声明顺序（FirstWins）。
            for (var i = 1; i < sortedTransitions.Length; i++)
            {
                var key = sortedTransitions[i];
                var j = i - 1;
                while (j >= 0 && sortedTransitions[j].Priority < key.Priority)
                {
                    sortedTransitions[j + 1] = sortedTransitions[j];
                    j--;
                }
                sortedTransitions[j + 1] = key;
            }

            var targetIndices = new int[transitionCount];
            for (var t = 0; t < transitionCount; t++)
                targetIndices[t] = indexById[sortedTransitions[t].TargetPhaseId];

            var syncCount = phase.SyncPoints.Count;
            if (syncCount > maxSyncPoints)
                maxSyncPoints = syncCount;

            var syncPoints = new TimelinePhaseSyncPoint[syncCount];
            for (var s = 0; s < syncCount; s++)
                syncPoints[s] = phase.SyncPoints[s];

            var counted = new Dictionary<TimelinePhaseTrigger, int>();
            foreach (var transition in sortedTransitions)
                Register(transition.Trigger);
            foreach (var sync in syncPoints)
                Register(sync.Trigger);
            compiled[index] = new CompiledPhase(phase.Id, phase.Reentrant, sortedTransitions, targetIndices, syncPoints,
                counted, counted.Keys.ToArray());

            void Register(TimelinePhaseTrigger trigger)
            {
                switch (trigger.Kind)
                {
                    case TimelinePhaseTriggerKind.StatusChanged:
                        usesStatusChanged = true;
                        break;
                    case TimelinePhaseTriggerKind.ActorSpawn:
                        usesActorSpawn = true;
                        break;
                    case TimelinePhaseTriggerKind.ActorDespawn:
                        usesActorDespawn = true;
                        break;
                    case TimelinePhaseTriggerKind.TargetableChanged:
                        usesTargetableChanged = true;
                        break;
                    case TimelinePhaseTriggerKind.AbilityCast:
                        usesAbilityCast = true;
                        break;
                }
                if (IsCountedKind(trigger.Kind) && trigger.Occurrence > 1)
                    counted.TryAdd(trigger, 0);
                foreach (var child in trigger.Children)
                    Register(child);
            }
        }

        _phases = compiled;
        _visitedPhases = new bool[count];
        _doneVariablePhaseIndex = doneMap;
        _syncFired = maxSyncPoints > 0 ? new bool[maxSyncPoints] : [];
        _graphUsesStatusChanged = usesStatusChanged;
        _graphUsesActorSpawn = usesActorSpawn;
        _graphUsesActorDespawn = usesActorDespawn;
        _graphUsesTargetableChanged = usesTargetableChanged;
        _graphUsesAbilityCast = usesAbilityCast;
        Reset();
    }

    /// <summary>向阶段状态机投递一条当前帧的台词文本线索（由聊天/字幕监听或测试注入）。</summary>
    public void NotifyVoiceLine(string text)
    {
        if (!string.IsNullOrWhiteSpace(text) && _voiceLines.Count < MaxVoiceLines)
            _voiceLines.Add(text);
    }

    /// <summary>仅限调试或模拟器使用的手动阶段跳转；阶段不存在或未装载阶段图时返回 false。</summary>
    public bool TryJumpToPhase(string phaseId, long nowMs, long entryOffsetMs = 0)
    {
        if (_graph is null || _phases.Length == 0 || string.IsNullOrWhiteSpace(phaseId))
            return false;

        var targetIndex = -1;
        for (var i = 0; i < _phases.Length; i++)
        {
            if (string.Equals(_phases[i].Id, phaseId, StringComparison.Ordinal))
            {
                targetIndex = i;
                break;
            }
        }
        if (targetIndex < 0)
            return false;

        var fromPhase = (uint)_phaseIndex < (uint)_phases.Length ? _phases[_phaseIndex].Id : null;
        var clampedOffset = Math.Max(0L, entryOffsetMs);
        _running = true;
        _phaseIndex = targetIndex;
        _phaseStartMs = nowMs;
        _clockOffsetMs = clampedOffset;
        _transitionCount++;
        if ((uint)targetIndex < (uint)_visitedPhases.Length)
            _visitedPhases[targetIndex] = true;
        if (_syncFired.Length > 0)
            Array.Clear(_syncFired);
        _phases[targetIndex].ClearCounts();
        _phaseSeenActors.Clear();

        var state = new TimelinePhaseState(_phases[targetIndex].Id, clampedOffset, _transitionCount);
        CurrentState = state;

        if (CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Enc,
                "enc.phase.jump",
                nameof(EncounterPhaseTracker),
                null,
                fromPhase is null ? CombatLog.FieldNull("fromPhase") : CombatLog.Field("fromPhase", fromPhase),
                CombatLog.Field("toPhase", _phases[targetIndex].Id),
                CombatLog.Field("entryOffsetMs", clampedOffset),
                CombatLog.Field("transitionCount", (long)_transitionCount));
        }
        return true;
    }

    /// <summary>复位状态机回到初始阶段（脱战或运行时会话切换时调用）。</summary>
    public void Reset()
    {
        var wasRunning = _running;
        var prevPhaseId = (uint)_phaseIndex < (uint)_phases.Length
            ? _phases[_phaseIndex].Id
            : CurrentState.PhaseId;
        var prevPhaseElapsedMs = CurrentState.PhaseElapsedMs;

        _running = false;
        _phaseIndex = _initialPhaseIndex;
        _phaseStartMs = 0;
        _clockOffsetMs = 0;
        _transitionCount = 0;
        _lastRuntimeSessionId = 0;
        if (_syncFired.Length > 0)
            Array.Clear(_syncFired);
        if (_visitedPhases.Length > 0)
            Array.Clear(_visitedPhases);
        _activeCasts.Clear();
        _frameCastStarted.Clear();
        _frameCastStartedBuilt = false;
        if (_phaseIndex >= 0)
            _phases[_phaseIndex].ClearCounts();
        _knownActors.Clear();
        _targetability.Clear();
        _phaseSeenActors.Clear();
        _prevStatuses.Clear();
        _currStatuses.Clear();
        _statusDiffDedup.Clear();
        _voiceLines.Clear();
        _lastWeatherId = null;
        CurrentState = _phaseIndex >= 0 && _phaseIndex < _phases.Length
            ? new TimelinePhaseState(_phases[_phaseIndex].Id, 0, 0)
            : default;

        if (wasRunning && CombatLog.IsActive)
        {
            CombatLog.Info(
                CombatLogCategory.Enc,
                "enc.phase.reset",
                nameof(EncounterPhaseTracker),
                null,
                CombatLog.Field("prevPhaseId", prevPhaseId),
                CombatLog.Field("prevPhaseElapsedMs", prevPhaseElapsedMs));
        }
    }

    /// <summary>
    /// 推进一帧阶段状态机。脱战或会话变化时自动复位回 <see cref="TimelinePhaseGraph.InitialPhaseId"/>；
    /// 按优先级/声明顺序竞争转移边（FirstWins），并在同步点窗口内校准阶段时钟。
    /// </summary>
    public TimelinePhaseState Tick(in CombatFrame frame, IReadOnlyDictionary<string, TimelineValue>? variables = null)
    {
        if (_graph is null || _phases.Length == 0 || _initialPhaseIndex < 0)
        {
            _voiceLines.Clear();
            CurrentState = default;
            return default;
        }

        if (frame.Encounter.InCombat != true)
        {
            if (_running || CurrentState.PhaseId is null)
                Reset();
            else
                _voiceLines.Clear();
            return CurrentState;
        }

        var nowMs = frame.Header.SampledAtMs;
        if (_running && frame.Header.RuntimeSessionId != _lastRuntimeSessionId)
            Reset();

        _lastRuntimeSessionId = frame.Header.RuntimeSessionId;

        if (!_running)
        {
            _running = true;
            _phaseIndex = _initialPhaseIndex;
            _phaseStartMs = nowMs;
            _clockOffsetMs = 0;
            _transitionCount = 0;
            if ((uint)_phaseIndex < (uint)_visitedPhases.Length)
                _visitedPhases[_phaseIndex] = true;
            if (_syncFired.Length > 0)
                Array.Clear(_syncFired);

            if (CombatLog.IsActive)
            {
                var initialPhase = _graph.Phases[_phaseIndex];
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.phase.enter",
                    nameof(EncounterPhaseTracker),
                    null,
                    CombatLog.Field("phaseId", initialPhase.Id),
                    CombatLog.Field("entryOffsetMs", 0L),
                    initialPhase.ExpectedDurationMs is { } expectedDurationMs
                        ? CombatLog.Field("expectedDurationMs", expectedDurationMs)
                        : CombatLog.FieldNull("expectedDurationMs"));
            }
        }

        _frameCastStartedBuilt = false;
        if (_graphUsesStatusChanged)
            PopulateCurrentStatuses(in frame);

        var rawElapsed = Math.Max(0L, (nowMs - _phaseStartMs) + _clockOffsetMs);

        // 1. 评估当前阶段的转移边（已按 Priority 降序 + 声明顺序排列，FirstWins）。
        ref readonly var currentPhase = ref _phases[_phaseIndex];
        // 不受组合条件短路或同步窗开闭影响，每个计数条件每帧只观测一次。
        foreach (var trigger in currentPhase.Counted)
        {
            var delta = ObserveCountedTrigger(trigger, in frame);
            if (delta > 0)
            {
                var newCount = currentPhase.Counts[trigger] + delta;
                currentPhase.Counts[trigger] = newCount;
                if (CombatLog.IsActive)
                {
                    CombatLog.Debug(
                        CombatLogCategory.Enc,
                        "enc.phase.count",
                        nameof(EncounterPhaseTracker),
                        null,
                        CombatLog.Field("phaseId", currentPhase.Id),
                        CombatLog.Field("triggerKind", trigger.Kind.ToString()),
                        CombatLog.Field("count", newCount),
                        CombatLog.Field("requiredCount", trigger.Occurrence),
                        CombatLog.Field("key", FormatTriggerDetail(trigger)));
                }
            }
        }

        var transitions = currentPhase.Transitions;
        for (var index = 0; index < transitions.Length; index++)
        {
            var targetIndex = currentPhase.TargetIndices[index];
            if (targetIndex == _phaseIndex && !_phases[targetIndex].Reentrant)
                continue;

            var transition = transitions[index];
            if (EvaluateTrigger(transition.Trigger, rawElapsed, in frame, variables))
            {
                var prevPhaseIndex = _phaseIndex;
                var fromPhase = currentPhase.Id;
                var phaseElapsedBeforeTransition = rawElapsed;
                var wasVisited = (uint)targetIndex < (uint)_visitedPhases.Length && _visitedPhases[targetIndex];

                _phaseIndex = targetIndex;
                _phaseStartMs = nowMs;
                _clockOffsetMs = transition.EntryOffsetMs;
                _transitionCount++;
                if ((uint)targetIndex < (uint)_visitedPhases.Length)
                    _visitedPhases[targetIndex] = true;
                if (_syncFired.Length > 0)
                    Array.Clear(_syncFired);
                _phases[targetIndex].ClearCounts();
                _phaseSeenActors.Clear();
                rawElapsed = _clockOffsetMs;

                if (CombatLog.IsActive)
                {
                    var toPhase = _phases[targetIndex].Id;
                    CombatLog.Info(
                        CombatLogCategory.Enc,
                        "enc.phase.transition",
                        nameof(EncounterPhaseTracker),
                        null,
                        CombatLog.Field("fromPhase", fromPhase),
                        CombatLog.Field("toPhase", toPhase),
                        CombatLog.Field("transitionIndex", (long)index),
                        CombatLog.Field("triggerKind", transition.Trigger.Kind.ToString()),
                        CombatLog.Field("triggerDetail", FormatTriggerDetail(transition.Trigger)),
                        CombatLog.Field("phaseElapsedMs", phaseElapsedBeforeTransition),
                        CombatLog.Field("entryOffsetMs", transition.EntryOffsetMs),
                        CombatLog.Field("reentrant", targetIndex == prevPhaseIndex || wasVisited),
                        CombatLog.Field("transitionCount", (long)_transitionCount));
                }
                break;
            }
        }

        // 2. 评估当前阶段的时钟校准点。
        var syncPoints = _phases[_phaseIndex].SyncPoints;
        for (var index = 0; index < syncPoints.Length; index++)
        {
            if ((uint)index < (uint)_syncFired.Length && _syncFired[index])
                continue;

            var sync = syncPoints[index];
            var minMs = sync.ExpectedOffsetMs - sync.WindowBeforeMs;
            var maxMs = sync.ExpectedOffsetMs + sync.WindowAfterMs;
            if (rawElapsed < minMs || rawElapsed > maxMs)
                continue;

            if (EvaluateTrigger(sync.Trigger, rawElapsed, in frame, variables))
            {
                if ((uint)index < (uint)_syncFired.Length)
                    _syncFired[index] = true;
                var beforeMs = rawElapsed;
                var deltaMs = sync.ExpectedOffsetMs - rawElapsed;
                _clockOffsetMs += deltaMs;
                rawElapsed = sync.ExpectedOffsetMs;

                if (CombatLog.IsActive)
                {
                    var phaseId = _phases[_phaseIndex].Id;
                    CombatLog.Info(
                        CombatLogCategory.Enc,
                        "enc.phase.sync",
                        nameof(EncounterPhaseTracker),
                        null,
                        CombatLog.Field("phaseId", phaseId),
                        CombatLog.Field("syncIndex", (long)index),
                        CombatLog.Field("targetMs", sync.ExpectedOffsetMs),
                        CombatLog.Field("beforeMs", beforeMs),
                        CombatLog.Field("afterMs", rawElapsed),
                        CombatLog.Field("deltaMs", deltaMs),
                        CombatLog.Field("clockOffsetMs", _clockOffsetMs),
                        CombatLog.Field("triggerKind", sync.Trigger.Kind.ToString()));
                }
            }
        }

        // 3. 刷新实体边沿缓存（供下一帧检测 ActorSpawn 与 TargetableChanged）。
        RefreshEntityCaches(in frame);

        var state = new TimelinePhaseState(_phases[_phaseIndex].Id, rawElapsed, _transitionCount);
        CurrentState = state;
        return state;
    }

    private bool EvaluateTrigger(
        TimelinePhaseTrigger trigger,
        long phaseElapsedMs,
        in CombatFrame frame,
        IReadOnlyDictionary<string, TimelineValue>? variables)
    {
        switch (trigger.Kind)
        {
            case TimelinePhaseTriggerKind.Time:
                return phaseElapsedMs >= trigger.AtMs;

            case TimelinePhaseTriggerKind.HpBelow:
            {
                var entities = frame.Entities.Span;
                for (var index = 0; index < entities.Length; index++)
                {
                    ref readonly var entity = ref entities[index];
                    if (!MatchesEntityFilter(in entity, trigger.EntityDataId, trigger.BnpcNameId, defaultBossOnly: true))
                        continue;
                    if (entity.CurrentHp is not { } currentHp || entity.MaxHp is not (> 0 and var maxHp))
                        continue;
                    var percent = (currentHp * 100.0) / maxHp;
                    if (percent < trigger.HpPercent)
                        return true;
                }
                return false;
            }

            case TimelinePhaseTriggerKind.AbilityCast:
            case TimelinePhaseTriggerKind.ActionEffect:
            case TimelinePhaseTriggerKind.StatusChanged:
            case TimelinePhaseTriggerKind.Headmarker:
            case TimelinePhaseTriggerKind.Tether:
            case TimelinePhaseTriggerKind.MapEffect:
            case TimelinePhaseTriggerKind.DirectorUpdate:
            case TimelinePhaseTriggerKind.ActionTimeline:
            case TimelinePhaseTriggerKind.WeatherChanged:
                return trigger.Occurrence > 1
                    ? _phases[_phaseIndex].Counts[trigger] >= trigger.Occurrence
                    : ObserveCountedTrigger(trigger, in frame) > 0;

            case TimelinePhaseTriggerKind.ActorSpawn:
            {
                var entities = frame.Entities.Span;
                for (var index = 0; index < entities.Length; index++)
                {
                    ref readonly var entity = ref entities[index];
                    if (trigger.NameId != 0 && entity.BattleNpcNameId != trigger.NameId)
                        continue;
                    if (trigger.EntityDataId is { } dataId && entity.DataId != dataId)
                        continue;
                    if (!_knownActors.Contains(entity.ObjectId))
                        return true;
                }
                return false;
            }

            case TimelinePhaseTriggerKind.ActorDespawn:
                return EvaluateActorDespawn(trigger, in frame);

            case TimelinePhaseTriggerKind.TargetableChanged:
            {
                var entities = frame.Entities.Span;
                for (var index = 0; index < entities.Length; index++)
                {
                    ref readonly var entity = ref entities[index];
                    if (!MatchesEntityFilter(in entity, trigger.EntityDataId, trigger.BnpcNameId, defaultBossOnly: false))
                        continue;
                    if (entity.IsTargetable is not { } currentTargetable)
                        continue;
                    if (_targetability.TryGetValue(entity.ObjectId, out var prevTargetable)
                        && prevTargetable != currentTargetable
                        && currentTargetable == trigger.Targetable)
                        return true;
                }
                return false;
            }

            case TimelinePhaseTriggerKind.VoiceLine:
            {
                if (trigger.YellId is { } yellId)
                {
                    foreach (ref readonly var ev in frame.Events.Events.Span)
                    {
                        if (ev.Kind == CombatEventKind.NpcYell && ev.ActionId == yellId)
                            return true;
                    }
                }
                if (trigger.Text is { } text)
                {
                    for (var index = 0; index < _voiceLines.Count; index++)
                    {
                        if (_voiceLines[index].Contains(text, StringComparison.OrdinalIgnoreCase))
                            return true;
                    }
                }
                return false;
            }

            case TimelinePhaseTriggerKind.Variable:
                return MatchVariable(variables, trigger.VariableName, trigger.VariableValue);

            case TimelinePhaseTriggerKind.Any:
            {
                var children = trigger.Children;
                for (var index = 0; index < children.Count; index++)
                {
                    if (EvaluateTrigger(children[index], phaseElapsedMs, in frame, variables))
                        return true;
                }
                return false;
            }

            case TimelinePhaseTriggerKind.All:
            {
                var children = trigger.Children;
                // 同 DataId 可能有多个分身。终末血量和退场边沿必须来自同一实例。
                if (children.Count == 2 && TryMatchRetirement(children[0], children[1], in frame, out var retired))
                    return retired;
                if (children.Count == 0)
                    return false;
                for (var index = 0; index < children.Count; index++)
                {
                    if (!EvaluateTrigger(children[index], phaseElapsedMs, in frame, variables))
                        return false;
                }
                return true;
            }

            default:
                return false;
        }
    }

    private bool EvaluateActorDespawn(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        if (!trigger.AllCleared)
        {
            foreach (var (objectId, info) in _phaseSeenActors)
            {
                if (trigger.NameId != 0 && info.BattleNpcNameId != trigger.NameId)
                    continue;
                if (trigger.EntityDataId is { } dataId && info.DataId != dataId)
                    continue;
                if (!FrameQuery.TryFindEntity(frame, objectId, out var current) || current.IsDead == true)
                    return true;
            }
            return false;
        }

        var seenAny = false;
        foreach (var (_, info) in _phaseSeenActors)
        {
            if (trigger.NameId != 0 && info.BattleNpcNameId != trigger.NameId)
                continue;
            if (trigger.EntityDataId is { } dataId && info.DataId != dataId)
                continue;
            seenAny = true;
            break;
        }
        if (!seenAny)
            return false;

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsDead == true)
                continue;
            if (trigger.NameId != 0 && entity.BattleNpcNameId != trigger.NameId)
                continue;
            if (trigger.EntityDataId is { } dataId && entity.DataId != dataId)
                continue;
            return false;
        }
        return true;
    }

    private bool TryMatchRetirement(TimelinePhaseTrigger hp, TimelinePhaseTrigger edge, in CombatFrame frame, out bool retired)
    {
        retired = false;
        if (hp.Kind == TimelinePhaseTriggerKind.TargetableChanged)
            (hp, edge) = (edge, hp);
        if (hp.Kind != TimelinePhaseTriggerKind.HpBelow || edge.Kind != TimelinePhaseTriggerKind.TargetableChanged || edge.Targetable
            || hp.EntityDataId != edge.EntityDataId || hp.BnpcNameId != edge.BnpcNameId
            || (hp.EntityDataId is null && hp.BnpcNameId is null))
            return false;
        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsTargetable == false && MatchesEntityFilter(in entity, hp.EntityDataId, hp.BnpcNameId, false)
                && entity.MaxHp is > 0 and var max && entity.CurrentHp is { } current && current * 100.0 / max < hp.HpPercent
                && _targetability.TryGetValue(entity.ObjectId, out var previous) && previous)
            {
                retired = true;
                break;
            }
        }
        return true;
    }

    private bool MatchVariable(
        IReadOnlyDictionary<string, TimelineValue>? variables,
        string? name,
        string? expectedText)
    {
        if (string.IsNullOrEmpty(name))
            return false;

        if (variables is not null && variables.TryGetValue(name, out var value))
        {
            return value.Kind switch
            {
                TimelineValueKind.Utf8String => string.Equals(value.Utf8String, expectedText, StringComparison.Ordinal),
                TimelineValueKind.Bool => expectedText is not null
                    && bool.TryParse(expectedText, out var expectedBool)
                    && value.Bool == expectedBool,
                TimelineValueKind.Int64 or TimelineValueKind.DurationMs => expectedText is not null
                    && long.TryParse(expectedText, CultureInfo.InvariantCulture, out var expectedInt)
                    && value.Int64 == expectedInt,
                TimelineValueKind.FiniteDouble => expectedText is not null
                    && double.TryParse(expectedText, CultureInfo.InvariantCulture, out var expectedDouble)
                    && value.FiniteDouble == expectedDouble,
                _ => false,
            };
        }

        return string.Equals(expectedText, "true", StringComparison.Ordinal)
            && _doneVariablePhaseIndex.TryGetValue(name, out var visitedIndex)
            && (uint)visitedIndex < (uint)_visitedPhases.Length
            && _visitedPhases[visitedIndex];
    }

    private static bool MatchesActorFilter(
        in CombatFrame frame,
        ulong actorObjectId,
        uint? entityDataId,
        uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;

        if (!FrameQuery.TryFindEntity(frame, actorObjectId, out var entity))
            return false;

        return MatchesEntityFilter(in entity, entityDataId, bnpcNameId, defaultBossOnly: false);
    }

    private static bool MatchesEventEntityFilter(
        in CombatFrame frame,
        in CombatEvent ev,
        uint? entityDataId,
        uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;

        if (MatchesActorFilter(in frame, ev.ActorObjectId, entityDataId, bnpcNameId))
            return true;

        return ev.TargetObjectId is { } targetId
            && MatchesActorFilter(in frame, targetId, entityDataId, bnpcNameId);
    }

    private bool MatchesStatusTargetFilter(
        in CombatFrame frame,
        ulong targetObjectId,
        uint? entityDataId,
        uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;

        if (FrameQuery.TryFindEntity(frame, targetObjectId, out var entity))
            return MatchesEntityFilter(in entity, entityDataId, bnpcNameId, defaultBossOnly: false);

        if (_phaseSeenActors.TryGetValue(targetObjectId, out var seen))
        {
            if (entityDataId is { } dataId && seen.DataId != dataId)
                return false;
            if (bnpcNameId is { } nameId && seen.BattleNpcNameId != nameId)
                return false;
            return true;
        }

        return false;
    }

    private static bool IsCountedKind(TimelinePhaseTriggerKind kind) => kind is
        TimelinePhaseTriggerKind.AbilityCast
        or TimelinePhaseTriggerKind.ActionEffect
        or TimelinePhaseTriggerKind.StatusChanged
        or TimelinePhaseTriggerKind.Headmarker
        or TimelinePhaseTriggerKind.Tether
        or TimelinePhaseTriggerKind.MapEffect
        or TimelinePhaseTriggerKind.DirectorUpdate
        or TimelinePhaseTriggerKind.ActionTimeline
        or TimelinePhaseTriggerKind.WeatherChanged;

    private int ObserveCountedTrigger(TimelinePhaseTrigger trigger, in CombatFrame frame) => trigger.Kind switch
    {
        TimelinePhaseTriggerKind.AbilityCast => ObserveAbilityCast(trigger, in frame),
        TimelinePhaseTriggerKind.ActionEffect => ObserveActionEffect(trigger, in frame),
        TimelinePhaseTriggerKind.StatusChanged => ObserveStatusChanged(trigger, in frame),
        TimelinePhaseTriggerKind.Headmarker => ObserveHeadmarker(trigger, in frame),
        TimelinePhaseTriggerKind.Tether => ObserveTether(trigger, in frame),
        TimelinePhaseTriggerKind.MapEffect => ObserveMapEffect(trigger, in frame),
        TimelinePhaseTriggerKind.DirectorUpdate => ObserveDirectorUpdate(trigger, in frame),
        TimelinePhaseTriggerKind.ActionTimeline => ObserveActionTimeline(trigger, in frame),
        TimelinePhaseTriggerKind.WeatherChanged => ObserveWeatherChanged(trigger, in frame),
        _ => 0,
    };

    private int ObserveAbilityCast(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        if (trigger.CastStage == TimelineCastStage.Finish)
        {
            var finished = 0;
            foreach (ref readonly var ev in frame.Events.Events.Span)
            {
                if (ev.Kind == CombatEventKind.CastFinished && ev.ActionId == trigger.ActionId
                    && MatchesActorFilter(in frame, ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    finished++;
            }
            return finished;
        }

        var events = frame.Events.Events.Span;
        var observed = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted && ev.ActionId == trigger.ActionId
                && MatchesActorFilter(in frame, ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }

        foreach (ref readonly var entity in frame.Entities.Span)
        {
            if (entity.IsCasting != true || entity.CastActionId != trigger.ActionId
                || !MatchesEntityFilter(in entity, trigger.EntityDataId, trigger.BnpcNameId, false))
                continue;
            if (_activeCasts.Contains((entity.ObjectId, trigger.ActionId)))
                continue;
            if (!events.IsEmpty)
            {
                EnsureFrameCastStarted(events);
                if (_frameCastStarted.Contains((entity.ObjectId, trigger.ActionId)))
                    continue;
            }
            observed++;
        }
        return observed;
    }

    private void EnsureFrameCastStarted(ReadOnlySpan<CombatEvent> events)
    {
        if (_frameCastStartedBuilt)
            return;
        _frameCastStartedBuilt = true;
        _frameCastStarted.Clear();
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind == CombatEventKind.CastStarted)
                _frameCastStarted.Add((ev.ActorObjectId, ev.ActionId));
        }
    }

    private static int ObserveActionEffect(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == CombatEventKind.ActionEffect && ev.ActionId == trigger.ActionId
                && !(trigger.EntityDataId is null && trigger.BnpcNameId is null && ev.ActorObjectId == frame.Player.ObjectId)
                && MatchesActorFilter(in frame, ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private int ObserveStatusChanged(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        _statusDiffDedup.Clear();
        var expectedEventKind = trigger.StatusGained ? CombatEventKind.StatusApplied : CombatEventKind.StatusRemoved;
        var observed = 0;

        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind != expectedEventKind || ev.ActionId != trigger.StatusId)
                continue;
            if (trigger.MinStacks is { } minEventStacks && ev.AuxiliaryValue < minEventStacks)
                continue;
            if (!MatchesEventEntityFilter(in frame, in ev, trigger.EntityDataId, trigger.BnpcNameId))
                continue;
            _statusDiffDedup.Add(ev.TargetObjectId ?? ev.ActorObjectId);
            observed++;
        }

        if (trigger.StatusGained)
        {
            foreach (ref readonly var status in frame.Statuses.Span)
            {
                if (status.StatusId != trigger.StatusId)
                    continue;
                uint stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
                if (trigger.MinStacks is { } minStacks && stacks < minStacks)
                    continue;
                if (!MatchesStatusTargetFilter(in frame, status.TargetObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    continue;
                var hadPrev = _prevStatuses.TryGetValue((status.TargetObjectId, status.StatusId), out var prevStacks);
                var crossed = !hadPrev || (trigger.MinStacks is { } threshold && prevStacks < threshold && stacks >= threshold);
                if (!crossed)
                    continue;
                if (_statusDiffDedup.Add(status.TargetObjectId))
                    observed++;
            }
        }
        else
        {
            foreach (var (key, prevStacks) in _prevStatuses)
            {
                if (key.StatusId != trigger.StatusId)
                    continue;
                if (trigger.MinStacks is { } minStacks && prevStacks < minStacks)
                    continue;
                if (_currStatuses.ContainsKey(key))
                    continue;
                if (!MatchesStatusTargetFilter(in frame, key.TargetObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    continue;
                if (_statusDiffDedup.Add(key.TargetObjectId))
                    observed++;
            }
        }

        return observed;
    }

    private static int ObserveHeadmarker(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == CombatEventKind.Headmarker && ev.ActionId == trigger.IconId
                && MatchesEventEntityFilter(in frame, in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private static int ObserveTether(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var expected = trigger.Active ? CombatEventKind.Tether : CombatEventKind.TetherBroken;
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == expected && ev.ActionId == trigger.TetherId
                && MatchesEventEntityFilter(in frame, in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private static int ObserveMapEffect(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == CombatEventKind.MapEffect && ev.ActionId == trigger.MapState && ev.AuxiliaryValue == trigger.MapIndex)
                observed++;
        }
        return observed;
    }

    private static int ObserveDirectorUpdate(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == CombatEventKind.DirectorUpdate
                && ev.ActionId == trigger.DirectorUpdateId
                && (trigger.DirectorParam1 is null || ev.AuxiliaryValue == trigger.DirectorParam1.Value))
                observed++;
        }
        return observed;
    }

    private static int ObserveActionTimeline(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        var observed = 0;
        foreach (ref readonly var ev in frame.Events.Events.Span)
        {
            if (ev.Kind == CombatEventKind.PlayActionTimeline && ev.ActionId == trigger.ActionTimelineId
                && MatchesEventEntityFilter(in frame, in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private int ObserveWeatherChanged(TimelinePhaseTrigger trigger, in CombatFrame frame)
    {
        if (trigger.WeatherId is not { } expectedWeather || expectedWeather == 0)
            return 0;
        if (frame.Encounter.WeatherId is not { } currentWeather || currentWeather == 0)
            return 0;
        return _lastWeatherId is { } prevWeather
            && prevWeather != currentWeather
            && currentWeather == expectedWeather
            ? 1
            : 0;
    }

    private static bool MatchesEntityFilter(
        in EntitySnapshot entity,
        uint? entityDataId,
        uint? bnpcNameId,
        bool defaultBossOnly)
    {
        if (entityDataId is { } dataId && entity.DataId != dataId)
            return false;
        if (bnpcNameId is { } nameId && entity.BattleNpcNameId != nameId)
            return false;
        if (defaultBossOnly && entityDataId is null && bnpcNameId is null && entity.IsBoss != true && entity.Category != CombatEntityCategory.Hostile)
            return false;
        return true;
    }

    private void PopulateCurrentStatuses(in CombatFrame frame)
    {
        _currStatuses.Clear();
        foreach (ref readonly var status in frame.Statuses.Span)
        {
            var key = (status.TargetObjectId, status.StatusId);
            uint stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
            if (!_currStatuses.TryGetValue(key, out var existing) || stacks > existing)
                _currStatuses[key] = stacks;
        }
    }

    private void RefreshEntityCaches(in CombatFrame frame)
    {
        var trackActors = _graphUsesActorSpawn;
        var trackCasts = _graphUsesAbilityCast;
        var trackTargetability = _graphUsesTargetableChanged;
        var trackPhaseSeen = _graphUsesActorDespawn || _graphUsesStatusChanged;

        if (trackActors || trackCasts || trackTargetability || trackPhaseSeen)
        {
            var entities = frame.Entities.Span;
            if (trackActors)
                _knownActors.Clear();
            if (trackCasts)
                _activeCasts.Clear();
            if (trackTargetability)
                _targetability.Clear();

            for (var index = 0; index < entities.Length; index++)
            {
                ref readonly var entity = ref entities[index];
                if (trackActors)
                    _knownActors.Add(entity.ObjectId);
                if (trackCasts && entity.IsCasting == true && entity.CastActionId is { } action)
                    _activeCasts.Add((entity.ObjectId, action));
                if (trackTargetability && entity.IsTargetable is { } targetable)
                    _targetability[entity.ObjectId] = targetable;
                if (trackPhaseSeen && entity.IsDead != true)
                    _phaseSeenActors[entity.ObjectId] = (entity.DataId, entity.BattleNpcNameId);
            }

            // 将本帧已由 CastStarted 事件观测到的读条写入 _activeCasts，避免下一帧 entity.IsCasting 刚翻转为 true 时重复计数。
            if (trackCasts)
            {
                var events = frame.Events.Events.Span;
                for (var index = 0; index < events.Length; index++)
                {
                    ref readonly var ev = ref events[index];
                    if (ev.Kind == CombatEventKind.CastStarted)
                        _activeCasts.Add((ev.ActorObjectId, ev.ActionId));
                    else if (ev.Kind is CombatEventKind.CastFinished or CombatEventKind.CastCancelled)
                        _activeCasts.Remove((ev.ActorObjectId, ev.ActionId));
                }
            }
        }

        if (_graphUsesStatusChanged)
            (_prevStatuses, _currStatuses) = (_currStatuses, _prevStatuses);
        if (frame.Encounter.WeatherId is { } weatherId)
            _lastWeatherId = weatherId;
        _voiceLines.Clear();
    }

    private static string FormatTriggerDetail(TimelinePhaseTrigger trigger)
    {
        var desc = trigger.Describe();
        if (trigger.Kind is TimelinePhaseTriggerKind.ActorSpawn
            or TimelinePhaseTriggerKind.ActorDespawn
            or TimelinePhaseTriggerKind.Any
            or TimelinePhaseTriggerKind.All)
        {
            return desc;
        }

        if (trigger.EntityDataId is { } dataId && trigger.BnpcNameId is { } nameId)
            return string.Create(CultureInfo.InvariantCulture, $"{desc}@{dataId}#{nameId}");
        if (trigger.EntityDataId is { } d)
            return string.Create(CultureInfo.InvariantCulture, $"{desc}@{d}");
        if (trigger.BnpcNameId is { } n)
            return string.Create(CultureInfo.InvariantCulture, $"{desc}#{n}");
        return desc;
    }

    private readonly record struct CompiledPhase(
        string Id,
        bool Reentrant,
        TimelinePhaseTransition[] Transitions,
        int[] TargetIndices,
        TimelinePhaseSyncPoint[] SyncPoints,
        Dictionary<TimelinePhaseTrigger, int> Counts,
        TimelinePhaseTrigger[] Counted)
    {
        public void ClearCounts()
        {
            foreach (var trigger in Counted)
                Counts[trigger] = 0;
        }
    }
}
