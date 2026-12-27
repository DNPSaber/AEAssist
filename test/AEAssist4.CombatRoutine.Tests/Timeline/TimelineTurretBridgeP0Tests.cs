using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests.Timeline;

/// <summary>
/// P0 时间轴炮台桥接回归测试：验证 DI 无循环依赖、脚本缓冲校验与 TTL 截断、
/// 引导通道惰性过期/清阶段/熔断重置、熔断清理选敌覆盖、shape-v6 副作用识别与读条切目标推迟。
/// </summary>
public sealed class TimelineTurretBridgeP0Tests
{
    private const uint TestTerritoryId = 1238;

    [Fact]
    public void HostDiResolvesTimelineAndMechanicsServicesWithoutCircularDependency()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(new Configuration { Probe = new ProbeSettings { Enabled = false } });

        using var provider = services.BuildServiceProvider();

        var guidance = provider.GetRequiredService<ITimelineTurretGuidanceChannel>();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var coordinator = provider.GetRequiredService<TimelineSessionCoordinator>();

        Assert.IsType<TimelineTurretGuidanceChannel>(guidance);
        Assert.NotNull(routine);
        Assert.NotNull(mechanics);
        Assert.NotNull(coordinator);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void TimelineScriptHostBuffersValidatesClampsAndClearsAllFiveGuidanceCalls()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TurretBridgeHostTests;

