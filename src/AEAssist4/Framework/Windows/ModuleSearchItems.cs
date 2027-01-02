using AEAssist4.Automation;
using AEAssist4.Framework.Automation;
using AEAssist4.SystemData;

namespace AEAssist4.Framework.Windows;

// 宿主设置项及可搜索的特殊玩法与当前职业位移技能。
internal static class ModuleSearchItems
{
    internal static void Register(SettingSearchCatalog catalog)
    {
        catalog.Add("actions", 0, "actions.cat_action_control", "actions.disable_auto_actions_in_high_end",
            "actions.auto_tank_stance", "actions.auto_anti_knockback", "actions.auto_true_north",
            "actions.auto_autos", "actions.auto_peloton", "actions.peloton_scope");
        catalog.Add("actions", 0, "actions.cat_item_control", "config.potion_section", "config.potion_str",
            "config.potion_dex", "config.potion_int", "config.potion_mind");
        catalog.Add("actions", 0, "actions.cat_interrupt_casting", "actions.queue_manual",
            "actions.clip_gcd_on_manual_movement", "actions.auto_interrupt", "actions.cast_settle_hold_ms",
            "actions.cancel_cast_on_dead_target");
        catalog.Add("actions", 0, "actions.cat_recovery_healing", "actions.auto_cleanse", "actions.living_dead_guard",
            "actions.second_wind_hp", "actions.bloodbath_hp", "actions.lucid_dreaming_mp");
        catalog.Add("actions", 0, "actions.cat_raise_control", "actions.auto_raise", "actions.raise_scope",
            "actions.hardcast_raise", "actions.pause_on_raise_danger");

        catalog.Add("targetselector", 0, "target_selector.tab_settings", "target_selector.enabled",
            "target_selector.prioritize_attack_markers", "target_selector.exclude_ignore_markers",
            "target_selector.exclude_training_dummies", "target_selector.deep_dungeon_unengaged",
            "target_selector.keep_current_target", "target_selector.attack_while_targeting_ally", "target_selector.disable_on_death", "target_selector.priority");

        catalog.Add("mechanics", 0, "mechanics.core_card", "mechanics.enabled", "mechanics.control_movement",
            "mechanics.auto_sprint", "mechanics.auto_approach_target", "mechanics.enable_timeline_choreography",
            "mechanics.auto_interact_in_combat", "mechanics.auto_use_mechanic_duty_actions",
            "mechanics.extra_safety_clearance", "mechanics.async_solver");
        catalog.Add("mechanics", 0, "mechanics.section_radar_2d", "mechanics.radar_enabled",
            "mechanics.radar_camera_up", "mechanics.radar_show_boss_hitbox_rings",
            "mechanics.radar_positionals", "mechanics.radar_roles", "mechanics.radar_arrows",
            "mechanics.radar_show_field_waymarks",
            "mechanics.radar_lock_position", "mechanics.radar_transparent_background",
            "mechanics.radar_danger_highlight",
            "mechanics.radar_zoom_scale", "mechanics.radar_visibility");
        catalog.Add("mechanics", 0, "mechanics.section_scene_3d", "mechanics.scene_guide_enabled",
            "mechanics.scene_guide_future_segments", "mechanics.scene_guide_knockback_chevrons",
            "mechanics.show_traversal_guides");
        catalog.Add("mechanics", 1, "mechanics.debug_layers_card", "mechanics.debug_sipp_path",
            "mechanics.debug_hazard_labels", "mechanics.debug_slot_anchors", "mechanics.debug_corridor_cells");
        catalog.Add("mechanics", 2, "mechanics.tab_repositories", "content_packs.add_repo_title",
            "content_packs.installed_card", "content_packs.sources_card");

        catalog.Add("dutyflow", 0, "dutyflow.core_card", "dutyflow.enabled");
        catalog.Add("dutyflow", 0, "dutyflow.plan_card", "dutyflow.mode_auto_level", "dutyflow.mode_free",
            "dutyflow.entry_mode", "dutyflow.auto_level_target_level", "dutyflow.filter_with_flow",
            "dutyflow.filter_match_mode", "dutyflow.run_count", "dutyflow.food");
        catalog.Add("dutyflow", 0, "dutyflow.options_card", "dutyflow.movement_mode", "dutyflow.setpos_cooldown",
            "dutyflow.setpos_pull_npc", "dutyflow.show_overlay", "dutyflow.show_waypoints_3d");
        catalog.Add("dutyflow", 1, "dutyflow.card_recorder", "dutyflow.editor.open");
        catalog.Add("dutyflow", 1, "dutyflow.card_manual_control", "dutyflow.debug.resume_mode", "dutyflow.debug.manual_node");
        catalog.Add("dutyflow", 2, "dutyflow.tab_repositories", "dutyflow.repo_add_title", "dutyflow.repo_installed_card");

        catalog.Add("system", SystemDataModule.TabSystem, "config.debug_rpc_section", "config.debug_rpc_enabled");
        catalog.Add("system", SystemDataModule.TabSystem, "config.probe_section", "config.probe_enabled");
        catalog.Add("system", SystemDataModule.TabSystem, "config.waymark_peers_section",
            "config.waymark_peers_enabled", "config.waymark_peers_auto_query_on_duty_start");
        catalog.Add("system", SystemDataModule.TabSystem, "config.storage_section", "config.storage_override_label");
        catalog.Add("system", SystemDataModule.TabOnlineData, "online_data.recordings", "online_data.record_enemy_aoes");
        catalog.Add("system", SystemDataModule.TabContentPacks, "system.tab_content_packs",
            "content_packs.add_repo_title", "content_packs.installed_card", "content_packs.sources_card",
            "content_packs.tab_drafts", "content_packs.tab_conflicts",
            "content_packs.import_local", "content_packs.check_updates");

        RegisterAutomation(catalog);
    }

