using AEAssist4.Config;
using AEAssist4.Simulator.Mocks;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;
using AEAssist4.Framework.Windows;
using AEAssist4.Framework.Services;

namespace AEAssist4.CombatRoutine.Tests;

// 布局存档与会话持久化测试：验证 `AtomicJsonStore` 与 `IReadOnlyList<string>` 等集合字段的 JSON 往返一致性。
public sealed class OverlayLayoutSessionTests
{
    // 全局主浮窗与外观由宿主 Configuration 持久化，per-ACR 文件保留 Order/Hidden 与非主窗格。
    [Fact]
    public async Task ALayoutSurvivesAReload()
    {
        using var directory = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        using var service = new RotationUiService(config, plugin);

        var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-layout"), directory.Path, Definition(), new HashSet<string>());
        service.SetCurrent(session);
        try
        {
            var edited = OverlayLayoutEdit.Update(session.OverlayLayout, "pane.a",
                pane => pane with { X = 320, Y = 48, PerRow = 2, Hidden = ["a"] });
            edited = OverlayLayoutEdit.SetAllAlpha(edited, 0.6);
            edited = edited with { AccentColor = [0.1, 0.2, 0.3], Clickthrough = true };
            Assert.True(session.ApplyOverlayLayout(edited));
            service.FlushHostOverlaySettings();
        }
        finally
        {
            await session.DisposeAsync();
        }

        var savedConfig = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        using var reloadedService = new RotationUiService(savedConfig.Normalize());
        await using var reloaded = reloadedService.CreateSession(Identity, PackageSessionKey.Create("overlay-layout"), directory.Path, Definition(), new HashSet<string>());
        reloadedService.SetCurrent(reloaded);
        var layout = await WaitForLayout(reloaded, candidate => candidate.Panes[0].Hidden.Count == 1);

        Assert.True(layout.Clickthrough);
        Assert.Equal([0.1, 0.2, 0.3], layout.AccentColor);
        var pane = layout.Panes[0];
        Assert.Equal("pane.a", pane.PaneKey);
        Assert.Equal(320f, pane.X);
        Assert.Equal(48f, pane.Y);
        Assert.Equal(2, pane.PerRow);
        Assert.Equal(0.6, pane.Alpha, 3);
        // 集合字段是往返里最容易丢的那一类：丢了几条、顺序变了、或者变成 null。
        Assert.Equal(["a", "b", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], pane.Order);
        Assert.Equal(["a"], pane.Hidden);
        // 第二格（非主窗格）仍然保留自己的透明度与隐藏列表。
        Assert.Equal(0.6, layout.Panes[1].Alpha, 3);
        Assert.Empty(layout.Panes[1].Hidden);
    }

    // 无存档时按声明默认值初始化，第二格位置与第一格不重叠。
    [Fact]
    public async Task AnExistingLayoutAppendsFrameworkTogglesAfterItsSavedOrder()
    {
        using var directory = new TemporaryDirectory();
        var oldLayout = new OverlayLayout(OverlayLayoutLimits.SchemaVersion, new(Identity), 1,
            [new("pane.a", true, 320, 48, 2, 0.6, true, ["b", "host.combat.out-of-combat", "a", "host.combat.proactive-attack"], ["a", "host.combat.out-of-combat", "host.combat.proactive-attack"])],
            OverlayLayoutLimits.DefaultAccentColor(), false);
        await using (var store = new AtomicJsonStore<OverlayLayout>(
            Path.Combine(directory.Path, RotationUiService.OverlayLayoutFile), 1, oldLayout))
        {
            var saved = store.QueueSave(oldLayout, oldLayout.Revision, TestContext.Current.CancellationToken);
            Assert.Equal(AtomicJsonSaveKind.Accepted, saved.Kind);
            Assert.Equal(oldLayout.Revision, (await store.DrainAsync()).LastSavedRevision);
        }

        var service = new RotationUiService();
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-upgrade"),
            directory.Path, Definition(), new HashSet<string>());
        var layout = await WaitForLayout(session, candidate => candidate.Panes[0].X == 320f);
        var pane = layout.Panes[0];

