using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>四轴评测报告的 JSON 与纯文本摘要格式化器。</summary>
public static class FourAxisReportFormatter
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

    /// <summary>将四轴评测报告序列化为 JSON 文本。</summary>
    public static string ToJson(FourAxisEvaluationReport report, bool indented = true)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, indented ? PrettyOptions : CompactOptions);
    }

    /// <summary>从 JSON 文本反序列化四轴评测报告。</summary>
    public static FourAxisEvaluationReport FromJson(string json)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(json);
        return JsonSerializer.Deserialize<FourAxisEvaluationReport>(json, PrettyOptions)
            ?? throw new FormatException("Failed to deserialize FourAxisEvaluationReport JSON.");
    }

    /// <summary>输出结构化四轴多行纯 ASCII 文本摘要（适用于 CLI 控制台与 CI 归档日志）。</summary>
    public static string FormatTextSummary(FourAxisEvaluationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var inv = CultureInfo.InvariantCulture;
        var m = report.Mechanism;
        var o = report.Output;
        var t = report.TargetSwitch;
        var mv = report.Movement;

        var sb = new StringBuilder(512);
        sb.AppendLine(string.Create(inv, $"=== Four-Axis Evaluation [{report.FightKey}] enc={report.EncounterKey} job={report.PerspectiveJob} strat={report.StrategyPresetId} durMs={report.DurationMs} gate={(report.PassedAllHardGates ? "PASS" : "FAIL")} ==="));
        sb.AppendLine(string.Create(inv, $"[Axis 1: Mechanism]   unplannedHits={m.UnplannedHits} fatal={m.FatalViolations} mandatoryGoals={m.MandatoryGoalsSucceeded}/{m.MandatoryGoalsTotal} ({m.MandatoryGoalSuccessRate:P1}) stayStillViolations={m.StayStillViolations} lookAwayViolations={m.LookAwayViolations}"));
        sb.AppendLine(string.Create(inv, $"[Axis 2: Output]      gcdUptime={o.GcdUptimeRatio:P2} gcds={o.TotalGcdCount} involuntaryInterrupts={o.InvoluntaryCastInterrupts} unforcedInterrupts={o.UnforcedCastInterrupts} outOfMeleeMs={o.OutOfMeleeRangeMs} ({o.OutOfMeleeRangeRatio:P2}) positionalHit={o.PositionalHitRate:P1} (natural={o.PositionalNaturalHits}, tnSaved={o.PositionalTrueNorthCoveredHits}, total={o.PositionalAttempts})"));
        sb.AppendLine(string.Create(inv, $"[Axis 3: TargetSwitch] windows={t.PriorityTargetWindows} hit={t.HitWindows} missed={t.MissedWindows} switchMs(P50/P95/Max)={t.SwitchLatencyP50Ms:F0}/{t.SwitchLatencyP95Ms:F0}/{t.SwitchLatencyMaxMs} firstHitMs(P50/P95/Max)={t.FirstHitLatencyP50Ms:F0}/{t.FirstHitLatencyP95Ms:F0}/{t.FirstHitLatencyMaxMs}"));
        sb.Append(string.Create(inv, $"[Axis 4: Movement]    totalDist={mv.TotalMoveDistanceYalms:F2}y (walk={mv.WalkMoveDistanceYalms:F2}y, dash={mv.DisplacementDistanceYalms:F2}y) oscillation={mv.OscillationRatio:P2} (reversals={mv.ReversalCount}) sprint={mv.SprintTriggerCount} mobility={mv.MobilityActionTriggerCount} (T0={mv.Tier0MobilityCount}/T1={mv.Tier1MobilityCount}/T2={mv.Tier2MobilityCount}, wasted={mv.WastedMobilityActionCount}) savedDist={mv.EstimatedWalkDistanceSavedYalms:F2}y savedGcds={mv.EstimatedGcdsSaved:F2}"));
        return sb.ToString();
    }

    /// <summary>输出紧凑单行四轴指标摘要。</summary>
    public static string FormatSingleLineSummary(FourAxisEvaluationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var inv = CultureInfo.InvariantCulture;
        var m = report.Mechanism;
        var o = report.Output;
        var t = report.TargetSwitch;
        var mv = report.Movement;
        return string.Create(
            inv,
            $"4AXIS gate={(report.PassedAllHardGates ? "PASS" : "FAIL")} " +
            $"hits={m.UnplannedHits} goalRate={m.MandatoryGoalSuccessRate:P0} specViol={m.TotalSpecialMechanicViolations} " +
            $"gcdUp={o.GcdUptimeRatio:P1} intr={o.InvoluntaryCastInterrupts} oorMs={o.OutOfMeleeRangeMs} posHit={o.PositionalHitRate:P0} " +
            $"swP95={t.FirstHitLatencyP95Ms:F0}ms dist={mv.TotalMoveDistanceYalms:F1}y osc={mv.OscillationRatio:P1} " +
            $"mob={mv.MobilityActionTriggerCount} sprint={mv.SprintTriggerCount} savedGcd={mv.EstimatedGcdsSaved:F2}");
    }
}
