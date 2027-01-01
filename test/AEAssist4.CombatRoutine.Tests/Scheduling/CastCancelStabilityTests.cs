using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using Dalamud.Plugin;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 读条取消与刹停稳定性回归测试：
/// 1) 读条已收到服务器 ActionEffect 确认后，视觉尾段不再重复触发 MechanicForceCancelCast 断条；
/// 2) 玩家与微移动仲裁均已静止时，SyncStopFlushState 不得延后 450ms 队列窗内的硬读条提交。
/// </summary>
public sealed class CastCancelStabilityTests
{
    [Fact]
    public void ObserveAndManageCast_SkipsMechanicForceCancelCastAfterActionEffectConfirmedVisualTail()
    {
        var world = new SimulatedCombatWorld();
        var source = new EventOverrideSource(world);
        var playerId = world.ReadPlayer()!.Value.ObjectId;
        const uint flareStarId = 36989u;
        const uint fireIvId = 3577u;
        var activeCastId = flareStarId;
        var cancelCalls = 0;

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => new BattleCastRead(activeCastId, 1, 0, false),
            nameof(IMemApiAction.CurrentCastingActionId) => activeCastId,
            nameof(IMemApiAction.TryCancelCast) => RecordCancel(),
            nameof(IMemApiAction.GetRemainingGCDMs) => 800f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_040f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var hintsProvider = new StubHintsProvider();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null);

        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            source,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, actions, auras),
            worldHintsProvider: hintsProvider);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 第 1 帧：开始跟踪读条（无强断）。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // 第 2 帧：收到服务器 ActionEffect 确认（读条已快照结算），同帧 ForceCancelCast 置位；
        // 客户端视觉读条尾段不应再发 TryCancelCast 噪声。
        world.Advance(100);
        source.PendingEvents.Add(new CombatEvent(CombatEventKind.ActionEffect, playerId, flareStarId, world.MonotonicTimeMs, 1, 1UL));
        hintsProvider.ForceCancelCast = true;
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // 第 3 帧（250ms 后仍在视觉尾段）：同样不得重复发 TryCancelCast。
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // 第 4 帧：切换到未收到 ActionEffect 确认的新读条，ForceCancelCast 仍应立即断条。
        activeCastId = fireIvId;
        world.Advance(250);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, cancelCalls);

        bool RecordCancel()
        {
            cancelCalls++;
            return true;
        }
    }

    [Fact]
    public void ObserveAndManageCast_BackToBackSameActionIdCastResetsConfirmedFlagAndAllowsForceCancel()
    {
        var world = new SimulatedCombatWorld();
        var source = new EventOverrideSource(world);
        var playerId = world.ReadPlayer()!.Value.ObjectId;
        const uint fireIvId = 3577u;
        var cancelCalls = 0;

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => new BattleCastRead(fireIvId, 1, 0, false),
            nameof(IMemApiAction.CurrentCastingActionId) => fireIvId,
            nameof(IMemApiAction.TryCancelCast) => RecordCancel(),
            nameof(IMemApiAction.GetRemainingGCDMs) => 800f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_040f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var hintsProvider = new StubHintsProvider();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null);

        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            source,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, actions, auras),
            worldHintsProvider: hintsProvider);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 第 1 帧：第 1 发 Fire IV 尾段（剩 200ms），无强断。
        source.CastRemainingMsOverride = 200L;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // 第 2 帧：收到第 1 发 Fire IV 的 ActionEffect 确认（视觉尾段剩 100ms），此时 ForceCancelCast 不应打断。
        source.CastRemainingMsOverride = 100L;
        world.Advance(100);
        source.PendingEvents.Add(new CombatEvent(CombatEventKind.ActionEffect, playerId, fireIvId, world.MonotonicTimeMs, 1, 1UL));
        hintsProvider.ForceCancelCast = true;
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(0, cancelCalls);

        // 第 3 帧：无空读条间隔帧，直接进入第 2 发同 ActionId Fire IV（剩余读条跳回 1920ms）；
        // 必须识别为新读条并允许 ForceCancelCast 立即断条。
        source.CastRemainingMsOverride = 1_920L;
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(1, cancelCalls);

        bool RecordCancel()
        {
            cancelCalls++;
            return true;
        }
    }

    [Theory]
    [InlineData("exit")]
    [InlineData("dispose")]
    [InlineData("disable")]
    [InlineData("stop")]
    public void EndingRotationControlClearsLiveCastAndPositionalGuidance(string transition)
    {
        var world = new SimulatedCombatWorld();
        world.SetEncounter(new EncounterSnapshot { InCombat = true });
        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var movement = new CasterMoveCommitmentChannel();
        var positionals = new MeleePositionalPlanChannel();
        var previews = new OutlookCastPreviewChannel();
        using var service = CombatRoutineTestHost.Create(actions, auras, CombatRoutineServiceStubs.Client(), world,
            config, DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null), new EncounterTimelineLoader(),
            null, new WorldProbe(config, actions, auras), moveCommitment: movement, positionalPlanChannel: positionals,
            outlookPreview: previews);
        service.IsEnabled = true;
        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        var now = world.MonotonicTimeMs;
        movement.Publish(new CasterMoveCommitment
        {
            PlannedNextCastMs = 1500,
            Flags = CasterMoveCommitmentFlags.IsValid | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        }, now);
        positionals.Publish(new MeleePositionalPlan { TargetObjectId = 7, PublishedAtMs = (int)now, Count = 1 });
        previews.Publish(new OutlookCastPreview
        {
            SampledAtMs = now, ExpiresAtMs = now + 500, TargetObjectId = 7, CastTimeMs = 1500, HorizonMs = 500,
            ActionKey = new ActionCatalogKey("outlook-cast")
        }, now);
        Assert.True(movement.TryGetLatest(now, out _));
        Assert.True(previews.TryGetLatest(now, out _));
        Assert.NotEqual(MeleePositionalPlan.None, positionals.Current);

        switch (transition)
        {
            case "dispose":
                service.Dispose();
                break;
            case "disable":
                service.IsEnabled = false;
                break;
            case "stop":
                service.IsStopped = true;
                break;
            case "exit":
                world.SetEncounter(new EncounterSnapshot { InCombat = false });
                world.Advance(20);
                service.ProcessFrame(hotkeys, timeline, dispatcher);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(transition));
        }

        Assert.False(movement.TryGetLatest(world.MonotonicTimeMs, out _));
        Assert.False(previews.TryGetLatest(world.MonotonicTimeMs, out _));
        Assert.Equal(MeleePositionalPlan.None, positionals.Current);
    }

    [Fact]
    public void SyncStopFlushState_DoesNotDeferHardcastWhenPlayerAndArbiterAreStationary()
    {
        var world = new SimulatedCombatWorld();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, _) => method.Name switch
        {
            nameof(IMemApiAction.GetRemainingGCDMs) => 400f,
            nameof(IMemApiAction.GetGCDDurationMs) => 2_400f,
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var commitmentChannel = new StaticCommitmentChannel(new CasterMoveCommitment
        {
            PlannedNextCastMs = 1_922,
            StopFlushMarginMs = 60,
            Flags = CasterMoveCommitmentFlags.IsValid | CasterMoveCommitmentFlags.NeedStopBeforeNextCast
        });
        var microSource = new StaticMicroMovementSource(AEAssist4.Movement.MicroMovementRequest.None);

        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var auras = CombatRoutineServiceStubs.Aura();
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((_, _) => null);

        using var service = CombatRoutineTestHost.Create(
            actions,
            auras,
            CombatRoutineServiceStubs.Client(),
            world,
            config,
            plugins,
            new EncounterTimelineLoader(),
            null,
            new WorldProbe(config, actions, auras),
            moveCommitment: commitmentChannel,
            microMovement: microSource);
        service.IsEnabled = true;

        var dispatcher = new RecordingDispatcher();
        var hotkeys = CreateHotkeys(dispatcher);
        var timeline = new TimelineInterpreter();

        // 静止站桩时虽然有下一步硬读条承诺，但不应触发 StopFlush 延后。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.False(service.IsStopFlushDeferringCastNow);

        // 一旦微移动激活（正在走位），StopFlush 立即生效以保护硬读条。
        microSource.LatestMicroRequest = new AEAssist4.Movement.MicroMovementRequest(
            IsActive: true,
            HasActiveHazard: true,
            TargetPoint3D: new System.Numerics.Vector3(10f, 0f, 0f),
            LockedFacingRad: null,
            AllowMoveWhileCasting: false,
            NeedStopBeforeNextCast: true,
            StopFlushMarginMs: 60,
            PlannedNextCastMs: 1_922);
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.True(service.IsStopFlushDeferringCastNow);
    }

    private static CombatRoutineHotkeys CreateHotkeys(RecordingDispatcher dispatcher) =>
        new(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());

    private sealed class EventOverrideSource(SimulatedCombatWorld inner) : ICombatFrameSnapshotSource
    {
        public List<CombatEvent> PendingEvents { get; } = [];
        public long? CastRemainingMsOverride { get; set; }

        public long MonotonicTimeMs => inner.MonotonicTimeMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => inner.ReadHeader(sampledAtMs);
        public PlayerSnapshot? ReadPlayer() =>
            inner.ReadPlayer() is { } p && CastRemainingMsOverride is { } rem
                ? p with { CastRemainingMs = rem }
                : inner.ReadPlayer();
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
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity) => inner.TryReadLiveEntity(objectId, out entity);

        public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss)
        {
            loss = new EventLoss(EventLossKind.Complete, null);
            var count = Math.Min(PendingEvents.Count, destination.Length);
            for (var i = 0; i < count; i++)
                destination[i] = PendingEvents[i];
            PendingEvents.Clear();
            return count;
        }
    }

    private sealed class StubHintsProvider : IWorldHintsProvider
    {
        public bool ForceCancelCast { get; set; }
        public bool IsActiveFor(in CombatFrame frame) => true;
        public void Reset() { }

        public WorldHintsFrameOutput Evaluate(in CombatFrame frame, in WorldHintsReadOptions options) =>
            new(
                WorldHints: new WorldHints { IsAvailable = true },
                HoldCasts: ForceCancelCast,
                ForceCancelCast: ForceCancelCast,
                SuppressActions: false,
                SuppressTargetFacingActions: false,
                MaxCastTimeMs: ForceCancelCast ? 0L : null,
                RaidwideAtMs: null,
                TankBusterAtMs: null,
                KnockbackAtMs: null,
                ShouldCleanseMask: 0,
                TankBusterPlayersMask: 0,
                HasActiveModule: true,
                IsExclusive: true);
    }

    private sealed class StaticCommitmentChannel(CasterMoveCommitment commitment) : ICasterMoveCommitmentChannel
    {
        public void Publish(in CasterMoveCommitment value, long nowMs) { }
        public void Clear() { }
        public bool TryGetLatest(long nowMs, out CasterMoveCommitment value)
        {
            value = commitment;
            return true;
        }
    }

    private sealed class StaticMicroMovementSource(AEAssist4.Movement.MicroMovementRequest initial) : AEAssist4.Movement.IMicroMovementSource
    {
        public AEAssist4.Movement.MicroMovementRequest LatestMicroRequest { get; set; } = initial;
    }
}
