using System.Text.Json;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs;
using AEAssist4.Simulation;
using Xunit;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.CombatRoutine.Tests;

// 用游戏队列替身验证热栏连按的时间窗、归属和停止条件。
[Collection(CombatLogCollection.Name)]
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
    public void NativeRequestDiagnosticsLogRejectedAndAdjustedActionsWithoutVerboseLogging()
    {
        using var directory = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = JobId.Bard, Role = JobRole.RangedDps, Level = 100 });
        var rejected = new ActionUseResult(false, ActionUseFailureKind.UseActionFailed, "UseAction returned false")
        {
            NativeSubmittedActionId = 16507u
        };
        var unresolved = ActionUseResult.Fail(ActionUseFailureKind.TargetResolutionFailed, "target disappeared");
        var replaced = ActionUseResult.Success with { NativeSubmittedActionId = 36987u };
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => (uint)args![0]! == 7422u ? 36986u : (uint)args[0]!,
            nameof(IMemApiAction.TryUseAction) => (uint)args![0]! switch
            {
                7422u => replaced,
                16507u => rejected,
                3577u => unresolved,
                _ => ActionUseResult.Success
            },
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { SimulateHotbarPress = false }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput(), new HotkeyCapture());
        world.Advance(100);
        service.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        CoreLogger.Initialize(directory.Path);
        CoreLogger.SetMinimumLevel(LogLevel.Info);
        try
        {
            var target = ResolvedActionTarget.ForObjectId(9);
            var intent = new ActionIntent(new("foul"), ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget);
            var catalog = new ActionCatalog([new(intent.ActionKey, ContractActionKind.Gcd, 7422u, ActionTargetCompatibility.Hostile, true)]);
            using var firstRotation = InstallTestGcdRotation(service, catalog, intent.ActionKey, JobId.Bard, _ => { });
            using var session = new CombatLogSession(directory.Path, "native-request-test", world.Clock);
            CombatLog.SetCurrent(session);
            var start = new CombatLogStartInfo(
                TerritoryId: 1063, ContentId: null, DutyName: null, JobId: "Bard", JobCode: "BRD",
                RotationKey: null, RotationName: null, RuntimeSessionId: 1, Trigger: CombatStartTrigger.InCombat,
                EncounterTimeline: null, JobTimeline: null, VerboseLog: false, CoreVersion: "test",
                StartedAtMonoMs: world.MonotonicTimeMs);
            session.BeginFight(start);
            var path = Assert.IsType<string>(session.ActiveFilePath);

            IActionExecutionHost host = service;
            for (var frame = 0; frame < 8; frame++)
            {
                Assert.True(host.Request(intent, 7422u, target));
                Assert.False(host.Request(intent with { ActionKey = new("xenoglossy") }, 16507u, target));
                Assert.True(host.Request(intent with { ActionKey = new("paradox") }, 25797u, target));
            }
            Assert.False(host.Request(intent with { ActionKey = new("target-lost") }, 3577u, target));
            var exactHost = (IExactActionExecutionHost)service;
            for (var attempt = 0; attempt < 8; attempt++)
                exactHost.ReportExactActionIdChanged(intent, 7422u, 0, target);

            using var nextRotation = InstallTestGcdRotation(service, catalog, intent.ActionKey, JobId.Bard, _ => { });
            Assert.False(session.IsFightActive);
            session.BeginFight(start with { RuntimeSessionId = 2 });
            var nextPath = Assert.IsType<string>(session.ActiveFilePath);
            Assert.NotEqual(path, nextPath);
            exactHost.ReportExactActionIdChanged(intent, 7422u, 0, target);
            session.EndFight(CombatEndReason.CombatEnded);

            Assert.Collection(ReadDiagnostics(path),
                row => Check(row, "foul", 7422, 36987, 36986, true, "None"),
                row => Check(row, "xenoglossy", 16507, 16507, 16507, false, "UseActionFailed"),
                row => Check(row, "target-lost", 3577, null, 3577, false, "TargetResolutionFailed"),
                row => Check(row, "foul", 7422, null, null, false, "ActionIdChanged", observedId: 0));
            Check(Assert.Single(ReadDiagnostics(nextPath)), "foul", 7422, null, null, false, "ActionIdChanged", observedId: 0);
        }
        finally
        {
            CombatLog.ClearCurrent();
            CoreLogger.Shutdown();
        }

        var logs = Directory.GetFiles(directory.Path, "Log-*.log");
        var lines = File.ReadAllLines(Assert.Single(logs))
            .Where(line => line.Contains("ACR native action:", StringComparison.Ordinal)).ToArray();
        Assert.Collection(lines,
            line => Assert.Contains("key=foul frozenId=7422 nativeId=36987 hotbarId=36986 target=9 accepted=True failure=None", line),
            line => Assert.Contains("key=xenoglossy frozenId=16507 nativeId=16507 hotbarId=16507 target=9 accepted=False failure=UseActionFailed", line),
            line => Assert.Contains("key=target-lost frozenId=3577 nativeId=unknown hotbarId=3577 target=9 accepted=False failure=TargetResolutionFailed", line),
            line => Assert.Contains("key=foul frozenId=7422 nativeId=unknown hotbarId=unknown target=9 accepted=False failure=ActionIdChanged observedId=0", line),
            line => Assert.Contains("key=foul frozenId=7422 nativeId=unknown hotbarId=unknown target=9 accepted=False failure=ActionIdChanged observedId=0", line));
        Assert.All(lines, line => Assert.DoesNotContain("polyglot", line));

        static IEnumerable<JsonElement> ReadDiagnostics(string path)
        {
            foreach (var line in File.ReadLines(path))
            {
                using var record = JsonDocument.Parse(line);
                if (record.RootElement.GetProperty("ev").GetString() == "sched.exec.native_action")
                    yield return record.RootElement.GetProperty("d").Clone();
            }
        }

        static void Check(JsonElement row, string key, uint frozenId, uint? nativeId, uint? hotbarId, bool accepted,
            string failure, uint? observedId = null)
        {
            Assert.Equal(key, row.GetProperty("action").GetString());
            Assert.Equal(frozenId, row.GetProperty("frozenId").GetUInt32());
            var native = row.GetProperty("nativeId");
            Assert.Equal(nativeId, native.ValueKind == JsonValueKind.Null ? null : native.GetUInt32());
            var hotbar = row.GetProperty("hotbarId");
            Assert.Equal(hotbarId, hotbar.ValueKind == JsonValueKind.Null ? null : hotbar.GetUInt32());
            var observed = row.GetProperty("observedId");
            Assert.Equal(observedId, observed.ValueKind == JsonValueKind.Null ? null : observed.GetUInt32());
            Assert.Equal(9UL, row.GetProperty("targetId").GetUInt64());
            Assert.Equal(accepted, row.GetProperty("accepted").GetBoolean());
            Assert.Equal(failure, row.GetProperty("failure").GetString());
            Assert.False(row.TryGetProperty("polyglot", out _));
        }
    }

    [Fact]
    public void NinjutsuBaseDispatchSuppressesSuccessWarningTracksBaseQueueAndStillLogsFailure()
    {
        using var directory = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        const ulong enemyId = 7UL;
        world.SetPlayer(world.Player with { Job = JobId.Ninja, Role = JobRole.MeleeDps, Level = 70 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        world.Declare(SimulatedActionSpec.Gcd(2260u, recastMs: 1_500, rangeYalms: 20f) with { ReplacementInto = 2271u });
        world.Declare(SimulatedActionSpec.Gcd(2271u, recastMs: 1_500, rangeYalms: 20f));
        // 先打一发其他 GCD 并精确推进至剩余 300ms 的 GCD 排队窗，避免受职业固有加速影响。
        world.Declare(SimulatedActionSpec.Gcd(2240u, recastMs: 2_500, rangeYalms: 20f));
        Assert.True(world.TryUseAction(2240u, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(enemyId)).Succeeded);
        var gcdRemainMs = (long)Math.Ceiling(world.GetRemainingGCDMs());
        Assert.True(gcdRemainMs > 300);
        world.Advance(gcdRemainMs - 300);
        Assert.True(HotbarPressSequence.InQueueWindow(world.GetRemainingGCDMs()));

        IMemApiAction api = world;
        var queue = new ActionQueueRead(0, 0, 1);
        var pulses = new List<uint>();
        var acceptNext = true;
        var ninjutsuKey = new ActionCatalogKey("ninjutsu");

        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => api.ReadCurrentCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => api.CurrentCastingActionId(),
            nameof(IMemApiAction.IsUnlocked) => true,
            nameof(IMemApiAction.IsLevelEnough) => true,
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
            nameof(IMemApiAction.CheckActionRange) => ActionRangeCheck.Ok,
            nameof(IMemApiAction.RecastGroup) => api.RecastGroup((uint)args![0]!),
            nameof(IMemApiAction.ReadActionSequence) => api.ReadActionSequence(),
            nameof(IMemApiAction.ReadActionQueue) => queue,
            nameof(IMemApiAction.ReadCombo) => api.ReadCombo(),
            nameof(IMemApiAction.ReadPhantomActions) => api.ReadPhantomActions(),
            nameof(IMemApiAction.PulseHotbarAction) => RecordPulse((uint)args![0]!),
            nameof(IMemApiAction.TryUseAction) => SimulateNinjutsuUse((uint)args![0]!, (ResolvedActionTarget)args[2]!),
            _ => DispatchProxyStub.Default(method.ReturnType)
        });
        var config = new Configuration
        {
            Probe = new ProbeSettings { Enabled = false },
            CombatRoutine = new CombatRoutineSettings { SimulateHotbarPress = true }
        };
        var auras = CombatRoutineServiceStubs.Aura();
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;
        var dispatcher = new RecordingDispatcher();
        var timeline = new TimelineInterpreter();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
        var catalog = new ActionCatalog([new(ninjutsuKey, ContractActionKind.Gcd, 2260u, ActionTargetCompatibility.Hostile, true)]);
        using var rotation = InstallTestGcdRotation(service, catalog, ninjutsuKey, JobId.Ninja, _ => { });
        var target = ResolvedActionTarget.ForObjectId(enemyId);
        var intent = new ActionIntent(ninjutsuKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget);

        CoreLogger.Initialize(directory.Path);
        CoreLogger.SetMinimumLevel(LogLevel.Info);
        try
        {
            using var session = new CombatLogSession(directory.Path, "ninjutsu-base-dispatch-test", world.Clock);
            CombatLog.SetCurrent(session);
            session.BeginFight(new CombatLogStartInfo(
                TerritoryId: 837, ContentId: null, DutyName: null, JobId: "Ninja", JobCode: "NIN",
                RotationKey: null, RotationName: null, RuntimeSessionId: 1, Trigger: CombatStartTrigger.InCombat,
                EncounterTimeline: null, JobTimeline: null, VerboseLog: false, CoreVersion: "test",
                StartedAtMonoMs: world.MonotonicTimeMs));
            var path = Assert.IsType<string>(session.ActiveFilePath);

            // 1. 进入 GCD 排队窗并让调度器正式提交派生水遁(2271)，底层经基础忍术(2260)受理并写入队列(2260)。
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Contains(service.Snapshot.Attempts, attempt => attempt.ActionKey == ninjutsuKey && attempt.State == ActionAttemptState.Submitted);
            Assert.Equal(2260u, queue.ActionId);
            Assert.Equal([2271u, 2260u], pulses);

            // 2. 推进至 140ms 脉冲节拍且仍处同一排队窗时，_hotbarPresses 应继续按基础 ID(2260)脉冲热栏。
            pulses.Clear();
            world.Advance(140);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Equal([2260u], pulses);

            // 3. 原生队列在序号未推进时静默清空，TrackPendingQueuedGcd 应取消在途 attempt。
            queue = new ActionQueueRead(0, 0, queue.Sequence);
            world.Advance(16);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Contains(service.Snapshot.Attempts, attempt => attempt.ActionKey == ninjutsuKey && attempt.State == ActionAttemptState.Cancelled);

            // 4. 模拟基础忍术(2260)提交失败，诊断日志仍应如实记录，而前面成功派发不应产生警告。
            acceptNext = false;
            IActionExecutionHost host = service;
            Assert.False(host.Request(intent, 2271u, target));
            session.EndFight(CombatEndReason.CombatEnded);

            var rows = new List<JsonElement>();
            foreach (var line in File.ReadLines(path))
            {
                using var record = JsonDocument.Parse(line);
                if (record.RootElement.GetProperty("ev").GetString() == "sched.exec.native_action")
                    rows.Add(record.RootElement.GetProperty("d").Clone());
            }

            var only = Assert.Single(rows);
            Assert.Equal("ninjutsu", only.GetProperty("action").GetString());
            Assert.Equal(2271u, only.GetProperty("frozenId").GetUInt32());
            Assert.Equal(2260u, only.GetProperty("nativeId").GetUInt32());
            Assert.False(only.GetProperty("accepted").GetBoolean());
            Assert.Equal("UseActionFailed", only.GetProperty("failure").GetString());
        }
        finally
        {
            CombatLog.ClearCurrent();
            CoreLogger.Shutdown();
        }

        object? RecordPulse(uint actionId)
        {
            pulses.Add(actionId);
            return null;
        }

        ActionUseResult SimulateNinjutsuUse(uint actionId, ResolvedActionTarget resolvedTarget)
        {
            Assert.Equal(2271u, actionId);
            if (!acceptNext)
            {
                return new ActionUseResult(false, ActionUseFailureKind.UseActionFailed, "rejected")
                {
                    NativeSubmittedActionId = 2260u
                };
            }
            queue = new ActionQueueRead(2260u, resolvedTarget.ObjectId, queue.Sequence);
            return ActionUseResult.Success with { NativeSubmittedActionId = 2260u };
        }
    }

    [Theory]
    [InlineData(false, null, false, false)]
    [InlineData(true, 36986u, false, false)]
    [InlineData(true, 36986u, true, false)]
    [InlineData(true, 0u, true, false)]
    [InlineData(true, 36986u, false, true)]
    public void DisablingSimulateHotbarPressMidQueueResetsSequenceAndStopsPulsesWithoutBlockingQueueConfirmation(
        bool exact, uint? firstObservedId, bool blockedDuringLiveValidation, bool startsWithSampledReplacement)
    {
        const ulong enemyId = 7UL;
        const JobId job = JobId.Bard;
        var entry = new ActionCatalogEntry(new("test_gcd"), ContractActionKind.Gcd, 100u, ActionTargetCompatibility.Hostile, !exact)
        {
            RequiresExactActionId = exact
        };
        var gcdKey = entry.Key;
        var gcdId = entry.CanonicalId;

        var world = new SimulatedCombatWorld();
        world.SetPlayer(world.Player with { Job = job, Role = JobRole.RangedDps, Level = 100 });
        Assert.True(world.TryReadLiveEntity(world.Player.ObjectId, out var player));
        var enemy = CombatRoutineServiceFixture.Enemy(enemyId, 100) with { InCombat = true, PositionYalms = new(1, 0, 0) };
        world.SetEntities([new(player, "Player"), new(enemy, "Boss")]);
        world.SetCurrentTarget(enemyId);
        world.SetEncounter(SimulatedCombatWorld.DefaultEncounter with { InCombat = true, IsPvp = false, DutyState = DutyState.InProgress });
        var original = SimulatedActionSpec.Gcd(gcdId, castMs: 0, recastMs: 2_500, rangeYalms: 25);
        if (startsWithSampledReplacement && firstObservedId is { } replacementId)
        {
            original = original with { ReplacementInto = replacementId };
            world.Declare(SimulatedActionSpec.Gcd(replacementId));
        }
        world.Declare(original);

        var catalog = new ActionCatalog([entry]);

        var pulses = new List<uint>();
        var usedActions = new List<uint>();
        var requestKinds = new List<NativeActionKind>();
        var observedId = blockedDuringLiveValidation ? null : firstObservedId;
        var liveBlocked = blockedDuringLiveValidation;
        var hotbarIdReads = 0;
        IMemApiAction api = world;
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.ReadCurrentCast) => api.ReadCurrentCast(),
            nameof(IMemApiAction.CurrentCastingActionId) => api.CurrentCastingActionId(),
            nameof(IMemApiAction.IsUnlocked) => api.IsUnlocked((uint)args![0]!),
            nameof(IMemApiAction.IsLevelEnough) => api.IsLevelEnough((uint)args![0]!),
            nameof(IMemApiAction.IsReady) => !IsLiveBlocked((uint)args![0]!) && api.IsReady((uint)args[0]!),
            nameof(IMemApiAction.IsReadyOnTarget) => !IsLiveBlocked((uint)args![0]!) && api.IsReadyOnTarget((uint)args[0]!, (ulong)args[1]!),
            nameof(IMemApiAction.CanQueueGcd) => !IsLiveBlocked((uint)args![0]!) && api.CanQueueGcd((uint)args[0]!, (float)args[1]!, (ulong)args[2]!),
            nameof(IMemApiAction.IsActionOffCooldown) => api.IsActionOffCooldown((uint)args![0]!),
            nameof(IMemApiAction.IsResourceSufficient) => api.IsResourceSufficient((uint)args![0]!),
            nameof(IMemApiAction.GetGCDDurationMs) => api.GetGCDDurationMs(),
            nameof(IMemApiAction.GetRemainingGCDMs) => api.GetRemainingGCDMs(),
            "get_AnimationLock" => api.AnimationLock,
            nameof(IMemApiAction.GetCooldownMs) => IsLiveBlocked((uint)args![0]!) ? 800f : api.GetCooldownMs((uint)args[0]!),
            nameof(IMemApiAction.GetCastTimeMs) => api.GetCastTimeMs((uint)args![0]!),
            nameof(IMemApiAction.GetActionRange) => api.GetActionRange((uint)args![0]!),
            nameof(IMemApiAction.CheckActionChange) => ReadAdjustedId((uint)args![0]!),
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
        using var service = CombatRoutineTestHost.Create(
            actions, auras, CombatRoutineServiceStubs.Client(), world, config, CombatRoutineServiceStubs.PluginInterface(),
            new EncounterTimelineLoader(), null, new WorldProbe(config, actions, auras));
        service.IsEnabled = true;

        var isGcdDeferred = false;
        using var rotationHandle = InstallTestGcdRotation(service, catalog, gcdKey, job,
            frame => isGcdDeferred = frame.IsGcdRetryDeferred(gcdKey, enemyId));
        var dispatcher = new RecordingDispatcher();
        var hotkeys = new CombatRoutineHotkeys(new RotationUiService(), dispatcher, new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: true,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false)
        }, new HotkeyCapture());
        var timeline = new TimelineInterpreter();

        if (startsWithSampledReplacement)
        {
            for (var attempt = 0; attempt < 3; attempt++)
            {
                world.Advance(20);
                service.ProcessFrame(hotkeys, timeline, dispatcher);
                Assert.Equal(firstObservedId, FrameQuery.Action(service.Snapshot.LastFrame, gcdKey)?.ResolvedId);
                Assert.Equal(Contracts.ErrorCode.RequestNotAccepted, service.Snapshot.LastResult.ErrorCode);
                Assert.False(isGcdDeferred);
            }

            world.Advance(16);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.True(isGcdDeferred);
            Assert.Empty(requestKinds);
            Assert.Empty(service.Snapshot.Attempts);
            Assert.Empty(pulses);
            Assert.Equal(0, world.ActionRequests);
            world.Declare(original with { ReplacementMinLevel = 101 });
            observedId = null;
        }
        else if (blockedDuringLiveValidation)
        {
            world.Advance(50);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Equal(Contracts.ErrorCode.ActionUnavailable, service.Snapshot.LastResult.ErrorCode);
            Assert.Equal(1, hotbarIdReads);
            observedId = firstObservedId;

            for (var attempt = 0; attempt < 3; attempt++)
            {
                world.Advance(20);
                service.ProcessFrame(hotkeys, timeline, dispatcher);
                Assert.Equal(Contracts.ErrorCode.RequestNotAccepted, service.Snapshot.LastResult.ErrorCode);
            }

            world.Advance(16);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Empty(requestKinds);
            Assert.Empty(service.Snapshot.Attempts);
            Assert.Empty(pulses);
            Assert.Equal(4, hotbarIdReads);
            liveBlocked = false;
            observedId = null;
            world.Advance(600);
        }
        else if (exact)
        {
            world.Advance(50);
            service.ProcessFrame(hotkeys, timeline, dispatcher);
            Assert.Equal([NativeActionKind.ExactAction], requestKinds);
            Assert.Empty(usedActions);
            Assert.Empty(pulses);
            Assert.Empty(service.Snapshot.Attempts);
            Assert.Equal(0, hotbarIdReads);
            observedId = null;
        }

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
        if (exact)
        {
            Assert.All(requestKinds, kind => Assert.Equal(NativeActionKind.ExactAction, kind));
            Assert.Equal(blockedDuringLiveValidation ? 4 : 0, hotbarIdReads);
        }

        ActionUseResult RecordUse(uint actionId, NativeActionKind kind, ResolvedActionTarget target)
        {
            requestKinds.Add(kind);
            if (exact)
                Assert.Equal(usedActions.Count, pulses.Count);
            if (!startsWithSampledReplacement && !blockedDuringLiveValidation && observedId is { } replacementId)
            {
                world.Declare(SimulatedActionSpec.Gcd(replacementId));
                world.Declare(original with { ReplacementInto = replacementId });
            }
            var result = api.TryUseAction(actionId, kind, target);
            if (!startsWithSampledReplacement && !blockedDuringLiveValidation && observedId is { } lateReplacement)
                world.Declare(original with { ReplacementInto = lateReplacement, ReplacementMinLevel = 101 });
            if (result.Succeeded)
                usedActions.Add(actionId);
            return result;
        }

        uint ReadAdjustedId(uint actionId)
        {
            if (actionId == gcdId)
            {
                hotbarIdReads++;
                if (liveBlocked && observedId.HasValue)
                    return observedId.Value;
            }
            return api.CheckActionChange(actionId);
        }

        bool IsLiveBlocked(uint actionId) => liveBlocked && actionId == gcdId;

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
        ActionCatalogKey gcdKey,
        JobId job,
        Action<ICombatFrame> observeFrame)
    {
        var sessionKey = PackageSessionKey.Create("hotbar-test");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        ResolverCallback resolveGcd = (frame, _) =>
        {
            observeFrame(frame);
            return ResolverResult.Execute(new ActionIntent(gcdKey, ContractActionKind.Gcd, ActionLane.Gcd, ActionTarget.CurrentTarget, Source: "test"));
        };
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
