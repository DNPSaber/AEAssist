using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Interface;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// <c>eval-bard</c> 自动化诗人策略评估与 FFLogs Top-20 对比命令：
/// 在 <see cref="SimulatedCombatWorld"/> 上跨多随机种子运行反应式与时间轴场景族，
/// 统计输出、团辅贡献、能力技对齐、资源浪费与与国服 FFLogs 前排序列的对比差值。
/// </summary>
public static class EvalBardCommand
{
    private const ulong PlayerObjectId = 1;
    private const ulong DummyObjectId = 10;
    private const long StepMs = 100;
    private const uint BardPotionItemId = 49235;
    private const double RegressionTolerancePct = 0.25;

    private const uint ActionRagingStrikes = 101;
    private const uint ActionBarrage = 107;
    private const uint ActionBloodletter = 110;
    private const uint ActionMagesBallad = 114;
    private const uint ActionArmysPaeon = 116;
    private const uint ActionRainOfDeath = 117;
    private const uint ActionBattleVoice = 118;
    private const uint ActionEmpyrealArrow = 3558;
    private const uint ActionWanderersMinuet = 3559;
    private const uint ActionIronJaws = 3560;
    private const uint ActionSidewinder = 3562;
    private const uint ActionPitchPerfect = 7404;
    private const uint ActionCausticBite = 7406;
    private const uint ActionStormbite = 7407;
    private const uint ActionRefulgentArrow = 7409;
    private const uint ActionShadowbite = 16494;
    private const uint ActionBurstShot = 16495;
    private const uint ActionApexArrow = 16496;
    private const uint ActionLadonsbite = 25783;
    private const uint ActionBlastArrow = 25784;
    private const uint ActionRadiantFinale = 25785;
    private const uint ActionHeartbreakShot = 36975;
    private const uint ActionResonantArrow = 36976;
    private const uint ActionRadiantEncore = 36977;

    private const uint StatusRagingStrikes = 125;
    private const uint StatusBarrage = 128;
    private const uint StatusBattleVoice = 141;
    private const uint StatusCausticBite = 1200;
    private const uint StatusStormbite = 1201;
    private const uint StatusBlastArrowReady = 2692;
    private const uint StatusRadiantFinale = 2964;
    private const uint StatusResonantArrowReady = 3862;
    private const uint StatusRadiantEncoreReady = 3863;

    private static readonly SimulatedCombatStats RealisticLevel100Stats = new(3100, 2100, 2000);

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    private sealed record ScenarioSpec(
        string Id,
        string Mode,
        string ScheduleName,
        long DurationMs,
        int TargetCount);

    private static readonly ScenarioSpec[] DefaultScenarios =
    [
        new("free-390", "reactive", "free", 390_000, 1),
        new("free-515", "reactive", "free", 515_000, 1),
        new("lindwurm", "reactive", "lindwurm", 390_000, 1),
        new("lindwurm", "timeline", "lindwurm", 390_000, 1),
        new("m1s", "reactive", "m1s", 515_900, 1),
        new("m1s", "timeline", "m1s", 515_900, 1),
        new("m2s", "timeline", "m2s", 573_300, 2),
        new("m3s", "timeline", "m3s", 628_300, 1),
        new("m4s1", "timeline", "m4s1", 399_900, 1),
        new("m4s2", "timeline", "m4s2", 510_800, 1),
        new("death-burst", "reactive", "death-burst", 150_000, 1),
        new("death-song", "reactive", "death-song", 150_000, 1),
        new("death-empty", "reactive", "death-empty", 150_000, 1),
        new("aoe-2target", "reactive", "free", 120_000, 2),
        new("aoe-3target", "reactive", "free", 120_000, 3),
    ];

    /// <summary>执行 <c>eval-bard</c> 评估与对比流程并返回退出码与报告。</summary>
    public static (int ExitCode, BardEvalReport? Report) Run(
        string? explicitAcrDir,
        string? schedulesDir,
        string? fflogsDir,
        IReadOnlyList<ulong> seeds,
        IReadOnlySet<string>? scenarioFilter,
        string tag,
        string? jsonPath,
        string? markdownPath,
        string? comparePath,
        bool failBelowBaseline)
    {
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

        var bardFolder = ResolveBardFolder(resolvedAcrDir);
        if (bardFolder is null)
        {
            Console.Error.WriteLine($"error: BardAI folder not found under '{resolvedAcrDir}'.");
            return (2, null);
        }

        var resolvedSchedulesDir = ResolveSchedulesDir(schedulesDir);
        if (resolvedSchedulesDir is null || !Directory.Exists(resolvedSchedulesDir))
        {
            Console.Error.WriteLine($"error: Schedules directory not found ({schedulesDir ?? "test/AEAssist4.Simulation/Schedules"}).");
            return (2, null);
        }

        FightSchedules.LoadDirectory(resolvedSchedulesDir);

        var selectedScenarios = scenarioFilter is { Count: > 0 }
            ? DefaultScenarios.Where(s => scenarioFilter.Contains(s.Id) || scenarioFilter.Contains($"{s.Id}:{s.Mode}")).ToArray()
            : DefaultScenarios;
        if (selectedScenarios.Length == 0)
        {
            Console.Error.WriteLine("error: no scenarios matched --scenarios filter.");
            return (2, null);
        }

        BardEvalReport? baselineReport = null;
        if (!string.IsNullOrWhiteSpace(comparePath))
        {
            if (!File.Exists(comparePath))
            {
                Console.Error.WriteLine($"error: --compare baseline file not found: '{comparePath}'.");
                return (2, null);
            }

            baselineReport = JsonSerializer.Deserialize<BardEvalReport>(File.ReadAllText(comparePath), JsonOptions);
        }

        var resolvedFflogsDir = ResolveFflogsDir(fflogsDir);
        var fflogsRefs = FflogsBardReferenceLoader.LoadAll(resolvedFflogsDir);

        var scenarioMetrics = new List<BardScenarioMetrics>(selectedScenarios.Length);

        foreach (var scenario in selectedScenarios)
        {
            var seedRuns = new List<SingleRunResult>(seeds.Count);
            foreach (var seed in seeds)
            {
                var run = RunSingleScenario(bardFolder, scenario, seed);
                seedRuns.Add(run);
            }

            scenarioMetrics.Add(AggregateSeeds(scenario, seeds, seedRuns));
        }

        var aggregate = ComputeAggregate(scenarioMetrics);
        var comparisons = BuildComparisons(scenarioMetrics, fflogsRefs);
        var baselineDiff = baselineReport is not null ? ComputeBaselineDiff(comparePath!, aggregate, scenarioMetrics, baselineReport) : null;

        var report = new BardEvalReport(
            Tag: tag,
            AcrDirectory: resolvedAcrDir,
            Seeds: seeds,
            Aggregate: aggregate,
            Scenarios: scenarioMetrics,
            FflogsReferences: fflogsRefs,
            Comparisons: comparisons,
            BaselineDiff: baselineDiff);

        if (!string.IsNullOrWhiteSpace(jsonPath))
            WriteTextFile(jsonPath, JsonSerializer.Serialize(report, JsonOptions));

        if (!string.IsNullOrWhiteSpace(markdownPath))
            WriteTextFile(markdownPath, BuildMarkdownReport(report));

        PrintConsoleSummary(report);

        var failed = aggregate.TotalFailedActions > 0;
        if (failBelowBaseline && baselineDiff is not null)
        {
            var rpsDrop = baselineDiff.DeltaRatedPotencyPerSecPct < -RegressionTolerancePct;
            var contribDrop = baselineDiff.DeltaMeanContributionPct < -RegressionTolerancePct;
            var wasteRegressed = baselineDiff.DeltaTotalWasteCount > 0.5;
            if (rpsDrop || contribDrop || wasteRegressed)
                failed = true;
        }

        return (failed ? 1 : 0, report);
    }

