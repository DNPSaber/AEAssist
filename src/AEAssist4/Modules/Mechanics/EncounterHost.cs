using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;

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
    "AEAS0010",
    Justification = "Optional background custom script prewarm uses Task.Run with generation serialization so Roslyn never blocks the 60fps framework thread.")]
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Script prewarm runs on a background Task.Run worker; _scriptSwapLock and _compileLock serialize ALC swap/disposal and compiler access across framework and prewarm threads.")]
public sealed class EncounterHost : IDisposable
{
    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly IComputeClock? _computeClock;
    private readonly EncounterScriptCompiler _scriptCompiler;
    private readonly EncounterRunState _runState = new();
    private readonly EncounterWorldTracker _worldTracker;
    private readonly DutyDataCatalog _catalog = new();
    private readonly DeepDungeonFloorMechanicProvider _deepDungeonMechanics = new();
    private readonly string? _scriptCacheDirectoryOverride;
    private readonly object _scriptSwapLock = new();
    private readonly object _compileLock = new();

    private bool _catalogInitialized;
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
    private uint _prewarmingTerritoryId;
    private Task? _prewarmTask;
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

    private sealed record PendingCompileLog(string DutyKey, bool Succeeded, double ElapsedMs, int DiagnosticCount, string? Error);

    /// <summary>Constructs the lazy encounter host.</summary>
    public EncounterHost(
        Configuration configuration,
        PartyPositionResolver? partyPositionResolver = null,
        RuntimePathLayout? pathLayout = null,
        IComputeClock? computeClock = null,
        string? scriptCacheDirectoryOverride = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pathLayout = pathLayout;
        _computeClock = computeClock;
        _scriptCacheDirectoryOverride = string.IsNullOrWhiteSpace(scriptCacheDirectoryOverride)
            ? null
            : scriptCacheDirectoryOverride.Trim();
        _worldTracker = new EncounterWorldTracker(partyPositionResolver);
        _scriptCompiler = new EncounterScriptCompiler(pathLayout?.CoreDirectory, computeClock);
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

    /// <summary>深层迷宫非首领楼层轻量机制提供器（按需自 <c>global/deepdungeon/</c> 懒加载）。</summary>
    public DeepDungeonFloorMechanicProvider DeepDungeonMechanics => _deepDungeonMechanics;

    /// <summary>Whether the JSON duty catalog has been lazily loaded.</summary>
    public bool IsCatalogLoaded => _catalogInitialized;

    /// <summary>Number of duties loaded in the catalog (0 when not yet initialized).</summary>
    public int LoadedDutyCount => _catalog.Count;

    /// <summary>Current active duty key (null if none).</summary>
    public string? ActiveDutyKey => _activeDutyKey ?? _hunt?.DutyKey;

    /// <summary>Whether a duty script or hunt module is active.</summary>
    public bool HasActiveEncounterEngine => _activeScriptResult?.Script is not null || _hunt is not null;

    /// <summary>Whether a compiled custom C# encounter script is currently active.</summary>
    public bool IsCustomScriptActive => _activeScriptResult?.Script is not null;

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
        if (Volatile.Read(ref _prewarmingTerritoryId) != 0u && !hasScript)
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
            PrewarmingTerritoryId: Volatile.Read(ref _prewarmingTerritoryId));
    }

    /// <summary>Ensures the JSON duty catalog is loaded from disk (called lazily only when enabled).</summary>
    public void EnsureCatalogLoaded()
    {
        if (_catalogInitialized || _disposed)
            return;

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
        _activeTerritoryId = 0u;
        _lastLoggedMissTerritoryId = 0u;
        _prewarmedSessionUnbound = false;
        DisposeActiveScript();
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

        EnsureCatalogLoaded();
        FlushPendingCompileLog();

        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        if (_prewarmedSessionUnbound)
        {
            _prewarmedSessionUnbound = false;
            if (territoryId == _activeTerritoryId)
                _lastRuntimeSessionId = runtimeSessionId;
        }
        var sessionChanged = runtimeSessionId != _lastRuntimeSessionId;
        if (territoryId != _activeTerritoryId || sessionChanged)
        {
            _lastRuntimeSessionId = runtimeSessionId;
            SwitchDuty(territoryId);
        }

        var script = _activeScriptResult?.Script;
        if (script is null && _activeDutyKey is null)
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
            if (frame.Encounter.InDeepDungeon == true && _deepDungeonMechanics.MobRuleCount > 0)
                return _deepDungeonMechanics.Emit(in frame, nowSec, sink) > 0;
            return false;
        }

        EncounterModule? activeModule = null;
        if (script is MultiBossEncounterScript multi)
            activeModule = multi.SyncActiveBoss(in frame) ?? (script as EncounterModule);
        else if (script is EncounterModule mod)
            activeModule = mod;

        if (!ReferenceEquals(activeModule, _lastActiveModule))
        {
            if (_lastActiveModule is not null)
                _worldTracker.Reset();
            _lastActiveModule = activeModule;
        }

        PushLiveFrameMarkersToWorld(in frame);
        var world = _worldTracker.ProcessFrame(in frame, activeModule: activeModule, isAntiKnockbackPlanned: isAntiKnockbackPlanned);
        var timeOffsetSec = nowSec - world.NowSec;
        _lastEncounterTimeOffsetSec = float.IsFinite(timeOffsetSec) ? timeOffsetSec : 0f;
        sink.SetEncounterTimeOffset(_lastEncounterTimeOffsetSec);
        sink.SetActiveSource(HazardSourceKind.Script);
        script.Update(in world);
        script.Emit(in world, sink);
        return true;
    }

    /// <summary>
    /// Triggers non-blocking background Roslyn prewarm for the target duty territory
    /// (e.g., when DutyFlow queues, selects, or enters a duty). Safe to call repeatedly.
    /// </summary>
    public void PrewarmTerritory(uint territoryId)
    {
        if (_disposed || territoryId == 0u)
            return;

        EnsureCatalogLoaded();
        if (territoryId == _activeTerritoryId)
            return;

        SwitchDuty(territoryId);
        _prewarmedSessionUnbound = true;
    }

    /// <summary>
    /// 离线回放预热：同步加载副本目录、切换至目标场景并等待后台自定义脚本编译完成，
    /// 确保首帧起即可激活自定义机制脚本（不影响线上 <see cref="EvaluateFrame"/> 的异步行为）。
    /// </summary>
    public bool PrewarmTerritoryForReplay(uint territoryId, TimeSpan timeout)
    {
        if (_disposed || territoryId == 0u)
            return false;

        EnsureCatalogLoaded();
        if (territoryId != _activeTerritoryId)
        {
            SwitchDuty(territoryId);
            _prewarmedSessionUnbound = true;
        }

        if (timeout > TimeSpan.Zero && Volatile.Read(ref _prewarmingTerritoryId) == territoryId)
        {
            var prewarmTask = Volatile.Read(ref _prewarmTask);
            if (prewarmTask is not null && !prewarmTask.IsCompleted)
                _ = prewarmTask.Wait(timeout);
        }

        FlushPendingCompileLog();
        return IsCustomScriptActive;
    }

    /// <summary>Resets per-run state atomically on wipe or combat end (without unloading duty assets).</summary>
    public void ResetRun() => ResetRun(preserveStage: false);

    /// <summary>重置单局状态；<paramref name="preserveStage"/> 为 true 时保留多阶段副本已完成阶段与单模块状态机阶段，同时清空全部活跃组件与 ECS 瞬态危险以对齐时钟纪元。</summary>
    public void ResetRun(bool preserveStage)
    {
        _hunt = null;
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
        _activeScriptResult?.Script?.ApplyStrategy(selection);
    }

    /// <summary>Releases all active scripts, collectible ALCs, and loaded catalog state when disabled.</summary>
    public void ReleaseAll()
    {
        EncounterScriptLoadResult? prev;
        lock (_scriptSwapLock)
        {
            _prewarmGeneration++;
            Volatile.Write(ref _prewarmingTerritoryId, 0u);
            Volatile.Write(ref _prewarmTask, null);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
            prev = Interlocked.Exchange(ref _activeScriptResult, null);
        }

        _prewarmedSessionUnbound = false;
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

        ReleaseAll();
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
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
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

        bundle.EnsureAssetsLoaded();
        _activeDutyKey = bundle.DutyKey;
        var strategies = bundle.Strategies;
        var waymarks = bundle.Waymarks;
        // 策略/标点缺省时经官方内容包索引读取（已由 package catalog 绑定的结果保持不变）。
        TryLoadMissingPackAssets(bundle.DutyKey, ref strategies, ref waymarks);
        _activeStrategies = strategies;
        _activeWaymarks = waymarks;
        var defaultArenaDto = bundle.Metadata.DefaultArena;
        if (defaultArenaDto is not null)
        {
            var spec = defaultArenaDto.ToSpec();
            _activeDefaultArenaSpec = spec.Shape == ArenaShape.Unbounded ? null : spec;
        }

        var selection = _configuration.Mechanics.GetEffectiveSelection(bundle.DutyKey);
        _activeStrategyId = selection.StrategyId;
        _activeStrategyRuntime = _activeStrategies.CreateRuntime(selection, _activeWaymarks);

        var entry = FindManifestEntry(bundle.DutyKey);
        if ((!string.IsNullOrWhiteSpace(_dutiesDirectory) || !string.IsNullOrWhiteSpace(_bundledDutiesDirectory))
            && entry is { HasCustomScript: true })
        {
            ScheduleScriptPrewarm(
                territoryId,
                bundle.DutyKey,
                entry.GetEffectiveScriptDirectory(),
                selection,
                _dutiesDirectory,
                _bundledDutiesDirectory);
        }
        else
        {
            lock (_scriptSwapLock)
            {
                _prewarmGeneration++;
                Volatile.Write(ref _prewarmingTerritoryId, 0u);
                Volatile.Write(ref _prewarmTask, null);
            }
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
        }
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
                    // 保持旧载荷。
                }
            }
        }
    }

    private void ScheduleScriptPrewarm(
        uint territoryId,
        string dutyKey,
        string effectiveScriptDir,
        DutyStrategySelection selection,
        string? writableDutiesDir,
        string? bundledDutiesDir = null)
    {
        if (!IsValidDutyKey(dutyKey))
        {
            CoreLogger.Warning($"Rejected invalid encounter dutyKey '{dutyKey}'.");
            return;
        }

        string[] scriptPaths = [];
        // 常规内置脚本组优先经官方内容包索引解析（包命中→逐文件复核哈希）；包缺失/无效/未命中回退包根物理目录。
        // 用户自定义 Duties 目录（CustomDutiesDirectory）整体替代官方根并最先读取（无旧根回退）。
        var hasUserOverride = !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);
        var writablePackRoot = ResolvePackRootFromCandidate(writableDutiesDir);
        var bundledPackRoot = ResolvePackRootFromCandidate(bundledDutiesDir);
        var defaultScriptDirectory = string.Equals(
            (effectiveScriptDir ?? string.Empty).Replace('\\', '/').TrimEnd('/'),
            $"duties/{dutyKey}/scripts",
            StringComparison.OrdinalIgnoreCase) || string.IsNullOrWhiteSpace(effectiveScriptDir);
        if (hasUserOverride && !string.IsNullOrWhiteSpace(writablePackRoot))
            scriptPaths = ResolveScriptFiles(writablePackRoot, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0
            && defaultScriptDirectory
            && GetContentPackResolver() is { } contentPackResolver
            && contentPackResolver.TryResolve(dutyKey, ContentPackRoles.EncounterScript, "main", out var packResolution)
            && packResolution.Kind == ContentPackResolutionKind.Pack
            && packResolution.Entry is { } packEntry
            && contentPackResolver.TryResolveEntryFiles(packEntry, out var packFiles))
        {
            scriptPaths = packFiles.ToArray();
        }

        if (scriptPaths.Length == 0 && !string.IsNullOrWhiteSpace(writablePackRoot))
            scriptPaths = ResolveScriptFiles(writablePackRoot, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0 && !string.IsNullOrWhiteSpace(bundledPackRoot))
            scriptPaths = ResolveScriptFiles(bundledPackRoot, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0)
        {
            var missingMsg = $"Encounter script files missing for dutyKey='{dutyKey}' (TerritoryId={territoryId}, scriptDir='{effectiveScriptDir}', packDir='{writablePackRoot ?? bundledPackRoot ?? "-"}').";
            CoreLogger.Warning(missingMsg);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
            Volatile.Write(ref _lastScriptError, missingMsg);
            return;
        }

        long generation;
        lock (_scriptSwapLock)
        {
            if (_disposed || _prewarmingTerritoryId == territoryId)
                return;

            generation = ++_prewarmGeneration;
            Volatile.Write(ref _prewarmingTerritoryId, territoryId);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Prewarming);
        }

        // Roslyn 脚本编译缓存始终落入可写目录，绝不污染只读安装目录、局部包 duties 目录或含 pack.json 的包根。
        var writableIsPackRoot = !string.IsNullOrWhiteSpace(writableDutiesDir)
            && (File.Exists(Path.Combine(writableDutiesDir, "pack.json"))
                || (ResolvePackRootFromCandidate(writableDutiesDir) is { } candidatePack
                    && File.Exists(Path.Combine(candidatePack, "pack.json"))));
        var cacheDir = !string.IsNullOrWhiteSpace(_scriptCacheDirectoryOverride)
            ? _scriptCacheDirectoryOverride
            : !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory)
                ? Path.Combine(_pathLayout.PacksDirectory, ".cache", "encounter-scripts")
                : !string.IsNullOrWhiteSpace(writableDutiesDir) && !writableIsPackRoot
                    ? Path.Combine(writableDutiesDir, ".cache")
                    : Path.Combine(Path.GetTempPath(), "AEAssist4", "encounter-script-cache");

        var prewarmTask = Task.Run(() =>
        {
            try
            {
                RunScriptPrewarm(dutyKey, scriptPaths, cacheDir, selection, generation);
            }
            catch (Exception ex)
            {
                lock (_scriptSwapLock)
                {
                    if (_prewarmGeneration == generation)
                    {
                        Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Failed);
                        Volatile.Write(ref _lastScriptError, ex.Message);
                        Volatile.Write(ref _prewarmingTerritoryId, 0u);
                    }
                }
                CoreLogger.Warning($"Encounter script prewarm failed for '{dutyKey}': {ex.Message}");
            }
        });
        Volatile.Write(ref _prewarmTask, prewarmTask);
    }

    private void RunScriptPrewarm(
        string dutyKey,
        string[] scriptPaths,
        string cacheDir,
        DutyStrategySelection selection,
        long generation)
    {
        EncounterScriptLoadResult? loaded = null;
        EncounterScriptLoadResult? prev = null;
        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        try
        {
            lock (_compileLock)
            {
                lock (_scriptSwapLock)
                {
                    if (_disposed || _prewarmGeneration != generation)
                        return;
                }

                loaded = _scriptCompiler.CompileFromFiles(scriptPaths, cacheDir);
            }

            var elapsedMs = Math.Max(0L, (_computeClock?.ElapsedMicroseconds ?? startUs) - startUs) / 1000.0;
            if (loaded.Succeeded && loaded.Script is not null)
                loaded.Script.ApplyStrategy(selection);

            var discardLoaded = false;
            lock (_scriptSwapLock)
            {
                if (_disposed || _prewarmGeneration != generation)
                {
                    discardLoaded = true;
                }
                else if (loaded.Succeeded && loaded.Script is not null)
                {
                    prev = Interlocked.Exchange(ref _activeScriptResult, loaded);
                    loaded = null;
                    Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.Loaded);
                    Volatile.Write(ref _lastScriptError, string.Empty);
                    Interlocked.Exchange(ref _pendingCompileLog, new PendingCompileLog(dutyKey, true, elapsedMs, 0, null));
                }
                else
                {
                    var state = loaded.FromNegativeCache ? EncounterScriptState.NegativeCached : EncounterScriptState.Failed;
                    Volatile.Write(ref _lastScriptState, (int)state);
                    Volatile.Write(ref _lastScriptError, loaded.ErrorSummary ?? string.Empty);
                    Interlocked.Exchange(ref _pendingCompileLog, new PendingCompileLog(dutyKey, false, elapsedMs, 1, loaded.ErrorSummary));
                    discardLoaded = true;
                }
            }

            if (discardLoaded)
                loaded?.Dispose();
            prev?.Dispose();
            loaded = null;
        }
        catch
        {
            loaded?.Dispose();
            throw;
        }
        finally
        {
            lock (_scriptSwapLock)
            {
                if (_prewarmGeneration == generation)
                    Volatile.Write(ref _prewarmingTerritoryId, 0u);
            }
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
        lock (_scriptSwapLock)
        {
            _prewarmGeneration++;
            Volatile.Write(ref _prewarmingTerritoryId, 0u);
            Volatile.Write(ref _prewarmTask, null);
            Volatile.Write(ref _lastScriptState, (int)EncounterScriptState.None);
            Volatile.Write(ref _lastScriptError, string.Empty);
            prev = Interlocked.Exchange(ref _activeScriptResult, null);
        }

        prev?.Dispose();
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

        // 官方内容来自当前官方包的 duties/；用户本地可写层（录制、覆盖）落在 Packs/local/duties。
        // 显式 CustomDutiesDirectory 已在上方作为完全替代。
        return (layout.OfficialDutiesDirectory, layout.LocalDutiesDirectory);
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
            return signalsWipe;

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
                return signalsWipe;
        }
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
        _lastActiveModule?.DispatchActorPlayActionTimelineSync(new EncounterActor { EntityId = actorObjectId }, timelineId, nowSec);
    }

    private void LoadDeepDungeonRulesIfPresent()
    {
        string? trashPath = null;
        var hasCustomOverride = !string.IsNullOrWhiteSpace(_configuration.Mechanics.CustomDutiesDirectory);
        var userPackRoot = ResolvePackRootFromCandidate(_dutiesDirectory);
        var bundledPackRoot = ResolvePackRootFromCandidate(_bundledDutiesDirectory);

        if (!string.IsNullOrWhiteSpace(userPackRoot))
        {
            var candidate = Path.Combine(userPackRoot, "global", "deepdungeon", "trash-casts.json");
            if (File.Exists(candidate))
                trashPath = candidate;
        }

        if (trashPath is null
            && !hasCustomOverride
            && GetContentPackResolver() is { } contentPackResolver
            && contentPackResolver.TryResolve("@global", ContentPackRoles.Static, "deepdungeon/trash-casts", out var ddResolution)
            && ddResolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(ddResolution.AbsolutePath))
        {
            trashPath = ddResolution.AbsolutePath;
        }

        if (trashPath is null && !string.IsNullOrWhiteSpace(bundledPackRoot))
        {
            var candidate = Path.Combine(bundledPackRoot, "global", "deepdungeon", "trash-casts.json");
            if (File.Exists(candidate))
                trashPath = candidate;
        }

        if (trashPath is null)
        {
            _deepDungeonMechanics.Reset();
            return;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(trashPath));
            if (doc.RootElement.ValueKind != JsonValueKind.Object
                || !doc.RootElement.TryGetProperty("casts", out var castsElem)
                || castsElem.ValueKind != JsonValueKind.Array)
                return;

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
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to load deep dungeon trash casts '{trashPath}': {ex.Message}");
        }
    }

    /// <summary>
    /// Resolves the runtime writable Duties/ directory, honoring an optional user override first.
    /// </summary>
    internal static string? ResolveDutiesDirectory(RuntimePathLayout? layout, string? customOverride)
        => ResolveDutiesDirectories(layout, customOverride).UserDir;
}
