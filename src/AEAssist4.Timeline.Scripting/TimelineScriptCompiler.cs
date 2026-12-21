using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

namespace AEAssist4.Timeline.Scripting;

/// <summary>
/// 时间轴 C# 脚本编译器与内容哈希磁盘缓存管理器：
/// 按 <c>SHA256(入口规则版本 + 形状规则版本 + Contracts/Jobs/Scripting/Roslyn 与宿主 Core/非 TPA 已加载程序集 MVID + 源码)</c> 在
/// <c>Timelines/.cache/{hash}.dll</c>、<c>.pdb</c> 与 <c>.meta.json</c> 原子落盘缓存，命中时以流式读取加载进可回收
/// <see cref="TimelineScriptLoadContext"/>，永不锁定磁盘 DLL。
/// </summary>
public static class TimelineScriptCompiler
{
    private static readonly CSharpParseOptions ParseOptions =
        CSharpParseOptions.Default.WithLanguageVersion(LanguageVersion.Latest);

    private static readonly CSharpCompilationOptions CompilationOptions =
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
            .WithOptimizationLevel(OptimizationLevel.Release)
            .WithAllowUnsafe(true)
            .WithWarningLevel(4);

    private static readonly JsonSerializerOptions MetadataJsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>计算给定源码集合的内容指纹哈希（64 位小写十六进制 SHA-256）。</summary>
    public static string ComputeSourceHash(IReadOnlyList<TimelineScriptSource> sources, TimelineScriptKind kind = TimelineScriptKind.Job)
        => ComputeSourceHash(sources, kind, assemblyMvidSelector: null, loadedDomainAssemblies: null);

    /// <summary>计算给定源码集合的内容指纹哈希（64 位小写十六进制 SHA-256），支持注入程序集 MVID 选择器。</summary>
    public static string ComputeSourceHash(
        IReadOnlyList<TimelineScriptSource> sources,
        TimelineScriptKind kind,
        Func<Assembly, Guid>? assemblyMvidSelector)
        => ComputeSourceHash(sources, kind, assemblyMvidSelector, loadedDomainAssemblies: null);

    /// <summary>计算给定源码集合的内容指纹哈希（64 位小写十六进制 SHA-256），支持注入程序集 MVID 选择器与显式域程序集集合。</summary>
    public static string ComputeSourceHash(
        IReadOnlyList<TimelineScriptSource> sources,
        TimelineScriptKind kind,
        Func<Assembly, Guid>? assemblyMvidSelector,
        IReadOnlyList<Assembly>? loadedDomainAssemblies)
    {
        ArgumentNullException.ThrowIfNull(sources);

        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        AppendLengthPrefixedUtf8(sha, TimelineScriptEntryAnalyzer.EntryRuleVersion);
        AppendLengthPrefixedUtf8(sha, TimelineScriptShapeAnalyzer.ShapeRuleVersion);
        if (kind != TimelineScriptKind.Job)
            AppendLengthPrefixedUtf8(sha, "kind:encounter");
        AppendAssemblyMvid(sha, typeof(ITimelineJobScript).Assembly, assemblyMvidSelector);
        AppendAssemblyMvid(sha, typeof(IJobDefinition).Assembly, assemblyMvidSelector);
        AppendAssemblyMvid(sha, typeof(TimelineScriptCompiler).Assembly, assemblyMvidSelector);
        AppendAssemblyMvid(sha, typeof(CSharpCompilation).Assembly, assemblyMvidSelector);

        var domainEntries = loadedDomainAssemblies is not null
            ? TimelineScriptMetadataReferences.NormalizeExplicitHashDomainAssemblies(loadedDomainAssemblies)
            : TimelineScriptMetadataReferences.CollectHashDomainAssemblies();
        for (var i = 0; i < domainEntries.Count; i++)
        {
            var entry = domainEntries[i];
            if (entry.Assembly is not null)
            {
                if (TryGetModuleVersionId(entry.Assembly, assemblyMvidSelector, out var mvid))
                {
                    AppendLengthPrefixedUtf8(sha, entry.FullName);
                    AppendLengthPrefixedUtf8(sha, mvid.ToString("N"));
                }
            }
            else
            {
                AppendLengthPrefixedUtf8(sha, entry.FullName);
                AppendLengthPrefixedUtf8(sha, entry.FallbackMvid.ToString("N"));
            }
        }

        for (var i = 0; i < sources.Count; i++)
        {
            AppendLengthPrefixedUtf8(sha, sources[i].RelativePath);
            AppendLengthPrefixedUtf8(sha, sources[i].SourceText);
        }

        return Convert.ToHexStringLower(sha.GetHashAndReset());
    }

