using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyDataGen.Lumina;

// Offline regression evidence uses only the XZ ranges consumed by AuditArenaAgainstDump.
internal static class MapEffectCoverage
{
    internal sealed record Effect(ushort Index, float[]? Point, float[]? Bounds);
    internal sealed record Territory(uint Id, List<Effect> Effects);
    internal sealed record Gap(uint Territory, string Duty, string Module, int Stage, ushort[] Indices,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Unverified = false);
    internal sealed record Fixture(int SchemaVersion, List<Territory> Territories, List<Gap> KnownGaps);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    internal static Fixture Capture(IEnumerable<MapEffectTerritoryDumpDto> dumps, IEnumerable<MapEffectAuditFindingDto> findings)
    {
        var territories = new List<Territory>();
        foreach (var dump in dumps.OrderBy(d => d.TerritoryId))
        {
            var effects = new List<Effect>();
            foreach (var entry in dump.Entries.OrderBy(e => e.Index))
            {
                if (!entry.AffectsCollision || entry.IsGateOrSealLike)
                    continue;
                var p = entry.WorldPosition;
                var min = entry.WorldMin;
                var max = entry.WorldMax;
                effects.Add(new(entry.Index, p is { Length: 3 } ? [p[0], p[2]] : null,
                    min is { Length: 3 } && max is { Length: 3 } ? [min[0], min[2], max[0], max[2]] : null));
            }
            territories.Add(new(dump.TerritoryId, effects));
        }

        var gaps = findings.Select(Missing).Where(g => g.Indices.Length > 0)
            .OrderBy(g => g.Territory).ThenBy(g => g.Duty, StringComparer.Ordinal)
            .ThenBy(g => g.Module, StringComparer.Ordinal).ThenBy(g => g.Stage).ToList();
        return new(1, territories, gaps);
    }

    private static Gap Missing(MapEffectAuditFindingDto f) =>
        new(f.TerritoryId, f.DutyKey, f.ModuleName, f.StageIndex,
            (f.UncoveredCollisionIndices ?? (f.Severity is "HighRisk" or "UnverifiedCoverage" ? f.InArenaIndices : [])).Distinct().Order().ToArray(),
            f.Severity == "UnverifiedCoverage");

    internal static void Write(string path, Fixture fixture)
    {
        static string Rows<T>(List<T> rows) => string.Join(",\n", rows.Select(r => "    " + JsonSerializer.Serialize(r, Json)));
        var json = "{\n  \"schemaVersion\": 1,\n  \"territories\": [\n" + Rows(fixture.Territories)
            + "\n  ],\n  \"knownGaps\": [\n" + Rows(fixture.KnownGaps) + "\n  ]\n}\n";
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, json, new UTF8Encoding(false));
    }

    private static MapEffectTerritoryDumpDto Restore(Territory territory)
    {
        var entries = new List<MapEffectIndexDto>();
        if (territory.Effects is null)
            throw new InvalidDataException($"Missing effects for territory {territory.Id}.");
        var seen = new HashSet<ushort>();
        foreach (var effect in territory.Effects)
        {
            if (effect is null || !seen.Add(effect.Index))
                throw new InvalidDataException($"Missing or duplicate MapEffect for territory {territory.Id}.");
            var p = effect.Point;
            var b = effect.Bounds;
            if (p is not null and not { Length: 2 } || b is not null and not { Length: 4 })
                throw new InvalidDataException($"Invalid XZ range for territory {territory.Id}.");
            entries.Add(new MapEffectIndexDto(effect.Index, 0, null, null, null,
                p is null ? null : [p[0], 0, p[1]], null,
                b is null ? null : [b[0], 0, b[1]], b is null ? null : [b[2], 0, b[3]],
                true, false, true, false, [], [], []));
        }

        return new MapEffectTerritoryDumpDto(territory.Id, 0, 0, 0, "", "",
            entries.Count, entries.Count, entries.Count, entries.Count, entries, []);
    }

    internal static List<Gap> Regressions(IReadOnlyList<ArenaCatalogItem> arenas, Fixture fixture, out List<Gap> current)
    {
        if (fixture is not { SchemaVersion: 1, Territories.Count: > 0, KnownGaps: not null } || arenas is not { Count: > 0 })
            throw new InvalidDataException("Expected a nonempty arena catalog and version 1 collision evidence.");

        var territories = new Dictionary<uint, MapEffectTerritoryDumpDto>();
        foreach (var territory in fixture.Territories)
            if (territory is null || !territories.TryAdd(territory.Id, Restore(territory)))
                throw new InvalidDataException("Missing or duplicate territory in collision evidence.");

        var known = new Dictionary<(uint, string, string, int), Gap>();
        foreach (var gap in fixture.KnownGaps)
            if (gap is not { Indices.Length: > 0 } || string.IsNullOrWhiteSpace(gap.Duty) || string.IsNullOrWhiteSpace(gap.Module)
                || !known.TryAdd((gap.Territory, gap.Duty, gap.Module, gap.Stage), gap))
                throw new InvalidDataException("Incomplete or duplicate MapEffect coverage gap.");
        var regressions = new List<Gap>();
        current = [];
        foreach (var arena in arenas)
        {
            if (arena is null)
                throw new InvalidDataException("Missing arena entry.");
            if (!territories.TryGetValue(arena.TerritoryId, out var dump))
                throw new InvalidDataException($"Missing MapEffect evidence for {arena.DutyKey} (T={arena.TerritoryId}).");

            var gap = Missing(MapEffectExtractor.AuditArenaAgainstDump(arena, dump));
            if (gap.Indices.Length == 0)
                continue;
            current.Add(gap);
            known.TryGetValue((gap.Territory, gap.Duty, gap.Module, gap.Stage), out var previous);
            // Losing a dynamic handler is a regression even when its exact indices were unknown.
            if (previous is { Unverified: true } && !arena.UsesMapEffect)
                previous = null;
            var added = gap.Indices.Except(previous?.Indices ?? []).ToArray();
            if (added.Length != 0)
                regressions.Add(gap with { Indices = added });
        }
        return regressions;
    }

    internal static int Check(Dictionary<string, string> options)
    {
        var catalog = JsonSerializer.Deserialize<ArenaCatalogFile>(File.ReadAllText(Program.RequireOption(options, "catalog")), Json);
        var fixture = JsonSerializer.Deserialize<Fixture>(File.ReadAllText(Program.RequireOption(options, "fixture")), Json);
        if (catalog?.Entries is null || fixture is null || catalog.EntryCount != catalog.Entries.Count)
            throw new InvalidDataException("Invalid arena catalog or collision evidence.");

        var regressions = Regressions(catalog.Entries, fixture, out var gaps);
        if (options.TryGetValue("out", out var path))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(new { catalog.EntryCount, gaps, regressions }, Json) + "\n");
        }
        foreach (var gap in regressions)
            Console.Error.WriteLine($"[check-mapeffects] {gap.Duty}/{gap.Module} stage {gap.Stage}: new uncovered collision indices {string.Join(",", gap.Indices)}");
        Console.WriteLine($"[check-mapeffects] arenas={catalog.EntryCount} affected={gaps.Count} regressions={regressions.Count}");
        return regressions.Count == 0 ? 0 : 1;
    }
}
