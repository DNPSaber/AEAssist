namespace AEAssist4.Mechanics;

/// <summary>
/// 副本机制模块抽象基类：区分模块级常驻组件池与阶段级组件池，支持显式扩容告警（绝不静默丢弃组件），
/// 并持有单局私有 <see cref="EncounterRunState"/>（不绑定任何全局黑板）。
/// </summary>
public abstract class EncounterModule
{
    /// <summary>单个池的初始默认容量。</summary>
    public const int DefaultInitialPoolCapacity = 32;

    /// <summary>单个池允许扩容的硬上限（防止无限泄漏）。</summary>
    public const int HardPoolCapacityLimit = 256;

    private EncounterComponent[] _persistentComponents = new EncounterComponent[DefaultInitialPoolCapacity];
    private int _persistentCount;

    private EncounterComponent[] _stageComponents = new EncounterComponent[DefaultInitialPoolCapacity];
    private int _stageCount;

    private IMechanicLogger _logger = NullMechanicLogger.Instance;
    private DutyStrategyCatalog? _strategyCatalog;
    private DutyStrategyCatalog? _externalStrategyCatalog;
    private DutyWaymarksDocument? _externalWaymarks;
    private DutyStrategyRuntime _activeStrategy = DutyStrategyRuntime.Default;
    private bool _strategiesInitialized;
    private bool _usingExternalStrategyCatalog;

    private const int MaxModuleArenaModifiers = 16;
    private struct ModuleArenaModifierEntry
    {
        public bool Active;
        public ushort ModifierId;
        public short Priority;
        public ArenaModifierOp Op;
        public ArenaBoundsSpec Bounds;
        public float RequiredPlayerYBelow;
    }
    private readonly ModuleArenaModifierEntry[] _arenaModifiers = new ModuleArenaModifierEntry[MaxModuleArenaModifiers];
    private int _arenaModifierVersion;
    private float _lastFoldPlayerY;
    private bool _observedInCombat;

    /// <summary>构造副本机制模块。</summary>
    protected EncounterModule(ArenaBoundsSpec defaultBounds)
    {
        DefaultBounds = defaultBounds;
        CurrentBounds = defaultBounds;
        RunState = new EncounterRunState();
        StateMachine = BuildStateMachine();
    }

    /// <summary>单局私有跨阶段运行态记忆（仅在 <see cref="ResetRun"/> 清空）。</summary>
    public EncounterRunState RunState { get; }

    /// <summary>副本阶段与机制状态机。</summary>
    public EncounterStateMachine StateMachine { get; }

    /// <summary>默认初始场地边界。</summary>
    public ArenaBoundsSpec DefaultBounds { get; protected set; }

    /// <summary>单槽默认场地修改器 ID（供无显式 ID 的 <see cref="SetArenaModifier(in ArenaBoundsSpec)"/> 使用）。</summary>
    public const ushort DefaultSingleArenaModifierId = 0x0001;

    /// <summary>当前生效场地边界（兼容别名，与 <see cref="EffectiveBounds"/> 等价）。</summary>
    public ArenaBoundsSpec CurrentBounds { get; protected set; }

    /// <summary>经全部活跃场地修改器折叠后的权威有效场地边界（仅 <see cref="Emit"/> 向 sink 权威提交）。</summary>
    public ArenaBoundsSpec EffectiveBounds => CurrentBounds;

    /// <summary>当前活跃阶段 ID。</summary>
    public string CurrentPhaseId => StateMachine.CurrentPhaseId;

    /// <summary>当前帧本地玩家实体 ID（事件派发前由跟踪器更新，ResetRun 清零）。</summary>
    public ulong LocalPlayerEntityId { get; private set; }

    /// <summary>更新当前帧本地玩家实体 ID。</summary>
    internal void SetLocalPlayerEntityId(ulong entityId) => LocalPlayerEntityId = entityId;

    /// <summary>判断指定实体 ID 是否为本地玩家。</summary>
    public bool IsLocalPlayer(ulong entityId) => entityId != 0UL && entityId == LocalPlayerEntityId;

    /// <summary>模块级常驻组件数。</summary>
    public int PersistentComponentCount => _persistentCount;

    /// <summary>阶段级组件数。</summary>
    public int StageComponentCount => _stageCount;

    /// <summary>当前激活组件总数。</summary>
    public int ActiveComponentCount => _persistentCount + _stageCount;