    /// <summary>编译或从内容哈希缓存加载一组职业时间轴 C# 脚本。</summary>
    public static TimelineScriptCompileResult CompileOrLoadFromCache(
        IReadOnlyList<TimelineScriptSource> sources,
        string cacheDirectory,
        string? coreAssemblyDirectory = null,
        bool bypassCache = false,
        Func<Assembly, string>? assemblyLocationSelector = null,
        CancellationToken cancellationToken = default)
        => CompileOrLoadFromCache(
            sources,
            cacheDirectory,
            TimelineScriptKind.Job,
            coreAssemblyDirectory,
            bypassCache,
            assemblyLocationSelector,
            cancellationToken);

    /// <summary>按指定脚本种类编译或从内容哈希缓存加载一组时间轴 C# 脚本。</summary>
    public static TimelineScriptCompileResult CompileOrLoadFromCache(
        IReadOnlyList<TimelineScriptSource> sources,
        string cacheDirectory,
        TimelineScriptKind kind,
        string? coreAssemblyDirectory = null,
        bool bypassCache = false,
        Func<Assembly, string>? assemblyLocationSelector = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sources);
        if (sources.Count == 0)
            throw new ArgumentException("At least one script source is required.", nameof(sources));
        if (string.IsNullOrWhiteSpace(cacheDirectory))
            throw new ArgumentException("Cache directory is required.", nameof(cacheDirectory));

        cancellationToken.ThrowIfCancellationRequested();

        var sourceHash = ComputeSourceHash(sources, kind);
        var cacheDllPath = Path.Combine(cacheDirectory, sourceHash + ".dll");
        var cachePdbPath = Path.Combine(cacheDirectory, sourceHash + ".pdb");
        var cacheShaPath = cacheDllPath + ".sha256";
        var cacheMetaPath = Path.Combine(cacheDirectory, sourceHash + ".meta.json");
        var cacheMetaShaPath = cacheMetaPath + ".sha256";
        var relativePaths = CollectRelativePaths(sources);

        if (!bypassCache && File.Exists(cacheDllPath) && File.Exists(cacheShaPath))
        {
            var cacheResult = TryLoadFromCache(
                sources,
                kind,
                cacheDirectory,
                cacheDllPath,
                cachePdbPath,
                cacheShaPath,
                cacheMetaPath,
                cacheMetaShaPath,
                sourceHash,
                relativePaths,
                coreAssemblyDirectory,
                assemblyLocationSelector,
                cancellationToken);
            if (cacheResult is not null)
                return cacheResult;
        }

