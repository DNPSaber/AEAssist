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
        var scriptDir = Path.Combine(_rootDir, "scripts", "m3_gaze");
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
        File.WriteAllText(Path.Combine(_rootDir, "manifest.json"), JsonSerializer.Serialize(manifest));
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
        Directory.CreateDirectory(Path.Combine(_rootDir, "scripts"));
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
        File.WriteAllText(Path.Combine(_rootDir, "manifest.json"), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(_rootDir, "scripts", "m10_pyretic.cs"), $$"""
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
        long advanceMs = 50)
    {
        if (advanceMs > 0)
            world.Advance(advanceMs);
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            new TimelineInterpreter(),
            provider.GetRequiredService<IBindingDispatcher>());
    }

    private static void InstallHostileRotation(
        CombatRoutineService service,
        ActionCatalogKey key,
        uint actionId,
        ContractActionKind kind,
        JobId job)
    {
        var sessionKey = PackageSessionKey.Create($"m1m10-{key.Value}");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var catalog = new ActionCatalog([
            new(key, kind, actionId, ActionTargetCompatibility.Hostile, false)
        ]);
        ResolverCallback resolve = (frame, _) =>
            frame.CurrentTarget.ObjectId is > 0
                ? (kind == ContractActionKind.Gcd ? IntentBuild.Gcd(key) : IntentBuild.Ogcd(key))
                : ResolverResult.NoDecision;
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
