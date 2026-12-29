using System.Text;
using System.Text.Json;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen.Bmr;

/// <summary>
/// CLI subcommand <c>import-bmr</c>: parses BossModReborn C# modules using Roslyn,
/// joins <c>GroupType == CFC</c> (or Foray buckets for <see cref="DutyContentType.Special"/>)
/// against <c>data/packs/_official/global/duties/metadata.json</c>,
/// emits clean <c>IEncounterScript</c> files under <c>duties/&lt;dutyKey&gt;/scripts/</c>, updates <c>global/duties/manifest.json</c>, and writes a wave-grouped report.
/// </summary>
internal static class BmrTranspilerCommand
{
    private static readonly HashSet<string> DefaultPreservedKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "ucob", "uwu", "tea", "dsw2", "top", "fru", "dmad"
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  import-bmr --bmr-dir <path-to-BossmodReborn> --data <data/packs/_official> [--format ecs-cs|legacy] [--report <report.md>] [--preserve <k1,k2>] [--only <k1,k2>] [--preserve-hand-authored[=true|false]] [--force-overwrite] [--update-manifest]");
    }

    internal static bool IsHandAuthoredScriptFile(string filePath)
    {
        if (!File.Exists(filePath))
            return false;
        var text = File.ReadAllText(filePath);
        return IsHandAuthoredScriptContent(text);
    }

    internal static bool IsHandAuthoredScriptContent(string text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        return text.Contains(": EncounterComponent", StringComparison.Ordinal)
               || text.Contains("PlatformIslandSpec", StringComparison.Ordinal)
               || text.Contains("AffordanceSpec", StringComparison.Ordinal)
               || text.Contains("SetArenaModifier", StringComparison.Ordinal);
    }

    internal static int Run(string[] args)
    {
        var opts = Program.ParseStrictOptions(
            args,
            ["bmr-dir", "data", "format", "report", "preserve", "only"],
            ["update-manifest", "preserve-hand-authored", "no-preserve-hand-authored", "force-overwrite"]);
        var bmrDir = opts.GetValueOrDefault("bmr-dir");
        var dataDir = opts.GetValueOrDefault("data");
        var format = (opts.GetValueOrDefault("format") ?? "ecs-cs").ToLowerInvariant();
        var reportPath = opts.GetValueOrDefault("report");
        var updateManifest = opts.ContainsKey("update-manifest");
        var forceOverwrite = opts.ContainsKey("force-overwrite");
        var preserveHandAuthored = !opts.ContainsKey("no-preserve-hand-authored");

        if (format is not ("ecs-cs" or "legacy"))
            throw new ArgumentException($"--format expects 'ecs-cs' or 'legacy', got '{format}'.");

        if (string.IsNullOrWhiteSpace(bmrDir) || string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[import-bmr] Missing required options --bmr-dir and --data.");
            PrintUsage();
            return 1;
        }

        var modulesRoot = Directory.Exists(Path.Combine(bmrDir, "BossMod", "Modules"))
            ? Path.Combine(bmrDir, "BossMod", "Modules")
            : bmrDir;

        var fullDataDir = DutyDataValidator.ResolvePackRoot(dataDir);
        var dutiesPath = Path.Combine(fullDataDir, "global", "duties", "metadata.json");
        var manifestPath = Path.Combine(fullDataDir, "global", "duties", "manifest.json");
        var dutiesRoot = Path.Combine(fullDataDir, "duties");

        var preserved = new HashSet<string>(DefaultPreservedKeys, StringComparer.OrdinalIgnoreCase);
        if (opts.TryGetValue("preserve", out var preserveRaw))
        {
            foreach (var part in preserveRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                preserved.Add(part);
        }

        HashSet<string>? onlyKeys = null;
        if (opts.TryGetValue("only", out var onlyRaw))
        {
            onlyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in onlyRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                onlyKeys.Add(part);
            if (onlyKeys.Count == 0)
            {
                Console.Error.WriteLine("[import-bmr] --only was provided without any valid duty keys.");
                return 1;
            }
        }

        var dutiesDoc = JsonSerializer.Deserialize(File.ReadAllText(dutiesPath), MechanicsJsonContext.Default.DutiesMetadataDocument)
                        ?? throw new InvalidDataException($"Failed to parse {dutiesPath}");
        var manifestDoc = JsonSerializer.Deserialize(File.ReadAllText(manifestPath), MechanicsJsonContext.Default.DutyManifest)
                          ?? throw new InvalidDataException($"Failed to parse {manifestPath}");
        var manifestByKey = manifestDoc.Entries.ToDictionary(e => e.DutyKey, StringComparer.OrdinalIgnoreCase);

        var flowDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(dutiesRoot))
        {
            foreach (var d in Directory.GetDirectories(dutiesRoot, "*", SearchOption.TopDirectoryOnly))
            {
                if (File.Exists(Path.Combine(d, "flow.json")))
                    flowDutyKeys.Add(Path.GetFileName(d));
            }
        }

        Console.WriteLine($"[import-bmr] Parsing BMR CFC and Foray modules from {modulesRoot} ...");
        var parser = new BmrAstParser();
        var (cfcModules, forayModules) = parser.ParseCfcAndForayModules(modulesRoot);
        var byCfc = GroupByGroupId(cfcModules);
        var byForay = GroupByGroupId(forayModules);

        Console.WriteLine($"[import-bmr] Parsed {cfcModules.Count} CFC boss modules across {byCfc.Count} unique CFC IDs; {forayModules.Count} Foray modules across {byForay.Count} unique CFC IDs.");

        var outcomes = new List<BmrDutyOutcome>();
        var generatedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var generatedCount = 0;
        var preservedCount = 0;
        var unmatchedCount = 0;

        foreach (var duty in dutiesDoc.Duties)
        {
            if (onlyKeys is not null && !onlyKeys.Contains(duty.DutyKey))
            {
                if (manifestByKey.TryGetValue(duty.DutyKey, out var existingEntry) && existingEntry.HasCustomScript)
                    generatedKeys.Add(duty.DutyKey);
                continue;
            }

            var hasFlow = flowDutyKeys.Contains(duty.DutyKey);
            var isDawn = !duty.IsHighEnd && duty.ContentType is DutyContentType.Dungeon or DutyContentType.Trial && duty.PartySize is 4 or 8
                         && (hasFlow || !IsLegacyNonDawn(duty.DutyKey));
            var lookup = duty.ContentType == DutyContentType.Special && byForay.ContainsKey(duty.ContentFinderConditionId)
                ? byForay
                : byCfc;

            if (preserved.Contains(duty.DutyKey))
            {
                var dir = Path.Combine(dutiesRoot, duty.DutyKey, "scripts");
                var existingFiles = Directory.Exists(dir) ? Directory.GetFiles(dir, "*.cs", SearchOption.AllDirectories) : [];
                if (existingFiles.Length > 0)
                    generatedKeys.Add(duty.DutyKey);

                preservedCount++;
                outcomes.Add(new BmrDutyOutcome
                {
                    DutyKey = duty.DutyKey,
                    TerritoryId = duty.TerritoryId,
                    ContentFinderConditionId = duty.ContentFinderConditionId,
                    ContentType = duty.ContentType.ToString(),
                    IsHighEnd = duty.IsHighEnd,
                    HasFlow = hasFlow,
                    IsDawnContent = isDawn,
                    Preserved = true,
                    BossCount = lookup.TryGetValue(duty.ContentFinderConditionId, out var pm) ? pm.Count : 0,
                    ScriptPath = $"duties/{duty.DutyKey}/scripts/"
                });
                continue;
            }

            if (!lookup.TryGetValue(duty.ContentFinderConditionId, out var bosses) || bosses.Count == 0)
            {
                unmatchedCount++;
                continue;
            }

            // Skip overwriting hand-authored scripts unless --force-overwrite is explicitly passed.
            if (preserveHandAuthored && !forceOverwrite)
            {
                var existingDir = Path.Combine(dutiesRoot, duty.DutyKey, "scripts");
                var existingCs = Directory.Exists(existingDir) ? Directory.GetFiles(existingDir, "*.cs", SearchOption.AllDirectories) : [];
                if (existingCs.Any(IsHandAuthoredScriptFile))
                {
                    generatedKeys.Add(duty.DutyKey);
                    preservedCount++;
                    outcomes.Add(new BmrDutyOutcome
                    {
                        DutyKey = duty.DutyKey,
                        TerritoryId = duty.TerritoryId,
                        ContentFinderConditionId = duty.ContentFinderConditionId,
                        ContentType = duty.ContentType.ToString(),
                        IsHighEnd = duty.IsHighEnd,
                        HasFlow = hasFlow,
                        IsDawnContent = isDawn,
                        Preserved = true,
                        BossCount = bosses.Count,
                        ScriptPath = $"duties/{duty.DutyKey}/scripts/"
                    });
                    continue;
                }
            }

            var (fileName, code, emCount, todos) = format == "legacy"
                ? BmrScriptEmitter.EmitDutyScript(duty.DutyKey, duty.TerritoryId, duty.ContentFinderConditionId, bosses)
                : BmrEcsScriptEmitter.EmitDutyScript(duty.DutyKey, duty.TerritoryId, duty.ContentFinderConditionId, bosses);

            var outDir = Path.Combine(dutiesRoot, duty.DutyKey, "scripts");
            Directory.CreateDirectory(outDir);
            var outFile = Path.Combine(outDir, fileName);
            Program.WriteTextAtomic(outFile, code);
            generatedKeys.Add(duty.DutyKey);
            generatedCount++;

            var outcome = new BmrDutyOutcome
            {
                DutyKey = duty.DutyKey,
                TerritoryId = duty.TerritoryId,
                ContentFinderConditionId = duty.ContentFinderConditionId,
                ContentType = duty.ContentType.ToString(),
                IsHighEnd = duty.IsHighEnd,
                HasFlow = hasFlow,
                IsDawnContent = isDawn,
                Preserved = false,
                BossCount = bosses.Count,
                EmissionCount = emCount,
                TodoCount = todos.Count,
                ScriptPath = $"duties/{duty.DutyKey}/scripts/{fileName}"
            };
            outcome.TodoReasons.AddRange(todos);
            foreach (var b in bosses)
                outcome.BossNames.Add(b.ClassName);
            outcomes.Add(outcome);
        }

        if (updateManifest)
        {
            foreach (var entry in manifestDoc.Entries)
                entry.HasCustomScript = generatedKeys.Contains(entry.DutyKey);

            var manJson = JsonSerializer.Serialize(manifestDoc, MechanicsJsonContext.Default.DutyManifest);
            Program.WriteTextAtomic(manifestPath, manJson);
            Console.WriteLine($"[import-bmr] Updated manifest.json: {generatedKeys.Count} entries with hasCustomScript=true.");
        }

        if (!string.IsNullOrWhiteSpace(reportPath))
        {
            var totalParsed = onlyKeys is not null ? outcomes.Sum(o => o.BossCount) : cfcModules.Count + forayModules.Count;
            WriteMarkdownReport(reportPath, outcomes, totalParsed, unmatchedCount);
            Console.WriteLine($"[import-bmr] Wrote report to {reportPath}");
        }

        Console.WriteLine($"[import-bmr] Done ({format}): generated={generatedCount}, preserved={preservedCount}, unmatched={unmatchedCount}, totalScriptedDuties={generatedKeys.Count}.");
        return 0;
    }

    private static Dictionary<uint, List<BmrParsedModule>> GroupByGroupId(List<BmrParsedModule> modules)
    {
        var map = new Dictionary<uint, List<BmrParsedModule>>();
        foreach (var m in modules)
        {
            if (!map.TryGetValue(m.GroupId, out var list))
            {
                list = [];
                map[m.GroupId] = list;
            }
            list.Add(m);
        }
        return map;
    }

    private static bool IsLegacyNonDawn(string dutyKey) =>
        dutyKey is "d18copperbell_mines_hard" or "t02bismarck" or "d16great_gubal_library_hard"
            or "d08temple_of_the_fist" or "d12swallows_compass" or "d14saint_mociannes_arboretum_hard"
            or "d08akadaemia_anyder";

    private static void WriteMarkdownReport(string reportPath, List<BmrDutyOutcome> outcomes, int totalBmrModules, int unmatched)
    {
        var generated = outcomes.Where(o => !o.Preserved).ToList();
        var preserved = outcomes.Where(o => o.Preserved).ToList();
        var withTodos = generated.Where(o => o.TodoCount > 0).ToList();
        var clean = generated.Where(o => o.TodoCount == 0).ToList();

        var waveA = withTodos.Where(o => o.HasFlow).OrderBy(o => o.TerritoryId).ToList();
        var waveB = withTodos.Where(o => !o.HasFlow && !o.IsHighEnd && o.IsDawnContent).OrderBy(o => o.TerritoryId).ToList();
        var waveC = withTodos.Where(o => !o.HasFlow && !o.IsHighEnd && !o.IsDawnContent).OrderBy(o => o.TerritoryId).ToList();
        var waveD = withTodos.Where(o => o.IsHighEnd).OrderBy(o => o.TerritoryId).ToList();

        var sb = new StringBuilder(16384);
        sb.AppendLine("# BMR-to-C# Transpilation Report");
        sb.AppendLine();
        sb.AppendLine("## Summary");
        sb.AppendLine();
        sb.AppendLine("| Metric | Count |");
        sb.AppendLine("|---|---:|");
        sb.AppendLine($"| Total BMR CFC Boss Modules Parsed | {totalBmrModules} |");
        sb.AppendLine($"| Duties Generated (new scripts) | {generated.Count} |");
        sb.AppendLine($"| Boss Modules Included in Generated Scripts | {generated.Sum(o => o.BossCount)} |");
        sb.AppendLine($"| Duties Preserved (Ultimates / hand-perfected) | {preserved.Count} |");
        sb.AppendLine($"| Duties Unmatched (no BMR CFC module) | {unmatched} |");
        sb.AppendLine($"| Generated Duties with ZERO `TODO(BMR-CUSTOM)` | {clean.Count} |");
        sb.AppendLine($"| Generated Duties with `TODO(BMR-CUSTOM)` | {withTodos.Count} |");
        sb.AppendLine($"| Total Component/Hint Emissions Generated | {generated.Sum(o => o.EmissionCount)} |");
        sb.AppendLine($"| Total `TODO(BMR-CUSTOM)` Entries | {withTodos.Sum(o => o.TodoCount)} |");
        sb.AppendLine();
        sb.AppendLine("### Wave Breakdown (`TODO(BMR-CUSTOM)` Inventory)");
        sb.AppendLine();
        sb.AppendLine("| Wave | Scope | Duties with TODOs |");
        sb.AppendLine("|---|---|---:|");
        sb.AppendLine($"| **Wave A** | Existing `data/packs/_official/duties/<dutyKey>/flow.json` | {waveA.Count} |");
        sb.AppendLine($"| **Wave B** | Remaining DawnContent (no flow yet) | {waveB.Count} |");
        sb.AppendLine($"| **Wave C** | Other normal content | {waveC.Count} |");
        sb.AppendLine($"| **Wave D** | High-end (Extreme/Unreal/Savage/Ultimate/Chaotic/Quantum) | {waveD.Count} |");
        sb.AppendLine();

        AppendWave(sb, "Wave A — Existing 49 Flows", waveA);
        AppendWave(sb, "Wave B — Remaining DawnContent", waveB);
        AppendWave(sb, "Wave C — Other Normal Content", waveC);
        AppendWave(sb, "Wave D — High-End Content", waveD);

        sb.AppendLine("## Preserved Hand-Authored Scripts");
        sb.AppendLine();
        foreach (var p in preserved.OrderBy(o => o.TerritoryId))
            sb.AppendLine($"- `{p.DutyKey}` (Terr={p.TerritoryId}, CFC={p.ContentFinderConditionId}, Type={p.ContentType})");

        Program.WriteTextAtomic(reportPath, sb.ToString());
    }

    private static void AppendWave(StringBuilder sb, string title, List<BmrDutyOutcome> items)
    {
        sb.AppendLine($"## {title} ({items.Count})");
        sb.AppendLine();
        if (items.Count == 0)
        {
            sb.AppendLine("_None._");
            sb.AppendLine();
            return;
        }

        sb.AppendLine("| Terr | CFC | DutyKey | Type | Bosses | Emissions | TODOs | Key Reasons |");
        sb.AppendLine("|---:|---:|---|---|---:|---:|---:|---|");
        foreach (var item in items)
        {
            var sample = string.Join("; ", item.TodoReasons.Take(3).Select(r => r.Replace("|", "/")));
            if (item.TodoReasons.Count > 3)
                sample += $"; (+{item.TodoReasons.Count - 3} more)";
            sb.AppendLine($"| {item.TerritoryId} | {item.ContentFinderConditionId} | `{item.DutyKey}` | {item.ContentType} | {item.BossCount} | {item.EmissionCount} | {item.TodoCount} | {sample} |");
        }
        sb.AppendLine();
    }
}
