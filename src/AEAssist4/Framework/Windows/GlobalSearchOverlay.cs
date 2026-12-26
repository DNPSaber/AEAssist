using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.Framework.Windows;

/// <summary>
/// 全局设置搜索覆盖层（Ctrl+K）：检索全部宿主模块、子页签、设置项与当前 ACR 动态控件，按中英文名定位。
/// </summary>
[Service]
internal sealed class GlobalSearchOverlay
{
    private const string WindowId = "###aeassist-global-search";
    private const float PanelWidth = 520f;

    private readonly IRotationUiService? _uiService;
    private readonly ICombatRoutineService? _combat;
    private readonly IMemApiClient? _client;
    private readonly ILocalization _localization;
    private readonly List<SettingSearchEntry> _results = [];
    private SettingSearchCatalog? _catalog;
    private SearchContext _context;
    private string? _previousQuery;
    private bool _scrollToSelection;
    private string _query = string.Empty;
    private bool _open;
    private bool _focusInput;
    private int _selectedIndex;

    private readonly record struct SearchContext(
        PackageSessionKey? Session, RotationIdentity? Rotation, long Hotkeys, JobId? Job, bool HideHub,
        IReadOnlyList<TimelineOptionDefinition>? Options, bool HasTimelineSelector, string Language);

    private static readonly (string TitleKey, string CategoryKey, string Keywords, string ModuleId, int SubTab)[] Pages =
    [
        ("module.home", "nav.group_workspace", "home status ready check dashboard", "home", 0),
        ("module.combat", "nav.group_combat", "combat acr rotation timeline opener policy", "combat", 0),
        ("combat.tab_overview", "module.combat", "", "combat", 0),
        ("combat.tab_current_acr", "module.combat", "acr settings control hotkey style", "combat", 1),
        ("combat.tab_repositories", "module.combat", "repo repository timeline github gitee", "combat", 2),
        ("combat.tab_dev", "module.combat", "dev developer reload debug trace", "combat", 3),
        ("module.actions", "nav.group_combat", "potion burst sprint raise interrupt stance arms length", "actions", 0),
        ("module.target_selector", "nav.group_combat", "target selector enemy priority duty scene", "targetselector", 0),
        ("target_selector.tab_settings", "module.target_selector", "", "targetselector", 0),
        ("target_selector.tab_duty_rules", "module.target_selector", "duty rule special target", "targetselector", 1),
        ("target_selector.tab_scenes", "module.target_selector", "fate hunt deep dungeon dummy", "targetselector", 2),
        ("module.mechanics", "nav.group_duty", "mechanics radar hazard dodge 2d 3d", "mechanics", 0),
        ("mechanics.tab_general", "module.mechanics", "", "mechanics", 0),
        ("mechanics.tab_debug", "module.mechanics", "", "mechanics", 1),
        ("module.dutyflow", "nav.group_duty", "dutyflow auto duty flow navex record", "dutyflow", 0),
        ("dutyflow.tab_general", "module.dutyflow", "", "dutyflow", 0),
        ("dutyflow.tab_debug", "module.dutyflow", "", "dutyflow", 1),
        ("module.automation", "nav.group_duty", "automation occult crescent variant dungeon phantom", "automation", 0),
        ("automation.occult_crescent", "module.automation", "", "automation", 0),
        ("automation.variant_dungeon", "module.automation", "variant cure raise rampart spirit dart", "automation", 1),
        ("module.interface", "nav.group_system", "interface ui language glass blur dock icon", "interface", 0),
        ("interface.tab_general", "module.interface", "", "interface", 0),
        ("interface.tab_overlay", "module.interface", "overlay capsule hud tank support style color", "interface", 1),
        ("interface.tab_positional", "module.interface", "melee positional range circle gibbon", "interface", 2),
        ("module.integrations", "nav.group_system", "integrations bmr bossmod ipc", "integrations", 0),
        ("integrations.tab_bmr", "module.integrations", "", "integrations", 0),
        ("integrations.tab_ipc", "module.integrations", "", "integrations", 1),
        ("module.system", "nav.group_system", "", "system", 0),
        ("system.tab_diagnostics", "module.system", "system config debug rpc probe waymark peer log pack directory", "system", 0),
        ("system.tab_online_data", "module.system", "online data aoe tank buster invincible no casting vfx", "system", 1),
    ];

    public GlobalSearchOverlay(ILocalization localization, IRotationUiService? uiService = null,
        ICombatRoutineService? combat = null, IMemApiClient? client = null)
    {
        _localization = localization;
        _uiService = uiService;
        _combat = combat;
        _client = client;
    }

    public bool IsOpen => _open;

    public void Open()
    {
        _open = true;
        _focusInput = true;
        _selectedIndex = 0;
    }

    public void Close()
    {
        _open = false;
        _query = string.Empty;
        _focusInput = false;
        _catalog = null;
        _context = default;
        _previousQuery = null;
        _results.Clear();
    }

    public void Toggle()
    {
        if (_open)
            Close();
        else
            Open();
    }

