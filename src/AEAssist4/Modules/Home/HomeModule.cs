using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using Dalamud.Bindings.ImGui;

namespace AEAssist4.Home;

// 首页显示战斗状态、快捷操作和系统健康。
[Module]
internal sealed class HomeModule : IModule
{
    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationManager _rotationManager;
    private readonly IMemApiClient _client;
    private readonly IMemApiData _data;
    private readonly IPotionItemResolver _potions;
    private readonly OnlineDataCenter _onlineData;
    private readonly IRotationUiService _rotationUiService;
    private readonly MainWindow _mainWindow;
    private readonly Configuration _configuration;
    private readonly WaymarkPeerDiscoveryService _waymarkPeers;
    private readonly ILocalization _localization;

    private readonly Card _combatStatusCard;
    private readonly Card _quickActionsCard;
    private readonly Card _systemHealthCard;

    private uint _cachedPotionId;
    private string? _cachedPotionName;

    private string? _cachedLabelLang;
    private string _hubOpenLabel = string.Empty;
    private string _hubCloseLabel = string.Empty;
    private string _overlayShowLabel = string.Empty;
    private string _overlayHideLabel = string.Empty;
    private string _settingsOpenLabel = string.Empty;
    private string _settingsCloseLabel = string.Empty;
    private string _peerQueryLabel = string.Empty;

    private string? _cachedHealthLang;
    private int _cachedLoadedRotationCount = -1;
    private string _cachedHealthOkText = string.Empty;
    private int _cachedFailedLoadCount = -1;
    private string _cachedHealthFailedText = string.Empty;

    public ModuleInfo Info { get; } = new("home", "module.home", ModuleOrder.Home, "");

    public HomeModule(
        ICombatRoutineService combatRoutine,
        RotationManager rotationManager,
        IMemApiClient client,
        IMemApiData data,
        IPotionItemResolver potions,
        OnlineDataCenter onlineData,
        IRotationUiService rotationUiService,
        MainWindow mainWindow,
        Configuration configuration,
        WaymarkPeerDiscoveryService waymarkPeers,
        ILocalization localization)
    {
        _combatRoutine = combatRoutine;
        _rotationManager = rotationManager;
        _client = client;
        _data = data;
        _potions = potions;
        _onlineData = onlineData;
        _rotationUiService = rotationUiService;
        _mainWindow = mainWindow;
        _configuration = configuration;
        _waymarkPeers = waymarkPeers;
        _localization = localization;

        _combatStatusCard = new Card { Id = "home-combat-status", ContentsAction = DrawCombatStatusContent };
        _quickActionsCard = new Card { Id = "home-quick-actions", ContentsAction = DrawQuickActionsContent };
        _systemHealthCard = new Card { Id = "home-system-health", ContentsAction = DrawSystemHealthContent };
    }

    public void DrawContent()
    {
        UiSectionHeader.Draw(App.Loc("home.dashboard_title")); // 控制面板

        _combatStatusCard.Label = App.Loc("home.card_combat_status"); // 战斗状态
        _combatStatusCard.Draw();
        UiLayout.Spacer();
        _quickActionsCard.Label = App.Loc("home.card_quick_actions"); // 快捷操作
        _quickActionsCard.Draw();
        UiLayout.Spacer();
        _systemHealthCard.Label = App.Loc("home.card_system_health"); // 系统健康
        _systemHealthCard.Draw();
    }

    public void OnSelected() { }
    public void OnDeselected() { }

    private void DrawCombatStatusContent()
    {
        var job = _client.CurrentJob;
        var jobText = job is { } currentJob ? JobLocalization.GetDisplayName(currentJob) : App.Loc("home.job_none"); // 未登录 / 未知
        var acrText = _rotationManager.Snapshot.CurrentRotation?.DisplayName ?? App.Loc("combat.none"); // 无

        MetricGrid.MetricRow(App.Loc("home.job_label"), jobText); // 当前职业：
        MetricGrid.MetricRow(App.Loc("home.acr_label"), acrText, highlight: _rotationManager.Snapshot.CurrentRotation is not null); // 当前 ACR：

        UiLayout.Spacer();

        RotationPanel.DrawControlBar("home-state-bar", _combatRoutine);

        UiLayout.Spacer();
        DrawPotionIndicator(job);
    }

