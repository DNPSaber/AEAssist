using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;

namespace AEAssist4.Mechanics;

/// <summary>Extended encounter script load state for diagnostics.</summary>
public enum EncounterScriptState : byte
{
    /// <summary>No custom script for the active duty.</summary>
    None = 0,
    /// <summary>Background Roslyn compilation in progress.</summary>
    Prewarming = 1,
    /// <summary>Custom script compiled and active.</summary>
    Loaded = 2,
    /// <summary>Compilation or load failed.</summary>
    Failed = 3,
    /// <summary>Previous failure latched in the O(1) negative cache.</summary>
    NegativeCached = 4
}

/// <summary>Read-only diagnostic snapshot of <see cref="EncounterHost"/>.</summary>
public readonly record struct EncounterDebugInfo(
    uint TerritoryId,
    string DutyKey,
    string DutiesDirectory,
    bool CatalogLoaded,
    int LoadedDutyCount,
    string ActiveStageId,
    int DeclarativeRuleCount,
    int ActiveEffectCount,
    string ActiveStrategyId,
    bool HasScript,
    EncounterScriptState ScriptState,
    string ScriptErrorSummary,
    int NegativeCacheCount,
    uint PrewarmingTerritoryId);

/// <summary>
/// Lazy encounter host owning a private per-run <see cref="EncounterRunState"/> (no global blackboard).
/// Loads pure-JSON duties from <c>Duties/</c> only after first activation, compiles optional custom
/// <see cref="IEncounterScript"/> files on a serialized background prewarm (zero 60Hz directory scans,
/// zero main-thread compile loops), and resets atomically on zone change, wipe, or RuntimeSessionId change.
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Serialize script activation, disposal and compiler access across framework and prewarm threads.")]
public sealed class EncounterHost : IDisposable
{
    private const int PrewarmEventBufferCapacity = 64;
    private const float PrewarmReplayMaxAgeSec = 15f;
    private const float OverworldGracePeriodSec = 5.0f;
    private const float OverworldMaxOutOfCombatDistanceSq = 80f * 80f;

    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly IComputeClock? _computeClock;
    private readonly IContentPackRuntime? _contentPackRuntime;
    private readonly EncounterScriptCompiler _scriptCompiler;
    private readonly EncounterRunState _runState = new();
    private readonly EncounterWorldTracker _worldTracker;
    private DutyDataCatalog _catalog = new();
    private readonly DeepDungeonFloorMechanicProvider _deepDungeonMechanics = new();
    private readonly string? _scriptCacheDirectoryOverride;
    private readonly ManagedBackgroundWorkHost _work = new(nameof(EncounterHost));
    private readonly object _scriptSwapLock = new();
    private readonly object _compileLock = new();
    private readonly BufferedPrewarmEvent[] _prewarmEventBuffer = new BufferedPrewarmEvent[PrewarmEventBufferCapacity];
    private FrameworkDispatcher? _frameworkDispatcher;

    private bool _catalogInitialized;
    private int _catalogPrewarmInFlight;
    private string? _dutiesDirectory;
    private string? _bundledDutiesDirectory;
    private uint _activeTerritoryId;
    private long _lastRuntimeSessionId;
    private string? _activeDutyKey;
    private EncounterScriptLoadResult? _activeScriptResult;
    private HuntEncounterModule? _hunt;
    private EncounterModule? _lastActiveModule;
    private DutyStrategyCatalog _activeStrategies = DutyStrategyCatalog.Empty;
    private DutyWaymarksDocument? _activeWaymarks;
    private DutyStrategyRuntime _activeStrategyRuntime = DutyStrategyRuntime.Default;
    private ArenaBoundsSpec? _activeDefaultArenaSpec;
    private long _prewarmGeneration;
    private string? _prewarmingDutyKey;
    private uint _prewarmingManifestTerritoryId;
    private CancellationTokenSource? _prewarmCts;
    private Task? _prewarmTask;
    private PendingCatalogCommit? _pendingCatalogCommit;
    private PendingPrewarmCommit? _pendingPrewarmCommit;
    private bool _pendingScriptClear;
    private bool _inEvaluateFrame;
    private int _prewarmEventHead;
    private int _prewarmEventCount;
    private bool _prewarmedSessionUnbound;
    private string _activeStrategyId = string.Empty;
    private string _lastScriptError = string.Empty;
    private int _lastScriptState;
    private float _lastEncounterTimeOffsetSec;
    private uint _lastLoggedMissTerritoryId;
    private PendingCompileLog? _pendingCompileLog;
    private bool _disposed;
    private ContentPackResolver? _contentPackResolver;
    private bool _contentPackResolverInitialized;
    private OverworldEntry? _activeOverworldEntry;
    private ulong _activeOverworldObjectId;
    private uint _activeOverworldTerritoryId;
    private uint _activeOverworldFateId;
    private Vector3 _activeOverworldLastPos;
    private bool _hasActiveOverworldLastPos;
    private bool _activeOverworldMissing;
    private float _activeOverworldMissingSinceSec;
    private readonly HashSet<(string EntryKey, int ReloadVersion)> _failedOverworldKeys = [];
    private int _failedOverworldCount;
    private PartyPositionOverrideTable? _partyPositionOverrides;

    /// <summary>设置队内站位覆写表（供感知管线或 UI 传入队友 MT..D4 显式映射）。</summary>
    public void SetPartyPositionOverrides(PartyPositionOverrideTable? overrides) => _partyPositionOverrides = overrides;

    private sealed record PendingCompileLog(string DutyKey, bool Succeeded, double ElapsedMs, int DiagnosticCount, string? Error);

    private sealed record PendingCatalogCommit(
        DutyDataCatalog Catalog,
        string? BundledDir,
        string? UserDir,
        DutyCatalogLoadReport Report,
        double ElapsedMs,
        DeepDungeonMobRule[] MobRules,
        uint[] TrapOids);

    private sealed record PendingPrewarmCommit(
        long Generation,
        uint TerritoryId,
        string DutyKey,
        EncounterScriptLoadResult? Loaded,
        DutyStrategyCatalog? Strategies,
        DutyWaymarksDocument? Waymarks,
        DutyStrategyRuntime? StrategyRuntime,
        ArenaBoundsSpec? DefaultArenaSpec,
        PendingCompileLog? CompileLog,
        EncounterScriptState FinalState,
        string ErrorSummary,
        bool HasScriptCommit,
        DutyStrategyCatalog? BundleStrategies = null,
        DutyWaymarksDocument? BundleWaymarks = null);

    private readonly record struct BufferedPrewarmEvent(
        bool IsPlayActionTimelineSync,
        ExtendedCombatEvent ExtendedEvent,
        ulong ActorObjectId,
        ushort TimelineId,
        float NowSec);

    /// <summary>Constructs the lazy encounter host.</summary>
    public EncounterHost(
        Configuration configuration,
        PartyPositionResolver? partyPositionResolver = null,
        RuntimePathLayout? pathLayout = null,
        IComputeClock? computeClock = null,
        string? scriptCacheDirectoryOverride = null,
        FrameworkDispatcher? frameworkDispatcher = null,
        IContentPackRuntime? contentPackRuntime = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pathLayout = pathLayout;
        _computeClock = computeClock;
        _contentPackRuntime = contentPackRuntime;
        _frameworkDispatcher = frameworkDispatcher;
        _scriptCacheDirectoryOverride = string.IsNullOrWhiteSpace(scriptCacheDirectoryOverride)
            ? null
            : scriptCacheDirectoryOverride.Trim();
        _worldTracker = new EncounterWorldTracker(partyPositionResolver);
        _scriptCompiler = new EncounterScriptCompiler(pathLayout?.CoreDirectory, computeClock);
        if (_contentPackRuntime is not null)
            _contentPackRuntime.SnapshotChanged += OnContentPackSnapshotChanged;
        LookupByCfcId = cfcId => _catalog.TryGetByCfcId(cfcId, out var byCfc) ? byCfc : null;
        LookupOverworldByActorDataIds = dataIds =>
        {
            for (var i = 0; i < dataIds.Length; i++)
            {
                if (_catalog.TryGetOverworldByDataId(dataIds[i], out var entry)
                    && !string.IsNullOrWhiteSpace(entry.EntryKey)
                    && _catalog.TryGetByDutyKey(entry.EntryKey, out var byKey))
                {
                    return byKey;
                }
            }
            return null;
        };
    }

    /// <summary>挂接主线程派发器，使后台预热完成后在框架线程原子提交与卸载旧上下文。</summary>
    internal void AttachFrameworkDispatcher(FrameworkDispatcher dispatcher)
    {
        ArgumentNullException.ThrowIfNull(dispatcher);
        _frameworkDispatcher = dispatcher;
    }

    /// <summary>当前在编译期间暂存的待补放原生扩展事件数量（仅供诊断与单测观测）。</summary>
    internal int BufferedPrewarmEventCount => _prewarmEventCount;

    /// <summary>当前在途预热后台任务（仅供确定性单测等待）。</summary>
    internal Task? ActivePrewarmTaskForTest => Volatile.Read(ref _prewarmTask);

    /// <summary>深层迷宫非首领楼层轻量机制提供器（按需自 <c>global/deepdungeon/</c> 懒加载）。</summary>
    public DeepDungeonFloorMechanicProvider DeepDungeonMechanics => _deepDungeonMechanics;

    /// <summary>Whether the JSON duty catalog has been lazily loaded.</summary>
    public bool IsCatalogLoaded => _catalogInitialized;

    /// <summary>Number of duties loaded in the catalog (0 when not yet initialized).</summary>
    public int LoadedDutyCount => _catalog.Count;

    internal bool IsHighEndDuty(uint territoryId, uint? contentId)
    {
        if (contentId is > 0)
            return _catalog.TryGetByCfcId(contentId.Value, out var match)
                && match.Metadata.TerritoryId == territoryId && match.Metadata.IsHighEnd;
        return _catalog.TryGetByTerritoryId(territoryId, out var duty) && duty.Metadata.IsHighEnd;
    }

    internal DutyEcsBlueprint? GetTargetBlueprint(uint territoryId) =>
        _activeTerritoryId == territoryId && GetActiveEncounterModule() is EcsEncounterModule active
            ? active.Blueprint : null;

    /// <summary>Current active duty key (null if none).</summary>
    public string? ActiveDutyKey => _activeDutyKey ?? _hunt?.DutyKey;

    /// <summary>Whether a duty script or hunt module is active.</summary>
    public bool HasActiveEncounterEngine => _activeScriptResult?.Script is not null || _hunt is not null;

    /// <summary>Whether a compiled custom C# encounter script is currently active.</summary>
    public bool IsCustomScriptActive => _activeScriptResult?.Script is not null;

    /// <summary>当前是否处于野外遭遇脚本激活态（含金碟 GATE 与非首领 FATE/任务战）。</summary>
    public bool IsOverworldScriptActive => _activeOverworldEntry is not null && _activeScriptResult?.Script is not null;

    /// <summary>Available strategy catalog for the currently active duty.</summary>
    public DutyStrategyCatalog ActiveStrategies => _activeStrategies;

    /// <summary>当前生效攻略的预烘焙只读运行态（热路径零分配，供槽位分配器直接消费）。</summary>
    public DutyStrategyRuntime ActiveStrategyRuntime => _activeStrategyRuntime;

    /// <summary>Private per-run encounter state (never shared globally).</summary>
    public EncounterRunState RunState => _runState;

    /// <summary>Active encounter script stage/phase id (empty if none).</summary>
    public string ActiveStageId => GetActiveEncounterModule()?.CurrentPhaseId ?? string.Empty;

    /// <summary>当前活跃的副本机制模块类型名（无活跃模块时为 null）。</summary>
    public string? ActiveModuleName => _lastActiveModule?.GetType().Name;

    /// <summary>Effective strategy id applied to the active duty.</summary>
    public string ActiveStrategyId => _activeStrategyId;

    /// <summary>Returns a lightweight read-only diagnostic snapshot of the encounter host.</summary>
    public EncounterDebugInfo GetDebugInfo()
    {
        var hasScript = HasActiveEncounterEngine;
        var ecsScript = _activeScriptResult?.Script as IEcsEncounterScript;
        var state = (EncounterScriptState)Volatile.Read(ref _lastScriptState);
        if (Volatile.Read(ref _prewarmingDutyKey) is not null && !hasScript)
            state = EncounterScriptState.Prewarming;
        else if (hasScript)
            state = EncounterScriptState.Loaded;

        return new EncounterDebugInfo(
            TerritoryId: _activeTerritoryId,
            DutyKey: ActiveDutyKey ?? string.Empty,
            DutiesDirectory: _dutiesDirectory ?? string.Empty,
            CatalogLoaded: _catalogInitialized,
            LoadedDutyCount: _catalog.Count,
            ActiveStageId: GetActiveEncounterModule()?.CurrentPhaseId ?? string.Empty,
            DeclarativeRuleCount: ecsScript?.Blueprint.TriggerRules.Count ?? 0,
            ActiveEffectCount: ecsScript?.MechWorld.Hazards.Count ?? 0,
            ActiveStrategyId: _activeStrategyId,
            HasScript: hasScript,
            ScriptState: state,
            ScriptErrorSummary: Volatile.Read(ref _lastScriptError) ?? string.Empty,
            NegativeCacheCount: _scriptCompiler.NegativeCacheCount,
            PrewarmingTerritoryId: Volatile.Read(ref _prewarmingManifestTerritoryId));
    }

