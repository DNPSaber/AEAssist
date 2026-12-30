using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// 战斗帧快照源：从 MemApi 等底层读取分区的原始数据；全部签名使用 Contracts 帧值。
public interface ICombatFrameSnapshotSource
{
    // 宿主单调毫秒时钟。
    long MonotonicTimeMs { get; }
    // 快照 generation；来源整体状态重建时递增（默认恒 0，表示无 generation 跟踪）。
    long SnapshotGeneration => 0;
    CombatFrameHeader ReadHeader(long sampledAtMs);
    PlayerSnapshot? ReadPlayer();
    bool TryReadCurrentTarget(out CurrentTargetSnapshot target) { target = default; return false; }
    bool TryCopyEntities(Span<EntitySnapshot> destination, out int count);
    bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count);
    bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count);
    int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss);
    bool TryReadGauge(out JobGaugePayload gauge) { gauge = default; return false; }
    bool TryReadEncounter(out EncounterSnapshot encounter) { encounter = default; return false; }
    bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count) { count = 0; return false; }
    bool TryReadUserTargetObservation(out UserTargetObservation observation) { observation = default; return false; }

    // 宿主已读回确认的硬目标切换；从硬目标推断手动选择的来源应随之更新观察基线。
    void OnProgrammaticTargetSelected(ulong objectId) { }

    // 敌对列表分区（游戏"敌人列表"）。默认**不支持**：帧上会报 Unavailable，列表相关的规则不生效——
    // 读不到整张表与"表里没有敌人"是两件事，前者不许伪装成后者。
    bool SupportsEnemyList => false;
    bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) { count = 0; return false; }

    // 该帧确实发布出去后的回调（跳帧不调用）。
    // 来源可以据此清理"只在被投递后才算送达"的状态：CopyEvents 在决定跳帧之前就会被调用，
    // 如果来源在那时就消费掉事件，一次跳帧就永久丢掉一次确认。
    void OnPublished() { }

    // 从实体表中实时读取单个实体（提交前 live 校验用）；实现可覆盖以走更快的查询路径。
    bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
    {
        if (objectId == 0)
        {
            entity = default;
            return false;
        }

        var rented = System.Buffers.ArrayPool<EntitySnapshot>.Shared.Rent(256);
        try
        {
            if (TryCopyEntities(rented, out var count))
                for (var index = 0; index < Math.Min(count, rented.Length); index++)
                    if (rented[index].ObjectId == objectId) { entity = rented[index]; return true; }
        }
        finally
        {
            System.Buffers.ArrayPool<EntitySnapshot>.Shared.Return(rented);
        }

        entity = default;
        return false;
    }

    // 实时查找本地玩家拥有的场地物体坐标（如魔纹、地狱之门），供瞬移落点安全检查使用。
    bool TryReadOwnedObjectPosition(uint dataId, out System.Numerics.Vector3 position)
    {
        position = default;
        return false;
    }

    // 按 ObjectId 读取实体当前显示名称（仅用于战斗日志首次 sighting 记录，不在常规热路径调用）。
    bool TryReadEntityName(ulong objectId, out string? name)
    {
        name = null;
        return false;
    }

    // 读取当前场地标点快照（模拟世界可经此向发布帧直接供给标点；默认空快照）。
    FieldWaymarkSnapshot ReadFieldWaymarks() => default;
}

// 战斗帧发布回调委托：按只读引用传入帧体，避免大结构体按值拷贝。
public delegate void CombatFrameHandler(in CombatFrame frame);

// 带状态参数的战斗帧发布回调委托：消除外层通过实例字段偷渡帧上下文的需要。
public delegate void CombatFrameHandler<in TState>(in CombatFrame frame, TState state);