    private void DrawPotionIndicator(AEAssist4.CombatRoutine.Contracts.JobId? job)
    {
        var stat = _potions.StatForJob(job);
        if (stat is null)
        {
            MetricGrid.MetricRow(App.Loc("home.potion_label"), App.Loc("home.potion_not_applicable")); // 当前职业不适用
            return;
        }

        var potionId = _potions.ResolveForJob(job);
        if (potionId is { } id && id > 0)
        {
            MetricGrid.MetricRow(App.Loc("home.potion_label"), ResolvePotionName(id), highlight: true); // 爆发药：
            return;
        }

        UiText.Disabled(App.Loc("home.potion_label")); // 爆发药：
        UiLayout.SameLine();
        StatusBadge.Warning(App.Loc("home.potion_unset")); // 未配置当前职业爆发药
    }

    private string ResolvePotionName(uint itemId)
    {
        if (_cachedPotionId == itemId && !string.IsNullOrEmpty(_cachedPotionName))
            return _cachedPotionName;

        var items = _data.GetPotionItems();
        for (var i = 0; i < items.Count; i++)
        {
            if (items[i].ItemId == itemId && !string.IsNullOrWhiteSpace(items[i].Name))
            {
                _cachedPotionId = itemId;
                _cachedPotionName = items[i].Name;
                return _cachedPotionName;
            }
        }

        return $"#{itemId}";
    }

    private void EnsureCachedLabels()
    {
        var lang = _localization.CurrentLanguage;
        if (string.Equals(_cachedLabelLang, lang, StringComparison.Ordinal))
            return;

        _cachedLabelLang = lang;
        _hubOpenLabel = $"{App.Loc("home.action_open_hub")}##home-toggle-hub"; // 打开 ACR 总览
        _hubCloseLabel = $"{App.Loc("home.action_close_hub")}##home-toggle-hub"; // 关闭 ACR 总览
        _overlayShowLabel = $"{App.Loc("home.action_show_overlays")}##home-toggle-overlays"; // 显示浮层
        _overlayHideLabel = $"{App.Loc("home.action_hide_overlays")}##home-toggle-overlays"; // 隐藏浮层
        _settingsOpenLabel = $"{App.Loc("home.action_open_settings")}##home-open-settings"; // 打开宿主设置
        _settingsCloseLabel = $"{App.Loc("home.action_close_settings")}##home-open-settings"; // 关闭宿主设置
        _peerQueryLabel = $"{App.Loc("home.action_query_waymark_peers")}##home-query-waymark-peers"; // 查询同队AE用户
    }

    private void DrawQuickActionsContent()
    {
        EnsureCachedLabels();

        var ui = _rotationUiService.Current;
        var hubOpen = ui?.OverlayLayout.HubOpen ?? false;

        using (UiLayout.Disabled(ui is null))
        {
            if (ScaledButton.Draw(hubOpen ? _hubCloseLabel : _hubOpenLabel) && ui is not null)
                ui.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(ui.OverlayLayout, !hubOpen));
        }

        if (ui is not null && ui.OverlayLayout.Panes.Count > 0)
        {
            UiLayout.SameLine();
            var anyVisible = AnyOverlayPaneVisible(ui.OverlayLayout);
            if (ScaledButton.Draw(anyVisible ? _overlayHideLabel : _overlayShowLabel))
                ui.ApplyOverlayLayout(SetAllOverlayPanesVisible(ui.OverlayLayout, !anyVisible));
        }

        UiLayout.SameLine();
        if (ScaledButton.Draw(_mainWindow.SettingsShowing ? _settingsCloseLabel : _settingsOpenLabel))
            _mainWindow.ToggleSettings();

