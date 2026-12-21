using System.Reflection;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Safety;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 验证核心 UI 接缝：PackageAssemblyLoadContext 共享 ImGuiEx、StandalonePanel 回调隔离与清理、
// AcrHub 导航与热键录制自动取消、主面板状态同步以及中英文 loc 键对齐。
public sealed class AcrHubAndPanelTests
{
    [Fact]
    public void PackageAssemblyLoadContextSharesSingleImGuiExIdentity()
    {
        var dummyEntryPath = typeof(AcrHubAndPanelTests).Assembly.Location;
        var alc = new PackageAssemblyLoadContext(dummyEntryPath, PackageSessionKey.Create("imguiex-share"));
        try
        {
            var resolvedImGuiEx = alc.ResolveManagedAssembly(new AssemblyName("AEAssist4.ImGuiEx"));
            var resolvedContracts = alc.ResolveManagedAssembly(new AssemblyName("AEAssist4.CombatRoutine.Contracts"));
            var resolvedJobs = alc.ResolveManagedAssembly(new AssemblyName("AEAssist4.Jobs"));

            Assert.Same(typeof(UiColors).Assembly, resolvedImGuiEx);
            Assert.Same(typeof(IRoutinePackage).Assembly, resolvedContracts);
            Assert.Same(typeof(AEAssist4.Jobs.IJobDefinition).Assembly, resolvedJobs);
        }
        finally
        {
            alc.Unload();
        }
    }

    [Fact]
    public void StandalonePanelsWireThroughInvocationRegistryAndIsolateFaults()
    {
        var panel = new ProbeStandalonePanel("panel.debug", "title.debug", defaultOpen: true, defaultPoppedOut: false);
        var faultyPanel = new ProbeStandalonePanel("panel.fault", "title.fault", defaultOpen: true, defaultPoppedOut: true, shouldThrow: true);
        var frozen = Rotation.Create()
            .Resolver(ResolverLane.Always, (_, _) => ResolverResult.NoDecision)
            .StandalonePanels(panel, faultyPanel)
            .Freeze();

        Assert.Equal(2, frozen.StandalonePanels.Count);

        var sessionKey = PackageSessionKey.Create("standalone-panel-wiring");
        var registry = new PackageInvocationRegistry();
        registry.RegisterSession(sessionKey, () => { });
        var callbacks = new Dictionary<string, CallbackId>(StringComparer.Ordinal);
        var descriptors = new StandalonePanelDescriptor[frozen.StandalonePanels.Count];
        for (var i = 0; i < frozen.StandalonePanels.Count; i++)
        {
            var sp = frozen.StandalonePanels[i];
            descriptors[i] = new StandalonePanelDescriptor(sp.PanelKey, sp.TitleKey, sp.DefaultOpen, sp.DefaultPoppedOut);
            Action<IAcrPanelContext> draw = sp.Draw;
            callbacks[sp.PanelKey] = registry.Register(sessionKey, PackageCallbackKind.StandalonePanel, draw);
        }

        var metadata = new RotationMetadata(
            new(new("pkg"), new("rot")),
            "test",
            "author",
            [JobId.Bard],
            100,
            100,
            "Combat",
            frozen.Resolvers,
            frozen.Plans,
            frozen.Commands,
            frozen.ActionCatalog);

        var proxy = new PackageRotationProxy(
            registry,
            sessionKey,
            metadata,
            new PackageCallbackMap
            {
                Resolvers = [],
                Commands = [],
                Plans = [],
                StandalonePanels = descriptors,
                StandalonePanelCallbacks = callbacks,
            },
            new RotationFactStore([], new TimelineInterpreter()));

        var inlineCtx = new AcrPanelContext(isPoppedOut: false);
        var popCtx = new AcrPanelContext(isPoppedOut: true);

        proxy.DrawStandalonePanel("panel.debug", inlineCtx);
        proxy.DrawStandalonePanel("panel.debug", popCtx);
        // 故障面板异常必须被隔离在调用边界内，不向外冒泡。
        proxy.DrawStandalonePanel("panel.fault", popCtx);

        Assert.Equal(2, panel.DrawCalls);
        Assert.True(panel.LastPoppedOut);
        Assert.Equal(1, faultyPanel.DrawCalls);

        frozen.ClearDelegates();
        Assert.Empty(frozen.StandalonePanels);
        registry.Close(sessionKey);
    }

