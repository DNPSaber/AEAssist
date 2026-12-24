using AEAssist4.Config;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.OnlineData;

namespace AEAssist4.SystemData;

/// <summary>
/// 系统与数据模块：合并原「宿主设置（系统与排障）」与「在线数据中心」为双页签统一入口。
/// </summary>
[Module]
internal sealed class SystemDataModule : IModule
{
    public const int TabSystem = 0;
    public const int TabOnlineData = 1;

    private readonly ConfigWindow _configWindow;
    private readonly OnlineDataModule _onlineData;
    private readonly string[] _tabLabels = new string[2];
    private int _activeTab;

    public SystemDataModule(ConfigWindow configWindow, OnlineDataModule onlineData)
    {
        _configWindow = configWindow;
        _onlineData = onlineData;
    }

    public ModuleInfo Info { get; } = new("system", "module.system", ModuleOrder.SystemData); // 系统与数据

    /// <summary>当前激活页签（0 = 系统与排障，1 = 在线数据）。</summary>
    public int ActiveTab => _activeTab;

    /// <summary>切换至指定页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, TabSystem, TabOnlineData);

    public void DrawContent()
    {
        PageScaffold.DrawHeader(App.Loc("module.system"), App.Loc("system.subtitle")); // 系统与数据 / 排障工具、数据目录、在线名单与本地记录。

        _tabLabels[0] = App.Loc("system.tab_diagnostics"); // 系统与排障
        _tabLabels[1] = App.Loc("system.tab_online_data"); // 在线数据
        SegmentedTabs.Draw("##system-data-tabs", _tabLabels, ref _activeTab);
        UiLayout.Spacer();

        using var page = UiLayout.PageEnter("##system-data-page", _activeTab);
        if (_activeTab == TabSystem)
            _configWindow.DrawContent(embeddedHeader: true);
        else
            _onlineData.DrawContent();
    }

    public void OnSelected() { }

    public void OnDeselected() { }
}
