using AEAssist4.CombatReplay;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Studio;

/// <summary>Editable timeline positions are pull-relative until the encounter is composed.</summary>
internal sealed record StudioTimelineDraft(
    uint TerritoryId, long DurationMs, StudioDraftPhase[] Phases, StudioDraftEvent[] Events);

internal sealed record StudioDraftPhase(long AtMs, string Evidence);

internal sealed record StudioDraftEvent(
    long AtMs, uint ActionId, string Name, long CastMs, long ImpactOffsetMs,
    string Kind, string Severity, string Evidence, int Targets = 0, long PeakDamage = 0);

/// <summary>Links enemy casts to recorded hits and conservative HP deltas.</summary>
internal static partial class StudioTimelineAnalyzer
{
    private readonly record struct Hit(ReplayTimelineEvent Event, long Target, long Amount, long MaxHp, string Evidence);

    public static StudioTimelineDraft Analyze(ReplayFightTimeline tape)
    {
        if (tape.DurationMs <= 0)
            throw new InvalidDataException("A timeline needs at least one positive timestamp.");

        var phases = EncounterTapeBuilder.ResolvePhaseMarkers(tape)
            .Where(p => p.AtMs < tape.DurationMs)
            .Select(p => new StudioDraftPhase(p.AtMs, p.AtMs == 0 ? "pull" :
                tape.RecordedPhaseStartMs.Count > 0 ? "recorded" : "targetable"))
            .ToArray();
        var players = tape.Actors.Where(a => a.Kind == ReplayEntityKind.Player).ToDictionary(a => a.ActorId);
        var actions = tape.HostileEvents().Where(e => e.AtMs >= 0 && e.AtMs < tape.DurationMs
                && e.ActionId is > 0 and < 1_000_000
                && e.Kind is ReplayTimelineEventKind.CastStarted or ReplayTimelineEventKind.CastCancelled
                    or ReplayTimelineEventKind.ActionEffect or ReplayTimelineEventKind.Damage)
            .OrderBy(e => e.AtMs).ThenBy(e => e.Sequence).ToArray();

        var peaks = tape.SourceKind == ReplayInputSourceKind.CombatLogV1
            ? players.ToDictionary(p => p.Key, p => p.Value.Waypoints.Select(w => w.CurrentHp ?? 0).DefaultIfEmpty().Max())
            : null;
        var hits = new List<Hit>();
        var casts = new Dictionary<(long Source, uint Action), List<ReplayTimelineEvent>>();
        foreach (var e in actions)
        {
            var key = (e.SourceActorId, e.ActionId);
            if (e.Kind == ReplayTimelineEventKind.CastStarted)
            {
                if (!casts.TryGetValue(key, out var observed))
                    casts[key] = observed = [];
                observed.Add(e);
            }
            else if (e.Kind == ReplayTimelineEventKind.CastCancelled)
            {
                if (casts.TryGetValue(key, out var observed) && observed.Count > 0)
                    observed.RemoveAt(observed.Count - 1);
            }
            else if (e.TargetActorId is long target && players.TryGetValue(target, out var player) && e.Amount > 0)
            {
                hits.Add(DirectHit(e, player, peaks));
            }
        }

        if (peaks != null)
            AddHealthDeltas(actions, players, phases, casts, hits, peaks);

        var events = new List<StudioDraftEvent>();
        var matchedCasts = new HashSet<int>();
        foreach (var byAction in hits.GroupBy(h => (h.Event.SourceActorId, h.Event.ActionId)))
        {
            var group = byAction.OrderBy(h => h.Event.AtMs).ToArray();
            casts.TryGetValue(byAction.Key, out var observed);
            for (var i = 0; i < group.Length;)
            {
                var start = i;
                var impact = group[i].Event;
                while (i < group.Length && group[i].Event.AtMs - impact.AtMs <= 400)
                    i++;

                var batch = group[start..i];
                var targets = batch.Select(h => h.Target).Distinct().ToArray();
                var peak = batch.Max(h => h.Amount);
                var ratio = batch.Max(h => h.MaxHp > 0 ? h.Amount / (double)h.MaxHp : 0d);
                var raidwide = targets.Length >= Math.Max(2, (players.Count + 1) / 2);
                var tank = targets.All(t => players[t].Role == JobRole.Tank);
                var cast = observed?.LastOrDefault(c => c.AtMs <= impact.AtMs
                    && impact.AtMs - c.AtMs <= Math.Clamp(c.CastDurationMs ?? 0, 0, 180_000) + 2_500
                    && !matchedCasts.Contains(c.Sequence));
                if (cast == null && ratio < 0.2 && !raidwide)
                    continue;

                if (cast != null)
                    matchedCasts.Add(cast.Sequence);
                var at = cast?.AtMs ?? impact.AtMs;
                var kind = raidwide ? "Raidwide" : tank && ratio >= 0.2 ? "TankBuster" : "Mechanic";
                var severity = ratio >= 0.9 ? "Lethal" : ratio >= 0.35 ? "High" : ratio >= 0.2 ? "Medium" : "Low";
                events.Add(new StudioDraftEvent(at, impact.ActionId, Name(cast ?? impact),
                    Math.Clamp(cast?.CastDurationMs ?? 0, 0, tape.DurationMs - at), impact.AtMs - at,
                    kind, severity, batch.Select(h => h.Evidence).MaxBy(e => e.EndsWith("-peak", StringComparison.Ordinal)
                        ? 2 : e == "damage" ? 0 : 1)!, targets.Length, peak));
            }
        }

        foreach (var cast in casts.Values.SelectMany(c => c))
        {
            if (matchedCasts.Contains(cast.Sequence))
                continue;
            var duration = Math.Clamp(cast.CastDurationMs ?? 0, 0, tape.DurationMs - cast.AtMs);
            events.Add(new StudioDraftEvent(cast.AtMs, cast.ActionId, Name(cast),
                duration, duration, "Mechanic", "Low", "cast"));
        }

        return new(tape.TerritoryId, tape.DurationMs, phases, events.OrderBy(e => e.AtMs).ToArray());
    }

    private static string Name(ReplayTimelineEvent e)
    {
        var label = e.Label?.Trim();
        return string.IsNullOrEmpty(label) ? $"#{e.ActionId}" : label[..Math.Min(80, label.Length)];
    }
}
