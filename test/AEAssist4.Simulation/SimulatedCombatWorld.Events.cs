using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

namespace AEAssist4.Simulation;

// 离散事件：队列、推进循环、成批处理与各事件的处理器。`SimulatedCombatWorld` 的这一部分。
//
// 时间只在事件时刻前进。推进 = 结算到下一个切点（事件时刻或排队动作的放出时刻）→ 成批处理该时刻的
// 全部事件 → 再结算。求值不在世界里发生：世界只负责把状态推到事件时刻并处理离散的那几件事
// （跳一跳 DoT、到期一条状态、放出一发排队动作、重排下一个事件）。
public sealed partial class SimulatedCombatWorld
{
    // 事件队列初始容量与上限：初始 1024 避开 LOH，按需翻倍扩容至 32768；达到上限抛异常而不是丢，见 `WorldEventQueue.Push`。
    private const int InitialEventCapacity = 1024;
    private const int EventCapacity = 32768;

    // 诊断用的"最近一批"只留前若干条；计数仍是全量。
    private const int LastBatchCapacity = 256;

    // 同一时刻的批处理最多收敛这么多轮。正常一轮就结束；超过说明某个处理器在 `now` 上自我重排。
    private const int BatchRoundLimit = 4096;

    private readonly WorldEventQueue _events = new(InitialEventCapacity, EventCapacity);
    private readonly WorldEvent[] _lastBatch = new WorldEvent[LastBatchCapacity];
    private int _lastBatchSize;
    private long _nextEventSequence;

    // 状态实例号：刷新会换新号，于是"旧事件按实例号查不到"这件事本身就是失效判据。
    private uint _nextStatusInstance;

    // 已经排过的量谱边界（-1 = 当前没有）。用来避免每次结算都重复入队。
    private long _scheduledProcAtMs = -1;
    private long _scheduledGaugeAtMs = -1;

    /// <summary>累计入队的事件数（`Reset` 归零）。</summary>
    public int EmittedEvents { get; private set; }

    /// <summary>累计被消费的事件数（`Reset` 归零）。陈旧事件也算消费。</summary>
    public int ConsumedEvents { get; private set; }

    /// <summary>队列里还排着的事件数。不变量：`EmittedEvents == ConsumedEvents + PendingEvents`。</summary>
    public int PendingEvents => _events.Count;

    /// <summary>最近一次批处理消费的事件总数（含陈旧事件）。</summary>
    public int LastBatchSize => _lastBatchSize;

    /// <summary>最近一批的事件（最多 `LastBatchCapacity` 条，按消费顺序）。</summary>
    public ReadOnlySpan<WorldEvent> LastBatchEvents =>
        _lastBatch.AsSpan(0, Math.Min(_lastBatchSize, LastBatchCapacity));

    /// <summary>下一条事件的时刻；没有事件时是 -1。</summary>
    public long NextEventAtMs => _events.TryPeek(out var next) ? next.TimeMs : -1;

    /// <summary>读下一条事件（不消费）。</summary>
    public bool TryPeekNextEvent(out WorldEvent next) => _events.TryPeek(out next);

    /// <summary>
    /// 推进到下一条事件时刻并成批处理完该时刻事件；无事件时返回 false（供事件驱动宿主作为单次求值节拍）。
    /// </summary>
    public bool AdvanceToNextEvent()
    {
        if (!_events.TryPeek(out var next))
            return false;
        AdvanceUntil(next.TimeMs);
        return true;
    }

    /// <summary>
    /// 推进到下一个"停点"（事件、排队出手、倒计时归零或 <paramref name="limitMs"/> 先到），返回 true 表示时间前进且宿主应求值一次（供事件驱动训练/评估宿主使用）。
    /// </summary>
    public bool AdvanceToNextStop(long limitMs)
    {
        var now = _clock.ElapsedMs;
        if (limitMs < now)
            throw new ArgumentOutOfRangeException(nameof(limitMs), $"停点上界 {limitMs} 早于当前时刻 {now}");

        var target = limitMs;
        if (_events.TryPeek(out var next) && next.TimeMs < target)
            target = next.TimeMs;
        var fireAt = EarliestFireAtMs();
        if (fireAt >= 0 && fireAt < target)
            target = fireAt;
        if (_encounter.CountdownRemainingMs is { } countdown && countdown > 0 && now + countdown < target)
            target = now + countdown;

        if (target <= now)
        {
            // 停在当下：这一毫秒还有事件或排队动作没处理（上一帧求值时挂上的 0 时长状态、
            // 刚排进队列又立刻到点的动作）。处理完再让宿主求值，绝不能把它当成"没有停点"跳过。
            ResetPhaseEvalMemo();
            return ProcessDueBatch();
        }
        AdvanceUntil(target);
        return true;
    }

