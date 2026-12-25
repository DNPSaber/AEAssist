using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>四轴门禁裁决与双版本对比报告的 JSON 及纯 ASCII 文本格式化器。</summary>
public static class FourAxisGateReportFormatter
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

    /// <summary>将单场景四轴门禁结果序列化为 JSON。</summary>
    public static string ToJson(FourAxisGateResult result, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(result);
        return JsonSerializer.Serialize(result, indented ? PrettyOptions : CompactOptions);
    }

    /// <summary>从 JSON 反序列化单场景四轴门禁结果。</summary>
    public static FourAxisGateResult GateResultFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<FourAxisGateResult>(json, PrettyOptions)
            ?? throw new FormatException("Failed to deserialize FourAxisGateResult JSON.");
    }

    /// <summary>将双版本四轴对比报告序列化为 JSON。</summary>
    public static string ToJson(FourAxisComparisonReport report, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, indented ? PrettyOptions : CompactOptions);
    }

    /// <summary>从 JSON 反序列化双版本四轴对比报告。</summary>
    public static FourAxisComparisonReport ComparisonFromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<FourAxisComparisonReport>(json, PrettyOptions)
            ?? throw new FormatException("Failed to deserialize FourAxisComparisonReport JSON.");
    }

    /// <summary>输出单场景四轴门禁验收摘要与失败归因清单（纯 ASCII）。</summary>
    public static string FormatGateSummary(FourAxisGateResult result)
    {
        ArgumentNullException.ThrowIfNull(result);
        var inv = CultureInfo.InvariantCulture;
        var sb = new StringBuilder(512);
        sb.AppendLine(string.Create(
            inv,
            $"GATE [{result.FightKey}] job={result.PerspectiveJob} meleeRole={result.EvaluatedAsMeleeOrTank} " +
            $"verdict={(result.Passed ? "PASS" : "FAIL")} " +
            $"(A1={(result.MechanismPassed ? "OK" : "FAIL")} A2={(result.OutputPassed ? "OK" : "FAIL")} " +
            $"A3={(result.TargetSwitchPassed ? "OK" : "FAIL")} A4={(result.MovementPassed ? "OK" : "FAIL")})"));
        sb.AppendLine(FourAxisReportFormatter.FormatTextSummary(result.Report));

        if (result.Failures.Count > 0)
        {
            sb.AppendLine("Failures:");
            for (var i = 0; i < result.Failures.Count; i++)
            {
                var f = result.Failures[i];
                sb.AppendLine(string.Create(
                    inv,
                    $"  - [{f.Axis}] {f.MetricKey}: actual={f.ActualValue:G6} expected {f.Comparator} {f.ThresholdValue:G6} ({f.ReasonCode})"));
            }
        }

        return sb.ToString().TrimEnd();
    }

    /// <summary>输出双版本对比（Baseline vs Candidate）量化差值与防退化摘要（纯 ASCII）。</summary>
    public static string FormatComparisonSummary(FourAxisComparisonReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var inv = CultureInfo.InvariantCulture;
        var d = report.Delta;
        var sb = new StringBuilder(384);
        sb.AppendLine(string.Create(
            inv,
            $"COMPARE [{report.ScenarioId}] {report.BaselineLabel} -> {report.CandidateLabel} " +
            $"verdict={(report.Passed ? "PASS" : "FAIL")} mechZeroReg={(report.MechanismZeroRegressionPassed ? "OK" : "FAIL")}"));
        sb.AppendLine(string.Create(
            inv,
            $"  Move: {report.Baseline.Movement.TotalMoveDistanceYalms:F2}y -> {report.Candidate.Movement.TotalMoveDistanceYalms:F2}y " +
            $"(delta={d.TotalMovedDeltaYalms:+0.00;-0.00;0.00}y, reduction={d.MoveDistanceReductionPct:+0.0;-0.0;0.0}%)"));
        sb.AppendLine(string.Create(
            inv,
            $"  Output: gcdUptime={report.Baseline.Output.GcdUptimeRatio:P1} -> {report.Candidate.Output.GcdUptimeRatio:P1}, " +
            $"oor={report.Baseline.Output.OutOfMeleeRangeRatio:P1} -> {report.Candidate.Output.OutOfMeleeRangeRatio:P1} (reduction={d.OutOfMeleeReductionPct:+0.0;-0.0;0.0}%), " +
            $"intr={report.Baseline.Output.InvoluntaryCastInterrupts} -> {report.Candidate.Output.InvoluntaryCastInterrupts}"));
        sb.AppendLine(string.Create(
            inv,
            $"  Switch: p95={report.Baseline.TargetSwitch.SwitchLatencyP95Ms:F0}ms -> {report.Candidate.TargetSwitch.SwitchLatencyP95Ms:F0}ms " +
            $"(reduction={d.TargetSwitchP95ReductionMs:+0.0;-0.0;0.0}ms), max={report.Baseline.TargetSwitch.SwitchLatencyMaxMs}ms -> {report.Candidate.TargetSwitch.SwitchLatencyMaxMs}ms"));
        sb.Append(string.Create(
            inv,
            $"  Mechanism: hits={report.Baseline.Mechanism.UnplannedHits} -> {report.Candidate.Mechanism.UnplannedHits}, " +
            $"specViol={report.Baseline.Mechanism.TotalSpecialMechanicViolations} -> {report.Candidate.Mechanism.TotalSpecialMechanicViolations}, " +
            $"savedDist={report.Candidate.Movement.EstimatedWalkDistanceSavedYalms:F2}y savedGcds={report.Candidate.Movement.EstimatedGcdsSaved:F2}"));

        if (report.Failures.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("  Failures:");
            for (var i = 0; i < report.Failures.Count; i++)
            {
                var f = report.Failures[i];
                sb.AppendLine(string.Create(
                    inv,
                    $"    - [{f.Axis}] {f.MetricKey}: actual={f.ActualValue:G6} expected {f.Comparator} {f.ThresholdValue:G6} ({f.ReasonCode})"));
            }
        }

        return sb.ToString().TrimEnd();
    }
}
