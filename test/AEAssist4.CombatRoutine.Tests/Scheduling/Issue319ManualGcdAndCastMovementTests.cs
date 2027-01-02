using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// Issue #319 回归测试：覆盖手动 GCD 插队（键鼠/手柄热栏与回退捕获、自目标回退、GCD 通道保留、顶替 ACR 预排队、技能变换、UseAction 次级受理）、
/// 读条前实时键鼠/手柄移动判定与无条件速度采样、原生排队读条自动移动冻结，以及读条期间禁止移动锁。
/// </summary>
public sealed class Issue319ManualGcdAndCastMovementTests
{
    [Fact]
    public void ShouldInterceptUseActionCoversHotbarFallbackAndSkipsInternalOrQueueReplay()
    {
        // 普通/十字热栏已知槽位：优先使用槽位基础技能 ID。
        Assert.True(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Action, ActionManager.UseActionMode.None, 0, 0,
            actionId: 25859, isFrameworkThread: true, isInternalDispatch: false, slotActionId: 119, out var baseId));
        Assert.Equal(119u, baseId);

        // 热栏槽位钩子未命中（如宏/点击/国服回退）：回退使用 actionId。
        Assert.True(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Action, ActionManager.UseActionMode.None, 0, 0,
            actionId: 135, isFrameworkThread: true, isInternalDispatch: false, slotActionId: 0, out baseId));
        Assert.Equal(135u, baseId);

        // 宿主内部主动调用：绝不拦截。
        Assert.False(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Action, ActionManager.UseActionMode.None, 0, 0,
            actionId: 135, isFrameworkThread: true, isInternalDispatch: true, slotActionId: 0, out _));

        // 游戏原生队列回放（UseActionMode.Queue）：绝不拦截。
        Assert.False(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Action, ActionManager.UseActionMode.Queue, 0, 0,
            actionId: 135, isFrameworkThread: true, isInternalDispatch: false, slotActionId: 135, out _));

        // 非主线程或非普通技能类型：不拦截。
        Assert.False(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Item, ActionManager.UseActionMode.None, 0, 0,
            actionId: 135, isFrameworkThread: true, isInternalDispatch: false, slotActionId: 135, out _));
        Assert.False(MemApiManualActions.ShouldInterceptUseAction(
            ActionType.Action, ActionManager.UseActionMode.None, 0, 0,
            actionId: 135, isFrameworkThread: false, isInternalDispatch: false, slotActionId: 135, out _));
    }

    [Fact]
    public void DiResolvedMemApiActionAndManualActionsShareInternalDispatchGate()
    {
        var world = new SimulatedCombatWorld();
        using var host = new MockDalamudHost(world);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        ServiceRegistrar.Register(services);

        using var provider = services.BuildServiceProvider();
        var actionApi = Assert.IsType<MemApiAction>(provider.GetRequiredService<IMemApiAction>());
        var manualApi = Assert.IsType<MemApiManualActions>(provider.GetRequiredService<IMemApiManualActions>());

        Assert.False(manualApi.IsInternalActionDispatchActive);
        actionApi.EnterInternalDispatch();
        try
        {
            Assert.True(manualApi.IsInternalActionDispatchActive);
        }
        finally
        {
            actionApi.ExitInternalDispatch();
        }
        Assert.False(manualApi.IsInternalActionDispatchActive);
    }

    [Fact]
    public void ResolveManualTargetFallsBackToSelfForHealsWhenTargetingBossWhileKeepingPartyTarget()
    {
        const ulong bossId = 200UL;
        const ulong tankId = 300UL;
        var player = "player";
        var boss = "boss";
        var tank = "tank";

        string? Lookup(ulong id) => id switch
        {
            bossId => boss,
            tankId => tank,
            _ => null
        };

        // 选中 Boss 按单奶（救疗/鼓舞/福星/诊断，CanTargetSelf=true 且 CanTargetParty=true）：回退到玩家自身。
        var healOnBoss = MemApiManualActions.ResolveManualTarget(
            bossId, player, canTargetSelf: true, canTargetOther: true, Lookup,
            candidate => candidate is "player" or "tank");
        Assert.Equal(player, healOnBoss);

        // 选中或手柄软目标指向队友按单奶：保留队友目标。
        var healOnTank = MemApiManualActions.ResolveManualTarget(
            tankId, player, canTargetSelf: true, canTargetOther: true, Lookup,
            candidate => candidate is "player" or "tank");
        Assert.Equal(tank, healOnTank);

        // 敌对技能选中队友（CanTargetSelf=false）：返回 null，不误回退自身。
        var attackOnTank = MemApiManualActions.ResolveManualTarget(
            tankId, player, canTargetSelf: false, canTargetOther: true, Lookup,
            candidate => candidate == "boss");
        Assert.Null(attackOnTank);

        // 纯自身群奶（医济/阳星/预后）：直接返回自身。
        var selfAoe = MemApiManualActions.ResolveManualTarget(
            bossId, player, canTargetSelf: true, canTargetOther: false, Lookup,
            candidate => candidate == "player");
        Assert.Equal(player, selfAoe);
    }

    [Fact]
    public void PendingManualCastGcdReservesGcdLaneAgainstAcrInstantFillerWhileAllowingOgcdWeave()
    {
        const uint manualHealId = 135u;    // 救疗（读条 GCD）
        const uint acrInstantGcdId = 16532u; // 天辉（瞬发 GCD）
        const uint acrOgcdId = 3571u;      // 法规（瞬发 oGCD）

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(manualHealId, castMs: 2_000, rangeYalms: 30),
            SimulatedActionSpec.Gcd(acrInstantGcdId, castMs: 0, rangeYalms: 25),
            SimulatedActionSpec.Ogcd(acrOgcdId, recastMs: 40_000, rangeYalms: 20)
        ]);

        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: world, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualTestHost();
        var instantIntent = Intent(acrInstantGcdId, ActionLane.Gcd);
        var ogcdIntent = Intent(acrOgcdId, ActionLane.Ogcd);
        ActionStateSnapshot[] spells =
        [
            ItemState(instantIntent.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = acrInstantGcdId },
            ItemState(ogcdIntent.ActionKey, 0) with { CastTimeMs = 0, ResolvedId = acrOgcdId }
        ];
        using var rotation = new ScriptedRotation(
            [new("gcd", ResolverLane.Gcd), new("ogcd", ResolverLane.Ogcd)],
            [ResolverResult.Execute(instantIntent), ResolverResult.Execute(ogcdIntent)]);

        // 进入战斗并排入手动读条 GCD。
        Run(100, gcd: 1_200, moving: false);
        Assert.True(scheduler.TryQueueManualAction(new ManualActionPress(
            manualHealId, manualHealId, IsGcd: true,
            ResolvedActionTarget.ForObjectId(1) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.WhiteMage, PressedAtMs: 120)));

        // GCD 窗口打开但玩家此刻仍在移动：手动读条 GCD 暂缓且保留 GCD 通道，ACR 不能用瞬发天辉偷走这一发 GCD。
        Run(200, gcd: 300, moving: true);
        Assert.DoesNotContain(host.Requests, r => r.Id == acrInstantGcdId);

        // 停稳后，手动读条 GCD 立刻命中提交，不被 ACR 瞬发覆盖。
        Run(250, gcd: 250, moving: false);
        Assert.Equal(manualHealId, Assert.Single(host.Requests, r => r.Id != acrOgcdId).Id);

        void Run(long now, float gcd, bool moving)
        {
            harness.NowMs = now;
            Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
                frame with
                {
                    Player = frame.Player with { JobId = JobId.WhiteMage, IsMoving = moving },
                    ActionStates = spells
                },
                State(now, gcd) with { ActorId = 1, ManualActionsEnabled = true },
                host, rotation, enabled: true, paused: false)));
        }
    }

    [Fact]
    public void ManualGcdOverwritesAcrQueuedNativeGcdWithinQueueWindow()
    {
        const uint acrFillerId = 25859u;  // 闪耀 III
        const uint manualHealId = 135u;   // 救疗

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(7UL, 100) with { InCombat = true, PositionYalms = new(5, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(7UL);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(acrFillerId, castMs: 0, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(manualHealId, castMs: 0, recastMs: 2_500, rangeYalms: 30)
        ]);

        // 先发起一次常规 GCD 让公共 GCD 进入冷却，随后推进到 500ms 队列窗内（剩 400ms）。
        Assert.True(world.TryUseAction(acrFillerId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(7UL)).Succeeded);
        world.Advance(2_100);
        Assert.InRange(world.GetRemainingGCDMs(), 350f, 450f);

        var config = new Configuration
        {
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true }
        };
        Func<ManualActionPress, bool>? capture = null;
        var manual = DispatchProxyStub.Create<IMemApiManualActions>((_, args) =>
        {
            capture = (Func<ManualActionPress, bool>?)args![0];
            return null;
        });
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), manualActions: manual);

        var fillerEntry = new ActionCatalogEntry(new("whm.filler"), ActionKind.Gcd, acrFillerId, ActionTargetCompatibility.Hostile, RequiresReplacementResolution: false);
        using var rotation = InstallTestRotation(
            service,
            new ActionCatalog([fillerEntry]),
            (_, _) => ResolverResult.Execute(new ActionIntent(fillerEntry.Key, ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(7UL))),
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 第 1 帧：ACR 在 500ms 窗口内抢先将闪耀排入原生队列。
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(acrFillerId, world.ReadActionQueue()?.ActionId);
        Assert.NotNull(capture);

        // 第 2 帧：同一排队窗内玩家手动按下救疗，应直接顶替 ACR 的原生队列而非吞键苦等 2.5s。
        world.Advance(50);
        Assert.True(capture!(new ManualActionPress(
            manualHealId, manualHealId, IsGcd: true,
            ResolvedActionTarget.ForObjectId(world.Player.ObjectId) with { FrozenDataId = player.DataId },
            world.Player.ObjectId, service.Snapshot.LastFrame.Header.TerritoryId, JobId.WhiteMage, world.MonotonicTimeMs)));
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(manualHealId, world.ReadActionQueue()?.ActionId);
        Assert.Contains(service.Snapshot.Attempts, a => a.ActualId == manualHealId && a.Source == ManualActionQueue.Source);
        Assert.Contains(service.Snapshot.Attempts, a => a.ActualId == acrFillerId && a.State == ActionAttemptState.Cancelled);
    }

    [Fact]
    public void ManualQueueFollowsSameLaneActionTransformationInsteadOfDropping()
    {
        const uint baseDiagnosisId = 24284u;
        const uint eukrasianDiagnosisId = 24291u;

        var actions = new TransformingActionStub
        {
            AdjustedId = baseDiagnosisId,
            GcdGroup = MemApiAction.GcdCooldownGroup - 1
        };
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: actions, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualTestHost();
        using var rotation = new PlanRotation([]);

        Run(100, gcd: 1_200);
        Assert.True(scheduler.TryQueueManualAction(new ManualActionPress(
            baseDiagnosisId, baseDiagnosisId, IsGcd: true,
            ResolvedActionTarget.ForObjectId(1) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.Sage, PressedAtMs: 100)));

        // 等待期间贤者开启均衡，诊断变为均衡诊断（同属 GCD 通道）；即使主复唱组为自定义组、仅附加复唱组为 GCD 也不应误丢弃。
        actions.AdjustedId = eukrasianDiagnosisId;
        actions.GcdGroup = 12;
        actions.IsGcdResult = true;
        Run(400, gcd: 300);

        Assert.Equal(eukrasianDiagnosisId, Assert.Single(host.Requests).Id);

        void Run(long now, float gcd)
        {
            harness.NowMs = now;
            Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
                frame with { Player = frame.Player with { JobId = JobId.Sage } },
                State(now, gcd) with { ActorId = 1, ManualActionsEnabled = true },
                host, rotation, enabled: true, paused: false)));
        }
    }

    [Fact]
    public void FailedManualOverwriteClearsSupersededAcrGcdAttemptAndPendingCastFreeze()
    {
        const uint acrCastId = 25859u;
        const uint manualHealId = 135u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(acrCastId, castMs: 1_500, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(manualHealId, castMs: 2_000, recastMs: 2_500, rangeYalms: 30)
        ]);

        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: world, serverActionEffectAvailable: false);
        var harness = new HeadlessCombatHarness();
        var host = new ManualTestHost();
        var acrIntent = Intent(acrCastId, ActionLane.Gcd);
        ActionStateSnapshot[] spells = [ItemState(acrIntent.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = acrCastId }];
        using var rotation = new ScriptedRotation([new("gcd", ResolverLane.Gcd)], [ResolverResult.Execute(acrIntent)]);

        // 第 1 帧：ACR 在 500ms 排队窗内预排队硬读条 GCD，建立 Submitted attempt 与 PendingQueuedCast 冻结。
        harness.NowMs = 100;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { JobId = JobId.WhiteMage }, ActionStates = spells },
            State(100, gcd: 400) with { ActorId = 1, ManualActionsEnabled = true },
            host, rotation, enabled: true, paused: false)));
        Assert.True(scheduler.IsPendingQueuedCastActive);
        Assert.Contains(scheduler.Attempts, a => a.ActualId == acrCastId && a.State == ActionAttemptState.Submitted);

        // 第 2 帧：手动 GCD 尝试顶替但最终 Request 返回 false，必须同步作废被清掉的 ACR 账本与排队冻结。
        Assert.True(scheduler.TryQueueManualAction(new ManualActionPress(
            manualHealId, manualHealId, IsGcd: true,
            ResolvedActionTarget.ForObjectId(1) with { FrozenDataId = 1 },
            PlayerId: 1, TerritoryId: 1, Job: JobId.WhiteMage, PressedAtMs: 120)));
        host.AcceptRequests = false;
        harness.NowMs = 150;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { JobId = JobId.WhiteMage }, ActionStates = spells },
            State(150, gcd: 350) with { ActorId = 1, ManualActionsEnabled = true },
            host, rotation, enabled: true, paused: false)));

        Assert.False(scheduler.IsPendingQueuedCastActive);
        Assert.Contains(scheduler.Attempts, a => a.ActualId == acrCastId && a.State == ActionAttemptState.Cancelled);
    }

    [Fact]
    public void SecondaryAcceptanceDetectsExecutionOrQueueWriteWhenUseActionReturnsFalse()
    {
        // 动作序号推进（第三方 Hook 返回 false 但实际已释放）。
        Assert.True(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10, beforeQueued: false, beforeQueuedActionId: 0, beforeQueuedTargetId: 0,
            afterSequence: 11, afterQueued: false, afterQueuedActionId: 0, afterQueuedTargetId: 0,
            expectedAdjustedActionId: 25871, expectedTargetEntityId: 7));

        // 原生队列新写入同一动作与目标。
        Assert.True(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10, beforeQueued: false, beforeQueuedActionId: 0, beforeQueuedTargetId: 0,
            afterSequence: 10, afterQueued: true, afterQueuedActionId: 25871, afterQueuedTargetId: 7,
            expectedAdjustedActionId: 25871, expectedTargetEntityId: 7));

        // 队列无变化且序号未推进：仍判失败，不误报成功。
        Assert.False(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10, beforeQueued: true, beforeQueuedActionId: 25871, beforeQueuedTargetId: 7,
            afterSequence: 10, afterQueued: true, afterQueuedActionId: 25871, afterQueuedTargetId: 7,
            expectedAdjustedActionId: 25871, expectedTargetEntityId: 7));
    }

    [Fact]
    public void UnconditionalVelocityDetectsMovementEvenWhenAgentMapIsMovingIsFalseOrNull()
    {
        ulong lastId = 0;
        var lastPos = Vector3.Zero;
        long lastMs = 0;
        Vector3? lastVel = null;

        // 初始采样（AgentMap 误报 false）。
        _ = MemApiCombatFrameSnapshotSource.ComputePlayerVelocitySample(
            ref lastId, ref lastPos, ref lastMs, ref lastVel,
            entityId: 1, position: new Vector3(0f, 0f, 0f), nowMs: 100, isMoving: false);

        // 100ms 后位移 0.6y（6y/s），即使 AgentMap 仍报 false，速度采样也必须如实给出 6y/s。
        var vel = MemApiCombatFrameSnapshotSource.ComputePlayerVelocitySample(
            ref lastId, ref lastPos, ref lastMs, ref lastVel,
            entityId: 1, position: new Vector3(0.6f, 0f, 0f), nowMs: 200, isMoving: false);
        Assert.NotNull(vel);
        Assert.InRange(vel.Value.X, 5.9f, 6.1f);

        // 停步且坐标不再变化后归零。
        var stopped = MemApiCombatFrameSnapshotSource.ComputePlayerVelocitySample(
            ref lastId, ref lastPos, ref lastMs, ref lastVel,
            entityId: 1, position: new Vector3(0.6f, 0f, 0f), nowMs: 300, isMoving: false);
        Assert.Equal(Vector3.Zero, stopped);

        // 实时键鼠/手柄输入融合：AgentMap 滞后报 false 时立刻返回 true；无输入且未知时保留 null。
        Assert.True(MemApiCombatFrameSnapshotSource.ResolvePlayerMovingState(nativeMoving: false, liveManualInputActive: true));
        Assert.Null(MemApiCombatFrameSnapshotSource.ResolvePlayerMovingState(nativeMoving: null, liveManualInputActive: false));
    }

    [Fact]
    public void GamepadCastGateDeadzoneCatchesSmallDeflectionsAndBlocksHardcastOnFrameZero()
    {
        // 12% 手柄摇杆偏转：不触发 18% 自动移动抢占死区，但会触发 10% 读条门控死区。
        Assert.False(MemApiMovement.IsGamepadStickActive(12, 0, MemApiMovement.GamepadStickDeadzone));
        Assert.True(MemApiMovement.IsGamepadStickActive(12, 0, MemApiMovement.CastGateGamepadStickDeadzone));
        Assert.False(MemApiMovement.IsGamepadStickActive(9, 0, MemApiMovement.CastGateGamepadStickDeadzone));

        // 第 0 帧：AgentMap.IsMoving 仍报 false，但实时键盘/手柄输入已激活，调度器必须立即拦下硬读条。
        var world = new SimulatedCombatWorld();
        var movement = new MockMemApiMovement(world);
        var scheduler = new CombatScheduler(diagnosticsEnabled: true, actions: null, serverActionEffectAvailable: false)
        {
            MovementApi = movement
        };
        var harness = new HeadlessCombatHarness();
        var host = new ManualTestHost();
        var hardcast = Intent(141u, ActionLane.Gcd);
        ActionStateSnapshot[] spells = [ItemState(hardcast.ActionKey, 0) with { CastTimeMs = 1_500, ResolvedId = 141u }];
        using var rotation = new ScriptedRotation(
            [new("cast", ResolverLane.Gcd)],
            [ResolverResult.Execute(hardcast), ResolverResult.Execute(hardcast)]);

        // 模拟手柄 12% 轻推或键盘起步输入（AgentMap 尚未变 true）。
        movement.SimulatedCastInterruptInput = true;
        harness.NowMs = 100;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { IsMoving = false }, ActionStates = spells },
            State(100, gcd: 0) with { ActorId = 1 },
            host, rotation, enabled: true, paused: false)));
        Assert.Empty(host.Requests);

        // 松开输入后立刻放行硬读条。
        movement.SimulatedCastInterruptInput = false;
        harness.NowMs = 150;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { IsMoving = false }, ActionStates = spells },
            State(150, gcd: 0) with { ActorId = 1 },
            host, rotation, enabled: true, paused: false)));
        Assert.Equal(141u, Assert.Single(host.Requests).Id);

        // 读条刚结束/被打断的当帧（IsCasting == false，但上一帧的 IsCastMovementLockActive 尚未清零）：
        // 若玩家按住移动输入，当帧仍必须立即识别为移动并拦下新硬读条，消除 1 帧盲区。
        host.Requests.Clear();
        movement.SetCastMovementLock(true);
        movement.SimulatedCastInterruptInput = true;
        using var rotation2 = new ScriptedRotation([new("cast", ResolverLane.Gcd)], [ResolverResult.Execute(hardcast)]);
        harness.NowMs = 200;
        Assert.True(harness.Publish(frame => scheduler.ExecuteFrame(
            frame with { Player = frame.Player with { IsMoving = false, IsCasting = false }, ActionStates = spells },
            State(200, gcd: 0) with { ActorId = 1 },
            host, rotation2, enabled: true, paused: false)));
        Assert.Empty(host.Requests);
    }

    [Fact]
    public void ApplyCastMovementLockZerosKeyboardAndGamepadWalkVectorsWhilePreservingTurn()
    {
        float sumLeft = -0.75f;
        float sumForward = 0.82f;
        float sumTurnLeft = 0.45f;
        byte haveBackwardOrStrafe = 1;

        MemApiMovement.ApplyCastMovementLock(ref sumLeft, ref sumForward, ref haveBackwardOrStrafe);

        Assert.Equal(0f, sumLeft);
        Assert.Equal(0f, sumForward);
        Assert.Equal((byte)0, haveBackwardOrStrafe);
        Assert.Equal(0.45f, sumTurnLeft);
    }

    [Fact]
    public void CastMovementLockPolicyEngagesDuringCombatCastAndUnlocksOnSlidecastOrEmergencyCancel()
    {
        // 战斗读条且剩余 > 450ms：启用锁定。
        Assert.True(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: 1_100));

        // 进入 450ms 滑步窗口或读条剩余不可读（fail-open）：自动解锁。
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: 450));
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: null));

        // 机制紧急强制断条：立即解锁。
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: true,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: 1_200));

        // 开关关闭 / 暂停 / 非战斗非倒计时（如野外传送）：不锁定。
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: false, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: 1_200));
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: true, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: true, hasCombatCast: true, castRemainingMs: 1_200));
        Assert.False(CombatCastTracker.ShouldLockMovementForCast(
            lockSettingEnabled: true, executionEnabled: true, isEnabled: true, isPaused: false, isStopped: false,
            isDead: false, betweenAreas: false, actionsSuppressed: false, forceCancelCast: false,
            isPvp: false, inCombatOrCountdown: false, hasCombatCast: true, castRemainingMs: 1_200));
    }

    [Fact]
    public void CombatRoutineServiceEngagesAndReleasesCastMovementLockAcrossCastLifecycle()
    {
        const uint castSpellId = 135u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false });
        world.DeclareRange([SimulatedActionSpec.Gcd(castSpellId, castMs: 2_000, recastMs: 2_500, rangeYalms: 30)]);

        var movement = new MockMemApiMovement(world);
        var config = new Configuration
        {
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, LockMovementWhileCasting = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), movement: movement);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 启动 2000ms 读条：在滑步窗前（剩 1900ms）应开启读条移动锁。
        Assert.True(world.TryUseAction(castSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(movement.IsCastMovementLockActive);

        // 推进至滑步窗内（剩 400ms）：自动解除读条移动锁，允许滑步走位。
        world.Advance(1_500);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(movement.IsCastMovementLockActive);
    }

    [Fact]
    public void MovementServiceHoldsAutoMovementWhenNativeActionQueueContainsHardcast()
    {
        const uint castSpellId = 135u;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100, PositionYalms = Vector3.Zero });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(16532u, castMs: 0, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(castSpellId, castMs: 2_000, recastMs: 2_500, rangeYalms: 30)
        ]);

        // 模拟玩家在原生队列窗内（GCD 剩 300ms）排入一个硬读条 GCD（不经过 CombatScheduler）。
        Assert.True(world.TryUseAction(16532u, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        world.Advance(2_200);
        Assert.True(world.TryUseAction(castSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        Assert.Equal(castSpellId, world.ReadActionQueue()?.ActionId);

        var movement = new MockMemApiMovement(world);
        var navigation = new MockMemApiNavigation(world);
        var arbiter = new MovementArbiter(movement, navigation);
        var config = new Configuration();
        config.DutyFlow.Enabled = true;
        var macro = new StaticMacroSource(new MacroMovementRequest(
            IsActive: true,
            Destination3D: new Vector3(10f, 0f, 0f),
            StopDistanceYalms: 0.5f,
            ForceReplan: false,
            TravelMode: MacroTravelMode.DirectWalkExplicit));
        using var host = new MockDalamudHost(world);
        using var service = new MovementService(
            config,
            arbiter,
            new RollingPatchSampler(navigation, new RollingWalkablePatch()),
            new StaticMicroSource(MicroMovementRequest.None),
            macro,
            new MockMemApiDuty(world),
            arbiter.MacroNavexController,
            host.ObjectTable,
            world.Clock,
            actions: world);

        service.OnFrameworkUpdate();
        Assert.Equal(MovementLockReason.MacroCastHold, service.LastLockReason);
        Assert.False(movement.IsOverrideActive);
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private static IDisposable InstallTestRotation(
        CombatRoutineService service,
        ActionCatalog catalog,
        ResolverCallback resolveGcd,
        ResolverCallback resolveOgcd)
    {
        var sessionKey = PackageSessionKey.Create("issue319-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "gcd", resolveGcd)
            .Resolver(ResolverLane.Ogcd, "ogcd", resolveOgcd)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("issue319.test.package"), new RotationId("issue319.test.rotation")),
            "issue319-test",
            "test",
            [JobId.WhiteMage],
            1,
            100,
            "Combat",
            ResolverRegistrations: frozen.Resolvers,
            ActionCatalog: catalog);
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
            {
                ["Gcd:gcd"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolveGcd),
                ["Ogcd:ogcd"] = registry.Register(sessionKey, PackageCallbackKind.Resolve, resolveOgcd)
            },
            Commands = new Dictionary<string, CallbackId>(StringComparer.Ordinal),
            Plans = new Dictionary<string, CallbackId>(StringComparer.Ordinal)
        };
        var proxy = new PackageRotationProxy(registry, sessionKey, metadata, callbacks, new RotationFactStore([], new TimelineInterpreter()));
        var ui = DispatchProxyStub.Create<IRotationUiSession>((method, _) => method.Name switch
        {
            "get_Definition" => RotationUi.Empty,
            "get_ContractSettings" => new Dictionary<string, SettingValue>(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("issue319-test", "issue319-test.dll", proxy, ui, metadata.Identity, sessionKey));
        return proxy;
    }

    private sealed class ManualTestHost : IActionExecutionHost, IManualActionExecutionHost
    {
        private readonly Host _host = new();
        public List<(uint Id, ResolvedActionTarget Target)> Requests { get; } = [];
        public ContractErrorCode ManualError { get; set; }
        public bool AcceptRequests { get; set; } = true;
        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame) => _host.Freeze(intent, frame);
        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ContractErrorCode.None;
        public ContractErrorCode ValidateManualAction(ActionIntent intent, uint actualId, ResolvedActionTarget target) => ManualError;
        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            if (!AcceptRequests)
                return false;
            Requests.Add((actualId, target));
            return true;
        }
    }

    private sealed class TransformingActionStub : IMemApiAction
    {
        public uint AdjustedId { get; set; }
        public ushort? GcdGroup { get; set; }
        public bool? IsGcdResult { get; set; }
        public float AnimationLock => 0f;
        public uint? SkillSpeed => null;
        public uint? SpellSpeed => null;
        public uint? CriticalHit => null;
        public uint? DirectHit => null;
        public uint? Determination => null;
        public bool IsUnlocked(uint spellId) => true;
        public bool IsReady(uint spellId) => true;
        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false) => true;
        public bool IsLevelEnough(uint spellId) => true;
        public bool IsActionOffCooldown(uint spellId) => true;
        public bool IsResourceSufficient(uint spellId) => true;
        public float GetGCDDurationMs() => 2_500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromMilliseconds(2_500);
        public uint CurrentCharges(uint spellId) => 1u;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => AdjustedId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 30f;
        public ushort? RecastGroup(uint spellId) => GcdGroup;
        public bool? IsGcdAction(uint spellId) => IsGcdResult ?? (GcdGroup is { } g ? g == 57 : null);
        public uint CurrentCastingActionId() => 0u;
        public long GetCastTimeMs(uint spellId) => 0L;
        public ItemStateRead ReadItemState(uint itemId) => default;
        public ActionSequenceRead ReadActionSequence() => default;
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target) => ActionUseResult.Success;
    }

    private sealed class StaticMicroSource(MicroMovementRequest request) : IMicroMovementSource
    {
        public MicroMovementRequest LatestMicroRequest => request;
    }

    private sealed class StaticMacroSource(MacroMovementRequest request) : IMacroMovementSource
    {
        public MacroMovementRequest LatestMacroRequest => request;
    }
}