    /// <summary>
    /// 推进到指定时刻。中途在每个事件时刻与排队动作的放出时刻切成一段：先线性结算，再成批处理。
    /// 与"一次推进多少"无关：同一个目标时刻，不管切几刀，结果一致。
    /// </summary>
    public long AdvanceUntil(long targetMs)
    {
        if (targetMs < _clock.ElapsedMs)
            throw new ArgumentOutOfRangeException(nameof(targetMs),
                $"目标时刻 {targetMs} 早于当前时刻 {_clock.ElapsedMs}");

        ResetPhaseEvalMemo();
        var consumedAtStart = ConsumedEvents;
        while (_clock.ElapsedMs < targetMs)
        {
            var stop = targetMs;
            if (_events.TryPeek(out var next) && next.TimeMs < stop)
                stop = next.TimeMs;
            var fireAt = EarliestFireAtMs();
            if (fireAt >= 0 && fireAt < stop)
                stop = fireAt;
            if (stop > _clock.ElapsedMs)
                AdvanceCore(stop - _clock.ElapsedMs);
            ProcessDueBatch();
        }

        // 只在"这一刀一个事件都没消费"时补一次：`Advance(0)` 要把当下这一毫秒的事件处理掉；
        // 而正常落在事件时刻的那一刀已经在循环里处理过了，再补一次只会把 `LastBatchEvents` 清空。
        if (ConsumedEvents == consumedAtStart)
            ProcessDueBatch();
        return _clock.ElapsedMs;
    }

    /// <summary>将当前时刻的全部事件按全序成批处理，并在全部事件处理完毕后放出到点的排队动作。</summary>
    /// <returns>这一毫秒是否真的消费了事件或放出了排队动作；false 表示无事可做。</returns>
    private bool ProcessDueBatch()
    {
        var now = _clock.ElapsedMs;
        var batch = 0;
        var fired = 0;
        for (var round = 0; round < BatchRoundLimit; round++)
        {
            var consumedThisRound = 0;
            while (_events.TryPeek(out var next) && next.TimeMs <= now)
            {
                _events.TryPop(out next);
                ConsumedEvents++;
                if (batch < LastBatchCapacity)
                    _lastBatch[batch] = next;
                batch++;
                consumedThisRound++;
                HandleEvent(next);
            }

            // 放出动作可能产生落在同一毫秒的事件（例如 GCD 只剩不到 500ms 时的排队窗口）：
            // 下一轮会把它们一起消费掉，保证"同一时刻一次性成批"。
            var firedThisRound = FireDueQueued();
            fired += firedThisRound;
            if (consumedThisRound == 0 && firedThisRound == 0)
                break;
        }

        if (batch == 0)
        {
            // 没有事件可消费时保留上一批的读数：`LastBatchEvents` 是"最近处理过的那一批"，
            // 不是"最近一次调用有没有事做"。清空只发生在 `ClearEvents()`。
            return fired > 0;
        }

        _lastBatchSize = batch;
        if (_events.TryPeek(out var leftover) && leftover.TimeMs <= now)
            throw new InvalidOperationException($"同一时刻的事件批处理没有收敛：{leftover.Kind} @ {leftover.TimeMs}");
        if (_schedule.Timeline.PhaseGraph is { } graph && _phaseIndex >= 0)
        {
            AdvancePhaseGraph(graph, now);
            var window = _schedule.WindowAt(now) | ActivePhaseGlobalWindowAt(now);
            if (window != _window)
                ApplyWindow(window);
        }
        return true;
    }

    private void HandleEvent(in WorldEvent value)
    {
        switch (value.Kind)
        {
            case WorldEventKind.DotTick:
                HandleDotTick(value);
                break;
            case WorldEventKind.BuffExpire:
            case WorldEventKind.DebuffExpire:
                HandleStatusExpire(value);
                break;
            case WorldEventKind.ProcTick:
                _scheduledProcAtMs = -1;
                RefreshGaugeEvents();
                break;
            case WorldEventKind.GaugeBoundary:
                _scheduledGaugeAtMs = -1;
                RefreshGaugeEvents();
                break;
            case WorldEventKind.CastComplete:
                HandleCastComplete(value);
                break;
            case WorldEventKind.NpcCastComplete:
                HandleNpcCastComplete(value);
                break;
            case WorldEventKind.StatusLand:
                HandleStatusLand(value);
                break;
            case WorldEventKind.ActionEffectLand:
                HandleActionEffectLand(value);
                break;
            case WorldEventKind.RemoveOwnedStatus:
                RemoveOwnedStatus((uint)value.SourceOrdinal);
                break;
            default:
                // 其余都是求值点：状态已经在结算里按精确时刻落定，这里不做任何离散动作。
                break;
        }
    }

    // ── 入队 ────────────────────────────────────────────────────────

    private void Enqueue(WorldEventKind kind, long atMs, int sourceOrdinal)
    {
        // 早于现在的时刻没有意义：把它钳到当下，保证 `AdvanceUntil` 的切点单调。
        if (atMs < _clock.ElapsedMs)
            atMs = _clock.ElapsedMs;
        _events.Push(new WorldEvent(atMs, kind, sourceOrdinal, _nextEventSequence++));
        EmittedEvents++;
    }

    private void EnqueueIfDue(WorldEventKind kind, long atMs, int sourceOrdinal)
    {
        if (atMs >= _clock.ElapsedMs)
            Enqueue(kind, atMs, sourceOrdinal);
    }

