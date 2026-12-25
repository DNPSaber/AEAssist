using AEAssist4.CombatReplay.Benchmarks;
using AEAssist4.CombatReplay.Evaluation;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Replay;

/// <summary>
/// 五大核心离线四轴基准场景与门禁自动化回归测试：
/// 覆盖交替半场/钢铁月环多波优化（近战+法系）、多小怪极速转火（远敏）、击退双方案与 &lt;1.2s 回退（坦克）、
/// 离散位移火墙运动学安全与冲刺净收益（近战）、定向格挡/凝视/静止零失误门禁（近战）及 CLI 端到端出口校验。
/// </summary>
public sealed class FourAxisBuiltinBenchmarksRegressionTests
{
    [Fact]
    public void Scenario1_AlternatingWavesAndChariotDynamo_ReducesMovementMeleeOorAndCasterInterrupts()
    {
        var suite = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S1" });
        Assert.Equal(2, suite.TotalScenarios);
        Assert.True(suite.Passed, FormatFailureDetail(suite));

        var melee = Assert.Single(suite.Scenarios, static s => s.ScenarioId == "S1A_AlternatingWaves_Melee");
        Assert.True(melee.Passed, FormatFailureDetail(suite));
        Assert.True(melee.GateResult.MechanismPassed);
        Assert.Equal(0, melee.GateResult.Report.Mechanism.UnplannedHits);
        Assert.NotNull(melee.Comparison);
        Assert.True(melee.Comparison.Passed);
        Assert.True(melee.Comparison.MechanismZeroRegressionPassed);
        Assert.True(melee.Comparison.Delta.MoveDistanceReductionPct >= 15.0,
            $"Expected >=15% melee move reduction, got {melee.Comparison.Delta.MoveDistanceReductionPct:F1}%.");
        Assert.True(melee.Comparison.Delta.OutOfMeleeReductionPct >= 25.0,
            $"Expected >=25% melee OOR reduction, got {melee.Comparison.Delta.OutOfMeleeReductionPct:F1}%.");

        var caster = Assert.Single(suite.Scenarios, static s => s.ScenarioId == "S1B_AlternatingWaves_Caster");
        Assert.True(caster.Passed, FormatFailureDetail(suite));
        Assert.False(caster.GateResult.EvaluatedAsMeleeOrTank);
        Assert.Equal(0, caster.GateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0, caster.GateResult.Report.Output.InvoluntaryCastInterrupts);
        Assert.Equal(0L, caster.GateResult.Report.Output.OutOfMeleeRangeMs);
        Assert.NotNull(caster.Comparison);
        Assert.True(caster.Comparison.Passed);
        Assert.True(caster.Comparison.Delta.CastInterruptReductionCount >= 2,
            $"Expected >=2 fewer caster interrupts, got {caster.Comparison.Delta.CastInterruptReductionCount}.");
        Assert.True(caster.Comparison.Delta.MoveDistanceReductionPct >= 15.0,
            $"Expected >=15% caster move reduction, got {caster.Comparison.Delta.MoveDistanceReductionPct:F1}%.");
    }

