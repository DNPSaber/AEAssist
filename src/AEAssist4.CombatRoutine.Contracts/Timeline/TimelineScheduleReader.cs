using System.Text.Json;

namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 把统一文档里的 `schedule` 段解析成 <see cref="TimelineSchedule"/> 纯值（schema v4）。
/// 只读 JSON；不绑定 live actor、不读文件、不依赖 Core 的 timeline 树。
/// </summary>
public static class TimelineScheduleReader
{
    private const int MaxTriggerDepth = TimelinePhaseTrigger.MaxDepth;

    /// <summary>解析一个 `schedule` 对象；任何格式问题都抛 <see cref="FormatException"/>。</summary>
    /// <param name="schedule">`schedule` 段的 JSON 元素。</param>
    /// <param name="origin">错误信息里的来源（文件路径或 `&lt;inline&gt;`）。</param>
    /// <param name="allowBurstWindows">是否允许读取 <c>burstWindows</c>（纯副本轴默认 false，爆发时段由应对轴/职业轴贴回）。</param>
    public static TimelineSchedule Read(JsonElement schedule, string origin, bool allowBurstWindows = false)
    {
        if (schedule.ValueKind != JsonValueKind.Object)
            throw new FormatException($"Timeline schedule {origin} must be a JSON object.");

        EnsureOnlyProperties(schedule, origin,
            "lengthMs", "segments", "dotBlacklist", "targets", "burstWindows", "events", "positionalLocks", "phaseGraph", "earlyPolicies");

        if (!allowBurstWindows && schedule.TryGetProperty("burstWindows", out _))
            throw new FormatException(
                $"Timeline schedule {origin} still declares 'burstWindows'. Burst windows are a response, not a fight fact: "
                + "move them to a job timeline (.job.json) or responses/<fight-id>.json.");

        var lengthMs = RequiredLong(schedule, "lengthMs", origin);
        if (lengthMs <= 0)
            throw new FormatException($"Timeline schedule {origin} has lengthMs={lengthMs}; it must be positive.");

        var segments = ReadSegments(schedule, origin);
        var dotBlacklist = ReadDotBlacklist(schedule, origin);
        var targets = ReadTargets(schedule, origin);
        var burstWindows = allowBurstWindows ? ReadBurstWindows(schedule, origin) : [];
        var seenEventIds = new HashSet<string>(StringComparer.Ordinal);
        var events = ReadEvents(schedule, origin, defaultPhaseId: null, seenEventIds);
        var positionalLocks = ReadPositionalLocks(schedule, origin, defaultPhaseId: null);
        var phaseGraph = ReadPhaseGraph(schedule, origin, seenEventIds);

        if (phaseGraph is not null)
        {
            var knownPhases = new HashSet<string>(StringComparer.Ordinal);
            foreach (var phase in phaseGraph.Phases)
                knownPhases.Add(phase.Id);

            foreach (var ev in events)
            {
                if (ev.PhaseId is not null && !knownPhases.Contains(ev.PhaseId))
                {
                    throw new FormatException(
                        $"Timeline schedule {origin} event '{ev.Id}' references unknown phaseId '{ev.PhaseId}'.");
                }
            }

            foreach (var posLock in positionalLocks)
            {
                if (posLock.PhaseId is not null && !knownPhases.Contains(posLock.PhaseId))
                {
                    throw new FormatException(
                        $"Timeline schedule {origin} positionalLock at {posLock.OffsetMs}ms references unknown phaseId '{posLock.PhaseId}'.");
                }
            }
        }
        else
        {
            foreach (var ev in events)
            {
                if (ev.PhaseId is not null)
                {
                    throw new FormatException(
                        $"Timeline schedule {origin} event '{ev.Id}' references phaseId '{ev.PhaseId}' but no phaseGraph is declared.");
                }
            }

            foreach (var posLock in positionalLocks)
            {
                if (posLock.PhaseId is not null)
                {
                    throw new FormatException(
                        $"Timeline schedule {origin} positionalLock at {posLock.OffsetMs}ms references phaseId '{posLock.PhaseId}' but no phaseGraph is declared.");
                }
            }
        }

        if (segments.Length > 0 && segments[^1].EndMs > lengthMs)
            throw new FormatException($"Timeline schedule {origin} declares lengthMs={lengthMs} but a segment ends at {segments[^1].EndMs}ms.");
        ValidateAgainstLength(lengthMs, targets, burstWindows, origin);
        ValidateFocusConcurrency(targets, lengthMs, origin);

        try
        {
            return new TimelineSchedule(lengthMs, segments, dotBlacklist, targets, burstWindows, events, phaseGraph)
            {
                PositionalLocks = positionalLocks,
                EarlyPolicies = ReadEarlyPolicies(schedule, origin),
            };
        }
        catch (ArgumentException exception)
        {
            throw new FormatException($"Timeline schedule {origin} is invalid: {exception.Message}", exception);
        }
    }

