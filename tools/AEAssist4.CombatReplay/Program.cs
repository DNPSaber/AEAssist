using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Optimize;
using AEAssist4.CombatReplay.Waymarks;

namespace AEAssist4.CombatReplay;

/// <summary>
/// <c>AEAssist4.CombatReplay</c> 统一命令行入口：
/// 保留原有 <c>replay</c> / <c>replay-log</c> / <c>compare</c>，新增 <c>fetch</c> / <c>tri-replay</c> / <c>matrix</c> / <c>waymarks</c>。
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions PrettyJson = new() { WriteIndented = true };

    /// <summary>CLI 主入口点。</summary>
    public static int Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        try
        {
            var command = args[0].Trim().ToLowerInvariant();
            var opts = ParseArgs(args.AsSpan(1));
            return command switch
            {
                "replay" => RunReplay(opts, fromCombatLog: false),
                "replay-log" => RunReplay(opts, fromCombatLog: true),
                "compare" => RunCompare(opts),
                "fetch" => RunFetchAsync(opts).GetAwaiter().GetResult(),
                "tri-replay" => RunTriReplay(opts),
                "matrix" => RunMatrix(opts),
                "waymarks" => RunWaymarks(opts),
                _ => FailUsage($"Unknown command: {args[0]}"),
            };
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunFetchAsync(Dictionary<string, string> args)
    {
        var realm = string.Equals(args.GetValueOrDefault("realm"), "global", StringComparison.OrdinalIgnoreCase)
            ? FflogsRealm.Global
            : FflogsRealm.Cn;
        var cacheDir = args.GetValueOrDefault("out-dir") ?? Path.Combine("artifacts", "replays", "raw");
        var creds = FflogsV2Client.ResolveCredentials(args.GetValueOrDefault("credentials"));
        var force = args.ContainsKey("force");

        using var client = new FflogsV2Client();
        FflogsFightRef fightRef;

        if (args.TryGetValue("report", out var rawRef) && !string.IsNullOrWhiteSpace(rawRef))
        {
            fightRef = FflogsV2Client.ParseFightRef(rawRef, realm);
        }
        else if (args.TryGetValue("encounter", out var encStr) && int.TryParse(encStr, out var encId) && encId > 0)
        {
            var top = await client.QueryTopKillFightsAsync(encId, realm, creds, limit: 3).ConfigureAwait(false);
            if (top.Count == 0)
            {
                Console.Error.WriteLine($"No ranked kill fights found for encounter {encId} ({realm}).");
                return 1;
            }

            fightRef = top[0];
        }
        else
        {
            return FailUsage("Missing --report <url|code:fightId> or --encounter <id>.");
        }

        var bundle = await client.FetchFightBundleAsync(fightRef, creds, cacheDir, forceRefresh: force).ConfigureAwait(false);
        Console.WriteLine(
            $"FETCH OK realm={fightRef.Realm} code={bundle.ReportCode} fight={bundle.FightId} " +
            $"enc={bundle.EncounterId} kill={bundle.Kill} durMs={bundle.DurationMs} actors={bundle.Actors.Count} events={bundle.Events.Count}");
        return 0;
    }

    private static int RunTriReplay(Dictionary<string, string> args)
    {
        var isCombatLog = args.ContainsKey("combat-log");
        var inputPath = isCombatLog ? args.GetValueOrDefault("combat-log") : args.GetValueOrDefault("fflogs");
        if (string.IsNullOrWhiteSpace(inputPath))
            return FailUsage("Missing required --fflogs <path> or --combat-log <path>.");

        var encounterKey = args.GetValueOrDefault("encounter") ?? args.GetValueOrDefault("module");
        var strategy = args.GetValueOrDefault("strategy") ?? "game8";
        var disableWaymarks = args.ContainsKey("no-waymarks");

        var tape = isCombatLog
            ? EncounterTapeBuilder.BuildFromCombatLogFile(inputPath, encounterKey, strategy, args.GetValueOrDefault("waymarks"), disableWaymarks)
            : EncounterTapeBuilder.BuildFromFflogsFiles(inputPath, args.GetValueOrDefault("augment"), encounterKey, strategy, args.GetValueOrDefault("waymarks"), disableWaymarks);

        JobId? requestedJob = null;
        if (args.TryGetValue("job", out var jobStr) && Enum.TryParse<JobId>(jobStr, true, out var parsedJob))
            requestedJob = parsedJob;

        var pos = ReplayInputLoader.ParsePartyPosition(args.GetValueOrDefault("pos"));
        var options = new TriEngineReplayOptions
        {
            RequestedJobId = requestedJob,
            ExplicitPartyPosition = pos,
            EnableAcr = !args.ContainsKey("no-acr"),
            EnableTrust = !args.ContainsKey("no-trust"),
            EnableTimeline = !args.ContainsKey("no-timeline"),
            AcrDirectory = args.GetValueOrDefault("acr-dir") ?? ResolveDefaultAcrDir(),
            RotationId = args.GetValueOrDefault("rotation"),
            EncounterTimelineJson = args.GetValueOrDefault("encounter-timeline"),
            JobTimelineJson = args.GetValueOrDefault("job-timeline"),
            ModuleKey = args.GetValueOrDefault("module") ?? encounterKey,
            PacksDirectory = ResolvePacksDirectory(args.GetValueOrDefault("packs")),
            StrategyPresetId = strategy,
            DisableWaymarks = disableWaymarks,
            AdjudicationMode = string.Equals(args.GetValueOrDefault("mode"), "strict", StringComparison.OrdinalIgnoreCase)
                ? AdjudicationMode.StrictWipeOnFatal
                : AdjudicationMode.ContinueAndPenalize,
            MaxSimDurationMs = args.TryGetValue("max-ms", out var maxMsStr) && long.TryParse(maxMsStr, out var maxMs) ? maxMs : 0L,
            CaptureFrameTrace = args.ContainsKey("out-report"),
        };

        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, options);

        if (args.TryGetValue("out-report", out var outReport) && !string.IsNullOrWhiteSpace(outReport))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(outReport));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(outReport, JsonSerializer.Serialize(report, PrettyJson));
        }

        Console.WriteLine(
            $"TRI-REPLAY fight={report.FightKey} enc={report.EncounterKey} fidelity={report.Fidelity.Tier} " +
            $"sub={report.Substitution.SubstituteJobId}->{report.Substitution.Target.PartyPosition}({report.Substitution.Fidelity},casts={report.Substitution.Target.CastCount}) " +
            $"waymarks={report.WaymarkSource} acr={report.AcrLoaded}({report.LoadedRotationId ?? "none"}) " +
            $"hits={report.Scorecard.UnplannedHits} fatal={report.Scorecard.FatalViolations} " +
            $"actions={report.Scorecard.TotalActionsUsed} gcds={report.Scorecard.TotalGcdCount} " +
            $"uptime={report.Scorecard.ActiveGcdUptime:P1} epps={report.Scorecard.EffectivePotencyPerSec:F1} " +
            $"mit={report.Scorecard.MitigationCoverageRate:P0} interrupts={report.Scorecard.CastInterrupts} " +
            $"deltaGcd={report.GhostComparison.DeltaGcdCount} wallMs={report.ElapsedWallMs}");

        return report.Scorecard.PassedSurvivalGate ? 0 : 1;
    }

    private static int RunMatrix(Dictionary<string, string> args)
    {
        var fflogsPath = args.GetValueOrDefault("fflogs");
        if (string.IsNullOrWhiteSpace(fflogsPath))
            return FailUsage("Missing required --fflogs <path>.");

        var encounterKey = args.GetValueOrDefault("encounter") ?? args.GetValueOrDefault("module");
        var strategiesRaw = args.GetValueOrDefault("strategies") ?? "game8,cn-pug,naur";
        var strategies = strategiesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var tape = EncounterTapeBuilder.BuildFromFflogsFiles(
            fflogsPath,
            args.GetValueOrDefault("augment"),
            encounterKey,
            disableWaymarks: args.ContainsKey("no-waymarks"));

        var acrDir = args.GetValueOrDefault("acr-dir") ?? ResolveDefaultAcrDir();
        var variants = strategies.Select(s => new MatrixVariantSpec(
            s,
            new TriEngineReplayOptions
            {
                EnableAcr = !args.ContainsKey("no-acr"),
                AcrDirectory = acrDir,
                ModuleKey = encounterKey,
                PacksDirectory = ResolvePacksDirectory(args.GetValueOrDefault("packs")),
                StrategyPresetId = s,
                DisableWaymarks = args.ContainsKey("no-waymarks"),
                CaptureFrameTrace = false,
            })).ToList();

        var report = new TriAxisMatrixRunner().Run("strategy", [tape], variants);
        if (args.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(outPath, JsonSerializer.Serialize(report, PrettyJson));
        }

        Console.WriteLine($"MATRIX winner={report.WinnerLabel} ({report.WinnerReason}) variants={report.Variants.Count}");
        return 0;
    }

    private static int RunWaymarks(Dictionary<string, string> args)
    {
        var lib = new WaymarkLibrary();
        var enc = args.GetValueOrDefault("encounter");
        var strat = args.GetValueOrDefault("strategy");
        var res = lib.Resolve(enc, strat);
        Console.WriteLine($"WAYMARKS encounter={enc ?? "*"} strategy={strat ?? "default"} source={res.Source} active={res.HasWaymarks} name=\"{res.Preset.Name}\" mapId={res.Preset.MapId}");
        return 0;
    }

    private static int RunReplay(Dictionary<string, string> args, bool fromCombatLog)
    {
        var inputKey = fromCombatLog ? "combat-log" : "fflogs";
        if (!args.TryGetValue(inputKey, out var inputPath) || string.IsNullOrWhiteSpace(inputPath))
            return FailUsage($"Missing required argument --{inputKey}");

        var moduleKey = args.GetValueOrDefault("module");
        var pos = ReplayInputLoader.ParsePartyPosition(args.GetValueOrDefault("pos"));
        if (pos == PartyPosition.None)
            pos = PartyPosition.D1;

        var timeline = fromCombatLog
            ? ReplayInputLoader.LoadFromCombatLogFile(inputPath)
            : ReplayInputLoader.LoadFromFflogsFiles(inputPath, args.GetValueOrDefault("augment"));

        var packsDir = ResolvePacksDirectory(args.GetValueOrDefault("packs"));
        var replayOptions = new CombatReplayOptions
        {
            PerspectivePosition = pos,
            ModuleKey = moduleKey,
            PacksDirectory = packsDir,
            StrategyPresetId = args.GetValueOrDefault("strategy"),
            CaptureFrameTrace = args.ContainsKey("out-trace") || args.ContainsKey("out-report"),
        };

        var runner = new FflogsCombatReplayRunner();
        var report = runner.Run(timeline, replayOptions);

        if (args.TryGetValue("out-report", out var outReport) && !string.IsNullOrWhiteSpace(outReport))
            ReplayTraceExporter.WriteReportFile(outReport, report);

        if (args.TryGetValue("out-log", out var outLog) && !string.IsNullOrWhiteSpace(outLog))
            CombatLogV1Exporter.WriteToFile(outLog, timeline, report);

        if (args.TryGetValue("out-trace", out var outTrace) && !string.IsNullOrWhiteSpace(outTrace))
            ReplayTraceExporter.WriteTraceFile(outTrace, report);

        Console.WriteLine(
            $"REPLAY fight={report.FightKey} module={report.ModuleKey} pos={report.PerspectivePosition} " +
            $"strat={report.StrategyPresetId} avoidableHits={report.Metrics.AvoidableHits} " +
            $"unavoidableHits={report.Metrics.UnavoidableHits} meleeOutSec={report.Metrics.MeleeOutOfRangeSec:F2} " +
            $"moveDist={report.Metrics.TotalMoveDistanceYalms:F2}y avgScriptUs={report.Metrics.AvgScriptFrameUs:F1} " +
            $"steadyAllocB={report.Metrics.SteadyStateAllocBytes}");

        return report.IsModuleTripped ? 1 : 0;
    }

    private static int RunCompare(Dictionary<string, string> args)
    {
        if (!args.TryGetValue("fflogs", out var fflogsPath) || string.IsNullOrWhiteSpace(fflogsPath))
            return FailUsage("Missing required argument --fflogs");

        var stratA = args.GetValueOrDefault("strat-a") ?? "game8";
        var stratB = args.GetValueOrDefault("strat-b") ?? "moogle";
        var posA = ReplayInputLoader.ParsePartyPosition(args.GetValueOrDefault("pos"));
        if (posA == PartyPosition.None)
            posA = PartyPosition.D1;
        var posB = ReplayInputLoader.ParsePartyPosition(args.GetValueOrDefault("pos-b"));
        if (posB == PartyPosition.None)
            posB = posA;

        var timeline = ReplayInputLoader.LoadFromFflogsFiles(fflogsPath, args.GetValueOrDefault("augment"));
        var packsDir = ResolvePacksDirectory(args.GetValueOrDefault("packs"));
        var moduleKey = args.GetValueOrDefault("module");

        var optA = new CombatReplayOptions
        {
            PerspectivePosition = posA,
            ModuleKey = moduleKey,
            PacksDirectory = packsDir,
            StrategyPresetId = stratA,
            CaptureFrameTrace = false,
        };
        var optB = new CombatReplayOptions
        {
            PerspectivePosition = posB,
            ModuleKey = moduleKey,
            PacksDirectory = packsDir,
            StrategyPresetId = stratB,
            CaptureFrameTrace = false,
        };

        var comparator = new StrategyAbComparator();
        var diff = comparator.Compare(timeline, optA, optB, $"{stratA}:{posA}", $"{stratB}:{posB}");

        if (args.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
            ReplayTraceExporter.WriteComparisonFile(outPath, diff);

        Console.WriteLine(
            $"COMPARE fight={diff.FightKey} A={diff.LabelA} B={diff.LabelB} winner={diff.Winner}({diff.WinnerReasonCode}) " +
            $"hitsDelta={diff.AvoidableHitsDelta} meleeOutDelta={diff.MeleeOutOfRangeSecDelta:F2}s " +
            $"moveDelta={diff.TotalMoveDistanceDeltaYalms:F2}y marginDelta={diff.MinSafetyMarginYalmsDelta:F2}y");

        return 0;
    }

    private static string? ResolvePacksDirectory(string? explicitDir) =>
        AEAssist4.CombatReplay.Engine.ReplayActionGeometryFactory.ResolveDutiesDirectory(explicitDir);

    private static string? ResolveDefaultAcrDir()
    {
        string[] candidates =
        [
            Path.Combine("Output", "Release", "ACR"),
            Path.Combine("Output", "Debug", "ACR"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "Release", "ACR"),
            Path.Combine(AppContext.BaseDirectory, "..", "..", "Debug", "ACR"),
        ];

        foreach (var c in candidates)
        {
            if (Directory.Exists(c))
                return Path.GetFullPath(c);
        }

        return null;
    }

    private static Dictionary<string, string> ParseArgs(ReadOnlySpan<string> args)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
                continue;

            var key = token[2..];
            var eq = key.IndexOf('=');
            if (eq >= 0)
            {
                dict[key[..eq]] = key[(eq + 1)..];
                continue;
            }

            if (i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal))
                dict[key] = args[++i];
            else
                dict[key] = "true";
        }

        return dict;
    }

    private static int FailUsage(string message)
    {
        Console.Error.WriteLine($"Error: {message}");
        PrintUsage();
        return 2;
    }

    private static void PrintUsage()
    {
        Console.WriteLine("""
            Usage: AEAssist4.CombatReplay <command> [options]

            Commands:
              fetch       --report <url|code:fightId> | --encounter <id> [--realm cn|global] [--out-dir <dir>] [--force]
              tri-replay  --fflogs <path> | --combat-log <path> [--encounter <key>] [--job <JobId>] [--strategy <id>] [--no-waymarks] [--acr-dir <dir>] [--out-report <path>]
              matrix      --fflogs <path> [--encounter <key>] [--strategies game8,cn-pug,naur] [--out <path>]
              waymarks    --encounter <key> [--strategy <id>]
              replay      --fflogs <path> [--augment <path>] [--module <key>] [--pos D1] [--strategy game8] [--out-report <path>] [--out-log <path>] [--out-trace <path>]
              replay-log  --combat-log <path> [--module <key>] [--pos D1] [--strategy game8] [--out-report <path>] [--out-trace <path>]
              compare     --fflogs <path> [--strat-a game8] [--strat-b moogle] [--pos D1] [--out <path>]
            """);
    }
}
