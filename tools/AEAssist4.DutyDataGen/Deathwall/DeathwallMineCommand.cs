using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatReplay;
using AEAssist4.Scripting;

namespace AEAssist4.DutyDataGen.Deathwall;

/// <summary>
/// <c>mine-deathwall</c> CLI 子命令：从 combat-log-v1 JSONL 或 FFLogs 缓存 JSON 挖掘场边即死圈候选边界与 MapEffect 切换规则。
/// </summary>
internal static class DeathwallMineCommand
{
    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions RuleJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    internal static void PrintUsage()
    {
        Console.WriteLine("  mine-deathwall --input <file-or-dir> [--input ...] --out <report.json> [--emit-cs <snippet.cs>] [--augment <augment.json>] [--center <x,z>] [--shape auto|circle|rect] [--outer-quantile <f>] [--attack-window-ms <n>] [--safety-inset <f>] [--dot-status-ids <id1,id2,...>] [--rules <rules.json>] [--duty-key <key>]");
        Console.WriteLine("    Reuses ReplayInputLoader to ingest combat-log-v1 (.jsonl) and FFLogs cache (.json) files.");
        Console.WriteLine("    Exit codes: 0=ok, 1=no valid samples or invariant error, 2=invalid arguments or IO/parse error.");
    }

    internal static int Run(string[] args)
    {
        try
        {
            var parsed = ParseArguments(args);
            var inputs = ResolveInputFiles(parsed.Inputs);
            if (inputs.Count == 0)
                throw new ArgumentException("No .jsonl or .json input files found.");

            if (!string.IsNullOrWhiteSpace(parsed.AugmentPath) && inputs.Count != 1)
                throw new ArgumentException("--augment can only be used when --input resolves to a single FFLogs JSON file.");

            var options = BuildOptions(parsed);
            var timelines = new List<ReplayFightTimeline>(inputs.Count);
            foreach (var path in inputs)
            {
                var ext = Path.GetExtension(path);
                if (string.Equals(ext, ".jsonl", StringComparison.OrdinalIgnoreCase))
                {
                    timelines.Add(ReplayInputLoader.LoadFromCombatLogFile(path));
                }
                else if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
                {
                    timelines.Add(ReplayInputLoader.LoadFromFflogsFiles(path, parsed.AugmentPath));
                }
                else
                {
                    throw new ArgumentException($"Unsupported input file extension: '{path}'. Expected .jsonl or .json.");
                }
            }

            var report = DeathwallBoundaryMiner.Mine(timelines, options);

            string? emittedCs = null;
            if (!string.IsNullOrWhiteSpace(parsed.EmitCsPath))
            {
                emittedCs = DeathwallCSharpEmitter.Emit(report);
                var fullCsPath = Path.GetFullPath(parsed.EmitCsPath);
                var relPath = Path.GetFileName(fullCsPath);
                ArenaScriptInvariantChecker.CheckSyntaxTrees(
                    report.DutyKey,
                    [new ScriptSource(relPath, fullCsPath, emittedCs)],
                    err => report.InvariantChecks.Errors.Add(err),
                    warn => report.InvariantChecks.Warnings.Add(warn));
                report.InvariantChecks.IsValid = report.InvariantChecks.Errors.Count == 0;
            }

            var json = JsonSerializer.Serialize(report, ReportJsonOptions);
            Program.WriteTextAtomic(parsed.OutPath!, json);
            if (!string.IsNullOrWhiteSpace(parsed.EmitCsPath) && emittedCs is not null)
                Program.WriteTextAtomic(parsed.EmitCsPath, emittedCs);

            PrintSummary(report, parsed.OutPath!, parsed.EmitCsPath);

            var hasPositiveSamples = report.Clusters.Any(static c => c.PositiveSampleCount > 0);
            if (!hasPositiveSamples || !report.InvariantChecks.IsValid)
                return 1;
            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidDataException or IOException
                                   or UnauthorizedAccessException or JsonException or FormatException or NotSupportedException)
        {
            Console.Error.WriteLine($"[mine-deathwall] ERROR: {ex.Message}");
            PrintUsage();
            return 2;
        }
    }

