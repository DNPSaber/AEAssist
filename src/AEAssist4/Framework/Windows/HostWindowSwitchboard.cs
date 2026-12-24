using AEAssist4.Framework.Di;

namespace AEAssist4.Framework.Windows;

// 宿主窗口的"总机"：让不直接持有窗口对象的界面（状态胶囊展开的设置面板）也能打开主界面、宿主设置、跳转指定模块或切换 HUD 布局编辑模式。
// 窗口在 CoreEntry 注册时把"开 / 关"动作挂上来（再点一次就关上）；没挂（单元测试里只装了一部分服务）时对应入口不显示。
[Service]
public sealed class HostWindowSwitchboard
{
    private Action? _openMain;
    private Action? _openConfig;
    private Func<bool>? _mainOpen;
    private Func<bool>? _configOpen;
    private Action<string, int?, string?>? _navigate;
    private Action? _toggleHudEdit;
    private Func<bool>? _hudEditActive;

    public bool CanOpenMain => _openMain is not null;

    public bool CanOpenConfig => _openConfig is not null;

    public bool CanNavigate => _navigate is not null;

    public bool CanToggleHudEdit => _toggleHudEdit is not null;

    public bool IsMainOpen => _mainOpen?.Invoke() ?? false;

    public bool IsConfigOpen => _configOpen?.Invoke() ?? false;

    public bool IsHudEditMode => _hudEditActive?.Invoke() ?? false;

    public void Attach(Action toggleMain, Action toggleConfig, Func<bool> mainOpen, Func<bool> configOpen)
    {
        _openMain = toggleMain;
        _openConfig = toggleConfig;
        _mainOpen = mainOpen;
        _configOpen = configOpen;
    }

    public void AttachExtensions(Action<string, int?, string?> navigate, Action toggleHudEdit, Func<bool> hudEditActive)
    {
        _navigate = navigate;
        _toggleHudEdit = toggleHudEdit;
        _hudEditActive = hudEditActive;
    }

    public void Detach()
    {
        _openMain = null;
        _openConfig = null;
        _mainOpen = null;
        _configOpen = null;
        _navigate = null;
        _toggleHudEdit = null;
        _hudEditActive = null;
    }

    public void ToggleMain() => _openMain?.Invoke();

    public void ToggleConfig() => _openConfig?.Invoke();

    public void NavigateTo(string moduleId, int? subTab = null, string? searchQuery = null)
        => _navigate?.Invoke(moduleId, subTab, searchQuery);

    public void ToggleHudEditMode() => _toggleHudEdit?.Invoke();
}
