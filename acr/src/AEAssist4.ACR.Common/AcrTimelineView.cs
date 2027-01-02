using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 全职业共享的只读时间轴视图：封装宿主 <see cref="ICombatTimeline"/>，按引用对比按需刷新，
/// 稳态热路径每帧零堆分配；统一提供终战倒计时、停手窗口、允许爆发窗口与 DoT 黑名单查询。
/// </summary>
public sealed class AcrTimelineView
{
    private const TimelineWindowFlags UntargetableWindowMask =
        TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable;

    private const TimelineWindowFlags DowntimeWindowMask =
        UntargetableWindowMask | TimelineWindowFlags.ActionLocked;

    private TimelineSchedule? _source;
    private CombatTimeline _timeline = CombatTimeline.Empty;
    private TimelinePhaseState _phaseState;
    private TimelineBurstState _liveBurstState;
    private TimelineDowntimeForecast _downtimeForecast;
    private (long StartMs, long EndMs)[] _effectiveAllowedBursts = [];
    private Dictionary<uint, TimelineEncounterEvent>? _globalCastEvents;
    private Dictionary<string, Dictionary<uint, TimelineEncounterEvent>?>? _phaseCastEvents;

    /// <summary>当前时间轴是否包含有效的副本阶段或事件事实。</summary>
    public bool HasFacts => _timeline.HasFacts;

    /// <summary>当前时间轴是否声明了多阶段相位图（相位图模式下全局静态 Targets 时间戳与实时战斗时钟不对齐）。</summary>
    public bool HasPhaseGraph => _timeline.PhaseGraph is not null;

    /// <summary>时间轴是否包含至少一个扣除禁止窗后仍有效的允许爆发窗口。</summary>
    public bool HasBurstWindows => _liveBurstState.IsLive
        ? _liveBurstState.HasBurstWindows
        : _effectiveAllowedBursts.Length > 0;

    /// <summary>时间轴是否包含至少一个扣除禁止窗后仍有效的允许爆发窗口。</summary>
    public bool HasAllowedBurstWindows => HasBurstWindows;

    /// <summary>时间轴预计战斗结束时刻（毫秒；未声明或多阶段相位图模式下返回 null）。</summary>
    public long? FightEndMs => HasPhaseGraph ? null : _timeline.FightEndMs;

    /// <summary>按引用比较刷新时间轴视图；底层快照未变更时零分配直接返回。</summary>
    public void Refresh(ICombatTimeline? source)
    {
        SetSchedule(source?.Current);
        _phaseState = source?.PhaseState ?? default;
        _liveBurstState = source?.BurstState ?? default;
        _downtimeForecast = source?.DowntimeForecast ?? default;
    }

    /// <summary>显式替换底层时间轴快照（传入 null 回退为空时间轴）。</summary>
    public void SetSchedule(TimelineSchedule? schedule)
    {
        if (ReferenceEquals(schedule, _source))
            return;

        _source = schedule;
        _phaseState = default;
        _liveBurstState = default;
        _downtimeForecast = default;
        _timeline = CombatTimeline.FromSchedule(schedule);
        _effectiveAllowedBursts = BuildEffectiveAllowedBursts(_timeline.BurstWindows);
        _globalCastEvents = BuildCastEventMap(_timeline.Events);
        _phaseCastEvents = BuildPhaseCastEventMaps(_timeline.PhaseGraph);
    }

    /// <summary>重置时间轴视图状态。</summary>
    public void Reset()
    {
        _source = null;
        _timeline = CombatTimeline.Empty;
        _phaseState = default;
        _liveBurstState = default;
        _downtimeForecast = default;
        _effectiveAllowedBursts = [];
        _globalCastEvents = null;
        _phaseCastEvents = null;
    }

    /// <summary>
    /// 计算距离预计战斗结束的剩余毫秒数（优先消费宿主每帧计算的 <see cref="ICombatFrame.TimingProjection"/>）。
    /// </summary>
    public long FightRemainingMs(ICombatFrame frame, long timelineNowMs) =>
        frame.TimingProjection.IsProjected
            ? frame.TimingProjection.FightRemainingMs
            : FightRemainingMs(timelineNowMs);

    /// <summary>
    /// 统一判定当前是否应为即将到来的时间轴允许爆发窗口保留爆发资源。
    /// </summary>
    public bool IsTimelineBurstHeld(long timelineNowMs, long fightRemainingMs, long maxHoldMs, long postBurstTailMs = 0)
    {
        if (!HasBurstWindows || IsBurstAllowed(timelineNowMs))
            return false;

        var nextIn = NextAllowedBurstInMs(timelineNowMs);
        return nextIn <= maxHoldMs
            && (fightRemainingMs == long.MaxValue || fightRemainingMs > nextIn + postBurstTailMs);
    }

