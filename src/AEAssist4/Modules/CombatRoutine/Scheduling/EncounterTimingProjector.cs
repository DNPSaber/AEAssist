using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主每帧单点时序投影器（零堆分配）：
/// 统一结算全局行动锁、主目标不可选中、存活可攻击目标、时间轴停手预测、世界提示与阶段狂暴终战余量，
/// 消除各职业 ACR 各自推导停手与终战语义导致的口径分裂。
/// </summary>
internal static class EncounterTimingProjector
{
    private const TimelineWindowFlags UntargetableWindowMask =
        TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable;

    private const TimelineWindowFlags ActionLockWindowMask =
        TimelineWindowFlags.ActionLocked | TimelineWindowFlags.PlayerDead;

    private const TimelineWindowFlags DowntimeWindowMask =
        UntargetableWindowMask | ActionLockWindowMask;

    /// <summary>判断当前帧是否应抑制将 0ms 停手镜像写入 WorldHints（仍有存活可攻击目标且未处于全局行动锁/死亡窗）。</summary>
    public static bool ShouldSuppressZeroDowntimeWorldHint(in CombatFrame frame, ICombatTimeline? timeline) =>
        ShouldSuppressZeroDowntimeWorldHint(in frame, timeline?.Current, timeline?.PhaseState ?? default);

    /// <summary>判断当前帧是否应抑制将 0ms 停手镜像写入 WorldHints（仍有存活可攻击目标且未处于全局行动锁/死亡窗）。</summary>
    public static bool ShouldSuppressZeroDowntimeWorldHint(
        in CombatFrame frame,
        TimelineSchedule? schedule,
        in TimelinePhaseState phaseState)
    {
        if (!HasLiveAttackableHostile(frame.Entities.Span, frame.Player.ObjectId))
            return false;

        if (schedule is null)
            return true;

        var nowMs = frame.Encounter.CombatElapsedMs ?? 0L;
        return !IsInside(schedule, in phaseState, nowMs, ActionLockWindowMask);
    }

    /// <summary>为当帧计算只读 <see cref="EncounterTimingProjection"/>（零堆分配）。</summary>
    public static EncounterTimingProjection Project(
        in CombatFrame frame,
        ICombatTimeline? timeline,
        in WorldHints effectiveWorldHints) =>
        Project(in frame, timeline?.Current, timeline?.PhaseState ?? default, timeline?.DowntimeForecast ?? default, in effectiveWorldHints);

    /// <summary>为当帧计算只读 <see cref="EncounterTimingProjection"/>（零堆分配）。</summary>
    public static EncounterTimingProjection Project(
        in CombatFrame frame,
        TimelineSchedule? schedule,
        in TimelinePhaseState phaseState,
        in TimelineDowntimeForecast forecast,
        in WorldHints effectiveWorldHints)
    {
        var nowMs = frame.Encounter.CombatElapsedMs ?? 0L;
        var hasAttackableTarget = HasLiveAttackableHostile(frame.Entities.Span, frame.Player.ObjectId);
        var isPhaseGraphActive = schedule?.PhaseGraph is not null;

        long globalActionLockInMs;
        long primaryUntargetableInMs;
        long effectiveDowntimeInMs;
        long fightRemainingMs;

        if (schedule is null)
        {
            globalActionLockInMs = long.MaxValue;
            primaryUntargetableInMs = long.MaxValue;
            effectiveDowntimeInMs = long.MaxValue;
            fightRemainingMs = long.MaxValue;
        }
        else
        {
            var activePhase = FindPhase(schedule.PhaseGraph, phaseState.PhaseId);
            globalActionLockInMs = RemainingToWindow(schedule, activePhase, in phaseState, in forecast, nowMs, ActionLockWindowMask, afterMs: null);
            primaryUntargetableInMs = RemainingToWindow(schedule, activePhase, in phaseState, in forecast, nowMs, UntargetableWindowMask, afterMs: null);

            var ignoreCurrentUntargetable = globalActionLockInMs > 0L
                && hasAttackableTarget
                && primaryUntargetableInMs == 0L;
            if (ignoreCurrentUntargetable)
            {
                var afterMs = nowMs == long.MaxValue ? long.MaxValue : nowMs + 1;
                effectiveDowntimeInMs = NextWindowStartMs(schedule, activePhase, in phaseState, in forecast, nowMs, DowntimeWindowMask, afterMs) is { } nextStart && nextStart > nowMs
                    ? nextStart - nowMs
                    : long.MaxValue;
            }
            else
            {
                effectiveDowntimeInMs = Math.Min(globalActionLockInMs, primaryUntargetableInMs);
            }

            if (effectiveWorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var hintMs })
            {
                if (!(hintMs == 0L && ignoreCurrentUntargetable) && hintMs < effectiveDowntimeInMs)
                    effectiveDowntimeInMs = hintMs;
            }

            fightRemainingMs = ComputeFightRemainingMs(schedule, activePhase, in phaseState, nowMs);
        }

