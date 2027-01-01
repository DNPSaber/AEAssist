using System.Text.Json;

namespace AEAssist4.CombatReplay;

/// <summary>Reconstructs cast geometry from recorded effects.</summary>
public static partial class ReplayInputLoader
{
    /// <summary>Interprets only shapes with enough recorded dimensions to draw them.</summary>
    public static ReplayCastGeometry? ReadCastGeometry(JsonElement data, long actor, uint action, long atMs)
    {
        var type = GetUInt32(data, "castType", 0u);
        var shape = type switch
        {
            2 or 5 or 7 => "circle",
            4 or 12 => "rect",
            11 => "cross",
            3 or 13 when GetFloat(data, "coneHalfAngleRad", 0f) > 0f => "cone",
            10 when GetFloat(data, "innerRadius", 0f) > 0f => "donut",
            _ => null,
        };
        var range = GetFloat(data, "effectRange", 0f);
        var duration = GetInt64(data, "castRemMs", 0L);
        if (duration <= 0L)
            duration = GetInt64(data, "castTotalMs", GetInt64(data, "castDurationMs", 0L));
        if (shape is null || range is <= 0f or > 200f || duration is <= 0L or > 120_000L || atMs > long.MaxValue - duration)
            return null;

        var ground = GetBool(data, "targetArea", false);
        var x = GetNullableFloat(data, ground ? "castX" : "actorX");
        var z = GetNullableFloat(data, ground ? "castZ" : "actorZ");
        if (x is null || z is null)
            return null;

        var width = shape switch
        {
            "rect" or "cross" => GetFloat(data, "xAxis", 0f) / 2f,
            "cone" => GetFloat(data, "coneHalfAngleRad", 0f),
            "donut" => GetFloat(data, "innerRadius", 0f),
            _ => 0f,
        };
        if (shape is "rect" or "cross" && width <= 0f)
            return null;
        var facing = GetFloat(data, "castRot", GetFloat(data, "actorRot", 0f));
        return new ReplayCastGeometry(action, shape, x.Value, z.Value, range, width, facing, atMs + duration, actor);
    }

