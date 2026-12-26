namespace AEAssist4.CombatRoutine.Contracts;

/// <summary>
/// 通用战斗时间轴：限制窗口、目标表、DoT 黑名单、爆发时段与战斗总长。
/// 只做纯数据查询，不含职业语义；职业定义按需在子类上增加自己的查询。
/// </summary>
public class CombatTimeline
{
    private readonly TimelineSegment[] _windows;
    private readonly TimelineTarget[] _targets;
    private readonly uint[] _dotBlacklist;
    private readonly TimelineBurstWindow[] _burstWindows;
    private readonly TimelineEncounterEvent[] _events;
    private readonly TimelinePositionalLock[] _positionalLocks;
    private readonly IReadOnlyList<TimelineSegment> _windowsView;
    private readonly IReadOnlyList<TimelineTarget> _targetsView;
    private readonly IReadOnlyList<uint> _dotBlacklistView;
    private readonly IReadOnlyList<TimelineBurstWindow> _burstWindowsView;
    private readonly IReadOnlyList<TimelineEncounterEvent> _eventsView;
    private readonly IReadOnlyList<TimelinePositionalLock> _positionalLocksView;

    /// <summary>空时间轴：没有任何窗口、目标或黑名单，所有查询都返回“不知道”。</summary>
    public static CombatTimeline Empty { get; } = new([], null);

    /// <summary>从各表构造；列表会被复制。</summary>
    protected CombatTimeline(
        IReadOnlyList<TimelineSegment> windows,
        long? fightEndMs = null,
        IReadOnlyList<TimelineTarget>? targets = null,
        IReadOnlyList<uint>? dotBlacklist = null,
        IReadOnlyList<TimelineBurstWindow>? burstWindows = null)
    {
        ArgumentNullException.ThrowIfNull(windows);
        _windows = windows.ToArray();
        _targets = targets is null ? [] : targets.ToArray();
        _dotBlacklist = dotBlacklist is null ? [] : dotBlacklist.ToArray();
        _burstWindows = burstWindows is null ? [] : burstWindows.ToArray();
        _events = [];
        _positionalLocks = [];
        _windowsView = Array.AsReadOnly(_windows);
        _targetsView = Array.AsReadOnly(_targets);
        _dotBlacklistView = Array.AsReadOnly(_dotBlacklist);
        _burstWindowsView = Array.AsReadOnly(_burstWindows);
        _eventsView = Array.AsReadOnly(_events);
        _positionalLocksView = Array.AsReadOnly(_positionalLocks);
        FightEndMs = fightEndMs;
    }

    /// <summary>
    /// 从宿主发布的时间轴快照构造。
    /// <see cref="TimelineWindowFlags.PlayerDead"/> 对“能不能出手”等价于锁行动，
    /// 这里统一折算成 <see cref="TimelineWindowFlags.ActionLocked"/>；死亡清 buff 的语义不在此层。
    /// </summary>
    protected CombatTimeline(TimelineSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);

        _windows = new TimelineSegment[schedule.Segments.Count];
        for (var index = 0; index < _windows.Length; index++)
        {
            var segment = schedule.Segments[index];
            var flags = segment.Window;
            if ((flags & TimelineWindowFlags.PlayerDead) != 0)
                flags = (flags & ~TimelineWindowFlags.PlayerDead) | TimelineWindowFlags.ActionLocked;
            _windows[index] = new TimelineSegment(segment.StartMs, segment.EndMs, flags);
        }

        _targets = schedule.Targets.ToArray();
        _dotBlacklist = new uint[schedule.DotBlacklist.Count];
        for (var index = 0; index < _dotBlacklist.Length; index++)
            _dotBlacklist[index] = schedule.DotBlacklist[index].DataId;
        _burstWindows = schedule.BurstWindows.ToArray();
        _events = schedule.Events.ToArray();
        _positionalLocks = schedule.PositionalLocks.ToArray();
        _windowsView = Array.AsReadOnly(_windows);
        _targetsView = Array.AsReadOnly(_targets);
        _dotBlacklistView = Array.AsReadOnly(_dotBlacklist);
        _burstWindowsView = Array.AsReadOnly(_burstWindows);
        _eventsView = Array.AsReadOnly(_events);
        _positionalLocksView = Array.AsReadOnly(_positionalLocks);
        PhaseGraph = schedule.PhaseGraph;

