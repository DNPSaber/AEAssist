namespace AEAssist4.Scripting;

/// <summary>时间轴 C# 脚本编译或安全扫描诊断级别。</summary>
public enum TimelineScriptDiagnosticSeverity : byte
{
    /// <summary>提示。</summary>
    Info = 0,

    /// <summary>警告。</summary>
    Warning = 1,

    /// <summary>错误（阻止脚本加载）。</summary>
    Error = 2,
}

/// <summary>单条时间轴 C# 脚本编译/安全诊断（含精确文件、行、列信息）。</summary>
public sealed record TimelineScriptDiagnostic(
    TimelineScriptDiagnosticSeverity Severity,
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

/// <summary>待编译的时间轴 C# 脚本源文件条目。</summary>
public sealed record TimelineScriptSource(
    string RelativePath,
    string FullPath,
    string SourceText);

/// <summary>时间轴 C# 脚本编译结果（成功时携带可卸载的 <see cref="CompiledTimelineScript"/>）。</summary>
public sealed record TimelineScriptCompileResult(
    bool Success,
    CompiledTimelineScript? Compiled,
    IReadOnlyList<TimelineScriptDiagnostic> Diagnostics,
    string SourceHash,
    bool FromCache);