// 战斗帧发布者：两块固定缓冲轮换，把快照源数据组装为不可变 CombatFrame。
// 采样不连贯（玩家缺失/拷贝失败/容量溢出/generation 变了/量谱损坏）时整帧跳过——回调不执行，只累计跳过计数；
// 已发布的帧保证完全可信：集合为空即确实为空，未知事实用可空字段表示。
public sealed class CombatFramePublisher
{
    private readonly ICombatFrameSnapshotSource _source;
    private readonly TargetMemory _memory;
    // 视线拒绝记忆：宿主在提交失败时写，每帧随帧发布；null 表示宿主没有这一路（帧上 BlockedTargets 恒空）。
    private readonly TargetRejectionMemory? _rejections;
    private readonly CombatRoutineSettings? _settings;
    private readonly Buffer[] _buffers;
    private int _next;
    private long _windowEndMs;
    // 采样配置与它的 key→槽位索引作为一个整体发布：分两次读会在读取之间被换掉，索引就跟表对不上了。
    private ActionSamplerPlan _plan = new([], default);
    private long _samplerGeneration;
    // 已经核对过"来源按声明顺序回填"的 generation。换 generation 后的第一帧核对一次，之后不再付这份钱。
    private long _verifiedGeneration;
    private FramePublishDiagnostics _diagnostics;
    // 量谱钳位诊断用的职业定义查找。默认走 `JobCatalog`；测试可以注入。
    private readonly Func<JobGaugeKind, IJobDefinition?> _gaugeDefinitionResolver;
    internal Func<IReadOnlySet<uint>?>? InvincibleStatus { get; init; }

    public CombatFramePublisher(ICombatFrameSnapshotSource source, TargetMemory memory, int entityCapacity = 256, int partyCapacity = 8, int statusCapacity = 512, int eventCapacity = 256, IReadOnlyList<ActionSamplerEntry>? declaredActions = null, int actionStateCapacity = 256, int enemyListCapacity = 64, int blockedTargetCapacity = 16, TargetRejectionMemory? rejections = null, Func<JobGaugeKind, IJobDefinition?>? gaugeDefinitionResolver = null, CombatRoutineSettings? settings = null)
    {
        _source = source;
        _memory = memory;
        _rejections = rejections;
        _settings = settings;
        _gaugeDefinitionResolver = gaugeDefinitionResolver ?? JobCatalog.ForGauge;
        _buffers =
        [
            new Buffer(entityCapacity, partyCapacity, statusCapacity, eventCapacity, actionStateCapacity, enemyListCapacity, blockedTargetCapacity),
            new Buffer(entityCapacity, partyCapacity, statusCapacity, eventCapacity, actionStateCapacity, enemyListCapacity, blockedTargetCapacity)
        ];
        if (declaredActions is { } actions)
            ConfigureActions(actions);
        _windowEndMs = source.MonotonicTimeMs;
    }

    // 冻结新的动作采样配置，返回新 generation；按 key 去重并稳定排序（声明顺序无关），容量超限直接拒绝（配置错误，不运行期截断）。
    // 排序后的顺序就是槽位顺序，也就是来源必须照抄的回填顺序——查询索引建立在同一条不变量上。
    public long ConfigureActions(IReadOnlyList<ActionSamplerEntry> entries)
    {
        ArgumentNullException.ThrowIfNull(entries);
        if (entries.Count > _buffers[0].ActionStates.Length) throw new ArgumentOutOfRangeException(nameof(entries));
        var frozen = entries.DistinctBy(entry => entry.Key).OrderBy(entry => entry.Key.Value, StringComparer.Ordinal).ToArray();
        // 桶表每次新分配，绝不原地重建：LastFrame 会跨帧持有旧帧，原地重建会让旧帧的索引指到新表上。
        // 经只读 MemoryManager 暴露，阻止外部通过 MemoryMarshal.TryGetArray 取得底层桶数组并篡改会话级索引。
        var buckets = new int[ActionStateIndex.TableSize(frozen.Length)];
        var bucketsView = new ReadOnlyArrayMemoryManager<int>(buckets);
        var index = ActionStateIndex.Build(bucketsView.Memory, frozen.Select(entry => entry.Key.Value).ToArray());
        Volatile.Write(ref _plan, new ActionSamplerPlan(frozen, index));
        return Interlocked.Increment(ref _samplerGeneration);
    }

    // 帧发布诊断（只增不减的累计计数）。
    public FramePublishDiagnostics Diagnostics => _diagnostics;

    /// <summary>采样连贯时组装帧并按只读引用调用 callback（返回 true）；不连贯整帧跳过（返回 false），事件窗口边界照常推进保持连续。</summary>
    public bool TryPublish(CombatFrameHandler callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return TryPublishCore(new RefFrameCallback(callback));
    }

