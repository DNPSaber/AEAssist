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
    // 用户在设置页改过的东西（位置、每行个数、藏起来的项、主色、穿透、透明度）必须跨一次重载还在。
    [Fact]
    public async Task ALayoutSurvivesAReload()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();

        var session = service.CreateSession(Identity, PackageSessionKey.Create("overlay-layout"), directory.Path, Definition(), new HashSet<string>());
        try
        {
            var edited = OverlayLayoutEdit.Update(session.OverlayLayout, "pane.a",
                pane => pane with { X = 320, Y = 48, PerRow = 2, Hidden = ["a"] });
            edited = OverlayLayoutEdit.SetAllAlpha(edited, 0.6);
            edited = edited with { AccentColor = [0.1, 0.2, 0.3], Clickthrough = true };
            Assert.True(session.ApplyOverlayLayout(edited));
        }
        finally
        {
            await session.DisposeAsync();
        }

        await using var reloaded = service.CreateSession(Identity, PackageSessionKey.Create("overlay-layout"), directory.Path, Definition(), new HashSet<string>());
        var layout = await WaitForLayout(reloaded, candidate => Math.Abs(candidate.AccentColor[0] - 0.1) < 1e-9);

        Assert.True(layout.Clickthrough);
        var pane = layout.Panes[0];
        Assert.Equal("pane.a", pane.PaneKey);
        Assert.Equal(320f, pane.X);
        Assert.Equal(48f, pane.Y);
        Assert.Equal(2, pane.PerRow);
        Assert.Equal(0.6, pane.Alpha, 3);
        // 集合字段是往返里最容易丢的那一类：丢了几条、顺序变了、或者变成 null。
        Assert.Equal(["a", "b", FrameworkCombatToggle.AutoMitigation.Key, FrameworkCombatToggle.Burst.Key, FrameworkCombatToggle.Aoe.Key, FrameworkCombatToggle.AutoInterrupt.Key, FrameworkCombatToggle.AutoPotion.Key], pane.Order);
        Assert.Equal(["a"], pane.Hidden);
        // 第二格没被改过，但它也得跟着全局透明度一起变。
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
        var service = new RotationUiService();
        var panels = new StandalonePanelDescriptor[]
        {
            new("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false),
        };

        var session = service.CreateSession(Identity, PackageSessionKey.Create("v3-save"), directory.Path, Definition(), new HashSet<string>(), standalonePanels: panels);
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
        }
        finally
        {
            await session.DisposeAsync();
        }

        await using var reloaded = service.CreateSession(Identity, PackageSessionKey.Create("v3-reload"), directory.Path, Definition(), new HashSet<string>(), standalonePanels: panels);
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
        service.SetCurrent(first);
        Assert.Null(config.StatusCapsule);
        var initial = await WaitForLayout(first, l => l.Revision == 1);
        Assert.Equal(1004f, config.StatusCapsule?.X);
        Assert.Equal(46f, config.StatusCapsule?.Y);
        service.SetCurrent(second);
        Assert.Equal(initial.CapsuleX, second.OverlayLayout.CapsuleX);
        Assert.Equal(initial.CapsuleY, second.OverlayLayout.CapsuleY);
        Assert.Equal(1020f, second.OverlayLayout.Panes[0].X);

        var moved = OverlayLayoutEdit.SetCapsulePosition(second.OverlayLayout, 310, 85);
        Assert.True(second.ApplyOverlayLayout(moved with { CapsuleVisible = false, CapsuleCompact = true, CapsuleCompactHidesOverlays = true, CapsuleActivityVisible = false }));
        service.SetCurrent(null);
        service.SetCurrent(first);
        Assert.Equal(1004f, first.OverlayLayout.Panes[0].X);
        Assert.Equal(310f, first.OverlayLayout.CapsuleX);
        Assert.Equal(85f, first.OverlayLayout.CapsuleY);
        Assert.False(first.OverlayLayout.CapsuleVisible);
        Assert.True(first.OverlayLayout.CapsuleCompact);
        Assert.True(first.OverlayLayout.CapsuleCompactHidesOverlays);
        Assert.False(first.OverlayLayout.CapsuleActivityVisible);

        // 启动时先使用全局设置，随后读回旧职业布局也不能覆盖它。
        Assert.Null(plugin.GetPluginConfig());
        service.FlushCapsuleSettings();
        var saved = Assert.IsType<Configuration>(new MockPluginInterface(null!, configDir.Path).GetPluginConfig());
        Assert.True(saved.StatusCapsule?.CompactHidesOverlays);
        Assert.False(saved.StatusCapsule?.ActivityCapsuleVisible);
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
        Assert.True(restored.CapsuleCompactHidesOverlays);
        Assert.False(restored.CapsuleActivityVisible);
    }

    // 强制回填：用户已存档的外观被宿主默认覆盖，但窗格位置、显隐与 HubOpen 等布局状态保留。
    [Fact]
    public async Task ForceApplyDefaultStyleOverwritesSavedLooksButKeepsLayoutState()
    {
        using var directory = new TemporaryDirectory();
        var service = new RotationUiService();
        var session = service.CreateSession(Identity, PackageSessionKey.Create("force-style"), directory.Path, Definition(), new HashSet<string>());
        try
        {
            var tuned = OverlayLayoutEdit.SetAllAlpha(session.OverlayLayout, 0.33);
            tuned = tuned with
            {
                IconSize = 60f, PillHeight = 40f, ItemSpacing = 12f,
                AccentColor = [0.9, 0.8, 0.7],
                HideTitleWhenLocked = true, PaneTitles = true, Clickthrough = true,
                HubOpen = true,
            };
            tuned = OverlayLayoutEdit.Update(tuned, "pane.a", pane => pane with { X = 321, Y = 65 });
            Assert.True(session.ApplyOverlayLayout(tuned));

            var defaults = new OverlayStyleDefaults
            {
                AccentColor = [0.1, 0.2, 0.3],
                IconSize = 30f, PillHeight = 24f, ItemSpacing = 3f, PaneAlpha = 0.9,
                HideTitleWhenLocked = false, PaneTitles = false, Clickthrough = false,
            }.Normalize();
            Assert.True(OverlayStyleForceApplier.ApplyTo(session, defaults));

            var forced = session.OverlayLayout;
            Assert.Equal([0.1, 0.2, 0.3], forced.AccentColor);
            Assert.Equal(30f, forced.IconSize);
            Assert.Equal(24f, forced.PillHeight);
            Assert.Equal(3f, forced.ItemSpacing);
            Assert.Equal(0.9, forced.Panes[0].Alpha, 3);
            Assert.False(forced.HideTitleWhenLocked);
            Assert.False(forced.PaneTitles);
            Assert.False(forced.Clickthrough);
            Assert.True(forced.HubOpen);
            Assert.Equal(321f, forced.Panes[0].X);
            Assert.Equal(65f, forced.Panes[0].Y);
        }
        finally
        {
            await session.DisposeAsync();
        }
    }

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
