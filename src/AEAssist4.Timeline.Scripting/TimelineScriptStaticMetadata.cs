using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Scripting;

/// <summary>源码位置范围（1-based 行号与相对路径）。</summary>
public readonly record struct TimelineSourceSpan(
    string RelativePath,
    int StartLine,
    int EndLine);

/// <summary>从处理函数中静态提取的命令参数信息。</summary>
public sealed record ExtractedCommandArg(
    string Name,
    TimelineValueKind? Kind = null,
    string? ConstantValueDisplay = null);

/// <summary>从处理函数中静态提取的命令调用信息（含常量命令名与参数）。</summary>
public sealed record ExtractedCommandInvocation(
    string CommandName,
    IReadOnlyList<ExtractedCommandArg> Args);

/// <summary>从处理函数中静态提取的时间轴变量写入信息（变量名与目标值）。</summary>
public sealed record ExtractedVariableWrite(
    string Name,
    string Value);

/// <summary>从回调方法（含传递调用的私有辅助方法）中静态提取的只读/只写副作用摘要。</summary>
public sealed record ExtractedHandlerEffects(
    IReadOnlyList<ExtractedCommandInvocation> Commands,
    IReadOnlyList<string> Mutations,
    IReadOnlyList<string> Hotkeys,
    IReadOnlyList<string> FactsRead,
    IReadOnlyList<string> FlagsRead,
    IReadOnlyList<string> FlagsWritten,
    IReadOnlyList<string> IntsRead,
    IReadOnlyList<string> IntsWritten,
    bool CallsHoldBurst,
    bool CallsReleaseBurst,
    IReadOnlyList<string>? OnceGuardFlags = null,
    IReadOnlyList<string>? FlagsCleared = null,
    IReadOnlyList<string>? VariablesRead = null,
    IReadOnlyList<ExtractedVariableWrite>? VariablesWritten = null,
    IReadOnlyList<string>? OptionsRead = null)
{
    /// <summary>无副作用的空摘要实例。</summary>
    public static ExtractedHandlerEffects Empty { get; } = new(
        [],
        [],
        [],
        [],
        [],
        [],
        [],
        [],
        CallsHoldBurst: false,
        CallsReleaseBurst: false,
        OnceGuardFlags: [],
        FlagsCleared: [],
        VariablesRead: [],
        VariablesWritten: [],
        OptionsRead: []);
}

/// <summary>单个回调处理方法的源码范围与传递副作用元数据。</summary>
public sealed record TimelineHandlerStaticMetadata(
    string HandlerKey,
    TimelineSourceSpan Span,
    ExtractedHandlerEffects Effects);

/// <summary>单个时间轴脚本类的配置声明与监听注册源码范围集合。</summary>
public sealed record TimelineScriptClassStaticMetadata(
    string ClassName,
    TimelineSourceSpan? PhasesSpan,
    IReadOnlyList<TimelineSourceSpan> FlagDeclarationSpans,
    IReadOnlyList<TimelineSourceSpan> IntDeclarationSpans,
    IReadOnlyList<TimelineSourceSpan> BurstWindowSpans,
    IReadOnlyList<TimelineSourceSpan> RegistrationSpans,
    IReadOnlyList<TimelineSourceSpan>? VariableDeclarationSpans = null,
    IReadOnlyList<TimelineSourceSpan>? OptionDeclarationSpans = null);

/// <summary>整组脚本编译产物的静态形状分析元数据（可序列化为 <c>{hash}.meta.json</c> 缓存）。</summary>
public sealed record TimelineScriptStaticMetadata(
    IReadOnlyList<TimelineScriptClassStaticMetadata> Classes,
    IReadOnlyList<TimelineHandlerStaticMetadata> Handlers)
{
    /// <summary>空静态元数据。</summary>
    public static TimelineScriptStaticMetadata Empty { get; } = new([], []);
}
