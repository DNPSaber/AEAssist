using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework.MemApi;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

public sealed class DutyLoopHostTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData("/pdr item → use an item", false)]
    [InlineData("/pdr materializeall", false)]
    [InlineData("/pdr command /pdr materialize", false)]
    [InlineData("/pdr load\r\n/pdr materialize → 自动精制魔晶石\r\n/pdr gce", true)]
    [InlineData(" /pdr materialize", true)]
    public void DailyRoutinesRequiresTheRegisteredSubcommand(string? help, bool present)
        => Assert.Equal(present, MemApiDutyLoop.AdvertisesMateria(help));

    [Theory]
    [InlineData(2, 0, 2, false, true)]
    [InlineData(2, 1, 2, false, false)]
    [InlineData(2, 0, 1, false, false)]
    [InlineData(2, 0, 3, false, false)]
    [InlineData(2, 0, 2, true, false)]
    [InlineData(0, 0, 0, false, false)]
    public void DailyRoutinesChecksBothInventoryUpdatesAndClosedWindow(int expected, int remaining,
        int gained, bool active, bool done)
        => Assert.Equal(done, MemApiDutyLoop.ExtractionConfirmed(expected, remaining, gained, active));

    [Fact]
    public void NewMateriaUsesAvailablePluginWithoutSwitchingAnEnabledPlan()
    {
        var loop = new DutyLoopOptions();
        const DutyLoopPhase phase = DutyLoopPhase.Between;
        DutyMateriaProvider? Resolve(bool dr, bool cross) => DutyFlowModule.ResolveMateriaProvider(loop, phase, dr, cross);
        Assert.Null(Resolve(false, false));
        Assert.Equal(DutyMateriaProvider.DailyRoutines, Resolve(true, false));
        Assert.Equal(DutyMateriaProvider.CrossSort, Resolve(false, true));
        Assert.Equal(DutyMateriaProvider.DailyRoutines, Resolve(true, true));
        loop.MateriaPhases = phase;
        Assert.Null(Resolve(true, false));
        Assert.Equal(DutyMateriaProvider.CrossSort, Resolve(true, true));
        loop.Settings(phase).MateriaProvider = DutyMateriaProvider.DailyRoutines;
        Assert.Null(Resolve(false, true));
        Assert.Equal(DutyMateriaProvider.DailyRoutines, Resolve(true, true));
        var loaded = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop))!;
        loaded.Normalize();
        Assert.Equal(DutyMateriaProvider.DailyRoutines, loaded.Settings(phase).MateriaProvider);
        Assert.Null(loaded.Settings(DutyLoopPhase.Before).MateriaProvider);
        loaded.Settings(phase).MateriaProvider = (DutyMateriaProvider)99;
        loaded.Normalize();
        Assert.Equal(DutyLoopPhase.None, loaded.MateriaPhases);
    }

    [Theory]
    [InlineData("")]
    [InlineData("21072|100000|1")]
    [InlineData("21072|-1|1")]
    [InlineData("0|0|1")]
    [InlineData("21072|36882|0")]
    [InlineData("21072|0|100")]
    [InlineData("21072|36882|1|other")]
    public void InvalidExchangeDefaultsKeepExistingValues(string response)
    {
        var settings = new DutyLoopPhaseSettings();
        Assert.False(DutyFlowModule.TryImportExchange(settings, response));
        Assert.Equal(0u, settings.ExchangeItemId);
        Assert.Equal(50000, settings.KeepSeals);
        Assert.Equal(99, settings.MaxExchangeQuantity);
    }

    [Fact]
    public void ImportKeepsTriggerAndDoesNotEnableSpending()
    {
        var loop = new DutyLoopOptions();
        var before = loop.Settings(DutyLoopPhase.Before);
        before.ExchangeAbove = 37082;
        Assert.True(DutyFlowModule.TryImportExchange(before, "21072|36882|1"));
        Assert.Equal(21072u, before.ExchangeItemId);
        Assert.Equal(36882, before.KeepSeals);
        Assert.Equal(1, before.MaxExchangeQuantity);
        Assert.Equal(37082, before.ExchangeAbove);
        Assert.Equal(0u, loop.Settings(DutyLoopPhase.After).ExchangeItemId);
        Assert.Equal(DutyLoopPhase.None, loop.ExchangePhases);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"LoopOptions\":null}")]
    public void ExistingPlansKeepPreparationAndNeverSpend(string json)
    {
        var plan = JsonSerializer.Deserialize<DutyRunPlan>(json)!;
        plan.Normalize();
        var mapped = DutyFlowService.BuildCyclePlan(plan);
        Assert.Equal(DutyLoopPhase.Before | DutyLoopPhase.Between, mapped.LoopOptions.RepairPhases);
        Assert.Equal(DutyLoopPhase.None, mapped.LoopOptions.TurnInPhases | mapped.LoopOptions.ExchangePhases);
        Assert.False(mapped.LoopOptions.TravelToCompany);
        Assert.Equal(0f, mapped.CooldownBetweenRunsSec);
        Assert.True(mapped.OpenBossChests);
        Assert.True(mapped.OpenNonBossChests);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public void DutyChestSettingsPersistSeparatelyFromRollingAndRestocking(bool boss, bool nonBoss)
    {
        var source = new DutyRunPlan
        {
            OpenBossChests = boss,
            OpenNonBossChests = nonBoss,
            LootRule = DutyLootRule.PassAll
        };
        source.LoopOptions.RestockPhases = DutyLoopPhase.After;
        var saved = JsonSerializer.Deserialize<DutyRunPlan>(JsonSerializer.Serialize(source))!;
        saved.Normalize();
        var mapped = DutyFlowService.BuildCyclePlan(saved);
        Assert.Equal(boss, saved.OpenBossChests);
        Assert.Equal(nonBoss, saved.OpenNonBossChests);
        Assert.Equal(boss, mapped.OpenBossChests);
        Assert.Equal(nonBoss, mapped.OpenNonBossChests);
        Assert.Equal(DutyLootRule.PassAll, mapped.LootRule);
        Assert.Equal(DutyLoopPhase.After, mapped.LoopOptions.RestockPhases);
    }

    [Fact]
    public void PhaseAndPurchaseSettingsRoundTripAndDoNotAlias()
    {
        var source = new DutyRunPlan();
        source.LoopOptions.ExchangePhases = DutyLoopPhase.After;
        source.LoopOptions.ExchangeItemId = 21072;
        source.LoopOptions.BetweenDelaySec = 12;
        source.LoopOptions.InventoryPhases = DutyLoopPhase.Between;
        var plan = JsonSerializer.Deserialize<DutyRunPlan>(JsonSerializer.Serialize(source))!;
        plan.Normalize();
        var mapped = DutyFlowService.BuildCyclePlan(plan);
        plan.LoopOptions.ExchangePhases = 0;
        Assert.Equal(DutyLoopPhase.After, mapped.LoopOptions.ExchangePhases);
        Assert.Equal(DutyLoopPhase.Between, mapped.LoopOptions.InventoryPhases);
        Assert.Equal(21072u, mapped.LoopOptions.ExchangeItemId);
        Assert.Equal(12f, mapped.CooldownBetweenRunsSec);
    }

    [Fact]
    public void LegacyPrepIsInheritedOnlyUntilPhaseSettingsAreSaved()
    {
        var source = new DutyRunPlan
        {
            RepairMode = DutyRepairMode.SelfDarkMatter, RepairThresholdPercent = 24,
            FoodItemId = 49240, FoodRefreshRemainingSec = 210
        };
        var mapped = DutyFlowService.BuildCyclePlan(source);
        Assert.Null(source.LoopOptions.BeforeSettings);
        var before = mapped.LoopOptions.Settings(DutyLoopPhase.Before);
        Assert.Equal(DutyRepairMode.SelfDarkMatter, before.RepairMode);
        Assert.Equal(24, before.RepairThresholdPercent);
        Assert.Equal(49240u, before.FoodItemId);
        Assert.Equal(210, before.FoodRefreshRemainingSec);
        source.LoopOptions.EnsurePhaseSettings(mapped.PrepOptions);
        source.LoopOptions.Settings(DutyLoopPhase.Between).RepairThresholdPercent = 67;
        source.LoopOptions.Settings(DutyLoopPhase.Between).FoodItemId = 0;
        source.LoopOptions.Settings(DutyLoopPhase.After).MinimumFreeSlots = 23;
        var saved = JsonSerializer.Deserialize<DutyRunPlan>(JsonSerializer.Serialize(source))!;
        saved.Normalize();
        var runtime = DutyFlowService.BuildCyclePlan(saved).LoopOptions;
        Assert.Equal(24, runtime.Settings(DutyLoopPhase.Before).RepairThresholdPercent);
        Assert.Equal(67, runtime.Settings(DutyLoopPhase.Between).RepairThresholdPercent);
        Assert.Equal(0u, runtime.Settings(DutyLoopPhase.Between).FoodItemId);
        Assert.Equal(23, runtime.Settings(DutyLoopPhase.After).MinimumFreeSlots);
        saved.LoopOptions.Settings(DutyLoopPhase.After).MinimumFreeSlots = 1;
        Assert.Equal(23, runtime.Settings(DutyLoopPhase.After).MinimumFreeSlots);
    }

    [Theory]
    [InlineData("/example abc", true)]
    [InlineData("chat", false)]
    [InlineData("/AE trust start", false)]
    [InlineData("/ae", false)]
    [InlineData("/one\n/two", false)]
    [InlineData("/ ", false)]
    public void MaintenanceCommandNeverReentersDutyFlowOrFallsBackToChat(string command, bool valid)
        => Assert.Equal(valid, MemApiDutyLoop.IsPluginCommand(command));

    [Fact]
    public void UnconfiguredTurnInSuggestsOnlyAvailablePluginsWithoutChangingPreferences()
    {
        var options = new DutyLoopOptions { TurnInProvider = DutyTurnInProvider.AutoRetainer };
        const DutyLoopPhase phase = DutyLoopPhase.Before;
        options.EnsurePhaseSettings(new DutyPrepOptions());
        Assert.Null(DutyFlowModule.ResolveTurnInProvider(options, phase, false, false));
        Assert.Equal(DutyTurnInProvider.CrossSort, DutyFlowModule.ResolveTurnInProvider(options, phase, true, false));
        Assert.Equal(DutyTurnInProvider.AutoRetainer, DutyFlowModule.ResolveTurnInProvider(options, phase, true, true));
        Assert.Equal(DutyTurnInProvider.AutoRetainer, options.Settings(phase).TurnInProvider);

        options.Settings(phase).TurnInProvider = DutyTurnInProvider.CrossSort;
        Assert.Equal(DutyTurnInProvider.AutoRetainer, DutyFlowModule.ResolveTurnInProvider(options, phase, false, true));
        Assert.Equal(DutyTurnInProvider.CrossSort, DutyFlowModule.ResolveTurnInProvider(options, phase, true, true));
        Assert.Equal(DutyTurnInProvider.CrossSort, options.Settings(phase).TurnInProvider);
        Assert.Equal(DutyLoopPhase.None, options.TurnInPhases);
    }

    [Theory]
    [InlineData(DutyTurnInProvider.AutoRetainer, DutyLoopPhase.Before)]
    [InlineData(DutyTurnInProvider.CrossSort, DutyLoopPhase.Between)]
    [InlineData(DutyTurnInProvider.AutoRetainer, DutyLoopPhase.After)]
    [InlineData(DutyTurnInProvider.CrossSort, DutyLoopPhase.After)]
    public void OfflinePluginDoesNotRerouteConfiguredTurnIn(DutyTurnInProvider provider, DutyLoopPhase phase)
    {
        var options = new DutyLoopOptions { TurnInProvider = provider, TurnInPhases = phase };
        var cross = provider == DutyTurnInProvider.CrossSort;
        Assert.Equal(provider, DutyFlowModule.ResolveTurnInProvider(options, phase, true, true));
        Assert.Null(DutyFlowModule.ResolveTurnInProvider(options, phase, !cross, cross));
        Assert.Null(DutyFlowModule.ResolveTurnInProvider(options, phase, false, false));
        Assert.Equal(provider, DutyFlowModule.ResolveTurnInProvider(options, phase, cross, !cross));
        Assert.Equal(provider, options.Settings(phase).TurnInProvider);
        Assert.Equal(phase, options.TurnInPhases);
    }

    [Theory]
    [InlineData(DutyTurnInProvider.CrossSort, DutyTurnInProvider.AutoRetainer)]
    [InlineData(DutyTurnInProvider.AutoRetainer, DutyTurnInProvider.CrossSort)]
    public void ChangingProviderPreservesTurnInAndExchangePhases(DutyTurnInProvider current, DutyTurnInProvider next)
    {
        const DutyLoopPhase all = DutyLoopPhase.Before | DutyLoopPhase.Between | DutyLoopPhase.After;
        var options = new DutyLoopOptions
        {
            TurnInProvider = current, TurnInPhases = all, ExchangePhases = DutyLoopPhase.After
        };
        const DutyLoopPhase phase = DutyLoopPhase.Between;
        options.EnsurePhaseSettings(new DutyPrepOptions());
        Assert.False(DutyFlowModule.SetTurnInProvider(options, phase, current));
        Assert.False(DutyFlowModule.SetTurnInProvider(options, phase, (DutyTurnInProvider)255));
        Assert.Equal(current, options.Settings(phase).TurnInProvider);
        Assert.Equal(all, options.TurnInPhases);

        Assert.True(DutyFlowModule.SetTurnInProvider(options, phase, next));
        Assert.Equal(next, options.Settings(phase).TurnInProvider);
        Assert.Equal(current, options.Settings(DutyLoopPhase.Before).TurnInProvider);
        Assert.Equal(current, options.Settings(DutyLoopPhase.After).TurnInProvider);
        Assert.Equal(all, options.TurnInPhases);
        Assert.Equal(DutyLoopPhase.After, options.ExchangePhases);
    }

    [Fact]
    public void DisabledRepairDoesNotDisplayOrReenableStalePhases()
    {
        var plan = new DutyRunPlan { RepairMode = DutyRepairMode.Disabled };
        plan.LoopOptions.EnsurePhaseSettings(new DutyPrepOptions { RepairMode = plan.RepairMode });
        Assert.Equal(DutyLoopPhase.None, DutyFlowModule.EffectiveRepairPhases(plan));
        DutyFlowModule.SetRepairPhases(plan, DutyLoopPhase.After);
        Assert.Equal(DutyRepairMode.SelfThenNpc, plan.LoopOptions.Settings(DutyLoopPhase.After).RepairMode);
        Assert.Equal(DutyLoopPhase.After, DutyFlowModule.EffectiveRepairPhases(plan));
        plan.LoopOptions.Settings(DutyLoopPhase.Before).RepairMode = DutyRepairMode.SelfDarkMatter;
        DutyFlowModule.SetRepairPhases(plan, DutyLoopPhase.Before);
        Assert.Equal(DutyRepairMode.SelfDarkMatter, plan.LoopOptions.Settings(DutyLoopPhase.Before).RepairMode);
    }

    [Fact]
    public void RepairDeadlineOnlyCountsUnpausedTime()
    {
        var timer = new MemApiDutyControl.SelfRepairTimer();
        timer.Start(100);
        timer.SetPaused(true, 1100);
        timer.SetPaused(true, 3100);
        Assert.False(timer.Expired(21100));
        timer.SetPaused(false, 21100);
        Assert.False(timer.Expired(29099));
        Assert.True(timer.Expired(29100));
    }

    [Fact]
    public void LateSelfRepairWindowMustMatchAgentAndNeverBelongToNpc()
    {
        Assert.True(MemApiDutyControl.CanCloseSelfRepairWindow(0, 14, 14, true, false));
        Assert.True(MemApiDutyControl.CanCloseSelfRepairWindow(14, 14, 14, true, false));
        Assert.False(MemApiDutyControl.CanCloseSelfRepairWindow(0, 0, 0, true, false));
        Assert.False(MemApiDutyControl.CanCloseSelfRepairWindow(0, 14, 13, true, false));
        Assert.False(MemApiDutyControl.CanCloseSelfRepairWindow(13, 14, 14, true, false));
        Assert.False(MemApiDutyControl.CanCloseSelfRepairWindow(0, 14, 14, true, true));
        Assert.False(MemApiDutyControl.CanCloseSelfRepairWindow(0, 14, 14, false, false));
    }

    [Fact]
    public void RegisteredCompanyPortAndOfficers()
    {
        var services = new ServiceCollection();
        new DutyFlowModuleStartup().ConfigureServices(services);
        Assert.Contains(services, d => d.ServiceType == typeof(IDutyLoopPort) && d.ImplementationType == typeof(MemApiDutyLoop));
        Assert.Equal(1002388u, MemApiDutyLoop.Officer(1, DutyLoopAction.TurnIn));
        Assert.Equal(1002393u, MemApiDutyLoop.Officer(2, DutyLoopAction.Exchange));
        Assert.Equal(1002391u, MemApiDutyLoop.Officer(3, DutyLoopAction.TurnIn));
        Assert.Equal(0u, MemApiDutyLoop.Officer(0, DutyLoopAction.Exchange));
    }
}
