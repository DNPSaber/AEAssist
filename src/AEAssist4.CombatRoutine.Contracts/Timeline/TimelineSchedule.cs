namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 一份纯值时间轴：战斗总长、全局窗口、DoT 黑名单、目标表、爆发时段、机制事件、阶段图与可选的原始应对轴载荷。
/// 它只描述数据；解析、校验与绑定 live actor 由消费方完成。
/// </summary>
public sealed class TimelineSchedule
{
    /// <summary>构造一份时间轴；列表会被复制，调用方之后改自己的列表不影响这里。</summary>
    /// <param name="lengthMs">战斗总长（毫秒）。</param>
    /// <param name="segments">全局窗口。</param>
    /// <param name="dotBlacklist">无法施加 DoT 的单位。</param>
    /// <param name="targets">目标表；空列表表示降级为单目标 + 全局窗口。</param>
    /// <param name="burstWindows">爆发允许/禁止时段。</param>
    public TimelineSchedule(
        long lengthMs,
        IReadOnlyList<TimelineSegment> segments,
        IReadOnlyList<TimelineDotBlacklistEntry> dotBlacklist,
        IReadOnlyList<TimelineTarget> targets,
        IReadOnlyList<TimelineBurstWindow> burstWindows)
        : this(lengthMs, segments, dotBlacklist, targets, burstWindows, [], null, null, null)
    {
    }

    /// <summary>构造一份包含副本机制事件与阶段图的完整时间轴。</summary>
    public TimelineSchedule(
        long lengthMs,
        IReadOnlyList<TimelineSegment> segments,
        IReadOnlyList<TimelineDotBlacklistEntry> dotBlacklist,
        IReadOnlyList<TimelineTarget> targets,
        IReadOnlyList<TimelineBurstWindow> burstWindows,
        IReadOnlyList<TimelineEncounterEvent> events,
        TimelinePhaseGraph? phaseGraph = null)
        : this(lengthMs, segments, dotBlacklist, targets, burstWindows, events, phaseGraph, null, null)
    {
    }

    private TimelineSchedule(
        long lengthMs,
        IReadOnlyList<TimelineSegment> segments,
        IReadOnlyList<TimelineDotBlacklistEntry> dotBlacklist,
        IReadOnlyList<TimelineTarget> targets,
        IReadOnlyList<TimelineBurstWindow> burstWindows,
        IReadOnlyList<TimelineEncounterEvent> events,
        TimelinePhaseGraph? phaseGraph,
        TimelineResponsePayload? responsePayload,
        IReadOnlyList<TimelinePositionalLock>? positionalLocks)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(lengthMs);
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(dotBlacklist);
        ArgumentNullException.ThrowIfNull(targets);
        ArgumentNullException.ThrowIfNull(burstWindows);
        ArgumentNullException.ThrowIfNull(events);

