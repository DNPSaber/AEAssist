using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.TargetSelector;

// 目标选择器设置页：分常规配置、副本特殊规则与场景规则三页签；选敌运行不依赖页面可见或战斗循环启用。
[Module]
internal sealed class TargetSelectorModule : IModule
{
    private const float PriorityComboWidth = 240f;
    private const float DutySearchWidth = 280f;

    private static readonly TargetSelectorPriority[] Priorities = Enum.GetValues<TargetSelectorPriority>();

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IMemApiDuty? _duty;
    private readonly ILocalization? _localization;
    private readonly DutyRuleCardEntry[] _dutyRules;

    private readonly string[] _tabLabels = new string[3];
    private readonly Card _masterCard;
    private readonly Card _filtersCard;
    private readonly Card _priorityCard;
    private readonly Card _dutyHeaderCard;
    private readonly Card _scenesCard;
    private readonly Card _guardrailsCard;
    private readonly Action _drawPriorityOptions;

    private string _dutySearchQuery = string.Empty;
    private string? _cachedLanguage;
    private string _cachedDutyCountBadge = string.Empty;
    private int _cachedShownCount = -1;
    private string _cachedShownCountText = string.Empty;
    private string? _cachedFilterQuery;
    private uint _cachedFilterTerritoryId = uint.MaxValue;
    private string? _cachedFilterLang;

    private uint _currentTerritoryId;
    private bool _hasActiveDutyRule;
    private bool _changed;
    private TargetSelectorSettings _currentSettings = new();

    public TargetSelectorModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        IEnumerable<IDutyTargetRule> dutyRules,
        IMemApiDuty? duty = null,
        ILocalization? localization = null,
        BuiltInDutyTargetRuleCatalog? builtInCatalog = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _duty = duty;
        _localization = localization;

        _masterCard = new Card { Id = "target-selector-master", ContentsAction = DrawMasterCard };
        _filtersCard = new Card { Id = "target-selector-filters", ContentsAction = DrawFiltersCard };
        _priorityCard = new Card { Id = "target-selector-priority", ContentsAction = DrawPriorityCard };
        _dutyHeaderCard = new Card { Id = "target-selector-duty-header", ContentsAction = DrawDutyHeaderCard };
        _scenesCard = new Card { Id = "target-selector-scenes", ContentsAction = DrawScenesCard };
        _guardrailsCard = new Card { Id = "target-selector-guardrails", ContentsAction = DrawGuardrailsCard };
        _drawPriorityOptions = DrawPriorityOptions;