    [Fact]
    public void AcrHubNavigationBuildsFixedAndDynamicEntriesAndCancelsHotkeyRecordingWhenHidden()
    {
        var descriptors = new StandalonePanelDescriptor[]
        {
            new("debug", "title.debug", DefaultOpen: true, DefaultPoppedOut: false),
        };
        var layout = OverlayLayoutReconcile.Apply(null, [], new(new(new("pkg"), new("rot"))), descriptors);
        layout = OverlayLayoutEdit.ToggleStandalonePanelPopout(layout, "debug");

        var entries = AcrHubWindow.BuildNavigationEntries(descriptors, ["legacy.tab"], layout, key => key, changelogCount: 2);

        Assert.Equal(6, entries.Count);
        Assert.Equal(["changelog", "settings", "panels", "style", "panel:debug", "tab:legacy.tab"], entries.Select(e => e.Key).ToArray());
        Assert.Equal("[2]", entries[0].Badge);
        Assert.Null(entries[1].Badge);
        Assert.Equal("combat.hub_badge_popped", entries[4].Badge);

        var entriesWithoutChangelog = AcrHubWindow.BuildNavigationEntries(descriptors, [], layout, key => key);
        Assert.Null(entriesWithoutChangelog[0].Badge);

        var capture = new HotkeyCapture();
        var hub = new AcrHubWindow(null!, capture, new HotkeyIconSkin(null!));
        Assert.Equal(AcrHubWindow.DefaultNavIndex, hub.SelectedNavIndex);
        Assert.Equal(1, hub.SelectedNavIndex);
        capture.Begin("burst.on");
        Assert.True(capture.IsRecording);

        // 上一帧面板页未渲染时，TickHotkeyRecording 立即作废录制状态。
        hub.TickHotkeyRecording();
        Assert.False(capture.IsRecording);

        capture.Begin("burst.on");
        hub.Reset();
        Assert.False(capture.IsRecording);
        Assert.Equal(AcrHubWindow.DefaultNavIndex, hub.SelectedNavIndex);
    }

    [Fact]
    public void AcrHubDragPayloadEncodesPaneScopeAndRejectsCrossPaneDrops()
    {
        Span<byte> buffer = stackalloc byte[64];
        var len = AcrHubWindow.EncodePaneItemDragPayload("hotkeys", 3, buffer);
        Assert.True(len > sizeof(int));

        var payload = buffer[..len];
        Assert.True(AcrHubWindow.TryDecodePaneItemDragPayload(payload, "hotkeys", out var fromIndex));
        Assert.Equal(3, fromIndex);

        // 跨窗格放置（hotkeys -> controls）必须被拒绝。
        Assert.False(AcrHubWindow.TryDecodePaneItemDragPayload(payload, "controls", out var wrongPaneIndex));
        Assert.Equal(-1, wrongPaneIndex);

        // 非法或截断载荷返回 false。
        Assert.False(AcrHubWindow.TryDecodePaneItemDragPayload(payload[..3], "hotkeys", out _));
        Assert.Equal(0, AcrHubWindow.EncodePaneItemDragPayload("controls", -1, buffer));
        Assert.Equal(0, AcrHubWindow.EncodePaneItemDragPayload(string.Empty, 0, buffer));
    }

    [Fact]
    public void RotationPanelMainTabsAndQuickLaunchersStayInSyncWithLayout()
    {
        Assert.Equal(["combat.tab_overview", "combat.tab_timeline_repositories", "combat.tab_repositories", "combat.tab_dev"], RotationPanel.MainTabKeys);

        var combat = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA).Service;
        RotationPanel.ApplyControlState(combat, CombatControlState.Running);
        Assert.True(combat.IsEnabled);
        Assert.False(combat.IsPaused);
        Assert.False(combat.IsStopped);

        RotationPanel.ApplyControlState(combat, CombatControlState.Paused);
        Assert.True(combat.IsEnabled);
        Assert.True(combat.IsPaused);
        Assert.False(combat.IsStopped);

        RotationPanel.ApplyControlState(combat, CombatControlState.Stopped);
        Assert.False(combat.IsEnabled);
        Assert.False(combat.IsPaused);
        Assert.True(combat.IsStopped);

        var panes = new OverlayPane[]
        {
            new("controls", string.Empty, OverlayPaneKind.Controls, ["a"]),
            new("hotkeys", string.Empty, OverlayPaneKind.Hotkeys, ["hk"]),
        };
        var panelDesc = new StandalonePanelDescriptor("debug", "title.debug", DefaultOpen: false, DefaultPoppedOut: false);
        var layout = OverlayLayoutReconcile.Apply(null, panes, new(new(new("pkg"), new("rot"))), [panelDesc]);

