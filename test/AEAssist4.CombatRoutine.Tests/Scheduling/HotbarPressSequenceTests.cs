using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 用游戏队列替身验证热栏连按的时间窗、归属和停止条件。
public sealed class HotbarPressSequenceTests
{
    private static readonly ActionQueueRead Empty = new(0, 0, 17);
    private static readonly ActionQueueRead Queued = new(123, 9, 17);

    [Fact]
    public void PressesAtTheQueueCadenceUntilTheGcdIsReady()
    {
        var sequence = new HotbarPressSequence();
        var pulses = new List<uint>();
        var actions = ActionPort(pulses, () => Queued);
        WithFrame(frame =>
        {
            sequence.Pulse(actions, Queued.ActionId, 1000);
            sequence.Track(Empty, Queued, Queued.ActionId, Queued.TargetObjectId, frame, State(1000, gcd: 450));

            sequence.Advance(actions, frame, State(1139, gcd: 311));
            Assert.Single(pulses);
            sequence.Advance(actions, frame, State(1140, gcd: 310));
            sequence.Advance(actions, frame, State(1280, gcd: 170));
            sequence.Advance(actions, frame, State(1420, gcd: 30));
            sequence.Advance(actions, frame, State(1450, gcd: 0));
            sequence.Advance(actions, frame, State(1560, gcd: 420));
        });

        Assert.Equal(new uint[] { 123, 123, 123, 123 }, pulses);
    }

    [Theory]
    [InlineData(0u, 0ul, (ushort)17)]
    [InlineData(321u, 9ul, (ushort)17)]
    [InlineData(123u, 8ul, (ushort)17)]
    [InlineData(123u, 9ul, (ushort)18)]
    public void AbandonsTheSequenceWhenTheGameQueueChanges(uint id, ulong targetId, ushort sequenceId)
    {
        var sequence = new HotbarPressSequence();
        var pulses = new List<uint>();
        var queue = new ActionQueueRead(id, targetId, sequenceId);
        var actions = ActionPort(pulses, () => queue);
        WithFrame(frame =>
        {
            sequence.Track(Empty, Queued, Queued.ActionId, Queued.TargetObjectId, frame, State(1000, gcd: 450));
            sequence.Advance(actions, frame, State(1140, gcd: 310));
            queue = Queued;
            sequence.Advance(actions, frame, State(1280, gcd: 170));
        });

        Assert.Empty(pulses);
    }

    [Fact]
    public void DoesNotAdoptAnExistingQueueOrAnActionThatAlreadyStarted()
    {
        var sequence = new HotbarPressSequence();
        var pulses = new List<uint>();
        var actions = ActionPort(pulses, () => Queued);
        WithFrame(frame =>
        {
            var state = State(1000, gcd: 450);
            sequence.Track(Queued, Queued, Queued.ActionId, Queued.TargetObjectId, frame, state);
            sequence.Track(Empty with { Sequence = 16 }, Queued, Queued.ActionId, Queued.TargetObjectId, frame, state);
            sequence.Advance(actions, frame, State(1140, gcd: 310));
        });

        Assert.Empty(pulses);
    }

    [Fact]
    public void CancelsOnCycleChangeAndOnReset()
    {
        var sequence = new HotbarPressSequence();
        var pulses = new List<uint>();
        var actions = ActionPort(pulses, () => Queued);
        WithFrame(frame =>
        {
            sequence.Track(Empty, Queued, Queued.ActionId, Queued.TargetObjectId, frame, State(1000, gcd: 450));
            sequence.Advance(actions, frame, State(1140, gcd: 310, cycle: 2));

            sequence.Track(Empty, Queued, Queued.ActionId, Queued.TargetObjectId, frame, State(2000, gcd: 450));
            sequence.Reset();
            sequence.Advance(actions, frame, State(2140, gcd: 310));
        });

        Assert.Empty(pulses);
    }

