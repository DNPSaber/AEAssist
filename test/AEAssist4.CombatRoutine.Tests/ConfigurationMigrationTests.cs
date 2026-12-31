using System.Text.Json;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.Simulator.Mocks;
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
        Assert.True(configuration.CombatRoutine.DungeonSaveBurst);
        Assert.False(configuration.CombatRoutine.AutoPotion);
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

    [Fact]
    public void OverlayControlsOnboardingDefaultsPendingAndSurvivesVersionMigrations()
    {
        var fresh = new Configuration();
        Assert.False(fresh.OverlayControlsOnboardingCompleted);

        var legacy = JsonSerializer.Deserialize<Configuration>("""{"Version":2,"LastSeenReleaseVersion":"1.5.0"}""");
        Assert.NotNull(legacy);
        Assert.False(legacy.OverlayControlsOnboardingCompleted);
        Assert.True(new RotationUiService(legacy).IsOverlayControlsOnboardingPending);

        var completed = new Configuration
        {
            Version = 0,
            LastSeenReleaseVersion = "1.4.0",
            OverlayControlsOnboardingCompleted = true,
        };
        Assert.True(completed.Migrate());
        completed.Normalize();
        completed.LastSeenReleaseVersion = "2.0.0";
        Assert.True(completed.OverlayControlsOnboardingCompleted);
        Assert.False(new RotationUiService(completed).IsOverlayControlsOnboardingPending);
    }

    [Fact]
    public void CompleteOverlayControlsOnboardingFlushesAndPersistsAcrossReloads()
    {
        using var directory = new TemporaryDirectory();
        var plugin = new MockPluginInterface(null!, directory.Path);
        var config = new Configuration();
        using var service = new RotationUiService(config, plugin);

        Assert.True(service.IsOverlayControlsOnboardingPending);
        service.CompleteOverlayControlsOnboarding();
        Assert.False(service.IsOverlayControlsOnboardingPending);
        Assert.Null(plugin.GetPluginConfig());

        service.FlushCapsuleSettings();
        var reloaded = Assert.IsType<Configuration>(new MockPluginInterface(null!, directory.Path).GetPluginConfig());
        Assert.True(reloaded.OverlayControlsOnboardingCompleted);
        Assert.False(new RotationUiService(reloaded).IsOverlayControlsOnboardingPending);
    }

    [Fact]
    public void OverlayControlsOnboardingShouldShowCoversEnvironmentAndZeroHiddenPane()
    {
        var paneWithZeroHidden = new OverlayPaneLayout("controls", true, 0f, 0f, 3, 1.0, true, ["heal"], []);
        var emptyPane = new OverlayPaneLayout("controls", true, 0f, 0f, 3, 1.0, true, [], []);

        Assert.True(OverlayControlsOnboardingPopup.ShouldShow(true, false, false, false, paneWithZeroHidden));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(false, false, false, false, paneWithZeroHidden));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(true, true, false, false, paneWithZeroHidden));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(true, false, true, false, paneWithZeroHidden));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(true, false, false, true, paneWithZeroHidden));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(true, false, false, false, null));
        Assert.False(OverlayControlsOnboardingPopup.ShouldShow(true, false, false, false, emptyPane));
    }

    [Fact]
    public void LegacyDutyFlowAutoLevelCandidatesMigratesIdempotentlyToUnifiedAutoLevelAtCap100()
    {
        var legacy = JsonSerializer.Deserialize<Configuration>("""
            {
              "Version": 2,
              "DutyFlow": {
                "Enabled": true,
                "ActiveRunPlanId": "default",
                "RunPlans": [
                  {
                    "PlanId": "default",
                    "SelectionMode": 2,
                    "AutoLevelTargetLevel": 0,
                    "TargetRunCount": 1,
                    "AutoLevelCandidates": [
                      { "SourceId": "builtin", "TerritoryId": 837, "ContentFinderConditionId": 676, "DutyKey": "d01holminster", "Enabled": true }
                    ]
                  }
                ]
              }
            }
            """);
        Assert.NotNull(legacy);

        legacy!.Normalize();
        var plan = legacy.DutyFlow.GetActiveRunPlan();
        Assert.Equal(AEAssist4.DutyFlow.DutySelectionMode.AutoByLevel, plan.SelectionMode);
        Assert.Equal(DutyRunPlan.DefaultMaxLevel, plan.AutoLevelTargetLevel);
        Assert.Single(plan.AutoLevelCandidates);
        Assert.Equal(837u, plan.AutoLevelCandidates[0].TerritoryId);

        // 幂等性：再次 Normalize 保持一致，用户设置的自定义等级上限（如 90）不会被覆盖。
        plan.AutoLevelTargetLevel = 90;
        legacy.Normalize();
        Assert.Equal(AEAssist4.DutyFlow.DutySelectionMode.AutoByLevel, plan.SelectionMode);
        Assert.Equal(90, plan.AutoLevelTargetLevel);
        Assert.Single(plan.AutoLevelCandidates);
    }

    [Fact]
    public void LegacyDutyFlowFreeModePreservesSelectedDutyAndRepeatCount()
    {
        var legacy = JsonSerializer.Deserialize<Configuration>("""
            {
              "Version": 2,
              "DutyFlow": {
                "ActiveRunPlanId": "default",
                "RunPlans": [
                  {
                    "PlanId": "default",
                    "SelectionMode": 1,
                    "TargetTerritoryId": 1040,
                    "TargetConditionId": 6,
                    "TargetDutyKey": "d06haukke",
                    "TargetRunCount": 5
                  }
                ]
              }
            }
            """);
        Assert.NotNull(legacy);

        legacy!.Normalize();
        var plan = legacy.DutyFlow.GetActiveRunPlan();
        Assert.Equal(AEAssist4.DutyFlow.DutySelectionMode.SpecificDuty, plan.SelectionMode);
        Assert.Equal(1040u, plan.TargetTerritoryId);
        Assert.Equal("d06haukke", plan.TargetDutyKey);
        Assert.Equal(5, plan.TargetRunCount);
        Assert.Equal(DutyRunPlan.DefaultMaxLevel, plan.AutoLevelTargetLevel);
    }
}
