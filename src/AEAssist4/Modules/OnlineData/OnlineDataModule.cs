using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;
using Dalamud.Utility;

namespace AEAssist4.OnlineData;

// 在线数据中心页面。同步状态取自后台快照，排序、筛选和本地名称只在列表变化时更新。
[Module]
internal sealed class OnlineDataModule(OnlineDataCenter dataCenter, EnemyAoeRecorder recorder, IMemApiData gameData,
    Configuration configuration, IDalamudPluginInterface pluginInterface, IClock clock) : IModule
{
    private const string AeAssistResourcesPageRoot = "https://github.com/AEAssistDev/Resources/blob/main/";
    private readonly OnlineDataListView _aoeActions = new(gameData.GetActionName);
    private readonly OnlineDataListView _tankActions = new(gameData.GetActionName);
    private readonly OnlineDataListView _invincibleStatuses = new(gameData.GetStatusName, showStatuses: true);
    private readonly NoCastingStatusListView _noCastingStatuses = new(gameData.GetStatusName);
    private readonly OnlineDataListView _recordedActions = new(gameData.GetActionName);
    private bool _showTankActions;
    private bool _showNoCastingStatuses;
    private ImmutableHashSet<string>? _shownVfxPaths;
    private string[] _sortedVfxPaths = [];
    private string _vfxFilter = string.Empty;
    private string _appliedVfxFilter = string.Empty;
    private ImmutableHashSet<string>? _filteredVfxSource;
    private string[] _filteredVfxPaths = [];
    private UiToastState _vfxCopyToast;
    private UiToastState _recordingsCopyToast;

    public ModuleInfo Info { get; } = new("online_data", "module.online_data", ModuleOrder.OnlineData);
    // 在线数据中心

    public void DrawContent()
    {
        string[] labels =
        [
            App.Loc("online_data.actions"), // 技能
            App.Loc("online_data.statuses"), // 状态
            App.Loc("online_data.damage_vfx"), // 伤害标记
            App.Loc("online_data.recordings") // 本地记录
        ];
        var activeTab = SegmentedTabs.Draw("##online-data-tabs", labels);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##online-data-page", activeTab);
        switch (activeTab)
        {
            case 0:
                DrawActions();
                break;
            case 1:
                DrawStatuses();
                break;
            case 2:
                DrawDamageVfx();
                break;
            default:
                DrawRecordings();
                break;
        }
    }

    private void DrawActions()
    {
        var aoeLabel = App.Loc("online_data.aoe_actions"); // AoE 技能
        var tankLabel = App.Loc("online_data.tank_death_sentence"); // 坦克死刑
        _showTankActions = DrawSourcePicker("##OnlineActionSource", aoeLabel, tankLabel, _showTankActions);

        if (_showTankActions)
            DrawOnlineList(OnlineDataCenter.TankDeathSentenceFile, dataCenter.TankDeathSentenceSnapshot, _tankActions);
        else
            DrawOnlineList(OnlineDataCenter.AoeActionsFile, dataCenter.AoeActionsSnapshot, _aoeActions);
    }

    private void DrawStatuses()
    {
        var invincible = App.Loc("online_data.invincible_status"); // 无敌状态
        var noCasting = App.Loc("online_data.no_casting_status"); // 停手状态
        _showNoCastingStatuses = DrawSourcePicker("##OnlineStatusSource", invincible, noCasting, _showNoCastingStatuses);

        if (_showNoCastingStatuses)
        {
            var snapshot = dataCenter.NoCastingStatusSnapshot;
            DrawResourceHeader(AeAssistResourcesPageRoot, OnlineDataCenter.NoCastingStatusFile, snapshot);
            if (snapshot.Data is { } table)
                _noCastingStatuses.Draw(OnlineDataCenter.NoCastingStatusFile, table);
        }
        else
            DrawOnlineList(OnlineDataCenter.InvincibleStatusFile, dataCenter.InvincibleStatusSnapshot, _invincibleStatuses);
    }

    private static bool DrawSourcePicker(string id, string first, string second, bool useSecond)
    {
        UiLayout.Width(160, () =>
        {
            UiSelect.Combo(id, useSecond ? second : first, () =>
            {
                if (UiSelect.Selectable(first, !useSecond))
                    useSecond = false;
                if (UiSelect.Selectable(second, useSecond))
                    useSecond = true;
            });
        });
        return useSecond;
    }

    private void DrawOnlineList(string fileName, OnlineResourceSnapshot<ImmutableHashSet<uint>> snapshot, OnlineDataListView list)
    {
        DrawResourceHeader(AeAssistResourcesPageRoot, fileName, snapshot);
        if (snapshot.Data is { } ids)
            list.Draw(fileName, ids);
    }

    private void DrawDamageVfx()
    {
        string[] labels =
        [
            App.Loc("online_data.multi_hit_stack"), // 连续分摊
            App.Loc("online_data.stack"), // 普通分摊
            App.Loc("online_data.spread"), // 分散
            App.Loc("online_data.tank_death_sentence") // 坦克死刑
        ];
        var (fileName, snapshot) = SegmentedTabs.Draw("##online-vfx-tabs", labels) switch
        {
            1 => (OnlineDataCenter.SharedDamageVfxFile, dataCenter.SharedDamageVfxSnapshot),
            2 => (OnlineDataCenter.SpreadDamageVfxFile, dataCenter.SpreadDamageVfxSnapshot),
            3 => (OnlineDataCenter.TankBusterVfxFile, dataCenter.TankBusterVfxSnapshot),
            _ => (OnlineDataCenter.MultiHitSharedVfxFile, dataCenter.MultiHitSharedVfxSnapshot)
        };
        DrawResourceHeader(AeAssistResourcesPageRoot, fileName, snapshot);

        if (!ReferenceEquals(_shownVfxPaths, snapshot.Data))
        {
            _shownVfxPaths = snapshot.Data;
            _sortedVfxPaths = snapshot.Data?.Order(StringComparer.OrdinalIgnoreCase).ToArray() ?? [];
        }

        UiLayout.Divider();
        var nowMs = clock.ElapsedMs;
        if (UiSearchInput.Draw("##OnlineVfxSearch", App.Loc("online_data.search_vfx_hint"), ref _vfxFilter, 128, logicalWidth: 240f)
            || !ReferenceEquals(_filteredVfxSource, snapshot.Data)
            || !string.Equals(_appliedVfxFilter, _vfxFilter, StringComparison.Ordinal))
        {
            _filteredVfxSource = snapshot.Data;
            _appliedVfxFilter = _vfxFilter;
            var query = _vfxFilter.Trim();
            _filteredVfxPaths = query.Length == 0
                ? _sortedVfxPaths
                : [.. _sortedVfxPaths.Where(path => path.Contains(query, StringComparison.OrdinalIgnoreCase))];
        }

        UiLayout.SameLine(() => UiText.Disabled(App.Loc("online_data.entry_count", _filteredVfxPaths.Length, _sortedVfxPaths.Length))); // 显示 {0} / {1} 条

        using (UiLayout.Disabled(_filteredVfxPaths.Length == 0))
        {
            if (ScaledButton.Small(App.Loc("online_data.copy_all_vfx"))) // 复制全部路径
            {
                ImGui.SetClipboardText(string.Join(Environment.NewLine, _filteredVfxPaths));
                _vfxCopyToast.Show(App.Loc("combat.copied_toast"), nowMs); // 已复制
            }
        }
        UiToast.DrawSameLine(ref _vfxCopyToast, nowMs);

        if (_filteredVfxPaths.Length == 0)
        {
            UiText.Disabled(App.Loc("online_data.no_matches")); // 没有匹配的条目
            return;
        }

        using var table = ImRaii.Table("##OnlineVfxRows", 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("online_data.vfx_path"), ImGuiTableColumnFlags.WidthStretch); // VFX 路径
        ImGui.TableSetupColumn(App.Loc("online_data.vfx_actions"), ImGuiTableColumnFlags.WidthFixed); // 操作
        ImGui.TableHeadersRow();

        var copyButtonLabel = $"{App.Loc("online_data.copy")}##vfx-copy"; // 复制
        var copiedToastText = App.Loc("combat.copied_toast"); // 已复制
        var clipper = ImGui.ImGuiListClipper();
        try
        {
            clipper.Begin(_filteredVfxPaths.Length);
            while (clipper.Step())
            {
                for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                {
                    var path = _filteredVfxPaths[i];
                    using var rowScope = ImRaii.PushId(i);
                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    UiText.Label(path);
                    ImGui.TableNextColumn();
                    if (ScaledButton.Small(copyButtonLabel))
                    {
                        ImGui.SetClipboardText(path);
                        _vfxCopyToast.Show(copiedToastText, nowMs);
                    }
                }
            }
        }
        finally
        {
            clipper.Destroy();
        }
    }

    private void DrawResourceHeader<T>(string root, string fileName, OnlineResourceSnapshot<T> snapshot) where T : class
    {
        if (ScaledButton.Small(fileName))
            Util.OpenLink(root + fileName);
        UiTooltip.ForLast(App.Loc("online_data.open_source")); // 在 GitHub 查看数据源

        UiLayout.SameLine(() =>
        {
            using var disabled = UiLayout.Disabled(snapshot.IsRefreshing);
            if (ScaledButton.Small(App.Loc("online_data.refresh_now"))) // 立即刷新
                dataCenter.RefreshNow();
        });

        DrawSyncStatus(snapshot);
        if (snapshot.DownloadedAtUtc is { } downloaded)
            UiText.Disabled(App.Loc("online_data.downloaded_at", FormatTime(downloaded))); // 数据下载于 {0}
        if (snapshot.CheckedAtUtc is { } checkedAt)
            UiText.Disabled(App.Loc("online_data.checked_at", FormatTime(checkedAt))); // 最近检查 {0}
    }

    private void DrawRecordings()
    {
        ConfigCheckbox.Draw(App.Loc("online_data.record_enemy_aoes"), configuration.RecordEnemyAoes, enabled => // 记录敌方AoE
        {
            configuration.RecordEnemyAoes = enabled;
            configuration.Save(pluginInterface);
        });
        UiTooltip.ForLast(App.Loc("online_data.record_hint")); // 记录至少四人小队全员受伤的未收录敌方读条。记录仅保存在本地。
        if (recorder.CaptureFailure is { } failure)
        {
            StatusBadge.Error(App.Loc("online_data.record_unavailable")); // AoE记录不可用
            UiTooltip.ForLast(failure);
        }

        var ids = recorder.Recorded;
        if (ids.Count == 0)
        {
            UiText.Disabled(App.Loc("online_data.no_recordings")); // 暂无本地记录
            return;
        }

        var nowMs = clock.ElapsedMs;
        if (ScaledButton.Small(App.Loc("online_data.copy_recorded_ids"))) // 复制记录 ID（JSON）
        {
            ImGui.SetClipboardText(JsonSerializer.Serialize(ids));
            _recordingsCopyToast.Show(App.Loc("combat.copied_toast"), nowMs); // 已复制
        }
        UiToast.DrawSameLine(ref _recordingsCopyToast, nowMs);

        _recordedActions.Draw("RecordedAoeActions", ids);
    }

    private static void DrawSyncStatus<T>(OnlineResourceSnapshot<T> snapshot) where T : class
    {
        if (snapshot.IsRefreshing)
        {
            StatusBadge.Info(App.Loc("online_data.checking")); // 正在检查更新
        }
        else if (snapshot.Failure is { } failure)
        {
            if (snapshot.Data is null)
                StatusBadge.Error(App.Loc("online_data.failed")); // 同步失败，暂无可用名单
            else
                StatusBadge.Warning(App.Loc("online_data.cached_after_failure")); // 同步失败，正在使用上次有效名单
            UiTooltip.ForLast(failure);
        }
        else if (snapshot.CheckedAtUtc.HasValue)
        {
            StatusBadge.Success(App.Loc("online_data.synced")); // 已同步
        }
        else if (snapshot.Data is not null)
        {
            StatusBadge.Info(App.Loc("online_data.cached")); // 已读取本地缓存
        }
        else
        {
            UiText.Disabled(App.Loc("online_data.waiting")); // 等待首次同步
        }
    }

    private static string FormatTime(DateTimeOffset time) => time.ToLocalTime().ToString("g", CultureInfo.CurrentCulture);

    public void OnSelected() { }
    public void OnDeselected() { }
}
