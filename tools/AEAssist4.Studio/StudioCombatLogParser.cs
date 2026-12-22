using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using AEAssist4.CombatReplay;

namespace AEAssist4.Studio;

/// <summary>
/// <c>combat-log-v1</c> <c>.jsonl</c> 结构化战斗日志解析器：
/// 抽取全部 <c>cat="trust"</c> 事件、<c>trust.hit.unplanned</c> 受击列表、<c>trust.guard.fallback</c> 熔断、
/// <c>trust.slot.rebind</c> 槽位重绑定、黑板持久地标（如 <c>NL-1/2/3</c> / <c>CRYSTAL</c>）并合成 2D 轨迹帧。
/// </summary>
public static class StudioCombatLogParser
{
    private static readonly Regex ParenCoordsRegex = new(
        @"\(\s*(-?\d+(?:\.\d+)?)\s*,\s*(?:-?\d+(?:\.\d+)?\s*,\s*)?(-?\d+(?:\.\d+)?)\s*\)",
        RegexOptions.Compiled);

    private static readonly Regex NamedCoordsRegex = new(
        @"x\s*[:=]\s*(-?\d+(?:\.\d+)?)\s*[,;\s]+(?:y\s*[:=]\s*-?\d+(?:\.\d+)?\s*[,;\s]+)?z\s*[:=]\s*(-?\d+(?:\.\d+)?)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    /// <summary>解析 <c>combat-log-v1</c> JSONL 文本并返回结构化诊断摘要与 2D 回放帧序列。</summary>
    public static ParseCombatLogResponse ParseJsonl(string jsonlContent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonlContent);

        var fightId = string.Empty;
        var territoryId = 0u;
        var dutyName = string.Empty;
        var moduleKey = string.Empty;
        var jobId = string.Empty;
        var partyPosition = string.Empty;
        var strategyPresetId = string.Empty;
        var durationMs = 0L;
        var totalLines = 0;

        var trustEvents = new List<CombatLogTrustEventDto>(64);
        var unplannedHits = new List<CombatLogUnplannedHitDto>(16);
        var guardFallbacks = new List<CombatLogGuardFallbackDto>(8);
        var slotRebinds = new List<CombatLogSlotRebindDto>(8);
        var landmarks = new List<CombatLogBlackboardLandmarkDto>(16);

        var actorMeta = new Dictionary<long, ActorMeta>();
        var currentActors = new Dictionary<long, ReplayActorFramePose>();
        var activeCasts = new List<ActiveCastHazard>();
        var timelineFrames = new List<CombatLogFrameDto>(128);

        var playerX = 0f;
        var playerZ = 0f;
        float? moveTargetX = null;
        float? moveTargetZ = null;
        string? currentPhase = null;
        long frameCounter = 0L;

        using var reader = new StringReader(jsonlContent);
        string? line;
        while ((line = reader.ReadLine()) is not null)
        {
            var trimmed = line.Trim();
            if (trimmed.Length == 0)
                continue;

            totalLines++;
            JsonDocument doc;
            try
            {
                doc = JsonDocument.Parse(trimmed);
            }
            catch (JsonException)
            {
                continue;
            }

            using (doc)
            {
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object)
                    continue;

                var seq = GetInt64(root, "seq", totalLines);
                var atMs = Math.Max(0L, GetInt64(root, "t", 0L));
                var frame = GetInt64(root, "f", 0L);
                var lvl = GetString(root, "lvl") ?? "inf";
                var cat = GetString(root, "cat") ?? string.Empty;
                var ev = GetString(root, "ev") ?? string.Empty;
                var phase = GetString(root, "phase");
                var src = GetString(root, "src");
                var msg = GetString(root, "msg");

                if (!string.IsNullOrWhiteSpace(phase))
                    currentPhase = phase;
                if (atMs > durationMs)
                    durationMs = atMs;

                var hasD = root.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.Object;

                if (string.Equals(cat, "trust", StringComparison.OrdinalIgnoreCase))
                {
                    trustEvents.Add(new CombatLogTrustEventDto
                    {
                        Seq = seq,
                        AtMs = atMs,
                        Frame = frame,
                        Level = lvl,
                        Event = ev,
                        Phase = currentPhase,
                        Source = src,
                        Message = msg,
                        Data = hasD ? d.Clone() : null,
                    });
                }

                var emitFrame = false;

                switch (ev)
                {
                    case "combat.start":
                        if (hasD)
                        {
                            fightId = GetString(d, "fightId") ?? fightId;
                            territoryId = GetUInt32(d, "territoryId", territoryId);
                            dutyName = GetString(d, "dutyName") ?? dutyName;
                            moduleKey = GetString(d, "moduleKey") ?? moduleKey;
                            jobId = GetString(d, "jobId") ?? jobId;
                            partyPosition = GetString(d, "partyPosition") ?? partyPosition;
                            strategyPresetId = GetString(d, "strategyPresetId") ?? strategyPresetId;
                            var declaredDur = GetInt64(d, "durationMs", 0L);
                            if (declaredDur > durationMs)
                                durationMs = declaredDur;
                        }
                        break;

                    case "combat.end":
                        if (hasD)
                        {
                            var endDur = GetInt64(d, "durationMs", 0L);
                            if (endDur > durationMs)
                                durationMs = endDur;
                        }
                        break;

                    case "enc.target_seen":
                        if (hasD)
                        {
                            var actorId = GetInt64(d, "actorId", 0L);
                            var dataId = GetUInt32(d, "dataId", 0u);
                            if (actorId == 0L)
                                actorId = dataId != 0u ? (long)dataId : -(actorMeta.Count + 1);
                            var kind = GetString(d, "entityKind") ?? "Boss";
                            var pos = GetString(d, "partyPos");
                            var name = GetString(d, "name") ?? $"Entity_{actorId}";
                            actorMeta[actorId] = new ActorMeta(actorId, kind, pos, name);

                            var ax = GetNullableFloat(d, "x");
                            var az = GetNullableFloat(d, "z");
                            if (ax.HasValue && az.HasValue)
                            {
                                var facing = GetFloat(d, "facing", 0f);
                                var pose = new ReplayActorFramePose(actorId, kind, pos, ax.Value, az.Value, facing, true);
                                currentActors[actorId] = pose;

                                if (string.Equals(kind, "Player", StringComparison.OrdinalIgnoreCase)
                                    && !string.IsNullOrEmpty(partyPosition)
                                    && string.Equals(pos, partyPosition, StringComparison.OrdinalIgnoreCase))
                                {
                                    playerX = ax.Value;
                                    playerZ = az.Value;
                                }

                                if (string.Equals(kind, "EventObj", StringComparison.OrdinalIgnoreCase))
                                {
                                    landmarks.Add(new CombatLogBlackboardLandmarkDto
                                    {
                                        Seq = seq,
                                        AtMs = atMs,
                                        Phase = currentPhase,
                                        Kind = "eventobj",
                                        Key = name,
                                        Label = DeriveLandmarkLabel(name, null),
                                        ValueSummary = $"({ax.Value:F1}, {az.Value:F1})",
                                        EntityId = GetUInt64(d, "objectId", 0UL),
                                        X = ax.Value,
                                        Z = az.Value,
                                    });
                                }

                                emitFrame = true;
                            }
                        }
                        break;

                    case "frame.actors":
                        if (hasD && d.TryGetProperty("actors", out var actorsArr) && actorsArr.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var item in actorsArr.EnumerateArray())
                            {
                                var aId = GetInt64(item, "id", 0L);
                                if (aId == 0L)
                                    continue;

                                var ax = GetNullableFloat(item, "x");
                                var az = GetNullableFloat(item, "z");
                                if (!ax.HasValue || !az.HasValue)
                                    continue;

                                actorMeta.TryGetValue(aId, out var meta);
                                var kind = GetString(item, "kind") ?? meta?.Kind ?? "Player";
                                var pos = GetString(item, "pos") ?? meta?.PartyPosition;
                                var facing = GetFloat(item, "f", GetFloat(item, "facing", 0f));
                                var alive = GetBool(item, "alive", true);

                                currentActors[aId] = new ReplayActorFramePose(aId, kind, pos, ax.Value, az.Value, facing, alive);
                                if (string.Equals(kind, "Player", StringComparison.OrdinalIgnoreCase)
                                    && (string.IsNullOrEmpty(partyPosition)
                                        || string.Equals(pos, partyPosition, StringComparison.OrdinalIgnoreCase)))
                                {
                                    playerX = ax.Value;
                                    playerZ = az.Value;
                                }
                            }
                            emitFrame = true;
                        }
                        break;

                    case "enc.cast":
                        if (hasD)
                        {
                            var actionId = GetUInt32(d, "actionId", 0u);
                            var dur = GetInt64(d, "durationMs", 3000L);
                            var cx = GetNullableFloat(d, "x");
                            var cz = GetNullableFloat(d, "z");
                            if (!cx.HasValue || !cz.HasValue)
                            {
                                var srcId = GetInt64(d, "sourceActorId", 0L);
                                if (srcId != 0L && currentActors.TryGetValue(srcId, out var srcPose))
                                {
                                    cx ??= srcPose.X;
                                    cz ??= srcPose.Z;
                                }
                            }

                            if (cx.HasValue && cz.HasValue)
                            {
                                var radius = GetFloat(d, "radius", 6.0f);
                                var shape = GetString(d, "shape") ?? "Circle";
                                activeCasts.Add(new ActiveCastHazard(
                                    actionId,
                                    shape,
                                    cx.Value,
                                    cz.Value,
                                    radius,
                                    GetFloat(d, "param2", 0f),
                                    GetFloat(d, "facing", 0f),
                                    atMs + Math.Max(500L, dur)));
                                emitFrame = true;
                            }
                        }
                        break;

                    case "trust.phase":
                        if (hasD)
                        {
                            var toPhase = GetString(d, "toPhase");
                            if (!string.IsNullOrWhiteSpace(toPhase))
                                currentPhase = toPhase;
                        }
                        break;

                    case "trust.move.plan":
                        if (hasD)
                        {
                            var tx = GetNullableFloat(d, "x");
                            var tz = GetNullableFloat(d, "z");
                            if (tx.HasValue && tz.HasValue)
                            {
                                moveTargetX = tx.Value;
                                moveTargetZ = tz.Value;
                                emitFrame = true;
                            }
                        }
                        break;

                    case "trust.bb.write":
                        if (hasD)
                        {
                            var kind = GetString(d, "kind") ?? "scalar";
                            var key = GetString(d, "key") ?? "(unnamed)";
                            var val = GetString(d, "val");
                            var entityId = GetUInt64(d, "entityId", 0UL);
                            var x = GetNullableFloat(d, "x");
                            var z = GetNullableFloat(d, "z");
                            if (!x.HasValue || !z.HasValue)
                                TryParseCoords(val, out x, out z);

                            landmarks.Add(new CombatLogBlackboardLandmarkDto
                            {
                                Seq = seq,
                                AtMs = atMs,
                                Phase = currentPhase,
                                Kind = kind,
                                Key = key,
                                Label = DeriveLandmarkLabel(key, val),
                                ValueSummary = val,
                                EntityId = entityId,
                                X = x,
                                Z = z,
                            });
                            emitFrame = true;
                        }
                        break;

                    case "trust.slot.rebind":
                        if (hasD)
                        {
                            slotRebinds.Add(new CombatLogSlotRebindDto
                            {
                                Seq = seq,
                                AtMs = atMs,
                                Phase = currentPhase,
                                Mechanic = GetString(d, "mechanic") ?? "unknown",
                                OldSlot = (int)GetInt64(d, "oldSlot", -1L),
                                NewSlot = (int)GetInt64(d, "newSlot", -1L),
                                Spot = GetString(d, "spot"),
                                Reason = GetString(d, "reason") ?? msg ?? string.Empty,
                            });
                            emitFrame = true;
                        }
                        break;

                    case "trust.guard.fallback":
                        if (hasD)
                        {
                            guardFallbacks.Add(new CombatLogGuardFallbackDto
                            {
                                Seq = seq,
                                AtMs = atMs,
                                Phase = currentPhase,
                                Reason = GetString(d, "reason") ?? msg ?? "budget_exceeded",
                                ElapsedMs = GetDouble(d, "elapsedMs", 0.0),
                                BudgetMs = GetDouble(d, "budgetMs", 0.0),
                                Breaches = (int)GetInt64(d, "breaches", 1L),
                                FallbackLevel = GetString(d, "fallbackLevel"),
                            });
                            emitFrame = true;
                        }
                        break;

                    case "trust.hit.unplanned":
                        if (hasD)
                        {
                            var actionId = GetUInt32(d, "actionId", 0u);
                            var actionName = GetString(d, "actionName") ?? (actionId > 0u ? $"Action#{actionId}" : "UnknownAction");
                            var hx = GetNullableFloat(d, "playerX");
                            var hz = GetNullableFloat(d, "playerZ");
                            if (hx.HasValue && hz.HasValue)
                            {
                                playerX = hx.Value;
                                playerZ = hz.Value;
                            }

                            unplannedHits.Add(new CombatLogUnplannedHitDto
                            {
                                Seq = seq,
                                AtMs = atMs,
                                Phase = currentPhase,
                                ActionId = actionId,
                                ActionName = actionName,
                                SourceEntityId = GetUInt64(d, "sourceEntityId", 0UL),
                                SourceDataId = GetUInt32(d, "sourceDataId", 0u),
                                Damage = GetInt64(d, "damage", 0L),
                                MechanicHint = GetString(d, "mechanicHint") ?? msg,
                                PlayerX = hx,
                                PlayerZ = hz,
                            });
                            emitFrame = true;
                        }
                        break;
                }

                if (emitFrame)
                {
                    PruneExpiredCasts(activeCasts, atMs);
                    frameCounter++;

                    var hazards = activeCasts.Select(static c => new ReplayHazardTraceItem(
                        c.ActionId,
                        c.Shape,
                        c.X,
                        c.Z,
                        c.Param1,
                        c.Param2,
                        c.FacingRad)).ToArray();

                    var activeLandmarks = landmarks
                        .Where(static l => l.X.HasValue && l.Z.HasValue)
                        .ToArray();

                    var snapshot = new CombatLogFrameDto
                    {
                        Frame = frame > 0 ? frame : frameCounter,
                        AtMs = atMs,
                        Phase = currentPhase,
                        ClientX = playerX,
                        ClientZ = playerZ,
                        TargetX = moveTargetX,
                        TargetZ = moveTargetZ,
                        Actors = currentActors.Values.ToArray(),
                        Hazards = hazards,
                        Landmarks = activeLandmarks,
                    };

                    if (timelineFrames.Count > 0 && timelineFrames[^1].AtMs == atMs)
                        timelineFrames[^1] = snapshot;
                    else
                        timelineFrames.Add(snapshot);
                }
            }
        }

        return new ParseCombatLogResponse
        {
            Ok = true,
            Metadata = new CombatLogMetadataDto
            {
                FightId = fightId,
                TerritoryId = territoryId,
                DutyName = dutyName,
                ModuleKey = moduleKey,
                JobId = jobId,
                PartyPosition = partyPosition,
                StrategyPresetId = strategyPresetId,
                DurationMs = durationMs,
                TotalLines = totalLines,
                TrustEventCount = trustEvents.Count,
            },
            TrustEvents = trustEvents,
            UnplannedHits = unplannedHits,
            GuardFallbacks = guardFallbacks,
            SlotRebinds = slotRebinds,
            Landmarks = landmarks,
            Frames = timelineFrames,
        };
    }

    private static void PruneExpiredCasts(List<ActiveCastHazard> activeCasts, long nowMs)
    {
        for (var i = activeCasts.Count - 1; i >= 0; i--)
        {
            if (activeCasts[i].ExpiresAtMs <= nowMs)
                activeCasts.RemoveAt(i);
        }
    }

    private static string DeriveLandmarkLabel(string key, string? val)
    {
        if (!string.IsNullOrWhiteSpace(val))
        {
            var upper = val.ToUpperInvariant();
            if (upper.Contains("NL-1", StringComparison.Ordinal)) return "NL-1";
            if (upper.Contains("NL-2", StringComparison.Ordinal)) return "NL-2";
            if (upper.Contains("NL-3", StringComparison.Ordinal)) return "NL-3";
            if (upper.Contains("CRYSTAL", StringComparison.Ordinal)) return "CRYSTAL";
        }

        var keyUpper = key.ToUpperInvariant();
        if (keyUpper.Contains("NL-1", StringComparison.Ordinal) || keyUpper.Contains("NEUROLINK_1", StringComparison.Ordinal)) return "NL-1";
        if (keyUpper.Contains("NL-2", StringComparison.Ordinal) || keyUpper.Contains("NEUROLINK_2", StringComparison.Ordinal)) return "NL-2";
        if (keyUpper.Contains("NL-3", StringComparison.Ordinal) || keyUpper.Contains("NEUROLINK_3", StringComparison.Ordinal)) return "NL-3";
        if (keyUpper.Contains("CRYSTAL", StringComparison.Ordinal)) return "CRYSTAL";
        return key;
    }

    private static void TryParseCoords(string? val, out float? x, out float? z)
    {
        x = null;
        z = null;
        if (string.IsNullOrWhiteSpace(val))
            return;

        var m = NamedCoordsRegex.Match(val);
        if (!m.Success)
            m = ParenCoordsRegex.Match(val);

        if (m.Success
            && float.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var px)
            && float.TryParse(m.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var pz))
        {
            x = px;
            z = pz;
        }
    }

    private static string? GetString(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop))
            return null;
        return prop.ValueKind == JsonValueKind.String ? prop.GetString() : null;
    }

    private static long GetInt64(JsonElement obj, string name, long fallback)
    {
        if (!obj.TryGetProperty(name, out var prop))
            return fallback;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetInt64(out var v))
            return v;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDouble(out var dv))
            return (long)dv;
        return fallback;
    }

    private static ulong GetUInt64(JsonElement obj, string name, ulong fallback)
    {
        if (!obj.TryGetProperty(name, out var prop))
            return fallback;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetUInt64(out var v))
            return v;
        return fallback;
    }

    private static uint GetUInt32(JsonElement obj, string name, uint fallback)
    {
        if (!obj.TryGetProperty(name, out var prop))
            return fallback;
        if (prop.ValueKind == JsonValueKind.Number && prop.TryGetUInt32(out var v))
            return v;
        return fallback;
    }

    private static float GetFloat(JsonElement obj, string name, float fallback)
    {
        var v = GetNullableFloat(obj, name);
        return v ?? fallback;
    }

    private static float? GetNullableFloat(JsonElement obj, string name)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Number)
            return null;
        return prop.TryGetSingle(out var f) ? f : (prop.TryGetDouble(out var d) ? (float)d : null);
    }

    private static double GetDouble(JsonElement obj, string name, double fallback)
    {
        if (!obj.TryGetProperty(name, out var prop) || prop.ValueKind != JsonValueKind.Number)
            return fallback;
        return prop.TryGetDouble(out var d) ? d : fallback;
    }

    private static bool GetBool(JsonElement obj, string name, bool fallback)
    {
        if (!obj.TryGetProperty(name, out var prop))
            return fallback;
        return prop.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => fallback,
        };
    }

    private sealed record ActorMeta(long ActorId, string Kind, string? PartyPosition, string Name);

    private sealed record ActiveCastHazard(
        uint ActionId,
        string Shape,
        float X,
        float Z,
        float Param1,
        float Param2,
        float FacingRad,
        long ExpiresAtMs);
}
