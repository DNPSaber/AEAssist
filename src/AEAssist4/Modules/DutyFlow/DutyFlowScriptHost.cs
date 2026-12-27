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

        var (scriptPath, scriptsDir, cacheBaseDir) = ResolveScriptFile(scriptKey);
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

    private (string? ScriptPath, string? ScriptsDirectory, string? CacheDirectory) ResolveScriptFile(string scriptKey)
    {
        var fileName = $"{scriptKey}.cs";

        if (!string.IsNullOrWhiteSpace(_scriptsDirectoryOverride))
        {
            var overridePath = Path.Combine(_scriptsDirectoryOverride, fileName);
            return File.Exists(overridePath)
                ? (overridePath, _scriptsDirectoryOverride, Path.Combine(_scriptsDirectoryOverride, CacheSubDirectoryName))
                : (null, null, null);
        }

        var (bundledDutiesDir, userDutiesDir) = EncounterHost.ResolveDutiesDirectories(
            _pathLayout,
            _configuration?.Mechanics.CustomDutiesDirectory);
        var userCacheDir = !string.IsNullOrWhiteSpace(userDutiesDir)
            ? Path.Combine(userDutiesDir, ScriptsSubDirectoryName, CacheSubDirectoryName)
            : null;

        if (!string.IsNullOrWhiteSpace(userDutiesDir))
        {
            var userScriptsDir = Path.Combine(userDutiesDir, ScriptsSubDirectoryName);
            var userCandidate = Path.Combine(userScriptsDir, fileName);
            if (File.Exists(userCandidate))
                return (userCandidate, userScriptsDir, userCacheDir);
        }

        // 官方流脚本位于只读包根（Packs/_official/duties/flow-scripts）；缓存写到用户可写 Packs 根下的 .cache。
        var packCacheDir = !string.IsNullOrWhiteSpace(_pathLayout?.PacksDirectory)
            ? Path.Combine(_pathLayout.PacksDirectory, ".cache", "flow-scripts")
            : userCacheDir;

        // 自定义 duties 覆盖保持完全替代（不叠加官方包）；否则优先经官方内容包索引解析 flowScript
        // （包命中→复核路径/哈希；包缺失/未命中/无效回退官方包 duties 物理目录）。
        if (string.IsNullOrWhiteSpace(_configuration?.Mechanics.CustomDutiesDirectory)
            && ContentPackLocator.TryCreate(userDutiesDir, bundledDutiesDir, out var contentPackResolver)
            && contentPackResolver.TryResolveFlowScript(scriptKey, out var packResolution)
            && packResolution.Kind == ContentPackResolutionKind.Pack
            && !string.IsNullOrWhiteSpace(packResolution.AbsolutePath))
        {
            var packScriptsDir = !string.IsNullOrWhiteSpace(userDutiesDir)
                ? Path.Combine(userDutiesDir, ScriptsSubDirectoryName)
                : Path.GetDirectoryName(packResolution.AbsolutePath) ?? string.Empty;
            return (packResolution.AbsolutePath, packScriptsDir, packCacheDir);
        }

        if (!string.IsNullOrWhiteSpace(bundledDutiesDir))
        {
            var bundledScriptsDir = Path.Combine(bundledDutiesDir, ScriptsSubDirectoryName);
            var bundledCandidate = Path.Combine(bundledScriptsDir, fileName);
            if (File.Exists(bundledCandidate))
                return (bundledCandidate, bundledScriptsDir, packCacheDir);
        }

        return (null, null, null);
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
