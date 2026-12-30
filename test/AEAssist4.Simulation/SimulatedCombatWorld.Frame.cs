using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Simulation;

// 按帧回填：`SimulatedCombatWorld` 的这一部分。
public sealed partial class SimulatedCombatWorld
{
    // ── ICombatFrameSnapshotSource ──────────────────────────────────

    public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, _territoryId, _runtimeSessionId);

    // SourceLoss：玩家快照缺失 → 发布器整帧跳过（回调不执行），即"来源整体不可用"的模拟。
    public PlayerSnapshot? ReadPlayer() => _sourceLost ? null : _player.ToSnapshot() with
    {
        // 这几个事实的出处不在玩家记录里：在战斗中属于遭遇，当前目标属于目标快照，读条属于动作机制。
        // 只有一处存它们，帧里的玩家快照是从那一处派生出来的，不是另记一份——读条尤其明显：
        // 帧里的 CastRemainingMs 与 `IMemApiAction.CurrentCastingActionId` 读的是同一个字段。
        InCombat = _encounter.InCombat,
        CurrentTargetObjectId = _currentTarget.ObjectId,
        IsCasting = CastingActionId != 0,
        CastActionId = CastingActionId == 0 ? null : CastingActionId,
        CastRemainingMs = CastRemainingMs,
        Combo = ReadCombo()
    };

    public ComboSnapshot? ReadCombo() => _sourceLost ? null
        : _comboExpiresAtMs > _clock.ElapsedMs && !_player.IsDead
            ? new ComboSnapshot(_comboActionId, _comboExpiresAtMs - _clock.ElapsedMs)
            : default(ComboSnapshot);

    public bool TryReadCurrentTarget(out CurrentTargetSnapshot target)
    {
        target = _currentTarget;
        return !_sourceLost;
    }

    public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
    {
        if (_sourceLost || _entityCount > destination.Length)
        {
            count = 0;
            return false;
        }
        for (var index = 0; index < _entityCount; index++)
        {
            var entity = _entities[index];
            var snapshot = WithEntityObjectKind(entity);
            // 本地玩家在实体表中同步使用 `DataId = (uint)_player.Job` 与队伍分类，保证与 `WorldObjectReader` 及实时校验同源。
            destination[index] = snapshot.ObjectId == _player.ObjectId
                ? snapshot with
                {
                    DataId = (uint)_player.Job,
                    Category = IsPartyMember(snapshot.ObjectId) ? CombatEntityCategory.PartyMember : CombatEntityCategory.Friendly,
                    ObjectKind = snapshot.ObjectKind ?? EntityObjectKind.Player
                }
                : WithOmnidirectional(snapshot);
        }
        count = _entityCount;
        return true;
    }

    public bool TryReadEntityName(ulong objectId, out string? name)
    {
        if (!_sourceLost && objectId != 0)
        {
            for (var index = 0; index < _entityCount; index++)
            {
                if (_entities[index].Snapshot.ObjectId == objectId
                    && !string.IsNullOrWhiteSpace(_entities[index].Name))
                {
                    name = _entities[index].Name;
                    return true;
                }
            }
        }

        name = null;
        return false;
    }

    public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count)
    {
        var required = _partyCount > 0 ? _partyCount : 1;
        if (_sourceLost || required > destination.Length)
        {
            count = 0;
            return false;
        }

        if (_partyCount == 0)
        {
            destination[0] = OverlayPlayerOntoPartyMember(new PartyMemberSnapshot(
                1,
                _player.ObjectId,
                _player.Job,
                _player.Level,
                _player.CurrentHp,
                _player.MaxHp,
                _player.CurrentMp,
                _player.MaxMp,
                _player.IsDead));
            count = 1;
            return true;
        }

        for (var index = 0; index < _partyCount; index++)
        {
            var member = _party[index];
            destination[index] = member.ObjectId == _player.ObjectId
                ? OverlayPlayerOntoPartyMember(member)
                : member;
        }
        count = _partyCount;
        return true;
    }

    private PartyMemberSnapshot OverlayPlayerOntoPartyMember(in PartyMemberSnapshot member) =>
        new(
            member.Slot,
            _player.ObjectId,
            _player.Job,
            _player.Level,
            _player.CurrentHp,
            _player.MaxHp,
            _player.CurrentMp,
            _player.MaxMp,
            _player.IsDead)
        {
            Role = _player.Role ?? member.Role,
            ResolvedPartyPosition = member.ResolvedPartyPosition,
            PositionYalms = _player.PositionYalms,
            FacingRadians = _player.FacingRadians,
            HitboxRadiusYalms = _player.HitboxRadiusYalms,
            IsCasting = CastingActionId != 0,
            CastActionId = CastingActionId == 0 ? null : CastingActionId,
            CastRemainingMs = CastRemainingMs,
            IsTargetable = !_player.IsDead,
            ShieldPercent = member.ShieldPercent,
            IsNpcBuddy = member.IsNpcBuddy
        };

    public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
    {
        if (_sourceLost || _statusCount > destination.Length)
        {
            count = 0;
            return false;
        }
        _statuses.AsSpan(0, _statusCount).CopyTo(destination);
        count = _statusCount;
        return true;
    }

    /// <summary>诊断：按目标 + 状态 id 读剩余毫秒；不改任何状态/顺序。</summary>
    public bool TryGetStatus(uint statusId, ulong targetObjectId, out long remainingMs)
    {
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statuses[index].TargetObjectId == targetObjectId && _statuses[index].StatusId == statusId)
            {
                remainingMs = _statuses[index].RemainingMs ?? 0;
                return true;
            }
        }

        remainingMs = 0;
        return false;
    }

    /// <summary>快照只读：按目标 + 状态 id 读 DoT 施加/刷新那一刻锁定的快照倍率；不在场返回 false，不改任何状态。</summary>
    public bool TryGetStatusSnapshotMultiplier(uint statusId, ulong targetObjectId, out double multiplier)
    {
        for (var index = 0; index < _statusCount; index++)
        {
            if (_statuses[index].TargetObjectId == targetObjectId && _statuses[index].StatusId == statusId)
            {
                multiplier = _statusRuntimes[index].SnapshotMultiplier;
                return true;
            }
        }

        multiplier = 0;
        return false;
    }

    /// <summary>快照只读：此刻若施加 DoT 会拍下的玩家增伤倍率（与 DamageMultiplierFor 同一入口）；不改任何状态。</summary>
    public float CurrentDamageMultiplierFor(ulong targetObjectId) => DamageMultiplierFor(targetObjectId);

    public bool TryReadGauge(out JobGaugePayload gauge)
    {
        gauge = CurrentGauge;
        return !_sourceLost;
    }

    public bool TryReadEncounter(out EncounterSnapshot encounter)
    {
        // 没有时间轴的跑道继续保持 setup 时的静态 `CombatElapsedMs`（`--ai-run` / `--combat-run`
        // 的零回退依赖它）；一旦装上了时间轴，战斗时长必须逐帧推进，否则窗口/目标 despawn 永远停在
        // setup 那一刻。生产宿主不经过这里，它自己给真实战斗时长。
        var timeline = _schedule.Timeline;
        var hasTimeline = timeline.LengthMs > 0
                          || timeline.Segments.Count > 0
                          || timeline.Targets.Count > 0
                          || timeline.DotBlacklist.Count > 0
                          || timeline.BurstWindows.Count > 0;
        // 时间轴的 t=0 是战斗开始；有 schedule 时从 0 起算，不能把 setup 的“已经打了 10 秒”
        // 再叠上去，否则窗口会整体提前 10 秒。
        encounter = hasTimeline && IsInCombat
            ? _encounter with { CombatElapsedMs = CombatElapsedMs }
            : _encounter;
        return !_sourceLost;
    }

    public bool TryReadUserTargetObservation(out UserTargetObservation observation)
    {
        observation = _observation with { ObservedAtMs = _clock.ElapsedMs };
        return !_sourceLost && _hasObservation;
    }

    // 动作状态分区：每个条目的每个字段都来自声明表 + 复唱组那份状态，一个字也不编。
    // 未声明的动作整条报"读不到"（`Availability.Unavailable`），于是三处口径自然一致：
    // 作者的 `ActionBlockedBy` 报 NotDeclared、`ActionReady` 为 false、宿主 `Freeze` 拿不到 ResolvedId。
    public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
    {
        if (_sourceLost || entries.Length > destination.Length)
        {
            count = 0;
            return false;
        }

        count = entries.Length;
        for (var index = 0; index < count; index++)
        {
            var entry = entries[index];
            // 条目种类用的是 catalog 声明的那个字节（与真实适配器同一个判据）：2/3 = 物品/药水，4 = 虚拟动作。
            var kind = (AEAssist4.CombatRoutine.Contracts.ActionKind)entry.Kind;
            destination[index] = kind is AEAssist4.CombatRoutine.Contracts.ActionKind.Item or AEAssist4.CombatRoutine.Contracts.ActionKind.Potion
                ? ReadItemEntry(entry)
                : kind == AEAssist4.CombatRoutine.Contracts.ActionKind.Virtual
                    ? UnavailableEntry(entry)
                    : ReadActionEntry(entry);
        }
        return true;
    }

    private ActionStateSnapshot ReadActionEntry(in ActionSamplerEntry entry)
    {
        // 规范 id 先沿替换链解析到底（真机上 GetAdjustedActionId 也在这一步），再按解析后的 id 查规格。
        var resolved = ResolveActionId(entry.CanonicalId);
        if (!TryFindSpecResolved(resolved, out var spec))
            return UnavailableEntry(entry);

        var recast = RecastOf(spec);
        var readyInMs = RecastReadyInMs(spec, recast.ReadyInMs);
        var unlocked = IsLevelEnoughFor(spec);
        // 表里有这条规格 → Availability.Available；等级不够只让 `IsUnlocked` 落 false，不改 Availability。
        // 分辨"未声明"与"等级不够"正是靠 Availability 与这一位一起看（前者是 Unavailable、这一位为 null，
        // 后者是 Available + IsUnlocked false），`ActionBlockedBy` 据此分别报 NotDeclared 与 Locked。
        // 等级判定走 `IsLevelEnoughFor(spec)`：spec 就是上面按 `resolved` 查出来的那一条，不再解析一次 id。
        var usable = unlocked && (IsReady(resolved)
            || (entry.Kind == (byte)AEAssist4.CombatRoutine.Contracts.ActionKind.Gcd
                && entry.TargetCompatibility != (byte)ActionTargetCompatibility.Ground
                && CanQueueGcd(resolved, readyInMs)));
        return new ActionStateSnapshot(entry.Key, Availability.Available, entry.CanonicalId, resolved,
            IsUnlocked: unlocked,
            IsUsable: usable,
            // 总时长是单次复唱（多充能技能报的是单层时长），剩余是"还要多久才能按"，
            // 下一层是"再攒一层要多久"——三个事实各答各的，别互相顶替。
            CooldownDurationMs: recast.PerChargeMs,
            CooldownRemainingMs: readyInMs,
            CurrentCharges: recast.Charges,
            MaximumCharges: spec.Charges,
            NextChargeRemainingMs: recast.NextChargeInMs,
            CastTimeMs: EffectiveCastMs(spec),
            AnimationLockMs: (long)Math.Max(0f, _animationLockMs),
            RecastGroup: spec.RecastGroup,
            RangeYalms: spec.RangeYalms,
            TargetCompatibility: (ActionTargetCompatibility)entry.TargetCompatibility,
            IsOffCooldown: readyInMs <= 0,
            IsResourceSufficient: _player.CurrentMp >= ResourceCostOf(spec))
        {
            NativeAcceptedTargetObjectId = entry.TargetCompatibility == (byte)ActionTargetCompatibility.Hostile
                && unlocked && CurrentTargetObjectId is { } targetId
                && TryGetEntity(targetId, out var entity)
                && entity.Snapshot is { Category: CombatEntityCategory.Friendly, IsTargetable: true, IsDead: false }
                && TryReadActionUsableOnTarget(targetId, resolved, out var accepted) && accepted
                ? targetId : null
        };
    }

    // 物品/药水条目：动作表里没有它们，它们只有"背包持有 + 道具复唱"两个事实（与真实适配器同一形状）。
    // 药水条目声明的 CanonicalId 是 0，含义是"物品 id 由宿主按插件配置解析"——模拟环境里没有这份
    // 配置，所以由 `SetPotionItemId` 顶替；解析不出就报 null，作者侧 ActionReady 自然为 false，
    // 失败结果是"不吃药"而不是"吃错药"。
    private ActionStateSnapshot ReadItemEntry(in ActionSamplerEntry entry)
    {
        var itemId = entry.CanonicalId == 0 ? _potionItemId : entry.CanonicalId;
        if (itemId == 0 || !TryFindSpec(itemId, out var spec)
            || spec.Kind is not (SimulatedActionKind.Item or SimulatedActionKind.Potion))
            return UnavailableEntry(entry);

        var read = ReadItemState(itemId);
        return new ActionStateSnapshot(entry.Key, Availability.Available, entry.CanonicalId, itemId,
            IsUnlocked: read.Owned,
            IsUsable: read.Owned && read.RecastRemainingMs <= 0,
            CooldownDurationMs: (long)Math.Max(0, read.RecastTotalMs),
            CooldownRemainingMs: (long)read.RecastRemainingMs,
            CurrentCharges: null,
            MaximumCharges: null,
            NextChargeRemainingMs: null,
            CastTimeMs: null,
            // 动画锁直接使用 `_animationLockMs`（与生产 `MemApiCombatFrameSnapshotSource` 对道具恒报 null 不同，模拟世界据实上报）。
            AnimationLockMs: (long)Math.Max(0f, _animationLockMs),
            RecastGroup: null,
            RangeYalms: null,
            TargetCompatibility: (ActionTargetCompatibility)entry.TargetCompatibility);
    }

    // "读不到"这一档的形状与真实适配器给虚拟动作的那一条完全一致：键与规范 id 保留，其余事实全空。
    private static ActionStateSnapshot UnavailableEntry(in ActionSamplerEntry entry) =>
        new(entry.Key, Availability.Unavailable, entry.CanonicalId, null, null, null, null, null, null,
            null, null, null, null, null, null, (ActionTargetCompatibility)entry.TargetCompatibility);

    internal void EmitFrameEvent(
        CombatEventKind kind,
        ulong actorObjectId,
        uint actionId,
        ulong? targetObjectId = null,
        uint auxiliaryValue = 0,
        Vector3? effectPositionYalms = null,
        bool targetsLocalPlayer = false)
    {
        if (_pendingFrameEventCount >= _pendingFrameEvents.Length)
        {
            if (_pendingFrameEvents.Length >= EventCapacity)
            {
                _frameEventOverflowed = true;
                return;
            }
            Array.Resize(ref _pendingFrameEvents, Math.Min(_pendingFrameEvents.Length * 2, EventCapacity));
        }

        _pendingFrameEvents[_pendingFrameEventCount++] = new CombatEvent(
            kind,
            actorObjectId,
            actionId,
            FrameEventTimestampOverrideMs ?? _clock.ElapsedMs,
            WorldCombatEventOrdinal,
            ++_worldCombatEventSequence,
            targetObjectId,
            ErrorCode.None,
            auxiliaryValue)
        {
            EffectPositionYalms = effectPositionYalms,
            TargetsLocalPlayer = targetsLocalPlayer
        };
    }

    /// <summary>
    /// 离线回放用：非空时把本刻产生的帧事件观测时间钉在回放事件时刻；正常模拟保持 null，使用世界时钟。
    /// </summary>
    internal long? FrameEventTimestampOverrideMs { get; set; }

    /// <summary>
    /// 挂载外部战斗事件采集器（如离线回放采集器），使待发布事件随 <see cref="CopyEvents"/> 合入帧事件流，
    /// 并在 <see cref="OnPublished"/> 时同步推进采集器已发布游标。
    /// </summary>
    public void AttachCombatEventCapture(IMemApiCombatEventCapture? capture)
    {
        _eventCapture = capture;
        _eventCaptureStarted = false;
        _copiedCaptureCount = 0;
    }

    /// <summary>设置模拟世界当前场地标点快照（随帧填充至 <see cref="CombatFrame.FieldWaymarks"/>）。</summary>
    public void SetFieldWaymarks(FieldWaymarkSnapshot waymarks) => _fieldWaymarks = waymarks;

    /// <summary>读取模拟世界当前场地标点快照；来源丢失时返回空快照。</summary>
    public FieldWaymarkSnapshot ReadFieldWaymarks() => _sourceLost ? default : _fieldWaymarks;

    // 与真实适配器同一套形状：动作序号推进 = 这个窗口用掉了一个动作，同时附带 NPC 读条/效果/状态变化事件与外部事件采集器事件。
    // SourceLoss 场景整帧来源不可用，事件批也照实报 Unavailable，不填乐观默认值。
    public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss)
    {
        _copiedPendingActionCount = 0;
        _copiedFrameEventCount = 0;
        _copiedCaptureCount = 0;

        if (_sourceLost)
        {
            loss = new(EventLossKind.Unavailable, "simulated source loss");
            return 0;
        }

        var read = ReadActionSequence();
        if (read.Advanced && read.ActionId != 0)
        {
            if (_pendingActionCount >= _pendingActions.Length)
            {
                if (_pendingActions.Length >= EventCapacity)
                {
                    _frameEventOverflowed = true;
                }
                else
                {
                    Array.Resize(ref _pendingActions, Math.Min(_pendingActions.Length * 2, EventCapacity));
                }
            }

            if (_pendingActionCount < _pendingActions.Length)
            {
                _pendingActions[_pendingActionCount++] = new CombatEvent(
                    CombatEventKind.RequestAccepted,
                    _player.ObjectId,
                    read.ActionId,
                    endInclusiveMs,
                    ActionSequenceEventOrdinal,
                    read.Sequence);
            }
        }

        var written = 0;
        var truncated = _frameEventOverflowed;
        var captureOverflowed = false;
        for (var index = 0; index < _pendingActionCount; index++)
        {
            if (written < destination.Length)
            {
                destination[written++] = _pendingActions[index];
                _copiedPendingActionCount++;
            }
            else
            {
                truncated = true;
                break;
            }
        }

        for (var index = 0; index < _pendingFrameEventCount; index++)
        {
            if (written < destination.Length)
            {
                destination[written++] = _pendingFrameEvents[index];
                _copiedFrameEventCount++;
            }
            else
            {
                truncated = true;
                break;
            }
        }

        if (_eventCapture is not null)
        {
            if (!_eventCaptureStarted)
            {
                _eventCaptureStarted = true;
                _eventCapture.Start();
            }

            var requiredScratch = Math.Max(PendingFrameEventCapacity, destination.Length);
            if (_captureScratch is null || _captureScratch.Length < requiredScratch)
                _captureScratch = new CombatEvent[requiredScratch];

            var captureCount = _eventCapture.CopyPendingEvents(_captureScratch, out captureOverflowed);
            if (captureCount < 0)
                captureCount = 0;
            else if (captureCount > _captureScratch.Length)
                captureCount = _captureScratch.Length;

            for (var index = 0; index < captureCount; index++)
            {
                if (written < destination.Length)
                {
                    destination[written++] = _captureScratch[index];
                    _copiedCaptureCount++;
                }
                else
                {
                    truncated = true;
                    break;
                }
            }
        }

        if (captureOverflowed)
            loss = new(EventLossKind.Partial, "RingBufferOverflow");
        else if (truncated)
            loss = new(EventLossKind.Partial, "event buffer capacity exceeded");
        else
            loss = new(EventLossKind.Complete, null);
        return written;
    }

    // 与真实适配器同形状：帧确实发布出去才清待投递事件，跳帧时下帧重发。
    // CopyEvents 在"本帧要不要跳帧"之前就会被调用，这里若在读取时就消费掉事件，一次来源抖动就永久丢一次确认。
    // 注意 callback.Invoke(in frame) 可能在 OnPublished() 之前追加新事件到缓冲，因此只消费本帧已复制的前缀。
    public void OnPublished()
    {
        if (_copiedPendingActionCount > 0)
        {
            var consumed = Math.Min(_copiedPendingActionCount, _pendingActionCount);
            var remaining = _pendingActionCount - consumed;
            if (remaining > 0)
                Array.Copy(_pendingActions, consumed, _pendingActions, 0, remaining);
            _pendingActionCount = remaining;
            _copiedPendingActionCount = 0;
        }

        if (_copiedFrameEventCount > 0)
        {
            var consumed = Math.Min(_copiedFrameEventCount, _pendingFrameEventCount);
            var remaining = _pendingFrameEventCount - consumed;
            if (remaining > 0)
                Array.Copy(_pendingFrameEvents, consumed, _pendingFrameEvents, 0, remaining);
            _pendingFrameEventCount = remaining;
            _copiedFrameEventCount = 0;
        }

        if (_copiedCaptureCount > 0)
        {
            _eventCapture?.AdvancePublished(_copiedCaptureCount);
            _copiedCaptureCount = 0;
        }

        if (_pendingActionCount == 0 && _pendingFrameEventCount == 0)
            _frameEventOverflowed = false;
    }
}
