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
        public bool IsActive;
    }

    private readonly DutyMechanicsDocument _document;
    private readonly CompiledRule[] _rules;
    private readonly ActiveEffect[] _activeEffects = new ActiveEffect[MaxActiveEffects];
    private readonly bool[] _timeoutFired;
    private int _activeCount;
    private string _currentStageId;
    private float _stageEnterSec;
    private ArenaBoundsSpec _currentArena;
    private string _activeStrategyId = string.Empty;

    private sealed class CompiledRule
    {
        public required MechanicRuleDef Def;
        public required string StageId;
        public required bool IsGlobal;
        public required uint NumericId;
        public Vector2Buffer8 PolygonBuffer;
        public byte PolygonCount;
    }

    /// <summary>构造并预编译声明式机制文档。</summary>
    public DeclarativeEncounterEngine(DutyMechanicsDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        _document = document;
        _currentStageId = document.Stages.Count > 0 ? document.Stages[0].StageId : "P1";
        _currentArena = document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();

        var compiled = new List<CompiledRule>();
        foreach (var g in document.GlobalRules)
            compiled.Add(Compile(g, string.Empty, isGlobal: true));
        foreach (var stage in document.Stages)
        {
            foreach (var r in stage.Rules)
                compiled.Add(Compile(r, stage.StageId, isGlobal: false));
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

    /// <summary>复制本声明式文档声明的去重技能 ActionId 列表（零堆分配），供逐 ID 抑制使用。</summary>
    public int CopyOwnedActionIds(Span<uint> destination)
    {
        var count = 0;
        for (var i = 0; i < _rules.Length && count < destination.Length; i++)
        {
            var trig = _rules[i].Def.Trigger;
            if (trig.Id == 0u || trig.Kind is not (MechanicTriggerKind.CastStarted or MechanicTriggerKind.CastFinished or MechanicTriggerKind.EventCast))
                continue;

            var dup = false;
            for (var j = 0; j < count; j++)
            {
                if (destination[j] == trig.Id)
                {
                    dup = true;
                    break;
                }
            }
            if (!dup)
                destination[count++] = trig.Id;
        }
        return count;
    }

    /// <summary>应用当前攻略 ID 过滤条件。</summary>
    public void SetActiveStrategy(string? strategyId) =>
        _activeStrategyId = string.IsNullOrWhiteSpace(strategyId) ? string.Empty : strategyId.Trim();

    /// <summary>整场战斗或团灭重置。</summary>
    public void ResetRun()
    {
        Array.Clear(_activeEffects, 0, _activeEffects.Length);
        Array.Clear(_timeoutFired, 0, _timeoutFired.Length);
        _activeCount = 0;
        _currentStageId = _document.Stages.Count > 0 ? _document.Stages[0].StageId : "P1";
        _stageEnterSec = 0f;
        _currentArena = _document.DefaultArena?.ToSpec() ?? ArenaBoundsSpec.Unbounded();
        ApplyStageArena(_currentStageId);
    }

    /// <summary>显式切换至指定阶段。</summary>
    public void TransitionToStage(string stageId, float nowSec)
    {
        if (string.IsNullOrWhiteSpace(stageId) || string.Equals(_currentStageId, stageId, StringComparison.Ordinal))
            return;

        _currentStageId = stageId;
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
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            switch (ev.Kind)
            {
                case CombatEventKind.CastStarted:
                    FireTrigger(MechanicTriggerKind.CastStarted, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL,
                        ev.EffectPositionYalms is { } ep1 ? new Vector2(ep1.X, ep1.Z) : Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.CastFinished:
                    FireTrigger(MechanicTriggerKind.CastFinished, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL, Vector2.Zero, world.NowSec, in world);
                    ClearMatchingEffects(MechanicTriggerKind.CastStarted, ev.ActionId, ev.ActorObjectId);
                    break;
                case CombatEventKind.ActionEffect:
                    FireTrigger(MechanicTriggerKind.EventCast, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL,
                        ev.EffectPositionYalms is { } ep2 ? new Vector2(ep2.X, ep2.Z) : Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.Headmarker:
                    FireTrigger(MechanicTriggerKind.Headmarker, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.Tether:
                    FireTrigger(MechanicTriggerKind.Tether, ev.ActionId, 0u, ev.ActorObjectId, ev.TargetObjectId ?? 0UL, Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.StatusApplied:
                    FireTrigger(MechanicTriggerKind.StatusGained, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.StatusRemoved:
                    FireTrigger(MechanicTriggerKind.StatusLost, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, ev.TargetObjectId ?? ev.ActorObjectId, Vector2.Zero, world.NowSec, in world);
                    ClearMatchingEffects(MechanicTriggerKind.StatusGained, ev.ActionId, ev.TargetObjectId ?? ev.ActorObjectId);
                    break;
                case CombatEventKind.NpcYell:
                    FireTrigger(MechanicTriggerKind.NpcYell, ev.ActionId, 0u, ev.ActorObjectId, 0UL, Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.MapEffect:
                    FireTrigger(MechanicTriggerKind.MapEffect, ev.ActionId, ev.AuxiliaryValue & 0xFFu, 0UL, 0UL, Vector2.Zero, world.NowSec, in world);
                    break;
                case CombatEventKind.DirectorUpdate:
                    FireTrigger(MechanicTriggerKind.DirectorUpdate, ev.ActionId, ev.AuxiliaryValue, ev.ActorObjectId, 0UL, Vector2.Zero, world.NowSec, in world);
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
                ActivateRule(i, 0UL, 0UL, Vector2.Zero, world.NowSec, in world);
            }
        }

        for (var i = _activeCount - 1; i >= 0; i--)
        {
            if (world.NowSec > _activeEffects[i].EndSec + 0.1f)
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
        Vector2 explicitLocXZ, float nowSec, in EncounterWorldView world)
    {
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

    private void ActivateRule(int ruleIndex, ulong sourceId, ulong targetId, Vector2 explicitLocXZ, float nowSec, in EncounterWorldView world)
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
            facing = src.FacingRad;

        switch (def.OriginSource)
        {
            case MechanicOriginSource.FixedPoint:
                origin = def.FixedOrigin?.ToVector2() ?? Vector2.Zero;
                break;
            case MechanicOriginSource.TargetActor:
                origin = world.TryFindActor(targetId, out var dst) ? dst.PosXZ : (explicitLocXZ.LengthSquared() > 1e-4f ? explicitLocXZ : src.PosXZ);
                break;
            case MechanicOriginSource.CastLocation:
                origin = explicitLocXZ.LengthSquared() > 1e-4f ? explicitLocXZ : src.PosXZ;
                break;
            default:
                origin = src.PosXZ;
                break;
        }

        var duration = MathF.Max(0.1f, def.DurationSec);
        // 与 AutoHazardSensor 口径对齐：读条型危险原语的 StartSec 指向快照结算窗口，避免整段读条被误判为 0s 死线。
        var startSec = def.Trigger.Kind == MechanicTriggerKind.CastStarted
            && duration > 0.5f
            && def.Action is MechanicActionKind.Hazard or MechanicActionKind.Spread
            ? nowSec + MathF.Max(0f, duration - 0.35f)
            : nowSec;

        _activeEffects[_activeCount++] = new ActiveEffect
        {
            RuleIndex = ruleIndex,
            NumericId = r.NumericId ^ unchecked((uint)sourceId),
            SourceEntityId = sourceId,
            TargetEntityId = targetId,
            OriginXZ = origin,
            FacingRad = facing,
            StartSec = startSec,
            EndSec = nowSec + duration,
            IsActive = true
        };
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

    private bool IsRuleEligible(CompiledRule r)
    {
        if (!r.IsGlobal && !string.Equals(r.StageId, _currentStageId, StringComparison.Ordinal))
            return false;
        if (!string.IsNullOrWhiteSpace(r.Def.StrategyFilter) &&
            !string.Equals(r.Def.StrategyFilter, _activeStrategyId, StringComparison.OrdinalIgnoreCase))
            return false;
        return true;
    }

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

    private static CompiledRule Compile(MechanicRuleDef def, string stageId, bool isGlobal)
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
        return new CompiledRule
        {
            Def = def, StageId = stageId, IsGlobal = isGlobal,
            NumericId = unchecked((uint)MechanicsMath.Fnv1a64(def.RuleId)),
            PolygonBuffer = buf, PolygonCount = count
        };
    }
}
