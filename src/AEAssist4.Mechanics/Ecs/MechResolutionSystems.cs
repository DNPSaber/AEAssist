using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Mechanics;

/// <summary>S3 声明式触发规则系统（覆盖 85%+ 常规机制，纯 C# 蓝图驱动）。</summary>
public static class TriggerRuleSystem
{
    /// <summary>根据事件、地砖三态、控场极性与配对选敌规则更新机制世界。</summary>
    public static void Run(MechWorld world, DutyEcsBlueprint blueprint, ReadOnlySpan<MechEvent> events)
    {
        EnsureTileGridSlots(world, blueprint);

        for (var e = 0; e < events.Length; e++)
        {
            ref readonly var ev = ref events[e];
            ApplySingleEvent(world, blueprint, in ev, arenaModifierOnly: false);
        }

        EvaluatePlayerStillnessPolarity(world, blueprint);
        EvaluateTargetRules(world, blueprint);
    }

    /// <summary>将单条事件即时应用至机制世界（<paramref name="arenaModifierOnly"/> 为 true 时仅触发场地修改器规则）。</summary>
    public static bool ApplySingleEvent(MechWorld world, DutyEcsBlueprint blueprint, in MechEvent ev, bool arenaModifierOnly)
    {
        var touchedArena = false;
        if (ev.Kind == MechEventKind.MapEffect)
            touchedArena |= ProcessTileGridMapEffect(world, blueprint, (byte)(ev.Id & 0xFFu), ev.AuxParam, ev.TimeSec, arenaModifierOnly);

        var hasTag = TryResolveSemanticTag(world, blueprint, in ev, out var tag, out var actionFact, out var matchedDataId);
        for (var r = 0; r < blueprint.TriggerRules.Count; r++)
        {
            var rule = blueprint.TriggerRules[r];
            if (rule.OnEvent != ev.Kind)
                continue;
            if (arenaModifierOnly && rule.Action is not (TriggerActionKind.SetArenaModifier or TriggerActionKind.ClearArenaModifier))
                continue;

            var matched = rule.MatchOidDataId != 0u
                ? matchedDataId == rule.MatchOidDataId
                : (hasTag && rule.MatchTag == tag);
            if (!matched)
                continue;

            ApplyRule(world, rule, in ev, actionFact);
            if (rule.Action is TriggerActionKind.SetArenaModifier or TriggerActionKind.ClearArenaModifier)
                touchedArena = true;
        }
        return touchedArena;
    }

    private static void EnsureTileGridSlots(MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (world.TileGridCount > 0 || blueprint.TileGrids.Count == 0)
            return;
        var count = Math.Min(blueprint.TileGrids.Count, MechWorld.MaxTileGrids);
        for (var i = 0; i < count; i++)
        {
            world.TileGrids[i] = new TileGridRuntimeComp
            {
                GridDefId = (ushort)i,
                WarnMask = 0u,
                BrokenMask = 0u
            };
        }
        world.TileGridCount = count;
    }