    [Fact]
    public void Scenario2_MultiAddFastSwitch_SkipsOutOfRangeAndBlockedAndDropsInvincibleBossInSingleFrame()
    {
        var suite = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S2" });
        var scenario = Assert.Single(suite.Scenarios);

        Assert.True(scenario.Passed, FormatFailureDetail(suite));
        Assert.Equal("Machinist", scenario.PerspectiveJob);
        Assert.False(scenario.GateResult.EvaluatedAsMeleeOrTank);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0, scenario.GateResult.Report.TargetSwitch.MissedWindows);
        Assert.True(scenario.GateResult.Report.TargetSwitch.PriorityTargetWindows >= 4);
        Assert.True(scenario.GateResult.Report.TargetSwitch.SwitchLatencyP95Ms <= 16.0,
            $"Expected single-frame switch P95 <=16ms, got {scenario.GateResult.Report.TargetSwitch.SwitchLatencyP95Ms:F1}ms.");
        Assert.True(scenario.GateResult.Report.TargetSwitch.SwitchLatencyMaxMs <= 32L,
            $"Expected switch max <=32ms, got {scenario.GateResult.Report.TargetSwitch.SwitchLatencyMaxMs}ms.");
        Assert.NotNull(scenario.Comparison);
        Assert.True(scenario.Comparison.Passed);
        Assert.True(scenario.Comparison.Delta.TargetSwitchP95ReductionMs >= 100.0);
        Assert.Empty(scenario.InvariantFailures);
    }

    [Fact]
    public void Scenario3_KnockbackArbitration_PlanAKeepsZeroWastedMoveAndPlanBFallbackZeroHits()
    {
        var suite = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S3" });
        var scenario = Assert.Single(suite.Scenarios);

        Assert.True(scenario.Passed, FormatFailureDetail(suite));
        Assert.Equal("Warrior", scenario.PerspectiveJob);
        Assert.True(scenario.GateResult.EvaluatedAsMeleeOrTank);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0.0, scenario.GateResult.Report.Output.OutOfMeleeRangeRatio, 6);
        Assert.True(scenario.GateResult.Report.Movement.TotalMoveDistanceYalms <= 0.05);

        Assert.NotNull(scenario.SecondaryGateResult);
        Assert.True(scenario.SecondaryGateResult.Passed, FormatFailureDetail(suite));
        Assert.Equal(0, scenario.SecondaryGateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0, scenario.SecondaryGateResult.Report.Mechanism.FatalViolations);
        Assert.Equal(1.0, scenario.SecondaryGateResult.Report.Mechanism.MandatoryGoalSuccessRate, 6);

        Assert.NotNull(scenario.Comparison);
        Assert.True(scenario.Comparison.Passed);
        Assert.True(scenario.Comparison.Delta.MoveDistanceReductionPct >= 95.0);
        Assert.True(scenario.Comparison.Delta.OutOfMeleeReductionPct >= 95.0);
        Assert.Empty(scenario.InvariantFailures);
    }

    [Fact]
    public void Scenario4_MobilityEdgeAndSprint_RejectsSlideDashAcrossFireWallAndQuantifiesNetSavings()
    {
        var suite = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S4" });
        var scenario = Assert.Single(suite.Scenarios);

        Assert.True(scenario.Passed, FormatFailureDetail(suite));
        Assert.Equal("Ninja", scenario.PerspectiveJob);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0, scenario.GateResult.Report.Movement.WastedMobilityActionCount);
        Assert.True(scenario.GateResult.Report.Movement.Tier0MobilityCount >= 2);
        Assert.True(scenario.GateResult.Report.Movement.SprintTriggerCount >= 1);
        Assert.True(scenario.GateResult.Report.Movement.EstimatedWalkDistanceSavedYalms >= 20.0);
        Assert.True(scenario.GateResult.Report.Movement.EstimatedGcdsSaved >= 1.20);
        Assert.NotNull(scenario.Comparison);
        Assert.True(scenario.Comparison.Passed);
        Assert.Empty(scenario.InvariantFailures);
    }

    [Fact]
    public void Scenario5_DirectionalParryGazeAndStayStill_ZeroViolationsAndNoGazeContamination()
    {
        var suite = FourAxisBenchmarkRunner.RunAll(new FourAxisBenchmarkRunOptions { ScenarioFilter = "S5" });
        var scenario = Assert.Single(suite.Scenarios);

        Assert.True(scenario.Passed, FormatFailureDetail(suite));
        Assert.Equal("Monk", scenario.PerspectiveJob);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.UnplannedHits);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.FatalViolations);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.StayStillViolations);
        Assert.Equal(0, scenario.GateResult.Report.Mechanism.LookAwayViolations);
        Assert.Equal(1.0, scenario.GateResult.Report.Mechanism.MandatoryGoalSuccessRate, 6);
        Assert.Empty(scenario.InvariantFailures);
        Assert.Contains(scenario.Highlights, static h => h.Contains("parryContaminatedGaze=False", StringComparison.Ordinal));
    }

    [Fact]
    public async Task FullFourAxisBenchmarkSuite_CoversAllFourRolesAndCliExitsZeroWithValidJson()
    {
        var suite = FourAxisBenchmarkRunner.RunAll();
        Assert.True(suite.Passed, FormatFailureDetail(suite));
        Assert.Equal(8, suite.TotalScenarios);
        Assert.Equal(8, suite.PassedScenarios);
        Assert.Equal(0, suite.FailedScenarios);

        var roles = suite.Scenarios.Select(static s => s.Role).ToHashSet(StringComparer.Ordinal);
        Assert.Contains(nameof(JobRole.MeleeDps), roles);
        Assert.Contains(nameof(JobRole.MagicDps), roles);
        Assert.Contains(nameof(JobRole.Tank), roles);
        Assert.Contains(nameof(JobRole.RangedDps), roles);

        var scoreboard = FourAxisBenchmarkFormatter.FormatScoreboard(suite);
        Assert.Contains("FOUR-AXIS-BENCH verdict=PASS", scoreboard, StringComparison.Ordinal);

        var tempFile = Path.Combine(Path.GetTempPath(), $"ae4-four-axis-bench-{Guid.NewGuid():N}.json");
        try
        {
            var exitCode = await AEAssist4.CombatReplay.Program.Main(["four-axis-bench", "--out", tempFile, "--quiet"]);
            Assert.Equal(0, exitCode);
            Assert.True(File.Exists(tempFile));

            var json = await File.ReadAllTextAsync(tempFile, TestContext.Current.CancellationToken);
            var parsed = FourAxisBenchmarkFormatter.FromJson(json);
            Assert.True(parsed.Passed);
            Assert.Equal(8, parsed.TotalScenarios);
            Assert.Equal(0, parsed.FailedScenarios);

            var badExitCode = await AEAssist4.CombatReplay.Program.Main(["four-axis-bench", "--scenario", "DOES_NOT_EXIST", "--quiet"]);
            Assert.NotEqual(0, badExitCode);
        }
        finally
        {
            if (File.Exists(tempFile))
            {
                try { File.Delete(tempFile); } catch { }
            }
        }
    }

    private static string FormatFailureDetail(FourAxisBenchmarkSuiteReport suite) =>
        FourAxisBenchmarkFormatter.FormatScoreboard(suite);
}
