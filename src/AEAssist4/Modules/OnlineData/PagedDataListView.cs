using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.OnlineData;

/// <summary>在线数据分页列表基类：复用搜索、计数、分页状态与零闭包排版，并在筛选/翻页/语言变化时预格式化计数与页码。</summary>
internal abstract class PagedDataListView<TEntry>
{
    private const int PageSize = 12;

    private TEntry[] _orderedEntries = [];
    private TEntry[] _filteredEntries = [];
    private TEntry[] _rows = [];
    private string _filter = string.Empty;
    private int _page;

    private string? _cachedCountTemplate;
    private int _cachedCountFiltered = -1;
    private int _cachedCountTotal = -1;
    private string _entryCountText = string.Empty;

    private string? _cachedPageTemplate;
    private int _cachedPageCurrent = -1;
    private int _cachedPageTotal = -1;
    private string _pageText = string.Empty;

    protected int PageCount => (_filteredEntries.Length + PageSize - 1) / PageSize;

    protected ReadOnlySpan<TEntry> CurrentRows => _rows;

    protected int CurrentPage => _page;

    protected string CurrentFilter => _filter;

    protected void SetOrderedEntries(TEntry[] entries)
    {
        _orderedEntries = entries;
        ApplyFilter(_page);
    }

    protected virtual void OnBeforeFilter(string filter) { }

    protected void DrawListBody(string id, string searchHint)
    {
        using var scope = ImRaii.PushId(id);

        UiLayout.Divider();
        if (UiSearchInput.Draw("##OnlineDataSearch", searchHint, ref _filter, 128, logicalWidth: 240f))
        {
            OnBeforeFilter(_filter);
            ApplyFilter(0);
        }

        UiLayout.SameLine();
        UiText.Disabled(GetEntryCountText());

        if (_filteredEntries.Length == 0)
        {
            UiText.Disabled(App.Loc("online_data.no_matches")); // 没有匹配的条目
            return;
        }

        if (PageCount > 1)
            DrawPagination();

        DrawRows();
    }

    protected abstract bool MatchesQuery(in TEntry entry, string query);

    protected abstract void DrawRows();

    private void DrawPagination()
    {
        using (UiLayout.Disabled(_page == 0))
        {
            if (ScaledButton.Small(App.Loc("online_data.previous_page"))) // 上一页
                SelectPage(_page - 1);
        }

        UiLayout.SameLine();
        UiText.Disabled(GetPageText());

        UiLayout.SameLine();
        using (UiLayout.Disabled(_page + 1 >= PageCount))
        {
            if (ScaledButton.Small(App.Loc("online_data.next_page"))) // 下一页
                SelectPage(_page + 1);
        }
    }

    private string GetEntryCountText()
    {
        var template = App.Loc("online_data.entry_count"); // 显示 {0} / {1} 条
        var filtered = _filteredEntries.Length;
        var total = _orderedEntries.Length;
        if (!string.Equals(_cachedCountTemplate, template, StringComparison.Ordinal)
            || _cachedCountFiltered != filtered
            || _cachedCountTotal != total)
        {
            _cachedCountTemplate = template;
            _cachedCountFiltered = filtered;
            _cachedCountTotal = total;
            _entryCountText = App.Loc("online_data.entry_count", filtered, total); // 显示 {0} / {1} 条
        }

        return _entryCountText;
    }

    private string GetPageText()
    {
        var template = App.Loc("online_data.page"); // 第 {0} / {1} 页
        var current = _page + 1;
        var total = PageCount;
        if (!string.Equals(_cachedPageTemplate, template, StringComparison.Ordinal)
            || _cachedPageCurrent != current
            || _cachedPageTotal != total)
        {
            _cachedPageTemplate = template;
            _cachedPageCurrent = current;
            _cachedPageTotal = total;
            _pageText = App.Loc("online_data.page", current, total); // 第 {0} / {1} 页
        }

        return _pageText;
    }

    private void ApplyFilter(int page)
    {
        var query = _filter.Trim();
        if (query.Length == 0)
        {
            _filteredEntries = _orderedEntries;
        }
        else
        {
            var matched = new List<TEntry>();
            for (var i = 0; i < _orderedEntries.Length; i++)
            {
                if (MatchesQuery(in _orderedEntries[i], query))
                    matched.Add(_orderedEntries[i]);
            }
            _filteredEntries = [.. matched];
        }

        SelectPage(page);
    }

    private void SelectPage(int page)
    {
        _page = Math.Clamp(page, 0, Math.Max(PageCount - 1, 0));
        var start = _page * PageSize;
        var count = Math.Min(PageSize, _filteredEntries.Length - start);
        _rows = new TEntry[count];
        Array.Copy(_filteredEntries, start, _rows, 0, count);
    }
}
