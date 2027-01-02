using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Automation;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;
using Newtonsoft.Json;

namespace AEAssist4.Simulator.Automation.Suites;

// 套件 1：全面验证 AEAssist4 主窗口左导航与所有宿主模块（Home / Actions / TargetSelector / Automation / OnlineData）及独立设置窗口 ConfigWindow。
internal sealed class MainWindowAndHostModulesSuite : IUiTestSuite
{
    private const string MainWin = "AEAssist4##MainWindow";

    public string Key => "host";
    public string Title => "MainWindow & Host Modules + ConfigWindow";

    private static void CheckExchangeSearch(UiTestSession session, DutyLoopOptions loop)
    {
        var plugins = (MockPluginInterface)App.Resolve<IDalamudPluginInterface>();
        var installed = plugins.InstalledPlugins.ToArray();
        var between = loop.Settings(DutyLoopPhase.Between);
        var original = between.ExchangeItemId;
        var reserve = between.KeepSeals;
        var phases = loop.ExchangePhases;
        try
        {
            plugins.CompanyOffers = "21072:200,21800:200,4632:1440,4633:1440,4634:2300,14945:2000";
            plugins.SetInstalledPlugins([..installed, new MockExposedPlugin("CrossSort")]);
            session.AdvanceWorld(2, 600);
            var toggle = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.exchange"));
            var delivery = session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-company-page-0");
            var exchange = session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-company-page-1");
            var gear = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-gear-search");
            var search = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-offer-search");
            session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##df-turn-bag").ExpectCount(1);
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "05d_dutyflow_company_delivery.png");
            exchange.Click();
            gear.ExpectCount(0);
            search.ExpectCount(1);
            var numbers = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-company-number");
            numbers.ExpectCount(3);
            numbers.At(1).Fill("36882");
            Require(between.KeepSeals == 36882 && loop.ExchangePhases == phases,
                "Manual reserve edits must be independent of the exchange switch");
            numbers.At(1).Fill(reserve.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Require(between.KeepSeals == reserve, "Manual reserve edit did not restore");
            delivery.Click();
            search.ExpectCount(0);
            gear.ExpectCount(1);
            toggle.Click();
            session.StepFrame(6);
            gear.ExpectCount(0);
            var pick = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-offer-pick");
            search.Fill("txb");
            pick.Click();
            Require(between.ExchangeItemId == 21072, "Venture could not be selected by initials");
            search.Fill("军用工程");
            pick.ExpectCount(2);
            Require(between.ExchangeItemId == 21072, "Typing changed the selected exchange item");
            search.Fill("huanxianglengjing");
            pick.Click();
            Require(between.ExchangeItemId == 21800, "Glamour prism could not be selected by full pinyin");
            search.Fill("junYong");
            pick.ExpectCount(4);
            pick.At(2).ScrollIntoView();
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(6);
            session.CaptureWindow(MainWin, "05d_dutyflow_exchange.png");
            delivery.Click();
            gear.ExpectCount(1);
            exchange.Click();
            pick.ExpectCount(4);
            Require(between.ExchangeItemId == 21800 && between.KeepSeals == reserve,
                "Switching company pages replaced the selected item or reserve");
            plugins.CompanyOffers = "21072:200";
            session.AdvanceWorld(2, 600);
            pick.ExpectCount(0);
            Require(between.ExchangeItemId == 21800, "A catalog update replaced the selected item");
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-offer-clear").Click();
            Require(between.ExchangeItemId == 0, "Clear selection did not remove the exchange item");
            toggle.Click();
            Require(loop.ExchangePhases == phases, "Exchange toggle did not restore");
            delivery.Click();
            gear.ExpectCount(1);
        }
        finally
        {
            between.ExchangeItemId = original;
            between.KeepSeals = reserve;
            loop.ExchangePhases = phases;
            plugins.CompanyOffers = null;
            plugins.SetInstalledPlugins(installed);
            session.AdvanceWorld(2, 600);
        }
    }

