using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// <c>eval-acr</c> 跨职业纯优先级 ACR 自动化评测与防退化对比命令：
/// 支持 <c>mch</c> / <c>pct</c> / <c>war</c> / <c>whm</c> / <c>bard</c> 在多战斗轴（木桩/高难副本/双目标/三目标）
/// 与多种子下的个人预期伤害、团辅贡献、爆发对齐率、充能溢出与浪费统计，并输出 JSON/Markdown 与 <c>--compare</c> 报告。
/// </summary>
public static class EvalAcrCommand
{
    private const ulong PlayerObjectId = 1;
    private const ulong DummyObjectId = 10;
    private const long StepMs = 100;

    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record JobProfile(
        string Key,
        JobId JobId,
        JobRole Role,
        string FolderName,
        string RotationKey,
        byte MaxLevel = 100);

    private sealed record ScenarioSpec(
        string Id,
        string Mode,
        string ScheduleName,
        long DurationMs,
        int TargetCount,
        StressProfileKind StressProfile = StressProfileKind.None);

    private static readonly ScenarioSpec[] DefaultScenarios =
    [
        new("free-390", "reactive", "free", 390_000, 1),
        new("lindwurm", "timeline", "lindwurm", 390_000, 1),
        new("m1s", "timeline", "m1s", 515_900, 1),
        new("m2s", "timeline", "m2s", 573_300, 2),
        new("m3s", "timeline", "m3s", 628_300, 1),
        new("aoe-3target", "reactive", "free", 120_000, 3),
    ];

    private static readonly ScenarioSpec[] StressScenarios =
    [
        new("stress-long-move", "reactive", "free", 240_000, 1, StressProfileKind.LongMove),
        new("stress-buff-drift", "reactive", "free", 390_000, 1, StressProfileKind.BuffDrift),
        new("stress-add-execute", "reactive", "free", 240_000, 2, StressProfileKind.AddExecute),
        new("stress-melee-disengage", "reactive", "free", 240_000, 1, StressProfileKind.MeleeDisengage),
    ];

    /// <summary>执行 <c>eval-acr</c> 多场景多种子评估并输出对比报告与退出码。</summary>
    public static (int ExitCode, AcrEvalReport? Report) Run(
        string jobKey,
        string? explicitAcrDir,
        string? schedulesDir,
        IReadOnlyList<ulong> seeds,
        IReadOnlySet<string>? scenarioFilter,
        string tag,
        string? jsonPath,
        string? markdownPath,
        string? comparePath,
        bool failBelowBaseline,
        IReadOnlyDictionary<string, string>? settingOverrides = null,
        int workers = 1,
        Action<LoadedRotation>? preEnableHook = null,
        bool quiet = false,
        string suite = "default",
        string? tapeDir = null)
    {
        var normalizedSuite = string.IsNullOrWhiteSpace(suite)
            ? "default"
            : suite.Trim().ToLowerInvariant();
        if (normalizedSuite is not ("default" or "stress" or "all"))
        {
            Console.Error.WriteLine($"error: invalid --suite '{suite}'; expected 'default', 'stress', or 'all'.");
            return (2, null);
        }

        if (workers <= 0)
        {
            Console.Error.WriteLine($"error: invalid --workers '{workers}'; expected a positive integer.");
            return (2, null);
        }

        var profile = ResolveProfile(jobKey);
        if (profile is null)
        {
            Console.Error.WriteLine($"error: unsupported --job '{jobKey}'. Expected one of: mch, pct, war, pld, drk, gnb, whm, sch, ast, sge, bard, dnc, blm, smn, rdm, blu, bst, mnk, drg, nin, sam, rpr, vpr.");
            return (2, null);
        }

        if (seeds.Count == 0)
        {
            Console.Error.WriteLine("error: --seeds must contain at least one positive seed.");
            return (2, null);
        }

        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (resolvedAcrDir is null)
        {
            Console.Error.WriteLine($"error: ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
            return (2, null);
        }

        var jobFolder = ResolveJobFolder(resolvedAcrDir, profile.FolderName);
        if (jobFolder is null)
        {
            Console.Error.WriteLine($"error: {profile.FolderName} folder not found under '{resolvedAcrDir}'.");
            return (2, null);
        }

        var resolvedSchedulesDir = ResolveSchedulesDir(schedulesDir);
        if (resolvedSchedulesDir is null || !Directory.Exists(resolvedSchedulesDir))
        {
            Console.Error.WriteLine($"error: Schedules directory not found ({schedulesDir ?? "test/AEAssist4.Simulation/Schedules"}).");
            return (2, null);
        }

        FightSchedules.LoadDirectory(resolvedSchedulesDir);

        ScenarioSpec[] candidateScenarios = normalizedSuite switch
        {
            "default" => DefaultScenarios,
            "stress" => StressScenarios,
            _ => [.. DefaultScenarios, .. StressScenarios],
        };

        var selectedScenarios = scenarioFilter is { Count: > 0 }
            ? candidateScenarios.Where(s => scenarioFilter.Contains(s.Id) || scenarioFilter.Contains($"{s.Id}:{s.Mode}")).ToArray()
            : candidateScenarios;
        if (selectedScenarios.Length == 0)
        {
            var matchedStress = normalizedSuite == "default"
                && scenarioFilter is { Count: > 0 }
                && StressScenarios.Any(s => scenarioFilter.Contains(s.Id) || scenarioFilter.Contains($"{s.Id}:{s.Mode}"));
            Console.Error.WriteLine(matchedStress
                ? "error: no scenarios matched --scenarios filter (stress-* scenarios require --suite stress or --suite all)."
                : "error: no scenarios matched --scenarios filter.");
            return (2, null);
        }

        AcrEvalReport? baselineReport = null;
        if (!string.IsNullOrWhiteSpace(comparePath))
        {
            if (!File.Exists(comparePath))
            {
                Console.Error.WriteLine($"error: --compare baseline file not found: '{comparePath}'.");
                return (2, null);
            }

            baselineReport = JsonSerializer.Deserialize<AcrEvalReport>(File.ReadAllText(comparePath), JsonOptions);
        }

        List<AcrScenarioMetrics> scenarioMetrics;
        if (workers > 1 && selectedScenarios.Length > 1 && preEnableHook is null)
        {
            scenarioMetrics = RunScenariosWithWorkerProcesses(
                profile,
                resolvedAcrDir,
                resolvedSchedulesDir,
                seeds,
                selectedScenarios,
                tag,
                settingOverrides,
                workers,
                normalizedSuite);
        }
        else
        {
            scenarioMetrics = new List<AcrScenarioMetrics>(selectedScenarios.Length);
            foreach (var scenario in selectedScenarios)
            {
                var seedRuns = new List<SingleRunResult>(seeds.Count);
                foreach (var seed in seeds)
                    seedRuns.Add(RunSingleScenario(profile, jobFolder, scenario, seed, settingOverrides, preEnableHook));

                scenarioMetrics.Add(AggregateSeeds(profile, scenario, seeds, seedRuns));
            }
        }

        var aggregate = ComputeAggregate(scenarioMetrics);
        var baselineDiff = baselineReport is not null
            ? ComputeBaselineDiff(comparePath!, aggregate, scenarioMetrics, baselineReport)
            : null;

        var report = new AcrEvalReport(
            Job: profile.Key,
            Tag: tag,
            AcrDirectory: resolvedAcrDir,
            Seeds: seeds,
            Aggregate: aggregate,
            Scenarios: scenarioMetrics,
            BaselineDiff: baselineDiff);

        if (!string.IsNullOrWhiteSpace(jsonPath))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(jsonPath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(jsonPath, JsonSerializer.Serialize(report, JsonOptions));
        }

        var markdown = RenderMarkdown(report);
        if (!string.IsNullOrWhiteSpace(markdownPath))
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(markdownPath));
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(markdownPath, markdown);
        }