    private static bool ProcessTileGridMapEffect(
        MechWorld world,
        DutyEcsBlueprint blueprint,
        byte index,
        uint state,
        float timeSec,
        bool arenaModifierOnly)
    {
        EnsureTileGridSlots(world, blueprint);
        var touched = false;
        var count = Math.Min(world.TileGridCount, blueprint.TileGrids.Count);
        for (var g = 0; g < count; g++)
        {
            var def = blueprint.TileGrids[g];
            var isBroken = ContainsState(def.BrokenStates, state);
            var isRestore = !isBroken && ContainsState(def.RestoreStates, state);
            var isWarn = !isBroken && !isRestore && ContainsState(def.WarnStates, state);
            if (!isBroken && !isRestore && !isWarn)
                continue;

            ref var rt = ref world.TileGrids[g];
            var cellCount = Math.Min(def.Cells.Length, 32);
            for (var c = 0; c < cellCount; c++)
            {
                var cell = def.Cells[c];
                if (cell.MapEffectIndex != index)
                    continue;

                var bit = 1u << c;
                if (isBroken)
                {
                    rt.BrokenMask |= bit;
                    rt.WarnMask &= ~bit;
                    touched = true;
                }
                else if (isRestore)
                {
                    rt.BrokenMask &= ~bit;
                    rt.WarnMask &= ~bit;
                    touched = true;
                }
                else if (!arenaModifierOnly)
                {
                    rt.WarnMask |= bit;
                    var endSec = timeSec + MathF.Max(0.1f, def.WarnLeadTimeSec);
                    var h = world.Spawn(LifecycleScope.Timed, expireAtSec: endSec);
                    if (h.IsNull)
                        continue;
                    var hIdx = world.Hazards.TryAddOrReplace(h.Index, 1.5f, world, out var evicted);
                    if (evicted != ushort.MaxValue)
                        world.EvictSlotMetadata(evicted);
                    if (hIdx < 0)
                        continue;
                    world.SetMaskBit(h.Index, MechCompMask.Hazard);
                    world.Hazards.Shape[hIdx] = HazardShape.Rect;
                    world.Hazards.Source[hIdx] = MechRuleSource.FactRule;
                    world.Hazards.Certainty[hIdx] = HazardCertainty.DeterministicStatic;
                    world.Hazards.OriginXZ[hIdx] = new Vector2(cell.CenterX, cell.CenterZ);
                    world.Hazards.FacingRad[hIdx] = cell.RotationRad;
                    world.Hazards.Param1[hIdx] = cell.HalfHeight;
                    world.Hazards.Param2[hIdx] = cell.HalfWidth;
                    world.Hazards.Param3[hIdx] = cell.HalfHeight;
                    world.Hazards.StartSec[hIdx] = timeSec;
                    world.Hazards.EndSec[hIdx] = endSec;
                    world.Hazards.DangerWeight[hIdx] = 1.5f;
                    world.Hazards.HazardId[hIdx] = 0x7100_1000u + (uint)c;
                }
            }
        }
        return touched;
    }

    private static bool TryResolveSemanticTag(
        MechWorld world,
        DutyEcsBlueprint blueprint,
        in MechEvent ev,
        out ushort tag,
        out ActionFact? actionFact,
        out uint matchedDataId)
    {
        tag = 0;
        actionFact = null;
        matchedDataId = 0u;
        switch (ev.Kind)
        {
            case MechEventKind.CastStarted:
            case MechEventKind.CastFinished:
            case MechEventKind.CastInterrupted:
            case MechEventKind.EventCast:
                if (blueprint.TryFindAction(ev.Id, out var af))
                {
                    tag = af.SemanticTag;
                    actionFact = af;
                    return true;
                }
                return false;
            case MechEventKind.StatusGain:
            case MechEventKind.StatusLose:
                if (blueprint.TryFindStatus(ev.Id, out var sf, out _))
                {
                    tag = sf.SemanticTag;
                    return true;
                }
                return false;
            case MechEventKind.MapEffect:
                if (blueprint.TryFindMapEffect((byte)(ev.Id & 0xFFu), ev.AuxParam, out var mf))
                {
                    tag = mf.SemanticTag;
                    return true;
                }
                return false;
            case MechEventKind.DirectorUpdate:
                if (blueprint.TryFindDirectorUpdate(ev.Id, ev.AuxParam, out var df))
                {
                    tag = df.SemanticTag;
                    return true;
                }
                return false;
            case MechEventKind.ActorCreated:
            case MechEventKind.ActorDeath:
            case MechEventKind.ActorDestroyed:
            {
                var dataId = ev.Id;
                if (dataId == 0u)
                {
                    var actorIdx = world.Actors.FindIndex(ev.SourceEntityId);
                    if (actorIdx >= 0)
                        dataId = world.Actors.DataId[actorIdx];
                }
                matchedDataId = dataId;
                if (dataId != 0u && blueprint.TryFindOid(dataId, out var of))
                {
                    tag = of.SemanticTag;
                    return true;
                }
                return dataId != 0u;
            }
            case MechEventKind.EventIcon:
                if (blueprint.TryFindIcon(ev.Id, out var ic))
                {
                    tag = ic.SemanticTag;
                    return true;
                }
                return false;
            default:
                return false;
        }
    }

