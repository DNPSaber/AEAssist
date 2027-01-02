using System.Numerics;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Integrations;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.Movement;
using Dalamud.Plugin.Services;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 副本流程的惰性宿主服务：每帧把 <see cref="DutyFlowWorldSensor"/> 的世界状态交给 <see cref="DutyCycleOrchestrator"/>，
/// 并把得到的移动意图发布给统一运动仲裁。自身不扫描队伍与敌人，也不直接调用任何移动接口。
/// </summary>
[Service]
public sealed partial class DutyFlowService : IFrameworkUpdate, IMacroMovementSource, ICombatPositioningDutyContextSource, IDisposable
{
    private const float CutsceneSkipIntervalSec = 1f;
    private const float RepairCloseTimeoutSec = 5f;
    private const float RepairCloseIntervalSec = 0.5f;
    private const float NavFailLogThrottleSec = 15f;
    private const float SprintAttemptThrottleSec = 1.0f;
    private const int MaxConsecutiveMissedFrames = 3;
    private const uint CastrumMeridianumTerritoryId = 1043u;
    private const uint PraetoriumTerritoryId = 1044u;
    private const uint PortaDecumanaTerritoryId = 1048u;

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
    private readonly IPlayerState? _loopPlayer;
    private readonly IToastGui? _loopToast;
    private ulong _loopOwner;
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
    private readonly DutyFlowRepositoryService? _repositoryService;
    private readonly IContentPackRuntime? _contentPackRuntime;

    private readonly DutyFlowCatalogCoordinator _catalogCoordinator;
    private readonly DutyFlowContextBuilder _contextBuilder;
    private readonly ExternalIpcLease<bool> _cutsceneSkipLease;
    private readonly ExternalIpcLease<float> _repairWindowLease;
    private readonly HashSet<uint> _sessionDefeatedBossIds = [];