    private static DeathwallMiningOptions BuildOptions(ParsedArgs parsed)
    {
        var opts = new DeathwallMiningOptions();

        if (!string.IsNullOrWhiteSpace(parsed.RulesPath))
        {
            if (!File.Exists(parsed.RulesPath))
                throw new FileNotFoundException($"Rule config file not found: '{parsed.RulesPath}'.", parsed.RulesPath);
            var cfg = JsonSerializer.Deserialize<DeathwallNegativeRuleConfig>(File.ReadAllText(parsed.RulesPath), RuleJsonOptions)
                ?? throw new InvalidDataException($"Failed to parse rule config JSON: '{parsed.RulesPath}'.");
            opts.ApplyRuleConfig(cfg);
        }

        if (!string.IsNullOrWhiteSpace(parsed.CenterRaw))
            opts.CenterOverrideXZ = ParseVector2(parsed.CenterRaw, "--center");

        if (!string.IsNullOrWhiteSpace(parsed.ShapeRaw))
        {
            opts.ShapeHint = parsed.ShapeRaw.ToLowerInvariant() switch
            {
                "auto" => DeathwallShapeHint.Auto,
                "circle" => DeathwallShapeHint.Circle,
                "rect" => DeathwallShapeHint.Rect,
                _ => throw new ArgumentException($"Unknown --shape value: '{parsed.ShapeRaw}'. Expected auto|circle|rect."),
            };
        }

        if (!string.IsNullOrWhiteSpace(parsed.OuterQuantileRaw))
        {
            var q = ParseFloat(parsed.OuterQuantileRaw, "--outer-quantile");
            if (q is <= 0f or >= 1f)
                throw new ArgumentException("--outer-quantile must be strictly between 0 and 1.");
            opts.OuterDistanceQuantile = q;
        }

        if (!string.IsNullOrWhiteSpace(parsed.AttackWindowMsRaw))
        {
            if (!long.TryParse(parsed.AttackWindowMsRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var win) || win < 0L)
                throw new ArgumentException($"Expected a non-negative integer for --attack-window-ms, got '{parsed.AttackWindowMsRaw}'.");
            opts.RecentAttackWindowMs = win;
        }

        if (!string.IsNullOrWhiteSpace(parsed.SafetyInsetRaw))
        {
            var inset = ParseFloat(parsed.SafetyInsetRaw, "--safety-inset");
            if (inset < 0f)
                throw new ArgumentException("--safety-inset must be non-negative.");
            opts.NegativeSafetyInsetYalms = inset;
        }

        if (!string.IsNullOrWhiteSpace(parsed.DotStatusIdsRaw))
        {
            var parts = parsed.DotStatusIdsRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            foreach (var p in parts)
            {
                if (!uint.TryParse(p, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) || id == 0u)
                    throw new ArgumentException($"Invalid status ID '{p}' in --dot-status-ids.");
                opts.BoundaryDotStatusIds.Add(id);
            }
        }

        if (!string.IsNullOrWhiteSpace(parsed.DutyKey))
            opts.DutyKeyHint = parsed.DutyKey.Trim();

        return opts;
    }

