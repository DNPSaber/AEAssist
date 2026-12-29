using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.ClientState.Conditions;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// M1–M10 全管线多帧闭环回归测试：严格按生产框架更新顺序（P5 <see cref="CombatRoutineService"/> →
/// P10 <see cref="DutyFlowService"/> → P11 <see cref="MovementService"/> / <see cref="MovementArbiter"/>）
/// 驱动真实 DI 装配的跨模块闭环场景。
/// </summary>
public sealed class MovementClosedLoopPipelineTests : IDisposable
{
    private const uint Territory = 1040u;
    private const uint BossDataId = 272u;
    private const ulong BossObjectId = 900UL;
    private const ulong NpcTankId = 10UL;
    private const ulong MobId = 201UL;
    private const uint HardcastSpellId = 163u;
    private const uint InstantGcdId = 2240u;
    private const uint CircleAoeActionId = 34567u;
    private const uint GazeActionId = 34568u;

    private readonly string _rootDir = Directory.CreateTempSubdirectory("ae4-m1m10-").FullName;
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

    private string FlowsDir => Path.Combine(_rootDir, "flows");

    private string TimelinesDir => TimelinePackTestFixture.PackRoot(_rootDir);

    public MovementClosedLoopPipelineTests()
    {
        Directory.CreateDirectory(FlowsDir);
    }

    // ─────────────────────────── M1 ───────────────────────────

