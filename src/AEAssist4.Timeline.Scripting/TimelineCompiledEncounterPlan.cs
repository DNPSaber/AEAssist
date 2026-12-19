using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Scripting;

/// <summary>副本感知脚本声明的受控字符串变量及其默认值与允许值域。</summary>
public sealed record TimelineDeclaredVariable(
    string Name,
    string DefaultValue,
    IReadOnlyList<string> AllowedValues,
    TimelineSourceSpan SourceSpan);

/// <summary>副本感知监听链的终端动作种类。</summary>
public enum TimelineEncounterSensorActionKind : byte
{
    /// <summary>直接将已声明变量设为常量值（<c>SetVariable</c>）。</summary>
    SetVariable = 0,

    /// <summary>执行方法组感知回调（<c>Observe</c>）。</summary>
    Observe = 1,
}

/// <summary>
/// 从 <see cref="ITimelineEncounterScript.Configure"/> 提取并配对静态元数据后的单条副本感知监听项。
/// </summary>
public sealed record TimelineCompiledEncounterSensor(
    int Index,
    string ScriptClassName,
    TimelineWatchKind Kind,
    string PhaseId,
    TimelineSourceSpan SourceSpan,
    string? Note,
    uint StatusId,
    TimelineStatusScope StatusScope,
    int MinStacks,
    long MinRemainingMs,
    uint CastActionId,
    TimelineCastStage CastStage,
    int Occurrence,
    CombatEventKind EventKind,
    uint CombatEventActionId,
    uint? ActorDataId,
    TimelineEncounterSensorActionKind ActionKind,
    string? VariableName,
    string? VariableValue,
    TimelineEncounterSensorCallback? ObserveCallback,
    TimelineSourceSpan? HandlerMethodSpan,
    ExtractedHandlerEffects? HandlerEffects)
{
    /// <summary>可选多语言作者说明映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? NoteI18n { get; init; }

    /// <summary>按指定语言解析感知说明文本，缺失时依次回退 <c>en</c>、<c>zh-CN</c> 与 <see cref="Note"/>。</summary>
    public string GetDisplayNote(string? lang)
        => TimelineLocale.Resolve(NoteI18n, Note, lang);
}

/// <summary>
/// 从已编译 <see cref="CompiledTimelineScript"/> 确定性提取出的完整阶段感知副本感知计划。
/// </summary>
public sealed class TimelineCompiledEncounterPlan
{
    /// <summary>单个副本感知计划允许声明的变量、标志与整数状态总数上限。</summary>
    public const int MaxStateCapacity = 256;

    internal TimelineCompiledEncounterPlan(
        IReadOnlyList<string> declaredPhases,
        IReadOnlyList<TimelineDeclaredVariable> variables,
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints,
        IReadOnlyList<TimelineCompiledEncounterSensor> sensors,
        TimelineScriptStaticMetadata staticMetadata)
    {
        DeclaredPhases = declaredPhases;
        Variables = variables;
        Flags = flags;
        Ints = ints;
        Sensors = sensors;
        StaticMetadata = staticMetadata;
    }

    /// <summary>全部已声明的阶段 ID 集合（按声明顺序去重）。</summary>
    public IReadOnlyList<string> DeclaredPhases { get; }

    /// <summary>全部已声明的受控字符串变量及其允许值域。</summary>
    public IReadOnlyList<TimelineDeclaredVariable> Variables { get; }

    /// <summary>全部已声明的运行期布尔标志。</summary>
    public IReadOnlyList<TimelineDeclaredFlag> Flags { get; }

    /// <summary>全部已声明的运行期整数状态。</summary>
    public IReadOnlyList<TimelineDeclaredInt> Ints { get; }

    /// <summary>全部副本感知监听项及对应的终端动作与静态副作用元数据。</summary>
    public IReadOnlyList<TimelineCompiledEncounterSensor> Sensors { get; }

    /// <summary>来自编译期形状分析的静态元数据。</summary>
    public TimelineScriptStaticMetadata StaticMetadata { get; }
}

/// <summary>副本感知脚本计划提取与校验结果。</summary>
public sealed record TimelineEncounterPlanExtractionResult(
    bool Success,
    TimelineCompiledEncounterPlan? Plan,
    IReadOnlyList<TimelinePlanDiagnostic> Diagnostics);