    private static void EvaluatePlayerStillnessPolarity(MechWorld world, DutyEcsBlueprint blueprint)
    {
        var mode = WorldSpecialMode.None;
        var bestStartSec = 0f;
        var bestEndSec = 0f;
        if (world.PlayerEntityId != 0UL)
        {
            for (var s = 0; s < world.ActiveStatusCount; s++)
            {
                world.GetActiveStatusAt(s, out var eid, out var sid, out var stStart, out var stEnd);
                if (eid != world.PlayerEntityId)
                    continue;
                if (!blueprint.TryFindStatus(sid, out var sf, out _))
                    continue;
                if (sf.Polarity == StatusFactPolarity.Pyretic)
                {
                    mode = WorldSpecialMode.Pyretic;
                    bestStartSec = stStart;
                    bestEndSec = stEnd;
                    break;
                }
                if (sf.Polarity == StatusFactPolarity.NoMovement && mode != WorldSpecialMode.NoMovement)
                {
                    mode = WorldSpecialMode.NoMovement;
                    bestStartSec = stStart;
                    bestEndSec = stEnd;
                }
                else if (sf.Polarity == StatusFactPolarity.Freezing && mode == WorldSpecialMode.None)
                {
                    mode = WorldSpecialMode.Freezing;
                    bestStartSec = stStart;
                    bestEndSec = stEnd;
                }
            }
        }

        if (mode != WorldSpecialMode.None)
        {
            var effStart = bestStartSec > 0f && float.IsFinite(bestStartSec) ? bestStartSec : world.NowSec;
            var effEnd = float.IsFinite(bestEndSec) && bestEndSec > effStart ? bestEndSec : float.PositiveInfinity;
            world.ActiveSpecialMode = mode;
            world.ActiveSpecialStartSec = effStart;
            world.ActiveSpecialEndSec = effEnd;
            world.ActiveStillnessWindow = mode is WorldSpecialMode.Pyretic or WorldSpecialMode.NoMovement
                ? new StillnessWindowSpec
                {
                    IsActive = true,
                    Mode = mode,
                    StartSec = effStart,
                    ScheduledEndSec = float.IsFinite(effEnd) ? effEnd : effStart + 1.0f,
                    StatusRemovedOrResolved = false
                }
                : default;
        }
        else
        {
            world.ActiveSpecialMode = WorldSpecialMode.None;
            world.ActiveSpecialStartSec = 0f;
            world.ActiveSpecialEndSec = 0f;
            world.ActiveStillnessWindow = default;
        }
    }

