using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 多 Boss 副本脚本基类：统一管理多个子 <see cref="EncounterModule"/> 阶段，
/// 按存活敌对 Boss 的 DataId 或玩家进入场地边界自动切换当前活跃 Boss，
/// 并暴露 <see cref="ActiveBossModule"/> 与 <see cref="SyncActiveBoss(in CombatFrame)"/> 供宿主将全部 24 类事件直接派发至当前 Boss。
/// </summary>
public abstract class MultiBossEncounterScript : IEncounterScript
{
    private readonly struct BossStageEntry
    {
        public readonly EncounterModule Module;
        public readonly uint[] BossDataIds;
        public readonly ArenaBoundsSpec TriggerBounds;
        public readonly ArenaBounds CachedTriggerBounds;
        public readonly bool HasTriggerBounds;

        public BossStageEntry(EncounterModule module, uint[] bossDataIds, ArenaBoundsSpec? triggerBounds)
        {
            Module = module;
            BossDataIds = bossDataIds;
            if (triggerBounds is { } tb && tb.Shape != ArenaShape.Unbounded)
            {
                TriggerBounds = tb;
                HasTriggerBounds = true;
            }
            else if (module.DefaultBounds.Shape != ArenaShape.Unbounded)
            {
                TriggerBounds = module.DefaultBounds;
                HasTriggerBounds = true;
            }
            else
            {
                TriggerBounds = ArenaBoundsSpec.Unbounded();
                HasTriggerBounds = false;
            }

            // 预构场地几何缓存，避免 CustomDiff 等复合边界在每帧 ResolveStageByPosition 反复堆分配。
            CachedTriggerBounds = HasTriggerBounds ? TriggerBounds.ToArenaBounds() : ArenaBounds.CreateUnbounded();
        }

        public bool MatchesBossDataId(uint dataId)
        {
            if (dataId == 0u)
                return false;
            for (var i = 0; i < BossDataIds.Length; i++)
            {
                if (BossDataIds[i] == dataId)
                    return true;
            }
            return false;
        }
    }

    private const float ActiveStageBoundsHysteresisYalms = 2.0f;
    private const float ConcentricCenterToleranceSq = 4.0f;
    private const int MaxTrackedStageMaskBits = 256;

    private readonly List<BossStageEntry> _stages = [];
    private DutyStrategySelection? _lastStrategySelection;
    private ulong _completedMask0;
    private ulong _completedMask1;
    private ulong _completedMask2;
    private ulong _completedMask3;
    private int _activeIndex = -1;
    // 记录最近一帧 CombatFrame.Player.InCombat 是否未知（null），使 Update 的 EncounterWorldView(!InCombat) 与 CombatFrame(== false) 语义一致。
    private bool _lastFrameInCombatUnknown;

    /// <inheritdoc />
    public abstract string DutyKey { get; }

    /// <inheritdoc />
    public abstract uint TerritoryId { get; }

    /// <summary>当前激活的 Boss 子模块（未命中任何阶段时为 null）。</summary>
    public EncounterModule? ActiveBossModule => _activeIndex >= 0 && _activeIndex < _stages.Count ? _stages[_activeIndex].Module : null;

    /// <summary>当前激活的 Boss 阶段索引（-1 表示尚未激活）。</summary>
    public int ActiveBossIndex => _activeIndex;

    /// <summary>是否允许在未匹配到存活首领 DataId 时按玩家坐标回退激活阶段；同心多阶段副本（如天青斗场）应覆写为 false。</summary>
    protected virtual bool AllowPositionStageFallback => true;

    /// <summary>已注册的 Boss 阶段总数。</summary>
    public int BossStageCount => _stages.Count;

    /// <summary>按索引读取已注册的 Boss 子模块（只读，零分配）。</summary>
    public EncounterModule GetBossModule(int index) => _stages[index].Module;

    /// <summary>按索引读取已注册的 Boss 触发场地边界（只读，零分配）。</summary>
    public ArenaBoundsSpec GetBossTriggerBounds(int index) => _stages[index].TriggerBounds;

    /// <summary>注册一个子 Boss 阶段模块及其匹配的 Boss DataId 与可选触发场地边界。</summary>
    protected void RegisterBoss(EncounterModule module, uint[] bossDataIds, ArenaBoundsSpec? triggerBounds = null)
    {
        ArgumentNullException.ThrowIfNull(module);
        _stages.Add(new BossStageEntry(module, bossDataIds ?? [], triggerBounds));
    }