    private static void RegisterAutomation(SettingSearchCatalog catalog)
    {
        catalog.Add("automation", 0, "automation.occult_crescent", "automation.occult_crescent.enabled");
        foreach (var job in OccultCrescentCatalog.Jobs)
        {
            var jobKey = $"automation.phantom_job.{job.RowId}";
            foreach (var action in job.Actions)
            {
                var actionKey = ActionKey(action.Id);
                catalog.AddItem("automation", 0, jobKey, actionKey, keywords: catalog.Data?.GetActionName(action.Id));
                foreach (var option in action.Options)
                {
                    var key = AutomationModule.OptionLabelKey(option.Key);
                    catalog.AddItem("automation", 0, actionKey, key, target: actionKey + ":" + key);
                }
            }
        }

        catalog.Add("automation", 1, "automation.variant_dungeon", "automation.variant_dungeon.enabled");
        foreach (var action in VariantActionCatalog.UiActions)
        {
            var key = ActionKey(action.ActionId);
            catalog.AddItem("automation", 1, "automation.variant_dungeon", key,
                keywords: catalog.Data?.GetActionName(action.ActionId));
            switch (action.Kind)
            {
                case VariantActionKind.Cure:
                    catalog.Add("automation", 1, key, "automation.variant_dungeon.cure_party",
                        "automation.variant_dungeon.cure_threshold");
                    break;
                case VariantActionKind.Raise:
                    catalog.Add("automation", 1, key, "automation.variant_dungeon.raise_hardcast",
                        "automation.variant_dungeon.raise_swiftcast", "automation.variant_dungeon.raise_limited");
                    break;
                case VariantActionKind.Rampart:
                    catalog.Add("automation", 1, key, "automation.variant_dungeon.rampart_aoe",
                        "automation.variant_dungeon.rampart_hp");
                    break;
                case VariantActionKind.SpiritDart:
                    catalog.Add("automation", 1, key, "automation.variant_dungeon.spirit_dart_remaining");
                    break;
            }
        }
    }

    internal static string ActionKey(uint id) => $"global_search.action.{id}";
}
