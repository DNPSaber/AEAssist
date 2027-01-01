using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 按需与进本异步预编译、缓存并托管副本流程自定义 <see cref="IDutyFlowScript"/> 的宿主解析器。
/// 使用 <see cref="ScriptSafetyPolicy.CreateDutyFlowPolicy"/> 与 O(1) 负缓存防止 60fps 主线程重复编译；
/// 在线框架模式下通过后台线程异步编译并经 <see cref="FrameworkDispatcher"/> 原子切回框架线程挂载。
/// </summary>
public sealed class DutyFlowScriptHost : IDutyFlowScriptResolver, IDisposable
{
    private const string ScriptsSubDirectoryName = "flow-scripts";
    private const string CanonicalScriptFileName = "flow-script.cs";
    private const string CacheSubDirectoryName = ".cache";
    private const long MaxScriptFileBytes = 1024L * 1024L;
    private const string ImplicitUsings = "global using System;\nglobal using System.Numerics;\nglobal using AEAssist4.DutyFlow;\n";

    private static readonly FrozenDictionary<string, Assembly> SharedAssemblies = CreateSharedAssemblies();

    private readonly RoslynScriptCompiler _compiler = new();
    private readonly Configuration? _configuration;
    private readonly RuntimePathLayout? _pathLayout;
    private readonly FrameworkDispatcher? _frameworkDispatcher;
    private readonly DutyFlowRepositoryService? _repositoryService;
    private readonly IContentPackRuntime? _contentPackRuntime;
    private readonly string? _scriptsDirectoryOverride;
    private readonly string? _cacheDirectoryOverride;
    private string? _activeSourceScriptRoot;
    private readonly Dictionary<string, (IDutyFlowScript Script, CollectibleScriptLoadContext? LoadContext)> _loaded =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (string Error, bool FromNegativeCache)> _failed =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly AsyncFlowScriptCompiler _asyncCompiler;

    /// <summary>构造使用宿主配置与运行时路径布局的流程脚本解析器。</summary>
    /// <param name="configuration">宿主插件配置。</param>
    /// <param name="pathLayout">可选运行时路径布局。</param>
    /// <param name="frameworkDispatcher">可选框架线程派发器；提供时非阻塞解析自动走后台 Roslyn 编译。</param>
    /// <param name="repositoryService">可选第三方配置仓库服务；提供时在已授权内容包叠加层之后、官方包之前解析仓库脚本。</param>
    /// <param name="contentPackRuntime">可选内容包运行时（按角色授权解析 flowScript）。</param>
    [ActivatorUtilitiesConstructor]
    public DutyFlowScriptHost(
        Configuration configuration,
        RuntimePathLayout? pathLayout = null,
        FrameworkDispatcher? frameworkDispatcher = null,
        DutyFlowRepositoryService? repositoryService = null,
        IContentPackRuntime? contentPackRuntime = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pathLayout = pathLayout;
        _frameworkDispatcher = frameworkDispatcher;
        _repositoryService = repositoryService;
        _contentPackRuntime = contentPackRuntime;
        _asyncCompiler = new AsyncFlowScriptCompiler(_compiler, _frameworkDispatcher, DrainAsyncCompleted);
    }

    /// <summary>构造指向显式脚本目录的流程脚本解析器。</summary>
    /// <param name="scriptsDirectory">脚本根目录。</param>
    /// <param name="cacheDirectory">可选编译缓存目录。</param>
    /// <param name="frameworkDispatcher">可选框架线程派发器。</param>
    internal DutyFlowScriptHost(
        string scriptsDirectory,
        string? cacheDirectory = null,
        FrameworkDispatcher? frameworkDispatcher = null)
    {
        _scriptsDirectoryOverride = scriptsDirectory;
        _cacheDirectoryOverride = cacheDirectory;
        _frameworkDispatcher = frameworkDispatcher;
        _asyncCompiler = new AsyncFlowScriptCompiler(_compiler, _frameworkDispatcher, DrainAsyncCompleted);
    }

