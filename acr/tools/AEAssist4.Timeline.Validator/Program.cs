using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using AEAssist4.Timeline.Validator.Studio;
using AEAssist4.Timeline.Validator.Validation;

namespace AEAssist4.Timeline.Validator;

/// <summary>
/// 时间轴与副本轴 JSON 的离线合法性校验与生成器 CLI：
/// 保留既有 <c>--file</c> / <c>--dir</c> 校验模式（退出码 0/1/2），并支持
/// <c>generate-encounter</c>、<c>generate-job</c>、<c>inspect</c>、
/// <c>export-capabilities</c> 与五级校验 <c>validate</c> 子命令。
/// </summary>
internal static class Program
{
    private static readonly HashSet<string> InitBooleanFlags = new(StringComparer.Ordinal) { "show" };
    private static readonly HashSet<string> DeployBooleanFlags = new(StringComparer.Ordinal) { "no-backup" };
    private static readonly HashSet<string> StudioBooleanFlags = new(StringComparer.Ordinal) { "no-open" };
    private static readonly HashSet<string> EvalBardBooleanFlags = new(StringComparer.Ordinal) { "fail-below-baseline" };
    private static readonly HashSet<string> AuditAcrBooleanFlags = new(StringComparer.Ordinal) { "grid", "skip-oracle" };
    private static readonly HashSet<string> EncounterSampleBooleanFlags = new(StringComparer.Ordinal) { "resample" };
    private static readonly HashSet<string> SyncEncounterBooleanFlags = new(StringComparer.Ordinal) { "dry-run" };
    private static readonly HashSet<string> EnrichEncounterBooleanFlags = new(StringComparer.Ordinal) { "write" };
    private static readonly HashSet<string> ValidateBooleanFlags = new(StringComparer.Ordinal) { "fast" };

    private const string Usage = """
        usage:
          AEAssist4.Timeline.Validator --file <timeline.json> [--file ...] [--dir <folder>]
          AEAssist4.Timeline.Validator init [--client-id <id>] [--client-secret <secret>] [--realm cn|global] [--packs-dir <dir>] [--show] [--config <path>]
          AEAssist4.Timeline.Validator deploy [--encounter <path>] [--job <path>] [--packs-dir <dir>] [--pack-id <id>] [--no-backup] [--config <path>]
          AEAssist4.Timeline.Validator studio [--encounter <path>] [--job <path>] [--packs-dir <dir>] [--bundled-packs-dir <dir>] [--workspace-dir <dir>] [--acr-dir <dir>] [--bundled-acr-dir <dir>] [--capabilities-dir <dir>] [--job-profiles-dir <dir>] [--port <int>] [--no-open] [--config <path>]
          AEAssist4.Timeline.Validator export-capabilities [--acr-dir <dir>] (--out-dir <dir> | --out <file>) [--acr <id|folder>]
          AEAssist4.Timeline.Validator export-api [--acr-dir <dir>] [--acr <id|folder>] [--out-dir <dir>]
          AEAssist4.Timeline.Validator verify-acr --acr-dir <dir> [--acr <folder|id>] [--duration-sec <30>] [--export-capabilities <out-dir-or-file>] [--json <report.json>]
          AEAssist4.Timeline.Validator eval-bard [--acr-dir <dir>] [--schedules-dir <dir>] [--fflogs-dir <dir>] [--seeds 1,2,3,4,5] [--scenarios <csv>] [--tag <label>] [--json <out.json>] [--markdown <out.md>] [--compare <baseline.json>] [--fail-below-baseline]
          AEAssist4.Timeline.Validator eval-acr --job <mch|pct|war|whm|bard> [--acr-dir <dir>] [--schedules-dir <dir>] [--seeds 1,2,3] [--scenarios <csv>] [--suite <default|stress|all>] [--tag <label>] [--setting <key>=<value>] [--workers <N>] [--json <out.json>] [--markdown <out.md>] [--compare <baseline.json>] [--fail-below-baseline]
          AEAssist4.Timeline.Validator audit-acr --job <job> [--acr-dir <dir>] [--schedules-dir <dir>] [--fflogs-dir <dir>] [--scenario free-390|m1s] [--horizon-sec 150] [--beam-width 96] [--potion true|false] [--grid] [--grid-suite <default|stress|all>] [--workers <N>] [--setting <key>=<value>] [--json <out.json>] [--markdown <out.md>]
          AEAssist4.Timeline.Validator eval-worker --job <job> --acr-dir <dir> --suite <fast|full|grid-full|stress> [--schedules-dir <dir>] [--fflogs-dir <dir>] [--tuning-json <path>] [--residual-json <path>] [--setting <key>=<value>] [--out <path.json>]
          AEAssist4.Timeline.Validator optimize-acr --job <job> --mode <residual|param> [--acr-dir <dir>] [--schedules-dir <dir>] [--fflogs-dir <dir>] [--workers <N>] [--rounds <N>] [--population <N>] [--seed <N>] [--candidates <path.json>] [--param-spec <path.json>] [--emit-cs <path>] [--setting <key>=<value>] [--json <out.json>] [--markdown <out.md>]
          AEAssist4.Timeline.Validator validate [--level=L1|L2|L3|L4|L5|all] [--encounter <path>] [--job <path>] [--file <path>] [--pack <dir>] [--capabilities <path>] [--acr-dir <dir>] [--profile <name|path>] [--fast] [--json <report.json>]
          AEAssist4.Timeline.Validator replay-encounter --encounter <path> --oracle <path> --cache-dir <dir> [--set training|holdout|confirmation] [--json <report.json>] [--drop-first-cast <actionId>]
          AEAssist4.Timeline.Validator replay-simulator --encounter <path> --oracle <path> --cache-dir <dir> [--set training|holdout|confirmation] [--step-ms <100>] [--json <report.json>] [--drop-first-cast <actionId>]
          AEAssist4.Timeline.Validator generate-encounter [--encounter <id>] [--reports <url|code:fight,...>] [--cache-dir <dir>] [--resample] --out <out.encounter.json> [--id <id>] [--title <title>] [--territory-id <uint>] [--lumina-json <path>] [--lumina-dir <dir>] [--credentials <path>] [--realm global|cn]
          AEAssist4.Timeline.Validator analyze-encounter [--encounter <id>] [--reports <url|code:fight,...>] --cache-dir <dir> [--resample] --out <out.analysis.json> [--id <id>] [--title <title>] [--territory-id <uint>] [--lumina-json <path>] [--lumina-dir <dir>] [--credentials <path>] [--realm global|cn]
          AEAssist4.Timeline.Validator compose-encounter --analysis <in.analysis.json> (--phase-spec <phases.json|phases.cs> | --phase-script <phases.cs>) --out <out.encounter.json> [--emit-phase-json <phases.json>] [--id <id>] [--title <title>] [--territory-id <uint>] [--patch <p>]
          AEAssist4.Timeline.Validator enrich-encounter --combat-log <file|dir> [--encounter <file.encounter.json>] [--json <report.json>] [--write]
          AEAssist4.Timeline.Validator sync-encounter --encounter <file.encounter.json> [--jobs-dir <dir>] [--capabilities <dir>] [--acr-dir <dir>] [--dry-run] [--json <report.json>]
          AEAssist4.Timeline.Validator generate-job --encounter-file <in.encounter.json> --profile <name|path> --out <out.job.json> [--job-casts <casts.json>]
          AEAssist4.Timeline.Validator parse-job --encounter <enc.json> --job <job.json> [--profile <name|path>] [--acr-dir <dir>] [--capabilities <dir>] [--out <plan.json>]
          AEAssist4.Timeline.Validator audit-mechanics --encounter-file <in.encounter.json> --out <report.json>
          AEAssist4.Timeline.Validator inspect --encounter-file <in.encounter.json> [--job-file <in.job.json>] [--profile <name|path>] [--acr-dir <dir>] [--capabilities <dir>] [--out <report.md>]
        """;

    private static async Task<int> Main(string[] args)
    {
        if (args.Length > 0 && !args[0].StartsWith("--", StringComparison.Ordinal))
        {
            return args[0] switch
            {
                "init" => RunInit(args[1..]),
                "deploy" => RunDeploy(args[1..]),
                "studio" => await RunStudioAsync(args[1..]),
                "export-capabilities" => RunExportCapabilities(args[1..]),
                "export-api" => RunExportApi(args[1..]),
                "verify-acr" => RunVerifyAcr(args[1..]),
                "eval-bard" => RunEvalBard(args[1..]),
                "eval-acr" => RunEvalAcr(args[1..]),
                "audit-acr" => RunAuditAcr(args[1..]),
                "eval-worker" => RunEvalWorker(args[1..]),
                "optimize-acr" => RunOptimizeAcr(args[1..]),
                "validate" => RunValidateSubcommand(args[1..]),
                "replay-encounter" => RunReplay(args[1..]),
                "replay-simulator" => RunReplaySimulator(args[1..]),
                "generate-encounter" => await RunGenerateEncounterAsync(args[1..]),
                "analyze-encounter" => await RunAnalyzeEncounterAsync(args[1..]),
                "compose-encounter" => RunComposeEncounter(args[1..]),
                "enrich-encounter" => RunEnrichEncounter(args[1..]),
                "sync-encounter" => RunSyncEncounter(args[1..]),
                "generate-job" => RunGenerateJob(args[1..]),
                "parse-job" => RunParseJob(args[1..]),
                "audit-mechanics" => RunAuditMechanics(args[1..]),
                "inspect" => RunInspect(args[1..]),
                _ => InvalidSubcommand(args[0]),
            };
        }

        return RunValidateMode(args);
    }

    private static int InvalidSubcommand(string subcommand)
    {
        Console.Error.WriteLine($"error: unknown subcommand '{subcommand}'.");
        Console.Error.WriteLine(Usage);
        return 2;
    }

