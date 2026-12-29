using AEAssist4.Config;
using AEAssist4.ContentPacks.UI;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.OnlineData;

namespace AEAssist4.SystemData;

/// <summary>
/// 系统与数据模块：合并原「宿主设置（系统与排障）」、「在线数据中心」与「内容包管理」为三页签统一入口。
/// </summary>
[Module]
internal sealed class SystemDataModule : IModule
{
    public const int TabSystem = 0;
    public const int TabOnlineData = 1;
    public const int TabContentPacks = 2;

    private readonly ConfigWindow _configWindow;
    private readonly OnlineDataModule _onlineData;
    private readonly ContentPacksPanel _contentPacks;
    private readonly string[] _tabLabels = new string[3];
    private int _activeTab;

    public SystemDataModule(ConfigWindow configWindow, OnlineDataModule onlineData, ContentPacksPanel contentPacks)
    {
        _configWindow = configWindow;
        _onlineData = onlineData;
        _contentPacks = contentPacks;
    }

    public ModuleInfo Info { get; } = new("system", "module.system", ModuleOrder.SystemData); // 系统与数据

    /// <summary>当前激活页签（0 = 系统与排障，1 = 在线数据，2 = 内容包）。</summary>
    public int ActiveTab => _activeTab;

    /// <summary>切换至指定页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, TabSystem, TabContentPacks);

    public void DrawContent()
    {
        PageScaffold.DrawHeader(App.Loc("module.system"), App.Loc("system.subtitle")); // 系统与数据 / 排障工具、数据目录、在线名单与本地记录。

        _tabLabels[0] = App.Loc("system.tab_diagnostics"); // 系统与排障
        _tabLabels[1] = App.Loc("system.tab_online_data"); // 在线数据
        _tabLabels[2] = App.Loc("system.tab_content_packs"); // 内容包
        SegmentedTabs.Draw("##system-data-tabs", _tabLabels, ref _activeTab);
        UiLayout.Spacer();

        using var page = UiLayout.PageEnter("##system-data-page", _activeTab);
        if (_activeTab == TabSystem)
            _configWindow.DrawContent(embeddedHeader: true);
        else if (_activeTab == TabOnlineData)
            _onlineData.DrawContent();
        else
            _contentPacks.DrawContent();
    }

    public void OnSelected() { }

    public void OnDeselected() { }
}