    /// <summary>Ensures the JSON duty catalog is loaded from disk (called lazily only when enabled).</summary>
    public void EnsureCatalogLoaded()
    {
        if (_catalogInitialized || _disposed)
            return;

        lock (_scriptSwapLock)
        {
            _pendingCatalogCommit = null;
            Volatile.Write(ref _catalogPrewarmInFlight, 0);
        }

        (_bundledDutiesDirectory, _dutiesDirectory) = ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        _catalogInitialized = true;
        var hasBundled = !string.IsNullOrWhiteSpace(_bundledDutiesDirectory)
            && (Directory.Exists(_bundledDutiesDirectory)
                || (ResolvePackRootFromCandidate(_bundledDutiesDirectory) is { } bundledRoot && Directory.Exists(bundledRoot)));
        var hasUser = !string.IsNullOrWhiteSpace(_dutiesDirectory)
            && (Directory.Exists(_dutiesDirectory)
                || (ResolvePackRootFromCandidate(_dutiesDirectory) is { } userRoot && Directory.Exists(userRoot)));
        if (!hasBundled && !hasUser)
        {
            CoreLogger.Warning($"Duties catalog directory not found: dir='{_dutiesDirectory ?? "-"}', bundled='{_bundledDutiesDirectory ?? "-"}'.");
            return;
        }

        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        var report = LoadDutyCatalog();
        var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
        CombatLog.TrustLoad(
            "declarative_catalog",
            0u,
            report.IsSuccess,
            elapsedMs,
            kind: "catalog",
            error: report.IsSuccess ? null : $"{report.Errors.Count} errors",
            src: nameof(EncounterHost));
        if (report.IsSuccess)
            CoreLogger.Info($"Duties catalog loaded: count={report.LoadedDutyCount}, dir='{_dutiesDirectory ?? _bundledDutiesDirectory}', bundled='{_bundledDutiesDirectory ?? "-"}'.");
        else
            CoreLogger.Warning($"Duties catalog loaded with {report.Errors.Count} issue(s) (count={report.LoadedDutyCount}) from {_dutiesDirectory ?? _bundledDutiesDirectory}.");
        LoadDeepDungeonRulesIfPresent();
    }

    /// <summary>Reloads the duty catalog explicitly (e.g. from UI button).</summary>
    public DutyCatalogLoadReport ReloadCatalog()
    {
        ContentPackLocator.InvalidateCache();
        _activeTerritoryId = 0u;
        _lastLoggedMissTerritoryId = 0u;
        _prewarmedSessionUnbound = false;
        ClearFailedOverworldKeys();
        ClearActiveOverworldState();
        DisposeActiveScript();
        lock (_scriptSwapLock)
        {
            _pendingCatalogCommit = null;
            Volatile.Write(ref _catalogPrewarmInFlight, 0);
        }
        (_bundledDutiesDirectory, _dutiesDirectory) = ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        _catalogInitialized = true;
        if (string.IsNullOrWhiteSpace(_dutiesDirectory) && string.IsNullOrWhiteSpace(_bundledDutiesDirectory))
            return new DutyCatalogLoadReport();

        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        var report = LoadDutyCatalog();
        var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
        CombatLog.TrustLoad(
            "declarative_catalog",
            0u,
            report.IsSuccess,
            elapsedMs,
            kind: "catalog_reload",
            error: report.IsSuccess ? null : $"{report.Errors.Count} errors",
            src: nameof(EncounterHost));
        _lastActiveModule = null;
        _activeDutyKey = null;
        _activeStrategyId = string.Empty;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        LoadDeepDungeonRulesIfPresent();
        return report;
    }

    /// <summary>
    /// Updates the active duty binding, resets atomically on zone change / RuntimeSessionId change,
    /// and executes the active C# encounter script into <paramref name="sink"/>.
    /// </summary>
    public bool EvaluateFrame(
        in CombatFrame frame,
        float nowSec,
        long runtimeSessionId,
        EncounterMechanicSink sink,
        bool isAntiKnockbackPlanned = false)
    {
        if (_disposed)
            return false;

        DrainPendingPrewarmCommits();
        if (!_catalogInitialized)
        {
            // 若进本异步目录预热已在后台运行，绝不在主帧阻塞同步扫盘；等后台完成后自动热切。
            if (Volatile.Read(ref _catalogPrewarmInFlight) != 0)
            {
                if (_activeDefaultArenaSpec is { } pendingArena && pendingArena.Shape != ArenaShape.Unbounded)
                    sink.SetArenaBounds(in pendingArena);
                return false;
            }
            EnsureCatalogLoaded();
        }
        FlushPendingCompileLog();

        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        if (_prewarmedSessionUnbound)
        {
            _prewarmedSessionUnbound = false;
            if (territoryId == _activeTerritoryId || (_activeOverworldEntry is not null && _activeOverworldTerritoryId == 0u))
                _lastRuntimeSessionId = runtimeSessionId;
        }
        var sessionChanged = runtimeSessionId != _lastRuntimeSessionId;
        var hasManifestDuty = territoryId != 0u && _catalog.TryGetByTerritoryId(territoryId, out _);
        if (territoryId != _activeTerritoryId || sessionChanged)
        {
            _lastRuntimeSessionId = runtimeSessionId;
            if (hasManifestDuty || sessionChanged || _activeOverworldEntry is null || territoryId != _activeOverworldTerritoryId)
            {
                if (_activeOverworldEntry is not null && _activeOverworldTerritoryId == 0u && !hasManifestDuty && !sessionChanged)
                {
                    _activeOverworldTerritoryId = territoryId;
                    _activeTerritoryId = territoryId;
                }
                else
                {
                    SwitchDuty(territoryId);
                }
            }
        }

        // 野外遭遇激活与滞回生命周期：仅在无 manifest 副本命中且非副本实例时运行。
        var isInstancedNonManifest = frame.Encounter.ContentId is > 0
            || frame.Encounter.IsDungeon == true
            || frame.Encounter.InDeepDungeon == true
            || frame.Encounter.IsPvp == true;
        var script = _activeScriptResult?.Script;
        var useBuiltInHunt = false;
        if (!hasManifestDuty && !isInstancedNonManifest)
        {
            var owSettings = _configuration.Mechanics;
            var hasOverworldCandidate = TryResolveOverworldEncounter(
                in frame,
                out var owEntry,
                out var owObjectId,
                out var owFateId,
                out var owPos,
                out var hasOwPos,
                out useBuiltInHunt);

            if (_activeOverworldEntry is not null)
            {
                var policyRevoked = !IsOverworldAllowedByPolicy(_activeOverworldEntry, owSettings);
                var leftActiveFate = _activeOverworldEntry.Category == OverworldCategory.Fate
                    && _activeOverworldFateId != 0u
                    && frame.Encounter.ActiveFateId != _activeOverworldFateId;
                var tooFarOutOfCombat = frame.Player.InCombat != true
                    && _activeOverworldEntry.Category != OverworldCategory.GoldSaucer
                    && _hasActiveOverworldLastPos
                    && frame.Player.PositionYalms is { } playerPos
                    && Vector3.DistanceSquared(playerPos, _activeOverworldLastPos) > OverworldMaxOutOfCombatDistanceSq;

                if (policyRevoked || leftActiveFate || tooFarOutOfCombat || useBuiltInHunt)
                {
                    DisposeActiveOverworld();
                    script = null;
                }
                else if (hasOverworldCandidate && owEntry is not null)
                {
                    if (string.Equals(owEntry.EntryKey, _activeOverworldEntry.EntryKey, StringComparison.OrdinalIgnoreCase))
                    {
                        _activeOverworldObjectId = owObjectId;
                        _activeOverworldFateId = owFateId != 0u ? owFateId : _activeOverworldFateId;
                        if (hasOwPos)
                        {
                            _activeOverworldLastPos = owPos;
                            _hasActiveOverworldLastPos = true;
                        }
                        _activeOverworldMissing = false;
                    }
                    else
                    {
                        SwitchOverworldEncounter(territoryId, owEntry, owObjectId, owFateId, owPos, hasOwPos);
                        script = _activeScriptResult?.Script;
                    }
                }
                else
                {
                    if (!_activeOverworldMissing || nowSec < _activeOverworldMissingSinceSec)
                    {
                        _activeOverworldMissing = true;
                        _activeOverworldMissingSinceSec = nowSec;
                    }
                    else if (nowSec - _activeOverworldMissingSinceSec >= OverworldGracePeriodSec)
                    {
                        DisposeActiveOverworld();
                        script = null;
                    }
                }
            }
            else if (hasOverworldCandidate && owEntry is not null)
            {
                SwitchOverworldEncounter(territoryId, owEntry, owObjectId, owFateId, owPos, hasOwPos);
                script = _activeScriptResult?.Script;
            }
        }
        else if (_activeOverworldEntry is not null)
        {
            DisposeActiveOverworld();
            script = null;
        }

        if (script is null && (_activeDutyKey is null || useBuiltInHunt))
        {
            var hunt = HuntEncounterModule.Resolve(in frame, _hunt);
            if (_hunt is not null && hunt is null)
            {
                _worldTracker.Reset();
                _lastActiveModule = null;
            }
            _hunt = hunt;
            script = hunt;
        }
        if (script is null)
        {
            if (_activeDefaultArenaSpec is { } defaultArena && defaultArena.Shape != ArenaShape.Unbounded)
                sink.SetArenaBounds(in defaultArena);
            if (frame.Encounter.InDeepDungeon == true && _deepDungeonMechanics.HasAnyRules)
                return _deepDungeonMechanics.Emit(in frame, nowSec, sink) > 0;
            return false;
        }

        EncounterModule? activeModule = null;
        if (script is MultiBossEncounterScript multi)
            activeModule = multi.SyncActiveBoss(in frame) ?? (script as EncounterModule);
        else if (script is EncounterModule mod)
            activeModule = mod;

        var newlyActivatedModule = activeModule is not null && !ReferenceEquals(activeModule, _lastActiveModule);
        if (!ReferenceEquals(activeModule, _lastActiveModule))
        {
            if (_lastActiveModule is not null)
                _worldTracker.Reset();
            _lastActiveModule = activeModule;
        }

        _inEvaluateFrame = true;
        try
        {
            PushLiveFrameMarkersToWorld(in frame);
            var world = _worldTracker.ProcessFrame(in frame, activeModule: activeModule, partyOverrides: _partyPositionOverrides, isAntiKnockbackPlanned: isAntiKnockbackPlanned);
            if (newlyActivatedModule && _prewarmEventCount > 0)
                ReplayBufferedPrewarmEvents(activeModule!, nowSec);
            var timeOffsetSec = nowSec - world.NowSec;
            _lastEncounterTimeOffsetSec = float.IsFinite(timeOffsetSec) ? timeOffsetSec : 0f;
            sink.SetEncounterTimeOffset(_lastEncounterTimeOffsetSec);
            sink.SetActiveSource(HazardSourceKind.Script);
            script.Update(in world);
            script.Emit(in world, sink);
            // 脚本提交结束后复位时钟偏移，避免后续按宿主 nowSec 发射的深宫/自动传感规约被二次偏移。
            sink.SetEncounterTimeOffset(0f);
            // 深层迷宫同一 TerritoryId 覆盖 X1–X9 小怪层与 X0 首领层；即便已加载 X0 首领脚本，仍同步发射非首领层小怪规则与已显露陷阱。
            if (frame.Encounter.InDeepDungeon == true && _deepDungeonMechanics.HasAnyRules)
                _deepDungeonMechanics.Emit(in frame, nowSec, sink);
            return true;
        }
        finally
        {
            _inEvaluateFrame = false;
        }
    }

    /// <summary>
    /// Triggers non-blocking background Roslyn prewarm for the target duty territory
    /// (e.g., when DutyFlow queues, selects, or enters a duty). Safe to call repeatedly.
    /// </summary>
    public void PrewarmTerritory(uint territoryId)
    {
        if (_disposed || territoryId == 0u)
            return;

        DrainPendingPrewarmCommits();
        EnsureCatalogLoaded();
        if (territoryId == _activeTerritoryId)
            return;

        SwitchDuty(territoryId);
        _prewarmedSessionUnbound = true;
    }