            public sealed class GuidanceScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    var step = frame.Encounter.CombatElapsedMs;
                    if (step == 0)
                    {
                        context.SetTurretPrePosition(10f, -4f, toleranceYalms: 2.0f, maxDetourYalms: 5.0f, ttlMs: 999_999, phaseBound: true);
                        context.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay, ttlMs: 999_999, phaseBound: true);
                        context.SetPreferredAmAllies(PartyPositionMask.H1 | PartyPositionMask.H2, preferClosestInMask: false, ttlMs: 999_999, phaseBound: false);
                        context.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 20f, phaseBound: true);
                    }
                    else if (step == 100)
                    {
                        // Invalid values must be dropped without overwriting previously buffered valid values.
                        context.SetTurretPrePosition(float.NaN, 0f, toleranceYalms: 1.0f, maxDetourYalms: 0f, ttlMs: 5000);
                        context.SetTurretPrePosition(1f, 2f, toleranceYalms: -1.0f, maxDetourYalms: 0f, ttlMs: 5000);
                        context.SetTurretPrePosition(1f, 2f, toleranceYalms: 1.0f, maxDetourYalms: -0.5f, ttlMs: 5000);
                        context.SetTurretHoldPolicy((TimelineTurretHoldMode)255, ttlMs: 5000);
                        context.SetTurretHoldPolicy(TimelineTurretHoldMode.ImmediateMove, ttlMs: 0);
                        context.SetPreferredAmAllies(PartyPositionMask.MT, ttlMs: -10);
                        context.SetTargetSwitchPolicy((TimelineTargetSwitchPolicy)255, maxRangeYalms: 10f);
                        context.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: -5f);
                        context.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: float.PositiveInfinity);
                    }
                    else if (step == 200)
                    {
                        context.ClearTurretPrePosition();
                    }
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileScript(source, schedule, out var plan);
        using var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule,
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal));
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("turret-host-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        // Frame 0: valid calls buffered and TTLs clamped to 60_000ms.
        interpreter.Tick(MakeFrame(1000, inCombat: true, combatElapsedMs: 0), null, host);
        Assert.True(host.PendingTurretPrePosSet);
        Assert.False(host.PendingTurretPrePosClear);
        Assert.Equal(10f, host.PendingTurretPrePosX);
        Assert.Equal(-4f, host.PendingTurretPrePosZ);
        Assert.Equal(2.0f, host.PendingTurretPrePosTolerance);
        Assert.Equal(5.0f, host.PendingTurretPrePosMaxDetour);
        Assert.Equal(60_000L, host.PendingTurretPrePosTtlMs);
        Assert.True(host.PendingTurretPrePosPhaseBound);
        Assert.Equal(TimelineTurretHoldMode.PreferStay, host.PendingTurretHoldMode);
        Assert.Equal(60_000L, host.PendingTurretHoldTtlMs);
        Assert.True(host.PendingTurretHoldPhaseBound);
        Assert.Equal(PartyPositionMask.H1 | PartyPositionMask.H2, host.PendingAmPreferredMask);
        Assert.False(host.PendingAmPreferClosest);
        Assert.Equal(60_000L, host.PendingAmPreferredTtlMs);
        Assert.False(host.PendingAmPreferredPhaseBound);
        Assert.Equal(TimelineTargetSwitchPolicy.LazyTurret, host.PendingTargetSwitchPolicy);
        Assert.Equal(20f, host.PendingTargetSwitchMaxRangeYalms);
        Assert.True(host.PendingTargetSwitchPhaseBound);

        // Frame 100: invalid calls rejected without clobbering existing slots.
        interpreter.Tick(MakeFrame(1100, inCombat: true, combatElapsedMs: 100), null, host);
        Assert.True(host.PendingTurretPrePosSet);
        Assert.Equal(10f, host.PendingTurretPrePosX);
        Assert.Equal(TimelineTurretHoldMode.PreferStay, host.PendingTurretHoldMode);
        Assert.Equal(PartyPositionMask.H1 | PartyPositionMask.H2, host.PendingAmPreferredMask);
        Assert.Equal(TimelineTargetSwitchPolicy.LazyTurret, host.PendingTargetSwitchPolicy);
        Assert.Equal(20f, host.PendingTargetSwitchMaxRangeYalms);

        // Frame 200: ClearTurretPrePosition flips clear flag and resets pre-pos fields.
        interpreter.Tick(MakeFrame(1200, inCombat: true, combatElapsedMs: 200), null, host);
        Assert.False(host.PendingTurretPrePosSet);
        Assert.True(host.PendingTurretPrePosClear);
        Assert.Equal(0L, host.PendingTurretPrePosTtlMs);

        // ClearBufferedOutputs resets all pending slots cleanly.
        host.ClearBufferedOutputs();
        Assert.False(host.PendingTurretPrePosSet);
        Assert.False(host.PendingTurretPrePosClear);
        Assert.Equal(0f, host.PendingTurretPrePosX);
        Assert.Equal(0f, host.PendingTurretPrePosZ);
        Assert.Equal(0f, host.PendingTurretPrePosTolerance);
        Assert.Equal(0f, host.PendingTurretPrePosMaxDetour);
        Assert.Equal(0L, host.PendingTurretPrePosTtlMs);
        Assert.False(host.PendingTurretPrePosPhaseBound);
        Assert.Null(host.PendingTurretHoldMode);
        Assert.Equal(0L, host.PendingTurretHoldTtlMs);
        Assert.False(host.PendingTurretHoldPhaseBound);
        Assert.Null(host.PendingAmPreferredMask);
        Assert.Equal(0L, host.PendingAmPreferredTtlMs);
        Assert.False(host.PendingAmPreferredPhaseBound);
        Assert.Null(host.PendingTargetSwitchPolicy);
        Assert.Equal(0f, host.PendingTargetSwitchMaxRangeYalms);
        Assert.False(host.PendingTargetSwitchPhaseBound);
    }

    [Fact]
    public void GuidanceChannelHandlesLazyTtlExpiryPhaseClearAndCircuitBreakerReset()
    {
        var channel = new TimelineTurretGuidanceChannel();

        channel.SetPrePosition(new TurretPrePositionHint(true, new Vector3(1f, 0f, 2f), 1.5f, 3f, PhaseBound: true, ExpiresAtMs: 2000, EntryTransitionCount: 1), nowMs: 1000, runGeneration: 7);
        channel.SetHoldPolicy(new TurretHoldPolicyHint(TimelineTurretHoldMode.PreferStay, PhaseBound: false, ExpiresAtMs: 3000, EntryTransitionCount: 1), nowMs: 1000, runGeneration: 7);
        channel.SetPreferredAmAllies(new PreferredAmAlliesHint(PartyPositionMask.H1, PreferClosestInMask: true, PhaseBound: true, ExpiresAtMs: 1500, EntryTransitionCount: 1), nowMs: 1000, runGeneration: 7);

        Assert.Equal(1000L, channel.LastWrittenAtMs);
        Assert.Equal(7L, channel.RunGeneration);
        Assert.False(channel.ClearedByCircuitBreaker);

        // Before expiry: all hints visible.
        Assert.True(channel.TryGetPrePosition(1200, out _));
        Assert.True(channel.TryGetHoldPolicy(1200, out _));
        Assert.True(channel.TryGetPreferredAmAllies(1200, out _));

        // Lazy TTL expiry at 1500ms evicts AM hint while others stay active.
        Assert.False(channel.TryGetPreferredAmAllies(1500, out _));
        Assert.True(channel.TryGetPrePosition(1500, out _));
        Assert.True(channel.TryGetHoldPolicy(1500, out _));

        // ClearPhaseBound removes phase-bound pre-position and keeps non-phase-bound hold policy.
        channel.ClearPhaseBound();
        Assert.False(channel.TryGetPrePosition(1600, out _));
        Assert.True(channel.TryGetHoldPolicy(1600, out _));

        // ClearAll(clearedByCircuitBreaker: true) clears everything and flags trip.
        channel.ClearAll(clearedByCircuitBreaker: true);
        Assert.True(channel.ClearedByCircuitBreaker);
        Assert.False(channel.TryGetHoldPolicy(1600, out _));
        Assert.Equal(long.MinValue, channel.LastWrittenAtMs);
        Assert.Equal(0L, channel.RunGeneration);

        // Subsequent setter clears ClearedByCircuitBreaker and records fresh metadata.
        channel.SetHoldPolicy(new TurretHoldPolicyHint(TimelineTurretHoldMode.ImmediateMove, PhaseBound: false, ExpiresAtMs: 5000, EntryTransitionCount: 2), nowMs: 2000, runGeneration: 8);
        Assert.False(channel.ClearedByCircuitBreaker);
        Assert.Equal(2000L, channel.LastWrittenAtMs);
        Assert.Equal(8L, channel.RunGeneration);
        Assert.True(channel.TryGetHoldPolicy(2100, out var restored));
        Assert.Equal(TimelineTurretHoldMode.ImmediateMove, restored.Mode);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void CircuitBreakerTripClearsTurretGuidanceChannelAndTargetSelectorOverrides()
    {
        using var dir = new TempDir();
        var timelinesRoot = TimelinePackTestFixture.TimelineRoot(dir.Path);
        var encDir = Path.Combine(timelinesRoot, "encounters", "default");
        var jobDir = Path.Combine(timelinesRoot, "jobs", TestTerritoryId.ToString(), "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(encDir);
        Directory.CreateDirectory(scriptsDir);

        const string encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "trip-test",
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [ { "id": "p1", "name": "P1" } ]
                }
              }
            }
            """;
        var encounterPath = Path.Combine(encDir, "trip-test.encounter.json");
        File.WriteAllText(encounterPath, encounterJson);
        using var encDoc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encounterPath));

        File.WriteAllText(Path.Combine(scriptsDir, "TripScript.cs"), """
            using System;
            using AEAssist4.CombatRoutine.Contracts;

            namespace TripRegressionScripts;

            public sealed class TripScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    if (frame.Encounter.CombatElapsedMs < 200)
                    {
                        context.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay, ttlMs: 30_000, phaseBound: false);
                        context.SetTurretPrePosition(5f, 6f, toleranceYalms: 1.5f, maxDetourYalms: 4f, ttlMs: 30_000, phaseBound: false);
                        context.SetPreferredAmAllies(PartyPositionMask.H1, preferClosestInMask: true, ttlMs: 30_000, phaseBound: false);
                        context.SuspendAutoTarget(phaseBound: false);
                        context.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 20f, phaseBound: false);
                        return;
                    }

                    throw new InvalidOperationException("Simulated script fault for TL-2.");
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "trip-test.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "trip-test",
              "encounterHash": "{{hash}}",
              "scripts": [ "scripts/TripScript.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(dir.Path);

        var config = new Configuration();
        config.TargetSelector.Enabled = true;
        var memTarget = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) => true,
            nameof(IMemApiTarget.TrySetMechanicTarget) => true,
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var selector = new TargetSelectorService(config, memTarget, []);
        var guidance = new TimelineTurretGuidanceChannel();
        var rotation = CreateBardRotation();

        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(),
            CombatRoutineServiceStubs.PluginInterface(),
            configuration: config,
            targetSelector: selector,
            turretGuidance: guidance,
            pathLayout: TimelinePackTestFixture.CreateLayout(dir.Path));

        var interpreter = new TimelineInterpreter();
        var dispatcher = new CapturingDispatcher();
        var enemy = MakeEnemy(10, dataId: 17827, x: 6f, hp: 1000, maxHp: 5000);
        var enemyList = new EnemyListSnapshot(Availability.Available, new EnemyListEntry[] { new(10, 100) });

        // Frame 1: script populates guidance channel and suspends auto-targeting.
        var f1 = MakeFrame(1000, inCombat: true, combatElapsedMs: 0, entities: [enemy]) with { EnemyList = enemyList };
        coordinator.Tick(f1, rotation, interpreter, dispatcher);
        Assert.Equal(TimelineScriptRuntimeState.Active, coordinator.GetStatus().ScriptState);
        Assert.True(guidance.TryGetHoldPolicy(1000, out _));
        Assert.True(guidance.TryGetPrePosition(1000, out _));
        Assert.True(guidance.TryGetPreferredAmAllies(1000, out _));
        Assert.False(selector.TrySelectTarget(f1, out _)); // Suspended by script override

        // Frames 2-4: script throws MaxConsecutiveExceptions (3) times -> circuit breaker trips and clears guidance + target overrides.
        CombatRoutine.Contracts.CombatFrame fLast = f1;
        for (var i = 0; i < TimelineScriptHost.MaxConsecutiveExceptions; i++)
        {
            fLast = MakeFrame(1500 + (i * 100L), inCombat: true, combatElapsedMs: 300 + (i * 100L), entities: [enemy]) with { EnemyList = enemyList };
            coordinator.Tick(fLast, rotation, interpreter, dispatcher);
        }
        Assert.Equal(TimelineScriptRuntimeState.Tripped, coordinator.GetStatus().ScriptState);
        Assert.True(guidance.ClearedByCircuitBreaker);
        Assert.False(guidance.TryGetHoldPolicy(1700, out _));
        Assert.False(guidance.TryGetPrePosition(1700, out _));
        Assert.False(guidance.TryGetPreferredAmAllies(1700, out _));

        // Auto-target override cleared: selector picks the valid hostile immediately.
        Assert.True(selector.TrySelectTarget(fLast, out var selected));
        Assert.Equal(10UL, selected);
    }

    [Fact]
    [Trait("suite", "slow")]
    public void TimelineScriptShapeAnalyzerUsesShapeV6AndRecognizesAllFiveMethodsAsSideEffects()
    {
        Assert.Equal("shape-v6", TimelineScriptShapeAnalyzer.ShapeRuleVersion);

        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace ShapeV5SideEffectTests;

            public sealed class SideEffectScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareFlag("f_pre", false);
                    plan.DeclareFlag("f_clr", false);
                    plan.DeclareFlag("f_hold", false);
                    plan.DeclareFlag("f_am", false);
                    plan.DeclareFlag("f_sw", false);
                    plan.OnPhaseFrame("p1").Run(OnPrePos);
                    plan.OnPhaseFrame("p1").Run(OnClearPrePos);
                    plan.OnPhaseFrame("p1").Run(OnHold);
                    plan.OnPhaseFrame("p1").Run(OnAm);
                    plan.OnPhaseFrame("p1").Run(OnSwitch);
                }

                private static void OnPrePos(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.SetTurretPrePosition(1f, 2f);
                    if (context.GetFlag("f_pre")) return;
                    context.SetFlag("f_pre", true);
                }

                private static void OnClearPrePos(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.ClearTurretPrePosition();
                    if (context.GetFlag("f_clr")) return;
                    context.SetFlag("f_clr", true);
                }

                private static void OnHold(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.SetTurretHoldPolicy(TimelineTurretHoldMode.PreferStay);
                    if (context.GetFlag("f_hold")) return;
                    context.SetFlag("f_hold", true);
                }

                private static void OnAm(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.SetPreferredAmAllies(PartyPositionMask.H1);
                    if (context.GetFlag("f_am")) return;
                    context.SetFlag("f_am", true);
                }

                private static void OnSwitch(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.SetTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd);
                    if (context.GetFlag("f_sw")) return;
                    context.SetFlag("f_sw", true);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileScript(source, schedule, out _);

        Assert.Equal(5, compiled.StaticMetadata.Handlers.Count);
        foreach (var handler in compiled.StaticMetadata.Handlers)
        {
            Assert.NotNull(handler.Effects.OnceGuardFlags);
            Assert.Empty(handler.Effects.OnceGuardFlags!);
        }
    }

    [Fact]
    public void TargetSelectorDefersHardSwitchWhileCastingUnderWaitCastEndAndLazyTurret()
    {
        var config = new Configuration();
        config.TargetSelector.Enabled = true;
        var memTarget = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) => true,
            nameof(IMemApiTarget.TrySetMechanicTarget) => true,
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        var enemyA = MakeEnemy(10, dataId: 17827, x: 5f, hp: 5000, maxHp: 5000);
        var enemyB = MakeEnemy(20, dataId: 17829, x: 10f, hp: 5000, maxHp: 5000);
        var enemyList = new EnemyListSnapshot(Availability.Available, new EnemyListEntry[] { new(10, 100), new(20, 100) });
        var schedule = new TimelineSchedule(
            60_000, [], [],
            [
                new TimelineTarget("add", 17827, TimelineTargetRole.Aoe, 0, null, []),
                new TimelineTarget("boss", 17829, TimelineTargetRole.Focus, 0, null, []),
            ],
            []);

        CombatFrame BuildFrame(long atMs, bool isCasting) =>
            MakeFrame(atMs, inCombat: true, entities: [enemyA, enemyB], currentTarget: 10, isCasting: isCasting) with
            {
                EnemyList = enemyList
            };

        // Default preserves immediate switch even while casting.
        var defaultSelector = new TargetSelectorService(config, memTarget, []);
        defaultSelector.SetTimelineSchedule(schedule);
        Assert.True(defaultSelector.TrySelectTarget(BuildFrame(1000, isCasting: true), out var pickedDefault));
        Assert.Equal(20UL, pickedDefault);

        // WaitCastEnd defers switch while casting, then switches immediately when cast finishes.
        var waitSelector = new TargetSelectorService(config, memTarget, []);
        waitSelector.SetTimelineSchedule(schedule);
        waitSelector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.WaitCastEnd, maxRangeYalms: 0f, phaseBound: true);
        Assert.False(waitSelector.TrySelectTarget(BuildFrame(1000, isCasting: true), out _));
        Assert.True(waitSelector.TrySelectTarget(BuildFrame(1016, isCasting: false), out var pickedWait));
        Assert.Equal(20UL, pickedWait);

        // LazyTurret defers while casting and stays on valid target within maxRange even after cast ends.
        var lazySelector = new TargetSelectorService(config, memTarget, []);
        lazySelector.SetTimelineSchedule(schedule);
        lazySelector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 12f, phaseBound: true);
        Assert.False(lazySelector.TrySelectTarget(BuildFrame(1000, isCasting: true), out _));
        Assert.False(lazySelector.TrySelectTarget(BuildFrame(1500, isCasting: false), out _));

        // When current target moves beyond maxRangeYalms, LazyTurret allows switching to the Focus target.
        lazySelector.SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy.LazyTurret, maxRangeYalms: 3f, phaseBound: true);
        Assert.True(lazySelector.TrySelectTarget(BuildFrame(2000, isCasting: false), out var pickedLazy));
        Assert.Equal(20UL, pickedLazy);
    }

    [Fact]
    public void SoftPrePositionIsSkippedWhileInsideActiveLeyLines()
    {
        var dutiesDir = FindDutiesDirectory();
        var config = new Configuration();
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.CustomDutiesDirectory = dutiesDir;
        config.Mechanics.AsyncSolverEnabled = false;

        var cacheDir = Path.Combine(Path.GetTempPath(), "ae4-turret-p0-cache-" + Guid.NewGuid().ToString("N"));
        try
        {
            var clock = new ZeroComputeClock();
            using var host = new EncounterHost(config, computeClock: clock, scriptCacheDirectoryOverride: cacheDir);
            var guidance = new TimelineTurretGuidanceChannel();
            using var coordinator = new MechanicsCoordinator(
                config,
                host,
                new AutoHazardSensor(data: new MockMemApiData()),
                new MechanicsSolveDispatcher(config, clock),
                new MechanicsWorldHintsChannel(),
                new MechanicsUnplannedHitTracker(),
                guidance);

            var anchor = new Vector3(100f, 0f, 106f);
            guidance.SetPrePosition(
                new TurretPrePositionHint(
                    Active: true,
                    AnchorYalms: anchor,
                    ToleranceYalms: 1.5f,
                    MaxDetourYalms: 0f,
                    PhaseBound: true,
                    ExpiresAtMs: 60_000L,
                    EntryTransitionCount: 1),
                nowMs: 1_000L,
                runGeneration: 1L);

            var leyLinesEntity = new EntitySnapshot
            {
                ObjectId = 500,
                DataId = 0x179u,
                Category = CombatEntityCategory.Friendly,
                PositionYalms = new Vector3(100f, 0f, 100f),
                OwnerObjectId = 1UL,
                IsHostile = false,
                IsTargetable = false,
                InCombat = true,
                IsDead = false,
                IsBoss = false
            };
            var leyLinesStatus = new StatusSnapshot(TargetObjectId: 1UL, StatusId: 737u, SourceObjectId: 1UL, RemainingMs: 20_000L, Stacks: 1);

            // Inside active Ley Lines: soft script PrePosition must not pull the caster away.
            var insideFrame = MakeFrame(atMs: 2_000L, inCombat: true, combatElapsedMs: 1_000L, entities: [leyLinesEntity]) with
            {
                Player = MakeFrame(atMs: 2_000L, inCombat: true).Player with { PositionYalms = new Vector3(100f, 0f, 100f) },
                Statuses = new[] { leyLinesStatus }
            };
            coordinator.OnCombatFrame(in insideFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.False(coordinator.LatestMicroRequest.IsActive);

            // Outside active Ley Lines (status absent): the same soft PrePosition hint is allowed to pull.
            var outsideFrame = MakeFrame(atMs: 2_100L, inCombat: true, combatElapsedMs: 1_100L) with
            {
                Player = MakeFrame(atMs: 2_100L, inCombat: true).Player with { PositionYalms = new Vector3(100f, 0f, 100f) }
            };
            coordinator.OnCombatFrame(in outsideFrame, isCombatPaused: false, isCombatStopped: false);
            Assert.True(coordinator.LatestMicroRequest.IsActive);
            Assert.True(Vector3.Distance(anchor, coordinator.LatestMicroRequest.TargetPoint3D) <= 1.55f);
        }
        finally
        {
            try
            {
                if (Directory.Exists(cacheDir))
                    Directory.Delete(cacheDir, recursive: true);
            }
            catch
            {
                // 忽略临时脚本缓存目录清理时的延迟释放。
            }
        }
    }

    private static string FindDutiesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Path.Combine(Assert.IsType<DirectoryInfo>(dir).FullName, "data", "packs", "_official", "duties");
    }

    private sealed class ZeroComputeClock : AEAssist4.Mechanics.IComputeClock
    {
        public long ElapsedMicroseconds => 0L;
    }

    private static CompiledTimelineScript CompileScript(
        string source,
        TimelineSchedule schedule,
        out TimelineCompiledJobPlan plan)
    {
        using var dir = new TempDir();
        var scriptPath = Path.Combine(dir.Path, "TurretBridgeScript.cs");
        File.WriteAllText(scriptPath, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("TurretBridgeScript.cs", scriptPath, source)],
            Path.Combine(dir.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.NotNull(compile.Compiled);
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics.Select(d => d.Message)));
        Assert.NotNull(extraction.Plan);
        plan = extraction.Plan!;
        return compile.Compiled!;
    }

    private static LoadedRotation CreateBardRotation()
    {
        var identity = new RotationIdentity(new("test.bard"), new("bard"));
        var host = new MinimalBardHost();
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        return new LoadedRotation("bard", "bard.dll", host, ui, identity, host.SessionKey);
    }

    private sealed class MinimalBardHost : IRotationCallbackHost
    {
        public string Name => "bard";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands => [];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("turret-trip-test");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private static EntitySnapshot MakeEnemy(ulong id, uint dataId, float x, uint hp, uint maxHp) =>
        new(id, dataId, CombatEntityCategory.Hostile, new Vector3(x, 0f, 0f), 1f, 0f, null, false, null, null, true, true, false, true, hp, maxHp, null, null, null);

    private static CombatRoutine.Contracts.CombatFrame MakeFrame(
        long atMs,
        bool inCombat,
        long combatElapsedMs = 0,
        EntitySnapshot[]? entities = null,
        ulong? currentTarget = null,
        bool isCasting = false)
    {
        var encounter = new EncounterSnapshot(
            inCombat,
            inCombat ? combatElapsedMs : null,
            null,
            TestTerritoryId,
            1,
            DutyState.InProgress,
            1,
            false,
            true,
            false,
            100)
        {
            IsDutyStarted = true,
            IsHighEndDuty = true,
        };
        var eventBatch = new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty);
        return new CombatRoutine.Contracts.CombatFrame(
            new CombatFrameHeader(atMs, TestTerritoryId, 1),
            new PlayerSnapshot(1, JobId.BlackMage, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, IsDead: false, InCombat: inCombat)
            {
                Role = JobRole.MagicDps,
                CurrentTargetObjectId = currentTarget,
                IsCasting = isCasting,
            },
            new CurrentTargetSnapshot(currentTarget),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities ?? ReadOnlyMemory<EntitySnapshot>.Empty,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            encounter,
            default,
            eventBatch,
            default,
            default,
            default);
    }

    private sealed class CapturingDispatcher : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => new(BindingDispatchOutcome.Accepted);

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
            => new(BindingDispatchOutcome.Accepted);
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "ae4-turret-p0-" + Guid.NewGuid().ToString("N"));

        public TempDir() => Directory.CreateDirectory(Path);

        public void Dispose()
        {
            try
            {
                if (Directory.Exists(Path))
                    Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }
}