    /// <summary>组件池扩容或满池告警回调（可选）。</summary>
    public event Action<string, int>? ComponentPoolWarning;

    /// <summary>绑定诊断日志输出。</summary>
    public void AttachLogger(IMechanicLogger? logger) => _logger = logger ?? NullMechanicLogger.Instance;

    /// <summary>当前副本声明的多攻略方案目录。</summary>
    public DutyStrategyCatalog StrategyCatalog
    {
        get
        {
            EnsureStrategiesInitialized();
            return _strategyCatalog!;
        }
    }

    /// <summary>当前生效的预烘焙攻略运行态。</summary>
    public DutyStrategyRuntime ActiveStrategy
    {
        get
        {
            EnsureStrategiesInitialized();
            return _activeStrategy;
        }
    }

    /// <summary>子类覆写以构建本副本状态机。</summary>
    protected virtual EncounterStateMachine BuildStateMachine() => EncounterStateMachine.Empty;

    /// <summary>子类覆写以声明多攻略目录。</summary>
    protected virtual DutyStrategyCatalog? BuildStrategyCatalog() => null;

    /// <summary>策略切换后的扩展钩子。</summary>
    protected virtual void OnStrategyChanged(DutyStrategyRuntime activeStrategy) { }

    /// <summary>注入宿主已加载的声明式攻略目录与标点集（未覆写 BuildStrategyCatalog 的模块自动采用）。</summary>
    public void AttachExternalStrategyCatalog(DutyStrategyCatalog? catalog, DutyWaymarksDocument? waymarks = null)
    {
        _externalStrategyCatalog = catalog;
        _externalWaymarks = waymarks;
        if (_strategiesInitialized && (_usingExternalStrategyCatalog || _strategyCatalog is null || !_strategyCatalog.HasStrategies))
            _strategiesInitialized = false;
    }

    /// <summary>应用指定副本攻略选择。</summary>
    public void ApplyStrategySelection(DutyStrategySelection? selection)
    {
        EnsureStrategiesInitialized();
        _activeStrategy = _strategyCatalog!.CreateRuntime(selection, _externalWaymarks);
        OnStrategyChanged(_activeStrategy);
    }

    /// <summary>子类覆写以注册整场战斗初始常驻/阶段组件。</summary>
    protected virtual void OnInitializeComponents() { }

    /// <summary>模块阶段切换扩展钩子。</summary>
    protected virtual void OnPhaseChanged(string oldPhaseId, string newPhaseId) { }

    /// <summary>是否允许在脱战边沿、团灭或主首领死亡时自动将动态 <see cref="CurrentBounds"/> 恢复为 <see cref="DefaultBounds"/>（默认 true）。</summary>
    protected virtual bool AutoResetArenaBoundsOutOfCombat => true;

    /// <summary>更新当前活跃场地边界。</summary>
    public void SetCurrentBounds(ArenaBoundsSpec bounds) => CurrentBounds = bounds;

    /// <summary>清空全部动态场地修改器并将 <see cref="CurrentBounds"/> 恢复为 <see cref="DefaultBounds"/>（零堆分配）。</summary>
    protected virtual void RestoreDefaultArenaBounds()
    {
        Array.Clear(_arenaModifiers, 0, _arenaModifiers.Length);
        _arenaModifierVersion++;
        CurrentBounds = DefaultBounds;
    }

    /// <summary>检查同模块内是否存在其它显式处理该技能读条的组件（供 <see cref="Voidzone"/> 避免与同 ID 读条组件重复发射预告）。</summary>
    internal virtual bool HasSiblingCastHandlerForAction(uint actionId, EncounterComponent exclude)
    {
        if (actionId == 0u)
            return false;
        for (var i = 0; i < _persistentCount; i++)
        {
            if (IsSiblingCastHandler(_persistentComponents[i], actionId, exclude))
                return true;
        }
        for (var i = 0; i < _stageCount; i++)
        {
            if (IsSiblingCastHandler(_stageComponents[i], actionId, exclude))
                return true;
        }
        return false;
    }

