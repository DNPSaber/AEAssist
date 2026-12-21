using System.Globalization;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.OnlineData;

/// <summary>每份名单持有自己的搜索和翻页状态，只有快照、筛选或页码变化时才更新本地名称。</summary>
internal sealed class OnlineDataListView(Func<uint, string?> findName, bool showStatuses = false)
    : PagedDataListView<OnlineDataListView.Entry>
{
    private IReadOnlySet<uint>? _displayedData;

    public void Draw(string id, IReadOnlySet<uint> ids)
    {
        if (!ReferenceEquals(_displayedData, ids))
        {
            _displayedData = ids;
            var orderedIds = ids.Order().ToArray();
            var entries = new Entry[orderedIds.Length];
            for (var i = 0; i < orderedIds.Length; i++)
            {
                var entryId = orderedIds[i];
                entries[i] = new Entry(entryId.ToString(CultureInfo.InvariantCulture), findName(entryId));
            }
            SetOrderedEntries(entries);
        }

        var searchHint = showStatuses
            ? App.Loc("online_data.search_status_hint") // 搜索状态名称或 ID
            : App.Loc("online_data.search_action_hint"); // 搜索技能名称或 ID
        DrawListBody(id, searchHint);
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
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            UiText.Label(row.IdText);
            ImGui.TableNextColumn();
            if (string.IsNullOrWhiteSpace(row.Name))
                UiText.Disabled("–");
            else
                UiText.Label(row.Name);
        }
    }

    internal readonly record struct Entry(string IdText, string? Name);
}
