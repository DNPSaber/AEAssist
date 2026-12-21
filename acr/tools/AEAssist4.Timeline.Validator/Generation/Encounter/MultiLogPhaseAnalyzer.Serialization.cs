using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Validator.Studio;

namespace AEAssist4.Timeline.Validator.Generation.Encounter;

// MultiLogPhaseAnalyzer 的 schema v4 .encounter.json 序列化。
public static partial class MultiLogPhaseAnalyzer
{
    /// <summary>将分析结果序列化为可通过 <see cref="TimelineDocumentValidator"/> 校验的 schema v4 <c>.encounter.json</c>。</summary>
    public static string SerializeEncounterJson(EncounterGenerationResult result)
    {
        ArgumentNullException.ThrowIfNull(result);

        var dict = StudioGameDictionaryLoader.Load();
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true }))
        {
            writer.WriteStartObject();
            writer.WriteNumber("schemaVersion", TimelineDocumentValidator.SupportedSchemaVersion);
            writer.WriteString("kind", "encounter");
            writer.WriteString("id", result.EncounterId);
            writer.WriteString("title", result.Title);
            var titleI18n = result.TitleI18n ?? StudioGameDictionaryLoader.TryGetEncounterI18n(dict, result.TerritoryId, result.ContentId);
            WriteOptionalI18nMap(writer, "titleI18n", titleI18n);
            if (result.TerritoryId is { } tid)
                writer.WriteNumber("territoryId", tid);
            if (result.ContentId is { } cid)
                writer.WriteNumber("contentId", cid);
            if (result.FflogsEncounterId is { } eid)
                writer.WriteNumber("encounter", eid);
            if (result.ZoneId is { } zid)
                writer.WriteNumber("zone", zid);
            if (!string.IsNullOrWhiteSpace(result.Patch))
                writer.WriteString("patch", result.Patch);

            WriteSchedule(writer, result.Schedule, dict);

            writer.WriteStartArray("evidence");
            foreach (var ev in result.Evidence)
            {
                writer.WriteStartObject();
                writer.WriteString("kind", ev.Kind);
                writer.WriteString("claim", ev.Claim);
                if (ev.Sources is { Count: > 0 })
                {
                    writer.WriteStartArray("sources");
                    foreach (var s in ev.Sources)
                        writer.WriteStringValue(s);
                    writer.WriteEndArray();
                }
                if (ev.Metrics is { Count: > 0 })
                {
                    writer.WriteStartObject("metrics");
                    foreach (var kv in ev.Metrics.OrderBy(static k => k.Key, StringComparer.Ordinal))
                        writer.WriteNumber(kv.Key, Math.Round(kv.Value, 3));
                    writer.WriteEndObject();
                }
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteStartArray("unresolved");
            foreach (var item in result.Unresolved)
            {
                writer.WriteStartObject();
                writer.WriteString("id", item.Id);
                writer.WriteString("kind", item.Kind);
                writer.WriteString("detail", item.Detail);
                if (!string.IsNullOrWhiteSpace(item.CurrentDefault))
                    writer.WriteString("currentDefault", item.CurrentDefault);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();

            writer.WriteEndObject();
            writer.Flush();
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }


    private static void WriteSchedule(Utf8JsonWriter writer, TimelineSchedule schedule, StudioGameDictionary? dict)
    {
        writer.WriteStartObject("schedule");
        writer.WriteNumber("lengthMs", schedule.LengthMs);

        writer.WriteStartArray("segments");
        foreach (var seg in schedule.Segments)
        {
            writer.WriteStartObject();
            writer.WriteNumber("startMs", seg.StartMs);
            writer.WriteNumber("endMs", seg.EndMs);
            writer.WriteString("window", FormatWindowFlags(seg.Window));
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("dotBlacklist");
        foreach (var dot in schedule.DotBlacklist)
        {
            writer.WriteStartObject();
            writer.WriteNumber("dataId", dot.DataId);
            if (!string.IsNullOrWhiteSpace(dot.Name))
                writer.WriteString("name", dot.Name);
            WriteOptionalI18nMap(writer, "nameI18n", dot.NameI18n);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        writer.WriteStartArray("targets");
        foreach (var target in schedule.Targets)
        {
            writer.WriteStartObject();
            writer.WriteString("id", target.Id);
            writer.WriteNumber("dataId", target.DataId);
            var resolvedBnpcNameId = target.BnpcNameId ?? StudioGameDictionaryLoader.TryGetTargetBnpcNameId(dict, target.DataId);
            if (resolvedBnpcNameId is { } bnid)
                writer.WriteNumber("bnpcNameId", bnid);
            if (!string.IsNullOrWhiteSpace(target.Name))
                writer.WriteString("name", target.Name);
            WriteOptionalI18nMap(writer, "nameI18n", target.NameI18n ?? StudioGameDictionaryLoader.TryGetTargetI18n(dict, target.DataId));
            writer.WriteString("role", target.Role == TimelineTargetRole.Focus ? "focus" : "aoe");
            writer.WriteNumber("spawnMs", target.SpawnMs);
            if (target.DespawnMs is { } dm)
                writer.WriteNumber("despawnMs", dm);
            if (target.Targetable.Count > 0)
            {
                writer.WriteStartArray("targetable");
                foreach (var interval in target.Targetable)
                {
                    writer.WriteStartArray();
                    writer.WriteNumberValue(interval.StartMs);
                    writer.WriteNumberValue(interval.EndMs);
                    writer.WriteEndArray();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject();
        }
        writer.WriteEndArray();

        if (schedule.Events.Count > 0)
        {
            writer.WriteStartArray("events");
            foreach (var ev in schedule.Events)
                WriteEvent(writer, ev, dict);
            writer.WriteEndArray();
        }

        if (schedule.PhaseGraph is { } graph)
        {
            writer.WriteStartObject("phaseGraph");
            writer.WriteString("initialPhaseId", graph.InitialPhaseId);
            writer.WriteStartArray("phases");
            foreach (var phase in graph.Phases)
            {
                writer.WriteStartObject();
                writer.WriteString("id", phase.Id);
                if (!string.IsNullOrWhiteSpace(phase.Name))
                    writer.WriteString("name", phase.Name);
                WriteOptionalI18nMap(writer, "nameI18n", phase.NameI18n);
                if (phase.Reentrant)
                    writer.WriteBoolean("reentrant", true);
                if (phase.ExpectedDurationMs is { } expectedDurationMs)
                    writer.WriteNumber("expectedDurationMs", expectedDurationMs);

                if (phase.Windows.Count > 0)
                {
                    writer.WriteStartArray("windows");
                    foreach (var w in phase.Windows)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("offsetMs", w.OffsetMs);
                        writer.WriteNumber("durationMs", w.DurationMs);
                        writer.WriteString("window", FormatWindowFlags(w.Window));
                        if (!string.IsNullOrWhiteSpace(w.TargetId))
                            writer.WriteString("targetId", w.TargetId);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }

                if (phase.Events.Count > 0)
                {
                    writer.WriteStartArray("events");
                    foreach (var ev in phase.Events)
                        WriteEvent(writer, ev, dict);
                    writer.WriteEndArray();
                }

                if (phase.Transitions.Count > 0)
                {
                    writer.WriteStartArray("transitions");
                    foreach (var tr in phase.Transitions)
                    {
                        writer.WriteStartObject();
                        writer.WriteString("targetPhaseId", tr.TargetPhaseId);
                        writer.WriteNumber("priority", tr.Priority);
                        if (tr.EntryOffsetMs != 0)
                            writer.WriteNumber("entryOffsetMs", tr.EntryOffsetMs);
                        writer.WritePropertyName("trigger");
                        WriteTrigger(writer, tr.Trigger);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }

                if (phase.SyncPoints.Count > 0)
                {
                    writer.WriteStartArray("syncPoints");
                    foreach (var sp in phase.SyncPoints)
                    {
                        writer.WriteStartObject();
                        writer.WriteNumber("expectedOffsetMs", sp.ExpectedOffsetMs);
                        writer.WriteNumber("windowBeforeMs", sp.WindowBeforeMs);
                        writer.WriteNumber("windowAfterMs", sp.WindowAfterMs);
                        writer.WritePropertyName("trigger");
                        WriteTrigger(writer, sp.Trigger);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray();
                }

                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        writer.WriteEndObject();
    }

    private static void WriteEvent(Utf8JsonWriter writer, TimelineEncounterEvent ev, StudioGameDictionary? dict)
    {
        writer.WriteStartObject();
        writer.WriteString("id", ev.Id);
        writer.WriteNumber("offsetMs", ev.OffsetMs);
        writer.WriteNumber("actionId", ev.ActionId);
        if (ev.ActionIds.Count > 0)
        {
            writer.WriteStartArray("actionIds");
            foreach (var alias in ev.ActionIds)
                writer.WriteNumberValue(alias);
            writer.WriteEndArray();
        }
        if (!string.IsNullOrWhiteSpace(ev.Name))
            writer.WriteString("name", ev.Name);
        WriteOptionalI18nMap(writer, "nameI18n", ev.NameI18n ?? StudioGameDictionaryLoader.TryGetActionI18n(dict, ev.ActionId));
        writer.WriteNumber("castMs", ev.CastMs);
        writer.WriteNumber("impactOffsetMs", ev.ImpactOffsetMs);
        writer.WriteString("kind", ev.Kind.ToString());
        writer.WriteString("damageType", ev.DamageType.ToString());
        writer.WriteString("severity", ev.Severity.ToString());
        if (ev.Skippable)
            writer.WriteBoolean("skippable", true);
        if (ev.Tags.Count > 0)
        {
            writer.WriteStartArray("tags");
            foreach (var tag in ev.Tags)
                writer.WriteStringValue(tag);
            writer.WriteEndArray();
        }
        writer.WriteEndObject();
    }

    private static void WriteOptionalI18nMap(
        Utf8JsonWriter writer,
        string propertyName,
        IReadOnlyDictionary<string, string>? map)
    {
        if (map is null || map.Count == 0)
            return;

        writer.WriteStartObject(propertyName);
        foreach (var kv in map.OrderBy(static p => p.Key, StringComparer.Ordinal))
        {
            if (!string.IsNullOrWhiteSpace(kv.Key) && !string.IsNullOrWhiteSpace(kv.Value))
                writer.WriteString(kv.Key, kv.Value);
        }
        writer.WriteEndObject();
    }

    private static void WriteTrigger(Utf8JsonWriter writer, TimelinePhaseTrigger trigger)
    {
        writer.WriteStartObject();
        switch (trigger.Kind)
        {
            case TimelinePhaseTriggerKind.Time:
                writer.WriteString("kind", "time");
                writer.WriteNumber("atMs", trigger.AtMs);
                break;
            case TimelinePhaseTriggerKind.HpBelow:
                writer.WriteString("kind", "hp-below");
                writer.WriteNumber("hpPercent", trigger.HpPercent);
                if (trigger.EntityDataId is { } edid)
                    writer.WriteNumber("entityDataId", edid);
                if (trigger.BnpcNameId is { } bnid)
                    writer.WriteNumber("bnpcNameId", bnid);
                break;
            case TimelinePhaseTriggerKind.AbilityCast:
                writer.WriteString("kind", "ability-cast");
                writer.WriteNumber("actionId", trigger.ActionId);
                if (trigger.EntityDataId is { } cEdid)
                    writer.WriteNumber("entityDataId", cEdid);
                if (trigger.BnpcNameId is { } cBnid)
                    writer.WriteNumber("bnpcNameId", cBnid);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                if (trigger.CastStage != TimelineCastStage.Start)
                    writer.WriteString("stage", trigger.CastStage == TimelineCastStage.Finish ? "finish" : "start");
                break;
            case TimelinePhaseTriggerKind.ActionEffect:
                writer.WriteString("kind", "action-effect");
                writer.WriteNumber("actionId", trigger.ActionId);
                if (trigger.EntityDataId is { } effectData)
                    writer.WriteNumber("entityDataId", effectData);
                if (trigger.BnpcNameId is { } effectName)
                    writer.WriteNumber("bnpcNameId", effectName);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.ActorSpawn:
                writer.WriteString("kind", "actor-spawn");
                if (trigger.NameId > 0)
                    writer.WriteNumber("nameId", trigger.NameId);
                if (trigger.EntityDataId is { } spawnEdid)
                    writer.WriteNumber("entityDataId", spawnEdid);
                break;
            case TimelinePhaseTriggerKind.TargetableChanged:
                writer.WriteString("kind", "targetable-changed");
                writer.WriteBoolean("targetable", trigger.Targetable);
                if (trigger.EntityDataId is { } targetData)
                    writer.WriteNumber("entityDataId", targetData);
                if (trigger.BnpcNameId is { } targetName)
                    writer.WriteNumber("bnpcNameId", targetName);
                break;
            case TimelinePhaseTriggerKind.VoiceLine:
                writer.WriteString("kind", "voice-line");
                if (!string.IsNullOrWhiteSpace(trigger.Text))
                    writer.WriteString("text", trigger.Text);
                if (trigger.YellId is { } yellId)
                    writer.WriteNumber("yellId", yellId);
                break;
            case TimelinePhaseTriggerKind.StatusChanged:
                writer.WriteString("kind", "status-changed");
                writer.WriteNumber("statusId", trigger.StatusId);
                writer.WriteBoolean("gained", trigger.StatusGained);
                if (trigger.MinStacks is { } minStacks)
                    writer.WriteNumber("minStacks", minStacks);
                if (trigger.EntityDataId is { } stEdid)
                    writer.WriteNumber("entityDataId", stEdid);
                if (trigger.BnpcNameId is { } stBnid)
                    writer.WriteNumber("bnpcNameId", stBnid);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.ActorDespawn:
                writer.WriteString("kind", "actor-despawn");
                if (trigger.NameId > 0)
                    writer.WriteNumber("nameId", trigger.NameId);
                if (trigger.EntityDataId is { } despawnEdid)
                    writer.WriteNumber("entityDataId", despawnEdid);
                if (trigger.AllCleared)
                    writer.WriteBoolean("allCleared", true);
                break;
            case TimelinePhaseTriggerKind.Headmarker:
                writer.WriteString("kind", "headmarker");
                writer.WriteNumber("iconId", trigger.IconId);
                if (trigger.EntityDataId is { } hmEdid)
                    writer.WriteNumber("entityDataId", hmEdid);
                if (trigger.BnpcNameId is { } hmBnid)
                    writer.WriteNumber("bnpcNameId", hmBnid);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.Tether:
                writer.WriteString("kind", "tether");
                writer.WriteNumber("tetherId", trigger.TetherId);
                writer.WriteBoolean("active", trigger.Active);
                if (trigger.EntityDataId is { } thEdid)
                    writer.WriteNumber("entityDataId", thEdid);
                if (trigger.BnpcNameId is { } thBnid)
                    writer.WriteNumber("bnpcNameId", thBnid);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.MapEffect:
                writer.WriteString("kind", "map-effect");
                writer.WriteNumber("index", trigger.MapIndex);
                writer.WriteNumber("state", trigger.MapState);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.DirectorUpdate:
                writer.WriteString("kind", "director-update");
                writer.WriteNumber("updateId", trigger.DirectorUpdateId);
                if (trigger.DirectorParam1 is { } dirP1)
                    writer.WriteNumber("param1", dirP1);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.ActionTimeline:
                writer.WriteString("kind", "action-timeline");
                writer.WriteNumber("timelineId", trigger.ActionTimelineId);
                if (trigger.EntityDataId is { } atEdid)
                    writer.WriteNumber("entityDataId", atEdid);
                if (trigger.BnpcNameId is { } atBnid)
                    writer.WriteNumber("bnpcNameId", atBnid);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.WeatherChanged:
                writer.WriteString("kind", "weather-changed");
                if (trigger.WeatherId is { } weatherId)
                    writer.WriteNumber("weatherId", weatherId);
                if (trigger.Occurrence > 1)
                    writer.WriteNumber("occurrence", trigger.Occurrence);
                break;
            case TimelinePhaseTriggerKind.Variable:
                writer.WriteString("kind", "variable");
                writer.WriteString("variableName", trigger.VariableName);
                writer.WriteString("variableValue", trigger.VariableValue);
                break;
            case TimelinePhaseTriggerKind.Any:
                writer.WriteString("kind", "any");
                writer.WriteStartArray("children");
                foreach (var child in trigger.Children)
                    WriteTrigger(writer, child);
                writer.WriteEndArray();
                break;
            case TimelinePhaseTriggerKind.All:
                writer.WriteString("kind", "all");
                writer.WriteStartArray("children");
                foreach (var child in trigger.Children)
                    WriteTrigger(writer, child);
                writer.WriteEndArray();
                break;
            default:
                throw new InvalidOperationException($"Unsupported trigger kind '{trigger.Kind}'.");
        }
        writer.WriteEndObject();
    }

    private static string FormatWindowFlags(TimelineWindowFlags flags)
    {
        var tokens = new List<string>(4);
        if ((flags & TimelineWindowFlags.Untargetable) != 0) tokens.Add("untargetable");
        if ((flags & TimelineWindowFlags.Invulnerable) != 0) tokens.Add("invulnerable");
        if ((flags & TimelineWindowFlags.ActionLocked) != 0) tokens.Add("action-locked");
        if ((flags & TimelineWindowFlags.PlayerDead) != 0) tokens.Add("player-dead");
        return tokens.Count == 0 ? "untargetable" : string.Join('+', tokens);
    }
}
