using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Evaluation;

namespace AEAssist4.CombatReplay.Benchmarks;

/// <summary>离线四轴自动化基准套件运行选项。</summary>
public sealed record FourAxisBenchmarkRunOptions
{
    /// <summary>默认运行选项（执行全部 5 个内置核心基准场景）。</summary>
    public static FourAxisBenchmarkRunOptions Default => new();

    /// <summary>可选场景过滤键（支持 <c>S1</c>..<c>S6</c> 或完整场景 ID，区分大小写无关）。</summary>
    public string? ScenarioFilter { get; init; }
}

/// <summary>单个内置四轴基准场景的完整执行与门禁验收结果。</summary>
public sealed record FourAxisBenchmarkScenarioResult
{
    /// <summary>场景唯一标识（纯 ASCII）。</summary>
    [JsonPropertyName("scenarioId")]
    public string ScenarioId { get; init; } = string.Empty;

    /// <summary>所属核心场景分组（<c>S1</c>..<c>S5</c>）。</summary>
    [JsonPropertyName("scenarioGroup")]
    public string ScenarioGroup { get; init; } = string.Empty;

    /// <summary>场景简述标题（纯 ASCII）。</summary>
    [JsonPropertyName("title")]
    public string Title { get; init; } = string.Empty;

    /// <summary>受测职业名称（纯 ASCII）。</summary>
    [JsonPropertyName("perspectiveJob")]
    public string PerspectiveJob { get; init; } = string.Empty;

    /// <summary>受测职能标签（纯 ASCII）。</summary>
    [JsonPropertyName("role")]
    public string Role { get; init; } = string.Empty;

    /// <summary>该场景主门禁、次级门禁、双版本对比与专项不变量是否全部通过。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>该场景执行耗时（毫秒）。</summary>
    [JsonPropertyName("elapsedMs")]
    public long ElapsedMs { get; init; }

    /// <summary>主方案四轴基准门禁验收结果。</summary>
    [JsonPropertyName("gateResult")]
    public FourAxisGateResult GateResult { get; init; } = new();

    /// <summary>可选：次级验证路径四轴门禁结果（如场景 3 无防击退/超时回退 Plan B 零吃伤验证）。</summary>
    [JsonPropertyName("secondaryGateResult")]
    public FourAxisGateResult? SecondaryGateResult { get; init; }

    /// <summary>可选：双版本对照（Baseline vs Candidate）量化差值报告。</summary>
    [JsonPropertyName("comparison")]
    public FourAxisComparisonReport? Comparison { get; init; }

    /// <summary>纯 ASCII 关键量化证据与不变量读数摘要。</summary>
    [JsonPropertyName("highlights")]
    public IReadOnlyList<string> Highlights { get; init; } = [];

    /// <summary>专项不变量失败清单（空表示专项校验全部通过）。</summary>
    [JsonPropertyName("invariantFailures")]
    public IReadOnlyList<string> InvariantFailures { get; init; } = [];
}

/// <summary>离线五场景四轴自动化基准套件汇总报告。</summary>
public sealed record FourAxisBenchmarkSuiteReport
{
    /// <summary>报告格式版本号。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>整套门禁套件是否全部通过（决定 CLI exit code）。</summary>
    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    /// <summary>运行的场景轨道总数。</summary>
    [JsonPropertyName("totalScenarios")]
    public int TotalScenarios { get; init; }

    /// <summary>门禁通过的场景轨道数。</summary>
    [JsonPropertyName("passedScenarios")]
    public int PassedScenarios { get; init; }

    /// <summary>门禁失败的场景轨道数。</summary>
    [JsonPropertyName("failedScenarios")]
    public int FailedScenarios { get; init; }

    /// <summary>全套件总耗时（毫秒）。</summary>
    [JsonPropertyName("elapsedMs")]
    public long ElapsedMs { get; init; }

    /// <summary>逐场景详细结果列表。</summary>
    [JsonPropertyName("scenarios")]
    public IReadOnlyList<FourAxisBenchmarkScenarioResult> Scenarios { get; init; } = [];
}