        LengthMs = lengthMs;
        Segments = Array.AsReadOnly(segments.ToArray());
        DotBlacklist = Array.AsReadOnly(dotBlacklist.ToArray());
        Targets = Array.AsReadOnly(targets.ToArray());
        BurstWindows = Array.AsReadOnly(burstWindows.ToArray());
        Events = Array.AsReadOnly(events.ToArray());
        PhaseGraph = phaseGraph;
        ResponsePayload = responsePayload;
        _positionalLocks = positionalLocks is null || positionalLocks.Count == 0
            ? []
            : Array.AsReadOnly(positionalLocks.ToArray());
        _earlyPolicies = [];
    }

    private readonly IReadOnlyList<TimelinePositionalLock> _positionalLocks;
    private readonly IReadOnlyList<TimelineEarlyPolicyDeclaration> _earlyPolicies;

    /// <summary>战斗总长（毫秒）。</summary>
    public long LengthMs { get; }

    /// <summary>全局窗口（不可选中/免疫/锁行动/死亡）。</summary>
    public IReadOnlyList<TimelineSegment> Segments { get; }

    /// <summary>无法施加 DoT 的单位。</summary>
    public IReadOnlyList<TimelineDotBlacklistEntry> DotBlacklist { get; }

    /// <summary>目标表；空 = 只有单目标 + 全局窗口。</summary>
    public IReadOnlyList<TimelineTarget> Targets { get; }

    /// <summary>爆发允许/禁止时段。</summary>
    public IReadOnlyList<TimelineBurstWindow> BurstWindows { get; }

    /// <summary>副本机制事件表（按声明顺序）。</summary>
    public IReadOnlyList<TimelineEncounterEvent> Events { get; }

    /// <summary>可选阶段图；null 表示不基于阶段状态机运行。</summary>
    public TimelinePhaseGraph? PhaseGraph { get; }

    /// <summary>加载方随副本轴送达的原始应对轴载荷（含 JSON 与哈希）；null 表示无应对轴。</summary>
    public TimelineResponsePayload? ResponsePayload { get; }

    /// <summary>副本轴声明的可选近战身位锁定窗口列表（空列表表示无显式身位锁窗）。</summary>
    public IReadOnlyList<TimelinePositionalLock> PositionalLocks
    {
        get => _positionalLocks;
        init => _positionalLocks = value is null || value.Count == 0 ? [] : Array.AsReadOnly(value.ToArray());
    }

    /// <summary>
    /// 副本轴可选声明的静态阶段策略（输入仅阶段/时间窗/槽位/感知对象，输出仅目标偏好/禁止自动选敌/可撤销预站位）。
    /// 默认空列表；装载期由宿主做静态校验，非法声明停用并报告原因，不影响原轴与旧监听。
    /// </summary>
    public IReadOnlyList<TimelineEarlyPolicyDeclaration> EarlyPolicies
    {
        get => _earlyPolicies;
        init => _earlyPolicies = value is null || value.Count == 0 ? [] : Array.AsReadOnly(value.ToArray());
    }

    /// <summary>带上爆发时段的副本（爆发时段由应对轴或职业轴贴回，不存于副本轴本身）。</summary>
    /// <param name="burstWindows">应对轴提供的爆发时段。</param>
    public TimelineSchedule WithBurstWindows(IReadOnlyList<TimelineBurstWindow> burstWindows)
    {
        ArgumentNullException.ThrowIfNull(burstWindows);
        return new TimelineSchedule(LengthMs, Segments, DotBlacklist, Targets, burstWindows, Events, PhaseGraph, ResponsePayload, _positionalLocks)
        {
            EarlyPolicies = _earlyPolicies,
        };
    }

    /// <summary>带上原始应对轴载荷的副本（其余字段不变）。</summary>
    /// <param name="responsePayload">加载方读到的原始应对轴载荷；null 表示没有应对轴。</param>
    public TimelineSchedule WithResponsePayload(TimelineResponsePayload? responsePayload) =>
        new(LengthMs, Segments, DotBlacklist, Targets, BurstWindows, Events, PhaseGraph, responsePayload, _positionalLocks)
        {
            EarlyPolicies = _earlyPolicies,
        };

    /// <summary>带上阶段图的副本（其余字段不变）。</summary>
    public TimelineSchedule WithPhaseGraph(TimelinePhaseGraph? phaseGraph) =>
        new(LengthMs, Segments, DotBlacklist, Targets, BurstWindows, Events, phaseGraph, ResponsePayload, _positionalLocks)
        {
            EarlyPolicies = _earlyPolicies,
        };

    /// <summary>带上近战身位锁定窗口列表的副本（其余字段不变）。</summary>
    public TimelineSchedule WithPositionalLocks(IReadOnlyList<TimelinePositionalLock> positionalLocks)
    {
        ArgumentNullException.ThrowIfNull(positionalLocks);
        return new(LengthMs, Segments, DotBlacklist, Targets, BurstWindows, Events, PhaseGraph, ResponsePayload, positionalLocks)
        {
            EarlyPolicies = _earlyPolicies,
        };
    }
}