    private static void ApplyRule(MechWorld world, TriggerRule rule, in MechEvent ev, ActionFact? actionFact)
    {
        switch (rule.Action)
        {
            case TriggerActionKind.SpawnHazard:
            {
                if (actionFact is not { } af)
                    return;
                var endSec = ev.EndSec > ev.TimeSec
                    ? ev.EndSec
                    : ev.TimeSec + MathF.Max(0.2f, rule.DurationSec > 0f ? rule.DurationSec : af.DefaultDurationSec);
                var castSeq = ev.Kind == MechEventKind.CastStarted
                    ? world.GetLatestCastSeq(ev.SourceEntityId, ev.Id)
                    : 0u;
                byte ltFlags = rule.ClearOnEventCast ? (byte)2 : (byte)0;
                var h = world.Spawn(
                    rule.Scope,
                    expireAtSec: endSec,
                    boundEntityId: ev.SourceEntityId,
                    boundActionId: ev.Id,
                    castInstanceSeq: castSeq,
                    lifetimeFlags: ltFlags);
                if (h.IsNull)
                    return;
                var hIdx = world.Hazards.TryAddOrReplace(h.Index, rule.DangerWeight, world, out var evicted);
                if (evicted != ushort.MaxValue)
                    world.EvictSlotMetadata(evicted);
                if (hIdx < 0)
                    return;
                world.SetMaskBit(h.Index, MechCompMask.Hazard);
                var casterIdx = world.Actors.FindIndex(ev.SourceEntityId);
                var casterPos = casterIdx >= 0
                    ? world.Actors.PosXZ[casterIdx]
                    : (ev.HasSourcePos ? ev.SourcePosXZ : (ev.HasPos ? ev.PosXZ : Vector2.Zero));
                var castLoc = ev.HasPos ? ev.PosXZ : casterPos;
                var origin = af.Origin switch
                {
                    AoeOriginSource.SourceActor => casterPos,
                    AoeOriginSource.TargetActor => (ev.TargetEntityId != 0UL && world.Actors.FindIndex(ev.TargetEntityId) is var tIdx && tIdx >= 0)
                        ? world.Actors.PosXZ[tIdx]
                        : castLoc,
                    _ => castLoc
                };
                var facing = ev.FacingRad;
                var param1 = af.Param1;
                var shape = af.IsCharge ? HazardShape.Rect : af.Shape;

                if (af.IsCharge)
                {
                    var delta = castLoc - casterPos;
                    var dist = delta.Length();
                    if (dist > 0.1f)
                    {
                        origin = casterPos;
                        facing = MechanicsMath.FacingFromDirection(delta);
                        param1 = dist;
                    }
                }

                var hazardId = castSeq != 0u ? (af.ActionId ^ (castSeq * 2654435761u)) : af.ActionId;
                world.Hazards.Shape[hIdx] = shape;
                world.Hazards.Source[hIdx] = MechRuleSource.FactRule;
                world.Hazards.Certainty[hIdx] = HazardCertainty.DeterministicStatic;
                world.Hazards.ActionId[hIdx] = af.ActionId;
                world.Hazards.HazardId[hIdx] = hazardId;
                world.Hazards.OriginXZ[hIdx] = origin;
                world.Hazards.SecondaryXZ[hIdx] = castLoc;
                world.Hazards.FacingRad[hIdx] = facing;
                world.Hazards.Param1[hIdx] = param1;
                world.Hazards.Param2[hIdx] = af.Param2;
                world.Hazards.Param3[hIdx] = af.Param3;
                world.Hazards.StartSec[hIdx] = rule.Scope == LifecycleScope.BoundToCast && ev.Kind == MechEventKind.CastStarted
                    ? MathF.Max(ev.TimeSec, endSec - 0.35f)
                    : ev.TimeSec;
                world.Hazards.EndSec[hIdx] = endSec;
                world.Hazards.DangerWeight[hIdx] = rule.DangerWeight > 0f ? rule.DangerWeight : af.DangerWeight;
                world.Hazards.OwnerEntityId[hIdx] = ev.SourceEntityId;
                break;
            }
            case TriggerActionKind.SetArenaModifier:
            {
                if (rule.ArenaBounds is not { } bounds)
                    return;
                UpsertArenaModifier(
                    world,
                    rule.ModifierId,
                    rule.Priority,
                    rule.ArenaOp,
                    in bounds,
                    rule.RequiredPlayerYBelow ?? float.NaN,
                    rule.Scope,
                    ev.EndSec > ev.TimeSec ? ev.EndSec : float.PositiveInfinity);
                break;
            }
            case TriggerActionKind.ClearArenaModifier:
            {
                var existing = world.ArenaModifiers.FindByModifierId(rule.ModifierId);
                if (existing >= 0)
                    world.MarkDestroyBySlot(world.ArenaModifiers.DenseToSlot[existing]);
                break;
            }
            case TriggerActionKind.SetTellToken:
            {
                var slot = byte.MaxValue;
                var actorIdx = world.Actors.FindIndex(ev.TargetEntityId != 0UL ? ev.TargetEntityId : ev.SourceEntityId);
                if (actorIdx >= 0)
                    slot = world.Actors.PartySlot[actorIdx];
                var existing = world.TellTokens.Find(rule.TokenTag, slot);
                if (existing >= 0)
                {
                    world.TellTokens.ValueByte[existing] = rule.TokenValue;
                    world.TellTokens.RecordedAtSec[existing] = ev.TimeSec;
                    world.TellTokens.RefEntityId[existing] = ev.SourceEntityId;
                    return;
                }
                var h = world.Spawn(rule.Scope);
                if (h.IsNull)
                    return;
                var idx = world.TellTokens.TryAddOrGet(h.Index, world);
                if (idx < 0)
                    return;
                world.SetMaskBit(h.Index, MechCompMask.TellToken);
                world.TellTokens.TagId[idx] = rule.TokenTag;
                world.TellTokens.PartySlot[idx] = slot;
                world.TellTokens.ValueByte[idx] = rule.TokenValue;
                world.TellTokens.RefEntityId[idx] = ev.SourceEntityId;
                world.TellTokens.PosXZ[idx] = ev.PosXZ;
                world.TellTokens.FacingRad[idx] = ev.FacingRad;
                world.TellTokens.RecordedAtSec[idx] = ev.TimeSec;
                break;
            }
            case TriggerActionKind.SpawnDelayedWave:
            {
                if (actionFact is not { } af)
                    return;
                var fireAt = ev.EndSec > ev.TimeSec ? ev.EndSec : ev.TimeSec + MathF.Max(0.1f, rule.DurationSec);
                var h = world.Spawn(LifecycleScope.RunPersistent);
                if (h.IsNull)
                    return;
                var dIdx = world.DelayedSpawns.TryAddOrGet(h.Index, world);
                if (dIdx < 0)
                    return;
                world.SetMaskBit(h.Index, MechCompMask.DelayedSpawn);
                world.DelayedSpawns.SnapshotMode[dIdx] = rule.SnapshotMode;
                world.DelayedSpawns.Shape[dIdx] = af.Shape;
                world.DelayedSpawns.ActionId[dIdx] = af.ActionId;
                world.DelayedSpawns.WaveSequenceId[dIdx] = ev.Id;
                world.DelayedSpawns.RefEntityId[dIdx] = ev.SourceEntityId;
                world.DelayedSpawns.SnapshotOriginXZ[dIdx] = ev.PosXZ;
                world.DelayedSpawns.SnapshotFacingRad[dIdx] = ev.FacingRad;
                world.DelayedSpawns.Param1[dIdx] = af.Param1;
                world.DelayedSpawns.Param2[dIdx] = af.Param2;
                world.DelayedSpawns.Param3[dIdx] = af.Param3;
                world.DelayedSpawns.NextFireSec[dIdx] = fireAt;
                world.DelayedSpawns.IntervalSec[dIdx] = MathF.Max(0.1f, rule.WaveIntervalSec);
                world.DelayedSpawns.HazardDurationSec[dIdx] = MathF.Max(0.25f, af.DefaultDurationSec);
                world.DelayedSpawns.DangerWeight[dIdx] = rule.DangerWeight > 0f ? rule.DangerWeight : af.DangerWeight;
                world.DelayedSpawns.RemainingWaves[dIdx] = rule.WaveCount > 0 ? rule.WaveCount : (byte)1;
                break;
            }
        }
    }

