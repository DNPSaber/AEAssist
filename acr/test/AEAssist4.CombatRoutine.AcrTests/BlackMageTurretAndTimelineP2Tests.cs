using System.Numerics;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using AEAssist4.Timeline.Validator.Generation.Job;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 黑魔法师 P2 炮台机动与时间轴联动回归测试：
/// 验证编译期 C# 时间轴脚本调用全部 12 条参数化 <c>blm.*</c> 命令并读取全部 12 项实时事实、
/// 魔纹 737 与加速 738 分离、魔纹步/搬迁/以太步执行与安全门控、CVaR 瞬发预留与绕过、
/// 21/28 维调参向后兼容以及 GCD/oGCD 稳态热路径零堆分配。
/// </summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class BlackMageTurretAndTimelineP2Tests
{
    private const string PackageFolder = "BlackMageAI";
    private const string PackageAssembly = "BlackMageAI.dll";
    private const string RotationKey = "AEAssist.ACR.BlackMageAI::ai.blm";
    private const ulong DummyId = 10;
    private const ulong AllyId = 20;

    [Fact]
    public void CompiledTimelineScriptInvokesAllTwelveBlmCommandsAndReadsAllTwelveLiveFacts()
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(SimulatedPlayer.Default with { Job = JobId.BlackMage, Level = 100, Role = JobRole.MagicDps });
        world.SetCurrentTarget(DummyId);
        world.SetUserTargetObservation(TargetObservationOrigin.User, DummyId, CombatEntityCategory.Hostile);
        world.SetEntities([
            new(new EntitySnapshot(SimulatedPlayer.Default.ObjectId, 0, CombatEntityCategory.Friendly, Vector3.Zero, 0.5f, 0f,
                false, false, null, null, true, false, false, null, 100_000, 100_000, 10_000, 10_000, null), "SimPlayer"),
            new(new EntitySnapshot(DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
                false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null, IsDummy: true), "Boss"),
        ]);
        world.SetStatuses([
            new StatusSnapshot(SimulatedPlayer.Default.ObjectId, BlackMageJobFacts.LeyLinesStatus, SimulatedPlayer.Default.ObjectId, 18_000, 0),
        ]);
        world.SetGauge(new JobGaugePayload(JobGaugeKind.BlackMage, 1, null)
        {
            BlackMage = new BlackMageGauge(
                PolyglotStacks: 2,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 4,
                EnochianRemainingMs: 12_000,
                IsParadoxActive: true,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true),
        });
        var blmDef = JobCatalog.For(JobId.BlackMage)!;
        world.DeclareRange(blmDef.World.ActionsForLevel(100));

        using var directory = new TemporaryDirectory();
        Directory.CreateDirectory(Path.Combine(directory.Path, "Timelines"));
        var host = new MockDalamudHost(world, directory.Path);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        using var core = CoreEntry.Initialize(services, overrides =>
        {
            SimulatorEnvironment.Apply(overrides, world);
            overrides.AddSingleton<ICombatHotkeyInput>(new HeadlessHotkeyInput());
        });

        string? encountersDir = null;
        string? jobDir = null;
        string? scriptsDir = null;
        try
        {
            var timelineRoot = Path.Combine(App.OfficialPackDirectory, "timeline");
            encountersDir = Path.Combine(timelineRoot, "encounters", "default");
            jobDir = Path.Combine(timelineRoot, "jobs", "default", "ai.blm");
            scriptsDir = Path.Combine(jobDir, "scripts");
            Directory.CreateDirectory(encountersDir);
            Directory.CreateDirectory(scriptsDir);

            const string scriptSource = """
                using AEAssist4.CombatRoutine.Contracts;

                namespace TimelineScripts;

                public sealed class BlmP2CommandsAndFactsHook : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.DeclareFlag("facts_verified", false);
                        plan.DeclareFlag("commands_issued", false);
                        plan.DeclareFlag("restore_issued", false);
                        plan.OnPhaseEnter("p1").Run(InvokeSetupCommands);
                        plan.OnPhaseFrame("p1").Run(VerifyFactsAndInvokeRemaining);
                    }

                    private static void InvokeSetupCommands(in CombatFrame frame, ITimelineJobContext context)
                    {
                        context.InvokeCommand("blm.reserve_instants",
                            ("min_charges", TimelineValue.FromInt64(2)),
                            ("duration_ms", TimelineValue.FromInt64(10_000)),
                            ("prefer", TimelineValue.FromUtf8String("xenoglossy")),
                            ("allow_poly_overcap", TimelineValue.FromBool(true)));
                        context.InvokeCommand("blm.hold_leylines",
                            ("duration_ms", TimelineValue.FromInt64(15_000)),
                            ("reason", TimelineValue.FromUtf8String("mechanic")));
                        context.InvokeCommand("blm.set_retrace_policy",
                            ("mode", TimelineValue.FromUtf8String("prefer_move")),
                            ("min_remaining_ms", TimelineValue.FromInt64(4_000)),
                            ("duration_ms", TimelineValue.FromInt64(12_000)));
                        context.InvokeCommand("blm.set_am_policy",
                            ("mode", TimelineValue.FromUtf8String("conservative")),
                            ("min_distance_yalms", TimelineValue.FromFiniteDouble(6.0)),
                            ("duration_ms", TimelineValue.FromInt64(12_000)));
                        context.InvokeCommand("blm.set_turret_mode",
                            ("mode", TimelineValue.FromUtf8String("conservative")),
                            ("duration_ms", TimelineValue.FromInt64(20_000)));
                        context.InvokeCommand("blm.set_add_retarget_mode",
                            ("mode", TimelineValue.FromUtf8String("lazy")),
                            ("duration_ms", TimelineValue.FromInt64(20_000)));
                    }

                    private static void VerifyFactsAndInvokeRemaining(in CombatFrame frame, ITimelineJobContext context)
                    {
                        if (!context.GetFlag("facts_verified")
                            && context.TryGetFact("blm.polyglot", out var poly)
                            && context.TryGetFact("blm.triple_charges", out var triple)
                            && context.TryGetFact("blm.swift_ready", out var swift)
                            && context.TryGetFact("blm.instant_budget", out var budget)
                            && context.TryGetFact("blm.ll_active", out var llActive)
                            && context.TryGetFact("blm.ll_in_circle", out var llInCircle)
                            && context.TryGetFact("blm.ll_remaining_ms", out var llRem)
                            && context.TryGetFact("blm.retrace_ready", out var retraceReady)
                            && context.TryGetFact("blm.am_ready", out var amReady)
                            && context.TryGetFact("blm.astral_soul", out var soul)
                            && context.TryGetFact("blm.in_fire", out var inFire)
                            && context.TryGetFact("blm.cast_remaining_ms", out var castRem))
                        {
                            if (poly.Kind == TimelineValueKind.Int64 && poly.Int64 == 2
                                && triple.Kind == TimelineValueKind.Int64 && triple.Int64 >= 0
                                && swift.Kind == TimelineValueKind.Bool
                                && budget.Kind == TimelineValueKind.Int64 && budget.Int64 >= 2
                                && llActive.Kind == TimelineValueKind.Bool && llActive.Bool
                                && llInCircle.Kind == TimelineValueKind.Bool && !llInCircle.Bool
                                && llRem.Kind == TimelineValueKind.Int64 && llRem.Int64 > 0
                                && retraceReady.Kind == TimelineValueKind.Bool
                                && amReady.Kind == TimelineValueKind.Bool
                                && soul.Kind == TimelineValueKind.Int64 && soul.Int64 == 4
                                && inFire.Kind == TimelineValueKind.Bool && inFire.Bool
                                && castRem.Kind == TimelineValueKind.Int64 && castRem.Int64 == 0)
                            {
                                context.SetFlag("facts_verified", true);
                            }
                        }

                        if (!context.GetFlag("commands_issued") && context.CombatElapsedMs >= 200)
                        {
                            context.SetFlag("commands_issued", true);
                            context.InvokeCommand("blm.release_reserve");
                            context.InvokeCommand("blm.release_leylines");
                            context.InvokeCommand("blm.use_leylines",
                                ("window_ms", TimelineValue.FromInt64(3_000)),
                                ("force_over_hold", TimelineValue.FromBool(true)));
                            context.InvokeCommand("blm.use_retrace", "window_ms", TimelineValue.FromInt64(3_000));
                            context.InvokeCommand("blm.use_btl", "window_ms", TimelineValue.FromInt64(3_000));
                        }

                        if (!context.GetFlag("restore_issued") && context.CombatElapsedMs >= 500)
                        {
                            context.SetFlag("restore_issued", true);
                            context.InvokeCommand("blm.restore_defaults");
                        }
                    }
                }
                """;

            File.WriteAllText(Path.Combine(scriptsDir, "BlmP2CommandsAndFactsHook.cs"), scriptSource);

            var encSchedule = new TimelineSchedule(
                60_000,
                [],
                [],
                [new TimelineTarget("boss", 1, TimelineTargetRole.Focus, 0, null, [], 54321, "Boss")],
                [],
                [],
                new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
            var encJson = MultiLogPhaseAnalyzer.SerializeEncounterJson(
                new EncounterGenerationResult("blm-p2-e2e", "blm-p2-e2e", 1, 1, 1, 1, "7.5", encSchedule, [], []));
            File.WriteAllText(Path.Combine(encountersDir, "blm-p2-e2e.encounter.json"), encJson);

            var jobDoc = new JobTimelineDocument
            {
                SchemaVersion = 4,
                Kind = "job",
                AcrId = "ai.blm",
                Id = "blm-p2-e2e-blm",
                Title = "BLM P2 E2E",
                EncounterId = "blm-p2-e2e",
                EncounterHash = TimelineScheduleHash.Of(encSchedule),
                Scripts = ["scripts/BlmP2CommandsAndFactsHook.cs"],
            };
            File.WriteAllText(Path.Combine(jobDir, "blm-p2-e2e.job.json"), JobTimelineSerializer.Serialize(jobDoc));
            TimelinePackTestFixture.EnsureIndex(directory.Path);

            var config = App.Resolve<Configuration>();
            config.Probe.Enabled = false;
            config.TargetSelector.Enabled = false;

            var manager = App.Resolve<RotationManager>();
            BlackMageCombatRunTests.InstallBlackMagePackageInto(manager.AcrRootDirectory);
            manager.ReloadAll();
            Assert.True(manager.SelectRotationByKey(RotationKey));

            var combat = App.Resolve<ICombatRoutineService>();
            combat.SelectTimeline("blm-p2-e2e");
            world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = 0 });
            combat.IsEnabled = true;

            for (var elapsed = 0; elapsed < 1_000; elapsed += 100)
            {
                world.Advance(100);
                world.SetEncounter(world.Encounter with { InCombat = true, CombatElapsedMs = elapsed + 100 });
                host.MockFramework.TriggerFrame();
            }

            var interpreter = App.Resolve<TimelineInterpreter>();
            Assert.True(interpreter.Variables.TryGetValue("facts_verified", out var factsVerified) && factsVerified.Bool);
            Assert.True(interpreter.Variables.TryGetValue("commands_issued", out var cmdsIssued) && cmdsIssued.Bool);
            Assert.True(interpreter.Variables.TryGetValue("restore_issued", out var restoreIssued) && restoreIssued.Bool);
        }
        finally
        {
            if (encountersDir is not null)
                TryDeleteFile(Path.Combine(encountersDir, "blm-p2-e2e.encounter.json"));
            if (jobDir is not null)
                TryDeleteFile(Path.Combine(jobDir, "blm-p2-e2e.job.json"));
            if (scriptsDir is not null)
                TryDeleteFile(Path.Combine(scriptsDir, "BlmP2CommandsAndFactsHook.cs"));
            core.Dispose();
        }
    }

    [Fact]
    public void LeyLines737WithoutCircleOfPower738_SplitsFactsUsesUnhastedGcdAndPermitsBtlAndRetrace()
    {
        var blm = LoadBlackMageReflective();
        var facts = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        var lifecycle = new FactRecordingLifecycleContext(facts);
        var frozen = blm.CreateFrozenRotation();

        var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);
        var statuses = new[]
        {
            new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0),
        };
        var btlMobility = new CasterMobilityHints
        {
            Flags = CasterMobilityFlags.IsAvailable
                | CasterMobilityFlags.HasActiveStationAnchor
                | CasterMobilityFlags.IsStationAnchorCenterSafe
                | CasterMobilityFlags.IsStationReturnPathSafe,
            Regime = CasterMovementRegime.TurretHold,
        };
        var frame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: statuses,
            worldHints: new WorldHints { IsAvailable = true, CasterMobility = btlMobility, IsPositionSafe = true },
            gcdDurationMs: null);

        // Fact split check via Update.
        frozen.Update!(frame, lifecycle);
        Assert.True(facts["blm.ll_active"].Bool);
        Assert.False(facts["blm.ll_in_circle"].Bool);
        Assert.True(facts["blm.ll_remaining_ms"].Integer > 0);

        // Direct BlackMageContext check via DynamicMethod (no ref-struct boxing):
        // 737 without 738 with CasterMobility.IsAvailable gives un-hasted 2500ms GCD.
        var policy = blm.CreatePolicy();
        var ctxFlags = blm.ReadContextFlags(policy, frame, gauge, isOgcd: true);
        Assert.True(ctxFlags.LeyLinesActive);
        Assert.False(ctxFlags.CircleOfPowerActive);
        Assert.False(ctxFlags.HasLeyLinesHaste);
        Assert.Equal(2_500, ctxFlags.GcdMs);

        // Permits BetweenTheLines (7419).
        var btlRes = blm.InvokeOgcd(policy, frame);
        Assert.Equal(ResolverOutcome.Execute, btlRes.Outcome);
        Assert.Equal(BlackMageActions.BetweenTheLines.Key, btlRes.Intent.ActionKey);

        // When center is unsafe, displaced >= 2000ms, and higher-priority Amplifier is on CD, permits Retrace (36988).
        var retraceFrame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: statuses,
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                    Regime = CasterMovementRegime.TurretHold,
                    StationDisplacedDurationMs = 2_500,
                },
            },
            gcdDurationMs: null,
            actionOverride: state =>
                state.ActionKey == BlackMageActions.Amplifier.Key
                    ? state with { IsUsable = false, IsOffCooldown = false, CooldownDurationMs = 120_000, CooldownRemainingMs = 60_000 }
                    : state);
        var retracePolicy = blm.CreatePolicy();
        var retraceRes = blm.InvokeOgcd(retracePolicy, retraceFrame);
        Assert.Equal(ResolverOutcome.Execute, retraceRes.Outcome);
        Assert.Equal(BlackMageActions.Retrace.Key, retraceRes.Intent.ActionKey);
    }

    [Fact]
    public void BetweenTheLinesRetraceAndAetherialManipulation_RespectSafetyGazeAndDistanceGain()
    {
        var blm = LoadBlackMageReflective();
        var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);

        // 1. Aetherial Manipulation targets RecommendedTeleportAllyObjectId when gain >= 6.0y.
        var amFrame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.IsTeleportLandingSafe,
                    Regime = CasterMovementRegime.PlannedInstant,
                    RecommendedTeleportAllyObjectId = AllyId,
                    TeleportGainYalms = 8.5f,
                },
            });
        var amRes = blm.InvokeOgcd(blm.CreatePolicy(), amFrame);
        Assert.Equal(ResolverOutcome.Execute, amRes.Outcome);
        Assert.Equal(BlackMageActions.AetherialManipulation.Key, amRes.Intent.ActionKey);
        Assert.Equal(ActionTargetKind.ObjectId, amRes.Intent.Target.Kind);
        Assert.Equal(AllyId, amRes.Intent.Target.Value);

        // 2. Blocked under ForbiddenDirectionsActive.
        var gazeAmFrame = amFrame with
        {
            WorldHints = amFrame.WorldHints with { ForbiddenDirectionsActive = true },
        };
        var gazeRes = blm.InvokeOgcd(blm.CreatePolicy(), gazeAmFrame);
        Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, gazeRes.Intent.ActionKey);

        // 3. Blocked when TeleportGainYalms < 6.0y min gain.
        var shortAmFrame = amFrame with
        {
            WorldHints = amFrame.WorldHints with
            {
                CasterMobility = amFrame.WorldHints.CasterMobility with { TeleportGainYalms = 4.5f },
            },
        };
        var shortRes = blm.InvokeOgcd(blm.CreatePolicy(), shortAmFrame);
        Assert.NotEqual(BlackMageActions.AetherialManipulation.Key, shortRes.Intent.ActionKey);

        // 4. BTL blocked when path is unsafe.
        var unsafeBtlFrame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable
                        | CasterMobilityFlags.HasActiveStationAnchor
                        | CasterMobilityFlags.IsStationAnchorCenterSafe,
                    Regime = CasterMovementRegime.TurretHold,
                },
            });
        var unsafeBtlRes = blm.InvokeOgcd(blm.CreatePolicy(), unsafeBtlFrame);
        Assert.NotEqual(BlackMageActions.BetweenTheLines.Key, unsafeBtlRes.Intent.ActionKey);

        // 5. Retrace blocked when remaining < 6000ms.
        var lowRemRetraceFrame = BuildFrame(
            gauge,
            mp: 10_000,
            statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 4_000, 0)],
            worldHints: new WorldHints
            {
                IsAvailable = true,
                IsPositionSafe = true,
                CasterMobility = new CasterMobilityHints
                {
                    Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasActiveStationAnchor,
                    Regime = CasterMovementRegime.TurretHold,
                    StationDisplacedDurationMs = 3_000,
                },
            });
        var lowRemRetraceRes = blm.InvokeOgcd(blm.CreatePolicy(), lowRemRetraceFrame);
        Assert.NotEqual(BlackMageActions.Retrace.Key, lowRemRetraceRes.Intent.ActionKey);
    }

    [Fact]
    public void CvarReserve_HoldsGreedyInstantsBypassesOnPolyOvercapAndFightEndAndReleasesOnCommand()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            blm.ResetTuning();
            var policy = blm.CreatePolicy();
            var tracker = blm.GetTracker(policy);

            // Configure reserve: R_inst = 3 via script command, prefer Xenoglossy so CachedPolyFloor > 0.
            var gaugeLow = new BlackMageGauge(
                PolyglotStacks: 1,
                UmbralIceStacks: 0,
                AstralFireStacks: 3,
                UmbralHearts: 2,
                AstralSoulStacks: 2,
                EnochianRemainingMs: 12_000,
                IsParadoxActive: false,
                InUmbralIce: false,
                InAstralFire: true,
                IsEnochianActive: true);
            var baseFrame = BuildFrame(
                gaugeLow,
                mp: 10_000,
                statuses: [],
                worldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                        Regime = CasterMovementRegime.TurretHold,
                        StochasticMoveProb = 0.8f,
                        StochasticMoveDemandCvarGcds = 3.0f,
                        ExpectedInstantDemandMeanGcds = 2.0f,
                    },
                },
                actionOverride: state =>
                    state.ActionKey == BlackMageActions.Triplecast.Key
                        ? state with { CurrentCharges = 0, MaximumCharges = 2, IsOffCooldown = false, CooldownRemainingMs = 40_000 }
                        : state);

            // I_avail = 1 (poly) + 0 (triple) + 1 (swift) = 2 <= R_inst(3) + 1 => blocks greedy swift & triple.
            blm.InvokeObserve(policy, baseFrame);
            var snapHeld = blm.CaptureSnapshot(tracker, baseFrame);
            var leaseHeld = blm.GetProperty(snapHeld, "TurretLease")!;
            Assert.True(blm.GetBoolProp(leaseHeld, "ReserveBlocksGreedySwift"));
            Assert.True(blm.GetBoolProp(leaseHeld, "ReserveBlocksGreedyTriple"));

            // Overcap Polyglot (3/3): GCD bypasses poly reserve and spends Xenoglossy.
            var polyCapGauge = gaugeLow with { PolyglotStacks = 3 };
            var polyCapFrame = BuildFrame(
                polyCapGauge,
                mp: 10_000,
                statuses: [],
                worldHints: baseFrame.WorldHints);
            blm.InvokeObserve(policy, polyCapFrame);
            var polyRes = blm.InvokeGcd(policy, polyCapFrame);
            Assert.Equal(ResolverOutcome.Execute, polyRes.Outcome);
            Assert.Equal(BlackMageActions.Xenoglossy.Key, polyRes.Intent.ActionKey);

            // Fight ending: timeline Remaining <= 10s clears CVar reserve floors & flags.
            var endingPolicy = blm.CreatePolicy(new StaticTimeline(new TimelineSchedule(10_000, [], [], [], [], [])));
            var endingFrame = baseFrame with
            {
                Encounter = baseFrame.Encounter with { CombatElapsedMs = 5_000 },
            };
            blm.InvokeObserve(endingPolicy, endingFrame);
            var endingSnap = blm.CaptureSnapshot(blm.GetTracker(endingPolicy), endingFrame);
            var endingLease = blm.GetProperty(endingSnap, "TurretLease")!;
            Assert.False(blm.GetBoolProp(endingLease, "ReserveBlocksGreedySwift"));
            Assert.False(blm.GetBoolProp(endingLease, "ReserveBlocksGreedyTriple"));
            Assert.Equal(0, blm.GetIntProp(endingLease, "CachedInstantFloor"));

            // Explicit script reserve + immediate release via blm.release_reserve.
            var plainFrame = baseFrame with { WorldHints = default };
            var cmdPolicy = blm.CreatePolicy();
            var cmdTracker = blm.GetTracker(cmdPolicy);
            var cmdObj = blm.CreateCommands(cmdTracker);
            var reserveCtx = new NamedCommandContext(1, default, arguments: new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
            {
                ["min_charges"] = TimelineValue.FromInt64(3),
                ["duration_ms"] = TimelineValue.FromInt64(15_000),
                ["prefer"] = TimelineValue.FromUtf8String("xenoglossy"),
            });
            Assert.Equal(NamedCommandResult.Completed, blm.InvokeCommand(cmdObj, "ReserveInstants", plainFrame, reserveCtx));
            blm.InvokeObserve(cmdPolicy, plainFrame);
            var afterReserve = blm.GetProperty(blm.CaptureSnapshot(cmdTracker, plainFrame), "TurretLease")!;
            Assert.True(blm.GetBoolProp(afterReserve, "ReserveBlocksGreedySwift"));
            Assert.True(blm.GetIntProp(afterReserve, "CachedPolyFloor") > 0);

            var releaseCtx = new NamedCommandContext(2, default);
            Assert.Equal(NamedCommandResult.Completed, blm.InvokeCommand(cmdObj, "ReleaseReserve", plainFrame, releaseCtx));
            blm.InvokeObserve(cmdPolicy, plainFrame);
            var afterRelease = blm.GetProperty(blm.CaptureSnapshot(cmdTracker, plainFrame), "TurretLease")!;
            Assert.False(blm.GetBoolProp(afterRelease, "ReserveBlocksGreedySwift"));
            Assert.Equal(0, blm.GetIntProp(afterRelease, "CachedInstantFloor"));
            Assert.Equal(0, blm.GetIntProp(afterRelease, "CachedPolyFloor"));
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    [Fact]
    public void TuningSetValuesSupports21And28Dims_AndHotPathsAllocateZeroBytes()
    {
        var blm = LoadBlackMageReflective();
        try
        {
            // 21-dim backwards compatibility: tail 21..27 fall back to DefaultValues.
            var vec21 = new double[21];
            for (var i = 0; i < 21; i++)
                vec21[i] = blm.DefaultTuningValues[i];
            vec21[0] = 600.0;
            blm.SetTuningValues(vec21);
            var active21 = blm.GetActiveTuning();
            Assert.Equal(600.0, blm.GetDoubleField(active21, "CycleBaselinePotencyPerGcd"));
            Assert.Equal(0.70, blm.GetDoubleField(active21, "StochasticCvarAlpha"));
            Assert.Equal(6.0, blm.GetDoubleField(active21, "AetherialManipMinGainYalms"));

            // 28-dim vector updates all tail parameters.
            var vec28 = (double[])blm.DefaultTuningValues.Clone();
            Assert.Equal(28, vec28.Length);
            vec28[21] = 0.85;
            vec28[26] = 7.5;
            vec28[27] = 4_500.0;
            blm.SetTuningValues(vec28);
            var active28 = blm.GetActiveTuning();
            Assert.Equal(0.85, blm.GetDoubleField(active28, "StochasticCvarAlpha"));
            Assert.Equal(7.5, blm.GetDoubleField(active28, "AetherialManipMinGainYalms"));
            Assert.Equal(4_500.0, blm.GetDoubleField(active28, "BetweenTheLinesMinRemainingMs"));

            blm.ResetTuning();

            // Steady-state 0 B allocation check on Gcd & Ogcd hot paths.
            var policy = blm.CreatePolicy();
            var gauge = new BlackMageGauge(
            PolyglotStacks: 1,
            UmbralIceStacks: 0,
            AstralFireStacks: 3,
            UmbralHearts: 2,
            AstralSoulStacks: 2,
            EnochianRemainingMs: 12_000,
            IsParadoxActive: false,
            InUmbralIce: false,
            InAstralFire: true,
            IsEnochianActive: true);
            var frame = BuildFrame(
                gauge,
                mp: 10_000,
                statuses: [new StatusSnapshot(1, BlackMageJobFacts.LeyLinesStatus, 1, 15_000, 0)],
                worldHints: new WorldHints
                {
                    IsAvailable = true,
                    IsPositionSafe = true,
                    CasterMobility = new CasterMobilityHints
                    {
                        Flags = CasterMobilityFlags.IsAvailable
                            | CasterMobilityFlags.HasActiveStationAnchor
                            | CasterMobilityFlags.CanStayInStationAnchor
                            | CasterMobilityFlags.HasStochasticPrior,
                        Regime = CasterMovementRegime.TurretHold,
                        StochasticMoveProb = 0.5f,
                        StochasticMoveDemandCvarGcds = 2.0f,
                        ExpectedInstantDemandMeanGcds = 1.0f,
                        StochasticStationDwellProb = 0.8f,
                    },
                });

            // Warmup JIT and caches, bind closed delegates and box CombatFrame once outside measured loop
            // (in production the host passes a reused ICombatFrame wrapper rather than re-boxing per call).
            ICombatFrame boxedFrame = frame;
            var gcdFn = blm.BindGcd(policy);
            var ogcdFn = blm.BindOgcd(policy);
            for (var i = 0; i < 64; i++)
            {
                blm.InvokeObserve(policy, boxedFrame);
                gcdFn(boxedFrame, null);
                ogcdFn(boxedFrame, null);
            }

            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 1_000; i++)
            {
                gcdFn(boxedFrame, null);
                ogcdFn(boxedFrame, null);
            }
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            Assert.Equal(0L, allocated);
        }
        finally
        {
            blm.ResetTuning();
        }
    }

    private static CombatFrame BuildFrame(
        BlackMageGauge gauge,
        uint mp,
        StatusSnapshot[] statuses,
        WorldHints worldHints,
        long? gcdDurationMs = 2_380,
        Func<ActionStateSnapshot, ActionStateSnapshot>? actionOverride = null)
    {
        var harness = new HeadlessCombatHarness { NowMs = 5_000 };
        harness.Player = new PlayerSnapshot(
            1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, mp, 10_000,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsDead: false, InCombat: true, CurrentTargetObjectId: DummyId)
        {
            HitboxRadiusYalms = 0.5f,
        };
        harness.CurrentTarget = new CurrentTargetSnapshot(DummyId);
        harness.Gauge = new(JobGaugeKind.BlackMage, 1, null) { BlackMage = gauge };
        harness.Encounter = new EncounterSnapshot(true, 5_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        harness.Entities.Clear();
        harness.Entities.Add(new EntitySnapshot(
            DummyId, 1, CombatEntityCategory.Hostile, new Vector3(0, 0, 10), 0.5f, 0f,
            false, false, null, null, true, true, false, true, 10_000_000, 10_000_000, 0, 0, null));
        harness.Entities.Add(new EntitySnapshot(
            AllyId, 2, CombatEntityCategory.Friendly, new Vector3(12, 0, 0), 0.5f, 0f,
            false, false, null, null, true, false, false, true, 100_000, 100_000, 10_000, 10_000, null));
        harness.Statuses.Clear();
        harness.Statuses.AddRange(statuses);
        harness.ConfigureActions(BlackMageActions.Catalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry).ToArray());

        CombatFrame captured = default;
        Assert.True(harness.Publish(frame => captured = frame));

        if (actionOverride is not null)
        {
            var arr = captured.ActionStates.ToArray();
            for (var i = 0; i < arr.Length; i++)
                arr[i] = actionOverride(arr[i]);
            captured = captured with { ActionStates = arr };
        }

        return captured with
        {
            WorldHints = worldHints,
            ExecutionWindow = new ExecutionWindow(
                GcdCycle: 1,
                GcdDurationMs: gcdDurationMs,
                GcdRemainingMs: 0,
                GcdQueueOpenMs: 500,
                AnimationLockRemainingMs: 0,
                EstimatedLatencyMs: 50,
                SafetyMarginMs: 100,
                WeaveLockBudgetMs: 600,
                WeavesThatFit: 2,
                AllowedWeaves: 2,
                ConfirmedWeaveCount: 0,
                SubmittedWeaveReservations: 0,
                SubmittedReservations: 0,
                RemainingWeaveCapacity: 2,
                CanSubmitGcd: true,
                OgcdQueueOpen: true,
                CanSubmitOgcd: true,
                SecondHalfOpen: false,
                ClosedForCycle: false),
        };
    }

    private static BlmReflectiveHandle LoadBlackMageReflective()
    {
        var path = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", PackageFolder, PackageAssembly);
        Assert.True(File.Exists(path), $"Built package assembly not found: {path}");
        var asm = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
        return new BlmReflectiveHandle(asm);
    }

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (IOException)
        {
        }
    }

    private sealed class BlmReflectiveHandle
    {
        private delegate ResolverResult ResolveFn(object policy, ICombatFrame frame, ICallbackContext? context);
        private readonly Assembly _asm;
        private readonly Type _policyType;
        private readonly Type _contextType;
        private readonly Type _trackerType;
        private readonly Type _commandsType;
        private readonly Type _tuningType;
        private readonly Type _gcdEvalModeType;
        private readonly MethodInfo _observeMethod;
        private readonly MethodInfo _gcdMethod;
        private readonly MethodInfo _ogcdMethod;
        private readonly MethodInfo _captureSnapshotMethod;
        private readonly MethodInfo _setValuesMethod;
        private readonly MethodInfo _resetTuningMethod;
        private readonly FieldInfo _activeTuningField;
        private readonly PropertyInfo _trackerProp;

        public double[] DefaultTuningValues { get; }

        public BlmReflectiveHandle(Assembly asm)
        {
            _asm = asm;
            _policyType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePolicy", throwOnError: true)!;
            _contextType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageContext", throwOnError: true)!;
            _trackerType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTracker", throwOnError: true)!;
            _commandsType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageCommands", throwOnError: true)!;
            _tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
            _gcdEvalModeType = typeof(BlackMagePackageEntryMarker).Assembly.GetType("AEAssist4.ACR.Common.GcdEvalMode")
                ?? Type.GetType("AEAssist4.ACR.Common.GcdEvalMode, AEAssist4.ACR.Common", throwOnError: true)!;

            _observeMethod = _policyType.GetMethod("Observe", BindingFlags.Public | BindingFlags.Instance)!;
            _gcdMethod = _policyType.GetMethod("Gcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _ogcdMethod = _policyType.GetMethod("Ogcd", [typeof(ICombatFrame), typeof(ICallbackContext)])!;
            _captureSnapshotMethod = _trackerType.GetMethod("CaptureSnapshot", BindingFlags.Public | BindingFlags.Instance)!;
            _setValuesMethod = _tuningType.GetMethod("SetValues", BindingFlags.Public | BindingFlags.Static)!;
            _resetTuningMethod = _tuningType.GetMethod("ResetToDefault", BindingFlags.Public | BindingFlags.Static)!;
            _activeTuningField = _tuningType.GetField("Active", BindingFlags.NonPublic | BindingFlags.Static)!;
            _trackerProp = _policyType.GetProperty("Tracker", BindingFlags.NonPublic | BindingFlags.Instance)!;
            DefaultTuningValues = (double[])_tuningType.GetField("DefaultValues", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!;

            // Pre-build open/closed delegates not possible on non-public target without boxing,
            // so zero-alloc test uses typed DynamicMethod-free delegate bound per policy instance.
        }

        public FrozenRotation CreateFrozenRotation()
        {
            var entryType = _asm.GetType("AEAssist.ACR.BlackMageAI.BlackMagePackageEntry", throwOnError: true)!;
            var pkg = (IRoutinePackage)Activator.CreateInstance(entryType)!;
            var info = Assert.Single(pkg.GetRotations());
            return pkg.CreateRotation(info.RotationId).Freeze();
        }

        public object CreatePolicy(ICombatTimeline? timeline = null) =>
            Activator.CreateInstance(_policyType, [timeline])!;

        public object GetTracker(object policy) => _trackerProp.GetValue(policy)!;

        public object CreateCommands(object tracker) => Activator.CreateInstance(_commandsType, [tracker])!;

        public object CaptureSnapshot(object tracker, ICombatFrame frame) =>
            _captureSnapshotMethod.Invoke(tracker, [frame])!;

        public void InvokeObserve(object policy, ICombatFrame frame) =>
            _observeMethod.Invoke(policy, [frame]);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindGcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_gcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public Func<ICombatFrame, ICallbackContext?, ResolverResult> BindOgcd(object policy) =>
            (Func<ICombatFrame, ICallbackContext?, ResolverResult>)_ogcdMethod.CreateDelegate(
                typeof(Func<ICombatFrame, ICallbackContext?, ResolverResult>), policy);

        public ResolverResult InvokeGcd(object policy, ICombatFrame frame) => BindGcd(policy)(frame, null);

        public ResolverResult InvokeOgcd(object policy, ICombatFrame frame) => BindOgcd(policy)(frame, null);

        public NamedCommandResult InvokeCommand(object commands, string methodName, ICombatFrame frame, INamedCommandContext ctx)
        {
            var method = _commandsType.GetMethod(methodName, BindingFlags.Public | BindingFlags.Instance)!;
            return (NamedCommandResult)method.Invoke(commands, [frame, ctx])!;
        }

        public void SetTuningValues(double[] values) => _setValuesMethod.Invoke(null, [values]);

        public void ResetTuning() => _resetTuningMethod.Invoke(null, null);

        public object GetActiveTuning() => _activeTuningField.GetValue(null)!;

        public object? GetProperty(object target, string name) =>
            target.GetType().GetProperty(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target);

        public bool GetBoolProp(object target, string name) => (bool)GetProperty(target, name)!;

        public int GetIntProp(object target, string name) => (int)GetProperty(target, name)!;

        public double GetDoubleField(object target, string name) =>
            (double)target.GetType().GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(target)!;

        public (bool LeyLinesActive, bool CircleOfPowerActive, bool HasLeyLinesHaste, int GcdMs) ReadContextFlags(
            object policy,
            CombatFrame frame,
            BlackMageGauge gauge,
            bool isOgcd)
        {
            var ctor = _contextType.GetConstructors(BindingFlags.Public | BindingFlags.Instance).Single();
            var timelineType = _policyType.Assembly.GetType("AEAssist4.ACR.Common.AcrTimelineView")
                ?? Type.GetType("AEAssist4.ACR.Common.AcrTimelineView, AEAssist4.ACR.Common", throwOnError: true)!;
            var snapshotType = _trackerType.Assembly.GetType("AEAssist.ACR.BlackMageAI.BlackMageTrackerSnapshot", throwOnError: true)!;
            var timeline = Activator.CreateInstance(timelineType)!;
            var snap = CaptureSnapshot(GetTracker(policy), frame);

            var dm = new System.Reflection.Emit.DynamicMethod(
                "ReadBlmContextFlags",
                typeof(void),
                [typeof(ICombatFrame), typeof(ICallbackContext), _policyType, timelineType, typeof(byte), typeof(BlackMageGauge), typeof(bool), snapshotType, typeof(bool[]), typeof(int[])],
                _contextType.Module,
                skipVisibility: true);
            var il = dm.GetILGenerator();
            var ctxLocal = il.DeclareLocal(_contextType);
            var gaugeLocal = il.DeclareLocal(typeof(BlackMageGauge));
            var snapLocal = il.DeclareLocal(snapshotType);
            var emptySnapLocal = il.DeclareLocal(typeof(EntitySnapshot?));
            var emptyIntLocal = il.DeclareLocal(typeof(int?));

            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 5);
            il.Emit(System.Reflection.Emit.OpCodes.Stloc, gaugeLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 7);
            il.Emit(System.Reflection.Emit.OpCodes.Stloc, snapLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, emptySnapLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Initobj, typeof(EntitySnapshot?));
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, emptyIntLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Initobj, typeof(int?));

            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, ctxLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 0); // frame
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 1); // resolverContext
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 2); // policy
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 3); // timeline
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 4); // level
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, gaugeLocal); // in gauge
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_0); // evalMode = Execute
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_0); // ignoreWorldMaxCastTime = false
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 6); // isOgcd
            il.Emit(System.Reflection.Emit.OpCodes.Ldloc, emptySnapLocal); // aimedAt
            il.Emit(System.Reflection.Emit.OpCodes.Ldloc, emptyIntLocal); // circleHits
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, snapLocal); // in trackerSnapshot
            il.Emit(System.Reflection.Emit.OpCodes.Call, ctor);

            // flags[0] = LeyLinesActive
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 8);
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_0);
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, ctxLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Call, _contextType.GetProperty("LeyLinesActive")!.GetGetMethod(true)!);
            il.Emit(System.Reflection.Emit.OpCodes.Stelem_I1);

            // flags[1] = CircleOfPowerActive
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 8);
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_1);
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, ctxLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Call, _contextType.GetProperty("CircleOfPowerActive")!.GetGetMethod(true)!);
            il.Emit(System.Reflection.Emit.OpCodes.Stelem_I1);

            // flags[2] = HasLeyLinesHaste
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 8);
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_2);
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, ctxLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Call, _contextType.GetProperty("HasLeyLinesHaste")!.GetGetMethod(true)!);
            il.Emit(System.Reflection.Emit.OpCodes.Stelem_I1);

            // ints[0] = GcdMs
            il.Emit(System.Reflection.Emit.OpCodes.Ldarg, 9);
            il.Emit(System.Reflection.Emit.OpCodes.Ldc_I4_0);
            il.Emit(System.Reflection.Emit.OpCodes.Ldloca, ctxLocal);
            il.Emit(System.Reflection.Emit.OpCodes.Call, _contextType.GetProperty("GcdMs")!.GetGetMethod(true)!);
            il.Emit(System.Reflection.Emit.OpCodes.Stelem_I4);

            il.Emit(System.Reflection.Emit.OpCodes.Ret);

            var flags = new bool[3];
            var ints = new int[1];
            dm.Invoke(null, [(ICombatFrame)frame, null, policy, timeline, (byte)100, gauge, isOgcd, snap, flags, ints]);
            return (flags[0], flags[1], flags[2], ints[0]);
        }
    }

    private sealed class BlackMagePackageEntryMarker
    {
    }

    private sealed class StaticTimeline(TimelineSchedule schedule) : ICombatTimeline
    {
        public TimelineSchedule? Current => schedule;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class FactRecordingLifecycleContext(Dictionary<string, SettingValue> facts) : ILifecycleContext
    {
        public long ExecutionEpoch => 1;
        public InvocationIdentity Invocation => default;
        public bool TryGetSetting(string key, out SettingValue value)
        {
            value = default;
            return false;
        }
        public bool TryGetValue(string name, out SettingValue value)
        {
            value = default;
            return false;
        }
        public void SetFact(string name, SettingValue value) => facts[name] = value;
        public bool TrySetFact(string name, SettingValue value)
        {
            facts[name] = value;
            return true;
        }
    }

    private sealed class HeadlessHotkeyInput : ICombatHotkeyInput
    {
        private static readonly HashSet<int> NoKeys = [];
        public HostInputState Capture(bool isPaused, bool inCombat) =>
            new(IsFocused: true, IsTyping: false, IsPaused: isPaused, InCombat: inCombat,
                PressedKeys: NoKeys, Control: false, Shift: false, Alt: false);
    }
}
