using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Timeline.Scripting;

/// <summary>计划提取与绑定校验诊断级别。</summary>
public enum TimelinePlanDiagnosticSeverity : byte
{
    /// <summary>提示。</summary>
    Info = 0,

    /// <summary>警告。</summary>
    Warning = 1,

    /// <summary>错误（阻止计划发布）。</summary>
    Error = 2,
}

/// <summary>计划提取或绑定阶段的结构化诊断信息。</summary>
public sealed record TimelinePlanDiagnostic(
    TimelinePlanDiagnosticSeverity Severity,
    string Code,
    string Message,
    string FilePath,
    int StartLine,
    int EndLine);

/// <summary>脚本监听的触发源种类。</summary>
public enum TimelineWatchKind : byte
{
    /// <summary>副本机制事件监听（<c>OnMechanic</c>）。</summary>
    Mechanic = 0,

    /// <summary>阶段进入监听（<c>OnPhaseEnter</c>）。</summary>
    PhaseEnter = 1,

    /// <summary>阶段相对时间窗监听（<c>AtPhaseTime</c>）。</summary>
    PhaseTime = 2,

    /// <summary>状态获得/满足条件监听（<c>OnStatusApplied</c>）。</summary>
    StatusApplied = 3,

    /// <summary>Boss 读条监听（<c>OnBossCast</c>）。</summary>
    BossCast = 4,

    /// <summary>实时战斗事件监听（<c>OnCombatEvent</c>）。</summary>
    CombatEvent = 5,

    /// <summary>阶段每帧监听（<c>OnPhaseFrame</c>）。</summary>
    PhaseFrame = 6,

    /// <summary>开怪倒计时监听（<c>OnCountdown</c>）。</summary>
    Countdown = 7,

    /// <summary>开怪前导初始化监听（<c>OnPullInit</c>）。</summary>
    PullInit = 8,

    /// <summary>状态移除监听（<c>OnStatusRemoved</c>）。</summary>
    StatusRemoved = 9,
}

/// <summary>脚本监听链的终端动作种类。</summary>
public enum TimelineWatchActionKind : byte
{
    /// <summary>调用 Rotation 命名命令（可选伴随 <c>Confirm</c>）。</summary>
    Command = 0,

    /// <summary>触发设置变更（<c>ApplyMutation</c>）。</summary>
    Mutation = 1,

    /// <summary>触发热键（<c>UseHotkey</c>）。</summary>
    Hotkey = 2,

    /// <summary>暂缓自动爆发（<c>HoldBurst</c>）。</summary>
    HoldBurst = 3,

    /// <summary>释放爆发暂缓（<c>ReleaseBurst</c>）。</summary>
    ReleaseBurst = 4,

    /// <summary>执行一次性方法组回调（<c>Run</c>）。</summary>
    Run = 5,

    /// <summary>执行持续轮询方法组回调（<c>Poll</c>）。</summary>
    Poll = 6,
}

/// <summary>已声明的命名命令参数值对。</summary>
public readonly record struct TimelineCommandArg(string Name, TimelineValue Value);

/// <summary>脚本声明的运行期布尔标志。</summary>
public sealed record TimelineDeclaredFlag(
    string Name,
    bool DefaultValue,
    TimelineSourceSpan SourceSpan);

/// <summary>脚本声明的运行期 64 位整数状态。</summary>
public sealed record TimelineDeclaredInt(
    string Name,
    long DefaultValue,
    TimelineSourceSpan SourceSpan);

/// <summary>脚本声明的用户可配受控策略选项及其源码位置。</summary>
public sealed record TimelineDeclaredOption(
    TimelineOptionDefinition Definition,
    TimelineSourceSpan SourceSpan)
{
    /// <summary>参数唯一键。</summary>
    public string Key => Definition.Key;

    /// <summary>参数展示标签。</summary>
    public string Label => Definition.Label;

    /// <summary>默认选项值。</summary>
    public string DefaultValue => Definition.DefaultValue;

    /// <summary>允许的可选值有序列表。</summary>
    public IReadOnlyList<string> AllowedValues => Definition.AllowedValues;

    /// <summary>可选参数说明文本。</summary>
    public string? Description => Definition.Description;
}

/// <summary>脚本声明的阶段本地爆发允许/禁止窗口。</summary>
public sealed record TimelineDeclaredBurstWindow(
    string PhaseId,
    long StartMs,
    long EndMs,
    TimelineBurstMode Mode,
    TimelineSourceSpan SourceSpan);

