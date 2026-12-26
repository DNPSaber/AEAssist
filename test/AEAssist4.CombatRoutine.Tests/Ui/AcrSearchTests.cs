using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Framework;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// Verify search destinations independently of the current display language.
[Collection(CombatLogCollection.Name)]
public sealed class AcrSearchTests
{
    [Theory]
    [InlineData("en", "zh-cn")]
    [InlineData("zh-cn", "en")]
    public async Task MatchingNamesKeepTheirControlAndPaneIdentities(string display, string query)
    {
        using var dir = new TemporaryDirectory();
        using var host = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        using var current = new LocalizationService(host, new FrameworkDispatcher(), configuration: new Configuration { UiLanguage = display });
        using var alternate = new LocalizationService(host, new FrameworkDispatcher(), configuration: new Configuration { UiLanguage = query });
        using var ui = new RotationUiService();
        var definition = new RotationUi(
            [new("public", "combat.burst_enabled", UiControlKind.Toggle, SettingValue.FromBool(false))],
            [new("private", "combat.burst_enabled", UiControlKind.Toggle, SettingValue.FromBool(true))],
            [new("ping", "combat.burst_enabled", new HotkeyChord(0x41), new Binding(BindingKind.Command, "ping"))]);
        await using var session = ui.CreateSession(new RotationIdentity(new("demo.pkg"), new("demo.rot")),
            PackageSessionKey.Create("search"), dir.Path, definition, new HashSet<string> { "ping" },
            standalonePanels: [new("plan", "combat.burst_enabled", false, false)]);
        var catalog = new SettingSearchCatalog(current);
        catalog.RegisterSettings(null, session);
        var results = new List<SettingSearchEntry>();
        catalog.Find(alternate.Translate("combat.burst_enabled"), results);

        var label = current.Translate("combat.burst_enabled");
        Assert.Contains(results, r => r.Title == label && r.Tab == CombatRoutineModule.TabCurrentAcr && r.Target == "acr:public");
        Assert.Contains(results, r => r.Title == label && r.Tab == CombatRoutineModule.TabCurrentAcr && r.Target == "acr:private");
        Assert.Contains(results, r => r.Title == label && r.Target == "hub:hotkey:ping");
        Assert.Contains(results, r => r.Title == label && r.Target == "panel:plan");

        catalog.Find(alternate.Translate("combat.overlay_per_row"), results);
        Assert.Contains(results, r => r.Target == "hub:pane:combat.overlay_per_row:hotkeys");
        Assert.Contains(results, r => r.Target == "hub:pane:combat.overlay_per_row:controls");
        Assert.False(session.OverlayLayout.HubOpen);

        catalog.Find(alternate.Translate("combat.repo_url_label"), results);
        Assert.Contains(results, r => r.Tab == CombatRoutineModule.TabRepositories && r.Target == "combat.repo_url_label");
        Assert.Contains(results, r => r.Tab == CombatRoutineModule.TabRepositories && r.Target == "combat.timeline_repo_url_label");
    }

    [Fact]
    public async Task OnlyAnActiveSessionExposesTimelineOptionsAndCustomHotkeys()
    {
        using var dir = new TemporaryDirectory();
        using var host = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        using var localization = new LocalizationService(host, new FrameworkDispatcher());
        var inPvp = false;
        var combat = DispatchProxyStub.Create<ICombatRoutineService>((method, _) => method.Name switch
        {
            "get_IsPvpArea" => inPvp,
            "get_ActiveTimelineOptions" => new TimelineOptionDefinition[] { new("route", "Barrage route", "A", ["A", "B"]) },
            "get_TimelineCandidateEntries" => Array.Empty<TimelineCandidate>(),
            "get_TimelineCandidates" => Array.Empty<string>(),
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var results = new List<SettingSearchEntry>();
        var idle = new SettingSearchCatalog(localization);
        CombatSearchItems.Register(idle, combat, null);
        idle.Find("barrage route", results);
        Assert.Empty(results);

        var config = new Configuration { DisableInPvp = true };
        using var ui = new RotationUiService(config);
        await using var session = ui.CreateSession(new RotationIdentity(new("demo.pkg"), new("demo.rot")),
            PackageSessionKey.Create("active"), dir.Path, new RotationUi([], [], []), new HashSet<string>());
        var hotkey = session.AddCustomHotkey(7557, "Peloton", CustomHotkeyTargetKind.Default);
        Assert.NotNull(hotkey);
        var active = new SettingSearchCatalog(localization);
        CombatSearchItems.Register(active, combat, session);

        active.Find("barrage route", results);
        Assert.Equal("timeline:route", Assert.Single(results).Target);
        active.Find("PELOTON", results);
        Assert.Equal("hub:hotkey:" + hotkey.Key, Assert.Single(results).Target);

        inPvp = true;
        var hidden = new SettingSearchCatalog(localization);
        CombatSearchItems.Register(hidden, combat, session);
        hidden.Find("Peloton", results);
        Assert.Empty(results);
        hidden.Find(localization.Translate("combat.launcher_disable_pvp"), results);
        Assert.Contains(results, item => item.Target == "combat.launcher_disable_pvp");

        config.DisableInPvp = false;
        var visible = new SettingSearchCatalog(localization);
        CombatSearchItems.Register(visible, combat, session);
        visible.Find("Peloton", results);
        Assert.Equal("hub:hotkey:" + hotkey.Key, Assert.Single(results).Target);
    }
}