    /// <summary>
    /// 全异步进本预热入口（零主线程读盘与零主线程编译）：
    /// 即使副本目录尚未加载，也在后台线程一次性完成目录装载、资产解析与 Roslyn 脚本编译，
    /// 切图或释放时通过 <see cref="CancellationToken"/> 立即取消旧代次并回收过期程序集上下文。
    /// </summary>
    public void PrewarmTerritoryAsync(uint territoryId)
    {
        if (_disposed || territoryId == 0u)
            return;

        DrainPendingPrewarmCommits();
        if (_catalogInitialized)
        {
            if (territoryId == _activeTerritoryId)
                return;

            SwitchDuty(territoryId);
            _prewarmedSessionUnbound = true;
            return;
        }

        var customOverride = _configuration.Mechanics.CustomDutiesDirectory;
        var (bundledDir, userDir) = ResolveDutiesDirectories(_pathLayout, customOverride);
        var packsDir = _pathLayout?.PacksDirectory;
        var cacheOverride = _scriptCacheDirectoryOverride;

        long generation;
        CancellationTokenSource cts;
        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        EncounterScriptLoadResult? prevActive;
        lock (_scriptSwapLock)
        {
            if (_disposed)
                return;
            if (Volatile.Read(ref _catalogPrewarmInFlight) != 0 && Volatile.Read(ref _prewarmingManifestTerritoryId) == territoryId)
                return;

            generation = ++_prewarmGeneration;
            prevCts = _prewarmCts;
            cts = _work.Link(CancellationToken.None);
            _prewarmCts = cts;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            prevActive = Interlocked.Exchange(ref _activeScriptResult, null);
            Volatile.Write(ref _prewarmingDutyKey, $"territory:{territoryId}");
            Volatile.Write(ref _prewarmingManifestTerritoryId, territoryId);
            Volatile.Write(ref _catalogPrewarmInFlight, 1);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Prewarming);
            Volatile.Write(ref _lastScriptError, string.Empty);
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();
        prevActive?.Dispose();

        _activeTerritoryId = territoryId;
        _activeDutyKey = null;
        ClearActiveOverworldState();
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        _prewarmedSessionUnbound = true;
        ClearPrewarmEventBuffer();

        var token = cts.Token;
        var prewarmTask = _work.Run(_ =>
        {
            try
            {
                RunCatalogAndTerritoryPrewarm(
                    territoryId,
                    customOverride,
                    bundledDir,
                    userDir,
                    packsDir,
                    cacheOverride,
                    generation,
                    token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // 切图或释放主动取消旧代次，静默退出。
            }
            catch (Exception ex)
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
                        Volatile.Write(ref _lastScriptError, ex.Message);
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                }
                CoreLogger.Warning($"Encounter async catalog/script prewarm failed for TerritoryId={territoryId}: {ex.Message}");
            }
            finally
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _catalogPrewarmInFlight, 0);
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                    if (ReferenceEquals(_prewarmCts, cts))
                        _prewarmCts = null;
                }
                DisposeTokenSourceSafely(cts);
            }
        });
        Volatile.Write(ref _prewarmTask, prewarmTask);
    }

    /// <summary>
    /// 离线回放预热：同步加载副本目录、切换至目标场景并等待后台自定义脚本编译完成，
    /// 确保首帧起即可激活自定义机制脚本（不影响线上 <see cref="EvaluateFrame"/> 的异步行为）。
    /// </summary>
    [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Offline replay must finish loading the encounter before stepping the clock.")]
    public bool PrewarmTerritoryForReplay(uint territoryId, TimeSpan timeout)
    {
        if (_disposed || territoryId == 0u)
            return false;

        DrainPendingPrewarmCommits();
        EnsureCatalogLoaded();
        if (territoryId != _activeTerritoryId)
        {
            SwitchDuty(territoryId);
            _prewarmedSessionUnbound = true;
        }

        if (timeout > TimeSpan.Zero && Volatile.Read(ref _prewarmingManifestTerritoryId) == territoryId)
        {
            ManagedBackgroundWorkHost.WaitForOffline(Volatile.Read(ref _prewarmTask), timeout);
        }

        DrainPendingPrewarmCommits();
        FlushPendingCompileLog();
        return IsCustomScriptActive;
    }

    /// <summary>
    /// 离线回放与测试用同步预热：加载指定野外遭遇条目脚本并等待编译完成。
    /// 已移除条目（<c>removed_*</c>）或未知条目始终返回 false。
    /// </summary>
    [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Offline replay must finish loading the entry before stepping the clock.")]
    public bool PrewarmOverworldForReplay(string entryKey, TimeSpan timeout)
    {
        if (_disposed || string.IsNullOrWhiteSpace(entryKey))
            return false;

        DrainPendingPrewarmCommits();
        EnsureCatalogLoaded();
        if (!_catalog.TryGetOverworldByKey(entryKey, out var entry) || entry.Category == OverworldCategory.Removed)
            return false;

        if (_activeOverworldEntry is null || !string.Equals(_activeOverworldEntry.EntryKey, entry.EntryKey, StringComparison.OrdinalIgnoreCase))
        {
            SwitchOverworldEncounter(0u, entry, objectId: 0UL, fateId: 0u, Vector3.Zero, hasPos: false);
            _prewarmedSessionUnbound = true;
        }

        if (timeout > TimeSpan.Zero && string.Equals(Volatile.Read(ref _prewarmingDutyKey), entry.EntryKey, StringComparison.OrdinalIgnoreCase))
        {
            ManagedBackgroundWorkHost.WaitForOffline(Volatile.Read(ref _prewarmTask), timeout);
        }

        DrainPendingPrewarmCommits();
        FlushPendingCompileLog();
        return IsCustomScriptActive;
    }

    /// <summary>尝试在离线回放 boss DataId 列表中查找首个未移除的野外条目键（供 CombatReplay 接线）。</summary>
    public bool TryFindOverworldEntryForReplay(ReadOnlySpan<uint> dataIds, out string entryKey)
    {
        EnsureCatalogLoaded();
        for (var i = 0; i < dataIds.Length; i++)
        {
            if (_catalog.TryGetOverworldByDataId(dataIds[i], out var entry)
                && entry.Category != OverworldCategory.Removed
                && !string.IsNullOrWhiteSpace(entry.EntryKey))
            {
                entryKey = entry.EntryKey;
                return true;
            }
        }

        entryKey = string.Empty;
        return false;
    }

    /// <summary>Resets per-run state atomically on wipe or combat end (without unloading duty assets).</summary>
    public void ResetRun() => ResetRun(preserveStage: false);

    /// <summary>重置单局状态；<paramref name="preserveStage"/> 为 true 时保留多阶段副本已完成阶段与单模块状态机阶段，同时清空全部活跃组件与 ECS 瞬态危险以对齐时钟纪元。</summary>
    public void ResetRun(bool preserveStage)
    {
        _hunt = null;
        ClearPrewarmEventBuffer();
        _runState.ResetRun();
        _worldTracker.Reset();
        if (!preserveStage)
            _activeScriptResult?.Script?.ResetRun();
        else if (_activeScriptResult?.Script is MultiBossEncounterScript multi)
            multi.ResetActiveStageState();
        else if (_activeScriptResult?.Script is EncounterModule module)
            module.ResetTransientCombatState();
        _lastActiveModule = null;
    }

    /// <summary>Re-applies the configured strategy selection to the currently active duty.</summary>
    public void ApplyCurrentStrategySelection()
    {
        var selection = _configuration.Mechanics.GetEffectiveSelection(_activeDutyKey);
        _activeStrategyId = selection.StrategyId;
        _activeStrategyRuntime = _activeStrategies.CreateRuntime(selection, _activeWaymarks);
        _activeScriptResult?.Script?.AttachStrategyCatalog(_activeStrategies, _activeWaymarks);
        _activeScriptResult?.Script?.ApplyStrategy(selection);
    }

    /// <summary>Releases all active scripts, collectible ALCs, and loaded catalog state when disabled.</summary>
    public void ReleaseAll()
    {
        EncounterScriptLoadResult? prev;
        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        lock (_scriptSwapLock)
        {
            _prewarmGeneration++;
            prevCts = _prewarmCts;
            _prewarmCts = null;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            _pendingCatalogCommit = null;
            _pendingScriptClear = false;
            Volatile.Write(ref _catalogPrewarmInFlight, 0);
            Volatile.Write(ref _prewarmingDutyKey, null);
            Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
            Volatile.Write(ref _prewarmTask, null);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
            prev = Interlocked.Exchange(ref _activeScriptResult, null);
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();
        ClearPrewarmEventBuffer();
        _prewarmedSessionUnbound = false;
        ClearActiveOverworldState();
        ClearFailedOverworldKeys();
        Interlocked.Exchange(ref _pendingCompileLog, null);
        _activeTerritoryId = 0u;
        _lastLoggedMissTerritoryId = 0u;
        _activeDutyKey = null;
        _hunt = null;
        _activeStrategyId = string.Empty;
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        prev?.Dispose();
        _worldTracker.Reset();
        _deepDungeonMechanics.ClearTraps();
        _runState.ResetRun();
        _contentPackResolver = null;
        _contentPackResolverInitialized = false;
        _catalogInitialized = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_scriptSwapLock)
        {
            if (_disposed)
                return;

            _disposed = true;
        }

        if (_contentPackRuntime is not null)
            _contentPackRuntime.SnapshotChanged -= OnContentPackSnapshotChanged;
        ReleaseAll();
        _work.Dispose();
    }

    private EncounterModule? GetActiveEncounterModule()
    {
        var script = _activeScriptResult?.Script ?? _hunt;
        if (script is MultiBossEncounterScript multi)
            return multi.ActiveBossModule ?? (script as EncounterModule);
        return script as EncounterModule;
    }

    private void SwitchDuty(uint territoryId)
    {
        _activeTerritoryId = territoryId;
        _activeDutyKey = null;
        ClearActiveOverworldState();
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        ClearPrewarmEventBuffer();
        DisposeActiveScript();
        _worldTracker.Reset();
        _deepDungeonMechanics.ClearTraps();
        _runState.ResetRun();

        if (territoryId == 0u || !_catalog.TryGetByTerritoryId(territoryId, out var bundle))
        {
            if (territoryId != 0u && _lastLoggedMissTerritoryId != territoryId)
            {
                _lastLoggedMissTerritoryId = territoryId;
                CoreLogger.Info($"No encounter script registered for TerritoryId={territoryId} (catalogCount={_catalog.Count}, dutiesDir='{_dutiesDirectory ?? _bundledDutiesDirectory ?? "-"}').");
            }
            return;
        }

        _lastLoggedMissTerritoryId = 0u;
        _activeDutyKey = bundle.DutyKey;

        // 默认场地来自内存 metadata，0ms 同步就绪；即使开怪早于脚本编译完成，首帧即可生效场地边界。
        var defaultArenaDto = bundle.Metadata.DefaultArena;
        if (defaultArenaDto is not null)
        {
            var spec = defaultArenaDto.ToSpec();
            _activeDefaultArenaSpec = spec.Shape == ArenaShape.Unbounded ? null : spec;
        }

        var selection = _configuration.Mechanics.GetEffectiveSelection(bundle.DutyKey);
        _activeStrategyId = selection.StrategyId;
        var customDutiesOverride = _configuration.Mechanics.CustomDutiesDirectory;

        var entry = FindManifestEntry(bundle.DutyKey);
        if ((!string.IsNullOrWhiteSpace(_dutiesDirectory) || !string.IsNullOrWhiteSpace(_bundledDutiesDirectory))
            && entry is { HasCustomScript: true })
        {
            // 资产读盘、脚本路径解析与 Roslyn 编译统一下沉至后台线程，主线程仅快照不可变输入。
            ScheduleScriptPrewarm(
                territoryId,
                bundle,
                entry.GetEffectiveScriptDirectory(),
                selection,
                customDutiesOverride,
                _dutiesDirectory,
                _bundledDutiesDirectory,
                _pathLayout?.PacksDirectory,
                _scriptCacheDirectoryOverride);
        }
        else
        {
            bundle.EnsureAssetsLoaded();
            var strategies = bundle.Strategies;
            var waymarks = bundle.Waymarks;
            TryLoadMissingPackAssets(bundle.DutyKey, ref strategies, ref waymarks);
            _activeStrategies = strategies;
            _activeWaymarks = waymarks;
            _activeStrategyRuntime = _activeStrategies.CreateRuntime(selection, _activeWaymarks);

            CancellationTokenSource? prevCts;
            lock (_scriptSwapLock)
            {
                _prewarmGeneration++;
                prevCts = _prewarmCts;
                _prewarmCts = null;
                Volatile.Write(ref _prewarmingDutyKey, null);
                Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                Volatile.Write(ref _prewarmTask, null);
            }
            CancelTokenSourceSafely(prevCts);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
        }
    }

    private bool IsOverworldKeyFailed(string entryKey, int reloadVersion)
    {
        if (Volatile.Read(ref _failedOverworldCount) == 0)
            return false;

        lock (_scriptSwapLock)
            return _failedOverworldKeys.Contains((entryKey, reloadVersion));
    }

    private void MarkOverworldKeyFailed(string entryKey, int reloadVersion)
    {
        lock (_scriptSwapLock)
            MarkOverworldKeyFailedLocked(entryKey, reloadVersion);
    }

    private void MarkOverworldKeyFailedLocked(string entryKey, int reloadVersion)
    {
        if (_failedOverworldKeys.Add((entryKey, reloadVersion)))
            Volatile.Write(ref _failedOverworldCount, _failedOverworldKeys.Count);
    }

    private void ClearFailedOverworldKeys()
    {
        lock (_scriptSwapLock)
        {
            _failedOverworldKeys.Clear();
            Volatile.Write(ref _failedOverworldCount, 0);
        }
    }

    private void ClearActiveOverworldState()
    {
        _activeOverworldEntry = null;
        _activeOverworldObjectId = 0UL;
        _activeOverworldTerritoryId = 0u;
        _activeOverworldFateId = 0u;
        _activeOverworldLastPos = Vector3.Zero;
        _hasActiveOverworldLastPos = false;
        _activeOverworldMissing = false;
        _activeOverworldMissingSinceSec = 0f;
    }

    private void DisposeActiveOverworld()
    {
        ClearActiveOverworldState();
        _activeDutyKey = null;
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        DisposeActiveScript();
        _worldTracker.Reset();
        _runState.ResetRun();
    }

    private static bool IsOverworldAllowedByPolicy(OverworldEntry entry, MechanicsSettings settings)
    {
        if (!settings.EnableOverworldEncounters)
            return false;

        if (entry.Category is OverworldCategory.Removed or OverworldCategory.Unknown)
            return false;

        if (entry.Category == OverworldCategory.Hunt && settings.PreferBuiltInHunts && HuntEncounterModule.SupportsDataId(entry.DataId))
            return false;

        return settings.OverworldMaturity switch
        {
            OverworldMaturityPolicy.VerifiedOnly => entry.MaturityLevel == OverworldMaturity.Verified,
            OverworldMaturityPolicy.IncludeContributed => entry.MaturityLevel is OverworldMaturity.Verified or OverworldMaturity.Contributed,
            OverworldMaturityPolicy.IncludeAllWip => entry.MaturityLevel is OverworldMaturity.Verified or OverworldMaturity.Contributed or OverworldMaturity.Wip,
            _ => false
        };
    }

    private bool TryResolveOverworldEncounter(
        in CombatFrame frame,
        out OverworldEntry? selectedEntry,
        out ulong selectedObjectId,
        out uint selectedFateId,
        out Vector3 selectedPos,
        out bool hasSelectedPos,
        out bool preferBuiltInHunt)
    {
        selectedEntry = null;
        selectedObjectId = 0UL;
        selectedFateId = 0u;
        selectedPos = Vector3.Zero;
        hasSelectedPos = false;
        preferBuiltInHunt = false;

        var settings = _configuration.Mechanics;
        if (!settings.EnableOverworldEncounters || _catalog.OverworldEntries.Count == 0)
            return false;

        var selectedTargetId = frame.CurrentTarget.ObjectId ?? frame.Player.CurrentTargetObjectId;
        var playerId = frame.Player.ObjectId;
        var hasPlayerPos = frame.Player.PositionYalms.HasValue;
        var pPos = frame.Player.PositionYalms.GetValueOrDefault();
        var inMission = frame.Encounter.InMission == true;
        var activeFateId = frame.Encounter.ActiveFateId ?? 0u;
        var bestRank = -1;
        var bestDistSq = float.MaxValue;
        var bestBuiltInHuntRank = -1;
        var reloadVersion = _catalog.ReloadVersion;

        var entities = frame.Entities.Span;
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId == 0UL || entity.DataId == 0u || entity.IsDead == true || entity.CurrentHp == 0 || entity.IsPlayerCharacter == true)
                continue;
            if (entity.Category == CombatEntityCategory.PartyMember)
                continue;

            var builtInHunt = settings.PreferBuiltInHunts
                && entity.FateId is not > 0
                && entity.IsHostile != false
                && entity.Category == CombatEntityCategory.Hostile
                && HuntEncounterModule.SupportsDataId(entity.DataId);
            if (builtInHunt)
            {
                var hRank = selectedTargetId == entity.ObjectId ? 3
                    : _hunt?.ObjectId == entity.ObjectId ? 2
                    : (playerId != 0UL && entity.CurrentTargetObjectId == playerId)
                        || frame.EnemyList.Contains(entity.ObjectId)
                        || entity.InCombat == true ? 1 : 0;
                if (hRank > bestBuiltInHuntRank)
                    bestBuiltInHuntRank = hRank;
                continue;
            }

            if (!_catalog.TryGetOverworldByDataId(entity.DataId, out var candidate))
                continue;
            if (!IsOverworldAllowedByPolicy(candidate, settings))
                continue;
            if (IsOverworldKeyFailed(candidate.EntryKey, reloadVersion))
                continue;

            var isGoldSaucer = candidate.Category == OverworldCategory.GoldSaucer;
            var isFate = candidate.Category == OverworldCategory.Fate;
            if (!isGoldSaucer && entity.IsHostile == false)
                continue;
            if (isFate && entity.FateId is > 0 && activeFateId != 0u && entity.FateId != activeFateId)
                continue;

            var isCurrentTarget = selectedTargetId == entity.ObjectId;
            var isActiveActor = _activeOverworldObjectId == entity.ObjectId
                && _activeOverworldEntry is not null
                && string.Equals(_activeOverworldEntry.EntryKey, candidate.EntryKey, StringComparison.OrdinalIgnoreCase);
            var isEngaged = (playerId != 0UL && entity.CurrentTargetObjectId == playerId)
                || frame.EnemyList.Contains(entity.ObjectId)
                || entity.InCombat == true;

            if (!isCurrentTarget && !isActiveActor && !isEngaged && !isFate && !isGoldSaucer && !inMission)
                continue;

            var rank = isCurrentTarget ? 3 : isActiveActor ? 2 : isEngaged ? 1 : 0;
            var distSq = hasPlayerPos && entity.PositionYalms is { } ePos
                ? Vector3.DistanceSquared(pPos, ePos)
                : float.MaxValue;

            if (rank > bestRank || (rank == bestRank && distSq < bestDistSq))
            {
                bestRank = rank;
                bestDistSq = distSq;
                selectedEntry = candidate;
                selectedObjectId = entity.ObjectId;
                selectedFateId = entity.FateId ?? activeFateId;
                if (entity.PositionYalms is { } pos)
                {
                    selectedPos = pos;
                    hasSelectedPos = true;
                }
                else
                {
                    selectedPos = Vector3.Zero;
                    hasSelectedPos = false;
                }
            }
        }

        if (bestBuiltInHuntRank >= 1 && bestBuiltInHuntRank >= bestRank)
        {
            preferBuiltInHunt = true;
            selectedEntry = null;
            selectedObjectId = 0UL;
            selectedFateId = 0u;
            selectedPos = Vector3.Zero;
            hasSelectedPos = false;
            return false;
        }

        return selectedEntry is not null;
    }

    private void SwitchOverworldEncounter(
        uint territoryId,
        OverworldEntry entry,
        ulong objectId,
        uint fateId,
        Vector3 pos,
        bool hasPos)
    {
        DisposeActiveScript();
        _worldTracker.Reset();
        _deepDungeonMechanics.ClearTraps();
        _runState.ResetRun();

        _activeTerritoryId = territoryId;
        _activeDutyKey = entry.EntryKey;
        _activeOverworldEntry = entry;
        _activeOverworldObjectId = objectId;
        _activeOverworldTerritoryId = territoryId;
        _activeOverworldFateId = entry.Category == OverworldCategory.Fate ? fateId : 0u;
        _activeOverworldLastPos = pos;
        _hasActiveOverworldLastPos = hasPos;
        _activeOverworldMissing = false;
        _activeOverworldMissingSinceSec = 0f;
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;

        var selection = _configuration.Mechanics.GetEffectiveSelection(entry.EntryKey);
        _activeStrategyId = selection.StrategyId;
        ScheduleOverworldScriptPrewarm(entry, selection);
    }

    private string[] ResolveOverworldScriptFiles(string entryKey)
    {
        if (!IsValidDutyKey(entryKey))
            return [];

        var relativeDir = $"global/overworld/scripts/{entryKey}";
        var hasUserOverride = !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);
        var writablePackRoot = ResolvePackRootFromCandidate(_dutiesDirectory);
        var bundledPackRoot = ResolvePackRootFromCandidate(_bundledDutiesDirectory);
        if (hasUserOverride && !string.IsNullOrWhiteSpace(writablePackRoot))
        {
            var overrideFiles = ResolveScriptFiles(writablePackRoot, entryKey, relativeDir);
            if (overrideFiles.Length > 0)
                return overrideFiles;
            return [];
        }

        // B6 信任锚与授权门禁：运行期接入 IContentPackRuntime 时，overworldScript 仅限受信任官方包解析，绝不回退 Packs/local。
        if (_contentPackRuntime is not null)
        {
            if (_contentPackRuntime.TryResolve(entryKey, ContentPackRoles.OverworldScript, "main", sourceId: null, out var runtimeEntry, out _)
                && runtimeEntry is { IsOfficial: true }
                && runtimeEntry.EntryFiles.Length > 0)
            {
                return runtimeEntry.EntryFiles;
            }

            return [];
        }

        if (GetContentPackResolver() is { } contentPackResolver
            && contentPackResolver.TryResolve(entryKey, ContentPackRoles.OverworldScript, "main", out var packResolution)
            && packResolution.Kind == ContentPackResolutionKind.Pack
            && packResolution.Entry is { } packEntry
            && contentPackResolver.TryResolveEntryFiles(packEntry, out var packFiles))
        {
            return packFiles.ToArray();
        }

        if (!string.IsNullOrWhiteSpace(bundledPackRoot))
            return ResolveScriptFiles(bundledPackRoot, entryKey, relativeDir);

        return [];
    }

    private void ScheduleOverworldScriptPrewarm(OverworldEntry entry, DutyStrategySelection selection)
    {
        var scriptPaths = ResolveOverworldScriptFiles(entry.EntryKey);
        if (scriptPaths.Length == 0)
        {
            var missingMsg = $"Overworld script files missing for entryKey='{entry.EntryKey}' (dataId={entry.DataId}).";
            CoreLogger.Warning(missingMsg);
            MarkOverworldKeyFailed(entry.EntryKey, _catalog.ReloadVersion);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
            Volatile.Write(ref _lastScriptError, missingMsg);
            return;
        }

        StartOverworldScriptPrewarm(
            entry.EntryKey,
            _catalog.ReloadVersion,
            scriptPaths,
            selection,
            _dutiesDirectory,
            _pathLayout?.PacksDirectory,
            _scriptCacheDirectoryOverride);
    }

    private void StartOverworldScriptPrewarm(
        string entryKey,
        int reloadVersion,
        string[] scriptPaths,
        DutyStrategySelection selection,
        string? writableDutiesDir,
        string? packsDirectory,
        string? cacheDirectoryOverride)
    {
        long generation;
        CancellationTokenSource cts;
        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        lock (_scriptSwapLock)
        {
            if (_disposed || string.Equals(_prewarmingDutyKey, entryKey, StringComparison.OrdinalIgnoreCase))
                return;

            generation = ++_prewarmGeneration;
            prevCts = _prewarmCts;
            cts = _work.Link(CancellationToken.None);
            _prewarmCts = cts;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            Volatile.Write(ref _prewarmingDutyKey, entryKey);
            Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Prewarming);
            Volatile.Write(ref _lastScriptError, string.Empty);
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();

        var cacheDir = ResolveEncounterScriptCacheDirectory(cacheDirectoryOverride, packsDirectory, writableDutiesDir);
        var token = cts.Token;
        var prewarmTask = _work.Run(_ =>
        {
            EncounterScriptLoadResult? loaded = null;
            try
            {
                var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
                lock (_compileLock)
                {
                    token.ThrowIfCancellationRequested();
                    lock (_scriptSwapLock)
                    {
                        if (_disposed || _prewarmGeneration != generation)
                            return;
                    }

                    loaded = _scriptCompiler.CompileFromFilesCancellable(scriptPaths, cacheDir, token);
                }

                token.ThrowIfCancellationRequested();
                var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
                if (loaded.Succeeded && loaded.Script is not null)
                {
                    loaded.Script.AttachStrategyCatalog(DutyStrategyCatalog.Empty, null);
                    loaded.Script.ApplyStrategy(selection);
                }

                PendingPrewarmCommit commit;
                if (loaded.Succeeded && loaded.Script is not null)
                {
                    commit = new PendingPrewarmCommit(
                        generation,
                        TerritoryId: 0u,
                        DutyKey: entryKey,
                        Loaded: loaded,
                        Strategies: DutyStrategyCatalog.Empty,
                        Waymarks: null,
                        StrategyRuntime: DutyStrategyRuntime.Default,
                        DefaultArenaSpec: null,
                        CompileLog: new PendingCompileLog(entryKey, true, elapsedMs, 0, null),
                        FinalState: EncounterScriptState.Loaded,
                        ErrorSummary: string.Empty,
                        HasScriptCommit: true);
                    loaded = null;
                }
                else
                {
                    MarkOverworldKeyFailed(entryKey, reloadVersion);
                    var state = loaded.FromNegativeCache ? EncounterScriptState.NegativeCached : EncounterScriptState.Failed;
                    var errorSummary = loaded.ErrorSummary ?? string.Empty;
                    loaded.Dispose();
                    loaded = null;
                    commit = new PendingPrewarmCommit(
                        generation,
                        TerritoryId: 0u,
                        DutyKey: entryKey,
                        Loaded: null,
                        Strategies: DutyStrategyCatalog.Empty,
                        Waymarks: null,
                        StrategyRuntime: DutyStrategyRuntime.Default,
                        DefaultArenaSpec: null,
                        CompileLog: new PendingCompileLog(entryKey, false, elapsedMs, 1, errorSummary),
                        FinalState: state,
                        ErrorSummary: errorSummary,
                        HasScriptCommit: true);
                }

                PublishPrewarmCommit(commit);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                loaded?.Dispose();
            }
            catch (Exception ex)
            {
                loaded?.Dispose();
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        MarkOverworldKeyFailedLocked(entryKey, reloadVersion);
                        Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
                        Volatile.Write(ref _lastScriptError, ex.Message);
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                }
                CoreLogger.Warning($"Overworld script prewarm failed for '{entryKey}': {ex.Message}");
            }
            finally
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                    if (ReferenceEquals(_prewarmCts, cts))
                        _prewarmCts = null;
                }
                DisposeTokenSourceSafely(cts);
            }
        });
        Volatile.Write(ref _prewarmTask, prewarmTask);
    }

    private DutyManifestEntry? FindManifestEntry(string dutyKey)
    {
        var entries = _catalog.Manifest?.Entries;
        if (entries is null)
            return null;

        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                return entries[i];
        }

        return null;
    }

    private ContentPackResolver? GetContentPackResolver()
    {
        if (_contentPackResolverInitialized)
            return _contentPackResolver;

        _contentPackResolverInitialized = true;
        if (ContentPackLocator.TryCreate(_dutiesDirectory, _bundledDutiesDirectory, out var resolver))
            _contentPackResolver = resolver;
        return _contentPackResolver;
    }

    private static bool SameDirectory(string? left, string? right)
        => !string.IsNullOrWhiteSpace(left)
            && !string.IsNullOrWhiteSpace(right)
            && string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
                StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 包内 static 的 <c>duties/manifest</c>（<c>global/duties/manifest.json</c>）与 <c>duties/metadata</c>
    /// （<c>global/duties/metadata.json</c>）同时解析为同一包根时返回该 <c>&lt;packRoot&gt;</c>；
    /// 任一缺失、无效、不同根或文件不存在返回 null。
    /// </summary>
    private string? TryResolvePackRoot()
    {
        var resolver = GetContentPackResolver();
        if (resolver is null)
            return null;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestResolution)
            || manifestResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(manifestResolution.AbsolutePath))
            return null;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/metadata", out var metadataResolution)
            || metadataResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(metadataResolution.AbsolutePath))
            return null;

        var manifestPath = Path.GetFullPath(manifestResolution.AbsolutePath);
        var metadataPath = Path.GetFullPath(metadataResolution.AbsolutePath);
        var dutiesMetaDir = Path.GetDirectoryName(manifestPath);
        var globalDir = string.IsNullOrWhiteSpace(dutiesMetaDir) ? null : Path.GetDirectoryName(dutiesMetaDir);
        var packRoot = string.IsNullOrWhiteSpace(globalDir) ? null : Path.GetDirectoryName(globalDir);
        if (string.IsNullOrWhiteSpace(packRoot))
            return null;

        var expectedManifestPath = Path.GetFullPath(Path.Combine(packRoot, "global", "duties", "manifest.json"));
        var expectedMetadataPath = Path.GetFullPath(Path.Combine(packRoot, "global", "duties", "metadata.json"));
        if (!string.Equals(manifestPath, expectedManifestPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(metadataPath, expectedMetadataPath, StringComparison.OrdinalIgnoreCase))
            return null;
        if (!File.Exists(expectedManifestPath) || !File.Exists(expectedMetadataPath))
            return null;
        return Path.TrimEndingDirectorySeparator(packRoot);
    }

    private static string? ResolvePackRootFromCandidate(string? candidateDir)
    {
        if (string.IsNullOrWhiteSpace(candidateDir))
            return null;
        var normalized = Path.TrimEndingDirectorySeparator(Path.GetFullPath(candidateDir.Trim()));
        if (File.Exists(Path.Combine(normalized, "pack.json"))
            || File.Exists(Path.Combine(normalized, "global", "duties", "manifest.json")))
            return normalized;
        if (string.Equals(Path.GetFileName(normalized), "duties", StringComparison.OrdinalIgnoreCase)
            && Path.GetDirectoryName(normalized) is { Length: > 0 } parent)
            return Path.TrimEndingDirectorySeparator(parent);
        return normalized;
    }

    /// <summary>
    /// 读取 Pack v2 <c>global/duties/manifest.json</c> 与 <c>global/duties/metadata.json</c>：
    /// 官方包 static 根可用时以包根为基础；CustomDutiesDirectory 非空时整体替代官方根。
    /// overworld 仅作为物理可选层从 <c>global/overworld/overworld.json</c> 加载，不经内容包条目激活。
    /// </summary>
    private DutyCatalogLoadReport LoadDutyCatalog()
    {
        var customDuties = _configuration.Mechanics.CustomDutiesDirectory;
        var userPackRoot = ResolvePackRootFromCandidate(_dutiesDirectory);
        var bundledPackRoot = ResolvePackRootFromCandidate(_bundledDutiesDirectory);
        var customPackRoot = ResolvePackRootFromCandidate(customDuties);
        var packRoot = TryResolvePackRoot();
        var usePackRoot = packRoot is not null
            && (string.IsNullOrWhiteSpace(customDuties) || SameDirectory(packRoot, customPackRoot))
            && (string.IsNullOrWhiteSpace(bundledPackRoot)
                || SameDirectory(packRoot, bundledPackRoot)
                || !SameDirectory(packRoot, userPackRoot));
        if (usePackRoot)
        {
            DutyCatalogLoadReport? packReport = null;
            try
            {
                packReport = _catalog.LoadFromDirectory(packRoot!);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                CoreLogger.Warning($"Duties catalog pack root load failed: dir='{packRoot}', error='{ex.Message}'; falling back to pack directory.");
            }

            if (packReport is { IsSuccess: true })
                return packReport;
        }

        return !string.IsNullOrWhiteSpace(bundledPackRoot)
            ? _catalog.LoadFromDirectory(bundledPackRoot)
            : _catalog.LoadFromDirectory(userPackRoot!);
    }

    private void TryLoadMissingPackAssets(string dutyKey, ref DutyStrategyCatalog strategies, ref DutyWaymarksDocument? waymarks)
    {
        if (strategies.HasStrategies && waymarks is not null)
            return;
        var resolver = GetContentPackResolver();
        if (resolver is null)
            return;

        if (!strategies.HasStrategies)
        {
            foreach (var entry in resolver.GetEntriesByDutyAndRole(dutyKey, ContentPackRoles.Strategy)
                         .OrderBy(e => e.Variant, StringComparer.OrdinalIgnoreCase))
            {
                if (!resolver.TryResolve(entry.DutyKey, ContentPackRoles.Strategy, entry.Variant, sourceId: entry.SourceId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                    continue;
                try
                {
                    var document = JsonSerializer.Deserialize(File.ReadAllText(resolution.AbsolutePath), MechanicsJsonContext.Default.DutyStrategiesDocument);
                    if (document?.Strategies is { Count: > 0 })
                    {
                        var catalog = new DutyStrategyCatalog(document.Strategies);
                        if (catalog.HasStrategies)
                        {
                            strategies = catalog;
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    BoundaryDiagnostics.Record(ex);
                    // 包文件异常时保持旧载荷，不中断切换。
                }
            }
        }

        if (waymarks is null)
        {
            var entry = resolver.GetEntriesByDutyAndRole(dutyKey, ContentPackRoles.Waymark)
                .OrderBy(e => e.Variant, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (entry is not null
                && resolver.TryResolve(entry.DutyKey, ContentPackRoles.Waymark, entry.Variant, sourceId: entry.SourceId, out var resolution)
                && resolution.Kind == ContentPackResolutionKind.Pack
                && !string.IsNullOrWhiteSpace(resolution.AbsolutePath))
            {
                try
                {
                    waymarks = JsonSerializer.Deserialize(File.ReadAllText(resolution.AbsolutePath), MechanicsJsonContext.Default.DutyWaymarksDocument);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    BoundaryDiagnostics.Record(ex);
                    // 保持旧载荷。
                }
            }
        }
    }

    private void ScheduleScriptPrewarm(
        uint territoryId,
        DutyDataBundle bundle,
        string effectiveScriptDir,
        DutyStrategySelection selection,
        string? customDutiesOverride,
        string? writableDutiesDir,
        string? bundledDutiesDir,
        string? packsDirectory,
        string? cacheDirectoryOverride)
    {
        var dutyKey = bundle.DutyKey;
        if (!IsValidDutyKey(dutyKey))
        {
            CoreLogger.Warning($"Rejected invalid encounter dutyKey '{dutyKey}'.");
            return;
        }

        long generation;
        CancellationTokenSource cts;
        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        lock (_scriptSwapLock)
        {
            if (_disposed || string.Equals(_prewarmingDutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                return;

            generation = ++_prewarmGeneration;
            prevCts = _prewarmCts;
            cts = _work.Link(CancellationToken.None);
            _prewarmCts = cts;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            Volatile.Write(ref _prewarmingDutyKey, dutyKey);
            Volatile.Write(ref _prewarmingManifestTerritoryId, territoryId);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Prewarming);
            Volatile.Write(ref _lastScriptError, string.Empty);
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();

        var token = cts.Token;
        var prewarmTask = _work.Run(_ =>
        {
            try
            {
                RunScriptPrewarm(
                    territoryId,
                    bundle,
                    effectiveScriptDir,
                    selection,
                    customDutiesOverride,
                    writableDutiesDir,
                    bundledDutiesDir,
                    packsDirectory,
                    cacheDirectoryOverride,
                    generation,
                    token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
                // 切图或释放主动取消旧代次，不记错误也不污染状态。
            }
            catch (Exception ex)
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
                        Volatile.Write(ref _lastScriptError, ex.Message);
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                }
                CoreLogger.Warning($"Encounter script prewarm failed for '{dutyKey}': {ex.Message}");
            }
            finally
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _prewarmingDutyKey, null);
                        Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
                    }
                    if (ReferenceEquals(_prewarmCts, cts))
                        _prewarmCts = null;
                }
                DisposeTokenSourceSafely(cts);
            }
        });
        Volatile.Write(ref _prewarmTask, prewarmTask);
    }

    private void RunCatalogAndTerritoryPrewarm(
        uint territoryId,
        string? customDutiesOverride,
        string? bundledDir,
        string? userDir,
        string? packsDir,
        string? cacheOverride,
        long generation,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var hasBundled = !string.IsNullOrWhiteSpace(bundledDir)
            && (Directory.Exists(bundledDir)
                || (ResolvePackRootFromCandidate(bundledDir) is { } bundledRoot && Directory.Exists(bundledRoot)));
        var hasUser = !string.IsNullOrWhiteSpace(userDir)
            && (Directory.Exists(userDir)
                || (ResolvePackRootFromCandidate(userDir) is { } userRoot && Directory.Exists(userRoot)));
        if (!hasBundled && !hasUser)
            return;

        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        var stagedCatalog = new DutyDataCatalog();
        var packResolver = TryCreateContentPackResolverStatic(userDir, bundledDir);
        var report = LoadDutyCatalogInto(stagedCatalog, customDutiesOverride, userDir, bundledDir, packResolver);
        var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
        var (mobRules, trapOids) = LoadDeepDungeonRulesSnapshot(customDutiesOverride, userDir, bundledDir, packResolver);

        cancellationToken.ThrowIfCancellationRequested();

        lock (_scriptSwapLock)
        {
            if (_disposed || _prewarmGeneration != generation)
                return;
            _pendingCatalogCommit = new PendingCatalogCommit(stagedCatalog, bundledDir, userDir, report, elapsedMs, mobRules, trapOids);
        }
        PostDrainToFrameworkThread();

        if (!stagedCatalog.TryGetByTerritoryId(territoryId, out var bundle))
        {
            PublishPrewarmCommit(
                new PendingPrewarmCommit(
                    generation,
                    territoryId,
                    string.Empty,
                    Loaded: null,
                    Strategies: null,
                    Waymarks: null,
                    StrategyRuntime: null,
                    DefaultArenaSpec: null,
                    CompileLog: null,
                    FinalState: EncounterScriptState.None,
                    ErrorSummary: string.Empty,
                    HasScriptCommit: false));
            return;
        }

        ArenaBoundsSpec? defaultArenaSpec = null;
        if (bundle.Metadata.DefaultArena is { } arenaDto)
        {
            var spec = arenaDto.ToSpec();
            defaultArenaSpec = spec.Shape == ArenaShape.Unbounded ? null : spec;
        }

        var manifestEntry = FindManifestEntryIn(stagedCatalog, bundle.DutyKey);
        if (manifestEntry is { HasCustomScript: true })
        {
            RunScriptPrewarm(
                territoryId,
                bundle,
                manifestEntry.GetEffectiveScriptDirectory(),
                new DutyStrategySelection(),
                customDutiesOverride,
                userDir,
                bundledDir,
                packsDir,
                cacheOverride,
                generation,
                cancellationToken,
                defaultArenaSpec);
        }
        else
        {
            // 不在后台线程触碰共享 DutyDataBundle 可变状态；改为纯静态解析并在主线程提交阶段回填。
            var bundleStrategies = DutyDataBundle.LoadStrategiesFromFile(bundle.DutyKey, bundle.StrategiesPath);
            var bundleWaymarks = DutyDataBundle.LoadWaymarksFromFile(bundle.DutyKey, bundle.WaymarksPath);
            var strategies = bundleStrategies;
            var waymarks = bundleWaymarks;
            TryLoadMissingPackAssetsStatic(packResolver, bundle.DutyKey, ref strategies, ref waymarks);
            var runtime = strategies.CreateRuntime(new DutyStrategySelection(), waymarks);
            PublishPrewarmCommit(
                new PendingPrewarmCommit(
                    generation,
                    territoryId,
                    bundle.DutyKey,
                    Loaded: null,
                    Strategies: strategies,
                    Waymarks: waymarks,
                    StrategyRuntime: runtime,
                    DefaultArenaSpec: defaultArenaSpec,
                    CompileLog: null,
                    FinalState: EncounterScriptState.None,
                    ErrorSummary: string.Empty,
                    HasScriptCommit: false,
                    BundleStrategies: bundleStrategies,
                    BundleWaymarks: bundleWaymarks));
        }
    }

    private void RunScriptPrewarm(
        uint territoryId,
        DutyDataBundle bundle,
        string effectiveScriptDir,
        DutyStrategySelection selection,
        string? customDutiesOverride,
        string? writableDutiesDir,
        string? bundledDutiesDir,
        string? packsDirectory,
        string? cacheDirectoryOverride,
        long generation,
        CancellationToken cancellationToken,
        ArenaBoundsSpec? defaultArenaSpec = null)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var dutyKey = bundle.DutyKey;
        var packResolver = TryCreateContentPackResolverStatic(writableDutiesDir, bundledDutiesDir);

        // 不在后台线程调用 bundle.EnsureAssetsLoaded()，避免与主线程/旧代次产生跨线程写入竞态。
        var bundleStrategies = DutyDataBundle.LoadStrategiesFromFile(dutyKey, bundle.StrategiesPath);
        var bundleWaymarks = DutyDataBundle.LoadWaymarksFromFile(dutyKey, bundle.WaymarksPath);
        var strategies = bundleStrategies;
        var waymarks = bundleWaymarks;
        TryLoadMissingPackAssetsStatic(packResolver, dutyKey, ref strategies, ref waymarks);
        var strategyRuntime = strategies.CreateRuntime(selection, waymarks);

        cancellationToken.ThrowIfCancellationRequested();

        var scriptPaths = ResolveScriptPathsForDuty(
            dutyKey,
            effectiveScriptDir,
            customDutiesOverride,
            writableDutiesDir,
            bundledDutiesDir,
            packResolver,
            _contentPackRuntime);
        if (scriptPaths.Length == 0)
        {
            var writablePackRoot = ResolvePackRootFromCandidate(writableDutiesDir);
            var bundledPackRoot = ResolvePackRootFromCandidate(bundledDutiesDir);
            var missingMsg = $"Encounter script files missing for dutyKey='{dutyKey}' (TerritoryId={territoryId}, scriptDir='{effectiveScriptDir}', packDir='{writablePackRoot ?? bundledPackRoot ?? "-"}').";
            CoreLogger.Warning(missingMsg);
            PublishPrewarmCommit(
                new PendingPrewarmCommit(
                    generation,
                    territoryId,
                    dutyKey,
                    Loaded: null,
                    Strategies: strategies,
                    Waymarks: waymarks,
                    StrategyRuntime: strategyRuntime,
                    DefaultArenaSpec: defaultArenaSpec,
                    CompileLog: null,
                    FinalState: EncounterScriptState.Failed,
                    ErrorSummary: missingMsg,
                    HasScriptCommit: false,
                    BundleStrategies: bundleStrategies,
                    BundleWaymarks: bundleWaymarks));
            return;
        }

        var cacheDir = ResolveEncounterScriptCacheDirectory(cacheDirectoryOverride, packsDirectory, writableDutiesDir);
        EncounterScriptLoadResult? loaded = null;
        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        try
        {
            lock (_compileLock)
            {
                cancellationToken.ThrowIfCancellationRequested();
                lock (_scriptSwapLock)
                {
                    if (_disposed || _prewarmGeneration != generation)
                        return;
                }

                loaded = _scriptCompiler.CompileFromFilesCancellable(scriptPaths, cacheDir, cancellationToken);
            }

            cancellationToken.ThrowIfCancellationRequested();

            var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
            if (loaded.Succeeded && loaded.Script is not null)
            {
                loaded.Script.AttachStrategyCatalog(strategies, waymarks);
                loaded.Script.ApplyStrategy(selection);
            }

            PendingPrewarmCommit commit;
            if (loaded.Succeeded && loaded.Script is not null)
            {
                commit = new PendingPrewarmCommit(
                    generation,
                    territoryId,
                    dutyKey,
                    Loaded: loaded,
                    Strategies: strategies,
                    Waymarks: waymarks,
                    StrategyRuntime: strategyRuntime,
                    DefaultArenaSpec: defaultArenaSpec,
                    CompileLog: new PendingCompileLog(dutyKey, true, elapsedMs, 0, null),
                    FinalState: EncounterScriptState.Loaded,
                    ErrorSummary: string.Empty,
                    HasScriptCommit: true,
                    BundleStrategies: bundleStrategies,
                    BundleWaymarks: bundleWaymarks);
                loaded = null;
            }
            else
            {
                var state = loaded.FromNegativeCache ? EncounterScriptState.NegativeCached : EncounterScriptState.Failed;
                var errorSummary = loaded.ErrorSummary ?? string.Empty;
                loaded.Dispose();
                loaded = null;
                commit = new PendingPrewarmCommit(
                    generation,
                    territoryId,
                    dutyKey,
                    Loaded: null,
                    Strategies: strategies,
                    Waymarks: waymarks,
                    StrategyRuntime: strategyRuntime,
                    DefaultArenaSpec: defaultArenaSpec,
                    CompileLog: new PendingCompileLog(dutyKey, false, elapsedMs, 1, errorSummary),
                    FinalState: state,
                    ErrorSummary: errorSummary,
                    HasScriptCommit: true,
                    BundleStrategies: bundleStrategies,
                    BundleWaymarks: bundleWaymarks);
            }

            PublishPrewarmCommit(commit);
        }
        catch
        {
            loaded?.Dispose();
            throw;
        }
    }

    private void PublishPrewarmCommit(PendingPrewarmCommit commit)
    {
        var discardLoaded = false;
        EncounterScriptLoadResult? prevDirect = null;
        PendingPrewarmCommit? prevPending = null;
        var hasDispatcher = _frameworkDispatcher is not null;

        lock (_scriptSwapLock)
        {
            if (_disposed || _prewarmGeneration != commit.Generation)
            {
                discardLoaded = true;
            }
            else if (hasDispatcher)
            {
                prevPending = _pendingPrewarmCommit;
                _pendingPrewarmCommit = commit;
            }
            else
            {
                // 无 FrameworkDispatcher 的离线/单测环境保留代次锁原子切换，避免轮询 IsCustomScriptActive 依赖帧派发。
                if (commit.HasScriptCommit && commit.Loaded is not null)
                {
                    prevDirect = Interlocked.Exchange(ref _activeScriptResult, commit.Loaded);
                    Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Loaded);
                    Volatile.Write(ref _lastScriptError, string.Empty);
                }
                else
                {
                    Volatile.Write(ref _lastScriptState, (int)commit.FinalState);
                    Volatile.Write(ref _lastScriptError, commit.ErrorSummary);
                }
                if (commit.CompileLog is not null)
                    Interlocked.Exchange(ref _pendingCompileLog, commit.CompileLog);
                prevPending = _pendingPrewarmCommit;
                _pendingPrewarmCommit = commit with { Loaded = null, CompileLog = null };
            }
        }

        if (discardLoaded)
            commit.Loaded?.Dispose();
        prevPending?.Loaded?.Dispose();
        prevDirect?.Dispose();

        if (!discardLoaded && hasDispatcher)
            PostDrainToFrameworkThread();
    }

    private void PostDrainToFrameworkThread()
    {
        var dispatcher = _frameworkDispatcher;
        if (dispatcher is null || _disposed)
            return;

        try
        {
            dispatcher.Post(DrainPendingPrewarmCommits);
        }
        catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
        {
            // 框架线程未标记或正在关闭；下一次 EvaluateFrame / ReleaseAll 将安全回收或提交。
        }
    }

    /// <summary>在框架线程原子应用后台预热产出的目录、策略与自定义脚本，并安全卸载被替换的旧 ALC。</summary>
    internal void DrainPendingPrewarmCommits()
    {
        PendingCatalogCommit? catalogCommit;
        PendingPrewarmCommit? scriptCommit;
        EncounterScriptLoadResult? prevScript = null;
        var discardScript = false;
        var clearedPendingScript = false;

        lock (_scriptSwapLock)
        {
            if (_pendingScriptClear)
            {
                _pendingScriptClear = false;
                clearedPendingScript = true;
                prevScript = Interlocked.Exchange(ref _activeScriptResult, null);
                var droppedCommit = _pendingPrewarmCommit;
                _pendingPrewarmCommit = null;
                _pendingCatalogCommit = null;
                Volatile.Write(ref _catalogPrewarmInFlight, 0);
                if (droppedCommit?.Loaded is not null)
                    droppedCommit.Loaded.Dispose();
                Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
                Volatile.Write(ref _lastScriptError, string.Empty);
                catalogCommit = null;
                scriptCommit = null;
            }
            else
            {
                catalogCommit = _pendingCatalogCommit;
                _pendingCatalogCommit = null;
                scriptCommit = _pendingPrewarmCommit;
                _pendingPrewarmCommit = null;
            }

            if (scriptCommit is not null)
            {
                if (_disposed || scriptCommit.Generation != _prewarmGeneration)
                {
                    discardScript = true;
                }
                else if (scriptCommit.HasScriptCommit)
                {
                    if (scriptCommit.Loaded is not null)
                    {
                        prevScript = Interlocked.Exchange(ref _activeScriptResult, scriptCommit.Loaded);
                        Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Loaded);
                        Volatile.Write(ref _lastScriptError, string.Empty);
                    }
                    else if (scriptCommit.FinalState != EncounterScriptState.Loaded)
                    {
                        Volatile.Write(ref _lastScriptState, (int)scriptCommit.FinalState);
                        Volatile.Write(ref _lastScriptError, scriptCommit.ErrorSummary);
                    }
                    if (scriptCommit.CompileLog is not null)
                        Interlocked.Exchange(ref _pendingCompileLog, scriptCommit.CompileLog);
                }
                else if (scriptCommit.FinalState != EncounterScriptState.None)
                {
                    Volatile.Write(ref _lastScriptState, (int)scriptCommit.FinalState);
                    Volatile.Write(ref _lastScriptError, scriptCommit.ErrorSummary);
                }
            }
        }

        if (clearedPendingScript)
            ResetActiveDutyStateForReload();

        if (catalogCommit is not null && !_disposed && !_catalogInitialized)
        {
            _catalog = catalogCommit.Catalog;
            _bundledDutiesDirectory = catalogCommit.BundledDir;
            _dutiesDirectory = catalogCommit.UserDir;
            _catalogInitialized = true;
            Volatile.Write(ref _catalogPrewarmInFlight, 0);
            // 首次冷启动目录一落地即立刻回填当前副本默认场地与 DutyKey，确保编译完成前开怪首帧即可生效场地边界。
            if (_activeTerritoryId != 0u
                && _catalog.TryGetByTerritoryId(_activeTerritoryId, out var activeBundle))
            {
                if (string.IsNullOrEmpty(_activeDutyKey))
                    _activeDutyKey = activeBundle.DutyKey;
                if (_activeDefaultArenaSpec is null
                    && activeBundle.Metadata.DefaultArena is { } activeArenaDto)
                {
                    var spec = activeArenaDto.ToSpec();
                    if (spec.Shape != ArenaShape.Unbounded)
                        _activeDefaultArenaSpec = spec;
                }
            }
            _deepDungeonMechanics.LoadMobRules(catalogCommit.MobRules);
            _deepDungeonMechanics.LoadRevealedTrapOids(catalogCommit.TrapOids);
            CombatLog.TrustLoad(
                "declarative_catalog",
                0u,
                catalogCommit.Report.IsSuccess,
                catalogCommit.ElapsedMs,
                kind: "catalog",
                error: catalogCommit.Report.IsSuccess ? null : $"{catalogCommit.Report.Errors.Count} errors",
                src: nameof(EncounterHost));
            if (catalogCommit.Report.IsSuccess)
                CoreLogger.Info($"Duties catalog loaded: count={catalogCommit.Report.LoadedDutyCount}, dir='{_dutiesDirectory ?? _bundledDutiesDirectory}', bundled='{_bundledDutiesDirectory ?? "-"}'.");
            else
                CoreLogger.Warning($"Duties catalog loaded with {catalogCommit.Report.Errors.Count} issue(s) (count={catalogCommit.Report.LoadedDutyCount}) from {_dutiesDirectory ?? _bundledDutiesDirectory}.");
        }

        if (discardScript)
        {
            scriptCommit?.Loaded?.Dispose();
            return;
        }

        prevScript?.Dispose();

        if (scriptCommit is not null && !_disposed)
        {
            if (!string.IsNullOrEmpty(scriptCommit.DutyKey))
            {
                _activeDutyKey = scriptCommit.DutyKey;
                _lastLoggedMissTerritoryId = 0u;
                // 主线程安全回填 DutyDataBundle 的预解析攻略与标点，避免任何后台写共享对象。
                if ((scriptCommit.BundleStrategies is not null || scriptCommit.BundleWaymarks is not null)
                    && _catalog.TryGetByDutyKey(scriptCommit.DutyKey, out var liveBundle))
                {
                    liveBundle.ApplyPreloadedAssets(scriptCommit.BundleStrategies, scriptCommit.BundleWaymarks);
                }
            }
            if (scriptCommit.DefaultArenaSpec is { } arenaSpec)
                _activeDefaultArenaSpec = arenaSpec;
            if (scriptCommit.Strategies is { } strategies)
                _activeStrategies = strategies;
            if (scriptCommit.Waymarks is not null)
                _activeWaymarks = scriptCommit.Waymarks;

            var effectiveSelection = _configuration.Mechanics.GetEffectiveSelection(_activeDutyKey);
            _activeStrategyId = effectiveSelection.StrategyId;
            _activeStrategyRuntime = _activeStrategies.CreateRuntime(effectiveSelection, _activeWaymarks);
            _activeScriptResult?.Script?.AttachStrategyCatalog(_activeStrategies, _activeWaymarks);
            _activeScriptResult?.Script?.ApplyStrategy(effectiveSelection);
            FlushPendingCompileLog();
        }
    }

    private static string[] ResolveScriptPathsForDuty(
        string dutyKey,
        string effectiveScriptDir,
        string? customDutiesOverride,
        string? writableDutiesDir,
        string? bundledDutiesDir,
        ContentPackResolver? contentPackResolver,
        IContentPackRuntime? contentPackRuntime = null)
    {
        string[] scriptPaths = [];
        var hasUserOverride = !string.IsNullOrWhiteSpace(customDutiesOverride);
        var writablePackRoot = ResolvePackRootFromCandidate(writableDutiesDir);
        var bundledPackRoot = ResolvePackRootFromCandidate(bundledDutiesDir);
        var defaultScriptDirectory = string.Equals(
            (effectiveScriptDir ?? string.Empty).Replace('\\', '/').TrimEnd('/'),
            $"duties/{dutyKey}/scripts",
            StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(effectiveScriptDir);
        if (hasUserOverride && !string.IsNullOrWhiteSpace(writablePackRoot))
            scriptPaths = ResolveScriptFiles(writablePackRoot, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0
            && !hasUserOverride
            && defaultScriptDirectory
            && contentPackRuntime is not null
            && contentPackRuntime.TryResolve(dutyKey, ContentPackRoles.EncounterScript, "main", sourceId: null, out var runtimeEntry, out _)
            && runtimeEntry is not null
            && runtimeEntry.EntryFiles.Length > 0)
        {
            scriptPaths = runtimeEntry.EntryFiles;
        }
        if (scriptPaths.Length == 0
            && !hasUserOverride
            && contentPackRuntime is null
            && defaultScriptDirectory
            && contentPackResolver is not null
            && contentPackResolver.TryResolve(dutyKey, ContentPackRoles.EncounterScript, "main", out var packResolution)
            && packResolution.Kind == ContentPackResolutionKind.Pack
            && packResolution.Entry is { } packEntry
            && contentPackResolver.TryResolveEntryFiles(packEntry, out var packFiles))
        {
            scriptPaths = packFiles.ToArray();
        }

        // B6 安全门禁：未显式配置 CustomDutiesDirectory 时，严禁自动扫描加载 Packs/local/duties/scripts/ 下未授权 C# 脚本。
        if (scriptPaths.Length == 0
            && !hasUserOverride
            && contentPackRuntime is null
            && !string.IsNullOrWhiteSpace(bundledPackRoot))
        {
            scriptPaths = ResolveScriptFiles(bundledPackRoot, dutyKey, effectiveScriptDir);
        }
        return scriptPaths;
    }

    private static string ResolveEncounterScriptCacheDirectory(
        string? cacheDirectoryOverride,
        string? packsDirectory,
        string? writableDutiesDir)
    {
        if (!string.IsNullOrWhiteSpace(cacheDirectoryOverride))
            return cacheDirectoryOverride;
        if (!string.IsNullOrWhiteSpace(packsDirectory))
            return Path.Combine(packsDirectory, ".cache", "encounter-scripts");

        var writableIsPackRoot = !string.IsNullOrWhiteSpace(writableDutiesDir)
            && (File.Exists(Path.Combine(writableDutiesDir, "pack.json"))
                || (ResolvePackRootFromCandidate(writableDutiesDir) is { } candidatePack
                    && File.Exists(Path.Combine(candidatePack, "pack.json"))));
        if (!string.IsNullOrWhiteSpace(writableDutiesDir) && !writableIsPackRoot)
            return Path.Combine(writableDutiesDir, ".cache");
        return Path.Combine(Path.GetTempPath(), "AEAssist4", "encounter-script-cache");
    }

    private static DutyManifestEntry? FindManifestEntryIn(DutyDataCatalog catalog, string dutyKey)
    {
        var entries = catalog.Manifest?.Entries;
        if (entries is null)
            return null;

        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                return entries[i];
        }

        return null;
    }

    private static ContentPackResolver? TryCreateContentPackResolverStatic(string? primaryDir, string? secondaryDir)
        => ContentPackLocator.TryCreate(primaryDir, secondaryDir, out var resolver) ? resolver : null;

    private static string? TryResolvePackRootStatic(ContentPackResolver? resolver)
    {
        if (resolver is null)
            return null;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestResolution)
            || manifestResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(manifestResolution.AbsolutePath))
            return null;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/metadata", out var metadataResolution)
            || metadataResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(metadataResolution.AbsolutePath))
            return null;

        var manifestPath = Path.GetFullPath(manifestResolution.AbsolutePath);
        var metadataPath = Path.GetFullPath(metadataResolution.AbsolutePath);
        var dutiesMetaDir = Path.GetDirectoryName(manifestPath);
        var globalDir = string.IsNullOrWhiteSpace(dutiesMetaDir) ? null : Path.GetDirectoryName(dutiesMetaDir);
        var packRoot = string.IsNullOrWhiteSpace(globalDir) ? null : Path.GetDirectoryName(globalDir);
        if (string.IsNullOrWhiteSpace(packRoot))
            return null;

        var expectedManifestPath = Path.GetFullPath(Path.Combine(packRoot, "global", "duties", "manifest.json"));
        var expectedMetadataPath = Path.GetFullPath(Path.Combine(packRoot, "global", "duties", "metadata.json"));
        if (!string.Equals(manifestPath, expectedManifestPath, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(metadataPath, expectedMetadataPath, StringComparison.OrdinalIgnoreCase))
            return null;
        if (!File.Exists(expectedManifestPath) || !File.Exists(expectedMetadataPath))
            return null;
        return Path.TrimEndingDirectorySeparator(packRoot);
    }

    private static DutyCatalogLoadReport LoadDutyCatalogInto(
        DutyDataCatalog targetCatalog,
        string? customDuties,
        string? userDutiesDir,
        string? bundledDutiesDir,
        ContentPackResolver? packResolver)
    {
        var userPackRoot = ResolvePackRootFromCandidate(userDutiesDir);
        var bundledPackRoot = ResolvePackRootFromCandidate(bundledDutiesDir);
        var customPackRoot = ResolvePackRootFromCandidate(customDuties);
        var packRoot = TryResolvePackRootStatic(packResolver);
        var usePackRoot = packRoot is not null
            && (string.IsNullOrWhiteSpace(customDuties) || SameDirectory(packRoot, customPackRoot))
            && (string.IsNullOrWhiteSpace(bundledPackRoot)
                || SameDirectory(packRoot, bundledPackRoot)
                || !SameDirectory(packRoot, userPackRoot));
        if (usePackRoot)
        {
            DutyCatalogLoadReport? packReport = null;
            try
            {
                packReport = targetCatalog.LoadFromDirectory(packRoot!);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
            {
                CoreLogger.Warning($"Duties catalog pack root load failed: dir='{packRoot}', error='{ex.Message}'; falling back to pack directory.");
            }

            if (packReport is { IsSuccess: true })
                return packReport;
        }

        return !string.IsNullOrWhiteSpace(bundledPackRoot)
            ? targetCatalog.LoadFromDirectory(bundledPackRoot)
            : targetCatalog.LoadFromDirectory(userPackRoot!);
    }

    private static void TryLoadMissingPackAssetsStatic(
        ContentPackResolver? resolver,
        string dutyKey,
        ref DutyStrategyCatalog strategies,
        ref DutyWaymarksDocument? waymarks)
    {
        if (resolver is null || (strategies.HasStrategies && waymarks is not null))
            return;

        if (!strategies.HasStrategies)
        {
            foreach (var entry in resolver.GetEntriesByDutyAndRole(dutyKey, ContentPackRoles.Strategy)
                         .OrderBy(e => e.Variant, StringComparer.OrdinalIgnoreCase))
            {
                if (!resolver.TryResolve(entry.DutyKey, ContentPackRoles.Strategy, entry.Variant, sourceId: entry.SourceId, out var resolution)
                    || resolution.Kind != ContentPackResolutionKind.Pack
                    || string.IsNullOrWhiteSpace(resolution.AbsolutePath))
                    continue;
                try
                {
                    var document = JsonSerializer.Deserialize(File.ReadAllText(resolution.AbsolutePath), MechanicsJsonContext.Default.DutyStrategiesDocument);
                    if (document?.Strategies is { Count: > 0 })
                    {
                        var catalog = new DutyStrategyCatalog(document.Strategies);
                        if (catalog.HasStrategies)
                        {
                            strategies = catalog;
                            break;
                        }
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    BoundaryDiagnostics.Record(ex);
                    // 包文件异常时保持旧载荷，不中断切换。
                }
            }
        }

        if (waymarks is null)
        {
            var entry = resolver.GetEntriesByDutyAndRole(dutyKey, ContentPackRoles.Waymark)
                .OrderBy(e => e.Variant, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (entry is not null
                && resolver.TryResolve(entry.DutyKey, ContentPackRoles.Waymark, entry.Variant, sourceId: entry.SourceId, out var resolution)
                && resolution.Kind == ContentPackResolutionKind.Pack
                && !string.IsNullOrWhiteSpace(resolution.AbsolutePath))
            {
                try
                {
                    waymarks = JsonSerializer.Deserialize(File.ReadAllText(resolution.AbsolutePath), MechanicsJsonContext.Default.DutyWaymarksDocument);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
                {
                    BoundaryDiagnostics.Record(ex);
                    // 保持旧载荷。
                }
            }
        }
    }

    private static (DeepDungeonMobRule[] MobRules, uint[] TrapOids) LoadDeepDungeonRulesSnapshot(
        string? customDutiesOverride,
        string? userDutiesDir,
        string? bundledDutiesDir,
        ContentPackResolver? contentPackResolver)
    {
        var trashPath = ResolveGlobalDeepDungeonFileStatic("trash-casts.json", "deepdungeon/trash-casts", customDutiesOverride, userDutiesDir, bundledDutiesDir, contentPackResolver);
        var trapsPath = ResolveGlobalDeepDungeonFileStatic("traps.json", "deepdungeon/traps", customDutiesOverride, userDutiesDir, bundledDutiesDir, contentPackResolver);
        return (ParseDeepDungeonMobRules(trashPath), ParseDeepDungeonTrapOids(trapsPath));
    }

    private static string? ResolveGlobalDeepDungeonFileStatic(
        string fileName,
        string contentPackVariant,
        string? customDutiesOverride,
        string? userDutiesDir,
        string? bundledDutiesDir,
        ContentPackResolver? contentPackResolver)
    {
        var hasCustomOverride = !string.IsNullOrWhiteSpace(customDutiesOverride);
        var userPackRoot = ResolvePackRootFromCandidate(userDutiesDir);
        var bundledPackRoot = ResolvePackRootFromCandidate(bundledDutiesDir);

        if (!string.IsNullOrWhiteSpace(userPackRoot))
        {
            var candidate = Path.Combine(userPackRoot, "global", "deepdungeon", fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        if (!hasCustomOverride
            && contentPackResolver is not null
            && contentPackResolver.TryResolve("@global", ContentPackRoles.Static, contentPackVariant, out var ddResolution)
            && ddResolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(ddResolution.AbsolutePath))
        {
            return ddResolution.AbsolutePath;
        }

        if (!string.IsNullOrWhiteSpace(bundledPackRoot))
        {
            var candidate = Path.Combine(bundledPackRoot, "global", "deepdungeon", fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private static DeepDungeonMobRule[] ParseDeepDungeonMobRules(string? trashPath)
    {
        if (trashPath is null)
            return [];

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(trashPath));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("casts", out var castsElem)
                && castsElem.ValueKind == JsonValueKind.Array)
            {
                var rules = new List<DeepDungeonMobRule>(castsElem.GetArrayLength());
                foreach (var item in castsElem.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.Object)
                        continue;
                    if (!item.TryGetProperty("actionId", out var idElem)
                        || idElem.ValueKind != JsonValueKind.Number
                        || !idElem.TryGetUInt32(out var actionId)
                        || actionId == 0u)
                        continue;
                    var isGaze = item.TryGetProperty("isGaze", out var g) && g.ValueKind == JsonValueKind.True;
                    var reqInt = item.TryGetProperty("requiresInterrupt", out var ri) && ri.ValueKind == JsonValueKind.True;
                    var reqStun = item.TryGetProperty("requiresStun", out var rs) && rs.ValueKind == JsonValueKind.True;
                    var isDonut = item.TryGetProperty("isDonut", out var d) && d.ValueKind == JsonValueKind.True;
                    var innerR = item.TryGetProperty("innerRadiusYalms", out var ir) && ir.ValueKind == JsonValueKind.Number && ir.TryGetSingle(out var irv) ? irv : 0f;
                    var outerR = item.TryGetProperty("outerRadiusYalms", out var or) && or.ValueKind == JsonValueKind.Number && or.TryGetSingle(out var orv) ? orv : 0f;
                    var reqLos = item.TryGetProperty("requiresLineOfSight", out var rl) && rl.ValueKind == JsonValueKind.True;
                    var isKb = item.TryGetProperty("isKnockback", out var kb) && kb.ValueKind == JsonValueKind.True;
                    var kbDist = item.TryGetProperty("knockbackDistanceYalms", out var kd) && kd.ValueKind == JsonValueKind.Number && kd.TryGetSingle(out var kdv) ? kdv : 0f;
                    rules.Add(new DeepDungeonMobRule(actionId, isGaze, reqInt, reqStun, isDonut, innerR, outerR, reqLos, isKb, kbDist));
                }
                return [.. rules];
            }
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to load deep dungeon trash casts '{trashPath}': {ex.Message}");
        }

        return [];
    }

    private static uint[] ParseDeepDungeonTrapOids(string? trapsPath)
    {
        if (trapsPath is null)
            return [];

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(trapsPath));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && doc.RootElement.TryGetProperty("revealedTrapOids", out var oidsElem)
                && oidsElem.ValueKind == JsonValueKind.Array)
            {
                var oids = new List<uint>(oidsElem.GetArrayLength());
                foreach (var item in oidsElem.EnumerateArray())
                {
                    if (item.ValueKind == JsonValueKind.Number && item.TryGetUInt32(out var oid) && oid != 0u)
                        oids.Add(oid);
                }
                return [.. oids];
            }
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to load deep dungeon trap OIDs '{trapsPath}': {ex.Message}");
        }

        return [];
    }

    private static void CancelTokenSourceSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
            return;
        try { cts.Cancel(); }
        catch (ObjectDisposedException) { }
    }

    private static void DisposeTokenSourceSafely(CancellationTokenSource? cts)
    {
        if (cts is null)
            return;
        try { cts.Dispose(); }
        catch (ObjectDisposedException) { }
    }

    private void BufferPrewarmEvent(in BufferedPrewarmEvent item)
    {
        _prewarmEventBuffer[_prewarmEventHead] = item;
        _prewarmEventHead = (_prewarmEventHead + 1) % PrewarmEventBufferCapacity;
        if (_prewarmEventCount < PrewarmEventBufferCapacity)
            _prewarmEventCount++;
    }

    private void ClearPrewarmEventBuffer()
    {
        _prewarmEventHead = 0;
        _prewarmEventCount = 0;
    }

    private void ReplayBufferedPrewarmEvents(EncounterModule module, float nowSec)
    {
        var count = _prewarmEventCount;
        if (count <= 0)
            return;

        var start = (_prewarmEventHead - count + PrewarmEventBufferCapacity) % PrewarmEventBufferCapacity;
        for (var i = 0; i < count; i++)
        {
            var item = _prewarmEventBuffer[(start + i) % PrewarmEventBufferCapacity];
            if (nowSec - item.NowSec > PrewarmReplayMaxAgeSec)
                continue;

            if (item.IsPlayActionTimelineSync)
            {
                module.DispatchActorPlayActionTimelineSync(new EncounterActor { EntityId = item.ActorObjectId }, item.TimelineId, item.NowSec);
                continue;
            }

            var bufferedEv = item.ExtendedEvent;
            DispatchExtendedEventToModule(module, in bufferedEv, item.NowSec);
        }

        ClearPrewarmEventBuffer();
    }

    private static bool DispatchExtendedEventToModule(EncounterModule module, in ExtendedCombatEvent ev, float nowSec)
    {
        switch (ev.Kind)
        {
            case ExtendedCombatEventKind.SystemLogMessage:
                module.DispatchSystemLogMessage(ev.ActionId != 0u ? ev.ActionId : ev.Param1, ev.Param1, ev.Param2, ev.Param3, nowSec);
                return true;
            case ExtendedCombatEventKind.TargetVfx:
                module.DispatchEventVfx(new EncounterActor { EntityId = ev.ActorObjectId }, ev.ActionId != 0u ? ev.ActionId : ev.Param1, ev.TargetObjectId, nowSec);
                return true;
            case ExtendedCombatEventKind.DirectorUpdate:
                module.DispatchDirectorUpdate(new DirectorUpdateEvent
                {
                    DirectorId = (uint)ev.ActorObjectId,
                    UpdateId = ev.ActionId != 0u ? ev.ActionId : ev.Param1,
                    Param1 = ev.Param1,
                    Param2 = ev.Param2,
                    Param3 = ev.Param3,
                    Param4 = ev.Param4,
                    ObservedAtSec = nowSec
                });
                return true;
            default:
                return false;
        }
    }

    private void FlushPendingCompileLog()
    {
        var pending = Interlocked.Exchange(ref _pendingCompileLog, null);
        if (pending is null)
            return;

        CombatLog.TrustCompile(
            pending.DutyKey,
            pending.Succeeded,
            pending.ElapsedMs,
            pending.DiagnosticCount,
            pending.Error,
            src: nameof(EncounterHost));
    }

    private void DisposeActiveScript()
    {
        _hunt = null;
        EncounterScriptLoadResult? prev;
        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        lock (_scriptSwapLock)
        {
            _prewarmGeneration++;
            prevCts = _prewarmCts;
            _prewarmCts = null;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            Volatile.Write(ref _prewarmingDutyKey, null);
            Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
            Volatile.Write(ref _prewarmTask, null);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
            _pendingScriptClear = false;
            prev = Interlocked.Exchange(ref _activeScriptResult, null);
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();
        prev?.Dispose();
    }

    private void ResetActiveDutyStateForReload()
    {
        ClearPrewarmEventBuffer();
        _prewarmedSessionUnbound = false;
        ClearActiveOverworldState();
        _activeTerritoryId = 0u;
        _lastLoggedMissTerritoryId = 0u;
        _activeDutyKey = null;
        _hunt = null;
        _activeStrategyId = string.Empty;
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
    }

    private void OnContentPackSnapshotChanged(ContentPackRuntimeSnapshot snapshot, ContentPackChangeReason reason)
    {
        if (_disposed)
            return;

        ContentPackLocator.InvalidateCache();
        _contentPackResolver = null;
        _contentPackResolverInitialized = false;
        _catalogInitialized = false;

        CancellationTokenSource? prevCts;
        PendingPrewarmCommit? staleCommit;
        bool inEvaluateFrame;
        lock (_scriptSwapLock)
        {
            _failedOverworldKeys.Clear();
            Volatile.Write(ref _failedOverworldCount, 0);
            _prewarmGeneration++;
            prevCts = _prewarmCts;
            _prewarmCts = null;
            staleCommit = _pendingPrewarmCommit;
            _pendingPrewarmCommit = null;
            _pendingCatalogCommit = null;
            Volatile.Write(ref _catalogPrewarmInFlight, 0);
            Volatile.Write(ref _prewarmingDutyKey, null);
            Volatile.Write(ref _prewarmingManifestTerritoryId, 0u);
            Volatile.Write(ref _prewarmTask, null);
            inEvaluateFrame = _inEvaluateFrame;
            if (inEvaluateFrame)
                _pendingScriptClear = true;
        }

        CancelTokenSourceSafely(prevCts);
        staleCommit?.Loaded?.Dispose();
        if (!inEvaluateFrame)
        {
            ResetActiveDutyStateForReload();
            DisposeActiveScript();
        }
    }

    private static bool IsValidDutyKey(string dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;

        for (var i = 0; i < dutyKey.Length; i++)
        {
            var c = dutyKey[i];
            var ok = (c >= 'A' && c <= 'Z')
                || (c >= 'a' && c <= 'z')
                || (c >= '0' && c <= '9')
                || c is '_' or '-';
            if (!ok)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Resolves custom encounter script files for <paramref name="dutyKey"/> under a Pack v2 pack root:
    /// enumerates all <c>*.cs</c> files under <paramref name="effectiveScriptDir"/> (default <c>duties/&lt;dutyKey&gt;/scripts</c>,
    /// excluding <c>.cache/</c>, sorted by filename Ordinal).
    /// </summary>
    internal static string[] ResolveScriptFiles(string packOrDutiesDir, string dutyKey, string? effectiveScriptDir = null)
    {
        if (string.IsNullOrWhiteSpace(packOrDutiesDir) || !IsValidDutyKey(dutyKey))
            return [];

        var relDir = !string.IsNullOrWhiteSpace(effectiveScriptDir)
            ? effectiveScriptDir.Trim()
            : Path.Combine("duties", dutyKey, "scripts");
        var effectiveRoot = ResolvePackRootFromCandidate(packOrDutiesDir) ?? packOrDutiesDir;
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(effectiveRoot));
        var scriptDir = Path.GetFullPath(Path.Combine(rootFull, relDir));
        if (!scriptDir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(scriptDir, rootFull, StringComparison.OrdinalIgnoreCase))
        {
            CoreLogger.Warning($"Rejected script directory escaping pack root: '{relDir}'.");
            return [];
        }

        if (!Directory.Exists(scriptDir))
            return [];

        try
        {
            var files = new List<string>();
            foreach (var file in Directory.EnumerateFiles(scriptDir, "*.cs", SearchOption.AllDirectories))
            {
                if (!IsInCacheDirectory(scriptDir, file))
                    files.Add(file);
            }

            if (files.Count == 0)
                return [];

            files.Sort(static (a, b) =>
            {
                var byName = StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b));
                return byName != 0 ? byName : StringComparer.Ordinal.Compare(a, b);
            });
            return [.. files];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CoreLogger.Warning($"Failed to enumerate encounter scripts under '{scriptDir}': {ex.Message}");
            return [];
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

    /// <summary>
    /// Resolves the runtime writable user Duties/ directory and optional read-only bundled Duties/ directory,
    /// honoring an optional user override first.
    /// </summary>
    internal static (string? BundledDir, string? UserDir) ResolveDutiesDirectories(RuntimePathLayout? layout, string? customOverride)
    {
        if (!string.IsNullOrWhiteSpace(customOverride))
            return (null, customOverride.Trim());

        if (layout is null)
            return (null, null);

        // 官方内容来自当前官方包的 duties/；默认不再回退加载未授权的 Packs/local/duties。
        // 显式 CustomDutiesDirectory 已在上方作为完全替代。
        return (layout.OfficialDutiesDirectory, null);
    }

    /// <summary>
    /// Optional fallback callback for ContentFinderCondition lookup (step 2 after TerritoryId).
    /// Ready for 1-line hookup to <c>DutyDataCatalog.TryGetByCfcId</c> post-merge.
    /// </summary>
    public Func<uint, DutyDataBundle?>? LookupByCfcId { get; set; }

    /// <summary>
    /// Optional fallback callback for overworld boss/fate activation by live hostile DataIds (step 3).
    /// Ready for 1-line hookup to <c>DutyDataCatalog.TryGetOverworldByDataId</c> post-merge.
    /// </summary>
    public Func<ReadOnlySpan<uint>, DutyDataBundle?>? LookupOverworldByActorDataIds { get; set; }

    /// <summary>
    /// 3-step duty bundle lookup: (1) TerritoryId, (2) optional CFC lookup, (3) optional overworld hostile DataId scan.
    /// </summary>
    internal bool TryResolveDutyBundle(
        uint territoryId,
        uint cfcId,
        ReadOnlySpan<uint> liveHostileDataIds,
        out DutyDataBundle? bundle)
    {
        if (territoryId != 0u && _catalog.TryGetByTerritoryId(territoryId, out var byTerritory))
        {
            bundle = byTerritory;
            return true;
        }

        if (cfcId != 0u && LookupByCfcId?.Invoke(cfcId) is { } byCfc)
        {
            bundle = byCfc;
            return true;
        }

        if (!liveHostileDataIds.IsEmpty && LookupOverworldByActorDataIds?.Invoke(liveHostileDataIds) is { } byOverworld)
        {
            bundle = byOverworld;
            return true;
        }

        bundle = null;
        return false;
    }

    /// <summary>将当帧实时场地标点与目标头顶标记同步写入 <see cref="EncounterWorldTracker"/>（零堆分配）。</summary>
    internal void PushLiveFrameMarkersToWorld(in CombatFrame frame)
    {
        var waymarks = frame.FieldWaymarks;
        for (var slot = 0; slot < FieldWaymarkSnapshot.MaxSlots; slot++)
        {
            if (waymarks.TryGet(slot, out var pos))
                _worldTracker.SetWaymark(slot, pos, isActive: true);
            else
                _worldTracker.ClearWaymark(slot);
        }

        var signs = frame.TargetSigns;
        for (var slot = 0; slot < TargetSignSnapshot.MaxSlots; slot++)
        {
            if (signs.TryGetTarget(slot, out var targetId))
                _worldTracker.SetTargetSign(slot, targetId);
            else
                _worldTracker.ClearTargetSign(slot);
        }
    }

    /// <summary>将底层采集到的扩展原生事件转发至活跃副本模块与感知辅助（零堆分配）。</summary>
    internal bool DispatchExtendedNativeEvent(in ExtendedCombatEvent ev, float nowSec, out bool signalsWipe)
    {
        signalsWipe = false;
        var mappedKind = ev.Kind switch
        {
            ExtendedCombatEventKind.SystemLogMessage => EncounterPerceptionPipeline.ExtendedNativeEventKind.SystemLogMessage,
            ExtendedCombatEventKind.TargetVfx => EncounterPerceptionPipeline.ExtendedNativeEventKind.TargetVfx,
            ExtendedCombatEventKind.ActionRejected => EncounterPerceptionPipeline.ExtendedNativeEventKind.ActionRejected,
            ExtendedCombatEventKind.EffectResult => EncounterPerceptionPipeline.ExtendedNativeEventKind.EffectResult,
            ExtendedCombatEventKind.DirectorUpdate => EncounterPerceptionPipeline.ExtendedNativeEventKind.DirectorUpdate,
            _ => (EncounterPerceptionPipeline.ExtendedNativeEventKind?)null
        };
        if (mappedKind is { } kind)
        {
            EncounterPerceptionPipeline.ForwardExtendedNativeEvent(
                kind, ev.Param1, ev.Param2, ev.Param3, ev.Param4, out signalsWipe);
        }

        if (_lastActiveModule is not { } module)
        {
            if (ShouldBufferPrewarmEvent())
                BufferPrewarmEvent(new BufferedPrewarmEvent(IsPlayActionTimelineSync: false, ev, 0UL, 0, nowSec));
            return signalsWipe;
        }

        return DispatchExtendedEventToModule(module, in ev, nowSec) || signalsWipe;
    }

    /// <summary>直接派发同步动作时间轴事件至活跃副本模块。</summary>
    internal void DispatchActorPlayActionTimelineSync(ulong actorObjectId, ushort timelineId, float nowSec)
    {
        EncounterPerceptionPipeline.ForwardExtendedNativeEvent(
            EncounterPerceptionPipeline.ExtendedNativeEventKind.PlayActionTimelineSync,
            timelineId,
            0u,
            0u,
            0u,
            out _);
        if (_lastActiveModule is { } module)
        {
            module.DispatchActorPlayActionTimelineSync(new EncounterActor { EntityId = actorObjectId }, timelineId, nowSec);
            return;
        }

        if (ShouldBufferPrewarmEvent())
            BufferPrewarmEvent(new BufferedPrewarmEvent(IsPlayActionTimelineSync: true, default, actorObjectId, timelineId, nowSec));
    }

    private bool ShouldBufferPrewarmEvent()
        => Volatile.Read(ref _prewarmingDutyKey) is not null
            || Volatile.Read(ref _catalogPrewarmInFlight) != 0
            || Volatile.Read(ref _activeScriptResult) is not null
            || Volatile.Read(ref _pendingPrewarmCommit) is not null;

    private string? ResolveGlobalDeepDungeonFile(string fileName, string contentPackVariant)
    {
        var hasCustomOverride = !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);
        var userPackRoot = ResolvePackRootFromCandidate(_dutiesDirectory);
        var bundledPackRoot = ResolvePackRootFromCandidate(_bundledDutiesDirectory);

        if (!string.IsNullOrWhiteSpace(userPackRoot))
        {
            var candidate = Path.Combine(userPackRoot, "global", "deepdungeon", fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        if (!hasCustomOverride
            && GetContentPackResolver() is { } contentPackResolver
            && contentPackResolver.TryResolve("@global", ContentPackRoles.Static, contentPackVariant, out var ddResolution)
            && ddResolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(ddResolution.AbsolutePath))
        {
            return ddResolution.AbsolutePath;
        }

        if (!string.IsNullOrWhiteSpace(bundledPackRoot))
        {
            var candidate = Path.Combine(bundledPackRoot, "global", "deepdungeon", fileName);
            if (File.Exists(candidate))
                return candidate;
        }

        return null;
    }

    private void LoadDeepDungeonRulesIfPresent()
    {
        var trashPath = ResolveGlobalDeepDungeonFile("trash-casts.json", "deepdungeon/trash-casts");
        var trapsPath = ResolveGlobalDeepDungeonFile("traps.json", "deepdungeon/traps");

        if (trashPath is null && trapsPath is null)
        {
            _deepDungeonMechanics.Reset();
            return;
        }

        if (trashPath is null)
        {
            _deepDungeonMechanics.LoadMobRules(ReadOnlySpan<DeepDungeonMobRule>.Empty);
        }
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(trashPath));
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("casts", out var castsElem)
                    && castsElem.ValueKind == JsonValueKind.Array)
                {
                    var rules = new List<DeepDungeonMobRule>(castsElem.GetArrayLength());
                    foreach (var item in castsElem.EnumerateArray())
                    {
                        if (item.ValueKind != JsonValueKind.Object)
                            continue;
                        if (!item.TryGetProperty("actionId", out var idElem)
                            || idElem.ValueKind != JsonValueKind.Number
                            || !idElem.TryGetUInt32(out var actionId)
                            || actionId == 0u)
                            continue;
                        var isGaze = item.TryGetProperty("isGaze", out var g) && g.ValueKind == JsonValueKind.True;
                        var reqInt = item.TryGetProperty("requiresInterrupt", out var ri) && ri.ValueKind == JsonValueKind.True;
                        var reqStun = item.TryGetProperty("requiresStun", out var rs) && rs.ValueKind == JsonValueKind.True;
                        var isDonut = item.TryGetProperty("isDonut", out var d) && d.ValueKind == JsonValueKind.True;
                        var innerR = item.TryGetProperty("innerRadiusYalms", out var ir) && ir.ValueKind == JsonValueKind.Number && ir.TryGetSingle(out var irv) ? irv : 0f;
                        var outerR = item.TryGetProperty("outerRadiusYalms", out var or) && or.ValueKind == JsonValueKind.Number && or.TryGetSingle(out var orv) ? orv : 0f;
                        var reqLos = item.TryGetProperty("requiresLineOfSight", out var rl) && rl.ValueKind == JsonValueKind.True;
                        var isKb = item.TryGetProperty("isKnockback", out var kb) && kb.ValueKind == JsonValueKind.True;
                        var kbDist = item.TryGetProperty("knockbackDistanceYalms", out var kd) && kd.ValueKind == JsonValueKind.Number && kd.TryGetSingle(out var kdv) ? kdv : 0f;
                        rules.Add(new DeepDungeonMobRule(actionId, isGaze, reqInt, reqStun, isDonut, innerR, outerR, reqLos, isKb, kbDist));
                    }
                    _deepDungeonMechanics.LoadMobRules(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(rules));
                }
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Failed to load deep dungeon trash casts '{trashPath}': {ex.Message}");
            }
        }

        if (trapsPath is null)
        {
            _deepDungeonMechanics.LoadRevealedTrapOids(ReadOnlySpan<uint>.Empty);
        }
        else
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(trapsPath));
                if (doc.RootElement.ValueKind == JsonValueKind.Object
                    && doc.RootElement.TryGetProperty("revealedTrapOids", out var oidsElem)
                    && oidsElem.ValueKind == JsonValueKind.Array)
                {
                    var oids = new List<uint>(oidsElem.GetArrayLength());
                    foreach (var item in oidsElem.EnumerateArray())
                    {
                        if (item.ValueKind == JsonValueKind.Number && item.TryGetUInt32(out var oid) && oid != 0u)
                            oids.Add(oid);
                    }
                    _deepDungeonMechanics.LoadRevealedTrapOids(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(oids));
                }
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Failed to load deep dungeon trap OIDs '{trapsPath}': {ex.Message}");
            }
        }
    }

    /// <summary>
    /// Resolves the runtime writable Duties/ directory, honoring an optional user override first.
    /// </summary>
    internal static string? ResolveDutiesDirectory(RuntimePathLayout? layout, string? customOverride)
        => ResolveDutiesDirectories(layout, customOverride).UserDir;
}
