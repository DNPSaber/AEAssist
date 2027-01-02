using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.ContentPacks;
using AEAssist4.DutyDataGen.Bmr;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>从现有内容包证据（副本时间轴与脚本）派生阶段注解与实时读条分类预报。</summary>
internal static class ForecastDerivationCommand
{
    private sealed record Output(string Path, string Json, int Actions, int Windows, bool HasAxis, bool Changed);

    internal static int Run(Dictionary<string, string> options)
    {
        if (!options.TryGetValue("pack", out var path))
            throw new ArgumentException("derive-forecasts requires --pack <dir>.");

        var check = options.ContainsKey("check");
        var root = Path.GetFullPath(path);
        var duties = Resolve(root, "duties");
        if (!Directory.Exists(duties))
            throw new ArgumentException($"Missing duties directory in '{root}'.");

        var groups = Directory.EnumerateDirectories(duties)
            .Where(d => !Path.GetFileName(d).StartsWith('.'))
            .Order(StringComparer.Ordinal).ToArray();
        var outputs = groups.AsParallel().AsOrdered().WithDegreeOfParallelism(Math.Clamp(Environment.ProcessorCount, 1, 8))
            .Select(d => Derive(root, Path.GetFileName(d)))
            .OfType<Output>()
            .ToArray();
        if (outputs.Length == 0)
            throw new ArgumentException("No encounter scripts found.");

        var changed = outputs.Where(o => o.Changed).ToArray();
        foreach (var output in changed)
        {
            if (check)
                Console.Error.WriteLine($"[forecast] Stale or missing: {Path.GetRelativePath(root, output.Path)}");
            else
                Program.WriteTextAtomic(output.Path, output.Json);
        }

        Console.WriteLine($"[forecast] duties={outputs.Length} axes={outputs.Count(o => o.HasAxis)} " +
            $"windows={outputs.Sum(o => o.Windows)} actions={outputs.Sum(o => o.Actions)} " +
            $"observationOnly={outputs.Count(o => o.Actions == 0 && o.Windows == 0)} changed={changed.Length}");
        return check && changed.Length != 0 ? 1 : 0;
    }

