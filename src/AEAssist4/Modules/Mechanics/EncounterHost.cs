using System.Diagnostics.CodeAnalysis;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Log;

namespace AEAssist4.Mechanics;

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
public sealed class EncounterHost : IDisposable
{
    private readonly Configuration _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly IComputeClock? _computeClock;
    private readonly EncounterScriptCompiler _scriptCompiler;
    private readonly EncounterRunState _runState = new();
    private readonly EncounterWorldTracker _worldTracker;
    private readonly DutyDataCatalog _catalog = new();

    private bool _catalogInitialized;
    private string? _dutiesDirectory;
    private uint _activeTerritoryId;
    private long _lastRuntimeSessionId;
    private string? _activeDutyKey;
    private DeclarativeEncounterEngine? _activeDeclarative;
    private EncounterScriptLoadResult? _activeScriptResult;
    private DutyStrategyCatalog _activeStrategies = DutyStrategyCatalog.Empty;
    private long _prewarmGeneration;
    private uint _prewarmingTerritoryId;
    private bool _disposed;

    /// <summary>Constructs the lazy encounter host.</summary>
    public EncounterHost(
        Configuration configuration,
        PartyPositionResolver? partyPositionResolver = null,
        RuntimePathLayout? pathLayout = null,
        IComputeClock? computeClock = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pathLayout = pathLayout;
        _computeClock = computeClock;
        _worldTracker = new EncounterWorldTracker(partyPositionResolver);
        _scriptCompiler = new EncounterScriptCompiler(pathLayout?.CoreDirectory, computeClock);
    }

    /// <summary>Whether the JSON duty catalog has been lazily loaded.</summary>
    public bool IsCatalogLoaded => _catalogInitialized;

    /// <summary>Number of duties loaded in the catalog (0 when not yet initialized).</summary>
    public int LoadedDutyCount => _catalog.Count;

    /// <summary>Current active duty key (null if none).</summary>
    public string? ActiveDutyKey => _activeDutyKey;

    /// <summary>Whether a declarative engine OR custom script currently owns the active duty.</summary>
    public bool HasActiveEncounterEngine => _activeDeclarative is not null || _activeScriptResult?.Script is not null;

    /// <summary>Available strategy catalog for the currently active duty.</summary>
    public DutyStrategyCatalog ActiveStrategies => _activeStrategies;

    /// <summary>Private per-run encounter state (never shared globally).</summary>
    public EncounterRunState RunState => _runState;

    /// <summary>Ensures the JSON duty catalog is loaded from disk (called lazily only when enabled).</summary>
    public void EnsureCatalogLoaded()
    {
        if (_catalogInitialized || _disposed)
            return;

        _dutiesDirectory = ResolveDutiesDirectory(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        _catalogInitialized = true;
        if (string.IsNullOrWhiteSpace(_dutiesDirectory) || !Directory.Exists(_dutiesDirectory))
            return;

        var report = _catalog.LoadFromDirectory(_dutiesDirectory);
        if (!report.IsSuccess)
            CoreLogger.Warning($"Duties catalog loaded with {report.Errors.Count} issue(s) from {_dutiesDirectory}.");
    }

    /// <summary>Reloads the duty catalog explicitly (e.g. from UI button).</summary>
    public DutyCatalogLoadReport ReloadCatalog()
    {
        _dutiesDirectory = ResolveDutiesDirectory(_pathLayout, _configuration.Mechanics.CustomDutiesDirectory);
        _catalogInitialized = true;
        if (string.IsNullOrWhiteSpace(_dutiesDirectory))
            return new DutyCatalogLoadReport();

        var report = _catalog.LoadFromDirectory(_dutiesDirectory);
        _activeTerritoryId = 0u;
        DisposeActiveScript();
        _activeDeclarative = null;
        _activeDutyKey = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        return report;
    }

    /// <summary>
    /// Updates the active duty binding, resets atomically on zone change / RuntimeSessionId change,
    /// and executes the active declarative engine or custom script into <paramref name="sink"/>.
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

        var territoryId = frame.Encounter.TerritoryId ?? 0u;
        var sessionChanged = runtimeSessionId != _lastRuntimeSessionId;
        if (territoryId != _activeTerritoryId || sessionChanged)
        {
            _lastRuntimeSessionId = runtimeSessionId;
            SwitchDuty(territoryId);
        }

        if (_activeDeclarative is null && _activeScriptResult?.Script is null)
            return false;

        var world = _worldTracker.ProcessFrame(in frame, activeModule: null);
        if (_activeScriptResult?.Script is { } script)
        {
            script.Update(in world);
            script.Emit(in world, sink);
            return true;
        }

        if (_activeDeclarative is { } engine)
        {
            engine.ProcessFrame(in frame, in world);
            engine.Emit(in world, sink);
            return true;
        }

        return false;
    }

    /// <summary>Resets per-run state atomically on wipe or combat end (without unloading duty assets).</summary>
    public void ResetRun()
    {
        _runState.ResetRun();
        _worldTracker.Reset();
        _activeDeclarative?.ResetRun();
        _activeScriptResult?.Script?.ResetRun();
    }

    /// <summary>Re-applies the configured strategy selection to the currently active duty.</summary>
    public void ApplyCurrentStrategySelection()
    {
        var selection = _configuration.Mechanics.GetEffectiveSelection(_activeDutyKey);
        _activeDeclarative?.SetActiveStrategy(selection.StrategyId);
        _activeScriptResult?.Script?.ApplyStrategy(selection);
    }