    /// <summary>采样连贯时组装帧并携带状态参数按只读引用调用 callback（返回 true）；不连贯整帧跳过（返回 false）。</summary>
    public bool TryPublish<TState>(TState state, CombatFrameHandler<TState> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return TryPublishCore(new StatefulRefFrameCallback<TState>(state, callback));
    }

    /// <summary>采样连贯时组装帧并调用 callback（返回 true）；不连贯整帧跳过（返回 false），事件窗口边界照常推进保持连续。</summary>
    public bool TryPublish(Action<CombatFrame> callback)
    {
        ArgumentNullException.ThrowIfNull(callback);
        return TryPublishCore(new ValueFrameCallback(callback));
    }

    private static bool HasPotentialEnemy(ReadOnlySpan<EntitySnapshot> entities)
    {
        foreach (ref readonly var entity in entities)
            if (IsPotentialEnemy(in entity))
                return true;
        return false;
    }

    // Some attackable duty NPCs stay friendly until the native target check.
    private static bool IsPotentialEnemy(in EntitySnapshot entity) =>
        entity.Category != CombatEntityCategory.PartyMember
        && (entity.Category == CombatEntityCategory.Hostile || entity.IsHostile == true
            || entity is { Category: CombatEntityCategory.Friendly, IsPlayerCharacter: not true, IsAllianceMember: false }
                && (entity.ObjectKind == EntityObjectKind.BattleNpc || entity.BattleNpcNameId is not null));

