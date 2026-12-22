namespace AEAssist4.Mechanics;

/// <summary>小怪转火优先级（AddsPriority）组件。</summary>
public sealed class AddsPriority : EncounterComponent
{
    /// <summary>最大追踪小怪种类数。</summary>
    public const int MaxTrackedDataIds = 8;

    private readonly uint[] _dataIds = new uint[MaxTrackedDataIds];
    private readonly int[] _priorities = new int[MaxTrackedDataIds];
    private int _trackedCount;

    /// <summary>构造小怪转火优先级组件。</summary>
    public AddsPriority(EncounterModule module, uint primaryAddDataId = 0u, int priority = 80) : base(module)
    {
        if (primaryAddDataId != 0u) AddTrackedDataId(primaryAddDataId, priority);
    }

    /// <summary>注册优先转火小怪 DataId。</summary>
    public bool AddTrackedDataId(uint dataId, int priority = 80)
    {
        if (dataId == 0u || _trackedCount >= MaxTrackedDataIds) return false;
        _dataIds[_trackedCount] = dataId;
        _priorities[_trackedCount] = priority;
        _trackedCount++;
        return true;
    }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            if (actor.IsDead || !actor.IsTargetable || !actor.IsHostile) continue;
            for (var k = 0; k < _trackedCount; k++)
            {
                if (actor.DataId != _dataIds[k]) continue;
                sink.SubmitPriorityTarget(new PriorityTargetSpec
                {
                    EntityId = actor.EntityId, DataId = actor.DataId,
                    Kind = PriorityTargetKind.FocusAdd, Priority = _priorities[k], ReasonCode = "focus_add"
                });
                break;
            }
        }
    }
}

/// <summary>可康复负面状态（CleansableDebuff）组件。</summary>
public sealed class CleansableDebuff : EncounterComponent
{
    /// <summary>构造可康复负面状态组件。</summary>
    public CleansableDebuff(EncounterModule module, uint statusId, byte severity = 4) : base(module)
    {
        StatusId = statusId;
        Severity = severity;
    }

    /// <summary>目标 StatusId（0 表示任意可驱散负面状态）。</summary>
    public uint StatusId { get; }
    /// <summary>严重度。</summary>
    public byte Severity { get; }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        var affected = PartyBitMask.Empty;
        var earliestEnd = float.MaxValue;
        for (var i = 0; i < world.Statuses.Length; i++)
        {
            var st = world.Statuses[i];
            var match = StatusId != 0u ? st.StatusId == StatusId : st.CanDispel;
            if (!match || !world.TryFindPartySlot(st.TargetEntityId, out var slot)) continue;
            affected = affected.With(slot);
            var endSec = world.NowSec + st.RemainingSec;
            if (endSec < earliestEnd) earliestEnd = endSec;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Cleanse, SourceEntityId = st.SourceEntityId, TargetEntityId = st.TargetEntityId,
                TargetPartyMask = PartyBitMask.FromSlot(slot), ActionOrStatusId = st.StatusId,
                TriggerAtSec = endSec, Severity = Severity, HintCode = "cleanse_debuff"
            });
        }
        if (!affected.IsEmpty)
        {
            sink.SubmitDebuffWave(new DebuffWaveSpec { WaveId = 8100u ^ StatusId, StatusId = StatusId, AffectedPartyMask = affected, ResolveAtSec = earliestEnd, CleanseRequired = true });
        }
    }
}

/// <summary>驱散敌方增益（DispelHint）组件。</summary>
public sealed class DispelHint : EncounterComponent
{
    /// <summary>构造驱散敌方增益组件。</summary>
    public DispelHint(EncounterModule module, uint buffStatusId, byte severity = 3) : base(module)
    {
        BuffStatusId = buffStatusId;
        Severity = severity;
    }

    /// <summary>敌方增益状态 ID。</summary>
    public uint BuffStatusId { get; }
    /// <summary>严重度。</summary>
    public byte Severity { get; }

    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        for (var i = 0; i < world.Statuses.Length; i++)
        {
            var st = world.Statuses[i];
            if (st.StatusId != BuffStatusId || !world.TryFindActor(st.TargetEntityId, out var target) || !target.IsHostile)
                continue;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Dispel, SourceEntityId = target.EntityId, TargetEntityId = target.EntityId,
                ActionOrStatusId = BuffStatusId, TriggerAtSec = world.NowSec + st.RemainingSec, Severity = Severity, HintCode = "dispel_buff"
            });
            sink.SubmitPriorityTarget(new PriorityTargetSpec
            {
                EntityId = target.EntityId, DataId = target.DataId, Kind = PriorityTargetKind.Dispel, Priority = 90, ReasonCode = "dispel_buff"
            });
        }
    }
}

/// <summary>不可规避全屏/团血伤害（UnavoidableDamage）组件。</summary>
public sealed class UnavoidableDamage : EncounterComponent
{
    private bool _active;
    private ulong _sourceEntityId;
    private float _endSec;

    /// <summary>构造全屏伤害组件。</summary>
    public UnavoidableDamage(EncounterModule module, uint actionId, byte severity = 4, string hintCode = "raidwide") : base(module)
    {
        ActionId = actionId;
        Severity = severity;
        HintCode = hintCode ?? "raidwide";
    }

