using System.Numerics;
using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Simulation;

/// <summary>
/// 把上游 <see cref="ReplayFightTimeline"/> 按时间喂给 <see cref="SimulatedCombatWorld"/>：
/// 切点取事件时刻、世界内部事件时刻与步长上界，每个切点先落实体状态（可选中/血量/读条）、
/// 状态与技能效果，再推进世界，让时间轴阶段图在事件时刻求值。只通过世界公开入口写数据，不改世界规则。
/// </summary>
public sealed class ReplayWorldPlayer
{
    /// <summary>默认最大步长（毫秒）；与 L5 仿真、阶段追踪器的 100ms 粒度一致。</summary>
    public const long DefaultStepMs = 100;

    private const ulong ReplayObjectIdBase = 0x4100_0000UL;
    private const int FrameEventBufferCapacity = 1024;

    private readonly SimulatedCombatWorld _world;
    private readonly ReplayFightTimeline _replay;
    private readonly long _stepMs;
    private readonly Dictionary<long, ReplayActorRuntime> _actors = new();
    private readonly List<ReplayActorRuntime> _actorList = [];
    private readonly List<ActorPresenceTransition> _actorTransitions = [];
    private readonly List<ActorWaypointTransition> _waypointTransitions = [];
    private readonly List<ReplayWorldPhaseVisit> _phaseVisits = [];
    private readonly List<ReplayTimelineEvent> _pendingEffects = [];
    private readonly Dictionary<int, int> _castFinishByStartIndex = new();
    private readonly Dictionary<int, int> _castFinishByEffectIndex = new();
    private readonly SimEntity[] _entityBuffer;
    private readonly CombatEvent[] _frameEventBuffer = new CombatEvent[FrameEventBufferCapacity];
    private readonly IReadOnlyList<ReplayTimelineEvent> _events;
    private readonly uint _dropFirstCast;
    private readonly bool _drainUnpublishedEvents;
    private int _nextEventIndex;
    private int _nextActorTransitionIndex;
    private int _nextWaypointTransitionIndex;
    private string? _lastRecordedPhaseId;
    private int _lastRecordedTransitionCount = -1;
    private int _entityCount;
    private long _elapsedMs;
    private bool _dropFirstCastPending;
    private bool _entitiesDirty;

