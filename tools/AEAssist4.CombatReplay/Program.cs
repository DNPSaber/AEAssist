using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatReplay.Benchmarks;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatReplay.Optimize;
using AEAssist4.CombatReplay.Waymarks;

namespace AEAssist4.CombatReplay;

/// <summary>
/// <c>AEAssist4.CombatReplay</c> 统一命令行入口：
/// 支持 <c>replay</c> / <c>replay-log</c> / <c>compare</c> / <c>fetch</c> / <c>fetch-cohort</c> /
/// <c>mine-turret-analysis</c> / <c>tri-replay</c> / <c>matrix</c> / <c>waymarks</c> / <c>four-axis-bench</c>。
/// </summary>
public static class Program
{
    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
    };

    /// <summary>CLI 主入口点。</summary>
    public static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return 0;
        }

        try
        {
            var command = args[0].Trim().ToLowerInvariant();
            if (!TryParseArgs(args.AsSpan(1), out var opts, out var parseErr))
                return FailUsage(parseErr!);

            return command switch
            {
                "replay" => RunReplay(opts, fromCombatLog: false),
                "replay-log" => RunReplay(opts, fromCombatLog: true),
                "export-fixture" => RunFixtureExport(opts),
                "compare" => RunCompare(opts),
                "fetch" => await RunFetchAsync(opts).ConfigureAwait(false),
                "fetch-cohort" => await RunFetchCohortAsync(opts).ConfigureAwait(false),
                "mine-turret-analysis" => RunMineTurretAnalysis(opts),
                "tri-replay" => RunTriReplay(opts),
                "matrix" => RunMatrix(opts),
                "waymarks" => RunWaymarks(opts),
                "four-axis-bench" => RunFourAxisBench(opts),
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

        var outFile = args.GetValueOrDefault("out-file");
        long? windowStartMs = null;
        if (args.TryGetValue("start-ms", out var startMsStr) && !string.IsNullOrWhiteSpace(startMsStr))
        {
            if (!long.TryParse(startMsStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedStart))
                return FailUsage($"Invalid --start-ms value '{startMsStr}'.");
            windowStartMs = parsedStart;
        }

        long? windowEndMs = null;
        if (args.TryGetValue("end-ms", out var endMsStr) && !string.IsNullOrWhiteSpace(endMsStr))
        {
            if (!long.TryParse(endMsStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedEnd))
                return FailUsage($"Invalid --end-ms value '{endMsStr}'.");
            windowEndMs = parsedEnd;
        }

        var bundle = await client.FetchFightBundleAsync(
            fightRef,
            creds,
            cacheDir,
            forceRefresh: force,
            windowStartMs: windowStartMs,
            windowEndMs: windowEndMs,
            explicitOutFile: outFile).ConfigureAwait(false);
        Console.WriteLine(
            $"FETCH OK realm={fightRef.Realm} code={bundle.ReportCode} fight={bundle.FightId} " +
            $"enc={bundle.EncounterId} kill={bundle.Kill} durMs={bundle.DurationMs} actors={bundle.Actors.Count} events={bundle.Events.Count}");
        return 0;
    }

    private static async Task<int> RunFetchCohortAsync(Dictionary<string, string> args)
    {
        var outDir = args.GetValueOrDefault("out-dir") ?? Path.Combine("artifacts", "replays", "raw");
        var manifestPath = args.GetValueOrDefault("manifest") ?? Path.Combine(outDir, "cohort.json");
        var resume = args.ContainsKey("resume");
        var force = args.ContainsKey("force");
        var creds = FflogsV2Client.ResolveCredentials(args.GetValueOrDefault("credentials"));

        FflogsCohortManifest manifest;
        FflogsRealm realm;
        int count;
        double trainRatio;
        int maxPerReport;
        string? requireRole;
        var maxPages = args.TryGetValue("max-pages", out var mpStr) && int.TryParse(mpStr, out var mp) && mp > 0 ? mp : 10;

        using var client = new FflogsV2Client();

        if (resume && File.Exists(manifestPath))
        {
            manifest = JsonSerializer.Deserialize<FflogsCohortManifest>(
                await File.ReadAllTextAsync(manifestPath).ConfigureAwait(false),
                PrettyJson)
                ?? throw new FormatException($"Failed to deserialize cohort manifest '{manifestPath}'.");

            realm = string.Equals(manifest.Realm, "global", StringComparison.OrdinalIgnoreCase)
                ? FflogsRealm.Global
                : FflogsRealm.Cn;
            count = manifest.RequestedCount;
            trainRatio = manifest.TrainRatio;
            maxPerReport = manifest.MaxPerReport;
            requireRole = manifest.RequireZeroDeathRole;
            if (count < 20)
                return FailUsage($"Cohort count must be >= 20 (manifest has {count}).");
        }
        else
        {
            if (!args.TryGetValue("encounter", out var encStr) || !int.TryParse(encStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var encId) || encId <= 0)
                return FailUsage("Missing or invalid numeric --encounter <id>.");

            realm = string.Equals(args.GetValueOrDefault("realm"), "global", StringComparison.OrdinalIgnoreCase)
                ? FflogsRealm.Global
                : FflogsRealm.Cn;
            count = args.TryGetValue("count", out var cntStr) && int.TryParse(cntStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var c) ? c : 20;
            if (count < 20)
                return FailUsage($"--count must be >= 20 (got {count}).");

            trainRatio = args.TryGetValue("train-ratio", out var trStr) && double.TryParse(trStr, NumberStyles.Float, CultureInfo.InvariantCulture, out var tr)
                ? tr
                : 0.70;
            if (trainRatio is <= 0.0 or >= 1.0)
                return FailUsage($"--train-ratio must be strictly between 0 and 1 (got {trainRatio}).");

            maxPerReport = args.TryGetValue("max-per-report", out var mprStr) && int.TryParse(mprStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mpr)
                ? mpr
                : 2;
            if (maxPerReport is < 1 or > 2)
                return FailUsage($"--max-per-report must be 1 or 2 (got {maxPerReport}).");

            requireRole = args.GetValueOrDefault("require-zero-death-role");

            IReadOnlyList<FflogsRankedFightCandidate> selected;
            IReadOnlyDictionary<string, IReadOnlyList<FflogsRankedFightCandidate>> backfillPool;
            try
            {
                (selected, backfillPool) = await client.QueryStratifiedKillFightsAsync(
                    encId,
                    realm,
                    creds,
                    count,
                    trainRatio,
                    maxPerReport,
                    maxPages,
                    requireRole).ConfigureAwait(false);
            }
            catch (FflogsMaintenanceException ex)
            {
                var failedManifest = new FflogsCohortManifest
                {
                    EncounterId = encId,
                    EncounterKey = args.GetValueOrDefault("encounter-key"),
                    Realm = realm.ToString().ToLowerInvariant(),
                    RequestedCount = count,
                    TrainRatio = trainRatio,
                    MaxPerReport = maxPerReport,
                    RequireZeroDeathRole = requireRole,
                    Status = "interrupted_maintenance",
                    UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    LastError = ex.Message,
                };
                await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, failedManifest).ConfigureAwait(false);
                Console.Error.WriteLine($"MAINTENANCE (HTTP 503): {ex.Message} Checkpoint saved to {manifestPath}.");
                return 3;
            }

            if (selected.Count == 0)
            {
                Console.Error.WriteLine($"No ranked kill fights found for encounter {encId} ({realm}).");
                return 1;
            }

            manifest = new FflogsCohortManifest
            {
                EncounterId = encId,
                EncounterKey = args.GetValueOrDefault("encounter-key"),
                Realm = realm.ToString().ToLowerInvariant(),
                RequestedCount = count,
                TrainRatio = trainRatio,
                MaxPerReport = maxPerReport,
                RequireZeroDeathRole = requireRole,
                Status = "in_progress",
                UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                Entries = selected.Select(s => new FflogsCohortEntry
                {
                    ReportCode = s.ReportCode,
                    FightId = s.FightId,
                    Realm = s.Realm.ToString().ToLowerInvariant(),
                    Bucket = s.Bucket,
                    Split = s.Split,
                    DurationMs = s.DurationMs,
                    Status = "pending",
                }).ToList(),
                BackfillPool = backfillPool,
            };

            await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, manifest).ConfigureAwait(false);
        }

        var entries = manifest.Entries.ToList();
        var poolMap = manifest.BackfillPool.ToDictionary(
            static kv => kv.Key,
            static kv => new Queue<FflogsRankedFightCandidate>(kv.Value),
            StringComparer.OrdinalIgnoreCase);

        var reportCounts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seenFightKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var e in entries)
        {
            seenFightKeys.Add($"{e.ReportCode}_{e.FightId}");
            if (!string.Equals(e.Status, "skipped", StringComparison.OrdinalIgnoreCase))
                reportCounts[e.ReportCode] = reportCounts.GetValueOrDefault(e.ReportCode) + 1;
        }

        var fetchedCount = 0;
        var skippedCount = 0;

        for (var i = 0; i < entries.Count; i++)
        {
            var entry = entries[i];
            if (string.Equals(entry.Status, "fetched", StringComparison.OrdinalIgnoreCase)
                && !force
                && !string.IsNullOrWhiteSpace(entry.BundlePath)
                && File.Exists(entry.BundlePath)
                && entry.CacheSchemaVersion >= FflogsCachedFightBundle.CurrentCacheSchemaVersion)
            {
                fetchedCount++;
                continue;
            }

            if (string.Equals(entry.Status, "skipped", StringComparison.OrdinalIgnoreCase))
            {
                skippedCount++;
                continue;
            }

            var fightRef = new FflogsFightRef(entry.ReportCode, entry.FightId, realm);
            try
            {
                FflogsV2Client.ValidateReportCode(entry.ReportCode);
                var bundle = await client.FetchFightBundleAsync(fightRef, creds, outDir, forceRefresh: force).ConfigureAwait(false);
                var bundlePath = FflogsV2Client.BuildCachePath(outDir, fightRef);

                var rolePassed = true;
                string? matchedActor = null;
                string? matchedJob = null;

                if (!string.IsNullOrWhiteSpace(requireRole))
                {
                    var timeline = ReplayInputLoader.BuildFromFflogs(bundle);
                    var candidates = SubstitutionTargetSelector.EvaluateCandidates(timeline);
                    var match = candidates
                        .Where(c => c.IsEligible && FflogsV2Client.MatchesRoleFilter(c.JobId.ToString(), requireRole))
                        .OrderByDescending(static c => c.CastCount)
                        .FirstOrDefault();

                    if (match is null)
                    {
                        rolePassed = false;
                    }
                    else
                    {
                        matchedActor = match.Name;
                        matchedJob = match.JobId.ToString();
                    }
                }

                if (rolePassed)
                {
                    entries[i] = entry with
                    {
                        Status = "fetched",
                        BundlePath = bundlePath,
                        CacheSchemaVersion = bundle.CacheSchemaVersion,
                        DurationMs = bundle.DurationMs > 0 ? bundle.DurationMs : entry.DurationMs,
                        ZeroDeathRolePassed = true,
                        MatchedActorName = matchedActor,
                        MatchedJob = matchedJob,
                        SkipReason = null,
                    };
                    fetchedCount++;
                }
                else
                {
                    entries[i] = entry with
                    {
                        Status = "skipped",
                        BundlePath = bundlePath,
                        CacheSchemaVersion = bundle.CacheSchemaVersion,
                        ZeroDeathRolePassed = false,
                        SkipReason = $"no-zero-death-{requireRole}",
                    };
                    reportCounts[entry.ReportCode] = Math.Max(0, reportCounts.GetValueOrDefault(entry.ReportCode) - 1);
                    skippedCount++;

                    // 同桶递补。
                    if (poolMap.TryGetValue(entry.Bucket, out var q))
                    {
                        while (q.Count > 0)
                        {
                            var next = q.Dequeue();
                            var nextKey = $"{next.ReportCode}_{next.FightId}";
                            if (seenFightKeys.Contains(nextKey))
                                continue;
                            if (reportCounts.GetValueOrDefault(next.ReportCode) >= maxPerReport)
                                continue;

                            seenFightKeys.Add(nextKey);
                            reportCounts[next.ReportCode] = reportCounts.GetValueOrDefault(next.ReportCode) + 1;
                            entries.Add(new FflogsCohortEntry
                            {
                                ReportCode = next.ReportCode,
                                FightId = next.FightId,
                                Realm = next.Realm.ToString().ToLowerInvariant(),
                                Bucket = entry.Bucket,
                                Split = entry.Split,
                                DurationMs = next.DurationMs,
                                Status = "pending",
                            });
                            break;
                        }
                    }
                }

                manifest = manifest with
                {
                    Status = "in_progress",
                    UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    Entries = entries,
                    BackfillPool = poolMap.ToDictionary(static kv => kv.Key, static kv => (IReadOnlyList<FflogsRankedFightCandidate>)kv.Value.ToList()),
                };
                await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, manifest).ConfigureAwait(false);
            }
            catch (FflogsMaintenanceException ex)
            {
                manifest = manifest with
                {
                    Status = "interrupted_maintenance",
                    UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    LastError = ex.Message,
                    Entries = entries,
                    BackfillPool = poolMap.ToDictionary(static kv => kv.Key, static kv => (IReadOnlyList<FflogsRankedFightCandidate>)kv.Value.ToList()),
                };
                await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, manifest).ConfigureAwait(false);
                Console.Error.WriteLine($"MAINTENANCE (HTTP 503): {ex.Message} Checkpoint saved to {manifestPath} (fetched={fetchedCount}, skipped={skippedCount}).");
                return 3;
            }
            catch (InvalidOperationException ex) when (
                ex.Message.Contains("permission", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("not found", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("private", StringComparison.OrdinalIgnoreCase)
                || ex.Message.Contains("archived", StringComparison.OrdinalIgnoreCase))
            {
                Console.Error.WriteLine($"WARN: skipping inaccessible report {entry.ReportCode}_{entry.FightId}: {ex.Message}");
                entries[i] = entry with
                {
                    Status = "skipped",
                    SkipReason = "inaccessible-report",
                };
                reportCounts[entry.ReportCode] = Math.Max(0, reportCounts.GetValueOrDefault(entry.ReportCode) - 1);
                skippedCount++;

                if (poolMap.TryGetValue(entry.Bucket, out var q))
                {
                    while (q.Count > 0)
                    {
                        var next = q.Dequeue();
                        var nextKey = $"{next.ReportCode}_{next.FightId}";
                        if (seenFightKeys.Contains(nextKey))
                            continue;
                        if (reportCounts.GetValueOrDefault(next.ReportCode) >= maxPerReport)
                            continue;

                        seenFightKeys.Add(nextKey);
                        reportCounts[next.ReportCode] = reportCounts.GetValueOrDefault(next.ReportCode) + 1;
                        entries.Add(new FflogsCohortEntry
                        {
                            ReportCode = next.ReportCode,
                            FightId = next.FightId,
                            Realm = next.Realm.ToString().ToLowerInvariant(),
                            Bucket = entry.Bucket,
                            Split = entry.Split,
                            DurationMs = next.DurationMs,
                            Status = "pending",
                        });
                        break;
                    }
                }

                manifest = manifest with
                {
                    Status = "in_progress",
                    UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
                    LastError = ex.Message,
                    Entries = entries,
                    BackfillPool = poolMap.ToDictionary(static kv => kv.Key, static kv => (IReadOnlyList<FflogsRankedFightCandidate>)kv.Value.ToList()),
                };
                await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, manifest).ConfigureAwait(false);
            }
        }

        manifest = manifest with
        {
            Status = "completed",
            UpdatedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            LastError = null,
            Entries = entries,
            BackfillPool = poolMap.ToDictionary(static kv => kv.Key, static kv => (IReadOnlyList<FflogsRankedFightCandidate>)kv.Value.ToList()),
        };
        await FflogsV2Client.WriteJsonAtomicAsync(manifestPath, manifest).ConfigureAwait(false);

        var trainCount = entries.Count(static e => e.Status == "fetched" && string.Equals(e.Split, "train", StringComparison.OrdinalIgnoreCase));
        var holdoutCount = entries.Count(static e => e.Status == "fetched" && string.Equals(e.Split, "holdout", StringComparison.OrdinalIgnoreCase));
        Console.WriteLine(
            $"FETCH-COHORT OK enc={manifest.EncounterId} realm={manifest.Realm} fetched={fetchedCount} " +
            $"train={trainCount} holdout={holdoutCount} skipped={skippedCount} manifest={manifestPath}");
        return fetchedCount > 0 ? 0 : 1;
    }

    private static int RunMineTurretAnalysis(Dictionary<string, string> args)
    {
        var cohortPath = args.GetValueOrDefault("cohort");
        var split = args.GetValueOrDefault("split");
        var encounter = args.GetValueOrDefault("encounter");
        var encTimelinePath = args.GetValueOrDefault("encounter-timeline");
        var outPath = args.GetValueOrDefault("out");

        if (string.IsNullOrWhiteSpace(cohortPath))
            return FailUsage("Missing required --cohort <cohort.json>.");
        if (string.IsNullOrWhiteSpace(split))
            return FailUsage("Missing required --split train.");
        if (!string.Equals(split.Trim(), "train", StringComparison.OrdinalIgnoreCase))
            return FailUsage($"mine-turret-analysis strictly requires --split train (got '{split}').");
        if (string.IsNullOrWhiteSpace(encounter))
            return FailUsage("Missing required --encounter <slug>.");
        if (string.IsNullOrWhiteSpace(encTimelinePath))
            return FailUsage("Missing required --encounter-timeline <path>.");
        if (string.IsNullOrWhiteSpace(outPath))
            return FailUsage("Missing required --out <turret-analysis.json>.");

        var manifest = JsonSerializer.Deserialize<FflogsCohortManifest>(File.ReadAllText(cohortPath), PrettyJson)
            ?? throw new FormatException($"Failed to deserialize cohort manifest '{cohortPath}'.");

        var bucketMs = args.TryGetValue("bucket-ms", out var bStr) && long.TryParse(bStr, out var bm) && bm > 0
            ? bm
            : TurretAnalysisMiner.DefaultBucketMs;
        JobId? preferredJob = JobId.BlackMage;
        if (args.TryGetValue("job", out var jobStr) && Enum.TryParse<JobId>(jobStr, true, out var pj))
            preferredJob = pj;
        var disableWaymarks = args.ContainsKey("no-waymarks");

        var inputs = new List<TurretAnalysisInputFight>();
        foreach (var e in manifest.Entries)
        {
            if (!string.Equals(e.Status, "fetched", StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(e.Split, "train", StringComparison.OrdinalIgnoreCase))
                continue;
            if (string.IsNullOrWhiteSpace(e.BundlePath) || !File.Exists(e.BundlePath))
            {
                Console.Error.WriteLine($"[mine-turret-analysis] Warning: missing bundle file for {e.ReportCode}:{e.FightId} ('{e.BundlePath}').");
                continue;
            }

            var tape = EncounterTapeBuilder.BuildFromFflogsFiles(
                e.BundlePath,
                encounterKey: encounter,
                disableWaymarks: disableWaymarks);
            inputs.Add(new TurretAnalysisInputFight(tape, e.Split, $"{e.ReportCode}:{e.FightId}"));
        }

        var phases = TurretAnalysisMiner.ParseEncounterPhases(encTimelinePath);
        var report = TurretAnalysisMiner.Mine(encounter, split, inputs, phases, bucketMs, preferredJob);
        FflogsV2Client.WriteJsonAtomic(outPath, report);

        Console.WriteLine(
            $"MINE-TURRET-ANALYSIS OK encounter={report.Encounter} split={report.Split} " +
            $"trainFights={report.TrainFightCount} phases={report.Phases.Count} out={outPath}");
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
            DutiesDirectory = ResolveDutiesDirectory(args.GetValueOrDefault("packs")),
            LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
            MobilityPolicy = ParseMobilityPolicy(args.GetValueOrDefault("mobility-policy")),
            EnableDutyFlowApproach = args.ContainsKey("dutyflow-approach"),
            AutoApproachTargetInCombat = !args.ContainsKey("no-combat-approach"),
            EnableTimelineChoreography = !args.ContainsKey("no-choreography"),
            StrategyPresetId = strategy,
            DisableWaymarks = disableWaymarks,
            StepMs = args.TryGetValue("step-ms", out var stepMsStr) && long.TryParse(stepMsStr, out var parsedStepMs) && parsedStepMs >= 10L ? parsedStepMs : 50L,
            HighFidelity = args.ContainsKey("high-fidelity"),
            AsyncSolverEnabled = args.ContainsKey("async-solver"),
            DiffLive = args.ContainsKey("diff-live"),
            AdjudicationMode = string.Equals(args.GetValueOrDefault("mode"), "strict", StringComparison.OrdinalIgnoreCase)
                ? AdjudicationMode.StrictWipeOnFatal
                : AdjudicationMode.ContinueAndPenalize,
            MaxSimDurationMs = args.TryGetValue("max-ms", out var maxMsStr) && long.TryParse(maxMsStr, out var maxMs) ? maxMs : 0L,
            CaptureFrameTrace = args.ContainsKey("out-report") && !args.ContainsKey("no-trace"),
        };

        var runner = new TriEngineReplayRunner();
        var report = runner.Run(tape, options);

        if (args.TryGetValue("out-report", out var outReport) && !string.IsNullOrWhiteSpace(outReport))
            FflogsV2Client.WriteJsonAtomic(outReport, report);

        if (report.FourAxisReport is not null
            && args.TryGetValue("out-four-axis", out var outFourAxis)
            && !string.IsNullOrWhiteSpace(outFourAxis))
        {
            ReplayTraceExporter.WriteFourAxisReportFile(outFourAxis, report.FourAxisReport);
        }

        Console.WriteLine(
            $"TRI-REPLAY fight={report.FightKey} enc={report.EncounterKey} fidelity={report.Fidelity.Tier} " +
            $"sub={report.Substitution.SubstituteJobId}->{report.Substitution.Target.PartyPosition}({report.Substitution.Fidelity},casts={report.Substitution.Target.CastCount}) " +
            $"waymarks={report.WaymarkSource} acr={report.AcrLoaded}({report.LoadedRotationId ?? "none"}) " +
            $"hits={report.Scorecard.UnplannedHits} fatal={report.Scorecard.FatalViolations} coop={report.Scorecard.CoopViolations} " +
            $"gtHits={report.Scorecard.IndependentGroundTruthHits} unmodeledGtHits={report.Scorecard.UnmodeledGroundTruthHits} " +
            $"actions={report.Scorecard.TotalActionsUsed} gcds={report.Scorecard.TotalGcdCount} " +
            $"uptime={report.Scorecard.ActiveGcdUptime:P1} epps={report.Scorecard.EffectivePotencyPerSec:F1} " +
            $"mit={report.Scorecard.MitigationCoverageRate:P0} interrupts={report.Scorecard.CastInterrupts} " +
            $"deltaGcd={report.GhostComparison.DeltaGcdCount} wallMs={report.ElapsedWallMs}");

        if (report.CoopBreakdown is { } cb)
        {
            Console.WriteLine(
                $"COOP-VIOLATIONS total={report.Scorecard.CoopViolations} " +
                $"(tower={cb.Tower}, stack={cb.Stack}, spread={cb.Spread}, tether={cb.Tether}, deathwall={cb.Deathwall})");
        }

        if (report.LiveParity is { } lp)
        {
            Console.WriteLine(
                $"LIVE-PARITY movePlans={lp.MatchedMovePlanCount}/{lp.LiveMovePlanCount} " +
                $"medianDelta={lp.MedianTargetDeltaYalms:F2}y p90Delta={lp.P90TargetDeltaYalms:F2}y " +
                $"slots={lp.MatchedSlotAssignCount}/{lp.LiveSlotAssignCount} " +
                $"liveHits={lp.LiveUnplannedHitCount} simHits={lp.SimUnplannedHitCount} " +
                $"trajDelta={lp.MeanPlayerTrajectoryDeltaYalms:F2}y");
        }

        if (report.FourAxisReport is not null && args.ContainsKey("print-four-axis"))
            Console.WriteLine(FourAxisReportFormatter.FormatTextSummary(report.FourAxisReport));

        return report.Scorecard.PassedSurvivalGate ? 0 : 1;
    }

    private static int RunMatrix(Dictionary<string, string> args)
    {
        if (args.ContainsKey("worker-single"))
            return RunMatrixWorkerSingle(args);

        var encounterKey = args.GetValueOrDefault("encounter") ?? args.GetValueOrDefault("module");
        var strategiesRaw = args.GetValueOrDefault("strategies") ?? "game8,cn-pug,naur";
        var strategies = strategiesRaw.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var disableWaymarks = args.ContainsKey("no-waymarks");
        var acrDir = args.GetValueOrDefault("acr-dir") ?? ResolveDefaultAcrDir();
        var dutiesDir = ResolveDutiesDirectory(args.GetValueOrDefault("packs"));
        var encTimeline = args.GetValueOrDefault("encounter-timeline");
        var jobTimeline = args.GetValueOrDefault("job-timeline");
        var rotationId = args.GetValueOrDefault("rotation");
        var maxMs = args.TryGetValue("max-ms", out var maxMsStr) && long.TryParse(maxMsStr, out var mm) ? mm : 0L;

        JobId? requestedJob = null;
        if (args.TryGetValue("job", out var jobStr) && Enum.TryParse<JobId>(jobStr, true, out var parsedJob))
            requestedJob = parsedJob;

        var baseVariants = strategies.Select(s => new MatrixVariantSpec(
            s,
            new TriEngineReplayOptions
            {
                RequestedJobId = requestedJob,
                EnableAcr = !args.ContainsKey("no-acr"),
                EnableTrust = !args.ContainsKey("no-trust"),
                EnableTimeline = !args.ContainsKey("no-timeline"),
                AcrDirectory = acrDir,
                BundledAcrDirectory = args.GetValueOrDefault("bundled-acr-dir"),
                RotationId = rotationId,
                EncounterTimelineJson = encTimeline,
                JobTimelineJson = jobTimeline,
                ModuleKey = encounterKey,
                DutiesDirectory = dutiesDir,
                LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
                MobilityPolicy = ParseMobilityPolicy(args.GetValueOrDefault("mobility-policy")),
                EnableDutyFlowApproach = args.ContainsKey("dutyflow-approach"),
            AutoApproachTargetInCombat = !args.ContainsKey("no-combat-approach"),
            EnableTimelineChoreography = !args.ContainsKey("no-choreography"),
                StrategyPresetId = s,
                DisableWaymarks = disableWaymarks,
                HighFidelity = args.ContainsKey("high-fidelity"),
            AsyncSolverEnabled = args.ContainsKey("async-solver"),
                MaxSimDurationMs = maxMs,
                CaptureFrameTrace = false,
            })).ToList();

        var variants = args.ContainsKey("expand-perspectives")
            ? TriAxisMatrixRunner.ExpandPerspectives(baseVariants)
            : baseVariants;

        var workers = args.TryGetValue("workers", out var wStr) && int.TryParse(wStr, out var w) && w > 1 ? w : 1;

        var cohortPath = args.GetValueOrDefault("cohort");
        var trainTapes = new List<EncounterTape>();
        var holdoutTapes = new List<EncounterTape>();
        var tapePaths = new Dictionary<EncounterTape, string>();

        if (!string.IsNullOrWhiteSpace(cohortPath))
        {
            var manifest = JsonSerializer.Deserialize<FflogsCohortManifest>(File.ReadAllText(cohortPath), PrettyJson)
                ?? throw new FormatException($"Failed to deserialize cohort manifest '{cohortPath}'.");
            encounterKey ??= manifest.EncounterKey;

            foreach (var e in manifest.Entries)
            {
                if (!string.Equals(e.Status, "fetched", StringComparison.OrdinalIgnoreCase))
                    continue;
                if (string.IsNullOrWhiteSpace(e.BundlePath) || !File.Exists(e.BundlePath))
                    continue;

                var tape = EncounterTapeBuilder.BuildFromFflogsFiles(
                    e.BundlePath,
                    encounterKey: encounterKey,
                    disableWaymarks: disableWaymarks);
                tapePaths[tape] = e.BundlePath;

                if (string.Equals(e.Split, "holdout", StringComparison.OrdinalIgnoreCase))
                    holdoutTapes.Add(tape);
                else
                    trainTapes.Add(tape);
            }

            if (trainTapes.Count == 0 && holdoutTapes.Count == 0)
                return FailUsage($"Cohort '{cohortPath}' contains no fetched fights.");
        }
        else
        {
            var fflogsPath = args.GetValueOrDefault("fflogs");
            if (string.IsNullOrWhiteSpace(fflogsPath))
                return FailUsage("Missing required --fflogs <path> or --cohort <cohort.json>.");

            var tape = EncounterTapeBuilder.BuildFromFflogsFiles(
                fflogsPath,
                args.GetValueOrDefault("augment"),
                encounterKey,
                disableWaymarks: disableWaymarks);
            tapePaths[tape] = fflogsPath;
            trainTapes.Add(tape);
        }

        var mode = (args.GetValueOrDefault("mode") ?? (holdoutTapes.Count > 0 ? "train-holdout" : "standard")).Trim().ToLowerInvariant();
        var matrixRunner = workers > 1
            ? new TriAxisMatrixRunner((tape, opts) => ExecuteWorkerSubprocess(tapePaths[tape], opts, encounterKey), workers)
            : new TriAxisMatrixRunner();

        TriAxisMatrixReport report;
        if (mode == "train-holdout")
        {
            if (holdoutTapes.Count == 0)
                return FailUsage("train-holdout mode requires holdout entries in --cohort.");

            var defaultPerspective = variants.Count > 0 && variants[0].Options.ExplicitPartyPosition != PartyPosition.None
                ? variants[0].Options.ExplicitPartyPosition
                : PartyPosition.D4;
            var perturbations = args.ContainsKey("with-perturbations")
                ? TriAxisMatrixRunner.BuildDefaultHoldoutPerturbations(defaultPerspective)
                : null;
            report = matrixRunner.RunTrainHoldout("strategy", trainTapes, holdoutTapes, variants, perturbations);
        }
        else if (mode == "cv")
        {
            var folds = args.TryGetValue("folds", out var fStr) && int.TryParse(fStr, out var fn) ? fn : 5;
            var allTapes = trainTapes.Concat(holdoutTapes).ToList();
            report = matrixRunner.RunCrossValidation("strategy", allTapes, variants, folds);
        }
        else
        {
            var allTapes = trainTapes.Concat(holdoutTapes).ToList();
            report = matrixRunner.Run("strategy", allTapes, variants);
        }

        if (args.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
            FflogsV2Client.WriteJsonAtomic(outPath, report);

        Console.WriteLine(
            $"MATRIX mode={report.EvaluationMode} winner={report.WinnerLabel} promoted={report.Promoted} " +
            $"overfitAlert={report.OverfitAlert} gap={report.GeneralizationGap?.ToString("P2", CultureInfo.InvariantCulture) ?? "n/a"} " +
            $"reason={report.WinnerReason} variants={report.Variants.Count}");
        return report.Promoted ? 0 : 1;
    }

    private sealed record WorkerOptionsPayload(
        string FflogsPath,
        string? EncounterKey,
        TriEngineReplayOptions Options);

    private static int RunMatrixWorkerSingle(Dictionary<string, string> args)
    {
        var outReport = args.GetValueOrDefault("out-report");
        if (string.IsNullOrWhiteSpace(outReport))
            return FailUsage("--worker-single requires --out-report <path>.");

        string? fflogsPath;
        string? encounterKey;
        TriEngineReplayOptions opts;

        if (args.TryGetValue("worker-options", out var optionsPath) && !string.IsNullOrWhiteSpace(optionsPath))
        {
            var payload = JsonSerializer.Deserialize<WorkerOptionsPayload>(File.ReadAllText(optionsPath), PrettyJson)
                ?? throw new FormatException($"Invalid worker options JSON '{optionsPath}'.");
            fflogsPath = payload.FflogsPath;
            encounterKey = payload.EncounterKey ?? payload.Options.ModuleKey;
            opts = payload.Options with { CaptureFrameTrace = false };
        }
        else
        {
            fflogsPath = args.GetValueOrDefault("fflogs");
            if (string.IsNullOrWhiteSpace(fflogsPath))
                return FailUsage("--worker-single requires --fflogs <path> or --worker-options <path>.");

            encounterKey = args.GetValueOrDefault("encounter") ?? args.GetValueOrDefault("module");
            var strategy = args.GetValueOrDefault("strategy") ?? "game8";
            JobId? requestedJob = null;
            if (args.TryGetValue("job", out var jobStr) && Enum.TryParse<JobId>(jobStr, true, out var pj))
                requestedJob = pj;

            var pos = ReplayInputLoader.ParsePartyPosition(args.GetValueOrDefault("pos"));
            AllyPerturbationSpec? pert = null;
            if (args.TryGetValue("perturbation", out var pertRaw) && !string.IsNullOrWhiteSpace(pertRaw))
                pert = JsonSerializer.Deserialize<AllyPerturbationSpec>(pertRaw, PrettyJson);

            opts = new TriEngineReplayOptions
            {
                RequestedJobId = requestedJob,
                ExplicitPartyPosition = pos,
                EnableAcr = !args.ContainsKey("no-acr"),
                EnableTrust = !args.ContainsKey("no-trust"),
                EnableTimeline = !args.ContainsKey("no-timeline"),
                AcrDirectory = args.GetValueOrDefault("acr-dir") ?? ResolveDefaultAcrDir(),
                BundledAcrDirectory = args.GetValueOrDefault("bundled-acr-dir"),
                RotationId = args.GetValueOrDefault("rotation"),
                EncounterTimelineJson = args.GetValueOrDefault("encounter-timeline"),
                JobTimelineJson = args.GetValueOrDefault("job-timeline"),
                ModuleKey = encounterKey,
                DutiesDirectory = ResolveDutiesDirectory(args.GetValueOrDefault("packs")),
                LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
                MobilityPolicy = ParseMobilityPolicy(args.GetValueOrDefault("mobility-policy")),
                EnableDutyFlowApproach = args.ContainsKey("dutyflow-approach"),
            AutoApproachTargetInCombat = !args.ContainsKey("no-combat-approach"),
            EnableTimelineChoreography = !args.ContainsKey("no-choreography"),
                StrategyPresetId = strategy,
                DisableWaymarks = args.ContainsKey("no-waymarks"),
                HighFidelity = args.ContainsKey("high-fidelity"),
            AsyncSolverEnabled = args.ContainsKey("async-solver"),
                MaxSimDurationMs = args.TryGetValue("max-ms", out var maxMsStr) && long.TryParse(maxMsStr, out var mm) ? mm : 0L,
                Perturbation = pert,
                CaptureFrameTrace = false,
            };
        }

        var tape = EncounterTapeBuilder.BuildFromFflogsFiles(
            fflogsPath,
            args.GetValueOrDefault("augment"),
            encounterKey,
            opts.StrategyPresetId ?? "game8",
            disableWaymarks: opts.DisableWaymarks);

        var report = new TriEngineReplayRunner().Run(tape, opts);
        FflogsV2Client.WriteJsonAtomic(outReport, report);
        return 0;
    }

    private static TriEngineReplayReport ExecuteWorkerSubprocess(
        string fflogsPath,
        TriEngineReplayOptions opts,
        string? encounterKey)
    {
        var tmpOut = Path.Combine(Path.GetTempPath(), $"ae4_cr_worker_{Guid.NewGuid():N}.json");
        var tmpOpts = Path.Combine(Path.GetTempPath(), $"ae4_cr_worker_opts_{Guid.NewGuid():N}.json");
        try
        {
            // 经临时 JSON 文件完整透传全部 TriEngineReplayOptions 字段（避免命令行长度限制与字段丢失）。
            var serializableOpts = opts with { ModuleInstance = null, CaptureFrameTrace = false };
            FflogsV2Client.WriteJsonAtomic(tmpOpts, new WorkerOptionsPayload(fflogsPath, encounterKey, serializableOpts));

            var entryDll = typeof(Program).Assembly.Location;
            var psi = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardError = true,
            };
            psi.ArgumentList.Add(entryDll);
            psi.ArgumentList.Add("matrix");
            psi.ArgumentList.Add("--worker-single");
            psi.ArgumentList.Add("--worker-options");
            psi.ArgumentList.Add(tmpOpts);
            psi.ArgumentList.Add("--out-report");
            psi.ArgumentList.Add(tmpOut);

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start matrix worker subprocess.");
            var errTask = proc.StandardError.ReadToEndAsync();
            if (!proc.WaitForExit((int)TimeSpan.FromMinutes(10).TotalMilliseconds))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                throw new TimeoutException($"Matrix worker timed out after 10 minutes for '{fflogsPath}'.");
            }
            var err = errTask.GetAwaiter().GetResult();
            if (proc.ExitCode != 0 || !File.Exists(tmpOut))
            {
                throw new InvalidOperationException($"Matrix worker failed (exit={proc.ExitCode}): {err}");
            }

            return JsonSerializer.Deserialize<TriEngineReplayReport>(File.ReadAllText(tmpOut), PrettyJson)
                ?? throw new FormatException("Worker subprocess produced invalid JSON report.");
        }
        finally
        {
            if (File.Exists(tmpOut))
            {
                try { File.Delete(tmpOut); } catch { }
            }
            if (File.Exists(tmpOpts))
            {
                try { File.Delete(tmpOpts); } catch { }
            }
        }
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

    private static int RunFourAxisBench(Dictionary<string, string> args)
    {
        var filter = args.GetValueOrDefault("scenario");
        var report = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions
        {
            ScenarioFilter = filter,
        });

        if (report.TotalScenarios == 0)
            return FailUsage($"No built-in four-axis benchmark scenario matched --scenario '{filter}'.");

        if (args.TryGetValue("out", out var outPath) && !string.IsNullOrWhiteSpace(outPath))
            ReplayTraceExporter.WriteFourAxisBenchmarkSuiteFile(outPath, report);

        if (args.ContainsKey("json"))
        {
            Console.WriteLine(FourAxisBenchmarkFormatter.ToJson(report, indented: true));
        }
        else if (!args.ContainsKey("quiet"))
        {
            Console.WriteLine(FourAxisBenchmarkFormatter.FormatScoreboard(report));
        }

        return report.Passed ? 0 : 1;
    }

    private static int RunFixtureExport(Dictionary<string, string> args)
    {
        if (!args.TryGetValue("combat-log", out var input) || !input.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase)
            || !args.TryGetValue("out-file", out var output) || !output.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || !long.TryParse(args.GetValueOrDefault("from-ms"), CultureInfo.InvariantCulture, out var from)
            || !long.TryParse(args.GetValueOrDefault("to-ms"), CultureInfo.InvariantCulture, out var to)
            || from < 0 || to <= from)
            return FailUsage("Specify --combat-log <path.jsonl> --from-ms <ms> --to-ms <ms> --out-file <new.zip>.");
        if (new FileInfo(input).Length > ReplayInputLoader.DefaultMaxCombatLogFileBytes)
            throw new InvalidDataException("Combat log exceeds the replay input limit.");

        var archive = CombatLogFixture.CreateArchive(File.ReadAllText(input), from, to);
        var path = Path.GetFullPath(output);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write))
            stream.Write(archive);
        Console.WriteLine($"Created {archive.Length} byte replay fixture in {path}");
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

        var dutiesDir = ResolveDutiesDirectory(args.GetValueOrDefault("packs"));
        var replayOptions = new CombatReplayOptions
        {
            PerspectivePosition = pos,
            ModuleKey = moduleKey,
            DutiesDirectory = dutiesDir,
            LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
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

        if (report.FourAxisReport is not null
            && args.TryGetValue("out-four-axis", out var outFourAxis)
            && !string.IsNullOrWhiteSpace(outFourAxis))
        {
            ReplayTraceExporter.WriteFourAxisReportFile(outFourAxis, report.FourAxisReport);
        }

        Console.WriteLine(
            $"REPLAY fight={report.FightKey} module={report.ModuleKey} pos={report.PerspectivePosition} " +
            $"strat={report.StrategyPresetId} avoidableHits={report.Metrics.AvoidableHits} " +
            $"unavoidableHits={report.Metrics.UnavoidableHits} meleeOutSec={report.Metrics.MeleeOutOfRangeSec:F2} " +
            $"moveDist={report.Metrics.TotalMoveDistanceYalms:F2}y avgScriptUs={report.Metrics.AvgScriptFrameUs:F1} " +
            $"steadyAllocB={report.Metrics.SteadyStateAllocBytes}");

        if (report.FourAxisReport is not null && args.ContainsKey("print-four-axis"))
            Console.WriteLine(FourAxisReportFormatter.FormatTextSummary(report.FourAxisReport));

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
        var dutiesDir = ResolveDutiesDirectory(args.GetValueOrDefault("packs"));
        var moduleKey = args.GetValueOrDefault("module");

        var optA = new CombatReplayOptions
        {
            PerspectivePosition = posA,
            ModuleKey = moduleKey,
            DutiesDirectory = dutiesDir,
            LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
            StrategyPresetId = stratA,
            CaptureFrameTrace = false,
        };
        var optB = new CombatReplayOptions
        {
            PerspectivePosition = posB,
            ModuleKey = moduleKey,
            DutiesDirectory = dutiesDir,
            LuminaSqpackPath = args.GetValueOrDefault("lumina-sqpack"),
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

    private static MobilityExecutionPolicy? ParseMobilityPolicy(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        return Enum.TryParse<MobilityExecutionPolicy>(raw.Trim(), ignoreCase: true, out var policy)
            ? policy
            : throw new ArgumentException($"Invalid --mobility-policy value '{raw}'. Expected conservative, aggressive, or disabled.");
    }

    private static string? ResolveDutiesDirectory(string? explicitDir) =>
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

    private static bool TryParseArgs(ReadOnlySpan<string> args, out Dictionary<string, string> dict, out string? error)
    {
        dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        error = null;
        for (var i = 0; i < args.Length; i++)
        {
            var token = args[i];
            if (!token.StartsWith("--", StringComparison.Ordinal))
            {
                error = $"Unexpected positional argument: '{token}'.";
                return false;
            }

            var key = token[2..];
            if (string.IsNullOrWhiteSpace(key))
            {
                error = "Empty flag '--' is not allowed.";
                return false;
            }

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

        return true;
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
              fetch                 --report <url|code:fightId> | --encounter <id> [--realm cn|global] [--out-dir <dir>] [--out-file <path>] [--start-ms <ms>] [--end-ms <ms>] [--force]
              fetch-cohort          --encounter <id> [--encounter-key <slug>] [--realm cn|global] [--count >=20] [--train-ratio 0.70] [--max-per-report 2] [--require-zero-death-role <role>] [--out-dir <dir>] [--manifest <path>] [--credentials <path>] [--resume] [--force]
              mine-turret-analysis  --cohort <cohort.json> --split train --encounter <slug> --encounter-timeline <path> --out <turret-analysis.json> [--job <JobId>] [--bucket-ms 1000] [--no-waymarks]
              tri-replay            --fflogs <path> | --combat-log <path> [--encounter <key>] [--job <JobId>] [--strategy <id>] [--lumina-sqpack <path>] [--mobility-policy conservative|aggressive|disabled] [--dutyflow-approach] [--no-combat-approach] [--no-choreography] [--no-waymarks] [--high-fidelity] [--step-ms <ms>] [--diff-live] [--acr-dir <dir>] [--out-report <path>] [--no-trace] [--out-four-axis <path>] [--print-four-axis]
              matrix                (--fflogs <path> | --cohort <cohort.json>) [--mode standard|train-holdout|cv] [--folds 5] [--encounter <key>] [--strategies game8,cn-pug,naur] [--lumina-sqpack <path>] [--mobility-policy conservative|aggressive|disabled] [--dutyflow-approach] [--no-combat-approach] [--no-choreography] [--expand-perspectives] [--with-perturbations] [--high-fidelity] [--workers <N>] [--worker-single] [--out <path>]
              waymarks              --encounter <key> [--strategy <id>]
              replay                --fflogs <path> [--augment <path>] [--module <key>] [--pos D1] [--strategy game8] [--lumina-sqpack <path>] [--out-report <path>] [--out-log <path>] [--out-trace <path>] [--out-four-axis <path>] [--print-four-axis]
              export-fixture        --combat-log <path.jsonl> --from-ms <ms> --to-ms <ms> --out-file <new.zip>
              replay-log            --combat-log <path> [--module <key>] [--pos D1] [--strategy game8] [--out-report <path>] [--out-trace <path>] [--out-four-axis <path>] [--print-four-axis]
              compare               --fflogs <path> [--strat-a game8] [--strat-b moogle] [--pos D1] [--lumina-sqpack <path>] [--out <path>]
              four-axis-bench       [--scenario <S1..S6|id>] [--out <path>] [--json] [--quiet]
            """);
    }
}
