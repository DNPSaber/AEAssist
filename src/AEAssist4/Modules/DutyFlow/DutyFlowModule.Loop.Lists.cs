using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.DutyFlow;

internal sealed partial class DutyFlowModule
{
    private static readonly string[] CollectionSources = ["GlamourLog", "CrossSort"];
    private int _blueSpellNumber = 1;
    private readonly Dictionary<uint, string> _blueSpellLabels = [];

    private void DrawLoopStops(DutyLoopOptions options, DutyRunPlan plan)
    {
        options.StopEnabled = LoopFlag("dutyflow.loop.stop_enabled", options.StopEnabled);
        using var disabled = UiLayout.Disabled(!options.StopEnabled);
        UiText.Wrapped(App.Loc("dutyflow.loop.stop_hint")); // 任一条件达成即停止，等级和装等填 0 关闭
        options.StopLevel = LoopNumber("dutyflow.loop.stop_level", options.StopLevel, 0, 100);
        options.StopItemLevel = LoopNumber("dutyflow.loop.stop_ilvl", options.StopItemLevel, 0, 9999);
        options.StopNoRestedXp = LoopFlag("dutyflow.loop.stop_rested", options.StopNoRestedXp);
        var slots = LoopFlag("dutyflow.loop.stop_slots", options.StopFreeSlots >= 0);
        options.StopFreeSlots = slots ? LoopNumber("dutyflow.loop.stop_slots_at", Math.Max(0, options.StopFreeSlots), 0, 139) : -1;
        var hasCollection = _hasGlamourLog || _hasCrossSortCollection;
        options.StopCollectionComplete = LoopFlag("dutyflow.loop.stop_collection", options.StopCollectionComplete, hasCollection);
        if (!hasCollection)
            UiTooltip.ForLast(App.Loc("dutyflow.loop.collection_missing_hint"), allowWhenDisabled: true); // 需要 GlamourLog 或支持收藏查询的 CrossSort。
        else if (options.StopCollectionComplete && _hasGlamourLog && _hasCrossSortCollection)
        {
            // 只有一个来源时自动使用，不覆盖两个插件同时可用时的选择。
            var source = options.CollectionProvider == DutyCollectionProvider.CrossSort ? 1 : 0;
            if (SegmentedTabs.Draw("##df-collection-source", CollectionSources, ref source))
            {
                options.CollectionProvider = (DutyCollectionProvider)source;
                if (options.CollectionProvider == DutyCollectionProvider.GlamourLog)
                    options.CollectionGoal = null;
                _changed = true;
            }
        }
        if (options.StopCollectionComplete)
            DrawCollectionGoal(plan);
        UiLayout.Divider();
        UiText.Label(App.Loc("dutyflow.loop.stop_items")); // 主背包物品
        if (options.StopItems.Count > 1)
            options.StopItemsAll = DrawMatchMode("##df-match-items", options.StopItemsAll);
        for (var i = 0; i < options.StopItems.Count; i++)
        {
            using var id = ImRaii.PushId(i);
            var item = options.StopItems[i];
            item.ItemId = (uint)LoopNumber("dutyflow.loop.stop_item", (int)item.ItemId, 0, 999999);
            InlineLoopControl(App.Loc("dutyflow.loop.remove")); // 移除
            if (RemoveLoopRow())
            {
                options.StopItems.RemoveAt(i);
                break;
            }
            item.Quantity = LoopNumber("dutyflow.loop.stop_quantity", item.Quantity, 0, 999999);
            var name = item.ItemId == 0 ? null : _data.GetItemName(item.ItemId);
            if (!string.IsNullOrEmpty(name)) UiText.Wrapped(name);
            if (string.IsNullOrEmpty(name) || item.Quantity == 0)
                UiText.Wrapped(App.Loc("dutyflow.loop.stop_item_hint")); // 填写物品 ID 和数量
        }
        if (IslandButton.Draw("##df-add-item", App.Loc("dutyflow.loop.add_item"), IslandButtonKind.Bordered, UiColors.Accent())) // 添加物品
        {
            options.StopItems.Add(new DutyStopItem());
            _changed = true;
        }

        UiLayout.Divider();
        using var blue = ImRaii.PushId("##df-blue");
        UiText.Label(App.Loc("dutyflow.loop.stop_blue")); // 青魔法图鉴
        if (options.StopBlueSpells.Length > 1)
            options.StopBlueSpellsAll = DrawMatchMode("##df-match-spells", options.StopBlueSpellsAll);
        var label = SettingSearch.Label("dutyflow.loop.blue_number"); // 图鉴编号
        using (UiLayout.WithLabeledItemWidth(RunCountInputWidth, label))
            UiInput.DigitsInt(label, ref _blueSpellNumber, 1, 255);
        var add = App.Loc("dutyflow.loop.add_blue"); // 添加青魔法
        InlineLoopControl(add);
        if (IslandButton.Draw("##df-add-blue", add, IslandButtonKind.Bordered, UiColors.Accent(),
                enabled: !options.StopBlueSpells.Contains((uint)_blueSpellNumber)))
        {
            options.StopBlueSpells = [..options.StopBlueSpells, (uint)_blueSpellNumber];
            _changed = true;
        }
        var spells = options.StopBlueSpells;
        for (var i = 0; i < spells.Length; i++)
        {
            var number = spells[i];
            using var id = ImRaii.PushId((int)number);
            if (!_blueSpellLabels.TryGetValue(number, out var name))
                _blueSpellLabels[number] = name = App.Loc("dutyflow.loop.blue_row", number); // 图鉴第 N 号
            UiText.Label(name);
            InlineLoopControl(App.Loc("dutyflow.loop.remove")); // 移除
            if (!RemoveLoopRow()) continue;
            options.StopBlueSpells = [..spells.AsSpan(0, i), ..spells.AsSpan(i + 1)];
            break;
        }
    }

