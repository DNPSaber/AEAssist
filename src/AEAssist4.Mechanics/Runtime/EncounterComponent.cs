namespace AEAssist4.Mechanics;

/// <summary>
/// 机制组件生命周期分类：明确区分模块级常驻组件与阶段级组件，根除转阶段误清常驻模块的问题。
/// </summary>
public enum ComponentLifetime : byte
{
    /// <summary>阶段级组件：转阶段时自动停用并从活跃阶段池移除。</summary>
    StageScoped = 0,
    /// <summary>模块级常驻组件：跨阶段永久保留（仅在整场战斗 ResetRun 时清理）。</summary>
    ModulePersistent = 1
}

/// <summary>
/// 副本机制组件抽象基类，支持 24 类战斗事件回调与明确生命周期。
/// </summary>
public abstract class EncounterComponent
{
    /// <summary>构造绑定至指定副本模块的机制组件。</summary>
    protected EncounterComponent(EncounterModule module)
    {
        Module = module ?? throw new ArgumentNullException(nameof(module));
    }

    /// <summary>所属副本模块。</summary>
    protected EncounterModule Module { get; }

    /// <summary>当前战斗私有跨阶段运行态记忆。</summary>
    protected EncounterRunState RunState => Module.RunState;

    /// <summary>当前帧本地玩家实体 ID。</summary>
    protected ulong LocalPlayerEntityId => Module.LocalPlayerEntityId;

    /// <summary>判断指定实体 ID 是否为本地玩家。</summary>
    protected bool IsLocalPlayer(ulong entityId) => Module.IsLocalPlayer(entityId);

    /// <summary>
    /// 组件生命周期分类（默认为 <see cref="ComponentLifetime.StageScoped"/>；
    /// 跨阶段追踪/常驻提示组件覆写为 <see cref="ComponentLifetime.ModulePersistent"/>）。
    /// </summary>
    public virtual ComponentLifetime Lifetime => ComponentLifetime.StageScoped;

    /// <summary>兼容属性：转阶段时是否保留本组件（等价于 <see cref="Lifetime"/> == <see cref="ComponentLifetime.ModulePersistent"/>）。</summary>
    public virtual bool KeepOnPhaseChange => Lifetime == ComponentLifetime.ModulePersistent;

    /// <summary>当前组件是否处于激活状态。</summary>
    public bool IsActive { get; internal set; }

    /// <summary>组件被激活加入模块时调用。</summary>
    public virtual void OnActivated() { }
    /// <summary>组件被停用移出模块时调用。</summary>
    public virtual void OnDeactivated() { }
    /// <summary>模块阶段切换且本组件继续存活时调用。</summary>
    public virtual void OnPhaseChanged(string oldPhaseId, string newPhaseId) { }
    /// <summary>整场战斗重置时清空组件内部状态。</summary>
    public virtual void Reset() { }

    /// <summary>1. 场内实体生成。</summary>
    public virtual void OnActorCreated(in EncounterActor actor, float nowSec) { }
    /// <summary>2. 场内实体销毁。</summary>
    public virtual void OnActorDestroyed(in EncounterActor actor, float nowSec) { }
    /// <summary>3. 场内实体死亡。</summary>
    public virtual void OnActorDeath(in EncounterActor actor, float nowSec) { }
    /// <summary>4. 实体变为可选中。</summary>
    public virtual void OnActorTargetable(in EncounterActor actor, float nowSec) { }
    /// <summary>5. 实体变为不可选中。</summary>
    public virtual void OnActorUntargetable(in EncounterActor actor, float nowSec) { }
    /// <summary>6. 实体渲染标志变化。</summary>
    public virtual void OnActorRenderFlagsChanged(in EncounterActor actor, uint oldFlags, uint newFlags, float nowSec) { }
    /// <summary>7. 实体获得状态。</summary>
    public virtual void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec) { }
    /// <summary>8. 实体失去状态。</summary>
    public virtual void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec) { }
    /// <summary>9. 实体建立连线。</summary>
    public virtual void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) { }
    /// <summary>10. 实体断开连线。</summary>
    public virtual void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec) { }
    /// <summary>11. 实体开始咏唱。</summary>
    public virtual void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { }
    /// <summary>12. 实体咏唱结束。</summary>
    public virtual void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { }
    /// <summary>12b. 实体咏唱被打断或取消。</summary>
    public virtual void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { }
    /// <summary>13. 技能战果结算。</summary>
    public virtual void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) { }
    /// <summary>14. 头顶标点。<paramref name="actor"/> 为包源实体（可能为首领/小怪），<paramref name="targetEntityId"/> 为权威被点名目标 ID；按目标取槽位须解析 <paramref name="targetEntityId"/>。</summary>
    public virtual void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) { }
    /// <summary>15. 特效事件。</summary>
    public virtual void OnEventVfx(in EncounterActor actor, uint vfxId, ulong targetEntityId, float nowSec) { }
    /// <summary>16. 事件对象状态变化。</summary>
    public virtual void OnActorEState(in EncounterActor actor, ushort state, float nowSec) { }
    /// <summary>17. 事件对象动画变化。</summary>
    public virtual void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec) { }
    /// <summary>18. 动作时间轴事件。</summary>
    public virtual void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec) { }
    /// <summary>18b. 同步动作时间轴事件。</summary>
    public virtual void OnActorPlayActionTimelineSync(in EncounterActor actor, ushort timelineId, float nowSec) { }
    /// <summary>19. NPC 喊话事件。</summary>
    public virtual void OnActorNpcYell(in EncounterActor actor, ushort yellId, float nowSec) { }
    /// <summary>20. 模型状态变化。</summary>
    public virtual void OnActorModelStateChanged(in EncounterActor actor, ushort oldState, ushort newState, float nowSec) { }
    /// <summary>21. 事件状态字节变化。</summary>
    public virtual void OnActorEventStateChanged(in EncounterActor actor, byte oldState, byte newState, float nowSec) { }
    /// <summary>22. 场地机关变化。</summary>
    public virtual void OnMapEffect(in MapEffectEvent mapEffect) { }
    /// <summary>23. 旧式场地机关变化。</summary>
    public virtual void OnLegacyMapEffect(byte sequence, byte param, ReadOnlySpan<byte> data, float nowSec) { }
    /// <summary>24. 副本导演状态更新。</summary>
    public virtual void OnDirectorUpdate(in DirectorUpdateEvent directorUpdate) { }
    /// <summary>25. 系统日志消息事件。</summary>
    public virtual void OnSystemLogMessage(uint messageId, uint param1, uint param2, uint param3, float nowSec) { }

    /// <summary>每帧更新内部状态（零堆分配）。</summary>
    public virtual void Update(in EncounterWorldView world) { }
    /// <summary>注册本组件接管的 ActionId / HeadmarkerId（由 <see cref="EncounterModule.Emit"/> 自动调用，零堆分配）。</summary>
    public virtual void RegisterOwnedIds(IMechanicSink sink) { }
    /// <summary>向统一机制槽提交本帧信号（零堆分配）。</summary>
    public virtual void Emit(in EncounterWorldView world, IMechanicSink sink) { }
}
