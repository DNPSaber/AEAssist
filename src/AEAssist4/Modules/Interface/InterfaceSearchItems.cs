using System.Collections.Immutable;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;

namespace AEAssist4.Interface;

// 界面与 HUD 设置的搜索分组及行标识。
internal static class InterfaceSearchItems
{
    private const string Module = "interface";
    private const string Positional = InterfaceModule.PositionalKey;
    private static readonly ImmutableArray<string> GlassDetails =
        ["config.glass_opacity", "config.glass_panel_opacity", "config.glass_card_opacity", "config.glass_blur"];
    private static readonly ImmutableArray<string> SlotIds = Enumerable.Range(TankSupportBarSettings.FirstSlot, TankSupportBarSettings.SlotCount)
        .Select(static slot => $"ts-bind-{slot}").ToImmutableArray();

    internal static bool ShowGlassDetails => SettingSearch.Target is { } key && GlassDetails.Contains(key);

    internal static string SlotId(int index) => SlotIds[index];

    internal static void Register(SettingSearchCatalog catalog)
    {
        const string appearance = "config.appearance_section";
        catalog.Add(Module, 0, "module.interface", "hud_edit.enter", "hud_edit.snap_grid");
        catalog.Add(Module, 0, "interface.tab_general", "config.language_section", appearance);
        catalog.Add(Module, 0, appearance, "config.dock_icon_show", "config.dock_icon_size",
            "combat.simulate_hotbar_press", "config.keep_windows_in_screen");
        catalog.AddItem(Module, 0, appearance, "config.glass_effect", keywords: "mouse");
        catalog.Add(Module, 0, appearance, GlassDetails.AsSpan());

        const string visibility = "interface.visibility_section";
        const string capsule = "interface.capsule_section";
        const string tank = "interface.tank_support_section";
        const string overlay = "config.overlay_style_section";
        catalog.Add(Module, 1, "interface.tab_overlay", visibility, capsule, tank, overlay);
        catalog.Add(Module, 1, visibility, "interface.visibility_controls", "interface.visibility_hotkeys",
            "interface.visibility_capsule", "interface.visibility_tank", "interface.visibility_radar",
            "interface.visibility_hide_quest_event");
        catalog.Add(Module, 1, capsule, "interface.capsule_visible", "interface.capsule_position_locked", "interface.capsule_compact",
            "interface.capsule_compact_hide_overlays", "interface.capsule_activity_visible",
            "interface.capsule_toggle", "interface.capsule_gauge",
            "interface.capsule_mechanic", "interface.capsule_target_hints",
            "interface.capsule_scale", "interface.capsule_background_alpha");
        catalog.Add(Module, 1, tank, "interface.tank_support_enable", "interface.tank_support_icon_size",
            "interface.tank_support_lock", "interface.tank_support_background", "interface.tank_support_bindings");
        for (var i = 0; i < SlotIds.Length; i++)
            catalog.AddItem(Module, 1, "interface.tank_support_bindings", "interface.tank_support_slot",
                target: SlotId(i), argument: TankSupportBarSettings.FirstSlot + i);
        catalog.Add(Module, 1, overlay, "combat.overlay_accent", "combat.hub_icon_size", "combat.hub_pill_height",
            "combat.hub_item_spacing", "combat.overlay_alpha", "combat.hub_hide_title_when_locked", "combat.hub_pane_titles");
        catalog.AddItem(Module, 1, overlay, "combat.overlay_clickthrough", keywords: "mouse");

        const string hint = Positional + "section_hint";
        const string ranges = Positional + "section_ranges";
        const string point = Positional + "section_point";
        catalog.Add(Module, 2, "interface.tab_positional", hint, ranges, point);
        catalog.Add(Module, 2, hint, "combat.show_melee_positional_indicator", Positional + "style", Positional + "size",
            Positional + "thickness", Positional + "aligned_color", Positional + "aligned_opacity",
            Positional + "adjust_color", Positional + "adjust_opacity");
        AddPen(hint, Positional + "border");
        AddPen(ranges, Positional + "attack_range");
        AddPen(ranges, Positional + "gibbon_range");
        catalog.Add(Module, 2, ranges, Positional + "gibbon_range_extra_distance",
            Positional + "range_ring_self_height", Positional + "range_ring_hide_ranged");
        AddPen(point, Positional + "player_point");
        catalog.Add(Module, 2, point, Positional + "player_point_combat_only", Positional + "player_point_auto_color");

        void AddPen(string category, string key) =>
            catalog.Add(Module, 2, category, key, key + "_color", key + "_opacity", key + "_thickness");
    }
}