    private static List<string> ResolveInputFiles(List<string> rawInputs)
    {
        if (rawInputs.Count == 0)
            throw new ArgumentException("At least one --input <path> is required.");

        var resolved = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var raw in rawInputs)
        {
            var full = Path.GetFullPath(raw);
            if (File.Exists(full))
            {
                if (seen.Add(full))
                    resolved.Add(full);
                continue;
            }

            if (Directory.Exists(full))
            {
                var files = Directory.EnumerateFiles(full)
                    .Where(static p =>
                    {
                        var ext = Path.GetExtension(p);
                        if (string.Equals(ext, ".jsonl", StringComparison.OrdinalIgnoreCase))
                            return true;
                        if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase))
                            return !p.EndsWith(".replay-augment.json", StringComparison.OrdinalIgnoreCase);
                        return false;
                    })
                    .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase);

                foreach (var file in files)
                {
                    if (seen.Add(file))
                        resolved.Add(file);
                }
                continue;
            }

            throw new FileNotFoundException($"Input path not found: '{raw}'.", raw);
        }

        return resolved;
    }

    private static ParsedArgs ParseArguments(string[] args)
    {
        var parsed = new ParsedArgs();
        for (var i = 1; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Unexpected positional argument: '{token}'.");

            var key = token[2..].ToLowerInvariant();
            if (i + 1 >= args.Length || args[i + 1].StartsWith("--", StringComparison.Ordinal))
                throw new ArgumentException($"Missing value for option '--{key}'.");
            var val = args[++i];

            switch (key)
            {
                case "input":
                    parsed.Inputs.Add(val);
                    break;
                case "out":
                    SetOnce(ref parsed.OutPath, val, "--out");
                    break;
                case "emit-cs":
                    SetOnce(ref parsed.EmitCsPath, val, "--emit-cs");
                    break;
                case "augment":
                    SetOnce(ref parsed.AugmentPath, val, "--augment");
                    break;
                case "center":
                    SetOnce(ref parsed.CenterRaw, val, "--center");
                    break;
                case "shape":
                    SetOnce(ref parsed.ShapeRaw, val, "--shape");
                    break;
                case "outer-quantile":
                    SetOnce(ref parsed.OuterQuantileRaw, val, "--outer-quantile");
                    break;
                case "attack-window-ms":
                    SetOnce(ref parsed.AttackWindowMsRaw, val, "--attack-window-ms");
                    break;
                case "safety-inset":
                    SetOnce(ref parsed.SafetyInsetRaw, val, "--safety-inset");
                    break;
                case "dot-status-ids":
                    SetOnce(ref parsed.DotStatusIdsRaw, val, "--dot-status-ids");
                    break;
                case "rules":
                    SetOnce(ref parsed.RulesPath, val, "--rules");
                    break;
                case "duty-key":
                    SetOnce(ref parsed.DutyKey, val, "--duty-key");
                    break;
                default:
                    throw new ArgumentException($"Unknown option: '--{key}'.");
            }
        }

        if (string.IsNullOrWhiteSpace(parsed.OutPath))
            throw new ArgumentException("Missing required option --out <report.json>.");

        return parsed;
    }

    private static void SetOnce(ref string? field, string value, string name)
    {
        if (field is not null)
            throw new ArgumentException($"Duplicate option: '{name}'.");
        field = value;
    }

    private static Vector2 ParseVector2(string raw, string optionName)
    {
        var parts = raw.Split(',', StringSplitOptions.TrimEntries);
        if (parts.Length != 2)
            throw new ArgumentException($"Expected 'x,z' for {optionName}, got '{raw}'.");
        return new Vector2(ParseFloat(parts[0], optionName), ParseFloat(parts[1], optionName));
    }

    private static float ParseFloat(string raw, string optionName)
    {
        if (!float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out var val) || !float.IsFinite(val))
            throw new ArgumentException($"Expected a finite number for {optionName}, got '{raw}'.");
        return val;
    }

    private static void PrintSummary(DeathwallMiningReport report, string outPath, string? emitCsPath)
    {
        var b = report.BaseArena;
        var activeRules = report.MapEffectRules.Count(static r => r.TransitionKind != MapEffectTransitionKind.NoChange);
        Console.WriteLine($"[mine-deathwall] DutyKey        : {report.DutyKey} (territory={report.TerritoryId}, fights={report.InputFightCount})");
        Console.WriteLine($"[mine-deathwall] Center         : ({report.EstimatedCenterX:F2}, {report.EstimatedCenterZ:F2})");
        if (b.Shape == DeathwallGeometryKind.Rect)
        {
            Console.WriteLine($"[mine-deathwall] BaseArena      : Rect hw={b.RecommendedHalfWidthYalms:F2} hl={b.RecommendedHalfLengthYalms:F2} rot={b.RotationRad:F4} gap={b.GapYalms?.ToString("F2", CultureInfo.InvariantCulture) ?? "none"} conf={b.Confidence}");
        }
        else
        {
            Console.WriteLine($"[mine-deathwall] BaseArena      : Circle r_in={b.InnerBoundYalms:F2} r_out={b.OuterBoundYalms?.ToString("F2", CultureInfo.InvariantCulture) ?? "none"} rec={b.RecommendedRadiusYalms:F2} gap={b.GapYalms?.ToString("F2", CultureInfo.InvariantCulture) ?? "none"} conf={b.Confidence}");
        }
        Console.WriteLine($"[mine-deathwall] Clusters/Rules : clusters={report.Clusters.Count}, segments={report.Segments.Count}, activeRules={activeRules}");
        Console.WriteLine($"[mine-deathwall] Invariants     : valid={report.InvariantChecks.IsValid}, errors={report.InvariantChecks.Errors.Count}, warnings={report.InvariantChecks.Warnings.Count}");
        Console.WriteLine($"[mine-deathwall] Report         : {Path.GetFullPath(outPath)}");
        if (!string.IsNullOrWhiteSpace(emitCsPath))
            Console.WriteLine($"[mine-deathwall] C# Snippet     : {Path.GetFullPath(emitCsPath)}");

        foreach (var err in report.InvariantChecks.Errors)
            Console.Error.WriteLine($"  ERR: {err}");
        foreach (var warn in report.InvariantChecks.Warnings)
            Console.Error.WriteLine($"  WARN: {warn}");
    }

    private sealed class ParsedArgs
    {
        public List<string> Inputs { get; } = [];
        public string? OutPath;
        public string? EmitCsPath;
        public string? AugmentPath;
        public string? CenterRaw;
        public string? ShapeRaw;
        public string? OuterQuantileRaw;
        public string? AttackWindowMsRaw;
        public string? SafetyInsetRaw;
        public string? DotStatusIdsRaw;
        public string? RulesPath;
        public string? DutyKey;
    }
}
