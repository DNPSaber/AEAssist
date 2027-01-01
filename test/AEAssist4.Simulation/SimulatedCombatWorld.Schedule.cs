using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Simulation;

// 外部时间轴（`FightSchedule`）在世界里的落地：全局窗口、目标生命周期与 DoT 黑名单。
//
// 为什么放进世界而不是放在推演循环里：这些事实有两条消费路径——帧（策略看见的事实）与
// 提交（`TryUseAction` 的判定）。如果推演循环自己在外面记"这一秒该不该打"，帧与提交就会各有一份
// 判断，那正是"同一件事两个答案"。放在世界里，`Advance` 一次落地，两条路径读的是同一份。
public sealed partial class SimulatedCombatWorld
{
    // 固定常量与阶段状态：时间轴目标默认值与运行期 ID 段避开场景默认目标 7 与玩家 1。
    private const int TimelineTargetCapacity = 16;
    private const int DotBlacklistCapacity = 32;
    private const int MaxActivePhaseWindows = 64;
    private const uint DefaultTimelineTargetMaxHp = 1_000_000;
    private const ulong TimelineTargetObjectIdBase = 0x4000_0000UL;

    private FightSchedule _schedule = FightSchedule.Free;
    private FightWindow _window = FightWindow.None;
    private long _forcedIdleMs;
    private long _invulnerableMs;
    private long _untargetableMs;

    private readonly TimelineTargetRuntime[] _timelineTargets = new TimelineTargetRuntime[TimelineTargetCapacity];
    private readonly WorldTimelineTarget[] _timelineTargetViews = new WorldTimelineTarget[TimelineTargetCapacity];
    private readonly uint[] _dotBlacklist = new uint[DotBlacklistCapacity];
    private int _timelineTargetCount;
    private int _dotBlacklistCount;

    private int _phaseIndex = -1;
    private long _phaseStartMs;
    private long _phaseClockOffsetMs;
    private int _phaseTransitionCount;
    private bool[] _phaseSyncFired = [];
    private readonly PhaseActiveWindow[] _phaseWindows = new PhaseActiveWindow[MaxActivePhaseWindows];
    private int _phaseWindowCount;
    private readonly ulong[] _phaseKnownActors = new ulong[EntityCapacity];
    private int _phaseKnownActorCount;
    private readonly (ulong ObjectId, bool Targetable)[] _phaseTargetability = new (ulong, bool)[EntityCapacity];
    private int _phaseTargetabilityCount;
    private Dictionary<TimelinePhaseTrigger, int>? _phaseTriggerCounts;
    private List<TimelinePhaseTrigger>? _phaseCountedTriggers;
    private HashSet<(ulong Actor, uint Action)>? _phaseActiveCasts;
    private Dictionary<ulong, (uint DataId, uint? BattleNpcNameId)>? _phaseSeenActors;
    private Dictionary<(ulong TargetObjectId, uint StatusId), uint>? _phasePrevStatuses;
    private Dictionary<(ulong TargetObjectId, uint StatusId), uint>? _phaseCurrStatuses;
    private HashSet<ulong>? _phaseStatusDedup;
    private Dictionary<string, int>? _phaseIdToIndex;
    private ulong _phaseObservedEventSequence;
    private byte? _phaseLastWeatherId;
    private long _lastPhaseEvalMs = long.MinValue;
    private ulong _lastPhaseEvalEventWatermark;
    private int _lastPhaseEvalEntityCount = -1;
    private int _lastPhaseEvalStatusCount = -1;
    private byte? _lastPhaseEvalWeatherId;

    /// <summary>当前所处的阶段 ID；未配置阶段图时为 null。</summary>
    public string? CurrentPhaseId =>
        _schedule.Timeline.PhaseGraph is { } graph && (uint)_phaseIndex < (uint)graph.Phases.Count
            ? graph.Phases[_phaseIndex].Id
            : null;

    /// <summary>当前阶段内已流逝毫秒数（含同步点校准偏移）。</summary>
    public long PhaseElapsedMs =>
        CurrentPhaseId is null ? 0 : Math.Max(0L, (_clock.ElapsedMs - _phaseStartMs) + _phaseClockOffsetMs);

    /// <summary>本场战斗累计发生的阶段切换次数。</summary>
    public int PhaseTransitionCount => _phaseTransitionCount;

    /// <summary>本场战斗的时间轴。</summary>
    public FightSchedule Schedule => _schedule;

    /// <summary>当前时刻所处的窗口。</summary>
    public FightWindow CurrentWindow => _window;

    /// <summary>从 <see cref="SetSchedule"/> 起累计的被迫空转时长（不可选中 + 锁行动 + 死亡）。</summary>
    public long ForcedIdleMs => _forcedIdleMs;

    /// <summary>从 <see cref="SetSchedule"/> 起累计的伤害作废时长（免疫窗口）。</summary>
    public long InvulnerableMs => _invulnerableMs;

    /// <summary>
    /// 从 <see cref="SetSchedule"/> 起累计的目标不可选中时长（仅计 <c>Untargetable</c>，不含锁行动与死亡，因后两者期间 DoT 仍照跳），用作 DoT 覆盖率分母扣减项。
    /// </summary>
    public long UntargetableMs => _untargetableMs;

    /// <summary>时间轴目标表在此刻的视图（按声明顺序）。</summary>
    public ReadOnlySpan<WorldTimelineTarget> TimelineTargets =>
        _timelineTargetViews.AsSpan(0, _timelineTargetCount);

    /// <summary>无法施加 DoT 的 DataId 列表（声明顺序）。</summary>
    public ReadOnlySpan<uint> DotBlacklist => _dotBlacklist.AsSpan(0, _dotBlacklistCount);

    // ── 复活边与恢复窗 ─────────────────────────────────────────────
    //
    // 策略是无状态的，所以"复活后多快恢复"不能从包里的任何状态量起：复活那一刻它和刚进场
    // 时一样，手上只有帧。唯一知道死亡窗口什么时候结束的是世界，于是恢复的锚点只能是这里的
    // 复活边，不是任何 package state。
    /// <summary>最近一次复活（`PlayerDead` 窗口结束）的世界时刻；0 = 这一场没死过（或还没复活）。</summary>
    public long LastResurrectionAtMs { get; private set; }

    /// <summary>这一场里复活过几次（`Reset` 归零）。</summary>
    public int ResurrectionCount { get; private set; }

    /// <summary>
    /// 复活后 <see cref="RecoveryWindowMs"/> 内落下的原始威力：与 `TotalPotency` 同口径
    /// （不含增伤/暴击，DoT 每跳也算），只统计复活边之后的那 30 秒。
    /// </summary>
    public double PostResurrectionPotency { get; private set; }

    /// <summary>复活后 <see cref="RecoveryWindowMs"/> 内成功提交的 GCD 数（oGCD 与道具不算）。</summary>
    public int PostResurrectionGcds { get; private set; }

    /// <summary>复活后的恢复窗口长度：验收口径 30 秒。</summary>
    public const long RecoveryWindowMs = 30_000;

    /// <summary>玩家此刻是否被锁行动（含玩家死亡与时间轴死亡窗口）。</summary>
    public bool IsPlayerActionLocked =>
        _player.IsDead || (_window & (FightWindow.ActionLocked | FightWindow.PlayerDead)) != 0;

    /// <summary>目标此刻是否免疫（能打，但伤害不成立）。</summary>
    public bool IsTargetInvulnerable => (_window & FightWindow.Invulnerable) != 0;

    /// <summary>累计能正常输出的时长。</summary>
    public long ActiveMs => _clock.ElapsedMs - _forcedIdleMs;

    /// <summary>
    /// 装入时间轴（setup 调用，按当前世界时刻立即落地窗口与目标，并重置本场累计统计）。
    /// </summary>
    public void SetSchedule(FightSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ValidateTimelineShape(schedule.Timeline);

        ClearTimelineTargets();
        _schedule = schedule;
        _forcedIdleMs = 0;
        _invulnerableMs = 0;
        _untargetableMs = 0;
        LastResurrectionAtMs = 0;
        ResurrectionCount = 0;
        PostResurrectionPotency = 0;
        PostResurrectionGcds = 0;

        for (var index = 0; index < schedule.Timeline.Targets.Count; index++)
            _timelineTargets[_timelineTargetCount++] = new TimelineTargetRuntime(schedule.Timeline.Targets[index]);
        for (var index = 0; index < schedule.Timeline.DotBlacklist.Count; index++)
            _dotBlacklist[_dotBlacklistCount++] = schedule.Timeline.DotBlacklist[index].DataId;

        ResetPhaseState();
        if (schedule.Timeline.PhaseGraph is { } graph)
        {
            EnsurePhaseCollectionsAllocated(graph);
            var initialIdx = FindPhaseIndex(graph, graph.InitialPhaseId);
            if (initialIdx >= 0)
                EnterPhase(graph, initialIdx, _clock.ElapsedMs, scheduleEvents: false);
            PopulatePhaseCurrentStatuses();
            RefreshPhaseEntityCaches();
            AdvancePhaseObservedEventWatermark();
        }

        ApplyWindow(_schedule.WindowAt(_clock.ElapsedMs) | ActivePhaseGlobalWindowAt(_clock.ElapsedMs));
        AdvanceTimelineTargets(_clock.ElapsedMs);
        FinalizeTimelineTargets();
        // 为时间轴边界（窗口、目标生命周期、死亡/复活、战斗结束）排入离散事件作为事件驱动求值点。
        ScheduleTimelineEvents();
        ScheduleCurrentPhaseEvents();
    }

