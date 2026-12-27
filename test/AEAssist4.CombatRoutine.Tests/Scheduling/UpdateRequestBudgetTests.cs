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
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using IMemApiAction = AEAssist4.Framework.MemApi.IMemApiAction;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// B05 共享请求配额与更新边界行为测试：
/// 同一 Update 至多一次游戏动作请求（P5 战斗执行 / 暂停直发 / P10 流程冲突）、
/// 暂停机关技与疾跑的明确选择、拒绝/异常不返还配额、重入不开启新配额、
/// 同毫秒连续 Update 独立配额、跳帧/暂停转恢复与失败后下一次恢复。
/// </summary>
public sealed class UpdateRequestBudgetTests : IDisposable
{
    private const uint Territory = 1040u;
    private const uint BossDataId = 272u;
    private const ulong BossObjectId = 900UL;
    private const uint InstantGcdId = 2240u;
    private const uint MechanicActionId = 29732u;
    private const uint ConsumableItemId = 12345u;

    private readonly string _rootDir = Directory.CreateTempSubdirectory("ae4-b05-budget-").FullName;
    private readonly List<ServiceProvider> _providers = [];
    private readonly List<MockDalamudHost> _hosts = [];

    public void Dispose()
    {
        for (var i = 0; i < _providers.Count; i++)
            _providers[i].Dispose();
        for (var i = 0; i < _hosts.Count; i++)
            _hosts[i].Dispose();
        if (Directory.Exists(_rootDir))
            Directory.Delete(_rootDir, recursive: true);
    }

    // ─────────────────────────── 暂停直发明确选择 ───────────────────────────

    [Theory]
    [InlineData(false, 3_000L, 3_000L, MechanicActionId)] // 同硬截止：优先机关技
    [InlineData(true, 3_000L, 3_000L, MechanicActionId)]
    [InlineData(true, 2_000L, 3_000L, AEAssist4.Jobs.SharedCombatFacts.SprintActionId)] // 疾跑更早
    [InlineData(false, 2_000L, 3_000L, AEAssist4.Jobs.SharedCombatFacts.SprintActionId)]
    [InlineData(true, 3_000L, 2_000L, MechanicActionId)] // 机关技更早
    [InlineData(false, 3_000L, 2_000L, MechanicActionId)]
    public void PausedSprintAndMechanic_BothOrders_PickEarlierDeadlineAndMechanicOnTie(
        bool sprintFirst,
        long sprintDeadlineMs,
        long mechanicDeadlineMs,
        uint expectedActionId)
    {
        var used = new List<uint>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, used),
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        var service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000L;