    /// <summary>计算考虑时间轴爆发保留后的有效爆发冷却等待毫秒数。</summary>
    public long EffectiveBurstWaitMs(long timelineNowMs, long actionCdMs, long fightRemainingMs, long maxHoldMs, long postBurstTailMs = 0) =>
        IsTimelineBurstHeld(timelineNowMs, fightRemainingMs, maxHoldMs, postBurstTailMs)
            ? Math.Max(actionCdMs, NextAllowedBurstInMs(timelineNowMs))
            : actionCdMs;

    /// <summary>
    /// 计算距离预计战斗结束的剩余毫秒数：
    /// 多阶段相位图（<see cref="HasPhaseGraph"/>）下静态 <c>lengthMs</c> 是历史采样击杀时长且与实时相位时钟不对齐，
    /// 仅以当前阶段内尚未结算的 <see cref="TimelineEncounterEventKind.Enrage"/> 事件为准；
    /// 静态无相位图时间轴在超时仍在战斗时回退为 <see cref="long.MaxValue"/>，避免死锁误判终战。
    /// </summary>
    public long FightRemainingMs(long timelineNowMs)
    {
        if (HasPhaseGraph)
            return CurrentPhaseEnrageRemainingMs();

        if (_timeline.FightEndMs is not { } fightEnd || timelineNowMs > fightEnd)
            return long.MaxValue;

        return fightEnd - timelineNowMs;
    }

    private long CurrentPhaseEnrageRemainingMs()
    {
        if (_timeline.PhaseGraph is not { } graph || string.IsNullOrEmpty(_phaseState.PhaseId))
            return long.MaxValue;

        var phases = graph.Phases;
        var phaseElapsedMs = _phaseState.PhaseElapsedMs;
        var best = long.MaxValue;
        for (var i = 0; i < phases.Count; i++)
        {
            var phase = phases[i];
            if (!string.Equals(phase.Id, _phaseState.PhaseId, StringComparison.Ordinal))
                continue;

            var events = phase.Events;
            for (var j = 0; j < events.Count; j++)
            {
                var ev = events[j];
                if (ev.Kind != TimelineEncounterEventKind.Enrage)
                    continue;

                var remaining = ev.ImpactAtMs - phaseElapsedMs;
                if (remaining > 0 && remaining < best)
                    best = remaining;
            }

            break;
        }

        return best;
    }

    /// <summary>指定敌人 DataId 是否处于时间轴 DoT 黑名单中。</summary>
    public bool IsDotBlacklisted(uint dataId) => _timeline.IsDotBlacklisted(dataId);

    /// <summary>读取当前帧爆发状态（优先采用宿主按实时阶段结算的 <see cref="TimelineBurstState"/>，无实时流时回退静态快照）。</summary>
    public TimelineBurstState ReadBurstState(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
            return _liveBurstState;

        var staticAllow = _timeline.BurstAllowanceAt(timelineNowMs);
        if (staticAllow is null && _effectiveAllowedBursts.Length == 0)
            return TimelineBurstState.Empty;

        var spans = _effectiveAllowedBursts;
        if (staticAllow == true)
        {
            for (var i = 0; i < spans.Length; i++)
            {
                var span = spans[i];
                if (timelineNowMs >= span.StartMs && timelineNowMs < span.EndMs)
                {
                    return new TimelineBurstState(
                        true,
                        TimelineBurstPolicy.Allowed,
                        Math.Max(1L, span.EndMs - timelineNowMs),
                        0L,
                        Math.Max(0L, timelineNowMs - span.StartMs));
                }
            }

            return new TimelineBurstState(true, TimelineBurstPolicy.Allowed, 1L, 0L, 0L);
        }

        var nextIn = NextAllowedBurstInMsFromStatic(timelineNowMs);
        return new TimelineBurstState(
            spans.Length > 0,
            staticAllow == false ? TimelineBurstPolicy.Forbidden : TimelineBurstPolicy.Unspecified,
            0L,
            nextIn);
    }

    /// <summary>查询给定时间轴时刻是否允许爆发：true=允许，false=禁止或窗外，null=未声明。</summary>
    public bool? BurstAllowanceAt(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
        {
            return _liveBurstState.Policy switch
            {
                TimelineBurstPolicy.Allowed => true,
                TimelineBurstPolicy.Forbidden => false,
                _ => null,
            };
        }

        return _timeline.BurstAllowanceAt(timelineNowMs);
    }

    /// <summary>判断给定时刻是否允许开启爆发（未声明爆发窗时视为允许，含明确 <see cref="TimelineBurstMode.Allowed"/> 窗口）。</summary>
    public bool IsBurstAllowed(long timelineNowMs) => BurstAllowanceAt(timelineNowMs) != false;