    private void ClearEvents()
    {
        _events.Clear();
        EmittedEvents = 0;
        ConsumedEvents = 0;
        _lastBatchSize = 0;
        _nextEventSequence = 0;
        _nextStatusInstance = 0;
        _scheduledProcAtMs = -1;
        _scheduledGaugeAtMs = -1;
        Array.Clear(_landings, 0, _landingCount);
        _landingCount = 0;
        _landingFreeHead = -1;
        Array.Clear(_effectLandings, 0, _effectLandingCount);
        _effectLandingCount = 0;
        _effectLandingFreeHead = -1;
    }

    // ── 状态落地 ────────────────────────────────────────────────────

    private const int LandingSlotMask = EventCapacity - 1;
    private const int LandingGenShift = 15;
    private const uint LandingGenMask = 0xFFFFu;

    // Captured status landing entry with intrusive free-list slot recycling and generation guard.
    private readonly record struct StatusLanding(
        ulong Host,
        SimulatedAppliedStatus Status,
        CapturedStatusSnapshot Snapshot,
        bool AllowDeadHost,
        bool Pending,
        int NextFree,
        uint Generation);

    private void ScheduleStatusLanding(ulong host, in SimulatedAppliedStatus status, bool allowDeadHost = false)
    {
        int slot;
        if (_landingFreeHead >= 0)
        {
            slot = _landingFreeHead;
            _landingFreeHead = _landings[slot].NextFree;
        }
        else
        {
            if (_landingCount >= _landings.Length)
            {
                if (_landings.Length >= EventCapacity)
                    throw new InvalidOperationException("Status landing table is full (see EventCapacity).");
                Array.Resize(ref _landings, Math.Min(_landings.Length * 2, EventCapacity));
            }
            slot = _landingCount++;
        }

        var generation = _landings[slot].Generation;
        _landings[slot] = new StatusLanding(
            host,
            status,
            CaptureSnapshotFor(in status, host),
            allowDeadHost,
            Pending: true,
            NextFree: -1,
            Generation: generation);
        var delayMs = Math.Max(StatusLandDelayMs, EffectLandDelayMs);
        Enqueue(WorldEventKind.StatusLand, _clock.ElapsedMs + delayMs, ((int)generation << LandingGenShift) | slot);
    }

    private readonly record struct ActionEffectLanding(
        ulong ActorId,
        JobId Job,
        uint ActionId,
        SimulatedActionSpec Spec,
        ulong StatusTarget,
        float Potency,
        int Hits,
        float DamageMultiplier,
        DirectDamageSnapshot HitSnapshot,
        ulong GaugeEffectMask,
        bool[]? ExtraGaugeEffectMask,
        bool Pending,
        int NextFree,
        uint Generation);

    private void ScheduleActionEffectLanding(
        uint actionId,
        in SimulatedActionSpec spec,
        ulong statusTarget,
        float potency,
        int hits,
        float damageMultiplier,
        in DirectDamageSnapshot hitSnapshot,
        ulong gaugeEffectMask,
        bool[]? extraGaugeEffectMask)
    {
        int slot;
        if (_effectLandingFreeHead >= 0)
        {
            slot = _effectLandingFreeHead;
            _effectLandingFreeHead = _effectLandings[slot].NextFree;
        }
        else
        {
            if (_effectLandingCount >= _effectLandings.Length)
            {
                if (_effectLandings.Length >= EventCapacity)
                    throw new InvalidOperationException("Action effect landing table is full (see EventCapacity).");
                Array.Resize(ref _effectLandings, Math.Min(_effectLandings.Length * 2, EventCapacity));
            }
            slot = _effectLandingCount++;
        }

        var generation = _effectLandings[slot].Generation;
        _effectLandings[slot] = new ActionEffectLanding(
            _player.ObjectId,
            _player.Job,
            actionId,
            spec,
            statusTarget,
            potency,
            hits,
            damageMultiplier,
            hitSnapshot,
            gaugeEffectMask,
            extraGaugeEffectMask,
            Pending: true,
            NextFree: -1,
            Generation: generation);
        Enqueue(WorldEventKind.ActionEffectLand, _clock.ElapsedMs + EffectLandDelayMs, ((int)generation << LandingGenShift) | slot);
    }

    private void HandleActionEffectLand(in WorldEvent value)
    {
        var slot = value.SourceOrdinal & LandingSlotMask;
        var generation = (uint)(value.SourceOrdinal >>> LandingGenShift);
        if (slot < 0 || slot >= _effectLandingCount)
            return;
        ref var landing = ref _effectLandings[slot];
        if (!landing.Pending || landing.Generation != generation)
            return;
        var copy = landing;
        landing = new ActionEffectLanding
        {
            NextFree = _effectLandingFreeHead,
            Generation = (generation + 1u) & LandingGenMask
        };
        _effectLandingFreeHead = slot;
        if (copy.ActorId != _player.ObjectId || copy.Job != _player.Job || _player.IsDead)
            return;
        var spec = copy.Spec;
        ApplySettledActionEffects(
            copy.ActionId,
            in spec,
            copy.StatusTarget,
            copy.Potency,
            copy.Hits,
            copy.DamageMultiplier,
            copy.HitSnapshot,
            copy.GaugeEffectMask,
            copy.ExtraGaugeEffectMask);
    }

