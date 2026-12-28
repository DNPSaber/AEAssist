using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程的惰性宿主服务：每帧把 <see cref="DutyFlowWorldSensor"/> 的世界状态交给 <see cref="DutyCycleOrchestrator"/>，
/// 并把得到的移动意图发布给统一运动仲裁。自身不扫描队伍与敌人，也不直接调用任何移动接口。
/// </summary>
[Service]
public sealed class DutyFlowService : IFrameworkUpdate, IMacroMovementSource, ICombatPositioningDutyContextSource, IDisposable
{
    private const int MaxNearbyBuffer = 256;
    // 主城里事件 NPC 密集且不按距离排序，容量过小会漏掉修理 NPC。
    private const int MaxInteractables = 128;
    private const float InteractableScanRangeYalms = 60f;
    private const float CutsceneSkipIntervalSec = 1f;
    private const float RepairCloseTimeoutSec = 5f;
    private const float RepairCloseIntervalSec = 0.5f;
    private const float NavFailLogThrottleSec = 15f;
    private const float SprintAttemptThrottleSec = 1.0f;
    private const int MaxConsecutiveMissedFrames = 3;
    private const uint DungeonShortcutDataId = 2000700u;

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
    private readonly MovementArbiter? _movementArbiter;
    private readonly IMemApiAction? _actions;
    private readonly IObjectTable? _objectTable;
    private readonly DutyFlowScriptHost? _scriptHost;
    private readonly EncounterHost? _encounterHost;

    private readonly DutyFlowActor[] _nearbyBuffer = new DutyFlowActor[MaxNearbyBuffer];
    private readonly WorldInteractableSnapshot[] _interactScratch = new WorldInteractableSnapshot[MaxInteractables];
    private readonly DutyFlowCatalog _previewCatalog = new();
    private readonly AsyncPreviewFlowLoader _previewLoader = new();
    private readonly HashSet<uint> _sessionDefeatedBossIds = [];

