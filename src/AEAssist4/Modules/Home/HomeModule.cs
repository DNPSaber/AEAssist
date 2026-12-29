using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.OnlineData;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Effects;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.SystemData;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;

namespace AEAssist4.Home;

// 首页：战前就绪检查工作台，聚合当前职业/ACR 快速切换、运行控制、4 项可点击就绪卡片与快捷入口。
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
    private readonly HudEditModeService? _hudEditMode;

    private readonly Card _combatStatusCard;
    private readonly Card _quickActionsCard;

    private uint _cachedPotionId;
    private string? _cachedPotionName;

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
        ILocalization localization,
        HudEditModeService? hudEditMode = null)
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
        _hudEditMode = hudEditMode;

        _combatStatusCard = new Card { Id = "home-combat-status", ContentsAction = DrawCombatStatusContent };
        _quickActionsCard = new Card { Id = "home-quick-actions", ContentsAction = DrawQuickActionsContent };
    }

    public void DrawContent()
    {
        PageScaffold.DrawHeader(App.Loc("home.dashboard_title"), App.Loc("home.dashboard_subtitle")); // 控制面板 / 战前就绪状态与常用快捷操作。

        _combatStatusCard.Label = App.Loc("home.card_combat_status"); // 战斗状态
        _combatStatusCard.Draw();
        UiLayout.Spacer();

        DrawReadinessGrid();
        UiLayout.Spacer();

        _quickActionsCard.Label = App.Loc("home.card_quick_actions"); // 快捷操作
        _quickActionsCard.Draw();
    }

    public void OnSelected() { }
    public void OnDeselected() { }

    private void DrawCombatStatusContent()
    {
        var job = _client.CurrentJob;
        var jobText = job is { } currentJob ? JobLocalization.GetDisplayName(currentJob) : App.Loc("home.job_none"); // 未登录 / 未知
        var acrText = _rotationManager.Snapshot.CurrentRotation?.DisplayName ?? App.Loc("combat.none"); // 无

        MetricGrid.MetricRow(App.Loc("home.job_label"), jobText); // 当前职业：
        UiLayout.SameLine();
        UiLayout.Placeholder(new Vector2(18f * ImGuiHelpers.GlobalScale, 1f));
        UiLayout.SameLine();
        MetricGrid.MetricRow(App.Loc("home.acr_label"), acrText, highlight: _rotationManager.Snapshot.CurrentRotation is not null); // 当前 ACR：

        UiLayout.Spacer();
        RotationPanel.DrawControlBar("home-state-bar", _combatRoutine);

        var acrLabel = App.Loc("home.action_acr_settings"); // 当前 ACR 配置
        SameLineIfFits(IslandButton.Measure(acrLabel, IslandButtonKind.Bordered).X);
        if (IslandButton.Draw("##home-goto-acr", acrLabel, IslandButtonKind.Bordered, UiColors.Accent()))
            _mainWindow.NavigateTo("combat", CombatRoutineModule.TabCurrentAcr);

        if (_hudEditMode is not null)
        {
            var editLabel = _hudEditMode.IsActive ? App.Loc("hud_edit.done") : App.Loc("hud_edit.enter"); // 完成并锁定 / HUD 布局编辑
            SameLineIfFits(IslandButton.Measure(editLabel, IslandButtonKind.Ghost).X);
            if (IslandButton.Draw("##home-hud-edit", editLabel, IslandButtonKind.Ghost, UiColors.Accent()))
                _hudEditMode.Toggle();
        }
    }

    // 2×2 可点击战前就绪检查卡片：点击任意一项直达对应配置或一键修复。
    private void DrawReadinessGrid()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var gap = 10f * scale;
        var availW = MathF.Max(200f * scale, ImGui.GetContentRegionAvail().X);
        var cellW = MathF.Floor((availW - gap) * 0.5f);
        var textWidth = MathF.Max(1f, cellW - 30f * scale);
        var bodySize = ImGui.GetFontSize();

        // 同行卡片按较高的正文和提示对齐，长时间轴名称或穿透提示可以换行。
        float RowHeight(string left, string right, float size) => MathF.Max(
            UiFont.MeasureWrapped(left, size, textWidth).Y,
            UiFont.MeasureWrapped(right, size, textWidth).Y);

        // 第 1 行：爆发药 | 时间轴
        var job = _client.CurrentJob;
        var stat = _potions.StatForJob(job);
        string potionValue;
        Vector4 potionColor;
        if (stat is null)
        {
            potionValue = App.Loc("home.potion_not_applicable"); // 当前职业不适用
            potionColor = UiColors.IslandGrip;
        }
        else if (_potions.ResolveForJob(job) is { } id && id > 0)
        {
            potionValue = ResolvePotionName(id);
            potionColor = UiColors.Success;
        }
        else
        {
            potionValue = App.Loc("home.potion_unset"); // 未配置当前职业爆发药
            potionColor = UiColors.Warning;
        }

        var timelineStatus = _combatRoutine.TimelineStatus;
        var timelineName = timelineStatus.GetDisplayName(_localization.CurrentLanguage) ?? timelineStatus.ActiveName ?? _combatRoutine.ActiveTimelineName;
        var hasTimeline = !string.IsNullOrWhiteSpace(timelineName);
        var timelineValue = hasTimeline ? timelineName! : App.Loc("home.ready_timeline_none"); // 未选择
        var configure = App.Loc("home.ready_click_config"); // 点击配置
        var manage = App.Loc("home.ready_click_manage"); // 点击管理
        var firstRow = (RowHeight(potionValue, timelineValue, bodySize), RowHeight(configure, manage, UiFont.CaptionSize));
        if (DrawReadyCard("##ready-potion", App.Loc("home.ready_potion_title"), potionValue, configure, potionColor, cellW, firstRow)) // 爆发药
            _mainWindow.NavigateTo("actions");

        ImGui.SameLine(0f, gap);
        if (DrawReadyCard(
                "##ready-timeline",
                App.Loc("home.ready_timeline_title"), // 当前时间轴
                timelineValue,
                manage,
                hasTimeline ? UiColors.Success : UiColors.Info,
                cellW,
                firstRow))
        {
            _mainWindow.NavigateTo("combat", CombatRoutineModule.TabOverview);
        }

        UiLayout.Placeholder(new Vector2(1f, gap));

        // 第 2 行：在线数据 | 浮层与 ACR 健康
        var (onlineText, onlineColor) = ResolveOnlineDataSummary();
        var view = App.Loc("home.ready_click_view"); // 点击查看
        var failedCount = CountFailedLoads(_rotationManager.Snapshot.Records);
        var clickthrough = _rotationUiService.Current?.OverlayLayout.Clickthrough == true;
        string healthTitle;
        string healthValue;
        string healthHint;
        Vector4 healthColor;
        if (clickthrough)
        {
            healthTitle = App.Loc("home.ready_overlay_title"); // 浮层状态
            healthValue = App.Loc("combat.overview_clickthrough_active"); // 浮层当前已开启鼠标穿透
            healthHint = App.Loc("home.ready_click_disable_ct"); // 点击关闭穿透
            healthColor = UiColors.Warning;
        }
        else if (failedCount > 0)
        {
            healthTitle = App.Loc("home.ready_acr_title"); // ACR 装载
            healthValue = ResolveAcrHealthText(failedCount, _rotationManager.Snapshot.LoadedRotationCount, failed: true); // {0} 个 ACR 加载失败
            healthHint = view;
            healthColor = UiColors.Error;
        }
        else
        {
            healthTitle = App.Loc("home.ready_acr_title"); // ACR 装载
            healthValue = ResolveAcrHealthText(failedCount, _rotationManager.Snapshot.LoadedRotationCount, failed: false); // 正常（已加载 {0} 个）
            healthHint = manage;
            healthColor = UiColors.Success;
        }

        var secondRow = (RowHeight(onlineText, healthValue, bodySize), RowHeight(view, healthHint, UiFont.CaptionSize));
        if (DrawReadyCard("##ready-online", App.Loc("home.ready_online_title"), onlineText, view, onlineColor, cellW, secondRow)) // 在线数据
            _mainWindow.NavigateTo("system", SystemDataModule.TabOnlineData);

        ImGui.SameLine(0f, gap);
        if (DrawReadyCard("##ready-health", healthTitle, healthValue, healthHint, healthColor, cellW, secondRow))
        {
            if (clickthrough && _rotationUiService.Current is { } ui)
                ui.ApplyOverlayLayout(ui.OverlayLayout with { Clickthrough = false });
            else if (failedCount > 0)
                _mainWindow.NavigateTo("combat", CombatRoutineModule.TabDeveloper);
            else
                _mainWindow.NavigateTo("combat", CombatRoutineModule.TabOverview);
        }
    }

    private static bool DrawReadyCard(string id, string title, string value, string hint, Vector4 statusColor, float width, (float Value, float Hint) row)
    {
        var scale = ImGuiHelpers.GlobalScale;
        var captionSize = UiFont.CaptionSize;
        var height = MathF.Max(74f * scale, row.Value + captionSize + row.Hint + 16f * scale);
        var pressed = ImGui.InvisibleButton(id, new Vector2(width, height));
        if (UiAutomationProbe.Enabled)
            UiAutomationProbe.RecordLastItem(UiWidgetRole.Button, id, valueText: value);
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var hovered = ImGui.IsItemHovered();
        if (hovered)
            UiMouse.Hand();

        var hover = UiAnim.Toggle(ImGui.GetID(id), hovered);
        var drawList = ImGui.GetWindowDrawList();
        var bg = UiColors.Mix(UiColors.SurfaceCard(), UiColors.IslandTileHovered, hover * 0.65f);
        var border = UiColors.Mix(UiColors.IslandBorder, statusColor, hover * 0.6f);
        drawList.AddRectFilled(min, max, ImGui.GetColorU32(bg), 12f * scale);
        drawList.AddRect(min, max, ImGui.GetColorU32(border), 12f * scale, ImDrawFlags.None, MathF.Max(1f, scale));

        // 左侧状态色条。
        drawList.AddRectFilled(
            new Vector2(min.X + 10f * scale, min.Y + 14f * scale),
            new Vector2(min.X + 13f * scale, max.Y - 14f * scale),
            ImGui.GetColorU32(statusColor),
            1.5f * scale);

        var textX = min.X + 22f * scale;
        var valueY = min.Y + (height - row.Value + captionSize - row.Hint) * 0.5f;
        var lineGap = 2f * scale;
        using (new ClipRectScope(drawList, min + new Vector2(16f * scale, 0f), max - new Vector2(8f * scale, 0f), true))
        {
            UiFont.DrawScaled(drawList, new Vector2(textX, valueY - captionSize - lineGap), ImGui.GetColorU32(UiColors.IslandGrip), title, captionSize);
            UiFont.DrawWrapped(drawList, new Vector2(textX, valueY), ImGui.GetColorU32(UiColors.TextPrimary), value, ImGui.GetFontSize(), width - 30f * scale);
            UiFont.DrawWrapped(drawList, new Vector2(textX, valueY + row.Value + lineGap), ImGui.GetColorU32(UiColors.Mix(UiColors.IslandGrip, statusColor, 0.3f + 0.5f * hover)), hint, captionSize, width - 30f * scale);
        }

        return pressed;
    }

    private void DrawQuickActionsContent()
    {
        var first = true;
        var ui = _rotationUiService.Current;
        if (ui is not null && ui.OverlayLayout.Panes.Count > 0)
        {
            var anyVisible = AnyOverlayPaneVisible(ui.OverlayLayout);
            if (QuickAction(anyVisible ? App.Loc("home.action_hide_overlays") : App.Loc("home.action_show_overlays"))) // 隐藏浮层 / 显示浮层
                ui.ApplyOverlayLayout(SetAllOverlayPanesVisible(ui.OverlayLayout, !anyVisible));
        }

        if (QuickAction(App.Loc("home.action_open_interface"))) // 界面与 HUD
            _mainWindow.NavigateTo("interface", 0);

        if (QuickAction(App.Loc("home.action_open_settings"))) // 系统与排障
            _mainWindow.NavigateTo("system", SystemDataModule.TabSystem);

        var peersEnabled = _configuration.WaymarkPeerDiscovery?.Enabled ?? false;
        var peerLabel = peersEnabled
            ? App.Loc("home.action_query_waymark_peers") // 查询同队AE用户
            : App.Loc("home.action_enable_waymark_peers"); // 开启同队查询
        if (QuickAction(peerLabel))
        {
            if (peersEnabled)
                _waymarkPeers.StartQuery();
            else
                _mainWindow.NavigateTo("system", SystemDataModule.TabSystem);
        }

        bool QuickAction(string label)
        {
            if (!first)
                SameLineIfFits(ImGui.CalcTextSize(label, true).X + ImGui.GetStyle().FramePadding.X * 2f);
            first = false;
            return ScaledButton.Draw(label);
        }
    }

    private static void SameLineIfFits(float width)
    {
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        if (ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= right)
            UiLayout.SameLine();
    }

    private string ResolvePotionName(uint itemId)
    {
        var lang = _localization.CurrentLanguage;
        if (!string.Equals(_cachedPotionLang, lang, StringComparison.Ordinal))
        {
            _cachedPotionLang = lang;
            _cachedPotionId = 0;
            _cachedPotionName = null;
        }

        if (_cachedPotionId == itemId && !string.IsNullOrEmpty(_cachedPotionName))
            return _cachedPotionName;

        // O(1) 单行查表替代全量扫描 4 万+ 行 Item 表。
        var name = _data.TryGetPotionItem(itemId)?.Name;
        if (string.IsNullOrWhiteSpace(name))
            name = _data.GetItemName(itemId);
        if (!string.IsNullOrWhiteSpace(name))
        {
            _cachedPotionId = itemId;
            _cachedPotionName = name;
            return _cachedPotionName;
        }

        return $"#{itemId}";
    }

    private string ResolveAcrHealthText(int failedCount, int loadedCount, bool failed)
    {
        var lang = _localization.CurrentLanguage;
        if (_cachedHealthFailed == failed
            && _cachedHealthFailedCount == failedCount
            && _cachedHealthLoadedCount == loadedCount
            && string.Equals(_cachedHealthLang, lang, StringComparison.Ordinal)
            && _cachedHealthText is not null)
        {
            return _cachedHealthText;
        }

        _cachedHealthFailed = failed;
        _cachedHealthFailedCount = failedCount;
        _cachedHealthLoadedCount = loadedCount;
        _cachedHealthLang = lang;
        _cachedHealthText = failed
            ? App.Loc("home.acr_load_failed_count", failedCount) // {0} 个 ACR 加载失败
            : App.Loc("home.acr_health_ok", loadedCount); // 正常（已加载 {0} 个）
        return _cachedHealthText;
    }

    private string? _cachedPotionLang;
    private bool _cachedHealthFailed;
    private int _cachedHealthFailedCount = -1;
    private int _cachedHealthLoadedCount = -1;
    private string? _cachedHealthLang;
    private string? _cachedHealthText;

    private (string Text, Vector4 Color) ResolveOnlineDataSummary()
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
            return (App.Loc("online_data.checking"), UiColors.Info); // 正在检查更新
        if (anyHardFailure)
            return (App.Loc("online_data.failed"), UiColors.Error); // 同步失败，暂无可用名单
        if (anyFailure)
            return (App.Loc("online_data.cached_after_failure"), UiColors.Warning); // 同步失败，正在使用上次有效名单
        if (anyChecked)
            return (App.Loc("online_data.synced"), UiColors.Success); // 已同步
        if (anyData)
            return (App.Loc("online_data.cached"), UiColors.Info); // 已读取本地缓存
        return (App.Loc("online_data.waiting"), UiColors.Info); // 等待首次同步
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
