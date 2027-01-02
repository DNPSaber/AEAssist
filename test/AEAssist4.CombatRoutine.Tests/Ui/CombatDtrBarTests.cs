using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 从 DTR 回调验证机制避险与选敌切换落盘、冲突保护、外部刷新和热卸载清理。
public sealed class CombatDtrBarTests
{
    [Fact]
    public void ClicksToggleMechanicsAndTargetingAndIgnoreScrollOrShift()
    {
        using var dir = new TemporaryDirectory();
        using var host = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        var config = new Configuration();
        config.Mechanics.ControlMovement = true;
        config.TargetSelector.KeepCurrentTarget = true;
        using var loc = new LocalizationService(host, new FrameworkDispatcher(), configuration: config);
        using var bar = new CombatDtrBar(host.DtrBar, config, host.PluginInterface, loc);
        bar.OnFrameworkUpdate();
        var entry = Assert.Single(host.DtrBar.Entries);
        Assert.Equal("AE4 Avoid OFF · Target OFF", entry.Text?.TextValue);
        var click = Assert.IsType<Action<DtrInteractionEvent>>(entry.OnClick);

        click(new() { ClickType = MouseClickType.Left, ScrollDirection = MouseScrollDirection.Down });
        Assert.False(config.Mechanics.Enabled);

        click(new() { ClickType = MouseClickType.Left, ModifierKeys = ClickModifierKeys.Shift });
        Assert.False(config.Mechanics.Enabled);

        click(new() { ClickType = MouseClickType.Left });
        bar.OnFrameworkUpdate();
        Assert.True(config.Mechanics.Enabled);
        Assert.True(config.Mechanics.ControlMovement);
        Assert.False(config.TargetSelector.Enabled);
        Assert.Equal("AE4 Avoid ON · Target OFF", entry.Text?.TextValue);

        using (var reloadedHost = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path))
        {
            var saved = Assert.IsType<Configuration>(reloadedHost.PluginInterface.GetPluginConfig());
            Assert.True(saved.Mechanics.Enabled);
            Assert.True(saved.Mechanics.ControlMovement);
        }

        click(new() { ClickType = MouseClickType.Left });
        bar.OnFrameworkUpdate();
        Assert.False(config.Mechanics.Enabled);
        Assert.Equal("AE4 Avoid OFF · Target OFF", entry.Text?.TextValue);

        click(new() { ClickType = MouseClickType.Right });
        bar.OnFrameworkUpdate();
        Assert.Equal("AE4 Avoid OFF · Target ON", entry.Text?.TextValue);
        using (var reloadedHost = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path))
        {
            var saved = Assert.IsType<Configuration>(reloadedHost.PluginInterface.GetPluginConfig());
            Assert.True(saved.TargetSelector.Enabled);
            Assert.True(saved.TargetSelector.KeepCurrentTarget);
            Assert.False(saved.Mechanics.Enabled);
        }

        click(new() { ClickType = MouseClickType.Right });
        Assert.False(config.TargetSelector.Enabled);
    }

    [Fact]
    public void ExternalChangesRefreshOneEntryAndDisposalDetachesItsCallback()
    {
        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var config = new Configuration();
        using var loc = new LocalizationService(host, new FrameworkDispatcher(), configuration: config);
        using var bar = new CombatDtrBar(host.DtrBar, config, host.PluginInterface, loc);
        bar.OnFrameworkUpdate();
        var entry = Assert.Single(host.DtrBar.Entries);
        var initialText = entry.Text;
        Assert.Equal("AE4 Avoid OFF · Target OFF", initialText?.TextValue);
        bar.OnFrameworkUpdate();
        Assert.Same(initialText, entry.Text);

        config.Mechanics.Enabled = true;
        config.TargetSelector.Enabled = true;
        bar.OnFrameworkUpdate();
        Assert.Equal("AE4 Avoid ON · Target ON", entry.Text?.TextValue);
        config.UiLanguage = "zh-CN";
        loc.Reload();
        bar.OnFrameworkUpdate();
        Assert.Same(entry, Assert.Single(host.DtrBar.Entries));
        Assert.Equal("AE4 避险开 · 选敌开", entry.Text?.TextValue);
        var tooltip = entry.Tooltip?.TextValue;
        Assert.Contains("左键：开启或关闭机制避险", tooltip);
        Assert.Contains("右键", tooltip);
        Assert.DoesNotContain("Shift", tooltip);

        bar.Dispose();
        Assert.Null(entry.OnClick);
        Assert.Empty(host.DtrBar.Entries);
    }

    [Fact]
    public void LeftClickRespectsConflictingPluginGuardViaControlService()
    {
        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        IReadOnlyList<IExposedPlugin> plugins = [new MockExposedPlugin("BossModReborn", isLoaded: true)];
        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_InstalledPlugins" => plugins,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var config = new Configuration();
        using var guard = new MechanicsPluginConflictGuard(pluginInterface);
        var controls = new MechanicsControlService(pluginInterface, config, conflictGuard: guard);
        using var loc = new LocalizationService(host, new FrameworkDispatcher(), configuration: config);
        using var bar = new CombatDtrBar(host.DtrBar, config, pluginInterface, loc, controls);
        bar.OnFrameworkUpdate();
        var entry = Assert.Single(host.DtrBar.Entries);
        Assert.Equal("AE4 Avoid OFF · Target OFF", entry.Text?.TextValue);

        var click = Assert.IsType<Action<DtrInteractionEvent>>(entry.OnClick);
        click(new() { ClickType = MouseClickType.Left });
        bar.OnFrameworkUpdate();
        Assert.False(config.Mechanics.Enabled);
        Assert.Equal("AE4 Avoid OFF · Target OFF", entry.Text?.TextValue);
    }
}
