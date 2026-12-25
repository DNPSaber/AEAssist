namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>四轴合成回放序列批量计算入口（封装 <see cref="FourAxisMetricsTracker"/> 供离线评测与回归测试使用）。</summary>
public static class FourAxisMetricsCalculator
{
    /// <summary>对完整合成回放序列执行按时间合并推进并输出四轴评测报告。</summary>
    public static FourAxisEvaluationReport Compute(FourAxisReplaySequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        var tracker = new FourAxisMetricsTracker(sequence.StandardGcdSec);

        // 按时间顺序交错喂入离散位移与帧采样，保证位移落点同步先于后续帧徒步累加。
        var mobilityByTime = new List<FourAxisMobilityEvent>(sequence.MobilityEvents);
        mobilityByTime.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));

        var priorityByTime = new List<FourAxisPriorityTargetEvent>(sequence.PriorityTargetEvents);
        priorityByTime.Sort(static (a, b) => a.AtMs.CompareTo(b.AtMs));

        var mobCursor = 0;
        var prioCursor = 0;

        for (var i = 0; i < sequence.Frames.Count; i++)
        {
            var frame = sequence.Frames[i];

            while (prioCursor < priorityByTime.Count && priorityByTime[prioCursor].AtMs <= frame.AtMs)
                tracker.RecordPriorityTargetEvent(priorityByTime[prioCursor++]);

            while (mobCursor < mobilityByTime.Count && mobilityByTime[mobCursor].AtMs <= frame.AtMs)
            {
                var mob = mobilityByTime[mobCursor++];
                if (mob.IsSprint)
                    tracker.RecordSprintTriggered();
                else
                    tracker.RecordMobilityAction(mob.Tier, mob.DistanceYalms, mob.WasWasted, mob.NewPlayerX, mob.NewPlayerZ);
            }

            tracker.RecordFrame(in frame);
        }

        while (prioCursor < priorityByTime.Count)
            tracker.RecordPriorityTargetEvent(priorityByTime[prioCursor++]);

        while (mobCursor < mobilityByTime.Count)
        {
            var mob = mobilityByTime[mobCursor++];
            if (mob.IsSprint)
                tracker.RecordSprintTriggered();
            else
                tracker.RecordMobilityAction(mob.Tier, mob.DistanceYalms, mob.WasWasted, mob.NewPlayerX, mob.NewPlayerZ);
        }

        for (var i = 0; i < sequence.MechanicEvents.Count; i++)
            tracker.RecordMechanicEvent(sequence.MechanicEvents[i]);

        for (var i = 0; i < sequence.CastInterruptEvents.Count; i++)
        {
            var ci = sequence.CastInterruptEvents[i];
            tracker.RecordCastInterrupt(ci.IsInvoluntary, ci.IsUnforced);
        }

        for (var i = 0; i < sequence.PositionalEvents.Count; i++)
        {
            var pe = sequence.PositionalEvents[i];
            tracker.RecordPositionalOutcome(pe.HitNaturally, pe.CoveredByTrueNorth);
        }

        long? durationOverride = null;
        if (sequence.Frames.Count > 0)
        {
            var last = sequence.Frames[^1];
            var first = sequence.Frames[0];
            durationOverride = Math.Max(0L, (last.AtMs - first.AtMs) + Math.Max(0L, last.StepMs));
        }

        return tracker.FinalizeReport(
            fightKey: sequence.FightKey,
            encounterKey: sequence.EncounterKey,
            perspectiveJob: sequence.PerspectiveJob,
            strategyPresetId: sequence.StrategyPresetId,
            durationMsOverride: durationOverride,
            totalGcdCountOverride: sequence.CompletedGcdCount > 0 ? sequence.CompletedGcdCount : null);
    }
}