    /// <summary>创建指向显式脚本目录的流程脚本解析器（供离线工具与测试使用）。</summary>
    /// <param name="scriptsDirectory">脚本根目录。</param>
    /// <param name="cacheDirectory">可选编译缓存目录。</param>
    /// <param name="frameworkDispatcher">可选框架线程派发器；传入时启用非阻塞后台编译路径。</param>
    public static DutyFlowScriptHost CreateForDirectory(
        string scriptsDirectory,
        string? cacheDirectory = null,
        FrameworkDispatcher? frameworkDispatcher = null)
    {
        if (string.IsNullOrWhiteSpace(scriptsDirectory))
            throw new ArgumentException("Scripts directory is required.", nameof(scriptsDirectory));

        return new DutyFlowScriptHost(
            scriptsDirectory.Trim(),
            string.IsNullOrWhiteSpace(cacheDirectory) ? null : cacheDirectory.Trim(),
            frameworkDispatcher);
    }

    /// <summary>当前锁存在负缓存中的失败脚本指纹数量。</summary>
    public int NegativeCacheCount => _compiler.NegativeCacheCount;

    /// <summary>当前已挂载在框架线程缓存中的自定义流程脚本数量（仅供诊断与单测观测）。</summary>
    internal int LoadedScriptCount => _loaded.Count;

    /// <summary>最近一次 <see cref="TryResolve"/> 是否命中了内存负缓存。</summary>
    public bool LastResolvedFromNegativeCache { get; private set; }

    /// <summary>清空所有内存负缓存条目与失败缓存。</summary>
    public void ClearNegativeCache()
    {
        _compiler.ClearNegativeCache();
        _failed.Clear();
    }

    /// <summary>
    /// 设置当前运行周期锁定的配置来源脚本根目录（<c>null</c> 表示恢复默认四层优先级解析）。
    /// 仅在根目录实际变化时卸载已加载脚本并清理失败缓存，保证不同来源同名脚本（如内置与仓库版）互不串用。
    /// </summary>
    public void SetActiveScriptRootOverride(string? directoryPath)
    {
        var normalized = string.IsNullOrWhiteSpace(directoryPath)
            ? null
            : Path.TrimEndingDirectorySeparator(Path.GetFullPath(directoryPath.Trim()));
        if (string.Equals(_activeSourceScriptRoot, normalized, StringComparison.OrdinalIgnoreCase))
            return;

        _activeSourceScriptRoot = normalized;
        UnloadAll();
    }

    /// <inheritdoc />
    public void Prewarm(IReadOnlyList<string> scriptKeys, string? dutyKey = null, uint territoryId = 0u)
    {
        if (_frameworkDispatcher is null || scriptKeys is null || scriptKeys.Count == 0)
            return;

        DrainAsyncCompleted();
        for (var i = 0; i < scriptKeys.Count; i++)
        {
            var scriptKey = scriptKeys[i];
            if (!IsValidScriptKey(scriptKey)
                || _loaded.ContainsKey(scriptKey)
                || _failed.ContainsKey(scriptKey)
                || _asyncCompiler.IsPending(scriptKey))
            {
                continue;
            }

            var (scriptPath, scriptsDir, cacheBaseDir) = ResolveScriptFile(scriptKey, dutyKey, territoryId);
            if (scriptPath is null)
                continue;

            var resolvedCacheDir = ResolveCacheDirectory(scriptPath, scriptsDir, cacheBaseDir);
            _asyncCompiler.StartCompile(scriptKey, scriptPath, resolvedCacheDir, _pathLayout?.CoreDirectory);
        }
    }

