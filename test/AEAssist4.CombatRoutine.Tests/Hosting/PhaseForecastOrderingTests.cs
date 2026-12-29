using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// B06 阶段同步、HP 预报与早期静态阶段策略验收：
/// 单次阶段观测/原子发布（选前选后同代）、零偏移只派一次、同名重入重置访问状态、失目标/暂停不推进不重放、
/// 外部轮询计数不增、旧回调保持旧时点并冻结选后目标、早期策略静态校验/选前生效/让权/失败回退。
/// </summary>
public sealed class PhaseForecastOrderingTests : IDisposable
{
    private const uint Territory = 1040u;
    private const uint BossDataId = 272u;
    private const uint AddDataId = 273u;
    private const ulong BossObjectId = 900UL;
    private const ulong AddObjectId = 901UL;
    private const uint InstantGcdId = 2240u;

    private readonly string _rootDir = Directory.CreateTempSubdirectory("ae4-b06-").FullName;
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

    private string TimelinesDir => TimelinePackTestFixture.PackRoot(_rootDir);

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }

    // ─────────────────────────── 1. 单次观测/原子发布 ───────────────────────────

    [Fact]
    public void SameFramePhaseForecastVisibility_MultiFrameHpSlopeAndTransition()
    {
        WriteEncounter("b06_multi_frame", """
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [
                  {
                    "id": "p1",
                    "transitions": [
                      {
                        "targetPhaseId": "p2",
                        "priority": 10,
                        "trigger": { "kind": "hp-below", "hpPercent": 2.0, "entityDataId": 272 }
                      }
                    ]
                  },
                  {
                    "id": "p2",
                    "windows": [ { "offsetMs": 0, "durationMs": 3000, "window": "untargetable" } ]
                  }
                ]
              }
            }
            """);

        var world = new SimulatedCombatWorld();
        CombatTimelineService? timelineSnapshot = null;
        var pre = new List<Observation>();
        var post = new List<Observation>();
        var resolver = new List<Observation>();
        var endOfFrame = new List<Observation>();

        Observation Capture(ICombatFrame frame) => new(
            frame.Header.SampledAtMs,
            timelineSnapshot!.RunGeneration,
            timelineSnapshot.PhaseState.PhaseId ?? string.Empty,
            timelineSnapshot.PhaseState.TransitionCount,
            timelineSnapshot.DowntimeForecast.IsValid,
            timelineSnapshot.DowntimeForecast.IsValid ? timelineSnapshot.DowntimeForecast.DowntimeAtMs : 0L,
            frame.WorldHints.NextDowntimeInMs,
            frame.CurrentTarget.ObjectId ?? 0UL);

        var preConsumer = new RecordingConsumer(frame => pre.Add(Capture(frame)));
        var postConsumer = new RecordingConsumer(frame => post.Add(Capture(frame)));

        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<IPreTargetFrameConsumer>(preConsumer);
            services.AddSingleton<ICombatFrameConsumer>(postConsumer);
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = false;

        timelineSnapshot = provider.GetRequiredService<CombatTimelineService>();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = new TimelineInterpreter();

        SetupInDuty(world);
        world.SetEntities([new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 5f), hp: 100_000, isBoss: true), "Boss")]);
        world.SetCurrentTarget(BossObjectId);

        InstallHostileRotation(routine, new ActionCatalogKey("b06.observe"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            onResolve: frame => resolver.Add(Capture(frame)), returnNoDecision: true, rotationId: "b06");

        void SetBossHpPercent(float hpPercent)
        {
            var hp = (uint)(100_000f * hpPercent / 100f);
            Assert.True(world.TryUpdateEntity(BossObjectId, entity => entity with
            {
                Snapshot = entity.Snapshot with { MaxHp = 100_000, CurrentHp = hp }
            }));
        }

        for (var t = 250L; t <= 7_500L; t += 250L)
        {
            world.Advance(250);
            world.SetEncounter(world.Encounter with { CombatElapsedMs = t });
            SetBossHpPercent(10f - t / 1_000f);
            StepCombatFrame(provider, world, routine, interpreter);
            endOfFrame.Add(ObservationFromSnapshot(timelineSnapshot, t));
        }

        // 多帧血量斜率：t=1250 采样跨度不足 -> 未知；t=1500 首次可信 -> 当帧选前/选后/resolver 同见 8000ms（剩余 6500ms）。
        var beforePredictable = Assert.Single(pre, o => o.SampledAtMs == 1_250L);
        Assert.Equal("p1", beforePredictable.PhaseId);
        Assert.False(beforePredictable.ForecastValid);
        Assert.Null(beforePredictable.NextDowntimeInMs);

        var predictablePre = Assert.Single(pre, o => o.SampledAtMs == 1_500L);
        var predictablePost = Assert.Single(post, o => o.SampledAtMs == 1_500L);
        var predictableResolver = Assert.Single(resolver, o => o.SampledAtMs == 1_500L);
        var predictableEnd = Assert.Single(endOfFrame, o => o.SampledAtMs == 1_500L);
        foreach (var observation in new[] { predictablePre, predictablePost, predictableResolver })
        {
            Assert.Equal("p1", observation.PhaseId);
            Assert.Equal(0, observation.TransitionCount);
            Assert.True(observation.ForecastValid);
            Assert.Equal(8_000L, observation.ForecastDowntimeAtMs);
            Assert.Equal(6_500L, observation.NextDowntimeInMs);
            Assert.True(observation.Run > 0);
        }
        Assert.Equal("p1", predictableEnd.PhaseId);
        Assert.Equal(0, predictableEnd.TransitionCount);
        Assert.True(predictableEnd.ForecastValid);
        Assert.Equal(8_000L, predictableEnd.ForecastDowntimeAtMs);
        Assert.True(predictableEnd.Run > 0);

        Assert.Equal(predictablePre.Run, predictablePost.Run);
        Assert.Equal(predictablePre.Run, predictableResolver.Run);
        Assert.Equal(predictablePre.Run, predictableEnd.Run);

        // t=7750 提前跌破阈值：同一观测发布 p2 + 显式未知预报；选前/选后/resolver/帧末一致，不沿用旧阶段预报。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 7_750L });
        SetBossHpPercent(1.9f);
        StepCombatFrame(provider, world, routine, interpreter);
        endOfFrame.Add(ObservationFromSnapshot(timelineSnapshot, 7_750L));

        var transitionPre = Assert.Single(pre, o => o.SampledAtMs == 7_750L);
        var transitionPost = Assert.Single(post, o => o.SampledAtMs == 7_750L);
        var transitionResolver = Assert.Single(resolver, o => o.SampledAtMs == 7_750L);
        var transitionEnd = Assert.Single(endOfFrame, o => o.SampledAtMs == 7_750L);
        foreach (var observation in new[] { transitionPre, transitionPost, transitionResolver, transitionEnd })
        {
            Assert.Equal("p2", observation.PhaseId);
            Assert.Equal(1, observation.TransitionCount);
            Assert.False(observation.ForecastValid);
            Assert.Equal(0L, observation.ForecastDowntimeAtMs);
            Assert.Null(observation.NextDowntimeInMs);
        }

        Assert.Equal(transitionPre.Run, transitionPost.Run);
        Assert.Equal(transitionPre.Run, transitionResolver.Run);
        Assert.Equal(transitionPre.Run, transitionEnd.Run);

        // t=8000：p2 无样本，预报保持未知（不沿用 p1 预测）。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 8_000L });
        StepCombatFrame(provider, world, routine, interpreter);
        var nextPre = Assert.Single(pre, o => o.SampledAtMs == 8_000L);
        Assert.Equal("p2", nextPre.PhaseId);
        Assert.False(nextPre.ForecastValid);
        Assert.Null(nextPre.NextDowntimeInMs);
    }

    // ─────────────────────────── 2. 零偏移/同名重入/重复 Tick ───────────────────────────

    [Fact]
    public void ZeroOffsetDispatchedOnce_SameNameReentryResetsVisit_AndRepeatedTickIsIdempotent()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace B06ReentryScripts;

            public sealed class ReentryScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareInt("p1Frames", 0);
                    plan.DeclareInt("pollCalls", 0);
                    plan.OnPhaseEnter("p1").UseCommand("enter.p1");
                    plan.AtPhaseTime("p1", 0, 200).UseCommand("zero.p1");
                    plan.AtPhaseTime("p1", 0, 200).Poll(PollOnce);
                    plan.OnPhaseFrame("p1").Run(OnP1Frame);
                    plan.OnBossCast("p1", 5001u, TimelineCastStage.Start, occurrence: 1).UseCommand("cast.once");
                    plan.OnPhaseEnter("p2").UseCommand("enter.p2");
                    plan.AtPhaseTime("p2", 0, 200).UseCommand("zero.p2");
                }

                private static bool PollOnce(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.SetInt("pollCalls", context.GetInt("pollCalls") + 1);
                    return false;
                }

                private static void OnP1Frame(in CombatFrame frame, ITimelineJobContext context)
                    => context.SetInt("p1Frames", context.GetInt("p1Frames") + 1);
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.Time(600))], []),
                new TimelinePhase("p2", "P2", null, [], [], [new("p1", TimelinePhaseTrigger.Time(400))], []),
            ]));

        using var compiled = CompileJobScript(source, out var plan, schedule);
        using var host = CreateScriptHost(compiled, plan, schedule, "enter.p1", "enter.p2", "zero.p1", "zero.p2", "cast.once");
        var interpreter = Publish(compiled, plan, schedule);
        var harness = new HeadlessCombatHarness();
        var boss = MakeHarnessBoss();
        harness.Entities.Clear();
        harness.Entities.Add(boss);
        harness.CurrentTarget = new CurrentTargetSnapshot(10);

        string[] Frame(long nowMs, bool repeatTick = true)
            => ObserveInterpreterFrame(harness, interpreter, host, nowMs, usePreAdvance: true, repeatTick: repeatTick);

        // 进战首帧 p1 elapsed=0：OnPhaseEnter/AtPhaseTime(0) 各派发一次；Poll 同帧只轮询一次。
        Assert.Equal(["enter.p1", "zero.p1"], Frame(1_000));
        Assert.Equal(1L, interpreter.Variables["p1Frames"].Int64);
        Assert.Equal(1L, interpreter.Variables["pollCalls"].Int64);

        // t=1100 p1 elapsed=100：Boss 开始读条 5001 -> cast.once 首次命中。
        harness.Entities[0] = harness.Entities[0] with { IsCasting = true, CastActionId = 5001u };
        Assert.Equal(["cast.once"], Frame(1_100));
        Assert.Equal(2L, interpreter.Variables["p1Frames"].Int64);
        Assert.Equal(2L, interpreter.Variables["pollCalls"].Int64);

        // t=1200 p1 elapsed=200：窗口 [0,200) 已过半开右端，poll/zero 均不再派发；重复 Tick 不增加计数。
        Assert.Empty(Frame(1_200));
        Assert.Equal(3L, interpreter.Variables["p1Frames"].Int64);
        Assert.Equal(2L, interpreter.Variables["pollCalls"].Int64);

        // t=1500 p1 elapsed=500，仍在 p1；Boss 停止读条。p1 OnPhaseFrame 再次运行（frames=4）。
        harness.Entities[0] = harness.Entities[0] with { IsCasting = false, CastActionId = null };
        Assert.Empty(Frame(1_500));
        Assert.Equal(4L, interpreter.Variables["p1Frames"].Int64);

        // t=1600 p1 elapsed=600 -> p2 elapsed=0：只派发新阶段零偏移监听一次（重复 Tick 不重复派发）。
        Assert.Equal(["enter.p2", "zero.p2"], Frame(1_600));
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(1, interpreter.PhaseState.TransitionCount);
        Assert.Equal(4L, interpreter.Variables["p1Frames"].Int64);

        // t=1800 p2 elapsed=200，尚未到 400。
        Assert.Empty(Frame(1_800));

        // t=2000 p2 elapsed=400 -> 同名阶段 p1 重入（transitionCount=2）：
        // 旧访问计数/监听完成态被清空，OnPhaseEnter("p1") 与零偏移监听再次各派发一次，轮询重新计数。
        // 注意 p1 的 Time(600) 会重新计时；此处只验证重入帧。
        Assert.Equal(["enter.p1", "zero.p1"], Frame(2_000));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(2, interpreter.PhaseState.TransitionCount);
        Assert.Equal(5L, interpreter.Variables["p1Frames"].Int64);
        Assert.Equal(3L, interpreter.Variables["pollCalls"].Int64);

        // t=2100 p1 elapsed=100：重入后的第一帧窗口内，Boss 再次开始读条 5001 -> 访问计数已重置，occurrence=1 再次命中。
        harness.Entities[0] = harness.Entities[0] with { IsCasting = true, CastActionId = 5001u };
        Assert.Equal(["cast.once"], Frame(2_100));
        Assert.Equal(6L, interpreter.Variables["p1Frames"].Int64);
        Assert.Equal(4L, interpreter.Variables["pollCalls"].Int64);
    }

    // ─────────────────────────── 3. 失目标与暂停 ───────────────────────────

    [Fact]
    public void LostTargetPublishesUnknownForecast_AndDoesNotDoubleAdvance()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace B06LostTargetScripts;

            public sealed class LostTargetScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2");
                    plan.DeclareInt("frames", 0);
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                    plan.OnPhaseEnter("p2").UseCommand("enter.p2");
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                    => context.SetInt("frames", context.GetInt("frames") + 1);
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [],
                    [new("p2", TimelinePhaseTrigger.HpBelow(2f, entityDataId: BossDataId))], []),
                new TimelinePhase("p2", "P2", null,
                    [new TimelinePhaseScript(0, 3_000, TimelineWindowFlags.Untargetable)], [], [], []),
            ]));

        using var compiled = CompileJobScript(source, out var plan, schedule);
        using var host = CreateScriptHost(compiled, plan, schedule, "enter.p2");
        var interpreter = Publish(compiled, plan, schedule);
        var harness = new HeadlessCombatHarness();
        harness.Entities.Clear();
        harness.Entities.Add(MakeHarnessBoss());
        harness.CurrentTarget = new CurrentTargetSnapshot(10);

        string[] Frame(long nowMs)
            => ObserveInterpreterFrame(harness, interpreter, host, nowMs, usePreAdvance: true, repeatTick: true);

        // 先建立斜率样本到战斗 elapsed=1500（now=2500，预报有效）。
        for (var elapsed = 250L; elapsed <= 1_500L; elapsed += 250L)
        {
            harness.Entities[0] = MakeHarnessBoss(hpPercent: 10f - elapsed / 1_000f);
            Frame(elapsed + 1_000L);
        }

        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.True(interpreter.DowntimeForecast.IsValid);

        var framesBeforeLoss = interpreter.Variables["frames"].Int64;

        // 失目标：没有可读 HP 的 Boss 实体 -> 预报显式未知，不沿用旧值；重复 Tick 同帧只推进一次（frames 只 +1）。
        harness.Entities.Clear();
        harness.CurrentTarget = new CurrentTargetSnapshot(null);
        Assert.Empty(Frame(2_750));
        Assert.False(interpreter.DowntimeForecast.IsValid);
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(framesBeforeLoss + 1, interpreter.Variables["frames"].Int64);
        Assert.Equal(1_500L, interpreter.PhaseState.PhaseElapsedMs);

        // 继续失目标前进：阶段时钟按墙钟推进，不会重复入段或重复推进；预报仍为未知。
        Assert.Empty(Frame(3_000));
        Assert.False(interpreter.DowntimeForecast.IsValid);
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(framesBeforeLoss + 2, interpreter.Variables["frames"].Int64);
        Assert.Equal(1_750L, interpreter.PhaseState.PhaseElapsedMs);

        // 目标恢复且血量已跌破阈值：转入 p2 且预报未知（新阶段无样本）；enter.p2 恰好一次，重复 Tick 不重放。
        harness.Entities.Add(MakeHarnessBoss(hpPercent: 1.9f));
        harness.CurrentTarget = new CurrentTargetSnapshot(10);
        Assert.Equal(["enter.p2"], Frame(3_250));
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(1, interpreter.PhaseState.TransitionCount);
        Assert.False(interpreter.DowntimeForecast.IsValid);
        Assert.Equal(framesBeforeLoss + 2, interpreter.Variables["frames"].Int64);
    }

    [Fact]
    public void PausedFramesDoNotAdvance_AndResumeDoesNotReplayMissedWindows()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace B06PauseScripts;

            public sealed class PauseWindowScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").UseCommand("enter.p1");
                    plan.AtPhaseTime("p1", 400, 100).UseCommand("p1.window");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.Time(3_000))], []),
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]));

        using var compiled = CompileJobScript(source, out var plan, schedule);
        using var host = CreateScriptHost(compiled, plan, schedule, "enter.p1", "p1.window");
        var interpreter = Publish(compiled, plan, schedule);
        var harness = new HeadlessCombatHarness();
        harness.Entities.Clear();
        harness.Entities.Add(MakeHarnessBoss());
        harness.CurrentTarget = new CurrentTargetSnapshot(10);

        string[] Frame(long nowMs, bool repeatTick = true)
            => ObserveInterpreterFrame(harness, interpreter, host, nowMs, usePreAdvance: true, repeatTick: repeatTick);

        Assert.Equal(["enter.p1"], Frame(1_000));
        Assert.Equal(0L, interpreter.PhaseState.PhaseElapsedMs);
        Assert.Empty(Frame(1_200));
        Assert.Equal(200L, interpreter.PhaseState.PhaseElapsedMs);

        // 暂停：即使时间越过 [400,500) 窗口，阶段状态与预报不再推进，也不派发错过的窗口监听。
        interpreter.SetPaused(true);
        Assert.Empty(Frame(1_400));
        Assert.Empty(Frame(1_600));
        Assert.Empty(Frame(1_800));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(200L, interpreter.PhaseState.PhaseElapsedMs);

        // 恢复：阶段时钟按墙钟继续（t=1900 -> elapsed 900），错过的 [400,500) 不重放。
        interpreter.SetPaused(false);
        Assert.Empty(Frame(1_900));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(900L, interpreter.PhaseState.PhaseElapsedMs);
        Assert.DoesNotContain("p1.window", interpreter.DrainDispatched().ToArray().OfType<NamedCommandInvocationAction>().Select(a => a.Name));
    }

    // ─────────────────────────── 4. 早期策略装载期静态校验 ───────────────────────────

    [Fact]
    public void EarlyPolicyDeclarations_AreStaticallyValidatedAtLoad_WithReasons_AndLegacyScheduleKept()
    {
        var schedule = ReadScheduleFromJson("""
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [ { "id": "p1" } ]
              },
              "earlyPolicies": [
                {
                  "id": "valid-focus",
                  "phaseId": "p1",
                  "conditions": [
                    { "kind": "phaseTimeWindow", "offsetMs": 0, "windowMs": 5000 },
                    { "kind": "perceivedObject", "dataId": 273, "targetable": true }
                  ],
                  "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                },
                { "id": "valid-focus", "phaseId": "p1", "conditions": [], "effects": [ { "kind": "suppressAutoTarget" } ] },
                { "id": "bad-selected-target", "phaseId": "p1", "conditions": [ { "kind": "selectedTarget" } ], "effects": [ { "kind": "targetPreference", "preference": "nearest" } ] },
                { "id": "bad-job-fact", "phaseId": "p1", "conditions": [ { "kind": "jobFact", "name": "gauge" } ], "effects": [ { "kind": "targetPreference", "preference": "nearest" } ] },
                { "id": "bad-command-input", "phaseId": "p1", "conditions": [ { "kind": "command", "reference": "cmd.legacy" } ], "effects": [ { "kind": "targetPreference", "preference": "nearest" } ] },
                { "id": "bad-command-effect", "phaseId": "p1", "conditions": [], "effects": [ { "kind": "command", "reference": "cmd.legacy" } ] },
                { "id": "bad-hotkey-effect", "phaseId": "p1", "conditions": [], "effects": [ { "kind": "hotkey", "reference": "hk.legacy" } ] },
                { "id": "bad-setting-effect", "phaseId": "p1", "conditions": [], "effects": [ { "kind": "settingWrite", "reference": "burst.off" } ] },
                { "id": "bad-callback-effect", "phaseId": "p1", "conditions": [], "effects": [ { "kind": "runtimeCallback", "reference": "Run" } ] },
                { "id": "bad-unknown-input", "phaseId": "p1", "conditions": [ { "kind": "futureMagic" } ], "effects": [ { "kind": "targetPreference", "preference": "nearest" } ] },
                { "id": "bad-phase", "phaseId": "missing", "conditions": [], "effects": [ { "kind": "targetPreference", "preference": "nearest" } ] },
                { "id": "bad-preposition-unbounded", "phaseId": "p1", "conditions": [ { "kind": "perceivedObject", "dataId": 272 } ], "effects": [ { "kind": "prePosition", "x": 0, "z": 0, "phaseBound": false } ] }
              ]
            }
            """);

        const string source = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace B06LegacyScripts;

            public sealed class LegacyWatchScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseEnter("p1").UseCommand("legacy.enter");
                }
            }
            """;

        using var compiled = CompileJobScript(source, out var plan, schedule);
        using var host = CreateScriptHost(compiled, plan, schedule, "legacy.enter");
        var interpreter = Publish(compiled, plan, schedule);

        // 非法声明只停用自身：整份时间轴仍被接受，旧监听照常派发。
        Assert.Equal(["valid-focus"], interpreter.EarlyPolicies.Select(p => p.Id).ToArray());
        Assert.Contains(interpreter.EarlyPolicyDiagnostics, d => d.PolicyId == "valid-focus" && d.IsEnabled);
        Assert.Contains(interpreter.EarlyPolicyDiagnostics, d =>
            d.PolicyId == "valid-focus"
            && d.Reason == TimelineEarlyPolicyRejectionReason.DuplicateId
            && d.Message.Contains("Duplicate", StringComparison.OrdinalIgnoreCase));

        AssertRejected(interpreter, "bad-selected-target", TimelineEarlyPolicyRejectionReason.ForbiddenInput, "selected target");
        AssertRejected(interpreter, "bad-job-fact", TimelineEarlyPolicyRejectionReason.ForbiddenInput, "job fact");
        AssertRejected(interpreter, "bad-command-input", TimelineEarlyPolicyRejectionReason.ForbiddenInput, "command");
        AssertRejected(interpreter, "bad-command-effect", TimelineEarlyPolicyRejectionReason.ForbiddenOutput, "command");
        AssertRejected(interpreter, "bad-hotkey-effect", TimelineEarlyPolicyRejectionReason.ForbiddenOutput, "hotkey");
        AssertRejected(interpreter, "bad-setting-effect", TimelineEarlyPolicyRejectionReason.ForbiddenOutput, "setting");
        AssertRejected(interpreter, "bad-callback-effect", TimelineEarlyPolicyRejectionReason.ForbiddenOutput, "callback");
        AssertRejected(interpreter, "bad-unknown-input", TimelineEarlyPolicyRejectionReason.UnsupportedInput, "futureMagic");
        AssertRejected(interpreter, "bad-phase", TimelineEarlyPolicyRejectionReason.PhaseNotDeclared, "missing");
        AssertRejected(interpreter, "bad-preposition-unbounded", TimelineEarlyPolicyRejectionReason.InvalidEffect, "phaseBound");

        var harness = new HeadlessCombatHarness();
        harness.Entities.Clear();
        harness.Entities.Add(MakeHarnessBoss());
        harness.CurrentTarget = new CurrentTargetSnapshot(10);
        // 旧监听仍在原时点派发一次。
        Assert.Equal(["legacy.enter"], ObserveInterpreterFrame(harness, interpreter, host, 1_000));
    }

    // ─────────────────────────── 5. 早期策略：合法正例与撤销 ───────────────────────────

    [Fact]
    public void EarlyPolicyTargetPreferenceAndPrePosition_ApplyBeforeSelection_AndRevokeWhenWindowEnds()
    {
        WriteEncounter("b06_early_ok", """
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [ { "id": "p1" } ]
              },
              "earlyPolicies": [
                {
                  "id": "focus-add",
                  "phaseId": "p1",
                  "conditions": [
                    { "kind": "phaseTimeWindow", "offsetMs": 0, "windowMs": 1000 },
                    { "kind": "perceivedObject", "dataId": 273, "targetable": true, "isBoss": false }
                  ],
                  "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                },
                {
                  "id": "boss-prepare",
                  "phaseId": "p1",
                  "conditions": [
                    { "kind": "phaseTimeWindow", "offsetMs": 0, "windowMs": 1000 },
                    { "kind": "perceivedObject", "dataId": 272, "targetable": true }
                  ],
                  "effects": [
                    { "kind": "prePosition", "anchorAtPerceivedObject": true, "toleranceYalms": 2.0, "maxDetourYalms": 0, "ttlMs": 5000, "phaseBound": true }
                  ]
                }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        RecordingTurretChannel? turret = null;
        var preTargets = new List<ulong?>();
        var postTargets = new List<ulong?>();
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
            var channel = new RecordingTurretChannel();
            turret = channel;
            services.AddSingleton<ITimelineTurretGuidanceChannel>(channel);
            services.AddSingleton<IPreTargetFrameConsumer>(new RecordingConsumer(frame => preTargets.Add(frame.CurrentTarget.ObjectId)));
            services.AddSingleton<ICombatFrameConsumer>(new RecordingConsumer(frame => postTargets.Add(frame.CurrentTarget.ObjectId)));
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;
        config.TargetSelector.KeepCurrentTarget = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        // 用插件 DI 单例解释器驱动真实 ProcessFrame。
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06");

        // 第 1 帧（p1 elapsed=0）：早期策略在选敌前生效 -> 选前当前目标是 Boss(A)，选后切到 Add(B)。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        StepCombatFrame(provider, world, routine, interpreter);

        Assert.Equal(BossObjectId, Assert.Single(preTargets));
        Assert.Equal(AddObjectId, Assert.Single(postTargets));
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);
        Assert.Contains(selector!.Events, e => e == "priority:LowestCurrentHp");
        Assert.True(selector.Events.IndexOf("priority:LowestCurrentHp") < selector.Events.IndexOf("select"));
        Assert.Single(selector.PriorityCalls, c => c == TimelineTargetPriority.LowestCurrentHp);

        // 可撤销预站位：以感知到的 Boss 位置为锚点写入通道，阶段绑定且可 TTL 撤销。
        var hint = Assert.Single(turret!.PrePositions);
        Assert.True(hint.Active);
        Assert.Equal(new Vector3(0f, 0f, 4f), hint.AnchorYalms);
        Assert.Equal(2.0f, hint.ToleranceYalms);
        Assert.True(hint.PhaseBound);

        // 第 2 帧（p1 elapsed=1200 > 窗口 1000）：策略条件不再成立 -> 撤销优先级覆写与预站位；
        // 默认 Nearest 选回更近的 Boss，不沿用上一帧的早期策略。
        world.Advance(1_200);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1_450 });
        StepCombatFrame(provider, world, routine, interpreter);

        Assert.Equal(TimelineTargetPriority.Default, selector.PriorityCalls[^1]);
        Assert.True(turret.ClearPrePositionCalls >= 1);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
    }

    [Fact]
    public void EarlyPolicySuppressAutoTarget_PreventsSwitchUntilWindowEndsAndRevokes()
    {
        WriteEncounter("b06_early_suppress", """
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [ { "id": "p1" } ]
              },
              "earlyPolicies": [
                {
                  "id": "hold-auto",
                  "phaseId": "p1",
                  "conditions": [ { "kind": "phaseTimeWindow", "offsetMs": 0, "windowMs": 1000 } ],
                  "effects": [ { "kind": "suppressAutoTarget" } ]
                }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 10f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 4f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06");

        // 窗口内：自动选敌被暂缓，尽管更近的 Add 可切也保持 Boss。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
        Assert.Contains(selector!.Events, e => e == "suspend:True");

        // 窗口结束：早期暂缓被撤销，自动选敌恢复并切到更近的 Add。
        world.Advance(1_200);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1_450 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Contains(selector.Events, e => e == "suspend:False");
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);
    }

    [Fact]
    public void EarlyPolicy_YieldsToManualHoldAndUntargetableObject()
    {
        WriteEncounter("b06_early_manual", """
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [ { "id": "p1" } ]
              },
              "earlyPolicies": [
                {
                  "id": "focus-add",
                  "phaseId": "p1",
                  "conditions": [ { "kind": "perceivedObject", "dataId": 273, "targetable": true } ],
                  "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06");

        // 第 1 帧：策略生效，切到低血量 Add。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);

        // 玩家手锁：外部把当前目标切回 Boss（非程序切换），手动宽限期内早期策略让权，不再抢切。
        world.Advance(200);
        world.SetCurrentTarget(BossObjectId);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 450 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);

        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 950 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);

        // 手动宽限期（1200ms）结束后：策略重新生效，切回低血量 Add。
        world.Advance(1_100);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_050 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);

        // 感知对象不可选：条件不成立 -> 撤销优先级覆写并让位，自动选敌回到最近可选目标 Boss。
        Assert.True(world.TryUpdateEntity(AddObjectId, entity => entity with
        {
            Snapshot = entity.Snapshot with { IsTargetable = false }
        }));
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_300 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal(TimelineTargetPriority.Default, selector!.PriorityCalls[^1]);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
    }

    [Fact]
    public void PhaseChange_ClearsOldEarlyPolicyOverrideBeforeSelection()
    {
        WriteEncounter("b06_early_phase_clear", """
            {
              "lengthMs": 120000,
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
              },
              "earlyPolicies": [
                {
                  "id": "focus-add-p1",
                  "phaseId": "p1",
                  "conditions": [ { "kind": "perceivedObject", "dataId": 273, "targetable": true } ],
                  "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06");

        // p1 首帧（elapsed=0）：早期策略在选敌前生效，切到低血量 Add。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);
        var priorityCallsInP1 = selector!.PriorityCalls.Count;

        // 进入 p2 的当帧（p1 elapsed=500）：旧阶段作用域覆写先被撤销，p1 早期策略不再生效；
        // 同一帧选敌按用户默认 Nearest 立即选回更近的 Boss，而不是沿用旧阶段的 LowestCurrentHp。
        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 750 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(1, interpreter.PhaseState.TransitionCount);
        Assert.Equal(priorityCallsInP1, selector.PriorityCalls.Count);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
    }

    // ─────────────────────────── 6. 机制抑制、旧回调与外部轮询 ───────────────────────────

    [Fact]
    public void OldCallback_ReadsLastPublishedFact_AndFreezesPostSelectionB_WithoutSecondRound()
    {
        WriteTimelineWithJobScript(
            encounterId: "b06_old_callback",
            rotationId: "b06",
            scheduleJson: """
                {
                  "lengthMs": 120000,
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
                  },
                  "earlyPolicies": [
                    {
                      "id": "focus-add-p2",
                      "phaseId": "p2",
                      "conditions": [ { "kind": "perceivedObject", "dataId": 273, "targetable": true } ],
                      "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                    }
                  ]
                }
                """,
            scriptSource: """
                using AEAssist4.CombatRoutine.Contracts;

                namespace B06OldCallbackScripts;

                public sealed class OldCallbackScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1", "p2");
                        plan.DeclareInt("seq", 0);
                        plan.DeclareInt("sawSeq", -1);
                        plan.DeclareInt("sawTarget", 0);
                        plan.DeclareInt("entered", 0);
                        plan.DeclareInt("p2Frames", 0);
                        plan.OnPhaseFrame("p1").Run(OnP1Frame);
                        plan.OnPhaseEnter("p2").Run(OnEnterP2);
                        plan.OnPhaseFrame("p2").Run(OnP2Frame);
                        plan.AtPhaseTime("p2", 400, 300).UseCommand("p2.window");
                    }

                    private static void OnP1Frame(in CombatFrame frame, ITimelineJobContext context)
                        => context.SetInt("seq", context.GetInt("seq") + 1);

                    private static void OnEnterP2(in CombatFrame frame, ITimelineJobContext context)
                    {
                        context.SetInt("entered", context.GetInt("entered") + 1);
                        context.SetInt("sawSeq", context.GetInt("seq"));
                        context.SetInt("sawTarget", (long)(frame.CurrentTarget.ObjectId ?? 0UL));
                        context.RequestTarget(900UL, ttlMs: 5_000);
                        context.InvokeCommand("freeze.current");
                    }

                    private static void OnP2Frame(in CombatFrame frame, ITimelineJobContext context)
                        => context.SetInt("p2Frames", context.GetInt("p2Frames") + 1);
                }
                """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var hints = new CountingWorldHintsProvider();
        var commands = new List<string>();
        var priorityResults = new List<PriorityRequestResult>();
        CombatRoutineService? service = null;

        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
            services.AddSingleton<IWorldHintsProvider>(hints);
            services.AddSingleton<TimelineSessionCoordinator>(sp => new TimelineSessionCoordinator(
                sp.GetRequiredService<EncounterTimelineLoader>(),
                sp.GetRequiredService<IDalamudPluginInterface>(),
                sp.GetRequiredService<CombatTimelineService>(),
                pathLayout: sp.GetRequiredService<RuntimePathLayout>(),
                configuration: sp.GetRequiredService<Configuration>(),
                targetSelector: sp.GetRequiredService<ICombatFrameTargetSelector>()));
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        service = provider.GetRequiredService<CombatRoutineService>();
        var routine = service;
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        var actionKey = new ActionCatalogKey("b06.main");
        InstallHostileRotation(routine, actionKey, InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06", commandNames: ["freeze.current", "p2.window"]);

        var dispatcher = new CapturingDispatcher((name, _) =>
        {
            commands.Add(name);
            if (name == "freeze.current")
            {
                var template = new PriorityRequestTemplate(
                    "freeze.current", actionKey, ActionLane.Gcd, PriorityClass.Forced, 100,
                    ActionTarget.CurrentTarget, WeaveTiming.Asap, 3_000, null, "freeze.current",
                    PriorityInterruptionPolicy.InterruptPlan);
                priorityResults.Add(service!.SubmitPriorityRequest(template, InvocationKind.Timeline, "freeze.current"));
            }
        });

        void Step(long t)
        {
            world.SetEncounter(world.Encounter with { CombatElapsedMs = t });
            routine.ProcessFrame(provider.GetRequiredService<CombatRoutineHotkeys>(), interpreter, dispatcher);
        }

        // p1 两帧：OnPhaseFrame("p1") 将 seq 从 0 推到 2；选敌保持 Boss。
        world.Advance(250);
        Step(250);
        world.Advance(250);
        Step(500);
        Assert.Equal(2L, interpreter.Variables["seq"].Int64);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
        Assert.Equal(2, hints.EvaluateCalls); // 每帧外部提示只读一次

        // 转阶段帧（p1 elapsed=500 -> p2）：新阶段早期策略在选敌前生效 -> 选后 B(Add)；
        // 旧回调留在原时点（选后）读取上帧事实 seq=2、看到当前目标 B、请求当前目标冻结并调用命令。
        world.Advance(400);
        Step(900);
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);
        Assert.Equal(2L, interpreter.Variables["sawSeq"].Int64);
        Assert.Equal((long)AddObjectId, interpreter.Variables["sawTarget"].Int64);
        Assert.Equal(1L, interpreter.Variables["entered"].Int64);
        Assert.Equal(3, hints.EvaluateCalls); // 本帧仍只读一次
        Assert.Equal(["freeze.current"], commands);

        // 冻结的是选后 B（不是选前 A）：优先请求被受理并落成一个冻结目标为 B 的 attempt。
        var result = Assert.Single(priorityResults);
        Assert.True(result.Outcome == PriorityRequestSubmitOutcome.Accepted, $"freeze.current was {result.Outcome}/{result.Reason}");
        var frozenAttempt = Assert.Single(routine.Snapshot.Attempts, a => a.ActionKey == actionKey);
        Assert.Equal(AddObjectId, frozenAttempt.TargetObjectId);

        // 本次选敌已过：RequestTarget(900=Boss A) 不在同帧启动第二轮选敌，本帧目标仍是 B。
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);

        // 下一次有效选敌开始考虑旧 RequestTarget：切到 Boss。
        world.Advance(250);
        Step(1_150);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
        Assert.Equal(4, hints.EvaluateCalls);

        // p2 帧回调在 t=1150 跑过一次；t=1400 落在 [400,700) 窗口内但机制抑制 SuppressActions=true：
        // 本次暂停不提前派发旧回调/窗口命令，也不应用早期策略（Override 调用不增加），外部提示仍只读一次。
        var priorityCallsBeforeSuppress = selector!.PriorityCalls.Count;
        var p2FramesBeforeSuppress = interpreter.Variables["p2Frames"].Int64;
        hints.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            SuppressActions: true);
        world.Advance(250);
        Step(1_400);
        Assert.Equal(5, hints.EvaluateCalls);
        Assert.Equal(p2FramesBeforeSuppress, interpreter.Variables["p2Frames"].Int64);
        Assert.Equal(priorityCallsBeforeSuppress, selector.PriorityCalls.Count);
        Assert.DoesNotContain("p2.window", commands);

        // 抑制解除后的下一帧：错过的 [400,700) 窗口不重放；旧帧回调恢复（只在原时点每帧一次）。
        hints.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            SuppressActions: false);
        world.Advance(250);
        Step(1_650);
        Assert.Equal(6, hints.EvaluateCalls);
        Assert.Equal(p2FramesBeforeSuppress + 1, interpreter.Variables["p2Frames"].Int64);
        Assert.DoesNotContain("p2.window", commands);
    }

    [Fact]
    public void MechanicSuppression_DoesNotApplyEarlyPolicies_AndResumesNextFrame()
    {
        WriteEncounter("b06_early_suppressed", """
            {
              "lengthMs": 120000,
              "phaseGraph": {
                "initialPhaseId": "p1",
                "phases": [ { "id": "p1" } ]
              },
              "earlyPolicies": [
                {
                  "id": "focus-add",
                  "phaseId": "p1",
                  "conditions": [ { "kind": "perceivedObject", "dataId": 273, "targetable": true } ],
                  "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var hints = new CountingWorldHintsProvider();
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp));
                return selector;
            });
            services.AddSingleton<IWorldHintsProvider>(hints);
            services.AddSingleton<TimelineSessionCoordinator>(sp => new TimelineSessionCoordinator(
                sp.GetRequiredService<EncounterTimelineLoader>(),
                sp.GetRequiredService<IDalamudPluginInterface>(),
                sp.GetRequiredService<CombatTimelineService>(),
                pathLayout: sp.GetRequiredService<RuntimePathLayout>(),
                configuration: sp.GetRequiredService<Configuration>(),
                targetSelector: sp.GetRequiredService<ICombatFrameTargetSelector>()));
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06");

        // 机制抑制（禁打）：本次暂停，早期策略不提前派发/不写入优先级覆写，目标也不切换。
        hints.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            SuppressActions: true);
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Empty(selector!.PriorityCalls);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
        Assert.Equal(1, hints.EvaluateCalls);

        // 下一帧抑制解除：早期策略恢复正常选前生效，切到低血量 Add；外部提示仍每帧只读一次。
        hints.NextOutput = new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, IsPositionSafe = true },
            SuppressActions: false);
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 500 });
        StepCombatFrame(provider, world, routine, interpreter);
        Assert.Contains(TimelineTargetPriority.LowestCurrentHp, selector!.PriorityCalls);
        Assert.Equal(AddObjectId, world.CurrentTargetObjectId);
        Assert.Equal(2, hints.EvaluateCalls);
    }

    // ─────────────────────────── 7. 早期策略失败回退旧调度 ───────────────────────────

    [Fact]
    public void EarlyPolicyRuntimeFailure_DisablesOnlyThatPolicy_AndKeepsLegacySchedule()
    {
        WriteTimelineWithJobScript(
            encounterId: "b06_early_fail",
            rotationId: "b06",
            scheduleJson: """
                {
                  "lengthMs": 120000,
                  "phaseGraph": {
                    "initialPhaseId": "p1",
                    "phases": [ { "id": "p1" } ]
                  },
                  "earlyPolicies": [
                    {
                      "id": "fail-priority",
                      "phaseId": "p1",
                      "conditions": [ { "kind": "perceivedObject", "dataId": 273, "targetable": true } ],
                      "effects": [ { "kind": "targetPreference", "preference": "lowestCurrentHp" } ]
                    }
                  ]
                }
                """,
            scriptSource: """
                using AEAssist4.CombatRoutine.Contracts;

                namespace B06FailScripts;

                public sealed class LegacyScheduleScript : ITimelineJobScript
                {
                    public void Configure(ITimelineJobPlan plan)
                    {
                        plan.Phases("p1");
                        plan.OnPhaseEnter("p1").UseCommand("legacy.enter");
                    }
                }
                """);

        var world = new SimulatedCombatWorld();
        RecordingTargetSelector? selector = null;
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<ICombatFrameTargetSelector>(sp =>
            {
                selector = new RecordingTargetSelector(CreateRealTargetSelector(sp))
                {
                    ThrowOnPriorityOverride = true,
                };
                return selector;
            });
            services.AddSingleton<TimelineSessionCoordinator>(sp => new TimelineSessionCoordinator(
                sp.GetRequiredService<EncounterTimelineLoader>(),
                sp.GetRequiredService<IDalamudPluginInterface>(),
                sp.GetRequiredService<CombatTimelineService>(),
                pathLayout: sp.GetRequiredService<RuntimePathLayout>(),
                configuration: sp.GetRequiredService<Configuration>(),
                targetSelector: sp.GetRequiredService<ICombatFrameTargetSelector>()));
        });
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var interpreter = provider.GetRequiredService<TimelineInterpreter>();
        SetupInDuty(world);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, BossDataId, new Vector3(0f, 0f, 4f), hp: 100_000, isBoss: true), "Boss"),
            new SimEntity(MakeHostile(AddObjectId, AddDataId, new Vector3(0f, 0f, 10f), hp: 10_000), "Add"),
        ]);
        world.SetCurrentTarget(BossObjectId);
        InstallHostileRotation(routine, new ActionCatalogKey("b06.main"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            returnNoDecision: true, rotationId: "b06", commandNames: ["legacy.enter"]);
        var dispatcher = new CapturingDispatcher();

        // 第 1 帧：早期策略应用抛错 -> 该策略被停用并记录 RuntimeFailure，旧监听/旧调度照常执行，选敌回退默认。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 250 });
        routine.ProcessFrame(provider.GetRequiredService<CombatRoutineHotkeys>(), interpreter, dispatcher);

        Assert.Empty(interpreter.EarlyPolicies);
        var failure = Assert.Single(interpreter.EarlyPolicyDiagnostics, d => d.PolicyId == "fail-priority" && !d.IsEnabled);
        Assert.Equal(TimelineEarlyPolicyRejectionReason.RuntimeFailure, failure.Reason);
        Assert.Contains("SetTimelinePriorityOverride", failure.Message);
        Assert.Equal(1, selector!.PriorityAttempts);
        Assert.Equal(BossObjectId, world.CurrentTargetObjectId);
        Assert.Equal(["legacy.enter"], dispatcher.Commands);

        // 第 2 帧：策略已停用，不再尝试覆盖；旧监听不重复派发。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 500 });
        routine.ProcessFrame(provider.GetRequiredService<CombatRoutineHotkeys>(), interpreter, dispatcher);
        Assert.Equal(1, selector.PriorityAttempts);
        Assert.Equal(["legacy.enter"], dispatcher.Commands);
    }

    // ─────────────────────────── helpers ───────────────────────────

    private readonly record struct Observation(
        long SampledAtMs,
        long Run,
        string PhaseId,
        int TransitionCount,
        bool ForecastValid,
        long ForecastDowntimeAtMs,
        long? NextDowntimeInMs,
        ulong TargetId);

    private static Observation ObservationFromSnapshot(CombatTimelineService snapshot, long sampledAtMs) => new(
        sampledAtMs,
        snapshot.RunGeneration,
        snapshot.PhaseState.PhaseId ?? string.Empty,
        snapshot.PhaseState.TransitionCount,
        snapshot.DowntimeForecast.IsValid,
        snapshot.DowntimeForecast.IsValid ? snapshot.DowntimeForecast.DowntimeAtMs : 0L,
        null,
        0UL);

    private static void AssertRejected(
        TimelineInterpreter interpreter,
        string policyId,
        TimelineEarlyPolicyRejectionReason expected,
        string expectedMessageFragment)
    {
        var diagnostic = Assert.Single(interpreter.EarlyPolicyDiagnostics, d => d.PolicyId == policyId);
        Assert.Equal(expected, diagnostic.Reason);
        Assert.Contains(expectedMessageFragment, diagnostic.Message, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(interpreter.EarlyPolicies, p => string.Equals(p.Id, policyId, StringComparison.Ordinal));
    }

    private static TimelineSchedule ReadScheduleFromJson(string scheduleJson)
    {
        using var doc = JsonDocument.Parse(scheduleJson);
        return TimelineScheduleReader.Read(doc.RootElement, "<inline>");
    }

    private static TargetSelectorService CreateRealTargetSelector(IServiceProvider sp)
        => new(
            sp.GetRequiredService<Configuration>(),
            sp.GetRequiredService<IMemApiTarget>(),
            Array.Empty<IDutyTargetRule>(),
            sp.GetRequiredService<CombatTimelineService>());

    private ServiceProvider BuildProvider(
        SimulatedCombatWorld world,
        out Configuration config,
        Action<IServiceCollection>? configureServices = null)
    {
        var host = new MockDalamudHost(world);
        _hosts.Add(host);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.DataRootOverride = _rootDir;
        services.AddSingleton(config);
        configureServices?.Invoke(services);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    private void WriteEncounter(string id, string scheduleJson)
    {
        var dir = TimelinePackTestFixture.DutyTimelineDir(_rootDir, id);
        Directory.CreateDirectory(dir);
        File.WriteAllText(Path.Combine(dir, "encounter.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "{{id}}",
              "territoryId": {{Territory}},
              "title": "{{id}}",
              "schedule": {{scheduleJson}}
            }
            """);
        TimelinePackTestFixture.EnsureIndex(_rootDir, Territory);
    }

    private void WriteTimelineWithJobScript(string encounterId, string rotationId, string scheduleJson, string scriptSource)
    {
        var encounterDir = TimelinePackTestFixture.DutyTimelineDir(_rootDir, encounterId);
        Directory.CreateDirectory(encounterDir);
        var encounterPath = Path.Combine(encounterDir, "encounter.json");
        var encounterJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "{{encounterId}}",
              "territoryId": {{Territory}},
              "title": "{{encounterId}}",
              "schedule": {{scheduleJson}}
            }
            """;
        File.WriteAllText(encounterPath, encounterJson);
        using var doc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(doc.RootElement.GetProperty("schedule"), encounterPath));

        var jobDir = TimelinePackTestFixture.JobDir(_rootDir, encounterId, rotationId);
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "Script.cs"), scriptSource);
        File.WriteAllText(Path.Combine(jobDir, $"{encounterId}.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "{{rotationId}}",
              "encounterId": "{{encounterId}}",
              "encounterHash": "{{hash}}",
              "scripts": [ "scripts/Script.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(_rootDir, Territory);
    }

    private static void SetupInDuty(SimulatedCombatWorld world, bool inCombat = true)
    {
        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = Vector3.Zero,
            IsDead = false,
        });
        world.SetEncounter(default(EncounterSnapshot) with
        {
            TerritoryId = Territory,
            InCombat = inCombat,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
        });
    }

    private static EntitySnapshot MakeHostile(ulong id, uint dataId, Vector3 pos, uint hp = 100_000, bool isBoss = false) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f, null, false, null, null,
            true, true, false, true, hp, hp, null, null, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = isBoss,
        };

    private static EntitySnapshot MakeHarnessBoss(float hpPercent = 10f)
    {
        var maxHp = 100_000u;
        var hp = (uint)(maxHp * hpPercent / 100f);
        return new EntitySnapshot(10UL, BossDataId, CombatEntityCategory.Hostile, new Vector3(0f, 0f, 5f), 1f, 0f,
            IsMoving: false, IsCasting: false, CastActionId: null, CastRemainingMs: null,
            IsTargetable: true, IsHostile: true, IsDead: false, InCombat: true,
            CurrentHp: hp, MaxHp: maxHp, CurrentMp: 0, MaxMp: 0, CurrentTargetObjectId: null)
        {
            IsBoss = true,
        };
    }

    private static void StepCombatFrame(
        ServiceProvider provider,
        SimulatedCombatWorld world,
        CombatRoutineService routine,
        TimelineInterpreter timeline)
    {
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            timeline,
            provider.GetRequiredService<IBindingDispatcher>());
    }

    private static void InstallHostileRotation(
        CombatRoutineService service,
        ActionCatalogKey key,
        uint actionId,
        ContractActionKind kind,
        JobId job,
        Action<ICombatFrame>? onResolve = null,
        bool returnNoDecision = false,
        string rotationId = "b06",
        string[]? commandNames = null)
    {
        var sessionKey = PackageSessionKey.Create($"b06-{key.Value}");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(key, kind, actionId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (frame, _) =>
        {
            onResolve?.Invoke(frame);
            if (returnNoDecision)
                return ResolverResult.NoDecision;
            return frame.CurrentTarget.ObjectId is > 0
                ? (kind == ContractActionKind.Gcd ? IntentBuild.Gcd(key) : IntentBuild.Ogcd(key))
                : ResolverResult.NoDecision;
        };
        var lane = kind == ContractActionKind.Gcd ? ResolverLane.Gcd : ResolverLane.Ogcd;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(lane, "primary", resolve)
            .Freeze();
        var declaredCommands = (commandNames ?? []).Select(static n => new Command(n)).ToArray();
        NamedCommandCallback commandHandler = static (_, _) => NamedCommandResult.Rejected;
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("b06.pkg"), new RotationId(rotationId)),
            rotationId,
            "test",
            [job],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            Commands: declaredCommands,
            ActionCatalog: catalog);
        var commandCallbacks = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        foreach (var command in declaredCommands)
            commandCallbacks[command.Name] = registry.Register(sessionKey, PackageCallbackKind.NamedCommand, commandHandler);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                [$"{lane}:primary"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = commandCallbacks,
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("b06", "b06.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private static CompiledTimelineScript CompileJobScript(string source, out TimelineCompiledJobPlan plan, TimelineSchedule schedule)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Script.cs");
        File.WriteAllText(path, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Script.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        var extraction = TimelineScriptPlanExtractor.Extract(compile.Compiled!, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        plan = extraction.Plan!;
        return compile.Compiled!;
    }

    private static TimelineScriptHost CreateScriptHost(
        CompiledTimelineScript compiled,
        TimelineCompiledJobPlan plan,
        TimelineSchedule schedule,
        params string[] commandNames)
        => new(
            compiled,
            plan,
            schedule,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(commandNames, StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal));

    private static TimelineInterpreter Publish(CompiledTimelineScript compiled, TimelineCompiledJobPlan plan, TimelineSchedule schedule)
    {
        var owner = PackageSessionKey.Create("test");
        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["Script.cs"], plan, compiled), owner));
        return interpreter;
    }

    private static string[] ObserveInterpreterFrame(
        HeadlessCombatHarness harness,
        TimelineInterpreter interpreter,
        TimelineScriptHost? host,
        long nowMs,
        bool usePreAdvance = true,
        bool repeatTick = false,
        bool inCombat = true)
    {
        harness.NowMs = nowMs;
        harness.Encounter = new EncounterSnapshot(inCombat, inCombat ? Math.Max(0, nowMs - 1000) : 0, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100);
        var emitted = new List<string>();
        Assert.True(harness.Publish(frame =>
        {
            if (usePreAdvance)
                interpreter.TryPreAdvancePhase(in frame, null, out _, out _);
            interpreter.Tick(in frame, null, host);
            CollectCommands(interpreter, host, emitted);
            if (repeatTick)
            {
                interpreter.Tick(in frame, null, host);
                CollectCommands(interpreter, host, emitted);
            }
        }));
        return emitted.ToArray();
    }

    private static void CollectCommands(TimelineInterpreter interpreter, TimelineScriptHost? host, List<string> into)
    {
        foreach (var action in interpreter.DrainDispatched())
        {
            if (action is NamedCommandInvocationAction command)
                into.Add(command.Name);
        }
        if (host is null)
            return;
        for (var i = 0; i < host.PendingCommands.Count; i++)
            into.Add(host.PendingCommands[i]);
        host.ClearBufferedOutputs();
    }

    private sealed class RecordingConsumer(Action<CombatFrame> onFrame) : IPreTargetFrameConsumer, ICombatFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);
        public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);
        public void OnFrameUnavailable() { }
    }

    private sealed class CapturingDispatcher(Action<string, IReadOnlyDictionary<string, TimelineValue>?>? onCommand = null) : IBindingDispatcher
    {
        public List<string> Commands { get; } = [];

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => Dispatch(binding, sessionKey, invokerKey, null);

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
        {
            if (binding.Kind == BindingKind.Command)
            {
                Commands.Add(binding.Name);
                onCommand?.Invoke(binding.Name, arguments);
            }
            return new(BindingDispatchOutcome.Accepted);
        }
    }

    private sealed class CountingWorldHintsProvider : IWorldHintsProvider
    {
        public int Priority => 10;
        public int EvaluateCalls { get; private set; }
        public WorldHintsFrameOutput NextOutput { get; set; }

        public bool IsActiveFor(in CombatFrame frame) => true;

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            EvaluateCalls++;
            return NextOutput;
        }

        public bool IsPositionSafe(in CombatFrame frame, Vector3 destination) => true;
        public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to) => true;
        public void Reset() { }
    }

    private sealed class RecordingTurretChannel : ITimelineTurretGuidanceChannel
    {
        private readonly TimelineTurretGuidanceChannel _inner = new();

        public List<TurretPrePositionHint> PrePositions { get; } = [];
        public int ClearPrePositionCalls { get; private set; }
        public bool ClearedByCircuitBreaker => _inner.ClearedByCircuitBreaker;
        public long LastWrittenAtMs => _inner.LastWrittenAtMs;
        public long RunGeneration => _inner.RunGeneration;

        public void SetPrePosition(in TurretPrePositionHint hint, long nowMs, long runGeneration)
        {
            PrePositions.Add(hint);
            _inner.SetPrePosition(in hint, nowMs, runGeneration);
        }

        public void ClearPrePosition()
        {
            ClearPrePositionCalls++;
            _inner.ClearPrePosition();
        }

        public void SetHoldPolicy(in TurretHoldPolicyHint hint, long nowMs, long runGeneration) => _inner.SetHoldPolicy(in hint, nowMs, runGeneration);
        public void SetPreferredAmAllies(in PreferredAmAlliesHint hint, long nowMs, long runGeneration) => _inner.SetPreferredAmAllies(in hint, nowMs, runGeneration);
        public bool TryGetPrePosition(long nowMs, out TurretPrePositionHint hint) => _inner.TryGetPrePosition(nowMs, out hint);
        public bool TryGetHoldPolicy(long nowMs, out TurretHoldPolicyHint hint) => _inner.TryGetHoldPolicy(nowMs, out hint);
        public bool TryGetPreferredAmAllies(long nowMs, out PreferredAmAlliesHint hint) => _inner.TryGetPreferredAmAllies(nowMs, out hint);
        public void ClearPhaseBound() => _inner.ClearPhaseBound();
        public void ClearAll(bool clearedByCircuitBreaker = false) => _inner.ClearAll(clearedByCircuitBreaker);
    }

    private sealed class RecordingTargetSelector(ICombatFrameTargetSelector inner) : ICombatFrameTargetSelector
    {
        public bool ThrowOnPriorityOverride { get; init; }
        public List<string> Events { get; } = [];
        public List<TimelineTargetPriority> PriorityCalls { get; } = [];
        public List<bool> SuspendCalls { get; } = [];
        public int PriorityAttempts { get; private set; }

        public bool TrySelectTarget(in CombatFrame frame, out ulong selectedObjectId) => TrySelectTarget(in frame, null, 0, out selectedObjectId, out _);

        public bool TrySelectTarget(in CombatFrame frame, IAoeTargetingProvider? aoe, long epoch, out ulong selectedObjectId, out AoeTargetingDecision aoeDecision)
        {
            var switched = inner.TrySelectTarget(in frame, aoe, epoch, out selectedObjectId, out aoeDecision);
            if (switched)
                Events.Add("select");
            return switched;
        }

        public void SetTimelineAutoTargetSuspended(bool suspended, bool phaseBound)
        {
            SuspendCalls.Add(suspended);
            Events.Add($"suspend:{suspended}");
            inner.SetTimelineAutoTargetSuspended(suspended, phaseBound);
        }

        public void SetExternalSuspendAutoTarget(bool suspended) => inner.SetExternalSuspendAutoTarget(suspended);
        public bool IsExternalAutoTargetSuspended => inner.IsExternalAutoTargetSuspended;

        public void SetTimelinePriorityOverride(TimelineTargetPriority priority, bool phaseBound)
        {
            PriorityCalls.Add(priority);
            Events.Add($"priority:{priority}");
            if (priority != TimelineTargetPriority.Default)
            {
                PriorityAttempts++;
                if (ThrowOnPriorityOverride)
                    throw new InvalidOperationException("injected early-policy priority override failure");
            }
            inner.SetTimelinePriorityOverride(priority, phaseBound);
        }

        public void SetTimelineRequestedTarget(ulong entityObjectId, long expiresAtMs)
        {
            Events.Add($"requested:{entityObjectId}");
            inner.SetTimelineRequestedTarget(entityObjectId, expiresAtMs);
        }

        public void SetTimelineTargetSwitchPolicy(TimelineTargetSwitchPolicy policy, float maxRangeYalms = 0f, bool phaseBound = true)
            => inner.SetTimelineTargetSwitchPolicy(policy, maxRangeYalms, phaseBound);

        public void ClearTimelinePhaseBoundOverrides() => inner.ClearTimelinePhaseBoundOverrides();
        public void ClearAllTimelineOverrides() => inner.ClearAllTimelineOverrides();
        public void SetTimelineSchedule(TimelineSchedule? schedule) => inner.SetTimelineSchedule(schedule);
        public bool LastSwitchTriggeredByDutyRule => inner.LastSwitchTriggeredByDutyRule;
        public string? LastSwitchDutyRuleNameKey => inner.LastSwitchDutyRuleNameKey;
    }
}
