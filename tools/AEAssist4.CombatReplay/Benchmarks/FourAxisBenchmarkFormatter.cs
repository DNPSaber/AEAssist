using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>离线五场景四轴基准套件的 JSON 序列化器与控制台可读记分牌格式化器（纯 ASCII）。</summary>
public static class FourAxisBenchmarkFormatter
{
    private static readonly JsonSerializerOptions PrettyOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private static readonly JsonSerializerOptions CompactOptions = new()
    {
        WriteIndented = false,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>将完整基准套件报告序列化为 JSON。</summary>
    public static string ToJson(FourAxisBenchmarkSuiteReport report, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, indented ? PrettyOptions : CompactOptions);
    }

    /// <summary>从 JSON 反序列化基准套件报告。</summary>
    public static FourAxisBenchmarkSuiteReport FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<FourAxisBenchmarkSuiteReport>(json, PrettyOptions)
            ?? throw new FormatException("Failed to deserialize FourAxisBenchmarkSuiteReport JSON.");
    }

    /// <summary>渲染可读四轴记分牌表格、双版本差值对比表与失败归因摘要（纯 ASCII）。</summary>
    public static string FormatScoreboard(FourAxisBenchmarkSuiteReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(2048);

        sb.AppendLine("============================================================================================================================");
        sb.AppendLine(string.Create(
            inv,
            $" AEAssist4 Four-Axis Benchmark Gate Suite | Verdict: {(report.Passed ? "PASS" : "FAIL")} | " +
            $"Scenarios: {report.PassedScenarios}/{report.TotalScenarios} passed | Elapsed: {report.ElapsedMs} ms"));
        sb.AppendLine("============================================================================================================================");
        sb.AppendLine(string.Format(
            inv,
            "{0,-32} {1,-10} {2,-5} {3,-14} {4,-26} {5,-15} {6,-28}",
            "ScenarioId",
            "Job",
            "Gate",
            "A1(Hit/Goal/Sp)",
            "A2(Upt/Int/OOR/Pos)",
            "A3(SwP95/Max)",
            "A4(Dist/Osc/SavD/SavGcd)"));
        sb.AppendLine(new string('-', 124));

        for (var i = 0; i < report.Scenarios.Count; i++)
        {
            var s = report.Scenarios[i];
            var r = s.GateResult.Report;
            var a1 = string.Create(inv, $"{r.Mechanism.UnplannedHits}/{r.Mechanism.MandatoryGoalSuccessRate * 100.0:F0}%/{r.Mechanism.TotalSpecialMechanicViolations}");
            var oorStr = s.GateResult.EvaluatedAsMeleeOrTank
                ? string.Create(inv, $"{r.Output.OutOfMeleeRangeRatio * 100.0:F0}%")
                : "n/a";
            var posStr = r.Output.PositionalAttempts > 0
                ? string.Create(inv, $"{r.Output.PositionalHitRate * 100.0:F0}%")
                : "n/a";
            var a2 = string.Create(inv, $"{r.Output.GcdUptimeRatio * 100.0:F0}%/{r.Output.InvoluntaryCastInterrupts}/{oorStr}/{posStr}");
            var a3 = r.TargetSwitch.PriorityTargetWindows > 0
                ? string.Create(inv, $"{r.TargetSwitch.SwitchLatencyP95Ms:F0}/{r.TargetSwitch.SwitchLatencyMaxMs}ms")
                : "n/a";
            var a4 = string.Create(
                inv,
                $"{r.Movement.TotalMoveDistanceYalms:F1}y/{r.Movement.OscillationRatio * 100.0:F0}%/{r.Movement.EstimatedWalkDistanceSavedYalms:F1}y/{r.Movement.EstimatedGcdsSaved:F2}");

            sb.AppendLine(string.Format(
                inv,
                "{0,-32} {1,-10} {2,-5} {3,-14} {4,-26} {5,-15} {6,-28}",
                s.ScenarioId,
                s.PerspectiveJob,
                s.Passed ? "PASS" : "FAIL",
                a1,
                a2,
                a3,
                a4));
        }

        // 双版本对照汇总表。
        var hasComparisons = report.Scenarios.Any(static s => s.Comparison is not null);
        if (hasComparisons)
        {
            sb.AppendLine();
            sb.AppendLine("--- Baseline vs Candidate Delta Comparison ---------------------------------------------------------------------------------");
            sb.AppendLine(string.Format(
                inv,
                "{0,-32} {1,-22} {2,-12} {3,-12} {4,-10} {5,-14} {6,-8} {7,-5}",
                "ScenarioId",
                "Pair",
                "MoveRed%",
                "OorRed%",
                "IntrRed",
                "SwP95RedMs",
                "Mech0Reg",
                "Gate"));
            sb.AppendLine(new string('-', 124));

            for (var i = 0; i < report.Scenarios.Count; i++)
            {
                var c = report.Scenarios[i].Comparison;
                if (c is null)
                    continue;
                var d = c.Delta;
                var pair = $"{c.BaselineLabel}->{c.CandidateLabel}";
                if (pair.Length > 21)
                    pair = pair[..21];
                var swRed = c.Baseline.TargetSwitch.PriorityTargetWindows > 0
                    ? string.Create(inv, $"{d.TargetSwitchP95ReductionMs:+0.0;-0.0;0.0}ms")
                    : "n/a";
                var oorRed = report.Scenarios[i].GateResult.EvaluatedAsMeleeOrTank
                    ? string.Create(inv, $"{d.OutOfMeleeReductionPct:+0.0;-0.0;0.0}%")
                    : "n/a";

                sb.AppendLine(string.Format(
                    inv,
                    "{0,-32} {1,-22} {2,-12} {3,-12} {4,-10} {5,-14} {6,-8} {7,-5}",
                    c.ScenarioId,
                    pair,
                    string.Create(inv, $"{d.MoveDistanceReductionPct:+0.0;-0.0;0.0}%"),
                    oorRed,
                    string.Create(inv, $"{d.CastInterruptReductionCount:+0;-0;0}"),
                    swRed,
                    c.MechanismZeroRegressionPassed ? "OK" : "FAIL",
                    c.Passed ? "PASS" : "FAIL"));
            }
        }

        sb.AppendLine();
        sb.AppendLine("--- Scenario Highlights & Failure Attribution ------------------------------------------------------------------------------");
        for (var i = 0; i < report.Scenarios.Count; i++)
        {
            var s = report.Scenarios[i];
            sb.AppendLine(string.Create(inv, $"[{s.ScenarioId}] ({s.PerspectiveJob}/{s.Role}) {(s.Passed ? "PASS" : "FAIL")} ({s.ElapsedMs}ms)"));
            for (var h = 0; h < s.Highlights.Count; h++)
                sb.AppendLine($"  * {s.Highlights[h]}");

            for (var f = 0; f < s.GateResult.Failures.Count; f++)
            {
                var fail = s.GateResult.Failures[f];
                sb.AppendLine(string.Create(inv, $"  ! GATE FAIL [{fail.Axis}] {fail.MetricKey}: actual={fail.ActualValue:G6} expected {fail.Comparator} {fail.ThresholdValue:G6} ({fail.ReasonCode})"));
            }

            if (s.SecondaryGateResult is not null)
            {
                for (var f = 0; f < s.SecondaryGateResult.Failures.Count; f++)
                {
                    var fail = s.SecondaryGateResult.Failures[f];
                    sb.AppendLine(string.Create(inv, $"  ! SECONDARY FAIL [{fail.Axis}] {fail.MetricKey}: actual={fail.ActualValue:G6} expected {fail.Comparator} {fail.ThresholdValue:G6} ({fail.ReasonCode})"));
                }
            }

            if (s.Comparison is not null)
            {
                for (var f = 0; f < s.Comparison.Failures.Count; f++)
                {
                    var fail = s.Comparison.Failures[f];
                    sb.AppendLine(string.Create(inv, $"  ! COMPARE FAIL [{fail.Axis}] {fail.MetricKey}: actual={fail.ActualValue:G6} expected {fail.Comparator} {fail.ThresholdValue:G6} ({fail.ReasonCode})"));
                }
            }

            for (var invIdx = 0; invIdx < s.InvariantFailures.Count; invIdx++)
                sb.AppendLine($"  ! INVARIANT FAIL: {s.InvariantFailures[invIdx]}");
        }

        sb.AppendLine("============================================================================================================================");
        sb.Append(string.Create(
            inv,
            $"FOUR-AXIS-BENCH verdict={(report.Passed ? "PASS" : "FAIL")} passed={report.PassedScenarios}/{report.TotalScenarios} failed={report.FailedScenarios} elapsedMs={report.ElapsedMs}"));

        return sb.ToString();
    }
}
