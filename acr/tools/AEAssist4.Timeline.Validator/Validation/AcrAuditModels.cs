namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>单职业 ACR 离线审计综合报告（包含 Layer 1 预言机对照、反事实分歧归因、FFLogs 结构审计与 Layer 3 多维网格证伪）。</summary>
public sealed record AcrAuditReport(
    string Job,
    string Scenario,
    int HorizonSec,
    int BeamWidth,
    bool PotionEnabled,
    OracleComparisonSummary OracleComparison,
    IReadOnlyList<DivergenceBlameEntry> Divergences,
    FflogsStructuralAudit? FflogsAudit,
    GridFalsifierSummary? GridSummary,
    IReadOnlyList<GridFalsifierCellResult> GridCells);

/// <summary>ACR 与模型驱动束搜索上界（Oracle）的量化对比摘要。</summary>
public sealed record OracleComparisonSummary(
    double AcrRpps,
    double OracleUpperBoundRpps,
    double OptimalityGapPercent,
    double AcrExpectedContribution,
    double OracleExpectedContribution,
    double AcrSupportWindowShare,
    double OracleSupportWindowShare,
    int AcrFailedActions);

/// <summary>单处关键决策分歧及其反事实增量归因条目。</summary>
public sealed record DivergenceBlameEntry(
    long TimestampMs,
    string AcrActionKey,
    string AcrRuleId,
    string OracleActionKey,
    double CounterfactualDeltaRpps,
    string StateSummary);

/// <summary>FFLogs 同职业前排样本起手共识与结构不变量审计结果。</summary>
public sealed record FflogsStructuralAudit(
    int SampleCount,
    IReadOnlyList<string> ConsensusOpener,
    IReadOnlyList<string> AcrOpener,
    int OpenerEditDistance,
    IReadOnlyList<FflogsInvariantResult> Invariants);

/// <summary>单项 FFLogs 结构不变量核对结果。</summary>
public sealed record FflogsInvariantResult(
    string Name,
    double FflogsMedian,
    double AcrValue,
    string ToleranceOrRule,
    bool Passed);

/// <summary>多维网格证伪汇总统计。</summary>
public sealed record GridFalsifierSummary(
    int TotalCells,
    int PassedCells,
    int FailedCells,
    double MinRpps,
    double MinGcdUptime,
    int TotalFailedActions,
    IReadOnlyList<string> FailureCellIds);

/// <summary>多维网格证伪单个测试单元的结果。</summary>
public sealed record GridFalsifierCellResult(
    string CellId,
    string SpeedLabel,
    string StartMode,
    string DowntimeMode,
    byte Level,
    double Rpps,
    double SupportWindowShare,
    double GcdUptime,
    int FailedActions,
    bool Passed,
    IReadOnlyList<string> InvariantViolations,
    long RangedChakraStallMs = 0,
    int PrematureSingleTargetFlareCount = 0);