        return CompileFresh(
            sources,
            kind,
            cacheDirectory,
            cacheDllPath,
            cachePdbPath,
            cacheShaPath,
            cacheMetaPath,
            cacheMetaShaPath,
            sourceHash,
            relativePaths,
            coreAssemblyDirectory,
            assemblyLocationSelector,
            cancellationToken);
    }

    private static TimelineScriptCompileResult? TryLoadFromCache(
        IReadOnlyList<TimelineScriptSource> sources,
        TimelineScriptKind kind,
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        string cacheMetaPath,
        string cacheMetaShaPath,
        string sourceHash,
        string[] relativePaths,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        byte[] dllBytes;
        byte[]? pdbBytes;
        try
        {
            if (!File.Exists(cacheShaPath))
                return null;

            var expectedSha256 = File.ReadAllText(cacheShaPath, Encoding.UTF8).Trim();
            if (expectedSha256.Length != 64)
                return null;

            dllBytes = File.ReadAllBytes(cacheDllPath);
            var actualSha256 = Convert.ToHexStringLower(SHA256.HashData(dllBytes));
            if (!string.Equals(expectedSha256, actualSha256, StringComparison.OrdinalIgnoreCase))
                return null;

            pdbBytes = File.Exists(cachePdbPath) ? File.ReadAllBytes(cachePdbPath) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return null;
        }

        cancellationToken.ThrowIfCancellationRequested();

        var alc = new TimelineScriptLoadContext("TimelineScript-" + sourceHash[..12]);
        try
        {
            using var peStream = new MemoryStream(dllBytes, writable: false);
            using var pdbStream = pdbBytes is not null ? new MemoryStream(pdbBytes, writable: false) : null;
            var assembly = pdbStream is not null
                ? alc.LoadFromStream(peStream, pdbStream)
                : alc.LoadFromStream(peStream);

            var classNames = DiscoverScriptClassNames(assembly, kind);
            if (classNames.Length == 0)
            {
                alc.Unload();
                return null;
            }

            var staticMetadata = TryReadStaticMetadata(cacheMetaPath, cacheMetaShaPath);
            if (staticMetadata is null)
            {
                staticMetadata = RecomputeStaticMetadata(
                    sources,
                    classNames,
                    sourceHash,
                    kind,
                    coreAssemblyDirectory,
                    assemblyLocationSelector,
                    cancellationToken);
                if (staticMetadata is null)
                {
                    alc.Unload();
                    return null;
                }

                TryWriteMetaAtomic(cacheDirectory, cacheMetaPath, cacheMetaShaPath, SerializeStaticMetadata(staticMetadata));
            }

            var (jobInstances, encounterInstances) = InstantiateScripts(assembly, classNames, kind, cacheDllPath, cancellationToken, out var initError);
            if (initError is not null)
            {
                alc.Unload();
                return new TimelineScriptCompileResult(false, null, [initError], sourceHash, FromCache: true);
            }

            var metadata = new TimelineScriptMetadata(sourceHash, relativePaths, classNames);
            var compiled = new CompiledTimelineScript(kind, alc, jobInstances, encounterInstances, metadata, staticMetadata, [], cacheDllPath, fromCache: true);
            return new TimelineScriptCompileResult(true, compiled, [], sourceHash, FromCache: true);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            alc.Unload();
            throw;
        }
        catch (Exception ex)
        {
            alc.Unload();
            var diag = new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "SCRIPT-INIT",
                $"Cached script assembly initialization failed: {ex.Message}",
                cacheDllPath,
                1,
                1);
            return new TimelineScriptCompileResult(false, null, [diag], sourceHash, FromCache: true);
        }
    }

    private static TimelineScriptCompileResult CompileFresh(
        IReadOnlyList<TimelineScriptSource> sources,
        TimelineScriptKind kind,
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        string cacheMetaPath,
        string cacheMetaShaPath,
        string sourceHash,
        string[] relativePaths,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        IReadOnlyList<MetadataReference> references;
        try
        {
            references = TimelineScriptMetadataReferences.Resolve(coreAssemblyDirectory, assemblyLocationSelector);
        }
        catch (Exception ex)
        {
            var refDiag = new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "SCRIPT-REF",
                $"Failed to resolve script metadata references: {ex.Message}",
                sources[0].FullPath,
                1,
                1);
            return new TimelineScriptCompileResult(false, null, [refDiag], sourceHash, FromCache: false);
        }

        var compilation = CreateCompilation(sources, sourceHash, references, cancellationToken);

        var diagnostics = new List<TimelineScriptDiagnostic>();
        var roslynDiagnostics = compilation.GetDiagnostics(cancellationToken);
        for (var i = 0; i < roslynDiagnostics.Length; i++)
        {
            var d = roslynDiagnostics[i];
            if (d.Severity is DiagnosticSeverity.Error or DiagnosticSeverity.Warning)
                diagnostics.Add(ToScriptDiagnostic(d));
        }

        var (entryDiagnostics, classNames) = TimelineScriptEntryAnalyzer.Analyze(compilation, kind, cancellationToken);
        diagnostics.AddRange(entryDiagnostics);

        var pathMap = BuildPathMap(sources);
        var (shapeDiagnostics, staticMetadata) = TimelineScriptShapeAnalyzer.Analyze(
            compilation,
            classNames,
            kind,
            pathMap,
            cancellationToken);
        diagnostics.AddRange(shapeDiagnostics);

        if (HasErrors(diagnostics))
            return new TimelineScriptCompileResult(false, null, diagnostics, sourceHash, FromCache: false);

        using var peStream = new MemoryStream();
        using var pdbStream = new MemoryStream();
        var emitOptions = new EmitOptions(debugInformationFormat: DebugInformationFormat.PortablePdb);
        var emitResult = compilation.Emit(
            peStream,
            pdbStream,
            options: emitOptions,
            cancellationToken: cancellationToken);

        for (var i = 0; i < emitResult.Diagnostics.Length; i++)
        {
            var d = emitResult.Diagnostics[i];
            if (d.Severity == DiagnosticSeverity.Error)
                diagnostics.Add(ToScriptDiagnostic(d));
        }

        if (!emitResult.Success || HasErrors(diagnostics))
            return new TimelineScriptCompileResult(false, null, diagnostics, sourceHash, FromCache: false);

        cancellationToken.ThrowIfCancellationRequested();

        var dllBytes = peStream.ToArray();
        var pdbBytes = pdbStream.ToArray();
        var metaBytes = SerializeStaticMetadata(staticMetadata);
        TryWriteCacheAtomic(
            cacheDirectory,
            cacheDllPath,
            cachePdbPath,
            cacheShaPath,
            cacheMetaPath,
            cacheMetaShaPath,
            dllBytes,
            pdbBytes,
            metaBytes);

        var alc = new TimelineScriptLoadContext("TimelineScript-" + sourceHash[..12]);
        try
        {
            peStream.Position = 0;
            pdbStream.Position = 0;
            var assembly = alc.LoadFromStream(peStream, pdbStream);

            var classNameArray = classNames.ToArray();
            Array.Sort(classNameArray, StringComparer.Ordinal);
            var (jobInstances, encounterInstances) = InstantiateScripts(assembly, classNameArray, kind, sources[0].FullPath, cancellationToken, out var initError);
            if (initError is not null)
            {
                alc.Unload();
                diagnostics.Add(initError);
                return new TimelineScriptCompileResult(false, null, diagnostics, sourceHash, FromCache: false);
            }

            var warnings = CollectWarnings(diagnostics);
            var metadata = new TimelineScriptMetadata(sourceHash, relativePaths, classNameArray);
            var compiled = new CompiledTimelineScript(kind, alc, jobInstances, encounterInstances, metadata, staticMetadata, warnings, cacheDllPath, fromCache: false);
            return new TimelineScriptCompileResult(true, compiled, diagnostics, sourceHash, FromCache: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            alc.Unload();
            throw;
        }
        catch (Exception ex)
        {
            alc.Unload();
            diagnostics.Add(new TimelineScriptDiagnostic(
                TimelineScriptDiagnosticSeverity.Error,
                "SCRIPT-INIT",
                $"Failed to load compiled script assembly: {ex.Message}",
                sources[0].FullPath,
                1,
                1));
            return new TimelineScriptCompileResult(false, null, diagnostics, sourceHash, FromCache: false);
        }
    }

    private static CSharpCompilation CreateCompilation(
        IReadOnlyList<TimelineScriptSource> sources,
        string sourceHash,
        IReadOnlyList<MetadataReference> references,
        CancellationToken cancellationToken)
    {
        var syntaxTrees = new SyntaxTree[sources.Count];
        for (var i = 0; i < sources.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var src = sources[i];
            syntaxTrees[i] = CSharpSyntaxTree.ParseText(
                src.SourceText,
                ParseOptions,
                src.FullPath,
                Encoding.UTF8,
                cancellationToken);
        }

        var assemblyName = "TimelineScript_" + sourceHash[..16];
        return CSharpCompilation.Create(assemblyName, syntaxTrees, references, CompilationOptions);
    }

    private static TimelineScriptStaticMetadata? RecomputeStaticMetadata(
        IReadOnlyList<TimelineScriptSource> sources,
        string[] classNames,
        string sourceHash,
        TimelineScriptKind kind,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector,
        CancellationToken cancellationToken)
    {
        try
        {
            var references = TimelineScriptMetadataReferences.Resolve(coreAssemblyDirectory, assemblyLocationSelector);
            var compilation = CreateCompilation(sources, sourceHash, references, cancellationToken);
            var (shapeDiags, staticMeta) = TimelineScriptShapeAnalyzer.Analyze(
                compilation,
                classNames,
                kind,
                BuildPathMap(sources),
                cancellationToken);
            for (var i = 0; i < shapeDiags.Count; i++)
            {
                if (shapeDiags[i].Severity == TimelineScriptDiagnosticSeverity.Error)
                    return null;
            }
            return staticMeta;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return null;
        }
    }

    private static TimelineScriptStaticMetadata? TryReadStaticMetadata(string cacheMetaPath, string cacheMetaShaPath)
    {
        try
        {
            if (!File.Exists(cacheMetaPath) || !File.Exists(cacheMetaShaPath))
                return null;

            var expectedSha256 = File.ReadAllText(cacheMetaShaPath, Encoding.UTF8).Trim();
            if (expectedSha256.Length != 64)
                return null;

            var metaBytes = File.ReadAllBytes(cacheMetaPath);
            var actualSha256 = Convert.ToHexStringLower(SHA256.HashData(metaBytes));
            if (!string.Equals(expectedSha256, actualSha256, StringComparison.OrdinalIgnoreCase))
                return null;

            return JsonSerializer.Deserialize<TimelineScriptStaticMetadata>(metaBytes, MetadataJsonOptions);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static byte[] SerializeStaticMetadata(TimelineScriptStaticMetadata metadata)
        => JsonSerializer.SerializeToUtf8Bytes(metadata, MetadataJsonOptions);

    private static Dictionary<string, string> BuildPathMap(IReadOnlyList<TimelineScriptSource> sources)
    {
        var map = new Dictionary<string, string>(sources.Count, StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < sources.Count; i++)
        {
            var normalizedRel = sources[i].RelativePath.Replace('\\', '/');
            map[sources[i].FullPath] = normalizedRel;
        }
        return map;
    }

    private static string[] DiscoverScriptClassNames(Assembly assembly, TimelineScriptKind kind)
    {
        var exported = assembly.GetExportedTypes();
        var list = new List<string>();
        var scriptType = kind == TimelineScriptKind.Encounter
            ? typeof(ITimelineEncounterScript)
            : typeof(ITimelineJobScript);
        for (var i = 0; i < exported.Length; i++)
        {
            var type = exported[i];
            if (type.IsClass && !type.IsAbstract && !type.IsGenericTypeDefinition
                && scriptType.IsAssignableFrom(type)
                && type.GetConstructor(Type.EmptyTypes) is not null
                && type.FullName is { } fullName)
            {
                list.Add(fullName);
            }
        }
        list.Sort(StringComparer.Ordinal);
        return list.ToArray();
    }

    private static (ITimelineJobScript[] JobScripts, ITimelineEncounterScript[] EncounterScripts) InstantiateScripts(
        Assembly assembly,
        string[] classNames,
        TimelineScriptKind kind,
        string diagnosticPath,
        CancellationToken cancellationToken,
        out TimelineScriptDiagnostic? error)
    {
        var jobInstances = kind == TimelineScriptKind.Job ? new ITimelineJobScript[classNames.Length] : [];
        var encounterInstances = kind == TimelineScriptKind.Encounter ? new ITimelineEncounterScript[classNames.Length] : [];
        for (var i = 0; i < classNames.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var className = classNames[i];
            try
            {
                var type = assembly.GetType(className, throwOnError: true)!;
                var created = Activator.CreateInstance(type);
                if (kind == TimelineScriptKind.Encounter)
                {
                    if (created is not ITimelineEncounterScript encounterInstance)
                    {
                        error = new TimelineScriptDiagnostic(
                            TimelineScriptDiagnosticSeverity.Error,
                            "SCRIPT-INIT",
                            $"Class '{className}' does not implement ITimelineEncounterScript.",
                            diagnosticPath,
                            1,
                            1);
                        return ([], []);
                    }
                    encounterInstances[i] = encounterInstance;
                }
                else
                {
                    if (created is not ITimelineJobScript jobInstance)
                    {
                        error = new TimelineScriptDiagnostic(
                            TimelineScriptDiagnosticSeverity.Error,
                            "SCRIPT-INIT",
                            $"Class '{className}' does not implement ITimelineJobScript.",
                            diagnosticPath,
                            1,
                            1);
                        return ([], []);
                    }
                    jobInstances[i] = jobInstance;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                var inner = ex is TargetInvocationException tie && tie.InnerException is not null ? tie.InnerException : ex;
                error = new TimelineScriptDiagnostic(
                    TimelineScriptDiagnosticSeverity.Error,
                    "SCRIPT-INIT",
                    $"Script '{className}' constructor threw {inner.GetType().Name}: {inner.Message}",
                    diagnosticPath,
                    1,
                    1);
                return ([], []);
            }
        }

        error = null;
        return (jobInstances, encounterInstances);
    }

    private static void TryWriteCacheAtomic(
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        string cacheMetaPath,
        string cacheMetaShaPath,
        byte[] dllBytes,
        byte[] pdbBytes,
        byte[] metaBytes)
    {
        string? tmpDll = null;
        string? tmpPdb = null;
        string? tmpSha = null;
        string? tmpMeta = null;
        string? tmpMetaSha = null;
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            tmpDll = cacheDllPath + suffix;
            tmpPdb = cachePdbPath + suffix;
            tmpSha = cacheShaPath + suffix;
            tmpMeta = cacheMetaPath + suffix;
            tmpMetaSha = cacheMetaShaPath + suffix;
            var dllSha256Hex = Convert.ToHexStringLower(SHA256.HashData(dllBytes));
            var metaSha256Hex = Convert.ToHexStringLower(SHA256.HashData(metaBytes));

            File.WriteAllBytes(tmpDll, dllBytes);
            File.WriteAllBytes(tmpPdb, pdbBytes);
            File.WriteAllText(tmpSha, dllSha256Hex, Encoding.ASCII);
            File.WriteAllBytes(tmpMeta, metaBytes);
            File.WriteAllText(tmpMetaSha, metaSha256Hex, Encoding.ASCII);

            // .dll.sha256 作为最终提交标记，确保 .meta.json 及其校验先于缓存被命中前落盘。
            File.Move(tmpDll, cacheDllPath, overwrite: true);
            tmpDll = null;
            File.Move(tmpPdb, cachePdbPath, overwrite: true);
            tmpPdb = null;
            File.Move(tmpMeta, cacheMetaPath, overwrite: true);
            tmpMeta = null;
            File.Move(tmpMetaSha, cacheMetaShaPath, overwrite: true);
            tmpMetaSha = null;
            File.Move(tmpSha, cacheShaPath, overwrite: true);
            tmpSha = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 缓存落盘失败不影响内存中的编译产物执行。
        }
        finally
        {
            TryDeleteTempFile(tmpDll);
            TryDeleteTempFile(tmpPdb);
            TryDeleteTempFile(tmpMeta);
            TryDeleteTempFile(tmpMetaSha);
            TryDeleteTempFile(tmpSha);
        }
    }

    private static void TryWriteMetaAtomic(
        string cacheDirectory,
        string cacheMetaPath,
        string cacheMetaShaPath,
        byte[] metaBytes)
    {
        string? tmpMeta = null;
        string? tmpMetaSha = null;
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            tmpMeta = cacheMetaPath + suffix;
            tmpMetaSha = cacheMetaShaPath + suffix;
            var metaSha256Hex = Convert.ToHexStringLower(SHA256.HashData(metaBytes));

            File.WriteAllBytes(tmpMeta, metaBytes);
            File.WriteAllText(tmpMetaSha, metaSha256Hex, Encoding.ASCII);

            File.Move(tmpMeta, cacheMetaPath, overwrite: true);
            tmpMeta = null;
            File.Move(tmpMetaSha, cacheMetaShaPath, overwrite: true);
            tmpMetaSha = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 缓存回写失败不影响当前装载结果。
        }
        finally
        {
            TryDeleteTempFile(tmpMeta);
            TryDeleteTempFile(tmpMetaSha);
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

    private static TimelineScriptDiagnostic ToScriptDiagnostic(Diagnostic diagnostic)
    {
        var span = diagnostic.Location.GetLineSpan();
        var filePath = string.IsNullOrEmpty(span.Path) ? "<script>" : span.Path;
        var line = span.StartLinePosition.Line + 1;
        var column = span.StartLinePosition.Character + 1;
        var severity = diagnostic.Severity == DiagnosticSeverity.Error
            ? TimelineScriptDiagnosticSeverity.Error
            : TimelineScriptDiagnosticSeverity.Warning;
        return new TimelineScriptDiagnostic(severity, diagnostic.Id, diagnostic.GetMessage(), filePath, line, column);
    }

    private static bool HasErrors(List<TimelineScriptDiagnostic> diagnostics)
    {
        for (var i = 0; i < diagnostics.Count; i++)
        {
            if (diagnostics[i].Severity == TimelineScriptDiagnosticSeverity.Error)
                return true;
        }
        return false;
    }

    private static TimelineScriptDiagnostic[] CollectWarnings(List<TimelineScriptDiagnostic> diagnostics)
    {
        var count = 0;
        for (var i = 0; i < diagnostics.Count; i++)
        {
            if (diagnostics[i].Severity == TimelineScriptDiagnosticSeverity.Warning)
                count++;
        }

        if (count == 0)
            return [];

        var warnings = new TimelineScriptDiagnostic[count];
        var cursor = 0;
        for (var i = 0; i < diagnostics.Count; i++)
        {
            if (diagnostics[i].Severity == TimelineScriptDiagnosticSeverity.Warning)
                warnings[cursor++] = diagnostics[i];
        }
        return warnings;
    }

    private static string[] CollectRelativePaths(IReadOnlyList<TimelineScriptSource> sources)
    {
        var paths = new string[sources.Count];
        for (var i = 0; i < sources.Count; i++)
            paths[i] = sources[i].RelativePath;
        return paths;
    }

    private static void AppendAssemblyMvid(IncrementalHash sha, Assembly assembly, Func<Assembly, Guid>? assemblyMvidSelector)
    {
        if (TryGetModuleVersionId(assembly, assemblyMvidSelector, out var mvid))
            AppendLengthPrefixedUtf8(sha, mvid.ToString("N"));
    }

    private static bool TryGetModuleVersionId(Assembly assembly, Func<Assembly, Guid>? assemblyMvidSelector, out Guid mvid)
    {
        if (assemblyMvidSelector is not null)
        {
            mvid = assemblyMvidSelector(assembly);
            return true;
        }

        try
        {
            mvid = assembly.ManifestModule.ModuleVersionId;
            return true;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
        {
            mvid = Guid.Empty;
            return false;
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