    private static Output? Derive(string root, string duty)
    {
        var scriptDirectory = Resolve(root, $"duties/{duty}/scripts");
        var output = Resolve(root, $"duties/{duty}/timeline/forecast.json");
        var files = Directory.Exists(scriptDirectory)
            ? ContentPackIndexBuilder.CollectScriptFiles(root, scriptDirectory)
            : [];
        if (files.Count == 0)
        {
            if (File.Exists(output))
            {
                using var orphan = JsonDocument.Parse(File.ReadAllText(output));
                if (orphan.RootElement.TryGetProperty("liveCasts", out _))
                    throw new InvalidDataException($"Forecast has no encounter scripts: {output}");
            }
            return null;
        }

        var sources = files.Select(f => (f.Path, File.ReadAllText(Resolve(root, f.Path))));
        var stages = Ae4FactExtractor.ExtractFromSources(sources, duty);
        var cast = new SortedSet<uint>();
        var area = new SortedSet<uint>();
        var damage = new SortedSet<uint>();
        var knockback = new SortedSet<uint>();
        foreach (var stage in stages)
        {
            cast.UnionWith(stage.RegisteredActionIds);
            cast.UnionWith(stage.GazeFacts.Select(f => f.ActionId));
            area.UnionWith(stage.AoeFacts.Select(f => f.ActionId));
            area.UnionWith(stage.SpreadStackFacts.Select(f => f.ActionId));
            area.UnionWith(stage.TowerFacts.Select(f => f.ActionId));
            area.UnionWith(stage.VoidzoneFacts.Select(f => f.ActionId));
            knockback.UnionWith(stage.KnockbackFacts.Select(f => f.ActionId));
            foreach (var hint in stage.CombatHintFacts)
            {
                var isDamage = hint.Kind is "Raidwide" or "TankBuster" or "Mitigation" or "HealCheck";
                (isDamage ? damage : cast).Add(hint.ActionId);
            }
        }

        var axisPath = Resolve(root, $"duties/{duty}/timeline/encounter.json");
        var encounterId = ContentPackForecastBinding.ScriptId(duty);
        string? revision = null;
        TimelineSchedule? schedule = null;
        var windows = new List<object>();
        if (File.Exists(axisPath))
        {
            using var axis = JsonDocument.Parse(File.ReadAllText(axisPath));
            encounterId = axis.RootElement.GetProperty("id").GetString()
                ?? throw new InvalidDataException($"Missing encounter ID: {axisPath}");
            schedule = TimelineScheduleReader.Read(axis.RootElement.GetProperty("schedule"), axisPath);
            revision = TimelineScheduleHash.Of(schedule);
            foreach (var phase in schedule.PhaseGraph?.Phases ?? [])
            {
                foreach (var ev in phase.Events)
                {
                    var isMove = ev.Kind == TimelineEncounterEventKind.Knockback;
                    var ids = isMove ? knockback : ev.Kind == TimelineEncounterEventKind.Mechanic ? cast : damage;
                    ids.Add(ev.ActionId);
                    ids.UnionWith(ev.ActionIds);
                    if (ev.Skippable || ev.Kind == TimelineEncounterEventKind.Mechanic)
                        continue;

                    var id = "timeline.event:" + ev.Id;
                    var phaseId = phase.Id;
                    var startMs = ev.ImpactAtMs;
                    var slots = new[] { "*" };
                    if (isMove)
                        windows.Add(new { id, phaseId, kind = "move", slots, startMs, endMs = checked(startMs + 1000),
                            deadlineMs = startMs, distanceYalms = 0, continuous = false });
                    else
                        windows.Add(new { id, phaseId, kind = "damage", slots, startMs, endMs = checked(startMs + 500) });
                }
            }
        }

        foreach (var set in new[] { cast, area, damage, knockback })
            set.Remove(0);
        damage.ExceptWith(knockback);
        area.ExceptWith(knockback);
        area.ExceptWith(damage);
        cast.ExceptWith(knockback);
        cast.ExceptWith(damage);
        cast.ExceptWith(area);

        var contentHash = ForecastCastProfile.ComputeContentHash(cast, area, damage, knockback);
        revision ??= ContentPackForecastBinding.ScriptRevision(contentHash);
        var json = Render(duty, encounterId, revision, contentHash, cast, area, damage, knockback, windows);
        if (!EncounterForecastDocument.TryParse(json, out var annotation, out var issues, output)
            || annotation is null)
            throw new InvalidDataException($"{duty}: {string.Join(", ", issues.Select(i => i.Message))}");
        var errors = EncounterForecastDocument.Bind(annotation, duty, encounterId, revision, schedule, null, out _);
        if (errors.Any(e => e.IsError))
            throw new InvalidDataException($"{duty}: {string.Join(", ", errors.Select(e => e.Message))}");

        var previous = File.Exists(output) ? File.ReadAllText(output) : null;
        if (previous is not null)
        {
            using var existing = JsonDocument.Parse(previous);
            if (!existing.RootElement.TryGetProperty("liveCasts", out _))
                throw new InvalidDataException($"Refusing to overwrite an authored forecast: {output}");
        }

        return new Output(output, json, annotation.LiveCasts!.Count, windows.Count, schedule is not null, previous != json);
    }

    private static string Render(string duty, string encounterId, string revision, string contentHash,
        SortedSet<uint> cast, SortedSet<uint> area, SortedSet<uint> damage, SortedSet<uint> knockback, List<object> windows)
    {
        var json = new StringBuilder();
        json.Append("{\n  \"schemaVersion\": 1,\n  \"dutyKey\": ").Append(JsonSerializer.Serialize(duty));
        json.Append(",\n  \"encounterId\": ").Append(JsonSerializer.Serialize(encounterId));
        json.Append(",\n  \"encounterHash\": ").Append(JsonSerializer.Serialize(revision));
        json.Append(",\n  \"liveCasts\": ").Append(JsonSerializer.Serialize(new { contentHash, cast, area, damage, knockback }));
        json.Append(",\n  \"coverage\": [],\n  \"windows\": [");
        for (var i = 0; i < windows.Count; i++)
            json.Append(i == 0 ? "\n    " : ",\n    ").Append(JsonSerializer.Serialize(windows[i]));
        if (windows.Count > 0)
            json.Append("\n  ");
        return json.Append("]\n}\n").ToString();
    }

    private static string Resolve(string root, string path) =>
        ContentPackPathPolicy.TryResolveWithinRoot(root, path, out var result, out _, out var error)
            ? result : throw new InvalidDataException($"{path}: {error}");
}