    private static TimelineSegment[] ReadSegments(JsonElement schedule, string origin)
    {
        if (!schedule.TryGetProperty("segments", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'segments' must be an array.");

        var segments = new TimelineSegment[element.GetArrayLength()];
        var index = 0;
        var previousEnd = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object segment entry.");
            EnsureOnlyProperties(entry, origin, "startMs", "endMs", "window");

            var startMs = RequiredLong(entry, "startMs", origin);
            var endMs = RequiredLong(entry, "endMs", origin);
            if (startMs < 0)
                throw new FormatException($"Timeline schedule {origin} has a segment starting at {startMs}ms (negative).");
            if (endMs <= startMs)
                throw new FormatException($"Timeline schedule {origin} has an empty or inverted segment [{startMs},{endMs}).");
            if (startMs < previousEnd)
                throw new FormatException($"Timeline schedule {origin} has overlapping or unsorted segments at {startMs}ms.");
            previousEnd = endMs;

            segments[index++] = new TimelineSegment(startMs, endMs, ParseWindow(RequiredString(entry, "window", origin), origin));
        }

        return segments;
    }

    private static TimelineDotBlacklistEntry[] ReadDotBlacklist(JsonElement schedule, string origin)
    {
        if (!schedule.TryGetProperty("dotBlacklist", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'dotBlacklist' must be an array.");

        var entries = new TimelineDotBlacklistEntry[element.GetArrayLength()];
        var index = 0;
        var seen = new HashSet<uint>();
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object dotBlacklist entry.");
            EnsureOnlyProperties(entry, origin, "dataId", "name", "nameI18n");

            var dataId = RequiredUInt(entry, "dataId", origin);
            if (!seen.Add(dataId))
                throw new FormatException($"Timeline schedule {origin} lists dotBlacklist dataId {dataId} twice.");
            entries[index++] = new TimelineDotBlacklistEntry(dataId, OptionalString(entry, "name", origin))
            {
                NameI18n = TimelineLocale.ReadOptionalJsonMap(entry, "nameI18n", origin),
            };
        }

        return entries;
    }

    private static TimelineTarget[] ReadTargets(JsonElement schedule, string origin)
    {
        if (!schedule.TryGetProperty("targets", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'targets' must be an array.");

        var targets = new TimelineTarget[element.GetArrayLength()];
        var seenTargetIds = new HashSet<string>(StringComparer.Ordinal);
        var index = 0;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object target entry.");
            EnsureOnlyProperties(entry, origin,
                "id", "dataId", "bnpcNameId", "name", "nameI18n", "role", "spawnMs", "despawnMs", "targetable");

            var id = RequiredString(entry, "id", origin);
            if (!seenTargetIds.Add(id))
                throw new FormatException($"Timeline schedule {origin} declares duplicate target id '{id}'.");
            var dataId = RequiredUInt(entry, "dataId", origin);
            var role = ParseRole(RequiredString(entry, "role", origin), origin);
            var spawnMs = RequiredLong(entry, "spawnMs", origin);
            var despawnMs = OptionalLong(entry, "despawnMs", origin);
            var targetable = ReadTargetable(entry, origin);
            var nameI18n = TimelineLocale.ReadOptionalJsonMap(entry, "nameI18n", origin);

            try
            {
                var target = new TimelineTarget(
                    id, dataId, role, spawnMs, despawnMs, targetable,
                    OptionalUInt(entry, "bnpcNameId", origin), OptionalString(entry, "name", origin))
                {
                    NameI18n = nameI18n,
                };
                foreach (var interval in targetable)
                {
                    if (interval.StartMs < target.SpawnMs
                        || (target.DespawnMs is { } despawn && interval.EndMs > despawn))
                        throw new ArgumentException($"targetable interval [{interval.StartMs},{interval.EndMs}) is outside the target lifetime.");
                }

                targets[index++] = target;
            }
            catch (ArgumentException exception)
            {
                throw new FormatException($"Timeline schedule {origin} target '{id}' is invalid: {exception.Message}", exception);
            }
        }

        return targets;
    }

    private static TimelineInterval[] ReadTargetable(JsonElement target, string origin)
    {
        if (!target.TryGetProperty("targetable", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} target field 'targetable' must be an array.");

        var intervals = new TimelineInterval[element.GetArrayLength()];
        var index = 0;
        var previousEnd = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Array || entry.GetArrayLength() != 2)
                throw new FormatException($"Timeline schedule {origin} target 'targetable' entries must be [startMs, endMs].");
            if (entry[0].ValueKind != JsonValueKind.Number
                || entry[1].ValueKind != JsonValueKind.Number
                || !entry[0].TryGetInt64(out var startMs)
                || !entry[1].TryGetInt64(out var endMs))
                throw new FormatException($"Timeline schedule {origin} target 'targetable' entries must be integer pairs.");
            if (startMs < 0 || endMs <= startMs)
                throw new FormatException($"Timeline schedule {origin} has invalid targetable interval [{startMs},{endMs}).");
            if (startMs < previousEnd)
                throw new FormatException($"Timeline schedule {origin} has overlapping or unsorted targetable intervals at {startMs}ms.");
            previousEnd = endMs;
            intervals[index++] = new TimelineInterval(startMs, endMs);
        }

        return intervals;
    }

    private static TimelineBurstWindow[] ReadBurstWindows(JsonElement schedule, string origin)
    {
        if (!schedule.TryGetProperty("burstWindows", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'burstWindows' must be an array.");

        var windows = new TimelineBurstWindow[element.GetArrayLength()];
        var index = 0;
        var previousEnd = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object burstWindows entry.");
            EnsureOnlyProperties(entry, origin, "startMs", "endMs", "mode");

            var startMs = RequiredLong(entry, "startMs", origin);
            var endMs = RequiredLong(entry, "endMs", origin);
            if (startMs < 0 || endMs <= startMs)
                throw new FormatException($"Timeline schedule {origin} has invalid burst window [{startMs},{endMs}).");
            if (startMs < previousEnd)
                throw new FormatException($"Timeline schedule {origin} has overlapping or unsorted burst windows at {startMs}ms.");
            previousEnd = endMs;
            var mode = ParseBurstMode(RequiredString(entry, "mode", origin), origin);
            windows[index++] = new TimelineBurstWindow(startMs, endMs, mode);
        }

        return windows;
    }

    private static TimelineEncounterEvent[] ReadEvents(
        JsonElement container,
        string origin,
        string? defaultPhaseId,
        HashSet<string> seenEventIds)
    {
        if (!container.TryGetProperty("events", out var element))
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'events' must be an array.");

        var events = new TimelineEncounterEvent[element.GetArrayLength()];
        var eventIndex = 0;
        var previousOffset = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object event entry.");
            EnsureOnlyProperties(entry, origin,
                "id", "offsetMs", "actionId", "actionIds", "name", "nameI18n", "castMs", "impactOffsetMs",
                "kind", "damageType", "severity", "phaseId", "skippable", "tags", "positionalLock");

            var id = RequiredString(entry, "id", origin);
            if (!seenEventIds.Add(id))
                throw new FormatException($"Timeline schedule {origin} declares duplicate event id '{id}'.");

            var offsetMs = RequiredLong(entry, "offsetMs", origin);
            if (offsetMs < 0)
                throw new FormatException($"Timeline schedule {origin} event '{id}' has negative offsetMs {offsetMs}.");
            if (offsetMs < previousOffset)
                throw new FormatException($"Timeline schedule {origin} event '{id}' is out of order ({offsetMs}ms < {previousOffset}ms).");
            previousOffset = offsetMs;

            var actionId = OptionalUIntAllowZero(entry, "actionId", origin) ?? 0u;
            var actionIds = ReadActionIds(entry, origin, id, actionId);
            var name = OptionalString(entry, "name", origin);
            var nameI18n = TimelineLocale.ReadOptionalJsonMap(entry, "nameI18n", origin);
            var castMs = OptionalLong(entry, "castMs", origin) ?? 0L;
            var impactOffsetMs = OptionalLong(entry, "impactOffsetMs", origin) ?? castMs;
            if (castMs < 0 || impactOffsetMs < 0)
                throw new FormatException($"Timeline schedule {origin} event '{id}' has negative castMs or impactOffsetMs.");

            var kind = ParseEventKind(RequiredString(entry, "kind", origin), origin);
            var damageType = entry.TryGetProperty("damageType", out _)
                ? ParseDamageType(RequiredString(entry, "damageType", origin), origin)
                : TimelineDamageType.Unknown;
            var severity = entry.TryGetProperty("severity", out _)
                ? ParseSeverity(RequiredString(entry, "severity", origin), origin)
                : TimelineEventSeverity.Medium;
            var phaseId = OptionalString(entry, "phaseId", origin) ?? defaultPhaseId;
            if (defaultPhaseId is not null && !string.Equals(phaseId, defaultPhaseId, StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"Timeline schedule {origin} event '{id}' inside phase '{defaultPhaseId}' declares mismatched phaseId '{phaseId}'.");
            }

            var skippable = OptionalBool(entry, "skippable", origin) ?? false;
            var tags = ReadTags(entry, origin);
            var positionalLock = ReadEventPositionalLock(entry, origin, id);

            try
            {
                events[eventIndex++] = new TimelineEncounterEvent(
                    id, offsetMs, actionId, name, castMs, impactOffsetMs,
                    kind, damageType, severity, phaseId, skippable, tags)
                {
                    ActionIds = actionIds,
                    NameI18n = nameI18n,
                    PositionalLock = positionalLock,
                };
            }
            catch (ArgumentException exception)
            {
                throw new FormatException($"Timeline schedule {origin} event '{id}' is invalid: {exception.Message}", exception);
            }
        }

        return events;
    }

    private static uint[] ReadActionIds(JsonElement entry, string origin, string id, uint actionId)
    {
        if (!entry.TryGetProperty("actionIds", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} event '{id}' field 'actionIds' must be an array.");

        var length = element.GetArrayLength();
        if (length == 0)
            return [];
        var aliases = new uint[length];
        var index = 0;
        var seen = new HashSet<uint> { actionId };
        foreach (var item in element.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !item.TryGetUInt32(out var alias) || alias == 0)
                throw new FormatException($"Timeline schedule {origin} event '{id}' actionIds entries must be non-zero uint values.");
            if (actionId == 0)
                throw new FormatException($"Timeline schedule {origin} event '{id}' with actionIds must declare a non-zero actionId.");
            if (!seen.Add(alias))
                throw new FormatException($"Timeline schedule {origin} event '{id}' declares duplicate actionId variant '{alias}'.");
            aliases[index++] = alias;
        }

        return aliases;
    }

    private static string[] ReadTags(JsonElement entry, string origin)
    {
        if (!entry.TryGetProperty("tags", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} event 'tags' must be an array.");
        var tags = new string[element.GetArrayLength()];
        var index = 0;
        foreach (var item in element.EnumerateArray())
        {
            var tag = item.ValueKind == JsonValueKind.String ? item.GetString() : null;
            if (string.IsNullOrWhiteSpace(tag))
                throw new FormatException($"Timeline schedule {origin} event 'tags' entries must be non-empty strings.");
            tags[index++] = tag;
        }

        return tags;
    }

    private static TimelinePhaseGraph? ReadPhaseGraph(
        JsonElement schedule,
        string origin,
        HashSet<string> seenEventIds)
    {
        if (!schedule.TryGetProperty("phaseGraph", out var element) || element.ValueKind == JsonValueKind.Null)
            return null;
        if (element.ValueKind != JsonValueKind.Object)
            throw new FormatException($"Timeline schedule {origin} field 'phaseGraph' must be an object.");

        EnsureOnlyProperties(element, origin, "initialPhaseId", "phases");
        var initialPhaseId = RequiredString(element, "initialPhaseId", origin);
        var phasesElement = RequiredProperty(element, "phases", origin);
        if (phasesElement.ValueKind != JsonValueKind.Array || phasesElement.GetArrayLength() == 0)
            throw new FormatException($"Timeline schedule {origin} phaseGraph 'phases' must be a non-empty array.");

        var phases = new List<TimelinePhase>(phasesElement.GetArrayLength());
        var seenPhaseIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in phasesElement.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object phase entry.");
            EnsureOnlyProperties(entry, origin,
                "id", "name", "nameI18n", "entryTrigger", "windows", "events", "positionalLocks", "transitions", "syncPoints", "reentrant", "expectedDurationMs");

            var id = RequiredString(entry, "id", origin);
            if (!seenPhaseIds.Add(id))
                throw new FormatException($"Timeline schedule {origin} declares duplicate phase id '{id}'.");

            var name = OptionalString(entry, "name", origin);
            var nameI18n = TimelineLocale.ReadOptionalJsonMap(entry, "nameI18n", origin);
            TimelinePhaseTrigger? entryTrigger = null;
            if (entry.TryGetProperty("entryTrigger", out var triggerElement) && triggerElement.ValueKind != JsonValueKind.Null)
                entryTrigger = ReadPhaseTrigger(triggerElement, origin, id, depth: 0);

            var windows = ReadPhaseWindows(entry, origin, id);
            var events = ReadEvents(entry, origin, defaultPhaseId: id, seenEventIds);
            var positionalLocks = ReadPositionalLocks(entry, origin, defaultPhaseId: id);
            var transitions = ReadPhaseTransitions(entry, origin, id);
            var syncPoints = ReadPhaseSyncPoints(entry, origin, id);
            var reentrant = OptionalBool(entry, "reentrant", origin) ?? false;
            var expectedDurationMs = OptionalLong(entry, "expectedDurationMs", origin);
            if (expectedDurationMs is <= 0)
                throw new FormatException($"Timeline schedule {origin} phase '{id}' expectedDurationMs must be positive.");

            try
            {
                phases.Add(new TimelinePhase(id, name, entryTrigger, windows, events, transitions, syncPoints, reentrant)
                {
                    ExpectedDurationMs = expectedDurationMs,
                    NameI18n = nameI18n,
                    PositionalLocks = positionalLocks,
                });
            }
            catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
            {
                throw new FormatException($"Timeline schedule {origin} phase '{id}' is invalid: {exception.Message}", exception);
            }
        }

        try
        {
            return new TimelinePhaseGraph(initialPhaseId, phases);
        }
        catch (ArgumentException exception)
        {
            throw new FormatException($"Timeline schedule {origin} phaseGraph is invalid: {exception.Message}", exception);
        }
    }

    private static TimelinePhaseScript[] ReadPhaseWindows(JsonElement phase, string origin, string phaseId)
    {
        if (!phase.TryGetProperty("windows", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' field 'windows' must be an array.");

        var windows = new TimelinePhaseScript[element.GetArrayLength()];
        var index = 0;
        var previousEndByTarget = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has a non-object window entry.");
            EnsureOnlyProperties(entry, origin, "offsetMs", "durationMs", "window", "targetId");

            var offsetMs = RequiredLong(entry, "offsetMs", origin);
            var durationMs = RequiredLong(entry, "durationMs", origin);
            if (offsetMs < 0)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' window offsetMs {offsetMs} must be >= 0.");
            if (durationMs <= 0)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' window durationMs {durationMs} must be > 0.");

            var window = ParseWindow(RequiredString(entry, "window", origin), origin);
            var targetId = OptionalString(entry, "targetId", origin);
            var key = targetId ?? string.Empty;
            if (previousEndByTarget.TryGetValue(key, out var prevEnd) && offsetMs < prevEnd)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has overlapping or unsorted windows at {offsetMs}ms.");
            if (durationMs > long.MaxValue - offsetMs)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' window [{offsetMs}+{durationMs}) overflows Int64.");
            previousEndByTarget[key] = offsetMs + durationMs;

            windows[index++] = new TimelinePhaseScript(offsetMs, durationMs, window, targetId);
        }

        return windows;
    }

    private static TimelinePhaseTransition[] ReadPhaseTransitions(JsonElement phase, string origin, string phaseId)
    {
        if (!phase.TryGetProperty("transitions", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' field 'transitions' must be an array.");

        var transitions = new TimelinePhaseTransition[element.GetArrayLength()];
        var index = 0;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has a non-object transition entry.");
            EnsureOnlyProperties(entry, origin, "targetPhaseId", "trigger", "priority", "entryOffsetMs");

            var targetPhaseId = RequiredString(entry, "targetPhaseId", origin);
            var trigger = ReadPhaseTrigger(RequiredProperty(entry, "trigger", origin), origin, phaseId, depth: 0);
            var priority = OptionalInt(entry, "priority", origin) ?? 0;
            var offset = OptionalLong(entry, "entryOffsetMs", origin) ?? 0;
            if (offset < 0)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has invalid entryOffsetMs.");
            transitions[index++] = new TimelinePhaseTransition(targetPhaseId, trigger, priority) { EntryOffsetMs = offset };
        }

        return transitions;
    }

    private static TimelinePhaseSyncPoint[] ReadPhaseSyncPoints(JsonElement phase, string origin, string phaseId)
    {
        if (!phase.TryGetProperty("syncPoints", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' field 'syncPoints' must be an array.");

        var syncPoints = new TimelinePhaseSyncPoint[element.GetArrayLength()];
        var index = 0;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has a non-object syncPoint entry.");
            EnsureOnlyProperties(entry, origin, "expectedOffsetMs", "windowBeforeMs", "windowAfterMs", "trigger");

            var expectedOffsetMs = RequiredLong(entry, "expectedOffsetMs", origin);
            var windowBeforeMs = OptionalLong(entry, "windowBeforeMs", origin) ?? 0L;
            var windowAfterMs = OptionalLong(entry, "windowAfterMs", origin) ?? 0L;
            if (expectedOffsetMs < 0 || windowBeforeMs < 0 || windowAfterMs < 0)
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' syncPoint offsets/windows must be non-negative.");

            var trigger = ReadPhaseTrigger(RequiredProperty(entry, "trigger", origin), origin, phaseId, depth: 0);
            syncPoints[index++] = new TimelinePhaseSyncPoint(expectedOffsetMs, windowBeforeMs, windowAfterMs, trigger);
        }

        return syncPoints;
    }

    internal static TimelinePhaseTrigger ReadPhaseTrigger(JsonElement trigger, string origin, string phaseId, int depth)
    {
        if (depth > MaxTriggerDepth)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' trigger exceeds max nesting depth {MaxTriggerDepth}.");
        if (trigger.ValueKind != JsonValueKind.Object)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' trigger must be an object.");

        var kind = RequiredString(trigger, "kind", origin);
        switch (kind)
        {
            case "time" or "Time":
                EnsureOnlyProperties(trigger, origin, "kind", "atMs");
                var atMs = RequiredLong(trigger, "atMs", origin);
                if (atMs < 0)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' time trigger atMs must be >= 0.");
                return TimelinePhaseTrigger.Time(atMs);

            case "hp-below" or "HpBelow" or "hpBelow":
                EnsureOnlyProperties(trigger, origin, "kind", "hpPercent", "entityDataId", "bnpcNameId");
                try
                {
                    return TimelinePhaseTrigger.HpBelow(
                        RequiredFloat(trigger, "hpPercent", origin),
                        OptionalUInt(trigger, "entityDataId", origin),
                        OptionalUInt(trigger, "bnpcNameId", origin));
                }
                catch (ArgumentOutOfRangeException exception)
                {
                    throw new FormatException(
                        $"Timeline schedule {origin} phase '{phaseId}' has invalid hpPercent: {exception.Message}", exception);
                }

            case "ability-cast" or "AbilityCast" or "abilityCast":
                EnsureOnlyProperties(trigger, origin, "kind", "actionId", "entityDataId", "bnpcNameId", "occurrence", "stage");
                return TimelinePhaseTrigger.AbilityCast(
                    RequiredUInt(trigger, "actionId", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId),
                    ReadCastStage(trigger, origin, phaseId));

            case "action-effect" or "ActionEffect" or "actionEffect":
                EnsureOnlyProperties(trigger, origin, "kind", "actionId", "entityDataId", "bnpcNameId", "occurrence");
                return TimelinePhaseTrigger.ActionEffect(
                    RequiredUInt(trigger, "actionId", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "actor-spawn" or "ActorSpawn" or "actorSpawn":
                EnsureOnlyProperties(trigger, origin, "kind", "nameId", "entityDataId");
                var nameId = OptionalUIntAllowZero(trigger, "nameId", origin) ?? 0u;
                var entityDataId = OptionalUInt(trigger, "entityDataId", origin);
                if (nameId == 0 && entityDataId is null)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' actor-spawn requires nameId or entityDataId.");
                return TimelinePhaseTrigger.ActorSpawn(nameId, entityDataId);

            case "actor-despawn" or "ActorDespawn" or "actorDespawn":
                EnsureOnlyProperties(trigger, origin, "kind", "nameId", "entityDataId", "allCleared");
                var despawnNameId = OptionalUIntAllowZero(trigger, "nameId", origin) ?? 0u;
                var despawnEntityDataId = OptionalUInt(trigger, "entityDataId", origin);
                if (despawnNameId == 0 && despawnEntityDataId is null)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' actor-despawn requires nameId or entityDataId.");
                return TimelinePhaseTrigger.ActorDespawn(
                    despawnNameId,
                    despawnEntityDataId,
                    OptionalBool(trigger, "allCleared", origin) ?? false);

            case "targetable-changed" or "TargetableChanged" or "targetableChanged":
                EnsureOnlyProperties(trigger, origin, "kind", "targetable", "entityDataId", "bnpcNameId");
                return TimelinePhaseTrigger.TargetableChanged(
                    RequiredBool(trigger, "targetable", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin));

            case "voice-line" or "VoiceLine" or "voiceLine":
                EnsureOnlyProperties(trigger, origin, "kind", "text", "yellId");
                var voiceText = OptionalString(trigger, "text", origin);
                var yellId = OptionalUInt(trigger, "yellId", origin);
                if (voiceText is null && yellId is null)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' voice-line requires 'text' or 'yellId'.");
                return TimelinePhaseTrigger.VoiceLine(voiceText, yellId);

            case "status-changed" or "StatusChanged" or "statusChanged":
                EnsureOnlyProperties(trigger, origin, "kind", "statusId", "gained", "minStacks", "entityDataId", "bnpcNameId", "occurrence");
                return TimelinePhaseTrigger.StatusChanged(
                    RequiredUInt(trigger, "statusId", origin),
                    OptionalBool(trigger, "gained", origin) ?? true,
                    OptionalUInt(trigger, "minStacks", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "headmarker" or "Headmarker":
                EnsureOnlyProperties(trigger, origin, "kind", "iconId", "entityDataId", "bnpcNameId", "occurrence");
                return TimelinePhaseTrigger.Headmarker(
                    RequiredUInt(trigger, "iconId", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "tether" or "Tether":
                EnsureOnlyProperties(trigger, origin, "kind", "tetherId", "active", "entityDataId", "bnpcNameId", "occurrence");
                return TimelinePhaseTrigger.Tether(
                    RequiredUInt(trigger, "tetherId", origin),
                    OptionalBool(trigger, "active", origin) ?? true,
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "map-effect" or "MapEffect" or "mapEffect":
                EnsureOnlyProperties(trigger, origin, "kind", "index", "state", "occurrence");
                return TimelinePhaseTrigger.MapEffect(
                    RequiredByte(trigger, "index", origin),
                    RequiredUIntAllowZero(trigger, "state", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "director-update" or "DirectorUpdate" or "directorUpdate":
                EnsureOnlyProperties(trigger, origin, "kind", "updateId", "param1", "occurrence");
                return TimelinePhaseTrigger.DirectorUpdate(
                    RequiredUInt(trigger, "updateId", origin),
                    OptionalUIntAllowZero(trigger, "param1", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "action-timeline" or "ActionTimeline" or "actionTimeline":
                EnsureOnlyProperties(trigger, origin, "kind", "timelineId", "entityDataId", "bnpcNameId", "occurrence");
                return TimelinePhaseTrigger.ActionTimeline(
                    RequiredUShort(trigger, "timelineId", origin),
                    OptionalUInt(trigger, "entityDataId", origin),
                    OptionalUInt(trigger, "bnpcNameId", origin),
                    ReadOccurrence(trigger, origin, phaseId));

            case "weather-changed" or "WeatherChanged" or "weatherChanged":
                EnsureOnlyProperties(trigger, origin, "kind", "weatherId", "occurrence");
                var weatherId = RequiredByte(trigger, "weatherId", origin);
                if (weatherId == 0)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' weather-changed weatherId must be positive.");
                return TimelinePhaseTrigger.WeatherChanged(
                    weatherId,
                    ReadOccurrence(trigger, origin, phaseId));

            case "variable" or "Variable":
                EnsureOnlyProperties(trigger, origin, "kind", "variableName", "variableValue");
                return TimelinePhaseTrigger.Variable(
                    RequiredString(trigger, "variableName", origin),
                    OptionalScalarAsString(trigger, "variableValue", origin));

            case "any" or "Any":
            case "all" or "All":
                EnsureOnlyProperties(trigger, origin, "kind", "children", "triggers");
                var hasChildren = trigger.TryGetProperty("children", out var c);
                var hasTriggers = trigger.TryGetProperty("triggers", out var t);
                if (hasChildren && hasTriggers)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' {kind} trigger must not declare both 'children' and 'triggers'.");
                var childrenElement = hasChildren
                    ? c
                    : hasTriggers
                        ? t
                        : RequiredProperty(trigger, "triggers", origin);
                if (childrenElement.ValueKind != JsonValueKind.Array || childrenElement.GetArrayLength() == 0)
                    throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' {kind} trigger requires non-empty children.");
                var children = new List<TimelinePhaseTrigger>(childrenElement.GetArrayLength());
                foreach (var child in childrenElement.EnumerateArray())
                    children.Add(ReadPhaseTrigger(child, origin, phaseId, depth + 1));
                return kind is "any" or "Any"
                    ? TimelinePhaseTrigger.Any(children)
                    : TimelinePhaseTrigger.All(children);

            default:
                throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' has unknown trigger kind '{kind}'.");
        }
    }

    private static void ValidateAgainstLength(
        long lengthMs,
        TimelineTarget[] targets,
        TimelineBurstWindow[] burstWindows,
        string origin)
    {
        foreach (var target in targets)
        {
            if (target.SpawnMs >= lengthMs || (target.DespawnMs is { } despawn && despawn > lengthMs))
                throw new FormatException($"Timeline schedule {origin} target '{target.Id}' falls outside lengthMs={lengthMs}.");
            foreach (var interval in target.Targetable)
            {
                if (interval.EndMs > lengthMs)
                    throw new FormatException($"Timeline schedule {origin} target '{target.Id}' has a targetable interval ending at {interval.EndMs}ms beyond lengthMs={lengthMs}.");
            }
        }

        foreach (var window in burstWindows)
        {
            if (window.EndMs > lengthMs)
                throw new FormatException($"Timeline schedule {origin} has a burst window ending at {window.EndMs}ms beyond lengthMs={lengthMs}.");
        }
    }

    private static void ValidateFocusConcurrency(TimelineTarget[] targets, long lengthMs, string origin)
    {
        // 同一目标的区间已验证互不重叠，不足三个目标时不可能超出并发上限。
        if (targets.Length <= 2)
            return;

        var events = new List<(long TimeMs, int Delta)>();
        foreach (var target in targets)
        {
            if (target.Role != TimelineTargetRole.Focus)
                continue;

            // 只数“能打”的时段；3 个 focus 同时存活、但任一时刻最多 2 个可选中是合法局面。
            var intervals = target.Targetable.Count > 0
                ? target.Targetable
                : [new TimelineInterval(target.SpawnMs, target.DespawnMs ?? lengthMs)];
            foreach (var interval in intervals)
            {
                events.Add((interval.StartMs, 1));
                events.Add((interval.EndMs, -1));
            }
        }

        events.Sort(static (left, right) =>
            left.TimeMs != right.TimeMs ? left.TimeMs.CompareTo(right.TimeMs) : left.Delta.CompareTo(right.Delta));

        var alive = 0;
        foreach (var (timeMs, delta) in events)
        {
            alive += delta;
            if (alive > 2)
                throw new FormatException($"Timeline schedule {origin} has more than 2 targetable focus targets at {timeMs}ms.");
        }
    }

    private static TimelineWindowFlags ParseWindow(string text, string origin)
    {
        var flags = TimelineWindowFlags.None;
        foreach (var token in text.Split('+', StringSplitOptions.TrimEntries))
        {
            flags |= token switch
            {
                "untargetable" => TimelineWindowFlags.Untargetable,
                "invulnerable" => TimelineWindowFlags.Invulnerable,
                "action-locked" => TimelineWindowFlags.ActionLocked,
                "player-dead" => TimelineWindowFlags.PlayerDead,
                _ => throw new FormatException(
                    $"Timeline schedule {origin} has window '{text}'; expected tokens untargetable|invulnerable|action-locked|player-dead joined by '+'."),
            };
        }

        if (flags == TimelineWindowFlags.None)
            throw new FormatException($"Timeline schedule {origin} has window '{text}'; a segment must declare at least one window flag.");
        return flags;
    }

    private static TimelineTargetRole ParseRole(string text, string origin) => text switch
    {
        "focus" => TimelineTargetRole.Focus,
        "aoe" => TimelineTargetRole.Aoe,
        _ => throw new FormatException($"Timeline schedule {origin} has target role '{text}'; expected focus|aoe."),
    };

    private static TimelineBurstMode ParseBurstMode(string text, string origin) => text switch
    {
        "allowed" => TimelineBurstMode.Allowed,
        "forbidden" => TimelineBurstMode.Forbidden,
        _ => throw new FormatException($"Timeline schedule {origin} has burst mode '{text}'; expected allowed|forbidden."),
    };

    private static TimelineEncounterEventKind ParseEventKind(string text, string origin) => text switch
    {
        "Raidwide" or "raidwide" => TimelineEncounterEventKind.Raidwide,
        "TankBuster" or "tankBuster" or "tank-buster" => TimelineEncounterEventKind.TankBuster,
        "Bleed" or "bleed" => TimelineEncounterEventKind.Bleed,
        "MultiHit" or "multiHit" or "multi-hit" => TimelineEncounterEventKind.MultiHit,
        "Knockback" or "knockback" => TimelineEncounterEventKind.Knockback,
        "Stack" or "stack" => TimelineEncounterEventKind.Stack,
        "Spread" or "spread" => TimelineEncounterEventKind.Spread,
        "Enrage" or "enrage" => TimelineEncounterEventKind.Enrage,
        "Mechanic" or "mechanic" => TimelineEncounterEventKind.Mechanic,
        _ => throw new FormatException($"Timeline schedule {origin} has unknown event kind '{text}'."),
    };

    private static TimelineDamageType ParseDamageType(string text, string origin) => text switch
    {
        "Unknown" or "unknown" => TimelineDamageType.Unknown,
        "Physical" or "physical" => TimelineDamageType.Physical,
        "Magical" or "magical" => TimelineDamageType.Magical,
        "Darkness" or "darkness" => TimelineDamageType.Darkness,
        _ => throw new FormatException($"Timeline schedule {origin} has unknown damageType '{text}'."),
    };

    private static TimelineEventSeverity ParseSeverity(string text, string origin) => text switch
    {
        "Low" or "low" => TimelineEventSeverity.Low,
        "Medium" or "medium" => TimelineEventSeverity.Medium,
        "High" or "high" => TimelineEventSeverity.High,
        "Lethal" or "lethal" => TimelineEventSeverity.Lethal,
        _ => throw new FormatException($"Timeline schedule {origin} has unknown severity '{text}'."),
    };

    private static void EnsureOnlyProperties(JsonElement element, string origin, params ReadOnlySpan<string> allowed)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in element.EnumerateObject())
        {
            if (!allowed.Contains(property.Name))
                throw new FormatException($"Timeline schedule {origin} has unknown field '{property.Name}'.");
            if (!seen.Add(property.Name))
                throw new FormatException($"Timeline schedule {origin} declares duplicate field '{property.Name}'.");
        }
    }

    private static JsonElement RequiredProperty(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value))
            throw new FormatException($"Timeline schedule {origin} is missing required field '{name}'.");
        return value;
    }

    private static string RequiredString(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a non-empty string.");
        return text;
    }

    private static string? OptionalString(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        var text = value.ValueKind == JsonValueKind.String ? value.GetString() : null;
        if (string.IsNullOrWhiteSpace(text))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a non-empty string or null.");
        return text;
    }

    private static string? OptionalScalarAsString(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        return value.ValueKind switch
        {
            JsonValueKind.String => value.GetString(),
            JsonValueKind.True => "true",
            JsonValueKind.False => "false",
            JsonValueKind.Number => value.GetRawText(),
            _ => throw new FormatException($"Timeline schedule {origin} field '{name}' must be a scalar value."),
        };
    }

    private static bool RequiredBool(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a boolean.");
        return value.GetBoolean();
    }

    private static bool? OptionalBool(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a boolean or null.");
        return value.GetBoolean();
    }

    private static int? OptionalInt(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be an integer or null.");
        return result;
    }

    private static long RequiredLong(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be an integer.");
        return result;
    }

    private static long? OptionalLong(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt64(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be an integer or null.");
        return result;
    }

    private static float RequiredFloat(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number)
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a number.");
        var parsed = (float)value.GetDouble();
        if (!float.IsFinite(parsed))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a finite number.");
        return parsed;
    }

    private static uint RequiredUInt(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out var result) || result == 0)
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a positive integer.");
        return result;
    }

    private static uint? OptionalUInt(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out var result) || result == 0)
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a positive integer or null.");
        return result;
    }

    private static int ReadOccurrence(JsonElement element, string origin, string phaseId)
    {
        if (!element.TryGetProperty("occurrence", out var value) || value.ValueKind == JsonValueKind.Null)
            return 1;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var occurrence)
            || occurrence is < 1 or > TimelinePhaseTrigger.MaxOccurrence)
            throw new FormatException(
                $"Timeline schedule {origin} phase '{phaseId}' occurrence must be an integer in [1, {TimelinePhaseTrigger.MaxOccurrence}].");
        return occurrence;
    }

    private static TimelineCastStage ReadCastStage(JsonElement element, string origin, string phaseId)
    {
        if (!element.TryGetProperty("stage", out var value) || value.ValueKind == JsonValueKind.Null)
            return TimelineCastStage.Start;
        if (value.ValueKind != JsonValueKind.String)
            throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' ability-cast stage must be 'start' or 'finish'.");
        return value.GetString() switch
        {
            "start" or "Start" => TimelineCastStage.Start,
            "finish" or "Finish" => TimelineCastStage.Finish,
            _ => throw new FormatException($"Timeline schedule {origin} phase '{phaseId}' ability-cast stage must be 'start' or 'finish'."),
        };
    }

    private static byte RequiredByte(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetByte(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a byte (0..255).");
        return result;
    }

    private static uint RequiredUIntAllowZero(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a non-negative 32-bit integer.");
        return result;
    }

    private static ushort RequiredUShort(JsonElement element, string name, string origin)
    {
        var value = RequiredProperty(element, name, origin);
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt16(out var result) || result == 0)
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a positive 16-bit integer.");
        return result;
    }

    private static TimelinePositionalLock[] ReadPositionalLocks(
        JsonElement container,
        string origin,
        string? defaultPhaseId)
    {
        if (!container.TryGetProperty("positionalLocks", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
            throw new FormatException($"Timeline schedule {origin} field 'positionalLocks' must be an array.");

        var locks = new TimelinePositionalLock[element.GetArrayLength()];
        var index = 0;
        var previousOffset = 0L;
        foreach (var entry in element.EnumerateArray())
        {
            if (entry.ValueKind != JsonValueKind.Object)
                throw new FormatException($"Timeline schedule {origin} has a non-object positionalLocks entry.");
            EnsureOnlyProperties(entry, origin,
                "offsetMs", "durationMs", "mode", "requiredCharges", "potencyWeight", "phaseId", "reason");

            var offsetMs = RequiredLong(entry, "offsetMs", origin);
            if (offsetMs < 0)
                throw new FormatException($"Timeline schedule {origin} positionalLock has negative offsetMs {offsetMs}.");
            if (offsetMs < previousOffset)
                throw new FormatException($"Timeline schedule {origin} positionalLocks are out of order ({offsetMs}ms < {previousOffset}ms).");
            previousOffset = offsetMs;

            var durationMs = RequiredLong(entry, "durationMs", origin);
            if (durationMs <= 0)
                throw new FormatException($"Timeline schedule {origin} positionalLock at {offsetMs}ms must have positive durationMs.");

            var mode = entry.TryGetProperty("mode", out var modeElement) && modeElement.ValueKind != JsonValueKind.Null
                ? ParsePositionalLockMode(RequiredString(entry, "mode", origin), origin)
                : PositionalLockMode.AnyLocked;
            var requiredCharges = OptionalByte(entry, "requiredCharges", origin) ?? (byte)1;
            var potencyWeight = OptionalUShort(entry, "potencyWeight", origin) ?? (ushort)100;
            var phaseId = OptionalString(entry, "phaseId", origin) ?? defaultPhaseId;
            if (defaultPhaseId is not null && !string.Equals(phaseId, defaultPhaseId, StringComparison.Ordinal))
            {
                throw new FormatException(
                    $"Timeline schedule {origin} positionalLock at {offsetMs}ms inside phase '{defaultPhaseId}' declares mismatched phaseId '{phaseId}'.");
            }

            var reason = OptionalString(entry, "reason", origin);
            try
            {
                locks[index++] = new TimelinePositionalLock(offsetMs, durationMs, mode, requiredCharges, potencyWeight, phaseId, reason);
            }
            catch (ArgumentException exception)
            {
                throw new FormatException($"Timeline schedule {origin} positionalLock at {offsetMs}ms is invalid: {exception.Message}", exception);
            }
        }

        return locks;
    }

    private static TimelineEventPositionalLock? ReadEventPositionalLock(JsonElement entry, string origin, string eventId)
    {
        if (!entry.TryGetProperty("positionalLock", out var element) || element.ValueKind == JsonValueKind.Null)
            return null;
        if (element.ValueKind != JsonValueKind.Object)
            throw new FormatException($"Timeline schedule {origin} event '{eventId}' field 'positionalLock' must be an object or null.");
        EnsureOnlyProperties(element, origin, "durationMs", "mode", "requiredCharges", "potencyWeight");

        var durationMs = RequiredLong(element, "durationMs", origin);
        if (durationMs <= 0)
            throw new FormatException($"Timeline schedule {origin} event '{eventId}' positionalLock must have positive durationMs.");

        var mode = element.TryGetProperty("mode", out var modeElement) && modeElement.ValueKind != JsonValueKind.Null
            ? ParsePositionalLockMode(RequiredString(element, "mode", origin), origin)
            : PositionalLockMode.AnyLocked;
        var requiredCharges = OptionalByte(element, "requiredCharges", origin) ?? (byte)1;
        var potencyWeight = OptionalUShort(element, "potencyWeight", origin) ?? (ushort)100;

        try
        {
            return new TimelineEventPositionalLock(durationMs, mode, requiredCharges, potencyWeight);
        }
        catch (ArgumentException exception)
        {
            throw new FormatException($"Timeline schedule {origin} event '{eventId}' positionalLock is invalid: {exception.Message}", exception);
        }
    }

    private static PositionalLockMode ParsePositionalLockMode(string text, string origin) => text switch
    {
        "AnyLocked" or "anyLocked" or "any-locked" => PositionalLockMode.AnyLocked,
        "RearLocked" or "rearLocked" or "rear-locked" => PositionalLockMode.RearLocked,
        "FlankLocked" or "flankLocked" or "flank-locked" => PositionalLockMode.FlankLocked,
        "FrontOnly" or "frontOnly" or "front-only" => PositionalLockMode.FrontOnly,
        _ => throw new FormatException($"Timeline schedule {origin} has unknown positionalLock mode '{text}'."),
    };

    private static byte? OptionalByte(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetByte(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a byte (0..255) or null.");
        return result;
    }

    private static ushort? OptionalUShort(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt16(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a 16-bit non-negative integer or null.");
        return result;
    }

    private static uint? OptionalUIntAllowZero(JsonElement element, string name, string origin)
    {
        if (!element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null)
            return null;
        if (value.ValueKind != JsonValueKind.Number || !value.TryGetUInt32(out var result))
            throw new FormatException($"Timeline schedule {origin} field '{name}' must be a non-negative 32-bit integer or null.");
        return result;
    }

    // ── 可选静态阶段策略（earlyPolicies）：宽松解析，结构/引用问题保留给装载期静态校验拒绝并报告原因 ──

    private const int MaxEarlyPolicies = 64;
    private const int MaxEarlyConditionsPerPolicy = 16;
    private const int MaxEarlyEffectsPerPolicy = 8;

    private static TimelineEarlyPolicyDeclaration[] ReadEarlyPolicies(JsonElement schedule, string origin)
    {
        if (!schedule.TryGetProperty("earlyPolicies", out var element) || element.ValueKind == JsonValueKind.Null)
            return [];
        if (element.ValueKind != JsonValueKind.Array)
        {
            return
            [
                new TimelineEarlyPolicyDeclaration("", "", [], [])
                {
                    ParseError = $"Timeline schedule {origin} field 'earlyPolicies' must be an array.",
                },
            ];
        }

        var list = new List<TimelineEarlyPolicyDeclaration>();
        foreach (var entry in element.EnumerateArray())
        {
            if (list.Count >= MaxEarlyPolicies)
            {
                list.Add(new TimelineEarlyPolicyDeclaration("", "", [], [])
                {
                    ParseError = $"Timeline schedule {origin} declares more than {MaxEarlyPolicies} earlyPolicies entries; extra entries are rejected.",
                });
                break;
            }

            list.Add(ReadEarlyPolicy(entry));
        }

        return list.ToArray();
    }

    private static TimelineEarlyPolicyDeclaration ReadEarlyPolicy(JsonElement entry)
    {
        if (entry.ValueKind != JsonValueKind.Object)
        {
            return new TimelineEarlyPolicyDeclaration("", "", [], [])
            {
                ParseError = "earlyPolicies entry must be a JSON object.",
            };
        }

        var errors = new List<string>();
        var id = EarlyString(entry, "id") ?? string.Empty;
        var phaseId = EarlyString(entry, "phaseId") ?? string.Empty;

        var conditions = new List<TimelineEarlyPolicyCondition>();
        if (entry.TryGetProperty("conditions", out var conditionsElement) && conditionsElement.ValueKind != JsonValueKind.Null)
        {
            if (conditionsElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add("field 'conditions' must be an array.");
            }
            else
            {
                foreach (var conditionElement in conditionsElement.EnumerateArray())
                {
                    if (conditions.Count >= MaxEarlyConditionsPerPolicy)
                    {
                        errors.Add($"more than {MaxEarlyConditionsPerPolicy} conditions declared; extra conditions are rejected.");
                        break;
                    }

                    conditions.Add(ReadEarlyCondition(conditionElement));
                }
            }
        }

        var effects = new List<TimelineEarlyPolicyEffect>();
        if (entry.TryGetProperty("effects", out var effectsElement) && effectsElement.ValueKind != JsonValueKind.Null)
        {
            if (effectsElement.ValueKind != JsonValueKind.Array)
            {
                errors.Add("field 'effects' must be an array.");
            }
            else
            {
                foreach (var effectElement in effectsElement.EnumerateArray())
                {
                    if (effects.Count >= MaxEarlyEffectsPerPolicy)
                    {
                        errors.Add($"more than {MaxEarlyEffectsPerPolicy} effects declared; extra effects are rejected.");
                        break;
                    }

                    effects.Add(ReadEarlyEffect(effectElement));
                }
            }
        }

        return new TimelineEarlyPolicyDeclaration(id, phaseId, conditions.ToArray(), effects.ToArray())
        {
            ParseError = errors.Count == 0 ? null : string.Join(" ", errors),
        };
    }

    private static TimelineEarlyPolicyCondition ReadEarlyCondition(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return new TimelineEarlyPolicyCondition
            {
                Kind = TimelineEarlyPolicyInputKind.Unknown,
                Reference = "<non-object>",
                ParseError = "condition must be a JSON object.",
            };
        }

        var rawKind = EarlyString(element, "kind") ?? EarlyString(element, "type") ?? string.Empty;
        var reference = EarlyString(element, "reference") ?? EarlyString(element, "name") ?? rawKind;
        var kind = ParseEarlyInputKind(rawKind);
        var errors = new List<string>();

        long offsetMs = 0;
        long windowMs = 1;
        if (element.TryGetProperty("offsetMs", out var offsetElement))
        {
            if (offsetElement.ValueKind == JsonValueKind.Number && offsetElement.TryGetInt64(out var parsed))
                offsetMs = parsed;
            else
                errors.Add("'offsetMs' must be an integer.");
        }
        if (element.TryGetProperty("windowMs", out var windowElement))
        {
            if (windowElement.ValueKind == JsonValueKind.Number && windowElement.TryGetInt64(out var parsed))
                windowMs = parsed;
            else
                errors.Add("'windowMs' must be an integer.");
        }

        var slots = PartyPositionMask.All;
        if (element.TryGetProperty("slots", out var slotsElement) || element.TryGetProperty("partySlots", out slotsElement))
        {
            if (!TryReadEarlySlots(slotsElement, out slots, out var slotError))
                errors.Add(slotError);
        }

        uint? dataId = null;
        if (element.TryGetProperty("dataId", out var dataElement))
        {
            if (dataElement.ValueKind == JsonValueKind.Number && dataElement.TryGetUInt32(out var parsed))
                dataId = parsed;
            else
                errors.Add("'dataId' must be a non-negative 32-bit integer.");
        }

        uint? bnpcNameId = null;
        if (element.TryGetProperty("bnpcNameId", out var bnpcElement))
        {
            if (bnpcElement.ValueKind == JsonValueKind.Number && bnpcElement.TryGetUInt32(out var parsed))
                bnpcNameId = parsed;
            else
                errors.Add("'bnpcNameId' must be a non-negative 32-bit integer.");
        }

        ulong? objectId = null;
        if (element.TryGetProperty("objectId", out var objectElement))
        {
            if (objectElement.ValueKind == JsonValueKind.Number && objectElement.TryGetUInt64(out var parsed))
                objectId = parsed;
            else
                errors.Add("'objectId' must be a non-negative 64-bit integer.");
        }

        bool? targetable = true;
        if (element.TryGetProperty("targetable", out var targetableElement))
        {
            if (targetableElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                targetable = targetableElement.GetBoolean();
            else
                errors.Add("'targetable' must be a boolean.");
        }

        bool? isBoss = null;
        if (element.TryGetProperty("isBoss", out var bossElement))
        {
            if (bossElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                isBoss = bossElement.GetBoolean();
            else
                errors.Add("'isBoss' must be a boolean.");
        }

        return new TimelineEarlyPolicyCondition
        {
            Kind = kind,
            PhaseId = EarlyString(element, "phaseId"),
            OffsetMs = offsetMs,
            WindowMs = windowMs,
            Slots = slots,
            EntityDataId = dataId,
            BattleNpcNameId = bnpcNameId,
            EntityObjectId = objectId,
            Targetable = targetable,
            IsBoss = isBoss,
            Reference = reference,
            ParseError = errors.Count == 0 ? null : string.Join(" ", errors),
        };
    }

    private static TimelineEarlyPolicyEffect ReadEarlyEffect(JsonElement element)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return new TimelineEarlyPolicyEffect
            {
                Kind = TimelineEarlyPolicyEffectKind.Unknown,
                Reference = "<non-object>",
                ParseError = "effect must be a JSON object.",
            };
        }

        var rawKind = EarlyString(element, "kind") ?? EarlyString(element, "type") ?? string.Empty;
        var reference = EarlyString(element, "reference") ?? EarlyString(element, "name") ?? rawKind;
        var kind = ParseEarlyEffectKind(rawKind);
        var errors = new List<string>();

        var preference = TimelineEarlyPolicyTargetPreference.None;
        if (EarlyString(element, "preference") is { Length: > 0 } rawPreference)
        {
            if (!TryParseEarlyPreference(rawPreference, out preference))
                errors.Add($"unknown target preference '{rawPreference}'.");
        }

        var suppress = true;
        if (element.TryGetProperty("suppress", out var suppressElement) || element.TryGetProperty("suppressAutoTarget", out suppressElement))
        {
            if (suppressElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                suppress = suppressElement.GetBoolean();
            else
                errors.Add("'suppress' must be a boolean.");
        }

        float anchorX = 0f, anchorZ = 0f, tolerance = 1.5f, maxDetour = 0f;
        long ttlMs = 10_000;
        var phaseBound = true;
        var anchorAtPerceivedObject = false;
        ReadEarlyFloat(element, "x", ref anchorX, errors);
        ReadEarlyFloat(element, "z", ref anchorZ, errors);
        ReadEarlyFloat(element, "toleranceYalms", ref tolerance, errors);
        ReadEarlyFloat(element, "maxDetourYalms", ref maxDetour, errors);
        if (element.TryGetProperty("ttlMs", out var ttlElement))
        {
            if (ttlElement.ValueKind == JsonValueKind.Number && ttlElement.TryGetInt64(out var parsed))
                ttlMs = parsed;
            else
                errors.Add("'ttlMs' must be an integer.");
        }
        if (element.TryGetProperty("phaseBound", out var boundElement))
        {
            if (boundElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                phaseBound = boundElement.GetBoolean();
            else
                errors.Add("'phaseBound' must be a boolean.");
        }
        if (element.TryGetProperty("anchorAtPerceivedObject", out var anchorElement))
        {
            if (anchorElement.ValueKind is JsonValueKind.True or JsonValueKind.False)
                anchorAtPerceivedObject = anchorElement.GetBoolean();
            else
                errors.Add("'anchorAtPerceivedObject' must be a boolean.");
        }

        return new TimelineEarlyPolicyEffect
        {
            Kind = kind,
            Preference = preference,
            SuppressAutoTarget = suppress,
            AnchorX = anchorX,
            AnchorZ = anchorZ,
            AnchorAtPerceivedObject = anchorAtPerceivedObject,
            ToleranceYalms = tolerance,
            MaxDetourYalms = maxDetour,
            TtlMs = ttlMs,
            PhaseBound = phaseBound,
            Reference = reference,
            ParseError = errors.Count == 0 ? null : string.Join(" ", errors),
        };
    }

    private static void ReadEarlyFloat(JsonElement element, string name, ref float value, List<string> errors)
    {
        if (!element.TryGetProperty(name, out var number))
            return;
        if (number.ValueKind == JsonValueKind.Number && number.TryGetSingle(out var parsed))
            value = parsed;
        else
            errors.Add($"'{name}' must be a number.");
    }

    private static bool TryReadEarlySlots(JsonElement element, out PartyPositionMask mask, out string error)
    {
        mask = PartyPositionMask.All;
        error = string.Empty;
        if (element.ValueKind == JsonValueKind.String)
        {
            return TryComposeEarlySlots(element.GetString()!, out mask, out error);
        }

        if (element.ValueKind != JsonValueKind.Array)
        {
            error = "'slots' must be an array of party position codes.";
            return false;
        }

        var combined = PartyPositionMask.None;
        foreach (var slot in element.EnumerateArray())
        {
            if (slot.ValueKind != JsonValueKind.String || !PartyPositionExtensions.TryParse(slot.GetString(), out var position))
            {
                error = "'slots' contains an unknown party position code.";
                return false;
            }

            combined |= position.ToMask();
        }

        mask = combined;
        return true;
    }

    private static bool TryComposeEarlySlots(string text, out PartyPositionMask mask, out string error)
    {
        mask = PartyPositionMask.None;
        error = string.Empty;
        var pieces = text.Split(['|', ',', ' '], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (pieces.Length == 0)
        {
            error = "'slots' must not be empty.";
            return false;
        }

        foreach (var piece in pieces)
        {
            if (piece.Equals("all", StringComparison.OrdinalIgnoreCase))
                mask |= PartyPositionMask.All;
            else if (PartyPositionExtensions.TryParse(piece, out var position))
                mask |= position.ToMask();
            else
            {
                error = $"'slots' contains unknown party position code '{piece}'.";
                return false;
            }
        }

        return true;
    }

    private static string? EarlyString(JsonElement entry, string name)
        => entry.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static TimelineEarlyPolicyInputKind ParseEarlyInputKind(string text) => text switch
    {
        "phase" => TimelineEarlyPolicyInputKind.Phase,
        "phaseTime" or "phaseTimeWindow" or "timeWindow" or "window" => TimelineEarlyPolicyInputKind.PhaseTimeWindow,
        "partySlot" or "partySlots" or "slot" or "slots" => TimelineEarlyPolicyInputKind.PartySlot,
        "perceivedObject" or "perceivedObjects" or "perceivedEnemy" or "object" => TimelineEarlyPolicyInputKind.PerceivedObject,
        "selectedTarget" or "postSelectionTarget" or "targetAfterSelection" or "selected-target" => TimelineEarlyPolicyInputKind.SelectedTarget,
        "jobFact" or "jobFacts" or "job-fact" => TimelineEarlyPolicyInputKind.JobFact,
        "command" or "invokeCommand" => TimelineEarlyPolicyInputKind.Command,
        "hotkey" or "useHotkey" => TimelineEarlyPolicyInputKind.Hotkey,
        "settingWrite" or "settingsWrite" or "settingMutation" or "mutation" => TimelineEarlyPolicyInputKind.SettingWrite,
        "runtimeCallback" or "callback" or "run" or "poll" => TimelineEarlyPolicyInputKind.RuntimeCallback,
        _ => TimelineEarlyPolicyInputKind.Unknown,
    };

    private static TimelineEarlyPolicyEffectKind ParseEarlyEffectKind(string text) => text switch
    {
        "targetPreference" or "targetPriority" or "preferTarget" => TimelineEarlyPolicyEffectKind.TargetPreference,
        "suppressAutoTarget" or "suspendAutoTarget" or "holdAutoTarget" => TimelineEarlyPolicyEffectKind.SuppressAutoTarget,
        "prePosition" or "preposition" => TimelineEarlyPolicyEffectKind.PrePosition,
        "command" or "invokeCommand" => TimelineEarlyPolicyEffectKind.Command,
        "hotkey" or "useHotkey" => TimelineEarlyPolicyEffectKind.Hotkey,
        "settingWrite" or "settingsWrite" or "settingMutation" or "mutation" => TimelineEarlyPolicyEffectKind.SettingWrite,
        "runtimeCallback" or "callback" or "run" or "poll" => TimelineEarlyPolicyEffectKind.RuntimeCallback,
        _ => TimelineEarlyPolicyEffectKind.Unknown,
    };

    private static bool TryParseEarlyPreference(string text, out TimelineEarlyPolicyTargetPreference preference)
    {
        switch (text)
        {
            case "nearest": preference = TimelineEarlyPolicyTargetPreference.Nearest; return true;
            case "highestMaxHp": preference = TimelineEarlyPolicyTargetPreference.HighestMaxHp; return true;
            case "lowestMaxHp": preference = TimelineEarlyPolicyTargetPreference.LowestMaxHp; return true;
            case "highestCurrentHp": preference = TimelineEarlyPolicyTargetPreference.HighestCurrentHp; return true;
            case "lowestCurrentHp": preference = TimelineEarlyPolicyTargetPreference.LowestCurrentHp; return true;
            case "none" or "default": preference = TimelineEarlyPolicyTargetPreference.None; return true;
            default: preference = TimelineEarlyPolicyTargetPreference.None; return false;
        }
    }
}