    private static void BackfillCastStartedGeometryFromActionEffects(
        List<ReplayTimelineEvent> events,
        Dictionary<long, ActorTrackBuilder> actorBuilders,
        Dictionary<long, long> baseActorIdByEffectiveId,
        ObjectIdAllocator objectIds,
        ref long nextInstanceActorId,
        ref int seq)
    {
        const float SamePositionDistSqThreshold = 0.25f;
        const long SiblingImpactWindowMs = 250L;

        static bool IsSamePosition(float x1, float z1, float x2, float z2)
        {
            var dx = x1 - x2;
            var dz = z1 - z2;
            return (dx * dx) + (dz * dz) <= SamePositionDistSqThreshold;
        }

        static void ComputeCastWindow(ReplayTimelineEvent ev, out long expectedEndMs, out long minAtMs, out long maxAtMs)
        {
            var dur = Math.Max(500L, ev.CastDurationMs ?? 3_000L);
            expectedEndMs = ev.AtMs + dur;
            minAtMs = ev.CastDurationMs.HasValue
                ? ev.AtMs + Math.Max(200L, (long)(dur * 0.55))
                : ev.AtMs;
            maxAtMs = expectedEndMs + 1_500L;
        }

        static bool HasWaypointAt(ActorTrackBuilder builder, long atMs)
        {
            for (var wi = 0; wi < builder.Waypoints.Count; wi++)
            {
                if (builder.Waypoints[wi].AtMs == atMs)
                    return true;
            }
            return false;
        }

        long GetBaseActorId(long actorId) =>
            baseActorIdByEffectiveId.TryGetValue(actorId, out var baseId) ? baseId : actorId;

        var originalCount = events.Count;
        var matchedEffects = new bool[originalCount];
        var matchedImpactAtMs = new long?[originalCount];

        // Pass 1：精确同源（SourceActorId）回填读条坐标，仅消费同一坐标簇的并发 ActionEffect。
        for (var i = 0; i < originalCount; i++)
        {
            var ev = events[i];
            if (ev.Kind != ReplayTimelineEventKind.CastStarted || ev.ActionId == 0u)
                continue;

            ComputeCastWindow(ev, out var expectedEndMs, out var minAtMs, out var maxAtMs);

            var bestPrimaryIdx = -1;
            var bestPrimaryDiff = long.MaxValue;
            var bestPrimaryTargetMatch = false;
            var bestPrimaryPosMatch = false;

            var bestFallbackIdx = -1;
            var bestFallbackDiff = long.MaxValue;
            var bestFallbackTargetMatch = false;
            var bestFallbackPosMatch = false;

            var evHasPos = ev.X.HasValue && ev.Z.HasValue;

            for (var j = i + 1; j < originalCount; j++)
            {
                var cand = events[j];
                if (cand.AtMs > maxAtMs)
                    break;
                if (matchedEffects[j]
                    || cand.Kind != ReplayTimelineEventKind.ActionEffect
                    || cand.SourceActorId != ev.SourceActorId
                    || cand.ActionId != ev.ActionId
                    || !cand.X.HasValue
                    || !cand.Z.HasValue)
                {
                    continue;
                }

                var diff = Math.Abs(cand.AtMs - expectedEndMs);
                var targetMatch = !ev.TargetActorId.HasValue || cand.TargetActorId == ev.TargetActorId;
                var posMatch = evHasPos && IsSamePosition(ev.X!.Value, ev.Z!.Value, cand.X.Value, cand.Z.Value);

                if (cand.AtMs >= minAtMs)
                {
                    var better = bestPrimaryIdx < 0
                        || (posMatch && !bestPrimaryPosMatch)
                        || (posMatch == bestPrimaryPosMatch && (
                            (diff + 200L < bestPrimaryDiff)
                            || (Math.Abs(diff - bestPrimaryDiff) <= 200L && targetMatch && !bestPrimaryTargetMatch)
                            || (targetMatch == bestPrimaryTargetMatch && diff < bestPrimaryDiff)));
                    if (better)
                    {
                        bestPrimaryIdx = j;
                        bestPrimaryDiff = diff;
                        bestPrimaryTargetMatch = targetMatch;
                        bestPrimaryPosMatch = posMatch;
                    }
                }
                else
                {
                    var better = bestFallbackIdx < 0
                        || (posMatch && !bestFallbackPosMatch)
                        || (posMatch == bestFallbackPosMatch && (
                            (diff + 200L < bestFallbackDiff)
                            || (Math.Abs(diff - bestFallbackDiff) <= 200L && targetMatch && !bestFallbackTargetMatch)
                            || (targetMatch == bestFallbackTargetMatch && diff < bestFallbackDiff)));
                    if (better)
                    {
                        bestFallbackIdx = j;
                        bestFallbackDiff = diff;
                        bestFallbackTargetMatch = targetMatch;
                        bestFallbackPosMatch = posMatch;
                    }
                }
            }

            var bestIdx = bestPrimaryIdx >= 0 ? bestPrimaryIdx : bestFallbackIdx;
            if (bestIdx >= 0)
            {
                var matched = events[bestIdx];
                matchedImpactAtMs[i] = matched.AtMs;
                if (!(ev.X.HasValue && ev.Z.HasValue && ev.FacingRad.HasValue))
                {
                    var updated = ev with
                    {
                        X = ev.X ?? matched.X,
                        Z = ev.Z ?? matched.Z,
                        FacingRad = ev.FacingRad ?? matched.FacingRad,
                    };
                    events[i] = updated;
                    if (updated.X.HasValue
                        && updated.Z.HasValue
                        && actorBuilders.TryGetValue(updated.SourceActorId, out var evBuilder)
                        && evBuilder.Kind == ReplayEntityKind.Helper
                        && !HasWaypointAt(evBuilder, updated.AtMs))
                    {
                        evBuilder.AddWaypoint(new ReplayActorWaypoint(
                            updated.AtMs,
                            updated.X.Value,
                            updated.Z.Value,
                            updated.FacingRad ?? evBuilder.LastFacing,
                            evBuilder.LastTargetable));
                    }
                }

                // 仅将同一时刻、同源、同技能且同一坐标（<=0.5y）的多目标 ActionEffect 归为同一次判定，
                // 保留同波次不同坐标的多塔判定供 Pass 2 展开为独立合成读条。
                for (var k = bestIdx; k < originalCount && events[k].AtMs == matched.AtMs; k++)
                {
                    var peer = events[k];
                    if (peer.Kind == ReplayTimelineEventKind.ActionEffect
                        && peer.SourceActorId == matched.SourceActorId
                        && peer.ActionId == matched.ActionId
                        && (!peer.X.HasValue || !peer.Z.HasValue
                            || IsSamePosition(peer.X.Value, peer.Z.Value, matched.X!.Value, matched.Z!.Value)))
                    {
                        matchedEffects[k] = true;
                    }
                }
                for (var k = bestIdx - 1; k >= 0 && events[k].AtMs == matched.AtMs; k--)
                {
                    var peer = events[k];
                    if (peer.Kind == ReplayTimelineEventKind.ActionEffect
                        && peer.SourceActorId == matched.SourceActorId
                        && peer.ActionId == matched.ActionId
                        && (!peer.X.HasValue || !peer.Z.HasValue
                            || IsSamePosition(peer.X.Value, peer.Z.Value, matched.X!.Value, matched.Z!.Value)))
                    {
                        matchedEffects[k] = true;
                    }
                }
            }
        }

        // Pass 2：展开 FFLogs 去重的并发匿名 Helper begincast（同一基础 Helper 在读条结束窗内
        // 结算 K 个互异 (X,Z) 落点时，克隆 K-1 条独立合成 CastStarted 并保证各自拥有唯一 Helper SourceActorId）。
        List<ReplayTimelineEvent>? addedCastStarted = null;
        var synthCounter = 0;

        for (var i = 0; i < originalCount; i++)
        {
            var ev = events[i];
            if (ev.Kind != ReplayTimelineEventKind.CastStarted || ev.ActionId == 0u)
                continue;
            if (!actorBuilders.TryGetValue(ev.SourceActorId, out var srcBuilder)
                || srcBuilder.Kind != ReplayEntityKind.Helper)
            {
                continue;
            }

            ComputeCastWindow(ev, out var expectedEndMs, out var minAtMs, out var maxAtMs);
            var baseActorId = GetBaseActorId(ev.SourceActorId);

            long anchorMs;
            if (matchedImpactAtMs[i].HasValue)
            {
                anchorMs = matchedImpactAtMs[i]!.Value;
            }
            else
            {
                var foundFallback = false;
                var bestDiff = long.MaxValue;
                anchorMs = 0L;
                for (var j = i + 1; j < originalCount; j++)
                {
                    var cand = events[j];
                    if (cand.AtMs > maxAtMs)
                        break;
                    if (cand.AtMs < minAtMs
                        || matchedEffects[j]
                        || cand.Kind != ReplayTimelineEventKind.ActionEffect
                        || cand.ActionId != ev.ActionId
                        || !cand.X.HasValue
                        || !cand.Z.HasValue
                        || GetBaseActorId(cand.SourceActorId) != baseActorId)
                    {
                        continue;
                    }

                    var diff = Math.Abs(cand.AtMs - expectedEndMs);
                    if (!foundFallback || diff < bestDiff)
                    {
                        foundFallback = true;
                        bestDiff = diff;
                        anchorMs = cand.AtMs;
                    }
                }

                if (!foundFallback)
                    continue;
            }

            var windowStartMs = Math.Max(minAtMs, anchorMs - SiblingImpactWindowMs);
            var windowEndMs = Math.Min(maxAtMs, anchorMs + SiblingImpactWindowMs);

            var clusters = new List<(float X, float Z, float? FacingRad, long OriginalSourceActorId, long ImpactAtMs, List<int> EventIndices)>();
            for (var j = i + 1; j < originalCount; j++)
            {
                var cand = events[j];
                if (cand.AtMs > windowEndMs)
                    break;
                if (cand.AtMs < windowStartMs
                    || matchedEffects[j]
                    || cand.Kind != ReplayTimelineEventKind.ActionEffect
                    || cand.ActionId != ev.ActionId
                    || !cand.X.HasValue
                    || !cand.Z.HasValue
                    || GetBaseActorId(cand.SourceActorId) != baseActorId)
                {
                    continue;
                }

                var cx = cand.X.Value;
                var cz = cand.Z.Value;
                if (ev.X.HasValue && ev.Z.HasValue && IsSamePosition(cx, cz, ev.X.Value, ev.Z.Value))
                {
                    matchedEffects[j] = true;
                    continue;
                }

                var mergedIntoExisting = false;
                for (var ci = 0; ci < clusters.Count; ci++)
                {
                    if (IsSamePosition(cx, cz, clusters[ci].X, clusters[ci].Z))
                    {
                        clusters[ci].EventIndices.Add(j);
                        matchedEffects[j] = true;
                        mergedIntoExisting = true;
                        break;
                    }
                }

                if (!mergedIntoExisting)
                {
                    clusters.Add((cx, cz, cand.FacingRad, cand.SourceActorId, cand.AtMs, [j]));
                    matchedEffects[j] = true;
                }
            }

            if (clusters.Count == 0)
                continue;

            var claimedSourceIds = new HashSet<long>();
            var startClusterIdx = 0;
            if (!ev.X.HasValue || !ev.Z.HasValue)
            {
                var c0 = clusters[0];
                ev = ev with
                {
                    X = c0.X,
                    Z = c0.Z,
                    FacingRad = ev.FacingRad ?? c0.FacingRad,
                };
                events[i] = ev;
                if (!HasWaypointAt(srcBuilder, ev.AtMs))
                {
                    srcBuilder.AddWaypoint(new ReplayActorWaypoint(
                        ev.AtMs,
                        c0.X,
                        c0.Z,
                        ev.FacingRad ?? srcBuilder.LastFacing,
                        srcBuilder.LastTargetable));
                }
                claimedSourceIds.Add(ev.SourceActorId);
                startClusterIdx = 1;
            }
            else
            {
                claimedSourceIds.Add(ev.SourceActorId);
            }

            for (var ci = startClusterIdx; ci < clusters.Count; ci++)
            {
                var c = clusters[ci];
                long synthSourceId;
                if (!claimedSourceIds.Contains(c.OriginalSourceActorId)
                    && actorBuilders.TryGetValue(c.OriginalSourceActorId, out var existingSibling)
                    && existingSibling.Kind == ReplayEntityKind.Helper)
                {
                    synthSourceId = c.OriginalSourceActorId;
                    claimedSourceIds.Add(synthSourceId);
                    existingSibling.RecordCombatAction(ev.AtMs);
                    if (!HasWaypointAt(existingSibling, ev.AtMs))
                    {
                        existingSibling.AddWaypoint(new ReplayActorWaypoint(
                            ev.AtMs,
                            c.X,
                            c.Z,
                            c.FacingRad ?? existingSibling.LastFacing,
                            existingSibling.LastTargetable));
                    }
                }
                else
                {
                    while (actorBuilders.ContainsKey(nextInstanceActorId) && nextInstanceActorId > long.MinValue)
                        nextInstanceActorId--;
                    synthSourceId = nextInstanceActorId;
                    if (nextInstanceActorId > long.MinValue)
                        nextInstanceActorId--;

                    var synthBuilder = new ActorTrackBuilder
                    {
                        ActorId = synthSourceId,
                        ObjectId = objectIds.Next(ReplayEntityKind.Helper),
                        DataId = srcBuilder.DataId != 0u ? srcBuilder.DataId : ev.SourceDataId,
                        Name = $"{srcBuilder.Name} #synth{++synthCounter}",
                        Kind = ReplayEntityKind.Helper,
                        HitboxRadiusYalms = srcBuilder.HitboxRadiusYalms,
                        MaxHp = srcBuilder.MaxHp,
                        InitialTargetable = false,
                        SpawnAtMs = Math.Max(0L, ev.AtMs - 100L),
                        DespawnAtMs = c.ImpactAtMs + 500L,
                    };
                    synthBuilder.RecordCombatAction(ev.AtMs);
                    synthBuilder.RecordCombatAction(c.ImpactAtMs);
                    synthBuilder.AddWaypoint(new ReplayActorWaypoint(ev.AtMs, c.X, c.Z, c.FacingRad ?? 0f, false));
                    synthBuilder.AddWaypoint(new ReplayActorWaypoint(c.ImpactAtMs, c.X, c.Z, c.FacingRad ?? 0f, false));
                    actorBuilders[synthSourceId] = synthBuilder;
                    baseActorIdByEffectiveId[synthSourceId] = baseActorId;
                    claimedSourceIds.Add(synthSourceId);

                    for (var ei = 0; ei < c.EventIndices.Count; ei++)
                    {
                        var idx = c.EventIndices[ei];
                        events[idx] = events[idx] with { SourceActorId = synthSourceId };
                    }
                }

                addedCastStarted ??= [];
                addedCastStarted.Add(ev with
                {
                    Sequence = ++seq,
                    SourceActorId = synthSourceId,
                    TargetActorId = ev.TargetActorId == ev.SourceActorId ? synthSourceId : ev.TargetActorId,
                    X = c.X,
                    Z = c.Z,
                    FacingRad = c.FacingRad ?? ev.FacingRad,
                });
            }
        }

        if (addedCastStarted is { Count: > 0 })
        {
            events.AddRange(addedCastStarted);
            events.Sort(static (a, b) =>
            {
                var cmp = a.AtMs.CompareTo(b.AtMs);
                return cmp != 0 ? cmp : a.Sequence.CompareTo(b.Sequence);
            });
        }
    }
}
