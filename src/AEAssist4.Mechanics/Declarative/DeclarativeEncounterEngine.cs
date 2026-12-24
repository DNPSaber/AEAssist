using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>
/// 纯 JSON 声明式机制执行引擎：预编译扁平规则索引与定长活跃槽位，稳态帧更新与派发严格零堆分配，
/// 输出至统一 <see cref="IMechanicSink"/>（完整涵盖全屏/死刑/驱散提示、优先目标、真实 Polygon 与定向击退）。
/// </summary>
public sealed class DeclarativeEncounterEngine
{
    /// <summary>最大并发活跃声明式效果数。</summary>
    public const int MaxActiveEffects = 64;

    /// <summary>单帧最大实时追踪地面/移动残留区域数。</summary>
    public const int MaxLiveVoidzones = 32;

    /// <summary>单帧最大实时追踪优先转火目标数。</summary>
    public const int MaxLivePriorityTargets = 8;

    private const float VoidzoneDedupDistSqYalms = 2.25f;

    private struct ActiveEffect
    {
        public int RuleIndex;
        public uint NumericId;
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public Vector2 OriginXZ;
        public bool HasOrigin;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
        public bool IsLingering;
        public bool IsDelayed;
        public bool IsActive;
    }

    private struct LiveVoidzone
    {
        public int RuleIndex;
        public uint DataId;
        public uint NumericId;
        public Vector2 OriginXZ;
        public float RadiusYalms;
        public float DangerWeight;
        public PartyBitMask TargetPartyMask;
    }

    private readonly struct CompiledArenaChange
    {
        public required uint MapEffectId { get; init; }
        public required uint? MapEffectSubId { get; init; }
        public required ArenaBoundsSpec Arena { get; init; }
    }

    private readonly struct CompiledStateBinding
    {
        public required TraversalStateMask State { get; init; }
        public required uint StatusId { get; init; }
    }

    private struct CompiledIsland
    {
        public byte IslandId;
        public ArenaBoundsSpec Bounds;
        public float ElevationY;
        public float ElevationToleranceY;
        public bool InitiallyWalkable;
        public bool IsWalkableNow;
        public uint ToggleMapEffectId;
        public uint? ToggleMapEffectSubId;
        public uint EnableState;
        public uint DisableState;
    }

    private readonly struct CompiledDynamicAffordance
    {
        public required AffordanceDef Def { get; init; }
        public required uint NumericId { get; init; }
    }

    private readonly DutyMechanicsDocument _document;
    private readonly CompiledRule[] _rules;
    private readonly int[] _liveVoidzoneRuleIndices;
    private readonly int[] _livePriorityTargetRuleIndices;
    private readonly ArenaBounds[] _stageArenas;
    private readonly uint[][] _stageSuppressActionIds;
    private readonly CompiledArenaChange[][] _stageArenaChanges;
    private readonly CompiledStateBinding[] _docStateBindings;
    private readonly CompiledStateBinding[][] _stageStateBindings;
    private readonly CompiledIsland[] _docIslands;
    private readonly CompiledIsland[][] _stageIslands;
    private readonly AffordanceSpec[] _docStaticAffordances;
    private readonly AffordanceSpec[][] _stageStaticAffordances;
    private readonly CompiledDynamicAffordance[] _docDynamicAffordances;
    private readonly CompiledDynamicAffordance[][] _stageDynamicAffordances;
    private readonly ActiveEffect[] _activeEffects = new ActiveEffect[MaxActiveEffects];
    private readonly LiveVoidzone[] _liveVoidzones = new LiveVoidzone[MaxLiveVoidzones];
    private readonly PriorityTargetSpec[] _livePriorityTargets = new PriorityTargetSpec[MaxLivePriorityTargets];
    private readonly AffordanceSpec[] _liveAffordances = new AffordanceSpec[TacticalInputSlot.MaxAffordances];
    private readonly bool[] _timeoutFired;
    private int _activeCount;
    private int _liveVoidzoneCount;
    private int _livePriorityTargetCount;
    private readonly IMechanicLogger _logger;
    private float _lastOverflowWarnSec = float.NegativeInfinity;
    private int _liveAffordanceCount;
    private uint _effectInstanceSeq;
    private string _currentStageId;
    private int _currentStageIndex;
    private float _stageEnterSec;
    private ArenaBoundsSpec _currentArena;
    private string _activeStrategyId = string.Empty;

    private sealed class CompiledRule
    {
        public required MechanicRuleDef Def;
        public required string StageId;
        public required bool IsGlobal;
        public required uint NumericId;
        public required int SequenceGroupId;
        public Vector2Buffer8 PolygonBuffer;
        public byte PolygonCount;
    }

    /// <summary>构造并预编译声明式机制文档。</summary>
    public DeclarativeEncounterEngine(DutyMechanicsDocument document, IMechanicLogger? logger = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        _logger = logger ?? NullMechanicLogger.Instance;
        _document = document;
        _currentStageId = document.Stages.Count > 0 ? document.Stages[0].StageId : "P1";
        _currentStageIndex = document.Stages.Count > 0 ? 0 : -1;
        _currentArena = document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
        _stageArenas = new ArenaBounds[document.Stages.Count];
        _stageSuppressActionIds = new uint[document.Stages.Count][];
        _stageArenaChanges = new CompiledArenaChange[document.Stages.Count][];
        _docStateBindings = CompileStateBindings(document.StateBindings);
        _stageStateBindings = new CompiledStateBinding[document.Stages.Count][];
        _docIslands = CompileIslands(document.Islands);
        _stageIslands = new CompiledIsland[document.Stages.Count][];
        CompileAffordances(document.Affordances, out _docStaticAffordances, out _docDynamicAffordances);
        _stageStaticAffordances = new AffordanceSpec[document.Stages.Count][];
        _stageDynamicAffordances = new CompiledDynamicAffordance[document.Stages.Count][];
        for (var i = 0; i < document.Stages.Count; i++)
        {
            var stage = document.Stages[i];
            _stageArenas[i] = stage.Arena is { } a
                ? a.ToSpec().ToArenaBounds()
                : ArenaBounds.CreateUnbounded();
            _stageSuppressActionIds[i] = stage.SuppressActionIds is { Count: > 0 } sids
                ? sids.ToArray()
                : [];
            _stageStateBindings[i] = CompileStateBindings(stage.StateBindings);
            _stageIslands[i] = CompileIslands(stage.Islands);
            CompileAffordances(stage.Affordances, out _stageStaticAffordances[i], out _stageDynamicAffordances[i]);
            if (stage.ArenaChanges is { Count: > 0 } changes)
            {
                var compiledChanges = new List<CompiledArenaChange>(changes.Count);
                for (var c = 0; c < changes.Count; c++)
                {
                    var ch = changes[c];
                    if (ch.MapEffectId != 0u && ch.Arena is not null)
                    {
                        compiledChanges.Add(new CompiledArenaChange
                        {
                            MapEffectId = ch.MapEffectId,
                            MapEffectSubId = ch.MapEffectSubId,
                            Arena = ch.Arena.ToSpec()
                        });
                    }
                }
                _stageArenaChanges[i] = compiledChanges.ToArray();
            }
            else
            {
                _stageArenaChanges[i] = [];
            }
        }

        var groupIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var compiled = new List<CompiledRule>();
        foreach (var g in document.GlobalRules)
            compiled.Add(Compile(g, string.Empty, isGlobal: true, groupIds, _logger));
        foreach (var stage in document.Stages)
        {
            foreach (var r in stage.Rules)
                compiled.Add(Compile(r, stage.StageId, isGlobal: false, groupIds, _logger));
        }

        _rules = compiled.ToArray();
        var liveVzIndices = new List<int>();
        var livePrioIndices = new List<int>();
        for (var i = 0; i < _rules.Length; i++)
        {
            var def = _rules[i].Def;
            if (def.VoidzoneObjectDataId != 0u || def.VoidzoneActorDataId != 0u)
                liveVzIndices.Add(i);
            if (def.Trigger.Kind == MechanicTriggerKind.ActorCreated
                && def.Action == MechanicActionKind.PriorityTarget
                && def.Trigger.Id != 0u)
                livePrioIndices.Add(i);
        }
        _liveVoidzoneRuleIndices = liveVzIndices.ToArray();
        _livePriorityTargetRuleIndices = livePrioIndices.ToArray();
        _timeoutFired = new bool[_rules.Length];
        ApplyStageArena(_currentStageId);
    }