    /// <summary>
    /// 将回放装入世界并从 0 毫秒开始。若 <paramref name="schedule"/> 为空，则沿用世界已装的时间轴
    /// （仍会去掉目标表）；世界当前玩家与遭遇设置应在此前完成。
    /// </summary>
    public ReplayWorldPlayer(
        SimulatedCombatWorld world,
        ReplayFightTimeline replay,
        FightSchedule? schedule = null,
        long stepMs = DefaultStepMs,
        uint dropFirstCast = 0,
        bool drainUnpublishedEvents = true)
    {
        ArgumentNullException.ThrowIfNull(world);
        ArgumentNullException.ThrowIfNull(replay);
        if (stepMs <= 0)
            throw new ArgumentOutOfRangeException(nameof(stepMs), stepMs, "Step must be positive.");
        if (world.MonotonicTimeMs != 0)
            throw new ArgumentException("ReplayWorldPlayer requires a fresh world at MonotonicTimeMs=0.", nameof(world));

        _world = world;
        _replay = replay;
        _stepMs = stepMs;
        _dropFirstCast = dropFirstCast;
        _dropFirstCastPending = dropFirstCast != 0;
        _drainUnpublishedEvents = drainUnpublishedEvents;

        var sourceEvents = replay.Events;
        var ordered = true;
        for (var index = 1; index < sourceEvents.Count; index++)
        {
            var previous = sourceEvents[index - 1];
            var current = sourceEvents[index];
            if (current.AtMs < previous.AtMs
                || (current.AtMs == previous.AtMs && current.Sequence < previous.Sequence))
            {
                ordered = false;
                break;
            }
        }
        if (ordered)
        {
            _events = sourceEvents;
        }
        else
        {
            var sortedEvents = new ReplayTimelineEvent[sourceEvents.Count];
            for (var index = 0; index < sortedEvents.Length; index++)
                sortedEvents[index] = sourceEvents[index];
            Array.Sort(sortedEvents, static (left, right) =>
            {
                var cmp = left.AtMs.CompareTo(right.AtMs);
                return cmp != 0 ? cmp : left.Sequence.CompareTo(right.Sequence);
            });
            _events = sortedEvents;
        }
        BuildCastPairs();

        var firstMention = new Dictionary<long, long>();
        foreach (var replayEvent in _events)
        {
            NoteMention(replayEvent.SourceActorId, replayEvent.AtMs);
            if (replayEvent.TargetActorId is { } targetId)
                NoteMention(targetId, replayEvent.AtMs);
        }
        for (var index = 0; index < replay.Actors.Count; index++)
        {
            var track = replay.Actors[index];
            if (track.Kind == ReplayEntityKind.Player)
                continue;
            if (_actors.ContainsKey(track.ActorId))
                continue;
            var mentioned = firstMention.TryGetValue(track.ActorId, out var firstAt);
            var explicitLifecycle = track.SpawnAtMs > 0 || track.DespawnAtMs.HasValue || track.Waypoints.Count > 0;
            // 非 Boss 且既无事件、又无显式生命周期/轨迹的演员与本场无关，不进入实体缓冲。
            if (track.Kind != ReplayEntityKind.Boss && !mentioned && !explicitLifecycle)
                continue;
            var runtime = new ReplayActorRuntime(track, track.ObjectId != 0 ? track.ObjectId : ReplayObjectIdBase + (ulong)index * 0x10UL)
            {
                // Boss 与开战时刻已被引用的演员视为开战在场；其余演员等首次被事件引用时入场，
                // 以便阶段图的 ActorSpawn 能等到真实入场边。零长度/倒置区间视为从未存在。
                Present = track.IsPresentAt(0)
                    && (track.Kind == ReplayEntityKind.Boss || track.PresentAtStart || (mentioned && firstAt == 0)),
            };
            _actors[track.ActorId] = runtime;
            _actorList.Add(runtime);
            long? lastWaypointHp = null;
            for (var waypointIndex = 0; waypointIndex < track.Waypoints.Count; waypointIndex++)
            {
                var waypoint = track.Waypoints[waypointIndex];
                if (waypoint.CurrentHp is not { } waypointHp)
                    continue;
                if (lastWaypointHp == waypointHp)
                    continue;
                lastWaypointHp = waypointHp;
                _waypointTransitions.Add(new ActorWaypointTransition(waypoint.AtMs, runtime, waypointHp, waypointIndex));
            }
            var hasInvalidDespawn = runtime.DespawnAtMs is { } despawnValue && despawnValue <= runtime.SpawnAtMs;
            if (!hasInvalidDespawn)
            {
                if (!runtime.Present && runtime.SpawnAtMs > 0)
                    _actorTransitions.Add(new ActorPresenceTransition(runtime.SpawnAtMs, runtime, Present: true));
                if (runtime.DespawnAtMs is > 0 and var despawnAtMs)
                    _actorTransitions.Add(new ActorPresenceTransition(despawnAtMs, runtime, Present: false));
            }
        }
        _actorTransitions.Sort(static (left, right) =>
        {
            var cmp = left.AtMs.CompareTo(right.AtMs);
            if (cmp != 0)
                return cmp;
            // 同刻先 spawn 后 despawn，零长度区间最终保持离场；再用 ActorId 固定平局顺序。
            cmp = right.Present.CompareTo(left.Present);
            return cmp != 0 ? cmp : left.Actor.ActorId.CompareTo(right.Actor.ActorId);
        });
        _waypointTransitions.Sort(static (left, right) =>
        {
            var cmp = left.AtMs.CompareTo(right.AtMs);
            if (cmp != 0)
                return cmp;
            cmp = left.Actor.ActorId.CompareTo(right.Actor.ActorId);
            return cmp != 0 ? cmp : left.WaypointIndex.CompareTo(right.WaypointIndex);
        });
        _entityBuffer = new SimEntity[_actorList.Count + 1];

        // 实体必须先于 SetSchedule 铺进世界：SetSchedule 会把当前实体缓存为阶段追踪器的首帧，
        // 否则第一次可选中切换找不到 prev，TargetableChanged 类触发边会漏掉。
        var previousOverride = _world.FrameEventTimestampOverrideMs;
        _world.FrameEventTimestampOverrideMs = 0;
        try
        {
            UpdateEntities();
            _world.SetEntities(_entityBuffer.AsSpan(0, _entityCount));
        }
        finally
        {
            _world.FrameEventTimestampOverrideMs = previousOverride;
        }
        _world.SetWeather(replay.InitialWeatherId > 0 ? replay.InitialWeatherId : (byte)1);
        var effectiveSchedule = schedule
            ?? (world.Schedule.Timeline.PhaseGraph is not null || world.Schedule.Timeline.Targets.Count > 0 ? world.Schedule : null);
        if (effectiveSchedule is not null)
            _world.SetSchedule(new FightSchedule(ReplayWorldSchedule.WithoutTargets(effectiveSchedule.Timeline)));

        RecordPhaseVisit();

        void NoteMention(long actorId, long atMs)
        {
            if (!firstMention.TryGetValue(actorId, out var existing) || atMs < existing)
                firstMention[actorId] = atMs;
        }
    }

