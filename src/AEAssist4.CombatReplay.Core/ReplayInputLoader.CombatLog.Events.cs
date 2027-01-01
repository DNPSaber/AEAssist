using System.Text.Json;

namespace AEAssist4.CombatReplay;

/// <summary>Maps a recorded encounter event to replay data.</summary>
public static partial class ReplayInputLoader
{
    private sealed partial class CombatLogReader
    {
        private void ReadEvent(JsonElement d, long atMs)
        {
            var kindStr = GetString(d, "kind") ?? string.Empty;
            if (TryParseTimelineEventKind(kindStr.AsSpan().Trim()) is not { } parsedKind)
                return;

            var srcActorId = d.TryGetProperty("actorId", out _)
                ? GetActorId(d, "actorId", 0L)
                : GetActorId(d, "sourceActorId", 0L);
            var tgtActorId = d.TryGetProperty("targetId", out _)
                ? GetNullableActorId(d, "targetId")
                : GetNullableActorId(d, "targetActorId");
            var srcDataId = GetUInt32(d, "sourceDataId", 0u);
            if (srcDataId == 0u)
                srcDataId = GetUInt32(d, "actorDataId", 0u);
            var actionId = GetUInt32(d, "actionId", 0u);
            var auxVal = d.TryGetProperty("aux", out _)
                ? GetUInt32(d, "aux", 0u)
                : GetUInt32(d, "auxValue", 0u);
            var extraParam = (ushort)Math.Min(ushort.MaxValue, GetUInt32(d, "extraParam", 0u));

            if (parsedKind == ReplayTimelineEventKind.StatusApplied
                && d.TryGetProperty("stacks", out var stacksProp)
                && stacksProp.ValueKind != JsonValueKind.Null)
            {
                auxVal = GetUInt32(d, "stacks", auxVal);
            }

            var castDurationMs = GetNullableInt64(d, "castDurationMs")
                ?? GetNullableInt64(d, "castTotalMs")
                ?? GetNullableInt64(d, "castRemMs");

            var actorX = GetNullableFloat(d, "actorX");
            var actorZ = GetNullableFloat(d, "actorZ");
            var actorRot = GetNullableFloat(d, "actorRot");
            var effX = GetNullableFloat(d, "effectX");
            var effZ = GetNullableFloat(d, "effectZ");
            var hasNonZeroEffect = effX.HasValue && effZ.HasValue && (effX.Value != 0f || effZ.Value != 0f);

            float? ex = GetNullableFloat(d, "x");
            float? ez = GetNullableFloat(d, "z");
            float? ef = GetNullableFloat(d, "facing");

            if (parsedKind is ReplayTimelineEventKind.CastStarted
                or ReplayTimelineEventKind.CastFinished
                or ReplayTimelineEventKind.CastCancelled)
            {
                var castX = GetNullableFloat(d, "castX");
                var castZ = GetNullableFloat(d, "castZ");
                var castRot = GetNullableFloat(d, "castRot");
                if (!ex.HasValue || !ez.HasValue)
                {
                    if (castX.HasValue && castZ.HasValue)
                    {
                        ex = castX;
                        ez = castZ;
                    }
                    else if (hasNonZeroEffect)
                    {
                        ex = effX;
                        ez = effZ;
                    }
                    else if (actorX.HasValue && actorZ.HasValue)
                    {
                        ex = actorX;
                        ez = actorZ;
                    }
                }
                ef ??= castRot ?? actorRot;
            }
            else if (parsedKind == ReplayTimelineEventKind.ActionEffect)
            {
                if (!ex.HasValue || !ez.HasValue)
                {
                    if (hasNonZeroEffect)
                    {
                        ex = effX;
                        ez = effZ;
                    }
                    else if (actorX.HasValue && actorZ.HasValue)
                    {
                        ex = actorX;
                        ez = actorZ;
                    }
                }
                ef ??= actorRot;
            }
            else
            {
                if (!ex.HasValue || !ez.HasValue)
                {
                    if (actorX.HasValue && actorZ.HasValue)
                    {
                        ex = actorX;
                        ez = actorZ;
                    }
                }
                ef ??= actorRot;
            }

            var sourceHp = GetNullableInt64(d, "sourceHp") ?? GetNullableInt64(d, "sourceHitPoints");
            var targetHp = GetNullableInt64(d, "targetHp") ?? GetNullableInt64(d, "targetHitPoints");

            // 真实 combat-log-v1 未必含 frame.actors，按事件现场懒创建缺失施法者并补录轨迹点。
            if (srcActorId != 0L)
            {
                var hasActorHitbox = d.TryGetProperty("actorHitbox", out _);
                var actorHitbox = hasActorHitbox ? GetNullableFloat(d, "actorHitbox") : null;
                var hasActorTargetable = d.TryGetProperty("actorTargetable", out _);
                var actorTargetable = hasActorTargetable && GetBool(d, "actorTargetable", false);
                var actorBnpcNameId = GetUInt32(d, "actorBnpcNameId", 0u);
                if (actorBnpcNameId == 0u)
                    actorBnpcNameId = GetUInt32(d, "bnpcNameId", 0u);
                var actorRenderFlags = d.TryGetProperty("rf", out _)
                    ? GetUInt32(d, "rf", 0u)
                    : GetUInt32(d, "renderFlags", 0u);

                if (!_actorBuilders.TryGetValue(srcActorId, out var srcBuilder))
                {
                    srcBuilder = new ActorTrackBuilder
                    {
                        ActorId = srcActorId,
                        ObjectId = unchecked((ulong)srcActorId),
                        DataId = srcDataId,
                        RenderFlags = actorRenderFlags,
                        BattleNpcNameId = actorBnpcNameId,
                        Name = $"Entity_{srcActorId}",
                        Kind = ReplayEntityKind.Helper,
                        HitboxRadiusYalms = actorHitbox is > 0f ? actorHitbox.Value : 0.5f,
                        MaxHp = 10_000_000u,
                        InitialTargetable = actorTargetable,
                        SpawnAtMs = atMs,
                        PresentAtStart = atMs <= 0,
                        IsLazyStub = true,
                    };
                    _actorBuilders[srcActorId] = srcBuilder;

                    if (_pendingWaypoints.Remove(srcActorId, out var buffered))
                    {
                        for (var w = 0; w < buffered.Count; w++)
                        {
                            var bwp = buffered[w];
                            if (srcBuilder.RenderFlags == 0u && bwp.RenderFlags != 0u)
                                srcBuilder.RenderFlags = bwp.RenderFlags;
                            if (srcBuilder.BattleNpcNameId == 0u && bwp.BattleNpcNameId != 0u)
                                srcBuilder.BattleNpcNameId = bwp.BattleNpcNameId;
                            srcBuilder.AddWaypoint(bwp);
                        }
                    }
                }
                else
                {
                    if (srcBuilder.DataId == 0u && srcDataId != 0u)
                        srcBuilder.DataId = srcDataId;
                    if (srcBuilder.RenderFlags == 0u && actorRenderFlags != 0u)
                        srcBuilder.RenderFlags = actorRenderFlags;
                    if (srcBuilder.BattleNpcNameId == 0u && actorBnpcNameId != 0u)
                        srcBuilder.BattleNpcNameId = actorBnpcNameId;
                    if (actorHitbox is > 0f && (srcBuilder.IsLazyStub || srcBuilder.HitboxRadiusYalms <= 0f))
                        srcBuilder.HitboxRadiusYalms = actorHitbox.Value;
                }

                if (actorX.HasValue && actorZ.HasValue)
                {
                    srcBuilder.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        actorX.Value,
                        actorZ.Value,
                        actorRot ?? srcBuilder.LastFacing,
                        hasActorTargetable ? actorTargetable : srcBuilder.LastTargetable,
                        sourceHp,
                        actorRenderFlags,
                        actorBnpcNameId));
                }
            }

