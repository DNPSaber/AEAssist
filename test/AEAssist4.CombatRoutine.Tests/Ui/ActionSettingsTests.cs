using System.Numerics;
using System.Text.Json;
using AEAssist4.Automation;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Automation;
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

        modules.SelectModule("integrations");

        Assert.Equal("module.integrations", modules.SelectedModule?.Info.LocKey);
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
        Assert.True(defaults.AutoCleanse);
        Assert.False(defaults.AutoAutos);
        Assert.True(defaults.AutoTrueNorth);
        Assert.Null(defaults.BloodbathHpThresholdPercent);
        Assert.Equal(CombatRoutineSettings.DefaultBloodbathHpThresholdPercent, defaults.EffectiveBloodbathHpThresholdPercent);

        defaults.BloodbathHpThresholdPercent = -10;
        Assert.Equal(0, defaults.EffectiveBloodbathHpThresholdPercent);
        defaults.BloodbathHpThresholdPercent = 120;
        Assert.Equal(CombatRoutineSettings.MaximumBloodbathHpThresholdPercent, defaults.EffectiveBloodbathHpThresholdPercent);

        string[] requiredKeys =
        [
            "actions.bloodbath_hp",
            "actions.bloodbath_hp_hint",
            "actions.auto_cleanse",
            "actions.auto_cleanse_hint",
            "actions.auto_autos",
            "actions.auto_autos_hint",
            "actions.auto_true_north",
            "actions.auto_true_north_hint"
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

    [Fact]
    public void PhantomJobAtlasUvCoversAllCatalogJobsWithoutOverlap()
    {
        var seenRects = new HashSet<(Vector2, Vector2)>();
        foreach (var job in OccultCrescentCatalog.Jobs)
        {
            Assert.True(AutomationModule.TryComputePhantomJobUv(job.RowId, out var uv0, out var uv1));
            Assert.InRange(uv0.X, 0f, 1f);
            Assert.InRange(uv0.Y, 0f, 1f);
            Assert.InRange(uv1.X, 0f, 1f);
            Assert.InRange(uv1.Y, 0f, 1f);
            Assert.True(uv0.X > 0f && uv0.Y > 0f && uv1.X < 1f && uv1.Y < 1f);
            Assert.True(uv0.X < uv1.X && uv0.Y < uv1.Y);
            Assert.True(seenRects.Add((uv0, uv1)), $"Duplicate UV rect for phantom job RowId={job.RowId}");
        }

        Assert.True(AutomationModule.TryComputePhantomJobUv(0, out var firstUv0, out var firstUv1));
        Assert.True(firstUv0.X < 0.01f && firstUv1.X < 0.2f && firstUv0.Y < 0.01f && firstUv1.Y < 1f / 6f);

        Assert.True(AutomationModule.TryComputePhantomJobUv(23, out var lastUv0, out var lastUv1));
        Assert.True(lastUv0.X > 0.6f && lastUv1.X < 0.8f && lastUv0.Y > 4f / 6f && lastUv1.Y < 5f / 6f);

        Assert.False(AutomationModule.TryComputePhantomJobUv(30, out _, out _));
    }

    [Fact]
    public void OccultCrescentRaiseActionsMatchCatalogAndExposeBilingualHelpKey()
    {
        var catalogRaiseIds = OccultCrescentCatalog.Actions.Values
            .Where(action => action.TargetsDead)
            .Select(action => action.Id)
            .Order()
            .ToArray();
        Assert.Equal(catalogRaiseIds, OccultCrescentCatalog.RaiseActionIds.Order().ToArray());

        const string key = "automation.occult_crescent.raise_help";
        var assembly = typeof(CombatRoutineSettings).Assembly;
        using var zhStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.zh-cn.json")!;
        using var enStream = assembly.GetManifestResourceStream("AEAssist4.Config.loc.en.json")!;
        var zh = JsonSerializer.Deserialize<Dictionary<string, string>>(zhStream)!;
        var en = JsonSerializer.Deserialize<Dictionary<string, string>>(enStream)!;

        Assert.True(zh.TryGetValue(key, out var zhValue) && !string.IsNullOrWhiteSpace(zhValue), $"Missing zh-cn loc key: {key}");
        Assert.True(en.TryGetValue(key, out var enValue) && !string.IsNullOrWhiteSpace(enValue), $"Missing en loc key: {key}");
    }
}
