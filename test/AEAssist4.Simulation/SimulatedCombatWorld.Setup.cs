using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 场景 setup：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── 帧外标量 ────────────────────────────────────────────────────
    //
    // 这三个是执行门控读数（热键门控 / 执行门），帧外也要能判。它们与帧里的分区同源：
    // "在战斗中"只有遭遇快照一个出处，"玩家死了"只有玩家记录一个出处——这样就不会出现
    // "帧里说在战斗中、帧外读数说不在"这种同一批事实两个答案的情形。

    public bool IsInCombat => _encounter.InCombat == true;
    public bool IsBetweenAreas => _encounter.IsBetweenAreas == true;
    public bool IsPlayerDead => _player.IsDead;

    /// <summary>当前读条的动作 id；0 = 没在读条。`IMemApiAction.CurrentCastingActionId`、帧的玩家分区
    /// 与对象层读的都是这一个字段——读条只有一处记账，别的都是它的视图。</summary>
    public uint CastingActionId => _castingActionId;

    /// <summary>读条剩余毫秒；没在读条时为 null（"没有读条"与"读条剩余 0"是两件事）。</summary>
    public long? CastRemainingMs => _castingActionId == 0 ? null : _castRemainingMs;

    /// <summary>当前读条总时长毫秒；没在读条时为 null。</summary>
    public long? CastTotalMs => _castingActionId == 0 ? null : _activeCast.TotalCastMs;

    /// <summary>当前读条锁定的目标 ObjectId；没在读条时为 null。</summary>
    public ulong? CastTargetObjectId =>
        _castingActionId == 0
            ? null
            : _activeCast.Target.Kind == ResolvedActionTargetKind.ObjectId
                ? _activeCast.Target.ObjectId
                : _player.ObjectId;

    /// <summary>世界里的本地玩家。`IMemApiClient` 的名字/等级/职业/EntityId 都从这一份读。</summary>
    public SimulatedPlayer Player => _player;

    /// <summary>世界的当前玩家等级。等级只有 `SimulatedPlayer` 一处记账，这里不是第二份。</summary>
    public byte PlayerLevel => _player.Level;

    /// <summary>等级同步影响动作资格和替换，不改玩家本来的等级。</summary>
    public byte EffectivePlayerLevel => _encounter.IsLevelSynced == true && _encounter.SyncedLevel is { } synced
        ? synced : PlayerLevel;

    /// <summary>世界里的当前遭遇。`IMemApiDuty` 的副本状态读数与帧里的遭遇分区同源。</summary>
    public EncounterSnapshot Encounter => _encounter;

    /// <summary>当前区域 id。帧头与 `IMemApiDuty.GetCurrentTerritoryId` 同源。</summary>
    public uint TerritoryId => _territoryId;

    /// <summary>登录态。`IClientState.IsLoggedIn` 由它供给，真实 `MemApiClient` 据此决定报不报本地玩家。</summary>
    public bool IsLoggedIn { get; private set; } = true;

    public void SetLoggedIn(bool loggedIn) => IsLoggedIn = loggedIn;

    /// <summary>当前选中的目标 object id；null 表示没有目标。</summary>
    public bool HasCurrentTarget => _currentTarget.ObjectId is not null;

    public ulong? CurrentTargetObjectId => _currentTarget.ObjectId;

    /// <summary>世界当前的实体表。按 Dalamud 形状问世界的替身（对象表、目标表）从它派生。</summary>
    public ReadOnlySpan<SimEntity> Entities => _entities.AsSpan(0, _entityCount);

    /// <summary>世界当前的队伍表。`IPartyList` 的替身与对象层读它。</summary>
    public ReadOnlySpan<PartyMemberSnapshot> Party => _party.AsSpan(0, _partyCount);

    /// <summary>来源是否整体不可用（`SourceLoss` 场景）。对象层据此报"世界没有这个对象"。</summary>
    public bool IsSourceLost => _sourceLost;

    public bool TryGetEntity(ulong objectId, out SimEntity entity)
    {
        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId == objectId)
            {
                entity = _entities[index];
                return true;
            }
        }

        entity = default;
        return false;
    }


    // ── setup（场景只做赋值，战斗规则不在这一层）──────────────────────

    /// <summary>把世界恢复成默认初值（诗人玩家、一场进行中的战斗、诗人量谱），并清掉上一个场景的声明。</summary>
    public void Reset()
    {
        _sourceLost = false;
        _player = SimulatedPlayer.Default;
        // 复唱组与 GCD 依赖默认玩家的时序。
        ResolveJobTiming();
        _currentTarget = new CurrentTargetSnapshot(DefaultTargetObjectId);
        ResetGaugeModel();
        _encounter = DefaultEncounter;
        _territoryId = 1;
        _runtimeSessionId = 1;
        IsLoggedIn = true;
        FocusTargetObjectId = null;
        MouseOverTargetObjectId = null;
        _entityCount = 0;
        _partyCount = 0;
        _statusCount = 0;
        _observation = default;
        _hasObservation = false;
        // 复位声明表与战斗记录，保证相同 setup 具有确定性起点。
        _specCount = 0;
        _builtInSprintUseCount = 0;
        _replacementCount = 0;
        Array.Clear(_usedActionCounts);
        _useLog.Clear();
        _useTargetLog.Clear();
        _useActionDetailLog.Clear();
        _weaponUseCount = 0;
        _procScript = null;
        ProcSeed = SimulatedProcSampler.DefaultSeed;
        _recastCount = 0;
        _itemRecastCount = 0;
        _omnidirectionalCount = 0;
        _actionUsableCount = 0;
        ResetEnemyList();
        _gaugeRuleCount = 0;
        _damageModifierCount = 0;
        _rateModifierCount = 0;
        _potencyScalingCount = 0;
        _linearPotencyScalingCount = 0;
        _hitScalingCount = 0;
        ResetDamage();
        // 状态时间轴仅清空记录，保留 `EnableStatusTimeline` 开关。
        ClearStatusTimeline();
        CombatElapsedMs = 0;
        PotencyInSupportWindow = 0;
        _dotTickPhaseMs = 0;
        _passiveMpRegenEnabled = true;
        ResetParty();
        _schedule = FightSchedule.Free;
        _window = FightWindow.None;
        _forcedIdleMs = 0;
        _invulnerableMs = 0;
        _untargetableMs = 0;
        _timelineTargetCount = 0;
        _dotBlacklistCount = 0;
        ResetPhaseState();
        _hookActionTargetObjectId = 0;
        _hasHookCastGauge = false;
        _hookCastGauge = default;
        LastResurrectionAtMs = 0;
        ResurrectionCount = 0;
        PostResurrectionPotency = 0;
        PostResurrectionGcds = 0;
        _gcdDurationMs = (long)_timing.GcdRecastMs;
        _gcdDurationOverrideMs = null;
        _skillSpeed = null;
        _spellSpeed = null;
        _defaultAnimationLockOverrideMs = null;
        SlidecastWindowOverrideMs = null;
        _dotSpeedMultiplier = 1.0;
        _potionItemId = 0;
        _nextExclusiveRecastGroup = (ushort)(_timing.GcdRecastGroup + 1);
        _animationLockMs = 0f;
        _castingActionId = 0;
        _castRemainingMs = 0;
        _activeCast = default;
        _castGeneration = 0;
        CancelledCastCount = 0;
        _comboActionId = 0;
        _comboExpiresAtMs = 0;
        _lastActionMatchedCombo = false;
        _pendingActionCount = 0;
        _pendingFrameEventCount = 0;
        _copiedPendingActionCount = 0;
        _copiedFrameEventCount = 0;
        _copiedCaptureCount = 0;
        _fieldWaymarks = default;
        _frameEventOverflowed = false;
        _npcCastCount = 0;
        _npcCastGeneration = 0;
        ClearQueue();
        ClearEvents();
        _movementResetHook?.Invoke();
        // `_actionSequence` 保持单调递增（帧侧事件分区依赖相对增量判断）。
    }

    /// <summary>注册模拟移动积分器回调（由 <c>MockMemApiMovement</c> 绑定，随 <see cref="Advance"/> 驱动位置积分）。</summary>
    public void SetMovementIntegrator(Action<long>? onAdvance, Action? onReset = null)
    {
        _movementIntegrator = onAdvance;
        _movementResetHook = onReset;
    }

    /// <summary>换玩家（职业、等级、属性一起换）。同一玩家的运行期位置/移动状态更新时保留在途滑步咏唱，死亡或越界移动时打断。</summary>
    public void SetPlayer(SimulatedPlayer player)
    {
        var jobOrIdentityChanged = player.ObjectId != _player.ObjectId || player.Job != _player.Job;
        if (jobOrIdentityChanged)
        {
            _comboActionId = 0;
            _comboExpiresAtMs = 0;
            CancelQueuedAction();
            CancelActiveCast(refundRecast: false);
        }
        else if (_castingActionId != 0 && player.IsMoving && _castRemainingMs > EffectiveSlidecastWindowMs)
        {
            MoveInterruptedCastCount++;
            if (!NextMoveInterruptIsEmergency)
                UnforcedMoveInterruptedCastCount++;
            NextMoveInterruptIsEmergency = false;
            CancelActiveCast(refundRecast: true);
        }

        _player = player;
        if (jobOrIdentityChanged)
        {
            ResolveJobTiming();
            ResetGaugeModel();
        }

        if (player.IsDead)
        {
            _comboActionId = 0;
            _comboExpiresAtMs = 0;
            CancelQueuedAction();
            CancelActiveCast(refundRecast: true);
            ClearPlayerStatuses();
            ResetGaugeToStart();
        }

        RefreshSpeedDerivedScalars();
        SyncPlayerToParty();
    }

    /// <summary>设置玩家等级。等级是世界的既有字段（`SimulatedPlayer.Level`），不新增平行的等级字段——
    /// 否则帧、`IMemApiClient` 与 `IsUnlocked` 会各读一份，那正是这个环境要避免的"同一批事实两个答案"。</summary>
    public void SetPlayerLevel(byte level)
    {
        _player = _player with { Level = level };
        SyncPlayerToParty();
    }

    public void SetSourceLoss(bool lost) => _sourceLost = lost;

    public void SetHeader(uint territoryId, ulong runtimeSessionId)
    {
        _territoryId = territoryId;
        _runtimeSessionId = runtimeSessionId;
    }

    public void SetCurrentTarget(ulong? objectId) => _currentTarget = new CurrentTargetSnapshot(objectId);

    /// <summary>焦点目标的 object id；null 表示没有。`ITargetManager.FocusTarget` 读它。</summary>
    public ulong? FocusTargetObjectId { get; private set; }

    /// <summary>鼠标指向目标的 object id；null 表示没有。`ITargetManager.MouseOverTarget` 读它。</summary>
    public ulong? MouseOverTargetObjectId { get; private set; }

    public void SetFocusTarget(ulong? objectId) => FocusTargetObjectId = objectId;

    public void SetMouseOverTarget(ulong? objectId) => MouseOverTargetObjectId = objectId;

    // ── 目标侧的原始事实声明（窄口子的模拟侧）──────────────────────────
    //
    // 这两组事等价于真机上的 BNpcBase 表列与 `ActionManager.CanUseActionOnTarget`——只有环境知道，
    // 世界没有从别处推出来的办法。所以它们是场景铺进来的输入：铺了什么，口子就答什么；
    // 没声明过就报"读不到"（`TryRead*` 返回 false），由口子的模拟侧转成明确的失败，
    // 而不是猜一个值——猜出来的 `true` 会让"这个技能打不到那个目标"的分支永远走不到。

    /// <summary>声明"这个 BaseId 是不是全方位"（真机上是 BNpcBase 表的 IsOmnidirectional 列）。</summary>
    public void DeclareOmnidirectional(uint baseId, bool omnidirectional)
    {
        var index = IndexOfKey<OmnidirectionalFact, uint, OmnidirectionalBaseIdSelector>(_omnidirectional, _omnidirectionalCount, baseId);
        if (index >= 0)
        {
            _omnidirectional[index] = new OmnidirectionalFact(baseId, omnidirectional);
            return;
        }

        ThrowIfFull(_omnidirectionalCount, _omnidirectional.Length, "全方向声明");
        _omnidirectional[_omnidirectionalCount++] = new OmnidirectionalFact(baseId, omnidirectional);
    }

    public bool TryReadOmnidirectional(uint baseId, out bool omnidirectional)
    {
        if (TryGetByKey<OmnidirectionalFact, uint, OmnidirectionalBaseIdSelector>(_omnidirectional, _omnidirectionalCount, baseId, out var fact))
        {
            omnidirectional = fact.Omnidirectional;
            return true;
        }

        omnidirectional = false;
        return false;
    }

    /// <summary>声明"能不能对这个目标用这个动作"（真机上是 `ActionManager.CanUseActionOnTarget`）。</summary>
    public void DeclareActionUsableOnTarget(ulong targetObjectId, uint actionId, bool usable)
    {
        var index = IndexOfKey<ActionUsableFact, (ulong TargetObjectId, uint ActionId), ActionUsableKeySelector>(_actionUsable, _actionUsableCount, (targetObjectId, actionId));
        if (index >= 0)
        {
            _actionUsable[index] = new ActionUsableFact(targetObjectId, actionId, usable);
            return;
        }

        ThrowIfFull(_actionUsableCount, _actionUsable.Length, "可用性声明");
        _actionUsable[_actionUsableCount++] = new ActionUsableFact(targetObjectId, actionId, usable);
    }

    public bool TryReadActionUsableOnTarget(ulong targetObjectId, uint actionId, out bool usable)
    {
        if (TryGetByKey<ActionUsableFact, (ulong TargetObjectId, uint ActionId), ActionUsableKeySelector>(_actionUsable, _actionUsableCount, (targetObjectId, actionId), out var fact))
        {
            usable = fact.Usable;
            return true;
        }

        usable = false;
        return false;
    }

    // 值类型键提取器：供定长表泛型特化内联。
    private readonly struct OmnidirectionalBaseIdSelector : IKeySelector<OmnidirectionalFact, uint>
    {
        public uint Select(in OmnidirectionalFact item) => item.BaseId;
    }

    private readonly struct ActionUsableKeySelector : IKeySelector<ActionUsableFact, (ulong TargetObjectId, uint ActionId)>
    {
        public (ulong TargetObjectId, uint ActionId) Select(in ActionUsableFact item) => (item.TargetObjectId, item.ActionId);
    }

    public void SetEncounter(EncounterSnapshot encounter)
    {
        _encounter = encounter;
        if (_gaugeModel is { TimersRequireCombat: true })
            RefreshGaugeEvents();
    }

    /// <summary>设置模拟区域当前天气 ID（供 WeatherChanged 阶段触发端到端测试使用）。</summary>
    public void SetWeather(byte? weatherId)
        => _encounter = _encounter with { WeatherId = weatherId };

    /// <summary>声明"用户选中了哪个目标"。观测时刻不在这里给——它是读的时候从虚拟时钟取的，
    /// 否则一次 setup 之后时间往前走，这个时刻就永远停在过去。</summary>
    public void SetUserTargetObservation(TargetObservationOrigin origin, ulong objectId, CombatEntityCategory? category)
    {
        _observation = new UserTargetObservation(origin, objectId, category, 0);
        _hasObservation = true;
    }

    public void SetEntities(ReadOnlySpan<SimEntity> entities)
    {
        EmitNpcEntityCastDiffs(entities);
        _entityCount = CopyInto(entities, _entities, nameof(entities), "实体表");
        for (var index = 0; index < _entityCount; index++)
            _nonTimelineBaseTargetable[index] = entities[index].Snapshot.IsTargetable ?? true;
        RefreshNonTimelineTargetability();
    }

    /// <summary>向实体表追加或更新一个非战斗交互体（宝箱/机关/出口/事件 NPC 等）。</summary>
    public void AddInteractable(
        ulong objectId,
        uint dataId,
        SimObjectKind kind,
        Vector3 positionYalms,
        string name,
        float hitboxRadiusYalms = 0.5f,
        bool isTargetable = true,
        bool isInteractable = true,
        uint eventId = 0,
        ulong? ownerObjectId = null,
        byte? eventState = null,
        byte? modelState = null,
        int? renderFlags = null)
    {
        var snapshot = new EntitySnapshot(
            objectId,
            dataId,
            CombatEntityCategory.Friendly,
            positionYalms,
            hitboxRadiusYalms,
            FacingRadians: 0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: isTargetable,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: null,
            MaxHp: null,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null)
        {
            ObjectKind = ToEntityObjectKind(kind),
            OwnerObjectId = ownerObjectId,
            EventState = eventState,
            ModelState = modelState,
            RenderFlags = renderFlags
        };
        var entity = new SimEntity(snapshot, name)
        {
            ObjectKind = kind,
            EventId = eventId,
            IsInteractable = isInteractable
        };

        var existing = IndexOfEntity(objectId);
        if (existing >= 0)
        {
            _entities[existing] = entity;
            _nonTimelineBaseTargetable[existing] = isTargetable;
            return;
        }

        ThrowIfFull(_entityCount, _entities.Length, "实体表");
        _nonTimelineBaseTargetable[_entityCount] = isTargetable;
        _entities[_entityCount++] = entity;
    }

    /// <summary>向模拟世界添加一个可交互宝箱实体。</summary>
    public void AddTreasureChest(ulong objectId, uint dataId, Vector3 positionYalms, string name = "Treasure Coffer")
        => AddInteractable(objectId, dataId, SimObjectKind.Treasure, positionYalms, name);

    /// <summary>向模拟世界添加一个可交互机关/出口/事件物体实体（如绝巴哈拘束器 Neurolink）。</summary>
    public void AddEventObject(
        ulong objectId,
        uint dataId,
        Vector3 positionYalms,
        string name = "Event Object",
        uint eventId = 0,
        ulong? ownerObjectId = null,
        byte? eventState = null,
        int? renderFlags = null)
        => AddInteractable(
            objectId,
            dataId,
            SimObjectKind.EventObj,
            positionYalms,
            name,
            eventId: eventId,
            ownerObjectId: ownerObjectId,
            eventState: eventState,
            renderFlags: renderFlags);

    /// <summary>按 ObjectId 原地更新单个实体条目；找不到时返回 false。</summary>
    public bool TryUpdateEntity(ulong objectId, Func<SimEntity, SimEntity> updater)
    {
        var index = IndexOfEntity(objectId);
        if (index < 0)
            return false;
        _entities[index] = updater(_entities[index]);
        return true;
    }

    private void EmitNpcEntityCastDiffs(ReadOnlySpan<SimEntity> nextEntities)
    {
        for (var index = 0; index < nextEntities.Length; index++)
        {
            var next = nextEntities[index].Snapshot;
            if (next.ObjectId == _player.ObjectId)
                continue;

            var prevIndex = IndexOfEntity(next.ObjectId);
            if (prevIndex >= 0)
            {
                var prev = _entities[prevIndex].Snapshot;
                if (prev is { IsCasting: true, CastActionId: > 0 and var prevAction }
                    && (next.IsCasting != true || next.CastActionId != prevAction))
                {
                    CancelNpcCastInternal(next.ObjectId, emitEvent: false);
                    EmitFrameEvent(
                        next.IsDead == true ? CombatEventKind.CastCancelled : CombatEventKind.CastFinished,
                        next.ObjectId,
                        prevAction,
                        prev.CastTargetObjectId);
                }

                if (next is { IsCasting: true, CastActionId: > 0 and var nextAction }
                    && (prev.IsCasting != true || prev.CastActionId != nextAction))
                {
                    EmitFrameEvent(CombatEventKind.CastStarted, next.ObjectId, nextAction, next.CastTargetObjectId);
                }
            }
            else if (next is { IsCasting: true, CastActionId: > 0 and var newAction })
            {
                EmitFrameEvent(CombatEventKind.CastStarted, next.ObjectId, newAction, next.CastTargetObjectId);
            }
        }

        for (var prevIndex = 0; prevIndex < _entityCount; prevIndex++)
        {
            var prev = _entities[prevIndex].Snapshot;
            if (prev.ObjectId == _player.ObjectId || prev.IsCasting != true || prev.CastActionId is not (> 0 and var prevAction))
                continue;

            var stillPresent = false;
            for (var index = 0; index < nextEntities.Length; index++)
            {
                if (nextEntities[index].Snapshot.ObjectId == prev.ObjectId)
                {
                    stillPresent = true;
                    break;
                }
            }

            if (!stillPresent)
            {
                CancelNpcCastInternal(prev.ObjectId, emitEvent: false);
                EmitFrameEvent(CombatEventKind.CastCancelled, prev.ObjectId, prevAction, prev.CastTargetObjectId);
            }
        }
    }

    public void SetParty(ReadOnlySpan<PartyMemberSnapshot> party)
    {
        _partyCount = CopyInto(party, _party, nameof(party), "队伍表");
        SyncPlayerToParty();
    }

    public void SetStatuses(ReadOnlySpan<StatusSnapshot> statuses)
    {
        var hadPlayerTrueNorth = IndexOfStatus(_statuses, _statusCount, _player.ObjectId, JobActionPositional.TrueNorthStatusId) >= 0;
        EmitStatusSnapshotDiffs(statuses);
        _statusCount = CopyInto(statuses, _statuses, nameof(statuses), "状态表");
        // 铺进来的状态同样要进事件账：给它一个实例号与绝对到期时刻，并排到期边。
        // 剩余时长读不到（null）表示"不知道什么时候到期"，不排到期。
        var now = _clock.ElapsedMs;
        for (var index = 0; index < _statusCount; index++)
        {
            var remaining = _statuses[index].RemainingMs;
            var isPermanent = remaining is { } raw && SimulatedAppliedStatus.IsPermanentDuration(raw);
            if (isPermanent)
                _statuses[index] = _statuses[index] with { RemainingMs = 0L, IsPermanent = true };
            var expiresAtMs = isPermanent ? -1L : (remaining is { } value ? now + value : -1L);
            _statusRuntimes[index] = StatusRuntime.None with
            {
                ExpiresAtMs = expiresAtMs,
                InstanceId = ++_nextStatusInstance,
                ReportsZeroRemainingMs = isPermanent
            };
            if (_statuses[index].TargetObjectId == _player.ObjectId
                && (!hadPlayerTrueNorth || _statuses[index].StatusId != JobActionPositional.TrueNorthStatusId))
            {
                OnPlayerStatusAppliedForPositional(_statuses[index].StatusId);
            }
            ScheduleStatusEvents(index);
        }
    }

    private void EmitStatusSnapshotDiffs(ReadOnlySpan<StatusSnapshot> nextStatuses)
    {
        for (var prevIndex = 0; prevIndex < _statusCount; prevIndex++)
        {
            var prev = _statuses[prevIndex];
            var found = false;
            for (var index = 0; index < nextStatuses.Length; index++)
            {
                if (nextStatuses[index].TargetObjectId == prev.TargetObjectId
                    && nextStatuses[index].StatusId == prev.StatusId)
                {
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                EmitFrameEvent(
                    CombatEventKind.StatusRemoved,
                    prev.SourceObjectId ?? 0UL,
                    prev.StatusId,
                    prev.TargetObjectId,
                    prev.Stacks is > 0 ? prev.Stacks.Value : 1u);
            }
        }

        for (var index = 0; index < nextStatuses.Length; index++)
        {
            var next = nextStatuses[index];
            var prevIndex = IndexOfStatus(_statuses, _statusCount, next.TargetObjectId, next.StatusId);
            uint nextStacks = next.Stacks is > 0 ? next.Stacks.Value : 1u;
            uint prevStacks = prevIndex >= 0 ? (_statuses[prevIndex].Stacks is > 0 ? _statuses[prevIndex].Stacks!.Value : 1u) : 0u;
            if (prevIndex < 0 || nextStacks != prevStacks)
            {
                EmitFrameEvent(
                    CombatEventKind.StatusApplied,
                    next.SourceObjectId ?? 0UL,
                    next.StatusId,
                    next.TargetObjectId,
                    nextStacks);
            }
        }
    }

    // ── 运气脚本（setup 阶段）────────────────────────────────────────
    // 声明触发概率事件的确定性脚本，不记录已发生次数。

    /// <summary>
    /// 随机种子：未接管脚本的概率判定由此确定性采样。归世界持有以保证量谱模型替换或死亡时不重置世界线，且不对策略层公开。
    /// </summary>
    public ulong ProcSeed { get; private set; } = SimulatedProcSampler.DefaultSeed;

    /// <summary>
    /// 换一条世界线（setup 阶段）。同一个 seed 永远重放出同一条运气，换 seed 就是另一条——
    /// 这是"改世界未来 seed 不改当前首动作"那条门的操作面。
    /// </summary>
    public void DeclareProcSeed(ulong seed) => ProcSeed = seed;

    /// <summary>
    /// 声明这一场的运气脚本（鹰眼 / 诗心）。只在 setup 阶段声明；`null` = 不声明。
    ///
    /// 兼容性保证：没声明（或声明的脚本在某个接缝上是空的）时，那个接缝走内置的
    /// 概率采样（`SimulatedProcSampler`，seed 取自 <see cref="ProcSeed"/>），
    /// 而不是 4/5 的确定性节拍。
    /// 两个接缝各自独立：只脚本化诗心不会关掉鹰眼的采样。
    /// 声明之后世界不再自己决定这些 proc——脚本是唯一来源，不会与概率采样双触发。
    /// </summary>
    public void DeclareProcScript(SimulatedProcScript? script) => _procScript = script;

    /// <summary>这一场声明的运气脚本；null = 没声明（两个接缝都按内置采样）。报告与训练器读它。</summary>
    public SimulatedProcScript? ProcScript => _procScript;

    // ── 量谱累积规则声明（setup 阶段）──────────────────────────────────
    //
    // "歌生效时每打一个武器技能攒灵魂之声/诗心"是规则不是技能属性，所以它在技能表之外单独声明。
    // 与 `DeclareRange` 同一时机、同一条理由：只在 setup 阶段声明，运行中改声明是可复现性的敌人。

    /// <summary>声明一条量谱累积规则（条件 + 触发类别 + 效果）。逐条追加，容量满了当场抛。</summary>
    public void DeclareGaugeRules(params SimulatedGaugeRule[] rules)
    {
        foreach (var rule in rules)
        {
            ThrowIfFull(_gaugeRuleCount, _gaugeRules.Length, "量谱累积规则");
            _gaugeRules[_gaugeRuleCount++] = rule;
        }
    }

    /// <summary>声明伤害修正（增伤/易伤）。只有 DoT 快照与直伤记账读它；容量满了当场抛。</summary>
    public void DeclareDamageModifiers(params SimulatedDamageModifier[] modifiers)
    {
        foreach (var modifier in modifiers)
        {
            ThrowIfFull(_damageModifierCount, _damageModifiers.Length, "伤害修正");
            _damageModifiers[_damageModifierCount++] = modifier;
        }
    }

    /// <summary>声明发动率增益（战歌的暴击/直击率、战斗之声的直击率）。只在伤害判定里生效。</summary>
    public void DeclareRateModifiers(params SimulatedRateModifier[] modifiers)
    {
        foreach (var modifier in modifiers)
        {
            ThrowIfFull(_rateModifierCount, _rateModifiers.Length, "发动率增益");
            _rateModifiers[_rateModifierCount++] = modifier;
        }
    }

    /// <summary>
    /// 设置面板属性（暴击/直击/信念），并据此折算基准发动率与倍率。这是主入口；模拟器从命令行
    /// 收真机读数，测试也可以直接用它（例如暴击 3200 → 25% 发动率 / 1.6 倍率）。
    /// </summary>
    public void SetCombatStats(SimulatedCombatStats stats)
    {
        _combatStats = stats;
        _hitRates = stats.ToHitRates();
        _determinationMultiplier = stats.DeterminationMultiplier;
        _guaranteedDirectHitDeterminationBonus = stats.GuaranteedDirectHitDeterminationBonus;
    }

    /// <summary>
    /// 直接指定基准发动率/倍率（测试与特殊场景用）。它绕过面板公式，用于"就要 50% 暴击"这类
    /// 断言；生产路径（场景/命令行）走 <see cref="SetCombatStats"/>。信念倍率在这里固定为 1。
    /// </summary>
    public void SetHitRates(SimulatedHitRates rates)
    {
        _hitRates = rates;
        _determinationMultiplier = 1.0;
        _guaranteedDirectHitDeterminationBonus = 0;
    }

    /// <summary>当前面板属性（驱动器与面板读它）。</summary>
    public SimulatedCombatStats CombatStats => _combatStats;

    /// <summary>声明分段威力表（Apex 按灵魂之声、Pitch Perfect 按诗心等）。容量满了当场抛。</summary>
    public void DeclarePotencyScalings(params SimulatedPotencyScaling[] scalings)
    {
        foreach (var scaling in scalings)
        {
            ThrowIfFull(_potencyScalingCount, _potencyScalings.Length, "分段威力");
            _potencyScalings[_potencyScalingCount++] = scaling;
        }
    }

    /// <summary>声明线性分段威力表（绝峰箭按灵魂之声每点 +7）。容量满了当场抛。</summary>
    public void DeclareLinearPotencyScalings(params SimulatedLinearPotencyScaling[] scalings)
    {
        foreach (var scaling in scalings)
        {
            ThrowIfFull(_linearPotencyScalingCount, _linearPotencyScalings.Length, "线性分段威力");
            _linearPotencyScalings[_linearPotencyScalingCount++] = scaling;
        }
    }

    /// <summary>声明分段段数表（纷乱箭让下一发单体武器技能打 3 段）。容量满了当场抛。</summary>
    public void DeclareHitScalings(params SimulatedHitScaling[] scalings)
    {
        foreach (var scaling in scalings)
        {
            ThrowIfFull(_hitScalingCount, _hitScalings.Length, "分段段数");
            _hitScalings[_hitScalingCount++] = scaling;
        }
    }

    /// <summary>声明 GCD 基准时长：GCD 复唱组还没有过条目时，`GetGCDDurationMs` 报它。</summary>
    public void SetGcdDurationMs(long durationMs)
    {
        _gcdDurationMs = Math.Max(1, durationMs);
        _gcdDurationOverrideMs = _gcdDurationMs;
    }

    /// <summary>
    /// 按满级技能速度改写 GCD 复唱的基准（见 `SimulatedActionTiming.GcdMsForSkillSpeed`），
    /// 同时改写 DoT 的速度强度（`SimulatedCombatStats.DotSpeedMultiplier`：1162 → 1.034）。
    /// 必须在 `Declare` 之前调用：已经进表的规格不会回头改；null = 恢复 2500ms 基准与 1.0 的 DoT 强度。
    /// 只作用于仍使用 `GcdRecastMs` 的 GCD，显式声明了别的复唱值的动作保持原样。
    /// </summary>
    public void SetSkillSpeed(uint? skillSpeed)
    {
        _skillSpeed = skillSpeed;
        RefreshSpeedDerivedScalars();
    }

    /// <summary>覆盖离线模拟中默认动画锁（仅作用于使用 <see cref="SimulatedActionTiming.DefaultAnimationLockMs"/> 的常规动作，不影响药水/长后摇技能；传 null 恢复默认 600ms）。</summary>
    public void SetDefaultAnimationLockMs(float? animationLockMs)
    {
        if (animationLockMs is { } ms && (!float.IsFinite(ms) || ms < 0f))
            throw new ArgumentOutOfRangeException(nameof(animationLockMs), "动画锁不能为负数或非有限数");
        _defaultAnimationLockOverrideMs = animationLockMs;
    }

    /// <summary>按满级咏唱速度改写读条时长、基准 GCD 与法系/治疗 DoT 速度倍率；null = 恢复无修正。</summary>
    public void SetSpellSpeed(uint? spellSpeed)
    {
        _spellSpeed = spellSpeed;
        RefreshSpeedDerivedScalars();
    }

    private void RefreshSpeedDerivedScalars()
    {
        var primarySpeed = UsesSpellSpeedAsPrimary(_player.Job)
            ? (_spellSpeed ?? _skillSpeed)
            : (_skillSpeed ?? _spellSpeed);
        if (_gcdDurationOverrideMs is not { } overrideMs)
        {
            _gcdDurationMs = primarySpeed is { } speed
                ? (long)SimulatedActionTiming.SpeedScaledMs(_timing.GcdRecastMs, speed)
                : (long)_timing.GcdRecastMs;
        }
        else
        {
            _gcdDurationMs = overrideMs;
        }

        _dotSpeedMultiplier = primarySpeed is { } dotSpeed
            ? SimulatedCombatStats.DotSpeedMultiplier(dotSpeed)
            : 1.0;
    }

    private static bool UsesSpellSpeedAsPrimary(JobId job) =>
        job is JobId.Conjurer or JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage
            or JobId.Thaumaturge or JobId.BlackMage or JobId.Arcanist or JobId.Summoner
            or JobId.RedMage or JobId.Pictomancer or JobId.BlueMage;

    /// <summary>当前是否启用自然回蓝跳。</summary>
    public bool PassiveMpRegenEnabled => _passiveMpRegenEnabled;

    /// <summary>启用或关闭自然回蓝跳（战斗中 200 MP / 3s，脱战 600 MP / 3s），默认启用。</summary>
    public void SetPassiveMpRegen(bool enabled) => _passiveMpRegenEnabled = enabled;

    /// <summary>声明"宿主按用户配置解析出的爆发药物品 id"；0 = 用户没配（于是药水条目报不可用）。</summary>
    public void SetPotionItemId(uint itemId) => _potionItemId = itemId;

    // ── 铺中间态（setup 阶段）────────────────────────────────────────
    //
    // 没有这一面，场景只能从"开场那一秒"推演，于是所有以"爆发刚打完 / 打了一会儿之后"为前提的规则
    // 在模拟环境里根本摆不出来。铺的是既有的那份状态（动作走复唱组那张表、道具走 `_itemRecasts`），
    // 没有第二套"在冷却中"的表示——`Advance` 推的就是它，读就绪读的也是它。

    /// <summary>
    /// setup：将已声明动作置为复唱中（已过去 <paramref name="elapsedMs"/> 毫秒，钳位在 <c>[0, TotalMs]</c>）。
    /// 仅布置复唱状态而不改动提交计数、序号或动作事件；未声明或道具/药水 ID 均抛异常。
    /// </summary>
    public void PutOnRecast(uint actionId, long elapsedMs)
    {
        if (!TryFindSpec(actionId, out var spec))
            throw new InvalidOperationException($"动作 {actionId} 不在技能表里，铺不了复唱");
        // 动作读 `_recasts`，道具读 `_itemRecasts`，类别混用会导致帧条目与查询结果不一致。
        if (spec.Kind is SimulatedActionKind.Item or SimulatedActionKind.Potion)
            throw new InvalidOperationException($"道具/药水 {actionId} 不是动作，铺复唱要走 PutItemOnRecast");

        var index = EnsureRecastSlot(RecastGroupOf(spec), PerChargeOf(spec), spec.Charges);
        var state = _recasts[index];
        _recasts[index] = state with { ElapsedMs = Math.Clamp(elapsedMs, 0, state.TotalMs) };
        ScheduleRecastEvents(state.Group);
    }

    /// <summary>
    /// setup：将已声明道具置为复唱中（已过去 <paramref name="elapsedMs"/> 毫秒）；满冷却或超长时移除条目表示就绪。
    /// </summary>
    public void PutItemOnRecast(uint itemId, long elapsedMs)
    {
        if (!TryFindSpec(itemId, out var spec))
            throw new InvalidOperationException($"道具 {itemId} 不在技能表里，铺不了复唱");
        if (spec.Kind is not (SimulatedActionKind.Item or SimulatedActionKind.Potion))
            throw new InvalidOperationException($"动作 {itemId} 不是道具/药水，铺复唱要走 PutOnRecast");

        var total = PerChargeOf(spec);
        var elapsed = Math.Clamp(elapsedMs, 0, total);
        var index = FindItemRecast(itemId);

        // 就绪即不留记录，与 `AdvanceItemRecasts` 一致。
        if (elapsed >= total)
        {
            if (index >= 0)
                _itemRecastCount = RemoveAtAndCompact(_itemRecasts, _itemRecastCount, index);
            return;
        }

        if (index >= 0)
        {
            _itemRecasts[index] = new ItemRecastState(itemId, total, elapsed);
            return;
        }

        ThrowIfFull(_itemRecastCount, ItemRecastCapacity, "道具复唱表");
        _itemRecasts[_itemRecastCount++] = new ItemRecastState(itemId, total, elapsed);
    }

    // ── 血量（按声明变化，世界不做伤害公式）──────────────────────────

    /// <summary>按场景声明的量扣血。返回 false = 这个实体没找到，或者它没声明血量——
    /// 世界不替它编一个（"按声明变化"里的"声明"就是这个意思）。血量归零的实体在帧上变成
    /// 已死亡且不可选中，队伍分区同步。</summary>
    public bool ApplyDamage(ulong objectId, uint amount) => ChangeHp(objectId, -(long)amount);

    /// <summary>按场景声明的量回血。返回 false 的语义同 <see cref="ApplyDamage"/>。</summary>
    public bool ApplyHeal(ulong objectId, uint amount) => ChangeHp(objectId, amount);

    private bool ChangeHp(ulong objectId, long delta)
    {
        var applied = false;

        // 本地玩家、实体表、队伍表里都可能有这个 id（模拟器里玩家既是玩家记录、又是 0 号实体与 1 号队员），
        // 所以三处一起更新——只更新一处就会立刻出现"玩家掉了血、队伍分区还是满的"这种同一件事两个答案。
        if (objectId == _player.ObjectId)
        {
            var wasDead = _player.IsDead;
            var hp = ClampHp(_player.CurrentHp + delta, _player.MaxHp);
            _player = _player with { CurrentHp = hp, IsDead = hp == 0 };
            if (hp == 0 && !wasDead)
            {
                _comboActionId = 0;
                _comboExpiresAtMs = 0;
                CancelQueuedAction();
                CancelActiveCast(refundRecast: true);
                ClearPlayerStatuses();
                ResetGaugeToStart();
            }
            SyncPlayerToParty();
            applied = true;
        }

        for (var index = 0; index < _entityCount; index++)
        {
            if (_entities[index].Snapshot.ObjectId != objectId)
                continue;
            var snapshot = _entities[index].Snapshot;
            // 没声明血量的实体不吃伤害——"按声明变化"里的声明就是这个意思，世界不替它编一个。
            if (snapshot.CurrentHp is not { } currentHp || snapshot.MaxHp is not { } maxHp)
                continue;
            var hp = ClampHp(currentHp + delta, maxHp);
            _entities[index] = _entities[index] with
            {
                Snapshot = snapshot with
                {
                    CurrentHp = hp,
                    // 敌对血量归零 → 已死亡且不可选中；友方/队友倒地仍可选中以便复活。
                    // 全局不可选中窗仍然压在上面：敌对不能把"窗开着"改成"能选中"。
                    IsDead = hp == 0,
                    IsTargetable = snapshot.Category == CombatEntityCategory.Hostile
                        ? hp > 0 && (_window & FightWindow.Untargetable) == 0
                        : snapshot.IsTargetable ?? true
                }
            };
            if (hp == 0)
            {
                if (objectId != _player.ObjectId)
                {
                    CancelNpcCastInternal(objectId, emitEvent: true);
                    RemoveStatusesForTarget(objectId);
                }
                MarkTimelineTargetDead(objectId);
            }
            applied = true;
        }

        for (var index = 0; index < _partyCount; index++)
        {
            if (_party[index].ObjectId != objectId)
                continue;
            if (objectId == _player.ObjectId)
            {
                _party[index] = OverlayPlayerOntoPartyMember(_party[index]);
                applied = true;
                continue;
            }
            var member = _party[index];
            if (member.CurrentHp is not { } currentHp || member.MaxHp is not { } maxHp)
                continue;
            var hp = ClampHp(currentHp + delta, maxHp);
            _party[index] = member with { CurrentHp = hp, IsDead = hp == 0, IsTargetable = true };
            if (hp == 0)
                RemoveStatusesForTarget(objectId);
            applied = true;
        }

        return applied;
    }

    private void SyncPlayerToParty()
    {
        for (var index = 0; index < _partyCount; index++)
        {
            if (_party[index].ObjectId == _player.ObjectId)
                _party[index] = OverlayPlayerOntoPartyMember(_party[index]);
        }
    }

    // 无符号血量加减的公共钳位：先按有符号算，再夹回 [0, MaxHp]。
    private static uint ClampHp(long hp, uint maxHp) =>
        hp <= 0 ? 0u : hp >= maxHp ? maxHp : (uint)hp;
}
