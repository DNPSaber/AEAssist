using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Di;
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
/// 全局设置搜索覆盖层（Ctrl+K）：检索全部宿主模块、子页签、高频设置项与当前 ACR 动态控件，选中即直达对应页面。
/// </summary>
[Service]
internal sealed class GlobalSearchOverlay
{
    private const string WindowId = "###aeassist-global-search";
    private const float PanelWidth = 520f;
    private const int MaxResults = 16;

    private readonly IRotationUiService? _uiService;
    private readonly List<SearchEntry> _results = new(MaxResults);
    private string _query = string.Empty;
    private bool _open;
    private bool _focusInput;
    private int _selectedIndex;

    public readonly record struct SearchEntry(
        string Title,
        string Category,
        string ModuleId,
        int? SubTab = null,
        string? AcrSearchTerm = null);

    private static readonly (string TitleKey, string CategoryKey, string Keywords, string ModuleId, int? SubTab)[] StaticItems =
    [
        ("module.home", "nav.group_workspace", "home status ready check dashboard", "home", null),
        ("module.combat", "nav.group_combat", "combat acr rotation timeline opener policy", "combat", 0),
        ("combat.tab_current_acr", "module.combat", "acr settings control hotkey style", "combat", 1),
        ("combat.tab_repositories", "module.combat", "repo repository timeline github gitee", "combat", 2),
        ("combat.tab_dev", "module.combat", "dev developer reload debug trace", "combat", 3),
        ("module.actions", "nav.group_combat", "potion burst sprint raise interrupt stance arms length", "actions", null),
        ("module.target_selector", "nav.group_combat", "target selector enemy priority duty scene", "targetselector", 0),
        ("target_selector.tab_duty_rules", "module.target_selector", "duty rule special target", "targetselector", 1),
        ("target_selector.tab_scenes", "module.target_selector", "fate hunt deep dungeon dummy", "targetselector", 2),
        ("module.mechanics", "nav.group_duty", "mechanics radar hazard dodge 2d 3d", "mechanics", 0),
        ("module.dutyflow", "nav.group_duty", "dutyflow auto duty flow navex record", "dutyflow", 0),
        ("module.automation", "nav.group_duty", "automation occult crescent variant dungeon phantom", "automation", 0),
        ("automation.variant_dungeon", "module.automation", "variant cure raise rampart spirit dart", "automation", 1),
        ("module.interface", "nav.group_system", "interface ui language glass blur dock icon", "interface", 0),
        ("interface.tab_overlay", "module.interface", "overlay capsule hud tank support style color", "interface", 1),
        ("interface.tab_positional", "module.interface", "melee positional range circle gibbon", "interface", 2),
        ("module.integrations", "nav.group_system", "integrations bmr bossmod ipc", "integrations", 0),
        ("system.tab_diagnostics", "module.system", "system config debug rpc probe waymark peer log pack directory", "system", 0),
        ("system.tab_online_data", "module.system", "online data aoe tank buster invincible no casting vfx", "system", 1),
    ];

    public GlobalSearchOverlay(IRotationUiService? uiService = null)
    {
        _uiService = uiService;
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
    }

    public void Toggle()
    {
        if (_open)
            Close();
        else
            Open();
    }

