using System.Numerics;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Movement;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程的惰性宿主服务：每帧把 <see cref="DutyFlowWorldSensor"/> 的世界状态交给 <see cref="DutyCycleOrchestrator"/>，
/// 并把得到的移动意图发布给统一运动仲裁。自身不扫描队伍与敌人，也不直接调用任何移动接口。
/// </summary>
[Service]
public sealed class DutyFlowService : IFrameworkUpdate, IMacroMovementSource, IDisposable
{
    private const int MaxNearbyBuffer = 256;
    // 主城里事件 NPC 密集且不按距离排序，容量过小会漏掉修理 NPC。
    private const int MaxInteractables = 128;
    private const float InteractableScanRangeYalms = 60f;
    private const float CutsceneSkipIntervalSec = 1f;
    private const float RepairCloseTimeoutSec = 5f;
    private const float RepairCloseIntervalSec = 0.5f;

    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly DutyFlowCatalog _catalog;
    private readonly DutyFlowEngine _flowEngine;
    private readonly DutyCycleOrchestrator _cycle;
    private readonly StuckWatchdog _watchdog;
    private readonly DutyFlowWorldSensor _world;
    private readonly IMemApiDuty _duty;
    private readonly IMemApiDutyControl _dutyControl;
    private readonly IMemApiAura _auras;
    private readonly IMemApiWorldInteraction _worldInteraction;
    private readonly IMemApiNpcRepair _npcRepair;
    private readonly IMemApiEventDialog _dialog;
    private readonly IClock _clock;
    private readonly IDutyFlowPort? _flowPort;
    private readonly IDutyCyclePort? _cyclePort;
    private readonly DutyFlowTraceBuffer? _trace;
    private readonly DutyFlowRecorder? _recorder;
    private readonly MacroNavexController? _navex;
    private readonly IMemApiNavigation? _navigation;

    private readonly DutyFlowActor[] _nearbyBuffer = new DutyFlowActor[MaxNearbyBuffer];
    private readonly WorldInteractableSnapshot[] _interactScratch = new WorldInteractableSnapshot[MaxInteractables];
    private readonly DutyFlowCatalog _previewCatalog = new();
    private readonly HashSet<uint> _sessionDefeatedBossIds = [];

    private bool _running;
    private DutyCycleState _lastObservedCycleState = DutyCycleState.Stopped;
    private DutyFoodIssue _loggedFoodIssue;
    private bool _skipCutscenes;
    private float _nextCutsceneSkipSec;
    private float _repairCloseDeadlineSec = float.NegativeInfinity;
    private float _nextRepairCloseSec;
    private bool _disposed;
    private DutyFlowWorldState _lastWorldState;
    private bool _hasWorldState;
    private uint _sessionTerritoryId;
    private string _lastNodeId = string.Empty;
    private int _lastNodeIndex;
    private DutyFlowReloadResult? _lastReloadResult;
    private string _lastReloadFeedback = string.Empty;
    private ulong _lastRecordedInteractObjId;
    private int _lastLoggedNavFailNode = -1;
    private int _lastObservedNavNode = -1;