    /// <summary>幂等新增或覆写指定 ModifierId 的场地修改器。</summary>
    public static void UpsertArenaModifier(
        MechWorld world,
        ushort modifierId,
        short priority,
        ArenaModifierOp op,
        in ArenaBoundsSpec bounds,
        float requiredPlayerYBelow,
        LifecycleScope scope = LifecycleScope.RunPersistent,
        float expireAtSec = float.PositiveInfinity)
    {
        var am = world.ArenaModifiers;
        var existing = am.FindByModifierId(modifierId);
        if (existing >= 0)
        {
            am.Priority[existing] = priority;
            am.Op[existing] = op;
            am.BoundsPoolIndex[existing] = am.StoreBounds(in bounds, am.BoundsPoolIndex[existing], world);
            am.RequiredPlayerYBelow[existing] = requiredPlayerYBelow;
            return;
        }

        var h = world.Spawn(scope, expireAtSec: expireAtSec);
        if (h.IsNull)
            return;
        var idx = am.TryAddOrGet(h.Index, world);
        if (idx < 0)
            return;
        world.SetMaskBit(h.Index, MechCompMask.ArenaModifier);
        am.ModifierId[idx] = modifierId;
        am.Priority[idx] = priority;
        am.Op[idx] = op;
        am.BoundsPoolIndex[idx] = am.StoreBounds(in bounds, ArenaModifierSoaTable.NoBoundsPool, world);
        am.RequiredPlayerYBelow[idx] = requiredPlayerYBelow;
    }

