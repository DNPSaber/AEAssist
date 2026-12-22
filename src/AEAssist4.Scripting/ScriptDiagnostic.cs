namespace AEAssist4.Scripting;

/// <summary>通用 Roslyn 脚本编译或安全扫描诊断级别。</summary>
public enum ScriptDiagnosticSeverity : byte
{
    /// <summary>信息。</summary>
    Info = 0,

    /// <summary>警告。</summary>
    Warning = 1,

    /// <summary>错误（阻断编译或加载）。</summary>
    Error = 2,
}

/// <summary>待编译的单个 C# 源码文件描述。</summary>
public readonly record struct ScriptSource(
    string RelativePath,
    string FullPath,
    string SourceText);

/// <summary>通用 Roslyn 脚本编译或安全扫描诊断条目。</summary>
public sealed record ScriptDiagnostic(
    ScriptDiagnosticSeverity Severity,
    string Code,
    string Message,
    string FilePath,
    int Line,
    int Column)
{
    /// <summary>格式化为标准 <c>file(line,col): severity code: message</c> 文本。</summary>
    public override string ToString() =>
        $"{FilePath}({Line},{Column}): {Severity.ToString().ToLowerInvariant()} {Code}: {Message}";
}

/// <summary>通用按需 Roslyn 编译、磁盘缓存装载与负缓存查询结果。</summary>
public sealed class RoslynScriptCompileResult
{
    /// <summary>构造通用 Roslyn 脚本编译结果。</summary>
    public RoslynScriptCompileResult(
        bool success,
        bool fromCache,
        bool fromNegativeCache,
        string contentHash,
        double elapsedMs,
        int sourceFileCount,
        CollectibleScriptLoadContext? loadContext,
        System.Reflection.Assembly? assembly,
        IReadOnlyList<ScriptDiagnostic> diagnostics,
        string? errorSummary = null,
        string? cacheDllPath = null)
    {
        Success = success;
        FromCache = fromCache;
        FromNegativeCache = fromNegativeCache;
        ContentHash = contentHash;
        ElapsedMs = elapsedMs;
        SourceFileCount = sourceFileCount;
        LoadContext = loadContext;
        Assembly = assembly;
        Diagnostics = diagnostics;
        ErrorSummary = errorSummary;
        CacheDllPath = cacheDllPath;
    }

    /// <summary>是否编译或加载成功。</summary>
    public bool Success { get; }

    /// <summary>是否直接命中内容哈希磁盘缓存。</summary>
    public bool FromCache { get; }

    /// <summary>是否命中内存负缓存（0ms O(1) 返回已锁存失败诊断，未重复调用 Roslyn）。</summary>
    public bool FromNegativeCache { get; }

    /// <summary>内容指纹哈希（64 位小写 SHA-256）。</summary>
    public string ContentHash { get; }

    /// <summary>本次编译或缓存装载耗时（毫秒；未注入时钟时为 0）。</summary>
    public double ElapsedMs { get; }

    /// <summary>参与本次编译的源码文件数量。</summary>
    public int SourceFileCount { get; }

    /// <summary>可回收程序集加载上下文（成功时非空，由调用方负责 <see cref="System.Runtime.Loader.AssemblyLoadContext.Unload"/>）。</summary>
    public CollectibleScriptLoadContext? LoadContext { get; }

    /// <summary>装载后的程序集实例（成功时非空）。</summary>
    public System.Reflection.Assembly? Assembly { get; }

    /// <summary>安全扫描与编译器诊断列表。</summary>
    public IReadOnlyList<ScriptDiagnostic> Diagnostics { get; }

    /// <summary>首个错误摘要（成功时为 null）。</summary>
    public string? ErrorSummary { get; }

    /// <summary>对应磁盘缓存 DLL 路径。</summary>
    public string? CacheDllPath { get; }

    /// <summary>将当前失败结果包装为负缓存命中结果（零额外诊断分配）。</summary>
    internal RoslynScriptCompileResult AsNegativeCacheHit() => new(
        success: false,
        fromCache: false,
        fromNegativeCache: true,
        contentHash: ContentHash,
        elapsedMs: 0,
        sourceFileCount: SourceFileCount,
        loadContext: null,
        assembly: null,
        diagnostics: Diagnostics,
        errorSummary: ErrorSummary,
        cacheDllPath: CacheDllPath);
}
