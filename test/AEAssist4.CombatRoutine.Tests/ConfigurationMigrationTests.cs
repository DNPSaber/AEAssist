using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>旧配置按版本一次性迁移：默认值变更只在升级后的第一次加载生效。</summary>
public sealed class ConfigurationMigrationTests
{
    [Fact]
    public void FreshConfigurationUsesTheNewDefaultsWithoutMigrating()
    {
        var configuration = new Configuration();

        Assert.Equal(Configuration.CurrentVersion, configuration.Version);
        Assert.True(configuration.CombatRoutine.IsEnabled);
        Assert.False(configuration.Probe.Enabled);
        Assert.False(configuration.CombatRoutine.ProactiveAttackEnabled);
        Assert.True(configuration.KeepWindowsInScreen);
        Assert.False(configuration.Migrate());
    }

    // 禁用 PVP 默认开启：只在 PVP 地图且选项开启时生效，关闭选项后 PVP 里也照常显示和运行。
    [Fact]
    public void PvpDisableDefaultsOnAndOnlyAppliesInPvpAreas()
    {
        var configuration = new Configuration();

        Assert.True(configuration.DisableInPvp);
        Assert.True(configuration.ShouldDisableInPvp(isInPvpArea: true));
        Assert.False(configuration.ShouldDisableInPvp(isInPvpArea: false));

        configuration.DisableInPvp = false;
        Assert.False(configuration.ShouldDisableInPvp(isInPvpArea: true));
    }

    // 自动减伤、自动防击退与自动打断读条默认在高难副本禁用，并按各开关与 isHighEndDuty 组合求值。
    [Theory]
    [InlineData(false, true, true, false)]
    [InlineData(false, false, false, false)]
    [InlineData(true, true, true, false)]
    [InlineData(true, true, false, true)]
    [InlineData(true, true, null, true)]
    [InlineData(true, false, true, true)]
    [InlineData(true, false, false, true)]
    [InlineData(true, false, null, true)]
    public void HighEndDutyDisablesAutoMitigationAndAntiKnockbackByDefault(
        bool featureEnabled, bool disableInHighEnd, bool? isHighEndDuty, bool expectedEffective)
    {
        var defaults = new Configuration().CombatRoutine;
        Assert.True(defaults.DisableAutoMitigationInHighEndDuty);
        Assert.True(defaults.DisableAutoAntiKnockbackInHighEndDuty);
        Assert.True(defaults.DisableAutoInterruptInHighEndDuty);

        var settings = new CombatRoutineSettings
        {
            AutoMitigation = featureEnabled,
            DisableAutoMitigationInHighEndDuty = disableInHighEnd,
            AutoAntiKnockback = featureEnabled,
            DisableAutoAntiKnockbackInHighEndDuty = disableInHighEnd,
            AutoInterrupt = featureEnabled,
            DisableAutoInterruptInHighEndDuty = disableInHighEnd,
        };
        Assert.Equal(expectedEffective, settings.IsAutoMitigationEffective(isHighEndDuty));
        Assert.Equal(expectedEffective, settings.IsAutoAntiKnockbackEffective(isHighEndDuty));
        Assert.Equal(expectedEffective, settings.IsAutoInterruptEffective(isHighEndDuty));
    }

    [Fact]
    public void VersionZeroConfigurationAdoptsTheNewDefaultsExactlyOnce()
    {
        // v0 是引入版本号之前的配置：ACR 默认停止、世界探针默认开启。
        var configuration = new Configuration
        {
            Version = 0,
            CombatRoutine = new() { IsEnabled = false },
            Probe = new() { Enabled = true },
        };

        Assert.True(configuration.Migrate());
        Assert.Equal(Configuration.CurrentVersion, configuration.Version);
        Assert.True(configuration.CombatRoutine.IsEnabled);
        Assert.False(configuration.Probe.Enabled);

        // 迁移只该生效一次：用户之后手动停用不能被下一次加载再改回来。
        configuration.CombatRoutine.IsEnabled = false;
        Assert.False(configuration.Migrate());
        Assert.False(configuration.CombatRoutine.IsEnabled);
    }

    // v2：宿主默认样式里还停在旧默认 4 的项间距迁到新默认 10；迁移后用户手动调回 4 属明确选择，不再被改。
    [Fact]
    public void VersionOneHostStyleMigratesLegacyDefaultItemSpacingExactlyOnce()
    {
        var configuration = new Configuration
        {
            Version = 1,
            OverlayStyle = new OverlayStyleDefaults { ItemSpacing = OverlayLayoutLimits.LegacyItemSpacingV6 },
        };

        Assert.True(configuration.Migrate());
        Assert.Equal(Configuration.CurrentVersion, configuration.Version);
        Assert.Equal(OverlayLayoutLimits.DefaultItemSpacing, configuration.OverlayStyle.ItemSpacing);

        configuration.OverlayStyle.ItemSpacing = OverlayLayoutLimits.LegacyItemSpacingV6;
        Assert.False(configuration.Migrate());
        Assert.Equal(OverlayLayoutLimits.LegacyItemSpacingV6, configuration.OverlayStyle.ItemSpacing);
    }

    [Fact]
    public void VersionOneHostStyleKeepsUserAdjustedItemSpacing()
    {
        var configuration = new Configuration
        {
            Version = 1,
            OverlayStyle = new OverlayStyleDefaults { ItemSpacing = 12f },
        };

        Assert.True(configuration.Migrate());
        Assert.Equal(12f, configuration.OverlayStyle.ItemSpacing);
    }
}
