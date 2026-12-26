using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Windows;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine;

// Search destinations shared by the combat page and the active rotation's hub.
internal static class CombatSearchItems
{
    private const string Module = "combat";
    private const int Overview = CombatRoutineModule.TabOverview;
    private const int Repositories = CombatRoutineModule.TabRepositories;
    private const string Policy = "combat.overview_policy_card";
    private const string PanePrefix = "hub:pane:";
    internal const string AllJobs = "combat.party_position.all_jobs_header";
    internal const string HubPresets = "hub:combat.hub_style_presets";

    internal static bool HideHub(ICombatRoutineService? combat, IRotationUiSession? session) =>
        combat?.IsPvpArea == true && (session is null || RotationUiService.TryGetOwnerService(session)?.DisableInPvp != false);

    internal static bool HasTimelineSelector(ICombatRoutineService? combat) =>
        combat is not null && (combat.TimelineCandidateEntries.Count > 1 || combat.TimelineCandidates.Count > 1);

    internal static void Register(SettingSearchCatalog catalog, ICombatRoutineService? combat, IRotationUiSession? session)
    {
        catalog.Add(Module, Overview, "combat.tab_overview", "combat.proactive_attack", "combat.select_rotation");
        catalog.Add(Module, Overview, "combat.acr_preference_card", "combat.acr_preference_job",
            "combat.acr_preference_normal_mode", "combat.acr_preference_normal", "combat.acr_preference_high_end");
        catalog.Add(Module, Repositories, "combat.tab_timeline_repositories",
            "combat.timeline_repo_add_title", "combat.timeline_repo_url_label", "combat.timeline_repo_name_label");
        catalog.Add(Module, Repositories, "combat.repo_subtab_acr",
            "combat.repo_add_title", "combat.repo_url_label", "combat.repo_name_label");
        catalog.Add(Module, CombatRoutineModule.TabDeveloper, "combat.tab_dev",
            "combat.reload_acr", "combat.authoring_diagnostics_enabled", "combat.verbose_log");

        if (session is null)
            return;

        catalog.Add(Module, Overview, Policy, "combat.allow_triple_weave", "combat.policy_allow_movement",
            "combat.launcher_disable_pvp", "combat.policy_weave_safety_ms", "combat.policy_target_switch_ms",
            "combat.damage_dash_max_range", "combat.duty_mode.label", "combat.party_position.label",
            "combat.party_position.pref_label", AllJobs, "combat.dungeon_save_burst");
        foreach (var toggle in FrameworkCombatToggle.All)
            catalog.AddItem(Module, Overview, Policy, toggle.LabelKey);
        foreach (var job in PartyPositionDefaults.AllCombatJobs)
            if (JobLocalization.GetKey(job) is { } key)
                catalog.AddItem(Module, Overview, AllJobs, key);

        catalog.Add(Module, Overview, "combat.tab_overview", "combat.launcher_hub", "combat.launcher_capsule");
        if (RotationPanel.HasNonEmptyPaneKind(session.Panes, OverlayPaneKind.Hotkeys))
            catalog.AddItem(Module, Overview, "combat.tab_overview", "combat.launcher_hotkeys");
        if (RotationPanel.HasNonEmptyPaneKind(session.Panes, OverlayPaneKind.Controls))
            catalog.AddItem(Module, Overview, "combat.tab_overview", "combat.launcher_controls");
        foreach (var panel in RotationUiService.GetStandalonePanels(session))
            catalog.AddItem(Module, Overview, "combat.tab_overview", panel.TitleKey, "panel:" + panel.PanelKey);
        if (combat is not null)
        {
            if (HasTimelineSelector(combat))
                catalog.AddItem(Module, Overview, "combat.overview_timeline_card", "combat.timeline_select");
            foreach (var option in combat.ActiveTimelineOptions)
                catalog.AddText(Module, Overview, "combat.timeline_options_header", option.Label, "timeline:" + option.Key, option.Key);
        }

        if (!HideHub(combat, session))
            RegisterHub(catalog, session);
    }

    private static void RegisterHub(SettingSearchCatalog catalog, IRotationUiSession session)
    {
        catalog.AddItem(Module, Overview, "combat.hub_nav_style", "combat.hub_style_presets", HubPresets);
        ReadOnlySpan<string> hotkeySettings = ["combat.custom_hotkey_add_section", "combat.custom_hotkey_action", "combat.custom_hotkey_target"];
        foreach (var key in hotkeySettings)
            catalog.AddItem(Module, Overview, "combat.hub_nav_panels", key, "hub:" + key);
        foreach (var hotkey in session.AllHotkeys)
        {
            var target = "hub:hotkey:" + hotkey.Key;
            if (OverlayItemHelper.FindCustomHotkey(session, hotkey.Key) is { } custom)
                catalog.AddText(Module, Overview, "combat.rotation_hotkeys",
                    CustomHotkeyActionCatalog.ResolveDisplayName(custom, catalog.Data), target, $"{hotkey.Key} {custom.Label}");
            else
                catalog.AddItem(Module, Overview, "combat.rotation_hotkeys", hotkey.LabelKey, target, keywords: hotkey.Key);
        }

        ReadOnlySpan<string> paneSettings = ["combat.overlay_visible", "combat.overlay_locked", "combat.overlay_per_row",
            "combat.overlay_alpha", "combat.overlay_position_label"];
        foreach (var pane in session.Panes)
        {
            var category = !string.IsNullOrEmpty(pane.TitleKey) ? pane.TitleKey : pane.Kind switch
            {
                OverlayPaneKind.Hotkeys => "combat.hub_pane_hotkeys",
                OverlayPaneKind.Controls => "combat.hub_pane_controls",
                _ => "combat.overlay_pane_section",
            };
            foreach (var key in paneSettings)
                catalog.AddItem(Module, Overview, category, key, $"{PanePrefix}{key}:{pane.Key}");
        }
    }

    internal static void MarkPane(string paneKey, string key)
    {
        if (SettingSearch.Target is not { } target || !target.StartsWith(PanePrefix, StringComparison.Ordinal))
            return;

        var id = target.AsSpan(PanePrefix.Length);
        var separator = id.IndexOf(':');
        if (separator >= 0 && id[..separator].SequenceEqual(key) && id[(separator + 1)..].SequenceEqual(paneKey))
            SettingSearch.Mark(target);
    }

    internal static string? MatchDynamic(string prefix, string key) =>
        SettingSearch.Target is { } target && target.StartsWith(prefix, StringComparison.Ordinal)
        && target.AsSpan(prefix.Length).SequenceEqual(key) ? target : null;

    internal static void MarkDynamic(string prefix, string key)
    {
        if (MatchDynamic(prefix, key) is { } target)
            SettingSearch.Mark(target);
    }
}