    private bool TryPublishCore<TCallback>(TCallback callback) where TCallback : struct, IFrameCallback
    {
        // 两块固定缓冲轮换：当前 callback 完成前不会被下一帧覆盖。
        var buffer = _buffers[_next];
        _next ^= 1;
        var windowStart = _windowEndMs;
        var windowEnd = _source.MonotonicTimeMs;
        var samplerGeneration = Volatile.Read(ref _samplerGeneration);
        var sourceGeneration = _source.SnapshotGeneration;
        var header = _source.ReadHeader(windowEnd) with { SamplerGeneration = samplerGeneration };
        _memory.EnsureSession(header.TerritoryId, header.RuntimeSessionId);
        var hasObservation = _source.TryReadUserTargetObservation(out var observation);

        // 事件批永不导致跳帧：来源缺失/截断/序号断档由 Loss 表达；窗口边界无条件推进，跳帧不留窗口空洞。
        var events = CopyEvents(buffer, windowStart, windowEnd);
        _windowEndMs = windowEnd;

        var player = _source.ReadPlayer();
        if (player is not { } playerValue || !Valid(playerValue))
        {
            if (hasObservation)
                _memory.Observe(observation, header.TerritoryId, header.RuntimeSessionId);
            return Skip(SkipReason.NoPlayer);
        }

        if (!_source.TryCopyEntities(buffer.Entities, out var entityCount) || entityCount < 0)
        {
            if (hasObservation)
                _memory.Observe(observation, header.TerritoryId, header.RuntimeSessionId);
            return Skip(SkipReason.SourceFault);
        }
        if (entityCount > buffer.Entities.Length)
        {
            if (hasObservation)
                _memory.Observe(observation, header.TerritoryId, header.RuntimeSessionId);
            return Skip(SkipReason.CapacityOverflow);
        }
        var sampledEntities = buffer.Entities.AsSpan(0, entityCount);
        if (hasObservation)
        {
            if (observation.Origin == TargetObservationOrigin.User && observation.ObjectId != 0 && observation.DataId == 0)
            {
                for (var obsEntityIndex = 0; obsEntityIndex < sampledEntities.Length; obsEntityIndex++)
                {
                    if (sampledEntities[obsEntityIndex].ObjectId != observation.ObjectId)
                        continue;
                    if (sampledEntities[obsEntityIndex].DataId != 0)
                        observation = observation with { DataId = sampledEntities[obsEntityIndex].DataId };
                    break;
                }
            }
            _memory.Observe(observation, header.TerritoryId, header.RuntimeSessionId);
        }
        if (!_source.TryCopyParty(buffer.Party, out var partyCount) || partyCount < 0)
            return Skip(SkipReason.SourceFault);
        if (partyCount > buffer.Party.Length)
            return Skip(SkipReason.CapacityOverflow);
        if (!_source.TryCopyStatuses(buffer.Statuses, out var statusCount) || statusCount < 0)
            return Skip(SkipReason.SourceFault);
        if (statusCount > buffer.Statuses.Length)
            return Skip(SkipReason.CapacityOverflow);
        var sampledStatuses = buffer.Statuses.AsSpan(0, statusCount);
        var hasDispellable = false;
        for (var i = 0; i < sampledStatuses.Length; i++)
        {
            if (sampledStatuses[i].CanDispel == true)
            {
                hasDispellable = true;
                break;
            }
        }

        // 敌对列表分区：来源声明不支持时报 Unavailable（读不到 ≠ 空），此时列表相关的规则不生效；
        // 声明支持但这一帧读不出来，按既有口径——整帧跳过，绝不发布"0 个敌人"的假帧。
        var enemyList = new EnemyListSnapshot(Availability.Unavailable, default);
        if (_source.SupportsEnemyList)
        {
            if (!_source.TryCopyEnemyList(buffer.EnemyList, out var enemyCount) || enemyCount < 0)
                return Skip(SkipReason.EnemyListFault);
            if (enemyCount > buffer.EnemyList.Length)
                return Skip(SkipReason.CapacityOverflow);
            enemyList = new EnemyListSnapshot(Availability.Available, buffer.EnemyListView.Slice(enemyCount));
        }

        var plan = Volatile.Read(ref _plan);
        ReadOnlyMemory<ActionStateSnapshot> actionStates;
        if (plan.Entries.Length == 0)
        {
            // 未声明任何动作：动作状态表就是空的，不要求来源支持采样（默认实现返回 false 不是故障）。
            actionStates = ReadOnlyMemory<ActionStateSnapshot>.Empty;
        }
        else
        {
            if (!_source.TryCopyActionStates(plan.Entries, buffer.ActionStates, out var actionCount) || actionCount < 0 || actionCount != plan.Entries.Length)
                return Skip(SkipReason.ActionSamplerFault);
            // 索引是按声明顺序建的，来源必须照这个顺序回填。换 generation 后第一帧核对一次：
            // 顺序错了索引会静默查不中，那比查得慢糟得多——查不中会被当成"动作不可用"。
            if (_verifiedGeneration != samplerGeneration && !MatchesDeclaration(plan.Entries, buffer.ActionStates))
                return Skip(SkipReason.ActionSamplerFault);
            _verifiedGeneration = samplerGeneration;
            actionStates = buffer.ActionStatesView.Slice(actionCount);
        }

        // 量谱分区：结构不合法时**只丢这一项事实，不丢整帧**（见 `RejectGauge` 的注释）；
        // 字段取值一律照原样发布，超出已知内容上界的读数只记一笔报告。
        JobGaugePayload? gauge = null;
        if (_source.TryReadGauge(out var gaugePayload))
        {
            var rejection = RejectGauge(gaugePayload);
            if (rejection == GaugeDropReason.None)
            {
                gauge = gaugePayload;
                NoteGaugeAnomalies(gaugePayload);
            }
            else
            {
                _diagnostics = _diagnostics with
                {
                    DroppedInvalidGauge = _diagnostics.DroppedInvalidGauge + 1,
                    GaugeDrop = rejection
                };
            }
        }

        // 无当前目标/遭遇状态时用默认值发布：CurrentTarget.ObjectId 为 null、Encounter 事实全为 null，都是合法的"未知"。
        if (!_source.TryReadCurrentTarget(out var currentTarget)) currentTarget = default;
        if (!_source.TryReadEncounter(out var encounter)) encounter = default;
        if (_settings?.LivingDeadGuard == true
            && encounter.InCombat == true
            && encounter.IsPvp != true
            && LivingDeadGuard.IsHealerPlayer(playerValue)
            && partyCount > 0
            && statusCount > 0)
        {
            LivingDeadGuard.ApplyHealHeadroom(
                buffer.Party.AsSpan(0, partyCount),
                sampledEntities,
                sampledStatuses,
                playerValue.ObjectId);
        }

        // generation 变了：采样期间来源或 sampler 配置发生变化，本帧整体作废。
        if (_source.SnapshotGeneration != sourceGeneration || Volatile.Read(ref _samplerGeneration) != samplerGeneration)
            return Skip(SkipReason.GenerationSkew);

        // 状态索引与实体索引每帧原址重建：表内容每帧都在变，不像动作表那样能跨帧复用。
        // 放在这一步——跳帧分支与 generation 检查都过了，被跳掉的帧不需要建表。
        var statusIndex = StatusIndex.Build(buffer.StatusIndexBucketsView.Memory, buffer.StatusIndexNextView.Memory, sampledStatuses);
        var entityIndex = EntityIndex.Build(buffer.EntityIndexBucketsView.Memory, sampledEntities);
        _memory.InvalidateRecycledEntities(sampledEntities, entityIndex);
        if (!sampledStatuses.IsEmpty && (encounter.InCombat == true || HasPotentialEnemy(sampledEntities)))
        {
            var invincible = InvincibleStatus is { } readInvincible ? readInvincible() : null;
            var checkInvincible = invincible is { Count: > 0 };
            foreach (ref readonly var status in sampledStatuses)
            {
                if (status.TargetObjectId == playerValue.ObjectId)
                    continue;
                var isInvincibleStatus = checkInvincible && invincible!.Contains(status.StatusId);
                var isOmniStatus = status.StatusId == JobActionPositional.OmnidirectionalStatusId
                    && FrameQuery.IsStatusActive(in status);
                if (!isInvincibleStatus && !isOmniStatus)
                    continue;
                var slot = entityIndex.IndexOf(sampledEntities, status.TargetObjectId);
                if (slot < 0)
                    continue;
                ref var entity = ref sampledEntities[slot];
                if (!IsPotentialEnemy(in entity))
                    continue;
                if (isInvincibleStatus && !entity.IsInvincible)
                    entity = entity with { IsInvincible = true };
                if (isOmniStatus && entity.IsOmnidirectional != true)
                    entity = entity with { IsOmnidirectional = true };
            }
        }

        // ExecutionWindow/两份历史由 scheduler 在包侧回调前补齐；发布帧只承载采样面。
        // 视线拒绝记忆没有"可用性"这一档：宿主没喂过它就是空的，空就是真的没有。
        var blockedCount = _rejections?.Snapshot(buffer.BlockedTargets, header.SampledAtMs) ?? 0;
        var frame = new CombatFrame(
            header,
            playerValue,
            currentTarget,
            buffer.PartyView.Slice(partyCount),
            buffer.EntitiesView.Slice(entityCount),
            buffer.StatusesView.Slice(statusCount),
            gauge,
            actionStates,
            encounter,
            default,
            events,
            default,
            default,
            _memory.Snapshot,
            plan.Index,
            statusIndex)
        {
            EnemyList = enemyList,
            BlockedTargets = buffer.BlockedTargetsView.Slice(blockedCount),
            EntityIndex = entityIndex,
            HasAnyDispellableStatus = hasDispellable,
            FieldWaymarks = _source.ReadFieldWaymarks()
        };
        callback.Invoke(in frame);
        Published();
        // 只在真正投递之后才让来源清掉待投递事件；callback 抛异常时不会走到这里，事件下帧重发。
        _source.OnPublished();
        return true;
    }

