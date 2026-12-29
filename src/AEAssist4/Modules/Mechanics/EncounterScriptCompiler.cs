using System.Collections.Frozen;
using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.Scripting;

namespace AEAssist4.Mechanics;

/// <summary>Result of loading or compiling an optional custom <see cref="IEncounterScript"/>.</summary>
public sealed class EncounterScriptLoadResult : IDisposable
{
    private CollectibleScriptLoadContext? _loadContext;

    /// <summary>Whether compilation and loading succeeded.</summary>
    public bool Succeeded { get; init; }

    /// <summary>Loaded encounter script instance (null on failure).</summary>
    public IEncounterScript? Script { get; private set; }

    /// <summary>Whether the result came from the in-memory negative cache.</summary>
    public bool FromNegativeCache { get; init; }

    /// <summary>Optional error summary (ASCII).</summary>
    public string ErrorSummary { get; init; } = string.Empty;

    /// <summary>Creates a successful load result owning its collectible load context.</summary>
    internal static EncounterScriptLoadResult Success(IEncounterScript script, CollectibleScriptLoadContext? loadContext) =>
        new() { Succeeded = true, Script = script, _loadContext = loadContext };

    /// <summary>Creates a failed load result.</summary>
    internal static EncounterScriptLoadResult Failure(string error, bool fromNegativeCache = false) =>
        new() { Succeeded = false, ErrorSummary = error, FromNegativeCache = fromNegativeCache };

    /// <inheritdoc />
    public void Dispose()
    {
        Script = null;
        var ctx = Interlocked.Exchange(ref _loadContext, null);
        ctx?.Unload();
    }
}

/// <summary>
/// Compiles optional custom <see cref="IEncounterScript"/> files using the unified
/// <see cref="RoslynScriptCompiler"/> with <see cref="ScriptSafetyPolicy.CreateTrustPolicy"/>
/// and strict negative caching to prevent 60fps main-thread recompile loops.
/// </summary>
public sealed class EncounterScriptCompiler
{
    private const long MaxScriptFileBytes = 1024L * 1024L;
    private static readonly FrozenDictionary<string, Assembly> SharedAssemblies = CreateSharedAssemblies();

    private readonly RoslynScriptCompiler _compiler = new();
    private readonly string? _coreAssemblyDirectory;
    private readonly Func<long>? _elapsedMicrosecondsProvider;

    private static FrozenDictionary<string, Assembly> CreateSharedAssemblies()
    {
        var mechanicsAssembly = typeof(EncounterModule).Assembly;
        var simpleName = mechanicsAssembly.GetName().Name ?? "AEAssist4.Mechanics";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = mechanicsAssembly
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Constructs the encounter script compiler.</summary>
    public EncounterScriptCompiler(string? coreAssemblyDirectory = null, IComputeClock? computeClock = null)
    {
        _coreAssemblyDirectory = coreAssemblyDirectory;
        _elapsedMicrosecondsProvider = computeClock is null ? null : () => computeClock.ElapsedMicroseconds;
    }

    /// <summary>Number of failed script fingerprints latched in the negative cache.</summary>
    public int NegativeCacheCount => _compiler.NegativeCacheCount;

    /// <summary>Clears all negative cache entries.</summary>
    public void ClearNegativeCache() => _compiler.ClearNegativeCache();

    /// <summary>
    /// Compiles and instantiates a single <see cref="IEncounterScript"/> from disk.
    /// Negative cache hits return immediately in O(1) without touching Roslyn.
    /// </summary>
    public EncounterScriptLoadResult CompileFromFile(string scriptPath, string? cacheDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(scriptPath))
            return EncounterScriptLoadResult.Failure($"Script file not found: {scriptPath}");

        return CompileFromFilesCancellable([scriptPath], cacheDirectory, CancellationToken.None);
    }

    /// <summary>
    /// Compiles and instantiates an <see cref="IEncounterScript"/> from one or more source files.
    /// Files are ordered deterministically by filename (Ordinal), and negative cache hits return
    /// immediately in O(1) without touching Roslyn.
    /// </summary>
    public EncounterScriptLoadResult CompileFromFiles(
        IReadOnlyList<string> scriptPaths,
        string? cacheDirectory = null)
        => CompileFromFilesCancellable(scriptPaths, cacheDirectory, CancellationToken.None);

