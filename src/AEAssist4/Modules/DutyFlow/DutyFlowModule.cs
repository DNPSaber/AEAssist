using System.Globalization;
using System.Text;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;
using AEAssist4.ImGuiEx.Controls;
using AEAssist4.ImGuiEx.Layout;
using AEAssist4.ImGuiEx.Primitives;
using AEAssist4.ImGuiEx.Safety;
using AEAssist4.Movement;
using Dalamud.Bindings.ImGui;
using Dalamud.Plugin;

namespace AEAssist4.DutyFlow;

/// <summary>纯 JSON 副本流程与自动进退本设置页（含入口/副本选择、编辑器联动、暂停/重载恢复、录制器与折叠调试面板）。</summary>
internal sealed class DutyFlowModule : IModule
{
    private const float FoodComboWidth = 320f;
    private const float SelectorComboWidth = 340f;
    private const float RunCountInputWidth = 84f;
    private const float FoodIconSize = 24f;
    private const long FoodRefreshIntervalMs = 2_000;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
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

    private readonly Action _drawCoreCard;
    private readonly Action _drawDebugCard;
    private readonly Action _drawFoodOptions;
    private readonly Action _drawEntryModeOptions;
    private readonly Action _drawDutyTargetOptions;
    private readonly Action _drawResumeModeOptions;
    private readonly Action _drawManualNodeOptions;
    private readonly List<FoodItemInfo> _ownedFoods = [];
    private readonly Dictionary<uint, (string Name, uint ItemLevel, string Label)> _foodItemLabels = [];
    private readonly DutyFlowTraceEntry[] _traceScratch = new DutyFlowTraceEntry[DutyFlowTraceBuffer.Capacity];