    private enum SkipReason
    {
        NoPlayer,
        SourceFault,
        CapacityOverflow,
        EnemyListFault,
        ActionSamplerFault,
        GenerationSkew,
    }

    // 记一次跳帧并返回 false；零分配，不触碰已拷贝的缓冲内容。
    private bool Skip(SkipReason reason)
    {
        var next = _diagnostics;
        next = reason switch
        {
            SkipReason.NoPlayer => next with { SkippedNoPlayer = next.SkippedNoPlayer + 1 },
            SkipReason.SourceFault => next with { SkippedSourceFault = next.SkippedSourceFault + 1 },
            SkipReason.CapacityOverflow => next with { SkippedCapacityOverflow = next.SkippedCapacityOverflow + 1 },
            SkipReason.EnemyListFault => next with { SkippedEnemyListFault = next.SkippedEnemyListFault + 1 },
            SkipReason.ActionSamplerFault => next with { SkippedActionSamplerFault = next.SkippedActionSamplerFault + 1 },
            SkipReason.GenerationSkew => next with { SkippedGenerationSkew = next.SkippedGenerationSkew + 1 },
            _ => next,
        };
        _diagnostics = next with { SkippedFrames = next.SkippedFrames + 1 };
        return false;
    }

    // 记一次成功发布。
    private void Published() => _diagnostics = _diagnostics with { PublishedFrames = _diagnostics.PublishedFrames + 1 };

