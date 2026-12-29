using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Modules;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 宿主总控的复活无敌避险保护：玩家持有复活无敌「重生」（418）且检测到当前站位危险或无敌窗内即将迎来 AoE 时，
/// 暂缓自动释放技能以保留无敌时间；位置安全、无敌消失或倒计时已无法覆盖即将到来的伤害时自动放行。
/// </summary>
internal static class RaiseInvulnGuard
{
    /// <summary>FFXIV 复活起身后的无敌状态「重生」（Transcendent，持续约 5 秒，释放任何技能即解除）。</summary>
    public const uint TranscendentStatusId = 418u;

    /// <summary>无敌剩余时长未知时采用的默认 AoE 前瞻窗口（ms）。</summary>
    internal const long DefaultUpcomingAoeWindowMs = 5_000L;

    /// <summary>无敌前瞻窗口上界（ms），避免远期 AoE 误暂停循环。</summary>
    internal const long MaxUpcomingAoeWindowMs = 5_500L;

    /// <summary>服务器判定节拍与网络抖动容差（ms）。</summary>
    internal const long ServerTickToleranceMs = 300L;

    /// <summary>非 PvP 存活玩家当前是否持有有效的「重生」（418）状态。</summary>
    public static bool HasTranscendent(in CombatFrame frame) =>
        TryGetTranscendentRemainingMs(in frame, out _);

    /// <summary>读取本地玩家当前有效的「重生」（418）剩余毫秒；无状态、死亡或 PvP 时返回 false。</summary>
    public static bool TryGetTranscendentRemainingMs(in CombatFrame frame, out long? remainingMs)
    {
        if (frame.Encounter.IsPvp == true
            || frame.Player.IsDead == true
            || frame.Player.ObjectId == 0)
        {
            remainingMs = null;
            return false;
        }

        var playerId = frame.Player.ObjectId;
        var statuses = frame.Statuses.Span;
        var slot = frame.StatusIndex.First(statuses, playerId, TranscendentStatusId);
        if (slot >= 0)
        {
            for (var current = slot; current >= 0; current = frame.StatusIndex.Next(current))
            {
                if ((uint)current >= (uint)statuses.Length)
                    break;
                ref readonly var status = ref statuses[current];
                if (FrameQuery.IsStatusActive(in status))
                {
                    remainingMs = status.RemainingMs;
                    return true;
                }
            }

            remainingMs = null;
            return false;
        }

        if (!frame.StatusIndex.IsEmpty)
        {
            remainingMs = null;
            return false;
        }

        for (var i = 0; i < statuses.Length; i++)
        {
            ref readonly var status = ref statuses[i];
            if (status.TargetObjectId == playerId
                && status.StatusId == TranscendentStatusId
                && FrameQuery.IsStatusActive(in status))
            {
                remainingMs = status.RemainingMs;
                return true;
            }
        }

        remainingMs = null;
        return false;
    }

    /// <summary>计算当前无敌剩余时长对应的有效 AoE 前瞻窗口（ms）。</summary>
    internal static long ComputeUpcomingAoeHorizonMs(long? transcendentRemainingMs)
    {
        if (transcendentRemainingMs is not { } remaining)
            return DefaultUpcomingAoeWindowMs;
        return Math.Clamp(remaining + ServerTickToleranceMs, ServerTickToleranceMs, MaxUpcomingAoeWindowMs);
    }

    /// <summary>评估本帧是否应暂缓自动技能释放以保留复活无敌（零堆分配）。</summary>
    public static bool ShouldHoldActions(
        in CombatFrame frame,
        in WorldHintsFrameOutput worldHintsOutput,
        out long? transcendentRemainingMs,
        bool visualAssistPositionUnsafe = false,
        long? visualAssistNextAoeInMs = null,
        IReadOnlySet<uint>? knownAoeActions = null,
        TimelineSchedule? timelineSchedule = null,
        TimelinePhaseState timelinePhaseState = default,
        long? partyMarkerImpactAtMs = null)
    {
        if (!TryGetTranscendentRemainingMs(in frame, out transcendentRemainingMs))
            return false;

        var nowMs = frame.Header.SampledAtMs;
        var horizonMs = ComputeUpcomingAoeHorizonMs(transcendentRemainingMs);
        var worldHints = worldHintsOutput.WorldHints;

        // 1. 当前站位处于活跃危险区（来自内置机制求解器、BMR 或纯视觉辅助模式）。
        if (worldHints.IsPositionSafe == false || visualAssistPositionUnsafe)
            return true;

        // 2. 求解器预测脚下站位已不安全或将在无敌窗内被地面 AoE 覆盖（排除未知地面采样导致的纯地形限制）。
        if (worldHints.CasterMobility.IsAvailable && !worldHintsOutput.IsTerrainOnlyCastLimit)
        {
            var dwellMs = worldHints.CasterMobility.ExpectedSafeDwellAtCurrentMs;
            if (dwellMs < 0 || (dwellMs > 0 && dwellMs <= horizonMs))
                return true;
        }

        // 3. 世界提示或视觉辅助上报无敌窗内即将命中全屏团伤或个人必吃 AoE。
        if (worldHints.NextGuaranteedSelfDamageInMs is { } nextSelfDamageMs
            && nextSelfDamageMs >= 0
            && nextSelfDamageMs <= horizonMs)
        {
            return true;
        }

        if (worldHintsOutput.RaidwideAtMs is { } raidwideAtMs
            && IsImpactWithinHorizon(raidwideAtMs, nowMs, horizonMs))
        {
            return true;
        }

        if (visualAssistNextAoeInMs is { } vaAoeMs
            && vaAoeMs >= 0
            && vaAoeMs <= horizonMs)
        {
            return true;
        }

        // 4. 宿主原生兜底：即使未启用机制避险与 BMR，仍可按伤害特效标记、敌方 AoE 读条与副本时间轴事件感知即将到来的 AoE。
        if (partyMarkerImpactAtMs is { } markerAtMs
            && IsImpactWithinHorizon(markerAtMs, nowMs, horizonMs))
        {
            return true;
        }

        if (HasUpcomingEnemyAoeCast(in frame, knownAoeActions, timelineSchedule, timelinePhaseState.PhaseId, horizonMs))
            return true;

        if (HasUpcomingTimelineAoeEvent(in frame, timelineSchedule, in timelinePhaseState, horizonMs))
            return true;

        return false;
    }