        var sprint = PausedSprint(deadlineMs: sprintDeadlineMs);
        var mechanic = PausedMechanic(deadlineMs: mechanicDeadlineMs);
        bool sprintResult, mechanicResult;
        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            Assert.True(service.RequestMechanicActionScheduled(in mechanic).Succeeded);
            if (sprintFirst)
            {
                sprintResult = service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false);
                mechanicResult = service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false);
            }
            else
            {
                mechanicResult = service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false);
                sprintResult = service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false);
            }

            Assert.Equal(1, update.Scope!.ActionRequestAttempts);
            Assert.Equal(
                expectedActionId == MechanicActionId ? PausedDirectKind.Mechanic : PausedDirectKind.Sprint,
                update.Scope.PausedDirectChoice);
        }

        Assert.Equal([expectedActionId], used);
        Assert.Equal(expectedActionId == MechanicActionId, mechanicResult);
        Assert.Equal(expectedActionId == AEAssist4.Jobs.SharedCombatFacts.SprintActionId, sprintResult);
        Assert.Empty(service.Snapshot.Attempts);
    }

    [Theory]
    [InlineData(false)] // 游戏拒绝
    [InlineData(true)] // 游戏请求抛异常
    public void PausedChosenRequestRejectedOrThrowing_NeverAllowsSecondRequest(bool throws)
    {
        var used = new List<uint>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.TryUseAction) => RecordUseOrThrow((uint)args![0]!, used, throws),
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        var service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000L;

        var sprint = PausedSprint(deadlineMs: 3_000L);
        var mechanic = PausedMechanic(deadlineMs: 3_000L);
        using (FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            Assert.True(service.RequestMechanicActionScheduled(in mechanic).Succeeded);

            var mechanicThrew = false;
            bool mechanicResult = false;
            try
            {
                mechanicResult = service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false);
            }
            catch (InvalidOperationException)
            {
                mechanicThrew = true;
            }

            // 无论机关技被拒还是抛错，本次 Update 都不再允许疾跑补发；配额在原生调用前已占用。
            Assert.False(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.Equal(throws, mechanicThrew);
            Assert.False(mechanicResult);
        }

        Assert.Equal([MechanicActionId], used);
        Assert.Empty(service.Snapshot.Attempts);
    }

    [Fact]
    public void PausedEarlierSprintRejected_MechanicStillNotRequestedInSameUpdate()
    {
        var used = new List<uint>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, used),
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        var service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000L;

        var sprint = PausedSprint(deadlineMs: 2_000L);
        var mechanic = PausedMechanic(deadlineMs: 3_000L);
        using (FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            Assert.True(service.RequestMechanicActionScheduled(in mechanic).Succeeded);
            Assert.True(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.False(service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false));
        }

        Assert.Equal([AEAssist4.Jobs.SharedCombatFacts.SprintActionId], used);
    }

    // ─────────────────────────── 拒绝/异常不返还配额、重入、同毫秒 ───────────────────────────

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RejectedOrThrowingRequestKeepsQuotaConsumed_NextUpdateRecovers(bool throws)
    {
        var used = new List<uint>();
        var reject = true;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.TryUseAction) => reject ? RecordUseOrThrow((uint)args![0]!, used, throws) : RecordUse((uint)args![0]!, used),
            nameof(IMemApiAction.IsActionOffCooldown) => true,
            nameof(IMemApiAction.GetCooldownMs) => 0f,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        var service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000L;
        var sprint = PausedSprint(deadlineMs: 3_000L);

        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            try
            {
                Assert.False(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            }
            catch (InvalidOperationException)
            {
                Assert.True(throws);
            }

            // 原生调用已尝试（拒绝/异常）：配额不返还，同一次 Update 内其他来源不能补发。
            Assert.True(update.Scope!.ActionRequestAttempted);
            Assert.Equal(ActionRequestSource.CombatPausedDirect, update.Scope.LastActionRequestSource);
            Assert.False(FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.Combat));
            Assert.Single(used);
        }

        // 下一次 Update 获得全新配额与序号，按新帧重新决定并可恢复。
        reject = false;
        using (var next = FrameworkUpdateScope.EnterPipeline())
        {
            var firstSequence = next.Sequence;
            Assert.True(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.Equal(firstSequence, next.Scope!.Sequence);
            Assert.Equal(2, used.Count);
        }
    }

    [Fact]
    public void ReentrantCallInsideNativeRequest_DoesNotOpenNewQuotaOrSecondRequest()
    {
        var used = new List<uint>();
        CombatRoutineService? service = null;
        var sprint = PausedSprint(deadlineMs: 3_000L);
        var reentrantSprintResult = true;
        var reentrantMechanicResult = true;
        var nestedPipelineEntered = true;
        var nestedSequence = -1L;
        var outerSequence = -1L;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.TryUseAction))
            {
                used.Add((uint)args![0]!);
                // 回调重入：不允许开启新配额，也不允许同帧再发一次。
                outerSequence = FrameworkUpdateScope.Current?.Sequence ?? -1L;
                nestedPipelineEntered = FrameworkUpdateScope.TryEnterPipeline(out _);
                nestedSequence = FrameworkUpdateScope.Current?.Sequence ?? -1L;
                reentrantSprintResult = service!.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false);
                var mechanic = PausedMechanic(deadlineMs: 3_000L);
                reentrantMechanicResult = service.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false);
                return new ActionUseResult(true, ActionUseFailureKind.None, null);
            }
            return method.Name switch
            {
                nameof(IMemApiAction.IsActionOffCooldown) => true,
                nameof(IMemApiAction.GetCooldownMs) => 0f,
                _ => DispatchProxyStub.Default(method.ReturnType),
            };
        });
        using var fixture = new CombatRoutineServiceFixture(dataId: 100, action: actions);
        service = fixture.Service;
        service.IsPaused = true;
        fixture.NowMs = 1_000L;

        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            Assert.True(service.RequestSprintScheduled(in sprint).Succeeded);
            Assert.True(service.TryExecutePausedSprintDirect(in sprint, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.Equal(update.Sequence, outerSequence);
            Assert.False(nestedPipelineEntered);
            Assert.Equal(update.Sequence, nestedSequence);
            Assert.False(reentrantSprintResult);
            Assert.False(reentrantMechanicResult);
            Assert.Equal(1, update.Scope!.ActionRequestAttempts);
        }

        Assert.Single(used);
    }

    [Fact]
    public void SameSampledMillisecondConsecutiveUpdates_GetIndependentSequenceAndQuota()
    {
        var scheduler = new CombatScheduler();
        var host = new Host { Accept = false };
        var rotation = new TestRotation(Intent(10));

        long firstSequence;
        long firstInnerSequence;
        using (FrameworkUpdateScope.EnterPipeline())
        {
            firstSequence = FrameworkUpdateScope.Current!.Sequence;
            firstInnerSequence = 0;
            WithFrame(frame =>
            {
                firstInnerSequence = FrameworkUpdateScope.Current!.Sequence;
                scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false);
            }, nowMs: 100);
        }

        Assert.Equal(ContractErrorCode.RequestNotAccepted, scheduler.LastResult.ErrorCode);
        Assert.Equal(1, host.Requests);
        Assert.Empty(scheduler.Attempts);

        // 第二次 Update 采样毫秒相同（100），但序号与配额必须独立：第一轮被拒不补发，第二轮按新窗口重新决定。
        long secondSequence;
        long secondInnerSequence;
        using (FrameworkUpdateScope.EnterPipeline())
        {
            secondSequence = FrameworkUpdateScope.Current!.Sequence;
            secondInnerSequence = 0;
            host.Accept = true;
            WithFrame(frame =>
            {
                secondInnerSequence = FrameworkUpdateScope.Current!.Sequence;
                scheduler.ExecuteFrame(frame, State(100), host, rotation, true, false);
            }, nowMs: 100);
        }

        Assert.Equal(firstSequence, firstInnerSequence);
        Assert.Equal(secondSequence, secondInnerSequence);
        Assert.True(secondSequence > firstSequence);
        Assert.Equal(2, host.Requests);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(ContractErrorCode.None, scheduler.LastResult.ErrorCode);
        Assert.False(FrameworkUpdateScope.IsActive);
    }

    [Fact]
    public void PausedUpdateConsumesNoQuota_ResumeInNextUpdateSubmitsNormally()
    {
        var scheduler = new CombatScheduler();
        var host = new Host();
        var rotation = new TestRotation(Intent(10));
        var firstSequence = 0L;
        var secondSequence = 0L;

        using (var pausedUpdate = FrameworkUpdateScope.EnterPipeline())
        {
            firstSequence = pausedUpdate.Sequence;
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, paused: true));
            Assert.Equal(0, host.Requests);
            Assert.False(pausedUpdate.Scope!.ActionRequestAttempted);
        }

        using (var resumedUpdate = FrameworkUpdateScope.EnterPipeline())
        {
            secondSequence = resumedUpdate.Sequence;
            WithFrame(frame => scheduler.ExecuteFrame(frame, State(100), host, rotation, true, paused: false));
            Assert.Equal(1, host.Requests);
            Assert.True(resumedUpdate.Scope!.ActionRequestAttempted);
        }

        Assert.True(secondSequence > firstSequence);
        Assert.Single(scheduler.Attempts);
    }

    // ─────────────────────────── P5/P10 同帧共享配额（真实 DI 装配） ───────────────────────────

    [Fact]
    public void P5AttemptedAction_ThenP10ConsumableWaits_AndNextUpdateWithoutP5RequestSucceeds()
    {
        var world = new SimulatedCombatWorld();
        var nativeRequests = new List<(uint ActionId, NativeActionKind Kind)>();
        var actionProxy = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.TryUseAction))
            {
                var id = (uint)args![0]!;
                var kind = (NativeActionKind)args[1]!;
                nativeRequests.Add((id, kind));
                return method.Invoke(world, args);
            }
            return method.Invoke(world, args);
        });
        var provider = BuildProvider(world, out var config, services => services.AddSingleton<IMemApiAction>(actionProxy));
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        var prepPort = provider.GetRequiredService<IDutyPrepPort>();

        SetupInDuty(world, JobId.BlackMage, JobRole.MagicDps, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(5f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        world.Declare(SimulatedActionSpec.Item(ConsumableItemId, SimulatedActionKind.Item));
        InstallHostileRotation(routine, new ActionCatalogKey("b05.attack"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage);

        using (var update = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.Contains(nativeRequests, r => r.ActionId == InstantGcdId && r.Kind == NativeActionKind.Action);
            Assert.Equal(ActionRequestSource.Combat, update.Scope!.LastActionRequestSource);
            var countAfterP5 = nativeRequests.Count;

            // P10 在 P5 已尝试请求后遇见消耗品：等待下次复核，不重复发第二次，也不假报消耗成功。
            var blocked = prepPort.TryUseConsumable(ConsumableItemId, world.Player.ObjectId);
            Assert.Equal(DutyFlowPortStatus.Waiting, blocked.Status);
            Assert.Equal("ConsumableBusy", blocked.Reason);
            Assert.Equal(countAfterP5, nativeRequests.Count);
            Assert.DoesNotContain(nativeRequests, r => r.ActionId == ConsumableItemId);
        }

        // 下一次 Update 中 P5 不发请求（停止输出）：P10 流程不被阻塞，正常提交道具请求。
        routine.IsStopped = true;
        world.Advance(1_000);
        using (var next = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.False(next.Scope!.ActionRequestAttempted);
            var consumed = prepPort.TryUseConsumable(ConsumableItemId, world.Player.ObjectId);
            Assert.Equal(DutyFlowPortStatus.Succeeded, consumed.Status);
            Assert.Contains(nativeRequests, r => r.ActionId == ConsumableItemId && r.Kind == NativeActionKind.Item);
            Assert.True(next.Scope.ActionRequestAttempted);
            Assert.Equal(ActionRequestSource.DutyFlowConsumable, next.Scope.LastActionRequestSource);
        }
    }

    [Fact]
    public void FrameSkipConsumesNoQuota_AndNextSuccessfulUpdateRecoversCombatRequest()
    {
        var world = new SimulatedCombatWorld();
        var nativeRequests = new List<uint>();
        var actionProxy = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.TryUseAction))
            {
                nativeRequests.Add((uint)args![0]!);
                return method.Invoke(world, args);
            }
            return method.Invoke(world, args);
        });
        var provider = BuildProvider(world, out var config, services => services.AddSingleton<IMemApiAction>(actionProxy));
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();

        SetupInDuty(world, JobId.BlackMage, JobRole.MagicDps, inCombat: true, started: true, pos: Vector3.Zero);
        world.SetEntities([
            new SimEntity(MakeHostile(BossObjectId, new Vector3(5f, 0f, 0f), inCombat: true, dataId: BossDataId, isBoss: true), "Boss")
        ]);
        world.SetCurrentTarget(BossObjectId);
        world.Declare(SimulatedActionSpec.Gcd(InstantGcdId, rangeYalms: 25f));
        InstallHostileRotation(routine, new ActionCatalogKey("b05.skip"), InstantGcdId, ContractActionKind.Gcd, JobId.BlackMage);

        // 跳帧：采样源不可用，P5 发布失败，本次不消耗动作请求配额。
        world.SetSourceLoss(true);
        using (var skipped = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.False(skipped.Scope!.ActionRequestAttempted);
            Assert.Empty(nativeRequests);
            Assert.False(skipped.Scope.TryGetCombatMovement(out _));
        }

        // 下一次 Update 恢复采样：按新帧重新决定并成功提交。
        world.SetSourceLoss(false);
        using (var recovered = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.True(recovered.Scope!.ActionRequestAttempted);
            Assert.Contains(InstantGcdId, nativeRequests);
            Assert.True(recovered.Scope.TryGetCombatMovement(out _));
        }
    }

    [Fact]
    public void P5AttemptedRequest_ThenP10MacroSprintWaits_AndNextUpdateSprintFires()
    {
        Directory.CreateDirectory(Path.Combine(_rootDir, "flows"));
        File.WriteAllText(Path.Combine(_rootDir, "flows", "1208.flow.json"), """
            {
              "schemaVersion": 1, "territoryId": 1208, "contentFinderConditionId": 825, "dutyKey": "b05_sprint",
              "minLevel": 99, "partySize": 4,
              "nodes": [
                { "id": "far_pull", "kind": "PullAnchor", "position": { "x": 40, "y": 1, "z": 0 } }
              ]
            }
            """);

        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Ogcd(SharedCombatFacts.SprintActionId, recastMs: 60_000f, animationLockMs: 600f));
        world.Declare(SimulatedActionSpec.Ogcd(MechanicActionId, recastMs: 0f, animationLockMs: 0f));
        var provider = BuildProvider(world, out var config);
        config.CombatRoutine.IsEnabled = true;
        config.Mechanics.Enabled = false;

        var routine = provider.GetRequiredService<CombatRoutineService>();
        var duty = provider.GetRequiredService<DutyFlowService>();
        var hotkeys = provider.GetRequiredService<CombatRoutineHotkeys>();
        var dispatcher = provider.GetRequiredService<IBindingDispatcher>();
        var actions = provider.GetRequiredService<IMemApiAction>();

        world.SetHeader(1208u, 1);
        world.SetPlayer(world.Player with { Job = JobId.Warrior, Role = JobRole.Tank, PositionYalms = new Vector3(0f, 1f, 0f) });
        world.SetEncounter(default(EncounterSnapshot) with
        {
            TerritoryId = 1208u,
            DutyState = DutyState.InProgress,
            IsDutyStarted = true,
            InCombat = false
        });
        duty.StartCycle();

        var mechanic = new MechanicActionScheduleRequest(
            ActionId: MechanicActionId,
            DutyActionSlot: 0,
            EarliestMs: 0L,
            PonrMs: 0L,
            DeadlineMs: 100_000L,
            Priority: SprintSchedulePriority.MandatoryHard);

        var sawSprintRequest = false;
        for (var i = 0; i < 6 && !sawSprintRequest; i++)
        {
            world.Advance(100);
            using var update = FrameworkUpdateScope.EnterPipeline();
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.False(update.Scope!.ActionRequestAttempted);

            // P5 暂停/无 ACR 直发在本次 Update 先占用了唯一请求配额。
            Assert.True(routine.TryExecutePausedMechanicActionDirect(in mechanic, actionsSuppressed: false, imminentSpecialBlocksAction: false));
            Assert.Equal(ActionRequestSource.CombatPausedDirect, update.Scope.LastActionRequestSource);

            duty.OnFrameworkUpdate();
            // P10 冲突的宏观疾跑等待下次复核：不重复发第二发，也不进入疾跑冷却。
            Assert.Equal(0f, actions.GetCooldownMs(SharedCombatFacts.SprintActionId));
            sawSprintRequest = duty.LatestRequestSprint;
        }
        Assert.True(sawSprintRequest, "DutyFlow never requested sprint.");

        // 下一次 Update 中 P5 未尝试请求：P10 流程不阻塞，宏观疾跑正常提交。
        world.Advance(100);
        using (var next = FrameworkUpdateScope.EnterPipeline())
        {
            routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);
            Assert.False(next.Scope!.ActionRequestAttempted);
            duty.OnFrameworkUpdate();
            Assert.True(next.Scope.ActionRequestAttempted);
            Assert.Equal(ActionRequestSource.DutyFlowSprint, next.Scope.LastActionRequestSource);
            Assert.True(actions.GetCooldownMs(SharedCombatFacts.SprintActionId) > 0f);
        }
    }

    // ─────────────────────────── 辅助 ───────────────────────────

    private static SprintScheduleRequest PausedSprint(long deadlineMs) => new(
        EarliestMs: 1_000L,
        PonrMs: 1_000L,
        DeadlineMs: deadlineMs,
        Priority: SprintSchedulePriority.MandatoryHard,
        Source: "mechanics.sprint");

    private static MechanicActionScheduleRequest PausedMechanic(long deadlineMs) => new(
        ActionId: MechanicActionId,
        DutyActionSlot: 0,
        EarliestMs: 1_000L,
        PonrMs: 1_000L,
        DeadlineMs: deadlineMs,
        Priority: SprintSchedulePriority.MandatoryHard);

    private static ActionUseResult RecordUse(uint actionId, List<uint> used)
    {
        used.Add(actionId);
        return ActionUseResult.Success;
    }

    private static ActionUseResult RecordUseOrThrow(uint actionId, List<uint> used, bool throws)
    {
        used.Add(actionId);
        if (throws)
            throw new InvalidOperationException("native request fault");
        return ActionUseResult.Fail(ActionUseFailureKind.UseActionFailed, "rejected");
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
        config.DutyFlow.CustomFlowsDirectory = Path.Combine(_rootDir, "flows");
        config.Mechanics.CustomDutiesDirectory = _rootDir;
        Directory.CreateDirectory(config.DutyFlow.CustomFlowsDirectory);
        services.AddSingleton(config);
        configureServices?.Invoke(services);
        var provider = services.BuildServiceProvider();
        _providers.Add(provider);
        return provider;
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
        bool isBoss = false) =>
        new(id, dataId, CombatEntityCategory.Hostile, pos, 1f, 0f, null, false, null, null,
            true, true, false, inCombat, 100_000, 100_000, null, null, null)
        {
            ObjectKind = EntityObjectKind.BattleNpc,
            IsBoss = isBoss
        };

    private static void InstallHostileRotation(
        CombatRoutineService service,
        ActionCatalogKey key,
        uint actionId,
        ContractActionKind kind,
        JobId job)
    {
        var sessionKey = PackageSessionKey.Create($"b05-{key.Value}");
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
            new RotationIdentity(new PackageId("b05.pkg"), new RotationId("b05.rot")),
            "b05-rot",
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
            new LoadedRotation("b05", "b05.dll", proxy, ui, metadata.Identity, sessionKey));
    }
}
