using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.Gui.Dtr;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 从 DTR 回调验证主面板三态、选敌配置落盘和热卸载清理。
public sealed class CombatDtrBarTests
{
    [Fact]
    public void ClicksControlRotationAndPersistTargetingIndependently()
    {
        using var dir = new TemporaryDirectory();
        using var host = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        var config = new Configuration();
        config.TargetSelector.KeepCurrentTarget = true;
        var combat = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA).Service;
        combat.IsEnabled = false;
        using var loc = new LocalizationService(host, new FrameworkDispatcher(), configuration: config);
        using var bar = new CombatDtrBar(host.DtrBar, combat, config, host.PluginInterface, loc);
        bar.OnFrameworkUpdate();
        var entry = Assert.Single(host.DtrBar.Entries);
        Assert.Equal("AE4 STOPPED · Target OFF", entry.Text?.TextValue);
        var click = Assert.IsType<Action<DtrInteractionEvent>>(entry.OnClick);

        click(new() { ClickType = MouseClickType.Left, ScrollDirection = MouseScrollDirection.Down });
        Assert.False(combat.IsEnabled);
        click(new() { ClickType = MouseClickType.Left });
        Assert.True(combat.IsEnabled);
        Assert.False(combat.IsPaused);
        click(new() { ClickType = MouseClickType.Left });
        Assert.True(combat.IsEnabled);
        Assert.True(combat.IsPaused);
        Assert.False(config.TargetSelector.Enabled);

        click(new() { ClickType = MouseClickType.Right });
        bar.OnFrameworkUpdate();
        Assert.Equal("AE4 PAUSED · Target ON", entry.Text?.TextValue);
        using var reloadedHost = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        var saved = reloadedHost.PluginInterface.GetPluginConfig();
        var settings = Assert.IsType<Configuration>(saved).TargetSelector;
        Assert.True(settings.Enabled);
        Assert.True(settings.KeepCurrentTarget);
        click(new() { ClickType = MouseClickType.Right });
        Assert.False(config.TargetSelector.Enabled);
        Assert.True(combat.IsPaused);

        click(new() { ClickType = MouseClickType.Left });
        Assert.False(combat.IsPaused);
        click(new() { ClickType = MouseClickType.Left, ModifierKeys = ClickModifierKeys.Shift });
        Assert.True(combat.IsStopped);
        Assert.False(combat.IsEnabled);
        click(new() { ClickType = MouseClickType.Left });
        Assert.False(combat.IsStopped);
        Assert.True(combat.IsEnabled);
    }

    [Fact]
    public void ExternalChangesRefreshOneEntryAndDisposalDetachesItsCallback()
    {
        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var config = new Configuration();
        var combat = new CombatRoutineServiceFixture(CombatRoutineServiceFixture.DataIdOfA).Service;
        combat.IsEnabled = true;
        using var loc = new LocalizationService(host, new FrameworkDispatcher(), configuration: config);
        using var bar = new CombatDtrBar(host.DtrBar, combat, config, host.PluginInterface, loc);
        bar.OnFrameworkUpdate();
        var entry = Assert.Single(host.DtrBar.Entries);
        var initialText = entry.Text;
        Assert.Equal("AE4 RUN · Target OFF", initialText?.TextValue);
        bar.OnFrameworkUpdate();
        Assert.Same(initialText, entry.Text);

        config.TargetSelector.Enabled = true;
        combat.IsPaused = true;
        bar.OnFrameworkUpdate();
        Assert.Equal("AE4 PAUSED · Target ON", entry.Text?.TextValue);
        config.UiLanguage = "zh-CN";
        loc.Reload();
        bar.OnFrameworkUpdate();
        Assert.Same(entry, Assert.Single(host.DtrBar.Entries));
        Assert.Equal("AE4 暂停 · 选敌开", entry.Text?.TextValue);
        Assert.Contains("右键", entry.Tooltip?.TextValue);

        bar.Dispose();
        Assert.Null(entry.OnClick);
        Assert.Empty(host.DtrBar.Entries);
    }
}
