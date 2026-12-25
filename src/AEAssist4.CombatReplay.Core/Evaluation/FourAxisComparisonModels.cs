using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>
/// 双版本对比门禁策略（Baseline vs Candidate）：
/// 默认强制执行机制零退化硬门禁，并可附加移动距离下降百分比、近战超距下降百分比、
/// 读条中断下降次数与转火延迟下降毫秒等量化提升验收条件。
/// </summary>
public sealed record FourAxisComparisonGatePolicy
{
    /// <summary>默认对比策略（强制机制零退化且候选版通过机制零失误硬门禁）。</summary>
    public static FourAxisComparisonGatePolicy Default => new();

    /// <summary>是否强制要求候选版相对基线在第一轴零退化（默认 true）。</summary>
    [JsonPropertyName("requireMechanismZeroRegression")]
    public bool RequireMechanismZeroRegression { get; init; } = true;

    /// <summary>是否同时要求候选版自身满足第一轴零失误硬门禁（默认 true）。</summary>
    [JsonPropertyName("requireCandidateMechanismZeroError")]
    public bool RequireCandidateMechanismZeroError { get; init; } = true;

    /// <summary>可选：要求候选版总移动距离相对基线至少下降的百分比（例如 15.0 表示下降 &gt;= 15%）。</summary>
    [JsonPropertyName("minMoveDistanceReductionPct")]
    public double? MinMoveDistanceReductionPct { get; init; }

    /// <summary>可选：要求候选版近战超距占比相对基线至少下降的百分比（例如 25.0 表示下降 &gt;= 25%）。</summary>
    [JsonPropertyName("minOutOfMeleeReductionPct")]
    public double? MinOutOfMeleeReductionPct { get; init; }

    /// <summary>可选：要求候选版非自愿读条打断次数相对基线至少减少的次数。</summary>
    [JsonPropertyName("minCastInterruptReductionCount")]
    public int? MinCastInterruptReductionCount { get; init; }

    /// <summary>可选：要求候选版优先目标切换 P95 延迟相对基线至少降低的毫秒数。</summary>
    [JsonPropertyName("minTargetSwitchP95ReductionMs")]
    public double? MinTargetSwitchP95ReductionMs { get; init; }

    /// <summary>可选：允许候选版 GCD Uptime 相对基线的最大回撤幅度（默认 null 不设限制；0.0 表示禁止退化）。</summary>
    [JsonPropertyName("maxGcdUptimeRegressionRatio")]
    public double? MaxGcdUptimeRegressionRatio { get; init; }

    /// <summary>可选：允许候选版折返抖动率相对基线的最大增量（默认 null 不设限制）。</summary>
    [JsonPropertyName("maxOscillationRatioIncrease")]
    public double? MaxOscillationRatioIncrease { get; init; }

    /// <summary>可选：要求候选版冲刺与位移技能净节省步行距离相对基线至少增加的距离（yalms）。</summary>
    [JsonPropertyName("minWalkDistanceSavedGainYalms")]
    public double? MinWalkDistanceSavedGainYalms { get; init; }
}

/// <summary>双版本四轴评测核心指标差值明细（Delta = Candidate - Baseline；Reduction = 正值表示候选版更优）。</summary>
public sealed record FourAxisComparisonDelta
{
    /// <summary>非预期受击差（Candidate - Baseline，&lt;= 0 无退化）。</summary>
    [JsonPropertyName("unplannedHitsDelta")]
    public int UnplannedHitsDelta { get; init; }

    /// <summary>致死级机制违例差（Candidate - Baseline，&lt;= 0 无退化）。</summary>
    [JsonPropertyName("fatalViolationsDelta")]
    public int FatalViolationsDelta { get; init; }

    /// <summary>强制目标成功率差（Candidate - Baseline，&gt;= 0 无退化）。</summary>
    [JsonPropertyName("mandatoryGoalSuccessRateDelta")]
    public double MandatoryGoalSuccessRateDelta { get; init; }

    /// <summary>静止违规次数差（Candidate - Baseline，&lt;= 0 无退化）。</summary>
    [JsonPropertyName("stayStillViolationsDelta")]
    public int StayStillViolationsDelta { get; init; }

    /// <summary>凝视违规次数差（Candidate - Baseline，&lt;= 0 无退化）。</summary>
    [JsonPropertyName("lookAwayViolationsDelta")]
    public int LookAwayViolationsDelta { get; init; }

    /// <summary>GCD Uptime 占比差（Candidate - Baseline，正值表示更高）。</summary>
    [JsonPropertyName("gcdUptimeRatioDelta")]
    public double GcdUptimeRatioDelta { get; init; }

    /// <summary>非自愿读条打断次数差（Candidate - Baseline，负值表示断条减少）。</summary>
    [JsonPropertyName("involuntaryCastInterruptsDelta")]
    public int InvoluntaryCastInterruptsDelta { get; init; }

    /// <summary>非自愿读条打断减少次数（Baseline - Candidate，正值表示改善）。</summary>
    [JsonPropertyName("castInterruptReductionCount")]
    public int CastInterruptReductionCount { get; init; }