        Assert.True(pane.Locked);
        Assert.Equal(320f, pane.X);
        Assert.Equal(48f, pane.Y);
        Assert.Equal(2, pane.PerRow);
        Assert.Equal(0.6, pane.Alpha, 3);
        Assert.Equal(["b", "a", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], pane.Order);
        Assert.Equal(["a"], pane.Hidden);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task EarlyOverlayEditRetainsSavedOrderVisibilityAndPanelPlacement(bool publish, bool preview)
    {
        using var directory = new TemporaryDirectory();
        var saved = new OverlayLayout(OverlayLayoutLimits.SchemaVersion, new(Identity), 12,
            [
                new("pane.a", true, 100, 100, 3, 1, true, ["b", "a"], ["b"]),
                new("pane.b", false, 512, 384, 3, 0.6, true, ["b"], []),
            ], OverlayLayoutLimits.DefaultAccentColor(), false)
        {
            StandalonePanels = [new("debug", true, true, 610, 130, 0.7, true)],
        };
        var path = Path.Combine(directory.Path, RotationUiService.OverlayLayoutFile);
        await using var store = new AtomicJsonStore<OverlayLayout>(path, 1, saved);
        store.QueueSave(saved, saved.Revision, TestContext.Current.CancellationToken);
        Assert.Equal(saved.Revision, (await store.DrainAsync()).LastSavedRevision);

        using var service = new RotationUiService();
        await using (var session = service.CreateSession(Identity, PackageSessionKey.Create("early-edit"),
            directory.Path, Definition(), new HashSet<string>(),
            standalonePanels: [new("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false)]))
        {
            service.SetCurrent(session);
            var edited = OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, true);
            edited = OverlayLayoutEdit.Update(edited, "pane.b", pane => pane with { Y = 275 });
            edited = OverlayLayoutEdit.UpdateStandalonePanel(edited, "debug", panel => panel with { X = 755 });
            Assert.True(preview ? RotationUiService.ApplyOverlayLayoutPreview(session, edited) : session.ApplyOverlayLayout(edited));
            if (publish)
                Check(await WaitForLayout(session, layout => layout.Revision > saved.Revision));
        }

        var loaded = await store.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(AtomicJsonRecoveryKind.Main, loaded.Recovery);
        Assert.Equal(loaded.Revision, loaded.Payload.Revision);
        Check(loaded.Payload);

        static void Check(OverlayLayout layout)
        {
            Assert.True(layout.HubOpen);
            Assert.Equal(["b", "a"], layout.Panes[0].Order.Take(2));
            Assert.Equal(["b"], layout.Panes[0].Hidden);
            Assert.False(layout.Panes[1].Visible);
            Assert.Equal(512, layout.Panes[1].X);
            Assert.Equal(275, layout.Panes[1].Y);
            var panel = Assert.Single(layout.StandalonePanels);
            Assert.True(panel.PoppedOut);
            Assert.Equal(755, panel.X);
            Assert.Equal(130, panel.Y);
            Assert.Equal(13, layout.Revision);
        }
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(RotationUiService.OverlayLayoutFile, false)]
    [InlineData(RotationUiService.HotkeysFile, false)]
    [InlineData(RotationUiService.OverlayLayoutFile, true)]
    [InlineData(RotationUiService.HotkeysFile, true)]
    public async Task EarlyHubAndHotkeyEditsPreserveOrderedCustomKeysWhenFilesAreBusy(string? lockedFile, bool keepLocked)
    {
        using var directory = new TemporaryDirectory();
        using var service = new RotationUiService();
        IRotationUiSession Open() => service.CreateSession(Identity, PackageSessionKey.Create("ordered-keys"),
            directory.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });

        string first;
        await using (var original = Open())
        {
            first = Assert.IsType<CustomHotkeyDefinition>(original.AddCustomHotkey(7557, "Peloton")).Key;
            Assert.True(original.ApplyOverlayLayout(OverlayLayoutEdit.Update(original.OverlayLayout, "hotkeys",
                pane => pane with { Order = [first, "burst", "fire"], Hidden = [first] })));
        }

        using var fileLock = lockedFile is null ? null :
            File.Open(Path.Combine(directory.Path, lockedFile), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        string added;
        await using (var session = Open())
        {
            Assert.True(session.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, true)));
            added = Assert.IsType<CustomHotkeyDefinition>(session.AddCustomHotkey(3, "Sprint")).Key;
            if (!keepLocked)
                fileLock?.Dispose();
        }
        fileLock?.Dispose();

        await using var restored = Open();
        var result = await WaitForLayout(restored, layout => layout.Revision > 0);
        var hotkeys = Assert.Single(result.Panes, pane => pane.PaneKey == "hotkeys");
        Assert.Equal([first, "burst", "fire"], hotkeys.Order.Take(3));
        Assert.Equal([first], hotkeys.Hidden);
        Assert.Equal(!keepLocked, result.HubOpen);
        if (!keepLocked || lockedFile != RotationUiService.HotkeysFile)
            Assert.Equal(added, hotkeys.Order[^1]);
    }

    [Theory]
    [InlineData(3, true)]
    [InlineData(OverlayLayoutLimits.SchemaVersion, true)]
    [InlineData(OverlayLayoutLimits.SchemaVersion, false)]
    public async Task MissingLayoutEntriesDoNotDiscardValidPanesOrStandalonePanels(int version, bool missingPane)
    {
        using var directory = new TemporaryDirectory();
        var pane = new OverlayPaneLayout("pane.b", true, 512, 225, 2, 0.6, true, ["b"], []);
        var saved = new OverlayLayout(version, new(Identity), 8, missingPane ? [null!, pane] : [pane],
            OverlayLayoutLimits.DefaultAccentColor(), false)
        {
            StandalonePanels = [null!, new("debug", true, true, 610, 130, 0.7, true)],
        };
        await using var store = new AtomicJsonStore<OverlayLayout>(
            Path.Combine(directory.Path, RotationUiService.OverlayLayoutFile), 1, saved);
        await store.SaveAsync(saved, saved.Revision, TestContext.Current.CancellationToken);
        using var service = new RotationUiService();
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("partial-layout"),
            directory.Path, Definition(), new HashSet<string>(),
            standalonePanels: [new("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false)]);

        var result = await WaitForLayout(session, layout => layout.Revision == saved.Revision);
        Assert.Equal(512, result.Panes[1].X);
        Assert.Equal(610, Assert.Single(result.StandalonePanels).X);
    }

    [Fact]
    public async Task FrameworkToggleValuesAreSharedAcrossRotationOverlays()
    {
        using var directory = new TemporaryDirectory();
        var ui = new RotationUiService();
        await using var first = ui.CreateSession(Identity, PackageSessionKey.Create("overlay-one"),
            Path.Combine(directory.Path, "one"), Definition(), new HashSet<string>());
        await using var second = ui.CreateSession(new(new("package"), new("other")), PackageSessionKey.Create("overlay-two"),
            Path.Combine(directory.Path, "two"), RotationUi.Empty, new HashSet<string>());
        var combat = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA).Service;
        var overlay = new RotationOverlayRenderer(ui, new BindingDispatcher(combat, ui), null!, null!, null!, combat);
        var firstItems = RotationOverlayRenderer.BuildItems(first.Panes[0], first.Definition.Controls, first.Definition.Hotkeys);
        var secondItems = RotationOverlayRenderer.BuildItems(second.Panes[0], second.Definition.Controls, second.Definition.Hotkeys);
        var mitigationKey = FrameworkCombatToggle.AutoMitigation.Key;
        var burstKey = FrameworkCombatToggle.Burst.Key;
        var aoeKey = FrameworkCombatToggle.Aoe.Key;
        var interruptKey = FrameworkCombatToggle.AutoInterrupt.Key;
        var potionKey = FrameworkCombatToggle.AutoPotion.Key;
        Assert.DoesNotContain("host.combat.proactive-attack", firstItems.Keys);
        Assert.DoesNotContain("host.combat.proactive-attack", secondItems.Keys);

        overlay.SetToggle(first, firstItems[mitigationKey], true);
        overlay.SetToggle(first, firstItems[burstKey], false);
        overlay.SetToggle(first, firstItems[aoeKey], false);
        overlay.SetToggle(first, firstItems[interruptKey], false);
        overlay.SetToggle(first, firstItems[potionKey], true);

        Assert.True(combat.IsAutoMitigationEnabled);
        Assert.False(combat.IsBurstEnabled);
        Assert.False(combat.IsAoeEnabled);
        Assert.False(combat.IsAutoInterruptEnabled);
        Assert.True(combat.IsAutoPotionEnabled);
        Assert.True(overlay.ReadToggle(second, secondItems[mitigationKey]));
        Assert.False(overlay.ReadToggle(second, secondItems[burstKey]));
        Assert.False(overlay.ReadToggle(second, secondItems[aoeKey]));
        Assert.False(overlay.ReadToggle(second, secondItems[interruptKey]));
        Assert.True(overlay.ReadToggle(second, secondItems[potionKey]));
        Assert.Equal(["a", "b"], first.ContractSettings.Keys.Order());
        Assert.Empty(second.ContractSettings);
    }

    [Fact]
    public async Task AFreshDirectoryStartsFromThePaneDefaults()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-fresh"), directory.Path, Definition(), new HashSet<string>());

        var layout = session.OverlayLayout;

        Assert.Equal(2, layout.Panes.Count);
        Assert.All(layout.Panes, pane =>
        {
            Assert.True(pane.Visible);
            // 默认锁定：平时点开关、点热键不会误拖，要调位置先在"快捷"里解锁。
            Assert.True(pane.Locked);
            // 两个弹出式快捷栏默认带一层半透明暗底，压在游戏画面上也读得清。
            Assert.Equal(OverlayLayoutLimits.DefaultPaneAlpha, pane.Alpha, 3);
            Assert.InRange(pane.Alpha, 0.5, 0.9);
        });
        Assert.False(layout.Clickthrough);
        // 第二格往下排（尺寸自适应之后判据是纵向错开，不再是比较 X）。
        Assert.NotEqual(layout.Panes[0].Y, layout.Panes[1].Y);
    }

    // 默认窗格包含作者开关与框架开关，两者都进入布局。
    [Fact]
    public async Task ASessionWithoutDeclaredPanesSynthesizesTheTwoDefaultPanes()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        await using var session = service.CreateSession(
            Identity,
            PackageSessionKey.Create("overlay-synthesized"),
            directory.Path,
            DefinitionWithoutPanes(),
            new HashSet<string> { "command" });

        Assert.Equal(2, session.Panes.Count);
        var controls = session.Panes[0];
        var hotkeys = session.Panes[1];

        Assert.Equal(RotationUiService.SynthesizedControlsPaneKey, controls.Key);
        Assert.Equal(RotationUiService.SynthesizedHotkeysPaneKey, hotkeys.Key);
        Assert.Equal(OverlayPaneKind.Controls, controls.Kind);
        Assert.Equal(OverlayPaneKind.Hotkeys, hotkeys.Kind);
        // Controls 窗只收 Toggle：同一声明里的 Slider 与 Button 一个都不许出现。
        Assert.Equal(["a", "b", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], controls.ItemKeys);
        // Hotkeys 窗收全部热键，顺序即声明序。
        Assert.Equal(["fire", "burst"], hotkeys.ItemKeys);
        // 合成出来的那两格才是浮层真正要画的东西：布局里也必须是这两格（不是一份没人用的声明）。
        Assert.Equal(2, session.OverlayLayout.Panes.Count);
        Assert.Equal(controls.Key, session.OverlayLayout.Panes[0].PaneKey);
        Assert.Equal(hotkeys.Key, session.OverlayLayout.Panes[1].PaneKey);
    }