    /// <summary>Releases all active scripts, collectible ALCs, and loaded catalog state when disabled.</summary>
    public void ReleaseAll()
    {
        Interlocked.Increment(ref _prewarmGeneration);
        _prewarmingTerritoryId = 0u;
        _activeTerritoryId = 0u;
        _activeDutyKey = null;
        _activeDeclarative = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        DisposeActiveScript();
        _worldTracker.Reset();
        _runState.ResetRun();
        _catalogInitialized = false;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;
        ReleaseAll();
    }

    private void SwitchDuty(uint territoryId)
    {
        _activeTerritoryId = territoryId;
        _activeDutyKey = null;
        _activeDeclarative = null;
        _activeStrategies = DutyStrategyCatalog.Empty;
        DisposeActiveScript();
        _worldTracker.Reset();
        _runState.ResetRun();

        if (territoryId == 0u || !_catalog.TryGetByTerritoryId(territoryId, out var bundle))
            return;

        _activeDutyKey = bundle.DutyKey;
        _activeStrategies = bundle.Strategies;

        var selection = _configuration.Mechanics.GetEffectiveSelection(bundle.DutyKey);
        if (bundle.Mechanics is not null)
        {
            _activeDeclarative = new DeclarativeEncounterEngine(bundle.Mechanics);
            _activeDeclarative.SetActiveStrategy(selection.StrategyId);
        }

        if (!string.IsNullOrWhiteSpace(_dutiesDirectory) && HasCustomScript(bundle.DutyKey))
            ScheduleScriptPrewarm(territoryId, bundle.DutyKey, _dutiesDirectory);
    }

    private bool HasCustomScript(string dutyKey)
    {
        var entries = _catalog.Manifest?.Entries;
        if (entries is null)
            return false;

        for (var i = 0; i < entries.Count; i++)
        {
            if (string.Equals(entries[i].DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                return entries[i].HasCustomScript;
        }

        return false;
    }

    private void ScheduleScriptPrewarm(uint territoryId, string dutyKey, string dutiesDir)
    {
        if (_prewarmingTerritoryId == territoryId)
            return;

        var scriptPaths = ResolveScriptFiles(dutiesDir, dutyKey);
        if (scriptPaths.Length == 0)
            return;

        var generation = Interlocked.Increment(ref _prewarmGeneration);
        _prewarmingTerritoryId = territoryId;
        var cacheDir = Path.Combine(dutiesDir, "scripts", ".cache");

        _ = Task.Run(() =>
        {
            try
            {
                RunScriptPrewarm(dutyKey, scriptPaths, cacheDir, generation);
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Encounter script prewarm failed for '{dutyKey}': {ex.Message}");
            }
        });
    }

    private void RunScriptPrewarm(string dutyKey, string[] scriptPaths, string cacheDir, long generation)
    {
        EncounterScriptLoadResult? loaded = null;
        try
        {
            loaded = _scriptCompiler.CompileFromFiles(scriptPaths, cacheDir);
            if (_disposed || Volatile.Read(ref _prewarmGeneration) != generation)
            {
                loaded.Dispose();
                return;
            }

            if (loaded.Succeeded && loaded.Script is not null)
            {
                var selection = _configuration.Mechanics.GetEffectiveSelection(dutyKey);
                loaded.Script.ApplyStrategy(selection);
                var prev = Interlocked.Exchange(ref _activeScriptResult, loaded);
                prev?.Dispose();
            }
            else
            {
                loaded.Dispose();
            }
        }
        catch
        {
            loaded?.Dispose();
            throw;
        }
        finally
        {
            if (Volatile.Read(ref _prewarmGeneration) == generation)
                _prewarmingTerritoryId = 0u;
        }
    }

    private void DisposeActiveScript()
    {
        var prev = Interlocked.Exchange(ref _activeScriptResult, null);
        prev?.Dispose();
    }

    /// <summary>
    /// Resolves custom encounter script files for <paramref name="dutyKey"/>:
    /// prefers all <c>*.cs</c> files under <c>scripts/&lt;dutyKey&gt;/</c> (excluding <c>.cache/</c>, sorted by filename Ordinal),
    /// and falls back to legacy single-file <c>scripts/&lt;dutyKey&gt;.cs</c> only when the directory does not exist.
    /// </summary>
    internal static string[] ResolveScriptFiles(string dutiesDir, string dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutiesDir) || string.IsNullOrWhiteSpace(dutyKey))
            return [];

        var scriptDir = Path.Combine(dutiesDir, "scripts", dutyKey);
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
    /// Resolves the runtime Duties/ directory by delegating to <see cref="RuntimePathLayout.ResolveDutiesDirectory"/>
    /// (single source of truth), honoring an optional user override first.
    /// </summary>
    internal static string? ResolveDutiesDirectory(RuntimePathLayout? layout, string? customOverride)
    {
        if (!string.IsNullOrWhiteSpace(customOverride))
            return customOverride.Trim();

        if (layout is null || string.IsNullOrWhiteSpace(layout.RuntimeRoot))
            return null;

        return RuntimePathLayout.ResolveDutiesDirectory(layout.RuntimeRoot);
    }
}
