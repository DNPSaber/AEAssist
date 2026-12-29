using System.Collections.Frozen;
using System.Reflection;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.DutyFlow;

/// <summary>
/// 按需编译、缓存并托管副本流程自定义 <see cref="IDutyFlowScript"/> 的单线程宿主解析器。
/// 使用 <see cref="ScriptSafetyPolicy.CreateDutyFlowPolicy"/> 与 O(1) 负缓存防止 60fps 主线程重复编译。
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
    private readonly string? _scriptsDirectoryOverride;
    private readonly string? _cacheDirectoryOverride;
    private readonly Dictionary<string, (IDutyFlowScript Script, CollectibleScriptLoadContext? LoadContext)> _loaded =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>构造使用宿主配置与运行时路径布局的流程脚本解析器。</summary>
    /// <param name="configuration">宿主插件配置。</param>
    /// <param name="pathLayout">可选运行时路径布局。</param>
    [ActivatorUtilitiesConstructor]
    public DutyFlowScriptHost(Configuration configuration, RuntimePathLayout? pathLayout = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pathLayout = pathLayout;
    }

    /// <summary>构造指向显式脚本目录的流程脚本解析器。</summary>
    /// <param name="scriptsDirectory">脚本根目录。</param>
    /// <param name="cacheDirectory">可选编译缓存目录。</param>
    internal DutyFlowScriptHost(string scriptsDirectory, string? cacheDirectory = null)
    {
        _scriptsDirectoryOverride = scriptsDirectory;
        _cacheDirectoryOverride = cacheDirectory;
    }

    /// <summary>创建指向显式脚本目录的流程脚本解析器（供离线工具与测试使用）。</summary>
    /// <param name="scriptsDirectory">脚本根目录。</param>
    /// <param name="cacheDirectory">可选编译缓存目录。</param>
    public static DutyFlowScriptHost CreateForDirectory(string scriptsDirectory, string? cacheDirectory = null)
    {
        if (string.IsNullOrWhiteSpace(scriptsDirectory))
            throw new ArgumentException("Scripts directory is required.", nameof(scriptsDirectory));

        return new DutyFlowScriptHost(
            scriptsDirectory.Trim(),
            string.IsNullOrWhiteSpace(cacheDirectory) ? null : cacheDirectory.Trim());
    }

    /// <summary>当前锁存在负缓存中的失败脚本指纹数量。</summary>
    public int NegativeCacheCount => _compiler.NegativeCacheCount;

    /// <summary>最近一次 <see cref="TryResolve"/> 是否命中了内存负缓存。</summary>
    public bool LastResolvedFromNegativeCache { get; private set; }

    /// <summary>清空所有内存负缓存条目。</summary>
    public void ClearNegativeCache() => _compiler.ClearNegativeCache();

    /// <inheritdoc />
    public bool TryResolve(string scriptKey, out IDutyFlowScript? script, out string error)
        => TryResolve(scriptKey, dutyKey: null, territoryId: 0u, out script, out error);

    /// <inheritdoc />
    public bool TryResolve(string scriptKey, string? dutyKey, uint territoryId, out IDutyFlowScript? script, out string error)
    {
        script = null;
        error = string.Empty;
        LastResolvedFromNegativeCache = false;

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

        string sourceText;
        try
        {
            var info = new FileInfo(scriptPath);
            if (info.Length > MaxScriptFileBytes)
            {
                error = $"DutyFlow script exceeds size limit ({MaxScriptFileBytes} bytes): {scriptKey}.cs";
                return false;
            }
            sourceText = File.ReadAllText(scriptPath);
        }
        catch (Exception ex)
        {
            error = $"Failed to read DutyFlow script: {ex.Message}";
            return false;
        }

        ScriptSource[] sources = [new ScriptSource(Path.GetFileName(scriptPath), scriptPath, sourceText)];
        var options = new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "dutyflow-script-v1",
            AssemblyNamePrefix = "DfScript_",
            LoadContextPrefix = "DfScript",
            CoreAssemblyDirectory = _pathLayout?.CoreDirectory,
            SafetyPolicy = ScriptSafetyPolicy.CreateDutyFlowPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = ImplicitUsings,
            ExtraSharedAssemblies = SharedAssemblies
        };

        var hash = RoslynScriptCompiler.ComputeSourceHash(sources, options);
        if (_compiler.TryGetNegativeCache(hash, out var negResult))
        {
            LastResolvedFromNegativeCache = true;
            error = negResult?.ErrorSummary ?? "Negative cache hit";
            return false;
        }

        var resolvedCacheDir = !string.IsNullOrWhiteSpace(_cacheDirectoryOverride)
            ? _cacheDirectoryOverride
            : !string.IsNullOrWhiteSpace(cacheBaseDir)
                ? cacheBaseDir
                : Path.Combine(scriptsDir ?? Path.GetDirectoryName(scriptPath) ?? ".", CacheSubDirectoryName);

        var compileResult = _compiler.CompileOrLoadFromCache(sources, resolvedCacheDir, options);
        if (!compileResult.Success || compileResult.Assembly is null)
        {
            LastResolvedFromNegativeCache = compileResult.FromNegativeCache;
            compileResult.LoadContext?.Unload();
            error = compileResult.ErrorSummary ?? "DutyFlow script compilation failed";
            return false;
        }

        try
        {
            var scriptType = FindScriptType(compileResult.Assembly);
            if (scriptType is null)
            {
                error = "No concrete IDutyFlowScript implementation found.";
                compileResult.LoadContext?.Unload();
                _compiler.LatchNegativeCache(hash, error);
                return false;
            }

            if (Activator.CreateInstance(scriptType) is not IDutyFlowScript instance)
            {
                error = $"Failed to instantiate {scriptType.Name}.";
                compileResult.LoadContext?.Unload();
                _compiler.LatchNegativeCache(hash, error);
                return false;
            }

            _loaded[scriptKey] = (instance, compileResult.LoadContext);
            script = instance;
            return true;
        }
        catch (Exception ex)
        {
            error = $"DutyFlow script activation error: {ex.Message}";
            compileResult.LoadContext?.Unload();
            _compiler.LatchNegativeCache(hash, error);
            return false;
        }
    }

    /// <summary>卸载所有已加载的脚本程序集上下文并清空实例缓存。</summary>
    public void UnloadAll()
    {
        if (_loaded.Count == 0)
            return;

        foreach (var entry in _loaded.Values)
            entry.LoadContext?.Unload();

        _loaded.Clear();
    }

    /// <inheritdoc />
    public void Dispose() => UnloadAll();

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

        // 1) 优先命中用户本地覆盖（Packs/local/duties/<dutyKey>/flow-script.cs 或平铺 flow-scripts/<scriptKey>.cs），不创建目录。
        if (!string.IsNullOrWhiteSpace(userDutiesDir))
        {
            if (validDutyKey is not null)
            {
                var localDutyScript = Path.Combine(userDutiesDir, validDutyKey, CanonicalScriptFileName);
                if (File.Exists(localDutyScript))
                    return (localDutyScript, Path.GetDirectoryName(localDutyScript), packCacheDir);
            }

            var localFlatDir = Path.Combine(userDutiesDir, ScriptsSubDirectoryName);
            var localFlatCandidate = Path.Combine(localFlatDir, flatFileName);
            if (File.Exists(localFlatCandidate))
                return (localFlatCandidate, localFlatDir, packCacheDir);
        }

        // 2) 经 Pack v2 内容包索引解析 flowScript（按 scriptKey + 可选 dutyKey/territoryId 仅命中单个 L1 桶/索引，无旧根回退）。
        if (ContentPackLocator.TryCreate(_pathLayout?.OfficialPackDirectory, bundledDutiesDir, out var contentPackResolver)
            && contentPackResolver.TryResolveFlowScript(scriptKey, validDutyKey, territoryId, out var packResolution)
            && packResolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(packResolution.AbsolutePath))
        {
            // 未传 dutyKey 提示时，反查官方条目规范 dutyKey 后再复核用户本地 Pack v2 覆盖，确保本地优先。
            if (validDutyKey is null
                && !string.IsNullOrWhiteSpace(userDutiesDir)
                && IsValidDutyKeySegment(packResolution.DutyKey))
            {
                var localByPackKey = Path.Combine(userDutiesDir, packResolution.DutyKey, CanonicalScriptFileName);
                if (File.Exists(localByPackKey))
                    return (localByPackKey, Path.GetDirectoryName(localByPackKey), packCacheDir);
            }

            return (packResolution.AbsolutePath, Path.GetDirectoryName(packResolution.AbsolutePath), packCacheDir);
        }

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
