using System.Globalization;
using System.Numerics;
using System.Reflection;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// <c>audit-acr</c> 离线双源预言机与多维网格证伪命令：
/// 1) Layer 1：运行模型驱动束搜索上界（Oracle）并对比 ACR 实测表现，通过真实 ACR 策略续演生成反事实分歧归因 Top-5，结合 FFLogs 样本校验起手与结构不变量；
/// 2) Layer 3（<c>--grid</c>）：跨越技速/咏速、倒计时开怪、无药水、远程拉远、周期移动、双目标时间轴、3 目标 AoE、错峰停手爆发与等级切片（Lv50–Lv100）共 19 格五维证伪扫描。
/// </summary>
public static class AuditAcrCommand
{
    private const ulong DummyObjectId = 10;
    private const long StepMs = 100;
    private const long RolloutWindowMs = 60_000;
    private const int MaxCounterfactualCandidates = 12;
    private const int TopDivergencesCount = 5;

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
        byte MaxLevel = 100,
        int MinLevel = 1);

    private sealed record AcrActionEvent(
        long TimestampMs,
        uint ActionId,
        string ActionKey,
        SimulatedActionKind Kind,
        string RuleId,
        int ExecuteSeq = -1);

    private sealed record ForcedOverrideSpec(
        long AtMs,
        int? TargetExecuteSeq,
        uint OverrideActionId,
        string OverrideActionKey,
        SimulatedActionKind OverrideKind);

    private sealed record AcrRunOutcome(
        long ActiveMs,
        double TotalPotency,
        double TotalRatedPotency,
        double TotalExpectedDamage,
        double PartyBuffDamage,
        double RemainingDotExpectedDamage,
        double RawExpectedContribution,
        double ExpectedContribution,
        double Rpps,
        double SupportWindowShare,
        double GcdUptime,
        double MaxActiveGcdGapMs,
        int GcdCount,
        int FailedActions,
        Dictionary<string, int> ActionCounts,
        List<AcrActionEvent> Events,
        ActionCatalog? AcrCatalog,
        Dictionary<long, double> ContributionTimeline,
        long RangedChakraStallMs,
        int PrematureSingleTargetFlareCount,
        bool OverrideAttempted,
        bool OverrideInjected,
        string? OverrideStateSummary);

    private sealed record GridCellSpec(
        string CellId,
        string ScheduleName,
        string SpeedLabel,
        uint? SkillSpeed,
        uint? SpellSpeed,
        string StartMode,
        long CountdownMs,
        string DowntimeMode,
        FightSegment? ExtraDowntime,
        byte Level,
        long DurationMs,
        double MinUptime,
        bool? PotionOverride = null,
        int TargetCount = 1,
        bool Ranged6y = false,
        bool MovingWindows = false,
        bool AllowLongRangeGap = false,
        StressProfileKind StressProfile = StressProfileKind.None,
        bool AoeDisabled = false);

    /// <summary>执行 <c>audit-acr</c> 审计流水线并输出 JSON/Markdown 与控制台摘要。</summary>
    public static (int ExitCode, AcrAuditReport? Report) Run(
        string jobKey,
        string? explicitAcrDir,
        string? schedulesDir,
        string? fflogsDir,
        string scenarioName,
        int horizonSec,
        int beamWidth,
        bool potionEnabled,
        bool runGrid,
        string? jsonPath,
        string? markdownPath,
        IReadOnlyDictionary<string, string>? settingOverrides = null,
        int workers = 1,
        IReadOnlySet<string>? gridCellFilter = null,
        bool skipOracle = false,
        Action<LoadedRotation>? preEnableHook = null,
        bool quiet = false,
        string gridSuite = "default")
    {
        var normalizedGridSuite = string.IsNullOrWhiteSpace(gridSuite)
            ? "default"
            : gridSuite.Trim().ToLowerInvariant();
        if (normalizedGridSuite is not ("default" or "stress" or "all"))
        {
            Console.Error.WriteLine($"error: invalid --grid-suite '{gridSuite}'; expected 'default', 'stress', or 'all'.");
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
            Console.Error.WriteLine($"error: unsupported --job '{jobKey}'.");
            return (2, null);
        }

        if (horizonSec <= 0 || beamWidth <= 0)
        {
            Console.Error.WriteLine("error: --horizon-sec and --beam-width must be positive integers.");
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
        var (scheduleName, useTimelineMode) = ResolveScenarioSchedule(scenarioName);
        var schedule = FightSchedules.Resolve(scheduleName);
        var horizonMs = horizonSec * 1_000L;

        var worldConfig = new OracleWorldConfig(
            JobId: profile.JobId,
            Role: profile.Role,
            Level: profile.MaxLevel,
            Schedule: schedule,
            TargetCount: 1,
            PotionEnabled: potionEnabled,
            ProcSeed: 1,
            HorizonMs: horizonMs,
            BeamWidth: beamWidth);

        if (skipOracle)
        {
            var onlyGridCells = runGrid
                ? RunGridFalsifier(profile, jobFolder, potionEnabled, settingOverrides, gridCellFilter, preEnableHook, normalizedGridSuite)
                : Array.Empty<GridFalsifierCellResult>();
            var onlyGridSummary = runGrid ? SummarizeGrid(onlyGridCells) : null;
            var skipReport = new AcrAuditReport(
                Job: profile.Key,
                Scenario: scenarioName,
                HorizonSec: horizonSec,
                BeamWidth: beamWidth,
                PotionEnabled: potionEnabled,
                OracleComparison: new OracleComparisonSummary(0, 0, 0, 0, 0, 0, 0, 0),
                Divergences: Array.Empty<DivergenceBlameEntry>(),
                FflogsAudit: null,
                GridSummary: onlyGridSummary,
                GridCells: onlyGridCells);

            if (!string.IsNullOrWhiteSpace(jsonPath))
                WriteTextFile(jsonPath, JsonSerializer.Serialize(skipReport, JsonOptions));
            if (!string.IsNullOrWhiteSpace(markdownPath))
                WriteTextFile(markdownPath, RenderMarkdown(skipReport));
            return (0, skipReport);
        }

        // 若启用 --grid --workers N，可在后台并发启动多进程网格证伪，同时主进程执行 Oracle/FFLogs
        Task<IReadOnlyList<GridFalsifierCellResult>>? parallelGridTask = null;
        string? gridTempDir = null;
        if (runGrid && workers > 1 && preEnableHook is null)
        {
            var targetCells = BuildFilteredGridCells(profile, gridCellFilter, normalizedGridSuite);
            if (targetCells.Length > 1)
            {
                gridTempDir = Path.Combine(Path.GetTempPath(), $"ae-audit-grid-{Guid.NewGuid():N}");
                Directory.CreateDirectory(gridTempDir);
                parallelGridTask = Task.Run(() => RunGridWithWorkerProcesses(
                    profile,
                    resolvedAcrDir,
                    resolvedSchedulesDir,
                    potionEnabled,
                    targetCells,
                    settingOverrides,
                    workers,
                    gridTempDir,
                    normalizedGridSuite));
            }
        }

        try
        {
            // 1. 采集 ACR 实测执行轨迹与 ruleId（同步记录每 100ms 贡献曲线供真实 ACR 反事实续演使用）
            var acrRun = RunAcrSimulation(
                profile,
                jobFolder,
                worldConfig,
                useTimelineMode,
                countdownMs: 0,
                countdownPullSetting: false,
                recordTimeline: true,
                settingOverrides: settingOverrides,
                preEnableHook: preEnableHook);

            // 2. 运行模型驱动束搜索上界（Oracle）
            var oracle = AcrOracleSolver.Solve(worldConfig, acrRun.AcrCatalog);
            var setup = AcrOracleSolver.CreateSetup(worldConfig, acrRun.AcrCatalog);

            var gapPct = oracle.TotalExpectedContribution > 0
                ? Math.Round((oracle.TotalExpectedContribution - acrRun.ExpectedContribution) * 100.0 / oracle.TotalExpectedContribution, 2)
                : 0.0;

            var oracleSummary = new OracleComparisonSummary(
                AcrRpps: acrRun.Rpps,
                OracleUpperBoundRpps: oracle.Rpps,
                OptimalityGapPercent: gapPct,
                AcrExpectedContribution: acrRun.ExpectedContribution,
                OracleExpectedContribution: oracle.TotalExpectedContribution,
                AcrSupportWindowShare: acrRun.SupportWindowShare,
                OracleSupportWindowShare: oracle.SupportWindowShare,
                AcrFailedActions: acrRun.FailedActions);

            // 3. 真实 ACR 策略反事实分歧归因 Top-5
            var divergences = AnalyzeDivergences(
                profile,
                jobFolder,
                worldConfig,
                useTimelineMode,
                setup,
                acrRun,
                oracle.Steps,
                horizonMs,
                settingOverrides,
                preEnableHook);

            // 4. FFLogs 数据预言机起手与结构不变量审计
            var acrSimpleSeq = acrRun.Events
                .Select(static e => (e.TimestampMs, e.ActionId, e.ActionKey))
                .ToArray();
            var fflogsAudit = FflogsJobAuditLoader.Analyze(
                fflogsDir,
                profile.JobId,
                acrSimpleSeq,
                horizonMs,
                acrRun.AcrCatalog);

            // 5. Layer 3 多维网格证伪（可选 --grid）
            IReadOnlyList<GridFalsifierCellResult> gridCells;
            if (!runGrid)
                gridCells = Array.Empty<GridFalsifierCellResult>();
            else if (parallelGridTask is not null)
                gridCells = parallelGridTask.GetAwaiter().GetResult();
            else
                gridCells = RunGridFalsifier(profile, jobFolder, potionEnabled, settingOverrides, gridCellFilter, preEnableHook, normalizedGridSuite);
            var gridSummary = runGrid ? SummarizeGrid(gridCells) : null;

            var report = new AcrAuditReport(
                Job: profile.Key,
                Scenario: scenarioName,
                HorizonSec: horizonSec,
                BeamWidth: beamWidth,
                PotionEnabled: potionEnabled,
                OracleComparison: oracleSummary,
                Divergences: divergences,
                FflogsAudit: fflogsAudit,
                GridSummary: gridSummary,
                GridCells: gridCells);

            if (!string.IsNullOrWhiteSpace(jsonPath))
                WriteTextFile(jsonPath, JsonSerializer.Serialize(report, JsonOptions));

            if (!string.IsNullOrWhiteSpace(markdownPath))
                WriteTextFile(markdownPath, RenderMarkdown(report));

            if (!quiet)
                PrintConsoleSummary(report);
            return (0, report);
        }
        finally
        {
            if (parallelGridTask is not null && !parallelGridTask.IsCompleted)
            {
                try { parallelGridTask.Wait(); } catch { }
            }
            if (gridTempDir is not null)
            {
                try { Directory.Delete(gridTempDir, recursive: true); } catch { }
            }
        }
    }

    private static AcrRunOutcome RunAcrSimulation(
        JobProfile profile,
        string jobFolder,
        OracleWorldConfig config,
        bool useTimelineMode,
        long countdownMs,
        bool countdownPullSetting,
        ForcedOverrideSpec? forcedOverride = null,
        bool recordTimeline = false,
        bool ranged6y = false,
        bool movingWindows = false,
        IReadOnlyDictionary<string, string>? settingOverrides = null,
        bool useTracingProxy = true,
        Action<LoadedRotation>? preEnableHook = null,
        StressProfileKind stressProfile = StressProfileKind.None,
        bool aoeDisabled = false)
    {
        var tempConfigDir = Path.Combine(Path.GetTempPath(), $"ae-audit-{profile.Key}-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);

        try
        {
            var stressDriver = AcrStressFixtures.CreateDriver(stressProfile);
            var setup = AcrOracleSolver.CreateSetup(config);
            var world = new SimulatedCombatWorld();
            AcrOracleSolver.ConfigureWorld(world, setup, recordDiagnostics: true);
            stressDriver?.ApplySetup(world);

            if (countdownMs > 0)
            {
                world.SetEncounter(world.Encounter with
                {
                    InCombat = false,
                    CombatElapsedMs = null,
                    CountdownRemainingMs = countdownMs,
                });
            }

            var timelineForAcr = useTimelineMode ? config.Schedule.Timeline : null;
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

            var cfg = App.Resolve<Configuration>();
            cfg.Probe.Enabled = false;
            cfg.TargetSelector.Enabled = false;
            cfg.TargetSelector.KeepCurrentTarget = false;
            cfg.TargetSelector.ExcludeTrainingDummies = false;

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
            combat.IsAoeEnabled = !aoeDisabled;
            host.MockFramework.TriggerFrame();

            var activeUi = manager.Snapshot.CurrentRotation?.Ui ?? App.Resolve<IRotationUiService>().Current;
            if (activeUi is { } ui)
            {
                if (!ui.SetControl("potion", SettingValue.FromBool(config.PotionEnabled)))
                    ui.SetSetting("potion", SettingValue.FromBool(config.PotionEnabled));
                if (countdownPullSetting)
                {
                    if (!ui.SetControl("countdown-pull", SettingValue.FromBool(true)))
                        ui.SetSetting("countdown-pull", SettingValue.FromBool(true));
                }
                EvalAcrCommand.ApplySettingOverrides(ui, settingOverrides, profile.RotationKey);
                ui.PublishFrame();
            }

            if (manager.Snapshot.CurrentRotation is { } currentLoaded)
                preEnableHook?.Invoke(currentLoaded);

            ResolverTracingProxy? tracingProxy = null;
            if (useTracingProxy && manager.Snapshot.CurrentRotation is { } loaded)
            {
                tracingProxy = new ResolverTracingProxy(loaded.Rotation, manager, world, setup, config.PotionEnabled, forcedOverride);
                var wrapped = new LoadedRotation(
                    loaded.FolderName,
                    loaded.AssemblyPath,
                    tracingProxy,
                    loaded.Ui,
                    loaded.Identity,
                    loaded.SessionKey);
                ((ICombatRoutineHost)combat).SetCurrentRotation(wrapped);
            }

            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            var effectiveGcdMs = MeasureEffectiveGcdMs(world, setup);
            var totalRunMs = countdownMs + config.ConfigDurationOrHorizon();
            var failedActions = 0;
            var sawWorldFailure = false;
            var startedCombatAtMs = countdownMs > 0 ? -1L : 0L;
            var contribTimeline = recordTimeline ? new Dictionary<long, double>() : new Dictionary<long, double>(0);
            var currentRangedChakraStallMs = 0L;
            var maxRangedChakraStallMs = 0L;
            var prematureSingleTargetFlareCount = 0;

            for (long elapsed = 0; elapsed < totalRunMs; elapsed += StepMs)
            {
                var dt = Math.Min(StepMs, totalRunMs - elapsed);
                if (dt <= 0)
                    break;

                if (ranged6y)
                {
                    var desiredDist = DesiredDummyHitboxDistance(world.MonotonicTimeMs);
                    if (desiredDist >= 0f)
                        UpdateDummyDistance(world, desiredDist);
                }

                if (movingWindows)
                {
                    var shouldMove = IsForcedMovingWindow(world.MonotonicTimeMs);
                    if (world.Player.IsMoving != shouldMove)
                        world.SetPlayer(world.Player with { IsMoving = shouldMove });
                }

                stressDriver?.BeforeTick(world);

                if (world.CurrentTargetObjectId is { } tid)
                    world.SetUserTargetObservation(TargetObservationOrigin.User, tid, CombatEntityCategory.Hostile);

                var tickStartUseCount = world.UseLog.Count;
                var preAdvMp = world.Player.CurrentMp;
                world.TryReadCustomGaugeField(4, out var preAdvAsoul);
                world.TryReadCustomGaugeField(3, out var preAdvUh);

                world.Advance(dt);

                if (config.JobId == JobId.BlackMage && config.TargetCount == 1)
                {
                    prematureSingleTargetFlareCount += CountPrematureFlares(
                        world.UseLog, tickStartUseCount, preAdvMp, preAdvAsoul, preAdvUh);
                }

                if (countdownMs > 0 && startedCombatAtMs < 0 && elapsed + dt >= countdownMs)
                {
                    startedCombatAtMs = world.MonotonicTimeMs;
                    world.SetEncounter(world.Encounter with
                    {
                        InCombat = true,
                        CombatElapsedMs = 0,
                        CountdownRemainingMs = null,
                    });
                }
                else if (!setup.HasScheduleTimeline && world.IsInCombat)
                {
                    world.SetEncounter(world.Encounter with { CombatElapsedMs = world.CombatElapsedMs });
                }

                var preFrameUseCount = world.UseLog.Count;
                var preFrameMp = world.Player.CurrentMp;
                world.TryReadCustomGaugeField(4, out var preFrameAsoul);
                world.TryReadCustomGaugeField(3, out var preFrameUh);

                for (var eval = 0; eval < 2; eval++)
                    host.MockFramework.TriggerFrame();

                if (config.JobId == JobId.BlackMage && config.TargetCount == 1)
                {
                    prematureSingleTargetFlareCount += CountPrematureFlares(
                        world.UseLog, preFrameUseCount, preFrameMp, preFrameAsoul, preFrameUh);
                }

                if (config.JobId == JobId.Monk)
                {
                    if (IsMonkRangedChakraStallTick(world, tickStartUseCount))
                    {
                        currentRangedChakraStallMs += dt;
                        if (currentRangedChakraStallMs > maxRangedChakraStallMs)
                            maxRangedChakraStallMs = currentRangedChakraStallMs;
                    }
                    else
                    {
                        currentRangedChakraStallMs = 0;
                    }
                }

                if (recordTimeline)
                {
                    contribTimeline[world.MonotonicTimeMs] =
                        world.TotalExpectedDamage + world.PartyBuffDamage + world.RemainingDotExpectedDamage;
                }

                if (world.LastFailureActionId != 0 && !sawWorldFailure)
                {
                    sawWorldFailure = true;
                    failedActions++;
                }
            }

            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            var catalog = manager.Snapshot.CurrentRotation?.Rotation.ActionCatalog;
            var keyMap = AcrOracleSolver.BuildActionKeyMap(config.JobId, catalog);
            var events = new List<AcrActionEvent>(world.UseLog.Count);
            var actionCounts = new Dictionary<string, int>(StringComparer.Ordinal);
            var gcdCount = 0;
            var gcdTimestamps = new List<long>();
            var matchedDecisionCursor = 0;

            foreach (var (atMs, actionId) in world.UseLog)
            {
                var key = keyMap.GetValueOrDefault(actionId, $"id:{actionId}");
                var kind = setup.SpecById.TryGetValue(actionId, out var spec) ? spec.Kind : SimulatedActionKind.Gcd;
                var (ruleId, executeSeq) = tracingProxy is not null
                    ? tracingProxy.MatchRuleAndSeq(atMs, actionId, key, kind, setup, catalog, ref matchedDecisionCursor)
                    : (kind == SimulatedActionKind.Gcd ? $"gcd:{key}" : $"ogcd:{key}", -1);

                actionCounts[key] = actionCounts.GetValueOrDefault(key) + 1;
                if (kind == SimulatedActionKind.Gcd)
                {
                    gcdCount++;
                    gcdTimestamps.Add(atMs);
                }

                events.Add(new AcrActionEvent(atMs, actionId, key, kind, ruleId, executeSeq));
            }

            var preCombatIdleMs = Math.Max(0L, startedCombatAtMs < 0 ? countdownMs : startedCombatAtMs);
            var combatActiveMs = Math.Max(1L, world.ActiveMs - preCombatIdleMs);
            var activeSec = Math.Max(1.0, combatActiveMs / 1000.0);
            var rawExpectedContribution = world.TotalExpectedDamage + world.PartyBuffDamage + world.RemainingDotExpectedDamage;
            var supportShare = world.TotalPotency > 0 ? world.PotencyInSupportWindow / world.TotalPotency : 0.0;
            var gcdUptime = Math.Min(1.0, gcdCount * effectiveGcdMs / combatActiveMs);
            var maxGapMs = ComputeMaxActiveGcdGapMs(gcdTimestamps, config.Schedule, preCombatIdleMs, totalRunMs);

            return new AcrRunOutcome(
                ActiveMs: combatActiveMs,
                TotalPotency: Math.Round(world.TotalPotency, 1),
                TotalRatedPotency: Math.Round(world.TotalRatedPotency, 1),
                TotalExpectedDamage: Math.Round(world.TotalExpectedDamage, 1),
                PartyBuffDamage: Math.Round(world.PartyBuffDamage, 1),
                RemainingDotExpectedDamage: Math.Round(world.RemainingDotExpectedDamage, 1),
                RawExpectedContribution: rawExpectedContribution,
                ExpectedContribution: Math.Round(rawExpectedContribution, 1),
                Rpps: Math.Round(world.TotalRatedPotency / activeSec, 2),
                SupportWindowShare: Math.Round(supportShare, 4),
                GcdUptime: Math.Round(gcdUptime, 4),
                MaxActiveGcdGapMs: maxGapMs,
                GcdCount: gcdCount,
                FailedActions: failedActions,
                ActionCounts: actionCounts,
                Events: events,
                AcrCatalog: catalog,
                ContributionTimeline: contribTimeline,
                RangedChakraStallMs: maxRangedChakraStallMs,
                PrematureSingleTargetFlareCount: prematureSingleTargetFlareCount,
                OverrideAttempted: tracingProxy?.OverrideAttempted ?? false,
                OverrideInjected: tracingProxy?.OverrideInjected ?? false,
                OverrideStateSummary: tracingProxy?.OverrideStateSummary);
        }
        finally
        {
            try { Directory.Delete(tempConfigDir, recursive: true); } catch { }
        }
    }

    private static float DesiredDummyHitboxDistance(long nowMs) => nowMs switch
    {
        (>= 25_000 and < 37_000) or (>= 85_000 and < 97_000) => 6.0f,
        >= 37_000 => 2.5f,
        _ => -1f,
    };

    private static bool IsForcedMovingWindow(long nowMs) =>
        nowMs is (>= 20_000 and < 22_500)
            or (>= 42_000 and < 44_500)
            or (>= 64_000 and < 66_500)
            or (>= 86_000 and < 88_500)
            or (>= 108_000 and < 110_500)
            or (>= 130_000 and < 132_500);

    private static void UpdateDummyDistance(SimulatedCombatWorld world, float desiredHitboxDistance) =>
        AcrStressFixtures.UpdateTargetDistance(world, DummyObjectId, desiredHitboxDistance);

    private static bool IsMonkRangedChakraStallTick(SimulatedCombatWorld world, int tickStartUseCount)
    {
        if (!world.IsInCombat || world.UseLog.Count > tickStartUseCount)
            return false;
        if (world.CurrentWindow.HasFlag(FightWindow.Untargetable)
            || world.CurrentWindow.HasFlag(FightWindow.ActionLocked)
            || world.CurrentWindow.HasFlag(FightWindow.PlayerDead))
            return false;
        if (world.CurrentTargetObjectId is not { } tid || !world.TryGetEntity(tid, out var ent))
            return false;
        if (ent.Snapshot.IsTargetable != true || ent.Snapshot.IsDead == true || ent.Snapshot.PositionYalms is not { } tPos)
            return false;
        if (!world.TryReadCustomGaugeField(0, out var chakra) || chakra < 5)
            return false;

        var dx = world.Player.PositionYalms.X - tPos.X;
        var dz = world.Player.PositionYalms.Z - tPos.Z;
        var centerDist = MathF.Sqrt((dx * dx) + (dz * dz));
        var hitboxDist = MathF.Max(0f, centerDist - (world.Player.HitboxRadiusYalms + (ent.Snapshot.HitboxRadiusYalms ?? 0f)));
        return hitboxDist > 3.2f && hitboxDist <= 9.8f;
    }

    private static int CountPrematureFlares(
        IReadOnlyList<(long AtMs, uint ActionId)> useLog,
        int startIndex,
        uint preMp,
        int preAsoul,
        int preUh)
    {
        const uint flareActionId = 162u;
        const uint fireIvMpCost = 800u;

        var count = 0;
        for (var i = startIndex; i < useLog.Count; i++)
        {
            if (useLog[i].ActionId != flareActionId)
                continue;
            var nextFireIvCost = preUh > 0 ? fireIvMpCost : fireIvMpCost * 2;
            if (preAsoul <= 3 && preMp >= nextFireIvCost + 800u)
                count++;
        }

        return count;
    }

    private static double MeasureEffectiveGcdMs(SimulatedCombatWorld world, AcrOracleSolver.CachedSetup setup)
    {
        foreach (var spec in setup.GcdSpecs)
        {
            if (spec.Potency > 0 && !spec.UsesAdditionalGlobalCooldown)
            {
                var ms = world.GetRecastTime(spec.ActionId).TotalMilliseconds;
                if (ms > 0)
                    return ms;
            }
        }

        return Math.Max(1_000.0, world.GetGCDDurationMs());
    }

    private static double ComputeMaxActiveGcdGapMs(
        List<long> gcdTimestamps,
        FightSchedule schedule,
        long startMs,
        long endMs)
    {
        if (gcdTimestamps.Count == 0)
            return Math.Max(0.0, endMs - startMs);

        double maxGap = 0;
        var prev = startMs;
        foreach (var t in gcdTimestamps)
        {
            if (t < startMs)
                continue;
            var idle = schedule.ForcedIdleMs(prev, t);
            var activeGap = Math.Max(0.0, (t - prev) - idle);
            if (activeGap > maxGap)
                maxGap = activeGap;
            prev = t;
        }

        var tailIdle = schedule.ForcedIdleMs(prev, endMs);
        var tailGap = Math.Max(0.0, (endMs - prev) - tailIdle);
        return Math.Max(maxGap, tailGap);
    }

    private static IReadOnlyList<DivergenceBlameEntry> AnalyzeDivergences(
        JobProfile profile,
        string jobFolder,
        OracleWorldConfig baseConfig,
        bool useTimelineMode,
        AcrOracleSolver.CachedSetup setup,
        AcrRunOutcome baselineRun,
        IReadOnlyList<OracleActionStep> oracleSteps,
        long horizonMs,
        IReadOnlyDictionary<string, string>? settingOverrides,
        Action<LoadedRotation>? preEnableHook = null)
    {
        var acrEvents = baselineRun.Events;
        var acrGcds = acrEvents.Where(static e => e.Kind == SimulatedActionKind.Gcd).ToList();
        var oraGcds = oracleSteps.Where(static e => e.Kind == SimulatedActionKind.Gcd).ToList();
        var acrOgcds = acrEvents.Where(static e => e.Kind != SimulatedActionKind.Gcd).ToList();
        var oraOgcds = oracleSteps.Where(static e => e.Kind != SimulatedActionKind.Gcd).ToList();

        var candidates = new List<(long TimestampMs, int ExecuteSeq, uint AcrId, string AcrKey, string AcrRuleId, uint OracleId, string OracleKey, SimulatedActionKind OracleKind)>();

        // 1. GCD 序列按索引对齐发现分歧
        var gcdLimit = Math.Min(acrGcds.Count, oraGcds.Count);
        for (var i = 0; i < gcdLimit; i++)
        {
            var a = acrGcds[i];
            var o = oraGcds[i];
            if (Math.Abs(a.TimestampMs - o.TimestampMs) > 4_000)
                continue;

            if (!string.Equals(a.ActionKey, o.ActionKey, StringComparison.Ordinal))
            {
                candidates.Add((a.TimestampMs, a.ExecuteSeq, a.ActionId, a.ActionKey, a.RuleId, o.ActionId, o.ActionKey, o.Kind));
            }
        }

        // 2. 检查 Oracle 使用了但 ACR 未在相近窗口使用的进攻型 oGCD / Potion
        foreach (var o in oraOgcds)
        {
            var matchedAcr = acrOgcds.Any(a =>
                string.Equals(a.ActionKey, o.ActionKey, StringComparison.Ordinal)
                && Math.Abs(a.TimestampMs - o.TimestampMs) <= 4_000);
            if (!matchedAcr)
            {
                // 找到最近的前置 ACR GCD 之后的 weave 窗口
                var anchorGcd = acrGcds.LastOrDefault(g => g.TimestampMs <= o.TimestampMs);
                var weaveTime = anchorGcd is not null
                    ? Math.Min(horizonMs - 500, anchorGcd.TimestampMs + 600)
                    : Math.Max(0L, o.TimestampMs);
                candidates.Add((weaveTime, -1, 0u, "<pass-weave>", "<no-ogcd>", o.ActionId, o.ActionKey, o.Kind));
            }
        }

        // 3. 去重与间距控制（避免早期漂移把同一个窗口重复记多次）
        var filtered = new List<(long TimestampMs, int ExecuteSeq, uint AcrId, string AcrKey, string AcrRuleId, uint OracleId, string OracleKey, SimulatedActionKind OracleKind)>();
        foreach (var cand in candidates.OrderBy(static c => c.TimestampMs))
        {
            var tooClose = filtered.Any(f =>
                Math.Abs(f.TimestampMs - cand.TimestampMs) < 3_500
                && string.Equals(f.OracleKey, cand.OracleKey, StringComparison.Ordinal));
            if (tooClose)
                continue;
            if (filtered.Any(f => Math.Abs(f.TimestampMs - cand.TimestampMs) < 1_500 && (f.AcrId == 0) == (cand.AcrId == 0)))
                continue;
            filtered.Add(cand);
            if (filtered.Count >= MaxCounterfactualCandidates)
                break;
        }

        var prefix = acrEvents.Select(static e => (e.TimestampMs, e.ActionId)).ToArray();
        var scored = new List<DivergenceBlameEntry>(filtered.Count);

        foreach (var cand in filtered)
        {
            var windowEndMs = Math.Min(horizonMs, ((cand.TimestampMs + RolloutWindowMs + StepMs - 1) / StepMs) * StepMs);
            if (windowEndMs <= cand.TimestampMs)
                continue;

            var baselineContrib = baselineRun.ContributionTimeline.TryGetValue(windowEndMs, out var cAtEnd)
                ? cAtEnd
                : baselineRun.RawExpectedContribution;

            if (cand.AcrId != 0 && cand.ExecuteSeq < 0)
            {
                var fallbackSummary = AcrOracleSolver.DescribeStateAt(setup, prefix, cand.TimestampMs);
                scored.Add(new DivergenceBlameEntry(
                    TimestampMs: cand.TimestampMs,
                    AcrActionKey: cand.AcrKey,
                    AcrRuleId: cand.AcrRuleId,
                    OracleActionKey: cand.OracleKey,
                    CounterfactualDeltaRpps: 0.0,
                    StateSummary: $"[unmatched-seq] {fallbackSummary}"));
                continue;
            }

            var overrideSpec = new ForcedOverrideSpec(
                AtMs: cand.TimestampMs,
                TargetExecuteSeq: cand.AcrId != 0 ? cand.ExecuteSeq : null,
                OverrideActionId: cand.OracleId,
                OverrideActionKey: cand.OracleKey,
                OverrideKind: cand.OracleKind);

            var branchConfig = baseConfig with { HorizonMs = windowEndMs };
            var branchRun = RunAcrSimulation(
                profile,
                jobFolder,
                branchConfig,
                useTimelineMode,
                countdownMs: 0,
                countdownPullSetting: false,
                forcedOverride: overrideSpec,
                settingOverrides: settingOverrides,
                preEnableHook: preEnableHook);

            var stateSummary = branchRun.OverrideStateSummary
                ?? AcrOracleSolver.DescribeStateAt(setup, prefix, cand.TimestampMs);

            double deltaRpps;
            if (!branchRun.OverrideInjected)
            {
                deltaRpps = 0.0;
                stateSummary = $"[not-ready] {stateSummary}";
            }
            else if (branchRun.FailedActions > baselineRun.FailedActions)
            {
                deltaRpps = 0.0;
                stateSummary = $"[rejected] {stateSummary}";
            }
            else
            {
                var activeWindowSec = Math.Max(1.0, (windowEndMs - cand.TimestampMs) / 1000.0);
                deltaRpps = Math.Round((branchRun.RawExpectedContribution - baselineContrib) / activeWindowSec, 2);
            }

            scored.Add(new DivergenceBlameEntry(
                TimestampMs: cand.TimestampMs,
                AcrActionKey: cand.AcrKey,
                AcrRuleId: cand.AcrRuleId,
                OracleActionKey: cand.OracleKey,
                CounterfactualDeltaRpps: deltaRpps,
                StateSummary: stateSummary));
        }

        var positive = scored
            .Where(static d => d.CounterfactualDeltaRpps > 0.0)
            .OrderByDescending(static d => d.CounterfactualDeltaRpps)
            .Take(TopDivergencesCount)
            .ToList();

        if (positive.Count >= TopDivergencesCount)
            return positive;

        return scored
            .OrderByDescending(static d => d.CounterfactualDeltaRpps)
            .Take(TopDivergencesCount)
            .ToList();
    }

    internal static IReadOnlyList<GridFalsifierCellResult> RunCustomGridCells(
        string jobKey,
        string? explicitAcrDir,
        string? schedulesDir,
        bool potionEnabled,
        IReadOnlyList<(string CellId, string ScheduleName, long DurationMs, bool? PotionOverride, FightSegment? ExtraDowntime, string DowntimeMode)> customCells,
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

        var specs = new GridCellSpec[customCells.Count];
        var baseCells = BuildGridCells(profile.MinLevel, profile.MaxLevel).ToDictionary(static c => c.CellId, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < customCells.Count; i++)
        {
            var c = customCells[i];
            if (baseCells.TryGetValue(c.CellId, out var template))
            {
                specs[i] = template with
                {
                    ScheduleName = c.ScheduleName,
                    DurationMs = c.DurationMs,
                    PotionOverride = c.PotionOverride ?? template.PotionOverride,
                    ExtraDowntime = c.ExtraDowntime ?? template.ExtraDowntime,
                    DowntimeMode = string.IsNullOrEmpty(c.DowntimeMode) ? template.DowntimeMode : c.DowntimeMode,
                };
            }
            else
            {
                specs[i] = new GridCellSpec(
                    c.CellId, c.ScheduleName, "default", null, null, "in-combat", 0,
                    c.DowntimeMode, c.ExtraDowntime, profile.MaxLevel, c.DurationMs, 0.72,
                    PotionOverride: c.PotionOverride);
            }
        }

        return ExecuteGridCells(profile, jobFolder, potionEnabled, specs, settingOverrides, preEnableHook);
    }

    private static GridCellSpec[] BuildFilteredGridCells(JobProfile profile, IReadOnlySet<string>? gridCellFilter, string gridSuite = "default")
    {
        GridCellSpec[] all = gridSuite switch
        {
            "default" => BuildGridCells(profile.MinLevel, profile.MaxLevel),
            "stress" => BuildStressGridCells(profile.MinLevel, profile.MaxLevel),
            _ => [.. BuildGridCells(profile.MinLevel, profile.MaxLevel), .. BuildStressGridCells(profile.MinLevel, profile.MaxLevel)],
        };
        if (gridCellFilter is not { Count: > 0 })
            return all;
        return all.Where(c => gridCellFilter.Contains(c.CellId)).ToArray();
    }

    private static IReadOnlyList<GridFalsifierCellResult> RunGridWithWorkerProcesses(
        JobProfile profile,
        string resolvedAcrDir,
        string resolvedSchedulesDir,
        bool potionEnabled,
        GridCellSpec[] cells,
        IReadOnlyDictionary<string, string>? settingOverrides,
        int workers,
        string tempDir,
        string gridSuite)
    {
        var effectiveWorkers = Math.Min(workers, cells.Length);
        var chunks = Enumerable.Range(0, effectiveWorkers)
            .Select(_ => new List<GridCellSpec>())
            .ToArray();
        for (var i = 0; i < cells.Length; i++)
            chunks[i % effectiveWorkers].Add(cells[i]);

        var tasks = new Task<AcrAuditReport>[effectiveWorkers];
        for (var w = 0; w < effectiveWorkers; w++)
        {
            var workerIndex = w;
            var chunk = chunks[w];
            var chunkJson = Path.Combine(tempDir, $"grid-worker-{workerIndex}.json");
            var cellsCsv = string.Join(',', chunk.Select(static c => c.CellId));

            var childArgs = new List<string>
            {
                "audit-acr",
                "--job", profile.Key,
                "--acr-dir", resolvedAcrDir,
                "--schedules-dir", resolvedSchedulesDir,
                "--potion", potionEnabled ? "true" : "false",
                "--grid",
                "--grid-suite", gridSuite,
                "--skip-oracle",
                "--grid-cells", cellsCsv,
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
                if (exitCode != 0 || !File.Exists(chunkJson))
                    throw new InvalidOperationException($"audit-acr grid worker {workerIndex} failed (exit={exitCode}): {stderr}");

                var childReport = JsonSerializer.Deserialize<AcrAuditReport>(await File.ReadAllTextAsync(chunkJson).ConfigureAwait(false), JsonOptions)
                    ?? throw new InvalidOperationException($"Failed to deserialize audit-acr grid worker report '{chunkJson}'.");
                return childReport;
            });
        }

        Task.WaitAll(tasks);

        var byId = new Dictionary<string, GridFalsifierCellResult>(StringComparer.OrdinalIgnoreCase);
        foreach (var t in tasks)
        {
            foreach (var cell in t.Result.GridCells)
                byId[cell.CellId] = cell;
        }

        var merged = new List<GridFalsifierCellResult>(cells.Length);
        foreach (var spec in cells)
        {
            if (!byId.TryGetValue(spec.CellId, out var res))
                throw new InvalidOperationException($"Missing grid cell '{spec.CellId}' from audit-acr worker output.");
            merged.Add(res);
        }

        return merged;
    }

    private static IReadOnlyList<GridFalsifierCellResult> RunGridFalsifier(
        JobProfile profile,
        string jobFolder,
        bool potionEnabled,
        IReadOnlyDictionary<string, string>? settingOverrides,
        IReadOnlySet<string>? gridCellFilter = null,
        Action<LoadedRotation>? preEnableHook = null,
        string gridSuite = "default")
    {
        var cells = BuildFilteredGridCells(profile, gridCellFilter, gridSuite);
        return ExecuteGridCells(profile, jobFolder, potionEnabled, cells, settingOverrides, preEnableHook);
    }

    private static IReadOnlyList<GridFalsifierCellResult> ExecuteGridCells(
        JobProfile profile,
        string jobFolder,
        bool potionEnabled,
        GridCellSpec[] cells,
        IReadOnlyDictionary<string, string>? settingOverrides,
        Action<LoadedRotation>? preEnableHook)
    {
        var results = new List<GridFalsifierCellResult>(cells.Length);

        foreach (var cell in cells)
        {
            var baseSchedule = FightSchedules.Resolve(cell.ScheduleName);
            var schedule = cell.ExtraDowntime is { } seg
                ? new FightSchedule([seg], cell.DurationMs)
                : baseSchedule;
            var useTimeline = string.Equals(cell.ScheduleName, "m1s", StringComparison.OrdinalIgnoreCase)
                || string.Equals(cell.ScheduleName, "m2s", StringComparison.OrdinalIgnoreCase);
            var effectivePotion = cell.PotionOverride ?? (potionEnabled && cell.Level >= 100);

            var cfg = new OracleWorldConfig(
                JobId: profile.JobId,
                Role: profile.Role,
                Level: cell.Level,
                Schedule: schedule,
                TargetCount: cell.TargetCount,
                PotionEnabled: effectivePotion,
                ProcSeed: 1,
                SkillSpeed: cell.SkillSpeed,
                SpellSpeed: cell.SpellSpeed,
                HorizonMs: cell.DurationMs,
                BeamWidth: 32);

            var run = RunAcrSimulation(
                profile,
                jobFolder,
                cfg,
                useTimelineMode: useTimeline,
                countdownMs: cell.CountdownMs,
                countdownPullSetting: cell.CountdownMs > 0,
                ranged6y: cell.Ranged6y,
                movingWindows: cell.MovingWindows,
                settingOverrides: settingOverrides,
                preEnableHook: preEnableHook,
                stressProfile: cell.StressProfile,
                aoeDisabled: cell.AoeDisabled);

            var violations = EvaluateGridCellInvariants(profile.JobId, cell, run);
            results.Add(new GridFalsifierCellResult(
                CellId: cell.CellId,
                SpeedLabel: cell.SpeedLabel,
                StartMode: cell.StartMode,
                DowntimeMode: cell.DowntimeMode,
                Level: cell.Level,
                Rpps: run.Rpps,
                SupportWindowShare: run.SupportWindowShare,
                GcdUptime: run.GcdUptime,
                FailedActions: run.FailedActions,
                Passed: violations.Count == 0,
                InvariantViolations: violations,
                RangedChakraStallMs: run.RangedChakraStallMs,
                PrematureSingleTargetFlareCount: run.PrematureSingleTargetFlareCount));
        }

        return results;
    }

    private static GridCellSpec[] BuildGridCells(int minLevel, byte maxLevel)
    {
        byte ClampLevel(int level) => (byte)Math.Clamp(level, minLevel, maxLevel);
        var capLevel = ClampLevel(maxLevel);
        return
        [
            new("free-lv100-default", "free", "default", null, null, "in-combat", 0, "none", null, capLevel, 150_000, 0.85),
            new("free-lv100-speed1200", "free", "speed-1200", 1200, 1200, "in-combat", 0, "none", null, capLevel, 150_000, 0.85),
            new("free-lv100-speed2000", "free", "speed-2000", 2000, 2000, "in-combat", 0, "none", null, capLevel, 150_000, 0.85),
            new("free-lv100-countdown5s", "free", "default", null, null, "countdown-5s", 5_000, "none", null, capLevel, 150_000, 0.85),
            new("m1s-lv100-default", "m1s", "default", null, null, "in-combat", 0, "m1s-timeline", null, capLevel, 150_000, 0.78),
            new("m1s-lv100-speed1200", "m1s", "speed-1200", 1200, 1200, "in-combat", 0, "m1s-timeline", null, capLevel, 150_000, 0.78),
            new("free-lv100-dt-68-75", "free", "default", null, null, "in-combat", 0, "untargetable-68s-75s", new FightSegment(68_000, 75_000, FightWindow.Untargetable), capLevel, 150_000, 0.78),
            new("free-lv100-dt-108-116", "free", "default", null, null, "in-combat", 0, "untargetable-108s-116s", new FightSegment(108_000, 116_000, FightWindow.Untargetable), capLevel, 150_000, 0.78),
            new("free-lv50-default", "free", "default", null, null, "in-combat", 0, "none", null, ClampLevel(50), 90_000, 0.78),
            new("free-lv70-default", "free", "default", null, null, "in-combat", 0, "none", null, ClampLevel(70), 90_000, 0.82),
            new("free-lv80-default", "free", "default", null, null, "in-combat", 0, "none", null, ClampLevel(80), 90_000, 0.82),
            new("free-lv90-default", "free", "default", null, null, "in-combat", 0, "none", null, ClampLevel(90), 90_000, 0.85),
            new("free-lv100-nopotion", "free", "default", null, null, "in-combat", 0, "no-potion", null, capLevel, 150_000, 0.85, PotionOverride: false),
            new("free-lv100-ranged6y", "free", "default", null, null, "in-combat", 0, "ranged-6y", null, capLevel, 150_000, 0.78, Ranged6y: true, AllowLongRangeGap: true),
            new("free-lv100-moving", "free", "default", null, null, "in-combat", 0, "moving-windows", null, capLevel, 150_000, 0.82, MovingWindows: true),
            new("m2s-lv100-timeline", "m2s", "default", null, null, "in-combat", 0, "m2s-timeline", null, capLevel, 200_000, 0.65, TargetCount: 2, AllowLongRangeGap: true),
            new("aoe-3target-lv100", "free", "default", null, null, "in-combat", 0, "aoe-3target", null, capLevel, 120_000, 0.85, TargetCount: 3),
            new("free-lv60-default", "free", "default", null, null, "in-combat", 0, "none", null, ClampLevel(60), 90_000, 0.82),
            new("free-lv100-shifted-burst", "free", "default", null, null, "in-combat", 0, "untargetable-95s-130s", new FightSegment(95_000, 130_000, FightWindow.Untargetable), capLevel, 190_000, 0.72, AllowLongRangeGap: false),
            new("free-lv100-aoe-disabled", "free", "default", null, null, "in-combat", 0, "aoe-disabled", null, capLevel, 150_000, 0.85, AoeDisabled: true),
        ];
    }

    private static GridCellSpec[] BuildStressGridCells(int minLevel, byte maxLevel)
    {
        var capLevel = (byte)Math.Clamp(maxLevel, minLevel, maxLevel);
        return
        [
            new("stress-lv100-long-move", "free", "default", null, null, "in-combat", 0, "stress-long-move", null, capLevel, 240_000, 0.68, AllowLongRangeGap: true, StressProfile: StressProfileKind.LongMove),
            new("stress-lv100-buff-drift", "free", "default", null, null, "in-combat", 0, "stress-buff-drift", null, capLevel, 270_000, 0.85, AllowLongRangeGap: false, StressProfile: StressProfileKind.BuffDrift),
            new("stress-lv100-add-execute", "free", "default", null, null, "in-combat", 0, "stress-add-execute", null, capLevel, 240_000, 0.82, TargetCount: 2, AllowLongRangeGap: false, StressProfile: StressProfileKind.AddExecute),
            new("stress-lv100-melee-disengage", "free", "default", null, null, "in-combat", 0, "stress-melee-disengage", null, capLevel, 240_000, 0.65, AllowLongRangeGap: true, StressProfile: StressProfileKind.MeleeDisengage),
        ];
    }

    private static List<string> EvaluateGridCellInvariants(JobId jobId, GridCellSpec cell, AcrRunOutcome run)
    {
        var violations = new List<string>();
        var effectiveMinUptime = jobId == JobId.BlueMage ? Math.Min(cell.MinUptime, 0.50) : cell.MinUptime;
        var maxAllowedGapMs = jobId == JobId.BlueMage ? 21_000d : 10_000d;

        if (run.FailedActions > 0)
            violations.Add($"FailedActions={run.FailedActions}");
        if (run.GcdUptime < effectiveMinUptime)
            violations.Add($"LowGcdUptime={run.GcdUptime:F3} < {effectiveMinUptime:F2}");
        if (!cell.AllowLongRangeGap && run.MaxActiveGcdGapMs > maxAllowedGapMs)
            violations.Add($"ResourceOrRotationStallMaxGapMs={run.MaxActiveGcdGapMs:F0}");

        int Count(string key) => run.ActionCounts.GetValueOrDefault(key);

        if (jobId == JobId.Monk)
        {
            if (run.RangedChakraStallMs > 4_000)
                violations.Add($"RangedChakraStallMs={run.RangedChakraStallMs}");

            var blitzes = Count("elixir-field") + Count("elixir-burst") + Count("flint-strike")
                + Count("rising-phoenix") + Count("celestial-revolution") + Count("tornado-kick") + Count("phantom-rush");

            if (cell.Level >= 100)
            {
                if (Count("riddle-of-fire") < 2) violations.Add($"LowRiddleOfFire={Count("riddle-of-fire")}");
                if (Count("brotherhood") < 1) violations.Add("MissingBrotherhood");
                if (Count("perfect-balance") < 2) violations.Add($"LowPerfectBalance={Count("perfect-balance")}");
                if (blitzes < 3) violations.Add($"LowMasterfulBlitz={blitzes}");
                if (Count("fires-reply") < 1) violations.Add("MissingFiresReply");
            }
            else if (cell.Level >= 70)
            {
                if (Count("riddle-of-fire") < 1) violations.Add("MissingRiddleOfFire");
                if (Count("brotherhood") < 1) violations.Add("MissingBrotherhood");
                if (Count("perfect-balance") < 1) violations.Add("MissingPerfectBalance");
                if (cell.Level >= 80 && blitzes < 1) violations.Add("MissingMasterfulBlitz");
            }
            else if (cell.Level >= 60)
            {
                if (Count("perfect-balance") < 1) violations.Add("MissingPerfectBalance");
                if (blitzes < 1) violations.Add("MissingMasterfulBlitz");
            }
            else if (cell.Level >= 50)
            {
                if (Count("perfect-balance") < 1) violations.Add("MissingPerfectBalance");
                if (Count("dragon-kick") < 1) violations.Add("MissingDragonKick");
            }
        }
        else if (jobId == JobId.BlackMage)
        {
            if (cell.TargetCount == 1 && cell.Level >= 100 && run.PrematureSingleTargetFlareCount > 0)
                violations.Add($"PrematureSingleTargetFlare={run.PrematureSingleTargetFlareCount}");

            if (cell.Level >= 100)
            {
                if (Count("ley-lines") < 1) violations.Add("MissingLeyLines");
                if (Count("manafont") < 1) violations.Add("MissingManafont");
                if (Count("flare-star") < 2) violations.Add($"LowFlareStar={Count("flare-star")}");

                if (cell.TargetCount >= 2)
                {
                    if (cell.TargetCount >= 3 && Count("flare") < 2)
                        violations.Add($"LowFlare={Count("flare")}");
                    var polyCasts = Count("xenoglossy") + Count("foul");
                    if (polyCasts < 2)
                        violations.Add($"LowPolyglot={polyCasts}");
                    var thunderCasts = Count("high-thunder") + Count("high-thunder-ii");
                    if (thunderCasts < 2)
                        violations.Add($"LowHighThunder={thunderCasts}");
                }
                else
                {
                    if (Count("xenoglossy") < 2) violations.Add($"LowXenoglossy={Count("xenoglossy")}");
                    if (Count("high-thunder") < 2) violations.Add($"LowHighThunder={Count("high-thunder")}");
                }
            }
            else if (cell.Level >= 80)
            {
                if (Count("ley-lines") < 1) violations.Add("MissingLeyLines");
                if (Count("manafont") < 1) violations.Add("MissingManafont");
                if (Count("xenoglossy") < 1) violations.Add("MissingXenoglossy");
            }
            else if (cell.Level >= 70)
            {
                if (Count("ley-lines") < 1) violations.Add("MissingLeyLines");
                if (Count("manafont") < 1) violations.Add("MissingManafont");
                if (Count("foul") < 1) violations.Add("MissingFoul");
            }
            else if (cell.Level >= 60)
            {
                if (Count("fire-iv") < 2) violations.Add($"LowFireIV={Count("fire-iv")}");
                if (Count("blizzard-iii") < 1) violations.Add("MissingBlizzardIII");
                if (Count("ley-lines") < 1) violations.Add("MissingLeyLines");
            }
            else if (cell.Level >= 50)
            {
                if (Count("fire") + Count("fire-iii") < 2) violations.Add("MissingFirePhase");
                if (Count("blizzard-iii") < 1) violations.Add("MissingBlizzardIII");
            }
        }
        else if (jobId == JobId.BlueMage)
        {
            if (run.GcdCount <= 0 || run.Rpps <= 0 || run.TotalRatedPotency <= 0)
                violations.Add($"LowActivity(gcds={run.GcdCount},rpps={run.Rpps:F2})");
        }
        else
        {
            if (run.GcdCount < 10 || run.TotalRatedPotency <= 0)
                violations.Add($"LowActivity(gcds={run.GcdCount})");
        }

        return violations;
    }

    private static GridFalsifierSummary SummarizeGrid(IReadOnlyList<GridFalsifierCellResult> cells)
    {
        if (cells.Count == 0)
            return new GridFalsifierSummary(0, 0, 0, 0, 0, 0, []);

        var passed = cells.Count(static c => c.Passed);
        var failedIds = cells.Where(static c => !c.Passed).Select(static c => c.CellId).ToArray();
        return new GridFalsifierSummary(
            TotalCells: cells.Count,
            PassedCells: passed,
            FailedCells: cells.Count - passed,
            MinRpps: Math.Round(cells.Min(static c => c.Rpps), 2),
            MinGcdUptime: Math.Round(cells.Min(static c => c.GcdUptime), 4),
            TotalFailedActions: cells.Sum(static c => c.FailedActions),
            FailureCellIds: failedIds);
    }

    private static long ConfigDurationOrHorizon(this OracleWorldConfig config) => config.HorizonMs;

    private static (string ScheduleName, bool UseTimeline) ResolveScenarioSchedule(string scenarioName)
    {
        var normalized = scenarioName.Trim().ToLowerInvariant();
        return normalized switch
        {
            "free" or "free-390" or "free-150" => ("free", false),
            "m1s" => ("m1s", true),
            "m2s" => ("m2s", true),
            "m3s" => ("m3s", true),
            "m4s1" => ("m4s1", true),
            "m4s2" => ("m4s2", true),
            "lindwurm" => ("lindwurm", true),
            _ => ("free", false),
        };
    }

    private static string RenderMarkdown(AcrAuditReport report)
    {
        var sb = new StringBuilder();
        var o = report.OracleComparison;
        sb.AppendLine(CultureInfo.InvariantCulture, $"# ACR Audit Report (`{report.Job}` / `{report.Scenario}`)");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Horizon: `{report.HorizonSec}s` | BeamWidth: `{report.BeamWidth}` | Potion: `{report.PotionEnabled}`");
        sb.AppendLine();
        sb.AppendLine("## Layer 1: Model-Driven Oracle Comparison");
        sb.AppendLine();
        sb.AppendLine("| Metric | ACR | Oracle Upper Bound | Gap / Delta |");
        sb.AppendLine("|---|---:|---:|---:|");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| rPPS | {o.AcrRpps:F2} | {o.OracleUpperBoundRpps:F2} | {o.OracleUpperBoundRpps - o.AcrRpps:+0.00;-0.00;0.00} |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Expected Contribution | {o.AcrExpectedContribution:F1} | {o.OracleExpectedContribution:F1} | {o.OptimalityGapPercent:F2}% |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Support Window Share | {o.AcrSupportWindowShare * 100:F2}% | {o.OracleSupportWindowShare * 100:F2}% | {(o.OracleSupportWindowShare - o.AcrSupportWindowShare) * 100:+0.00;-0.00;0.00}pp |");
        sb.AppendLine(CultureInfo.InvariantCulture, $"| Failed Actions | {o.AcrFailedActions} | 0 | {o.AcrFailedActions} |");

        sb.AppendLine();
        sb.AppendLine("## Top-5 Counterfactual Divergences");
        sb.AppendLine();
        if (report.Divergences.Count == 0)
        {
            sb.AppendLine("No significant counterfactual divergences detected.");
        }
        else
        {
            sb.AppendLine("| Time(ms) | ACR Action | ACR RuleId | Oracle Action | Delta Contrib/s | State Summary |");
            sb.AppendLine("|---:|---|---|---|---:|---|");
            foreach (var d in report.Divergences)
            {
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| {d.TimestampMs} | `{d.AcrActionKey}` | `{d.AcrRuleId}` | `{d.OracleActionKey}` | {d.CounterfactualDeltaRpps:+0.00;-0.00;0.00} | {d.StateSummary} |");
            }
        }

        if (report.FflogsAudit is { } ff)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"## FFLogs Structural Audit (`samples={ff.SampleCount}`)");
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"- Consensus Opener (12): `{string.Join(" -> ", ff.ConsensusOpener)}`");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- ACR Opener (12): `{string.Join(" -> ", ff.AcrOpener)}`");
            sb.AppendLine(CultureInfo.InvariantCulture, $"- Opener Edit Distance: `{ff.OpenerEditDistance}`");
            sb.AppendLine();
            sb.AppendLine("| Invariant | FFLogs Median | ACR Value | Rule | Passed |");
            sb.AppendLine("|---|---:|---:|---|---|");
            foreach (var inv in ff.Invariants)
            {
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{inv.Name}` | {inv.FflogsMedian:F3} | {inv.AcrValue:F3} | {inv.ToleranceOrRule} | {(inv.Passed ? "PASS" : "FAIL")} |");
            }
        }

        if (report.GridSummary is { } gs && report.GridCells.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"## Layer 3: Multi-Dimensional Grid Falsifier (`{gs.PassedCells}/{gs.TotalCells} passed`, minRpps=`{gs.MinRpps:F2}`, minUptime=`{gs.MinGcdUptime:P1}`, failedActions=`{gs.TotalFailedActions}`)");
            sb.AppendLine();
            sb.AppendLine("| CellId | Speed | Start | Downtime | Level | rPPS | Supp% | Uptime | Failed | Status | Violations |");
            sb.AppendLine("|---|---|---|---|---:|---:|---:|---:|---:|---|---|");
            foreach (var c in report.GridCells)
            {
                var viol = c.InvariantViolations.Count == 0 ? "-" : string.Join("; ", c.InvariantViolations);
                sb.AppendLine(CultureInfo.InvariantCulture,
                    $"| `{c.CellId}` | {c.SpeedLabel} | {c.StartMode} | {c.DowntimeMode} | {c.Level} | {c.Rpps:F2} | {c.SupportWindowShare * 100:F1}% | {c.GcdUptime * 100:F1}% | {c.FailedActions} | {(c.Passed ? "PASS" : "FAIL")} | {viol} |");
            }
        }

        return sb.ToString();
    }

    private static void PrintConsoleSummary(AcrAuditReport report)
    {
        var o = report.OracleComparison;
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"AUDIT-ACR [{report.Job}:{report.Scenario}] horizon={report.HorizonSec}s beam={report.BeamWidth} potion={report.PotionEnabled} " +
            $"acr_rpps={o.AcrRpps:F2} oracle_rpps={o.OracleUpperBoundRpps:F2} gap={o.OptimalityGapPercent:F2}% " +
            $"acr_contrib={o.AcrExpectedContribution:F1} oracle_contrib={o.OracleExpectedContribution:F1} failed={o.AcrFailedActions}"));
        foreach (var d in report.Divergences)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  DIV @{d.TimestampMs}ms acr={d.AcrActionKey} ({d.AcrRuleId}) -> oracle={d.OracleActionKey} delta={d.CounterfactualDeltaRpps:+0.00;-0.00;0.00}/s"));
        }

        if (report.FflogsAudit is { } ff)
        {
            var invPassed = ff.Invariants.Count(static i => i.Passed);
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  FFLOGS samples={ff.SampleCount} openerEditDist={ff.OpenerEditDistance} invariants={invPassed}/{ff.Invariants.Count}"));
        }

        if (report.GridSummary is { } gs)
        {
            Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
                $"  GRID {gs.PassedCells}/{gs.TotalCells} passed minRpps={gs.MinRpps:F2} minUptime={gs.MinGcdUptime:P1} failedActions={gs.TotalFailedActions}"));
        }
    }

    private static void WriteTextFile(string path, string content)
    {
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(path, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    internal static string? ResolveAcrDllPath(string acrDir, string jobKey)
    {
        var profile = ResolveProfile(jobKey);
        if (profile is null)
            return null;
        var folder = ResolveJobFolder(acrDir, profile.FolderName);
        return folder is null ? null : Path.Combine(folder, $"{profile.FolderName}.dll");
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
        "bard" or "brd" => new("bard", JobId.Bard, JobRole.RangedDps, "BardAI", "AEAssist.ACR.BardAI::ai.bard", MinLevel: 100),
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

    internal static string? ResolveSchedulesDir(string? explicitDir)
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

    private static void RemoveService(IServiceCollection services, Type serviceType)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == serviceType)
                services.RemoveAt(i);
        }
    }

    /// <summary>轻量包回调代理：拦截 <see cref="Resolve"/> 与 <see cref="AdvancePlan"/>，关联决策轨迹 RuleId 与执行序号，并支持分歧注入。</summary>
    private sealed class ResolverTracingProxy : IRotationCallbackHost
    {
        private readonly record struct DecisionRecord(
            int ExecuteSeq,
            long SampledAtMs,
            string ActionKey,
            SimulatedActionKind Kind,
            string RuleId);

        private readonly IRotationCallbackHost _inner;
        private readonly SimulatedCombatWorld _world;
        private readonly AcrOracleSolver.CachedSetup _setup;
        private readonly bool _potionEnabled;
        private readonly ForcedOverrideSpec? _forcedOverride;
        private readonly Dictionary<string, ResolverLane> _laneByResolverKey;
        private readonly List<DecisionRecord> _decisions = [];
        private readonly object? _traceRing;
        private readonly MethodInfo? _tryGetLatestMethod;
        private int _nextExecuteSeq;

        public bool OverrideAttempted { get; private set; }
        public bool OverrideInjected { get; private set; }
        public string? OverrideStateSummary { get; private set; }

        public ResolverTracingProxy(
            IRotationCallbackHost inner,
            RotationManager manager,
            SimulatedCombatWorld world,
            AcrOracleSolver.CachedSetup setup,
            bool potionEnabled,
            ForcedOverrideSpec? forcedOverride)
        {
            _inner = inner;
            _world = world;
            _setup = setup;
            _potionEnabled = potionEnabled;
            _forcedOverride = forcedOverride;
            _laneByResolverKey = new Dictionary<string, ResolverLane>(StringComparer.Ordinal);
            foreach (var reg in inner.ResolverRegistrations)
                _laneByResolverKey[reg.Key] = reg.Lane;
            (_traceRing, _tryGetLatestMethod) = TryExtractTraceRing(inner, manager);
        }

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            var lane = _laneByResolverKey.TryGetValue(resolverKey, out var resolvedLane) ? resolvedLane : ResolverLane.Gcd;

            // 分歧类型 2：补充遗漏的进攻型 oGCD / 药水（在目标 weave 窗口内首次可用时注入一次）
            if (_forcedOverride is { TargetExecuteSeq: null } ogcdOverride
                && !OverrideInjected
                && lane == ResolverLane.Ogcd
                && frame.ExecutionWindow.CanSubmitOgcd
                && frame.Header.SampledAtMs >= ogcdOverride.AtMs - 500
                && frame.Header.SampledAtMs <= ogcdOverride.AtMs + 1_500)
            {
                if (!OverrideAttempted)
                {
                    OverrideAttempted = true;
                    OverrideStateSummary = AcrOracleSolver.BuildStateSummary(_world, _setup);
                }

                if (TryBuildOverrideIntent(frame, ogcdOverride, out var injected))
                {
                    OverrideInjected = true;
                    _decisions.Add(new DecisionRecord(
                        _nextExecuteSeq++,
                        frame.Header.SampledAtMs,
                        injected.ActionKey.Value,
                        ToSimulatedKind(injected.Kind),
                        "cegis-override"));
                    return ResolverResult.Execute(injected);
                }
            }

            var result = _inner.Resolve(frame, resolverKey, epoch);
            if (result.Outcome == ResolverOutcome.Execute)
            {
                var seq = _nextExecuteSeq++;
                var actionKey = result.Intent.ActionKey.Value;
                var ruleId = TryReadLatestTraceRuleId(frame.Header.SampledAtMs, actionKey)
                    ?? (string.IsNullOrEmpty(result.Intent.Source) ? resolverKey : result.Intent.Source);

                // 分歧类型 1：精准命中目标决策序号，将基准 GCD 替换为 Oracle 动作
                if (_forcedOverride is { TargetExecuteSeq: { } targetSeq } gcdOverride
                    && !OverrideAttempted
                    && seq == targetSeq)
                {
                    OverrideAttempted = true;
                    OverrideStateSummary = AcrOracleSolver.BuildStateSummary(_world, _setup);
                    if (TryBuildOverrideIntent(frame, gcdOverride, out var injected))
                    {
                        OverrideInjected = true;
                        _decisions.Add(new DecisionRecord(seq, frame.Header.SampledAtMs, injected.ActionKey.Value, ToSimulatedKind(injected.Kind), "cegis-override"));
                        return ResolverResult.Execute(injected);
                    }
                }

                _decisions.Add(new DecisionRecord(seq, frame.Header.SampledAtMs, actionKey, ToSimulatedKind(result.Intent.Kind), ruleId));
            }

            return result;
        }

        public PlanStepResult AdvancePlan(ICombatFrame frame, long epoch, PlanInvocation invocation)
        {
            var result = _inner.AdvancePlan(frame, epoch, invocation);
            if (result.Outcome == PlanStepOutcome.Execute && result.Intent is { } intent)
            {
                _decisions.Add(new DecisionRecord(
                    _nextExecuteSeq++,
                    frame.Header.SampledAtMs,
                    intent.ActionKey.Value,
                    ToSimulatedKind(intent.Kind),
                    $"plan:{invocation.PlanKey}:{invocation.StepKey}"));
            }
            return result;
        }

        public (string RuleId, int ExecuteSeq) MatchRuleAndSeq(
            long timestampMs,
            uint actionId,
            string actionKey,
            SimulatedActionKind kind,
            AcrOracleSolver.CachedSetup setup,
            ActionCatalog? catalog,
            ref int cursor)
        {
            var fallbackRule = kind == SimulatedActionKind.Gcd ? $"gcd:{actionKey}" : $"ogcd:{actionKey}";
            for (var i = cursor; i < _decisions.Count; i++)
            {
                var d = _decisions[i];
                if (d.SampledAtMs > timestampMs + 100)
                    break;
                if (timestampMs - d.SampledAtMs <= 4_500 && KeysCompatible(d.ActionKey, actionKey, actionId, setup, catalog))
                {
                    cursor = i + 1;
                    return (d.RuleId, d.ExecuteSeq);
                }
            }

            for (var i = _decisions.Count - 1; i >= 0; i--)
            {
                var d = _decisions[i];
                if (Math.Abs(d.SampledAtMs - timestampMs) <= 4_500 && KeysCompatible(d.ActionKey, actionKey, actionId, setup, catalog))
                    return (d.RuleId, d.ExecuteSeq);
            }

            return (fallbackRule, -1);
        }

        private static bool KeysCompatible(
            string decisionKey,
            string useLogKey,
            uint actionId,
            AcrOracleSolver.CachedSetup setup,
            ActionCatalog? catalog)
        {
            if (string.Equals(decisionKey, useLogKey, StringComparison.OrdinalIgnoreCase))
                return true;

            if (string.Equals(decisionKey, "masterful-blitz", StringComparison.OrdinalIgnoreCase)
                && useLogKey is "elixir-field" or "elixir-burst" or "flint-strike" or "rising-phoenix"
                    or "celestial-revolution" or "tornado-kick" or "phantom-rush")
            {
                return true;
            }

            if (catalog is not null && catalog.TryGetEntry(new ActionCatalogKey(decisionKey), out var decEntry))
            {
                if (decEntry.CanonicalId == actionId || decEntry.AoeReplacementId == actionId || decEntry.AreaDamageReplacementId == actionId)
                    return true;
                if (setup.SpecById.TryGetValue(actionId, out var spec) && spec.CanonicalId == decEntry.CanonicalId)
                    return true;
            }

            return false;
        }

        private bool TryBuildOverrideIntent(ICombatFrame frame, ForcedOverrideSpec spec, out ActionIntent intent)
        {
            intent = default;
            var catalog = _inner.ActionCatalog;
            if (!TryFindCatalogEntry(catalog, spec.OverrideActionKey, spec.OverrideActionId, out var entry))
                return false;

            if (entry.Kind == ActionKind.Potion)
            {
                if (!_potionEnabled)
                    return false;
                var potState = FrameQuery.Action(frame, entry.Key);
                if (potState is not { Availability: Availability.Available, IsUnlocked: true, IsUsable: true })
                    return false;
                intent = IntentBuild.Potion(entry.Key).Intent;
                return true;
            }

            if (FrameQuery.Action(frame, entry.Key) is not { Availability: Availability.Available, IsUnlocked: true, IsUsable: true } s
                || s.IsResourceSufficient == false)
            {
                return false;
            }

            var resolvedId = s.ResolvedId ?? entry.CanonicalId;
            if (resolvedId == 0)
                return false;

            var useSelfTarget = entry.TargetCompatibility == ActionTargetCompatibility.Self
                || (entry.TargetCompatibility == ActionTargetCompatibility.Any && (s.RangeYalms ?? 0f) <= 0f);

            if (!useSelfTarget)
            {
                if (_world.CurrentTargetObjectId is not { } tid)
                    return false;
                if (_world.CheckActionRange(resolvedId, ResolvedActionTarget.ForObjectId(tid)) != ActionRangeCheck.Ok)
                    return false;
            }

            var target = useSelfTarget ? ActionTarget.Self : ActionTarget.CurrentTarget;
            intent = entry.Kind == ActionKind.Ogcd
                ? IntentBuild.Ogcd(entry.Key, target: target).Intent
                : IntentBuild.Gcd(entry.Key, target: target).Intent;
            return true;
        }

        private static bool TryFindCatalogEntry(
            ActionCatalog catalog,
            string actionKey,
            uint actionId,
            out ActionCatalogEntry entry)
        {
            if (catalog.TryGetEntry(new ActionCatalogKey(actionKey), out entry))
                return true;

            foreach (var candidate in catalog.Entries)
            {
                if (actionId != 0 && (candidate.CanonicalId == actionId || candidate.AoeReplacementId == actionId || candidate.AreaDamageReplacementId == actionId))
                {
                    entry = candidate;
                    return true;
                }
            }

            entry = default;
            return false;
        }

        private static SimulatedActionKind ToSimulatedKind(ActionKind kind) => kind switch
        {
            ActionKind.Gcd => SimulatedActionKind.Gcd,
            ActionKind.Potion => SimulatedActionKind.Potion,
            ActionKind.Item => SimulatedActionKind.Item,
            _ => SimulatedActionKind.Ogcd,
        };

        private string? TryReadLatestTraceRuleId(long sampledAtMs, string actionKey)
        {
            if (_traceRing is null || _tryGetLatestMethod is null)
                return null;

            try
            {
                var args = new object?[] { null };
                if (_tryGetLatestMethod.Invoke(_traceRing, args) is true && args[0] is { } entry)
                {
                    var entryType = entry.GetType();
                    var ruleProp = entryType.GetProperty("RuleId");
                    var actProp = entryType.GetProperty("ActionKey");
                    var tsProp = entryType.GetProperty("SampledAtMs");
                    var entryTs = tsProp?.GetValue(entry) is long t ? t : -1L;
                    var actObj = actProp?.GetValue(entry);
                    var entryAct = actObj?.GetType().GetProperty("Value")?.GetValue(actObj) as string
                        ?? actObj?.ToString()
                        ?? string.Empty;
                    var entryRule = ruleProp?.GetValue(entry) as string;
                    if (!string.IsNullOrEmpty(entryRule)
                        && Math.Abs(entryTs - sampledAtMs) <= 200
                        && string.Equals(entryAct, actionKey, StringComparison.OrdinalIgnoreCase))
                    {
                        return entryRule;
                    }
                }
            }
            catch
            {
                // 回退至 resolverKey / source
            }

            return null;
        }

        private static (object? TraceRing, MethodInfo? TryGetLatest) TryExtractTraceRing(
            IRotationCallbackHost host,
            RotationManager manager)
        {
            try
            {
                var proxyType = host.GetType();
                var callbacksField = proxyType.GetField("_callbacks", BindingFlags.NonPublic | BindingFlags.Instance);
                var callbacksObj = callbacksField?.GetValue(host);
                var panelDictProp = callbacksObj?.GetType().GetProperty("StandalonePanelCallbacks");
                if (panelDictProp?.GetValue(callbacksObj) is not IReadOnlyDictionary<string, CallbackId> panelMap || panelMap.Count == 0)
                    return (null, null);

                var regField = typeof(RotationManager).GetField("_registry", BindingFlags.NonPublic | BindingFlags.Instance);
                var registry = regField?.GetValue(manager);
                var dictField = registry?.GetType().GetField("_callbacks", BindingFlags.NonPublic | BindingFlags.Instance);
                if (dictField?.GetValue(registry) is not System.Collections.IDictionary cells)
                    return (null, null);

                foreach (var cbId in panelMap.Values)
                {
                    if (!cells.Contains(cbId))
                        continue;
                    var cell = cells[cbId];
                    var delProp = cell?.GetType().GetProperty("Callback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                        ?? (MemberInfo?)cell?.GetType().GetField("Callback", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    var del = delProp switch
                    {
                        PropertyInfo p => p.GetValue(cell) as Delegate,
                        FieldInfo f => f.GetValue(cell) as Delegate,
                        _ => null,
                    };
                    var panel = del?.Target;
                    if (panel is null)
                        continue;

                    var monField = panel.GetType().GetField("_monitor", BindingFlags.NonPublic | BindingFlags.Instance);
                    var monitor = monField?.GetValue(panel);
                    var traceProp = monitor?.GetType().GetProperty("Trace", BindingFlags.Public | BindingFlags.Instance);
                    var traceRing = traceProp?.GetValue(monitor);
                    var tryGetLatest = traceRing?.GetType().GetMethod("TryGetLatest", BindingFlags.Public | BindingFlags.Instance);
                    if (traceRing is not null && tryGetLatest is not null)
                        return (traceRing, tryGetLatest);
                }
            }
            catch
            {
                // 调试面板不可访问时静默回退
            }

            return (null, null);
        }

        public AoeTargetingDecision SelectAoeTarget(in CombatFrame frame, AoeTargetingContext targets, long epoch) =>
            _inner.SelectAoeTarget(in frame, targets, epoch);
        public bool SupportsMitigation => _inner.SupportsMitigation;
        public MitigationAction? ResolveMitigation(ICombatFrame frame, MitigationRequest request, long epoch) =>
            _inner.ResolveMitigation(frame, request, epoch);
        public bool SupportsTankBusterMitigation => _inner.SupportsTankBusterMitigation;
        public bool IncludePartyTankBusterTargets => _inner.IncludePartyTankBusterTargets;
        public MitigationAction? ResolveTankBusterMitigation(ICombatFrame frame, MitigationRequest request, long epoch) =>
            _inner.ResolveTankBusterMitigation(frame, request, epoch);
        public string Name => _inner.Name;
        public string Author => _inner.Author;
        public IReadOnlyList<JobId> SupportedJobs => _inner.SupportedJobs;
        public int MinLevel => _inner.MinLevel;
        public int MaxLevel => _inner.MaxLevel;
        public string Kind => _inner.Kind;
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _inner.ResolverRegistrations;
        public IReadOnlyList<PlanDefinition> Plans => _inner.Plans;
        public IReadOnlyList<Command> NamedCommands => _inner.NamedCommands;
        public PackageSessionKey SessionKey => _inner.SessionKey;
        public ActionCatalog ActionCatalog => _inner.ActionCatalog;
        public IReadOnlyList<ICustomUiTab> CustomUiTabs => _inner.CustomUiTabs;
        public IReadOnlyList<string> CustomUiTabKeys => _inner.CustomUiTabKeys;
        public void DrawCustomUiTab(string tabNameKey, ICustomUiTabContext context) => _inner.DrawCustomUiTab(tabNameKey, context);
        public IReadOnlyList<StandalonePanelDescriptor> StandalonePanels => _inner.StandalonePanels;
        public void DrawStandalonePanel(string panelKey, IAcrPanelContext context) => _inner.DrawStandalonePanel(panelKey, context);
        public IReadOnlyList<RotationFactDeclaration> FactDeclarations => _inner.FactDeclarations;
        public ITimelineFactSource? FactSource => _inner.FactSource;
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues
        {
            get => _inner.SettingsValues;
            set => _inner.SettingsValues = value;
        }
        public bool Faulted => _inner.Faulted;
        public string? FaultDetail => _inner.FaultDetail;
        public NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch) =>
            _inner.InvokeNamedCommand(frame, commandName, epoch);
        public NamedCommandResult InvokeNamedCommand(ICombatFrame frame, string commandName, long epoch, IReadOnlyDictionary<string, TimelineValue>? arguments) =>
            _inner.InvokeNamedCommand(frame, commandName, epoch, arguments);
        public LifecycleNoticeResult OnEnter() => _inner.OnEnter();
        public LifecycleNoticeResult OnExit() => _inner.OnExit();
        public LifecycleNoticeResult OnExitForFailedSelection() => _inner.OnExitForFailedSelection();
        public void OnUpdate(ICombatFrame frame, long epoch) => _inner.OnUpdate(frame, epoch);
        public bool HasDeclaredSetting(string key) => _inner.HasDeclaredSetting(key);
        public byte? TryReadDesiredPositional() => _inner.TryReadDesiredPositional();
        public void OnSubmissionFailed(ActionCatalogKey actionKey, ErrorCode errorCode, ICombatFrame frame) =>
            _inner.OnSubmissionFailed(actionKey, errorCode, frame);
        public void OnExecutionEvent(ExecutionEvent executionEvent, ICombatFrame frame) =>
            _inner.OnExecutionEvent(executionEvent, frame);
        public void Dispose() { }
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
