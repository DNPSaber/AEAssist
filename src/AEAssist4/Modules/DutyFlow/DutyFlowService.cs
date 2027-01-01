using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework;
using AEAssist4.Framework.Async;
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
public sealed partial class DutyFlowService : IFrameworkUpdate, IMacroMovementSource, ICombatPositioningDutyContextSource, IDisposable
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
    private const uint CastrumMeridianumTerritoryId = 1043u;
    private const uint PraetoriumTerritoryId = 1044u;
    private const uint PortaDecumanaTerritoryId = 1048u;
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

    private readonly DutyFlowActor[] _nearbyBuffer = new DutyFlowActor[MaxNearbyBuffer];
    private readonly WorldInteractableSnapshot[] _interactScratch = new WorldInteractableSnapshot[MaxInteractables];
    private readonly DutyFlowCatalog _previewCatalog = new();
    private readonly AsyncPreviewFlowLoader _previewLoader = new();
    private readonly HashSet<uint> _sessionDefeatedBossIds = [];

    private bool _running;
    private DutyCycleState _lastObservedCycleState = DutyCycleState.Stopped;
    private DutyFoodIssue _loggedFoodIssue;
    private DutyRunPlan? _runningPlan;
    private float _nextCutsceneSkipSec;
    private float _repairCloseDeadlineSec = float.NegativeInfinity;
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
    private uint _visualPreviewScannedTerritoryId;
    private uint _lastPrewarmedTerritoryId;
    private uint _lastMissedRuntimeTerritoryId;
    private bool _catalogFullLoaded;
    private bool _pendingAutoLevelFullLoad;
    private bool _pendingRepoReloadAfterDuty;
    private bool _previewCatalogFullLoaded;
    private string? _previewLoadedCustomFlowsDir;
    private string? _previewLoadedCustomDutiesDir;
    private string? _previewLoadedBundledDir;
    private string? _previewLoadedUserDir;
    private long _previewLoadedRepoRevision = -1;
    private long _previewLoadedPackGeneration = -1;
    private bool _hasSetPosPullCeilingCache;
    private uint _setPosPullCeilingCacheTerritoryId;
    private Vector3 _setPosPullCeilingCacheTarget;
    private float? _setPosPullCeilingCacheY;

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

    private string? _cachedCustomFlowsRaw;
    private string? _cachedCustomDutiesRaw;
    private string? _cachedBundledFlowsDir;
    private string? _cachedUserFlowsDir;
    private bool _hasCachedFlowsDirs;

    /// <summary>当前循环状态（轻量只读，不构造调试快照）。</summary>
    public DutyCycleState CurrentState => _cycle.State;

    /// <summary>当前选中的副本键（轻量只读，不构造调试快照）。</summary>
    public string SelectedDutyKey => _cycle.SelectedDutyKey;

    /// <summary>生成当前外层循环与内层引擎的只读调试快照。</summary>
    public DutyCycleDebugSnapshot GetDebugSnapshot() =>
        _cycle.GetDebugSnapshot(ResolveLivePlayerPosition(), _clock.ElapsedMs / 1000f);

    /// <summary>解析当前 Duties 只读基线与可写用户根目录。</summary>
    public (string? BundledDir, string? UserDir) ResolveDutiesDirectories() =>
        EncounterHost.ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);

    /// <summary>解析当前 Duties 根目录。</summary>
    public string? ResolveDutiesDirectoryPath() =>
        ResolveDutiesDirectories().UserDir;

    /// <summary>解析当前流程 JSON 目录（有自定义覆写时返回覆写目录，否则返回默认录制工作区目录）。</summary>
    public string? ResolveFlowsDirectoryPath() => ResolveFlowsDirectories().UserFlowsDir ?? ResolveRecordingFlowsDirectory();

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
        UpdateSourceGroups(completed.SourceGroups);
        UpdatePreviewCatalogCacheKeys(
            completed.CustomFlowsDir,
            completed.CustomDutiesDir,
            completed.BundledFlowsDir,
            completed.UserFlowsDir,
            completed.RepoRevision,
            completed.PackGeneration,
            fullLoaded: true);
        if (completed.ResetVisualPreview)
            _visualPreviewScannedTerritoryId = 0u;
        return true;
    }

    /// <summary>第三方配置仓库变更（安装/更新/卸载/启停）后在框架线程刷新预览目录；副本外立即清理运行目录与脚本缓存，副本进行中延迟至出本后生效。</summary>
    public void NotifyRepositoriesChanged()
    {
        if (_disposed)
            return;

        ContentPackLocator.InvalidateCache();
        _previewLoader.InvalidateInFlight();
        _previewCatalogFullLoaded = false;
        _visualPreviewScannedTerritoryId = 0u;
        _lastMissedRuntimeTerritoryId = 0u;

        var inActiveDuty = _running && (_duty.IsBoundByDuty() || _duty.IsOver());
        if (!inActiveDuty)
        {
            _pendingRepoReloadAfterDuty = false;
            _scriptHost?.ClearNegativeCache();
            _scriptHost?.UnloadAll();
            _catalog.Clear();
            _catalogFullLoaded = false;
        }
        else
        {
            _pendingRepoReloadAfterDuty = true;
        }

        RequestAvailableFlowsRefresh(forceReload: true);
        PushTrace(DutyFlowTraceEventKind.Reload, inActiveDuty ? "Trust repositories updated (deferred until duty exit)" : "Trust repositories updated");
    }

    /// <summary>非阻塞地请求刷新 UI 预览流程目录：首次或源路径变化时投递后台线程加载，不阻塞主线程。</summary>
    public void RequestAvailableFlowsRefresh(bool forceReload = false)
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;
        if (!forceReload && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
            return;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        var overlayEntries = BuildOverlayFlowLayerEntries(_repositoryService, _contentPackRuntime);
        var extraSourceSpecs = BuildExtraSourceSpecs(customFlowsDir, customDutiesDir);
        _previewLoader.StartIfNeeded(customFlowsDir, customDutiesDir, officialPackDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration, overlayEntries, extraSourceSpecs, forceReload);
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
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;
        if (!forceReload && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
            return _previewCatalog.Documents;

        if (forceReload)
            ContentPackLocator.InvalidateCache();

        _previewLoader.InvalidateInFlight();
        SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var extraSourceSpecs = BuildExtraSourceSpecs(customFlowsDir, customDutiesDir);
        UpdateSourceGroups(BuildSourceGroupsStatic(officialPackDir, bundledFlowsDir, extraSourceSpecs));
        UpdatePreviewCatalogCacheKeys(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration, fullLoaded: true);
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

            if (_visualPreviewScannedTerritoryId != territoryId)
            {
                _visualPreviewScannedTerritoryId = territoryId;
                if (TryLoadSingleFlowByTerritory(_previewCatalog, territoryId, keepLastValidOnError: true, out var loadedDoc, out _)
                    && loadedDoc is not null)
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
        _repairCloseDeadlineSec = float.NegativeInfinity;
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
        _lastMissedRuntimeTerritoryId = 0u;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
        _lastBoundSelectedTerritoryId = 0u;
        _lastBoundSelectedSourceId = string.Empty;
        var runPlan = _configuration.DutyFlow.GetActiveRunPlan();
        PrepareCatalogForCycleStart(runPlan);
        _runningPlan = runPlan;
        _watchdog.Config = StuckWatchdogConfig.Default with { AbortAfterSec = runPlan.StuckAbortTimeoutSec };
        _repairCloseDeadlineSec = float.NegativeInfinity;
        _wasRepairWindowInUse = false;
        _lastReloadFeedback = string.Empty;
        _nextNavFailLogSec = float.NegativeInfinity;
        _lastSprintAttemptSec = float.NegativeInfinity;
        _lastObservedNavNode = -1;
        _lastLoggedWatchdogStage = StuckRecoveryStage.Normal;
        _sawMacroTeleportSinceLastTick = false;
        _missedFrameCount = 0;
        _loopOwner = _loopPlayer?.ContentId ?? 0;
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
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }

        _wasRepairWindowInUse = false;
        _cycle.Stop();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _lastBoundSelectedTerritoryId = 0u;
        _lastBoundSelectedSourceId = string.Empty;
        ApplyScriptRootOverride(null);
        _scriptHost?.UnloadAll();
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
        _lastMissedRuntimeTerritoryId = 0u;
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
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
        _lastMissedRuntimeTerritoryId = 0u;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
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
        var hasPack = !hasCustomOverride
            && !string.IsNullOrWhiteSpace(officialPackDir)
            && File.Exists(Path.Combine(officialPackDir, "pack.json"));
        var hasBundled = !string.IsNullOrWhiteSpace(bundledFlowsDir) && Directory.Exists(bundledFlowsDir);
        var hasUser = !string.IsNullOrWhiteSpace(userFlowsDir) && Directory.Exists(userFlowsDir);
        var hasRepo = !hasCustomOverride && _repositoryService is not null && _repositoryService.GetEnabledInstalledPackages().Count > 0;
        var hasAuthorizedPackFlow = !hasCustomOverride && _contentPackRuntime is not null && _contentPackRuntime.Current.FlowEntries.Count > 0;
        if (!hasPack && !hasBundled && !hasUser && !hasRepo && !hasAuthorizedPackFlow)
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
            if (hasCustomOverride)
            {
                SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out var reloadResult);
                _catalogFullLoaded = true;
                _lastReloadResult = reloadResult;
                foreach (var err in reloadResult.Errors)
                    CoreLogger.Warning($"DutyFlow reload issue: {err.FilePath}: {err.Message}");

                _previewLoader.InvalidateInFlight();
                SyncFlowsCatalog(_previewCatalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: true, out _);
                var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
                var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
                UpdatePreviewCatalogCacheKeys(
                    customFlowsDir,
                    customDutiesDir,
                    bundledFlowsDir,
                    userFlowsDir,
                    _repositoryService?.ContentRevision ?? 0L,
                    _contentPackRuntime?.Current.Generation ?? 0L,
                    fullLoaded: true);

                feedback = reloadResult.ErrorCount == 0
                    ? $"Reloaded {reloadResult.LoadedCount} flows (not in duty)."
                    : $"Reload completed with {reloadResult.ErrorCount} error(s).";
                _lastReloadFeedback = feedback;
                PushTrace(DutyFlowTraceEventKind.Reload, feedback);
                return reloadResult.ErrorCount == 0;
            }

            // Pack v2 副本外热重载：指定副本仅重载目标单文件，自动练级后台异步刷新，避免主线程同步读 76 份 JSON。
            if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty
                && (runPlan.TargetTerritoryId != 0u || !string.IsNullOrWhiteSpace(runPlan.TargetDutyKey) || runPlan.TargetConditionId != 0u))
            {
                DutyFlowLoadError? targetErr = null;
                var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, runPlan.TargetTerritoryId, preferActiveCycle: false);
                if (TryResolvePreferredSingleFlowSource(pinnedSourceId, runPlan.TargetTerritoryId, runPlan.TargetDutyKey, runPlan.TargetConditionId, out var targetSource, out var targetScriptRoot))
                {
                    var prevVer = _catalog.Version;
                    var ok = _catalog.TryUpsertFile(
                        targetSource.FilePath,
                        targetSource.Priority,
                        out _,
                        out targetErr,
                        keepLastValidOnError: true,
                        replaceDifferentPath: true);
                    ApplyScriptRootOverride(targetScriptRoot);
                    _catalogFullLoaded = false;
                    _lastReloadResult = new DutyFlowReloadResult(
                        _catalog.Version != prevVer,
                        _catalog.Documents.Count,
                        targetErr is null ? 0 : 1,
                        targetErr is null ? [] : [targetErr]);
                    if (targetErr is not null)
                        CoreLogger.Warning($"DutyFlow reload issue: {targetErr.FilePath}: {targetErr.Message}");
                    if (ok)
                        _previewCatalog.TryUpsertFile(targetSource.FilePath, targetSource.Priority, out _, out _, keepLastValidOnError: true, replaceDifferentPath: true);
                }
                else
                {
                    var removed = runPlan.TargetTerritoryId != 0u && _catalog.RemoveByTerritory(runPlan.TargetTerritoryId);
                    if (runPlan.TargetTerritoryId != 0u)
                        _previewCatalog.RemoveByTerritory(runPlan.TargetTerritoryId);
                    _catalogFullLoaded = false;
                    _lastReloadResult = new DutyFlowReloadResult(removed, _catalog.Documents.Count, 0, []);
                }

                _previewCatalogFullLoaded = false;
                RequestAvailableFlowsRefresh(forceReload: false);
                feedback = targetErr is null
                    ? $"Reloaded {_catalog.Documents.Count} flow(s) (not in duty)."
                    : $"Reload completed with 1 error(s): {targetErr.Message}";
                _lastReloadFeedback = feedback;
                PushTrace(DutyFlowTraceEventKind.Reload, feedback);
                return targetErr is null;
            }

            _catalog.Clear();
            _catalogFullLoaded = false;
            _previewCatalogFullLoaded = false;
            _visualPreviewScannedTerritoryId = 0u;
            RequestAvailableFlowsRefresh(forceReload: false);
            _lastReloadResult = new DutyFlowReloadResult(true, 0, 0, []);
            feedback = "Reloaded flows (not in duty).";
            _lastReloadFeedback = feedback;
            PushTrace(DutyFlowTraceEventKind.Reload, feedback);
            return true;
        }

        // 副本内热重载：仅按当前 TerritoryId 单文件原子重载（≤1 个 L1 桶 + 1 次单文件读盘），绝不阻帧全量扫描；保留已固定的配置来源。
        DutyFlowLoadError? activeFileError = null;
        if (liveTerritoryId != 0u)
        {
            var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, liveTerritoryId, preferActiveCycle: _running);
            var pinnedDutyKey = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetDutyKey
                : (_cycle.SelectedDocument?.TerritoryId == liveTerritoryId ? _cycle.SelectedDocument.DutyKey : null);
            var pinnedConditionId = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetConditionId
                : (_cycle.SelectedDocument?.TerritoryId == liveTerritoryId ? _cycle.SelectedDocument.ContentFinderConditionId : 0u);
            if (TryResolvePreferredSingleFlowSource(pinnedSourceId, liveTerritoryId, pinnedDutyKey, pinnedConditionId, out var singleSource, out var singleScriptRoot))
            {
                var prevVer = _catalog.Version;
                var upserted = _catalog.TryUpsertFile(
                    singleSource.FilePath,
                    singleSource.Priority,
                    out _,
                    out activeFileError,
                    keepLastValidOnError: true,
                    replaceDifferentPath: true);
                ApplyScriptRootOverride(singleScriptRoot);
                if (!string.IsNullOrWhiteSpace(pinnedSourceId))
                {
                    _lastBoundSelectedTerritoryId = liveTerritoryId;
                    _lastBoundSelectedSourceId = pinnedSourceId;
                }
                _lastReloadResult = new DutyFlowReloadResult(
                    _catalog.Version != prevVer,
                    _catalog.Documents.Count,
                    activeFileError is null ? 0 : 1,
                    activeFileError is null ? [] : [activeFileError]);

                if (activeFileError is not null)
                {
                    CoreLogger.Warning($"DutyFlow reload issue: {activeFileError.FilePath}: {activeFileError.Message}");
                }
                else if (upserted)
                {
                    _previewLoader.InvalidateInFlight();
                    _previewCatalog.TryUpsertFile(
                        singleSource.FilePath,
                        singleSource.Priority,
                        out _,
                        out _,
                        keepLastValidOnError: true,
                        replaceDifferentPath: true);
                }
            }
            else
            {
                var removed = _catalog.RemoveByTerritory(liveTerritoryId);
                _previewCatalog.RemoveByTerritory(liveTerritoryId);
                _lastReloadResult = new DutyFlowReloadResult(removed, _catalog.Documents.Count, 0, []);
            }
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

        if (!wasRunning) _loopOwner = _loopPlayer?.ContentId ?? 0;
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
                _lastMissedRuntimeTerritoryId = 0u;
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

                _previewLoader.InvalidateInFlight();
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
        _dutyControl.SetAutoCutsceneSkipModuleLease(canSkip && _duty.IsBoundByDuty()
            && _duty.GetCurrentTerritoryId() is CastrumMeridianumTerritoryId or PraetoriumTerritoryId or PortaDecumanaTerritoryId);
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

        // 副本内延迟的第三方仓库变更：退出副本后首帧统一清理旧流程与脚本缓存，保证多轮刷本下一局生效。
        if (_pendingRepoReloadAfterDuty && !world.InDuty)
        {
            _pendingRepoReloadAfterDuty = false;
            _scriptHost?.ClearNegativeCache();
            _scriptHost?.UnloadAll();
            _catalog.Clear();
            _catalogFullLoaded = false;
            _pendingAutoLevelFullLoad = false;
            _lastMissedRuntimeTerritoryId = 0u;
        }

        // 运行期按需单区补载：进本或切入新副本时仅加载该 TerritoryId 的单份流程（单区缺失锁存避免每帧重复读盘）。
        if (world.InDuty && !betweenAreas && world.TerritoryId != 0u)
        {
            if (_lastMissedRuntimeTerritoryId != 0u && _lastMissedRuntimeTerritoryId != world.TerritoryId)
                _lastMissedRuntimeTerritoryId = 0u;

            if (!_catalog.TryGetByTerritory(world.TerritoryId, out _) && _lastMissedRuntimeTerritoryId != world.TerritoryId)
            {
                var activePlan = _configuration.DutyFlow.GetActiveRunPlan();
                var pinnedSourceId = ResolvePinnedSourceIdForTerritory(activePlan, world.TerritoryId);
                var pinnedDutyKey = activePlan.SelectionMode == DutySelectionMode.SpecificDuty && activePlan.TargetTerritoryId == world.TerritoryId
                    ? activePlan.TargetDutyKey
                    : null;
                var pinnedConditionId = activePlan.SelectionMode == DutySelectionMode.SpecificDuty && activePlan.TargetTerritoryId == world.TerritoryId
                    ? activePlan.TargetConditionId
                    : 0u;
                DutyFlowLoadError? loadErr = null;
                var loaded = false;
                if (TryResolvePreferredSingleFlowSource(pinnedSourceId, world.TerritoryId, pinnedDutyKey, pinnedConditionId, out var runtimeSource, out var runtimeScriptRoot))
                {
                    loaded = _catalog.TryUpsertFile(
                        runtimeSource.FilePath,
                        runtimeSource.Priority,
                        out _,
                        out loadErr,
                        keepLastValidOnError: true,
                        replaceDifferentPath: true);
                    if (loaded)
                    {
                        ApplyScriptRootOverride(runtimeScriptRoot);
                        if (!string.IsNullOrWhiteSpace(pinnedSourceId))
                        {
                            _lastBoundSelectedTerritoryId = world.TerritoryId;
                            _lastBoundSelectedSourceId = pinnedSourceId;
                        }
                    }
                }

                if (!loaded)
                {
                    _lastMissedRuntimeTerritoryId = world.TerritoryId;
                    if (loadErr is not null)
                        CoreLogger.Warning($"DutyFlow data rejected: {loadErr.FilePath}: {loadErr.Message}");
                }
            }

            _pendingAutoLevelFullLoad = false;
        }
        else if (!world.InDuty && _cycle.State == DutyCycleState.SelectingDuty)
        {
            if ((_cycle.Plan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates)
                && ((_cycle.Plan.AutoLevelCandidates.Count > 0 && !_previewCatalogFullLoaded)
                    || (_cycle.Plan.AutoLevelCandidates.Count == 0
                        && !_catalogFullLoaded
                        && !TryEnsureMatchingLevelBandRuleLoaded(_cycle.Plan, world.PlayerLevel))))
            {
                if (!_pendingAutoLevelFullLoad)
                    EnsureFullCatalogForAutoLevel();

                if (_pendingAutoLevelFullLoad)
                {
                    if (_previewCatalogFullLoaded && !_previewLoader.IsLoading)
                    {
                        _catalog.AdoptFrom(_previewCatalog);
                        _catalogFullLoaded = true;
                        _pendingAutoLevelFullLoad = false;
                    }
                    else
                    {
                        // 后台线程仍在物化全量练级目录：等待收割，不阻塞 60fps 主线程，也不让状态机提前报错。
                        ClearPublishedOutputs();
                        return;
                    }
                }
            }
            else if (_cycle.Plan.SelectionMode == DutySelectionMode.SpecificDuty)
            {
                EnsureSpecificDutyLoadedInCatalog(_cycle.Plan);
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
            ResolveCandidateFlow = ResolveCandidateFlowFromSources,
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
            && !LatestMacroRequest.UseSetPos;
        if (!LatestMacroRequest.UseSetPos)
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
        _dutyControl.SetAutoCutsceneSkipModuleLease(false);
        if (_repositoryService is not null)
            _repositoryService.RepositoriesChanged -= NotifyRepositoriesChanged;
        if (_contentPackRuntime is not null)
            _contentPackRuntime.SnapshotChanged -= OnContentPackSnapshotChanged;
        _previewLoader.Dispose();
        if (_running)
            StopCycle();
        _scriptHost?.UnloadAll();
    }

    private void OnContentPackSnapshotChanged(ContentPackRuntimeSnapshot snapshot, ContentPackChangeReason reason)
    {
        if (_disposed)
            return;

        // B6 撤权/换角安全门禁：快照变更时立即卸载已加载的旧代流程脚本 ALC。
        _scriptHost?.UnloadAll();
        _previewLoader.InvalidateInFlight();
        _previewCatalogFullLoaded = false;
        _visualPreviewScannedTerritoryId = 0u;
        _lastMissedRuntimeTerritoryId = 0u;

        var inActiveDuty = _running && (_duty.IsBoundByDuty() || _duty.IsOver());
        if (!inActiveDuty)
        {
            _catalog.Clear();
            _catalogFullLoaded = false;
        }
        else
        {
            _pendingRepoReloadAfterDuty = true;
        }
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
        {
            _repairCloseDeadlineSec = _clock.ElapsedMs / 1000f + RepairCloseTimeoutSec;
            _nextRepairCloseSec = 0f;
        }
        _wasRepairWindowInUse = false;
        _hasWorldState = false;
        _sawBetweenAreasSinceLastTick = false;
        _sawMacroTeleportSinceLastTick = false;
        _missedFrameCount = 0;
        _flowEngine.Stop();
        ReleaseExternalCombatControls();
        _world.TrackedPrimaryBossDataId = 0u;
        _lastMissedRuntimeTerritoryId = 0u;
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;
        _pendingRepoReloadAfterDuty = false;
        _dutyControl.RestoreQueueOptions();
        _catalog.Clear();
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
        var inCombat = useCached ? world.InCombat : _auras.IsInCombat();
        var enableSetPosPullNpc = _configuration.DutyFlow.MovementMode == DutyFlowMovementMode.SetPos
            && _configuration.DutyFlow.SetPosPullNpc
            && inDuty;

        return new DutyFlowContext
        {
            NowSec = nowSec,
            TerritoryId = territoryId,
            InDuty = inDuty,
            InCombat = inCombat,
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
            WasMacroTeleportedLastFrame = macroFeedback.WasTeleportedLastFrame || _sawMacroTeleportSinceLastTick,
            EnableSetPosPullNpc = enableSetPosPullNpc,
            SetPosPullNpcCeilingY = ProbeSetPosPullNpcCeilingY(territoryId, enableSetPosPullNpc, inCombat),
            PartyActors = includeActors ? _world.Party : ReadOnlyMemory<DutyFlowActor>.Empty,
            NearbyActors = includeActors ? _nearbyBuffer.AsMemory(0, CollectNearbyActors()) : ReadOnlyMemory<DutyFlowActor>.Empty
        };
    }

    private float? ProbeSetPosPullNpcCeilingY(uint territoryId, bool enableSetPosPullNpc, bool inCombat)
    {
        if (!enableSetPosPullNpc
            || inCombat
            || _flowEngine.IsSetPosPullNpcBypassedByDocument
            || _editorCollision is not { IsAvailable: true }
            || !_flowEngine.TryGetCurrentSetPosPullTarget(out var target))
        {
            return null;
        }

        if (_hasSetPosPullCeilingCache
            && _setPosPullCeilingCacheTerritoryId == territoryId
            && Vector3.DistanceSquared(_setPosPullCeilingCacheTarget, target) <= 0.25f)
        {
            return _setPosPullCeilingCacheY;
        }

        var origin = new Vector3(target.X, target.Y + 1.5f, target.Z);
        float? ceilingY = _editorCollision.TryRaycast(origin, Vector3.UnitY, 65f, out var hit)
            ? hit.Point.Y
            : null;
        _hasSetPosPullCeilingCache = true;
        _setPosPullCeilingCacheTerritoryId = territoryId;
        _setPosPullCeilingCacheTarget = target;
        _setPosPullCeilingCacheY = ceilingY;
        return ceilingY;
    }

    private (MacroNavigationBlockKind BlockKind, bool IsArrivedShort, int ConsecutiveFailures, bool WasMovingLastFrame, bool WasTeleportedLastFrame) ReadMacroFeedback()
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
            return (blockKind, fb.IsMacroArrivedShort, fb.MacroConsecutiveFailures, fb.WasMacroDrivingMovement, fb.WasMacroTeleported);
        }

        if (_navex is null)
            return (MacroNavigationBlockKind.None, false, 0, false, false);

        var fallbackKind = _navex.Status switch
        {
            MacroNavigationStatus.Planning => MacroNavigationBlockKind.NavexPlanning,
            MacroNavigationStatus.Failed or MacroNavigationStatus.StuckAborted => MacroNavigationBlockKind.NavexFailed,
            MacroNavigationStatus.PartialArrived => MacroNavigationBlockKind.NavexPartialArrived,
            _ => MacroNavigationBlockKind.None
        };
        return (fallbackKind, _navex.IsArrivedShort, _navex.ConsecutiveFailures, false, false);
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
        _dutyControl.SetAutoCutsceneSkipModuleLease(false);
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

    private readonly record struct ResolvedFlowSource(string FilePath, int Priority);

    private bool HasCustomFlowsOrDutiesOverride() =>
        !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory)
        || !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);

    private string? ResolveOfficialPackDirectory(string? bundledDutiesDir)
    {
        if (_pathLayout is not null)
            return _pathLayout.OfficialPackDirectory;

        if (string.IsNullOrWhiteSpace(bundledDutiesDir))
            return null;

        var trimmed = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledDutiesDir.Trim()));
        return Path.GetDirectoryName(trimmed) ?? trimmed;
    }

    private string? TryResolveOfficialDutyKeyByTerritory(uint territoryId)
    {
        if (territoryId == 0u)
            return null;

        var (bundledFlowsDir, _) = ResolveFlowsDirectories();
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        if (ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver)
            && resolver.TryResolveFlowByTerritory(territoryId, out var res)
            && res.Kind == ContentPackResolutionKind.Pack
            && IsValidDutyKeySegment(res.DutyKey))
        {
            return res.DutyKey;
        }

        return null;
    }

    private void PrepareCatalogForCycleStart(DutyRunPlan runPlan)
    {
        _catalog.Clear();
        _catalogFullLoaded = false;
        _pendingAutoLevelFullLoad = false;

        var liveInDuty = _duty.IsBoundByDuty() || _duty.IsOver();
        var liveTerritoryId = ResolveLiveTerritoryId();
        if (liveInDuty && liveTerritoryId != 0u)
        {
            var pinnedSourceId = ResolvePinnedSourceIdForTerritory(runPlan, liveTerritoryId, preferActiveCycle: false);
            var targetDutyKey = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetDutyKey
                : null;
            var targetConditionId = runPlan.SelectionMode == DutySelectionMode.SpecificDuty && runPlan.TargetTerritoryId == liveTerritoryId
                ? runPlan.TargetConditionId
                : 0u;
            if (TryResolvePreferredSingleFlowSource(pinnedSourceId, liveTerritoryId, targetDutyKey, targetConditionId, out var liveSource, out var liveScriptRoot))
            {
                if (!_catalog.TryUpsertFile(liveSource.FilePath, liveSource.Priority, out _, out var err, keepLastValidOnError: false, replaceDifferentPath: true)
                    && err is not null)
                {
                    CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
                }
                ApplyScriptRootOverride(liveScriptRoot);
                _lastBoundSelectedTerritoryId = liveTerritoryId;
                _lastBoundSelectedSourceId = !string.IsNullOrWhiteSpace(pinnedSourceId) ? pinnedSourceId : string.Empty;
            }
            else
            {
                ApplyScriptRootOverride(null);
            }
            return;
        }

        if (runPlan.SelectionMode == DutySelectionMode.SpecificDuty)
        {
            if (!string.IsNullOrWhiteSpace(runPlan.TargetSourceId)
                && TryResolveFlowFileForPinnedSource(
                    runPlan.TargetSourceId,
                    runPlan.TargetTerritoryId,
                    runPlan.TargetDutyKey,
                    runPlan.TargetConditionId,
                    out var pinnedPath,
                    out var pinnedScriptRoot))
            {
                if (!_catalog.TryUpsertFile(pinnedPath, DutyFlowCatalog.UserPriority, out _, out var pinnedErr, keepLastValidOnError: false, replaceDifferentPath: true)
                    && pinnedErr is not null)
                {
                    CoreLogger.Warning($"DutyFlow data rejected: {pinnedErr.FilePath}: {pinnedErr.Message}");
                }
                ApplyScriptRootOverride(pinnedScriptRoot);
                return;
            }

            ApplyScriptRootOverride(null);
            if (!TryLoadSingleFlowForTarget(
                    _catalog,
                    runPlan.TargetTerritoryId,
                    runPlan.TargetDutyKey,
                    runPlan.TargetConditionId,
                    keepLastValidOnError: false,
                    out _,
                    out var err)
                && err is not null)
            {
                CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
            }
            return;
        }

        if (runPlan.SelectionMode is DutySelectionMode.AutoByLevel or DutySelectionMode.AutoLevelCandidates
            && runPlan.AutoLevelCandidates.Count > 0)
        {
            EnsureFullCatalogForAutoLevel();
            return;
        }

        if (runPlan.LevelBandRules.Count > 0)
        {
            var liveLevel = _objectTable?.LocalPlayer?.Level ?? (_hasWorldState ? _lastWorldState.PlayerLevel : (byte)0);
            if (liveLevel > 0)
            {
                for (var i = 0; i < runPlan.LevelBandRules.Count; i++)
                {
                    var rule = runPlan.LevelBandRules[i];
                    if (!rule.MatchesLevel(liveLevel))
                        continue;
                    if (rule.TerritoryId == 0u && string.IsNullOrWhiteSpace(rule.DutyKey))
                        continue;

                    if (TryLoadSingleFlowForTarget(
                            _catalog,
                            rule.TerritoryId,
                            rule.DutyKey,
                            rule.ContentFinderConditionId,
                            keepLastValidOnError: false,
                            out var matchedDoc,
                            out _)
                        && matchedDoc is not null
                        && liveLevel >= matchedDoc.MinLevel)
                    {
                        return;
                    }
                }
            }
        }

        EnsureFullCatalogForAutoLevel();
    }

    private bool TryEnsureMatchingLevelBandRuleLoaded(DutyCyclePlan plan, byte playerLevel)
    {
        if (playerLevel == 0 || plan.LevelBandRules.Count == 0)
            return false;

        for (var i = 0; i < plan.LevelBandRules.Count; i++)
        {
            var rule = plan.LevelBandRules[i];
            if (!rule.MatchesLevel(playerLevel))
                continue;
            if (rule.TerritoryId == 0u && string.IsNullOrWhiteSpace(rule.DutyKey))
                continue;

            DutyFlowDocument? matched = null;
            if (rule.TerritoryId != 0u && _catalog.TryGetByTerritory(rule.TerritoryId, out var byTerr))
                matched = byTerr;
            else if (!string.IsNullOrWhiteSpace(rule.DutyKey) && _catalog.TryGetByDutyKey(rule.DutyKey, out var byKey))
                matched = byKey;
            else if (TryLoadSingleFlowForTarget(
                _catalog,
                rule.TerritoryId,
                rule.DutyKey,
                rule.ContentFinderConditionId,
                keepLastValidOnError: true,
                out var loaded,
                out _))
            {
                matched = loaded;
            }

            if (matched is not null && playerLevel >= matched.MinLevel)
                return true;
        }

        return false;
    }

    private void EnsureFullCatalogForAutoLevel()
    {
        PumpPendingPreviewFlows();
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var repoRevision = _repositoryService?.ContentRevision ?? 0L;
        var packGeneration = _contentPackRuntime?.Current.Generation ?? 0L;

        if (_previewCatalogFullLoaded && !IsPreviewSourcesChanged(customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration))
        {
            _catalog.AdoptFrom(_previewCatalog);
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        if (!string.IsNullOrWhiteSpace(customFlowsDir) || !string.IsNullOrWhiteSpace(customDutiesDir))
        {
            var targetDir = !string.IsNullOrWhiteSpace(customFlowsDir) ? customFlowsDir : customDutiesDir;
            if (!Directory.Exists(targetDir))
            {
                _catalog.Clear();
                _catalogFullLoaded = true;
                _pendingAutoLevelFullLoad = false;
                CoreLogger.Warning($"DutyFlow data directory not found: {targetDir}");
                return;
            }

            SyncFlowsCatalog(_catalog, bundledFlowsDir, userFlowsDir, keepLastValidOnError: false, out _);
            foreach (var error in _catalog.LastErrors)
                CoreLogger.Warning($"DutyFlow data rejected: {error.FilePath}: {error.Message}");
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        // Pack v2 官方冷启动自动练级：交由后台加载器物化全部 flow 桶，绝不在 60fps 框架线程同步读 76 份 JSON。
        RequestAvailableFlowsRefresh(forceReload: false);
        if (_previewCatalogFullLoaded && !_previewLoader.IsLoading)
        {
            _catalog.AdoptFrom(_previewCatalog);
            _catalogFullLoaded = true;
            _pendingAutoLevelFullLoad = false;
            return;
        }

        _pendingAutoLevelFullLoad = true;
    }

    private void EnsureSpecificDutyLoadedInCatalog(DutyCyclePlan plan)
    {
        if (!string.IsNullOrWhiteSpace(plan.TargetSourceId))
        {
            if (TryResolveFlowFileForPinnedSource(
                    plan.TargetSourceId,
                    plan.TargetTerritoryId,
                    plan.TargetDutyKey,
                    plan.TargetConditionId,
                    out var pinnedPath,
                    out var pinnedScriptRoot))
            {
                _catalog.TryUpsertFile(pinnedPath, DutyFlowCatalog.UserPriority, out _, out _, keepLastValidOnError: true, replaceDifferentPath: true);
                ApplyScriptRootOverride(pinnedScriptRoot);
                return;
            }
        }

        if ((plan.TargetTerritoryId != 0u && _catalog.TryGetByTerritory(plan.TargetTerritoryId, out _))
            || (!string.IsNullOrWhiteSpace(plan.TargetDutyKey) && _catalog.TryGetByDutyKey(plan.TargetDutyKey, out _))
            || (plan.TargetConditionId != 0u && _catalog.TryGetByConditionId(plan.TargetConditionId, out _)))
        {
            return;
        }

        if (plan.TargetTerritoryId != 0u && _lastMissedRuntimeTerritoryId == plan.TargetTerritoryId)
            return;

        if (!TryLoadSingleFlowForTarget(
                _catalog,
                plan.TargetTerritoryId,
                plan.TargetDutyKey,
                plan.TargetConditionId,
                keepLastValidOnError: true,
                out _,
                out var err))
        {
            if (plan.TargetTerritoryId != 0u)
                _lastMissedRuntimeTerritoryId = plan.TargetTerritoryId;
            if (err is not null)
                CoreLogger.Warning($"DutyFlow data rejected: {err.FilePath}: {err.Message}");
        }
    }

    private bool TryLoadSingleFlowByTerritory(
        DutyFlowCatalog targetCatalog,
        uint territoryId,
        bool keepLastValidOnError,
        out DutyFlowDocument? document,
        out DutyFlowLoadError? error,
        bool replaceDifferentPath = false)
        => TryLoadSingleFlowForTarget(
            targetCatalog,
            territoryId,
            dutyKey: null,
            conditionId: 0u,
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
    {
        document = null;
        error = null;
        if (territoryId == 0u && string.IsNullOrWhiteSpace(dutyKey) && conditionId == 0u)
            return false;

        if (!TryResolveCurrentSingleFlowSource(territoryId, dutyKey, conditionId, out var source))
            return false;

        return targetCatalog.TryUpsertFile(
            source.FilePath,
            source.Priority,
            out document,
            out error,
            keepLastValidOnError,
            replaceDifferentPath);
    }

    private bool TryResolveCurrentSingleFlowSource(
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out ResolvedFlowSource source)
    {
        var (bundledFlowsDir, userFlowsDir) = ResolveFlowsDirectories();
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        return TryResolveSingleFlowSource(
            territoryId,
            dutyKey,
            conditionId,
            customFlowsDir,
            customDutiesDir,
            officialPackDir,
            bundledFlowsDir,
            userFlowsDir,
            _repositoryService,
            _contentPackRuntime,
            out source);
    }

    private static bool TryResolveSingleFlowSource(
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        string customFlowsDirectory,
        string customDutiesDirectory,
        string? officialPackDir,
        string? bundledDutiesDir,
        string? userFlowsDir,
        DutyFlowRepositoryService? repositoryService,
        IContentPackRuntime? contentPackRuntime,
        out ResolvedFlowSource source)
    {
        source = default;
        var validDutyKey = IsValidDutyKeySegment(dutyKey) ? dutyKey!.Trim() : null;

        // 1) 自定义覆盖目录（CustomFlowsDirectory / CustomDutiesDirectory）完全替代官方包与第三方仓库，不查包索引。
        if (!string.IsNullOrWhiteSpace(customFlowsDirectory) || !string.IsNullOrWhiteSpace(customDutiesDirectory))
        {
            var customRoot = !string.IsNullOrWhiteSpace(customFlowsDirectory)
                ? customFlowsDirectory.Trim()
                : customDutiesDirectory.Trim();
            if (!Directory.Exists(customRoot))
                return false;

            if (TryProbeDirectFlowFile(customRoot, territoryId, validDutyKey, includeDutiesSubdir: true, out var directCustom))
            {
                source = new ResolvedFlowSource(directCustom, DutyFlowCatalog.UserPriority);
                return true;
            }

            if (TryFindMatchingFlowInDirectory(customRoot, territoryId, validDutyKey, conditionId, out var scannedCustom))
            {
                source = new ResolvedFlowSource(scannedCustom, DutyFlowCatalog.UserPriority);
                return true;
            }

            return false;
        }

        // 2) 仅在显式配置 CustomDutiesDirectory / CustomFlowsDirectory 时允许用户目录覆盖（已在上方完全替代），
        //    默认不再自动叠加未授权的 Packs/local/duties；先探测官方包以补全规范 dutyKey 并按统一四层优先级返回。
        _ = userFlowsDir;
        ContentPackResolution? packRes = null;
        if (ContentPackLocator.TryCreate(officialPackDir, bundledDutiesDir, out var resolver) && !resolver.IsEmpty)
        {
            if (territoryId != 0u
                && resolver.TryResolveFlowByTerritory(territoryId, out var byTerr)
                && byTerr.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byTerr;
            }
            else if (validDutyKey is not null
                && resolver.TryResolve(validDutyKey, ContentPackRoles.Flow, "default", out var byKey)
                && byKey.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byKey;
            }
            else if (conditionId != 0u
                && resolver.TryResolveFlowByConditionId(conditionId, out var byCfc)
                && byCfc.Kind == ContentPackResolutionKind.Pack)
            {
                packRes = byCfc;
            }
        }

        var officialKey = packRes is not null && IsValidDutyKeySegment(packRes.DutyKey)
            ? packRes.DutyKey
            : null;

        // 3) 当前角色已授权的内容包叠加层（replay-override / active draft / managed pack）。
        ResolvedPackEntry? local = null;
        if (contentPackRuntime is not null)
        {
            foreach (var entry in contentPackRuntime.Current.FlowEntries)
            {
                if (!entry.IsOfficial
                    && RepositorySourceArbiter.MatchesDuty(territoryId, validDutyKey, conditionId,
                        entry.TerritoryId, entry.DutyKey, entry.CfcId, officialKey)
                    && File.Exists(entry.AbsolutePath))
                {
                    local = entry;
                    break;
                }
            }
        }

        var selected = RepositorySourceArbiter.Resolve(local, repositoryService, packRes?.AbsolutePath,
            territoryId, validDutyKey, conditionId, officialDuty: officialKey);
        if (string.IsNullOrWhiteSpace(selected.Path))
            return false;

        source = new ResolvedFlowSource(selected.Path, selected.Priority);
        return true;
    }

    private static bool TryProbeDirectFlowFile(
        string rootDir,
        uint territoryId,
        string? validDutyKey,
        bool includeDutiesSubdir,
        out string matchedPath)
    {
        if (validDutyKey is not null)
        {
            var canonical = Path.Combine(rootDir, validDutyKey, DutyFlowCatalog.CanonicalFileName);
            if (File.Exists(canonical))
            {
                matchedPath = canonical;
                return true;
            }

            if (includeDutiesSubdir)
            {
                var nested = Path.Combine(rootDir, "duties", validDutyKey, DutyFlowCatalog.CanonicalFileName);
                if (File.Exists(nested))
                {
                    matchedPath = nested;
                    return true;
                }
            }

            var flatKey = Path.Combine(rootDir, $"{validDutyKey}.flow.json");
            if (File.Exists(flatKey))
            {
                matchedPath = flatKey;
                return true;
            }
        }

        if (territoryId != 0u)
        {
            var flatTid = Path.Combine(rootDir, $"{territoryId}.flow.json");
            if (File.Exists(flatTid))
            {
                matchedPath = flatTid;
                return true;
            }

            var recordedDefault = Path.Combine(rootDir, $"duty_{territoryId}", DutyFlowCatalog.CanonicalFileName);
            if (File.Exists(recordedDefault))
            {
                matchedPath = recordedDefault;
                return true;
            }
        }

        matchedPath = string.Empty;
        return false;
    }

    private static bool TryFindMatchingFlowInDirectory(
        string rootDir,
        uint territoryId,
        string? dutyKey,
        uint conditionId,
        out string matchedPath)
    {
        matchedPath = string.Empty;
        List<string> files;
        try
        {
            files = [];
            foreach (var file in Directory.EnumerateFiles(rootDir, "*.json", SearchOption.AllDirectories))
            {
                if (DutyFlowCatalog.IsFlowFilePath(file) && !IsInCacheDirectory(rootDir, file))
                    files.Add(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }

        if (files.Count == 0)
            return false;

        files.Sort(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            if (!TryReadFlowIdentity(file, out var fTerr, out var fKey, out var fCfc))
                continue;

            var matched = (territoryId != 0u && fTerr == territoryId)
                || (!string.IsNullOrWhiteSpace(dutyKey) && string.Equals(fKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                || (conditionId != 0u && fCfc == conditionId);
            if (matched)
            {
                matchedPath = file;
                return true;
            }
        }

        return false;
    }

    private static bool TryReadFlowIdentity(
        string filePath,
        out uint territoryId,
        out string? dutyKey,
        out uint conditionId)
    {
        territoryId = 0u;
        dutyKey = null;
        conditionId = 0u;

        byte[] bytes;
        try
        {
            bytes = File.ReadAllBytes(filePath);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }

        try
        {
            var reader = new Utf8JsonReader(bytes, new JsonReaderOptions
            {
                CommentHandling = JsonCommentHandling.Skip,
                AllowTrailingCommas = true
            });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject)
                return false;

            while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
            {
                if (reader.TokenType != JsonTokenType.PropertyName)
                    return false;

                var propName = reader.GetString();
                if (!reader.Read())
                    return false;

                if (string.Equals(propName, "territoryId", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out var tid))
                        territoryId = tid;
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (string.Equals(propName, "dutyKey", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.String)
                        dutyKey = reader.GetString();
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (string.Equals(propName, "contentFinderConditionId", StringComparison.OrdinalIgnoreCase))
                {
                    if (reader.TokenType == JsonTokenType.Number && reader.TryGetUInt32(out var cfc))
                        conditionId = cfc;
                    else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                        reader.Skip();
                }
                else if (reader.TokenType is JsonTokenType.StartObject or JsonTokenType.StartArray)
                {
                    reader.Skip();
                }

                if (territoryId != 0u && !string.IsNullOrWhiteSpace(dutyKey) && conditionId != 0u)
                    break;
            }

            return territoryId != 0u || !string.IsNullOrWhiteSpace(dutyKey) || conditionId != 0u;
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return false;
        }
    }

    private static bool IsInCacheDirectory(string rootDir, string filePath)
    {
        var relative = Path.GetRelativePath(rootDir, filePath);
        var dir = Path.GetDirectoryName(relative);
        if (string.IsNullOrEmpty(dir))
            return false;

        var segments = dir.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        for (var i = 0; i < segments.Length; i++)
        {
            if (string.Equals(segments[i], ".cache", StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static bool IsValidDutyKeySegment(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;

        var trimmed = dutyKey.AsSpan().Trim();
        if (trimmed.IsEmpty)
            return false;

        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            var ok = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c == '_'
                || c == '-';
            if (!ok)
                return false;
        }

        return true;
    }

    private static string ResolveSafeDutyKeySegment(string? dutyKey, uint territoryId)
    {
        if (IsValidDutyKeySegment(dutyKey))
            return dutyKey!.Trim();

        return $"duty_{territoryId}";
    }

    private bool IsPreviewSourcesChanged(
        string customFlowsDir,
        string customDutiesDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        long repoRevision,
        long packGeneration) =>
        !_previewCatalogFullLoaded
        || _previewLoadedRepoRevision != repoRevision
        || _previewLoadedPackGeneration != packGeneration
        || !string.Equals(_previewLoadedCustomFlowsDir, customFlowsDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedCustomDutiesDir, customDutiesDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
        || !string.Equals(_previewLoadedUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase);

    private void UpdatePreviewCatalogCacheKeys(
        string customFlowsDir,
        string customDutiesDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        long repoRevision,
        long packGeneration,
        bool fullLoaded)
    {
        _previewCatalogFullLoaded = fullLoaded;
        _previewLoadedCustomFlowsDir = customFlowsDir;
        _previewLoadedCustomDutiesDir = customDutiesDir;
        _previewLoadedBundledDir = bundledFlowsDir;
        _previewLoadedUserDir = userFlowsDir;
        _previewLoadedRepoRevision = repoRevision;
        _previewLoadedPackGeneration = packGeneration;
    }

    private static IReadOnlyList<(string Path, int Priority)>? BuildOverlayFlowLayerEntries(
        DutyFlowRepositoryService? repositoryService,
        IContentPackRuntime? contentPackRuntime)
    {
        List<(string Path, int Priority)>? entries = null;

        if (repositoryService is not null)
        {
            var packages = repositoryService.GetEnabledInstalledPackages();
            if (packages.Count > 0)
            {
                // 按 PackageId 升序排布（packages[0] 在仓库层内优先级最高，与 TryResolveFlowFile 顺序完全一致）。
                entries ??= [];
                var count = packages.Count;
                for (var i = 0; i < count; i++)
                {
                    var pkg = packages[i];
                    var priority = DutyFlowCatalog.RepositoryPriority + (count - 1 - i);
                    for (var j = 0; j < pkg.Flows.Count; j++)
                    {
                        if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, pkg.Flows[j].RelativePath, out var fullPath)
                            && File.Exists(fullPath))
                        {
                            entries.Add((fullPath, priority));
                        }
                    }
                }
            }
        }

        if (contentPackRuntime is not null)
        {
            var overlayFlows = contentPackRuntime.Current.FlowEntries;
            for (var i = 0; i < overlayFlows.Count; i++)
            {
                var flow = overlayFlows[i];
                if (flow.IsOfficial || string.IsNullOrWhiteSpace(flow.AbsolutePath) || !File.Exists(flow.AbsolutePath))
                    continue;

                entries ??= [];
                entries.Add((Path.GetFullPath(flow.AbsolutePath), DutyFlowCatalog.UserPriority));
            }
        }

        return entries is { Count: > 0 } ? entries : null;
    }

    internal (string? BundledFlowsDir, string? UserFlowsDir) ResolveFlowsDirectories()
    {
        var custom = _configuration.DutyFlow.CustomFlowsDirectory;
        var customDuties = _configuration.Mechanics.CustomDutiesDirectory;
        if (_hasCachedFlowsDirs
            && string.Equals(_cachedCustomFlowsRaw, custom, StringComparison.Ordinal)
            && string.Equals(_cachedCustomDutiesRaw, customDuties, StringComparison.Ordinal))
        {
            return (_cachedBundledFlowsDir, _cachedUserFlowsDir);
        }

        string? bundledFlows;
        string? userFlows;
        if (!string.IsNullOrWhiteSpace(custom))
        {
            bundledFlows = null;
            userFlows = custom.Trim();
        }
        else
        {
            // Pack v2 布局下，流程文件直接位于 <dutiesRoot>/<dutyKey>/flow.json（不再附加旧 flows/ 子目录）。
            (bundledFlows, userFlows) = ResolveDutiesDirectories();
        }

        _cachedCustomFlowsRaw = custom;
        _cachedCustomDutiesRaw = customDuties;
        _cachedBundledFlowsDir = bundledFlows;
        _cachedUserFlowsDir = userFlows;
        _hasCachedFlowsDirs = true;
        return (bundledFlows, userFlows);
    }

    /// <summary>
    /// 全量物化流程目录：CustomFlowsDirectory / CustomDutiesDirectory 完全替代官方包；
    /// 否则经 Pack v2 内容包索引解析全部 <c>flow</c> 条目（仅加载声明 flow 角色的 L1 桶、跳过 L2 职业分片，无旧物理目录扫描回退），
    /// 默认不叠加未授权的 <c>Packs/local/duties</c>。
    /// </summary>
    private int SyncFlowsCatalog(
        DutyFlowCatalog catalog,
        string? bundledFlowsDir,
        string? userFlowsDir,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult)
    {
        var customFlowsDir = _configuration.DutyFlow.CustomFlowsDirectory?.Trim() ?? string.Empty;
        var customDutiesDir = _configuration.Mechanics.CustomDutiesDirectory?.Trim() ?? string.Empty;
        var officialPackDir = ResolveOfficialPackDirectory(bundledFlowsDir);
        var overlayEntries = BuildOverlayFlowLayerEntries(_repositoryService, _contentPackRuntime);
        var count = LoadFlowsCatalogStatic(
            catalog,
            customFlowsDir,
            customDutiesDir,
            officialPackDir,
            bundledFlowsDir,
            userFlowsDir,
            overlayEntries,
            keepLastValidOnError,
            out reloadResult,
            out var warning);
        if (!string.IsNullOrEmpty(warning))
            CoreLogger.Warning(warning);
        return count;
    }

    private static int LoadFlowsCatalogStatic(
        DutyFlowCatalog catalog,
        string customFlowsDirectory,
        string customDutiesDirectory,
        string? officialPackDir,
        string? bundledFlowsDir,
        string? userFlowsDir,
        IReadOnlyList<(string Path, int Priority)>? repoEntries,
        bool keepLastValidOnError,
        out DutyFlowReloadResult reloadResult,
        out string? warningMessage)
    {
        warningMessage = null;
        if (!string.IsNullOrWhiteSpace(customFlowsDirectory) || !string.IsNullOrWhiteSpace(customDutiesDirectory))
        {
            var customTarget = !string.IsNullOrWhiteSpace(customFlowsDirectory)
                ? customFlowsDirectory.Trim()
                : customDutiesDirectory.Trim();
            catalog.TrySyncSourcesAtomic(null, repoFileEntries: null, bundledDirectoryPath: null, userDirectoryPath: customTarget, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        // 默认不叠加未授权的 Packs/local/duties 目录；显式自定义目录已在上方完全替代。
        _ = userFlowsDir;

        if (!ContentPackLocator.TryCreate(officialPackDir, bundledFlowsDir, out var resolver) || resolver.IsEmpty)
        {
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var flowEntries = resolver.GetEntriesByRole(ContentPackRoles.Flow);
        if (flowEntries.Count == 0)
        {
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }

        var seenPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                var fullPath = Path.GetFullPath(resolution.AbsolutePath);
                if (seenPaths.Add(fullPath))
                    bundledFiles.Add(fullPath);
            }

            catalog.TrySyncSourcesAtomic(bundledFiles, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            warningMessage = $"DutyFlow pack path resolution failed: {ex.Message}";
            catalog.TrySyncSourcesAtomic(null, repoEntries, bundledDirectoryPath: null, userDirectoryPath: null, out reloadResult, keepLastValidOnError);
            return catalog.Documents.Count;
        }
    }

    private readonly record struct PendingPreviewLoad(
        long Generation,
        string CustomFlowsDir,
        string CustomDutiesDir,
        string? BundledFlowsDir,
        string? UserFlowsDir,
        long RepoRevision,
        long PackGeneration,
        DutyFlowCatalog Catalog,
        IReadOnlyList<DutyFlowSourceGroup> SourceGroups,
        bool ResetVisualPreview,
        string? WarningMessage);

    /// <summary>后台线程执行官方内容包校验与流程 JSON 解析，完成后交回框架线程原子接管。</summary>
    [SuppressMessage("AEAssist4", "AEAS0011",
        Justification = "Lock guards handoff of the staged DutyFlowCatalog built on the background worker back to the framework thread.")]
    private sealed class AsyncPreviewFlowLoader : IDisposable
    {
        private readonly ManagedBackgroundWorkHost _work = new(nameof(AsyncPreviewFlowLoader));
        private readonly object _lock = new();
        private long _generation;
        private int _inFlight;
        private int _hasPending;
        private bool _disposed;
        private string? _inFlightCustomFlowsDir;
        private string? _inFlightCustomDutiesDir;
        private string? _inFlightOfficialPackDir;
        private string? _inFlightBundledDir;
        private string? _inFlightUserDir;
        private long _inFlightRepoRevision;
        private long _inFlightPackGeneration;
        private PendingPreviewLoad? _pending;
        private Task? _activeTask;

        public bool IsLoading => Volatile.Read(ref _inFlight) != 0;

        public void StartIfNeeded(
            string customFlowsDir,
            string customDutiesDir,
            string? officialPackDir,
            string? bundledFlowsDir,
            string? userFlowsDir,
            long repoRevision,
            long packGeneration,
            IReadOnlyList<(string Path, int Priority)>? repoEntries,
            IReadOnlyList<DutyFlowSourceBuildSpec>? extraSourceSpecs,
            bool forceReload)
        {
            lock (_lock)
            {
                if (_disposed)
                    return;

                if (!forceReload
                    && Volatile.Read(ref _inFlight) != 0
                    && _inFlightRepoRevision == repoRevision
                    && _inFlightPackGeneration == packGeneration
                    && string.Equals(_inFlightCustomFlowsDir, customFlowsDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightCustomDutiesDir, customDutiesDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightOfficialPackDir, officialPackDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightBundledDir, bundledFlowsDir, StringComparison.OrdinalIgnoreCase)
                    && string.Equals(_inFlightUserDir, userFlowsDir, StringComparison.OrdinalIgnoreCase))
                {
                    return;
                }

                var gen = ++_generation;
                _inFlightCustomFlowsDir = customFlowsDir;
                _inFlightCustomDutiesDir = customDutiesDir;
                _inFlightOfficialPackDir = officialPackDir;
                _inFlightBundledDir = bundledFlowsDir;
                _inFlightUserDir = userFlowsDir;
                _inFlightRepoRevision = repoRevision;
                _inFlightPackGeneration = packGeneration;
                _pending = null;
                Volatile.Write(ref _hasPending, 0);
                Volatile.Write(ref _inFlight, 1);

                _activeTask = _work.Run(token =>
                {
                    if (token.IsCancellationRequested)
                        return;
                    var staged = new DutyFlowCatalog();
                    IReadOnlyList<DutyFlowSourceGroup> sourceGroups = [];
                    string? warning = null;
                    try
                    {
                        LoadFlowsCatalogStatic(
                            staged,
                            customFlowsDir,
                            customDutiesDir,
                            officialPackDir,
                            bundledFlowsDir,
                            userFlowsDir,
                            repoEntries,
                            keepLastValidOnError: false,
                            out _,
                            out warning);
                        if (token.IsCancellationRequested)
                            return;
                        sourceGroups = BuildSourceGroupsStatic(officialPackDir, bundledFlowsDir, extraSourceSpecs);
                    }
                    catch (Exception ex)
                    {
                        warning = $"DutyFlow background preview load failed: {ex.Message}";
                    }

                    lock (_lock)
                    {
                        if (_disposed || gen != _generation)
                            return;
                        _pending = new PendingPreviewLoad(gen, customFlowsDir, customDutiesDir, bundledFlowsDir, userFlowsDir, repoRevision, packGeneration, staged, sourceGroups, forceReload, warning);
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

        [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Offline preview harness waits for the pending catalog.")]
        public bool WaitForCompletion(int timeoutMs)
        {
            Task? task;
            lock (_lock)
                task = _activeTask;

            return ManagedBackgroundWorkHost.WaitForOffline(task, TimeSpan.FromMilliseconds(timeoutMs));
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
            _work.Dispose();
        }
    }

    internal string? ResolveRecordingFlowsDirectory()
    {
        var customFlows = _configuration.DutyFlow.CustomFlowsDirectory;
        if (!string.IsNullOrWhiteSpace(customFlows))
            return customFlows.Trim();

        var customDuties = _configuration.Mechanics.CustomDutiesDirectory;
        if (!string.IsNullOrWhiteSpace(customDuties))
            return Path.Combine(customDuties.Trim(), "flows");

        return _pathLayout is not null
            ? Path.Combine(_pathLayout.StudioWorkspaceDirectory, "recordings", "duties", "flows")
            : null;
    }

    private bool HasExplicitCustomFlowOrDutyDirectory() =>
        !string.IsNullOrWhiteSpace(_configuration.DutyFlow.CustomFlowsDirectory)
        || !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);

    private string? ResolveFlowsDirectory() => ResolveRecordingFlowsDirectory();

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
        var useSetPos = allowSetPosInDuty && !hasDirectDir;
        var bypassNavmesh = move.BypassNavmesh || (allowSetPosInDuty && hasDirectDir);
        return new MacroMovementRequest(
            IsActive: true,
            Destination3D: move.TargetPosition,
            StopDistanceYalms: move.StopDistanceYalms,
            ForceReplan: move.ShouldReplan,
            ShouldJump: move.ShouldJump,
            DeflectDirection3D: new Vector3(move.DeflectDirectionXZ.X, 0f, move.DeflectDirectionXZ.Y),
            BypassNavmesh: bypassNavmesh,
            DirectMoveDirection3D: new Vector3(move.DirectMoveDirectionXZ.X, 0f, move.DirectMoveDirectionXZ.Y),
            UseSetPos: useSetPos,
            SetPosCooldownSec: setPosCooldownSec,
            HoldPosition: move.HoldPosition,
            AllowOffMeshTransition: move.AllowOffMeshTransition,
            IsAutoSlopeBypass: move.IsAutoSlopeBypass);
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
