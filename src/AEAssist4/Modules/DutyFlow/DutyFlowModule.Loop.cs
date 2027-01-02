using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    private int _loopTab;
    private readonly bool[] _showTiming = new bool[3];
    private readonly int[] _expandedLoopRows = new int[3];
    private DutyLoopOptions? _loopEditor;
    private bool _pickLoopSource, _copiedLoopPhase;
    private string? _loopLanguage;
    private string[] _loopTabs = [], _potionTabs = [], _loopStepNames = [], _repairTabs = [], _matchTabs = [];
    private static readonly string[] Providers = ["AutoRetainer", "CrossSort"];
    private long _nextDependencyCheck;
    private bool _hasDrMateria, _hasInventoryRules, _hasStorage, _hasDesynthRules, _hasGearsetter, _hasGearUpgrades;
    private bool _hasCrossSortCompany, _hasCrossSortInventory, _hasAutoRetainer, _hasLifestream;
    private bool _hasGlamourLog, _hasCrossSortCollection, _hasSnd, _hasLifestreamBusy;

    private void DrawLoopSettings(DutyRunPlan plan, string lang)
    {
        var options = plan.LoopOptions;
        // 只在旧方案首次进入时读取原战备选项，与未打开设置页直接运行的迁移规则一致。
        if (options.BeforeSettings == null || options.BetweenSettings == null || options.AfterSettings == null)
            options.EnsurePhaseSettings(DutyFlowService.BuildPrepOptions(plan));

        if (!ReferenceEquals(_loopEditor, options))
        {
            _loopEditor = options;
            _pickLoopSource = _copiedLoopPhase = false;
            Array.Clear(_expandedLoopRows);
            Array.Clear(_showTiming);
            Array.Fill(_companyPage, -1);
        }
        // 全局搜索仍能定位到迁入阶段设置的食物下拉框。
        if (SettingSearch.Seeking && SettingSearch.IsTarget("dutyflow.food"))
        {
            if (_loopTab >= 2) _loopTab = 0;
            _expandedLoopRows[_loopTab] |= 1 << (int)DutyMaintenanceStep.Supplies;
        }

        if (_loopLanguage != lang)
        {
            _loopLanguage = lang;
            _blueSpellLabels.Clear();
            _turnInNames.Clear();
            _gearLabels.Clear();
            _blockedCount = -1;
            _desynthModes = [App.Loc("dutyflow.loop.desynth_one"), App.Loc("dutyflow.loop.desynth_categories")]; // 指定装备、按类别
            _companyTabs = [App.Loc("dutyflow.loop.delivery_rules"), App.Loc("dutyflow.loop.exchange_rules")]; // 交装规则、兑换规则
            _offerPayload = null;
            _loopTabs = [App.Loc("dutyflow.loop.before"), App.Loc("dutyflow.loop.between"), App.Loc("dutyflow.loop.after"), App.Loc("dutyflow.loop.stop")]; // 循环前、循环间、结束后、停止条件
            _matchTabs = [App.Loc("dutyflow.loop.any"), App.Loc("dutyflow.loop.all")]; // 任一、全部
            _potionTabs = [App.Loc("dutyflow.loop.potion_base"), App.Loc("dutyflow.loop.potion_high"), App.Loc("dutyflow.loop.potion_best")]; // 精炼药、强精炼药、极精炼药
            _loopStepNames = new string[(int)DutyMaintenanceStep.StoreToFreeSlots + 1];
            _loopStepNames[(int)DutyMaintenanceStep.Equipment] = App.Loc("dutyflow.loop.equipment"); // 装备
            _loopStepNames[(int)DutyMaintenanceStep.ExtractMateria] = App.Loc("dutyflow.loop.materia"); // 精炼魔晶石
            _loopStepNames[(int)DutyMaintenanceStep.Desynthesize] = App.Loc("dutyflow.loop.desynth"); // 分解
            _loopStepNames[(int)DutyMaintenanceStep.Restock] = App.Loc("dutyflow.loop.restock"); // 补货
            _loopStepNames[(int)DutyMaintenanceStep.StoreToFreeSlots] = App.Loc("dutyflow.loop.storage"); // 腾出背包空格
            _loopStepNames[(int)DutyMaintenanceStep.Supplies] = App.Loc("dutyflow.loop.supplies"); // 补给
            _loopStepNames[(int)DutyMaintenanceStep.Company] = App.Loc("dutyflow.loop.company"); // 军团
            _loopStepNames[(int)DutyMaintenanceStep.Wait] = App.Loc("dutyflow.loop.wait"); // 等待
            _loopStepNames[(int)DutyMaintenanceStep.Commands] = App.Loc("dutyflow.loop.commands"); // 插件命令
            _repairTabs = [App.Loc("dutyflow.loop.dark"), App.Loc("dutyflow.loop.npc"), App.Loc("dutyflow.loop.both")]; // 自修、找 NPC、优先自修
        }

        RefreshLoopProviders();
        UiLayout.Divider();
        UiText.Label(App.Loc("dutyflow.loop.title")); // 循环维护
        if (SegmentedTabs.Draw("##df-loop-phase", _loopTabs, ref _loopTab))
            _pickLoopSource = _copiedLoopPhase = false;
        using var tab = ImRaii.PushId(_loopTab);
        if (_loopTab == 3)
        {
            DrawLoopStops(options, plan);
            return;
        }

        var phase = LoopPhases[_loopTab];
        options.EnabledPhases = TogglePhase("dutyflow.loop.enabled", options.EnabledPhases, phase);
        InlineLoopControl(App.Loc("dutyflow.loop.copy")); // 从其他阶段复制
        DrawPhaseTools(options, phase);
        if (phase == DutyLoopPhase.After)
        {
            options.NotifyOnFinish = LoopFlag("dutyflow.loop.notify", options.NotifyOnFinish);
            InlineLoopControl(App.Loc("dutyflow.loop.sound")); // 任务提示音
            using (UiLayout.Disabled(!options.NotifyOnFinish))
                options.PlaySoundOnFinish = LoopFlag("dutyflow.loop.sound", options.PlaySoundOnFinish);
        }
        if (!options.Enabled(phase))
            UiText.Wrapped(App.Loc("dutyflow.loop.disabled_hint")); // 暂停该阶段，保留原设置
        using (UiLayout.Disabled(!options.Enabled(phase)))
        {
            if (_showTiming[_loopTab])
            {
                using var indent = UiLayout.Indent();
                if (phase == DutyLoopPhase.Between)
                {
                    options.BetweenDelaySec = LoopNumber("dutyflow.loop.delay", options.BetweenDelaySec, 0, 600);
                    UiText.Wrapped(App.Loc("dutyflow.loop.delay_hint")); // 退本读图完毕后、维护开始前
                }
                var settings = options.Settings(phase);
                settings.TimeoutSec = LoopNumber("dutyflow.loop.timeout", settings.TimeoutSec, 1, 1800);
                UiTooltip.ForLast(App.Loc("dutyflow.loop.timeout_hint")); // 超时上限
            }
            UiText.Wrapped(App.Loc("dutyflow.loop.order_hint")); // 由上到下执行，点击名称展开
            DrawLoopRows(plan, phase, lang);
        }
    }

    private void DrawPhaseTools(DutyLoopOptions options, DutyLoopPhase phase)
    {
        var accent = UiColors.Accent();
        if (IslandButton.Draw("##df-copy-phase", App.Loc("dutyflow.loop.copy"), IslandButtonKind.Chip, accent, isOn: _pickLoopSource)) // 从其他阶段复制
        {
            _pickLoopSource = !_pickLoopSource;
            _copiedLoopPhase = false;
        }
        var runLabel = App.Loc("dutyflow.loop.run_phase"); // 仅执行本阶段
        InlineLoopControl(runLabel);
        var canRun = options.Enabled(phase) && _service.CanStartMaintenanceOnly;
        // 单次维护由服务负责角色与环境检查，不将临时运行状态持久化为自动排本。
        if (IslandButton.Draw("##df-run-phase", runLabel, IslandButtonKind.Bordered, accent, enabled: canRun))
            _service.StartMaintenanceOnly(phase);
        UiTooltip.ForLast(App.Loc("dutyflow.loop.run_phase_hint")); // 真实执行已勾选的操作，不排本
        var timing = App.Loc("dutyflow.loop.timing"); // 计时设置
        InlineLoopControl(timing);
        if (IslandButton.Draw("##df-timing", timing, IslandButtonKind.Chip, accent, isOn: _showTiming[_loopTab],
                chevron: true, chevronTurn: _showTiming[_loopTab] ? 1f : 0f))
            _showTiming[_loopTab] = !_showTiming[_loopTab];
        if (_pickLoopSource)
        {
            UiText.Wrapped(App.Loc("dutyflow.loop.copy_hint")); // 复制支持的操作、参数和顺序，保留阶段开关
            for (var i = 0; i < LoopPhases.Length; i++)
            {
                if (i == _loopTab) continue;
                using var id = ImRaii.PushId(_loopTabs[i]);
                if (!IslandButton.Draw("##df-source", _loopTabs[i], IslandButtonKind.Bordered, accent)) continue;
                options.CopyPhase(LoopPhases[i], phase);
                _changed = _copiedLoopPhase = true;
                _pickLoopSource = false;
                break;
            }
        }
        if (_copiedLoopPhase)
            UiText.Wrapped(App.Loc("dutyflow.loop.copied_hint")); // 已复制
    }

    private void DrawLoopRows(DutyRunPlan plan, DutyLoopPhase phase, string lang)
    {
        var options = plan.LoopOptions;
        var order = options.Order(phase);
        // 结束后不补给。隐藏这一步，但保留它在复制给其他阶段时的位置。
        Span<int> visible = stackalloc int[order.Length];
        var count = 0;
        for (var i = 0; i < order.Length; i++)
            if (phase != DutyLoopPhase.After || order[i] != DutyMaintenanceStep.Supplies)
                visible[count++] = i;

        var accent = UiColors.Accent();
        var from = -1;
        var to = -1;
        for (var i = 0; i < count; i++)
        {
            var step = order[visible[i]];
            using var id = ImRaii.PushId((int)step);
            if (IslandButton.Draw("##df-up", App.Loc("dutyflow.loop.up"), IslandButtonKind.Ghost, accent, enabled: i > 0)) // 上移
                (from, to) = (visible[i], visible[i - 1]);
            UiLayout.SameLine();
            if (IslandButton.Draw("##df-down", App.Loc("dutyflow.loop.down"), IslandButtonKind.Ghost, accent, enabled: i + 1 < count)) // 下移
                (from, to) = (visible[i], visible[i + 1]);
            UiLayout.SameLine();
            var open = DrawLoopHeader(_loopStepNames[(int)step], (int)step);
            if (DrawStepSwitches(plan, phase, step))
            {
                open = true;
                _expandedLoopRows[_loopTab] |= 1 << (int)step;
            }
            if (!open) continue;
            using var indent = UiLayout.Indent();
            DrawStepSettings(options, phase, step, lang);
        }
        // 一帧画完再交换，避免同一行在这一帧里出现两次。
        if (from >= 0)
        {
            (order[from], order[to]) = (order[to], order[from]);
            _changed = true;
        }

        // 空格复查是整阶段的收尾检查，不能移到清包或交装之前。
        UiLayout.Divider();
        var inventory = DrawLoopHeader(App.Loc("dutyflow.loop.slots"), _loopStepNames.Length); // 背包复查
        var previous = options.InventoryPhases;
        options.InventoryPhases = InlinePhase("dutyflow.loop.on", options.InventoryPhases, phase);
        if ((options.InventoryPhases & ~previous) != 0)
        {
            inventory = true;
            _expandedLoopRows[_loopTab] |= 1 << _loopStepNames.Length;
        }
        if (inventory)
        {
            using var indent = UiLayout.Indent();
            var settings = options.Settings(phase);
            settings.MinimumFreeSlots = LoopNumber("dutyflow.loop.minimum", settings.MinimumFreeSlots, 0, 140);
            UiText.Wrapped(App.Loc("dutyflow.loop.minimum_hint")); // 空格不足时中止
        }
    }

    private bool DrawLoopHeader(string label, int index)
    {
        var mask = 1 << index;
        var open = (_expandedLoopRows[_loopTab] & mask) != 0;
        var turn = UiAnim.Toggle(ImGui.GetID("##df-expand"), open, UiAnim.StateSeconds);
        if (IslandButton.Draw("##df-details", label, IslandButtonKind.Chip, UiColors.Accent(),
                isOn: open, chevron: true, chevronTurn: turn))
        {
            _expandedLoopRows[_loopTab] ^= mask;
            open = !open;
        }
        return open;
    }

    private void RefreshLoopProviders()
    {
        var now = _clock.ElapsedMs;
        if (now < _nextDependencyCheck) return;
        _nextDependencyCheck = now + 1000;
        bool crossSort = false, autoRetainer = false, lifestream = false, glamourLog = false, snd = false;
        foreach (var plugin in _pluginInterface.InstalledPlugins)
        {
            if (!plugin.IsLoaded) continue;
            crossSort |= plugin.InternalName == "CrossSort";
            autoRetainer |= plugin.InternalName == "AutoRetainer";
            glamourLog |= plugin.InternalName == "GlamourLog";
            snd |= plugin.InternalName == "SomethingNeedDoing";
            lifestream |= plugin.InternalName == "Lifestream";
        }
        // CrossSort 的背包与军团接口分版本，已加载并不意味着两套服务同时可用。
        var services = MemApiDutyLoop.AvailableServices(_pluginInterface);
        _hasDrMateria = MemApiDutyLoop.HasDrMateria(_pluginInterface, _commandManager);
        _hasCrossSortCompany = crossSort && services.Company;
        _hasCrossSortInventory = crossSort && services.Inventory;
        _hasInventoryRules = crossSort && MemApiDutyLoop.HasInventoryRules(_pluginInterface);
        _hasStorage = crossSort && MemApiDutyLoop.HasStorageService(_pluginInterface);
        _hasDesynthRules = crossSort && MemApiDutyLoop.HasDesynthRules(_pluginInterface);
        _hasGearsetter = MemApiDutyLoop.HasGearsetter(_pluginInterface);
        _hasGearUpgrades = crossSort && MemApiDutyLoop.HasGearUpgrades(_pluginInterface);
        _hasAutoRetainer = autoRetainer && services.AutoRetainer;
        _hasGlamourLog = glamourLog && MemApiDutyLoop.HasCollectionService(_pluginInterface);
        _hasCrossSortCollection = crossSort && MemApiDutyLoop.HasCrossSortCollection(_pluginInterface);
        _hasCollectionDetails = crossSort && MemApiDutyLoop.HasCollectionDetails(_pluginInterface);
        _hasSnd = snd && MemApiDutyLoop.HasSndService(_pluginInterface);
        _hasLifestreamBusy = lifestream && MemApiDutyLoop.HasLifestreamBusyService(_pluginInterface);
        _hasLifestream = lifestream && services.Lifestream;
    }

    // 按上一控件的实际右边缘判断剩余宽度，窄窗口和英文长标签自动换行。
    private static void InlineLoopControl(string label)
    {
        var style = ImGui.GetStyle();
        var width = ImGui.GetFrameHeight() + ImGui.CalcTextSize(UiText.VisibleSpan(label)).X
            + style.ItemInnerSpacing.X + style.ItemSpacing.X;
        if (ImGui.GetItemRectMax().X + width <= ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X)
            UiLayout.SameLine();
    }

    private DutyLoopPhase InlinePhase(string key, DutyLoopPhase phases, DutyLoopPhase phase, bool canEnable = true)
    {
        InlineLoopControl(App.Loc(key));
        return TogglePhase(key, phases, phase, canEnable);
    }

    private bool LoopFlag(string key, bool value, bool canEnable = true)
    {
        var locked = !canEnable && !value;
        using var disabled = UiLayout.Disabled(locked);
        if (ConfigCheckbox.Draw(SettingSearch.Label(key), ref value))
        {
            if (locked) return false;
            _changed = true;
        }
        return value;
    }

    private DutyLoopPhase TogglePhase(string key, DutyLoopPhase phases, DutyLoopPhase phase, bool canEnable = true)
    {
        var on = LoopFlag(key, (phases & phase) != 0, canEnable);
        return on ? phases | phase : phases & ~phase;
    }

    private float LoopNumber(string key, float value, int minimum, int maximum)
    {
        var next = LoopNumber(key, (int)value, minimum, maximum);
        return next == (int)value ? value : next;
    }

    private int LoopNumber(string key, int value, int minimum, int maximum)
    {
        var label = SettingSearch.Label(key);
        using (UiLayout.WithLabeledItemWidth(RunCountInputWidth, label))
            if (UiInput.DigitsInt(label, ref value, minimum, maximum)) _changed = true;
        return value;
    }
}