    private static bool IsImpactWithinHorizon(long impactAtMs, long nowMs, long horizonMs)
    {
        var remainingMs = impactAtMs - nowMs;
        return remainingMs >= 0 && remainingMs <= horizonMs;
    }

    private static bool IsAoeTimelineEventKind(TimelineEncounterEventKind kind) =>
        kind is TimelineEncounterEventKind.Raidwide
            or TimelineEncounterEventKind.MultiHit
            or TimelineEncounterEventKind.Bleed
            or TimelineEncounterEventKind.Stack
            or TimelineEncounterEventKind.Spread;

    private static bool HasUpcomingEnemyAoeCast(
        in CombatFrame frame,
        IReadOnlySet<uint>? knownAoeActions,
        TimelineSchedule? schedule,
        string? phaseId,
        long horizonMs)
    {
        if (knownAoeActions is null && schedule is null)
            return false;

        var phaseEvents = FindPhaseEvents(schedule, phaseId);
        var globalEvents = schedule?.Events;
        foreach (ref readonly var enemy in frame.Entities.Span)
        {
            if (enemy is not
                {
                    ObjectId: > 0,
                    Category: CombatEntityCategory.Hostile,
                    IsHostile: true,
                    IsDead: false,
                    IsDummy: not true,
                    IsCasting: true,
                    CastActionId: > 0 and { } actionId,
                    CastRemainingMs: >= 0 and { } remainingMs
                })
            {
                continue;
            }

            if (remainingMs > horizonMs)
                continue;

            if (knownAoeActions?.Contains(actionId) == true)
                return true;

            if (MatchesAoeTimelineAction(phaseEvents, actionId, phaseId: null)
                || MatchesAoeTimelineAction(globalEvents, actionId, phaseId))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HasUpcomingTimelineAoeEvent(
        in CombatFrame frame,
        TimelineSchedule? schedule,
        in TimelinePhaseState phaseState,
        long horizonMs)
    {
        if (schedule is null)
            return false;

        var phaseId = phaseState.PhaseId;
        var hasGlobalCombatTime = frame.Encounter is { InCombat: true, CombatElapsedMs: { } };
        var combatElapsedMs = hasGlobalCombatTime ? frame.Encounter.CombatElapsedMs!.Value : 0L;

        if (phaseId is not null)
        {
            var phaseEvents = FindPhaseEvents(schedule, phaseId);
            if (HasEventWithinHorizon(phaseEvents, phaseState.PhaseElapsedMs, horizonMs))
                return true;
        }

        if (phaseId is not null || hasGlobalCombatTime)
        {
            var globalEvents = schedule.Events;
            for (var i = 0; i < globalEvents.Count; i++)
            {
                var ev = globalEvents[i];
                if (!IsAoeTimelineEventKind(ev.Kind))
                    continue;

                long elapsedMs;
                if (ev.PhaseId is null)
                {
                    if (!hasGlobalCombatTime)
                        continue;
                    elapsedMs = combatElapsedMs;
                }
                else if (phaseId is not null && string.Equals(ev.PhaseId, phaseId, StringComparison.Ordinal))
                {
                    elapsedMs = phaseState.PhaseElapsedMs;
                }
                else
                {
                    continue;
                }

                var remainingMs = ev.ImpactAtMs - elapsedMs;
                if (remainingMs >= 0 && remainingMs <= horizonMs)
                    return true;
            }
        }

        return false;
    }

    private static IReadOnlyList<TimelineEncounterEvent>? FindPhaseEvents(TimelineSchedule? schedule, string? phaseId)
    {
        if (phaseId is null || schedule?.PhaseGraph is not { } graph)
            return null;

        var phases = graph.Phases;
        for (var i = 0; i < phases.Count; i++)
        {
            if (string.Equals(phases[i].Id, phaseId, StringComparison.Ordinal))
                return phases[i].Events;
        }

        return null;
    }

    private static bool MatchesAoeTimelineAction(IReadOnlyList<TimelineEncounterEvent>? events, uint actionId, string? phaseId)
    {
        if (events is null)
            return false;

        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (!IsAoeTimelineEventKind(ev.Kind))
                continue;
            if (ev.PhaseId is not null && !string.Equals(ev.PhaseId, phaseId, StringComparison.Ordinal))
                continue;
            if (ev.MatchesActionId(actionId))
                return true;
        }

        return false;
    }

    private static bool HasEventWithinHorizon(IReadOnlyList<TimelineEncounterEvent>? events, long elapsedMs, long horizonMs)
    {
        if (events is null)
            return false;

        for (var i = 0; i < events.Count; i++)
        {
            var ev = events[i];
            if (!IsAoeTimelineEventKind(ev.Kind))
                continue;

            var remainingMs = ev.ImpactAtMs - elapsedMs;
            if (remainingMs >= 0 && remainingMs <= horizonMs)
                return true;
        }

        return false;
    }
}
