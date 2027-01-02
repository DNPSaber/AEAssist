using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 跨模块真实 DI 装配集成测试：验证 DutyFlow、CombatRoutine、CombatPositioning、
/// Mechanics 与 TargetSelector 之间三条桥接链路无环装配并端到端协同工作。
/// </summary>
public sealed class DutyFlowCombatPositioningIntegrationTests : IDisposable
{
    private const uint Territory = 1040u;
    private const ulong NpcTankId = 10UL;
    private const ulong MobId = 201UL;
    private const ulong NearMobId = 202UL;
    private const uint CastSpellId = 163u;
    private const uint EnemyAoeActionId = 34567u;

    private readonly TemporaryDirectory _flowsDir = new();
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

    [Fact]
    public void ContainerResolvesCrossModuleBridgesToSameSingletonsWithoutCycles()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.TargetSelector.Enabled = true;

        var dutyFlow = provider.GetRequiredService<DutyFlowService>();
        var macroSource = provider.GetRequiredService<IMacroMovementSource>();
        var dutyContextSource = provider.GetRequiredService<ICombatPositioningDutyContextSource>();
        Assert.Same(dutyFlow, macroSource);
        Assert.Same(dutyFlow, dutyContextSource);

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var routineService = provider.GetRequiredService<ICombatRoutineService>();
        var rangeFeedbackSource = provider.GetRequiredService<ICombatPositioningRangeFeedbackSource>();
        Assert.Same(routine, routineService);
        Assert.Same(routine, rangeFeedbackSource);

        var port = provider.GetRequiredService<IDutyFlowPort>();
        var targetSelector = provider.GetRequiredService<ICombatFrameTargetSelector>();
        var movementService = provider.GetRequiredService<MovementService>();
        var movementArbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();

        Assert.IsType<HostDutyFlowPort>(port);
        Assert.IsType<TargetSelectorService>(targetSelector);
        Assert.NotNull(movementService);
        Assert.NotNull(movementArbiter);
        Assert.NotNull(positioning);
        Assert.NotNull(mechanics);

