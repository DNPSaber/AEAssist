using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace AEAssist4.Scripting;

/// <summary>通用按需 Roslyn 编译选项。</summary>
public sealed class RoslynScriptCompileOptions
{
    /// <summary>缓存指纹版本盐值（默认 <c>roslyn-script-v1</c>）。</summary>
    public string CacheVersionSalt { get; init; } = "roslyn-script-v1";

    /// <summary>动态程序集名称前缀。</summary>
    public string AssemblyNamePrefix { get; init; } = "DynScript_";

    /// <summary>可回收 <see cref="CollectibleScriptLoadContext"/> 名称前缀。</summary>
    public string LoadContextPrefix { get; init; } = "DynScript";

    /// <summary>安全扫描策略（默认 <see cref="ScriptSafetyPolicy.Default"/>）。</summary>
    public ScriptSafetyPolicy SafetyPolicy { get; init; } = ScriptSafetyPolicy.Default;

    /// <summary>是否允许 <c>unsafe</c> 编译选项（默认 <c>false</c>；安全扫描同样受 <see cref="SafetyPolicy"/> 控制）。</summary>
    public bool AllowUnsafe { get; init; }

    /// <summary>可空引用类型上下文（默认启用）。</summary>
    public NullableContextOptions NullableContext { get; init; } = NullableContextOptions.Enable;

    /// <summary>优化级别（默认 Release）。</summary>
    public OptimizationLevel OptimizationLevel { get; init; } = OptimizationLevel.Release;

    /// <summary>警告等级（默认 4）。</summary>
    public int WarningLevel { get; init; } = 4;

    /// <summary>可选隐式全局 <c>using</c> 源码。</summary>
    public string? ImplicitGlobalUsingsSource { get; init; }

    /// <summary>额外显式授权共享的契约程序集（键为简单程序集名；不会暴露 <c>AEAssist4</c> Core）。</summary>
    public IReadOnlyDictionary<string, Assembly>? ExtraSharedAssemblies { get; init; }

    /// <summary>额外元数据引用（自动跳过 <c>AEAssist4</c> Core）。</summary>
    public IReadOnlyList<MetadataReference>? ExtraMetadataReferences { get; init; }

    /// <summary>兼容 <c>LoadFromStream</c> 的核心程序集搜索目录。</summary>
    public string? CoreAssemblyDirectory { get; init; }

    /// <summary>可选程序集文件路径选择器（便于测试模拟空 <see cref="Assembly.Location"/>）。</summary>
    public Func<Assembly, string>? AssemblyLocationSelector { get; init; }

    /// <summary>是否跳过磁盘缓存与内存负缓存强行重编译（默认 <c>false</c>）。</summary>
    public bool BypassCache { get; init; }

    /// <summary>可选单调微秒时钟委托（用于统计 <see cref="RoslynScriptCompileResult.ElapsedMs"/>）。</summary>
    public Func<long>? ElapsedMicrosecondsProvider { get; init; }
}