    private CombatEventBatch CopyEvents(Buffer buffer, long windowStart, long windowEnd)
    {
        var count = _source.CopyEvents(windowStart, windowEnd, buffer.Events, out var loss);
        if (count < 0)
        {
            count = 0;
            loss = new EventLoss(EventLossKind.Unavailable, "CapacityExceeded");
        }

        var copied = Math.Min(count, buffer.Events.Length);
        if (count > copied) loss = new EventLoss(EventLossKind.Partial, "CapacityExceeded");
        count = SortAndDeduplicate(buffer.Events, copied);
        if (loss.Kind == EventLossKind.Complete && HasSequenceGap(buffer.Events, count))
            loss = new EventLoss(EventLossKind.Partial, "SequenceGap");
        return new CombatEventBatch(windowStart, windowEnd, loss, buffer.EventsView.Slice(count));
    }

    // 玩家快照有效性：ObjectId 非零且位置/朝向有限，否则视为无法信任的采样。
    private static bool Valid(PlayerSnapshot value) => value.ObjectId != 0
        && (!value.PositionYalms.HasValue || IsFinite(value.PositionYalms.Value))
        && (!value.FacingRadians.HasValue || float.IsFinite(value.FacingRadians.Value));

    // 仅校验量谱结构合法性（版本/种类/槽位唯一性）：失败只丢弃量谱分区而不丢整帧，
    // 且不包含任何职业内容数值上界（数值上界仅用于 NoteGaugeAnomalies 诊断告警，不拦截发布）。
    private static GaugeDropReason RejectGauge(in JobGaugePayload value)
    {
        if (value.SchemaVersion != JobGaugeMapping.PayloadSchemaVersion)
            return GaugeDropReason.SchemaVersion;
        if (!Enum.IsDefined(value.Kind))
            return GaugeDropReason.UndefinedKind;
        if (value.FilledSlotCount > 1)
            return GaugeDropReason.MultipleSlots;
        if (!SlotFilledForKind(value))
            return GaugeDropReason.SlotMismatch;
        return GaugeDropReason.None;
    }

    // 槽位一致性：种类对应的那个槽位必须非空；青魔永远无槽位，HasSlotForKind 返回 false。
    private static bool SlotFilledForKind(in JobGaugePayload value) => value.HasSlotForKind;

    // 对照职业定义声明的已知内容上界（如官方 Job Guide 诗人诗心上限 4、灵魂之声 0..100）检查量谱读数；
    // 越界仅累计诊断计数与最近字段供日志告警，不影响帧发布。
    private void NoteGaugeAnomalies(in JobGaugePayload value)
    {
        var definition = _gaugeDefinitionResolver(value.Kind);
        if (definition is null)
            return;

        var anomalies = 0L;
        string? field = null;
        var lastReading = 0;

        // 索引遍历避免 IReadOnlyList 接口枚举器装箱（热路径零分配）。
        var bounds = definition.Client.GaugeBounds;
        for (var index = 0; index < bounds.Count; index++)
        {
            var bound = bounds[index];
            int reading;
            if (bound.FieldId != SimulatedGaugeFieldId.None
                && definition.World.TryReadGaugeField(value, bound.FieldId, out var worldReading))
            {
                if (worldReading <= bound.Max)
                    continue;
                reading = worldReading;
            }
            else if (definition.Client.TryReadTimelineField(in value, bound.Field, out var timelineReading))
            {
                if (timelineReading <= bound.Max)
                    continue;
                reading = timelineReading > int.MaxValue ? int.MaxValue : timelineReading < int.MinValue ? int.MinValue : (int)timelineReading;
            }
            else
            {
                continue;
            }

            anomalies++;
            field = bound.Field;
            lastReading = reading;
        }

        if (anomalies == 0)
            return;

        _diagnostics = _diagnostics with
        {
            GaugeAnomalies = _diagnostics.GaugeAnomalies + anomalies,
            GaugeAnomaly = field,
            GaugeAnomalyValue = lastReading
        };
    }