    /// <summary>已推进的战斗内毫秒数。</summary>
    public long ElapsedMs => _elapsedMs;

    /// <summary>已消费的回放事件数。</summary>
    public int AppliedEvents => _nextEventIndex;

    /// <summary>世界时间轴观测到的阶段进入记录（按发生顺序）。</summary>
    public IReadOnlyList<ReplayWorldPhaseVisit> PhaseVisits => _phaseVisits;

    /// <summary>把回放推进到战斗结束时刻。</summary>
    public void RunAll()
    {
        if (_elapsedMs < _replay.DurationMs)
            RunTo(_replay.DurationMs);
    }

    /// <summary>向世界推进指定毫秒，并在途中按事件时刻落回放事件。</summary>
    public void Advance(long deltaMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(deltaMs);
        RunTo(_elapsedMs + deltaMs);
    }

    /// <summary>推进到指定战斗内时刻（不得早于当前时刻）。</summary>
    public void RunTo(long targetMs)
    {
        if (targetMs < _elapsedMs)
            throw new ArgumentOutOfRangeException(nameof(targetMs), targetMs, $"Target {targetMs}ms precedes current {_elapsedMs}ms.");

        while (_elapsedMs < targetMs)
        {
            // 先处理当前时刻的回放事件与到期内部事件；每次 Advance 至多跨过一个世界内部求值点，避免漏记阶段进入。
            var appliedEvents = _nextEventIndex;
            var appliedTransitions = _nextActorTransitionIndex;
            var appliedWaypoints = _nextWaypointTransitionIndex;
            ApplyAndCommit(_elapsedMs);
            if (_nextEventIndex != appliedEvents
                || _nextActorTransitionIndex != appliedTransitions
                || _nextWaypointTransitionIndex != appliedWaypoints)
            {
                // 当前时刻落下的状态变化必须立刻在相同时刻求值；否则开战 0ms 事件会被推迟到下一个步长。
                _world.EvaluateTimelineAtCurrentTime();
                RecordPhaseVisit();
            }
            var queuedAtNow = _world.NextQueuedActionAtMs;
            if ((_world.NextEventAtMs >= 0 && _world.NextEventAtMs <= _elapsedMs)
                || (queuedAtNow >= 0 && queuedAtNow <= _elapsedMs))
            {
                _world.Advance(0);
                _world.EvaluateTimelineAtCurrentTime();
                RecordPhaseVisit();
                continue;
            }

            var next = Math.Min(targetMs, _elapsedMs + _stepMs);
            if (_world.NextEventAtMs > _elapsedMs)
                next = Math.Min(next, _world.NextEventAtMs);
            var queuedAt = _world.NextQueuedActionAtMs;
            if (queuedAt > _elapsedMs)
                next = Math.Min(next, queuedAt);
            if (_nextEventIndex < _events.Count)
            {
                var eventAt = _events[_nextEventIndex].AtMs;
                if (eventAt > _elapsedMs)
                    next = Math.Min(next, eventAt);
            }
            if (_nextActorTransitionIndex < _actorTransitions.Count)
            {
                var transitionAt = _actorTransitions[_nextActorTransitionIndex].AtMs;
                if (transitionAt > _elapsedMs)
                    next = Math.Min(next, transitionAt);
            }
            if (_nextWaypointTransitionIndex < _waypointTransitions.Count)
            {
                var waypointAt = _waypointTransitions[_nextWaypointTransitionIndex].AtMs;
                if (waypointAt > _elapsedMs)
                    next = Math.Min(next, waypointAt);
            }

            if (next <= _elapsedMs)
                break;

            ApplyAndCommit(next);
            _world.Advance(next - _elapsedMs);
            _elapsedMs = next;
            if (_drainUnpublishedEvents)
                DrainUnpublishedEvents();
            RecordPhaseVisit();
        }
    }

