using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Repository;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Plugin;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// CombatRoutine 主面板：顶部状态与浮窗快捷发射器 + 单层 4 页签（概览与时间轴 / 时间轴仓库 / ACR 仓库 / 开发者）。
/// </summary>
internal sealed partial class RotationPanel
{
    private const float LauncherPillHeight = 24f;
    private const float LauncherPillPadding = 10f;

    internal static readonly System.Collections.Immutable.ImmutableArray<string> MainTabKeys =
    [
        "combat.tab_overview",     // 概览与时间轴
        "combat.tab_current_acr",  // 当前 ACR
        "combat.tab_repositories", // 仓库管理
        "combat.tab_dev",          // 开发者
    ];

    private static readonly CombatDutyMode[] DutyModes = [CombatDutyMode.Auto, CombatDutyMode.Casual, CombatDutyMode.HighEnd];

    private readonly ICombatRoutineService _combatRoutine;
    private readonly RotationManager _rotationManager;
    private readonly IBindingDispatcher _bindingDispatcher;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly HotkeyCapture _hotkeyCapture;
    private readonly IMemApiIcon _icons;
    private readonly AcrRepositoryService? _repositoryService;
    private readonly TimelineRepositoryService? _timelineRepositoryService;
    private readonly IRotationUiService? _uiService;
    private readonly IClock? _clock;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly StudioToolsService? _studioTools;
    private readonly HudEditModeService? _hudEditMode;
    private readonly SettingsDrawer _embeddedDrawer;
    private string _acrSearchQuery = string.Empty;
    private bool _acrOnlyModified;
    private int _repoSubTab;
    private readonly string[] _repoSubTabLabels = new string[2];
    private UiToastState _recapCopyToast;
    private IReadOnlyList<TimelineOptionDefinition>? _cachedTimelineOptions;
    private string[] _cachedOptionControlIds = [];
    private string[][] _cachedOptionItemIds = [];
    private string _reloadFolderName;
    private string? _studioLaunchError;
    private readonly Action _drawDutyModeOptions;
    private readonly Action _drawCurrentPartyPositionOptions;
    private readonly Action _drawCurrentJobPrefPositionOptions;
    private readonly Action _drawAllJobPartyPositions;
    private readonly ILocalization? _localization;
    private JobId? _acrPreferenceJob;

    private static readonly JobId[] AcrPreferenceJobs = [.. JobCatalog.All.Select(static job => job.Job)];
    private static readonly JobId[] BaseClassPreferenceJobs = [.. Enum.GetValues<JobId>().Where(JobBaseClassFacts.IsBaseClass)];

    public RotationPanel(ICombatRoutineService combatRoutine, RotationManager rotationManager,
        IBindingDispatcher bindingDispatcher, Configuration configuration,
        IDalamudPluginInterface pluginInterface, HotkeyCapture hotkeyCapture, IMemApiIcon icons,
        AcrRepositoryService? repositoryService = null, IRotationUiService? uiService = null,
        IClock? clock = null, RuntimePathLayout? pathLayout = null,
        TimelineRepositoryService? timelineRepositoryService = null,
        ILocalization? localization = null,
        StudioToolsService? studioTools = null,
        HudEditModeService? hudEditMode = null)
    {
        _combatRoutine = combatRoutine;
        _rotationManager = rotationManager;
        _bindingDispatcher = bindingDispatcher;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _hotkeyCapture = hotkeyCapture;
        _icons = icons;
        _repositoryService = repositoryService;
        _timelineRepositoryService = timelineRepositoryService;
        _uiService = uiService;
        _clock = clock;
        _pathLayout = pathLayout;
        _studioTools = studioTools;
        _hudEditMode = hudEditMode;
        _embeddedDrawer = new SettingsDrawer(
            bindingDispatcher,
            clock,
            () => _uiService?.Current?.OverlayLayout ?? new OverlayLayout(
                OverlayLayoutLimits.SchemaVersion,
                default,
                0,
                [],
                OverlayLayoutLimits.DefaultAccentColor(),
                false),
            mutated => _uiService?.Current?.ApplyOverlayLayout(mutated) ?? false);
        _reloadFolderName = configuration.CombatRoutine.LastReloadFolder;
        _drawDutyModeOptions = DrawDutyModeOptions;
        _drawCurrentPartyPositionOptions = DrawCurrentPartyPositionOptions;
        _drawCurrentJobPrefPositionOptions = DrawCurrentJobPrefPositionOptions;
        _drawAllJobPartyPositions = DrawAllJobPartyPositions;
        _localization = localization;
    }

    private string? CurrentUiLanguage =>
        _localization?.CurrentLanguage
        ?? App.GetService<ILocalization>()?.CurrentLanguage
        ?? _configuration.UiLanguage;

    private long NowMs() => _clock?.ElapsedMs ?? (_combatRoutine?.Snapshot.LastFrame.Header.SampledAtMs ?? 0L);

    // ════════════════════════════════════════════════════════════
    //  顶部状态与快捷发射器卡片
    // ════════════════════════════════════════════════════════════

    public void DrawHeaderCard()
    {
        var snapshot = _rotationManager.Snapshot;
        var current = snapshot.CurrentRotation;
        // 始终为外层滚动条留宽，避免换行改变卡片高度后反复触发滚动条显隐。
        var reserve = ImGuiP.GetCurrentWindow().ScrollbarY ? 0f : ImGui.GetStyle().ScrollbarSize;

        new Card
        {
            Id = "combat-header-card",
            ContentsAction = () =>
            {
                var right = ImGui.GetWindowPos().X + ImGui.GetContentRegionMax().X - reserve;
                DrawControlBar("combat-state-bar", _combatRoutine);
                DrawRotationSelector(snapshot, right);

                if (_combatRoutine.NoCastingStatusId is { } statusId)
                    StatusBadge.Warning(App.Loc("combat.no_casting_status", statusId)); // 临时停手（状态 ID {0}）

                if (current is not null)
                {
                    UiLayout.Spacer();
                    DrawQuickLauncherStrip(current, right);
                }
            },
        }.Draw();
    }

    // 首页和战斗循环页共用一排胶囊。主动攻击是独立权限，不是第四种调度状态。
    internal static void DrawControlBar(string id, ICombatRoutineService combatRoutine)
    {
        const float height = 26f;
        var current = SegmentedStateBar.MapState(combatRoutine.IsEnabled, combatRoutine.IsPaused, combatRoutine.IsStopped);
        var next = SegmentedStateBar.Draw(id, current,
            App.Loc("combat.state_run"),   // 运行
            App.Loc("combat.state_pause"), // 暂停
            App.Loc("combat.state_stop"),  // 停止
            height);
        if (next != current)
            ApplyControlState(combatRoutine, next);

        ImGui.SameLine(0f, 6f * ImGuiHelpers.GlobalScale);
        var label = App.Loc("combat.proactive_attack"); // 主动攻击
        var enabled = combatRoutine.IsProactiveAttackEnabled;
        if (PillToggle.Draw("##proactive-attack", label, enabled, UiColors.StateRunning, PillToggle.MeasureScreen(label, height, 12f)))
            combatRoutine.IsProactiveAttackEnabled = !enabled;
        SettingSearch.MarkLastItem("combat.proactive_attack");
        UiTooltip.ForLast(App.Loc("combat.proactive_attack_hint")); // 主动攻击仅在调度运行时生效
    }

    internal static void ApplyControlState(ICombatRoutineService combatRoutine, CombatControlState next)
    {
        switch (next)
        {
            case CombatControlState.Running:
                combatRoutine.IsStopped = false;
                combatRoutine.IsPaused = false;
                combatRoutine.IsEnabled = true;
                break;
            case CombatControlState.Paused:
                combatRoutine.IsStopped = false;
                combatRoutine.IsEnabled = true;
                combatRoutine.IsPaused = true;
                break;
            case CombatControlState.Stopped:
                combatRoutine.IsPaused = false;
                combatRoutine.IsStopped = true;
                combatRoutine.IsEnabled = false;
                break;
        }
    }

