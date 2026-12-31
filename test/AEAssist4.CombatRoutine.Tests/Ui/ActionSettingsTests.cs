using System.Numerics;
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
        using var host = new MockDalamudHost(new SimulatedCombatWorld());
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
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

        var loaded = false;
        for (var attempt = 0; attempt < 200; attempt++)
        {
            session.PublishFrame();
            if (session.ContractSettings["ban"].Items!.Count > 0)
            {
                loaded = true;
                break;
            }
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }
        Assert.True(loaded, "Timed out waiting for saved ordered list to load.");

        Assert.Equal(["second", "first"], session.ContractSettings["ban"].Items);
        Assert.False(session.SetControl("ban", oldValue));
    }

    [Fact]
    public void CastStabilitySettingsExposeSafeDefaultsAndBounds()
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
    }

    [Fact]
    public void CleanseAndAutoAttackSettingsExposeDefaultsAndBounds()
    {
        var defaults = new CombatRoutineSettings();
        Assert.True(defaults.AutoCleanse);
        Assert.False(defaults.AutoAutos);
        Assert.True(defaults.AutoTrueNorth);
        Assert.False(defaults.DisableAutoActionsInHighEnd);
        Assert.Null(defaults.BloodbathHpThresholdPercent);
        Assert.Equal(CombatRoutineSettings.DefaultBloodbathHpThresholdPercent, defaults.EffectiveBloodbathHpThresholdPercent);

        defaults.BloodbathHpThresholdPercent = -10;
        Assert.Equal(0, defaults.EffectiveBloodbathHpThresholdPercent);
        defaults.BloodbathHpThresholdPercent = 120;
        Assert.Equal(CombatRoutineSettings.MaximumBloodbathHpThresholdPercent, defaults.EffectiveBloodbathHpThresholdPercent);
    }

    [Theory]
    [InlineData(false, CombatDutyMode.Auto, true, true)]
    [InlineData(false, CombatDutyMode.HighEnd, false, true)]
    [InlineData(true, CombatDutyMode.Auto, true, false)]
    [InlineData(true, CombatDutyMode.Auto, false, true)]
    [InlineData(true, CombatDutyMode.HighEnd, false, false)]
    [InlineData(true, CombatDutyMode.Casual, true, true)]
    public void DisableAutoActionsInHighEndRespectsDutyModeAndEncounter(
        bool disableInHighEnd,
        CombatDutyMode dutyMode,
        bool encounterIsHighEnd,
        bool expectedActive)
    {
        var settings = new CombatRoutineSettings
        {
            DisableAutoActionsInHighEnd = disableInHighEnd,
            DutyMode = dutyMode,
            AutoTankStance = true,
            AutoAntiKnockback = true,
            AutoTrueNorth = true,
        };
        var encounter = default(EncounterSnapshot) with { IsHighEndDuty = encounterIsHighEnd };

        Assert.Equal(expectedActive, settings.IsAutoTankStanceActive(encounter));
        Assert.Equal(expectedActive, settings.IsAutoAntiKnockbackActive(encounter));
        Assert.Equal(expectedActive, settings.IsAutoTrueNorthActive(encounter));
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
    public void OccultCrescentRaiseActionsMatchCatalog()
    {
        var catalogRaiseIds = OccultCrescentCatalog.Actions.Values
            .Where(action => action.TargetsDead)
            .Select(action => action.Id)
            .Order()
            .ToArray();
        Assert.Equal(catalogRaiseIds, OccultCrescentCatalog.RaiseActionIds.Order().ToArray());
    }
}
