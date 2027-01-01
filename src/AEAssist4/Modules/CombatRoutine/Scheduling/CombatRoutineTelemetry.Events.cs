using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.CombatRoutine;

// 从同一帧输出战斗事件、丢失标记与受限实体快照。
internal sealed partial class CombatRoutineTelemetry
{
    internal void EmitFrameEventsAndLoss(in CombatFrame frame)
    {
        if (!CombatLog.IsActive)
            return;

        var loss = frame.Events.Loss;
        if (loss.Kind != EventLossKind.Complete)
        {
            var now = frame.Header.SampledAtMs;
            var shouldEmitLoss = loss.Kind == EventLossKind.Partial
                || _lastEventLossKind != loss.Kind
                || now - _lastEventLossLoggedMs >= 5_000;
            _lastEventLossKind = loss.Kind;
            if (shouldEmitLoss)
            {
                _lastEventLossLoggedMs = now;
                CombatLog.Warning(
                    CombatLogCategory.Frame,
                    "frame.event_loss",
                    nameof(CombatRoutineService),
                    loss.Reason,
                    CombatLog.Field("kind", loss.Kind == EventLossKind.Partial ? "partial" : "unavailable"),
                    CombatLog.Field("reason", loss.Reason),
                    CombatLog.Field("windowStartMs", frame.Events.WindowStartMs),
                    CombatLog.Field("windowEndMs", frame.Events.WindowEndMs));
            }
        }
        else
        {
            _lastEventLossKind = EventLossKind.Complete;
        }

        _sameFrameStatusAppliedKeys.Clear();
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var evt = ref events[i];
            if (evt.Kind == CombatEventKind.StatusApplied && evt.ActionId != 0u)
                _sameFrameStatusAppliedKeys.Add((evt.TargetObjectId ?? evt.ActorObjectId, evt.ActionId));
            if (!TryClassifyEncounterEvent(in frame, in evt, out var level, out var kindName))
                continue;

            var fields = BuildEncounterEventFields(in frame, in evt, kindName);
            CombatLog.Write(
                level,
                CombatLogCategory.Enc,
                "enc.event",
                nameof(CombatRoutineService),
                null,
                fields);
        }
    }

    private CombatLogField[] BuildEncounterEventFields(
        in CombatFrame frame,
        in CombatEvent evt,
        string kindName)
    {
        var list = new List<CombatLogField>(28)
        {
            CombatLog.Field("kind", kindName),
            CombatLog.Field("actorId", evt.ActorObjectId),
            CombatLog.Field("actionId", (long)evt.ActionId),
            CombatLog.Field("observedAtMs", evt.ObservedAtMs),
            CombatLog.Field("seq", evt.SourceSequence),
            evt.TargetObjectId.HasValue
                ? CombatLog.Field("targetId", evt.TargetObjectId.Value)
                : CombatLog.FieldNull("targetId"),
            CombatLog.Field("aux", (long)evt.AuxiliaryValue),
        };

        if (evt.ActionId != 0u && Data is not null)
        {
            var actionName = evt.Kind is CombatEventKind.StatusApplied or CombatEventKind.StatusRemoved
                ? Data.GetStatusName(evt.ActionId)
                : evt.Kind is CombatEventKind.CastStarted
                    or CombatEventKind.CastFinished
                    or CombatEventKind.CastCancelled
                    or CombatEventKind.ActionEffect
                    ? Data.GetActionName(evt.ActionId)
                    : null;
            if (!string.IsNullOrWhiteSpace(actionName))
                list.Add(CombatLog.Field("actionName", actionName));
        }

        if (evt.ActorObjectId != 0UL
            && TryFindActorSnapshot(in frame, evt.ActorObjectId, out var actorEntity, out var actorIsEntity, out var actorPos, out var actorRot))
        {
            if (actorIsEntity)
            {
                if (actorEntity.DataId > 0u)
                    list.Add(CombatLog.Field("actorDataId", (long)actorEntity.DataId));
                if (actorEntity.BattleNpcNameId is > 0u and var actorBnpcNameId)
                    list.Add(CombatLog.Field("actorBnpcNameId", (long)actorBnpcNameId));
                if (actorEntity.HitboxRadiusYalms is { } actorHitbox && float.IsFinite(actorHitbox))
                    list.Add(CombatLog.Field("actorHitbox", Round3(actorHitbox)));
                if (actorEntity.IsTargetable == false)
                    list.Add(CombatLog.Field("actorTargetable", false));
            }

            if (actorPos is { } ap && IsFiniteVec3(ap))
            {
                list.Add(CombatLog.Field("actorX", Round3(ap.X)));
                list.Add(CombatLog.Field("actorY", Round3(ap.Y)));
                list.Add(CombatLog.Field("actorZ", Round3(ap.Z)));
            }

            if (actorRot is { } ar && float.IsFinite(ar))
                list.Add(CombatLog.Field("actorRot", Round3(ar)));

            if (actorIsEntity
                && evt.Kind is CombatEventKind.CastStarted or CombatEventKind.CastFinished or CombatEventKind.CastCancelled
                && evt.ActionId != 0u
                && actorEntity.CastActionId == evt.ActionId)
            {
                if (actorEntity.CastLocation is { } cp && IsFiniteVec3(cp))
                {
                    list.Add(CombatLog.Field("castX", Round3(cp.X)));
                    list.Add(CombatLog.Field("castY", Round3(cp.Y)));
                    list.Add(CombatLog.Field("castZ", Round3(cp.Z)));
                }

                if (actorEntity.CastRotation is { } cr && float.IsFinite(cr))
                    list.Add(CombatLog.Field("castRot", Round3(cr)));

                if (actorEntity.CastTotalMs is { } castTotalMs && castTotalMs > 0L)
                    list.Add(CombatLog.Field("castTotalMs", castTotalMs));

                if (actorEntity.CastRemainingMs is { } castRemMs)
                    list.Add(CombatLog.Field("castRemMs", castRemMs));
            }
        }

        if (evt.Kind == CombatEventKind.CastStarted
            && evt.ActionId != 0u
            && Data is not null
            && Data.TryGetActionGeometry(evt.ActionId, out var geom))
        {
            list.Add(CombatLog.Field("castType", (long)geom.CastType));
            list.Add(CombatLog.Field("effectRange", (long)geom.EffectRange));
            list.Add(CombatLog.Field("xAxis", (long)geom.XAxisModifier));
            list.Add(CombatLog.Field("omenId", (long)geom.OmenId));
            list.Add(CombatLog.Field("targetArea", geom.TargetArea));
        }

        if (evt.EffectPositionYalms is { } ep && IsFiniteVec3(ep))
        {
            list.Add(CombatLog.Field("effectX", Round3(ep.X)));
            list.Add(CombatLog.Field("effectY", Round3(ep.Y)));
            list.Add(CombatLog.Field("effectZ", Round3(ep.Z)));
        }

        if (evt.Kind == CombatEventKind.StatusApplied && evt.ActionId != 0u)
        {
            var statusTargetId = evt.TargetObjectId ?? evt.ActorObjectId;
            var statuses = frame.Statuses.Span;
            var matchIndex = -1;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId != statusTargetId || st.StatusId != evt.ActionId)
                    continue;
                if (matchIndex < 0)
                    matchIndex = i;
                if (evt.ActorObjectId != 0UL && st.SourceObjectId == evt.ActorObjectId)
                {
                    matchIndex = i;
                    break;
                }
            }

            if (matchIndex >= 0)
            {
                ref readonly var st = ref statuses[matchIndex];
                if (st.ExtraParam is > 0 and var extraParam)
                    list.Add(CombatLog.Field("extraParam", (long)extraParam));
                if (st.Stacks is { } stacks)
                    list.Add(CombatLog.Field("stacks", (long)stacks));
                if (st.RemainingMs is > 0 and var durationMs)
                    list.Add(CombatLog.Field("durationMs", durationMs));
            }
        }

        if (evt.Kind == CombatEventKind.ActionEffect && evt.TargetsLocalPlayer)
            list.Add(CombatLog.Field("hitsPlayer", true));

        if (evt.TargetObjectId is > 0UL and var targetId
            && TryFindActorSnapshot(in frame, targetId, out _, out _, out var targetPos, out var targetRot))
        {
            if (targetPos is { } tp && IsFiniteVec3(tp))
            {
                list.Add(CombatLog.Field("targetX", Round3(tp.X)));
                list.Add(CombatLog.Field("targetY", Round3(tp.Y)));
                list.Add(CombatLog.Field("targetZ", Round3(tp.Z)));
            }

            if (targetRot is { } tr && float.IsFinite(tr))
                list.Add(CombatLog.Field("targetRot", Round3(tr)));
        }

        return list.ToArray();
    }

    private static bool TryFindActorSnapshot(
        in CombatFrame frame,
        ulong objectId,
        out EntitySnapshot entity,
        out bool isEntity,
        out System.Numerics.Vector3? pos,
        out float? rot)
    {
        if (objectId == frame.Player.ObjectId && frame.Player.ObjectId != 0UL)
        {
            entity = default;
            isEntity = false;
            pos = frame.Player.PositionYalms;
            rot = frame.Player.FacingRadians;
            return true;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var e = ref entities[i];
            if (e.ObjectId == objectId)
            {
                entity = e;
                isEntity = true;
                pos = e.PositionYalms;
                rot = e.FacingRadians;
                return true;
            }
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var p = ref party[i];
            if (p.ObjectId == objectId)
            {
                entity = default;
                isEntity = false;
                pos = p.PositionYalms;
                rot = p.FacingRadians;
                return true;
            }
        }

        entity = default;
        isEntity = false;
        pos = null;
        rot = null;
        return false;
    }

    private static bool IsFiniteVec3(System.Numerics.Vector3 v)
        => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static double Round3(float v) => Math.Round(v, 3);

    internal static bool TryClassifyEncounterEvent(
        in CombatFrame frame,
        in CombatEvent evt,
        out CombatLogLevel level,
        out string kindName)
    {
        switch (evt.Kind)
        {
            case CombatEventKind.Headmarker:
                level = CombatLogLevel.Info; kindName = "Headmarker"; return true;
            case CombatEventKind.Tether:
                level = CombatLogLevel.Info; kindName = "Tether"; return true;
            case CombatEventKind.TetherBroken:
                level = CombatLogLevel.Info; kindName = "TetherBroken"; return true;
            case CombatEventKind.MapEffect:
                level = CombatLogLevel.Info; kindName = "MapEffect"; return true;
            case CombatEventKind.DirectorUpdate:
                level = CombatLogLevel.Info; kindName = "DirectorUpdate"; return true;
            case CombatEventKind.EventObjectState:
                level = CombatLogLevel.Info; kindName = "EventObjectState"; return true;
            case CombatEventKind.NpcYell:
                level = CombatLogLevel.Info; kindName = "NpcYell"; return true;
            case CombatEventKind.EventVfx:
                level = CombatLogLevel.Info; kindName = "EventVfx"; return true;
            case CombatEventKind.LegacyMapEffect:
                level = CombatLogLevel.Info; kindName = "LegacyMapEffect"; return true;
            case CombatEventKind.PlayActionTimeline:
                level = CombatLogLevel.Debug; kindName = "PlayActionTimeline"; return true;
            case CombatEventKind.EventObjectAnimation:
                level = CombatLogLevel.Debug; kindName = "EventObjectAnimation"; return true;
            case CombatEventKind.CastStarted:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastStarted"; return true;
            case CombatEventKind.CastFinished:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastFinished"; return true;
            case CombatEventKind.CastCancelled:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Info; kindName = "CastCancelled"; return true;
            case CombatEventKind.ActionEffect:
                if (IsFriendlyActor(in frame, evt.ActorObjectId) || evt.ActionId is 7 or 8)
                    break;
                level = CombatLogLevel.Debug; kindName = "ActionEffect"; return true;
            case CombatEventKind.StatusApplied:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Debug; kindName = "StatusApplied"; return true;
            case CombatEventKind.StatusRemoved:
                if (IsFriendlyActor(in frame, evt.ActorObjectId))
                    break;
                level = CombatLogLevel.Debug; kindName = "StatusRemoved"; return true;
        }

        level = default;
        kindName = string.Empty;
        return false;
    }

    private static bool IsFriendlyActor(in CombatFrame frame, ulong objectId)
    {
        // 0 与 0xE0000000 表示环境/无施法者状态（如场地毒池 DoT），不得视作友方施法者过滤。
        if (objectId is 0 or 0xE0000000)
            return false;
        if (objectId == frame.Player.ObjectId)
            return true;
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    internal void ObserveEncounterTelemetry(in CombatFrame frame)
    {
        if (!CombatLog.IsActive)
            return;

        var inCombat = frame.Encounter.InCombat == true;

        if (frame.Encounter.WeatherId is > 0 and var currentWeather)
        {
            if (inCombat && _lastObservedWeatherId is { } prevWeather && prevWeather != currentWeather)
            {
                CombatLog.Info(
                    CombatLogCategory.Enc,
                    "enc.weather",
                    nameof(CombatRoutineService),
                    null,
                    CombatLog.Field("prev", (long)prevWeather),
                    CombatLog.Field("next", (long)currentWeather));
            }
            _lastObservedWeatherId = currentWeather;
        }

        if (!inCombat)
            return;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.DataId == 0
                || entity.IsTargetable != true
                || entity.Category != CombatEntityCategory.Hostile
                || entity.IsHostile == false)
            {
                continue;
            }
            if (!_seenTargetDataIds.Add(entity.DataId))
                continue;

            string? name = null;
            if (Source.TryReadEntityName(entity.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName))
                name = liveName;
            else if (entity.BattleNpcNameId is > 0 and var nameId)
                name = Data?.GetBnpcName(nameId);

            var targetFields = new List<CombatLogField>(10)
            {
                CombatLog.Field("dataId", (long)entity.DataId),
                entity.BattleNpcNameId is { } bnpcNameId
                    ? CombatLog.Field("bnpcNameId", (long)bnpcNameId)
                    : CombatLog.FieldNull("bnpcNameId"),
                CombatLog.Field("name", string.IsNullOrWhiteSpace(name) ? null : name),
            };
            if (entity.ObjectId != 0UL)
                targetFields.Add(CombatLog.Field("objectId", entity.ObjectId));
            if (entity.PositionYalms is { } tPos && IsFiniteVec3(tPos))
            {
                targetFields.Add(CombatLog.Field("x", Round3(tPos.X)));
                targetFields.Add(CombatLog.Field("y", Round3(tPos.Y)));
                targetFields.Add(CombatLog.Field("z", Round3(tPos.Z)));
            }
            if (entity.HitboxRadiusYalms is { } tHitbox && float.IsFinite(tHitbox))
                targetFields.Add(CombatLog.Field("hitbox", Round3(tHitbox)));
            if (entity.IsBoss is { } isBoss)
                targetFields.Add(CombatLog.Field("isBoss", isBoss));
            if (entity.MaxHp is { } maxHp && maxHp > 0u)
                targetFields.Add(CombatLog.Field("maxHp", (long)maxHp));

            CombatLog.Write(
                CombatLogLevel.Info,
                CombatLogCategory.Enc,
                "enc.target_seen",
                nameof(CombatRoutineService),
                null,
                targetFields.ToArray());
        }

        EmitPartyTargetSeen(in frame);
        ObserveStatusExtraParamChanges(in frame);
        EmitActorSnapshotIfDue(in frame);
    }

    private void EmitPartyTargetSeen(in CombatFrame frame)
    {
        if (frame.Player.ObjectId != 0UL && _seenPartyObjectIds.Add(frame.Player.ObjectId))
        {
            var name = Source.TryReadEntityName(frame.Player.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName)
                ? liveName
                : "Player";
            var partyPos = frame.Player.PartyPosition != PartyPosition.None
                ? frame.Player.PartyPosition
                : CurrentPartyPosition;
            EmitPlayerTargetSeenFields(
                frame.Player.ObjectId,
                frame.Player.JobId,
                partyPos,
                name,
                frame.Player.MaxHp,
                frame.Player.PositionYalms,
                frame.Player.FacingRadians,
                isTargetable: true);
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || !_seenPartyObjectIds.Add(member.ObjectId))
                continue;

            var name = Source.TryReadEntityName(member.ObjectId, out var liveName) && !string.IsNullOrWhiteSpace(liveName)
                ? liveName
                : $"Party{member.Slot}";
            EmitPlayerTargetSeenFields(
                member.ObjectId,
                member.JobId,
                member.ResolvedPartyPosition,
                name,
                member.MaxHp,
                member.PositionYalms,
                member.FacingRadians,
                member.IsTargetable);
        }
    }

    private static void EmitPlayerTargetSeenFields(
        ulong objectId,
        JobId? jobId,
        PartyPosition partyPos,
        string name,
        uint? maxHp,
        System.Numerics.Vector3? pos,
        float? facing,
        bool? isTargetable)
    {
        var fields = new List<CombatLogField>(12)
        {
            CombatLog.Field("entityKind", "player"),
            CombatLog.Field("actorId", objectId),
            CombatLog.Field("objectId", objectId),
            CombatLog.Field("name", name),
        };
        if (jobId is { } j)
            fields.Add(CombatLog.Field("jobId", j.ToString()));
        if (partyPos != PartyPosition.None)
            fields.Add(CombatLog.Field("partyPos", partyPos.ToShortCode()));
        if (maxHp is > 0u and var maxHpValue)
            fields.Add(CombatLog.Field("maxHp", (long)maxHpValue));
        if (pos is { } p && IsFiniteVec3(p))
        {
            fields.Add(CombatLog.Field("x", Round3(p.X)));
            fields.Add(CombatLog.Field("y", Round3(p.Y)));
            fields.Add(CombatLog.Field("z", Round3(p.Z)));
        }
        if (facing is { } f && float.IsFinite(f))
            fields.Add(CombatLog.Field("facing", Round3(f)));
        if (isTargetable is { } tgt)
            fields.Add(CombatLog.Field("isTargetable", tgt));

        CombatLog.Write(
            CombatLogLevel.Info,
            CombatLogCategory.Enc,
            "enc.target_seen",
            nameof(CombatRoutineService),
            null,
            fields.ToArray());
    }

    private void ObserveStatusExtraParamChanges(in CombatFrame frame)
    {
        var statuses = frame.Statuses.Span;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var st = ref statuses[i];
            if (st.StatusId == 0u || st.ExtraParam is not { } currentParam)
                continue;
            if (!IsTrackedStatusTarget(in frame, st.TargetObjectId))
                continue;

            var key = (st.TargetObjectId, st.StatusId);
            if (_trackedStatusExtraParams.TryGetValue(key, out var prevParam))
            {
                if (prevParam != currentParam)
                {
                    _trackedStatusExtraParams[key] = currentParam;
                    if (!_sameFrameStatusAppliedKeys.Contains(key))
                        EmitInPlaceStatusParamChange(in frame, in st, currentParam);
                }
            }
            else if (_trackedStatusExtraParams.Count < MaxTrackedStatusExtraParams)
            {
                _trackedStatusExtraParams[key] = currentParam;
            }
        }

        if (_trackedStatusExtraParams.Count == 0)
            return;

        if (statuses.Length == 0)
        {
            _trackedStatusExtraParams.Clear();
            return;
        }

        _staleStatusKeysScratch.Clear();
        foreach (var key in _trackedStatusExtraParams.Keys)
        {
            var stillPresent = false;
            for (var i = 0; i < statuses.Length; i++)
            {
                ref readonly var st = ref statuses[i];
                if (st.TargetObjectId == key.TargetId && st.StatusId == key.StatusId && st.ExtraParam.HasValue)
                {
                    stillPresent = true;
                    break;
                }
            }
            if (!stillPresent)
                _staleStatusKeysScratch.Add(key);
        }

        for (var i = 0; i < _staleStatusKeysScratch.Count; i++)
            _trackedStatusExtraParams.Remove(_staleStatusKeysScratch[i]);
        _staleStatusKeysScratch.Clear();
    }

    private static bool IsTrackedStatusTarget(in CombatFrame frame, ulong targetId)
    {
        if (targetId == 0UL)
            return false;
        if (targetId == frame.Player.ObjectId)
            return true;

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == targetId)
                return true;
        }

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == targetId)
                return entity.Category == CombatEntityCategory.Hostile || entity.IsBoss == true;
        }

        return false;
    }

    private void EmitInPlaceStatusParamChange(in CombatFrame frame, in StatusSnapshot st, ushort extraParam)
    {
        var fields = new List<CombatLogField>(10)
        {
            CombatLog.Field("kind", "StatusApplied"),
            CombatLog.Field("actorId", st.SourceObjectId ?? 0UL),
            CombatLog.Field("actionId", (long)st.StatusId),
            CombatLog.Field("targetId", st.TargetObjectId),
            CombatLog.Field("observedAtMs", frame.Header.SampledAtMs),
            CombatLog.Field("extraParam", (long)extraParam),
            CombatLog.Field("inPlaceParamChange", true),
        };
        if (Data is not null)
        {
            var statusName = Data.GetStatusName(st.StatusId);
            if (!string.IsNullOrWhiteSpace(statusName))
                fields.Add(CombatLog.Field("actionName", statusName));
        }
        if (st.Stacks is { } stacks)
            fields.Add(CombatLog.Field("stacks", (long)stacks));
        if (st.RemainingMs is > 0 and var durationMs)
            fields.Add(CombatLog.Field("durationMs", durationMs));

        CombatLog.Write(
            CombatLogLevel.Debug,
            CombatLogCategory.Enc,
            "enc.event",
            nameof(CombatRoutineService),
            null,
            fields.ToArray());
    }

    private void EmitActorSnapshotIfDue(in CombatFrame frame)
    {
        if (!_actorSnapshotGate.ShouldLog(frame.Header.SampledAtMs, ActorSnapshotPeriodMs))
            return;

        var items = new List<CombatLogField>(MaxActorSnapshotCount);

        if (frame.Player.ObjectId != 0UL && frame.Player.PositionYalms is { } pp && IsFiniteVec3(pp))
        {
            var pFields = new List<CombatLogField>(7)
            {
                CombatLog.Field("id", frame.Player.ObjectId),
                CombatLog.Field("x", Round3(pp.X)),
                CombatLog.Field("z", Round3(pp.Z)),
                CombatLog.Field("f", Round3(frame.Player.FacingRadians is { } pf && float.IsFinite(pf) ? pf : 0f)),
                CombatLog.Field("tgt", true),
                CombatLog.Field("kind", "player"),
            };
            if (frame.Player.CurrentHp is { } php)
                pFields.Add(CombatLog.Field("hp", (long)php));
            items.Add(CombatLogField.ItemObj(pFields));
        }

        var party = frame.Party.Span;
        for (var i = 0; i < party.Length && items.Count < MaxActorSnapshotCount; i++)
        {
            ref readonly var member = ref party[i];
            if (member.ObjectId == 0UL || member.ObjectId == frame.Player.ObjectId)
                continue;
            if (member.PositionYalms is not { } mp || !IsFiniteVec3(mp))
                continue;

            var mFields = new List<CombatLogField>(7)
            {
                CombatLog.Field("id", member.ObjectId),
                CombatLog.Field("x", Round3(mp.X)),
                CombatLog.Field("z", Round3(mp.Z)),
                CombatLog.Field("f", Round3(member.FacingRadians is { } mf && float.IsFinite(mf) ? mf : 0f)),
                CombatLog.Field("tgt", member.IsTargetable ?? true),
                CombatLog.Field("kind", "player"),
            };
            if (member.CurrentHp is { } mhp)
                mFields.Add(CombatLog.Field("hp", (long)mhp));
            items.Add(CombatLogField.ItemObj(mFields));
        }

        var entities = frame.Entities.Span;
        var hasPlayerPos = frame.Player.PositionYalms is { } playerPos && IsFiniteVec3(playerPos);
        var playerPosVal = hasPlayerPos ? frame.Player.PositionYalms!.Value : default;
        var inCombat = frame.Player.InCombat == true || frame.Encounter.InCombat == true;

        // 第一遍：始终优先记录 Boss、EventObj 与敌对实体，避免不可选中机制实体挤占主实体配额。
        for (var i = 0; i < entities.Length && items.Count < MaxActorSnapshotCount; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == 0UL || entity.ObjectId == frame.Player.ObjectId)
                continue;
            if (entity.PositionYalms is not { } ep || !IsFiniteVec3(ep))
                continue;

            string? kind = entity.IsBoss == true
                ? "boss"
                : entity.ObjectKind == EntityObjectKind.EventObj
                    ? "eventobj"
                    : entity.Category == CombatEntityCategory.Hostile
                        ? "helper"
                        : null;
            if (kind is null)
                continue;
            if (entity.IsDead == true && entity.IsBoss != true)
                continue;

            items.Add(BuildActorSnapshotField(in entity, ep, kind));
        }

        // 第二遍：战斗中在场地邻近范围（<= 60y）内补充记录非小队不可选中 BattleNpc 机制实体（如行进骑士/场地机关），
        // 携带 dataId / bnpcNameId / rf 供真机回放识别，并优先可见实体与施法实体且施加上限防止日志膨胀。
        if (inCombat && hasPlayerPos && items.Count < MaxActorSnapshotCount)
        {
            var mechanicLogged = 0;
            for (var pass = 0; pass < 2 && mechanicLogged < MaxUntargetableMechanicActorCount && items.Count < MaxActorSnapshotCount; pass++)
            {
                for (var i = 0; i < entities.Length && mechanicLogged < MaxUntargetableMechanicActorCount && items.Count < MaxActorSnapshotCount; i++)
                {
                    ref readonly var entity = ref entities[i];
                    if (entity.ObjectId == 0UL || entity.ObjectId == frame.Player.ObjectId)
                        continue;
                    if (entity.ObjectKind != EntityObjectKind.BattleNpc
                        || entity.IsTargetable != false
                        || entity.IsBoss == true
                        || entity.Category == CombatEntityCategory.Hostile
                        || entity.IsDead == true)
                    {
                        continue;
                    }
                    if (IsPartyMemberObjectId(entity.ObjectId, party))
                        continue;
                    if (entity.PositionYalms is not { } ep || !IsFiniteVec3(ep))
                        continue;

                    var dx = ep.X - playerPosVal.X;
                    var dz = ep.Z - playerPosVal.Z;
                    if ((dx * dx) + (dz * dz) > UntargetableMechanicActorMaxRangeSq)
                        continue;

                    var isPrimaryVisibleOrCasting = entity.RenderFlags == 0 || entity.IsCasting == true;
                    if (pass == 0 ? !isPrimaryVisibleOrCasting : isPrimaryVisibleOrCasting)
                        continue;

                    items.Add(BuildActorSnapshotField(in entity, ep, "mechanic", includeMechanicMetadata: true));
                    mechanicLogged++;
                }
            }
        }

        if (items.Count == 0)
            return;

        CombatLog.Write(
            CombatLogLevel.Debug,
            CombatLogCategory.Frame,
            "frame.actors",
            nameof(CombatRoutineService),
            null,
            CombatLogField.Arr("actors", items));
    }

    private static CombatLogField BuildActorSnapshotField(
        in EntitySnapshot entity,
        in System.Numerics.Vector3 ep,
        string kind,
        bool includeMechanicMetadata = false)
    {
        var eFields = new List<CombatLogField>(includeMechanicMetadata ? 10 : 8)
        {
            CombatLog.Field("id", entity.ObjectId),
            CombatLog.Field("x", Round3(ep.X)),
            CombatLog.Field("z", Round3(ep.Z)),
            CombatLog.Field("f", Round3(entity.FacingRadians is { } ef && float.IsFinite(ef) ? ef : 0f)),
            CombatLog.Field("tgt", entity.IsTargetable ?? false),
            CombatLog.Field("kind", kind),
        };
        if (entity.CurrentHp is { } ehp)
            eFields.Add(CombatLog.Field("hp", (long)ehp));
        if (entity.DataId > 0u)
            eFields.Add(CombatLog.Field("dataId", (long)entity.DataId));
        if (includeMechanicMetadata)
        {
            if (entity.BattleNpcNameId is > 0u and var bnpcNameId)
                eFields.Add(CombatLog.Field("bnpcNameId", (long)bnpcNameId));
            if (entity.RenderFlags is { } rf)
                eFields.Add(CombatLog.Field("rf", (long)rf));
        }
        return CombatLogField.ItemObj(eFields);
    }

    private static bool IsPartyMemberObjectId(ulong objectId, ReadOnlySpan<PartyMemberSnapshot> party)
    {
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    /// <summary>将扩展原生战斗事件（如 ActorControl 184 TargetVfx、SystemLogMessage）按 combat-log-v1 口径写入 enc.event。</summary>
    internal static void LogExtendedNativeEvent(in CombatFrame frame, in ExtendedCombatEvent extEv)
    {
        if (!CombatLog.IsActive)
            return;

        if (extEv.Kind == ExtendedCombatEventKind.TargetVfx)
        {
            var vfxId = extEv.ActionId != 0u ? extEv.ActionId : extEv.Param1;
            var list = new List<CombatLogField>(16)
            {
                CombatLog.Field("kind", "EventVfx"),
                CombatLog.Field("actorId", extEv.ActorObjectId),
                CombatLog.Field("actionId", (long)vfxId),
                CombatLog.Field("observedAtMs", extEv.ObservedAtMs),
                extEv.TargetObjectId != 0UL
                    ? CombatLog.Field("targetId", extEv.TargetObjectId)
                    : CombatLog.FieldNull("targetId"),
                CombatLog.Field("aux", (long)extEv.Param2),
            };

            AppendExtendedEventActorSnapshot(in frame, extEv.ActorObjectId, list);
            if (extEv.TargetObjectId != 0UL
                && TryFindActorSnapshot(in frame, extEv.TargetObjectId, out _, out _, out var targetPos, out var targetRot))
            {
                if (targetPos is { } tp && IsFiniteVec3(tp))
                {
                    list.Add(CombatLog.Field("targetX", Round3(tp.X)));
                    list.Add(CombatLog.Field("targetY", Round3(tp.Y)));
                    list.Add(CombatLog.Field("targetZ", Round3(tp.Z)));
                }
                if (targetRot is { } tr && float.IsFinite(tr))
                    list.Add(CombatLog.Field("targetRot", Round3(tr)));
            }

            CombatLog.Write(
                CombatLogLevel.Info,
                CombatLogCategory.Enc,
                "enc.event",
                nameof(CombatRoutineService),
                null,
                list.ToArray());
        }
        else if (extEv.Kind == ExtendedCombatEventKind.SystemLogMessage)
        {
            var msgId = extEv.ActionId != 0u ? extEv.ActionId : extEv.Param1;
            var list = new List<CombatLogField>(14)
            {
                CombatLog.Field("kind", "SystemLogMessage"),
                CombatLog.Field("actorId", extEv.ActorObjectId),
                CombatLog.Field("actionId", (long)msgId),
                CombatLog.Field("observedAtMs", extEv.ObservedAtMs),
                CombatLog.Field("aux", (long)extEv.TargetObjectId),
            };
            if (extEv.Param1 != 0u)
                list.Add(CombatLog.Field("p1", (long)extEv.Param1));
            if (extEv.Param2 != 0u)
                list.Add(CombatLog.Field("p2", (long)extEv.Param2));
            if (extEv.Param3 != 0u)
                list.Add(CombatLog.Field("p3", (long)extEv.Param3));

            AppendExtendedEventActorSnapshot(in frame, extEv.ActorObjectId, list);

            CombatLog.Write(
                CombatLogLevel.Info,
                CombatLogCategory.Enc,
                "enc.event",
                nameof(CombatRoutineService),
                null,
                list.ToArray());
        }
    }

    private static void AppendExtendedEventActorSnapshot(
        in CombatFrame frame,
        ulong actorObjectId,
        List<CombatLogField> list)
    {
        if (actorObjectId == 0UL
            || !TryFindActorSnapshot(in frame, actorObjectId, out var actorEntity, out var actorIsEntity, out var actorPos, out var actorRot))
        {
            return;
        }

        if (actorIsEntity && actorEntity.DataId > 0u)
            list.Add(CombatLog.Field("actorDataId", (long)actorEntity.DataId));
        if (actorPos is { } ap && IsFiniteVec3(ap))
        {
            list.Add(CombatLog.Field("actorX", Round3(ap.X)));
            list.Add(CombatLog.Field("actorY", Round3(ap.Y)));
            list.Add(CombatLog.Field("actorZ", Round3(ap.Z)));
        }
        if (actorRot is { } ar && float.IsFinite(ar))
            list.Add(CombatLog.Field("actorRot", Round3(ar)));
    }
}
