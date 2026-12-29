using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.SystemData;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin;

namespace AEAssist4.Framework.Windows;

// 主窗口：左侧分组导航栏（图标 + 活跃状态点 + 全局搜索）与轻量底部脚标 + 右侧模块内容区。整扇窗口套浮岛主题（PreDraw 推入、PostDraw 释放）。
[Service]
internal sealed class MainWindow : Window
{
    private const float RailLogicalWidth = 204f;

    private readonly ModuleManager _moduleManager;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ConfigWindow _configWindow;
    private readonly ReleaseNotesPage _releaseNotes;
    private readonly AboutPage _aboutPage;
    private readonly GlobalSearchOverlay? _globalSearch;
    private readonly ICombatRoutineService? _combatRoutine;
    private readonly Configuration? _configuration;
    private readonly Mechanics.MechanicsPluginConflictGuard? _mechanicsConflictGuard;
    private readonly Action<SettingSearchEntry> _navigateAction;
    private readonly Action _drawLeftPanelAction;
    private readonly Action _drawRightPanelAction;
    private enum ActiveView { Module, ReleaseNotesRecent, ReleaseNotesHistory, Settings, About }
    private ActiveView _activeView;
    private readonly string _versionText;
    private readonly string _stackedVersionText;
    private IslandTheme.Scope _theme;
    private bool _openedForSettings;
    private uint _windowId;

    /// <summary>右侧是否正显示宿主设置页（兼容旧接口：停在系统与数据模块页签 0 时也为真）。</summary>
    public bool SettingsOpen => _activeView == ActiveView.Settings
        || (_activeView == ActiveView.Module
            && string.Equals(_moduleManager.SelectedModule?.Info.Id, "system", StringComparison.OrdinalIgnoreCase)
            && (_moduleManager.SelectedModule as SystemDataModule)?.ActiveTab == SystemDataModule.TabSystem);

    /// <summary>主窗口开着并且正停在宿主设置页。</summary>
    public bool SettingsShowing => IsOpen && SettingsOpen;

    /// <summary>
    /// 宿主设置的统一开关：插件安装器"设置"按钮、`/ae config`、设置面板与首页的入口都走这里。
    /// 切到「系统与数据 → 系统与排障」；已显示时退回或关闭。
    /// </summary>
    public void ToggleSettings()
    {
        if (SettingsShowing)
        {
            if (_openedForSettings)
                IsOpen = false;
            else
                _moduleManager.SelectModule("home");
            _activeView = ActiveView.Module;
            _openedForSettings = false;
            return;
        }

        var openedForSettings = !IsOpen;
        IsOpen = true;
        NavigateTo("system", SystemDataModule.TabSystem);
        _openedForSettings = openedForSettings;
        if (!string.Equals(_moduleManager.SelectedModule?.Info.Id, "system", StringComparison.OrdinalIgnoreCase))
            _activeView = ActiveView.Settings;
    }

    /// <summary>导航到指定模块与可选子页签（供首页卡片、全局搜索、设置抽屉复用）。</summary>
    public void NavigateTo(string moduleId, int? subTab = null, string? acrSearchTerm = null)
    {
        SettingSearch.Clear();
        IsOpen = true;
        _activeView = ActiveView.Module;
        _openedForSettings = false;
        _moduleManager.SelectModule(moduleId);

        if (_moduleManager.SelectedModule is SystemDataModule system && subTab is { } sysTab)
            system.SelectTab(sysTab);
        else if (_moduleManager.SelectedModule is CombatRoutineModule combat)
        {
            if (subTab is { } combatTab)
                combat.SelectTab(combatTab);
            if (!string.IsNullOrEmpty(acrSearchTerm))
                combat.SetAcrSearchQuery(acrSearchTerm);
        }
        else if (_moduleManager.SelectedModule is global::AEAssist4.Automation.AutomationModule automation && subTab is { } autoTab)
            automation.SelectTab(autoTab);
        else if (_moduleManager.SelectedModule is TargetSelector.TargetSelectorModule target && subTab is { } targetTab)
            target.SelectTab(targetTab);
        else if (_moduleManager.SelectedModule is Interface.InterfaceModule iface && subTab is { } ifaceTab)
            iface.SelectTab(ifaceTab);
        else if (_moduleManager.SelectedModule is Mechanics.MechanicsModule mechanics && subTab is { } mechanicsTab)
            mechanics.SelectTab(mechanicsTab);
        else if (_moduleManager.SelectedModule is DutyFlow.DutyFlowModule duty && subTab is { } dutyTab)
            duty.SelectTab(dutyTab);
        else if (_moduleManager.SelectedModule is Integrations.IntegrationsModule integrations && subTab is { } integrationsTab)
            integrations.SelectTab(integrationsTab);
    }

