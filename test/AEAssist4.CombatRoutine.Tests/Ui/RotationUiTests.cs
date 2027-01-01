using System.Reflection;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;

using AEAssist4.Config;
using AEAssist4.Framework.Log;
using Dalamud.Plugin.Services;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;

namespace AEAssist4.CombatRoutine.Tests;

// 作者面板与服务面测试：配置读写、写入失败可见性、热键与浮层接线。
// 与共享 `CoreLogger.SetDalamudLog`（静态字段）的其他测试同属独占 collection，避免并行串味。
[Collection("CoreLogger Dalamud sink")]
public sealed class RotationUiTests
{
    [Theory]
    [InlineData("""{"formatVersion":1,"revision":3,"payload":{"value":"bad"},"extra":true}""")]
    [InlineData("""{"formatVersion":1,"revision":3}""")]
    [InlineData("""{"formatVersion":1,"revision":3,"payload":null}""")]
    [InlineData("""{"formatVersion":1,"payload":{"value":"bad"}}""")]
    public async Task AtomicStoreRecoversBackupWhenEnvelopeIsInvalid(string invalid)
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        await using var store = new AtomicJsonStore<TestPayload>(path, 1, new("default"));
        await store.SaveAsync(new("one"), 1, TestContext.Current.CancellationToken);
        await store.SaveAsync(new("two"), 2, TestContext.Current.CancellationToken);
        await File.WriteAllTextAsync(path, invalid, TestContext.Current.CancellationToken);

        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(AtomicJsonRecoveryKind.Backup, loaded.Recovery);
        Assert.Equal(1, loaded.Revision);
        Assert.Equal("one", loaded.Payload.Value);
        using var envelope = JsonDocument.Parse(await File.ReadAllTextAsync(path + ".bak", TestContext.Current.CancellationToken));
        Assert.Equal(["formatVersion", "revision", "payload"], envelope.RootElement.EnumerateObject().Select(x => x.Name).ToArray());
    }

    [Fact]
    public void AtomicStoreMigrationIsPureAndStepwise()
    {
        var input = new TestPayload("a");
        IReadOnlyDictionary<int, Func<TestPayload, TestPayload>> migrations = new Dictionary<int, Func<TestPayload, TestPayload>> { [1] = value => value with { Value = value.Value + "b" }, [2] = value => value with { Value = value.Value + "c" } };
        Assert.Equal(new TestPayload("abc"), AtomicJsonStore<TestPayload>.Migrate(input, 1, 3, migrations));
        Assert.Equal(new TestPayload("abc"), AtomicJsonStore<TestPayload>.Migrate(input, 1, 3, migrations));
        Assert.Equal("a", input.Value);
    }

    [Fact]
    public async Task AtomicStoreBoundsFailuresCoalescesUpdatesAndDrainsOnClose()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        await using (var store = new AtomicJsonStore<TestPayload>(path, 1, new("default")))
        {
            for (var revision = 1; revision <= 100; revision++)
                Assert.Equal(AtomicJsonSaveKind.Accepted, store.QueueSave(new(revision.ToString()), revision, TestContext.Current.CancellationToken).Kind);
            Assert.Equal(AtomicJsonSaveKind.RejectedStale, store.QueueSave(new("stale"), 99, TestContext.Current.CancellationToken).Kind);
            await store.DrainAsync();
        }

        await using (var reopened = new AtomicJsonStore<TestPayload>(path, 1, new("default")))
        {
            var loaded = await reopened.LoadAsync(TestContext.Current.CancellationToken);
            Assert.Equal("100", loaded.Payload.Value);
        }

        var rejectedPath = Path.Combine(directory.Path, "blocked");
        Directory.CreateDirectory(rejectedPath);
        await using (var rejected = new AtomicJsonStore<TestPayload>(rejectedPath, 1, new("default")))
        {
            rejected.QueueSave(new("nope"), 1, TestContext.Current.CancellationToken);
            await rejected.DrainAsync();
            Assert.True(rejected.State.HasFailure);
            Assert.Equal(1, rejected.State.LastFailedRevision);
        }
    }

    [Fact]
    public async Task CancelledRevisionDoesNotTouchDiskOrBlockTheNextWrite()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        var store = new AtomicJsonStore<TestPayload>(path, 1, new("default"));
        await using var lifetime = store.ConfigureAwait(true);
        store.QueueSave(new("cancelled"), 1, new CancellationToken(canceled: true));
        var state = await store.DrainAsync();
        Assert.Equal(0, state.LastFailedRevision);
        Assert.False(state.HasFailure);
        Assert.False(File.Exists(path));
        Assert.False(File.Exists(path + ".tmp"));
        await store.SaveAsync(new("next"), 2, TestContext.Current.CancellationToken);
        Assert.False(store.State.HasFailure);
        Assert.Equal("next", (await store.LoadAsync(TestContext.Current.CancellationToken)).Payload.Value);
    }

    [Theory]
    [InlineData(SettingValueKind.OrderedUniqueList)]
    [InlineData(SettingValueKind.CustomOpenerSteps)]
    public void StoredListRejectsUnrelatedFieldsWhenItsArrayIsMissing(SettingValueKind kind)
    {
        var stored = new RotationUiService.StoredValue(kind, Text: "wrong-field");
        Assert.False(stored.TryValue(out _));
    }

    [Fact]
    public async Task AtomicStoreRejectsWritesRacingWithCloseAndRecoversLater()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        var store = new AtomicJsonStore<TestPayload>(path, 1, new("default"));
        store.QueueSave(new("saved"), 1, TestContext.Current.CancellationToken);
        var close = store.DisposeAsync().AsTask();
        var result = store.QueueSave(new("late"), 2, TestContext.Current.CancellationToken);
        await close;
        Assert.Equal(AtomicJsonSaveKind.RejectedClosed, result.Kind);

        await using var reopened = new AtomicJsonStore<TestPayload>(path, 1, new("default"));
        Assert.Equal("saved", (await reopened.LoadAsync(TestContext.Current.CancellationToken)).Payload.Value);
        reopened.QueueSave(new("recovered"), 2, TestContext.Current.CancellationToken);
        await reopened.DrainAsync();
        Assert.Equal("recovered", (await reopened.LoadAsync(TestContext.Current.CancellationToken)).Payload.Value);
    }

    [Fact]
    public async Task SnapshotIsFrameBoundTypedAndMergedIntoContractSettings()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var definition = Definition();
        var service = new RotationUiService();
        await using var session = service.CreateSession(identity, PackageSessionKey.Create("rotation"), directory.Path, definition, new HashSet<string> { "command" });
        var frame = session.Snapshot.Controls;
        var contracted = session.ContractSettings;
        Assert.True(session.SetControl("enabled", SettingValue.FromBool(false)));
        Assert.True(frame.Read("enabled", SettingValueKind.Bool).Value.Bool);
        session.PublishFrame();
        Assert.False(session.Snapshot.Controls.Read("enabled", SettingValueKind.Bool).Value.Bool);
        Assert.Equal(SettingReadStatus.WrongKind, session.Snapshot.Controls.Read("enabled", SettingValueKind.OptionKey).Kind);
        // 契约设置也是按帧绑定的：旧引用还停在上一帧，新引用才看得到改动。
        Assert.True(contracted["enabled"].Bool);
        Assert.False(session.ContractSettings["enabled"].Bool);
        // 合并后的契约设置：控件 + 设定共用一个字典。
        Assert.Equal("a", session.ContractSettings["mode"].Text);
    }

    [Fact]
    public async Task SettingsPublishedOnUpdateWithoutAPlayerSnapshot()
    {
        using var directory = new TemporaryDirectory();
        var world = new SimulatedCombatWorld();
        world.SetSourceLoss(true);
        var configuration = new Configuration { Probe = new ProbeSettings { Enabled = false } };
        var actions = CombatRoutineServiceStubs.Action();
        var auras = CombatRoutineServiceStubs.Aura();
        using var routine = CombatRoutineTestHost.Create(actions, auras, CombatRoutineServiceStubs.Client(), world,
            configuration, CombatRoutineServiceStubs.PluginInterface(), new EncounterTimelineLoader(), null,
            new WorldProbe(configuration, actions, auras));
        var rotation = new HarnessRotation([], _ => ResolverResult.NoDecision);
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var ui = new RotationUiService();
        var definition = new RotationUi([], [new("offline", "demo.offline", UiControlKind.Toggle, SettingValue.FromBool(false))], []);
        await using var session = ui.CreateSession(identity, rotation.SessionKey, directory.Path, definition, new HashSet<string>());
        ((ICombatRoutineHost)routine).SetCurrentRotation(new("package", "package.dll", rotation, session, identity, rotation.SessionKey));
        ui.SetCurrent(session);
        var dispatcher = new RecordingDispatcher();
        var input = new RecordingInput
        {
            State = new(IsFocused: true, IsTyping: false, IsPaused: false, InCombat: false,
                PressedKeys: new HashSet<int>(), Control: false, Shift: false, Alt: false),
        };
        var hotkeys = new CombatRoutineHotkeys(ui, dispatcher, input, new HotkeyCapture());

        var previous = session.Snapshot.Settings;
        Assert.True(session.SetSetting("offline", SettingValue.FromBool(true)));
        Assert.False(session.Snapshot.Settings.Read("offline", SettingValueKind.Bool).Value.Bool);

        routine.ProcessFrame(hotkeys, new TimelineInterpreter(), dispatcher);

        Assert.Equal(1, routine.Snapshot.PublishDiagnostics.SkippedNoPlayer);
        Assert.False(previous.Read("offline", SettingValueKind.Bool).Value.Bool);
        Assert.True(session.Snapshot.Settings.Read("offline", SettingValueKind.Bool).Value.Bool);
        Assert.True(Assert.IsAssignableFrom<IReadOnlyDictionary<string, SettingValue>>(rotation.SettingsValues)["offline"].Bool);
    }

    [Fact]
    public void InvalidStandardSchemasAreRejectedAtomically()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var commands = new HashSet<string> { "command" };
        Assert.Throws<ArgumentException>(() => service.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("rotation"), directory.Path, new([new("x", "x", UiControlKind.Slider, SettingValue.FromFiniteDouble(2), Minimum: 3, Maximum: 1)], [], []), commands));
        Assert.Throws<ArgumentException>(() => service.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("rotation"), directory.Path, new([new("x", "x", UiControlKind.Select, SettingValue.FromOptionKey("missing"), [new("a", "a")])], [], []), commands));
        Assert.Throws<ArgumentException>(() => service.CreateSession(new(new("p"), new("r")), PackageSessionKey.Create("rotation"), directory.Path, Definition() with { Controls = [new("run", "run", UiControlKind.Button, Binding: new(BindingKind.Mutation, "missing"))] }, commands));
    }

    [Fact]
    public async Task HotkeysUseOnlyBindingsAndHostContext()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        await using var session = service.CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
        Assert.Equal(HotkeyDispatchKind.None, session.EvaluateHotkey(Input(65, typing: true, now: 1_000)).Kind);
        session.EvaluateHotkey(Input(0, now: 1_100));
        var dispatch = session.EvaluateHotkey(Input(65, control: true, now: 1_200));
        Assert.Equal(HotkeyDispatchKind.NamedCommand, dispatch.Kind);
        Assert.Equal("command", dispatch.Name);
        Assert.True(session.SetHotkey("command", true, new(66, Shift: true)));
        Assert.Equal(HotkeyDispatchKind.None, session.EvaluateHotkey(Input(65, control: true, now: 1_300)).Kind);
        // 键位换过之后再按要跨过 1 秒保底（同一个热键 key 共用一份计时）。
        Assert.Equal(HotkeyDispatchKind.NamedCommand, session.EvaluateHotkey(Input(66, shift: true, now: 2_300)).Kind);
        Assert.Throws<ArgumentException>(() => service.CreateSession(new(new("package"), new("invalid")), PackageSessionKey.Create("rotation"), directory.Path, Definition() with { Hotkeys = [new("bad", "bad", new(66), new(BindingKind.Command, "missing"))] }, new HashSet<string>()));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"values":null}""")]
    public async Task MissingUiDictionariesRecoverFromBackup(string invalidPayload)
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        await CheckAsync(RotationUiService.ControlPanelFile, new RotationUiService.ValueFile(identity, new()));
        await CheckAsync(RotationUiService.HostPreferencesFile, new RotationUiService.PreferenceFile(identity, new()));
        await CheckAsync(RotationUiService.HotkeysFile, new RotationUiService.HotkeyFile(identity, new()));

        async Task CheckAsync<T>(string file, T payload)
        {
            var path = Path.Combine(directory.Path, file);
            var token = TestContext.Current.CancellationToken;
            var store = new AtomicJsonStore<T>(path, 1, payload);
            await using var lifetime = store.ConfigureAwait(true);
            await store.SaveAsync(payload, 1, token);
            File.Move(path, path + ".bak");
            var invalid = $$"""{"formatVersion":1,"revision":2,"payload":{{invalidPayload}}}""";
            await File.WriteAllTextAsync(path, invalid, token).ConfigureAwait(true);
            var loaded = await store.LoadAsync(token);
            Assert.Equal(AtomicJsonRecoveryKind.Backup, loaded.Recovery);
            Assert.Equal(1, loaded.Revision);
        }
    }

    [Fact]
    public async Task NullOverridesKeepDefaultsAndOtherBindingsAndPreferences()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        const string first = "custom.hotkey.1";
        const string second = "custom.hotkey.2";
        var file = new RotationUiService.HotkeyFile(identity,
            new() { ["command"] = null!, [first] = null!, [second] = new(true, new(66)) },
            [new(first, 10, "One"), new(second, 20, "Two")]);
        await WriteAsync(RotationUiService.HotkeysFile, file);
        var preferences = new RotationUiService.PreferenceFile(identity, new()
        {
            [nameof(HostPreferenceKey.AllowMovementActions)] = null!,
            [nameof(HostPreferenceKey.TargetSwitchDelayMs)] = new(SettingValueKind.FiniteDouble, Number: 350),
        });
        await WriteAsync(RotationUiService.HostPreferencesFile, preferences);

        using var service = new RotationUiService();
        await using var session = service.CreateSession(identity, PackageSessionKey.Create("rotation"),
            directory.Path, Definition(), new HashSet<string> { "command" });
        await WaitUntilAsync(() =>
        {
            session.PublishFrame();
            return session.CustomHotkeys.Count == 2
                && session.ReadPreference(HostPreferenceKey.TargetSwitchDelayMs, SettingValueKind.FiniteDouble).Value.Number == 350;
        }, "saved hotkeys and preferences to load", maxAttempts: 100);
        Assert.True(session.ReadPreference(HostPreferenceKey.AllowMovementActions, SettingValueKind.Bool).Value.Bool);
        Assert.Equal(350, session.ReadPreference(HostPreferenceKey.TargetSwitchDelayMs, SettingValueKind.FiniteDouble).Value.Number);
        Assert.Equal((true, new HotkeyChord(65, Control: true)), session.ReadHotkey("command"));
        Assert.Equal((true, default(HotkeyChord)), session.ReadHotkey(first));
        Assert.Equal((true, new HotkeyChord(66)), session.ReadHotkey(second));

        async Task WriteAsync<T>(string name, T payload)
        {
            var store = new AtomicJsonStore<T>(Path.Combine(directory.Path, name), 1, payload);
            await using var lifetime = store.ConfigureAwait(true);
            await store.SaveAsync(payload, 1, TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public async Task ClosingBeforePublicationMergesEditedKeysWithSavedControlsSettingsAndPreferences()
    {
        using var directory = new TemporaryDirectory();
        using var service = new RotationUiService();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var definition = new RotationUi(
            [Toggle("control"), Toggle("savedControl")],
            [Toggle("setting"), Toggle("savedSetting")], []);
        IRotationUiSession Open() => service.CreateSession(identity, PackageSessionKey.Create("rotation"),
            directory.Path, definition, new HashSet<string>());
        static UiControl Toggle(string key) => new(key, "demo." + key, UiControlKind.Toggle, SettingValue.FromBool(false));

        await using (var first = Open())
        {
            Assert.True(first.SetControl("control", SettingValue.FromBool(true)));
            Assert.True(first.SetControl("savedControl", SettingValue.FromBool(true)));
            Assert.True(first.SetSetting("setting", SettingValue.FromBool(true)));
            Assert.True(first.SetSetting("savedSetting", SettingValue.FromBool(true)));
            Assert.True(first.SetPreference(HostPreferenceKey.WeaveSafetyMarginMs, SettingValue.FromFiniteDouble(125)));
            Assert.True(first.SetPreference(HostPreferenceKey.AllowMovementActions, SettingValue.FromBool(false)));
        }

        await using (var editing = Open())
        {
            Assert.True(editing.SetControl("control", SettingValue.FromBool(false)));
            Assert.True(editing.SetSetting("setting", SettingValue.FromBool(false)));
            Assert.True(editing.SetPreference(HostPreferenceKey.WeaveSafetyMarginMs, SettingValue.FromFiniteDouble(180)));
            editing.Close();
        }

        var token = TestContext.Current.CancellationToken;
        var controls = await LoadAsync(RotationUiService.ControlPanelFile);
        var settings = await LoadAsync(RotationUiService.PrivateSettingsFile);
        await using var store = new AtomicJsonStore<RotationUiService.PreferenceFile>(
            Path.Combine(directory.Path, RotationUiService.HostPreferencesFile), 1, new(identity, new()));
        var preferences = await store.LoadAsync(token);
        Assert.Equal(AtomicJsonRecoveryKind.Main, preferences.Recovery);
        Assert.False(controls["control"].Bool);
        Assert.True(controls["savedControl"].Bool);
        Assert.False(settings["setting"].Bool);
        Assert.True(settings["savedSetting"].Bool);
        Assert.Equal(180, preferences.Payload.Values[nameof(HostPreferenceKey.WeaveSafetyMarginMs)].Number);
        Assert.False(preferences.Payload.Values[nameof(HostPreferenceKey.AllowMovementActions)].Bool);

        async Task<Dictionary<string, RotationUiService.StoredValue>> LoadAsync(string name)
        {
            await using var values = new AtomicJsonStore<RotationUiService.ValueFile>(
                Path.Combine(directory.Path, name), 1, new(identity, new()));
            var loaded = await values.LoadAsync(token);
            Assert.Equal(AtomicJsonRecoveryKind.Main, loaded.Recovery);
            return loaded.Payload.Values;
        }
    }

    [Theory]
    [InlineData(true, false, false)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, true, false)]
    [InlineData(false, true, true)]
    public async Task EarlyBuiltInHotkeyEditProtectsCustomBindingsAcrossRecoveryAndClose(
        bool publish, bool lockedAtOpen, bool keepLocked)
    {
        using var directory = new TemporaryDirectory();
        using var service = new RotationUiService();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var path = Path.Combine(directory.Path, RotationUiService.HotkeysFile);
        var custom = new CustomHotkeyDefinition("custom.hotkey.1", 7557, "Peloton", CustomHotkeyTargetKind.PartySlot, 4);
        var stored = new RotationUiService.HotkeyFile(identity,
            new() { ["command"] = new(false, new(67)), [custom.Key] = new(true, new(69, Alt: true)) }, [custom]);
        var token = TestContext.Current.CancellationToken;
        await using var store = new AtomicJsonStore<RotationUiService.HotkeyFile>(path, 1, new(identity, new()));
        await store.SaveAsync(new(identity, new()), 14, token);
        await store.SaveAsync(stored, 15, token);
        Assert.True(File.Exists(path + ".bak"));

        using var fileLock = lockedAtOpen ? File.Open(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None) : null;
        var session = service.CreateSession(identity, PackageSessionKey.Create("rotation"), directory.Path,
            Definition(), new HashSet<string> { "command" });
        var edited = new HotkeyChord(66, Shift: true);
        await using (session)
        {
            if (publish)
                fileLock?.Dispose();
            Assert.True(session.SetHotkey("command", true, edited));
            if (!keepLocked)
                fileLock?.Dispose();
            if (publish)
            {
                await WaitUntilAsync(() =>
                {
                    session.PublishFrame();
                    return session.Persistence.Hotkeys.LastSavedRevision > 0;
                }, "merged hotkey save");
                Assert.Equal(custom, Assert.Single(session.CustomHotkeys));
                Assert.Equal((true, edited), session.ReadHotkey("command"));
                Assert.Equal((true, new HotkeyChord(69, Alt: true)), session.ReadHotkey(custom.Key));
            }
            session.Close();
        }
        fileLock?.Dispose();

        var loaded = await store.LoadAsync(token);
        Assert.Equal(AtomicJsonRecoveryKind.Main, loaded.Recovery);
        Assert.Equal(custom, Assert.Single(loaded.Payload.CustomHotkeys!));
        Assert.Equal(stored.Values[custom.Key], loaded.Payload.Values[custom.Key]);
        if (keepLocked)
        {
            Assert.True(session.Persistence.Hotkeys.HasFailure);
            Assert.Equal(15, loaded.Revision);
            Assert.Equal(stored.Values["command"], loaded.Payload.Values["command"]);
        }
        else
        {
            Assert.True(loaded.Revision > 15);
            Assert.Equal(new RotationUiService.HotkeyOverride(true, edited), loaded.Payload.Values["command"]);
        }
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public async Task AddingACustomHotkeyBeforeRecoveryKeepsBothKeysAndBindings(bool publish, bool grouped)
    {
        using var directory = new TemporaryDirectory();
        using var service = new RotationUiService();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var primaryKey = grouped ? "combat" : RotationUiService.SynthesizedHotkeysPaneKey;
        var definition = Definition();
        if (grouped)
            definition = definition with
            {
                Panes =
                [
                    new(primaryKey, "demo.combat", OverlayPaneKind.Hotkeys, ["command"]),
                    new("utility", "demo.utility", OverlayPaneKind.Hotkeys, ["command"]),
                ],
            };
        IRotationUiSession Open() => service.CreateSession(identity, PackageSessionKey.Create("rotation"),
            directory.Path, definition, new HashSet<string> { "command" });

        CustomHotkeyDefinition first;
        CustomHotkeyDefinition second;
        await using (var original = Open())
        {
            first = Assert.IsType<CustomHotkeyDefinition>(original.AddCustomHotkey(7557, "Peloton"));
            Assert.True(original.SetHotkey(first.Key, true, new(65, Alt: true)));
            var layout = OverlayLayoutEdit.Update(original.OverlayLayout, primaryKey, pane => pane with
            {
                Order = [first.Key, "command"],
                Hidden = [first.Key],
            });
            if (grouped)
                layout = OverlayLayoutEdit.Update(layout, "utility", pane => pane with { Hidden = ["command"] });
            Assert.True(original.ApplyOverlayLayout(layout));
        }
        await using (var editing = Open())
        {
            second = Assert.IsType<CustomHotkeyDefinition>(editing.AddCustomHotkey(3, "Sprint"));
            Assert.NotEqual(first.Key, second.Key);
            Assert.True(editing.SetHotkey(second.Key, true, new(66, Shift: true)));
            if (publish)
                await AssertRecoveredAsync(editing);
            editing.Close();
        }

        await using var restored = Open();
        await AssertRecoveredAsync(restored);
        var third = Assert.IsType<CustomHotkeyDefinition>(restored.AddCustomHotkey(7548, "Arm's Length"));
        Assert.NotEqual(first.Key, third.Key);
        Assert.NotEqual(second.Key, third.Key);
        Assert.True(restored.RemoveCustomHotkey(second.Key));
        Assert.Equal([first, third], restored.CustomHotkeys);

        async Task AssertRecoveredAsync(IRotationUiSession session)
        {
            await WaitUntilAsync(() =>
            {
                session.PublishFrame();
                return session.CustomHotkeys.Count == 2 && session.OverlayLayout.Revision > 0;
            }, "both custom hotkeys and the saved layout");
            Assert.Contains(first, session.CustomHotkeys);
            Assert.Contains(second, session.CustomHotkeys);
            Assert.Equal((true, new HotkeyChord(65, Alt: true)), session.ReadHotkey(first.Key));
            Assert.Equal((true, new HotkeyChord(66, Shift: true)), session.ReadHotkey(second.Key));
            var pane = Assert.Single(session.OverlayLayout.Panes, item => item.PaneKey == primaryKey);
            Assert.Equal([first.Key, "command", second.Key], pane.Order);
            Assert.Equal([first.Key], pane.Hidden);
            if (grouped)
            {
                var utility = Assert.Single(session.OverlayLayout.Panes, item => item.PaneKey == "utility");
                Assert.Equal(["command"], utility.Order);
                Assert.Equal(["command"], utility.Hidden);
            }
        }
    }

    [Fact]
    public async Task HotkeyOverridePersistsAndIsUsedByReloadedSession()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var service = new RotationUiService();
        var session = service.CreateSession(identity, PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
        try
        {
            Assert.True(session.SetHotkey("command", true, new(66, Shift: true)));
        }
        finally
        {
            await session.DisposeAsync();
        }

        await using var reloaded = service.CreateSession(identity, PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
        var dispatch = default(HotkeyDispatch);
        await WaitUntilAsync(() =>
        {
            reloaded.PublishFrame();
            dispatch = reloaded.EvaluateHotkey(Input(66, shift: true));
            return dispatch.Kind != HotkeyDispatchKind.None;
        }, "reloaded hotkey override to take effect", maxAttempts: 100);

        Assert.Equal(HotkeyDispatchKind.NamedCommand, dispatch.Kind);
        Assert.Equal(HotkeyDispatchKind.None, reloaded.EvaluateHotkey(Input(65, control: true)).Kind);
    }

    // 配置写入失败必须落入 store 状态并打 Error 日志，避免用户改设置后无提示回退。
    [Fact]
    public async Task AFailedConfigWriteBecomesObservable()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "rotation-control-panel.json");
        // 让目标路径写不进去：建一个同名目录占住它。临时文件照写，最后的 File.Move 必失败
        // （异常类型见下面断言）。
        Directory.CreateDirectory(path);

        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);
        try
        {
            var session = new RotationUiService().CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
            try
            {
                // 用户改了一个值：`SetControl` 返回 true 只代表"值合法且已入队"，不代表落盘成功；
                // 内存快照里立刻就是新值。这个语义不要动（它正是"改完看起来一切正常"的来源），
                // 这条只把"其实没写进去"变成看得见的事实。
                Assert.True(session.SetControl("enabled", SettingValue.FromBool(false)));
                session.PublishFrame();
                Assert.False(session.Snapshot.Controls.Read("enabled", SettingValueKind.Bool).Value.Bool);
            }
            finally
            {
                // DisposeAsync 是排空已接受写入的边界，跑完之后失败一定已经记进 store 状态。
                await session.DisposeAsync();
            }

            var controls = session.Persistence.Controls;
            Assert.True(controls.HasFailure, "写入失败没有出现在会话暴露的 Persistence 上。");
            Assert.Equal(nameof(IOException), controls.LastFailure);
            Assert.Equal(1, controls.LastFailedRevision);
            // 失败按文件记账：另外三个文件没被牵连，面板也不该说它们失败。
            Assert.False(session.Persistence.Settings.HasFailure);

            // 状态由"无失败"翻成"有失败"时必须打一条 Error，且带文件路径与异常类型：这是用户
            // 唯一的线索（界面上的提示只说"见日志"）。
            var line = Assert.Single(log.ErrorsMatching(LogSanitizer.Sanitize(path)));
            Assert.Contains(nameof(IOException), line, StringComparison.Ordinal);
        }
        finally
        {
            CoreLogger.SetDalamudLog(null!);
        }
    }

    // 同类失败只报一次 Error 防刷屏；换了异常类型或换了 store 文件必须重新上报。
    [Fact]
    public async Task RepeatedFailuresDoNotFloodTheLogButADifferentFailureIsReported()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        Directory.CreateDirectory(path);

        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);
        try
        {
            await using var store = new AtomicJsonStore<FlakyPayload>(path, 1, new("default"));

            store.QueueSave(new("one"), 1, TestContext.Current.CancellationToken);
            await store.DrainAsync();
            store.QueueSave(new("two"), 2, TestContext.Current.CancellationToken);
            await store.DrainAsync();
            // 两次同类型失败共一条 Error（第二次只降到 Debug，Release 构建里根本不收）。
            var first = Assert.Single(log.ErrorsMatching(LogSanitizer.Sanitize(path)));
            Assert.Contains(nameof(IOException), first, StringComparison.Ordinal);

            // payload 自引用 → 序列化当场抛 JsonException，它是另一种失败，必须再报一条。
            var cyclic = new FlakyPayload("three");
            cyclic.Self = cyclic;
            store.QueueSave(cyclic, 3, TestContext.Current.CancellationToken);
            await store.DrainAsync();

            var lines = log.ErrorsMatching(LogSanitizer.Sanitize(path));
            Assert.Equal(2, lines.Length);
            Assert.Contains(nameof(JsonException), lines[1], StringComparison.Ordinal);
            Assert.Equal(nameof(JsonException), store.State.LastFailure);
        }
        finally
        {
            CoreLogger.SetDalamudLog(null!);
        }
    }

    // 去重按 store 实例隔离，不同文件各自的首次失败均应记录一条 Error。
    [Fact]
    public async Task TwoFilesFailingWithTheSameExceptionEachGetTheirOwnErrorLine()
    {
        using var directory = new TemporaryDirectory();
        var controlPanel = Path.Combine(directory.Path, RotationUiService.ControlPanelFile);
        var privateSettings = Path.Combine(directory.Path, RotationUiService.PrivateSettingsFile);
        Directory.CreateDirectory(controlPanel);
        Directory.CreateDirectory(privateSettings);

        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);
        try
        {
            await using var controls = new AtomicJsonStore<TestPayload>(controlPanel, 1, new("default"));
            await using var settings = new AtomicJsonStore<TestPayload>(privateSettings, 1, new("default"));

            controls.QueueSave(new("one"), 1, TestContext.Current.CancellationToken);
            await controls.DrainAsync();
            settings.QueueSave(new("one"), 1, TestContext.Current.CancellationToken);
            await settings.DrainAsync();

            // 两个文件、同一个异常类型、都是各自的第一次失败：两条 Error，一条含一个路径。
            var lines = log.ErrorsMatching(LogSanitizer.Sanitize(directory.Path));
            Assert.Equal(2, lines.Length);
            Assert.Contains(lines, line => line.Contains(LogSanitizer.Sanitize(controlPanel), StringComparison.Ordinal));
            Assert.Contains(lines, line => line.Contains(LogSanitizer.Sanitize(privateSettings), StringComparison.Ordinal));
            Assert.Equal(nameof(IOException), controls.State.LastFailure);
            Assert.Equal(nameof(IOException), settings.State.LastFailure);
        }
        finally
        {
            CoreLogger.SetDalamudLog(null!);
        }
    }

    // 后续成功写入必须复位失败状态，否则既往失败常驻面板且复位后新失败无法再报。
    [Fact]
    public async Task AFailedConfigWriteClearsAfterASuccessfulWrite()
    {
        using var directory = new TemporaryDirectory();
        var path = Path.Combine(directory.Path, "state.json");
        Directory.CreateDirectory(path);

        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);
        try
        {
            await using var store = new AtomicJsonStore<TestPayload>(path, 1, new("default"));

            store.QueueSave(new("one"), 1, TestContext.Current.CancellationToken);
            await store.DrainAsync();
            Assert.True(store.State.HasFailure);

            // 路径让开之后写循环必须恢复正常：失败不能被钉死在状态里。
            Directory.Delete(path);
            store.QueueSave(new("two"), 2, TestContext.Current.CancellationToken);
            await store.DrainAsync();
            Assert.False(store.State.HasFailure);
            Assert.Equal(2, store.State.LastSavedRevision);
            Assert.Equal("two", (await store.LoadAsync(TestContext.Current.CancellationToken)).Payload.Value);

            // 复位之后再一次失败是新的失败，要重新报一条。
            File.Delete(path);
            Directory.CreateDirectory(path);
            store.QueueSave(new("three"), 3, TestContext.Current.CancellationToken);
            await store.DrainAsync();
            Assert.True(store.State.HasFailure);
            Assert.Equal(2, log.ErrorsMatching(LogSanitizer.Sanitize(path)).Length);
        }
        finally
        {
            CoreLogger.SetDalamudLog(null!);
        }
    }

    // 面板那一行的判据。ImGui 在无头测试进程里没有 context（调它是进程级访问违例，连 catch
    // 都走不到），所以断言落在"面板画什么"上：同一个纯函数，正常时返回 null（不画），
    // 失败时带上文件名与异常类型。
    [Fact]
    public async Task TheAuthoringPanelNoticeAppearsOnlyWhenAWriteFailed()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var service = new RotationUiService();
        Directory.CreateDirectory(Path.Combine(directory.Path, RotationUiService.ControlPanelFile));
        var session = service.CreateSession(identity, PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
        try
        {
            Assert.True(session.SetControl("enabled", SettingValue.FromBool(false)));
            // 写循环的 `File.Move` 在 await 之后跑（池线程），等失败落进 store 状态为止——
            // 面板也是这么读的：每帧直接读 `Persistence`，不做任何缓存。
            await WaitUntilAsync(
                () => session.Persistence.Controls.HasFailure,
                "control panel write failure to surface",
                maxAttempts: 200);

            var notice = AcrComponentRenderer.UnsavedSettingsNotice(session);
            Assert.NotNull(notice);
            Assert.Contains(RotationUiService.ControlPanelFile, notice, StringComparison.Ordinal);
            Assert.Contains(nameof(IOException), notice, StringComparison.Ordinal);
        }
        finally
        {
            await session.DisposeAsync();
        }

        // 落盘正常时面板提示函数返回 null，避免既往失败常驻界面。
        using var healthy = new TemporaryDirectory();
        var ok = service.CreateSession(identity, PackageSessionKey.Create("rotation"), healthy.Path, Definition(), new HashSet<string> { "command" });
        try
        {
            Assert.Null(AcrComponentRenderer.UnsavedSettingsNotice(ok));
            Assert.True(ok.SetControl("enabled", SettingValue.FromBool(false)));
        }
        finally
        {
            await ok.DisposeAsync();
        }
        Assert.False(ok.Persistence.Controls.HasFailure);
        Assert.Null(AcrComponentRenderer.UnsavedSettingsNotice(ok));
    }

    // 热键被门拦截时须输出带当前生效缩写键位（如 `S+K`）的 `hotkey gate:` 日志，与角标规则一致。
    [Fact]
    public async Task ABlockedHotkeyLogsTheEffectiveChordAndTheBlockingGate()
    {
        using var directory = new TemporaryDirectory();
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);
        try
        {
            await using var session = new RotationUiService().CreateSession(new(new("package"), new("rotation")), PackageSessionKey.Create("rotation"), directory.Path, Definition(), new HashSet<string> { "command" });
            // 声明里的键位是 Ctrl+A，用户改成 Shift+K。
            Assert.True(session.SetHotkey("command", enabled: true, new HotkeyChord(VirtualKeys.VK_K, Shift: true)));

            Assert.False(session.EvaluateHotkeys(Input(VirtualKeys.VK_K, shift: true) with { IsStopped = true }, _ => true));

            var line = Assert.Single(log.InfosMatching("hotkey gate:"));
            Assert.Contains("stopped=True", line, StringComparison.Ordinal);
            Assert.Contains("blocked=S+K", line, StringComparison.Ordinal);
            Assert.DoesNotContain("Ctrl+A", line, StringComparison.Ordinal);
        }
        finally
        {
            CoreLogger.SetDalamudLog(null!);
        }
    }

    [Fact]
    public void OrderedListEditAddAppendsRespectingUniquenessAndCapacity()
    {
        var added = OrderedListEdit.Add(["a"], "b", capacity: 3);
        Assert.Equal(["a", "b"], added);

        // 重复项、空白项或已达上限时均返回 null，不产生无效修改。
        Assert.Null(OrderedListEdit.Add(["a", "b"], "a", capacity: 3));
        Assert.Null(OrderedListEdit.Add(["a", "b"], "", capacity: 3));
        Assert.Null(OrderedListEdit.Add(["a", "b", "c"], "d", capacity: 3));
    }

    [Fact]
    public void OrderedListEditRelocateSupportsNonAdjacentMovesAndRejectsInvalidBounds()
    {
        IReadOnlyList<string> items = ["a", "b", "c", "d"];

        var forward = OrderedListEdit.Relocate(items, 0, 3);
        Assert.Equal(["b", "c", "d", "a"], forward);

        var backward = OrderedListEdit.Relocate(items, 3, 1);
        Assert.Equal(["a", "d", "b", "c"], backward);

        Assert.Null(OrderedListEdit.Relocate(items, 2, 2));
        Assert.Null(OrderedListEdit.Relocate(items, -1, 2));
        Assert.Null(OrderedListEdit.Relocate(items, 1, 4));
        Assert.Null(OrderedListEdit.Relocate([], 0, 0));
    }

    [Fact]
    public void AcrComponentRendererSliderSnapsToStepAndChecksBounds()
    {
        var bounded = new UiControl("lock", "demo.lock", UiControlKind.Slider, SettingValue.FromFiniteDouble(60), Minimum: 15, Maximum: 180, Step: 5);
        Assert.True(AcrComponentRenderer.HasFiniteSliderBounds(bounded));
        Assert.Equal(20d, AcrComponentRenderer.SnapSliderValue(18.2, bounded), 6);
        Assert.Equal(15d, AcrComponentRenderer.SnapSliderValue(10.0, bounded), 6);
        Assert.Equal(180d, AcrComponentRenderer.SnapSliderValue(190.0, bounded), 6);

        var halfStep = new UiControl("safety", "demo.safety", UiControlKind.Slider, SettingValue.FromFiniteDouble(2), Minimum: 0, Maximum: 5, Step: 0.5);
        Assert.Equal(2.5d, AcrComponentRenderer.SnapSliderValue(2.3, halfStep), 6);
        Assert.Equal("%.1f", AcrComponentRenderer.DragFormat(halfStep.Step));
        Assert.Equal("%.0f", AcrComponentRenderer.DragFormat(bounded.Step));
    }

    [Fact]
    public void AcrComponentRendererRejectionPersistsUntilExpiry()
    {
        AcrComponentRenderer.ClearRejectionForTests();
        try
        {
            var sessionA = PackageSessionKey.Create("session-a");
            var sessionB = PackageSessionKey.Create("session-b");

            AcrComponentRenderer.RecordRejection(sessionA, "run", "combat.authoring_request_rejected", nowMs: 1_000);

            Assert.Equal("combat.authoring_request_rejected", AcrComponentRenderer.ActiveRejectionMessageKey(sessionA, "run", 1_000));
            Assert.Equal("combat.authoring_request_rejected", AcrComponentRenderer.ActiveRejectionMessageKey(sessionA, "run", 3_499));
            Assert.Null(AcrComponentRenderer.ActiveRejectionMessageKey(sessionA, "run", 3_500));
            Assert.Null(AcrComponentRenderer.ActiveRejectionMessageKey(sessionA, "other", 1_500));
            Assert.Null(AcrComponentRenderer.ActiveRejectionMessageKey(sessionB, "run", 1_500));
        }
        finally
        {
            AcrComponentRenderer.ClearRejectionForTests();
        }
    }

    [Fact]
    public async Task IsApplicableReflectsControlDependencies()
    {
        using var directory = new TemporaryDirectory();
        var definition = new RotationUi(
            [
                new("gate", "demo.gate", UiControlKind.Toggle, SettingValue.FromBool(false)),
                new("child", "demo.child", UiControlKind.Toggle, SettingValue.FromBool(true),
                    Dependencies: [new("gate", UiDependencyOperator.Equals, SettingValue.FromBool(true))]),
            ],
            [],
            []);

        await using var session = new RotationUiService().CreateSession(
            new(new("package"), new("rotation")),
            PackageSessionKey.Create("deps"),
            directory.Path,
            definition,
            new HashSet<string>());

        Assert.True(session.IsApplicable("gate"));
        Assert.False(session.IsApplicable("child"));

        Assert.True(session.SetControl("gate", SettingValue.FromBool(true)));
        Assert.True(session.IsApplicable("child"));
    }

    [Fact]
    public async Task ClearHotkeyAndZeroKeyCodeUnbindAndPersistAcrossReload()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("package"), new("rotation"));
        var service = new RotationUiService();
        var session = service.CreateSession(identity, PackageSessionKey.Create("clear-hk"), directory.Path, Definition(), new HashSet<string> { "command" });
        try
        {
            Assert.True(session.ClearHotkey("command"));
            var (enabled, chord) = session.ReadHotkey("command");
            Assert.False(enabled);
            Assert.Equal(0, chord.KeyCode);
            Assert.Equal(HotkeyDispatchKind.None, session.EvaluateHotkey(Input(65, control: true, now: 2_000)).Kind);

            // 也允许直接通过 SetHotkey(KeyCode=0) 清空键码并归一化修饰键。
            Assert.True(session.SetHotkey("command", enabled: true, new HotkeyChord(0, Control: true, Shift: true)));
            var (_, clearedChord) = session.ReadHotkey("command");
            Assert.Equal(default, clearedChord);

            Assert.True(session.ClearHotkey("command"));
        }
        finally
        {
            await session.DisposeAsync();
        }

        await using var reloaded = service.CreateSession(identity, PackageSessionKey.Create("clear-hk"), directory.Path, Definition(), new HashSet<string> { "command" });
        await WaitUntilAsync(() =>
        {
            reloaded.PublishFrame();
            return reloaded.ReadHotkey("command").Chord.KeyCode == 0;
        }, "cleared hotkey to reload", maxAttempts: 100);

        Assert.Equal(0, reloaded.ReadHotkey("command").Chord.KeyCode);
        Assert.False(reloaded.ReadHotkey("command").Enabled);
        Assert.Equal(HotkeyDispatchKind.None, reloaded.EvaluateHotkey(Input(65, control: true, now: 3_000)).Kind);
    }

    [Fact]
    public async Task RotationUiServiceRecordsTransientGateDiagnosisWithZeroAllocWhenIdle()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var definition = new RotationUi(
            [],
            [],
            [new("burst", "demo.burst", new(VirtualKeys.VK_K, Control: true), new(BindingKind.Command, "command"), CombatOnly: true)]);
        await using var session = service.CreateSession(
            new(new("package"), new("rotation")),
            PackageSessionKey.Create("gate-diag"),
            directory.Path,
            definition,
            new HashSet<string> { "command" });

        // 空闲（无按键）时热键求值不记录拦截且零堆分配。
        var idleInput = Input(0, now: 1_000);
        var beforeIdleSeq = service.LastGateDiagnosis.Sequence;
        Func<HotkeyDispatch, bool> accept = static _ => true;
        for (var i = 0; i < 20; i++)
            _ = session.EvaluateHotkeys(idleInput, accept); // warmup

        var minAllocated = long.MaxValue;
        for (var round = 0; round < 8; round++)
        {
            var before = GC.GetAllocatedBytesForCurrentThread();
            for (var i = 0; i < 100; i++)
                Assert.False(session.EvaluateHotkeys(idleInput, accept));
            minAllocated = Math.Min(minAllocated, GC.GetAllocatedBytesForCurrentThread() - before);
        }
        Assert.Equal(0, minAllocated);
        Assert.Equal(beforeIdleSeq, service.LastGateDiagnosis.Sequence);

        // 暂停门拦截时记录 Paused 与对应键位。
        Assert.False(session.EvaluateHotkeys(Input(VirtualKeys.VK_K, control: true, now: 2_000) with { IsPaused = true }, accept));
        var pausedDiag = service.LastGateDiagnosis;
        Assert.True(pausedDiag.Sequence > beforeIdleSeq);
        Assert.Equal(HotkeyGateReason.Paused, pausedDiag.Reason);
        Assert.Equal(VirtualKeys.VK_K, pausedDiag.BlockedChord.KeyCode);
        Assert.Equal(2_000, pausedDiag.ObservedAtMs);

        // 战斗外按下 CombatOnly 热键记录 CombatOnly。
        Assert.False(session.EvaluateHotkeys(Input(VirtualKeys.VK_K, control: true, now: 3_000) with { InCombat = false }, _ => true));
        var combatOnlyDiag = service.LastGateDiagnosis;
        Assert.True(combatOnlyDiag.Sequence > pausedDiag.Sequence);
        Assert.Equal(HotkeyGateReason.CombatOnly, combatOnlyDiag.Reason);
        Assert.Equal(VirtualKeys.VK_K, combatOnlyDiag.BlockedChord.KeyCode);
    }

    [Fact]
    public void DutyModeQuickAndOptionKeysResolveAllModesAndHighEndState()
    {
        Assert.Equal("combat.duty_mode.auto", StatusCapsule.DutyModeOptionKey(CombatDutyMode.Auto));
        Assert.Equal("combat.duty_mode.casual", StatusCapsule.DutyModeOptionKey(CombatDutyMode.Casual));
        Assert.Equal("combat.duty_mode.high_end", StatusCapsule.DutyModeOptionKey(CombatDutyMode.HighEnd));

        Assert.Equal("combat.duty_mode.auto_high_end", StatusCapsule.DutyModeQuickKey(CombatDutyMode.Auto, isHighEndDuty: true));
        Assert.Equal("combat.duty_mode.auto_casual", StatusCapsule.DutyModeQuickKey(CombatDutyMode.Auto, isHighEndDuty: false));
        Assert.Equal("combat.duty_mode.casual", StatusCapsule.DutyModeQuickKey(CombatDutyMode.Casual, isHighEndDuty: true));
        Assert.Equal("combat.duty_mode.casual", StatusCapsule.DutyModeQuickKey(CombatDutyMode.Casual, isHighEndDuty: false));
        Assert.Equal("combat.duty_mode.high_end", StatusCapsule.DutyModeQuickKey(CombatDutyMode.HighEnd, isHighEndDuty: false));
        Assert.Equal("combat.duty_mode.high_end", StatusCapsule.DutyModeQuickKey(CombatDutyMode.HighEnd, isHighEndDuty: true));
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string description, int maxAttempts = 200)
    {
        for (var attempt = 0; attempt < maxAttempts; attempt++)
        {
            if (condition())
                return;
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Fail($"Timed out waiting for {description}.");
    }

    private static RotationUi Definition() => new([new("enabled", "demo.enabled", UiControlKind.Toggle, SettingValue.FromBool(true)), new("run", "demo.run", UiControlKind.Button, Binding: new(BindingKind.Mutation, "mutation"))], [new("mode", "demo.mode", UiControlKind.Select, SettingValue.FromOptionKey("a"), [new("a", "demo.a")])], [new("command", "demo.command", new(65, Control: true), new(BindingKind.Command, "command"), Priority: 5)], Mutations: [new("mutation", "mode", SettingValue.FromOptionKey("a"))]);
    // now 有默认值只是省事；同一个热键 key 只要被派发过两次，第二次就得让它跨过 1 秒保底。
    private static HostInputState Input(int keyCode, bool typing = false, bool control = false, bool shift = false, long now = 1_000) => new(true, typing, false, true, keyCode > 0 ? new HashSet<int> { keyCode } : new HashSet<int>(), control, shift, false, now);
    private sealed record TestPayload(string Value);
    // 同一个 store 上要能造出两种不同的失败：`Self` 指回自己 → 序列化抛 JsonException，
    // 与"目标路径被占住"的 IOException 是两回事。
    private sealed record FlakyPayload(string Value)
    {
        public FlakyPayload? Self { get; set; }
    }

    // `CoreLogger.SetDalamudLog` 是进程级静态字段：断言只认本用例 GUID 路径，DispatchProxy 见 `RecordingPluginLog`。
}