    private string? _cachedFoodEntryTemplate;
    private bool _changed;
    private long _nextFoodRefreshMs;
    private bool _debugExpanded;
    private bool _filterOnlyWithFlow = true;
    private bool _filterMatchEntryMode = true;
    private string? _studioLaunchError;
    private string? _controlFeedback;
    private bool _controlFeedbackIsError;
    private DutyFlowResumeMode _selectedResumeMode = DutyFlowResumeMode.ByOriginalNodeId;
    private int _selectedManualNodeIndex;
    private IReadOnlyList<DutyFlowDocument> _availableFlows = [];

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
        IMemApiNavigation? navigation = null)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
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

        _drawCoreCard = DrawCoreCardContent;
        _drawDebugCard = DrawDebugCardContent;
        _drawFoodOptions = DrawFoodOptions;
        _drawEntryModeOptions = DrawEntryModeOptions;
        _drawDutyTargetOptions = DrawDutyTargetOptions;
        _drawResumeModeOptions = DrawResumeModeOptions;
        _drawManualNodeOptions = DrawManualNodeOptions;
    }

    /// <inheritdoc />
    public ModuleInfo Info { get; } = new("dutyflow", "module.dutyflow", ModuleOrder.DutyFlow); // 副本流程

    /// <inheritdoc />
    public void DrawContent()
    {
        _changed = false;

        new Card
        {
            Id = "dutyflow_core_card",
            Label = App.Loc("dutyflow.core_card"), // 副本流程控制
            ContentsAction = _drawCoreCard
        }.Draw();

        var summary = BuildDebugSummary();
        CollapsibleCard.Draw(
            id: "dutyflow_debug_card",
            label: App.Loc("dutyflow.debug.card"), // 调试与实采录制
            icon: IslandGlyph.Bolt,
            iconColor: UiColors.Info,
            expanded: ref _debugExpanded,
            contentsAction: _drawDebugCard,
            summary: summary);

        if (_changed)
        {
            _configuration.DutyFlow.Normalize();
            _configuration.Save(_pluginInterface);
        }
    }

    /// <inheritdoc />
    public void OnSelected()
    {
        RefreshOwnedFoods();
        _availableFlows = _service.GetAvailableFlows(forceReload: true);
    }

    /// <inheritdoc />
    public void OnDeselected() { }

    private string? BuildDebugSummary()
    {
        if (_debugExpanded)
            return null;

        var state = _service.IsPaused
            ? App.Loc("dutyflow.state.paused") // 已暂停
            : _service.CycleState.ToString();
        return $"{state} [{_service.CurrentNodeIndex}/{_service.TotalNodes}]";
    }

    private void DrawCoreCardContent()
    {
        var settings = _configuration.DutyFlow;
        var runPlan = settings.GetActiveRunPlan();
        var enabled = settings.Enabled;
        var isPaused = _service.IsPaused;

        // 顶部快捷操作栏：打开可视化编辑器与刷新流程目录
        if (ScaledButton.Draw(App.Loc("dutyflow.open_studio"))) // 打开流程编辑器
            LaunchStudio(runPlan);

        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("dutyflow.refresh_flows"))) // 刷新流程
            _availableFlows = _service.GetAvailableFlows(forceReload: true);

        if (!string.IsNullOrEmpty(_studioLaunchError))
            UiText.Wrapped(_studioLaunchError);

        if (ConfigCheckbox.Draw(App.Loc("dutyflow.enabled"), ref enabled)) // 启用自动副本流程
        {
            if (enabled)
                _service.StartCycle();
            else
                _service.AbortCycle();
            _changed = true;
        }

        UiLayout.SameLine();
        var showOverlay = settings.ShowInDutyOverlay;
        if (ConfigCheckbox.Draw(App.Loc("dutyflow.show_overlay"), ref showOverlay)) // 显示副本内精简浮层
        {
            settings.ShowInDutyOverlay = showOverlay;
            _changed = true;
        }

        var showWaypoints3D = settings.ShowWaypoints3D;
        if (ConfigCheckbox.Draw(App.Loc("dutyflow.show_waypoints_3d"), ref showWaypoints3D)) // 显示 3D 路点可视化
        {
            settings.ShowWaypoints3D = showWaypoints3D;
            _changed = true;
        }
        UiTooltip.ForLast(App.Loc("dutyflow.show_waypoints_3d_hint")); // 在副本场景中以 3D 叠加绘制流程节点、寻路折线与战斗站位目标，便于调试。

        // 运行态三套控制动作：暂停/继续、中止、重载并继续
        if (enabled || _service.LastInDuty)
        {
            var pauseText = isPaused
                ? App.Loc("dutyflow.action.resume") // 继续
                : App.Loc("dutyflow.action.pause"); // 暂停
            if (ScaledButton.Draw($"{pauseText}##df-core-pause"))
            {
                if (isPaused)
                    _service.ResumeCycle();
                else
                    _service.PauseCycle();
                _controlFeedback = null;
            }

            UiLayout.SameLine();
            if (ScaledButton.Draw($"{App.Loc("dutyflow.action.abort")}##df-core-abort")) // 中止
            {
                _service.AbortCycle();
                _controlFeedback = App.Loc("dutyflow.feedback.aborted"); // 已原地中止（未退本）
                _controlFeedbackIsError = false;
            }

            UiLayout.SameLine();
            if (ScaledButton.Draw($"{App.Loc("dutyflow.action.reload")}##df-core-reload")) // 重载继续
            {
                var ok = _service.ReloadAndResume(_selectedResumeMode, _selectedManualNodeIndex, out var msg);
                _controlFeedback = msg;
                _controlFeedbackIsError = !ok;
                _availableFlows = _service.GetAvailableFlows(forceReload: false);
            }
        }

        // 暂停时解锁全部参数，允许修改后点“重载继续”。
        using (UiLayout.Disabled(enabled && !isPaused))
        {
            using (UiLayout.WithItemWidth(SelectorComboWidth))
                UiSelect.Combo(App.Loc("dutyflow.entry_mode"), EntryModeLabel(runPlan.EntryMode), _drawEntryModeOptions); // 入口方式

            if (ConfigCheckbox.Draw(App.Loc("dutyflow.filter_with_flow"), ref _filterOnlyWithFlow)) // 仅显示有流程文件
            {
            }

            UiLayout.SameLine();
            if (ConfigCheckbox.Draw(App.Loc("dutyflow.filter_match_mode"), ref _filterMatchEntryMode)) // 仅显示匹配入口模式
            {
            }

            using (UiLayout.WithItemWidth(SelectorComboWidth))
                UiSelect.Combo(App.Loc("dutyflow.target_duty"), DutyTargetPreview(runPlan), _drawDutyTargetOptions); // 目标副本

            var mismatchWarning = CheckEntryModeMismatch(runPlan);
            if (!string.IsNullOrEmpty(mismatchWarning))
                UiText.Wrapped(mismatchWarning);

            var runCount = runPlan.TargetRunCount;
            using (UiLayout.WithItemWidth(RunCountInputWidth))
            {
                if (UiInput.DigitsInt(App.Loc("dutyflow.run_count"), ref runCount, 0, DutyRunPlan.MaxTargetRunCount)) // 运行次数（0 = 无限）
                {
                    runPlan.TargetRunCount = runCount;
                    _changed = true;
                }
            }

            using (UiLayout.WithItemWidth(FoodComboWidth))
                UiSelect.Combo(App.Loc("dutyflow.food"), FoodPreview(runPlan.FoodItemId), _drawFoodOptions); // 排本前自动吃食物
            UiTooltip.ForLast(App.Loc("dutyflow.food_hint")); // 进食增益剩余不足 5 分钟时，在排本前吃所选食物（只列出背包里有的，优先 HQ）。
        }

        if (_service.FoodIssue == DutyFoodIssue.NotOwned)
            UiText.Wrapped(App.Loc("dutyflow.food_not_owned")); // 背包里没有所选食物，本次未进食
        else if (_service.FoodIssue == DutyFoodIssue.NotConfirmed)
            UiText.Wrapped(App.Loc("dutyflow.food_not_confirmed")); // 没能吃上所选食物，本次未进食

        UiText.Label(App.Loc(
            "dutyflow.status_line",
            isPaused ? App.Loc("dutyflow.state.paused") : _service.CycleState.ToString(), // 已暂停
            _service.CurrentNodeIndex,
            _service.TotalNodes,
            _movementArbiter.Owner.ToString())); // 状态：{0} | 节点：{1}/{2} | 移动：{3}

        if (enabled && _service.CycleState == DutyCycleState.RunningDuty && _navex is { Status: MacroNavigationStatus.Failed, ConsecutiveFailures: >= 2 })
            UiText.Wrapped(App.Loc("dutyflow.warn_navex_failed", _navex.ConsecutiveFailures, _navex.LastPathStatus)); // 寻路失败：当前目标节点不可达，已连续重试 {0} 次（状态码 {1}）

        if (_service.ErrorDetail.Length > 0)
            UiText.Wrapped(App.Loc("dutyflow.stopped_reason", _service.ErrorDetail)); // 停止原因：{0}

        if (!string.IsNullOrEmpty(_controlFeedback))
            UiText.Wrapped(_controlFeedbackIsError ? $"[!] {_controlFeedback}" : _controlFeedback);
    }

    private void DrawDebugCardContent()
    {
        var snap = _service.GetDebugSnapshot();
        var flow = snap.FlowSnapshot;
        var watchdog = flow.StuckSnapshot;
        var meta = _service.GetActiveDocumentMeta();

        // 1. 编排与流程文档
        UiText.Label(App.Loc(
            "dutyflow.debug.cycle_line",
            snap.State.ToString(),
            snap.IsPaused ? "Yes" : "No",
            snap.CompletedRuns,
            snap.TargetRuns,
            snap.StateElapsedSec,
            snap.QueueAttemptsWithoutQueue)); // 外层：{0} | 暂停：{1} | 轮次：{2}/{3} | 停留：{4:F1}s | 排本重试：{5}

        var shortHash = meta is { Sha256Hex.Length: >= 12 } ? meta.Value.Sha256Hex[..12] : "-";
        UiText.Label(App.Loc("dutyflow.debug.file_line", meta?.FilePath ?? "-", shortHash)); // 文件：{0} | SHA256：{1}
        if (meta is not null && ScaledButton.Draw(App.Loc("dutyflow.debug.copy_path"))) // 复制路径
            ImGui.SetClipboardText(meta.Value.FilePath);

        if (_service.LastReloadResult is { ErrorCount: > 0 } reloadErr)
        {
            UiText.Wrapped(App.Loc("dutyflow.debug.reload_errors", reloadErr.ErrorCount)); // 最近重载校验错误（{0}）：
            for (var i = 0; i < reloadErr.Errors.Count && i < 8; i++)
                UiText.Wrapped($"- {reloadErr.Errors[i].FilePath}: {reloadErr.Errors[i].Message}");
        }

        UiLayout.Divider();

        // 2. 当前节点与实时距离/倒计时
        UiText.Label(App.Loc(
            "dutyflow.debug.node_header",
            flow.NodeIndex,
            flow.TotalNodes,
            string.IsNullOrEmpty(flow.NodeId) ? "-" : flow.NodeId,
            flow.NodeKind.ToString(),
            flow.WaypointIndex,
            flow.TotalWaypoints)); // 节点：[{0}/{1}] {2} ({3}) | 路点：{4}/{5}

        UiText.Label(App.Loc(
            "dutyflow.debug.node_pos",
            flow.TargetPosition.X,
            flow.TargetPosition.Y,
            flow.TargetPosition.Z,
            flow.Distance3DYalms,
            flow.HorizontalDistanceYalms,
            flow.HeightDeltaYalms)); // 目标：({0:F1}, {1:F1}, {2:F1}) | 3D：{3:F1}y | 水平：{4:F1}y | ΔY：{5:F1}y

        UiText.Label(App.Loc(
            "dutyflow.debug.node_wait",
            flow.WaitPhase.ToString(),
            flow.WaitCondition.ToString(),
            flow.WaitElapsedSec,
            flow.WaitTimeoutSec,
            flow.WaitRemainingSec)); // 等待：{0} ({1}) | {2:F1}/{3:F1}s (余 {4:F1}s)

        // 3. 交互目标与端口结果
        var flowCall = _service.LastFlowPortCall;
        var cycleCall = _service.LastCyclePortCall;
        UiText.Label(App.Loc(
            "dutyflow.debug.interact",
            flow.ActiveInteractGameObjectId,
            flow.ActiveInteractDataId,
            flow.InteractSubmitted ? "Yes" : "No",
            flow.AwaitingYesNoConfirm ? "Yes" : "No")); // 交互目标：0x{0:X} ({0}) DataId={1} | 已提交：{2} | 等确认框：{3}

        UiText.Label(App.Loc(
            "dutyflow.debug.port_flow",
            flowCall.OpName ?? "-",
            flowCall.Status.ToString(),
            flowCall.Reason ?? string.Empty)); // 流程端口：{0} -> {1} ({2})

        UiText.Label(App.Loc(
            "dutyflow.debug.port_cycle",
            cycleCall.OpName ?? "-",
            cycleCall.Status.ToString(),
            cycleCall.Reason ?? string.Empty)); // 外层端口：{0} -> {1} ({2})

        // 4. 看门狗与运动仲裁（仅读 MovementArbiter.Owner 与 MacroNavexController 单例属性）
        UiText.Label(App.Loc(
            "dutyflow.debug.watchdog",
            watchdog.Stage.ToString(),
            watchdog.StuckDurationSec,
            watchdog.RemainingToAbortSec,
            watchdog.DeflectCount,
            watchdog.ReplanCount,
            watchdog.JumpCount)); // 防卡死：{0} | 停滞：{1:F1}s | 距中止：{2:F1}s | 微偏/重算/跳：{3}/{4}/{5}

        var navexStatus = _navex?.Status.ToString() ?? "-";
        var navexPlanId = _navex?.ActivePlanId ?? 0UL;
        var navexDegraded = _navex?.IsDegradedMode == true ? "Yes" : "No";
        UiText.Label(App.Loc(
            "dutyflow.debug.movement",
            _movementArbiter.Owner.ToString(),
            navexStatus,
            navexPlanId,
            navexDegraded,
            _navex?.LastKnownSessionEpoch ?? 0L)); // 运动持锁：{0} | Navex：{1} Plan={2} 降级={3} Epoch={4}

        UiText.Label(App.Loc(
            "dutyflow.debug.nav_detail",
            _navigation is { IsAvailable: true, IsGroundReady: true } ? "Yes" : "No",
            _navex?.ConsecutiveFailures ?? 0,
            _navex?.LastPathStatus ?? 0,
            string.IsNullOrEmpty(_navigation?.LastIpcError) ? "OK" : _navigation.LastIpcError)); // 导航就绪：{0} | 连续失败：{1} (状态码 {2}) | IPC：{3}

        UiLayout.Divider();

        // 5. 热重载续接模式与手动节点跳转
        using (UiLayout.WithItemWidth(220f))
            UiSelect.Combo(App.Loc("dutyflow.debug.resume_mode"), ResumeModeLabel(_selectedResumeMode), _drawResumeModeOptions); // 续接模式

        var nodes = _service.GetActiveOrTargetNodes();
        if (nodes.Count > 0)
        {
            _selectedManualNodeIndex = Math.Clamp(_selectedManualNodeIndex, 0, nodes.Count - 1);
            var previewNode = nodes[_selectedManualNodeIndex];
            var previewText = $"[{_selectedManualNodeIndex}] {previewNode.Id} ({previewNode.Kind})";
            using (UiLayout.WithItemWidth(280f))
                UiSelect.Combo(App.Loc("dutyflow.debug.manual_node"), previewText, _drawManualNodeOptions); // 指定恢复节点

            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.debug.jump_node"))) // 跳转执行
            {
                var ok = _service.JumpToNode(_selectedManualNodeIndex, out var msg);
                _controlFeedback = msg;
                _controlFeedbackIsError = !ok;
            }
        }

        UiLayout.Divider();

        // 6. 游戏内实采录制器
        DrawRecorderControls();

        UiLayout.Divider();

        // 7. 最近状态变迁环形缓冲
        var traceCount = _trace?.Count ?? 0;
        UiText.Label(App.Loc("dutyflow.debug.trace_header", traceCount, DutyFlowTraceBuffer.Capacity)); // 状态变迁记录（{0}/{1}）
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("dutyflow.debug.clear_trace"))) // 清空记录
            _trace?.Clear();
        UiLayout.SameLine();
        if (ScaledButton.Draw(App.Loc("dutyflow.debug.copy_summary"))) // 复制诊断摘要
            ImGui.SetClipboardText(BuildDiagnosticText(in snap, meta));

        if (_trace is not null && traceCount > 0)
        {
            var copied = _trace.CopyRecent(_traceScratch, 20);
            for (var i = copied - 1; i >= 0; i--)
            {
                ref readonly var entry = ref _traceScratch[i];
                UiText.Label($"[{entry.AtSec:F1}s] {entry.EventKind} {entry.CycleState}/{entry.FlowState} #{entry.NodeIndex} {entry.NodeId}: {entry.Detail}");
            }
        }
    }

    private void DrawRecorderControls()
    {
        if (_recorder is null)
            return;

        UiText.Label(App.Loc("dutyflow.recorder.header", _recorder.IsRecording ? App.Loc("dutyflow.recorder.recording") : App.Loc("dutyflow.recorder.idle"), _recorder.NodeCount)); // 实采录制器：{0} | 草稿节点：{1}

        if (!_recorder.IsRecording)
        {
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.start"))) // 开始录制
                _service.StartRecording();
        }
        else
        {
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.stop"))) // 停止录制
                _service.StopRecording();

            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.mark_pull"))) // 标路点
                _recorder.MarkManualNode(DutyFlowNodeKind.PullAnchor, _service.LastPlayerPosition);
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.mark_interact"))) // 标交互
                _recorder.MarkManualNode(DutyFlowNodeKind.Interactable, _service.LastPlayerPosition);
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.mark_boss"))) // 标首领
                _recorder.MarkManualNode(DutyFlowNodeKind.BossArena, _service.LastPlayerPosition);
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.mark_shortcut"))) // 标捷径
                _recorder.MarkManualNode(DutyFlowNodeKind.Shortcut, _service.LastPlayerPosition);
        }

        if (_recorder.NodeCount > 0)
        {
            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.save"))) // 校验并保存
            {
                var res = _service.SaveRecording();
                _controlFeedback = res.Succeeded
                    ? App.Loc("dutyflow.recorder.saved", res.FilePath) // 已校验并保存：{0}
                    : res.ErrorMessage;
                _controlFeedbackIsError = !res.Succeeded;
                _availableFlows = _service.GetAvailableFlows(forceReload: false);
            }

            UiLayout.SameLine();
            if (ScaledButton.Draw(App.Loc("dutyflow.recorder.save_raw"))) // 保存原始录制
            {
                var res = _service.SaveRecordingRaw();
                _controlFeedback = res.Succeeded
                    ? App.Loc("dutyflow.recorder.saved_raw", res.FilePath) // 原始录制已保存：{0}
                    : res.ErrorMessage;
                _controlFeedbackIsError = !res.Succeeded;
            }
        }

        if (!string.IsNullOrEmpty(_recorder.LastStatusMessage))
            UiText.Wrapped(_recorder.LastStatusMessage);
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

    private void DrawDutyTargetOptions()
    {
        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        if (UiSelect.Selectable(App.Loc("dutyflow.target_auto"), plan.SelectionMode == DutySelectionMode.AutoByLevel)) // 自动按等级匹配
        {
            plan.SelectionMode = DutySelectionMode.AutoByLevel;
            plan.TargetTerritoryId = 0u;
            plan.TargetConditionId = 0u;
            plan.TargetDutyKey = string.Empty;
            _changed = true;
        }

        if (_availableFlows.Count == 0)
            _availableFlows = _service.GetAvailableFlows(forceReload: false);

        var flowTerritories = new HashSet<uint>();
        for (var i = 0; i < _availableFlows.Count; i++)
        {
            var doc = _availableFlows[i];
            flowTerritories.Add(doc.TerritoryId);
            if (_filterMatchEntryMode && !SupportsMode(doc, plan.EntryMode))
                continue;

            var label = FormatFlowOptionLabel(doc);
            var selected = plan.SelectionMode == DutySelectionMode.SpecificDuty && plan.TargetTerritoryId == doc.TerritoryId;
            if (UiSelect.Selectable(label, selected))
            {
                plan.SelectionMode = DutySelectionMode.SpecificDuty;
                plan.TargetTerritoryId = doc.TerritoryId;
                plan.TargetConditionId = doc.ContentFinderConditionId;
                plan.TargetDutyKey = doc.DutyKey;
                _changed = true;
            }
        }

        if (!_filterOnlyWithFlow)
        {
            var dawnDuties = _data.GetDawnSupportedDuties();
            for (var i = 0; i < dawnDuties.Count; i++)
            {
                var duty = dawnDuties[i];
                if (flowTerritories.Contains(duty.TerritoryId))
                    continue;

                var noFlowLabel = $"{duty.Name} [Lv.{duty.MinLevel}] [{App.Loc("dutyflow.no_flow_tag")}]##dawn-{duty.ContentFinderConditionId}"; // 无流程
                using (UiLayout.Disabled(true))
                    UiSelect.Selectable(noFlowLabel, false);
            }
        }
    }

    private string DutyTargetPreview(DutyRunPlan plan)
    {
        if (plan.SelectionMode == DutySelectionMode.AutoByLevel)
            return App.Loc("dutyflow.target_auto"); // 自动按等级匹配

        for (var i = 0; i < _availableFlows.Count; i++)
        {
            if (_availableFlows[i].TerritoryId == plan.TargetTerritoryId)
                return FormatFlowOptionLabel(_availableFlows[i]);
        }

        var localized = _data.GetContentFinderConditionName(plan.TargetConditionId)
            ?? _data.GetTerritoryDutyName(plan.TargetTerritoryId);
        if (!string.IsNullOrWhiteSpace(localized))
            return localized;

        return !string.IsNullOrWhiteSpace(plan.TargetDutyKey)
            ? plan.TargetDutyKey
            : $"Territory {plan.TargetTerritoryId}";
    }

    private string FormatFlowOptionLabel(DutyFlowDocument doc)
    {
        var name = _data.GetContentFinderConditionName(doc.ContentFinderConditionId)
            ?? _data.GetTerritoryDutyName(doc.TerritoryId)
            ?? (string.IsNullOrWhiteSpace(doc.DisplayName) ? doc.DutyKey : doc.DisplayName);
        var tags = BuildModeTags(doc);
        return $"{name} [Lv.{doc.MinLevel}] [{tags}]##flow-{doc.TerritoryId}";
    }

    private static bool SupportsMode(DutyFlowDocument doc, DutyEntryMode mode) => mode switch
    {
        DutyEntryMode.Trust => doc.SupportsTrust,
        DutyEntryMode.DutySupport => doc.SupportsDutySupport,
        DutyEntryMode.DutyFinder => doc.SupportsDutyFinder,
        _ => true
    };

    private string BuildModeTags(DutyFlowDocument doc)
    {
        var parts = new List<string>(3);
        if (doc.SupportsDutySupport)
            parts.Add(App.Loc("dutyflow.tag.support")); // 辅助
        if (doc.SupportsTrust)
            parts.Add(App.Loc("dutyflow.tag.trust")); // 亲信
        if (doc.SupportsDutyFinder)
            parts.Add(App.Loc("dutyflow.tag.finder")); // 常规
        return parts.Count > 0 ? string.Join("/", parts) : "-";
    }

    private string? CheckEntryModeMismatch(DutyRunPlan plan)
    {
        if (plan.SelectionMode != DutySelectionMode.SpecificDuty || plan.TargetTerritoryId == 0u)
            return null;

        for (var i = 0; i < _availableFlows.Count; i++)
        {
            var doc = _availableFlows[i];
            if (doc.TerritoryId != plan.TargetTerritoryId)
                continue;

            if (!SupportsMode(doc, plan.EntryMode))
                return App.Loc("dutyflow.entry_mode_mismatch", EntryModeLabel(plan.EntryMode)); // 所选副本不支持当前入口模式：{0}
            break;
        }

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
            : (_service.GetDebugSnapshot().SelectedDutyKey is { Length: > 0 } activeKey ? activeKey : null);

        var lang = _localization?.CurrentLanguage ?? _configuration.UiLanguage ?? "zh-CN";
        var logsDir = !string.IsNullOrWhiteSpace(_pathLayout?.LogDirectory) ? _pathLayout.LogDirectory : App.LogDirectory;
        var res = _studioLauncher.Launch(_service.ResolveDutiesDirectoryPath(), logsDir, lang, openDuty);
        _studioLaunchError = res.Succeeded
            ? null
            : App.Loc("dutyflow.studio_launch_failed", res.ErrorMessage); // 打开流程编辑器失败：{0}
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
        sb.AppendLine($"MoveOwner={_movementArbiter.Owner} Navex={_navex?.Status} Plan={_navex?.ActivePlanId}");
        if (!string.IsNullOrEmpty(snap.ErrorDetail))
            sb.AppendLine($"Error={snap.ErrorDetail}");
        return sb.ToString();
    }

    private void DrawFoodOptions()
    {
        // 选项打开期间背包可能变化，限频重扫即可。
        if (_clock.ElapsedMs >= _nextFoodRefreshMs)
            RefreshOwnedFoods();

        var plan = _configuration.DutyFlow.GetActiveRunPlan();
        if (UiSelect.Selectable(App.Loc("dutyflow.food_off"), plan.FoodItemId == 0u)) // 不吃
            ChooseFood(plan, 0u);
        for (var i = 0; i < _ownedFoods.Count; i++)
        {
            var food = _ownedFoods[i];
            if (DrawFoodRow(food, plan.FoodItemId))
                ChooseFood(plan, food.ItemId);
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
        var template = App.Loc("config.potion_entry"); // {0}（品级 {1}）
        if (!string.Equals(_cachedFoodEntryTemplate, template, StringComparison.Ordinal))
        {
            _cachedFoodEntryTemplate = template;
            _foodItemLabels.Clear();
        }

        if (_foodItemLabels.TryGetValue(item.ItemId, out var cached)
            && string.Equals(cached.Name, item.Name, StringComparison.Ordinal)
            && cached.ItemLevel == item.ItemLevel)
        {
            return cached.Label;
        }

        var label = $"{App.Loc("config.potion_entry", item.Name, item.ItemLevel)}##{item.ItemId}"; // {0}（品级 {1}）
        _foodItemLabels[item.ItemId] = (item.Name, item.ItemLevel, label);
        return label;
    }

    private ImTextureID? TryGetItemIconHandle(uint itemId)
    {
        var iconId = _icons.GetPotionIconId(itemId);
        if (iconId <= 0 || _textures.GetIcon((uint)iconId) is not { } icon)
            return null;
        return new ImTextureID(icon.ImGuiHandle);
    }

    private void ChooseFood(DutyRunPlan plan, uint itemId)
    {
        plan.FoodItemId = itemId;
        _changed = true;
    }

    private void RefreshOwnedFoods()
    {
        _nextFoodRefreshMs = _clock.ElapsedMs + FoodRefreshIntervalMs;
        _ownedFoods.Clear();
        foreach (var food in _data.GetFoodItems())
        {
            if (_action.ReadItemState(food.ItemId).Owned)
                _ownedFoods.Add(food);
        }
    }

    private string FoodPreview(uint itemId)
    {
        if (itemId == 0u)
            return App.Loc("dutyflow.food_off"); // 不吃

        var foods = _data.GetFoodItems();
        for (var i = 0; i < foods.Count; i++)
        {
            if (foods[i].ItemId == itemId)
                return foods[i].Name;
        }

        return _data.GetItemName(itemId) ?? App.Loc("config.potion_unknown"); // （已失效，请重新选择）
    }
}
