using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.CombatReplay;

/// <summary>Creates an anonymous, self-contained combat-log-v1 slice for replay and regression tests.</summary>
public static class CombatLogFixture
{
    public static byte[] CreateArchive(string jsonl, long fromMs, long toMs)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(jsonl);
        if (fromMs < 0 || toMs <= fromMs)
            throw new ArgumentOutOfRangeException(nameof(toMs), "Expected 0 <= fromMs < toMs.");

        var slice = new Slice(fromMs, toMs);
        using var reader = new StringReader(jsonl);
        while (reader.ReadLine() is { } line)
        {
            if (string.IsNullOrWhiteSpace(line))
                continue;
            try
            {
                using var doc = JsonDocument.Parse(line.TrimStart('\uFEFF'));
                slice.Read(doc.RootElement);
            }
            catch (JsonException)
            {
                // A partial log row is not reliable replay evidence.
            }
        }

        var content = slice.Finish();
        var timeline = ReplayInputLoader.LoadFromCombatLogJsonl(content);
        var expectations = new
        {
            schemaVersion = 1,
            input = "slice.jsonl",
            territoryId = timeline.TerritoryId,
            durationMs = timeline.DurationMs,
            actorCount = timeline.Actors.Count,
            eventCount = timeline.Events.Count,
            incidents = slice.Incidents,
        };
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "slice.jsonl", content);
            WriteEntry(archive, "case.json", JsonSerializer.Serialize(expectations));
        }
        return ms.ToArray();
    }

    private static void WriteEntry(ZipArchive archive, string name, string text)
    {
        var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
        entry.LastWriteTime = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(text);
    }

    private sealed class Slice(long fromMs, long toMs)
    {
        private readonly Dictionary<ulong, long> _actors = [];
        private readonly Dictionary<string, Row> _initial = new(StringComparer.Ordinal);
        private readonly Dictionary<(long Source, long Target, long Id), Row> _tethers = [];
        private readonly SortedDictionary<long, string> _phases = [];
        private readonly List<Row> _selected = [];
        private Dictionary<string, object> _header = [];
        private string? _lastPhase;
        private long? _selfActorId;
        private long _duration;

        public List<object> Incidents { get; } = [];

        public void Read(JsonElement record)
        {
            if (record.ValueKind != JsonValueKind.Object || !record.TryGetProperty("ev", out var type)
                || type.ValueKind != JsonValueKind.String || !record.TryGetProperty("d", out var data)
                || data.ValueKind != JsonValueKind.Object)
                return;

            var name = type.GetString()!;
            var rawTime = Number(record, "t");
            var time = Math.Max(0, rawTime);
            _duration = Math.Max(_duration, time);
            if (rawTime >= 0)
                ObservePhase(record, data, name, time);
            if (name is "combat.start" or "combat.end")
            {
                if (data.TryGetProperty("durationMs", out var length) && length.ValueKind == JsonValueKind.Number
                    && length.TryGetInt64(out var declared))
                    _duration = Math.Max(_duration, declared);
                if (name == "combat.start")
                    _header = Keep(data, header: true);
                return;
            }

            if (time > toMs || name is not ("enc.target_seen" or "enc.event" or "enc.hit_rule" or "enc.weather"
                or "frame.actors" or "trust.move.plan" or "trust.guard.fallback" or "trust.slot.assign"
                or "trust.slot.rebind" or "trust.hit.unplanned" or "sched.cast.cancel" or "cast_interrupted"
                or "sched.submit.ok" or "sched.no_decision" or "combat.heartbeat" or "combat.toggle" or "log.dropped"))
                return;

            var row = new Row(time, name, Keep(data), _selfActorId);
            if (name == "enc.target_seen")
                ObservePlayer(row.Data, row.Id("actorId", "objectId"));
            if (name == "frame.actors" && data.TryGetProperty("actors", out var actors) && actors.ValueKind == JsonValueKind.Array)
            {
                var frame = actors.EnumerateArray()
                    .Where(static actor => actor.ValueKind == JsonValueKind.Object)
                    .Select(actor => Keep(actor)).ToArray();
                foreach (var actor in frame)
                    if (actor.GetValueOrDefault("id") is long id)
                        ObservePlayer(actor, id);
                row.Data["actors"] = frame;
            }

            if (time < fromMs)
                CaptureInitial(row);
            else
                _selected.Add(row);
        }

        private static long Number(JsonElement data, string key)
        {
            if (!data.TryGetProperty(key, out var value))
                return 0;
            if (value.ValueKind == JsonValueKind.String)
                return long.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : 0;
            return value.ValueKind == JsonValueKind.Number && value.TryGetInt64(out var number) ? number : 0;
        }

        private void ObservePlayer(Dictionary<string, object> actor, long id)
        {
            if (id == 0 || (actor.GetValueOrDefault("entityKind") ?? actor.GetValueOrDefault("kind")) is not "Player")
                return;
            var position = actor.GetValueOrDefault("partyPos") ?? actor.GetValueOrDefault("partyPosition") ?? actor.GetValueOrDefault("pos");
            if (_header.TryGetValue("partyPosition", out var self) ? Equals(position, self) : _selfActorId is null)
                _selfActorId = id;
        }

        private void ObservePhase(JsonElement record, JsonElement data, string name, long time)
        {
            static string? Text(JsonElement obj, string key) =>
                obj.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

            // Match CombatLogReader, including phase clocks attached to otherwise discarded rows.
            var transition = name is "enc.phase.enter" or "enc.phase.transition" or "trust.phase";
            var phase = (transition ? Text(data, "toPhase") ?? Text(data, "phase") ?? Text(data, "phaseName") : null)
                ?? Text(record, "phase");
            if (string.IsNullOrWhiteSpace(phase) || phase == _lastPhase)
                return;
            var elapsed = Math.Clamp(Number(record, "pt"), 0, time);
            var boundary = transition ? time : time - elapsed;
            if (boundary > fromMs && boundary < toMs && (_lastPhase is not null || transition || elapsed > 0))
                _phases.TryAdd(boundary, transition ? name : "enc.phase.transition");
            _lastPhase = phase;
        }

        private void CaptureInitial(Row row)
        {
            var source = row.Id("actorId", "sourceActorId", "objectId");
            var target = row.Id("targetId", "targetActorId");
            var action = row.Id("actionId");
            var key = row.Name switch
            {
                "enc.target_seen" => "actor-" + source,
                "enc.hit_rule" => "rule-" + action,
                "enc.weather" or "frame.actors" or "trust.move.plan" or "combat.heartbeat" => row.Name,
                "combat.toggle" => "toggle-" + row.Data.GetValueOrDefault("toggle"),
                _ => null,
            };
            if (row.Name == "enc.event")
            {
                var cast = $"cast-{source}-{action}";
                var status = $"status-{source}-{target}-{action}";
                switch (row.Kind)
                {
                    case "CastStarted": key = cast; break;
                    case "CastFinished" or "CastCancelled" or "ActionEffect": _initial.Remove(cast); break;
                    case "StatusApplied": key = status; break;
                    case "StatusRemoved": _initial.Remove(status); break;
                    case "Tether": _tethers[(source, target, action)] = row; break;
                    case "TetherBroken":
                        // Live break events can omit the target or report a zero tether ID.
                        foreach (var link in _tethers.Keys)
                            if ((action == 0 || link.Id == action) && (target == 0
                                ? link.Source == source || link.Target == source
                                : link.Source == source && link.Target == target))
                                _tethers.Remove(link);
                        break;
                }
            }
            else if (row.Name is "sched.cast.cancel" or "cast_interrupted" && row.SelfActorId is { } self)
                _initial.Remove($"cast-{self}-{action}");

            if (key is not null)
                _initial[key] = row;
        }

        public string Finish()
        {
            var end = Math.Min(_duration, toMs);
            var phase = 1;
            foreach (var (start, name) in _phases)
                if (start < end)
                    _selected.Add(new Row(start, name, new() { ["toPhase"] = $"P{++phase}" }));
            if (end <= fromMs || _selected.Count == 0)
                throw new InvalidDataException("No replay records fall within the requested interval.");

            var result = new StringBuilder();
            var sequence = 0;
            void Write(long time, string name, Dictionary<string, object> fields)
            {
                var category = name switch
                {
                    "cast_interrupted" => "sched",
                    "log.dropped" => "combat",
                    _ => name[..name.IndexOf('.')],
                };
                var seq = ++sequence;
                result.Append(fields.TryGetValue("toPhase", out var label)
                    ? JsonSerializer.Serialize(new { seq, t = time, lvl = "inf", cat = category, ev = name, phase = label, pt = 0, d = fields })
                    : JsonSerializer.Serialize(new { seq, t = time, lvl = "inf", cat = category, ev = name, d = fields })).Append('\n');
            }

            _header["schemaVersion"] = 1;
            _header["fightId"] = "fixture";
            _header["durationMs"] = end - fromMs;
            Write(0, "combat.start", _header);
            foreach (var row in _initial.Values.Concat(_tethers.Values).OrderBy(static row => row.Time))
            {
                if (row.Name == "enc.event" && (row.Kind == "CastStarted" || row.Id("durationMs") > 0))
                {
                    var cast = row.Kind == "CastStarted";
                    var duration = cast ? row.Id("castRemMs", "castDurationMs", "castTotalMs") : row.Id("durationMs");
                    if (cast && duration <= 0L)
                        duration = row.Id("castDurationMs", "castTotalMs");
                    var remaining = duration - (fromMs - row.Time);
                    if (remaining <= 0)
                        continue;
                    row.Data[cast ? "castDurationMs" : "durationMs"] = remaining;
                    if (cast)
                        row.Data["castRemMs"] = row.Data["castTotalMs"] = remaining;
                }
                Write(0, row.Name, row.Data);
            }
            var interruptions = new CombatLogInterruptionTracker();
            foreach (var row in _selected.OrderBy(static row => row.Time).ThenByDescending(static row => row.Data.ContainsKey("toPhase")))
            {
                var relative = row.Time - fromMs;
                var actionId = row.Id("actionId");
                if (interruptions.TryRecord(row.Name, relative, actionId, row.Kind, row.Id("actorId", "sourceActorId"), row.SelfActorId))
                    Incidents.Add(new { atMs = relative, kind = "interruption", actionId });
                else if (row.Name == "trust.hit.unplanned")
                    Incidents.Add(new { atMs = relative, kind = row.Name, actionId });
                Write(relative, row.Name, row.Data);
            }
            Write(end - fromMs, "combat.end", new() { ["durationMs"] = end - fromMs, ["hadCombat"] = true });
            return result.ToString();
        }

        // Only typed measurements and canonical game enums cross the export boundary.
        private Dictionary<string, object> Keep(JsonElement data, bool header = false)
        {
            var output = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var property in data.EnumerateObject())
            {
                var key = property.Name;
                var value = property.Value;
                if (header && key is not ("jobId" or "partyPosition" or "territoryId" or "weatherId" or "encounterId"))
                    continue;

                if (key is "actorId" or "sourceActorId" or "objectId" or "id" or "targetId" or "targetActorId" or "sourceEntityId")
                {
                    if (TryActor(value, out var actor))
                    {
                        if (actor != 0 && !_actors.ContainsKey(actor))
                            _actors.Add(actor, _actors.Count + 1L);
                        output[key] = _actors.GetValueOrDefault(actor);
                    }
                }
                else if (value.ValueKind == JsonValueKind.Number && IsMeasurement(key))
                {
                    if (value.TryGetInt64(out var integer))
                        output[key] = integer;
                    else if (value.TryGetDouble(out var number) && double.IsFinite(number))
                        output[key] = number;
                }
                else if (value.ValueKind is JsonValueKind.True or JsonValueKind.False
                    && key is "tgt" or "targetArea" or "actorTargetable" or "hitsPlayer" or "isTargetable" or "isBoss"
                        or "alive" or "inPlaceParamChange" or "isUnavoidable" or "isGcd" or "isOgcd" or "enabled"
                        or "paused" or "stopped" or "inCombat" or "value" or "stillness")
                    output[key] = value.GetBoolean();
                else if (value.ValueKind == JsonValueKind.String && CanonicalString(key, value.GetString()!) is { } safe)
                    output[key] = safe;
            }
            return output;
        }

        private static bool TryActor(JsonElement value, out ulong actor)
        {
            actor = 0;
            if (value.ValueKind == JsonValueKind.String)
                return ulong.TryParse(value.GetString(), out actor);
            if (value.ValueKind != JsonValueKind.Number)
                return false;
            if (value.TryGetUInt64(out actor))
                return true;
            if (!value.TryGetInt64(out var signed))
                return false;
            actor = unchecked((ulong)signed);
            return true;
        }

        private static bool IsMeasurement(string name) => name is
            "territoryId" or "encounterId" or "weatherId" or "next" or "dataId" or "bnpcNameId" or "battleNpcNameId"
            or "actorDataId" or "actorBnpcNameId" or "sourceDataId" or "actorHitbox" or "hitbox" or "hitboxRadius"
            or "actionId" or "aux" or "auxValue" or "extraParam" or "stacks" or "durationMs" or "castDurationMs"
            or "castTotalMs" or "castRemMs" or "castType" or "effectRange" or "xAxis" or "omenId" or "amount"
            or "x" or "y" or "z" or "facing" or "f" or "px" or "pz" or "playerX" or "playerZ"
            or "actorX" or "actorY" or "actorZ" or "actorRot" or "castX" or "castY" or "castZ" or "castRot"
            or "effectX" or "effectY" or "effectZ" or "targetX" or "targetY" or "targetZ" or "targetRot"
            or "maxHp" or "hp" or "sourceHp" or "sourceMaxHp" or "targetHp" or "targetMaxHp" or "damage"
            or "sourceHitPoints" or "sourceMaxHitPoints" or "targetHitPoints" or "targetMaxHitPoints" or "dropped"
            or "rf" or "renderFlags" or "index" or "state" or "mapEffectIndex" or "mapEffectState"
            or "outerRadius" or "innerRadiusOrHalfWidth" or "centerX" or "centerZ" or "gcdDurMs"
            or "slot" or "oldSlot" or "newSlot" or "dist" or "hazards" or "elapsedMs" or "budgetMs" or "urgency"
            or "coneHalfAngleRad" or "innerRadius" or "topHazardActionId";

        private static string? CanonicalString(string key, string raw) => key switch
        {
            "jobId" when ReplayInputLoader.ParseJobId(raw) is { } job && job != default && Enum.IsDefined(job) => job.ToString(),
            "partyPosition" or "partyPos" or "pos" when ReplayInputLoader.ParsePartyPosition(raw) is { } position
                && position != PartyPosition.None && Enum.IsDefined(position) => position.ToString(),
            "kind" or "entityKind" when ReplayInputLoader.TryParseEntityKind(raw) is { } entity => entity.ToString(),
            "kind" when Enum.TryParse<ReplayTimelineEventKind>(raw, true, out var kind) && Enum.IsDefined(kind) => kind.ToString(),
            "kind" when Enum.TryParse<SolveTier>(raw, true, out var tier) && Enum.IsDefined(tier) => tier.ToString(),
            "kind" when Enum.TryParse<ReplayHitRuleKind>(raw, true, out var rule) && Enum.IsDefined(rule) => rule.ToString(),
            "kind" or "actionKind" or "slot" when Enum.TryParse<ActionKind>(raw, true, out var action)
                && Enum.IsDefined(action) => action.ToString(),
            "toggle" when raw is "enabled" or "paused" or "stopped" => raw,
            _ => null,
        };
    }

    private sealed record Row(long Time, string Name, Dictionary<string, object> Data, long? SelfActorId = null)
    {
        public string? Kind => Data.GetValueOrDefault("kind") as string;

        public long Id(params ReadOnlySpan<string> names)
        {
            foreach (var name in names)
            {
                if (Data.TryGetValue(name, out var value) && value is long number)
                    return number;
            }
            return 0;
        }
    }
}
