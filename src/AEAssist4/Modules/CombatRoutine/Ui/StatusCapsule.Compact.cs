using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.CombatRoutine;

/// <summary>Optional compact fields with stable labels between frame updates.</summary>
internal sealed partial class StatusCapsule
{
    private readonly CompactCapsuleFrameState? _compactState;
    private TimelineEncounterEvent? _lastMechanic;
    private long _lastSeconds;
    private string? _lastMechanicLanguage;
    private string _mechanicLabel = string.Empty;
    private string _mechanicName = string.Empty;
    private int _lastExcluded;
    private string? _lastTargetLanguage;
    private string _excludedLabel = string.Empty;

    private void DrawCompactFields(ImDrawListPtr drawList, CompactCapsuleFrameState state,
        float row, float scale, float capsuleScale, float fontSize)
    {
        var fields = state.Fields;
        if (fields.Toggle is { } toggle)
            DrawCompactToggle(toggle, row, capsuleScale);
        if (!state.IsFresh)
            return;

        if (fields.ShowGauge && state.Gauge is { } gauge)
        {
            ImGui.SameLine();
            var width = 54f * scale;
            UiLayout.Placeholder(new Vector2(width, row));
            var start = ImGui.GetItemRectMin() + new Vector2(0, (row - 6f * scale) * 0.5f);
            var end = start + new Vector2(width, 6f * scale);
            drawList.AddRectFilled(start, end, ImGui.GetColorU32(UiColors.ProgressTrack), 3f * scale);
            if (gauge.Value > 0)
            {
                end.X = start.X + width * gauge.Value / gauge.Maximum;
                drawList.AddRectFilled(start, end, ImGui.GetColorU32(_accent), 3f * scale);
            }
            if (ImGui.IsItemHovered())
                UiTooltip.ForLast(App.Loc("combat.capsule_gauge_value", gauge.Field, gauge.Value, gauge.Maximum));
        }

        if (fields.ShowNextMechanic && state.Next is { } mechanic)
        {
            ImGui.SameLine();
            var seconds = (long)Math.Ceiling(mechanic.RemainingMs / 1000d);
            var language = CurrentUiLanguage;
            if (!ReferenceEquals(mechanic.Event, _lastMechanic) || seconds != _lastSeconds || _lastMechanicLanguage != language)
            {
                _lastMechanic = mechanic.Event;
                _lastSeconds = seconds;
                _lastMechanicLanguage = language;
                _mechanicName = mechanic.Event.GetDisplayName(language);
                _mechanicLabel = App.Loc("combat.capsule_next_mechanic", ShortName(_mechanicName), seconds);
            }
            RowText(drawList, _mechanicLabel, seconds <= 5 ? UiColors.Warning : UiColors.IslandText, row, fontSize);
            UiTooltip.ForLast(_mechanicName);
        }

        if (!fields.ShowTargetHints)
            return;
        if (state.Targets.ExcludedSecondaries is > 0 and var count)
        {
            ImGui.SameLine();
            if (count != _lastExcluded || CurrentUiLanguage != _lastTargetLanguage)
            {
                _lastExcluded = count;
                _lastTargetLanguage = CurrentUiLanguage;
                _excludedLabel = App.Loc("combat.capsule_excluded", count);
            }
            RowText(drawList, _excludedLabel, UiColors.Error, row, fontSize);
        }
        if (state.Targets.ForcedTargetId != 0)
        {
            ImGui.SameLine();
            RowText(drawList, App.Loc("combat.capsule_force_target"), UiColors.Warning, row, fontSize);
            if (ImGui.IsItemHovered())
                UiTooltip.ForLast(App.Loc("combat.capsule_force_target_hint", state.Targets.ForcedTargetId));
        }
    }

    private void DrawCompactToggle(CapsuleToggleChoice choice, float row, float capsuleScale)
    {
        if (CompactCapsuleToggle.Framework(choice) is { } framework)
        {
            var on = framework.Read(_combatRoutine);
            ImGui.SameLine();
            if (IslandButton.Draw("##capsule-custom-toggle", App.Loc(framework.ShortLabelKey), IslandButtonKind.Tab,
                    _accent, isOn: on, rowHeight: row, contentScale: capsuleScale))
                framework.Write(_combatRoutine, !on);
            UiTooltip.ForLast(App.Loc(framework.LabelKey));
            return;
        }

        if (_session is not { } session
            || CompactCapsuleToggle.Rotation(choice, session.Owner, session.Definition.Controls) is not { } control
            || !session.IsApplicable(control.Key))
            return;
        var read = session.Snapshot.Controls.Read(control.Key, SettingValueKind.Bool);
        if (read.Kind != SettingReadStatus.Found)
            return;
        ImGui.SameLine();
        var label = AcrComponentRenderer.LocalizeLabel(control.ShortLabelKey ?? control.LabelKey);
        if (IslandButton.Draw("##capsule-custom-toggle", label, IslandButtonKind.Tab, _accent,
                isOn: read.Value.Bool, rowHeight: row, contentScale: capsuleScale))
            session.SetControl(control.Key, SettingValue.FromBool(!read.Value.Bool));
        UiTooltip.ForLast(AcrComponentRenderer.LocalizeLabel(control.LabelKey));
    }

    private static string ShortName(string name)
    {
        if (name.Length <= 10)
            return name;
        var end = char.IsHighSurrogate(name[9]) ? 9 : 10;
        return string.Concat(name.AsSpan(0, end), "…");
    }
}