        if (!quiet)
            PrintConsoleSummary(report);

        if (!string.IsNullOrWhiteSpace(tapeDir) && Directory.Exists(tapeDir))
        {
            RunTapeDirectoryEvaluation(tapeDir, profile, resolvedAcrDir, quiet);
        }

        if (failBelowBaseline && baselineReport is not null)
        {
            var regressed = aggregate.TotalFailedActions > 0
                || aggregate.MeanContribution < baselineReport.Aggregate.MeanContribution * 0.997
                || aggregate.MeanRatedPotencyPerSec < baselineReport.Aggregate.MeanRatedPotencyPerSec * 0.997
                || aggregate.MeanSupportWindowShare < baselineReport.Aggregate.MeanSupportWindowShare - 0.005;
            if (regressed)
            {
                Console.Error.WriteLine(
                    $"error: eval-acr --fail-below-baseline triggered for '{profile.Key}' " +
                    $"(contrib={aggregate.MeanContribution:F1} vs base={baselineReport.Aggregate.MeanContribution:F1}, " +
                    $"rPPS={aggregate.MeanRatedPotencyPerSec:F2} vs base={baselineReport.Aggregate.MeanRatedPotencyPerSec:F2}, " +
                    $"supp={aggregate.MeanSupportWindowShare:P2} vs base={baselineReport.Aggregate.MeanSupportWindowShare:P2}, " +
                    $"failed={aggregate.TotalFailedActions}).");
                return (1, report);
            }
        }

