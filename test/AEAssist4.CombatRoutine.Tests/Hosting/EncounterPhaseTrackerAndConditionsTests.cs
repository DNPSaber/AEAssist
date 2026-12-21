using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Timeline.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 宿主运行时回归测试：覆盖 <see cref="EncounterPhaseTracker"/>（转移、边沿、SyncPoints 校准、自动 <c>done_&lt;phaseId&gt;</c> 已访问追踪、复位与零分配）、
/// 阶段恢复跳过过期机制、容量上限及 <see cref="AcrCapabilityExporter"/>。
/// </summary>
public sealed class EncounterPhaseTrackerAndConditionsTests
{
    [Fact]
    public void RetirementDetectsBossAfterManyMechanicActors()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("a", [
            new("a", null, null, [], [], [new("b", TimelinePhaseTrigger.TargetableChanged(false, entityDataId: 100))], []),
            new("b", null, null, [], [], [], []),
        ]));
        var h = new HeadlessCombatHarness { NowMs = 1000 };
        h.Entities.Clear();
        for (uint id = 1; id <= 160; id++)
            h.Entities.Add(Entity(id, 101, 100, 100));
        h.Entities.Add(Entity(161, 100, 1, 1000));
        Assert.Equal("a", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 100;
        h.Entities[^1] = h.Entities[^1] with { IsTargetable = false };
        Assert.Equal("b", TickTracker(tracker, h, true).PhaseId);
    }

    [Fact]
    public void RetirementRequiresBothSignalsFromOneInstanceAndRecoveryKeepsElapsedTime()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("boss",
        [
            new("boss", null, null, [], [], [new("gap", TimelinePhaseTrigger.All([
                TimelinePhaseTrigger.HpBelow(1, entityDataId: 100), TimelinePhaseTrigger.TargetableChanged(false, entityDataId: 100)]))], []),
            new("gap", null, null, [], [], [new("next", TimelinePhaseTrigger.AbilityCast(42)) { EntryOffsetMs = 7282 }], []),
            new("next", null, null, [], [], [new("end", TimelinePhaseTrigger.AbilityCast(42))], []),
            new("end", null, null, [], [], [], []),
        ]));
        var h = new HeadlessCombatHarness { NowMs = 1000 };
        h.Entities.Clear();
        h.Entities.Add(Entity(10, 100, 1, 1000));
        h.Entities.Add(Entity(11, 100, 800, 1000));
        Assert.Equal("boss", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 100;
        h.Entities[1] = h.Entities[1] with { IsTargetable = false };
        Assert.Equal("boss", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 100;
        h.Entities[0] = h.Entities[0] with { IsTargetable = false };
        Assert.Equal("gap", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 13000;
        h.Entities.Add(Entity(12, 200, 1000, 1000, isCasting: true, castActionId: 42));
        Assert.Equal(7282, TickTracker(tracker, h, true).PhaseElapsedMs);
        h.NowMs += 100;
        Assert.Equal(new TimelinePhaseState("next", 7382, 2), TickTracker(tracker, h, true));
    }

    [Fact]
    public void OnePolledCastCountsOnceEvenWithAnEventAndMultipleFrames()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("a", [
            new("a", null, null, [], [], [new("b", TimelinePhaseTrigger.AbilityCast(42, occurrence: 2))], []),
            new("b", null, null, [], [], [], []),
        ]));
        var h = new HeadlessCombatHarness { NowMs = 1000 };
        h.Entities.Clear();
        h.Entities.Add(Entity(10, 100, 500, 1000, isCasting: true, castActionId: 42));
        h.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 42, h.NowMs, 1, 1));
        Assert.Equal("a", TickTracker(tracker, h, true).PhaseId);
        h.Events.Clear();
        h.NowMs += 100;
        Assert.Equal("a", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 100;
        h.Entities[0] = Entity(10, 100, 500, 1000);
        Assert.Equal("a", TickTracker(tracker, h, true).PhaseId);
        h.NowMs += 100;
        h.Entities[0] = Entity(10, 100, 500, 1000, isCasting: true, castActionId: 42);
        Assert.Equal("b", TickTracker(tracker, h, true).PhaseId);
    }

    [Fact]
    public void PhaseTrackerTransitionsOnHpBelowAndPriorityOrder()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Opening",
                TimelinePhaseTrigger.Time(0),
                [],
                [],
                [
                    new TimelinePhaseTransition("p2-low", TimelinePhaseTrigger.HpBelow(70f, entityDataId: 100), Priority: 5),
                    new TimelinePhaseTransition("p2-high", TimelinePhaseTrigger.HpBelow(70f, entityDataId: 100), Priority: 10),
                ],
                []),
            new TimelinePhase("p2-low", "Low Priority", null, [], [], [], []),
            new TimelinePhase("p2-high", "High Priority", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, hp: 800, maxHp: 1000, isBoss: true));

        var s1 = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p1", s1.PhaseId);
        Assert.Equal(0, s1.TransitionCount);

        harness.NowMs = 3000;
        harness.Entities[0] = Entity(10, 100, hp: 650, maxHp: 1000, isBoss: true);
        var s2 = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p2-high", s2.PhaseId);
        Assert.Equal(0, s2.PhaseElapsedMs);
        Assert.Equal(1, s2.TransitionCount);

        harness.NowMs = 5500;
        var s3 = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p2-high", s3.PhaseId);
        Assert.Equal(2500, s3.PhaseElapsedMs);
    }

    [Fact]
    public void PhaseTrackerEvaluatesRandomBranchesWithAnyAllAndResetsOutOfCombatOrSessionChange()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition(
                        "p2-fire",
                        TimelinePhaseTrigger.All(
                        [
                            TimelinePhaseTrigger.AbilityCast(5001, entityDataId: 100),
                            TimelinePhaseTrigger.Any(
                            [
                                TimelinePhaseTrigger.HpBelow(80f, entityDataId: 100),
                                TimelinePhaseTrigger.Variable("branch", "fire"),
                            ]),
                        ]),
                        Priority: 1),
                    new TimelinePhaseTransition(
                        "p2-ice",
                        TimelinePhaseTrigger.ActorSpawn(nameId: 777),
                        Priority: 1),
                ],
                []),
            new TimelinePhase("p2-fire", "Fire", null, [], [], [], []),
            new TimelinePhase("p2-ice", "Ice", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, hp: 900, maxHp: 1000, isBoss: true, isCasting: true, castActionId: 5001));
        var vars = new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            ["branch"] = TimelineValue.FromUtf8String("fire"),
        };

        var s1 = TickTracker(tracker, harness, inCombat: true, vars);
        Assert.Equal("p2-fire", s1.PhaseId);
        Assert.Equal(1, s1.TransitionCount);

        // 脱战复位到初始阶段。
        var outCombat = TickTracker(tracker, harness, inCombat: false, vars);
        Assert.Equal("p1", outCombat.PhaseId);
        Assert.Equal(0, outCombat.TransitionCount);

        // 重新进战：第 1 帧记录已有实体，第 2 帧刷新小怪触发 ActorSpawn。
        harness.NowMs = 10_000;
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, hp: 900, maxHp: 1000, isBoss: true));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        harness.NowMs = 12_000;
        harness.Entities.Add(Entity(20, 200, hp: 500, maxHp: 500, bnpcNameId: 777));
        var spawned = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p2-ice", spawned.PhaseId);

        // 运行时会话变化必须复位回初始阶段。
        harness.RuntimeSessionId++;
        harness.NowMs = 13_000;
        harness.Entities.RemoveAt(1);
        var reset = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p1", reset.PhaseId);
        Assert.Equal(0, reset.TransitionCount);
    }

    [Fact]
    public void PhaseTrackerCalibratesPhaseElapsedViaSyncPointsWithinWindow()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Sync Test",
                null,
                [],
                [],
                [],
                [
                    new TimelinePhaseSyncPoint(
                        ExpectedOffsetMs: 20_000,
                        WindowBeforeMs: 3_000,
                        WindowAfterMs: 3_000,
                        Trigger: TimelinePhaseTrigger.ActionEffect(9001)),
                ]),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        Assert.Equal(0, TickTracker(tracker, harness, inCombat: true).PhaseElapsedMs);

        // 窗外触发不校准（elapsed = 10_000 < 17_000）。
        harness.NowMs = 11_000;
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 9001, 11_000, 1, 1));
        Assert.Equal(10_000, TickTracker(tracker, harness, inCombat: true).PhaseElapsedMs);

        // 窗内触发（elapsed = 18_500 ∈ [17_000, 23_000]）把相位时钟校准到 20_000。
        harness.Events.Clear();
        harness.NowMs = 19_500;
        harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 9001, 19_500, 1, 2));
        Assert.Equal(20_000, TickTracker(tracker, harness, inCombat: true).PhaseElapsedMs);

        // 下一帧继续在 20_000 基准上推进，且同一同步点不会重复触发。
        harness.Events.Clear();
        harness.NowMs = 21_000;
        Assert.Equal(21_500, TickTracker(tracker, harness, inCombat: true).PhaseElapsedMs);
    }

    [Fact]
    public void PhaseTrackerAutoTracksVisitedPhasesForUnorderedPoolAndHonorsExplicitOverride()
    {
        var graph = new TimelinePhaseGraph("hub",
        [
            new("hub", "Hub", null, [], [],
            [
                new("end", TimelinePhaseTrigger.All([
                    TimelinePhaseTrigger.Variable("done_garuda", "true"),
                    TimelinePhaseTrigger.Variable("done_ifrit", "true"),
                ]), Priority: 20),
                new("garuda", TimelinePhaseTrigger.AbilityCast(1001), Priority: 10),
                new("ifrit", TimelinePhaseTrigger.AbilityCast(1002), Priority: 10),
            ], [], reentrant: true),
            new("garuda", "Garuda", null, [], [], [new("hub", TimelinePhaseTrigger.Time(100))], []),
            new("ifrit", "Ifrit", null, [], [], [new("hub", TimelinePhaseTrigger.Time(100))], []),
            new("end", "End", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, 1000, 1000, isBoss: true));

        harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 1002, 1_000, 1, 1));
        Assert.Equal("ifrit", TickTracker(tracker, harness, inCombat: true).PhaseId);

        harness.Events.Clear();
        harness.NowMs += 150;
        Assert.Equal("hub", TickTracker(tracker, harness, inCombat: true).PhaseId);

        var explicitVars = new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            ["done_garuda"] = TimelineValue.FromBool(false),
        };
        harness.NowMs += 50;
        harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 1001, harness.NowMs, 1, 2));
        Assert.Equal("garuda", TickTracker(tracker, harness, inCombat: true, explicitVars).PhaseId);

        harness.Events.Clear();
        harness.NowMs += 150;
        Assert.Equal("hub", TickTracker(tracker, harness, inCombat: true, explicitVars).PhaseId);
        harness.NowMs += 50;
        Assert.Equal("end", TickTracker(tracker, harness, inCombat: true).PhaseId);

        Assert.Equal("hub", TickTracker(tracker, harness, inCombat: false).PhaseId);
        harness.NowMs += 100;
        Assert.Equal("hub", TickTracker(tracker, harness, inCombat: true).PhaseId);
    }

    [Fact]
    public void PhaseTrackerAllocatesZeroBytesInSteadyState()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Steady",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p2", TimelinePhaseTrigger.HpBelow(10f, entityDataId: 100), Priority: 1),
                    new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Variable("done_p2", "true"), Priority: 0),
                ],
                []),
            new TimelinePhase("p2", "End", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, hp: 900, maxHp: 1000, isBoss: true));
        harness.Party.Clear();
        harness.Party.Add(new PartyMemberSnapshot(1, 1, JobId.Bard, 100, 100, 100, 1000, 1000, false));
        harness.Statuses.Clear();
        harness.Statuses.Add(new StatusSnapshot(10, 555, 1, 5000, 1));

        for (var i = 0; i < 64; i++)
        {
            harness.NowMs += 16;
            Assert.True(harness.Publish(frame => _ = tracker.Tick(in frame)));
        }

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 5; round++)
        {
            long allocated = 0;
            Assert.True(harness.Publish(frame =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                for (var i = 0; i < 100; i++)
                    _ = tracker.Tick(in frame);
                allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            }));
            minAllocated = Math.Min(minAllocated, allocated);
        }

        Assert.Equal(0, minAllocated);
    }

    [Fact]
    public void PhaseTrackerRequiresObservedOccurrenceCountBeforeTransition()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Opening",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition(
                        "p2",
                        TimelinePhaseTrigger.AbilityCast(5001, entityDataId: 100, occurrence: 2),
                        Priority: 0),
                ],
                []),
            new TimelinePhase("p2", "Second", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var harness = new HeadlessCombatHarness { NowMs = 1000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, hp: 900, maxHp: 1000, isBoss: true));

        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 5001, harness.NowMs, 1, 1));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // 同一技能的第 1 次读条已计数但未达标，下一次读条才推进。
        harness.Events.Clear();
        harness.NowMs = 2500;
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        harness.Events.Clear();
        harness.NowMs = 4000;
        harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 5001, harness.NowMs, 1, 2));
        var transitioned = TickTracker(tracker, harness, inCombat: true);
        Assert.Equal("p2", transitioned.PhaseId);
        Assert.Equal(1, transitioned.TransitionCount);
    }

    [Fact]
    public void RecoverySkipsExpiredMitigationButStillCoversPendingImpact()
    {
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("a", [
            new("a", null, null, [], [], [new("b", TimelinePhaseTrigger.Time(1000)) { EntryOffsetMs = 7282 }], []),
            new("b", null, null, [], [
                new("expired", 2000, 10, null, 2000, 2000, TimelineEncounterEventKind.Raidwide,
                    TimelineDamageType.Magical, TimelineEventSeverity.High, "b"),
                new("pending", 6000, 11, null, 3000, 3000, TimelineEncounterEventKind.Raidwide,
                    TimelineDamageType.Magical, TimelineEventSeverity.High, "b"),
            ], [], []),
        ]));

        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace RecoveryScripts;

            public sealed class RecoveryScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("a", "b");
                    plan.OnMechanic("expired", windowMs: 2000).UseCommand("old");
                    plan.OnMechanic("pending", windowMs: 2000).UseCommand("current");
                }
            }
            """;

        using var temp = new TemporaryDirectory();
        var scriptPath = Path.Combine(temp.Path, "Recovery.cs");
        File.WriteAllText(scriptPath, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Recovery.cs", scriptPath, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));

        var owner = PackageSessionKey.Create("ai.bard");
        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["Recovery.cs"], extraction.Plan, compiled), owner));

        var harness = new HeadlessCombatHarness
        {
            NowMs = 1000,
            Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100)
        };
        Assert.True(harness.Publish(frame => interpreter.Tick(in frame)));
        harness.NowMs += 1000;
        Assert.True(harness.Publish(frame => interpreter.Tick(in frame)));
        var action = Assert.Single(interpreter.DrainDispatched().ToArray());
        Assert.Equal("current", Assert.IsType<NamedCommandInvocationAction>(action).Name);
    }

    [Fact]
    public void CapacityLimitsMatchRuntimeProfile()
    {
        Assert.Equal(1024, TimelineLimits.WatchCapacity);
        Assert.Equal(1024, TimelineLimits.ActionCapacity);
        Assert.Equal(256, TimelineLimits.StateCapacity);
        Assert.Equal(64, TimelineLimits.PendingConfirmCapacity);
    }

    [Fact]
    public void AcrCapabilityExporterExportsRotationAndJobSurface()
    {
        var info = new RotationInfo(new("ai.test"), "Test Rotation", "Author", [JobId.Bard]);
        var catalog = new ActionCatalog([
            new(new("heavy-shot"), AEAssist4.CombatRoutine.Contracts.ActionKind.Gcd, 97, ActionTargetCompatibility.Hostile, false),
            new(new("troubadour"), AEAssist4.CombatRoutine.Contracts.ActionKind.Ogcd, 7405, ActionTargetCompatibility.Self, false),
        ]);
        var ui = new RotationUi(
            [],
            [],
            [new("hotkey.kb", "kb", new HotkeyChord(0x41), new Binding(BindingKind.Command, "util.anti_kb"))],
            [new("custom.mut", "flag", SettingValue.FromBool(true))]);
        var rotation = Rotation.Create()
            .ActionCatalog(catalog)
            .Ui(ui)
            .Facts(new RotationFactDeclaration("burst.ready", RotationFactKind.Bool))
            .Command("mit.party.troubadour", static (_, _) => NamedCommandResult.Completed)
            .Command("util.anti_kb", static (_, _) => NamedCommandResult.Completed)
            .Resolver(ResolverLane.Gcd, "gcd", static (_, _) => ResolverResult.NoDecision);

        var manifest = AcrCapabilityExporter.FromRotation(info, rotation, JobCatalog.For(JobId.Bard));

        Assert.Equal("ai.test", manifest.AcrId);
        Assert.Equal(["heavy-shot", "troubadour"], manifest.ActionKeys);
        Assert.Equal(["aoe.off", "aoe.on", "burst.off", "burst.on", "custom.mut", "interrupt.off", "interrupt.on"], manifest.MutationKeys);
        Assert.Equal(["host.face.away", "host.potion", "host.sprint", "mit.party.troubadour", "util.anti_kb"], manifest.CommandNames);
        Assert.Equal(["hotkey.kb"], manifest.HotkeyKeys);
        Assert.Equal(["burst.ready"], manifest.FactNames);
        Assert.Equal(["ActiveSong", "CodaCount", "Repertoire", "SongRemainingMs", "SoulVoice"], manifest.JobGaugeFields);
    }

    [Fact]
    public void TrackerHandlesMoreThan256ActorsWithoutTruncation()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.TargetableChanged(false, entityDataId: 999))], []),
            new("p2", null, null, [], [], [], []),
        ]));

        var entities = new EntitySnapshot[301];
        for (var i = 0; i < 300; i++)
            entities[i] = Entity((ulong)(i + 1), 101, 100, 100);
        entities[300] = Entity(301, 999, 100, 100, isTargetable: true);

        var encounter = new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        var frame1 = new CombatFrame(
            new CombatFrameHeader(1_000, 1, 1),
            new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 100, 100, 10_000, 10_000),
            new CurrentTargetSnapshot(null),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            encounter,
            default,
            new CombatEventBatch(0, 1_000, new(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
            default,
            default,
            default);
        Assert.Equal("p1", tracker.Tick(in frame1).PhaseId);

        entities[300] = entities[300] with { IsTargetable = false };
        var frame2 = frame1 with
        {
            Header = new CombatFrameHeader(1_100, 1, 1),
            Entities = entities,
            Events = new CombatEventBatch(1_000, 1_100, new(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
        };
        Assert.Equal("p2", tracker.Tick(in frame2).PhaseId);
    }

    [Fact]
    public void AbilityCastFinishStageAndOccurrenceCountOnlyCastFinished()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [],
                [new("p2", TimelinePhaseTrigger.AbilityCast(4200, entityDataId: 100, occurrence: 2, stage: TimelineCastStage.Finish))],
                []),
            new("p2", null, null, [], [], [], []),
        ]));

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, 1000, 1000, isCasting: true, castActionId: 4200));
        harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 4200, 1_000, 1, 1));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        harness.NowMs = 2_000;
        harness.Entities[0] = Entity(10, 100, 1000, 1000);
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.CastFinished, 10, 4200, 2_000, 1, 2));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        harness.NowMs = 3_000;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.CastFinished, 10, 4200, 3_000, 1, 3));
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);
    }

    [Fact]
    public void StatusChangedMatchesEventsAndDiffFallbackWithoutDoubleCounting()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [],
                [new("p2", TimelinePhaseTrigger.StatusChanged(777, gained: true, minStacks: 2, entityDataId: 100, occurrence: 2))],
                []),
            new("p2", null, null, [], [],
                [new("p3", TimelinePhaseTrigger.StatusChanged(777, gained: false, entityDataId: 100))],
                []),
            new("p3", null, null, [], [], [], []),
        ]));

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, 1000, 1000));
        harness.Statuses.Clear();
        // Frame 1: both StatusApplied event AND StatusSnapshot present -> must deduplicate to count = 1.
        harness.Statuses.Add(new StatusSnapshot(10, 777, 10, 5_000, Stacks: 2));
        harness.Events.Add(new CombatEvent(CombatEventKind.StatusApplied, 10, 777, 1_000, 1, 1, TargetObjectId: 10, AuxiliaryValue: 2));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Frame 2: status drops, no event -> cleared via diff.
        harness.NowMs = 2_000;
        harness.Events.Clear();
        harness.Statuses.Clear();
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Frame 3: status returns at 1 stack (below minStacks=2).
        harness.NowMs = 3_000;
        harness.Statuses.Add(new StatusSnapshot(10, 777, 10, 5_000, Stacks: 1));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Frame 4: stack increases to 2 via diff fallback without event -> occurrence 2 reached -> p2!
        harness.NowMs = 4_000;
        harness.Statuses[0] = new StatusSnapshot(10, 777, 10, 5_000, Stacks: 2);
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Frame 5: status removed via diff fallback -> transitions to p3!
        harness.NowMs = 5_000;
        harness.Statuses.Clear();
        Assert.Equal("p3", TickTracker(tracker, harness, inCombat: true).PhaseId);
    }

    [Fact]
    public void ActorDespawnSupportsSingleAndAllClearedModes()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [],
                [new("p2", TimelinePhaseTrigger.ActorDespawn(entityDataId: 200, allCleared: false))],
                []),
            new("p2", null, null, [], [],
                [new("p3", TimelinePhaseTrigger.ActorDespawn(nameId: 888, allCleared: true))],
                []),
            new("p3", null, null, [], [], [], []),
        ]));

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, 1000, 1000, isBoss: true));
        harness.Entities.Add(Entity(21, 200, 500, 500, bnpcNameId: 888));
        harness.Entities.Add(Entity(22, 200, 500, 500, bnpcNameId: 888));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Kill first add -> allCleared=false transitions p1 -> p2; second add remains alive in p2.
        harness.NowMs = 2_000;
        harness.Entities[1] = harness.Entities[1] with { IsDead = true, CurrentHp = 0 };
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Still one alive add in p2 -> allCleared=true stays in p2.
        harness.NowMs = 3_000;
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Remove remaining add -> allCleared=true transitions p2 -> p3.
        harness.NowMs = 4_000;
        harness.Entities.RemoveAt(2);
        Assert.Equal("p3", TickTracker(tracker, harness, inCombat: true).PhaseId);
    }

    [Fact]
    public void MonitoringEventTriggersMatchWithOccurrenceAndEntityFilters()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [], [new("p2", TimelinePhaseTrigger.Headmarker(139, bnpcNameId: 9001, occurrence: 2))], []),
            new("p2", null, null, [], [], [new("p3", TimelinePhaseTrigger.Tether(84, active: false, entityDataId: 100, occurrence: 2))], []),
            new("p3", null, null, [], [], [new("p4", TimelinePhaseTrigger.MapEffect(12, 0x00020001u, occurrence: 2))], []),
            new("p4", null, null, [], [], [new("p5", TimelinePhaseTrigger.DirectorUpdate(0x40000001u, param1: 7, occurrence: 2))], []),
            new("p5", null, null, [], [], [new("p6", TimelinePhaseTrigger.ActionTimeline(456, entityDataId: 100, occurrence: 2))], []),
            new("p6", null, null, [], [], [new("p7", TimelinePhaseTrigger.VoiceLine(yellId: 12346))], []),
            new("p7", null, null, [], [], [new("p8", TimelinePhaseTrigger.VoiceLine(text: "Witness"))], []),
            new("p8", null, null, [], [], [], []),
        ]));

        var harness = new HeadlessCombatHarness { NowMs = 1_000 };
        harness.Entities.Clear();
        harness.Entities.Add(Entity(10, 100, 1000, 1000, isBoss: true, bnpcNameId: 9001));

        // Headmarker x2
        harness.Events.Add(new CombatEvent(CombatEventKind.Headmarker, 0, 139, 1_000, 1, 1, TargetObjectId: 10));
        Assert.Equal("p1", TickTracker(tracker, harness, inCombat: true).PhaseId);
        harness.NowMs += 100;
        harness.Events[0] = new CombatEvent(CombatEventKind.Headmarker, 0, 139, harness.NowMs, 1, 2, TargetObjectId: 10);
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // Tether broken x2 (ignores active=true Tether event)
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.Tether, 10, 84, harness.NowMs, 1, 3, TargetObjectId: 1));
        harness.Events.Add(new CombatEvent(CombatEventKind.TetherBroken, 10, 84, harness.NowMs, 1, 4, TargetObjectId: 1));
        Assert.Equal("p2", TickTracker(tracker, harness, inCombat: true).PhaseId);
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.TetherBroken, 10, 84, harness.NowMs, 1, 5, TargetObjectId: 1));
        Assert.Equal("p3", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // MapEffect x2
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.MapEffect, 0, 0x00020001u, harness.NowMs, 1, 6, AuxiliaryValue: 12));
        Assert.Equal("p3", TickTracker(tracker, harness, inCombat: true).PhaseId);
        harness.NowMs += 100;
        harness.Events[0] = new CombatEvent(CombatEventKind.MapEffect, 0, 0x00020001u, harness.NowMs, 1, 7, AuxiliaryValue: 12);
        Assert.Equal("p4", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // DirectorUpdate x2 (mismatched param1 ignored)
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.DirectorUpdate, 0, 0x40000001u, harness.NowMs, 1, 8, AuxiliaryValue: 9));
        harness.Events.Add(new CombatEvent(CombatEventKind.DirectorUpdate, 0, 0x40000001u, harness.NowMs, 1, 9, AuxiliaryValue: 7));
        Assert.Equal("p4", TickTracker(tracker, harness, inCombat: true).PhaseId);
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.DirectorUpdate, 0, 0x40000001u, harness.NowMs, 1, 10, AuxiliaryValue: 7));
        Assert.Equal("p5", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // ActionTimeline x2
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.PlayActionTimeline, 10, 456, harness.NowMs, 1, 11));
        Assert.Equal("p5", TickTracker(tracker, harness, inCombat: true).PhaseId);
        harness.NowMs += 100;
        harness.Events[0] = new CombatEvent(CombatEventKind.PlayActionTimeline, 10, 456, harness.NowMs, 1, 12);
        Assert.Equal("p6", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // VoiceLine via YellId
        harness.NowMs += 100;
        harness.Events.Clear();
        harness.Events.Add(new CombatEvent(CombatEventKind.NpcYell, 10, 12346, harness.NowMs, 1, 13));
        Assert.Equal("p7", TickTracker(tracker, harness, inCombat: true).PhaseId);

        // VoiceLine via NotifyVoiceLine text
        harness.NowMs += 100;
        harness.Events.Clear();
        tracker.NotifyVoiceLine("Witness my power!");
        Assert.Equal("p8", TickTracker(tracker, harness, inCombat: true).PhaseId);
    }

    [Fact]
    public void EncounterPhaseTrackerIgnoresPlayerActionEffectWhenTriggerOmitsEntityFilters()
    {
        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(new TimelinePhaseGraph("p1",
        [
            new("p1", null, null, [], [],
                [new("p2", TimelinePhaseTrigger.ActionEffect(3577, entityDataId: null, bnpcNameId: null, occurrence: 1))],
                []),
            new("p2", null, null, [], [], [], [])
        ]));

        const ulong playerId = 1UL;
        const ulong bossId = 77UL;
        var baseFrame = new CombatFrame(
            new CombatFrameHeader(1_000, 1, 1),
            new PlayerSnapshot(playerId, JobId.Bard, 100, default, 0f, 100, 100, 10_000, 10_000),
            new CurrentTargetSnapshot(bossId),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            new[] { Entity(bossId, 999, 100, 100) },
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            new EncounterSnapshot(true, 1_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            default,
            new CombatEventBatch(0, 1_000, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, playerId, 3577, 990, SourceOrdinal: 2, SourceSequence: 1) }),
            default,
            default,
            default);

        // 玩家自身的 ActionEffect 不得在未指定 EntityDataId/BnpcNameId 时误触发副本转阶段。
        Assert.Equal("p1", tracker.Tick(in baseFrame).PhaseId);

        // 敌对实体的同 ActionId ActionEffect 仍正常触发转阶段。
        var bossFrame = baseFrame with
        {
            Header = new CombatFrameHeader(1_100, 1, 1),
            Events = new CombatEventBatch(1_000, 1_100, new(EventLossKind.Complete, null),
                new[] { new CombatEvent(CombatEventKind.ActionEffect, bossId, 3577, 1_050, SourceOrdinal: 2, SourceSequence: 2) })
        };
        Assert.Equal("p2", tracker.Tick(in bossFrame).PhaseId);
    }

    private static TimelinePhaseState TickTracker(
        EncounterPhaseTracker tracker,
        HeadlessCombatHarness harness,
        bool inCombat,
        IReadOnlyDictionary<string, TimelineValue>? variables = null)
    {
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? 1_000 : 0, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        TimelinePhaseState result = default;
        Assert.True(harness.Publish(frame => result = tracker.Tick(in frame, variables)));
        return result;
    }

    private static EntitySnapshot Entity(
        ulong objectId,
        uint dataId,
        uint hp,
        uint maxHp,
        bool isBoss = false,
        bool isTargetable = true,
        bool isCasting = false,
        uint castActionId = 0,
        long castRemainingMs = 0,
        uint? bnpcNameId = null) =>
        new(objectId, dataId, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f,
            false, isCasting, isCasting ? castActionId : null, isCasting ? castRemainingMs : null,
            isTargetable, true, false, true, hp, maxHp, 0, 0, null)
        {
            IsBoss = isBoss,
            BattleNpcNameId = bnpcNameId,
        };
}
