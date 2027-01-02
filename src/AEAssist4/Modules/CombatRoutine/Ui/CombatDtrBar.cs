using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Localization;
using AEAssist4.Mechanics;
using Dalamud.Game.Gui.Dtr;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.CombatRoutine;

// 服务器信息栏显示机制避险与自动选敌开关，左/右键分别切换避险与选敌。
[Service]
internal sealed class CombatDtrBar(
    IDtrBar bar,
    Configuration configuration,
    IDalamudPluginInterface pluginInterface,
    ILocalization loc,
    MechanicsControlService? mechanicsControls = null) : IFrameworkUpdate, IDisposable
{
    private IDtrBarEntry? _entry;
    private (bool Mechanics, bool Targeting, string Language)? _displayed;
    private bool _disposed;

    public int Priority => UpdatePriorities.DtrBar;

    private bool IsMechanicsEnabled =>
        mechanicsControls is not null
            ? mechanicsControls.GetEnabled()
            : configuration.Mechanics?.Enabled == true;

    public void OnFrameworkUpdate()
    {
        if (_disposed)
            return;

        // 仅比较轻量字段，避免逐帧构造 SeString 和触发原生布局刷新。
        var mechanicsEnabled = IsMechanicsEnabled;
        var targeting = configuration.TargetSelector.Enabled;
        var current = (mechanicsEnabled, targeting, loc.CurrentLanguage);
        if (_displayed == current)
            return;

        var tooltip = loc.Translate("dtr.tooltip"); // 机制避险与自动选敌操作
        var mechanics = mechanicsEnabled ? loc.Translate("dtr.mechanics_on") : loc.Translate("dtr.mechanics_off"); // 避险开 / 避险关
        var target = targeting ? loc.Translate("dtr.target_on") : loc.Translate("dtr.target_off"); // 选敌开 / 关
        var text = $"AE4 {mechanics} · {target}";
        if (_entry is null)
        {
            _entry = bar.Get("AEAssist4", text);
            _entry.OnClick = OnClick;
        }
        else
            _entry.Text = text;
        _entry.Tooltip = tooltip;
        _displayed = current;
    }

    private void OnClick(DtrInteractionEvent e)
    {
        if (_disposed || e.ScrollDirection != MouseScrollDirection.None)
            return;

        switch (e.ClickType, e.ModifierKeys)
        {
            case (MouseClickType.Left, ClickModifierKeys.None):
                ToggleMechanics();
                break;
            case (MouseClickType.Right, ClickModifierKeys.None):
                var settings = configuration.TargetSelector;
                settings.Enabled = !settings.Enabled;
                configuration.Save(pluginInterface);
                break;
        }
    }

    private void ToggleMechanics()
    {
        if (mechanicsControls is not null)
        {
            mechanicsControls.SetEnabled(!mechanicsControls.GetEnabled());
            return;
        }

        var settings = configuration.Mechanics ??= new MechanicsSettings();
        settings.Enabled = !settings.Enabled;
        settings.Normalize();
        configuration.Save(pluginInterface);
    }

    public void Dispose()
    {
        _disposed = true;
        if (_entry is null)
            return;
        _entry.OnClick = null;
        _entry.Dispose();
        _entry = null;
    }
}