    /// <summary>
    /// 离线回放专用：在时钟不前进的情况下立即按当前实体/状态/事件重算时间轴阶段。
    /// 世界时钟推进时由 AdvanceSchedule 自动求值；回放把事件落在当前时刻后需要这个入口，
    /// 否则同一时刻的状态变化会被推迟到下一个时间推进切点。
    /// </summary>
    internal void EvaluateTimelineAtCurrentTime()
    {
        if (_schedule.Timeline.PhaseGraph is null || _phaseIndex < 0)
            return;
        ResetPhaseEvalMemo();
        AdvanceSchedule(_clock.ElapsedMs, _clock.ElapsedMs);
    }

    /// <summary>某个时刻是否在 DoT 黑名单上（按 live 实体的 DataId 判）。</summary>
    public bool IsDotBlacklisted(ulong objectId)
    {
        if (!TryReadLiveEntity(objectId, out var entity))
            return false;
        for (var index = 0; index < _dotBlacklistCount; index++)
        {
            if (_dotBlacklist[index] == entity.DataId)
                return true;
        }

        return false;
    }

    /// <summary>某个 DataId 是否在 DoT 黑名单上。</summary>
    public bool IsDotBlacklistedDataId(uint dataId)
    {
        for (var index = 0; index < _dotBlacklistCount; index++)
        {
            if (_dotBlacklist[index] == dataId)
                return true;
        }

        return false;
    }

    /// <summary>按时间轴 id 查目标视图；未声明或不在场返回 false。</summary>
    public bool TryGetTimelineTarget(string id, out WorldTimelineTarget target)
    {
        for (var index = 0; index < _timelineTargetCount; index++)
        {
            if (string.Equals(_timelineTargetViews[index].Id, id, StringComparison.Ordinal))
            {
                target = _timelineTargetViews[index];
                return true;
            }
        }

        target = default;
        return false;
    }

    // 每次推进之后落一次窗口与目标生命周期。放在其余演化步骤之前：这一步里的 DoT 跳伤与复唱读到的是
    // 同一个"这 100ms 能不能打、这个目标还在不在"。跨窗口边界的那一步按推进后的时刻取值（最多偏一步）。
    private void AdvanceSchedule(long fromMs, long toMs)
    {
        if (_schedule.Segments.Count > 0)
        {
            _forcedIdleMs += _schedule.ForcedIdleMs(fromMs, toMs);
            _invulnerableMs += _schedule.InvulnerableMs(fromMs, toMs);
            _untargetableMs += _schedule.UntargetableMs(fromMs, toMs);
        }

        if (_phaseWindowCount > 0)
        {
            _forcedIdleMs += PhaseCoveredMs(FightWindow.Untargetable | FightWindow.ActionLocked | FightWindow.PlayerDead, fromMs, toMs);
            _invulnerableMs += PhaseCoveredMs(FightWindow.Invulnerable, fromMs, toMs);
            _untargetableMs += PhaseCoveredMs(FightWindow.Untargetable, fromMs, toMs);
        }

        if (_schedule.Timeline.PhaseGraph is { } graph && _phaseIndex >= 0)
            AdvancePhaseGraph(graph, toMs);

        var window = _schedule.WindowAt(toMs) | ActivePhaseGlobalWindowAt(toMs);
        if (window != _window)
            ApplyWindow(window);

        AdvanceTimelineTargets(toMs);
    }

    // 复活恢复窗判据：半开区间 `[LastResurrectionAtMs, LastResurrectionAtMs + RecoveryWindowMs)`，威力和 GCD 计数共用。
    private bool InRecoveryWindow(long atMs) =>
        ResurrectionCount > 0
        && atMs >= LastResurrectionAtMs
        && atMs - LastResurrectionAtMs < RecoveryWindowMs;

    // 窗口落地的唯一一处：
    //   * 死亡 → 锁行动之外，进入窗口的那一刻清掉玩家身上的状态、把量谱打回初值（复唱不动）；
    //   * 不可选中 → 对非时间轴的敌对实体翻转可选中位（时间轴目标由目标自己的区间决定）；
    //   * 免疫与锁行动 → 只翻世界自己的窗口位，由 `DealDamage` / `IsReady` / `TryUseAction` 读。
    //
    // 时间轴目标的可选中由 `AdvanceTimelineTargets` 每次推进重算：全局窗口只是它的一个输入，
    // 不是另一条会覆盖它的路径。两条路各写一遍，正是"目标 A 在上天、目标 B 还能打"会串味的地方。
    private void ApplyWindow(FightWindow window)
    {
        var wasWindowDead = (_window & FightWindow.PlayerDead) != 0;
        var wasDead = wasWindowDead || _player.IsDead;
        var isDead = (window & FightWindow.PlayerDead) != 0;
        _window = window;
        if ((window & (FightWindow.ActionLocked | FightWindow.PlayerDead)) != 0)
        {
            CancelQueuedAction();
            CancelActiveCast(refundRecast: true);
        }
        if (isDead && !wasDead)
        {
            // "死亡清 buff、不清 CD"：玩家记录翻成死亡（帧与 `IsPlayerDead` 读的是同一条），
            // 在途咏唱与队列撤掉，状态与量谱归零，复唱表不动。
            _player = _player with { IsDead = true };
            _comboActionId = 0;
            _comboExpiresAtMs = 0;
            CancelQueuedAction();
            ClearPlayerStatuses();
            ResetGaugeToStart();
            SyncPlayerToParty();
        }
        else if (wasWindowDead && !isDead)
        {
            // 复活。buff 早已被清掉，没有"复活送 buff"这回事——重新起手是策略的活。
            _player = _player with { IsDead = false };
            SyncPlayerToParty();
            // 复活边：恢复窗从这里开始量（策略无状态，只有世界知道这条边在哪）。
            LastResurrectionAtMs = _clock.ElapsedMs;
            ResurrectionCount++;
        }

        RefreshNonTimelineTargetability();
    }

    // 非时间轴实体只受全局窗口管：不可选中窗一开，所有活着的敌对实体都翻 false；窗一关再翻回 true。
    // 时间轴目标跳过——它们由 `AdvanceTimelineTargets` 按自己的 targetable 区间与全局位共同决定。
    private void RefreshNonTimelineTargetability()
    {
        var globalTargetable = (_window & FightWindow.Untargetable) == 0;
        for (var index = 0; index < _entityCount; index++)
        {
            var entity = _entities[index].Snapshot;
            if (entity.Category != CombatEntityCategory.Hostile)
                continue;
            if (IndexOfTimelineTarget(entity.ObjectId) >= 0)
                continue;
            var targetable = _nonTimelineBaseTargetable[index] && globalTargetable && entity.IsDead != true;
            if (entity.IsTargetable == targetable)
                continue;
            _entities[index] = _entities[index] with { Snapshot = entity with { IsTargetable = targetable } };
        }
    }

    // 目标生命周期只有这一条路：出现 / 可选中区间 / 死亡 / 消失。它每次 `Advance` 都跑一遍，
    // 所以"目标在 10.0 秒消失"不依赖场景恰好在那一帧调过 setup。
    private void AdvanceTimelineTargets(long nowMs)
    {
        for (var index = 0; index < _timelineTargetCount; index++)
            SyncTimelineTarget(index, nowMs);

        for (var index = 0; index < _timelineTargetCount; index++)
            UpdateTimelineTargetView(index);

        EnsureCurrentTarget();
    }

