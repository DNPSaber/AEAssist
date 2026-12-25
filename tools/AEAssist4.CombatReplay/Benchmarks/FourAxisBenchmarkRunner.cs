using System.Diagnostics;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>
/// 离线六场景四轴自动化基准套件执行器：
/// 无需外部 FFLogs 缓存即可按确定性剧本依次执行 6 大核心基准场景（覆盖近战/法系/坦克/远敏 4 大职能），
/// 汇总所有四轴门禁、双版本防退化对比与专项不变量裁决。
/// </summary>
public static class FourAxisBenchmarkRunner
{
    /// <summary>运行内置全部（或过滤后）离线四轴基准场景并产出汇总报告。</summary>
    public static FourAxisBenchmarkSuiteReport RunAll(FourAxisBenchmarkRunOptions? options = null)
    {
        var opts = options ?? FourAxisBenchmarkRunOptions.Default;
        var filter = opts.ScenarioFilter?.Trim();
        var hasFilter = !string.IsNullOrWhiteSpace(filter);

        var sw = Stopwatch.StartNew();
        var results = new List<FourAxisBenchmarkScenarioResult>(8);

        if (!hasFilter || MatchesFilter(filter!, "S1", "S1A_AlternatingWaves_Melee", "S1B_AlternatingWaves_Caster"))
        {
            foreach (var r in ScenarioAlternatingWavesBenchmark.Run())
            {
                if (!hasFilter || MatchesSingle(filter!, r))
                    results.Add(r);
            }
        }

        if (!hasFilter || MatchesFilter(filter!, "S2", "S2_MultiAddFastSwitch_Ranged"))
            results.Add(ScenarioMultiAddSwitchBenchmark.Run());

        if (!hasFilter || MatchesFilter(filter!, "S3", "S3_KnockbackArbitration_Tank"))
            results.Add(ScenarioKnockbackArbitrationBenchmark.Run());

        if (!hasFilter || MatchesFilter(filter!, "S4", "S4_MobilityEdgeAndSprint_Melee"))
            results.Add(ScenarioMobilityEdgeBenchmark.Run());

        if (!hasFilter || MatchesFilter(filter!, "S5", "S5_ParryGazeStayStill_Melee"))
            results.Add(ScenarioParryGazeStayStillBenchmark.Run());

        if (!hasFilter || MatchesFilter(filter!, "S6", "S6A_BossRepositionApproach_Melee", "S6B_TimelineChoreographySoftDrift_CasterMelee"))
        {
            foreach (var r in ScenarioChoreographyAndApproachBenchmark.Run())
            {
                if (!hasFilter || MatchesSingle(filter!, r))
                    results.Add(r);
            }
        }

        sw.Stop();

        var passedCount = 0;
        for (var i = 0; i < results.Count; i++)
        {
            if (results[i].Passed)
                passedCount++;
        }

        var failedCount = results.Count - passedCount;
        return new FourAxisBenchmarkSuiteReport
        {
            Passed = results.Count > 0 && failedCount == 0,
            TotalScenarios = results.Count,
            PassedScenarios = passedCount,
            FailedScenarios = failedCount,
            ElapsedMs = sw.ElapsedMilliseconds,
            Scenarios = results,
        };
    }

    private static bool MatchesFilter(string filter, string group, params string[] ids)
    {
        if (string.Equals(filter, group, StringComparison.OrdinalIgnoreCase))
            return true;
        for (var i = 0; i < ids.Length; i++)
        {
            if (ids[i].Contains(filter, StringComparison.OrdinalIgnoreCase))
                return true;
        }
        return false;
    }

    private static bool MatchesSingle(string filter, FourAxisBenchmarkScenarioResult result) =>
        string.Equals(filter, result.ScenarioGroup, StringComparison.OrdinalIgnoreCase)
        || result.ScenarioId.Contains(filter, StringComparison.OrdinalIgnoreCase);
}