    /// <summary>构造副本流程宿主服务。</summary>
    public DutyFlowService(
        Configuration configuration,
        DutyFlowCatalog catalog,
        DutyFlowEngine flowEngine,
        DutyCycleOrchestrator cycle,
        StuckWatchdog watchdog,
        DutyFlowWorldSensor world,
        IMemApiDuty duty,
        IMemApiDutyControl dutyControl,
        IMemApiAura auras,
        IMemApiWorldInteraction worldInteraction,
        IMemApiNpcRepair npcRepair,
        IMemApiEventDialog dialog,
        IClock clock,
        RuntimePathLayout? pathLayout = null,
        IDutyFlowPort? flowPort = null,
        IDutyCyclePort? cyclePort = null,
        DutyFlowTraceBuffer? trace = null,
        DutyFlowRecorder? recorder = null,
        MacroNavexController? navex = null,
        IMemApiNavigation? navigation = null)
    {
        _configuration = configuration;
        _catalog = catalog;
        _flowEngine = flowEngine;
        _cycle = cycle;
        _watchdog = watchdog;
        _world = world;
        _duty = duty;
        _dutyControl = dutyControl;
        _auras = auras;
        _worldInteraction = worldInteraction;
        _npcRepair = npcRepair;
        _dialog = dialog;
        _clock = clock;
        _pathLayout = pathLayout;
        _flowPort = flowPort;
        _cyclePort = cyclePort;
        _trace = trace;
        _recorder = recorder;
        _navex = navex;
        _navigation = navigation;

        // 自动排本只能由用户当次开启：上次退出时仍在运行的状态不跨重启恢复。
        _configuration.DutyFlow.Enabled = false;
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.DutyFlowFrameUpdate;

    /// <inheritdoc />
    public MacroMovementRequest LatestMacroRequest { get; private set; } = MacroMovementRequest.None;

    /// <summary>当前循环状态。</summary>
    public DutyCycleState CycleState => _cycle.State;

    /// <summary>最近一次错误详情，无错误时为空串。</summary>
    public string ErrorDetail => _cycle.ErrorDetail;

    /// <summary>本轮排本前没有吃上食物的原因。</summary>
    public DutyFoodIssue FoodIssue => _cycle.FoodIssue;

    /// <summary>本次启动后已完成的次数。</summary>
    public int CompletedRuns => _cycle.CompletedRuns;

    /// <summary>当前流程节点下标。</summary>
    public int CurrentNodeIndex => _flowEngine.CurrentNodeIndex;

    /// <summary>当前循环是否处于原地暂停状态。</summary>
    public bool IsPaused => _cycle.IsPaused;

    /// <summary>最近一帧是否处于副本内。</summary>
    public bool LastInDuty => _hasWorldState && _lastWorldState.InDuty;

    /// <summary>最近一帧本地玩家 3D 坐标。</summary>
    public Vector3 LastPlayerPosition => _hasWorldState ? _lastWorldState.PlayerPosition : Vector3.Zero;

    /// <summary>当前实采录制器是否正在录制。</summary>
    public bool IsRecording => _recorder?.IsRecording ?? false;

    /// <summary>最近一次原子重载的结果摘要。</summary>
    public DutyFlowReloadResult? LastReloadResult => _lastReloadResult;

    /// <summary>最近一次重载或跳转操作的反馈文本。</summary>
    public string LastReloadFeedback => _lastReloadFeedback;

    /// <summary>最近一次内层流程端口调用记录。</summary>
    public DutyFlowPortCallRecord LastFlowPortCall => (_flowPort as HostDutyFlowPort)?.LastCall ?? default;

    /// <summary>最近一次外层循环端口调用记录。</summary>
    public DutyFlowPortCallRecord LastCyclePortCall => (_cyclePort as HostDutyCyclePort)?.LastCall ?? default;

    /// <summary>当前流程节点总数。</summary>
    public int TotalNodes => _flowEngine.TotalNodes;

    /// <summary>获取当前运行或预览文档的文件元数据（路径与 SHA-256）。</summary>
    public DutyFlowDocumentMeta? GetActiveDocumentMeta()
    {
        var terrId = _cycle.SelectedDocument?.TerritoryId ?? (_hasWorldState ? _lastWorldState.TerritoryId : 0u);
        if (terrId == 0u)
            return null;
        if (_catalog.TryGetMetadata(terrId, out var meta))
            return meta;
        if (_previewCatalog.TryGetMetadata(terrId, out var previewMeta))
            return previewMeta;
        return null;
    }

    /// <summary>生成当前外层循环与内层引擎的只读调试快照。</summary>
    public DutyCycleDebugSnapshot GetDebugSnapshot() =>
        _cycle.GetDebugSnapshot(_hasWorldState ? _lastWorldState.PlayerPosition : Vector3.Zero, _clock.ElapsedMs / 1000f);

    /// <summary>解析当前 Duties 根目录。</summary>
    public string? ResolveDutiesDirectoryPath() =>
        EncounterHost.ResolveDutiesDirectory(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);

    /// <summary>解析当前流程 JSON 目录。</summary>
    public string? ResolveFlowsDirectoryPath() => ResolveFlowsDirectory();

    /// <summary>按需扫描可用流程文件供 UI 下拉列表使用（不影响正在运行的 <see cref="_catalog"/>）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetAvailableFlows(bool forceReload = false)
    {
        if (!forceReload && _previewCatalog.Documents.Count > 0)
            return _previewCatalog.Documents;

        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir) || !Directory.Exists(flowsDir))
        {
            _previewCatalog.Clear();
            return [];
        }

