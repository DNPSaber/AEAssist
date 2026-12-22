using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Data;
using AEAssist4.CombatReplay.Engine;

namespace AEAssist4.CombatReplay.Optimize;

/// <summary>单组控制变量实验配置（用于三轴矩阵跑分）。</summary>
public sealed record MatrixVariantSpec(
    string Label,
    TriEngineReplayOptions Options,
    bool IsHoldout = false);

/// <summary>单组实验在多场剧本上的聚合帕累托评分。</summary>
public sealed record MatrixVariantSummary
{
    /// <summary>实验方案标签。</summary>
    [JsonPropertyName("label")]
    public string Label { get; init; } = string.Empty;

    /// <summary>是否全数通过生存硬门禁（零非预期受击且零致死违例）。</summary>
    [JsonPropertyName("allSurvived")]
    public bool AllSurvived { get; init; }

    /// <summary>总非预期受击次数。</summary>
    [JsonPropertyName("totalUnplannedHits")]
    public int TotalUnplannedHits { get; init; }

    /// <summary>总致死违例数。</summary>
    [JsonPropertyName("totalFatalViolations")]
    public int TotalFatalViolations { get; init; }

    /// <summary>平均每秒有效威力（零方差加权）。</summary>
    [JsonPropertyName("meanEffectivePotencyPerSec")]
    public double MeanEffectivePotencyPerSec { get; init; }

    /// <summary>平均 GCD 运转率。</summary>
    [JsonPropertyName("meanActiveGcdUptime")]
    public double MeanActiveGcdUptime { get; init; }

    /// <summary>平均减伤覆盖率。</summary>
    [JsonPropertyName("meanMitigationCoverageRate")]
    public double MeanMitigationCoverageRate { get; init; }

    /// <summary>总读条打断次数。</summary>
    [JsonPropertyName("totalCastInterrupts")]
    public int TotalCastInterrupts { get; init; }

    /// <summary>平均相对真人 GCD 差值。</summary>
    [JsonPropertyName("meanDeltaGcdVsGhost")]
    public double MeanDeltaGcdVsGhost { get; init; }

    /// <summary>参与评测的剧本数。</summary>
    [JsonPropertyName("tapeCount")]
    public int TapeCount { get; init; }
}

/// <summary>三轴控制变量矩阵跑分报告。</summary>
public sealed record TriAxisMatrixReport
{
    /// <summary>被迭代的变量轴名称（acr / timeline / strategy）。</summary>
    [JsonPropertyName("axis")]
    public string Axis { get; init; } = "strategy";

    /// <summary>最优帕累托获胜方案标签。</summary>
    [JsonPropertyName("winnerLabel")]
    public string WinnerLabel { get; init; } = string.Empty;

    /// <summary>获胜判定原因。</summary>
    [JsonPropertyName("winnerReason")]
    public string WinnerReason { get; init; } = string.Empty;

    /// <summary>全部方案按帕累托优先级排序后的汇总。</summary>
    [JsonPropertyName("variants")]
    public IReadOnlyList<MatrixVariantSummary> Variants { get; init; } = [];
}

/// <summary>
/// 三轴联合优化与矩阵跑分器：
/// 固定其余两轴，仅对单一轴（ACR / Timeline / Trust 攻略与标点）在多场 <see cref="EncounterTape"/> 上做控制变量对比，
/// 按严格帕累托序（生存硬门禁 → 有效威力/秒 → Uptime → 减伤覆盖 → 读条打断 → 相对真人）选出最优方案。
/// </summary>
public sealed class TriAxisMatrixRunner
{
    private readonly TriEngineReplayRunner _runner;

    /// <summary>构造矩阵跑分器。</summary>
    public TriAxisMatrixRunner(TriEngineReplayRunner? runner = null)
    {
        _runner = runner ?? new TriEngineReplayRunner();
    }

    /// <summary>执行控制变量矩阵评测并返回帕累托排序报告。</summary>
    public TriAxisMatrixReport Run(
        string axis,
        IReadOnlyList<EncounterTape> tapes,
        IReadOnlyList<MatrixVariantSpec> variants)
    {
        ArgumentNullException.ThrowIfNull(tapes);
        ArgumentNullException.ThrowIfNull(variants);
        if (tapes.Count == 0)
            throw new ArgumentException("At least one EncounterTape is required.", nameof(tapes));
        if (variants.Count == 0)
            throw new ArgumentException("At least one MatrixVariantSpec is required.", nameof(variants));

        var summaries = new List<MatrixVariantSummary>(variants.Count);
        foreach (var variant in variants)
        {
            var reports = new List<TriEngineReplayReport>(tapes.Count);
            foreach (var tape in tapes)
                reports.Add(_runner.Run(tape, variant.Options));

            var totalHits = reports.Sum(static r => r.Scorecard.UnplannedHits);
            var totalFatal = reports.Sum(static r => r.Scorecard.FatalViolations);
            summaries.Add(new MatrixVariantSummary
            {
                Label = variant.Label,
                AllSurvived = totalHits == 0 && totalFatal == 0,
                TotalUnplannedHits = totalHits,
                TotalFatalViolations = totalFatal,
                MeanEffectivePotencyPerSec = reports.Average(static r => r.Scorecard.EffectivePotencyPerSec),
                MeanActiveGcdUptime = reports.Average(static r => r.Scorecard.ActiveGcdUptime),
                MeanMitigationCoverageRate = reports.Average(static r => r.Scorecard.MitigationCoverageRate),
                TotalCastInterrupts = reports.Sum(static r => r.Scorecard.CastInterrupts),
                MeanDeltaGcdVsGhost = reports.Average(static r => (double)r.GhostComparison.DeltaGcdCount),
                TapeCount = reports.Count,
            });
        }

        // 严格帕累托量化字典序（满足严格弱序传递性）：生存门禁 → 少受击 → 少致死 → 量化有效威力 → 量化 Uptime → 量化减伤覆盖 → 少断读条。
        summaries.Sort(static (a, b) =>
        {
            var c = b.AllSurvived.CompareTo(a.AllSurvived);
            if (c != 0) return c;
            c = a.TotalUnplannedHits.CompareTo(b.TotalUnplannedHits);
            if (c != 0) return c;
            c = a.TotalFatalViolations.CompareTo(b.TotalFatalViolations);
            if (c != 0) return c;
            c = QuantizeDesc(b.MeanEffectivePotencyPerSec, a.MeanEffectivePotencyPerSec, 0.5);
            if (c != 0) return c;
            c = QuantizeDesc(b.MeanActiveGcdUptime, a.MeanActiveGcdUptime, 0.001);
            if (c != 0) return c;
            c = QuantizeDesc(b.MeanMitigationCoverageRate, a.MeanMitigationCoverageRate, 0.001);
            if (c != 0) return c;
            return a.TotalCastInterrupts.CompareTo(b.TotalCastInterrupts);
        });

        static int QuantizeDesc(double bVal, double aVal, double bucket)
        {
            var qb = double.IsFinite(bVal) ? (long)Math.Round(bVal / bucket, MidpointRounding.AwayFromZero) : long.MinValue;
            var qa = double.IsFinite(aVal) ? (long)Math.Round(aVal / bucket, MidpointRounding.AwayFromZero) : long.MinValue;
            return qb.CompareTo(qa);
        }

        var winner = summaries[0];
        var reason = winner.AllSurvived
            ? "survived+best-pareto"
            : "fewest-unplanned-hits";

        return new TriAxisMatrixReport
        {
            Axis = axis,
            WinnerLabel = winner.Label,
            WinnerReason = reason,
            Variants = summaries,
        };
    }
}
