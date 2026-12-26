using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 通过双语输入验证设置的目标页签、精确匹配排序和格式化名称。
public sealed class SettingSearchTests
{
    [Theory]
    [InlineData("en", "zh-cn")]
    [InlineData("zh-cn", "en")]
    public void SettingsMatchBothLanguagesBeforePageAliases(string display, string query)
    {
        using var dir = new TemporaryDirectory();
        using var host = new MockDalamudHost(new SimulatedCombatWorld(), dir.Path);
        using var current = new LocalizationService(host, new FrameworkDispatcher(), configuration: new Configuration { UiLanguage = display });
        using var alternate = new LocalizationService(host, new FrameworkDispatcher(), configuration: new Configuration { UiLanguage = query });
        var catalog = new SettingSearchCatalog(current);
        catalog.AddPage("interface", 0, "nav.group_system", "module.interface", "glass blur mouse");
        catalog.RegisterSettings(null, null);
        var results = new List<SettingSearchEntry>();

        catalog.Find("  MoUsE  ", results);
        Assert.Contains(results, r => r.Target == "config.glass_effect" && r.Tab == 0);
        Assert.Contains(results, r => r.Target == "combat.overlay_clickthrough" && r.Tab == 1);

        catalog.Find("GLASS", results);
        Assert.Equal("config.glass_effect", results.First().Target);
        catalog.Find(current.SearchTable(true)["combat.overlay_clickthrough"][..2], results);
        Assert.Contains(results, r => r.Target == "config.glass_effect");
        Assert.Contains(results, r => r.Target == "combat.overlay_clickthrough");

        catalog.Find(alternate.Translate("interface.tank_support_slot", 8), results);
        var slot = Assert.Single(results);
        Assert.Equal(current.Translate("interface.tank_support_slot", 8), slot.Title);
        Assert.Equal("ts-bind-8", slot.Target);

        catalog.Find(alternate.Translate("dutyflow.show_overlay"), results);
        var overlay = results.First();
        Assert.Equal("dutyflow", overlay.ModuleId);
        Assert.Equal("dutyflow.show_overlay", overlay.Target);
        Assert.Equal(current.Translate("dutyflow.show_overlay"), overlay.Title);

        catalog.Find(" ", results);
        Assert.Null(Assert.Single(results).Target);
    }
}
