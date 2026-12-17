using System.Globalization;
using AEAssist4.Framework.OnlineData;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.OnlineData;

// 停手状态规则列表视图：在在线数据中心展示状态 ID、本地化名称与停手时机，仅在规则表、筛选或语言变化时重建行缓冲。
internal sealed class NoCastingStatusListView(Func<uint, string?> findName)
{
    private const int PageSize = 12;
    private NoCastingStatusTable? _displayedTable;
    private string? _cachedFullTemplate;
    private string? _cachedOnExpireTemplate;
    private Entry[] _orderedEntries = [];
    private Entry[] _filteredEntries = [];
    private Row[] _rows = [];
    private string _filter = string.Empty;
    private int _page;

    private int PageCount => (_filteredEntries.Length + PageSize - 1) / PageSize;

    public void Draw(string id, NoCastingStatusTable table)
    {
        using var scope = ImRaii.PushId(id);
        var fullTemplate = App.Loc("online_data.stop_mode_full"); // 全程停手
        var onExpireTemplate = App.Loc("online_data.stop_mode_on_expire"); // 结束前 {0} 秒

        if (!ReferenceEquals(_displayedTable, table)
            || !ReferenceEquals(_cachedFullTemplate, fullTemplate)
            || !ReferenceEquals(_cachedOnExpireTemplate, onExpireTemplate))
        {
            _displayedTable = table;
            _cachedFullTemplate = fullTemplate;
            _cachedOnExpireTemplate = onExpireTemplate;

            var orderedRules = table.Rules.Values.OrderBy(static rule => rule.StatusId).ToArray();
            var entries = new Entry[orderedRules.Length];
            for (var i = 0; i < orderedRules.Length; i++)
            {
                var rule = orderedRules[i];
                var modeLabel = rule.Mode == NoCastingStopMode.FullDuration
                    ? fullTemplate
                    : App.Loc("online_data.stop_mode_on_expire", FormatSeconds(rule.EffectiveLeadMs));
                entries[i] = new Entry(
                    rule.StatusId.ToString(CultureInfo.InvariantCulture),
                    findName(rule.StatusId),
                    modeLabel);
            }
            _orderedEntries = entries;
            ApplyFilter(_page);
        }

        UiLayout.Divider();
        var searchHint = App.Loc("online_data.search_status_hint"); // 搜索状态名称或 ID…
        if (UiSearchInput.Draw("##OnlineDataSearch", searchHint, ref _filter, 128, logicalWidth: 240f))
            ApplyFilter(0);

        UiLayout.SameLine(() => UiText.Disabled(App.Loc("online_data.entry_count", _filteredEntries.Length, _orderedEntries.Length))); // 显示 {0} / {1} 条

        if (_filteredEntries.Length == 0)
        {
            UiText.Disabled(App.Loc("online_data.no_matches")); // 没有匹配的条目
            return;
        }

        if (PageCount > 1)
            DrawPagination();

        DrawRows();
    }

    private void DrawPagination()
    {
        using (UiLayout.Disabled(_page == 0))
        {
            if (ScaledButton.Small(App.Loc("online_data.previous_page"))) // 上一页
                SelectPage(_page - 1);
        }
        UiLayout.SameLine(() => UiText.Disabled(App.Loc("online_data.page", _page + 1, PageCount))); // 第 {0} / {1} 页
        UiLayout.SameLine(() =>
        {
            using var disabled = UiLayout.Disabled(_page + 1 >= PageCount);
            if (ScaledButton.Small(App.Loc("online_data.next_page"))) // 下一页
                SelectPage(_page + 1);
        });
    }

    private void DrawRows()
    {
        using var table = ImRaii.Table("##NoCastingStatusRows", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("online_data.status_id"), ImGuiTableColumnFlags.WidthFixed); // 状态 ID
        ImGui.TableSetupColumn(App.Loc("online_data.status_name"), ImGuiTableColumnFlags.WidthStretch); // 状态名称
        ImGui.TableSetupColumn(App.Loc("online_data.stop_mode"), ImGuiTableColumnFlags.WidthFixed); // 停手时机
        ImGui.TableHeadersRow();
        foreach (var row in _rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            UiText.Label(row.Id);
            ImGui.TableNextColumn();
            if (string.IsNullOrWhiteSpace(row.Name))
                UiText.Disabled("–");
            else
                UiText.Label(row.Name);
            ImGui.TableNextColumn();
            UiText.Label(row.StopMode);
        }
    }

    private void ApplyFilter(int page)
    {
        var query = _filter.Trim();
        _filteredEntries = query.Length == 0
            ? _orderedEntries
            : [.. _orderedEntries.Where(entry =>
                entry.IdText.Contains(query, StringComparison.OrdinalIgnoreCase)
                || (entry.Name is not null && entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
                || entry.StopMode.Contains(query, StringComparison.OrdinalIgnoreCase))];
        SelectPage(page);
    }

    private void SelectPage(int page)
    {
        _page = Math.Clamp(page, 0, Math.Max(PageCount - 1, 0));
        var start = _page * PageSize;
        var count = Math.Min(PageSize, _filteredEntries.Length - start);
        _rows = new Row[count];
        for (var i = 0; i < count; i++)
        {
            var entry = _filteredEntries[start + i];
            _rows[i] = new Row(entry.IdText, entry.Name, entry.StopMode);
        }
    }

    private static string FormatSeconds(int ms) => (ms / 1000d).ToString("0.##", CultureInfo.InvariantCulture);

    private readonly record struct Entry(string IdText, string? Name, string StopMode);
    private readonly record struct Row(string Id, string? Name, string StopMode);
}
