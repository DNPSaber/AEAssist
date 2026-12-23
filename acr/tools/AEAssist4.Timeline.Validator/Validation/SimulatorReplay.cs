using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Simulation;
using AEAssist4.Timeline.Validator.Generation.Encounter;
using ReplayFightTimeline = AEAssist4.CombatReplay.ReplayFightTimeline;
using ReplayInputLoader = AEAssist4.CombatReplay.ReplayInputLoader;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>离线模拟器回放校验的单场结果：期望/实际阶段轨迹、通过与否与仿真规模。</summary>
public sealed record ReplaySimulationResult(
    string Fight,
    ReplayVisit[] Expected,
    ReplayVisit[] Actual,
    bool Passed,
    long SimulatedMs,
    int AppliedEvents);

/// <summary>
/// 回放模式（<c>replay-simulator</c>）：把上游 <see cref="ReplayFightTimeline"/> 按事件时间喂给
/// <see cref="SimulatedCombatWorld"/>，让时间轴阶段图在真实日志上跑一遍，再与独立回放判据按相同容差对账。
/// </summary>
public static class SimulatorReplay
{
    /// <summary>与 <see cref="EncounterReplay"/> 相同的入段时间/阶段时钟容差。</summary>
    public const int ToleranceMs = 500;

    private static readonly JsonSerializerOptions CacheJsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>用一场回放驱动模拟世界的阶段图；<paramref name="drop"/> 屏蔽主读条时同时作用于判据与实际轨迹。</summary>
    public static ReplaySimulationResult Run(
        TimelineSchedule schedule,
        ReplayOracle oracle,
        FflogsCachedFightBundle fight,
        ReplayFightTimeline replay,
        uint drop = 0,
        long stepMs = ReplayWorldPlayer.DefaultStepMs)
    {
        ArgumentNullException.ThrowIfNull(schedule);
        ArgumentNullException.ThrowIfNull(oracle);
        ArgumentNullException.ThrowIfNull(fight);
        ArgumentNullException.ThrowIfNull(replay);
        if (schedule.PhaseGraph is null)
            throw new FormatException("Missing phase graph.");
        if (stepMs <= 0 || stepMs > ToleranceMs)
            throw new ArgumentOutOfRangeException(nameof(stepMs), stepMs, $"Step must be in 1..{ToleranceMs} ms.");

        var expected = EncounterReplay.ResolveExpected(oracle, fight, drop);
        var world = new SimulatedCombatWorld();
        world.RecordDiagnostics = false;
        world.SetPlayer(SimulatedPlayer.Default with { Level = 100 });
        world.SetEncounter(world.Encounter with { InCombat = true, DutyState = DutyState.InProgress, IsHighEndDuty = true });
        var player = new ReplayWorldPlayer(world, replay, new FightSchedule(schedule), stepMs, drop);
        player.RunAll();

        var actual = new ReplayVisit[player.PhaseVisits.Count];
        for (var index = 0; index < actual.Length; index++)
        {
            var visit = player.PhaseVisits[index];
            actual[index] = new ReplayVisit(visit.PhaseId, visit.AtMs, visit.ElapsedMs);
        }

        return new ReplaySimulationResult(
            $"{fight.ReportCode}:{fight.FightId}",
            expected,
            actual,
            EncounterReplay.Matches(expected, actual),
            player.ElapsedMs,
            player.AppliedEvents);
    }

    /// <summary>读取副本轴、判据与缓存目录，逐场回放并输出 PASS/FAIL；任一场不符返回 1。</summary>
    public static int RunCommand(string encounterPath, string oraclePath, string cache, string? output, uint drop, string sampleSet, long stepMs)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(encounterPath));
        var schedule = TimelineScheduleReader.Read(document.RootElement.GetProperty("schedule"), encounterPath);
        if (schedule.PhaseGraph is null)
            throw new FormatException("Missing phase graph.");
        var oracle = EncounterAuthoringJson.Deserialize<ReplayOracle>(File.ReadAllText(oraclePath));
        var samples = sampleSet switch
        {
            "training" => oracle.Fights,
            "holdout" => oracle.Holdout,
            "confirmation" => oracle.Confirmation,
            _ => throw new FormatException("Expected --set training, holdout or confirmation."),
        };
        if (samples is not { Length: > 0 } || oracle.Fights is null
            || oracle.Fights.Concat(oracle.Holdout ?? []).Concat(oracle.Confirmation ?? []).GroupBy(k => k, StringComparer.OrdinalIgnoreCase).Any(g => g.Count() != 1))
            throw new FormatException("Expected distinct replay samples.");

        var results = new List<ReplaySimulationResult>();
        foreach (var key in samples)
        {
            if (string.IsNullOrEmpty(key) || key.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_'))
                throw new FormatException("Invalid fight key.");
            var path = Path.Combine(cache, key + ".json");
            var json = File.ReadAllText(path);
            var fight = JsonSerializer.Deserialize<FflogsCachedFightBundle>(json, CacheJsonOptions) ?? throw new FormatException(key);
            if (key != $"{fight.ReportCode}_{fight.FightId}")
                throw new FormatException($"Mismatched cache: {key}");
            var replay = ReplayInputLoader.LoadFromFflogsJson(json);
            var result = Run(schedule, oracle, fight, replay, drop, stepMs);
            results.Add(result);
            Console.WriteLine(
                $"{(result.Passed ? "PASS" : "FAIL")} {key}: {string.Join(" ", result.Actual.Select(v => $"{v.Phase}@{v.AtMs}"))} "
                + $"(events={result.AppliedEvents}, simMs={result.SimulatedMs})");
            if (!result.Passed)
                Console.WriteLine($"  expected: {string.Join(" ", result.Expected.Select(v => $"{v.Phase}@{v.AtMs}"))}");
        }

        if (output is not null)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
            File.WriteAllText(output, EncounterAuthoringJson.Serialize(results));
        }

        Console.WriteLine($"Passed {results.Count(r => r.Passed)}/{results.Count} simulator fights ({sampleSet}), tolerance={ToleranceMs}ms");
        return results.All(r => r.Passed) ? 0 : 1;
    }
}