    private static bool IsFinite(System.Numerics.Vector3 value) => float.IsFinite(value.X) && float.IsFinite(value.Y) && float.IsFinite(value.Z);

    private static int SortAndDeduplicate(CombatEvent[] events, int count)
    {
        if (count <= 1)
            return count;

        Array.Sort(events, 0, count, CombatEventComparer.Instance);
        var write = 0;
        for (var read = 0; read < count; read++)
        {
            var duplicate = false;
            var candidate = events[read];
            for (var existing = 0; existing < write; existing++)
            {
                if (SameSource(events[existing], candidate))
                {
                    duplicate = true;
                    break;
                }
            }
            if (duplicate)
                continue;

            events[write++] = candidate;
        }

        return write;
    }

    private static bool SameSource(CombatEvent left, CombatEvent right) => left.SourceOrdinal == right.SourceOrdinal && left.SourceSequence == right.SourceSequence;

    private static bool HasSequenceGap(CombatEvent[] events, int count)
    {
        if (count <= 1)
            return false;

        // 按 (SourceOrdinal, SourceSequence) 排序索引视图检查每个来源自身的序号连续性，不改变对外按 ObservedAtMs 排好的投递顺序。
        var rented = System.Buffers.ArrayPool<int>.Shared.Rent(count);
        try
        {
            for (var i = 0; i < count; i++)
                rented[i] = i;

            var indices = rented.AsSpan(0, count);
            indices.Sort(new EventIndexComparer(events));

            for (var i = 1; i < count; i++)
            {
                var prev = events[indices[i - 1]];
                var curr = events[indices[i]];
                if (prev.SourceOrdinal == curr.SourceOrdinal
                    && curr.SourceSequence > prev.SourceSequence + 1)
                {
                    return true;
                }
            }

            return false;
        }
        finally
        {
            System.Buffers.ArrayPool<int>.Shared.Return(rented);
        }
    }

    // 核对来源确实按声明顺序回填了动作表。只在新 generation 的第一帧跑一次，不是每帧。
    private static bool MatchesDeclaration(ActionSamplerEntry[] entries, ActionStateSnapshot[] states)
    {
        if (states.Length < entries.Length)
            return false;
        for (var index = 0; index < entries.Length; index++)
        {
            if (states[index].ActionKey != entries[index].Key)
                return false;
        }
        return true;
    }

    private readonly struct EventIndexComparer(CombatEvent[] events) : IComparer<int>
    {
        public int Compare(int leftIdx, int rightIdx)
        {
            var left = events[leftIdx];
            var right = events[rightIdx];
            var ordinal = left.SourceOrdinal.CompareTo(right.SourceOrdinal);
            return ordinal != 0 ? ordinal : left.SourceSequence.CompareTo(right.SourceSequence);
        }
    }

    // 内部结构：战斗事件排序器（观测时刻 → 来源 → 序号）。
    private sealed class CombatEventComparer : IComparer<CombatEvent>
    {
        public static readonly CombatEventComparer Instance = new();

        public int Compare(CombatEvent left, CombatEvent right)
        {
            var observedAt = left.ObservedAtMs.CompareTo(right.ObservedAtMs);
            if (observedAt != 0)
                return observedAt;

            var source = left.SourceOrdinal.CompareTo(right.SourceOrdinal);
            return source != 0 ? source : left.SourceSequence.CompareTo(right.SourceSequence);
        }
    }