        return (aggregate.TotalFailedActions == 0 ? 0 : 1, report);
    }

    private static void RunTapeDirectoryEvaluation(
        string tapeDir,
        JobProfile profile,
        string resolvedAcrDir,
        bool quiet)
    {
        var runner = new AEAssist4.CombatReplay.Engine.TriEngineReplayRunner();
        foreach (var path in Directory.EnumerateFiles(tapeDir, "*.json", SearchOption.AllDirectories)
                     .OrderBy(static p => p, StringComparer.OrdinalIgnoreCase))
        {
            if (path.EndsWith(".augment.json", StringComparison.OrdinalIgnoreCase)
                || path.EndsWith(".replay-augment.json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var tape = AEAssist4.CombatReplay.Data.EncounterTapeBuilder.BuildFromFflogsFiles(path);
            var rep = runner.Run(tape, new AEAssist4.CombatReplay.Engine.TriEngineReplayOptions
            {
                RequestedJobId = profile.JobId,
                AcrDirectory = resolvedAcrDir,
                EnableAcr = true,
                CaptureFrameTrace = false,
            });
            if (!quiet)
            {
                Console.WriteLine(
                    $"TAPE-EVAL file={Path.GetFileName(path)} enc={rep.EncounterKey} " +
                    $"sub={rep.Substitution.SubstituteJobId}->{rep.Substitution.Target.PartyPosition}({rep.Substitution.Fidelity}) " +
                    $"acr={rep.AcrLoaded} hits={rep.Scorecard.UnplannedHits} " +
                    $"uptime={rep.Scorecard.ActiveGcdUptime:P1} epps={rep.Scorecard.EffectivePotencyPerSec:F1} " +
                    $"mit={rep.Scorecard.MitigationCoverageRate:P0} interrupts={rep.Scorecard.CastInterrupts} " +
                    $"deltaGcd={rep.GhostComparison.DeltaGcdCount}");
            }
        }
    }

    /// <summary>运行自定义单场景多参数评估。</summary>
    internal static AcrEvalReport RunCustomScenarios(
        string jobKey,
        string? explicitAcrDir,
        string? schedulesDir,
        IReadOnlyList<ulong> seeds,
        IReadOnlyList<(string Id, string Mode, string ScheduleName, long DurationMs, int TargetCount)> customScenarios,
        IReadOnlyDictionary<string, string>? settingOverrides = null,
        Action<LoadedRotation>? preEnableHook = null)
    {
        var profile = ResolveProfile(jobKey)
            ?? throw new ArgumentException($"Unsupported job '{jobKey}'.", nameof(jobKey));
        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir)
            ?? throw new DirectoryNotFoundException($"ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
        var jobFolder = ResolveJobFolder(resolvedAcrDir, profile.FolderName)
            ?? throw new DirectoryNotFoundException($"{profile.FolderName} folder not found under '{resolvedAcrDir}'.");
        var resolvedSchedulesDir = ResolveSchedulesDir(schedulesDir)
            ?? throw new DirectoryNotFoundException($"Schedules directory not found ({schedulesDir ?? "test/AEAssist4.Simulation/Schedules"}).");
        FightSchedules.LoadDirectory(resolvedSchedulesDir);

        var scenarioMetrics = new List<AcrScenarioMetrics>(customScenarios.Count);
        foreach (var item in customScenarios)
        {
            var scenario = new ScenarioSpec(item.Id, item.Mode, item.ScheduleName, item.DurationMs, item.TargetCount);
            var seedRuns = new List<SingleRunResult>(seeds.Count);
            foreach (var seed in seeds)
                seedRuns.Add(RunSingleScenario(profile, jobFolder, scenario, seed, settingOverrides, preEnableHook));
            scenarioMetrics.Add(AggregateSeeds(profile, scenario, seeds, seedRuns));
        }

        var aggregate = ComputeAggregate(scenarioMetrics);
        return new AcrEvalReport(
            Job: profile.Key,
            Tag: "worker-custom",
            AcrDirectory: resolvedAcrDir,
            Seeds: seeds,
            Aggregate: aggregate,
            Scenarios: scenarioMetrics,
            BaselineDiff: null);
    }

    private static List<AcrScenarioMetrics> RunScenariosWithWorkerProcesses(
        JobProfile profile,
        string resolvedAcrDir,
        string resolvedSchedulesDir,
        IReadOnlyList<ulong> seeds,
        ScenarioSpec[] selectedScenarios,
        string tag,
        IReadOnlyDictionary<string, string>? settingOverrides,
        int workers,
        string suite)
    {
        var effectiveWorkers = Math.Min(workers, selectedScenarios.Length);
        var chunks = Enumerable.Range(0, effectiveWorkers)
            .Select(_ => new List<ScenarioSpec>())
            .ToArray();
        for (var i = 0; i < selectedScenarios.Length; i++)
            chunks[i % effectiveWorkers].Add(selectedScenarios[i]);

        var seedsCsv = string.Join(',', seeds);
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae-eval-workers-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var tasks = new Task<AcrEvalReport>[effectiveWorkers];
            for (var w = 0; w < effectiveWorkers; w++)
            {
                var workerIndex = w;
                var chunk = chunks[w];
                var chunkJson = Path.Combine(tempDir, $"worker-{workerIndex}.json");
                var scenariosCsv = string.Join(',', chunk.Select(static s => $"{s.Id}:{s.Mode}"));

                var childArgs = new List<string>
                {
                    "eval-acr",
                    "--job", profile.Key,
                    "--acr-dir", resolvedAcrDir,
                    "--schedules-dir", resolvedSchedulesDir,
                    "--seeds", seedsCsv,
                    "--scenarios", scenariosCsv,
                    "--suite", suite,
                    "--tag", tag,
                    "--workers", "1",
                    "--json", chunkJson,
                };
                if (settingOverrides is not null)
                {
                    foreach (var kv in settingOverrides)
                    {
                        childArgs.Add("--setting");
                        childArgs.Add($"{kv.Key}={kv.Value}");
                    }
                }

                tasks[w] = Task.Run(async () =>
                {
                    var (exitCode, _, stderr) = await EvalWorkerCommand.RunChildValidatorAsync(childArgs).ConfigureAwait(false);
                    if ((exitCode != 0 && exitCode != 1) || !File.Exists(chunkJson))
                        throw new InvalidOperationException($"eval-acr child worker {workerIndex} failed (exit={exitCode}): {stderr}");

                    var childReport = JsonSerializer.Deserialize<AcrEvalReport>(await File.ReadAllTextAsync(chunkJson).ConfigureAwait(false), JsonOptions)
                        ?? throw new InvalidOperationException($"Failed to deserialize eval-acr child report '{chunkJson}'.");
                    return childReport;
                });
            }

            Task.WaitAll(tasks);

            var byKey = new Dictionary<string, AcrScenarioMetrics>(StringComparer.OrdinalIgnoreCase);
            foreach (var t in tasks)
            {
                foreach (var sm in t.Result.Scenarios)
                    byKey[$"{sm.ScenarioId}:{sm.Mode}"] = sm;
            }

            var merged = new List<AcrScenarioMetrics>(selectedScenarios.Length);
            foreach (var scen in selectedScenarios)
            {
                var key = $"{scen.Id}:{scen.Mode}";
                if (!byKey.TryGetValue(key, out var item))
                    throw new InvalidOperationException($"Missing scenario '{key}' from eval-acr worker output.");
                merged.Add(item);
            }

            return merged;
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private sealed record SingleRunResult(
        long DurationMs,
        long ActiveMs,
        double TotalPotency,
        double TotalRatedPotency,
        double TotalExpectedDamage,
        double PartyBuffDamage,
        double PotencyInSupportWindow,
        double GcdCastsPerMin,
        double GcdUptime,
        int FailedActionCount,
        Dictionary<string, double> JobMetrics,
        Dictionary<string, double> CastsPerMin);

    private static SingleRunResult RunSingleScenario(
        JobProfile profile,
        string jobFolder,
        ScenarioSpec scenario,
        ulong seed,
        IReadOnlyDictionary<string, string>? settingOverrides,
        Action<LoadedRotation>? preEnableHook = null)
    {
        var schedule = FightSchedules.Resolve(scenario.ScheduleName);
        var durationMs = scenario.DurationMs;
        var timelineForAcr = string.Equals(scenario.Mode, "timeline", StringComparison.OrdinalIgnoreCase)
            ? schedule.Timeline
            : null;

        var tempConfigDir = Path.Combine(Path.GetTempPath(), $"ae-eval-{profile.Key}-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);

        try
        {
            var jobDefinition = JobCatalog.For(profile.JobId)
                ?? throw new InvalidOperationException($"{profile.FolderName} job definition is missing.");

            var stressDriver = AcrStressFixtures.CreateDriver(scenario.StressProfile);
            var world = new SimulatedCombatWorld();
            world.DeclareProcSeed(seed);
            world.SetPlayer(SimulatedPlayer.Default with { Job = profile.JobId, Level = profile.MaxLevel, Role = profile.Role });
            world.SetCombatStats(RealisticLevel100Stats);
            world.DeclareParty(AcrStressFixtures.CreatePartySpec(scenario.StressProfile));
            world.DeclareRange(jobDefinition.World.ActionsForLevel(profile.MaxLevel));
            world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
            world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
            world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
            world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
            world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
            world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
            if (jobDefinition.World.Potion is { } potion)
            {
                world.Declare(potion);
                world.SetPotionItemId(potion.ActionId);
            }

            if (profile.JobId == JobId.Pictomancer)
            {
                world.SetGauge(new JobGaugePayload
                {
                    Kind = JobGaugeKind.Pictomancer,
                    SchemaVersion = 1,
                    Pictomancer = new PictomancerGauge(
                        0,
                        0,
                        PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                        PictomancerCreatureFlags.None),
                });
            }
            else if (profile.JobId != JobId.BlueMage)
            {
                world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());
            }

            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });

            var party = BuildParty(profile.JobId, profile.Role);
            world.SetParty(party);

            if (schedule.Timeline.Targets.Count > 0)
            {
                world.SetEntities(BuildEntitiesWithoutHostiles(world.Player, party));
                world.SetSchedule(schedule);
                if (world.CurrentTargetObjectId is { } initialTarget)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, initialTarget, CombatEntityCategory.Hostile);
            }
            else
            {
                var hostiles = BuildDummyHostiles(scenario.TargetCount);
                world.SetEntities([new SimEntity(BuildPlayerSnapshot(world.Player), "SimPlayer"), .. hostiles, .. BuildPartyEntities(party)]);
                world.SetCurrentTarget(DummyObjectId);
                world.SetUserTargetObservation(TargetObservationOrigin.User, DummyObjectId, CombatEntityCategory.Hostile);
                world.SetSchedule(schedule);
            }

            stressDriver?.ApplySetup(world);

            var hasScheduleTimeline = schedule.LengthMs > 0
                || schedule.Segments.Count > 0
                || schedule.Timeline.Targets.Count > 0;

            var host = new MockDalamudHost(world, tempConfigDir);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);

            using var core = CoreEntry.Initialize(services, overrides =>
            {
                overrides.AddSingleton(world);
                SimulatorEnvironment.Apply(overrides, world);
                overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
                RemoveService(overrides, typeof(ICombatTimeline));
                overrides.AddSingleton<ICombatTimeline>(new StaticCombatTimeline(timelineForAcr));
            });

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;
            config.TargetSelector.KeepCurrentTarget = false;
            config.TargetSelector.ExcludeTrainingDummies = false;

            var acrRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(jobFolder)) ?? jobFolder;
            var manager = App.Resolve<RotationManager>();
            var warmupAcrDir = Path.Combine(tempConfigDir, "empty-acr");
            Directory.CreateDirectory(warmupAcrDir);
            manager.SetAcrRootDirectory(warmupAcrDir);
            host.MockFramework.TriggerFrame();

            manager.SetAcrRootDirectory(acrRoot);
            manager.ReloadAll([jobFolder]);

            if (!manager.SelectRotationByKey(profile.RotationKey))
                throw new InvalidOperationException($"Failed to select rotation '{profile.RotationKey}'.");

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            ApplySettingOverrides(manager.Snapshot.CurrentRotation?.Ui, settingOverrides, profile.RotationKey);
            host.MockFramework.TriggerFrame();
            if (manager.Snapshot.CurrentRotation is { } loadedRotation)
                preEnableHook?.Invoke(loadedRotation);
            combat.IsEnabled = true;

            var actionNames = new Dictionary<uint, string>();
            var gcdActionIds = new HashSet<uint>();
            foreach (var spec in jobDefinition.World.ActionsForLevel(100))
            {
                if (spec.Kind == SimulatedActionKind.Gcd)
                    gcdActionIds.Add(spec.ActionId);
            }

            foreach (ref readonly var actionState in combat.Snapshot.LastFrame.ActionStates.Span)
                actionNames.TryAdd(actionState.CanonicalId, actionState.ActionKey.Value);

            var tracker = new JobTracker(profile.JobId);
            var failedActions = 0;
            var sawWorldFailure = false;

            for (long elapsed = 0; elapsed < durationMs; elapsed += StepMs)
            {
                stressDriver?.BeforeTick(world);

                if (world.CurrentTargetObjectId is { } tid)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, tid, CombatEntityCategory.Hostile);

                world.Advance(StepMs);
                if (!hasScheduleTimeline)
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                for (var eval = 0; eval < 2; eval++)
                    host.MockFramework.TriggerFrame();

                if (world.LastFailureActionId != 0 && !sawWorldFailure)
                {
                    sawWorldFailure = true;
                    failedActions++;
                }

                tracker.SampleFrame(world, combat.Snapshot.LastFrame);
            }

            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            var activeMs = Math.Max(1L, world.ActiveMs);
            var totalMinutes = activeMs / 60_000.0;

            var actionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var gcdCasts = 0;
            foreach (var (_, id) in world.UseLog)
            {
                if (actionNames.TryGetValue(id, out var name))
                    actionCounts[name] = actionCounts.GetValueOrDefault(name) + 1;
                if (gcdActionIds.Contains(id))
                    gcdCasts++;
            }

            var castsPerMin = actionCounts.ToDictionary(
                static kv => kv.Key,
                kv => kv.Value / totalMinutes,
                StringComparer.Ordinal);

            var jobMetrics = tracker.FinalizeMetrics(world, activeMs);

            return new SingleRunResult(
                DurationMs: durationMs,
                ActiveMs: activeMs,
                TotalPotency: world.TotalPotency,
                TotalRatedPotency: world.TotalRatedPotency,
                TotalExpectedDamage: world.TotalExpectedDamage,
                PartyBuffDamage: world.PartyBuffDamage,
                PotencyInSupportWindow: world.PotencyInSupportWindow,
                GcdCastsPerMin: gcdCasts / totalMinutes,
                GcdUptime: Math.Min(1.0, gcdCasts * 2500.0 / activeMs),
                FailedActionCount: failedActions,
                JobMetrics: jobMetrics,
                CastsPerMin: castsPerMin);
        }
        finally
        {
            try { Directory.Delete(tempConfigDir, recursive: true); } catch { }
        }
    }

    private sealed class JobTracker
    {
        private readonly JobId _job;
        private int _lastUseIndex;

        // 机工溢出/浪费
        private long _dcCmOvercapMs;
        private long _drillOvercapMs;

        // 画家溢出/浪费
        private long _livingMuseOvercapMs;
        private int _expiredProcs;
        private bool _prevStarryReady;
        private bool _prevRainbowReady;
        private bool _prevSubtractive;
        private bool _prevMonochrome;

        // 战士溢出与覆盖率
        private long _infuriateOvercapMs;
        private long _onslaughtOvercapMs;
        private int _surgeSamples;
        private int _surgeActive;

        // 白魔 DoT/百合/圣视浪费
        private long _lilyOvercapMs;
        private int _expiredSacredSight;
        private bool _prevSacredSight;
        private bool _sawFirstDia;
        private int _diaSamples;
        private int _diaActive;

        // 诗人覆盖率与浪费
        private bool _firstSong;
        private int _songSamples;
        private int _songActive;
        private bool _sawFirstBardDots;
        private int _bardDotSamples;
        private int _bardDotActive;
        private int _bardExpired;
        private bool _prevBarrage;
        private bool _prevBlast;
        private bool _prevResonant;
        private bool _prevEncore;

        public JobTracker(JobId job) => _job = job;

        public void SampleFrame(SimulatedCombatWorld world, ICombatFrame frame)
        {
            var isDead = world.IsPlayerDead;
            var isIdle = world.IsPlayerActionLocked || world.CurrentWindow.HasFlag(FightWindow.Untargetable);
            var tid = world.CurrentTargetObjectId ?? 0UL;
            var targetTargetable = tid != 0 && world.TryGetEntity(tid, out var ent) && ent.Snapshot.IsTargetable == true;

            var castInStep = new HashSet<uint>();
            while (_lastUseIndex < world.UseLog.Count)
                castInStep.Add(world.UseLog[_lastUseIndex++].ActionId);

            switch (_job)
            {
                case JobId.Machinist:
                {
                    if (!isIdle && IsMaxCharges(frame, 36979, 2874)) _dcCmOvercapMs += StepMs;
                    if (!isIdle && IsMaxCharges(frame, 16498)) _drillOvercapMs += StepMs;
                    break;
                }
                case JobId.Pictomancer:
                {
                    if (!isIdle && (IsMaxCharges(frame, 34670) || IsMaxCharges(frame, 34671) || IsMaxCharges(frame, 34672) || IsMaxCharges(frame, 34673)))
                        _livingMuseOvercapMs += StepMs;
                    var nowPrism = !isDead && world.TryGetStatus(3681, (uint)PlayerObjectId, out _);
                    var nowRainbow = !isDead && world.TryGetStatus(3679, (uint)PlayerObjectId, out _);
                    var nowSub = !isDead && world.TryGetStatus(3674, (uint)PlayerObjectId, out _);
                    var nowMono = !isDead && world.TryGetStatus(3691, (uint)PlayerObjectId, out _);
                    if (!isDead)
                    {
                        if (_prevStarryReady && !nowPrism && !castInStep.Contains(34681)) _expiredProcs++;
                        if (_prevRainbowReady && !nowRainbow && !castInStep.Contains(34688)) _expiredProcs++;
                        if (_prevSubtractive && !nowSub && !(castInStep.Contains(34653) || castInStep.Contains(34654) || castInStep.Contains(34655) || castInStep.Contains(34659) || castInStep.Contains(34660) || castInStep.Contains(34661))) _expiredProcs++;
                        if (_prevMonochrome && !nowMono && !castInStep.Contains(34663)) _expiredProcs++;
                    }
                    _prevStarryReady = nowPrism;
                    _prevRainbowReady = nowRainbow;
                    _prevSubtractive = nowSub;
                    _prevMonochrome = nowMono;
                    break;
                }
                case JobId.Warrior:
                {
                    if (!isIdle && IsMaxCharges(frame, 52)) _infuriateOvercapMs += StepMs;
                    if (!isIdle && IsMaxCharges(frame, 7386)) _onslaughtOvercapMs += StepMs;
                    if (!isIdle && !isDead && world.CombatElapsedMs > 10_000)
                    {
                        _surgeSamples++;
                        if (world.TryGetStatus(2677, (uint)PlayerObjectId, out _))
                            _surgeActive++;
                    }
                    break;
                }
                case JobId.WhiteMage:
                {
                    if (!isIdle && world.TryReadGauge(out var g) && g.Kind == JobGaugeKind.WhiteMage && g.WhiteMage is { Lily: >= 3 })
                        _lilyOvercapMs += StepMs;
                    var hasDia = tid != 0 && world.TryGetStatus(1871, (uint)tid, out _);
                    if (hasDia) _sawFirstDia = true;
                    if (_sawFirstDia && targetTargetable && !isDead)
                    {
                        _diaSamples++;
                        if (hasDia) _diaActive++;
                    }
                    var nowSs = !isDead && world.TryGetStatus(3879, (uint)PlayerObjectId, out _);
                    if (!isDead && _prevSacredSight && !nowSs && !castInStep.Contains(37009))
                        _expiredSacredSight++;
                    _prevSacredSight = nowSs;
                    break;
                }
                case JobId.Bard:
                {
                    var song = world.TryReadGauge(out var gp) && gp.Kind == JobGaugeKind.Bard ? gp.Bard?.ActiveSong ?? BardSong.None : BardSong.None;
                    if (song != BardSong.None) _firstSong = true;
                    if (_firstSong && !isIdle)
                    {
                        _songSamples++;
                        if (song != BardSong.None) _songActive++;
                    }
                    var hasC = tid != 0 && world.TryGetStatus(1200, (uint)tid, out _);
                    var hasS = tid != 0 && world.TryGetStatus(1201, (uint)tid, out _);
                    if (hasC && hasS) _sawFirstBardDots = true;
                    if (_sawFirstBardDots && targetTargetable && !isDead)
                    {
                        _bardDotSamples++;
                        if (hasC && hasS) _bardDotActive++;
                    }
                    var nowBar = !isDead && world.TryGetStatus(128, (uint)PlayerObjectId, out _);
                    var nowBlast = !isDead && world.TryGetStatus(2692, (uint)PlayerObjectId, out _);
                    var nowRes = !isDead && world.TryGetStatus(3862, (uint)PlayerObjectId, out _);
                    var nowEnc = !isDead && world.TryGetStatus(3863, (uint)PlayerObjectId, out _);
                    if (!isDead)
                    {
                        if (_prevBarrage && !nowBar && !castInStep.Contains(7409) && !castInStep.Contains(16494)) _bardExpired++;
                        if (_prevBlast && !nowBlast && !castInStep.Contains(25784)) _bardExpired++;
                        if (_prevResonant && !nowRes && !castInStep.Contains(36976)) _bardExpired++;
                        if (_prevEncore && !nowEnc && !castInStep.Contains(36977)) _bardExpired++;
                    }
                    _prevBarrage = nowBar;
                    _prevBlast = nowBlast;
                    _prevResonant = nowRes;
                    _prevEncore = nowEnc;
                    break;
                }
            }
        }

        public Dictionary<string, double> FinalizeMetrics(SimulatedCombatWorld world, long activeMs)
        {
            var res = new Dictionary<string, double>(StringComparer.Ordinal);
            var mins = Math.Max(0.01, activeMs / 60_000.0);

            static bool InSupport(SimulatedCombatWorld w, long atMs)
            {
                var spec = SimulatedPartySpec.Default;
                var phase = atMs % spec.CycleMs;
                return phase >= spec.SupportStartMs && phase < spec.SupportStartMs + spec.SupportDurationMs;
            }

            switch (_job)
            {
                case JobId.Machinist:
                {
                    int toolsSupp = 0, toolsTot = 0, dccmSupp = 0, dccmTot = 0, qSupp = 0, qTot = 0;
                    var wfStarts = new List<long>();
                    var gcdAfterWf = new List<int>();
                    foreach (var (at, id) in world.UseLog)
                    {
                        var supp = InSupport(world, at);
                        if (id is 16498 or 16500 or 25788 or 36981 or 36982 or 2872)
                        {
                            toolsTot++;
                            if (supp) toolsSupp++;
                        }
                        if (id is 2874 or 2890 or 36979 or 36980)
                        {
                            dccmTot++;
                            if (supp) dccmSupp++;
                        }
                        if (id is 16501 or 2864)
                        {
                            qTot++;
                            if (supp) qSupp++;
                        }
                        if (id == 2878) wfStarts.Add(at);
                    }
                    foreach (var wf in wfStarts)
                    {
                        var hits = 0;
                        foreach (var (at, id) in world.UseLog)
                        {
                            if (at > wf && at <= wf + 10_000 && id is 2866 or 2868 or 2873 or 2872 or 2870 or 25786 or 16497 or 16499 or 7411 or 7412 or 7413 or 16498 or 16500 or 25788 or 36981 or 36982 or 7410 or 36978)
                                hits++;
                        }
                        gcdAfterWf.Add(Math.Min(6, hits));
                    }
                    res["ToolsInSuppPct"] = Ratio(toolsSupp, toolsTot);
                    res["DcCmInSuppPct"] = Ratio(dccmSupp, dccmTot);
                    res["QueenInSuppPct"] = Ratio(qSupp, qTot);
                    res["WildfireAvgHits"] = gcdAfterWf.Count > 0 ? gcdAfterWf.Average() : 0;
                    res["DcCmOvercapMs"] = _dcCmOvercapMs;
                    res["DrillOvercapMs"] = _drillOvercapMs;
                    break;
                }
                case JobId.Pictomancer:
                {
                    int bigSupp = 0, bigTot = 0;
                    var starryStarts = new List<long>();
                    var gcdsPerStarry = new List<int>();
                    foreach (var (at, id) in world.UseLog)
                    {
                        var supp = InSupport(world, at);
                        if (id is 34681 or 34663 or 34688 or 34676 or 34677 or 34678 or 34679 or 34680)
                        {
                            bigTot++;
                            if (supp) bigSupp++;
                        }
                        if (id == 34675) starryStarts.Add(at);
                    }
                    foreach (var st in starryStarts)
                    {
                        var cnt = 0;
                        foreach (var (at, id) in world.UseLog)
                        {
                            if (at > st && at <= st + 20_500 && id is (>= 34650 and <= 34663) or (>= 34678 and <= 34681) or 34688)
                                cnt++;
                        }
                        gcdsPerStarry.Add(cnt);
                    }
                    res["BigHitsInSuppPct"] = Ratio(bigSupp, bigTot);
                    res["StarryAvgGcds"] = gcdsPerStarry.Count > 0 ? gcdsPerStarry.Average() : 0;
                    res["LivingMuseOvercapMs"] = _livingMuseOvercapMs;
                    res["ExpiredProcs"] = _expiredProcs;
                    break;
                }
                case JobId.Warrior:
                {
                    int icSupp = 0, icTot = 0, rwSupp = 0, rwTot = 0, onSupp = 0, onTot = 0;
                    foreach (var (at, id) in world.UseLog)
                    {
                        var supp = InSupport(world, at);
                        if (id is 16465 or 16463)
                        {
                            icTot++;
                            if (supp) icSupp++;
                        }
                        if (id is 25753 or 36925 or 36924)
                        {
                            rwTot++;
                            if (supp) rwSupp++;
                        }
                        if (id == 7386)
                        {
                            onTot++;
                            if (supp) onSupp++;
                        }
                    }
                    res["SurgeUptimePct"] = _surgeSamples > 0 ? 100.0 * _surgeActive / _surgeSamples : 100.0;
                    res["IcInSuppPct"] = Ratio(icSupp, icTot);
                    res["RendWrathInSuppPct"] = Ratio(rwSupp, rwTot);
                    res["OnslaughtInSuppPct"] = Ratio(onSupp, onTot);
                    res["InfuriateOvercapMs"] = _infuriateOvercapMs;
                    res["OnslaughtOvercapMs"] = _onslaughtOvercapMs;
                    break;
                }
                case JobId.WhiteMage:
                {
                    int misSupp = 0, misTot = 0, g4Supp = 0, g4Tot = 0, assizeTot = 0;
                    foreach (var (at, id) in world.UseLog)
                    {
                        var supp = InSupport(world, at);
                        if (id == 16535) { misTot++; if (supp) misSupp++; }
                        if (id == 37009) { g4Tot++; if (supp) g4Supp++; }
                        if (id == 3571) assizeTot++;
                    }
                    res["DiaUptimePct"] = _diaSamples > 0 ? 100.0 * _diaActive / _diaSamples : 100.0;
                    res["MiseryInSuppPct"] = Ratio(misSupp, misTot);
                    res["Glare4InSuppPct"] = Ratio(g4Supp, g4Tot);
                    res["AssizeCpm"] = assizeTot / mins;
                    res["LilyOvercapMs"] = _lilyOvercapMs;
                    res["ExpiredSacredSight"] = _expiredSacredSight;
                    break;
                }
                case JobId.Bard:
                {
                    int hbSupp = 0, hbTot = 0, swSupp = 0, swTot = 0, apSupp = 0, apTot = 0;
                    foreach (var (at, id) in world.UseLog)
                    {
                        var supp = InSupport(world, at);
                        if (id is 36975 or 110 or 117) { hbTot++; if (supp) hbSupp++; }
                        if (id == 3562) { swTot++; if (supp) swSupp++; }
                        if (id == 16496) { apTot++; if (supp) apSupp++; }
                    }
                    res["SongUptimePct"] = _songSamples > 0 ? 100.0 * _songActive / _songSamples : 100.0;
                    res["DotUptimePct"] = _bardDotSamples > 0 ? 100.0 * _bardDotActive / _bardDotSamples : 100.0;
                    res["HbInSuppPct"] = Ratio(hbSupp, hbTot);
                    res["SwInSuppPct"] = Ratio(swSupp, swTot);
                    res["ApexInSuppPct"] = Ratio(apSupp, apTot);
                    res["ExpiredProcs"] = _bardExpired;
                    break;
                }
            }

            return res;
        }

        private static double Ratio(int num, int den) => den > 0 ? Math.Round(100.0 * num / den, 2) : 0;

        private static bool IsMaxCharges(ICombatFrame frame, uint id1, uint id2 = 0)
        {
            foreach (ref readonly var a in frame.ActionStates.Span)
            {
                if (a.CanonicalId != id1 && (id2 == 0 || a.CanonicalId != id2))
                    continue;
                if (a.CurrentCharges is { } ch && a.MaximumCharges is { } max && ch >= max)
                    return true;
            }

            return false;
        }
    }

    private static AcrScenarioMetrics AggregateSeeds(
        JobProfile profile,
        ScenarioSpec scenario,
        IReadOnlyList<ulong> seeds,
        List<SingleRunResult> runs)
    {
        double Avg(Func<SingleRunResult, double> selector) => runs.Average(selector);
        var activeMs = (long)Math.Round(Avg(static r => r.ActiveMs));
        var activeSec = Math.Max(1.0, activeMs / 1000.0);

        var totalPotency = Avg(static r => r.TotalPotency);
        var totalRatedPotency = Avg(static r => r.TotalRatedPotency);
        var totalExpectedDamage = Avg(static r => r.TotalExpectedDamage);
        var partyBuffDamage = Avg(static r => r.PartyBuffDamage);
        var totalContribution = totalExpectedDamage + partyBuffDamage;
        var supportPotency = Avg(static r => r.PotencyInSupportWindow);

        var mergedCasts = MergeDictionaryMean(runs.Select(static r => r.CastsPerMin), 3);
        var mergedJobMetrics = MergeDictionaryMean(runs.Select(static r => r.JobMetrics), 2);

        return new AcrScenarioMetrics(
            Job: profile.Key,
            ScenarioId: scenario.Id,
            Mode: scenario.Mode,
            DurationMs: scenario.DurationMs,
            ActiveMs: activeMs,
            Seeds: seeds,
            TotalPotency: Math.Round(totalPotency, 1),
            PotencyPerSec: Math.Round(totalPotency / activeSec, 2),
            TotalRatedPotency: Math.Round(totalRatedPotency, 1),
            RatedPotencyPerSec: Math.Round(totalRatedPotency / activeSec, 2),
            TotalExpectedDamage: Math.Round(totalExpectedDamage, 1),
            PartyBuffDamage: Math.Round(partyBuffDamage, 1),
            TotalContribution: Math.Round(totalContribution, 1),
            ContributionPerSec: Math.Round(totalContribution / activeSec, 2),
            SupportWindowShare: totalPotency > 0 ? Math.Round(supportPotency / totalPotency, 4) : 0,
            GcdCastsPerMin: Math.Round(Avg(static r => r.GcdCastsPerMin), 2),
            GcdUptime: Math.Round(Avg(static r => r.GcdUptime), 4),
            FailedActionCount: runs.Sum(static r => r.FailedActionCount),
            JobMetrics: mergedJobMetrics,
            CastsPerMin: mergedCasts);
    }

    private static AcrEvalAggregate ComputeAggregate(IReadOnlyList<AcrScenarioMetrics> scenarios) =>
        new(
            MeanPotencyPerSec: Math.Round(scenarios.Average(static s => s.PotencyPerSec), 2),
            MeanRatedPotencyPerSec: Math.Round(scenarios.Average(static s => s.RatedPotencyPerSec), 2),
            MeanContribution: Math.Round(scenarios.Average(static s => s.TotalContribution), 1),
            MeanContributionPerSec: Math.Round(scenarios.Average(static s => s.ContributionPerSec), 2),
            MeanSupportWindowShare: Math.Round(scenarios.Average(static s => s.SupportWindowShare), 4),
            TotalFailedActions: scenarios.Sum(static s => s.FailedActionCount),
            MeanJobMetrics: MergeDictionaryMean(scenarios.Select(static s => s.JobMetrics), 2));

    private static AcrEvalBaselineDiff ComputeBaselineDiff(
        string baselinePath,
        AcrEvalAggregate agg,
        IReadOnlyList<AcrScenarioMetrics> scenarios,
        AcrEvalReport baseline)
    {
        var baseMap = baseline.Scenarios.ToDictionary(static s => $"{s.ScenarioId}:{s.Mode}", StringComparer.OrdinalIgnoreCase);
        var deltas = new List<AcrScenarioDelta>();
        foreach (var s in scenarios)
        {
            if (!baseMap.TryGetValue($"{s.ScenarioId}:{s.Mode}", out var b))
                continue;
            deltas.Add(new AcrScenarioDelta(
                s.ScenarioId,
                s.Mode,
                Math.Round(s.RatedPotencyPerSec - b.RatedPotencyPerSec, 2),
                Math.Round(s.TotalContribution - b.TotalContribution, 1),
                Math.Round(s.SupportWindowShare - b.SupportWindowShare, 4),
                DiffDict(s.JobMetrics, b.JobMetrics)));
        }

        var dRpps = Math.Round(agg.MeanRatedPotencyPerSec - baseline.Aggregate.MeanRatedPotencyPerSec, 2);
        var dContrib = Math.Round(agg.MeanContribution - baseline.Aggregate.MeanContribution, 1);

        return new AcrEvalBaselineDiff(
            BaselinePath: baselinePath,
            DeltaRatedPotencyPerSec: dRpps,
            DeltaRatedPotencyPerSecPct: baseline.Aggregate.MeanRatedPotencyPerSec > 0
                ? Math.Round(dRpps * 100.0 / baseline.Aggregate.MeanRatedPotencyPerSec, 2)
                : 0,
            DeltaContribution: dContrib,
            DeltaContributionPct: baseline.Aggregate.MeanContribution > 0
                ? Math.Round(dContrib * 100.0 / baseline.Aggregate.MeanContribution, 2)
                : 0,
            DeltaSupportWindowShare: Math.Round(agg.MeanSupportWindowShare - baseline.Aggregate.MeanSupportWindowShare, 4),
            DeltaJobMetrics: DiffDict(agg.MeanJobMetrics, baseline.Aggregate.MeanJobMetrics),
            ScenarioDeltas: deltas);
    }

    private static Dictionary<string, double> MergeDictionaryMean(IEnumerable<IReadOnlyDictionary<string, double>> sources, int decimals)
    {
        var sums = new Dictionary<string, double>(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var map in sources)
        {
            foreach (var (k, v) in map)
            {
                sums[k] = sums.GetValueOrDefault(k) + v;
                counts[k] = counts.GetValueOrDefault(k) + 1;
            }
        }

        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var k in sums.Keys.OrderBy(static x => x, StringComparer.Ordinal))
            result[k] = Math.Round(sums[k] / Math.Max(1, counts[k]), decimals);
        return result;
    }

    private static Dictionary<string, double> DiffDict(
        IReadOnlyDictionary<string, double> current,
        IReadOnlyDictionary<string, double> baseline)
    {
        var result = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var (k, v) in current)
        {
            if (baseline.TryGetValue(k, out var b))
                result[k] = Math.Round(v - b, 2);
        }

        return result;
    }

    private static string RenderMarkdown(AcrEvalReport report)
    {
        var sb = new StringBuilder();
        var agg = report.Aggregate;
        sb.AppendLine(CultureInfo.InvariantCulture, $"# ACR Evaluation Report (`{report.Job}` / `{report.Tag}`)");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- ACR Dir: `{report.AcrDirectory}`");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Seeds: `{string.Join(',', report.Seeds)}`");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Mean rPPS: `{agg.MeanRatedPotencyPerSec:F2}` | Mean Contribution: `{agg.MeanContribution:F1}` | Support Share: `{agg.MeanSupportWindowShare:P2}` | Failed: `{agg.TotalFailedActions}`");
        if (agg.MeanJobMetrics.Count > 0)
        {
            sb.Append("- Job Metrics: ");
            sb.AppendLine(string.Join(" | ", agg.MeanJobMetrics.Select(static kv => $"{kv.Key}=`{kv.Value:F2}`")));
        }

        if (report.BaselineDiff is { } diff)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"## Baseline Delta vs `{diff.BaselinePath}`");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"- Delta rPPS: `{diff.DeltaRatedPotencyPerSec:+0.00;-0.00;0.00}` (`{diff.DeltaRatedPotencyPerSecPct:+0.00;-0.00;0.00}%`) | Delta Contribution: `{diff.DeltaContribution:+0.0;-0.0;0.0}` (`{diff.DeltaContributionPct:+0.00;-0.00;0.00}%`) | Delta SuppShare: `{diff.DeltaSupportWindowShare * 100:+0.00;-0.00;0.00}pp`");
            if (diff.DeltaJobMetrics.Count > 0)
            {
                sb.Append("- Job Metric Deltas: ");
                sb.AppendLine(string.Join(" | ", diff.DeltaJobMetrics.Select(static kv => $"{kv.Key}=`{kv.Value:+0.00;-0.00;0.00}`")));
            }
        }

        var jobCols = agg.MeanJobMetrics.Keys.ToArray();
        sb.AppendLine();
        sb.AppendLine("## Scenarios");
        sb.AppendLine();
        sb.Append("| Scenario | Mode | rPPS | Contrib | Supp% | GcdCpm |");
        foreach (var col in jobCols)
            sb.Append($" {col} |");
        sb.AppendLine(" Failed |");
        sb.Append("|---|---|---:|---:|---:|---:|");
        for (var i = 0; i < jobCols.Length; i++)
            sb.Append("---:|");
        sb.AppendLine("---:|");

        foreach (var s in report.Scenarios)
        {
            sb.Append(CultureInfo.InvariantCulture, $"| {s.ScenarioId} | {s.Mode} | {s.RatedPotencyPerSec:F2} | {s.TotalContribution:F0} | {s.SupportWindowShare * 100:F1}% | {s.GcdCastsPerMin:F1} |");
            foreach (var col in jobCols)
                sb.Append(CultureInfo.InvariantCulture, $" {s.JobMetrics.GetValueOrDefault(col):F1} |");
            sb.AppendLine(CultureInfo.InvariantCulture, $" {s.FailedActionCount} |");
        }

        return sb.ToString();
    }

    private static void PrintConsoleSummary(AcrEvalReport report)
    {
        var agg = report.Aggregate;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"EVAL-ACR [{report.Job}:{report.Tag}] scenarios={report.Scenarios.Count} seeds={string.Join(',', report.Seeds)} " +
            $"rPPS={agg.MeanRatedPotencyPerSec:F2} contrib={agg.MeanContribution:F1} supp={agg.MeanSupportWindowShare:P2} failed={agg.TotalFailedActions}"));
        if (agg.MeanJobMetrics.Count > 0)
            Console.WriteLine("  metrics: " + string.Join(" ", agg.MeanJobMetrics.Select(static kv => $"{kv.Key}={kv.Value:F2}")));
        if (report.BaselineDiff is { } diff)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  DIFF vs base: rPPS={diff.DeltaRatedPotencyPerSec:+0.00;-0.00;0.00} ({diff.DeltaRatedPotencyPerSecPct:+0.00;-0.00;0.00}%) " +
                $"contrib={diff.DeltaContribution:+0.0;-0.0;0.0} ({diff.DeltaContributionPct:+0.00;-0.00;0.00}%) " +
                $"supp={diff.DeltaSupportWindowShare * 100:+0.00;-0.00;0.00}pp"));
        }
    }

    private static JobProfile? ResolveProfile(string jobKey) => jobKey.Trim().ToLowerInvariant() switch
    {
        "mch" or "machinist" => new("mch", JobId.Machinist, JobRole.RangedDps, "MachinistAI", "AEAssist.ACR.MachinistAI::ai.mch"),
        "pct" or "pictomancer" => new("pct", JobId.Pictomancer, JobRole.MagicDps, "PictomancerAI", "AEAssist.ACR.PictomancerAI::ai.pct"),
        "war" or "warrior" => new("war", JobId.Warrior, JobRole.Tank, "WarriorAI", "AEAssist.ACR.WarriorAI::ai.war"),
        "pld" or "paladin" => new("pld", JobId.Paladin, JobRole.Tank, "PaladinAI", "AEAssist.ACR.PaladinAI::ai.pld"),
        "drk" or "darkknight" or "dark-knight" => new("drk", JobId.DarkKnight, JobRole.Tank, "DarkKnightAI", "AEAssist.ACR.DarkKnightAI::ai.drk"),
        "gnb" or "gunbreaker" => new("gnb", JobId.Gunbreaker, JobRole.Tank, "GunbreakerAI", "AEAssist.ACR.GunbreakerAI::ai.gnb"),
        "whm" or "whitemage" or "white-mage" => new("whm", JobId.WhiteMage, JobRole.Healer, "WhiteMageAI", "AEAssist.ACR.WhiteMageAI::ai.whm"),
        "sch" or "scholar" => new("sch", JobId.Scholar, JobRole.Healer, "ScholarAI", "AEAssist.ACR.ScholarAI::ai.sch"),
        "ast" or "astrologian" => new("ast", JobId.Astrologian, JobRole.Healer, "AstrologianAI", "AEAssist.ACR.AstrologianAI::ai.ast"),
        "sge" or "sage" => new("sge", JobId.Sage, JobRole.Healer, "SageAI", "AEAssist.ACR.SageAI::ai.sge"),
        "bard" or "brd" => new("bard", JobId.Bard, JobRole.RangedDps, "BardAI", "AEAssist.ACR.BardAI::ai.bard"),
        "dnc" or "dancer" => new("dnc", JobId.Dancer, JobRole.RangedDps, "DancerAI", "AEAssist.ACR.DancerAI::ai.dnc"),
        "blm" or "blackmage" or "black-mage" => new("blm", JobId.BlackMage, JobRole.MagicDps, "BlackMageAI", "AEAssist.ACR.BlackMageAI::ai.blm"),
        "smn" or "summoner" => new("smn", JobId.Summoner, JobRole.MagicDps, "SummonerAI", "AEAssist.ACR.SummonerAI::ai.smn"),
        "rdm" or "redmage" or "red-mage" => new("rdm", JobId.RedMage, JobRole.MagicDps, "RedMageAI", "AEAssist.ACR.RedMageAI::ai.rdm"),
        "blu" or "bluemage" or "blue-mage" => new("blu", JobId.BlueMage, JobRole.MagicDps, "BlueMageAI", "AEAssist.ACR.BlueMageAI::ai.blu", 80),
        "bst" or "beastmaster" => new("bst", JobId.Beastmaster, JobRole.MeleeDps, "BeastmasterAI", "AEAssist.ACR.BeastmasterAI::ai.bst", 50),
        "mnk" or "monk" => new("mnk", JobId.Monk, JobRole.MeleeDps, "MonkAI", "AEAssist.ACR.MonkAI::ai.mnk"),
        "drg" or "dragoon" => new("drg", JobId.Dragoon, JobRole.MeleeDps, "DragoonAI", "AEAssist.ACR.DragoonAI::ai.drg"),
        "nin" or "ninja" => new("nin", JobId.Ninja, JobRole.MeleeDps, "NinjaAI", "AEAssist.ACR.NinjaAI::ai.nin"),
        "sam" or "samurai" => new("sam", JobId.Samurai, JobRole.MeleeDps, "SamuraiAI", "AEAssist.ACR.SamuraiAI::ai.sam"),
        "rpr" or "reaper" => new("rpr", JobId.Reaper, JobRole.MeleeDps, "ReaperAI", "AEAssist.ACR.ReaperAI::ai.rpr"),
        "vpr" or "viper" => new("vpr", JobId.Viper, JobRole.MeleeDps, "ViperAI", "AEAssist.ACR.ViperAI::ai.vpr"),
        _ => null,
    };

    private static string? ResolveJobFolder(string acrDir, string folderName)
    {
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(acrDir));
        if (string.Equals(selfName, folderName, StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(acrDir, $"{folderName}.dll")))
        {
            return acrDir;
        }

        var candidate = Path.Combine(acrDir, folderName);
        return File.Exists(Path.Combine(candidate, $"{folderName}.dll")) ? candidate : null;
    }

    private static string? ResolveSchedulesDir(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "test", "AEAssist4.Simulation", "Schedules");
            if (Directory.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        return null;
    }

    private static EntitySnapshot BuildPlayerSnapshot(SimulatedPlayer player) =>
        new(
            player.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
            false, false, null, null, true, false, false, false,
            player.CurrentHp, player.MaxHp, 10_000, 10_000, null)
        {
            Role = player.Role,
            IsPlayerCharacter = true,
        };

    private static PartyMemberSnapshot[] BuildParty(JobId playerJob, JobRole playerRole)
    {
        var slot2Job = playerJob == JobId.Bard ? JobId.Dancer : JobId.Bard;
        var slot2Role = JobRole.RangedDps;
        if (playerRole == JobRole.RangedDps && playerJob == JobId.Bard)
            slot2Job = JobId.Dancer;

        var tankJob = playerJob == JobId.Warrior ? JobId.Warrior : JobId.Paladin;
        var healerJob = playerJob == JobId.WhiteMage ? JobId.Scholar : JobId.WhiteMage;
        var fourthJob = playerJob == JobId.Pictomancer ? JobId.Dragoon : JobId.Dragoon;

        var list = new List<PartyMemberSnapshot>(4)
        {
            new(1, PlayerObjectId, playerJob, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = playerRole },
        };

        var slot = (byte)2;
        ulong nextId = 1002;
        if (playerRole != JobRole.Tank)
            list.Add(new(slot++, nextId++, tankJob, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank });
        if (playerRole != JobRole.Healer)
            list.Add(new(slot++, nextId++, healerJob, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer });
        if (playerJob != JobId.Bard)
            list.Add(new(slot++, nextId++, slot2Job, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = slot2Role });
        list.Add(new(slot, nextId, fourthJob, 100, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps });

        return [.. list];
    }

    private static SimEntity[] BuildPartyEntities(PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(party.Length);
        foreach (var member in party)
        {
            if (member.ObjectId == PlayerObjectId)
                continue;
            list.Add(new SimEntity(
                new EntitySnapshot(
                    member.ObjectId, 0, CombatEntityCategory.PartyMember, new Vector3(0, 0, 1), 0.5f, 0f,
                    null, null, null, null, true, false, false, true,
                    member.CurrentHp, member.MaxHp, member.CurrentMp, member.MaxMp, null)
                {
                    Role = member.Role,
                    IsPlayerCharacter = true,
                },
                $"Party{member.Slot}"));
        }

        return [.. list];
    }

    private static SimEntity[] BuildEntitiesWithoutHostiles(SimulatedPlayer player, PartyMemberSnapshot[] party) =>
        [new SimEntity(BuildPlayerSnapshot(player), "SimPlayer"), .. BuildPartyEntities(party)];

    private static SimEntity[] BuildDummyHostiles(int targetCount)
    {
        var list = new SimEntity[targetCount];
        for (var i = 0; i < targetCount; i++)
        {
            var id = DummyObjectId + (ulong)i;
            var pos = new Vector3(i % 2, 0, 3f + i * 0.2f);
            list[i] = new SimEntity(
                new EntitySnapshot(
                    id, (uint)id, CombatEntityCategory.Hostile, pos, 0.5f, 0f,
                    false, false, null, null, true, true, false, true,
                    10_000_000, 10_000_000, 0, 0, PlayerObjectId, IsDummy: true),
                i == 0 ? "Training Dummy" : $"Dummy{i + 1}");
        }

        return list;
    }

    internal static void ApplySettingOverrides(
        IRotationUiSession? ui,
        IReadOnlyDictionary<string, string>? settingOverrides,
        string rotationKey)
    {
        if (settingOverrides is not { Count: > 0 })
            return;

        if (ui is null)
            throw new InvalidOperationException($"Rotation '{rotationKey}' has no active UI session to apply --setting overrides.");

        foreach (var (key, rawValue) in settingOverrides)
        {
            var value = ParseSettingValue(ui, key, rawValue);
            if (!ui.SetSetting(key, value) && !ui.SetControl(key, value))
                throw new InvalidOperationException($"Failed to apply --setting '{key}={rawValue}' to rotation '{rotationKey}'.");
        }

        ui.PublishFrame();
    }

    private static SettingValue ParseSettingValue(IRotationUiSession ui, string key, string rawValue)
    {
        UiControl? matchedControl = null;
        foreach (var c in ui.Definition.Settings)
        {
            if (string.Equals(c.Key, key, StringComparison.Ordinal))
            {
                matchedControl = c;
                break;
            }
        }
        if (matchedControl is null)
        {
            foreach (var c in ui.Definition.Controls)
            {
                if (string.Equals(c.Key, key, StringComparison.Ordinal))
                {
                    matchedControl = c;
                    break;
                }
            }
        }

        if (matchedControl is { Kind: UiControlKind.Select })
            return SettingValue.FromOptionKey(rawValue);

        if (matchedControl is { Kind: UiControlKind.Integer }
            && long.TryParse(rawValue, NumberStyles.Integer, CultureInfo.InvariantCulture, out var intValue))
            return SettingValue.FromInt64(intValue);

        if (string.Equals(rawValue, "true", StringComparison.OrdinalIgnoreCase))
            return SettingValue.FromBool(true);
        if (string.Equals(rawValue, "false", StringComparison.OrdinalIgnoreCase))
            return SettingValue.FromBool(false);

        if (double.TryParse(rawValue, NumberStyles.Float, CultureInfo.InvariantCulture, out var numericValue)
            && double.IsFinite(numericValue))
            return SettingValue.FromFiniteDouble(numericValue);

        return SettingValue.FromText(rawValue);
    }

    private static void RemoveService(IServiceCollection services, Type serviceType)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == serviceType)
                services.RemoveAt(i);
        }
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class StaticCombatTimeline(TimelineSchedule? current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }
}