    /// <summary>绘制全局搜索弹窗；命中并确认时调用 <paramref name="onNavigate"/>。</summary>
    public void Draw(Action<SettingSearchEntry> onNavigate)
    {
        if (!_open)
            return;

        if (ImGui.IsKeyPressed(ImGuiKey.Escape))
        {
            Close();
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        var viewport = ImGui.GetMainViewport();
        var width = MathF.Min(PanelWidth * scale, viewport.Size.X - 32f * scale);
        ImGui.SetNextWindowPos(
            new Vector2(viewport.Pos.X + (viewport.Size.X - width) * 0.5f, viewport.Pos.Y + viewport.Size.Y * 0.18f),
            ImGuiCond.Always);
        ImGui.SetNextWindowSize(new Vector2(width, 0f), ImGuiCond.Always);

        var style = new IslandPanelStyle(UiGlass.SurfaceAlpha(1f, 0.96f), 14f, 16f, 14f, Border: UiColors.Accent() with { W = 0.65f }, Shadow: true);
        using var windowStyle = IslandPanel.PushWindowStyle(style);
        using var theme = IslandTheme.Push(UiColors.Accent());
        using var window = UiWindow.Begin(
            WindowId,
            IslandPanel.WindowFlags | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings);
        if (!window.Visible)
            return;

        using (IslandPanel.Begin(style))
        {
            var closeSide = IslandButton.IconSide * scale;
            IslandSearchBox.Draw("##global-search-input", App.Loc("global_search.placeholder"), ref _query, ImGui.GetContentRegionAvail().X - closeSide - 8f * scale, maxLength: 512, focus: _focusInput); // 搜索模块、设置项或 ACR 选项…
            _focusInput = false;
            ImGui.SameLine();
            if (IslandButton.Icon("##global-search-close", IslandGlyph.Close, filled: false, App.Loc("combat.drawer_close"))) // 关闭
            {
                Close();
                return;
            }

            RefreshResults();

            if (_results.Count > 0)
            {
                var previousIndex = _selectedIndex;
                if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
                    _selectedIndex = (_selectedIndex + 1) % _results.Count;
                if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
                    _selectedIndex = (_selectedIndex - 1 + _results.Count) % _results.Count;
                _scrollToSelection |= previousIndex != _selectedIndex;
                if (ImGui.IsKeyPressed(ImGuiKey.Enter))
                {
                    var chosen = _results[Math.Clamp(_selectedIndex, 0, _results.Count - 1)];
                    Close();
                    onNavigate(chosen);
                    return;
                }
            }

            UiLayout.Placeholder(new Vector2(1f, 8f * scale));
            var listHeight = MathF.Min(320f * scale, MathF.Max(48f * scale, _results.Count * 38f * scale));
            using var child = ImRaii.Child("##global-search-list", new Vector2(0f, listHeight), false, UiScroll.Flags);
            if (child)
            {
                using var scroll = UiScroll.Begin();
                if (_results.Count == 0)
                {
                    UiEmptyState.Draw(App.Loc("global_search.empty")); // 没有匹配的结果
                    return;
                }

                for (var i = 0; i < _results.Count; i++)
                {
                    var entry = _results[i];
                    using var id = ImRaii.PushId(i);
                    var isSelected = i == _selectedIndex;
                    if (DrawResultRow(entry, isSelected, scale))
                    {
                        Close();
                        onNavigate(entry);
                        return;
                    }
                    if (isSelected && _scrollToSelection)
                    {
                        ImGui.SetScrollHereY(i == 0 ? 0f : 0.5f);
                        _scrollToSelection = false;
                    }
                }
            }
        }
    }

    private void RefreshResults()
    {
        var session = _uiService?.Current;
        var context = new SearchContext(session?.SessionKey, session?.Owner.Rotation, session?.CustomHotkeysVersion ?? 0, _client?.CurrentJob,
            CombatSearchItems.HideHub(_combat, session), _combat?.ActiveTimelineOptions,
            CombatSearchItems.HasTimelineSelector(_combat), _localization.CurrentLanguage);
        if (_catalog is null || _context != context)
        {
            _context = context;
            _catalog = new SettingSearchCatalog(_localization, App.GetService<IMemApiData>(), _client);
            foreach (var page in Pages)
                _catalog.AddPage(page.ModuleId, page.SubTab, page.CategoryKey, page.TitleKey, page.Keywords);
            _catalog.RegisterSettings(_combat, session);
            _previousQuery = null;
        }

        if (_previousQuery == _query)
            return;

        _catalog.Find(_query, _results);
        _previousQuery = _query;
        _selectedIndex = 0;
        _scrollToSelection = true;
    }

    private static bool DrawResultRow(SettingSearchEntry entry, bool selected, float scale)
    {
        var width = MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        var catSize = ImGui.CalcTextSize(entry.Category);
        var stacked = ImGui.CalcTextSize(entry.Title).X + catSize.X + 32f * scale > width;
        var lineHeight = ImGui.GetTextLineHeight();
        var size = new Vector2(width, MathF.Max(34f * scale, (stacked ? 2f : 1f) * lineHeight + 10f * scale));
        var pressed = ImGui.InvisibleButton("##res", size);
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Selectable, entry.Title + "##res", valueText: entry.Category);
        if (!ImGui.IsItemVisible())
            return pressed;
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            UiMouse.Hand();

        var drawList = ImGui.GetWindowDrawList();
        if (selected || hovered)
        {
            var fill = selected ? UiColors.Mix(UiColors.IslandTile, UiColors.Accent(), 0.22f) : UiColors.IslandTileHovered;
            drawList.AddRectFilled(min, max, ImGui.GetColorU32(fill), 8f * scale);
        }

        var textY = min.Y + (size.Y - (stacked ? 2f : 1f) * lineHeight) * 0.5f;
        using var clip = new ClipRectScope(drawList, min, max);
        UiFont.Text(drawList, new Vector2(min.X + 10f * scale, textY), ImGui.GetColorU32(UiColors.IslandText), entry.Title);
        var categoryPos = stacked ? new Vector2(min.X + 10f * scale, textY + lineHeight) : new Vector2(max.X - 10f * scale - catSize.X, textY);
        UiFont.Text(drawList, categoryPos, ImGui.GetColorU32(UiColors.IslandGrip), entry.Category);
        return pressed;
    }
}
