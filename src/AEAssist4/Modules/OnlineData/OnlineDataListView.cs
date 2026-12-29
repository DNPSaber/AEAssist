using System.Globalization;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.OnlineData;

/// <summary>每份名单持有自己的搜索和翻页状态，按页懒解析名称，仅在快照或语言变化时重建索引。</summary>
internal sealed class OnlineDataListView(Func<uint, string?> findName, bool showStatuses = false, IClock? clock = null)
    : PagedDataListView<OnlineDataListView.Entry>
{
    private const long MissingRetryCooldownMs = 5_000;

    private IReadOnlySet<uint>? _displayedData;
    private Entry[] _entries = [];
    private bool[] _nameResolved = [];
    private uint _firstMissingId;
    private bool _hasMissingNames;
    private long _nextMissingRetryAtMs;
    private string? _cachedHint;
    private bool _allNamesResolved;

    public void Draw(string id, IReadOnlySet<uint> ids)
    {
        var searchHint = showStatuses
            ? App.Loc("online_data.search_status_hint") // 搜索状态名称或 ID
            : App.Loc("online_data.search_action_hint"); // 搜索技能名称或 ID

        var dataChanged = !ReferenceEquals(_displayedData, ids);
        var langChanged = _cachedHint is not null && !string.Equals(_cachedHint, searchHint, StringComparison.Ordinal);
        if (dataChanged || langChanged)
        {
            _displayedData = ids;
            _cachedHint = searchHint;
            _firstMissingId = 0;
            _hasMissingNames = false;
            _allNamesResolved = false;
            _nextMissingRetryAtMs = (clock?.ElapsedMs ?? 0L) + MissingRetryCooldownMs;
            var orderedIds = ids.Order().ToArray();
            _entries = new Entry[orderedIds.Length];
            _nameResolved = new bool[orderedIds.Length];
            for (var i = 0; i < orderedIds.Length; i++)
                _entries[i] = new Entry(orderedIds[i], orderedIds[i].ToString(CultureInfo.InvariantCulture), null);
            SetOrderedEntries(_entries);
        }
        else if (_hasMissingNames && clock is not null && clock.ElapsedMs >= _nextMissingRetryAtMs)
        {
            _nextMissingRetryAtMs = clock.ElapsedMs + MissingRetryCooldownMs;
            if (!string.IsNullOrWhiteSpace(findName(_firstMissingId)))
            {
                _firstMissingId = 0;
                _hasMissingNames = false;
                _allNamesResolved = false;
                Array.Clear(_nameResolved);
                SetOrderedEntries(_entries);
            }
        }
        else if (_cachedHint is null)
        {
            _cachedHint = searchHint;
        }

        // 仅当用户输入非空搜索词时才一次性补全全部名称用于名称匹配。
        if (!_allNamesResolved && !string.IsNullOrWhiteSpace(CurrentFilter))
        {
            ResolveAllNames();
            SetOrderedEntries(_entries);
        }

        DrawListBody(id, searchHint);
    }

    protected override void OnBeforeFilter(string filter)
    {
        if (!_allNamesResolved && !string.IsNullOrWhiteSpace(filter))
            ResolveAllNames();
    }

    private void ResolveAllNames()
    {
        for (var i = 0; i < _entries.Length; i++)
            EnsureNameResolved(i);
        _allNamesResolved = true;
    }

    private void EnsureNameResolved(int index)
    {
        if ((uint)index >= (uint)_entries.Length || _nameResolved[index])
            return;
        var entry = _entries[index];
        var name = findName(entry.Id);
        if (!_hasMissingNames && string.IsNullOrWhiteSpace(name))
        {
            _hasMissingNames = true;
            _firstMissingId = entry.Id;
        }
        _entries[index] = entry with { Name = name };
        _nameResolved[index] = true;
    }

    private string? ResolveNameById(uint id)
    {
        var lo = 0;
        var hi = _entries.Length - 1;
        while (lo <= hi)
        {
            var mid = lo + ((hi - lo) >> 1);
            var cur = _entries[mid].Id;
            if (cur == id)
            {
                EnsureNameResolved(mid);
                return _entries[mid].Name;
            }
            if (cur < id)
                lo = mid + 1;
            else
                hi = mid - 1;
        }
        return null;
    }

    protected override bool MatchesQuery(in Entry entry, string query)
        => entry.IdText.Contains(query, StringComparison.OrdinalIgnoreCase)
           || (entry.Name is not null && entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase));

    protected override void DrawRows()
    {
        using var table = ImRaii.Table("##OnlineDataRows", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        var idLabel = showStatuses ? App.Loc("online_data.status_id") : App.Loc("online_data.action_id"); // 状态 ID / 技能 ID
        var nameLabel = showStatuses ? App.Loc("online_data.status_name") : App.Loc("online_data.action_name"); // 状态名称 / 技能名称
        ImGui.TableSetupColumn(idLabel, ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(nameLabel, ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        foreach (ref readonly var row in CurrentRows)
        {
            var displayName = row.Name ?? ResolveNameById(row.Id);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            UiText.Label(row.IdText);
            ImGui.TableNextColumn();
            if (string.IsNullOrWhiteSpace(displayName))
                UiText.Disabled("–");
            else
                UiText.Label(displayName);
        }
    }

    internal readonly record struct Entry(uint Id, string IdText, string? Name);
}