            var targetX = GetNullableFloat(d, "targetX");
            var targetZ = GetNullableFloat(d, "targetZ");
            if (GetBool(d, "hitsPlayer", false) && tgtActorId is { } hpTgt && hpTgt != 0L)
            {
                var hpObjId = unchecked((ulong)hpTgt);
                if (hpObjId is >= 0x1000_0000UL and < 0x2000_0000UL)
                    _firstRealPlayerHitTargetId ??= hpTgt;
                _firstAnyHitTargetId ??= hpTgt;
            }
            if (tgtActorId is { } wpTgtId && wpTgtId != 0L && targetX.HasValue && targetZ.HasValue)
            {
                var targetRot = GetNullableFloat(d, "targetRot");
                if (_actorBuilders.TryGetValue(wpTgtId, out var tgtBuilder))
                {
                    tgtBuilder.AddWaypoint(new ReplayActorWaypoint(
                        atMs,
                        targetX.Value,
                        targetZ.Value,
                        targetRot ?? tgtBuilder.LastFacing,
                        tgtBuilder.LastTargetable,
                        targetHp));
                }
                else
                {
                    if (!_pendingWaypoints.TryGetValue(wpTgtId, out var tgtList))
                    {
                        tgtList = [];
                        _pendingWaypoints[wpTgtId] = tgtList;
                    }
                    tgtList.Add(new ReplayActorWaypoint(
                        atMs,
                        targetX.Value,
                        targetZ.Value,
                        targetRot ?? 0f,
                        true,
                        targetHp));
                }
            }