    private static void CheckInventoryRules(UiTestSession session, DutyLoopOptions loop)
    {
        var plugins = (MockPluginInterface)App.Resolve<IDalamudPluginInterface>();
        var installed = plugins.InstalledPlugins.ToArray();
        var settings = loop.Settings(DutyLoopPhase.Between);
        var desynth = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.desynth"));
        var restock = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.restock"));
        var flags = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.on"));
        var target = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-desynth-search");
        var pick = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-desynth-pick");
        var search = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-restock-search");
        var add = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-restock-add");
        var oldLimit = settings.DesynthLimit;
        var oldSlots = settings.RestockFreeSlots;
        var oldDesynth = loop.DesynthPhases;
        var oldRestock = loop.RestockPhases;
        try
        {
            desynth.Click();
            target.Fill("御敌项环");
            pick.ExpectCount(1);
            target.Fill("YYTLSYDXH");
            pick.Click();
            Require(settings.DesynthItemId == 34815 && loop.DesynthPhases == oldDesynth,
                "Selecting a desynthesis target must not enable the action");
            Require(!flags.At(1).ExpectVisible().Enabled, "Desynthesis should require the inventory service");
            plugins.SetInstalledPlugins([..installed, new MockExposedPlugin("CrossSort")]);
            plugins.InventoryRulesAvailable = true;
            session.AdvanceWorld(2, 600);
            Require(!flags.At(1).ExpectVisible().Enabled, "Inventory V1 must not enable category desynthesis");
            plugins.DesynthRulesAvailable = true;
            session.AdvanceWorld(2, 600);
            var limit = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-desynth-limit");
            limit.Fill("3");
            Require(settings.DesynthLimit == 3, "Desynthesis limit was not saved");
            flags.At(1).Click();
            Require(loop.DesynthPhases == (oldDesynth | DutyLoopPhase.Between), "Desynthesis did not enable");
            target.Fill("xianghuan");
            target.ScrollIntoView();
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "05d_dutyflow_desynth.png");
            CheckCategoryDesynthesis(session, plugins, loop);
            flags.At(1).Click();
            var common = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_common"));
            common.Click();
            Require(loop.DesynthPhases == oldDesynth && settings.DesynthItemId == 34815,
                "Common-only rule must disable an incompatible target without replacing it");
            common.Click();
            limit.Fill(oldLimit.ToString(System.Globalization.CultureInfo.InvariantCulture));
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-desynth-clear").Click();
            Require(settings.DesynthItemId == 0 && loop.DesynthPhases == oldDesynth, "Clear desynthesis failed");
            desynth.Click();
            restock.Click();
            var slots = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-restock-slots");
            slots.Fill("5");
            search.Fill("shuizhudan");
            add.Click();
            Require(!add.ExpectVisible().Enabled, "The same supply must not be added twice");
            search.Fill("HXlJ");
            add.Click();
            var amounts = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-restock-total");
            var hq = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-restock-hq");
            amounts.ExpectCount(2);
            hq.ExpectCount(1);
            amounts.At(0).Fill("12");
            amounts.At(1).Fill("20");
            hq.Fill("8");
            Require(settings.RestockFreeSlots == 5 && settings.RestockItems.SequenceEqual(
                    new[] { new DutyRestockItem(4650, 12, 0, 8), new DutyRestockItem(21800, 20) }) &&
                    loop.RestockPhases == oldRestock && loop.Settings(DutyLoopPhase.Before).RestockItems.Count == 0 &&
                    loop.Settings(DutyLoopPhase.After).RestockItems.Count == 0, "Restock changes leaked into another phase");
            flags.At(2).Click();
            Require(loop.RestockPhases == (oldRestock | DutyLoopPhase.Between), "Restock did not enable");
            search.Fill("葡萄干");
            search.ScrollIntoView();
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "05d_dutyflow_restock.png");
            hq.Fill("13");
            Require(loop.RestockPhases == oldRestock && !flags.At(2).ExpectVisible().Enabled,
                "Invalid quality minimum must stop restock");
            var remove = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-restock-remove");
            remove.At(0).Click();
            remove.Click();
            slots.Fill(oldSlots.ToString(System.Globalization.CultureInfo.InvariantCulture));
            Require(settings.RestockItems.Count == 0 && loop.RestockPhases == oldRestock, "Restock clear failed");
            restock.Click();
            var player = (MockPlayerState)App.Resolve<Dalamud.Plugin.Services.IPlayerState>();
            var oldOwner = player.ContentId;
            try
            {
                player.ContentId = 123;
                CheckStorageRules(session, plugins, loop);
            }
            finally
            {
                player.ContentId = oldOwner;
            }
            CheckGearSource(session, plugins, loop);
        }
        finally
        {
            plugins.GearUpgradesAvailable = false;
            plugins.InventoryRulesAvailable = false;
            plugins.StoragePreview = null;
            plugins.DesynthRulesAvailable = false;
            plugins.GearsetterAvailable = false;
            plugins.SetInstalledPlugins(installed);
            session.AdvanceWorld(2, 600);
        }
    }

    private static void CheckStorageRules(UiTestSession session, MockPluginInterface plugins, DutyLoopOptions loop)
    {
        var settings = loop.Settings(DutyLoopPhase.Between);
        var originalTrigger = settings.StoreBelowFreeSlots;
        var originalTarget = settings.StorageTargetFreeSlots;
        var header = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.storage"));
        var flag = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.on")).At(5);
        header.Click();
        Require(!flag.ExpectVisible().Enabled, "Inventory V1 must not enable storage");
        string? request = null;
        plugins.StoragePreview = input => { request = input; return "preview|5|18|"; };
        session.AdvanceWorld(2, 600);
        var below = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-storage-below");
        var target = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-storage-target");
        below.Fill("9");
        target.Fill("23");
        flag.Click();
        Require(loop.StoragePhases == DutyLoopPhase.Between && settings.StoreBelowFreeSlots == 9 &&
            settings.StorageTargetFreeSlots == 23, "Storage did not enable for the selected phase");
        var preview = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-storage-check");
        preview.Click();
        Require(request?.EndsWith("|123|23", StringComparison.Ordinal) == true, "Preview did not use the character and target");
        preview.ScrollIntoView();
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(6);
        session.CaptureWindow(MainWin, "05d_dutyflow_storage.png");
        target.Fill("7");
        Require(loop.StoragePhases == DutyLoopPhase.None && !flag.ExpectVisible().Enabled, "Invalid slot targets must disable storage");
        below.Fill(originalTrigger.ToString(System.Globalization.CultureInfo.InvariantCulture));
        target.Fill(originalTarget.ToString(System.Globalization.CultureInfo.InvariantCulture));
        header.Click();
    }

    private static void CheckCollectionSources(UiTestSession session, DutyRunPlan plan)
    {
        var loop = plan.LoopOptions;
        var plugins = (MockPluginInterface)App.Resolve<IDalamudPluginInterface>();
        var installed = plugins.InstalledPlugins.ToArray();
        var old = (loop.StopEnabled, loop.StopCollectionComplete, loop.CollectionProvider);
        var stop = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.stop_collection"));
        var source = session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-collection-source-");
        void Refresh(bool glamour, bool crossSort)
        {
            plugins.GlamourCollectionAvailable = glamour;
            plugins.CrossSortCollectionAvailable = crossSort;
            session.AdvanceWorld(2, 600);
        }
        void Capture(string file)
        {
            stop.ScrollIntoView();
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(26);
            session.CaptureWindow(MainWin, file);
        }
        try
        {
            plugins.SetInstalledPlugins([..installed, new MockExposedPlugin("CrossSort"), new MockExposedPlugin("GlamourLog")]);
            loop.StopEnabled = true;
            loop.StopCollectionComplete = false;
            loop.CollectionProvider = DutyCollectionProvider.GlamourLog;
            Refresh(false, false);
            var unavailable = stop.ScrollIntoView();
            Require(!unavailable.Enabled, "Loaded plugins without collection IPC must not enable the stop rule");
            source.ExpectCount(0);
            session.Input.MoveMouse(unavailable.Center);
            session.StepFrame(26);
            session.CaptureWindow(MainWin, "05d_dutyflow_collection_unavailable.png");
            Refresh(false, true);
            stop.Click();
            Require(loop.StopCollectionComplete && loop.CollectionProvider == DutyCollectionProvider.GlamourLog,
                "The only provider must not overwrite a saved preference");
            source.ExpectCount(0);
            Capture("05d_dutyflow_collection_single.png");
            Refresh(true, true);
            source.ExpectCount(2);
            source.At(1).Click();
            Require(loop.CollectionProvider == DutyCollectionProvider.CrossSort, "CrossSort selection was not saved");
            Capture("05d_dutyflow_collection_both.png");
            CheckCollectionTargets(session, plan, plugins);
            Refresh(true, false);
            source.ExpectCount(0);
            Require(stop.ExpectVisible().Enabled && loop.CollectionProvider == DutyCollectionProvider.CrossSort,
                "Provider loss must preserve preference and use the available service");
            Refresh(true, true);
            source.At(0).Click();
            Require(loop.CollectionProvider == DutyCollectionProvider.GlamourLog, "GlamourLog selection was not saved");
            Refresh(false, false);
            stop.Click();
            Require(!loop.StopCollectionComplete && !stop.ExpectVisible().Enabled, "Stale rule must remain removable");
        }
        finally
        {
            (loop.StopEnabled, loop.StopCollectionComplete, loop.CollectionProvider) = old;
            plugins.SetInstalledPlugins(installed);
            Refresh(false, false);
        }
    }

    private static void CheckCollectionTargets(UiTestSession session, DutyRunPlan plan, MockPluginInterface plugins)
    {
        var player = (MockPlayerState)App.Resolve<Dalamud.Plugin.Services.IPlayerState>();
        var options = plan.LoopOptions;
        var old = (player.ContentId, plan.TargetConditionId, options.CollectionGoal, plugins.CrossSortCollectionDetails);
        var scope = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##df-collection-goal");
        try
        {
            scope.ExpectCount(0);
            player.ContentId = 123;
            plan.TargetConditionId = 786;
            plugins.CrossSortCollectionDetails = request => request == "123|786" ? """
                {"owner":"123","duty":786,"items":[
                  {"id":8,"name":"Healer's Ring","group":3,"groupName":"Healing","collected":true},
                  {"id":9,"name":"Healer's Helm","group":3,"groupName":"Healing","collected":false},
                  {"id":10,"name":"Tank Coat","group":4,"groupName":"Fending","collected":false}]}
                """ : "unknown";
            session.AdvanceWorld(2, 600);
            scope.ScrollIntoView();
            scope.SelectCombo("Healing");
            session.StepFrame(5);
            Require(options.CollectionGoal is { ConditionId: 786, GroupId: 3 }, "Wrong job group or duty");
            session.Locate(MainWin, UiWidgetRole.Text, label: "Healer's Helm").ExpectCount(1);
            session.Locate(MainWin, UiWidgetRole.Text, label: "Tank Coat").ExpectCount(0);
            scope.SelectCombo(App.Loc("dutyflow.loop.collection_custom")); // 自选装备
            var pick = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-collection-pick");
            pick.At(0).Click();
            pick.At(1).Click();
            Require(options.CollectionGoal is { ConditionId: 786, GroupId: 0, ItemIds: [8, 9] }, "Missing chosen items");
            pick.At(2).ScrollIntoView();
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "05d_dutyflow_collection_items.png");
            plugins.CrossSortCollectionDetails = null;
            session.AdvanceWorld(2, 600);
            scope.ExpectCount(0);
            Require(options.CollectionGoal is { ItemIds: [8, 9] }, "Losing the detail service must preserve selection");
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-collection-clear").Click();
            Require(options.CollectionGoal == null, "Unable to clear an unavailable selection");
        }
        finally
        {
            (player.ContentId, plan.TargetConditionId, options.CollectionGoal, plugins.CrossSortCollectionDetails) = old;
            session.AdvanceWorld(2, 600);
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.stop_collection")).ScrollIntoView();
        }
    }

    private static void CheckGearSource(UiTestSession session, MockPluginInterface plugins, DutyLoopOptions loop)
    {
        var equipment = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.equipment"));
        var bags = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.gear_bags"));
        var gear = loop.Settings(DutyLoopPhase.Between);
        equipment.Click();
        bags.ExpectCount(0);
        plugins.GearUpgradesAvailable = true;
        session.AdvanceWorld(2, 600);
        bags.Click();
        Require(gear.EquipFromBags && !loop.Settings(DutyLoopPhase.Before).EquipFromBags,
            "Inventory upgrades must stay local to the selected phase");
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(8);
        session.CaptureWindow(MainWin, "05d_dutyflow_gear_source.png");
        plugins.GearUpgradesAvailable = false;
        session.AdvanceWorld(2, 600);
        Require(gear.EquipFromBags && bags.ExpectVisible().Enabled,
            "A missing provider cannot silently change stored gear preferences");
        bags.Click();
        Require(!gear.EquipFromBags, "User should be able to return to native recommendations");
        equipment.Click();
    }

    private static void CheckCategoryDesynthesis(UiTestSession session, MockPluginInterface plugins, DutyLoopOptions loop)
    {
        const DutyLoopPhase phase = DutyLoopPhase.Between;
        var settings = loop.Settings(phase);
        var enabled = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.on")).At(1);
        var single = session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-desynth-mode-0");
        var categories = session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-desynth-mode-1");
        var bag = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_bag"));
        var housing = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_housing"));
        var all = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_all"));
        var recommended = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_recommended"));
        var sets = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_sets"));
        var upgrades = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_upgrades"));
        var skill = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_skill"));
        var margin = session.Locate(MainWin, UiWidgetRole.SliderInt, idContains: "df-desynth-skill");
        var nq = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.desynth_nq"));
        categories.Click();
        Require(settings.DesynthByCategory && settings.DesynthCategories == 1 && settings.DesynthProtectGearsets &&
            (loop.DesynthPhases & phase) == 0, "Changing scope must not arm desynthesis");
        session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-desynth-search").ExpectCount(0);
        bag.Click();
        Require(settings.DesynthCategories == 0 && !enabled.ExpectVisible().Enabled,
            "No category must not be treated as all categories");
        bag.Click();
        housing.Click();
        all.Click();
        session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-desynth-limit").ExpectCount(0);
        margin.ExpectCount(0);
        skill.Click();
        margin.SetSlider("25");
        nq.Click();
        Require(settings.DesynthSkillUp && settings.DesynthSkillUpLimit == 25 && settings.DesynthAllMatches &&
            settings.DesynthCategories == 3 && settings.DesynthGuaranteeNq && !settings.DesynthCommonOnly,
            "Skill, category, quantity and output-quality filters must be independent");
        Require(!upgrades.ExpectVisible().Enabled, "Missing Gearsetter must not enable Gearsetter protection");
        recommended.Click();
        Require(settings.DesynthProtectRecommended && !settings.DesynthProtectGearsetter &&
            !loop.Settings(DutyLoopPhase.Before).DesynthProtectRecommended,
            "Current job recommendations must be available without Gearsetter and stay local to this phase");
        plugins.GearsetterAvailable = true;
        session.AdvanceWorld(2, 600);
        upgrades.Click();
        Require(settings.DesynthProtectGearsetter && settings.DesynthProtectRecommended,
            "Both sources of recommended gear can be protected");
        var control = skill.ScrollIntoView();
        session.Input.MoveMouse(control.Center);
        session.StepFrame(2);
        session.Input.MouseWheel(1.7f);
        session.StepFrame(12);
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(12);
        session.CaptureWindow(MainWin, "05d_dutyflow_desynth_categories.png");
        plugins.GearsetterAvailable = false;
        session.AdvanceWorld(2, 600);
        enabled.ScrollIntoView();
        Require(!enabled.ExpectVisible().Enabled && settings.DesynthProtectGearsetter,
            "Plugin loss must not silently bypass upgrade protection");
        sets.Click();
        upgrades.ExpectCount(0);
        Require(!settings.DesynthProtectGearsetter && !settings.DesynthProtectGearsets &&
            settings.DesynthProtectRecommended && enabled.ScrollIntoView().Enabled,
            "Disabling gear sets must leave current job protection available without Gearsetter");
        sets.Click();
        nq.Click();
        margin.SetSlider("50");
        skill.Click();
        all.Click();
        housing.Click();
        enabled.Click();
        Require((loop.DesynthPhases & phase) != 0, "Category mode did not enable");
        single.Click();
        Require(!settings.DesynthByCategory && settings.DesynthItemId == 34815 && settings.DesynthLimit == 3 &&
            (loop.DesynthPhases & phase) == 0 && !loop.Settings(DutyLoopPhase.Before).DesynthByCategory,
            "Returning to a specific item must restore the choice without enabling another phase");
    }

    private static void CheckScaledSettings(UiTestSession session)
    {
        var io = ImGui.GetIO();
        var scale = io.FontGlobalScale;
        var window = session.RequireWindow(MainWin);
        var language = session.Configuration.UiLanguage;
        var combo = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-iface-language");
        try
        {
            io.FontGlobalScale = 1.5f;
            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, window.Size.X * 1.5f, window.Size.Y);
            session.StepFrame(20);
            var wide = combo.ExpectVisible();
            combo.Click();
            var popup = session.CurrentWindows.Single(w => w.Visible && w.IsPopup);
            var options = session.Locate(popup.Name, UiWidgetRole.Selectable).InPopup();
            options.ExpectCount(3);
            options.At(2).Hover();
            session.StepFrame(12);
            session.CaptureWindow(popup.Name, "06a_interface_language_options.png");
            options.At(0).ExpectChecked(true);
            options.At(2).ExpectChecked(false);
            for (var i = 0; i < 3; i++)
                ExpectFullyVisible(options.At(i));
            options.At(2).Click();
            options.ExpectCount(0);
            Require(SavedConfiguration().UiLanguage == "en", "Language selection did not persist");
            combo.SelectCombo(App.Loc("config.language_follow_system"));
            options.ExpectCount(0);
            Require(SavedConfiguration().UiLanguage == string.Empty, "Follow system did not persist");

            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, 680f, window.Size.Y);
            session.StepFrame(20);
            ExpectFullyVisible(combo);
            Require(combo.ExpectVisible().Width < wide.Width, "Language combo did not shrink with its settings row");
            var narrowSliders = MeasureSliders(capture: true);
            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, window.Size.X * 1.5f, window.Size.Y);
            session.StepFrame(20);
            var wideSliders = MeasureSliders(capture: false);
            Require(narrowSliders.Dock < wideSliders.Dock && narrowSliders.Glass < wideSliders.Glass,
                "Both sliders must shrink with their settings rows");
        }
        finally
        {
            io.FontGlobalScale = scale;
            if (session.Configuration.UiLanguage != language)
            {
                session.Configuration.UiLanguage = language;
                session.Configuration.Save(App.Resolve<IDalamudPluginInterface>());
                App.Resolve<ILocalization>().Reload();
            }
            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, window.Size.X, window.Size.Y);
            session.StepFrame(20);
        }

        (float Dock, float Glass) MeasureSliders(bool capture)
        {
            var dock = session.Locate(MainWin, UiWidgetRole.SliderInt, idContains: "##sr-si-iface-dock-size").ExpectVisible();
            if (capture)
                session.CaptureWindow(MainWin, "06a_interface_dock_narrow.png");
            var glass = session.Locate(MainWin, UiWidgetRole.SliderFloat, idContains: "##sr-sf-iface-glass-win").ExpectVisible();
            if (capture)
                session.CaptureWindow(MainWin, "06a_interface_glass_narrow.png");
            Require(dock.Min.X >= dock.ClipMin.X && dock.Max.X <= dock.ClipMax.X
                && glass.Min.X >= glass.ClipMin.X && glass.Max.X <= glass.ClipMax.X,
                $"Slider bounds: dock {dock.Min.X}..{dock.Max.X} (clip {dock.ClipMin.X}..{dock.ClipMax.X}), "
                + $"glass {glass.Min.X}..{glass.Max.X} (clip {glass.ClipMin.X}..{glass.ClipMax.X})");
            return (dock.Width, glass.Width);
        }
    }

    public void Run(UiTestSession session)
    {
        session.ArrangeWindow(MainWin, 40f, 40f, 920f, 760f);
        session.StepFrame(2);

        session.RecordStep("Upgrade shows only new releases once; manual history includes older versions", () =>
        {
            var latest = session.ReleaseNotesLatestVersion;
            var middle = session.ReleaseNotesMiddleVersion;
            var oldest = session.ReleaseNotesOldestVersion;

            session.StepFrame(18);
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("main.release_notes_since", oldest, latest)).ExpectVisible(); // 升级范围
            session.Locate(MainWin, UiWidgetRole.Card, idContains: $"release-notes-{latest}").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: $"release-notes-{middle}").ExpectCount(1);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: $"release-notes-{oldest}").ExpectCount(0);
            Require(session.Configuration.LastSeenReleaseVersion == latest, "Displayed notes must be acknowledged");

            var chinese = session.Options.Language.StartsWith("zh", StringComparison.OrdinalIgnoreCase);
            var checkedCategoryCount = 0;
            foreach (var release in session.EmbeddedReleases.Take(2))
            {
                // 卡片被裁剪时不会提交子控件。
                var card = $"release-notes-{release.Version}";
                session.Locate(MainWin, UiWidgetRole.Card, idContains: card).ExpectVisible();
                session.StepFrame(2);
                var sections = ReleaseNotes.GroupByCategoryAndPrefix(release.Items, chinese);
                foreach (var section in sections)
                {
                    var heading = section.Category switch
                    {
                        "feature" => App.Loc("main.release_notes_feature"),
                        "improvement" => App.Loc("main.release_notes_improvement"),
                        "job" => App.Loc("main.release_notes_job"),
                        "fix" => App.Loc("main.release_notes_fix"),
                        _ => null
                    };
                    if (heading is null)
                        continue;
                    session.Locate(MainWin, UiWidgetRole.Text, label: heading).InChild(card).ExpectVisible();
                    checkedCategoryCount++;
                }
                if (sections.Any(static section => section.Groups.Any(static g => g.Prefix is not null && g.Entries.Length >= 2)))
                    session.Locate(MainWin, UiWidgetRole.Badge).InChild(card).At(0).ExpectVisible();
            }
            Require(checkedCategoryCount > 0, "Expected at least one release note category heading in unread releases");
            session.CaptureWindow(MainWin, "00_release_notes.png");

            session.MainWindow.IsOpen = false;
            session.MainWindow.OnClose(); // MockWindowHost 不派发窗口生命周期事件。
            session.StepFrame(2);
            session.MainWindow.IsOpen = true;
            session.StepFrame(3);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-combat-status").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("main.release_notes")).Click(); // 更新日志
            session.StepFrame(3);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: $"release-notes-{oldest}").ExpectCount(1);
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).Click(); // 首页
            session.StepFrame(18);
        });

        session.RecordStep("Home dashboard is visible after closing release notes", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-combat-status").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-quick-actions").ExpectVisible();
            var enablePeers = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("home.action_enable_waymark_peers")); // 开启同队查询
            enablePeers.ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##ready-health").ExpectVisible();
            var attack = session.Locate(MainWin, UiWidgetRole.PillToggle, idContains: "##proactive-attack");
            var before = session.CombatRoutine.IsProactiveAttackEnabled;
            attack.ExpectChecked(before);
            attack.Click();
            attack.ExpectChecked(!before);
            attack.Click();
            attack.ExpectChecked(before);

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-discord").ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-github").ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-link-afdian").ExpectCount(0);

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "01_home_dashboard.png");
            session.ArrangeWindow(MainWin, 40f, 40f, 680f, 760f);
            session.StepFrame(16);
            ExpectFullyVisible(session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-goto-acr"));
            ExpectFullyVisible(session.Locate(MainWin, UiWidgetRole.Button, idContains: "##home-hud-edit"));
            ExpectFullyVisible(enablePeers);
            session.CaptureWindow(MainWin, "01_home_narrow.png");
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 760f);
            session.StepFrame(4);

            enablePeers.Click();
            session.StepFrame(16);
            var peerDiscovery = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.waymark_peers_enabled")); // 启用查询与自动应答
            peerDiscovery.ExpectChecked(false);
            peerDiscovery.Click();
            peerDiscovery.ExpectChecked(true);
            var home = session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")); // 首页
            home.Click();
            session.StepFrame(16);
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("home.action_query_waymark_peers")).ExpectVisible(); // 查询同队AE用户

            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("home.action_open_settings")).Click(); // 打开宿主设置
            session.StepFrame(16);
            Require(session.MainWindow.SettingsShowing, "Home shortcut should show the host settings page");
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##system-data-tabs-0").ExpectChecked(true);
            peerDiscovery.Click();
            peerDiscovery.ExpectChecked(false);
            home.Click();
            session.StepFrame(2);
            Require(!session.MainWindow.SettingsShowing, "Home navigation should close the host settings page");
            enablePeers.ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "home-combat-status").ExpectVisible();
        });

        session.RecordStep("ActionsModule categorized cards, checkboxes, sliders, potions, and raise-scope combo", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.actions")).Click();
            session.StepFrame(18);
            var cr = session.Configuration.CombatRoutine;

            var catAction = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-action");
            var catItems = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-items");
            var catInterrupt = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-interrupt");
            var catRecovery = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-recovery");
            var catRaise = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-raise");

            catAction.ExpectChecked(false);
            catItems.ExpectChecked(false);
            catInterrupt.ExpectChecked(false);
            catRecovery.ExpectChecked(false);
            catRaise.ExpectChecked(false);
            // BossModReborn 联动已迁至「插件联动」菜单
            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##actions-cat-bmr").ExpectCount(0);
            session.CaptureWindow(MainWin, "02a_actions_overview.png");

            // 1. 动作使用与控制
            catAction.Click();
            catAction.ExpectChecked(true);

            var initialDisableInHighEnd = cr.DisableAutoActionsInHighEnd;
            var disableInHighEndCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.disable_auto_actions_in_high_end"));
            disableInHighEndCheckbox.Click();
            Require(cr.DisableAutoActionsInHighEnd == !initialDisableInHighEnd, "DisableAutoActionsInHighEnd did not flip after checkbox click");

            session.CaptureWindow(MainWin, "02b_actions_control_expanded.png");

            var initialStance = cr.AutoTankStance;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_tank_stance")).Click();
            Require(cr.AutoTankStance == !initialStance, "AutoTankStance did not flip after checkbox click");

            var initialAntiKnockback = cr.AutoAntiKnockback;
            var antiKnockbackCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_anti_knockback"));
            antiKnockbackCheckbox.Click();
            Require(cr.AutoAntiKnockback == !initialAntiKnockback, "AutoAntiKnockback did not flip after checkbox click");
            antiKnockbackCheckbox.Click();
            Require(cr.AutoAntiKnockback == initialAntiKnockback, "AutoAntiKnockback did not flip back after second click");
            var initialTrueNorth = cr.AutoTrueNorth;
            var trueNorthCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_true_north"));
            trueNorthCheckbox.Click();
            Require(cr.AutoTrueNorth == !initialTrueNorth, "AutoTrueNorth did not flip after checkbox click");
            trueNorthCheckbox.Click();
            Require(cr.AutoTrueNorth == initialTrueNorth, "AutoTrueNorth did not flip back after second click");

            disableInHighEndCheckbox.Click();
            Require(cr.DisableAutoActionsInHighEnd == initialDisableInHighEnd, "DisableAutoActionsInHighEnd did not flip back after second click");

            var initialAutos = cr.AutoAutos;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_autos")).Click();
            Require(cr.AutoAutos == !initialAutos, "AutoAutos did not flip after checkbox click");

            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_peloton")).Click();
            session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "##actions-bmr-skip-dash-112").ExpectCount(0);

            catAction.Click();
            catAction.ExpectChecked(false);

            // 2. 道具使用与控制（爆发药）
            catItems.Click();
            catItems.ExpectChecked(true);
            session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##actions-potion-dex")
                .SelectCombo(App.Loc("config.potion_entry", "Gemdraught of Dexterity (mock)", 710));
            Require(
                cr.PotionChoices.TryGetValue(PotionStat.Dexterity, out var pickedDexPotion)
                && pickedDexPotion == MockMemApiData.DexterityPotionItemId,
                $"Expected Dexterity potion {MockMemApiData.DexterityPotionItemId}, got {pickedDexPotion}");
            catItems.Click();
            catItems.ExpectChecked(false);

            // 3. 动作拦截与读条
            catInterrupt.Click();
            catInterrupt.ExpectChecked(true);
            var initialManual = cr.QueueManualActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.queue_manual")).Click();
            Require(cr.QueueManualActions == !initialManual, "QueueManualActions did not flip after checkbox click");

            var initialInterrupt = cr.AutoInterrupt;
            var interruptCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_interrupt"));
            interruptCheckbox.Click();
            Require(cr.AutoInterrupt == !initialInterrupt, "AutoInterrupt did not flip after checkbox click");
            interruptCheckbox.Click();
            Require(cr.AutoInterrupt == initialInterrupt, "AutoInterrupt did not flip back after second click");

            var initialCancelDead = cr.CancelCastOnDeadTarget;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.cancel_cast_on_dead_target")).Click();
            Require(cr.CancelCastOnDeadTarget == !initialCancelDead, "CancelCastOnDeadTarget did not flip after checkbox click");
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.cancel_cast_on_dead_target")).Click();
            Require(cr.CancelCastOnDeadTarget == initialCancelDead, "CancelCastOnDeadTarget did not flip back after second click");
            catInterrupt.Click();
            catInterrupt.ExpectChecked(false);

            // 4. 治疗与恢复控制
            catRecovery.Click();
            catRecovery.ExpectChecked(true);
            var initialLivingDead = cr.LivingDeadGuard;
            var livingDeadCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.living_dead_guard"));
            livingDeadCheckbox.ExpectVisible();
            session.StepFrame(4);
            session.CaptureWindow(MainWin, "02b_actions_recovery.png");
            livingDeadCheckbox.Click();
            Require(cr.LivingDeadGuard == !initialLivingDead, "LivingDeadGuard did not flip after checkbox click");
            session.StepFrame(4);
            session.CaptureWindow(MainWin, "02c_actions_recovery_enabled.png");
            livingDeadCheckbox.Click();
            Require(cr.LivingDeadGuard == initialLivingDead, "LivingDeadGuard did not flip back after second click");
            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("actions.second_wind_hp")).SetSlider("55");
            Require(cr.EffectiveSecondWindHpThresholdPercent == 55, $"Expected SecondWindHp=55, got {cr.EffectiveSecondWindHpThresholdPercent}");

            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("actions.bloodbath_hp")).SetSlider("45");
            Require(cr.EffectiveBloodbathHpThresholdPercent == 45, $"Expected BloodbathHp=45, got {cr.EffectiveBloodbathHpThresholdPercent}");

            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("actions.lucid_dreaming_mp")).SetSlider("65");
            Require(cr.EffectiveLucidDreamingMpThresholdPercent == 65, $"Expected LucidDreamingMp=65, got {cr.EffectiveLucidDreamingMpThresholdPercent}");
            catRecovery.Click();
            catRecovery.ExpectChecked(false);

            // 5. 复活使用与控制
            catRaise.Click();
            catRaise.ExpectChecked(true);
            if (!cr.AutoRaise)
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.auto_raise")).Click();
            Require(cr.AutoRaise, "AutoRaise should be enabled");

            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("actions.raise_scope"))
                .SelectCombo(App.Loc("actions.raise_scope_all_players"));
            Require(cr.RaiseScope == RaiseTargetScope.AllPlayers, $"Expected RaiseScope=AllPlayers, got {cr.RaiseScope}");

            var initialHardcast = cr.AllowHardcastRaise;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("actions.hardcast_raise")).Click();
            Require(cr.AllowHardcastRaise == !initialHardcast, "AllowHardcastRaise did not flip after click");
            catRaise.Click();
            catRaise.ExpectChecked(false);

            // 展开动作与道具卡片以截取展开态效果
            catAction.Click();
            catItems.Click();
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "02_actions_module.png");
        });

        session.RecordStep("TargetSelectorModule tabs, settings, duty rules, and scenes", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.target_selector")).Click();
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(16);
            var ts = session.Configuration.TargetSelector;

            // Tab 0：常规配置
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##target-selector-tabs-0").Click();
            session.StepFrame(16);

            var initialEnabled = ts.Enabled;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.enabled")).Click();
            Require(ts.Enabled == !initialEnabled, "TargetSelector.Enabled did not flip");

            var initialMarkers = ts.PrioritizeAttackMarkers;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.prioritize_attack_markers")).Click();
            Require(ts.PrioritizeAttackMarkers == !initialMarkers, "PrioritizeAttackMarkers did not flip");

            var initialIgnore = ts.ExcludeIgnoreMarkedTargets;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.exclude_ignore_markers")).Click();
            Require(ts.ExcludeIgnoreMarkedTargets == !initialIgnore, "ExcludeIgnoreMarkedTargets did not flip");

            var initialDummies = ts.ExcludeTrainingDummies;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.exclude_training_dummies")).Click();
            Require(ts.ExcludeTrainingDummies == !initialDummies, "ExcludeTrainingDummies did not flip");

            var allowUnengaged = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.deep_dungeon_unengaged"));
            allowUnengaged.ExpectChecked(false);
            allowUnengaged.Click();
            Require(ts.AllowUnengagedInDeepDungeon, "Deep dungeon fallback did not turn on");
            allowUnengaged.Click();
            Require(!ts.AllowUnengagedInDeepDungeon, "Deep dungeon fallback did not turn off");

            var initialKeep = ts.KeepCurrentTarget;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.keep_current_target")).Click();
            Require(ts.KeepCurrentTarget == !initialKeep, "KeepCurrentTarget did not flip");

            var initialDisableOnDeath = ts.DisableOnDeath;
            var disableOnDeathBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("target_selector.disable_on_death"));
            disableOnDeathBox.Click();
            Require(ts.DisableOnDeath == !initialDisableOnDeath, "DisableOnDeath did not flip");
            disableOnDeathBox.Click();
            Require(ts.DisableOnDeath == initialDisableOnDeath, "DisableOnDeath did not flip back");

            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("target_selector.priority"))
                .SelectCombo(App.Loc("target_selector.lowest_current_hp"));
            Require(ts.Priority == TargetSelectorPriority.LowestCurrentHp, $"Expected LowestCurrentHp, got {ts.Priority}");

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "03_target_selector.png");

            // Tab 1：副本特殊规则
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##target-selector-tabs-1").Click();
            session.StepFrame(16);

            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.windurst_alexander.name")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.meso_terminal.name")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.pilgrims_traverse.name")).ExpectVisible();
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "03_target_selector_duty_rules.png");

            // 七条规则中蔓德拉战队位于第五张卡片，滚动后再检查底部三条。
            var mainWin = session.RequireWindow(MainWin);
            session.Input.MoveMouse(mainWin.Pos + new System.Numerics.Vector2(mainWin.Size.X * 0.6f, mainWin.Size.Y * 0.5f));
            session.StepFrame(2);
            for (var i = 0; i < 8; i++)
            {
                session.Input.MouseWheel(-3f);
                session.StepFrame(4);
            }
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.mandragora_crew.name")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.titan_hard.name")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.enuo_extreme.name")).ExpectVisible();
            for (var i = 0; i < 8; i++)
            {
                session.Input.MouseWheel(3f);
                session.StepFrame(4);
            }

            session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##TargetSelectorDutySearch").Click();
            session.Input.TypeText(App.Loc("target_selector.duty_rules.titan_hard.name"));
            session.StepFrame(8);
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.titan_hard.name")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.meso_terminal.name")).ExpectNotVisible();

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##clear-##TargetSelectorDutySearch").Click();
            session.StepFrame(8);
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.duty_rules.meso_terminal.name")).ExpectVisible();

            // Tab 2：场景规则
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##target-selector-tabs-2").Click();
            session.StepFrame(16);
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.scenes.title")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("target_selector.guardrails.card_title")).ExpectVisible();
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "03_target_selector_scenes.png");

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##target-selector-tabs-0").Click();
            session.StepFrame(4);
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
            session.StepFrame(2);
        });

        session.RecordStep("AutomationModule master toggles, tree expansion, and action switches", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.automation")).Click();
            session.StepFrame(16);
            var duty = session.Configuration.DutyActions;

            // Tab 0：蜃景幻界新月岛
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##automation-tabs-0").Click();
            session.StepFrame(12);

            var initialAuto = duty.AutoUseOccultCrescentActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.occult_crescent.enabled")).Click();
            Require(duty.AutoUseOccultCrescentActions == !initialAuto, "AutoUseOccultCrescentActions did not flip");
            // 若总开关被切换为关闭，重新打开以启用下方辅助职业列表进行子项交互测试
            if (!duty.AutoUseOccultCrescentActions)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.occult_crescent.enabled")).Click();
                Require(duty.AutoUseOccultCrescentActions, "AutoUseOccultCrescentActions did not re-enable");
            }

            // 展开首个辅助职业卡片，验证动作开关及其使用条件直接可见（无需再展开第三层树节点）
            var firstJob = OccultCrescentCatalog.Jobs[0];
            session.Locate(MainWin, UiWidgetRole.TreeNode, label: App.Loc($"automation.phantom_job.{firstJob.RowId}")).Click();
            session.StepFrame(8);
            var firstAction = firstJob.Actions[0];
            var wasEnabled = duty.IsActionEnabled(firstAction.Id);
            var firstActionCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: "魔急救");
            firstActionCheckbox.ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("automation.phantom_options.hp_at_most")).ExpectVisible();
            firstActionCheckbox.Click();
            Require(duty.IsActionEnabled(firstAction.Id) == !wasEnabled, "Phantom action enabled flag did not toggle");
            if (duty.IsActionEnabled(firstAction.Id) != wasEnabled)
            {
                firstActionCheckbox.Click();
                Require(duty.IsActionEnabled(firstAction.Id) == wasEnabled, "Phantom action enabled flag did not restore");
            }

            session.StepFrame(12);
            session.CaptureWindow(MainWin, "04_automation_module.png");

            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("automation.collapse_all")).Click();
            session.StepFrame(6);
            firstActionCheckbox.ExpectCount(0);

            // Tab 1：特殊迷宫探索
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##automation-tabs-1").Click();
            session.StepFrame(16);

            var initialVariantMaster = duty.AutoUseVariantActions;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.variant_dungeon.enabled")).Click();
            Require(duty.AutoUseVariantActions == !initialVariantMaster, "AutoUseVariantActions did not flip");
            if (!duty.AutoUseVariantActions)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("automation.variant_dungeon.enabled")).Click();
                Require(duty.AutoUseVariantActions, "AutoUseVariantActions did not re-enable");
            }

            var firstVariant = VariantActionCatalog.UiActions[0];
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "04a_automation_variant_collapsed.png");
            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: $"variant-{firstVariant.ActionId}").Click();
            session.StepFrame(8);
            var wasVariantEnabled = duty.IsVariantActionEnabled(firstVariant.SettingsId);
            session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: $"variant-enable-{firstVariant.ActionId}").Click();
            Require(duty.IsVariantActionEnabled(firstVariant.SettingsId) == !wasVariantEnabled,
                "Variant action enabled flag did not toggle");
            if (!duty.IsVariantActionEnabled(firstVariant.SettingsId))
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: $"variant-enable-{firstVariant.ActionId}").Click();
                Require(duty.IsVariantActionEnabled(firstVariant.SettingsId), "Variant action did not re-enable");
            }

            session.StepFrame(12);
            session.CaptureWindow(MainWin, "04b_automation_variant_expanded.png");

            // 异闻的限量复活 II 默认不自动消耗，展开复活卡片并切换对应的显式开关。
            var raiseVariant = System.Array.Find(VariantActionCatalog.UiActions, action => action.ActionId == 29731);
            session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: $"variant-{raiseVariant.ActionId}").Click();
            session.StepFrame(6);
            var wasLimitedRaiseII = duty.VariantRaiseUseLimitedRaiseII;
            session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "variant-raise-limited").Click();
            Require(duty.VariantRaiseUseLimitedRaiseII == !wasLimitedRaiseII,
                "VariantRaiseUseLimitedRaiseII did not toggle");
            if (duty.VariantRaiseUseLimitedRaiseII != wasLimitedRaiseII)
            {
                session.Locate(MainWin, UiWidgetRole.Checkbox, idContains: "variant-raise-limited").Click();
                Require(duty.VariantRaiseUseLimitedRaiseII == wasLimitedRaiseII,
                    "VariantRaiseUseLimitedRaiseII did not restore");
            }

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##automation-tabs-0").Click();
            session.StepFrame(4);
        });

        session.RecordStep("OnlineDataModule tabs and source switcher", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.system")).Click(); // 系统与数据
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##system-data-tabs-1").Click(); // 在线数据
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##system-data-tabs-1").ExpectChecked(true);

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-1").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-2").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-3").Click();
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##online-data-tabs-0").Click();

            var source = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##OnlineActionSource");
            var tankActions = App.Loc("online_data.tank_death_sentence"); // 坦克死刑
            source.SelectCombo(tankActions);
            Require(source.ExpectVisible().ValueText == tankActions, "Tank action source was not selected");
            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "05_online_data.png");
        });

        session.RecordStep("IntegrationsModule IPC overview", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.integrations")).Click();
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(18);

            session.Locate(MainWin, UiWidgetRole.Card, idContains: "integrations-host-ipc").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "integrations-acr-ipc").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("integrations.ipc_autorotation_active")).ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("integrations.ipc_end_no_casting")).ExpectVisible();

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "05c_integrations_ipc.png");

            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
            session.StepFrame(2);
        });

        session.RecordStep("Appearance sliders preview changes and save on release", () =>
        {
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.interface")).Click();
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(18);

            // Tab 0：常规与效果
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-0").Click();
            session.StepFrame(16);
            session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-iface-language").ExpectVisible();
            CheckScaledSettings(session);

            CheckDrag(UiWidgetRole.SliderInt, "##sr-si-iface-dock-size", c => c.DockIconSize);
            CheckDrag(UiWidgetRole.SliderFloat, "##sr-sf-iface-glass-win", c => c.GlassOpacity);
            CheckDrag(UiWidgetRole.SliderFloat, "##sr-sf-iface-glass-panel", c => c.GlassPanelOpacity);
            CheckDrag(UiWidgetRole.SliderFloat, "##sr-sf-iface-glass-card", c => c.GlassCardOpacity);
            CheckDrag(UiWidgetRole.SliderFloat, "##sr-sf-iface-glass-blur", c => c.GlassBlur);
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##cfg-glass-reset").Click();

            session.Locate(MainWin, UiWidgetRole.SliderInt, idContains: "##sr-si-iface-dock-size").SetSlider("64"); // 悬浮图标大小
            session.StepFrame(2);
            Require(session.Configuration.DockIconSize == 64, "Dock icon size did not change");
            Require(SavedConfiguration().DockIconSize == 64, "Typed dock icon size did not persist");
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##sr-rst-iface-dock-size").Click(); // 重置大小
            Require(session.Configuration.DockIconSize == 48, "Dock icon size did not reset to 48");
            Require(SavedConfiguration().DockIconSize == 48, "Dock icon reset did not persist");

            void CheckDrag(UiWidgetRole role, string id, Func<Configuration, float> read)
            {
                var slider = session.Locate(MainWin, role, idContains: id);
                slider.Hover();
                var node = slider.ExpectVisible();
                var initial = read(SavedConfiguration());
                session.Input.MouseButton(ImGuiMouseButton.Left, true);
                session.StepFrame();
                session.Input.MoveMouse(node.Center - new Vector2(node.Width * 0.3f, 0f));
                session.StepFrame(2);
                var preview = read(session.Configuration);
                var duringDrag = read(SavedConfiguration());
                session.Input.MouseButton(ImGuiMouseButton.Left, false);
                session.StepFrame(2);
                Require(preview != initial, $"{id} did not preview the drag");
                Require(duringDrag == initial, $"{id} saved before release");
                Require(read(SavedConfiguration()) == preview, $"{id} did not save the final value on release");
            }
        });

        session.RecordStep("InterfaceModule tabs, appearance, capsule, overlay style, and positional settings", () =>
        {
            var cr = session.Configuration.CombatRoutine;
            var simulateHotbarCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("combat.simulate_hotbar_press")); // 热键栏模拟按键效果
            simulateHotbarCheckbox.ExpectChecked(true);
            Require(cr.SimulateHotbarPress, "SimulateHotbarPress should default to true");
            simulateHotbarCheckbox.Click();
            simulateHotbarCheckbox.ExpectChecked(false);
            Require(!cr.SimulateHotbarPress && !SavedCombatRoutineSettings().SimulateHotbarPress,
                "SimulateHotbarPress should persist false after clicking checkbox");
            simulateHotbarCheckbox.Click();
            simulateHotbarCheckbox.ExpectChecked(true);
            Require(cr.SimulateHotbarPress && SavedCombatRoutineSettings().SimulateHotbarPress,
                "SimulateHotbarPress should persist true after clicking checkbox again");

            var keepInScreenCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("config.keep_windows_in_screen")); // 窗口始终保持在屏幕内
            keepInScreenCheckbox.ExpectChecked(true);
            Require(session.Configuration.KeepWindowsInScreen && UiWindow.KeepInViewport,
                "KeepWindowsInScreen should default to true");

            session.ArrangeWindow(MainWin, 2000f, 1200f);
            var clampedBottomRight = session.RequireWindow(MainWin);
            Require(clampedBottomRight.Pos.X >= 0f && clampedBottomRight.Pos.Y >= 0f
                && clampedBottomRight.Pos.X + clampedBottomRight.Size.X <= 1440f
                && clampedBottomRight.Pos.Y + clampedBottomRight.Size.Y <= 900f,
                $"Expected window clamped inside viewport from (2000,1200), got {clampedBottomRight.Pos} size {clampedBottomRight.Size}");

            session.ArrangeWindow(MainWin, -200f, -100f);
            var clampedTopLeft = session.RequireWindow(MainWin);
            Require(clampedTopLeft.Pos.X >= 0f && clampedTopLeft.Pos.Y >= 0f
                && clampedTopLeft.Pos.X + clampedTopLeft.Size.X <= 1440f
                && clampedTopLeft.Pos.Y + clampedTopLeft.Size.Y <= 900f,
                $"Expected window clamped inside viewport from (-200,-100), got {clampedTopLeft.Pos} size {clampedTopLeft.Size}");

            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            keepInScreenCheckbox.Click();
            session.StepFrame(3);
            Require(!session.Configuration.KeepWindowsInScreen && !UiWindow.KeepInViewport,
                "KeepWindowsInScreen should turn off");

            session.ArrangeWindow(MainWin, -160f, 10f);
            var offscreenWin = session.RequireWindow(MainWin);
            Require(offscreenWin.Pos.X < -100f,
                $"Expected window to stay off-screen when KeepWindowsInScreen is off, got {offscreenWin.Pos}");

            keepInScreenCheckbox.Click();
            session.StepFrame(3);
            Require(session.Configuration.KeepWindowsInScreen && UiWindow.KeepInViewport,
                "KeepWindowsInScreen should turn back on");
            var pulledBackWin = session.RequireWindow(MainWin);
            Require(pulledBackWin.Pos.X >= 0f,
                $"Expected window pulled back into viewport when KeepWindowsInScreen is re-enabled, got {pulledBackWin.Pos}");

            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);

            var glassCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.glass_effect"));
            glassCheckbox.ExpectChecked(true);
            glassCheckbox.Click();
            session.StepFrame(3);
            Require(!session.Configuration.GlassEffect && !UiGlass.Enabled, "GlassEffect should turn off");
            simulateHotbarCheckbox.ExpectVisible();
            glassCheckbox.Click();
            session.StepFrame(3);
            Require(session.Configuration.GlassEffect && UiGlass.Enabled, "GlassEffect should turn back on");

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "06a_interface_general.png");

            session.ArrangeWindow(MainWin, 40f, 10f, 680f, 870f);
            session.StepFrame(16);
            ExpectFullyVisible(session.Locate(MainWin, UiWidgetRole.Button, idContains: "##interface-hud-edit"));
            for (var i = 0; i < 3; i++)
            {
                var tab = session.Locate(MainWin, UiWidgetRole.Tab, idContains: $"##interface-tabs-{i}");
                ExpectFullyVisible(tab);
                tab.Click();
                session.StepFrame(16);
                tab.ExpectChecked(true);
                if (i == 1)
                {
                    foreach (var id in new[] { "controls", "hotkeys", "capsule", "tank", "radar" })
                        ExpectFullyVisible(VisibilityCombo(session, id));
                    session.CaptureWindow(MainWin, "06a_overlay_visibility_narrow.png");
                }
            }
            session.CaptureWindow(MainWin, "06a_interface_narrow.png");
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(4);

            // Tab 1：浮层与胶囊
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-1").Click();
            session.StepFrame(20);
            CheckOverlayVisibility(session);

            var initialCapsule = session.Configuration.StatusCapsule ?? new StatusCapsuleSettings();
            var capsuleVisible = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("interface.capsule_visible"));
            capsuleVisible.ExpectChecked(initialCapsule.Visible);
            capsuleVisible.Click();
            Require((session.Configuration.StatusCapsule?.Visible ?? true) == !initialCapsule.Visible,
                "StatusCapsule.Visible did not flip");
            capsuleVisible.Click();
            Require((session.Configuration.StatusCapsule?.Visible ?? true) == initialCapsule.Visible,
                "StatusCapsule.Visible did not restore");

            var capsulePositionLocked = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("interface.capsule_position_locked"));
            capsulePositionLocked.ExpectChecked(initialCapsule.PositionLocked);
            capsulePositionLocked.Click();
            Require((session.Configuration.StatusCapsule?.PositionLocked ?? false) == !initialCapsule.PositionLocked,
                "StatusCapsule.PositionLocked did not flip");
            capsulePositionLocked.Click();
            Require((session.Configuration.StatusCapsule?.PositionLocked ?? false) == initialCapsule.PositionLocked,
                "StatusCapsule.PositionLocked did not restore");

            var capsuleCompact = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("interface.capsule_compact"));
            capsuleCompact.ExpectChecked(initialCapsule.Compact);
            if (initialCapsule.Compact)
                CheckCompactItemSettings(session, initialCapsule.CompactItems);
            capsuleCompact.Click();
            Require((session.Configuration.StatusCapsule?.Compact ?? false) == !initialCapsule.Compact,
                "StatusCapsule.Compact did not flip");
            if (!initialCapsule.Compact)
                CheckCompactItemSettings(session, initialCapsule.CompactItems);
            capsuleCompact.Click();
            Require((session.Configuration.StatusCapsule?.Compact ?? false) == initialCapsule.Compact,
                "StatusCapsule.Compact did not restore");

            var capsuleHideOverlays = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("interface.capsule_compact_hide_overlays"));
            capsuleHideOverlays.ExpectChecked(initialCapsule.CompactHidesOverlays);
            capsuleHideOverlays.Click();
            Require((session.Configuration.StatusCapsule?.CompactHidesOverlays ?? false) == !initialCapsule.CompactHidesOverlays,
                "StatusCapsule.CompactHidesOverlays did not flip");
            capsuleHideOverlays.Click();
            Require((session.Configuration.StatusCapsule?.CompactHidesOverlays ?? false) == initialCapsule.CompactHidesOverlays,
                "StatusCapsule.CompactHidesOverlays did not restore");

            var capsuleActivity = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("interface.capsule_activity_visible"));
            capsuleActivity.ExpectChecked(initialCapsule.ActivityCapsuleVisible);
            capsuleActivity.Click();
            Require((session.Configuration.StatusCapsule?.ActivityCapsuleVisible ?? true) == !initialCapsule.ActivityCapsuleVisible,
                "StatusCapsule.ActivityCapsuleVisible did not flip");
            capsuleActivity.Click();
            Require((session.Configuration.StatusCapsule?.ActivityCapsuleVisible ?? true) == initialCapsule.ActivityCapsuleVisible,
                "StatusCapsule.ActivityCapsuleVisible did not restore");

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##interface-capsule-reset").Click();
            Require(session.Configuration.StatusCapsule?.X is null && session.Configuration.StatusCapsule?.Y is null,
                "Reset capsule position should clear saved X/Y");

            session.Locate(MainWin, UiWidgetRole.SliderFloat, idContains: "##interface-capsule-scale").SetSlider("120");
            session.StepFrame(3);
            Require(MathF.Abs((session.Configuration.StatusCapsule?.Scale ?? 0f) - 1.2f) < 0.02f,
                $"StatusCapsule.Scale should be ~1.2, got {session.Configuration.StatusCapsule?.Scale}");

            session.Locate(MainWin, UiWidgetRole.SliderFloat, idContains: "##interface-capsule-bg-alpha").SetSlider("40");
            session.StepFrame(3);
            Require(MathF.Abs((session.Configuration.StatusCapsule?.BackgroundAlpha ?? -1f) - 0.4f) < 0.02f,
                $"StatusCapsule.BackgroundAlpha should be ~0.4, got {session.Configuration.StatusCapsule?.BackgroundAlpha}");

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##interface-capsule-reset-style").Click();
            session.StepFrame(3);
            Require(MathF.Abs((session.Configuration.StatusCapsule?.Scale ?? 0f) - StatusCapsuleSettings.DefaultScale) < 0.01f
                    && MathF.Abs((session.Configuration.StatusCapsule?.BackgroundAlpha ?? -1f) - StatusCapsuleSettings.DefaultBackgroundAlpha) < 0.01f,
                "Reset capsule appearance should restore default Scale and BackgroundAlpha");

            var overlayDefaults = session.Configuration.OverlayStyle;
            var activeUi = session.Rotations.Snapshot.CurrentRotation?.Ui;
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "interface-overlay-style").ExpectVisible();
            session.StepFrame(2);
            session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("combat.hub_icon_size")).SetSlider("52");
            Require(overlayDefaults.IconSize == 52f, $"Expected OverlayStyle.IconSize=52, got {overlayDefaults.IconSize}");
            if (activeUi is not null)
                Require(activeUi.OverlayLayout.IconSize == 52f, $"Expected active session IconSize=52, got {activeUi.OverlayLayout.IconSize}");
            var clickthroughCheckbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("combat.overlay_clickthrough"));
            var initialClickthrough = overlayDefaults.Clickthrough;
            clickthroughCheckbox.Click();
            Require(overlayDefaults.Clickthrough == !initialClickthrough, "OverlayStyle.Clickthrough did not flip");
            if (activeUi is not null)
                Require(activeUi.OverlayLayout.Clickthrough == !initialClickthrough, "Active session Clickthrough did not sync immediately");
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##cfg-overlay-reset-pos").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##cfg-overlay-reset-pos").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##cfg-style-reset").Click();
            Require(overlayDefaults.IconSize == OverlayLayoutLimits.DefaultIconSize && !overlayDefaults.Clickthrough,
                "OverlayStyle reset did not restore built-in defaults");
            if (activeUi is not null)
                Require(activeUi.OverlayLayout.IconSize == OverlayLayoutLimits.DefaultIconSize && !activeUi.OverlayLayout.Clickthrough,
                    "OverlayStyle reset did not sync built-in defaults to active session");

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "06b_interface_overlay.png");

            // Tab 2：身位与辅助
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-2").Click();
            session.StepFrame(20);

            var indicator = session.Locate(MainWin, UiWidgetRole.Checkbox,
                label: App.Loc("combat.show_melee_positional_indicator")); // 近战身位提示器
            indicator.ExpectChecked(false);
            var mode = PositionalField(UiWidgetRole.Combo, "style"); // 身位提示样式
            Require(cr.MeleePositionalStyle.Mode == MeleePositionalMode.Sector, "Expected sector fill by default");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(12);
            session.CaptureWindow(MainWin, "06c_interface_positional_defaults.png");

            mode.SelectCombo(App.Loc("combat.melee_positional_style_arc")); // 环形进度
            Require(SavedStyle().Mode == MeleePositionalMode.Arc, "Arc selection was not saved");
            mode.SelectCombo(App.Loc("combat.melee_positional_style_static")); // 无进度
            PositionalField(UiWidgetRole.SliderFloat, "size").SetSlider("150"); // 身位提示大小
            PositionalField(UiWidgetRole.SliderFloat, "aligned_opacity").SetSlider("50"); // 已到位透明度
            PositionalField(UiWidgetRole.SliderFloat, "adjust_opacity").SetSlider("75"); // 需调整透明度
            PositionalField(UiWidgetRole.SliderFloat, "thickness").SetSlider("4"); // 线条粗细
            PositionalField(UiWidgetRole.ColorEdit, "aligned_color").SetSlider("0"); // 已到位颜色
            PositionalField(UiWidgetRole.ColorEdit, "adjust_color").SetSlider("255"); // 需调整颜色
            var style = SavedStyle();
            Require(style is { Mode: MeleePositionalMode.Static, SizeScale: 1.5f, AlignedOpacity: 0.5f,
                AdjustOpacity: 0.75f, LineThickness: 4f } && style.Tint(true).X == 0f && style.Tint(false).X == 1f,
                "Mode, size, colors, opacities and thickness should persist separately");

            EditPen("border", s => s.Border); // 独立边框
            ScrollRightPaneDown(8);
            EditPen("attack_range", s => s.AttackRange); // 目标攻击范围
            PositionalField(UiWidgetRole.Checkbox, "gibbon_range").ExpectCount(0); // 长臂猿范围
            PositionalField(UiWidgetRole.Checkbox, "attack_range").Click();
            ScrollRightPaneDown(8);
            EditPen("gibbon_range", s => s.GibbonRange); // 长臂猿范围
            PositionalField(UiWidgetRole.Checkbox, "gibbon_range").Click();
            ScrollRightPaneDown(8);
            PositionalField(UiWidgetRole.SliderFloat, "gibbon_range_extra_distance").SetSlider("4"); // 增加距离
            Require(SavedStyle().GibbonRangeExtraDistance == 4f, "Extra distance should persist");
            PositionalField(UiWidgetRole.Checkbox, "gibbon_range").Click();
            Require(SavedStyle() is { GibbonRange.Enabled: false, GibbonRangeExtraDistance: 4f },
                "Disabling gibbon range should keep its extra distance");
            var selfHeight = PositionalField(UiWidgetRole.Checkbox, "range_ring_self_height"); // 以自身高度绘制范围圈
            selfHeight.ExpectChecked(true);
            selfHeight.Click();
            selfHeight.ExpectChecked(false);
            Require(!SavedStyle().RangeRingAtPlayerHeight, "Drawing range rings at player height should persist false");
            var hideRanged = PositionalField(UiWidgetRole.Checkbox, "range_ring_hide_ranged"); // 远程职业不显示范围圈
            hideRanged.ExpectChecked(true);
            hideRanged.Click();
            hideRanged.ExpectChecked(false);
            Require(!SavedStyle().HideRangeRingsForRanged, "Hiding range rings for ranged jobs should persist false");
            ScrollRightPaneDown(8);
            EditPen("player_point", s => s.PlayerPoint); // 玩家判定点
            PositionalField(UiWidgetRole.Checkbox, "player_point").Click();
            ScrollRightPaneDown(8);
            PositionalField(UiWidgetRole.Checkbox, "player_point_combat_only").Click(); // 仅在战斗中显示
            var autoColor = PositionalField(UiWidgetRole.Checkbox, "player_point_auto_color"); // 自动改变颜色
            autoColor.ExpectChecked(true);
            autoColor.Click();
            autoColor.ExpectChecked(false);
            Require(SavedStyle() is { PlayerPoint.Enabled: true, PlayerPointCombatOnly: true,
                    PlayerPointAutoColor: false, RangeRingAtPlayerHeight: false, HideRangeRingsForRanged: false },
                "Player marker, combat-only, auto-color, player-height and hide-ranged settings should persist");
            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "06d_interface_positional_style.png");

            // 切回顶部确认开关与恢复默认样式交互
            ScrollRightPaneUp(16);
            indicator.Click();
            indicator.ExpectChecked(true);
            Require(cr.ShowMeleePositionalIndicator && SavedStyle().Mode == MeleePositionalMode.Static,
                "Indicator switch and selected mode should both persist");
            ScrollRightPaneDown(16);
            PositionalField(UiWidgetRole.Button, "reset").Click(); // 恢复默认
            var restored = SavedStyle();
            Require(cr.ShowMeleePositionalIndicator && restored is
                { Mode: MeleePositionalMode.Sector, SizeScale: 1f, AlignedOpacity: 0.24f, AdjustOpacity: 0.24f,
                    LineThickness: 2f, GibbonRangeExtraDistance: 2f, PlayerPointAutoColor: true,
                    RangeRingAtPlayerHeight: true, HideRangeRingsForRanged: true }
                && !restored.PlayerPoint.Enabled && !restored.PlayerPointCombatOnly && !restored.HasRangeRing
                && !restored.HasGibbonRange,
                "Reset should restore default appearance and keep the indicator enabled");
            ScrollRightPaneUp(16);
            indicator.Click();
            indicator.ExpectChecked(false);

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##interface-tabs-0").Click();
            session.StepFrame(4);
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
            session.StepFrame(2);

            UiLocator PositionalField(UiWidgetRole role, string key) =>
                session.Locate(MainWin, role, label: App.Loc("combat.melee_positional_" + key));

            void ScrollRightPaneDown(int notches)
            {
                var mainWin = session.RequireWindow(MainWin);
                session.Input.MoveMouse(mainWin.Pos + new System.Numerics.Vector2(mainWin.Size.X * 0.6f, mainWin.Size.Y * 0.5f));
                session.StepFrame(2);
                for (var i = 0; i < notches; i++)
                {
                    session.Input.MouseWheel(-3f);
                    session.StepFrame(4);
                }
            }

            void ScrollRightPaneUp(int notches)
            {
                var mainWin = session.RequireWindow(MainWin);
                session.Input.MoveMouse(mainWin.Pos + new System.Numerics.Vector2(mainWin.Size.X * 0.6f, mainWin.Size.Y * 0.5f));
                session.StepFrame(2);
                for (var i = 0; i < notches; i++)
                {
                    session.Input.MouseWheel(3f);
                    session.StepFrame(4);
                }
            }

            void EditPen(string key, Func<MeleePositionalStyle, MeleePositionalPen> savedPen)
            {
                var check = PositionalField(UiWidgetRole.Checkbox, key);
                var color = PositionalField(UiWidgetRole.ColorEdit, key + "_color");
                check.ExpectChecked(false);
                color.ExpectCount(0);
                check.Click();
                ScrollRightPaneDown(6);
                color.SetSlider("0");
                PositionalField(UiWidgetRole.SliderFloat, key + "_opacity").SetSlider("60");
                PositionalField(UiWidgetRole.SliderFloat, key + "_thickness").SetSlider("3");
                Require(savedPen(SavedStyle()) is { Enabled: true, Opacity: 0.6f, Thickness: 3f }
                    && savedPen(SavedStyle()).Tint().X == 0f, $"Custom pen was not saved for {key}");
                check.Click();
                color.ExpectCount(0);
                Require(savedPen(SavedStyle()) is { Enabled: false, Opacity: 0.6f, Thickness: 3f },
                    $"Disabling {key} should keep its appearance");
            }
        });

        session.RecordStep("DutyFlowModule controls", () =>
        {
            // DutyFlowModule: pure-JSON duty automation toggle & food selector
            var dutyFlow = session.Configuration.DutyFlow;
            var initialDutyFlowEnabled = dutyFlow.Enabled;
            var savedFlowsDir = dutyFlow.CustomFlowsDirectory;
            var tempFlowsDir = Directory.CreateTempSubdirectory("ae4-ui-dutyflow-").FullName;
            File.WriteAllText(Path.Combine(tempFlowsDir, "1040.flow.json"), """
                { "schemaVersion": 1, "territoryId": 1040, "contentFinderConditionId": 6, "dutyKey": "ui_test_arr",
                  "displayName": "Sastasha (UI)", "minLevel": 28, "partySize": 4,
                  "supportsDutySupport": true, "supportsTrust": false, "supportsDutyFinder": true,
                  "nodes": [ { "id": "p1", "kind": "PullAnchor", "position": { "x": 1, "y": 1, "z": 0 } } ] }
                """);
            File.WriteAllText(Path.Combine(tempFlowsDir, "837.flow.json"), """
                { "schemaVersion": 1, "territoryId": 837, "contentFinderConditionId": 676, "dutyKey": "ui_test_shb",
                  "displayName": "Holminster Switch (UI)", "minLevel": 71, "partySize": 4,
                  "supportsDutySupport": true, "supportsTrust": true, "supportsDutyFinder": true,
                  "nodes": [ { "id": "p1", "kind": "PullAnchor", "position": { "x": 1, "y": 1, "z": 0 } } ] }
                """);
            File.WriteAllText(Path.Combine(tempFlowsDir, "1193.flow.json"), """
                { "schemaVersion": 1, "territoryId": 1193, "contentFinderConditionId": 980, "dutyKey": "ui_test_dt",
                  "displayName": "Vanguard (UI)", "minLevel": 100, "partySize": 4,
                  "supportsDutySupport": true, "supportsTrust": true, "supportsDutyFinder": true,
                  "nodes": [ { "id": "p1", "kind": "PullAnchor", "position": { "x": 1, "y": 1, "z": 0 } } ] }
                """);
            var savedDutyTerritory = session.World.TerritoryId;
            var savedDutyEncounter = session.World.Encounter;
            var savedDutyPlayer = session.World.Player;
            var mockDutyControl = App.Resolve<IMemApiDutyControl>() as MockMemApiDutyControl;
            var savedAutoReady = mockDutyControl?.AutoReadyOnQueue ?? true;
            var savedMockIlvl = mockDutyControl?.MockAverageItemLevel ?? 0;
            var addedLevelingDuty = mockDutyControl?.LevelingDungeons.Add(6u) == true;
            var mockNav = App.Resolve<IMemApiNavigation>() as MockMemApiNavigation;
            var savedNavexAvailable = mockNav?.IsAvailable ?? true;
            if (mockDutyControl is not null)
                mockDutyControl.AutoReadyOnQueue = false;
            session.World.Declare(SimulatedActionSpec.Item(MockMemApiData.DefaultFoodItemId, recastMs: 5_000f, animationLockMs: 600f));
            session.World.SetHeader(132u, 1);
            session.World.SetEncounter(default(EncounterSnapshot) with { InCombat = false, IsPvp = false, DutyState = DutyState.None });
            try
            {
                var dutyService = App.Resolve<DutyFlowService>();
                dutyFlow.CustomFlowsDirectory = string.Empty;
                dutyService.RequestAvailableFlowsRefresh(forceReload: true);
                dutyService.WaitForPendingPreviewFlows();

                session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.dutyflow")).Click();
                session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
                session.StepFrame(18);

                // 先在自由模式下确认：仅内置配置时来源分组页签隐藏；再引入自定义测试目录切回自动升级模式。
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-mode-tabs-1").Click();
                session.StepFrame(8);
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-0").ExpectNotVisible();
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-mode-tabs-0").Click();
                session.StepFrame(8);

                dutyFlow.CustomFlowsDirectory = tempFlowsDir;
                dutyService.RequestAvailableFlowsRefresh(forceReload: true);
                dutyService.WaitForPendingPreviewFlows();

                // 默认处于自动升级模式：将测试角色设为 Lv 75（未满级）后验证核心卡片、启动/中止与 Navex 缺失门控。
                session.World.SetPlayer(session.World.Player with { Level = 75 });
                if (mockDutyControl is not null)
                    mockDutyControl.MockAverageItemLevel = 420;
                session.StepFrame(8);

                var runPlan = dutyFlow.GetActiveRunPlan();
                var coreCardNode = session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_core_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_plan_card").ExpectVisible();

                var startBtn = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-start");
                session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("dutyflow.navex_missing")).ExpectNotVisible();
                var startNode = startBtn.ResolveOne();
                Require(startNode.Enabled, "DutyFlow start button should be enabled when Navex is available");
                var startOffsetX = startNode.Min.X - coreCardNode.Min.X;
                var coreCardWidth = coreCardNode.Max.X - coreCardNode.Min.X;
                Require(
                    startOffsetX >= 0f && startOffsetX < coreCardWidth * 0.35f,
                    $"DutyFlow start button should be left-aligned inside core card (offsetX={startOffsetX:F1}, cardW={coreCardWidth:F1})");
                startBtn.Click();
                session.StepFrame(4);
                Require(dutyFlow.Enabled, "DutyFlow.Enabled did not flip true after Start click");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-core-abort").Click();
                session.StepFrame(4);
                Require(!dutyFlow.Enabled, "DutyFlow.Enabled did not restore false after Abort click");

                if (mockNav is not null)
                {
                    mockNav.IsAvailable = false;
                    session.StepFrame(6);
                    session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("dutyflow.navex_missing")).ExpectVisible();
                    Require(!startBtn.ResolveOne().Enabled, "DutyFlow start button should be disabled when Navex is unavailable");
                    session.CaptureWindow(MainWin, "05d_dutyflow_no_navex.png");

                    mockNav.IsAvailable = true;
                    session.StepFrame(6);
                    session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("dutyflow.navex_missing")).ExpectNotVisible();
                    Require(startBtn.ResolveOne().Enabled, "DutyFlow start button should re-enable after Navex becomes available");
                }

                // 验证自动升级模式（默认满级 100）：目标等级输入与快捷档位芯片双向切换，并截图保留自动升级主界面。
                session.StepFrame(4);
                Require(runPlan.SelectionMode == DutySelectionMode.AutoByLevel, $"Expected AutoByLevel default mode, got {runPlan.SelectionMode}");
                Require(runPlan.AutoLevelTargetLevel == DutyRunPlan.DefaultMaxLevel, $"Expected default AutoLevelTargetLevel 100, got {runPlan.AutoLevelTargetLevel}");

                var targetLevelInput = session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.auto_level_target_level"));
                targetLevelInput.Fill("90");
                Require(runPlan.AutoLevelTargetLevel == 90, $"Expected AutoLevelTargetLevel 90, got {runPlan.AutoLevelTargetLevel}");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-cap-100").Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelTargetLevel == 100, $"Expected AutoLevelTargetLevel 100 after cap chip click, got {runPlan.AutoLevelTargetLevel}");

                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(MainWin, "05d_dutyflow_autolevel.png");

                var jobsToggle = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.jobs.enabled"));
                jobsToggle.Click();
                session.StepFrame(8);
                var jobPicker = session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("dutyflow.jobs.add"));
                jobPicker.SelectCombo(JobLocalization.GetDisplayName(JobId.Bard));
                session.StepFrame(8);
                Require(runPlan.LevelJobs is [{ TargetLevel: 0 }], "New jobs should inherit the shared level");
                var custom = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.jobs.override"));
                custom.Click();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.jobs.target")).Fill("85");
                Require(SavedConfiguration().DutyFlow.GetActiveRunPlan().LevelJobs is [{ TargetLevel: 85 }],
                    "The per-job target did not persist");
                session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.jobs.shared")).Fill("90");
                Require(runPlan.LevelJobs[0].TargetLevel == 85, "Shared level changed an overridden target");
                custom.Click();
                session.StepFrame(6);
                Require(runPlan.LevelJobs[0].ResolveTarget(runPlan.AutoLevelTargetLevel) == 90, "Reset did not restore shared level");
                Require(SavedConfiguration().DutyFlow.GetActiveRunPlan().LevelJobs is [{ TargetLevel: 0 }],
                    "Resetting the job to the shared target did not persist");
                custom.Click();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.jobs.target")).Fill("85");
                jobPicker.SelectCombo(JobLocalization.GetDisplayName(JobId.BlackMage));
                session.StepFrame(8);
                Require(runPlan.LevelJobs is [{ TargetLevel: 85 }, { TargetLevel: 0 }], "Unexpected job order or overrides");
                session.Input.MoveMouse(new Vector2(650f, 600f));
                session.StepFrame(4);
                session.Input.MouseWheel(-3f);
                session.StepFrame(10);
                session.CaptureWindow(MainWin, "05d_dutyflow_job_queue.png");
                session.Input.MouseWheel(3f);
                session.StepFrame(10);
                jobsToggle.Click();
                runPlan.LevelJobs.Clear();
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-cap-100").Click();
                session.StepFrame(8);

                // 切到自由模式：验证多来源分组、重复次数与干净副本选择列表。
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-mode-tabs-1").Click();
                session.StepFrame(8);
                Require(runPlan.SelectionMode == DutySelectionMode.SpecificDuty, $"Expected SpecificDuty in Free Mode, got {runPlan.SelectionMode}");

                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-0").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-1").ExpectVisible();

                var initialRunCount = runPlan.TargetRunCount;
                var runCountInput = session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.run_count"));
                runCountInput.Fill("25");
                Require(runPlan.TargetRunCount == 25, $"DutyFlow run count expected 25 after Fill(\"25\"), got {runPlan.TargetRunCount}");
                runCountInput.Fill("0");
                Require(runPlan.TargetRunCount == 0, $"DutyFlow run count expected 0 after Fill(\"0\"), got {runPlan.TargetRunCount}");
                runCountInput.Fill("-9a9");
                Require(runPlan.TargetRunCount == 99, $"DutyFlow run count expected 99 after Fill(\"-9a9\"), got {runPlan.TargetRunCount}");
                runCountInput.Fill("123");
                Require(runPlan.TargetRunCount == 12, $"DutyFlow run count expected 12 after Fill(\"123\"), got {runPlan.TargetRunCount}");
                runCountInput.Fill("");
                Require(runPlan.TargetRunCount == 0, $"DutyFlow run count expected 0 after Fill(\"\"), got {runPlan.TargetRunCount}");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-runs-3").Click();
                session.StepFrame(4);
                Require(runPlan.TargetRunCount == 3, $"DutyFlow run count expected 3 after preset chip click, got {runPlan.TargetRunCount}");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-runs-inf").Click();
                session.StepFrame(4);
                Require(runPlan.TargetRunCount == 0, $"DutyFlow run count expected 0 after infinite chip click, got {runPlan.TargetRunCount}");
                runCountInput.Fill(initialRunCount.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Require(runPlan.TargetRunCount == initialRunCount, $"DutyFlow run count failed to restore to {initialRunCount}, got {runPlan.TargetRunCount}");

                // 副本内开箱的两类开关互相独立，每次点击后从磁盘验证，最后恢复初值。
                var bossChests = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.chests.boss")); // Boss 宝箱
                var nonBossChests = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.chests.non_boss")); // 非 Boss 宝箱
                var initialBoss = runPlan.OpenBossChests;
                var initialNonBoss = runPlan.OpenNonBossChests;
                var initialLootRule = runPlan.LootRule;
                var initialRestock = runPlan.LoopOptions.RestockPhases;
                void CheckDutyChests(bool boss, bool nonBoss)
                {
                    bossChests.ExpectChecked(boss);
                    nonBossChests.ExpectChecked(nonBoss);
                    var saved = SavedConfiguration().DutyFlow.GetActiveRunPlan();
                    Require(runPlan.OpenBossChests == boss && runPlan.OpenNonBossChests == nonBoss &&
                        saved.OpenBossChests == boss && saved.OpenNonBossChests == nonBoss,
                        "Duty chest settings did not persist independently");
                    Require(saved.LootRule == initialLootRule && saved.LoopOptions.RestockPhases == initialRestock,
                        "Duty chest settings changed rolling or restocking");
                }

                bossChests.ScrollIntoView();
                session.StepFrame(4);
                Require(MathF.Abs(bossChests.ExpectVisible().Center.Y - nonBossChests.ExpectVisible().Center.Y) < 2f,
                    "Duty chest switches should share a row at the standard window width");
                bossChests.Click();
                CheckDutyChests(!initialBoss, initialNonBoss);
                nonBossChests.Click();
                CheckDutyChests(!initialBoss, !initialNonBoss);
                bossChests.Click();
                CheckDutyChests(initialBoss, !initialNonBoss);
                nonBossChests.Click();
                CheckDutyChests(initialBoss, initialNonBoss);
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(12);
                session.CaptureWindow(MainWin, "05d_dutyflow_chests.png");

                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_maintenance_card").ScrollIntoView();
                session.StepFrame(6);
                // 食物随阶段独立设置。通过补给行展开，而非直接操作配置。
                var loop = runPlan.LoopOptions;
                var betweenFood = loop.Settings(DutyLoopPhase.Between).FoodItemId;
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-pick-food").Click();
                session.StepFrame(6);
                var foodCombo = session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("dutyflow.food"));
                foodCombo.SelectCombo("Clam Chowder (mock)");
                Require(loop.Settings(DutyLoopPhase.Before).FoodItemId == MockMemApiData.DefaultFoodItemId
                    && (loop.FoodPhases & DutyLoopPhase.Before) != 0, "DutyFlow food selection did not enable the first phase");
                Require(loop.Settings(DutyLoopPhase.Between).FoodItemId == betweenFood, "DutyFlow food selection affected another phase");
                foodCombo.SelectCombo(App.Loc("dutyflow.food_off"));
                Require(loop.Settings(DutyLoopPhase.Before).FoodItemId == 0u
                    && (loop.FoodPhases & DutyLoopPhase.Before) == 0, "DutyFlow food selection did not clear back to none");

                // 三个阶段均提供单次维护入口，模拟器没有已登录角色，不能执行真实动作。
                var runPhase = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-run-phase");
                Require(!runPhase.ExpectVisible().Enabled, "Maintenance must stay disabled without a logged-in character");
                var timing = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-timing");
                var timeout = session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.loop.timeout"));
                var delay = session.Locate(MainWin, UiWidgetRole.TextInput, label: App.Loc("dutyflow.loop.delay"));
                timeout.ExpectCount(0);
                timing.Click();
                timeout.ExpectCount(1);
                delay.ExpectCount(0);
                timing.Click();
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-loop-phase-1").Click();
                session.StepFrame(6);
                Require(!runPhase.ExpectVisible().Enabled, "Between-run maintenance should be unavailable in the simulator");

                // 计时默认折叠。只有循环间可编辑两轮间隔，阶段超时彼此独立。
                timeout.ExpectCount(0);
                delay.ExpectCount(0);
                timing.Click();
                Require(loop.BetweenDelaySec == 0, "A fresh plan should not add a delay between runs");
                delay.Fill("7");
                Require(loop.BetweenDelaySec == 7, "Between-run delay did not update");
                delay.Fill("0");
                Require(loop.BetweenDelaySec == 0, "Between-run delay could not be reset to zero");
                var initialTimeout = loop.Settings(DutyLoopPhase.Between).TimeoutSec;
                var firstTimeout = loop.Settings(DutyLoopPhase.Before).TimeoutSec;
                timeout.Fill("135");
                Require(loop.Settings(DutyLoopPhase.Between).TimeoutSec == 135
                    && loop.Settings(DutyLoopPhase.Before).TimeoutSec == firstTimeout, "Maintenance timeout leaked into another phase");
                timeout.Fill(initialTimeout.ToString(System.Globalization.CultureInfo.InvariantCulture));
                Require(loop.Settings(DutyLoopPhase.Between).TimeoutSec == initialTimeout, "Maintenance timeout did not restore");
                timing.Click();
                delay.ExpectCount(0);
                timeout.ExpectCount(0);

                // 动作名与实际执行插件分开显示，插件不可用也不改变复选框的名称。
                foreach (var key in new[] { "dutyflow.loop.delivery", "dutyflow.loop.exchange" })
                {
                    var action = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc(key)).ExpectVisible();
                    Require(!action.Label.Contains("CrossSort", StringComparison.OrdinalIgnoreCase)
                        && !action.Label.Contains("AutoRetainer", StringComparison.OrdinalIgnoreCase),
                        $"Provider name leaked into {key}");
                }
                // 没有执行插件也能预设本阶段的黑名单。编辑名单不能启动交装。
                var companyRow = session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.company"));
                companyRow.Click();
                session.StepFrame(6);
                var gear = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-gear-search");
                var block = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-turn-add");
                var between = loop.Settings(DutyLoopPhase.Between);
                var deliveryPhases = loop.TurnInPhases;
                gear.Fill("yytls");
                session.StepFrame(5);
                session.CaptureWindow(MainWin, "05d_dutyflow_gear_matches.png");
                gear.Fill("34815");
                block.ExpectCount(0);
                gear.Fill("xianghuan");
                block.ExpectCount(2);
                gear.Fill("YYTLSYDXH");
                block.ExpectCount(1);
                block.Click();
                session.StepFrame(4);
                Require(between.TurnInBlacklist.SequenceEqual(new uint[] { 34815 }) &&
                    loop.Settings(DutyLoopPhase.Before).TurnInBlacklist.Count == 0 &&
                    loop.Settings(DutyLoopPhase.After).TurnInBlacklist.Count == 0,
                    "The delivery blacklist must affect only the edited phase");
                gear.Fill("御敌项环");
                Require(!block.ExpectVisible().Enabled, "Duplicated delivery exclusions should be disabled");
                var unblock = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-remove");
                gear.Fill("xianghuan");
                unblock.ScrollIntoView();
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(MainWin, "05d_dutyflow_blacklist.png");
                CheckExchangeSearch(session, loop);
                unblock.Click();
                Require(between.TurnInBlacklist.Count == 0 && loop.TurnInPhases == deliveryPhases,
                    "Removing an exclusion must not enable delivery");
                gear.Fill("");
                companyRow.Click();
                CheckInventoryRules(session, loop);
                session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("dutyflow.loop.slots")).ScrollIntoView();
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(MainWin, "05d_dutyflow_between.png");
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-loop-phase-2").Click();
                session.StepFrame(6);
                Require(!runPhase.ExpectVisible().Enabled, "After-run maintenance should be unavailable in the simulator");
                timing.Click();
                timeout.ExpectCount(1);
                delay.ExpectCount(0);
                timing.Click();
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-pick-food").ExpectCount(0);
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.notify")).ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-loop-phase-3").Click();
                session.StepFrame(6);
                runPhase.ExpectCount(0);
                session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.loop.stop_enabled")).ExpectVisible();
                CheckCollectionSources(session, runPlan);
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-add-blue").ScrollIntoView();
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(MainWin, "05d_dutyflow_stops.png");
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-loop-phase-0").Click();
                session.StepFrame(6);

                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-1").ScrollIntoView();
                session.StepFrame(6);
                // 切到「自定义」来源分组页签，验证 3 个测试副本与资料片分组筛选、搜索与选择
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-1").Click();
                session.StepFrame(6);

                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1040").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-837").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").ExpectVisible();

                // 切到 5.0 资料片（tab 索引 4）
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-exp-tabs-4").Click();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-837").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1040").ExpectNotVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").ExpectNotVisible();

                // 切回「全部」（tab 索引 0）
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-exp-tabs-0").Click();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1040").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").ExpectVisible();

                // 按 dutyKey 搜索 7.0 副本并选中
                var dutySearch = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-duty-search");
                dutySearch.Fill("ui_test_dt");
                session.StepFrame(4);
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1040").ExpectNotVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").Click();
                session.StepFrame(4);
                Require(
                    runPlan.SelectionMode == DutySelectionMode.SpecificDuty
                    && runPlan.TargetTerritoryId == 1193u
                    && runPlan.TargetDutyKey == "ui_test_dt"
                    && string.Equals(runPlan.TargetSourceId, DutyFlowSourceGroup.CustomSourceId, StringComparison.OrdinalIgnoreCase),
                    $"Clicking persistent duty row did not update runPlan: mode={runPlan.SelectionMode}, territory={runPlan.TargetTerritoryId}, key={runPlan.TargetDutyKey}, source={runPlan.TargetSourceId}");

                // 清空搜索后 3 个副本均重新出现，且选中态保持
                dutySearch.Fill("");
                session.StepFrame(4);
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1040").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-837").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Selectable, idContains: "##flow-1193").ExpectChecked(true);

                // 截图保留重设计后的自由模式界面（滚回模式页签顶部，完整展示模式切换、已选副本、重复次数与资料片分组选择器）
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-mode-tabs-1").ScrollIntoView();
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(MainWin, "05d_dutyflow.png");

                // 切回自动升级模式，验证可选「自定义候选池」折叠卡双向交互（展开、选副本、排序、移除、清空与收起）
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-mode-tabs-0").Click();
                session.StepFrame(8);
                Require(runPlan.SelectionMode == DutySelectionMode.AutoByLevel, $"Expected AutoByLevel mode after switching tab, got {runPlan.SelectionMode}");

                var poolToggle = session.Locate(MainWin, UiWidgetRole.TreeNode, idContains: "##df-auto-level-pool-card");
                poolToggle.ScrollIntoView();
                poolToggle.Click();
                session.StepFrame(6);

                var pickerToggle = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-toggle-picker");
                pickerToggle.Click();
                session.StepFrame(6);
                var pickerSearch = session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-duty-search");
                pickerSearch.ScrollIntoView();
                session.StepFrame(6);
                // 先切换来源，再按搜索框定位列表，避免固定滚轮步数将候选池滚出视口。
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-1").Click();
                session.StepFrame(6);
                pickerSearch.ScrollIntoView();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-cand-1040").Click();
                session.StepFrame(4);
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-cand-837").Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelCandidates.Count == 2, $"Expected 2 auto-level candidates, got {runPlan.AutoLevelCandidates.Count}");

                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##df-source-tabs-0").Click();
                session.StepFrame(6);
                pickerToggle.ScrollIntoView();
                pickerToggle.Click();
                session.StepFrame(6);

                // 重排：将第二项（837）上移至首位，再下移恢复
                var firstBeforeMove = runPlan.AutoLevelCandidates[0].TerritoryId;
                var secondBeforeMove = runPlan.AutoLevelCandidates[1].TerritoryId;
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-up").At(1).Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelCandidates[0].TerritoryId == secondBeforeMove,
                    $"Expected candidate {secondBeforeMove} moved to index 0, got {runPlan.AutoLevelCandidates[0].TerritoryId}");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-down").At(0).Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelCandidates[0].TerritoryId == firstBeforeMove,
                    $"Expected candidate {firstBeforeMove} restored to index 0, got {runPlan.AutoLevelCandidates[0].TerritoryId}");

                // 移除单条候选项后再清空剩余项，并收起候选池
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-rm").At(0).Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelCandidates.Count == 1, $"Expected 1 auto-level candidate after single remove, got {runPlan.AutoLevelCandidates.Count}");
                session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-al-clear").Click();
                session.StepFrame(4);
                Require(runPlan.AutoLevelCandidates.Count == 0, $"Expected 0 auto-level candidates after clear, got {runPlan.AutoLevelCandidates.Count}");
                poolToggle.Click();
                session.StepFrame(6);

                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_options_card").ScrollIntoView();
                session.StepFrame(6);
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_options_card").ExpectVisible();
                var initialWaypoints3D = dutyFlow.ShowWaypoints3D;
                var waypoints3DSwitch = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("dutyflow.show_waypoints_3d"));
                waypoints3DSwitch.ScrollIntoView();
                waypoints3DSwitch.ExpectChecked(initialWaypoints3D);
                waypoints3DSwitch.Click();
                Require(dutyFlow.ShowWaypoints3D == !initialWaypoints3D, "DutyFlow.ShowWaypoints3D did not flip after checkbox click");
                waypoints3DSwitch.Click();
                Require(dutyFlow.ShowWaypoints3D == initialWaypoints3D, "DutyFlow.ShowWaypoints3D did not restore after second click");

                // 切换到 Tab 2：配置仓库，验证统一四卡片范式并截图（多推进数帧让页签弹簧动画完全静止）
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##dutyflow-tabs-2").Click();
                session.StepFrame(20);
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_repo_toolbar_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_repo_add_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_repo_installed_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_repo_sources_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##df-repo-search").ExpectVisible();
                session.CaptureWindow(MainWin, "05d_dutyflow_repositories.png");

                // 切换到 Tab 1：录制与调试，验证卡片并截图
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##dutyflow-tabs-1").Click();
                session.StepFrame(12);
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_recorder_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_diag_card").ExpectVisible();
                session.Locate(MainWin, UiWidgetRole.Card, idContains: "dutyflow_trace_card").ExpectVisible();
                session.CaptureWindow(MainWin, "05d_dutyflow_debug.png");
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##dutyflow-tabs-0").Click();
                session.StepFrame(12);

                // 验证副本内精简浮岛状态卡可见并截图
                const string DutyFlowOverlayWin = "###ae4_dutyflow_overlay";
                var service = App.Resolve<DutyFlowService>();
                var savedShowOverlay = dutyFlow.ShowInDutyOverlay;
                var savedOverlayEncounter = session.World.Encounter;
                try
                {
                    dutyFlow.ShowInDutyOverlay = true;
                    session.World.SetHeader(1040u, 1);
                    session.World.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, IsDutyStarted = true, TerritoryId = 1040u });
                    session.StepFrame(6);
                    Require(session.RequireWindow(DutyFlowOverlayWin).Visible, "DutyFlow overlay should be visible inside duty when ShowInDutyOverlay is enabled");
                    session.ArrangeWindow(DutyFlowOverlayWin, 980f, 180f);
                    CheckWaypointEditor(session);
                    service.StartCycle();
                    session.AdvanceWorld(1, 50);
                    Require(service.GetDebugSnapshot().FlowSnapshot.TotalNodes > 0, "DutyFlow overlay needs an active progress bar");
                    session.StepFrame(6);
                    var width = session.RequireWindow(DutyFlowOverlayWin).Size.X;
                    for (var frame = 1; frame <= 60; frame++)
                    {
                        session.StepFrame();
                        var overlay = session.RequireWindow(DutyFlowOverlayWin);
                        Require(overlay.Visible && overlay.Size.X == width,
                            $"DutyFlow overlay width changed from {width} to {overlay.Size.X} at frame {frame}");
                    }
                    session.CaptureWindow(DutyFlowOverlayWin, "05d_dutyflow_overlay.png");
                    dutyFlow.ShowInDutyOverlay = false;
                    session.StepFrame(2);
                    Require(session.TryFindWindow(DutyFlowOverlayWin)?.Visible != true, "DutyFlow overlay should close when disabled");
                }
                finally
                {
                    service.StopCycle();
                    dutyFlow.Enabled = initialDutyFlowEnabled;
                    dutyFlow.ShowInDutyOverlay = savedShowOverlay;
                    session.World.SetEncounter(savedOverlayEncounter);
                    session.StepFrame(2);
                }
            }
            finally
            {
                if (mockNav is not null)
                    mockNav.IsAvailable = savedNavexAvailable;
                if (mockDutyControl is not null)
                {
                    mockDutyControl.AutoReadyOnQueue = savedAutoReady;
                    mockDutyControl.MockAverageItemLevel = savedMockIlvl;
                    if (addedLevelingDuty)
                        mockDutyControl.LevelingDungeons.Remove(6u);
                }
                dutyFlow.CustomFlowsDirectory = savedFlowsDir;
                var cleanupPlan = dutyFlow.GetActiveRunPlan();
                cleanupPlan.AutoLevelCandidates.Clear();
                cleanupPlan.AutoLevelTargetLevel = DutyRunPlan.DefaultMaxLevel;
                cleanupPlan.SelectionMode = DutySelectionMode.AutoByLevel;
                cleanupPlan.TargetSourceId = string.Empty;
                cleanupPlan.TargetTerritoryId = 0u;
                cleanupPlan.TargetConditionId = 0u;
                cleanupPlan.TargetDutyKey = string.Empty;
                if (Directory.Exists(tempFlowsDir))
                    Directory.Delete(tempFlowsDir, recursive: true);
                session.World.SetPlayer(savedDutyPlayer);
                session.World.SetHeader(savedDutyTerritory, 1);
                session.World.SetEncounter(savedDutyEncounter);
            }
        });

        session.RecordStep("MechanicsModule controls and 2D tactical radar overlay", () =>
        {
            const string RadarWin = "###ae4_mechanics_radar";
            const ulong RadarBossId = 9051UL;
            const uint RadarAoeActionId = 49101u;

            // MechanicsModule: solver toggles & 2D tactical radar
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.mechanics")).Click();
            session.StepFrame(18);

            var mechanics = session.Configuration.Mechanics;
            var coordinator = App.Resolve<MechanicsCoordinator>();

            session.Locate(MainWin, UiWidgetRole.Card, idContains: "mechanics_core_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "mechanics_radar_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Text, labelContains: App.Loc("mechanics.conflict_warning_tip")).ExpectVisible();

            var initialEnabled = mechanics.Enabled;
            var initialControlMovement = mechanics.ControlMovement;
            var initialAsyncSolver = mechanics.AsyncSolverEnabled;
            var initialAutoSprint = mechanics.AutoSprintEnabled;
            var initialExtraClearance = mechanics.Coop.ExtraSafetyClearanceYalms;
            var initialOrientation = mechanics.Radar.Orientation;
            var initialWaymarks = mechanics.Radar.ShowFieldWaymarks;
            var initialLockPosition = mechanics.Radar.LockPosition;
            var initialVisibility = mechanics.Radar.Visibility;
            var initialTransparentBg = mechanics.Radar.TransparentBackground;

            var enabledBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.enabled"));
            enabledBox.ExpectChecked(initialEnabled);
            enabledBox.Click();
            Require(mechanics.Enabled == !initialEnabled, "Mechanics.Enabled did not flip");
            enabledBox.Click();
            Require(mechanics.Enabled == initialEnabled, "Mechanics.Enabled did not restore");

            var asyncBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.async_solver"));
            asyncBox.ExpectChecked(initialAsyncSolver);
            asyncBox.Click();
            Require(mechanics.AsyncSolverEnabled == !initialAsyncSolver, "Mechanics.AsyncSolverEnabled did not flip");
            asyncBox.Click();
            Require(mechanics.AsyncSolverEnabled == initialAsyncSolver, "Mechanics.AsyncSolverEnabled did not restore");

            var autoSprintBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.auto_sprint"));
            autoSprintBox.ExpectChecked(initialAutoSprint);
            autoSprintBox.Click();
            Require(mechanics.AutoSprintEnabled == !initialAutoSprint, "Mechanics.AutoSprintEnabled did not flip");
            autoSprintBox.Click();
            Require(mechanics.AutoSprintEnabled == initialAutoSprint, "Mechanics.AutoSprintEnabled did not restore");

            var extraClearanceSlider = session.Locate(MainWin, UiWidgetRole.SliderFloat, label: App.Loc("mechanics.extra_safety_clearance"));
            extraClearanceSlider.ExpectVisible();
            extraClearanceSlider.SetSlider("1.5");
            Require(MathF.Abs(mechanics.Coop.ExtraSafetyClearanceYalms - 1.5f) < 0.05f,
                $"Mechanics.Coop.ExtraSafetyClearanceYalms expected 1.5, got {mechanics.Coop.ExtraSafetyClearanceYalms}");
            extraClearanceSlider.SetSlider(initialExtraClearance.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture));
            Require(MathF.Abs(mechanics.Coop.ExtraSafetyClearanceYalms - initialExtraClearance) < 0.05f,
                $"Mechanics.Coop.ExtraSafetyClearanceYalms failed to restore to {initialExtraClearance}, got {mechanics.Coop.ExtraSafetyClearanceYalms}");

            session.Input.MoveMouse(new Vector2(1400f, 880f));
            session.StepFrame(8);
            session.CaptureWindow(MainWin, "05e_mechanics.png");

            // 切换到 Tab 1：调试与诊断，验证卡片并双向切换调试图层
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##mechanics-tabs-1").Click();
            session.StepFrame(12);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "mechanics_debug_layers_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "mechanics_debug_card").ExpectVisible();
            var initialSippLayer = mechanics.Debug.ShowSippPath;
            var sippLayerBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.debug_sipp_path"));
            sippLayerBox.ExpectChecked(initialSippLayer);
            sippLayerBox.Click();
            Require(mechanics.Debug.ShowSippPath == !initialSippLayer, "Mechanics.Debug.ShowSippPath did not flip");
            sippLayerBox.Click();
            Require(mechanics.Debug.ShowSippPath == initialSippLayer, "Mechanics.Debug.ShowSippPath did not restore");
            session.CaptureWindow(MainWin, "05e_mechanics_debug.png");

            // 切换到 Tab 2：配置仓库，验证与副本流程一致的四卡片配置仓库界面并截图（多推进数帧让页签弹簧动画完全静止）
            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##mechanics-tabs-2").Click();
            session.StepFrame(20);
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "cp_toolbar_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "cp_add_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "cp_installed_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "cp_sources_card").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.TextInput, idContains: "##cp-search").ExpectVisible();
            session.CaptureWindow(MainWin, "05e_mechanics_repositories.png");

            session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##mechanics-tabs-0").Click();
            session.StepFrame(12);

            Require(!mechanics.Radar.Enabled, "2D tactical radar should be disabled by default");
            Require(session.TryFindWindow(RadarWin) is not { Visible: true }, "2D tactical radar window should not be visible when disabled");

            // 保存原始模拟世界状态，确保本步骤结束后恢复干净。
            var savedPlayer = session.World.Player;
            var savedEncounter = session.World.Encounter;
            var savedTarget = session.World.CurrentTargetObjectId;
            var savedEntities = session.World.Entities.ToArray();
            var savedParty = session.World.Party.ToArray();

            var savedWaymarks = session.World.ReadFieldWaymarks();
            var savedPositionals = mechanics.Radar.ShowBossPositionals;
            var mockPluginInterface = App.Resolve<IDalamudPluginInterface>() as MockPluginInterface;
            try
            {
                if (App.Resolve<IMemApiData>() is MockMemApiData mockData)
                {
                    mockData.SetActionGeometry(
                        RadarAoeActionId,
                        new ActionGeometryInfo(CastType: 7, EffectRange: 5, XAxisModifier: 0, TargetArea: true));
                }

                session.World.SetEncounter(new EncounterSnapshot
                {
                    DutyState = DutyState.InProgress,
                    InCombat = true,
                    IsHighEndDuty = false,
                    IsPvp = false,
                    TerritoryId = 1193u
                });
                session.World.SetPlayer(savedPlayer with { PositionYalms = new Vector3(0f, 0f, 4f), FacingRadians = MathF.PI * 0.5f });
                session.World.SetFieldWaymarks(default(FieldWaymarkSnapshot)
                    .With(FieldWaymarkSlot.A, new Vector3(0f, 0f, -9f))
                    .With(FieldWaymarkSlot.B, new Vector3(12f, 0f, 3f))
                    .With(FieldWaymarkSlot.C, new Vector3(0f, 0f, 15f))
                    .With(FieldWaymarkSlot.D, new Vector3(-12f, 0f, 3f))
                    .With(FieldWaymarkSlot.One, new Vector3(8.5f, 0f, -5.5f))
                    .With(FieldWaymarkSlot.Two, new Vector3(8.5f, 0f, 11.5f))
                    .With(FieldWaymarkSlot.Three, new Vector3(-8.5f, 0f, 11.5f))
                    .With(FieldWaymarkSlot.Four, new Vector3(-8.5f, 0f, -5.5f)));
                session.World.SetParty([
                    new PartyMemberSnapshot(1, savedPlayer.ObjectId, savedPlayer.Job, savedPlayer.Level, 100_000, 100_000, 10_000, 10_000, false)
                    {
                        Role = JobRole.MagicDps,
                        PositionYalms = new Vector3(0f, 0f, 4f),
                        IsNpcBuddy = false
                    },
                    new PartyMemberSnapshot(2, 9052UL, JobId.Paladin, 100, 150_000, 150_000, 10_000, 10_000, false)
                    {
                        Role = JobRole.Tank,
                        PositionYalms = new Vector3(0f, 0f, -5f),
                        IsNpcBuddy = true
                    },
                    new PartyMemberSnapshot(3, 9053UL, JobId.WhiteMage, 100, 100_000, 100_000, 10_000, 10_000, false)
                    {
                        Role = JobRole.Healer,
                        PositionYalms = new Vector3(-6f, 0f, 6f),
                        IsNpcBuddy = true
                    }
                ]);
                session.World.SetEntities([
                    new SimEntity(
                        new EntitySnapshot(
                            ObjectId: RadarBossId,
                            DataId: 9051u,
                            Category: CombatEntityCategory.Hostile,
                            PositionYalms: Vector3.Zero,
                            HitboxRadiusYalms: 2.5f,
                            FacingRadians: 0f,
                            IsMoving: false,
                            IsCasting: false,
                            CastActionId: null,
                            CastRemainingMs: null,
                            IsTargetable: true,
                            IsHostile: true,
                            IsDead: false,
                            InCombat: true,
                            CurrentHp: 2_000_000,
                            MaxHp: 2_000_000,
                            CurrentMp: 0,
                            MaxMp: 0,
                            CurrentTargetObjectId: 9052UL) { IsBoss = true, IsOmnidirectional = false },
                        "RadarSimBoss")
                ]);
                session.World.SetCurrentTarget(RadarBossId);
                session.World.StartNpcCast(
                    RadarBossId,
                    RadarAoeActionId,
                    castMs: 4_000,
                    targetObjectId: null,
                    emitActionEffect: true,
                    castLocation: new Vector3(1.5f, 0f, 3.5f),
                    castRotation: 0f);

                // 卡片完全在视口外时不绘制内部控件，先滚到雷达卡片再定位开关。
                var radarCard = session.Locate(MainWin, UiWidgetRole.Card, idContains: "mechanics_radar_card");
                radarCard.ScrollIntoView();
                var radarSwitch = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_enabled"));
                radarSwitch.ExpectChecked(false);
                radarSwitch.Click();
                Require(mechanics.Radar.Enabled, "Mechanics.Radar.Enabled did not turn on after switch click");

                session.AdvanceWorld(ticks: 3, stepMs: 50);
                session.StepFrame(6);

                Require(coordinator.TryGetSnapshot(out var liveSnap), "Expected MechanicsCoordinator to publish a live radar snapshot");
                Require(liveSnap.HazardCount >= 1, $"Expected >= 1 radar hazard from boss cast, got {liveSnap.HazardCount}");
                Require(liveSnap.EntityCount >= 2, $"Expected >= 2 radar entities, got {liveSnap.EntityCount}");
                Require(liveSnap.FieldWaymarks.Count == FieldWaymarkSnapshot.MaxSlots, "Radar did not receive all eight waymarks");
                var self = liveSnap.Entities.Take(liveSnap.EntityCount).Single(e => e.IsSelf);
                Require(MathF.Abs(self.FacingRad - MathF.PI * 0.5f) < 0.001f, "Radar lost the player's eastward facing");

                session.World.EmitTether(9052ul, 9053ul, 41);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                Require(coordinator.TryGetSnapshot(out var guides) && guides.FieldWaymarks.Count == FieldWaymarkSnapshot.MaxSlots && guides.TetherCount == 1,
                    "The live radar should retain current waymarks and tether endpoints");

                var radarWinSnap = session.RequireWindow(RadarWin);
                Require(radarWinSnap.Visible && radarWinSnap.Size.X >= 180f && radarWinSnap.Size.Y >= 180f,
                    $"Expected visible 2D tactical radar window >= 180x180, got Visible={radarWinSnap.Visible} Size={radarWinSnap.Size}");

                session.ArrangeWindow(RadarWin, 1000f, 80f, 320f, 344f);
                session.Input.MoveMouse(new Vector2(1400f, 880f));
                session.StepFrame(8);
                session.CaptureWindow(RadarWin, "05e_mechanics_radar_overlay.png");
                session.CaptureWindow(MainWin, "05e_mechanics_radar_settings.png");
                var positionals = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_positionals"));
                positionals.ScrollIntoView();
                positionals.Click();
                Require(mechanics.Radar.ShowBossPositionals, "Boss positionals did not activate");
                session.StepFrame(12);
                session.CaptureWindow(RadarWin, "05e_mechanics_radar_positionals.png");
                positionals.Click();
                Require(!mechanics.Radar.ShowBossPositionals, "Boss positionals did not restore");

                // 验证雷达标题栏自动移动暂停/运行切换按钮双向交互。
                var radarMoveBtn = session.Locate(RadarWin, UiWidgetRole.Button, idContains: "##ae4_radar_move_toggle");
                var beforeAutoMove = mechanics.Enabled && mechanics.ControlMovement;
                radarMoveBtn.Click();
                session.StepFrame(3);
                Require((mechanics.Enabled && mechanics.ControlMovement) == !beforeAutoMove,
                    "Radar title auto-move toggle did not flip state");
                radarMoveBtn.Click();
                session.StepFrame(3);
                Require((mechanics.Enabled && mechanics.ControlMovement) == beforeAutoMove,
                    "Radar title auto-move toggle did not restore state");

                // 验证雷达朝向切换交互无异常。
                var cameraUpBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_camera_up"));
                cameraUpBox.Click();
                Require(mechanics.Radar.Orientation == RadarOrientationMode.CameraUp, "Radar orientation did not switch to CameraUp");
                session.StepFrame(3);
                cameraUpBox.Click();
                Require(mechanics.Radar.Orientation == RadarOrientationMode.NorthUp, "Radar orientation did not switch back to NorthUp");

                // 验证雷达职责标签与机制箭头开关，以及场地标点、背景透明与脱战自动隐藏双向切换。
                CheckToggle(session, "mechanics.radar_roles", () => mechanics.Radar.ShowPartyRoles);
                CheckToggle(session, "mechanics.radar_arrows", () => mechanics.Radar.ShowMechanicArrows);
                var waymarksBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_show_field_waymarks")); // 显示场地标点
                waymarksBox.ExpectChecked(true);
                waymarksBox.Click();
                Require(!mechanics.Radar.ShowFieldWaymarks, "Radar waymarks did not turn off");
                session.StepFrame(3);
                session.CaptureWindow(RadarWin, "05e_mechanics_radar_waymarks_hidden.png");
                waymarksBox.Click();
                Require(mechanics.Radar.ShowFieldWaymarks, "Radar waymarks did not turn back on");

                var transparentBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_transparent_background"));
                transparentBox.ExpectChecked(false);
                transparentBox.Click();
                Require(mechanics.Radar.TransparentBackground, "Mechanics.Radar.TransparentBackground did not turn on");
                session.StepFrame(6);
                session.CaptureWindow(RadarWin, "05e_mechanics_radar_transparent.png");
                transparentBox.Click();
                Require(!mechanics.Radar.TransparentBackground, "Mechanics.Radar.TransparentBackground did not turn off");

                var lockPositionBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.radar_lock_position"));
                lockPositionBox.ExpectChecked(false);
                lockPositionBox.Click();
                Require(mechanics.Radar.LockPosition, "Mechanics.Radar.LockPosition did not turn on");
                session.StepFrame(3);
                Require(session.RequireWindow(RadarWin).Visible, "2D tactical radar should remain visible when position is locked");
                var lockedBeforeAutoMove = mechanics.Enabled && mechanics.ControlMovement;
                var lockedRadarMoveBtn = session.Locate(RadarWin, UiWidgetRole.Button, idContains: "##ae4_radar_move_toggle");
                lockedRadarMoveBtn.Click();
                session.StepFrame(3);
                Require((mechanics.Enabled && mechanics.ControlMovement) == !lockedBeforeAutoMove,
                    "Radar title auto-move toggle should remain clickable while position is locked");
                lockedRadarMoveBtn.Click();
                session.StepFrame(3);
                Require((mechanics.Enabled && mechanics.ControlMovement) == lockedBeforeAutoMove,
                    "Radar title auto-move toggle did not restore state while position is locked");
                lockPositionBox.Click();
                Require(!mechanics.Radar.LockPosition, "Mechanics.Radar.LockPosition did not turn off");

                var radarVisibility = session.Locate(MainWin, UiWidgetRole.Combo, idContains: "##sr-cb-mechanics.radar_visibility");
                Require(mechanics.Radar.Visibility == OverlayVisibilityMode.Always, "Radar should default to always visible");
                radarVisibility.SelectCombo(App.Loc("interface.visibility_combat"));
                Require(mechanics.Radar.Visibility == OverlayVisibilityMode.CombatOnly, "Radar did not switch to combat only");
                session.World.SetEncounter(session.World.Encounter with { InCombat = false });
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(session.TryFindWindow(RadarWin) is not { Visible: true }, "2D tactical radar should auto-hide while out of combat");
                session.World.SetEncounter(session.World.Encounter with { InCombat = true });
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(session.RequireWindow(RadarWin).Visible, "2D tactical radar should reappear upon entering combat");
                radarVisibility.SelectCombo(App.Loc("interface.visibility_always"));
                Require(mechanics.Radar.Visibility == OverlayVisibilityMode.Always, "Radar visibility was not restored");

                // 冲突插件互斥验证：机制避险与 2D 雷达运行中热启 BossModReborn，须立即关停、禁用开关并展示错误横幅。
                if (mockPluginInterface is not null)
                {
                    mechanics.Enabled = true;
                    session.AdvanceWorld(ticks: 2, stepMs: 50);
                    session.StepFrame(4);
                    Require(session.RequireWindow(RadarWin).Visible, "2D tactical radar should be visible before conflict injection");

                    mockPluginInterface.SetInstalledPlugins([new MockExposedPlugin("BossModReborn")], notify: true);
                    session.AdvanceWorld(ticks: 2, stepMs: 50);
                    session.StepFrame(8);

                    Require(!mechanics.Enabled, "Mechanics.Enabled must auto-disable when BossModReborn is loaded");
                    Require(!mechanics.Radar.Enabled, "Mechanics.Radar.Enabled must auto-disable when BossModReborn is loaded");
                    Require(session.TryFindWindow(RadarWin) is not { Visible: true }, "2D tactical radar window must close when BossModReborn is loaded");

                    session.Locate(MainWin, UiWidgetRole.Text, labelContains: App.Loc("mechanics.conflict_blocked_tip", "BossModReborn")).ExpectVisible();
                    session.Locate(MainWin, UiWidgetRole.Badge, label: App.Loc("mechanics.badge_conflict")).ExpectVisible();

                    var conflictEnabledBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.enabled")).ScrollIntoView();
                    Require(conflictEnabledBox.Visible && conflictEnabledBox.Checked == false && !conflictEnabledBox.Enabled,
                        "mechanics.enabled checkbox must be visible, unchecked, and disabled during plugin conflict");
                    session.Input.MoveMouse(conflictEnabledBox.Center);
                    session.StepFrame(1);
                    session.Input.MouseButton(ImGuiMouseButton.Left, true);
                    session.StepFrame(1);
                    session.Input.MouseButton(ImGuiMouseButton.Left, false);
                    session.StepFrame(2);
                    Require(!mechanics.Enabled, "Clicking disabled mechanics.enabled must not enable Mechanics during plugin conflict");

                    radarCard.ScrollIntoView();
                    var conflictRadarBox = radarSwitch.ScrollIntoView();
                    Require(conflictRadarBox.Visible && conflictRadarBox.Checked == false && !conflictRadarBox.Enabled,
                        "mechanics.radar_enabled checkbox must be visible, unchecked, and disabled during plugin conflict");
                    session.Input.MoveMouse(conflictRadarBox.Center);
                    session.StepFrame(1);
                    session.Input.MouseButton(ImGuiMouseButton.Left, true);
                    session.StepFrame(1);
                    session.Input.MouseButton(ImGuiMouseButton.Left, false);
                    session.StepFrame(2);
                    Require(!mechanics.Radar.Enabled, "Clicking disabled mechanics.radar_enabled must not enable Radar during plugin conflict");

                    // 滚回顶部后截冲突态图，确保顶部错误横幅与禁用徽章完整入镜。
                    session.Locate(MainWin, UiWidgetRole.Text, labelContains: App.Loc("mechanics.conflict_blocked_tip", "BossModReborn")).ScrollIntoView();
                    session.Input.MoveMouse(new Vector2(1400f, 880f));
                    session.StepFrame(8);
                    session.CaptureWindow(MainWin, "05e_mechanics_conflict.png");

                    // 移除冲突插件后应恢复常态警告横幅与可交互开关。
                    mockPluginInterface.SetInstalledPlugins([], notify: true);
                    session.StepFrame(8);
                    session.Locate(MainWin, UiWidgetRole.Text, labelContains: App.Loc("mechanics.conflict_warning_tip")).ExpectVisible();
                    var restoredEnabledBox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("mechanics.enabled"));
                    restoredEnabledBox.ExpectChecked(false);
                    restoredEnabledBox.Click();
                    Require(mechanics.Enabled, "Mechanics.Enabled should be clickable again after conflict plugin is removed");
                    restoredEnabledBox.Click();
                    Require(!mechanics.Enabled, "Mechanics.Enabled should toggle back off after conflict plugin is removed");

                    // 恢复雷达开关供后续空态渲染验证使用。
                    radarCard.ScrollIntoView();
                    radarSwitch.Click();
                    Require(mechanics.Radar.Enabled, "Mechanics.Radar.Enabled did not restore after conflict plugin removal");
                    session.AdvanceWorld(ticks: 2, stepMs: 50);
                    session.StepFrame(4);
                }

                // 空态渲染验证：清空敌方与小队，确认零异常渲染。
                session.World.SetFieldWaymarks(default);
                session.World.SetEntities([]);
                session.World.SetParty([]);
                session.AdvanceWorld(ticks: 2, stepMs: 50);
                session.StepFrame(4);
                Require(coordinator.TryGetSnapshot(out var emptySnap) && emptySnap.FieldWaymarks.Count == 0,
                    "Radar retained cleared waymarks");
                Require(session.RequireWindow(RadarWin).Visible, "2D tactical radar should render cleanly in empty state");

                // 关闭雷达开关并确认独立浮窗彻底消失、状态恢复干净。
                radarSwitch.Click();
                Require(!mechanics.Radar.Enabled, "Mechanics.Radar.Enabled did not turn off after second switch click");
                session.StepFrame(4);
                Require(session.TryFindWindow(RadarWin) is not { Visible: true }, "2D tactical radar window should close cleanly when disabled");
            }
            finally
            {
                mockPluginInterface?.SetInstalledPlugins([], notify: true);
                mechanics.Enabled = initialEnabled;
                mechanics.ControlMovement = initialControlMovement;
                mechanics.AsyncSolverEnabled = initialAsyncSolver;
                mechanics.AutoSprintEnabled = initialAutoSprint;
                mechanics.Coop.ExtraSafetyClearanceYalms = initialExtraClearance;
                mechanics.Radar.Enabled = false;
                mechanics.Radar.Orientation = initialOrientation;
                mechanics.Radar.ShowFieldWaymarks = initialWaymarks;
                mechanics.Radar.LockPosition = initialLockPosition;
                mechanics.Radar.Visibility = initialVisibility;
                mechanics.Radar.TransparentBackground = initialTransparentBg;
                coordinator.InvalidateEpoch();
                mechanics.Radar.ShowBossPositionals = savedPositionals;
                session.World.SetFieldWaymarks(savedWaymarks);
                session.World.SetEncounter(savedEncounter);
                session.World.SetPlayer(savedPlayer);
                session.World.SetEntities(savedEntities);
                session.World.SetParty(savedParty);
                session.World.SetCurrentTarget(savedTarget);
                session.StepFrame(2);
                // 右侧滚动区由各页共用，别把雷达卡片的滚动位置带到下一页。
                session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##mechanics-tabs-0").ScrollIntoView();
            }

            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 620f);
            session.StepFrame(2);
        });

        session.RecordStep("ConfigWindow probe and debug RPC toggles", () =>
        {
            if (!session.MainWindow.SettingsShowing)
                session.MainWindow.ToggleSettings();
            session.ArrangeWindow(MainWin, 40f, 10f, 920f, 870f);
            session.StepFrame(12);

            // 爆发药配置已迁至共通技能页，界面相关设置已迁至「界面」菜单
            session.Locate(MainWin, UiWidgetRole.Combo, labelContains: App.Loc("config.potion_dex")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.SliderInt, label: App.Loc("config.dock_icon_size")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.glass_effect")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("config.language_section")).ExpectCount(0);
            session.Locate(MainWin, UiWidgetRole.Button, label: App.Loc("config.overlay_style_reset")).ExpectCount(0);

            var probeBefore = session.Configuration.Probe.Enabled;
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.probe_enabled")).Click();
            Require(session.Configuration.Probe.Enabled == !probeBefore, "Probe.Enabled did not flip");

            var rpcState = App.Resolve<AEAssist4.Framework.Diagnostics.DebugRpcState>();
            session.Configuration.DebugRpc.Port = 0;
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "cfg-debug-rpc").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.debug_rpc_enabled")).Click();
            Require(session.Configuration.DebugRpc.Enabled, "DebugRpc should be enabled after click");
            Require(rpcState.Status.Bound, $"Debug RPC failed to bind: {rpcState.Status.FailureReason}");

            session.CaptureWindow(MainWin, "06_config_window.png");

            session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc("config.debug_rpc_enabled")).Click();
            Require(!session.Configuration.DebugRpc.Enabled, "DebugRpc should be disabled after second click");
            Require(!rpcState.Status.Bound, "Debug RPC should stop listening after the second click");

            session.MainWindow.ToggleSettings();
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 760f);
            session.StepFrame(2);
        });

        session.RecordStep("About page displays logo, community links, and contributor cards", () =>
        {
            session.OpenedUrls.Clear();
            var interfaceNode = session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.interface")).ExpectVisible();
            var releaseNotesNode = session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("main.release_notes")).ExpectVisible();
            var aboutLocator = session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("main.about"));
            var aboutNode = aboutLocator.ExpectVisible();
            var rail = session.RequireWindow(aboutNode.OwnerWindowName);
            Require(releaseNotesNode.Min.Y > interfaceNode.Max.Y + 40f,
                $"Release notes nav item should be pinned to bottom below interface module (releaseNotes={releaseNotesNode.Min.Y}, interface={interfaceNode.Max.Y})");
            Require(aboutNode.Min.Y >= releaseNotesNode.Max.Y && aboutNode.Min.Y - releaseNotesNode.Max.Y < 10f,
                $"Release notes nav item should sit directly above about nav item (releaseNotesMax={releaseNotesNode.Max.Y}, aboutMin={aboutNode.Min.Y})");
            Require(rail.InnerMax.Y >= aboutNode.Max.Y && rail.InnerMax.Y - aboutNode.Max.Y < 20f,
                $"About nav item should sit at the bottom of the navigation rail (aboutMax={aboutNode.Max.Y}, railBottom={rail.InnerMax.Y})");
            aboutLocator.Click();
            session.StepFrame(18);

            session.Locate(MainWin, UiWidgetRole.Card, idContains: "about-hero").ExpectVisible();
            session.Locate(MainWin, UiWidgetRole.Card, idContains: "about-contributors").ExpectVisible();

            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-github").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-discord").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-afdian").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-contributors-all").Click();
            session.Locate(MainWin, UiWidgetRole.Button, idContains: "##about-contributor-AnotherEnd").Click();

            Require(session.OpenedUrls.Count == 5, $"Expected 5 opened URLs, got {session.OpenedUrls.Count}");
            Require(session.OpenedUrls.Contains(AboutPage.GitHubRepoUrl), "GitHub repo URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.DiscordInviteUrl), "Discord invite URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.AfdianSponsorUrl), "Afdian sponsor URL was not opened");
            Require(session.OpenedUrls.Contains(AboutPage.ContributorsGraphUrl), "Contributors graph URL was not opened");
            Require(session.OpenedUrls.Contains("https://github.com/AnotherEnd"), "Contributor profile URL was not opened");

            session.Input.MoveMouse(new System.Numerics.Vector2(1400f, 880f));
            session.StepFrame(16);
            session.CaptureWindow(MainWin, "07_about_page.png");
            session.ArrangeWindow(MainWin, 40f, 40f, 680f, 760f);
            session.StepFrame(16);
            ExpectFullyVisible(session.Locate(MainWin, UiWidgetRole.Text, label: App.Loc("about.tagline"))); // 项目简介
            session.CaptureWindow(MainWin, "07_about_narrow.png");
            session.ArrangeWindow(MainWin, 40f, 40f, 920f, 760f);
            session.StepFrame(4);

            session.Locate(MainWin, UiWidgetRole.Selectable, label: App.Loc("module.home")).Click();
            session.StepFrame(4);
        });

        GlobalSearchSuite.Run(session);
    }

    private static UiLocator VisibilityCombo(UiTestSession session, string id)
        => session.Locate(MainWin, UiWidgetRole.Combo, idContains: $"##sr-cb-interface.visibility_{id}");

    private static void CheckCompactItemSettings(UiTestSession session, CompactCapsuleItems original)
    {
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(20);
        session.CaptureWindow(MainWin, "06a_capsule_compact_items.png");
        CheckItem("interface.capsule_compact_status", CompactCapsuleItems.StatusText);
        CheckItem("interface.capsule_compact_acr", CompactCapsuleItems.AcrName);
        CheckItem("interface.capsule_compact_toggle", CompactCapsuleItems.Toggle);
        CheckItem("combat.state_stop", CompactCapsuleItems.Stop);
        CheckItem("combat.proactive_attack", CompactCapsuleItems.ProactiveAttack);
        CheckItem("combat.capsule_quick", CompactCapsuleItems.Quick);
        CheckItem("combat.capsule_all_settings", CompactCapsuleItems.Settings);

        CheckToggle(session, "interface.capsule_gauge", () => session.Configuration.StatusCapsule!.CompactFields.ShowGauge);
        CheckToggle(session, "interface.capsule_mechanic", () => session.Configuration.StatusCapsule!.CompactFields.ShowNextMechanic);
        CheckToggle(session, "interface.capsule_target_hints", () => session.Configuration.StatusCapsule!.CompactFields.ShowTargetHints);
        var customToggle = session.Locate(MainWin, UiWidgetRole.Combo, label: App.Loc("interface.capsule_toggle"));
        customToggle.ScrollIntoView();
        customToggle.SelectCombo(App.Loc("combat.burst_enabled"));
        Require(session.Configuration.StatusCapsule?.CompactFields.Toggle?.Key == "host.combat.burst", "Compact burst toggle was not bound");
        session.StepFrame(10);
        session.CaptureWindow(MainWin, "06b_interface_capsule.png");
        customToggle.SelectCombo(App.Loc("interface.capsule_toggle_off"));
        Require(session.Configuration.StatusCapsule?.CompactFields.Toggle is null, "Compact toggle was not cleared");
        Require(session.Configuration.StatusCapsule?.CompactItems == original, "Custom fields changed the icon selection");

        void CheckItem(string key, CompactCapsuleItems item)
        {
            var checkbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc(key));
            checkbox.ExpectChecked((original & item) != 0);
            checkbox.Click();
            Require(session.Configuration.StatusCapsule?.CompactItems == (original ^ item), $"Compact item {item} changed the wrong setting");
            checkbox.Click();
            Require(session.Configuration.StatusCapsule?.CompactItems == original, $"Compact item {item} did not restore");
        }
    }

    private static void CheckToggle(UiTestSession session, string key, Func<bool> read)
    {
        var initial = read();
        var checkbox = session.Locate(MainWin, UiWidgetRole.Checkbox, label: App.Loc(key));
        checkbox.ScrollIntoView();
        checkbox.ExpectChecked(initial);
        checkbox.Click();
        Require(read() != initial, $"{key} did not flip");
        checkbox.Click();
        Require(read() == initial, $"{key} did not restore");
    }

    private static void CheckOverlayVisibility(UiTestSession session)
    {
        VisibilityCombo(session, "controls").SelectCombo(App.Loc("interface.visibility_combat"));
        VisibilityCombo(session, "hotkeys").SelectCombo(App.Loc("interface.visibility_combat_or_duty"));
        VisibilityCombo(session, "capsule").SelectCombo(App.Loc("interface.visibility_duty"));
        VisibilityCombo(session, "tank").SelectCombo(App.Loc("interface.visibility_combat"));
        VisibilityCombo(session, "radar").SelectCombo(App.Loc("interface.visibility_duty"));
        var saved = SavedConfiguration();
        Require(saved.OverlayVisibility is
            {
                Controls: OverlayVisibilityMode.CombatOnly, Hotkeys: OverlayVisibilityMode.CombatOrDuty,
                Capsule: OverlayVisibilityMode.DutyOnly, TankSupportBar: OverlayVisibilityMode.CombatOnly
            } && saved.Mechanics.Radar.Visibility == OverlayVisibilityMode.DutyOnly,
            "Overlay conditions must persist independently");
        session.Input.MoveMouse(new Vector2(1400f, 880f));
        session.StepFrame(12);
        session.CaptureWindow(MainWin, "06b_overlay_visibility.png");

        CheckScaledVisibilityPopup(session);
        foreach (var id in new[] { "controls", "capsule", "tank", "radar" })
            VisibilityCombo(session, id).SelectCombo(App.Loc("interface.visibility_always"));
        saved = SavedConfiguration();
        Require(saved.OverlayVisibility is
            {
                Controls: OverlayVisibilityMode.Always, Hotkeys: OverlayVisibilityMode.Always,
                Capsule: OverlayVisibilityMode.Always, TankSupportBar: OverlayVisibilityMode.Always
            } && saved.Mechanics.Radar.Visibility == OverlayVisibilityMode.Always,
            "Restoring always visible must persist for each overlay");
    }

    private static void CheckWaypointEditor(UiTestSession session)
    {
        const string editor = "###ae4_dutyflow_waypoint_editor";
        session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##dutyflow-tabs-1").Click();
        session.StepFrame(12);
        var open = session.Locate(MainWin, UiWidgetRole.Button, idContains: "##df-edit-waypoints");
        open.ScrollIntoView();
        open.Click();
        session.StepFrame(8);
        Require(session.RequireWindow(editor).Visible, "The waypoint toolbar did not open");
        UiLocator Edit(string key) => session.Locate(editor, UiWidgetRole.Button, idContains: "##df-edit-" + key);
        Edit("add").Click();
        Edit("chest").Click();
        Edit("chest").ExpectChecked(true);
        Edit("checkpoint").Click();
        Edit("checkpoint").ExpectChecked(true);
        session.StepFrame(14);
        session.CaptureWindow(editor, "05d_dutyflow_waypoints.png");
        Edit("undo").Click();
        Edit("checkpoint").ExpectChecked(false);
        Edit("undo").Click();
        Edit("point").ExpectChecked(true);
        Edit("undo").Click();
        Edit("close").Click();
        session.StepFrame(3);
        Require(session.TryFindWindow(editor)?.Visible != true, "The waypoint toolbar did not close");
        session.Locate(MainWin, UiWidgetRole.Tab, idContains: "##dutyflow-tabs-0").Click();
        session.StepFrame(12);
    }

    private static void CheckScaledVisibilityPopup(UiTestSession session)
    {
        var io = ImGui.GetIO();
        var scale = io.FontGlobalScale;
        var window = session.RequireWindow(MainWin);
        try
        {
            io.FontGlobalScale = 1.5f;
            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, window.Size.X * 1.5f, window.Size.Y);
            session.StepFrame(20);
            VisibilityCombo(session, "hotkeys").Click();
            var popup = session.CurrentWindows.Single(w => w.Visible && w.IsPopup);
            var options = session.Locate(popup.Name, UiWidgetRole.Selectable).InPopup();
            options.ExpectCount(4);
            options.At(0).Hover();
            session.StepFrame(12);
            session.CaptureWindow(popup.Name, "06b_overlay_visibility_options.png");
            options.At(0).ExpectChecked(false);
            options.At(3).ExpectChecked(true);
            ExpectFullyVisible(options.At(0));
            ExpectFullyVisible(options.At(3));
            options.At(0).Click();
        }
        finally
        {
            io.FontGlobalScale = scale;
            session.ArrangeWindow(MainWin, window.Pos.X, window.Pos.Y, window.Size.X, window.Size.Y);
            session.StepFrame(20);
        }
    }

    private static void ExpectFullyVisible(UiLocator locator)
    {
        var node = locator.ExpectVisible();
        Require(node.Min.X >= node.ClipMin.X && node.Max.X <= node.ClipMax.X
            && node.Min.Y >= node.ClipMin.Y && node.Max.Y <= node.ClipMax.Y,
            $"{node.RawId} clipped: {node.Min}..{node.Max}, clip {node.ClipMin}..{node.ClipMax}");
    }

    // 模拟插件接口会缓存原对象，从隔离的配置文件重新读取才能验证交互是否真正落盘。
    private static Configuration SavedConfiguration()
    {
        var path = App.Resolve<IDalamudPluginInterface>().ConfigFile.FullName;
        return JsonConvert.DeserializeObject<Configuration>(File.ReadAllText(path))
            ?? throw new InvalidOperationException("Missing saved configuration");
    }

    private static CombatRoutineSettings SavedCombatRoutineSettings() => SavedConfiguration().CombatRoutine;

    private static MeleePositionalStyle SavedStyle() => SavedCombatRoutineSettings().MeleePositionalStyle;

    private static void Require(bool condition, string message)
    {
        if (!condition)
            throw new InvalidOperationException(message);
    }
}
