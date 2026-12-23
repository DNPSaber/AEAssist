using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Simulation;

/// <summary>
/// 回放用时间轴整形：保留窗口、阶段图、事件与应对轴载荷，去掉静态目标表。
/// 回放的目标实体、可选中与血量全部来自日志；若保留目标表，时间轴会再造一份同名实体并按
/// 目标表覆盖日志记录的可选中边沿，阶段触发就不再是回放事实。
/// </summary>
public static class ReplayWorldSchedule
{
    /// <summary>去掉目标表后的时间轴副本；本来就没有目标时原样返回。</summary>
    public static TimelineSchedule WithoutTargets(TimelineSchedule schedule)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        if (schedule.Targets.Count == 0)
            return schedule;
        return new TimelineSchedule(
                schedule.LengthMs,
                schedule.Segments,
                schedule.DotBlacklist,
                [],
                schedule.BurstWindows,
                schedule.Events,
                schedule.PhaseGraph)
            .WithResponsePayload(schedule.ResponsePayload);
    }
}