    /// <summary>纯函数：按关键字匹配静态条目列表。</summary>
    public static int MatchScore(string query, string title, string category, string keywords)
    {
        if (string.IsNullOrWhiteSpace(query))
            return 1;

        var trimmed = query.Trim();
        if (title.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            return 100;
        if (category.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            return 60;
        if (keywords.Contains(trimmed, StringComparison.OrdinalIgnoreCase))
            return 40;
        return 0;
    }

    /// <summary>绘制全局搜索弹窗；命中并确认时调用 <paramref name="onNavigate"/>。</summary>
    public void Draw(Action<string, int?, string?> onNavigate)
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
            IslandSearchBox.Draw("##global-search-input", App.Loc("global_search.placeholder"), ref _query, ImGui.GetContentRegionAvail().X - closeSide - 8f * scale, focus: _focusInput); // 搜索模块、设置项或 ACR 选项…
            _focusInput = false;
            ImGui.SameLine();
            if (IslandButton.Icon("##global-search-close", IslandGlyph.Close, filled: false, App.Loc("combat.drawer_close"))) // 关闭
                Close();

            RebuildResults();

            if (_results.Count > 0)
            {
                if (ImGui.IsKeyPressed(ImGuiKey.DownArrow))
                    _selectedIndex = (_selectedIndex + 1) % _results.Count;
                if (ImGui.IsKeyPressed(ImGuiKey.UpArrow))
                    _selectedIndex = (_selectedIndex - 1 + _results.Count) % _results.Count;
                if (ImGui.IsKeyPressed(ImGuiKey.Enter))
                {
                    var chosen = _results[Math.Clamp(_selectedIndex, 0, _results.Count - 1)];
                    Close();
                    onNavigate(chosen.ModuleId, chosen.SubTab, chosen.AcrSearchTerm);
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
                        onNavigate(entry.ModuleId, entry.SubTab, entry.AcrSearchTerm);
                        return;
                    }
                }
            }
        }
    }

    private void RebuildResults()
    {
        _results.Clear();
        var scored = new List<(int Score, SearchEntry Entry)>(StaticItems.Length);
        for (var i = 0; i < StaticItems.Length; i++)
        {
            var item = StaticItems[i];
            var title = App.Loc(item.TitleKey);
            var category = App.Loc(item.CategoryKey);
            var score = MatchScore(_query, title, category, item.Keywords);
            if (score > 0)
                scored.Add((score, new SearchEntry(title, category, item.ModuleId, item.SubTab)));
        }

        if (_uiService?.Current is { } session && !string.IsNullOrWhiteSpace(_query))
        {
            var acrCategory = App.Loc("combat.tab_current_acr"); // 当前 ACR
            AddDynamicControls(session.Definition.Controls, acrCategory, scored);
            AddDynamicControls(session.Definition.Settings, acrCategory, scored);
        }

        scored.Sort(static (a, b) => b.Score.CompareTo(a.Score));
        var limit = Math.Min(MaxResults, scored.Count);
        for (var i = 0; i < limit; i++)
            _results.Add(scored[i].Entry);

        _selectedIndex = _results.Count > 0 ? Math.Clamp(_selectedIndex, 0, _results.Count - 1) : 0;
    }

    private void AddDynamicControls(IReadOnlyList<AEAssist4.CombatRoutine.Contracts.UiControl> defs, string category, List<(int Score, SearchEntry Entry)> scored)
    {
        for (var i = 0; i < defs.Count; i++)
        {
            var def = defs[i];
            var label = AcrComponentRenderer.LocalizeLabel(def.LabelKey);
            var score = MatchScore(_query, label, category, def.Key);
            if (score > 0)
                scored.Add((score + 5, new SearchEntry(label, category, "combat", 1, label)));
        }
    }

    private static bool DrawResultRow(SearchEntry entry, bool selected, float scale)
    {
        var size = new Vector2(MathF.Max(1f, ImGui.GetContentRegionAvail().X), 34f * scale);
        var pressed = ImGui.InvisibleButton("##res", size);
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

        var textY = min.Y + (size.Y - ImGui.GetTextLineHeight()) * 0.5f;
        UiFont.Text(drawList, new Vector2(min.X + 10f * scale, textY), ImGui.GetColorU32(UiColors.IslandText), entry.Title);
        var catSize = ImGui.CalcTextSize(entry.Category);
        UiFont.Text(drawList, new Vector2(max.X - 10f * scale - catSize.X, textY), ImGui.GetColorU32(UiColors.IslandGrip), entry.Category);
        return pressed;
    }
}
