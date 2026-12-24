using System.Globalization;
using AEAssist4.Framework.OnlineData;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;

namespace AEAssist4.OnlineData;

/// <summary>停手状态规则列表视图：在在线数据中心展示状态 ID、本地化名称与停手时机，仅在规则表、筛选或语言变化时重建行缓冲。</summary>
internal sealed class NoCastingStatusListView(Func<uint, string?> findName)
    : PagedDataListView<NoCastingStatusListView.Entry>
{
    private NoCastingStatusTable? _displayedTable;
    private string? _cachedFullTemplate;
    private string? _cachedOnExpireTemplate;
    private string? _cachedConditionalTemplate;
    private string? _cachedHoldMovementTemplate;

    public void Draw(string id, NoCastingStatusTable table)
    {
        var fullTemplate = App.Loc("online_data.stop_mode_full"); // 全程停手
        var onExpireTemplate = App.Loc("online_data.stop_mode_on_expire"); // 结束前 {0} 秒
        var conditionalTemplate = App.Loc("online_data.stop_mode_conditional"); // 条件停手
        var holdMovementTemplate = App.Loc("online_data.stop_mode_hold_movement"); // 移动保护

        if (!ReferenceEquals(_displayedTable, table)
            || !string.Equals(_cachedFullTemplate, fullTemplate, StringComparison.Ordinal)
            || !string.Equals(_cachedOnExpireTemplate, onExpireTemplate, StringComparison.Ordinal)
            || !string.Equals(_cachedConditionalTemplate, conditionalTemplate, StringComparison.Ordinal)
            || !string.Equals(_cachedHoldMovementTemplate, holdMovementTemplate, StringComparison.Ordinal))
        {
            _displayedTable = table;
            _cachedFullTemplate = fullTemplate;
            _cachedOnExpireTemplate = onExpireTemplate;
            _cachedConditionalTemplate = conditionalTemplate;
            _cachedHoldMovementTemplate = holdMovementTemplate;

            var allIds = new HashSet<uint>(table.Rules.Keys);
            allIds.UnionWith(table.HoldMovementStatusIds);
            var orderedIds = allIds.OrderBy(static statusId => statusId).ToArray();
            var entries = new Entry[orderedIds.Length];
            for (var i = 0; i < orderedIds.Length; i++)
            {
                var statusId = orderedIds[i];
                string modeLabel;
                if (table.TryGetRule(statusId, out var rule))
                {
                    modeLabel = rule.HasHazard
                        ? conditionalTemplate
                        : rule.Mode == NoCastingStopMode.FullDuration
                            ? fullTemplate
                            : App.Loc("online_data.stop_mode_on_expire", FormatSeconds(rule.EffectiveLeadMs)); // 结束前 {0} 秒
                    if (rule.HoldMovement)
                        modeLabel = $"{modeLabel} · {holdMovementTemplate}";
                }
                else
                {
                    modeLabel = holdMovementTemplate;
                }
                entries[i] = new Entry(
                    statusId.ToString(CultureInfo.InvariantCulture),
                    findName(statusId),
                    modeLabel);
            }
            SetOrderedEntries(entries);
        }

        DrawListBody(id, App.Loc("online_data.search_status_hint")); // 搜索状态名称或 ID…
    }

    protected override bool MatchesQuery(in Entry entry, string query)
        => entry.IdText.Contains(query, StringComparison.OrdinalIgnoreCase)
           || (entry.Name is not null && entry.Name.Contains(query, StringComparison.OrdinalIgnoreCase))
           || entry.StopMode.Contains(query, StringComparison.OrdinalIgnoreCase);

    protected override void DrawRows()
    {
        using var table = ImRaii.Table("##NoCastingStatusRows", 3, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("online_data.status_id"), ImGuiTableColumnFlags.WidthFixed); // 状态 ID
        ImGui.TableSetupColumn(App.Loc("online_data.status_name"), ImGuiTableColumnFlags.WidthStretch); // 状态名称
        ImGui.TableSetupColumn(App.Loc("online_data.stop_mode"), ImGuiTableColumnFlags.WidthFixed); // 停手时机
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
            ImGui.TableNextColumn();
            UiText.Label(row.StopMode);
        }
    }

    private static string FormatSeconds(int ms) => (ms / 1000d).ToString("0.##", CultureInfo.InvariantCulture);

    internal readonly record struct Entry(string IdText, string? Name, string StopMode);
}