    private void ApplyAndCommit(long timeMs)
    {
        var previousOverride = _world.FrameEventTimestampOverrideMs;
        _world.FrameEventTimestampOverrideMs = timeMs;
        try
        {
            ApplyActorTransitionsUpTo(timeMs);
            ApplyWaypointTransitionsUpTo(timeMs);
            ApplyEventsUpTo(timeMs);
            CommitPendingState();
        }
        finally
        {
            _world.FrameEventTimestampOverrideMs = previousOverride;
        }
    }

    private void BuildCastPairs()
    {
        var startsByKey = new Dictionary<(long SourceId, uint ActionId), List<int>>();
        var effectsByKey = new Dictionary<(long SourceId, uint ActionId), List<int>>();
        for (var index = 0; index < _events.Count; index++)
        {
            var replayEvent = _events[index];
            var key = (replayEvent.SourceActorId, replayEvent.ActionId);
            var map = replayEvent.Kind switch
            {
                ReplayTimelineEventKind.CastStarted => startsByKey,
                ReplayTimelineEventKind.ActionEffect => effectsByKey,
                _ => null,
            };
            if (map is null || replayEvent.ActionId == 0)
                continue;
            if (!map.TryGetValue(key, out var list))
                map[key] = list = [];
            list.Add(index);
        }

        foreach (var (key, starts) in startsByKey)
        {
            if (!effectsByKey.TryGetValue(key, out var effects))
                continue;
            var effectCursor = 0;
            for (var startIndex = 0; startIndex < starts.Count; startIndex++)
            {
                var startEventIndex = starts[startIndex];
                while (effectCursor < effects.Count && effects[effectCursor] <= startEventIndex)
                    effectCursor++;
                var nextStartIndex = startIndex + 1 < starts.Count ? starts[startIndex + 1] : int.MaxValue;
                if (effectCursor >= effects.Count || effects[effectCursor] >= nextStartIndex)
                    continue;

                var effectEventIndex = effects[effectCursor++];
                // 同毫秒开始并完成的读条只落一次性开始边与效果；不配对持久读条状态。
                if (_events[effectEventIndex].AtMs <= _events[startEventIndex].AtMs)
                    continue;
                _castFinishByStartIndex[startEventIndex] = effectEventIndex;
                _castFinishByEffectIndex[effectEventIndex] = startEventIndex;
            }
        }
    }