    /// <summary>动作 ID。</summary>
    public uint ActionId { get; }
    /// <summary>严重度。</summary>
    public byte Severity { get; }
    /// <summary>ASCII 提示编码。</summary>
    public string HintCode { get; }

    /// <inheritdoc />
    public override void Reset() => _active = false;
    /// <inheritdoc />
    public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId != ActionId) return;
        _active = true; _sourceEntityId = caster.EntityId; _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
    }
    /// <inheritdoc />
    public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
    {
        if (cast.ActionId == ActionId) _active = false;
    }
    /// <inheritdoc />
    public override void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        if (!_active) return;
        sink.SubmitCombatHint(new CombatHintSpec
        {
            Kind = CombatHintKind.Raidwide, SourceEntityId = _sourceEntityId, TargetPartyMask = PartyBitMask.All8,
            ActionOrStatusId = ActionId, TriggerAtSec = _endSec, Severity = Severity, HintCode = HintCode
        });
    }
}

/// <summary>跨阶段持久物件追踪器（常驻生命周期 <see cref="ComponentLifetime.ModulePersistent"/>）。</summary>
public sealed class PersistentObjectTracker : EncounterComponent
{
    private static readonly string[] DefaultLabels =
    [
        "OBJ-1", "OBJ-2", "OBJ-3", "OBJ-4", "OBJ-5", "OBJ-6", "OBJ-7", "OBJ-8",
        "OBJ-9", "OBJ-10", "OBJ-11", "OBJ-12", "OBJ-13", "OBJ-14", "OBJ-15", "OBJ-16"
    ];

    private readonly string[] _radarLabels;
    private int _seenCount;

    /// <summary>构造跨阶段持久物件追踪器。</summary>
    public PersistentObjectTracker(EncounterModule module, uint trackedDataId, string spatialTag,
        bool exposeToRadar = true, string[]? customRadarLabels = null, bool removeOnDestroy = false,
        bool updatePositionEveryFrame = false) : base(module)
    {
        TrackedDataId = trackedDataId;
        SpatialTag = string.IsNullOrWhiteSpace(spatialTag) ? "persistent_object" : spatialTag;
        ExposeToRadar = exposeToRadar;
        _radarLabels = customRadarLabels is { Length: > 0 } ? customRadarLabels : DefaultLabels;
        RemoveOnDestroy = removeOnDestroy;
        UpdatePositionEveryFrame = updatePositionEveryFrame;
    }

    /// <summary>追踪实体 DataId。</summary>
    public uint TrackedDataId { get; }
    /// <summary>空间地标标签。</summary>
    public string SpatialTag { get; }
    /// <summary>是否暴露给雷达。</summary>
    public bool ExposeToRadar { get; }
    /// <summary>销毁时是否移除。</summary>
    public bool RemoveOnDestroy { get; }
    /// <summary>是否每帧刷新坐标。</summary>
    public bool UpdatePositionEveryFrame { get; }
    /// <summary>累计转阶段次数。</summary>
    public int PhaseChangeCount { get; private set; }
    /// <inheritdoc />
    public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

    /// <inheritdoc />
    public override void Reset() { _seenCount = 0; PhaseChangeCount = 0; }
    /// <inheritdoc />
    public override void OnPhaseChanged(string oldPhaseId, string newPhaseId) => PhaseChangeCount++;
    /// <inheritdoc />
    public override void OnActorCreated(in EncounterActor actor, float nowSec)
    {
        if (actor.DataId == TrackedDataId) RecordOrUpdate(in actor, Module.CurrentPhaseId, nowSec);
    }
    /// <inheritdoc />
    public override void OnActorEState(in EncounterActor actor, ushort state, float nowSec)
    {
        if (actor.DataId == TrackedDataId) RecordOrUpdate(in actor, Module.CurrentPhaseId, nowSec, flags: state);
    }
    /// <inheritdoc />
    public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
    {
        if (RemoveOnDestroy && actor.DataId == TrackedDataId) RunState.RemoveSpatialByEntity(actor.EntityId);
    }
    /// <inheritdoc />
    public override void Update(in EncounterWorldView world)
    {
        for (var i = 0; i < world.Actors.Length; i++)
        {
            var actor = world.Actors[i];
            if (actor.DataId != TrackedDataId) continue;
            if (!RunState.TryGetSpatialByEntity(actor.EntityId, out _) || UpdatePositionEveryFrame)
                RecordOrUpdate(in actor, world.PhaseId, world.NowSec);
        }
    }

    private void RecordOrUpdate(in EncounterActor actor, string phaseId, float nowSec, uint flags = 0u)
    {
        string? label = null;
        if (!RunState.TryGetSpatialByEntity(actor.EntityId, out _))
        {
            label = _radarLabels[_seenCount < _radarLabels.Length ? _seenCount : _radarLabels.Length - 1];
            _seenCount++;
        }
        RunState.UpsertSpatialByEntity(SpatialTag, actor.EntityId, actor.DataId, actor.PosXZ, actor.FacingRad,
            phaseId, nowSec, flags, ExposeToRadar, label);
    }
}