    /// <summary>查询当前时刻是否处于不可选中、无敌或行动锁定窗口。</summary>
    public bool IsDowntimeAt(long timelineNowMs) =>
        IsInside(timelineNowMs, DowntimeWindowMask);

    /// <summary>查询当前时刻是否处于不可选中/无敌窗口（不含行动锁定与自身死亡）。</summary>
    public bool IsUntargetableAt(long timelineNowMs) =>
        IsInside(timelineNowMs, UntargetableWindowMask);

    /// <summary>查询当前时刻是否处于行动锁定/自身死亡窗口（全局停手，不等于单目标退场）。</summary>
    public bool IsActionLockedAt(long timelineNowMs) =>
        IsInside(timelineNowMs, TimelineWindowFlags.ActionLocked | TimelineWindowFlags.PlayerDead);

    /// <summary>
    /// 判断当前时刻是否处于全局停手：全局行动锁或自身死亡恒为 true；
    /// 仅时间轴声明主目标不可选中/无敌而当前仍存在存活可选中且非无敌的可攻击目标时返回 false。
    /// </summary>
    public bool IsGlobalDowntimeAt(long timelineNowMs, bool hasAttackableTarget) =>
        IsActionLockedAt(timelineNowMs) || (!hasAttackableTarget && IsDowntimeAt(timelineNowMs));