    /// <summary>当前关联的副本键。</summary>
    public string DutyKey => _document.DutyKey;
    /// <summary>当前活跃阶段 ID。</summary>
    public string CurrentStageId => _currentStageId;
    /// <summary>当前生效场地边界。</summary>
    public ArenaBoundsSpec CurrentArena => _currentArena;
    /// <summary>当前活跃效果数量。</summary>
    public int ActiveEffectCount => _activeCount;
    /// <summary>已编译声明式规则总数（含全局与各阶段）。</summary>
    public int RuleCount => _rules.Length;
    /// <summary>文档声明的阶段数量。</summary>
    public int StageCount => _document.Stages.Count;
    /// <summary>当前激活的攻略过滤 ID。</summary>
    public string ActiveStrategyId => _activeStrategyId;

    /// <summary>复制当前活跃阶段与全局规则声明的去重技能 ActionId 列表（零堆分配），供逐 ID 抑制使用。</summary>
    public int CopyOwnedActionIds(Span<uint> destination)
    {
        var count = 0;
        for (var i = 0; i < _rules.Length && count < destination.Length; i++)
        {
            var r = _rules[i];
            if (!IsRuleEligible(r))
                continue;

            var trig = r.Def.Trigger;
            if (trig.Id != 0u && trig.Kind is MechanicTriggerKind.CastStarted or MechanicTriggerKind.CastFinished or MechanicTriggerKind.EventCast)
                AddUniqueId(destination, ref count, trig.Id);
            if (r.Def.ClearOnActionId != 0u)
                AddUniqueId(destination, ref count, r.Def.ClearOnActionId);
        }

        if ((uint)_currentStageIndex < (uint)_stageSuppressActionIds.Length)
        {
            var suppressed = _stageSuppressActionIds[_currentStageIndex];
            for (var i = 0; i < suppressed.Length && count < destination.Length; i++)
                AddUniqueId(destination, ref count, suppressed[i]);
        }

        return count;
    }

    /// <summary>复制当前活跃阶段与全局规则声明的去重头顶标点 ID 列表（零堆分配），供通用头标抑制使用。</summary>
    public int CopyOwnedHeadmarkerIds(Span<uint> destination)
    {
        var count = 0;
        for (var i = 0; i < _rules.Length && count < destination.Length; i++)
        {
            var r = _rules[i];
            if (!IsRuleEligible(r))
                continue;

            if (r.Def.Trigger.Kind == MechanicTriggerKind.Headmarker && r.Def.Trigger.Id != 0u)
                AddUniqueId(destination, ref count, r.Def.Trigger.Id);
            if (r.Def.SuppressHeadmarkerId != 0u)
                AddUniqueId(destination, ref count, r.Def.SuppressHeadmarkerId);
        }
        return count;
    }

    /// <summary>应用当前攻略 ID 过滤条件。</summary>
    public void SetActiveStrategy(string? strategyId) =>
        _activeStrategyId = string.IsNullOrWhiteSpace(strategyId) ? string.Empty : strategyId.Trim();

    /// <summary>整场战斗或团灭重置（恢复初始阶段）。</summary>
    public void ResetRun() => ResetRun(preserveStage: false);

    /// <summary>重置活跃效果与超时状态；<paramref name="preserveStage"/> 为 true 时保留当前阶段（避免小怪脱战把多首领副本重置回第一阶段）。</summary>
    public void ResetRun(bool preserveStage)
    {
        Array.Clear(_activeEffects, 0, _activeEffects.Length);
        Array.Clear(_timeoutFired, 0, _timeoutFired.Length);
        _activeCount = 0;
        _liveVoidzoneCount = 0;
        _livePriorityTargetCount = 0;
        _liveAffordanceCount = 0;
        _effectInstanceSeq = 0;
        _stageEnterSec = 0f;
        ResetIslandStates();
        if (!preserveStage)
        {
            _currentStageId = _document.Stages.Count > 0 ? _document.Stages[0].StageId : "P1";
            _currentStageIndex = _document.Stages.Count > 0 ? 0 : -1;
        }

        _currentArena = _document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
        ApplyStageArena(_currentStageId);
    }

    /// <summary>显式切换至指定阶段。</summary>
    public void TransitionToStage(string stageId, float nowSec)
    {
        if (string.IsNullOrWhiteSpace(stageId) || string.Equals(_currentStageId, stageId, StringComparison.Ordinal))
            return;

        _currentStageId = stageId;
        _currentStageIndex = FindStageIndex(stageId);
        _stageEnterSec = nowSec;
        _liveVoidzoneCount = 0;
        _livePriorityTargetCount = 0;
        _liveAffordanceCount = 0;
        ResetStageIslandStates(_currentStageIndex);
        ApplyStageArena(stageId);

        // 清理仅属于旧阶段的非全局活跃效果与超时标志。
        for (var i = _activeCount - 1; i >= 0; i--)
        {
            if (!_rules[_activeEffects[i].RuleIndex].IsGlobal)
                RemoveEffectAt(i);
        }
        for (var i = 0; i < _rules.Length; i++)
        {
            if (!_rules[i].IsGlobal && string.Equals(_rules[i].StageId, stageId, StringComparison.Ordinal))
                _timeoutFired[i] = false;
        }
    }

    /// <summary>将单帧世界快照中的事件喂入声明式规则引擎（零堆分配）。</summary>
    public void ProcessFrame(in CombatFrame frame, in EncounterWorldView world)
    {
        TryAutoTransitionStageByArena(in world);

        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            switch (ev.Kind)
            {
                case CombatEventKind.CastStarted:
                    FireTrigger(MechanicTriggerKind.CastStarted, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL,
                        ev.EffectPositionYalms is { } ep1 ? new Vector2(ep1.X, ep1.Z) : null, world.NowSec, in world);
                    break;
                case CombatEventKind.CastFinished:
                {
                    Vector2? finishLoc = ev.EffectPositionYalms is { } epCf ? new Vector2(epCf.X, epCf.Z) : null;
                    FireTrigger(MechanicTriggerKind.CastFinished, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL, finishLoc, world.NowSec, in world);
                    HandleCastFinishedEffects(ev.ActionId, ev.ActorObjectId, finishLoc, world.NowSec);
                    break;
                }
                case CombatEventKind.ActionEffect:
                {
                    Vector2? effectLoc = ev.EffectPositionYalms is { } ep2 ? new Vector2(ep2.X, ep2.Z) : null;
                    ClearEffectsByActionId(ev.ActionId);
                    HandleCastFinishedEffects(ev.ActionId, ev.ActorObjectId, effectLoc, world.NowSec, persistentOnly: true);
                    FireTrigger(MechanicTriggerKind.EventCast, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL,
                        effectLoc, world.NowSec, in world);
                    break;
                }
                case CombatEventKind.Headmarker:
                    FireTrigger(MechanicTriggerKind.Headmarker, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, null, world.NowSec, in world);
                    break;
                case CombatEventKind.Tether:
                    FireTrigger(MechanicTriggerKind.Tether, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL, null, world.NowSec, in world);
                    break;
                case CombatEventKind.StatusApplied:
                    FireTrigger(MechanicTriggerKind.StatusGained, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, null, world.NowSec, in world);
                    break;
                case CombatEventKind.StatusRemoved:
                    FireTrigger(MechanicTriggerKind.StatusLost, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, null, world.NowSec, in world);
                    ClearMatchingEffects(MechanicTriggerKind.StatusGained, ev.ActionId, ev.TargetObjectId ?? ev.ActorObjectId);
                    break;
                case CombatEventKind.NpcYell:
                    FireTrigger(MechanicTriggerKind.NpcYell, ev.ActionId, 0u, ev.ActorObjectId, 0UL, null, world.NowSec, in world);
                    break;
                case CombatEventKind.MapEffect:
                {
                    var mapSubId = ev.AuxiliaryValue & 0xFFu;
                    TryApplyStageArenaChange(ev.ActionId, mapSubId);
                    TryApplyIslandMapEffectToggle(ev.ActionId, mapSubId);
                    ClearEffectsByMapEffect(ev.ActionId, mapSubId);
                    FireTrigger(MechanicTriggerKind.MapEffect, ev.ActionId, mapSubId, 0UL, 0UL, null, world.NowSec, in world);
                    break;
                }
                case CombatEventKind.DirectorUpdate:
                    FireTrigger(MechanicTriggerKind.DirectorUpdate, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, 0UL, null, world.NowSec, in world);
                    break;
            }
        }

