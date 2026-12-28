using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine;

/// <summary>
/// 把当帧现场来源（WorldHints、CasterMobility、HP 退场边、分段停手、时间轴阶段窗口/事件、减伤归属信息、
/// 当前目标与现场读条）与可选 forecast v1 注解收集为同一份投影输入。只读框架/时间轴对象，不修改任何原护栏输入。
/// 注解与阶段窗口的 Ms 字段按阶段入口相对时间解释；世界提示/现场读条按采样时点相对时间解释。
/// </summary>
internal static class EncounterForecastSourceCollector
{
    private const int ShortHorizonMs = ForecastLimits.ShortHorizonMs;
    private const int PlanHorizonMs = ForecastLimits.PlanHorizonMs;

    public static EncounterForecastInput Collect(
        ICombatFrame frame,
        TimelineSchedule? schedule,
        TimelinePhaseState phaseState,
        long runGeneration,
        TimelineDowntimeForecast downtimeForecast,
        EncounterForecastAnnotation? annotation,
        long contentRevision,
        string? dutyKey,
        IReadOnlyDictionary<string, ulong>? targetKeys = null,
        IReadOnlyDictionary<string, ulong>? anchorKeys = null)
    {
        ArgumentNullException.ThrowIfNull(frame);
        var sampledAtMs = frame.Header.SampledAtMs;
        var phaseId = phaseState.PhaseId;
        var phaseElapsedMs = phaseState.PhaseElapsedMs;
        var windows = new List<ForecastInputWindow>(32);
        var coverage = new List<ForecastCoverageInterval>(8);

        // ── 可选 forecast v1 注解（同目录同名伴随文件，已通过绑定校验）──
        if (annotation is not null && !string.IsNullOrEmpty(phaseId))
        {
            var partySlot = frame.Player.PartyPosition;
            for (var index = 0; index < annotation.Coverage.Count; index++)
            {
                var entry = annotation.Coverage[index];
                if (!string.Equals(entry.PhaseId, phaseId, StringComparison.Ordinal) || !entry.Slots.Matches(partySlot))
                    continue;
                coverage.Add(new ForecastCoverageInterval(
                    entry.Partition,
                    entry.StartMs - phaseElapsedMs,
                    entry.EndMs - phaseElapsedMs));
            }

            for (var index = 0; index < annotation.Windows.Count; index++)
            {
                var entry = annotation.Windows[index];
                if (!string.Equals(entry.PhaseId, phaseId, StringComparison.Ordinal) || !entry.Slots.Matches(partySlot))
                    continue;

                var startOffset = entry.StartMs - phaseElapsedMs;
                var endOffset = entry.EndMs - phaseElapsedMs;
                if (endOffset <= 0)
                    continue;

                var eventId = StableId("annotation:" + entry.PhaseId + ":" + entry.Id);
                switch (entry.Kind)
                {
                    case ForecastWindowKind.Move:
                        windows.Add(new ForecastInputWindow
                        {
                            Source = ForecastSourceKind.ForecastAnnotation,
                            Kind = ForecastWindowKind.Move,
                            EventId = eventId,
                            Occurrence = 0,
                            StartOffsetMs = Math.Max(0, startOffset),
                            EndOffsetMs = Math.Min(PlanHorizonMs, endOffset),
                            DeadlineOffsetMs = Math.Max(0, entry.DeadlineMs - phaseElapsedMs),
                            DistanceYalms = entry.DistanceYalms,
                            Probability = 1f,
                            Continuous = entry.Continuous
                        });
                        break;

                    case ForecastWindowKind.Disengage:
                        if (targetKeys is null || entry.TargetKey is null || !targetKeys.TryGetValue(entry.TargetKey, out var targetSubject) || targetSubject == 0)
                            break; // 目标不可解析则该项未知：不产生正向或否定证据
                        windows.Add(new ForecastInputWindow
                        {
                            Source = ForecastSourceKind.ForecastAnnotation,
                            Kind = ForecastWindowKind.Disengage,
                            EventId = eventId,
                            AffectedSubject = targetSubject,
                            StartOffsetMs = Math.Max(0, startOffset),
                            EndOffsetMs = Math.Min(PlanHorizonMs, endOffset),
                            DeadlineOffsetMs = Math.Max(0, startOffset),
                            MinRangeYalms = entry.MinRangeYalms,
                            MaxRangeYalms = entry.MaxRangeYalms,
                            Probability = 1f
                        });
                        break;

                    case ForecastWindowKind.Station:
                        if (anchorKeys is null || entry.AnchorKey is null || !anchorKeys.TryGetValue(entry.AnchorKey, out var anchorSubject) || anchorSubject == 0)
                            break; // 锚点不可解析则该项未知
                        windows.Add(new ForecastInputWindow
                        {
                            Source = ForecastSourceKind.ForecastAnnotation,
                            Kind = ForecastWindowKind.Station,
                            EventId = eventId,
                            AffectedSubject = anchorSubject,
                            StartOffsetMs = Math.Max(0, startOffset),
                            EndOffsetMs = Math.Min(PlanHorizonMs, endOffset),
                            DeadlineOffsetMs = Math.Max(0, startOffset),
                            Probability = 1f
                        });
                        break;
                }
            }
        }

        var phase = FindPhase(schedule, phaseId);
        if (phase is not null && !string.IsNullOrEmpty(phaseId))
        {
            // ── v4 阶段窗口：目标无敌/行动锁/停手，保持种类区分 ──
            var phaseWindows = phase.Windows;
            for (var index = 0; index < phaseWindows.Count; index++)
            {
                var script = phaseWindows[index];
                if (script.TargetId is not null)
                    continue; // 目标作用域窗口需要对象绑定，未解析时不臆造
                var flags = script.Window;
                if ((flags & TimelineWindowFlags.PlayerDead) != 0)
                    flags = (flags & ~TimelineWindowFlags.PlayerDead) | TimelineWindowFlags.ActionLocked;
                ForecastWindowKind kind;
                if ((flags & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) != 0)
                    kind = ForecastWindowKind.TargetUntargetable;
                else if ((flags & TimelineWindowFlags.ActionLocked) != 0)
                    kind = ForecastWindowKind.ActionLock;
                else
                    continue;

                var start = script.OffsetMs - phaseElapsedMs;
                var end = start + script.DurationMs;
                if (end <= 0)
                    continue;
                windows.Add(new ForecastInputWindow
                {
                    Source = ForecastSourceKind.Timeline,
                    Kind = kind,
                    EventId = StableId("timeline.window:" + phase.Id + ":" + index + ":" + script.OffsetMs),
                    Occurrence = 0,
                    StartOffsetMs = start,
                    EndOffsetMs = Math.Min(PlanHorizonMs, end),
                    DeadlineOffsetMs = Math.Max(0, start),
                    Probability = 1f,
                    IsHard = true
                });
            }

            // ── v4 阶段事件：伤害/减伤归属信息只读投影；仅击退类控制显式投影位移需求，绝不从伤害凭空生成走位 ──
            var phaseEvents = phase.Events;
            for (var index = 0; index < phaseEvents.Count; index++)
            {
                var ev = phaseEvents[index];
                var impactOffset = ev.ImpactAtMs - phaseElapsedMs;
                if (impactOffset < -1_000 || impactOffset > PlanHorizonMs)
                    continue;
                var kind = MapEventKind(ev.Kind);
                var eventId = StableId("timeline.event:" + ev.Id);
                if (kind == ForecastWindowKind.Move)
                {
                    var start = Math.Max(0, impactOffset);
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.Timeline,
                        Kind = ForecastWindowKind.Move,
                        EventId = eventId,
                        Occurrence = 0,
                        StartOffsetMs = start,
                        EndOffsetMs = Math.Min(PlanHorizonMs, start + 1_000),
                        DeadlineOffsetMs = start,
                        DistanceYalms = 0f,
                        Probability = 1f,
                        IsHard = true
                    });
                }
                else
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.Timeline,
                        Kind = ForecastWindowKind.Damage,
                        EventId = eventId,
                        Occurrence = 0,
                        StartOffsetMs = Math.Max(0, impactOffset),
                        EndOffsetMs = Math.Min(PlanHorizonMs, Math.Max(0, impactOffset) + 500),
                        DeadlineOffsetMs = Math.Max(0, impactOffset),
                        Probability = 1f
                    });
                }
            }

            // ── 现场读条：优先按同目标/同动作/命中窗口唯一匹配合并到轴事件（只计一次、修正时刻）；歧义保留独立证据 ──
            var entities = frame.Entities.Span;
            for (var e = 0; e < entities.Length; e++)
            {
                ref readonly var entity = ref entities[e];
                if (entity.IsCasting != true || entity.CastActionId is not { } castActionId || castActionId == 0)
                    continue;
                if (entity.IsDead == true || entity.IsHostile == false)
                    continue;
                if (entity.CastRemainingMs is not { } remaining || remaining < 0 || remaining > PlanHorizonMs)
                    continue;

                var matchedIndex = -1;
                var matchedCount = 0;
                for (var index = 0; index < phaseEvents.Count; index++)
                {
                    var ev = phaseEvents[index];
                    if (!ev.MatchesActionId(castActionId))
                        continue;
                    var axisImpact = ev.ImpactAtMs - phaseElapsedMs;
                    if (Math.Abs(axisImpact - remaining) > 1_500)
                        continue;
                    matchedCount++;
                    matchedIndex = index;
                }

                if (matchedCount == 1)
                {
                    var ev = phaseEvents[matchedIndex];
                    var kind = MapEventKind(ev.Kind);
                    var eventId = StableId("timeline.event:" + ev.Id);
                    if (kind == ForecastWindowKind.Move)
                    {
                        windows.Add(new ForecastInputWindow
                        {
                            Source = ForecastSourceKind.LiveCast,
                            Kind = ForecastWindowKind.Move,
                            EventId = eventId,
                            Occurrence = 0,
                            StartOffsetMs = remaining,
                            EndOffsetMs = remaining + 1_000,
                            DeadlineOffsetMs = remaining,
                            DistanceYalms = 0f,
                            Probability = 1f,
                            IsHard = true
                        });
                    }
                    else
                    {
                        windows.Add(new ForecastInputWindow
                        {
                            Source = ForecastSourceKind.LiveCast,
                            Kind = ForecastWindowKind.Damage,
                            EventId = eventId,
                            Occurrence = 0,
                            StartOffsetMs = remaining,
                            EndOffsetMs = remaining + 500,
                            DeadlineOffsetMs = remaining,
                            Probability = 1f
                        });
                    }
                }
                else
                {
                    // 无法唯一关联：保留独立现场证据，不改写任何轴事件，也不累计第二份预算。
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.LiveCast,
                        Kind = ForecastWindowKind.Damage,
                        EventId = StableId("livecast:" + entity.ObjectId + ":" + castActionId),
                        Occurrence = 0,
                        StartOffsetMs = remaining,
                        EndOffsetMs = remaining + 500,
                        DeadlineOffsetMs = remaining,
                        Probability = 1f
                    });
                }
            }
        }

        // ── 外部世界提示：只投影明确报告的限制，不把空提示当作肯定安全 ──
        var hints = frame.WorldHints;
        var plan = hints.MovementPlan;
        if (plan.IsAvailable)
        {
            for (var index = 0; index < plan.SegmentCount && index < MovementPlanIntent.MaxSegments; index++)
            {
                var segment = plan.GetSegment(index);
                var start = Math.Max(0, segment.StartEarliestMs);
                var end = Math.Max(start + 1, segment.DeadlineMs);
                if (end > PlanHorizonMs)
                    end = PlanHorizonMs;
                if (end <= start)
                    continue;
                windows.Add(new ForecastInputWindow
                {
                    Source = ForecastSourceKind.WorldHints,
                    Kind = ForecastWindowKind.Move,
                    EventId = StableId("worldhints.move:" + index),
                    Occurrence = index,
                    StartOffsetMs = start,
                    EndOffsetMs = end,
                    DeadlineOffsetMs = Math.Max(start, segment.DeadlineMs),
                    DistanceYalms = segment.DistanceYalms,
                    Probability = segment.Probability > 0f ? Math.Clamp(segment.Probability, 0f, 1f) : 1f,
                    Continuous = segment.MaxSingleStopMs <= 0,
                    IsHard = false
                });
            }

            // 移动计划声明的视界是目标可选中/位移评估的视界；只在该实际视界内提供 Known，空提示不生成覆盖。
            if (plan.HorizonMs > 0)
                coverage.Add(new ForecastCoverageInterval(ForecastPartition.Targetable, 0, Math.Min(plan.HorizonMs, ShortHorizonMs)));

            if (plan.NextUntargetableInMs >= 0)
            {
                var start = plan.NextUntargetableInMs;
                var duration = plan.NextUntargetableDurationMs;
                var endUnknown = duration <= 0;
                var end = endUnknown ? Math.Min(ShortHorizonMs, start + ShortHorizonMs) : Math.Min(PlanHorizonMs, start + duration);
                if (end > start)
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.WorldHints,
                        Kind = ForecastWindowKind.TargetUntargetable,
                        EventId = StableId("worldhints.nextUntargetable"),
                        StartOffsetMs = start,
                        EndOffsetMs = end,
                        DeadlineOffsetMs = start,
                        Probability = 1f,
                        IsHard = true,
                        EndUnknown = endUnknown
                    });
                }
            }

            if (plan.CurrentlyUntargetable)
            {
                windows.Add(new ForecastInputWindow
                {
                    Source = ForecastSourceKind.WorldHints,
                    Kind = ForecastWindowKind.TargetUntargetable,
                    EventId = StableId("worldhints.currentlyUntargetable"),
                    StartOffsetMs = 0,
                    EndOffsetMs = ShortHorizonMs,
                    DeadlineOffsetMs = 0,
                    Probability = 1f,
                    IsHard = true,
                    EndUnknown = true
                });
            }
        }

        if (hints.NextDowntimeInMs is >= 0 and var downtimeIn)
        {
            var start = downtimeIn;
            var endUnknown = hints.NextDowntimeEndInMs is not >= 0;
            var rawEnd = hints.NextDowntimeEndInMs ?? Math.Min(ShortHorizonMs, start + ShortHorizonMs);
            var end = endUnknown ? rawEnd : Math.Min(PlanHorizonMs, rawEnd);
            if (end > start)
            {
                windows.Add(new ForecastInputWindow
                {
                    Source = ForecastSourceKind.Downtime,
                    Kind = ForecastWindowKind.Downtime,
                    EventId = StableId("worldhints.downtime"),
                    StartOffsetMs = start,
                    EndOffsetMs = end,
                    DeadlineOffsetMs = start,
                    Probability = 1f,
                    IsHard = true,
                    EndUnknown = endUnknown
                });
            }
        }

        if (hints.ImminentSpecialMode is WorldSpecialMode.Pyretic or WorldSpecialMode.Freezing)
        {
            windows.Add(new ForecastInputWindow
            {
                Source = ForecastSourceKind.WorldHints,
                Kind = ForecastWindowKind.CastHold,
                EventId = StableId("worldhints.special:" + (byte)hints.ImminentSpecialMode),
                StartOffsetMs = 0,
                EndOffsetMs = ShortHorizonMs,
                DeadlineOffsetMs = 0,
                Probability = 1f,
                IsHard = true,
                EndUnknown = true
            });
        }

        // ── 读条职业机动/驻留提示：保留短期概率；20s 字段不是连续 20s 几何覆盖的证据 ──
        var caster = hints.CasterMobility;
        if (caster.IsAvailable)
        {
            if (caster.HasStochasticPrior && caster.TimeUntilMandatoryMoveMs >= 0 && caster.StochasticMoveProb > 0f)
            {
                var start = Math.Max(0, caster.TimeUntilMandatoryMoveMs);
                var duration = Math.Max(1, caster.RequiredMoveDurationMs);
                var end = Math.Min(PlanHorizonMs, start + duration);
                if (end > start)
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.CasterMobility,
                        Kind = ForecastWindowKind.Move,
                        EventId = StableId("caster.stochastic.move"),
                        StartOffsetMs = start,
                        EndOffsetMs = end,
                        DeadlineOffsetMs = start,
                        DistanceYalms = caster.RequiredMoveDistanceYalms,
                        Probability = Math.Clamp(caster.StochasticMoveProb, 0f, 1f),
                        IsHard = caster.StochasticMoveProb >= 0.999f
                    });
                }
            }

            if (caster.HasStochasticPrior && caster.StochasticStationDwellProb > 0f && caster.StochasticWindowHorizonMs > 0)
            {
                var horizon = Math.Min(caster.StochasticWindowHorizonMs, 20_000);
                if (horizon > 0)
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.CasterMobility,
                        Kind = ForecastWindowKind.Station,
                        EventId = StableId("caster.stochastic.station"),
                        StartOffsetMs = 0,
                        EndOffsetMs = horizon,
                        DeadlineOffsetMs = 0,
                        Probability = Math.Clamp(caster.StochasticStationDwellProb, 0f, 1f)
                    });
                }
            }

            if (caster.UpcomingMoveDeadlineMs >= 0)
            {
                var deadline = caster.UpcomingMoveDeadlineMs;
                var start = Math.Max(0, deadline - 1_500);
                var end = Math.Min(PlanHorizonMs, deadline + 500);
                if (end > start)
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.CasterMobility,
                        Kind = ForecastWindowKind.Move,
                        EventId = StableId("caster.upcoming.move"),
                        StartOffsetMs = start,
                        EndOffsetMs = end,
                        DeadlineOffsetMs = deadline,
                        Probability = 1f
                    });
                }
            }
        }

        // ── 停手：分段停手的 HP 退场边短期外推；持续时间未知不得假设延续 60s（证据上限 6s）──
        // DowntimeAtMs 与 TimelineDowntimeForecaster / CombatRoutineService / CombatObjectiveBuilder 同用 CombatElapsedMs 时基。
        if (downtimeForecast.IsValid && downtimeForecast.DowntimeAtMs > 0
            && frame.Encounter.CombatElapsedMs is { } combatElapsedMs && combatElapsedMs >= 0)
        {
            var offset = downtimeForecast.DowntimeAtMs - combatElapsedMs;
            if (offset < ShortHorizonMs)
            {
                var start = Math.Max(0, offset);
                windows.Add(new ForecastInputWindow
                {
                    Source = ForecastSourceKind.HpExit,
                    Kind = ForecastWindowKind.Downtime,
                    EventId = StableId("hpexit:" + (downtimeForecast.TargetPhaseId ?? string.Empty)),
                    StartOffsetMs = start,
                    EndOffsetMs = ShortHorizonMs,
                    DeadlineOffsetMs = start,
                    Probability = 1f,
                    IsHard = true,
                    EndUnknown = true
                });
            }
        }

        // ── 框架当前禁读条与当前目标不可选中（现场硬限制，未知不得放宽）──
        var castsHeld = frame.HoldCasts;
        if (castsHeld)
        {
            windows.Add(new ForecastInputWindow
            {
                Source = ForecastSourceKind.Mechanics,
                Kind = ForecastWindowKind.CastHold,
                EventId = StableId("frame.holdcasts"),
                StartOffsetMs = 0,
                EndOffsetMs = ShortHorizonMs,
                DeadlineOffsetMs = 0,
                Probability = 1f,
                IsHard = true,
                EndUnknown = true
            });
        }

        if (frame.CurrentTarget.ObjectId is { } targetId && targetId != 0)
        {
            var entities = frame.Entities.Span;
            for (var e = 0; e < entities.Length; e++)
            {
                ref readonly var entity = ref entities[e];
                if (entity.ObjectId != targetId)
                    continue;
                if (entity.IsTargetable == false || entity.IsDead == true)
                {
                    windows.Add(new ForecastInputWindow
                    {
                        Source = ForecastSourceKind.Target,
                        Kind = ForecastWindowKind.TargetUntargetable,
                        EventId = StableId("target.untargetable:" + targetId),
                        AffectedSubject = targetId,
                        StartOffsetMs = 0,
                        EndOffsetMs = ShortHorizonMs,
                        DeadlineOffsetMs = 0,
                        Probability = 1f,
                        IsHard = true,
                        EndUnknown = true
                    });
                }

                break;
            }
        }

        var projectionEnabled = annotation is not null
            || phase is not null
            || hints.IsAvailable
            || plan.IsAvailable
            || caster.IsAvailable
            || downtimeForecast.IsValid
            || castsHeld
            || windows.Count > 0
            || coverage.Count > 0;

        return new EncounterForecastInput
        {
            SampledAtMs = sampledAtMs,
            RunGeneration = runGeneration,
            PhaseVisit = phaseState.TransitionCount,
            PhaseId = phaseId,
            DutyKey = annotation?.DutyKey ?? dutyKey,
            StrategyId = annotation?.StrategyId,
            PartySlot = frame.Player.PartyPosition,
            ContentRevision = contentRevision,
            ProjectionEnabled = projectionEnabled,
            CastsHeld = castsHeld,
            ActionLocked = false,
            MaxCastTimeHintMs = hints.MaxCastTimeMs is >= 0 ? hints.MaxCastTimeMs : null,
            Windows = windows,
            Coverage = coverage
        };
    }

    private static TimelinePhase? FindPhase(TimelineSchedule? schedule, string? phaseId)
    {
        if (schedule?.PhaseGraph is not { } graph || string.IsNullOrEmpty(phaseId))
            return null;
        var phases = graph.Phases;
        for (var index = 0; index < phases.Count; index++)
        {
            if (string.Equals(phases[index].Id, phaseId, StringComparison.Ordinal))
                return phases[index];
        }

        return null;
    }

    private static ForecastWindowKind MapEventKind(TimelineEncounterEventKind kind)
        => kind == TimelineEncounterEventKind.Knockback ? ForecastWindowKind.Move : ForecastWindowKind.Damage;

    /// <summary>稳定非零事件散列 ID（跨帧/跨进程稳定，不使用运行时随机 HashCode）。</summary>
    internal static int StableId(string text)
    {
        var hash = 2166136261u;
        for (var index = 0; index < text.Length; index++)
        {
            hash ^= text[index];
            hash *= 16777619u;
        }

        return hash == 0 ? 1 : (int)(hash & 0x7FFFFFFF);
    }
}