        if (string.Equals(_previewCatalog.DirectoryPath, flowsDir, StringComparison.OrdinalIgnoreCase))
            _previewCatalog.TryReloadAtomic(out _, keepLastValidOnError: false);
        else
            _previewCatalog.LoadFromDirectory(flowsDir);
        return _previewCatalog.Documents;
    }

    /// <summary>返回当前活跃文档的节点列表，供节点跳转下拉框使用。</summary>
    public IReadOnlyList<DutyFlowNode> GetActiveOrTargetNodes()
    {
        if (_cycle.SelectedDocument is { } active)
            return active.Nodes;
        if (_hasWorldState && _lastWorldState.TerritoryId != 0u)
        {
            if (_catalog.TryGetByTerritory(_lastWorldState.TerritoryId, out var doc))
                return doc.Nodes;
            if (_previewCatalog.TryGetByTerritory(_lastWorldState.TerritoryId, out var pDoc))
                return pDoc.Nodes;
        }

        return [];
    }

    /// <summary>按玩家当前 3D 位置与已击败首领预览最佳续接节点下标。</summary>
    public int PreviewNearestNodeIndex(DutyFlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var pos = _hasWorldState ? _lastWorldState.PlayerPosition : Vector3.Zero;
        return SelectNearestValidNodeIndex(document, pos, CollectMergedDefeatedBossIds(), out _);
    }

    /// <summary>读取流程数据并开始循环。</summary>
    public void StartCycle()
    {
        _configuration.DutyFlow.Enabled = true;
        LoadCatalog();
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        _skipCutscenes = runPlan.AutoSkipCutscene;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        _repairCloseDeadlineSec = float.NegativeInfinity;
        _lastReloadFeedback = string.Empty;
        _lastLoggedNavFailNode = -1;
        _lastObservedNavNode = -1;
        _cycle.Start(BuildCyclePlan(runPlan), _clock.ElapsedMs / 1000f);
        _lastObservedCycleState = _cycle.State;
        _running = true;
        PushTrace(DutyFlowTraceEventKind.State, "StartCycle");
    }

    /// <summary>原地暂停循环：立即撤销移动意图并冻结超时计时，不退本、不清空目录与节点进度。</summary>
    public void PauseCycle()
    {
        if (!_running || _cycle.IsPaused)
            return;

        LatestMacroRequest = MacroMovementRequest.None;
        _cycle.Pause(_clock.ElapsedMs / 1000f);
        PushTrace(DutyFlowTraceEventKind.Pause, "Paused");
    }

    /// <summary>从原地暂停恢复循环。</summary>
    public void ResumeCycle()
    {
        if (!_running || !_cycle.IsPaused)
            return;

        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: false);
        _cycle.Resume(in flowCtx);
        PushTrace(DutyFlowTraceEventKind.Resume, "Resumed");
    }

    /// <summary>
    /// 中止当前循环：排本中则取消排本；副本内则原地停止推进并清空引擎运行态（绝不退本），
    /// 同时保留调试环形缓冲与最后节点摘要以便排查与原地重载续接。
    /// </summary>
    public void AbortCycle()
    {
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        LatestMacroRequest = MacroMovementRequest.None;
        if (_cycle.IsNpcRepairWindowInUse)
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }

        _cycle.Stop();
        _lastObservedCycleState = _cycle.State;
        _lastLoggedNavFailNode = -1;
        _lastObservedNavNode = -1;
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        PushTrace(DutyFlowTraceEventKind.Abort, "Aborted (no forced leave)");
    }

    /// <summary>停止循环，取消排本，并释放流程数据与移动意图。</summary>
    public void StopCycle()
    {
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        LatestMacroRequest = MacroMovementRequest.None;
        // 修理窗口要逐层关闭，停止后再用几帧关完，否则角色会一直停在占用状态。
        if (_cycle.IsNpcRepairWindowInUse)
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }

        _cycle.Stop();
        _lastObservedCycleState = _cycle.State;
        _lastLoggedNavFailNode = -1;
        _lastObservedNavNode = -1;
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        PushTrace(DutyFlowTraceEventKind.Abort, "Stopped");
    }

    /// <summary>直接跳转至当前活跃文档的指定节点。</summary>
    public bool JumpToNode(int nodeIndex, out string feedback)
    {
        if (!_hasWorldState || !_lastWorldState.InDuty)
        {
            feedback = "Not inside a duty.";
            return false;
        }

        var doc = _cycle.SelectedDocument;
        if (doc is null || !_running)
            return ReloadAndResume(DutyFlowResumeMode.ManualNodeIndex, nodeIndex, out feedback);

        if ((uint)nodeIndex >= (uint)doc.Nodes.Count)
        {
            feedback = $"Node index {nodeIndex} out of range (0..{doc.Nodes.Count - 1}).";
            return false;
        }

        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: true);
        var validation = _cycle.ResumeAtNode(doc, nodeIndex, in flowCtx, CollectMergedDefeatedBossIds());
        if (!validation.IsValid)
        {
            feedback = validation.Issues.Count > 0 ? validation.Issues[0].Message : "Validation failed.";
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        feedback = $"Jumped to [{nodeIndex}] {doc.Nodes[nodeIndex].Id}.";
        _lastReloadFeedback = feedback;
        _lastLoggedNavFailNode = -1;
        PushTrace(DutyFlowTraceEventKind.Jump, feedback);
        return true;
    }

    /// <summary>
    /// 热重载用户设置与磁盘 <c>*.flow.json</c>（原子替换 + 严格校验反馈），并按指定模式在副本内续接。
    /// </summary>
    public bool ReloadAndResume(DutyFlowResumeMode mode, int manualNodeIndex = -1) =>
        ReloadAndResume(mode, manualNodeIndex, out _);

    /// <inheritdoc cref="ReloadAndResume(DutyFlowResumeMode, int)" />
    public bool ReloadAndResume(DutyFlowResumeMode mode, int manualNodeIndex, out string feedback)
    {
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        _skipCutscenes = runPlan.AutoSkipCutscene;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        var cyclePlan = BuildCyclePlan(runPlan);
        _cycle.UpdatePlan(cyclePlan);

        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir) || !Directory.Exists(flowsDir))
        {
            feedback = $"DutyFlow directory not found: {flowsDir}";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        DutyFlowReloadResult reloadResult;
        if (!string.Equals(_catalog.DirectoryPath, flowsDir, StringComparison.OrdinalIgnoreCase))
        {
            var count = _catalog.LoadFromDirectory(flowsDir);
            reloadResult = new DutyFlowReloadResult(true, count, _catalog.LastErrors.Count, _catalog.LastErrors.ToArray());
        }
        else
        {
            _catalog.TryReloadAtomic(out reloadResult, keepLastValidOnError: true);
        }

        _lastReloadResult = reloadResult;
        foreach (var err in reloadResult.Errors)
            CoreLogger.Warning($"DutyFlow reload issue: {err.FilePath}: {err.Message}");

        // 同步刷新 UI 预览目录。
        if (!string.Equals(_previewCatalog.DirectoryPath, flowsDir, StringComparison.OrdinalIgnoreCase))
            _previewCatalog.LoadFromDirectory(flowsDir);
        else
            _previewCatalog.TryReloadAtomic(out _, keepLastValidOnError: true);

        if (!_hasWorldState || !_lastWorldState.InDuty)
        {
            feedback = reloadResult.ErrorCount == 0
                ? $"Reloaded {reloadResult.LoadedCount} flows (not in duty)."
                : $"Reload completed with {reloadResult.ErrorCount} error(s).";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Reload, feedback);
            return reloadResult.ErrorCount == 0;
        }

        if (_lastWorldState.IsDutyOver)
        {
            feedback = "Duty is already completed.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        if (_auras.IsBetweenAreas() || _dutyControl.IsInCutscene())
        {
            feedback = "Cannot resolve resume node during cutscene or loading screen.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        if (!_catalog.TryGetByTerritory(_lastWorldState.TerritoryId, out var targetDoc))
        {
            feedback = $"No valid flow found for territory {_lastWorldState.TerritoryId}.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        // 当前副本对应的文件本身存在校验错误时，禁止静默使用旧版直接恢复。
        if (_catalog.TryGetMetadata(targetDoc.TerritoryId, out var activeMeta))
        {
            for (var i = 0; i < reloadResult.Errors.Count; i++)
            {
                if (string.Equals(reloadResult.Errors[i].FilePath, activeMeta.FilePath, StringComparison.OrdinalIgnoreCase))
                {
                    feedback = reloadResult.Errors[i].Message;
                    _lastReloadFeedback = feedback;
                    PushTrace(DutyFlowTraceEventKind.Error, feedback);
                    return false;
                }
            }
        }

        var runnable = _flowEngine.CheckRunnable(targetDoc);
        if (!runnable.IsValid)
        {
            feedback = runnable.Issues.Count > 0 ? runnable.Issues[0].Message : "Flow cannot run on this host.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        var mergedDefeated = CollectMergedDefeatedBossIds();
        int targetIndex;
        switch (mode)
        {
            case DutyFlowResumeMode.ByOriginalNodeId:
            {
                var origId = !string.IsNullOrEmpty(_flowEngine.CurrentNodeId) ? _flowEngine.CurrentNodeId : _lastNodeId;
                targetIndex = -1;
                if (!string.IsNullOrEmpty(origId))
                {
                    for (var i = 0; i < targetDoc.Nodes.Count; i++)
                    {
                        if (string.Equals(targetDoc.Nodes[i].Id, origId, StringComparison.Ordinal))
                        {
                            targetIndex = i;
                            break;
                        }
                    }
                }

                if (targetIndex < 0)
                {
                    feedback = $"Original node '{origId}' no longer exists; choose Nearest or Manual.";
                    _lastReloadFeedback = feedback;
                    PushTrace(DutyFlowTraceEventKind.Error, feedback);
                    return false;
                }

                break;
            }
            case DutyFlowResumeMode.NearestValidNode:
                targetIndex = SelectNearestValidNodeIndex(targetDoc, _lastWorldState.PlayerPosition, mergedDefeated, out _);
                if (targetIndex < 0)
                {
                    feedback = "No valid resume node matched.";
                    _lastReloadFeedback = feedback;
                    return false;
                }

                break;
            case DutyFlowResumeMode.ManualNodeIndex:
                if ((uint)manualNodeIndex >= (uint)targetDoc.Nodes.Count)
                {
                    feedback = $"Manual node index {manualNodeIndex} is out of range (0..{targetDoc.Nodes.Count - 1}).";
                    _lastReloadFeedback = feedback;
                    return false;
                }

                targetIndex = manualNodeIndex;
                break;
            default:
                feedback = $"Unsupported resume mode: {mode}";
                _lastReloadFeedback = feedback;
                return false;
        }

        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: true);
        DutyFlowValidationResult resumeResult;
        if (_running)
        {
            resumeResult = _cycle.ResumeAtNode(targetDoc, targetIndex, in flowCtx, mergedDefeated);
        }
        else
        {
            _configuration.DutyFlow.Enabled = true;
            _running = true;
            resumeResult = _cycle.StartInDutyAtNode(targetDoc, targetIndex, in flowCtx, cyclePlan, mergedDefeated);
        }

        if (!resumeResult.IsValid)
        {
            feedback = resumeResult.Issues.Count > 0 ? resumeResult.Issues[0].Message : "Resume failed.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        _lastObservedCycleState = _cycle.State;
        _lastLoggedNavFailNode = -1;
        feedback = $"Reloaded & resumed at [{targetIndex}] {targetDoc.Nodes[targetIndex].Id} ({mode}).";
        _lastReloadFeedback = feedback;
        PushTrace(DutyFlowTraceEventKind.Reload, feedback);
        return true;
    }

    /// <summary>启动游戏内实采录制。</summary>
    public bool StartRecording(uint conditionId = 0u, string? dutyKey = null, string? displayName = null)
    {
        if (_recorder is null || !_hasWorldState)
            return false;

        _lastRecordedInteractObjId = 0UL;
        _recorder.Start(
            _lastWorldState.TerritoryId,
            conditionId,
            dutyKey,
            displayName,
            _lastWorldState.PlayerLevel,
            _lastWorldState.PlayerPosition);
        PushTrace(DutyFlowTraceEventKind.State, $"Recording started (T={_lastWorldState.TerritoryId})");
        return true;
    }

    /// <summary>停止游戏内实采录制（保留草稿）。</summary>
    public void StopRecording()
    {
        _recorder?.Stop();
        PushTrace(DutyFlowTraceEventKind.State, "Recording stopped");
    }

    /// <summary>校验并原子保存录制草稿，随后触发原子热重载。</summary>
    public DutyFlowRecordSaveResult SaveRecording()
    {
        if (_recorder is null)
            return new DutyFlowRecordSaveResult(false, string.Empty, "Recorder unavailable.", []);

        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory unresolved.", []);

        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        var saveResult = _recorder.ValidateAndSave(flowsDir, runPlan.EntryMode);
        if (saveResult.Succeeded)
        {
            if (string.Equals(_catalog.DirectoryPath, flowsDir, StringComparison.OrdinalIgnoreCase))
                _catalog.TryReloadAtomic(out _lastReloadResult, keepLastValidOnError: true);
            GetAvailableFlows(forceReload: true);
            PushTrace(DutyFlowTraceEventKind.Reload, $"Recorded flow saved: {saveResult.FilePath}");
        }
        else
        {
            PushTrace(DutyFlowTraceEventKind.Error, saveResult.ErrorMessage);
        }

        return saveResult;
    }

    /// <summary>原子保存原始录制数据，供离线工具重新生成流程。</summary>
    public DutyFlowRecordSaveResult SaveRecordingRaw()
    {
        if (_recorder is null)
            return new DutyFlowRecordSaveResult(false, string.Empty, "Recorder unavailable.", []);

        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory unresolved.", []);

        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        var saveResult = _recorder.ValidateAndSaveRecording(flowsDir, runPlan.EntryMode);
        if (saveResult.Succeeded)
            PushTrace(DutyFlowTraceEventKind.State, $"Raw recording saved: {saveResult.FilePath}");
        else
            PushTrace(DutyFlowTraceEventKind.Error, saveResult.ErrorMessage);

        return saveResult;
    }

    /// <inheritdoc />
    public void OnFrameworkUpdate()
    {
        LatestMacroRequest = MacroMovementRequest.None;
        if (_disposed)
            return;

        var recording = _recorder is { IsRecording: true };
        var enabled = _configuration.DutyFlow.Enabled && !_configuration.ShouldDisableInPvp(_duty.IsPvP());
        if (!enabled && !recording)
        {
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        var nowSec = _clock.ElapsedMs / 1000f;
        var inCutscene = _dutyControl.IsInCutscene();
        if (enabled && inCutscene && _skipCutscenes && nowSec >= _nextCutsceneSkipSec)
        {
            _nextCutsceneSkipSec = nowSec + CutsceneSkipIntervalSec;
            _dutyControl.TrySkipCutscene();
        }

        if (!_world.TryTakeFrame(out var world))
            return;

        UpdateSessionTracking(in world);

        if (recording && _recorder is not null)
        {
            var actorCount = CollectNearbyActors();
            var isYesNoOpen = world.InDuty && _dialog.IsOpen();
            _recorder.UpdateFrame(in world, _nearbyBuffer.AsSpan(0, actorCount), isYesNoOpen);
            ObserveRecorderInteraction();
        }

        if (!enabled)
        {
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        if (!_running)
            StartCycle();

        if (_cycle.IsPaused)
            return;

        var flowCtx = BuildFlowContext(nowSec, inCutscene, includeActors: true);
        var step = _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = world.PlayerLevel,
            FlowContext = flowCtx,
            Consumables = new DutyConsumableSnapshot(
                HasFoodBuff: world.FoodRemainingSec is not null,
                FoodRemainingSec: world.FoodRemainingSec ?? 0f,
                HasSpiritbondBuff: false,
                HasCompanyExpBuff: false),
            IsDutyPanelOpen = true
        });

        CaptureLastNodeSummary();
        SyncDefeatedBosses();

        if (_cycle.State != _lastObservedCycleState)
        {
            _lastObservedCycleState = _cycle.State;
            PushTrace(
                step.State == DutyCycleState.Error ? DutyFlowTraceEventKind.Error : DutyFlowTraceEventKind.State,
                step.State == DutyCycleState.Error ? step.ErrorDetail : step.State.ToString());
        }

        if (_cycle.FoodIssue != _loggedFoodIssue)
        {
            _loggedFoodIssue = _cycle.FoodIssue;
            if (_loggedFoodIssue != DutyFoodIssue.None)
                CoreLogger.Warning($"DutyFlow continues without food: {_loggedFoodIssue}");
        }

        if (step.State is DutyCycleState.Finished or DutyCycleState.Error)
        {
            FinishCycle(in step);
            return;
        }

        LatestMacroRequest = ToMacroRequest(step.MoveRequest);
        ObserveNavexFailure(in world);
    }

    private void ObserveNavexFailure(in DutyFlowWorldState world)
    {
        var curNode = CurrentNodeIndex;
        if (curNode != _lastObservedNavNode)
        {
            _lastObservedNavNode = curNode;
            _lastLoggedNavFailNode = -1;
        }

        if (_navex is null)
            return;

        if (_navex.ConsecutiveFailures == 0)
        {
            _lastLoggedNavFailNode = -1;
            return;
        }

        if (!LatestMacroRequest.IsActive
            || _navex.Status != MacroNavigationStatus.Failed
            || _navex.ConsecutiveFailures < 2
            || _lastLoggedNavFailNode == curNode)
        {
            return;
        }

        _lastLoggedNavFailNode = curNode;
        var groundReady = _navigation is { IsAvailable: true, IsGroundReady: true };
        var target = LatestMacroRequest.Destination3D;
        var targetOnMesh = groundReady && (_navigation?.QueryGroundContains(target, 3.0f) ?? false);
        var connected = targetOnMesh && (_navigation?.QueryGroundIsConnected(world.PlayerPosition, target) ?? false);
        var detail = $"Navex path failed (x{_navex.ConsecutiveFailures}, status={_navex.LastPathStatus}): start=({world.PlayerPosition.X:F1},{world.PlayerPosition.Y:F1},{world.PlayerPosition.Z:F1}) -> target=({target.X:F1},{target.Y:F1},{target.Z:F1}), ready={groundReady}, onMesh={targetOnMesh}, connected={connected}, ipcErr='{_navigation?.LastIpcError ?? string.Empty}'";
        PushTrace(DutyFlowTraceEventKind.Error, detail);
        CoreLogger.Warning($"[DutyFlow] {detail}");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        if (_running)
            StopCycle();
    }

    private void CloseRepairWindowAfterStop()
    {
        if (float.IsNegativeInfinity(_repairCloseDeadlineSec))
            return;

        var nowSec = _clock.ElapsedMs / 1000f;
        if (nowSec < _nextRepairCloseSec)
            return;

        _nextRepairCloseSec = nowSec + RepairCloseIntervalSec;
        if (_npcRepair.TryClose() || nowSec >= _repairCloseDeadlineSec)
            _repairCloseDeadlineSec = float.NegativeInfinity;
    }

    /// <summary>循环自行结束时关闭开关但保留最终状态与错误，供界面说明停止原因。</summary>
    private void FinishCycle(in DutyCycleStepResult step)
    {
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        _flowEngine.Stop();
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        if (step.State == DutyCycleState.Error)
            CoreLogger.Warning($"DutyFlow stopped: {step.ErrorDetail}");
        else
            CoreLogger.Info($"DutyFlow finished: runs={step.CompletedRuns}");
    }

    private void UpdateSessionTracking(in DutyFlowWorldState world)
    {
        if (!world.InDuty || (_sessionTerritoryId != 0u && world.TerritoryId != 0u && world.TerritoryId != _sessionTerritoryId))
            _sessionDefeatedBossIds.Clear();

        _sessionTerritoryId = world.TerritoryId;
        _lastWorldState = world;
        _hasWorldState = true;
    }

    private void SyncDefeatedBosses()
    {
        foreach (var bossId in _flowEngine.DefeatedBossDataIds)
            _sessionDefeatedBossIds.Add(bossId);
    }

    private HashSet<uint> CollectMergedDefeatedBossIds()
    {
        var merged = new HashSet<uint>(_sessionDefeatedBossIds);
        foreach (var bossId in _flowEngine.DefeatedBossDataIds)
            merged.Add(bossId);
        return merged;
    }

    private void CaptureLastNodeSummary()
    {
        if (_flowEngine.ActiveDocument is not null)
        {
            _lastNodeId = _flowEngine.CurrentNodeId;
            _lastNodeIndex = _flowEngine.CurrentNodeIndex;
        }
    }

    private void ObserveRecorderInteraction()
    {
        if (_recorder is null || !_recorder.IsRecording)
            return;

        var lastCall = LastFlowPortCall;
        if (!string.Equals(lastCall.OpName, "TryInteract", StringComparison.Ordinal)
            || lastCall.Status != DutyFlowPortStatus.Succeeded
            || lastCall.TargetGameObjectId == 0UL
            || lastCall.TargetGameObjectId == _lastRecordedInteractObjId)
        {
            return;
        }

        _lastRecordedInteractObjId = lastCall.TargetGameObjectId;
        var pos = _lastWorldState.PlayerPosition;
        var kind = DutyInteractableKind.Generic;
        for (var i = 0; i < _nearbyBuffer.Length; i++)
        {
            if (_nearbyBuffer[i].GameObjectId != lastCall.TargetGameObjectId)
                continue;
            pos = _nearbyBuffer[i].Position;
            kind = _nearbyBuffer[i].Kind switch
            {
                DutyFlowActorKind.Chest => DutyInteractableKind.Chest,
                DutyFlowActorKind.Npc => DutyInteractableKind.Npc,
                DutyFlowActorKind.Shortcut => DutyInteractableKind.Shortcut,
                _ => DutyInteractableKind.Generic
            };
            break;
        }

        _recorder.RecordInteraction(lastCall.TargetGameObjectId, lastCall.DataId, kind, pos, _dialog.IsOpen());
    }

    private DutyFlowContext BuildFlowContext(float nowSec, bool inCutscene, bool includeActors)
    {
        var world = _lastWorldState;
        return new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = world.TerritoryId,
            InDuty = world.InDuty,
            InCombat = world.InCombat,
            IsDead = world.IsDead,
            IsBetweenAreas = _auras.IsBetweenAreas(),
            IsCutscene = inCutscene,
            IsDutyStarted = world.IsDutyStarted,
            IsDutyOver = world.IsDutyOver,
            IsPlayerBusy = world.IsCasting || _auras.IsPlayerOccupied(),
            IsYesNoOpen = world.InDuty && _dialog.IsOpen(),
            IsRevivePromptOpen = _dutyControl.IsRevivePromptOpen(),
            PlayerRole = world.PlayerRole,
            PlayerGameObjectId = world.PlayerId,
            PlayerPosition = world.PlayerPosition,
            PartyActors = includeActors ? _world.Party : ReadOnlyMemory<DutyFlowActor>.Empty,
            NearbyActors = includeActors ? _nearbyBuffer.AsMemory(0, CollectNearbyActors()) : ReadOnlyMemory<DutyFlowActor>.Empty
        };
    }

    private void PushTrace(DutyFlowTraceEventKind kind, string detail)
    {
        _trace?.Push(
            _clock.ElapsedMs / 1000f,
            _cycle.State,
            _flowEngine.State,
            _flowEngine.CurrentNodeIndex,
            _flowEngine.CurrentNodeId,
            _flowEngine.ActiveDocument is { } d && (uint)_flowEngine.CurrentNodeIndex < (uint)d.Nodes.Count
                ? d.Nodes[_flowEngine.CurrentNodeIndex].Kind
                : DutyFlowNodeKind.PullAnchor,
            kind,
            detail);
    }

    private static int SelectNearestValidNodeIndex(
        DutyFlowDocument doc,
        Vector3 playerPos,
        IReadOnlySet<uint> defeatedBossIds,
        out float bestDistYalms)
    {
        bestDistYalms = float.MaxValue;
        var nodes = doc.Nodes;
        if (nodes.Count == 0)
            return -1;

        var lastDefeatedBossIdx = -1;
        for (var i = 0; i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Kind == DutyFlowNodeKind.BossArena && node.PrimaryBossDataId != 0u && defeatedBossIds.Contains(node.PrimaryBossDataId))
                lastDefeatedBossIdx = i;
        }

        var best = FindNearestCandidate(nodes, playerPos, defeatedBossIds, minExclusiveIdx: lastDefeatedBossIdx, enforceSameFloor: true, out bestDistYalms);
        if (best >= 0)
            return best;

        best = FindNearestCandidate(nodes, playerPos, defeatedBossIds, minExclusiveIdx: lastDefeatedBossIdx, enforceSameFloor: false, out bestDistYalms);
        if (best >= 0)
            return best;

        best = FindNearestCandidate(nodes, playerPos, defeatedBossIds, minExclusiveIdx: -1, enforceSameFloor: false, out bestDistYalms);
        return best >= 0 ? best : Math.Clamp(lastDefeatedBossIdx + 1, 0, nodes.Count - 1);
    }

    private static int FindNearestCandidate(
        List<DutyFlowNode> nodes,
        Vector3 playerPos,
        IReadOnlySet<uint> defeatedBossIds,
        int minExclusiveIdx,
        bool enforceSameFloor,
        out float bestDistYalms)
    {
        var bestIdx = -1;
        var bestDistSq = float.MaxValue;
        for (var i = Math.Max(0, minExclusiveIdx + 1); i < nodes.Count; i++)
        {
            var node = nodes[i];
            if (node.Kind == DutyFlowNodeKind.BossArena && node.PrimaryBossDataId != 0u && defeatedBossIds.Contains(node.PrimaryBossDataId))
                continue;
            var pos = node.Position.ToVector3();
            if (enforceSameFloor && MathF.Abs(playerPos.Y - pos.Y) > 5f)
                continue;

            var dSq = Vector3.DistanceSquared(playerPos, pos);
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestIdx = i;
            }
        }

        bestDistYalms = bestIdx >= 0 ? MathF.Sqrt(bestDistSq) : float.MaxValue;
        return bestIdx;
    }

    private void LoadCatalog()
    {
        var flowsDir = ResolveFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir) || !Directory.Exists(flowsDir))
        {
            _catalog.Clear();
            CoreLogger.Warning($"DutyFlow data directory not found: {flowsDir}");
            return;
        }

        _catalog.LoadFromDirectory(flowsDir);
        foreach (var error in _catalog.LastErrors)
            CoreLogger.Warning($"DutyFlow data rejected: {error.FilePath}: {error.Message}");
    }

    private string? ResolveFlowsDirectory()
    {
        var custom = _configuration.DutyFlow.CustomFlowsDirectory;
        if (!string.IsNullOrWhiteSpace(custom))
            return custom.Trim();

        var dutiesDir = EncounterHost.ResolveDutiesDirectory(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        return string.IsNullOrWhiteSpace(dutiesDir) ? null : Path.Combine(dutiesDir, "flows");
    }

    /// <summary>合并帧内敌人与附近可交互物件；战斗帧不含门、钥匙等物件，因此物件仍从交互接口读取。</summary>
    private int CollectNearbyActors()
    {
        var enemies = _world.Enemies;
        enemies.CopyTo(_nearbyBuffer);
        var count = enemies.Length;

        var interactCount = _worldInteraction.CopyInteractables(_interactScratch, InteractableScanRangeYalms);
        for (var i = 0; i < interactCount && count < _nearbyBuffer.Length; i++)
        {
            ref readonly var item = ref _interactScratch[i];
            _nearbyBuffer[count++] = new DutyFlowActor
            {
                GameObjectId = item.EntityId,
                DataId = item.DataId,
                Kind = item.Kind switch
                {
                    WorldInteractableKind.Treasure => DutyFlowActorKind.Chest,
                    WorldInteractableKind.EventNpc => DutyFlowActorKind.Npc,
                    WorldInteractableKind.AreaExit => DutyFlowActorKind.Shortcut,
                    _ => DutyFlowActorKind.Interactable
                },
                Position = item.PositionYalms,
                IsInteractable = item.IsInteractable,
                IsRepairNpc = item.Kind == WorldInteractableKind.EventNpc && _npcRepair.IsRepairNpc(item.DataId)
            };
        }

        return count;
    }

    private static MacroMovementRequest ToMacroRequest(in DutyFlowMoveRequest move) =>
        move.IsActive
            ? new MacroMovementRequest(
                IsActive: true,
                Destination3D: move.TargetPosition,
                StopDistanceYalms: move.StopDistanceYalms,
                ForceReplan: move.ShouldReplan,
                ShouldJump: move.ShouldJump,
                DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y))
            : MacroMovementRequest.None;

    private static DutyCyclePlan BuildCyclePlan(DutyRunPlan runPlan)
    {
        var cyclePlan = new DutyCyclePlan
        {
            EntryMode = runPlan.EntryMode,
            SelectionMode = runPlan.SelectionMode,
            TargetTerritoryId = runPlan.TargetTerritoryId,
            TargetConditionId = runPlan.TargetConditionId,
            TargetDutyKey = runPlan.TargetDutyKey,
            TargetRunCount = runPlan.TargetRunCount,
            ExitDutyDelaySec = runPlan.ExitDutyDelaySec,
            RosterStrategy = runPlan.RosterStrategy,
            LootRule = runPlan.LootRule,
            QueueOptions = new DutyQueueOptions
            {
                Unsynced = runPlan.UnrestrictedParty,
                MinimumItemLevel = runPlan.MinimalItemLevel,
                NoEcho = runPlan.SilenceEcho,
                LevelSync = runPlan.LevelSync
            },
            PrepOptions = new DutyPrepOptions
            {
                AutoEquipRecommendedGear = runPlan.AutoEquipRecommendedGear,
                RepairMode = runPlan.RepairMode,
                RepairThresholdPercent = runPlan.RepairThresholdPercent,
                RepairNpcSearchRangeYalms = runPlan.NpcRepairSearchRangeYalms,
                AutoExtractMateria = runPlan.AutoExtractMateria,
                FoodItemId = runPlan.FoodItemId,
                FoodRefreshRemainingSec = runPlan.FoodRefreshRemainingSec
            }
        };

        for (var i = 0; i < runPlan.FixedTrustMemberIds.Count; i++)
            cyclePlan.FixedTrustMemberIds.Add(runPlan.FixedTrustMemberIds[i]);

        for (var i = 0; i < runPlan.LevelBandRules.Count; i++)
        {
            var r = runPlan.LevelBandRules[i];
            cyclePlan.LevelBandRules.Add(new DutyLevelBandRule
            {
                MinLevel = r.MinLevel,
                MaxLevel = r.MaxLevel,
                TerritoryId = r.TerritoryId,
                ContentFinderConditionId = r.ContentFinderConditionId,
                DutyKey = r.DutyKey
            });
        }

        return cyclePlan;
    }
}
