using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    /// <summary>每行直接勾选，开启需要设置的动作时自动展开。</summary>
    private bool DrawStepSwitches(DutyRunPlan plan, DutyLoopPhase phase, DutyMaintenanceStep step)
    {
        var options = plan.LoopOptions;
        switch (step)
        {
            case DutyMaintenanceStep.Equipment:
                if (phase != DutyLoopPhase.After)
                {
                    var equip = plan.AutoEquipRecommendedGear ? options.EquipPhases : DutyLoopPhase.None;
                    var nextEquip = InlinePhase("dutyflow.loop.gear", equip, phase);
                    if (nextEquip != equip)
                    {
                        options.EquipPhases = nextEquip;
                        plan.AutoEquipRecommendedGear = nextEquip != DutyLoopPhase.None;
                    }
                    UiTooltip.ForLast(options.Settings(phase).EquipFromBags
                        ? App.Loc("dutyflow.loop.gear_bags_hint") // 查询主背包和兵装库
                        : App.Loc("dutyflow.loop.gear_hint")); // 游戏推荐只看兵装库
                }
                var repair = EffectiveRepairPhases(plan);
                var nextRepair = InlinePhase("dutyflow.loop.repair", repair, phase);
                if (repair != nextRepair) SetRepairPhases(plan, nextRepair);
                return (nextRepair & ~repair) != 0;
            case DutyMaintenanceStep.Supplies:
                var pick = false;
                if (options.Settings(phase).FoodItemId == 0)
                {
                    var label = App.Loc("dutyflow.loop.pick_food"); // 选择食物
                    InlineLoopControl(label);
                    pick = IslandButton.Draw("##df-pick-food", label, IslandButtonKind.Bordered, UiColors.Accent());
                }
                else
                    options.FoodPhases = InlinePhase("dutyflow.loop.eat", options.FoodPhases, phase);
                var potions = options.PotionPhases;
                options.PotionPhases = InlinePhase("dutyflow.loop.potion", potions, phase);
                options.ManualPhases = InlinePhase("dutyflow.loop.manual", options.ManualPhases, phase);
                UiTooltip.ForLast(App.Loc("dutyflow.loop.manual_hint")); // 军用战斗指南
                return pick || (options.PotionPhases & ~potions) != 0;
            case DutyMaintenanceStep.Company:
                return DrawCompanySwitches(options, phase);
            case DutyMaintenanceStep.Wait:
            case DutyMaintenanceStep.Commands:
                var old = options.PhasesFor(step);
                var next = InlinePhase("dutyflow.loop.on", old, phase);
                if (step == DutyMaintenanceStep.Wait) options.WaitPhases = next;
                else options.CommandPhases = next;
                return (next & ~old) != 0;
            case DutyMaintenanceStep.ExtractMateria:
                var source = ResolveMateriaProvider(options, phase, _hasDrMateria, _hasCrossSortInventory);
                var previous = options.MateriaPhases;
                options.MateriaPhases = InlinePhase("dutyflow.loop.on", previous, phase, source.HasValue);
                if ((options.MateriaPhases & ~previous) == 0) return false;
                options.Settings(phase).MateriaProvider = source;
                return true;
            case DutyMaintenanceStep.StoreToFreeSlots:
                var storage = options.StoragePhases;
                options.StoragePhases = InlinePhase("dutyflow.loop.on", storage, phase,
                    _hasStorage && options.Settings(phase).ValidStorageRules());
                return (options.StoragePhases & ~storage) != 0;
            case DutyMaintenanceStep.Desynthesize:
            case DutyMaintenanceStep.Restock:
                var settings = options.Settings(phase);
                var desynth = step == DutyMaintenanceStep.Desynthesize;
                var ready = desynth
                    ? _hasDesynthRules && CanDesynthTarget(settings) && (!settings.DesynthProtectGearsetter || _hasGearsetter)
                    : _hasInventoryRules && CanRestock(settings);
                var prior = options.PhasesFor(step);
                var phases = InlinePhase("dutyflow.loop.on", prior, phase, ready);
                if (desynth) options.DesynthPhases = phases;
                else options.RestockPhases = phases;
                return (phases & ~prior) != 0;
            default:
                return false;
        }
    }

    private void DrawStepSettings(DutyLoopOptions options, DutyLoopPhase phase, DutyMaintenanceStep step, string lang)
    {
        var settings = options.Settings(phase);
        switch (step)
        {
            case DutyMaintenanceStep.Equipment:
                if (phase != DutyLoopPhase.After)
                {
                    if (_hasGearUpgrades || settings.EquipFromBags)
                        settings.EquipFromBags = LoopFlag("dutyflow.loop.gear_bags", settings.EquipFromBags, _hasGearUpgrades);
                    if (settings.EquipFromBags && !_hasGearUpgrades)
                        UiBanner.Warning(App.Loc("dutyflow.loop.gear_bags_missing_hint")); // 可手动切回游戏推荐
                    else
                        RuleNote(App.Loc("dutyflow.loop.gear_summary")); // 仅更换装等更高的装备
                }
                if ((options.RepairPhases & phase) != 0 && settings.RepairMode != DutyRepairMode.Disabled)
                    DrawRepairSettings(settings);
                else
                    UiText.Wrapped(App.Loc("dutyflow.loop.repair_hint")); // 开启修理后选择修理方式
                break;
            case DutyMaintenanceStep.Supplies:
                var label = SettingSearch.Label("dutyflow.food"); // 食物
                using (UiLayout.WithLabeledItemWidth(FormComboWidth, label))
                    UiSelect.Combo(label, FoodPreview(settings.FoodItemId, lang), _drawFoodOptions);
                if (ImGui.IsItemHovered())
                    UiTooltip.ForLast(App.Loc("dutyflow.food_hint", (int)MathF.Round(settings.FoodRefreshRemainingSec))); // 只列出背包里的食品和能加经验的食材。没有进食效果或剩余不足 {0} 秒时，排本前自动吃所选食物，优先 HQ。
                if (settings.FoodItemId != 0)
                    settings.FoodRefreshRemainingSec = LoopNumber("dutyflow.loop.food", settings.FoodRefreshRemainingSec, 30, 1800);
                var potion = settings.PotionItemId switch { 7059 => 0, 19885 => 1, _ => 2 };
                if (SegmentedTabs.Draw("##df-loop-potion", _potionTabs, ref potion))
                {
                    settings.PotionItemId = potion switch { 0 => 7059u, 1 => 19885u, _ => 27960u };
                    _changed = true;
                }
                UiText.Wrapped(App.Loc("dutyflow.loop.manual_hint")); // 军用战斗指南与精炼药
                break;
            case DutyMaintenanceStep.Company:
                DrawCompanySettings(options, phase);
                break;
            case DutyMaintenanceStep.Wait:
                settings.WaitMs = LoopNumber("dutyflow.loop.wait_ms", settings.WaitMs, 0, 3600000);
                settings.WaitForLifestream = LoopFlag("dutyflow.loop.wait_ls", settings.WaitForLifestream, _hasLifestreamBusy);
                settings.WaitForSnd = LoopFlag("dutyflow.loop.wait_snd", settings.WaitForSnd, _hasSnd);
                if (!_hasLifestreamBusy || !_hasSnd)
                    UiText.Wrapped(App.Loc("dutyflow.loop.wait_missing_hint")); // 插件不支持时不可新增勾选
                break;
            case DutyMaintenanceStep.Commands:
                DrawLoopCommands(settings);
                break;
            case DutyMaintenanceStep.ExtractMateria:
                DrawMateriaSettings(options, phase);
                break;
            case DutyMaintenanceStep.StoreToFreeSlots:
                if (!_hasStorage) RuleNote(App.Loc("dutyflow.loop.bag_missing")); // 需要新版背包服务
                settings.StoreBelowFreeSlots = RuleNumber("dutyflow.loop.storage_below", settings.StoreBelowFreeSlots, 1, 140, "##df-storage-below");
                settings.StorageTargetFreeSlots = RuleNumber("dutyflow.loop.storage_target", settings.StorageTargetFreeSlots, 1, 140, "##df-storage-target");
                if (!settings.ValidStorageRules())
                {
                    RuleNote(App.Loc("dutyflow.loop.storage_invalid_hint")); // 目标不能小于触发值
                    if ((options.StoragePhases & phase) != 0)
                    {
                        options.StoragePhases &= ~phase;
                        _changed = true;
                    }
                }
                else
                {
                    RuleNote(App.Loc("dutyflow.loop.storage_hint")); // 合堆后只存不取
                    if (phase != DutyLoopPhase.After && options.StopEnabled && options.StopFreeSlots >= 0)
                        RuleNote(App.Loc("dutyflow.loop.storage_stop_hint")); // 停止条件优先
                    if (_hasStorage) DrawStoragePreview(settings);
                }
                break;
            case DutyMaintenanceStep.Desynthesize:
            case DutyMaintenanceStep.Restock:
                if (!(step == DutyMaintenanceStep.Desynthesize ? _hasDesynthRules : _hasInventoryRules))
                    RuleNote(App.Loc("dutyflow.loop.bag_missing")); // 需要新版背包服务
                if (step == DutyMaintenanceStep.Desynthesize)
                {
                    var byCategory = settings.DesynthByCategory;
                    DrawDesynthRules(settings);
                    // 切换范围时保留两边的选项，但不沿用另一种模式的执行开关。
                    if ((options.DesynthPhases & phase) != 0 &&
                        (byCategory != settings.DesynthByCategory || !CanDesynthTarget(settings)))
                    {
                        options.DesynthPhases &= ~phase;
                        _changed = true;
                    }
                }
                else
                {
                    DrawRestockRules(settings);
                    if ((options.RestockPhases & phase) != 0 && !CanRestock(settings))
                    {
                        options.RestockPhases &= ~phase;
                        _changed = true;
                    }
                }
                UiLayout.Divider();
                break;
        }
    }

    private (DutyLoopPhaseSettings Settings, ulong Owner, int Target, long Until, string Message)? _storagePreview;

    private void DrawStoragePreview(DutyLoopPhaseSettings settings)
    {
        var owner = _loopPlayer is { IsLoaded: true } player ? player.ContentId : 0UL;
        var now = _clock.ElapsedMs;
        if (IslandButton.Draw("##df-storage-check", App.Loc("dutyflow.loop.storage_preview"), // 预估空格
                IslandButtonKind.Bordered, UiColors.Accent(), enabled: owner != 0))
        {
            var message = MemApiDutyLoop.PreviewStorage(_pluginInterface, owner, settings) switch
            {
                { Predicted: >= 0 } estimate => App.Loc("dutyflow.loop.storage_estimate_hint", estimate.Free, estimate.Predicted), // 当前和预计空格
                { } bag => App.Loc("dutyflow.loop.storage_read_hint", bag.Free), // 需要实读仓库
                _ => App.Loc("dutyflow.loop.storage_unavailable_hint") // 暂不可预览
            };
            _storagePreview = (settings, owner, settings.StorageTargetFreeSlots, now + 10000, message);
        }
        if (_storagePreview is { } result && result.Owner == owner && now < result.Until &&
            ReferenceEquals(result.Settings, settings) && result.Target == settings.StorageTargetFreeSlots)
            RuleNote(result.Message);
    }

    private static readonly string[] MateriaSources = ["Daily Routines", "CrossSort"];

    internal static DutyMateriaProvider? ResolveMateriaProvider(DutyLoopOptions options, DutyLoopPhase phase,
        bool dr, bool cross)
    {
        var saved = options.Settings(phase).MateriaProvider;
        if ((options.MateriaPhases & phase) == 0)
        {
            if (dr && cross) return saved ?? DutyMateriaProvider.DailyRoutines;
            if (dr) return DutyMateriaProvider.DailyRoutines;
            return cross ? DutyMateriaProvider.CrossSort : null;
        }
        // 已启用时保持原处理范围，不因插件卸载而扩大到兵装库和背包。
        return (saved ?? DutyMateriaProvider.CrossSort) switch
        {
            DutyMateriaProvider.DailyRoutines when dr => DutyMateriaProvider.DailyRoutines,
            DutyMateriaProvider.CrossSort when cross => DutyMateriaProvider.CrossSort,
            _ => null
        };
    }

    private void DrawMateriaSettings(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var source = ResolveMateriaProvider(options, phase, _hasDrMateria, _hasCrossSortInventory);
        if (source == null)
        {
            UiText.Wrapped(_hasDrMateria || _hasCrossSortInventory
                ? App.Loc("dutyflow.loop.materia_offline_hint") // 原服务离线
                : App.Loc("dutyflow.loop.materia_missing_hint")); // 需要精炼插件
            return;
        }
        if (_hasDrMateria && _hasCrossSortInventory)
        {
            var selected = (int)source.Value;
            if (SegmentedTabs.Draw("##df-materia-source", MateriaSources, ref selected))
            {
                options.Settings(phase).MateriaProvider = source = (DutyMateriaProvider)selected;
                _changed = true;
            }
        }
        if (source == DutyMateriaProvider.CrossSort) DrawCrossSortPage("materia");
        UiText.Wrapped(source == DutyMateriaProvider.DailyRoutines
            ? App.Loc("dutyflow.loop.materia_dr_hint") // 全部装备
            : App.Loc("dutyflow.loop.materia_hint")); // 仅穿戴中
    }

    private static readonly DutyLoopPhase[] LoopPhases = [DutyLoopPhase.Before, DutyLoopPhase.Between, DutyLoopPhase.After];

    internal static DutyLoopPhase EffectiveRepairPhases(DutyRunPlan plan)
    {
        var phases = plan.LoopOptions.RepairPhases;
        foreach (var phase in LoopPhases)
            if (plan.LoopOptions.Settings(phase).RepairMode == DutyRepairMode.Disabled)
                phases &= ~phase;
        return phases;
    }

    internal static void SetRepairPhases(DutyRunPlan plan, DutyLoopPhase phases)
    {
        plan.LoopOptions.RepairPhases = phases;
        foreach (var phase in LoopPhases)
        {
            var settings = plan.LoopOptions.Settings(phase);
            if ((phases & phase) != 0 && settings.RepairMode == DutyRepairMode.Disabled)
                settings.RepairMode = DutyRepairMode.SelfThenNpc;
        }
    }

    private void DrawRepairSettings(DutyLoopPhaseSettings settings)
    {
        var mode = (int)settings.RepairMode - 1;
        if (SegmentedTabs.Draw("##df-repair-mode", _repairTabs, ref mode))
        {
            settings.RepairMode = (DutyRepairMode)(mode + 1);
            _changed = true;
        }
        settings.RepairThresholdPercent = LoopNumber("dutyflow.loop.dur", settings.RepairThresholdPercent, 0, 99);
        if (settings.RepairMode != DutyRepairMode.SelfDarkMatter)
            settings.RepairNpcSearchRangeYalms = LoopNumber("dutyflow.loop.range", settings.RepairNpcSearchRangeYalms, 5, 60);
    }
}