    private bool _running;
    private DutyCycleState _lastObservedCycleState = DutyCycleState.Stopped;
    private DutyFoodIssue _loggedFoodIssue;
    private bool _skipCutscenes;
    private float _nextCutsceneSkipSec;
    private float _repairCloseDeadlineSec = float.NegativeInfinity;
    private float _nextRepairCloseSec;
    private bool _wasRepairWindowInUse;
    private bool _disposed;
    private DutyFlowWorldState _lastWorldState;
    private bool _hasWorldState;
    private bool _sawBetweenAreasSinceLastTick;
    private int _missedFrameCount;
    private uint _sessionTerritoryId;
    private string _lastNodeId = string.Empty;
    private int _lastNodeIndex;
    private DutyFlowReloadResult? _lastReloadResult;
    private string _lastReloadFeedback = string.Empty;
    private ulong _lastRecordedInteractObjId;
    private float _nextNavFailLogSec = float.NegativeInfinity;
    private float _lastSprintAttemptSec = float.NegativeInfinity;
    private int _lastObservedNavNode = -1;
    private StuckRecoveryStage _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
    private uint _visualPreviewScannedTerritoryId;
    private uint _lastPrewarmedTerritoryId;
    private bool _previewCatalogInitialized;
    private string? _previewLoadedCustomFlowsDir;
    private string? _previewLoadedBundledDir;
    private string? _previewLoadedUserDir;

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
        IMemApiNavigation? navigation = null,
        MovementArbiter? movementArbiter = null,
        IMemApiAction? actions = null,
        IObjectTable? objectTable = null,
        DutyFlowScriptHost? scriptHost = null,
        EncounterHost? encounterHost = null)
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
        _movementArbiter = movementArbiter;
        _actions = actions;
        _objectTable = objectTable;
        _scriptHost = scriptHost;
        _encounterHost = encounterHost;

        // 自动排本只能由用户当次开启：上次退出时仍在运行的状态不跨重启恢复。
        _configuration.DutyFlow.Enabled = false;
    }

    /// <inheritdoc />
    public int Priority => UpdatePriorities.DutyFlowFrameUpdate;

    /// <inheritdoc />
    public MacroMovementRequest LatestMacroRequest { get; private set; } = MacroMovementRequest.None;

    /// <summary>当帧副本流程给出的战斗站位锚点快照（供集成层衔接战斗内站位控制器）。</summary>
    public DutyFlowCombatAnchor LatestCombatAnchor { get; private set; } = DutyFlowCombatAnchor.None;

    /// <inheritdoc />
    public CombatPositioningDutyContext CurrentDutyContext
    {
        get
        {
            var anchor = LatestCombatAnchor;
            return new CombatPositioningDutyContext(
                IsDutyFlowEnabled: _configuration.DutyFlow.Enabled,
                IsActive: anchor.IsActive,
                IsNonBossCombatHold: anchor.IsNonBossCombatHold,
                IsBossArena: anchor.IsBossArena,
                IsInsideBossArena: anchor.IsInsideBossArena,
                AnchorPosition: anchor.AnchorPosition,
                LeashRadiusYalms: anchor.LeashRadiusYalms);
        }
    }

    /// <summary>当帧宏观移动是否建议开启冲刺。</summary>
    public bool LatestRequestSprint { get; private set; }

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

    /// <summary>当前是否处于副本内（始终以实时绑定状态为准，避免停用回城后滞留旧副本态）。</summary>
    public bool LastInDuty => _duty.IsBoundByDuty();

    /// <summary>本地玩家当前 3D 坐标（优先取实时对象表，避免停用后沿用旧坐标）。</summary>
    public Vector3 LastPlayerPosition => ResolveLivePlayerPosition();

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
        var liveTerr = _duty.GetCurrentTerritoryId();
        var terrId = _cycle.SelectedDocument?.TerritoryId ?? (liveTerr != 0u ? liveTerr : (_hasWorldState ? _lastWorldState.TerritoryId : 0u));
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
        _cycle.GetDebugSnapshot(ResolveLivePlayerPosition(), _clock.ElapsedMs / 1000f);

    /// <summary>解析当前 Duties 只读基线与可写用户根目录。</summary>
    public (string? BundledDir, string? UserDir) ResolveDutiesDirectories() =>
        EncounterHost.ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);

    /// <summary>解析当前 Duties 根目录。</summary>
    public string? ResolveDutiesDirectoryPath() =>
        ResolveDutiesDirectories().UserDir;

    /// <summary>解析当前流程 JSON 目录（优先用户可写目录）。</summary>
    public string? ResolveFlowsDirectoryPath() => ResolveFlowsDirectories().UserFlowsDir;

    /// <summary>UI 预览目录当前有效内容版本号（每次有效集合变化时单调递增）。</summary>
    public int PreviewCatalogVersion => _previewCatalog.Version;

    /// <summary>后台预览流程加载任务是否仍在进行中。</summary>
    public bool IsPreviewFlowsLoading => _previewLoader.IsLoading;

    /// <summary>返回当前已缓存在内存中的 UI 预览流程列表（零磁盘 I/O）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetCachedAvailableFlows() => _previewCatalog.Documents;

    /// <summary>在框架线程收割已完成的后台预览加载快照（稳态无结果时零锁零分配）。</summary>
    public bool PumpPendingPreviewFlows()
    {
        if (!_previewLoader.TryTakeCompleted(out var completed))
            return false;

        if (!string.IsNullOrEmpty(completed.WarningMessage))
            CoreLogger.Warning(completed.WarningMessage);

        _previewCatalog.AdoptFrom(completed.Catalog);
        UpdatePreviewCatalogCacheKeys(completed.CustomDir, completed.BundledFlowsDir, completed.UserFlowsDir);
        if (completed.ResetVisualPreview)
            _visualPreviewScannedTerritoryId = 0u;
        return true;
    }

    /// <summary>非阻塞地请求刷新 UI 预览流程目录：首次或源路径变化时投递后台线程加载，不阻塞主线程。</summary>
    public void RequestAvailableFlowsRefresh(bool forceReload = false)
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        if (!forceReload && !IsPreviewSourcesChanged(customDir, bundledFlowsDir, userFlowsDir))
            return;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        _previewLoader.StartIfNeeded(customDir, bundledFlowsDir, userFlowsDir, forceReload);
    }

    /// <summary>等待当前后台预览加载任务完成并立即收割结果（仅供测试使用）。</summary>
    internal bool WaitForPendingPreviewFlows(int timeoutMs = 5000)
    {
        var done = _previewLoader.WaitForCompletion(timeoutMs);
        PumpPendingPreviewFlows();
        return done;
    }

    /// <summary>按需扫描可用流程文件供 UI 下拉列表使用（不影响正在运行的 <see cref="_catalog"/>）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetAvailableFlows(bool forceReload = false)
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        if (!forceReload && !IsPreviewSourcesChanged(customDir, bundledFlowsDir, userFlowsDir))
            return _previewCatalog.Documents;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        _previewLoader.InvalidateInFlight();
        SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
        UpdatePreviewCatalogCacheKeys(customDir, bundledFlowsDir, userFlowsDir);
        if (forceReload)
            _visualPreviewScannedTerritoryId = 0u;
        return _previewCatalog.Documents;
    }

    /// <summary>返回当前活跃文档的节点列表，供节点跳转下拉框使用。</summary>
    public IReadOnlyList<DutyFlowNode> GetActiveOrTargetNodes()
    {
        if (_cycle.SelectedDocument is { } active)
            return active.Nodes;
        var terrId = ResolveLiveTerritoryId();
        if (terrId != 0u)
        {
            if (_catalog.TryGetByTerritory(terrId, out var doc))
                return doc.Nodes;
            if (_previewCatalog.TryGetByTerritory(terrId, out var pDoc))
                return pDoc.Nodes;
        }

        return [];
    }

    /// <summary>
    /// 为 3D 场景路点调试叠加层返回只读节点列表（零每帧磁盘 I/O）：
    /// 优先返回正在录制的草稿，其次返回当前运行文档或对应地图的已加载目录，仅在首次进入未扫描地图且预览目录为空时按需扫描一次。
    /// </summary>
    public bool TryGetVisualNodes(uint territoryId, out IReadOnlyList<DutyFlowNode> nodes, out bool isRecordingDraft)
    {
        if (_recorder is { IsRecording: true })
        {
            nodes = _recorder.Nodes;
            isRecordingDraft = true;
            return nodes.Count > 0;
        }

        if (_cycle.SelectedDocument is { } active && (territoryId == 0u || active.TerritoryId == territoryId))
        {
            nodes = active.Nodes;
            isRecordingDraft = false;
            return nodes.Count > 0;
        }

        if (territoryId != 0u)
        {
            if (_catalog.TryGetByTerritory(territoryId, out var catDoc))
            {
                nodes = catDoc.Nodes;
                isRecordingDraft = false;
                return nodes.Count > 0;
            }

            if (_previewCatalog.TryGetByTerritory(territoryId, out var previewDoc))
            {
                nodes = previewDoc.Nodes;
                isRecordingDraft = false;
                return nodes.Count > 0;
            }

            if (_previewCatalog.Documents.Count == 0 && _visualPreviewScannedTerritoryId != territoryId)
            {
                _visualPreviewScannedTerritoryId = territoryId;
                GetAvailableFlows(forceReload: false);
                if (_previewCatalog.TryGetByTerritory(territoryId, out var loadedDoc))
                {
                    nodes = loadedDoc.Nodes;
                    isRecordingDraft = false;
                    return nodes.Count > 0;
                }
            }

            if (_recorder is { NodeCount: > 0 } && _recorder.RecordedTerritoryId == territoryId)
            {
                nodes = _recorder.Nodes;
                isRecordingDraft = true;
                return true;
            }
        }

        nodes = [];
        isRecordingDraft = false;
        return false;
    }

    /// <summary>按玩家当前 3D 位置与已击败首领预览最佳续接节点下标。</summary>
    public int PreviewNearestNodeIndex(DutyFlowDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return SelectNearestValidNodeIndex(document, ResolveLivePlayerPosition(), CollectMergedDefeatedBossIds(), out _);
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
        _wasRepairWindowInUse = false;
        _lastReloadFeedback = string.Empty;
        _nextNavFailLogSec = float.NegativeInfinity;
        _lastSprintAttemptSec = float.NegativeInfinity;
        _lastObservedNavNode = -1;
        _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
        _missedFrameCount = 0;
        _cycle.Start(BuildCyclePlan(runPlan), _clock.ElapsedMs / 1000f);
        if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId != 0u)
            TryPrewarmEncounter(runPlan.TargetTerritoryId);
        _lastObservedCycleState = _cycle.State;
        _running = true;
        PushTrace(DutyFlowTraceEventKind.State, "StartCycle");
        CoreLogger.Info($"[DutyFlow] StartCycle: mode={runPlan.EntryMode}, selection={runPlan.SelectionMode}, targetRuns={runPlan.TargetRunCount}, avgItemLevel={_dutyControl.ReadAverageItemLevel()}");
    }

    /// <summary>原地暂停循环：立即撤销移动意图并冻结超时计时，不退本、不清空目录与节点进度。</summary>
    public void PauseCycle()
    {
        if (!_running || _cycle.IsPaused)
            return;

        LatestMacroRequest = MacroMovementRequest.None;
        LatestCombatAnchor = DutyFlowCombatAnchor.None;
        LatestRequestSprint = false;
        ReleaseMacroMovement();
        _cycle.Pause(_clock.ElapsedMs / 1000f);
        ReleaseExternalCombatControls();
        PushTrace(DutyFlowTraceEventKind.Pause, "Paused");
        CoreLogger.Info($"[DutyFlow] PauseCycle: node=[{CurrentNodeIndex}] {_flowEngine.CurrentNodeId}");
    }

    /// <summary>从原地暂停恢复循环。</summary>
    public void ResumeCycle()
    {
        if (!_running || !_cycle.IsPaused)
            return;

        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: false);
        _cycle.Resume(in flowCtx);
        PushTrace(DutyFlowTraceEventKind.Resume, "Resumed");
        CoreLogger.Info($"[DutyFlow] ResumeCycle: node=[{CurrentNodeIndex}] {_flowEngine.CurrentNodeId}");
    }

    /// <summary>
    /// 中止当前循环：排本中则取消排本；副本内则原地停止推进并清空引擎运行态（绝不退本），
    /// 同时保留调试环形缓冲与最后节点摘要以便排查与原地重载续接。
    /// </summary>
    public void AbortCycle() => StopCore("Aborted (no forced leave)", nameof(AbortCycle));

    /// <summary>停止循环，取消排本，并释放流程数据与移动意图。</summary>
    public void StopCycle() => StopCore("Stopped", nameof(StopCycle));

    private void StopCore(string traceMessage, string logLabel)
    {
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        ClearPublishedOutputs();
        ReleaseMacroMovement();
        // 修理窗口要逐层关闭，停止后再用几帧关完，否则角色会一直停在占用状态。
        if (_cycle.IsNpcRepairWindowInUse || _wasRepairWindowInUse)
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }

        _wasRepairWindowInUse = false;
        _cycle.Stop();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _scriptHost?.UnloadAll();
        _hasWorldState = false;
        _sawBetweenAreasSinceLastTick = false;
        _missedFrameCount = 0;
        _lastObservedCycleState = _cycle.State;
        _nextNavFailLogSec = float.NegativeInfinity;
        _lastSprintAttemptSec = float.NegativeInfinity;
        _lastObservedNavNode = -1;
        _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
        _lastPrewarmedTerritoryId = 0u;
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        PushTrace(DutyFlowTraceEventKind.Abort, traceMessage);
        CoreLogger.Info($"[DutyFlow] {logLabel}: lastNode=[{_lastNodeIndex}] {_lastNodeId}");
    }

    private void ClearPublishedOutputs()
    {
        LatestMacroRequest = MacroMovementRequest.None;
        LatestCombatAnchor = DutyFlowCombatAnchor.None;
        LatestRequestSprint = false;
    }

    /// <summary>直接跳转至当前活跃文档的指定节点。</summary>
    public bool JumpToNode(int nodeIndex, out string feedback)
    {
        if (!_duty.IsBoundByDuty())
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

        LatestMacroRequest = MacroMovementRequest.None;
        LatestCombatAnchor = DutyFlowCombatAnchor.None;
        LatestRequestSprint = false;
        ReleaseMacroMovement();
        SyncTrackedPrimaryBossDataId();

        feedback = $"Jumped to [{nodeIndex}] {doc.Nodes[nodeIndex].Id}.";
        _lastReloadFeedback = feedback;
        _nextNavFailLogSec = float.NegativeInfinity;
        PushTrace(DutyFlowTraceEventKind.Jump, feedback);
        CoreLogger.Info($"[DutyFlow] {feedback}");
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
        ContentPackLocator.InvalidateCache();
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        _skipCutscenes = runPlan.AutoSkipCutscene;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        var cyclePlan = BuildCyclePlan(runPlan);
        _cycle.UpdatePlan(cyclePlan);

        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var hasBundled = !string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir);
        var hasUser = !string.IsNullOrWhiteSpace(userFlowsDir) && Directory.Exists(userFlowsDir);
        if (!hasBundled && !hasUser)
        {
            feedback = $"DutyFlow directory not found: {userFlowsDir ?? bundledFlowsDir}";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out var reloadResult);

        _lastReloadResult = reloadResult;
        foreach (var err in reloadResult.Errors)
            CoreLogger.Warning($"DutyFlow reload issue: {err.FilePath}: {err.Message}");

        // 同步刷新 UI 预览目录并更新源路径缓存键。
        _previewLoader.InvalidateInFlight();
        SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out _);
        var customDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        UpdatePreviewCatalogCacheKeys(customDir, bundledFlowsDir, userFlowsDir);

        var liveDutyOver = _duty.IsOver();
        var liveInDuty = _duty.IsBoundByDuty() || liveDutyOver;
        var liveTerritoryId = ResolveLiveTerritoryId();
        if (!liveInDuty)
        {
            feedback = reloadResult.ErrorCount == 0
                ? $"Reloaded {reloadResult.LoadedCount} flows (not in duty)."
                : $"Reload completed with {reloadResult.ErrorCount} error(s).";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Reload, feedback);
            return reloadResult.ErrorCount == 0;
        }

        if (liveDutyOver || (_hasWorldState && _lastWorldState.TerritoryId == liveTerritoryId && _lastWorldState.IsDutyOver))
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

        if (liveTerritoryId == 0u || !_catalog.TryGetByTerritory(liveTerritoryId, out var targetDoc))
        {
            feedback = $"No valid flow found for territory {liveTerritoryId}.";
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

        _scriptHost?.ClearNegativeCache();
        _scriptHost?.UnloadAll();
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
                targetIndex = SelectNearestValidNodeIndex(targetDoc, ResolveLivePlayerPosition(), mergedDefeated, out _);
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

        var prevTrackedBossId = _world.TrackedPrimaryBossDataId;
        var resumeNode = targetDoc.Nodes[targetIndex];
        _world.TrackedPrimaryBossDataId = resumeNode.Kind == DutyFlowNodeKind.BossArena ? resumeNode.PrimaryBossDataId : 0u;
        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: true);
        var wasRunning = _running;
        DutyFlowValidationResult resumeResult = wasRunning
            ? _cycle.ResumeAtNode(targetDoc, targetIndex, in flowCtx, mergedDefeated)
            : _cycle.StartInDutyAtNode(targetDoc, targetIndex, in flowCtx, cyclePlan, mergedDefeated);

        if (!resumeResult.IsValid)
        {
            if (!wasRunning)
            {
                _cycle.Stop();
                ReleaseExternalCombatControls();
                _world.TrackedPrimaryBossDataId = 0u;
            }
            else
            {
                _world.TrackedPrimaryBossDataId = prevTrackedBossId;
            }

            feedback = resumeResult.Issues.Count > 0 ? resumeResult.Issues[0].Message : "Resume failed.";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        _configuration.DutyFlow.Enabled = true;
        _running = true;
        LatestMacroRequest = MacroMovementRequest.None;
        LatestCombatAnchor = DutyFlowCombatAnchor.None;
        LatestRequestSprint = false;
        ReleaseMacroMovement();
        SyncTrackedPrimaryBossDataId();
        _lastObservedCycleState = _cycle.State;
        _nextNavFailLogSec = float.NegativeInfinity;
        feedback = $"Reloaded & resumed at [{targetIndex}] {targetDoc.Nodes[targetIndex].Id} ({mode}).";
        _lastReloadFeedback = feedback;
        PushTrace(DutyFlowTraceEventKind.Reload, feedback);
        CoreLogger.Info($"[DutyFlow] {feedback}");
        return true;
    }

    /// <summary>启动游戏内实采录制。</summary>
    public bool StartRecording(uint conditionId = 0u, string? dutyKey = null, string? displayName = null)
    {
        if (_recorder is null)
            return false;

        var liveTerritoryId = ResolveLiveTerritoryId();
        if (liveTerritoryId == 0u)
            return false;

        var livePlayer = _objectTable?.LocalPlayer;
        var playerPos = ResolveLivePlayerPosition();
        var playerLevel = livePlayer is not null
            ? livePlayer.Level
            : (_hasWorldState && _lastWorldState.TerritoryId == liveTerritoryId ? _lastWorldState.PlayerLevel : (byte)1);

        _lastRecordedInteractObjId = 0UL;
        _recorder.Start(
            liveTerritoryId,
            conditionId,
            dutyKey,
            displayName,
            playerLevel,
            playerPos);
        PushTrace(DutyFlowTraceEventKind.State, $"Recording started (T={liveTerritoryId})");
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
            var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
            SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out _lastReloadResult);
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
        using var updateLease = FrameworkUpdateScope.Enter();
        var updateScope = updateLease.Scope!;
        // 入口先使副本流程/锚点发布槽无效，只有本次完整走完才重新标记有效。
        updateScope.InvalidateDutyMovement();
        try
        {
            OnFrameworkUpdateCore();
            // 本次流程输出（含脱战短缺帧的现有保留策略）发布给同一次 Update 的 P11。
            var macro = LatestMacroRequest;
            var dutyContext = CurrentDutyContext;
            updateScope.PublishDutyMovement(in macro, in dutyContext);
        }
        catch
        {
            ClearPublishedOutputs();
            updateScope.InvalidateDutyMovement();
            throw;
        }
    }

    private void OnFrameworkUpdateCore()
    {
        if (_disposed)
        {
            ClearPublishedOutputs();
            return;
        }

        PumpPendingPreviewFlows();

        var recording = _recorder is { IsRecording: true };
        var enabled = _configuration.DutyFlow.Enabled && !_configuration.ShouldDisableInPvp(_duty.IsPvP());
        if (!enabled && !recording)
        {
            // 中止后仍可在原地恢复，此处只跟踪副本会话。
            if (_sessionDefeatedBossIds.Count > 0 && !_auras.IsBetweenAreas())
                UpdateSessionTracking(_duty.IsBoundByDuty() || _duty.IsOver(), _duty.GetCurrentTerritoryId());
            ClearPublishedOutputs();
            _hasWorldState = false;
            _missedFrameCount = 0;
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        var nowSec = _clock.ElapsedMs / 1000f;
        var inCutscene = _dutyControl.IsInCutscene();
        var betweenAreas = _auras.IsBetweenAreas();
        if (betweenAreas)
        {
            _sawBetweenAreasSinceLastTick = true;
            ClearPublishedOutputs();
        }

        if (enabled && !_cycle.IsPaused && inCutscene && _skipCutscenes && nowSec >= _nextCutsceneSkipSec)
        {
            _nextCutsceneSkipSec = nowSec + CutsceneSkipIntervalSec;
            _dutyControl.TrySkipCutscene();
        }

        // 单帧丢帧在脱战推进期保持上一帧意图避免误撤销（剥离一次性边沿位 ForceReplan/ShouldJump）；
        // 连续丢帧、切图、战斗中或活跃战斗锚点期间立即撤销，防止与已进入 OnFrameUnavailable 的避险/战斗走位抢权拉跑。
        if (!_world.TryTakeFrame(out var world))
        {
            _missedFrameCount++;
            var inCombatNow = _auras.IsInCombat() || (_hasWorldState && _lastWorldState.InCombat);
            if (_missedFrameCount >= MaxConsecutiveMissedFrames
                || betweenAreas
                || inCombatNow
                || LatestCombatAnchor.IsActive)
            {
                ClearPublishedOutputs();
            }
            else if (LatestMacroRequest.IsActive)
            {
                LatestMacroRequest = LatestMacroRequest with
                {
                    ForceReplan = false,
                    ShouldJump = false
                };
            }
            return;
        }

        _missedFrameCount = 0;
        UpdateSessionTracking(world.InDuty, world.TerritoryId);
        _lastWorldState = world;
        _hasWorldState = true;

        if (recording && _recorder is not null)
        {
            var actorCount = CollectNearbyActors();
            var isYesNoOpen = world.InDuty && _dialog.IsOpen();
            _recorder.UpdateFrame(in world, _nearbyBuffer.AsSpan(0, actorCount), isYesNoOpen);
            ObserveRecorderInteraction(actorCount);
        }

        if (!enabled)
        {
            ClearPublishedOutputs();
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        if (!_running)
            StartCycle();

        if (_cycle.IsPaused)
        {
            ClearPublishedOutputs();
            return;
        }

        var flowCtx = BuildFlowContext(nowSec, inCutscene, includeActors: true);
        _sawBetweenAreasSinceLastTick = false;
        var step = _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = world.PlayerLevel,
            PlayerItemLevel = _dutyControl.ReadAverageItemLevel(),
            DutyItemLevelRequired = _dutyControl.GetDutyItemLevelRequired,
            FlowContext = flowCtx,
            TrustCandidates = CollectTrustCandidates(),
            Consumables = new DutyConsumableSnapshot(
                HasFoodBuff: world.FoodRemainingSec is not null,
                FoodRemainingSec: world.FoodRemainingSec ?? 0f,
                HasSpiritbondBuff: false,
                HasCompanyExpBuff: false),
            IsDutyPanelOpen = true
        });

        CaptureLastNodeSummary();
        if (step.SelectedTerritoryId != 0u)
            TryPrewarmEncounter(step.SelectedTerritoryId);
        SyncDefeatedBosses();
        SyncTrackedPrimaryBossDataId();
        if (_cycle.IsNpcRepairWindowInUse)
            _wasRepairWindowInUse = true;
        else if (step.State is not (DutyCycleState.Preparing or DutyCycleState.Error))
            _wasRepairWindowInUse = false;

        if (_cycle.State != _lastObservedCycleState)
        {
            var prevState = _lastObservedCycleState;
            _lastObservedCycleState = _cycle.State;
            var detail = step.State == DutyCycleState.Error ? step.ErrorDetail : step.State.ToString();
            PushTrace(
                step.State == DutyCycleState.Error ? DutyFlowTraceEventKind.Error : DutyFlowTraceEventKind.State,
                detail);
            CoreLogger.Info($"[DutyFlow] CycleState {prevState} -> {step.State} (territory={step.SelectedTerritoryId}, runs={step.CompletedRuns}/{step.TargetRuns})");
        }

        if (_cycle.FoodIssue != _loggedFoodIssue)
        {
            _loggedFoodIssue = _cycle.FoodIssue;
            if (_loggedFoodIssue != DutyFoodIssue.None)
                CoreLogger.Warning($"DutyFlow continues without food: {_loggedFoodIssue}");
        }

        ObserveWatchdogStage(step.FlowResult.StuckDecision, _flowEngine.WatchdogStage);

        if (step.State is DutyCycleState.Finished or DutyCycleState.Error)
        {
            ClearPublishedOutputs();
            FinishCycle(in step);
            return;
        }

        if (betweenAreas)
        {
            ClearPublishedOutputs();
            return;
        }

        LatestCombatAnchor = step.FlowResult.CombatAnchor;
        LatestRequestSprint = step.MoveRequest.IsActive && step.MoveRequest.RequestSprint;
        LatestMacroRequest = ToMacroRequest(step.MoveRequest);
        TryTriggerMacroSprint(in world, nowSec, inCutscene, betweenAreas);
        ObserveNavexFailure(in world, nowSec);
    }

    private void TryPrewarmEncounter(uint territoryId)
    {
        if (_encounterHost is null || territoryId == 0u || territoryId == _lastPrewarmedTerritoryId)
            return;
        if (!_configuration.Mechanics.ComputeIsEffectivelyActive())
            return;

        _lastPrewarmedTerritoryId = territoryId;
        _encounterHost.PrewarmTerritory(territoryId);
    }

    private void TryTriggerMacroSprint(in DutyFlowWorldState world, float nowSec, bool inCutscene, bool betweenAreas)
    {
        if (!LatestRequestSprint
            || !LatestMacroRequest.IsActive
            || _actions is null
            || world.PlayerId == 0UL
            || world.IsCasting
            || world.IsDead
            || world.InCombat
            || inCutscene
            || betweenAreas
            || _auras.IsPlayerOccupied()
            || _actions.AnimationLock > 0f
            || IsMovementBlockedExternally()
            || (nowSec - _lastSprintAttemptSec) < SprintAttemptThrottleSec)
        {
            return;
        }

        if (!_actions.IsActionOffCooldown(SharedCombatFacts.SprintActionId)
            || _actions.GetCooldownMs(SharedCombatFacts.SprintActionId) > 0f)
        {
            return;
        }

        // 与 P5 共享本次 Update 的动作请求配额：P5 已尝试请求时本帧等待下次复核，不重复发第二发。
        if (!FrameworkUpdateScope.TryConsumeActionRequest(ActionRequestSource.DutyFlowSprint))
            return;
        _lastSprintAttemptSec = nowSec;
        _actions.TryUseAction(
            SharedCombatFacts.SprintActionId,
            NativeActionKind.Action,
            ResolvedActionTarget.ForObjectId(world.PlayerId));
    }

    internal static bool TryTransitionLoggedWatchdogStage(
        StuckRecoveryStage previousLoggedStage,
        StuckRecoveryStage decisionStage,
        StuckRecoveryStage liveWatchdogStage,
        out StuckRecoveryStage nextLoggedStage)
    {
        // 非移动帧或看门狗被外部抢占/占用态冻结时，decisionStage 会回落为 Normal，
        // 但 liveWatchdogStage 仍保留冻结前真实阶段；此时不得误报 recovered -> Normal 造成高频翻转刷屏。
        var effectiveStage = decisionStage != StuckRecoveryStage.Normal
            ? decisionStage
            : liveWatchdogStage;

        if (effectiveStage == previousLoggedStage)
        {
            nextLoggedStage = previousLoggedStage;
            return false;
        }

        nextLoggedStage = effectiveStage;
        return true;
    }

    private void ObserveWatchdogStage(
        StuckRecoveryDecision stuck,
        StuckRecoveryStage liveWatchdogStage)
    {
        if (!TryTransitionLoggedWatchdogStage(_lastLoggedWatchdogStage, stuck.Stage, liveWatchdogStage, out var nextStage))
            return;

        var prev = _lastLoggedWatchdogStage;
        _lastLoggedWatchdogStage = nextStage;
        if (nextStage != StuckRecoveryStage.Normal)
        {
            CoreLogger.Warning($"[DutyFlow] Watchdog {prev} -> {nextStage} (stuck={stuck.StuckDurationSec:F1}s, node=[{CurrentNodeIndex}] {_flowEngine.CurrentNodeId})");
        }
        else if (prev != StuckRecoveryStage.Normal)
        {
            CoreLogger.Info($"[DutyFlow] Watchdog recovered: {prev} -> Normal (node=[{CurrentNodeIndex}] {_flowEngine.CurrentNodeId})");
        }
    }

    private void ObserveNavexFailure(in DutyFlowWorldState world, float nowSec)
    {
        var curNode = CurrentNodeIndex;
        if (curNode != _lastObservedNavNode)
        {
            _lastObservedNavNode = curNode;
            _nextNavFailLogSec = float.NegativeInfinity;
        }

        if (_navex is null)
            return;

        if (_navex.ConsecutiveFailures == 0)
        {
            _nextNavFailLogSec = float.NegativeInfinity;
            return;
        }

        if (!LatestMacroRequest.IsActive
            || _navex.Status != MacroNavigationStatus.Failed
            || _navex.ConsecutiveFailures < 2
            || nowSec < _nextNavFailLogSec)
        {
            return;
        }

        _nextNavFailLogSec = nowSec + NavFailLogThrottleSec;
        var groundReady = _navigation is { IsAvailable: true, IsGroundReady: true };
        var target = LatestMacroRequest.Destination3D;
        var startOnMesh = groundReady && (_navigation?.QueryGroundContains(world.PlayerPosition, 3.0f) ?? false);
        var targetOnMesh = groundReady && (_navigation?.QueryGroundContains(target, 3.0f) ?? false);
        var connected = startOnMesh && targetOnMesh && (_navigation?.QueryGroundIsConnected(world.PlayerPosition, target) ?? false);
        var detail = $"Navex path failed (x{_navex.ConsecutiveFailures}, status={_navex.LastPathStatus}, epoch={_navex.LastKnownSessionEpoch}): start=({world.PlayerPosition.X:F1},{world.PlayerPosition.Y:F1},{world.PlayerPosition.Z:F1}) -> target=({target.X:F1},{target.Y:F1},{target.Z:F1}), ready={groundReady}, startOnMesh={startOnMesh}, targetOnMesh={targetOnMesh}, connected={connected}, ipcErr='{_navigation?.LastIpcError ?? string.Empty}'";
        PushTrace(DutyFlowTraceEventKind.Error, detail);
        CoreLogger.Warning($"[DutyFlow] {detail}");
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        _previewLoader.Dispose();
        if (_running)
            StopCycle();
        _scriptHost?.UnloadAll();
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
        ReleaseMacroMovement();
        // Error 与正常结束路径同样检查修理窗口是否仍打开，避免角色卡死在 NPC 修理占用态。
        if (_cycle.IsNpcRepairWindowInUse || _wasRepairWindowInUse)
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }
        _wasRepairWindowInUse = false;
        _hasWorldState = false;
        _sawBetweenAreasSinceLastTick = false;
        _missedFrameCount = 0;
        _flowEngine.Stop();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
        if (step.State == DutyCycleState.Error)
            CoreLogger.Warning($"DutyFlow stopped: {step.ErrorDetail}");
        else
            CoreLogger.Info($"DutyFlow finished: runs={step.CompletedRuns}");
    }

    private void UpdateSessionTracking(bool inDuty, uint territoryId)
    {
        if (!inDuty || (_sessionTerritoryId != 0u && territoryId != 0u && territoryId != _sessionTerritoryId))
            _sessionDefeatedBossIds.Clear();

        if (!inDuty || territoryId != 0u)
            _sessionTerritoryId = inDuty ? territoryId : 0u;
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

    private void ObserveRecorderInteraction(int actorCount)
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
        var limit = Math.Min(actorCount, _nearbyBuffer.Length);
        for (var i = 0; i < limit; i++)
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
        var liveTerritoryId = _duty.GetCurrentTerritoryId();
        var useCached = _hasWorldState && (liveTerritoryId == 0u || _lastWorldState.TerritoryId == liveTerritoryId);
        var world = useCached ? _lastWorldState : default;
        var livePlayer = _objectTable?.LocalPlayer;
        var liveDutyOver = _duty.IsOver();
        var inDuty = useCached ? world.InDuty : (_duty.IsBoundByDuty() || liveDutyOver);
        var territoryId = liveTerritoryId != 0u ? liveTerritoryId : world.TerritoryId;
        var playerPos = useCached ? world.PlayerPosition : ResolveLivePlayerPosition();
        var playerId = useCached ? world.PlayerId : (livePlayer?.GameObjectId ?? 0UL);
        var isDutyOver = useCached ? world.IsDutyOver : liveDutyOver;
        var isDutyStarted = useCached ? world.IsDutyStarted : (_duty.IsDutyStarted() == true && !liveDutyOver);
        var playerRole = useCached ? world.PlayerRole : ResolveLivePlayerRole(livePlayer);

        var macroFeedback = ReadMacroFeedback();

        return new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = territoryId,
            InDuty = inDuty,
            InCombat = useCached ? world.InCombat : _auras.IsInCombat(),
            IsDead = useCached ? world.IsDead : (livePlayer?.IsDead == true),
            IsBetweenAreas = _auras.IsBetweenAreas(),
            SawBetweenAreas = _sawBetweenAreasSinceLastTick || _auras.IsBetweenAreas(),
            IsCutscene = inCutscene,
            IsDutyStarted = isDutyStarted,
            IsDutyOver = isDutyOver,
            IsPlayerBusy = (useCached ? world.IsCasting : (livePlayer?.IsCasting == true)) || _auras.IsPlayerOccupied(),
            IsYesNoOpen = inDuty && _dialog.IsOpen(),
            IsRevivePromptOpen = _dutyControl.IsRevivePromptOpen(),
            PlayerRole = playerRole,
            PlayerGameObjectId = playerId,
            PlayerPosition = playerPos,
            EncounterInBossBattle = useCached ? world.EncounterInBossBattle : _duty.InBossBattle(),
            CurrentTargetGameObjectId = useCached ? world.CurrentTargetObjectId : 0UL,
            IsMovementBlockedExternally = macroFeedback.BlockKind == MacroNavigationBlockKind.ExternalPreemption,
            MacroBlockKind = macroFeedback.BlockKind,
            IsMacroNavArrivedShort = macroFeedback.IsArrivedShort,
            MacroNavConsecutiveFailures = macroFeedback.ConsecutiveFailures,
            WasMacroMovingLastFrame = macroFeedback.WasMovingLastFrame,
            PartyActors = includeActors ? _world.Party : ReadOnlyMemory<DutyFlowActor>.Empty,
            NearbyActors = includeActors ? _nearbyBuffer.AsMemory(0, CollectNearbyActors()) : ReadOnlyMemory<DutyFlowActor>.Empty
        };
    }

    private (MacroNavigationBlockKind BlockKind, bool IsArrivedShort, int ConsecutiveFailures, bool WasMovingLastFrame) ReadMacroFeedback()
    {
        if (_movementArbiter is not null)
        {
            var fb = _movementArbiter.GetMacroFeedback();
            var blockKind = fb.BlockKind switch
            {
                MovementMacroBlockKind.ExternalPreemption => MacroNavigationBlockKind.ExternalPreemption,
                MovementMacroBlockKind.NavexPlanning => MacroNavigationBlockKind.NavexPlanning,
                MovementMacroBlockKind.NavexFailed => MacroNavigationBlockKind.NavexFailed,
                MovementMacroBlockKind.NavexPartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
                _ => MacroNavigationBlockKind.None
            };
            return (blockKind, fb.IsMacroArrivedShort, fb.MacroConsecutiveFailures, fb.WasMacroDrivingMovement);
        }

        if (_navex is null)
            return (MacroNavigationBlockKind.None, false, 0, false);

        var fallbackKind = _navex.Status switch
        {
            MacroNavigationStatus.Planning => MacroNavigationBlockKind.NavexPlanning,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted => MacroNavigationBlockKind.NavexFailed,
            MacroNavigationStatus.PartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
            _ => MacroNavigationBlockKind.None
        };
        return (fallbackKind, _navex.IsArrivedShort, _navex.ConsecutiveFailures, false);
    }

    private void ReleaseMacroMovement()
    {
        if (_movementArbiter is not null)
            _movementArbiter.ReleaseMacroOwnership();
        else
            _navex?.Stop();
    }

    private void ReleaseExternalCombatControls()
    {
        if (_flowPort is HostDutyFlowPort hostPort)
            hostPort.ReleaseExternalCombatControls();
    }

    private void SyncTrackedPrimaryBossDataId()
    {
        var doc = _flowEngine.ActiveDocument ?? _cycle.SelectedDocument;
        var idx = _flowEngine.CurrentNodeIndex;
        if (doc is not null && (uint)idx < (uint)doc.Nodes.Count)
        {
            var node = doc.Nodes[idx];
            _world.TrackedPrimaryBossDataId = node.Kind == DutyFlowNodeKind.BossArena ? node.PrimaryBossDataId : 0u;
            return;
        }

        _world.TrackedPrimaryBossDataId = 0u;
    }

    /// <summary>
    /// 收集当前可用的亲信候选队员列表；当前 <see cref="IMemApiDutyControl"/> 尚未提供亲信面板队员等级读取接口，
    /// 保留零分配接缝供后续补齐（<see cref="DutyRosterStrategy.FixedRoster"/> 仍直接按方案配置生效）。
    /// </summary>
    private static ReadOnlyMemory<DutyTrustMember> CollectTrustCandidates() => ReadOnlyMemory<DutyTrustMember>.Empty;

    private static DutyFlowRoleCategory ResolveLivePlayerRole(IPlayerCharacter? livePlayer)
    {
        if (livePlayer is null)
            return DutyFlowRoleCategory.None;

        var rowId = livePlayer.ClassJob.RowId;
        var jobId = Enum.IsDefined((JobId)rowId) ? (JobId)rowId : (JobId?)null;
        return CombatPositioningController.ResolveEffectiveRole(jobId, fallbackRole: null) switch
        {
            JobRole.Tank => DutyFlowRoleCategory.Tank,
            JobRole.MeleeDps => DutyFlowRoleCategory.Melee,
            JobRole.RangedDps => DutyFlowRoleCategory.Ranged,
            JobRole.Healer => DutyFlowRoleCategory.Healer,
            JobRole.MagicDps => DutyFlowRoleCategory.Caster,
            _ => DutyFlowRoleCategory.None
        };
    }

    private bool IsMovementBlockedExternally() =>
        MovementService.IsMacroMovementBlockedBy(_movementArbiter, _navex);

    private uint ResolveLiveTerritoryId()
    {
        var live = _duty.GetCurrentTerritoryId();
        return live != 0u ? live : (_hasWorldState ? _lastWorldState.TerritoryId : 0u);
    }

    private Vector3 ResolveLivePlayerPosition()
    {
        if (_objectTable?.LocalPlayer is { } player)
            return player.Position;

        return _hasWorldState ? _lastWorldState.PlayerPosition : Vector3.Zero;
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
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var hasBundled = !string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir);
        var hasUser = !string.IsNullOrWhiteSpace(userFlowsDir) && Directory.Exists(userFlowsDir);
        if (!hasBundled && !hasUser)
        {
            _catalog.Clear();
            CoreLogger.Warning($"DutyFlow data directory not found: {userFlowsDir ?? bundledFlowsDir}");
            return;
        }

        SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
        foreach (var error in _catalog.LastErrors)
            CoreLogger.Warning($"DutyFlow data rejected: {error.FilePath}: {error.Message}");
    }

    private bool IsPreviewSourcesChanged(string customDir, string? bundledFlowsDir, string? userFlowsDir) =>
        !_previewCatalogInitialized
        || !string.Equals(_previewLoadedCustomFlowsDir, customDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase);

    private void UpdatePreviewCatalogCacheKeys(string customDir, string? bundledFlowsDir, string? userFlowsDir)
    {
        _previewCatalogInitialized = true;
        _previewLoadedCustomFlowsDir = customDir;
        _previewLoadedBundledDir = bundledFlowsDir;
        _previewLoadedUserDir = userFlowsDir;
    }

    internal (string? BundledFlowsDir, string? UserFlowsDir) ResolveFlowsDirectories()
    {
        var custom = _configuration.DutyFlow.CustomFlowsDirectory;
        if (!string.IsNullOrWhiteSpace(custom))
            return (null, custom.Trim());

        var (bundledDutiesDir, userDutiesDir) = ResolveDutiesDirectories();
        var bundledFlows = string.IsNullOrWhiteSpace(bundledDutiesDir) ? null : Path.Combine(bundledDutiesDir, "flows");
        var userFlows = string.IsNullOrWhiteSpace(userDutiesDir) ? null : Path.Combine(userDutiesDir, "flows");
        return (bundledFlows, userFlows);
    }

    /// <summary>
    /// flow JSON 优先经官方内容包索引解析出真实物理文件路径列表（零临时目录复制），
    /// 物理 duties/flows 目录补齐未命中项；用户目录仍作为更高级覆盖交由 <see cref="DutyFlowCatalog"/> 原子增量合并。
    /// CustomFlowsDirectory 保持完全替代默认根（不叠加官方包）。
    /// </summary>
    private int SyncFlowsCatalog(
        DutyFlowCatalog catalog,
        string? bundledFlowsDir,
        string? userFlowsDir,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult)
    {
        var customDir = _configuration.DutyFlow.CustomFlowsDirectory ?? string.Empty;
        var count = LoadFlowsCatalogStatic(catalog, customDir, bundledFlowsDir, userFlowsDir, keepLastValidOnError, out reloadResult, out var warning);
        if (!string.IsNullOrEmpty(warning))
            CoreLogger.Warning(warning);
        return count;
    }

    private static int LoadFlowsCatalogStatic(
        DutyFlowCatalog catalog,
        string customFlowsDirectory,
        string? bundledFlowsDir,
        string? userFlowsDir,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult,
        out string? warningMessage)
    {
        warningMessage = null;
        if (!string.IsNullOrWhiteSpace(customFlowsDirectory))
        {
            catalog.TrySyncSourcesAtomic(null, bundledFlowsDir, userFlowsDir, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var bundledDutiesDir = string.IsNullOrWhiteSpace(bundledFlowsDir) ? null : Path.GetDirectoryName(bundledFlowsDir);
        var userDutiesDir = string.IsNullOrWhiteSpace(userFlowsDir) ? null : Path.GetDirectoryName(userFlowsDir);
        if (!ContentPackLocator.TryCreate(userDutiesDir, bundledDutiesDir, out var resolver) || resolver.IsEmpty)
        {
            catalog.TrySyncSourcesAtomic(null, bundledFlowsDir, userFlowsDir, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var flowEntries = resolver.GetEntriesByRole(ContentPackRoles.Flow);
        if (flowEntries.Count == 0)
        {
            catalog.TrySyncSourcesAtomic(null, bundledFlowsDir, userFlowsDir, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var seenFileNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var bundledFiles = new List<string>(flowEntries.Count);
        try
        {
            for (var i = 0; i < flowEntries.Count; i++)
            {
                var entry = flowEntries[i];
                if (!resolver.TryResolve(entry.DutyKey, ContentPackRoles.Flow, entry.Variant, sourceId: entry.SourceId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                    continue;
                var fileName = Path.GetFileName(resolution.AbsolutePath);
                if (seenFileNames.Add(fileName))
                    bundledFiles.Add(resolution.AbsolutePath);
            }

            // 物理目录补齐：包未命中/缺失的 flow 直接引用真实物理文件；用户目录随后作为更高级覆盖加载。
            if (!string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir))
            {
                foreach (var file in Directory.EnumerateFiles(bundledFlowsDir, "*.flow.json", SearchOption.TopDirectoryOnly))
                {
                    var fileName = Path.GetFileName(file);
                    if (seenFileNames.Add(fileName))
                        bundledFiles.Add(file);
                }
            }

            catalog.TrySyncSourcesAtomic(bundledFiles, bundledFlowsDir, userFlowsDir, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warningMessage = $"DutyFlow pack path resolution failed, falling back to directory scan: {ex.Message}";
            catalog.TrySyncSourcesAtomic(null, bundledFlowsDir, userFlowsDir, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
    }

    private readonly record struct PendingPreviewLoad(
        long Generation,
        string CustomDir,
        string? BundledFlowsDir,
        string? UserFlowsDir,
        DutyFlowCatalog Catalog,
        bool ResetVisualPreview,
        string? WarningMessage);

    /// <summary>后台线程执行官方内容包校验与流程 JSON 解析，完成后交回框架线程原子接管。</summary>
    [SuppressMessage("AEAssist4", "AEAS0010",
        Justification = "Background IO seam for DutyFlow UI preview catalog loading so ContentPackLocator validation and flow JSON parsing never block the framework thread.")]
    [SuppressMessage("AEAssist4", "AEAS0011",
        Justification = "Lock guards handoff of the staged DutyFlowCatalog built on the background worker back to the framework thread.")]
    private sealed class AsyncPreviewFlowLoader : IDisposable
    {
        private readonly object _lock = new();
        private long _generation;
        private int _inFlight;
        private int _hasPending;
        private bool _disposed;
        private string? _inFlightCustomDir;
        private string? _inFlightBundledDir;
        private string? _inFlightUserDir;
        private PendingPreviewLoad? _pending;
        private Task? _activeTask;

        public bool IsLoading => Volatile.Read(ref _inFlight) != 0;

        public void StartIfNeeded(string customDir, string? bundledFlowsDir, string? userFlowsDir, bool forceReload)
        {
            lock (_lock)
            {
                if (_disposed)
                    return;

                if (!forceReload
                    && Volatile.Read(ref _inFlight) != 0
                    && string.Equals(_inFlightCustomDir, customDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var gen = ++_generation;
                _inFlightCustomDir = customDir;
                _inFlightBundledDir = bundledFlowsDir;
                _inFlightUserDir = userFlowsDir;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 1);

                _activeTask = Task.Run(() =>
                {
                    var staged = new DutyFlowCatalog();
                    string? warning = null;
                    try
                    {
                        LoadFlowsCatalogStatic(staged, customDir, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _, out warning);
                    }
                    catch (Exception ex)
                    {
                        warning = $"DutyFlow background preview load failed: {ex.Message}";
                    }

                    lock (_lock)
                    {
                        if (_disposed || gen != _generation)
                            return;
                        _pending = new PendingPreviewLoad(gen, customDir, bundledFlowsDir, userFlowsDir, staged, forceReload, warning);
                        Volatile.Write(ref _hasPending, 1);
                        Volatile.Write(ref _inFlight, 0);
                    }
                });
            }
        }

        public bool TryTakeCompleted(out PendingPreviewLoad result)
        {
            if (Volatile.Read(ref _hasPending) == 0)
            {
                result = default;
                return false;
            }

            lock (_lock)
            {
                var pending = _pending;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                if (pending is { } value && value.Generation == _generation)
                {
                    result = value;
                    return true;
                }

                result = default;
                return false;
            }
        }

        public void InvalidateInFlight()
        {
            lock (_lock)
            {
                _generation++;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 0);
            }
        }

        public bool WaitForCompletion(int timeoutMs)
        {
            Task? task;
            lock (_lock)
                task = _activeTask;

            return task is null || task.Wait(timeoutMs);
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _disposed = true;
                _generation++;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 0);
            }
        }
    }

    private string? ResolveFlowsDirectory() => ResolveFlowsDirectories().UserFlowsDir;

    /// <summary>合并帧内敌人与附近可交互物件；冷启尚无缓存帧时从对象表补充在场 BattleNpc 防止漏检首领。</summary>
    private int CollectNearbyActors()
    {
        var enemies = _world.Enemies;
        enemies.CopyTo(_nearbyBuffer);
        var count = enemies.Length;

        if (count == 0 && !_hasWorldState && _objectTable is not null)
        {
            var localPlayerEntityId = _objectTable.LocalPlayer?.EntityId ?? 0u;
            Span<uint> partyOwnerIds = stackalloc uint[64];
            var partyOwnerCount = 0;
            if (localPlayerEntityId != 0u)
                partyOwnerIds[partyOwnerCount++] = localPlayerEntityId;

            var party = _world.Party.Span;
            foreach (var obj in _objectTable)
            {
                if (partyOwnerCount >= partyOwnerIds.Length)
                    break;
                if (obj.EntityId == 0u || obj.EntityId == localPlayerEntityId)
                    continue;
                var isPartyOwner = obj is IPlayerCharacter;
                if (!isPartyOwner)
                {
                    for (var p = 0; p < party.Length; p++)
                    {
                        if (party[p].GameObjectId == obj.GameObjectId)
                        {
                            isPartyOwner = true;
                            break;
                        }
                    }
                }
                if (isPartyOwner)
                    partyOwnerIds[partyOwnerCount++] = obj.EntityId;
            }

            foreach (var obj in _objectTable)
            {
                if (count >= _nearbyBuffer.Length)
                    break;
                if (obj is not IBattleChara { ObjectKind: ObjectKind.BattleNpc } npc)
                    continue;
                if (npc.OwnerId != 0u && npc.OwnerId != 0xE000_0000u && partyOwnerIds[..partyOwnerCount].Contains(npc.OwnerId))
                    continue;

                var flags = npc.StatusFlags;
                var isHostile = flags.HasFlag(StatusFlags.Hostile);
                var inCombat = flags.HasFlag(StatusFlags.InCombat);
                var matchesTrackedBoss = _world.TrackedPrimaryBossDataId != 0u && npc.BaseId == _world.TrackedPrimaryBossDataId;
                if (!isHostile && !inCombat && !npc.IsDead && !npc.IsTargetable && !matchesTrackedBoss)
                    continue;

                var hpRatio = npc.MaxHp > 0u ? (float)npc.CurrentHp / npc.MaxHp : 1f;
                _nearbyBuffer[count++] = new DutyFlowActor
                {
                    GameObjectId = npc.GameObjectId,
                    DataId = npc.BaseId,
                    Kind = DutyFlowActorKind.Enemy,
                    Position = npc.Position,
                    HpRatio = hpRatio,
                    MpRatio = 1f,
                    IsDead = npc.IsDead,
                    IsHostile = isHostile || (!npc.IsDead && (inCombat || matchesTrackedBoss)),
                    InCombat = inCombat,
                    HitboxRadiusYalms = npc.HitboxRadius,
                    IsBoss = matchesTrackedBoss,
                    CurrentTargetObjectId = npc.TargetObjectId
                };
            }
        }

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
                    WorldInteractableKind.EventObject when item.DataId == DungeonShortcutDataId => DutyFlowActorKind.Shortcut,
                    _ => DutyFlowActorKind.Interactable
                },
                Position = item.PositionYalms,
                HitboxRadiusYalms = item.HitboxRadiusYalms,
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
                DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y),
                BypassNavmesh: move.BypassNavmesh,
                DirectMoveDirection3D: new Vector3(move.DirectMoveDirectionXZ.X, 0f, move.DirectMoveDirectionXZ.Y))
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