    /// <inheritdoc />
    public void PrewarmForTerritory(uint territoryId)
    {
        if (territoryId == 0u)
            return;

        var customDuties = _configuration?.Mechanics.CustomDutiesDirectory;
        var (bundledDutiesDir, _) = EncounterHost.ResolveDutiesDirectories(_pathLayout, customDuties);
        if (!string.IsNullOrWhiteSpace(customDuties))
            return;

        List<string>? keys = null;
        string? matchedDutyKey = null;

        if (_repositoryService is not null)
        {
            var repoKeys = new List<string>();
            _repositoryService.CollectScriptKeysForTerritory(territoryId, repoKeys, out var repoDutyKey);
            if (repoKeys.Count > 0)
            {
                keys = repoKeys;
                matchedDutyKey = repoDutyKey;
            }
        }

        if (ContentPackLocator.TryCreate(_pathLayout?.OfficialPackDirectory, bundledDutiesDir, out var resolver))
        {
            var entries = resolver.GetEntriesByRole(ContentPackRoles.FlowScript);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                if (entry.TerritoryId != territoryId)
                    continue;
                var key = !string.IsNullOrWhiteSpace(entry.ScriptKey) ? entry.ScriptKey : entry.Variant;
                if (string.IsNullOrWhiteSpace(key))
                    continue;

                matchedDutyKey ??= entry.DutyKey;
                keys ??= [];
                if (!keys.Contains(key, StringComparer.OrdinalIgnoreCase))
                    keys.Add(key);
            }
        }