        Assert.True(RotationPanel.IsPaneKindVisible(layout, panes, OverlayPaneKind.Hotkeys));
        layout = RotationPanel.TogglePaneKindVisible(layout, panes, OverlayPaneKind.Hotkeys);
        Assert.False(RotationPanel.IsPaneKindVisible(layout, panes, OverlayPaneKind.Hotkeys));
        Assert.True(RotationPanel.IsPaneKindVisible(layout, panes, OverlayPaneKind.Controls));

        Assert.False(RotationPanel.IsStandalonePanelShown(layout, panelDesc));
        layout = RotationPanel.ToggleStandalonePanelLauncher(layout, panelDesc);
        Assert.True(RotationPanel.IsStandalonePanelShown(layout, panelDesc));
        layout = RotationPanel.ToggleStandalonePanelLauncher(layout, panelDesc);
        Assert.False(RotationPanel.IsStandalonePanelShown(layout, panelDesc));
    }

    [Fact]
    public void EmptyHotkeysPaneHidesQuickLauncherPillWhileNonEmptyShowsIt()
    {
        var emptyHotkeys = new OverlayPane[]
        {
            new("controls", string.Empty, OverlayPaneKind.Controls, ["burst"]),
            new("hotkeys", string.Empty, OverlayPaneKind.Hotkeys, []),
        };
        Assert.True(RotationPanel.HasNonEmptyPaneKind(emptyHotkeys, OverlayPaneKind.Controls));
        Assert.False(RotationPanel.HasNonEmptyPaneKind(emptyHotkeys, OverlayPaneKind.Hotkeys));

        var withHotkey = new OverlayPane[]
        {
            new("controls", string.Empty, OverlayPaneKind.Controls, ["burst"]),
            new("hotkeys", string.Empty, OverlayPaneKind.Hotkeys, ["hk.one"]),
        };
        Assert.True(RotationPanel.HasNonEmptyPaneKind(withHotkey, OverlayPaneKind.Hotkeys));
    }

    [Fact]
    public void DeveloperAndHotkeyConflictLocalizationStringsFormatExpectedArguments()
    {
        var repoRoot = LocateRepoRoot();
        foreach (var file in new[] { "zh-cn.json", "en.json" })
        {
            var path = Path.Combine(repoRoot, "src", "AEAssist4", "Config", "loc", file);
            using var doc = JsonDocument.Parse(File.ReadAllText(path));
            var root = doc.RootElement;

            var detailFmt = root.GetProperty("combat.current_action_detail").GetString()!;
            var formattedDetail = string.Format(detailFmt, true, false);
            Assert.Contains("GCD", formattedDetail, StringComparison.Ordinal);
            Assert.Contains("True", formattedDetail, StringComparison.Ordinal);
            Assert.Contains("False", formattedDetail, StringComparison.Ordinal);

            var queueFmt = root.GetProperty("combat.queue_counts").GetString()!;
            var formattedQueue = string.Format(queueFmt, 3, 2, 1);
            Assert.Contains("3", formattedQueue, StringComparison.Ordinal);
            Assert.Contains("2", formattedQueue, StringComparison.Ordinal);
            Assert.Contains("1", formattedQueue, StringComparison.Ordinal);

            var conflictFmt = root.GetProperty("combat.hotkey_conflict").GetString()!;
            var formattedConflict = string.Format(conflictFmt, "Troubadour");
            Assert.Contains("Troubadour", formattedConflict, StringComparison.Ordinal);

            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("combat.list_add").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(root.GetProperty("combat.hub_hotkey_clear").GetString()));
        }
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("AEAssist4.sln not found.");
    }

    private sealed class ProbeStandalonePanel(
        string key,
        string titleKey,
        bool defaultOpen,
        bool defaultPoppedOut,
        bool shouldThrow = false) : IAcrStandalonePanel
    {
        public string PanelKey { get; } = key;
        public string TitleKey { get; } = titleKey;
        public bool DefaultOpen { get; } = defaultOpen;
        public bool DefaultPoppedOut { get; } = defaultPoppedOut;
        public int DrawCalls { get; private set; }
        public bool LastPoppedOut { get; private set; }

        public void Draw(IAcrPanelContext context)
        {
            DrawCalls++;
            LastPoppedOut = context.IsPoppedOut;
            if (shouldThrow)
                throw new InvalidOperationException("Simulated panel draw failure.");
        }
    }
}