    // 内部结构：轮换缓冲（各分区快照数组）。
    private sealed class Buffer
    {
        public Buffer(int entityCapacity, int partyCapacity, int statusCapacity, int eventCapacity, int actionStateCapacity, int enemyListCapacity, int blockedTargetCapacity)
        {
            Entities = new EntitySnapshot[entityCapacity];
            Party = new PartyMemberSnapshot[partyCapacity];
            Statuses = new StatusSnapshot[statusCapacity];
            Events = new CombatEvent[eventCapacity];
            ActionStates = new ActionStateSnapshot[actionStateCapacity];
            EnemyList = new EnemyListEntry[enemyListCapacity];
            BlockedTargets = new BlockedTarget[blockedTargetCapacity];
            // 状态索引与实体索引跟着缓冲走：两块的索引互不干扰，每帧原地重建自己那一份。
            StatusIndexBuckets = new int[StatusIndex.TableSize(statusCapacity)];
            StatusIndexNext = new int[statusCapacity];
            EntityIndexBuckets = new int[EntityIndex.TableSize(entityCapacity)];

            EntitiesView = new ReadOnlyArrayMemoryManager<EntitySnapshot>(Entities);
            PartyView = new ReadOnlyArrayMemoryManager<PartyMemberSnapshot>(Party);
            StatusesView = new ReadOnlyArrayMemoryManager<StatusSnapshot>(Statuses);
            EventsView = new ReadOnlyArrayMemoryManager<CombatEvent>(Events);
            ActionStatesView = new ReadOnlyArrayMemoryManager<ActionStateSnapshot>(ActionStates);
            EnemyListView = new ReadOnlyArrayMemoryManager<EnemyListEntry>(EnemyList);
            BlockedTargetsView = new ReadOnlyArrayMemoryManager<BlockedTarget>(BlockedTargets);
            StatusIndexBucketsView = new ReadOnlyArrayMemoryManager<int>(StatusIndexBuckets);
            StatusIndexNextView = new ReadOnlyArrayMemoryManager<int>(StatusIndexNext);
            EntityIndexBucketsView = new ReadOnlyArrayMemoryManager<int>(EntityIndexBuckets);
        }

        public EntitySnapshot[] Entities { get; }
        public PartyMemberSnapshot[] Party { get; }
        public StatusSnapshot[] Statuses { get; }
        public CombatEvent[] Events { get; }
        public ActionStateSnapshot[] ActionStates { get; }
        public EnemyListEntry[] EnemyList { get; }
        public BlockedTarget[] BlockedTargets { get; }
        public int[] StatusIndexBuckets { get; }
        public int[] StatusIndexNext { get; }
        public int[] EntityIndexBuckets { get; }
        public ReadOnlyArrayMemoryManager<EntitySnapshot> EntitiesView { get; }
        public ReadOnlyArrayMemoryManager<PartyMemberSnapshot> PartyView { get; }
        public ReadOnlyArrayMemoryManager<StatusSnapshot> StatusesView { get; }
        public ReadOnlyArrayMemoryManager<CombatEvent> EventsView { get; }
        public ReadOnlyArrayMemoryManager<ActionStateSnapshot> ActionStatesView { get; }
        public ReadOnlyArrayMemoryManager<EnemyListEntry> EnemyListView { get; }
        public ReadOnlyArrayMemoryManager<BlockedTarget> BlockedTargetsView { get; }
        public ReadOnlyArrayMemoryManager<int> StatusIndexBucketsView { get; }
        public ReadOnlyArrayMemoryManager<int> StatusIndexNextView { get; }
        public ReadOnlyArrayMemoryManager<int> EntityIndexBucketsView { get; }
    }

    // 内部回调抽象：通过值类型泛型包装避免 Action<CombatFrame> 适配为 CombatFrameHandler 时产生闭包分配。
    private interface IFrameCallback
    {
        void Invoke(in CombatFrame frame);
    }

    private readonly struct RefFrameCallback(CombatFrameHandler handler) : IFrameCallback
    {
        public void Invoke(in CombatFrame frame) => handler(in frame);
    }

    private readonly struct StatefulRefFrameCallback<TState>(TState state, CombatFrameHandler<TState> handler) : IFrameCallback
    {
        public void Invoke(in CombatFrame frame) => handler(in frame, state);
    }

    private readonly struct ValueFrameCallback(Action<CombatFrame> handler) : IFrameCallback
    {
        public void Invoke(in CombatFrame frame) => handler(frame);
    }

    // 内部结构：冻结的动作采样配置。声明条目与它的查询索引必须同生同死——分开持有就会出现
    // "表换了、索引还是旧的"这一小段窗口，而调度器恰好会在帧间持有旧帧去查。
    private sealed record ActionSamplerPlan(ActionSamplerEntry[] Entries, ActionStateIndex Index);
}
