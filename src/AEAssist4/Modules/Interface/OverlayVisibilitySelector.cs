using AEAssist4.Config;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.Interface;

// Shared by the overlay settings and the radar settings.
internal sealed class OverlayVisibilitySelector
{
    private readonly Action _drawOptions;
    private string _key = string.Empty;
    private OverlayVisibilityMode _selected;

    internal OverlayVisibilitySelector() => _drawOptions = DrawOptions;

    internal OverlayVisibilityMode Draw(string key, OverlayVisibilityMode current, ref bool changed)
    {
        _key = key;
        _selected = current;
        SettingRow.Combo(key, SettingSearch.Label(key), Label(current), _drawOptions, widthLogical: 240f);
        changed |= _selected != current;
        return _selected;
    }

    private void DrawOptions()
    {
        using var scope = ImRaii.PushId(_key);
        for (var mode = OverlayVisibilityMode.Always; mode <= OverlayVisibilityMode.CombatOrDuty; mode++)
            if (UiSelect.Selectable(Label(mode), _selected == mode))
                _selected = mode;
    }

    private static string Label(OverlayVisibilityMode mode) => mode switch
    {
        OverlayVisibilityMode.CombatOnly => App.Loc("interface.visibility_combat"),
        OverlayVisibilityMode.DutyOnly => App.Loc("interface.visibility_duty"),
        OverlayVisibilityMode.CombatOrDuty => App.Loc("interface.visibility_combat_or_duty"),
        _ => App.Loc("interface.visibility_always"),
    };
}