    private static bool IsSiblingCastHandler(EncounterComponent component, uint actionId, EncounterComponent exclude)
    {
        if (ReferenceEquals(component, exclude))
            return false;
        return component switch
        {
            SimpleAoeComponent c => c.MatchesActionId(actionId),
            SpreadFromCastComponent c => c.ActionId == actionId,
            StackWithCastComponent c => c.ActionId == actionId || c.RepeatActionId == actionId,
            LineStackComponent c => c.CastActionId == actionId,
            ChasingAoeComponent c => c.FirstActionId == actionId || c.RepeatActionId == actionId,
            ExaflareComponent c => c.FirstActionId == actionId || c.RestActionId == actionId,
            BaitAwayComponent c => c.ActionId == actionId,
            LineOfSightAoeComponent c => c.ActionId == actionId,
            CleaveComponent c => c.ActionId == actionId,
            SharedTankbusterComponent c => c.ActionId == actionId,
            WildChargeComponent c => c.ActionId == actionId,
            TwisterComponent c => c.CastActionId == actionId,
            ConcentricAoeComponent c => c.MatchesActionId(actionId),
            RotatingAoeComponent c => c.StartActionId == actionId || c.StepActionId == actionId,
            StrictStackSpreadComponent c => c.TriggerActionId == actionId,
            StackTogetherComponent c => c.ResolveActionId == actionId,
            Cleave c => c.ActionId == actionId,
            Protean c => c.ActionId == actionId,
            Knockback c => c.ActionId == actionId,
            KnockbackComponent c => c.ActionId == actionId,
            Towers c => c.ActionId == actionId,
            TowerComponent c => c.ActionId == actionId,
            _ => false
        };
    }

    /// <summary>使用默认单槽覆盖设置声明式场地修改器并立即折叠更新 <see cref="EffectiveBounds"/>。</summary>
    public void SetArenaModifier(in ArenaBoundsSpec bounds) =>
        SetArenaModifier(DefaultSingleArenaModifierId, priority: 0, ArenaModifierOp.ReplaceOuter, in bounds);

    /// <summary>清除默认单槽场地修改器并重新折叠 <see cref="EffectiveBounds"/>。</summary>
    public void ClearArenaModifier() =>
        ClearArenaModifier(DefaultSingleArenaModifierId);

    /// <summary>幂等设置或覆写声明式场地修改器，并立即按优先级折叠更新 <see cref="CurrentBounds"/>。</summary>
    public virtual void SetArenaModifier(
        ushort modifierId,
        short priority,
        ArenaModifierOp op,
        in ArenaBoundsSpec bounds,
        float requiredPlayerYBelow = float.NaN)
    {
        var slot = -1;
        for (var i = 0; i < _arenaModifiers.Length; i++)
        {
            if (_arenaModifiers[i].Active && _arenaModifiers[i].ModifierId == modifierId)
            {
                slot = i;
                break;
            }
            if (slot < 0 && !_arenaModifiers[i].Active)
                slot = i;
        }
        if (slot < 0)
            return;

        _arenaModifiers[slot] = new ModuleArenaModifierEntry
        {
            Active = true,
            ModifierId = modifierId,
            Priority = priority,
            Op = op,
            Bounds = bounds,
            RequiredPlayerYBelow = requiredPlayerYBelow
        };
        _arenaModifierVersion++;
        RefoldModuleArenaModifiers();
    }

    /// <summary>清除指定 <paramref name="modifierId"/> 对应的场地修改器并重新折叠 <see cref="CurrentBounds"/>。</summary>
    public virtual void ClearArenaModifier(ushort modifierId)
    {
        var removed = false;
        for (var i = 0; i < _arenaModifiers.Length; i++)
        {
            if (_arenaModifiers[i].Active && _arenaModifiers[i].ModifierId == modifierId)
            {
                _arenaModifiers[i] = default;
                removed = true;
            }
        }
        if (removed)
        {
            _arenaModifierVersion++;
            RefoldModuleArenaModifiers();
        }
    }

