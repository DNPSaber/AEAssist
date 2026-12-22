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
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using QueueState = AEAssist4.Framework.MemApi.DutyQueueState;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>
/// 副本流程的整链测试：真实容器、真实战斗帧、真实宿主端口与统一运动，只有游戏内存由模拟世界代替。
/// </summary>
public sealed class DutyFlowHostTests : IDisposable
{
    private const uint Territory = 1040u;
    private const uint OutsideTerritory = 132u;
    private const uint BossId = 272u;
    private const ulong BossObject = 900UL;

    private readonly string _flows = Directory.CreateTempSubdirectory("ae4-dutyflow-").FullName;
    private readonly SimulatedCombatWorld _world = new();
    private readonly ServiceProvider _provider;
    private readonly CombatRoutineService _routine;
    private readonly DutyFlowService _duty;
    private readonly MovementService _movement;
    private readonly Configuration _configuration;
    private readonly MockMemApiDutyControl _control;
    private readonly MockMemApiNavigation _navigation;
    private readonly MockMemApiNpcRepair _repair;

    public DutyFlowHostTests()
    {
        WriteFlow("""
            { "id": "pull", "kind": "PullAnchor", "position": { "x": 12, "y": 1, "z": 0 } },
            { "id": "boss", "kind": "BossArena", "position": { "x": 24, "y": 1, "z": 0 }, "primaryBossDataId": 272 }
            """);

        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(new MockDalamudHost(_world));
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, _world);
        _configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        _configuration.DutyFlow.CustomFlowsDirectory = _flows;
        // 模拟上次退出时开关仍为开。
        _configuration.DutyFlow.Enabled = true;
        services.AddSingleton(_configuration);
        _provider = services.BuildServiceProvider();

        _routine = _provider.GetRequiredService<CombatRoutineService>();
        _duty = _provider.GetRequiredService<DutyFlowService>();
        _movement = _provider.GetRequiredService<MovementService>();
        _control = (MockMemApiDutyControl)_provider.GetRequiredService<IMemApiDutyControl>();
        _navigation = (MockMemApiNavigation)_provider.GetRequiredService<IMemApiNavigation>();
        _repair = (MockMemApiNpcRepair)_provider.GetRequiredService<IMemApiNpcRepair>();
        // 直线移动由模拟世界积分，便于让角色真的走到节点。
        _navigation.IsAvailable = false;

