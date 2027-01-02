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

    [Fact]
    public void ManualExchangeSettingsPersistPerPhaseWithoutActivatingSpending()
    {
        var loop = new DutyLoopOptions();
        var before = loop.Settings(DutyLoopPhase.Before);
        before.ExchangeAbove = 37082;
        before.ExchangeItemId = 21072;
        before.KeepSeals = 36882;
        before.MaxExchangeQuantity = 1;
        var saved = JsonSerializer.Deserialize<DutyLoopOptions>(JsonSerializer.Serialize(loop))!;
        saved.Normalize();
        var loaded = saved.Settings(DutyLoopPhase.Before);
        Assert.Equal(21072u, loaded.ExchangeItemId);
        Assert.Equal(36882, loaded.KeepSeals);
        Assert.Equal(1, loaded.MaxExchangeQuantity);
        Assert.Equal(37082, loaded.ExchangeAbove);
        Assert.Equal(0u, saved.Settings(DutyLoopPhase.Between).ExchangeItemId);
        Assert.Equal(0u, saved.Settings(DutyLoopPhase.After).ExchangeItemId);
        Assert.Equal(DutyLoopPhase.None, saved.ExchangePhases);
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
        source.LoopOptions.Settings(DutyLoopPhase.After).RestockItems = [new(49240, 15)];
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
    public void HostSerializerMigratesOldCompanyTasksWithoutEnablingAnyNewSpending()
    {
        const string legacy = """
            {"TurnInPhases":7,"ExchangePhases":7,"TurnInProvider":0,
             "BeforeSettings":{"TurnInProvider":1},"BetweenSettings":{"TurnInProvider":0}}
            """;
        var loop = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(legacy)!;
        Assert.Equal(DutyLoopPhase.Between | DutyLoopPhase.After, loop.TurnInPhases);
        Assert.Equal(DutyLoopPhase.None, loop.ExchangePhases);
        loop.TurnInPhases = loop.ExchangePhases = DutyLoopPhase.Before;
        loop.Settings(DutyLoopPhase.Before).TurnInBlacklist = [34815];
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(
            Newtonsoft.Json.JsonConvert.SerializeObject(loop))!;
        saved.Normalize();
        Assert.Equal(DutyLoopPhase.Before, saved.TurnInPhases);
        Assert.Equal(DutyLoopPhase.Before, saved.ExchangePhases);
        Assert.Equal(34815u, Assert.Single(saved.Settings(DutyLoopPhase.Before).TurnInBlacklist));
    }

    [Fact]
    public void NewtonsoftInventoryPlanPreservesExplicitLocalRulesAndDropsExternalOnlySwitches()
    {
        var loop = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(
            """{"DesynthPhases":7,"RestockPhases":7,"CompanyRulesVersion":1,"BeforeSettings":{},"BetweenSettings":{"RestockItems":[]}}""")!;
        Assert.Equal(DutyLoopPhase.None, loop.DesynthPhases | loop.RestockPhases);
        var settings = loop.Settings(DutyLoopPhase.After);
        settings.DesynthItemId = 34815;
        settings.DesynthLimit = 4;
        settings.RestockItems = [new(49240, 9, 2, 3)];
        settings.RestockFreeSlots = 7;
        loop.RestockPhases = loop.DesynthPhases = DutyLoopPhase.After;
        var saved = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(
            Newtonsoft.Json.JsonConvert.SerializeObject(loop))!;
        saved.Normalize();
        Assert.Equal(DutyLoopPhase.After, saved.DesynthPhases);
        Assert.Equal(DutyLoopPhase.After, saved.RestockPhases);
        var after = saved.Settings(DutyLoopPhase.After);
        Assert.Equal(34815u, after.DesynthItemId);
        Assert.Equal(4, after.DesynthLimit);
        Assert.Equal(7, after.RestockFreeSlots);
        Assert.Equal(new DutyRestockItem(49240, 9, 2, 3), Assert.Single(after.RestockItems));
    }

    [Fact]
    public void InventoryRequestCarriesOnlyTheExplicitActionAndCompleteTargets()
    {
        const string id = "11111111111111111111111111111111";
        var rules = new DutyLoopPhaseSettings
        {
            DesynthItemId = 34815, DesynthLimit = 4, DesynthMinLevel = 500, DesynthMaxLevel = 600,
            RestockFreeSlots = 8, RestockItems = [new(49240, 12, 3, 4), new(21800, 50)],
            TurnInBlacklist = [1234], ExchangeItemId = 21072
        };
        string Request(DutyLoopAction action) => MemApiDutyLoop.InventoryRequest(id, 22, action, rules);
        Assert.Equal(id + "|22|4|34815|4|500|600|0|0|0|50|0|1|0|0", Request(DutyLoopAction.Desynthesize));
        rules.DesynthCommonOnly = true;
        Assert.Equal(id + "|22|4|34815|4|500|600|1|0|0|50|0|1|0|0", Request(DutyLoopAction.Desynthesize));
        Assert.Equal(id + "|22|5|8|49240:12:3:4,21800:50:0:0", Request(DutyLoopAction.Restock));
        Assert.Equal(id + "|22|20", Request(DutyLoopAction.StoreToFreeSlots));
        rules.StorageTargetFreeSlots = 7;
        Assert.Empty(Request(DutyLoopAction.StoreToFreeSlots));
        Assert.Empty(Request(DutyLoopAction.ExtractMateria));
        Assert.Empty(Request(DutyLoopAction.Exchange));
        rules.RestockItems.Add(new(21800, 1));
        Assert.Empty(Request(DutyLoopAction.Restock));
        Assert.NotEmpty(Request(DutyLoopAction.Desynthesize));
        Assert.Empty(MemApiDutyLoop.InventoryRequest(id, 0, DutyLoopAction.Desynthesize, rules));
        Assert.Empty(MemApiDutyLoop.InventoryRequest("bad", 22, DutyLoopAction.Desynthesize, rules));
        Assert.Empty(MemApiDutyLoop.InventoryRequest(id, 22, DutyLoopAction.Desynthesize, null));
    }

    [Theory]
    [InlineData(DutyLoopAction.ExtractMateria, "CrossSort.Duty.V2.")]
    [InlineData(DutyLoopAction.Desynthesize, "CrossSort.Inventory.V2.")]
    [InlineData(DutyLoopAction.Restock, "CrossSort.Inventory.V1.")]
    [InlineData(DutyLoopAction.StoreToFreeSlots, "CrossSort.Storage.V1.")]
    public void EachInventoryOperationKeepsItsOwnIpcProtocol(DutyLoopAction action, string expected) =>
        Assert.Equal(expected, MemApiDutyLoop.InventoryChannel(action));

    [Theory]
    [InlineData("running|-1|-1|", DutyFlowPortStatus.Waiting)]
    [InlineData("succeeded|20|20|", DutyFlowPortStatus.Succeeded)]
    [InlineData("partial|13|13|limited", DutyFlowPortStatus.Succeeded)]
    [InlineData("cancelled|-1|20|cancelled", DutyFlowPortStatus.Failed)]
    [InlineData("failed|-1|-1|invalid owner", DutyFlowPortStatus.Failed)]
    [InlineData("preview|20|20|", DutyFlowPortStatus.Failed)]
    [InlineData("succeeded|10|20|", DutyFlowPortStatus.Failed)]
    [InlineData("succeeded|10|10|", DutyFlowPortStatus.Failed)]
    [InlineData("partial|-1|-1|", DutyFlowPortStatus.Failed)]
    [InlineData("partial|20|20|", DutyFlowPortStatus.Failed)]
    [InlineData("succeeded|141|141|", DutyFlowPortStatus.Failed)]
    [InlineData("succeeded", DutyFlowPortStatus.Failed)]
    [InlineData(null, DutyFlowPortStatus.Failed)]
    public void StorageRequiresConfirmedFreeSlots(string? response, DutyFlowPortStatus expected) =>
        Assert.Equal(expected, MemApiDutyLoop.StorageResult(response, 20).Status);

    [Fact]
    public void DesynthesisIpcSendsExactlyOneScopeAndNeverDropsProtection()
    {
        const string id = "11111111111111111111111111111111";
        var rules = new DutyLoopPhaseSettings
        {
            DesynthItemId = 34815, DesynthLimit = 4, DesynthMinLevel = 500, DesynthMaxLevel = 600,
            DesynthByCategory = true, DesynthCategories = 255, DesynthSkillUp = true, DesynthSkillUpLimit = 0,
            DesynthGuaranteeNq = true, DesynthProtectGearsets = true, DesynthProtectGearsetter = true
        };
        string Request() => MemApiDutyLoop.InventoryRequest(id, 22, DutyLoopAction.Desynthesize, rules);
        Assert.Equal(id + "|22|4|0|4|500|600|0|255|1|0|1|1|1|0", Request());
        rules.DesynthAllMatches = true;
        rules.DesynthCategories = 129;
        rules.DesynthProtectRecommended = true;
        rules.DesynthSkillUpLimit = 20;
        Assert.Equal(id + "|22|4|0|0|500|600|0|129|1|20|1|1|1|1", Request());
        rules.DesynthByCategory = false;
        Assert.Equal(id + "|22|4|34815|4|500|600|0|0|1|20|1|1|1|1", Request());
        rules.DesynthProtectGearsets = false;
        Assert.Empty(Request());
        rules.DesynthProtectGearsetter = false;
        Assert.Equal(id + "|22|4|34815|4|500|600|0|0|1|20|1|0|0|1", Request());
        rules.DesynthByCategory = true;
        rules.DesynthItemId = 0;
        Assert.Equal(id + "|22|4|0|0|500|600|0|129|1|20|1|0|0|1", Request());
        rules.DesynthCategories = 0;
        Assert.Empty(Request());
    }

    [Fact]
    public void NewtonsoftSpecificItemUpgradeKeepsOldScopeAndEnablesGearsetProtection()
    {
        var old = Newtonsoft.Json.JsonConvert.DeserializeObject<DutyLoopOptions>(
            """{"DesynthPhases":7,"BeforeSettings":{"DesynthItemId":34815},"BetweenSettings":{},"AfterSettings":{"DesynthItemId":0}}""")!;
        Assert.Equal(DutyLoopPhase.Before, old.DesynthPhases);
        var rules = old.BeforeSettings!;
        Assert.False(rules.DesynthByCategory);
        Assert.False(rules.DesynthAllMatches);
        Assert.True(rules.DesynthProtectGearsets);
        Assert.False(rules.DesynthProtectRecommended);
        Assert.Equal(34815u, rules.DesynthItemId);
        Assert.Equal(1, rules.DesynthCategories);
        Assert.Equal(50, rules.DesynthSkillUpLimit);
    }

    [Theory]
    [InlineData(0u, 1, 1, 9999)]
    [InlineData(19u, 1, 1, 9999)]
    [InlineData(1000000u, 1, 1, 9999)]
    [InlineData(34815u, 0, 1, 9999)]
    [InlineData(34815u, 100, 1, 9999)]
    [InlineData(34815u, 1, 0, 9999)]
    [InlineData(34815u, 1, 500, 499)]
    [InlineData(34815u, 1, 500, 10000)]
    public void InvalidDesynthesisParametersNeverFallBackToAnotherTarget(uint item, int limit, int min, int max)
    {
        var rules = new DutyLoopPhaseSettings
        {
            DesynthItemId = item, DesynthLimit = limit, DesynthMinLevel = min, DesynthMaxLevel = max
        };
        Assert.Empty(MemApiDutyLoop.InventoryRequest("11111111111111111111111111111111", 22, DutyLoopAction.Desynthesize, rules));
    }

    [Fact]
    public void CompanyIpcSendsOnlyTheCurrentActionAndDoesNotDropProtectedItems()
    {
        const string id = "11111111111111111111111111111111";
        var options = new DutyLoopOptions
        {
            TurnInBelowSlots = 10, ExchangeItemId = 21072, KeepSeals = 30000, ExchangeAbove = 50000,
            MaxExchangeQuantity = 5
        };
        var phase = options.Settings(DutyLoopPhase.After);
        phase.TurnInLimit = 7;
        phase.TurnInMinLevel = 400;
        phase.TurnInMaxLevel = 520;
        phase.TurnInBlacklist = [34815, 100];
        string Request(DutyLoopAction action) => MemApiDutyLoop.CompanyRequest(id, 22, 3, action, options, phase);
        Assert.Equal(id + "|22|3|0|0|0|1|0|10|7|400|520|34815,100", Request(DutyLoopAction.TurnIn));
        Assert.Equal(id + "|22|3|1|21072|30000|5|50000|0|1|1|9999|", Request(DutyLoopAction.Exchange));
        phase.TurnInBlacklist.Clear();
        Assert.Equal(id + "|22|3|0|0|0|1|0|10|7|400|520|", Request(DutyLoopAction.TurnIn));
        phase.TurnInBlacklist.Add(0);
        Assert.Empty(Request(DutyLoopAction.TurnIn));
        options.ExchangeAbove = options.KeepSeals;
        Assert.Empty(Request(DutyLoopAction.Exchange));
        Assert.Empty(Request(DutyLoopAction.Desynthesize));
    }

    [Fact]
    public void BagGearIpcRequiresACompleteListOfValidItemIds()
    {
        Assert.Equal([34815u, 100u], MemApiDutyLoop.ParseBagGear("34815,100,34815"));
        Assert.Empty(MemApiDutyLoop.ParseBagGear("34815,,100"));
        Assert.Empty(MemApiDutyLoop.ParseBagGear("34815,0"));
        Assert.Empty(MemApiDutyLoop.ParseBagGear("34815,1000000"));
        Assert.Empty(MemApiDutyLoop.ParseBagGear("failed:busy"));
        Assert.Empty(MemApiDutyLoop.ParseBagGear(string.Join(',', Enumerable.Range(1, 141))));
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