    private void CommitPendingState()
    {
        if (_entitiesDirty)
        {
            UpdateEntities();
            _world.SetEntities(_entityBuffer.AsSpan(0, _entityCount));
            _entitiesDirty = false;
        }

        for (var index = 0; index < _pendingEffects.Count; index++)
        {
            var effect = _pendingEffects[index];
            if (_actors.TryGetValue(effect.SourceActorId, out var caster))
            {
                Vector3? effectPosition = effect.X.HasValue && effect.Z.HasValue
                    ? new Vector3(effect.X.Value, 0f, effect.Z.Value)
                    : null;
                _world.EmitNpcActionEffect(
                    caster.ObjectId,
                    effect.ActionId,
                    MapObjectId(effect.TargetActorId),
                    effect.AuxValue,
                    effectPosition);
            }
        }
        _pendingEffects.Clear();
    }

    private void DrainUnpublishedEvents()
    {
        while (true)
        {
            var written = _world.CopyEvents(long.MinValue, _elapsedMs, _frameEventBuffer, out var loss);
            if (written > 0)
                _world.OnPublished();
            if (loss.Kind != EventLossKind.Partial)
                break;
        }
    }

    private void ApplyEventsUpTo(long timeMs)
    {
        while (_nextEventIndex < _events.Count && _events[_nextEventIndex].AtMs <= timeMs)
        {
            var eventIndex = _nextEventIndex;
            var replayEvent = _events[_nextEventIndex++];
            var actorMapped = _actors.TryGetValue(replayEvent.SourceActorId, out var actor);
            if (actorMapped)
            {
                // EventObj 的生成/销毁事件是权威生命周期边：允许同一 ActorId 离场后再次入场。
                if (replayEvent.Kind == ReplayTimelineEventKind.EventObjSpawn)
                {
                    actor!.SetEventLifecycle(present: true);
                    actor.IsDead = false;
                    actor.IsCasting = false;
                    actor.CastActionId = 0;
                    actor.CastTargetId = null;
                    _entitiesDirty = true;
                    MarkPresent(actor);
                }
                else if (replayEvent.Kind == ReplayTimelineEventKind.EventObjDespawn)
                {
                    actor!.SetEventLifecycle(present: false);
                    _entitiesDirty = true;
                    if (actor.Present)
                    {
                        _entitiesDirty = true;
                        actor.Present = false;
                        actor.IsCasting = false;
                        actor.CastActionId = 0;
                        actor.CastTargetId = null;
                    }
                }
            }
            var targetActorId = replayEvent.TargetActorId;
            ReplayActorRuntime? targetActor = null;
            var targetMapped = targetActorId is { } tid && _actors.TryGetValue(tid, out targetActor);
            var actorPresent = actorMapped && actor!.IsPresentAt(replayEvent.AtMs);
            var targetPresent = targetMapped && targetActor!.IsPresentAt(replayEvent.AtMs);
            if (actorPresent)
                MarkPresent(actor!);
            if (targetPresent)
                MarkPresent(targetActor!);

            ApplyHp(replayEvent.SourceActorId, replayEvent.SourceHp, replayEvent.SourceMaxHp, replayEvent.AtMs);
            if (targetActorId is { } hpTargetId)
                ApplyHp(hpTargetId, replayEvent.TargetHp, replayEvent.TargetMaxHp, replayEvent.AtMs);

            switch (replayEvent.Kind)
            {
                case ReplayTimelineEventKind.CastStarted:
                    if (actor is null || !actorPresent || replayEvent.ActionId == 0)
                        break;
                    if (_dropFirstCastPending && replayEvent.ActionId == _dropFirstCast)
                    {
                        _dropFirstCastPending = false;
                        break;
                    }
                    if (!_castFinishByStartIndex.ContainsKey(eventIndex))
                    {
                        _world.EmitNpcCastStarted(actor.ObjectId, replayEvent.ActionId, MapObjectId(replayEvent.TargetActorId));
                        break;
                    }
                    _entitiesDirty = true;
                    actor.IsCasting = true;
                    actor.CastActionId = replayEvent.ActionId;
                    actor.CastTargetId = replayEvent.TargetActorId;
                    break;

                case ReplayTimelineEventKind.ActionEffect:
                    if (actor is null || !actorPresent || replayEvent.ActionId == 0)
                        break;
                    if (_castFinishByEffectIndex.ContainsKey(eventIndex) && actor.IsCasting && actor.CastActionId == replayEvent.ActionId)
                    {
                        _entitiesDirty = true;
                        actor.IsCasting = false;
                        actor.CastActionId = 0;
                        actor.CastTargetId = null;
                    }
                    _pendingEffects.Add(replayEvent);
                    break;

                case ReplayTimelineEventKind.StatusApplied:
                    if (replayEvent.ActionId == 0
                        || !_actors.TryGetValue(replayEvent.TargetActorId ?? replayEvent.SourceActorId, out var statusTarget)
                        || !statusTarget.IsPresentAt(replayEvent.AtMs))
                        break;
                    _world.ApplyNpcStatus(
                        statusTarget.ObjectId,
                        replayEvent.ActionId,
                        MapObjectId(replayEvent.SourceActorId),
                        durationMs: null,
                        stacks: (byte)Math.Clamp(replayEvent.AuxValue > 0 ? replayEvent.AuxValue : 1, 1, 255));
                    break;

                case ReplayTimelineEventKind.StatusRemoved:
                    if (replayEvent.ActionId == 0
                        || !_actors.TryGetValue(replayEvent.TargetActorId ?? replayEvent.SourceActorId, out var removedFrom)
                        || !removedFrom.IsPresentAt(replayEvent.AtMs))
                        break;
                    _world.RemoveNpcStatus(removedFrom.ObjectId, replayEvent.ActionId);
                    break;

                case ReplayTimelineEventKind.TargetabilityChanged:
                    if (!_actors.TryGetValue(replayEvent.TargetActorId ?? replayEvent.SourceActorId, out var targetableActor)
                        || !targetableActor.IsPresentAt(replayEvent.AtMs))
                        break;
                    var targetable = replayEvent.AuxValue != 0;
                    if (targetableActor.IsTargetable != targetable)
                    {
                        _entitiesDirty = true;
                        targetableActor.IsTargetable = targetable;
                    }
                    break;

                case ReplayTimelineEventKind.Death:
                    if (_actors.TryGetValue(replayEvent.TargetActorId ?? replayEvent.SourceActorId, out var deadActor)
                        && deadActor.IsPresentAt(replayEvent.AtMs)
                        && !deadActor.IsDead)
                    {
                        _entitiesDirty = true;
                        deadActor.IsDead = true;
                        deadActor.IsTargetable = false;
                        deadActor.IsCasting = false;
                        deadActor.CastActionId = 0;
                        deadActor.CastTargetId = null;
                    }
                    break;

                case ReplayTimelineEventKind.EventObjSpawn:
                case ReplayTimelineEventKind.EventObjDespawn:
                    break;

                case ReplayTimelineEventKind.WeatherChanged:
                    _world.SetWeather((byte)Math.Clamp(replayEvent.AuxValue == 0 ? 1u : replayEvent.AuxValue, 1u, 255u));
                    break;

                case ReplayTimelineEventKind.Headmarker:
                    if (_actors.TryGetValue(replayEvent.TargetActorId ?? replayEvent.SourceActorId, out var headmarkerTarget)
                        && replayEvent.ActionId != 0
                        && headmarkerTarget.IsPresentAt(replayEvent.AtMs))
                        _world.EmitHeadmarker(headmarkerTarget.ObjectId, replayEvent.ActionId, actorPresent ? actor!.ObjectId : 0);
                    break;

                case ReplayTimelineEventKind.Tether:
                    if (actorPresent && replayEvent.ActionId != 0)
                        _world.EmitTether(actor!.ObjectId, MapObjectId(replayEvent.TargetActorId) ?? 0UL, replayEvent.ActionId);
                    break;

                case ReplayTimelineEventKind.NpcYell:
                    if (actorPresent && replayEvent.ActionId <= ushort.MaxValue)
                        _world.EmitNpcYell(actor!.ObjectId, (ushort)replayEvent.ActionId);
                    break;

                case ReplayTimelineEventKind.PlayActionTimeline:
                    if (actorPresent && replayEvent.ActionId != 0)
                        _world.EmitPlayActionTimeline(actor!.ObjectId, replayEvent.ActionId);
                    break;

                case ReplayTimelineEventKind.MapEffect:
                    _world.EmitMapEffect(
                        replayEvent.MapEffectIndex,
                        replayEvent.MapEffectState != 0 ? replayEvent.MapEffectState : replayEvent.ActionId);
                    break;
            }
        }
    }