    private bool _running;
    private DutyCycleState _lastObservedCycleState = DutyCycleState.Stopped;
    private DutyFoodIssue _loggedFoodIssue;
    private DutyRunPlan? _runningPlan;
    private readonly Dictionary<byte, (DutyLevelJobIssue Issue, uint[] Items)> _reportedLevelJobIssues = [];
    private float _nextCutsceneSkipSec;
    private float _nextRepairCloseSec;
    private bool _wasRepairWindowInUse;
    private bool _disposed;
    private DutyFlowWorldState _lastWorldState;
    private bool _hasWorldState;
    private bool _sawBetweenAreasSinceLastTick;
    private bool _sawMacroTeleportSinceLastTick;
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
    private uint _lastPrewarmedTerritoryId;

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
        EncounterHost? encounterHost = null,
        DutyFlowRepositoryService? repositoryService = null,
        IContentPackRuntime? contentPackRuntime = null,
        IPlayerState? loopPlayer = null,
        IToastGui? loopToast = null,
        IMemApiCollision? collision = null)
    {
        _loopPlayer = loopPlayer;
        _loopToast = loopToast;
        _editorCollision = collision;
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
        _repositoryService = repositoryService;
        _contentPackRuntime = contentPackRuntime;

        _catalogCoordinator = new DutyFlowCatalogCoordinator(
            configuration,
            pathLayout,
            catalog,
            scriptHost,
            repositoryService,
            contentPackRuntime,
            BuildExtraSourceSpecs,
            BuildSourceGroupsStatic,
            ResolveDutyRootFromFlowFile);
        _contextBuilder = new DutyFlowContextBuilder(
            configuration,
            flowEngine,
            world,
            duty,
            dutyControl,
            auras,
            worldInteraction,
            npcRepair,
            dialog,
            objectTable,
            movementArbiter,
            navex,
            collision);
        _cutsceneSkipLease = new ExternalIpcLease<bool>(
            onAcquire: _ => _dutyControl.SetAutoCutsceneSkipModuleLease(true),
            tryRelease: _ => _dutyControl.SetAutoCutsceneSkipModuleLease(false));
        _repairWindowLease = new ExternalIpcLease<float>(
            onAcquire: null,
            tryRelease: deadlineSec =>
            {
                var nowSec = _clock.ElapsedMs / 1000f;
                if (nowSec < _nextRepairCloseSec)
                    return false;

                _nextRepairCloseSec = nowSec + RepairCloseIntervalSec;
                return _npcRepair.TryClose() || nowSec >= deadlineSec;
            });

        if (_repositoryService is not null)
            _repositoryService.RepositoriesChanged += NotifyRepositoriesChanged;
        if (_contentPackRuntime is not null)
            _contentPackRuntime.SnapshotChanged += OnContentPackSnapshotChanged;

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
                LeashRadiusYalms: anchor.LeashRadiusYalms)
            {
                IsMacroMovementActive = LatestMacroRequest.IsActive
            };
        }
    }

    /// <summary>当帧宏观移动是否建议开启冲刺。</summary>
    public bool LatestRequestSprint { get; private set; }

    /// <summary>当前循环状态。</summary>
    public DutyCycleState CycleState => _cycle.State;

    /// <summary>当前循环维护的等待原因。</summary>
    public string LoopStatus => _cycle.LoopStatus;

    /// <summary>最近一次错误详情，无错误时为空串。</summary>
    public string ErrorDetail => _cycle.ErrorDetail;

    /// <summary>本轮排本前没有吃上食物的原因。</summary>
    public DutyFoodIssue FoodIssue => _cycle.FoodIssue;

    /// <summary>本次启动后已完成的次数。</summary>
    public int CompletedRuns => _cycle.CompletedRuns;

    internal DutyLevelJob? FailedLevelJob => _cycle.State == DutyCycleState.Error ? _cycle.FailedLevelJob : null;
    internal IReadOnlyDictionary<byte, DutyLevelJobIssue> LevelJobIssues => _cycle.LevelJobIssues;
    internal bool SkipUnavailableLevelJobs => _cycle.Plan.SkipUnavailableLevelJobs;
    internal IReadOnlyList<uint> MissingLevelGear(byte jobId) =>
        LevelJobIssues.TryGetValue(jobId, out var issue) && _reportedLevelJobIssues.TryGetValue(jobId, out var result)
            && result.Issue == issue ? result.Items : [];
    internal int LevelJobIndex => _running && _cycle.CurrentLevelJob.HasValue ? _cycle.LevelJobIndex : -1;

    internal int CurrentLevelTarget(DutyRunPlan plan)
    {
        if (_running && _cycle.CurrentLevelJob is { } active) return active.TargetLevel;
        if (plan.LevelJobQueueEnabled && plan.SelectionMode != DutySelectionMode.SpecificDuty
            && _objectTable?.LocalPlayer?.ClassJob.RowId is > 0 and var id)
        {
            foreach (var job in plan.LevelJobs)
                if (job.JobId == id) return job.ResolveTarget(plan.AutoLevelTargetLevel);
        }
        return DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(plan.AutoLevelTargetLevel);
    }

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

    private DutyFlowCatalog _previewCatalog => _catalogCoordinator.PreviewCatalog;

    /// <summary>当前循环状态（轻量只读，不构造调试快照）。</summary>
    public DutyCycleState CurrentState => _cycle.State;

    /// <summary>当前选中的副本键（轻量只读，不构造调试快照）。</summary>
    public string SelectedDutyKey => _cycle.SelectedDutyKey;

    /// <summary>生成当前外层循环与内层引擎的只读调试快照。</summary>
    public DutyCycleDebugSnapshot GetDebugSnapshot() =>
        _cycle.GetDebugSnapshot(ResolveLivePlayerPosition(), _clock.ElapsedMs / 1000f);

    /// <summary>解析当前 Duties 只读基线与可写用户根目录。</summary>
    public (string? BundledDir, string? UserDir) ResolveDutiesDirectories() =>
        _catalogCoordinator.ResolveDutiesDirectories();

    /// <summary>解析当前 Duties 根目录。</summary>
    public string? ResolveDutiesDirectoryPath() =>
        ResolveDutiesDirectories().UserDir;

    /// <summary>解析当前流程 JSON 目录（有自定义覆写时返回覆写目录，否则返回默认录制工作区目录）。</summary>
    public string? ResolveFlowsDirectoryPath() => ResolveFlowsDirectories().UserFlowsDir ?? ResolveRecordingFlowsDirectory();

    /// <summary>UI 预览目录当前有效内容版本号（每次有效集合变化时单调递增）。</summary>
    public int PreviewCatalogVersion => _previewCatalog.Version;

    /// <summary>后台预览流程加载任务是否仍在进行中。</summary>
    public bool IsPreviewFlowsLoading => _catalogCoordinator.IsPreviewFlowsLoading;

    /// <summary>返回当前已缓存在内存中的 UI 预览流程列表（零磁盘 I/O）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetCachedAvailableFlows() => _previewCatalog.Documents;

    /// <summary>在框架线程收割已完成的后台预览加载快照（稳态无结果时零锁零分配）。</summary>
    public bool PumpPendingPreviewFlows() => _catalogCoordinator.PumpPendingPreviewFlows();

    /// <summary>第三方配置仓库变更（安装/更新/卸载/启停）后在框架线程刷新预览目录；副本外立即清理运行目录与脚本缓存，副本进行中延迟至出本后生效。</summary>
    public void NotifyRepositoriesChanged()
    {
        if (_disposed)
            return;

        var inActiveDuty = _running && (_duty.IsBoundByDuty() || _duty.IsOver());
        _catalogCoordinator.NotifyRepositoriesChanged(inActiveDuty);
        PushTrace(DutyFlowTraceEventKind.Reload, inActiveDuty ? "Trust repositories updated (deferred until duty exit)" : "Trust repositories updated");
    }

    /// <summary>非阻塞地请求刷新 UI 预览流程目录：首次或源路径变化时投递后台线程加载，不阻塞主线程。</summary>
    public void RequestAvailableFlowsRefresh(bool forceReload = false) =>
        _catalogCoordinator.RequestAvailableFlowsRefresh(forceReload);

    /// <summary>等待当前后台预览加载任务完成并立即收割结果（仅供测试使用）。</summary>
    internal bool WaitForPendingPreviewFlows(int timeoutMs = 5000) =>
        _catalogCoordinator.WaitForPendingPreviewFlows(timeoutMs);

    /// <summary>按需扫描可用流程文件供 UI 下拉列表使用（不影响正在运行的 <see cref="_catalog"/>）。</summary>
    public IReadOnlyList<DutyFlowDocument> GetAvailableFlows(bool forceReload = false) =>
        _catalogCoordinator.GetAvailableFlows(forceReload);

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

    /// <summary>查询指定地图是否存在可用的副本流程定义（复用内存目录与按地图缓存的单次探测，避免每帧磁盘 IO）。</summary>
    public bool HasFlowForTerritory(uint territoryId) =>
        territoryId != 0u && TryGetVisualNodes(territoryId, out _, out _);

    /// <summary>
    /// 为 3D 场景路点调试叠加层返回只读节点列表（零每帧磁盘 I/O）：
    /// 优先返回正在录制的草稿，其次返回当前运行文档或对应地图的已加载目录；
    /// 首次进入未扫描地图时仅按 <paramref name="territoryId"/> 惰性加载单个流程文件（≤1 个 L1 桶、1 次单文件读盘）。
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

            if (_catalogCoordinator.TryLoadVisualPreviewForTerritory(territoryId, out var loadedDoc)
                && loadedDoc is not null)
            {
                nodes = loadedDoc.Nodes;
                isRecordingDraft = false;
                return nodes.Count > 0;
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

    public bool CanStartMaintenanceOnly => !_running && !_configuration.DutyFlow.Enabled &&
        _loopPlayer is { IsLoaded: true, ContentId: > 0 } && _recorder is not { IsRecording: true } &&
        !_duty.IsBoundByDuty() && !_duty.IsOver() && !_duty.IsPvP() && !_auras.IsInCombat() &&
        !_auras.IsBetweenAreas() && !_dutyControl.IsInCutscene();

    /// <summary>手动执行一次维护。复用循环的角色校验和中止流程，不启用机制避险或打开排本界面。</summary>
    public bool StartMaintenanceOnly(DutyLoopPhase phase)
    {
        if (!CanStartMaintenanceOnly) return false;
        var plan = BuildCyclePlan(_configuration.DutyFlow.GetActiveRunPlan());
        if (!_cycle.StartMaintenanceOnly(plan, phase, _clock.ElapsedMs / 1000f)) return false;
        _loopOwner = _loopPlayer!.ContentId;
        _runningPlan = null;
        _repairWindowLease.Release(force: true);
        _wasRepairWindowInUse = false;
        _lastObservedCycleState = _cycle.State;
        _configuration.DutyFlow.Enabled = true;
        _running = true;
        PushTrace(DutyFlowTraceEventKind.State, nameof(StartMaintenanceOnly));
        CoreLogger.Info($"[DutyFlow] MaintenanceOnly {phase} · {_cycle.MaintenanceStep?.ToString() ?? "Inventory"}");
        return true;
    }

    /// <summary>按需惰性读取目标流程数据并开始循环（副本内与指定副本仅加载单份流程，自动练级复用意图缓存或后台加载）。</summary>
    public void StartCycle()
    {
        if (_running && _cycle.MaintenanceOnly) return;
        _configuration.DutyFlow.Enabled = true;
        _catalogCoordinator.ResetReloadFlags();
        _catalogCoordinator.SetPinnedBinding(0u, string.Empty, null);
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        PrepareCatalogForCycleStart(runPlan);
        _runningPlan = runPlan;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        _repairWindowLease.Release(force: true);
        _wasRepairWindowInUse = false;
        _lastReloadFeedback = string.Empty;
        _nextNavFailLogSec = float.NegativeInfinity;
        _lastSprintAttemptSec = float.NegativeInfinity;
        _lastObservedNavNode = -1;
        _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
        _sawMacroTeleportSinceLastTick = false;
        _missedFrameCount = 0;
        _loopOwner = _loopPlayer?.ContentId ?? 0;
        _reportedLevelJobIssues.Clear();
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
        _sawMacroTeleportSinceLastTick = false;
        ReleaseMacroMovement();
        _cycle.Pause(_clock.ElapsedMs / 1000f);
        if (_cycle.IsPaused)
        {
            _dutyControl.SetSelfRepairPaused(true);
            _dutyControl.SetRecommendedGearPaused(true);
        }
        ReleaseExternalCombatControls();
        if (_cycle.State == DutyCycleState.Error)
        {
            FinishMaintenanceError();
            return;
        }
        PushTrace(DutyFlowTraceEventKind.Pause, "Paused");
        CoreLogger.Info($"[DutyFlow] PauseCycle: node=[{CurrentNodeIndex}] {_flowEngine.CurrentNodeId}");
    }

    /// <summary>从原地暂停恢复循环。</summary>
    public void ResumeCycle()
    {
        if (!_running || !_cycle.IsPaused)
            return;

        // 继续时同步暂停期间关闭的维护动作，保留当前副本和排队选项。
        var latest = BuildCyclePlan(_configuration.DutyFlow.GetActiveRunPlan());
        var current = _cycle.Plan;
        current.LoopOptions = latest.LoopOptions;
        current.PrepOptions = latest.PrepOptions;
        current.ExitDutyDelaySec = latest.ExitDutyDelaySec;
        current.OpenBossChests = latest.OpenBossChests;
        current.OpenNonBossChests = latest.OpenNonBossChests;
        _cycle.UpdatePlan(current);
        if (_cycle.State == DutyCycleState.Error)
        {
            FinishMaintenanceError();
            return;
        }
        var flowCtx = BuildFlowContext(_clock.ElapsedMs / 1000f, _dutyControl.IsInCutscene(), includeActors: false);
        _cycle.Resume(in flowCtx);
        _dutyControl.SetSelfRepairPaused(false);
        _dutyControl.SetRecommendedGearPaused(false);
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
        _dutyControl.CancelRecommendedGear();
        _dutyControl.CancelSelfRepair();
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        ClearPublishedOutputs();
        ReleaseMacroMovement();
        // 修理窗口要逐层关闭，停止后再用几帧关完，否则角色会一直停在占用状态。
        if (_cycle.IsNpcRepairWindowInUse || _wasRepairWindowInUse)
            ArmRepairWindowCloseLease();

        _wasRepairWindowInUse = false;
        _cycle.Stop();
        _reportedLevelJobIssues.Clear();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _catalogCoordinator.ResetOnStop(clearScriptHost: true);
        _hasWorldState = false;
        _sawBetweenAreasSinceLastTick = false;
        _sawMacroTeleportSinceLastTick = false;
        _missedFrameCount = 0;
        _lastObservedCycleState = _cycle.State;
        _nextNavFailLogSec = float.NegativeInfinity;
        _lastSprintAttemptSec = float.NegativeInfinity;
        _lastObservedNavNode = -1;
        _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
        _lastPrewarmedTerritoryId = 0u;
        _dutyControl.RestoreQueueOptions();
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
        _sawMacroTeleportSinceLastTick = false;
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
    /// 热重载用户设置与磁盘流程文件（副本内按当前 TerritoryId 单文件原子热重载，副本外按需刷新），并按指定模式在副本内续接。
    /// </summary>
    public bool ReloadAndResume(DutyFlowResumeMode mode, int manualNodeIndex = -1) =>
        ReloadAndResume(mode, manualNodeIndex, out _);

    /// <inheritdoc cref="ReloadAndResume(DutyFlowResumeMode, int)" />
    public bool ReloadAndResume(DutyFlowResumeMode mode, int manualNodeIndex, out string feedback)
    {
        ContentPackLocator.InvalidateCache();
        _scriptHost?.UnloadAll();
        _catalogCoordinator.ResetReloadFlags();
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        _runningPlan = runPlan;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        var cyclePlan = BuildCyclePlan(runPlan);
        _cycle.UpdatePlan(cyclePlan);
        if (_running && _cycle.State == DutyCycleState.Error)
        {
            feedback = _lastReloadFeedback = _cycle.ErrorDetail;
            FinishMaintenanceError();
            return false;
        }

        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var hasCustomOverride = HasCustomFlowsOrDutiesOverride();
        if (!_catalogCoordinator.HasAnyFlowSource(hasCustomOverride, officialPackDir, bundledFlowsDir, userFlowsDir))
        {
            feedback = $"DutyFlow directory not found: {userFlowsDir ?? bundledFlowsDir}";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Error, feedback);
            return false;
        }

        var liveDutyOver = _duty.IsOver();
        var liveInDuty = _duty.IsBoundByDuty() || liveDutyOver;
        var liveTerritoryId = ResolveLiveTerritoryId();
        if (!liveInDuty)
        {
            var outOk = _catalogCoordinator.ReloadOutOfDuty(
                runPlan,
                hasCustomOverride,
                bundledFlowsDir,
                userFlowsDir,
                _cycle,
                _running,
                out var reloadResult,
                out feedback);
            _lastReloadResult = reloadResult;
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Reload, feedback);
            return outOk;
        }

        // 副本内热重载：仅按当前 TerritoryId 单文件原子重载（≤1 个 L1 桶 + 1 次单文件读盘），绝不阻帧全量扫描；保留已固定的配置来源。
        DutyFlowLoadError? activeFileError = null;
        if (liveTerritoryId != 0u)
        {
            _catalogCoordinator.ReloadInDuty(runPlan, liveTerritoryId, _cycle, _running, out var inDutyResult, out activeFileError);
            _lastReloadResult = inDutyResult;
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

        // 当前副本对应的文件本身存在校验错误时，禁止静默使用旧版直接恢复。
        if (activeFileError is not null)
        {
            feedback = activeFileError.Message;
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

        if (!wasRunning)
        {
            _loopOwner = _loopPlayer?.ContentId ?? 0;
            _reportedLevelJobIssues.Clear();
        }

        _configuration.DutyFlow.Enabled = true;
        _running = true;
        LatestMacroRequest = MacroMovementRequest.None;
        LatestCombatAnchor = DutyFlowCombatAnchor.None;
        LatestRequestSprint = false;
        _sawMacroTeleportSinceLastTick = false;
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

        var resolvedDutyKey = dutyKey;
        if (string.IsNullOrWhiteSpace(resolvedDutyKey) && !HasCustomFlowsOrDutiesOverride())
            resolvedDutyKey = TryResolveOfficialDutyKeyByTerritory(liveTerritoryId);

        var livePlayer = _objectTable?.LocalPlayer;
        var playerPos = ResolveLivePlayerPosition();
        var playerLevel = livePlayer is not null
            ? livePlayer.Level
            : (_hasWorldState && _lastWorldState.TerritoryId == liveTerritoryId ? _lastWorldState.PlayerLevel : (byte)1);

        _lastRecordedInteractObjId = 0UL;
        _recorder.Start(
            liveTerritoryId,
            conditionId,
            resolvedDutyKey,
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

    /// <summary>校验并原子保存录制草稿；显式配置自定义目录时触发增量热重载，默认写入 StudioWorkspace 且不自动激活。</summary>
    public DutyFlowRecordSaveResult SaveRecording()
    {
        if (_recorder is null)
            return new DutyFlowRecordSaveResult(false, string.Empty, "Recorder unavailable.", []);

        var flowsDir = ResolveRecordingFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory unresolved.", []);

        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        var useFlatCustomFlows = !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory);
        DutyFlowRecordSaveResult saveResult;
        if (useFlatCustomFlows)
        {
            saveResult = _recorder.ValidateAndSave(flowsDir, runPlan.EntryMode);
        }
        else
        {
            var dutyKeySegment = ResolveSafeDutyKeySegment(_recorder.RecordedDutyKey, _recorder.RecordedTerritoryId);
            var targetPath = Path.Combine(flowsDir, dutyKeySegment, DutyFlowCatalog.CanonicalFileName);
            saveResult = _recorder.ValidateAndSaveToPath(targetPath, runPlan.EntryMode);
        }

        if (saveResult.Succeeded)
        {
            if (HasExplicitCustomFlowOrDutyDirectory())
            {
                _catalogCoordinator.ResetReloadFlags();
                var prevVer = _catalog.Version;
                _catalog.TryUpsertFile(
                    saveResult.FilePath,
                    isUser: true,
                    out _,
                    out var upsertErr,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
                _lastReloadResult = new DutyFlowReloadResult(
                    _catalog.Version != prevVer,
                    _catalog.Documents.Count,
                    upsertErr is null ? 0 : 1,
                    upsertErr is null ? [] : [upsertErr]);

                _catalogCoordinator.InvalidatePreviewLoader();
                _previewCatalog.TryUpsertFile(
                    saveResult.FilePath,
                    isUser: true,
                    out _,
                    out _,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
                PushTrace(DutyFlowTraceEventKind.Reload, $"Recorded flow saved: {saveResult.FilePath}");
            }
            else
            {
                PushTrace(DutyFlowTraceEventKind.State, $"Recorded flow saved to workspace (not auto-activated): {saveResult.FilePath}");
            }
        }
        else
        {
            PushTrace(DutyFlowTraceEventKind.Error, saveResult.ErrorMessage);
        }

        return saveResult;
    }

    /// <summary>原子保存原始录制数据到录制工作区（或显式自定义目录），供离线工具重新生成流程。</summary>
    public DutyFlowRecordSaveResult SaveRecordingRaw()
    {
        if (_recorder is null)
            return new DutyFlowRecordSaveResult(false, string.Empty, "Recorder unavailable.", []);

        var flowsDir = ResolveRecordingFlowsDirectory();
        if (string.IsNullOrWhiteSpace(flowsDir))
            return new DutyFlowRecordSaveResult(false, string.Empty, "Flows directory unresolved.", []);

        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        var useFlatCustomFlows = !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory);
        DutyFlowRecordSaveResult saveResult;
        if (useFlatCustomFlows)
        {
            saveResult = _recorder.ValidateAndSaveRecording(flowsDir, runPlan.EntryMode);
        }
        else
        {
            var dutyKeySegment = ResolveSafeDutyKeySegment(_recorder.RecordedDutyKey, _recorder.RecordedTerritoryId);
            var targetPath = Path.Combine(flowsDir, dutyKeySegment, "recording.json");
            saveResult = _recorder.ValidateAndSaveRecordingToPath(targetPath, runPlan.EntryMode);
        }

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

        _dutyControl.ContinueSelfRepairCleanup();
        PumpPendingPreviewFlows();
        UpdateWaypointEditor();

        if (_running && _loopPlayer != null && _loopPlayer.ContentId != _loopOwner)
        {
            StopCore("Character changed", nameof(StopCycle));
            return;
        }

        var recording = _recorder is { IsRecording: true };
        var enabled = _configuration.DutyFlow.Enabled && !_configuration.ShouldDisableInPvp(_duty.IsPvP());
        if (!enabled && !recording)
        {
            // StopCore 可能遇到临时 IPC 失败；保持轻量清理轮询，让租约网关按退避周期重试恢复。
            if (_cutsceneSkipLease.IsActive || _cutsceneSkipLease.IsReleasePending)
                _cutsceneSkipLease.Release();
            else
                _dutyControl.SetAutoCutsceneSkipModuleLease(false);
            // 中止后仍可在原地恢复，此处只跟踪副本会话。
            if (_sessionDefeatedBossIds.Count > 0 && !_auras.IsBetweenAreas())
                UpdateSessionTracking(_duty.IsBoundByDuty() || _duty.IsOver(), _duty.GetCurrentTerritoryId());
            ClearPublishedOutputs();
            _hasWorldState = false;
            _sawMacroTeleportSinceLastTick = false;
            _missedFrameCount = 0;
            if (_running)
                StopCycle();
            CloseRepairWindowAfterStop();
            return;
        }

        var nowSec = _clock.ElapsedMs / 1000f;
        // 读取本轮方案上的实时开关，避免每帧重新规范化配置。过场期间可能没有世界帧。
        var canSkip = enabled && _running && !_cycle.IsPaused && _runningPlan?.AutoSkipCutscene == true;
        var shouldLeaseCutsceneSkip = canSkip && _duty.IsBoundByDuty()
            && _duty.GetCurrentTerritoryId() is CastrumMeridianumTerritoryId or PraetoriumTerritoryId or PortaDecumanaTerritoryId;
        if (shouldLeaseCutsceneSkip)
            _cutsceneSkipLease.Acquire(true);
        else if (_cutsceneSkipLease.IsActive)
            _cutsceneSkipLease.Release();
        else if (_cutsceneSkipLease.IsReleasePending)
            _cutsceneSkipLease.RetryPendingRelease();
        var inCutscene = _dutyControl.IsInCutscene();
        var betweenAreas = _auras.IsBetweenAreas();
        if (betweenAreas)
        {
            _sawBetweenAreasSinceLastTick = true;
            ClearPublishedOutputs();
        }

        if (_movementArbiter?.WasMacroTeleportedLastFrame == true)
            _sawMacroTeleportSinceLastTick = true;

        if (canSkip && inCutscene && nowSec >= _nextCutsceneSkipSec)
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
            var actorCount = _contextBuilder.CollectNearbyActors(_hasWorldState);
            var isYesNoOpen = world.InDuty && _dialog.IsOpen();
            _recorder.UpdateFrame(in world, _contextBuilder.GetNearbySlice(actorCount), isYesNoOpen);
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

        // 副本内延迟的第三方仓库变更：退出副本后首帧统一清理旧流程与脚本缓存，保证多轮刷本下一局生效。
        _catalogCoordinator.ApplyPendingRepoReloadIfExitedDuty(world.InDuty);

        Func<DutyFlowCandidateSpec, DutyFlowDocument?>? pinnedSelection = null;
        // 运行期按需单区补载：进本或切入新副本时仅加载该 TerritoryId 的单份流程（单区缺失锁存避免每帧重复读盘）。
        if (world.InDuty && !betweenAreas && world.TerritoryId != 0u)
        {
            _catalogCoordinator.EnsureRuntimeDutyLoaded(world.TerritoryId, _configuration.DutyFlow.GetActiveRunPlan(), _cycle, _running);
        }
        else if (!world.InDuty && _cycle.State == DutyCycleState.SelectingDuty)
        {
            if (_catalogCoordinator.EnsureSelectingDutyCatalogReady(_cycle.Plan, world.PlayerLevel, out pinnedSelection))
            {
                // 后台线程仍在物化全量练级目录：等待收割，不阻塞 60fps 主线程，也不让状态机提前报错。
                ClearPublishedOutputs();
                return;
            }
        }

        var flowCtx = BuildFlowContext(nowSec, inCutscene, includeActors: true);
        _sawBetweenAreasSinceLastTick = false;
        _sawMacroTeleportSinceLastTick = false;
        var previousPhase = _cycle.LoopPhase;
        var previousStep = _cycle.MaintenanceStep;
        var step = _cycle.Tick(new DutyCycleContext
        {
            PlayerLevel = world.PlayerLevel,
            PlayerJobId = world.PlayerJobId,
            PlayerItemLevel = _dutyControl.ReadAverageItemLevel(),
            DutyItemLevelRequired = _dutyControl.GetDutyItemLevelRequired,
            IsDutyUnlocked = _dutyControl.IsDutyUnlocked,
            ResolveCandidateFlow = pinnedSelection ?? ResolveCandidateFlowFromSources,
            FlowContext = flowCtx,
            TrustCandidates = CollectTrustCandidates(),
            Consumables = new DutyConsumableSnapshot(
                HasFoodBuff: world.FoodRemainingSec is not null,
                FoodRemainingSec: world.FoodRemainingSec ?? 0f,
                HasSpiritbondBuff: world.HasSpiritbondBuff,
                HasCompanyExpBuff: world.HasCompanyExpBuff),
            IsDutyPanelOpen = true
        });

        SyncSelectedSourceExecutionBinding();
        if (_lastObservedCycleState == DutyCycleState.SwitchingJob && LevelJobIssues.Count != 0)
            ReportLevelJobIssues();
        if (_cycle.LoopPhase != DutyLoopPhase.None &&
            (previousPhase != _cycle.LoopPhase || previousStep != _cycle.MaintenanceStep))
            CoreLogger.Info($"[DutyFlow] Maintenance {_cycle.LoopPhase} · {_cycle.MaintenanceStep?.ToString() ?? "Inventory"}");

        if (_dutyControl.SelfRepairPending &&
            (step.State != DutyCycleState.Preparing || step.PrepStatus.State != DutyPrepState.SelfRepairing))
            _dutyControl.CancelSelfRepair();
        if (_dutyControl.RecommendedGearPending &&
            (step.State != DutyCycleState.Preparing || step.PrepStatus.State != DutyPrepState.EquippingRecommended))
            _dutyControl.CancelRecommendedGear();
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
            if (prevState == DutyCycleState.SwitchingJob && _cycle.State == DutyCycleState.SelectingDuty)
                _dutyControl.InvalidateItemLevelCache();
            _lastObservedCycleState = _cycle.State;
            // 手动退本可能跳过离开请求，末轮还可能直接转入结束维护。
            if (prevState is (DutyCycleState.RunningDuty or DutyCycleState.PostDutyLooting or
                    DutyCycleState.WaitingExitDelay or DutyCycleState.LeavingDuty)
                && _cycle.State is (DutyCycleState.CooldownBetweenRuns or DutyCycleState.SelectingDuty or
                    DutyCycleState.Preparing or DutyCycleState.LoopMaintenance or DutyCycleState.Finished))
            {
                _dutyControl.InvalidateItemLevelCache();
            }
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
            FinishCycle();
            return;
        }

        if (betweenAreas)
        {
            ClearPublishedOutputs();
            return;
        }

        LatestCombatAnchor = step.FlowResult.CombatAnchor;
        var useSetPosMode = _configuration.DutyFlow.MovementMode == DutyFlowMovementMode.SetPos;
        LatestMacroRequest = ToMacroRequest(
            step.MoveRequest,
            useSetPosMode,
            world.InDuty,
            _configuration.DutyFlow.SetPosCooldownSec);
        LatestRequestSprint = step.MoveRequest.IsActive
            && step.MoveRequest.RequestSprint
            && !LatestMacroRequest.UsesSetPos;
        if (!LatestMacroRequest.UsesSetPos)
        {
            TryTriggerMacroSprint(in world, nowSec, inCutscene, betweenAreas);
            ObserveNavexFailure(in world, nowSec);
        }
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
        if (_repositoryService is not null)
            _repositoryService.RepositoriesChanged -= NotifyRepositoriesChanged;
        if (_contentPackRuntime is not null)
            _contentPackRuntime.SnapshotChanged -= OnContentPackSnapshotChanged;
        if (_running)
            StopCycle();
        _cutsceneSkipLease.Dispose();
        _nextRepairCloseSec = 0f;
        _repairWindowLease.Dispose();
        _catalogCoordinator.Dispose();
        _scriptHost?.UnloadAll();
    }

    private void OnContentPackSnapshotChanged(ContentPackRuntimeSnapshot snapshot, ContentPackChangeReason reason)
    {
        if (_disposed)
            return;

        var inActiveDuty = _running && (_duty.IsBoundByDuty() || _duty.IsOver());
        _catalogCoordinator.OnContentPackSnapshotChanged(inActiveDuty);
    }

    private void ArmRepairWindowCloseLease()
    {
        _nextRepairCloseSec = 0f;
        _repairWindowLease.Acquire(_clock.ElapsedMs / 1000f + RepairCloseTimeoutSec);
        // 标记为待重试释放，避免仅在 Dispose 时才尝试关闭。
        _repairWindowLease.Release(force: false);
    }

    private void CloseRepairWindowAfterStop()
    {
        if (_repairWindowLease.IsReleasePending)
            _repairWindowLease.RetryPendingRelease();
    }

    private void FinishMaintenanceError()
    {
        ClearPublishedOutputs();
        PushTrace(DutyFlowTraceEventKind.Error, _cycle.ErrorDetail);
        FinishCycle();
    }

    /// <summary>循环自行结束时关闭开关但保留最终状态与错误，供界面说明停止原因。</summary>
    private void FinishCycle()
    {
        _dutyControl.CancelRecommendedGear();
        _dutyControl.CancelSelfRepair();
        CaptureLastNodeSummary();
        _configuration.DutyFlow.Enabled = false;
        _running = false;
        ReleaseMacroMovement();
        // Error 与正常结束路径同样检查修理窗口是否仍打开，避免角色卡死在 NPC 修理占用态。
        if (_cycle.IsNpcRepairWindowInUse || _wasRepairWindowInUse)
            ArmRepairWindowCloseLease();
        _wasRepairWindowInUse = false;
        _hasWorldState = false;
        _sawBetweenAreasSinceLastTick = false;
        _sawMacroTeleportSinceLastTick = false;
        _missedFrameCount = 0;
        _flowEngine.Stop();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _catalogCoordinator.ResetOnStop(clearScriptHost: false);
        _dutyControl.RestoreQueueOptions();
        if (_cycle.State == DutyCycleState.Error)
            CoreLogger.Warning($"DutyFlow stopped: {_cycle.ErrorDetail}");
        else
        {
            CoreLogger.Info($"DutyFlow finished: runs={_cycle.CompletedRuns}");
            var options = _cycle.Plan.LoopOptions;
            if (!_cycle.MaintenanceOnly && _cycle.State == DutyCycleState.Finished && options.NotifyOnFinish && _loopToast != null)
            {
                _loopToast.ShowQuest(App.Loc("dutyflow.loop.finish_result", _cycle.CompletedRuns), // 副本循环已完成，共 {0} 轮
                    new Dalamud.Game.Gui.Toast.QuestToastOptions
                    {
                        DisplayCheckmark = true,
                        PlaySound = options.PlaySoundOnFinish
                    });
            }
        }
    }

    private void ReportLevelJobIssues()
    {
        // 换职回包可能跨多帧，只在首次发现或原因变化时提示。
        foreach (var (jobId, issue) in LevelJobIssues)
        {
            if (_reportedLevelJobIssues.TryGetValue(jobId, out var previous) && previous.Issue == issue) continue;
            var items = issue is DutyLevelJobIssue.MissingMainHand or DutyLevelJobIssue.MissingGear
                ? _dutyControl.ReadMissingLevelGear(jobId) : [];
            _reportedLevelJobIssues[jobId] = (issue, items);
            var skip = SkipUnavailableLevelJobs;
            var message = $"LevelJob job={jobId} issue={issue} policy={(skip ? "skip" : "stop")}";
            if (items.Length != 0) message += $" missingItems={string.Join(',', items)}";
            PushTrace(DutyFlowTraceEventKind.State, message);
            CoreLogger.Warning($"[DutyFlow] {message}");
            if (_loopToast != null && App.GetService<ILocalization>() != null)
                _loopToast.ShowNormal(DutyLevelJobNotice.Format(jobId, issue, skip, items,
                    id => App.GetService<IMemApiData>()?.GetItemName(id)));
        }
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
        var nearby = _contextBuilder.GetNearbySlice(actorCount);
        for (var i = 0; i < nearby.Length; i++)
        {
            if (nearby[i].GameObjectId != lastCall.TargetGameObjectId)
                continue;
            pos = nearby[i].Position;
            kind = nearby[i].Kind switch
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

    private DutyFlowContext BuildFlowContext(float nowSec, bool inCutscene, bool includeActors) =>
        _contextBuilder.Build(nowSec, inCutscene, includeActors, _hasWorldState, in _lastWorldState, _sawBetweenAreasSinceLastTick, _sawMacroTeleportSinceLastTick);

    private void ReleaseMacroMovement()
    {
        if (_movementArbiter is not null)
            _movementArbiter.ReleaseMacroOwnership();
        else
            _navex?.Stop();
    }

    private void ReleaseExternalCombatControls()
    {
        _cutsceneSkipLease.Release();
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

    private bool HasCustomFlowsOrDutiesOverride() => _catalogCoordinator.HasCustomFlowsOrDutiesOverride();

    private string? ResolveOfficialPackDirectory(string? bundledDutiesDir) =>
        _catalogCoordinator.ResolveOfficialPackDirectory(bundledDutiesDir);

    private string? TryResolveOfficialDutyKeyByTerritory(uint territoryId) =>
        _catalogCoordinator.TryResolveOfficialDutyKeyByTerritory(territoryId);

    private void PrepareCatalogForCycleStart(DutyRunPlan runPlan)
    {
        var liveInDuty = _duty.IsBoundByDuty() || _duty.IsOver();
        var liveTerritoryId = ResolveLiveTerritoryId();
        var liveLevel = _objectTable?.LocalPlayer?.Level ?? (_hasWorldState ? _lastWorldState.PlayerLevel : (byte)0);
        _catalogCoordinator.PrepareCatalogForCycleStart(runPlan, liveInDuty, liveTerritoryId, liveLevel, _cycle, _running);
    }

    private bool TryLoadSingleFlowByTerritory(
        DutyFlowCatalog targetCatalog,
        uint territoryId,
        bool keepLastValidOnError,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error,
        bool replaceDifferentPath = false)
        => _catalogCoordinator.TryLoadSingleFlowByTerritory(
            targetCatalog,
            territoryId,
            keepLastValidOnError,
            out document,
            out error,
            replaceDifferentPath);

    internal bool TryLoadSingleFlowForTarget(
        DutyFlowCatalog targetCatalog,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        bool keepLastValidOnError,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error,
        bool replaceDifferentPath = false)
        => _catalogCoordinator.TryLoadSingleFlowForTarget(
            targetCatalog,
            territoryId,
            dutyKey,
            conditionId,
            keepLastValidOnError,
            out document,
            out error,
            replaceDifferentPath);

    internal (string? BundledFlowsDir, string? UserFlowsDir) ResolveFlowsDirectories() =>
        _catalogCoordinator.ResolveFlowsDirectories();

    internal string? ResolveRecordingFlowsDirectory() =>
        _catalogCoordinator.ResolveRecordingFlowsDirectory();

    private static string ResolveSafeDutyKeySegment(string? dutyKey, uint territoryId) =>
        DutyFlowCatalogCoordinator.ResolveSafeDutyKeySegment(dutyKey, territoryId);

    private bool HasExplicitCustomFlowOrDutyDirectory() =>
        _catalogCoordinator.HasCustomFlowsOrDutiesOverride();

    private string? ResolveFlowsDirectory() => ResolveRecordingFlowsDirectory();

    private static MacroMovementRequest ToMacroRequest(
        in DutyFlowMoveRequest move,
        bool useSetPosMode,
        bool inDuty,
        float setPosCooldownSec)
    {
        if (!move.IsActive)
            return MacroMovementRequest.None;

        var hasDirectDir = move.DirectMoveDirectionXZ.LengthSquared() > 1e-6f;
        // SetPos 严格限定在副本内且无显式方向向量时生效；主城修理仍走常规移动，步行穿门/轻推走方向直行。
        var allowSetPosInDuty = useSetPosMode && inDuty;
        var travelMode = allowSetPosInDuty && !hasDirectDir
            ? (move.TravelMode == DutyFlowTravelMode.HoldPosition
                ? MacroTravelMode.SetPosHover
                : MacroTravelMode.SetPosTeleport)
            : allowSetPosInDuty && hasDirectDir
                ? (move.TravelMode is DutyFlowTravelMode.OffMeshTransitionDirect or DutyFlowTravelMode.OffMeshTransitionNavex
                    ? MacroTravelMode.OffMeshTransitionDirect
                    : MacroTravelMode.DirectWalkExplicit)
                : move.TravelMode switch
                {
                    DutyFlowTravelMode.AutoSlopeDirect => MacroTravelMode.AutoSlopeDirect,
                    DutyFlowTravelMode.DirectWalkExplicit => MacroTravelMode.DirectWalkExplicit,
                    DutyFlowTravelMode.OffMeshTransitionNavex => MacroTravelMode.OffMeshTransitionNavex,
                    DutyFlowTravelMode.OffMeshTransitionDirect => MacroTravelMode.OffMeshTransitionDirect,
                    DutyFlowTravelMode.HoldPosition => MacroTravelMode.DirectHoldPosition,
                    _ => MacroTravelMode.NavexPath
                };
        return new MacroMovementRequest(
            IsActive: true,
            Destination3D: move.TargetPosition,
            StopDistanceYalms: move.StopDistanceYalms,
            ForceReplan: move.ShouldReplan,
            ShouldJump: move.ShouldJump,
            DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y),
            DirectMoveDirection3D: new Vector3(move.DirectMoveDirectionXZ.X, 0f, move.DirectMoveDirectionXZ.Y),
            SetPosCooldownSec: setPosCooldownSec,
            TravelMode: travelMode);
    }

    internal static DutyPrepOptions BuildPrepOptions(DutyRunPlan runPlan) => new()
    {
        AutoEquipRecommendedGear = runPlan.AutoEquipRecommendedGear,
        RepairMode = runPlan.RepairMode,
        RepairThresholdPercent = runPlan.RepairThresholdPercent,
        RepairNpcSearchRangeYalms = runPlan.NpcRepairSearchRangeYalms,
        AutoExtractMateria = runPlan.AutoExtractMateria,
        FoodItemId = runPlan.FoodItemId,
        FoodRefreshRemainingSec = runPlan.FoodRefreshRemainingSec
    };

    internal static DutyCyclePlan BuildCyclePlan(DutyRunPlan runPlan)
    {
        var isAutoLevel = runPlan.SelectionMode != DutySelectionMode.SpecificDuty;
        var cyclePlan = new DutyCyclePlan
        {
            EntryMode = runPlan.EntryMode,
            SelectionMode = isAutoLevel ? DutySelectionMode.AutoByLevel : DutySelectionMode.SpecificDuty,
            TargetTerritoryId = runPlan.TargetTerritoryId,
            TargetConditionId = runPlan.TargetConditionId,
            TargetDutyKey = runPlan.TargetDutyKey,
            TargetSourceId = runPlan.TargetSourceId,
            AutoLevelTargetLevel = DutyCycleOrchestrator.ResolveEffectiveAutoLevelCap(runPlan.AutoLevelTargetLevel),
            SkipUnavailableLevelJobs = runPlan.SkipUnavailableLevelJobs,
            LevelJobs = isAutoLevel && runPlan.LevelJobQueueEnabled
                ? runPlan.LevelJobs.ConvertAll(job => job with { TargetLevel = job.ResolveTarget(runPlan.AutoLevelTargetLevel) }).ToArray()
                : null,
            TargetRunCount = isAutoLevel ? 0 : runPlan.TargetRunCount,
            ExitDutyDelaySec = runPlan.ExitDutyDelaySec,
            LoopOptions = runPlan.LoopOptions.Clone(),
            RosterStrategy = runPlan.RosterStrategy,
            LootRule = runPlan.LootRule,
            OpenBossChests = runPlan.OpenBossChests,
            OpenNonBossChests = runPlan.OpenNonBossChests,
            QueueOptions = new DutyQueueOptions
            {
                Unsynced = runPlan.UnrestrictedParty,
                MinimumItemLevel = runPlan.MinimalItemLevel,
                NoEcho = runPlan.SilenceEcho,
                LevelSync = runPlan.LevelSync
            },
            PrepOptions = BuildPrepOptions(runPlan)
        };

        // 没打开过配置页的旧计划也需要继承原来的战备参数。只初始化本次运行的副本。
        cyclePlan.LoopOptions.EnsurePhaseSettings(cyclePlan.PrepOptions);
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

        for (var i = 0; i < runPlan.AutoLevelCandidates.Count; i++)
        {
            var c = runPlan.AutoLevelCandidates[i];
            if (c is not null)
                cyclePlan.AutoLevelCandidates.Add(c.ToSpec());
        }

        return cyclePlan;
    }
}
