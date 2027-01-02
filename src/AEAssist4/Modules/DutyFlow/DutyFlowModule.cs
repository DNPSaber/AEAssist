using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Text;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.ContentPacks.UI;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.Framework.Windows;
using AEAssist4.ImGuiEx.Automation;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface.Utility;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;

namespace AEAssist4.DutyFlow;

/// <summary>纯 JSON 副本流程与自动进退本设置页（分运行与配置、录制与调试、配置仓库三页签）。</summary>
internal sealed partial class DutyFlowModule : IModule
{
    private const float FormComboWidth = 280f;
    private const float RunCountInputWidth = 96f;
    private const float ResumeComboWidth = 240f;
    private const float ManualNodeComboWidth = 260f;
    private const float DutyListHeight = 240f;
    private const float TraceScrollHeight = 180f;
    private const float FoodIconSize = 24f;
    private const long FoodRefreshIntervalMs = 2_000;
    private const int ExpansionTabCount = 7;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IPlayerState? _loopPlayer;
    private readonly ICommandManager? _commandManager;
    private readonly DutyFlowService _service;
    private readonly MovementArbiter _movementArbiter;
    private readonly IMemApiData _data;
    private readonly IMemApiAction _action;
    private readonly IMemApiIcon _icons;
    private readonly IMemApiTextures _textures;
    private readonly IClock _clock;
    private readonly MacroNavexController? _navex;
    private readonly DutyFlowTraceBuffer? _trace;
    private readonly DutyFlowRecorder? _recorder;
    private readonly DutyFlowStudioLauncher? _studioLauncher;
    private readonly ILocalization? _localization;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly IMemApiNavigation? _navigation;
    private readonly StudioToolsService? _studioTools;
    private readonly TrustRepositoryPanel _repositoryPanel;

    private readonly string[] _tabLabels = new string[3];
    private readonly string[] _modeTabLabels = new string[2];
    private readonly string[] _expansionTabLabels = new string[ExpansionTabCount];
    private readonly Card _coreCard;
    private readonly Card _planCard;
    private readonly Card _maintenanceCard;
    private readonly Card _optionsCard;
    private readonly Card _recorderCard;
    private readonly Card _manualControlCard;
    private readonly Card _diagCard;
    private readonly Card _traceCard;

    private readonly Action _drawFoodOptions;
    private readonly Action _drawEntryModeOptions;
    private readonly Action _drawMovementModeOptions;
    private readonly Action _drawDutyList;
    private readonly Action _drawResumeModeOptions;
    private readonly Action _drawManualNodeOptions;
    private readonly Func<byte, int, string> _formatExpansionHeader;
    private readonly Func<DutyFlowDocument, string> _formatModeTags;
    private readonly DutyFlowExpansionCatalog _dutyCatalog = new();
    private readonly List<string> _modeTagScratch = new(4);
    private readonly List<FoodItemInfo> _ownedFoods = [];
    private readonly HashSet<uint> _ownedItemIdsScratch = [];
    private readonly Dictionary<uint, (FoodItemInfo Item, string Label)> _foodItemLabels = [];
    private readonly DutyFlowTraceEntry[] _traceScratch = new DutyFlowTraceEntry[DutyFlowTraceBuffer.Capacity];

    private DutyFlowExpansionCatalog.LabelFormatter _labelFormatter;
    private string? _cachedUiLanguage;
    private string _cachedSearchHint = string.Empty;
    private string _cachedEmptyLabel = string.Empty;
    private string _cachedLoadingLabel = string.Empty;
    private string _cachedNoFlowTag = string.Empty;
    private string _cachedSupportTag = string.Empty;
    private string _cachedTrustTag = string.Empty;
    private string _cachedFinderTag = string.Empty;
    private string _cachedTpTag = string.Empty;
    private string _cachedSourceBuiltInLabel = string.Empty;
    private string _cachedSourceCustomLabel = string.Empty;
    private string _cachedCandToggleLabel = string.Empty;
    private string _cachedCandAddHint = string.Empty;
    private string _cachedCandRemoveHint = string.Empty;
    private string _cachedFilterFlowLabel = string.Empty;
    private string _cachedFilterModeLabel = string.Empty;
    private string _cachedEntryModeLabel = string.Empty;
    private string _cachedRuns1Label = string.Empty;
    private string _cachedRuns3Label = string.Empty;
    private string _cachedRuns5Label = string.Empty;
    private string _cachedRunsInfLabel = string.Empty;
    private int _cachedProgressCur = -1;
    private int _cachedProgressTotal = -1;
    private string _cachedProgressOverlay = string.Empty;
    private int _cachedFreeCompletedRuns = -1;
    private int _cachedFreeTargetRuns = -1;
    private string _cachedFreeRunsMetricText = string.Empty;
    private string _cachedActivePreview = string.Empty;
    private DutySelectionMode _cachedPreviewMode;
    private uint _cachedPreviewTerritoryId;
    private uint _cachedPreviewConditionId;
    private string _cachedPreviewDutyKey = string.Empty;
    private string _cachedPreviewSourceId = string.Empty;
    private int _cachedPreviewCandidateCount = -1;
    private string? _cachedPreviewLang;
    private int _cachedPreviewFlowsCount = -1;
    private IReadOnlyList<DutyFlowDocument>? _cachedPreviewFlowsRef;
    private int _cachedPreviewSourceVersion = -1;
    private bool _hasRefreshedPreview;
    private int _selectedSourceTabIndex;
    private int _selectedExpansionTabIndex;
    private string _dutySearchQuery = string.Empty;
    private IReadOnlyList<DutyFlowSourceGroup> _sourceGroups = [];
    private int _sourceGroupsVersion = -1;
    private string[] _sourceTabLabels = [];
    private string?[] _sourceTabTooltips = [];
    private string[] _sourceBadgeNames = [];
    private string?[] _sourceBadgeTooltips = [];
    private readonly Dictionary<string, (string Display, string? Tooltip)> _orphanSourceLabelCache = new(StringComparer.OrdinalIgnoreCase);
    private string _cachedSourceTabLang = string.Empty;

    private string? _cachedFoodEntryTemplate;
    private bool _changed;
    private bool _hasRefreshedOwnedFoods;
    private long _nextFoodRefreshMs;
    private uint _cachedFoodPreviewItemId;
    private string? _cachedFoodPreviewLang;
    private string _cachedFoodPreviewText = string.Empty;
    private bool _filterOnlyWithFlow = true;
    private bool _filterMatchEntryMode = true;
    private string? _studioLaunchError;
    private bool _editorOpenFailed;
    private string? _controlFeedback;
    private bool _controlFeedbackIsError;
    private DutyFlowResumeMode _selectedResumeMode = DutyFlowResumeMode.ByOriginalNodeId;
    private int _selectedManualNodeIndex;
    private IReadOnlyList<DutyFlowDocument> _availableFlows = [];
    private int _availableFlowsVersion = -1;

    /// <summary>构造副本流程设置模块。</summary>
    public DutyFlowModule(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        DutyFlowService service,
        MovementArbiter movementArbiter,
        IMemApiData data,
        IMemApiAction action,
        IMemApiIcon icons,
        IMemApiTextures textures,
        IClock clock,
        MacroNavexController? navex = null,
        DutyFlowTraceBuffer? trace = null,
        DutyFlowRecorder? recorder = null,
        DutyFlowStudioLauncher? studioLauncher = null,
        ILocalization? localization = null,
        RuntimePathLayout? pathLayout = null,
        IMemApiNavigation? navigation = null,
        StudioToolsService? studioTools = null,
        DutyFlowRepositoryService? repositoryService = null,
        MainWindow? mainWindow = null,
        ICommandManager? commandManager = null,
        IContentPackInstallService? packInstaller = null,
        IPlayerState? loopPlayer = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _commandManager = commandManager;
        _loopPlayer = loopPlayer;
        _service = service;
        _movementArbiter = movementArbiter;
        _data = data;
        _action = action;
        _icons = icons;
        _textures = textures;
        _clock = clock;
        _navex = navex;
        _trace = trace;
        _recorder = recorder;
        _studioLauncher = studioLauncher;
        _localization = localization;
        _pathLayout = pathLayout;
        _navigation = navigation;
        _studioTools = studioTools;
        _repositoryPanel = new TrustRepositoryPanel(repositoryService, clock, pathLayout, packInstaller);
        _ = mainWindow;

        _coreCard = new Card { Id = "dutyflow_core_card", ContentsAction = DrawCoreCardContent };
        _planCard = new Card { Id = "dutyflow_plan_card", ContentsAction = DrawPlanCardContent };
        _maintenanceCard = new Card { Id = "dutyflow_maintenance_card", ContentsAction = DrawMaintenanceCardContent };
        _optionsCard = new Card { Id = "dutyflow_options_card", ContentsAction = DrawOptionsCardContent };
        _recorderCard = new Card { Id = "dutyflow_recorder_card", ContentsAction = DrawRecorderCardContent };
        _manualControlCard = new Card { Id = "dutyflow_manual_control_card", ContentsAction = DrawManualControlCardContent };
        _diagCard = new Card { Id = "dutyflow_diag_card", ContentsAction = DrawDiagnosticsCardContent };
        _traceCard = new Card { Id = "dutyflow_trace_card", ContentsAction = DrawTraceCardContent };
        InitializeAutoLevelCard();
        _repositoryPanel.InitializeRepositoryTabCards();

        _drawFoodOptions = DrawFoodOptions;
        _drawEntryModeOptions = DrawEntryModeOptions;
        _drawMovementModeOptions = DrawMovementModeOptions;
        _drawDutyList = DrawDutyList;
        _drawResumeModeOptions = DrawResumeModeOptions;
        _drawManualNodeOptions = DrawManualNodeOptions;
        _formatExpansionHeader = FormatExpansionHeader;
        _formatModeTags = BuildModeTags;
    }

    /// <inheritdoc />
    public ModuleInfo Info { get; } = new("dutyflow", "module.dutyflow", ModuleOrder.DutyFlow); // 副本流程

    private int _activeTab;

    public void SelectTab(int tab) => _activeTab = Math.Clamp(tab, 0, _tabLabels.Length - 1);

    /// <inheritdoc />
    public void DrawContent()
    {
        _changed = false;

        PageScaffold.DrawHeader(App.Loc("module.dutyflow"), App.Loc("dutyflow.subtitle")); // 副本流程 / 按纯 JSON 流程自动进出副本、寻路推进与战备维护。

        if (!CanMoveInCurrentMode())
        {
            UiBanner.Warning(App.Loc("dutyflow.navex_missing")); // 未检测到导航插件 Navex，副本流程无法启动。请先安装并启用 Navex。
            UiLayout.Spacer();
        }

        _tabLabels[0] = App.Loc("dutyflow.tab_general"); // 运行与配置
        _tabLabels[1] = App.Loc("dutyflow.tab_debug"); // 录制与调试
        _tabLabels[2] = App.Loc("dutyflow.tab_repositories"); // 配置仓库

        SegmentedTabs.Draw("##dutyflow-tabs", _tabLabels, ref _activeTab);
        // 切页签时下面的内容淡入并滑到位。
        using var page = UiLayout.PageEnter("##dutyflow-page", _activeTab);
        UiLayout.Spacer();

        if (_activeTab == 0)
        {
            var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
            EnsureDutySelectorLocalization(lang);
            RequestSyncAvailableFlows(forceReload: false);

            _coreCard.Draw();
            _planCard.Draw();
            var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
            if (runPlan.SelectionMode != DutySelectionMode.SpecificDuty)
                DrawAutoLevelPoolCollapsibleCard(runPlan, lang);
            _maintenanceCard.Draw();
            _optionsCard.Draw();
        }
        else if (_activeTab == 1)
        {
            if (_recorder is not null)
                _recorderCard.Draw();
            _manualControlCard.Draw();
            _diagCard.Draw();
            _traceCard.Draw();
        }
        else
        {
            _repositoryPanel.DrawRepositoriesTabContent();
        }

        if (_changed)
        {
            _configuration.DutyFlow.Normalize();
            _configuration.Save(_pluginInterface);
        }
    }

