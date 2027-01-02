using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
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
    private readonly MockDalamudHost _host;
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

        _host = new MockDalamudHost(_world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(_host);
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
        _control.LevelingDungeons.Add(6); // 静语庄园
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

    [Theory]
    [InlineData(1043u, 15u)]
    [InlineData(1044u, 16u)]
    [InlineData(1048u, 830u)]
    public void LongCutsceneDutiesAcquireAndReleaseAutoSkipModuleLease(uint territoryId, uint conditionId)
    {
        File.WriteAllText(Path.Combine(_flows, $"{territoryId}.flow.json"), $$"""
            { "schemaVersion": 1, "territoryId": {{territoryId}}, "contentFinderConditionId": {{conditionId}},
              "dutyKey": "test_{{territoryId}}", "minLevel": 50, "partySize": 4,
              "nodes": [{ "id": "pull", "kind": "PullAnchor", "position": { "x": 12, "y": 1, "z": 0 } }] }
            """);
        _world.SetHeader(territoryId, 1);
        Encounter(DutyState.InProgress, started: false);
        Frame();
        Assert.False(_control.AutoCutsceneSkipModuleLease);

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.AutoSkipCutscene = false;
        _duty.StartCycle();
        Frame();
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.False(_control.AutoCutsceneSkipModuleLease);
        // 开场过场期间可能没有战斗帧，直接用实时区域和副本状态。
        plan.AutoSkipCutscene = true;
        _duty.OnFrameworkUpdate();
        Assert.True(_control.AutoCutsceneSkipModuleLease);

        Outside();
        _duty.OnFrameworkUpdate();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
    }

    [Fact]
    public void LongCutsceneLeaseFollowsPauseLiveSettingAndStop()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        _duty.StartCycle();
        Inside(started: false);
        _duty.OnFrameworkUpdate();
        Assert.False(_control.AutoCutsceneSkipModuleLease);

        _world.SetHeader(1048u, 1);
        _duty.OnFrameworkUpdate();
        Assert.True(_control.AutoCutsceneSkipModuleLease);
        _duty.PauseCycle();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
        _duty.OnFrameworkUpdate();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
        _duty.ResumeCycle();
        _duty.OnFrameworkUpdate();
        Assert.True(_control.AutoCutsceneSkipModuleLease);
        plan.AutoSkipCutscene = false;
        _duty.OnFrameworkUpdate();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
        plan.AutoSkipCutscene = true;
        _duty.OnFrameworkUpdate();
        Assert.True(_control.AutoCutsceneSkipModuleLease);
        _duty.AbortCycle();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
    }

    [Fact]
    public void StoppedDutyFlowContinuesRetryingCutsceneModuleRestore()
    {
        _world.SetHeader(1048u, 1);
        Encounter(DutyState.InProgress, started: false);
        _duty.StartCycle();
        _duty.OnFrameworkUpdate();
        Assert.True(_control.AutoCutsceneSkipModuleLease);

        _control.AutoCutsceneSkipUnloadFailures = 1;
        _duty.StopCycle();
        Assert.True(_control.AutoCutsceneSkipModuleLease);
        Assert.Equal(1, _control.AutoCutsceneSkipReleaseAttempts);

        _duty.OnFrameworkUpdate();
        Assert.False(_control.AutoCutsceneSkipModuleLease);
        Assert.Equal(2, _control.AutoCutsceneSkipReleaseAttempts);
    }

    [Fact]
    public void OneFullRunSurvivesAWipeAndStopsAfterTheDefaultSingleClear()
    {
        // 单次通关停机验证走自由模式（默认 1 次）；自动升级模式持续练级至 100 级上限。
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = Territory;
        plan.TargetConditionId = 6u;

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
    public void MissingRestedExperienceTimesOutWithoutCountingItAsExhausted()
    {
        _configuration.DutyFlow.GetActiveRunPlan().LoopOptions.StopNoRestedXp = true;
        _duty.StartCycle();
        RunSeconds(2f);
        Assert.Equal(DutyCycleState.SelectingDuty, _duty.CycleState);
        RunSeconds(15f);
        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Contains("stop conditions", _duty.ErrorDetail);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void SelfRepairWithoutGameAgentsDoesNotStartWork()
    {
        var control = ActivatorUtilities.CreateInstance<MemApiDutyControl>(_provider);
        Assert.False(control.TrySelfRepairEquipped());
        Assert.False(control.SelfRepairPending);
        control.ContinueSelfRepairCleanup();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ExitingBeforeLeaveRequestRefreshesItemLevelForFinalMaintenance(bool duringDelay)
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = Territory;
        plan.TargetConditionId = 6u;
        plan.LoopOptions.WaitPhases = DutyLoopPhase.After;
        plan.LoopOptions.Settings(DutyLoopPhase.After).WaitMs = 3000;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunUntil(DutyCycleState.RunningDuty);
        Encounter(DutyState.Complete, started: false);
        RunUntil(duringDelay ? DutyCycleState.WaitingExitDelay : DutyCycleState.PostDutyLooting);
        var before = _control.InvalidateItemLevelCacheCount;
        Outside();
        RunUntil(DutyCycleState.LoopMaintenance);
        Assert.Equal(before + 1, _control.InvalidateItemLevelCacheCount);
        RunUntil(DutyCycleState.Finished);
        Assert.Equal(1, _duty.CompletedRuns);
    }

    private DutyRunPlan LevelQueue(params DutyLevelJob[] jobs)
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.SelectionMode = DutySelectionMode.AutoByLevel;
        plan.AutoLevelTargetLevel = 91;
        plan.LevelJobQueueEnabled = true;
        plan.LevelJobs = [.. jobs];
        _world.SetPlayer(_world.Player with { Job = JobId.Bard, Level = 90 });
        _control.MockAverageItemLevel = 500;
        return plan;
    }

    [Fact]
    public void JobTargetsFollowSharedLevelAcrossSaveAndReloadUnlessOverridden()
    {
        var plan = LevelQueue(new((byte)JobId.Bard), new((byte)JobId.Paladin, 85),
            new((byte)JobId.Bard, 100), new((byte)JobId.BlueMage), new(0));
        plan.Normalize();
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyRunPlan>(
            Newtonsoft.Json.JsonConvert.SerializeObject(plan))!;
        var cycle = DutyFlowService.BuildCyclePlan(saved);
        Assert.Equal([91, 85], cycle.LevelJobs!.Select(j => j.TargetLevel));
        saved.AutoLevelTargetLevel = 95;
        Assert.Equal([95, 85], DutyFlowService.BuildCyclePlan(saved).LevelJobs!.Select(j => j.TargetLevel));
        Assert.Equal(91, cycle.LevelJobs![0].TargetLevel);
        saved.LevelJobs[1] = saved.LevelJobs[1] with { TargetLevel = 0 };
        Assert.All(DutyFlowService.BuildCyclePlan(saved).LevelJobs!, j => Assert.Equal(95, j.TargetLevel));
        saved.LevelJobQueueEnabled = false;
        Assert.Null(DutyFlowService.BuildCyclePlan(saved).LevelJobs);
        saved.LevelJobQueueEnabled = true;
        saved.SelectionMode = DutySelectionMode.SpecificDuty;
        Assert.Null(DutyFlowService.BuildCyclePlan(saved).LevelJobs);
    }

    [Fact]
    public void LevelTargetPreviewUsesSharedTargetUntilJobIsKnown()
    {
        var plan = LevelQueue(new(0, 80), new((byte)JobId.Bard, 95));
        _world.SetPlayer(_world.Player with { Job = (JobId)0 });
        Assert.Equal(plan.AutoLevelTargetLevel, _duty.CurrentLevelTarget(plan));

        _world.SetPlayer(_world.Player with { Job = JobId.Bard });
        Assert.Equal(95, _duty.CurrentLevelTarget(plan));
    }

    [Fact]
    public void LevelQueueFinishesDutySkipsCompletedJobAndConfirmsNewLevelBeforeQueueing()
    {
        var plan = LevelQueue(new((byte)JobId.Bard), new((byte)JobId.Warrior), new((byte)JobId.Paladin, 86));
        plan.LoopOptions.WaitPhases = DutyLoopPhase.After;
        plan.LoopOptions.Settings(DutyLoopPhase.After).WaitMs = 3000;
        _control.JobLevels[(byte)JobId.Warrior] = 91;
        _control.JobLevels[(byte)JobId.Paladin] = 85;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(0, _duty.LevelJobIndex);
        Inside(started: true);
        RunUntil(DutyCycleState.RunningDuty);
        _world.SetPlayer(_world.Player with { Level = 91 });
        RunSeconds(1);
        Encounter(DutyState.Complete, started: false);
        RunUntilLeft();
        Assert.Empty(_control.RequestedJobs);
        Outside();
        RunUntil(() => _control.RequestedJobs.Count > 0, "change job");
        Assert.Equal(2, _duty.LevelJobIndex);
        Assert.Equal(86, _duty.CurrentLevelTarget(plan));
        _duty.PauseCycle();
        RunSeconds(22);
        _duty.ResumeCycle();
        RunSeconds(1);
        _world.SetPlayer(_world.Player with { Job = JobId.Paladin });
        RunSeconds(1);
        Assert.Equal(DutyCycleState.SwitchingJob, _duty.CycleState);
        _control.MockAverageItemLevel = 0;
        _world.SetPlayer(_world.Player with { Level = 85 });
        RunSeconds(1);
        Assert.Equal(QueueState.Idle, _control.QueueState);
        _control.MockAverageItemLevel = 490;
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal((byte)JobId.Paladin, Assert.Single(_control.RequestedJobs));
        Inside(started: true);
        RunUntil(DutyCycleState.RunningDuty);
        _world.SetPlayer(_world.Player with { Level = 86 });
        Encounter(DutyState.Complete, started: false);
        RunUntil(() => _control.LeaveDutyCount == 2, "leave second duty");
        Outside();
        RunUntil(DutyCycleState.LoopMaintenance);
        RunUntil(DutyCycleState.Finished);
        Assert.Equal(2, _duty.CompletedRuns);
        Assert.Single(_control.RequestedJobs);
    }

    [Fact]
    public void LevelQueuePreflightsOutstandingJobsAndSkipsMissingBowBeforeConfirmingBlackMage()
    {
        const byte bard = (byte)JobId.Bard;
        const byte blackMage = (byte)JobId.BlackMage;
        const byte dancer = (byte)JobId.Dancer;
        var plan = LevelQueue(new((byte)JobId.Ninja), new(bard), new(blackMage), new(dancer));
        plan.AutoLevelTargetLevel = 100;
        _world.SetPlayer(_world.Player with { Job = JobId.Ninja, Level = 100 });
        _control.JobLevels[bard] = 80;
        _control.JobLevels[blackMage] = 64;
        _control.JobLevels[dancer] = 80;
        _control.JobGearsetIssues[bard] = DutyLevelJobIssue.MissingMainHand;
        _control.MissingLevelGear[bard] = [1234u];
        _duty.StartCycle();
        RunUntil(() => _control.RequestedJobs.Count != 0, "submit black mage");
        Assert.Contains(dancer, _control.CheckedGearsetJobs);
        Assert.DoesNotContain((byte)JobId.Ninja, _control.CheckedGearsetJobs);
        Assert.Equal(DutyLevelJobIssue.MissingMainHand, _duty.LevelJobIssues[bard]);
        Assert.Equal([1234u], _duty.MissingLevelGear(bard));
        Assert.Equal(2, _duty.LevelJobIndex);
        RunSeconds(1);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        _world.SetPlayer(_world.Player with { Job = JobId.BlackMage, Level = 64 });
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(blackMage, Assert.Single(_control.RequestedJobs));
        Assert.Equal(6u, _control.LastQueuedDutySupportConditionId);
        Assert.Equal(4, plan.LevelJobs.Count);
        _duty.StopCycle();
        Assert.Empty(_duty.LevelJobIssues);
        Assert.Empty(_duty.MissingLevelGear(bard));
    }

    [Fact]
    public void LevelQueueStopPolicySurvivesReloadAndBlocksBeforeFirstEquip()
    {
        var plan = LevelQueue(new((byte)JobId.Paladin), new((byte)JobId.BlackMage));
        Assert.True(Newtonsoft.Json.JsonConvert.DeserializeObject<DutyRunPlan>("{}")!.SkipUnavailableLevelJobs);
        plan.SkipUnavailableLevelJobs = false;
        var restored = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyRunPlan>(
            Newtonsoft.Json.JsonConvert.SerializeObject(plan))!;
        Assert.False(DutyFlowService.BuildCyclePlan(restored).SkipUnavailableLevelJobs);
        _control.JobLevels[(byte)JobId.Paladin] = 64;
        _control.JobLevels[(byte)JobId.BlackMage] = 80;
        _control.JobGearsetIssues[(byte)JobId.BlackMage] = DutyLevelJobIssue.NoGearset;
        _duty.StartCycle();
        RunUntil(DutyCycleState.Error);
        Assert.Equal((byte)JobId.BlackMage, _duty.FailedLevelJob?.JobId);
        Assert.Empty(_control.RequestedJobs);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LevelQueueStartedByInDutyResumeReportsNewMissingGearAfterExit(bool stopFirst)
    {
        const byte paladin = (byte)JobId.Paladin;
        var plan = LevelQueue(new DutyLevelJob(paladin));
        plan.SkipUnavailableLevelJobs = false;
        _control.JobLevels[paladin] = 64;
        _control.JobGearsetIssues[paladin] = DutyLevelJobIssue.MissingMainHand;
        _control.MissingLevelGear[paladin] = [1234u];
        _duty.StartCycle();
        RunUntil(DutyCycleState.Error);
        Assert.Equal([1234u], _duty.MissingLevelGear(paladin));

        if (stopFirst) _duty.StopCycle();
        _control.MissingLevelGear[paladin] = [5678u];
        Inside(started: true);
        Frame();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out var feedback), feedback);
        Encounter(DutyState.Complete, started: false);
        RunUntilLeft();
        Outside();
        RunUntil(DutyCycleState.Error);
        Assert.Equal([5678u], _duty.MissingLevelGear(paladin));
    }

    [Fact]
    public void LevelQueueSkipsLockedJobAndRegistersForNextCurrentJobByDefault()
    {
        LevelQueue(new((byte)JobId.Paladin), new((byte)JobId.Bard));
        _control.JobLevels[(byte)JobId.Paladin] = 0;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(1, _duty.LevelJobIndex);
        Assert.Empty(_control.RequestedJobs);
        Assert.Equal(6u, _control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void LevelQueueAlreadyCompleteDoesNotChangeJobsOrQueue()
    {
        LevelQueue(new((byte)JobId.Paladin), new((byte)JobId.Bard, 90));
        _control.JobLevels[(byte)JobId.Paladin] = 100;
        _duty.StartCycle();
        RunUntil(DutyCycleState.Finished);
        Assert.Empty(_control.RequestedJobs);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        Assert.Equal(0, _duty.CompletedRuns);
    }

    [Theory]
    [InlineData(false, 0, false, 0)]
    [InlineData(true, 0, true, 0)]
    [InlineData(true, 80, false, 1)]
    [InlineData(true, 80, true, 1)]
    public void LevelQueueFailsClosedForEmptyLockedMissingOrUnconfirmedGear(bool add, int level, bool canChange, int requests)
    {
        var plan = LevelQueue();
        if (add) plan.LevelJobs.Add(new((byte)JobId.Paladin));
        _control.JobLevels[(byte)JobId.Paladin] = level;
        _control.CanChangeJob = canChange;
        _duty.StartCycle();
        RunUntil(DutyCycleState.Error);
        Assert.Equal(requests, _control.RequestedJobs.Count);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        Assert.NotEmpty(_duty.ErrorDetail);
    }

    [Fact]
    public void InitialJobChangeWaitsForIdleThenUsesNewJobForFirstQueue()
    {
        LevelQueue(new DutyLevelJob((byte)JobId.Paladin));
        _control.JobLevels[(byte)JobId.Paladin] = 64;
        _control.QueueState = QueueState.Queued;
        _duty.StartCycle();
        RunUntil(DutyCycleState.SwitchingJob);
        RunSeconds(1);
        Assert.Empty(_control.RequestedJobs);
        _control.QueueState = QueueState.Idle;
        RunUntil(() => _control.RequestedJobs.Count > 0, "initial change");
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        _world.SetPlayer(_world.Player with { Job = JobId.Paladin, Level = 64 });
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(6u, _control.LastQueuedDutySupportConditionId);
        Assert.Equal((byte)JobId.Paladin, Assert.Single(_control.RequestedJobs));
    }

    [Theory]
    [InlineData(DutyCycleState.Queueing)]
    [InlineData(DutyCycleState.WaitingForMatch)]
    public void ManualJobChangeDuringMatchmakingStopsWithoutEquippingAnotherJob(DutyCycleState state)
    {
        LevelQueue(new((byte)JobId.Bard), new((byte)JobId.Paladin));
        _control.JobLevels[(byte)JobId.Bard] = 90;
        _control.AutoReadyOnQueue = false;
        _duty.StartCycle();
        RunUntil(state);
        _world.SetPlayer(_world.Player with { Job = JobId.Warrior, Level = 95 });
        RunUntil(DutyCycleState.Error);
        Assert.Empty(_control.RequestedJobs);
        Assert.Equal(QueueState.Idle, _control.QueueState);
        if (state == DutyCycleState.Queueing) Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void MissingJobTimesOutWithoutRegisteringOrChangingGear()
    {
        LevelQueue(new DutyLevelJob((byte)JobId.Bard));
        _duty.StartCycle();
        RunUntil(DutyCycleState.Queueing);
        _world.SetPlayer(_world.Player with { Job = (JobId)0 });
        RunSeconds(21);
        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        Assert.Empty(_control.RequestedJobs);
    }

    [Fact]
    public void MissingJobFrameHoldsQueueUntilTheJobIsKnown()
    {
        LevelQueue(new DutyLevelJob((byte)JobId.Bard));
        _duty.StartCycle();
        RunUntil(DutyCycleState.Queueing);
        _world.SetPlayer(_world.Player with { Job = (JobId)0 });
        RunSeconds(0.25f);
        Assert.Equal(DutyCycleState.Queueing, _duty.CycleState);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
        _world.SetPlayer(_world.Player with { Job = JobId.Bard });
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Empty(_control.RequestedJobs);
    }

    [Fact]
    public void ExplicitStopConditionTakesPriorityOverNextJob()
    {
        var plan = LevelQueue(new DutyLevelJob((byte)JobId.Paladin));
        plan.LoopOptions.StopEnabled = true;
        plan.LoopOptions.StopLevel = 90;
        _control.JobLevels[(byte)JobId.Paladin] = 64;
        _duty.StartCycle();
        RunUntil(DutyCycleState.Finished);
        Assert.Empty(_control.RequestedJobs);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void RegularPartyChecksLocalGearOnceBeforeEachQueueAndNeverAfterFinalExit()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutyFinder;
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = Territory;
        plan.TargetConditionId = 6u;
        plan.TargetRunCount = 2;
        plan.AutoEquipRecommendedGear = true;
        plan.LoopOptions.EquipPhases = DutyLoopPhase.Before | DutyLoopPhase.Between | DutyLoopPhase.After;
        _world.SetParty([
            Member(1, _world.Player.ObjectId, Vector3.Zero),
            Member(2, 51UL, Vector3.One),
            Member(3, 52UL, Vector3.One),
            Member(4, 53UL, Vector3.One)
        ]);
        _duty.StartCycle();

        for (var run = 1; run <= 2; run++)
        {
            RunUntil(DutyCycleState.Queueing);
            Assert.Equal(run, _control.RecommendedGearCheckCount);
            Assert.Equal(run, _control.EquipRecommendedGearCount);
            Assert.True(_duty.GetDebugSnapshot().LastPrepStatus.EquippedRecommendedGear);
            RunUntil(DutyCycleState.EnteringDuty);
            Assert.Equal(6u, _control.LastQueuedRegularConditionId);
            Assert.False(_control.LastRegularQueueOptions.UnrestrictedParty);
            Inside(started: true);
            RunUntil(DutyCycleState.RunningDuty);
            Encounter(DutyState.Complete, started: false);
            RunUntil(() => _control.LeaveDutyCount == run, "leave regular duty");
            Assert.Equal(run, _control.RecommendedGearCheckCount);
            Outside();
        }

        RunUntil(DutyCycleState.Finished);
        Assert.Equal(2, _duty.CompletedRuns);
        Assert.Equal(2, _control.RecommendedGearCheckCount);
        Assert.Equal(2, _control.EquipRecommendedGearCount);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoRecommendedUpgradeContinuesRegularQueueWithoutReportingAnEquip(bool fromBags)
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutyFinder;
        plan.AutoEquipRecommendedGear = true;
        plan.LoopOptions.Settings(DutyLoopPhase.Before).EquipFromBags = fromBags;
        _control.RecommendedUpgradeAvailable = false;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(6u, _control.LastQueuedRegularConditionId);
        Assert.Equal(1, _control.RecommendedGearCheckCount);
        Assert.Equal(fromBags ? 1 : 0, _control.BagGearCheckCount);
        Assert.Equal(0, _control.EquipRecommendedGearCount);
        Assert.False(_duty.GetDebugSnapshot().LastPrepStatus.EquippedRecommendedGear);
    }

    [Fact]
    public void BagSourceUnavailableDoesNotFallBackToNativeRecommendation()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutyFinder;
        plan.AutoEquipRecommendedGear = true;
        plan.LoopOptions.Settings(DutyLoopPhase.Before).EquipFromBags = true;
        _control.BagGearSourceAvailable = false;
        _duty.StartCycle();
        RunSeconds(2f);
        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Equal(1, _control.BagGearCheckCount);
        Assert.Equal(0, _control.EquipRecommendedGearCount);
        Assert.Null(_control.LastQueuedRegularConditionId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RegularQueueWaitsForGearAndStoppingCancelsPendingWork(bool stop)
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.DutyFinder;
        plan.AutoEquipRecommendedGear = true;
        _control.DelayRecommendedGear = true;
        _duty.StartCycle();
        RunUntil(() => _control.RecommendedGearPending, "gear recommendation");
        RunSeconds(2f);
        Assert.Equal(DutyCycleState.Preparing, _duty.CycleState);
        Assert.Null(_control.LastQueuedRegularConditionId);
        Assert.Equal(0, _control.EquipRecommendedGearCount);

        if (stop)
            _duty.StopCycle();
        _control.DelayRecommendedGear = false;
        if (stop)
        {
            RunSeconds(2f);
            Assert.Equal(DutyCycleState.Stopped, _duty.CycleState);
            Assert.Null(_control.LastQueuedRegularConditionId);
            Assert.Equal(0, _control.EquipRecommendedGearCount);
        }
        else
        {
            RunUntil(DutyCycleState.EnteringDuty);
            Assert.Equal(6u, _control.LastQueuedRegularConditionId);
            Assert.Equal(1, _control.EquipRecommendedGearCount);
        }
        Assert.False(_control.RecommendedGearPending);
        Assert.Equal(1, _control.RecommendedGearCheckCount);
    }

    [Fact]
    public void PendingSelfRepairWaitsForTheEquippedItemsBeforeQueueing()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.SelfThenNpc;
        _control.Durability = new EquipmentDurabilitySummary(10, 14, 1, false);
        _control.DelaySelfRepair = true;
        _duty.StartCycle();
        RunUntil(() => _control.SelfRepairPending, "self repair");
        RunSeconds(3f);
        Assert.Equal(DutyCycleState.Preparing, _duty.CycleState);
        Assert.Null(_control.LastQueuedDutySupportConditionId);

        _control.DelaySelfRepair = false;
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(1, _control.SelfRepairCount);
        Assert.Equal(100, _control.Durability.LowestConditionPercent);
    }

    [Fact]
    public void EnteringDutyWhileRepairIsOpeningCancelsPendingRequest()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.SelfDarkMatter;
        _control.Durability = new EquipmentDurabilitySummary(10, 14, 1, false);
        _control.DelaySelfRepair = true;
        _duty.StartCycle();
        RunUntil(() => _control.SelfRepairPending, "self repair");
        Inside(started: false);
        RunUntil(DutyCycleState.RunningDuty);
        Assert.False(_control.SelfRepairPending);
        Assert.Equal(0, _control.SelfRepairCount);
    }

    [Fact]
    public void LongPauseSuspendsPendingRepairWithoutResubmitting()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.SelfDarkMatter;
        _control.Durability = new EquipmentDurabilitySummary(10, 14, 1, false);
        _control.DelaySelfRepair = true;
        _duty.StartCycle();
        RunUntil(() => _control.SelfRepairPending, "self repair");
        _duty.PauseCycle();
        RunSeconds(12f);
        Assert.True(_control.SelfRepairPaused);
        _duty.ResumeCycle();
        Assert.False(_control.SelfRepairPaused);
        _control.DelaySelfRepair = false;
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(1, _control.SelfRepairCount);
    }

    [Fact]
    public void StoppingDuringSelfRepairCancelsThePendingRequest()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.SelfDarkMatter;
        _control.Durability = new EquipmentDurabilitySummary(10, 14, 1, false);
        _control.DelaySelfRepair = true;
        _duty.StartCycle();
        RunUntil(() => _control.SelfRepairPending, "self repair");
        _duty.StopCycle();
        Assert.True(_control.SelfRepairClosing);
        _control.DelaySelfRepair = false;
        RunSeconds(2f);
        Assert.False(_control.SelfRepairPending);
        Assert.False(_control.SelfRepairClosing);
        Assert.Equal(0, _control.SelfRepairCount);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void RestartingWhilePreviousSelfRepairIsClosingWaitsForCleanup()
    {
        _configuration.DutyFlow.GetActiveRunPlan().RepairMode = DutyRepairMode.SelfDarkMatter;
        _control.Durability = new EquipmentDurabilitySummary(10, 14, 1, false);
        _control.DelaySelfRepair = true;
        _control.DelaySelfRepairCleanup = true;
        _duty.StartCycle();
        RunUntil(() => _control.SelfRepairPending, "self repair");
        _duty.StopCycle();
        Assert.True(_control.SelfRepairClosing);

        _control.DelaySelfRepair = false;
        _duty.StartCycle();
        RunSeconds(1f);
        Assert.Equal(DutyCycleState.Preparing, _duty.CycleState);
        Assert.Equal(0, _control.SelfRepairCount);

        _control.DelaySelfRepairCleanup = false;
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(1, _control.SelfRepairCount);
        Assert.False(_control.SelfRepairClosing);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void LongPauseSuspendsPendingRecommendedGearCheck(bool fromBags)
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.AutoEquipRecommendedGear = true;
        var settings = plan.LoopOptions.Settings(DutyLoopPhase.Before);
        settings.EquipFromBags = fromBags;
        settings.TimeoutSec = 10;
        _control.DelayRecommendedGear = true;
        _duty.StartCycle();
        RunUntil(() => _control.RecommendedGearPending, "gear recommendation");
        _duty.PauseCycle();
        RunSeconds(12f);
        Assert.True(_control.RecommendedGearPaused);
        _duty.ResumeCycle();
        Assert.False(_control.RecommendedGearPaused);
        _control.DelayRecommendedGear = false;
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(1, _control.EquipRecommendedGearCount);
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
        var movement = _provider.GetRequiredService<IMemApiMovement>();
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        // 节点 0 在 12y，本地以 6y/s 移动 1 秒约走 6y，仍在前往节点 0 的路上。
        RunSeconds(1f);

        Assert.Equal(1, plans);
        Assert.Equal(0, _navigation.ActivePlanCount);
        Assert.True(_world.Player.PositionYalms.X > 4f);
        Assert.True(movement.IsOverrideActive);

        _duty.StopCycle();
        Frame();
        Assert.False(movement.IsOverrideActive);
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

    [Theory]
    [InlineData(27960u, 49u)]
    [InlineData(14948u, 1080u)]
    public void OptionalConsumablesUseSimulatedCombatFrame(uint item, uint buff)
    {
        _world.Declare(SimulatedActionSpec.Item(item, recastMs: 5000f, animationLockMs: 600f) with
        {
            AppliedStatuses = [new SimulatedAppliedStatus(buff, 1800000L, Side: SimulatedStatusSide.Self)]
        });
        var options = _configuration.DutyFlow.GetActiveRunPlan().LoopOptions;
        if (item == DutyLoopOptions.BattleManual) options.ManualPhases = DutyLoopPhase.Before;
        else options.PotionPhases = DutyLoopPhase.Before;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Assert.Equal(item, _world.LastActionId);
        Assert.Contains(_routine.Snapshot.LastFrame.Statuses.ToArray(), s => s.StatusId == buff);
    }

    [Theory]
    [InlineData(49248u, 0, 300, 1)]
    [InlineData(4751u, 0, 300, 1)] // 矿泉水
    [InlineData(4751u, 299, 300, 1)]
    [InlineData(4751u, 300, 300, 0)]
    [InlineData(4751u, 900, 300, 0)]
    [InlineData(4751u, 299, 120, 0)]
    public void FoodIsUsedOnceOnlyWhenMissingOrBelowTheRefreshThreshold(
        uint food, int remainingSec, int thresholdSec, int expectedUses)
    {
        _world.Declare(SimulatedActionSpec.Item(food, recastMs: 5_000f, animationLockMs: 600f) with
        {
            AppliedStatuses = [new SimulatedAppliedStatus(48u, 1_800_000L, Side: SimulatedStatusSide.Self)]
        });
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.FoodItemId = food;
        plan.FoodRefreshRemainingSec = thresholdSec;
        _duty.StartCycle();
        if (remainingSec > 0)
        {
            // Equipment 步骤先结束战备，随后轮到 Supplies 步骤的进食判断。
            RunUntil(() => _duty.GetDebugSnapshot().LastPrepStatus.State == DutyPrepState.Completed, "equipment prep");
            RunUntil(() => _duty.GetDebugSnapshot().LastPrepStatus.State == DutyPrepState.MaintainingConsumables, "food prep");
            // 下一帧先推进 50 毫秒再判断进食，让采样时刻正好落在指定的剩余时间。
            _world.ApplyPlayerStatus(48u, remainingSec * 1000L + 50L);
        }
        RunUntil(DutyCycleState.EnteringDuty);

        Assert.Equal(DutyFoodIssue.None, _duty.FoodIssue);
        Assert.Equal(expectedUses, _world.UsedActionCount(food));
        if (expectedUses > 0)
            Assert.Equal(food, _world.LastActionId);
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

    [Fact]
    public void SpecificDutyWithUnsupportedEntryModeFailsFastWithoutQueueing()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        plan.EntryMode = DutyEntryMode.Trust;
        plan.SelectionMode = DutySelectionMode.SpecificDuty;
        plan.TargetTerritoryId = Territory;

        _duty.StartCycle();
        RunSeconds(1f);

        Assert.Equal(DutyCycleState.Error, _duty.CycleState);
        Assert.Contains("Trust", _duty.ErrorDetail);
        Assert.Null(_control.LastQueuedDutySupportConditionId);
    }

    [Fact]
    public void GameDefaultRosterStrategyLeavesTrustSelectionToTheGame()
    {
        var cycle = _provider.GetRequiredService<DutyCycleOrchestrator>();
        var plan = new DutyCyclePlan { EntryMode = DutyEntryMode.Trust, RosterStrategy = DutyRosterStrategy.GameDefault };
        Span<byte> dest = stackalloc byte[3];
        DutyTrustMember[] candidates = [new(1, 70), new(2, 71), new(3, 72)];

        var count = cycle.ResolveTrustRoster(plan, candidates, dest);

        Assert.Equal(0, count);
    }

    [Fact]
    public void PausingInDutyFreezesProgressAndMovementWithoutClearingCatalogOrTimers()
    {
        WriteFlow("""
            { "id": "wait_node", "kind": "Wait", "waitCondition": "ManualSignal", "waitTimeoutSec": 6,
              "position": { "x": 0, "y": 1, "z": 0 } },
            { "id": "after", "kind": "PullAnchor", "position": { "x": 30, "y": 1, "z": 0 } }
            """);
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(2f);
        Assert.Equal(DutyFlowState.WaitingTransition, _duty.GetDebugSnapshot().FlowSnapshot.State);

        _duty.PauseCycle();
        Assert.True(_duty.IsPaused);
        RunSeconds(10f);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.Equal(0, _duty.CurrentNodeIndex);
        Assert.False(_duty.LatestMacroRequest.IsActive);

        // 恢复后时间戳已平移暂停时长，不会立即超时失败。
        _duty.ResumeCycle();
        Assert.False(_duty.IsPaused);
        RunSeconds(1f);
        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.Equal(0, _duty.CurrentNodeIndex);
    }

    [Fact]
    public void OrdinaryResumeHonorsRevokedSpendingBeforeLeavingDuty()
    {
        var options = _configuration.DutyFlow.GetActiveRunPlan().LoopOptions;
        options.ExchangePhases = DutyLoopPhase.After;
        options.ExchangeItemId = 21072;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunUntil(DutyCycleState.RunningDuty);
        _duty.PauseCycle();
        options.ExchangePhases = DutyLoopPhase.None;
        options.KeepSeals = 80000;
        _duty.ResumeCycle();
        var plan = _provider.GetRequiredService<DutyCycleOrchestrator>().Plan;
        Assert.Equal(DutyLoopPhase.None, plan.LoopOptions.ExchangePhases);
        Assert.Equal(80000, plan.LoopOptions.KeepSeals);
        Assert.False(_duty.IsPaused);
    }

    [Fact]
    public void PausingSuppressesCutsceneSkipsEvenWithoutAWorldFrame()
    {
        _configuration.DutyFlow.GetActiveRunPlan().AutoSkipCutscene = true;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunUntil(DutyCycleState.RunningDuty);

        _duty.PauseCycle();
        _control.InCutscene = true;
        ((IFrameworkUpdate)_duty).OnFrameworkUpdate();
        Frame();
        Assert.True(_control.InCutscene);
        Assert.Equal(0, _control.SkipCutsceneCount);

        _duty.ResumeCycle();
        Frame();
        Assert.False(_control.InCutscene);
        Assert.Equal(1, _control.SkipCutsceneCount);
    }

    [Fact]
    public void AbortingInDutyStopsWithoutLeavingDutyAndKeepsTraceBuffer()
    {
        var trace = _provider.GetRequiredService<DutyFlowTraceBuffer>();
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(1f);

        _duty.AbortCycle();

        Assert.Equal(DutyCycleState.Stopped, _duty.CycleState);
        Assert.Equal(0, _control.LeaveDutyCount);
        Assert.True(trace.Count > 0);
    }

    [Fact]
    public void AtomicReloadKeepsPreviousValidDocumentAndExposesMetadata()
    {
        var catalog = new DutyFlowCatalog();
        catalog.LoadFromDirectory(_flows);
        Assert.True(catalog.TryGetByTerritory(Territory, out _));
        Assert.True(catalog.TryGetMetadata(Territory, out var originalMeta));
        Assert.Equal(64, originalMeta.Sha256Hex.Length);

        var filePath = Path.Combine(_flows, "1040.flow.json");
        File.WriteAllText(filePath, "{ invalid json");

        var ok = catalog.TryReloadAtomic(out var reloadResult, keepLastValidOnError: true);

        Assert.False(ok);
        Assert.True(reloadResult.ErrorCount > 0);
        Assert.True(catalog.TryGetByTerritory(Territory, out _));
        Assert.True(catalog.TryGetMetadata(Territory, out var keptMeta));
        Assert.Equal(originalMeta.Sha256Hex, keptMeta.Sha256Hex);
    }

    [Fact]
    public void NearestResumeKeepsDefeatedBossesOnlyUntilLeavingTheDuty()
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
        SetBoss(dead: true, inCombat: false, CombatEntityCategory.Friendly);
        RunUntilNode(1);

        _duty.AbortCycle();
        _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(0f, 1f, 0f) });
        Frame();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out var resume), resume);
        Assert.Equal(1, _duty.CurrentNodeIndex);

        _duty.AbortCycle();
        Outside();
        Frame();
        Inside(started: true);
        Frame();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out var reentry), reentry);
        Assert.Equal(0, _duty.CurrentNodeIndex);
    }

    [Fact]
    public void ReloadAndResumeSupportsOriginalIdNearestAndManualModes()
    {
        WriteFlow("""
            { "id": "start", "kind": "PullAnchor", "position": { "x": 0, "y": 1, "z": 0 } },
            { "id": "boss1", "kind": "BossArena", "primaryBossDataId": 272, "waitForParty": false,
              "position": { "x": 20, "y": 1, "z": 0 } },
            { "id": "mid", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } },
            { "id": "end", "kind": "PullAnchor", "position": { "x": 60, "y": 1, "z": 0 } }
            """);
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(1f);

        _duty.PauseCycle();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.ManualNodeIndex, 2, out _));
        Assert.Equal(2, _duty.CurrentNodeIndex);

        _duty.PauseCycle();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.ByOriginalNodeId, -1, out _));
        Assert.Equal(2, _duty.CurrentNodeIndex);

        _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(58f, 1f, 0f) });
        Frame();
        _duty.PauseCycle();
        Assert.True(_duty.ReloadAndResume(DutyFlowResumeMode.NearestValidNode, -1, out _));
        Assert.Equal(3, _duty.CurrentNodeIndex);
    }

    [Fact]
    public void RecorderSamplesWaypointsValidatesAndWritesFlowJson()
    {
        var recorder = _provider.GetRequiredService<DutyFlowRecorder>();
        var outputDir = Directory.CreateTempSubdirectory("ae4-recorder-").FullName;
        try
        {
            recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
            for (var x = 10f; x <= 90f; x += 10f)
            {
                recorder.UpdateFrame(
                    new DutyFlowWorldState(1041u, true, true, false, false, false, false, 1UL, 50, DutyFlowRoleCategory.Melee, new Vector3(x, 1f + (x * 0.01f), 0f), null),
                    [],
                    isYesNoOpen: false);
            }
            recorder.Stop();

            var save = recorder.ValidateAndSave(outputDir, DutyEntryMode.DutySupport);

            Assert.True(save.Succeeded, save.ErrorMessage);
            Assert.True(File.Exists(save.FilePath));
        }
        finally
        {
            Directory.Delete(outputDir, recursive: true);
        }
    }

    [Fact]
    public void RecorderWritesRawRecordingSamplesAndEvents()
    {
        var recorder = _provider.GetRequiredService<DutyFlowRecorder>();
        var outputDir = Directory.CreateTempSubdirectory("ae4-recording-").FullName;
        try
        {
            recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
            // 200y 连续走廊：离线导入需按最大分段切成多个路点才能通过校验。
            for (var x = 10f; x <= 200f; x += 10f)
            {
                recorder.UpdateFrame(
                    new DutyFlowWorldState(1041u, true, true, false, false, false, false, 1UL, 50, DutyFlowRoleCategory.Melee, new Vector3(x, 1f, 0f), null),
                    [],
                    isYesNoOpen: false);
            }
            recorder.MarkManualNode(DutyFlowNodeKind.PullAnchor, new Vector3(205f, 1f, 0f), label: "manual");
            recorder.RecordInteraction(123UL, 456u, DutyInteractableKind.Door, new Vector3(210f, 1f, 0f), requiresYesNo: true);
            recorder.Stop();

            var save = recorder.ValidateAndSaveRecording(outputDir, DutyEntryMode.DutySupport);

            Assert.True(save.Succeeded, save.ErrorMessage);
            Assert.True(File.Exists(save.FilePath));
            var recording = JsonSerializer.Deserialize(
                File.ReadAllText(save.FilePath),
                DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
            Assert.NotNull(recording);
            Assert.NotEmpty(recording.Samples);
            Assert.Contains(recording.Events, e => e.Kind == DutyFlowRecordingEventKind.ManualMark);
            Assert.Contains(recording.Events, e => e.Kind == DutyFlowRecordingEventKind.InteractObject);

            // 端到端：录制器保存的原始文件经离线导入器生成可通过校验的流程。
            var imported = new DutyFlowRecordingImporter().Import(File.ReadAllText(save.FilePath));
            Assert.True(imported.Report.Validation.IsValid,
                string.Join("; ", imported.Report.Validation.Issues.Select(i => $"{i.Code} {i.NodeId}: {i.Message}")));
            Assert.True(imported.Report.RouteNodes >= 3);
            Assert.Equal(1, imported.Report.Interactables);
            Assert.Equal(1, imported.Report.ManualMarks);
            var door = Assert.Single(imported.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Interactable);
            Assert.Equal(456u, door.DataId);
            Assert.True(door.RequiresYesNo);
        }
        finally
        {
            Directory.Delete(outputDir, recursive: true);
        }
    }

    [Fact]
    public void RecorderSkipsIdenticalStationarySamplesButKeepsStateChanges()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
        for (var i = 0; i < 5; i++)
        {
            clock.ElapsedMs += 1500;
            recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(0f, 1f, 0f), inCombat: false), [], isYesNoOpen: false);
        }
        clock.ElapsedMs += 1500;
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(0f, 1f, 0f), inCombat: true), [], isYesNoOpen: false);
        clock.ElapsedMs += 1500;
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(1f, 1f, 0f), inCombat: true), [], isYesNoOpen: false);
        recorder.Stop();

        var samples = recorder.BuildRecording(DutyEntryMode.DutySupport).Samples;

        // 起点与进战状态断点保留；静止重复采样以及进战后的移动采样均不追加。
        Assert.Equal(2, samples.Count);
        Assert.False(samples[0].InCombat);
        Assert.True(samples[1].InCombat);
        Assert.Equal(0f, samples[1].Position.X);
    }

    private sealed class ManualClock : AEAssist4.Framework.Services.IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1000;
    }

    [Fact]
    public void RecorderDoesNotBackfillLateYesNoBeyondInteractionWindow()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
        recorder.RecordInteraction(321UL, 654u, DutyInteractableKind.Door, new Vector3(2f, 1f, 0f), requiresYesNo: false);
        clock.ElapsedMs += 15_000;
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(2f, 1f, 0f), inCombat: false), [], isYesNoOpen: true);
        recorder.Stop();

        var interaction = Assert.Single(
            recorder.BuildRecording(DutyEntryMode.DutySupport).Events,
            e => e.Kind == DutyFlowRecordingEventKind.InteractObject);

        Assert.False(interaction.RequiresYesNo);
    }

    [Fact]
    public void RecorderBackfillsShortcutLandingAndLateYesNoIntoRawEvent()
    {
        var recorder = _provider.GetRequiredService<DutyFlowRecorder>();
        var outputDir = Directory.CreateTempSubdirectory("ae4-recording-").FullName;
        try
        {
            recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
            recorder.RecordInteraction(321UL, 654u, DutyInteractableKind.Shortcut, new Vector3(2f, 1f, 0f), requiresYesNo: false);
            recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(2f, 1f, 0f), inCombat: false), [], isYesNoOpen: true);
            recorder.UpdateFrame(RecorderWorld(1042u, new Vector3(60f, 4f, 0f), inCombat: false), [], isYesNoOpen: false);
            recorder.Stop();

            var save = recorder.ValidateAndSaveRecording(outputDir, DutyEntryMode.DutySupport);

            Assert.True(save.Succeeded, save.ErrorMessage);
            var recording = JsonSerializer.Deserialize(
                File.ReadAllText(save.FilePath),
                DutyFlowJsonContext.Default.DutyFlowRecordingDocument);
            Assert.NotNull(recording);
            var shortcut = Assert.Single(recording.Events, e => e.Kind == DutyFlowRecordingEventKind.InteractObject);
            Assert.Equal(new DutyFlowVector3(60f, 4f, 0f), shortcut.Destination);
            Assert.Equal(1042u, shortcut.DestinationTerritoryId);
            Assert.True(shortcut.RequiresYesNo);
        }
        finally
        {
            Directory.Delete(outputDir, recursive: true);
        }
    }

    [Fact]
    public void RecorderForcesRawSamplesOnCombatChangeAndStop()
    {
        var recorder = _provider.GetRequiredService<DutyFlowRecorder>();
        recorder.Start(1041u, 7u, "rec_test", "Recorded Test", 50, new Vector3(0f, 1f, 0f));
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(0f, 1f, 0f), inCombat: true), [], isYesNoOpen: false);
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(0.5f, 1f, 0f), inCombat: true), [], isYesNoOpen: false);
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(2f, 1f, 0f), inCombat: false), [], isYesNoOpen: false);
        recorder.UpdateFrame(RecorderWorld(1041u, new Vector3(4f, 1f, 0f), inCombat: false), [], isYesNoOpen: false);
        recorder.Stop();

        var samples = recorder.BuildRecording(DutyEntryMode.DutySupport).Samples;

        // 起点 -> 进战断点（跳过战中 0.5f）-> 脱战重锚 2f -> Stop 强制补采脱战终点 4f。
        Assert.Equal(4, samples.Count);
        Assert.False(samples[0].InCombat);
        Assert.True(samples[1].InCombat);
        Assert.False(samples[2].InCombat);
        Assert.Equal(2f, samples[2].Position.X);
        Assert.False(samples[3].InCombat);
        Assert.Equal(4f, samples[3].Position.X);
    }

    [Fact]
    public void RecorderStampsCurrentTerritoryOnEventsAfterZoneTransition()
    {
        var clock = new ManualClock();
        var recorder = new DutyFlowRecorder(clock);
        recorder.Start(1041u, 7u, "rec_zone", "Zone Transition Test", 50, new Vector3(0f, 1f, 0f));
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(RecorderWorld(1042u, new Vector3(10f, 2f, 0f), inCombat: false), [], isYesNoOpen: false);
        clock.ElapsedMs += 500;
        recorder.RecordInteraction(900UL, 777u, DutyInteractableKind.Shortcut, new Vector3(10f, 2f, 0f), requiresYesNo: false);
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(RecorderWorld(1042u, new Vector3(10.2f, 2f, 0f), inCombat: false), [], isYesNoOpen: false);
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(RecorderWorld(1042u, new Vector3(50f, 3f, 0f), inCombat: false), [], isYesNoOpen: false);
        clock.ElapsedMs += 500;
        recorder.UpdateFrame(RecorderWorld(1042u, new Vector3(60f, 3f, 0f), inCombat: false), [], isYesNoOpen: false);
        recorder.Stop();

        var recording = recorder.BuildRecording(DutyEntryMode.DutySupport);
        var shortcutEvent = Assert.Single(recording.Events, e => e.Kind == DutyFlowRecordingEventKind.InteractObject);
        Assert.Equal(1042u, shortcutEvent.TerritoryId);
        Assert.Equal(new DutyFlowVector3(50f, 3f, 0f), shortcutEvent.Destination);

        var imported = new DutyFlowRecordingImporter().Import(recording);
        Assert.True(imported.Report.Validation.IsValid,
            string.Join("; ", imported.Report.Validation.Issues.Select(i => $"{i.Code} {i.NodeId}: {i.Message}")));
        var shortcutNode = Assert.Single(imported.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Shortcut);
        Assert.Equal(new DutyFlowVector3(50f, 3f, 0f), shortcutNode.ExpectedDestination);
        Assert.Single(imported.Document.Nodes, n => n.Kind == DutyFlowNodeKind.Transition);
    }

    private static DutyFlowWorldState RecorderWorld(uint territoryId, Vector3 position, bool inCombat) =>
        new(territoryId, true, true, false, inCombat, false, false, 1UL, 50, DutyFlowRoleCategory.Melee, position, null);

    [Fact]
    public void DebugStateProviderProjectsDutyFlowSectionWithBoundedTrace()
    {
        var trace = _provider.GetRequiredService<DutyFlowTraceBuffer>();
        for (var i = 0; i < 40; i++)
            trace.Push(i, DutyCycleState.RunningDuty, DutyFlowState.RunningNode, i, $"n{i}", DutyFlowNodeKind.PullAnchor, DutyFlowTraceEventKind.Node, "step");

        var provider = _provider.GetServices<IDebugStateProvider>()
            .Single(p => p.Sections.Any(s => s.Name == DutyFlowDebugStateProvider.SectionName));
        var target = new JsonObject();
        var limits = DebugProjectionLimits.Default;

        var ok = provider.Project(DutyFlowDebugStateProvider.SectionName, target, limits);

        Assert.True(ok);
        Assert.NotNull(target["cycle"]);
        Assert.NotNull(target["engine"]);
        Assert.NotNull(target["watchdog"]);
        Assert.NotNull(target["movement"]);
        var traceArr = Assert.IsType<JsonArray>(target["trace"]);
        Assert.Equal(limits.MaxCollectionItems, traceArr.Count);
        Assert.True(target["traceTruncated"]?.GetValue<bool>());
    }

    [Fact]
    public void EngineNotifiesOnNodeChangedAcrossConsecutiveRunningNodes()
    {
        var notified = new List<(int Index, string Id, DutyFlowState State)>();
        var port = new RecordingFlowPort((i, id, _, st) => notified.Add((i, id, st)));
        var engine = new DutyFlowEngine(port);
        var doc = new DutyFlowDocument
        {
            TerritoryId = 1040u,
            ContentFinderConditionId = 6u,
            DutyKey = "notify_test",
            Nodes =
            [
                new DutyFlowNode { Id = "n0", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(0f, 1f, 0f) },
                new DutyFlowNode { Id = "n1", Kind = DutyFlowNodeKind.PullAnchor, Position = new DutyFlowVector3(10f, 1.5f, 0f) }
            ]
        };

        var valid = engine.Start(doc, DutyFlowRoleCategory.Melee, new Vector3(0f, 1f, 0f), 0f);
        Assert.True(valid.IsValid);
        engine.Tick(new DutyFlowContext
        {
            NowSec = 0.1f,
            TerritoryId = 1040u,
            InDuty = true,
            IsDutyStarted = true,
            PlayerPosition = new Vector3(0f, 1f, 0f)
        });

        Assert.Contains(notified, n => n.Index == 0 && n.Id == "n0" && n.State == DutyFlowState.RunningNode);
        Assert.Contains(notified, n => n.Index == 1 && n.Id == "n1" && n.State == DutyFlowState.RunningNode);
    }

    private sealed class RecordingFlowPort(Action<int, string, DutyFlowNodeKind, DutyFlowState> onNodeChanged) : IDutyFlowPort
    {
        public DutyFlowCapabilities Capabilities => DutyFlowCapabilities.None;
        public DutyFlowPortResult TryInteract(ulong gameObjectId, uint dataId, DutyInteractableKind kind) => DutyFlowPortResult.Failed();
        public DutyFlowPortResult TryConfirmSelectYesNo(bool accept) => DutyFlowPortResult.Failed();
        public DutyFlowPortResult TryUseReturn() => DutyFlowPortResult.Failed();
        public DutyFlowPortResult TryConfirmRevive() => DutyFlowPortResult.Failed();
        public void SetCombatActive(bool active, bool suspendAutoTarget) { }
        public DutyFlowPortResult TryLeaveDuty(bool forced) => DutyFlowPortResult.Failed();
        public void OnNodeChanged(int nodeIndex, string nodeId, DutyFlowNodeKind kind, DutyFlowState state) => onNodeChanged(nodeIndex, nodeId, kind, state);
    }

    public void Dispose()
    {
        _provider.Dispose();
        _host.Dispose();
        Directory.Delete(_flows, recursive: true);
    }

    private static PartyMemberSnapshot Member(byte slot, ulong id, Vector3 position) =>
        new(slot, id, null, 90, 100, 100, 10_000, 10_000, false) { PositionYalms = position };

    [Fact]
    public void StartingAlreadyInDutyOnLowerFloorAttachesToMatchingFloorNode()
    {
        WriteFlow("""
            { "id": "floor1_start", "kind": "PullAnchor", "position": { "x": 0, "y": 300, "z": 0 } },
            { "id": "warp_down", "kind": "Transition", "position": { "x": 30, "y": 300, "z": 0 },
              "expectedDestination": { "x": 0, "y": -120, "z": 0 } },
            { "id": "floor2_anchor", "kind": "PullAnchor", "position": { "x": 0, "y": -120, "z": 0 } },
            { "id": "floor2_boss", "kind": "BossArena", "position": { "x": 20, "y": -120, "z": 0 }, "primaryBossDataId": 272 }
            """);
        _world.SetPlayer(_world.Player with { PositionYalms = new Vector3(2f, -120f, 0f) });
        Inside(started: true);
        _duty.StartCycle();
        Frame();

        Assert.Equal(DutyCycleState.RunningDuty, _duty.CycleState);
        Assert.Equal(2, _duty.CurrentNodeIndex);
    }

    [Fact]
    public void RepeatedNavexFailureLogsTraceErrorAndProjectsDebugTelemetry()
    {
        _navigation.IsAvailable = true;
        _navigation.IsGroundReady = true;
        _navigation.CustomPathPlanner = (_, _) => null;
        _duty.StartCycle();
        RunUntil(DutyCycleState.EnteringDuty);
        Inside(started: true);
        RunSeconds(2.5f);

        var trace = _provider.GetRequiredService<DutyFlowTraceBuffer>();
        var entries = new DutyFlowTraceEntry[DutyFlowTraceBuffer.Capacity];
        var count = trace.CopyRecent(entries, entries.Length);
        var hasNavError = false;
        for (var i = 0; i < count; i++)
        {
            if (entries[i].EventKind == DutyFlowTraceEventKind.Error
                && entries[i].Detail.Contains("Navex path failed", StringComparison.Ordinal))
            {
                hasNavError = true;
                break;
            }
        }

        Assert.True(hasNavError);

        var debugProvider = _provider.GetServices<IDebugStateProvider>()
            .Single(p => p.Sections.Any(s => s.Name == DutyFlowDebugStateProvider.SectionName));
        var node = new JsonObject();
        Assert.True(debugProvider.Project(DutyFlowDebugStateProvider.SectionName, node, DebugProjectionLimits.Default));
        var movement = node["movement"]!.AsObject();
        Assert.True(movement["navexAvailable"]!.GetValue<bool>());
        Assert.True(movement["isGroundReady"]!.GetValue<bool>());
        Assert.True(movement["consecutiveFailures"]!.GetValue<int>() >= 2);
        Assert.Equal(-1, movement["lastPathStatus"]!.GetValue<int>());
    }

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