    private void ApplyHp(long actorId, long? current, long? max, long atMs)
    {
        if (current is not { } currentHp || max is not { } maxHp || maxHp <= 0 || currentHp < 0 || currentHp > maxHp)
            return;
        if (!_actors.TryGetValue(actorId, out var actor))
            return;
        if (!actor.IsPresentAt(atMs))
            return;
        var newMax = (uint)Math.Min(uint.MaxValue, maxHp);
        var newCurrent = (uint)Math.Min(newMax, currentHp);
        if (actor.MaxHp == newMax && actor.CurrentHp == newCurrent)
            return;
        _entitiesDirty = true;
        actor.MaxHp = newMax;
        actor.CurrentHp = newCurrent;
    }

    private void ApplyActorTransitionsUpTo(long timeMs)
    {
        while (_nextActorTransitionIndex < _actorTransitions.Count
            && _actorTransitions[_nextActorTransitionIndex].AtMs <= timeMs)
        {
            var transition = _actorTransitions[_nextActorTransitionIndex++];
            var actor = transition.Actor;
            if (actor.HasEventLifecycle && transition.Present)
                continue;
            if (transition.Present)
            {
                actor.IsDead = false;
                MarkPresent(actor);
                continue;
            }

            if (!actor.Present)
                continue;
            _entitiesDirty = true;
            actor.Present = false;
            actor.IsCasting = false;
            actor.CastActionId = 0;
            actor.CastTargetId = null;
        }
    }