    internal void NavigateToResult(SettingSearchEntry entry)
    {
        NavigateTo(entry.ModuleId, entry.Tab);
        SettingSearch.Start(entry);
        if (entry.Target == "hud_edit.snap_grid")
            App.GetService<HudEditModeService>()?.Enter();
    }

    public override void OnClose()
    {
        _activeView = ActiveView.Module;
        _openedForSettings = false;
        SettingSearch.Clear();
        _globalSearch?.Close();
    }

    // 主界面最后一次绘制的位置：关闭后 `MainWindowDock` 从这里冒出来，避免图标跳到一个陌生角落。
    public Vector2 LastPosition { get; private set; } = new(40f, 40f);

    public MainWindow(
        ModuleManager moduleManager,
        IDalamudPluginInterface pluginInterface,
        ConfigWindow configWindow,
        ReleaseNotesPage releaseNotes,
        AboutPage aboutPage,
        CoreVersionInfo version,
        GlobalSearchOverlay? globalSearch = null,
        ICombatRoutineService? combatRoutine = null,
        Configuration? configuration = null,
        Mechanics.MechanicsPluginConflictGuard? mechanicsConflictGuard = null)
        : base("AEAssist4##MainWindow")
    {
        _moduleManager = moduleManager;
        _pluginInterface = pluginInterface;
        _configWindow = configWindow;
        _releaseNotes = releaseNotes;
        _aboutPage = aboutPage;
        _globalSearch = globalSearch;
        _combatRoutine = combatRoutine;
        _configuration = configuration;
        _mechanicsConflictGuard = mechanicsConflictGuard;
        _navigateAction = NavigateToResult;
        _drawLeftPanelAction = DrawLeftPanel;
        _drawRightPanelAction = DrawRightPanel;

        // 标题栏只留关闭按钮：三条杠菜单对主界面没有用，还容易和关闭按钮点混。
        AllowPinning = false;
        AllowClickthrough = false;
        Size = new Vector2(960, 660);
        SizeCondition = ImGuiCond.FirstUseEver;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(680, 440),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };

