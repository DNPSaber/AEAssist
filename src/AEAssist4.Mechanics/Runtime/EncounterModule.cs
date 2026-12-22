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
    private DutyStrategyRuntime _activeStrategy = DutyStrategyRuntime.Default;
    private bool _strategiesInitialized;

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

    /// <summary>当前生效场地边界。</summary>
    public ArenaBoundsSpec CurrentBounds { get; protected set; }

    /// <summary>当前活跃阶段 ID。</summary>
    public string CurrentPhaseId => StateMachine.CurrentPhaseId;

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

    /// <summary>应用指定副本攻略选择。</summary>
    public void ApplyStrategySelection(DutyStrategySelection? selection)
    {
        EnsureStrategiesInitialized();
        _activeStrategy = _strategyCatalog!.CreateRuntime(selection);
        OnStrategyChanged(_activeStrategy);
    }

    /// <summary>子类覆写以注册整场战斗初始常驻/阶段组件。</summary>
    protected virtual void OnInitializeComponents() { }

    /// <summary>模块阶段切换扩展钩子。</summary>
    protected virtual void OnPhaseChanged(string oldPhaseId, string newPhaseId) { }

    /// <summary>更新当前活跃场地边界。</summary>
    public void SetCurrentBounds(ArenaBoundsSpec bounds) => CurrentBounds = bounds;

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

    /// <summary>停用并移除指定类型的首个激活组件。</summary>
    public bool DeactivateComponent<TComponent>()
        where TComponent : EncounterComponent =>
        RemoveFirstMatching<TComponent>(_stageComponents, ref _stageCount) ||
        RemoveFirstMatching<TComponent>(_persistentComponents, ref _persistentCount);

    /// <summary>停用并移除指定组件实例。</summary>
    public bool DeactivateComponent(EncounterComponent component)
    {
        if (component is null)
            return false;
        return RemoveExact(_stageComponents, ref _stageCount, component) ||
               RemoveExact(_persistentComponents, ref _persistentCount, component);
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
        RunState.ResetRun();
        StateMachine.Reset();
        CurrentBounds = DefaultBounds;
        EnsureStrategiesInitialized();
        OnInitializeComponents();
    }

    /// <summary>每帧推进状态机与全部激活组件（零堆分配）。</summary>
    public virtual void Update(in EncounterWorldView world)
    {
        StateMachine.Update(this, in world);
        for (var i = 0; i < _persistentCount; i++)
            _persistentComponents[i].Update(in world);
        for (var i = 0; i < _stageCount; i++)
            _stageComponents[i].Update(in world);
    }

    /// <summary>每帧向统一输出槽提交场地边界、全部组件信号与零拷贝地标标注。</summary>
    public virtual void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        sink.SetArenaBounds(CurrentBounds);

        for (var i = 0; i < _persistentCount; i++)
            _persistentComponents[i].Emit(in world, sink);
        for (var i = 0; i < _stageCount; i++)
            _stageComponents[i].Emit(in world, sink);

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
        _strategyCatalog = BuildStrategyCatalog() ?? DutyStrategyCatalog.Empty;
        _activeStrategy = _strategyCatalog.HasStrategies
            ? _strategyCatalog.CreateRuntime(null)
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

    private static bool RemoveFirstMatching<TComponent>(EncounterComponent[] pool, ref int count)
        where TComponent : EncounterComponent
    {
        for (var i = 0; i < count; i++)
        {
            if (pool[i] is TComponent)
            {
                RemoveAt(pool, ref count, i);
                return true;
            }
        }
        return false;
    }

    private static bool RemoveExact(EncounterComponent[] pool, ref int count, EncounterComponent component)
    {
        for (var i = 0; i < count; i++)
        {
            if (ReferenceEquals(pool[i], component))
            {
                RemoveAt(pool, ref count, i);
                return true;
            }
        }
        return false;
    }

    private static void RemoveAt(EncounterComponent[] pool, ref int count, int index)
    {
        var comp = pool[index];
        var remaining = count - index - 1;
        if (remaining > 0)
            Array.Copy(pool, index + 1, pool, index, remaining);
        pool[--count] = null!;
        comp.IsActive = false;
        comp.OnDeactivated();
    }

    // ─────────────────────────── 24 类事件零分配派发 ───────────────────────────

    /// <summary>派发实体生成事件。</summary>
    public void DispatchActorCreated(in EncounterActor actor, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorCreated(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorCreated(in actor, nowSec);
    }

    /// <summary>派发实体销毁事件。</summary>
    public void DispatchActorDestroyed(in EncounterActor actor, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnActorDestroyed(in actor, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnActorDestroyed(in actor, nowSec);
    }

    /// <summary>派发实体死亡事件。</summary>
    public void DispatchActorDeath(in EncounterActor actor, float nowSec)
    {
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
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnStatusGain(in actor, in status, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnStatusGain(in actor, in status, nowSec);
    }

    /// <summary>派发状态失去事件。</summary>
    public void DispatchStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnStatusLose(in actor, in status, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnStatusLose(in actor, in status, nowSec);
    }

    /// <summary>派发连线建立事件。</summary>
    public void DispatchTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnTethered(in source, in tether, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnTethered(in source, in tether, nowSec);
    }

    /// <summary>派发连线断开事件。</summary>
    public void DispatchUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnUntethered(in source, in tether, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnUntethered(in source, in tether, nowSec);
    }

    /// <summary>派发咏唱开始事件。</summary>
    public void DispatchCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnCastStarted(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnCastStarted(in caster, in cast, nowSec);
    }

    /// <summary>派发咏唱结束事件。</summary>
    public void DispatchCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnCastFinished(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnCastFinished(in caster, in cast, nowSec);
    }

    /// <summary>派发战果结算事件。</summary>
    public void DispatchEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnEventCast(in caster, in cast, nowSec);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnEventCast(in caster, in cast, nowSec);
    }

    /// <summary>派发头顶标点事件。</summary>
    public void DispatchEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
    {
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
        for (var i = 0; i < _persistentCount; i++) _persistentComponents[i].OnDirectorUpdate(in directorUpdate);
        for (var i = 0; i < _stageCount; i++) _stageComponents[i].OnDirectorUpdate(in directorUpdate);
    }
}