    private void ApplyWaypointTransitionsUpTo(long timeMs)
    {
        while (_nextWaypointTransitionIndex < _waypointTransitions.Count
            && _waypointTransitions[_nextWaypointTransitionIndex].AtMs <= timeMs)
        {
            var transition = _waypointTransitions[_nextWaypointTransitionIndex++];
            var actor = transition.Actor;
            if (actor.MaxHp > 0 && actor.IsPresentAt(transition.AtMs))
                ApplyHp(actor.ActorId, transition.CurrentHp, actor.MaxHp, transition.AtMs);
        }
    }

    private void MarkPresent(ReplayActorRuntime actor)
    {
        if (actor.Present)
            return;
        actor.Present = true;
        _entitiesDirty = true;
    }

    private void UpdateEntities()
    {
        var player = _world.Player;
        _entityBuffer[0] = new SimEntity(
            new EntitySnapshot(
                player.ObjectId,
                (uint)player.Job,
                CombatEntityCategory.PartyMember,
                player.PositionYalms,
                player.HitboxRadiusYalms,
                player.FacingRadians,
                player.IsMoving,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: false,
                IsDead: player.IsDead,
                InCombat: true,
                player.CurrentHp,
                player.MaxHp,
                player.CurrentMp,
                player.MaxMp,
                CurrentTargetObjectId: 0),
            player.Name)
        {
            ObjectKind = SimObjectKind.Pc,
        };

        var count = 1;
        for (var actorIndex = 0; actorIndex < _actorList.Count; actorIndex++)
        {
            var actor = _actorList[actorIndex];
            if (!actor.Present)
                continue;
            _entityBuffer[count++] = new SimEntity(
                new EntitySnapshot(
                    actor.ObjectId,
                    actor.DataId,
                    CombatEntityCategory.Hostile,
                    new Vector3(0f, 0f, 2.5f),
                    1f,
                    0f,
                    IsMoving: false,
                    actor.IsCasting,
                    actor.IsCasting ? actor.CastActionId : null,
                    CastRemainingMs: null,
                    actor.IsTargetable,
                    IsHostile: true,
                    actor.IsDead,
                    InCombat: true,
                    actor.CurrentHp,
                    actor.MaxHp,
                    CurrentMp: null,
                    MaxMp: null,
                    CurrentTargetObjectId: player.ObjectId)
                {
                    IsBoss = actor.IsBoss,
                    CastTargetObjectId = actor.IsCasting ? MapObjectId(actor.CastTargetId) : null,
                },
                actor.Name)
            {
                ObjectKind = actor.IsEventObject ? SimObjectKind.EventObj : SimObjectKind.BattleNpc,
            };
        }
        _entityCount = count;
    }