        // 验证 CombatRoutineService 的超距反馈通过 ICombatPositioningRangeFeedbackSource 投影给 Movement 层。
        var spellKey = new ActionCatalogKey("smn.ruin");
        world.SetHeader(Territory, 1);
        world.SetCurrentTarget(null);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Summoner,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = Vector3.Zero
        });
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(28f, 0f, 0f), inCombat: true, targetId: NpcTankId), "TrashMob")
        ]);
        world.SetEnemyList([MobId]);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        world.Declare(SimulatedActionSpec.Gcd(CastSpellId, rangeYalms: 25f));
        InstallHostileSpellRotation(routine, spellKey, CastSpellId);

        StepCombatFrame(provider, world, routine);
        Assert.Equal(MobId, world.CurrentTargetObjectId);
        var projected = rangeFeedbackSource.LatestRangeFeedback;
        Assert.Equal(MobId, projected.TargetObjectId);
        Assert.True(projected.IsOutOfRange);
        Assert.False(projected.IsLineOfSightBlocked);

        // 走进射程并成功出手后，桥接投影同步清零。
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(12f, 0f, 0f) });
        StepCombatFrame(provider, world, routine);
        Assert.Equal(CombatPositioningRangeFeedback.None, rangeFeedbackSource.LatestRangeFeedback);
    }

    [Fact]
    public void WiredPipelineEngagesNpcPulledPackRespectsCastProtectionAndYieldsToMicroHazardAvoidance()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 40 }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.TargetSelector.Enabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var dutyContextSource = provider.GetRequiredService<ICombatPositioningDutyContextSource>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());
        mockNav.IsAvailable = false;

        // 召唤师停在 PullAnchor (0,1,0) 且本地尚未进战；亲信坦克在 26y 外拉住了 28y 外的小怪。
        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Summoner,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 1f, 0f)
        });
        world.SetCurrentTarget(null);
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(26f, 1f, 0f), inCombat: true)]);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(28f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = false,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        world.Declare(SimulatedActionSpec.Gcd(CastSpellId, castMs: 2000, rangeYalms: 40f));

        duty.StartCycle();

        // 1. 到达 PullAnchor 后感知到亲信开怪 → DutyFlow 发出非首领 CombatAnchor → CombatPositioning 接管并走进 <= 17y 射程。
        var sawCombatPositioningMove = false;
        var settledInRange = false;
        for (var i = 0; i < 80; i++)
        {
            StepAll(provider, world, routine, duty, movement);
            if (arbiter.Owner == MovementOwner.CombatPositioning && mockMovement.IsOverrideActive)
                sawCombatPositioningMove = true;

            var netDist = Vector2.Distance(
                new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z),
                new Vector2(28f, 0f)) - 1.0f;
            if (sawCombatPositioningMove && netDist <= 17.0f && !positioning.LatestCombatPositioningRequest.IsActive)
            {
                settledInRange = true;
                break;
            }
        }

        Assert.True(duty.LatestCombatAnchor.IsActive);
        Assert.True(duty.LatestCombatAnchor.IsNonBossCombatHold);
        Assert.True(dutyContextSource.CurrentDutyContext.IsDutyFlowEnabled);
        Assert.True(dutyContextSource.CurrentDutyContext.IsNonBossCombatHold);
        Assert.True(sawCombatPositioningMove);
        Assert.True(settledInRange, $"Player X={world.Player.PositionYalms.X:F2}, req={positioning.LatestCombatPositioningRequest}");
        Assert.InRange(world.Player.PositionYalms.X, 9.5f, 14.5f);

        // 2. 读条保护：小怪被拉远超出 21y 且度过 0.5s 停稳锁后，玩家正在咏唱 2.0s 读条技能时绝不移动打断读条。
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(36f, 1f, 0f), inCombat: true)]);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(38f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetCurrentTarget(MobId);
        // 先推进超过 0.5s 停稳锁，再在当前原地开始 2000ms 读条。
        world.Advance(650);
        var castResult = world.TryUseAction(CastSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(MobId));
        Assert.True(castResult.Succeeded, castResult.FailureReason);
        Assert.Equal(CastSpellId, world.CastingActionId);

        var posBeforeCastTick = world.Player.PositionYalms;
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(positioning.LatestCombatPositioningRequest.IsActive);
        Assert.True(positioning.LatestCombatPositioningRequest.RequireCastProtection);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.Equal(MovementLockReason.CombatPositioningCastHold, arbiter.LastLockReason);
        Assert.False(mockMovement.IsOverrideActive);
        Assert.Equal(posBeforeCastTick, world.Player.PositionYalms);

        // 读条完成后恢复 CombatPositioning 移动。
        world.Advance(2100);
        Assert.Equal(0u, world.CastingActionId);
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);

        // 3. 脚下刷出可躲避的敌人圆形 AoE 时，MicroSolver（微观避险）立即抢占 CombatPositioning。
        mockData.SetActionGeometry(
            EnemyAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));
        var playerPos = world.Player.PositionYalms;
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(38f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob"),
            new SimEntity(
                MakeHostile(205UL, playerPos, inCombat: true, targetId: null) with
                {
                    IsCasting = true,
                    CastActionId = EnemyAoeActionId,
                    CastRemainingMs = 1800
                },
                "AoeHazardCaster")
        ]);

        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(mechanics.LatestMicroRequest.IsActive);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);
    }

    [Theory]
    [InlineData(true, true, 32f, 0f)]
    [InlineData(true, false, 32f, 0f)]
    [InlineData(false, false, 32f, 0f)]
    [InlineData(true, true, 24.5f, 0f)]
    [InlineData(true, true, 24.5f, 0.02f)]
    public void NpcPullWithIdleFloorHoldRequiresAVerifiedEngagementPath(
        bool navexAvailable, bool pathAvailable, float mobDistance, float mobAdvancePerFrame)
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 40 }
            """);

        var start = new Vector3(0f, 1f, 0f);
        var firstWaypoint = new Vector3(3f, 1f, 2f);
        var micro = new TestMicroSource
        {
            LatestMicroRequest = MicroMovementRequest.None with { FloorConstraint = MicroFloorConstraint.RequireVerifiedPath }
        };
        var macro = new TestMacroSource();
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<IMicroMovementSource>(micro);
            services.AddSingleton<IMacroMovementSource>(macro);
        });
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        Assert.NotNull(provider.GetRequiredService<Dalamud.Plugin.Services.ICondition>());
        mockNav.IsAvailable = navexAvailable;
        var shortEngagement = mobDistance < 25f;
        mockNav.DeferPlanCompletion = shortEngagement;
        mockNav.CustomPathPlanner = (from, to) => pathAvailable ? [from, firstWaypoint, to] : null;

        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.BlackMage,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = start
        });
        world.SetCurrentTarget(null);
        SetNpcAndMob(0);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = false,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });

        duty.StartCycle();
        if (shortEngagement)
        {
            VerifyAsynchronousShortEngagement();
            return;
        }

        for (var i = 0; i < 20; i++)
        {
            StepAll(provider, world, routine, duty, movement);
            if (!pathAvailable)
                Assert.False(mockMovement.IsOverrideActive);
            else if (mockMovement.IsOverrideActive)
                break;
        }

        Assert.False(world.IsInCombat);
        Assert.True(duty.CurrentDutyContext.IsNonBossCombatHold);
        Assert.False(duty.LatestMacroRequest.IsActive);
        Assert.False(macro.LatestMacroRequest.IsActive);
        Assert.True(positioning.LastPartyOrPlayerInCombat);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        if (!pathAvailable)
        {
            Assert.Equal(start, world.Player.PositionYalms);
            return;
        }

        Assert.True(mockNav.PlanCreateCount > 0);
        Assert.True(mockMovement.IsOverrideActive);
        Assert.Equal(firstWaypoint, mockMovement.DesiredDestination);
        world.Advance(50);
        Assert.True(world.Player.PositionYalms.Z > start.Z);

        // 射程内的战斗停步仍压过一条同时到达的旧宏导航意图。
        // 坦克将敌人带进射程，不瞬移玩家（瞬移会优先触发转场锁）。
        var nearbyMob = new SimEntity(MakeHostile(MobId, new Vector3(6f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob");
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(8f, 1f, 0f), inCombat: true)]);
        world.SetEntities([nearbyMob]);
        macro.LatestMacroRequest = new MacroMovementRequest(true, new Vector3(50f, 1f, 0f));
        StepAll(provider, world, routine, duty, movement);
        Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
        Assert.True(positioning.LatestCombatPositioningRequest.SuppressMacroFallback);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);

        // 真实圆形危险由生产求解器输出，替换测试注入的纯地面标记后须立即抢占。
        world.SetEncounter(world.Encounter with { InCombat = true });
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());
        mockData.SetActionGeometry(EnemyAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));
        world.SetEntities([
            nearbyMob,
            new SimEntity(MakeHostile(205UL, world.Player.PositionYalms, inCombat: true) with
            {
                IsCasting = true,
                CastActionId = EnemyAoeActionId,
                CastRemainingMs = 1800
            }, "AoeHazardCaster")
        ]);
        StepCombatFrame(provider, world, routine);
        micro.LatestMicroRequest = mechanics.LatestMicroRequest;
        Assert.True(micro.LatestMicroRequest.IsActive);
        ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);

        void SetNpcAndMob(int frame)
        {
            var z = frame * mobAdvancePerFrame;
            world.SetParty([MakePartyTank(NpcTankId, new Vector3(mobDistance - 2f, 1f, z), inCombat: true)]);
            world.SetEntities([
                new SimEntity(MakeHostile(MobId, new Vector3(mobDistance, 1f, z), inCombat: true, targetId: NpcTankId), "PulledMob")
            ]);
        }

        void VerifyAsynchronousShortEngagement()
        {
            var frame = 0;
            var nav = arbiter.CombatNavexController;
            while (nav.ActivePlanId == 0 && frame < 20)
                Tick();

            Assert.True(duty.CurrentDutyContext.IsNonBossCombatHold);
            Assert.False(world.IsInCombat);
            Assert.True(positioning.LatestCombatPositioningRequest.IsActive);
            Assert.InRange(Vector3.Distance(start, positioning.LatestCombatPositioningRequest.Destination3D),
                0.5f, CombatPositioningController.NavexEnterDistanceYalms);
            Assert.NotEqual(0UL, nav.ActivePlanId);
            for (var wait = 0; wait < 6; wait++)
            {
                Tick();
                Assert.False(mockMovement.IsOverrideActive);
                Assert.Equal(start, world.Player.PositionYalms);
            }
            Assert.False(mockMovement.IsOverrideActive);
            Assert.Equal(1, mockNav.PlanCreateCount);
            Assert.True(mockNav.CompletePendingPlan(nav.ActivePlanId));

            Tick();
            Assert.True(mockMovement.IsOverrideActive);
            Assert.Equal(firstWaypoint, mockMovement.DesiredDestination);

            var movingFrames = 0;
            while (positioning.LatestCombatPositioningRequest.IsActive && movingFrames < 70)
            {
                var previous = world.Player.PositionYalms;
                Tick();
                Assert.True(Vector3.DistanceSquared(previous, world.Player.PositionYalms) > 0.0001f);
                if (positioning.LatestCombatPositioningRequest.IsActive)
                    Assert.True(mockMovement.IsOverrideActive);
                movingFrames++;
            }
            Assert.True(movingFrames >= 5);
            Assert.True(world.Player.PositionYalms.Z > start.Z);
            Assert.False(positioning.LatestCombatPositioningRequest.IsActive);
            Assert.True(positioning.LatestCombatPositioningRequest.SuppressMacroFallback);
            Assert.False(mockMovement.IsOverrideActive);
            Assert.Equal(1, mockNav.PlanCreateCount);

            var stopped = world.Player.PositionYalms;
            var targetAtStop = new Vector3(mobDistance, start.Y, (frame - 1) * mobAdvancePerFrame);
            Assert.InRange(Vector3.Distance(stopped, targetAtStop), 0f, 18.2f);
            Tick();
            Tick();
            Assert.Equal(stopped, world.Player.PositionYalms);

            void Tick()
            {
                SetNpcAndMob(frame++);
                StepAll(provider, world, routine, duty, movement);
                Assert.Equal(0, mockMovement.JumpCount);
            }
        }
    }

    [Fact]
    public void HostDutyFlowPortSetCombatActiveSuspendsAndRestoresTargetSelector()
    {
        WriteFlow("""
            { "id": "door_1", "kind": "Interactable", "position": { "x": 10, "y": 1, "z": 0 }, "targetDataId": 2001234, "interactableKind": "Door" },
            { "id": "pull_2", "kind": "PullAnchor", "position": { "x": 20, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.TargetSelector.Enabled = true;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var port = provider.GetRequiredService<IDutyFlowPort>();
        var targetSelector = provider.GetRequiredService<ICombatFrameTargetSelector>();

        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Summoner,
            Role = JobRole.MagicDps,
            Level = 100,
            PositionYalms = new Vector3(0f, 1f, 0f)
        });
        world.SetCurrentTarget(null);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(10f, 1f, 0f), inCombat: true), "FarMob"),
            new SimEntity(MakeHostile(NearMobId, new Vector3(5f, 1f, 0f), inCombat: true), "NearMob")
        ]);
        world.SetEnemyList([MobId, NearMobId]);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });

        // 1. 直接通过真实 DI 解析的 HostDutyFlowPort.SetCombatActive 挂起与恢复 TargetSelectorService。
        port.SetCombatActive(active: false, suspendAutoTarget: true);
        Assert.True(targetSelector.IsExternalAutoTargetSuspended);
        Assert.True(config.TargetSelector.Enabled);

        StepCombatFrame(provider, world, routine);
        Assert.Null(world.CurrentTargetObjectId);

        port.SetCombatActive(active: true, suspendAutoTarget: false);
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);

        StepCombatFrame(provider, world, routine);
        Assert.Equal(NearMobId, world.CurrentTargetObjectId);

        // 2. 经真实 DutyFlowService 进入 Interactable 节点自动挂起选敌；停止流程时自动恢复。
        world.SetCurrentTarget(null);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = false,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });
        duty.StartCycle();
        for (var i = 0; i < 3; i++)
        {
            StepCombatFrame(provider, world, routine);
            ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        }

        Assert.True(targetSelector.IsExternalAutoTargetSuspended);

        duty.StopCycle();
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);
    }

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        _flowsDir.Dispose();
    }

    private sealed class TestMicroSource : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest { get; set; }
    }

    private sealed class TestMacroSource : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest { get; set; }
    }

    private ServiceProvider BuildProvider(
        SimulatedCombatWorld world, out Configuration configuration, Action<IServiceCollection>? configure = null)
    {
        var host = new MockDalamudHost(world);
        _hosts.Add(host);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        configuration.DutyFlow.CustomFlowsDirectory = _flowsDir.Path;
        services.AddSingleton(configuration);
        configure?.Invoke(services);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    private void WriteFlow(string nodes) =>
        File.WriteAllText(Path.Combine(_flowsDir.Path, "1040.flow.json"), $$"""
            { "schemaVersion": 1, "territoryId": 1040, "contentFinderConditionId": 6, "dutyKey": "integration_test",
              "minLevel": 28, "partySize": 4, "nodes": [ {{nodes}} ] }
            """);

    private static EntitySnapshot MakeHostile(ulong id, Vector3 position, bool inCombat, ulong? targetId = null) =>
        default(EntitySnapshot) with
        {
            ObjectId = id,
            DataId = 1000u + (uint)id,
            Category = CombatEntityCategory.Hostile,
            ObjectKind = EntityObjectKind.BattleNpc,
            PositionYalms = position,
            HitboxRadiusYalms = 0.5f,
            FacingRadians = 0f,
            IsCasting = false,
            IsTargetable = true,
            IsHostile = true,
            IsDead = false,
            InCombat = inCombat,
            CurrentHp = 1000,
            MaxHp = 1000,
            CurrentTargetObjectId = targetId
        };

    private static PartyMemberSnapshot MakePartyTank(ulong id, Vector3 position, bool inCombat) =>
        new(
            Slot: 1,
            ObjectId: id,
            JobId: JobId.Paladin,
            Level: 100,
            CurrentHp: 50_000,
            MaxHp: 50_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            IsDead: false)
        {
            Role = JobRole.Tank,
            PositionYalms = position,
            IsNpcBuddy = true,
            IsTargetable = true
        };

    private static void StepCombatFrame(ServiceProvider provider, SimulatedCombatWorld world, CombatRoutineService routine, long advanceMs = 50)
    {
        world.Advance(advanceMs);
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            provider.GetRequiredService<TimelineInterpreter>(),
            provider.GetRequiredService<IBindingDispatcher>());
    }

    private static void StepAll(
        ServiceProvider provider,
        SimulatedCombatWorld world,
        CombatRoutineService routine,
        DutyFlowService duty,
        MovementService movement,
        long advanceMs = 50)
    {
        StepCombatFrame(provider, world, routine, advanceMs);
        ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)movement).OnFrameworkUpdate();
    }

    private static void InstallHostileSpellRotation(CombatRoutineService service, ActionCatalogKey spellKey, uint spellId)
    {
        var sessionKey = PackageSessionKey.Create("int-range-feedback");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(spellKey, ContractActionKind.Gcd, spellId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (frame, _) =>
            frame.CurrentTarget.ObjectId is > 0 ? IntentBuild.Gcd(spellKey) : ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "cast", resolve)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("int.range"), new RotationId("int.range.rot")),
            "int-range-feedback",
            "test",
            [JobId.Summoner],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:cast"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("int-range-feedback", "int-range-feedback.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InCombatCorridorStairBlockedCell_DoesNotDeadlockCombatPositioningAndYieldsToRealHazard(bool pathAvailable)
    {
        WriteFlow("""
            { "id": "wp_17", "kind": "PullAnchor", "position": { "x": 0.132, "y": 631.666, "z": -10.891 }, "clearRadiusYalms": 14 }
            """);

        var start = new Vector3(0.132f, 630.58f, -8.77f);
        var startXZ = new Vector2(start.X, start.Z);
        var firstWaypoint = new Vector3(0.132f, 630.0f, -4.0f);
        var micro = new TestMicroSource();
        var macro = new TestMacroSource();
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<IMicroMovementSource>(micro);
            services.AddSingleton<IMacroMovementSource>(macro);
        });
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = true;
        mockNav.CustomPathPlanner = (from, to) => pathAvailable ? [from, firstWaypoint, to] : null;

        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Dancer,
            Role = JobRole.RangedDps,
            Level = 100,
            PositionYalms = start
        });
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(0.5f, 630.0f, 32.0f), inCombat: true)]);
        world.SetEntities([]);
        world.SetCurrentTarget(null);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });

        var floor = new DynamicFloorGrid();
        floor.SetAnchorCenteredAt(startXZ, start.Y);
        Assert.True(floor.SetCellState(startXZ, DynamicFloorCellState.Blocked));
        var domain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: floor);

        MicroMovementRequest BuildCorridorBlockedMicro()
        {
            var perception = new PerceptionFrameSnapshot
            {
                IsFrameExecutable = true,
                InCombat = true,
                NowSec = world.Clock.ElapsedMs / 1000f,
                PlayerPos3D = world.Player.PositionYalms,
                PlayerXZ = new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z)
            };
            var objective = new CombatObjectiveFrameOutput
            {
                IsTurretMode = false,
                PlayerState = new SolverPlayerState { Position = perception.PlayerXZ }
            };
            var solveOut = new TacticalSolveFrameOutput
            {
                Domain = domain,
                Result = new SolverResult
                {
                    PlanNeedsMove = true,
                    NeedsMove = true,
                    MovePermittedNow = false,
                    NextWaypoint = perception.PlayerXZ + new Vector2(0f, 1.5f),
                    Tier = SolveTier.L0Analytic
                }
            };
            var budget = LatencyBudgetModel.Default;
            var gate = new GuardGateOutput();
            var actuation = new MechanicsActuationOutput();
            return WalkAndFacingArbiterSystem.BuildMicroRequest(
                in perception, in objective, in solveOut, in domain,
                [], [], in budget, in gate, in actuation,
                controlMove: true, takeoverActive: false,
                hasActiveHazardOrBranch: false, hasActiveBranchMask: false,
                mobilityRequestedPreFacing: false, holdPositionForPreFacing: false,
                effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);
        }

        duty.StartCycle();
        for (var i = 0; i < 6; i++)
        {
            StepCombatFrame(provider, world, routine);
            micro.LatestMicroRequest = BuildCorridorBlockedMicro();
            Assert.Equal(MicroFloorConstraint.CombatNavexOnly, micro.LatestMicroRequest.FloorConstraint);
            Assert.False(micro.LatestMicroRequest.HoldPosition);
            Assert.False(micro.LatestMicroRequest.HasActiveHazard);
            ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        }

        Assert.True(duty.CurrentDutyContext.IsNonBossCombatHold);
        Assert.NotEqual("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        if (!pathAvailable)
        {
            Assert.False(mockMovement.IsOverrideActive);
            Assert.Equal(start, world.Player.PositionYalms);
            return;
        }

        Assert.True(mockNav.PlanCreateCount > 0);
        Assert.True(mockMovement.IsOverrideActive);
        Assert.Equal(firstWaypoint, mockMovement.DesiredDestination);

        // 一旦出现真实危险区，MicroSolver 必须立即抢占战斗走位。
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());
        mockData.SetActionGeometry(EnemyAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));
        world.SetEntities([
            new SimEntity(MakeHostile(205UL, world.Player.PositionYalms, inCombat: true) with
            {
                IsCasting = true,
                CastActionId = EnemyAoeActionId,
                CastRemainingMs = 1800
            }, "AoeHazardCaster")
        ]);
        StepCombatFrame(provider, world, routine);
        micro.LatestMicroRequest = mechanics.LatestMicroRequest;
        Assert.True(micro.LatestMicroRequest.IsActive);
        ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);
    }

    [Fact]
    public void Issue436_MeleeMobilityReEngageOnlyWithoutPlannedDash_DoesNotHoldOrBlockCombatPositioning()
    {
        // Real scenario from 20261231_144328_T974_NIN_0205.jsonl (pull_19, melee at 4.4y with Shukuchi unlocked).
        WriteFlow("""
            { "id": "pull_19", "kind": "PullAnchor", "position": { "x": 2.101, "y": -700, "z": 26.014 }, "clearRadiusYalms": 18 }
            """);

        var start = new Vector3(0.414f, -700f, 29.033f);
        var startXZ = new Vector2(start.X, start.Z);
        var enemyPos = new Vector3(2.904f, -700f, 24.338f);
        var firstWp = new Vector3(1.5f, -700f, 27.0f);
        var micro = new TestMicroSource();
        var macro = new TestMacroSource();
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<IMicroMovementSource>(micro);
            services.AddSingleton<IMacroMovementSource>(macro);
        });
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = true;
        mockNav.CustomPathPlanner = (from, to) => [from, firstWp, to];

        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Ninja,
            Role = JobRole.MeleeDps,
            Level = 87,
            PositionYalms = start
        });
        world.SetParty([MakePartyTank(NpcTankId, enemyPos, inCombat: true)]);
        world.SetEntities([new SimEntity(MakeHostile(205UL, enemyPos, inCombat: true), "TrashMob")]);
        world.SetCurrentTarget(205UL);
        world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = true,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true
        });

        MicroMovementRequest BuildReEngageMicro(WalkableDomain domain, bool hasHazard)
        {
            var perception = new PerceptionFrameSnapshot
            {
                IsFrameExecutable = true,
                InCombat = true,
                NowSec = world.Clock.ElapsedMs / 1000f,
                PlayerPos3D = world.Player.PositionYalms,
                PlayerXZ = new Vector2(world.Player.PositionYalms.X, world.Player.PositionYalms.Z)
            };
            var objective = new CombatObjectiveFrameOutput
            {
                IsTurretMode = false,
                IsMobilityReEngageOnly = true,
                IntentKind = MicroIntentKind.MobilityReEngageOnly,
                PlayerState = new SolverPlayerState { Position = perception.PlayerXZ }
            };
            var solveOut = new TacticalSolveFrameOutput
            {
                Domain = domain,
                Result = new SolverResult
                {
                    PlanNeedsMove = true,
                    NeedsMove = true,
                    MovePermittedNow = false,
                    NextWaypoint = new Vector2(enemyPos.X, enemyPos.Z),
                    TargetPoint = new Vector2(enemyPos.X, enemyPos.Z),
                    Tier = SolveTier.L0Analytic
                }
            };
            var budget = LatencyBudgetModel.Default;
            var gate = new GuardGateOutput();
            var actuation = new MechanicsActuationOutput();
            return WalkAndFacingArbiterSystem.BuildMicroRequest(
                in perception, in objective, in solveOut, in domain,
                [], [], in budget, in gate, in actuation,
                controlMove: true, takeoverActive: hasHazard,
                hasActiveHazardOrBranch: hasHazard, hasActiveBranchMask: false,
                mobilityRequestedPreFacing: false, holdPositionForPreFacing: false,
                effectiveLockedFacingRad: null, safetyMarginYalms: 0.25f);
        }

        // 1. Clean corridor floor: returns None so CombatPositioning actively engages into melee.
        var cleanDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: null);
        var cleanMicro = BuildReEngageMicro(cleanDomain, hasHazard: false);
        Assert.False(cleanMicro.IsActive);
        Assert.False(cleanMicro.HoldPosition);
        Assert.False(cleanMicro.HasActiveHazard);
        Assert.Equal(MicroFloorConstraint.None, cleanMicro.FloorConstraint);

        duty.StartCycle();
        for (var i = 0; i < 4; i++)
        {
            StepCombatFrame(provider, world, routine);
            micro.LatestMicroRequest = BuildReEngageMicro(cleanDomain, hasHazard: false);
            ((IFrameworkUpdate)duty).OnFrameworkUpdate();
            ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        }

        Assert.True(duty.CurrentDutyContext.IsNonBossCombatHold);
        Assert.NotEqual("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);

        // 2. Corridor floor conflict: emits CombatNavexOnly without HoldPosition or HasActiveHazard.
        var blockedFloor = new DynamicFloorGrid();
        blockedFloor.SetAnchorCenteredAt(startXZ, start.Y);
        Assert.True(blockedFloor.SetCellState(startXZ, DynamicFloorCellState.Blocked));
        var conflictDomain = new WalkableDomain(ArenaBounds.CreateUnbounded(), corridorPatch: null, floorGrid: blockedFloor);
        var conflictMicro = BuildReEngageMicro(conflictDomain, hasHazard: false);
        Assert.Equal(MicroFloorConstraint.CombatNavexOnly, conflictMicro.FloorConstraint);
        Assert.False(conflictMicro.HoldPosition);
        Assert.False(conflictMicro.HasActiveHazard);

        StepCombatFrame(provider, world, routine);
        micro.LatestMicroRequest = conflictMicro;
        ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        Assert.NotEqual("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.True(mockNav.PlanCreateCount > 0);

        // 3. Real active hazard: MicroSolver preempts and CombatPositioning yields.
        var hazardMicro = BuildReEngageMicro(cleanDomain, hasHazard: true);
        Assert.True(hazardMicro.IsActive);
        Assert.True(hazardMicro.HasActiveHazard);
        StepCombatFrame(provider, world, routine);
        micro.LatestMicroRequest = hazardMicro;
        ((IFrameworkUpdate)duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)movement).OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.Equal("YieldToPlanarMechanics", positioning.LastDiagnostics.SkipReason);
    }
}
