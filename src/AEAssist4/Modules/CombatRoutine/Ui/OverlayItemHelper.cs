using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Windows;

namespace AEAssist4.CombatRoutine.Ui;

// 主题主色预设定义（外观页固定色板，宿主设置不再配置预设色）。
internal readonly record struct AccentColorPreset(
    string Key,
    string LabelKey,
    double R,
    double G,
    double B)
{
    public Vector4 ToVector4() => new((float)R, (float)G, (float)B, 1f);
}

// 浮层与总览窗口共用的纯逻辑辅助函数（文案键查找、热键绑定反查、主色预设等，零 ImGui 依赖）。
internal static class OverlayItemHelper
{
    internal static readonly System.Collections.Immutable.ImmutableArray<AccentColorPreset> AccentPresets =
    [
        new("periwinkle", "combat.hub_color_periwinkle", 0.545, 0.608, 1.0), // 雾蓝（默认）
        new("ice-blue", "combat.hub_color_ice_blue", 0.35, 0.65, 0.95),   // 冰蓝
        new("emerald", "combat.hub_color_emerald", 0.18, 0.72, 0.45),     // 翠绿
        new("amber", "combat.hub_color_amber", 0.90, 0.62, 0.16),         // 琥珀
        new("crimson", "combat.hub_color_crimson", 0.85, 0.28, 0.30),     // 绯红
    ];

    internal static string? PaneTitleKey(IRotationUiSession ui, string paneKey)
    {
        foreach (var pane in ui.Panes)
            if (string.Equals(pane.Key, paneKey, StringComparison.Ordinal))
                return pane.TitleKey;
        return null;
    }

    internal static OverlayPaneKind? PaneKind(IRotationUiSession ui, string paneKey)
    {
        foreach (var pane in ui.Panes)
            if (string.Equals(pane.Key, paneKey, StringComparison.Ordinal))
                return pane.Kind;
        return null;
    }

    internal static string OverlayItemLabel(IRotationUiSession ui, string itemKey, IMemApiData? data = null)
    {
        if (FindCustomHotkey(ui, itemKey) is { } custom)
            return CustomHotkeyActionCatalog.ResolveDisplayName(custom, data);
        if (FrameworkCombatToggle.FindOverlayToggle(itemKey, ui.Definition.Controls, ui.Definition.Hotkeys) is { } toggle)
            return App.Loc(toggle.LabelKey); // 框架开关标签
        foreach (var control in ui.Definition.Controls)
            if (string.Equals(control.Key, itemKey, StringComparison.Ordinal))
                return App.Loc(control.LabelKey); // 控件标签（由 ACR 声明）
        foreach (var hotkey in ui.Definition.Hotkeys)
            if (string.Equals(hotkey.Key, itemKey, StringComparison.Ordinal))
                return App.Loc(hotkey.LabelKey); // 热键标签（由 ACR 声明）
        return itemKey;
    }

    internal static CustomHotkeyDefinition? FindCustomHotkey(IRotationUiSession ui, string key)
    {
        var customHotkeys = ui.CustomHotkeys;
        for (var i = 0; i < customHotkeys.Count; i++)
            if (string.Equals(customHotkeys[i].Key, key, StringComparison.Ordinal))
                return customHotkeys[i];
        return null;
    }

    internal static IReadOnlyList<OverlayPaneLayout> OtherPanes(OverlayLayout layout, string paneKey)
    {
        var others = new List<OverlayPaneLayout>(layout.Panes.Count);
        foreach (var pane in layout.Panes)
            if (!string.Equals(pane.PaneKey, paneKey, StringComparison.Ordinal))
                others.Add(pane);
        return others;
    }

    internal static bool ContainsKey(IReadOnlyList<string> keys, string key)
    {
        for (var index = 0; index < keys.Count; index++)
            if (string.Equals(keys[index], key, StringComparison.Ordinal))
                return true;
        return false;
    }

    internal static IReadOnlyList<string> WithKey(IReadOnlyList<string> keys, string key)
        => ContainsKey(keys, key) ? keys : [.. keys, key];

    internal static IReadOnlyList<string> WithoutKey(IReadOnlyList<string> keys, string key)
    {
        var kept = new List<string>(keys.Count);
        foreach (var entry in keys)
            if (!string.Equals(entry, key, StringComparison.Ordinal))
                kept.Add(entry);
        return kept;
    }

    // 收集控制指定开关的所有热键当前生效键位（仅在悬停等按需路径调用）。
    internal static string? FormatBoundHotkeys(IRotationUiSession session, string controlKey)
    {
        var hotkeys = session.Definition.Hotkeys;
        var mutations = session.Definition.Mutations;
        if (hotkeys.Count == 0)
            return null;

        string? result = null;
        for (var i = 0; i < hotkeys.Count; i++)
        {
            var hotkey = hotkeys[i];
            if (hotkey.Binding.Kind != BindingKind.Mutation)
                continue;

            var matched = false;
            if ((string.Equals(controlKey, FrameworkCombatToggle.Burst.Key, StringComparison.Ordinal)
                    && FrameworkBurst.IsMutation(hotkey.Binding.Name))
                || (string.Equals(controlKey, FrameworkCombatToggle.AutoInterrupt.Key, StringComparison.Ordinal)
                    && FrameworkInterrupt.IsMutation(hotkey.Binding.Name)))
            {
                matched = true;
            }
            else
            {
                for (var m = 0; m < mutations.Count; m++)
                {
                    if (string.Equals(mutations[m].Key, hotkey.Binding.Name, StringComparison.Ordinal)
                        && string.Equals(mutations[m].SettingKey, controlKey, StringComparison.Ordinal))
                    {
                        matched = true;
                        break;
                    }
                }
            }

            if (!matched)
                continue;

            var (enabled, chord) = session.ReadHotkey(hotkey.Key);
            if (!enabled || chord.KeyCode <= 0)
                continue;

            var desc = HotkeyFormatter.Describe(chord);
            result = result is null ? desc : $"{result} / {desc}";
        }

        return result;
    }

    internal static string ResolvePaneDisplayTitle(IRotationUiSession session, string paneKey)
    {
        var titleKey = PaneTitleKey(session, paneKey);
        if (!string.IsNullOrEmpty(titleKey))
            return App.Loc(titleKey); // ACR 声明的窗格标题

        return PaneKind(session, paneKey) switch
        {
            OverlayPaneKind.Hotkeys => App.Loc("combat.hub_pane_hotkeys"),   // 热键浮层
            OverlayPaneKind.Controls => App.Loc("combat.hub_pane_controls"), // 开关浮层
            _ => App.Loc("combat.overlay_pane_section"),                     // 窗格
        };
    }

    internal static Vector4 ToVector4(double[] accent, float alpha = 1f)
    {
        if (accent is { Length: >= 3 })
            return new Vector4((float)accent[0], (float)accent[1], (float)accent[2], alpha);
        var def = OverlayLayoutLimits.DefaultAccentColor();
        return new Vector4((float)def[0], (float)def[1], (float)def[2], alpha);
    }
}