    private void RecordPhaseVisit()
    {
        var phaseId = _world.CurrentPhaseId;
        if (phaseId is null)
            return;
        var transitionCount = _world.PhaseTransitionCount;
        if (transitionCount == _lastRecordedTransitionCount
            && string.Equals(_lastRecordedPhaseId, phaseId, StringComparison.Ordinal))
            return;

        _phaseVisits.Add(new ReplayWorldPhaseVisit(phaseId, _elapsedMs, _world.PhaseElapsedMs));
        _lastRecordedPhaseId = phaseId;
        _lastRecordedTransitionCount = transitionCount;
    }

    private ulong? MapObjectId(long? actorId) =>
        actorId is { } id && _actors.TryGetValue(id, out var actor) ? actor.ObjectId : null;

    private sealed class ReplayActorRuntime
    {
        public ReplayActorRuntime(ReplayActorTrack track, ulong objectId)
        {
            ActorId = track.ActorId;
            DataId = track.DataId;
            Name = string.IsNullOrWhiteSpace(track.Name) ? $"Replay-{track.ActorId}" : track.Name;
            IsBoss = track.Kind == ReplayEntityKind.Boss;
            IsEventObject = track.Kind == ReplayEntityKind.EventObj;
            ObjectId = objectId;
            MaxHp = track.MaxHp;
            CurrentHp = MaxHp;
            IsTargetable = track.InitialTargetable;
            SpawnAtMs = track.SpawnAtMs;
            DespawnAtMs = track.DespawnAtMs;
        }

        public long ActorId { get; }

        public uint DataId { get; }

        public string Name { get; }

        public bool IsBoss { get; }

        public bool IsEventObject { get; }

        public ulong ObjectId { get; }

        public bool Present { get; set; }

        public bool IsTargetable { get; set; } = true;

        public bool IsDead { get; set; }

        public bool IsCasting { get; set; }

        public uint CastActionId { get; set; }

        public long? CastTargetId { get; set; }

        public long SpawnAtMs { get; }

        public long? DespawnAtMs { get; }

        public bool IsPresentAt(long atMs) =>
            HasEventLifecycle
                ? _eventLifecyclePresent
                : atMs >= SpawnAtMs && (!DespawnAtMs.HasValue || atMs < DespawnAtMs.Value);

        public bool HasEventLifecycle { get; private set; }

        private bool _eventLifecyclePresent;

        public void SetEventLifecycle(bool present)
        {
            HasEventLifecycle = true;
            _eventLifecyclePresent = present;
        }

        public uint CurrentHp { get; set; }

        public uint MaxHp { get; set; }
    }

    private readonly record struct ActorPresenceTransition(long AtMs, ReplayActorRuntime Actor, bool Present);

    private readonly record struct ActorWaypointTransition(long AtMs, ReplayActorRuntime Actor, long CurrentHp, int WaypointIndex);
}
