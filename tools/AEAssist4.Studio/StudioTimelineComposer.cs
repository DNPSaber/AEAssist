using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Studio;

/// <summary>Builds an encounter from typed edits. All identifiers and triggers are generated here.</summary>
internal static class StudioTimelineComposer
{
    internal sealed record Encounter(string Json, Dictionary<string, Phase> Phases, Dictionary<string, Impact> Impacts);
    internal sealed record Phase(long StartMs, long EndMs);
    internal sealed record Impact(string PhaseId, long AtMs);
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public static Encounter Compose(StudioTimelineDraft draft)
    {
        if (draft.DurationMs is < 1 or > 7_200_000 || draft.TerritoryId == 0)
            throw new InvalidDataException("Provide a territory ID and a duration between 1 ms and two hours.");
        if (draft.Phases is not { Length: > 0 and <= 100 } || draft.Phases.Any(p => p == null)
            || draft.Phases[0].AtMs != 0)
            throw new InvalidDataException("The first phase must start at pull. A draft can have up to 100 phases.");
        if (draft.Events is not { Length: <= 4096 })
            throw new InvalidDataException("A draft can have up to 4096 mechanics.");

        foreach (var e in draft.Events)
        {
            if (e == null || e.AtMs < 0 || e.AtMs >= draft.DurationMs || e.ActionId is 0 or >= 1_000_000
                || e.CastMs < 0 || e.ImpactOffsetMs < 0 || e.CastMs > draft.DurationMs - e.AtMs
                || e.ImpactOffsetMs > draft.DurationMs - e.AtMs || string.IsNullOrWhiteSpace(e.Name)
                || e.Name.Length > 96 || e.Name.Any(char.IsControl))
                throw new InvalidDataException("Invalid event name, action, time or duration.");
            if (e.Kind is not ("Raidwide" or "TankBuster" or "MultiHit" or "Mechanic")
                || e.Severity is not ("Low" or "Medium" or "High" or "Lethal"))
                throw new InvalidDataException("Invalid mechanic type or severity.");
        }

        var phases = new List<object>();
        var phaseTimes = new Dictionary<string, Phase>(StringComparer.Ordinal);
        var impacts = new Dictionary<string, Impact>(StringComparer.Ordinal);
        var sorted = draft.Events.OrderBy(e => e.AtMs).ToArray();
        var cursor = 0;
        for (var i = 0; i < draft.Phases.Length; i++)
        {
            var phaseId = $"p{i + 1}";
            var at = draft.Phases[i].AtMs;
            var hasNext = i + 1 < draft.Phases.Length;
            var end = hasNext ? draft.Phases[i + 1].AtMs : draft.DurationMs;
            if (end <= at || end > draft.DurationMs)
                throw new InvalidDataException("Phase starts must be ordered and within the fight.");
            var duration = end - at;
            phaseTimes.Add(phaseId, new Phase(at, end));

            var events = new List<object>();
            var casts = new List<(uint Action, long Offset)>();
            var counts = new Dictionary<uint, int>();
            while (cursor < sorted.Length && sorted[cursor].AtMs < end)
            {
                var e = sorted[cursor++];
                var offset = e.AtMs - at;
                var count = counts[e.ActionId] = counts.GetValueOrDefault(e.ActionId) + 1;
                var eventId = $"{phaseId}_{e.ActionId}_{count}";
                impacts.Add(eventId, new Impact(phaseId, e.AtMs + e.ImpactOffsetMs));
                events.Add(new
                {
                    id = eventId, offsetMs = offset, e.ActionId, e.Name, e.CastMs,
                    e.ImpactOffsetMs, e.Kind, damageType = "Unknown", e.Severity,
                });
                if (e.CastMs > 0)
                    casts.Add((e.ActionId, offset));
            }

            var syncPoints = BuildSyncPoints(casts);
            var transitions = new List<object>(1);
            if (hasNext)
            {
                transitions.Add(new
                {
                    targetPhaseId = $"p{i + 2}", priority = 0,
                    trigger = new { kind = "time", atMs = duration },
                });
            }
            phases.Add(new { id = phaseId, name = $"P{i + 1}", expectedDurationMs = duration, events, transitions, syncPoints });
        }

        var result = new
        {
            schemaVersion = 4, kind = "encounter", id = $"draft_{draft.TerritoryId}",
            title = $"Draft {draft.TerritoryId}", draft.TerritoryId,
            schedule = new
            {
                lengthMs = draft.DurationMs, segments = Array.Empty<object>(), targets = Array.Empty<object>(),
                phaseGraph = new { initialPhaseId = "p1", phases },
            },
        };
        var json = JsonSerializer.Serialize(result, Options);
        using var doc = JsonDocument.Parse(json);
        _ = TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), "Studio draft");
        return new(json, phaseTimes, impacts);
    }

    private static object[] BuildSyncPoints(List<(uint Action, long Offset)> casts)
    {
        var points = new List<(long At, object Point)>();
        foreach (var group in casts.GroupBy(c => c.Action))
        {
            // The trigger only identifies the action. Simultaneous casters share a calibration point.
            var times = group.Select(c => c.Offset).Distinct().Order().ToArray();
            for (var i = 0; i < times.Length; i++)
            {
                var offset = times[i];
                // Windows include both endpoints, so only the earlier cast owns the midpoint.
                var before = i == 0 ? 2500L : Math.Min(2500L, (offset - times[i - 1] - 1) / 2);
                var after = i == times.Length - 1 ? 2500L : Math.Min(2500L, (times[i + 1] - offset) / 2);
                points.Add((offset, new
                {
                    expectedOffsetMs = offset, windowBeforeMs = before, windowAfterMs = after,
                    trigger = new { kind = "ability-cast", actionId = group.Key },
                }));
            }
        }
        return points.OrderBy(p => p.At).Select(p => p.Point).ToArray();
    }
}