    [Fact]
    public void M1_StopLagFramesStopFlushCriticalFrameProducesZeroMovementCastCancels()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var commitment = provider.GetRequiredService<ICasterMoveCommitmentChannel>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());

        mockMovement.StopLagFrames = 2;
        mockData.SetActionGeometry(
            CircleAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));

        SetupInDuty(world, JobId.BlackMage, JobRole.MagicDps, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(12f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss"),
            new SimEntity(MakeAoeCaster(205UL, Vector3.Zero, CircleAoeActionId, remainingMs: 4_000L), "AoeCaster")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2_000, rangeYalms: 25f));
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, castMs: 0, rangeYalms: 25f));

        var spellKey = new ActionCatalogKey("m1.hardcast");
        InstallHostileRotation(routine, spellKey, HardcastSpellId, ContractActionKind.Gcd, JobId.BlackMage);

        // 先放一发瞬发 GCD 触发 2500ms 正常 GCD 冷却，随后在移动中向临界帧推进。
        Assert.True(world.TryUseAction(InstantGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossObjectId)).Succeeded);

        // 推进至 GCD 剩余 ~200ms 时处于主动滑步/移动状态，发布 StopFlush 承诺（Margin = 60ms）。
        world.Advance(2_300);
        mockMovement.MoveTowards(new Vector3(-8f, 0f, 0f));
        world.Advance(20);
        Assert.True(world.Player.IsMoving);

        var submittedWhileMoving = false;
        var sawStopFlush = false;
        var hardcastSubmitted = false;

        for (var i = 0; i < 20; i++)
        {
            var commit = new CasterMoveCommitment
            {
                PlannedNextCastMs = 2_000,
                StopFlushMarginMs = 60,
                Flags = CasterMoveCommitmentFlags.IsValid
                    | CasterMoveCommitmentFlags.RequestSlidecastAdvance
                    | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
            };
            commitment.Publish(in commit, world.MonotonicTimeMs);

            var movingBeforeP5 = world.Player.IsMoving;
            var attemptsBefore = routine.Snapshot.Attempts.Count;
            StepCombatFrame(provider, world, routine, advanceMs: 0);
            var attemptsAfter = routine.Snapshot.Attempts.Count;

            if (attemptsAfter > attemptsBefore)
            {
                if (movingBeforeP5)
                    submittedWhileMoving = true;
                hardcastSubmitted = true;
            }

            movement.OnFrameworkUpdate();
            if (arbiter.IsStopFlushActive)
                sawStopFlush = true;

            world.Advance(40);
            if (hardcastSubmitted && world.CastingActionId == 0u)
                break;
        }

        Assert.True(sawStopFlush);
        Assert.True(hardcastSubmitted);
        Assert.False(submittedWhileMoving, "P5 submitted hardcast while player was still moving during StopLagFrames.");
        Assert.NotEqual(CastCancelReason.Movement, routine.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    // ─────────────────────────── M2 ───────────────────────────

    [Fact]
    public void M2_ContinuousHardcastAcrWithCombatPositioningBreaksCastHoldStarvationWithoutCancellingCast()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 45 }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Summoner, JobRole.MagicDps, inCombat: true, started: true, pos: new Vector3(0f, 1f, 0f));
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(23f, 1f, 0f), inCombat: true)]);
        // 小怪在 24y 处：仍在 25y 射程内可以连续起读，但超出法系站位回拉阈值（21y），触发 CombatPositioning 持续请求移位。
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(24f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetCurrentTarget(MobId);
        // 5000ms 长读条（4.55s 非滑步期 > CastHoldStarvationDurationSec=3.5s）：验证在读条期间触发饥饿信号但不打断读条，
        // 读条完成后 P5 发布 HoldCasts 打破活锁，让 CombatPositioning 顺利迈步进射程。
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 5_000, rangeYalms: 25f));

        var spellKey = new ActionCatalogKey("m2.hardcast");
        InstallHostileRotation(routine, spellKey, HardcastSpellId, ContractActionKind.Gcd, JobId.Summoner);

        duty.StartCycle();

        var sawCastHold = false;
        var sawStarvationHold = false;
        for (var i = 0; i < 160; i++)
        {
            StepAll(provider, world, routine, duty, movement, advanceMs: 100);
            if (arbiter.LastLockReason == MovementLockReason.CombatPositioningCastHold)
                sawCastHold = true;
            if (arbiter.ShouldHoldCastsForMovement)
                sawStarvationHold = true;
            if (sawStarvationHold && world.Player.PositionYalms.X >= 3.0f)
                break;
        }

        Assert.True(sawCastHold);
        Assert.True(sawStarvationHold);
        Assert.True(world.Player.PositionYalms.X >= 3.0f, $"Caster stayed pinned at X={world.Player.PositionYalms.X:F2}");
        Assert.NotEqual(CastCancelReason.Movement, routine.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    // ─────────────────────────── M3 ───────────────────────────

    [Fact]
    public void M3_BuiltinMechanicsGazeAndTimelineFaceAwayArbitrateWithoutBmr()
    {
        WriteDeclarativeGazeDuty(Territory, GazeActionId, durationSec: 1.5f);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.DutyFlow.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: true, started: true, pos: Vector3.Zero);
        provider.GetRequiredService<EncounterHost>().PrewarmTerritoryForReplay(Territory, TimeSpan.FromSeconds(30));
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        // 先发布首帧初始化事件窗游标，再让 Boss 开始咏唱凝视（1.5s），同步推进 CombatElapsedMs。
        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 500L });
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true), "GazeBoss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        StepCombatFrame(provider, world, routine, advanceMs: 0);

        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1_000L });
        world.SetEntities([
            new SimEntity(
                MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true) with
                {
                    IsCasting = true,
                    CastActionId = GazeActionId,
                    CastRemainingMs = 1_500L
                },
                "GazeBoss")
        ]);
        StepCombatFrame(provider, world, routine, advanceMs: 0);

        var attackKey = new ActionCatalogKey("m3.attack");
        InstallHostileRotation(routine, attackKey, InstantGcdId, ContractActionKind.Gcd, JobId.Machinist);

        // 推进 1_350ms（剩余 0.15s，位于 Gaze 预锁向窗内）：同步更新 Boss 实时剩余咏唱，关闭 BMR 时 ValidateLive 同样拦截面向目标技能，且仲裁器施加 MicroFacing。
        world.Advance(1_350);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_350L });
        world.SetEntities([
            new SimEntity(
                MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true) with
                {
                    IsCasting = true,
                    CastActionId = GazeActionId,
                    CastRemainingMs = 150L
                },
                "GazeBoss")
        ]);
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        movement.OnFrameworkUpdate();
        Assert.True(mechanics.LatestMicroRequest.LockedFacingRad.HasValue);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.Empty(routine.Snapshot.Attempts);

        // 2. 凝视结束后开启 TimelineFaceAway：仍受 UserManualOverride 抢占，且在关闭 BMR 时同样拦截面向目标技能。
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.Advance(1_500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 3_850L });
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        movement.OnFrameworkUpdate();
        Assert.False(mechanics.LatestMicroRequest.LockedFacingRad.HasValue);

        var attemptsBeforeFaceAway = routine.Snapshot.Attempts.Count;
        var faceAway = Assert.IsAssignableFrom<IFaceAwayControl>(routine);
        Assert.True(faceAway.FaceAway(1_000));

        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementLockReason.ExternalFacing, arbiter.LastLockReason);
        Assert.Equal(attemptsBeforeFaceAway, routine.Snapshot.Attempts.Count);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        mockMovement.SimulatedUserManualOverride = true;
        world.SetPlayer(world.Player with { FacingRadians = 0.25f });
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);
        Assert.Equal(0.25f, world.Player.FacingRadians, 3);
    }

    // ─────────────────────────── M4 ───────────────────────────

    [Fact]
    public void M4_EventItemAndMountCastsProtectedByCastHoldThroughoutFullDuration()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        BattleCastRead? overrideCast = null;
        var actionProxy = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.ReadCurrentCast) && overrideCast is not null)
                return overrideCast;
            if (method.Name == nameof(IMemApiAction.CurrentCastingActionId) && overrideCast is not null)
                return overrideCast.Value.ActionId;
            return method.Invoke(world, args);
        });
        var provider = BuildProvider(world, out var config, configureServices: s => s.AddSingleton<IMemApiAction>(actionProxy));
        config.DutyFlow.Enabled = true;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Summoner, JobRole.MagicDps, inCombat: false, started: true, pos: Vector3.Zero);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2_000, rangeYalms: 25f));
        duty.StartCycle();

        // 先设置 EventItem / Mount 读条，再预热 2 帧让 DutyFlow 进入 RunningDuty 发出活跃宏观请求。
        overrideCast = new BattleCastRead(ActionId: 90001u, ActionType: 9, TargetObjectId: 0UL, IsMountOrEventItem: true);
        var startPos = world.Player.PositionYalms;
        for (var i = 0; i < 3; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(duty.LatestMacroRequest.IsActive);

        for (var i = 0; i < 6; i++)
        {
            StepAll(provider, world, routine, duty, movement, advanceMs: 50);
            Assert.Equal(MovementLockReason.MacroCastHold, arbiter.LastLockReason);
            Assert.False(mockMovement.IsOverrideActive);
            Assert.Equal(startPos, world.Player.PositionYalms);
        }

        // EventItem 读条结束后，下一帧立刻恢复宏观移动。
        overrideCast = null;
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(MovementOwner.MacroNavex, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);
    }

    // ─────────────────────────── M5 ───────────────────────────

    [Fact]
    public void M5_DeadBetweenAreas51AndOccupiedClearMicroRequestAndArbiterWithoutBlockingDutyFlow()
    {
        var world = new SimulatedCombatWorld();
        var condition = new MutableConditionStub();
        var provider = BuildProvider(world, out var config, configureServices: s => s.AddSingleton<ICondition>(condition));
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());

        mockData.SetActionGeometry(
            CircleAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: true, started: true, pos: Vector3.Zero);
        provider.GetRequiredService<EncounterHost>().PrewarmTerritoryForReplay(Territory, TimeSpan.FromSeconds(30));
        world.SetEntities([
            new SimEntity(MakeAoeCaster(205UL, Vector3.Zero, CircleAoeActionId, remainingMs: 2_000L), "OriginAoe")
        ]);

        // 正常存活：MicroSolver 抢占移动。
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.True(mechanics.LatestMicroRequest.IsActive);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);

        // 1. 玩家死亡：同帧清零 LatestMicroRequest 并释放 MovementArbiter。
        world.SetPlayer(world.Player with { IsDead = true });
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MicroMovementRequest.None, mechanics.LatestMicroRequest);
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);

        // 2. 复活恢复后触发 BetweenAreas51：同帧清零并不再移动。
        world.SetPlayer(world.Player with { IsDead = false, PositionYalms = Vector3.Zero });
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);

        condition.Set(ConditionFlag.BetweenAreas51, true);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MicroMovementRequest.None, mechanics.LatestMicroRequest);
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);
        condition.Set(ConditionFlag.BetweenAreas51, false);

        // 3. 过场占用（WatchingCutscene）：同帧清零并不阻塞 DutyFlow。
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);

        condition.Set(ConditionFlag.WatchingCutscene, true);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MicroMovementRequest.None, mechanics.LatestMicroRequest);
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);
    }

    // ─────────────────────────── M6 ───────────────────────────

    [Fact]
    public void M6_FourWayPreemptionWithAsyncNavexAndAsyncSolverLeaksZeroPlansAndWatchdogRecovers()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 35, "y": 1, "z": 0 }, "clearRadiusYalms": 25 }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = true;
        config.DutyFlow.GetActiveRunPlan().StuckAbortTimeoutSec = 14f;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());

        mockData.SetActionGeometry(
            CircleAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));
        mockNav.IsAvailable = true;
        mockNav.IsGroundReady = true;
        mockNav.DeferPlanCompletion = true;

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: false, started: true, pos: Vector3.Zero);
        duty.StartCycle();

        // 阶段 1：MacroNavex 异步 Planning（持续 1.5s），看门狗应累计卡死时长（不被误重置）。
        for (var i = 0; i < 15; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 100);
        var stuckBeforePreempt = duty.GetDebugSnapshot().FlowSnapshot.StuckSnapshot.StuckDurationSec;
        Assert.True(stuckBeforePreempt >= 1.0f);
        Assert.True(mockNav.ActivePlanCount <= 1);

        // 阶段 2：刷出脚下 AoE → 异步 MicroSolver 抢占，看门狗必须冻结（不重置为 0，也不增长）。
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.SetEntities([
            new SimEntity(MakeAoeCaster(205UL, world.Player.PositionYalms, CircleAoeActionId, remainingMs: 2_500L), "Aoe")
        ]);
        for (var i = 0; i < 6; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockNav.ActivePlanCount <= 1);

        // 阶段 3：用户手动覆写抢占 MicroSolver，随后释放滞回并脱离危险回归 MacroNavex。
        mockMovement.SimulatedUserManualOverride = true;
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);
        mockMovement.SimulatedUserManualOverride = false;
        world.SetEntities([]);
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.Advance(500);

        // 阶段 4：模拟玩家被墙角彻底卡住（实际移速受阻归零）且 Navex 持续 Planning，
        // 看门狗依次走完 MicroDeflect(3s) -> NavexReplan(7s) -> AbortAndRequeue(30s 最小配置阈值) 且零计划泄漏。
        mockMovement.MovementSpeedOverrideYalmsPerSec = 0f;
        var sawMicroDeflect = false;
        var sawNavexReplan = false;
        var sawAbort = false;
        for (var i = 0; i < 160 && duty.CycleState == DutyCycleState.RunningDuty; i++)
        {
            StepAll(provider, world, routine, duty, movement, advanceMs: 250);
            var stage = duty.GetDebugSnapshot().FlowSnapshot.StuckSnapshot.Stage;
            if (stage == StuckRecoveryStage.MicroDeflect)
                sawMicroDeflect = true;
            else if (stage == StuckRecoveryStage.NavexReplan)
                sawNavexReplan = true;
            else if (stage == StuckRecoveryStage.AbortAndRequeue)
                sawAbort = true;
            Assert.True(mockNav.ActivePlanCount <= 1, $"Navex plan leak detected: ActivePlanCount={mockNav.ActivePlanCount}");
        }

        Assert.True(sawMicroDeflect);
        Assert.True(sawNavexReplan);
        Assert.True(sawAbort || duty.CycleState is DutyCycleState.LeavingDuty or DutyCycleState.Error);
        duty.StopCycle();
        movement.OnFrameworkUpdate();
        Assert.Equal(0, mockNav.ActivePlanCount);
    }

    // ─────────────────────────── M7 ───────────────────────────

    [Fact]
    public void M7_RealCombatRoutinePipelinePropagatesDowntimeForecastToMechanicsAndOverlapsUntargetable()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var timelineSnapshot = provider.GetRequiredService<CombatTimelineService>();
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());

        mockData.SetActionGeometry(
            CircleAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 6, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));

        SetupInDuty(world, JobId.BlackMage, JobRole.MagicDps, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 10_000L });
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(12f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss"),
            new SimEntity(MakeAoeCaster(205UL, Vector3.Zero, CircleAoeActionId, remainingMs: 4_000L), "DelayedAoe")
        ]);
        world.SetCurrentTarget(BossObjectId);

        // 距停手窗剩余 500ms，而脚下 6y AoE 逃离位移耗时 > 1000ms：二者重叠，必须激活 OverlapsUntargetable。
        timelineSnapshot.SetDowntimeForecast(new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 10_500L,
            WindowFlags = TimelineWindowFlags.Untargetable,
            Source = TimelineDowntimeForecastSource.HpThreshold,
            TargetPhaseId = "p2"
        });

        StepCombatFrame(provider, world, routine, advanceMs: 50);

        var hints = routine.Snapshot.LastFrame.WorldHints;
        Assert.True(hints.IsAvailable);
        Assert.Equal(500L, hints.NextDowntimeInMs);
        Assert.True(hints.MovementPlan.IsAvailable);
        Assert.Equal(500, hints.MovementPlan.NextUntargetableInMs);
        Assert.True(hints.MovementPlan.UntargetableSoon);
        Assert.True(hints.MovementPlan.SegmentCount >= 1);
        Assert.True(
            (hints.MovementPlan.GetSegment(0).Flags & MovementSegmentFlags.OverlapsUntargetable) != 0,
            $"Expected OverlapsUntargetable flag on segment 0, flags={hints.MovementPlan.GetSegment(0).Flags}");
    }

    // ─────────────────────────── M8 ───────────────────────────

    [Fact]
    public void M8_TransientFrameUnavailableBlocksStaleMacroStealInCombatAndPreservesHazardCursor()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var capture = new StubCombatEventCapture();
        var provider = BuildProvider(world, out var config, configureServices: s => s.AddSingleton<IMemApiCombatEventCapture>(capture));
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: false, started: true, pos: Vector3.Zero);
        duty.StartCycle();

        // 脱战建立宏观移动请求，随后进战并由 AutoHazardSensor 摄入 seq=77 的 MapEffect 事件。
        for (var i = 0; i < 3; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(duty.LatestMacroRequest.IsActive);

        world.SetEncounter(world.Encounter with { InCombat = true });
        capture.Pending =
        [
            new CombatEvent(CombatEventKind.MapEffect, BossObjectId, 55001u, world.MonotonicTimeMs, SourceOrdinal: 2, SourceSequence: 77UL, AuxiliaryValue: 1u)
            {
                EffectPositionYalms = new Vector3(1f, 0f, 0f)
            }
        ];
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Equal(1, mechanics.LastHazardCount);

        // 瞬时单帧丢帧（TryPublish 返回 false → OnFrameUnavailable）：
        // 战斗中 DutyFlow 不得保留陈旧 LatestMacroRequest 抢权，且 AutoHazardSensor 必须保留游标。
        world.SetSourceLoss(true);
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.False(duty.LatestMacroRequest.IsActive);
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.Equal(0, mechanics.LastHazardCount);

        // 恢复帧采样，环形缓冲仍残留同一条 seq=77 事件：因游标被保留，绝不重复摄入。
        world.SetSourceLoss(false);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Equal(0, mechanics.LastHazardCount);
    }

    // ─────────────────────────── M9 ───────────────────────────

    [Fact]
    public void M9_DutyFlowInteractableSuppressesProactiveCombatRoutineAndAllowsUninterruptedInteraction()
    {
        WriteFlow("""
            { "id": "door_1", "kind": "Interactable", "position": { "x": 2, "y": 0, "z": 0 }, "dataId": 2001234, "interactableKind": "Door" },
            { "id": "after", "kind": "PullAnchor", "position": { "x": 20, "y": 0, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.ProactiveAttackEnabled = true;
        config.TargetSelector.Enabled = true;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var interaction = Assert.IsType<MockMemApiWorldInteraction>(provider.GetRequiredService<IMemApiWorldInteraction>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        var doorId = 6001UL;
        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: false, started: true, pos: new Vector3(1.5f, 0f, 0f));
        // 旁边同时有一只射程内敌对小怪和可交互大门：开启 ProactiveAttackEnabled 时，进入 Interactable 必须抑制主动出招。
        world.SetEntities([
            MakeInteractable(doorId, 2001234u, new Vector3(2f, 0f, 0f), 0.5f, "Door", SimObjectKind.EventObj),
            new SimEntity(MakeHostile(MobId, new Vector3(5f, 0f, 0f), inCombat: false), "NearbyMob")
        ]);
        world.SetCurrentTarget(MobId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2_500, rangeYalms: 5f));
        var condition = Assert.IsType<MockCondition>(provider.GetRequiredService<ICondition>());
        interaction.OnInteracted = id =>
        {
            condition.IsOccupied = true;
            Assert.True(world.TryUseAction(HardcastSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(id)).Succeeded);
        };

        duty.StartCycle();
        // 先推进 2 帧让 DutyFlow 进入 RunningDuty 与 Interactable 节点并下发 SetCombatActive(false, true)，再安装 ACR 验证抑制。
        for (var i = 0; i < 3; i++)
        {
            StepCombatFrame(provider, world, routine, advanceMs: 50);
            duty.OnFrameworkUpdate();
            if (routine.IsExternalCombatSuppressed)
                break;
        }
        Assert.True(routine.IsExternalCombatSuppressed);

        var key = new ActionCatalogKey("m9.proactive");
        InstallHostileRotation(routine, key, InstantGcdId, ContractActionKind.Gcd, JobId.Machinist);
        var attemptsBeforeInteract = routine.Snapshot.Attempts.Count;

        for (var i = 0; i < 10 && interaction.InteractedEntityIds.Count == 0; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 100);

        Assert.Contains(doorId, interaction.InteractedEntityIds);
        StepAll(provider, world, routine, duty, movement, advanceMs: 250);
        Assert.False(routine.Snapshot.HostState.ActionsSuppressed);

        // Occupied clears before the interaction cast finishes.
        condition.IsOccupied = false;
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(routine.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(HardcastSpellId, world.CastingActionId);
        Assert.Null(routine.Snapshot.Verdicts.LastCastCancel);

        StepAll(provider, world, routine, duty, movement, advanceMs: 1_800);
        Assert.True(world.TryUseAction(InstantGcdId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(MobId)).Succeeded);
        Assert.True(world.HasQueuedAction);
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.False(world.HasQueuedAction);
        Assert.Equal(HardcastSpellId, world.CastingActionId);
        Assert.Equal(0, duty.CurrentNodeIndex);

        StepAll(provider, world, routine, duty, movement, advanceMs: 400);
        Assert.Equal(HardcastSpellId, world.LastSuccessfulActionId);
        Assert.True(world.TryUpdateEntity(doorId, static e => e with { IsInteractable = false }));
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(1, duty.CurrentNodeIndex);
        Assert.Single(interaction.InteractedEntityIds);
        Assert.Equal(attemptsBeforeInteract, routine.Snapshot.Attempts.Count);
    }

    // ─────────────────────────── M10 ───────────────────────────

    [Fact]
    [Trait("suite", "slow")]
    public void M10_StillnessWindowEmergencyStopBlocksMacroAndControlMovementToggleOffIsZeroIntrusion()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 0, "z": 0 } }
            """);
        WritePyreticScriptDuty(Territory);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var encounterHost = provider.GetRequiredService<EncounterHost>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockData = Assert.IsType<MockMemApiData>(provider.GetRequiredService<IMemApiData>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        mockData.SetActionGeometry(
            CircleAoeActionId,
            new ActionGeometryInfo(CastType: 2, EffectRange: 5, XAxisModifier: 0, Range: 40, TargetArea: true, OmenId: 1));

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: true, started: true, pos: Vector3.Zero);
        provider.GetRequiredService<EncounterHost>().PrewarmTerritoryForReplay(Territory, TimeSpan.FromSeconds(30));
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(10f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "PyreticBoss"),
            new SimEntity(MakeAoeCaster(205UL, Vector3.Zero, CircleAoeActionId, remainingMs: 2_500L), "Aoe")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));

        // 先触发一次帧更新以启动 EncounterHost 后台预热 Pyretic 脚本；休眠礼让 CPU 避免 8 分片并发饿死后台 Roslyn 编译。
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        var scriptLoadSw = System.Diagnostics.Stopwatch.StartNew();
        while (!encounterHost.IsCustomScriptActive && scriptLoadSw.ElapsedMilliseconds < 30_000)
        {
            Thread.Sleep(25);
            StepCombatFrame(provider, world, routine, advanceMs: 20);
        }
        Assert.True(encounterHost.IsCustomScriptActive, $"Custom Pyretic script did not load: {encounterHost.GetDebugInfo().ScriptErrorSummary}");

        var key = new ActionCatalogKey("m10.attack");
        InstallHostileRotation(routine, key, InstantGcdId, ContractActionKind.Gcd, JobId.Machinist);

        duty.StartCycle();
        // 1. Pyretic 静止窗生效：纵使脚下有 AoE 且 DutyFlow 想跑图，仍必须原地 HoldPosition 急停且禁止出招！
        for (var i = 0; i < 4; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 50);

        Assert.False(mechanics.LatestMicroRequest.IsActive);
        Assert.True(mechanics.LatestMicroRequest.HoldPosition);
        Assert.True(mechanics.LatestMicroRequest.HasActiveHazard);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);
        Assert.Equal(Vector3.Zero, world.Player.PositionYalms);
        Assert.Empty(routine.Snapshot.Attempts);

        // 2. 战斗中途关闭 ControlMovement：同帧立即释放 MicroSolver，绝不滞留旧请求，零侵入放行 MacroNavex！
        config.Mechanics.ControlMovement = false;
        world.SetEncounter(world.Encounter with { InCombat = false });
        world.SetEntities([]);
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);

        Assert.Equal(MicroMovementRequest.None, mechanics.LatestMicroRequest);
        Assert.NotEqual(MovementOwner.MicroSolver, arbiter.Owner);
    }

    // ─────────────────────────── B03 反例：持续解释器 ───────────────────────────

    // ─────────────────────────── B05：更新边界、发布与单次运动裁决 ───────────────────────────

    /// <summary>
    /// P10 新接敌锚点在同一 Update 内即对 P11 可见：P5 决策/发布 → P10 更新战斗锚点 → P11 单次统一运动仲裁，
    /// 不先按旧锚点发出一次移动。测试用同一边界（<see cref="FrameworkUpdateScope.EnterPipeline"/>）驱动真实 DI 装配。
    /// </summary>
    [Fact]
    public void B05_P10NewCombatAnchorVisibleInSameUpdateMovementArbitration()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 40 }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var positioning = provider.GetRequiredService<CombatPositioningController>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Summoner, JobRole.MagicDps, inCombat: false, started: true, pos: new Vector3(0f, 1f, 0f));
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(26f, 1f, 0f), inCombat: true)]);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(28f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetCurrentTarget(null);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2_000, rangeYalms: 40f));
        duty.StartCycle();

        long anchorUpdateSeq = 0;
        var ownerAtFirstAnchor = MovementOwner.None;
        var positioningActiveAtFirstAnchor = false;
        var movedAtFirstAnchor = false;
        var sawAnchor = false;
        for (var i = 0; i < 40 && !sawAnchor; i++)
        {
            world.Advance(50);
            using var update = FrameworkUpdateScope.EnterPipeline();
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            duty.OnFrameworkUpdate();
            var anchorNow = duty.LatestCombatAnchor.IsActive;
            var updateSeq = update.Sequence;
            movement.OnFrameworkUpdate();
            if (!anchorNow)
                continue;

            // P10 本次更新了锚点：同一次 Update 的 P11 已经按新锚点取得战斗走位控制（不是旧锚点/无移动）。
            sawAnchor = true;
            anchorUpdateSeq = updateSeq;
            ownerAtFirstAnchor = arbiter.Owner;
            positioningActiveAtFirstAnchor = positioning.LatestCombatPositioningRequest.IsActive;
            movedAtFirstAnchor = mockMovement.IsOverrideActive;
            Assert.Equal(updateSeq, movement.LastArbitrationUpdateSeq);
            Assert.True(update.Scope!.MovementArbitrated);
            Assert.True(update.Scope.TryGetDutyMovement(out _));
        }

        Assert.True(sawAnchor, "DutyFlow never published a combat anchor.");
        Assert.True(anchorUpdateSeq > 0);
        Assert.Equal(MovementOwner.CombatPositioning, ownerAtFirstAnchor);
        Assert.True(positioningActiveAtFirstAnchor);
        Assert.True(movedAtFirstAnchor, "P11 did not drive the new combat anchor in the same update.");
    }

    /// <summary>
    /// P5 采样/帧发布失败（跳帧）：机制微运动在上帧有效，但本次 Update 的战斗运动发布槽必须无效，
    /// P11 不得沿用上帧旧微运动；下一次成功采样按实测恢复微运动驱动。
    /// </summary>
    [Fact]
    public void B05_P5FrameUnavailable_InvalidatesCombatPublication_OldMicroNotReused_NextUpdateRecovers()
    {
        WriteDeclarativeGazeDuty(Territory, GazeActionId, durationSec: 1.5f);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = true;
        config.Mechanics.AsyncSolverEnabled = false;
        config.DutyFlow.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var mechanics = provider.GetRequiredService<MechanicsCoordinator>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: true, started: true, pos: Vector3.Zero);
        provider.GetRequiredService<EncounterHost>().PrewarmTerritoryForReplay(Territory, TimeSpan.FromSeconds(30));
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 500L });
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true), "GazeBoss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        StepCombatFrame(provider, world, routine, advanceMs: 0);

        world.Advance(500);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 1_000L });
        world.SetEntities([
            new SimEntity(
                MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true) with
                {
                    IsCasting = true,
                    CastActionId = GazeActionId,
                    CastRemainingMs = 1_500L
                },
                "GazeBoss")
        ]);
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        // 等待机制脚本完成异步编译（生产后台编译；测试用同帧泵推进并限时）。
        var encounterHost = provider.GetRequiredService<EncounterHost>();
        var scriptLoadSw = System.Diagnostics.Stopwatch.StartNew();
        while (!encounterHost.IsCustomScriptActive && scriptLoadSw.ElapsedMilliseconds < 10_000)
        {
            Thread.Sleep(25);
            StepCombatFrame(provider, world, routine, advanceMs: 0);
        }
        Assert.True(encounterHost.IsCustomScriptActive, $"Gaze script did not load: {encounterHost.GetDebugInfo().ScriptErrorSummary}");
        InstallHostileRotation(routine, new ActionCatalogKey("b05.gaze"), InstantGcdId, ContractActionKind.Gcd, JobId.Machinist);
        world.Advance(1_350);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_350L });
        world.SetEntities([
            new SimEntity(
                MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true) with
                {
                    IsCasting = true,
                    CastActionId = GazeActionId,
                    CastRemainingMs = 150L
                },
                "GazeBoss")
        ]);
        // 凝视进入预锁向窗：机制微请求锁定面向，P11 本次以 MicroSolver 执行。
        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            movement.OnFrameworkUpdate();
        }
        Assert.True(mechanics.LatestMicroRequest.LockedFacingRad.HasValue, "Mechanics never produced a micro facing request.");
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);

        // 下一帧：采样失败/跳帧。本次发布槽必须不可见，P11 不得沿用上帧旧微运动。
        world.SetSourceLoss(true);
        world.Advance(50);
        using (var failed = FrameworkUpdateScope.EnterPipeline())
        {
            world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_400L });
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            Assert.False(failed.Scope!.TryGetCombatMovement(out _));

            movement.OnFrameworkUpdate();
            Assert.NotEqual(MovementOwner.MicroSolver, arbiter.Owner);
        }

        // 下一次成功采样：发布槽重新有效，P11 按实测恢复微运动驱动。
        world.SetSourceLoss(false);
        world.Advance(50);
        using (var recovered = FrameworkUpdateScope.EnterPipeline())
        {
            world.SetEncounter(world.Encounter with { CombatElapsedMs = 2_450L });
            world.SetEntities([
                new SimEntity(
                    MakeHostile(BossObjectId, new Vector3(0f, 0f, 4f), inCombat: true, dataId: BossDataId, isBoss: true) with
                    {
                        IsCasting = true,
                        CastActionId = GazeActionId,
                        CastRemainingMs = 50L
                    },
                    "GazeBoss")
            ]);
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            Assert.True(recovered.Scope!.TryGetCombatMovement(out _));
            movement.OnFrameworkUpdate();
            Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        }
    }

    /// <summary>
    /// P5 服务抛错不阻塞独立流程：DutyFlow 仍更新战斗锚点并发布，P11 仍按新锚点执行唯一一次运动裁决；
    /// 本次战斗运动发布槽不可见，不用旧战斗请求。
    /// </summary>
    [Fact]
    public void B05_P5FailureDoesNotBlockP10AnchorOrP11Arbitration()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 40 }
            """);

        var world = new SimulatedCombatWorld();
        // P5 在帧消费者之后抛错：DutyFlow 已取得本帧世界状态、战斗走位已捕获当帧，但 P5 发布未完成。
        var actionProxy = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.ReadCurrentCast)
                && FrameworkUpdateScope.Current is { IsPipelineUpdate: true } scope
                && !scope.MovementArbitrated)
                throw new InvalidOperationException("injected P5 sample fault");
            return method.Invoke(world, args);
        });
        var provider = BuildProvider(world, out var config, services => services.AddSingleton<IMemApiAction>(actionProxy));
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Summoner, JobRole.MagicDps, inCombat: false, started: true, pos: new Vector3(0f, 1f, 0f));
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(26f, 1f, 0f), inCombat: true)]);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(28f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetCurrentTarget(null);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2_000, rangeYalms: 40f));
        duty.StartCycle();

        var sawAnchor = false;
        for (var i = 0; i < 40; i++)
        {
            world.Advance(50);
            using var update = FrameworkUpdateScope.EnterPipeline();
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            Assert.False(update.Scope!.TryGetCombatMovement(out _));

            duty.OnFrameworkUpdate();
            var arbitrationsBefore = movement.ArbitrationCount;
            movement.OnFrameworkUpdate();
            Assert.True(update.Scope.MovementArbitrated);
            Assert.Equal(arbitrationsBefore + 1, movement.ArbitrationCount);
            if (!duty.LatestCombatAnchor.IsActive)
                continue;

            sawAnchor = true;
            Assert.True(update.Scope.TryGetDutyMovement(out _));
            break;
        }

        // P10 锚点仍可见且 P11 每帧仍执行唯一一次裁决；P5 失败不阻塞独立流程。
        Assert.True(sawAnchor, "P10 anchor did not update when P5 failed.");
    }

    /// <summary>
    /// 同一次 Update 只允许一次最终运动裁决：重复调用 P11 直接返回，不通过第二次仲裁覆盖用户手操接管或旧锚点。
    /// </summary>
    [Fact]
    public void B05_ManualTakeoverAndQueuedProtection_SingleFinalMovementArbitrationPerUpdate()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 0, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.Enabled = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Machinist, JobRole.RangedDps, inCombat: false, started: true, pos: Vector3.Zero);
        duty.StartCycle();
        for (var i = 0; i < 5 && !duty.LatestMacroRequest.IsActive; i++)
        {
            world.Advance(50);
            using var update = FrameworkUpdateScope.EnterPipeline();
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            duty.OnFrameworkUpdate();
            movement.OnFrameworkUpdate();
        }
        Assert.True(duty.LatestMacroRequest.IsActive);
        Assert.True(mockMovement.IsOverrideActive);

        // 用户手操接管：同一次 Update 内即使 P11 被重复调用，也不得再仲裁一次反向纠正用户。
        mockMovement.SimulatedUserManualOverride = true;
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(4f, 0f, 0f) });
        world.Advance(50);
        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(
                provider.GetRequiredService<CombatRoutineHotkeys>(),
                new TimelineInterpreter(),
                provider.GetRequiredService<IBindingDispatcher>());
            duty.OnFrameworkUpdate();

            var arbitrationsBefore = movement.ArbitrationCount;
            movement.OnFrameworkUpdate();
            Assert.Equal(arbitrationsBefore + 1, movement.ArbitrationCount);
            Assert.Equal(update.Sequence, movement.LastArbitrationUpdateSeq);
            Assert.True(update.Scope!.MovementArbitrated);
            Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);
            Assert.False(mockMovement.IsOverrideActive);

            // 第二次调用（模拟重复派发/重入）直接返回，不触发第二次运动裁决或反向纠正。
            movement.OnFrameworkUpdate();
            Assert.Equal(arbitrationsBefore + 1, movement.ArbitrationCount);
            Assert.Equal(update.Sequence, movement.LastArbitrationUpdateSeq);
            Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);
            Assert.Equal(new Vector3(4f, 0f, 0f), world.Player.PositionYalms);
            Assert.False(mockMovement.IsOverrideActive);
        }
    }

    /// <summary>
    /// B06 目标行为（原 B03 反例已修复）：同一个持久 <see cref="TimelineInterpreter"/> 经真实宿主逐帧注入血量，
    /// 血量提前跌破 HP 阈值转入 p2 的当帧，选前消费者、选后消费者与 resolver 都看到同一次观测发布的
    /// “新阶段 p2 + 显式未知预报（不沿用上一阶段的剩余 250ms）”；同帧结束快照也是 p2 + 未知。
    /// </summary>
    [Fact]
    public void B06_PersistentInterpreterTransitionFrameConsumersSeeNewPhaseWithUnknownForecast()
    {
        var b03TimelineDir = TimelinePackTestFixture.DutyTimelineDir(_rootDir, "b03_persistent_interpreter");
        Directory.CreateDirectory(b03TimelineDir);
        File.WriteAllText(Path.Combine(b03TimelineDir, "encounter.json"), $$"""
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "b03_persistent_interpreter",
              "territoryId": {{Territory}},
              "title": "B03 persistent interpreter counterexample",
              "schedule": {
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
                          "trigger": { "kind": "hp-below", "hpPercent": 2.0, "entityDataId": {{BossDataId}} }
                        }
                      ]
                    },
                    {
                      "id": "p2",
                      "windows": [
                        { "offsetMs": 0, "durationMs": 3000, "window": "untargetable" }
                      ]
                    }
                  ]
                }
              }
            }
            """);
        TimelinePackTestFixture.EnsureIndex(_rootDir);

        var world = new SimulatedCombatWorld();
        CombatTimelineService? timelineSnapshot = null;
        var preObservations = new List<B03ForecastObservation>();
        var postObservations = new List<B03ForecastObservation>();
        var resolverObservations = new List<B03ForecastObservation>();
        var endOfFrameObservations = new List<B03ForecastObservation>();

        B03ForecastObservation Observe(in CombatFrame frame) => new(
            frame.Header.SampledAtMs,
            timelineSnapshot!.PhaseState.PhaseId ?? string.Empty,
            timelineSnapshot.PhaseState.TransitionCount,
            timelineSnapshot.DowntimeForecast.IsValid,
            timelineSnapshot.DowntimeForecast.IsValid ? timelineSnapshot.DowntimeForecast.DowntimeAtMs : 0L,
            frame.WorldHints.NextDowntimeInMs,
            frame.CurrentTarget.ObjectId ?? 0UL);

        var preConsumer = new B03RecordingFrameConsumer(frame => preObservations.Add(Observe(frame)));
        var postConsumer = new B03RecordingFrameConsumer(frame => postObservations.Add(Observe(frame)));

        var provider = BuildProvider(world, out var config, services =>
        {
            services.AddSingleton<IPreTargetFrameConsumer>(preConsumer);
            services.AddSingleton<ICombatFrameConsumer>(postConsumer);
        });
        // RuntimePathLayout 在首次解析服务时读取该根目录；把真实时间轴放到 _rootDir/Timelines 供持久解释器加载。
        config.DataRootOverride = _rootDir;
        config.CombatRoutine.IsEnabled = true;
        config.CombatRoutine.BossModIntegrationEnabled = false;
        config.Mechanics.Enabled = false;

        timelineSnapshot = provider.GetRequiredService<CombatTimelineService>();
        var routine = provider.GetRequiredService<CombatRoutineService>();
        // 生产经 DI 持有同一个 TimelineInterpreter 单例；逐帧复用同一个解释器才能验证“持续解释器”逐帧推进。
        var timelineInterpreter = new TimelineInterpreter();

        SetupInDuty(world, JobId.BlackMage, JobRole.MagicDps, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(12f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);

        // 不提交动作的观察用 resolver：确保 GCD 窗口每帧打开、resolver 每帧能看到本帧传给职业的 WorldHints。
        InstallHostileRotation(routine, new ActionCatalogKey("b03.observe"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage,
            onResolve: frame => resolverObservations.Add(new(
                frame.Header.SampledAtMs,
                timelineSnapshot!.PhaseState.PhaseId ?? string.Empty,
                timelineSnapshot.PhaseState.TransitionCount,
                timelineSnapshot.DowntimeForecast.IsValid,
                timelineSnapshot.DowntimeForecast.IsValid ? timelineSnapshot.DowntimeForecast.DowntimeAtMs : 0L,
                frame.WorldHints.NextDowntimeInMs,
                frame.CurrentTarget.ObjectId ?? 0UL)),
            returnNoDecision: true);

        B03ForecastObservation SnapshotObservation(long sampledAtMs) => new(
            sampledAtMs,
            timelineSnapshot!.PhaseState.PhaseId ?? string.Empty,
            timelineSnapshot.PhaseState.TransitionCount,
            timelineSnapshot.DowntimeForecast.IsValid,
            timelineSnapshot.DowntimeForecast.IsValid ? timelineSnapshot.DowntimeForecast.DowntimeAtMs : 0L,
            null,
            0UL);

        const float maxHp = 1_000_000f;
        void SetBossHpPercent(float hpPercent)
        {
            var hp = (uint)(maxHp * hpPercent / 100f);
            Assert.True(world.TryUpdateEntity(BossObjectId, entity => entity with
            {
                Snapshot = entity.Snapshot with { MaxHp = (uint)maxHp, CurrentHp = hp }
            }));
        }

        // t ∈ [250, 7500]：血量 1%/s 线性下降；斜率预测稳定给出 DowntimeAtMs = 8000（阈值 2%）。
        for (var t = 250L; t <= 7_500L; t += 250L)
        {
            world.Advance(250);
            world.SetEncounter(world.Encounter with { CombatElapsedMs = t });
            SetBossHpPercent(10f - t / 1_000f);
            StepCombatFrame(provider, world, routine, advanceMs: 0, timeline: timelineInterpreter);
            endOfFrameObservations.Add(SnapshotObservation(t));
        }

        // t=7750：血量提前跌破 2% → 同一持久解释器从 p1 转入 p2（停手窗 offset=0、3s）。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 7_750L });
        SetBossHpPercent(1.9f);
        StepCombatFrame(provider, world, routine, advanceMs: 0, timeline: timelineInterpreter);
        endOfFrameObservations.Add(SnapshotObservation(7_750L));

        // t=8000：p2 持续；上一帧 Tick 已清空旧预报。
        world.Advance(250);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 8_000L });
        SetBossHpPercent(1.9f);
        StepCombatFrame(provider, world, routine, advanceMs: 0, timeline: timelineInterpreter);
        endOfFrameObservations.Add(SnapshotObservation(8_000L));

        // 前置：时间轴由真实宿主加载，同一解释器逐帧算出 8000ms 预报；转阶段前一帧消费者剩余 500ms。
        Assert.NotNull(timelineSnapshot.Current);
        var lastP1Pre = Assert.Single(preObservations, o => o.SampledAtMs == 7_500L);
        Assert.Equal("p1", lastP1Pre.PhaseId);
        Assert.True(lastP1Pre.ForecastValid);
        Assert.Equal(8_000L, lastP1Pre.ForecastDowntimeAtMs);
        Assert.Equal(500L, lastP1Pre.NextDowntimeInMs);
        Assert.Equal(BossObjectId, lastP1Pre.TargetId);

        // 目标行为（转阶段当帧）：选前/选后消费者与 resolver 看到同一次观测发布的新阶段 p2 + 显式未知预报，
        // 绝不沿用 p1 的旧预报（剩余 250ms），也不把上一阶段的预测解释为当前立即停手。
        var transitionPre = Assert.Single(preObservations, o => o.SampledAtMs == 7_750L);
        var transitionPost = Assert.Single(postObservations, o => o.SampledAtMs == 7_750L);
        var transitionResolver = Assert.Single(resolverObservations, o => o.SampledAtMs == 7_750L);
        Assert.Equal("p2", transitionPre.PhaseId);
        Assert.Equal(1, transitionPre.TransitionCount);
        Assert.False(transitionPre.ForecastValid);
        Assert.Equal(0L, transitionPre.ForecastDowntimeAtMs);
        Assert.Null(transitionPre.NextDowntimeInMs);
        Assert.Equal(BossObjectId, transitionPre.TargetId);
        Assert.Equal("p2", transitionPost.PhaseId);
        Assert.Equal(1, transitionPost.TransitionCount);
        Assert.False(transitionPost.ForecastValid);
        Assert.Null(transitionPost.NextDowntimeInMs);
        Assert.Equal("p2", transitionResolver.PhaseId);
        Assert.Equal(1, transitionResolver.TransitionCount);
        Assert.False(transitionResolver.ForecastValid);
        Assert.Null(transitionResolver.NextDowntimeInMs);
        Assert.Equal(BossObjectId, transitionResolver.TargetId);

        // 同帧 ProcessFrame 结束后：快照仍是同一份 p2 + 未知预报（同一观测，无二次覆盖）。
        var endTransition = Assert.Single(endOfFrameObservations, o => o.SampledAtMs == 7_750L);
        Assert.Equal("p2", endTransition.PhaseId);
        Assert.False(endTransition.ForecastValid);

        // 下一帧消费者继续看到 p2 且预报保持未知。
        var nextPre = Assert.Single(preObservations, o => o.SampledAtMs == 8_000L);
        Assert.Equal("p2", nextPre.PhaseId);
        Assert.False(nextPre.ForecastValid);
        Assert.Null(nextPre.NextDowntimeInMs);
    }

    // ─────────────────────────── B08 起步锁存 / StopFlush ───────────────────────────

    [Fact]
    public void B08_MovementStartLatch_OneShotNotRefreshed_ArrivalReleasesEarlyWithoutCancellingCast()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 }, "clearRadiusYalms": 45 }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.EnableNonBossCombatMovement = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, JobId.Summoner, JobRole.MagicDps, inCombat: true, started: true, pos: new Vector3(0f, 1f, 0f));
        world.SetParty([MakePartyTank(NpcTankId, new Vector3(23f, 1f, 0f), inCombat: true)]);
        world.SetEntities([
            new SimEntity(MakeHostile(MobId, new Vector3(24f, 1f, 0f), inCombat: true, targetId: NpcTankId), "PulledMob")
        ]);
        world.SetCurrentTarget(MobId);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 5_000, rangeYalms: 25f));
        var spellKey = new ActionCatalogKey("b08.latch.hardcast");
        InstallHostileRotation(routine, spellKey, HardcastSpellId, ContractActionKind.Gcd, JobId.Summoner);
        duty.StartCycle();

        var sawArmed = false;
        var sawArmedWhileCasting = false;
        long armedAt = 0;
        long deadline = 0;
        var deadlineRefreshed = false;
        var sawExpired = false;
        var wasActive = false;
        var submittedWhileMoving = false;
        var lastSampledMs = 0L;

        for (var i = 0; i < 200; i++)
        {
            var movingBefore = world.Player.IsMoving;
            var attemptsBefore = routine.Snapshot.Attempts.Count;
            StepAll(provider, world, routine, duty, movement, advanceMs: 100);
            lastSampledMs = world.MonotonicTimeMs;
            if (routine.Snapshot.Attempts.Count > attemptsBefore && movingBefore)
                submittedWhileMoving = true;

            if (routine.IsMovementStartLatchActive)
            {
                if (world.CurrentCastingActionId() != 0)
                    sawArmedWhileCasting = true;
                if (!sawArmed)
                {
                    sawArmed = true;
                    armedAt = routine.MovementStartLatchArmedAtMs;
                    deadline = routine.MovementStartLatchDeadlineMs;
                    Assert.Equal(armedAt + MovementStartLatch.DefaultHoldMs, deadline);
                }
                else if (routine.MovementStartLatchDeadlineMs != deadline)
                {
                    deadlineRefreshed = true;
                }
            }
            else if (wasActive && lastSampledMs >= deadline)
            {
                // 到期即解除；同一持续饥饿信号不得把期限顺延到 1599ms。
                sawExpired = true;
                Assert.Equal(1, routine.MovementStartLatchArmCount);
            }

            wasActive = routine.IsMovementStartLatchActive;
            if ((sawExpired || world.CurrentCastingActionId() == 0) && world.Player.PositionYalms.X >= 3.0f)
                break;
        }

        // 4.2.5：读条期间不得提前武装并耗尽 800ms 锁存；若读条结束后触发锁存，仍须遵守一次性与不刷新契约。
        Assert.False(sawArmedWhileCasting, "The 800ms movement start latch must not arm/tick down while the player is actively casting.");
        Assert.False(deadlineRefreshed, "Repeated sampling of the same request must not refresh the 800ms deadline.");
        if (sawArmed)
            Assert.True(sawExpired || !routine.IsMovementStartLatchActive, "An armed latch must expire or release cleanly.");
        Assert.True(routine.MovementStartLatchArmCount <= 1, $"Same persistent request must not re-arm the latch (arms={routine.MovementStartLatchArmCount}).");
        Assert.False(submittedWhileMoving, "Latch expiry must not allow a hardcast while the player is actually moving.");
        Assert.True(world.Player.PositionYalms.X >= 3.0f, $"Caster stayed pinned at X={world.Player.PositionYalms.X:F2}");
        Assert.NotEqual(CastCancelReason.Movement, routine.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void B08_StopFlushTimeoutAndCooldown_StayIndependentFromMovementStartLatch800ms()
    {
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var nav = new MockMemApiNavigation(world) { IsAvailable = false };
        var arbiter = new MovementArbiter(movement, nav);
        var request = new CombatPositioningRequest(
            IsActive: true,
            Destination3D: new Vector3(5f, 0f, 0f),
            ArrivalToleranceYalms: 0.3f,
            PreferNavex: false,
            RequireCastProtection: true,
            Reason: "engage",
            SuppressMacroFallback: false);

        MovementArbiterDecision Step(float nowSec) => arbiter.Update(
            Vector3.Zero,
            MicroMovementRequest.None,
            request,
            MacroMovementRequest.None,
            nowSec,
            isCastingOutsideSlidecast: false,
            gcdRemainingMs: 0f,
            needStopBeforeNextCast: true,
            stopFlushMarginMs: 60,
            plannedNextCastMs: 2_000);

        // StopFlush 先按既有 150ms 超时破锁：0/149ms 仍刹停，150ms 起解除。
        Assert.True(Step(0f).StopFlushActive);
        Assert.True(Step(0.149f).StopFlushActive);
        Assert.False(Step(0.150f).StopFlushActive);
        Assert.False(arbiter.IsStopFlushActive);

        // 随后进入独立的 600ms 冷却：期间即使条件仍满足也不重新刹停。
        Assert.False(Step(0.300f).StopFlushActive);
        Assert.False(Step(0.749f).StopFlushActive);
        // 冷却结束（0.150+0.600=0.750s）后重新恢复刹停；全程与 800ms 起步锁存无关、不相加。
        Assert.True(Step(0.751f).StopFlushActive);
    }

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }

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
        config.DutyFlow.CustomFlowsDirectory = FlowsDir;
        config.Mechanics.CustomDutiesDirectory = _rootDir;
        services.AddSingleton(config);
        configureServices?.Invoke(services);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    private void WriteFlow(string nodesJson)
    {
        File.WriteAllText(Path.Combine(FlowsDir, $"{Territory}.flow.json"), $$"""
            {
              "schemaVersion": 1,
              "territoryId": {{Territory}},
              "contentFinderConditionId": 6,
              "dutyKey": "m1m10_flow",
              "minLevel": 28,
              "partySize": 4,
              "nodes": [
                {{nodesJson}}
              ]
            }
            """);
    }

    private void WriteDeclarativeGazeDuty(uint territoryId, uint gazeActionId, float durationSec)
    {
        var scriptDir = Path.Combine(_rootDir, "duties", "m3_gaze", "scripts");
        Directory.CreateDirectory(scriptDir);
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "m3_gaze",
                    TerritoryId = territoryId,
                    HasCustomScript = true
                }
            ]
        };
        var manifestDir = Path.Combine(_rootDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "M3GazeScript.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestGazeScripts;

            public sealed class M3GazeScript : EncounterModule, IEncounterScript
            {
                public string DutyKey => "m3_gaze";
                public uint TerritoryId => {{territoryId}}u;

                public M3GazeScript() : base(ArenaBoundsSpec.Circle(Vector2.Zero, 20f))
                {
                    RegisterComponents();
                }

                protected override void OnInitializeComponents() => RegisterComponents();

                private void RegisterComponents()
                {
                    ActivatePersistentComponent(new Gaze(this, {{gazeActionId}}u));
                }

                protected override EncounterStateMachine BuildStateMachine()
                {
                    var b = new EncounterStateMachineBuilder();
                    b.Phase("P1", p => p.Timeout(1u, 999f, "idle"));
                    return b.Build();
                }

                public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
            }
            """);
    }

    private void WritePyreticScriptDuty(uint territoryId)
    {
        var scriptDir = Path.Combine(_rootDir, "duties", "m10_pyretic", "scripts");
        Directory.CreateDirectory(scriptDir);
        var manifest = new DutyManifest
        {
            Entries =
            [
                new DutyManifestEntry
                {
                    DutyKey = "m10_pyretic",
                    TerritoryId = territoryId,
                    HasCustomScript = true
                }
            ]
        };
        var manifestDir = Path.Combine(_rootDir, "global", "duties");
        Directory.CreateDirectory(manifestDir);
        File.WriteAllText(Path.Combine(manifestDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(scriptDir, "m10_pyretic.cs"), $$"""
            using AEAssist4.Mechanics;

            namespace TestPyreticScripts;

            public sealed class M10PyreticScript : IEncounterScript
            {
                public string DutyKey => "m10_pyretic";
                public uint TerritoryId => {{territoryId}}u;
                public void ResetRun() { }
                public void ApplyStrategy(DutyStrategySelection? selection) { }
                public void Update(in EncounterWorldView world) { }

                public void Emit(in EncounterWorldView world, IMechanicSink sink)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Pyretic,
                        StartSec = world.NowSec,
                        EndSec = world.NowSec + 5.0f,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
            }
            """);
    }

    private static void SetupInDuty(
        SimulatedCombatWorld world,
        JobId job,
        JobRole role,
        bool inCombat,
        bool started,
        Vector3 pos)
    {
        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = job,
            Role = role,
            Level = 100,
            PositionYalms = pos,
            IsDead = false
        });
        world.SetEncounter(default(EncounterSnapshot) with
        {
            TerritoryId = Territory,
            InCombat = inCombat,
            IsPvp = false,
            DutyState = DutyState.InProgress,
            IsDutyStarted = started
        });
    }

    private static EntitySnapshot MakeHostile(
        ulong id,
        Vector3 pos,
        bool inCombat,
        uint dataId = 100u,
        bool isBoss = false,
        ulong? targetId = null) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f, null, false, null, null,
            true, true, false, inCombat, 100_000, 100_000, null, null, targetId)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = isBoss
        };

    private static EntitySnapshot MakeAoeCaster(ulong id, Vector3 pos, uint actionId, long remainingMs) =>
        new(id, 300u, CombatEntityCategory.Hostile, pos, 1f, 0f, null, true, actionId, remainingMs,
            true, true, false, true, 10_000, 10_000, null, null, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc
        };

    private static PartyMemberSnapshot MakePartyTank(ulong id, Vector3 pos, bool inCombat) =>
        new(Slot: 2, ObjectId: id, JobId: JobId.Paladin, Level: 100, CurrentHp: 100_000, MaxHp: 100_000,
            CurrentMp: 10_000, MaxMp: 10_000, IsDead: false)
        {
            PositionYalms = pos,
            Role = JobRole.Tank,
            IsNpcBuddy = true,
            HitboxRadiusYalms = 0.5f
        };

    private static SimEntity MakeInteractable(ulong id, uint dataId, Vector3 pos, float hitboxRadius, string name, SimObjectKind kind) =>
        new SimEntity(
            new EntitySnapshot(id, dataId, CombatEntityCategory.Friendly, pos, hitboxRadius, 0f,
                null, false, null, null, true, false, false, false, 1, 1, null, null, null),
            name)
        {
            ObjectKind = kind,
            IsInteractable = true
        };

    private static void StepAll(
        ServiceProvider provider,
        SimulatedCombatWorld world,
        CombatRoutineService routine,
        DutyFlowService duty,
        MovementService movement,
        long advanceMs = 50)
    {
        if (advanceMs > 0)
            world.Advance(advanceMs);
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        duty.OnFrameworkUpdate();
        movement.OnFrameworkUpdate();
    }

    private static void StepCombatFrame(
        ServiceProvider provider,
        SimulatedCombatWorld world,
        CombatRoutineService routine,
        long advanceMs = 50,
        TimelineInterpreter? timeline = null)
    {
        if (advanceMs > 0)
            world.Advance(advanceMs);
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            timeline ?? new TimelineInterpreter(),
            provider.GetRequiredService<IBindingDispatcher>());
    }

    private static void InstallHostileRotation(
        CombatRoutineService service,
        ActionCatalogKey key,
        uint actionId,
        ContractActionKind kind,
        JobId job)
        => InstallHostileRotation(service, key, actionId, kind, job, onResolve: null, returnNoDecision: false);

    private static void InstallHostileRotation(
        CombatRoutineService service,
        ActionCatalogKey key,
        uint actionId,
        ContractActionKind kind,
        JobId job,
        Action<ICombatFrame>? onResolve,
        bool returnNoDecision)
    {
        var sessionKey = PackageSessionKey.Create($"m1m10-{key.Value}");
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
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("m1m10.pkg"), new RotationId("m1m10.rot")),
            "m1m10-rot",
            "test",
            [job],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                [$"{lane}:primary"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("m1m10", "m1m10.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private readonly record struct B03ForecastObservation(
        long SampledAtMs,
        string PhaseId,
        int TransitionCount,
        bool ForecastValid,
        long ForecastDowntimeAtMs,
        long? NextDowntimeInMs,
        ulong TargetId);

    private sealed class B03RecordingFrameConsumer(Action<CombatFrame> onFrame) : IPreTargetFrameConsumer, ICombatFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public void OnPreTargetFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);
        public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) => onFrame(frame);
        public void OnFrameUnavailable() { }
    }

    private sealed class MutableConditionStub : ICondition
    {
        private readonly HashSet<ConditionFlag> _flags = [];

        public void Set(ConditionFlag flag, bool value)
        {
            if (value) _flags.Add(flag);
            else _flags.Remove(flag);
        }

        public int MaxEntries => 0;
        public nint Address => nint.Zero;
        public bool this[ConditionFlag flag] => _flags.Contains(flag);
        public bool this[int flag] => _flags.Contains((ConditionFlag)flag);
        public IReadOnlySet<ConditionFlag> AsReadOnlySet() => _flags;
        public bool Any() => _flags.Count > 0;
        public bool Any(params ConditionFlag[] flags) => flags.Any(_flags.Contains);
        public bool AnyExcept(params ConditionFlag[] except) => _flags.Any(f => !except.Contains(f));
        public bool OnlyAny(params ConditionFlag[] other) => _flags.All(other.Contains);
        public bool EqualTo(params ConditionFlag[] other) => _flags.SetEquals(other);
        public event ICondition.ConditionChangeDelegate? ConditionChange { add { } remove { } }
    }

    private sealed class StubCombatEventCapture : IMemApiCombatEventCapture
    {
        public CombatEvent[] Pending { get; set; } = [];
        public void Start() { }
        public void Stop() { }
        public void AdvancePublished(int count) { }

        public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
        {
            overflowed = false;
            var n = Math.Min(Pending.Length, destination.Length);
            Pending.AsSpan(0, n).CopyTo(destination);
            return n;
        }
    }
}
