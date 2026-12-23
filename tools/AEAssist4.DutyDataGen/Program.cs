using System.Text;
using System.Text.Json;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyDataGen;

/// <summary>
/// 纯 JSON 副本数据导出与离线严格校验 CLI（取代旧版 C# 死壳生成器 TrustScriptGen）。
/// 所有外部路径均通过命令行参数传入，不包含任何硬编码本机路径。
/// </summary>
public static class Program
{
    /// <summary>CLI 主入口。</summary>
    public static int Main(string[] args)
    {
        if (args.Length > 0 && args[0].Equals("generate-from-recording", System.StringComparison.OrdinalIgnoreCase))
            return RecordingCommand.Run(args);

        if (args.Length == 0)
        {
            PrintUsage();
            return 1;
        }

        var command = args[0].ToLowerInvariant();
        var options = ParseOptions(args.Skip(1).ToArray());

        try
        {
            return command switch
            {
                "validate" => RunValidate(options),
                "export-metadata" => RunExportMetadata(options),
                _ => InvalidCommand(command)
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[DutyDataGen] ERROR: {ex.Message}");
            return 2;
        }
    }

    private static int RunValidate(Dictionary<string, string> options)
    {
        var dataDir = options.GetValueOrDefault("data");
        if (string.IsNullOrWhiteSpace(dataDir))
        {
            Console.Error.WriteLine("[validate] Missing required option --data <path-to-data/duties>");
            return 1;
        }

        var report = DutyDataValidator.ValidateDirectory(dataDir);
        Console.WriteLine($"[validate] Directory     : {Path.GetFullPath(dataDir)}");
        Console.WriteLine($"[validate] Duties        : {report.DutyCount}");
        Console.WriteLine($"[validate] Mechanics     : {report.MechanicsFileCount} files, {report.MechanicsRuleCount} rules");
        Console.WriteLine($"[validate] Strategies    : {report.StrategyFileCount}");
        Console.WriteLine($"[validate] Waymarks      : {report.WaymarkFileCount}");
        Console.WriteLine($"[validate] Flows         : {report.FlowFileCount}");
        Console.WriteLine($"[validate] CustomScripts : {report.ScriptFileCount}");
        Console.WriteLine($"[validate] Errors        : {report.Errors.Count}");

        foreach (var err in report.Errors.Take(50))
            Console.Error.WriteLine($"  ERR: {err}");

        if (report.Errors.Count > 50)
            Console.Error.WriteLine($"  ... and {report.Errors.Count - 50} more errors.");

        return report.IsSuccess ? 0 : 1;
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
        foreach (var prop in parsed.RootElement.EnumerateObject())
        {
            var dot = prop.Name.IndexOf('.');
            if (dot <= 0 || dot >= prop.Name.Length - 1)
                continue;
            if (!uint.TryParse(prop.Name.AsSpan(0, dot), out var terr) ||
                !uint.TryParse(prop.Name.AsSpan(dot + 1), out var cfc))
                continue;
            if (terr == 0u || cfc == 0u || terr == cfc)
                continue;
            if (!seenTerr.Add(terr) || !seenCfc.Add(cfc))
                continue;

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
        var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
        if (!string.IsNullOrEmpty(outDir))
            Directory.CreateDirectory(outDir);

        File.WriteAllText(
            outPath,
            JsonSerializer.Serialize(doc, MechanicsJsonContext.Default.DutiesMetadataDocument),
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));

        Console.WriteLine($"[export-metadata] Wrote {doc.Duties.Count} verified collision-free pairs to {outPath}");
        return 0;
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
        Console.WriteLine("  validate --data <dir>");
        Console.WriteLine("  export-metadata --maplist <maplist.json> --out <duties.json>");
        RecordingCommand.PrintUsage();
    }

    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            if (!args[i].StartsWith("--", StringComparison.Ordinal))
                continue;
            var key = args[i][2..];
            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                map[key] = args[++i];
            else
                map[key] = "true";
        }
        return map;
    }
}