    /// <summary>
    /// Compiles and instantiates an <see cref="IEncounterScript"/> from one or more source files with cooperative cancellation.
    /// </summary>
    internal EncounterScriptLoadResult CompileFromFilesCancellable(
        IReadOnlyList<string> scriptPaths,
        string? cacheDirectory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (scriptPaths is null || scriptPaths.Count == 0)
            return EncounterScriptLoadResult.Failure("No script files provided.");

        var orderedPaths = new string[scriptPaths.Count];
        for (var i = 0; i < scriptPaths.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var path = scriptPaths[i];
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                return EncounterScriptLoadResult.Failure($"Script file not found: {path}");

            orderedPaths[i] = path;
        }

        if (orderedPaths.Length > 1)
        {
            Array.Sort(orderedPaths, static (a, b) =>
            {
                var byName = StringComparer.Ordinal.Compare(Path.GetFileName(a), Path.GetFileName(b));
                return byName != 0 ? byName : StringComparer.Ordinal.Compare(a, b);
            });
        }

        var sources = new ScriptSource[orderedPaths.Length];
        for (var i = 0; i < orderedPaths.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var scriptPath = orderedPaths[i];
            string sourceText;
            try
            {
                var info = new FileInfo(scriptPath);
                if (info.Length > MaxScriptFileBytes)
                    return EncounterScriptLoadResult.Failure($"Script file exceeds size limit ({MaxScriptFileBytes} bytes): {Path.GetFileName(scriptPath)}");
                sourceText = File.ReadAllText(scriptPath);
            }
            catch (Exception ex)
            {
                return EncounterScriptLoadResult.Failure($"Failed to read script: {ex.Message}");
            }

            sources[i] = new ScriptSource(Path.GetFileName(scriptPath), scriptPath, sourceText);
        }

        cancellationToken.ThrowIfCancellationRequested();

        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-v1",
            AssemblyNamePrefix = "EncScript_",
            LoadContextPrefix = "EncScript",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustEcsPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = SharedAssemblies,
            CoreAssemblyDirectory = _coreAssemblyDirectory,
            ElapsedMicrosecondsProvider = _elapsedMicrosecondsProvider
        };

        var hash = RoslynScriptCompiler.ComputeSourceHash(sources, options);
        if (_compiler.TryGetNegativeCache(hash, out var negResult))
            return EncounterScriptLoadResult.Failure(negResult?.ErrorSummary ?? "Negative cache hit", fromNegativeCache: true);

        var resolvedCacheDir = !string.IsNullOrWhiteSpace(cacheDirectory)
            ? cacheDirectory
            : Path.Combine(Path.GetDirectoryName(orderedPaths[0]) ?? ".", ".cache");
        var compileResult = _compiler.CompileOrLoadFromCache(sources, resolvedCacheDir, options, precomputedHash: hash, cancellationToken);
        if (!compileResult.Success || compileResult.Assembly is null)
        {
            compileResult.LoadContext?.Unload();
            return EncounterScriptLoadResult.Failure(compileResult.ErrorSummary ?? "Script compilation failed", compileResult.FromNegativeCache);
        }

        if (cancellationToken.IsCancellationRequested)
        {
            compileResult.LoadContext?.Unload();
            cancellationToken.ThrowIfCancellationRequested();
        }

        try
        {
            var scriptType = FindScriptType(compileResult.Assembly);
            if (scriptType is null)
            {
                const string err = "No concrete IEncounterScript implementation found.";
                compileResult.LoadContext?.Unload();
                _compiler.LatchNegativeCache(hash, err);
                return EncounterScriptLoadResult.Failure(err);
            }

            if (Activator.CreateInstance(scriptType) is not IEncounterScript instance)
            {
                var err = $"Failed to instantiate {scriptType.Name}.";
                compileResult.LoadContext?.Unload();
                _compiler.LatchNegativeCache(hash, err);
                return EncounterScriptLoadResult.Failure(err);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                compileResult.LoadContext?.Unload();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return EncounterScriptLoadResult.Success(instance, compileResult.LoadContext);
        }
        catch (OperationCanceledException)
        {
            compileResult.LoadContext?.Unload();
            throw;
        }
        catch (Exception ex)
        {
            var err = $"Script activation error: {ex.Message}";
            compileResult.LoadContext?.Unload();
            _compiler.LatchNegativeCache(hash, err);
            return EncounterScriptLoadResult.Failure(err);
        }
    }

    private static Type? FindScriptType(Assembly assembly)
    {
        foreach (var type in assembly.GetExportedTypes())
        {
            if (!type.IsAbstract && !type.IsInterface && typeof(IEncounterScript).IsAssignableFrom(type))
                return type;
        }

        return null;
    }
}