        var peerText = App.Loc("home.action_query_waymark_peers"); // 查询同队AE用户
        var peerBtnWidth = ImGui.CalcTextSize(peerText).X + ImGui.GetStyle().FramePadding.X * 2f;
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + peerBtnWidth <= ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X)
            UiLayout.SameLine();

        var peersEnabled = _configuration.WaymarkPeerDiscovery?.Enabled ?? false;
        using (UiLayout.Disabled(!peersEnabled))
        {
            if (ScaledButton.Draw(_peerQueryLabel) && peersEnabled)
                _waymarkPeers.StartQuery();
        }
    }

    private void DrawSystemHealthContent()
    {
        UiText.Disabled(App.Loc("home.online_data_label")); // 在线数据：
        UiLayout.SameLine();
        DrawOnlineDataBadge();

        var lang = _localization.CurrentLanguage;
        if (!string.Equals(_cachedHealthLang, lang, StringComparison.Ordinal))
        {
            _cachedHealthLang = lang;
            _cachedLoadedRotationCount = -1;
            _cachedFailedLoadCount = -1;
        }

        var snapshot = _rotationManager.Snapshot;
        var failedCount = CountFailedLoads(snapshot.Records);
        if (failedCount > 0)
        {
            if (_cachedFailedLoadCount != failedCount)
            {
                _cachedFailedLoadCount = failedCount;
                _cachedHealthFailedText = App.Loc("home.acr_load_failed_count", failedCount); // {0} 个 ACR 加载失败
            }

            UiText.Disabled(App.Loc("home.acr_health_label")); // ACR 装载：
            UiLayout.SameLine();
            StatusBadge.Warning(_cachedHealthFailedText);
        }
        else
        {
            var loadedCount = snapshot.LoadedRotationCount;
            if (_cachedLoadedRotationCount != loadedCount)
            {
                _cachedLoadedRotationCount = loadedCount;
                _cachedHealthOkText = App.Loc("home.acr_health_ok", loadedCount); // 正常（已加载 {0} 个）
            }

            MetricGrid.MetricRow(
                App.Loc("home.acr_health_label"), // ACR 装载：
                _cachedHealthOkText);
        }

        if (_rotationUiService.Current is { } currentUi && currentUi.OverlayLayout.Clickthrough)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("combat.overview_clickthrough_active")); // 浮层当前已开启鼠标穿透
        }
    }

    private void DrawOnlineDataBadge()
    {
        var anyRefreshing = false;
        var anyHardFailure = false;
        var anyFailure = false;
        var anyChecked = false;
        var anyData = false;

        ObserveSnapshot(_onlineData.AoeActionsSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.TankDeathSentenceSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.InvincibleStatusSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.NoCastingStatusSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.MultiHitSharedVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.SharedDamageVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.SpreadDamageVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);
        ObserveSnapshot(_onlineData.TankBusterVfxSnapshot, ref anyRefreshing, ref anyHardFailure, ref anyFailure, ref anyChecked, ref anyData);

        if (anyRefreshing)
        {
            StatusBadge.Info(App.Loc("online_data.checking")); // 正在检查更新
            return;
        }

        if (anyHardFailure)
        {
            StatusBadge.Error(App.Loc("online_data.failed")); // 同步失败，暂无可用名单
            return;
        }

        if (anyFailure)
        {
            StatusBadge.Warning(App.Loc("online_data.cached_after_failure")); // 同步失败，正在使用上次有效名单
            return;
        }

        if (anyChecked)
        {
            StatusBadge.Success(App.Loc("online_data.synced")); // 已同步
            return;
        }

        if (anyData)
        {
            StatusBadge.Info(App.Loc("online_data.cached")); // 已读取本地缓存
            return;
        }

        StatusBadge.Info(App.Loc("online_data.waiting")); // 等待首次同步
    }

    private static void ObserveSnapshot<T>(
        OnlineResourceSnapshot<T> snapshot,
        ref bool anyRefreshing,
        ref bool anyHardFailure,
        ref bool anyFailure,
        ref bool anyChecked,
        ref bool anyData)
        where T : class
    {
        if (snapshot.IsRefreshing)
            anyRefreshing = true;
        if (snapshot.Failure is not null)
        {
            anyFailure = true;
            if (snapshot.Data is null)
                anyHardFailure = true;
        }
        if (snapshot.CheckedAtUtc.HasValue)
            anyChecked = true;
        if (snapshot.Data is not null)
            anyData = true;
    }

    private static int CountFailedLoads(IReadOnlyList<RotationLoadRecord> records)
    {
        var count = 0;
        for (var i = 0; i < records.Count; i++)
        {
            if (records[i].State == RotationLoadState.Failed)
                count++;
        }
        return count;
    }

    private static bool AnyOverlayPaneVisible(OverlayLayout layout)
    {
        for (var i = 0; i < layout.Panes.Count; i++)
        {
            if (layout.Panes[i].Visible)
                return true;
        }
        return false;
    }

    private static OverlayLayout SetAllOverlayPanesVisible(OverlayLayout layout, bool visible)
    {
        var updated = layout;
        for (var i = 0; i < layout.Panes.Count; i++)
            updated = OverlayLayoutEdit.Update(updated, layout.Panes[i].PaneKey, p => p with { Visible = visible });
        return updated;
    }
}
