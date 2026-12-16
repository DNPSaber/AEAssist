using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 框架级技能页面与兼容有序列表的恢复。
public sealed class ActionSettingsTests
{
    [Fact]
    public void MainMenuCanSelectTheActionsModule()
    {
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(new MockDalamudHost(new SimulatedCombatWorld()));
        ServiceRegistrar.Register(services);
        using var provider = services.BuildServiceProvider();
        var modules = provider.GetRequiredService<ModuleManager>();
        foreach (var module in provider.GetServices<IModule>())
            modules.Register(module);
        modules.Initialize();

        modules.SelectModule("actions");

        Assert.Equal("module.actions", modules.SelectedModule?.Info.LocKey);
    }

    [Fact]
    public async Task RemovingAnOptionPreservesTheOtherSavedListEntries()
    {
        using var directory = new TemporaryDirectory();
        var identity = new RotationIdentity(new("demo"), new("rotation"));
        var path = Path.Combine(directory.Path, RotationUiService.ControlPanelFile);
        await using var store = new AtomicJsonStore<RotationUiService.ValueFile>(path, 1, new(identity, new()));
        var oldValue = SettingValue.FromOrderedUniqueList(["second", "removed", "first"]);
        await store.SaveAsync(new(identity, new() { ["ban"] = RotationUiService.StoredValue.From(oldValue) }), 1,
            TestContext.Current.CancellationToken);
        var control = new UiControl("ban", "ban", UiControlKind.OrderedUniqueList,
            SettingValue.FromOrderedUniqueList([]), [new("first", "first"), new("second", "second")], Capacity: 2)
        { DiscardUnknownListOptionsOnLoad = true };
        await using var session = new RotationUiService().CreateSession(identity, PackageSessionKey.Create("demo"),
            directory.Path, new RotationUi([control], [], []), new HashSet<string>());

        for (var attempt = 0; attempt < 200 && session.ContractSettings["ban"].Items!.Count == 0; attempt++)
        {
            session.PublishFrame();
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal(["second", "first"], session.ContractSettings["ban"].Items);
        Assert.False(session.SetControl("ban", oldValue));
    }

    [Fact]
    public void CastStabilitySettingsExposeSafeDefaultsBoundsAndBilingualLocKeys()
    {
        var defaults = new CombatRoutineSettings();
        Assert.Null(defaults.CastSettleHoldMs);
        Assert.Equal(CombatRoutineSettings.DefaultCastSettleHoldMs, defaults.EffectiveCastSettleHoldMs);
        Assert.True(defaults.CancelCastOnDeadTarget);

        defaults.CastSettleHoldMs = 0;
        Assert.Equal(0, defaults.EffectiveCastSettleHoldMs);
        defaults.CastSettleHoldMs = -100;
        Assert.Equal(0, defaults.EffectiveCastSettleHoldMs);
        defaults.CastSettleHoldMs = 99_999;
        Assert.Equal(CombatRoutineSettings.MaximumCastSettleHoldMs, defaults.EffectiveCastSettleHoldMs);

        string[] requiredKeys =
        [
            "actions.casting",
            "actions.cast_settle_hold_ms",
            "actions.cast_settle_hold_ms_hint",
            "actions.cancel_cast_on_dead_target",
            "actions.cancel_cast_on_dead_target_hint"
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
    public void CleanseAndAutoAttackSettingsExposeDefaultsAndBilingualLocKeys()
    {
        var defaults = new CombatRoutineSettings();
        Assert.False(defaults.AutoCleanse);
        Assert.False(defaults.AutoAutos);

        string[] requiredKeys =
        [
            "actions.auto_cleanse",
            "actions.auto_cleanse_hint",
            "actions.auto_autos",
            "actions.auto_autos_hint"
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
    public void CategoryHeadersAndSubtitleExposeBilingualLocKeys()
    {
        string[] requiredKeys =
        [
            "actions.subtitle",
            "actions.cat_action_control",
            "actions.cat_item_control",
            "actions.cat_interrupt_casting",
            "actions.cat_recovery_healing",
            "actions.cat_raise_control"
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
}