    private void SyncTimelineTarget(int index, long nowMs)
    {
        ref var runtime = ref _timelineTargets[index];
        var target = runtime.Target;

        // 先判"还没到"与"已经过了"：这两条边都不该碰实体，除非它上一帧还在。
        if (nowMs < target.SpawnMs)
        {
            if (runtime.Present)
                RemoveTimelineTargetEntity(ref runtime);
            runtime.Present = false;
            runtime.Targetable = false;
            return;
        }

        if (target.DespawnMs is { } despawn && nowMs >= despawn)
        {
            // 只标"正在消失"，真正的移除排在这一段 DoT 跳伤之后（`FinalizeTimelineTargets`）。
            // 否则一次跨过消失点的 `Advance` 会把消失点之前的跳一起吞掉——100ms 步长时看不出来，
            // 粗步长（回放/测试）会直接少一跳。
            runtime.Despawning = true;
            runtime.Targetable = false;
            SetEntityTargetable(runtime.ObjectId, false);
            if (!runtime.Present)
                runtime.Dead = true;
            return;
        }

        if (runtime.Dead)
        {
            runtime.Targetable = false;
            SetEntityTargetable(runtime.ObjectId, false);
            return;
        }

        if (!runtime.Present)
        {
            if (runtime.ObjectId == 0)
            {
                BindOrCreateTimelineTarget(ref runtime, index);
            }
            else if (!TryGetEntity(runtime.ObjectId, out _))
            {
                runtime.Created = true;
                AddEntity(BuildTimelineEntity(runtime));
            }

            runtime.Present = true;
        }

        if (TryGetEntity(runtime.ObjectId, out var entity) && entity.Snapshot.IsDead == true)
        {
            runtime.Dead = true;
            runtime.Targetable = false;
            RemoveStatusesForTarget(runtime.ObjectId);
            SetEntityTargetable(runtime.ObjectId, false);
            return;
        }

        ApplyLayoutPosition(runtime.ObjectId, target.Id, nowMs);
        runtime.Targetable = (_window & FightWindow.Untargetable) == 0
                              && !HasActiveTargetPhaseUntargetable(target.Id, nowMs)
                              && TimelineAllowsTargetable(target, nowMs);
        SetEntityTargetable(runtime.ObjectId, runtime.Targetable);
    }