    private void HandleStatusLand(in WorldEvent value)
    {
        var slot = value.SourceOrdinal & LandingSlotMask;
        var generation = (uint)(value.SourceOrdinal >>> LandingGenShift);
        if (slot < 0 || slot >= _landingCount)
            return;
        ref var landing = ref _landings[slot];
        if (!landing.Pending || landing.Generation != generation)
            return;
        var host = landing.Host;
        var status = landing.Status;
        var snapshot = landing.Snapshot;
        var allowDeadHost = landing.AllowDeadHost;
        landing = new StatusLanding
        {
            NextFree = _landingFreeHead,
            Generation = (generation + 1u) & LandingGenMask
        };
        _landingFreeHead = slot;
        if (allowDeadHost ? !IsStatusHostPresent(host) : !IsStatusHostAlive(host))
            return;
        ApplyStatus(host, in status, in snapshot);
    }

    private void HandleCastComplete(in WorldEvent value)
    {
        if (_castingActionId == 0 || value.SourceOrdinal != _castGeneration || _castRemainingMs > 0)
            return;
        if (IsActiveCastInterrupted())
        {
            CancelActiveCast(refundRecast: true);
            return;
        }

        var cast = _activeCast;
        _castingActionId = 0;
        _castRemainingMs = 0;
        _activeCast = default;
        _castGeneration++;

        _animationLockMs = MathF.Max(_animationLockMs, PostCastAnimationLockMs);
        ScheduleAnimationLockEvent();

        var spec = cast.Spec;
        var hasLoc = cast.Target.Kind == AEAssist4.Framework.MemApi.ResolvedActionTargetKind.Location;
        SettleActionEffects(cast.ActionId, in spec, cast.StatusTarget, consumedInstantStatus: false,
            hasTargetLocation: hasLoc,
            targetLocation: hasLoc ? cast.Target.Location : default);
    }

