using System.Text;
using System.Text.Json;
using AEAssist4.DutyDataGen.Bmr;
using AEAssist4.DutyDataGen.ContentPacks;
using AEAssist4.DutyDataGen.Deathwall;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen;

/// <summary>
/// 纯 JSON 副本数据导出与离线严格校验 CLI（取代旧版 C# 死壳生成器 TrustScriptGen）。
/// 所有外部路径均通过命令行参数传入，不包含任何硬编码本机路径。
/// </summary>
public static class Program
{
    private const int DefaultMaxErrors = 50;

    /// <summary>CLI 主入口。</summary>
    public static int Main(string[] args)
    {
        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var command = args[0].ToLowerInvariant();
        if (command == "generate-from-recording")
            return RecordingCommand.Run(args);
        if (command == "import-bmr")
            return BmrTranspilerCommand.Run(args);
        if (command == "import-bmr-overworld")
            return BmrOverworldImporter.Run(args);
        if (command == "export-bmr-timelines")
            return BmrTimelineExporter.Run(args);
        if (command == "export-bmr-extras")
            return BmrExtrasExporter.Run(args);
        if (command == "audit-bmr")
            return BmrAuditCommand.Run(args);
        if (command == "diff-facts")
            return Ae4FactDiffCommand.Run(args);
        if (command == "mine-deathwall")
            return DeathwallMineCommand.Run(args);
        if (command == "audit-navigation")
            return NavigationAuditCommand.Run(args);

        try
        {
            return command switch
            {
                "validate" => RunValidate(ParseValidateOptions(args)),
                "index" => ContentPackCommand.RunIndex(args),
                "derive-forecasts" => ForecastDerivationCommand.Run(ParseStrictOptions(args, ["pack"], ["check"])),
                "validate-pack" => ContentPackCommand.RunValidatePack(args),
                "export-metadata" => RunExportMetadata(ParseStrictOptions(args, ["maplist", "out"], [])),
                _ => InvalidCommand(command)
            };
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"[DutyDataGen] ERROR: {ex.Message}");
            PrintUsage();
            return 2;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DutyDataGen] ERROR: {ex.Message}");
            return 2;
        }
    }

    private static (Dictionary<string, string> Options, List<string> DutyKeys) ParseValidateOptions(string[] args)
    {
        var allowedValues = new HashSet<string>(["data", "max-errors", "cache-dir"], StringComparer.OrdinalIgnoreCase);
        var allowedFlags = new HashSet<string>(["all", "strict-warnings", "no-script-cache"], StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var dutyKeys = new List<string>();
        var seenDutyKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected positional argument: '{token}'.");

            var key = token[2..];
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Empty option name '--'.");

            if (allowedFlags.Contains(key))
            {
                if (!map.TryAdd(key, "true"))
                    throw new ArgumentException($"Duplicate option: '--{key}'.");
                continue;
            }

            if (string.Equals(key, "duty", StringComparison.OrdinalIgnoreCase))
            {
                if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                    throw new ArgumentException("Missing value for option '--duty'.");

                var raw = args[++i];
                var addedAny = false;
                foreach (var part in raw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    if (seenDutyKeys.Add(part))
                        dutyKeys.Add(part);
                    addedAny = true;
                }
                if (!addedAny)
                    throw new ArgumentException("Option '--duty' cannot be empty.");
                continue;
            }

            if (!allowedValues.Contains(key))
                throw new ArgumentException($"Unknown option: '--{key}'.");

            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for option '--{key}'.");

            if (!map.TryAdd(key, args[++i]))
                throw new ArgumentException($"Duplicate option: '--{key}'.");
        }

        return (map, dutyKeys);
    }

    private static int RunValidate((Dictionary<string, string> Options, List<string> DutyKeys) parsed)
    {
        var (options, dutyKeys) = parsed;
        var dataDir = options.GetValueOrDefault("data");
        if (string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[validate] Missing required option --data <path-to-data/packs/_official>");
            return 1;
        }

        var strictWarnings = options.ContainsKey("strict-warnings");
        var showAll = options.ContainsKey("all");
        var maxErrors = DefaultMaxErrors;
        if (options.TryGetValue("max-errors", out var maxErrRaw))
        {
            if (!int.TryParse(maxErrRaw, out maxErrors) || maxErrors <= 0)
                throw new ArgumentException($"--max-errors expects a positive integer, got '{maxErrRaw}'.");
        }

        var cacheDir = options.GetValueOrDefault("cache-dir");
        var bypassCache = options.ContainsKey("no-script-cache");
        var report = DutyDataValidator.ValidateDirectory(
            dataDir,
            cacheDir,
            bypassCache,
            dutyKeys.Count > 0 ? dutyKeys : null);
        Console.WriteLine($"[validate] Directory     : {Path.GetFullPath(dataDir)}");
        if (dutyKeys.Count > 0)
            Console.WriteLine($"[validate] DutyFilter    : {string.Join(", ", dutyKeys)}");
        Console.WriteLine($"[validate] Duties        : {report.DutyCount}");
        Console.WriteLine($"[validate] Strategies    : {report.StrategyFileCount}");
        Console.WriteLine($"[validate] Waymarks      : {report.WaymarkFileCount}");
        Console.WriteLine($"[validate] Flows         : {report.FlowFileCount}");
        Console.WriteLine($"[validate] Scripts       : {report.ScriptFileCount} files ({report.EncounterScriptGroupCount} encounter groups)");
        Console.WriteLine($"[validate] RoslynCheck   : compiled={report.CompiledScriptGroupCount}, cached={report.CachedScriptGroupCount}, safetyFail={report.SafetyFailureCount}, elapsed={report.ScriptValidationElapsedMs}ms");
        Console.WriteLine($"[validate] Errors        : {report.Errors.Count}");
        Console.WriteLine($"[validate] Warnings      : {report.Warnings.Count}");

        var errLimit = showAll ? report.Errors.Count : maxErrors;
        foreach (var err in report.Errors.Take(errLimit))
            Console.Error.WriteLine($"  ERR: {err}");
        if (report.Errors.Count > errLimit)
            Console.Error.WriteLine($"  ... and {report.Errors.Count - errLimit} more errors (pass --all or --max-errors <n>).");

        if (strictWarnings || showAll)
        {
            var warnLimit = showAll ? report.Warnings.Count : maxErrors;
            foreach (var warn in report.Warnings.Take(warnLimit))
                Console.Error.WriteLine($"  WARN: {warn}");
            if (report.Warnings.Count > warnLimit)
                Console.Error.WriteLine($"  ... and {report.Warnings.Count - warnLimit} more warnings.");
        }

        return report.IsSuccess && (!strictWarnings || report.Warnings.Count == 0) ? 0 : 1;
    }

    private static int RunExportMetadata(Dictionary<string, string> options)
    {
        var maplistPath = options.GetValueOrDefault("maplist");
        var outPath = options.GetValueOrDefault("out");
        if (string.IsNullOrWhiteSpace(maplistPath) || string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("[export-metadata] Missing required options --maplist <maplist.json> --out <duties.json>");
            return 1;
        }

        if (!File.Exists(maplistPath))
        {
            Console.Error.WriteLine($"[export-metadata] maplist.json not found: {maplistPath}");
            return 1;
        }

        var doc = new DutiesMetadataDocument();
        using var parsed = JsonDocument.Parse(File.ReadAllText(maplistPath));
        if (parsed.RootElement.ValueKind != JsonValueKind.Object)
        {
            Console.Error.WriteLine("[export-metadata] Expected JSON object at root of maplist.json.");
            return 1;
        }

        var seenTerr = new HashSet<uint>();
        var seenCfc = new HashSet<uint>();
        var skipMalformed = 0;
        var skipNonNumeric = 0;
        var skipZeroOrEqual = 0;
        var skipDupTerr = 0;
        var skipDupCfc = 0;

        foreach (var prop in parsed.RootElement.EnumerateObject())
        {
            var dot = prop.Name.IndexOf('.');
            if (dot <= 0 || dot >= prop.Name.Length - 1)
            {
                skipMalformed++;
                continue;
            }
            if (!uint.TryParse(prop.Name.AsSpan(0, dot), out var terr) ||
                !uint.TryParse(prop.Name.AsSpan(dot + 1), out var cfc))
            {
                skipNonNumeric++;
                continue;
            }
            if (terr == 0u || cfc == 0u || terr == cfc)
            {
                skipZeroOrEqual++;
                continue;
            }
            if (!seenTerr.Add(terr))
            {
                skipDupTerr++;
                continue;
            }
            if (!seenCfc.Add(cfc))
            {
                skipDupCfc++;
                continue;
            }

            doc.Duties.Add(new DutyMetadataEntry
            {
                DutyKey = $"duty_{terr}",
                TerritoryId = terr,
                ContentFinderConditionId = cfc,
                Name = $"Territory {terr}",
                ContentType = DutyContentType.Unknown,
                PartySize = 8,
                IsHighEnd = false
            });
        }

        doc.Duties.Sort(static (a, b) => a.TerritoryId.CompareTo(b.TerritoryId));
        var json = JsonSerializer.Serialize(doc, MechanicsJsonContext.Default.DutiesMetadataDocument);
        WriteTextAtomic(outPath, json);

        Console.WriteLine($"[export-metadata] Wrote {doc.Duties.Count} verified collision-free pairs to {outPath}");
        Console.WriteLine($"[export-metadata] Skipped: malformed={skipMalformed}, nonNumeric={skipNonNumeric}, zeroOrEqual={skipZeroOrEqual}, dupTerr={skipDupTerr}, dupCfc={skipDupCfc}");
        return 0;
    }

    internal static Dictionary<string, string> ParseStrictOptions(string[] args, string[] valueOptions, string[] flagOptions)
    {
        var allowedValues = new HashSet<string>(valueOptions, StringComparer.OrdinalIgnoreCase);
        var allowedFlags = new HashSet<string>(flagOptions, StringComparer.OrdinalIgnoreCase);
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected positional argument: '{token}'.");

            var key = token[2..];
            if (string.IsNullOrEmpty(key))
                throw new ArgumentException("Empty option name '--'.");

            if (allowedFlags.Contains(key))
            {
                if (!map.TryAdd(key, "true"))
                    throw new ArgumentException($"Duplicate option: '--{key}'.");
                continue;
            }

            if (!allowedValues.Contains(key))
                throw new ArgumentException($"Unknown option: '--{key}'.");

            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for option '--{key}'.");

            if (!map.TryAdd(key, args[++i]))
                throw new ArgumentException($"Duplicate option: '--{key}'.");
        }

        return map;
    }

    internal static void WriteTextAtomic(string path, string content)
    {
        var fullPath = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tempPath = Path.Combine(dir ?? ".", $".{Path.GetFileName(fullPath)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(tempPath, fullPath, overwrite: true);
        }
        catch
        {
            try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { /* Best-effort cleanup. */ }
            throw;
        }
    }

    private static int InvalidCommand(string command)
    {
        Console.Error.WriteLine($"[DutyDataGen] Unknown command: {command}");
        PrintUsage();
        return 1;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("AEAssist4.DutyDataGen - Pure JSON duty data export and validation CLI");
        Console.WriteLine("Usage:");
        Console.WriteLine("  validate --data <data/packs/_official> [--duty <key[,key...]> ...] [--cache-dir <dir>] [--no-script-cache] [--max-errors <n>] [--all] [--strict-warnings]");
        Console.WriteLine("  index --pack <dir> [--pack-id <id>] [--origin official|managed|local] [--source-id <id>] [--version <ver>] [--priority <n>]");
        Console.WriteLine("  derive-forecasts --pack <dir> [--check]");
        Console.WriteLine("  validate-pack --pack <dir> [--max-errors <n>] [--all]");
        Console.WriteLine("  export-metadata --maplist <maplist.json> --out <duties.json> (legacy bootstrapper; superseded by DutyDataGen.Lumina sync-metadata)");
        BmrTranspilerCommand.PrintUsage();
        BmrOverworldImporter.PrintUsage();
        BmrTimelineExporter.PrintUsage();
        BmrExtrasExporter.PrintUsage();
        BmrAuditCommand.PrintUsage();
        Ae4FactDiffCommand.PrintUsage();
        RecordingCommand.PrintUsage();
        DeathwallMineCommand.PrintUsage();
        NavigationAuditCommand.PrintUsage();
    }
}