        FightEndMs = schedule.LengthMs > 0 ? schedule.LengthMs : null;
    }

    /// <summary>从快照构造；null 返回 <see cref="Empty"/>。</summary>
    public static CombatTimeline FromSchedule(TimelineSchedule? schedule)
        => schedule is null ? Empty : new CombatTimeline(schedule);

    /// <summary>限制窗口，按构造顺序；查询不要求有序。</summary>
    public IReadOnlyList<TimelineSegment> Windows => _windowsView;

    /// <summary>目标表；空表示没有声明目标。</summary>
    public IReadOnlyList<TimelineTarget> Targets => _targetsView;

    /// <summary>无法被施加 DoT 的 data id。</summary>
    public IReadOnlyList<uint> DotBlacklist => _dotBlacklistView;

    /// <summary>时间轴声明的爆发允许/禁止时段；空表示没有声明。</summary>
    public IReadOnlyList<TimelineBurstWindow> BurstWindows => _burstWindowsView;

    /// <summary>时间轴声明的机制事件表。</summary>
    public IReadOnlyList<TimelineEncounterEvent> Events => _eventsView;

    /// <summary>时间轴声明的近战身位锁定窗口列表。</summary>
    public IReadOnlyList<TimelinePositionalLock> PositionalLocks => _positionalLocksView;

    /// <summary>时间轴声明的可选阶段图。</summary>
    public TimelinePhaseGraph? PhaseGraph { get; }

    /// <summary>整场时长（毫秒）；null 表示不知道。它是估计值，不是真值。</summary>
    public long? FightEndMs { get; }

    /// <summary>没有任何窗口；仍可能提供总长、目标表或黑名单。</summary>
    public bool IsEmpty => _windows.Length == 0;

    /// <summary>有没有任何可用事实（窗口、总长、目标表、黑名单、爆发时段、事件、身位锁窗或阶段图）。</summary>
    public bool HasFacts => _windows.Length > 0
                            || FightEndMs is not null
                            || _targets.Length > 0
                            || _dotBlacklist.Length > 0
                            || _burstWindows.Length > 0
                            || _events.Length > 0
                            || _positionalLocks.Length > 0
                            || PhaseGraph is not null;

    /// <summary>这个 data id 是否在 DoT 黑名单上；只认声明。</summary>
    public bool IsDotBlacklisted(uint dataId)
    {
        for (var index = 0; index < _dotBlacklist.Length; index++)
        {
            if (_dotBlacklist[index] == dataId)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 这一时刻是否落在任一带指定标志的窗口里（半开区间 [start, end)）。
    /// </summary>
    public bool IsInside(long nowMs, TimelineWindowFlags mask)
    {
        for (var index = 0; index < _windows.Length; index++)
        {
            ref readonly var window = ref _windows[index];
            if ((window.Window & mask) == 0)
                continue;
            if (nowMs >= window.StartMs && nowMs < window.EndMs)
                return true;
        }

        return false;
    }

    /// <summary>
    /// 这一时刻是否落在顶层窗口或阶段图当前活跃阶段的窗口里（半开区间 [start, end)）。
    /// </summary>
    public bool IsInside(long nowMs, TimelineWindowFlags mask, in TimelinePhaseState phaseState)
    {
        if (IsInside(nowMs, mask))
            return true;

        if (PhaseGraph is not { } graph || phaseState.PhaseId is not { } phaseId)
            return false;

        var phases = graph.Phases;
        for (var phaseIndex = 0; phaseIndex < phases.Count; phaseIndex++)
        {
            var phase = phases[phaseIndex];
            if (!string.Equals(phase.Id, phaseId, StringComparison.Ordinal))
                continue;

            var windows = phase.Windows;
            var phaseNowMs = phaseState.PhaseElapsedMs;
            for (var windowIndex = 0; windowIndex < windows.Count; windowIndex++)
            {
                var window = windows[windowIndex];
                if (window.TargetId is not null)
                    continue;

                var flags = window.Window;
                if ((flags & TimelineWindowFlags.PlayerDead) != 0)
                    flags = (flags & ~TimelineWindowFlags.PlayerDead) | TimelineWindowFlags.ActionLocked;
                if ((flags & mask) == 0)
                    continue;

                if (phaseNowMs >= window.OffsetMs && phaseNowMs - window.OffsetMs < window.DurationMs)
                    return true;
            }

            return false;
        }

        return false;
    }

    /// <summary>
    /// 这一时刻时间轴有没有要求开/关爆发：true = 要求开，false = 要求关，null = 没说话。
    /// 未声明任何爆发时段返回 null；Forbidden 压过 Allowed；声明了 Allowed 但未命中则窗外禁开；
    /// 只声明 Forbidden 但未命中则退回 null。
    /// </summary>
    public bool? BurstAllowanceAt(long nowMs)
    {
        if (_burstWindows.Length == 0)
            return null;

        var allowed = false;
        var hasAllowed = false;
        for (var index = 0; index < _burstWindows.Length; index++)
        {
            ref readonly var window = ref _burstWindows[index];
            if (window.Mode == TimelineBurstMode.Allowed)
                hasAllowed = true;
            if (nowMs < window.StartMs || nowMs >= window.EndMs)
                continue;
            if (window.Mode == TimelineBurstMode.Forbidden)
                return false;
            allowed = true;
        }

        if (allowed)
            return true;

        return hasAllowed ? false : null;
    }
}
