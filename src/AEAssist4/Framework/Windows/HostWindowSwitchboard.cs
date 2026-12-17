using AEAssist4.Framework.Di;

namespace AEAssist4.Framework.Windows;

// 宿主窗口的"总机"：让不直接持有窗口对象的界面（状态胶囊展开的设置面板）也能打开主界面与宿主设置。
// 窗口在 CoreEntry 注册时把"开 / 关"动作挂上来（再点一次就关上）；没挂（单元测试里只装了一部分服务）时对应入口不显示。
[Service]
public sealed class HostWindowSwitchboard
{
    private Action? _openMain;
    private Action? _openConfig;
    private Action? _openMeleePositional;
    private Func<bool>? _mainOpen;
    private Func<bool>? _configOpen;

    public bool CanOpenMain => _openMain is not null;

    public bool CanOpenConfig => _openConfig is not null;
    public bool CanOpenMeleePositional => _openMeleePositional is not null;

    public bool IsMainOpen => _mainOpen?.Invoke() ?? false;

    public bool IsConfigOpen => _configOpen?.Invoke() ?? false;

    public void Attach(Action toggleMain, Action toggleConfig, Func<bool> mainOpen, Func<bool> configOpen,
        Action? openMeleePositional = null)
    {
        _openMain = toggleMain;
        _openConfig = toggleConfig;
        _openMeleePositional = openMeleePositional;
        _mainOpen = mainOpen;
        _configOpen = configOpen;
    }

    public void Detach()
    {
        _openMain = null;
        _openConfig = null;
        _openMeleePositional = null;
        _mainOpen = null;
        _configOpen = null;
    }

    public void ToggleMain() => _openMain?.Invoke();

    public void ToggleConfig() => _openConfig?.Invoke();

    public void OpenMeleePositional() => _openMeleePositional?.Invoke();
}
