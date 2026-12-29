using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Interface;

namespace AEAssist4.Framework.Windows;

// 搜索结果携带稳定的行标识，显示语言和同名设置不影响跳转。
internal readonly record struct SettingSearchEntry(
    string Title, string Category, string ModuleId, int Tab, string? Target, string CategoryKey,
    string Chinese, string English, string Keywords);

// 搜索框打开时收集设置名和当前职业提供的动态控件。
internal sealed class SettingSearchCatalog(ILocalization localization, IMemApiData? data = null, IMemApiClient? client = null)
{
    private readonly List<SettingSearchEntry> _items = [];
    private readonly List<(SettingSearchEntry Item, int Score)> _scored = [];
    private readonly IReadOnlyDictionary<string, string>? _zh = (localization as LocalizationService)?.SearchTable(true);
    private readonly IReadOnlyDictionary<string, string>? _en = (localization as LocalizationService)?.SearchTable(false);
    private static readonly Comparison<(SettingSearchEntry Item, int Score)> ScoreDescending =
        static (a, b) => b.Score.CompareTo(a.Score);

    internal IMemApiData? Data => data;
    internal IMemApiClient? Client => client;

    internal void RegisterSettings(ICombatRoutineService? combat, IRotationUiSession? session)
    {
        InterfaceSearchItems.Register(this);
        ModuleSearchItems.Register(this);
        CombatSearchItems.Register(this, combat, session);
        if (session is null)
            return;

        RegisterControls(session.Definition.Controls, "combat.hub_controls_group");
        RegisterControls(session.Definition.Settings, "combat.hub_settings_group");
    }

    private void RegisterControls(IReadOnlyList<UiControl> controls, string group)
    {
        foreach (var control in controls)
        {
            var keywords = control.Key;
            if (control.ShortLabelKey is { Length: > 0 } shortKey)
                keywords += $" {_zh?.GetValueOrDefault(shortKey)} {_en?.GetValueOrDefault(shortKey)}";
            AddItem("combat", CombatRoutineModule.TabCurrentAcr, control.SectionKey ?? group, control.LabelKey,
                "acr:" + control.Key, keywords: keywords);
        }
    }

    internal void AddPage(string moduleId, int tab, string categoryKey, string titleKey, string keywords) =>
        AddLocalized(moduleId, tab, categoryKey, titleKey, null, null, keywords);

    internal void Add(string moduleId, int tab, string categoryKey, params ReadOnlySpan<string> keys)
    {
        foreach (var key in keys)
            AddItem(moduleId, tab, categoryKey, key);
    }

    internal void AddItem(string moduleId, int tab, string categoryKey, string titleKey,
        string? target = null, object? argument = null, string? keywords = null) =>
        AddLocalized(moduleId, tab, categoryKey, titleKey, target ?? titleKey, argument, keywords);

    private void AddLocalized(string moduleId, int tab, string categoryKey, string titleKey,
        string? target, object? argument, string? keywords)
    {
        var title = localization.Translate(titleKey);
        _items.Add(new(Format(title), localization.Translate(categoryKey), moduleId, tab, target, categoryKey,
            Format(_zh?.GetValueOrDefault(titleKey) ?? title), Format(_en?.GetValueOrDefault(titleKey) ?? title),
            keywords ?? string.Empty));

        string Format(string text) => argument is null ? text : string.Format(text, argument);
    }

    internal void AddText(string moduleId, int tab, string categoryKey, string title, string target, string? keywords = null) =>
        _items.Add(new(title, localization.Translate(categoryKey), moduleId, tab, target, categoryKey,
            title, title, keywords ?? string.Empty));

    internal void Find(string query, List<SettingSearchEntry> results)
    {
        results.Clear();
        query = query.Trim();
        if (query.Length == 0)
        {
            foreach (var item in _items)
                if (item.Target is null)
                    results.Add(item);
            return;
        }

        _scored.Clear();
        for (var i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var score = Score(in item, query);
            if (score > 0)
                _scored.Add((item, score));
        }

        _scored.Sort(ScoreDescending);
        for (var i = 0; i < _scored.Count; i++)
            results.Add(_scored[i].Item);
    }

    private int Score(in SettingSearchEntry item, string query)
    {
        const StringComparison comparison = StringComparison.OrdinalIgnoreCase;
        if (item.Title.Equals(query, comparison) || item.Chinese.Equals(query, comparison) || item.English.Equals(query, comparison))
            return 100;
        if (item.Title.Contains(query, comparison) || item.Chinese.Contains(query, comparison) || item.English.Contains(query, comparison))
            return 80;
        if (item.Keywords.Contains(query, comparison))
            return 60;
        return item.Category.Contains(query, comparison)
               || _zh?.GetValueOrDefault(item.CategoryKey)?.Contains(query, comparison) == true
               || _en?.GetValueOrDefault(item.CategoryKey)?.Contains(query, comparison) == true ? 40 : 0;
    }
}