/// <summary>
/// 从 <see cref="ITimelineJobScript.Configure"/> 提取并配对静态元数据与机制解析结果后的单条时间轴监听项。
/// </summary>
public sealed record TimelineCompiledWatch(
    int Index,
    string ScriptClassName,
    TimelineWatchKind Kind,
    string PhaseId,
    TimelineSourceSpan SourceSpan,
    string? Note,
    string? RequestedEventId,
    uint? RequestedActionId,
    int? RequestedOccurrence,
    TimelineAnchor Anchor,
    long LeadMs,
    long WindowMs,
    string? ResolvedEventId,
    string? ResolvedPhaseId,
    long? EventOffsetMs,
    long? EventImpactMs,
    long? TriggerOffsetMs,
    bool? ResolvedEventSkippable,
    long OffsetMs,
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
    TimelineWatchActionKind ActionKind,
    string? CommandName,
    IReadOnlyList<TimelineCommandArg> CommandArgs,
    string? ConfirmActionKey,
    long ConfirmTimeoutMs,
    bool ConfirmPhaseBound,
    string? MutationKey,
    string? HotkeyKey,
    long HoldBurstMaxDurationMs,
    bool HoldBurstPhaseBound,
    TimelineActionCallback? ActionCallback,
    TimelinePollingCallback? PollingCallback,
    TimelineSourceSpan? HandlerMethodSpan,
    ExtractedHandlerEffects? HandlerEffects)
{
    /// <summary>可选多语言作者说明映射（键为语言标识，如 <c>zh-CN</c>、<c>en</c>）。</summary>
    public IReadOnlyDictionary<string, string>? NoteI18n { get; init; }

    /// <summary>允许触发该监听的队内位置位掩码（默认 <see cref="PartyPositionMask.All"/> 表示不限位置）。</summary>
    public PartyPositionMask AllowedPositions { get; init; } = PartyPositionMask.All;

    /// <summary>命令首次派发被拒绝时，是否在触发窗口结束前节流重试直至接受（最多成功一次）。</summary>
    public bool RetryUntilWindowEnd { get; init; }

    /// <summary>当 <see cref="Kind"/> 为 <see cref="TimelineWatchKind.Countdown"/> 时对应的倒计时剩余毫秒阈值。</summary>
    public long CountdownRemainingMs => Kind == TimelineWatchKind.Countdown ? OffsetMs : 0L;

    /// <summary>按指定语言解析监听说明文本，缺失时依次回退 <c>en</c>、<c>zh-CN</c> 与 <see cref="Note"/>。</summary>
    public string GetDisplayNote(string? lang)
        => TimelineLocale.Resolve(NoteI18n, Note, lang);
}

/// <summary>
/// 从已编译 <see cref="CompiledTimelineScript"/> 确定性提取出的完整阶段感知职业时间轴计划。
/// </summary>
public sealed class TimelineCompiledJobPlan
{
    internal TimelineCompiledJobPlan(
        IReadOnlyList<string> declaredPhases,
        IReadOnlyList<TimelineDeclaredFlag> flags,
        IReadOnlyList<TimelineDeclaredInt> ints,
        IReadOnlyList<TimelineDeclaredBurstWindow> phaseBurstWindows,
        IReadOnlyList<TimelineBurstWindow> projectedBurstWindows,
        IReadOnlyList<TimelineCompiledWatch> watches,
        TimelineScriptStaticMetadata staticMetadata,
        IReadOnlyList<TimelineDeclaredOption>? options = null)
    {
        DeclaredPhases = declaredPhases;
        Flags = flags;
        Ints = ints;
        Options = options ?? [];
        PhaseBurstWindows = phaseBurstWindows;
        ProjectedBurstWindows = projectedBurstWindows;
        Watches = watches;
        StaticMetadata = staticMetadata;
    }

    /// <summary>全部已声明的阶段 ID 集合（按声明顺序去重）。</summary>
    public IReadOnlyList<string> DeclaredPhases { get; }

    /// <summary>全部已声明的运行期布尔标志。</summary>
    public IReadOnlyList<TimelineDeclaredFlag> Flags { get; }

    /// <summary>全部已声明的运行期整数状态。</summary>
    public IReadOnlyList<TimelineDeclaredInt> Ints { get; }

    /// <summary>全部已声明的用户可配受控策略选项。</summary>
    public IReadOnlyList<TimelineDeclaredOption> Options { get; }

    /// <summary>阶段本地坐标系的爆发允许/禁止窗口。</summary>
    public IReadOnlyList<TimelineDeclaredBurstWindow> PhaseBurstWindows { get; }

    /// <summary>经阶段图期望时长投影后的参考战斗时间爆发窗口（可直接喂给 <see cref="TimelineSchedule.WithBurstWindows"/>）。</summary>
    public IReadOnlyList<TimelineBurstWindow> ProjectedBurstWindows { get; }

    /// <summary>全部监听项及对应的终端动作、源码范围与解析后的机制时刻。</summary>
    public IReadOnlyList<TimelineCompiledWatch> Watches { get; }

    /// <summary>来自编译期形状分析的静态元数据。</summary>
    public TimelineScriptStaticMetadata StaticMetadata { get; }
}

/// <summary>时间轴职业脚本计划提取与校验结果。</summary>
public sealed record TimelineScriptPlanExtractionResult(
    bool Success,
    TimelineCompiledJobPlan? Plan,
    IReadOnlyList<TimelinePlanDiagnostic> Diagnostics);