    private static int RunValidateMode(string[] args)
    {
        List<string> files;
        try
        {
            if (!TryCollectFiles(args, out files, out var argumentError))
            {
                Console.Error.WriteLine(argumentError);
                Console.Error.WriteLine(Usage);
                return 2;
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {exception.Message}");
            return 2;
        }

        var failed = 0;
        foreach (var file in files)
        {
            try
            {
                ValidateFile(file);
                Console.WriteLine($"OK   {file}");
            }
            catch (Exception exception) when (exception is JsonException or FormatException or InvalidDataException or IOException or UnauthorizedAccessException)
            {
                failed++;
                Console.WriteLine($"FAIL {file}: {exception.Message}");
            }
        }

        Console.WriteLine($"{files.Count - failed}/{files.Count} valid");
        return failed == 0 ? 0 : 1;
    }

    private static async Task<int> RunGenerateEncounterAsync(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, EncounterSampleBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!opts.TryGetValue("out", out var outPath) || string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("error: generate-encounter requires --out <path>.");
            return 2;
        }

        try
        {
            int? encounterId = opts.TryGetValue("encounter", out var encStr) && int.TryParse(encStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedEnc)
                ? parsedEnc
                : null;
            IReadOnlyList<ReportFightRef> reports = [];
            FflogsSiteRealm? inferredRealm = null;
            if (opts.TryGetValue("reports", out var repStr) && !string.IsNullOrWhiteSpace(repStr))
                (reports, inferredRealm) = FflogsEncounterSampler.ParseReportRefsWithRealm(repStr);

            opts.TryGetValue("cache-dir", out var cacheDir);
            opts.TryGetValue("credentials", out var credPath);
            opts.TryGetValue("config", out var configPath);

            FflogsSiteRealm realm;
            if (opts.TryGetValue("realm", out var rStr) && !string.IsNullOrWhiteSpace(rStr))
            {
                var parsedRealm = TimelineCliConfig.ParseRealm(rStr);
                if (parsedRealm is null)
                {
                    Console.Error.WriteLine($"error: invalid --realm '{rStr}'; expected 'cn' or 'global'.");
                    return 2;
                }
                realm = parsedRealm.Value;
            }
            else if (inferredRealm is { } urlRealm)
            {
                realm = urlRealm;
            }
            else if (TimelineCliConfig.ParseRealm(TimelineCliConfig.Load(configPath).FflogsRealm) is { } cfgRealm)
            {
                realm = cfgRealm;
            }
            else
            {
                realm = FflogsSiteRealm.Global;
            }

            var samplesPerBucket = opts.TryGetValue("samples-per-bucket", out var spbStr) && int.TryParse(spbStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spb)
                ? spb
                : 3;

            var lumina = LuminaLookupAdapter.Empty;
            if (opts.TryGetValue("lumina-json", out var lumJson) && !string.IsNullOrWhiteSpace(lumJson))
                lumina = LuminaLookupAdapter.LoadFromJsonFile(lumJson);
            else if (opts.TryGetValue("lumina-dir", out var lumDir) && !string.IsNullOrWhiteSpace(lumDir))
                lumina = LuminaLookupAdapter.LoadFromDirectory(lumDir);

            var forceResample = opts.TryGetValue("resample", out var resampleVal)
                && !string.Equals(resampleVal, "false", StringComparison.OrdinalIgnoreCase);

            var sampler = new FflogsEncounterSampler();
            var fights = await sampler.SampleAsync(new FflogsEncounterSampleRequest
            {
                EncounterId = encounterId,
                ExplicitReports = reports,
                CacheDir = cacheDir,
                SamplesPerBucket = samplesPerBucket,
                Realm = realm,
                CredentialsPath = credPath,
                CliConfigPath = configPath,
                ForceResample = forceResample,
            });

            var id = opts.TryGetValue("id", out var explicitId) && !string.IsNullOrWhiteSpace(explicitId)
                ? explicitId
                : Path.GetFileNameWithoutExtension(outPath).Replace(".encounter", string.Empty, StringComparison.OrdinalIgnoreCase);

            uint? territoryId = opts.TryGetValue("territory-id", out var tidStr) && uint.TryParse(tidStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid)
                ? tid
                : null;

            var result = MultiLogPhaseAnalyzer.Analyze(fights, lumina, new EncounterAnalysisOptions
            {
                EncounterId = id,
                Title = opts.TryGetValue("title", out var t) ? t : null,
                TerritoryId = territoryId,
                FflogsEncounterId = encounterId,
                Patch = opts.TryGetValue("patch", out var p) ? p : null,
            });

            var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);
            TimelineDocumentValidator.Validate(json, outPath, requireAcrId: false);

            var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            await File.WriteAllTextAsync(outPath, json);

            Console.WriteLine($"OK   generated {outPath} (phases={result.Schedule.PhaseGraph?.Phases.Count ?? 0}, lengthMs={result.Schedule.LengthMs}, unresolved={result.Unresolved.Count})");
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or IOException or HttpRequestException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunAnalyzeEncounterAsync(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, EncounterSampleBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!opts.TryGetValue("out", out var outPath) || string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("error: analyze-encounter requires --out <path>.");
            return 2;
        }

        try
        {
            int? encounterId = opts.TryGetValue("encounter", out var encStr) && int.TryParse(encStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedEnc)
                ? parsedEnc
                : null;

            IReadOnlyList<ReportFightRef> reports = [];
            FflogsSiteRealm? inferredRealm = null;
            if (opts.TryGetValue("reports", out var repStr) && !string.IsNullOrWhiteSpace(repStr))
                (reports, inferredRealm) = FflogsEncounterSampler.ParseReportRefsWithRealm(repStr);

            opts.TryGetValue("cache-dir", out var cacheDir);
            opts.TryGetValue("credentials", out var credPath);
            opts.TryGetValue("config", out var configPath);

            FflogsSiteRealm realm;
            if (opts.TryGetValue("realm", out var rStr) && !string.IsNullOrWhiteSpace(rStr))
            {
                var parsedRealm = TimelineCliConfig.ParseRealm(rStr);
                if (parsedRealm is null)
                {
                    Console.Error.WriteLine($"error: invalid --realm '{rStr}'; expected 'cn' or 'global'.");
                    return 2;
                }
                realm = parsedRealm.Value;
            }
            else if (inferredRealm is { } urlRealm)
            {
                realm = urlRealm;
            }
            else if (TimelineCliConfig.ParseRealm(TimelineCliConfig.Load(configPath).FflogsRealm) is { } cfgRealm)
            {
                realm = cfgRealm;
            }
            else
            {
                realm = FflogsSiteRealm.Global;
            }

            var samplesPerBucket = opts.TryGetValue("samples-per-bucket", out var spbStr) && int.TryParse(spbStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var spb)
                ? spb
                : 3;

            var lumina = LuminaLookupAdapter.Empty;
            if (opts.TryGetValue("lumina-json", out var lumJson) && !string.IsNullOrWhiteSpace(lumJson))
                lumina = LuminaLookupAdapter.LoadFromJsonFile(lumJson);
            else if (opts.TryGetValue("lumina-dir", out var lumDir) && !string.IsNullOrWhiteSpace(lumDir))
                lumina = LuminaLookupAdapter.LoadFromDirectory(lumDir);

            var forceResample = opts.TryGetValue("resample", out var resampleVal)
                && !string.Equals(resampleVal, "false", StringComparison.OrdinalIgnoreCase);

            var sampler = new FflogsEncounterSampler();
            var fights = await sampler.SampleAsync(new FflogsEncounterSampleRequest
            {
                EncounterId = encounterId,
                ExplicitReports = reports,
                CacheDir = cacheDir,
                SamplesPerBucket = samplesPerBucket,
                Realm = realm,
                CredentialsPath = credPath,
                CliConfigPath = configPath,
                ForceResample = forceResample,
            });

            var id = opts.TryGetValue("id", out var explicitId) && !string.IsNullOrWhiteSpace(explicitId)
                ? explicitId
                : Path.GetFileNameWithoutExtension(outPath).Replace(".analysis", string.Empty, StringComparison.OrdinalIgnoreCase);

            uint? territoryId = opts.TryGetValue("territory-id", out var tidStr) && uint.TryParse(tidStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid)
                ? tid
                : null;

            uint? contentId = opts.TryGetValue("content-id", out var cidStr) && uint.TryParse(cidStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var cid)
                ? cid
                : null;

            IReadOnlyDictionary<uint, string>? nameOverrides = null;
            if (opts.TryGetValue("names", out var namesPath) && !string.IsNullOrWhiteSpace(namesPath))
                nameOverrides = EncounterAuthoringJson.LoadNameOverrides(namesPath);

            var analysis = MultiLogPhaseAnalyzer.BuildAnalysis(fights, lumina, new EncounterAnalysisOptions
            {
                EncounterId = id,
                Title = opts.TryGetValue("title", out var t) ? t : null,
                TerritoryId = territoryId,
                ContentId = contentId,
                FflogsEncounterId = encounterId,
                Patch = opts.TryGetValue("patch", out var p) ? p : null,
                NameOverrides = nameOverrides,
            });

            var json = EncounterAuthoringJson.Serialize(analysis);
            var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            await File.WriteAllTextAsync(outPath, json);

            Console.WriteLine(
                $"OK   analyzed {fights.Count} fights -> {outPath} "
                + $"(lengthMs={analysis.LengthMs}, events={analysis.Events.Count}, bosses={analysis.Bosses.Count}, "
                + $"candidates={analysis.Candidates.Count}, unresolved={analysis.Unresolved.Count})");
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or IOException or HttpRequestException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunReplay(string[] args)
    {
        if (!TryParseOptions(args, out var options, out var error)
            || !options.TryGetValue("encounter", out var encounter)
            || !options.TryGetValue("oracle", out var oracle)
            || !options.TryGetValue("cache-dir", out var cache))
        {
            Console.Error.WriteLine(error.Length > 0 ? error : "replay-encounter requires --encounter, --oracle and --cache-dir.");
            return 2;
        }
        try
        {
            var drop = uint.Parse(options.GetValueOrDefault("drop-first-cast", "0"), CultureInfo.InvariantCulture);
            return EncounterReplay.Run(encounter, oracle, cache, options.GetValueOrDefault("json"), drop, options.GetValueOrDefault("set", "training"));
        }
        catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException or JsonException
            or ArgumentException or OverflowException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunReplaySimulator(string[] args)
    {
        if (!TryParseOptions(args, out var options, out var error)
            || !options.TryGetValue("encounter", out var encounter)
            || !options.TryGetValue("oracle", out var oracle)
            || !options.TryGetValue("cache-dir", out var cache))
        {
            Console.Error.WriteLine(error.Length > 0 ? error : "replay-simulator requires --encounter, --oracle and --cache-dir.");
            return 2;
        }
        try
        {
            var drop = uint.Parse(options.GetValueOrDefault("drop-first-cast", "0"), CultureInfo.InvariantCulture);
            var stepMs = long.Parse(options.GetValueOrDefault("step-ms", "100"), CultureInfo.InvariantCulture);
            if (stepMs <= 0 || stepMs > SimulatorReplay.ToleranceMs)
                throw new ArgumentException($"--step-ms must be in 1..{SimulatorReplay.ToleranceMs}.");
            return SimulatorReplay.RunCommand(
                encounter,
                oracle,
                cache,
                options.GetValueOrDefault("json"),
                drop,
                options.GetValueOrDefault("set", "training"),
                stepMs);
        }
        catch (Exception ex) when (ex is IOException or FormatException or InvalidOperationException or JsonException
            or ArgumentException or OverflowException or KeyNotFoundException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunComposeEncounter(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!opts.TryGetValue("analysis", out var analysisPath) || string.IsNullOrWhiteSpace(analysisPath)
            || !opts.TryGetValue("out", out var outPath) || string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("error: compose-encounter requires --analysis, (--phase-spec | --phase-script), and --out.");
            return 2;
        }

        var hasSpec = opts.TryGetValue("phase-spec", out var specPath) && !string.IsNullOrWhiteSpace(specPath);
        var hasScript = opts.TryGetValue("phase-script", out var scriptPath) && !string.IsNullOrWhiteSpace(scriptPath);
        if (hasSpec && hasScript)
        {
            Console.Error.WriteLine("error: compose-encounter cannot specify both --phase-spec and --phase-script.");
            return 2;
        }

        if (!hasSpec && !hasScript)
        {
            Console.Error.WriteLine("error: compose-encounter requires --phase-spec <phases.json|phases.cs> or --phase-script <phases.cs>.");
            return 2;
        }

        try
        {
            var analysis = EncounterAuthoringJson.Deserialize<EncounterAnalysisDocument>(File.ReadAllText(analysisPath));
            var useScript = hasScript || specPath!.EndsWith(".cs", StringComparison.OrdinalIgnoreCase);
            var spec = useScript
                ? PhaseSpecScriptCompiler.CompileAndBuild(hasScript ? scriptPath! : specPath!)
                : EncounterAuthoringJson.Deserialize<EncounterPhaseSpecDocument>(File.ReadAllText(specPath!));

            if (opts.TryGetValue("emit-phase-json", out var emitPhaseJsonPath) && !string.IsNullOrWhiteSpace(emitPhaseJsonPath))
            {
                var emitDir = Path.GetDirectoryName(Path.GetFullPath(emitPhaseJsonPath));
                if (!string.IsNullOrEmpty(emitDir))
                    Directory.CreateDirectory(emitDir);
                File.WriteAllText(emitPhaseJsonPath, EncounterAuthoringJson.Serialize(spec));
            }

            uint? territoryOverride = opts.TryGetValue("territory-id", out var tidStr) && uint.TryParse(tidStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var tid)
                ? tid
                : null;

            var options = new EncounterAnalysisOptions
            {
                EncounterId = opts.TryGetValue("id", out var id) && !string.IsNullOrWhiteSpace(id) ? id : analysis.EncounterId,
                Title = opts.TryGetValue("title", out var title) && !string.IsNullOrWhiteSpace(title) ? title : analysis.Title,
                TerritoryId = territoryOverride ?? analysis.TerritoryId,
                ContentId = analysis.ContentId,
                FflogsEncounterId = analysis.FflogsEncounterId,
                ZoneId = analysis.ZoneId,
                Patch = opts.TryGetValue("patch", out var patch) && !string.IsNullOrWhiteSpace(patch) ? patch : analysis.Patch,
                StableTimeStdDevMs = analysis.StableTimeStdDevMs,
                DivergentTimeStdDevMs = analysis.DivergentTimeStdDevMs,
            };

            var result = MultiLogPhaseAnalyzer.ComposeFromSpec(analysis, spec, options);
            var json = MultiLogPhaseAnalyzer.SerializeEncounterJson(result);

            var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            File.WriteAllText(outPath, json);

            var (l1Findings, context) = TimelineL1Validator.Validate(json, outPath, null, null);
            var l2Findings = context.Schedule is not null ? TimelineL2Validator.Validate(context, null).Findings : [];
            var findings = l1Findings.Concat(l2Findings).ToList();
            foreach (var finding in findings)
                Console.WriteLine($"{(finding.Severity == ValidationSeverity.Error ? "FAIL" : "WARN")} {finding.Code}: {finding.Message}{(finding.Location is null ? string.Empty : " @ " + finding.Location)}");

            var errors = findings.Count(static f => f.Severity == ValidationSeverity.Error);
            IReadOnlyList<TimelinePhase> phases = result.Schedule.PhaseGraph?.Phases ?? [];
            Console.WriteLine(
                $"{(errors == 0 ? "OK  " : "FAIL")} composed {outPath} "
                + $"(phases={phases.Count}, events={phases.Sum(static phase => phase.Events.Count)}, "
                + $"lengthMs={result.Schedule.LengthMs}, warnings={findings.Count - errors}, unresolved={result.Unresolved.Count})");
            return errors == 0 ? 0 : 1;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or IOException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunEnrichEncounter(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, EnrichEncounterBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!opts.TryGetValue("combat-log", out var combatLogPath) || string.IsNullOrWhiteSpace(combatLogPath))
        {
            Console.Error.WriteLine("error: enrich-encounter requires --combat-log <file|dir>.");
            return 2;
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);
        opts.TryGetValue("json", out var jsonPath);
        var write = opts.TryGetValue("write", out var writeVal)
            && !string.Equals(writeVal, "false", StringComparison.OrdinalIgnoreCase);

        if (write && string.IsNullOrWhiteSpace(encPath))
        {
            Console.Error.WriteLine("error: enrich-encounter --write requires --encounter <file.encounter.json>.");
            return 2;
        }

        try
        {
            var (exitCode, report) = EnrichEncounterCommand.Run(new EnrichEncounterOptions
            {
                CombatLogPath = combatLogPath,
                EncounterPath = encPath,
                JsonReportPath = jsonPath,
                Write = write,
            });

            Console.WriteLine($"OK   {report.Summary}");
            if (report.InitialWeatherIds.Count > 0)
                Console.WriteLine($"     initialWeatherIds=[{string.Join(", ", report.InitialWeatherIds)}]");
            foreach (var edge in report.SuggestedWeatherEdges)
            {
                var status = edge.AlreadyPresentInEncounter ? "present" : "suggested";
                Console.WriteLine($"     weather-edge [{status}] {edge.FromPhaseId} -> {edge.ToPhaseId} weatherId={edge.WeatherId} ({edge.SupportCount}/{edge.TotalTransitions}, delta={edge.MedianDeltaFromTransitionMs}ms)");
            }
            foreach (var target in report.ObservedTargets)
            {
                var match = report.EncounterPath is null
                    ? "observed"
                    : target.PresentInEncounter ? "matched" : "missing";
                Console.WriteLine($"     target [{match}] dataId={target.DataId} bnpcNameId={target.BnpcNameId?.ToString(CultureInfo.InvariantCulture) ?? "-"} name={target.Name ?? "?"} fights={target.FightCount} firstSeen={target.MedianFirstSeenMs}ms phases=[{string.Join(",", target.Phases)}]");
            }

            return exitCode;
        }
        catch (Exception ex) when (ex is FormatException or InvalidOperationException or IOException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunSyncEncounter(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, SyncEncounterBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);

        if (string.IsNullOrWhiteSpace(encPath))
        {
            Console.Error.WriteLine("error: sync-encounter requires --encounter <file.encounter.json>.");
            return 2;
        }

        if (!File.Exists(encPath))
        {
            Console.Error.WriteLine($"error: encounter file not found: {encPath}");
            return 2;
        }

        opts.TryGetValue("jobs-dir", out var jobsDir);
        if (!string.IsNullOrWhiteSpace(jobsDir) && !Directory.Exists(jobsDir))
        {
            Console.Error.WriteLine($"error: jobs directory not found: {jobsDir}");
            return 2;
        }

        opts.TryGetValue("capabilities", out var capabilitiesPath);
        opts.TryGetValue("acr-dir", out var acrDir);
        opts.TryGetValue("json", out var jsonPath);
        var dryRun = opts.TryGetValue("dry-run", out var dryRunVal)
            && !string.Equals(dryRunVal, "false", StringComparison.OrdinalIgnoreCase);

        try
        {
            var (exitCode, report) = SyncEncounterCommand.Run(new SyncEncounterOptions
            {
                EncounterPath = encPath,
                JobsDirectory = jobsDir,
                CapabilitiesPath = capabilitiesPath,
                AcrDirectory = acrDir,
                DryRun = dryRun,
                JsonReportPath = jsonPath,
            });

            if (report is not null)
            {
                foreach (var diag in report.EncounterDiagnostics)
                {
                    var prefix = diag.Severity == "error" ? "ERR " : "WARN";
                    Console.WriteLine($"{prefix} [{diag.Level}/{diag.Code}] {diag.Message}{(diag.Location is null ? string.Empty : $" ({diag.Location})")}");
                }

                foreach (var job in report.Jobs)
                {
                    var tag = job.Outcome switch
                    {
                        SyncJobOutcome.AlreadyUpToDate => "OK  ",
                        SyncJobOutcome.Updated => job.WrittenToDisk ? "UPD " : "DRY ",
                        _ => "FAIL",
                    };
                    Console.WriteLine($"{tag} {job.JobPath} ({job.AcrId ?? "<unknown>"}) outcome={job.Outcome}");
                    foreach (var e in job.Errors)
                        Console.WriteLine($"  ERR  [{e.Level}/{e.Code}] {e.Message}{(e.Location is null ? string.Empty : $" ({e.Location})")}");
                    foreach (var w in job.Warnings)
                        Console.WriteLine($"  WARN [{w.Level}/{w.Code}] {w.Message}{(w.Location is null ? string.Empty : $" ({w.Location})")}");
                }

                Console.WriteLine(report.Summary);
            }

            return exitCode;
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or FormatException or InvalidOperationException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static readonly JsonSerializerOptions AuditJsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static int RunAuditMechanics(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err)
            || !opts.TryGetValue("encounter-file", out var encounter) || string.IsNullOrWhiteSpace(encounter)
            || !opts.TryGetValue("out", out var output) || string.IsNullOrWhiteSpace(output))
        {
            Console.Error.WriteLine(err.Length > 0 ? err : "Expected --encounter-file and --out.");
            return 2;
        }
        try
        {
            var path = Path.GetFullPath(output);
            if (string.Equals(Path.GetFullPath(encounter), path, StringComparison.OrdinalIgnoreCase))
                throw new FormatException("Output must not overwrite an input.");
            using var doc = JsonDocument.Parse(File.ReadAllText(encounter));
            var root = doc.RootElement;
            TimelineDocumentValidator.Validate(root, encounter, requireAcrId: false);
            if (!root.TryGetProperty("id", out var id) || string.IsNullOrWhiteSpace(id.GetString())
                || !root.TryGetProperty("schedule", out var scheduleElement))
                throw new FormatException("Expected an encounter with id and schedule.");
            var schedule = TimelineScheduleReader.Read(scheduleElement, encounter);
            var json = JsonSerializer.Serialize(MechanicBinding.Audit(schedule), AuditJsonOptions);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, json);
            Console.WriteLine($"OK   {output}");
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or IOException or JsonException or InvalidOperationException or ArgumentException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunGenerateJob(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter-file", out var encFile);
        if (string.IsNullOrWhiteSpace(encFile))
            opts.TryGetValue("encounter", out encFile);

        if (string.IsNullOrWhiteSpace(encFile)
            || !opts.TryGetValue("profile", out var profileName) || string.IsNullOrWhiteSpace(profileName)
            || !opts.TryGetValue("out", out var outPath) || string.IsNullOrWhiteSpace(outPath))
        {
            Console.Error.WriteLine("error: generate-job requires --encounter-file, --profile, and --out.");
            return 2;
        }

        try
        {
            var encounterJson = File.ReadAllText(encFile);
            var profile = JobProfileLoader.Load(profileName);

            IReadOnlyList<long>? observedBursts = null;
            if (opts.TryGetValue("job-casts", out var castsPath) && !string.IsNullOrWhiteSpace(castsPath))
            {
                using var castsDoc = JsonDocument.Parse(File.ReadAllText(castsPath));
                if (castsDoc.RootElement.ValueKind == JsonValueKind.Array)
                    observedBursts = castsDoc.RootElement.EnumerateArray().Select(static e => e.GetInt64()).ToArray();
            }

            opts.TryGetValue("scripts-subdir", out var scriptsSubdir);

            var (finalDoc, writtenFiles) = JobTimelineGenerator.GenerateFiles(
                encounterJson,
                profile,
                outPath,
                new JobGenerationOptions
                {
                    ObservedBurstCastMs = observedBursts,
                    ScriptsSubdir = scriptsSubdir,
                },
                encFile);

            Console.WriteLine($"OK   generated {outPath} (acrId={finalDoc.AcrId}, scripts={finalDoc.Scripts.Count}, files={writtenFiles.Count})");
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or FileNotFoundException or IOException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunParseJob(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);

        opts.TryGetValue("job", out var jobPath);
        if (string.IsNullOrWhiteSpace(jobPath))
            opts.TryGetValue("job-file", out jobPath);

        if (string.IsNullOrWhiteSpace(encPath) || string.IsNullOrWhiteSpace(jobPath))
        {
            Console.Error.WriteLine("error: parse-job requires --encounter <enc.json> and --job <job.json>.");
            return 2;
        }

        if (!File.Exists(encPath))
        {
            Console.Error.WriteLine($"error: encounter file not found: {encPath}");
            return 2;
        }

        if (!File.Exists(jobPath))
        {
            Console.Error.WriteLine($"error: job file not found: {jobPath}");
            return 2;
        }

        opts.TryGetValue("profile", out var profileName);
        opts.TryGetValue("acr-dir", out var acrDir);
        opts.TryGetValue("capabilities", out var capDir);
        opts.TryGetValue("out", out var outPath);

        string? cacheDir = null;
        CompiledTimelineScript? compiled = null;
        try
        {
            var encounterJson = File.ReadAllText(encPath);
            var jobJson = File.ReadAllText(jobPath);
            JobProfileDocument? profile = !string.IsNullOrWhiteSpace(profileName)
                ? JobProfileLoader.Load(profileName)
                : null;

            var findings = new List<ValidationFinding>();
            var (l1Findings, context) = TimelineL1Validator.Validate(encounterJson, encPath, jobJson, jobPath);
            findings.AddRange(l1Findings);

            if (context.JobRoot is not null && context.ResolvedScriptSources.Count > 0)
            {
                cacheDir = Path.Combine(Path.GetTempPath(), "ae-parse-job-" + Guid.NewGuid().ToString("N"));
                context = TimelineValidatorRunner.CompileAndExtractContext(context, cacheDir, compiledOverride: null);
                compiled = context.CompiledScript;
            }

            TimelinePublication? publication = null;
            if (context.Schedule is not null || context.JobRoot is not null)
            {
                var (l2Findings, lowered) = TimelineL2Validator.Validate(context, jobPath);
                publication = lowered;
                findings.AddRange(l2Findings);
            }

            AcrCapabilityManifest? manifest = null;
            IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null;
            if (!string.IsNullOrWhiteSpace(context.AcrId))
            {
                (manifest, commandSpecs) = TimelineValidatorRunner.ResolveCapabilitiesAndSpecs(context.AcrId!, capDir, acrDir);
                var explicitCapRequested = !string.IsNullOrWhiteSpace(capDir) || !string.IsNullOrWhiteSpace(acrDir);
                if (manifest is not null || explicitCapRequested)
                {
                    var l3Findings = TimelineL3Validator.Validate(context, publication, manifest, profile, jobPath, commandSpecs);
                    findings.AddRange(l3Findings);
                }
            }

            var diagnostics = findings
                .Select(static f => new ParseJobDiagnosticProjection(
                    f.Level.ToString(),
                    f.Severity.ToString().ToLowerInvariant(),
                    f.Code,
                    f.Message,
                    f.Location))
                .ToArray();

            var hasErrors = findings.Any(static f => f.Severity == ValidationSeverity.Error);
            JobPlanProjection? projection = null;
            if (context.JobPlan is { } jobPlan)
            {
                var declaredHash = context.JobRoot is { } jr && jr.TryGetProperty("encounterHash", out var hEl) && hEl.ValueKind == JsonValueKind.String
                    ? hEl.GetString()
                    : null;
                projection = JobPlanProjector.Project(
                    context.Schedule,
                    jobPlan,
                    manifest,
                    profile,
                    compiled,
                    context.EncounterId,
                    context.Schedule is not null ? TimelineScheduleHash.Of(context.Schedule) : declaredHash,
                    context.AcrId,
                    context.PositionalScriptPlan);
            }

            var ok = !hasErrors && projection is not null;
            var payload = new ParseJobOutputDocument(ok, projection, diagnostics);
            var json = JobPlanProjectionSerializer.SerializeOutput(payload);

            if (!string.IsNullOrWhiteSpace(outPath))
            {
                var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(outDir))
                    Directory.CreateDirectory(outDir);
                File.WriteAllText(outPath, json);
            }

            Console.WriteLine(json);
            return ok ? 0 : 1;
        }
        catch (Exception ex) when (ex is FormatException or FileNotFoundException or DirectoryNotFoundException or IOException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return ex is FileNotFoundException or DirectoryNotFoundException ? 2 : 1;
        }
        finally
        {
            compiled?.Dispose();
            if (cacheDir is not null && Directory.Exists(cacheDir))
            {
                try { Directory.Delete(cacheDir, recursive: true); }
                catch { }
            }
        }
    }

    private static int RunInspect(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter-file", out var encFile);
        if (string.IsNullOrWhiteSpace(encFile))
            opts.TryGetValue("encounter", out encFile);

        if (string.IsNullOrWhiteSpace(encFile))
        {
            Console.Error.WriteLine("error: inspect requires --encounter-file.");
            return 2;
        }

        try
        {
            var encJson = File.ReadAllText(encFile);
            using var encDoc = JsonDocument.Parse(encJson);
            TimelineDocumentValidator.Validate(encDoc.RootElement, encFile, requireAcrId: false);
            var schedule = TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encFile);
            var encId = encDoc.RootElement.TryGetProperty("id", out var idEl) && idEl.ValueKind == JsonValueKind.String
                ? idEl.GetString()
                : Path.GetFileNameWithoutExtension(encFile);

            opts.TryGetValue("job-file", out var jobFile);
            if (string.IsNullOrWhiteSpace(jobFile))
                opts.TryGetValue("job", out jobFile);

            JobTimelineDocument? job = null;
            if (!string.IsNullOrWhiteSpace(jobFile))
            {
                var jobJson = File.ReadAllText(jobFile);
                TimelineDocumentValidator.Validate(
                    jobJson,
                    jobFile,
                    requireAcrId: true,
                    encounterHasPhaseGraph: schedule.PhaseGraph is not null);
                job = JobTimelineSerializer.Deserialize(jobJson);
            }

            JobProfileDocument? profile = null;
            if (opts.TryGetValue("profile", out var profileName) && !string.IsNullOrWhiteSpace(profileName))
                profile = JobProfileLoader.Load(profileName);

            opts.TryGetValue("acr-dir", out var acrDir);
            opts.TryGetValue("capabilities", out var capDir);
            AcrCapabilityManifest? manifest = job is not null && !string.IsNullOrWhiteSpace(job.AcrId)
                ? TimelineValidatorRunner.ResolveCapabilitiesAndSpecs(job.AcrId, capDir, acrDir).Manifest
                : null;

            opts.TryGetValue("lang", out var inspectLang);
            var markdown = TimelineInspector.Inspect(
                schedule,
                job,
                profile,
                encId,
                jobFilePath: jobFile,
                compiledPlan: null,
                manifest: manifest,
                lang: inspectLang);
            if (opts.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
            {
                var outDir = Path.GetDirectoryName(Path.GetFullPath(outPath));
                if (!string.IsNullOrEmpty(outDir))
                    Directory.CreateDirectory(outDir);
                File.WriteAllText(outPath, markdown);
            }

            Console.Write(markdown);
            return 0;
        }
        catch (Exception ex) when (ex is FormatException or FileNotFoundException or IOException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunExportCapabilities(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("out-dir", out var outDir);
        opts.TryGetValue("out", out var outFile);
        opts.TryGetValue("acr", out var acrFilter);

        if (string.IsNullOrWhiteSpace(outDir) && string.IsNullOrWhiteSpace(outFile))
        {
            Console.Error.WriteLine("error: export-capabilities requires --out-dir <dir> or --out <file>.");
            return 2;
        }

        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (acrDir is null)
        {
            Console.Error.WriteLine($"error: ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
            return 2;
        }

        try
        {
            var exported = CapabilitiesCommand.ExportFromAcrDirectory(
                acrDir,
                acrFilter,
                static msg => Console.Error.WriteLine($"WARN {msg}"));

            if (exported.Count == 0)
            {
                Console.Error.WriteLine($"error: no ACR rotations exported from '{acrDir}'.");
                return 1;
            }

            if (!string.IsNullOrWhiteSpace(outFile))
            {
                if (exported.Count > 1)
                {
                    Console.Error.WriteLine($"error: --out <file> matched {exported.Count} rotations; specify --acr <acrId|folder> or use --out-dir.");
                    return 2;
                }

                var dir = Path.GetDirectoryName(Path.GetFullPath(outFile));
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                var json = CapabilitiesCommand.SerializeManifest(exported[0].Manifest);
                File.WriteAllText(outFile, json);
                Console.WriteLine($"OK   exported {exported[0].Manifest.AcrId} -> {outFile}");
                return 0;
            }

            Directory.CreateDirectory(outDir!);
            foreach (var item in exported)
            {
                var fileName = $"acr-capabilities.{item.Manifest.AcrId}.json";
                var path = Path.Combine(outDir!, fileName);
                File.WriteAllText(path, CapabilitiesCommand.SerializeManifest(item.Manifest));
                Console.WriteLine(
                    $"OK   {item.Manifest.AcrId} -> {path} " +
                    $"(actions={item.Manifest.ActionKeys.Count}, commands={item.Manifest.CommandNames.Count}, " +
                    $"mutations={item.Manifest.MutationKeys.Count}, gauge={item.Manifest.JobGaugeFields.Count})");
            }

            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunExportApi(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("acr", out var acrFilter);
        opts.TryGetValue("out-dir", out var explicitOutDir);

        var acrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (acrDir is null)
        {
            Console.Error.WriteLine($"error: ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
            return 2;
        }

        try
        {
            var exported = CapabilitiesCommand.ExportFromAcrDirectory(
                acrDir,
                acrFilter,
                static msg => Console.Error.WriteLine($"WARN {msg}"));

            if (exported.Count == 0)
            {
                Console.Error.WriteLine($"error: no ACR rotations exported from '{acrDir}'.");
                return 1;
            }

            // BaseClassAI 为基础职业包：项目声明 GenerateTimelineApiDocs=false，且发布洁净门禁禁止其目录出现
            // timeline-api.*；未显式指定 --out-dir 时跳过该目录的 API 文档写出（export-capabilities 仍可导出其能力清单）。
            var apiExported = exported
                .Where(e => !string.IsNullOrWhiteSpace(explicitOutDir)
                    || !string.Equals(e.FolderName, "BaseClassAI", StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (apiExported.Count == 0)
            {
                Console.Error.WriteLine("error: BaseClassAI API export requires --out-dir.");
                return 1;
            }

            var utf8NoBom = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
            var multipleFolders = apiExported.Select(static e => e.FolderName).Distinct(StringComparer.OrdinalIgnoreCase).Count() > 1;
            foreach (var item in apiExported)
            {
                var doc = item.ApiDocument ?? throw new InvalidOperationException($"Missing API document for '{item.Identity}'.");
                var targetDir = string.IsNullOrWhiteSpace(explicitOutDir)
                    ? item.FolderPath
                    : (multipleFolders ? Path.Combine(Path.GetFullPath(explicitOutDir), item.FolderName) : Path.GetFullPath(explicitOutDir));
                Directory.CreateDirectory(targetDir);

                var fileStem = item.IsPrimaryRotation ? "timeline-api" : $"timeline-api.{Uri.EscapeDataString(doc.RotationId)}";
                var mdPath = Path.Combine(targetDir, fileStem + ".md");
                var jsonPath = Path.Combine(targetDir, fileStem + ".json");
                WriteIfChanged(mdPath, doc.ToMarkdown(), utf8NoBom);
                WriteIfChanged(jsonPath, doc.ToJson(), utf8NoBom);

                Console.WriteLine(
                    $"OK   {doc.RotationId} -> {mdPath} & {jsonPath} " +
                    $"(commands={doc.Commands.Count}, facts={doc.Facts.Count}, mutations={doc.Mutations.Count}, gauge={doc.JobGaugeFields.Count})");
            }

            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static void WriteIfChanged(string path, string content, System.Text.Encoding encoding)
    {
        if (File.Exists(path) && string.Equals(File.ReadAllText(path, encoding), content, StringComparison.Ordinal))
            return;
        File.WriteAllText(path, content, encoding);
    }

    private static int RunVerifyAcr(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("acr", out var acrFilter);
        opts.TryGetValue("export-capabilities", out var exportCaps);
        opts.TryGetValue("json", out var jsonPath);

        var durationSec = 30;
        if (opts.TryGetValue("duration-sec", out var durStr) && !string.IsNullOrWhiteSpace(durStr))
        {
            if (!int.TryParse(durStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out durationSec) || durationSec <= 0)
            {
                Console.Error.WriteLine($"error: invalid --duration-sec '{durStr}'; expected a positive integer.");
                return 2;
            }
        }

        try
        {
            var (exitCode, report) = VerifyAcrCommand.Run(
                explicitAcrDir,
                acrFilter,
                durationSec,
                exportCaps,
                jsonPath);

            if (report is not null)
            {
                foreach (var entry in report.Results)
                {
                    var status = entry.Passed ? "OK  " : "FAIL";
                    var idText = entry.RotationId ?? "<none>";
                    Console.WriteLine(
                        $"{status} {entry.FolderName} ({idText}) mode={entry.SmokeMode} " +
                        $"actions={entry.ActionCatalogCount} commands={entry.CommandCount} " +
                        $"mutations={entry.MutationCount} hotkeys={entry.HotkeyCount} " +
                        $"casts={entry.Casts} warnings={entry.Warnings.Count}");
                    foreach (var w in entry.Warnings)
                        Console.WriteLine($"  WARN {w}");
                    foreach (var e in entry.Errors)
                        Console.WriteLine($"  ERR  {e}");
                    if (entry.CapabilitiesExportPath is not null)
                        Console.WriteLine($"  CAP  {entry.CapabilitiesExportPath}");
                }

                foreach (var topErr in report.Errors)
                    Console.WriteLine($"ERR  {topErr}");

                Console.WriteLine(report.Summary);
            }

            return exitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunEvalBard(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, EvalBardBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("schedules-dir", out var schedulesDir);
        opts.TryGetValue("fflogs-dir", out var fflogsDir);
        opts.TryGetValue("json", out var jsonPath);
        opts.TryGetValue("markdown", out var markdownPath);
        opts.TryGetValue("compare", out var comparePath);
        var tag = opts.TryGetValue("tag", out var t) && !string.IsNullOrWhiteSpace(t) ? t : "current";
        var failBelowBaseline = opts.ContainsKey("fail-below-baseline");

        var seeds = new List<ulong>();
        if (opts.TryGetValue("seeds", out var seedsStr) && !string.IsNullOrWhiteSpace(seedsStr))
        {
            foreach (var part in seedsStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!ulong.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed) || seed == 0)
                {
                    Console.Error.WriteLine($"error: invalid seed '{part}' in --seeds; expected positive integers.");
                    return 2;
                }

                seeds.Add(seed);
            }
        }
        else
        {
            seeds.AddRange([1UL, 2UL, 3UL, 4UL, 5UL]);
        }

        HashSet<string>? scenarioFilter = null;
        if (opts.TryGetValue("scenarios", out var scenariosStr) && !string.IsNullOrWhiteSpace(scenariosStr))
        {
            scenarioFilter = new HashSet<string>(
                scenariosStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var (exitCode, _) = EvalBardCommand.Run(
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                seeds,
                scenarioFilter,
                tag,
                jsonPath,
                markdownPath,
                comparePath,
                failBelowBaseline);
            return exitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunEvalAcr(string[] args)
    {
        var multiOptions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!TryParseOptions(args, out var opts, out var err, EvalBardBooleanFlags, multiOptions))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!TryParseSettingOverrides(multiOptions, out var settingOverrides, out var settingErr))
        {
            Console.Error.WriteLine(settingErr);
            return 2;
        }

        if (!opts.TryGetValue("job", out var jobKey) || string.IsNullOrWhiteSpace(jobKey))
        {
            Console.Error.WriteLine("error: missing required --job <mch|pct|war|whm|bard>.");
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("schedules-dir", out var schedulesDir);
        opts.TryGetValue("json", out var jsonPath);
        opts.TryGetValue("markdown", out var markdownPath);
        opts.TryGetValue("compare", out var comparePath);
        opts.TryGetValue("tape-dir", out var tapeDir);
        var tag = opts.TryGetValue("tag", out var t) && !string.IsNullOrWhiteSpace(t) ? t : "current";
        var failBelowBaseline = opts.ContainsKey("fail-below-baseline");

        var seeds = new List<ulong>();
        if (opts.TryGetValue("seeds", out var seedsStr) && !string.IsNullOrWhiteSpace(seedsStr))
        {
            foreach (var part in seedsStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!ulong.TryParse(part, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed) || seed == 0)
                {
                    Console.Error.WriteLine($"error: invalid seed '{part}' in --seeds; expected positive integers.");
                    return 2;
                }

                seeds.Add(seed);
            }
        }
        else
        {
            seeds.AddRange([1UL, 2UL, 3UL]);
        }

        HashSet<string>? scenarioFilter = null;
        if (opts.TryGetValue("scenarios", out var scenariosStr) && !string.IsNullOrWhiteSpace(scenariosStr))
        {
            scenarioFilter = new HashSet<string>(
                scenariosStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
        }

        var suite = opts.TryGetValue("suite", out var suiteStr) && !string.IsNullOrWhiteSpace(suiteStr)
            ? suiteStr
            : "default";

        var workers = 1;
        if (opts.TryGetValue("workers", out var workersStr) && !string.IsNullOrWhiteSpace(workersStr)
            && (!int.TryParse(workersStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out workers) || workers <= 0))
        {
            Console.Error.WriteLine($"error: invalid --workers '{workersStr}'; expected a positive integer.");
            return 2;
        }

        try
        {
            var (exitCode, _) = EvalAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                seeds,
                scenarioFilter,
                tag,
                jsonPath,
                markdownPath,
                comparePath,
                failBelowBaseline,
                settingOverrides,
                workers,
                suite: suite,
                tapeDir: tapeDir);
            return exitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunAuditAcr(string[] args)
    {
        var multiOptions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!TryParseOptions(args, out var opts, out var err, AuditAcrBooleanFlags, multiOptions))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!TryParseSettingOverrides(multiOptions, out var settingOverrides, out var settingErr))
        {
            Console.Error.WriteLine(settingErr);
            return 2;
        }

        if (!opts.TryGetValue("job", out var jobKey) || string.IsNullOrWhiteSpace(jobKey))
        {
            Console.Error.WriteLine("error: missing required --job <job>.");
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("schedules-dir", out var schedulesDir);
        opts.TryGetValue("fflogs-dir", out var fflogsDir);
        opts.TryGetValue("json", out var jsonPath);
        opts.TryGetValue("markdown", out var markdownPath);

        var scenario = opts.TryGetValue("scenario", out var sc) && !string.IsNullOrWhiteSpace(sc)
            ? sc
            : "free-390";

        var horizonSec = 150;
        if (opts.TryGetValue("horizon-sec", out var hStr) && !string.IsNullOrWhiteSpace(hStr)
            && (!int.TryParse(hStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out horizonSec) || horizonSec <= 0))
        {
            Console.Error.WriteLine($"error: invalid --horizon-sec '{hStr}'; expected a positive integer.");
            return 2;
        }

        var beamWidth = 96;
        if (opts.TryGetValue("beam-width", out var bStr) && !string.IsNullOrWhiteSpace(bStr)
            && (!int.TryParse(bStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out beamWidth) || beamWidth <= 0))
        {
            Console.Error.WriteLine($"error: invalid --beam-width '{bStr}'; expected a positive integer.");
            return 2;
        }

        var potionEnabled = true;
        if (opts.TryGetValue("potion", out var pStr) && !string.IsNullOrWhiteSpace(pStr)
            && !bool.TryParse(pStr, out potionEnabled))
        {
            Console.Error.WriteLine($"error: invalid --potion '{pStr}'; expected true or false.");
            return 2;
        }

        var runGrid = opts.ContainsKey("grid");
        var skipOracle = opts.ContainsKey("skip-oracle");
        var gridSuite = opts.TryGetValue("grid-suite", out var gridSuiteStr) && !string.IsNullOrWhiteSpace(gridSuiteStr)
            ? gridSuiteStr
            : "default";

        var workers = 1;
        if (opts.TryGetValue("workers", out var workersStr) && !string.IsNullOrWhiteSpace(workersStr)
            && (!int.TryParse(workersStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out workers) || workers <= 0))
        {
            Console.Error.WriteLine($"error: invalid --workers '{workersStr}'; expected a positive integer.");
            return 2;
        }

        HashSet<string>? gridCellFilter = null;
        if (opts.TryGetValue("grid-cells", out var cellsStr) && !string.IsNullOrWhiteSpace(cellsStr))
        {
            gridCellFilter = new HashSet<string>(
                cellsStr.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
                StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            var (exitCode, _) = AuditAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                scenario,
                horizonSec,
                beamWidth,
                potionEnabled,
                runGrid,
                jsonPath,
                markdownPath,
                settingOverrides,
                workers,
                gridCellFilter,
                skipOracle,
                gridSuite: gridSuite);
            return exitCode;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunEvalWorker(string[] args)
    {
        var multiOptions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!TryParseOptions(args, out var opts, out var err, null, multiOptions))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!TryParseSettingOverrides(multiOptions, out var settingOverrides, out var settingErr))
        {
            Console.Error.WriteLine(settingErr);
            return 2;
        }

        if (!opts.TryGetValue("job", out var jobKey) || string.IsNullOrWhiteSpace(jobKey))
        {
            Console.Error.WriteLine("error: eval-worker requires --job <job>.");
            return 2;
        }

        var suite = opts.TryGetValue("suite", out var suiteStr) && !string.IsNullOrWhiteSpace(suiteStr) ? suiteStr : "fast";
        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("schedules-dir", out var schedulesDir);
        opts.TryGetValue("fflogs-dir", out var fflogsDir);
        opts.TryGetValue("tuning-json", out var tuningJsonPath);
        opts.TryGetValue("residual-json", out var residualJsonPath);
        opts.TryGetValue("out", out var outPath);
        if (string.IsNullOrWhiteSpace(outPath))
            opts.TryGetValue("json", out outPath);

        try
        {
            var (exitCode, _) = EvalWorkerCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                suite,
                tuningJsonPath,
                residualJsonPath,
                outPath,
                settingOverrides);
            return exitCode;
        }
        catch (FileNotFoundException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunOptimizeAcr(string[] args)
    {
        var multiOptions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        if (!TryParseOptions(args, out var opts, out var err, null, multiOptions))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        if (!TryParseSettingOverrides(multiOptions, out var settingOverrides, out var settingErr))
        {
            Console.Error.WriteLine(settingErr);
            return 2;
        }

        if (!opts.TryGetValue("job", out var jobKey) || string.IsNullOrWhiteSpace(jobKey))
        {
            Console.Error.WriteLine("error: optimize-acr requires --job <job>.");
            return 2;
        }

        if (!opts.TryGetValue("mode", out var mode) || string.IsNullOrWhiteSpace(mode))
        {
            Console.Error.WriteLine("error: optimize-acr requires --mode <residual|param>.");
            return 2;
        }

        opts.TryGetValue("acr-dir", out var explicitAcrDir);
        opts.TryGetValue("schedules-dir", out var schedulesDir);
        opts.TryGetValue("fflogs-dir", out var fflogsDir);
        opts.TryGetValue("candidates", out var candidatesPath);
        opts.TryGetValue("param-spec", out var paramSpecPath);
        opts.TryGetValue("emit-cs", out var emitCsPath);
        opts.TryGetValue("json", out var jsonPath);
        opts.TryGetValue("markdown", out var markdownPath);

        var workers = 4;
        if (opts.TryGetValue("workers", out var wStr) && !string.IsNullOrWhiteSpace(wStr)
            && (!int.TryParse(wStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out workers) || workers <= 0))
        {
            Console.Error.WriteLine($"error: invalid --workers '{wStr}'; expected a positive integer.");
            return 2;
        }

        var rounds = 6;
        if (opts.TryGetValue("rounds", out var rStr) && !string.IsNullOrWhiteSpace(rStr)
            && (!int.TryParse(rStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out rounds) || rounds <= 0))
        {
            Console.Error.WriteLine($"error: invalid --rounds '{rStr}'; expected a positive integer.");
            return 2;
        }

        var population = 8;
        if (opts.TryGetValue("population", out var popStr) && !string.IsNullOrWhiteSpace(popStr)
            && (!int.TryParse(popStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out population) || population <= 0))
        {
            Console.Error.WriteLine($"error: invalid --population '{popStr}'; expected a positive integer.");
            return 2;
        }

        var seed = 42;
        if (opts.TryGetValue("seed", out var seedStr) && !string.IsNullOrWhiteSpace(seedStr)
            && (!int.TryParse(seedStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out seed)))
        {
            Console.Error.WriteLine($"error: invalid --seed '{seedStr}'; expected an integer.");
            return 2;
        }

        try
        {
            var (exitCode, _) = OptimizeAcrCommand.Run(
                jobKey,
                mode,
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                workers,
                rounds,
                population,
                seed,
                candidatesPath,
                paramSpecPath,
                emitCsPath,
                jsonPath,
                markdownPath,
                settingOverrides);
            return exitCode;
        }
        catch (FileNotFoundException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or FormatException or JsonException or ArgumentException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static int RunValidateSubcommand(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, ValidateBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        var level = opts.TryGetValue("level", out var lvl) && !string.IsNullOrWhiteSpace(lvl) ? lvl : "all";
        if (!TimelineValidatorRunner.TryParseLevels(level, out _, out var levelErr))
        {
            Console.Error.WriteLine(levelErr);
            return 2;
        }

        // S1：内容包索引分层校验（--pack）；保持旧 --encounter/--job/--file 路径不变。
        if (opts.TryGetValue("pack", out var packPath) && !string.IsNullOrWhiteSpace(packPath))
        {
            if (opts.ContainsKey("encounter") || opts.ContainsKey("job") || opts.ContainsKey("file")
                || opts.ContainsKey("encounter-file") || opts.ContainsKey("job-file"))
            {
                Console.Error.WriteLine("error: --pack cannot be combined with --encounter/--job/--file.");
                return 2;
            }

            return ContentPackValidateCommand.Run(opts, level);
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);

        opts.TryGetValue("job", out var jobPath);
        if (string.IsNullOrWhiteSpace(jobPath))
            opts.TryGetValue("job-file", out jobPath);

        if (string.IsNullOrWhiteSpace(encPath) && string.IsNullOrWhiteSpace(jobPath) && opts.TryGetValue("file", out var singleFile))
        {
            if (StudioPackLayout.IsEncounterFileName(singleFile))
                encPath = singleFile;
            else
                jobPath = singleFile;
        }

        if (string.IsNullOrWhiteSpace(encPath) && string.IsNullOrWhiteSpace(jobPath))
        {
            Console.Error.WriteLine("error: validate requires --encounter <path>, --job <path>, or --file <path>.");
            return 2;
        }

        if (!string.IsNullOrWhiteSpace(encPath) && !File.Exists(encPath))
        {
            Console.Error.WriteLine($"error: encounter file not found: {encPath}");
            return 2;
        }

        if (!string.IsNullOrWhiteSpace(jobPath) && !File.Exists(jobPath))
        {
            Console.Error.WriteLine($"error: job file not found: {jobPath}");
            return 2;
        }

        opts.TryGetValue("capabilities", out var capPath);
        opts.TryGetValue("acr-dir", out var acrDir);
        opts.TryGetValue("profile", out var profile);
        opts.TryGetValue("json", out var jsonPath);
        var fastSimulation = opts.ContainsKey("fast");

        try
        {
            var report = TimelineValidatorRunner.Run(new ValidationRequest
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                Level = level,
                CapabilitiesPath = capPath,
                AcrDirectory = acrDir,
                ProfileNameOrPath = profile,
                JsonReportPath = jsonPath,
                FastSimulation = fastSimulation,
            });

            foreach (var f in report.Findings)
            {
                var prefix = f.Severity switch
                {
                    ValidationSeverity.Error => "ERR ",
                    ValidationSeverity.Warning => "WARN",
                    _ => "INFO",
                };
                Console.WriteLine($"{prefix} [{f.Level}/{f.Code}] {f.Message}{(f.Location is null ? string.Empty : $" ({f.Location})")}");
            }

            Console.WriteLine(report.Summary);
            return report.Passed ? 0 : 1;
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException or IOException or FormatException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException ? 2 : 1;
        }
    }

    private static int RunInit(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, InitBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("config", out var configPath);
        var resolvedConfigPath = TimelineCliConfig.ResolveConfigPath(configPath);

        try
        {
            var config = TimelineCliConfig.Load(configPath);
            var showOnly = opts.TryGetValue("show", out var showVal)
                && !string.Equals(showVal, "false", StringComparison.OrdinalIgnoreCase);

            var hasClientId = opts.TryGetValue("client-id", out var newClientId);
            var hasClientSecret = opts.TryGetValue("client-secret", out var newClientSecret);
            var hasRealm = opts.TryGetValue("realm", out var newRealm);
            var hasPacksDir = opts.TryGetValue("packs-dir", out var newPacksDir);
            var hasWriteFlags = hasClientId || hasClientSecret || hasRealm || hasPacksDir;

            if (hasWriteFlags)
            {
                string? normalizedRealm = config.FflogsRealm;
                if (hasRealm)
                {
                    if (string.IsNullOrWhiteSpace(newRealm))
                    {
                        normalizedRealm = null;
                    }
                    else
                    {
                        var parsed = TimelineCliConfig.ParseRealm(newRealm);
                        if (parsed is null)
                        {
                            Console.Error.WriteLine($"error: invalid --realm '{newRealm}'; expected 'cn' or 'global'.");
                            return 2;
                        }
                        normalizedRealm = TimelineCliConfig.FormatRealm(parsed.Value);
                    }
                }

                var updated = config with
                {
                    FflogsClientId = hasClientId ? (string.IsNullOrWhiteSpace(newClientId) ? null : newClientId.Trim()) : config.FflogsClientId,
                    FflogsClientSecret = hasClientSecret ? (string.IsNullOrWhiteSpace(newClientSecret) ? null : newClientSecret.Trim()) : config.FflogsClientSecret,
                    FflogsRealm = normalizedRealm,
                    PacksDir = hasPacksDir ? (string.IsNullOrWhiteSpace(newPacksDir) ? null : Path.GetFullPath(newPacksDir)) : config.PacksDir,
                };

                TimelineCliConfig.Save(updated, configPath);
                Console.WriteLine($"OK   saved config -> {resolvedConfigPath}");
                PrintConfigSummary(updated, resolvedConfigPath);
                return 0;
            }

            if (showOnly)
            {
                PrintConfigSummary(config, resolvedConfigPath);
                return 0;
            }

            if (Console.IsInputRedirected)
            {
                PrintConfigSummary(config, resolvedConfigPath);
                Console.WriteLine("hint: pass --client-id, --client-secret, --realm cn|global, or --packs-dir to update.");
                return 0;
            }

            var currentPacks = !string.IsNullOrWhiteSpace(config.PacksDir)
                ? config.PacksDir
                : TimelineCliConfig.DetectDefaultPacksDir();

            Console.Write($"FFLogs Client ID [{config.FflogsClientId ?? "(unset)"}]: ");
            var inputId = Console.ReadLine()?.Trim();
            Console.Write($"FFLogs Client Secret [{TimelineCliConfig.MaskSecret(config.FflogsClientSecret)}]: ");
            var inputSecret = Console.ReadLine()?.Trim();
            Console.Write($"FFLogs Realm (cn/global) [{config.FflogsRealm ?? "global"}]: ");
            var inputRealm = Console.ReadLine()?.Trim();
            Console.Write($"Packs Dir [{currentPacks}]: ");
            var inputPacks = Console.ReadLine()?.Trim();

            var finalRealm = config.FflogsRealm;
            if (!string.IsNullOrEmpty(inputRealm))
            {
                var parsed = TimelineCliConfig.ParseRealm(inputRealm);
                if (parsed is null)
                {
                    Console.Error.WriteLine($"error: invalid realm '{inputRealm}'; expected 'cn' or 'global'.");
                    return 2;
                }
                finalRealm = TimelineCliConfig.FormatRealm(parsed.Value);
            }

            var interactiveUpdated = config with
            {
                FflogsClientId = string.IsNullOrEmpty(inputId) ? config.FflogsClientId : inputId,
                FflogsClientSecret = string.IsNullOrEmpty(inputSecret) ? config.FflogsClientSecret : inputSecret,
                FflogsRealm = finalRealm,
                PacksDir = string.IsNullOrEmpty(inputPacks) ? config.PacksDir : Path.GetFullPath(inputPacks),
            };

            TimelineCliConfig.Save(interactiveUpdated, configPath);
            Console.WriteLine($"OK   saved config -> {resolvedConfigPath}");
            PrintConfigSummary(interactiveUpdated, resolvedConfigPath);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or FormatException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static void PrintConfigSummary(TimelineCliConfig config, string resolvedConfigPath)
    {
        var effectivePacks = !string.IsNullOrWhiteSpace(config.PacksDir)
            ? config.PacksDir
            : TimelineCliConfig.DetectDefaultPacksDir();

        Console.WriteLine($"configPath:         {resolvedConfigPath}");
        Console.WriteLine($"fflogsClientId:     {(string.IsNullOrWhiteSpace(config.FflogsClientId) ? "(unset)" : config.FflogsClientId)}");
        Console.WriteLine($"fflogsClientSecret: {TimelineCliConfig.MaskSecret(config.FflogsClientSecret)}");
        Console.WriteLine($"fflogsRealm:        {(string.IsNullOrWhiteSpace(config.FflogsRealm) ? "(unset)" : config.FflogsRealm)}");
        Console.WriteLine($"packsDir:           {(string.IsNullOrWhiteSpace(config.PacksDir) ? "(auto)" : config.PacksDir)}");
        Console.WriteLine($"effectivePacks:     {effectivePacks}");
        Console.WriteLine($"cliDllPath:         {(string.IsNullOrWhiteSpace(config.CliDllPath) ? "(unset)" : config.CliDllPath)}");
        Console.WriteLine($"jobProfilesDir:     {(string.IsNullOrWhiteSpace(config.JobProfilesDir) ? "(unset)" : config.JobProfilesDir)}");
        Console.WriteLine($"capabilitiesDir:    {(string.IsNullOrWhiteSpace(config.CapabilitiesDir) ? "(unset)" : config.CapabilitiesDir)}");
    }

    private static int RunDeploy(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, DeployBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);

        opts.TryGetValue("job", out var jobPath);
        if (string.IsNullOrWhiteSpace(jobPath))
            opts.TryGetValue("job-file", out jobPath);

        if (string.IsNullOrWhiteSpace(encPath) && string.IsNullOrWhiteSpace(jobPath))
        {
            Console.Error.WriteLine("error: deploy requires --encounter <path> and/or --job <path>.");
            return 2;
        }

        opts.TryGetValue("packs-dir", out var packsDir);
        opts.TryGetValue("scripts-base-dir", out var scriptsBaseDir);
        opts.TryGetValue("config", out var configPath);
        opts.TryGetValue("pack-id", out var packId);
        var noBackup = opts.TryGetValue("no-backup", out var noBakVal)
            && !string.Equals(noBakVal, "false", StringComparison.OrdinalIgnoreCase);

        try
        {
            var result = TimelineDeployer.Deploy(new TimelineDeployOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                ScriptsBaseDir = scriptsBaseDir,
                Backup = !noBackup,
                CliConfigPath = configPath,
                PackId = packId,
            });

            foreach (var backup in result.BackupFiles)
                Console.WriteLine($"BAK  {backup}");
            foreach (var deployed in result.DeployedFiles)
                Console.WriteLine($"OK   deployed {deployed}");
            return 0;
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is FormatException or FileNotFoundException or DirectoryNotFoundException or InvalidDataException or IOException or UnauthorizedAccessException or JsonException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return 1;
        }
    }

    private static async Task<int> RunStudioAsync(string[] args)
    {
        if (!TryParseOptions(args, out var opts, out var err, StudioBooleanFlags))
        {
            Console.Error.WriteLine(err);
            return 2;
        }

        opts.TryGetValue("encounter", out var encPath);
        if (string.IsNullOrWhiteSpace(encPath))
            opts.TryGetValue("encounter-file", out encPath);

        opts.TryGetValue("job", out var jobPath);
        if (string.IsNullOrWhiteSpace(jobPath))
            opts.TryGetValue("job-file", out jobPath);

        opts.TryGetValue("packs-dir", out var packsDir);
        opts.TryGetValue("bundled-packs-dir", out var bundledPacksDir);
        opts.TryGetValue("workspace-dir", out var workspaceDir);
        opts.TryGetValue("acr-dir", out var acrDir);
        opts.TryGetValue("bundled-acr-dir", out var bundledAcrDir);
        opts.TryGetValue("capabilities-dir", out var capabilitiesDir);
        opts.TryGetValue("job-profiles-dir", out var jobProfilesDir);
        opts.TryGetValue("config", out var configPath);
        opts.TryGetValue("lang", out var lang);

        var port = 0;
        if (opts.TryGetValue("port", out var portStr) && !string.IsNullOrWhiteSpace(portStr))
        {
            if (!int.TryParse(portStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out port) || port is < 0 or > 65535)
            {
                Console.Error.WriteLine($"error: invalid --port '{portStr}'; expected 0..65535.");
                return 2;
            }
        }

        var noOpen = opts.TryGetValue("no-open", out var noOpenVal)
            && !string.Equals(noOpenVal, "false", StringComparison.OrdinalIgnoreCase);

        try
        {
            await using var server = new TimelineStudioServer(new TimelineStudioOptions
            {
                EncounterPath = encPath,
                JobPath = jobPath,
                PacksDir = packsDir,
                BundledPacksDir = bundledPacksDir,
                WorkspaceDir = workspaceDir,
                AcrDir = acrDir,
                BundledAcrDir = bundledAcrDir,
                CapabilitiesDir = capabilitiesDir,
                JobProfilesDir = jobProfilesDir,
                Port = port,
                OpenBrowser = !noOpen,
                CliConfigPath = configPath,
                Lang = lang,
            });

            var url = server.BaseUri.ToString();
            Console.WriteLine($"Studio listening on {url}");
            Console.WriteLine("Press Ctrl+C to stop.");

            if (!noOpen)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine($"WARN failed to open browser automatically: {ex.Message}");
                }
            }

            using var cts = new CancellationTokenSource();
            ConsoleCancelEventHandler handler = (_, e) =>
            {
                e.Cancel = true;
                cts.Cancel();
            };
            Console.CancelKeyPress += handler;
            try
            {
                await server.RunAsync(cts.Token);
            }
            catch (OperationCanceledException)
            {
            }
            finally
            {
                Console.CancelKeyPress -= handler;
            }

            return 0;
        }
        catch (Exception ex) when (ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException or InvalidOperationException or IOException)
        {
            Console.Error.WriteLine($"error: {ex.Message}");
            return ex is ArgumentException or FileNotFoundException or DirectoryNotFoundException ? 2 : 1;
        }
    }

    private static bool TryParseOptions(
        string[] args,
        out Dictionary<string, string> options,
        out string error,
        IReadOnlySet<string>? booleanFlags = null,
        Dictionary<string, List<string>>? multiOptions = null)
    {
        options = new Dictionary<string, string>(StringComparer.Ordinal);
        error = string.Empty;

        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            if (!arg.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"error: unexpected argument '{arg}'.";
                return false;
            }

            var eq = arg.IndexOf('=');
            if (eq > 2)
            {
                var key = arg[2..eq];
                var val = arg[(eq + 1)..];
                options[key] = val;
                if (multiOptions is not null)
                    AddMultiOption(multiOptions, key, val);
            }
            else
            {
                var key = arg[2..];
                if (booleanFlags is not null && booleanFlags.Contains(key))
                {
                    options[key] = "true";
                    if (multiOptions is not null)
                        AddMultiOption(multiOptions, key, "true");
                    continue;
                }

                if (i + 1 >= args.Length)
                {
                    error = $"error: missing value for option '--{key}'.";
                    return false;
                }
                var val = args[++i];
                options[key] = val;
                if (multiOptions is not null)
                    AddMultiOption(multiOptions, key, val);
            }
        }

        return true;
    }

    private static void AddMultiOption(Dictionary<string, List<string>> multiOptions, string key, string value)
    {
        if (!multiOptions.TryGetValue(key, out var list))
        {
            list = [];
            multiOptions[key] = list;
        }
        list.Add(value);
    }

    private static bool TryParseSettingOverrides(
        Dictionary<string, List<string>> multiOptions,
        out IReadOnlyDictionary<string, string>? settingOverrides,
        out string error)
    {
        settingOverrides = null;
        error = string.Empty;
        if (!multiOptions.TryGetValue("setting", out var entries) || entries.Count == 0)
            return true;

        var dict = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            var eq = entry.IndexOf('=');
            if (eq <= 0)
            {
                error = $"error: invalid --setting '{entry}'; expected '<key>=<value>'.";
                return false;
            }

            var key = entry[..eq].Trim();
            if (string.IsNullOrWhiteSpace(key))
            {
                error = $"error: empty key in --setting '{entry}'.";
                return false;
            }

            var val = entry[(eq + 1)..];
            dict[key] = val;
        }

        settingOverrides = dict;
        return true;
    }

    private static bool TryCollectFiles(string[] args, out List<string> files, out string error)
    {
        files = [];
        error = string.Empty;

        if (args.Length == 0)
        {
            error = "error: no input files or directories specified.";
            return false;
        }

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            string option;
            string value;

            if (argument is "--file" or "--dir")
            {
                if (index + 1 >= args.Length)
                {
                    error = $"error: missing value for option '{argument}'.";
                    return false;
                }

                option = argument;
                value = args[++index];
            }
            else if (argument.StartsWith("--file=", StringComparison.Ordinal))
            {
                option = "--file";
                value = argument["--file=".Length..];
            }
            else if (argument.StartsWith("--dir=", StringComparison.Ordinal))
            {
                option = "--dir";
                value = argument["--dir=".Length..];
            }
            else
            {
                error = $"error: unknown option '{argument}'.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(value))
            {
                error = $"error: empty value for option '{option}'.";
                return false;
            }

            if (option == "--file")
            {
                files.Add(value);
                continue;
            }

            if (!Directory.Exists(value))
                throw new InvalidDataException($"directory not found: {value}");

            var discovered = new List<string>();
            CollectDirectoryJsonFiles(value, discovered);
            discovered.Sort(StringComparer.Ordinal);
            files.AddRange(discovered);
        }

        if (files.Count == 0)
        {
            error = "error: no timeline JSON files matched the given inputs.";
            return false;
        }

        return true;
    }

    // 递归枚举目录下的 *.json，同时跳过同目录的 `responses/` 子目录：
    // `responses/<fight-id>.json` 是应对轴信封（schema v1），不是副本轴/时间轴文档（schema v4）。
    private static void CollectDirectoryJsonFiles(string directory, List<string> target)
    {
        foreach (var file in Directory.EnumerateFiles(directory, "*.json", SearchOption.TopDirectoryOnly))
            target.Add(file);

        foreach (var subDirectory in Directory.EnumerateDirectories(directory, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(subDirectory);
            if (string.Equals(name, "responses", StringComparison.OrdinalIgnoreCase))
                continue;
            CollectDirectoryJsonFiles(subDirectory, target);
        }
    }

    private static void ValidateFile(string path)
    {
        if (!File.Exists(path))
            throw new InvalidDataException($"file not found: {path}");

        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json);
        TimelineDocumentValidator.Validate(doc.RootElement, path, requireAcrId: false);
        if (doc.RootElement.TryGetProperty("schedule", out var scheduleEl))
        {
            var allowBurst = scheduleEl.TryGetProperty("burstWindows", out _);
            var schedule = TimelineScheduleReader.Read(scheduleEl, path, allowBurstWindows: allowBurst);
            var lockFindings = new List<ValidationFinding>();
            TimelineL1Validator.ValidatePositionalLocks(schedule, path, lockFindings);
            var firstErr = lockFindings.FirstOrDefault(static f => f.Severity == ValidationSeverity.Error);
            if (firstErr is not null)
                throw new FormatException(firstErr.Message);
        }
    }
}