    private sealed record SingleRunResult(
        long DurationMs,
        long ActiveMs,
        double TotalPotency,
        double TotalRatedPotency,
        double TotalExpectedDamage,
        double PartyBuffDamage,
        double PotencyInSupportWindow,
        double OwnBurstPotencyShare,
        double FirstWmMs,
        double FirstRsMs,
        double FirstBvMs,
        double FirstRfMs,
        double FirstBarrageMs,
        double FirstEaMs,
        double OpenerEaMinusRsMs,
        int RsWindowCount,
        int HeartbreakInRs,
        int HeartbreakTotal,
        int SidewinderInRs,
        int SidewinderTotal,
        int ApexInRs,
        int ApexTotal,
        int BlastInRs,
        int BlastTotal,
        int EncoreInRs,
        int EncoreTotal,
        int ResonantInRs,
        int ResonantTotal,
        int BarrageInRs,
        int BarrageTotal,
        int PitchPerfectInRs,
        int PitchPerfectTotal,
        int IronJawsInRs,
        int IronJawsTotal,
        double AvgApexSoulVoice,
        int PpStacks1,
        int PpStacks2,
        int PpStacks3,
        double GcdCastsPerMin,
        double GcdUptime,
        double SongUptime,
        double DualDotUptime,
        double AvgWmDurationMs,
        double AvgMbDurationMs,
        double AvgApDurationMs,
        int LowSoulVoiceApexCount,
        int DroppedBarrageCount,
        int DroppedProcCount,
        long HeartbreakOvercapMs,
        long WastedBurstMs,
        int FailedActionCount,
        Dictionary<string, double> CastsPerMin);