        if (keys is { Count: > 0 })
            Prewarm(keys, matchedDutyKey, territoryId);
    }

    /// <inheritdoc />
    public DutyFlowScriptResolveStatus TryResolveNonBlocking(
        string scriptKey,
        string? dutyKey,
        uint territoryId,
        out IDutyFlowScript? script,
        out string error)
    {
        script = null;
        error = string.Empty;
        LastResolvedFromNegativeCache = false;
        DrainAsyncCompleted();

        if (!IsValidScriptKey(scriptKey))
        {
            error = $"Invalid DutyFlow script key: {scriptKey}";
            return DutyFlowScriptResolveStatus.Failed;
        }

        if (_loaded.TryGetValue(scriptKey, out var cached))
        {
            script = cached.Script;
            return DutyFlowScriptResolveStatus.Ready;
        }

        if (_failed.TryGetValue(scriptKey, out var failed))
        {
            LastResolvedFromNegativeCache = failed.FromNegativeCache;
            error = failed.Error;
            return DutyFlowScriptResolveStatus.Failed;
        }

        if (_asyncCompiler.IsPending(scriptKey))
            return DutyFlowScriptResolveStatus.Pending;

        // 存在框架线程派发器时走全异步非阻塞编译，绝不在 60fps 主线程同步调用 Roslyn。
        if (_frameworkDispatcher is not null)
        {
            var (scriptPath, scriptsDir, cacheBaseDir) = ResolveScriptFile(scriptKey, dutyKey, territoryId);
            if (scriptPath is null)
            {
                error = $"DutyFlow script file not found: {scriptKey}.cs";
                return DutyFlowScriptResolveStatus.NotFound;
            }

            var resolvedCacheDir = ResolveCacheDirectory(scriptPath, scriptsDir, cacheBaseDir);
            _asyncCompiler.StartCompile(scriptKey, scriptPath, resolvedCacheDir, _pathLayout?.CoreDirectory);
            return DutyFlowScriptResolveStatus.Pending;
        }

        // 无框架派发器的离线工具/同步测试回退确定性同步编译。
        if (TryResolve(scriptKey, dutyKey, territoryId, out script, out error) && script is not null)
            return DutyFlowScriptResolveStatus.Ready;

        return error.Contains("not found", StringComparison.OrdinalIgnoreCase)
            ? DutyFlowScriptResolveStatus.NotFound
            : DutyFlowScriptResolveStatus.Failed;
    }

    /// <summary>等待当前全部后台流程脚本预编译任务完成（仅供确定性单测）。</summary>
    internal bool WaitForPendingForTest(int timeoutMs) => _asyncCompiler.WaitForAllForTest(timeoutMs);

    /// <inheritdoc />
    public bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error)
        => TryResolve(scriptKey, dutyKey: null, territoryId: 0u, out script, out error);

    /// <inheritdoc />
    public bool TryResolve(string scriptKey, string? dutyKey, uint territoryId, out IDutyFlowScript? script, out string error)
    {
        script = null;
        error = string.Empty;
        LastResolvedFromNegativeCache = false;
        DrainAsyncCompleted();

        if (!IsValidScriptKey(scriptKey))
        {
            error = $"Invalid DutyFlow script key: {scriptKey}";
            return false;
        }

        if (_loaded.TryGetValue(scriptKey, out var cached))
        {
            script = cached.Script;
            return true;
        }

        var (scriptPath, scriptsDir, cacheBaseDir) = ResolveScriptFile(scriptKey, dutyKey, territoryId);
        if (scriptPath is null)
        {
            error = $"DutyFlow script file not found: {scriptKey}.cs";
            return false;
        }

        var resolvedCacheDir = ResolveCacheDirectory(scriptPath, scriptsDir, cacheBaseDir);
        var outcome = CompileAndActivate(
            _compiler,
            scriptKey,
            scriptPath,
            resolvedCacheDir,
            _pathLayout?.CoreDirectory,
            CancellationToken.None);
        if (!outcome.Succeeded || outcome.Script is null)
        {
            LastResolvedFromNegativeCache = outcome.FromNegativeCache;
            outcome.LoadContext?.Unload();
            error = outcome.Error;
            return false;
        }

        _loaded[scriptKey] = (outcome.Script, outcome.LoadContext);
        _failed.Remove(scriptKey);
        script = outcome.Script;
        return true;
    }

    /// <summary>卸载所有已加载的脚本程序集上下文、取消后台编译并清空实例缓存。</summary>
    public void UnloadAll()
    {
        _asyncCompiler.CancelAllAndDiscardPending();
        _failed.Clear();

        if (_loaded.Count == 0)
            return;

        foreach (var entry in _loaded.Values)
            entry.LoadContext?.Unload();

        _loaded.Clear();
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _asyncCompiler.Dispose();
        UnloadAll();
    }

    private string ResolveCacheDirectory(string scriptPath, string? scriptsDir, string? cacheBaseDir)
        => !string.IsNullOrWhiteSpace(_cacheDirectoryOverride)
            ? _cacheDirectoryOverride
            : !string.IsNullOrWhiteSpace(cacheBaseDir)
                ? cacheBaseDir
                : Path.Combine(scriptsDir ?? Path.GetDirectoryName(scriptPath) ?? ".", CacheSubDirectoryName);

    private void DrainAsyncCompleted()
    {
        while (_asyncCompiler.TryTakeCompleted(out var completed))
        {
            if (completed.Succeeded && completed.Script is not null)
            {
                if (_loaded.TryGetValue(completed.ScriptKey, out var existing))
                    existing.LoadContext?.Unload();
                _loaded[completed.ScriptKey] = (completed.Script, completed.LoadContext);
                _failed.Remove(completed.ScriptKey);
            }
            else
            {
                completed.LoadContext?.Unload();
                _failed[completed.ScriptKey] = (completed.Error, completed.FromNegativeCache);
            }
        }
    }

    private readonly record struct CompileActivationOutcome(
        string ScriptKey,
        bool Succeeded,
        IDutyFlowScript? Script,
        CollectibleScriptLoadContext? LoadContext,
        string Error,
        bool FromNegativeCache);

    private static CompileActivationOutcome CompileAndActivate(
        RoslynScriptCompiler compiler,
        string scriptKey,
        string scriptPath,
        string resolvedCacheDir,
        string? coreAssemblyDirectory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        string sourceText;
        try
        {
            var info = new FileInfo(scriptPath);
            if (info.Length > MaxScriptFileBytes)
                return new(scriptKey, false, null, null, $"DutyFlow script exceeds size limit ({MaxScriptFileBytes} bytes): {scriptKey}.cs", false);
            sourceText = File.ReadAllText(scriptPath);
        }
        catch (Exception ex)
        {
            return new(scriptKey, false, null, null, $"Failed to read DutyFlow script: {ex.Message}", false);
        }

        cancellationToken.ThrowIfCancellationRequested();

        ScriptSource[] sources = [new ScriptSource(Path.GetFileName(scriptPath), scriptPath, sourceText)];
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "dutyflow-script-v1",
            AssemblyNamePrefix = "DfScript_",
            LoadContextPrefix = "DfScript",
            CoreAssemblyDirectory = coreAssemblyDirectory,
            SafetyPolicy = ScriptSafetyPolicy.CreateDutyFlowPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = ImplicitUsings,
            ExtraSharedAssemblies = SharedAssemblies
        };

        var hash = RoslynScriptCompiler.ComputeSourceHash(sources, options);
        if (compiler.TryGetNegativeCache(hash, out var negResult))
            return new(scriptKey, false, null, null, negResult?.ErrorSummary ?? "Negative cache hit", true);

        var compileResult = compiler.CompileOrLoadFromCache(sources, resolvedCacheDir, options, precomputedHash: hash, cancellationToken);
        if (!compileResult.Success || compileResult.Assembly is null)
        {
            compileResult.LoadContext?.Unload();
            return new(scriptKey, false, null, null, compileResult.ErrorSummary ?? "DutyFlow script compilation failed", compileResult.FromNegativeCache);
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
                const string err = "No concrete IDutyFlowScript implementation found.";
                compileResult.LoadContext?.Unload();
                compiler.LatchNegativeCache(hash, err);
                return new(scriptKey, false, null, null, err, false);
            }

            if (Activator.CreateInstance(scriptType) is not IDutyFlowScript instance)
            {
                var err = $"Failed to instantiate {scriptType.Name}.";
                compileResult.LoadContext?.Unload();
                compiler.LatchNegativeCache(hash, err);
                return new(scriptKey, false, null, null, err, false);
            }

            if (cancellationToken.IsCancellationRequested)
            {
                compileResult.LoadContext?.Unload();
                cancellationToken.ThrowIfCancellationRequested();
            }

            return new(scriptKey, true, instance, compileResult.LoadContext, string.Empty, false);
        }
        catch (OperationCanceledException)
        {
            compileResult.LoadContext?.Unload();
            throw;
        }
        catch (Exception ex)
        {
            var err = $"DutyFlow script activation error: {ex.Message}";
            compileResult.LoadContext?.Unload();
            compiler.LatchNegativeCache(hash, err);
            return new(scriptKey, false, null, null, err, false);
        }
    }

    // 后台执行副本流程脚本 Roslyn 编译并通过 FrameworkDispatcher 切回框架线程挂载，按代次取消与清理过期 ALC。
    [SuppressMessage("AEAssist4", "AEAS0011",
        Justification = "Lock guards generation/in-flight/completed handoff between background DutyFlow compiler workers and the framework thread.")]
    private sealed class AsyncFlowScriptCompiler(
        RoslynScriptCompiler compiler,
        FrameworkDispatcher? dispatcher,
        Action onCompletedDrain) : IDisposable
    {
        private readonly ManagedBackgroundWorkHost _work = new(nameof(AsyncFlowScriptCompiler));
        private readonly object _lock = new();
        private readonly Dictionary<string, (long Generation, CancellationTokenSource Cts, Task Task)> _inFlight =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<(long Generation, CompileActivationOutcome Outcome)> _completed = new();
        private long _generation;
        private bool _disposed;

        public bool IsPending(string scriptKey)
        {
            lock (_lock)
                return !_disposed && _inFlight.ContainsKey(scriptKey);
        }

        public void StartCompile(string scriptKey, string scriptPath, string cacheDir, string? coreAssemblyDir)
        {
            long generation;
            CancellationTokenSource cts;
            lock (_lock)
            {
                if (_disposed || _inFlight.ContainsKey(scriptKey))
                    return;

                generation = _generation;
                cts = _work.Link(CancellationToken.None);
                var token = cts.Token;
                var task = _work.Run(_ =>
                {
                    try
                    {
                        var outcome = CompileAndActivate(
                            compiler,
                            scriptKey,
                            scriptPath,
                            cacheDir,
                            coreAssemblyDir,
                            token);

                        var discard = false;
                        lock (_lock)
                        {
                            if (_disposed || generation != _generation || token.IsCancellationRequested)
                            {
                                discard = true;
                            }
                            else
                            {
                                _completed.Enqueue((generation, outcome));
                            }
                        }

                        if (discard)
                        {
                            outcome.LoadContext?.Unload();
                        }
                        else if (dispatcher is not null)
                        {
                            try
                            {
                                dispatcher.Post(onCompletedDrain);
                            }
                            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
                            {
                                // 框架线程未标记或已关闭，留待下一次 TryResolveNonBlocking 或 UnloadAll 排空/回收。
                            }
                        }
                    }
                    catch (OperationCanceledException) when (token.IsCancellationRequested)
                    {
                        // 主动取消旧代次，静默退出。
                    }
                    catch (Exception ex)
                    {
                        lock (_lock)
                        {
                            if (!_disposed && generation == _generation)
                                _completed.Enqueue((generation, new(scriptKey, false, null, null, ex.Message, false)));
                        }
                        CoreLogger.Warning($"DutyFlow script background compile failed for '{scriptKey}': {ex.Message}");
                    }
                    finally
                    {
                        lock (_lock)
                        {
                            if (_inFlight.TryGetValue(scriptKey, out var current) && ReferenceEquals(current.Cts, cts))
                                _inFlight.Remove(scriptKey);
                        }
                        try { cts.Dispose(); }
                        catch (ObjectDisposedException) { }
                    }
                });

                _inFlight[scriptKey] = (generation, cts, task);
            }
        }

        public bool TryTakeCompleted(out CompileActivationOutcome outcome)
        {
            while (true)
            {
                (long Generation, CompileActivationOutcome Outcome) entry;
                long currentGen;
                bool isDisposed;
                lock (_lock)
                {
                    if (_completed.Count == 0)
                    {
                        outcome = default;
                        return false;
                    }
                    entry = _completed.Dequeue();
                    currentGen = _generation;
                    isDisposed = _disposed;
                }

                if (isDisposed || entry.Generation != currentGen)
                {
                    entry.Outcome.LoadContext?.Unload();
                    continue;
                }

                outcome = entry.Outcome;
                return true;
            }
        }

        public void CancelAllAndDiscardPending()
        {
            List<CancellationTokenSource> toCancel;
            List<CollectibleScriptLoadContext?> toUnload;
            lock (_lock)
            {
                _generation++;
                toCancel = new List<CancellationTokenSource>(_inFlight.Count);
                foreach (var item in _inFlight.Values)
                    toCancel.Add(item.Cts);
                _inFlight.Clear();

                toUnload = new List<CollectibleScriptLoadContext?>(_completed.Count);
                while (_completed.Count > 0)
                    toUnload.Add(_completed.Dequeue().Outcome.LoadContext);
            }

            for (var i = 0; i < toCancel.Count; i++)
            {
                try { toCancel[i].Cancel(); }
                catch (ObjectDisposedException) { }
            }

            for (var i = 0; i < toUnload.Count; i++)
                toUnload[i]?.Unload();
        }

        [SuppressMessage("AEAssist4", "AEAS0010", Justification = "Offline script harness waits for the requested generation.")]
        public bool WaitForAllForTest(int timeoutMs)
        {
            Task[] tasks;
            lock (_lock)
            {
                if (_inFlight.Count == 0)
                    return true;
                tasks = new Task[_inFlight.Count];
                var idx = 0;
                foreach (var entry in _inFlight.Values)
                    tasks[idx++] = entry.Task;
            }

            return ManagedBackgroundWorkHost.WaitForOffline(Task.WhenAll(tasks), TimeSpan.FromMilliseconds(timeoutMs));
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_disposed)
                    return;
                _disposed = true;
            }

            CancelAllAndDiscardPending();
            _work.Dispose();
        }
    }

    private (string? ScriptPath, string? ScriptsDirectory, string? CacheDirectory) ResolveScriptFile(
        string scriptKey,
        string? dutyKey,
        uint territoryId)
    {
        var flatFileName = $"{scriptKey}.cs";
        var validDutyKey = IsValidDutyKeySegment(dutyKey) ? dutyKey!.Trim() : null;

        if (!string.IsNullOrWhiteSpace(_scriptsDirectoryOverride))
        {
            var overrideCacheDir = Path.Combine(_scriptsDirectoryOverride, CacheSubDirectoryName);
            var flatCandidate = Path.Combine(_scriptsDirectoryOverride, flatFileName);
            if (File.Exists(flatCandidate))
                return (flatCandidate, _scriptsDirectoryOverride, overrideCacheDir);

            if (validDutyKey is not null)
            {
                var dutyCandidate = Path.Combine(_scriptsDirectoryOverride, validDutyKey, CanonicalScriptFileName);
                if (File.Exists(dutyCandidate))
                    return (dutyCandidate, Path.GetDirectoryName(dutyCandidate), overrideCacheDir);
            }

            var directCanonical = Path.Combine(_scriptsDirectoryOverride, CanonicalScriptFileName);
            if (File.Exists(directCanonical))
                return (directCanonical, _scriptsDirectoryOverride, overrideCacheDir);

            return (null, null, null);
        }

        if (!string.IsNullOrWhiteSpace(_activeSourceScriptRoot))
        {
            var pinnedCacheDir = !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory)
                ? Path.Combine(_pathLayout.PacksDirectory, CacheSubDirectoryName, ScriptsSubDirectoryName)
                : Path.Combine(_activeSourceScriptRoot, CacheSubDirectoryName);

            if (validDutyKey is not null)
            {
                var pinnedPackStyle = Path.Combine(_activeSourceScriptRoot, "duties", validDutyKey, CanonicalScriptFileName);
                if (File.Exists(pinnedPackStyle))
                    return (pinnedPackStyle, Path.GetDirectoryName(pinnedPackStyle), pinnedCacheDir);

                var pinnedDutyDirect = Path.Combine(_activeSourceScriptRoot, validDutyKey, CanonicalScriptFileName);
                if (File.Exists(pinnedDutyDirect))
                    return (pinnedDutyDirect, Path.GetDirectoryName(pinnedDutyDirect), pinnedCacheDir);
            }

            var pinnedSub = Path.Combine(_activeSourceScriptRoot, ScriptsSubDirectoryName, flatFileName);
            if (File.Exists(pinnedSub))
                return (pinnedSub, Path.GetDirectoryName(pinnedSub), pinnedCacheDir);

            var pinnedFlat = Path.Combine(_activeSourceScriptRoot, flatFileName);
            if (File.Exists(pinnedFlat))
                return (pinnedFlat, _activeSourceScriptRoot, pinnedCacheDir);

            var pinnedCanonical = Path.Combine(_activeSourceScriptRoot, CanonicalScriptFileName);
            if (File.Exists(pinnedCanonical))
                return (pinnedCanonical, _activeSourceScriptRoot, pinnedCacheDir);

            return (null, null, null);
        }

        var customDuties = _configuration?.Mechanics.CustomDutiesDirectory;
        var hasCustomDuties = !string.IsNullOrWhiteSpace(customDuties);
        var (bundledDutiesDir, userDutiesDir) = EncounterHost.ResolveDutiesDirectories(
            _pathLayout,
            customDuties);

        // 自定义 duties 覆盖保持完全替代（不叠加、不回退官方包）。
        if (hasCustomDuties)
        {
            if (string.IsNullOrWhiteSpace(userDutiesDir))
                return (null, null, null);

            var customCacheDir = Path.Combine(userDutiesDir, CacheSubDirectoryName, ScriptsSubDirectoryName);
            if (validDutyKey is not null)
            {
                var dutyDirect = Path.Combine(userDutiesDir, validDutyKey, CanonicalScriptFileName);
                if (File.Exists(dutyDirect))
                    return (dutyDirect, Path.GetDirectoryName(dutyDirect), customCacheDir);

                var packStyle = Path.Combine(userDutiesDir, "duties", validDutyKey, CanonicalScriptFileName);
                if (File.Exists(packStyle))
                    return (packStyle, Path.GetDirectoryName(packStyle), customCacheDir);
            }

            var customSubDir = Path.Combine(userDutiesDir, ScriptsSubDirectoryName);
            var customSubCandidate = Path.Combine(customSubDir, flatFileName);
            if (File.Exists(customSubCandidate))
                return (customSubCandidate, customSubDir, customCacheDir);

            var customRootCandidate = Path.Combine(userDutiesDir, flatFileName);
            if (File.Exists(customRootCandidate))
                return (customRootCandidate, userDutiesDir, customCacheDir);

            return (null, null, null);
        }

        // 官方流脚本位于只读包根（Packs/_official/duties/<dutyKey>/flow-script.cs）；缓存写到用户可写 Packs 根下的 .cache。
        var packCacheDir = !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory)
            ? Path.Combine(_pathLayout.PacksDirectory, CacheSubDirectoryName, ScriptsSubDirectoryName)
            : !string.IsNullOrWhiteSpace(userDutiesDir)
                ? Path.Combine(userDutiesDir, CacheSubDirectoryName, ScriptsSubDirectoryName)
                : null;

        // B6 安全门禁：未显式配置 CustomDutiesDirectory 时，严禁自动加载 Packs/local/duties/ 下未经授权的 flow-script.cs / flow-scripts/*.cs。
        // 统一优先级：CustomDutiesDirectory > 已授权内容包叠加层（replay-override / active draft / managed）> 已启用第三方配置仓库 > 官方包。
        ResolvedPackEntry? runtimeEntry = null;
        ContentPackResolution? packResolution = null;
        if (_contentPackRuntime is not null)
        {
            if (_contentPackRuntime.Current.TryResolveFlowScript(scriptKey, validDutyKey, territoryId, out var resolvedRuntime)
                && resolvedRuntime is not null
                && !string.IsNullOrWhiteSpace(resolvedRuntime.AbsolutePath))
            {
                runtimeEntry = resolvedRuntime;
                if (!runtimeEntry.IsOfficial)
                    return (runtimeEntry.AbsolutePath, Path.GetDirectoryName(runtimeEntry.AbsolutePath), packCacheDir);
            }
        }
        else if (ContentPackLocator.TryCreate(_pathLayout?.OfficialPackDirectory, bundledDutiesDir, out var contentPackResolver)
            && contentPackResolver.TryResolveFlowScript(scriptKey, validDutyKey, territoryId, out var resolvedPack)
            && resolvedPack.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(resolvedPack.AbsolutePath))
        {
            packResolution = resolvedPack;
        }

        var canonicalDutyKey = validDutyKey
            ?? (runtimeEntry is not null && IsValidDutyKeySegment(runtimeEntry.DutyKey)
                ? runtimeEntry.DutyKey
                : packResolution is not null && IsValidDutyKeySegment(packResolution.DutyKey)
                    ? packResolution.DutyKey
                    : null);

        if (_repositoryService is not null
            && _repositoryService.TryResolveScriptFile(scriptKey, canonicalDutyKey, out var repoScriptPath))
        {
            return (repoScriptPath, Path.GetDirectoryName(repoScriptPath), packCacheDir);
        }

        if (_contentPackRuntime is not null)
        {
            return runtimeEntry is not null && !string.IsNullOrWhiteSpace(runtimeEntry.AbsolutePath)
                ? (runtimeEntry.AbsolutePath, Path.GetDirectoryName(runtimeEntry.AbsolutePath), packCacheDir)
                : (null, null, null);
        }

        if (packResolution is not null && !string.IsNullOrWhiteSpace(packResolution.AbsolutePath))
            return (packResolution.AbsolutePath, Path.GetDirectoryName(packResolution.AbsolutePath), packCacheDir);

        return (null, null, null);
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

    private static bool IsValidScriptKey(string? scriptKey)
    {
        if (string.IsNullOrEmpty(scriptKey))
            return false;

        for (var i = 0; i < scriptKey.Length; i++)
        {
            var c = scriptKey[i];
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

    private static FrozenDictionary<string, Assembly> CreateSharedAssemblies()
    {
        var dutyFlowAssembly = typeof(IDutyFlowScript).Assembly;
        var simpleName = dutyFlowAssembly.GetName().Name ?? "AEAssist4.DutyFlow";
        return new Dictionary<string, Assembly>(1, StringComparer.OrdinalIgnoreCase)
        {
            [simpleName] = dutyFlowAssembly
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static Type? FindScriptType(Assembly assembly)
    {
        foreach (var type in assembly.GetExportedTypes())
        {
            if (!type.IsAbstract && !type.IsInterface && typeof(IDutyFlowScript).IsAssignableFrom(type))
                return type;
        }

        return null;
    }
}
