using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using AEAssist4.TargetSelector;
using AEAssist4.Scripting;
using Dalamud.Game.Text;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Wave 2A 时间轴宿主运行时能力回归测试：
/// 覆盖 WeatherChanged、选项与候选持久化、倒计时/OnPullInit、HoldBurst 与 Forced 解耦、
/// TargetSelector 联动、host.sprint 与 aoe.on/off、RetryUntilWindowEnd、切段清队列与调试跳段、
/// VoiceLine 聊天接入、限流 Notify 与 OnStatusRemoved。
/// </summary>
public sealed class TimelineV4Wave2RuntimeTests
{
    private const uint TestTerritoryId = 1238;

    [Fact]
    public void WeatherChanged_TransitionsOnEdgeCountsOccurrencesResetsOnWipeAndWorksWithSimulation()
    {
        var graph = new TimelinePhaseGraph("p1",
        [
            new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.WeatherChanged(35))], []),
            new TimelinePhase("p2", "P2", null, [], [], [new("p3", TimelinePhaseTrigger.WeatherChanged(105, occurrence: 2))], []),
            new TimelinePhase("p3", "P3", null, [], [], [], []),
        ]);

        var tracker = new EncounterPhaseTracker();
        tracker.SetGraph(graph);

        var world = new SimulatedCombatWorld();
        world.SetHeader(TestTerritoryId, 1);
        world.SetEncounter(world.Encounter with { InCombat = true, WeatherId = 35 });

        CombatFrame SampleFrame(long atMs)
        {
            world.TryReadEncounter(out var enc);
            return MakeFrame(atMs, inCombat: enc.InCombat == true, encounterOverride: enc);
        }

        // 首帧天气已是 35：仅初始化基线，不应误触发边沿切换。
        var s1 = tracker.Tick(SampleFrame(1000));
        Assert.Equal("p1", s1.PhaseId);

        // 切换到 2 再切回 35 才触发 p1 -> p2。
        world.SetWeather(2);
        Assert.Equal("p1", tracker.Tick(SampleFrame(1100)).PhaseId);

        world.SetWeather(35);
        var s2 = tracker.Tick(SampleFrame(1200));
        Assert.Equal("p2", s2.PhaseId);
        Assert.Equal(1, s2.TransitionCount);

        // Occurrence = 2：第 1 次切到 105 留在 p2，再经历 2 -> 105 切到 p3。
        world.SetWeather(105);
        Assert.Equal("p2", tracker.Tick(SampleFrame(1300)).PhaseId);
        Assert.Equal("p2", tracker.Tick(SampleFrame(1400)).PhaseId);

        world.SetWeather(2);
        Assert.Equal("p2", tracker.Tick(SampleFrame(1500)).PhaseId);

        world.SetWeather(105);
        var s3 = tracker.Tick(SampleFrame(1600));
        Assert.Equal("p3", s3.PhaseId);
        Assert.Equal(2, s3.TransitionCount);

        // 脱战复位：清空阶段与天气基线；重新进战若初始天气已是 35 不误触发。
        world.SetEncounter(world.Encounter with { InCombat = false, WeatherId = 35 });
        Assert.Equal("p1", tracker.Tick(SampleFrame(1700)).PhaseId);

        world.SetEncounter(world.Encounter with { InCombat = true, WeatherId = 35 });
        Assert.Equal("p1", tracker.Tick(SampleFrame(1800)).PhaseId);
    }

    [Fact]
    public async Task DeclareOptionAndSelectTimeline_PersistAndFallbackSafely()
    {
        using var dir = new TemporaryDirectory();
        var encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "fru",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "name": "P1" }
                  ]
                }
              }
            }
            """;
        var encDirA = TimelinePackTestFixture.DutyTimelineDir(dir.Path, "fru-a");
        var encDirB = TimelinePackTestFixture.DutyTimelineDir(dir.Path, "fru-b");
        Directory.CreateDirectory(encDirA);
        Directory.CreateDirectory(encDirB);
        var encounterPath = Path.Combine(encDirA, "encounter.json");
        File.WriteAllText(encounterPath, encounterJson.Replace("\"id\": \"fru\"", "\"id\": \"fru-a\""));
        var encounterPathB = Path.Combine(encDirB, "encounter.json");
        File.WriteAllText(encounterPathB, encounterJson.Replace("\"id\": \"fru\"", "\"id\": \"fru-b\""));
        using var encDoc = JsonDocument.Parse(encounterJson);
        var encounterHash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encounterPath));

        var jobDirA = TimelinePackTestFixture.JobDir(dir.Path, "fru-a", "bard");
        var jobDirB = TimelinePackTestFixture.JobDir(dir.Path, "fru-b", "bard");
        Directory.CreateDirectory(jobDirA);
        Directory.CreateDirectory(jobDirB);

        const string optScriptSource = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2OptScripts;
            public sealed class OptScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.DeclareOption("route", "Route", "9rf", "9rf", "10rf");
                    plan.DeclareOption("trim", "Trim HP", "false", "true", "false");
                    plan.OnPhaseEnter("p1").Run(OnEnterP1);
                }

                private static void OnEnterP1(in CombatFrame frame, ITimelineJobContext context)
                {
                    if (context.GetOptionEquals("route", "10rf"))
                        context.InvokeCommand("cmd.10rf");
                    else
                        context.InvokeCommand("cmd.9rf");

                    if (context.GetOptionEquals("trim", "true"))
                        context.InvokeCommand("cmd.trim");
                }
            }
            """;
        File.WriteAllText(Path.Combine(jobDirA, "OptScriptBeta.cs"), optScriptSource);
        File.WriteAllText(Path.Combine(jobDirB, "OptScript.cs"), optScriptSource);

        File.WriteAllText(Path.Combine(jobDirA, "alpha.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "fru-a",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "OptScriptBeta.cs" ]
            }
            """);

        File.WriteAllText(Path.Combine(jobDirB, "beta.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "fru-b",
              "encounterHash": "{{encounterHash}}",
              "scripts": [ "OptScript.cs" ]
            }
            """);

        TimelinePackTestFixture.EnsureIndex(dir.Path, TestTerritoryId);
        var config = new Configuration();
        var pluginInterface = CombatRoutineServiceStubs.PluginInterface();
        var (rotation, uiSession) = CreateLoadedRotation(dir.Path, "bard", ["cmd.9rf", "cmd.10rf", "cmd.trim"]);
        await using var _ = uiSession;
        var dispatcher = new CapturingDispatcher();

        // 预先放入非法选项覆盖值：加载时应回退默认值 "9rf"。
        config.CombatRoutine.SetTimelineOption(TestTerritoryId, "bard", "beta", "route", "invalid-val");

        using (var coordinator1 = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(), pluginInterface, configuration: config, pathLayout: TimelinePackTestFixture.CreateLayout(dir.Path)))
        {
            var interpreter1 = new TimelineInterpreter();

            coordinator1.Tick(MakeFrame(1000, inCombat: true), rotation, interpreter1, dispatcher);
            Assert.Equal("alpha", coordinator1.ActiveTimelineName);
            Assert.Equal("9rf", coordinator1.GetOptionValue("route"));
            Assert.Contains("cmd.9rf", dispatcher.Commands);

            // 切换到 beta 并持久化，随后改选项 route=10rf、trim=true。
            coordinator1.SelectTimeline("beta");
            dispatcher.Commands.Clear();
            coordinator1.Tick(MakeFrame(1100, inCombat: true), rotation, interpreter1, dispatcher);
            Assert.Equal("beta", coordinator1.ActiveTimelineName);
            Assert.Equal("9rf", coordinator1.GetOptionValue("route")); // 非法覆盖已安全回退默认值

            Assert.True(coordinator1.SetOptionValue("route", "10rf"));
            Assert.True(coordinator1.SetOptionValue("trim", "true"));
            Assert.False(coordinator1.SetOptionValue("route", "not-allowed"));

            // 检查布尔选项识别辅助函数（供 RotationPanel 渲染开关或下拉）。
            Assert.Equal(2, coordinator1.ActiveOptions.Count);
            Assert.False(RotationPanel.IsBooleanTimelineOption(coordinator1.ActiveOptions[0]));
            Assert.True(RotationPanel.IsBooleanTimelineOption(coordinator1.ActiveOptions[1]));
        }

        // 新建协调器实例（模拟重启/重进）：应自动恢复持久化选择 beta.job 及选项 10rf / true。
        dispatcher.Commands.Clear();
        using var coordinator2 = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(), pluginInterface, configuration: config, pathLayout: TimelinePackTestFixture.CreateLayout(dir.Path));
        var interpreter2 = new TimelineInterpreter();
        coordinator2.Tick(MakeFrame(2000, inCombat: true), rotation, interpreter2, dispatcher);

        Assert.Equal("beta", coordinator2.ActiveTimelineName);
        Assert.Equal("10rf", coordinator2.GetOptionValue("route"));
        Assert.Equal("true", coordinator2.GetOptionValue("trim"));
        Assert.Contains("cmd.10rf", dispatcher.Commands);
        Assert.Contains("cmd.trim", dispatcher.Commands);
    }

    [Fact]
    public void CountdownAndPullInit_EvaluateWithoutAdvancingPhaseClockAndResetOnCancelOrRestart()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2CountdownScripts;
            public sealed class CountdownScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPullInit().UseCommand("cmd.init");
                    plan.OnCountdown(1000, windowMs: 500).UseCommand("cmd.potion");
                    plan.AtPhaseTime("p1", 500, windowMs: 1000).UseCommand("cmd.combat");
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileJobScript(source, schedule, out var plan);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("countdown-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        // 1) 倒计时 5000ms：OnPullInit 触发，OnCountdown(1000) 未到窗，阶段时钟不推进。
        interpreter.Tick(MakeFrame(1000, inCombat: false, countdownRemainingMs: 5000));
        Assert.Equal(["cmd.init"], DrainCommandNames(interpreter));
        Assert.Equal(0L, interpreter.PhaseState.PhaseElapsedMs);

        // 2) 倒计时 1000ms：OnCountdown 触发一次，OnPullInit 不重复，阶段时钟仍为 0。
        interpreter.Tick(MakeFrame(5000, inCombat: false, countdownRemainingMs: 1000));
        Assert.Equal(["cmd.potion"], DrainCommandNames(interpreter));
        Assert.Equal(0L, interpreter.PhaseState.PhaseElapsedMs);

        // 同窗内下一帧不重复触发。
        interpreter.Tick(MakeFrame(5200, inCombat: false, countdownRemainingMs: 800));
        Assert.Empty(DrainCommandNames(interpreter));

        // 3) 进战：OnPullInit 已在倒计时执行过不重复；阶段时钟从进战首帧起算。
        interpreter.Tick(MakeFrame(6000, inCombat: true, countdownRemainingMs: null));
        Assert.Empty(DrainCommandNames(interpreter));
        Assert.Equal(0L, interpreter.PhaseState.PhaseElapsedMs);

        interpreter.Tick(MakeFrame(6600, inCombat: true, countdownRemainingMs: null));
        Assert.Equal(["cmd.combat"], DrainCommandNames(interpreter));
        Assert.Equal(600L, interpreter.PhaseState.PhaseElapsedMs);

        // 4) 脱战后重新开启倒计时并取消再重开：取消应复位已触发标志。
        interpreter.Tick(MakeFrame(7000, inCombat: false, countdownRemainingMs: null));
        interpreter.Tick(MakeFrame(7100, inCombat: false, countdownRemainingMs: 1000));
        Assert.Equal(["cmd.init", "cmd.potion"], DrainCommandNames(interpreter));

        // 倒计时突然向上跳变（重新开倒计时 15s）应复位倒计时触发状态。
        interpreter.Tick(MakeFrame(7200, inCombat: false, countdownRemainingMs: 15_000));
        Assert.Equal(["cmd.init"], DrainCommandNames(interpreter));
        interpreter.Tick(MakeFrame(21_200, inCombat: false, countdownRemainingMs: 1000));
        Assert.Equal(["cmd.potion"], DrainCommandNames(interpreter));

        // 5) 无倒计时直接进战：OnPullInit 在进战首帧执行一次。
        interpreter.Tick(MakeFrame(22_000, inCombat: false, countdownRemainingMs: null));
        interpreter.Tick(MakeFrame(22_500, inCombat: true, countdownRemainingMs: null));
        Assert.Equal(["cmd.init"], DrainCommandNames(interpreter));
        interpreter.Tick(MakeFrame(22_600, inCombat: true, countdownRemainingMs: null));
        Assert.Empty(DrainCommandNames(interpreter));
    }

    [Fact]
    public void HoldBurstDecoupling_AllowsExplicitForcedPotionDuringHoldBurstButBlocksWhenUserDisablesBurst()
    {
        var settings = new CombatRoutineSettings { BurstEnabled = true, AoeEnabled = true };
        var catalog = new ActionCatalog([
            new(new("potion"), ContractActionKind.Potion, 0, ActionTargetCompatibility.Self, false),
            new(new("burst.buff"), ContractActionKind.Ogcd, 101, ActionTargetCompatibility.Self, false) { StartsBurst = true },
            new(new("filler"), ContractActionKind.Gcd, 102, ActionTargetCompatibility.Hostile, false),
        ]);
        var scheduler = new CombatScheduler(settings, aoeActions: null);
        var rotation = new TestBurstRotation(catalog);
        scheduler.InstallPublication(rotation);
        var host = new StubExecutionHost();

        // 1) Timeline HoldBurst 期间（frame.BurstDisabled = true 且 BurstHeldByTimeline = true，用户开关仍为开）：
        //    - 自动爆发 Resolver（potion）必须被 CombatActionToggleGate 挡住；
        //    - 显式 Forced 命令（potion）必须被接受并执行（含 PrePull / AllowIdleOgcd 路径）！
        var holdFrame = MakeFrame(1000, inCombat: true, burstDisabled: true);
        var holdHostState = new ExecutionHostState(1000, 1, 1000, 2500, 0, false) { BurstHeldByTimeline = true };

        rotation.AutoEmitPotion = true;
        var autoResult = scheduler.ExecuteFrame(holdFrame, holdHostState, host, rotation, enabled: true, paused: false);
        Assert.False(autoResult.Succeeded);
        Assert.Empty(host.ExecutedActions);

        var forcedPotion = new PriorityRequestTemplate(
            "bard.potion", new("potion"), ActionLane.Ogcd, PriorityClass.Forced, 100, ActionTarget.Self, WeaveTiming.Asap, 3000, null, "bard.potion", PriorityInterruptionPolicy.InterruptPlan);
        var submitRes = scheduler.SubmitPriorityRequest(
            forcedPotion, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Timeline, "bard.potion"),
            holdFrame, host, rotation, allowIdleOgcd: true, prePull: true, allowExplicitBurst: true);
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, submitRes.Outcome);

        var forcedResult = scheduler.ExecuteFrame(holdFrame, holdHostState, host, rotation, enabled: true, paused: false);
        Assert.True(forcedResult.Succeeded);
        Assert.Contains("potion", host.ExecutedActions);

        // 倒计时期间（GCD 尚未起转，countdownRemainingMs = 1000）显式 Forced PrePull 药水也能执行。
        host.ExecutedActions.Clear();
        var countdownFrame = MakeFrame(1500, inCombat: false, countdownRemainingMs: 1000);
        var countdownState = new ExecutionHostState(1500, 1, 0, 2500, 0, false);
        var prePullSubmit = scheduler.SubmitPriorityRequest(
            forcedPotion, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Timeline, "bard.potion"),
            countdownFrame, host, rotation, allowIdleOgcd: true, prePull: true, allowExplicitBurst: true);
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, prePullSubmit.Outcome);
        var prePullExec = scheduler.ExecuteFrame(countdownFrame, countdownState, host, rotation, enabled: true, paused: false);
        Assert.True(prePullExec.Succeeded);
        Assert.Contains("potion", host.ExecutedActions);

        // 2) 用户手动关闭全局爆发开关（BurstEnabled = false）：即使是显式 Forced 药水也必须被彻底拦截！
        host.ExecutedActions.Clear();
        settings.BurstEnabled = false;
        var userOffFrame = MakeFrame(2000, inCombat: true, burstDisabled: true);
        var userOffSubmit = scheduler.SubmitPriorityRequest(
            forcedPotion, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Timeline, "bard.potion"),
            userOffFrame, host, rotation, allowIdleOgcd: true, prePull: false, allowExplicitBurst: true);
        Assert.Equal(PriorityRequestSubmitOutcome.Rejected, userOffSubmit.Outcome);
        Assert.Equal(PriorityRequestReason.BurstDisabled, userOffSubmit.Reason);
    }

    [Fact]
    public void TargetSelectorIntegration_ConsumesFocusTargetsAndAppliesAndClearsScriptOverrides()
    {
        var config = new Configuration();
        config.TargetSelector.Enabled = true;
        config.TargetSelector.Priority = TargetSelectorPriority.Nearest;

        var memTarget = DispatchProxyStub.Create<IMemApiTarget>((method, _) => method.Name switch
        {
            nameof(IMemApiTarget.TrySetHostileTarget) => true,
            nameof(IMemApiTarget.TrySetMechanicTarget) => true,
            nameof(IMemApiTarget.TryClearTarget) => true,
            nameof(IMemApiTarget.CanAttackUnflaggedBattleNpc) => false,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        // 敌人 A（近，1000 HP，AoE 角色），敌人 B（稍远，5000 HP，Focus 角色），敌人 C（更远，9000 HP，可挂无敌 775）
        var enemyA = MakeEnemy(10, dataId: 17827, x: 5f, hp: 1000, maxHp: 5000);
        var enemyB = MakeEnemy(20, dataId: 17829, x: 10f, hp: 5000, maxHp: 5000);
        var enemyC = MakeEnemy(30, dataId: 17833, x: 15f, hp: 9000, maxHp: 9000);
        var selector = new TargetSelectorService(config, memTarget, []);

        var schedule = new TimelineSchedule(
            60_000, [], [],
            [
                new TimelineTarget("add", 17827, TimelineTargetRole.Aoe, 0, null, []),
                new TimelineTarget("boss", 17829, TimelineTargetRole.Focus, 0, null, []),
            ],
            []);
        selector.SetTimelineSchedule(schedule);

        CombatFrame BuildTargetFrame(long atMs, ulong? currentTarget, bool cInvulnerable = false, bool cUntargetable = false)
        {
            var c = enemyC with { IsTargetable = !cUntargetable, IsInvincible = cInvulnerable };
            EntitySnapshot[] entities = [enemyA, enemyB, c];
            StatusSnapshot[] statuses = cInvulnerable
                ? [new StatusSnapshot(30, 775, 1, 10_000, 1)]
                : [];
            var enemyList = new EnemyListSnapshot(Availability.Available, new EnemyListEntry[]
            {
                new(10, 100),
                new(20, 100),
                new(30, 100),
            });
            return MakeFrame(atMs, inCombat: true, entities: entities, statuses: statuses, currentTarget: currentTarget) with
            {
                EnemyList = enemyList,
            };
        }

        // 1) 声明式 Focus 提权：尽管 enemyA 更近，Focus 目标 enemyB 应被选中。
        Assert.True(selector.TrySelectTarget(BuildTargetFrame(1000, null), out var picked));
        Assert.Equal(20UL, picked);

        // 2) SuspendAutoTarget(phaseBound: true)：暂停自动选敌，不再主动切目标。
        selector.SetTimelineAutoTargetSuspended(true, phaseBound: true);
        Assert.False(selector.TrySelectTarget(BuildTargetFrame(1300, 10), out _));

        // 3) RequestTarget：尊重手动宽限期、无敌与不可选中校验；条件满足时即使自动选敌暂缓仍生效。
        selector.SetTimelineRequestedTarget(30, expiresAtMs: 5000);
        Assert.False(selector.TrySelectTarget(BuildTargetFrame(1500, 10, cInvulnerable: false), out _)); // 1200ms 手动宽限期内
        Assert.False(selector.TrySelectTarget(BuildTargetFrame(2600, 10, cInvulnerable: true), out _));  // 无敌 775 拒绝
        Assert.False(selector.TrySelectTarget(BuildTargetFrame(2700, 10, cUntargetable: true), out _));  // 不可选中拒绝
        Assert.True(selector.TrySelectTarget(BuildTargetFrame(2800, 10), out picked));
        Assert.Equal(30UL, picked);

        // 4) 阶段切换自动清除 phaseBound 覆盖与在途目标请求，恢复自动选敌（从 30 切回 Focus 20）。
        selector.ClearTimelinePhaseBoundOverrides();
        Assert.True(selector.TrySelectTarget(BuildTargetFrame(3000, 30), out picked));
        Assert.Equal(20UL, picked);

        // 5) SetTargetSelectorPriority(HighestCurrentHp)：移除 Focus 表后按最高当前血量选 30（而非最近 10）。
        selector.SetTimelineSchedule(null);
        selector.SetTimelinePriorityOverride(TimelineTargetPriority.HighestCurrentHp, phaseBound: true);
        Assert.True(selector.TrySelectTarget(BuildTargetFrame(3200, null), out picked));
        Assert.Equal(30UL, picked);

        selector.ClearAllTimelineOverrides();
        var afterClear = BuildTargetFrame(3400, null);
        Assert.False(selector.TrySelectTarget(afterClear, out _));
        var casual = afterClear with { Encounter = afterClear.Encounter with { IsHighEndDuty = false } };
        Assert.True(selector.TrySelectTarget(casual, out picked));
        Assert.Equal(10UL, picked);
    }

    [Fact]
    public async Task HostSprintAndFrameworkAoe_RespectCooldownAndPreservePersistentUserConfig()
    {
        using var dir = new TemporaryDirectory();
        var sprintReady = true;
        var actionStub = new SprintAwareActionStub(() => sprintReady);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.CombatRoutine.AoeEnabled = true;

        var world = new SimulatedCombatWorld();
        world.SetHeader(TestTerritoryId, 1);
        world.SetEncounter(world.Encounter with { InCombat = true });
        using var service = CombatRoutineTestHost.Create(
            actionStub,
            CombatRoutineServiceStubs.Aura(),
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actionStub, CombatRoutineServiceStubs.Aura()));
        var (rotation, uiSession) = CreateLoadedRotation(dir.Path, "bard", []);
        await using var _ = uiSession;
        ((ICombatRoutineHost)service).SetCurrentRotation(rotation);

        // host.sprint：冷却就绪时成功受理；已有待提交 utility 时重复请求被拒绝。
        Assert.True(service.InvokeNamedCommand(FrameworkHostCommands.Sprint));
        Assert.False(service.InvokeNamedCommand(FrameworkHostCommands.Sprint));

        sprintReady = false;
        using var service2 = CombatRoutineTestHost.Create(
            actionStub,
            CombatRoutineServiceStubs.Aura(),
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actionStub, CombatRoutineServiceStubs.Aura()));
        ((ICombatRoutineHost)service2).SetCurrentRotation(rotation);
        Assert.False(service2.InvokeNamedCommand(FrameworkHostCommands.Sprint));

        // aoe.off / aoe.on 在时间轴中仅作用于运行期，绝不污染持久化配置 config.CombatRoutine.AoeEnabled。
        var encounterJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "aoe",
              "schedule": {
                "lengthMs": 120000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    { "id": "p1", "name": "P1" }
                  ]
                }
              }
            }
            """;
        var encounterDir = TimelinePackTestFixture.DutyTimelineDir(dir.Path, "aoe");
        Directory.CreateDirectory(encounterDir);
        var encPath = Path.Combine(encounterDir, "encounter.json");
        File.WriteAllText(encPath, encounterJson);
        using var aoeEncDoc = JsonDocument.Parse(encounterJson);
        var hash = TimelineScheduleHash.Of(
            TimelineScheduleReader.Read(aoeEncDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = TimelinePackTestFixture.JobDir(dir.Path, "aoe", "bard");
        Directory.CreateDirectory(jobDir);
        File.WriteAllText(Path.Combine(jobDir, "AoeToggle.cs"), """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2AoeScripts;
            public sealed class AoeToggleScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 100, windowMs: 400).ApplyMutation("aoe.off");
                    plan.AtPhaseTime("p1", 600, windowMs: 400).ApplyMutation("aoe.on");
                }
            }
            """);
        File.WriteAllText(Path.Combine(jobDir, "aoe.job.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "aoe",
              "encounterHash": "{{hash}}",
              "scripts": [ "AoeToggle.cs" ]
            }
            """);
        TimelinePackTestFixture.EnsureIndex(dir.Path, TestTerritoryId);

        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(), CombatRoutineServiceStubs.PluginInterface(), configuration: config, pathLayout: TimelinePackTestFixture.CreateLayout(dir.Path));
        var interpreter = new TimelineInterpreter();
        var dispatcher = new CapturingDispatcher();

        coordinator.Tick(MakeFrame(1000, inCombat: true), rotation, interpreter, dispatcher);
        Assert.False(coordinator.HoldsAoe);

        coordinator.Tick(MakeFrame(1200, inCombat: true), rotation, interpreter, dispatcher);
        Assert.True(coordinator.HoldsAoe);
        Assert.True(config.CombatRoutine.AoeEnabled); // 持久化用户配置未被污染

        coordinator.Tick(MakeFrame(1700, inCombat: true), rotation, interpreter, dispatcher);
        Assert.False(coordinator.HoldsAoe);
        Assert.True(config.CombatRoutine.AoeEnabled);

        // 脱战后自动复位 HoldsAoe。
        coordinator.Tick(MakeFrame(1800, inCombat: false), rotation, interpreter, dispatcher);
        Assert.False(coordinator.HoldsAoe);
    }

    [Fact]
    public void RetryUntilWindowEnd_RetriesRejectedCommandUntilAcceptedOrWindowExpires()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2RetryScripts;
            public sealed class RetryScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 1000, windowMs: 1000).UseCommand("cmd.retry_ok").RetryUntilWindowEnd();
                    plan.AtPhaseTime("p1", 3000, windowMs: 500).UseCommand("cmd.always_fail").RetryUntilWindowEnd();
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileJobScript(source, schedule, out var plan);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("retry-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        // 进战首帧 1000ms (elapsed=0)
        interpreter.Tick(MakeFrame(1000, inCombat: true));
        Assert.Empty(DrainCommandNames(interpreter));

        // elapsed=1000: 第 1 次派发被拒 -> 下一帧继续重试
        interpreter.Tick(MakeFrame(2000, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: false);

        // elapsed=1200: 第 2 次重试仍被拒
        interpreter.Tick(MakeFrame(2200, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: false);

        // elapsed=1400: 第 3 次重试成功被受理
        interpreter.Tick(MakeFrame(2400, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: true);

        // elapsed=1600（仍在窗口内）：已成功一次，绝不再派发
        interpreter.Tick(MakeFrame(2600, inCombat: true));
        Assert.Empty(DrainCommandNames(interpreter));

        // 永远失败的命令在窗口 [3000, 3500) 内每帧重试，超过 3500ms 后停止。
        interpreter.Tick(MakeFrame(4100, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: false);

        interpreter.Tick(MakeFrame(4400, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(interpreter.GetDispatchedWatchIndex(0), accepted: false);

        interpreter.Tick(MakeFrame(4600, inCombat: true));
        Assert.Empty(DrainCommandNames(interpreter));
    }

    [Fact]
    public void WindowedCommandRejectedOnceRetriesWithoutOptInAndCompletesOnAcceptance()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2RetryScripts;
            public sealed class DefaultRetryScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 1000, windowMs: 1000).UseCommand("cmd.reprisal").Confirm("reprisal", timeoutMs: 2000);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileJobScript(source, schedule, out var plan);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("default-retry-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        interpreter.Tick(MakeFrame(1000, inCombat: true));

        // elapsed=1000: 首次派发被拒（脚本未写 RetryUntilWindowEnd）——下一帧仍在窗口内重试。
        interpreter.Tick(MakeFrame(2000, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        var watchIndex = interpreter.GetDispatchedWatchIndex(0);
        interpreter.ReportDispatchedCommandResult(watchIndex, accepted: false);

        // elapsed=1200: 重试被受理后该监听才收口。
        interpreter.Tick(MakeFrame(2200, inCombat: true));
        Assert.Single(interpreter.DrainDispatched().ToArray());
        interpreter.ReportDispatchedCommandResult(watchIndex, accepted: true);

        // elapsed=1400: 已受理一次，窗口内不再重复派发。
        interpreter.Tick(MakeFrame(2400, inCombat: true));
        Assert.Empty(DrainCommandNames(interpreter));
    }

    [Fact]
    public void WindowedConfirmCancelTargetsRejectedWatchWithoutTouchingAcceptedSameNameSlot()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2WindowedConfirmScripts;
            public sealed class WindowedConfirmScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.AtPhaseTime("p1", 1000, windowMs: 1000).UseCommand("cmd.reprisal").Confirm("reprisal", timeoutMs: 5000);
                    plan.AtPhaseTime("p1", 1000, windowMs: 1).UseCommand("cmd.reprisal").Confirm("reprisal", timeoutMs: 200);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileJobScript(source, schedule, out var plan);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("windowed-confirm-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        interpreter.Tick(MakeFrame(1000, inCombat: true));

        // elapsed=1000：两条同名窗口监听同帧派发，受理前延迟挂确认槽位（避免被拒时每帧刷 created/cancelled 垃圾日志）。
        interpreter.Tick(MakeFrame(2000, inCombat: true));
        Assert.Equal(2, interpreter.DrainDispatched().Length);
        var acceptedWatch = interpreter.GetDispatchedWatchIndex(0);
        var rejectedWatch = interpreter.GetDispatchedWatchIndex(1);
        Assert.Equal(0, interpreter.PendingConfirmations);

        // 第一条受理才挂确认槽位、第二条被拒不创建也不撤槽位，不会误删同帧同名已受理的确认。
        interpreter.ReportDispatchedCommandResult(acceptedWatch, accepted: true);
        interpreter.ReportDispatchedCommandResult(rejectedWatch, accepted: false);
        Assert.Equal(1, interpreter.PendingConfirmations);

        // 被拒那条（短确认 200ms）若槽位还在，此刻已经超时；已受理那条（5000ms）仍挂起。
        interpreter.Tick(MakeFrame(2300, inCombat: true));
        Assert.Empty(DrainCommandNames(interpreter));
        Assert.Equal(0, interpreter.UnconfirmedCommands);
        Assert.Equal(0, interpreter.ScopeTimeouts);
        Assert.Equal(1, interpreter.PendingConfirmations);

        // 同一动作的执行确认仍能结算到已受理的那条监听上。
        var confirmed = MakeFrame(2400, inCombat: true) with
        {
            ExecutionHistory = new ExecutionHistory(ReprisalConfirmed(2300, 2350), 0)
        };
        interpreter.Tick(confirmed);
        Assert.Equal(1, interpreter.Confirmations);
        Assert.Equal(0, interpreter.PendingConfirmations);
    }

    private static ExecutionHistoryEntry[] ReprisalConfirmed(long submittedAtMs, long confirmedAtMs)
    {
        var key = new ActionCatalogKey("reprisal");
        var attempt = new AttemptId(1, 1);
        return
        [
            new(1, attempt, null, key, 123, 1, null, null, submittedAtMs,
                ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted),
            new(2, attempt, null, key, 123, 1, null, null, confirmedAtMs,
                ExecutionHistoryState.Confirmed, ExecutionEvidenceKind.ActionEffect),
        ];
    }

    [Fact]
    public void MitigationCommandMechanicWatchMarksEventCoveredForAutoMitigationAvoidance()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2CoverageScripts;
            public sealed class CoverageScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnMechanic("p1", "p1_ev1", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .UseCommand("mit.party.reprisal");
                    plan.OnMechanic("p1", "p1_ev2", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .UseCommand("burst.on");
                    plan.OnMechanic("p1", "p1_ev3", TimelineAnchor.Impact, leadMs: 3000, windowMs: 2000)
                        .ForPositions(PartyPosition.MT)
                        .UseCommand("mit.party.reprisal");
                }
            }
            """;

        static TimelineEncounterEvent MakeEvent(string id, uint actionId) => new(
            id, 5000, actionId, id, 0, 0, TimelineEncounterEventKind.Raidwide,
            TimelineDamageType.Magical, TimelineEventSeverity.High, "p1");
        var phase = new TimelinePhase("p1", "P1", null, [],
            [MakeEvent("p1_ev1", 9001), MakeEvent("p1_ev2", 9002), MakeEvent("p1_ev3", 9003)], [], []);
        var schedule = new TimelineSchedule(60_000, [], [], [], [], [], new TimelinePhaseGraph("p1", [phase]));
        using var compiled = CompileJobScript(source, schedule, out var plan);
        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("coverage-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        // mit.* 命令监听接管该机制 → 自动减伤避让；非 mit 命令、限定位次监听、其它阶段都不算接管。
        Assert.True(interpreter.IsMitigationCoveredEvent("p1", "p1_ev1"));
        Assert.False(interpreter.IsMitigationCoveredEvent("p1", "p1_ev2"));
        Assert.False(interpreter.IsMitigationCoveredEvent("p1", "p1_ev3"));
        Assert.False(interpreter.IsMitigationCoveredEvent("p2", "p1_ev1"));
        Assert.False(interpreter.IsMitigationCoveredEvent(null, "p1_ev1"));
    }

    [Fact]
    public void PhaseExit_CancelsPendingTimelineRequestsAndDebugJumpIsGated()
    {
        var catalog = new ActionCatalog([
            new(new("mit"), ContractActionKind.Ogcd, 201, ActionTargetCompatibility.Self, false),
            new(new("manual"), ContractActionKind.Ogcd, 202, ActionTargetCompatibility.Self, false),
        ]);
        var scheduler = new CombatScheduler();
        var rotation = new TestBurstRotation(catalog);
        scheduler.InstallPublication(rotation);
        var host = new StubExecutionHost();
        var frame = MakeFrame(1000, inCombat: true);

        var timelineReq = new PriorityRequestTemplate(
            "tl.mit", new("mit"), ActionLane.Ogcd, PriorityClass.Forced, 100, ActionTarget.Self, WeaveTiming.Asap, 3000, null, "tl.mit", PriorityInterruptionPolicy.InterruptPlan);
        var manualReq = new PriorityRequestTemplate(
            "hk.manual", new("manual"), ActionLane.Ogcd, PriorityClass.Forced, 100, ActionTarget.Self, WeaveTiming.Asap, 3000, null, "hk.manual", PriorityInterruptionPolicy.InterruptPlan);

        var tlRes = scheduler.SubmitPriorityRequest(timelineReq, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Timeline, "tl.mit"), frame, host, rotation, allowIdleOgcd: true);
        var manRes = scheduler.SubmitPriorityRequest(manualReq, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Hotkey, "hk.manual"), frame, host, rotation, allowIdleOgcd: true);
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, tlRes.Outcome);
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, manRes.Outcome);

        // 切阶段只取消 InvocationKind.Timeline 来源请求，保留热键来源请求。
        var cancelled = scheduler.CancelPriorityRequestsBySource(InvocationKind.Timeline, 1200);
        Assert.Equal(1, cancelled);
        var history = scheduler.PriorityRequestHistory.Entries.ToArray();
        Assert.Contains(history, e => e.RequestId == tlRes.RequestId && e.State == PriorityRequestHistoryState.Cancelled);
        Assert.DoesNotContain(history, e => e.RequestId == manRes.RequestId && e.State == PriorityRequestHistoryState.Cancelled);

        // 调试手动阶段跳转测试（含非法阶段名拒绝）。
        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.Time(10_000))], []),
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]));
        var interpreter = new TimelineInterpreter();
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(rotation.SessionKey, schedule), rotation.SessionKey));
        interpreter.Tick(MakeFrame(1000, inCombat: true));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);

        Assert.True(interpreter.TryDebugJumpToPhase("p2", 1500, entryOffsetMs: 250));
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.Equal(250L, interpreter.PhaseState.PhaseElapsedMs);
        Assert.True(interpreter.PhaseTransitionedThisTick);
        Assert.False(interpreter.TryDebugJumpToPhase("missing", 1600));

        // 生产模式（isDebugOrSimulator == false）下 Coordinator 拒绝手动跳段。
        using var coordinator = new TimelineSessionCoordinator(
            new EncounterTimelineLoader(), CombatRoutineServiceStubs.PluginInterface());
        Assert.False(coordinator.TryDebugJumpToPhase(interpreter, "p1", 1700, isDebugOrSimulator: false));
    }

    [Fact]
    public void PhaseTransitionCancel_DoesNotCancelRequestsCreatedInSameFrame()
    {
        var catalog = new ActionCatalog([
            new(new("mit"), ContractActionKind.Ogcd, 201, ActionTargetCompatibility.Self, false),
        ]);
        var scheduler = new CombatScheduler();
        var rotation = new TestBurstRotation(catalog);
        scheduler.InstallPublication(rotation);
        var host = new StubExecutionHost();
        var frame = MakeFrame(1000, inCombat: true);

        var timelineReq = new PriorityRequestTemplate(
            "tl.mit", new("mit"), ActionLane.Ogcd, PriorityClass.Forced, 100, ActionTarget.Self, WeaveTiming.Asap, 3000, null, "tl.mit", PriorityInterruptionPolicy.InterruptPlan);
        var res = scheduler.SubmitPriorityRequest(timelineReq, rotation.SessionKey, scheduler.Epoch,
            new(rotation.Identity, InvocationKind.Timeline, "tl.mit"), frame, host, rotation, allowIdleOgcd: true);
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, res.Outcome);

        // 同帧换阶段后新阶段 offset=0 的监听会在同一帧入队：CreatedAtMs == nowMs 的请求不能被这次取消带走。
        Assert.Equal(0, scheduler.CancelPriorityRequestsBySource(InvocationKind.Timeline, frame.Header.SampledAtMs, frame.Header.SampledAtMs));

        // 下一帧的换阶段取消仍会清掉上一帧遗留的 Timeline 请求。
        Assert.Equal(1, scheduler.CancelPriorityRequestsBySource(InvocationKind.Timeline, frame.Header.SampledAtMs + 100, frame.Header.SampledAtMs + 100));
    }

    [Fact]
    public void VoiceLineChatHook_ForwardsNpcDialogueOnlyAndDrivesPhaseTransition()
    {
        Assert.True(CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.NPCDialogue));
        Assert.True(CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.NPCDialogueAnnouncements));
        Assert.False(CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.Say));
        Assert.False(CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.Echo));

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1",
            [
                new TimelinePhase("p1", "P1", null, [], [], [new("p2", TimelinePhaseTrigger.VoiceLine(text: "Witness the light"))], []),
                new TimelinePhase("p2", "P2", null, [], [], [], []),
            ]));

        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("voice-test");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(sessionKey, schedule), sessionKey));

        interpreter.Tick(MakeFrame(1000, inCombat: true));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);

        if (CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.Say))
            interpreter.NotifyVoiceLine("Witness the light");
        interpreter.Tick(MakeFrame(1100, inCombat: true));
        Assert.Equal("p1", interpreter.PhaseState.PhaseId);

        if (CombatRoutineModule.IsNpcDialogueChatType((int)XivChatType.NPCDialogue))
            interpreter.NotifyVoiceLine("Oracle: Witness the light of fate!");
        interpreter.Tick(MakeFrame(1200, inCombat: true));
        Assert.Equal("p2", interpreter.PhaseState.PhaseId);
        Assert.True(interpreter.PhaseTransitionedThisTick);
    }

    [Fact]
    public void NotifyRateLimit_AndOnStatusRemovedWatchWorkAsSpecified()
    {
        const string source = """
            using AEAssist4.CombatRoutine.Contracts;
            namespace Wave2NotifyAndStatusScripts;
            public sealed class NotifyAndStatusScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1");
                    plan.OnPhaseFrame("p1").Run(OnFrame);
                    plan.OnStatusRemoved(775u, TimelineStatusScope.Boss).UseCommand("cmd.invuln_off");
                }

                private static void OnFrame(in CombatFrame frame, ITimelineJobContext context)
                {
                    context.Notify("Face NE", TimelineNotifyKind.Warning);
                }
            }
            """;

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "P1", null, [], [], [], [])]));
        using var compiled = CompileJobScript(source, schedule, out var plan);

        var notifications = new List<(string Message, TimelineNotifyKind Kind)>();
        using var scriptHost = new TimelineScriptHost(
            compiled,
            plan,
            schedule,
            new HashSet<string>(StringComparer.Ordinal),
            new HashSet<string>(StringComparer.Ordinal) { "cmd.invuln_off" },
            new HashSet<string>(StringComparer.Ordinal),
            notifySink: (msg, kind) => notifications.Add((msg, kind)));

        var interpreter = new TimelineInterpreter();
        var sessionKey = PackageSessionKey.Create("notify-status-test");
        Assert.Equal(
            TimelineRejectionReason.None,
            interpreter.Publish(new TimelinePublication(sessionKey, schedule, null, plan, compiled), sessionKey));

        var boss = MakeEnemy(20, dataId: 17829, x: 5f, hp: 5000, maxHp: 5000) with { IsBoss = true };

        // t=1000: Boss 持有 775；首条 Notify 立即送达。
        var f1 = MakeFrame(1000, inCombat: true, entities: [boss], statuses: [new StatusSnapshot(20, 775, 1, 5000, 1)]);
        interpreter.Tick(f1, null, scriptHost);
        Assert.Empty(DrainCommandNames(interpreter));
        Assert.Single(notifications);
        Assert.Equal(("Face NE", TimelineNotifyKind.Warning), notifications[0]);

        // t=2000 (仅隔 1000ms < 2000ms)：Notify 被节流；Boss 状态 775 移除（状态边沿）触发 OnStatusRemoved！
        var f2 = MakeFrame(2000, inCombat: true, entities: [boss], statuses: []);
        interpreter.Tick(f2, null, scriptHost);
        Assert.Equal(["cmd.invuln_off"], DrainCommandNames(interpreter));
        Assert.Single(notifications);

        // t=3000 (满 2000ms 冷却)：Notify 再次送达；StatusRemoved 实时事件再次触发 OnStatusRemoved！
        var removeEvent = new CombatEvent(CombatEventKind.StatusRemoved, 20, 775, 3000, 1, 1) { TargetObjectId = 20 };
        var f3 = MakeFrame(3000, inCombat: true, entities: [boss], statuses: [], events: [removeEvent]);
        interpreter.Tick(f3, null, scriptHost);
        Assert.Equal(["cmd.invuln_off"], DrainCommandNames(interpreter));
        Assert.Equal(2, notifications.Count);
    }

    private static CompiledTimelineScript CompileJobScript(string source, TimelineSchedule schedule, out TimelineCompiledJobPlan plan)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "Wave2Test.cs");
        File.WriteAllText(path, source);
        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Wave2Test.cs", path, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(Environment.NewLine, result.Diagnostics.Select(d => d.Message)));
        Assert.NotNull(result.Compiled);
        var extraction = TimelineScriptPlanExtractor.Extract(result.Compiled, schedule);
        Assert.True(extraction.Success, string.Join(Environment.NewLine, extraction.Diagnostics.Select(d => d.Message)));
        Assert.NotNull(extraction.Plan);
        plan = extraction.Plan;
        return result.Compiled;
    }

    private static string[] DrainCommandNames(TimelineInterpreter interpreter)
    {
        var actions = interpreter.DrainDispatched();
        var list = new List<string>(actions.Length);
        for (var i = 0; i < actions.Length; i++)
        {
            if (actions[i] is NamedCommandInvocationAction cmd)
                list.Add(cmd.Name);
        }
        return list.ToArray();
    }

    private static CombatFrame MakeFrame(
        long atMs,
        bool inCombat,
        long? countdownRemainingMs = null,
        bool burstDisabled = false,
        EntitySnapshot[]? entities = null,
        StatusSnapshot[]? statuses = null,
        CombatEvent[]? events = null,
        ulong? currentTarget = 10,
        EncounterSnapshot? encounterOverride = null)
    {
        var encounter = encounterOverride ?? new EncounterSnapshot(
            inCombat,
            inCombat ? Math.Max(0, atMs - 1000) : null,
            countdownRemainingMs,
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
        var eventBatch = events is { Length: > 0 }
            ? new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), events)
            : new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty);
        return new CombatFrame(
            new CombatFrameHeader(atMs, TestTerritoryId, 1),
            new PlayerSnapshot(1, JobId.Bard, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, IsDead: false, InCombat: inCombat)
            {
                Role = JobRole.RangedDps,
                CurrentTargetObjectId = currentTarget,
            },
            new CurrentTargetSnapshot(currentTarget),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities ?? ReadOnlyMemory<EntitySnapshot>.Empty,
            statuses ?? ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            encounter,
            default,
            eventBatch,
            default,
            default,
            default)
        {
            BurstDisabled = burstDisabled,
        };
    }

    private static EntitySnapshot MakeEnemy(ulong objectId, uint dataId, float x, uint hp, uint maxHp)
        => new(objectId, dataId, CombatEntityCategory.Hostile, new Vector3(x, 0, 0), 1f, 0f, null, false, null, null, true, true, false, true, hp, maxHp, null, null, null);

    private static (LoadedRotation Rotation, IRotationUiSession UiSession) CreateLoadedRotation(
        string rootDir, string rotationId, IReadOnlyList<string> commandNames)
    {
        var identity = new RotationIdentity(new("package"), new(rotationId));
        var commands = commandNames.Select(static n => new Command(n)).ToArray();
        var host = new MinimalRotationCallbackHost(commands);
        var uiService = new RotationUiService();
        var uiDefinition = new RotationUi([], [], []);
        var uiSession = uiService.CreateSession(
            identity,
            host.SessionKey,
            Path.Combine(rootDir, "settings", rotationId),
            uiDefinition,
            new HashSet<string>(commandNames, StringComparer.Ordinal));
        uiService.SetCurrent(uiSession);
        var loaded = new LoadedRotation("package", "package.dll", host, uiSession, identity, host.SessionKey);
        return (loaded, uiSession);
    }

    private sealed class MinimalRotationCallbackHost(IReadOnlyList<Command> namedCommands) : IRotationCallbackHost
    {
        public string Name => "wave2-test";
        public string Author => "test";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public IReadOnlyList<Command> NamedCommands => namedCommands;
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("wave2-test");
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }

    private sealed class CapturingDispatcher : IBindingDispatcher
    {
        public List<string> Commands { get; } = [];

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null)
            => Dispatch(binding, sessionKey, invokerKey, null);

        public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey, string? invokerKey, IReadOnlyDictionary<string, TimelineValue>? arguments)
        {
            if (binding.Kind == BindingKind.Command)
                Commands.Add(binding.Name);
            return new(BindingDispatchOutcome.Accepted);
        }
    }

    private sealed class TestBurstRotation(ActionCatalog catalog) : IRotationCallbackHost
    {
        public bool AutoEmitPotion { get; set; }
        public string Name => "burst-test";
        public string Author => "test";
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("burst-test");
        public RotationIdentity Identity { get; } = new(new("burst-test"), new("burst-test"));
        public ActionCatalog ActionCatalog => catalog;
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations { get; } = [new("auto.potion", ResolverLane.Ogcd)];
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
            => AutoEmitPotion
                ? ResolverResult.Execute(new ActionIntent(new("potion"), ContractActionKind.Potion, ActionLane.Ogcd, ActionTarget.Self, Source: "auto.potion"))
                : ResolverResult.NoDecision;

        public void Dispose() { }
    }

    private sealed class StubExecutionHost : IActionExecutionHost
    {
        public List<string> ExecutedActions { get; } = [];

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
            => new(ContractErrorCode.None, intent.ActionKey.Value == "potion" ? 44162u : 201u, ResolvedActionTarget.ForObjectId(1));

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
            => ContractErrorCode.None;

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            ExecutedActions.Add(intent.ActionKey.Value);
            return true;
        }
    }

    private sealed class SprintAwareActionStub(Func<bool> isSprintReady) : IMemApiAction
    {
        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => spellId != SharedCombatFacts.SprintActionId || isSprintReady();
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => spellId != SharedCombatFacts.SprintActionId || isSprintReady();
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => spellId == SharedCombatFacts.SprintActionId && !isSprintReady() ? 30_000f : 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(60);
        public uint CurrentCharges(uint spellId) => 1;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 25f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(true, true, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => new(true, ActionUseFailureKind.None, null);
    }
}