    /// <summary>注册单个 Boss DataId 的快捷方法。</summary>
    protected void RegisterBoss(EncounterModule module, uint bossDataId, ArenaBoundsSpec? triggerBounds = null) =>
        RegisterBoss(module, bossDataId != 0u ? [bossDataId] : [], triggerBounds);

    /// <summary>按当前帧实体与玩家坐标同步活跃 Boss 子模块，供宿主直接派发全部模块事件（零堆分配）。</summary>
    public EncounterModule? SyncActiveBoss(in CombatFrame frame)
    {
        if (_stages.Count == 0)
            return null;

        var matchedIdx = -1;
        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.DataId == 0u || e.IsDead == true)
                continue;
            var isHostile = e.IsHostile ?? (e.Category == CombatEntityCategory.Hostile);
            if (!isHostile)
                continue;

            var stageIdx = FindStageByBossDataId(e.DataId);
            if (stageIdx >= 0)
            {
                ClearStageCompleted(stageIdx);
                matchedIdx = stageIdx;
                break;
            }
        }

        _lastFrameInCombatUnknown = frame.Player.InCombat is null;

        if (matchedIdx < 0 && frame.Player.PositionYalms is { } playerPos)
        {
            var playerXZ = new Vector2(playerPos.X, playerPos.Z);
            matchedIdx = ResolveStageByPosition(playerXZ, frame.Player.InCombat == false);
        }

        if (matchedIdx >= 0 && matchedIdx != _activeIndex)
            ActivateStage(matchedIdx);

        return ActiveBossModule;
    }

    /// <summary>按只读世界视图同步活跃 Boss 子模块（零堆分配）。</summary>
    public EncounterModule? SyncActiveBoss(in EncounterWorldView world)
    {
        if (_stages.Count == 0)
            return null;

        var matchedIdx = -1;
        for (var i = 0; i < world.Actors.Length; i++)
        {
            ref readonly var a = ref world.Actors[i];
            if (a.DataId == 0u || a.IsDead || !a.IsHostile)
                continue;

            var stageIdx = FindStageByBossDataId(a.DataId);
            if (stageIdx >= 0)
            {
                ClearStageCompleted(stageIdx);
                matchedIdx = stageIdx;
                break;
            }
        }

        if (matchedIdx < 0 && world.Player.EntityId != 0UL)
            matchedIdx = ResolveStageByPosition(world.Player.PosXZ, !world.Player.InCombat && !_lastFrameInCombatUnknown);

        if (matchedIdx >= 0 && matchedIdx != _activeIndex)
            ActivateStage(matchedIdx);

        return ActiveBossModule;
    }

    /// <inheritdoc />
    public virtual void ResetRun()
    {
        for (var i = 0; i < _stages.Count; i++)
            _stages[i].Module.ResetRun();
        ClearAllCompletedStages();
        _activeIndex = -1;
        _lastFrameInCombatUnknown = false;
    }

    /// <summary>仅重置当前活跃阶段的瞬态危险与组件状态，保留已完成阶段位掩码与阶段索引（供非团灭脱战时同步时钟纪元）。</summary>
    public void ResetActiveStageState()
    {
        if (ActiveBossModule is { } active)
            active.ResetTransientCombatState();
    }

    /// <inheritdoc />
    public virtual void ApplyStrategy(DutyStrategySelection? selection)
    {
        _lastStrategySelection = selection;
        for (var i = 0; i < _stages.Count; i++)
            _stages[i].Module.ApplyStrategySelection(selection);
    }

    /// <inheritdoc />
    public virtual void AttachStrategyCatalog(DutyStrategyCatalog? catalog, DutyWaymarksDocument? waymarks = null)
    {
        for (var i = 0; i < _stages.Count; i++)
            _stages[i].Module.AttachExternalStrategyCatalog(catalog, waymarks);
    }

    /// <inheritdoc />
    public virtual void Update(in EncounterWorldView world)
    {
        SyncActiveBoss(in world);
        if (ActiveBossModule is { } active)
        {
            active.Update(in world);
            if (active.IsEncounterComplete(in world))
            {
                SetStageCompleted(_activeIndex);
                active.ResetRun();
                _activeIndex = -1;
            }
        }
    }

    /// <inheritdoc />
    public virtual void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        ActiveBossModule?.Emit(in world, sink);
    }

    /// <summary>显式切换至指定 Boss 阶段并重置该子模块状态。</summary>
    protected void ActivateStage(int index)
    {
        if ((uint)index >= (uint)_stages.Count)
            return;

        _activeIndex = index;
        var active = _stages[index].Module;
        active.ResetRun();
        if (_lastStrategySelection is not null)
            active.ApplyStrategySelection(_lastStrategySelection);
    }

    private int FindStageByBossDataId(uint dataId)
    {
        // 若当前阶段仍匹配则优先保持，防止误切。
        if (_activeIndex >= 0 && _stages[_activeIndex].MatchesBossDataId(dataId))
            return _activeIndex;

        for (var i = 0; i < _stages.Count; i++)
        {
            if (_stages[i].MatchesBossDataId(dataId))
                return i;
        }
        return -1;
    }

    private int ResolveStageByPosition(Vector2 playerXZ, bool outOfCombat)
    {
        if (!float.IsFinite(playerXZ.X) || !float.IsFinite(playerXZ.Y))
            return -1;

        if (!AllowPositionStageFallback)
        {
            if (outOfCombat && _activeIndex >= 0)
            {
                _stages[_activeIndex].Module.ResetRun();
                _activeIndex = -1;
            }
            return -1;
        }

        if (_activeIndex >= 0
            && !IsStageCompleted(_activeIndex)
            && _stages[_activeIndex].HasTriggerBounds
            && _stages[_activeIndex].CachedTriggerBounds.SignedDistanceInside(playerXZ, applyPlayerInset: false) >= -ActiveStageBoundsHysteresisYalms)
        {
            return _activeIndex;
        }

        var firstHitIdx = -1;
        var firstHitCenter = Vector2.Zero;
        for (var i = 0; i < _stages.Count; i++)
        {
            if (IsStageCompleted(i))
                continue;
            if (_stages[i].HasTriggerBounds
                && _stages[i].CachedTriggerBounds.ContainsRawPoint(playerXZ))
            {
                if (firstHitIdx < 0)
                {
                    firstHitIdx = i;
                    firstHitCenter = _stages[i].CachedTriggerBounds.Center;
                }
                else if (Vector2.DistanceSquared(firstHitCenter, _stages[i].CachedTriggerBounds.Center) <= ConcentricCenterToleranceSq)
                {
                    // 多个未完成阶段共享同心场地（圆心间距 <= 2y）且同时包含玩家坐标时存在歧义，禁止盲选首项，等待存活首领 DataId 精确匹配；
                    // 非同心相邻走廊/房间边缘轻微交叠则仍按注册顺序命中首个阶段，保持普通迷宫兼容。
                    return -1;
                }
            }
        }

        if (firstHitIdx >= 0)
            return firstHitIdx;

        // 首领可能在战斗中暂时消失，脱战并离开场地后才释放禁打规则。
        if (outOfCombat && _activeIndex >= 0 && _stages[_activeIndex].HasTriggerBounds)
        {
            _stages[_activeIndex].Module.ResetRun();
            _activeIndex = -1;
        }
        return -1;
    }

    private bool IsStageCompleted(int index)
    {
        if ((uint)index >= MaxTrackedStageMaskBits)
            return false;
        var bit = 1UL << (index & 63);
        return (index >> 6) switch
        {
            0 => (_completedMask0 & bit) != 0UL,
            1 => (_completedMask1 & bit) != 0UL,
            2 => (_completedMask2 & bit) != 0UL,
            _ => (_completedMask3 & bit) != 0UL
        };
    }

    private void SetStageCompleted(int index)
    {
        if ((uint)index >= MaxTrackedStageMaskBits)
            return;
        var bit = 1UL << (index & 63);
        switch (index >> 6)
        {
            case 0: _completedMask0 |= bit; break;
            case 1: _completedMask1 |= bit; break;
            case 2: _completedMask2 |= bit; break;
            default: _completedMask3 |= bit; break;
        }
    }

    private void ClearStageCompleted(int index)
    {
        if ((uint)index >= MaxTrackedStageMaskBits)
            return;
        var mask = ~(1UL << (index & 63));
        switch (index >> 6)
        {
            case 0: _completedMask0 &= mask; break;
            case 1: _completedMask1 &= mask; break;
            case 2: _completedMask2 &= mask; break;
            default: _completedMask3 &= mask; break;
        }
    }

    private void ClearAllCompletedStages()
    {
        _completedMask0 = 0UL;
        _completedMask1 = 0UL;
        _completedMask2 = 0UL;
        _completedMask3 = 0UL;
    }
}