    private bool DrawMatchMode(string id, bool all)
    {
        var mode = all ? 1 : 0;
        if (SegmentedTabs.Draw(id, _matchTabs, ref mode)) _changed = true;
        return mode == 1;
    }

    private bool RemoveLoopRow()
    {
        if (!IslandButton.Draw("##df-remove", App.Loc("dutyflow.loop.remove"), IslandButtonKind.Ghost, UiColors.Accent())) // 移除
            return false;
        _changed = true;
        return true;
    }

    private void DrawLoopCommands(DutyLoopPhaseSettings settings)
    {
        UiText.Wrapped(App.Loc("dutyflow.loop.commands_hint")); // 仅执行已注册的本地插件命令
        var commands = settings.Commands;
        for (var i = 0; i < commands.Length; i++)
        {
            using var id = ImRaii.PushId(i);
            var command = commands[i] ?? string.Empty;
            var label = SettingSearch.Label("dutyflow.loop.command"); // 命令
            using (UiLayout.WithLabeledItemWidth(FormComboWidth, label))
            {
                if (UiInput.Text(label, ref command, 501))
                {
                    commands[i] = command;
                    _changed = true;
                }
            }
            InlineLoopControl(App.Loc("dutyflow.loop.up")); // 上移
            if (IslandButton.Draw("##df-command-up", App.Loc("dutyflow.loop.up"), IslandButtonKind.Ghost, UiColors.Accent(), enabled: i > 0)) // 上移
            {
                (commands[i - 1], commands[i]) = (commands[i], commands[i - 1]);
                _changed = true;
            }
            InlineLoopControl(App.Loc("dutyflow.loop.down")); // 下移
            if (IslandButton.Draw("##df-command-down", App.Loc("dutyflow.loop.down"), IslandButtonKind.Ghost, UiColors.Accent(), enabled: i + 1 < commands.Length)) // 下移
            {
                (commands[i + 1], commands[i]) = (commands[i], commands[i + 1]);
                _changed = true;
            }
            InlineLoopControl(App.Loc("dutyflow.loop.remove")); // 移除
            if (!RemoveLoopRow()) continue;
            settings.Commands = [..commands.AsSpan(0, i), ..commands.AsSpan(i + 1)];
            break;
        }
        if (IslandButton.Draw("##df-add-command", App.Loc("dutyflow.loop.add_command"), IslandButtonKind.Bordered, UiColors.Accent(), enabled: commands.Length < 16)) // 添加命令
        {
            settings.Commands = [..commands, string.Empty];
            _changed = true;
        }
        if (!settings.ValidCommands()) UiText.Wrapped(App.Loc("dutyflow.loop.invalid_commands_hint")); // 需至少一条完整命令
    }
}