        // 不要标题栏上的折叠按钮：浮岛主题的控件内边距较大，ImGui 把折叠和关闭两个按钮的点击范围算得互相重叠，点 X 会点成折叠。
        Flags |= ImGuiWindowFlags.NoCollapse;
        _versionText = version.DisplayText;
        _stackedVersionText = _versionText.Replace(" · ", "\n", StringComparison.Ordinal);
    }

    public override void PreDraw()
    {
        AllowBackgroundBlur = false;
        ForceMainWindow = UiWindow.KeepInViewport;
        UiWindow.ClampWindowToViewport(_windowId);
        Flags |= ImGuiWindowFlags.NoCollapse;
        _theme = IslandTheme.Push(fadeId: 0xAE000001u);
    }

    public override void PostDraw() => _theme.Dispose();

    public override void Draw()
    {
        _windowId = UiWindow.CurrentWindowId();
        UiGlass.WindowBackdrop();

        // Ctrl+K 打开/关闭全局搜索。
        if (_globalSearch is not null
            && ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows)
            && ImGui.GetIO().KeyCtrl
            && ImGui.IsKeyPressed(ImGuiKey.K, false))
        {
            _globalSearch.Toggle();
        }

        if (_activeView == ActiveView.Module && _releaseNotes.Pending)
            _activeView = ActiveView.ReleaseNotesRecent;
        SettingSearch.BeginFrame();
        NavRailLayout.Draw("##main-nav", RailLogicalWidth, _drawLeftPanelAction, _drawRightPanelAction);
        UiWindow.ClampCurrentWindowToViewport();
        LastPosition = ImGui.GetWindowPos();

        _globalSearch?.Draw(_navigateAction);
    }

    private void DrawLeftPanel()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var manifest = _pluginInterface.Manifest;
        var inset = 12f * scale;
        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + inset);
        UiFont.DrawTitle(ImGui.GetWindowDrawList(), ImGui.GetCursorScreenPos(), ImGui.GetColorU32(UiColors.TextPrimary), manifest.Name ?? "AEAssist4");
        ImGui.Dummy(new Vector2(ImGui.GetContentRegionAvail().X - inset, UiFont.TitleSize));

        ImGui.SetCursorPosX(ImGui.GetCursorPosX() + inset);
        UiText.Disabled(ImGui.CalcTextSize(_versionText).X <= ImGui.GetContentRegionAvail().X ? _versionText : _stackedVersionText);

        // 全局搜索触发器。
        if (_globalSearch is not null)
        {
            UiLayout.Placeholder(new Vector2(1f, 8f * scale));
            DrawSearchTrigger(scale);
        }

        var modules = _moduleManager.Modules;
        var lastGroup = -1;
        for (var i = 0; i < modules.Count; i++)
        {
            var module = modules[i];
            var group = GroupForOrder(module.Info.Order);
            if (group != lastGroup)
            {
                lastGroup = group;
                if (group > 0)
                    NavRailLayout.SectionHeader(GroupTitle(group));
                else
                    UiLayout.Placeholder(new Vector2(1f, 6f * scale));
            }

            var isSelected = _activeView == ActiveView.Module && _moduleManager.SelectedModule == module;
            using var id = ImRaii.PushId(i);
            if (NavRailLayout.Item(
                    "##main-nav-item",
                    App.Loc(module.Info.LocKey),
                    isSelected,
                    IconForModule(module.Info.Id),
                    StatusDotForModule(module.Info.Id),
                    role: UiWidgetRole.Selectable))
            {
                SettingSearch.Clear();
                _moduleManager.SelectModule(i);
                _activeView = ActiveView.Module;
                _openedForSettings = false;
            }
        }

        DrawRailFooter();
    }

    private void DrawSearchTrigger(float scale)
    {
        var availW = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var height = MathF.Max(30f * scale, ImGui.GetTextLineHeight() + 6f * scale);
        var pressed = ImGui.InvisibleButton("##main-global-search", new Vector2(availW, height));
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            UiMouse.Hand();

        var hover = UiAnim.Toggle(ImGui.GetID("##main-global-search-h"), hovered);
        var drawList = ImGui.GetWindowDrawList();
        var bg = UiColors.Mix(UiColors.IslandTile, UiColors.IslandTileHovered, hover);
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(bg), 8f * scale);
        drawList.AddRect(min, max, ImGui.GetColorU32(UiColors.Mix(UiColors.IslandBorder, UiColors.Accent(), hover * 0.5f)), 8f * scale, ImDrawFlags.None, MathF.Max(1f, scale));

        IslandButton.DrawGlyphIcon(drawList, new Vector2(min.X + 14f * scale, (min.Y + max.Y) * 0.5f), 12f * scale, IslandGlyph.Search, ImGui.GetColorU32(UiColors.IslandGrip));
        var textY = min.Y + (height - ImGui.GetTextLineHeight()) * 0.5f;
        var prompt = App.Loc("global_search.trigger"); // 搜索…
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, prompt + "##main-global-search");
        UiFont.Text(drawList, new Vector2(min.X + 26f * scale, textY), ImGui.GetColorU32(UiColors.IslandGrip), prompt);

        const string Shortcut = "Ctrl+K";
        var fontSize = UiFont.ShortcutSize;
        var hintSize = UiFont.MeasureScaled(Shortcut, fontSize);
        if (availW >= ImGui.CalcTextSize(prompt).X + hintSize.X + 48f * scale)
        {
            var badgeMin = new Vector2(max.X - hintSize.X - 14f * scale, min.Y + 4f * scale);
            var badgeMax = new Vector2(max.X - 6f * scale, max.Y - 4f * scale);
            drawList.AddRectFilled(badgeMin, badgeMax, ImGui.GetColorU32(UiColors.IslandSurface with { W = 0.65f }), 4f * scale);
            UiFont.DrawScaled(drawList, new Vector2(badgeMin.X + 4f * scale, min.Y + (height - hintSize.Y) * 0.5f), ImGui.GetColorU32(UiColors.IslandGrip), Shortcut, fontSize);
        }

        if (pressed)
            _globalSearch?.Open();
    }

    private static int GroupForOrder(int order)
    {
        if (order < ModuleOrder.CombatRoutine)
            return 0; // 工作台
        if (order < ModuleOrder.Mechanics)
            return 1; // 战斗
        if (order < ModuleOrder.Interface)
            return 2; // 副本辅助
        return 3;     // 外观与系统
    }

    private static string GroupTitle(int group) => group switch
    {
        1 => App.Loc("nav.group_combat"), // 战斗
        2 => App.Loc("nav.group_duty"),   // 副本辅助
        _ => App.Loc("nav.group_system"), // 外观与系统
    };

    private static IslandGlyph IconForModule(string id) => id switch
    {
        "home" => IslandGlyph.Home,
        "combat" => IslandGlyph.Swords,
        "actions" => IslandGlyph.Bolt,
        "targetselector" => IslandGlyph.Crosshair,
        "mechanics" => IslandGlyph.Shield,
        "dutyflow" => IslandGlyph.Route,
        "automation" => IslandGlyph.Compass,
        "interface" => IslandGlyph.Sliders,
        "integrations" => IslandGlyph.Plug,
        "system" => IslandGlyph.Database,
        "online_data" => IslandGlyph.Database,
        _ => IslandGlyph.Info,
    };

    private Vector4? StatusDotForModule(string id)
    {
        if (string.Equals(id, "combat", StringComparison.OrdinalIgnoreCase) && _combatRoutine is not null)
        {
            var state = SegmentedStateBar.MapState(_combatRoutine.IsEnabled, _combatRoutine.IsPaused, _combatRoutine.IsStopped);
            return state switch
            {
                CombatControlState.Running => UiColors.StateRunning,
                CombatControlState.Paused => UiColors.StatePaused,
                _ => null,
            };
        }

        if (string.Equals(id, "mechanics", StringComparison.OrdinalIgnoreCase)
            && _mechanicsConflictGuard?.IsBlocked != true
            && _configuration?.Mechanics.ComputeIsEffectivelyActive() == true)
        {
            return UiColors.Info;
        }

        if (string.Equals(id, "dutyflow", StringComparison.OrdinalIgnoreCase)
            && _configuration?.DutyFlow.Enabled == true)
        {
            return UiColors.Info;
        }

        return null;
    }

    private void DrawRailFooter()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var releaseNotesLabel = App.Loc("main.release_notes"); // 更新日志
        var releaseNotesH = NavRailLayout.ItemHeight(releaseNotesLabel);
        var aboutLabel = App.Loc("main.about"); // 关于
        var aboutH = NavRailLayout.ItemHeight(aboutLabel);
        var spacingY = ImGui.GetStyle().ItemSpacing.Y;
        var footerH = releaseNotesH + aboutH + spacingY * 2f + 10f * scale;

        var pushDown = ImGui.GetContentRegionAvail().Y - footerH;
        if (pushDown > 0f)
            UiLayout.Placeholder(new Vector2(0f, pushDown));

        UiLayout.Divider();
        UiLayout.Placeholder(new Vector2(1f, 2f * scale));

        if (NavRailLayout.Item("##main-release-notes", releaseNotesLabel,
                _activeView is ActiveView.ReleaseNotesRecent or ActiveView.ReleaseNotesHistory,
                IslandGlyph.History,
                role: UiWidgetRole.Selectable))
        {
            _activeView = ActiveView.ReleaseNotesHistory;
            _openedForSettings = false;
        }

        if (NavRailLayout.Item("##main-about", aboutLabel,
                _activeView == ActiveView.About,
                IslandGlyph.Info,
                role: UiWidgetRole.Selectable))
        {
            _activeView = ActiveView.About;
            _openedForSettings = false;
        }
    }

    private void DrawRightPanel()
    {
        var pageId = _activeView switch
        {
            ActiveView.ReleaseNotesRecent => -3,
            ActiveView.ReleaseNotesHistory => -4,
            ActiveView.About => -5,
            ActiveView.Settings => -2,
            _ => _moduleManager.SelectedIndex,
        };
        using var page = UiLayout.PageEnter("##main-page", pageId);
        switch (_activeView)
        {
            case ActiveView.ReleaseNotesRecent:
                _releaseNotes.Draw(recentOnly: true);
                break;
            case ActiveView.ReleaseNotesHistory:
                _releaseNotes.Draw(recentOnly: false);
                break;
            case ActiveView.About:
                _aboutPage.Draw();
                break;
            case ActiveView.Settings:
                _configWindow.DrawContent();
                break;
            default:
                _moduleManager.SelectedModule?.DrawContent();
                SettingSearch.FinishContent();
                break;
        }
    }
}
