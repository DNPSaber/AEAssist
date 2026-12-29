using System.Numerics;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Scripting;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Timeline;

/// <summary>
/// 副本时间轴与职业时间轴机制遥测（<c>enc.*</c> / <c>job.*</c>）端到端测试：
/// 覆盖阶段入场/多触发边迁移/同步点/计数/复位、副本感知变量/监听/日志/熔断、
/// 职业 7 类监听触发与过期/确认租约与 64 上限/爆发与打断边沿/加载与异步编译生命周期。
/// </summary>
[Collection(CombatLogCollection.Name)]
public sealed class TimelineCombatLogTests : IDisposable
{
    private const uint TestTerritoryId = 1;
    private readonly string _tempDir;
    private readonly HeadlessCombatHarness _harness = new();
    private long _frameSeq;

    public TimelineCombatLogTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "ae4-timeline-combatlog-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        CombatLog.ClearCurrent();
    }

    public void Dispose()
    {
        CombatLog.ClearCurrent();
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [Fact]
    public void EncounterPhaseTelemetryEmitsEnterCountTransitionSyncAndResetWithAccuratePhaseAndPt()
    {
        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        var startInfo = CreateStartInfo(TestTerritoryId, "BRD", clock.ElapsedMs);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;

        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase(
                "p1",
                "Phase 1",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p2", TimelinePhaseTrigger.AbilityCast(1001u, occurrence: 2)),
                ],
                [])
            {
                ExpectedDurationMs = 10_000,
            },
            new TimelinePhase(
                "p2",
                "Phase 2",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p3", TimelinePhaseTrigger.Time(6_000)) { EntryOffsetMs = 1_000 },
                ],
                [
                    new TimelinePhaseSyncPoint(5_000, 1_000, 1_000, TimelinePhaseTrigger.AbilityCast(2002u)),
                ]),
            new TimelinePhase(
                "p3",
                "Phase 3",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p4", TimelinePhaseTrigger.Variable("route", "north")),
                ],
                []),
            new TimelinePhase(
                "p4",
                "Phase 4",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p5", TimelinePhaseTrigger.Headmarker(55u)),
                ],
                []),
            new TimelinePhase(
                "p5",
                "Phase 5",
                null,
                [],
                [],
                [
                    new TimelinePhaseTransition("p5", TimelinePhaseTrigger.MapEffect(3, 0x00020001u)),
                ],
                [],
                reentrant: true),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);
        var vars = new Dictionary<string, TimelineValue>(StringComparer.Ordinal)
        {
            ["route"] = TimelineValue.FromUtf8String("none"),
        };

        // 1. Initial combat entry -> p1 (pt=0)
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 0, vars);
        Assert.Equal("p1", tracker.CurrentState.PhaseId);

        // 2. First AbilityCast(1001) -> enc.phase.count (1/2)
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 1001u, clock.ElapsedMs + 500, 1, 1));
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 500, vars, advanceMs: 500);
        Assert.Equal("p1", tracker.CurrentState.PhaseId);

        // 3. Second AbilityCast(1001) -> enc.phase.count (2/2) + enc.phase.transition (p1 -> p2)
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 1001u, clock.ElapsedMs + 500, 2, 2));
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 1_000, vars, advanceMs: 500);
        Assert.Equal("p2", tracker.CurrentState.PhaseId);

        // 4. Advance into p2 sync window [4000, 6000] at 4600ms, fire sync AbilityCast(2002) -> deltaMs=+400, clockOffsetMs=+400
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 2002u, clock.ElapsedMs + 4_600, 3, 3));
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 5_600, vars, advanceMs: 4_600);
        Assert.Equal("p2", tracker.CurrentState.PhaseId);
        Assert.Equal(5_000, tracker.CurrentState.PhaseElapsedMs);

        // 5. Advance 1000ms to 6000ms -> Time transition p2 -> p3 with EntryOffsetMs=1000
        _harness.Events.Clear();
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 6_600, vars, advanceMs: 1_000);
        Assert.Equal("p3", tracker.CurrentState.PhaseId);
        Assert.Equal(1_000, tracker.CurrentState.PhaseElapsedMs);

        // 6. Set variable route=north -> Variable transition p3 -> p4
        vars["route"] = TimelineValue.FromUtf8String("north");
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 6_800, vars, advanceMs: 200);
        Assert.Equal("p4", tracker.CurrentState.PhaseId);

        // 7. Headmarker(55) -> Headmarker transition p4 -> p5
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.Headmarker, 10, 55u, clock.ElapsedMs + 200, 4, 4));
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 7_000, vars, advanceMs: 200);
        Assert.Equal("p5", tracker.CurrentState.PhaseId);

        // 8. MapEffect(3, 0x00020001) -> Reentrant MapEffect transition p5 -> p5
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.MapEffect, 10, 0x00020001u, clock.ElapsedMs + 300, 5, 5, AuxiliaryValue: 3));
        StepTracker(tracker, session, clock, inCombat: true, combatElapsedMs: 7_300, vars, advanceMs: 300);
        Assert.Equal("p5", tracker.CurrentState.PhaseId);

        // 9. Out of combat -> enc.phase.reset
        _harness.Events.Clear();
        StepTracker(tracker, session, clock, inCombat: false, combatElapsedMs: 7_300, vars, advanceMs: 100);

        session.EndFight(CombatEndReason.CombatEnded);

        var records = ReadJsonl(logPath);

        var enter = Assert.Single(records, r => r.Ev == "enc.phase.enter");
        Assert.Equal("enc", enter.Cat);
        Assert.Equal("p1", enter.Data.GetProperty("phaseId").GetString());
        Assert.Equal(0, enter.Data.GetProperty("entryOffsetMs").GetInt64());
        Assert.Equal(10_000, enter.Data.GetProperty("expectedDurationMs").GetInt64());

        var counts = records.Where(r => r.Ev == "enc.phase.count").ToArray();
        Assert.Equal(2, counts.Length);
        Assert.Equal("dbg", counts[0].Lvl);
        Assert.Equal("p1", counts[0].Phase);
        Assert.Equal(500, counts[0].Pt);
        Assert.Equal(1, counts[0].Data.GetProperty("count").GetInt64());
        Assert.Equal(2, counts[0].Data.GetProperty("requiredCount").GetInt64());
        Assert.Equal("AbilityCast", counts[0].Data.GetProperty("triggerKind").GetString());
        Assert.Equal(2, counts[1].Data.GetProperty("count").GetInt64());

        var transitions = records.Where(r => r.Ev == "enc.phase.transition").ToArray();
        Assert.Equal(5, transitions.Length);
        Assert.Equal("AbilityCast", transitions[0].Data.GetProperty("triggerKind").GetString());
        Assert.Contains("1001", transitions[0].Data.GetProperty("triggerDetail").GetString());
        Assert.Equal("p1", transitions[0].Phase);
        Assert.Equal(1_000, transitions[0].Pt);

        Assert.Equal("Time", transitions[1].Data.GetProperty("triggerKind").GetString());
        Assert.Equal(1_000, transitions[1].Data.GetProperty("entryOffsetMs").GetInt64());
        Assert.Equal("p2", transitions[1].Phase);
        Assert.Equal(6_000, transitions[1].Pt);

        Assert.Equal("Variable", transitions[2].Data.GetProperty("triggerKind").GetString());
        Assert.Equal("p3", transitions[2].Phase);
        Assert.Equal(1_200, transitions[2].Pt);

        Assert.Equal("Headmarker", transitions[3].Data.GetProperty("triggerKind").GetString());
        Assert.Equal("p4", transitions[3].Phase);

        Assert.Equal("MapEffect", transitions[4].Data.GetProperty("triggerKind").GetString());
        Assert.True(transitions[4].Data.GetProperty("reentrant").GetBoolean());
        Assert.Equal("p5", transitions[4].Phase);

        var sync = Assert.Single(records, r => r.Ev == "enc.phase.sync");
        Assert.Equal("p2", sync.Data.GetProperty("phaseId").GetString());
        Assert.Equal(4_600, sync.Data.GetProperty("beforeMs").GetInt64());
        Assert.Equal(5_000, sync.Data.GetProperty("afterMs").GetInt64());
        Assert.Equal(400, sync.Data.GetProperty("deltaMs").GetInt64());
        Assert.Equal(400, sync.Data.GetProperty("clockOffsetMs").GetInt64());

        var reset = Assert.Single(records, r => r.Ev == "enc.phase.reset");
        Assert.Equal("p5", reset.Data.GetProperty("prevPhaseId").GetString());
    }

    [Fact]
    [Trait("suite", "slow")]
    public void EncounterSensorTelemetryEmitsAllFiveWatchesVarsLogsErrorsAndTrip()
    {
        const string sensorSource = """
            using System;
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineCombatLogSensorScripts;

            public sealed class TelemetryEncounterSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareVariable("route", "none", "north", "south");
                    plan.DeclareFlag("seen_status", false);
                    plan.DeclareInt("cast_hits", 0);

                    plan.OnPhaseEnter("p1").SetVariable("route", "north");
                    plan.OnPhaseFrame("p1").Observe(OnFrame);
                    plan.OnStatusApplied("p1", 701u, TimelineStatusScope.Player).Observe(OnStatus);
                    plan.OnBossCast("p1", 801u).Observe(OnCast);
                    plan.OnCombatEvent("p2", CombatEventKind.ActionEffect, actionId: 901u).Observe(OnEffect);
                }

                private static void OnFrame(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    if (frame.Encounter.CombatElapsedMs == 0)
                        context.LogInfo("sensor-info");
                }

                private static void OnStatus(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    context.SetFlag("seen_status", true);
                    context.LogWarning("sensor-warn");
                }

                private static void OnCast(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    context.SetInt("cast_hits", context.GetInt("cast_hits") + 1);
                }

                private static void OnEffect(in CombatFrame frame, ITimelineEncounterContext context)
                {
                    throw new InvalidOperationException("sensor-boom");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(150))], []),
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]));

        var compiled = CompileScript(sensorSource, TimelineScriptKind.Encounter);
        using var _ = compiled;
        var extraction = TimelineEncounterPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));

        using var sensorHost = new EncounterSensorHost(compiled, extraction.Plan!, schedule);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("bard");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, EncounterPlan: extraction.Plan, CompiledEncounterScript: compiled), sessionKey));

        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        var startInfo = CreateStartInfo(TestTerritoryId, "BRD", clock.ElapsedMs);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;

        // Frame 0: PhaseEnter (SetVariable -> declarative enc.sensor.var) + PhaseFrame (LogInfo)
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 0, sensorHost: sensorHost);

        // Frame 1: StatusApplied(701) + BossCast(801) -> flag + int + LogWarning
        clock.Advance(100);
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(1, 701u, 1, 5_000, 1));
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 801u, clock.ElapsedMs, 1, 1));
        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 100, sensorHost: sensorHost);

        // Transition p1 -> p2 at t=150 before throwing 3 times in p2
        clock.Advance(50);
        _harness.Statuses.Clear();
        _harness.Events.Clear();
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 150, sensorHost: sensorHost);

        // Frames 2..4 in p2: trigger CombatEvent(901) 3 times -> 3 enc.sensor.error + 1 enc.sensor.trip
        for (var i = 0; i < EncounterSensorHost.MaxConsecutiveExceptions; i++)
        {
            clock.Advance(100);
            _harness.Events.Clear();
            _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 901u, clock.ElapsedMs, (ushort)(10 + i), (ulong)(10 + i)));
            StepInterpreter(interpreter, session, clock, combatElapsedMs: 250 + (i * 100), sensorHost: sensorHost);
        }

        Assert.True(sensorHost.IsTripped);
        session.EndFight(CombatEndReason.CombatEnded);

        var records = ReadJsonl(logPath);
        var watchKinds = records.Where(r => r.Ev == "enc.sensor.watch")
            .Select(r => r.Data.GetProperty("watchKind").GetString())
            .Distinct()
            .ToHashSet();
        Assert.Contains("PhaseEnter", watchKinds);
        Assert.Contains("PhaseFrame", watchKinds);
        Assert.Contains("StatusApplied", watchKinds);
        Assert.Contains("BossCast", watchKinds);
        Assert.Contains("CombatEvent", watchKinds);

        var vars = records.Where(r => r.Ev == "enc.sensor.var").ToArray();
        Assert.Contains(vars, v => v.Data.GetProperty("key").GetString() == "route"
            && v.Data.GetProperty("newVal").GetString() == "north"
            && v.Data.GetProperty("source").GetString() == "declarative");
        Assert.Contains(vars, v => v.Data.GetProperty("key").GetString() == "seen_status"
            && v.Data.GetProperty("newVal").GetBoolean()
            && v.Data.GetProperty("kind").GetString() == "flag"
            && v.Data.GetProperty("source").GetString() == "script");
        Assert.Contains(vars, v => v.Data.GetProperty("key").GetString() == "cast_hits"
            && v.Data.GetProperty("newVal").GetInt64() == 1
            && v.Data.GetProperty("kind").GetString() == "int");

        var logs = records.Where(r => r.Ev == "enc.sensor.log").ToArray();
        Assert.Contains(logs, l => l.Lvl == "inf" && l.Msg == "sensor-info");
        Assert.Contains(logs, l => l.Lvl == "wrn" && l.Msg == "sensor-warn");

        var errors = records.Where(r => r.Ev == "enc.sensor.error").ToArray();
        Assert.Equal(EncounterSensorHost.MaxConsecutiveExceptions, errors.Length);
        Assert.Equal("InvalidOperationException", errors[0].Data.GetProperty("exceptionType").GetString());

        var trip = Assert.Single(records, r => r.Ev == "enc.sensor.trip");
        Assert.Equal(EncounterSensorHost.MaxConsecutiveExceptions, trip.Data.GetProperty("strikes").GetInt64());
    }

    [Fact]
    [Trait("suite", "slow")]
    public void JobInterpreterAndScriptHostEmitWatchesConfirmsCapRunResetLogsAndTrip()
    {
        const string jobSource = """
            using System;
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineCombatLogJobScripts;

            public sealed class TelemetryJobScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").Run(OnEnterP1);
                    plan.OnPhaseFrame("p1").Run(OnFrameP1);
                    plan.OnMechanic("p1", "m-1", TimelineAnchor.Start, leadMs: 200, windowMs: 300).UseCommand("cmd.mech");
                    plan.AtPhaseTime("p1", 1_000, windowMs: 200).UseCommand("cmd.time");
                    plan.OnStatusApplied("p1", 501u, TimelineStatusScope.Player).UseCommand("cmd.status");
                    plan.OnBossCast("p1", 601u).UseCommand("cmd.cast").Confirm("action.cast", timeoutMs: 500);
                    plan.OnCombatEvent("p1", CombatEventKind.ActionEffect, actionId: 602u).Poll(PollEvent);
                    plan.OnPhaseEnter("p2").UseCommand("cmd.p2").Confirm("action.p2", timeoutMs: 500, phaseBound: true);
                    plan.OnPhaseFrame("p2").Run(ThrowOnP2);
                }

                private static void OnEnterP1(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.LogInfo("job-info");
                    context.LogWarning("job-warn");
                    context.InvokeCommand("undeclared.cmd");
                    context.ApplyMutation("undeclared.mut");
                    context.InvokeHotkey("undeclared.hk");
                    context.HoldBurst(0);
                }

                private static void OnFrameP1(in CombatFrame frame, ITimelineJobContext context) { }

                private static bool PollEvent(in CombatFrame frame, ITimelineJobContext context) => true;

                private static void ThrowOnP2(in CombatFrame frame, ITimelineJobContext context)
                    => throw new InvalidOperationException("job-boom");
            }
            """;

        var schedule = new TimelineSchedule(
            60_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase(
                    "p1",
                    "P1",
                    null,
                    [],
                    [
                        new TimelineEncounterEvent("m-1", 500, 9001, "Mech 1", 200, 200, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High, "p1"),
                    ],
                    [
                        new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(2_000)),
                    ],
                    []),
                new TimelinePhase(
                    "p2",
                    "P2",
                    null,
                    [],
                    [],
                    [
                        new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(1_000)),
                    ],
                    [],
                    reentrant: true),
            ]));

        var compiled = CompileScript(jobSource, TimelineScriptKind.Job);
        using var _ = compiled;
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));

        var cmds = new HashSet<string>(["cmd.mech", "cmd.time", "cmd.status", "cmd.cast", "cmd.p2"], StringComparer.Ordinal);
        using var scriptHost = new TimelineScriptHost(
            compiled,
            extraction.Plan!,
            schedule,
            new HashSet<string>(StringComparer.Ordinal),
            cmds,
            new HashSet<string>(StringComparer.Ordinal));

        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("bard");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, JobPlan: extraction.Plan, CompiledScript: compiled), sessionKey));

        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        var startInfo = CreateStartInfo(TestTerritoryId, "BRD", clock.ElapsedMs);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;

        // t=0: PhaseEnter + PhaseFrame + script drops + script logs
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 0, scriptHost: scriptHost);

        // t=300: OnMechanic [300, 600) fires + StatusApplied(501) fires + BossCast(601) arms confirm + CombatEvent(602) Poll completes
        clock.Advance(300);
        _harness.Statuses.Clear();
        _harness.Statuses.Add(new StatusSnapshot(1, 501u, 1, 2_000, 1));
        _harness.Events.Clear();
        _harness.Events.Add(new CombatEvent(CombatEventKind.CastStarted, 10, 601u, clock.ElapsedMs, 1, 1));
        _harness.Events.Add(new CombatEvent(CombatEventKind.ActionEffect, 10, 602u, clock.ElapsedMs, 2, 2));
        _harness.Entities.Clear();
        _harness.Entities.Add(new EntitySnapshot(10, 100, CombatEntityCategory.Hostile, Vector3.Zero, 1f, 0f, false, false, null, null, true, true, false, true, 1000, 1000, 0, 0, null) { IsBoss = true });
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 300, scriptHost: scriptHost);

        // t=400: Status 501 removed (status_lost expire) + execution history confirms action.cast
        clock.Advance(100);
        _harness.Statuses.Clear();
        _harness.Events.Clear();
        var castKey = new ActionCatalogKey("action.cast");
        var started = new ExecutionHistoryEntry(1, new AttemptId(1, 1), null, castKey, 123, 1, null, null, clock.ElapsedMs - 50,
            ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted);
        var confirmed = started with { Sequence = 2, OccurredAtMs = clock.ElapsedMs, State = ExecutionHistoryState.Confirmed, Evidence = ExecutionEvidenceKind.ActionEffect };
        var history = new ExecutionHistory(new ExecutionHistoryEntry[] { started, confirmed }, 0);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 400, scriptHost: scriptHost, executionHistory: history);

        // t=1_250: AtPhaseTime(1000, window 200) -> >= 1200 expires window_elapsed
        clock.Advance(850);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 1_250, scriptHost: scriptHost);

        // t=2_000: transition p1 -> p2 (arms phaseBound cmd.p2 confirm, throws 1/3)
        clock.Advance(750);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 2_000, scriptHost: scriptHost);

        // t=3_000 & 3_100: reentrant p2 -> p2 (expires phaseBound confirm, throws 2/3 & 3/3 -> trip)
        clock.Advance(1_000);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 3_000, scriptHost: scriptHost);
        clock.Advance(100);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 3_100, scriptHost: scriptHost);
        Assert.True(scriptHost.IsTripped);

        // Out of combat -> job.run_reset
        clock.Advance(100);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 3_200, inCombat: false, scriptHost: scriptHost);

        session.EndFight(CombatEndReason.CombatEnded);

        var records = ReadJsonl(logPath);
        var firedKinds = records.Where(r => r.Ev == "job.watch.fire")
            .Select(r => r.Data.GetProperty("kind").GetString())
            .Distinct()
            .ToHashSet();
        Assert.Contains("Mechanic", firedKinds);
        Assert.Contains("PhaseEnter", firedKinds);
        Assert.Contains("PhaseFrame", firedKinds);
        Assert.Contains("StatusApplied", firedKinds);
        Assert.Contains("BossCast", firedKinds);
        Assert.Contains("CombatEvent", firedKinds);

        var expires = records.Where(r => r.Ev == "job.watch.expire").ToArray();
        Assert.Contains(expires, e => e.Data.GetProperty("kind").GetString() == "PhaseTime"
            && e.Data.GetProperty("reason").GetString() == "window_elapsed");
        Assert.Contains(expires, e => e.Data.GetProperty("kind").GetString() == "StatusApplied"
            && e.Data.GetProperty("reason").GetString() == "status_lost");
        Assert.Contains(expires, e => e.Data.GetProperty("kind").GetString() == "CombatEvent"
            && e.Data.GetProperty("reason").GetString() == "poll_completed");

        var confirms = records.Where(r => r.Ev == "job.confirm").ToArray();
        Assert.Contains(confirms, c => c.Data.GetProperty("status").GetString() == "created"
            && c.Data.GetProperty("command").GetString() == "cmd.cast");
        Assert.Contains(confirms, c => c.Data.GetProperty("status").GetString() == "confirmed"
            && c.Data.GetProperty("command").GetString() == "cmd.cast");
        Assert.Contains(confirms, c => c.Data.GetProperty("status").GetString() == "expired"
            && c.Data.GetProperty("command").GetString() == "cmd.p2"
            && c.Data.GetProperty("reason").GetString() == "phase_bound");

        Assert.Contains(records, r => r.Ev == "job.run_reset" && r.Data.GetProperty("reason").GetString() == "out_of_combat");
        Assert.Contains(records, r => r.Ev == "job.script.log" && r.Lvl == "inf" && r.Msg == "job-info");
        Assert.Contains(records, r => r.Ev == "job.script.log" && r.Lvl == "wrn" && r.Msg == "job-warn");
        Assert.Equal(TimelineScriptHost.MaxConsecutiveExceptions, records.Count(r => r.Ev == "job.script.error"));
        Assert.Single(records, r => r.Ev == "job.script.trip");
        Assert.Equal(4, records.Count(r => r.Ev == "job.action.drop"));
    }

    [Fact]
    [Trait("suite", "slow")]
    public void JobConfirmCap64AndTimeoutEmitTelemetry()
    {
        var registrations = string.Concat(
            Enumerable.Range(0, 65).Select(_ =>
                "                    plan.OnPhaseEnter(\"p1\").UseCommand(\"cmd.cap\").Confirm(\"action.cap\", timeoutMs: 200);\n"));
        var source = $$"""
            using AEAssist4.CombatRoutine.Contracts;

            namespace TimelineCombatLogCapScripts;

            public sealed class Cap64Script : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
            {{registrations}}
                }
            }
            """;

        var compiled = CompileScript(source, TimelineScriptKind.Job);
        using var _ = compiled;
        var schedule = new TimelineSchedule(
            30_000,
            [],
            [],
            [],
            [],
            [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));

        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("bard");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, JobPlan: extraction.Plan, CompiledScript: compiled), sessionKey));

        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        var startInfo = CreateStartInfo(TestTerritoryId, "BRD", clock.ElapsedMs);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;

        StepInterpreter(interpreter, session, clock, combatElapsedMs: 0);
        clock.Advance(250);
        StepInterpreter(interpreter, session, clock, combatElapsedMs: 250);

        session.EndFight(CombatEndReason.CombatEnded);

        var confirms = ReadJsonl(logPath).Where(r => r.Ev == "job.confirm").ToArray();
        Assert.Equal(64, confirms.Count(c => c.Data.GetProperty("status").GetString() == "created"));
        var cap = Assert.Single(confirms, c => c.Data.GetProperty("status").GetString() == "cap_reached");
        Assert.Equal(64, cap.Data.GetProperty("activeLeases").GetInt64());
        Assert.Equal(64, confirms.Count(c => c.Data.GetProperty("status").GetString() == "expired"
            && c.Data.GetProperty("reason").GetString() == "timeout"));
    }

    [Fact]
    [Trait("suite", "slow")]
    public async Task CoordinatorEmitsLoadAsyncCompileStaleDiscardFailureHoldEdgesAndActionDispatchDrop()
    {
        var encDirA = TimelinePackTestFixture.DutyTimelineDir(_tempDir, "m2s");
        var encDirB = TimelinePackTestFixture.DutyTimelineDir(_tempDir, "m2s-beta");
        var encScriptsDirA = Path.Combine(encDirA, "scripts");
        var encScriptsDirB = Path.Combine(encDirB, "scripts");
        var jobDirA = TimelinePackTestFixture.JobDir(_tempDir, "m2s", "bard");
        var jobDirB = TimelinePackTestFixture.JobDir(_tempDir, "m2s-beta", "bard");
        Directory.CreateDirectory(encScriptsDirA);
        Directory.CreateDirectory(encScriptsDirB);
        Directory.CreateDirectory(jobDirA);
        Directory.CreateDirectory(jobDirB);

        const string encSensorSource = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace CoordinatorTelemetryTests;
            public sealed class CoordEncSensor : ITimelineEncounterScript
            {
                public void Configure(ITimelineEncounterPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareFlag("enc_flag", false);
                    plan.OnPhaseEnter("p1").Observe(OnEnter);
                }
                private static void OnEnter(in CombatFrame frame, ITimelineEncounterContext context)
                    => context.SetFlag("enc_flag", true);
            }
            """;
        File.WriteAllText(Path.Combine(encScriptsDirA, "EncSensor.cs"), encSensorSource);
        File.WriteAllText(Path.Combine(encScriptsDirB, "EncSensor.cs"), encSensorSource);

        const string encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m2s",
              "scripts": [ "scripts/EncSensor.cs" ],
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "transitions": [
                        { "targetPhaseId": "p2", "priority": 10, "trigger": { "kind": "time", "atMs": 500 } }
                      ]
                    },
                    { "id": "p2" }
                  ]
                }
              }
            }
            """;
        var encPath = Path.Combine(encDirA, "encounter.json");
        File.WriteAllText(encPath, encJson);
        var encPathBeta = Path.Combine(encDirB, "encounter.json");
        File.WriteAllText(encPathBeta, encJson.Replace("\"id\": \"m2s\"", "\"id\": \"m2s-beta\""));
        string encHash;
        using (var doc = JsonDocument.Parse(encJson))
            encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encPath));

        File.WriteAllText(Path.Combine(jobDirA, "JobA.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace CoordinatorTelemetryTests;
            public sealed class JobAScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.OnPhaseEnter("p1").ApplyMutation("setting.a");
                    plan.OnPhaseEnter("p1").ApplyMutation("interrupt.off");
                    plan.OnPhaseEnter("p1").UseCommand("cmd.a", "mode", TimelineValue.FromUtf8String("safe"));
                    plan.OnPhaseEnter("p1").UseHotkey("hk.ok");
                    plan.OnPhaseEnter("p1").HoldBurst(500, phaseBound: true);
                    plan.OnPhaseFrame("p2").Run(OnP2);
                }
                private static void OnP2(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.InvokeHotkey("hk.broken");
                }
            }
            """);

        File.WriteAllText(Path.Combine(jobDirA, "alpha.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encHash}}",
              "scripts": [ "JobA.cs" ]
            }
            """);

        File.WriteAllText(Path.Combine(jobDirB, "Broken.cs"), "not valid c# syntax");
        File.WriteAllText(Path.Combine(jobDirB, "beta.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s-beta",
              "encounterHash": "{{encHash}}",
              "scripts": [ "Broken.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(_tempDir, TestTerritoryId);

        var clock = new FakeClock(1_000);
        using var session = new CombatLogSession(_tempDir, "1.0.0", clock);
        CombatLog.SetCurrent(session);
        var startInfo = CreateStartInfo(TestTerritoryId, "BRD", clock.ElapsedMs);
        session.BeginFight(in startInfo);
        var logPath = session.ActiveFilePath!;

        var pluginDir = Path.Combine(_tempDir, "plugin");
        Directory.CreateDirectory(pluginDir);
        var pluginInterface = CreatePluginInterface(new FileInfo(Path.Combine(pluginDir, "AEAssist4.dll")), _tempDir);
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();
        var timelineSnapshot = new CombatTimelineService();
        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(pluginInterface),
            pluginInterface,
            timelineSnapshot,
            dispatcher);

        var identity = new RotationIdentity(new("pkg"), new("bard"));
        var rotation = new TestRotation([
            new Command("cmd.a")
            {
                Spec = new CommandSpec("cmd.a", Parameters: [new CommandParameterSpec("mode", TimelineValueKind.Utf8String)])
            }
        ]);
        var uiService = new RotationUiService();
        var baseUi = new RotationUi(
            [],
            [new UiControl("setting.a", "setting.a", UiControlKind.Toggle, SettingValue.FromBool(false))],
            [new RotationHotkey("hk.ok", "hk.ok", new(65), new Binding(BindingKind.Command, "cmd.a"))],
            [new NamedSettingMutation("setting.a", "setting.a", SettingValue.FromBool(true))]);
        await using var uiSession = uiService.CreateSession(
            identity,
            rotation.SessionKey,
            Path.Combine(_tempDir, "settings"),
            baseUi,
            new HashSet<string>(["cmd.a"], StringComparer.Ordinal));
        var extendedUi = baseUi with
        {
            Hotkeys =
            [
                .. baseUi.Hotkeys,
                new RotationHotkey("hk.broken", "hk.broken", new(66), new Binding(BindingKind.PriorityRequest, "missing.req"))
            ]
        };
        var wrappedUi = new OverrideUiSession(uiSession, extendedUi);
        var loaded = new LoadedRotation("pkg", "pkg.dll", rotation, wrappedUi, identity, rotation.SessionKey);
        var bindingDispatcher = new RecordingBindingDispatcher();
        var interpreter = new TimelineInterpreter();

        // 1. Select alpha.job -> starts async compile, then cancel immediately by switching to beta.job -> stale_discard + failed compile!
        coordinator.SelectTimeline("alpha");
        TickCoordinator(coordinator, interpreter, loaded, bindingDispatcher, session, clock, combatElapsedMs: 0);
        coordinator.SelectTimeline("beta");
        TickCoordinator(coordinator, interpreter, loaded, bindingDispatcher, session, clock, combatElapsedMs: 50);

        for (var i = 0; i < 200 && coordinator.GetStatus().LoadOutcome == EncounterTimelineLoadOutcome.Loaded; i++)
        {
            dispatcher.OnFrameworkUpdate();
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        dispatcher.OnFrameworkUpdate();

        // 2. Select alpha.job cleanly and wait for async compile completion
        coordinator.SelectTimeline("alpha");
        TickCoordinator(coordinator, interpreter, loaded, bindingDispatcher, session, clock, combatElapsedMs: 100);
        for (var i = 0; i < 400; i++)
        {
            dispatcher.OnFrameworkUpdate();
            var st = coordinator.GetStatus();
            if (st.ScriptState == TimelineScriptRuntimeState.Active || st.LoadOutcome != EncounterTimelineLoadOutcome.Loaded)
                break;
            await Task.Delay(25, TestContext.Current.CancellationToken);
        }
        var finalStatus = coordinator.GetStatus();
        Assert.True(
            finalStatus.ScriptState == TimelineScriptRuntimeState.Active,
            $"Expected Active script state, got {finalStatus.ScriptState} (outcome={finalStatus.LoadOutcome}, diag={finalStatus.LastDiagnostic}, trip={finalStatus.ScriptTripReason})");

        // 3. Step in p1 (dispatches setting.a, interrupt disable, cmd.a, hk.ok, HoldBurst) -> then p2 (drops hk.broken, releases phaseBound burst)
        clock.Advance(100);
        TickCoordinator(coordinator, interpreter, loaded, bindingDispatcher, session, clock, combatElapsedMs: 200);
        clock.Advance(600);
        TickCoordinator(coordinator, interpreter, loaded, bindingDispatcher, session, clock, combatElapsedMs: 800);

        session.EndFight(CombatEndReason.CombatEnded);
        await uiSession.DisposeAsync();

        var records = ReadJsonl(logPath);
        Assert.Contains(records, r => r.Ev == "enc.load" && r.Data.GetProperty("outcome").GetString() == "Loaded");
        Assert.Contains(records, r => r.Ev == "job.load"
            && r.Data.GetProperty("name").GetString() == "alpha"
            && r.Data.GetProperty("outcome").GetString() == "Loaded"
            && r.Data.GetProperty("candidateCount").GetInt64() == 2
            && r.Data.GetProperty("phaseCount").GetInt64() == 2
            && r.Data.GetProperty("hasEncounterScript").GetBoolean()
            && r.Data.GetProperty("hasJobScript").GetBoolean());
        Assert.Contains(records, r => r.Ev == "job.compile" && r.Data.GetProperty("status").GetString() == "start");
        Assert.Contains(records, r => r.Ev == "job.compile" && r.Data.GetProperty("status").GetString() == "stale_discard");
        Assert.Contains(records, r => r.Ev == "job.compile" && r.Data.GetProperty("status").GetString() == "failed");
        Assert.Contains(records, r => r.Ev == "job.compile" && r.Data.GetProperty("status").GetString() == "completed");

        Assert.Contains(records, r => r.Ev == "job.hold_burst" && r.Data.GetProperty("holding").GetBoolean());
        Assert.Contains(records, r => r.Ev == "job.hold_burst" && !r.Data.GetProperty("holding").GetBoolean());
        Assert.Contains(records, r => r.Ev == "job.hold_interrupt" && r.Data.GetProperty("holding").GetBoolean());

        var dispatches = records.Where(r => r.Ev == "job.action.dispatch").ToArray();
        Assert.Contains(dispatches, d => d.Data.GetProperty("kind").GetString() == "setting" && d.Data.GetProperty("target").GetString() == "setting.a");
        Assert.Contains(dispatches, d => d.Data.GetProperty("kind").GetString() == "interrupt" && d.Data.GetProperty("target").GetString() == "interrupt.off");
        Assert.Contains(dispatches, d => d.Data.GetProperty("kind").GetString() == "command"
            && d.Data.GetProperty("target").GetString() == "cmd.a"
            && d.Data.GetProperty("value").GetString() == "mode=safe");
        Assert.Contains(dispatches, d => d.Data.GetProperty("kind").GetString() == "hotkey" && d.Data.GetProperty("target").GetString() == "hk.ok");

        Assert.Contains(records, r => r.Ev == "job.action.drop"
            && r.Data.GetProperty("target").GetString() == "hk.broken"
            && r.Data.GetProperty("reason").GetString() == "unresolved-request-template");

        var end = Assert.Single(records, r => r.Ev == "combat.end");
        Assert.Equal("m2s", end.Data.GetProperty("encounterTimeline").GetString());
        Assert.Equal("alpha", end.Data.GetProperty("jobTimeline").GetString());
    }

    [Fact]
    public void SteadyStateTicksAllocateZeroBytesWhenCombatLogIsInactive()
    {
        CombatLog.ClearCurrent();
        Assert.False(CombatLog.IsActive);

        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", "P1", null, [], [], [new TimelinePhaseTransition("p2", TimelinePhaseTrigger.Time(60_000))], []),
            new TimelinePhase("p2", "P2", null, [], [], [], []),
        ]);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], graph);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("bard");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(sessionKey, schedule), sessionKey));

        _harness.NowMs = 1_000;
        _harness.Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        Assert.True(_harness.Publish(frame => interpreter.Tick(in frame)));

        long minAlloc = long.MaxValue;
        for (var i = 1; i <= 10; i++)
        {
            _harness.NowMs = 1_000 + i * 16;
            _harness.Encounter = new EncounterSnapshot(true, i * 16, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
            Assert.True(_harness.Publish(frame =>
            {
                var before = GC.GetAllocatedBytesForCurrentThread();
                interpreter.Tick(in frame);
                var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                minAlloc = Math.Min(minAlloc, allocated);
            }));
        }

        Assert.Equal(0, minAlloc);
    }

    private void StepTracker(
        EncounterPhaseTracker tracker,
        CombatLogSession session,
        FakeClock clock,
        bool inCombat,
        long combatElapsedMs,
        IReadOnlyDictionary<string, TimelineValue> vars,
        long advanceMs = 0)
    {
        if (advanceMs > 0)
            clock.Advance(advanceMs);
        _harness.NowMs = clock.ElapsedMs;
        _harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? combatElapsedMs : null, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
        var state = tracker.CurrentState;
        var pendingPt = inCombat && state.PhaseId is not null ? state.PhaseElapsedMs + advanceMs : 0L;
        session.UpdateContext(clock.ElapsedMs, inCombat ? combatElapsedMs : null, null, ++_frameSeq, state.PhaseId, pendingPt, inCombat);
        Assert.True(_harness.Publish(frame => tracker.Tick(in frame, vars)));
    }

    private void StepInterpreter(
        TimelineInterpreter interpreter,
        CombatLogSession session,
        FakeClock clock,
        long combatElapsedMs,
        bool inCombat = true,
        TimelineScriptHost? scriptHost = null,
        EncounterSensorHost? sensorHost = null,
        ExecutionHistory? executionHistory = null)
    {
        _harness.NowMs = clock.ElapsedMs;
        _harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? combatElapsedMs : null, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
        var state = interpreter.PhaseState;
        session.UpdateContext(clock.ElapsedMs, inCombat ? combatElapsedMs : null, null, ++_frameSeq, state.PhaseId, state.PhaseElapsedMs, inCombat);
        Assert.True(_harness.Publish(frame =>
        {
            var effectiveFrame = executionHistory is { } eh ? frame with { ExecutionHistory = eh } : frame;
            interpreter.Tick(in effectiveFrame, scriptHost: scriptHost, encounterSensorHost: sensorHost);
            _ = interpreter.DrainDispatched();
            scriptHost?.EndFrame();
            scriptHost?.ClearBufferedOutputs();
        }));
    }

    private void TickCoordinator(
        TimelineSessionCoordinator coordinator,
        TimelineInterpreter interpreter,
        LoadedRotation loaded,
        IBindingDispatcher bindingDispatcher,
        CombatLogSession session,
        FakeClock clock,
        long combatElapsedMs)
    {
        _harness.NowMs = clock.ElapsedMs;
        _harness.Encounter = new EncounterSnapshot(true, combatElapsedMs, null, TestTerritoryId, 1, DutyState.InProgress, 1, false, true, false, 100);
        var state = interpreter.PhaseState;
        session.UpdateContext(clock.ElapsedMs, combatElapsedMs, null, ++_frameSeq, state.PhaseId, state.PhaseElapsedMs, inCombat: true);
        Assert.True(_harness.Publish(frame => coordinator.Tick(in frame, loaded, interpreter, bindingDispatcher)));
    }

    private CompiledTimelineScript CompileScript(string source, TimelineScriptKind kind)
    {
        var cacheDir = Path.Combine(_tempDir, "script-cache", Guid.NewGuid().ToString("N"));
        var srcPath = Path.Combine(_tempDir, "Script.cs");
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Script.cs", srcPath, source)],
            cacheDir,
            kind,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.NotNull(compile.Compiled);
        return compile.Compiled!;
    }

    private static CombatLogStartInfo CreateStartInfo(uint territoryId, string jobCode, long monoMs) => new(
        TerritoryId: territoryId,
        ContentId: null,
        DutyName: null,
        JobId: jobCode,
        JobCode: jobCode,
        RotationKey: "bard",
        RotationName: "BardTest",
        RuntimeSessionId: 1,
        Trigger: CombatStartTrigger.InCombat,
        EncounterTimeline: null,
        JobTimeline: null,
        VerboseLog: true,
        CoreVersion: "1.0.0",
        StartedAtMonoMs: monoMs);

    private static LogRecord[] ReadJsonl(string path)
    {
        var lines = File.ReadAllLines(path, Encoding.UTF8);
        var list = new LogRecord[lines.Length];
        for (var i = 0; i < lines.Length; i++)
        {
            using var doc = JsonDocument.Parse(lines[i]);
            var root = doc.RootElement.Clone();
            list[i] = new LogRecord(
                root.GetProperty("lvl").GetString()!,
                root.GetProperty("cat").GetString()!,
                root.GetProperty("ev").GetString()!,
                root.TryGetProperty("phase", out var p) ? p.GetString() : null,
                root.TryGetProperty("pt", out var pt) ? pt.GetInt64() : 0,
                root.TryGetProperty("msg", out var m) ? m.GetString() : null,
                root.TryGetProperty("d", out var d) ? d : default);
        }
        return list;
    }

    private readonly record struct LogRecord(
        string Lvl,
        string Cat,
        string Ev,
        string? Phase,
        long Pt,
        string? Msg,
        JsonElement Data);

    private sealed class FakeClock(long initialMs) : IClock
    {
        private long _elapsedMs = initialMs;
        public long ElapsedMs => _elapsedMs;
        public long ElapsedMicroseconds => _elapsedMs * 1_000L;
        public void Advance(long deltaMs) => _elapsedMs += deltaMs;
    }

    private sealed class RecordingBindingDispatcher : IBindingDispatcher
    {
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => new(BindingDispatchOutcome.Accepted);
        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
            => new(BindingDispatchOutcome.Accepted);
        public BindingDispatchResult Dispatch(PriorityRequestTemplate template, InvocationKind invocationKind, string? invokerKey, PackageSessionKey? sessionKey = null)
            => new(BindingDispatchOutcome.Accepted);
    }

    private sealed class TestRotation(IReadOnlyList<Command> namedCommands) : IRotationCallbackHost
    {
        public string Name => "timeline-combatlog-test";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands { get; } = namedCommands;
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("timeline-combatlog-test");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class OverrideUiSession(IRotationUiSession inner, RotationUi definitionOverride) : IRotationUiSession
    {
        public SettingsOwner Owner => inner.Owner;
        public PackageSessionKey SessionKey => inner.SessionKey;
        public RotationUi Definition => definitionOverride;
        public ActionCatalog Catalog => inner.Catalog;
        public RotationUiSnapshot Snapshot => inner.Snapshot;
        public RotationUiPersistence Persistence => inner.Persistence;
        public IReadOnlyList<AuthoringMigrationDiagnostic> MigrationDiagnostics => inner.MigrationDiagnostics;
        public bool SetControl(string key, SettingValue value) => inner.SetControl(key, value);
        public bool SetSetting(string key, SettingValue value) => inner.SetSetting(key, value);
        public bool ApplyMutation(string key) => inner.ApplyMutation(key);
        public bool ApplyPreset(string key) => inner.ApplyPreset(key);
        public bool IsApplicable(string key) => inner.IsApplicable(key);
        public bool SetHotkey(string key, bool enabled, HotkeyChord chord) => inner.SetHotkey(key, enabled, chord);
        public bool ClearHotkey(string key) => inner.ClearHotkey(key);
        public (bool Enabled, HotkeyChord Chord) ReadHotkey(string key) => inner.ReadHotkey(key);
        public HostPreferenceRead ReadPreference(HostPreferenceKey key, SettingValueKind kind) => inner.ReadPreference(key, kind);
        public bool SetPreference(HostPreferenceKey key, SettingValue value) => inner.SetPreference(key, value);
        public void PublishFrame() => inner.PublishFrame();
        public HotkeyDispatch EvaluateHotkey(HostInputState input) => inner.EvaluateHotkey(input);
        public bool EvaluateHotkeys(HostInputState input, Func<HotkeyDispatch, bool> dispatch) => inner.EvaluateHotkeys(input, dispatch);
        public IReadOnlyDictionary<string, SettingValue> ContractSettings => inner.ContractSettings;
        public IReadOnlyList<OverlayPane> Panes => inner.Panes;
        public OverlayLayout OverlayLayout => inner.OverlayLayout;
        public bool ApplyOverlayLayout(OverlayLayout mutated) => inner.ApplyOverlayLayout(mutated);
        public bool InvokeHotkey(string key, Func<HotkeyDispatch, bool> dispatch) => inner.InvokeHotkey(key, dispatch);
        public void Close() => inner.Close();
        public ValueTask DisposeAsync() => inner.DisposeAsync();
    }

    private static IDalamudPluginInterface CreatePluginInterface(FileInfo assemblyLocation, string configDir)
    {
        Directory.CreateDirectory(configDir);
        return DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => assemblyLocation,
            "GetPluginConfigDirectory" => configDir,
            "SavePluginConfig" => null,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
    }
}