    [Fact]
    public void SimulateHotbarPressDefaultsToTruePreservesLegacyJsonAndExposesBilingualLocKeys()
    {
        var defaults = new CombatRoutineSettings();
        Assert.True(defaults.SimulateHotbarPress);

        var legacyLoaded = JsonSerializer.Deserialize<CombatRoutineSettings>("{}")!;
        Assert.True(legacyLoaded.SimulateHotbarPress);

        var disabled = new CombatRoutineSettings { SimulateHotbarPress = false };
        var roundTripped = JsonSerializer.Deserialize<CombatRoutineSettings>(JsonSerializer.Serialize(disabled))!;
        Assert.False(roundTripped.SimulateHotbarPress);

        string[] requiredKeys =
        [
            "combat.simulate_hotbar_press",
            "combat.simulate_hotbar_press_hint"
        ];
        var assembly = typeof(CombatRoutineSettings).Assembly;
        using var zhStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.zh-cn.json")!;
        using var enStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.en.json")!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(zhStream)!;
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(enStream)!;

        foreach (var key in requiredKeys)
        {
            Assert.True(zh.TryGetValue(key, out var zhValue) && !string.IsNullOrWhiteSpace(zhValue), $"Missing zh-cn loc key: {key}");
            Assert.True(en.TryGetValue(key, out var enValue) && !string.IsNullOrWhiteSpace(enValue), $"Missing en loc key: {key}");
        }
    }