    private void RefoldModuleArenaModifiers()
    {
        var effective = DefaultBounds;
        var bestPri = int.MinValue;
        for (var i = 0; i < _arenaModifiers.Length; i++)
        {
            ref readonly var m = ref _arenaModifiers[i];
            if (!m.Active || m.Op is not (ArenaModifierOp.ReplaceOuter or ArenaModifierOp.ReplaceWithIsland))
                continue;
            if (!float.IsNaN(m.RequiredPlayerYBelow) && _lastFoldPlayerY >= m.RequiredPlayerYBelow)
                continue;
            if (m.Priority >= bestPri)
            {
                bestPri = m.Priority;
                effective = m.Bounds;
            }
        }

        // 与 ArenaCompositionSystem 保持一致：先采集基础场地挖空洞，再叠加全部活跃 AddCutout 修改器。
        Span<ArenaCutout> cutouts = stackalloc ArenaCutout[ArenaBoundsSpec.MaxCutouts];
        var cutoutCount = 0;
        if (effective.Shape == ArenaShape.CustomDiff)
        {
            if (effective.CutoutCount > 0)
            {
                var baseBuf = effective.Cutouts;
                var baseCount = Math.Min(effective.CutoutCount, (byte)ArenaBoundsSpec.MaxCutouts);
                for (var b = 0; b < baseCount && cutoutCount < ArenaBoundsSpec.MaxCutouts; b++)
                    cutouts[cutoutCount++] = baseBuf[b];
            }
            else if (effective.CutoutRadiusOrHalfWidth > 0f)
            {
                cutouts[cutoutCount++] = effective.CutoutHalfLength > 0f
                    ? ArenaCutout.Rect(effective.CutoutCenterXZ, effective.CutoutRadiusOrHalfWidth, effective.CutoutHalfLength)
                    : ArenaCutout.Circle(effective.CutoutCenterXZ, effective.CutoutRadiusOrHalfWidth);
            }
        }

        for (var i = 0; i < _arenaModifiers.Length; i++)
        {
            ref readonly var m = ref _arenaModifiers[i];
            if (!m.Active || m.Op != ArenaModifierOp.AddCutout)
                continue;
            if (!float.IsNaN(m.RequiredPlayerYBelow) && _lastFoldPlayerY >= m.RequiredPlayerYBelow)
                continue;
            if (cutoutCount >= ArenaBoundsSpec.MaxCutouts)
                break;

            if (m.Bounds.Shape == ArenaShape.CustomDiff)
            {
                if (m.Bounds.CutoutCount > 0)
                {
                    var mbuf = m.Bounds.Cutouts;
                    var mcount = Math.Min(m.Bounds.CutoutCount, (byte)ArenaBoundsSpec.MaxCutouts);
                    for (var c = 0; c < mcount && cutoutCount < ArenaBoundsSpec.MaxCutouts; c++)
                        cutouts[cutoutCount++] = mbuf[c];
                }
                else if (m.Bounds.CutoutRadiusOrHalfWidth > 0f)
                {
                    cutouts[cutoutCount++] = m.Bounds.CutoutHalfLength > 0f
                        ? ArenaCutout.Rect(m.Bounds.CutoutCenterXZ, m.Bounds.CutoutRadiusOrHalfWidth, m.Bounds.CutoutHalfLength)
                        : ArenaCutout.Circle(m.Bounds.CutoutCenterXZ, m.Bounds.CutoutRadiusOrHalfWidth);
                }
            }
            else if (m.Bounds.Shape == ArenaShape.Rect || m.Bounds.HalfLength > 0f)
            {
                cutouts[cutoutCount++] = ArenaCutout.Rect(m.Bounds.CenterXZ, m.Bounds.HalfWidthOrRadius, m.Bounds.HalfLength, m.Bounds.RotationRad);
            }
            else if (m.Bounds.Shape == ArenaShape.Circle && m.Bounds.HalfWidthOrRadius > 0f)
            {
                cutouts[cutoutCount++] = ArenaCutout.Circle(m.Bounds.CenterXZ, m.Bounds.HalfWidthOrRadius);
            }
        }

        if (cutoutCount > 0)
            effective = effective.WithCutouts(cutouts[..cutoutCount]);

        CurrentBounds = effective;
    }

    /// <summary>供 <see cref="EcsEncounterModule"/> 在事件派发期间即时接收规范化 ECS 事件的零开销虚钩子。</summary>
    protected virtual void OnEcsDispatch(in MechEvent ev) { }

    /// <summary>
    /// 激活并注册一个组件实例（按 <see cref="EncounterComponent.KeepOnPhaseChange"/> 自动归入常驻池或阶段池）。
    /// 当池满时自动扩容并触发告警；超过 <see cref="HardPoolCapacityLimit"/> 时显式记录错误并抛出异常（绝不静默丢弃）。
    /// </summary>
    public TComponent ActivateComponent<TComponent>(TComponent component, ComponentLifetime? lifetimeOverride = null)
        where TComponent : EncounterComponent
    {
        ArgumentNullException.ThrowIfNull(component);
        if (ContainsComponent(component))
            return component;

        var isPersistent = lifetimeOverride is { } lo
            ? lo == ComponentLifetime.ModulePersistent
            : component.KeepOnPhaseChange;

        if (isPersistent)
            AddToPool(ref _persistentComponents, ref _persistentCount, component, "persistent");
        else
            AddToPool(ref _stageComponents, ref _stageCount, component, "stage");

        component.IsActive = true;
        component.OnActivated();
        return component;
    }

