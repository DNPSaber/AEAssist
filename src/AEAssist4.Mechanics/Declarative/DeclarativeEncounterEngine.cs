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

    private struct ActiveEffect
    {
        public int RuleIndex;
        public uint NumericId;
        public ulong SourceEntityId;
        public ulong TargetEntityId;
        public Vector2 OriginXZ;
        public float FacingRad;
        public float StartSec;
        public float EndSec;
        public bool IsLingering;
        public bool IsDelayed;
        public bool IsActive;
    }

    private readonly DutyMechanicsDocument _document;
    private readonly CompiledRule[] _rules;
    private readonly ArenaBounds[] _stageArenas;
    private readonly ActiveEffect[] _activeEffects = new ActiveEffect[MaxActiveEffects];
    private readonly bool[] _timeoutFired;
    private int _activeCount;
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
    public DeclarativeEncounterEngine(DutyMechanicsDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _currentStageId = document.Stages.Count > 0 ? document.Stages[0].StageId : "P1";
        _currentStageIndex = document.Stages.Count > 0 ? 0 : -1;
        _currentArena = document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
        _stageArenas = new ArenaBounds[document.Stages.Count];
        for (var i = 0; i < document.Stages.Count; i++)
        {
            _stageArenas[i] = document.Stages[i].Arena is { } a
                ? a.ToSpec().ToArenaBounds()
                : ArenaBounds.CreateUnbounded();
        }

        var groupIds = new Dictionary<string, int>(StringComparer.Ordinal);
        var compiled = new List<CompiledRule>();
        foreach (var g in document.GlobalRules)
            compiled.Add(Compile(g, string.Empty, isGlobal: true, groupIds));
        foreach (var stage in document.Stages)
        {
            foreach (var r in stage.Rules)
                compiled.Add(Compile(r, stage.StageId, isGlobal: false, groupIds));
        }

        _rules = compiled.ToArray();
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
        _effectInstanceSeq = 0;
        _stageEnterSec = 0f;
        if (!preserveStage)
        {
            _currentStageId = _document.Stages.Count > 0 ? _document.Stages[0].StageId : "P1";
            _currentStageIndex = _document.Stages.Count > 0 ? 0 : -1;
            _currentArena = _document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
            ApplyStageArena(_currentStageId);
        }
    }

    /// <summary>显式切换至指定阶段。</summary>
    public void TransitionToStage(string stageId, float nowSec)
    {
        if (string.IsNullOrWhiteSpace(stageId) || string.Equals(_currentStageId, stageId, StringComparison.Ordinal))
            return;

        _currentStageId = stageId;
        _currentStageIndex = FindStageIndex(stageId);
        _stageEnterSec = nowSec;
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

            if (world.NowSec > eff.EndSec + 0.1f)
                RemoveEffectAt(i);
        }
    }

    /// <summary>向统一机制槽提交全部当前活跃声明式效果（零堆分配）。</summary>
    public void Emit(in EncounterWorldView world, IMechanicSink sink)
    {
        ArgumentNullException.ThrowIfNull(sink);
        sink.SetArenaBounds(_currentArena);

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
                    sink.SubmitHazard(BuildHazardSpec(compiled, in eff, mask, def.DangerWeight));
                    break;
                case MechanicActionKind.Stack:
                {
                    var pos = ResolveLivePos(eff.TargetEntityId, eff.OriginXZ, in world);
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
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback, OriginXZ = eff.OriginXZ,
                        DirectionRad = def.FixedDirectionRad ?? eff.FacingRad,
                        DistanceYalms = def.Param1, StartSec = eff.StartSec, EndSec = eff.EndSec,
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
            }
        }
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
            if (r.Def.Trigger.SubId != 0u && r.Def.Trigger.SubId != subId)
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
                if (r.Def.Trigger.SubId != 0u && r.Def.Trigger.SubId != subId)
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

        if (_activeCount >= MaxActiveEffects)
            return;

        var facing = def.FixedDirectionRad ?? 0f;
        var origin = Vector2.Zero;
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
                origin = def.FixedOrigin?.ToVector2() ?? Vector2.Zero;
                break;
            case MechanicOriginSource.TargetActor:
                origin = world.TryFindActor(targetId, out var dst) ? dst.PosXZ : (explicitLocXZ ?? src.PosXZ);
                break;
            case MechanicOriginSource.CastLocation:
                origin = explicitLocXZ
                    ?? (src.IsValid && src.CastLocationXZ.LengthSquared() > 1e-4f ? src.CastLocationXZ : src.PosXZ);
                break;
            default:
                origin = src.PosXZ;
                break;
        }

        float startSec;
        float endSec;
        var isDelayed = def.DelayAfterTriggerSec > 0f;
        if (isDelayed)
        {
            var queuedInGroup = r.SequenceGroupId != 0 ? CountActiveInSequenceGroup(r.SequenceGroupId) : 0;
            var delaySec = MathF.Max(0.2f, def.DelayAfterTriggerSec - (queuedInGroup * def.SequenceStepDeltaSec));
            var resolveSec = nowSec + delaySec;
            startSec = MathF.Max(nowSec, resolveSec - 0.35f);
            endSec = resolveSec + MathF.Max(0.15f, def.DurationSec);
        }
        else
        {
            var duration = MathF.Max(0.1f, def.DurationSec);
            if (def.Trigger.Kind == MechanicTriggerKind.CastStarted
                && src.IsValid
                && src.IsCasting
                && (def.Trigger.Id == 0u || src.CastActionId == 0u || src.CastActionId == def.Trigger.Id))
            {
                if (src.CastRemainingSec > 0.1f)
                    duration = src.CastRemainingSec;
                else if (src.CastTotalSec > 0.1f)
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
            if (def.ClearOnMapEffectId == mapEffectId
                && (def.ClearOnMapEffectSubId == 0u || def.ClearOnMapEffectSubId == subId))
            {
                // 持续区域仅在转入残留态后才响应消失 MapEffect，避免误删仍在读条的新一轮落点。
                if (def.PersistAfterCastSec > 0f && !eff.IsLingering)
                    continue;
                RemoveEffectAt(i);
            }
        }
    }

    private void ClearEffectsByActionId(uint actionId)
    {
        if (actionId == 0u)
            return;

        // 按 FIFO 清理最早结算的一条匹配延迟效果（不限施法实体，适配预告助手与首领结算实体分离的场景）。
        var earliestIdx = -1;
        var earliestEndSec = float.PositiveInfinity;
        for (var i = 0; i < _activeCount; i++)
        {
            var def = _rules[_activeEffects[i].RuleIndex].Def;
            if (def.ClearOnActionId != actionId)
                continue;
            if (_activeEffects[i].EndSec < earliestEndSec)
            {
                earliestEndSec = _activeEffects[i].EndSec;
                earliestIdx = i;
            }
        }

        if (earliestIdx >= 0)
            RemoveEffectAt(earliestIdx);
    }

    private void ClearMatchingEffects(MechanicTriggerKind startKind, uint id, ulong actorId)
    {
        for (var i = _activeCount - 1; i >= 0; i--)
        {
            var r = _rules[_activeEffects[i].RuleIndex];
            if (r.Def.Trigger.Kind == startKind && r.Def.Trigger.Id == id &&
                (actorId == 0UL || _activeEffects[i].SourceEntityId == actorId || _activeEffects[i].TargetEntityId == actorId))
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
            if (r.Def.Trigger.SubId != 0u && r.Def.Trigger.SubId != subId)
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
        return def.Shape switch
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
    }

    private static Vector2 ResolveLivePos(ulong entityId, Vector2 fallback, in EncounterWorldView world) =>
        entityId != 0UL && world.TryFindActor(entityId, out var a) ? a.PosXZ : fallback;

    private void ApplyStageArena(string stageId)
    {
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

    private static CompiledRule Compile(MechanicRuleDef def, string stageId, bool isGlobal, Dictionary<string, int> groupIds)
    {
        var buf = default(Vector2Buffer8);
        byte count = 0;
        if (def.Shape == MechanicShapeKind.Polygon && def.Polygon is { Count: > 0 })
        {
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
