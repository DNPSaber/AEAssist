using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.Interface;

/// <summary>Configure compact fields independently of the active layout.</summary>
internal sealed partial class InterfaceModule
{
    private readonly Action _drawCompactToggleOptions;

    private void DrawCompactFieldOptions(IRotationUiSession? session)
    {
        using var indent = UiLayout.Indent();
        UiText.Label(App.Loc("interface.capsule_fields"));
        var fields = _configuration.StatusCapsule?.CompactFields ?? CompactCapsuleSettings.Default;
        var gauge = fields.ShowGauge;
        var mechanic = fields.ShowNextMechanic;
        var targets = fields.ShowTargetHints;
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_gauge"), ref gauge))
            SaveCompactFields(fields with { ShowGauge = gauge });
        UiTooltip.ForLast(App.Loc("interface.capsule_gauge_hint"));
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_mechanic"), ref mechanic))
            SaveCompactFields(fields with { ShowNextMechanic = mechanic });
        if (ConfigCheckbox.Draw(SettingSearch.Label("interface.capsule_target_hints"), ref targets))
            SaveCompactFields(fields with { ShowTargetHints = targets });

        var choice = fields.Toggle;
        var label = App.Loc(choice is null ? "interface.capsule_toggle_off" : "interface.capsule_toggle_unavailable");
        if (CompactCapsuleToggle.Framework(choice) is { } framework)
            label = App.Loc(framework.LabelKey);
        else if (session is not null && CompactCapsuleToggle.Rotation(choice, session.Owner, session.Definition.Controls) is { } control)
            label = AcrComponentRenderer.LocalizeLabel(control.LabelKey);
        UiSelect.Combo(SettingSearch.Label("interface.capsule_toggle"), label, _drawCompactToggleOptions);
        UiTooltip.ForLast(App.Loc("interface.capsule_toggle_hint"));
    }

    private void DrawCompactToggleOptions()
    {
        var fields = _configuration.StatusCapsule?.CompactFields ?? CompactCapsuleSettings.Default;
        if (UiSelect.Selectable(App.Loc("interface.capsule_toggle_off"), fields.Toggle is null))
            SaveCompactFields(fields with { Toggle = null });
        var host = CompactCapsuleToggle.Framework(fields.Toggle);
        foreach (var toggle in FrameworkCombatToggle.All)
        {
            using var id = ImRaii.PushId(toggle.Key);
            if (UiSelect.Selectable(App.Loc(toggle.LabelKey), ReferenceEquals(toggle, host)))
                SaveCompactFields(fields with { Toggle = new CapsuleToggleChoice(toggle.Key) });
        }
        if (_rotationUiService?.Current is not { } session)
            return;
        var selected = CompactCapsuleToggle.Rotation(fields.Toggle, session.Owner, session.Definition.Controls);
        using var scope = ImRaii.PushId("##rotation-options");
        var controls = session.Definition.Controls;
        for (var i = 0; i < controls.Count; i++)
        {
            var control = controls[i];
            if (control.Kind != UiControlKind.Toggle)
                continue;
            using var id = ImRaii.PushId(control.Key);
            var label = AcrComponentRenderer.LocalizeLabel(control.LabelKey);
            if (UiSelect.Selectable(label, ReferenceEquals(control, selected)))
                SaveCompactFields(fields with { Toggle = CompactCapsuleToggle.ForControl(session.Owner, control) });
        }
    }

    private void SaveCompactFields(CompactCapsuleSettings fields)
    {
        var capsule = _configuration.StatusCapsule ?? new StatusCapsuleSettings();
        if (capsule.CompactFields == fields)
            return;
        _configuration.StatusCapsule = capsule with { CompactFields = fields };
        _configuration.Save(_pluginInterface);
    }
}