    private static SingleRunResult RunSingleScenario(
        string bardFolder,
        ScenarioSpec scenario,
        ulong seed)
    {
        var schedule = FightSchedules.Resolve(scenario.ScheduleName);
        var durationMs = scenario.DurationMs;
        var timelineForAcr = string.Equals(scenario.Mode, "timeline", StringComparison.OrdinalIgnoreCase)
            ? schedule.Timeline
            : null;

        var tempConfigDir = Path.Combine(Path.GetTempPath(), "ae-eval-bard-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempConfigDir);

        try
        {
            var jobDefinition = JobCatalog.For(JobId.Bard)
                ?? throw new InvalidOperationException($"Bard job definition is missing.");

            var world = new SimulatedCombatWorld();
            world.DeclareProcSeed(seed);
            world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.Bard, Level = 100, Role = JobRole.RangedDps });
            world.SetCombatStats(RealisticLevel100Stats);
            world.DeclareParty(SimulatedPartySpec.Default);
            world.DeclareRange(jobDefinition.World.ActionsForLevel(100));
            world.DeclareGaugeRules([.. jobDefinition.World.GaugeRules]);
            world.DeclareDamageModifiers([.. jobDefinition.World.DamageModifiers]);
            world.DeclareRateModifiers([.. jobDefinition.World.RateModifiers]);
            world.DeclarePotencyScalings([.. jobDefinition.World.PotencyScalings]);
            world.DeclareLinearPotencyScalings([.. jobDefinition.World.LinearPotencyScalings]);
            world.DeclareHitScalings([.. jobDefinition.World.HitScalings]);
            if (jobDefinition.World.Potion is { } potion)
            {
                world.Declare(potion);
                world.SetPotionItemId(BardPotionItemId);
            }

            world.SetGauge(new JobGaugePayload(JobGaugeKind.Bard, 1, default(BardGauge)));
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0, DutyState = DutyState.InProgress, IsHighEndDuty = true });

            var party = BuildParty();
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

            var hasScheduleTimeline = schedule.LengthMs > 0
                || schedule.Segments.Count > 0
                || schedule.Timeline.Targets.Count > 0;
            var recordingLog = new RecordingPluginLog();
            var innerHost = new MockDalamudHost(world, tempConfigDir);
            var host = new EvalDalamudHost(innerHost, recordingLog.Log);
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

            var acrRoot = Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(bardFolder)) ?? bardFolder;
            var manager = App.Resolve<RotationManager>();
            var warmupAcrDir = Path.Combine(tempConfigDir, "empty-acr");
            Directory.CreateDirectory(warmupAcrDir);
            manager.SetAcrRootDirectory(warmupAcrDir);
            host.MockFramework.TriggerFrame();

            manager.SetAcrRootDirectory(acrRoot);
            manager.ReloadAll([bardFolder]);

            if (!manager.SelectRotationByKey("AEAssist.ACR.BardAI::ai.bard"))
                throw new InvalidOperationException("Failed to select rotation 'AEAssist.ACR.BardAI::ai.bard'.");

            var combat = App.Resolve<ICombatRoutineService>();
            combat.IsEnabled = false;
            combat.IsBurstEnabled = true;
            combat.IsAoeEnabled = true;
            host.MockFramework.TriggerFrame();
            combat.IsEnabled = true;

            // 采样追踪量
            var firstSongStarted = false;
            var songSamples = 0;
            var songActiveSamples = 0;
            var sawFirstDots = false;
            var dotSamples = 0;
            var dotActiveSamples = 0;

            var prevBarrage = false;
            var prevBlast = false;
            var prevResonant = false;
            var prevEncore = false;
            var prevDead = false;

            var droppedBarrageCount = 0;
            var droppedProcCount = 0;
            var heartbreakOvercapMs = 0L;
            var wastedBurstMs = 0L;
            var failedActions = 0;
            var sawWorldFailure = false;

            var lastObservedUseCount = 0;
            var songTransitions = new List<(long AtMs, BardSong Song)>();
            var lastSong = BardSong.None;

            for (long elapsed = 0; elapsed < durationMs; elapsed += StepMs)
            {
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

                var frame = combat.Snapshot.LastFrame;
                var isDead = world.IsPlayerDead;
                var isIdle = world.IsPlayerActionLocked || world.CurrentWindow.HasFlag(FightWindow.Untargetable);

                // 战歌统计
                var song = world.TryReadGauge(out var gaugePayload) && gaugePayload.Kind == JobGaugeKind.Bard
                    ? gaugePayload.Bard?.ActiveSong ?? BardSong.None
                    : BardSong.None;
                if (song != BardSong.None)
                    firstSongStarted = true;
                if (firstSongStarted && !isIdle)
                {
                    songSamples++;
                    if (song != BardSong.None)
                        songActiveSamples++;
                }

                if (song != BardSong.None && song != lastSong)
                {
                    songTransitions.Add((world.MonotonicTimeMs, song));
                    lastSong = song;
                }
                else if (song == BardSong.None)
                {
                    lastSong = BardSong.None;
                }

                // DoT 覆盖率统计（仅计主目标可选中且未免疫/未死的战斗帧）
                var currentTargetId = world.CurrentTargetObjectId ?? 0UL;
                var targetTargetable = currentTargetId != 0
                    && world.TryGetEntity(currentTargetId, out var targetEnt)
                    && targetEnt.Snapshot.IsTargetable == true;
                var hasCaustic = currentTargetId != 0 && world.TryGetStatus(StatusCausticBite, (uint)currentTargetId, out _);
                var hasStorm = currentTargetId != 0 && world.TryGetStatus(StatusStormbite, (uint)currentTargetId, out _);
                if (hasCaustic && hasStorm)
                    sawFirstDots = true;
                if (sawFirstDots && targetTargetable && !isDead)
                {
                    dotSamples++;
                    if (hasCaustic && hasStorm)
                        dotActiveSamples++;
                }

                // 爆发免疫/上天浪费
                var hasOwnBurst = world.TryGetStatus(StatusRagingStrikes, (uint)PlayerObjectId, out _)
                    || world.TryGetStatus(StatusBattleVoice, (uint)PlayerObjectId, out _)
                    || world.TryGetStatus(StatusRadiantFinale, (uint)PlayerObjectId, out _);
                if (hasOwnBurst && (world.IsTargetInvulnerable || !targetTargetable))
                    wastedBurstMs += StepMs;

                // 碎心箭溢出计时
                var hbState = FrameQuery.Action(frame, new ActionCatalogKey("heartbreak-shot"));
                if (!isIdle && hbState is { CurrentCharges: { } ch, MaximumCharges: { } maxCh } && ch >= maxCh)
                    heartbreakOvercapMs += StepMs;

                // 跟踪本次步长内打出的动作
                var refulgentCastThisStep = false;
                var blastCastThisStep = false;
                var resonantCastThisStep = false;
                var encoreCastThisStep = false;
                while (lastObservedUseCount < world.UseLog.Count)
                {
                    var (_, actionId) = world.UseLog[lastObservedUseCount++];
                    if (actionId is ActionRefulgentArrow or ActionShadowbite)
                        refulgentCastThisStep = true;
                    else if (actionId == ActionBlastArrow)
                        blastCastThisStep = true;
                    else if (actionId == ActionResonantArrow)
                        resonantCastThisStep = true;
                    else if (actionId == ActionRadiantEncore)
                        encoreCastThisStep = true;
                }

                // Proc / Barrage 过期检测
                var nowBarrage = !isDead && world.TryGetStatus(StatusBarrage, (uint)PlayerObjectId, out _);
                var nowBlast = !isDead && world.TryGetStatus(StatusBlastArrowReady, (uint)PlayerObjectId, out _);
                var nowResonant = !isDead && world.TryGetStatus(StatusResonantArrowReady, (uint)PlayerObjectId, out _);
                var nowEncore = !isDead && world.TryGetStatus(StatusRadiantEncoreReady, (uint)PlayerObjectId, out _);

                if (!isDead && !prevDead)
                {
                    if (prevBarrage && !nowBarrage && !refulgentCastThisStep)
                        droppedBarrageCount++;
                    if (prevBlast && !nowBlast && !blastCastThisStep)
                        droppedProcCount++;
                    if (prevResonant && !nowResonant && !resonantCastThisStep)
                        droppedProcCount++;
                    if (prevEncore && !nowEncore && !encoreCastThisStep)
                        droppedProcCount++;
                }

                prevBarrage = nowBarrage;
                prevBlast = nowBlast;
                prevResonant = nowResonant;
                prevEncore = nowEncore;
                prevDead = isDead;
            }

            foreach (var attempt in combat.Snapshot.Attempts)
            {
                if (attempt.State is ActionAttemptState.Rejected or ActionAttemptState.TimedOut)
                    failedActions++;
            }

            // 分析 UseLog 与 DamageLog
            var rsTimes = world.UseLog.Where(static u => u.ActionId == ActionRagingStrikes).Select(static u => u.AtMs).ToList();
            double FirstOf(uint id)
            {
                for (var i = 0; i < world.UseLog.Count; i++)
                {
                    if (world.UseLog[i].ActionId == id)
                        return world.UseLog[i].AtMs;
                }

                return -1;
            }

            var firstWm = FirstOf(ActionWanderersMinuet);
            var firstRs = FirstOf(ActionRagingStrikes);
            var firstBv = FirstOf(ActionBattleVoice);
            var firstRf = FirstOf(ActionRadiantFinale);
            var firstBar = FirstOf(ActionBarrage);
            var firstEa = FirstOf(ActionEmpyrealArrow);
            var openerEaMinusRs = firstEa >= 0 && firstRs >= 0 ? firstEa - firstRs : 0;

            bool InRs(long t)
            {
                for (var i = 0; i < rsTimes.Count; i++)
                {
                    if (t >= rsTimes[i] && t <= rsTimes[i] + 20_500)
                        return true;
                }

                return false;
            }

            int hbInRs = 0, hbTotal = 0;
            int swInRs = 0, swTotal = 0;
            int apexInRs = 0, apexTotal = 0;
            int blastInRs = 0, blastTotal = 0;
            int encInRs = 0, encTotal = 0;
            int resInRs = 0, resTotal = 0;
            int barInRs = 0, barTotal = 0;
            int ppInRs = 0, ppTotal = 0;
            int ijInRs = 0, ijTotal = 0;
            var gcdCasts = 0;
            var actionCounts = new Dictionary<string, int>(StringComparer.Ordinal);

            foreach (var (atMs, id) in world.UseLog)
            {
                var inRs = InRs(atMs);
                var key = ActionName(id);
                if (key is not null)
                    actionCounts[key] = actionCounts.GetValueOrDefault(key) + 1;

                if (IsGcdAction(id))
                    gcdCasts++;

                if (id is ActionHeartbreakShot or ActionBloodletter or ActionRainOfDeath)
                {
                    hbTotal++;
                    if (inRs) hbInRs++;
                }
                else if (id == ActionSidewinder)
                {
                    swTotal++;
                    if (inRs) swInRs++;
                }
                else if (id == ActionApexArrow)
                {
                    apexTotal++;
                    if (inRs) apexInRs++;
                }
                else if (id == ActionBlastArrow)
                {
                    blastTotal++;
                    if (inRs) blastInRs++;
                }
                else if (id == ActionRadiantEncore)
                {
                    encTotal++;
                    if (inRs) encInRs++;
                }
                else if (id == ActionResonantArrow)
                {
                    resTotal++;
                    if (inRs) resInRs++;
                }
                else if (id == ActionBarrage)
                {
                    barTotal++;
                    if (inRs) barInRs++;
                }
                else if (id == ActionPitchPerfect)
                {
                    ppTotal++;
                    if (inRs) ppInRs++;
                }
                else if (id == ActionIronJaws)
                {
                    ijTotal++;
                    if (inRs) ijInRs++;
                }
            }

            // 从 DamageLog 精确还原每次绝峰的灵魂之声与完美音调的层数
            var apexSvSum = 0d;
            var apexDmgCount = 0;
            var lowSvApex = 0;
            int pp1 = 0, pp2 = 0, pp3 = 0;
            var inRsPotency = 0d;
            foreach (var ev in world.DamageLog)
            {
                if (InRs(ev.AtMs))
                    inRsPotency += ev.Potency;

                if (ev.IsDot)
                    continue;

                if (ev.SourceId == ActionApexArrow)
                {
                    var sv = ev.Potency / 7.0;
                    apexSvSum += sv;
                    apexDmgCount++;
                    if (sv < 79.5 && durationMs - ev.AtMs > 8_000)
                        lowSvApex++;
                }
                else if (ev.SourceId == ActionPitchPerfect)
                {
                    if (ev.Potency >= 350) pp3++;
                    else if (ev.Potency >= 210) pp2++;
                    else pp1++;
                }
            }

            // 战歌时长均值（跳过跨越长停手/死亡的间隔）
            var wmDurs = new List<double>();
            var mbDurs = new List<double>();
            var apDurs = new List<double>();
            for (var i = 0; i + 1 < songTransitions.Count; i++)
            {
                var dt = songTransitions[i + 1].AtMs - songTransitions[i].AtMs;
                if (dt is < 15_000 or > 55_000)
                    continue;
                if (songTransitions[i].Song == BardSong.WanderersMinuet) wmDurs.Add(dt);
                else if (songTransitions[i].Song == BardSong.MagesBallad) mbDurs.Add(dt);
                else if (songTransitions[i].Song == BardSong.ArmysPaeon) apDurs.Add(dt);
            }

            var activeMs = Math.Max(1L, world.ActiveMs);
            var totalMinutes = activeMs / 60_000.0;
            var castsPerMin = actionCounts.ToDictionary(
                static kv => kv.Key,
                kv => kv.Value / totalMinutes,
                StringComparer.Ordinal);

            return new SingleRunResult(
                DurationMs: durationMs,
                ActiveMs: activeMs,
                TotalPotency: world.TotalPotency,
                TotalRatedPotency: world.TotalRatedPotency,
                TotalExpectedDamage: world.TotalExpectedDamage,
                PartyBuffDamage: world.PartyBuffDamage,
                PotencyInSupportWindow: world.PotencyInSupportWindow,
                OwnBurstPotencyShare: world.TotalPotency > 0 ? inRsPotency / world.TotalPotency : 0,
                FirstWmMs: firstWm,
                FirstRsMs: firstRs,
                FirstBvMs: firstBv,
                FirstRfMs: firstRf,
                FirstBarrageMs: firstBar,
                FirstEaMs: firstEa,
                OpenerEaMinusRsMs: openerEaMinusRs,
                RsWindowCount: rsTimes.Count,
                HeartbreakInRs: hbInRs,
                HeartbreakTotal: hbTotal,
                SidewinderInRs: swInRs,
                SidewinderTotal: swTotal,
                ApexInRs: apexInRs,
                ApexTotal: apexTotal,
                BlastInRs: blastInRs,
                BlastTotal: blastTotal,
                EncoreInRs: encInRs,
                EncoreTotal: encTotal,
                ResonantInRs: resInRs,
                ResonantTotal: resTotal,
                BarrageInRs: barInRs,
                BarrageTotal: barTotal,
                PitchPerfectInRs: ppInRs,
                PitchPerfectTotal: ppTotal,
                IronJawsInRs: ijInRs,
                IronJawsTotal: ijTotal,
                AvgApexSoulVoice: apexDmgCount > 0 ? apexSvSum / apexDmgCount : 0,
                PpStacks1: pp1,
                PpStacks2: pp2,
                PpStacks3: pp3,
                GcdCastsPerMin: gcdCasts / totalMinutes,
                GcdUptime: Math.Min(1.0, gcdCasts * 2500.0 / activeMs),
                SongUptime: songSamples > 0 ? (double)songActiveSamples / songSamples : 0,
                DualDotUptime: dotSamples > 0 ? (double)dotActiveSamples / dotSamples : 0,
                AvgWmDurationMs: wmDurs.Count > 0 ? wmDurs.Average() : 0,
                AvgMbDurationMs: mbDurs.Count > 0 ? mbDurs.Average() : 0,
                AvgApDurationMs: apDurs.Count > 0 ? apDurs.Average() : 0,
                LowSoulVoiceApexCount: lowSvApex,
                DroppedBarrageCount: droppedBarrageCount,
                DroppedProcCount: droppedProcCount,
                HeartbreakOvercapMs: heartbreakOvercapMs,
                WastedBurstMs: wastedBurstMs,
                FailedActionCount: failedActions,
                CastsPerMin: castsPerMin);
        }
        finally
        {
            try { Directory.Delete(tempConfigDir, recursive: true); } catch { }
        }
    }

    private static BardScenarioMetrics AggregateSeeds(ScenarioSpec scenario, IReadOnlyList<ulong> seeds, List<SingleRunResult> runs)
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
        var rsWindows = Avg(static r => r.RsWindowCount);
        var hbInRs = Avg(static r => r.HeartbreakInRs);

        var mergedCasts = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var run in runs)
        {
            foreach (var (key, val) in run.CastsPerMin)
                mergedCasts[key] = mergedCasts.GetValueOrDefault(key) + val / runs.Count;
        }
        foreach (var key in mergedCasts.Keys.ToArray())
            mergedCasts[key] = Math.Round(mergedCasts[key], 3);

        return new BardScenarioMetrics(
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
            PotencyInSupportWindow: Math.Round(supportPotency, 1),
            SupportWindowShare: totalPotency > 0 ? Math.Round(supportPotency / totalPotency, 4) : 0,
            OwnBurstPotencyShare: Math.Round(Avg(static r => r.OwnBurstPotencyShare), 4),
            FirstWmMs: Math.Round(Avg(static r => r.FirstWmMs), 1),
            FirstRsMs: Math.Round(Avg(static r => r.FirstRsMs), 1),
            FirstBvMs: Math.Round(Avg(static r => r.FirstBvMs), 1),
            FirstRfMs: Math.Round(Avg(static r => r.FirstRfMs), 1),
            FirstBarrageMs: Math.Round(Avg(static r => r.FirstBarrageMs), 1),
            FirstEaMs: Math.Round(Avg(static r => r.FirstEaMs), 1),
            OpenerEaMinusRsMs: Math.Round(Avg(static r => r.OpenerEaMinusRsMs), 1),
            RsWindowCount: Math.Round(rsWindows, 2),
            HeartbreakPerRsWindow: rsWindows > 0 ? Math.Round(hbInRs / rsWindows, 3) : 0,
            HeartbreakInRsRatio: SumRatio(runs, static r => r.HeartbreakInRs, static r => r.HeartbreakTotal),
            SidewinderInRsRatio: SumRatio(runs, static r => r.SidewinderInRs, static r => r.SidewinderTotal),
            ApexInRsRatio: SumRatio(runs, static r => r.ApexInRs, static r => r.ApexTotal),
            BlastInRsRatio: SumRatio(runs, static r => r.BlastInRs, static r => r.BlastTotal),
            EncoreInRsRatio: SumRatio(runs, static r => r.EncoreInRs, static r => r.EncoreTotal),
            ResonantInRsRatio: SumRatio(runs, static r => r.ResonantInRs, static r => r.ResonantTotal),
            BarrageInRsRatio: SumRatio(runs, static r => r.BarrageInRs, static r => r.BarrageTotal),
            PitchPerfectInRsRatio: SumRatio(runs, static r => r.PitchPerfectInRs, static r => r.PitchPerfectTotal),
            IronJawsInRsRatio: SumRatio(runs, static r => r.IronJawsInRs, static r => r.IronJawsTotal),
            AvgApexSoulVoice: Math.Round(Avg(static r => r.AvgApexSoulVoice), 2),
            PitchPerfectStacks1: Math.Round(Avg(static r => r.PpStacks1), 2),
            PitchPerfectStacks2: Math.Round(Avg(static r => r.PpStacks2), 2),
            PitchPerfectStacks3: Math.Round(Avg(static r => r.PpStacks3), 2),
            GcdCastsPerMin: Math.Round(Avg(static r => r.GcdCastsPerMin), 2),
            GcdUptime: Math.Round(Avg(static r => r.GcdUptime), 4),
            SongUptime: Math.Round(Avg(static r => r.SongUptime), 4),
            DualDotUptime: Math.Round(Avg(static r => r.DualDotUptime), 4),
            AvgWmDurationMs: Math.Round(Avg(static r => r.AvgWmDurationMs), 1),
            AvgMbDurationMs: Math.Round(Avg(static r => r.AvgMbDurationMs), 1),
            AvgApDurationMs: Math.Round(Avg(static r => r.AvgApDurationMs), 1),
            LowSoulVoiceApexCount: Math.Round(Avg(static r => r.LowSoulVoiceApexCount), 2),
            DroppedBarrageCount: Math.Round(Avg(static r => r.DroppedBarrageCount), 2),
            DroppedProcCount: Math.Round(Avg(static r => r.DroppedProcCount), 2),
            HeartbreakOvercapMs: Math.Round(Avg(static r => r.HeartbreakOvercapMs), 1),
            WastedBurstMs: Math.Round(Avg(static r => r.WastedBurstMs), 1),
            FailedActionCount: runs.Sum(static r => r.FailedActionCount),
            CastsPerMinByAction: mergedCasts);
    }

    private static BardEvalAggregate ComputeAggregate(List<BardScenarioMetrics> scenarios)
    {
        var count = Math.Max(1, scenarios.Count);
        var totalWaste = scenarios.Sum(static s => s.LowSoulVoiceApexCount + s.DroppedBarrageCount + s.DroppedProcCount);
        return new BardEvalAggregate(
            ScenarioCount: scenarios.Count,
            MeanPotencyPerSec: Math.Round(scenarios.Average(static s => s.PotencyPerSec), 3),
            MeanRatedPotencyPerSec: Math.Round(scenarios.Average(static s => s.RatedPotencyPerSec), 3),
            MeanTotalContribution: Math.Round(scenarios.Average(static s => s.TotalContribution), 2),
            MeanContributionPerSec: Math.Round(scenarios.Average(static s => s.ContributionPerSec), 3),
            MeanSupportWindowShare: Math.Round(scenarios.Average(static s => s.SupportWindowShare), 4),
            MeanOwnBurstPotencyShare: Math.Round(scenarios.Average(static s => s.OwnBurstPotencyShare), 4),
            MeanSongUptime: Math.Round(scenarios.Average(static s => s.SongUptime), 4),
            MeanDualDotUptime: Math.Round(scenarios.Average(static s => s.DualDotUptime), 4),
            MeanHeartbreakPerRsWindow: Math.Round(scenarios.Average(static s => s.HeartbreakPerRsWindow), 3),
            MeanSidewinderInRsRatio: Math.Round(scenarios.Average(static s => s.SidewinderInRsRatio), 4),
            MeanApexInRsRatio: Math.Round(scenarios.Average(static s => s.ApexInRsRatio), 4),
            MeanBlastInRsRatio: Math.Round(scenarios.Average(static s => s.BlastInRsRatio), 4),
            TotalWasteCount: Math.Round(totalWaste, 2),
            TotalHeartbreakOvercapMs: Math.Round(scenarios.Sum(static s => s.HeartbreakOvercapMs), 1),
            TotalWastedBurstMs: Math.Round(scenarios.Sum(static s => s.WastedBurstMs), 1),
            TotalFailedActions: scenarios.Sum(static s => s.FailedActionCount));
    }

    private static List<BardEvalComparisonRow> BuildComparisons(
        List<BardScenarioMetrics> scenarios,
        IReadOnlyList<FflogsReferenceSummary> fflogsRefs)
    {
        var rows = new List<BardEvalComparisonRow>();
        foreach (var ff in fflogsRefs)
        {
            var match = scenarios.FirstOrDefault(s =>
                string.Equals(s.ScenarioId, ff.EncounterKey, StringComparison.OrdinalIgnoreCase)
                && string.Equals(s.Mode, "timeline", StringComparison.OrdinalIgnoreCase))
                ?? scenarios.FirstOrDefault(s => string.Equals(s.ScenarioId, ff.EncounterKey, StringComparison.OrdinalIgnoreCase));
            if (match is null)
                continue;

            rows.Add(new BardEvalComparisonRow(
                EncounterKey: ff.EncounterKey,
                BardScenarioId: $"{match.ScenarioId}:{match.Mode}",
                FflogsDatasetName: ff.DatasetName,
                BardHeartbreakPerRs: match.HeartbreakPerRsWindow,
                FflogsHeartbreakPerRs: ff.HeartbreakPerRsWindow,
                BardSidewinderInRsRatio: match.SidewinderInRsRatio,
                FflogsSidewinderInRsRatio: ff.SidewinderInRsRatio,
                BardApexInRsRatio: match.ApexInRsRatio,
                FflogsApexInRsRatio: ff.ApexInRsRatio,
                BardBlastInRsRatio: match.BlastInRsRatio,
                FflogsBlastInRsRatio: ff.BlastInRsRatio,
                BardEncoreInRsRatio: match.EncoreInRsRatio,
                FflogsEncoreInRsRatio: ff.EncoreInRsRatio,
                BardResonantInRsRatio: match.ResonantInRsRatio,
                FflogsResonantInRsRatio: ff.ResonantInRsRatio,
                BardOpenerEaMinusRsMs: match.OpenerEaMinusRsMs,
                FflogsOpenerEaMinusRsMs: ff.MedianOpenerEaMinusRsMs,
                BardWmDurationMs: match.AvgWmDurationMs,
                FflogsWmDurationMs: ff.MedianWmDurationMs,
                BardMbDurationMs: match.AvgMbDurationMs,
                FflogsMbDurationMs: ff.MedianMbDurationMs,
                BardApDurationMs: match.AvgApDurationMs,
                FflogsApDurationMs: ff.MedianApDurationMs));
        }

        return rows;
    }

    private static BardEvalBaselineDiff ComputeBaselineDiff(
        string baselinePath,
        BardEvalAggregate current,
        List<BardScenarioMetrics> scenarios,
        BardEvalReport baseline)
    {
        var bAgg = baseline.Aggregate;
        var deltas = new List<BardScenarioDelta>();
        foreach (var s in scenarios)
        {
            var b = baseline.Scenarios.FirstOrDefault(x =>
                string.Equals(x.ScenarioId, s.ScenarioId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(x.Mode, s.Mode, StringComparison.OrdinalIgnoreCase));
            if (b is null)
                continue;

            deltas.Add(new BardScenarioDelta(
                ScenarioId: s.ScenarioId,
                Mode: s.Mode,
                DeltaRatedPotencyPerSec: Math.Round(s.RatedPotencyPerSec - b.RatedPotencyPerSec, 3),
                DeltaRatedPotencyPerSecPct: PctDelta(s.RatedPotencyPerSec, b.RatedPotencyPerSec),
                DeltaTotalContribution: Math.Round(s.TotalContribution - b.TotalContribution, 2),
                DeltaTotalContributionPct: PctDelta(s.TotalContribution, b.TotalContribution),
                DeltaSupportWindowShare: Math.Round(s.SupportWindowShare - b.SupportWindowShare, 4),
                DeltaHeartbreakPerRsWindow: Math.Round(s.HeartbreakPerRsWindow - b.HeartbreakPerRsWindow, 3),
                DeltaSidewinderInRsRatio: Math.Round(s.SidewinderInRsRatio - b.SidewinderInRsRatio, 4),
                DeltaApexInRsRatio: Math.Round(s.ApexInRsRatio - b.ApexInRsRatio, 4),
                DeltaDualDotUptime: Math.Round(s.DualDotUptime - b.DualDotUptime, 4)));
        }

        return new BardEvalBaselineDiff(
            BaselinePath: baselinePath,
            DeltaRatedPotencyPerSec: Math.Round(current.MeanRatedPotencyPerSec - bAgg.MeanRatedPotencyPerSec, 3),
            DeltaRatedPotencyPerSecPct: PctDelta(current.MeanRatedPotencyPerSec, bAgg.MeanRatedPotencyPerSec),
            DeltaMeanContribution: Math.Round(current.MeanTotalContribution - bAgg.MeanTotalContribution, 2),
            DeltaMeanContributionPct: PctDelta(current.MeanTotalContribution, bAgg.MeanTotalContribution),
            DeltaSupportWindowShare: Math.Round(current.MeanSupportWindowShare - bAgg.MeanSupportWindowShare, 4),
            DeltaOwnBurstPotencyShare: Math.Round(current.MeanOwnBurstPotencyShare - bAgg.MeanOwnBurstPotencyShare, 4),
            DeltaDualDotUptime: Math.Round(current.MeanDualDotUptime - bAgg.MeanDualDotUptime, 4),
            DeltaSongUptime: Math.Round(current.MeanSongUptime - bAgg.MeanSongUptime, 4),
            DeltaHeartbreakPerRsWindow: Math.Round(current.MeanHeartbreakPerRsWindow - bAgg.MeanHeartbreakPerRsWindow, 3),
            DeltaSidewinderInRsRatio: Math.Round(current.MeanSidewinderInRsRatio - bAgg.MeanSidewinderInRsRatio, 4),
            DeltaApexInRsRatio: Math.Round(current.MeanApexInRsRatio - bAgg.MeanApexInRsRatio, 4),
            DeltaTotalWasteCount: Math.Round(current.TotalWasteCount - bAgg.TotalWasteCount, 2),
            ScenarioDeltas: deltas);
    }

    private static string BuildMarkdownReport(BardEvalReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# BardAI Evaluation Report (`{report.Tag}`)");
        sb.AppendLine();
        sb.AppendLine($"- ACR: `{report.AcrDirectory}`");
        sb.AppendLine($"- Seeds: `{string.Join(",", report.Seeds)}`");
        sb.AppendLine($"- Mean rPPS: `{report.Aggregate.MeanRatedPotencyPerSec:F2}` | Mean Contribution: `{report.Aggregate.MeanTotalContribution:F1}` | Support Share: `{report.Aggregate.MeanSupportWindowShare:P2}` | OwnBurst Share: `{report.Aggregate.MeanOwnBurstPotencyShare:P2}`");
        sb.AppendLine($"- SongUptime: `{report.Aggregate.MeanSongUptime:P2}` | DualDotUptime: `{report.Aggregate.MeanDualDotUptime:P2}` | HB/RS: `{report.Aggregate.MeanHeartbreakPerRsWindow:F2}` | SW-in-RS: `{report.Aggregate.MeanSidewinderInRsRatio:P1}` | Apex-in-RS: `{report.Aggregate.MeanApexInRsRatio:P1}` | Blast-in-RS: `{report.Aggregate.MeanBlastInRsRatio:P1}`");
        sb.AppendLine($"- Total Waste: `{report.Aggregate.TotalWasteCount:F2}` | HB Overcap: `{report.Aggregate.TotalHeartbreakOvercapMs:F0}ms` | Wasted Burst: `{report.Aggregate.TotalWastedBurstMs:F0}ms` | Failed Actions: `{report.Aggregate.TotalFailedActions}`");
        sb.AppendLine();

        if (report.BaselineDiff is { } diff)
        {
            sb.AppendLine($"## Baseline Delta vs `{diff.BaselinePath}`");
            sb.AppendLine();
            sb.AppendLine($"- Delta rPPS: `{diff.DeltaRatedPotencyPerSec:+0.00;-0.00;0.00}` (`{diff.DeltaRatedPotencyPerSecPct:+0.00;-0.00;0.00}%`)");
            sb.AppendLine($"- Delta Mean Contribution: `{diff.DeltaMeanContribution:+0.0;-0.0;0.0}` (`{diff.DeltaMeanContributionPct:+0.00;-0.00;0.00}%`)");
            sb.AppendLine($"- Delta Support Share: `{diff.DeltaSupportWindowShare * 100:+0.00;-0.00;0.00}pp` | Delta OwnBurst Share: `{diff.DeltaOwnBurstPotencyShare * 100:+0.00;-0.00;0.00}pp`");
            sb.AppendLine($"- Delta HB/RS: `{diff.DeltaHeartbreakPerRsWindow:+0.00;-0.00;0.00}` | Delta SW-in-RS: `{diff.DeltaSidewinderInRsRatio * 100:+0.0;-0.0;0.0}pp` | Delta Apex-in-RS: `{diff.DeltaApexInRsRatio * 100:+0.0;-0.0;0.0}pp` | Delta Waste: `{diff.DeltaTotalWasteCount:+0.00;-0.00;0.00}`");
            sb.AppendLine();
        }

        sb.AppendLine("## Scenarios");
        sb.AppendLine();
        sb.AppendLine("| Scenario | Mode | rPPS | Contrib | Supp% | RS% | Song% | Dot% | HB/RS | SW-RS% | Apex-RS% | Blast-RS% | SV_avg | PP(1/2/3) | Waste |");
        sb.AppendLine("|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---|---:|");
        foreach (var s in report.Scenarios)
        {
            var waste = s.LowSoulVoiceApexCount + s.DroppedBarrageCount + s.DroppedProcCount;
            sb.AppendLine(
                $"| {s.ScenarioId} | {s.Mode} | {s.RatedPotencyPerSec:F2} | {s.TotalContribution:F0} | {s.SupportWindowShare:P1} | {s.OwnBurstPotencyShare:P1} | " +
                $"{s.SongUptime:P1} | {s.DualDotUptime:P1} | {s.HeartbreakPerRsWindow:F2} | {s.SidewinderInRsRatio:P1} | {s.ApexInRsRatio:P1} | {s.BlastInRsRatio:P1} | " +
                $"{s.AvgApexSoulVoice:F1} | {s.PitchPerfectStacks1:F0}/{s.PitchPerfectStacks2:F0}/{s.PitchPerfectStacks3:F0} | {waste:F1} |");
        }

        if (report.Comparisons.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## BardAI vs FFLogs Top-20");
            sb.AppendLine();
            sb.AppendLine("| Encounter | Bard Scenario | FFLogs Dataset | HB/RS (Bard vs FFLogs) | SW-RS% (Bard vs FFLogs) | Apex-RS% (Bard vs FFLogs) | Blast-RS% (Bard vs FFLogs) | EA-RS ms | WM/MB/AP ms |");
            sb.AppendLine("|---|---|---|---|---|---|---|---|---|");
            foreach (var c in report.Comparisons)
            {
                sb.AppendLine(
                    $"| {c.EncounterKey} | {c.BardScenarioId} | {c.FflogsDatasetName} | " +
                    $"{c.BardHeartbreakPerRs:F2} vs {c.FflogsHeartbreakPerRs:F2} | " +
                    $"{c.BardSidewinderInRsRatio:P1} vs {c.FflogsSidewinderInRsRatio:P1} | " +
                    $"{c.BardApexInRsRatio:P1} vs {c.FflogsApexInRsRatio:P1} | " +
                    $"{c.BardBlastInRsRatio:P1} vs {c.FflogsBlastInRsRatio:P1} | " +
                    $"{c.BardOpenerEaMinusRsMs:F0} vs {c.FflogsOpenerEaMinusRsMs:F0} | " +
                    $"{c.BardWmDurationMs:F0}/{c.BardMbDurationMs:F0}/{c.BardApDurationMs:F0} vs {c.FflogsWmDurationMs:F0}/{c.FflogsMbDurationMs:F0}/{c.FflogsApDurationMs:F0} |");
            }
        }

        return sb.ToString();
    }

    private static void PrintConsoleSummary(BardEvalReport report)
    {
        var a = report.Aggregate;
        Console.WriteLine(
            $"EVAL-BARD [{report.Tag}] scenarios={a.ScenarioCount} seeds={string.Join(",", report.Seeds)} " +
            $"rPPS={a.MeanRatedPotencyPerSec:F2} contrib={a.MeanTotalContribution:F1} " +
            $"supp={a.MeanSupportWindowShare:P2} rsShare={a.MeanOwnBurstPotencyShare:P2} " +
            $"song={a.MeanSongUptime:P2} dot={a.MeanDualDotUptime:P2} " +
            $"HB/RS={a.MeanHeartbreakPerRsWindow:F2} SW-RS={a.MeanSidewinderInRsRatio:P1} " +
            $"Apex-RS={a.MeanApexInRsRatio:P1} waste={a.TotalWasteCount:F1} failed={a.TotalFailedActions}");

        if (report.BaselineDiff is { } d)
        {
            Console.WriteLine(
                $"DIFF vs baseline: rPPS={d.DeltaRatedPotencyPerSec:+0.00;-0.00;0.00} ({d.DeltaRatedPotencyPerSecPct:+0.00;-0.00;0.00}%) " +
                $"contrib={d.DeltaMeanContribution:+0.0;-0.0;0.0} ({d.DeltaMeanContributionPct:+0.00;-0.00;0.00}%) " +
                $"supp={d.DeltaSupportWindowShare * 100:+0.00;-0.00;0.00}pp HB/RS={d.DeltaHeartbreakPerRsWindow:+0.00;-0.00;0.00} " +
                $"SW-RS={d.DeltaSidewinderInRsRatio * 100:+0.0;-0.0;0.0}pp Apex-RS={d.DeltaApexInRsRatio * 100:+0.0;-0.0;0.0}pp " +
                $"waste={d.DeltaTotalWasteCount:+0.0;-0.0;0.0}");
        }

        foreach (var s in report.Scenarios)
        {
            Console.WriteLine(
                $"  {s.ScenarioId,-11} ({s.Mode,-8}) rPPS={s.RatedPotencyPerSec,6:F2} contrib={s.TotalContribution,8:F0} " +
                $"supp={s.SupportWindowShare,6:P1} dot={s.DualDotUptime,6:P1} HB/RS={s.HeartbreakPerRsWindow,4:F2} " +
                $"SW-RS={s.SidewinderInRsRatio,5:P1} Apex-RS={s.ApexInRsRatio,5:P1} EA-RS={s.OpenerEaMinusRsMs,5:F0}ms");
        }
    }

    private static double SumRatio(List<SingleRunResult> runs, Func<SingleRunResult, int> num, Func<SingleRunResult, int> den)
    {
        var n = runs.Sum(num);
        var d = runs.Sum(den);
        return d > 0 ? Math.Round((double)n / d, 4) : 0;
    }

    private static double PctDelta(double current, double baseline) =>
        baseline > 1e-6 ? Math.Round((current - baseline) / baseline * 100.0, 3) : 0;

    private static string? ResolveBardFolder(string acrDir)
    {
        var selfName = Path.GetFileName(Path.TrimEndingDirectorySeparator(acrDir));
        if (string.Equals(selfName, "BardAI", StringComparison.OrdinalIgnoreCase)
            && File.Exists(Path.Combine(acrDir, "BardAI.dll")))
        {
            return acrDir;
        }

        var candidate = Path.Combine(acrDir, "BardAI");
        return Directory.Exists(candidate) ? candidate : null;
    }

    private static string? ResolveSchedulesDir(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var root = FindRepoRoot();
        var candidate = root is null ? null : Path.Combine(root, "test", "AEAssist4.Simulation", "Schedules");
        if (candidate is not null && Directory.Exists(candidate))
            return candidate;

        var hostFixtures = Path.Combine(AppContext.BaseDirectory, "host-fixtures", "Schedules");
        return Directory.Exists(hostFixtures) ? hostFixtures : null;
    }

    private static string? ResolveFflogsDir(string? explicitDir)
    {
        if (!string.IsNullOrWhiteSpace(explicitDir))
            return Path.GetFullPath(explicitDir);

        var root = FindRepoRoot();
        var candidate = root is null ? null : Path.Combine(root, "artifacts", "fflogs");
        return candidate is not null && Directory.Exists(candidate) ? candidate : null;
    }

    private static string? FindRepoRoot()
    {
        foreach (var start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
        {
            var dir = new DirectoryInfo(start);
            while (dir is not null)
            {
                if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                    return dir.FullName;
                dir = dir.Parent;
            }
        }

        return null;
    }

    private static void WriteTextFile(string path, string content)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(full, content, Encoding.UTF8);
    }

    private static void RemoveService(IServiceCollection services, Type serviceType)
    {
        for (var i = services.Count - 1; i >= 0; i--)
        {
            if (services[i].ServiceType == serviceType)
                services.RemoveAt(i);
        }
    }

    private static EntitySnapshot BuildPlayerSnapshot(SimulatedPlayer player) =>
        new(
            player.ObjectId,
            0,
            CombatEntityCategory.Friendly,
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
            false,
            player.CurrentHp,
            player.MaxHp,
            10_000,
            10_000,
            null)
        {
            Role = player.Role,
            IsPlayerCharacter = true,
        };

    private static PartyMemberSnapshot[] BuildParty() =>
    [
        new(1, PlayerObjectId, JobId.Bard, 100, 100_000, 100_000, 10_000, 10_000, false) { Role = JobRole.RangedDps },
        new(2, 1002, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false) { Role = JobRole.Tank },
        new(3, 1003, JobId.WhiteMage, 100, 95_000, 95_000, 10_000, 10_000, false) { Role = JobRole.Healer },
        new(4, 1004, JobId.Dragoon, 100, 105_000, 105_000, 10_000, 10_000, false) { Role = JobRole.MeleeDps },
    ];

    private static SimEntity[] BuildPartyEntities(PartyMemberSnapshot[] party)
    {
        var list = new List<SimEntity>(party.Length);
        foreach (var member in party)
        {
            if (member.ObjectId == PlayerObjectId)
                continue;
            list.Add(new SimEntity(
                new EntitySnapshot(
                    member.ObjectId,
                    0,
                    CombatEntityCategory.PartyMember,
                    new Vector3(0, 0, 1),
                    0.5f,
                    0f,
                    null,
                    null,
                    null,
                    null,
                    true,
                    false,
                    false,
                    true,
                    member.CurrentHp,
                    member.MaxHp,
                    member.CurrentMp,
                    member.MaxMp,
                    null)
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
                    id,
                    (uint)id,
                    CombatEntityCategory.Hostile,
                    pos,
                    0.5f,
                    0f,
                    false,
                    false,
                    null,
                    null,
                    true,
                    true,
                    false,
                    true,
                    10_000_000,
                    10_000_000,
                    0,
                    0,
                    PlayerObjectId,
                    IsDummy: true)
                {
                    IsBoss = i == 0,
                },
                $"Dummy{i + 1}");
        }

        return list;
    }

    private static bool IsGcdAction(uint id) => id is
        ActionBurstShot or ActionRefulgentArrow or ActionCausticBite or ActionStormbite or ActionIronJaws
        or ActionApexArrow or ActionBlastArrow or ActionResonantArrow or ActionRadiantEncore
        or ActionLadonsbite or ActionShadowbite;

    private static string? ActionName(uint id) => id switch
    {
        ActionBurstShot => "burst-shot",
        ActionRefulgentArrow => "refulgent-arrow",
        ActionCausticBite => "caustic-bite",
        ActionStormbite => "stormbite",
        ActionIronJaws => "iron-jaws",
        ActionApexArrow => "apex-arrow",
        ActionBlastArrow => "blast-arrow",
        ActionResonantArrow => "resonant-arrow",
        ActionRadiantEncore => "radiant-encore",
        ActionLadonsbite => "ladonsbite",
        ActionShadowbite => "shadowbite",
        ActionRagingStrikes => "raging-strikes",
        ActionBattleVoice => "battle-voice",
        ActionRadiantFinale => "radiant-finale",
        ActionBarrage => "barrage",
        ActionEmpyrealArrow => "empyreal-arrow",
        ActionHeartbreakShot or ActionBloodletter => "heartbreak-shot",
        ActionRainOfDeath => "rain-of-death",
        ActionSidewinder => "sidewinder",
        ActionPitchPerfect => "pitch-perfect",
        ActionWanderersMinuet => "wanderers-minuet",
        ActionMagesBallad => "mages-ballad",
        ActionArmysPaeon => "armys-paeon",
        BardPotionItemId => "potion",
        _ => null,
    };

    private sealed class StaticCombatTimeline(TimelineSchedule? schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }

    private sealed class EvalDalamudHost(MockDalamudHost inner, IPluginLog log) : IDalamudHost
    {
        public IDalamudPluginInterface PluginInterface => inner.PluginInterface;
        public IUiBuilder UiBuilder => inner.UiBuilder;
        public ICommandManager CommandManager => inner.CommandManager;
        public IFramework Framework => inner.Framework;
        public IClientState ClientState => inner.ClientState;
        public IPlayerState PlayerState => inner.PlayerState;
        public IDataManager DataManager => inner.DataManager;
        public ITextureProvider TextureProvider => inner.TextureProvider;
        public IPluginLog Log => log;
        public IObjectTable ObjectTable => inner.ObjectTable;
        public IPartyList PartyList => inner.PartyList;
        public ITargetManager TargetManager => inner.TargetManager;
        public ICondition Condition => inner.Condition;
        public IDutyState DutyState => inner.DutyState;
        public IDtrBar DtrBar => inner.DtrBar;
        public IGameConfig GameConfig => inner.GameConfig;
        public IChatGui ChatGui => inner.ChatGui;
        public IToastGui ToastGui => inner.ToastGui;
        public IBuddyList BuddyList => inner.BuddyList;
        public IKeyState KeyState => inner.KeyState;
        public IGameInteropProvider GameInteropProvider => inner.GameInteropProvider;
        public ISigScanner SigScanner => inner.SigScanner;
        public IJobGauges JobGauges => inner.JobGauges;
        public MockFramework MockFramework => inner.MockFramework;
    }
}
