using System.Numerics;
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
using AEAssist4.TargetSelector;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// Wave 2B-1 宿主跨模块接线回归测试：覆盖 DutyFlow 宿主反馈与生命周期、CombatRoutine 停手预测/异常隔离/外部抑制、
/// TimelineFaceAway 经统一运动仲裁收口、StopFlush 临界帧防断条、CastHold 饥饿破锁及 MockMemApiMovement 停步惯性。
/// </summary>
public sealed class Wave2BHostIntegrationFixesTests : IDisposable
{
    private const uint Territory = 1040u;
    private const uint OutsideTerritory = 132u;
    private const uint BossDataId = 272u;
    private const ulong BossObjectId = 900UL;
    private const uint HardcastSpellId = 163u;
    private const uint InstantGcdId = 2240u;

    private readonly string _flowsDir = Directory.CreateTempSubdirectory("ae4-wave2b1-").FullName;
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

    [Fact]
    public void DutyFlowMacroFeedbackMapsNavexPlanningAndDoesNotResetWatchdog()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out _);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());

        // 模拟 Navex 持续处于异步 Planning（永不完成单次规划），验证看门狗不会因 NavexPlanning 被误冻结或清空。
        mockNav.IsAvailable = true;
        mockNav.IsGroundReady = true;
        mockNav.DeferPlanCompletion = true;

        SetupInDuty(world, inCombat: false, started: true, pos: new Vector3(0f, 1f, 0f));
        duty.StartCycle();

        for (var i = 0; i < 60; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 100);

        Assert.Equal(MovementMacroBlockKind.NavexPlanning, arbiter.MacroBlockKind);
        Assert.False(MovementService.IsMacroMovementBlockedBy(arbiter, arbiter.MacroNavexController));
        var snap = duty.GetDebugSnapshot();
        Assert.True(
            snap.FlowSnapshot.StuckSnapshot.StuckDurationSec > 2.0f,
            $"Expected watchdog stuck duration > 2.0s during NavexPlanning, got {snap.FlowSnapshot.StuckSnapshot.StuckDurationSec:F2}s");
    }

    [Fact]
    public void HostDutyFlowPortResetsDialogAnsweredOnSameObjectReentry()
    {
        var world = new SimulatedCombatWorld();
        var dialog = new StickyEventDialogStub();
        var interaction = new MockMemApiWorldInteraction(world);
        var doorId = 5001UL;
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero });
        world.SetEntities([
            MakeInteractable(doorId, 2001234u, new Vector3(1f, 0f, 0f), 0.5f, "Door", SimObjectKind.EventObj)
        ]);

        var port = new HostDutyFlowPort(
            interaction,
            new MockMemApiDutyControl(world),
            dialog,
            new MockMemApiReturn());

        // 第一次交互弹出确认框并点击确认，但确认框在关闭前被外部打断。
        Assert.True(port.TryInteract(doorId, 2001234u, DutyInteractableKind.Door).IsSucceeded);
        dialog.Open = true;
        var closing = port.TryConfirmSelectYesNo(true);
        Assert.True(closing.IsWaiting);
        Assert.Equal(1, dialog.AnswerCalls);

        // 确认框被外部关闭后，同节点同物件重新发起交互且此时新确认框尚未弹出。
        dialog.Open = false;
        Assert.True(port.TryInteract(doorId, 2001234u, DutyInteractableKind.Door).IsSucceeded);

        // 绝不可沿用旧 _dialogAnswered=true 假报成功跳过新确认框。
        var confirmResult = port.TryConfirmSelectYesNo(true);
        Assert.True(confirmResult.IsWaiting);
        Assert.Equal("DialogNotOpen", confirmResult.Reason);
    }

    [Fact]
    public void HostDutyFlowPortCombatSuppressionBlocksActionsAndCleansUpOnStopAndCombatEnd()
    {
        WriteFlow("""
            { "id": "door_1", "kind": "Interactable", "position": { "x": 10, "y": 1, "z": 0 }, "targetDataId": 2001234, "interactableKind": "Door" }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.TargetSelector.Enabled = true;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var port = provider.GetRequiredService<IDutyFlowPort>();
        var targetSelector = provider.GetRequiredService<ICombatFrameTargetSelector>();

        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(201UL, new Vector3(2f, 0f, 0f), inCombat: true), "Mob")
        ]);
        world.SetEnemyList([201UL]);
        world.SetCurrentTarget(201UL);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 5f));

        var key = new ActionCatalogKey("test.instant");
        InstallHostileRotation(routine, key, InstantGcdId, ContractActionKind.Gcd);

        // 1. SetCombatActive(false, true) 同时挂起自动选敌与战斗输出。
        port.SetCombatActive(active: false, suspendAutoTarget: true);
        Assert.True(routine.IsExternalCombatSuppressed);
        Assert.True(targetSelector.IsExternalAutoTargetSuspended);

        StepCombatFrame(provider, world, routine);
        Assert.Empty(routine.Snapshot.Attempts);

        // 2. 非终态下 SetCombatActive(false, false)（如 Wait 节点或 AdvanceToNextNode）必须立即解除外部抑制，允许受击还手。
        port.OnNodeChanged(0, "wait_1", DutyFlowNodeKind.Wait, DutyFlowState.RunningNode);
        port.SetCombatActive(active: false, suspendAutoTarget: false);
        Assert.False(routine.IsExternalCombatSuppressed);
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);

        StepCombatFrame(provider, world, routine);
        Assert.NotEmpty(routine.Snapshot.Attempts);

        // 2b. SetCombatActive(true, false) 同样保持恢复输出。
        port.SetCombatActive(active: false, suspendAutoTarget: true);
        Assert.True(routine.IsExternalCombatSuppressed);
        port.SetCombatActive(active: true, suspendAutoTarget: false);
        Assert.False(routine.IsExternalCombatSuppressed);
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);

        var attemptsBeforeResume = routine.Snapshot.Attempts.Count;
        world.Advance(3_000);
        StepCombatFrame(provider, world, routine);
        Assert.True(routine.Snapshot.Attempts.Count > attemptsBeforeResume);

        // 3. 离开战斗边沿自动清理外部抑制，防止异常残留锁死。
        port.SetCombatActive(active: false, suspendAutoTarget: true);
        Assert.True(routine.IsExternalCombatSuppressed);
        world.SetEncounter(world.Encounter with { InCombat = false });
        StepCombatFrame(provider, world, routine);
        Assert.False(routine.IsExternalCombatSuppressed);

        // 4. PauseCycle / AbortCycle 干净释放抑制与选敌挂起。
        duty.StartCycle();
        port.SetCombatActive(active: false, suspendAutoTarget: true);
        Assert.True(routine.IsExternalCombatSuppressed);
        duty.PauseCycle();
        Assert.False(routine.IsExternalCombatSuppressed);
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);

        port.SetCombatActive(active: false, suspendAutoTarget: true);
        duty.AbortCycle();
        Assert.False(routine.IsExternalCombatSuppressed);
        Assert.False(targetSelector.IsExternalAutoTargetSuspended);
    }

    [Fact]
    public void DutyFlowServiceForwardsInteractableHitboxRadiusYalms()
    {
        WriteFlow("""
            { "id": "gate_1", "kind": "Interactable", "position": { "x": 10, "y": 0, "z": 0 }, "targetDataId": 2001234, "interactableKind": "Door" }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out _);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var interaction = Assert.IsType<MockMemApiWorldInteraction>(provider.GetRequiredService<IMemApiWorldInteraction>());
        interaction.MaxInteractDistanceYalms = 3.2f;

        // 玩家距大门中心 4.5y（> 基础 3.2y），但大门碰撞箱半径 2.5y（3.2 + 2.5 = 5.7y）：
        // 若 HitboxRadiusYalms 正确透传，流程应直接原地停稳并交互，无需硬挤向中心。
        var doorId = 7001UL;
        SetupInDuty(world, inCombat: false, started: true, pos: new Vector3(5.5f, 0f, 0f));
        world.SetEntities([
            MakeInteractable(doorId, 2001234u, new Vector3(10f, 0f, 0f), 2.5f, "LargeGate", SimObjectKind.EventObj)
        ]);

        duty.StartCycle();
        for (var i = 0; i < 12; i++)
        {
            world.Advance(100);
            StepCombatFrame(provider, world, routine, advanceMs: 0);
            duty.OnFrameworkUpdate();
        }

        Assert.Contains(doorId, interaction.InteractedEntityIds);
        Assert.False(duty.LatestMacroRequest.IsActive);
    }

    [Fact]
    public void DutyFlowWorldSensorRetainsUntargetableTrackedBossWithoutFalseKill()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config) { TrackedPrimaryBossDataId = BossDataId };

        // 首领转阶段：被客户端归为 Friendly、不可选中、IsBoss=false、InCombat=false，但仍存活。
        var untargetableBoss = new EntitySnapshot(
            BossObjectId,
            BossDataId,
            CombatEntityCategory.Friendly,
            new Vector3(10f, 0f, 0f),
            3f,
            0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: false,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 5000,
            MaxHp: 10000,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = false
        };

        var frame = BuildFrame(1000L, Territory, inDuty: true, entities: [untargetableBoss]);
        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(1, sensor.Enemies.Length);
        Assert.Equal(BossDataId, sensor.Enemies[0].DataId);
        Assert.True(sensor.Enemies[0].IsBoss);
        Assert.True(sensor.Enemies[0].IsHostile);
        Assert.False(sensor.Enemies[0].IsDead);

        // 即使清除 TrackedPrimaryBossDataId，同地图内曾被识别为 Boss 的 ObjectId 仍继续保留。
        sensor.TrackedPrimaryBossDataId = 0u;
        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(1, sensor.Enemies.Length);

        // 切图离开后清空历史首领追踪，不再误保留无标志友方单位。
        var outsideFrame = BuildFrame(2000L, OutsideTerritory, inDuty: false, entities: [untargetableBoss]);
        sensor.OnCombatFrame(in outsideFrame, isCombatPaused: false, isCombatStopped: false);
        Assert.Equal(0, sensor.Enemies.Length);
    }

    [Fact]
    public void DutyFlowWorldSensorIgnoresNonHostileStoryNpcMarkedAsBoss()
    {
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var sensor = new DutyFlowWorldSensor(config) { TrackedPrimaryBossDataId = 13417u };

        // 星海深幽 pull_4 旁的友方剧情 NPC（dataId 13749）：高血量导致 IsBoss=true，但 Category=Friendly、IsHostile=false、InCombat=false。
        var storyNpc = new EntitySnapshot(
            1073761132UL,
            13749u,
            CombatEntityCategory.Friendly,
            new Vector3(47.159f, 176.107f, 463.576f),
            0.5f,
            0f,
            IsMoving: null,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: false,
            CurrentHp: 3_913_450u,
            MaxHp: 3_913_450u,
            CurrentMp: null,
            MaxMp: null,
            CurrentTargetObjectId: null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = true
        };

        var frame = BuildFrame(1000L, 978u, inDuty: true, entities: [storyNpc]);
        sensor.OnCombatFrame(in frame, isCombatPaused: false, isCombatStopped: false);

        Assert.Equal(0, sensor.Enemies.Length);
    }

    [Fact]
    public void DutyFlowFinishCycleOnErrorSchedulesNpcRepairWindowClose()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 12, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        var plan = config.DutyFlow.GetActiveRunPlan();
        // 满级角色指定副本，确保进入战备修理流程。
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = Territory;
        plan.RepairMode = DutyRepairMode.NpcRepair;
        plan.RepairThresholdPercent = 50;
        plan.NpcRepairSearchRangeYalms = 30f;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var control = Assert.IsType<MockMemApiDutyControl>(provider.GetRequiredService<IMemApiDutyControl>());
        var repair = Assert.IsType<MockMemApiNpcRepair>(provider.GetRequiredService<IMemApiNpcRepair>());
        var nav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        nav.IsAvailable = false;

        // 装备损坏且 OnPaid 不修复（模拟金币不足）→ NPC 修理打开窗口并确认后耐久仍未改善 → DutyCycleOrchestrator 转入 Error。
        control.Durability = new EquipmentDurabilitySummary(10, 10, 1, HasBrokenItem: true);
        repair.RepairNpcDataIds.Add(1001234u);
        var costConfirmed = false;
        repair.OnPaid = () => costConfirmed = true;

        world.SetHeader(OutsideTerritory, 1);
        world.SetPlayer(world.Player with { PositionYalms = Vector3.Zero, Level = 100 });
        world.SetEntities([
            MakeInteractable(8001UL, 1001234u, new Vector3(1f, 0f, 0f), 0.5f, "Mender", SimObjectKind.EventNpc)
        ]);
        world.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.None });

        duty.StartCycle();
        for (var i = 0; i < 60 && duty.CycleState != DutyCycleState.Error; i++)
            StepAll(provider, world, routine, duty, movement, advanceMs: 500);

        Assert.Equal(DutyCycleState.Error, duty.CycleState);
        Assert.True(costConfirmed);
        Assert.False(config.DutyFlow.Enabled);

        if (repair.IsWindowOpen)
        {
            for (var i = 0; i < 10 && repair.IsWindowOpen; i++)
            {
                world.Advance(600);
                duty.OnFrameworkUpdate();
            }
        }

        Assert.False(repair.IsWindowOpen);
        Assert.False(repair.IsCostDialogOpen);
    }

    [Fact]
    public void ReloadAndResumeRollsBackOnFailureDetectsColdStartBossAndClearsStaleMacroState()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 12, "y": 1, "z": 0 } },
            { "id": "boss_1", "kind": "BossArena", "position": { "x": 24, "y": 1, "z": 0 }, "primaryBossDataId": 272, "waitForParty": false }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, inCombat: false, started: true, pos: new Vector3(24f, 1f, 0f));
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(25f, 1f, 0f), inCombat: false, dataId: BossDataId, isBoss: true), "Boss")
        ]);

        // 1. 冷启失败（非法节点下标）必须完整回滚：Enabled 保持 false。
        Assert.False(config.DutyFlow.Enabled);
        Assert.False(duty.ReloadAndResume(DutyFlowResumeMode.ManualNodeIndex, 99, out _));
        Assert.False(config.DutyFlow.Enabled);

        // 2. 冷启（尚未发布任何 CombatFrame 给 DutyFlowWorldSensor）恢复到 BossArena：
        // 从 IObjectTable 补充在场存活 Boss，绝不误判 Boss 已击杀而直接跳过。
        Assert.True(duty.ReloadAndResume(DutyFlowResumeMode.ManualNodeIndex, 1, out _));
        Assert.True(config.DutyFlow.Enabled);
        Assert.Equal(1, duty.CurrentNodeIndex);
        Assert.False(duty.LatestMacroRequest.IsActive);

        // 3. 推进后验证 JumpToNode / PauseCycle 立即释放宏观移动且不干扰活跃 MicroSolver。
        world.SetPlayer(world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.True(duty.JumpToNode(0, out _));
        Assert.False(duty.LatestMacroRequest.IsActive);
        Assert.False(duty.LatestCombatAnchor.IsActive);

        // 启动宏观移动并由 MovementArbiter 持有 MacroNavex。
        StepAll(provider, world, routine, duty, movement, advanceMs: 50);
        Assert.Equal(MovementOwner.MacroNavex, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);

        // PauseCycle 立刻停步并释放 MacroNavex。
        duty.PauseCycle();
        Assert.Equal(MovementOwner.None, arbiter.Owner);
        Assert.False(mockMovement.IsOverrideActive);
        duty.ResumeCycle();

        // 若 MicroSolver 正在持锁，StopCycle 不得打断 MicroSolver 避险。
        arbiter.Update(
            world.Player.PositionYalms,
            new MicroMovementRequest(IsActive: true, HasActiveHazard: true, TargetPoint3D: new Vector3(5f, 1f, 5f)),
            MacroMovementRequest.None,
            nowSec: 10f);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        duty.StopCycle();
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.True(mockMovement.IsOverrideActive);
    }

    [Fact]
    public void MissedFrameGraceStripsEdgeFlagsOutOfCombatAndClearsImmediatelyInCombat()
    {
        WriteFlow("""
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } }
            """);

        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out _);
        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();

        SetupInDuty(world, inCombat: false, started: true, pos: new Vector3(0f, 1f, 0f));
        duty.StartCycle();

        for (var i = 0; i < 3; i++)
        {
            world.Advance(50);
            StepCombatFrame(provider, world, routine, advanceMs: 0);
            duty.OnFrameworkUpdate();
        }
        Assert.True(duty.LatestMacroRequest.IsActive);

        // 脱战单帧跳帧：保留 LatestMacroRequest.IsActive，同时剥离 ForceReplan / ShouldJump。
        world.Advance(50);
        duty.OnFrameworkUpdate();
        Assert.True(duty.LatestMacroRequest.IsActive);
        Assert.False(duty.LatestMacroRequest.ForceReplan);
        Assert.False(duty.LatestMacroRequest.ShouldJump);

        // 战斗中一旦跳帧，立即清空陈旧 LatestMacroRequest，防止与已进入 OnFrameUnavailable 的避险/战斗走位抢权。
        world.SetEncounter(world.Encounter with { InCombat = true });
        world.Advance(50);
        duty.OnFrameworkUpdate();
        Assert.False(duty.LatestMacroRequest.IsActive);
    }

    [Fact]
    public void TimelineFaceAwayRoutesThroughMovementArbiterSuppressesFacingAndRespectsPriorities()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.DutyFlow.Enabled = false;
        config.Mechanics.Enabled = false;
        config.Mechanics.ControlMovement = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var movement = provider.GetRequiredService<MovementService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var externalFacingSource = provider.GetRequiredService<IExternalFacingSource>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());

        Assert.Same(routine, externalFacingSource);

        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetPlayer(world.Player with { FacingRadians = 0f });
        var bossEntity = new SimEntity(MakeHostile(BossObjectId, new Vector3(0f, 0f, 3f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss");
        world.SetEntities([bossEntity]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 5f));

        var attackKey = new ActionCatalogKey("test.gaze_blocked_attack");
        InstallHostileRotation(routine, attackKey, InstantGcdId, ContractActionKind.Gcd);

        var faceAway = Assert.IsAssignableFrom<IFaceAwayControl>(routine);
        Assert.True(faceAway.FaceAway(1500));

        // 1. P5 执行后：FaceAway 不绕过仲裁器直写朝向；面向目标技能仍被 SuppressTargetFacingActions 拦截。
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Equal(0f, world.Player.FacingRadians, 3);
        Assert.Empty(routine.Snapshot.Attempts);
        Assert.True(externalFacingSource.LatestExternalFacingRequest.IsActive);
        Assert.Equal(MathF.PI, externalFacingSource.LatestExternalFacingRequest.FacingRadians, 3);

        // 2. P11 MovementService 激活仲裁器并写入背对朝向。
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementLockReason.ExternalFacing, arbiter.LastLockReason);
        Assert.Equal(MathF.PI, world.Player.FacingRadians, 3);

        // 3. 手动按键优先级严格高于外部背对锁向：玩家手动移动时不得覆写朝向。
        world.SetPlayer(world.Player with { FacingRadians = 0.5f });
        mockMovement.SimulatedUserManualOverride = true;
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        movement.OnFrameworkUpdate();
        Assert.Equal(MovementOwner.UserManualOverride, arbiter.Owner);
        Assert.Equal(0.5f, world.Player.FacingRadians, 3);
        mockMovement.SimulatedUserManualOverride = false;

        // 3.5. 待手动释放滞回（0.4s）结束后，MicroSolver 锁向优先级严格高于外部背对锁向。
        world.Advance(500);
        var microAngle = 1.25f;
        arbiter.Update(
            world.Player.PositionYalms,
            new MicroMovementRequest(IsActive: false, HasActiveHazard: true, TargetPoint3D: Vector3.Zero, LockedFacingRad: microAngle),
            CombatPositioningRequest.None,
            MacroMovementRequest.None,
            nowSec: world.MonotonicTimeMs / 1000f,
            externalFacing: externalFacingSource.LatestExternalFacingRequest);
        Assert.Equal(MovementOwner.MicroSolver, arbiter.Owner);
        Assert.Equal(microAngle, world.Player.FacingRadians, 3);

        // 4. 玩家自身不可选中时，FaceAwayController.Tick 立即中止租约并清空外部锁向请求。
        var untargetableSelf = new SimEntity(
            new EntitySnapshot(world.Player.ObjectId, 0u, CombatEntityCategory.PartyMember, Vector3.Zero, 0.5f, 0.5f,
                null, false, null, null, IsTargetable: false, IsHostile: false, IsDead: false, InCombat: true,
                100_000, 100_000, 10_000, 10_000, null),
            "Player");
        world.SetEntities([untargetableSelf, bossEntity]);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.False(faceAway.IsFaceAwayActive);
        Assert.False(externalFacingSource.LatestExternalFacingRequest.IsActive);
    }

    [Fact]
    public void MockMemApiMovementStopLagFramesAndStopFlushCriticalFrameDeferHardcastUntilSettled()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = true;
        config.Mechanics.ControlMovement = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var commitment = provider.GetRequiredService<ICasterMoveCommitmentChannel>();
        var mockMovement = Assert.IsType<MockMemApiMovement>(provider.GetRequiredService<IMemApiMovement>());

        // 1. 验证 MockMemApiMovement.StopLagFrames 精确模拟停步惯性帧数。
        mockMovement.StopLagFrames = 2;
        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(10f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2000, rangeYalms: 25f));

        mockMovement.MoveTowards(new Vector3(10f, 0f, 0f));
        world.Advance(50);
        Assert.True(world.Player.IsMoving);

        mockMovement.Stop();
        Assert.True(world.Player.IsMoving);
        world.Advance(50);
        Assert.True(world.Player.IsMoving);
        world.Advance(50);
        Assert.False(world.Player.IsMoving);

        // 2. 闭环验证 P5/P11 StopFlush 临界帧：GCD 已落入 StopFlushMargin(60ms) 但玩家仍在移动/停步惯性中，
        // P5 保持推迟硬读条，待停稳后再安全起读，避免 CastCancelReason.Movement。
        var spellKey = new ActionCatalogKey("test.hardcast");
        InstallHostileRotation(routine, spellKey, HardcastSpellId, ContractActionKind.Gcd);

        mockMovement.MoveTowards(new Vector3(10f, 0f, 0f));
        world.Advance(50);
        Assert.True(world.Player.IsMoving);

        var moveCommitment = new CasterMoveCommitment
        {
            PlannedNextCastMs = 2000,
            StopFlushMarginMs = 60,
            Flags = CasterMoveCommitmentFlags.IsValid | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        };
        commitment.Publish(in moveCommitment, world.MonotonicTimeMs);

        // 临界帧 1：玩家仍在移动，GCD=0（<= 60ms）→ P5 推迟硬读条！
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        Assert.Empty(routine.Snapshot.Attempts);

        // P11 触发 StopFlush 停步（进入 2 帧惯性）。
        arbiter.Update(
            world.Player.PositionYalms,
            new MicroMovementRequest(
                IsActive: true,
                HasActiveHazard: true,
                TargetPoint3D: new Vector3(10f, 0f, 0f),
                IsTurretMode: true,
                NeedStopBeforeNextCast: true,
                StopFlushMarginMs: 60,
                PlannedNextCastMs: 2000),
            MacroMovementRequest.None,
            nowSec: world.MonotonicTimeMs / 1000f,
            isCastingOutsideSlidecast: false,
            gcdRemainingMs: 0f);
        Assert.True(arbiter.IsStopFlushActive);
        Assert.True(world.Player.IsMoving);

        // 惯性帧 1：IsMoving 仍为 true → P5 继续推迟。
        world.Advance(50);
        Assert.True(world.Player.IsMoving);
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        Assert.Empty(routine.Snapshot.Attempts);

        // 惯性帧 2：IsMoving 归零 → P5 安全起读，零移动断条！
        world.Advance(50);
        Assert.False(world.Player.IsMoving);
        StepCombatFrame(provider, world, routine, advanceMs: 0);
        Assert.Single(routine.Snapshot.Attempts);
        Assert.Equal(HardcastSpellId, routine.Snapshot.Attempts[0].ActualId);
    }

    [Fact]
    public void MovementCastHoldStarvationHoldsNewHardcastsWithoutCancellingActiveCast()
    {
        var world = new SimulatedCombatWorld();
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var arbiter = provider.GetRequiredService<MovementArbiter>();
        var mockNav = Assert.IsType<MockMemApiNavigation>(provider.GetRequiredService<IMemApiNavigation>());
        mockNav.IsAvailable = false;

        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(15f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(HardcastSpellId, castMs: 2000, rangeYalms: 25f));

        var spellKey = new ActionCatalogKey("test.cast_starvation");
        InstallHostileRotation(routine, spellKey, HardcastSpellId, ContractActionKind.Gcd);

        // 模拟 CombatPositioning 累计被 CastHold 阻塞超过 3.5s，触发 ShouldHoldCastsForMovement = true。
        var cpReq = new CombatPositioningRequest(
            IsActive: true,
            Destination3D: new Vector3(8f, 0f, 0f),
            ArrivalToleranceYalms: 0.5f,
            PreferNavex: false,
            RequireCastProtection: true,
            Reason: "reposition");

        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 1.0f, isCastingOutsideSlidecast: true);
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 2.0f, isCastingOutsideSlidecast: true);
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 3.0f, isCastingOutsideSlidecast: true);
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 4.0f, isCastingOutsideSlidecast: true);
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 4.8f, isCastingOutsideSlidecast: true);
        Assert.True(arbiter.ShouldHoldCastsForMovement);

        // 1. 当前已在读条时：绝不强行打断正在进行的读条（ForceCancelCast == false）。
        var castRes = world.TryUseAction(HardcastSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(BossObjectId));
        Assert.True(castRes.Succeeded);
        // 先让读条接近完成，再从本次起步观察开始计 800ms 上限：同一次起步只建立一次，不得刷新。
        world.Advance(1_500);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Equal(HardcastSpellId, world.CastingActionId);

        // 2. 当前读条完成后（仍在同一次 800ms 起步机会内）：P5 暂缓新硬读条，留出起跑窗打破活锁。
        world.Advance(600);
        Assert.Equal(0u, world.CastingActionId);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Empty(routine.Snapshot.Attempts);
        Assert.True(routine.Snapshot.HostState.HoldCasts);

        // 3. P11 顺利起跑并到达后，立即恢复硬读条。
        arbiter.Update(world.Player.PositionYalms, MicroMovementRequest.None, in cpReq, MacroMovementRequest.None, nowSec: 8.5f, isCastingOutsideSlidecast: false);
        Assert.Equal(MovementOwner.CombatPositioning, arbiter.Owner);
        Assert.False(arbiter.ShouldHoldCastsForMovement);
        arbiter.Update(new Vector3(8f, 0f, 0f), MicroMovementRequest.None, CombatPositioningRequest.None, MacroMovementRequest.None, nowSec: 9.0f, isCastingOutsideSlidecast: false);
        StepCombatFrame(provider, world, routine, advanceMs: 50);
        Assert.Single(routine.Snapshot.Attempts);
    }

    [Theory]
    [InlineData(1_257f, 2_430f, 1_257L, 2_430L)]
    [InlineData(0f, 2_500f, 0L, 2_500L)]
    [InlineData(float.NaN, float.PositiveInfinity, null, null)]
    [InlineData(-1f, 0f, null, null)]
    public void FrameConsumersReceiveCurrentGcdTimingWithoutTargetSelector(
        float remaining, float duration, long? expectedRemaining, long? expectedDuration)
    {
        var world = new SimulatedCombatWorld();
        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.GetRemainingGCDMs) => remaining,
            nameof(IMemApiAction.GetGCDDurationMs) => duration,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var (consumer, _) = PublishFrame(world, actions);

        Assert.Equal(1, consumer.FrameCalls);
        Assert.Equal(expectedRemaining, consumer.Remaining);
        Assert.Equal(expectedDuration, consumer.Duration);
    }

    [Fact]
    public void TimelineDowntimeForecastMergesBeforeFrameConsumersAndWorldHintsEvaluate()
    {
        var world = new SimulatedCombatWorld();
        SetupInDuty(world, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEncounter(world.Encounter with { CombatElapsedMs = 10_000 });

        var timelineSnapshot = new CombatTimelineService();
        timelineSnapshot.SetDowntimeForecast(new TimelineDowntimeForecast
        {
            IsValid = true,
            DowntimeAtMs = 15_000,
            TargetPhaseId = "p2",
            Source = TimelineDowntimeForecastSource.HpThreshold
        });

        var (consumer, hintsProvider) = PublishFrame(world, CombatRoutineServiceStubs.Action(), timelineSnapshot);

        Assert.Equal(5_000L, consumer.ObservedNextDowntimeInMs);
        Assert.Equal(5_000L, hintsProvider.ObservedNextDowntimeInMs);
    }

    private static (CapturingFrameConsumer Consumer, CapturingWorldHintsProvider Hints) PublishFrame(
        SimulatedCombatWorld world, IMemApiAction actions, CombatTimelineService? timelineSnapshot = null)
    {
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();

        var consumer = new CapturingFrameConsumer();
        var hintsProvider = new CapturingWorldHintsProvider();
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            timelineSnapshot,
            new WorldProbe(config, actions, auras),
            worldHintsProvider: hintsProvider,
            frameConsumers: [consumer]);

        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            new BindingDispatcher(service, new RotationUiService()),
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        service.ProcessFrame(hotkeys, new TimelineInterpreter(), new BindingDispatcher(service, new RotationUiService()));
        return (consumer, hintsProvider);
    }

    [Fact]
    public void NotifyFrameUnavailableIsolatesConsumerExceptions()
    {
        var world = new SimulatedCombatWorld();
        world.SetSourceLoss(true);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();

        var throwingConsumer = new ThrowingUnavailableConsumer();
        var healthyConsumer = new CapturingFrameConsumer();
        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(),
            new CombatTimelineService(),
            new WorldProbe(config, actions, auras),
            frameConsumers: [throwingConsumer, healthyConsumer]);

        var hotkeys = new CombatRoutineHotkeys(
            new RotationUiService(),
            new BindingDispatcher(service, new RotationUiService()),
            DispatchProxyStub.Create<ICombatHotkeyInput>((method, _) => DispatchProxyStub.Default(method.ReturnType)),
            new HotkeyCapture());

        service.ProcessFrame(hotkeys, new TimelineInterpreter(), new BindingDispatcher(service, new RotationUiService()));

        Assert.Equal(1, throwingConsumer.UnavailableCalls);
        Assert.Equal(1, healthyConsumer.UnavailableCalls);
    }

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        if (Directory.Exists(_flowsDir))
            Directory.Delete(_flowsDir, recursive: true);
    }

    private ServiceProvider BuildProvider(SimulatedCombatWorld world, out Configuration config)
    {
        var host = new MockDalamudHost(world);
        _hosts.Add(host);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        config.DutyFlow.CustomFlowsDirectory = _flowsDir;
        services.AddSingleton(config);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
    }

    private void WriteFlow(string nodesJson)
    {
        File.WriteAllText(Path.Combine(_flowsDir, $"{Territory}.flow.json"), $$"""
            {
              "schemaVersion": 1,
              "territoryId": {{Territory}},
              "contentFinderConditionId": 6,
              "dutyKey": "wave2b1_test",
              "minLevel": 28,
              "partySize": 4,
              "nodes": [
                {{nodesJson}}
              ]
            }
            """);
    }

    private static void SetupInDuty(SimulatedCombatWorld world, bool inCombat, bool started, Vector3 pos)
    {
        world.SetHeader(Territory, 1);
        world.SetPlayer(world.Player with
        {
            Job = JobId.Summoner,
            Role = JobRole.MagicDps,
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

    private static EntitySnapshot MakeHostile(ulong id, Vector3 pos, bool inCombat, uint dataId = 100u, bool isBoss = false) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f, null, false, null, null,
            true, true, false, inCombat, 10000, 10000, null, null, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = isBoss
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

    private static CombatFrame BuildFrame(long atMs, uint territoryId, bool inDuty, EntitySnapshot[] entities) =>
        new(
            new CombatFrameHeader(atMs, territoryId, 1),
            new PlayerSnapshot(1UL, JobId.Summoner, 100, Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000, IsDead: false, InCombat: inDuty),
            new CurrentTargetSnapshot(null),
            ReadOnlyMemory<PartyMemberSnapshot>.Empty,
            entities,
            ReadOnlyMemory<StatusSnapshot>.Empty,
            null,
            ReadOnlyMemory<ActionStateSnapshot>.Empty,
            default(EncounterSnapshot) with
            {
                TerritoryId = territoryId,
                InCombat = inDuty,
                DutyState = inDuty ? DutyState.InProgress : DutyState.None,
                IsDutyStarted = inDuty ? true : null
            },
            default,
            new CombatEventBatch(atMs, atMs, new EventLoss(EventLossKind.Complete, null), ReadOnlyMemory<CombatEvent>.Empty),
            default,
            default,
            default);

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
        ContractActionKind kind)
    {
        var sessionKey = PackageSessionKey.Create("wave2b1-single");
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
            new RotationIdentity(new PackageId("wave2b1.pkg"), new RotationId("wave2b1.rot")),
            "wave2b1-single",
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
                [$"{lane}:primary"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolve)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        ((ICombatRoutineHost)service).SetCurrentRotation(
            new LoadedRotation("wave2b1", "wave2b1.dll", proxy, ui, metadata.Identity, sessionKey));
    }

    private sealed class StickyEventDialogStub : IMemApiEventDialog
    {
        public bool Open { get; set; }
        public int AnswerCalls { get; private set; }
        public void IgnoreOpenDialogs() { }
        public bool IsOpen() => Open;
        public bool TryAnswer(bool accept)
        {
            if (!Open)
                return false;
            AnswerCalls++;
            return true;
        }
    }

    private sealed class CapturingFrameConsumer : ICombatFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public long? ObservedNextDowntimeInMs { get; private set; }
        public int UnavailableCalls { get; private set; }

        public int FrameCalls { get; private set; }
        public long? Remaining { get; private set; }
        public long? Duration { get; private set; }

        public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
        {
            FrameCalls++;
            Remaining = frame.ExecutionWindow.GcdRemainingMs;
            Duration = frame.ExecutionWindow.GcdDurationMs;
            ObservedNextDowntimeInMs = frame.WorldHints.NextDowntimeInMs;
        }

        public void OnFrameUnavailable() => UnavailableCalls++;
    }

    private sealed class ThrowingUnavailableConsumer : ICombatFrameConsumer
    {
        public bool RequiresFullFrameSampling => true;
        public int UnavailableCalls { get; private set; }

        public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped) { }

        public void OnFrameUnavailable()
        {
            UnavailableCalls++;
            throw new InvalidOperationException("Simulated consumer unavailable fault.");
        }
    }

    private sealed class CapturingWorldHintsProvider : IWorldHintsProvider
    {
        public int Priority => 10;
        public long? ObservedNextDowntimeInMs { get; private set; }

        public bool IsActiveFor(in CombatFrame frame) => true;

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options)
        {
            ObservedNextDowntimeInMs = frame.WorldHints.NextDowntimeInMs;
            return new WorldHintsFrameOutput(WorldHints: frame.WorldHints);
        }

        public bool IsPositionSafe(in CombatFrame frame, Vector3 destination) => true;
        public bool IsDashSafe(in CombatFrame frame, Vector3 from, Vector3 to) => true;
        public void Reset() { }
    }

    [Fact]
    public void HostDutyFlowPortTryInteract_DisablesNativeLineOfSightCheck()
    {
        var interaction = new RecordingWorldInteractionStub();
        var world = new SimulatedCombatWorld();
        var port = new HostDutyFlowPort(
            interaction,
            new MockMemApiDutyControl(world),
            new StickyEventDialogStub(),
            new MockMemApiReturn());

        var result = port.TryInteract(1073770437UL, 2009760u, DutyInteractableKind.Generic);

        Assert.True(result.IsSucceeded);
        Assert.Equal(1073770437UL, interaction.LastEntityId);
        Assert.Equal(false, interaction.LastCheckLineOfSight);
    }

    private sealed class RecordingWorldInteractionStub : IMemApiWorldInteraction
    {
        public ulong LastEntityId { get; private set; }
        public bool? LastCheckLineOfSight { get; private set; }

        public int CopyInteractables(Span<WorldInteractableSnapshot> destination, float maxDistanceYalms = 60f) => 0;
        public bool TryGetInteractable(ulong entityId, out WorldInteractableSnapshot interactable)
        {
            interactable = default;
            return false;
        }

        public bool TryInteract(ulong entityId, bool checkLineOfSight = true)
        {
            LastEntityId = entityId;
            LastCheckLineOfSight = checkLineOfSight;
            return true;
        }
    }
}