        var ordered = OrderDutyRules(TargetSelectorService.MergeDutyRules(dutyRules, builtInCatalog?.Rules));
        _dutyRules = new DutyRuleCardEntry[ordered.Count];
        for (var i = 0; i < ordered.Count; i++)
        {
            var entry = new DutyRuleCardEntry(ordered[i].Rule, ordered[i].Info);
            entry.Card = new Card { Id = $"target-selector-duty-{entry.Info.Id}", ContentsAction = () => DrawDutyRuleEntry(entry) };
            _dutyRules[i] = entry;
        }
    }

    public ModuleInfo Info { get; } = new("targetselector", "module.target_selector", ModuleOrder.TargetSelector); // 目标选择器

    private int _activeTab;

    /// <summary>切换至指定页签。</summary>
    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, 2);

    public void DrawContent()
    {
        _changed = false;
        _currentSettings = _configuration.TargetSelector ??= new TargetSelectorSettings();
        _currentTerritoryId = _duty?.GetCurrentTerritoryId() ?? 0u;
        _hasActiveDutyRule = HasActiveDutyRule(_currentTerritoryId);
        EnsureCachedStrings();

        PageScaffold.DrawHeader(App.Loc("module.target_selector"), App.Loc("target_selector.subtitle")); // 目标选择器 / 自动管理当前目标，按场景策略与副本特殊机制规则选敌。

        _tabLabels[0] = App.Loc("target_selector.tab_settings");   // 常规配置
        _tabLabels[1] = App.Loc("target_selector.tab_duty_rules"); // 副本特殊规则
        _tabLabels[2] = App.Loc("target_selector.tab_scenes");     // 场景规则

        SegmentedTabs.Draw("##target-selector-tabs", _tabLabels, ref _activeTab);
        // 切页签时内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##target-selector-page", _activeTab);
        UiLayout.Spacer();

        switch (_activeTab)
        {
            case 0:
                DrawSettingsTab();
                break;
            case 1:
                DrawDutyRulesTab();
                break;
            default:
                DrawScenesTab();
                break;
        }

        if (_changed)
            _configuration.Save(_pluginInterface);
    }

    public void OnSelected() { }

    public void OnDeselected() { }

    // ── 页签 0：常规配置 ──

    private void DrawSettingsTab()
    {
        var cardBg = UiColors.SurfaceCard();
        _masterCard.BackgroundColor = cardBg;
        _masterCard.AccentColor = UiColors.IslandBorder;
        _filtersCard.BackgroundColor = cardBg;
        _filtersCard.AccentColor = UiColors.IslandBorder;
        _priorityCard.BackgroundColor = cardBg;
        _priorityCard.AccentColor = UiColors.IslandBorder;

        _masterCard.Draw();
        _filtersCard.Draw();
        _priorityCard.Draw();
    }

    private void DrawMasterCard()
    {
        var settings = _currentSettings;
        UiText.Label(App.Loc("target_selector.card_master")); // 自动选敌
        ImGui.SameLine();
        if (settings.Enabled)
            StatusBadge.Success(App.Loc("target_selector.badge_enabled")); // 已启用
        else
            StatusBadge.Info(App.Loc("target_selector.badge_disabled")); // 已关闭

        if (_hasActiveDutyRule)
        {
            ImGui.SameLine();
            StatusBadge.Success(App.Loc("target_selector.badge_current_duty_active")); // 当前副本生效
        }

        UiLayout.Divider();

        var enabled = settings.Enabled;
        if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.enabled"), ref enabled)) // 自动选择敌人
        {
            settings.Enabled = enabled;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("target_selector.enabled_hint")); // 自动选择敌人说明

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
        {
            UiText.Wrapped(App.Loc("target_selector.help")); // 自动选敌与 AoE 选敌说明
            UiText.Wrapped(App.Loc("target_selector.quick_tip_desc")); // 服务器信息栏与斜杠命令快捷切换说明
        }
    }

    private void DrawFiltersCard()
    {
        var settings = _currentSettings;
        UiText.Label(App.Loc("target_selector.card_filters")); // 筛选与切换策略
        UiLayout.Divider();

        using (UiLayout.Disabled(!settings.Enabled))
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(App.Loc("target_selector.section_filters")); // 目标筛选

            var prioritizeAttackMarkers = settings.PrioritizeAttackMarkers;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.prioritize_attack_markers"), ref prioritizeAttackMarkers)) // 优先选中攻击标记目标
            {
                settings.PrioritizeAttackMarkers = prioritizeAttackMarkers;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.prioritize_attack_markers_hint")); // 优先选中攻击标记目标说明

            var excludeIgnoreMarkers = settings.ExcludeIgnoreMarkedTargets;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.exclude_ignore_markers"), ref excludeIgnoreMarkers)) // 排除带禁止标记的目标
            {
                settings.ExcludeIgnoreMarkedTargets = excludeIgnoreMarkers;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.exclude_ignore_markers_hint")); // 排除带禁止标记的目标说明

            var excludeTrainingDummies = settings.ExcludeTrainingDummies;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.exclude_training_dummies"), ref excludeTrainingDummies)) // 排除训练假人
            {
                settings.ExcludeTrainingDummies = excludeTrainingDummies;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.exclude_training_dummies_hint")); // 排除训练假人说明

            var allowUnengaged = settings.AllowUnengagedInDeepDungeon;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.deep_dungeon_unengaged"), ref allowUnengaged)) // 深层迷宫允许选择未进战敌人
            {
                settings.AllowUnengagedInDeepDungeon = allowUnengaged;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.deep_dungeon_unengaged_hint")); // 已进战敌人优先及主动开怪提示

            UiLayout.Spacer();
            UiLayout.Divider();
            UiLayout.Spacer();

            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Label(App.Loc("target_selector.section_behavior")); // 切换与保护

            var keepCurrentTarget = settings.KeepCurrentTarget;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.keep_current_target"), ref keepCurrentTarget)) // 当前有目标时不切换
            {
                settings.KeepCurrentTarget = keepCurrentTarget;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.keep_current_target_hint")); // 当前有目标时不切换说明

            var attackWhileTargetingAlly = settings.AttackEnemiesWhileTargetingAlly;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.attack_while_targeting_ally"), ref attackWhileTargetingAlly)) // 选中队友时仍自动对敌施法
            {
                settings.AttackEnemiesWhileTargetingAlly = attackWhileTargetingAlly;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.attack_while_targeting_ally_hint")); // 选中队友时仍自动对敌施法说明

            var disableOnDeath = settings.DisableOnDeath;
            if (ConfigCheckbox.Draw(SettingSearch.Label("target_selector.disable_on_death"), ref disableOnDeath)) // 死亡时自动关闭
            {
                settings.DisableOnDeath = disableOnDeath;
                _changed = true;
            }
            UiTooltip.ForLast(App.Loc("target_selector.disable_on_death_hint")); // 死亡时自动关闭说明
        }
    }

    private void DrawPriorityCard()
    {
        var settings = _currentSettings;
        UiText.Label(App.Loc("target_selector.card_priority")); // 普通副本排序
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("target_selector.priority_hint")); // 仅用于普通副本排序说明
        UiLayout.Spacer();

        var priorityLabel = SettingSearch.Label("target_selector.priority"); // 固定选敌优先级
        using (UiLayout.Disabled(!settings.Enabled))
        using (UiLayout.WithLabeledItemWidth(PriorityComboWidth, priorityLabel))
        {
            UiSelect.Combo(priorityLabel, Label(settings.Priority), _drawPriorityOptions);
            UiTooltip.ForLast(App.Loc("target_selector.priority_hint")); // 仅用于普通副本排序说明
        }
    }

    private void DrawPriorityOptions()
    {
        var settings = _currentSettings;
        var selected = settings.Priority;
        for (var i = 0; i < Priorities.Length; i++)
        {
            var priority = Priorities[i];
            if (UiSelect.Selectable(Label(priority), priority == selected) && priority != selected)
            {
                settings.Priority = priority;
                _changed = true;
            }
        }
    }

    // ── 页签 1：副本特殊规则 ──

    private void DrawDutyRulesTab()
    {
        var query = _dutySearchQuery.Trim();
        var lang = _localization?.CurrentLanguage ?? string.Empty;
        var cardBg = UiColors.SurfaceCard();

        if (!string.Equals(_cachedFilterQuery, query, StringComparison.Ordinal)
            || _cachedFilterTerritoryId != _currentTerritoryId
            || !string.Equals(_cachedFilterLang, lang, StringComparison.Ordinal))
        {
            _cachedFilterQuery = query;
            _cachedFilterTerritoryId = _currentTerritoryId;
            _cachedFilterLang = lang;
            var shownCount = 0;

            for (var i = 0; i < _dutyRules.Length; i++)
            {
                var entry = _dutyRules[i];
                RefreshDutyRuleText(entry);
                entry.IsActive = IsRuleActiveForTerritory(entry.Rule, _currentTerritoryId);
                entry.IsVisible = MatchesDutySearch(query, entry.Name, entry.Category, entry.Scope, entry.Summary, entry.Detail);
                if (entry.IsVisible)
                    shownCount++;
            }

            if (_cachedShownCount != shownCount || _cachedShownCountText.Length == 0)
            {
                _cachedShownCount = shownCount;
                _cachedShownCountText = App.Loc("target_selector.duty_rules.count_summary", shownCount, _dutyRules.Length); // 显示 {0} / {1} 项
            }
        }

        _dutyHeaderCard.BackgroundColor = cardBg;
        _dutyHeaderCard.AccentColor = UiColors.IslandBorder;
        _dutyHeaderCard.Draw();

        // 第一遍先画当前所在副本的生效规则，第二遍画其余规则，避免每帧分配排序容器。
        for (var pass = 0; pass < 2; pass++)
        {
            var drawActive = pass == 0;
            for (var i = 0; i < _dutyRules.Length; i++)
            {
                var entry = _dutyRules[i];
                if (!entry.IsVisible || entry.IsActive != drawActive)
                    continue;

                entry.Card.BackgroundColor = cardBg;
                entry.Card.AccentColor = entry.IsActive ? UiColors.Success : UiColors.IslandBorder;
                entry.Card.Draw();
            }
        }

        if (_cachedShownCount == 0)
            UiEmptyState.Draw(App.Loc("target_selector.duty_rules.no_matches")); // 没有匹配的副本规则。
    }

    private void DrawDutyHeaderCard()
    {
        UiText.Label(App.Loc("target_selector.duty_rules.title")); // 已单独适配的副本规则
        ImGui.SameLine();
        StatusBadge.Info(_cachedDutyCountBadge);
        ImGui.SameLine();
        StatusBadge.Success(App.Loc("target_selector.badge_auto_active")); // 自动生效
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("target_selector.duty_rules.intro_desc")); // 副本专属机制选敌规则自动生效说明
        UiLayout.Spacer();

        _ = UiSearchInput.Draw(
            "##TargetSelectorDutySearch",
            App.Loc("target_selector.duty_rules.search_hint"), // 搜索副本名称、类型或机制关键词…
            ref _dutySearchQuery,
            64,
            logicalWidth: DutySearchWidth);
        ImGui.SameLine();
        UiText.Disabled(_cachedShownCountText);
    }

    private static void DrawDutyRuleEntry(DutyRuleCardEntry entry)
    {
        UiText.Label(entry.Name);
        ImGui.SameLine();
        StatusBadge.Info(entry.Category);
        if (entry.IsActive)
        {
            ImGui.SameLine();
            StatusBadge.Success(App.Loc("target_selector.badge_current_duty_active")); // 当前副本生效
        }

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(entry.ScopeText);
        UiLayout.Divider();

        UiText.Bullet(entry.Summary);
        if (!string.IsNullOrEmpty(entry.Detail))
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Bullet(entry.Detail);
        }
    }

    // ── 页签 2：场景规则 ──

    private void DrawScenesTab()
    {
        var cardBg = UiColors.SurfaceCard();
        _scenesCard.BackgroundColor = cardBg;
        _scenesCard.AccentColor = UiColors.IslandBorder;
        _guardrailsCard.BackgroundColor = cardBg;
        _guardrailsCard.AccentColor = UiColors.IslandBorder;

        _scenesCard.Draw();
        _guardrailsCard.Draw();
    }

    private static void DrawScenesCard()
    {
        UiText.Label(App.Loc("target_selector.scenes.title")); // 按场景自动选敌
        ImGui.SameLine();
        StatusBadge.Info(App.Loc("target_selector.badge_auto_active")); // 自动生效
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("target_selector.scenes.intro_desc")); // 场景判定顺序与通用限制说明
        UiLayout.Spacer();

        UiText.Bullet(App.Loc("target_selector.scenes.deep_dungeon")); // 1. 深层迷宫规则
        UiText.Bullet(App.Loc("target_selector.scenes.fate"));         // 2. FATE 规则
        UiText.Bullet(App.Loc("target_selector.scenes.duty"));         // 3. 普通副本规则
        UiText.Bullet(App.Loc("target_selector.scenes.hunt"));         // 4. 野外精英狩猎规则
        UiText.Bullet(App.Loc("target_selector.scenes.open_world"));   // 5. 普通野外与住宅区规则
    }

    private static void DrawGuardrailsCard()
    {
        UiText.Label(App.Loc("target_selector.guardrails.card_title")); // 通用护栏与 AoE 协同
        UiLayout.Divider();

        UiText.Bullet(App.Loc("target_selector.guardrails.range_desc"));  // 距离与失效释放说明
        UiText.Bullet(App.Loc("target_selector.guardrails.manual_desc")); // 手动保护与暂停说明
        UiText.Bullet(App.Loc("target_selector.guardrails.aoe_desc"));    // AoE 选优协同说明
    }

    // ── 文案缓存与纯逻辑辅助 ──

    private void EnsureCachedStrings()
    {
        var language = _localization?.CurrentLanguage ?? string.Empty;
        if (string.Equals(_cachedLanguage, language, StringComparison.Ordinal))
            return;

        _cachedLanguage = language;
        _cachedDutyCountBadge = App.Loc("target_selector.badge_duty_count", _dutyRules.Length); // 已适配 {0} 个副本
        _cachedShownCount = -1;
        for (var i = 0; i < _dutyRules.Length; i++)
            _dutyRules[i].CachedLanguage = null;
    }

    private void RefreshDutyRuleText(DutyRuleCardEntry entry)
    {
        var language = _cachedLanguage ?? string.Empty;
        if (string.Equals(entry.CachedLanguage, language, StringComparison.Ordinal))
            return;

        entry.CachedLanguage = language;
        entry.Name = App.Loc(entry.Info.NameKey);           // 副本名称
        entry.Category = App.Loc(entry.Info.CategoryKey);   // 副本类型
        entry.Scope = App.Loc(entry.Info.ScopeKey);         // 适用范围
        entry.ScopeText = App.Loc("target_selector.duty_rules.scope_label", entry.Scope); // 适用范围：{0}
        entry.Summary = App.Loc(entry.Info.RuleSummaryKey); // 核心规则摘要
        entry.Detail = entry.Info.DetailKey is { } detailKey ? App.Loc(detailKey) : null; // 补充规则说明
    }

    private bool HasActiveDutyRule(uint territoryId)
    {
        if (territoryId == 0)
            return false;

        for (var i = 0; i < _dutyRules.Length; i++)
        {
            if (IsRuleActiveForTerritory(_dutyRules[i].Rule, territoryId))
                return true;
        }
        return false;
    }

    private static string Label(TargetSelectorPriority priority) =>
        App.Loc(priority.ToLocalizationKey()); // 固定选敌优先级文案

    internal static IReadOnlyList<(IDutyTargetRule Rule, DutyTargetRuleInfo Info)> OrderDutyRules(IEnumerable<IDutyTargetRule> rules)
    {
        var list = new List<(IDutyTargetRule Rule, DutyTargetRuleInfo Info)>();
        foreach (var rule in rules)
        {
            if (rule.Info is { } info)
                list.Add((rule, info));
        }

        list.Sort(static (left, right) =>
        {
            var order = left.Info.DisplayOrder.CompareTo(right.Info.DisplayOrder);
            return order != 0 ? order : StringComparer.Ordinal.Compare(left.Info.Id, right.Info.Id);
        });
        return list;
    }

    internal static bool IsRuleActiveForTerritory(IDutyTargetRule rule, uint territoryId) =>
        territoryId != 0 && rule.TerritoryIds.Contains(territoryId);

    internal static bool MatchesDutySearch(string query, string name, string category, string scope, string summary, string? detail)
    {
        if (string.IsNullOrWhiteSpace(query))
            return true;

        var trimmed = query.Trim();
        return name.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
            || category.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
            || scope.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
            || summary.Contains(trimmed, StringComparison.OrdinalIgnoreCase)
            || (detail is not null && detail.Contains(trimmed, StringComparison.OrdinalIgnoreCase));
    }

    private sealed class DutyRuleCardEntry(IDutyTargetRule rule, DutyTargetRuleInfo info)
    {
        public IDutyTargetRule Rule { get; } = rule;
        public DutyTargetRuleInfo Info { get; } = info;
        public Card Card { get; set; } = null!;
        public string? CachedLanguage { get; set; }
        public string Name { get; set; } = string.Empty;
        public string Category { get; set; } = string.Empty;
        public string Scope { get; set; } = string.Empty;
        public string ScopeText { get; set; } = string.Empty;
        public string Summary { get; set; } = string.Empty;
        public string? Detail { get; set; }
        public bool IsActive { get; set; }
        public bool IsVisible { get; set; }
    }
}