        // 检查阶段超时触发器与过期效果清理。
        var stageElapsed = world.NowSec - _stageEnterSec;
        for (var i = 0; i < _rules.Length; i++)
        {
            var r = _rules[i];
            if (r.Def.Trigger.Kind != MechanicTriggerKind.Timeout || _timeoutFired[i] || !IsRuleEligible(r))
                continue;
            if (stageElapsed >= r.Def.Trigger.AfterSec)
            {
                _timeoutFired[i] = true;
                ActivateRule(i, 0UL, 0UL, null, world.NowSec, in world);
            }
        }

        for (var i = _activeCount - 1; i >= 0; i--)
        {
            ref var eff = ref _activeEffects[i];
            var r = _rules[eff.RuleIndex];
            if (!eff.IsLingering
                && !eff.IsDelayed
                && r.Def.Trigger.Kind == MechanicTriggerKind.CastStarted
                && eff.SourceEntityId != 0UL
                && world.TryFindActor(eff.SourceEntityId, out var caster)
                && caster.IsCasting
                && (r.Def.Trigger.Id == 0u || caster.CastActionId == r.Def.Trigger.Id)
                && caster.CastRemainingSec > 0f)
            {
                var liveEndSec = world.NowSec + caster.CastRemainingSec;
                if (liveEndSec > eff.EndSec)
                {
                    eff.EndSec = liveEndSec;
                    if (r.Def.Action is MechanicActionKind.Hazard or MechanicActionKind.Spread && eff.StartSec > world.NowSec)
                        eff.StartSec = MathF.Min(eff.EndSec, MathF.Max(eff.StartSec, liveEndSec - 0.35f));
                }
            }

            if (!float.IsFinite(eff.EndSec) || world.NowSec > eff.EndSec + 0.1f)
                RemoveEffectAt(i);
        }