    /// <summary>显式以模块级常驻生命周期激活组件。</summary>
    public TComponent ActivatePersistentComponent<TComponent>(TComponent component)
        where TComponent : EncounterComponent =>
        ActivateComponent(component, ComponentLifetime.ModulePersistent);

    /// <summary>显式以阶段级生命周期激活组件。</summary>
    public TComponent ActivateStageComponent<TComponent>(TComponent component)
        where TComponent : EncounterComponent =>
        ActivateComponent(component, ComponentLifetime.StageScoped);

    /// <summary>按类型激活组件（若同类型已存在则直接返回）。</summary>
    public TComponent ActivateComponent<TComponent>()
        where TComponent : EncounterComponent
    {
        var existing = FindComponent<TComponent>();
        if (existing is not null)
            return existing;

        var created = (TComponent)(Activator.CreateInstance(typeof(TComponent), this)
            ?? throw new InvalidOperationException("Failed to create EncounterComponent instance."));
        return ActivateComponent(created);
    }

    /// <summary>跨常驻池与阶段池按类型检索首个激活组件（零堆分配）。</summary>
    public TComponent? FindComponent<TComponent>()
        where TComponent : EncounterComponent
    {
        for (var i = 0; i < _persistentCount; i++)
        {
            if (_persistentComponents[i] is TComponent match)
                return match;
        }
        for (var i = 0; i < _stageCount; i++)
        {
            if (_stageComponents[i] is TComponent match)
                return match;
        }
        return null;
    }

    /// <summary>整场战斗重置（清空单局记忆、常驻池、阶段池与状态机并重新初始化）。</summary>
    public virtual void ResetRun()
    {
        ClearPool(_stageComponents, ref _stageCount);
        ClearPool(_persistentComponents, ref _persistentCount);
        Array.Clear(_arenaModifiers, 0, _arenaModifiers.Length);
        _lastFoldPlayerY = 0f;
        _observedInCombat = false;
        LocalPlayerEntityId = 0UL;
        RunState.ResetRun();
        StateMachine.Reset();
        CurrentBounds = DefaultBounds;
        EnsureStrategiesInitialized();
        OnInitializeComponents();
    }

    /// <summary>清空全部活跃组件的瞬态危险与运行缓冲（保留当前状态机阶段，并恢复动态场地边界为基准值，供非团灭脱战同步时钟纪元）。</summary>
    public virtual void ResetTransientCombatState()
    {
        _observedInCombat = false;
        for (var i = 0; i < _persistentCount; i++)
            _persistentComponents[i].Reset();
        for (var i = 0; i < _stageCount; i++)
            _stageComponents[i].Reset();
        if (AutoResetArenaBoundsOutOfCombat)
            RestoreDefaultArenaBounds();
    }

    /// <summary>每帧推进状态机与全部激活组件（零堆分配）。</summary>
    public virtual void Update(in EncounterWorldView world)
    {
        _lastFoldPlayerY = world.Player.PositionYalms.Y;
        var shouldAutoRestoreBounds = false;
        if (world.Player.InCombat)
        {
            _observedInCombat = true;
        }
        else if (_observedInCombat || world.Player.IsDead)
        {
            _observedInCombat = false;
            shouldAutoRestoreBounds = true;
        }

        if (world.HasPrimaryBoss && world.PrimaryBoss.IsDead)
            shouldAutoRestoreBounds = true;

        StateMachine.Update(this, in world);
        for (var i = 0; i < _persistentCount; i++)
            _persistentComponents[i].Update(in world);
        for (var i = 0; i < _stageCount; i++)
            _stageComponents[i].Update(in world);

        if (shouldAutoRestoreBounds && AutoResetArenaBoundsOutOfCombat)
            RestoreDefaultArenaBounds();
    }

    /// <summary>判断当前模块对应的战斗或阶段是否已完成（如多小怪全灭，供 <see cref="MultiBossEncounterScript"/> 失活阶段）。</summary>
    public virtual bool IsEncounterComplete(in EncounterWorldView world) => false;