    private static void EvaluateTargetRules(MechWorld world, DutyEcsBlueprint blueprint)
    {
        if (blueprint.TargetRules.Count == 0 || world.PlayerEntityId == 0UL)
            return;

        for (var r = 0; r < blueprint.TargetRules.Count; r++)
        {
            var rule = blueprint.TargetRules[r];
            var hasSource = false;
            uint matchedOffset = 0u;

            for (var s = 0; s < world.ActiveStatusCount; s++)
            {
                world.GetActiveStatusAt(s, out var eid, out var sid);
                if (eid != world.PlayerEntityId)
                    continue;
                if (MatchesPlayerStatus(blueprint, rule, sid, out var off))
                {
                    hasSource = true;
                    matchedOffset = off;
                    break;
                }
            }

            if (hasSource)
            {
                var foundAliveMatched = false;
                for (var s = 0; s < world.ActiveStatusCount; s++)
                {
                    world.GetActiveStatusAt(s, out var eid, out var sid);
                    if (eid == world.PlayerEntityId)
                        continue;
                    if (!MatchesEnemyStatus(blueprint, rule, sid, out var off))
                        continue;

                    var actorIdx = world.Actors.FindIndex(eid);
                    var isAlive = actorIdx < 0 || (world.Actors.IsAlive(actorIdx) && (!rule.ExcludeAtOneHp || world.Actors.CurrentHp[actorIdx] > 1));
                    if (off == matchedOffset)
                    {
                        if (!isAlive)
                            continue;
                        foundAliveMatched = true;
                        EmitDirective(world, rule.MatchedDirective, eid, 0u, rule.Priority, rule.ReasonTag,
                            rule.BypassStatusDamageGate ? TargetDirectiveFlags.BypassStatusDamageGate : TargetDirectiveFlags.None);
                    }
                    else
                    {
                        EmitDirective(world, rule.UnmatchedWhenActive, eid, 0u, rule.Priority, rule.ReasonTag, TargetDirectiveFlags.None);
                    }
                }

                if (!foundAliveMatched)
                    world.EffectiveTargets.SuppressedEmptyExclusive = true;
            }
            else if (rule.ExcludeWhenInactive)
            {
                for (var s = 0; s < world.ActiveStatusCount; s++)
                {
                    world.GetActiveStatusAt(s, out var eid, out var sid);
                    if (eid == world.PlayerEntityId)
                        continue;
                    if (!MatchesEnemyStatus(blueprint, rule, sid, out _))
                        continue;
                    EmitDirective(world, TargetDirectiveKind.Forbidden, eid, 0u, rule.Priority, rule.ReasonTag, TargetDirectiveFlags.None);
                }
            }
        }
    }

    private static bool MatchesPlayerStatus(DutyEcsBlueprint blueprint, StatusPairTargetRule rule, uint statusId, out uint offset)
    {
        if (rule.PlayerStatusStart != 0u)
        {
            var len = rule.RangeLen > 0u ? rule.RangeLen : 1u;
            if (statusId >= rule.PlayerStatusStart && statusId < rule.PlayerStatusStart + len)
            {
                offset = statusId - rule.PlayerStatusStart;
                return true;
            }
            offset = 0u;
            return false;
        }
        return blueprint.TryFindStatus(statusId, out var sf, out offset) && sf.GroupId == rule.PlayerStatusGroup;
    }

    private static bool MatchesEnemyStatus(DutyEcsBlueprint blueprint, StatusPairTargetRule rule, uint statusId, out uint offset)
    {
        if (rule.EnemyStatusStart != 0u)
        {
            var len = rule.RangeLen > 0u ? rule.RangeLen : 1u;
            if (statusId >= rule.EnemyStatusStart && statusId < rule.EnemyStatusStart + len)
            {
                offset = statusId - rule.EnemyStatusStart;
                return true;
            }
            offset = 0u;
            return false;
        }
        return blueprint.TryFindStatus(statusId, out var sf, out offset) && sf.GroupId == rule.EnemyStatusGroup;
    }