        RefreshLiveVoidzones(in world);
        RefreshLivePriorityTargets(in world);
        RefreshLiveAffordances(in world);
    }

    /// <summary>向统一机制槽提交全部当前活跃声明式效果（零堆分配）。</summary>
    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        sink.SetArenaBounds(_currentArena);
        EmitBindingsIslandsAndAffordances(sink);

        for (var i = 0; i < _activeCount; i++)
        {
            ref readonly var eff = ref _activeEffects[i];
            if (!eff.IsActive)
                continue;

            var compiled = _rules[eff.RuleIndex];
            if (compiled.SequenceGroupId != 0 && !IsEarliestInSequenceGroup(i, compiled.SequenceGroupId))
                continue;

            var def = compiled.Def;
            var mask = def.TargetPartyMask == 0UL ? PartyBitMask.All8 : new PartyBitMask(def.TargetPartyMask);

            switch (def.Action)
            {
                case MechanicActionKind.Hazard:
                    if ((def.VoidzoneObjectDataId != 0u || def.VoidzoneActorDataId != 0u)
                        && HasLiveVoidzoneNear(eff.RuleIndex, def.VoidzoneObjectDataId, def.VoidzoneActorDataId, eff.OriginXZ))
                    {
                        break;
                    }
                    sink.SubmitHazard(BuildHazardSpec(compiled, in eff, mask, def.DangerWeight));
                    break;
                case MechanicActionKind.Stack:
                {
                    var pos = ResolveLivePos(eff.TargetEntityId, eff.OriginXZ, in world);
                    if (def.Shape == MechanicShapeKind.Donut && def.Param2 > 0f && def.Param1 > def.Param2)
                    {
                        if (eff.TargetEntityId != world.Player.EntityId)
                        {
                            sink.SubmitHazard(HazardSpec.Donut(pos, def.Param2, def.Param1, eff.StartSec, eff.EndSec,
                                HazardCertainty.AllyOwnedDynamic, eff.TargetEntityId, eff.NumericId, def.DangerWeight,
                                targetPartyMask: mask));
                            sink.SubmitGoal(new GoalHintSpec
                            {
                                Kind = GoalHintKind.StackOnAlly, TargetXZ = pos,
                                RadiusYalms = MathF.Max(1.0f, MathF.Min(def.Param2 - 0.5f, def.Param2 * 0.6f)),
                                TargetEntityId = eff.TargetEntityId, TargetPartyMask = mask,
                                Weight = 5f, StartSec = eff.StartSec, EndSec = eff.EndSec, IsMandatory = true
                            });
                        }
                        break;
                    }
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly, TargetXZ = pos, RadiusYalms = def.Param1,
                        TargetEntityId = eff.TargetEntityId, TargetPartyMask = mask,
                        Weight = 5f, StartSec = eff.StartSec, EndSec = eff.EndSec, IsMandatory = true
                    });
                    break;
                }
                case MechanicActionKind.Spread:
                {
                    var pos = ResolveLivePos(eff.TargetEntityId, eff.OriginXZ, in world);
                    if (eff.TargetEntityId != world.Player.EntityId)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(pos, def.Param1, eff.StartSec, eff.EndSec,
                            HazardCertainty.AllyOwnedDynamic, eff.TargetEntityId, eff.NumericId, def.DangerWeight,
                            targetPartyMask: mask));
                    }
                    break;
                }
                case MechanicActionKind.Tower:
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk, TargetXZ = eff.OriginXZ, RadiusYalms = def.Param1,
                        TargetPartyMask = mask, Weight = 7f, StartSec = eff.StartSec, EndSec = eff.EndSec, IsMandatory = true
                    });
                    break;
                }
                case MechanicActionKind.Knockback:
                {
                    var kbDist = def.IsPull ? -MathF.Abs(def.Param1) : def.Param1;
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback, OriginXZ = eff.OriginXZ,
                        DirectionRad = def.FixedDirectionRad ?? eff.FacingRad,
                        DistanceYalms = kbDist, StartSec = eff.StartSec, EndSec = eff.EndSec,
                        IsRadial = def.IsRadial, ImmuneCanNegate = def.ImmuneCanNegate, TargetPartyMask = mask
                    });
                    break;
                }
                case MechanicActionKind.Gaze:
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Gaze, OriginXZ = eff.OriginXZ,
                        StartSec = eff.StartSec, EndSec = eff.EndSec, TargetPartyMask = mask
                    });
                    break;
                }
                case MechanicActionKind.MoveTo:
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor, TargetXZ = eff.OriginXZ, RadiusYalms = MathF.Max(0.5f, def.Param1),
                        TargetPartyMask = mask, Weight = 6f, StartSec = eff.StartSec, EndSec = eff.EndSec, IsMandatory = true
                    });
                    break;
                }
                case MechanicActionKind.PriorityTarget:
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = eff.SourceEntityId != 0UL ? eff.SourceEntityId : eff.TargetEntityId,
                        Kind = PriorityTargetKind.FocusAdd, Priority = def.Priority,
                        ReasonCode = def.HintCode ?? "priority_target"
                    });
                    break;
                }
                case MechanicActionKind.RaidwideHint:
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Raidwide, SourceEntityId = eff.SourceEntityId, TargetPartyMask = mask,
                        ActionOrStatusId = def.Trigger.Id, TriggerAtSec = eff.EndSec,
                        Severity = def.Severity, HintCode = def.HintCode ?? "raidwide"
                    });
                    break;
                }
                case MechanicActionKind.TankBusterHint:
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.TankBuster, SourceEntityId = eff.SourceEntityId, TargetEntityId = eff.TargetEntityId,
                        TargetPartyMask = mask, ActionOrStatusId = def.Trigger.Id, TriggerAtSec = eff.EndSec,
                        Severity = def.Severity, HintCode = def.HintCode ?? "tank_buster"
                    });
                    break;
                }
                case MechanicActionKind.CleanseHint:
                {
                    sink.SubmitCombatHint(new CombatHintSpec
                    {
                        Kind = CombatHintKind.Cleanse, SourceEntityId = eff.SourceEntityId, TargetEntityId = eff.TargetEntityId,
                        TargetPartyMask = mask, ActionOrStatusId = def.Trigger.Id, TriggerAtSec = eff.EndSec,
                        Severity = def.Severity, HintCode = def.HintCode ?? "cleanse"
                    });
                    break;
                }
                case MechanicActionKind.SpawnAffordance:
                {
                    if (def.Affordance is { } affDef)
                    {
                        var overridePos = affDef.TriggerXZ is null && eff.HasOrigin
                            ? (Vector2?)eff.OriginXZ
                            : null;
                        sink.SubmitAffordance(affDef.ToSpec(
                            targetEntityId: eff.SourceEntityId != 0UL ? eff.SourceEntityId : eff.TargetEntityId,
                            overrideTriggerXZ: overridePos,
                            validFromSec: eff.StartSec,
                            validUntilSec: eff.EndSec,
                            overrideId: affDef.Id != 0u ? affDef.Id : eff.NumericId));
                    }
                    break;
                }
                case MechanicActionKind.RequireState:
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = eff.OriginXZ,
                        RadiusYalms = MathF.Max(0.5f, def.Param1),
                        TargetPartyMask = mask,
                        Weight = 6f,
                        StartSec = eff.StartSec,
                        EndSec = eff.EndSec,
                        IsMandatory = true,
                        RequiredIslandId = def.IslandId ?? HazardStateCondition.AnyIsland,
                        RequiredStateMask = def.RequiredState ?? TraversalStateMask.None,
                        ForbiddenStateMask = def.ForbiddenState ?? TraversalStateMask.None
                    });
                    break;
                }
            }
        }

        for (var i = 0; i < _liveVoidzoneCount; i++)
        {
            ref readonly var lv = ref _liveVoidzones[i];
            sink.SubmitHazard(HazardSpec.Circle(
                lv.OriginXZ, lv.RadiusYalms, world.NowSec, world.NowSec + 1.0f,
                id: lv.NumericId, dangerWeight: lv.DangerWeight, targetPartyMask: lv.TargetPartyMask));
        }

        for (var i = 0; i < _livePriorityTargetCount; i++)
            sink.SubmitPriorityTarget(in _livePriorityTargets[i]);
    }

    /// <summary>
    /// 收集串行队列（<c>SequenceGroup</c>）中尚未发射的后续延迟危险原语（零堆分配），
    /// 按生效起始时刻升序写入 <paramref name="destination"/>，供多段前瞻轨迹规划使用。
    /// </summary>
    public int CollectDeferredSequenceHazards(
        double nowSec,
        double lookaheadSec,
        Span<HazardPrimitive> destination)
    {
        if (destination.IsEmpty || lookaheadSec <= 0d)
            return 0;

        var nowF = (float)nowSec;
        var horizonEndF = (float)(nowSec + lookaheadSec);
        var written = 0;

        for (var i = 0; i < _activeCount && written < destination.Length; i++)
        {
            ref readonly var eff = ref _activeEffects[i];
            if (!eff.IsActive || eff.EndSec <= nowF || eff.StartSec > horizonEndF)
                continue;

            var compiled = _rules[eff.RuleIndex];
            if (compiled.SequenceGroupId == 0 || IsEarliestInSequenceGroup(i, compiled.SequenceGroupId))
                continue;

            var def = compiled.Def;
            if (def.Action != MechanicActionKind.Hazard)
                continue;

            var mask = def.TargetPartyMask == 0UL ? PartyBitMask.All8 : new PartyBitMask(def.TargetPartyMask);
            destination[written++] = BuildHazardSpec(compiled, in eff, mask, def.DangerWeight).ToPrimitive();
        }

        // 就地按 StartSec 升序插入排序（n <= 32，零堆分配）。
        for (var i = 1; i < written; i++)
        {
            var key = destination[i];
            var j = i - 1;
            while (j >= 0 && destination[j].StartSec > key.StartSec)
            {
                destination[j + 1] = destination[j];
                j--;
            }
            destination[j + 1] = key;
        }

        return written;
    }

    private void FireTrigger(MechanicTriggerKind kind, uint id, uint subId, ulong sourceId, ulong targetId,
        Vector2? explicitLocXZ, float nowSec, in EncounterWorldView world)
    {
        var matchedAny = false;
        for (var i = 0; i < _rules.Length; i++)
        {
            var r = _rules[i];
            if (r.Def.Trigger.Kind != kind || !IsRuleEligible(r))
                continue;
            if (r.Def.Trigger.Id != 0u && r.Def.Trigger.Id != id)
                continue;
            if (!MatchesSubId(r.Def.Trigger, subId))
                continue;
            if (r.Def.Trigger.SelfOnly && targetId != world.Player.EntityId)
                continue;

            matchedAny = true;
            ActivateRule(i, sourceId, targetId, explicitLocXZ, nowSec, in world);
        }

        // 多阶段副本中当前阶段无规则命中时，若事件唯一命中其他阶段的规则，则自动切入该阶段并激活。
        if (!matchedAny
            && id != 0u
            && _document.Stages.Count > 1
            && kind is MechanicTriggerKind.CastStarted or MechanicTriggerKind.EventCast
            && TryFindUniqueMatchingOtherStage(kind, id, subId, out var matchedStageId))
        {
            TransitionToStage(matchedStageId, nowSec);
            for (var i = 0; i < _rules.Length; i++)
            {
                var r = _rules[i];
                if (r.Def.Trigger.Kind != kind || !IsRuleEligible(r))
                    continue;
                if (r.Def.Trigger.Id != 0u && r.Def.Trigger.Id != id)
                    continue;
                if (!MatchesSubId(r.Def.Trigger, subId))
                    continue;
                if (r.Def.Trigger.SelfOnly && targetId != world.Player.EntityId)
                    continue;

                ActivateRule(i, sourceId, targetId, explicitLocXZ, nowSec, in world);
            }
        }
    }

    private void ActivateRule(int ruleIndex, ulong sourceId, ulong targetId, Vector2? explicitLocXZ, float nowSec, in EncounterWorldView world)
    {
        var r = _rules[ruleIndex];
        var def = r.Def;
        if (def.Action == MechanicActionKind.PhaseTransition)
        {
            if (!string.IsNullOrWhiteSpace(def.TargetStageId))
                TransitionToStage(def.TargetStageId, nowSec);
            return;
        }

        if (def.Action == MechanicActionKind.IslandToggle)
        {
            if (def.IslandId.HasValue)
                SetIslandWalkable(def.IslandId.Value, def.TargetIslandWalkable);
            return;
        }

        if (_activeCount >= MaxActiveEffects)
        {
            LogOverflowThrottled(nowSec, $"ActiveEffects capacity ({MaxActiveEffects}) reached; dropped rule '{def.RuleId}'.");
            return;
        }

        var facing = def.FixedDirectionRad ?? 0f;
        var origin = Vector2.Zero;
        var hasOrigin = false;
        if (world.TryFindActor(sourceId, out var src) && !def.FixedDirectionRad.HasValue)
        {
            facing = def.Trigger.Kind == MechanicTriggerKind.CastStarted
                && float.IsFinite(src.CastRotationRad)
                && (src.IsCasting || src.CastRotationRad != 0f)
                ? src.CastRotationRad
                : (float.IsFinite(src.FacingRad) ? src.FacingRad : 0f);
        }

        switch (def.OriginSource)
        {
            case MechanicOriginSource.FixedPoint:
                hasOrigin = def.FixedOrigin is not null;
                origin = def.FixedOrigin?.ToVector2() ?? Vector2.Zero;
                break;
            case MechanicOriginSource.TargetActor:
                if (world.TryFindActor(targetId, out var dst))
                {
                    origin = dst.PosXZ;
                    hasOrigin = true;
                }
                else if (explicitLocXZ.HasValue)
                {
                    origin = explicitLocXZ.Value;
                    hasOrigin = true;
                }
                else
                {
                    origin = src.PosXZ;
                    hasOrigin = src.IsValid;
                }
                break;
            case MechanicOriginSource.CastLocation:
                if (explicitLocXZ.HasValue)
                {
                    origin = explicitLocXZ.Value;
                    hasOrigin = true;
                }
                else if (src.IsValid && src.HasCastLocation)
                {
                    origin = src.CastLocationXZ;
                    hasOrigin = true;
                }
                else
                {
                    origin = src.PosXZ;
                    hasOrigin = src.IsValid;
                }
                break;
            default:
                origin = src.PosXZ;
                hasOrigin = src.IsValid;
                break;
        }

        var rawDelay = float.IsFinite(def.DelayAfterTriggerSec) ? def.DelayAfterTriggerSec : 0f;
        var rawStepDelta = float.IsFinite(def.SequenceStepDeltaSec) ? MathF.Max(0f, def.SequenceStepDeltaSec) : 0f;
        var rawDuration = float.IsFinite(def.DurationSec) && def.DurationSec > 0f ? def.DurationSec : 4f;

        float startSec;
        float endSec;
        var isDelayed = rawDelay > 0f;
        if (isDelayed)
        {
            var queuedInGroup = r.SequenceGroupId != 0 ? CountActiveInSequenceGroup(r.SequenceGroupId) : 0;
            var delaySec = MathF.Max(0.2f, rawDelay - (queuedInGroup * rawStepDelta));
            var resolveSec = nowSec + delaySec;
            startSec = MathF.Max(nowSec, resolveSec - 0.35f);
            endSec = resolveSec + MathF.Max(0.15f, rawDuration);
        }
        else
        {
            var duration = MathF.Max(0.1f, rawDuration);
            if (def.Trigger.Kind == MechanicTriggerKind.CastStarted
                && src.IsValid
                && src.IsCasting
                && (def.Trigger.Id == 0u || src.CastActionId == 0u || src.CastActionId == def.Trigger.Id))
            {
                if (float.IsFinite(src.CastRemainingSec) && src.CastRemainingSec > 0.1f)
                    duration = src.CastRemainingSec;
                else if (float.IsFinite(src.CastTotalSec) && src.CastTotalSec > 0.1f)
                    duration = src.CastTotalSec;
            }
            // 与 AutoHazardSensor 口径对齐：读条型危险原语的 StartSec 指向快照结算窗口，避免整段读条被误判为 0s 死线。
            startSec = def.Trigger.Kind == MechanicTriggerKind.CastStarted
                && duration > 0.5f
                && def.Action is MechanicActionKind.Hazard or MechanicActionKind.Spread
                ? nowSec + MathF.Max(0f, duration - 0.35f)
                : nowSec;
            endSec = nowSec + duration;
        }

        var instanceSeq = ++_effectInstanceSeq;
        var numericId = unchecked(r.NumericId ^ (uint)sourceId ^ (uint)targetId ^ (instanceSeq * 2654435761u));
        if (numericId == 0u)
            numericId = r.NumericId != 0u ? r.NumericId : instanceSeq;

        _activeEffects[_activeCount++] = new ActiveEffect
        {
            RuleIndex = ruleIndex,
            NumericId = numericId,
            SourceEntityId = sourceId,
            TargetEntityId = targetId,
            OriginXZ = origin,
            HasOrigin = hasOrigin,
            FacingRad = facing,
            StartSec = startSec,
            EndSec = endSec,
            IsLingering = false,
            IsDelayed = isDelayed,
            IsActive = true
        };
    }

    private void HandleCastFinishedEffects(uint actionId, ulong actorId, Vector2? finishLocXZ, float nowSec, bool persistentOnly = false)
    {
        for (var i = _activeCount - 1; i >= 0; i--)
        {
            ref var eff = ref _activeEffects[i];
            var r = _rules[eff.RuleIndex];
            if (r.Def.Trigger.Kind != MechanicTriggerKind.CastStarted || r.Def.Trigger.Id != actionId)
                continue;
            if (actorId != 0UL && eff.SourceEntityId != actorId && eff.TargetEntityId != actorId)
                continue;
            if (eff.IsDelayed || eff.IsLingering)
                continue;

            if (r.Def.PersistAfterCastSec > 0f)
            {
                // 持续毒池/残留区域：咏唱结束或 ActionEffect 结算时保留原落点并转为地面残留危险。
                if (finishLocXZ.HasValue)
                    eff.OriginXZ = finishLocXZ.Value;
                eff.StartSec = nowSec;
                eff.EndSec = nowSec + r.Def.PersistAfterCastSec;
                eff.IsLingering = true;
            }
            else if (!persistentOnly)
            {
                RemoveEffectAt(i);
            }
        }
    }

    private void ClearEffectsByMapEffect(uint mapEffectId, uint subId)
    {
        if (mapEffectId == 0u)
            return;

        for (var i = _activeCount - 1; i >= 0; i--)
        {
            ref readonly var eff = ref _activeEffects[i];
            var def = _rules[eff.RuleIndex].Def;
            var subMatch = def.ClearOnMapEffectSubIdFilter.HasValue
                ? def.ClearOnMapEffectSubIdFilter.Value == subId
                : (def.ClearOnMapEffectSubId == 0u || def.ClearOnMapEffectSubId == subId);
            if (def.ClearOnMapEffectId == mapEffectId && subMatch)
            {
                // 持续区域仅在读条转入残留态后才响应消失 MapEffect，避免误删仍在读条的新一轮落点。
                if (def.Trigger.Kind == MechanicTriggerKind.CastStarted && def.PersistAfterCastSec > 0f && !eff.IsLingering)
                    continue;
                RemoveEffectAt(i);
            }
        }
    }

    private void TryApplyStageArenaChange(uint mapEffectId, uint mapSubId)
    {
        if (mapEffectId == 0u || (uint)_currentStageIndex >= (uint)_stageArenaChanges.Length)
            return;

        var changes = _stageArenaChanges[_currentStageIndex];
        for (var i = 0; i < changes.Length; i++)
        {
            ref readonly var ch = ref changes[i];
            if (ch.MapEffectId == mapEffectId && (!ch.MapEffectSubId.HasValue || ch.MapEffectSubId.Value == mapSubId))
            {
                _currentArena = ch.Arena;
                return;
            }
        }
    }

    private void RefreshLiveVoidzones(in EncounterWorldView world)
    {
        _liveVoidzoneCount = 0;
        if (_liveVoidzoneRuleIndices.Length == 0 || world.Actors.IsEmpty)
            return;

        var actors = world.Actors;
        for (var rIdx = 0; rIdx < _liveVoidzoneRuleIndices.Length; rIdx++)
        {
            var ruleIndex = _liveVoidzoneRuleIndices[rIdx];
            var r = _rules[ruleIndex];
            if (!IsRuleEligible(r))
                continue;

            var def = r.Def;
            if (def.Param1 <= 0f)
                continue;

            var objDataId = def.VoidzoneObjectDataId;
            var actorDataId = def.VoidzoneActorDataId;
            var despawnState = def.VoidzoneDespawnEventState;
            var mask = def.TargetPartyMask == 0UL ? PartyBitMask.All8 : new PartyBitMask(def.TargetPartyMask);

            for (var a = 0; a < actors.Length; a++)
            {
                ref readonly var actor = ref actors[a];
                if (objDataId != 0u
                    && actor.DataId == objDataId
                    && (actor.ObjectKind == 0 || actor.ObjectKind == (byte)EntityObjectKind.EventObj))
                {
                    if (actor.EventState == despawnState)
                    {
                        ClearLingeringOrEventVoidzoneNear(ruleIndex, objDataId, actor.PosXZ);
                        continue;
                    }

                    UpsertLiveVoidzone(
                        ruleIndex,
                        objDataId,
                        ComputeLiveVoidzoneNumericId(r.NumericId, in actor),
                        actor.PosXZ,
                        def.Param1,
                        def.DangerWeight,
                        mask);
                    continue;
                }

                if (actorDataId != 0u
                    && actor.DataId == actorDataId
                    && actor.IsAlive
                    && !actor.IsPlayer
                    && actor.ObjectKind != (byte)EntityObjectKind.EventObj
                    && actor.EventState != despawnState)
                {
                    UpsertLiveVoidzone(
                        ruleIndex,
                        actorDataId,
                        ComputeLiveVoidzoneNumericId(r.NumericId, in actor),
                        actor.PosXZ,
                        def.Param1,
                        def.DangerWeight,
                        mask);
                }
            }
        }
    }

    private void UpsertLiveVoidzone(
        int ruleIndex,
        uint dataId,
        uint numericId,
        Vector2 originXZ,
        float radiusYalms,
        float dangerWeight,
        PartyBitMask mask)
    {
        for (var i = 0; i < _liveVoidzoneCount; i++)
        {
            ref var existing = ref _liveVoidzones[i];
            if (existing.DataId == dataId
                && Vector2.DistanceSquared(existing.OriginXZ, originXZ) <= VoidzoneDedupDistSqYalms)
            {
                if (radiusYalms > existing.RadiusYalms)
                    existing.RadiusYalms = radiusYalms;
                if (dangerWeight > existing.DangerWeight)
                    existing.DangerWeight = dangerWeight;
                return;
            }
        }

        if (_liveVoidzoneCount < MaxLiveVoidzones)
        {
            _liveVoidzones[_liveVoidzoneCount++] = new LiveVoidzone
            {
                RuleIndex = ruleIndex,
                DataId = dataId,
                NumericId = numericId,
                OriginXZ = originXZ,
                RadiusYalms = radiusYalms,
                DangerWeight = dangerWeight,
                TargetPartyMask = mask
            };
        }
        else
        {
            LogOverflowThrottled(0f, $"LiveVoidzones capacity ({MaxLiveVoidzones}) reached; dropped voidzone dataId={dataId}.");
        }
    }

    private void ClearLingeringOrEventVoidzoneNear(int ruleIndex, uint dataId, Vector2 posXZ)
    {
        for (var i = _activeCount - 1; i >= 0; i--)
        {
            ref readonly var eff = ref _activeEffects[i];
            var def = _rules[eff.RuleIndex].Def;
            if (eff.RuleIndex != ruleIndex
                && (dataId == 0u || (def.VoidzoneObjectDataId != dataId && def.VoidzoneActorDataId != dataId)))
            {
                continue;
            }

            if (!eff.IsLingering && def.Trigger.Kind != MechanicTriggerKind.EventCast)
                continue;

            if (Vector2.DistanceSquared(eff.OriginXZ, posXZ) <= VoidzoneDedupDistSqYalms)
                RemoveEffectAt(i);
        }
    }

    private bool HasLiveVoidzoneNear(int ruleIndex, uint objDataId, uint actorDataId, Vector2 posXZ)
    {
        for (var i = 0; i < _liveVoidzoneCount; i++)
        {
            ref readonly var lv = ref _liveVoidzones[i];
            var matchesRuleOrDataId = lv.RuleIndex == ruleIndex
                || (objDataId != 0u && lv.DataId == objDataId)
                || (actorDataId != 0u && lv.DataId == actorDataId);
            if (matchesRuleOrDataId
                && Vector2.DistanceSquared(lv.OriginXZ, posXZ) <= VoidzoneDedupDistSqYalms)
            {
                return true;
            }
        }
        return false;
    }

    private static uint ComputeLiveVoidzoneNumericId(uint ruleNumericId, in EncounterActor actor)
    {
        uint id;
        if (actor.EntityId != 0UL && actor.EntityId != 0xE0000000UL)
        {
            id = unchecked(ruleNumericId ^ (uint)actor.EntityId ^ (uint)(actor.EntityId >> 32));
        }
        else
        {
            var qx = unchecked((uint)(int)MathF.Round(actor.PosXZ.X * 10f));
            var qz = unchecked((uint)(int)MathF.Round(actor.PosXZ.Y * 10f));
            id = unchecked(ruleNumericId ^ (qx * 73856093u) ^ (qz * 19349663u));
        }
        return id != 0u ? id : (ruleNumericId != 0u ? ruleNumericId : 1u);
    }

    private void RefreshLivePriorityTargets(in EncounterWorldView world)
    {
        _livePriorityTargetCount = 0;
        if (_livePriorityTargetRuleIndices.Length == 0 || world.Actors.IsEmpty)
            return;

        var actors = world.Actors;
        for (var rIdx = 0; rIdx < _livePriorityTargetRuleIndices.Length && _livePriorityTargetCount < MaxLivePriorityTargets; rIdx++)
        {
            var ruleIndex = _livePriorityTargetRuleIndices[rIdx];
            var r = _rules[ruleIndex];
            if (!IsRuleEligible(r))
                continue;

            var def = r.Def;
            var targetDataId = def.Trigger.Id;
            for (var a = 0; a < actors.Length && _livePriorityTargetCount < MaxLivePriorityTargets; a++)
            {
                ref readonly var actor = ref actors[a];
                if (actor.DataId != targetDataId
                    || !actor.IsAlive
                    || !actor.IsTargetable
                    || !actor.IsHostile)
                {
                    continue;
                }

                var duplicate = false;
                for (var j = 0; j < _livePriorityTargetCount; j++)
                {
                    if (_livePriorityTargets[j].EntityId == actor.EntityId)
                    {
                        if (def.Priority > _livePriorityTargets[j].Priority)
                        {
                            _livePriorityTargets[j] = new PriorityTargetSpec
                            {
                                EntityId = actor.EntityId,
                                DataId = actor.DataId,
                                Kind = PriorityTargetKind.FocusAdd,
                                Priority = def.Priority,
                                ReasonCode = def.HintCode ?? "priority_target"
                            };
                        }
                        duplicate = true;
                        break;
                    }
                }

                if (!duplicate)
                {
                    _livePriorityTargets[_livePriorityTargetCount++] = new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = def.Priority,
                        ReasonCode = def.HintCode ?? "priority_target"
                    };
                }
            }
        }
    }

    private void ClearEffectsByActionId(uint actionId)
    {
        if (actionId == 0u)
            return;

        // 按每条不同规则分别 FIFO 清理最早结算的一条匹配延迟效果，避免共享 ClearOnActionId 时漏清（MECH-017）。
        Span<int> matchedRules = stackalloc int[MaxActiveEffects];
        Span<int> earliestIdx = stackalloc int[MaxActiveEffects];
        Span<float> earliestEnd = stackalloc float[MaxActiveEffects];
        var ruleCount = 0;

        for (var i = 0; i < _activeCount; i++)
        {
            var rIdx = _activeEffects[i].RuleIndex;
            if (_rules[rIdx].Def.ClearOnActionId != actionId)
                continue;

            var slot = -1;
            for (var k = 0; k < ruleCount; k++)
            {
                if (matchedRules[k] == rIdx) { slot = k; break; }
            }
            if (slot < 0)
            {
                slot = ruleCount++;
                matchedRules[slot] = rIdx;
                earliestIdx[slot] = i;
                earliestEnd[slot] = _activeEffects[i].EndSec;
            }
            else if (_activeEffects[i].EndSec < earliestEnd[slot])
            {
                earliestIdx[slot] = i;
                earliestEnd[slot] = _activeEffects[i].EndSec;
            }
        }

        // 按索引降序移除以保持前面索引有效。
        for (var a = 1; a < ruleCount; a++)
        {
            var key = earliestIdx[a];
            var j = a - 1;
            while (j >= 0 && earliestIdx[j] < key)
            {
                earliestIdx[j + 1] = earliestIdx[j];
                j--;
            }
            earliestIdx[j + 1] = key;
        }
        for (var k = 0; k < ruleCount; k++)
            RemoveEffectAt(earliestIdx[k]);
    }

    private void ClearMatchingEffects(MechanicTriggerKind startKind, uint id, ulong actorId)
    {
        for (var i = _activeCount - 1; i >= 0; i--)
        {
            var r = _rules[_activeEffects[i].RuleIndex];
            if (r.Def.Trigger.Kind != startKind || r.Def.Trigger.Id != id)
                continue;

            // MECH-016：StatusGained 的 SourceEntityId 是施加者（Boss），移除事件仅按携带者 TargetEntityId 匹配。
            var matchesActor = startKind == MechanicTriggerKind.StatusGained
                ? (actorId == 0UL || _activeEffects[i].TargetEntityId == 0UL || _activeEffects[i].TargetEntityId == actorId)
                : (actorId == 0UL || _activeEffects[i].SourceEntityId == actorId || _activeEffects[i].TargetEntityId == actorId);
            if (matchesActor)
                RemoveEffectAt(i);
        }
    }

    private void TryAutoTransitionStageByArena(in EncounterWorldView world)
    {
        if (_stageArenas.Length <= 1 || !world.Player.IsValid)
            return;

        // 玩家在当前阶段边界内或紧邻边缘（3y 宽限内，如 BossArenaGate 门控边缘与多楼层叠置房间）时不按 XZ 切阶段。
        const float CurrentArenaStickyMarginYalms = 3.0f;
        var playerXZ = world.Player.PosXZ;
        if ((uint)_currentStageIndex < (uint)_stageArenas.Length)
        {
            ref readonly var curArena = ref _stageArenas[_currentStageIndex];
            if (!curArena.IsUnbounded
                && curArena.SignedDistanceInside(playerXZ, applyPlayerInset: false) >= -CurrentArenaStickyMarginYalms)
            {
                return;
            }
        }

        // 仅当玩家唯一落入某一其他阶段的边界内时才按位置切阶段（多楼层 XZ 重叠场地改由技能事件唯一匹配切换）。
        var matchedStageIdx = -1;
        for (var i = 0; i < _stageArenas.Length; i++)
        {
            if (i == _currentStageIndex)
                continue;
            ref readonly var stageArena = ref _stageArenas[i];
            if (!stageArena.IsUnbounded && stageArena.ContainsRawPoint(playerXZ))
            {
                if (matchedStageIdx >= 0)
                    return;
                matchedStageIdx = i;
            }
        }

        if (matchedStageIdx >= 0)
            TransitionToStage(_document.Stages[matchedStageIdx].StageId, world.NowSec);
    }

    private bool TryFindUniqueMatchingOtherStage(MechanicTriggerKind kind, uint id, uint subId, out string matchedStageId)
    {
        matchedStageId = string.Empty;
        for (var i = 0; i < _rules.Length; i++)
        {
            var r = _rules[i];
            if (r.IsGlobal || string.Equals(r.StageId, _currentStageId, StringComparison.Ordinal))
                continue;
            if (!IsStrategyEligible(r))
                continue;
            if (r.Def.Trigger.Kind != kind || r.Def.Trigger.Id != id)
                continue;
            if (!MatchesSubId(r.Def.Trigger, subId))
                continue;

            if (matchedStageId.Length == 0)
                matchedStageId = r.StageId;
            else if (!string.Equals(matchedStageId, r.StageId, StringComparison.Ordinal))
                return false;
        }

        return matchedStageId.Length > 0;
    }

    private int CountActiveInSequenceGroup(int groupId)
    {
        var count = 0;
        for (var i = 0; i < _activeCount; i++)
        {
            if (_activeEffects[i].IsActive && _rules[_activeEffects[i].RuleIndex].SequenceGroupId == groupId)
                count++;
        }
        return count;
    }

    private bool IsEarliestInSequenceGroup(int candidateIdx, int groupId)
    {
        var candEnd = _activeEffects[candidateIdx].EndSec;
        for (var i = 0; i < _activeCount; i++)
        {
            if (i == candidateIdx || !_activeEffects[i].IsActive)
                continue;
            if (_rules[_activeEffects[i].RuleIndex].SequenceGroupId != groupId)
                continue;
            var otherEnd = _activeEffects[i].EndSec;
            if (otherEnd < candEnd - 1e-4f || (MathF.Abs(otherEnd - candEnd) <= 1e-4f && i < candidateIdx))
                return false;
        }
        return true;
    }

    private int FindStageIndex(string stageId)
    {
        for (var i = 0; i < _document.Stages.Count; i++)
        {
            if (string.Equals(_document.Stages[i].StageId, stageId, StringComparison.Ordinal))
                return i;
        }
        return -1;
    }

    private static void AddUniqueId(Span<uint> destination, ref int count, uint id)
    {
        if (id == 0u || count >= destination.Length)
            return;
        for (var j = 0; j < count; j++)
        {
            if (destination[j] == id)
                return;
        }
        destination[count++] = id;
    }

    private bool IsRuleEligible(CompiledRule r)
    {
        if (!r.IsGlobal && !string.Equals(r.StageId, _currentStageId, StringComparison.Ordinal))
            return false;
        return IsStrategyEligible(r);
    }

    private bool IsStrategyEligible(CompiledRule r) =>
        string.IsNullOrWhiteSpace(r.Def.StrategyFilter)
        || string.Equals(r.Def.StrategyFilter, _activeStrategyId, StringComparison.OrdinalIgnoreCase);

    private HazardSpec BuildHazardSpec(CompiledRule r, in ActiveEffect eff, PartyBitMask mask, float weight)
    {
        var def = r.Def;
        var spec = def.Shape switch
        {
            MechanicShapeKind.Donut => HazardSpec.Donut(eff.OriginXZ, def.Param2, def.Param1, eff.StartSec, eff.EndSec,
                id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask),
            MechanicShapeKind.Cone => HazardSpec.Cone(eff.OriginXZ, eff.FacingRad, def.Param1, def.Param2, eff.StartSec, eff.EndSec,
                id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask),
            MechanicShapeKind.Rect => HazardSpec.Rect(eff.OriginXZ, eff.FacingRad, def.Param1, def.Param2, eff.StartSec, eff.EndSec,
                def.Param3, id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask),
            MechanicShapeKind.Cross => HazardSpec.Cross(eff.OriginXZ, eff.FacingRad, def.Param1, def.Param2, eff.StartSec, eff.EndSec,
                id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask),
            MechanicShapeKind.Polygon => HazardSpec.Polygon(
                ((ReadOnlySpan<Vector2>)r.PolygonBuffer)[..r.PolygonCount], eff.StartSec, eff.EndSec,
                id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask),
            _ => HazardSpec.Circle(eff.OriginXZ, def.Param1, eff.StartSec, eff.EndSec,
                id: eff.NumericId, dangerWeight: weight, targetPartyMask: mask)
        };
        if (def.ImmuneWhenAny.HasValue || def.VulnerableOnlyWhenAny.HasValue || def.IslandId.HasValue)
        {
            spec = spec with
            {
                StateCondition = HazardStateCondition.Create(
                    def.ImmuneWhenAny ?? TraversalStateMask.None,
                    def.VulnerableOnlyWhenAny ?? TraversalStateMask.None,
                    def.IslandId ?? HazardStateCondition.AnyIsland)
            };
        }
        return spec;
    }

    private void EmitBindingsIslandsAndAffordances(IMechanicSink sink)
    {
        for (var i = 0; i < _docStateBindings.Length; i++)
            sink.RegisterStateBinding(_docStateBindings[i].State, _docStateBindings[i].StatusId);
        if ((uint)_currentStageIndex < (uint)_stageStateBindings.Length)
        {
            var stageBindings = _stageStateBindings[_currentStageIndex];
            for (var i = 0; i < stageBindings.Length; i++)
                sink.RegisterStateBinding(stageBindings[i].State, stageBindings[i].StatusId);
        }

        for (var i = 0; i < _docIslands.Length; i++)
            sink.SubmitPlatformIsland(ToPlatformIslandSpec(in _docIslands[i]));
        if ((uint)_currentStageIndex < (uint)_stageIslands.Length)
        {
            var stageIslands = _stageIslands[_currentStageIndex];
            for (var i = 0; i < stageIslands.Length; i++)
                sink.SubmitPlatformIsland(ToPlatformIslandSpec(in stageIslands[i]));
        }

        for (var i = 0; i < _docStaticAffordances.Length; i++)
            sink.SubmitAffordance(in _docStaticAffordances[i]);
        if ((uint)_currentStageIndex < (uint)_stageStaticAffordances.Length)
        {
            var stageStatic = _stageStaticAffordances[_currentStageIndex];
            for (var i = 0; i < stageStatic.Length; i++)
                sink.SubmitAffordance(in stageStatic[i]);
        }

        for (var i = 0; i < _liveAffordanceCount; i++)
            sink.SubmitAffordance(in _liveAffordances[i]);
    }

    private void RefreshLiveAffordances(in EncounterWorldView world)
    {
        _liveAffordanceCount = 0;
        if (world.Actors.IsEmpty)
            return;

        ScanDynamicAffordances(_docDynamicAffordances, in world);
        if ((uint)_currentStageIndex < (uint)_stageDynamicAffordances.Length)
            ScanDynamicAffordances(_stageDynamicAffordances[_currentStageIndex], in world);
    }

    private void ScanDynamicAffordances(CompiledDynamicAffordance[] defs, in EncounterWorldView world)
    {
        if (defs.Length == 0 || _liveAffordanceCount >= _liveAffordances.Length)
            return;

        var actors = world.Actors;
        for (var d = 0; d < defs.Length && _liveAffordanceCount < _liveAffordances.Length; d++)
        {
            var def = defs[d].Def;
            var objDataId = def.EventObjDataId;
            var actorDataId = def.ActorDataId;
            var despawnState = def.DespawnEventState;

            for (var a = 0; a < actors.Length && _liveAffordanceCount < _liveAffordances.Length; a++)
            {
                ref readonly var actor = ref actors[a];
                var matchedObj = objDataId != 0u
                    && actor.DataId == objDataId
                    && (actor.ObjectKind == 0 || actor.ObjectKind == (byte)EntityObjectKind.EventObj)
                    && actor.EventState != despawnState;
                var matchedActor = actorDataId != 0u
                    && actor.DataId == actorDataId
                    && actor.IsAlive
                    && !actor.IsPlayer
                    && actor.ObjectKind != (byte)EntityObjectKind.EventObj
                    && actor.EventState != despawnState;
                if (!matchedObj && !matchedActor)
                    continue;

                var numericId = ComputeLiveVoidzoneNumericId(defs[d].NumericId, in actor);
                var duplicate = false;
                for (var k = 0; k < _liveAffordanceCount; k++)
                {
                    if ((actor.EntityId != 0UL && _liveAffordances[k].TargetEntityId == actor.EntityId)
                        || (_liveAffordances[k].Id == numericId))
                    {
                        duplicate = true;
                        break;
                    }
                }
                if (duplicate)
                    continue;

                _liveAffordances[_liveAffordanceCount++] = def.ToSpec(
                    targetEntityId: actor.EntityId,
                    overrideTriggerXZ: actor.PosXZ,
                    overrideStartY: def.StartY ?? actor.PositionYalms.Y,
                    overrideId: numericId);
            }
        }
    }

    private void TryApplyIslandMapEffectToggle(uint mapEffectId, uint mapSubId)
    {
        if (mapEffectId == 0u)
            return;
        ApplyIslandMapEffectToggle(_docIslands, mapEffectId, mapSubId);
        if ((uint)_currentStageIndex < (uint)_stageIslands.Length)
            ApplyIslandMapEffectToggle(_stageIslands[_currentStageIndex], mapEffectId, mapSubId);
    }

    private static void ApplyIslandMapEffectToggle(CompiledIsland[] islands, uint mapEffectId, uint mapSubId)
    {
        for (var i = 0; i < islands.Length; i++)
        {
            ref var isl = ref islands[i];
            if (isl.ToggleMapEffectSubId.HasValue && isl.ToggleMapEffectSubId.Value != mapSubId)
                continue;
            if (isl.EnableState != 0u && mapEffectId == isl.EnableState)
                isl.IsWalkableNow = true;
            else if (isl.DisableState != 0u && mapEffectId == isl.DisableState)
                isl.IsWalkableNow = false;
            else if (isl.ToggleMapEffectId != 0u && mapEffectId == isl.ToggleMapEffectId)
                isl.IsWalkableNow = !isl.IsWalkableNow;
        }
    }

    private void SetIslandWalkable(byte islandId, bool? walkable)
    {
        SetIslandWalkableIn(_docIslands, islandId, walkable);
        if ((uint)_currentStageIndex < (uint)_stageIslands.Length)
            SetIslandWalkableIn(_stageIslands[_currentStageIndex], islandId, walkable);
    }

    private static void SetIslandWalkableIn(CompiledIsland[] islands, byte islandId, bool? walkable)
    {
        for (var i = 0; i < islands.Length; i++)
        {
            if (islands[i].IslandId == islandId)
                islands[i].IsWalkableNow = walkable ?? !islands[i].IsWalkableNow;
        }
    }

    private void ResetIslandStates()
    {
        for (var i = 0; i < _docIslands.Length; i++)
            _docIslands[i].IsWalkableNow = _docIslands[i].InitiallyWalkable;
        for (var s = 0; s < _stageIslands.Length; s++)
            ResetStageIslandStates(s);
    }

    private void ResetStageIslandStates(int stageIndex)
    {
        if ((uint)stageIndex >= (uint)_stageIslands.Length)
            return;
        var islands = _stageIslands[stageIndex];
        for (var i = 0; i < islands.Length; i++)
            islands[i].IsWalkableNow = islands[i].InitiallyWalkable;
    }

    private static PlatformIslandSpec ToPlatformIslandSpec(in CompiledIsland isl) =>
        new()
        {
            IslandId = isl.IslandId,
            Bounds = isl.Bounds,
            ElevationY = isl.ElevationY,
            ElevationToleranceY = isl.ElevationToleranceY,
            IsWalkableNow = isl.IsWalkableNow
        };

    private static CompiledStateBinding[] CompileStateBindings(List<StateBindingDef>? bindings)
    {
        if (bindings is null || bindings.Count == 0)
            return [];
        var list = new List<CompiledStateBinding>(bindings.Count);
        for (var i = 0; i < bindings.Count; i++)
        {
            if (bindings[i].State != TraversalStateMask.None && bindings[i].StatusId != 0u)
                list.Add(new CompiledStateBinding { State = bindings[i].State, StatusId = bindings[i].StatusId });
        }
        return list.ToArray();
    }

    private static CompiledIsland[] CompileIslands(List<PlatformIslandDef>? islands)
    {
        if (islands is null || islands.Count == 0)
            return [];
        var arr = new CompiledIsland[islands.Count];
        for (var i = 0; i < islands.Count; i++)
        {
            var src = islands[i];
            arr[i] = new CompiledIsland
            {
                IslandId = src.IslandId,
                Bounds = src.Arena?.ToSpec() ?? ArenaBoundsSpec.Unbounded(),
                ElevationY = src.ElevationY,
                ElevationToleranceY = src.ElevationToleranceY,
                InitiallyWalkable = src.InitiallyWalkable,
                IsWalkableNow = src.InitiallyWalkable,
                ToggleMapEffectId = src.ToggleMapEffectId,
                ToggleMapEffectSubId = src.ToggleMapEffectSubId,
                EnableState = src.EnableState,
                DisableState = src.DisableState
            };
        }
        return arr;
    }

    private static void CompileAffordances(
        List<AffordanceDef>? affordances,
        out AffordanceSpec[] staticAffordances,
        out CompiledDynamicAffordance[] dynamicAffordances)
    {
        if (affordances is null || affordances.Count == 0)
        {
            staticAffordances = [];
            dynamicAffordances = [];
            return;
        }

        var statics = new List<AffordanceSpec>();
        var dynamics = new List<CompiledDynamicAffordance>();
        for (var i = 0; i < affordances.Count; i++)
        {
            var def = affordances[i];
            if (def.EventObjDataId != 0u || def.ActorDataId != 0u)
            {
                var baseId = def.Id != 0u ? def.Id : unchecked((def.EventObjDataId * 397u) ^ def.ActorDataId ^ (uint)(i + 1));
                dynamics.Add(new CompiledDynamicAffordance { Def = def, NumericId = baseId });
            }
            else
            {
                statics.Add(def.ToSpec());
            }
        }
        staticAffordances = statics.ToArray();
        dynamicAffordances = dynamics.ToArray();
    }

    private static Vector2 ResolveLivePos(ulong entityId, Vector2 fallback, in EncounterWorldView world) =>
        entityId != 0UL && world.TryFindActor(entityId, out var a) ? a.PosXZ : fallback;

    private static bool MatchesSubId(MechanicTriggerDef trigger, uint subId) =>
        trigger.SubIdFilter.HasValue
            ? trigger.SubIdFilter.Value == subId
            : (trigger.SubId == 0u || trigger.SubId == subId);

    private void LogOverflowThrottled(float nowSec, string message)
    {
        if (nowSec > 0f && nowSec - _lastOverflowWarnSec < 5f)
            return;
        _lastOverflowWarnSec = nowSec;
        _logger.Log(MechanicLogLevel.Warning, $"[DeclarativeEncounterEngine] {message}");
    }

    private void ApplyStageArena(string stageId)
    {
        // MECH-014：切换至未覆写 arena 的阶段时先回退到 DefaultArena，防止残留上一阶段的缩圈边界。
        _currentArena = _document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
        for (var i = 0; i < _document.Stages.Count; i++)
        {
            if (string.Equals(_document.Stages[i].StageId, stageId, StringComparison.Ordinal) && _document.Stages[i].Arena is { } a)
            {
                _currentArena = a.ToSpec();
                return;
            }
        }
    }

    private void RemoveEffectAt(int index)
    {
        var remaining = _activeCount - index - 1;
        if (remaining > 0) Array.Copy(_activeEffects, index + 1, _activeEffects, index, remaining);
        _activeEffects[--_activeCount] = default;
    }

    private static CompiledRule Compile(MechanicRuleDef def, string stageId, bool isGlobal, Dictionary<string, int> groupIds, IMechanicLogger logger)
    {
        var buf = default(Vector2Buffer8);
        byte count = 0;
        if (def.Shape == MechanicShapeKind.Polygon && def.Polygon is { Count: > 0 })
        {
            if (def.Polygon.Count > 8)
                logger.Log(MechanicLogLevel.Warning, $"[DeclarativeEncounterEngine] Rule '{def.RuleId}' polygon has {def.Polygon.Count} vertices; truncating to 8.");
            var n = Math.Min(def.Polygon.Count, 8);
            for (var i = 0; i < n; i++)
                buf[i] = def.Polygon[i].ToVector2();
            count = (byte)n;
        }

        var seqGroupId = 0;
        if (!string.IsNullOrWhiteSpace(def.SequenceGroup))
        {
            var key = def.SequenceGroup.Trim();
            if (!groupIds.TryGetValue(key, out seqGroupId))
            {
                seqGroupId = groupIds.Count + 1;
                groupIds[key] = seqGroupId;
            }
        }

        return new CompiledRule
        {
            Def = def,
            StageId = stageId,
            IsGlobal = isGlobal,
            NumericId = unchecked((uint)MechanicsMath.Fnv1a64(def.RuleId)),
            SequenceGroupId = seqGroupId,
            PolygonBuffer = buf,
            PolygonCount = count
        };
    }
}
