using AEAssist4.CombatReplay;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;

namespace AEAssist4.Simulator;

/// <summary>无头回放校验：把上游回放时间线喂给 <see cref="SimulatedCombatWorld"/> 并打印时间轴阶段轨迹；不开窗口、不碰 OpenGL。</summary>
internal static class ReplayCheck
{
    /// <summary>执行整场回放并返回一行汇总（供测试断言）。</summary>
    public static string Run(ReplayFightTimeline replay, FightSchedule? schedule)
    {
        ArgumentNullException.ThrowIfNull(replay);
        var world = new SimulatedCombatWorld();
        world.RecordDiagnostics = false;
        world.SetPlayer(SimulatedPlayer.Default with { Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        var player = new ReplayWorldPlayer(world, replay, schedule);
        player.RunAll();
        if (replay.Events.Count == 0)
            throw new InvalidOperationException($"--replay-check: replay '{replay.FightKey}' contains zero events.");
        if (schedule?.Timeline.PhaseGraph is not null && player.PhaseVisits.Count == 0)
            throw new InvalidOperationException($"--replay-check: encounter schedule has a phase graph but replay '{replay.FightKey}' recorded zero phase visits.");
        var phases = player.PhaseVisits.Count == 0
            ? "<none>"
            : string.Join(" ", player.PhaseVisits.Select(v => $"{v.PhaseId}@{v.AtMs}({v.ElapsedMs})"));
        var summary =
            $"replay-check ok: fight={replay.FightKey} simMs={player.ElapsedMs} events={player.AppliedEvents}/{replay.Events.Count} phases={phases}";
        Console.WriteLine(summary);
        return summary;
    }
}