/// <summary>
/// 通用按需 Roslyn 编译器与缓存底座：
/// <list type="number">
/// <item>按 SHA-256 内容指纹在 <c>.cache/{hash}.dll/.pdb/.sha256</c> 原子落盘并流式装入可回收 <see cref="CollectibleScriptLoadContext"/>（绝不锁盘、不暴露 <c>AEAssist4</c> Core）；</item>
/// <item>Emit 前强制执行基于 Roslyn <see cref="SemanticModel"/> 的 <see cref="ScriptSafetyScanner"/> 白名单安全扫描；</item>
/// <item>内建严格 O(1) 无锁内存负缓存（Negative Cache）：同一源码哈希一旦安全拦截或编译/加载失败，立即锁存诊断结果，后续查询 0ms 直接返回失败，绝不重复调用 Roslyn。</item>
/// </list>
/// </summary>
public sealed class RoslynScriptCompiler
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private Dictionary<string, RoslynScriptCompileResult> _negativeCache = new(StringComparer.Ordinal);

    /// <summary>当前负缓存已锁存的失败指纹数量。</summary>
    public int NegativeCacheCount => Volatile.Read(ref _negativeCache).Count;

    /// <summary>清空本编译器实例的负缓存。</summary>
    public void ClearNegativeCache()
    {
        Interlocked.Exchange(ref _negativeCache, new Dictionary<string, RoslynScriptCompileResult>(StringComparer.Ordinal));
    }

    /// <summary>移除指定内容指纹的负缓存条目。</summary>
    public bool InvalidateNegativeCache(string contentHash)
    {
        if (string.IsNullOrEmpty(contentHash))
            return false;

        while (true)
        {
            var current = Volatile.Read(ref _negativeCache);
            if (!current.ContainsKey(contentHash))
                return false;

            var next = new Dictionary<string, RoslynScriptCompileResult>(current, StringComparer.Ordinal);
            next.Remove(contentHash);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _negativeCache, next, current), current))
                return true;
        }
    }

    /// <summary>O(1) 无锁查询指定内容指纹是否命中负缓存。</summary>
    public bool TryGetNegativeCache(string contentHash, out RoslynScriptCompileResult? result)
    {
        if (!string.IsNullOrEmpty(contentHash) && Volatile.Read(ref _negativeCache).TryGetValue(contentHash, out var cached))
        {
            result = cached.AsNegativeCacheHit();
            return true;
        }

        result = null;
        return false;
    }

    /// <summary>计算源码集合与编译选项的确定性内容指纹（64 位小写 SHA-256）。</summary>
    public static string ComputeSourceHash(
        IReadOnlyList<ScriptSource> sources,
        RoslynScriptCompileOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(sources);
        options ??= new RoslynScriptCompileOptions();

        var sorted = SortSourcesDeterministic(sources);
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        AppendLengthPrefixedUtf8(sha, options.CacheVersionSalt);
        AppendLengthPrefixedUtf8(sha, options.SafetyPolicy.PolicyVersion);
        AppendLengthPrefixedUtf8(sha, options.AllowUnsafe ? "unsafe:1" : "unsafe:0");
        AppendLengthPrefixedUtf8(sha, options.NullableContext.ToString());
        AppendLengthPrefixedUtf8(sha, options.OptimizationLevel.ToString());
        AppendLengthPrefixedUtf8(sha, options.ImplicitGlobalUsingsSource ?? string.Empty);

        AppendAssemblyMvid(sha, typeof(ITimelineJobScript).Assembly);
        AppendAssemblyMvid(sha, typeof(IJobDefinition).Assembly);
        AppendAssemblyMvid(sha, typeof(RoslynScriptCompiler).Assembly);
        AppendAssemblyMvid(sha, typeof(CSharpCompilation).Assembly);

        if (options.ExtraSharedAssemblies is { Count: > 0 } extraShared)
        {
            var keys = new string[extraShared.Count];
            var idx = 0;
            foreach (var key in extraShared.Keys)
                keys[idx++] = key;
            Array.Sort(keys, StringComparer.Ordinal);

            for (var i = 0; i < keys.Length; i++)
            {
                var key = keys[i];
                if (string.Equals(key, CollectibleScriptLoadContext.CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (extraShared[key] is { } asm)
                {
                    AppendLengthPrefixedUtf8(sha, key);
                    AppendAssemblyMvid(sha, asm);
                }
            }
        }

        for (var i = 0; i < sorted.Length; i++)
        {
            AppendLengthPrefixedUtf8(sha, NormalizeRelativePath(sorted[i].RelativePath));
            AppendLengthPrefixedUtf8(sha, sorted[i].SourceText);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>
    /// 按需编译或从磁盘缓存装载一组源码文件；失败或安全拦截时严格写入内存负缓存。
    /// </summary>
    public RoslynScriptCompileResult CompileOrLoadFromCache(
        IReadOnlyList<ScriptSource> sources,
        string cacheDirectory,
        RoslynScriptCompileOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count == 0)
            throw new ArgumentException("At least one source file is required.", nameof(sources));
        if (string.IsNullOrWhiteSpace(cacheDirectory))
            throw new ArgumentException("Cache directory is required.", nameof(cacheDirectory));

        cancellationToken.ThrowIfCancellationRequested();

        options ??= new RoslynScriptCompileOptions();
        var clock = options.ElapsedMicrosecondsProvider;
        var startUs = clock?.Invoke() ?? 0L;

        var sorted = SortSourcesDeterministic(sources);
        var contentHash = ComputeSourceHash(sorted, options);

        // 0. 严格负缓存：同一失败指纹 0ms O(1) 直接返回，绝不重复调用 Roslyn 或触碰磁盘。
        if (!options.BypassCache && TryGetNegativeCache(contentHash, out var negativeHit) && negativeHit is not null)
            return negativeHit;

        var cacheDllPath = Path.Combine(cacheDirectory, contentHash + ".dll");
        var cachePdbPath = Path.Combine(cacheDirectory, contentHash + ".pdb");
        var cacheShaPath = Path.Combine(cacheDirectory, contentHash + ".sha256");
        var alcName = $"{options.LoadContextPrefix}-{contentHash[..12]}";

        // 1. 尝试命中内容哈希磁盘缓存（仅通过语义安全扫描且编译成功的结果才会落盘）。
        if (!options.BypassCache && File.Exists(cacheDllPath) && File.Exists(cacheShaPath))
        {
            var cached = TryLoadFromDiskCache(
                cacheDllPath,
                cachePdbPath,
                cacheShaPath,
                contentHash,
                sorted.Length,
                alcName,
                options.ExtraSharedAssemblies,
                clock,
                startUs);
            if (cached is not null)
                return cached;
        }

        // 2. 冷编译：构建 CSharpCompilation，先做语义安全扫描再 Emit。
        var result = CompileFresh(
            sorted,
            cacheDirectory,
            cacheDllPath,
            cachePdbPath,
            cacheShaPath,
            contentHash,
            alcName,
            options,
            clock,
            startUs,
            cancellationToken);

        if (!result.Success)
            LatchNegativeCache(contentHash, result);

        return result;
    }

    private void LatchNegativeCache(string contentHash, RoslynScriptCompileResult failure)
    {
        while (true)
        {
            var current = Volatile.Read(ref _negativeCache);
            if (current.ContainsKey(contentHash))
                return;

            var next = new Dictionary<string, RoslynScriptCompileResult>(current, StringComparer.Ordinal)
            {
                [contentHash] = failure,
            };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _negativeCache, next, current), current))
                return;
        }
    }

    private static RoslynScriptCompileResult? TryLoadFromDiskCache(
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        string contentHash,
        int sourceFileCount,
        string alcName,
        IReadOnlyDictionary<string, Assembly>? extraSharedAssemblies,
        Func<long>? clock,
        long startUs)
    {
        byte[] dllBytes;
        byte[]? pdbBytes;
        try
        {
            var expectedSha = File.ReadAllText(cacheShaPath, Encoding.UTF8).Trim();
            if (expectedSha.Length != 64)
                return null;

            dllBytes = File.ReadAllBytes(cacheDllPath);
            var actualSha = Convert.ToHexStringLower(SHA256.HashData(dllBytes));
            if (!string.Equals(expectedSha, actualSha, StringComparison.OrdinalIgnoreCase))
                return null;

            pdbBytes = File.Exists(cachePdbPath) ? File.ReadAllBytes(cachePdbPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        var alc = new CollectibleScriptLoadContext(alcName, extraSharedAssemblies, denyCoreAssembly: true);
        try
        {
            using var peStream = new MemoryStream(dllBytes, writable: false);
            Assembly assembly;
            if (pdbBytes is not null)
            {
                using var pdbStream = new MemoryStream(pdbBytes, writable: false);
                assembly = alc.LoadFromStream(peStream, pdbStream);
            }
            else
            {
                assembly = alc.LoadFromStream(peStream);
            }

            return new RoslynScriptCompileResult(
                success: true,
                fromCache: true,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sourceFileCount,
                loadContext: alc,
                assembly: assembly,
                diagnostics: [],
                errorSummary: null,
                cacheDllPath: cacheDllPath);
        }
        catch (Exception ex) when (ex is IOException or BadImageFormatException or FileLoadException)
        {
            alc.Unload();
            return null;
        }
    }

    private static RoslynScriptCompileResult CompileFresh(
        ScriptSource[] sortedSources,
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        string contentHash,
        string alcName,
        RoslynScriptCompileOptions options,
        Func<long>? clock,
        long startUs,
        CancellationToken cancellationToken)
    {
        IReadOnlyList<MetadataReference> references;
        try
        {
            Assembly[]? extraAssemblies = null;
            if (options.ExtraSharedAssemblies is { Count: > 0 } shared)
            {
                extraAssemblies = new Assembly[shared.Count];
                var idx = 0;
                foreach (var asm in shared.Values)
                    extraAssemblies[idx++] = asm;
            }

            references = ScriptMetadataReferenceResolver.ResolveSafe(
                extraAssemblies,
                options.ExtraMetadataReferences,
                options.CoreAssemblyDirectory,
                options.AssemblyLocationSelector);
        }
        catch (Exception ex)
        {
            var diag = new ScriptDiagnostic(
                ScriptDiagnosticSeverity.Error,
                "SCRIPT-REF",
                $"Failed to resolve script metadata references: {ex.Message}",
                sortedSources[0].FullPath,
                1,
                1);
            return new RoslynScriptCompileResult(
                success: false,
                fromCache: false,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sortedSources.Length,
                loadContext: null,
                assembly: null,
                diagnostics: [diag],
                errorSummary: FormatDiagnosticSummary(diag),
                cacheDllPath: cacheDllPath);
        }

        var hasImplicitUsings = !string.IsNullOrEmpty(options.ImplicitGlobalUsingsSource);
        var trees = new SyntaxTree[sortedSources.Length + (hasImplicitUsings ? 1 : 0)];
        var offset = 0;
        if (hasImplicitUsings)
        {
            trees[0] = CSharpSyntaxTree.ParseText(
                options.ImplicitGlobalUsingsSource!,
                ParseOptions,
                "__ScriptImplicitUsings.g.cs",
                Encoding.UTF8,
                cancellationToken);
            offset = 1;
        }

        for (var i = 0; i < sortedSources.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var src = sortedSources[i];
            trees[i + offset] = CSharpSyntaxTree.ParseText(
                src.SourceText,
                ParseOptions,
                src.FullPath,
                Encoding.UTF8,
                cancellationToken);
        }

        var compilationOptions = new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithOptimizationLevel(options.OptimizationLevel)
            .WithAllowUnsafe(options.AllowUnsafe)
            .WithNullableContextOptions(options.NullableContext)
            .WithWarningLevel(options.WarningLevel);

        var compilation = CSharpCompilation.Create(
            options.AssemblyNamePrefix + contentHash[..16],
            trees,
            references,
            compilationOptions);

        // 先执行基于 SemanticModel 的严格安全白名单扫描，违规源码绝不 Emit 或写入磁盘缓存。
        var safetyViolations = ScriptSafetyScanner.Scan(compilation, options.SafetyPolicy, cancellationToken);
        if (safetyViolations.Count > 0)
        {
            return new RoslynScriptCompileResult(
                success: false,
                fromCache: false,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sortedSources.Length,
                loadContext: null,
                assembly: null,
                diagnostics: safetyViolations,
                errorSummary: FormatDiagnosticSummary(safetyViolations[0]),
                cacheDllPath: cacheDllPath);
        }

        using var peStream = new MemoryStream();
        using var pdbStream = new MemoryStream();
        var emitOptions = new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb);
        var emitResult = compilation.Emit(peStream, pdbStream, options: emitOptions, cancellationToken: cancellationToken);

        var diagnostics = new List<ScriptDiagnostic>();
        ScriptDiagnostic? firstError = null;
        for (var i = 0; i < emitResult.Diagnostics.Length; i++)
        {
            var d = emitResult.Diagnostics[i];
            if (d.Severity is not (DiagnosticSeverity.Error or DiagnosticSeverity.Warning))
                continue;

            var converted = ToDiagnostic(d);
            diagnostics.Add(converted);
            if (d.Severity == DiagnosticSeverity.Error && firstError is null)
                firstError = converted;
        }

        if (!emitResult.Success || firstError is not null)
        {
            var summary = firstError is not null
                ? FormatDiagnosticSummary(firstError)
                : "Roslyn emit failed with unspecified error.";
            return new RoslynScriptCompileResult(
                success: false,
                fromCache: false,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sortedSources.Length,
                loadContext: null,
                assembly: null,
                diagnostics: diagnostics,
                errorSummary: summary,
                cacheDllPath: cacheDllPath);
        }

        var dllBytes = peStream.ToArray();
        var pdbBytes = pdbStream.ToArray();
        TryWriteCacheAtomic(cacheDirectory, cacheDllPath, cachePdbPath, cacheShaPath, dllBytes, pdbBytes);

        var alc = new CollectibleScriptLoadContext(alcName, options.ExtraSharedAssemblies, denyCoreAssembly: true);
        try
        {
            peStream.Position = 0;
            pdbStream.Position = 0;
            var assembly = alc.LoadFromStream(peStream, pdbStream);

            return new RoslynScriptCompileResult(
                success: true,
                fromCache: false,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sortedSources.Length,
                loadContext: alc,
                assembly: assembly,
                diagnostics: diagnostics,
                errorSummary: null,
                cacheDllPath: cacheDllPath);
        }
        catch (Exception ex)
        {
            alc.Unload();
            var diag = new ScriptDiagnostic(
                ScriptDiagnosticSeverity.Error,
                "SCRIPT-LOAD",
                $"Failed to load compiled script assembly: {ex.Message}",
                sortedSources[0].FullPath,
                1,
                1);
            diagnostics.Add(diag);
            return new RoslynScriptCompileResult(
                success: false,
                fromCache: false,
                fromNegativeCache: false,
                contentHash: contentHash,
                elapsedMs: ComputeElapsedMs(clock, startUs),
                sourceFileCount: sortedSources.Length,
                loadContext: null,
                assembly: null,
                diagnostics: diagnostics,
                errorSummary: FormatDiagnosticSummary(diag),
                cacheDllPath: cacheDllPath);
        }
    }

    private static double ComputeElapsedMs(Func<long>? clock, long startUs)
        => clock is null ? 0 : Math.Max(0L, clock() - startUs) * 0.001;

    private static ScriptDiagnostic ToDiagnostic(Diagnostic d)
    {
        var span = d.Location.GetLineSpan();
        var path = string.IsNullOrEmpty(span.Path) ? "<script>" : span.Path;
        var line = span.StartLinePosition.Line + 1;
        var col = span.StartLinePosition.Character + 1;
        var sev = d.Severity == DiagnosticSeverity.Error
            ? ScriptDiagnosticSeverity.Error
            : ScriptDiagnosticSeverity.Warning;
        return new ScriptDiagnostic(sev, d.Id, d.GetMessage(), path, line, col);
    }

    private static string FormatDiagnosticSummary(ScriptDiagnostic diag) =>
        $"{diag.Code} ({Path.GetFileName(diag.FilePath)}:{diag.Line},{diag.Column}): {diag.Message}";

    private static ScriptSource[] SortSourcesDeterministic(IReadOnlyList<ScriptSource> sources)
    {
        var copy = new ScriptSource[sources.Count];
        for (var i = 0; i < sources.Count; i++)
            copy[i] = sources[i];

        Array.Sort(copy, static (a, b) =>
        {
            var normA = NormalizeRelativePath(a.RelativePath);
            var normB = NormalizeRelativePath(b.RelativePath);
            var cmp = StringComparer.OrdinalIgnoreCase.Compare(normA, normB);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(normA, normB);
        });
        return copy;
    }

    private static string NormalizeRelativePath(string path) =>
        string.IsNullOrEmpty(path) ? string.Empty : path.Replace('\\', '/');

    private static void TryWriteCacheAtomic(
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        byte[] dllBytes,
        byte[] pdbBytes)
    {
        string? tmpDll = null;
        string? tmpPdb = null;
        string? tmpSha = null;
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            tmpDll = cacheDllPath + suffix;
            tmpPdb = cachePdbPath + suffix;
            tmpSha = cacheShaPath + suffix;

            var shaHex = Convert.ToHexStringLower(SHA256.HashData(dllBytes));
            File.WriteAllBytes(tmpDll, dllBytes);
            File.WriteAllBytes(tmpPdb, pdbBytes);
            File.WriteAllText(tmpSha, shaHex, Encoding.ASCII);

            // .sha256 作为最终提交标记，确保 .dll 与 .pdb 完整落盘后才允许缓存命中。
            File.Move(tmpDll, cacheDllPath, overwrite: true);
            tmpDll = null;
            File.Move(tmpPdb, cachePdbPath, overwrite: true);
            tmpPdb = null;
            File.Move(tmpSha, cacheShaPath, overwrite: true);
            tmpSha = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 磁盘缓存写盘失败不影响当前内存编译产物的正常使用。
        }
        finally
        {
            TryDeleteTempFile(tmpDll);
            TryDeleteTempFile(tmpPdb);
            TryDeleteTempFile(tmpSha);
        }
    }

    private static void TryDeleteTempFile(string? path)
    {
        if (path is null)
            return;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理临时文件失败不影响主流程。
        }
    }

    private static void AppendAssemblyMvid(IncrementalHash sha, Assembly assembly)
    {
        try
        {
            AppendLengthPrefixedUtf8(sha, assembly.ManifestModule.ModuleVersionId.ToString("N"));
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
        {
            // 动态或无 MVID 程序集跳过。
        }
    }

    private static void AppendLengthPrefixedUtf8(IncrementalHash hash, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Span<byte> lenBytes = stackalloc byte[4];
        BitConverter.TryWriteBytes(lenBytes, bytes.Length);
        hash.AppendData(lenBytes);
        hash.AppendData(bytes);
    }
}