    /// <summary>近战超距累计毫秒差（Candidate - Baseline，负值表示超距减少）。</summary>
    [JsonPropertyName("outOfMeleeRangeMsDelta")]
    public long OutOfMeleeRangeMsDelta { get; init; }

    /// <summary>近战超距占比差（Candidate - Baseline，负值表示超距减少）。</summary>
    [JsonPropertyName("outOfMeleeRangeRatioDelta")]
    public double OutOfMeleeRangeRatioDelta { get; init; }

    /// <summary>近战超距占比下降百分比（(Baseline - Candidate) / Baseline * 100，正值表示改善）。</summary>
    [JsonPropertyName("outOfMeleeReductionPct")]
    public double OutOfMeleeReductionPct { get; init; }

    /// <summary>近战身位命中率差（Candidate - Baseline）。</summary>
    [JsonPropertyName("positionalHitRateDelta")]
    public double PositionalHitRateDelta { get; init; }

    /// <summary>转火切换延迟 P95 差（Candidate - Baseline ms，负值表示更快）。</summary>
    [JsonPropertyName("targetSwitchP95DeltaMs")]
    public double TargetSwitchP95DeltaMs { get; init; }

    /// <summary>转火切换延迟 P95 下降毫秒数（Baseline - Candidate ms，正值表示更快）。</summary>
    [JsonPropertyName("targetSwitchP95ReductionMs")]
    public double TargetSwitchP95ReductionMs { get; init; }

    /// <summary>转火切换延迟最大值差（Candidate - Baseline ms）。</summary>
    [JsonPropertyName("targetSwitchMaxDeltaMs")]
    public long TargetSwitchMaxDeltaMs { get; init; }

    /// <summary>转火切换延迟最大值下降毫秒数（Baseline - Candidate ms，正值表示更快）。</summary>
    [JsonPropertyName("targetSwitchMaxReductionMs")]
    public long TargetSwitchMaxReductionMs { get; init; }

    /// <summary>首次有效命中延迟 P95 下降毫秒数（Baseline - Candidate ms，正值表示更快）。</summary>
    [JsonPropertyName("firstHitP95ReductionMs")]
    public double FirstHitP95ReductionMs { get; init; }

    /// <summary>累计总移动距离差（Candidate - Baseline yalms，负值表示移动更少）。</summary>
    [JsonPropertyName("totalMovedDeltaYalms")]
    public double TotalMovedDeltaYalms { get; init; }

    /// <summary>累计总移动距离下降百分比（(Baseline - Candidate) / Baseline * 100，正值表示更精简）。</summary>
    [JsonPropertyName("moveDistanceReductionPct")]
    public double MoveDistanceReductionPct { get; init; }

    /// <summary>折返抖动率差（Candidate - Baseline，负值表示更平滑）。</summary>
    [JsonPropertyName("oscillationRatioDelta")]
    public double OscillationRatioDelta { get; init; }

    /// <summary>冲刺与位移净节省步行距离增益（Candidate - Baseline yalms）。</summary>
    [JsonPropertyName("estimatedWalkDistanceSavedDeltaYalms")]
    public double EstimatedWalkDistanceSavedDeltaYalms { get; init; }

    /// <summary>冲刺与位移挽回 GCD 数增益（Candidate - Baseline）。</summary>
    [JsonPropertyName("estimatedGcdsSavedDelta")]
    public double EstimatedGcdsSavedDelta { get; init; }
}

/// <summary>双版本（Baseline vs Candidate）四轴对比报告与防退化裁决。</summary>
public sealed record FourAxisComparisonReport
{
    /// <summary>对比场景标识。</summary>
    [JsonPropertyName("scenarioId")]
    public string ScenarioId { get; init; } = string.Empty;

    /// <summary>基线版本标签（纯 ASCII）。</summary>
    [JsonPropertyName("baselineLabel")]
    public string BaselineLabel { get; init; } = "baseline";

    /// <summary>候选版本标签（纯 ASCII）。</summary>
    [JsonPropertyName("candidateLabel")]
    public string CandidateLabel { get; init; } = "candidate";

    /// <summary>基线版四轴报告。</summary>
    [JsonPropertyName("baseline")]
    public FourAxisEvaluationReport Baseline { get; init; } = new();

    /// <summary>候选版四轴报告。</summary>
    [JsonPropertyName("candidate")]
    public FourAxisEvaluationReport Candidate { get; init; } = new();

    /// <summary>四轴量化差值与改善百分比。</summary>
    [JsonPropertyName("delta")]
    public FourAxisComparisonDelta Delta { get; init; } = new();

    /// <summary>全部对比门禁是否通过。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>第一轴机制零退化硬门禁是否通过。</summary>
    [JsonPropertyName("mechanismZeroRegressionPassed")]
    public bool MechanismZeroRegressionPassed { get; init; }

    /// <summary>对比策略全部检查项。</summary>
    [JsonPropertyName("checks")]
    public IReadOnlyList<FourAxisGateCheckResult> Checks { get; init; } = [];

    /// <summary>未通过的对比门禁项明细。</summary>
    [JsonPropertyName("failures")]
    public IReadOnlyList<FourAxisGateCheckResult> Failures { get; init; } = [];
}
