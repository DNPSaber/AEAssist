using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>校验发现项严重级别。</summary>
public enum ValidationSeverity
{
    /// <summary>提示信息。</summary>
    Info = 0,

    /// <summary>告警（不阻塞退出码，但提示潜在风险）。</summary>
    Warning = 1,

    /// <summary>错误（导致校验失败，CLI 返回退出码 1）。</summary>
    Error = 2,
}

/// <summary>五级校验制度层级标识。</summary>
public enum ValidationLevel
{
    /// <summary>L1：Schema v4 结构、白名单、区间序与内容指纹校验。</summary>
    L1 = 1,

    /// <summary>L2：PhaseGraph 可达性、不可逃逸环、分支冲突与宿主下沉容量校验。</summary>
    L2 = 2,

    /// <summary>L3：ACR 能力清单绑定、最坏路径 CD 可达性、伤害属性匹配与爆发停手重叠检查。</summary>
    L3 = 3,

    /// <summary>L4：受控 C# 脚本编译、Roslyn 安全扫描、隔离上下文合成帧性能与卸载验证。</summary>
    L4 = 4,

    /// <summary>L5：多路径离线仿真（快慢击杀、随机分支/乱序池、±300ms 扰动与基线 DPS 对照）。</summary>
    L5 = 5,
}

/// <summary>单条校验诊断发现项。</summary>
public sealed record ValidationFinding(
    [property: JsonPropertyName("level")] ValidationLevel Level,
    [property: JsonPropertyName("severity")] ValidationSeverity Severity,
    [property: JsonPropertyName("code")] string Code,
    [property: JsonPropertyName("message")] string Message,
    [property: JsonPropertyName("location")] string? Location = null,
    [property: JsonPropertyName("args"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyDictionary<string, string>? Args = null);

/// <summary>单个校验层级的汇总结果。</summary>
public sealed record ValidationLevelResult(
    [property: JsonPropertyName("level")] string Level,
    [property: JsonPropertyName("passed")] bool Passed,
    [property: JsonPropertyName("errorCount")] int ErrorCount,
    [property: JsonPropertyName("warningCount")] int WarningCount,
    [property: JsonPropertyName("findings")] IReadOnlyList<ValidationFinding> Findings);

/// <summary>结构化时间轴校验报告（供 CLI `--json` 输出与程序化断言）。</summary>
public sealed record ValidationReport
{
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    [JsonPropertyName("passed")]
    public bool Passed { get; init; }

    [JsonPropertyName("encounterPath")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? EncounterPath { get; init; }

    [JsonPropertyName("jobPath")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? JobPath { get; init; }

    [JsonPropertyName("acrId")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? AcrId { get; init; }

    [JsonPropertyName("levels")]
    public IReadOnlyList<ValidationLevelResult> Levels { get; init; } = [];

    [JsonPropertyName("findings")]
    public IReadOnlyList<ValidationFinding> Findings { get; init; } = [];

    [JsonPropertyName("metrics")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string, double>? Metrics { get; init; }

    [JsonPropertyName("positionalPlan")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public TimelinePositionalPlanSummary? PositionalPlan { get; init; }

    [JsonPropertyName("summary")]
    public string Summary { get; init; } = string.Empty;
}

/// <summary>校验报告 JSON 序列化助手。</summary>
public static class ValidationReportSerializer
{
    /// <summary>共享 JSON 选项。</summary>
    public static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    /// <summary>序列化校验报告为 JSON。</summary>
    public static string Serialize(ValidationReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        return JsonSerializer.Serialize(report, JsonOptions);
    }
}