    private static void EmitDirective(
        MechWorld world,
        TargetDirectiveKind kind,
        ulong entityId,
        uint dataId,
        short priority,
        ushort reasonTag,
        TargetDirectiveFlags flags)
    {
        var h = world.Spawn(LifecycleScope.Frame);
        if (h.IsNull)
            return;
        var idx = world.TargetDirectives.TryAddOrReplace(h.Index, priority, world, out var evicted);
        if (evicted != ushort.MaxValue)
            world.EvictSlotMetadata(evicted);
        if (idx < 0)
            return;
        world.SetMaskBit(h.Index, MechCompMask.TargetDirective);
        world.TargetDirectives.Kind[idx] = kind;
        world.TargetDirectives.Flags[idx] = flags;
        world.TargetDirectives.EntityId[idx] = entityId;
        world.TargetDirectives.DataId[idx] = dataId;
        world.TargetDirectives.Priority[idx] = priority;
        world.TargetDirectives.ReasonTagId[idx] = reasonTag;
    }

    private static bool ContainsState(uint[] states, uint value)
    {
        for (var i = 0; i < states.Length; i++)
        {
            if (states[i] == value)
                return true;
        }
        return false;
    }
}

/// <summary>S4 延迟生成系统：支持 CaptureAtSpawn/TrackEntityAtResolve 与 while 补帧防漏波。</summary>
public static class DelayedSpawnSystem
{
    /// <summary>推进所有到期的延迟波次并生成危险实例。</summary>
    public static void Run(MechWorld world)
    {
        var ds = world.DelayedSpawns;
        var now = world.NowSec;
        for (var i = 0; i < ds.Count; i++)
        {
            while (ds.RemainingWaves[i] > 0 && now >= ds.NextFireSec[i])
            {
                var origin = ds.SnapshotOriginXZ[i];
                var facing = ds.SnapshotFacingRad[i];
                var skip = false;

                if (ds.SnapshotMode[i] == MechSnapshotMode.TrackEntityAtResolve && ds.RefEntityId[i] != 0UL)
                {
                    var aIdx = world.Actors.FindIndex(ds.RefEntityId[i]);
                    if (aIdx < 0 || !world.Actors.IsAlive(aIdx))
                        skip = true;
                    else
                    {
                        origin = world.Actors.PosXZ[aIdx];
                        facing = world.Actors.FacingRad[aIdx];
                    }
                }

                if (!skip)
                {
                    var dur = MathF.Max(0.15f, ds.HazardDurationSec[i]);
                    var h = world.Spawn(LifecycleScope.Timed, expireAtSec: ds.NextFireSec[i] + dur);
                    if (!h.IsNull)
                    {
                        var hIdx = world.Hazards.TryAddOrReplace(h.Index, ds.DangerWeight[i], world, out var evicted);
                        if (evicted != ushort.MaxValue)
                            world.EvictSlotMetadata(evicted);
                        if (hIdx >= 0)
                        {
                            world.SetMaskBit(h.Index, MechCompMask.Hazard);
                            world.Hazards.Shape[hIdx] = ds.Shape[i];
                            world.Hazards.Source[hIdx] = MechRuleSource.FactRule;
                            world.Hazards.ActionId[hIdx] = ds.ActionId[i];
                            world.Hazards.HazardId[hIdx] = ds.WaveSequenceId[i];
                            world.Hazards.OriginXZ[hIdx] = origin;
                            world.Hazards.FacingRad[hIdx] = facing;
                            world.Hazards.Param1[hIdx] = ds.Param1[i];
                            world.Hazards.Param2[hIdx] = ds.Param2[i];
                            world.Hazards.Param3[hIdx] = ds.Param3[i];
                            world.Hazards.StartSec[hIdx] = ds.NextFireSec[i];
                            world.Hazards.EndSec[hIdx] = ds.NextFireSec[i] + dur;
                            world.Hazards.DangerWeight[hIdx] = ds.DangerWeight[i];
                            world.Hazards.OwnerEntityId[hIdx] = ds.RefEntityId[i];
                        }
                    }
                }

                ds.SnapshotOriginXZ[i] += ds.StepDeltaXZ[i];
                ds.NextFireSec[i] += MathF.Max(0.05f, ds.IntervalSec[i]);
                ds.RemainingWaves[i]--;
            }

            if (ds.RemainingWaves[i] == 0)
                world.MarkDestroyBySlot(ds.DenseToSlot[i]);
        }

        world.FlushDestroyQueue();
    }
}
