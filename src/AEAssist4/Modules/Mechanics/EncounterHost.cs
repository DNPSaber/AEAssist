using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Log;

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
    }

    /// <summary>Whether the JSON duty catalog has been lazily loaded.</summary>
    public bool IsCatalogLoaded => _catalogInitialized;

    /// <summary>Number of duties loaded in the catalog (0 when not yet initialized).</summary>
    public int LoadedDutyCount => _catalog.Count;

    /// <summary>Current active duty key (null if none).</summary>
    public string? ActiveDutyKey => _activeDutyKey;

    /// <summary>Whether a compiled custom C# encounter script currently owns the active duty.</summary>
    public bool HasActiveEncounterEngine => _activeScriptResult?.Script is not null;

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
        var hasScript = _activeScriptResult?.Script is not null;
        var ecsScript = _activeScriptResult?.Script as IEcsEncounterScript;
        var state = (EncounterScriptState)Volatile.Read(ref _lastScriptState);
        if (Volatile.Read(ref _prewarmingTerritoryId) != 0u && !hasScript)
            state = EncounterScriptState.Prewarming;
        else if (hasScript)
            state = EncounterScriptState.Loaded;

        return new EncounterDebugInfo(
            TerritoryId: _activeTerritoryId,
            DutyKey: _activeDutyKey ?? string.Empty,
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
        var hasBundled = !string.IsNullOrWhiteSpace(_bundledDutiesDirectory) && Directory.Exists(_bundledDutiesDirectory);
        var hasUser = !string.IsNullOrWhiteSpace(_dutiesDirectory) && Directory.Exists(_dutiesDirectory);
        if (!hasBundled && !hasUser)
        {
            CoreLogger.Warning($"Duties catalog directory not found: dir='{_dutiesDirectory ?? "-"}', bundled='{_bundledDutiesDirectory ?? "-"}'.");
            return;
        }

        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        var report = !string.IsNullOrWhiteSpace(_bundledDutiesDirectory)
            ? _catalog.LoadFromDirectories(_bundledDutiesDirectory, _dutiesDirectory)
            : _catalog.LoadFromDirectory(_dutiesDirectory!);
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
    }

    /// <summary>Reloads the duty catalog explicitly (e.g. from UI button).</summary>
    public DutyCatalogLoadReport ReloadCatalog()
    {
        (_bundledDutiesDirectory, _dutiesDirectory) = ResolveDutiesDirectories(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        _catalogInitialized = true;
        if (string.IsNullOrWhiteSpace(_dutiesDirectory) && string.IsNullOrWhiteSpace(_bundledDutiesDirectory))
            return new DutyCatalogLoadReport();

        var startUs = _computeClock?.ElapsedMicroseconds ?? 0L;
        var report = !string.IsNullOrWhiteSpace(_bundledDutiesDirectory)
            ? _catalog.LoadFromDirectories(_bundledDutiesDirectory, _dutiesDirectory)
            : _catalog.LoadFromDirectory(_dutiesDirectory!);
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
        EncounterMechanicSink sink)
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

        if (_activeScriptResult?.Script is not { } script)
        {
            if (_activeDefaultArenaSpec is { } defaultArena && defaultArena.Shape != ArenaShape.Unbounded)
                sink.SetArenaBounds(in defaultArena);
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

        var world = _worldTracker.ProcessFrame(in frame, activeModule: activeModule);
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
        _activeStrategyId = string.Empty;
        _lastActiveModule = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        _activeWaymarks = null;
        _activeStrategyRuntime = DutyStrategyRuntime.Default;
        _activeDefaultArenaSpec = null;
        _lastEncounterTimeOffsetSec = 0f;
        prev?.Dispose();
        _worldTracker.Reset();
        _runState.ResetRun();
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
        var script = _activeScriptResult?.Script;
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
        _activeStrategies = bundle.Strategies;
        _activeWaymarks = bundle.Waymarks;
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
        if (!string.IsNullOrWhiteSpace(writableDutiesDir))
            scriptPaths = ResolveScriptFiles(writableDutiesDir, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0 && !string.IsNullOrWhiteSpace(bundledDutiesDir))
            scriptPaths = ResolveScriptFiles(bundledDutiesDir, dutyKey, effectiveScriptDir);
        if (scriptPaths.Length == 0)
        {
            var missingMsg = $"Encounter script files missing for dutyKey='{dutyKey}' (TerritoryId={territoryId}, scriptDir='{effectiveScriptDir}', dutiesDir='{writableDutiesDir ?? bundledDutiesDir ?? "-"}').";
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

        // Roslyn 脚本编译缓存始终落入可写目录，绝不污染只读安装目录。
        var cacheDir = !string.IsNullOrWhiteSpace(_scriptCacheDirectoryOverride)
            ? _scriptCacheDirectoryOverride
            : !string.IsNullOrWhiteSpace(writableDutiesDir)
                ? Path.Combine(writableDutiesDir, "scripts", ".cache")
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
    /// Resolves custom encounter script files for <paramref name="dutyKey"/>:
    /// prefers all <c>*.cs</c> files under <paramref name="effectiveScriptDir"/> (default <c>scripts/&lt;dutyKey&gt;/</c>,
    /// excluding <c>.cache/</c>, sorted by filename Ordinal), and falls back to legacy single-file
    /// <c>scripts/&lt;dutyKey&gt;.cs</c> only when the directory does not exist.
    /// </summary>
    internal static string[] ResolveScriptFiles(string dutiesDir, string dutyKey, string? effectiveScriptDir = null)
    {
        if (string.IsNullOrWhiteSpace(dutiesDir) || !IsValidDutyKey(dutyKey))
            return [];

        var relDir = !string.IsNullOrWhiteSpace(effectiveScriptDir)
            ? effectiveScriptDir.Trim()
            : Path.Combine("scripts", dutyKey);
        var rootFull = Path.TrimEndingDirectorySeparator(Path.GetFullPath(dutiesDir));
        var scriptDir = Path.GetFullPath(Path.Combine(rootFull, relDir));
        if (!scriptDir.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(scriptDir, rootFull, StringComparison.OrdinalIgnoreCase))
        {
            CoreLogger.Warning($"Rejected script directory escaping Duties root: '{relDir}'.");
            return [];
        }

        if (Directory.Exists(scriptDir))
        {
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

        var legacySingleFile = Path.Combine(dutiesDir, "scripts", $"{dutyKey}.cs");
        return File.Exists(legacySingleFile) ? [legacySingleFile] : [];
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

        var userDir = !string.IsNullOrWhiteSpace(layout.DutiesDirectory)
            ? layout.DutiesDirectory
            : !string.IsNullOrWhiteSpace(layout.RuntimeRoot)
                ? RuntimePathLayout.ResolveDutiesDirectory(layout.RuntimeRoot)
                : null;
        var bundledDir = layout.BundledDutiesDirectory;
        if (!string.IsNullOrWhiteSpace(bundledDir)
            && !string.IsNullOrWhiteSpace(userDir)
            && string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledDir)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(userDir)),
                StringComparison.OrdinalIgnoreCase))
        {
            bundledDir = null;
        }

        return (bundledDir, userDir);
    }

    /// <summary>
    /// Resolves the runtime writable Duties/ directory, honoring an optional user override first.
    /// </summary>
    internal static string? ResolveDutiesDirectory(RuntimePathLayout? layout, string? customOverride)
        => ResolveDutiesDirectories(layout, customOverride).UserDir;
}