        if (schedule is null && effectiveWorldHints is { IsAvailable: true, NextDowntimeInMs: >= 0 and var standaloneHintMs })
            effectiveDowntimeInMs = standaloneHintMs;

        var isGlobalDowntime = globalActionLockInMs == 0L
            || (!hasAttackableTarget && primaryUntargetableInMs == 0L);

        return new EncounterTimingProjection(
            IsProjected: true,
            EffectiveDowntimeInMs: effectiveDowntimeInMs,
            GlobalActionLockInMs: globalActionLockInMs,
            PrimaryTargetUntargetableInMs: primaryUntargetableInMs,
            FightRemainingMs: fightRemainingMs,
            IsPhaseGraphActive: isPhaseGraphActive,
            HasAttackableTarget: hasAttackableTarget,
            IsGlobalDowntime: isGlobalDowntime);
    }

    private static bool HasLiveAttackableHostile(ReadOnlySpan<EntitySnapshot> entities, ulong selfId)
    {
        for (var i = 0; i < entities.Length; i++)
        {
            ref readonly var entity = ref entities[i];
            if (entity.ObjectId != 0UL
                && entity.ObjectId != selfId
                && entity.Category == CombatEntityCategory.Hostile
                && entity.IsHostile == true
                && entity.IsDead == false
                && entity.CurrentHp != 0
                && entity.IsTargetable == true
                && !entity.IsInvincible)
            {
                return true;
            }
        }
        return false;
    }

    private static TimelinePhase? FindPhase(TimelinePhaseGraph? graph, string? phaseId)
    {
        if (graph is null || string.IsNullOrEmpty(phaseId))
            return null;

        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            var phase = phases[i];
            if (string.Equals(phase.Id, phaseId, StringComparison.Ordinal))
                return phase;
        }
        return null;
    }

    private static long ComputeFightRemainingMs(
        TimelineSchedule schedule,
        TimelinePhase? activePhase,
        in TimelinePhaseState phaseState,
        long nowMs)
    {
        if (schedule.PhaseGraph is not null)
        {
            if (activePhase is null)
                return long.MaxValue;

            var events = activePhase.Events;
            var phaseElapsedMs = phaseState.PhaseElapsedMs;
            var best = long.MaxValue;
            for (var i = 0; i < events.Count; i++)
            {
                var ev = events[i];
                if (ev.Kind != TimelineEncounterEventKind.Enrage)
                    continue;

                var remaining = ev.ImpactAtMs - phaseElapsedMs;
                if (remaining > 0 && remaining < best)
                    best = remaining;
            }
            return best;
        }

        if (schedule.LengthMs <= 0 || nowMs > schedule.LengthMs)
            return long.MaxValue;

        return schedule.LengthMs - nowMs;
    }

    private static long RemainingToWindow(
        TimelineSchedule schedule,
        TimelinePhase? activePhase,
        in TimelinePhaseState phaseState,
        in TimelineDowntimeForecast forecast,
        long nowMs,
        TimelineWindowFlags mask,
        long? afterMs)
    {
        if (IsInside(schedule, activePhase, in phaseState, nowMs, mask))
            return 0L;

        return NextWindowStartMs(schedule, activePhase, in phaseState, in forecast, nowMs, mask, afterMs) is { } startMs
            ? Math.Max(0L, startMs - nowMs)
            : long.MaxValue;
    }

    private static bool IsInside(
        TimelineSchedule schedule,
        in TimelinePhaseState phaseState,
        long nowMs,
        TimelineWindowFlags mask) =>
        IsInside(schedule, FindPhase(schedule.PhaseGraph, phaseState.PhaseId), in phaseState, nowMs, mask);

    private static bool IsInside(
        TimelineSchedule schedule,
        TimelinePhase? activePhase,
        in TimelinePhaseState phaseState,
        long nowMs,
        TimelineWindowFlags mask)
    {
        var segments = schedule.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            if ((NormalizeFlags(seg.Window) & mask) == 0)
                continue;
            if (nowMs >= seg.StartMs && nowMs < seg.EndMs)
                return true;
        }

        if (activePhase is null)
            return false;

        var windows = activePhase.Windows;
        var phaseNowMs = phaseState.PhaseElapsedMs;
        for (var i = 0; i < windows.Count; i++)
        {
            var window = windows[i];
            if (window.TargetId is not null)
                continue;
            if ((NormalizeFlags(window.Window) & mask) == 0)
                continue;
            if (phaseNowMs >= window.OffsetMs && phaseNowMs - window.OffsetMs < window.DurationMs)
                return true;
        }

        return false;
    }

    private static long? NextWindowStartMs(
        TimelineSchedule schedule,
        TimelinePhase? activePhase,
        in TimelinePhaseState phaseState,
        in TimelineDowntimeForecast forecast,
        long nowMs,
        TimelineWindowFlags mask,
        long? afterMs)
    {
        var fromMs = afterMs ?? nowMs;
        long? earliest = null;

        var segments = schedule.Segments;
        for (var i = 0; i < segments.Count; i++)
        {
            var seg = segments[i];
            if ((NormalizeFlags(seg.Window) & mask) == 0 || seg.StartMs <= fromMs)
                continue;
            if (earliest is null || seg.StartMs < earliest.Value)
                earliest = seg.StartMs;
        }

        if (activePhase is not null)
        {
            var windows = activePhase.Windows;
            for (var i = 0; i < windows.Count; i++)
            {
                var window = windows[i];
                var delta = window.OffsetMs - phaseState.PhaseElapsedMs;
                if (window.TargetId is not null || delta <= 0 || nowMs > long.MaxValue - delta
                    || (NormalizeFlags(window.Window) & mask) == 0)
                {
                    continue;
                }
                var candidate = nowMs + delta;
                if (candidate > fromMs && (earliest is null || candidate < earliest.Value))
                    earliest = candidate;
            }
        }

        if (forecast.IsValid
            && (NormalizeFlags(forecast.WindowFlags) & mask) != 0
            && !IsForecastForDifferentPhase(schedule, activePhase, in phaseState, in forecast))
        {
            var predicted = forecast.DowntimeAtMs > nowMs
                ? forecast.DowntimeAtMs
                : nowMs == long.MaxValue ? long.MaxValue : nowMs + 1;
            if (predicted > fromMs && (earliest is null || predicted < earliest.Value))
                earliest = predicted;
        }

        return earliest;
    }

    private static bool IsForecastForDifferentPhase(
        TimelineSchedule schedule,
        TimelinePhase? activePhase,
        in TimelinePhaseState phaseState,
        in TimelineDowntimeForecast forecast)
    {
        var targetPhaseId = forecast.TargetPhaseId;
        var currentPhaseId = phaseState.PhaseId;
        if (string.IsNullOrEmpty(targetPhaseId) || string.IsNullOrEmpty(currentPhaseId))
            return false;

        if (string.Equals(currentPhaseId, targetPhaseId, StringComparison.Ordinal))
            return true;

        if (schedule.PhaseGraph is null || activePhase is null)
            return false;

        var transitions = activePhase.Transitions;
        for (var i = 0; i < transitions.Count; i++)
        {
            if (string.Equals(transitions[i].TargetPhaseId, targetPhaseId, StringComparison.Ordinal))
                return false;
        }

        return true;
    }

    private static TimelineWindowFlags NormalizeFlags(TimelineWindowFlags flags) =>
        (flags & TimelineWindowFlags.PlayerDead) != 0
            ? (flags & ~TimelineWindowFlags.PlayerDead) | TimelineWindowFlags.ActionLocked
            : flags;
}