    private void DrawQuickLauncherStrip(LoadedRotation current, float right)
    {
        var ui = current.Ui;
        var layout = ui.OverlayLayout;
        var accent = OverlayItemHelper.ToVector4(layout.AccentColor);

        var hasHotkeysPane = HasNonEmptyPaneKind(ui.Panes, OverlayPaneKind.Hotkeys);
        var hasControlsPane = HasNonEmptyPaneKind(ui.Panes, OverlayPaneKind.Controls);
        var first = true;
        void PlaceButton(float width)
        {
            if (!first && ImGui.GetItemRectMax().X + ImGui.GetStyle().ItemSpacing.X + width <= right)
                ImGui.SameLine();
            first = false;
        }

        if (hasHotkeysPane)
        {
            var hotkeysOn = IsPaneKindVisible(layout, ui.Panes, OverlayPaneKind.Hotkeys);
            var label = App.Loc("combat.launcher_hotkeys"); // 热键面板
            var size = PillToggle.MeasureScreen(label, LauncherPillHeight, LauncherPillPadding);
            PlaceButton(size.X);
            if (PillToggle.Draw("##launch-hotkeys", label, hotkeysOn, accent, size))
                ui.ApplyOverlayLayout(TogglePaneKindVisible(layout, ui.Panes, OverlayPaneKind.Hotkeys));
            SettingSearch.MarkLastItem("combat.launcher_hotkeys");
        }

        if (hasControlsPane)
        {
            var controlsOn = IsPaneKindVisible(ui.OverlayLayout, ui.Panes, OverlayPaneKind.Controls);
            var label = App.Loc("combat.launcher_controls"); // 开关面板
            var size = PillToggle.MeasureScreen(label, LauncherPillHeight, LauncherPillPadding);
            PlaceButton(size.X);
            if (PillToggle.Draw("##launch-controls", label, controlsOn, accent, size))
                ui.ApplyOverlayLayout(TogglePaneKindVisible(ui.OverlayLayout, ui.Panes, OverlayPaneKind.Controls));
            SettingSearch.MarkLastItem("combat.launcher_controls");
        }

        var hubOn = ui.OverlayLayout.HubOpen;
        var hubLabel = App.Loc("combat.launcher_hub"); // ACR 总览
        var hubSize = PillToggle.MeasureScreen(hubLabel, LauncherPillHeight, LauncherPillPadding);
        PlaceButton(hubSize.X);
        if (PillToggle.Draw("##launch-hub", hubLabel, hubOn, accent, hubSize))
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(ui.OverlayLayout, !hubOn));
        SettingSearch.MarkLastItem("combat.launcher_hub");

        var standalonePanels = current.Rotation.StandalonePanels;
        for (var i = 0; i < standalonePanels.Count; i++)
        {
            var panel = standalonePanels[i];
            var panelShown = IsStandalonePanelShown(ui.OverlayLayout, panel);
            var panelLabel = App.Loc(panel.TitleKey); // 独立面板标题（由 ACR 声明）
            var panelSize = PillToggle.MeasureScreen(panelLabel, LauncherPillHeight, LauncherPillPadding);
            PlaceButton(panelSize.X);
            if (PillToggle.Draw($"##launch-panel-{panel.PanelKey}", panelLabel, panelShown, accent, panelSize))
                ui.ApplyOverlayLayout(ToggleStandalonePanelLauncher(ui.OverlayLayout, panel));
            if (CombatSearchItems.MatchDynamic("panel:", panel.PanelKey) is { } target)
                SettingSearch.MarkLastItem(target);
        }

        // 状态胶囊排在最后，右侧附带 HUD 编辑入口；「禁用 PVP」已迁入宿主执行策略规则区。
        var capsuleOn = ui.OverlayLayout.CapsuleVisible;
        var capsuleLabel = App.Loc("combat.launcher_capsule"); // 状态胶囊
        var capsuleSize = PillToggle.MeasureScreen(capsuleLabel, LauncherPillHeight, LauncherPillPadding);
        PlaceButton(capsuleSize.X);
        if (PillToggle.Draw("##launch-capsule", capsuleLabel, capsuleOn, accent, capsuleSize))
            ui.ApplyOverlayLayout(OverlayLayoutEdit.SetCapsuleVisible(ui.OverlayLayout, !capsuleOn));
        SettingSearch.MarkLastItem("combat.launcher_capsule");