    /// <inheritdoc />
    public void OnSelected()
    {
        RequestSyncAvailableFlows(forceReload: false);
    }

    /// <inheritdoc />
    public void OnDeselected() { }

    private bool IsNavexAvailable() => _navigation?.IsAvailable ?? false;

    internal bool CanMoveInCurrentMode() =>
        _configuration.DutyFlow.MovementMode == DutyFlowMovementMode.SetPos || IsNavexAvailable();

    // ── 页签 0：运行与配置 ──

    private void DrawCoreCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var enabled = settings.Enabled;
        var isPaused = _service.IsPaused;
        var canMove = CanMoveInCurrentMode();
        var accent = UiColors.Accent();
        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        var isFreeMode = runPlan.SelectionMode == DutySelectionMode.SpecificDuty;

        var stateLabel = DutyFlowUiLabels.CycleStateLabel(_service.CycleState, isPaused);
        var stateColor = DutyFlowUiLabels.CycleStateColor(_service.CycleState, isPaused);
        _service.ReadLivePlayerStats(out var playerLevel, out var playerIlvl);

        // 标题行：左侧标题 + 运行状态徽章 + 实时等级/装等徽章。
        UiText.Label(App.Loc("dutyflow.core_card")); // 运行与控制
        UiLayout.SameLine();
        StatusBadge.Draw(stateLabel, stateColor, id: "df-cycle-state");
        UiLayout.SameLine();
        StatusBadge.Draw(GetCachedPlayerStatsBadge(playerLevel, playerIlvl, lang), UiColors.Info, id: "df-core-player-stats");

        UiLayout.Divider();

        // 主操作行：左对齐紧贴标题与分隔线下方，方便快速启停与控制。
        if (!enabled)
        {
            var startLabel = App.Loc("dutyflow.action.start"); // 启动流程
            var canStart = canMove && (isFreeMode || !runPlan.LevelJobQueueEnabled || runPlan.LevelJobs.Count > 0);
            var startKind = canStart ? IslandButtonKind.Primary : IslandButtonKind.Bordered;
            var startColor = canStart ? UiColors.StateRunning : accent;

            if (IslandButton.Draw("##df-start", startLabel, startKind, startColor, enabled: canStart))
            {
                _service.StartCycle();
                _controlFeedback = null;
                _changed = true;
            }
            SettingSearch.MarkLastItem("dutyflow.enabled");
            UiTooltip.ForLast(App.Loc("dutyflow.enabled_hint")); // 开启后按下方副本计划自动排本、进本推进并完成战备维护；未开启时零开销。

            if (_service.LastInDuty)
            {
                UiLayout.SameLine();
                if (IslandButton.Draw("##df-core-reload", App.Loc("dutyflow.action.reload"), IslandButtonKind.Bordered, accent, enabled: canMove)) // 重载继续
                {
                    var ok = _service.ReloadAndResume(_selectedResumeMode, _selectedManualNodeIndex, out var msg);
                    _controlFeedback = msg;
                    _controlFeedbackIsError = !ok;
                    RequestSyncAvailableFlows(forceReload: false);
                }
            }
        }
        else
        {
            var pauseLabel = isPaused
                ? App.Loc("dutyflow.action.resume") // 继续
                : App.Loc("dutyflow.action.pause"); // 暂停
            var pauseKind = isPaused ? IslandButtonKind.Primary : IslandButtonKind.Chip;
            var pauseColor = isPaused ? UiColors.StateRunning : UiColors.StatePaused;

            if (IslandButton.Draw("##df-core-pause", pauseLabel, pauseKind, pauseColor, enabled: !isPaused || canMove))
            {
                if (isPaused)
                    _service.ResumeCycle();
                else
                    _service.PauseCycle();
                _controlFeedback = null;
            }
            SettingSearch.MarkLastItem("dutyflow.enabled");

            UiLayout.SameLine();
            if (IslandButton.Draw("##df-core-abort", App.Loc("dutyflow.action.abort"), IslandButtonKind.Outline, UiColors.Error)) // 中止
            {
                _service.AbortCycle();
                _controlFeedback = App.Loc("dutyflow.feedback.aborted"); // 已原地中止（未退本）
                _controlFeedbackIsError = false;
                _changed = true;
            }

            UiLayout.SameLine();
            if (IslandButton.Draw("##df-core-reload", App.Loc("dutyflow.action.reload"), IslandButtonKind.Bordered, accent, enabled: canMove)) // 重载继续
            {
                var ok = _service.ReloadAndResume(_selectedResumeMode, _selectedManualNodeIndex, out var msg);
                _controlFeedback = msg;
                _controlFeedbackIsError = !ok;
                RequestSyncAvailableFlows(forceReload: false);
            }
        }

        UiLayout.Spacer();

        // 实时状态指标带（当前副本、升级目标或轮次进度、移动控制与节点进度条）
        var scale = ImGuiHelpers.GlobalScale;
        var metricGap = UiColors.SpaceLg * scale;
        var dutyName = ResolveActiveDutySummary(runPlan);
        MetricGrid.MetricRow(App.Loc("dutyflow.metric_duty"), dutyName); // 当前副本：

        if (isFreeMode)
        {
            var runsLabel = App.Loc("dutyflow.free_runs_metric"); // 轮次进度：
            var runsVal = GetCachedFreeRunsMetric(_service.CompletedRuns, runPlan.TargetRunCount);
            if (CanPlaceNextMetricOnSameLine(runsLabel, runsVal, metricGap))
                UiLayout.SameLine(0f, metricGap);
            MetricGrid.MetricRow(runsLabel, runsVal);
        }
        else
        {
            var goalLabel = App.Loc("dutyflow.auto_level_goal_metric"); // 升级目标：
            var goalVal = GetCachedAutoLevelGoalMetric(playerLevel, _service.CurrentLevelTarget(runPlan), lang, out var goalColor);
            if (CanPlaceNextMetricOnSameLine(goalLabel, goalVal, metricGap))
                UiLayout.SameLine(0f, metricGap);
            MetricGrid.MetricRow(goalLabel, goalVal, goalColor);
        }

        var owner = _movementArbiter.Owner;
        var moveLabel = App.Loc("dutyflow.metric_movement"); // 移动控制：
        var moveVal = MovementOwnerLabels.Label(owner);
        if (CanPlaceNextMetricOnSameLine(moveLabel, moveVal, metricGap))
            UiLayout.SameLine(0f, metricGap);
        MetricGrid.MetricRow(moveLabel, moveVal, MovementOwnerLabels.Color(owner));

        DrawLevelJobProgress(runPlan);
        var totalNodes = _service.TotalNodes;
        var currentNode = _service.CurrentNodeIndex;
        if (totalNodes > 0)
        {
            var progress = Math.Clamp((float)currentNode / totalNodes, 0f, 1f);
            MetricGrid.ProgressRow(
                App.Loc("dutyflow.metric_progress"), // 节点进度：
                progress,
                GetCachedProgressOverlay(currentNode, totalNodes),
                barLogicalWidth: 180f,
                fillColor: isPaused ? UiColors.StatePaused : accent);
        }

