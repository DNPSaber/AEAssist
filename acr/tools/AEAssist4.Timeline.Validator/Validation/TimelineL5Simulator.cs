using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Scripting;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// L5 校验器（多路径离线仿真）：
/// 使用 <see cref="SimulatedCombatWorld"/> + <see cref="EncounterPhaseTracker"/> +
/// <see cref="TimelineInterpreter"/> + <see cref="TimelineScriptHost"/> + 真实 ACR 包，
/// 从 <see cref="TimelineCompiledJobPlan"/> 派生爆发窗与减伤预期，自动生成并执行快杀、慢杀、
/// 随机分支/乱序池排列及 ±300ms 时序扰动轨迹，并与无时间轴基线对照 DPS 回归。
/// </summary>
public static class TimelineL5Simulator
{
    private const ulong PlayerObjectId = 1;
    private const ulong BossObjectId = 10;
    private const uint BossMaxHp = 10_000_000;
    private const long StepMs = 100;

    /// <summary>执行 L5 多路径离线仿真校验（<paramref name="fastMode"/> 为 <c>true</c> 时仅跑基准 + 主正常轨迹）。</summary>
    public static (List<ValidationFinding> Findings, Dictionary<string, double> Metrics) Simulate(
        ParsedValidationContext context,
        TimelinePublication? publication,
        string? encounterJson,
        string? jobJson,
        string? acrDir,
        string? jobOrigin,
        bool fastMode = false)
    {
        var findings = new List<ValidationFinding>();
        var metrics = new Dictionary<string, double>(StringComparer.Ordinal);
        var origin = jobOrigin ?? "<l5>";

        if (context.Schedule is not { } schedule)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L5,
                ValidationSeverity.Warning,
                "L5-NO-SCHEDULE",
                "Skipped L5 simulation because no encounter schedule is present.",
                origin));
            return (findings, metrics);
        }

        // 若无职业轴（仅副本轴验证），则跑纯阶段图仿真以确认状态机不卡死且全路径可执行。
        if (context.JobRoot is null || string.IsNullOrWhiteSpace(context.AcrId))
        {
            RunEncounterOnlyTrajectories(schedule, findings, metrics);
            return (findings, metrics);
        }

        var acrId = context.AcrId!;
        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(acrDir);
        if (resolvedAcrDir is null)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L5,
                ValidationSeverity.Error,
                "L5-ACR-DIR-NOT-FOUND",
                $"ACR directory not found for L5 simulation of '{acrId}'. Pass --acr-dir <dir>.",
                origin));
            return (findings, metrics);
        }

        ExportedAcrPackage? pkg;
        try
        {
            var packages = CapabilitiesCommand.ExportFromAcrDirectory(resolvedAcrDir, acrId);
            pkg = packages.FirstOrDefault(p => string.Equals(p.Info.RotationId.Value, acrId, StringComparison.Ordinal));
        }
        catch (Exception ex)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L5,
                ValidationSeverity.Error,
                "L5-ACR-LOAD-FAILED",
                $"Failed to inspect ACR package for '{acrId}' in '{resolvedAcrDir}': {ex.Message}",
                origin));
            return (findings, metrics);
        }

        if (pkg is null)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L5,
                ValidationSeverity.Error,
                "L5-ACR-NOT-FOUND",
                $"ACR '{acrId}' was not found in '{resolvedAcrDir}'.",
                origin));
            return (findings, metrics);
        }

        CompiledTimelineScript? standaloneCompiled = null;
        var effectiveContext = context;
        try
        {
            if (publication?.JobPlan is null && !context.ScriptCompileAttempted && context.ResolvedScriptSources.Count > 0)
            {
                var standaloneCacheDir = TimelineValidatorRunner.ResolvePersistentScriptCacheDirectory("job");
                effectiveContext = TimelineValidatorRunner.CompileAndExtractContext(context, standaloneCacheDir, compiledOverride: null);
                standaloneCompiled = effectiveContext.CompiledScript;
            }

            var jobPlan = publication?.JobPlan ?? effectiveContext.JobPlan;
            if (jobPlan is null)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L5,
                    ValidationSeverity.Error,
                    "L5-PLAN-EXTRACTION-FAILED",
                    "Cannot run L5 simulation because no compiled job plan was extracted from scripts.",
                    origin));
                return (findings, metrics);
            }

            var expectedBurstWindows = BuildExpectedBurstWindows(jobPlan);
            var expectedMitigations = BuildExpectedMitigations(jobPlan);
            var prePullCountdownMs = ComputePrePullCountdownMs(jobPlan);
            var encounterPositionalLocks = TimelinePositionalScriptAnalyzer.CountEncounterPositionalLocks(schedule);
            var positionalPlan = effectiveContext.PositionalScriptPlan
                ?? (effectiveContext.ResolvedScriptSources.Count > 0
                    ? TimelinePositionalScriptAnalyzer.Analyze(effectiveContext.ResolvedScriptSources, jobPlan)
                    : TimelinePositionalScriptPlan.Empty);
            var hasPositionalMetadata = encounterPositionalLocks > 0 || positionalPlan.HasAny;
            var isMeleeJob = InferJobRole(pkg.PrimaryJob) == JobRole.MeleeDps;
            metrics["expectedMitigations"] = expectedMitigations.Count;
            metrics["expectedBurstWindows"] = expectedBurstWindows.Count;
            if (hasPositionalMetadata)
            {
                metrics["encounterPositionalLocks"] = encounterPositionalLocks;
                metrics["plannedTrueNorthWindows"] = positionalPlan.RawPlannedWindows.Count;
                metrics["trueNorthReservations"] = positionalPlan.RawReservations.Count;
                metrics["trueNorthPolicies"] = positionalPlan.RawPolicies.Count;
            }

            var trajectories = GenerateTrajectories(schedule);
            if (fastMode && trajectories.Count > 1)
            {
                trajectories = [trajectories[0]];
                metrics["fastMode"] = 1;
            }

            // 先跑无时间轴基线，获取正常轨迹总威力。
            var normalTrajectory = trajectories[0];
            var baselineResult = ExecuteTrajectory(
                normalTrajectory,
                schedule,
                pkg,
                resolvedAcrDir,
                encounterJson: null,
                jobJson: null,
                effectiveContext.EncounterId,
                effectiveContext.ResolvedScriptSources,
                effectiveContext.ResolvedEncounterScriptSources,
                jobOrigin: jobOrigin,
                captureTimeline: false);

            var defaultPosition = PartyPositionDefaults.For(pkg.PrimaryJob, InferJobRole(pkg.PrimaryJob));
            metrics["baselinePotency"] = baselineResult.TotalPotency;
            metrics["trajectoryCount"] = trajectories.Count;

            for (var i = 0; i < trajectories.Count; i++)
            {
                var traj = trajectories[i];
                var result = ExecuteTrajectory(
                    traj,
                    schedule,
                    pkg,
                    resolvedAcrDir,
                    encounterJson,
                    jobJson,
                    effectiveContext.EncounterId,
                    effectiveContext.ResolvedScriptSources,
                    effectiveContext.ResolvedEncounterScriptSources,
                    jobOrigin: jobOrigin,
                    captureTimeline: true,
                    partyPositionOverride: defaultPosition,
                    prePullCountdownMs: prePullCountdownMs);

                if (!result.TimelineActivated)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-INTERPRETER-REJECTED",
                        $"Trajectory '{traj.Name}': timeline was not activated or was rejected by TimelineInterpreter ({result.ErrorDetail ?? "unknown reason"}).",
                        origin));
                    continue;
                }

                // 1. 断言无条件命令监听按时触发且未被 ACR 拒绝。
                VerifyScheduledMitigations(traj, result, expectedMitigations, defaultPosition, origin, findings);
                metrics[$"{traj.Name}.confirmations"] = result.Confirmations;
                metrics[$"{traj.Name}.unconfirmedCommands"] = result.UnconfirmedCommands;
                metrics[$"{traj.Name}.undecidableConfirmations"] = result.UndecidableConfirmations;
                metrics[$"{traj.Name}.phaseBoundScopeExits"] = result.PhaseBoundScopeExits;
                metrics[$"{traj.Name}.scopeTimeouts"] = result.ScopeTimeouts;
                metrics[$"{traj.Name}.scopeHoldFrames"] = result.ScopeHoldFrames;
                if (hasPositionalMetadata || result.PositionalGuidanceFrames > 0)
                {
                    metrics[$"{traj.Name}.positionalGuidanceFrames"] = result.PositionalGuidanceFrames;
                    metrics[$"{traj.Name}.maxPositionalLockWindows"] = result.MaxPositionalLockWindows;
                    metrics[$"{traj.Name}.maxTrueNorthReservations"] = result.MaxTrueNorthReservations;
                }
                if (hasPositionalMetadata || isMeleeJob || result.TrueNorthCasts > 0)
                {
                    metrics[$"{traj.Name}.trueNorthCasts"] = result.TrueNorthCasts;
                }

                if (result.UnconfirmedCommands > 0)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-UNCONFIRMED-COMMAND",
                        $"Trajectory '{traj.Name}': {result.UnconfirmedCommands} command confirmations expired.",
                        origin));
                }

                if (result.UndecidableConfirmations > 0)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Warning,
                        "L5-CONFIRMATION-UNDECIDABLE",
                        $"Trajectory '{traj.Name}': {result.UndecidableConfirmations} confirmation windows were evicted from execution history; outcome stays unknown (not counted as failure).",
                        origin));
                }

                // 2. 断言 AllowBurstWindow / HoldBurstWindow 爆发控制窗口被遵守。
                VerifyBurstControl(traj, result, expectedBurstWindows, origin, findings);

                // 3. 记录主轨迹与基线 DPS 对照。
                if (i == 0)
                {
                    metrics["timelinePotency"] = result.TotalPotency;
                    if (baselineResult.TotalPotency > 0)
                    {
                        var ratio = result.TotalPotency / baselineResult.TotalPotency;
                        metrics["potencyRatio"] = ratio;
                        if (ratio < 0.50)
                        {
                            findings.Add(new ValidationFinding(
                                ValidationLevel.L5,
                                ValidationSeverity.Error,
                                "L5-DPS-REGRESSION",
                                $"Severe simulated DPS drop on trajectory '{traj.Name}': timeline potency {result.TotalPotency:F0} vs baseline {baselineResult.TotalPotency:F0} ({ratio:P1}).",
                                origin,
                                new Dictionary<string, string>(StringComparer.Ordinal)
                                {
                                    ["trajectory"] = traj.Name,
                                    ["ratio"] = ratio.ToString("P1", System.Globalization.CultureInfo.InvariantCulture),
                                }));
                        }
                    }
                }
            }

            // 若脚本包含限定到其它队内位置的减伤监听（如双 T 同轴的 ST 分支），补跑对应位置的主轨迹校验。
            var extraPositions = CollectExtraPositions(expectedMitigations, defaultPosition);
            foreach (var extraPos in extraPositions)
            {
                var posTrajName = $"{normalTrajectory.Name}@{extraPos.ToShortCode()}";
                var posResult = ExecuteTrajectory(
                    normalTrajectory,
                    schedule,
                    pkg,
                    resolvedAcrDir,
                    encounterJson,
                    jobJson,
                    effectiveContext.EncounterId,
                    effectiveContext.ResolvedScriptSources,
                    effectiveContext.ResolvedEncounterScriptSources,
                    jobOrigin: jobOrigin,
                    captureTimeline: true,
                    partyPositionOverride: extraPos,
                    prePullCountdownMs: prePullCountdownMs);

                if (!posResult.TimelineActivated)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-INTERPRETER-REJECTED",
                        $"Trajectory '{posTrajName}': timeline was not activated or was rejected by TimelineInterpreter ({posResult.ErrorDetail ?? "unknown reason"}).",
                        origin));
                    continue;
                }

                VerifyScheduledMitigations(normalTrajectory with { Name = posTrajName }, posResult, expectedMitigations, extraPos, origin, findings);
                if (posResult.UnconfirmedCommands > 0)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-UNCONFIRMED-COMMAND",
                        $"Trajectory '{posTrajName}': {posResult.UnconfirmedCommands} command confirmations expired.",
                        origin));
                }
            }

            return (findings, metrics);
        }
        finally
        {
            standaloneCompiled?.Dispose();
        }
    }

    private static void RunEncounterOnlyTrajectories(
        TimelineSchedule schedule,
        List<ValidationFinding> findings,
        Dictionary<string, double> metrics)
    {
        var trajectories = GenerateTrajectories(schedule);
        metrics["trajectoryCount"] = trajectories.Count;
        var encounterPositionalLocks = TimelinePositionalScriptAnalyzer.CountEncounterPositionalLocks(schedule);
        if (encounterPositionalLocks > 0)
            metrics["encounterPositionalLocks"] = encounterPositionalLocks;

        foreach (var traj in trajectories)
        {
            var tracker = new EncounterPhaseTracker();
            tracker.SetGraph(schedule.PhaseGraph);

            var driver = new PhaseTrajectoryDriver(schedule, traj);
            var visited = new HashSet<string>(StringComparer.Ordinal);
            ulong seq = 0;

            for (long elapsed = 0; elapsed <= traj.SimDurationMs; elapsed += StepMs)
            {
                var bossHp = driver.ComputeBossHp(elapsed);
                var castId = driver.GetActiveCast(elapsed, tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs);
                var bossEntity = new EntitySnapshot(
                    BossObjectId,
                    driver.PrimaryBossDataId,
                    CombatEntityCategory.Hostile,
                    new Vector3(0, 0, 2.5f),
                    1f,
                    0f,
                    IsMoving: false,
                    IsCasting: castId != 0,
                    CastActionId: castId == 0 ? null : castId,
                    CastRemainingMs: castId == 0 ? null : 1500L,
                    IsTargetable: driver.IsBossTargetable(elapsed, tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs),
                    IsHostile: true,
                    IsDead: false,
                    InCombat: true,
                    CurrentHp: bossHp,
                    MaxHp: BossMaxHp,
                    CurrentMp: null,
                    MaxMp: null,
                    CurrentTargetObjectId: PlayerObjectId,
                    IsDummy: true)
                {
                    IsBoss = true,
                };

                var entities = driver.BuildEntities(elapsed, bossEntity, tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs);
                var synthEvents = driver.BuildFrameEvents(
                    elapsed, tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs, BossObjectId, ref seq, out var synthStatuses, out var voiceText);
                if (!string.IsNullOrEmpty(voiceText))
                    tracker.NotifyVoiceLine(voiceText);

                var weatherId = driver.GetWeatherId(tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs);
                var frame = default(CombatFrame) with
                {
                    Header = new CombatFrameHeader(1000 + elapsed, 1, 1),
                    Encounter = new EncounterSnapshot(true, elapsed, null, 1, 1, DutyState.InProgress, weatherId, false, true, false, 100),
                    Entities = entities,
                    Statuses = synthStatuses,
                    Events = new CombatEventBatch(1000 + elapsed, 1000 + elapsed, new EventLoss(EventLossKind.Complete, null), synthEvents),
                };

                var synthVars = driver.BuildSynthVariables(tracker.CurrentState.PhaseId, tracker.CurrentState.PhaseElapsedMs);
                var state = tracker.Tick(in frame, synthVars);
                if (state.PhaseId is not null)
                    visited.Add(state.PhaseId);
            }

            if (schedule.PhaseGraph is not { } graph)
                continue;

            var last = graph.Phases.FirstOrDefault(p => p.Id == tracker.CurrentState.PhaseId);
            var complete = traj.Name == "normal" || traj.BranchChoiceByPhase.Count != 0;
            if (last is null || (complete && (last.Transitions.Count != 0 || traj.BranchChoiceByPhase.Keys.Any(id => !visited.Contains(id)))))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L5,
                    ValidationSeverity.Error,
                    "L5-PHASE-TRACKER-STUCK",
                    $"Trajectory '{traj.Name}' did not complete its phase path. Last: '{last?.Id}', visited: {string.Join(", ", visited)}."));
            }
        }
    }

    private static TrajectoryRunResult ExecuteTrajectory(
        SimulationTrajectory traj,
        TimelineSchedule schedule,
        ExportedAcrPackage pkg,
        string acrDir,
        string? encounterJson,
        string? jobJson,
        string? encounterId,
        IReadOnlyList<TimelineScriptSource> resolvedScriptSources,
        IReadOnlyList<TimelineScriptSource> resolvedEncounterScriptSources,
        string? jobOrigin,
        bool captureTimeline,
        PartyPosition? partyPositionOverride = null,
        long prePullCountdownMs = 0)
    {
        var tempConfigDir = Path.Combine(Path.GetTempPath(), "ae-l5-sim-" + Guid.NewGuid().ToString("N"));
        var tempRuntimeRoot = Path.Combine(Path.GetTempPath(), "ae-l5-rt-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);
        Directory.CreateDirectory(tempRuntimeRoot);

        try
        {
            if (captureTimeline && jobJson is not null)
                StageTimelineFiles(tempRuntimeRoot, pkg.Info.RotationId.Value, encounterJson, jobJson, encounterId, resolvedScriptSources, resolvedEncounterScriptSources, jobOrigin);

            var world = new SimulatedCombatWorld();
            var role = InferJobRole(pkg.PrimaryJob);
            world.SetPlayer(SimulatedPlayer.Default with { Job = pkg.PrimaryJob, Level = 100, Role = role });
            world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = true });

            var jobDefinition = JobCatalog.For(pkg.PrimaryJob);
            if (jobDefinition is not null)
            {
                world.DeclareRange(jobDefinition.World.ActionsForLevel(100));
                if (jobDefinition.World.Potion is { } potion)
                {
                    world.Declare(potion);
                    world.SetPotionItemId(potion.ActionId);
                }
                world.SetGauge(jobDefinition.World.CreateGaugeModel().GetPayload());
            }

            var effectivePlayerPosition = partyPositionOverride is { } posOv && posOv != PartyPosition.None
                ? posOv
                : PartyPositionDefaults.For(pkg.PrimaryJob, role);
            var driver = new PhaseTrajectoryDriver(schedule, traj);
            var initialParty = BuildParty(pkg.PrimaryJob, role, effectivePlayerPosition);
            var bossTargetObjectId = PlayerObjectId;
            for (var pi = 0; pi < initialParty.Length; pi++)
            {
                if (initialParty[pi].ResolvedPartyPosition == PartyPosition.MT)
                {
                    bossTargetObjectId = initialParty[pi].ObjectId;
                    break;
                }
            }
            var initialBoss = CreateBossSimEntity(driver, 0, BossMaxHp, 0, null, 0, bossTargetObjectId);
            world.SetParty(initialParty);
            world.SetEntities(BuildWorldEntities(world.Player, initialBoss, initialParty, driver, 0, null, 0));
            world.SetCurrentTarget(BossObjectId);
            world.SetUserTargetObservation(TargetObservationOrigin.User, BossObjectId, CombatEntityCategory.Hostile);
            world.SetSchedule(new FightSchedule(schedule));

            var dispatches = new List<RecordedDispatch>();
            long combatStartWorldMs = 0;
            var host = new MockDalamudHost(world, tempConfigDir);
            var services = new ServiceCollection();
            services.AddSingleton<IDalamudHost>(host);

            using var core = CoreEntry.Initialize(services, overrides =>
            {
                RemoveService(overrides, typeof(RuntimePathLayout));
                overrides.AddSingleton(RuntimePathLayout.Resolve(tempRuntimeRoot, tempConfigDir));
                overrides.AddSingleton(world);
                SimulatorEnvironment.Apply(overrides, world);
                overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
                RemoveService(overrides, typeof(IBindingDispatcher));
                overrides.AddSingleton<IBindingDispatcher>(sp =>
                {
                    var inner = new BindingDispatcher(
                        sp.GetRequiredService<ICombatRoutineService>(),
                        sp.GetRequiredService<IRotationUiService>());
                    return new RecordingBindingDispatcher(inner, dispatches, world, () => combatStartWorldMs);
                });
            });

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;

            var manager = App.Resolve<RotationManager>();
            manager.SetAcrRootDirectory(acrDir);
            // 仅装载目标 ACR 包目录，避免每条轨迹把全部 24 个 ACR 包都重载一遍；若目录无法唯一解析则回退全量重载。
            if (!string.IsNullOrWhiteSpace(pkg.FolderPath) && Directory.Exists(pkg.FolderPath))
                manager.ReloadAll([pkg.FolderPath]);
            else
                manager.ReloadAll();

            var rotationKey = $"{pkg.Identity.PackageId.Value}::{pkg.Identity.RotationId.Value}";
            if (!manager.SelectRotationByKey(rotationKey))
            {
                return new TrajectoryRunResult(
                    false,
                    $"Could not select rotation '{rotationKey}'.",
                    0,
                    [],
                    [],
                    []);
            }

            var combat = App.Resolve<ICombatRoutineService>();
            var interpreter = App.Resolve<TimelineInterpreter>();
            var positionalGuidance = App.GetService<ITimelinePositionalGuidanceChannel>();
            combat.IsEnabled = true;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            if (partyPositionOverride is { } posOverride && posOverride != PartyPosition.None)
                combat.PartyPositionOverride = posOverride;

            var phaseVisits = new List<PhaseVisitRecord>();
            var burstSamples = new List<(long ElapsedMs, bool BurstDisabled)>();
            var scopeHoldFrames = 0;
            var positionalGuidanceFrames = 0;
            var maxPositionalLockWindows = 0;
            var maxTrueNorthReservations = 0;
            string? lastPhaseId = null;
            long lastPhaseTransitionCount = -1;
            PhaseVisitRecord? currentVisit = null;
            ulong simSeq = 0;
            byte lastWeatherId = 1;

            if (captureTimeline && prePullCountdownMs > 0)
            {
                world.SetEncounter(world.Encounter with
                {
                    InCombat = false,
                    CombatElapsedMs = null,
                    CountdownRemainingMs = prePullCountdownMs,
                    WeatherId = lastWeatherId,
                });
                for (long pre = 0; pre < prePullCountdownMs; pre += StepMs)
                {
                    world.Advance(StepMs);
                    host.MockFramework.TriggerFrame();
                }

                combatStartWorldMs = world.MonotonicTimeMs;
                world.SetEncounter(world.Encounter with
                {
                    InCombat = true,
                    CombatElapsedMs = 0,
                    CountdownRemainingMs = null,
                    WeatherId = lastWeatherId,
                });
            }

            for (long elapsed = 0; elapsed <= traj.SimDurationMs; elapsed += StepMs)
            {
                var currentPhaseId = interpreter.PhaseState.PhaseId;
                var currentPhaseElapsed = interpreter.PhaseState.PhaseElapsedMs;
                var weatherId = driver.GetWeatherId(currentPhaseId, currentPhaseElapsed);
                if (weatherId != lastWeatherId)
                {
                    world.SetEncounter(world.Encounter with { WeatherId = weatherId });
                    lastWeatherId = weatherId;
                }
                var bossHp = driver.ComputeBossHp(elapsed);
                var bossEntity = CreateBossSimEntity(driver, elapsed, bossHp, driver.GetActiveCast(elapsed, currentPhaseId, currentPhaseElapsed), currentPhaseId, currentPhaseElapsed, bossTargetObjectId);
                var baseEntities = BuildWorldEntities(world.Player, bossEntity, initialParty, driver, elapsed, currentPhaseId, currentPhaseElapsed);
                // SetEntities 是整表覆盖：把 SetSchedule 创建、当前仍在实体表里的时间轴目标实体合并保留，
                // 否则 EnsureCurrentTarget 仍会从时间轴目标表选出已被清掉的 ObjectId（0x40000000+）。
                var mergedEntities = new List<SimEntity>(baseEntities.Length + 8);
                var baseIds = new HashSet<ulong>(baseEntities.Length);
                foreach (var existing in baseEntities)
                    baseIds.Add(existing.Snapshot.ObjectId);
                foreach (var timelineTarget in world.TimelineTargets)
                {
                    if (timelineTarget.ObjectId == 0 || timelineTarget.ObjectId == BossObjectId)
                        continue;
                    if (!world.TryGetEntity(timelineTarget.ObjectId, out var timelineEntity))
                        continue;
                    if (baseIds.Add(timelineEntity.Snapshot.ObjectId))
                        mergedEntities.Add(timelineEntity);
                }
                mergedEntities.AddRange(baseEntities);
                world.SetEntities(mergedEntities.ToArray());
                world.SetCurrentTarget(BossObjectId);

                // 为非读条类阶段转移边（ActionEffect/StatusChanged/CastFinished/VoiceLine 等）注入脉冲事件。
                var synthEvents = driver.BuildFrameEvents(
                    elapsed, currentPhaseId, currentPhaseElapsed, BossObjectId, ref simSeq, out _, out var voiceText);
                for (var e = 0; e < synthEvents.Length; e++)
                {
                    ref readonly var ev = ref synthEvents[e];
                    switch (ev.Kind)
                    {
                        case CombatEventKind.ActionEffect:
                            world.EmitNpcActionEffect(BossObjectId, ev.ActionId, ev.TargetObjectId, ev.AuxiliaryValue);
                            break;
                        case CombatEventKind.CastFinished:
                            world.StartNpcCast(BossObjectId, ev.ActionId, 0, PlayerObjectId, emitActionEffect: false);
                            break;
                        case CombatEventKind.StatusApplied:
                            world.ApplyNpcStatus(ev.TargetObjectId ?? BossObjectId, ev.ActionId, ev.ActorObjectId, 5_000, (byte)Math.Clamp(ev.AuxiliaryValue, 1u, 255u));
                            break;
                        case CombatEventKind.StatusRemoved:
                            world.RemoveNpcStatus(ev.TargetObjectId ?? BossObjectId, ev.ActionId);
                            break;
                    }
                }

                if (!string.IsNullOrEmpty(voiceText))
                    interpreter.NotifyVoiceLine(voiceText);

                var synthVars = driver.BuildSynthVariables(currentPhaseId, currentPhaseElapsed);
                if (synthVars is not null && interpreter.Variables is Dictionary<string, TimelineValue> interpVars)
                {
                    foreach (var (varName, varVal) in synthVars)
                    {
                        if (!interpVars.TryGetValue(varName, out var existing)
                            || existing.Kind != varVal.Kind
                            || !string.Equals(existing.Utf8String, varVal.Utf8String, StringComparison.Ordinal))
                        {
                            interpVars[varName] = varVal;
                        }
                    }
                }

                world.Advance(StepMs);
                // 时间轴目标的绝对可选中区间会随分支/扰动轨迹错位；主 Boss 按阶段窗口（driver）重算。
                world.SetEntityTargetable(BossObjectId, driver.IsBossTargetable(elapsed, currentPhaseId, currentPhaseElapsed));
                // 合成 PhaseActor 会随阶段切换消失或退役为不可选中；当前目标若指向它，会误伤 ACR 的敌对命令，先拉回主 Boss。
                if (world.CurrentTargetObjectId is { } currentTargetId
                    && (!world.TryGetEntity(currentTargetId, out var currentTargetEntity)
                        || currentTargetEntity.Snapshot.IsTargetable != true))
                {
                    world.SetCurrentTarget(BossObjectId);
                }
                host.MockFramework.TriggerFrame();

                var state = interpreter.PhaseState;
                if (state.PhaseId is not null)
                {
                    if (!string.Equals(state.PhaseId, lastPhaseId, StringComparison.Ordinal) || state.TransitionCount != lastPhaseTransitionCount)
                    {
                        currentVisit = new PhaseVisitRecord(state.PhaseId, elapsed, state.PhaseElapsedMs, state.PhaseElapsedMs);
                        phaseVisits.Add(currentVisit);
                        lastPhaseId = state.PhaseId;
                        lastPhaseTransitionCount = state.TransitionCount;
                    }
                    else if (currentVisit is not null && state.PhaseElapsedMs > currentVisit.MaxElapsedMs)
                    {
                        currentVisit.MaxElapsedMs = state.PhaseElapsedMs;
                    }
                }

                var lastFrame = combat.Snapshot.LastFrame;
                if (interpreter.ScopeHoldsBurst)
                    scopeHoldFrames++;
                if (positionalGuidance is not null)
                {
                    var posSnap = positionalGuidance.GetSnapshot(world.MonotonicTimeMs);
                    if (posSnap.HasGuidance)
                        positionalGuidanceFrames++;
                    if (posSnap.LockWindowCount > maxPositionalLockWindows)
                        maxPositionalLockWindows = posSnap.LockWindowCount;
                    if (posSnap.ReservationCount > maxTrueNorthReservations)
                        maxTrueNorthReservations = posSnap.ReservationCount;
                }
                burstSamples.Add((elapsed, lastFrame.BurstDisabled));
            }

            var trueNorthCasts = 0;
            var useLog = world.UseLog;
            for (var u = 0; u < useLog.Count; u++)
            {
                if (useLog[u].ActionId == JobActionPositional.TrueNorthActionId)
                    trueNorthCasts++;
            }

            if (captureTimeline && combat.ActiveTimelineName is null)
            {
                return new TrajectoryRunResult(
                    false,
                    "CombatRoutineService.ActiveTimelineName remained null after simulation ticks.",
                    world.TotalPotency,
                    phaseVisits,
                    dispatches,
                    burstSamples,
                    PositionalGuidanceFrames: positionalGuidanceFrames,
                    MaxPositionalLockWindows: maxPositionalLockWindows,
                    MaxTrueNorthReservations: maxTrueNorthReservations,
                    TrueNorthCasts: trueNorthCasts);
            }

            return new TrajectoryRunResult(
                true,
                null,
                world.TotalPotency,
                phaseVisits,
                dispatches,
                burstSamples,
                interpreter.Confirmations,
                interpreter.ScopeTimeouts,
                scopeHoldFrames,
                interpreter.UnconfirmedCommands,
                interpreter.UndecidableConfirmations,
                interpreter.PhaseBoundScopeExits,
                positionalGuidanceFrames,
                maxPositionalLockWindows,
                maxTrueNorthReservations,
                trueNorthCasts);
        }
        finally
        {
            if (Directory.Exists(tempConfigDir))
            {
                try { Directory.Delete(tempConfigDir, recursive: true); }
                catch { /* ignore cleanup lock */ }
            }
            if (Directory.Exists(tempRuntimeRoot))
            {
                try { Directory.Delete(tempRuntimeRoot, recursive: true); }
                catch { /* ignore cleanup lock */ }
            }
        }
    }

    private static List<ExpectedBurstWindow> BuildExpectedBurstWindows(TimelineCompiledJobPlan jobPlan)
    {
        if (jobPlan.PhaseBurstWindows.Count > 0)
        {
            var phased = new List<ExpectedBurstWindow>(jobPlan.PhaseBurstWindows.Count);
            foreach (var bw in jobPlan.PhaseBurstWindows)
            {
                var phaseId = string.IsNullOrWhiteSpace(bw.PhaseId) || bw.PhaseId == "*" ? null : bw.PhaseId;
                phased.Add(new ExpectedBurstWindow(phaseId, bw.StartMs, bw.EndMs, bw.Mode == TimelineBurstMode.Allowed));
            }
            return phased;
        }

        var result = new List<ExpectedBurstWindow>(jobPlan.ProjectedBurstWindows.Count);
        foreach (var bw in jobPlan.ProjectedBurstWindows)
            result.Add(new ExpectedBurstWindow(null, bw.StartMs, bw.EndMs, bw.Mode == TimelineBurstMode.Allowed));
        return result;
    }

    private static List<ExpectedMitigation> BuildExpectedMitigations(TimelineCompiledJobPlan jobPlan)
    {
        var result = new List<ExpectedMitigation>();
        foreach (var watch in jobPlan.Watches)
        {
            if (watch.ActionKind != TimelineWatchActionKind.Command || string.IsNullOrWhiteSpace(watch.CommandName))
                continue;

            var phaseId = watch.ResolvedPhaseId ?? watch.PhaseId;
            if (string.IsNullOrWhiteSpace(phaseId) || phaseId == "*")
                phaseId = null;

            switch (watch.Kind)
            {
                case TimelineWatchKind.Mechanic when watch.TriggerOffsetMs is { } trig:
                    result.Add(new ExpectedMitigation(
                        watch.ResolvedEventId ?? $"mech#{watch.Index}",
                        phaseId,
                        trig,
                        trig + Math.Max(0L, watch.WindowMs),
                        watch.CommandName!,
                        watch.AllowedPositions));
                    break;

                case TimelineWatchKind.PhaseTime:
                    result.Add(new ExpectedMitigation(
                        $"phaseTime@{watch.OffsetMs}ms",
                        phaseId,
                        watch.OffsetMs,
                        watch.OffsetMs + watch.WindowMs,
                        watch.CommandName!,
                        watch.AllowedPositions));
                    break;

                case TimelineWatchKind.PhaseEnter:
                    result.Add(new ExpectedMitigation(
                        $"phaseEnter@{watch.PhaseId}",
                        phaseId,
                        0L,
                        2_000L,
                        watch.CommandName!,
                        watch.AllowedPositions));
                    break;

                case TimelineWatchKind.Countdown:
                    result.Add(new ExpectedMitigation(
                        $"countdown@{watch.CountdownRemainingMs}ms",
                        null,
                        -watch.CountdownRemainingMs,
                        -watch.CountdownRemainingMs + Math.Max(500L, watch.WindowMs),
                        watch.CommandName!,
                        watch.AllowedPositions,
                        IsCountdown: true));
                    break;
            }
        }

        return result;
    }

    private static long ComputePrePullCountdownMs(TimelineCompiledJobPlan jobPlan)
    {
        var hasPrePull = false;
        long maxCountdownMs = 0;
        foreach (var watch in jobPlan.Watches)
        {
            if (watch.Kind == TimelineWatchKind.Countdown)
            {
                hasPrePull = true;
                if (watch.CountdownRemainingMs > maxCountdownMs)
                    maxCountdownMs = watch.CountdownRemainingMs;
            }
            else if (watch.Kind == TimelineWatchKind.PullInit)
            {
                hasPrePull = true;
            }
        }

        if (!hasPrePull)
            return 0;

        return Math.Clamp(maxCountdownMs + 500L, 1_000L, 15_000L);
    }

    private static List<PartyPosition> CollectExtraPositions(IReadOnlyList<ExpectedMitigation> expected, PartyPosition defaultPosition)
    {
        var union = PartyPositionMask.None;
        for (var i = 0; i < expected.Count; i++)
        {
            var mask = expected[i].AllowedPositions;
            if (mask != PartyPositionMask.All && !mask.Matches(defaultPosition))
                union |= mask;
        }

        if (union == PartyPositionMask.None)
            return [];

        var covered = defaultPosition.ToMask();
        var positions = new List<PartyPosition>();
        for (var i = 0; i < expected.Count; i++)
        {
            var mask = expected[i].AllowedPositions;
            if (mask == PartyPositionMask.All || (mask & covered) != PartyPositionMask.None)
                continue;

            for (var bit = 0; bit < 8; bit++)
            {
                var bitMask = (PartyPositionMask)(1 << bit);
                if ((mask & bitMask) == PartyPositionMask.None)
                    continue;
                positions.Add((PartyPosition)(bit + 1));
                covered |= bitMask;
                break;
            }
        }
        return positions;
    }

    private static void VerifyScheduledMitigations(
        SimulationTrajectory traj,
        TrajectoryRunResult result,
        IReadOnlyList<ExpectedMitigation> expected,
        PartyPosition activePosition,
        string origin,
        List<ValidationFinding> findings)
    {
        foreach (var item in expected)
        {
            if (!item.AllowedPositions.Matches(activePosition))
                continue;
            if (item.IsCountdown)
            {
                var cdMatches = result.Dispatches
                    .Where(d => d.Kind == BindingKind.Command
                        && string.Equals(d.Name, item.Command, StringComparison.Ordinal)
                        && d.WorldMs <= 500L)
                    .ToList();
                var cdDispatched = cdMatches.FirstOrDefault(static d => d.Outcome != BindingDispatchOutcome.Rejected)
                    ?? cdMatches.FirstOrDefault();
                if (cdDispatched is null)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-MITIGATION-NOT-FIRED",
                        $"Trajectory '{traj.Name}': scheduled pre-pull command '{item.Command}' for '{item.EventId}' did not dispatch.",
                        origin,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["trajectory"] = traj.Name,
                            ["command"] = item.Command,
                            ["eventId"] = item.EventId,
                        }));
                }
                else if (cdDispatched.Outcome == BindingDispatchOutcome.Rejected)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-MITIGATION-REJECTED",
                        $"Trajectory '{traj.Name}': scheduled pre-pull command '{item.Command}' for '{item.EventId}' was rejected at {cdDispatched.WorldMs}ms.",
                        origin,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["trajectory"] = traj.Name,
                            ["command"] = item.Command,
                            ["eventId"] = item.EventId,
                        }));
                }
                continue;
            }

            var matchingVisits = item.PhaseId is null
                ? [new PhaseVisitRecord("global", 0, traj.SimDurationMs)]
                : result.PhaseVisits.Where(v => string.Equals(v.PhaseId, item.PhaseId, StringComparison.Ordinal)).ToList();

            foreach (var visit in matchingVisits)
            {
                if (visit.MaxElapsedMs < item.TriggerOffsetMs + 500 || visit.EntryOffsetMs > item.DeadlineMs)
                    continue;

                var expectedWorldMs = visit.EnterWorldMs + Math.Max(0, item.TriggerOffsetMs - visit.EntryOffsetMs);
                var matchingDispatches = result.Dispatches
                    .Where(d => d.Kind == BindingKind.Command
                        && string.Equals(d.Name, item.Command, StringComparison.Ordinal)
                        && d.WorldMs >= visit.EnterWorldMs - 100
                        && d.WorldMs <= expectedWorldMs + 1_500)
                    .ToList();
                var dispatched = matchingDispatches.FirstOrDefault(static d => d.Outcome != BindingDispatchOutcome.Rejected)
                    ?? matchingDispatches.FirstOrDefault();

                if (dispatched is null)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-MITIGATION-NOT-FIRED",
                        $"Trajectory '{traj.Name}': scheduled mitigation '{item.Command}' for event '{item.EventId}' (phase '{item.PhaseId ?? "global"}'@{item.TriggerOffsetMs}ms) did not dispatch.",
                        origin,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["trajectory"] = traj.Name,
                            ["command"] = item.Command,
                            ["eventId"] = item.EventId,
                        }));
                }
                else if (dispatched.Outcome == BindingDispatchOutcome.Rejected)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-MITIGATION-REJECTED",
                        $"Trajectory '{traj.Name}': scheduled mitigation '{item.Command}' for event '{item.EventId}' was rejected at {dispatched.WorldMs}ms (likely on cooldown or unavailable).",
                        origin,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["trajectory"] = traj.Name,
                            ["command"] = item.Command,
                            ["eventId"] = item.EventId,
                        }));
                }
            }
        }
    }

    private static void VerifyBurstControl(
        SimulationTrajectory traj,
        TrajectoryRunResult result,
        IReadOnlyList<ExpectedBurstWindow> windows,
        string origin,
        List<ValidationFinding> findings)
    {
        foreach (var win in windows)
        {
            if (win.EndMs - win.StartMs < 1_500)
                continue;

            var matchingVisits = win.PhaseId is null
                ? [new PhaseVisitRecord("global", 0, traj.SimDurationMs)]
                : result.PhaseVisits.Where(v => string.Equals(v.PhaseId, win.PhaseId, StringComparison.Ordinal)).ToList();

            foreach (var visit in matchingVisits)
            {
                if (visit.MaxElapsedMs <= win.StartMs || visit.EntryOffsetMs >= win.EndMs)
                    continue;

                var visitEndWorldMs = visit.EnterWorldMs + Math.Max(0, visit.MaxElapsedMs - visit.EntryOffsetMs);
                var winStartWorldMs = visit.EnterWorldMs + Math.Max(0, win.StartMs - visit.EntryOffsetMs);
                var winEndWorldMs = Math.Min(visitEndWorldMs, visit.EnterWorldMs + Math.Max(0, win.EndMs - visit.EntryOffsetMs));
                if (winEndWorldMs - winStartWorldMs < 1_500)
                    continue;

                var checkStart = winStartWorldMs + 600;
                var checkEnd = Math.Min(winEndWorldMs - 400, traj.SimDurationMs);
                if (checkEnd <= checkStart)
                    continue;

                var sample = result.BurstSamples.FirstOrDefault(s => s.ElapsedMs >= checkStart && s.ElapsedMs <= checkEnd);
                if (sample == default && result.BurstSamples.All(s => s.ElapsedMs < checkStart))
                    continue;

                var expectedDisabled = !win.Allowed;
                if (sample.BurstDisabled != expectedDisabled)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L5,
                        ValidationSeverity.Error,
                        "L5-BURST-CONTROL-VIOLATED",
                        $"Trajectory '{traj.Name}': burst window [{win.StartMs},{win.EndMs}) in phase '{win.PhaseId ?? "global"}' mode={(win.Allowed ? "allowed" : "forbidden")} expected BurstDisabled={expectedDisabled} at {sample.ElapsedMs}ms, observed {sample.BurstDisabled}.",
                        origin,
                        new Dictionary<string, string>(StringComparer.Ordinal)
                        {
                            ["trajectory"] = traj.Name,
                            ["phaseId"] = win.PhaseId ?? "global",
                        }));
                }
            }
        }
    }

    private static List<SimulationTrajectory> GenerateTrajectories(TimelineSchedule schedule)
    {
        var list = new List<SimulationTrajectory>();
        var nominalLen = Math.Max(5_000L, schedule.LengthMs);

        list.Add(new SimulationTrajectory("normal", nominalLen, nominalLen, 0, new Dictionary<string, int>(StringComparer.Ordinal)));

        var fastSimLen = Math.Max(15_000L, (long)(nominalLen * 0.70));
        var fastHpLen = Math.Max(10_000L, (long)(nominalLen * 0.55));
        list.Add(new SimulationTrajectory("fast-kill", fastSimLen, fastHpLen, 0, new Dictionary<string, int>(StringComparer.Ordinal)));

        var slowHpLen = (long)(nominalLen * 1.25);
        list.Add(new SimulationTrajectory("slow-kill", nominalLen, slowHpLen, 0, new Dictionary<string, int>(StringComparer.Ordinal)));

        list.Add(new SimulationTrajectory("perturb+300ms", nominalLen, nominalLen, +300, new Dictionary<string, int>(StringComparer.Ordinal)));
        list.Add(new SimulationTrajectory("perturb-300ms", nominalLen, nominalLen, -300, new Dictionary<string, int>(StringComparer.Ordinal)));

        if (schedule.PhaseGraph is { } graph)
        {
            foreach (var phase in graph.Phases)
            {
                if (phase.Transitions.Count < 2)
                    continue;

                for (var t = 0; t < phase.Transitions.Count && list.Count < 12; t++)
                {
                    if (t == 0 && !phase.Reentrant)
                        continue;

                    var choices = new Dictionary<string, int>(StringComparer.Ordinal) { [phase.Id] = t };
                    list.Add(new SimulationTrajectory($"branch-{phase.Id}-opt{t}", nominalLen, nominalLen, 0, choices));
                }
            }
        }

        return list;
    }

    private static readonly UTF8Encoding PackUtf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions PackJsonOptions = new()
    {
        WriteIndented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static void StageTimelineFiles(
        string tempConfigDir,
        string acrId,
        string? encounterJson,
        string jobJson,
        string? encounterId,
        IReadOnlyList<TimelineScriptSource> resolvedScriptSources,
        IReadOnlyList<TimelineScriptSource> resolvedEncounterScriptSources,
        string? jobOrigin)
    {
        // Pack v2 临时包 staging：构建 L0 pack.json + L1 index/duties/<dutyKey>.index.json +
        // L2 index/timeline/<dutyKey>/<acrId>.shard.json（含折叠 jobAxis.files[]，无 jobScript），
        // 再交由真实宿主链经 ContentPackResolver 校验并按需加载。
        var packDir = Path.Combine(tempConfigDir, "Packs", "_official");
        Directory.CreateDirectory(Path.Combine(packDir, "global"));
        Directory.CreateDirectory(Path.Combine(packDir, "duties"));
        Directory.CreateDirectory(Path.Combine(packDir, "index"));

        var jobEncounterId = ReadJsonString(jobJson, "encounterId");
        var fallbackId = ReadJsonString(encounterJson, "id") ?? "encounter";
        var encName = string.IsNullOrWhiteSpace(encounterId) ? fallbackId : encounterId!;
        var resolveEncounterId = string.IsNullOrWhiteSpace(jobEncounterId) ? encName : jobEncounterId!;
        var dutyKey = SanitizePackDutyKey(resolveEncounterId);

        var timelineDir = Path.Combine(packDir, "duties", dutyKey, "timeline");
        var jobDirRel = $"duties/{dutyKey}/timeline/jobs/{acrId}";
        var jobDir = Path.Combine(packDir, "duties", dutyKey, "timeline", "jobs", acrId);

        var (territoryId, cfcId, phaseIds) = ReadEncounterMetadata(encounterJson, jobJson);

        string? encRelative = null;
        if (encounterJson is not null)
        {
            encRelative = $"duties/{dutyKey}/timeline/encounter.json";
            WritePackTextFile(packDir, encRelative, encounterJson);
            StageScriptSources(timelineDir, resolvedEncounterScriptSources);
        }

        var jobRelative = $"{jobDirRel}/{dutyKey}.job.json";
        WritePackTextFile(packDir, jobRelative, jobJson);
        if (resolvedScriptSources.Count > 0)
            StageScriptSources(jobDir, resolvedScriptSources);
        else
            CopyReferencedScripts(jobJson, jobOrigin, jobDir);

        var jobAxisEntry = BuildJobAxisEntry(packDir, jobDirRel, jobRelative, jobJson, acrId, dutyKey, resolveEncounterId);
        var l2Relative = $"index/timeline/{dutyKey}/{acrId}.shard.json";
        var l2FullPath = WriteL2JobShard(packDir, l2Relative, dutyKey, acrId, jobAxisEntry);
        var l2Sha256 = Sha256File(l2FullPath);

        var l1Entries = new List<JsonObject>();
        var roles = new SortedSet<string>(StringComparer.Ordinal) { ContentPackRoles.JobAxis };
        if (encRelative is not null)
        {
            l1Entries.Add(BuildEncounterAxisEntry(packDir, encRelative, dutyKey, resolveEncounterId, territoryId, cfcId, phaseIds));
            roles.Add(ContentPackRoles.EncounterAxis);
        }

        // L0/L1 副本描述符与 L2 jobAxis 省略 territoryId（通配匹配），避免 SimulatedCombatWorld 默认 territoryId=1
        // 过滤掉真实副本 territoryId（如 777/1323）的临时包；encounterAxis 仍保留合法 territoryId/cfcId。
        var l1Relative = $"index/duties/{dutyKey}.index.json";
        var l1FullPath = WriteL1DutyIndex(
            packDir,
            l1Relative,
            dutyKey,
            cfcId,
            resolveEncounterId,
            l1Entries,
            acrId,
            l2Relative,
            l2Sha256);
        var l1Sha256 = Sha256File(l1FullPath);

        WriteL0PackIndex(
            packDir,
            dutyKey,
            cfcId,
            resolveEncounterId,
            l1Relative,
            l1Sha256,
            l1Entries.Count,
            roles);
    }

    private static string SanitizePackDutyKey(string raw)
    {
        var sb = new StringBuilder(raw.Length);
        foreach (var ch in raw.Trim())
        {
            if (char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-')
                sb.Append(char.ToLowerInvariant(ch));
            else if (ch is '.' or ' ')
                sb.Append('_');
        }

        return sb.Length > 0 ? sb.ToString() : "encounter";
    }

    private static (uint TerritoryId, uint CfcId, List<string> PhaseIds) ReadEncounterMetadata(string? encounterJson, string jobJson)
    {
        uint territoryId = 1u;
        uint cfcId = 1u;
        var phaseIds = new List<string>();

        if (!string.IsNullOrWhiteSpace(encounterJson))
        {
            try
            {
                using var doc = JsonDocument.Parse(encounterJson);
                var root = doc.RootElement;
                if (TryGetUInt(root, "territoryId", out var territory) && territory > 0)
                    territoryId = territory;
                if (TryGetUInt(root, "contentId", out var content) && content > 0)
                    cfcId = content;
                if (root.TryGetProperty("schedule", out var schedEl)
                    && schedEl.ValueKind == JsonValueKind.Object
                    && schedEl.TryGetProperty("phaseGraph", out var pgEl)
                    && pgEl.ValueKind == JsonValueKind.Object
                    && pgEl.TryGetProperty("phases", out var phasesEl)
                    && phasesEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var p in phasesEl.EnumerateArray())
                    {
                        if (p.ValueKind == JsonValueKind.Object
                            && p.TryGetProperty("id", out var idEl)
                            && idEl.ValueKind == JsonValueKind.String
                            && idEl.GetString() is { Length: > 0 } pid)
                        {
                            phaseIds.Add(pid);
                        }
                    }
                }
            }
            catch (JsonException)
            {
                // L1 已报告 JSON 错误；这里保持最小合法元数据，交由 L5 走原有失败路径。
            }
        }

        if (territoryId == 1u && !string.IsNullOrWhiteSpace(jobJson))
        {
            try
            {
                using var jdoc = JsonDocument.Parse(jobJson);
                if (TryGetUInt(jdoc.RootElement, "territoryId", out var jobTid) && jobTid > 0)
                    territoryId = jobTid;
            }
            catch (JsonException)
            {
            }
        }

        return (territoryId, cfcId, phaseIds);
    }

    private static void StageScriptSources(string targetDirectory, IReadOnlyList<TimelineScriptSource> sources)
    {
        Directory.CreateDirectory(targetDirectory);
        var targetWithSep = targetDirectory.EndsWith(Path.DirectorySeparatorChar)
            ? targetDirectory
            : targetDirectory + Path.DirectorySeparatorChar;
        foreach (var source in sources)
        {
            if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(source.RelativePath, out var normalized, out _))
                continue;

            var dstPath = Path.GetFullPath(Path.Combine(targetDirectory, normalized));
            if (!dstPath.StartsWith(targetWithSep, StringComparison.OrdinalIgnoreCase))
                continue;

            var dstDir = Path.GetDirectoryName(dstPath);
            if (!string.IsNullOrEmpty(dstDir))
                Directory.CreateDirectory(dstDir);
            File.WriteAllText(dstPath, source.SourceText, PackUtf8NoBom);
        }
    }

    private static JsonObject BuildEncounterAxisEntry(
        string packDir,
        string relativePath,
        string dutyKey,
        string encounterId,
        uint territoryId,
        uint cfcId,
        List<string> phaseIds)
    {
        var absolutePath = Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var obj = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["role"] = ContentPackRoles.EncounterAxis,
            ["variant"] = encounterId,
            ["root"] = "bundle",
            ["path"] = relativePath,
            ["sha256"] = Sha256File(absolutePath),
            ["sourceId"] = "_official",
            ["territoryId"] = territoryId,
            ["cfcId"] = cfcId,
            ["encounterId"] = encounterId,
        };
        if (phaseIds.Count > 0)
        {
            var phasesArr = new JsonArray();
            foreach (var pid in phaseIds)
                phasesArr.Add(pid);
            obj["phaseIds"] = phasesArr;
        }

        return obj;
    }

    /// <summary>
    /// 生成 Pack v2 <c>jobAxis</c> 条目，并将关联脚本折叠进 <c>files[]</c>（<c>sha256</c> 为 <c>.job.json</c> 文件自身哈希，无独立 <c>jobScript</c> 条目）；
    /// 每个脚本必须存在可哈希文件（未 stage 的引用文件写占位符，真实缺失由 L1 报告）。
    /// </summary>
    private static JsonObject BuildJobAxisEntry(
        string packDir,
        string jobDirectoryRelative,
        string jobRelativePath,
        string jobJson,
        string acrId,
        string dutyKey,
        string encounterId)
    {
        var scriptRels = new List<string>();
        try
        {
            using var doc = JsonDocument.Parse(jobJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("scripts", out var scriptsEl) && scriptsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (var script in scriptsEl.EnumerateArray())
                {
                    if (script.ValueKind == JsonValueKind.String
                        && script.GetString() is { } raw
                        && TimelineDocumentValidator.TryValidateRelativeScriptPath(raw, out var normalized, out _))
                    {
                        scriptRels.Add(normalized);
                    }
                }
            }
        }
        catch (JsonException)
        {
        }
        if (scriptRels.Count == 0)
            scriptRels.Add("placeholder.cs");

        var encounterHash = ReadJsonString(jobJson, "encounterHash");
        if (encounterHash is null || encounterHash.Length != 16 || !encounterHash.All(Uri.IsHexDigit))
            encounterHash = "0000000000000000";

        var axisId = ReadJsonString(jobJson, "id");
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var foldedFiles = new List<(string BundlePath, string Sha256)>();
        foreach (var rel in scriptRels)
        {
            if (!seen.Add(rel))
                continue;
            var bundleRelative = $"{jobDirectoryRelative}/{rel}";
            var absolutePath = Path.Combine(packDir, bundleRelative.Replace('/', Path.DirectorySeparatorChar));
            if (!File.Exists(absolutePath))
            {
                var dir = Path.GetDirectoryName(absolutePath);
                if (!string.IsNullOrEmpty(dir))
                    Directory.CreateDirectory(dir);
                File.WriteAllText(absolutePath, "// L5 placeholder for a script missing from the validation inputs.\n", PackUtf8NoBom);
            }

            foldedFiles.Add((bundleRelative, Sha256File(absolutePath)));
        }

        foldedFiles.Sort(static (a, b) => string.CompareOrdinal(a.BundlePath, b.BundlePath));
        var filesArray = new JsonArray();
        foreach (var (bundlePath, sha256) in foldedFiles)
        {
            filesArray.Add(new JsonObject
            {
                ["path"] = bundlePath,
                ["sha256"] = sha256,
            });
        }

        var jobAbsolutePath = Path.Combine(packDir, jobRelativePath.Replace('/', Path.DirectorySeparatorChar));
        var entry = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["role"] = ContentPackRoles.JobAxis,
            ["variant"] = acrId,
            ["root"] = "bundle",
            ["path"] = jobRelativePath,
            ["sha256"] = Sha256File(jobAbsolutePath),
            ["sourceId"] = "_official",
            ["encounterId"] = encounterId,
            ["acrId"] = acrId,
        };
        if (!string.IsNullOrWhiteSpace(axisId))
            entry["axisId"] = axisId;
        entry["encounterHash"] = encounterHash;
        entry["files"] = filesArray;
        return entry;
    }

    private static string WriteL2JobShard(string packDir, string l2Relative, string dutyKey, string acrId, JsonObject jobAxisEntry)
    {
        var document = new JsonObject
        {
            ["schema"] = "aeassist4-content-pack-job-shard-v2",
            ["schemaVersion"] = 2,
            ["packId"] = "_official",
            ["sourceId"] = "_official",
            ["dutyKey"] = dutyKey,
            ["acrId"] = acrId,
            ["entries"] = new JsonArray { jobAxisEntry },
        };
        return WritePackJsonFile(packDir, l2Relative, document);
    }

    private static string WriteL1DutyIndex(
        string packDir,
        string l1Relative,
        string dutyKey,
        uint cfcId,
        string encounterId,
        List<JsonObject> l1Entries,
        string acrId,
        string l2Relative,
        string l2Sha256)
    {
        var entriesArr = new JsonArray();
        foreach (var entry in l1Entries)
            entriesArr.Add(entry);

        var jobShardsArr = new JsonArray
        {
            new JsonObject
            {
                ["acrId"] = acrId,
                ["path"] = l2Relative,
                ["sha256"] = l2Sha256,
                ["entryCount"] = 1,
            },
        };

        var document = new JsonObject
        {
            ["schema"] = "aeassist4-content-pack-duty-v2",
            ["schemaVersion"] = 2,
            ["packId"] = "_official",
            ["sourceId"] = "_official",
            ["dutyKey"] = dutyKey,
            ["cfcId"] = cfcId,
            ["encounterId"] = encounterId,
            ["entries"] = entriesArr,
            ["jobShards"] = jobShardsArr,
        };
        return WritePackJsonFile(packDir, l1Relative, document);
    }

    private static void WriteL0PackIndex(
        string packDir,
        string dutyKey,
        uint cfcId,
        string encounterId,
        string l1Relative,
        string l1Sha256,
        int l1EntryCount,
        SortedSet<string> roles)
    {
        var rolesArr = new JsonArray();
        foreach (var role in roles)
            rolesArr.Add(role);

        var dutyIndexDescriptor = new JsonObject
        {
            ["dutyKey"] = dutyKey,
            ["cfcId"] = cfcId,
            ["encounterId"] = encounterId,
            ["path"] = l1Relative,
            ["sha256"] = l1Sha256,
            ["entryCount"] = l1EntryCount,
            ["jobShardCount"] = 1,
            ["roles"] = rolesArr,
        };

        var document = new JsonObject
        {
            ["schema"] = "aeassist4-content-pack-v2",
            ["schemaVersion"] = 2,
            ["packId"] = "_official",
            ["origin"] = "official",
            ["sourceId"] = "_official",
            ["version"] = "1.0.0",
            ["priority"] = 0,
            ["static"] = new JsonArray(),
            ["dutyIndexes"] = new JsonArray { dutyIndexDescriptor },
            ["dutyBuckets"] = new JsonArray(),
        };
        WritePackJsonFile(packDir, "pack.json", document);
    }

    private static string WritePackJsonFile(string packDir, string relativePath, JsonObject document)
    {
        var json = document.ToJsonString(PackJsonOptions).Replace("\r\n", "\n", StringComparison.Ordinal) + "\n";
        var fullPath = Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(fullPath, json, PackUtf8NoBom);
        return fullPath;
    }

    private static string Sha256File(string fullPath)
    {
        using var stream = File.OpenRead(fullPath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    private static void WritePackTextFile(string packDir, string relativePath, string content)
    {
        var fullPath = Path.Combine(packDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
            Directory.CreateDirectory(directory);
        File.WriteAllText(fullPath, content, PackUtf8NoBom);
    }

    private static string? ReadJsonString(string? json, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(json))
            return null;
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty(propertyName, out var value)
                && value.ValueKind == JsonValueKind.String
                ? value.GetString()
                : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetUInt(JsonElement root, string propertyName, out uint value)
    {
        value = 0u;
        return root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty(propertyName, out var element)
            && element.ValueKind == JsonValueKind.Number
            && element.TryGetUInt32(out value);
    }

    private static void CopyReferencedScripts(string jobJson, string? jobOrigin, string targetJobDir)
    {
        if (string.IsNullOrWhiteSpace(jobOrigin) || !File.Exists(jobOrigin))
            return;

        var srcJobDir = Path.GetDirectoryName(Path.GetFullPath(jobOrigin));
        if (string.IsNullOrEmpty(srcJobDir))
            return;

        try
        {
            using var doc = JsonDocument.Parse(jobJson);
            if (!doc.RootElement.TryGetProperty("scripts", out var scriptsEl) || scriptsEl.ValueKind != JsonValueKind.Array)
                return;

            var srcDirWithSep = srcJobDir.EndsWith(Path.DirectorySeparatorChar) ? srcJobDir : srcJobDir + Path.DirectorySeparatorChar;
            var targetDirWithSep = targetJobDir.EndsWith(Path.DirectorySeparatorChar) ? targetJobDir : targetJobDir + Path.DirectorySeparatorChar;

            foreach (var entry in scriptsEl.EnumerateArray())
            {
                if (entry.ValueKind != JsonValueKind.String || entry.GetString() is not { } rawPath)
                    continue;
                if (!TimelineDocumentValidator.TryValidateRelativeScriptPath(rawPath, out var normalized, out _))
                    continue;

                var srcPath = Path.GetFullPath(Path.Combine(srcJobDir, normalized));
                var dstPath = Path.GetFullPath(Path.Combine(targetJobDir, normalized));
                if (!srcPath.StartsWith(srcDirWithSep, StringComparison.OrdinalIgnoreCase)
                    || !dstPath.StartsWith(targetDirWithSep, StringComparison.OrdinalIgnoreCase)
                    || !File.Exists(srcPath))
                {
                    continue;
                }

                var dstDir = Path.GetDirectoryName(dstPath);
                if (!string.IsNullOrEmpty(dstDir))
                    Directory.CreateDirectory(dstDir);
                File.Copy(srcPath, dstPath, overwrite: true);
            }
        }
        catch (JsonException)
        {
        }
    }

    private static SimEntity CreateBossSimEntity(
        PhaseTrajectoryDriver driver,
        long elapsed,
        uint bossHp,
        uint castId,
        string? phaseId,
        long phaseElapsed,
        ulong currentTargetObjectId = PlayerObjectId)
    {
        var targetable = driver.IsBossTargetable(elapsed, phaseId, phaseElapsed);
        return new SimEntity(new EntitySnapshot(
            BossObjectId,
            driver.PrimaryBossDataId,
            CombatEntityCategory.Hostile,
            new Vector3(0, 0, 2.5f),
            1f,
            0f,
            IsMoving: false,
            IsCasting: castId != 0,
            CastActionId: castId == 0 ? null : castId,
            CastRemainingMs: castId == 0 ? null : 1500L,
            IsTargetable: targetable,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: bossHp,
            MaxHp: BossMaxHp,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: currentTargetObjectId,
            IsDummy: true)
        {
            IsBoss = true,
        }, "Encounter Boss");
    }

    private static PartyMemberSnapshot[] BuildParty(JobId playerJob, JobRole playerRole, PartyPosition playerPosition)
    {
        var members = new List<PartyMemberSnapshot>(8)
        {
            new(1, PlayerObjectId, playerJob, 100, 100_000, 100_000, 10_000, 10_000, false)
            {
                Role = playerRole,
                PositionYalms = Vector3.Zero,
                IsTargetable = true,
                ResolvedPartyPosition = playerPosition,
            },
        };

        (PartyPosition Pos, JobId Job, JobRole Role, uint Hp, Vector3 PosYalms)[] defaults =
        [
            (PartyPosition.MT, playerJob == JobId.Warrior ? JobId.Paladin : JobId.Warrior, JobRole.Tank, 85_000, new Vector3(2f, 0, 0)),
            (PartyPosition.ST, playerJob == JobId.Paladin ? JobId.Warrior : JobId.Paladin, JobRole.Tank, 92_000, new Vector3(2.5f, 0, 1f)),
            (PartyPosition.H1, JobId.WhiteMage, JobRole.Healer, 95_000, new Vector3(-2f, 0, 0)),
            (PartyPosition.H2, JobId.Scholar, JobRole.Healer, 96_000, new Vector3(-2f, 0, 1f)),
            (PartyPosition.D1, JobId.Samurai, JobRole.MeleeDps, 97_000, new Vector3(1f, 0, -1f)),
            (PartyPosition.D2, JobId.Dragoon, JobRole.MeleeDps, 98_000, new Vector3(-1f, 0, -1f)),
            (PartyPosition.D3, JobId.Bard, JobRole.RangedDps, 99_000, new Vector3(3f, 0, -2f)),
            (PartyPosition.D4, JobId.BlackMage, JobRole.MagicDps, 99_000, new Vector3(-3f, 0, -2f)),
        ];

        byte nextSlot = 2;
        ulong nextObjectId = 2;
        foreach (var entry in defaults)
        {
            if (entry.Pos == playerPosition)
                continue;
            if (members.Count >= 8)
                break;

            members.Add(new PartyMemberSnapshot(nextSlot, nextObjectId, entry.Job, 100, entry.Hp, 100_000, 10_000, 10_000, false)
            {
                Role = entry.Role,
                PositionYalms = entry.PosYalms,
                IsTargetable = true,
                ResolvedPartyPosition = entry.Pos,
            });
            nextSlot++;
            nextObjectId++;
        }

        return [.. members];
    }

    private static SimEntity[] BuildWorldEntities(
        SimulatedPlayer player,
        SimEntity boss,
        PartyMemberSnapshot[] party,
        PhaseTrajectoryDriver driver,
        long elapsed,
        string? phaseId,
        long phaseElapsed)
    {
        var list = new List<SimEntity>(8)
        {
            new(new EntitySnapshot(
                player.ObjectId,
                (uint)player.Job,
                CombatEntityCategory.PartyMember,
                Vector3.Zero,
                0.5f,
                0f,
                false,
                false,
                null,
                null,
                true,
                false,
                false,
                true,
                100_000,
                100_000,
                10_000,
                10_000,
                BossObjectId), player.Name),
            boss,
        };

        foreach (var m in party)
        {
            if (m.ObjectId == player.ObjectId)
                continue;
            list.Add(new SimEntity(new EntitySnapshot(
                m.ObjectId,
                (uint)(m.JobId ?? JobId.Paladin),
                CombatEntityCategory.PartyMember,
                m.PositionYalms ?? Vector3.Zero,
                0.5f,
                0f,
                false,
                false,
                null,
                null,
                true,
                false,
                false,
                true,
                m.CurrentHp,
                m.MaxHp,
                m.CurrentMp,
                m.MaxMp,
                BossObjectId), $"Ally-{m.Slot}"));
        }

        foreach (var extra in driver.BuildExtraEntities(elapsed, phaseId, phaseElapsed))
            list.Add(new SimEntity(extra, "PhaseActor"));

        return list.ToArray();
    }

    private static JobRole InferJobRole(JobId job) => job switch
    {
        JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker => JobRole.Tank,
        JobId.WhiteMage or JobId.Scholar or JobId.Astrologian or JobId.Sage => JobRole.Healer,
        JobId.Bard or JobId.Machinist or JobId.Dancer => JobRole.RangedDps,
        JobId.BlackMage or JobId.Summoner or JobId.RedMage or JobId.Pictomancer => JobRole.MagicDps,
        _ => JobRole.MeleeDps,
    };

    private static void RemoveService(IServiceCollection services, Type serviceType)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == serviceType)
                services.RemoveAt(i);
        }
    }

    private sealed record SimulationTrajectory(
        string Name,
        long SimDurationMs,
        long HpDurationMs,
        long PerturbMs,
        Dictionary<string, int> BranchChoiceByPhase);

    private sealed record ExpectedBurstWindow(string? PhaseId, long StartMs, long EndMs, bool Allowed);

    private sealed record ExpectedMitigation(string EventId, string? PhaseId, long TriggerOffsetMs, long DeadlineMs, string Command, PartyPositionMask AllowedPositions = PartyPositionMask.All, bool IsCountdown = false);

    private sealed class PhaseVisitRecord(string phaseId, long enterWorldMs, long maxElapsedMs, long entryOffsetMs = 0)
    {
        public string PhaseId { get; } = phaseId;
        public long EnterWorldMs { get; } = enterWorldMs;
        public long EntryOffsetMs { get; } = entryOffsetMs;
        public long MaxElapsedMs { get; set; } = maxElapsedMs;
    }

    private sealed record RecordedDispatch(long WorldMs, BindingKind Kind, string Name, BindingDispatchOutcome Outcome);

    private sealed record TrajectoryRunResult(
        bool TimelineActivated,
        string? ErrorDetail,
        double TotalPotency,
        List<PhaseVisitRecord> PhaseVisits,
        List<RecordedDispatch> Dispatches,
        List<(long ElapsedMs, bool BurstDisabled)> BurstSamples,
        int Confirmations = 0,
        int ScopeTimeouts = 0,
        int ScopeHoldFrames = 0,
        int UnconfirmedCommands = 0,
        int UndecidableConfirmations = 0,
        int PhaseBoundScopeExits = 0,
        int PositionalGuidanceFrames = 0,
        int MaxPositionalLockWindows = 0,
        int MaxTrueNorthReservations = 0,
        int TrueNorthCasts = 0);

    private sealed class PhaseTrajectoryDriver
    {
        private readonly TimelineSchedule _schedule;
        private readonly SimulationTrajectory _traj;
        private readonly Dictionary<string, TimelinePhase> _phasesById = new(StringComparer.Ordinal);
        private readonly Dictionary<string, int> _visitCounts = new(StringComparer.Ordinal);
        private readonly HashSet<(string PhaseId, int Visit, int Slot)> _emittedEventSlots = [];
        private string? _lastSeenPhaseId;

        public uint PrimaryBossDataId { get; }

        public PhaseTrajectoryDriver(TimelineSchedule schedule, SimulationTrajectory traj)
        {
            _schedule = schedule;
            _traj = traj;
            PrimaryBossDataId = schedule.Targets.FirstOrDefault(static t => t.Role == TimelineTargetRole.Focus)?.DataId ?? 19287u;
            if (schedule.PhaseGraph is { } graph)
            {
                foreach (var p in graph.Phases)
                    _phasesById[p.Id] = p;
            }
        }

        private int EnsureVisitTracked(string phaseId)
        {
            if (!string.Equals(phaseId, _lastSeenPhaseId, StringComparison.Ordinal))
            {
                _lastSeenPhaseId = phaseId;
                _visitCounts[phaseId] = _visitCounts.GetValueOrDefault(phaseId) + 1;
            }
            return _visitCounts.GetValueOrDefault(phaseId, 1);
        }

        public uint ComputeBossHp(long elapsed)
        {
            if (_traj.HpDurationMs <= 0)
                return BossMaxHp;
            var progress = Math.Clamp((double)elapsed / _traj.HpDurationMs, 0.0, 0.99);
            var hp = (uint)Math.Max(1.0, BossMaxHp * (1.0 - progress));
            return hp;
        }

        public bool IsBossTargetable(long elapsed, string? phaseId, long phaseElapsed)
        {
            foreach (var seg in _schedule.Segments)
            {
                if (elapsed >= seg.StartMs && elapsed < seg.EndMs && (seg.Window & TimelineWindowFlags.Untargetable) != 0)
                    return false;
            }

            if (phaseId is not null && _phasesById.TryGetValue(phaseId, out var phase))
            {
                foreach (var win in phase.Windows)
                {
                    if (win.TargetId is null && (win.Window & TimelineWindowFlags.Untargetable) != 0
                        && phaseElapsed >= win.OffsetMs && phaseElapsed < win.OffsetMs + win.DurationMs)
                    {
                        return false;
                    }
                }

                // 存在阶段图且已声明多目标时，停手窗已由 phase.Windows 在阶段本地时间精确建模，避免跨轨迹绝对时间漂移误判不可选中。
                if (_schedule.Targets.Count > 1)
                    return true;
            }

            var targetsWithIntervals = _schedule.Targets.Where(static t => t.Targetable.Count > 0).ToArray();
            if (targetsWithIntervals.Length > 0)
            {
                foreach (var target in targetsWithIntervals)
                {
                    foreach (var interval in target.Targetable)
                    {
                        if (elapsed >= interval.StartMs && elapsed < interval.EndMs)
                            return true;
                    }
                }
                return false;
            }

            return true;
        }

        public uint GetActiveCast(long elapsed, string? phaseId, long phaseElapsed)
        {
            if (phaseId is null || !_phasesById.TryGetValue(phaseId, out var phase) || phase.Transitions.Count == 0)
                return 0;

            _ = EnsureVisitTracked(phaseId);

            var chosenIdx = ResolveChosenTransitionIndex(phase);
            if (chosenIdx < 0 || chosenIdx >= phase.Transitions.Count)
                return 0;

            var tr = phase.Transitions[chosenIdx];
            var trigger = UnwrapSynthesizableTrigger(tr.Trigger);
            if (trigger.Kind == TimelinePhaseTriggerKind.AbilityCast && trigger.CastStage == TimelineCastStage.Start)
            {
                var triggerAt = EstimateTriggerOffset(phase) + _traj.PerturbMs + tr.EntryOffsetMs;
                triggerAt = Math.Max(500L, triggerAt);
                var since = phaseElapsed - triggerAt;
                if (since >= 0 && since / 1000 < trigger.Occurrence && since % 1000 < 400)
                    return trigger.ActionId;
            }

            return 0;
        }

        public CombatEvent[] BuildFrameEvents(
            long elapsed,
            string? phaseId,
            long phaseElapsed,
            ulong bossObjectId,
            ref ulong seq,
            out StatusSnapshot[] statuses,
            out string? voiceLineText)
        {
            statuses = [];
            voiceLineText = null;
            if (phaseId is null || !_phasesById.TryGetValue(phaseId, out var phase) || phase.Transitions.Count == 0)
                return [];

            var visit = EnsureVisitTracked(phaseId);

            var chosenIdx = ResolveChosenTransitionIndex(phase);
            if (chosenIdx < 0 || chosenIdx >= phase.Transitions.Count)
                return [];

            var tr = phase.Transitions[chosenIdx];
            var trigger = UnwrapSynthesizableTrigger(tr.Trigger);
            var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs + tr.EntryOffsetMs);
            var since = phaseElapsed - triggerAt;
            if (since < 0)
                return [];

            var occCount = Math.Max(1, trigger.Occurrence);
            var slot = (int)(since / 1000L);
            if (slot >= occCount || !_emittedEventSlots.Add((phaseId, visit, slot)))
                return [];

            var now = 1000 + elapsed;
            switch (trigger.Kind)
            {
                case TimelinePhaseTriggerKind.AbilityCast when trigger.CastStage == TimelineCastStage.Finish:
                    return [new CombatEvent(CombatEventKind.CastFinished, bossObjectId, trigger.ActionId, now, 0, ++seq)];
                case TimelinePhaseTriggerKind.ActionEffect:
                    return [new CombatEvent(CombatEventKind.ActionEffect, bossObjectId, trigger.ActionId, now, 0, ++seq)];
                case TimelinePhaseTriggerKind.VoiceLine when trigger.YellId is { } yellId:
                    voiceLineText = trigger.Text;
                    return [new CombatEvent(CombatEventKind.NpcYell, bossObjectId, yellId, now, 0, ++seq)];
                case TimelinePhaseTriggerKind.VoiceLine when !string.IsNullOrWhiteSpace(trigger.Text):
                    voiceLineText = trigger.Text;
                    return [];
                case TimelinePhaseTriggerKind.StatusChanged:
                    if (trigger.StatusGained)
                    {
                        var stacks = (byte)Math.Clamp(trigger.MinStacks ?? 1u, 1u, 255u);
                        statuses = [new StatusSnapshot(bossObjectId, trigger.StatusId, bossObjectId, null, stacks)];
                        return [new CombatEvent(CombatEventKind.StatusApplied, bossObjectId, trigger.StatusId, now, 0, ++seq, bossObjectId, AuxiliaryValue: stacks)];
                    }
                    return [new CombatEvent(CombatEventKind.StatusRemoved, bossObjectId, trigger.StatusId, now, 0, ++seq, bossObjectId)];
                case TimelinePhaseTriggerKind.Headmarker:
                    return [new CombatEvent(CombatEventKind.Headmarker, bossObjectId, trigger.IconId, now, 0, ++seq, bossObjectId)];
                case TimelinePhaseTriggerKind.Tether:
                    return [new CombatEvent(trigger.Active ? CombatEventKind.Tether : CombatEventKind.TetherBroken, bossObjectId, trigger.TetherId, now, 0, ++seq, bossObjectId)];
                case TimelinePhaseTriggerKind.MapEffect:
                    return [new CombatEvent(CombatEventKind.MapEffect, bossObjectId, trigger.MapState, now, 0, ++seq, AuxiliaryValue: trigger.MapIndex)];
                case TimelinePhaseTriggerKind.DirectorUpdate:
                    return [new CombatEvent(CombatEventKind.DirectorUpdate, bossObjectId, trigger.DirectorUpdateId, now, 0, ++seq, AuxiliaryValue: trigger.DirectorParam1 ?? 0)];
                case TimelinePhaseTriggerKind.ActionTimeline:
                    return [new CombatEvent(CombatEventKind.PlayActionTimeline, bossObjectId, trigger.ActionTimelineId, now, 0, ++seq)];
                default:
                    return [];
            }
        }

        private static TimelinePhaseTrigger UnwrapSynthesizableTrigger(TimelinePhaseTrigger trigger)
        {
            if (trigger.Kind == TimelinePhaseTriggerKind.Any && trigger.Children.Count > 0)
            {
                foreach (var child in trigger.Children)
                {
                    if (child.Kind is TimelinePhaseTriggerKind.AbilityCast or TimelinePhaseTriggerKind.ActionEffect or TimelinePhaseTriggerKind.WeatherChanged)
                        return child;
                }
                return UnwrapSynthesizableTrigger(trigger.Children[0]);
            }

            if (trigger.Kind == TimelinePhaseTriggerKind.All && trigger.Children.Count > 0)
            {
                foreach (var child in trigger.Children)
                {
                    if (child.Kind is TimelinePhaseTriggerKind.AbilityCast or TimelinePhaseTriggerKind.ActionEffect or TimelinePhaseTriggerKind.WeatherChanged)
                        return child;
                }
            }

            return trigger;
        }

        public byte GetWeatherId(string? phaseId, long phaseElapsed)
        {
            if (phaseId is null || !_phasesById.TryGetValue(phaseId, out var phase) || phase.Transitions.Count == 0)
                return 1;

            _ = EnsureVisitTracked(phaseId);

            var chosenIdx = ResolveChosenTransitionIndex(phase);
            if (chosenIdx < 0 || chosenIdx >= phase.Transitions.Count)
                return 1;

            var tr = phase.Transitions[chosenIdx];
            var weatherTrigger = FindWeatherTrigger(tr.Trigger);
            if (weatherTrigger?.WeatherId is not { } targetWeather || targetWeather == 0)
                return 1;

            var neutral = targetWeather == 1 ? (byte)2 : (byte)1;
            var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs + tr.EntryOffsetMs);
            var since = phaseElapsed - triggerAt;
            if (since < 0)
                return neutral;

            var occCount = Math.Max(1, weatherTrigger.Occurrence);
            var slot = (int)(since / 1000L);
            if (slot < occCount)
                return since % 1000L < 500L ? targetWeather : neutral;

            return targetWeather;
        }

        private static TimelinePhaseTrigger? FindWeatherTrigger(TimelinePhaseTrigger trigger)
        {
            if (trigger.Kind == TimelinePhaseTriggerKind.WeatherChanged)
                return trigger;

            if (trigger.Kind is TimelinePhaseTriggerKind.Any or TimelinePhaseTriggerKind.All)
            {
                foreach (var child in trigger.Children)
                {
                    var found = FindWeatherTrigger(child);
                    if (found is not null)
                        return found;
                }
            }

            return null;
        }

        public EntitySnapshot[] BuildEntities(long elapsed, EntitySnapshot boss, string? phaseId, long phaseElapsed)
        {
            var extra = BuildExtraEntities(elapsed, phaseId, phaseElapsed);
            var arr = new EntitySnapshot[extra.Length + 1];
            arr[0] = boss;
            Array.Copy(extra, 0, arr, 1, extra.Length);
            return arr;
        }

        public EntitySnapshot[] BuildExtraEntities(long elapsed, string? phaseId, long phaseElapsed)
        {
            if (phaseId is null || !_phasesById.TryGetValue(phaseId, out var phase))
                return [];

            var chosenIdx = ResolveChosenTransitionIndex(phase);
            if (chosenIdx < 0 || chosenIdx >= phase.Transitions.Count)
                return [];

            var tr = phase.Transitions[chosenIdx];
            var retirement = tr.Trigger;
            long earliest = 0;
            if (retirement.Kind == TimelinePhaseTriggerKind.All && retirement.Children.Count == 2
                && retirement.Children.FirstOrDefault(c => c.Kind == TimelinePhaseTriggerKind.Time) is { } guard
                && retirement.Children.FirstOrDefault(c => c.Kind == TimelinePhaseTriggerKind.All) is { } inner)
            {
                earliest = guard.AtMs;
                retirement = inner;
            }
            if (retirement.Kind == TimelinePhaseTriggerKind.All && retirement.Children.Count == 2
                && retirement.Children.FirstOrDefault(c => c.Kind == TimelinePhaseTriggerKind.HpBelow) is { } hp
                && retirement.Children.Any(c => c.Kind == TimelinePhaseTriggerKind.TargetableChanged && !c.Targetable))
            {
                var retired = phaseElapsed >= Math.Max(earliest, EstimateTriggerOffset(phase) + _traj.PerturbMs);
                return [default(EntitySnapshot) with
                {
                    ObjectId = 0x5000_0002UL, DataId = hp.EntityDataId ?? PrimaryBossDataId, BattleNpcNameId = hp.BnpcNameId,
                    Category = CombatEntityCategory.Friendly, IsBoss = true, IsHostile = false, IsDead = false, InCombat = true,
                    IsTargetable = !retired, CurrentHp = retired ? 1u : BossMaxHp, MaxHp = BossMaxHp,
                    PositionYalms = new Vector3(0, 0, 2.5f), HitboxRadiusYalms = 1f, FacingRadians = 0f,
                }];
            }
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.TargetableChanged && tr.Trigger.Targetable)
            {
                var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs + tr.EntryOffsetMs);
                var nowTargetable = phaseElapsed >= triggerAt;
                return [default(EntitySnapshot) with
                {
                    ObjectId = 0x5000_0003UL, DataId = tr.Trigger.EntityDataId ?? PrimaryBossDataId, BattleNpcNameId = tr.Trigger.BnpcNameId,
                    Category = CombatEntityCategory.Friendly, IsBoss = true, IsHostile = false, IsDead = false, InCombat = true,
                    IsTargetable = nowTargetable, CurrentHp = BossMaxHp, MaxHp = BossMaxHp,
                    PositionYalms = new Vector3(0, 0, 2.5f), HitboxRadiusYalms = 1f, FacingRadians = 0f,
                }];
            }
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.ActorDespawn)
            {
                var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs);
                if (phaseElapsed < triggerAt)
                {
                    return
                    [
                        new EntitySnapshot(
                            0x5000_0001UL,
                            tr.Trigger.EntityDataId ?? 99999u,
                            CombatEntityCategory.Friendly,
                            new Vector3(0, 0, 5f),
                            1f,
                            0f,
                            false,
                            false,
                            null,
                            null,
                            true,
                            false,
                            false,
                            true,
                            100_000,
                            100_000,
                            null,
                            null,
                            null)
                        {
                            BattleNpcNameId = tr.Trigger.NameId,
                        }
                    ];
                }
            }
            if (tr.Trigger.Kind == TimelinePhaseTriggerKind.ActorSpawn)
            {
                var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs);
                if (phaseElapsed >= triggerAt)
                {
                    return
                    [
                        new EntitySnapshot(
                            0x5000_0001UL,
                            tr.Trigger.EntityDataId ?? 99999u,
                            CombatEntityCategory.Friendly,
                            new Vector3(0, 0, 5f),
                            1f,
                            0f,
                            false,
                            false,
                            null,
                            null,
                            true,
                            false,
                            false,
                            true,
                            100_000,
                            100_000,
                            null,
                            null,
                            null)
                        {
                            BattleNpcNameId = tr.Trigger.NameId,
                        }
                    ];
                }
            }

            return [];
        }

        public IReadOnlyDictionary<string, TimelineValue>? BuildSynthVariables(string? phaseId, long phaseElapsed)
        {
            if (phaseId is null || !_phasesById.TryGetValue(phaseId, out var phase) || phase.Transitions.Count == 0)
                return null;

            _ = EnsureVisitTracked(phaseId);

            var chosenIdx = ResolveChosenTransitionIndex(phase);
            if (chosenIdx < 0 || chosenIdx >= phase.Transitions.Count)
                return null;

            var tr = phase.Transitions[chosenIdx];
            Dictionary<string, TimelineValue>? vars = null;
            CollectSynthVariables(tr.Trigger, ref vars);
            if (vars is null || vars.Count == 0)
                return null;

            var triggerAt = Math.Max(500L, EstimateTriggerOffset(phase) + _traj.PerturbMs + tr.EntryOffsetMs);
            return phaseElapsed >= triggerAt ? vars : null;
        }

        private static void CollectSynthVariables(
            TimelinePhaseTrigger trigger,
            ref Dictionary<string, TimelineValue>? vars)
        {
            switch (trigger.Kind)
            {
                case TimelinePhaseTriggerKind.Variable:
                    if (!string.IsNullOrWhiteSpace(trigger.VariableName)
                        && !trigger.VariableName.StartsWith("done_", StringComparison.Ordinal))
                    {
                        vars ??= new Dictionary<string, TimelineValue>(StringComparer.Ordinal);
                        vars[trigger.VariableName] = TimelineValue.FromUtf8String(trigger.VariableValue ?? string.Empty);
                    }
                    break;

                case TimelinePhaseTriggerKind.All:
                    foreach (var child in trigger.Children)
                        CollectSynthVariables(child, ref vars);
                    break;

                case TimelinePhaseTriggerKind.Any:
                    foreach (var child in trigger.Children)
                    {
                        var beforeCount = vars?.Count ?? 0;
                        CollectSynthVariables(child, ref vars);
                        if ((vars?.Count ?? 0) > beforeCount)
                            break;
                    }
                    break;
            }
        }

        private int ResolveChosenTransitionIndex(TimelinePhase phase)
        {
            if (phase.Transitions.Count == 0)
                return -1;

            if (_traj.BranchChoiceByPhase.TryGetValue(phase.Id, out var explicitIdx))
            {
                var visit = _visitCounts.GetValueOrDefault(phase.Id, 1);
                if (phase.Reentrant && phase.Transitions.Count >= 2)
                {
                    var nonVarCount = phase.Transitions.Count(static t => t.Trigger.Kind != TimelinePhaseTriggerKind.Variable);
                    if (nonVarCount > 0)
                        return (explicitIdx + visit - 1) % nonVarCount;
                }
                return Math.Clamp(explicitIdx, 0, phase.Transitions.Count - 1);
            }

            return 0;
        }

        private static long EstimateTriggerOffset(TimelinePhase phase)
        {
            if (phase.ExpectedDurationMs is { } expectedMs)
                return Math.Max(1_000L, expectedMs);
            var maxEv = phase.Events.Count > 0 ? phase.Events.Max(static e => e.OffsetMs + 2_000L) : 5_000L;
            return Math.Max(5_000L, maxEv);
        }
    }

    private sealed class RecordingBindingDispatcher(
        IBindingDispatcher inner,
        List<RecordedDispatch> dispatches,
        SimulatedCombatWorld world,
        Func<long> combatStartOffset) : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => Dispatch(binding, sessionKey, invokerKey, null);

        // 接口的默认实现会退回无参重载，记录派发结果时也必须把脚本参数传给实际命令。
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey,
            IReadOnlyDictionary<string, TimelineValue>? arguments)
        {
            var result = inner.Dispatch(binding, sessionKey, invokerKey, arguments);
            dispatches.Add(new RecordedDispatch(world.MonotonicTimeMs - combatStartOffset(), binding.Kind, binding.Name, result.Outcome));
            return result;
        }

        public BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind sourceKind, string sourceKey, PackageSessionKey? sessionKey = null) =>
            inner.Dispatch(template, sourceKind, sourceKey, sessionKey);
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> EmptyKeys = [];

        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: EmptyKeys, Control: false, Shift: false, Alt: false);
    }
}