        if (_hudEditMode is not null)
        {
            var editLabel = _hudEditMode.IsActive ? App.Loc("hud_edit.done") : App.Loc("hud_edit.enter"); // 完成并锁定 / HUD 布局编辑
            var editSize = IslandButton.Measure(editLabel, IslandButtonKind.Ghost);
            PlaceButton(editSize.X);
            if (IslandButton.Draw("##launch-hud-edit", editLabel, IslandButtonKind.Ghost, accent, rowHeight: LauncherPillHeight * ImGuiHelpers.GlobalScale))
                _hudEditMode.Toggle();
        }
    }

    /// <summary>设置「当前 ACR」页签搜索词。</summary>
    public void SetAcrSearchQuery(string query) => _acrSearchQuery = query ?? string.Empty;

    /// <summary>绘制「当前 ACR」现代配置页签（复用设置抽屉的现代行与搜索/已改标记）。</summary>
    public void DrawCurrentAcrTab()
    {
        var current = _rotationManager.Snapshot.CurrentRotation;
        if (current is null)
        {
            UiEmptyState.Draw(App.Loc("combat.no_rotation_selected")); // 未选择 ACR，请在上方选择或前往「开发者」页签加载
            return;
        }

        if (SettingSearch.Seeking && SettingSearch.Target?.StartsWith("acr:", StringComparison.Ordinal) == true)
        {
            _acrSearchQuery = string.Empty;
            _acrOnlyModified = false;
        }

        var session = current.Ui;
        var scale = ImGuiHelpers.GlobalScale;
        var accent = OverlayItemHelper.ToVector4(session.OverlayLayout.AccentColor);
        var availW = ImGui.GetContentRegionAvail().X;
        var modifiedCount = SettingRows.CountModified(session.Definition.Controls, session.Snapshot.Controls)
            + SettingRows.CountModified(session.Definition.Settings, session.Snapshot.Settings);
        var filterLabel = App.Loc("combat.drawer_only_modified", modifiedCount); // 只看改过的 {0}
        var filterW = IslandButton.Measure(filterLabel, IslandButtonKind.Bordered).X;

        IslandSearchBox.Draw("##acr-tab-search", App.Loc("combat.drawer_search_hint"), ref _acrSearchQuery, MathF.Max(140f * scale, availW - filterW - 10f * scale)); // 搜索全部设置，例如"减伤"
        ImGui.SameLine(0f, 8f * scale);
        if (modifiedCount == 0)
            _acrOnlyModified = false;
        if (IslandButton.Draw("##acr-tab-only-mod", filterLabel, IslandButtonKind.Bordered, accent, isOn: _acrOnlyModified, enabled: modifiedCount > 0))
            _acrOnlyModified = !_acrOnlyModified;

        UiLayout.Spacer();
        new Card
        {
            Id = "combat-current-acr-settings",
            ContentsAction = () =>
            {
                var rows = _embeddedDrawer.DrawRotationSettingsEmbedded(session, ref _acrSearchQuery, ref _acrOnlyModified, accent, scale);
                if (rows == 0)
                {
                    var filtering = _acrOnlyModified || !string.IsNullOrWhiteSpace(_acrSearchQuery);
                    UiEmptyState.Draw(filtering ? App.Loc("combat.drawer_no_match") : App.Loc("combat.hub_settings_empty")); // 没有符合条件的设置 / 当前 ACR 未声明可配置项
                }
            },
        }.Draw();
    }

    /// <summary>绘制合并后的「仓库管理」页签（子分段切换时间轴仓库与外部 ACR）。</summary>
    public void DrawCombinedRepositories()
    {
        if (SettingSearch.Seeking && SettingSearch.Target is { } target)
        {
            if (target.StartsWith("combat.timeline_repo_", StringComparison.Ordinal))
                _repoSubTab = 0;
            else if (target.StartsWith("combat.repo_", StringComparison.Ordinal))
                _repoSubTab = 1;
        }

        _repoSubTabLabels[0] = App.Loc("combat.tab_timeline_repositories"); // 时间轴仓库
        _repoSubTabLabels[1] = App.Loc("combat.repo_subtab_acr");             // 外部 ACR
        SegmentedTabs.Draw("##combat-repo-subtabs", _repoSubTabLabels, ref _repoSubTab);
        UiLayout.Spacer();
        using var page = UiLayout.PageEnter("##combat-repo-page", _repoSubTab);
        if (_repoSubTab == 0)
            DrawTimelineRepositories();
        else
            DrawRepositories();
    }

    internal static bool HasNonEmptyPaneKind(IReadOnlyList<OverlayPane> panes, OverlayPaneKind kind)
    {
        for (var i = 0; i < panes.Count; i++)
            if (panes[i].Kind == kind && panes[i].ItemKeys.Count > 0)
                return true;
        return false;
    }

    internal static bool IsPaneKindVisible(OverlayLayout layout, IReadOnlyList<OverlayPane> declared, OverlayPaneKind kind)
    {
        for (var i = 0; i < layout.Panes.Count; i++)
        {
            var row = layout.Panes[i];
            if (FindPaneKind(declared, row.PaneKey) == kind && row.Visible)
                return true;
        }
        return false;
    }

    internal static OverlayLayout TogglePaneKindVisible(OverlayLayout layout, IReadOnlyList<OverlayPane> declared, OverlayPaneKind kind)
    {
        var nextVisible = !IsPaneKindVisible(layout, declared, kind);
        var updated = layout;
        for (var i = 0; i < layout.Panes.Count; i++)
        {
            var row = layout.Panes[i];
            if (FindPaneKind(declared, row.PaneKey) == kind)
                updated = OverlayLayoutEdit.Update(updated, row.PaneKey, p => p with { Visible = nextVisible });
        }
        return updated;
    }

    internal static bool IsStandalonePanelShown(OverlayLayout layout, StandalonePanelDescriptor descriptor)
    {
        for (var i = 0; i < layout.StandalonePanels.Count; i++)
        {
            var p = layout.StandalonePanels[i];
            if (string.Equals(p.PanelKey, descriptor.PanelKey, StringComparison.Ordinal))
                return p.PoppedOut && p.Visible;
        }
        return descriptor.DefaultPoppedOut && descriptor.DefaultOpen;
    }

    internal static OverlayLayout ToggleStandalonePanelLauncher(OverlayLayout layout, StandalonePanelDescriptor descriptor)
    {
        if (IsStandalonePanelShown(layout, descriptor))
            return OverlayLayoutEdit.SetStandalonePanelVisible(layout, descriptor.PanelKey, false);

        for (var i = 0; i < layout.StandalonePanels.Count; i++)
        {
            if (string.Equals(layout.StandalonePanels[i].PanelKey, descriptor.PanelKey, StringComparison.Ordinal))
                return OverlayLayoutEdit.UpdateStandalonePanel(layout, descriptor.PanelKey, p => p with { PoppedOut = true, Visible = true });
        }

        return OverlayLayoutEdit.SetStandalonePanelVisible(layout, descriptor.PanelKey, true);
    }

    private static OverlayPaneKind? FindPaneKind(IReadOnlyList<OverlayPane> declared, string paneKey)
    {
        for (var i = 0; i < declared.Count; i++)
            if (string.Equals(declared[i].Key, paneKey, StringComparison.Ordinal))
                return declared[i].Kind;
        return null;
    }

    // ════════════════════════════════════════════════════════════
    //  页签 1：概览与时间轴
    // ════════════════════════════════════════════════════════════

    public void DrawOverview()
    {
        var snapshot = _rotationManager.Snapshot;
        var current = snapshot.CurrentRotation;

        if (current is null)
        {
            UiText.Disabled(App.Loc("combat.no_rotation_selected")); // 未选择 ACR，请在上方选择或前往「开发者」页签加载
            UiLayout.Spacer();
            DrawAcrPreferenceCardSection();
            return;
        }

        var ui = current.Ui;
        if (AcrComponentRenderer.UnsavedSettingsNotice(ui) is { } unsaved)
        {
            StatusBadge.Warning(App.Loc("combat.settings_unsaved", unsaved)); // 设置未能保存（{0}），重启后会回退；详见日志
            UiLayout.Spacer();
        }

        DrawOverviewCastBlockerBanner();

        DrawAcrSummaryCard(current, ui);
        new Card
        {
            Id = "combat-overview-timeline",
            Label = App.Loc("combat.overview_timeline_card"), // 时间轴与复盘
            ContentsAction = DrawTimelineSelector,
        }.Draw();

        new Card
        {
            Id = "combat-overview-policy",
            Label = App.Loc("combat.overview_policy_card"), // 宿主执行策略
            ContentsAction = () => DrawSchedulingPolicy(ui),
        }.Draw();
        DrawAcrPreferenceCardSection();
    }

    private void DrawOverviewCastBlockerBanner()
    {
        var combat = _combatRoutine.OverviewState;
        if (combat.IsStopped || !combat.IsEnabled)
        {
            UiBanner.Warning(App.Loc("combat.why_stopped")); // 战斗调度处于停止或未启用状态
            UiLayout.Spacer();
            return;
        }

        if (combat.IsPaused)
        {
            UiBanner.Warning(App.Loc("combat.why_paused")); // 战斗调度处于暂停状态
            UiLayout.Spacer();
            return;
        }

        if (combat.NoCastingStatusId is { } statusId && statusId != 0)
        {
            UiBanner.Warning(App.Loc("combat.why_no_casting_status", statusId)); // 检测到停手状态
            UiLayout.Spacer();
            return;
        }

        if (combat.LastFault is { } fault)
        {
            UiBanner.Error(App.Loc("combat.why_last_fault", fault.Kind, fault.Detail, fault.ExceptionType)); // 最近一次边界异常
            UiLayout.Spacer();
        }
        else if (combat.LastSubmitFailure is { } fail)
        {
            UiBanner.Warning(App.Loc("combat.why_last_submit_fail", fail.Code, fail.ActionKey, fail.Lane, fail.CanSubmitGcd, fail.CanSubmitOgcd, fail.Source)); // 最近一次提交被拒
            UiLayout.Spacer();
        }
    }

    private static void DrawAcrSummaryCard(LoadedRotation current, IRotationUiSession ui)
    {
        var jobs = current.SupportedJobs.Count > 0
            ? string.Join(", ", current.SupportedJobs)
            : App.Loc("combat.none"); // 无

        new Card
        {
            Id = "combat-overview-acr-summary",
            Label = App.Loc("combat.overview_acr_card"), // 当前循环概览
            ContentsAction = () =>
            {
                MetricGrid.MetricRow(App.Loc("combat.overview_acr_name"), current.DisplayName, highlight: true); // 名称：
                MetricGrid.MetricRow(App.Loc("combat.overview_acr_meta"), $"{current.Kind}  |  Lv.{current.MinLevel}-{current.MaxLevel}  |  {jobs}"); // 规格：

                var layout = ui.OverlayLayout;
                var hotkeysVisible = IsPaneKindVisible(layout, ui.Panes, OverlayPaneKind.Hotkeys);
                var controlsVisible = IsPaneKindVisible(layout, ui.Panes, OverlayPaneKind.Controls);
                var statusText = App.Loc(
                    "combat.overview_popup_status",
                    hotkeysVisible ? App.Loc("combat.overlay_toggle_on") : App.Loc("combat.overlay_toggle_off"),
                    controlsVisible ? App.Loc("combat.overlay_toggle_on") : App.Loc("combat.overlay_toggle_off"),
                    layout.HubOpen ? App.Loc("combat.overlay_toggle_on") : App.Loc("combat.overlay_toggle_off")); // 浮窗状态：热键 {0} · 开关 {1} · 总览 {2}
                UiText.Disabled(statusText);

                if (layout.Clickthrough)
                {
                    StatusBadge.Warning(App.Loc("combat.overview_clickthrough_active")); // 浮层已开启鼠标穿透（可在「界面 → 浮层与胶囊」关闭）
                }

                if (!layout.HubOpen)
                {
                    if (ScaledButton.Draw(App.Loc("combat.overview_open_hub"))) // 打开 ACR 总览设置
                        ui.ApplyOverlayLayout(OverlayLayoutEdit.SetHubOpen(layout, true));
                }
            },
        }.Draw();
    }

    // ════════════════════════════════════════════════════════════
    //  选择器、时间轴与宿主执行策略
    // ════════════════════════════════════════════════════════════

    private void DrawRotationSelector(RotationManagerSnapshot snapshot, float right)
    {
        var job = _rotationManager.CurrentJob;
        var rememberedKey = job is { } currentJob
            ? _rotationManager.GetRememberedRotationKey(currentJob)
            : null;
        bool IsAvailable(LoadedRotation rotation) => job is { } currentJob
            && _rotationManager.IsCompatible(rotation, currentJob) && !rotation.Rotation.Faulted;

        var current = snapshot.CurrentRotation;
        var currentIsRemembered = rememberedKey is not null
            && current is not null
            && IsAvailable(current)
            && string.Equals(current.Key, rememberedKey, StringComparison.OrdinalIgnoreCase);
        var rememberedIsAvailable = rememberedKey is not null
            && snapshot.LoadedRotations.Any(rotation => IsAvailable(rotation)
                && string.Equals(rotation.Key, rememberedKey, StringComparison.OrdinalIgnoreCase));
        var rememberedMark = App.Loc("combat.rotation_remembered_mark"); // 已记住
        var preview = current is not null && IsAvailable(current)
            ? current.DisplayName : App.Loc("combat.none"); // 无
        if (currentIsRemembered)
            preview = $"{preview}  ·  {rememberedMark}";
        // 先为标签留宽，空间不足时让下拉框换行，不挤掉状态栏。
        var label = App.Loc("combat.select_rotation"); // 选择当前 ACR
        var labelWidth = ImGui.CalcTextSize(label).X + ImGui.GetStyle().ItemInnerSpacing.X;
        var previewWidth = ImGui.CalcTextSize(preview).X + ImGui.GetStyle().FramePadding.X * 2f + ImGui.GetFrameHeight();
        var room = right - ImGui.GetItemRectMax().X - ImGui.GetStyle().ItemSpacing.X;
        if (room >= labelWidth + Math.Clamp(previewWidth, 140f * ImGuiHelpers.GlobalScale, 260f * ImGuiHelpers.GlobalScale))
            ImGui.SameLine();
        var width = (ImGui.GetContentRegionAvail().X - labelWidth) / ImGuiHelpers.GlobalScale;
        UiLayout.Width(Math.Clamp(width, 80f, 260f), () =>
        {
            UiSelect.Combo(label, preview, () =>
            {
                foreach (var rotation in snapshot.LoadedRotations)
                {
                    if (!IsAvailable(rotation))
                        continue;

                    var selected = string.Equals(rotation.Key, snapshot.CurrentRotationKey, StringComparison.OrdinalIgnoreCase);
                    var remembered = rememberedKey is not null
                        && string.Equals(rotation.Key, rememberedKey, StringComparison.OrdinalIgnoreCase);
                    var displayName = remembered ? $"{rotation.DisplayName}  ·  {rememberedMark}" : rotation.DisplayName;
                    if (UiSelect.Selectable($"{displayName}##{rotation.Key}", selected))
                        _rotationManager.SelectRotationByKey(rotation.Key);
                }
            });
        });
        SettingSearch.MarkLastItem("combat.select_rotation");

        // 有手选记录但当前不是记录项：说明正在用回退循环，同时告诉玩家原选择没有被覆盖。
        if (rememberedKey is not null && !currentIsRemembered && !rememberedIsAvailable)
        {
            UiLayout.Spacer();
            if (current is not null && IsAvailable(current))
                StatusBadge.Warning(App.Loc("combat.rotation_remembered_fallback", current.DisplayName)); // 记住的 ACR 暂不可用，已先用「{0}」；原选择已保留
            else
                StatusBadge.Warning(App.Loc("combat.rotation_remembered_unavailable")); // 记住的 ACR 暂不可用，原选择已保留
        }

        // 基础职业可以展示并记住对应特职的 ACR，但实际战斗仍要求装备该特职。
        if (current is not null && job.HasValue
            && JobBaseClassFacts.IsBaseClass(job.Value)
            && !current.SupportedJobs.Contains(job.Value)
            && current.SupportedJobs.Contains(JobBaseClassFacts.Resolve(job.Value)))
        {
            UiLayout.Spacer();
            StatusBadge.Warning(App.Loc(
                "combat.rotation_base_class_requires_job",
                JobLocalization.GetDisplayName(JobBaseClassFacts.Resolve(job.Value)))); // 当前为基础职业，使用{0}时才会执行此 ACR
        }
    }

    private void DrawAcrPreferenceCardSection()
    {
        new Card
        {
            Id = "combat-overview-acr-preference",
            Label = App.Loc("combat.acr_preference_card"), // ACR 首选偏向
            ContentsAction = DrawAcrPreferenceCard,
        }.Draw();
    }

    private void DrawAcrPreferenceCard()
    {
        var currentJob = ResolveCurrentJob();
        var selectedJob = _acrPreferenceJob is { } picked
            && (Array.IndexOf(AcrPreferenceJobs, picked) >= 0 || _rotationManager.HasExplicitBaseClassRotation(picked))
            ? picked
            : currentJob is { } actualJob ? _rotationManager.GetPreferenceJob(actualJob) : (JobId?)null;
        if (selectedJob is not { } job)
        {
            UiText.Disabled(App.Loc("combat.acr_preference_no_job")); // 未检测到当前职业
            return;
        }

        using (UiLayout.WithItemWidth(180f))
            UiSelect.Combo($"{SettingSearch.Label("combat.acr_preference_job")}##combat-acr-preference-job", JobLocalization.GetDisplayName(job), () => // 配置职业
            {
                foreach (var option in AcrPreferenceJobs)
                    DrawOption(option);
                foreach (var option in BaseClassPreferenceJobs)
                {
                    if (_rotationManager.HasExplicitBaseClassRotation(option))
                        DrawOption(option);
                }

                void DrawOption(JobId option)
                {
                    if (UiSelect.Selectable($"{JobLocalization.GetDisplayName(option)}##acr-pref-job-{option}", option == job))
                        _acrPreferenceJob = option;
                }
            });
        var contextLabel = App.Loc(
            _rotationManager.CurrentDutyContext == AcrDutyContext.HighEnd
                ? "combat.acr_preference_context_high_end"
                : "combat.acr_preference_context_normal"); // 高难 / 日常
        UiText.Disabled(App.Loc("combat.acr_preference_context", contextLabel)); // 当前场景：{0}
        var normalMode = _configuration.CombatRoutine.EffectiveNormalAcrSelectionMode;
        var normalModePreview = App.Loc(normalMode == AcrSelectionMode.LastUsed
            ? "combat.acr_preference_normal_mode_last_used"
            : "combat.acr_preference_normal_mode_preferred"); // 上次使用的 ACR / 日常首选 ACR
        using (UiLayout.WithItemWidth(240f))
            UiSelect.Combo($"{SettingSearch.Label("combat.acr_preference_normal_mode")}##combat-acr-normal-mode", normalModePreview, () => // 日常选择策略
            {
                if (UiSelect.Selectable(App.Loc("combat.acr_preference_normal_mode_last_used"), normalMode == AcrSelectionMode.LastUsed)) // 上次使用的 ACR
                    _rotationManager.SetNormalAcrSelectionMode(AcrSelectionMode.LastUsed);
                if (UiSelect.Selectable(App.Loc("combat.acr_preference_normal_mode_preferred"), normalMode == AcrSelectionMode.Preferred)) // 日常首选 ACR
                    _rotationManager.SetNormalAcrSelectionMode(AcrSelectionMode.Preferred);
            });
        UiTooltip.ForLast(App.Loc("combat.acr_preference_normal_mode_tip")); // 日常场景优先沿用该职业上次手选的 ACR，或优先使用日常首选 ACR。
        DrawAcrPreferenceCombo(job, AcrDutyContext.Normal, "combat.acr_preference_normal", "combat-acr-pref-normal"); // 日常首选 ACR
        DrawAcrPreferenceCombo(job, AcrDutyContext.HighEnd, "combat.acr_preference_high_end", "combat-acr-pref-high-end"); // 高难首选 ACR
        UiText.Disabled(App.Loc("combat.acr_preference_hint")); // 切换职业或进入高难副本时按策略自动选择；手选 ACR 会被记住。
    }

    private void DrawAcrPreferenceCombo(JobId job, AcrDutyContext context, string labelKey, string id)
    {
        var key = _configuration.CombatRoutine.GetPreferredRotationKey(job, context);
        var snapshot = _rotationManager.Snapshot;
        var selectedRotation = key is null
            ? null
            : snapshot.LoadedRotations.FirstOrDefault(rotation =>
                _rotationManager.IsCompatible(rotation, job)
                && !rotation.Rotation.Faulted
                && RotationManager.SupportsContent(rotation.ContentKind, context)
                && string.Equals(rotation.Key, key, StringComparison.OrdinalIgnoreCase));
        var preview = selectedRotation?.DisplayName
            ?? (key is not null
                ? App.Loc("combat.acr_preference_missing") // 已设置（当前未加载）
                : App.Loc("combat.acr_preference_unset")); // 未指定（跟随手选）
        using (UiLayout.WithItemWidth(240f))
            UiSelect.Combo($"{SettingSearch.Label(labelKey)}##{id}", preview, () =>
            {
                if (UiSelect.Selectable(App.Loc("combat.acr_preference_unset"), key is null)) // 未指定（跟随手选）
                    _rotationManager.SetPreferredRotation(job, context, null);
                UiLayout.Divider();
                foreach (var rotation in snapshot.LoadedRotations)
                {
                    if (!_rotationManager.IsCompatible(rotation, job)
                        || rotation.Rotation.Faulted
                        || !RotationManager.SupportsContent(rotation.ContentKind, context))
                        continue;

                    var selected = key is not null && string.Equals(rotation.Key, key, StringComparison.OrdinalIgnoreCase);
                    var kindLabel = AcrContentKindLabel(rotation.ContentKind);
                    if (UiSelect.Selectable($"{rotation.DisplayName} · {kindLabel}##{context}-{rotation.Key}", selected))
                        _rotationManager.SetPreferredRotation(job, context, rotation.Key);
                }
            });
        UiTooltip.ForLast(App.Loc("combat.acr_preference_tip")); // 进入对应场景时优先切到此 ACR；未指定则跟随上次手选。
    }

    private static string AcrContentKindLabel(RotationContentKind kind) => kind switch
    {
        RotationContentKind.Normal => App.Loc("combat.acr_content_kind_normal"), // 日常
        RotationContentKind.HighEnd => App.Loc("combat.acr_content_kind_high_end"), // 高难
        RotationContentKind.Pvp => App.Loc("combat.acr_content_kind_pvp"), // PvP
        _ => App.Loc("combat.acr_content_kind_both"), // 日常&高难
    };

    private void DrawTimelineSelector()
    {
        var status = _combatRoutine.TimelineStatus;
        var candidateEntries = _combatRoutine.TimelineCandidateEntries;
        var candidates = _combatRoutine.TimelineCandidates;
        var activeName = status.ActiveName ?? _combatRoutine.ActiveTimelineName;
        var lang = CurrentUiLanguage;
        var activeDisplayName = status.GetDisplayName(lang) ?? activeName;
        var nowMs = NowMs();

        UiText.Label(App.Loc("combat.timeline_current", activeDisplayName ?? App.Loc("combat.none"))); // 当前时间轴：{0} / 无
        UiLayout.SameLine(() => DrawTimelineScriptBadge(status.ScriptState));

        var phaseDisplay = status.GetCurrentPhaseDisplayName(lang);
        var phaseName = string.IsNullOrWhiteSpace(phaseDisplay) ? "-" : phaseDisplay;
        MetricGrid.MetricRow(App.Loc("combat.timeline_phase_label"), $"{phaseName} ({FormatPhaseElapsed(status.PhaseElapsedMs)})"); // 当前阶段与耗时
        MetricGrid.MetricRow(App.Loc("combat.timeline_recap_count_label"), status.RecapEventCount.ToString(CultureInfo.InvariantCulture)); // 复盘事件数量

        if (candidateEntries.Count > 1)
        {
            var preview = activeDisplayName ?? candidateEntries[0].GetDisplayName(lang);
            UiLayout.Width(260f, () =>
            {
                UiSelect.Combo(SettingSearch.Label("combat.timeline_select"), preview, () => // 选择时间轴
                {
                    foreach (var candidate in candidateEntries)
                    {
                        var selected = string.Equals(candidate.Name, activeName, StringComparison.Ordinal);
                        if (UiSelect.Selectable($"{candidate.GetDisplayName(lang)}##timeline-{candidate.Name}", selected))
                            _combatRoutine.SelectTimeline(candidate.Name);
                    }
                });
            });
        }
        else if (candidates.Count > 1)
        {
            var preview = activeDisplayName ?? candidates[0];
            UiLayout.Width(260f, () =>
            {
                UiSelect.Combo(SettingSearch.Label("combat.timeline_select"), preview, () => // 选择时间轴
                {
                    foreach (var candidate in candidates)
                    {
                        var selected = string.Equals(candidate, activeName, StringComparison.Ordinal);
                        if (UiSelect.Selectable($"{candidate}##timeline-{candidate}", selected))
                            _combatRoutine.SelectTimeline(candidate);
                    }
                });
            });
        }

        DrawTimelineOptions();

        if (ScaledButton.Draw(App.Loc("combat.timeline_reload"))) // 重载时间轴
            _combatRoutine.ReloadTimeline();

        UiLayout.SameLine(() =>
        {
            if (ScaledButton.Draw(App.Loc("combat.timeline_open_dir"))) // 打开时间轴目录
                OpenTimelinesDirectory(status.TimelinesRootDirectory);
        });

        UiLayout.SameLine(() =>
        {
            if (ScaledButton.Draw(App.Loc("combat.timeline_open_studio"))) // 打开时间轴编辑器
                OpenTimelineStudio(status);
        });

        if (ScaledButton.Draw(App.Loc("combat.timeline_copy_recap"))) // 复制复盘给 AI
        {
            ImGui.SetClipboardText(_combatRoutine.BuildTimelineRecapMarkdown(App.Loc, lang));
            _recapCopyToast.Show(App.Loc("combat.copied_toast"), nowMs); // 已复制
        }

        UiToast.DrawSameLine(ref _recapCopyToast, nowMs);

        if (!string.IsNullOrWhiteSpace(_studioLaunchError))
        {
            StatusBadge.Warning(_studioLaunchError);
            if (_studioTools is not null && _studioTools.Snapshot.State is StudioToolsState.NotInstalled or StudioToolsState.Failed or StudioToolsState.UpdateAvailable)
            {
                UiLayout.SameLine(() =>
                {
                    if (ScaledButton.Draw(App.Loc("config.tools_install_btn"))) // 下载编辑器工具
                        _studioTools.StartInstallOrUpdate();
                });
            }
        }

        if (!string.IsNullOrWhiteSpace(status.LastDiagnostic))
        {
            var localizedDiag = TimelineUiLocalizer.LocalizeTimelineDiagnostic(status.LastDiagnostic, App.Loc);
            UiBanner.Error(App.Loc("combat.timeline_load_error", localizedDiag)); // 时间轴加载失败：{0}
        }

        if (status.ScriptState == TimelineScriptRuntimeState.Tripped)
            UiBanner.Error(App.Loc("combat.timeline_script_tripped", status.ScriptTripReason ?? string.Empty)); // 时间轴脚本已熔断：{0}
    }

    private void DrawTimelineOptions()
    {
        var options = _combatRoutine.ActiveTimelineOptions;
        if (options.Count == 0)
            return;

        EnsureTimelineOptionLabelCache(options);
        UiLayout.Spacer();
        UiText.Disabled(App.Loc("combat.timeline_options_header")); // 策略选项

        var accent = UiColors.Accent();
        for (var i = 0; i < options.Count; i++)
        {
            var option = options[i];
            CombatSearchItems.MarkDynamic("timeline:", option.Key);
            var currentValue = _combatRoutine.GetTimelineOptionValue(option.Key);
            if (string.IsNullOrEmpty(currentValue))
                currentValue = option.DefaultValue;

            if (IsBooleanTimelineOption(option))
            {
                var isOn = string.Equals(currentValue, "true", StringComparison.Ordinal);
                if (IslandSwitch.Draw(_cachedOptionControlIds[i], option.Label, isOn, accent))
                    _combatRoutine.SetTimelineOptionValue(option.Key, isOn ? "false" : "true");
                if (!string.IsNullOrWhiteSpace(option.Description))
                    UiTooltip.ForLast(option.Description);
                UiLayout.SameLine(() =>
                {
                    UiText.Label(option.Label);
                    if (!string.IsNullOrWhiteSpace(option.Description))
                        UiTooltip.ForLast(option.Description);
                });
            }
            else
            {
                var optionIndex = i;
                var preview = currentValue;
                UiLayout.Width(200f, () =>
                {
                    UiSelect.Combo(_cachedOptionControlIds[optionIndex], preview, () =>
                    {
                        var allowed = option.AllowedValues;
                        var itemIds = _cachedOptionItemIds[optionIndex];
                        for (var j = 0; j < allowed.Count; j++)
                        {
                            var val = allowed[j];
                            var selected = string.Equals(val, preview, StringComparison.Ordinal);
                            if (UiSelect.Selectable(itemIds[j], selected))
                                _combatRoutine.SetTimelineOptionValue(option.Key, val);
                        }
                    });
                });
                if (!string.IsNullOrWhiteSpace(option.Description))
                    UiTooltip.ForLast(option.Description);
            }
        }
        UiLayout.Spacer();
    }

    private void EnsureTimelineOptionLabelCache(IReadOnlyList<TimelineOptionDefinition> options)
    {
        if (ReferenceEquals(_cachedTimelineOptions, options))
            return;

        _cachedTimelineOptions = options;
        var count = options.Count;
        var controlIds = new string[count];
        var itemIds = new string[count][];
        for (var i = 0; i < count; i++)
        {
            var opt = options[i];
            controlIds[i] = IsBooleanTimelineOption(opt)
                ? $"##timeline-opt-sw-{opt.Key}"
                : $"{opt.Label}##timeline-opt-{opt.Key}";
            var allowed = opt.AllowedValues;
            var items = new string[allowed.Count];
            for (var j = 0; j < allowed.Count; j++)
                items[j] = $"{allowed[j]}##timeline-opt-{opt.Key}-{allowed[j]}";
            itemIds[i] = items;
        }
        _cachedOptionControlIds = controlIds;
        _cachedOptionItemIds = itemIds;
    }

    internal static bool IsBooleanTimelineOption(TimelineOptionDefinition option)
    {
        var allowed = option.AllowedValues;
        if (allowed.Count != 2)
            return false;
        return (string.Equals(allowed[0], "true", StringComparison.Ordinal) && string.Equals(allowed[1], "false", StringComparison.Ordinal))
            || (string.Equals(allowed[0], "false", StringComparison.Ordinal) && string.Equals(allowed[1], "true", StringComparison.Ordinal));
    }

    private static void DrawTimelineScriptBadge(TimelineScriptRuntimeState state)
    {
        switch (state)
        {
            case TimelineScriptRuntimeState.Active:
                StatusBadge.Success(App.Loc("combat.timeline_script_active")); // 脚本运行
                break;
            case TimelineScriptRuntimeState.Tripped:
                StatusBadge.Error(App.Loc("combat.timeline_script_tripped_badge")); // 脚本熔断
                break;
            default:
                StatusBadge.Info(App.Loc("combat.timeline_script_none")); // 无脚本
                break;
        }
    }

    private static string FormatPhaseElapsed(long elapsedMs)
    {
        if (elapsedMs <= 0)
            return "00:00.0";
        var totalTenths = elapsedMs / 100;
        var tenths = totalTenths % 10;
        var totalSeconds = totalTenths / 10;
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;
        return string.Create(CultureInfo.InvariantCulture, $"{minutes:D2}:{seconds:D2}.{tenths:D1}");
    }

    private void OpenTimelineStudio(TimelineRuntimeStatus status)
    {
        var timelinesDir = !string.IsNullOrWhiteSpace(status.TimelinesRootDirectory)
            ? status.TimelinesRootDirectory
            : _pathLayout?.TimelinesDirectory ?? App.TimelinesDirectory;

        string? encounter = null;
        string? job = null;
        if (!string.IsNullOrWhiteSpace(status.ActiveFilePath) && File.Exists(status.ActiveFilePath))
        {
            if (status.ActiveFilePath.EndsWith(".encounter.json", StringComparison.OrdinalIgnoreCase))
                encounter = status.ActiveFilePath;
            else if (status.ActiveFilePath.EndsWith(".job.json", StringComparison.OrdinalIgnoreCase))
                job = status.ActiveFilePath;
        }

        OpenTimelineStudioDirectory(timelinesDir, encounter, job);
    }

    // 以指定时间轴目录启动编辑器；第三方仓库把仓库目录作为根，副本轴/职业轴都在其子目录里被发现。
    private void OpenTimelineStudioDirectory(string? timelinesDir, string? encounterPath, string? jobPath)
    {
        _studioLaunchError = null;
        var skillsDir = !string.IsNullOrEmpty(_pathLayout?.TimelineSkillsDirectory)
            ? _pathLayout.TimelineSkillsDirectory
            : App.TimelineSkillsDirectory;
        var cliDll = _studioTools?.ResolveTimelineStudioDllPath()
            ?? (string.IsNullOrWhiteSpace(skillsDir)
                ? string.Empty
                : Path.Combine(skillsDir, "cli", "AEAssist4.Timeline.Validator.dll"));
        var openBat = string.IsNullOrWhiteSpace(skillsDir)
            ? string.Empty
            : Path.Combine(skillsDir, "open-studio.bat");

        try
        {
            if (!string.IsNullOrWhiteSpace(timelinesDir))
                Directory.CreateDirectory(timelinesDir);

            ProcessStartInfo startInfo;
            if (!string.IsNullOrEmpty(cliDll) && File.Exists(cliDll))
            {
                var launchCmd = DotnetHostResolver.ResolveLaunchCommand(cliDll);
                if (!launchCmd.Found)
                {
                    _studioLaunchError = App.Loc("combat.timeline_studio_launch_failed", launchCmd.ErrorMessage ?? "No .NET runtime found"); // 启动时间轴编辑器失败：{0}
                    CoreLogger.Warning($"Timeline Studio runtime not found: {launchCmd.ErrorMessage}");
                    return;
                }

                startInfo = DotnetHostResolver.CreateProcessStartInfo(
                    launchCmd,
                    Path.GetDirectoryName(cliDll) ?? skillsDir);
                startInfo.ArgumentList.Add("studio");
            }
            else if (!string.IsNullOrEmpty(openBat) && File.Exists(openBat))
            {
                startInfo = new ProcessStartInfo
                {
                    FileName = openBat,
                    WorkingDirectory = skillsDir,
                    UseShellExecute = true,
                };
            }
            else
            {
                _studioLaunchError = App.Loc("combat.timeline_studio_missing", _pathLayout?.ToolsDirectory ?? skillsDir); // 未找到时间轴编辑器，请在设置页点击「下载编辑器工具」或检查：{0}
                CoreLogger.Warning($"Timeline Studio CLI not found under '{_pathLayout?.ToolsDirectory ?? skillsDir}'.");
                return;
            }

            var userAcrDir = _rotationManager.AcrRootDirectory;
            var bundledAcrDir = _rotationManager.BundledAcrRootDirectory;
            var bundledTimelinesDir = _pathLayout?.BundledTimelinesDirectory;

            AppendTimelineStudioArguments(
                startInfo.ArgumentList,
                timelinesDir,
                bundledTimelinesDir,
                !string.IsNullOrWhiteSpace(userAcrDir) && Directory.Exists(userAcrDir) ? userAcrDir : null,
                !string.IsNullOrWhiteSpace(bundledAcrDir) && Directory.Exists(bundledAcrDir) ? bundledAcrDir : null,
                !string.IsNullOrWhiteSpace(encounterPath) && File.Exists(encounterPath) ? encounterPath : null,
                !string.IsNullOrWhiteSpace(jobPath) && File.Exists(jobPath) ? jobPath : null,
                CurrentUiLanguage);

            using var _ = Process.Start(startInfo);
        }
        catch (Exception ex)
        {
            _studioLaunchError = App.Loc("combat.timeline_studio_launch_failed", ex.Message); // 启动时间轴编辑器失败：{0}
            CoreLogger.Warning($"Failed to launch Timeline Studio: {ex.Message}");
        }
    }

    // 纯函数：拼装传给 Timeline Studio CLI 的命令行参数（兼容单目录签名）。
    internal static void AppendTimelineStudioArguments(
        IList<string> args,
        string? timelinesDir,
        string? acrDir,
        string? encounterPath,
        string? jobPath,
        string? uiLanguage)
        => AppendTimelineStudioArguments(args, timelinesDir, bundledTimelinesDir: null, acrDir, bundledAcrDir: null, encounterPath, jobPath, uiLanguage);

    // 纯函数：拼装传给 Timeline Studio CLI 的双根目录命令行参数（含当前宿主语言 `--lang`），供无头单元测试直接验证。
    internal static void AppendTimelineStudioArguments(
        IList<string> args,
        string? timelinesDir,
        string? bundledTimelinesDir,
        string? acrDir,
        string? bundledAcrDir,
        string? encounterPath,
        string? jobPath,
        string? uiLanguage)
    {
        args.Add("--lang");
        args.Add(TimelineLocale.Normalize(uiLanguage));

        if (!string.IsNullOrWhiteSpace(timelinesDir))
        {
            args.Add("--timelines-dir");
            args.Add(timelinesDir);
        }

        if (!string.IsNullOrWhiteSpace(bundledTimelinesDir))
        {
            args.Add("--bundled-timelines-dir");
            args.Add(bundledTimelinesDir);
        }

        if (!string.IsNullOrWhiteSpace(acrDir))
        {
            args.Add("--acr-dir");
            args.Add(acrDir);
        }

        if (!string.IsNullOrWhiteSpace(bundledAcrDir))
        {
            args.Add("--bundled-acr-dir");
            args.Add(bundledAcrDir);
        }

        if (!string.IsNullOrWhiteSpace(encounterPath))
        {
            args.Add("--encounter");
            args.Add(encounterPath);
        }
        else if (!string.IsNullOrWhiteSpace(jobPath))
        {
            args.Add("--job");
            args.Add(jobPath);
        }
    }

    private static void OpenTimelinesDirectory(string rootDirectory)
    {
        if (string.IsNullOrWhiteSpace(rootDirectory))
            return;

        try
        {
            Directory.CreateDirectory(rootDirectory);
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = rootDirectory,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to open timelines directory '{rootDirectory}': {ex.Message}");
        }
    }

    // 供 HotkeyTextureLifetimeTests 直接验证逐帧纹理重采。
    internal ImTextureID? ResolveHotkeyIcon(IRotationUiSession ui, RotationHotkey hotkey)
    {
        var actionId = HotkeyIconResolver.ActionIdFor(ui.Definition, ui.Catalog, hotkey.IconActionId, hotkey.Binding);
        return HotkeyIconResolver.Resolve(_icons, hotkey.IconFile, hotkey.IconId, actionId, _pathLayout?.ResourcesDirectory);
    }

    private void DrawSchedulingPolicy(IRotationUiSession ui)
    {
        if (SettingRow.Toggle("pol-triple", SettingSearch.Label("combat.allow_triple_weave"), _configuration.CombatRoutine.AllowTripleWeave, out var nextTriple,
                description: App.Loc("combat.allow_triple_weave_hint"))) // 允许第三插
        {
            _configuration.CombatRoutine.AllowTripleWeave = nextTriple;
            SaveConfiguration();
        }

        var allowMovementRead = ui.ReadPreference(HostPreferenceKey.AllowMovementActions, SettingValueKind.Bool);
        var allowMovement = allowMovementRead.Kind == HostPreferenceReadKind.Found ? allowMovementRead.Value.Bool : true;
        if (SettingRow.Toggle("pol-move", SettingSearch.Label("combat.policy_allow_movement"), allowMovement, out var nextMove,
                description: App.Loc("combat.policy_allow_movement_hint"))) // 允许移动中释放能力技
            ui.SetPreference(HostPreferenceKey.AllowMovementActions, SettingValue.FromBool(nextMove));

        if (SettingRow.Toggle("pol-pvp", SettingSearch.Label("combat.launcher_disable_pvp"), _configuration.DisableInPvp, out var nextPvp,
                description: App.Loc("combat.disable_pvp_hint"))) // 禁用 PVP
        {
            _configuration.DisableInPvp = nextPvp;
            SaveConfiguration();
        }

        var safetyRead = ui.ReadPreference(HostPreferenceKey.WeaveSafetyMarginMs, SettingValueKind.FiniteDouble);
        var safetyMs = safetyRead.Kind == HostPreferenceReadKind.Found ? (float)safetyRead.Value.Number : 100f;
        if (SettingRow.SliderFloat("pol-safety", SettingSearch.Label("combat.policy_weave_safety_ms"), ref safetyMs, 0f, 500f, "%.0f",
                description: App.Loc("combat.policy_weave_safety_ms_hint"))) // 插槽安全余量（ms）
            ui.SetPreference(HostPreferenceKey.WeaveSafetyMarginMs, SettingValue.FromFiniteDouble(safetyMs));

        var switchRead = ui.ReadPreference(HostPreferenceKey.TargetSwitchDelayMs, SettingValueKind.FiniteDouble);
        var switchMs = switchRead.Kind == HostPreferenceReadKind.Found ? (float)switchRead.Value.Number : 150f;
        if (SettingRow.SliderFloat("pol-switch", SettingSearch.Label("combat.policy_target_switch_ms"), ref switchMs, 0f, 1000f, "%.0f",
                description: App.Loc("combat.policy_target_switch_ms_hint"))) // 目标切换延迟（ms）
            ui.SetPreference(HostPreferenceKey.TargetSwitchDelayMs, SettingValue.FromFiniteDouble(switchMs));

        var damageDashRole = _combatRoutine.Snapshot.LastFrame.Player.Role;
        var damageDashRange = _configuration.CombatRoutine.EffectiveDamageDashMaxRangeYalms(damageDashRole);
        if (SettingRow.SliderFloat("pol-dash", SettingSearch.Label("combat.damage_dash_max_range"), ref damageDashRange, 0f,
                CombatRoutineSettings.MaximumDamageDashMaxRangeYalms, "%.1f",
                description: App.Loc("combat.damage_dash_max_range_hint"),
                onReset: _configuration.CombatRoutine.DamageDashMaxRangeYalms.HasValue
                    ? () => { _configuration.CombatRoutine.DamageDashMaxRangeYalms = null; SaveConfiguration(); }
                    : null,
                resetTooltip: App.Loc("combat.damage_dash_max_range_reset_hint"))) // 自动突进伤害技能距离上限（雅尔姆）
        {
            _configuration.CombatRoutine.DamageDashMaxRangeYalms = damageDashRange;
            SaveConfiguration();
        }

        SettingRow.Combo("pol-duty-mode", SettingSearch.Label("combat.duty_mode.label"),
            StatusCapsule.DutyModeOptionLabel(_combatRoutine.DutyMode), _drawDutyModeOptions,
            description: App.Loc("combat.duty_mode.tip")); // 副本模式

        var currentPos = _combatRoutine.PartyPosition;
        var currentPosIsOverride = _combatRoutine.PartyPositionOverride.HasValue;
        SettingRow.Combo("pol-party-pos", SettingSearch.Label("combat.party_position.label"),
            StatusCapsule.PartyPositionQuickLabel(currentPos, currentPosIsOverride), _drawCurrentPartyPositionOptions,
            description: App.Loc("combat.party_position.tip")); // 队内位置

        var currentJob = ResolveCurrentJob();
        var prefPreview = currentJob is { } activeJob
            ? StatusCapsule.PartyPositionCodeLabel(_combatRoutine.GetPreferredPartyPosition(activeJob))
            : App.Loc("combat.party_position.none"); // 未指定
        SettingRow.Combo("pol-job-pos", SettingSearch.Label("combat.party_position.pref_label"),
            prefPreview, _drawCurrentJobPrefPositionOptions,
            description: App.Loc("combat.party_position.pref_tip"),
            enabled: currentJob.HasValue); // 当前职业偏好位置

        if (SettingSearch.Seeking && (SettingSearch.IsTarget(CombatSearchItems.AllJobs)
            || SettingSearch.Target?.StartsWith("job.name.", StringComparison.Ordinal) == true))
            ImGui.SetNextItemOpen(true);
        UiLayout.TreeNode($"{SettingSearch.Label(CombatSearchItems.AllJobs)}##combat-party-position-all", _drawAllJobPartyPositions); // 全部职业偏好位置

        UiLayout.Divider();
        DrawFrameworkToggleRow(FrameworkCombatToggle.AutoMitigation);
        DrawFrameworkToggleRow(FrameworkCombatToggle.AutoInterrupt);
        DrawFrameworkToggleRow(FrameworkCombatToggle.Burst);
        DrawFrameworkToggleRow(FrameworkCombatToggle.Aoe);
        DrawFrameworkToggleRow(FrameworkCombatToggle.AutoPotion);

        if (SettingRow.Toggle("pol-save-burst", SettingSearch.Label("combat.dungeon_save_burst"), _combatRoutine.IsDungeonSaveBurstEnabled, out var nextSaveBurst,
                description: App.Loc("combat.dungeon_save_burst_hint"))) // 副本道中保留爆发
        {
            _combatRoutine.IsDungeonSaveBurstEnabled = nextSaveBurst;
        }
    }

    private void DrawFrameworkToggleRow(FrameworkCombatToggle toggle, string? overrideBadge = null)
    {
        if (SettingRow.Toggle($"fw-{toggle.LabelKey}", SettingSearch.Label(toggle.LabelKey), toggle.Read(_combatRoutine), out var nextValue,
                description: App.Loc(toggle.DescriptionKey),
                badge: overrideBadge,
                badgeColor: overrideBadge is not null ? UiColors.Warning : null))
            toggle.Write(_combatRoutine, nextValue);
    }

    private void DrawDutyModeOptions()
    {
        var current = _combatRoutine.DutyMode;
        for (var i = 0; i < DutyModes.Length; i++)
        {
            var mode = DutyModes[i];
            if (UiSelect.Selectable(StatusCapsule.DutyModeOptionLabel(mode), mode == current))
                _combatRoutine.DutyMode = mode;
        }
    }

    private JobId? ResolveCurrentJob()
        => _rotationManager.CurrentJob ?? _combatRoutine.Snapshot?.LastFrame.Player.JobId;

    private void DrawCurrentPartyPositionOptions()
    {
        var currentOverride = _combatRoutine.PartyPositionOverride;
        var currentJob = ResolveCurrentJob();
        var preferred = currentJob is { } job
            ? _combatRoutine.GetPreferredPartyPosition(job)
            : _combatRoutine.PartyPosition;

        if (UiSelect.Selectable(StatusCapsule.PartyPositionDefaultOptionLabel(preferred), currentOverride is null))
            _combatRoutine.PartyPositionOverride = null;

        UiLayout.Divider();
        for (var i = 0; i < StatusCapsule.AllPartyPositions.Length; i++)
        {
            var pos = StatusCapsule.AllPartyPositions[i];
            using var id = ImRaii.PushId(i);
            if (UiSelect.Selectable(pos.ToShortCode(), currentOverride == pos))
                _combatRoutine.PartyPositionOverride = pos;
        }
    }

    private void DrawCurrentJobPrefPositionOptions()
    {
        if (ResolveCurrentJob() is not { } job)
            return;

        DrawJobPreferredPositionOptions(job);
    }

    private void DrawJobPreferredPositionOptions(JobId job)
    {
        var hasCustom = _combatRoutine.HasCustomPreferredPartyPosition(job);
        var builtIn = PartyPositionDefaults.For(job);
        var effectivePref = _combatRoutine.GetPreferredPartyPosition(job);

        if (UiSelect.Selectable(App.Loc("combat.party_position.pref_builtin", builtIn.ToShortCode()), !hasCustom)) // 恢复内置默认 ({0})
            _combatRoutine.SetPreferredPartyPosition(job, null);

        UiLayout.Divider();
        for (var i = 0; i < StatusCapsule.AllPartyPositions.Length; i++)
        {
            var pos = StatusCapsule.AllPartyPositions[i];
            using var id = ImRaii.PushId(i);
            if (UiSelect.Selectable(pos.ToShortCode(), hasCustom && effectivePref == pos))
                _combatRoutine.SetPreferredPartyPosition(job, pos);
        }
    }

    private void DrawAllJobPartyPositions()
    {
        var jobs = PartyPositionDefaults.AllCombatJobs;
        if (ScaledButton.Draw($"{App.Loc("combat.party_position.reset_all")}##combat-party-position-reset-all")) // 全部恢复默认
        {
            for (var i = 0; i < jobs.Count; i++)
                _combatRoutine.SetPreferredPartyPosition(jobs[i], null);
        }

        UiLayout.Spacer();
        // 按 4 栏职能表紧凑排布（坦克 / 治疗 / 近战 / 远程），一屏看完 23 职业。
        var tanks = new List<JobId>(4);
        var healers = new List<JobId>(4);
        var melee = new List<JobId>(6);
        var ranged = new List<JobId>(8);
        for (var i = 0; i < jobs.Count; i++)
        {
            var job = jobs[i];
            var def = PartyPositionDefaults.For(job);
            if (def is PartyPosition.MT or PartyPosition.ST)
                tanks.Add(job);
            else if (def is PartyPosition.H1 or PartyPosition.H2)
                healers.Add(job);
            else if (def is PartyPosition.D1 or PartyPosition.D2)
                melee.Add(job);
            else
                ranged.Add(job);
        }

        using var table = ImRaii.Table("##job-pos-grid", 4, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.BordersInnerV);
        if (!table)
            return;

        ImGui.TableSetupColumn(App.Loc("combat.role_tank"));   // 坦克
        ImGui.TableSetupColumn(App.Loc("combat.role_healer")); // 治疗
        ImGui.TableSetupColumn(App.Loc("combat.role_melee"));  // 近战
        ImGui.TableSetupColumn(App.Loc("combat.role_ranged")); // 远程
        ImGui.TableHeadersRow();

        var maxRows = Math.Max(Math.Max(tanks.Count, healers.Count), Math.Max(melee.Count, ranged.Count));
        for (var row = 0; row < maxRows; row++)
        {
            ImGui.TableNextRow();
            DrawRolePosCell(tanks, row);
            DrawRolePosCell(healers, row);
            DrawRolePosCell(melee, row);
            DrawRolePosCell(ranged, row);
        }
    }

    private void DrawRolePosCell(List<JobId> list, int index)
    {
        ImGui.TableNextColumn();
        if (index >= list.Count)
            return;

        var job = list[index];
        if (SettingSearch.Target is not null && JobLocalization.GetKey(job) is { } key)
            SettingSearch.Mark(key);
        var pref = _combatRoutine.GetPreferredPartyPosition(job);
        var jobName = JobLocalization.GetDisplayName(job);
        using var id = ImRaii.PushId((int)job);
        UiText.Disabled(jobName);
        ImGui.SetNextItemWidth(-1f);
        UiSelect.Combo("##pos", StatusCapsule.PartyPositionCodeLabel(pref), () => DrawJobPreferredPositionOptions(job));
    }

    private void DrawFrameworkToggle(FrameworkCombatToggle toggle)
    {
        ConfigCheckbox.Draw(App.Loc(toggle.LabelKey), toggle.Read(_combatRoutine), value => // 框架开关名称
            toggle.Write(_combatRoutine, value));
        UiTooltip.ForLast(App.Loc(toggle.DescriptionKey)); // 框架开关说明
    }

    private void SaveConfiguration() => _configuration.Save(_pluginInterface);
}