    // 站位表落位：有轨迹的目标每次推进都按此刻的关键帧摆放（阶梯保持），没有轨迹的目标不动。
    // 位置没变就不写，避免每帧复制一次实体。
    private void ApplyLayoutPosition(ulong objectId, string targetId, long nowMs)
    {
        if (_schedule.Layout is not { } layout || !layout.TryPositionAt(targetId, nowMs, out var position))
            return;
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId != objectId)
                continue;
            var snapshot = _entities[index].Snapshot;
            if (snapshot.PositionYalms == position)
                return;
            _entities[index] = _entities[index] with { Snapshot = snapshot with { PositionYalms = position } };
            return;
        }
    }

    // 绑定优先按 DataId 找场景已经铺进来的实体（位置/名字/血量都沿用）；找不到才新建一个。
    // 绑定必须跳过已经被另一条时间轴目标占用的 id：两个同 DataId 的 add 不能抢同一个实体。
    private void BindOrCreateTimelineTarget(ref TimelineTargetRuntime runtime, int index)
    {
        // 显式绑定优先：合成世界已经把目标铺好了（重放按日志观察到的 actor 区间落回训练跑道实体）。
        // 实战路径 `ObjectId == 0`，仍然走下面的 DataId 绑定。
        if (runtime.Target.ObjectId is var explicitObjectId and not 0
            && TryGetEntity(explicitObjectId, out var bound)
            && IndexOfTimelineTarget(bound.Snapshot.ObjectId) < 0)
        {
            runtime.ObjectId = bound.Snapshot.ObjectId;
            runtime.Name = bound.Name;
            runtime.Created = false;
            return;
        }

        // 训练假人认领：若站位表指定 DummyHost，则复用 DataId 为 `DummyDataId` 的实体以免多出一个常驻敌对单位影响 AoE 计数。
        if (_schedule.Layout?.DummyHost == runtime.Target.Id
            && TryFindBindableEntity(FightScheduleLayout.DummyDataId, out var dummy))
        {
            runtime.ObjectId = dummy.Snapshot.ObjectId;
            runtime.Name = dummy.Name;
            runtime.Created = false;
            return;
        }

        if (TryFindBindableEntity(runtime.Target.DataId, out var existing))
        {
            runtime.ObjectId = existing.Snapshot.ObjectId;
            runtime.Name = existing.Name;
            runtime.Created = false;
            return;
        }

        runtime.ObjectId = NextTimelineObjectId(index);
        runtime.Name = runtime.Target.Name ?? runtime.Target.Id;
        runtime.Created = true;
        AddEntity(BuildTimelineEntity(runtime));
    }

    private bool TryFindBindableEntity(uint dataId, out SimEntity entity)
    {
        for (var index = 0; index < _entityCount; index++)
        {
            var candidate = _entities[index];
            if (candidate.Snapshot.Category != CombatEntityCategory.Hostile
                || candidate.Snapshot.DataId != dataId
                || candidate.Snapshot.IsDead == true
                || IndexOfTimelineTarget(candidate.Snapshot.ObjectId) >= 0)
                continue;

            entity = candidate;
            return true;
        }

        entity = default;
        return false;
    }

    private ulong NextTimelineObjectId(int index)
    {
        var objectId = TimelineTargetObjectIdBase + (ulong)index;
        while (TryGetEntity(objectId, out _))
            objectId += 0x1000;
        return objectId;
    }

    private SimEntity BuildTimelineEntity(in TimelineTargetRuntime runtime) =>
        new(new EntitySnapshot(
            runtime.ObjectId,
            runtime.Target.DataId,
            CombatEntityCategory.Hostile,
            Vector3.Zero,
            1f,
            0f,
            null,
            null,
            null,
            null,
            IsTargetable: runtime.Targetable,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: DefaultTimelineTargetMaxHp,
            MaxHp: DefaultTimelineTargetMaxHp,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null), runtime.Name);

    private static bool TimelineAllowsTargetable(TimelineTarget target, long nowMs)
    {
        // 空区间 = 整个存活期都可选中（与 `TimelineTarget.Targetable` 的文档一致）。
        if (target.Targetable.Count == 0)
            return true;
        for (var index = 0; index < target.Targetable.Count; index++)
        {
            var interval = target.Targetable[index];
            if (nowMs >= interval.StartMs && nowMs < interval.EndMs)
                return true;
        }

        return false;
    }

    // 消失/死亡都走这一条：目标身上的 DoT 立刻停下（下一跳之前状态已经不在表里），当前目标换到
    // 下一个还能打的时间轴焦点；没有就清空。玩家身上的状态不受影响——死的是目标，不是玩家。
    private void RemoveTimelineTargetEntity(ref TimelineTargetRuntime runtime, long? atMs = null)
    {
        if (runtime.ObjectId != 0)
        {
            RemoveStatusesForTarget(runtime.ObjectId, atMs);
            RemoveEntity(runtime.ObjectId);
        }

        runtime.Targetable = false;
    }

    // 目标 HP 归零：时间轴目标不再出现，身上的 DoT 立刻停下；非时间轴实体只留下 `IsDead`，
    // 由 `RefreshNonTimelineTargetability` 与对象层各自读同一条事实。
    private void MarkTimelineTargetDead(ulong objectId)
    {
        var index = IndexOfTimelineTarget(objectId);
        if (index < 0)
            return;

        ref var runtime = ref _timelineTargets[index];
        runtime.Dead = true;
        runtime.Targetable = false;
        RemoveStatusesForTarget(objectId);
        UpdateTimelineTargetView(index);
        EnsureCurrentTarget();
    }

    /// <summary>仅供离线推演/测试覆写单个实体的可选中状态（例如 L5 仿真按阶段窗口而非绝对时间轴区间判定主 Boss 可选中）。</summary>
    public void SetEntityTargetable(ulong objectId, bool targetable)
    {
        if (objectId == 0)
            return;
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId != objectId)
                continue;
            var snapshot = _entities[index].Snapshot;
            if (snapshot.IsTargetable == targetable)
                return;
            if (IndexOfTimelineTarget(objectId) < 0)
                _nonTimelineBaseTargetable[index] = targetable;
            _entities[index] = _entities[index] with { Snapshot = snapshot with { IsTargetable = targetable } };
            return;
        }
    }

    // 消失的收尾：等在 `AdvanceStatuses` 把消失点之前的 DoT 跳结算完，再移除实体与状态。
    // 排在这里而不是 `SyncTimelineTarget` 里，是为了让"目标 10.0 秒消失"与"9.9 秒那一跳还要算"
    // 在同一个粗步长推进下同时成立。
    private void FinalizeTimelineTargets()
    {
        for (var index = 0; index < _timelineTargetCount; index++)
        {
            ref var runtime = ref _timelineTargets[index];
            if (!runtime.Despawning)
                continue;

            if (runtime.Present)
            {
                // 消失点的状态清理记在 `DespawnMs` 边界，而不是这一段的末尾。
                RemoveTimelineTargetEntity(ref runtime,
                    runtime.Target.DespawnMs is { } despawn && despawn <= _clock.ElapsedMs ? despawn : null);
            }

            runtime.Present = false;
            runtime.Targetable = false;
            runtime.Dead = true;
            runtime.Despawning = false;
            UpdateTimelineTargetView(index);
        }

        EnsureCurrentTarget();
    }

    private bool IsTimelineTargetGoneAt(ulong objectId, long atMs)
    {
        var index = IndexOfTimelineTarget(objectId);
        if (index < 0)
            return false;
        var runtime = _timelineTargets[index];
        var target = runtime.Target;
        return runtime.Dead
               || atMs < target.SpawnMs
               || (target.DespawnMs is { } despawn && atMs >= despawn);
    }

    // 某个时刻这一个目标自己是否打不到。与 `IsTimelineTargetGoneAt` 的分工：那个管"目标不在"
    // （死亡/未出现/已离场），这个管"目标在、但这一刻选不中"。
    //
    // m2s 是这条判据的来由：两个 boss 各有独立的不可选中区间，互相错开。诗人在 Red Hot 升空的
    // [89570,152836) 里对它 0 次命中、同时对 Deep Blue 81 次命中——一份全局窗口给不出这个答案，
    // 时间轴契约里 `TimelineTarget.Targetable` 本来就是为目标各自准备的：只查一条全局窗，
    // 就会把"目标 A 升空、目标 B 还能打"的场次打成一半命中。
    //
    // 非时间轴实体返回 false：它们只受全局窗管，那条守卫在调用点已经判过。
    private bool IsTimelineTargetUntargetableAt(ulong objectId, long atMs)
    {
        var index = IndexOfTimelineTarget(objectId);
        if (index < 0)
            return false;
        var runtime = _timelineTargets[index];
        var target = runtime.Target;
        if (runtime.Dead
            || atMs < target.SpawnMs
            || (target.DespawnMs is { } despawn && atMs >= despawn))
            return true;
        if (HasActiveTargetPhaseUntargetable(target.Id, atMs))
            return true;
        // 空区间 = 整个存活期都可选中（与 `TimelineTarget.Targetable` 的文档一致）。
        if (target.Targetable.Count == 0)
            return false;
        for (var cursor = 0; cursor < target.Targetable.Count; cursor++)
        {
            var interval = target.Targetable[cursor];
            if (atMs >= interval.StartMs && atMs < interval.EndMs)
                return false;
        }

        return true;
    }

    private void UpdateTimelineTargetView(int index)
    {
        ref var runtime = ref _timelineTargets[index];
        uint? currentHp = null;
        uint? maxHp = null;
        if (runtime.ObjectId != 0 && TryGetEntity(runtime.ObjectId, out var entity))
        {
            currentHp = entity.Snapshot.CurrentHp;
            maxHp = entity.Snapshot.MaxHp;
        }

        _timelineTargetViews[index] = new WorldTimelineTarget(
            runtime.Target.Id,
            runtime.Target.DataId,
            runtime.Target.Role,
            runtime.ObjectId,
            runtime.Target.SpawnMs,
            runtime.Target.DespawnMs,
            runtime.Present,
            runtime.Targetable,
            runtime.Dead,
            currentHp,
            maxHp);
    }

    // 当前目标在三种情况下换：死了 / 已不在 / 它自己被时间轴单独设为不可选中（双 boss 轮流不可选中，
    // 如 m2s 的 red-hot 在 89.6–152.9 s 不可选中、deep-blue 可选中）。全局不可选中窗开着时不换：
    // 那是全部目标同时不可选中，玩家并没有"丢了目标"的理由。
    // 每次换的目标须是可选中的焦点/AoE；找不到可选中的替代时保留原目标（不清空）。
    private void EnsureCurrentTarget()
    {
        // 没有时间轴目标时不换：默认目标 7 不一定在实体表里，这里不能把它清掉。
        if (_timelineTargetCount == 0)
            return;

        var globalUntargetable = (_window & FightWindow.Untargetable) != 0;
        if (_currentTarget.ObjectId is { } current)
        {
            if (current == _player.ObjectId)
                return;
            if (TryGetEntity(current, out var entity) && entity.Snapshot.IsDead != true
                && (globalUntargetable || TimelineTargetableOrUnknown(current)))
                return;
        }

        var previous = _currentTarget;

        // 先焦点、后 AoE：时间轴可能把 AoE 目标写在前面，自动选目标不该因此把焦点让出去。
        for (var pass = 0; pass < 2; pass++)
        {
            var role = pass == 0 ? TimelineTargetRole.Focus : TimelineTargetRole.Aoe;
            for (var index = 0; index < _timelineTargetCount; index++)
            {
                ref var runtime = ref _timelineTargets[index];
                if (runtime.Target.Role != role
                    || !runtime.Present || runtime.Dead || !runtime.Targetable || runtime.ObjectId == 0)
                    continue;
                _currentTarget = new CurrentTargetSnapshot(runtime.ObjectId);
                return;
            }
        }

        // 没有可选中的替代：原目标还活着就保留（可能只是这一刻不可选中），死了/没了才清空。
        if (previous.ObjectId is { } kept && TryGetEntity(kept, out var keptEntity) && keptEntity.Snapshot.IsDead != true)
        {
            _currentTarget = previous;
            return;
        }

        _currentTarget = new CurrentTargetSnapshot(null);
    }

    // 时间轴单独声明的可选中性：不是时间轴目标（默认目标等）时视为可选中。
    private bool TimelineTargetableOrUnknown(ulong objectId)
    {
        var index = IndexOfTimelineTarget(objectId);
        return index < 0 || _timelineTargets[index].Targetable;
    }

    private int IndexOfTimelineTarget(ulong objectId)
    {
        if (objectId == 0)
            return -1;
        for (var index = 0; index < _timelineTargetCount; index++)
        {
            if (_timelineTargets[index].ObjectId == objectId)
                return index;
        }

        return -1;
    }

    private void AddEntity(SimEntity entity)
    {
        if (_entityCount >= _entities.Length)
            throw new InvalidOperationException("Entity table is full; cannot insert timeline target.");
        _nonTimelineBaseTargetable[_entityCount] = entity.Snapshot.IsTargetable == true;
        _entities[_entityCount++] = entity;
    }

    private void RemoveEntity(ulong objectId)
    {
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId != objectId)
                continue;
            for (var move = index; move + 1 < _entityCount; move++)
                _entities[move] = _entities[move + 1];
            _entityCount--;
            return;
        }
    }

    // 删除某目标身上的全部状态（DoT 与 debuff），两张表一起搬。玩家死亡那条路走的是
    // `ClearPlayerStatuses`，它保留目标身上的状态；这里正好相反。
    // `atMs`：消失边界（有 `DespawnMs` 时）比发现消失的这一步末尾更准确；不传则记当前时钟。
    private void RemoveStatusesForTarget(ulong objectId, long? atMs = null)
    {
        var kept = 0;
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statuses[index].TargetObjectId == objectId)
            {
                // 目标消失/死亡：它身上的状态在此刻被移除（诊断时间轴只记录）。
                if (atMs is { } boundary)
                {
                    RecordStatusChangeAt(boundary, DiagnosticStatusChange.Removed, _statuses[index].StatusId,
                        _statuses[index].TargetObjectId, remainingMs: null);
                }
                else
                {
                    RecordStatusChange(DiagnosticStatusChange.Removed, _statuses[index].StatusId,
                        _statuses[index].TargetObjectId, remainingMs: null);
                }

                if (_statuses[index].SourceObjectId != _player.ObjectId || _statuses[index].TargetObjectId != _player.ObjectId)
                {
                    EmitFrameEvent(
                        CombatEventKind.StatusRemoved,
                        _statuses[index].SourceObjectId ?? 0UL,
                        _statuses[index].StatusId,
                        _statuses[index].TargetObjectId,
                        _statuses[index].Stacks is > 0 ? _statuses[index].Stacks!.Value : 1u);
                }

                continue;
            }
            if (kept != index)
            {
                _statuses[kept] = _statuses[index];
                _statusRuntimes[kept] = _statusRuntimes[index];
            }

            kept++;
        }

        _statusCount = kept;
    }

    private void ClearTimelineTargets()
    {
        for (var index = 0; index < _timelineTargetCount; index++)
        {
            var objectId = _timelineTargets[index].ObjectId;
            if (objectId == 0)
                continue;
            RemoveStatusesForTarget(objectId);
            // 场景自己铺的实体只解绑、不删：换轴（或重装同一份轴）不该把场景的实体表改掉。
            // 世界新建的目标才随旧轴一起删除。
            if (_timelineTargets[index].Created)
                RemoveEntity(objectId);
            if (_currentTarget.ObjectId == objectId)
                _currentTarget = new CurrentTargetSnapshot(null);
        }

        _timelineTargetCount = 0;
        _dotBlacklistCount = 0;
    }

    // 焦点并发上限在解析器已经校验过一次；这里再校验一次，因为 `TimelineSchedule` 也可以由代码直接构造。
    // 判据与 `TimelineScheduleReader.ValidateFocusConcurrency` 相同：只数可选中区间，不数存活。
    private static void ValidateTimelineShape(TimelineSchedule timeline)
    {
        if (timeline.Targets.Count > TimelineTargetCapacity)
            throw new ArgumentException($"时间轴目标 {timeline.Targets.Count} 个，超过世界的容量 {TimelineTargetCapacity}。", nameof(timeline));
        if (timeline.DotBlacklist.Count > DotBlacklistCapacity)
            throw new ArgumentException($"DoT 黑名单 {timeline.DotBlacklist.Count} 条，超过世界的容量 {DotBlacklistCapacity}。", nameof(timeline));

        var events = new List<(long TimeMs, int Delta)>();
        foreach (var target in timeline.Targets)
        {
            if (target.Role != TimelineTargetRole.Focus)
                continue;

            if (target.Targetable.Count > 0)
            {
                foreach (var interval in target.Targetable)
                {
                    events.Add((interval.StartMs, 1));
                    events.Add((interval.EndMs, -1));
                }
            }
            else
            {
                events.Add((target.SpawnMs, 1));
                var despawnMs = target.DespawnMs ?? (timeline.LengthMs > 0 ? timeline.LengthMs : long.MaxValue);
                events.Add((despawnMs, -1));
            }
        }

        events.Sort(static (left, right) =>
            left.TimeMs != right.TimeMs ? left.TimeMs.CompareTo(right.TimeMs) : left.Delta.CompareTo(right.Delta));

        var alive = 0;
        foreach (var (timeMs, delta) in events)
        {
            alive += delta;
            if (alive > 2)
                throw new ArgumentException($"时间轴在 {timeMs}ms 有超过 2 个可选中焦点目标。", nameof(timeline));
        }
    }

    // 时间轴目标在运行期的私有状态。`Target` 是声明，其余是这个世界里的事实。
    private struct TimelineTargetRuntime(TimelineTarget target)
    {
        public TimelineTarget Target = target;
        public ulong ObjectId;
        public string Name = target.Name ?? target.Id;
        public bool Present;
        public bool Targetable;
        public bool Dead;
        public bool Despawning;
        public bool Created;
    }

    private readonly record struct PhaseActiveWindow(long StartMs, long EndMs, FightWindow Window, string? TargetId);

    private void EnsurePhaseCollectionsAllocated(TimelinePhaseGraph graph)
    {
        _phaseTriggerCounts ??= new Dictionary<TimelinePhaseTrigger, int>();
        _phaseCountedTriggers ??= [];
        _phaseActiveCasts ??= new HashSet<(ulong Actor, uint Action)>(EntityCapacity);
        _phaseSeenActors ??= new Dictionary<ulong, (uint DataId, uint? BattleNpcNameId)>(EntityCapacity);
        _phasePrevStatuses ??= new Dictionary<(ulong TargetObjectId, uint StatusId), uint>(EntityCapacity);
        _phaseCurrStatuses ??= new Dictionary<(ulong TargetObjectId, uint StatusId), uint>(EntityCapacity);
        _phaseStatusDedup ??= new HashSet<ulong>(64);
        _phaseIdToIndex ??= new Dictionary<string, int>(graph.Phases.Count, StringComparer.Ordinal);
        _phaseIdToIndex.Clear();
        var maxSyncPoints = 0;
        for (var index = 0; index < graph.Phases.Count; index++)
        {
            var phase = graph.Phases[index];
            _phaseIdToIndex[phase.Id] = index;
            maxSyncPoints = Math.Max(maxSyncPoints, phase.SyncPoints.Count);
        }

        // Reserve the largest phase once so transitions never resize the buffer.
        if (_phaseSyncFired.Length < maxSyncPoints)
            _phaseSyncFired = new bool[maxSyncPoints];
    }

    private void ResetPhaseEvalMemo()
    {
        _lastPhaseEvalMs = long.MinValue;
        _lastPhaseEvalEventWatermark = 0;
        _lastPhaseEvalEntityCount = -1;
        _lastPhaseEvalStatusCount = -1;
        _lastPhaseEvalWeatherId = null;
    }

    private void ResetPhaseState()
    {
        _phaseIndex = -1;
        _phaseStartMs = 0;
        _phaseClockOffsetMs = 0;
        _phaseTransitionCount = 0;
        _phaseWindowCount = 0;
        _phaseKnownActorCount = 0;
        _phaseTargetabilityCount = 0;
        _phaseTriggerCounts?.Clear();
        _phaseCountedTriggers?.Clear();
        _phaseActiveCasts?.Clear();
        _phaseSeenActors?.Clear();
        _phasePrevStatuses?.Clear();
        _phaseCurrStatuses?.Clear();
        _phaseStatusDedup?.Clear();
        _phaseIdToIndex?.Clear();
        _phaseObservedEventSequence = 0;
        _phaseLastWeatherId = null;
        ResetPhaseEvalMemo();
        Array.Clear(_phaseSyncFired);
    }

    private void EnterPhase(TimelinePhaseGraph graph, int phaseIndex, long atMs, bool scheduleEvents, long entryOffsetMs = 0)
    {
        _phaseIndex = phaseIndex;
        _phaseStartMs = atMs;
        _phaseClockOffsetMs = entryOffsetMs;
        Array.Clear(_phaseSyncFired);
        _phaseSeenActors?.Clear();

        var phase = graph.Phases[phaseIndex];
        RebuildPhaseCountedTriggers(phase);
        if (phase.Windows.Count > _phaseWindows.Length)
            throw new InvalidOperationException($"Phase '{phase.Id}' has {phase.Windows.Count} windows, exceeding capacity {_phaseWindows.Length}.");
        if (phase.SyncPoints.Count > _phaseSyncFired.Length)
            throw new InvalidOperationException($"Phase '{phase.Id}' has {phase.SyncPoints.Count} sync points, exceeding capacity {_phaseSyncFired.Length}.");
        _phaseWindowCount = 0;
        for (var index = 0; index < phase.Windows.Count; index++)
        {
            var script = phase.Windows[index];
            _phaseWindows[_phaseWindowCount++] = new PhaseActiveWindow(
                atMs + script.OffsetMs,
                atMs + script.OffsetMs + script.DurationMs,
                (FightWindow)(byte)script.Window,
                script.TargetId);
        }

        if (scheduleEvents)
            ScheduleCurrentPhaseEvents();
    }

    private void RebuildPhaseCountedTriggers(TimelinePhase phase)
    {
        var counts = _phaseTriggerCounts!;
        var counted = _phaseCountedTriggers!;
        counts.Clear();
        counted.Clear();

        for (var i = 0; i < phase.Transitions.Count; i++)
            Register(phase.Transitions[i].Trigger);
        for (var i = 0; i < phase.SyncPoints.Count; i++)
            Register(phase.SyncPoints[i].Trigger);

        void Register(TimelinePhaseTrigger trigger)
        {
            if (IsPhaseCountedKind(trigger.Kind) && trigger.Occurrence > 1 && counts.TryAdd(trigger, 0))
                counted.Add(trigger);
            for (var c = 0; c < trigger.Children.Count; c++)
                Register(trigger.Children[c]);
        }
    }

    private void ScheduleCurrentPhaseEvents()
    {
        for (var index = 0; index < _phaseWindowCount; index++)
        {
            var w = _phaseWindows[index];
            EnqueueIfDue(WorldEventKind.ScheduleBoundary, w.StartMs, 1000 + (index * 2));
            EnqueueIfDue(WorldEventKind.ScheduleBoundary, w.EndMs, 1000 + (index * 2) + 1);
            if ((w.Window & FightWindow.PlayerDead) != 0)
            {
                EnqueueIfDue(WorldEventKind.Death, w.StartMs, 1000 + index);
                EnqueueIfDue(WorldEventKind.Resurrect, w.EndMs, 1000 + index);
            }
        }

        if (_schedule.Timeline.PhaseGraph is { } graph && (uint)_phaseIndex < (uint)graph.Phases.Count)
        {
            var phase = graph.Phases[_phaseIndex];
            for (var index = 0; index < phase.Transitions.Count; index++)
            {
                var trigger = phase.Transitions[index].Trigger;
                if (trigger.Kind == TimelinePhaseTriggerKind.Time)
                    EnqueueIfDue(WorldEventKind.ScheduleBoundary, _phaseStartMs + trigger.AtMs, 2000 + index);
            }
        }
    }

    private ulong CurrentPendingEventWatermark()
    {
        var maxSeq = _phaseObservedEventSequence;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            if (_pendingFrameEvents[index].SourceSequence > maxSeq)
                maxSeq = _pendingFrameEvents[index].SourceSequence;
        }
        return maxSeq;
    }

    private void AdvancePhaseGraph(TimelinePhaseGraph graph, long toMs)
    {
        var watermarkBefore = CurrentPendingEventWatermark();
        if (toMs == _lastPhaseEvalMs
            && watermarkBefore == _lastPhaseEvalEventWatermark
            && _entityCount == _lastPhaseEvalEntityCount
            && _statusCount == _lastPhaseEvalStatusCount
            && _encounter.WeatherId == _lastPhaseEvalWeatherId)
        {
            return;
        }

        var phase = graph.Phases[_phaseIndex];
        var elapsed = Math.Max(0L, (toMs - _phaseStartMs) + _phaseClockOffsetMs);
        PopulatePhaseCurrentStatuses();

        var countedTriggers = _phaseCountedTriggers!;
        var triggerCounts = _phaseTriggerCounts!;
        for (var index = 0; index < countedTriggers.Count; index++)
        {
            var counted = countedTriggers[index];
            triggerCounts[counted] += ObservePhaseCountedTrigger(counted);
        }

        // 按 Priority 降序、声明顺序竞争（FirstWins，无分配扫描）。
        var bestIdx = -1;
        var bestPriority = int.MinValue;
        var bestTargetIndex = -1;
        for (var index = 0; index < phase.Transitions.Count; index++)
        {
            var transition = phase.Transitions[index];
            var targetIdx = FindPhaseIndex(graph, transition.TargetPhaseId);
            if (targetIdx < 0 || (targetIdx == _phaseIndex && !graph.Phases[targetIdx].Reentrant))
                continue;

            if (transition.Priority > bestPriority || bestIdx < 0)
            {
                if (EvaluatePhaseTrigger(transition.Trigger, elapsed))
                {
                    bestIdx = index;
                    bestPriority = transition.Priority;
                    bestTargetIndex = targetIdx;
                }
            }
        }

        if (bestIdx >= 0)
        {
            var entryOffsetMs = phase.Transitions[bestIdx].EntryOffsetMs;
            _phaseTransitionCount++;
            EnterPhase(graph, bestTargetIndex, toMs, scheduleEvents: true, entryOffsetMs);
            phase = graph.Phases[_phaseIndex];
            elapsed = entryOffsetMs;
        }

        for (var index = 0; index < phase.SyncPoints.Count && index < _phaseSyncFired.Length; index++)
        {
            if (_phaseSyncFired[index])
                continue;
            var sync = phase.SyncPoints[index];
            var minMs = sync.ExpectedOffsetMs - sync.WindowBeforeMs;
            var maxMs = sync.ExpectedOffsetMs + sync.WindowAfterMs;
            if (elapsed < minMs || elapsed > maxMs)
                continue;
            if (EvaluatePhaseTrigger(sync.Trigger, elapsed))
            {
                _phaseSyncFired[index] = true;
                _phaseClockOffsetMs += sync.ExpectedOffsetMs - elapsed;
                elapsed = sync.ExpectedOffsetMs;
            }
        }

        AdvancePhaseObservedEventWatermark();
        RefreshPhaseEntityCaches();
        _lastPhaseEvalMs = toMs;
        _lastPhaseEvalEventWatermark = _phaseObservedEventSequence;
        _lastPhaseEvalEntityCount = _entityCount;
        _lastPhaseEvalStatusCount = _statusCount;
        _lastPhaseEvalWeatherId = _encounter.WeatherId;
    }

    private bool EvaluatePhaseTrigger(TimelinePhaseTrigger trigger, long elapsedMs)
    {
        switch (trigger.Kind)
        {
            case TimelinePhaseTriggerKind.Time:
                return elapsedMs >= trigger.AtMs;

            case TimelinePhaseTriggerKind.HpBelow:
                for (var index = 0; index < _entityCount; index++)
                {
                    var snapshot = _entities[index].Snapshot;
                    if (!MatchesPhaseEntityFilter(in snapshot, trigger.EntityDataId, trigger.BnpcNameId, defaultBossOnly: true))
                        continue;
                    if (snapshot.CurrentHp is { } cur && snapshot.MaxHp is > 0 and { } max)
                    {
                        if ((cur * 100.0) / max < trigger.HpPercent)
                            return true;
                    }
                }
                return false;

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
                    ? _phaseTriggerCounts![trigger] >= trigger.Occurrence
                    : ObservePhaseCountedTrigger(trigger) > 0;

            case TimelinePhaseTriggerKind.ActorSpawn:
                for (var index = 0; index < _entityCount; index++)
                {
                    var snapshot = _entities[index].Snapshot;
                    if (trigger.NameId != 0 && snapshot.BattleNpcNameId != trigger.NameId)
                        continue;
                    if (trigger.EntityDataId is { } dId && snapshot.DataId != dId)
                        continue;
                    if (!ContainsKnownPhaseActor(snapshot.ObjectId))
                        return true;
                }
                return false;

            case TimelinePhaseTriggerKind.ActorDespawn:
                return EvaluatePhaseActorDespawn(trigger);

            case TimelinePhaseTriggerKind.TargetableChanged:
                for (var index = 0; index < _entityCount; index++)
                {
                    var snapshot = _entities[index].Snapshot;
                    if (!MatchesPhaseEntityFilter(in snapshot, trigger.EntityDataId, trigger.BnpcNameId, defaultBossOnly: false))
                        continue;
                    if (snapshot.IsTargetable is { } cur
                        && TryGetPrevPhaseTargetable(snapshot.ObjectId, out var prev)
                        && prev != cur
                        && cur == trigger.Targetable)
                        return true;
                }
                return false;

            case TimelinePhaseTriggerKind.VoiceLine:
                if (trigger.YellId is { } yellId)
                {
                    for (var index = 0; index < _pendingFrameEventCount; index++)
                    {
                        ref readonly var ev = ref _pendingFrameEvents[index];
                        if (ev.SourceSequence > _phaseObservedEventSequence
                            && ev.Kind == CombatEventKind.NpcYell
                            && ev.ActionId == yellId)
                            return true;
                    }
                }
                return false;

            case TimelinePhaseTriggerKind.Any:
                for (var index = 0; index < trigger.Children.Count; index++)
                {
                    if (EvaluatePhaseTrigger(trigger.Children[index], elapsedMs))
                        return true;
                }
                return false;

            case TimelinePhaseTriggerKind.All:
                if (trigger.Children.Count == 2 && TryMatchPhaseRetirement(trigger.Children[0], trigger.Children[1], out var retired))
                    return retired;
                if (trigger.Children.Count == 0)
                    return false;
                for (var index = 0; index < trigger.Children.Count; index++)
                {
                    if (!EvaluatePhaseTrigger(trigger.Children[index], elapsedMs))
                        return false;
                }
                return true;

            default:
                return false;
        }
    }

    private bool EvaluatePhaseActorDespawn(TimelinePhaseTrigger trigger)
    {
        var seenActors = _phaseSeenActors;
        if (seenActors is null || seenActors.Count == 0)
            return false;

        if (!trigger.AllCleared)
        {
            foreach (var (objectId, info) in seenActors)
            {
                if (trigger.NameId != 0 && info.BattleNpcNameId != trigger.NameId)
                    continue;
                if (trigger.EntityDataId is { } dataId && info.DataId != dataId)
                    continue;
                var entityIndex = IndexOfEntity(objectId);
                if (entityIndex < 0 || _entities[entityIndex].Snapshot.IsDead == true)
                    return true;
            }
            return false;
        }

        var seenAny = false;
        foreach (var (_, info) in seenActors)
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

        for (var index = 0; index < _entityCount; index++)
        {
            var snapshot = _entities[index].Snapshot;
            if (snapshot.IsDead == true)
                continue;
            if (trigger.NameId != 0 && snapshot.BattleNpcNameId != trigger.NameId)
                continue;
            if (trigger.EntityDataId is { } dataId && snapshot.DataId != dataId)
                continue;
            return false;
        }
        return true;
    }

    private bool TryMatchPhaseRetirement(TimelinePhaseTrigger hp, TimelinePhaseTrigger edge, out bool retired)
    {
        retired = false;
        if (hp.Kind == TimelinePhaseTriggerKind.TargetableChanged)
            (hp, edge) = (edge, hp);
        if (hp.Kind != TimelinePhaseTriggerKind.HpBelow || edge.Kind != TimelinePhaseTriggerKind.TargetableChanged || edge.Targetable
            || hp.EntityDataId != edge.EntityDataId || hp.BnpcNameId != edge.BnpcNameId
            || (hp.EntityDataId is null && hp.BnpcNameId is null))
            return false;
        for (var index = 0; index < _entityCount; index++)
        {
            var snapshot = _entities[index].Snapshot;
            if (snapshot.IsTargetable == false
                && MatchesPhaseEntityFilter(in snapshot, hp.EntityDataId, hp.BnpcNameId, defaultBossOnly: false)
                && snapshot.MaxHp is > 0 and var max && snapshot.CurrentHp is { } current
                && (current * 100.0) / max < hp.HpPercent
                && TryGetPrevPhaseTargetable(snapshot.ObjectId, out var prev) && prev)
            {
                retired = true;
                break;
            }
        }
        return true;
    }

    private static bool IsPhaseCountedKind(TimelinePhaseTriggerKind kind) => kind is
        TimelinePhaseTriggerKind.AbilityCast
        or TimelinePhaseTriggerKind.ActionEffect
        or TimelinePhaseTriggerKind.StatusChanged
        or TimelinePhaseTriggerKind.Headmarker
        or TimelinePhaseTriggerKind.Tether
        or TimelinePhaseTriggerKind.MapEffect
        or TimelinePhaseTriggerKind.DirectorUpdate
        or TimelinePhaseTriggerKind.ActionTimeline
        or TimelinePhaseTriggerKind.WeatherChanged;

    private int ObservePhaseCountedTrigger(TimelinePhaseTrigger trigger) => trigger.Kind switch
    {
        TimelinePhaseTriggerKind.AbilityCast => ObservePhaseAbilityCast(trigger),
        TimelinePhaseTriggerKind.ActionEffect => ObservePhaseActionEffect(trigger),
        TimelinePhaseTriggerKind.StatusChanged => ObservePhaseStatusChanged(trigger),
        TimelinePhaseTriggerKind.Headmarker => ObservePhaseHeadmarker(trigger),
        TimelinePhaseTriggerKind.Tether => ObservePhaseTether(trigger),
        TimelinePhaseTriggerKind.MapEffect => ObservePhaseMapEffect(trigger),
        TimelinePhaseTriggerKind.DirectorUpdate => ObservePhaseDirectorUpdate(trigger),
        TimelinePhaseTriggerKind.ActionTimeline => ObservePhaseActionTimeline(trigger),
        TimelinePhaseTriggerKind.WeatherChanged => ObservePhaseWeatherChanged(trigger),
        _ => 0,
    };

    private int ObservePhaseWeatherChanged(TimelinePhaseTrigger trigger)
    {
        if (trigger.WeatherId is not { } expected || expected == 0)
            return 0;
        if (_encounter.WeatherId is not { } current || current == 0)
            return 0;
        return _phaseLastWeatherId is { } previous && previous != current && current == expected ? 1 : 0;
    }

    private int ObservePhaseAbilityCast(TimelinePhaseTrigger trigger)
    {
        if (trigger.CastStage == TimelineCastStage.Finish)
        {
            var finished = 0;
            for (var index = 0; index < _pendingFrameEventCount; index++)
            {
                ref readonly var ev = ref _pendingFrameEvents[index];
                if (ev.SourceSequence > _phaseObservedEventSequence
                    && ev.Kind == CombatEventKind.CastFinished
                    && ev.ActionId == trigger.ActionId
                    && MatchesPhaseActorFilter(ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    finished++;
            }
            return finished;
        }

        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.CastStarted
                && ev.ActionId == trigger.ActionId
                && MatchesPhaseActorFilter(ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }

        for (var index = 0; index < _entityCount; index++)
        {
            var snapshot = _entities[index].Snapshot;
            if (snapshot.IsCasting != true || snapshot.CastActionId != trigger.ActionId
                || !MatchesPhaseEntityFilter(in snapshot, trigger.EntityDataId, trigger.BnpcNameId, defaultBossOnly: false))
                continue;
            if (_phaseActiveCasts is not null && _phaseActiveCasts.Contains((snapshot.ObjectId, trigger.ActionId)))
                continue;
            var seenInEvents = false;
            for (var evIndex = 0; evIndex < _pendingFrameEventCount; evIndex++)
            {
                ref readonly var ev = ref _pendingFrameEvents[evIndex];
                if (ev.SourceSequence > _phaseObservedEventSequence
                    && ev.Kind == CombatEventKind.CastStarted
                    && ev.ActorObjectId == snapshot.ObjectId
                    && ev.ActionId == trigger.ActionId)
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

    private int ObservePhaseActionEffect(TimelinePhaseTrigger trigger)
    {
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.ActionEffect
                && ev.ActionId == trigger.ActionId
                && !(trigger.EntityDataId is null && trigger.BnpcNameId is null && ev.ActorObjectId == _player.ObjectId)
                && MatchesPhaseActorFilter(ev.ActorObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private int ObservePhaseStatusChanged(TimelinePhaseTrigger trigger)
    {
        var dedup = _phaseStatusDedup!;
        var prevStatuses = _phasePrevStatuses!;
        var currStatuses = _phaseCurrStatuses!;
        dedup.Clear();
        var expectedEventKind = trigger.StatusGained ? CombatEventKind.StatusApplied : CombatEventKind.StatusRemoved;
        var observed = 0;

        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence <= _phaseObservedEventSequence
                || ev.Kind != expectedEventKind
                || ev.ActionId != trigger.StatusId)
                continue;
            if (trigger.MinStacks is { } minEventStacks && ev.AuxiliaryValue < minEventStacks)
                continue;
            if (!MatchesPhaseEventEntityFilter(in ev, trigger.EntityDataId, trigger.BnpcNameId))
                continue;
            dedup.Add(ev.TargetObjectId ?? ev.ActorObjectId);
            observed++;
        }

        if (trigger.StatusGained)
        {
            for (var index = 0; index < _statusCount; index++)
            {
                var status = _statuses[index];
                if (status.StatusId != trigger.StatusId)
                    continue;
                uint stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
                if (trigger.MinStacks is { } minStacks && stacks < minStacks)
                    continue;
                if (!MatchesPhaseStatusTargetFilter(status.TargetObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    continue;
                var hadPrev = prevStatuses.TryGetValue((status.TargetObjectId, status.StatusId), out var prevStacks);
                var crossed = !hadPrev || (trigger.MinStacks is { } threshold && prevStacks < threshold && stacks >= threshold);
                if (!crossed)
                    continue;
                if (dedup.Add(status.TargetObjectId))
                    observed++;
            }
        }
        else
        {
            foreach (var (key, prevStacks) in prevStatuses)
            {
                if (key.StatusId != trigger.StatusId)
                    continue;
                if (trigger.MinStacks is { } minStacks && prevStacks < minStacks)
                    continue;
                if (currStatuses.ContainsKey(key))
                    continue;
                if (!MatchesPhaseStatusTargetFilter(key.TargetObjectId, trigger.EntityDataId, trigger.BnpcNameId))
                    continue;
                if (dedup.Add(key.TargetObjectId))
                    observed++;
            }
        }

        return observed;
    }

    private int ObservePhaseHeadmarker(TimelinePhaseTrigger trigger)
    {
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.Headmarker
                && ev.ActionId == trigger.IconId
                && MatchesPhaseEventEntityFilter(in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private int ObservePhaseTether(TimelinePhaseTrigger trigger)
    {
        var expected = trigger.Active ? CombatEventKind.Tether : CombatEventKind.TetherBroken;
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == expected
                && ev.ActionId == trigger.TetherId
                && MatchesPhaseEventEntityFilter(in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private int ObservePhaseMapEffect(TimelinePhaseTrigger trigger)
    {
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.MapEffect
                && ev.ActionId == trigger.MapState
                && ev.AuxiliaryValue == trigger.MapIndex)
                observed++;
        }
        return observed;
    }

    private int ObservePhaseDirectorUpdate(TimelinePhaseTrigger trigger)
    {
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.DirectorUpdate
                && ev.ActionId == trigger.DirectorUpdateId
                && (trigger.DirectorParam1 is null || ev.AuxiliaryValue == trigger.DirectorParam1.Value))
                observed++;
        }
        return observed;
    }

    private int ObservePhaseActionTimeline(TimelinePhaseTrigger trigger)
    {
        var observed = 0;
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            ref readonly var ev = ref _pendingFrameEvents[index];
            if (ev.SourceSequence > _phaseObservedEventSequence
                && ev.Kind == CombatEventKind.PlayActionTimeline
                && ev.ActionId == trigger.ActionTimelineId
                && MatchesPhaseEventEntityFilter(in ev, trigger.EntityDataId, trigger.BnpcNameId))
                observed++;
        }
        return observed;
    }

    private bool MatchesPhaseActorFilter(ulong actorObjectId, uint? entityDataId, uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;
        var index = IndexOfEntity(actorObjectId);
        if (index < 0)
            return false;
        var snapshot = _entities[index].Snapshot;
        return MatchesPhaseEntityFilter(in snapshot, entityDataId, bnpcNameId, defaultBossOnly: false);
    }

    private bool MatchesPhaseEventEntityFilter(in CombatEvent ev, uint? entityDataId, uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;
        if (MatchesPhaseActorFilter(ev.ActorObjectId, entityDataId, bnpcNameId))
            return true;
        return ev.TargetObjectId is { } targetId && MatchesPhaseActorFilter(targetId, entityDataId, bnpcNameId);
    }

    private bool MatchesPhaseStatusTargetFilter(ulong targetObjectId, uint? entityDataId, uint? bnpcNameId)
    {
        if (entityDataId is null && bnpcNameId is null)
            return true;
        var index = IndexOfEntity(targetObjectId);
        if (index >= 0)
        {
            var snapshot = _entities[index].Snapshot;
            return MatchesPhaseEntityFilter(in snapshot, entityDataId, bnpcNameId, defaultBossOnly: false);
        }
        if (_phaseSeenActors is { } seenActors && seenActors.TryGetValue(targetObjectId, out var seen))
        {
            if (entityDataId is { } dataId && seen.DataId != dataId)
                return false;
            if (bnpcNameId is { } nameId && seen.BattleNpcNameId != nameId)
                return false;
            return true;
        }
        return false;
    }

    private static bool MatchesPhaseEntityFilter(
        in EntitySnapshot snapshot,
        uint? entityDataId,
        uint? bnpcNameId,
        bool defaultBossOnly)
    {
        if (entityDataId is { } dataId && snapshot.DataId != dataId)
            return false;
        if (bnpcNameId is { } nameId && snapshot.BattleNpcNameId != nameId)
            return false;
        if (defaultBossOnly && entityDataId is null && bnpcNameId is null && snapshot.IsBoss != true && snapshot.Category != CombatEntityCategory.Hostile)
            return false;
        return true;
    }

    private void PopulatePhaseCurrentStatuses()
    {
        if (_phaseCurrStatuses is not { } currStatuses)
            return;
        currStatuses.Clear();
        for (var index = 0; index < _statusCount; index++)
        {
            var status = _statuses[index];
            var key = (status.TargetObjectId, status.StatusId);
            uint stacks = status.Stacks is > 0 ? status.Stacks.Value : 1u;
            if (!currStatuses.TryGetValue(key, out var existing) || stacks > existing)
                currStatuses[key] = stacks;
        }
    }

    private void AdvancePhaseObservedEventWatermark()
    {
        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            if (_pendingFrameEvents[index].SourceSequence > _phaseObservedEventSequence)
                _phaseObservedEventSequence = _pendingFrameEvents[index].SourceSequence;
        }
    }

    private FightWindow ActivePhaseGlobalWindowAt(long ms)
    {
        var window = FightWindow.None;
        for (var index = 0; index < _phaseWindowCount; index++)
        {
            var w = _phaseWindows[index];
            if (w.TargetId is not null)
                continue;
            if (ms >= w.StartMs && ms < w.EndMs)
                window |= w.Window;
        }
        return window;
    }

    private bool HasActiveTargetPhaseUntargetable(string targetId, long ms)
    {
        for (var index = 0; index < _phaseWindowCount; index++)
        {
            var w = _phaseWindows[index];
            if (w.TargetId is null || !string.Equals(w.TargetId, targetId, StringComparison.Ordinal))
                continue;
            if ((w.Window & FightWindow.Untargetable) != 0 && ms >= w.StartMs && ms < w.EndMs)
                return true;
        }
        return false;
    }

    private long PhaseCoveredMs(FightWindow mask, long fromMs, long toMs)
    {
        if (mask == FightWindow.None || toMs <= fromMs)
            return 0;

        Span<long> starts = stackalloc long[MaxActivePhaseWindows];
        Span<long> ends = stackalloc long[MaxActivePhaseWindows];
        var count = 0;
        for (var index = 0; index < _phaseWindowCount; index++)
        {
            var w = _phaseWindows[index];
            if (w.TargetId is not null || (w.Window & mask) == 0)
                continue;
            var start = Math.Max(w.StartMs, fromMs);
            var end = Math.Min(w.EndMs, toMs);
            if (end <= start)
                continue;

            var pos = count;
            while (pos > 0 && starts[pos - 1] > start)
            {
                starts[pos] = starts[pos - 1];
                ends[pos] = ends[pos - 1];
                pos--;
            }
            starts[pos] = start;
            ends[pos] = end;
            count++;
        }

        if (count == 0)
            return 0;

        var total = 0L;
        var curStart = starts[0];
        var curEnd = ends[0];
        for (var index = 1; index < count; index++)
        {
            var nextStart = starts[index];
            var nextEnd = ends[index];
            if (nextStart <= curEnd)
            {
                if (nextEnd > curEnd)
                    curEnd = nextEnd;
            }
            else
            {
                total += curEnd - curStart;
                curStart = nextStart;
                curEnd = nextEnd;
            }
        }

        return total + (curEnd - curStart);
    }

    private int FindPhaseIndex(TimelinePhaseGraph graph, string phaseId)
    {
        if (_phaseIdToIndex is { Count: > 0 } map && map.TryGetValue(phaseId, out var cached))
            return cached;
        for (var index = 0; index < graph.Phases.Count; index++)
        {
            if (string.Equals(graph.Phases[index].Id, phaseId, StringComparison.Ordinal))
                return index;
        }
        return -1;
    }

    private bool ContainsKnownPhaseActor(ulong objectId)
    {
        for (var index = 0; index < _phaseKnownActorCount; index++)
        {
            if (_phaseKnownActors[index] == objectId)
                return true;
        }
        return false;
    }

    private bool TryGetPrevPhaseTargetable(ulong objectId, out bool targetable)
    {
        for (var index = 0; index < _phaseTargetabilityCount; index++)
        {
            if (_phaseTargetability[index].ObjectId == objectId)
            {
                targetable = _phaseTargetability[index].Targetable;
                return true;
            }
        }
        targetable = false;
        return false;
    }

    private void RefreshPhaseEntityCaches()
    {
        var count = Math.Min(_entityCount, _phaseKnownActors.Length);
        var activeCasts = _phaseActiveCasts;
        var seenActors = _phaseSeenActors;
        activeCasts?.Clear();

        var tCount = 0;
        var tLimit = _phaseTargetability.Length;
        for (var index = 0; index < _entityCount; index++)
        {
            var snapshot = _entities[index].Snapshot;
            if (index < count)
            {
                _phaseKnownActors[index] = snapshot.ObjectId;
                if (activeCasts is not null && snapshot.IsCasting == true && snapshot.CastActionId is { } actionId)
                    activeCasts.Add((snapshot.ObjectId, actionId));
                if (seenActors is not null && snapshot.IsDead != true)
                    seenActors[snapshot.ObjectId] = (snapshot.DataId, snapshot.BattleNpcNameId);
            }
            if (tCount < tLimit && snapshot.IsTargetable is { } targetable)
                _phaseTargetability[tCount++] = (snapshot.ObjectId, targetable);
        }
        _phaseKnownActorCount = count;
        _phaseTargetabilityCount = tCount;

        if (_phasePrevStatuses is not null && _phaseCurrStatuses is not null)
            (_phasePrevStatuses, _phaseCurrStatuses) = (_phaseCurrStatuses, _phasePrevStatuses);
        _phaseLastWeatherId = _encounter.WeatherId;
    }
}
