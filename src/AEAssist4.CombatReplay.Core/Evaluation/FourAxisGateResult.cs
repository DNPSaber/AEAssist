using System.Text.Json.Serialization;

namespace AEAssist4.CombatReplay.Evaluation;

/// <summary>四轴评测门禁所属轴枚举。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum FourAxisGateAxis : byte
{
    /// <summary>第一轴：机制零失误。</summary>
    Mechanism = 1,

    /// <summary>第二轴：输出保持。</summary>
    Output = 2,

    /// <summary>第三轴：极速转火。</summary>
    TargetSwitch = 3,

    /// <summary>第四轴：移动精简与位移收益。</summary>
    Movement = 4,
}

/// <summary>单项四轴门禁检查的逐项归因记录。</summary>
public sealed record FourAxisGateCheckResult
{
    /// <summary>所属评测轴。</summary>
    [JsonPropertyName("axis")]
    public FourAxisGateAxis Axis { get; init; }

    /// <summary>指标键名（纯 ASCII）。</summary>
    [JsonPropertyName("metricKey")]
    public string MetricKey { get; init; } = string.Empty;

    /// <summary>该项检查是否通过（跳过项同样记为 true）。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>该项检查是否因职业口径或场景无样本而跳过。</summary>
    [JsonPropertyName("skipped")]
    public bool Skipped { get; init; }

    /// <summary>实测数值。</summary>
    [JsonPropertyName("actualValue")]
    public double ActualValue { get; init; }

    /// <summary>门禁阈值。</summary>
    [JsonPropertyName("thresholdValue")]
    public double ThresholdValue { get; init; }

    /// <summary>比较运算符（<c>&lt;=</c> / <c>&gt;=</c> / <c>==</c>）。</summary>
    [JsonPropertyName("comparator")]
    public string Comparator { get; init; } = "<=";

    /// <summary>机器可读归因码（纯 ASCII）。</summary>
    [JsonPropertyName("reasonCode")]
    public string ReasonCode { get; init; } = "ok";
}

/// <summary>单个评测轴的汇总裁决结果。</summary>
public sealed record FourAxisAxisVerdict
{
    /// <summary>所属评测轴。</summary>
    [JsonPropertyName("axis")]
    public FourAxisGateAxis Axis { get; init; }

    /// <summary>该轴是否全部通过。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>通过检查项数（不含跳过项）。</summary>
    [JsonPropertyName("passedCount")]
    public int PassedCount { get; init; }

    /// <summary>失败检查项数。</summary>
    [JsonPropertyName("failedCount")]
    public int FailedCount { get; init; }

    /// <summary>跳过检查项数。</summary>
    [JsonPropertyName("skippedCount")]
    public int SkippedCount { get; init; }
}

/// <summary>完整四轴基准门禁验收结果（含逐轴状态与逐项失败归因）。</summary>
public sealed record FourAxisGateResult
{
    /// <summary>被测战斗或场景标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>受测职业名称（纯 ASCII）。</summary>
    [JsonPropertyName("perspectiveJob")]
    public string PerspectiveJob { get; init; } = string.Empty;

    /// <summary>本次验收是否按近战/坦克口径启用近战超距门禁。</summary>
    [JsonPropertyName("evaluatedAsMeleeOrTank")]
    public bool EvaluatedAsMeleeOrTank { get; init; }

    /// <summary>四轴门禁是否全部通过。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>第一轴（机制零失误）是否通过。</summary>
    [JsonPropertyName("mechanismPassed")]
    public bool MechanismPassed { get; init; }

    /// <summary>第二轴（输出保持）是否通过。</summary>
    [JsonPropertyName("outputPassed")]
    public bool OutputPassed { get; init; }

    /// <summary>第三轴（极速转火）是否通过。</summary>
    [JsonPropertyName("targetSwitchPassed")]
    public bool TargetSwitchPassed { get; init; }

    /// <summary>第四轴（移动精简与位移收益）是否通过。</summary>
    [JsonPropertyName("movementPassed")]
    public bool MovementPassed { get; init; }

    /// <summary>四个轴的逐轴汇总裁决。</summary>
    [JsonPropertyName("axisVerdicts")]
    public IReadOnlyList<FourAxisAxisVerdict> AxisVerdicts { get; init; } = [];

    /// <summary>全部门禁检查项明细。</summary>
    [JsonPropertyName("checks")]
    public IReadOnlyList<FourAxisGateCheckResult> Checks { get; init; } = [];

    /// <summary>全部失败检查项明细（供快速定位退化归因）。</summary>
    [JsonPropertyName("failures")]
    public IReadOnlyList<FourAxisGateCheckResult> Failures { get; init; } = [];

    /// <summary>本次验收使用的阈值配置。</summary>
    [JsonPropertyName("thresholds")]
    public FourAxisGateThresholds Thresholds { get; init; } = new();

    /// <summary>被验收的四轴评测原始报告。</summary>
    [JsonPropertyName("report")]
    public FourAxisEvaluationReport Report { get; init; } = new();
}