    private bool IsStatusHostAlive(ulong host)
    {
        if (host == _player.ObjectId)
            return !_player.IsDead;
        if (IsTimelineTargetGoneAt(host, _clock.ElapsedMs))
            return false;
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId == host)
                return _entities[index].Snapshot.IsDead != true;
        }
        for (var index = 0; index < _partyCount; index++)
        {
            if (_party[index].ObjectId == host)
                return _party[index].IsDead != true;
        }
        return false;
    }

    private bool IsStatusHostPresent(ulong host)
    {
        if (host == _player.ObjectId)
            return true;
        if (IsTimelineTargetGoneAt(host, _clock.ElapsedMs))
            return false;
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId == host)
                return true;
        }
        for (var index = 0; index < _partyCount; index++)
        {
            if (_party[index].ObjectId == host)
                return true;
        }
        return false;
    }

    // ── 复唱/动画锁/读条 ────────────────────────────────────────────

    // 复唱组当前这一轮转好的时刻排一条；GCD 组额外排"GCD 就绪"与"提前 500ms 开队"。
    // 只在改变复唱状态的入口调用（用掉一层、量谱推进复唱、铺中间态）。
    private void ScheduleRecastEvents(ushort group)
    {
        var index = IndexOfKey<RecastState, ushort, RecastGroupSelector>(_recasts, _recastCount, group);
        if (index < 0)
            return;
        var readyIn = _recasts[index].ReadyInMs;
        if (readyIn <= 0)
            return;

        var readyAt = _clock.ElapsedMs + readyIn;
        Enqueue(WorldEventKind.CooldownReady, readyAt, group);
        if (group != _timing.GcdRecastGroup)
            return;
        Enqueue(WorldEventKind.GcdReady, readyAt, group);
        Enqueue(WorldEventKind.InputQueueOpen, readyAt - QueueWindowMs, group);
    }

    private void ScheduleAnimationLockEvent()
    {
        if (_animationLockMs <= 0f)
            return;
        Enqueue(WorldEventKind.AnimationLockEnd,
            _clock.ElapsedMs + (long)MathF.Ceiling(_animationLockMs), 0);
    }

    private void ScheduleCastEvent(int generation)
    {
        if (_castRemainingMs <= 0)
            return;
        Enqueue(WorldEventKind.CastComplete, _clock.ElapsedMs + _castRemainingMs, generation);
    }

    // ── 状态：跳伤与到期 ───────────────────────────────────────────

    // 为一条刚挂上/刚刷新的状态排它自己的事件：下一次全局 3 秒网格上的跳伤，以及到期边。
    private void ScheduleStatusEvents(int index)
    {
        var runtime = _statusRuntimes[index];
        var expiresAt = runtime.ExpiresAtMs;
        var now = _clock.ElapsedMs;

        if (runtime.IsDot || runtime.MpPerTick > 0)
        {
            var tickAt = NextDotTickAt(now);
            if (expiresAt < 0 || tickAt <= expiresAt)
                Enqueue(WorldEventKind.DotTick, tickAt, (int)runtime.InstanceId);
        }

        if (expiresAt < 0)
            return;
        var kind = _statuses[index].TargetObjectId == _player.ObjectId
            ? WorldEventKind.BuffExpire
            : WorldEventKind.DebuffExpire;
        Enqueue(kind, expiresAt, (int)runtime.InstanceId);
    }

    // 下一次全局 DoT 网格时刻（节拍来自职业定义，中立默认 3 秒）。相位 0 表示刚跳过，下一次要整整一拍之后。
    private long NextDotTickAt(long atMs) =>
        atMs + (_dotTickPhaseMs == 0 ? _dotTickIntervalMs : _dotTickIntervalMs - _dotTickPhaseMs);

    private int IndexOfStatusInstance(int instanceId)
    {
        var instance = (uint)instanceId;
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statusRuntimes[index].InstanceId == instance)
                return index;
        }

        return -1;
    }

    private void RemoveStatusAt(int index)
    {
        var removed = _statuses[index];
        if (removed.TargetObjectId == _player.ObjectId)
        {
            _gaugeModel?.OnPlayerStatusRemoved(removed.StatusId, EffectivePlayerLevel);
            OnPlayerStatusRemovedForPositional(removed.StatusId);
        }
        if (removed.SourceObjectId != _player.ObjectId || removed.TargetObjectId != _player.ObjectId)
        {
            EmitFrameEvent(
                CombatEventKind.StatusRemoved,
                removed.SourceObjectId ?? 0UL,
                removed.StatusId,
                removed.TargetObjectId,
                removed.Stacks is > 0 ? removed.Stacks.Value : 1u);
        }
        var count = _statusCount;
        _statusCount = RemoveAtAndCompact(_statuses, count, index);
        RemoveAtAndCompact(_statusRuntimes, count, index);
    }

    /// <summary>触发 NPC 开始读条，向帧事件流写入 <see cref="CombatEventKind.CastStarted"/>，并在到期后自动结算完成与效果。</summary>
    public void StartNpcCast(
        ulong actorObjectId,
        uint actionId,
        long castMs,
        ulong? targetObjectId = null,
        bool emitActionEffect = true,
        Vector3? castLocation = null,
        float? castRotation = null)
    {
        if (actorObjectId == 0 || actorObjectId == _player.ObjectId || actionId == 0)
            throw new ArgumentException("StartNpcCast requires a non-player NPC ObjectId and non-zero actionId.");

        var entityIndex = IndexOfEntity(actorObjectId);
        if (entityIndex < 0)
            throw new InvalidOperationException($"NPC entity {actorObjectId} not found.");

        CancelNpcCastInternal(actorObjectId, emitEvent: true);

        var snapshot = _entities[entityIndex].Snapshot;
        if (castMs <= 0)
        {
            EmitFrameEvent(CombatEventKind.CastStarted, actorObjectId, actionId, targetObjectId);
            EmitFrameEvent(CombatEventKind.CastFinished, actorObjectId, actionId, targetObjectId);
            if (emitActionEffect)
                EmitFrameEvent(CombatEventKind.ActionEffect, actorObjectId, actionId, targetObjectId);
            return;
        }

        _entities[entityIndex] = _entities[entityIndex] with
        {
            Snapshot = snapshot with
            {
                IsCasting = true,
                CastActionId = actionId,
                CastRemainingMs = castMs,
                CastTotalMs = castMs,
                CastTargetObjectId = targetObjectId,
                CastLocation = castLocation,
                CastRotation = castRotation
            }
        };

        var generation = ++_npcCastGeneration;
        if (_npcCastCount >= _npcCasts.Length)
            throw new InvalidOperationException("NPC cast table is full.");
        _npcCasts[_npcCastCount++] = new NpcCastRuntime
        {
            ActorObjectId = actorObjectId,
            ActionId = actionId,
            TargetObjectId = targetObjectId,
            RemainingMs = castMs,
            Generation = generation,
            EmitActionEffect = emitActionEffect
        };

        EmitFrameEvent(CombatEventKind.CastStarted, actorObjectId, actionId, targetObjectId);
        Enqueue(WorldEventKind.NpcCastComplete, _clock.ElapsedMs + castMs, generation);
    }

    /// <summary>取消 NPC 正在进行的读条并写入 <see cref="CombatEventKind.CastCancelled"/>。</summary>
    public bool CancelNpcCast(ulong actorObjectId) => CancelNpcCastInternal(actorObjectId, emitEvent: true);

    /// <summary>直接向帧事件流写入一条 NPC 技能效果事件（<see cref="CombatEventKind.ActionEffect"/>）。</summary>
    public void EmitNpcActionEffect(
        ulong actorObjectId,
        uint actionId,
        ulong? targetObjectId = null,
        uint auxiliaryValue = 0,
        Vector3? effectPositionYalms = null,
        bool targetsLocalPlayer = false)
        => EmitFrameEvent(
            CombatEventKind.ActionEffect,
            actorObjectId,
            actionId,
            targetObjectId,
            auxiliaryValue,
            effectPositionYalms,
            targetsLocalPlayer);

    /// <summary>
    /// 直接向帧事件流写入一条 NPC 读条开始事件（<see cref="CombatEventKind.CastStarted"/>），不改变实体读条状态。
    /// 供日志回放里只观测到开始边、没有完成边的读条使用，避免实体差分伪造读条完成。
    /// </summary>
    public void EmitNpcCastStarted(ulong actorObjectId, uint actionId, ulong? targetObjectId = null)
    {
        if (actorObjectId == 0 || actorObjectId == _player.ObjectId || actionId == 0)
            throw new ArgumentException("EmitNpcCastStarted requires a non-player NPC ObjectId and non-zero actionId.");
        EmitFrameEvent(CombatEventKind.CastStarted, actorObjectId, actionId, targetObjectId);
    }

    /// <summary>向帧事件流写入一条场地地形变化事件（<see cref="CombatEventKind.MapEffect"/>，格式与原生采集器一致）。</summary>
    public void EmitMapEffect(byte index, uint state)
        => EmitFrameEvent(CombatEventKind.MapEffect, 0, state, targetObjectId: null, auxiliaryValue: index);

    /// <summary>向帧事件流写入一条动作时间轴播发事件（<see cref="CombatEventKind.PlayActionTimeline"/>）。</summary>
    public void EmitPlayActionTimeline(ulong actorObjectId, uint actionTimelineId)
    {
        if (actorObjectId == 0 || actionTimelineId == 0)
            throw new ArgumentException("EmitPlayActionTimeline requires a non-zero Actor ObjectId and timeline id.");
        EmitFrameEvent(CombatEventKind.PlayActionTimeline, actorObjectId, actionTimelineId);
    }

    /// <summary>向帧事件流写入一条场地地形变化事件（由 <paramref name="s1"/> 与 <paramref name="s2"/> 组合 32 位状态值）。</summary>
    public void EmitMapEffect(byte index, ushort s1, ushort s2)
        => EmitMapEffect(index, s1 | ((uint)s2 << 16));

    /// <summary>向帧事件流写入一条连线建立事件（<see cref="CombatEventKind.Tether"/>）。</summary>
    public void EmitTether(ulong sourceObjectId, ulong targetObjectId, uint tetherId)
        => EmitFrameEvent(CombatEventKind.Tether, sourceObjectId, tetherId, targetObjectId);

    /// <summary>向帧事件流写入一条头顶标点事件（<see cref="CombatEventKind.Headmarker"/>）。</summary>
    public void EmitHeadmarker(ulong targetObjectId, uint headmarkerId, ulong actorObjectId = 0)
        => EmitFrameEvent(CombatEventKind.Headmarker, actorObjectId != 0 ? actorObjectId : targetObjectId, headmarkerId, targetObjectId);

    /// <summary>向帧事件流写入一条 NPC 喊话事件（<see cref="CombatEventKind.NpcYell"/>）。</summary>
    public void EmitNpcYell(ulong sourceObjectId, ushort yellId)
        => EmitFrameEvent(CombatEventKind.NpcYell, sourceObjectId, yellId);

    /// <summary>为指定目标施加或刷新 NPC 状态，同步写入 <see cref="CombatEventKind.StatusApplied"/> 并按需排入到期事件。</summary>
    public void ApplyNpcStatus(
        ulong targetObjectId,
        uint statusId,
        ulong? sourceObjectId = null,
        long? durationMs = null,
        byte? stacks = null,
        ushort? extraParam = null)
    {
        if (statusId == 0)
            throw new ArgumentOutOfRangeException(nameof(statusId), statusId, "StatusId must be non-zero.");

        var instanceId = ++_nextStatusInstance;
        var index = IndexOfStatus(_statuses, _statusCount, targetObjectId, statusId);
        var expiresAtMs = durationMs is { } d ? _clock.ElapsedMs + Math.Max(0, d) : -1;
        var isPermanent = durationMs is { } raw && SimulatedAppliedStatus.IsPermanentDuration(raw);
        var auxStacks = stacks is > 0 ? (uint)stacks.Value : 1u;

        if (index >= 0)
        {
            _statuses[index] = _statuses[index] with
            {
                SourceObjectId = sourceObjectId,
                RemainingMs = durationMs,
                Stacks = stacks,
                ExtraParam = extraParam,
                IsPermanent = isPermanent
            };
            _statusRuntimes[index] = StatusRuntime.None with { ExpiresAtMs = expiresAtMs, InstanceId = instanceId };
            RecordStatusChange(DiagnosticStatusChange.Refreshed, statusId, targetObjectId, durationMs);
            EmitFrameEvent(CombatEventKind.StatusApplied, sourceObjectId ?? 0UL, statusId, targetObjectId, auxStacks);
            ScheduleStatusEvents(index);
            return;
        }

        if (_statusCount >= _statuses.Length)
            return;
        _statusRuntimes[_statusCount] = StatusRuntime.None with { ExpiresAtMs = expiresAtMs, InstanceId = instanceId };
        _statuses[_statusCount++] = new StatusSnapshot(targetObjectId, statusId, sourceObjectId, durationMs, stacks)
        {
            ExtraParam = extraParam,
            IsPermanent = isPermanent
        };
        RecordStatusChange(DiagnosticStatusChange.Applied, statusId, targetObjectId, durationMs);
        EmitFrameEvent(CombatEventKind.StatusApplied, sourceObjectId ?? 0UL, statusId, targetObjectId, auxStacks);
        ScheduleStatusEvents(_statusCount - 1);
    }

    /// <summary>移除指定目标上的状态并写入 <see cref="CombatEventKind.StatusRemoved"/>。</summary>
    public bool RemoveNpcStatus(ulong targetObjectId, uint statusId)
    {
        var index = IndexOfStatus(_statuses, _statusCount, targetObjectId, statusId);
        if (index < 0)
            return false;
        var removed = _statuses[index];
        RecordStatusChange(DiagnosticStatusChange.Removed, removed.StatusId, removed.TargetObjectId, remainingMs: null);
        if (removed.SourceObjectId == _player.ObjectId && removed.TargetObjectId == _player.ObjectId)
        {
            EmitFrameEvent(
                CombatEventKind.StatusRemoved,
                removed.SourceObjectId ?? 0UL,
                removed.StatusId,
                removed.TargetObjectId,
                removed.Stacks is > 0 ? removed.Stacks.Value : 1u);
        }
        RemoveStatusAt(index);
        return true;
    }

    private void AdvanceNpcCasts(long deltaMs)
    {
        for (var index = _npcCastCount - 1; index >= 0; index--)
        {
            ref var cast = ref _npcCasts[index];
            var entityIndex = IndexOfEntity(cast.ActorObjectId);
            if (entityIndex < 0 || _entities[entityIndex].Snapshot.IsDead == true)
            {
                EmitFrameEvent(CombatEventKind.CastCancelled, cast.ActorObjectId, cast.ActionId, cast.TargetObjectId);
                if (entityIndex >= 0)
                    ClearEntityCastState(entityIndex);
                _npcCastCount = RemoveAtAndCompact(_npcCasts, _npcCastCount, index);
                continue;
            }

            cast.RemainingMs = Math.Max(0, cast.RemainingMs - deltaMs);
            var snapshot = _entities[entityIndex].Snapshot;
            _entities[entityIndex] = _entities[entityIndex] with
            {
                Snapshot = snapshot with { CastRemainingMs = cast.RemainingMs }
            };
        }
    }

    private void HandleNpcCastComplete(in WorldEvent value)
    {
        var generation = value.SourceOrdinal;
        var found = -1;
        for (var index = 0; index < _npcCastCount; index++)
        {
            if (_npcCasts[index].Generation == generation)
            {
                found = index;
                break;
            }
        }
        if (found < 0)
            return;

        var cast = _npcCasts[found];
        _npcCastCount = RemoveAtAndCompact(_npcCasts, _npcCastCount, found);

        var entityIndex = IndexOfEntity(cast.ActorObjectId);
        if (entityIndex < 0 || _entities[entityIndex].Snapshot.IsDead == true)
        {
            EmitFrameEvent(CombatEventKind.CastCancelled, cast.ActorObjectId, cast.ActionId, cast.TargetObjectId);
            if (entityIndex >= 0)
                ClearEntityCastState(entityIndex);
            return;
        }

        ClearEntityCastState(entityIndex);
        EmitFrameEvent(CombatEventKind.CastFinished, cast.ActorObjectId, cast.ActionId, cast.TargetObjectId);
        if (cast.EmitActionEffect)
            EmitFrameEvent(CombatEventKind.ActionEffect, cast.ActorObjectId, cast.ActionId, cast.TargetObjectId);
    }

    private bool CancelNpcCastInternal(ulong actorObjectId, bool emitEvent)
    {
        var cancelled = false;
        for (var index = _npcCastCount - 1; index >= 0; index--)
        {
            if (_npcCasts[index].ActorObjectId != actorObjectId)
                continue;
            var cast = _npcCasts[index];
            _npcCastCount = RemoveAtAndCompact(_npcCasts, _npcCastCount, index);
            if (emitEvent)
                EmitFrameEvent(CombatEventKind.CastCancelled, cast.ActorObjectId, cast.ActionId, cast.TargetObjectId);
            cancelled = true;
        }

        var entityIndex = IndexOfEntity(actorObjectId);
        if (entityIndex >= 0 && _entities[entityIndex].Snapshot.IsCasting == true)
            ClearEntityCastState(entityIndex);

        return cancelled;
    }

    private void ClearEntityCastState(int entityIndex)
    {
        var snapshot = _entities[entityIndex].Snapshot;
        _entities[entityIndex] = _entities[entityIndex] with
        {
            Snapshot = snapshot with
            {
                IsCasting = false,
                CastActionId = null,
                CastRemainingMs = null,
                CastTotalMs = null,
                CastTargetObjectId = null,
                CastLocation = null,
                CastRotation = null
            }
        };
    }

    private int IndexOfEntity(ulong objectId)
    {
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId == objectId)
                return index;
        }
        return -1;
    }

    private void HandleDotTick(in WorldEvent value)
    {
        var index = IndexOfStatusInstance(value.SourceOrdinal);
        if (index < 0)
            return;

        var runtime = _statusRuntimes[index];
        var status = _statuses[index];
        var now = _clock.ElapsedMs;
        var expired = runtime.ExpiresAtMs >= 0 && now > runtime.ExpiresAtMs;
        if (!expired && runtime.MpPerTick > 0 && status.TargetObjectId == _player.ObjectId && !IsPlayerDead)
            RestoreMp(runtime.MpPerTick);
        var skip = !runtime.IsDot || expired
                   || !IsStatusHostAlive(status.TargetObjectId)
                   || IsScheduleUntargetableAt(now)
                   || IsTimelineTargetUntargetableAt(status.TargetObjectId, now);

        if (!skip)
        {
            // 源头记的是状态 id：跳伤害的是这条 DoT，动作只管把它挂上去（刷新可能换动作）。
            DealDamage(status.StatusId, runtime.Potency, runtime.SnapshotMultiplier, isDot: true,
                runtime.CriticalHitRate, runtime.CriticalHitMultiplier,
                runtime.DirectHitRate, runtime.DirectHitMultiplier,
                _determinationMultiplier,
                targetObjectId: status.TargetObjectId, atMs: now,
                statusRemainingMs: status.RemainingMs);
        }

        // 跳过的这一拍不补，下一次仍落在全局网格上。
        var next = NextDotTickAt(now);
        if (runtime.ExpiresAtMs < 0 || next <= runtime.ExpiresAtMs)
            Enqueue(WorldEventKind.DotTick, next, (int)runtime.InstanceId);
    }

    private void HandleStatusExpire(in WorldEvent value)
    {
        var index = IndexOfStatusInstance(value.SourceOrdinal);
        if (index < 0)
            return;

        var runtime = _statusRuntimes[index];
        if (runtime.ExpiresAtMs < 0 || value.TimeMs < runtime.ExpiresAtMs)
            return;

        var status = _statuses[index];
        RecordStatusChangeAt(runtime.ExpiresAtMs, DiagnosticStatusChange.Removed,
            status.StatusId, status.TargetObjectId, remainingMs: null);
        RemoveStatusAt(index);
    }

    // ── 量谱边界 ───────────────────────────────────────────────────

    // 歌的 3 秒判定边界、歌结束、Muse/Ethos 到期各排一条；已经在排的边界不重复排。
    private void RefreshGaugeEvents()
    {
        if (_gaugeModel is not { } model || !CanAdvanceGauge(model))
        {
            _scheduledProcAtMs = -1;
            _scheduledGaugeAtMs = -1;
            return;
        }

        var now = _clock.ElapsedMs;
        var procAt = model.NextProcAtMs(now);
        if (procAt == long.MaxValue)
        {
            _scheduledProcAtMs = -1;
        }
        else if (procAt != _scheduledProcAtMs)
        {
            _scheduledProcAtMs = procAt;
            Enqueue(WorldEventKind.ProcTick, procAt, 0);
        }

        var gaugeAt = model.NextTimerBoundaryAtMs(now);
        if (gaugeAt == long.MaxValue)
        {
            _scheduledGaugeAtMs = -1;
        }
        else if (gaugeAt != _scheduledGaugeAtMs)
        {
            _scheduledGaugeAtMs = gaugeAt;
            Enqueue(WorldEventKind.GaugeBoundary, gaugeAt, 0);
        }
    }

    // ── 时间轴边界 ─────────────────────────────────────────────────

    private void ScheduleTimelineEvents()
    {
        var segments = _schedule.Segments;
        for (var index = 0; index < segments.Count; index++)
        {
            var segment = segments[index];
            EnqueueIfDue(WorldEventKind.ScheduleBoundary, segment.StartMs, index * 2);
            EnqueueIfDue(WorldEventKind.ScheduleBoundary, segment.EndMs, (index * 2) + 1);
            if ((segment.Window & FightWindow.PlayerDead) == 0)
                continue;
            EnqueueIfDue(WorldEventKind.Death, segment.StartMs, index);
            EnqueueIfDue(WorldEventKind.Resurrect, segment.EndMs, index);
        }

        var timeline = _schedule.Timeline;
        for (var index = 0; index < timeline.Targets.Count; index++)
        {
            var target = timeline.Targets[index];
            EnqueueIfDue(WorldEventKind.TargetSpawn, target.SpawnMs, index);
            if (target.DespawnMs is { } despawnMs)
                EnqueueIfDue(WorldEventKind.TargetDespawn, despawnMs, index);
            for (var interval = 0; interval < target.Targetable.Count; interval++)
            {
                var window = target.Targetable[interval];
                var source = (index * 64) + (interval * 2);
                EnqueueIfDue(WorldEventKind.TargetableChange, window.StartMs, source);
                EnqueueIfDue(WorldEventKind.TargetableChange, window.EndMs, source + 1);
            }
        }

        if (_schedule.LengthMs > 0)
            EnqueueIfDue(WorldEventKind.CombatEnd, _schedule.LengthMs, 0);
    }
}
