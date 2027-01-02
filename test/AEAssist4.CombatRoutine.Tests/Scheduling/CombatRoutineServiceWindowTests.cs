using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Jobs;
using AEAssist4.Jobs.BlackMage;
using AEAssist4.Simulation;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;

namespace AEAssist4.CombatRoutine.Tests;

// 提交窗口裁决统一收口于 `ExecutionWindowGates.Allows`：
// `CombatRoutineService.ValidateLive` 不再按策略上限二次拦截允许物理三插的计划步骤。
public sealed class CombatRoutineServiceWindowTests
{
    [Fact]
    public void TheHostAllowsNativeQueueReadinessOnlyForObjectTargetedGcds()
    {
        var queueChecks = new List<(uint ActionId, float RemainingMs, ulong TargetId)>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            switch (method.Name)
            {
                case nameof(IMemApiAction.IsUnlocked):
                case nameof(IMemApiAction.IsLevelEnough):
                    return true;
                case nameof(IMemApiAction.GetCooldownMs):
                    return 430f;
                case nameof(IMemApiAction.CanQueueGcd):
                    queueChecks.Add(((uint)args![0]!, (float)args[1]!, (ulong)args[2]!));
                    return true;
                default:
                    return DispatchProxyStub.Default(method.ReturnType);
            }
        });
        var fixture = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA, action: actions);
        IActionExecutionHost host = fixture.Service;
        var ogcd = CombatRoutineServiceFixture.OgcdAt(CombatRoutineServiceFixture.Slot);
        var gcd = ogcd with { Kind = ContractActionKind.Gcd, Lane = ActionLane.Gcd };
        var target = ResolvedActionTarget.ForObjectId(CombatRoutineServiceFixture.Slot);
        const uint actionId = CombatRoutineServiceFixture.ActualActionId;

        Assert.Equal(ContractErrorCode.None, host.ValidateLive(gcd, actionId, target));
        Assert.Equal(ContractErrorCode.ActionUnavailable, host.ValidateLive(ogcd, actionId, target));
        Assert.Equal(ContractErrorCode.ActionUnavailable, host.ValidateLive(gcd, actionId, ResolvedActionTarget.ForLocation(default)));
        Assert.Equal((actionId, 430f, CombatRoutineServiceFixture.Slot), Assert.Single(queueChecks));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ValidateLiveRejectsNonAoeSelfActionThatMorphedIntoOffensiveAoeReplacement(bool useAreaDamageReplacement)
    {
        const uint soulsowId = 24387;
        const uint harvestMoonId = 24388;
        var adjustedId = harvestMoonId;
        var soulsowKey = new ActionCatalogKey("soulsow");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(soulsowKey, ContractActionKind.Gcd, soulsowId, ActionTargetCompatibility.Self, true)
            {
                AoeReplacementId = useAreaDamageReplacement ? 0u : harvestMoonId,
                AreaDamageReplacementId = useAreaDamageReplacement ? harvestMoonId : 0u
            }
        ]);
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]! == soulsowId ? adjustedId : (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var fixture = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA, catalog, actions);
        fixture.SetEntities(CombatRoutineServiceFixture.Friendly(CombatRoutineServiceFixture.ActorId, 1));
        IActionExecutionHost host = fixture.Service;
        var intent = new ActionIntent(soulsowKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "test");
        var selfTarget = ResolvedActionTarget.ForObjectId(CombatRoutineServiceFixture.ActorId);

        Assert.Equal(ContractErrorCode.ActionUnavailable, host.ValidateLive(intent, soulsowId, selfTarget));

        adjustedId = soulsowId;
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(intent, soulsowId, selfTarget));
    }

    [Fact]
    public void TheHostDoesNotSecondGuessTheGateOnAPlanStepsThirdWeave()
    {
        var intent = CombatRoutineServiceFixture.OgcdAt(CombatRoutineServiceFixture.Slot);

        // 真实形状：本周期已经确认两插、没有在途，物理上还剩第三插的余量，策略上限是 2。
        // 字段顺序与 `ExecutionWindow` 的主构造器一致，逐项注明，改契约时这里会编译不过。
        var window = new ExecutionWindow(
            GcdCycle: 0,
            GcdDurationMs: 2_500,
            GcdRemainingMs: 2_000,
            GcdQueueOpenMs: 0,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 80,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 3,
            AllowedWeaves: 2,
            ConfirmedWeaveCount: 2,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 0,
            CanSubmitGcd: true,
            OgcdQueueOpen: true,
            CanSubmitOgcd: false,
            SecondHalfOpen: false,
            ClosedForCycle: false);

        // 提交门：计划步骤按物理上限放行，常规决策按策略上限关着。
        Assert.True(ExecutionWindowGates.Allows(intent, window, planStep: true));
        Assert.False(ExecutionWindowGates.Allows(intent, window));

        // 宿主侧的 live 校验不许再判一次窗口：它已经由上面那个函数回答过了，
        // 再判一次就等于让同一个事实有两个互相矛盾的答案。
        var fixture = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA);
        Assert.Equal(ContractErrorCode.None, ((IActionExecutionHost)fixture.Service).ValidateLive(intent, CombatRoutineServiceFixture.ActualActionId, ResolvedActionTarget.ForObjectId(CombatRoutineServiceFixture.Slot)));
    }

    [Fact]
    public void AllowsGcdTailOgcdOnlyWhenExplicitlyDeclaredAndBlocksPlainAllowIdleOgcdInGcdTail()
    {
        var baseIntent = CombatRoutineServiceFixture.OgcdAt(CombatRoutineServiceFixture.Slot);
        var idleIntent = baseIntent with { AllowIdleOgcd = true };
        var tailIntent = baseIntent with { AllowGcdTailOgcd = true };
        var idleAndTailIntent = baseIntent with { AllowIdleOgcd = true, AllowGcdTailOgcd = true };

        var tailWindow = new ExecutionWindow(
            GcdCycle: 1,
            GcdDurationMs: 2_380,
            GcdRemainingMs: 350,
            GcdQueueOpenMs: 500,
            AnimationLockRemainingMs: 0,
            EstimatedLatencyMs: 50,
            SafetyMarginMs: 100,
            WeaveLockBudgetMs: 600,
            WeavesThatFit: 0,
            AllowedWeaves: 0,
            ConfirmedWeaveCount: 0,
            SubmittedWeaveReservations: 0,
            SubmittedReservations: 0,
            RemainingWeaveCapacity: 0,
            CanSubmitGcd: true,
            OgcdQueueOpen: true,
            CanSubmitOgcd: false,
            SecondHalfOpen: true,
            ClosedForCycle: false);

        Assert.True(ExecutionWindowGates.Allows(tailIntent, tailWindow));
        Assert.True(ExecutionWindowGates.Allows(idleAndTailIntent, tailWindow));
        Assert.False(ExecutionWindowGates.Allows(idleIntent, tailWindow));
        Assert.True(ExecutionWindowGates.Allows(idleIntent, tailWindow, forced: true));
        Assert.False(ExecutionWindowGates.Allows(baseIntent, tailWindow));
        Assert.False(ExecutionWindowGates.Allows(tailIntent, tailWindow with { ServerAckPending = true }));
        Assert.False(ExecutionWindowGates.Allows(tailIntent, tailWindow with { SubmittedReservations = 1 }));
        Assert.False(ExecutionWindowGates.Allows(tailIntent, tailWindow with { GcdRemainingMs = 700 }));
    }

    [Fact]
    public void ForceCancelCastCancelsActiveCastWithCooldownAndSkipsWhenIdlePausedOrOutsideDuty()
    {
        var world = new SimulatedCombatWorld();
        var castingActionId = 100u;
        var cancelCalls = new List<ulong>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CurrentCastingActionId) => castingActionId,
            nameof(IMemApiAction.TryCancelCast) => RecordCancel((ulong)args![0]!),
            nameof(IMemApiAction.GetRemainingGCDMs) => 0f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var forceCancelMechanic = false;
        var forceCancelAi = false;
        var hints = new DelegateWorldHintsProvider((CombatFrame _) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = forceCancelMechanic || forceCancelAi },
            ForceCancelCast: forceCancelMechanic || forceCancelAi));
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 无强断提示时不取消。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Empty(cancelCalls);

        // 机制强断触发：立即取消，200ms 冷却期内不重复触发，满 200ms 仍未断完则重试。
        forceCancelMechanic = true;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([world.ReadPlayer()!.Value.ObjectId], cancelCalls);

        world.Advance(150);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Single(cancelCalls);

        world.Advance(50);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, cancelCalls.Count);

        // 读条结束（CurrentCastingActionId == 0）后重置冷却，下次新读条立刻取消。
        castingActionId = 0;
        world.Advance(10);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, cancelCalls.Count);

        castingActionId = 200u;
        forceCancelMechanic = false;
        forceCancelAi = true;
        world.Advance(10);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, cancelCalls.Count);

        // 暂停或不在副本进行中时不触发取消。
        service.IsPaused = true;
        world.Advance(300);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, cancelCalls.Count);

        service.IsPaused = false;
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { DutyState = DutyState.None });
        world.Advance(300);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, cancelCalls.Count);

        bool RecordCancel(ulong playerId)
        {
            cancelCalls.Add(playerId);
            return true;
        }
    }

    [Theory]
    [InlineData(true, false, 0u, CastCancelReason.MechanicForceCancelCast)]
    [InlineData(false, true, 0u, CastCancelReason.MechanicForceCancelCast)]
    [InlineData(false, false, 3793u, CastCancelReason.ManualOrOther)]
    public void DutyFlowSuppressionStillHonorsExplicitCastRestrictions(
        bool forceCancel, bool pyretic, uint noCastingStatus, CastCancelReason expectedReason)
    {
        const uint actionId = 100u;
        var world = new SimulatedCombatWorld();
        world.Declare(SimulatedActionSpec.Gcd(actionId, castMs: 2_000));
        var hints = new DelegateWorldHintsProvider((CombatFrame _) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints
            {
                IsAvailable = forceCancel || pyretic,
                ImminentSpecialMode = pyretic ? WorldSpecialMode.Pyretic : WorldSpecialMode.None,
            },
            ForceCancelCast: forceCancel || pyretic,
            SuppressActions: pyretic));
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldHintsProvider: hints);
        service.IsEnabled = true;
        service.SetExternalCombatSuppressed(true);
        var dispatcher = new RecordingDispatcher();
        Assert.True(world.TryUseAction(actionId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(world.Player.ObjectId)).Succeeded);
        world.Advance(100);
        Assert.Equal(actionId, world.CastingActionId);
        if (noCastingStatus != 0)
        {
            service.NoCastingStatusRulesOverride = () => NoCastingStatusTable.Create([new(noCastingStatus, NoCastingStopMode.OnExpire)]);
            world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, noCastingStatus, world.Player.ObjectId, 1_000, 1)]);
        }

        service.ProcessFrame(CreateHotkeys(dispatcher), new TimelineInterpreter(), dispatcher);

        Assert.True(service.IsExternalCombatSuppressed);
        Assert.Equal(0u, world.CastingActionId);
        Assert.Equal(expectedReason, service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Fact]
    public void WorldPyreticSuppressesActionsDisablesAutoAttackAndResumesCleanly()
    {
        var world = new SimulatedCombatWorld();
        var castingActionId = 100u;
        var suppressCalls = new List<ulong>();
        var cancelCalls = new List<ulong>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CurrentCastingActionId) => castingActionId,
            nameof(IMemApiAction.SuppressCombatActions) => RecordVoid(suppressCalls, (ulong)args![0]!),
            nameof(IMemApiAction.TryCancelCast) => RecordCancel((ulong)args![0]!),
            nameof(IMemApiAction.GetRemainingGCDMs) => 0f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_500f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var forceCancelMechanic = false;
        var specialModeType = 1;
        var specialModeIn = 3.0f;
        var hints = new DelegateWorldHintsProvider((CombatFrame _) =>
        {
            var suppress = specialModeType == 1 && specialModeIn <= 1.0f;
            return new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = suppress || forceCancelMechanic,
                    ImminentSpecialMode = suppress ? WorldSpecialMode.Pyretic : WorldSpecialMode.None,
                },
                ForceCancelCast: forceCancelMechanic || suppress,
                SuppressActions: suppress);
        });
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        var playerId = world.ReadPlayer()!.Value.ObjectId;

        // 距离热病大于 1.0s 时不压制。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Empty(suppressCalls);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.False(service.Snapshot.HostState.SuppressActions);

        // 进入 1.0s 前置窗且同时收到 ForceCancelCastMechanic 时，仅走 SuppressCombatActions，不重复调 TryCancelCast，且不改动用户手动 IsPaused。
        specialModeIn = 0.8f;
        forceCancelMechanic = true;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([playerId], suppressCalls);
        Assert.Empty(cancelCalls);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);
        Assert.True(service.Snapshot.HostState.SuppressActions);
        Assert.False(service.IsPaused);

        // 机制已生效（<= 0）期间持续压制。
        specialModeIn = -0.5f;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, suppressCalls.Count);
        Assert.Empty(cancelCalls);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);

        // 机制结束后自动恢复。
        specialModeType = 0;
        specialModeIn = float.MaxValue;
        forceCancelMechanic = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, suppressCalls.Count);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.False(service.Snapshot.HostState.SuppressActions);

        // 手动暂停或不在副本进行中时不再调用 SuppressCombatActions。
        specialModeType = 1;
        specialModeIn = 0.3f;
        service.IsPaused = true;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, suppressCalls.Count);

        service.IsPaused = false;
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { DutyState = DutyState.None });
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, suppressCalls.Count);

        static object? RecordVoid(List<ulong> list, ulong id) { list.Add(id); return null; }
        bool RecordCancel(ulong id) { cancelCalls.Add(id); return true; }
    }

    [Fact]
    public void AccelerationBombAllowsInstantAndShortCastsOutsideLeadWindowBlocksLongCastsAndSuppressesNearExpiry()
    {
        const uint instantGcdId = 100u;
        const uint shortCastGcdId = 101u;
        const uint longCastGcdId = 102u;
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(instantGcdId, castMs: 0, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(shortCastGcdId, castMs: 1_500, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(longCastGcdId, castMs: 3_000, recastMs: 2_500, rangeYalms: 25)
        ]);

        var instantKey = new ActionCatalogKey("instant_gcd");
        var shortCastKey = new ActionCatalogKey("short_cast_gcd");
        var longCastKey = new ActionCatalogKey("long_cast_gcd");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(instantKey, ContractActionKind.Gcd, instantGcdId, ActionTargetCompatibility.Hostile, true),
            new ActionCatalogEntry(shortCastKey, ContractActionKind.Gcd, shortCastGcdId, ActionTargetCompatibility.Hostile, true),
            new ActionCatalogEntry(longCastKey, ContractActionKind.Gcd, longCastGcdId, ActionTargetCompatibility.Hostile, true)
        ]);

        var suppressCombatCalls = new List<ulong>();
        var suppressAutoCalls = new List<ulong>();
        var usedActions = new List<uint>();
        IMemApiAction api = world;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => api.ReadCurrentCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => api.CurrentCastingActionId(),
            nameof(IMemApiAction.IsUnlocked) => api.IsUnlocked((uint)args![0]!),
            nameof(IMemApiAction.IsLevelEnough) => api.IsLevelEnough((uint)args![0]!),
            nameof(IMemApiAction.IsReady) => api.IsReady((uint)args![0]!),
            nameof(IMemApiAction.IsReadyOnTarget) => api.IsReadyOnTarget((uint)args![0]!, (ulong)args[1]!),
            nameof(IMemApiAction.CanQueueGcd) => api.CanQueueGcd((uint)args![0]!, (float)args[1]!, (ulong)args[2]!),
            nameof(IMemApiAction.IsActionOffCooldown) => api.IsActionOffCooldown((uint)args![0]!),
            nameof(IMemApiAction.IsResourceSufficient) => api.IsResourceSufficient((uint)args![0]!),
            nameof(IMemApiAction.GetGCDDurationMs) => api.GetGCDDurationMs(),
            nameof(IMemApiAction.GetRemainingGCDMs) => api.GetRemainingGCDMs(),
            "get_AnimationLock" => api.AnimationLock,
            nameof(IMemApiAction.GetCooldownMs) => api.GetCooldownMs((uint)args![0]!),
            nameof(IMemApiAction.GetCastTimeMs) => api.GetCastTimeMs((uint)args![0]!),
            nameof(IMemApiAction.GetActionRange) => api.GetActionRange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionChange) => api.CheckActionChange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionRange) => api.CheckActionRange((uint)args![0]!, (ResolvedActionTarget)args[1]!),
            nameof(IMemApiAction.RecastGroup) => api.RecastGroup((uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => RecordUse((uint)args![0]!, (NativeActionKind)args[1]!, (ResolvedActionTarget)args[2]!),
            nameof(IMemApiAction.ReadActionSequence) => api.ReadActionSequence(),
            nameof(IMemApiAction.ReadActionQueue) => api.ReadActionQueue(),
            nameof(IMemApiAction.ReadCombo) => api.ReadCombo(),
            nameof(IMemApiAction.ReadPhantomActions) => api.ReadPhantomActions(),
            nameof(IMemApiAction.SuppressCombatActions) => Void(() =>
            {
                var id = (ulong)args![0]!;
                suppressCombatCalls.Add(id);
                api.SuppressCombatActions(id);
            }),
            nameof(IMemApiAction.SuppressAutoAttack) => Void(() =>
            {
                var id = (ulong)args![0]!;
                suppressAutoCalls.Add(id);
                api.SuppressAutoAttack(id);
            }),
            nameof(IMemApiAction.PulseHotbarAction) => Void(() => api.PulseHotbarAction((uint)args![0]!)),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { AutoAutos = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.NoCastingStatusRulesOverride = () => NoCastingStatusTable.Create([new(3793, NoCastingStopMode.OnExpire)]);
        service.IsEnabled = true;

        var chosenKey = longCastKey;
        using var rotationHandle = InstallTestRotation(
            service,
            catalog,
            (_, _) => ResolverResult.Execute(new ActionIntent(chosenKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test")),
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        var playerId = world.Player.ObjectId;

        // 1. 剩余 4000ms（距停手窗还有 2500ms）：
        //    - 不触发全停手，不调用 SuppressCombatActions / SuppressAutoAttack
        //    - 3000ms 长读条因超过 MaxCastTimeMs=2500 被 CastSubmissionGate 拦下
        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(playerId, 3793, enemyId, 4_000, 1)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.NoCastingStatusId);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal(2_500L, service.Snapshot.HostState.MaxCastTimeMs);
        Assert.Empty(suppressCombatCalls);
        Assert.Empty(suppressAutoCalls);
        Assert.Empty(usedActions);

        // 2. 仍为 4000ms 时，1500ms 短读条与（推进一个 GCD 后的）瞬发均可正常出手。
        chosenKey = shortCastKey;
        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(playerId, 3793, enemyId, 4_000, 1)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([shortCastGcdId], usedActions);

        chosenKey = instantKey;
        world.Advance(2_600);
        world.SetStatuses([new StatusSnapshot(playerId, 3793, enemyId, 4_000, 1)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([shortCastGcdId, instantGcdId], usedActions);

        // 3. 进入结束前 1500ms 停手窗：立即抑制全部动作和平 A，且不改动用户手动暂停状态。
        world.Advance(2_600);
        world.SetStatuses([new StatusSnapshot(playerId, 3793, enemyId, 1_500, 1)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3793u, service.NoCastingStatusId);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);
        Assert.False(service.IsPaused);
        Assert.Equal([playerId], suppressCombatCalls);
        Assert.Equal([playerId], suppressAutoCalls);
        Assert.Equal([shortCastGcdId, instantGcdId], usedActions);

        // 4. Buff 消失后自动恢复出手。
        world.Advance(100);
        world.SetStatuses([]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.NoCastingStatusId);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.Equal([shortCastGcdId, instantGcdId, instantGcdId], usedActions);

        ActionUseResult RecordUse(uint actionId, NativeActionKind kind, ResolvedActionTarget target)
        {
            usedActions.Add(actionId);
            return api.TryUseAction(actionId, kind, target);
        }
        static object? Void(Action action) { action(); return null; }
    }

    [Theory]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 2.0f, true, 0u, 0L, true)]
    [InlineData(JobId.Monk, JobRole.MeleeDps, 7548u, 2.0f, true, 0u, 0L, true)]
    [InlineData(JobId.Bard, JobRole.RangedDps, 7548u, 2.0f, true, 0u, 0L, true)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 7559u, 2.0f, true, 0u, 0L, true)]
    [InlineData(JobId.BlackMage, JobRole.MagicDps, 7559u, 2.0f, true, 0u, 0L, true)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 2.0f, false, 0u, 0L, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 0.5f, true, 0u, 0L, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 3.5f, true, 0u, 0L, true)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 4.5f, true, 0u, 0L, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 2.0f, true, 1209u, 4_000L, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 2.0f, true, 2663u, 4_000L, false)]
    [InlineData(JobId.WhiteMage, JobRole.Healer, 7559u, 2.0f, true, 160u, 4_000L, false)]
    [InlineData(JobId.Warrior, JobRole.Tank, 7548u, 2.0f, true, 1209u, 1_500L, true)]
    public void WorldKnockbackUsesRoleAntiKnockbackWhenEnabledAndNotAlreadyImmune(
        JobId job, JobRole role, uint expectedActionId, float knockbackInSeconds,
        bool autoAntiKnockback, uint activeStatusId, long statusRemainingMs, bool expected)
    {
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Role = role, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player")]);
        world.SetCurrentTarget(null);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Ogcd(7548, recastMs: 120_000, rangeYalms: 0) with { Level = 32 },
            SimulatedActionSpec.Ogcd(7559, recastMs: 120_000, rangeYalms: 0) with { Level = 44 }
        ]);
        if (activeStatusId != 0)
            world.SetStatuses([new(world.Player.ObjectId, activeStatusId, world.Player.ObjectId, statusRemainingMs, 0)]);

        var kbIn = knockbackInSeconds;
        var hints = new DelegateWorldHintsProvider((CombatFrame f) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true },
            KnockbackAtMs: float.IsFinite(kbIn) && kbIn >= 0f && kbIn < 30f
                ? f.Header.SampledAtMs + (long)Math.Round(kbIn * 1000f)
                : null));
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoAntiKnockback = autoAntiKnockback }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 连续跑 3 帧：即使第一帧提交仍处于 Submitted 在途态，也不能重复提交第二次。
        for (var i = 0; i < 3; i++)
        {
            world.Advance(100);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
        }

        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        if (expected)
        {
            var attempt = Assert.Single(service.Snapshot.Attempts);
            Assert.Equal(expectedActionId, attempt.ActualId);
            Assert.Equal(world.Player.ObjectId, attempt.TargetObjectId);
            Assert.NotNull(service.Snapshot.HostState.KnockbackAtMs);
        }
        else
        {
            Assert.Empty(service.Snapshot.Attempts);
        }
    }

    [Theory]
    [InlineData(968u, true, null, false, true, null, false)] // 在真实读条前提前预测
    [InlineData(968u, true, 2f, true, true, null, false)]
    [InlineData(968u, true, null, true, true, null, false)]
    [InlineData(968u, true, 8f, true, true, null, true)]
    [InlineData(968u, true, 8f, true, false, null, false)] // 守卫不自行生成候选
    [InlineData(968u, false, 2f, true, true, null, true)] // 同技能但不在圣杖窗口
    [InlineData(1u, true, 2f, true, true, null, true)]
    [InlineData(968u, false, 8f, false, false, "p1", false)]
    [InlineData(968u, false, 2f, true, false, "p1", false)]
    [InlineData(968u, false, 8f, true, false, "p1", true)]
    [InlineData(968u, false, 2f, true, false, "p5", true)]
    public void DsrSanctityChecksTheLiveCastAndDistanceForAutomaticKnockback(
        uint territoryId, bool sanctityStarted, float? distance, bool faithCasting, bool predicted,
        string? timelinePhase, bool expected)
    {
        var world = new SimulatedCombatWorld();
        world.SetHeader(territoryId, 1);
        world.SetPlayer(world.Player with { Job = JobId.Monk, Role = JobRole.MeleeDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var caster = default(EntitySnapshot) with
        {
            ObjectId = 20,
            DataId = 12602,
            Category = CombatEntityCategory.Hostile,
            IsHostile = true,
            IsDead = false,
            PositionYalms = distance is { } x && player.PositionYalms is { } position
                ? position + new Vector3(x, 0, 0)
                : null,
            HitboxRadiusYalms = 1,
        };
        world.SetEntities([new(player, "Player"), new(caster, "Grinnaux")]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { TerritoryId = territoryId });
        world.DeclareRange([SimulatedActionSpec.Ogcd(7548, recastMs: 120_000, rangeYalms: 0) with { Level = 32 }]);

        var knockbackIn = float.MaxValue;
        var hints = new DelegateWorldHintsProvider((CombatFrame f) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = knockbackIn < 30f },
            KnockbackAtMs: float.IsFinite(knockbackIn) && knockbackIn >= 0f && knockbackIn < 30f
                ? f.Header.SampledAtMs + (long)Math.Round(knockbackIn * 1000f)
                : null));
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, AutoAntiKnockback = true }
        };
        var timelineService = new CombatTimelineService();
        if (timelinePhase is { } phase)
        {
            timelineService.Set(new TimelineSchedule(200_000, [], [], [], [], [], new TimelinePhaseGraph(phase,
            [
                new(phase, phase, null, [],
                [
                    new("faith-unmoving", 141_208, 25308, "Faith Unmoving", 3_965, 3_965,
                        TimelineEncounterEventKind.Knockback, TimelineDamageType.Unknown, TimelineEventSeverity.High, phase)
                ], [], [])
            ])));
        }
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), timelineService, new WorldProbe(config, world, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        if (sanctityStarted)
            world.StartNpcCast(caster.ObjectId, 25569, 4_000);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        world.Advance(42_000);
        if (faithCasting)
            world.StartNpcCast(caster.ObjectId, 25308, 2_000);
        if (timelinePhase is { } currentPhase)
            timelineService.SetPhaseState(new TimelinePhaseState(currentPhase, 144_173, 0));
        knockbackIn = predicted ? 1f : float.MaxValue;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.Equal(expected ? 1 : 0, world.ActionRequests);
        Assert.Equal(expected, service.Snapshot.HostState.KnockbackAtMs.HasValue);
        if (expected && territoryId == 968u && (sanctityStarted || timelinePhase == "p1"))
            Assert.Equal(service.Snapshot.HostState.NowMs + 1_900, service.Snapshot.HostState.KnockbackAtMs);
    }

    [Theory]
    [InlineData(25576u, CombatEventKind.CastStarted, 30_000)]
    [InlineData(28650u, CombatEventKind.CastStarted, 15_000)]
    [InlineData(25577u, CombatEventKind.ActionEffect, 15_000)]
    public void DsrSanctityRecoversItsWindowAfterReloadAndClearsItOnCombatExit(
        uint action, CombatEventKind kind, int durationMs)
    {
        const long now = 138_000;
        var cast = default(EntitySnapshot) with { ObjectId = 20, IsCasting = true, CastActionId = action };
        var frame = default(CombatFrame) with
        {
            Header = new(now, 968, 1),
            Encounter = SimulatedCombatWorld.DefaultEncounter,
            Entities = kind == CombatEventKind.CastStarted ? new[] { cast } : ReadOnlyMemory<EntitySnapshot>.Empty,
            Events = kind == CombatEventKind.ActionEffect
                ? new(now - 100, now, default, new CombatEvent[] { new(kind, 20, action, now, 0, 1) })
                : default
        };
        var guard = new DsrSanctityKnockback();
        Assert.True(guard.Observe(in frame, default));
        var later = frame with { Header = frame.Header with { SampledAtMs = now + durationMs }, Events = default };
        Assert.True(guard.Observe(in later, default));
        var expired = later with
        {
            Header = later.Header with { SampledAtMs = now + durationMs + 1 },
            Entities = new EntitySnapshot[]
            {
                default(EntitySnapshot) with { DataId = 12604, InCombat = true, IsTargetable = false, IsDead = false }
            }
        };
        Assert.False(guard.Observe(in expired, default));
        var p5 = new TimelinePhaseState("p5", 1_000, 4);
        Assert.False(guard.Observe(in frame, p5));

        guard = new();
        Assert.True(guard.Observe(in frame, default));
        var betweenPulls = frame with { Encounter = frame.Encounter with { InCombat = false }, Events = default };
        Assert.False(guard.Observe(in betweenPulls, default));
        var nextPull = frame with { Entities = default, Events = default };
        Assert.False(guard.Observe(in nextPull, default));
    }

    [Theory]
    [InlineData(12604u, true)]
    [InlineData(12611u, false)]
    public void DsrSanctityCanRecognizeTheLiveFaithCastWithoutPreviousFrames(uint thordanId, bool expected)
    {
        var frame = default(CombatFrame) with
        {
            Header = new(145_000, 968, 1),
            Encounter = SimulatedCombatWorld.DefaultEncounter,
            Entities = new EntitySnapshot[]
            {
                default(EntitySnapshot) with { DataId = thordanId, IsDead = false },
                default(EntitySnapshot) with { DataId = 12602, IsCasting = true, CastActionId = 25308 }
            }
        };
        var guard = new DsrSanctityKnockback();
        Assert.Equal(expected, guard.Observe(in frame, default));
    }

    [Theory]
    [InlineData(12604u, true, false, false, null, true)]
    [InlineData(12604u, false, false, false, null, false)]
    [InlineData(12604u, true, true, false, null, false)]
    [InlineData(12604u, true, false, true, null, false)]
    [InlineData(12604u, true, null, false, null, false)]
    [InlineData(12604u, true, false, false, "p5", false)]
    [InlineData(12604u, true, false, false, "p1", false)]
    [InlineData(12611u, true, false, false, null, false)]
    [InlineData(12602u, true, false, false, null, false)]
    public void DsrSanctityGuardsBeforeTheCastWithAnActiveUntargetableKingThordan(
        uint dataId, bool inCombat, bool? targetable, bool dead, string? phaseId, bool expected)
    {
        var king = default(EntitySnapshot) with
        {
            DataId = dataId, InCombat = inCombat, IsTargetable = targetable, IsDead = dead
        };
        var frame = default(CombatFrame) with
        {
            Header = new(138_000, 968, 1),
            Encounter = SimulatedCombatWorld.DefaultEncounter,
            Entities = new EntitySnapshot[] { king }
        };
        var guard = new DsrSanctityKnockback();
        Assert.Equal(expected, guard.Observe(in frame, new TimelinePhaseState(phaseId, 60_000, 0)));
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private sealed class DelegateWorldHintsProvider(Func<CombatFrame, WorldHintsFrameOutput> evaluate) : IWorldHintsProvider
    {
        public bool IsActiveFor(in CombatFrame frame) => frame.Encounter is { DutyState: DutyState.InProgress, IsPvp: false };
        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options) => evaluate(frame);
    }

    [Theory]
    [InlineData(7419u, 800f)]   // 黑魔：魔纹步
    [InlineData(155u, 800f)]    // 黑魔：以太步
    [InlineData(7386u, 800f)]   // 战士：猛攻
    [InlineData(25753u, 1150f)] // 战士：蛮荒崩裂
    [InlineData(16461u, 800f)]  // 骑士：干预突进（调停）
    [InlineData(36926u, 800f)]  // 暗黑骑士：暗影步
    [InlineData(36934u, 800f)]  // 绝枪战士：弹道突进
    [InlineData(92u, 800f)]     // 龙骑士：跳跃（CanonicalId）
    [InlineData(16478u, 800f)]  // 龙骑士：高跳
    [InlineData(94u, 800f)]     // 龙骑士：回避跳跃
    [InlineData(36951u, 800f)]  // 龙骑士：飞龙滑翔
    [InlineData(25762u, 800f)]  // 武僧：疾风极意突进（Thunderclap）
    [InlineData(25777u, 800f)]  // 忍者：月影雷兽爪
    [InlineData(7492u, 800f)]   // 武士：必杀剑·晓天
    [InlineData(7493u, 800f)]   // 武士：必杀剑·夜天
    [InlineData(24401u, 800f)]  // 钐镰客：地狱入境
    [InlineData(24402u, 800f)]  // 钐镰客：地狱出境
    [InlineData(24403u, 800f)]  // 钐镰客：回退
    [InlineData(34646u, 800f)]  // 蝰蛇剑士：蛇行
    [InlineData(16010u, 800f)]  // 舞者：速行步
    [InlineData(7506u, 800f)]   // 赤魔法师：短兵相接
    [InlineData(7515u, 800f)]   // 赤魔法师：移转
    [InlineData(16527u, 600f)]  // 赤魔法师：交剑（原地技能保持 600ms）
    [InlineData(25835u, 750f)]  // 召唤师：深红旋风
    [InlineData(18325u, 900f)]  // 青魔法师：正义飞踢
    [InlineData(49235u, 800f)]  // 诗人：4级巧力之宝药
    public void JobCatalogExposesIntrinsicAnimationLockForMovementAndSpecialActions(uint actionId, float expectedLockMs)
    {
        Assert.True(JobCatalog.TryGetAnimationLockMs(actionId, out var lockMs));
        Assert.Equal(expectedLockMs, lockMs);
    }

    [Fact]
    public void MovementOgcdWith800MsAnimationLockClosesSubsequentWeaveWindowUntilFullLockElapses()
    {
        const uint betweenTheLinesId = 7419u;
        const uint followupOgcdId = 25796u;
        var scheduler = new CombatScheduler();
        var host = new Host();
        var betweenTheLines = Intent(betweenTheLinesId);
        var followup = Intent(followupOgcdId);

        using var rotation = new ScriptedRotation(
            [new("ogcd", ResolverLane.Ogcd)],
            [
                ResolverResult.Execute(betweenTheLines),
                ResolverResult.Execute(followup),
                ResolverResult.Execute(followup),
                ResolverResult.Execute(followup)
            ]);

        // 100ms 提交魔纹步（固有锁 800ms），此时剩余 GCD 1500ms。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 1_500, animationLock: 0), host, rotation, true, false), nowMs: 100);
        Assert.Single(scheduler.Attempts);
        Assert.Equal(betweenTheLinesId, scheduler.Attempts[0].ActualId);

        // 切换到后续 oGCD；即便游戏读数尚未回包（0）或只报 600ms，调度窗口仍按 800ms 剩余锁（790ms）估算：
        // (1490 - 790 - 80 - 100) / 600 = 0，不允许误开第二插或放行后续请求。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(110, gcd: 1_490, animationLock: 600), host, rotation, true, false), nowMs: 110);
        Assert.Equal(790L, scheduler.LastWindow.AnimationLockRemainingMs);
        Assert.Equal(0, scheduler.LastWindow.WeavesThatFit);
        Assert.False(scheduler.LastWindow.OgcdQueueOpen);
        Assert.False(scheduler.LastWindow.CanSubmitOgcd);
        Assert.Equal(600f, scheduler.LastHostState.AnimationLockMs);
        Assert.Single(scheduler.Attempts);

        // 700ms（已过 600ms，客户读数已归 0；魔纹步本身 ActionEffect 已落盘）：距 800ms 仍差 200ms，不能提前放行后续请求。
        WithFrame(
            frame => scheduler.ExecuteFrame(frame, State(700, gcd: 900, animationLock: 0), host, rotation, true, false),
            [new CombatEvent(CombatEventKind.ActionEffect, 7, betweenTheLinesId, 650, 2, 1)],
            nowMs: 700);
        Assert.Equal(200L, scheduler.LastWindow.AnimationLockRemainingMs);
        Assert.False(scheduler.LastWindow.OgcdQueueOpen);
        Assert.False(scheduler.LastWindow.CanSubmitOgcd);
        Assert.Equal(0f, scheduler.LastHostState.AnimationLockMs);
        Assert.Single(scheduler.Attempts);

        // 900ms（800ms 锁已满）且下一轮有足够 GCD 余量（1100ms）：窗口恢复开放并顺利提交后续能力技。
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(900, gcd: 1_100, animationLock: 0), host, rotation, true, false), nowMs: 900);
        Assert.Equal(0L, scheduler.LastWindow.AnimationLockRemainingMs);
        Assert.True(scheduler.LastWindow.OgcdQueueOpen);
        Assert.Equal(2, scheduler.Attempts.Count);
        Assert.Equal(followupOgcdId, scheduler.Attempts[1].ActualId);
    }

    [Fact]
    public void RejectedMovementOgcdClearsPredictedAnimationLockImmediately()
    {
        const uint betweenTheLinesId = 7419u;
        var scheduler = new CombatScheduler();
        var host = new Host();
        var betweenTheLines = Intent(betweenTheLinesId);
        using var rotation = new TestRotation(betweenTheLines);

        WithFrame(frame => scheduler.ExecuteFrame(frame, State(100, gcd: 2_000, animationLock: 0), host, rotation, true, false), nowMs: 100);
        Assert.Equal(700L, scheduler.CalculateWindow(State(200, gcd: 1_900, animationLock: 0)).AnimationLockRemainingMs);

        // 服务端拒绝该次请求后，预测锁立即释放，后续帧不继续阻塞。
        var rejected = new CombatEvent(CombatEventKind.ActionRejected, 7, betweenTheLinesId, 210, 2, 1, ErrorCode: ContractErrorCode.RequestNotAccepted);
        WithFrame(frame => scheduler.ExecuteFrame(frame, State(210, gcd: 1_890, animationLock: 0), host, null, true, false), [rejected], 210);
        Assert.Equal(0L, scheduler.LastWindow.AnimationLockRemainingMs);
        Assert.True(scheduler.LastWindow.OgcdQueueOpen);
    }

    private static ICallGateSubscriber<T> Gate<T>(Func<T> invoke) =>
        DispatchProxyStub.Create<ICallGateSubscriber<T>>((method, _) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

    [Fact]
    public void MovementCastInterruptActivatesCastSettleHoldBlocksCastsAllowsInstantsAndResumesAfterHold()
    {
        const uint castSpellId = 90001u;
        const uint instantSpellId = 90002u;
        const uint ogcdSpellId = 90003u;
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(castSpellId, castMs: 1_500, recastMs: 2_500, rangeYalms: 25),
            SimulatedActionSpec.Gcd(instantSpellId, castMs: 0, recastMs: 2_500, rangeYalms: 25, animationLockMs: 50f),
            SimulatedActionSpec.Ogcd(ogcdSpellId, recastMs: 30_000, rangeYalms: 25)
        ]);

        BattleCastRead? activeCast = new BattleCastRead(castSpellId, 1, enemyId, false);
        long? castRemainingMs = 1_500;
        var moving = false;
        var queuedDecision = 0; // 0=cast, 1=instant, 2=ogcd

        var actions = WrapWorldActionWithCast(world, () => activeCast, _ => true);
        var source = new OverrideSnapshotSource(world, () => activeCast, () => castRemainingMs, () => moving);
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), source, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));

        var catalog = new ActionCatalog([
            new(new("cast"), ContractActionKind.Gcd, castSpellId, ActionTargetCompatibility.Hostile, false),
            new(new("instant"), ContractActionKind.Gcd, instantSpellId, ActionTargetCompatibility.Hostile, false),
            new(new("ogcd"), ContractActionKind.Ogcd, ogcdSpellId, ActionTargetCompatibility.Hostile, false)
        ]);
        using var rotation = InstallTestRotation(
            service,
            catalog,
            (_, _) => queuedDecision switch
            {
                0 => ResolverResult.Execute(new(new("cast"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test")),
                1 => ResolverResult.Execute(new(new("instant"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test")),
                _ => ResolverResult.NoDecision
            },
            (_, _) => queuedDecision == 2
                ? ResolverResult.Execute(new(new("ogcd"), ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.CurrentTarget, Source: "test"))
                : ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // t=100: 玩家处于读条中。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.PublishDiagnostics.PublishedFrames == 1,
            $"Frame 1 skipped={service.Snapshot.PublishDiagnostics.SkippedFrames} noPlayer={service.Snapshot.PublishDiagnostics.SkippedNoPlayer} sampler={service.Snapshot.PublishDiagnostics.SkippedActionSamplerFault} src={service.Snapshot.PublishDiagnostics.SkippedSourceFault}");
        Assert.True(service.Snapshot.HostState.IsCasting, "Frame 1 should be casting");
        Assert.False(service.Snapshot.HostState.HoldCasts);

        // t=200: 移动打断读条 -> 立即激活 500ms CastSettleHold（至 700ms），记录 Movement 归因，暂缓新读条。
        activeCast = null;
        castRemainingMs = null;
        moving = true;
        queuedDecision = 0;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.PublishDiagnostics.PublishedFrames == 2,
            $"Frame 2 skipped={service.Snapshot.PublishDiagnostics.SkippedFrames} noPlayer={service.Snapshot.PublishDiagnostics.SkippedNoPlayer} sampler={service.Snapshot.PublishDiagnostics.SkippedActionSamplerFault} src={service.Snapshot.PublishDiagnostics.SkippedSourceFault}");
        Assert.True(service.Snapshot.HostState.HoldCasts,
            $"HoldCasts=false nowMs={service.Snapshot.HostState.NowMs} cancel={service.Snapshot.Verdicts.LastCastCancel} diag={string.Join(';', service.Snapshot.Diagnostics)}");
        Assert.Equal(CastCancelReason.Movement, service.Snapshot.Verdicts.LastCastCancel?.Reason);
        Assert.Equal(castSpellId, service.Snapshot.Verdicts.LastCastCancel?.ActionId);
        Assert.Equal(enemyId, service.Snapshot.Verdicts.LastCastCancel?.TargetObjectId);
        Assert.Equal(0, world.ActionRequests);
        Assert.True(service.Snapshot.Verdicts.LastCastBlock?.CastSettleHold);

        // t=250（窗口内，已停步）：新读条仍受阻，但瞬发 GCD 放行。
        moving = false;
        queuedDecision = 1;
        world.Advance(50);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.HoldCasts);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(instantSpellId, world.LastActionId);

        // t=350（窗口内，动画锁已解、GCD 转动中）：oGCD 放行。
        queuedDecision = 2;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.HoldCasts);
        Assert.Equal(2, world.ActionRequests);
        Assert.Equal(ogcdSpellId, world.LastActionId);

        // t=650（窗口尚未到期）仍保持 HoldCasts；t=700 防抖窗恰好到期解除。
        queuedDecision = 0;
        world.Advance(300);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.HoldCasts);
        world.Advance(50);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.HoldCasts);

        // t=2800（GCD 也已转好）：恢复允许读条；读条技能在开始读条时记录 LastActionId 与 CurrentCastingActionId，ActionRequests 在读条完成时再结算。
        world.Advance(2_100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.HoldCasts);
        Assert.Equal(2, world.ActionRequests);
        Assert.Equal(castSpellId, world.CurrentCastingActionId());
        Assert.Equal(castSpellId, world.LastActionId);

        // 坐骑/任务道具被打断不触发防抖窗与断条归因。
        activeCast = new BattleCastRead(1, 13, 0, IsMountOrEventItem: true);
        castRemainingMs = 1_500;
        moving = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        activeCast = null;
        castRemainingMs = null;
        moving = true;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.HoldCasts);
        Assert.Equal(CastCancelReason.Movement, service.Snapshot.Verdicts.LastCastCancel?.Reason);
        Assert.Equal(castSpellId, service.Snapshot.Verdicts.LastCastCancel?.ActionId);

        // CastSettleHoldMs = 0 时关闭防抖窗；自然完成（已过结束时间）也不触发防抖窗。
        config.CombatRoutine.CastSettleHoldMs = 0;
        activeCast = new BattleCastRead(castSpellId, 1, enemyId, false);
        castRemainingMs = 1_500;
        moving = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        activeCast = null;
        castRemainingMs = null;
        moving = true;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.HoldCasts);

        config.CombatRoutine.CastSettleHoldMs = 500;
        activeCast = new BattleCastRead(castSpellId, 1, enemyId, false);
        castRemainingMs = 200;
        moving = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        activeCast = null;
        castRemainingMs = null;
        moving = true;
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.HoldCasts);
    }

    [Fact]
    public void CancelCastOnDeadTargetCancelsNonRaiseOnDeadTargetAndDuplicateRaiseWith148Or1140()
    {
        const uint fire4Id = 3577u;
        const uint whmRaiseId = 125u;
        const uint rdmVerraiseId = 7523u;
        const ulong enemyId = 7UL;
        const ulong allyId = 8UL;

        var world = new SimulatedCombatWorld();
        var cancelCalls = new List<ulong>();
        BattleCastRead? activeCast = null;
        var actions = WrapWorldActionWithCast(world, () => activeCast, id =>
        {
            cancelCalls.Add(id);
            return true;
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, CancelCastOnDeadTarget = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 1. 非复活读条期间目标死亡 -> 打断，归因 TargetDead。
        var deadEnemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { IsDead = true, CurrentHp = 0 };
        var deadAlly = CombatRoutineServiceFixture.Member(allyId, 0) with { IsDead = true, CurrentHp = 0 };
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        world.SetEntities([new(player, "Player"), new(deadEnemy, "DeadEnemy"), new(deadAlly, "DeadAlly")]);
        activeCast = new BattleCastRead(fire4Id, 1, enemyId, false);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Single(cancelCalls);
        Assert.Equal(CastCancelReason.TargetDead, service.Snapshot.Verdicts.LastCastCancel?.Reason);
        Assert.Equal(fire4Id, service.Snapshot.Verdicts.LastCastCancel?.ActionId);

        // 2. 复活读条目标仍死亡且无 148/1140 -> 不打断。
        activeCast = new BattleCastRead(whmRaiseId, 1, allyId, false);
        world.Advance(10);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Single(cancelCalls);

        // 3. 复活读条期间目标获得状态 148 -> 打断，归因 DuplicateRaise。
        world.SetStatuses([new(allyId, 148, 99, 60_000, 0)]);
        world.Advance(10);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(2, cancelCalls.Count);
        Assert.Equal(CastCancelReason.DuplicateRaise, service.Snapshot.Verdicts.LastCastCancel?.Reason);

        // 4. 赤魔复活读条期间目标持有副本特殊复活状态 1140 -> 打断，归因 DuplicateRaise。
        world.SetStatuses([new(allyId, 1140, 99, 60_000, 0)]);
        activeCast = new BattleCastRead(rdmVerraiseId, 1, allyId, false);
        world.Advance(10);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, cancelCalls.Count);
        Assert.Equal(CastCancelReason.DuplicateRaise, service.Snapshot.Verdicts.LastCastCancel?.Reason);

        // 5. 复活读条期间目标已恢复存活（IsDead == false）-> 打断，归因 DuplicateRaise。
        world.SetStatuses([]);
        var aliveAlly = deadAlly with { IsDead = false, CurrentHp = 50_000 };
        world.SetEntities([new(player, "Player"), new(deadEnemy, "DeadEnemy"), new(aliveAlly, "AliveAlly")]);
        activeCast = new BattleCastRead(whmRaiseId, 1, allyId, false);
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(4, cancelCalls.Count);

        // 6. 坐骑 / 任务道具读条指向死目标不误断、不覆盖归因。
        activeCast = new BattleCastRead(whmRaiseId, 13, enemyId, IsMountOrEventItem: true);
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(4, cancelCalls.Count);

        // 7. 关闭 CancelCastOnDeadTarget 后不触发断条。
        config.CombatRoutine.CancelCastOnDeadTarget = false;
        activeCast = new BattleCastRead(fire4Id, 1, enemyId, false);
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(4, cancelCalls.Count);
    }

    [Fact]
    public void SimulatedCombatWorldRecordsCastTargetObjectIdInReadCurrentCast()
    {
        var world = new SimulatedCombatWorld();
        const uint castSpellId = 3577u;
        const ulong targetId = 7UL;
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(targetId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.DeclareRange([SimulatedActionSpec.Gcd(castSpellId, castMs: 1_500, recastMs: 2_500, rangeYalms: 25)]);
        var result = world.TryUseAction(castSpellId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(targetId));

        Assert.True(result.Succeeded, result.FailureReason);
        var cast = world.ReadCurrentCast();
        Assert.NotNull(cast);
        Assert.Equal(castSpellId, cast.Value.ActionId);
        Assert.Equal(targetId, cast.Value.TargetObjectId);
        Assert.False(cast.Value.IsMountOrEventItem);
    }

    [Fact]
    public void EarlierActionEffectSuppressesFalseManualOrOtherCancelWhenCastbarDisappearsEarly()
    {
        var world = new SimulatedCombatWorld();
        const uint castSpellId = 3577u;
        const ulong enemyId = 7UL;
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });

        BattleCastRead? activeCast = new BattleCastRead(castSpellId, 1, enemyId, false);
        long? castRemainingMs = 1_000;
        CombatEvent[]? injectedEvents = null;

        var actions = WrapWorldActionWithCast(world, () => activeCast, _ => true);
        var source = new OverrideSnapshotSource(world, () => activeCast, () => castRemainingMs, () => false, () => injectedEvents);
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), source, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 帧 1：开始读条（预计结束时刻 t+1000ms）。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.Snapshot.Verdicts.LastCastCancel);

        // 帧 2：读条栏仍在，但服务器 ActionEffect 已先到。
        injectedEvents =
        [
            new CombatEvent(CombatEventKind.ActionEffect, world.Player.ObjectId, castSpellId, world.MonotonicTimeMs + 100, 2, 1, enemyId)
        ];
        castRemainingMs = 500;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.Snapshot.Verdicts.LastCastCancel);

        // 帧 3：读条栏在预计结束前消失且本帧已无事件 -> 不得误判为 ManualOrOther 断条。
        injectedEvents = null;
        activeCast = null;
        castRemainingMs = null;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.Snapshot.Verdicts.LastCastCancel);
    }

    [Theory]
    [InlineData(-254, 32)]
    [InlineData(-33, 362)]
    [InlineData(0, 400)]
    [InlineData(15, 329)]
    public void BlizzardEffectAroundTargetDeathConfirmsOnceDespiteLingeringCastBar(int effectOffsetMs, int remainingAtDeathMs)
    {
        using var cast = new BlizzardCastFixture();
        var untilDeathMs = 1_984 - remainingAtDeathMs;
        if (effectOffsetMs < 0)
        {
            cast.Tick(untilDeathMs + effectOffsetMs, remainingAtDeathMs - effectOffsetMs, effectTarget: 7);
            untilDeathMs = -effectOffsetMs;
        }
        cast.Tick(untilDeathMs, remainingAtDeathMs, dead: true, effectTarget: effectOffsetMs == 0 ? 7UL : null);
        Assert.Equal(effectOffsetMs > 0 ? ActionAttemptState.Submitted : ActionAttemptState.Confirmed, cast.AttemptState);
        if (effectOffsetMs > 0)
        {
            cast.EndCombat();
            cast.Tick(effectOffsetMs, remainingAtDeathMs - effectOffsetMs, dead: true, effectTarget: 7);
        }
        Assert.Equal(ActionAttemptState.Confirmed, cast.AttemptState);
        if (remainingAtDeathMs > 203)
            cast.Tick(203 - Math.Max(effectOffsetMs, 0), remainingAtDeathMs - 203, dead: true);
        cast.Tick(15, null, dead: true);
        Assert.Equal(0, cast.CancelCalls);
        Assert.Null(cast.Service.Snapshot.Verdicts.LastCastCancel);
        Assert.Equal(ActionAttemptState.Confirmed, cast.AttemptState);
    }

    [Theory]
    [InlineData(8, true, false)]
    [InlineData(4, false, false)]
    [InlineData(7, true, true)]
    [InlineData(4, false, true)]
    public void BlizzardEffectAfterTargetDeathSurvivesShortFrames(int frameMs, bool visible, bool endCombat)
    {
        using var cast = new BlizzardCastFixture();
        cast.Tick(1_655, 329, dead: true);
        if (endCombat)
            cast.EndCombat();

        var elapsed = 0;
        while (elapsed + frameMs < 15)
        {
            elapsed += frameMs;
            cast.Tick(frameMs, visible ? 329 - elapsed : null, dead: true);
            Assert.Equal(ActionAttemptState.Submitted, cast.AttemptState);
        }
        cast.Tick(15 - elapsed, visible ? 314 : null, dead: true, effectTarget: 7);
        cast.Tick(17, null, dead: true);

        Assert.Equal(ActionAttemptState.Confirmed, cast.AttemptState);
        Assert.Equal(0, cast.CancelCalls);
        Assert.Null(cast.Service.Snapshot.Verdicts.LastCastCancel);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TargetDeathWithoutEffectStillSettlesAfterShortFrames(bool visible)
    {
        using var cast = new BlizzardCastFixture();
        cast.Tick(1_655, 329, dead: true);
        cast.EndCombat();
        cast.Tick(8, visible ? 321 : null, dead: true);
        Assert.Equal(ActionAttemptState.Submitted, cast.AttemptState);
        cast.Tick(8, visible ? 313 : null, dead: true);

        Assert.Equal(ActionAttemptState.Cancelled, cast.AttemptState);
        Assert.Equal(visible ? 1 : 0, cast.CancelCalls);
        Assert.Equal(CastCancelReason.TargetDead, cast.Service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Theory]
    [InlineData(7UL, ActionAttemptState.Confirmed)]
    [InlineData(8UL, ActionAttemptState.Cancelled)]
    public void BlizzardRequiresMatchingTargetWhenCastBarDisappearsAfterTargetDeath(ulong effectTarget, ActionAttemptState expected)
    {
        using var cast = new BlizzardCastFixture();
        cast.Tick(1_584, 400, dead: true);
        Assert.Equal(ActionAttemptState.Submitted, cast.AttemptState);
        cast.Tick(15, null, dead: true, effectTarget: effectTarget);
        Assert.Equal(expected, cast.AttemptState);
        Assert.Equal(0, cast.CancelCalls);
        Assert.Equal(expected == ActionAttemptState.Cancelled ? CastCancelReason.TargetDead : (CastCancelReason?)null,
            cast.Service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Theory]
    [InlineData(1_200)]
    [InlineData(400)]
    public void DeadTargetStillCancelsBlizzardWithoutMatchingEffect(int remainingMs)
    {
        using var cast = new BlizzardCastFixture();
        cast.Tick(1_984 - remainingMs, remainingMs, dead: true, effectTarget: 8);
        if (remainingMs == 400)
        {
            Assert.Equal(0, cast.CancelCalls);
            Assert.Equal(ActionAttemptState.Submitted, cast.AttemptState);
            cast.Tick(15, remainingMs - 15, dead: true);
        }
        Assert.Equal(1, cast.CancelCalls);
        Assert.Equal(CastCancelReason.TargetDead, cast.Service.Snapshot.Verdicts.LastCastCancel?.Reason);
        Assert.Equal(ActionAttemptState.Cancelled, cast.AttemptState);
    }

    [Theory]
    [InlineData(7UL, 1_200)]
    [InlineData(8UL, 385)]
    public void ConfirmedBlizzardDoesNotProtectAnotherCastOnADeadTarget(ulong targetId, int remainingMs)
    {
        using var cast = new BlizzardCastFixture();
        cast.Tick(1_584, 400, effectTarget: 7);
        Assert.Equal(ActionAttemptState.Confirmed, cast.AttemptState);
        cast.Tick(15, remainingMs, targetId, dead: true);
        cast.Tick(15, remainingMs - 15, targetId, dead: true);
        Assert.Equal(1, cast.CancelCalls);
        Assert.Equal(targetId, cast.Service.Snapshot.Verdicts.LastCastCancel?.TargetObjectId);
        Assert.Equal(ActionAttemptState.Confirmed, cast.AttemptState);
    }

    [Theory]
    [InlineData(7UL, ActionAttemptState.Confirmed)]
    [InlineData(8UL, ActionAttemptState.Cancelled)]
    public void BlizzardIIUsesTheAnimationTargetWhenTheFirstHitIsAnotherEnemy(ulong animationTarget, ActionAttemptState expected)
    {
        using var cast = new BlizzardCastFixture(new AreaEffectCapture(animationTarget));
        cast.Tick(2_590, 400, dead: true);
        cast.Tick(8, 392, dead: true);
        cast.Tick(7, 385, dead: true, effectTarget: 8);

        Assert.Equal(expected, cast.AttemptState);
        Assert.Equal(expected == ActionAttemptState.Confirmed ? 0 : 1, cast.CancelCalls);
    }

    [Theory]
    [InlineData(7UL, true, true, ActionAttemptState.Confirmed)]
    [InlineData(8UL, true, true, ActionAttemptState.Cancelled)]
    [InlineData(8UL, true, false, ActionAttemptState.Cancelled)]
    [InlineData(8UL, false, true, ActionAttemptState.Cancelled)]
    [InlineData(0UL, true, true, ActionAttemptState.Confirmed)]
    public void BlizzardIIKeepsSubmittedHostilityWhenTheTargetBecomesUnattackable(
        ulong animationTarget, bool hostileAtCastStart, bool visible, ActionAttemptState expected)
    {
        using var cast = new BlizzardCastFixture(new AreaEffectCapture(animationTarget), hostileAtCastStart);
        cast.Tick(2_590, 400, dead: true, hostile: false);
        cast.Tick(8, 392, dead: true, hostile: false);
        cast.Tick(7, visible ? 385 : null, dead: true, effectTarget: 8, hostile: false);

        Assert.Equal(expected, cast.AttemptState);
        Assert.Equal(visible && expected == ActionAttemptState.Cancelled ? 1 : 0, cast.CancelCalls);
        Assert.Equal(expected == ActionAttemptState.Cancelled ? CastCancelReason.TargetDead : (CastCancelReason?)null,
            cast.Service.Snapshot.Verdicts.LastCastCancel?.Reason);
    }

    [Theory]
    [InlineData(7UL, 1)]
    [InlineData(8UL, 0)]
    public void ManualBlizzardIIUsesHostilityFromCastStartAfterSwitchingTargets(ulong animationTarget, int expectedCancels)
    {
        using var cast = new BlizzardCastFixture(new AreaEffectCapture(animationTarget));
        cast.Tick(10, null);
        cast.Tick(10, 2_980, targetId: 8);
        cast.Tick(2_580, 400, targetId: 8, dead: true, hostile: false);
        cast.Tick(15, 385, targetId: 8, dead: true, effectTarget: 8, hostile: false);

        Assert.Equal(7UL, Assert.Single(cast.Service.Snapshot.Attempts).TargetObjectId);
        Assert.Equal(expectedCancels, cast.CancelCalls);
    }

    private sealed class AreaEffectCapture(ulong animationTarget) : IMemApiCombatEventCapture, IActionEffectTargetSource
    {
        public void Start() { }
        public void Stop() { }
        public void AdvancePublished(int count) { }
        public int CopyPendingEvents(Span<CombatEvent> destination, out bool overflowed)
        {
            overflowed = false;
            return 0;
        }

        public ReadOnlySpan<ulong> GetActionEffectTargets(in CombatEvent effect, out ulong animationTargetId)
        {
            animationTargetId = animationTarget;
            return [8UL, 7UL];
        }
    }

    private sealed class BlizzardCastFixture : IDisposable
    {
        private readonly uint _actionId;
        private readonly SimulatedCombatWorld _world = new();
        private readonly RecordingDispatcher _dispatcher = new();
        private readonly TimelineInterpreter _timeline = new();
        private readonly CombatRoutineHotkeys _hotkeys;
        private readonly IDisposable _rotation;
        private BattleCastRead? _cast;
        private long? _remainingMs;
        private CombatEvent[]? _events;

        public CombatRoutineService Service { get; }
        public int CancelCalls { get; private set; }
        public ActionAttemptState AttemptState => Assert.Single(Service.Snapshot.Attempts).State;

        public BlizzardCastFixture(AreaEffectCapture? areaEffect = null, bool hostileAtCastStart = true)
        {
            var action = areaEffect is null ? BlackMageActions.Blizzard : BlackMageActions.BlizzardII;
            var castMs = areaEffect is null ? 1_994 : 3_000;
            _actionId = action.CanonicalId;
            _hotkeys = CreateHotkeys(_dispatcher);
            _world.SetPlayer(_world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 12 });
            _world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
            _world.DeclareRange([SimulatedActionSpec.Gcd(_actionId, castMs: castMs, recastMs: 2_490, rangeYalms: 25)]);
            var actions = WrapWorldActionWithCast(_world, () => _cast, _ => { CancelCalls++; return true; });
            var source = new OverrideSnapshotSource(_world, () => _cast, () => _remainingMs, () => false, () => _events);
            var config = new Configuration
            {
                Probe = new ProbeSettings { Enabled = false },
                CombatRoutine = new CombatRoutineSettings { IsEnabled = true, CancelCastOnDeadTarget = true }
            };
            var auras = CombatRoutineServiceStubs.Aura();
            Service = CombatRoutineTestHost.Create(
                actions, auras, CombatRoutineServiceStubs.Client(), source, config, CombatRoutineServiceStubs.PluginInterface(),
                new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras), eventCapture: areaEffect);
            var catalog = new ActionCatalog([action]);
            _rotation = InstallTestRotation(Service, catalog,
                (_, _) => _world.LastActionId == 0
                    ? ResolverResult.Execute(new(action.Key, action.Kind, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test"))
                    : ResolverResult.NoDecision,
                (_, _) => ResolverResult.NoDecision);
            Tick(100, null);
            Assert.Equal(ActionAttemptState.Submitted, AttemptState);
            Tick(10, castMs - 10, hostile: hostileAtCastStart);
        }

        public void EndCombat() => _world.SetEncounter(_world.Encounter with { InCombat = false });

        public void Tick(long elapsedMs, long? remainingMs, ulong targetId = 7, bool dead = false,
            ulong? effectTarget = null, bool hostile = true)
        {
            _world.Advance(elapsedMs);
            Assert.True(_world.TryReadLiveEntity(_world.Player.ObjectId, out var player));
            var enemy = CombatRoutineServiceFixture.Enemy(targetId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
            if (dead)
                enemy = enemy with { IsDead = true, CurrentHp = 0 };
            if (!hostile)
                enemy = enemy with { Category = CombatEntityCategory.Friendly, IsHostile = false };
            _world.SetEntities([new(player, "Player"), new(enemy, "Enemy")]);
            _world.SetCurrentTarget(targetId);
            _cast = remainingMs.HasValue ? new BattleCastRead(_actionId, 1, targetId, false) : null;
            _remainingMs = remainingMs;
            _events = effectTarget.HasValue
                ? [new CombatEvent(CombatEventKind.ActionEffect, _world.Player.ObjectId, _actionId, _world.MonotonicTimeMs, 2, 1, effectTarget)]
                : null;
            Service.ProcessFrame(_hotkeys, _timeline, _dispatcher);
        }

        public void Dispose()
        {
            _rotation.Dispose();
            Service.Dispose();
        }
    }

    private static IMemApiAction WrapWorldActionWithCast(
        SimulatedCombatWorld world,
        Func<BattleCastRead?> readCast,
        Func<ulong, bool> onTryCancelCast)
    {
        IMemApiAction api = world;
        return DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => readCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => readCast()?.ActionId ?? 0u,
            nameof(IMemApiAction.TryCancelCast) => onTryCancelCast((ulong)args![0]!),
            nameof(IMemApiAction.IsUnlocked) => api.IsUnlocked((uint)args![0]!),
            nameof(IMemApiAction.IsLevelEnough) => api.IsLevelEnough((uint)args![0]!),
            nameof(IMemApiAction.IsReady) => api.IsReady((uint)args![0]!),
            nameof(IMemApiAction.IsReadyOnTarget) => api.IsReadyOnTarget((uint)args![0]!, (ulong)args[1]!),
            nameof(IMemApiAction.CanQueueGcd) => api.CanQueueGcd((uint)args![0]!, (float)args[1]!, (ulong)args[2]!),
            nameof(IMemApiAction.IsActionOffCooldown) => api.IsActionOffCooldown((uint)args![0]!),
            nameof(IMemApiAction.IsResourceSufficient) => api.IsResourceSufficient((uint)args![0]!),
            nameof(IMemApiAction.GetGCDDurationMs) => api.GetGCDDurationMs(),
            nameof(IMemApiAction.GetRemainingGCDMs) => api.GetRemainingGCDMs(),
            "get_AnimationLock" => api.AnimationLock,
            nameof(IMemApiAction.GetCooldownMs) => api.GetCooldownMs((uint)args![0]!),
            nameof(IMemApiAction.GetCastTimeMs) => api.GetCastTimeMs((uint)args![0]!),
            nameof(IMemApiAction.GetActionRange) => api.GetActionRange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionChange) => api.CheckActionChange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionRange) => api.CheckActionRange((uint)args![0]!, (ResolvedActionTarget)args[1]!),
            nameof(IMemApiAction.RecastGroup) => api.RecastGroup((uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => api.TryUseAction((uint)args![0]!, (NativeActionKind)args[1]!, (ResolvedActionTarget)args[2]!),
            nameof(IMemApiAction.ReadActionSequence) => api.ReadActionSequence(),
            nameof(IMemApiAction.ReadActionQueue) => api.ReadActionQueue(),
            nameof(IMemApiAction.ReadCombo) => api.ReadCombo(),
            nameof(IMemApiAction.ReadPhantomActions) => api.ReadPhantomActions(),
            nameof(IMemApiAction.SuppressCombatActions) => Void(() => api.SuppressCombatActions((ulong)args![0]!)),
            nameof(IMemApiAction.PulseHotbarAction) => Void(() => api.PulseHotbarAction((uint)args![0]!)),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        static object? Void(Action action) { action(); return null; }
    }

    private sealed class OverrideSnapshotSource(
        SimulatedCombatWorld inner,
        Func<BattleCastRead?> readCast,
        Func<long?> readCastRemaining,
        Func<bool> readMoving,
        Func<CombatEvent[]?>? extraEvents = null) : ICombatFrameSnapshotSource
    {
        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);

        public PlayerSnapshot? ReadPlayer()
        {
            var player = inner.ReadPlayer();
            var cast = readCast();
            return player is { } p
                ? p with
                {
                    IsMoving = readMoving(),
                    IsCasting = cast is not null,
                    CastActionId = cast?.ActionId,
                    CastRemainingMs = readCastRemaining()
                }
                : null;
        }

        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) => inner.TryReadCurrentTarget(out target);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) => inner.TryCopyEntities(destination, out count);
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) => inner.TryCopyParty(destination, out count);
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) => inner.TryCopyStatuses(destination, out count);
        public bool TryReadGauge(out JobGaugePayload gauge) => inner.TryReadGauge(out gauge);
        public bool TryReadEncounter(out EncounterSnapshot encounter) => inner.TryReadEncounter(out encounter);
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
            => inner.TryCopyActionStates(entries, destination, out count);
        public bool SupportsEnemyList => inner.SupportsEnemyList;
        public bool TryCopyEnemyList(Span<EnemyListEntry> destination, out int count) => inner.TryCopyEnemyList(destination, out count);
        public void OnPublished() => inner.OnPublished();
        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            var count = inner.CopyEvents(windowStartMs, windowEndMs, destination, out loss);
            if (extraEvents?.Invoke() is { } extra)
            {
                var toCopy = Math.Min(extra.Length, destination.Length - count);
                extra.AsSpan(0, toCopy).CopyTo(destination[count..]);
                count += toCopy;
            }
            return count;
        }
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity) => inner.TryReadLiveEntity(objectId, out entity);
    }

    private static IDisposable InstallTestRotation(
        CombatRoutineService service,
        ActionCatalog catalog,
        ResolverCallback resolveGcd,
        ResolverCallback resolveOgcd)
    {
        var sessionKey = PackageSessionKey.Create("cast-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "gcd", resolveGcd)
            .Resolver(ResolverLane.Ogcd, "ogcd", resolveOgcd)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("cast.test.package"), new RotationId("cast.test.rotation")),
            "cast-test",
            "test",
            [JobId.BlackMage],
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
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("cast-test", "cast-test.dll", proxy, ui, metadata.Identity, sessionKey));
        return proxy;
    }

    [Fact]
    public void HostReadsWeaveSafetyMarginPreferenceIntoExecutionWindow()
    {
        var world = new SimulatedCombatWorld();
        var safetyMargin = 100d;
        var session = DispatchProxyStub.Create<IRotationUiSession>((method, args) => method.Name switch
        {
            nameof(IRotationUiSession.ReadPreference) when (HostPreferenceKey)args![0]! == HostPreferenceKey.WeaveSafetyMarginMs =>
                new HostPreferenceRead(HostPreferenceReadKind.Found, SettingValue.FromFiniteDouble(safetyMargin)),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var uiService = DispatchProxyStub.Create<IRotationUiService>((method, _) => method.Name switch
        {
            "get_" + nameof(IRotationUiService.Current) => session,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.GetRemainingGCDMs) => 690f,
            nameof(IMemApiAction.GetGCDDurationMs) => 1_940f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras),
            rotationUi: uiService);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 默认 100ms 安全余量下，690ms < 780ms，不可插第二发能力技。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(100L, service.Snapshot.Window.SafetyMarginMs);
        Assert.Equal(0, service.Snapshot.Window.WeavesThatFit);
        Assert.False(service.Snapshot.Window.CanSubmitOgcd);

        // 面板将插槽安全余量设为 0ms 后，690ms >= 680ms，放行第二插。
        safetyMargin = 0d;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0L, service.Snapshot.Window.SafetyMarginMs);
        Assert.Equal(1, service.Snapshot.Window.WeavesThatFit);
        Assert.True(service.Snapshot.Window.CanSubmitOgcd);
    }

    [Fact]
    public void OnExpireMaxCastTimePropagatesToFrameWorldHints()
    {
        const uint longCastGcdId = 102u;
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(longCastGcdId, castMs: 3_000, recastMs: 2_500, rangeYalms: 25)]);

        var longCastKey = new ActionCatalogKey("long_cast_gcd");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(longCastKey, ContractActionKind.Gcd, longCastGcdId, ActionTargetCompatibility.Hostile, true)
        ]);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras));
        service.NoCastingStatusRulesOverride = () => NoCastingStatusTable.Create([new(3793, NoCastingStopMode.OnExpire)]);
        service.IsEnabled = true;

        WorldHints observedHints = default;
        using var rotationHandle = InstallTestRotation(
            service,
            catalog,
            (frame, _) =>
            {
                observedHints = frame.WorldHints;
                return ResolverResult.Execute(new ActionIntent(longCastKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test"));
            },
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // OnExpire 规则产出的 MaxCastTimeMs=2500 须写入 frame.WorldHints。
        world.Advance(100);
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, 3793, enemyId, 4_000, 1)]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.True(observedHints.IsAvailable);
        Assert.Equal(2_500L, observedHints.MaxCastTimeMs);
        Assert.Equal(2_500L, service.Snapshot.HostState.MaxCastTimeMs);
        Assert.Equal(0, world.ActionRequests);

        // 状态消失后恢复默认（IsAvailable = false, MaxCastTimeMs = null）。
        world.Advance(100);
        world.SetStatuses([]);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.False(observedHints.IsAvailable);
        Assert.Null(observedHints.MaxCastTimeMs);
        Assert.Null(service.Snapshot.HostState.MaxCastTimeMs);
    }

    [Fact]
    public void ManualBlizzardWaitsForStatusDeadlineEvenWhenFloorPredictionIsZero()
    {
        const ulong enemyId = 7UL;
        var blizzard = BlackMageActions.Blizzard;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.BlackMage, Role = JobRole.MagicDps, Level = 23 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Enemy")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false });
        world.DeclareRange([SimulatedActionSpec.Gcd(blizzard.CanonicalId, castMs: 1_990)]);
        var config = new Configuration
        {
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, QueueManualActions = true }
        };
        var channel = new AEAssist4.Mechanics.MechanicsWorldHintsChannel();
        var hints = new AEAssist4.Framework.Modules.WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true, MaxCastTimeMs = 0, MaxStationaryMs = 0 }, MaxCastTimeMs: 0)
        {
            IsTerrainOnlyCastLimit = true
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
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), manualActions: manual,
            worldHintsProvider: new AEAssist4.Mechanics.CompositeWorldHintsProvider(channel));
        service.NoCastingStatusRulesOverride = () => NoCastingStatusTable.Create([new(3793, NoCastingStopMode.OnExpire)]);
        using var rotation = InstallTestRotation(service, new ActionCatalog([blizzard]),
            (_, _) => ResolverResult.NoDecision, (_, _) => ResolverResult.NoDecision);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        Tick();
        Assert.NotNull(capture);
        Assert.True(capture(new ManualActionPress(blizzard.CanonicalId, blizzard.CanonicalId, true,
            ResolvedActionTarget.ForObjectId(enemyId) with { FrozenDataId = 100 },
            world.Player.ObjectId, service.Snapshot.LastFrame.Header.TerritoryId, JobId.BlackMage, world.MonotonicTimeMs)));
        world.SetStatuses([new StatusSnapshot(world.Player.ObjectId, 3793, enemyId, 2_500, 1)]);
        Tick();
        Assert.Empty(service.Snapshot.Attempts);
        Assert.Equal(0u, world.LastActionId);

        world.SetStatuses([]);
        Tick();
        Assert.Equal(blizzard.CanonicalId, world.LastActionId);
        Assert.Equal("manual-hotbar", Assert.Single(service.Snapshot.Attempts).Source);

        void Tick()
        {
            world.Advance(100);
            channel.Publish(hints, world.MonotonicTimeMs);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
        }
    }

    [Fact]
    public void GazeSuppressTargetFacingActionsBlocksLocationTargetsInLiveValidationAndCustomHotkeys()
    {
        const uint groundActionId = 3569u; // 庇护所（地面目标非位移技能）
        const uint selfActionId = 7557u;   // 自身目标非位移技能
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.WhiteMage, Role = JobRole.Healer, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(3, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Ogcd(groundActionId, recastMs: 45_000, rangeYalms: 30) with { Level = 52 },
            SimulatedActionSpec.Ogcd(selfActionId, recastMs: 20_000, rangeYalms: 0) with { Level = 20 }
        ]);

        var forbiddenCount = 1;
        var forbiddenNextIn = 0.5f;
        var hints = new DelegateWorldHintsProvider((CombatFrame _) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints
            {
                IsAvailable = forbiddenCount > 0,
                ForbiddenDirectionsActive = forbiddenCount > 0 && forbiddenNextIn <= 0.75f,
            },
            SuppressTargetFacingActions: forbiddenCount > 0 && forbiddenNextIn <= 0.75f,
            ForbiddenDirectionsNextInMs: forbiddenCount > 0 && float.IsFinite(forbiddenNextIn)
                ? (long)Math.Round(forbiddenNextIn * 1000f)
                : null));
        var data = DispatchProxyStub.Create<IMemApiData>((method, args) => method.Name switch
        {
            nameof(IMemApiData.GetActionTargetInfo) when (uint)args![0]! == groundActionId =>
                new ActionTargetInfo(IsGcd: false, TargetArea: true, CanTargetSelf: true, CanTargetHostile: true, CanTargetParty: true, CanTargetAlly: true, CanTargetDead: false),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), data: data, worldHintsProvider: hints);
        service.IsEnabled = true;

        var groundKey = new ActionCatalogKey("ground_heal");
        var selfKey = new ActionCatalogKey("self_buff");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(groundKey, ContractActionKind.Ogcd, groundActionId, ActionTargetCompatibility.Ground, false),
            new ActionCatalogEntry(selfKey, ContractActionKind.Ogcd, selfActionId, ActionTargetCompatibility.Self, false)
        ]);
        using var rotation = InstallTestRotation(
            service,
            catalog,
            (_, _) => ResolverResult.NoDecision,
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 1. 凝视生效期间（SuppressTargetFacingActions == true）：
        //    - ValidateLive 拦截地面 Location 目标，但仍放行自身 Self 目标。
        //    - 指向目标坐标的自定义地面热键在候选校验中被拦下，不发出动作。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.SuppressTargetFacingActions);

        IActionExecutionHost host = service;
        var groundIntent = new ActionIntent(groundKey, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForLocation(new(3, 0, 0)), Source: "test");
        var selfIntent = new ActionIntent(selfKey, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.Self, Source: "test");
        Assert.Equal(ContractErrorCode.WindowUnavailable, host.ValidateLive(groundIntent, groundActionId, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForLocation(new(3, 0, 0))));
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(selfIntent, selfActionId, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId)));

        var hotkeySubmit = service.SubmitCustomHotkeyAction(new CustomHotkeyDefinition("custom.hotkey.1", groundActionId, "Asylum", CustomHotkeyTargetKind.CurrentTarget));
        Assert.Equal(PriorityRequestSubmitOutcome.Accepted, hotkeySubmit.Outcome);

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, world.ActionRequests);

        // 2. 凝视解除后，地面 Location 目标的自定义热键恢复放行；待该技能 45s 复唱转好后，ValidateLive 亦返回 None。
        forbiddenCount = 0;
        forbiddenNextIn = float.MaxValue;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.SuppressTargetFacingActions);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(groundActionId, world.LastActionId);

        world.Advance(45_000);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.SuppressTargetFacingActions);
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(groundIntent, groundActionId, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForLocation(new(3, 0, 0))));
    }

    [Fact]
    public void LivingDeadGuardBlocksAutomaticDirectHealDuringLivingDeadButAllowsWalkingDeadAndDisabledGuard()
    {
        const uint benedictionId = 140u;
        const ulong drkId = 20UL;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage,
            Role = JobRole.Healer,
            Level = 100,
            CurrentHp = 100,
            MaxHp = 100,
            CurrentMp = 10_000,
            MaxMp = 10_000
        });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var self));
        var drk = new PartyMemberSnapshot(2, drkId, JobId.DarkKnight, 100, 60_000, 100_000, 0, 0, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new(2, 0, 0),
            IsTargetable = true
        };
        world.SetParty([drk]);
        world.SetEntities([
            new(self, "Player"),
            new(CombatRoutineServiceFixture.Member(drkId, (uint)JobId.DarkKnight) with { PositionYalms = new(2, 0, 0) }, "DRK")
        ]);
        world.SetStatuses([new StatusSnapshot(drkId, LivingDeadGuard.LivingDeadStatusId, drkId, 6_000, 1)]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Ogcd(benedictionId, recastMs: 180_000, rangeYalms: 30) with { Level = 50 }]);

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, LivingDeadGuard = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(world, auras, CombatRoutineServiceStubs.Client(), world, config,
            CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), null,
            new WorldProbe(config, world, auras));
        service.IsEnabled = true;

        var key = new ActionCatalogKey("benediction");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(key, ContractActionKind.Ogcd, benedictionId, ActionTargetCompatibility.Friendly, false)
        ]);
        using var rotation = InstallTestRotation(service, catalog, (_, _) => ResolverResult.NoDecision, (_, _) => ResolverResult.NoDecision);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        IActionExecutionHost host = service;
        var intent = new ActionIntent(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForObjectId(drkId), Source: "test");
        var target = ResolvedActionTarget.ForObjectId(drkId);

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ContractErrorCode.LivingDeadProtected, host.ValidateLive(intent, benedictionId, target));

        world.SetStatuses([new StatusSnapshot(drkId, LivingDeadGuard.WalkingDeadStatusId, drkId, 6_000, 1)]);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(intent, benedictionId, target));

        world.SetStatuses([new StatusSnapshot(drkId, LivingDeadGuard.LivingDeadStatusId, drkId, 6_000, 1)]);
        config.CombatRoutine.LivingDeadGuard = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(intent, benedictionId, target));

        // 开启总控时，用户自定义技能热键仍可手动对 810 暗骑施放天赐祝福。
        config.CombatRoutine.LivingDeadGuard = true;
        world.SetCurrentTarget(drkId);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ContractErrorCode.LivingDeadProtected, host.ValidateLive(intent, benedictionId, target));
        var customHotkey = new CustomHotkeyDefinition("custom.hotkey.bene", benedictionId, "Benediction", CustomHotkeyTargetKind.CurrentTarget);
        var hotkeySubmit = service.SubmitCustomHotkeyAction(customHotkey);
        Assert.True(hotkeySubmit.Outcome == PriorityRequestSubmitOutcome.Accepted,
            $"custom hotkey outcome={hotkeySubmit.Outcome} reason={hotkeySubmit.Reason}");
        var before = world.ActionRequests;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(before + 1, world.ActionRequests);
        Assert.Equal(benedictionId, world.LastActionId);
    }

    [Fact]
    public void LivingDeadGuardAllowsHealInPvp()
    {
        const uint benedictionId = 140u;
        const ulong drkId = 20UL;
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with
        {
            Job = JobId.WhiteMage,
            Role = JobRole.Healer,
            Level = 100,
            CurrentHp = 100,
            MaxHp = 100,
            CurrentMp = 10_000,
            MaxMp = 10_000
        });
        var drk = new PartyMemberSnapshot(2, drkId, JobId.DarkKnight, 100, 60_000, 100_000, 0, 0, false)
        {
            Role = JobRole.Tank,
            PositionYalms = new(2, 0, 0),
            IsTargetable = true
        };
        world.SetParty([drk]);
        world.SetEntities([
            new(CombatRoutineServiceFixture.Member(drkId, (uint)JobId.DarkKnight) with { PositionYalms = new(2, 0, 0) }, "DRK")
        ]);
        world.SetStatuses([new StatusSnapshot(drkId, LivingDeadGuard.LivingDeadStatusId, drkId, 6_000, 1)]);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = true, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Ogcd(benedictionId, recastMs: 180_000, rangeYalms: 30) with { Level = 50 }]);
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true, LivingDeadGuard = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(world, auras, CombatRoutineServiceStubs.Client(), world, config,
            CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), null,
            new WorldProbe(config, world, auras));
        service.IsEnabled = true;
        var key = new ActionCatalogKey("benediction");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(key, ContractActionKind.Ogcd, benedictionId, ActionTargetCompatibility.Friendly, false)
        ]);
        using var rotation = InstallTestRotation(service, catalog, (_, _) => ResolverResult.NoDecision, (_, _) => ResolverResult.NoDecision);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        IActionExecutionHost host = service;
        var intent = new ActionIntent(key, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.ForObjectId(drkId), Source: "test");
        var target = ResolvedActionTarget.ForObjectId(drkId);

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(ContractErrorCode.None, host.ValidateLive(intent, benedictionId, target));
    }

    [Fact]
    public void FreezingSpecialModeAllowsInstantGcdWhileBlockingHardcast_AndPyreticSuppressesAllActions()
    {
        const uint instantGcdId = 90101u; // 瞬发 GCD（避开职业量谱前提，纯测特殊模式门控）
        const uint castGcdId = 90102u;    // 读条 GCD
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(2, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(instantGcdId, recastMs: 2_500, castMs: 0, rangeYalms: 3) with { Level = 1 },
            SimulatedActionSpec.Gcd(castGcdId, recastMs: 2_500, castMs: 1_300, rangeYalms: 6) with { Level = 30 }
        ]);

        var specialModeType = 3; // Freezing
        var specialModeIn = 0.2f;
        var hints = new DelegateWorldHintsProvider((CombatFrame _) =>
        {
            var isFreezing = specialModeType == 3 && specialModeIn <= 1.0f;
            var isPyretic = specialModeType == 1 && specialModeIn <= 1.0f;
            return new WorldHintsFrameOutput(
                WorldHints: new WorldHints
                {
                    IsAvailable = isFreezing || isPyretic,
                    ImminentSpecialMode = isFreezing ? WorldSpecialMode.Freezing
                        : isPyretic ? WorldSpecialMode.Pyretic
                        : WorldSpecialMode.None,
                    MaxCastTimeMs = isFreezing ? 0L : null,
                },
                HoldCasts: isFreezing,
                ForceCancelCast: isFreezing || isPyretic,
                SuppressActions: isPyretic,
                MaxCastTimeMs: isFreezing ? 0L : null);
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var instantKey = new ActionCatalogKey("instant_gcd");
        var castKey = new ActionCatalogKey("cast_gcd");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(instantKey, ContractActionKind.Gcd, instantGcdId, ActionTargetCompatibility.Hostile, false),
            new ActionCatalogEntry(castKey, ContractActionKind.Gcd, castGcdId, ActionTargetCompatibility.Hostile, false)
        ]);
        var preferCast = true;
        using var rotation = InstallTestRotation(
            service,
            catalog,
            (_, _) => ResolverResult.Execute(new ActionIntent(preferCast ? castKey : instantKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test")),
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 1. Freezing 期间：不全面停手，硬读条 GCD 被 MaxCastTimeMs=0 拦下。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.Snapshot.HostState.ActionsSuppressed);
        Assert.False(service.Snapshot.HostState.SuppressActions);
        Assert.Equal(0L, service.Snapshot.HostState.MaxCastTimeMs);
        Assert.Equal(0, world.ActionRequests);

        // 2. Freezing 期间切换瞬发 GCD：正常提交，不因保持移动机制自己停手。
        preferCast = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, world.ActionRequests);
        Assert.Equal(instantGcdId, world.LastActionId);

        // 推一帧确认该次 GCD 提交已完成回执，再推进至下一轮 GCD 就绪。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        // 3. 解除 Freezing 后读条 GCD 正常开始咏唱（反证步骤 1 确由 Freezing 的 MaxCastTimeMs=0 拦截；
        //    读条技能在开始咏唱时记录 CastingActionId 与 LastActionId，完成后再累加 ActionRequests）。
        specialModeType = 0;
        specialModeIn = float.MaxValue;
        preferCast = true;
        world.Advance(2_500);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Null(service.Snapshot.HostState.MaxCastTimeMs);
        Assert.Equal(castGcdId, world.CastingActionId);
        Assert.Equal(castGcdId, world.LastActionId);

        // 4. Pyretic 期间：全面停手并打断正在咏唱的读条，瞬发 GCD 也不再提交。
        specialModeType = 1;
        specialModeIn = 0.2f;
        preferCast = false;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.Snapshot.HostState.ActionsSuppressed);
        Assert.True(service.Snapshot.HostState.SuppressActions);
        Assert.Equal(0u, world.CastingActionId);

        world.Advance(2_600);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, world.ActionRequests);
    }

    [Fact]
    public void QueuedGcdBlockedByImpendingGazeWhileInstantOgcdRemainsAllowed()
    {
        const uint gcdId = 90201u;
        const uint ogcdId = 90202u;
        const uint selfGcdId = 90203u;
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Samurai, Role = JobRole.MeleeDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(2, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([
            SimulatedActionSpec.Gcd(gcdId, recastMs: 2_500, castMs: 0, rangeYalms: 3) with { Level = 1 },
            SimulatedActionSpec.Ogcd(ogcdId, recastMs: 1_000, rangeYalms: 3) with { Level = 52 },
            SimulatedActionSpec.Gcd(selfGcdId, recastMs: 2_500, castMs: 0, rangeYalms: 0) with { Level = 15 }
        ]);

        // 凝视将在 950ms 后结算（> 750ms，故 SuppressTargetFacingActions=false，但已落入 450ms 排队 GCD 的 750+450=1200ms 窗内）。
        var hints = new DelegateWorldHintsProvider((CombatFrame _) => new WorldHintsFrameOutput(
            WorldHints: new WorldHints { IsAvailable = true },
            ForbiddenDirectionsNextInMs: 950L));
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { IsEnabled = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            world, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, world, auras), worldHintsProvider: hints);
        service.IsEnabled = true;

        var gcdKey = new ActionCatalogKey("hostile_gcd");
        var ogcdKey = new ActionCatalogKey("hostile_ogcd");
        var selfKey = new ActionCatalogKey("self_gcd");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(gcdKey, ContractActionKind.Gcd, gcdId, ActionTargetCompatibility.Hostile, false),
            new ActionCatalogEntry(ogcdKey, ContractActionKind.Ogcd, ogcdId, ActionTargetCompatibility.Hostile, false),
            new ActionCatalogEntry(selfKey, ContractActionKind.Gcd, selfGcdId, ActionTargetCompatibility.Self, false)
        ]);
        using var rotation = InstallTestRotation(
            service,
            catalog,
            (_, _) => ResolverResult.NoDecision,
            (_, _) => ResolverResult.NoDecision);

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 先触发一次 GCD 使其进入 450ms 排队窗（2500 - 2050 = 450ms 剩余）。
        world.TryUseAction(gcdId, AEAssist4.Framework.MemApi.NativeActionKind.Action, AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(enemyId));
        world.Advance(2_050);
        service.ProcessFrame(hotkeys, timeline, dispatcher);

        Assert.False(service.Snapshot.HostState.SuppressTargetFacingActions);
        Assert.Equal(950L, service.Snapshot.HostState.ForbiddenDirectionsNextInMs);
        Assert.Equal(450L, service.Snapshot.HostState.StartDelayMs);

        IActionExecutionHost host = service;
        var enemyTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(enemyId);
        var selfTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget.ForObjectId(world.Player.ObjectId);
        Assert.Equal(ContractErrorCode.WindowUnavailable,
            host.ValidateLive(new ActionIntent(gcdKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test"), gcdId, enemyTarget));
        Assert.Equal(ContractErrorCode.None,
            host.ValidateLive(new ActionIntent(ogcdKey, ContractActionKind.Ogcd, ActionLane.Ogcd, ActionTarget.CurrentTarget, Source: "test"), ogcdId, enemyTarget));
        Assert.Equal(ContractErrorCode.None,
            host.ValidateLive(new ActionIntent(selfKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "test"), selfGcdId, selfTarget));
    }
}
