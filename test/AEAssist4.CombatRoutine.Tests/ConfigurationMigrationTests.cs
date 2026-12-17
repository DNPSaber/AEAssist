using AEAssist4.Config;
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
}