    /// <summary>
    /// 计算考虑存活可攻击目标后的有效停手剩余毫秒数：
    /// 宿主已发布 <see cref="ICombatFrame.TimingProjection"/> 时直接消费单点投影；
    /// 无宿主投影的离线测试路径回退本地等价计算。
    /// </summary>
    public long EffectiveDowntimeInMs(ICombatFrame frame, long timelineNowMs, bool hasAttackableTarget)
    {
        if (frame.TimingProjection.IsProjected)
            return frame.TimingProjection.EffectiveDowntimeInMs;

        var worldHints = frame.WorldHints;
        var actionLocked = IsActionLockedAt(timelineNowMs);
        var ignoreCurrentUntargetable = !actionLocked && hasAttackableTarget && IsUntargetableAt(timelineNowMs);
        var timelineDowntime = ignoreCurrentUntargetable
            ? NextDowntimeAfter(timelineNowMs)
            : NextDowntimeInMs(timelineNowMs);
        var hintDowntime = worldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs }
            ? (hintMs == 0 && ignoreCurrentUntargetable ? long.MaxValue : hintMs)
            : long.MaxValue;
        return Math.Min(timelineDowntime, hintDowntime);
    }

    /// <summary>仅依据时间轴窗口（不含 WorldHints）计算有效停手剩余毫秒数。</summary>
    public long TimelineOnlyDowntimeInMs(long timelineNowMs, bool hasAttackableTarget)
    {
        var actionLocked = IsActionLockedAt(timelineNowMs);
        var ignoreCurrentUntargetable = !actionLocked && hasAttackableTarget && IsUntargetableAt(timelineNowMs);
        return ignoreCurrentUntargetable
            ? NextDowntimeAfter(timelineNowMs)
            : NextDowntimeInMs(timelineNowMs);
    }

    private long NextDowntimeAfter(long timelineNowMs)
    {
        var afterMs = timelineNowMs == long.MaxValue ? long.MaxValue : timelineNowMs + 1;
        return NextDowntimeStartMs(timelineNowMs, afterMs) is { } startMs && startMs > timelineNowMs
            ? startMs - timelineNowMs
            : long.MaxValue;
    }

    private IReadOnlyList<TimelinePhaseScript> CurrentWindows()
    {
        if (_timeline.PhaseGraph is { } graph && _phaseState.PhaseId is { } id)
            for (var i = 0; i < graph.Phases.Count; i++)
                if (graph.Phases[i].Id == id)
                    return graph.Phases[i].Windows;
        return Array.Empty<TimelinePhaseScript>();
    }

    private bool IsInside(long timelineNowMs, TimelineWindowFlags mask) =>
        _timeline.IsInside(timelineNowMs, mask, in _phaseState);

    /// <summary>返回当前正在生效（已扣除禁止窗并合并相邻区间）的 <see cref="TimelineBurstMode.Allowed"/> 窗口起点；不在允许窗内时返回 null。</summary>
    public long? CurrentAllowedBurstStartMs(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
        {
            if (_liveBurstState.Policy != TimelineBurstPolicy.Allowed)
                return null;
            return _liveBurstState.WindowElapsedMs is { } el
                ? Math.Max(0L, timelineNowMs - el)
                : timelineNowMs;
        }

        var spans = _effectiveAllowedBursts;
        for (var i = 0; i < spans.Length; i++)
        {
            var span = spans[i];
            if (timelineNowMs >= span.StartMs && timelineNowMs < span.EndMs)
                return span.StartMs;
        }

        return null;
    }

    /// <summary>返回当前正在生效（已扣除禁止窗并合并相邻区间）的 <see cref="TimelineBurstMode.Allowed"/> 窗口结束时刻；不在允许窗内时返回 null。</summary>
    public long? CurrentAllowedBurstEndMs(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
        {
            return _liveBurstState.Policy == TimelineBurstPolicy.Allowed
                ? timelineNowMs + Math.Max(1L, _liveBurstState.WindowRemainingMs)
                : null;
        }

        var spans = _effectiveAllowedBursts;
        for (var i = 0; i < spans.Length; i++)
        {
            var span = spans[i];
            if (timelineNowMs >= span.StartMs && timelineNowMs < span.EndMs)
                return span.EndMs;
        }

        return null;
    }

    /// <summary>返回最近一次已开始（起点不晚于 <paramref name="timelineNowMs"/>）的 <see cref="TimelineBurstMode.Allowed"/> 窗口起点；无则返回 null。</summary>
    public long? LastAllowedBurstStartMs(long timelineNowMs)
    {
        if (CurrentAllowedBurstStartMs(timelineNowMs) is { } liveStart)
            return liveStart;

        var spans = _effectiveAllowedBursts;
        for (var i = spans.Length - 1; i >= 0; i--)
        {
            if (spans[i].StartMs <= timelineNowMs)
                return spans[i].StartMs;
        }

        return null;
    }

    internal int CountAllowedBurstsStartedBy(long timelineNowMs)
    {
        var count = 0;
        var spans = _effectiveAllowedBursts;
        for (var i = 0; i < spans.Length; i++)
        {
            if (spans[i].StartMs <= timelineNowMs)
                count++;
        }

        return count;
    }

    /// <summary>返回下一个尚未开始（含被禁止窗切分后的恢复段）的 <see cref="TimelineBurstMode.Allowed"/> 窗口起点；无则返回 null。</summary>
    public long? NextAllowedBurstStartMs(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
        {
            if (_liveBurstState.Policy == TimelineBurstPolicy.Allowed || _liveBurstState.NextWindowInMs == long.MaxValue)
                return null;
            return timelineNowMs + Math.Max(0L, _liveBurstState.NextWindowInMs);
        }

        var spans = _effectiveAllowedBursts;
        for (var i = 0; i < spans.Length; i++)
        {
            if (spans[i].StartMs > timelineNowMs)
                return spans[i].StartMs;
        }

        return null;
    }

    /// <summary>返回距离下一个尚未开始的允许爆发窗口的剩余毫秒数；无未来允许窗时返回 <see cref="long.MaxValue"/>。</summary>
    public long NextAllowedBurstInMs(long timelineNowMs)
    {
        if (_liveBurstState.IsLive)
            return _liveBurstState.Policy == TimelineBurstPolicy.Allowed ? 0L : _liveBurstState.NextWindowInMs;

        return NextAllowedBurstInMsFromStatic(timelineNowMs);
    }

    private long NextAllowedBurstInMsFromStatic(long timelineNowMs)
    {
        var spans = _effectiveAllowedBursts;
        for (var i = 0; i < spans.Length; i++)
        {
            if (spans[i].StartMs > timelineNowMs)
                return Math.Max(0L, spans[i].StartMs - timelineNowMs);
        }

        return long.MaxValue;
    }

    /// <summary>返回下一个即将进入的不可选中或无敌窗口起点；无则返回 null。</summary>
    public long? NextUntargetableStartMs(long timelineNowMs) =>
        NextWindowStartMs(timelineNowMs, UntargetableWindowMask);

    /// <summary>返回下一个即将进入的停手窗口（不可选中、无敌或行动锁定）起点；无则返回 null。</summary>
    public long? NextDowntimeStartMs(long timelineNowMs) =>
        NextWindowStartMs(timelineNowMs, DowntimeWindowMask);

    /// <summary>查询指定时刻之后的下一次停手，仍用当前帧时钟换算阶段偏移。</summary>
    public long? NextDowntimeStartMs(long timelineNowMs, long afterMs) =>
        NextWindowStartMs(timelineNowMs, DowntimeWindowMask, Math.Max(timelineNowMs, afterMs));

    /// <summary>
    /// 返回覆盖指定时刻的连续停手区间的绝对结束时刻。未命中返回 null，结束时刻可晚于终战。
    /// 按当前帧的时间轴时刻把阶段脚本投影到全局时间。只看目标时不计自身死亡和行动锁。
    /// </summary>
    public long? DowntimeEndMs(long timelineNowMs, long atMs, bool targetOnly = false)
    {
        var mask = targetOnly ? UntargetableWindowMask : DowntimeWindowMask | TimelineWindowFlags.PlayerDead;
        var windows = _timeline.Windows;
        var local = CurrentWindows();
        var phaseStartMs = timelineNowMs - _phaseState.PhaseElapsedMs;
        var end = atMs;
        long previous;
        // 两份列表都不要求有序。每次只向后延伸，直到没有相接或重叠的窗口。
        do
        {
            previous = end;
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                if ((window.Window & mask) != 0 && window.StartMs <= end && window.EndMs > end)
                    end = window.EndMs;
            }

            for (var i = 0; i < local.Count; i++)
            {
                var window = local[i];
                if (window.TargetId is not null || (window.Window & mask) == 0
                    || phaseStartMs > long.MaxValue - window.OffsetMs)
                    continue;
                var start = phaseStartMs + window.OffsetMs;
                if (start <= end)
                    end = start > long.MaxValue - window.DurationMs ? long.MaxValue : Math.Max(end, start + window.DurationMs);
            }
        } while (end > previous);

        return end > atMs ? end : null;
    }

    /// <summary>判断宿主停手预测是否已撤回或属于不同阶段（已进入目标阶段、目标阶段不可由当前阶段到达）。</summary>
    private bool IsForecastForDifferentPhase()
    {
        var forecast = _downtimeForecast;
        if (!forecast.IsValid)
            return true;

        var targetPhaseId = forecast.TargetPhaseId;
        var currentPhaseId = _phaseState.PhaseId;
        if (string.IsNullOrEmpty(targetPhaseId) || string.IsNullOrEmpty(currentPhaseId))
            return false;

        // 已进入预测目标阶段：该预测属于上一阶段，视为已撤回/不同阶段。
        if (string.Equals(currentPhaseId, targetPhaseId, StringComparison.Ordinal))
            return true;

        if (_timeline.PhaseGraph is not { } graph)
            return false;

        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            var phase = phases[i];
            if (!string.Equals(phase.Id, currentPhaseId, StringComparison.Ordinal))
                continue;

            var transitions = phase.Transitions;
            for (var j = 0; j < transitions.Count; j++)
            {
                if (string.Equals(transitions[j].TargetPhaseId, targetPhaseId, StringComparison.Ordinal))
                    return false;
            }

            // 当前阶段无法到达预测目标阶段：提示来自不同阶段。
            return true;
        }

        return false;
    }

    private long? NextWindowStartMs(long timelineNowMs, TimelineWindowFlags mask, long? afterMs = null)
    {
        var fromMs = afterMs ?? timelineNowMs;
        long? earliest = null;
        var windows = _timeline.Windows;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            var flags = window.Window;
            if ((flags & TimelineWindowFlags.PlayerDead) != 0)
                flags |= TimelineWindowFlags.ActionLocked;
            if ((flags & mask) == 0 || window.StartMs <= fromMs)
                continue;
            if (earliest is null || window.StartMs < earliest.Value)
                earliest = window.StartMs;
        }

        var local = CurrentWindows();
        for (var i = 0; i < local.Count; i++)
        {
            var window = local[i];
            var delta = window.OffsetMs - _phaseState.PhaseElapsedMs;
            var flags = window.Window;
            if ((flags & TimelineWindowFlags.PlayerDead) != 0)
                flags |= TimelineWindowFlags.ActionLocked;
            if (window.TargetId is not null || delta <= 0 || timelineNowMs > long.MaxValue - delta
                || (flags & mask) == 0)
                continue;
            if (timelineNowMs + delta > fromMs && (earliest is null || timelineNowMs + delta < earliest.Value))
                earliest = timelineNowMs + delta;
        }

        // 宿主时间轴层发布的停手预测（如血量阈值退场）：只作为候选时刻合并，不修改阶段或显式窗口。
        // 已进入预测目标阶段（或目标阶段与当前阶段不一致/为空）时视为已撤回/不同阶段提示，不再沿用。
        if (_downtimeForecast.IsValid
            && (_downtimeForecast.WindowFlags & mask) != 0
            && !IsForecastForDifferentPhase())
        {
            var predicted = _downtimeForecast.DowntimeAtMs > timelineNowMs
                ? _downtimeForecast.DowntimeAtMs
                : timelineNowMs == long.MaxValue ? long.MaxValue : timelineNowMs + 1;
            // 过期预测只相对当前帧顺延。跨过回场时刻后，不能再取回同一段内的预测。
            if (predicted > fromMs && (earliest is null || predicted < earliest.Value))
                earliest = predicted;
        }
        return earliest;
    }

    /// <summary>返回距离下一个停手窗口（不可选中、无敌或行动锁定）的剩余毫秒数；若当前已在停手窗内返回 0，无未来停手窗返回 <see cref="long.MaxValue"/>。</summary>
    public long NextDowntimeInMs(long timelineNowMs)
    {
        if (IsDowntimeAt(timelineNowMs))
            return 0;

        return NextDowntimeStartMs(timelineNowMs) is { } start ? Math.Max(0, start - timelineNowMs) : long.MaxValue;
    }

    private static (long StartMs, long EndMs)[] BuildEffectiveAllowedBursts(IReadOnlyList<TimelineBurstWindow> windows)
    {
        if (windows.Count == 0)
            return [];

        var allowed = new List<(long StartMs, long EndMs)>();
        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w.Mode == TimelineBurstMode.Allowed && w.EndMs > w.StartMs)
                allowed.Add((w.StartMs, w.EndMs));
        }

        if (allowed.Count == 0)
            return [];

        allowed.Sort(static (a, b) =>
        {
            var cmp = a.StartMs.CompareTo(b.StartMs);
            return cmp != 0 ? cmp : a.EndMs.CompareTo(b.EndMs);
        });

        var merged = new List<(long StartMs, long EndMs)>(allowed.Count) { allowed[0] };
        for (var i = 1; i < allowed.Count; i++)
        {
            var next = allowed[i];
            var last = merged[^1];
            if (next.StartMs <= last.EndMs)
                merged[^1] = (last.StartMs, Math.Max(last.EndMs, next.EndMs));
            else
                merged.Add(next);
        }

        for (var i = 0; i < windows.Count; i++)
        {
            var w = windows[i];
            if (w.Mode != TimelineBurstMode.Forbidden || w.EndMs <= w.StartMs)
                continue;

            var fStart = w.StartMs;
            var fEnd = w.EndMs;
            for (var j = 0; j < merged.Count; j++)
            {
                var cur = merged[j];
                if (fEnd <= cur.StartMs || fStart >= cur.EndMs)
                    continue;

                if (fStart <= cur.StartMs && fEnd >= cur.EndMs)
                {
                    merged.RemoveAt(j);
                    j--;
                }
                else if (fStart <= cur.StartMs)
                {
                    merged[j] = (fEnd, cur.EndMs);
                }
                else if (fEnd >= cur.EndMs)
                {
                    merged[j] = (cur.StartMs, fStart);
                }
                else
                {
                    merged[j] = (cur.StartMs, fStart);
                    merged.Insert(j + 1, (fEnd, cur.EndMs));
                    j++;
                }
            }

            if (merged.Count == 0)
                return [];
        }

        return merged.ToArray();
    }

    /// <summary>查询时间轴为特定目标声明的最早离场时刻（未知或相位图模式下返回 null）。</summary>
    public long? TargetDespawnMs(uint dataId)
    {
        if (HasPhaseGraph)
            return null;

        var targets = _timeline.Targets;
        for (var i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            if (target.DataId == dataId)
                return target.DespawnMs;
        }

        return null;
    }

    /// <summary>返回本次登场的退场时间，登场间隔内返回最近一次退场时间（相位图模式下返回 null）。</summary>
    public long? TargetDespawnMs(uint dataId, long timelineNowMs) =>
        TargetWindow(dataId, timelineNowMs).DespawnMs;

    /// <summary>
    /// 按当前时间轴视图查询目标存活与连续可攻击时长：
    /// 多阶段相位图（<see cref="HasPhaseGraph"/>）下全局静态 <c>Targets</c> 与实时阶段时钟不对齐，直接返回 <c>(null, long.MaxValue)</c>；
    /// 非相位图模式委托静态 <see cref="TargetWindow(IReadOnlyList{TimelineTarget}?, uint, long, ulong?, bool)"/>。
    /// </summary>
    public (long? DespawnMs, long AvailableRemainingMs) TargetWindow(
        uint dataId, long timelineNowMs, ulong? objectId = null, bool fallbackToFirst = false) =>
        HasPhaseGraph
            ? (null, long.MaxValue)
            : TargetWindow(_timeline.Targets, dataId, timelineNowMs, objectId, fallbackToFirst);

    /// <summary>只按本次登场计算存活时间和连续可攻击时长。</summary>
    public static (long? DespawnMs, long AvailableRemainingMs) TargetWindow(
        IReadOnlyList<TimelineTarget>? targets, uint dataId, long nowMs, ulong? objectId = null, bool fallbackToFirst = false)
    {
        if (targets is not { Count: > 0 })
            return (null, long.MaxValue);

        var matched = false;
        var active = false;
        long? lastExit = null;
        long? despawn = null;
        long? targetableDespawn = null;
        var available = 0L;
        for (var i = 0; i < targets.Count; i++)
        {
            var entry = targets[i];
            if (objectId.HasValue && entry.ObjectId != 0 ? entry.ObjectId != objectId : entry.DataId != dataId)
                continue;

            matched = true;
            if (entry.SpawnMs > nowMs)
                continue;
            if (entry.DespawnMs is { } past && past <= nowMs)
            {
                lastExit = Math.Max(lastExit ?? 0, past);
                continue;
            }

            // 同类目标同时存在且没有独立绑定时，取最短的已知时长。
            active = true;
            if (entry.DespawnMs is { } end)
                despawn = Math.Min(despawn ?? long.MaxValue, end);
            var remaining = EntryAvailableRemainingMs(entry, nowMs);
            if (remaining == 0)
                continue;

            if (entry.DespawnMs is { } availableEnd)
                targetableDespawn = Math.Min(targetableDespawn ?? long.MaxValue, availableEnd);
            if (available == 0 || remaining < available)
                available = remaining;
        }

        if (available > 0)
            return (targetableDespawn, available);
        if (!matched)
            return fallbackToFirst
                ? (targets[0].DespawnMs, EntryAvailableRemainingMs(targets[0], nowMs))
                : (null, long.MaxValue);
        return (active ? despawn : lastExit, 0L);
    }

    private static long EntryAvailableRemainingMs(TimelineTarget entry, long nowMs)
    {
        var remaining = entry.DespawnMs is { } despawn ? Math.Max(0L, despawn - nowMs) : long.MaxValue;
        var intervals = entry.Targetable;
        if (intervals.Count == 0)
            return remaining;

        for (var j = 0; j < intervals.Count; j++)
        {
            var interval = intervals[j];
            if (nowMs >= interval.StartMs && nowMs < interval.EndMs)
                return Math.Min(remaining, interval.EndMs - nowMs);
        }

        return 0L;
    }

    /// <summary>
    /// 查询距离下一个命中未到期的指定类别机制事件的剩余毫秒数（同时覆盖全局事件与当前激活阶段事件）；
    /// 未命中任何事件时返回 <see cref="long.MaxValue"/> 并将 <paramref name="nextEvent"/> 置为 null。
    /// </summary>
    public long NextEncounterEventInMs(
        long timelineNowMs,
        TimelineEventKindMask kinds,
        out TimelineEncounterEvent? nextEvent,
        TimelineEventSeverity minSeverity = TimelineEventSeverity.Low) =>
        NextEncounterEventInMs(timelineNowMs, kinds, out nextEvent, minSeverity, default, 0);

    internal long NextEncounterEventInMs(
        long timelineNowMs,
        TimelineEventKindMask kinds,
        out TimelineEncounterEvent? nextEvent,
        TimelineEventSeverity minSeverity,
        ReadOnlySpan<EntitySnapshot> liveCasts,
        long earliestImpactInMs)
    {
        nextEvent = null;
        earliestImpactInMs = Math.Max(0L, earliestImpactInMs);
        var bestRemaining = long.MaxValue;

        ScanEvents(_timeline.Events, timelineNowMs, kinds, minSeverity, liveCasts, earliestImpactInMs,
            ref bestRemaining, ref nextEvent);

        if (_timeline.PhaseGraph is { } graph && _phaseState.PhaseId is { } phaseId)
        {
            var phases = graph.Phases;
            for (var i = 0; i < phases.Count; i++)
            {
                var phase = phases[i];
                if (string.Equals(phase.Id, phaseId, StringComparison.Ordinal))
                {
                    ScanEvents(phase.Events, _phaseState.PhaseElapsedMs, kinds, minSeverity, liveCasts, earliestImpactInMs,
                        ref bestRemaining, ref nextEvent);
                    break;
                }
            }
        }

        return bestRemaining;
    }

    /// <summary>按敌方动作 ID 在全局事件与当前阶段事件中查找匹配的机制定义（O(1) 零分配）。</summary>
    public bool TryMatchCastEvent(uint actionId, out TimelineEncounterEvent? matched)
    {
        matched = null;
        if (actionId == 0)
            return false;

        if (_globalCastEvents is not null && _globalCastEvents.TryGetValue(actionId, out matched))
            return true;

        if (_phaseCastEvents is not null
            && _phaseState.PhaseId is { } phaseId
            && _phaseCastEvents.TryGetValue(phaseId, out var phaseMap)
            && phaseMap is not null
            && phaseMap.TryGetValue(actionId, out matched))
        {
            return true;
        }

        return false;
    }

    private static Dictionary<uint, TimelineEncounterEvent>? BuildCastEventMap(IReadOnlyList<TimelineEncounterEvent> events)
    {
        if (events.Count == 0)
            return null;

        Dictionary<uint, TimelineEncounterEvent>? map = null;
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.ActionId != 0)
            {
                map ??= new Dictionary<uint, TimelineEncounterEvent>(events.Count);
                map.TryAdd(ev.ActionId, ev);
            }

            var aliases = ev.ActionIds;
            for (var j = 0; j < aliases.Count; j++)
            {
                var alias = aliases[j];
                if (alias == 0)
                    continue;
                map ??= new Dictionary<uint, TimelineEncounterEvent>(events.Count);
                map.TryAdd(alias, ev);
            }
        }

        return map;
    }

    private static Dictionary<string, Dictionary<uint, TimelineEncounterEvent>?>? BuildPhaseCastEventMaps(TimelinePhaseGraph? graph)
    {
        if (graph is null || graph.Phases.Count == 0)
            return null;

        var phases = graph.Phases;
        Dictionary<string, Dictionary<uint, TimelineEncounterEvent>?>? phaseMaps = null;
        for (var i = 0; i < phases.Count; i++)
        {
            var phase = phases[i];
            var eventMap = BuildCastEventMap(phase.Events);
            if (eventMap is null && phaseMaps is null)
                continue;

            phaseMaps ??= new Dictionary<string, Dictionary<uint, TimelineEncounterEvent>?>(phases.Count, StringComparer.Ordinal);
            phaseMaps.TryAdd(phase.Id, eventMap);
        }

        return phaseMaps;
    }

    private static void ScanEvents(
        IReadOnlyList<TimelineEncounterEvent> events,
        long elapsedMs,
        TimelineEventKindMask kinds,
        TimelineEventSeverity minSeverity,
        ReadOnlySpan<EntitySnapshot> liveCasts,
        long earliestImpactInMs,
        ref long bestRemaining,
        ref TimelineEncounterEvent? bestEvent)
    {
        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (ev.Severity < minSeverity || !MatchesKind(ev.Kind, kinds))
                continue;

            var remaining = ev.ImpactAtMs - elapsedMs;
            if (remaining < earliestImpactInMs || remaining >= bestRemaining
                || (!liveCasts.IsEmpty && HasLiveCast(liveCasts, ev, elapsedMs)))
                continue;

            bestRemaining = remaining;
            bestEvent = ev;
        }
    }

    internal static bool TryReadHostileCast(in EntitySnapshot enemy, out uint actionId, out long remainingMs)
    {
        actionId = enemy.CastActionId.GetValueOrDefault();
        remainingMs = enemy.CastRemainingMs.GetValueOrDefault();
        return actionId > 0 && remainingMs > 0
            && enemy is { ObjectId: > 0, Category: CombatEntityCategory.Hostile, IsHostile: true,
                IsDead: false, IsDummy: not true, IsCasting: true };
    }

    private static bool HasLiveCast(ReadOnlySpan<EntitySnapshot> entities, TimelineEncounterEvent ev, long elapsedMs)
    {
        // 读条时长缺失时仍按后续事件记录的开始时间判断。
        var startInMs = ev.OffsetMs - elapsedMs;
        foreach (ref readonly var enemy in entities)
        {
            if (TryReadHostileCast(in enemy, out var actionId, out var remaining)
                && remaining > startInMs && ev.MatchesActionId(actionId))
                return true;
        }

        return false;
    }

    private static bool MatchesKind(TimelineEncounterEventKind kind, TimelineEventKindMask mask) =>
        kind switch
        {
            TimelineEncounterEventKind.Raidwide => (mask & TimelineEventKindMask.Raidwide) != 0,
            TimelineEncounterEventKind.TankBuster => (mask & TimelineEventKindMask.TankBuster) != 0,
            TimelineEncounterEventKind.Bleed => (mask & TimelineEventKindMask.Bleed) != 0,
            TimelineEncounterEventKind.MultiHit => (mask & TimelineEventKindMask.MultiHit) != 0,
            TimelineEncounterEventKind.Knockback => (mask & TimelineEventKindMask.Knockback) != 0,
            TimelineEncounterEventKind.Stack => (mask & TimelineEventKindMask.Stack) != 0,
            TimelineEncounterEventKind.Spread => (mask & TimelineEventKindMask.Spread) != 0,
            TimelineEncounterEventKind.Enrage => (mask & TimelineEventKindMask.Enrage) != 0,
            TimelineEncounterEventKind.Mechanic => (mask & TimelineEventKindMask.Mechanic) != 0,
            _ => false
        };
}

/// <summary>用于零分配查询时间轴机制事件类别的位掩码。</summary>
[Flags]
public enum TimelineEventKindMask : ushort
{
    None = 0,
    Raidwide = 1 << 0,
    TankBuster = 1 << 1,
    Bleed = 1 << 2,
    MultiHit = 1 << 3,
    Knockback = 1 << 4,
    Stack = 1 << 5,
    Spread = 1 << 6,
    Enrage = 1 << 7,
    Mechanic = 1 << 8,
    MultiHitOrBleed = MultiHit | Bleed,
    PartyDamage = Raidwide | Bleed | MultiHit | Stack | Spread
}