    [Fact]
    public async Task ASessionAddsFrameworkTogglesToOnlyItsPrimaryControlsPane()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        await using var session = service.CreateSession(
            Identity,
            PackageSessionKey.Create("overlay-declared"),
            directory.Path,
            Definition(),
            new HashSet<string>());

        Assert.Equal(2, session.Panes.Count);
        Assert.Equal("pane.a", session.Panes[0].Key);
        Assert.Equal("pane.b", session.Panes[1].Key);
        Assert.NotEqual(RotationUiService.SynthesizedControlsPaneKey, session.Panes[0].Key);
        Assert.NotEqual(RotationUiService.SynthesizedHotkeysPaneKey, session.Panes[1].Key);
        Assert.Equal("pane.a.title", session.Panes[0].TitleKey);
        Assert.Equal(string.Empty, session.Panes[1].TitleKey);
        Assert.Equal(OverlayPaneKind.Controls, session.Panes[0].Kind);
        Assert.Equal(["a", "b", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], session.Panes[0].ItemKeys);
        Assert.Equal(["b"], session.Panes[1].ItemKeys);
        Assert.Equal(2, session.OverlayLayout.Panes.Count);
    }

    [Theory]
    [InlineData("hotkeys", "controls")]
    [InlineData("controls", "controls.1")]
    public async Task ASessionWithOnlyHotkeysGetsAnInteractiveControlsPane(string hotkeyPaneKey, string controlsPaneKey)
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var definition = DefinitionWithoutPanes() with
        {
            Panes = [new(hotkeyPaneKey, string.Empty, OverlayPaneKind.Hotkeys, ["fire", "burst"])],
        };
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-hotkeys-only"),
            directory.Path, definition, new HashSet<string> { "command" });

        Assert.Equal(["fire", "burst"], session.Panes[0].ItemKeys);
        var controls = Assert.Single(session.Panes, pane => pane.Kind == OverlayPaneKind.Controls);
        Assert.Equal(controlsPaneKey, controls.Key);
        var layout = Assert.Single(session.OverlayLayout.Panes, pane => pane.PaneKey == controls.Key);
        Assert.True(layout.Visible);
        var items = RotationOverlayRenderer.BuildItems(controls, session.Definition.Controls, session.Definition.Hotkeys);

        Assert.Collection(layout.Order,
            key => Assert.Equal("combat.auto_mitigation", items[key].LabelKey),
            key => Assert.Equal("combat.burst_enabled", items[key].LabelKey),
            key => Assert.Equal("combat.aoe_enabled", items[key].LabelKey),
            key => Assert.Equal("actions.auto_interrupt", items[key].LabelKey),
            key => Assert.Equal("combat.auto_potion", items[key].LabelKey));
        Assert.All(items.Values, item => Assert.Equal(OverlayItemRenderKind.Toggle, item.RenderKind));
    }

    [Fact]
    public async Task V2JsonFileMigratesToTheCurrentVersionWithoutDroppingExistingPanes()
    {
        using var directory = new TemporaryDirectory();
        var overlayPath = Path.Combine(directory.Path, RotationUiService.OverlayLayoutFile);
        // 写入不含 v3 新字段的 v2 JSON 信封，验证严格反序列化与默认值补全。
        const string v2EnvelopeJson = """
        {
          "formatVersion": 1,
          "revision": 4,
          "payload": {
            "schemaVersion": 2,
            "owner": {
              "rotation": {
                "packageId": { "value": "package" },
                "rotationId": { "value": "rotation" }
              }
            },
            "revision": 4,
            "panes": [
              {
                "paneKey": "pane.a",
                "visible": false,
                "x": 420.5,
                "y": 95.25,
                "perRow": 2,
                "alpha": 0.65,
                "locked": true,
                "order": ["b", "a"],
                "hidden": ["a"]
              }
            ],
            "accentColor": [0.2, 0.8, 0.4],
            "clickthrough": true
          }
        }
        """;
        await File.WriteAllTextAsync(overlayPath, v2EnvelopeJson, TestContext.Current.CancellationToken);

        var service = new RotationUiService();
        await using var session = service.CreateSession(
            Identity,
            PackageSessionKey.Create("v2-to-v3"),
            directory.Path,
            Definition(),
            new HashSet<string>(),
            standalonePanels: [new StandalonePanelDescriptor("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false)]);

        var layout = await WaitForLayout(session, candidate => candidate.Panes[0].X == 420.5f);

        Assert.Equal(OverlayLayoutLimits.SchemaVersion, layout.SchemaVersion);
        Assert.True(layout.Clickthrough);
        Assert.Equal([0.2, 0.8, 0.4], layout.AccentColor);
        Assert.Equal(OverlayLayoutLimits.DefaultIconSize, layout.IconSize);
        Assert.Equal(OverlayLayoutLimits.DefaultPillHeight, layout.PillHeight);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, layout.ItemSpacing);
        Assert.True(layout.HideTitleWhenLocked);
        Assert.False(layout.HubOpen);

        var paneA = layout.Panes[0];
        Assert.False(paneA.Visible);
        Assert.Equal(420.5f, paneA.X);
        Assert.Equal(95.25f, paneA.Y);
        Assert.Equal(2, paneA.PerRow);
        Assert.Equal(0.65, paneA.Alpha, 3);
        Assert.True(paneA.Locked);
        Assert.Equal(["b", "a", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], paneA.Order);
        Assert.Equal(["a"], paneA.Hidden);

        var panel = Assert.Single(layout.StandalonePanels);
        Assert.Equal("debug", panel.PanelKey);
        Assert.False(panel.PoppedOut);
        Assert.True(panel.Visible);
    }

    [Fact]
    public async Task StyleFieldsAndStandalonePanelsSurviveReload()
    {
        using var directory = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        using var service = new RotationUiService(config, plugin);
        var panels = new StandalonePanelDescriptor[]
        {
            new("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false),
        };

        var session = service.CreateSession(Identity, PackageSessionKey.Create("v3-save"), directory.Path, Definition(), new HashSet<string>(), standalonePanels: panels);
        service.SetCurrent(session);
        try
        {
            var edited = OverlayLayoutEdit.SetIconSize(session.OverlayLayout, 52f);
            edited = OverlayLayoutEdit.SetPillHeight(edited, 34f);
            edited = OverlayLayoutEdit.SetItemSpacing(edited, 12f);
            edited = OverlayLayoutEdit.SetHideTitleWhenLocked(edited, false);
            edited = OverlayLayoutEdit.SetHubOpen(edited, true);
            edited = OverlayLayoutEdit.ToggleStandalonePanelPopout(edited, "debug");
            edited = OverlayLayoutEdit.UpdateStandalonePanel(edited, "debug", p => p with { X = 600, Y = 150, Locked = true });
            Assert.True(session.ApplyOverlayLayout(edited));
            service.FlushHostOverlaySettings();
        }
        finally
        {
            await session.DisposeAsync();
        }

        var savedConfig = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        using var reloadedService = new RotationUiService(savedConfig.Normalize());
        await using var reloaded = reloadedService.CreateSession(Identity, PackageSessionKey.Create("v3-reload"), directory.Path, Definition(), new HashSet<string>(), standalonePanels: panels);
        reloadedService.SetCurrent(reloaded);
        var layout = await WaitForLayout(reloaded, candidate => candidate.HubOpen);

        Assert.Equal(52f, layout.IconSize);
        Assert.Equal(34f, layout.PillHeight);
        Assert.Equal(12f, layout.ItemSpacing);
        Assert.False(layout.HideTitleWhenLocked);
        Assert.True(layout.HubOpen);

        var panel = Assert.Single(layout.StandalonePanels);
        Assert.Equal("debug", panel.PanelKey);
        Assert.True(panel.PoppedOut);
        Assert.True(panel.Visible);
        Assert.Equal(600f, panel.X);
        Assert.Equal(150f, panel.Y);
        Assert.True(panel.Locked);
    }

    [Fact]
    public async Task CapsuleMigratesOnlyFromActiveRotationAndFollowsSwitchesAndReloads()
    {
        using var firstDir = new TemporaryDirectory();
        using var secondDir = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        var secondId = new RotationIdentity(new PackageId("other"), new RotationId("other"));
        await SeedLegacyLayout(firstDir.Path, Identity, 1004, 46);
        await SeedLegacyLayout(secondDir.Path, secondId, 1020, 42);

        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        using var service = new RotationUiService(config, plugin);
        await using var first = service.CreateSession(Identity, PackageSessionKey.Create("first"), firstDir.Path, Definition(), new HashSet<string>());
        await using var second = service.CreateSession(secondId, PackageSessionKey.Create("second"), secondDir.Path, Definition(), new HashSet<string>());
        // 非当前职业先完成读盘，不能抢走迁移来源。
        Assert.Equal(1020f, (await WaitForLayout(second, l => l.Revision == 1)).CapsuleX);
        Assert.Null(config.StatusCapsule);
        Assert.Null(config.SharedOverlay);
        service.SetCurrent(first);
        Assert.Null(config.StatusCapsule);
        Assert.Null(config.SharedOverlay);
        var initial = await WaitForLayout(first, l => l.Revision == 1);
        Assert.Equal(1004f, config.StatusCapsule?.X);
        Assert.Equal(46f, config.StatusCapsule?.Y);
        Assert.Equal(1004f, config.SharedOverlay?.Controls?.X);
        Assert.Equal(46f, config.SharedOverlay?.Controls?.Y);
        service.SetCurrent(second);
        Assert.Equal(initial.CapsuleX, second.OverlayLayout.CapsuleX);
        Assert.Equal(initial.CapsuleY, second.OverlayLayout.CapsuleY);
        // 主 Controls 窗格位置现已全局共用，切换到第二个 ACR 后继承 first 迁移过来的坐标。
        Assert.Equal(1004f, second.OverlayLayout.Panes[0].X);
        Assert.Equal(46f, second.OverlayLayout.Panes[0].Y);

        var moved = OverlayLayoutEdit.SetCapsulePosition(second.OverlayLayout, 310, 85);
        Assert.True(second.ApplyOverlayLayout(moved with
        {
            CapsulePositionLocked = true,
            CapsuleVisible = false,
            CapsuleCompact = true,
            CapsuleCompactItems = CompactCapsuleItems.None,
            CapsuleCompactHidesOverlays = true,
            CapsuleActivityVisible = false,
        }));
        service.SetCurrent(null);
        service.SetCurrent(first);
        Assert.Equal(1004f, first.OverlayLayout.Panes[0].X);
        Assert.Equal(310f, first.OverlayLayout.CapsuleX);
        Assert.Equal(85f, first.OverlayLayout.CapsuleY);
        Assert.True(first.OverlayLayout.CapsulePositionLocked);
        Assert.False(first.OverlayLayout.CapsuleVisible);
        Assert.True(first.OverlayLayout.CapsuleCompact);
        Assert.Equal(CompactCapsuleItems.None, first.OverlayLayout.VisibleCapsuleItems);
        Assert.True(first.OverlayLayout.CapsuleCompactHidesOverlays);
        Assert.False(first.OverlayLayout.CapsuleActivityVisible);

        // 启动时先使用全局设置，随后读回旧职业布局也不能覆盖它。
        Assert.Null(plugin.GetPluginConfig());
        service.FlushCapsuleSettings();
        var saved = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        Assert.True(saved.StatusCapsule?.CompactHidesOverlays);
        Assert.Equal(CompactCapsuleItems.None, saved.StatusCapsule?.CompactItems);
        Assert.False(saved.StatusCapsule?.ActivityCapsuleVisible);
        Assert.True(saved.StatusCapsule?.PositionLocked);
        using var restarted = new RotationUiService(saved.Normalize());
        await using var reopened = restarted.CreateSession(Identity, PackageSessionKey.Create("reopen"), firstDir.Path, Definition(), new HashSet<string>());
        restarted.SetCurrent(reopened);
        Assert.Equal(310f, reopened.OverlayLayout.CapsuleX);
        var restored = await WaitForLayout(reopened, l => l.Revision == 1);
        Assert.Equal(1004f, restored.Panes[0].X);
        Assert.Equal(310f, restored.CapsuleX);
        Assert.Equal(85f, restored.CapsuleY);
        Assert.False(restored.CapsuleVisible);
        Assert.True(restored.CapsuleCompact);
        Assert.Equal(CompactCapsuleItems.None, restored.VisibleCapsuleItems);
        Assert.True(restored.CapsuleCompactHidesOverlays);
        Assert.False(restored.CapsuleActivityVisible);
        Assert.True(restored.CapsulePositionLocked);
    }

    // 精简模式显示项与位置锁只存在宿主共享配置；per-ACR 布局文件不得写出这些字段，重开后仍能恢复用户选择。
    [Fact]
    public async Task SharedCapsuleOnlyFieldsStayOutOfTheRotationLayoutFileAndRestoreFromSharedSettings()
    {
        using var directory = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        await SeedLegacyLayout(directory.Path, Identity, 372, 61);
        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        using (var service = new RotationUiService(config, plugin))
        {
            var session = service.CreateSession(Identity, PackageSessionKey.Create("compact-items"), directory.Path, Definition(), new HashSet<string>());
            service.SetCurrent(session);
            try
            {
                await WaitForLayout(session, layout => layout.Revision == 1);
                var edited = OverlayLayoutEdit.SetCapsulePositionLocked(
                    OverlayLayoutEdit.SetCapsuleCompactItems(
                        OverlayLayoutEdit.SetCapsuleCompact(session.OverlayLayout, true),
                        CompactCapsuleItems.None),
                    true);
                Assert.True(session.ApplyOverlayLayout(edited));
                service.FlushCapsuleSettings();
            }
            finally
            {
                await session.DisposeAsync();
            }
        }

        var raw = await File.ReadAllTextAsync(Path.Combine(directory.Path, RotationUiService.OverlayLayoutFile), TestContext.Current.CancellationToken);
        Assert.Contains("\"capsuleCompact\":", raw, StringComparison.Ordinal);
        Assert.DoesNotContain("capsuleCompactItems", raw, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("capsulePositionLocked", raw, StringComparison.OrdinalIgnoreCase);

        var saved = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        Assert.Equal(CompactCapsuleItems.None, saved.StatusCapsule?.CompactItems);
        Assert.True(saved.StatusCapsule?.PositionLocked);
        using var restarted = new RotationUiService(saved.Normalize());
        await using var reopened = restarted.CreateSession(Identity, PackageSessionKey.Create("compact-items-reopen"), directory.Path, Definition(), new HashSet<string>());
        restarted.SetCurrent(reopened);
        var restored = await WaitForLayout(reopened, layout => layout.Revision == 2);
        Assert.True(restored.CapsuleCompact);
        Assert.Equal(CompactCapsuleItems.None, restored.VisibleCapsuleItems);
        Assert.True(restored.CapsulePositionLocked);
    }

    [Fact]
    public async Task SharedOverlayMigratesOnlyFromActiveRotationAndFollowsSwitchesAndReloads()
    {
        using var firstDir = new TemporaryDirectory();
        using var secondDir = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        var secondId = new RotationIdentity(new PackageId("baseclass"), new RotationId("gladiator"));

        await SeedLegacyFullOverlay(firstDir.Path, Identity,
            controlsKey: "controls", controlsX: 210f, controlsY: 120f, controlsPerRow: 3, controlsAlpha: 0.55, controlsVisible: false, controlsLocked: false, controlsHidden: ["a"],
            hotkeysKey: "hotkeys", hotkeysX: 210f, hotkeysY: 260f, hotkeysPerRow: 6, hotkeysAlpha: 0.55, hotkeysVisible: true, hotkeysLocked: true, hotkeysHidden: [],
            accent: [0.2, 0.7, 0.4], iconSize: 54f, pillHeight: 32f, itemSpacing: 14f, hideTitle: false, paneTitles: false, clickthrough: true);

        await SeedLegacyFullOverlay(secondDir.Path, secondId,
            controlsKey: "ai.gladiator-controls", controlsX: 900f, controlsY: 800f, controlsPerRow: 1, controlsAlpha: 0.9, controlsVisible: true, controlsLocked: true, controlsHidden: ["b"],
            hotkeysKey: "ai.gladiator-hotkeys", hotkeysX: 900f, hotkeysY: 700f, hotkeysPerRow: 4, hotkeysAlpha: 0.9, hotkeysVisible: false, hotkeysLocked: false, hotkeysHidden: ["fire"],
            accent: [0.9, 0.1, 0.1], iconSize: 30f, pillHeight: 22f, itemSpacing: 4f, hideTitle: true, paneTitles: true, clickthrough: false);

        var firstDef = DefinitionWithKeys("controls", "hotkeys");
        var secondDef = DefinitionWithKeys("ai.gladiator-controls", "ai.gladiator-hotkeys");
        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);

        using var service = new RotationUiService(config, plugin);
        await using var first = service.CreateSession(Identity, PackageSessionKey.Create("shared-1"), firstDir.Path, firstDef, new HashSet<string> { "command" });
        await using var second = service.CreateSession(secondId, PackageSessionKey.Create("shared-2"), secondDir.Path, secondDef, new HashSet<string> { "command" });

        // 非活跃 ACR 先读完盘，不得抢占迁移。
        Assert.Equal(900f, (await WaitForLayout(second, l => l.Revision == 1)).Panes[0].X);
        Assert.Null(config.SharedOverlay);
        Assert.True(config.OverlayStyle.IsBuiltInDefault());

        // 激活第一个 ACR 后，完成迁移至宿主全局配置。
        service.SetCurrent(first);
        var migrated = await WaitForLayout(first, l => l.Revision == 1);
        Assert.Equal(210f, migrated.Panes[0].X);
        Assert.Equal(210f, config.SharedOverlay?.Controls?.X);
        Assert.Equal(260f, config.SharedOverlay?.Hotkeys?.Y);
        Assert.False(config.SharedOverlay?.Controls?.Visible);
        Assert.False(config.SharedOverlay?.Controls?.Locked);
        Assert.Equal(3, config.SharedOverlay?.Controls?.PerRow);
        Assert.Equal([0.2, 0.7, 0.4], config.OverlayStyle.AccentColor);
        Assert.Equal(54f, config.OverlayStyle.IconSize);
        Assert.True(config.OverlayStyle.Clickthrough);

        // 切到不同 PaneKey 的第二个 ACR：位置、显隐、锁定、列数、透明度与外观全部共用，Order/Hidden 各自保留。
        service.SetCurrent(second);
        var secondLayout = second.OverlayLayout;
        Assert.Equal("ai.gladiator-controls", secondLayout.Panes[0].PaneKey);
        Assert.Equal(210f, secondLayout.Panes[0].X);
        Assert.Equal(120f, secondLayout.Panes[0].Y);
        Assert.False(secondLayout.Panes[0].Visible);
        Assert.False(secondLayout.Panes[0].Locked);
        Assert.Equal(3, secondLayout.Panes[0].PerRow);
        Assert.Equal(0.55, secondLayout.Panes[0].Alpha, 3);
        Assert.Equal(["b"], secondLayout.Panes[0].Hidden);

        Assert.Equal("ai.gladiator-hotkeys", secondLayout.Panes[1].PaneKey);
        Assert.Equal(210f, secondLayout.Panes[1].X);
        Assert.Equal(260f, secondLayout.Panes[1].Y);
        Assert.True(secondLayout.Panes[1].Visible);
        Assert.True(secondLayout.Panes[1].Locked);
        Assert.Equal(6, secondLayout.Panes[1].PerRow);
        Assert.Equal(["fire"], secondLayout.Panes[1].Hidden);
        Assert.Equal([0.2, 0.7, 0.4], secondLayout.AccentColor);
        Assert.Equal(54f, secondLayout.IconSize);
        Assert.True(secondLayout.Clickthrough);

        // 在第二个 ACR 修改全局位置与外观，再切回第一个 ACR 并模拟重启重载。
        var updated = OverlayLayoutEdit.Update(secondLayout, "ai.gladiator-controls", p => p with { X = 480f, Y = 333f, Visible = true, Locked = true });
        updated = OverlayLayoutEdit.SetAccentColor(updated, 0.85, 0.28, 0.30);
        updated = OverlayLayoutEdit.SetIconSize(updated, 48f);
        Assert.True(second.ApplyOverlayLayout(updated));
        await second.DisposeAsync();

        service.SetCurrent(first);
        Assert.Equal(480f, first.OverlayLayout.Panes[0].X);
        Assert.Equal(333f, first.OverlayLayout.Panes[0].Y);
        Assert.True(first.OverlayLayout.Panes[0].Visible);
        Assert.Equal([0.85, 0.28, 0.30], first.OverlayLayout.AccentColor);
        Assert.Equal(48f, first.OverlayLayout.IconSize);
        Assert.Equal(["a"], first.OverlayLayout.Panes[0].Hidden);

        service.FlushHostOverlaySettings();
        var savedConfig = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        using var restarted = new RotationUiService(savedConfig.Normalize());
        await using var reopenedFirst = restarted.CreateSession(Identity, PackageSessionKey.Create("shared-reopen"), firstDir.Path, firstDef, new HashSet<string> { "command" });
        restarted.SetCurrent(reopenedFirst);
        var reopenedLayout = await WaitForLayout(reopenedFirst, l => l.Revision == 1);
        Assert.Equal(480f, reopenedLayout.Panes[0].X);
        Assert.Equal(333f, reopenedLayout.Panes[0].Y);
        Assert.Equal([0.85, 0.28, 0.30], reopenedLayout.AccentColor);
        Assert.Equal(48f, reopenedLayout.IconSize);
        Assert.Equal(["a"], reopenedLayout.Panes[0].Hidden);

        // 验证重盘后的 per-ACR 文件不再残留全局主色与主窗格坐标。
        await using var rawStore = new AtomicJsonStore<OverlayLayout>(
            Path.Combine(secondDir.Path, RotationUiService.OverlayLayoutFile), 1, updated);
        var rawLoaded = await rawStore.LoadAsync(TestContext.Current.CancellationToken);
        Assert.Equal(OverlayLayoutLimits.DefaultAccentColor(), rawLoaded.Payload.AccentColor);
        Assert.Equal(OverlayLayoutLimits.DefaultOriginX, rawLoaded.Payload.Panes[0].X);
        Assert.Equal(OverlayLayoutLimits.DefaultOriginY, rawLoaded.Payload.Panes[0].Y);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task EditingBeforeFirstMigrationKeepsUnchangedSharedValues(bool publish, bool drag)
    {
        using var directory = new TemporaryDirectory();
        await SeedLegacyFullOverlay(directory.Path, Identity,
            "controls", 210, 120, 3, 0.55, false, false, ["a"],
            "hotkeys", 210, 260, 6, 0.55, true, true, [],
            [0.2, 0.7, 0.4], 54, 32, 14, false, false, true);
        var config = new Configuration();
        using var service = new RotationUiService(config);
        IRotationUiSession Open() => service.CreateSession(Identity, PackageSessionKey.Create("migrating"),
            directory.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });

        await using (var editing = Open())
        {
            service.SetCurrent(editing);
            var edited = OverlayLayoutEdit.SetHubOpen(editing.OverlayLayout, true);
            if (drag)
                edited = OverlayLayoutEdit.Update(edited, "controls", p => p with { X = 612 });
            Assert.True(drag ? RotationUiService.ApplyOverlayLayoutPreview(editing, edited) : editing.ApplyOverlayLayout(edited));
            if (publish)
                Check(await WaitForLayout(editing, layout => layout.Revision == 2));
            service.SetCurrent(null);
        }

        await using var reloaded = Open();
        service.SetCurrent(reloaded);
        Check(await WaitForLayout(reloaded, layout => layout.Revision == 2));
        Assert.Equal(260, config.SharedOverlay?.Hotkeys?.Y);
        Assert.Equal(54, config.OverlayStyle.IconSize);

        void Check(OverlayLayout layout)
        {
            Assert.True(layout.HubOpen);
            Assert.Equal(drag ? 612 : 210, layout.Panes[0].X);
            Assert.Equal(120, layout.Panes[0].Y);
            Assert.False(layout.Panes[0].Visible);
            Assert.Equal(["a"], layout.Panes[0].Hidden);
            Assert.Equal(260, layout.Panes[1].Y);
            Assert.Equal(54, layout.IconSize);
            Assert.True(layout.Clickthrough);
        }
    }

    [Fact]
    public async Task AnEarlyCapsuleEditSurvivesClosingBeforePaneMigration()
    {
        using var directory = new TemporaryDirectory();
        await SeedLegacyLayout(directory.Path, Identity, 372, 61);
        var config = new Configuration { StatusCapsule = new() { X = 505, Y = 70 } };
        using var service = new RotationUiService(config);
        IRotationUiSession Open() => service.CreateSession(Identity, PackageSessionKey.Create("capsule-first"),
            directory.Path, Definition(), new HashSet<string>());

        await using (var session = Open())
        {
            service.SetCurrent(session);
            Assert.True(session.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsulePosition(session.OverlayLayout, 612, 80)));
            Assert.Null(config.SharedOverlay);
            service.SetCurrent(null);
        }

        await using var reopened = Open();
        service.SetCurrent(reopened);
        var layout = await WaitForLayout(reopened, l => l.Revision == 2);
        Assert.Equal(612, layout.CapsuleX);
        Assert.Equal(372, layout.Panes[0].X);
    }

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(true, false, false, true)]
    [InlineData(false, true, false, true)]
    [InlineData(false, false, false, true)]
    [InlineData(true, false, true, true)]
    [InlineData(false, true, true, true)]
    [InlineData(true, false, false, false)]
    [InlineData(false, false, true, false)]
    public async Task EarlyEditsKeepTheOtherPaneUntilItMigrates(bool controlsMigrated, bool publish, bool preview, bool capsuleMigrated)
    {
        using var directory = new TemporaryDirectory();
        await SeedLegacyFullOverlay(directory.Path, Identity,
            "controls", 210, 120, 3, 0.55, false, false, ["a"],
            "hotkeys", 210, 260, 6, 0.55, true, true, [],
            [0.2, 0.7, 0.4], 54, 32, 14, false, false, true);
        var shared = new SharedOverlayPaneSettings { X = 390, Y = 170 };
        var config = new Configuration
        {
            StatusCapsule = capsuleMigrated ? new() : null,
            SharedOverlay = new()
            {
                Controls = controlsMigrated ? shared : null,
                Hotkeys = controlsMigrated ? null : shared,
            },
        };
        using var service = new RotationUiService(config);
        IRotationUiSession Open() => service.CreateSession(Identity, PackageSessionKey.Create("partial-migration"),
            directory.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });

        await using (var editing = Open())
        {
            service.SetCurrent(editing);
            var key = controlsMigrated ? "controls" : "hotkeys";
            var edit = OverlayLayoutEdit.Update(editing.OverlayLayout, key, pane => pane with { X = 612 });
            Assert.True(preview ? RotationUiService.ApplyOverlayLayoutPreview(editing, edit) : editing.ApplyOverlayLayout(edit));
            if (!capsuleMigrated)
                Assert.Null(config.StatusCapsule);
            if (publish)
                await WaitForLayout(editing, layout => layout.Revision == 2);
            service.SetCurrent(null);
        }

        await using var reopened = Open();
        service.SetCurrent(reopened);
        var layout = await WaitForLayout(reopened, l => l.Revision == 2);
        Assert.Equal(612, layout.Panes[controlsMigrated ? 0 : 1].X);
        Assert.Equal(controlsMigrated ? 260 : 120, layout.Panes[controlsMigrated ? 1 : 0].Y);
    }

    [Theory]
    [InlineData(RotationUiService.HotkeysFile)]
    [InlineData(RotationUiService.OverlayLayoutFile)]
    public async Task ABriefReadLockDoesNotRequireEditingToRestoreTheLayout(string lockedFile)
    {
        using var directory = new TemporaryDirectory();
        await SeedLegacyLayout(directory.Path, Identity, 220, 126);
        using var service = new RotationUiService();
        IRotationUiSession Open() => service.CreateSession(Identity, PackageSessionKey.Create("busy"),
            directory.Path, DefinitionWithKeys("pane.a", "hotkeys"), new HashSet<string> { "command" });
        await using (var original = Open())
            Assert.True(original.SetHotkey("fire", true, new HotkeyChord(66, Shift: true)));

        using var fileLock = File.Open(Path.Combine(directory.Path, lockedFile), FileMode.Open, FileAccess.ReadWrite, FileShare.None);
        await using var session = Open();
        fileLock.Dispose();

        var layout = await WaitForLayout(session, value => value.Revision == 1);
        Assert.Equal(220, layout.Panes[0].X);
        Assert.Equal((true, new HotkeyChord(66, Shift: true)), session.ReadHotkey("fire"));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task SharedOverlayRespectsPreConfiguredHostStyleOnFirstMigration(bool openHub)
    {
        using var directory = new TemporaryDirectory();
        await SeedLegacyFullOverlay(directory.Path, Identity,
            controlsKey: "controls", controlsX: 300f, controlsY: 220f, controlsPerRow: 2, controlsAlpha: 0.4, controlsVisible: true, controlsLocked: true, controlsHidden: [],
            hotkeysKey: "hotkeys", hotkeysX: 300f, hotkeysY: 360f, hotkeysPerRow: 5, hotkeysAlpha: 0.4, hotkeysVisible: true, hotkeysLocked: true, hotkeysHidden: [],
            accent: [0.9, 0.1, 0.1], iconSize: 60f, pillHeight: 40f, itemSpacing: 15f, hideTitle: false, paneTitles: false, clickthrough: true);

        var config = new Configuration
        {
            OverlayStyle = new OverlayStyleDefaults
            {
                AccentColor = [0.18, 0.72, 0.45],
                IconSize = 40f,
                PillHeight = 28f,
                ItemSpacing = 8f,
                PaneAlpha = 0.85,
                HideTitleWhenLocked = true,
                PaneTitles = true,
                Clickthrough = false,
            }.Normalize(),
        };

        using var service = new RotationUiService(config);
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("precfg"), directory.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });
        service.SetCurrent(session);
        if (openHub)
            Assert.True(session.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(session.OverlayLayout, true)));
        var layout = await WaitForLayout(session, l => l.Revision == (openHub ? 2 : 1));
        Assert.Equal(openHub, layout.HubOpen);
        Assert.Equal(0.85, config.OverlayStyle.PaneAlpha, 3);
        Assert.True(session.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(layout, !openHub)));

        // 宿主外观已非内置默认，迁移只迁主窗格位置与列数，不覆盖宿主外观。
        Assert.Equal(300f, layout.Panes[0].X);
        Assert.Equal(220f, layout.Panes[0].Y);
        Assert.Equal(2, layout.Panes[0].PerRow);
        Assert.Equal([0.18, 0.72, 0.45], config.OverlayStyle.AccentColor);
        Assert.Equal(40f, config.OverlayStyle.IconSize);
        Assert.Equal(28f, config.OverlayStyle.PillHeight);
        Assert.Equal(8f, config.OverlayStyle.ItemSpacing);
        Assert.Equal(0.85, config.OverlayStyle.PaneAlpha, 3);
        Assert.False(config.OverlayStyle.Clickthrough);
    }

    [Fact]
    public async Task SharedOverlayPreviewFlushesOnRotationSwitch()
    {
        using var dirA = new TemporaryDirectory();
        using var dirB = new TemporaryDirectory();
        using var configDir = new TemporaryDirectory();
        var config = new Configuration();
        var plugin = new MockPluginInterface(null!, configDir.Path);
        using var service = new RotationUiService(config, plugin);
        var idB = new RotationIdentity(new PackageId("pkg"), new RotationId("rot-b"));

        await using var sessionA = service.CreateSession(Identity, PackageSessionKey.Create("prev-a"), dirA.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });
        await using var sessionB = service.CreateSession(idB, PackageSessionKey.Create("prev-b"), dirB.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });
        service.SetCurrent(sessionA);

        var dragged = OverlayLayoutEdit.Update(sessionA.OverlayLayout, "controls", p => p with { X = 612f, Y = 418f });
        Assert.True(RotationUiService.ApplyOverlayLayoutPreview(sessionA, dragged));
        Assert.Null(plugin.GetPluginConfig());

        // 500ms 节流未到即切职业：sessionB 立刻拿到预览坐标，且宿主脏标记升级等待刷盘。
        service.SetCurrent(sessionB);
        Assert.Equal(612f, sessionB.OverlayLayout.Panes[0].X);
        Assert.Equal(418f, sessionB.OverlayLayout.Panes[0].Y);
        service.FlushCapsuleSettings();
        var saved = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        Assert.Equal(612f, saved.SharedOverlay?.Controls?.X);
        Assert.Equal(418f, saved.SharedOverlay?.Controls?.Y);
    }

    [Fact]
    public async Task HostStyleEditSyncsImmediatelyToActiveSession()
    {
        using var directory = new TemporaryDirectory();
        var config = new Configuration();
        using var service = new RotationUiService(config);
        await using var session = service.CreateSession(Identity, PackageSessionKey.Create("host-sync"), directory.Path, DefinitionWithKeys("controls", "hotkeys"), new HashSet<string> { "command" });
        service.SetCurrent(session);

        var moved = OverlayLayoutEdit.Update(session.OverlayLayout, "controls", p => p with { X = 500f, Y = 400f });
        moved = OverlayLayoutEdit.Update(moved, "hotkeys", p => p with { X = 500f, Y = 520f });
        Assert.True(session.ApplyOverlayLayout(moved));

        config.OverlayStyle.AccentColor = [0.18, 0.72, 0.45];
        config.OverlayStyle.IconSize = 58f;
        config.OverlayStyle.Clickthrough = true;
        config.SharedOverlay = config.SharedOverlay?.WithAllAlpha(0.35).WithResetPositions();
        service.SyncCurrentOverlay();

        var synced = session.OverlayLayout;
        Assert.Equal([0.18, 0.72, 0.45], synced.AccentColor);
        Assert.Equal(58f, synced.IconSize);
        Assert.True(synced.Clickthrough);
        Assert.Equal(0.35, synced.Panes[0].Alpha, 3);
        Assert.Equal(0.35, synced.Panes[1].Alpha, 3);
        Assert.Equal(OverlayLayoutLimits.DefaultOriginX, synced.Panes[0].X);
        Assert.Equal(OverlayLayoutLimits.DefaultOriginY, synced.Panes[0].Y);
        Assert.NotEqual(synced.Panes[0].Y, synced.Panes[1].Y);
    }

    private static async Task SeedLegacyFullOverlay(
        string directory,
        RotationIdentity identity,
        string controlsKey, float controlsX, float controlsY, int controlsPerRow, double controlsAlpha, bool controlsVisible, bool controlsLocked, IReadOnlyList<string> controlsHidden,
        string hotkeysKey, float hotkeysX, float hotkeysY, int hotkeysPerRow, double hotkeysAlpha, bool hotkeysVisible, bool hotkeysLocked, IReadOnlyList<string> hotkeysHidden,
        double[] accent, float iconSize, float pillHeight, float itemSpacing, bool hideTitle, bool paneTitles, bool clickthrough)
    {
        var layout = new OverlayLayout(
            OverlayLayoutLimits.SchemaVersion,
            new(identity),
            1,
            [
                new(controlsKey, controlsVisible, controlsX, controlsY, controlsPerRow, controlsAlpha, controlsLocked, ["a", "b"], controlsHidden),
                new(hotkeysKey, hotkeysVisible, hotkeysX, hotkeysY, hotkeysPerRow, hotkeysAlpha, hotkeysLocked, ["fire", "burst"], hotkeysHidden),
            ],
            accent,
            clickthrough)
        {
            IconSize = iconSize,
            PillHeight = pillHeight,
            ItemSpacing = itemSpacing,
            HideTitleWhenLocked = hideTitle,
            PaneTitles = paneTitles,
        };
        await using var store = new AtomicJsonStore<OverlayLayout>(Path.Combine(directory, RotationUiService.OverlayLayoutFile), 1, layout);
        store.QueueSave(layout, layout.Revision, TestContext.Current.CancellationToken);
        Assert.Equal(layout.Revision, (await store.DrainAsync()).LastSavedRevision);
    }

    private static RotationUi DefinitionWithKeys(string controlsKey, string hotkeysKey)
        => new(
            [
                new("a", "a", UiControlKind.Toggle, SettingValue.FromBool(true)),
                new("b", "b", UiControlKind.Toggle, SettingValue.FromBool(false)),
            ],
            [],
            [
                new("fire", "fire", new HotkeyChord(66), new Binding(BindingKind.Command, "command")),
                new("burst", "burst", new HotkeyChord(70), new Binding(BindingKind.Command, "command")),
            ])
        {
            Panes =
            [
                new OverlayPane(controlsKey, "controls.title", OverlayPaneKind.Controls, ["a", "b"]),
                new OverlayPane(hotkeysKey, "hotkeys.title", OverlayPaneKind.Hotkeys, ["fire", "burst"]),
            ],
        };

    private static async Task SeedLegacyLayout(string directory, RotationIdentity identity, float x, float y)
    {
        var layout = new OverlayLayout(OverlayLayoutLimits.SchemaVersion, new(identity), 1,
            [new("pane.a", true, x, y, 2, 0.6, true, ["a", "b"], [])], OverlayLayoutLimits.DefaultAccentColor(), false)
            { CapsuleX = x, CapsuleY = y };
        await using var store = new AtomicJsonStore<OverlayLayout>(Path.Combine(directory, RotationUiService.OverlayLayoutFile), 1, layout);
        store.QueueSave(layout, layout.Revision, TestContext.Current.CancellationToken);
        Assert.Equal(layout.Revision, (await store.DrainAsync()).LastSavedRevision);
    }

    private static readonly RotationIdentity Identity = new(new PackageId("package"), new RotationId("rotation"));

    // 两份窗格、两个开关。窗格是具名 init，所以这里也只能写在对象初始化器里（与作者侧写法一致）。
    private static RotationUi Definition()
        => new(
            [
                new("a", "a", UiControlKind.Toggle, SettingValue.FromBool(true)),
                new("b", "b", UiControlKind.Toggle, SettingValue.FromBool(false)),
            ],
            [],
            [])
        {
            Panes =
            [
                new OverlayPane("pane.a", "pane.a.title", OverlayPaneKind.Controls, ["a", "b"]),
                new OverlayPane("pane.b", string.Empty, OverlayPaneKind.Controls, ["b"]),
            ],
        };

    // 未声明窗格的 `RotationUi`（位置参数顺序：Controls, Settings, Hotkeys）：合成窗只收 Toggle。
    private static RotationUi DefinitionWithoutPanes()
        => new(
            [
                new("a", "a", UiControlKind.Toggle, SettingValue.FromBool(true)),
                new("b", "b", UiControlKind.Toggle, SettingValue.FromBool(false)),
                new("potency", "potency", UiControlKind.Slider, SettingValue.FromFiniteDouble(5), Minimum: 0, Maximum: 10),
                new("run", "run", UiControlKind.Button, Binding: new(BindingKind.Command, "command")),
            ],
            [],
            [
                new("fire", "fire", new HotkeyChord(66), new Binding(BindingKind.Command, "command")),
                new("burst", "burst", new HotkeyChord(70), new Binding(BindingKind.Command, "command")),
            ]);

    // 异步加载尚未落地前先轮询等待判据成立或超时，再以最后快照断言。
    private static async Task<OverlayLayout> WaitForLayout(IRotationUiSession session, Func<OverlayLayout, bool> reached)
    {
        var layout = session.OverlayLayout;
        for (var attempt = 0; attempt < 200 && !reached(layout); attempt++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
            session.PublishFrame();
            layout = session.OverlayLayout;
        }
        return layout;
    }

}