            if (parsedKind == ReplayTimelineEventKind.Death
                && tgtActorId is { } deadId
                && _actorBuilders.TryGetValue(deadId, out var deadBuilder))
            {
                deadBuilder.DeathAtMs ??= atMs;
            }

            var mapEffectIndex = (byte)Math.Min(255u, GetUInt32(d, "mapEffectIndex", 0u));
            var mapEffectState = GetUInt32(d, "mapEffectState", 0u);
            if ((parsedKind == ReplayTimelineEventKind.MapEffect || parsedKind == ReplayTimelineEventKind.LegacyMapEffect)
                && mapEffectIndex == 0 && mapEffectState == 0u)
            {
                mapEffectIndex = (byte)Math.Min(255u, auxVal);
                mapEffectState = actionId;
            }

            var rawLabel = GetString(d, "label");
            var resolvedLabel = !string.IsNullOrEmpty(rawLabel) ? rawLabel : GetString(d, "actionName");

            _events.Add(new ReplayTimelineEvent
            {
                Sequence = ++_seq,
                AtMs = atMs,
                Kind = parsedKind,
                SourceActorId = srcActorId,
                TargetActorId = tgtActorId,
                SourceDataId = srcDataId,
                ActionId = actionId,
                AuxValue = auxVal,
                ExtraParam = extraParam,
                X = ex,
                Z = ez,
                FacingRad = ef,
                CastDurationMs = castDurationMs,
                CastGeometry = parsedKind == ReplayTimelineEventKind.CastStarted
                    ? ReadCastGeometry(d, srcActorId, actionId, atMs) : null,
                DurationMs = GetNullableInt64(d, "durationMs"),
                MapEffectIndex = mapEffectIndex,
                MapEffectState = mapEffectState,
                IsUnavoidable = GetBool(d, "isUnavoidable", false),
                Amount = GetInt64(d, "amount", 0L),
                SourceHp = sourceHp,
                SourceMaxHp = GetNullableInt64(d, "sourceMaxHp") ?? GetNullableInt64(d, "sourceMaxHitPoints"),
                TargetHp = targetHp,
                TargetMaxHp = GetNullableInt64(d, "targetMaxHp") ?? GetNullableInt64(d, "targetMaxHitPoints"),
                Label = resolvedLabel,
            });
        }
    }
}