    [Fact]
    public void RequestPulsesHotbarOnlyWhenSimulateHotbarPressIsEnabled()
    {
        var pulses = new List<uint>();
        var usedActions = new List<uint>();
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
            nameof(IMemApiAction.IsReady) => true,
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]!,
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.PulseHotbarAction) => RecordVoid(pulses, (uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => RecordUse(usedActions, (uint)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var fixture = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA, action: actions);
        IActionExecutionHost host = fixture.Service;
        var intent = CombatRoutineServiceFixture.OgcdAt(CombatRoutineServiceFixture.Slot);
        var target = ResolvedActionTarget.ForObjectId(CombatRoutineServiceFixture.Slot);

        fixture.Configuration.CombatRoutine.SimulateHotbarPress = false;
        Assert.True(host.Request(intent, CombatRoutineServiceFixture.ActualActionId, target));
        Assert.Empty(pulses);
        Assert.Equal([CombatRoutineServiceFixture.ActualActionId], usedActions);

        fixture.Configuration.CombatRoutine.SimulateHotbarPress = true;
        Assert.True(host.Request(intent, CombatRoutineServiceFixture.ActualActionId, target));
        Assert.Equal([CombatRoutineServiceFixture.ActualActionId], pulses);
        Assert.Equal([CombatRoutineServiceFixture.ActualActionId, CombatRoutineServiceFixture.ActualActionId], usedActions);

        static object? RecordVoid(List<uint> list, uint id) { list.Add(id); return null; }
        static ActionUseResult RecordUse(List<uint> list, uint id) { list.Add(id); return ActionUseResult.Success; }
    }

    [Fact]
    public void DisablingSimulateHotbarPressMidQueueResetsSequenceAndStopsPulsesWithoutBlockingQueueConfirmation()
    {
        const uint gcdId = 100u;
        const ulong enemyId = 7UL;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.DeclareRange([SimulatedActionSpec.Gcd(gcdId, castMs: 0, recastMs: 2_500, rangeYalms: 25)]);

        var gcdKey = new ActionCatalogKey("test_gcd");
        var catalog = new ActionCatalog([
            new ActionCatalogEntry(gcdKey, ContractActionKind.Gcd, gcdId, ActionTargetCompatibility.Hostile, true)
        ]);

        var pulses = new List<uint>();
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
            nameof(IMemApiAction.PulseHotbarAction) => RecordPulse((uint)args![0]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });

        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { SimulateHotbarPress = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = new CombatRoutineService(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        using var rotationHandle = InstallTestGcdRotation(service, catalog, gcdKey);
        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        // 1. 首次提交 GCD（立刻执行，进入 2500ms 复唱），触发一次热键栏按压动画。
        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([gcdId], usedActions);
        Assert.Equal([gcdId], pulses);

        // 2. 推进至 GCD 排队窗（剩余 400ms）：再次提交，进入原生队列并开始跟踪排队连按。
        world.Advance(2_100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([gcdId, gcdId], usedActions);
        Assert.Equal([gcdId, gcdId], pulses);

        // 3. 推进 140ms 后，排队期间由 Advance 继续补发一次动画。
        world.Advance(140);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal([gcdId, gcdId, gcdId], pulses);

        // 4. 运行中途关闭 SimulateHotbarPress：当帧重置跟踪序列且不再触发按压。
        config.CombatRoutine.SimulateHotbarPress = false;
        world.Advance(140);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, pulses.Count);

        // 5. 同一队列尚未结束时即便重新开启，也不会恢复已被重置的旧队列按压；随后队列正常释放确认。
        config.CombatRoutine.SimulateHotbarPress = true;
        world.Advance(50);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Equal(3, pulses.Count);

        world.Advance(100);
        service.ProcessFrame(hotkeys, timeline, dispatcher);
        Assert.Contains(service.Snapshot.Attempts, attempt => attempt.ActionKey == gcdKey && attempt.State == ActionAttemptState.Confirmed);

        ActionUseResult RecordUse(uint actionId, NativeActionKind kind, ResolvedActionTarget target)
        {
            var result = api.TryUseAction(actionId, kind, target);
            if (result.Succeeded)
                usedActions.Add(actionId);
            return result;
        }

        object? RecordPulse(uint actionId)
        {
            pulses.Add(actionId);
            api.PulseHotbarAction(actionId);
            return null;
        }
    }

    [Fact]
    public void CrossHotbarSlotMappingCoversNormalAndExpandedHoldModes()
    {
        Assert.False(MemApiAction.TryMapCrossHotbarSlot(-1, isExpandedHold: false, expandedUseLeftSide: false, out _));
        Assert.False(MemApiAction.TryMapCrossHotbarSlot(16, isExpandedHold: false, expandedUseLeftSide: false, out _));
        for (var uiIndex = 0; uiIndex < 16; uiIndex++)
        {
            Assert.True(MemApiAction.TryMapCrossHotbarSlot(uiIndex, isExpandedHold: false, expandedUseLeftSide: false, out var slotIndex));
            Assert.Equal((uint)uiIndex, slotIndex);
        }

        int[] skippedInExpanded = [0, 1, 2, 3, 12, 13, 14, 15];
        foreach (var uiIndex in skippedInExpanded)
        {
            Assert.False(MemApiAction.TryMapCrossHotbarSlot(uiIndex, isExpandedHold: true, expandedUseLeftSide: true, out _));
            Assert.False(MemApiAction.TryMapCrossHotbarSlot(uiIndex, isExpandedHold: true, expandedUseLeftSide: false, out _));
        }

        for (var uiIndex = 4; uiIndex < 12; uiIndex++)
        {
            Assert.True(MemApiAction.TryMapCrossHotbarSlot(uiIndex, isExpandedHold: true, expandedUseLeftSide: true, out var leftSlot));
            Assert.Equal((uint)(uiIndex - 4), leftSlot);
            Assert.True(MemApiAction.TryMapCrossHotbarSlot(uiIndex, isExpandedHold: true, expandedUseLeftSide: false, out var rightSlot));
            Assert.Equal((uint)(uiIndex + 4), rightSlot);
        }
    }

    [Theory]
    [InlineData(10u, 1u, 10u, true)]
    [InlineData(10u, 2u, 10u, false)]
    [InlineData(10u, 15u, 17u, true)]
    [InlineData(10u, 16u, 17u, false)]
    [InlineData(10u, 17u, 11u, true)]
    [InlineData(17u, 17u, 10u, true)]
    [InlineData(17u, 18u, 10u, false)]
    [InlineData(11u, 19u, 10u, true)]
    [InlineData(10u, 19u, 17u, true)]
    [InlineData(10u, 20u, 17u, false)]
    public void ExpandedHoldTargetFallbackMatchesNativeBarAndCycleWrapping(
        uint currentHotbarId, uint mapValue, uint expectedHotbarId, bool expectedUseLeftSide)
    {
        Assert.True(MemApiAction.TryResolveExpandedHoldTargetFallback(currentHotbarId, mapValue, out var hotbarId, out var useLeftSide));
        Assert.Equal(expectedHotbarId, hotbarId);
        Assert.Equal(expectedUseLeftSide, useLeftSide);
    }

    [Theory]
    [InlineData(10u, 0u)]
    [InlineData(10u, 21u)]
    [InlineData(9u, 1u)]
    [InlineData(18u, 1u)]
    public void ExpandedHoldTargetFallbackRejectsInvalidInputs(uint currentHotbarId, uint mapValue)
    {
        Assert.False(MemApiAction.TryResolveExpandedHoldTargetFallback(currentHotbarId, mapValue, out _, out _));
    }

    [Fact]
    public void DoubleCrossHotbarSlotMappingRespectsSideAndDpadVisibility()
    {
        Assert.False(MemApiAction.IsCrossHotbarId(9));
        Assert.True(MemApiAction.IsCrossHotbarId(10));
        Assert.True(MemApiAction.IsCrossHotbarId(17));
        Assert.False(MemApiAction.IsCrossHotbarId(18));

        Assert.False(MemApiAction.TryMapDoubleCrossHotbarSlot(-1, useLeftSide: true, showLeftGroup: true, showRightGroup: true, out _));
        Assert.False(MemApiAction.TryMapDoubleCrossHotbarSlot(8, useLeftSide: true, showLeftGroup: true, showRightGroup: true, out _));

        for (var uiIndex = 0; uiIndex < 8; uiIndex++)
        {
            Assert.True(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: true, showLeftGroup: true, showRightGroup: true, out var leftSlot));
            Assert.Equal((uint)uiIndex, leftSlot);

            Assert.True(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: false, showLeftGroup: true, showRightGroup: true, out var rightSlot));
            Assert.Equal((uint)(8 + uiIndex), rightSlot);

            Assert.False(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: true, showLeftGroup: false, showRightGroup: false, out _));
        }

        for (var uiIndex = 0; uiIndex < 4; uiIndex++)
        {
            Assert.False(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: true, showLeftGroup: false, showRightGroup: true, out _));
            Assert.False(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: false, showLeftGroup: false, showRightGroup: true, out _));
        }

        for (var uiIndex = 4; uiIndex < 8; uiIndex++)
        {
            Assert.True(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: true, showLeftGroup: false, showRightGroup: true, out var leftSlot));
            Assert.Equal((uint)uiIndex, leftSlot);

            Assert.True(MemApiAction.TryMapDoubleCrossHotbarSlot(uiIndex, useLeftSide: false, showLeftGroup: false, showRightGroup: true, out var rightSlot));
            Assert.Equal((uint)(8 + uiIndex), rightSlot);
        }
    }

    private static IDisposable InstallTestGcdRotation(
        CombatRoutineService service,
        ActionCatalog catalog,
        ActionCatalogKey gcdKey)
    {
        var sessionKey = PackageSessionKey.Create("hotbar-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        ResolverCallback resolveGcd = (_, _) => ResolverResult.Execute(new ActionIntent(gcdKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test"));
        ResolverCallback resolveOgcd = (_, _) => ResolverResult.NoDecision;
        var frozen = AEAssist4.CombatRoutine.Contracts.Rotation.Create()
            .ActionCatalog(catalog)
            .Resolver(ResolverLane.Gcd, "gcd", resolveGcd)
            .Resolver(ResolverLane.Ogcd, "ogcd", resolveOgcd)
            .Freeze();
        var metadata = new RotationMetadata(
            new RotationIdentity(new PackageId("hotbar.test.package"), new RotationId("hotbar.test.rotation")),
            "hotbar-test",
            "test",
            [JobId.Bard],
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
        ((ICombatRoutineHost)service).SetCurrentRotation(new LoadedRotation("hotbar-test", "hotbar-test.dll", proxy, ui, metadata.Identity, sessionKey));
        return proxy;
    }

    private static IMemApiAction ActionPort(List<uint> pulses, Func<ActionQueueRead?> queue)
        => DispatchProxyStub.Create<IMemApiAction>((method, args) =>
        {
            if (method.Name == nameof(IMemApiAction.ReadActionQueue))
                return queue();
            if (method.Name == nameof(IMemApiAction.PulseHotbarAction))
                pulses.Add((uint)args![0]!);
            return null;
        });
}