        // 上下文告警与反馈横幅（仅在触发时展示，保持常态零噪音）
        if (settings.MovementMode == DutyFlowMovementMode.SetPos)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("dutyflow.setpos_warning_desc")); // 已启用 SetPos 传送：仅副本内生效，主城修理仍步行，请注意风险。
        }
        else if (IsSelectedFlowRequiringDirectTeleport(runPlan, out var isAutoLevelSetPos))
        {
            UiLayout.Spacer();
            UiBanner.Warning(isAutoLevelSetPos
                ? App.Loc("dutyflow.auto_level_requires_setpos_desc") // 当前可用练级流程需要直接传送（SetPos）移动模式，请在下方切换为 SetPos。
                : App.Loc("dutyflow.requires_setpos_desc")); // 当前选中的流程需要直接传送（SetPos）移动模式，请在下方切换为 SetPos 后再启动。
        }

        if (enabled
            && settings.MovementMode == DutyFlowMovementMode.Navex
            && _service.CycleState == DutyCycleState.RunningDuty
            && _navex is { Status: MacroNavigationStatus.Failed, ConsecutiveFailures: >= 2 })
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("dutyflow.warn_navex_failed", _navex.ConsecutiveFailures, _navex.LastPathStatus)); // 寻路失败：当前目标节点不可达，已连续重试 {0} 次（状态码 {1}）
        }

        if (_service.FoodIssue == DutyFoodIssue.NotOwned)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("dutyflow.food_not_owned")); // 背包里没有所选食物，本次未进食
        }
        else if (_service.FoodIssue == DutyFoodIssue.NotConfirmed)
        {
            UiLayout.Spacer();
            UiBanner.Warning(App.Loc("dutyflow.food_not_confirmed")); // 没能吃上所选食物，本次未进食
        }

        if (_service.ErrorDetail.Length > 0)
        {
            UiLayout.Spacer();
            if (_service.FailedLevelJob is { } failedJob && _service.LevelJobIssues.ContainsKey(failedJob.JobId))
            {
                UiBanner.Error(_service.SkipUnavailableLevelJobs
                    ? App.Loc("dutyflow.jobs.none_available_hint") // 上次运行已停止，没有可继续练级的职业。
                    : App.Loc("dutyflow.jobs.last_stopped_hint")); // 上次运行因职业异常停止。
                DrawLevelJobIssues();
            }
            else
            {
                if (_service.FailedLevelJob is { } job)
                    UiBanner.Error(App.Loc("dutyflow.jobs.failure_hint", LevelJobName(job))); // 换职未完成
                UiBanner.Error(App.Loc("dutyflow.stopped_reason", _service.ErrorDetail)); // 停止原因：{0}
            }
        }

        if (!string.IsNullOrEmpty(_controlFeedback))
        {
            UiLayout.Spacer();
            if (_controlFeedbackIsError)
                UiBanner.Error(_controlFeedback);
            else
                UiBanner.Info(_controlFeedback);
        }
    }

    private void DrawPlanCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var enabled = settings.Enabled;
        var isPaused = _service.IsPaused;
        var accent = UiColors.Accent();
        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";

        UiText.Label(App.Loc("dutyflow.plan_card")); // 副本计划
        if (enabled)
        {
            UiLayout.SameLine();
            if (isPaused)
                StatusBadge.Info(App.Loc("dutyflow.badge_paused_editable")); // 暂停可编辑
            else
                StatusBadge.Warning(App.Loc("dutyflow.badge_locked")); // 运行中已锁定
        }
        UiLayout.Divider();

        // 暂停时解锁全部参数，允许修改后点「重载继续」。
        using (UiLayout.Disabled(enabled && !isPaused))
        {
            var modeTab = runPlan.SelectionMode == DutySelectionMode.SpecificDuty ? 1 : 0;
            var prevModeTab = modeTab;
            SegmentedTabs.Draw("##df-mode-tabs", _modeTabLabels, ref modeTab);
            SettingSearch.MarkLastItem("dutyflow.mode_auto_level");
            SettingSearch.MarkLastItem("dutyflow.mode_free");
            if (modeTab != prevModeTab)
            {
                runPlan.SelectionMode = modeTab == 1 ? DutySelectionMode.SpecificDuty : DutySelectionMode.AutoByLevel;
                _changed = true;
                _hasRefreshedPreview = false;
                _hasAutoPreviewCache = false;
            }

            UiLayout.Spacer();

            // 自动升级和自由模式共用入口、退本延迟与副本内开箱设置。
            SettingSearch.Mark("dutyflow.entry_mode");
            using (UiLayout.WithLabeledItemWidth(FormComboWidth, _cachedEntryModeLabel))
                UiSelect.Combo(_cachedEntryModeLabel, EntryModeLabel(runPlan.EntryMode), _drawEntryModeOptions); // 入口方式

            runPlan.ExitDutyDelaySec = LoopNumber("dutyflow.loop.exit", runPlan.ExitDutyDelaySec, 0, 30);
            UiText.Label(App.Loc("dutyflow.chests.title")); // 副本内开箱
            var chestHint = App.Loc("dutyflow.chests_hint"); // 可分别开启首领场地内的宝箱和沿途可达的其他宝箱。无需额外插件，不影响掷骰规则。
            UiTooltip.ForLast(chestHint);
            InlineLoopControl(App.Loc("dutyflow.chests.boss")); // Boss 宝箱
            runPlan.OpenBossChests = LoopFlag("dutyflow.chests.boss", runPlan.OpenBossChests);
            UiTooltip.ForLast(chestHint);
            InlineLoopControl(App.Loc("dutyflow.chests.non_boss")); // 非 Boss 宝箱
            runPlan.OpenNonBossChests = LoopFlag("dutyflow.chests.non_boss", runPlan.OpenNonBossChests);
            UiTooltip.ForLast(chestHint);
            UiLayout.Spacer();
            UiLayout.Divider();
            UiLayout.Spacer();

            using var modePage = UiLayout.PageEnter("##df-mode-page", modeTab);
            if (modeTab == 0)
                DrawAutoLevelModeSection(runPlan, lang, accent);
            else
                DrawFreeModeSection(runPlan, lang, accent);
        }
    }

    private void DrawMaintenanceCardContent()
    {
        var settings = _configuration.DutyFlow;
        using (UiLayout.Disabled(settings.Enabled && !_service.IsPaused))
            DrawLoopSettings(settings.GetActiveRunPlan(), _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN");
    }

    private void DrawFreeModeSection(DutyRunPlan runPlan, string lang, Vector4 accent)
    {
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("dutyflow.free_mode_desc")); // 选择单个目标副本并按设定次数重复运行。

        UiLayout.Spacer();

        // 已选副本摘要
        var hasSelected = runPlan.TargetTerritoryId != 0u || !string.IsNullOrWhiteSpace(runPlan.TargetDutyKey);
        var selectedText = hasSelected
            ? GetCachedDutyPreview(runPlan, lang)
            : App.Loc("dutyflow.free_none_selected"); // 请在下方选择一个副本
        UiText.Disabled(App.Loc("dutyflow.free_selected_label")); // 已选副本：
        UiLayout.SameLine();
        StatusBadge.Draw(selectedText, hasSelected ? UiColors.Info : UiColors.Warning, id: "df-free-selected");
        if (hasSelected && _sourceGroups.Count > 1)
        {
            var selectedSrcTip = ResolveSourceTooltipById(runPlan.TargetSourceId);
            if (!string.IsNullOrEmpty(selectedSrcTip))
                UiTooltip.ForLast(selectedSrcTip);
        }

        UiLayout.Spacer();

        // 重复次数输入 + 快捷档位胶囊（1次 / 3次 / 5次 / 无限）
        var runCount = runPlan.TargetRunCount;
        var runCountLabel = SettingSearch.Label("dutyflow.run_count"); // 运行次数（0 = 无限）
        using (UiLayout.WithLabeledItemWidth(RunCountInputWidth, runCountLabel))
        {
            if (UiInput.DigitsInt(runCountLabel, ref runCount, 0, DutyRunPlan.MaxTargetRunCount))
            {
                runPlan.TargetRunCount = runCount;
                _changed = true;
            }
        }

        DrawRunCountChip("##df-runs-1", _cachedRuns1Label, 1, runPlan, accent, firstChip: true);
        DrawRunCountChip("##df-runs-3", _cachedRuns3Label, 3, runPlan, accent, firstChip: false);
        DrawRunCountChip("##df-runs-5", _cachedRuns5Label, 5, runPlan, accent, firstChip: false);
        DrawRunCountChip("##df-runs-inf", _cachedRunsInfLabel, 0, runPlan, accent, firstChip: false);

        UiLayout.Spacer();
        DrawDutyBrowserFiltersAndList(runPlan, lang, DutyListHeight, _drawDutyList);

        var mismatchWarning = CheckEntryModeMismatch(runPlan);
        if (!string.IsNullOrEmpty(mismatchWarning))
        {
            UiLayout.Spacer();
            UiBanner.Warning(mismatchWarning);
        }
    }

    private void DrawRunCountChip(string id, string label, int targetRuns, DutyRunPlan runPlan, Vector4 accent, bool firstChip)
    {
        var isActive = runPlan.TargetRunCount == targetRuns;
        var kind = isActive ? IslandButtonKind.Primary : IslandButtonKind.Bordered;
        var gap = firstChip ? UiColors.SpaceMd * ImGuiHelpers.GlobalScale : ImGui.GetStyle().ItemSpacing.X;
        var needed = IslandButton.Measure(label, kind).X + gap;
        var remainOnPrevLine = (ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X) - ImGui.GetItemRectMax().X;
        if (remainOnPrevLine >= needed)
            UiLayout.SameLine(0f, gap);

        if (IslandButton.Draw(id, label, kind, accent))
        {
            runPlan.TargetRunCount = targetRuns;
            _changed = true;
        }
    }

    private void DrawDutyBrowserFiltersAndList(DutyRunPlan runPlan, string lang, float listHeightLogical, Action drawList)
    {
        // 存在额外配置（第三方仓库、内容包或自定义目录）时显示来源分组页签；仅内置配置时隐藏。
        EnsureSourceTabLabels(lang);
        if (_sourceGroups.Count > 1 && _sourceTabLabels.Length > 1)
            SegmentedTabs.Draw("##df-source-tabs", _sourceTabLabels, ref _selectedSourceTabIndex, _sourceTabTooltips);

        // 资料片筛选栏（全部 / 2.0 / 3.0 / 4.0 / 5.0 / 6.0 / 7.0）
        SegmentedTabs.Draw("##df-exp-tabs", _expansionTabLabels, ref _selectedExpansionTabIndex);

        // 名称 / 等级 / 标识即时检索
        var searchWidth = MathF.Max(160f * ImGuiHelpers.GlobalScale, ImGui.GetContentRegionAvail().X);
        IslandSearchBox.Draw("##df-duty-search", _cachedSearchHint, ref _dutySearchQuery, searchWidth);

        ConfigCheckbox.Draw(_cachedFilterFlowLabel, ref _filterOnlyWithFlow);
        SettingSearch.MarkLastItem("dutyflow.filter_with_flow");
        if (CanPlaceNextCheckboxOnSameLine(_cachedFilterModeLabel))
            UiLayout.SameLine();
        ConfigCheckbox.Draw(_cachedFilterModeLabel, ref _filterMatchEntryMode);
        SettingSearch.MarkLastItem("dutyflow.filter_match_mode");

        // 仅在数据源、来源分组、筛选条件、搜索词或语言变更时重建缓存列表（首次后台加载中跳过空重建）。
        byte? filterExpansion = _selectedExpansionTabIndex > 0 ? (byte)(_selectedExpansionTabIndex - 1) : null;
        var activeGroup = GetActiveSourceGroup();
        var activeFlows = activeGroup is not null ? activeGroup.Flows : _availableFlows;
        var activeSourceId = activeGroup?.SourceId ?? string.Empty;
        var allowDawnFallback = activeGroup is null || activeGroup.SourceKind == DutyFlowSourceKind.BuiltIn;
        if (!(_service.IsPreviewFlowsLoading && _availableFlows.Count == 0 && _sourceGroups.Count == 0))
        {
            _dutyCatalog.EnsureUpToDate(
                activeFlows,
                _data,
                filterExpansion,
                _filterOnlyWithFlow,
                _filterMatchEntryMode,
                runPlan.EntryMode,
                _dutySearchQuery,
                lang,
                in _labelFormatter,
                activeSourceId,
                allowDawnFallback);
        }

        // 固定高度可滚动分组列表（UiLayout.Child 内含 UiScroll.Flags 与 UiScroll.Begin）
        UiLayout.Child("##df-duty-list", new Vector2(0f, listHeightLogical * ImGuiHelpers.GlobalScale), drawList);
    }

    private void DrawOptionsCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var enabled = settings.Enabled;
        var isPaused = _service.IsPaused;
        var accent = UiColors.Accent();
        var style = ImGui.GetStyle();

        // 标题行：左侧标题，右侧快捷工具按钮（宽度不足自动换行）
        UiText.Label(App.Loc("dutyflow.options_card")); // 移动与显示

        var studioLabel = App.Loc("dutyflow.open_studio"); // 打开流程编辑器
        var openDirLabel = App.Loc("dutyflow.open_flows_dir"); // 打开流程目录
        var refreshLabel = App.Loc("dutyflow.refresh_flows"); // 刷新流程
        var studioW = IslandButton.Measure(studioLabel, IslandButtonKind.Bordered).X;
        var openDirW = IslandButton.Measure(openDirLabel, IslandButtonKind.Bordered).X;
        var refreshW = IslandButton.Measure(refreshLabel, IslandButtonKind.Bordered).X;
        var buttonsW = studioW + style.ItemSpacing.X + openDirW + style.ItemSpacing.X + refreshW;
        if (ImGui.GetContentRegionAvail().X >= buttonsW + style.ItemSpacing.X)
        {
            UiLayout.SameLine();
            var rightAvail = ImGui.GetContentRegionAvail().X;
            if (rightAvail > buttonsW)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + rightAvail - buttonsW);
        }

        if (IslandButton.Draw("##df-open-studio", studioLabel, IslandButtonKind.Bordered, accent))
            LaunchStudio(runPlan);

        UiLayout.SameLine();
        if (IslandButton.Draw("##df-open-flows-dir", openDirLabel, IslandButtonKind.Bordered, accent))
            OpenFlowsDirectory();

        UiLayout.SameLine();
        if (IslandButton.Draw("##df-refresh-flows", refreshLabel, IslandButtonKind.Bordered, accent, enabled: !_service.IsPreviewFlowsLoading))
            RequestSyncAvailableFlows(forceReload: true);

        if (!string.IsNullOrEmpty(_studioLaunchError))
        {
            UiLayout.Spacer();
            var canInstallOrUpdate = _studioTools is not null
                && _studioTools.Snapshot.State is StudioToolsState.NotInstalled or StudioToolsState.Failed or StudioToolsState.UpdateAvailable;
            if (canInstallOrUpdate)
            {
                UiBanner.Warning(_studioLaunchError);
                if (IslandButton.Draw("##df-tools-install", App.Loc("config.tools_install_btn"), IslandButtonKind.Primary, accent)) // 下载编辑器工具
                    _studioTools!.StartInstallOrUpdate();
            }
            else
            {
                UiBanner.Error(_studioLaunchError);
            }
        }

        UiLayout.Divider();

        // 移动方式与 SetPos 选项（停止或暂停时可修改）
        using (UiLayout.Disabled(enabled && !isPaused))
        {
            var moveModeLabel = SettingSearch.Label("dutyflow.movement_mode"); // 移动方式
            using (UiLayout.WithLabeledItemWidth(FormComboWidth, moveModeLabel))
                UiSelect.Combo(moveModeLabel, MovementModeLabel(settings.MovementMode), _drawMovementModeOptions);
            UiTooltip.ForLast(App.Loc("dutyflow.movement_mode_hint")); // 选择副本内移动方式：默认 Navex 导航寻路，或改用 SetPos 直接传送至路点。

            if (settings.MovementMode == DutyFlowMovementMode.SetPos)
            {
                var cooldownSec = settings.SetPosCooldownSec;
                var cooldownLabel = SettingSearch.Label("dutyflow.setpos_cooldown"); // 传送间隔（秒）
                using (UiLayout.WithLabeledItemWidth(FormComboWidth, cooldownLabel))
                {
                    if (UiInput.SliderFloat(
                        cooldownLabel,
                        ref cooldownSec,
                        DutyFlowSettings.MinSetPosCooldownSec,
                        DutyFlowSettings.MaxSetPosCooldownSec,
                        "%.2f s"))
                    {
                        settings.SetPosCooldownSec = cooldownSec;
                        _changed = true;
                    }
                }
                UiTooltip.ForLast(App.Loc("dutyflow.setpos_cooldown_hint")); // 两次 SetPos 传送之间的最小间隔，默认 0.25 秒。

                var pullNpc = settings.SetPosPullNpc;
                if (ConfigCheckbox.Draw(SettingSearch.Label("dutyflow.setpos_pull_npc"), ref pullNpc)) // 传送拉取亲信 NPC
                {
                    settings.SetPosPullNpc = pullNpc;
                    _changed = true;
                }
                UiTooltip.ForLast(App.Loc("dutyflow.setpos_pull_npc_hint")); // 传送至道中或首领点位前先高空悬停拉取滞后的亲信 NPC，待队友靠近或超时后再落地接敌。仅对常规流程生效，自带传送等待的直接传送流程由流程自行编排。

                if (IsSelectedOrActiveFlowRequiringDirectTeleport(runPlan))
                {
                    using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                        UiText.Wrapped(App.Loc("dutyflow.setpos_pull_npc_direct_tp_desc")); // 当前流程自带直接传送等待编排，不会重复触发自动高空拉取。
                }
            }
        }

        UiLayout.Spacer();

        // 画面与调试显示开关
        var showOverlay = settings.ShowInDutyOverlay;
        if (ConfigCheckbox.Draw(SettingSearch.Label("dutyflow.show_overlay"), ref showOverlay)) // 显示副本内精简浮层
        {
            settings.ShowInDutyOverlay = showOverlay;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("dutyflow.show_overlay_hint")); // 在副本内或运行期间显示紧凑的浮岛状态卡，可快速暂停、中止或重载流程。

        var showWaypoints3D = settings.ShowWaypoints3D;
        if (ConfigCheckbox.Draw(SettingSearch.Label("dutyflow.show_waypoints_3d"), ref showWaypoints3D)) // 显示 3D 路点可视化
        {
            settings.ShowWaypoints3D = showWaypoints3D;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("dutyflow.show_waypoints_3d_hint")); // 在副本场景中以 3D 叠加绘制流程节点、寻路折线与战斗站位目标，便于调试。
    }

    // ── 页签 1：录制与调试 ──

    private void DrawRecorderCardContent()
    {
        if (_recorder is null)
            return;

        var accent = UiColors.Accent();
        var isRecording = _recorder.IsRecording;

        UiText.Label(App.Loc("dutyflow.card_recorder")); // 游戏内实采录制
        UiLayout.SameLine();
        if (isRecording)
            StatusBadge.Error(App.Loc("dutyflow.recorder.recording")); // 录制中
        else
            StatusBadge.Draw(App.Loc("dutyflow.recorder.idle"), UiColors.StateStopped); // 空闲
        UiLayout.Divider();

        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("dutyflow.recorder_hint")); // 边跑本边自动采样 3D 路径，可手动标记关键节点并导出流程文件。

        UiLayout.Spacer();
        MetricGrid.MetricRow(
            App.Loc("dutyflow.metric_draft_nodes"), // 已采节点：
            _recorder.NodeCount.ToString(CultureInfo.InvariantCulture),
            highlight: _recorder.NodeCount > 0);

        UiLayout.Spacer();
        if (!isRecording)
        {
            if (IslandButton.Draw("##df-rec-start", App.Loc("dutyflow.recorder.start"), IslandButtonKind.Primary, accent)) // 开始录制
                _service.StartRecording();
        }
        else
        {
            if (IslandButton.Draw("##df-rec-stop", App.Loc("dutyflow.recorder.stop"), IslandButtonKind.Outline, UiColors.Error)) // 停止录制
                _service.StopRecording();

            UiLayout.Spacer();
            DrawRecorderMarkButton("##df-rec-pull", App.Loc("dutyflow.recorder.mark_pull"), DutyFlowNodeKind.PullAnchor, sameLine: false, accent); // 标路点
            DrawRecorderMarkButton("##df-rec-interact", App.Loc("dutyflow.recorder.mark_interact"), DutyFlowNodeKind.Interactable, sameLine: true, accent); // 标交互
            DrawRecorderMarkButton("##df-rec-boss", App.Loc("dutyflow.recorder.mark_boss"), DutyFlowNodeKind.BossArena, sameLine: true, accent); // 标首领
            DrawRecorderMarkButton("##df-rec-shortcut", App.Loc("dutyflow.recorder.mark_shortcut"), DutyFlowNodeKind.Shortcut, sameLine: true, accent); // 标捷径
        }

        if (_recorder.NodeCount > 0)
        {
            UiLayout.Spacer();
            if (IslandButton.Draw("##df-rec-save", App.Loc("dutyflow.recorder.save"), IslandButtonKind.Primary, UiColors.Success)) // 校验并保存
            {
                var res = _service.SaveRecording();
                _controlFeedback = res.Succeeded
                    ? App.Loc("dutyflow.recorder.saved", res.FilePath) // 已校验并保存：{0}
                    : res.ErrorMessage;
                _controlFeedbackIsError = !res.Succeeded;
                RequestSyncAvailableFlows(forceReload: false);
            }

            UiLayout.SameLine();
            if (IslandButton.Draw("##df-rec-save-raw", App.Loc("dutyflow.recorder.save_raw"), IslandButtonKind.Bordered, accent)) // 保存原始录制
            {
                var res = _service.SaveRecordingRaw();
                _controlFeedback = res.Succeeded
                    ? App.Loc("dutyflow.recorder.saved_raw", res.FilePath) // 原始录制已保存：{0}
                    : res.ErrorMessage;
                _controlFeedbackIsError = !res.Succeeded;
            }
        }

        UiLayout.Spacer();
        var editing = _service.WaypointEditor is not null;
        var label = editing ? App.Loc("dutyflow.editor.close") : App.Loc("dutyflow.editor.open");
        if (IslandButton.Draw("##df-edit-waypoints", label, IslandButtonKind.Bordered, accent, isOn: editing))
        {
            _editorOpenFailed = false;
            if (editing)
                _service.CloseWaypointEditor();
            else
                _editorOpenFailed = !_service.OpenWaypointEditor();
        }
        SettingSearch.MarkLastItem("dutyflow.editor.open");
        if (_editorOpenFailed)
            UiBanner.Warning(App.Loc("dutyflow.editor.open_failed"));
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Wrapped(App.Loc("dutyflow.editor.local_hint"));

        if (!string.IsNullOrEmpty(_recorder.LastStatusMessage))
        {
            UiLayout.Spacer();
            UiBanner.Info(_recorder.LastStatusMessage);
        }
    }

    private void DrawRecorderMarkButton(string id, string label, DutyFlowNodeKind kind, bool sameLine, Vector4 accent)
    {
        if (sameLine)
        {
            var needed = IslandButton.Measure(label, IslandButtonKind.Chip).X + ImGui.GetStyle().ItemSpacing.X;
            if (ImGui.GetContentRegionAvail().X >= needed)
                UiLayout.SameLine();
        }

        if (IslandButton.Draw(id, label, IslandButtonKind.Chip, accent))
            _recorder?.MarkManualNode(kind, _service.LastPlayerPosition);
    }

    private void DrawManualControlCardContent()
    {
        var accent = UiColors.Accent();

        UiText.Label(App.Loc("dutyflow.card_manual_control")); // 热重载与节点跳转
        UiLayout.Divider();

        var resumeModeLabel = SettingSearch.Label("dutyflow.debug.resume_mode"); // 续接模式
        using (UiLayout.WithLabeledItemWidth(ResumeComboWidth, resumeModeLabel))
            UiSelect.Combo(resumeModeLabel, ResumeModeLabel(_selectedResumeMode), _drawResumeModeOptions);

        var nodes = _service.GetActiveOrTargetNodes();
        if (nodes.Count > 0)
        {
            _selectedManualNodeIndex = Math.Clamp(_selectedManualNodeIndex, 0, nodes.Count - 1);
            var previewNode = nodes[_selectedManualNodeIndex];
            var previewText = $"[{_selectedManualNodeIndex}] {previewNode.Id} ({previewNode.Kind})";
            var manualNodeLabel = SettingSearch.Label("dutyflow.debug.manual_node"); // 指定恢复节点
            using (UiLayout.WithLabeledItemWidth(ManualNodeComboWidth, manualNodeLabel))
                UiSelect.Combo(manualNodeLabel, previewText, _drawManualNodeOptions);

            var jumpLabel = App.Loc("dutyflow.debug.jump_node"); // 跳转执行
            var jumpW = IslandButton.Measure(jumpLabel, IslandButtonKind.Bordered).X + ImGui.GetStyle().ItemSpacing.X;
            if (ImGui.GetContentRegionAvail().X >= jumpW)
                UiLayout.SameLine();

            if (IslandButton.Draw("##df-debug-jump", jumpLabel, IslandButtonKind.Bordered, accent, enabled: CanMoveInCurrentMode()))
            {
                var ok = _service.JumpToNode(_selectedManualNodeIndex, out var msg);
                _controlFeedback = msg;
                _controlFeedbackIsError = !ok;
            }
        }
        else
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("dutyflow.no_nodes_hint")); // 当前未加载副本流程，进本或选择具体副本后可指定节点跳转。
            SettingSearch.MarkLastItem("dutyflow.debug.manual_node");
        }

        if (_service.LastReloadResult is { ErrorCount: > 0 } reloadErr)
        {
            UiLayout.Spacer();
            UiBanner.Error(App.Loc("dutyflow.debug.reload_errors", reloadErr.ErrorCount)); // 最近重载校验错误（{0}）：
            for (var i = 0; i < reloadErr.Errors.Count && i < 8; i++)
            {
                using (UiColors.Push(ImGuiCol.Text, UiColors.Error))
                    UiText.Wrapped($"- {reloadErr.Errors[i].FilePath}: {reloadErr.Errors[i].Message}");
            }
        }

        if (!string.IsNullOrEmpty(_controlFeedback))
        {
            UiLayout.Spacer();
            if (_controlFeedbackIsError)
                UiBanner.Error(_controlFeedback);
            else
                UiBanner.Info(_controlFeedback);
        }
    }

    private void DrawDiagnosticsCardContent()
    {
        var snap = _service.GetDebugSnapshot();
        var flow = snap.FlowSnapshot;
        var watchdog = flow.StuckSnapshot;
        var meta = _service.GetActiveDocumentMeta();
        var accent = UiColors.Accent();
        var style = ImGui.GetStyle();

        UiText.Label(App.Loc("dutyflow.card_diag")); // 运行诊断

        var copySummaryLabel = App.Loc("dutyflow.debug.copy_summary"); // 复制诊断摘要
        var copyPathLabel = App.Loc("dutyflow.debug.copy_path"); // 复制路径
        var summaryW = IslandButton.Measure(copySummaryLabel, IslandButtonKind.Bordered).X;
        var pathW = meta is not null ? IslandButton.Measure(copyPathLabel, IslandButtonKind.Bordered).X : 0f;
        var totalButtonsW = summaryW + (meta is not null ? style.ItemSpacing.X + pathW : 0f);
        if (ImGui.GetContentRegionAvail().X >= totalButtonsW + style.ItemSpacing.X)
        {
            UiLayout.SameLine();
            var rightAvail = ImGui.GetContentRegionAvail().X;
            if (rightAvail > totalButtonsW)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + rightAvail - totalButtonsW);
        }

        if (meta is not null)
        {
            if (IslandButton.Draw("##df-debug-copy-path", copyPathLabel, IslandButtonKind.Bordered, accent))
                ImGui.SetClipboardText(meta.Value.FilePath);
            UiLayout.SameLine();
        }

        if (IslandButton.Draw("##df-debug-copy-summary", copySummaryLabel, IslandButtonKind.Bordered, accent))
            ImGui.SetClipboardText(BuildDiagnosticText(in snap, meta));

        UiLayout.Divider();

        // 1. 编排与文档
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(App.Loc("dutyflow.diag_section_cycle")); // 编排与文档
        MetricWrappedRow(
            App.Loc("dutyflow.metric_cycle"), // 循环状态：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{DutyFlowUiLabels.CycleStateLabel(snap.State, snap.IsPaused)} | {snap.CompletedRuns}/{snap.TargetRuns} | {snap.StateElapsedSec:F1}s | retry={snap.QueueAttemptsWithoutQueue}"));
        var shortHash = meta is { Sha256Hex.Length: >= 12 } ? meta.Value.Sha256Hex[..12] : "-";
        MetricWrappedRow(
            App.Loc("dutyflow.metric_file"), // 流程文件：
            $"{meta?.FilePath ?? "-"} (SHA256: {shortHash})");

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        // 2. 当前节点
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(App.Loc("dutyflow.diag_section_node")); // 当前节点
        MetricWrappedRow(
            App.Loc("dutyflow.metric_node"), // 当前节点：
            string.Create(
                CultureInfo.InvariantCulture,
                $"[{flow.NodeIndex}/{flow.TotalNodes}] {(string.IsNullOrEmpty(flow.NodeId) ? "-" : flow.NodeId)} ({flow.NodeKind}) wp={flow.WaypointIndex}/{flow.TotalWaypoints}"));
        MetricWrappedRow(
            App.Loc("dutyflow.metric_position"), // 目标坐标：
            string.Create(
                CultureInfo.InvariantCulture,
                $"({flow.TargetPosition.X:F1}, {flow.TargetPosition.Y:F1}, {flow.TargetPosition.Z:F1}) | 3D {flow.Distance3DYalms:F1}y | H {flow.HorizontalDistanceYalms:F1}y | dY {flow.HeightDeltaYalms:F1}y"));
        MetricWrappedRow(
            App.Loc("dutyflow.metric_wait"), // 等待阶段：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{flow.WaitPhase} ({flow.WaitCondition}) | {flow.WaitElapsedSec:F1}/{flow.WaitTimeoutSec:F1}s ({flow.WaitRemainingSec:F1}s)"));

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        // 3. 交互与端口
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(App.Loc("dutyflow.diag_section_interact")); // 交互与端口
        var flowCall = _service.LastFlowPortCall;
        var cycleCall = _service.LastCyclePortCall;
        MetricWrappedRow(
            App.Loc("dutyflow.metric_interact"), // 交互对象：
            string.Create(
                CultureInfo.InvariantCulture,
                $"0x{flow.ActiveInteractGameObjectId:X} DataId={flow.ActiveInteractDataId} | submitted={flow.InteractSubmitted} | yesNo={flow.AwaitingYesNoConfirm}"));
        MetricWrappedRow(
            App.Loc("dutyflow.metric_port_flow"), // 流程端口：
            $"{flowCall.OpName ?? "-"} -> {flowCall.Status} ({flowCall.Reason ?? string.Empty})");
        MetricWrappedRow(
            App.Loc("dutyflow.metric_port_cycle"), // 外层端口：
            $"{cycleCall.OpName ?? "-"} -> {cycleCall.Status} ({cycleCall.Reason ?? string.Empty})");

        UiLayout.Spacer();
        UiLayout.Divider();
        UiLayout.Spacer();

        // 4. 防卡死与导航
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(App.Loc("dutyflow.diag_section_nav")); // 防卡死与导航
        MetricWrappedRow(
            App.Loc("dutyflow.metric_watchdog"), // 防卡死：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{DutyFlowUiLabels.StuckStageLabel(watchdog.Stage)} | {watchdog.StuckDurationSec:F1}s / -{watchdog.RemainingToAbortSec:F1}s | D/R/J={watchdog.DeflectCount}/{watchdog.ReplanCount}/{watchdog.JumpCount}"));
        var moveMode = _configuration.DutyFlow.MovementMode;
        var moveModeSummary = moveMode == DutyFlowMovementMode.SetPos
            ? string.Create(
                CultureInfo.InvariantCulture,
                $"{MovementModeLabel(moveMode)} ({_configuration.DutyFlow.SetPosCooldownSec:F2}s) | {_movementArbiter.LastLockReason}")
            : string.Create(
                CultureInfo.InvariantCulture,
                $"{MovementModeLabel(moveMode)} | {_movementArbiter.LastLockReason}");
        MetricWrappedRow(
            App.Loc("dutyflow.metric_move_mode"), // 移动模式：
            moveModeSummary);
        var navexStatus = _navex?.Status.ToString() ?? "-";
        var navexPlanId = _navex?.ActivePlanId ?? 0UL;
        var navexDegraded = _navex?.IsDegradedMode == true ? "Yes" : "No";
        MetricWrappedRow(
            App.Loc("dutyflow.metric_navex"), // Navex 状态：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{MovementOwnerLabels.Label(_movementArbiter.Owner)} | {navexStatus} Plan={navexPlanId} Degraded={navexDegraded} Epoch={_navex?.LastKnownSessionEpoch ?? 0L}"));
        MetricWrappedRow(
            App.Loc("dutyflow.metric_nav_ipc"), // 导航就绪：
            string.Create(
                CultureInfo.InvariantCulture,
                $"{(_navigation is { IsAvailable: true, IsGroundReady: true } ? "Yes" : "No")} | fail={_navex?.ConsecutiveFailures ?? 0} (code {_navex?.LastPathStatus ?? 0}) | {(string.IsNullOrEmpty(_navigation?.LastIpcError) ? "OK" : _navigation.LastIpcError)}"));
    }

    private void DrawTraceCardContent()
    {
        var traceCount = _trace?.Count ?? 0;
        var accent = UiColors.Accent();

        UiText.Label(App.Loc("dutyflow.card_trace")); // 状态变迁记录
        UiLayout.SameLine();
        StatusBadge.Info(string.Create(CultureInfo.InvariantCulture, $"{traceCount}/{DutyFlowTraceBuffer.Capacity}"));

        var clearLabel = App.Loc("dutyflow.debug.clear_trace"); // 清空记录
        var clearW = IslandButton.Measure(clearLabel, IslandButtonKind.Bordered).X;
        if (ImGui.GetContentRegionAvail().X >= clearW + ImGui.GetStyle().ItemSpacing.X)
        {
            UiLayout.SameLine();
            var rightAvail = ImGui.GetContentRegionAvail().X;
            if (rightAvail > clearW)
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + rightAvail - clearW);
        }

        if (IslandButton.Draw("##df-debug-clear-trace", clearLabel, IslandButtonKind.Bordered, accent, enabled: traceCount > 0))
            _trace?.Clear();

        UiLayout.Divider();

        if (_trace is null || traceCount == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(App.Loc("dutyflow.trace_empty")); // 暂无状态变迁记录。
            return;
        }

        var scale = ImGuiHelpers.GlobalScale;
        UiLayout.Child("##df-trace-scroll", new Vector2(0f, TraceScrollHeight * scale), DrawTraceList);
    }

    private void DrawTraceList()
    {
        if (_trace is null)
            return;

        var copied = _trace.CopyRecent(_traceScratch, 20);
        for (var i = copied - 1; i >= 0; i--)
        {
            ref readonly var entry = ref _traceScratch[i];
            var ts = string.Create(CultureInfo.InvariantCulture, $"[{entry.AtSec:F1}s]");
            var lane = string.Create(CultureInfo.InvariantCulture, $"{entry.EventKind}");
            var rule = string.Create(CultureInfo.InvariantCulture, $"{entry.CycleState}/{entry.FlowState} #{entry.NodeIndex} {entry.NodeId}");
            MetricGrid.TraceRow(ts, lane, rule, entry.Detail);
        }
    }

    private static void MetricWrappedRow(string label, string value)
    {
        UiText.Disabled(label);
        UiLayout.SameLine();
        UiText.Wrapped(value);
    }

    private static bool CanPlaceNextCheckboxOnSameLine(string nextLabel)
    {
        var style = ImGui.GetStyle();
        var textW = ImGui.CalcTextSize(UiText.VisibleSpan(nextLabel)).X;
        var needed = ImGui.GetFrameHeight() + style.ItemInnerSpacing.X + textW + style.ItemSpacing.X;
        // 绘制后光标已回到下一行起点，须从上一项右缘量剩余宽度，避免长标签被卡片裁掉。
        var right = ImGui.GetCursorScreenPos().X + ImGui.GetContentRegionAvail().X;
        return ImGui.GetItemRectMax().X + needed <= right;
    }

    private static bool CanPlaceNextMetricOnSameLine(string label, string value, float gap)
    {
        var style = ImGui.GetStyle();
        var width = ImGui.CalcTextSize(label).X + style.ItemSpacing.X + ImGui.CalcTextSize(value).X + gap;
        var remainOnPrevLine = (ImGui.GetWindowPos().X + ImGui.GetWindowContentRegionMax().X) - ImGui.GetItemRectMax().X;
        return remainOnPrevLine >= width;
    }

    private string GetCachedProgressOverlay(int currentNode, int totalNodes)
    {
        if (_cachedProgressCur == currentNode && _cachedProgressTotal == totalNodes)
            return _cachedProgressOverlay;

        _cachedProgressCur = currentNode;
        _cachedProgressTotal = totalNodes;
        _cachedProgressOverlay = string.Create(CultureInfo.InvariantCulture, $"{currentNode} / {totalNodes}");
        return _cachedProgressOverlay;
    }

    private string GetCachedFreeRunsMetric(int completedRuns, int targetRuns)
    {
        if (_cachedFreeCompletedRuns == completedRuns && _cachedFreeTargetRuns == targetRuns)
            return _cachedFreeRunsMetricText;

        _cachedFreeCompletedRuns = completedRuns;
        _cachedFreeTargetRuns = targetRuns;
        _cachedFreeRunsMetricText = targetRuns > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{completedRuns} / {targetRuns}")
            : string.Create(CultureInfo.InvariantCulture, $"{completedRuns} / ∞");
        return _cachedFreeRunsMetricText;
    }

    private void RequestSyncAvailableFlows(bool forceReload)
    {
        _service.RequestAvailableFlowsRefresh(forceReload);
        var loaded = _service.GetCachedAvailableFlows();
        var version = _service.PreviewCatalogVersion;
        if (!ReferenceEquals(loaded, _availableFlows) || _availableFlowsVersion != version)
        {
            _availableFlows = loaded;
            _availableFlowsVersion = version;
            _dutyCatalog.Invalidate();
            _hasRefreshedPreview = false;
        }

        var groups = _service.GetSourceGroups();
        var sourceVersion = _service.SourceCatalogVersion;
        if (!ReferenceEquals(groups, _sourceGroups) || _sourceGroupsVersion != sourceVersion)
        {
            _sourceGroups = groups;
            _sourceGroupsVersion = sourceVersion;
            _selectedSourceTabIndex = groups.Count > 0
                ? Math.Clamp(_selectedSourceTabIndex, 0, groups.Count - 1)
                : 0;
            _cachedSourceTabLang = string.Empty;
            _dutyCatalog.Invalidate();
            _hasRefreshedPreview = false;
            InvalidateAutoLevelLabelCaches();
        }
    }

    private DutyFlowSourceGroup? GetActiveSourceGroup()
    {
        if (_sourceGroups.Count == 0)
            return null;

        _selectedSourceTabIndex = Math.Clamp(_selectedSourceTabIndex, 0, _sourceGroups.Count - 1);
        return _sourceGroups[_selectedSourceTabIndex];
    }

    private void EnsureSourceTabLabels(string lang)
    {
        if (_sourceTabLabels.Length == _sourceGroups.Count
            && _sourceBadgeNames.Length == _sourceGroups.Count
            && string.Equals(_cachedSourceTabLang, lang, StringComparison.Ordinal))
        {
            return;
        }

        _cachedSourceTabLang = lang;
        _orphanSourceLabelCache.Clear();
        if (_sourceGroups.Count == 0)
        {
            _sourceTabLabels = [];
            _sourceTabTooltips = [];
            _sourceBadgeNames = [];
            _sourceBadgeTooltips = [];
            return;
        }

        var count = _sourceGroups.Count;
        var labels = _sourceTabLabels.Length == count ? _sourceTabLabels : new string[count];
        var tooltips = _sourceTabTooltips.Length == count ? _sourceTabTooltips : new string?[count];
        var badgeNames = _sourceBadgeNames.Length == count ? _sourceBadgeNames : new string[count];
        var badgeTooltips = _sourceBadgeTooltips.Length == count ? _sourceBadgeTooltips : new string?[count];

        for (var i = 0; i < count; i++)
        {
            var group = _sourceGroups[i];
            var fullDisplay = FormatFullSourceDisplayName(group);
            var truncated = RepositoryDisplayNameResolver.Truncate(fullDisplay);
            var url = ExtractRepoUrlFromSourceId(group.SourceId);
            var tooltip = RepositoryDisplayNameResolver.BuildTooltip(fullDisplay, truncated, url);

            badgeNames[i] = truncated;
            badgeTooltips[i] = tooltip;
            labels[i] = $"{truncated}##src-{group.SourceId}";
            tooltips[i] = tooltip;
        }

        _sourceTabLabels = labels;
        _sourceTabTooltips = tooltips;
        _sourceBadgeNames = badgeNames;
        _sourceBadgeTooltips = badgeTooltips;
    }

    private string FormatFullSourceDisplayName(DutyFlowSourceGroup group) => group.SourceKind switch
    {
        DutyFlowSourceKind.BuiltIn => _cachedSourceBuiltInLabel,
        DutyFlowSourceKind.Custom => _cachedSourceCustomLabel,
        _ => RepositoryDisplayNameResolver.Resolve(
            customLabel: group.DisplayName,
            manifestName: null,
            url: ExtractRepoUrlFromSourceId(group.SourceId),
            fallback: RepositoryDisplayNameResolver.ResolveFromSourceId(group.SourceId)),
    };

    private static string? ExtractRepoUrlFromSourceId(string? sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId))
            return null;

        var trimmed = sourceId.Trim();
        if (trimmed.StartsWith("repo:", StringComparison.OrdinalIgnoreCase))
            return trimmed[5..].Trim();

        return RepositoryDisplayNameResolver.IsRawUrl(trimmed) ? trimmed : null;
    }

    private string ResolveSourceDisplayNameById(string? sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)
            || string.Equals(sourceId, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase))
        {
            return _cachedSourceBuiltInLabel;
        }

        if (string.Equals(sourceId, DutyFlowSourceGroup.CustomSourceId, StringComparison.OrdinalIgnoreCase))
            return _cachedSourceCustomLabel;

        EnsureSourceTabLabels(_cachedUiLanguage ?? "zh-CN");
        for (var i = 0; i < _sourceGroups.Count; i++)
        {
            if (string.Equals(_sourceGroups[i].SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                return _sourceBadgeNames[i];
        }

        return GetOrCacheOrphanSourceLabel(sourceId).Display;
    }

    private string? ResolveSourceTooltipById(string? sourceId)
    {
        if (string.IsNullOrWhiteSpace(sourceId)
            || string.Equals(sourceId, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase)
            || string.Equals(sourceId, DutyFlowSourceGroup.CustomSourceId, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        EnsureSourceTabLabels(_cachedUiLanguage ?? "zh-CN");
        for (var i = 0; i < _sourceGroups.Count; i++)
        {
            if (string.Equals(_sourceGroups[i].SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                return _sourceBadgeTooltips[i];
        }

        return GetOrCacheOrphanSourceLabel(sourceId).Tooltip;
    }

    private (string Display, string? Tooltip) GetOrCacheOrphanSourceLabel(string sourceId)
    {
        if (_orphanSourceLabelCache.TryGetValue(sourceId, out var cached))
            return cached;

        var full = RepositoryDisplayNameResolver.ResolveFromSourceId(sourceId);
        var truncated = RepositoryDisplayNameResolver.Truncate(full);
        var tooltip = RepositoryDisplayNameResolver.BuildTooltip(full, truncated, ExtractRepoUrlFromSourceId(sourceId));
        var entry = (truncated, tooltip);
        _orphanSourceLabelCache[sourceId] = entry;
        return entry;
    }

    private void EnsureDutySelectorLocalization(string lang)
    {
        if (string.Equals(_cachedUiLanguage, lang, StringComparison.Ordinal))
            return;

        _cachedUiLanguage = lang;
        _cachedEntryModeLabel = App.Loc("dutyflow.entry_mode"); // 入口方式
        _modeTabLabels[0] = App.Loc("dutyflow.mode_auto_level"); // 自动升级模式
        _modeTabLabels[1] = App.Loc("dutyflow.mode_free"); // 自由模式
        _levelJobIssueTabs[0] = App.Loc("dutyflow.jobs.skip"); // 跳过异常职业
        _levelJobIssueTabs[1] = App.Loc("dutyflow.jobs.stop"); // 停止整个队列
        _cachedRuns1Label = App.Loc("dutyflow.run_count_once"); // 1次
        _cachedRuns3Label = App.Loc("dutyflow.run_count_3"); // 3次
        _cachedRuns5Label = App.Loc("dutyflow.run_count_5"); // 5次
        _cachedRunsInfLabel = App.Loc("dutyflow.run_count_infinite"); // 无限
        _cachedSearchHint = App.Loc("dutyflow.search_hint"); // 搜索副本名称、等级或标识…
        _cachedEmptyLabel = App.Loc("dutyflow.selector_empty"); // 没有符合筛选条件的副本
        _cachedLoadingLabel = App.Loc("dutyflow.selector_loading"); // 正在加载副本流程…
        _cachedFilterFlowLabel = App.Loc("dutyflow.filter_with_flow"); // 仅显示有流程文件
        _cachedFilterModeLabel = App.Loc("dutyflow.filter_match_mode"); // 仅显示匹配入口模式
        _cachedNoFlowTag = App.Loc("dutyflow.no_flow_tag"); // 无流程
        _cachedSupportTag = App.Loc("dutyflow.tag.support"); // 辅助
        _cachedTrustTag = App.Loc("dutyflow.tag.trust"); // 亲信
        _cachedFinderTag = App.Loc("dutyflow.tag.finder"); // 常规
        _cachedTpTag = App.Loc("dutyflow.tag.tp"); // TP
        _cachedSourceBuiltInLabel = App.Loc("dutyflow.source_builtin"); // 内置
        _cachedSourceCustomLabel = App.Loc("dutyflow.source_custom"); // 自定义
        _cachedCandToggleLabel = App.Loc("dutyflow.cand_toggle"); // 候选
        _cachedCandAddHint = App.Loc("dutyflow.cand_add_hint"); // 加入自动升级候选列表。
        _cachedCandRemoveHint = App.Loc("dutyflow.cand_remove_hint"); // 从自动升级候选列表移除。

        _expansionTabLabels[0] = App.Loc("dutyflow.expansion.all"); // 全部
        _expansionTabLabels[1] = App.Loc("dutyflow.expansion.0"); // 2.0
        _expansionTabLabels[2] = App.Loc("dutyflow.expansion.1"); // 3.0
        _expansionTabLabels[3] = App.Loc("dutyflow.expansion.2"); // 4.0
        _expansionTabLabels[4] = App.Loc("dutyflow.expansion.3"); // 5.0
        _expansionTabLabels[5] = App.Loc("dutyflow.expansion.4"); // 6.0
        _expansionTabLabels[6] = App.Loc("dutyflow.expansion.5"); // 7.0

        _labelFormatter = new DutyFlowExpansionCatalog.LabelFormatter
        {
            FormatHeader = _formatExpansionHeader,
            FormatModeTags = _formatModeTags,
            NoFlowTag = _cachedNoFlowTag,
        };
        _cachedSourceTabLang = string.Empty;
        _dutyCatalog.Invalidate();
        _hasRefreshedPreview = false;
        EnsureAutoLevelLocalization(lang);
    }

    private string ResolveActiveDutySummary(DutyRunPlan runPlan)
    {
        var activeKey = _service.SelectedDutyKey;
        if (!string.IsNullOrWhiteSpace(activeKey))
            return activeKey;

        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        if (runPlan.SelectionMode != DutySelectionMode.SpecificDuty)
        {
            RefreshAutoLevelPreview(runPlan, lang);
            return _cachedAutoPreviewText;
        }

        return GetCachedDutyPreview(runPlan, lang);
    }

    private string GetCachedDutyPreview(DutyRunPlan plan, string lang)
    {
        if (_hasRefreshedPreview
            && _cachedPreviewMode == plan.SelectionMode
            && _cachedPreviewTerritoryId == plan.TargetTerritoryId
            && _cachedPreviewConditionId == plan.TargetConditionId
            && string.Equals(_cachedPreviewDutyKey, plan.TargetDutyKey, StringComparison.Ordinal)
            && string.Equals(_cachedPreviewSourceId, plan.TargetSourceId, StringComparison.Ordinal)
            && _cachedPreviewCandidateCount == plan.AutoLevelCandidates.Count
            && string.Equals(_cachedPreviewLang, lang, StringComparison.Ordinal)
            && ReferenceEquals(_cachedPreviewFlowsRef, _availableFlows)
            && _cachedPreviewFlowsCount == _availableFlows.Count
            && _cachedPreviewSourceVersion == _sourceGroupsVersion)
        {
            return _cachedActivePreview;
        }

        _cachedActivePreview = DutyTargetPreview(plan);
        _cachedPreviewMode = plan.SelectionMode;
        _cachedPreviewTerritoryId = plan.TargetTerritoryId;
        _cachedPreviewConditionId = plan.TargetConditionId;
        _cachedPreviewDutyKey = plan.TargetDutyKey ?? string.Empty;
        _cachedPreviewSourceId = plan.TargetSourceId ?? string.Empty;
        _cachedPreviewCandidateCount = plan.AutoLevelCandidates.Count;
        _cachedPreviewLang = lang;
        _cachedPreviewFlowsRef = _availableFlows;
        _cachedPreviewFlowsCount = _availableFlows.Count;
        _cachedPreviewSourceVersion = _sourceGroupsVersion;
        _hasRefreshedPreview = true;
        return _cachedActivePreview;
    }

    private void DrawEntryModeOptions()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        SelectEntryMode(plan, DutyEntryMode.DutySupport);
        SelectEntryMode(plan, DutyEntryMode.Trust);
        SelectEntryMode(plan, DutyEntryMode.DutyFinder);
    }

    private void SelectEntryMode(DutyRunPlan plan, DutyEntryMode mode)
    {
        if (UiSelect.Selectable(EntryModeLabel(mode), plan.EntryMode == mode))
        {
            plan.EntryMode = mode;
            _changed = true;
        }
    }

    private string EntryModeLabel(DutyEntryMode mode) => mode switch
    {
        DutyEntryMode.Trust => App.Loc("dutyflow.entry_mode.trust"), // 亲信战友
        DutyEntryMode.DutyFinder => App.Loc("dutyflow.entry_mode.duty_finder"), // 常规任务搜索器
        _ => App.Loc("dutyflow.entry_mode.duty_support") // 剧情辅助器
    };

    private void DrawMovementModeOptions()
    {
        var settings = _configuration.DutyFlow;
        SelectMovementMode(settings, DutyFlowMovementMode.Navex);
        SelectMovementMode(settings, DutyFlowMovementMode.SetPos);
    }

    private void SelectMovementMode(DutyFlowSettings settings, DutyFlowMovementMode mode)
    {
        if (UiSelect.Selectable(MovementModeLabel(mode), settings.MovementMode == mode))
        {
            settings.MovementMode = mode;
            _changed = true;
        }
    }

    private static string MovementModeLabel(DutyFlowMovementMode mode) => mode switch
    {
        DutyFlowMovementMode.SetPos => App.Loc("dutyflow.movement_mode.setpos"), // 直接传送（SetPos）
        _ => App.Loc("dutyflow.movement_mode.navex") // 导航寻路（Navex）
    };

    private bool IsSelectedFlowRequiringDirectTeleport(DutyRunPlan plan, out bool isAutoLevelMode)
    {
        isAutoLevelMode = false;
        if (plan.SelectionMode != DutySelectionMode.SpecificDuty)
        {
            var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
            RefreshAutoLevelPreview(plan, lang);
            isAutoLevelMode = _cachedAutoPreviewNeedsSetPos;
            return isAutoLevelMode;
        }

        if (plan.TargetTerritoryId == 0u)
            return false;

        var doc = _service.TryGetFlowFromSource(plan.TargetSourceId, plan.TargetTerritoryId, plan.TargetDutyKey, plan.TargetConditionId);
        return doc?.RequiresDirectTeleport == true;
    }

    private bool IsSelectedOrActiveFlowRequiringDirectTeleport(DutyRunPlan plan)
    {
        if (_service.ActiveDocumentRequiresDirectTeleport)
            return true;

        if (plan.SelectionMode == DutySelectionMode.SpecificDuty && plan.TargetTerritoryId != 0u)
        {
            var doc = _service.TryGetFlowFromSource(plan.TargetSourceId, plan.TargetTerritoryId, plan.TargetDutyKey, plan.TargetConditionId);
            return doc?.RequiresDirectTeleport == true;
        }

        if (plan.SelectionMode != DutySelectionMode.SpecificDuty && plan.AutoLevelCandidates.Count > 0)
        {
            var evals = _service.EvaluateAutoLevelCandidates(plan, out _, out _);
            for (var i = 0; i < evals.Count; i++)
            {
                if (evals[i].IsSelected)
                    return evals[i].Document?.RequiresDirectTeleport == true;
            }
        }

        return false;
    }

    private void DrawDutyList()
    {
        var scale = ImGuiHelpers.GlobalScale;
        var pad = 8f * scale;
        UiLayout.Spacer();
        using var indent = UiLayout.Indent(pad);

        if (_service.IsPreviewFlowsLoading && _availableFlows.Count == 0 && _sourceGroups.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(_cachedLoadingLabel); // 正在加载副本流程…
            return;
        }

        var rows = _dutyCatalog.Rows;
        if (rows.Count == 0)
        {
            using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
                UiText.Wrapped(_cachedEmptyLabel); // 没有符合筛选条件的副本
            return;
        }

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        var isSpecific = plan.SelectionMode == DutySelectionMode.SpecificDuty;
        var selectedTerritory = plan.TargetTerritoryId;
        var selectedSourceId = plan.TargetSourceId ?? string.Empty;
        var style = ImGui.GetStyle();
        var rowContentHeight = ImGui.GetTextLineHeight() + style.FramePadding.Y * 2f;

        if (UiAutomationProbe.Enabled)
        {
            for (var i = 0; i < rows.Count; i++)
                DrawDutyRow(rows[i], plan, ref isSpecific, ref selectedTerritory, ref selectedSourceId, rowContentHeight);
        }
        else
        {
            var rowHeight = rowContentHeight + style.ItemSpacing.Y;
            var clipper = ImGui.ImGuiListClipper();
            try
            {
                clipper.Begin(rows.Count, rowHeight);
                while (clipper.Step())
                {
                    for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
                        DrawDutyRow(rows[i], plan, ref isSpecific, ref selectedTerritory, ref selectedSourceId, rowContentHeight);
                }
            }
            finally
            {
                clipper.Destroy();
            }
        }

        UiLayout.Spacer();
    }

    private static void DrawDutyExpansionHeaderRow(string label, float rowContentHeight)
    {
        ImGui.Dummy(new Vector2(0f, rowContentHeight));
        UiLayout.SameLine(0f, 0f);
        ImGui.AlignTextToFramePadding();
        using (UiColors.Push(ImGuiCol.Text, UiColors.TextMuted()))
            UiText.Label(label);
        // 保持与普通行严格等高，直接在本行底边内侧绘 1px 分隔线以兼容 ImGuiListClipper。
        var min = ImGui.GetItemRectMin();
        var max = ImGui.GetItemRectMax();
        var lineY = max.Y + 1f;
        var lineRight = min.X + MathF.Max(1f, ImGui.GetContentRegionAvail().X);
        ImGui.GetWindowDrawList().AddLine(
            new Vector2(min.X, lineY),
            new Vector2(lineRight, lineY),
            ImGui.GetColorU32(UiColors.IslandBorder));
    }

    private void DrawDutyRow(
        DutyFlowExpansionCatalog.SelectorRow row,
        DutyRunPlan plan,
        ref bool isSpecific,
        ref uint selectedTerritory,
        ref string selectedSourceId,
        float rowContentHeight)
    {
        switch (row.Kind)
        {
            case DutyFlowExpansionCatalog.RowKind.Header:
                DrawDutyExpansionHeaderRow(row.Label, rowContentHeight);
                break;

            case DutyFlowExpansionCatalog.RowKind.Flow:
            {
                var doc = row.Flow;
                ImGui.AlignTextToFramePadding();
                var selected = isSpecific
                    && selectedTerritory == row.TerritoryId
                    && MatchesSelectedSource(selectedSourceId, row.SourceId);
                if (UiSelect.Selectable(row.Label, selected) && doc is not null)
                {
                    plan.SelectionMode = DutySelectionMode.SpecificDuty;
                    plan.TargetSourceId = row.SourceId;
                    plan.TargetTerritoryId = doc.TerritoryId;
                    plan.TargetConditionId = doc.ContentFinderConditionId;
                    plan.TargetDutyKey = doc.DutyKey;
                    isSpecific = true;
                    selectedTerritory = doc.TerritoryId;
                    selectedSourceId = row.SourceId;
                    _changed = true;
                }
                break;
            }

            case DutyFlowExpansionCatalog.RowKind.DawnNoFlow:
                ImGui.Dummy(new Vector2(0f, rowContentHeight));
                UiLayout.SameLine(0f, 0f);
                ImGui.AlignTextToFramePadding();
                using (UiLayout.Disabled(true))
                    UiSelect.Selectable(row.Label, false);
                break;
        }
    }

    private bool MatchesSelectedSource(string planSourceId, string rowSourceId)
    {
        if (string.IsNullOrWhiteSpace(planSourceId))
        {
            return _sourceGroups.Count <= 1
                || string.IsNullOrWhiteSpace(rowSourceId)
                || string.Equals(rowSourceId, DutyFlowSourceGroup.BuiltInSourceId, StringComparison.OrdinalIgnoreCase);
        }

        return string.Equals(planSourceId, rowSourceId, StringComparison.OrdinalIgnoreCase);
    }

    private string DutyTargetPreview(DutyRunPlan plan)
    {
        if (plan.SelectionMode != DutySelectionMode.SpecificDuty)
        {
            return plan.AutoLevelCandidates.Count > 0
                ? App.Loc("dutyflow.target_auto_level_summary", plan.AutoLevelCandidates.Count) // 自动升级（{0} 项）
                : App.Loc("dutyflow.mode_auto_level"); // 自动升级模式
        }

        var doc = _service.TryGetFlowFromSource(plan.TargetSourceId, plan.TargetTerritoryId, plan.TargetDutyKey, plan.TargetConditionId);
        if (doc is not null)
        {
            var flowName = _data.GetContentFinderConditionName(doc.ContentFinderConditionId)
                ?? _data.GetTerritoryDutyName(doc.TerritoryId)
                ?? (string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName);
            if (_sourceGroups.Count > 1 && !string.IsNullOrWhiteSpace(plan.TargetSourceId))
                return $"[Lv.{doc.MinLevel}] {flowName} · {ResolveSourceDisplayNameById(plan.TargetSourceId)}";
            return $"[Lv.{doc.MinLevel}] {flowName}";
        }

        var localized = _data.GetContentFinderConditionName(plan.TargetConditionId)
            ?? _data.GetTerritoryDutyName(plan.TargetTerritoryId);
        if (!string.IsNullOrWhiteSpace(localized))
            return localized;

        return !string.IsNullOrWhiteSpace(plan.TargetDutyKey)
            ? plan.TargetDutyKey
            : $"Territory {plan.TargetTerritoryId}";
    }

    private string FormatExpansionHeader(byte exVersion, int count)
    {
        var expName = _data.GetExVersionName(exVersion) ?? ExpansionFallbackName(exVersion);
        return App.Loc("dutyflow.expansion_header", expName, count); // {0}（{1}）
    }

    private static string ExpansionFallbackName(byte exVersion) => exVersion switch
    {
        0 => App.Loc("dutyflow.expansion_name.0"), // 2.0 重生之境
        1 => App.Loc("dutyflow.expansion_name.1"), // 3.0 苍穹之禁城
        2 => App.Loc("dutyflow.expansion_name.2"), // 4.0 红莲之狂潮
        3 => App.Loc("dutyflow.expansion_name.3"), // 5.0 暗影之逆焰
        4 => App.Loc("dutyflow.expansion_name.4"), // 6.0 晓月之终途
        5 => App.Loc("dutyflow.expansion_name.5"), // 7.0 金曦之遗辉
        _ => App.Loc("dutyflow.expansion.unknown"), // 其他
    };

    private string BuildModeTags(DutyFlowDocument doc)
    {
        _modeTagScratch.Clear();
        if (doc.SupportsDutySupport)
            _modeTagScratch.Add(_cachedSupportTag);
        if (doc.SupportsTrust)
            _modeTagScratch.Add(_cachedTrustTag);
        if (doc.SupportsDutyFinder)
            _modeTagScratch.Add(_cachedFinderTag);
        if (doc.RequiresDirectTeleport)
            _modeTagScratch.Add(_cachedTpTag);
        return _modeTagScratch.Count > 0 ? string.Join("/", _modeTagScratch) : "-";
    }

    private string? CheckEntryModeMismatch(DutyRunPlan plan)
    {
        if (plan.SelectionMode != DutySelectionMode.SpecificDuty || plan.TargetTerritoryId == 0u)
            return null;

        var doc = _service.TryGetFlowFromSource(plan.TargetSourceId, plan.TargetTerritoryId, plan.TargetDutyKey, plan.TargetConditionId);
        if (doc is not null && !DutyFlowExpansionCatalog.SupportsMode(doc, plan.EntryMode))
            return App.Loc("dutyflow.entry_mode_mismatch", EntryModeLabel(plan.EntryMode)); // 所选副本不支持当前入口模式：{0}

        return null;
    }

    private void DrawResumeModeOptions()
    {
        if (UiSelect.Selectable(ResumeModeLabel(DutyFlowResumeMode.ByOriginalNodeId), _selectedResumeMode == DutyFlowResumeMode.ByOriginalNodeId))
            _selectedResumeMode = DutyFlowResumeMode.ByOriginalNodeId;
        if (UiSelect.Selectable(ResumeModeLabel(DutyFlowResumeMode.NearestValidNode), _selectedResumeMode == DutyFlowResumeMode.NearestValidNode))
            _selectedResumeMode = DutyFlowResumeMode.NearestValidNode;
        if (UiSelect.Selectable(ResumeModeLabel(DutyFlowResumeMode.ManualNodeIndex), _selectedResumeMode == DutyFlowResumeMode.ManualNodeIndex))
            _selectedResumeMode = DutyFlowResumeMode.ManualNodeIndex;
    }

    private string ResumeModeLabel(DutyFlowResumeMode mode) => mode switch
    {
        DutyFlowResumeMode.NearestValidNode => App.Loc("dutyflow.resume.nearest"), // 自动匹配最近有效节点
        DutyFlowResumeMode.ManualNodeIndex => App.Loc("dutyflow.resume.manual"), // 手动指定节点下标
        _ => App.Loc("dutyflow.resume.original_id") // 按原节点 ID 续接
    };

    private void DrawManualNodeOptions()
    {
        var nodes = _service.GetActiveOrTargetNodes();
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            var label = $"[{i}] {node.Id} ({node.Kind})##node-{i}";
            if (UiSelect.Selectable(label, _selectedManualNodeIndex == i))
                _selectedManualNodeIndex = i;
        }
    }

    private void LaunchStudio(DutyRunPlan runPlan)
    {
        if (_studioLauncher is null)
        {
            _studioLaunchError = App.Loc("dutyflow.studio_launch_failed", "Launcher unavailable"); // 打开流程编辑器失败：{0}
            return;
        }

        var openDuty = runPlan.SelectionMode == DutySelectionMode.SpecificDuty
            ? (!string.IsNullOrWhiteSpace(runPlan.TargetDutyKey)
                ? runPlan.TargetDutyKey
                : runPlan.TargetTerritoryId != 0u
                    ? runPlan.TargetTerritoryId.ToString(CultureInfo.InvariantCulture)
                    : null)
            : (_service.SelectedDutyKey is { Length: > 0 } activeKey ? activeKey : null);

        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        var logsDir = !string.IsNullOrWhiteSpace(_pathLayout?.LogDirectory) ? _pathLayout.LogDirectory : App.LogDirectory;
        var packsDir = !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory) ? _pathLayout.PacksDirectory : App.PacksDirectory;
        var bundledPacksDir = _pathLayout?.BundledPacksDirectory;
        var acrDir = _pathLayout?.BundledAcrRootDirectory ?? _pathLayout?.AcrRootDirectory;
        var userAcrDir = _pathLayout?.BundledAcrRootDirectory is not null ? _pathLayout.AcrRootDirectory : null;
        var res = _studioLauncher.Launch(packsDir, bundledPacksDir, logsDir, acrDir, lang, openDuty, userAcrDir);
        _studioLaunchError = res.Succeeded
            ? null
            : App.Loc("dutyflow.studio_launch_failed", res.ErrorMessage); // 打开流程编辑器失败：{0}
    }

    private void OpenFlowsDirectory()
    {
        var flowsDir = _service.ResolveFlowsDirectoryPath();
        if (string.IsNullOrWhiteSpace(flowsDir))
            return;

        try
        {
            Directory.CreateDirectory(flowsDir);
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = flowsDir,
                UseShellExecute = true,
            });
            _studioLaunchError = null;
        }
        catch (Exception ex)
        {
            _studioLaunchError = ex.Message;
        }
    }

    private string BuildDiagnosticText(in DutyCycleDebugSnapshot snap, DutyFlowDocumentMeta? meta)
    {
        var flow = snap.FlowSnapshot;
        var wd = flow.StuckSnapshot;
        var sb = new StringBuilder(512);
        sb.AppendLine($"Cycle={snap.State} Paused={snap.IsPaused} Runs={snap.CompletedRuns}/{snap.TargetRuns} Entry={snap.EntryMode}");
        sb.AppendLine($"Duty={snap.SelectedDutyKey} T={snap.SelectedTerritoryId} CFC={snap.SelectedConditionId} Hash={meta?.Sha256Hex ?? "-"}");
        sb.AppendLine($"Flow={flow.State} Node=[{flow.NodeIndex}/{flow.TotalNodes}] {flow.NodeId} ({flow.NodeKind}) Dist3D={flow.Distance3DYalms:F1}y");
        sb.AppendLine($"Wait={flow.WaitPhase}/{flow.WaitCondition} {flow.WaitElapsedSec:F1}/{flow.WaitTimeoutSec:F1}s Interact=0x{flow.ActiveInteractGameObjectId:X}");
        sb.AppendLine($"Watchdog={wd.Stage} Stuck={wd.StuckDurationSec:F1}s D/R/J={wd.DeflectCount}/{wd.ReplanCount}/{wd.JumpCount}");
        sb.AppendLine($"MoveMode={_configuration.DutyFlow.MovementMode} MoveOwner={_movementArbiter.Owner} Lock={_movementArbiter.LastLockReason} Navex={_navex?.Status} Plan={_navex?.ActivePlanId}");
        if (!string.IsNullOrEmpty(snap.ErrorDetail))
            sb.AppendLine($"Error={snap.ErrorDetail}");
        return sb.ToString();
    }

    private void DrawFoodOptions()
    {
        // 首次展开或冷却到期时重扫背包。
        if (!_hasRefreshedOwnedFoods || _clock.ElapsedMs >= _nextFoodRefreshMs)
            RefreshOwnedFoods();

        if (_loopEditor is not { } options) return;
        var phase = LoopPhases[_loopTab];
        var settings = options.Settings(phase);
        if (UiSelect.Selectable(App.Loc("dutyflow.food_off"), settings.FoodItemId == 0u)) // 不吃
            ChooseFood(options, phase, 0u);
        for (var i = 0; i < _ownedFoods.Count; i++)
        {
            var food = _ownedFoods[i];
            if (DrawFoodRow(food, settings.FoodItemId))
                ChooseFood(options, phase, food.ItemId);
        }
    }

    private bool DrawFoodRow(FoodItemInfo item, uint chosen)
    {
        if (TryGetItemIconHandle(item.ItemId) is { } handle)
        {
            UiImage.Scaled(handle, FoodIconSize);
            UiLayout.SameLine();
        }

        return UiSelect.Selectable(ResolveFoodItemLabel(item), item.ItemId == chosen);
    }

    private string ResolveFoodItemLabel(FoodItemInfo item)
    {
        var template = App.Loc("dutyflow.food_entry_exp"); // {0}（品级 {1}）经验 +{2}%
        if (!string.Equals(_cachedFoodEntryTemplate, template, StringComparison.Ordinal))
        {
            _cachedFoodEntryTemplate = template;
            _foodItemLabels.Clear();
        }

        if (_foodItemLabels.TryGetValue(item.ItemId, out var cached) && cached.Item == item)
            return cached.Label;

        var text = item.ExpBonusPercent > 0
            ? App.Loc("dutyflow.food_entry_exp", item.Name, item.ItemLevel, item.ExpBonusPercent) // {0}（品级 {1}）经验 +{2}%
            : App.Loc("config.potion_entry", item.Name, item.ItemLevel); // {0}（品级 {1}）
        var label = $"{text}##{item.ItemId}";
        _foodItemLabels[item.ItemId] = (item, label);
        return label;
    }

    private ImTextureID? TryGetItemIconHandle(uint itemId)
    {
        var iconId = _icons.GetPotionIconId(itemId);
        if (iconId <= 0 || _textures.GetIcon((uint)iconId) is not { } icon)
            return null;
        return new ImTextureID(icon.ImGuiHandle);
    }

    private void ChooseFood(DutyLoopOptions options, DutyLoopPhase phase, uint itemId)
    {
        options.Settings(phase).FoodItemId = itemId;
        options.FoodPhases = itemId == 0 ? options.FoodPhases & ~phase : options.FoodPhases | phase;
        _changed = true;
    }

    private void RefreshOwnedFoods()
    {
        _hasRefreshedOwnedFoods = true;
        _nextFoodRefreshMs = _clock.ElapsedMs + FoodRefreshIntervalMs;
        _ownedFoods.Clear();

        if (_action.TryCollectOwnedInventoryItemIds(_ownedItemIdsScratch))
        {
            foreach (var itemId in _ownedItemIdsScratch)
            {
                if (_data.TryGetFoodItem(itemId) is { } food)
                    _ownedFoods.Add(food);
            }

            _ownedFoods.Sort(static (left, right) =>
            {
                var cmp = right.ItemLevel.CompareTo(left.ItemLevel);
                return cmp != 0 ? cmp : right.ItemId.CompareTo(left.ItemId);
            });
            return;
        }

        foreach (var food in _data.GetFoodItems())
        {
            if (_action.ReadItemState(food.ItemId).Owned)
                _ownedFoods.Add(food);
        }
    }

    private string FoodPreview(uint itemId, string lang)
    {
        if (itemId == 0u)
            return App.Loc("dutyflow.food_off"); // 不吃

        if (_cachedFoodPreviewItemId == itemId
            && string.Equals(_cachedFoodPreviewLang, lang, StringComparison.Ordinal)
            && _cachedFoodPreviewText.Length > 0)
        {
            return _cachedFoodPreviewText;
        }

        var resolved = _data.GetItemName(itemId)
            ?? _data.TryGetFoodItem(itemId)?.Name
            ?? App.Loc("config.potion_unknown"); // （已失效，请重新选择）
        _cachedFoodPreviewItemId = itemId;
        _cachedFoodPreviewLang = lang;
        _cachedFoodPreviewText = resolved;
        return resolved;
    }
}