        _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        _world.SetCurrentTarget(null);
        Outside();
    }

    [Fact]
    public void ASavedRunningSwitchDoesNotQueueAfterRestart()
    {
        RunSeconds(5f);

        Assert.False(_configuration.DutyFlow.Enabled);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        Assert.Equal(DutyCycleState.Stopped, _duty.CycleState);
    }

    [Fact]
    public void OneFullRunSurvivesAWipeAndStopsAfterTheDefaultSingleClear()
    {
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(6u, _control.LastQueuedDutySupportConditionId);

        // 进本后开场屏障未解除：保持等待，不移动。
        Inside(started: false);
        RunSeconds(3f);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.Equal(0f, _world.Player.PositionYalms.X);

        Inside(started: true);
        SetBoss(dead: false, inCombat: false);
        RunUntilNode(1);
        RunSeconds(5f);
        Assert.InRange(_world.Player.PositionYalms.X, 20f, 28f);

        // 开打后团灭：仍在同一局，首领节点保留。
        Inside(started: true, inCombat: true);
        SetBoss(dead: false, inCombat: true);
        RunSeconds(1f);
        SetDead(true);
        RunSeconds(1f);
        Inside(started: false);
        RunSeconds(2f);
        SetDead(false);
        _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        Inside(started: true);
        SetBoss(dead: false, inCombat: false);
        RunSeconds(10f);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.Equal(1, _duty.CurrentNodeIndex);

        // 击杀并通关：客户端此时把“已开始”清掉，不能当成离开副本。
        Inside(started: true, inCombat: true);
        SetBoss(dead: false, inCombat: true);
        RunSeconds(1f);
        SetBoss(dead: true, inCombat: false);
        _control.SetPendingLoot([new PendingLootItem(0, 1u, 1u, true, true, true, false)]);
        Encounter(DutyState.Complete, started: false);
        RunUntil(DutyCycleState.WaitingExitDelay);
        Assert.Single(_control.LootRollHistory);
        RunUntilLeft();

        Outside();
        RunSeconds(5f);
        Assert.Equal(DutyCycleState.Finished, _duty.CycleState);
        Assert.Equal(1, _duty.CompletedRuns);
        Assert.False(_configuration.DutyFlow.Enabled);
    }

    [Fact]
    public void ABossKilledInOneHitAdvancesTheFlow()
    {
        WriteFlow("""
            { "id": "boss", "kind": "BossArena", "primaryBossDataId": 272, "waitForParty": false,
              "position": { "x": 10, "y": 1, "z": 0 } },
            { "id": "after", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } }
            """);
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        SetBoss(dead: false, inCombat: false);
        RunSeconds(4f);
        Assert.Equal(0, _duty.CurrentNodeIndex);

        // 倒下的敌人不再可攻击，战斗帧会把它归为友方。
        SetBoss(dead: true, inCombat: false, CombatEntityCategory.Friendly);
        RunUntilNode(1);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
    }

    [Fact]
    public void StoppingWhileQueuedCancelsTheQueue()
    {
        _control.AutoReadyOnQueue = false;
        _duty.StartCycle();
        RunUntil(DutyCycleState.WaitingForMatch);

        _duty.StopCycle();

        Assert.Equal(1, _control.CancelQueueCount);
        Assert.Equal(QueueState.Idle, _control.QueueState);
    }

    [Fact]
    public void EnteringADutyWithoutAFlowStopsInsteadOfRunningAnotherDutysFlow()
    {
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        _world.SetHeader(9999u, 1);
        Encounter(DutyState.InProgress, started: true);
        RunSeconds(1f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Contains("9999", _duty.ErrorDetail);
        Assert.Equal(0f, _world.Player.PositionYalms.X);
    }

    [Fact]
    public void LeavingBeforeCompletionStopsAndIsNotCounted()
    {
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(1f);
        Outside();
        RunSeconds(1f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Equal(0, _duty.CompletedRuns);
    }

    [Fact]
    public void WornGearIsRepairedAtTheRepairNpcBeforeQueueing()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.NpcRepair;
        _control.Durability = new EquipmentDurabilitySummary(12, 5, 12, false);
        _repair.RepairNpcDataIds.Add(2u);
        _repair.OnPaid = () => _control.Durability = new EquipmentDurabilitySummary(12, 100, 0, false);
        // 更近的普通 NPC 不能被当成修理 NPC。
        _world.AddInteractable(77UL, 1u, SimObjectKind.EventNpc, new Vector3(-6f, 1f, 0f), "Npc");
        _world.AddInteractable(78UL, 2u, SimObjectKind.EventNpc, new Vector3(20f, 1f, 0f), "Mender");
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);

        Assert.Equal(78UL, _repair.LastNpcObjectId);
        Assert.False(_repair.IsWindowOpen);
        Assert.Equal(100, _control.Durability.LowestConditionPercent);
        Assert.InRange(_world.Player.PositionYalms.X, 15f, 20f);
    }

    [Fact]
    public void WornGearWithoutARepairNpcNearbyStopsWithoutWalkingToAnotherNpc()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.NpcRepair;
        _control.Durability = new EquipmentDurabilitySummary(12, 5, 12, false);
        _world.AddInteractable(77UL, 1u, SimObjectKind.EventNpc, new Vector3(20f, 1f, 0f), "Npc");
        _duty.StartCycle();
        RunSeconds(5f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Contains("No repair NPC", _duty.ErrorDetail);
        Assert.Equal(0f, _world.Player.PositionYalms.X);
    }

    [Fact]
    public void UnpaidNpcRepairStopsWithTheWindowClosedAndDoesNotQueue()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.NpcRepair;
        _control.Durability = new EquipmentDurabilitySummary(12, 5, 12, false);
        _repair.RepairNpcDataIds.Add(2u);
        _world.AddInteractable(78UL, 2u, SimObjectKind.EventNpc, new Vector3(3f, 1f, 0f), "Mender");
        _duty.StartCycle();
        RunSeconds(30f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.False(_repair.IsWindowOpen);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void StoppingDuringNpcRepairClosesEveryRepairWindow()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.NpcRepair;
        _control.Durability = new EquipmentDurabilitySummary(12, 5, 12, false);
        _repair.RepairNpcDataIds.Add(2u);
        _world.AddInteractable(78UL, 2u, SimObjectKind.EventNpc, new Vector3(3f, 1f, 0f), "Mender");
        _duty.StartCycle();
        RunUntil(() => _repair.IsCostDialogOpen, "cost dialog");

        _duty.StopCycle();
        RunSeconds(3f);

        Assert.False(_repair.IsCostDialogOpen);
        Assert.False(_repair.IsWindowOpen);
        Assert.Equal(DutyCycleState.Stopped, _duty.CycleState);
    }

    [Fact]
    public void ADutyThatNeverQueuesStopsWithAReason()
    {
        _control.QueueSucceeds = false;
        _duty.StartCycle();
        RunSeconds(90f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Contains("unlocked", _duty.ErrorDetail);
    }

    [Fact]
    public void NavexReceivesOnePlanPerDestination()
    {
        _navigation.IsAvailable = true;
        var plans = 0;
        _navigation.CustomPathPlanner = (from, to) => { plans++; return [from, to]; };
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(2f);

        Assert.Equal(1, plans);
        Assert.NotEqual(0UL, _navigation.CurrentPlanId);

        _duty.StopCycle();
        Frame();
        Assert.Equal(0UL, _navigation.CurrentPlanId);
    }

    [Fact]
    public void NpcCompanionsFromTheCombatFrameAreWaitedForBeforeTheBoss()
    {
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        _world.SetParty([
            Member(1, _world.Player.ObjectId, new Vector3(0f, 1f, 0f)),
            Member(2, 51UL, new Vector3(100f, 1f, 0f)) with { IsNpcBuddy = true }
        ]);
        Frame();

        var sensor = _provider.GetRequiredService<DutyFlowWorldSensor>();
        Assert.Contains(sensor.Party.ToArray(), actor => actor.GameObjectId == 51UL && actor.IsNpcBuddy);
    }

    [Fact]
    public void ADoorDialogIsConfirmedWithoutTouchingAnUnrelatedDialog()
    {
        WriteFlow("""
            { "id": "door", "kind": "Interactable", "interactableKind": "Door", "dataId": 5, "requiresYesNo": true,
              "position": { "x": 6, "y": 1, "z": 0 } },
            { "id": "after", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } }
            """);
        var dialog = (MockMemApiEventDialog)_provider.GetRequiredService<IMemApiEventDialog>();
        var interaction = (MockMemApiWorldInteraction)_provider.GetRequiredService<IMemApiWorldInteraction>();
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        _world.AddInteractable(500UL, 5u, SimObjectKind.EventObj, new Vector3(6f, 1f, 0f), "Door");

        // 交互前就开着的确认框（例如组队邀请）与流程无关。
        dialog.Show();
        RunUntil(() => interaction.InteractedEntityIds.Count > 0, "interact");
        RunSeconds(1f);
        Assert.Equal(0, dialog.AnswerCount);
        Assert.Equal(0, _duty.CurrentNodeIndex);

        dialog.Show();
        RunUntil(() => dialog.AnswerCount == 1, "dialog answered");
        RunSeconds(1f);
        Assert.Equal(0, _duty.CurrentNodeIndex);

        _world.TryUpdateEntity(500UL, static e => e with { IsInteractable = false, Snapshot = e.Snapshot with { IsTargetable = false } });
        RunUntilNode(1);
        Assert.Equal(1, dialog.AnswerCount);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
    }

    [Fact]
    public void AReturnNodeConfirmsTheReturnAndContinuesFromTheEntrance()
    {
        WriteFlow("""
            { "id": "far", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } },
            { "id": "return", "kind": "Transition", "useReturnSpell": true, "position": { "x": 30, "y": 1, "z": 0 } },
            { "id": "after", "kind": "PullAnchor", "position": { "x": -30, "y": 1, "z": 0 } }
            """);
        var returning = (MockMemApiReturn)_provider.GetRequiredService<IMemApiReturn>();
        returning.OnConfirmed = () => _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunUntilNode(2);

        Assert.Equal(1, returning.ConfirmedCount);
        Assert.InRange(_world.Player.PositionYalms.X, -5f, 5f);
    }

    [Fact]
    public void TheChosenFoodIsEatenOnceBeforeQueueing()
    {
        const uint Food = 49248u;
        _world.Declare(SimulatedActionSpec.Item(Food, recastMs: 5_000f, animationLockMs: 600f) with
        {
            AppliedStatuses = [new SimulatedAppliedStatus(48u, 1_800_000L, Side: SimulatedStatusSide.Self)]
        });
        _configuration.DutyFlow.GetActiveRunPlan().FoodItemId = Food;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);

        Assert.Equal(DutyFoodIssue.None, _duty.FoodIssue);
        Assert.Equal(Food, _world.LastActionId);
        Assert.Contains(_routine.Snapshot.LastFrame.Statuses.ToArray(), status => status.StatusId == 48u);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void DutyFinderOptionsReturnToTheUsersChoiceWhenTheRunEnds(bool stoppedByUser)
    {
        var usersChoice = new AEAssist4.Framework.MemApi.DutyQueueOptions(SilenceEcho: true);
        _control.QueueOptions = usersChoice;
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutyFinder;
        plan.UnrestrictedParty = true;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.True(_control.QueueOptions.UnrestrictedParty);

        if (stoppedByUser)
        {
            _duty.StopCycle();
        }
        else
        {
            // 未通关就离开，循环自行停止。
            Inside(started: true);
            RunSeconds(1f);
            Outside();
            RunUntil(DutyCycleState.Error);
        }

        Assert.Equal(usersChoice, _control.QueueOptions);
    }

    [Fact]
    public void MissingFoodIsReportedButDoesNotStopTheRun()
    {
        _configuration.DutyFlow.GetActiveRunPlan().FoodItemId = 49247u;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);

        Assert.Equal(DutyFoodIssue.NotOwned, _duty.FoodIssue);
    }

    public void Dispose()
    {
        _provider.Dispose();
        Directory.Delete(_flows, recursive: true);
    }

    private static PartyMemberSnapshot Member(byte slot, ulong id, Vector3 position) =>
        new(slot, id, null, 90, 100, 100, 10_000, 10_000, false) { PositionYalms = position };

    private void WriteFlow(string nodes) =>
        File.WriteAllText(Path.Combine(_flows, "1040.flow.json"), $$"""
            { "schemaVersion": 1, "territoryId": 1040, "contentFinderConditionId": 6, "dutyKey": "test",
              "minLevel": 28, "partySize": 4, "nodes": [ {{nodes}} ] }
            """);

    private void Outside()
    {
        _world.SetHeader(OutsideTerritory, 1);
        _world.SetEntities([]);
        _world.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.None });
    }

    private void Inside(bool started, bool inCombat = false)
    {
        _world.SetHeader(Territory, 1);
        Encounter(DutyState.InProgress, started, inCombat);
    }

    private void Encounter(DutyState state, bool started, bool inCombat = false) =>
        _world.SetEncounter(default(EncounterSnapshot) with
        {
            InCombat = inCombat, IsPvp = false, DutyState = state, IsDutyStarted = started
        });

    private void SetBoss(bool dead, bool inCombat, CombatEntityCategory category = CombatEntityCategory.Hostile) =>
        _world.SetEntities([
            new SimEntity(EnemyTargetRankerTests.Enemy(BossObject, 5, hp: dead ? 0u : 100u) with
            {
                DataId = BossId,
                Category = category,
                IsHostile = category == CombatEntityCategory.Hostile,
                ObjectKind = EntityObjectKind.BattleNpc,
                PositionYalms = new Vector3(26f, 1f, 0f),
                IsDead = dead,
                InCombat = inCombat
            }, "Boss")
        ]);

    private void SetDead(bool dead) =>
        _world.SetPlayer(_world.Player with { IsDead = dead, CurrentHp = dead ? 0u : 100u });

    private void Frame()
    {
        _world.Advance(50);
        _routine.ProcessFrame(
            _provider.GetRequiredService<CombatRoutineHotkeys>(),
            _provider.GetRequiredService<TimelineInterpreter>(),
            _provider.GetRequiredService<IBindingDispatcher>());
        ((IFrameworkUpdate)_duty).OnFrameworkUpdate();
        ((IFrameworkUpdate)_movement).OnFrameworkUpdate();
    }

    private void RunSeconds(float seconds)
    {
        for (var i = 0; i < seconds * 20f; i++)
            Frame();
    }

    private void RunUntil(DutyCycleState state) => RunUntil(() => _duty.CycleState == state, state.ToString());

    private void RunUntilNode(int index) => RunUntil(() => _duty.CurrentNodeIndex == index, $"node {index}");

    private void RunUntilLeft() => RunUntil(() => _control.LeaveDutyCount > 0, "leave duty");

    private void RunUntil(Func<bool> reached, string what)
    {
        for (var i = 0; i < 1200 && !reached(); i++)
            Frame();
        Assert.True(reached(), $"{what} not reached; state={_duty.CycleState} node={_duty.CurrentNodeIndex} error={_duty.ErrorDetail}");
    }
}
