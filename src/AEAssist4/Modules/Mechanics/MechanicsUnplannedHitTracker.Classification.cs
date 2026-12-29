using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Mechanics;

/// <summary>MechanicsUnplannedHitTracker 命中分类、父命中关联、日志字段构建与读条缓存分部。</summary>
public sealed partial class MechanicsUnplannedHitTracker
{
    private static bool IsKnownPartySpreadAction(in UnplannedHitContext context, in CombatFrame frame, uint actionId)
    {
        if (actionId == 0u || context.KnownSpreadActionIds.IsEmpty)
            return false;

        var owners = context.KnownSpreadOwnerIds;
        var hasOwners = owners.Length == context.KnownSpreadActionIds.Length;
        for (var i = 0; i < context.KnownSpreadActionIds.Length; i++)
        {
            if (context.KnownSpreadActionIds[i] != actionId)
                continue;
            if (!hasOwners)
                return true;
            var ownerId = owners[i];
            if (ownerId != 0UL && (ownerId == frame.Player.ObjectId || IsPartyEntity(ownerId, in frame)))
                return true;
        }

        return false;
    }

    private static int CountSameFramePlayerActionHits(ReadOnlySpan<CombatEvent> events, uint actionId, ulong playerId)
    {
        var count = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.ActionEffect
                && e.ActionId == actionId
                && e.AuxiliaryValue > 0u
                && (e.TargetObjectId == playerId || e.TargetsLocalPlayer))
            {
                count++;
            }
        }

        return count;
    }

    private static int CountSameFramePlayerActionHitsIncludingZeroDamage(ReadOnlySpan<CombatEvent> events, uint actionId, ulong playerId)
    {
        var count = 0;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var e = ref events[i];
            if (e.Kind == CombatEventKind.ActionEffect
                && e.ActionId == actionId
                && (e.TargetObjectId == playerId || e.TargetsLocalPlayer))
            {
                count++;
            }
        }

        return count;
    }

    private bool HasPriorRecentSpreadHit(uint actionId, ulong sourceEntityId, long nowMs)
    {
        for (var i = 0; i < _recentSpreadHits.Length; i++)
        {
            ref readonly var entry = ref _recentSpreadHits[i];
            if (entry.ActionId != actionId)
                continue;
            var dt = nowMs - entry.ObservedAtMs;
            if (dt >= 0L && dt <= SpreadOverlapWindowMs && (entry.SourceEntityId != sourceEntityId || dt > 0L))
                return true;
        }

        return false;
    }

    private void RecordRecentSpreadHit(uint actionId, ulong sourceEntityId, long nowMs)
    {
        _recentSpreadHits[_recentSpreadHitWriteIndex] = new RecentSpreadHit
        {
            ActionId = actionId,
            ObservedAtMs = nowMs,
            SourceEntityId = sourceEntityId
        };
        _recentSpreadHitWriteIndex = (_recentSpreadHitWriteIndex + 1) % _recentSpreadHits.Length;
    }

    private void RecordRecentParentHit(long observedAtMs, ulong sourceEntityId, uint actionId, bool wasExpected, bool sourceIsBoss)
    {
        if (sourceEntityId == 0UL || actionId == 0u)
            return;

        _recentParentHits[_recentParentHitWriteIndex] = new RecentParentHit
        {
            ObservedAtMs = observedAtMs,
            SourceEntityId = sourceEntityId,
            ActionId = actionId,
            WasExpected = wasExpected,
            SourceIsBoss = sourceIsBoss
        };
        _recentParentHitWriteIndex = (_recentParentHitWriteIndex + 1) % _recentParentHits.Length;
        if (_recentParentHitCount < _recentParentHits.Length)
            _recentParentHitCount++;
    }

    private bool TryFindCorrelatedParentHit(long observedAtMs, ulong sourceEntityId, uint statusId, out RecentParentHit parent, out long deltaMs)
    {
        parent = default;
        deltaMs = 0L;
        if (sourceEntityId == 0UL || _recentParentHitCount == 0)
            return false;

        var found = false;
        var bestDelta = long.MaxValue;
        for (var i = 0; i < _recentParentHitCount; i++)
        {
            ref readonly var entry = ref _recentParentHits[i];
            if (entry.SourceEntityId != sourceEntityId)
                continue;
            // 首领本体的预期全屏伤害不得吞掉 1500ms 内来自同首领的无关失败机制负面状态（除非 ID 显式匹配）。
            if (entry.WasExpected && entry.SourceIsBoss && entry.ActionId != statusId)
                continue;
            var dt = observedAtMs - entry.ObservedAtMs;
            if (dt >= 0L && dt <= DelayedDebuffWindowMs && dt < bestDelta)
            {
                bestDelta = dt;
                parent = entry;
                deltaMs = dt;
                found = true;
            }
        }

        return found;
    }

    private static bool IsBossEntity(in CombatFrame frame, ulong objectId) =>
        TryFindEntity(in frame, objectId, out var entity) && entity.IsBoss == true;

    private string ClassifyCoverage(
        in UnplannedHitContext context,
        uint actionId,
        Vector2 playerXZ,
        bool hasCastTelegraph,
        out int matchingHazardCount,
        out float nearestHazardSdf)
    {
        matchingHazardCount = 0;
        nearestHazardSdf = float.PositiveInfinity;

        var hazards = context.ActiveHazards;
        var metas = context.ActiveHazardMeta;
        var count = hazards.Length;
        var metaCount = metas.Length;

        var foundScript = false;
        var bestScriptSdf = float.PositiveInfinity;
        var foundAuto = false;
        var bestAutoSdf = float.PositiveInfinity;
        var ownedNonAvoidable = ContainsActionId(context.EngineOwnedActionIds, actionId)
            && !ContainsActionId(context.RecentAvoidableHazardActionIds, actionId);
        var foundUnsafeTrackedKb = false;
        var bestUnsafeKbSdf = float.PositiveInfinity;

        for (var i = 0; i < count; i++)
        {
            var sdf = hazards[i].SignedDistanceAt(playerXZ, context.NowSec);
            if (float.IsFinite(sdf) && sdf < nearestHazardSdf)
                nearestHazardSdf = sdf;

            var metaActionId = i < metaCount ? metas[i].ActionId : 0u;
            if (hazards[i].Kind == HazardKind.KnockbackPreImage
                && ownedNonAvoidable
                && (metaActionId == 0u || metaActionId == actionId)
                && float.IsFinite(sdf)
                && sdf < 0f
                && context.NowSec >= hazards[i].EndSec - KnockbackHitLeadWindowSec
                && context.NowSec <= hazards[i].EndSec + RecentKnockbackGraceSec)
            {
                foundUnsafeTrackedKb = true;
                if (sdf < bestUnsafeKbSdf)
                    bestUnsafeKbSdf = sdf;
            }

            if (i >= metaCount || metas[i].ActionId != actionId)
                continue;

            matchingHazardCount++;
            var source = metas[i].Source;
            if (source is HazardSourceKind.Script or HazardSourceKind.Declarative)
            {
                foundScript = true;
                if (float.IsFinite(sdf) && sdf < bestScriptSdf)
                    bestScriptSdf = sdf;
            }
            else
            {
                foundAuto = true;
                if (float.IsFinite(sdf) && sdf < bestAutoSdf)
                    bestAutoSdf = sdf;
            }
        }

        // 同帧 ActionEffect 抵达时 AutoHazardSensor 会先清掉刚刚结算的 AutoCast 读条；
        // 回查上一帧（<= 0.15s 内）已被清除的同 ActionId AutoCast 原语，防止复盘误记为 untracked_has_cast 或仅命中未来波次。
        var prevAge = context.NowSec - _prevFrameNowSec;
        if (actionId != 0u
            && _prevFrameHazardCount > 0
            && float.IsFinite(prevAge)
            && prevAge >= 0f
            && prevAge <= PrevFrameHazardMaxAgeSec)
        {
            for (var i = 0; i < _prevFrameHazardCount; i++)
            {
                ref readonly var pm = ref _prevFrameHazardMeta[i];
                if (pm.Source != HazardSourceKind.AutoCast || pm.ActionId != actionId)
                    continue;

                var prevId = _prevFrameHazards[i].Id;
                var stillPresent = false;
                for (var j = 0; j < count; j++)
                {
                    if (hazards[j].Id == prevId && j < metaCount && metas[j].ActionId == actionId)
                    {
                        stillPresent = true;
                        break;
                    }
                }
                if (stillPresent)
                    continue;

                var sdf = _prevFrameHazards[i].SignedDistanceAt(playerXZ, _prevFrameNowSec);
                if (float.IsFinite(sdf) && sdf < nearestHazardSdf)
                    nearestHazardSdf = sdf;
                matchingHazardCount++;
                foundAuto = true;
                if (float.IsFinite(sdf) && sdf < bestAutoSdf)
                    bestAutoSdf = sdf;
            }
        }

        if (foundScript)
            return bestScriptSdf <= 0f ? "script_active_hit_inside" : "script_active_hit_outside";
        if (foundAuto)
            return bestAutoSdf <= 0f ? "auto_active_hit_inside" : "auto_active_hit_outside";
        if (foundUnsafeTrackedKb)
        {
            matchingHazardCount++;
            return "script_active_hit_inside";
        }
        if (ContainsActionId(context.EngineOwnedActionIds, actionId))
            return "script_owned_not_active";
        return hasCastTelegraph ? "untracked_has_cast" : "untracked_no_cast";
    }

    private List<CombatLogField>? BuildPlayerStatusItems(in CombatFrame frame)
    {
        var statuses = frame.Statuses.Span;
        if (statuses.IsEmpty)
            return null;

        var playerId = frame.Player.ObjectId;
        List<CombatLogField>? items = null;
        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var s = ref statuses[i];
            if (s.TargetObjectId != playerId)
                continue;

            items ??= new List<CombatLogField>(MaxLoggedPlayerStatuses);
            var fields = new List<CombatLogField>(5)
            {
                CombatLogField.Int("id", s.StatusId),
            };
            var name = _data?.GetStatusName(s.StatusId);
            if (!string.IsNullOrWhiteSpace(name))
                fields.Add(CombatLogField.Str("name", name));
            if (s.RemainingMs is { } remMs)
                fields.Add(CombatLogField.Int("remMs", remMs));
            if (s.Stacks is { } stacks && stacks > 0)
                fields.Add(CombatLogField.Int("stacks", stacks));
            if (s.ExtraParam is { } param && param != 0)
                fields.Add(CombatLogField.Int("param", param));

            items.Add(CombatLogField.ItemObj(fields));
            if (items.Count >= MaxLoggedPlayerStatuses)
                break;
        }

        return items;
    }

    private List<CombatLogField>? BuildCastFields(
        uint actionId,
        string hitKind,
        bool hasLiveSource,
        in EntitySnapshot liveSource,
        bool hasCachedCast,
        in RecentCastEntry cachedCast)
    {
        List<CombatLogField>? fields = null;
        Vector3? castLoc = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastLocation is { } lc && IsFiniteVec3(lc)
            ? lc
            : (hasCachedCast && cachedCast.HasCastLoc && IsFiniteVec3(cachedCast.CastLoc) ? cachedCast.CastLoc : null);
        if (castLoc is { } cp)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Float("castX", Round3(cp.X)));
            fields.Add(CombatLogField.Float("castY", Round3(cp.Y)));
            fields.Add(CombatLogField.Float("castZ", Round3(cp.Z)));
        }

        float? castRot = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastRotation is { } lr && float.IsFinite(lr)
            ? lr
            : (hasCachedCast && cachedCast.HasCastRot && float.IsFinite(cachedCast.CastRot) ? cachedCast.CastRot : null);
        if (castRot is { } cr)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Float("castRot", Round3(cr)));
        }

        if (hasCachedCast && cachedCast.CastStartMs > 0L)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castStartMs", cachedCast.CastStartMs));
        }

        long castTotalMs = hasLiveSource && liveSource.CastActionId == actionId && liveSource.CastTotalMs is > 0L and var lt
            ? lt
            : (hasCachedCast ? cachedCast.CastTotalMs : 0L);
        if (castTotalMs > 0L)
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castTotalMs", castTotalMs));
        }

        if (hitKind != "status_applied" && actionId != 0u && _data is not null && _data.TryGetActionGeometry(actionId, out var geom))
        {
            fields ??= new List<CombatLogField>(11);
            fields.Add(CombatLogField.Int("castType", geom.CastType));
            fields.Add(CombatLogField.Int("effectRange", geom.EffectRange));
            fields.Add(CombatLogField.Int("xAxis", geom.XAxisModifier));
            fields.Add(CombatLogField.Int("omenId", geom.OmenId));
            fields.Add(CombatLogField.Bool("targetArea", geom.TargetArea));
        }

        return fields;
    }

    private static List<CombatLogField> BuildSolverFields(
        in UnplannedHitContext context,
        Vector2 playerXZ,
        float nearestHazardSdf)
    {
        var fields = new List<CombatLogField>(14)
        {
            CombatLogField.Str("tier", context.SolverTier.ToString()),
            CombatLogField.Bool("needsMove", context.NeedsMove),
        };
        if (float.IsFinite(context.TargetPointXZ.X) && float.IsFinite(context.TargetPointXZ.Y))
        {
            fields.Add(CombatLogField.Float("targetX", Round3(context.TargetPointXZ.X)));
            fields.Add(CombatLogField.Float("targetZ", Round3(context.TargetPointXZ.Y)));
            var dist = Vector2.Distance(playerXZ, context.TargetPointXZ);
            if (float.IsFinite(dist))
                fields.Add(CombatLogField.Float("distToTarget", Round3(dist)));
        }
        if (float.IsFinite(context.SafetyMarginYalms))
            fields.Add(CombatLogField.Float("safetyMargin", Round3(context.SafetyMarginYalms)));
        if (float.IsFinite(nearestHazardSdf))
            fields.Add(CombatLogField.Float("nearestHazardSdf", Round3(nearestHazardSdf)));
        fields.Add(CombatLogField.Bool("controlMovement", context.ControlMovement));
        fields.Add(CombatLogField.Bool("takeoverActive", context.TakeoverActive));
        if (!string.IsNullOrEmpty(context.TakeoverReason))
            fields.Add(CombatLogField.Str("takeoverReason", context.TakeoverReason));
        if (!string.IsNullOrEmpty(context.MovementOwner))
            fields.Add(CombatLogField.Str("movementOwner", context.MovementOwner));
        fields.Add(CombatLogField.Bool("stillnessEnforced", context.StillnessEnforced));
        fields.Add(CombatLogField.Bool("holdCasts", context.HoldCasts));
        return fields;
    }

    /// <summary>构建场地边界的结构化日志字段（<c>trust.context</c> / <c>trust.hit.unplanned</c> 共用）。</summary>
    internal static List<CombatLogField> BuildArenaFields(in ArenaBounds arena)
    {
        var fields = new List<CombatLogField>(7)
        {
            CombatLogField.Str("kind", arena.Kind.ToString()),
        };
        if (!arena.IsUnbounded)
        {
            if (float.IsFinite(arena.Center.X))
                fields.Add(CombatLogField.Float("cx", Round3(arena.Center.X)));
            if (float.IsFinite(arena.Center.Y))
                fields.Add(CombatLogField.Float("cz", Round3(arena.Center.Y)));
            if (float.IsFinite(arena.Param1))
                fields.Add(CombatLogField.Float("p1", Round3(arena.Param1)));
            if (float.IsFinite(arena.Param2))
                fields.Add(CombatLogField.Float("p2", Round3(arena.Param2)));
            if (float.IsFinite(arena.RotationRadians))
                fields.Add(CombatLogField.Float("rot", Round3(arena.RotationRadians)));
            var holeCount = arena.Kind == ArenaBoundsKind.Composite && arena.Holes.Length > 1
                ? arena.Holes.Length - 1
                : 0;
            if (holeCount > 0)
                fields.Add(CombatLogField.Int("holes", holeCount));
        }

        return fields;
    }

    private static List<CombatLogField>? BuildHazardItems(in UnplannedHitContext context, uint actionId, Vector2 playerXZ)
    {
        var hazards = context.ActiveHazards;
        var metas = context.ActiveHazardMeta;
        var count = hazards.Length;
        if (count == 0)
            return null;

        var used = new bool[count];
        var items = new List<CombatLogField>(Math.Min(count, MaxLoggedHazards));

        // 优先挑选与受击 ActionId 匹配的危险原语（按 SDF 升序），其余名额补最近的其他危险。
        for (var pass = 0; pass < 2 && items.Count < MaxLoggedHazards; pass++)
        {
            var matchOnly = pass == 0;
            while (items.Count < MaxLoggedHazards)
            {
                var bestIdx = -1;
                var bestSdf = float.PositiveInfinity;
                for (var i = 0; i < count; i++)
                {
                    if (used[i])
                        continue;

                    var isMatch = i < metas.Length && metas[i].ActionId == actionId;
                    if (matchOnly && !isMatch)
                        continue;

                    var sdf = hazards[i].SignedDistanceAt(playerXZ, context.NowSec);
                    var key = float.IsFinite(sdf) ? sdf : float.MaxValue;
                    if (bestIdx < 0 || key < bestSdf)
                    {
                        bestIdx = i;
                        bestSdf = key;
                    }
                }

                if (bestIdx < 0)
                    break;

                used[bestIdx] = true;
                ref readonly var h = ref hazards[bestIdx];
                var meta = bestIdx < metas.Length ? metas[bestIdx] : default;
                var sdfVal = h.SignedDistanceAt(playerXZ, context.NowSec);
                var fields = new List<CombatLogField>(13)
                {
                    CombatLogField.Int("id", h.Id),
                    CombatLogField.Int("actionId", meta.ActionId),
                    CombatLogField.Int("ruleId", meta.RuleId),
                    CombatLogField.Str("source", meta.Source.ToString()),
                    CombatLogField.Str("kind", h.Kind.ToString()),
                };
                if (float.IsFinite(h.Origin.X))
                    fields.Add(CombatLogField.Float("ox", Round3(h.Origin.X)));
                if (float.IsFinite(h.Origin.Y))
                    fields.Add(CombatLogField.Float("oz", Round3(h.Origin.Y)));
                if (float.IsFinite(h.FacingRadians))
                    fields.Add(CombatLogField.Float("rot", Round3(h.FacingRadians)));
                if (float.IsFinite(h.Param1))
                    fields.Add(CombatLogField.Float("p1", Round3(h.Param1)));
                if (float.IsFinite(h.Param2))
                    fields.Add(CombatLogField.Float("p2", Round3(h.Param2)));
                if (float.IsFinite(h.Param3))
                    fields.Add(CombatLogField.Float("p3", Round3(h.Param3)));
                var remSec = h.EndSec - context.NowSec;
                if (float.IsFinite(remSec))
                    fields.Add(CombatLogField.Float("remSec", Round3(MathF.Max(0f, remSec))));
                if (float.IsFinite(sdfVal))
                    fields.Add(CombatLogField.Float("sdf", Round3(sdfVal)));

                items.Add(CombatLogField.ItemObj(fields));
            }
        }

        return items;
    }

    private void RecordObservedCast(
        in EntitySnapshot entity,
        uint actionId,
        long observedAtMs,
        long frameSampledMs,
        bool isFreshCastStart = false)
    {
        var idx = FindOrAllocateCastSlot(entity.ObjectId, actionId);
        ref var entry = ref _recentCasts[idx];
        var effectiveObservedMs = observedAtMs > 0L ? observedAtMs : frameSampledMs;
        if (isFreshCastStart)
        {
            entry.CancelledAtMs = 0L;
            entry.CastStartMs = 0L;
            entry.CastTotalMs = 0L;
            entry.HasCastLoc = false;
            entry.HasCastRot = false;
        }
        else if (entry.CancelledAtMs > 0L && effectiveObservedMs > entry.CancelledAtMs)
        {
            entry.CancelledAtMs = 0L;
        }

        entry.SourceEntityId = entity.ObjectId;
        entry.ActionId = actionId;
        if (entity.DataId > 0u)
            entry.SourceDataId = entity.DataId;
        if (entity.BattleNpcNameId is > 0u and var bnpcNameId)
            entry.SourceBnpcNameId = bnpcNameId;
        if (entity.PositionYalms is { } pos && IsFiniteVec3(pos))
        {
            entry.HasSourcePos = true;
            entry.SourcePos = pos;
        }
        if (entity.FacingRadians is { } rot && float.IsFinite(rot))
        {
            entry.HasSourceRot = true;
            entry.SourceRot = rot;
        }
        if (entity.HitboxRadiusYalms is { } hitbox && float.IsFinite(hitbox))
        {
            entry.HasSourceHitbox = true;
            entry.SourceHitbox = hitbox;
        }
        if (entity.CastActionId == actionId)
        {
            if (entity.CastLocation is { } castLoc && IsFiniteVec3(castLoc))
            {
                entry.HasCastLoc = true;
                entry.CastLoc = castLoc;
            }
            if (entity.CastRotation is { } castRot && float.IsFinite(castRot))
            {
                entry.HasCastRot = true;
                entry.CastRot = castRot;
            }
            if (entity.CastTotalMs is > 0L and var totalMs)
                entry.CastTotalMs = totalMs;
        }
        if (observedAtMs > 0L && (isFreshCastStart || entry.CastStartMs == 0L))
            entry.CastStartMs = observedAtMs;
        else if (isFreshCastStart && frameSampledMs > 0L)
            entry.CastStartMs = frameSampledMs;
        if (effectiveObservedMs > 0L)
            entry.LastObservedMs = effectiveObservedMs;
    }

    private void RecordObservedCastFromEvent(in CombatFrame frame, ulong sourceEntityId, uint actionId, long observedAtMs)
    {
        var frameSampledMs = frame.Header.SampledAtMs;
        if (TryFindEntity(in frame, sourceEntityId, out var entity))
        {
            RecordObservedCast(in entity, actionId, observedAtMs, frameSampledMs, isFreshCastStart: true);
            return;
        }

        var idx = FindOrAllocateCastSlot(sourceEntityId, actionId);
        ref var entry = ref _recentCasts[idx];
        entry.SourceEntityId = sourceEntityId;
        entry.ActionId = actionId;
        entry.CancelledAtMs = 0L;
        entry.CastTotalMs = 0L;
        entry.HasCastLoc = false;
        entry.HasCastRot = false;
        var startMs = observedAtMs > 0L ? observedAtMs : frameSampledMs;
        entry.CastStartMs = startMs;
        if (startMs > 0L)
            entry.LastObservedMs = startMs;
    }

    private void HandleObservedCastCancelled(ulong sourceEntityId, uint actionId, long cancelledAtMs)
    {
        for (var i = 0; i < _recentCastCount; i++)
        {
            ref var entry = ref _recentCasts[i];
            if (entry.ActionId == 0u || entry.SourceEntityId != sourceEntityId)
                continue;
            if (actionId != 0u && entry.ActionId != actionId)
                continue;

            // 打断/中途取消立即清槽；临近结算末尾取消（FFXIV 客户端常先于 ActionEffect 约 100ms 发取消）仅保留极短宽限窗口。
            var isEarlyCancel = entry.CastTotalMs > 0L
                && entry.CastStartMs > 0L
                && cancelledAtMs >= entry.CastStartMs
                && (cancelledAtMs - entry.CastStartMs) < (entry.CastTotalMs - EarlyCancelRemainingMarginMs);
            if (isEarlyCancel)
                entry = default;
            else
                entry.CancelledAtMs = cancelledAtMs > 0L ? cancelledAtMs : 1L;
        }
    }

    private int FindOrAllocateCastSlot(ulong sourceEntityId, uint actionId)
    {
        var emptyIdx = -1;
        for (var i = 0; i < _recentCastCount; i++)
        {
            if (_recentCasts[i].SourceEntityId == sourceEntityId && _recentCasts[i].ActionId == actionId)
                return i;
            if (emptyIdx < 0 && _recentCasts[i].ActionId == 0u)
                emptyIdx = i;
        }

        if (emptyIdx >= 0)
        {
            _recentCasts[emptyIdx] = default;
            return emptyIdx;
        }

        var idx = _recentCastWriteIndex;
        _recentCasts[idx] = default;
        _recentCastWriteIndex = (_recentCastWriteIndex + 1) % RecentCastCapacity;
        if (_recentCastCount < RecentCastCapacity)
            _recentCastCount++;
        return idx;
    }

    private bool HasObservedCast(ulong sourceEntityId, uint actionId, long referenceTimeMs, float contextNowSec)
        => TryGetObservedCast(sourceEntityId, actionId, referenceTimeMs, contextNowSec, out _);

    private bool TryGetObservedCast(
        ulong sourceEntityId,
        uint actionId,
        long referenceTimeMs,
        float contextNowSec,
        out RecentCastEntry entry)
    {
        if (actionId == 0u)
        {
            entry = default;
            return false;
        }

        for (var i = 0; i < _recentCastCount; i++)
        {
            if (_recentCasts[i].ActionId == actionId
                && (_recentCasts[i].SourceEntityId == sourceEntityId || sourceEntityId == 0UL))
            {
                if (IsCastEntryExpired(in _recentCasts[i], referenceTimeMs, contextNowSec))
                {
                    _recentCasts[i] = default;
                    continue;
                }

                entry = _recentCasts[i];
                return true;
            }
        }

        entry = default;
        return false;
    }

    private static bool IsCastEntryExpired(in RecentCastEntry entry, long referenceTimeMs, float contextNowSec)
    {
        if (entry.ActionId == 0u)
            return true;

        var hasValidGazeWindow = entry.Gaze.Kind == KinematicsKind.Gaze
            && float.IsFinite(entry.Gaze.EndSec)
            && float.IsFinite(contextNowSec)
            && contextNowSec <= entry.Gaze.EndSec + GazeEventMaxOffsetSec;
        if (hasValidGazeWindow)
            return false;

        if (referenceTimeMs <= 0L)
            return false;

        if (entry.CancelledAtMs > 0L && referenceTimeMs - entry.CancelledAtMs > CancelledCastGraceMs)
            return true;

        if (entry.CastStartMs > 0L)
        {
            var maxAgeMs = (entry.CastTotalMs > 0L ? entry.CastTotalMs : DefaultCastTimeoutMs) + StaleCastGraceMs;
            if (referenceTimeMs - entry.CastStartMs > maxAgeMs)
                return true;
        }
        else if (entry.LastObservedMs > 0L && referenceTimeMs - entry.LastObservedMs > StaleCastGraceMs)
        {
            return true;
        }

        return false;
    }

    private static bool TryFindEntity(in CombatFrame frame, ulong objectId, out EntitySnapshot entity)
    {
        if (objectId != 0UL)
        {
            var entities = frame.Entities.Span;
            for (var i = 0; i < entities.Length; i++)
            {
                if (entities[i].ObjectId == objectId)
                {
                    entity = entities[i];
                    return true;
                }
            }
        }

        entity = default;
        return false;
    }

    private static bool ContainsActionId(ReadOnlySpan<uint> actionIds, uint actionId)
    {
        if (actionId == 0u)
            return false;

        for (var i = 0; i < actionIds.Length; i++)
        {
            if (actionIds[i] == actionId)
                return true;
        }

        return false;
    }

    private static bool IsFiniteVec3(Vector3 v) => float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);

    private static double Round3(float v) => Math.Round(v, 3);

    private void ObserveActiveKnockbackPreImages(in CombatFrame frame, in UnplannedHitContext context)
    {
        var hazards = context.ActiveHazards;
        if (hazards.IsEmpty)
            return;

        var hasPlayerPos = frame.Player.PositionYalms.HasValue;
        var playerXZ = frame.Player.PositionYalms is { } playerPos3D
            ? new Vector2(playerPos3D.X, playerPos3D.Z)
            : default;
        var metas = context.ActiveHazardMeta;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind != HazardKind.KnockbackPreImage)
                continue;

            var sdf = hasPlayerPos ? h.SignedDistanceAt(playerXZ, context.NowSec) : float.NaN;
            var metaActionId = i < metas.Length ? metas[i].ActionId : 0u;
            UpsertRecentKnockbackPreImage(h.Id, metaActionId, h.EndSec, context.NowSec, sdf);
        }
    }

    private void UpsertRecentKnockbackPreImage(uint hazardId, uint actionId, float endSec, float nowSec, float playerSdf)
    {
        var targetIndex = -1;
        var oldestIndex = 0;
        var oldestSeen = float.PositiveInfinity;

        for (var i = 0; i < _recentKnockbacks.Length; i++)
        {
            if (_recentKnockbacks[i].Used)
            {
                if (_recentKnockbacks[i].HazardId == hazardId)
                {
                    targetIndex = i;
                    break;
                }

                if (_recentKnockbacks[i].LastSeenSec < oldestSeen)
                {
                    oldestSeen = _recentKnockbacks[i].LastSeenSec;
                    oldestIndex = i;
                }
            }
            else if (targetIndex < 0)
            {
                targetIndex = i;
            }
        }

        if (targetIndex < 0)
            targetIndex = oldestIndex;

        _recentKnockbacks[targetIndex] = new RecentKnockbackPreImage
        {
            HazardId = hazardId,
            ActionId = actionId,
            EndSec = endSec,
            LastSeenSec = nowSec,
            LastPlayerSdf = playerSdf,
            Used = true
        };
    }

    private bool IsSafeTrackedKnockbackHit(in UnplannedHitContext context, uint actionId, Vector2 playerXZ)
    {
        var hazards = context.ActiveHazards;
        var metas = context.ActiveHazardMeta;
        var nowSec = context.NowSec;

        for (var i = 0; i < hazards.Length; i++)
        {
            ref readonly var h = ref hazards[i];
            if (h.Kind != HazardKind.KnockbackPreImage)
                continue;

            var metaActionId = i < metas.Length ? metas[i].ActionId : 0u;
            if (metaActionId != 0u && metaActionId != actionId)
                continue;

            if (nowSec < h.EndSec - KnockbackHitLeadWindowSec || nowSec > h.EndSec + RecentKnockbackGraceSec)
                continue;

            var sdf = h.SignedDistanceAt(playerXZ, nowSec);
            if (float.IsFinite(sdf) && sdf >= 0f)
                return true;
        }

        for (var i = 0; i < _recentKnockbacks.Length; i++)
        {
            ref readonly var kb = ref _recentKnockbacks[i];
            if (!kb.Used)
                continue;

            if (kb.ActionId != 0u && kb.ActionId != actionId)
                continue;

            if (nowSec - kb.LastSeenSec > RecentKnockbackGraceSec)
                continue;

            if (nowSec < kb.EndSec - KnockbackHitLeadWindowSec || nowSec > kb.EndSec + RecentKnockbackGraceSec)
                continue;

            if (float.IsFinite(kb.LastPlayerSdf) && kb.LastPlayerSdf >= 0f)
                return true;
        }

        return false;
    }

    private bool IsBasicAutoAttack(in CombatFrame frame, in UnplannedHitContext context, in CombatEvent ev)
    {
        var actionId = ev.ActionId;
        // FFXIV 通用物理/魔法自动攻击 ID（与具体首领无关）。
        if (actionId is 7u or 8u or 870u or 871u or 872u or 873u)
            return true;

        if (actionId == 0u || _data is null || !_data.TryGetActionGeometry(actionId, out var geom))
            return false;

        if (!(geom.CastType == 1 && !geom.TargetArea && geom.OmenId == 0 && geom.EffectRange <= 3))
            return false;

        // 脚本已认领的技能绝不按普攻静默丢弃。
        if (ContainsActionId(context.EngineOwnedActionIds, actionId))
            return false;

        // 不可选中的机制辅助实体（如扫描仪/触发器 Helper）不会发动常规自动攻击。
        if (TryFindEntity(in frame, ev.ActorObjectId, out var src) && src.IsTargetable == false)
            return false;

        // 单次伤害达到玩家最大血量 50% 以上的非通用普攻 ID 属于机制惩罚/高伤点名，不得静默吞掉。
        if (frame.Player.MaxHp is > 0u and var maxHp && ev.AuxiliaryValue >= (maxHp / 2u))
            return false;

        return true;
    }

    private static bool IsPartyOrFriendlyOwnedEntity(ulong objectId, in CombatFrame frame)
    {
        if (objectId == 0UL)
            return false;
        if (objectId == frame.Player.ObjectId || IsPartyEntity(objectId, in frame))
            return true;
        if (TryFindEntity(in frame, objectId, out var src))
        {
            if (src.Category == CombatEntityCategory.PartyMember)
                return true;
            if (src.OwnerObjectId is > 0UL and var ownerId
                && (ownerId == frame.Player.ObjectId || IsPartyEntity(ownerId, in frame)))
            {
                return true;
            }
        }
        return false;
    }

    private bool IsBeneficialStatus(uint statusId) =>
        _data is not null && statusId != 0u && _data.GetStatusCategory(statusId) == 1;

    private static bool IsPartyEntity(ulong objectId, in CombatFrame frame)
    {
        var party = frame.Party.Span;
        for (var i = 0; i < party.Length; i++)
        {
            if (party[i].ObjectId == objectId)
                return true;
        }
        return false;
    }

    private bool TryAdvanceSourceSeq(ushort ordinal, ulong sequence)
    {
        var freeIndex = -1;
        for (var i = 0; i < _sourceSeqs.Length; i++)
        {
            if (_sourceSeqs[i].Used)
            {
                if (_sourceSeqs[i].Ordinal == ordinal)
                {
                    if (sequence != 0 && sequence <= _sourceSeqs[i].LastSeq)
                        return false;
                    if (sequence > _sourceSeqs[i].LastSeq)
                        _sourceSeqs[i].LastSeq = sequence;
                    return true;
                }
            }
            else if (freeIndex < 0)
            {
                freeIndex = i;
            }
        }

        if (freeIndex >= 0)
        {
            _sourceSeqs[freeIndex] = new SourceSeqEntry
            {
                Ordinal = ordinal,
                LastSeq = sequence,
                Used = true
            };
        }

        return true;
    }
}