    /// <summary>每帧向统一输出槽提交场地边界、全部组件信号与零拷贝地标标注。</summary>
    public virtual void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        var modifierVersionBeforeEmit = _arenaModifierVersion;
        sink.SetArenaBounds(EffectiveBounds);

        for (var i = 0; i < _persistentCount; i++)
        {
            _persistentComponents[i].RegisterOwnedIds(sink);
            _persistentComponents[i].Emit(in world, sink);
        }
        for (var i = 0; i < _stageCount; i++)
        {
            _stageComponents[i].RegisterOwnedIds(sink);
            _stageComponents[i].Emit(in world, sink);
        }
        if (_arenaModifierVersion != modifierVersionBeforeEmit)
            sink.SetArenaBounds(EffectiveBounds);

        var spatials = RunState.AllSpatials;
        for (var i = 0; i < spatials.Length; i++)
        {
            ref readonly var marker = ref spatials[i];
            if (!marker.ExposeToRadar)
                continue;
            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = unchecked((uint)marker.TagHash) ^ (uint)marker.SpawnOrder,
                Kind = RadarMarkerKind.Landmark,
                PosXZ = marker.PosXZ,
                RadiusYalms = 1.5f,
                Label = marker.RadarLabel
            });
        }
    }

    /// <summary>转阶段通知：仅卸载阶段池组件，模块级常驻池组件保持存活并接收阶段切换回调。</summary>
    internal void NotifyPhaseChanged(string oldPhaseId, string newPhaseId)
    {
        ClearPool(_stageComponents, ref _stageCount, callReset: false);
        for (var i = 0; i < _persistentCount; i++)
            _persistentComponents[i].OnPhaseChanged(oldPhaseId, newPhaseId);
        OnPhaseChanged(oldPhaseId, newPhaseId);
    }

    private void EnsureStrategiesInitialized()
    {
        if (_strategiesInitialized)
            return;
        _strategiesInitialized = true;
        var built = BuildStrategyCatalog();
        if (built is { HasStrategies: true })
        {
            _strategyCatalog = built;
            _usingExternalStrategyCatalog = false;
        }
        else if (_externalStrategyCatalog is not null)
        {
            _strategyCatalog = _externalStrategyCatalog;
            _usingExternalStrategyCatalog = true;
        }
        else
        {
            _strategyCatalog = built ?? DutyStrategyCatalog.Empty;
            _usingExternalStrategyCatalog = false;
        }
        _activeStrategy = _strategyCatalog.HasStrategies
            ? _strategyCatalog.CreateRuntime(null, _externalWaymarks)
            : DutyStrategyRuntime.Default;
    }

    private bool ContainsComponent(EncounterComponent component)
    {
        for (var i = 0; i < _persistentCount; i++)
        {
            if (ReferenceEquals(_persistentComponents[i], component))
                return true;
        }
        for (var i = 0; i < _stageCount; i++)
        {
            if (ReferenceEquals(_stageComponents[i], component))
                return true;
        }
        return false;
    }

    private void AddToPool(ref EncounterComponent[] pool, ref int count, EncounterComponent component, string poolName)
    {
        if (count >= pool.Length)
        {
            if (pool.Length >= HardPoolCapacityLimit)
            {
                var errMsg = $"[Mechanics] Component pool '{poolName}' hit hard limit ({HardPoolCapacityLimit}) while activating {component.GetType().Name}.";
                _logger.Log(MechanicLogLevel.Error, errMsg);
                ComponentPoolWarning?.Invoke(poolName, pool.Length);
                throw new InvalidOperationException(errMsg);
            }

            var nextCapacity = Math.Min(pool.Length * 2, HardPoolCapacityLimit);
            Array.Resize(ref pool, nextCapacity);
            var warnMsg = $"[Mechanics] Component pool '{poolName}' grew to {nextCapacity} while activating {component.GetType().Name}.";
            _logger.Log(MechanicLogLevel.Warning, warnMsg);
            ComponentPoolWarning?.Invoke(poolName, nextCapacity);
        }

        pool[count++] = component;
    }

    private static void ClearPool(EncounterComponent[] pool, ref int count, bool callReset = true)
    {
        for (var i = count - 1; i >= 0; i--)
        {
            var comp = pool[i];
            comp.IsActive = false;
            comp.OnDeactivated();
            if (callReset)
                comp.Reset();
            pool[i] = null!;
        }
        count = 0;
    }

    // ─────────────────────────── 24 类事件零分配派发 ───────────────────────────

    /// <summary>派发实体生成事件。</summary>
    public void DispatchActorCreated(in EncounterActor actor, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.ActorCreated, TimeSec = nowSec, SourceEntityId = actor.EntityId, Id = actor.DataId, PosXZ = actor.PosXZ, HasPos = true, FacingRad = actor.FacingRad });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorCreated(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorCreated(in actor, nowSec);
    }

    /// <summary>派发实体销毁事件。</summary>
    public void DispatchActorDestroyed(in EncounterActor actor, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.ActorDestroyed, TimeSec = nowSec, SourceEntityId = actor.EntityId, Id = actor.DataId });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorDestroyed(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorDestroyed(in actor, nowSec);
    }

    /// <summary>派发实体死亡事件。</summary>
    public void DispatchActorDeath(in EncounterActor actor, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.ActorDeath, TimeSec = nowSec, SourceEntityId = actor.EntityId, Id = actor.DataId });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorDeath(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorDeath(in actor, nowSec);
    }

    /// <summary>派发实体可选中事件。</summary>
    public void DispatchActorTargetable(in EncounterActor actor, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorTargetable(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorTargetable(in actor, nowSec);
    }

    /// <summary>派发实体不可选中事件。</summary>
    public void DispatchActorUntargetable(in EncounterActor actor, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorUntargetable(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorUntargetable(in actor, nowSec);
    }

    /// <summary>派发实体渲染标志变化事件。</summary>
    public void DispatchActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorRenderFlagsChanged(in actor, oldFlags, newFlags, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorRenderFlagsChanged(in actor, oldFlags, newFlags, nowSec);
    }

    /// <summary>派发状态获得事件。</summary>
    public void DispatchStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.StatusGain, TimeSec = nowSec, SourceEntityId = status.SourceEntityId, TargetEntityId = actor.EntityId, Id = status.StatusId, EndSec = status.RemainingSec > 0f ? nowSec + MathF.Max(0.5f, status.RemainingSec) : float.PositiveInfinity });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnStatusGain(in actor, in status, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnStatusGain(in actor, in status, nowSec);
    }

    /// <summary>派发状态失去事件。</summary>
    public void DispatchStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.StatusLose, TimeSec = nowSec, SourceEntityId = status.SourceEntityId, TargetEntityId = actor.EntityId, Id = status.StatusId });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnStatusLose(in actor, in status, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnStatusLose(in actor, in status, nowSec);
    }

    /// <summary>派发连线建立事件。</summary>
    public void DispatchTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.Tethered, TimeSec = nowSec, SourceEntityId = source.EntityId, TargetEntityId = tether.TargetEntityId, Id = tether.TetherId });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnTethered(in source, in tether, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnTethered(in source, in tether, nowSec);
    }

    /// <summary>派发连线断开事件。</summary>
    public void DispatchUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.Untethered, TimeSec = nowSec, SourceEntityId = source.EntityId, TargetEntityId = tether.TargetEntityId, Id = tether.TetherId });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnUntethered(in source, in tether, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnUntethered(in source, in tether, nowSec);
    }

    /// <summary>派发咏唱开始事件。</summary>
    public void DispatchCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.CastStarted, TimeSec = nowSec, SourceEntityId = caster.EntityId, TargetEntityId = cast.TargetEntityId, Id = cast.ActionId, PosXZ = cast.LocationXZ, HasPos = cast.HasLocation, SourcePosXZ = caster.PosXZ, HasSourcePos = true, FacingRad = cast.RotationRad, EndSec = cast.EndSec });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnCastStarted(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnCastStarted(in caster, in cast, nowSec);
    }

    /// <summary>派发咏唱结束事件。</summary>
    public void DispatchCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.CastFinished, TimeSec = nowSec, SourceEntityId = caster.EntityId, TargetEntityId = cast.TargetEntityId, Id = cast.ActionId, PosXZ = cast.LocationXZ, HasPos = cast.HasLocation, FacingRad = cast.RotationRad });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnCastFinished(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnCastFinished(in caster, in cast, nowSec);
    }

    /// <summary>派发咏唱打断/取消事件。</summary>
    public void DispatchCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.CastInterrupted, TimeSec = nowSec, SourceEntityId = caster.EntityId, TargetEntityId = cast.TargetEntityId, Id = cast.ActionId, PosXZ = cast.LocationXZ, HasPos = cast.HasLocation, FacingRad = cast.RotationRad });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnCastCancelled(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnCastCancelled(in caster, in cast, nowSec);
    }

    /// <summary>派发战果结算事件。</summary>
    public void DispatchEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.EventCast, TimeSec = nowSec, SourceEntityId = caster.EntityId, TargetEntityId = cast.TargetEntityId, Id = cast.ActionId, PosXZ = cast.LocationXZ, HasPos = cast.HasLocation, FacingRad = cast.RotationRad });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnEventCast(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnEventCast(in caster, in cast, nowSec);
    }

    /// <summary>派发头顶标点事件。</summary>
    public void DispatchEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.EventIcon, TimeSec = nowSec, SourceEntityId = actor.EntityId, TargetEntityId = targetEntityId, Id = iconId, PosXZ = actor.PosXZ, HasPos = true });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnEventIcon(in actor, iconId, targetEntityId, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnEventIcon(in actor, iconId, targetEntityId, nowSec);
    }

    /// <summary>派发特效事件。</summary>
    public void DispatchEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnEventVfx(in actor, vfxId, targetEntityId, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnEventVfx(in actor, vfxId, targetEntityId, nowSec);
    }

    /// <summary>派发事件对象状态事件。</summary>
    public void DispatchActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorEState(in actor, state, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorEState(in actor, state, nowSec);
    }

    /// <summary>派发事件对象动画事件。</summary>
    public void DispatchActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorEAnim(in actor, param1, param2, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorEAnim(in actor, param1, param2, nowSec);
    }

    /// <summary>派发播放动作时间轴事件。</summary>
    public void DispatchActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorPlayActionTimeline(in actor, timelineId, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorPlayActionTimeline(in actor, timelineId, nowSec);
    }

    /// <summary>派发同步动作时间轴事件。</summary>
    public void DispatchActorPlayActionTimelineSync(in EncounterActor actor, ushort timelineId, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorPlayActionTimelineSync(in actor, timelineId, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorPlayActionTimelineSync(in actor, timelineId, nowSec);
    }

    /// <summary>派发 NPC 喊话事件。</summary>
    public void DispatchActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorNpcYell(in actor, yellId, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorNpcYell(in actor, yellId, nowSec);
    }

    /// <summary>派发模型状态变化事件。</summary>
    public void DispatchActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorModelStateChanged(in actor, oldState, newState, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorModelStateChanged(in actor, oldState, newState, nowSec);
    }

    /// <summary>派发事件状态字节变化事件。</summary>
    public void DispatchActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorEventStateChanged(in actor, oldState, newState, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorEventStateChanged(in actor, oldState, newState, nowSec);
    }

    /// <summary>派发场地机关变化事件。</summary>
    public void DispatchMapEffect(in MapEffectEvent mapEffect)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.MapEffect, TimeSec = mapEffect.ObservedAtSec, Id = mapEffect.Index, AuxParam = mapEffect.State });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnMapEffect(in mapEffect);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnMapEffect(in mapEffect);
    }

    /// <summary>派发旧式场地机关变化事件。</summary>
    public void DispatchLegacyMapEffect(byte sequence, byte param, ReadOnlySpan<byte> data, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnLegacyMapEffect(sequence, param, data, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnLegacyMapEffect(sequence, param, data, nowSec);
    }

    /// <summary>派发副本导演更新事件。</summary>
    public void DispatchDirectorUpdate(in DirectorUpdateEvent directorUpdate)
    {
        OnEcsDispatch(new MechEvent { Kind = MechEventKind.DirectorUpdate, TimeSec = directorUpdate.ObservedAtSec, Id = directorUpdate.UpdateId, AuxParam = directorUpdate.Param1, AuxParam2 = directorUpdate.Param2 });
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnDirectorUpdate(in directorUpdate);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnDirectorUpdate(in directorUpdate);
    }

    /// <summary>派发系统日志消息事件。</summary>
    public void DispatchSystemLogMessage(uint messageId, uint param1, uint param2, uint param3, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnSystemLogMessage(messageId, param1, param2, param3, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnSystemLogMessage(messageId, param1, param2, param3, nowSec);
    }
}
