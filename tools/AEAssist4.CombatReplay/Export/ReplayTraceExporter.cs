using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatReplay.Benchmarks;
using AEAssist4.CombatReplay.Evaluation;

namespace AEAssist4.CombatReplay;

/// <summary>Trust Studio 2D 画布逐帧回放轨迹文档（<c>replay-trace.json</c>）。</summary>
public sealed record ReplayTraceDocument
{
    /// <summary>轨迹格式版本。</summary>
    [JsonPropertyName("schemaVersion")]
    public int SchemaVersion { get; init; } = 1;

    /// <summary>战斗唯一标识。</summary>
    [JsonPropertyName("fightKey")]
    public string FightKey { get; init; } = string.Empty;

    /// <summary>机制模块键名。</summary>
    [JsonPropertyName("moduleKey")]
    public string ModuleKey { get; init; } = string.Empty;

    /// <summary>扮演的小队站位。</summary>
    [JsonPropertyName("perspectivePosition")]
    public string PerspectivePosition { get; init; } = string.Empty;

    /// <summary>生效的攻略预设 ID。</summary>
    [JsonPropertyName("strategyPresetId")]
    public string StrategyPresetId { get; init; } = string.Empty;

    /// <summary>核心量化指标。</summary>
    [JsonPropertyName("metrics")]
    public CombatReplayMetrics Metrics { get; init; } = new();

    /// <summary>受击/结算判定明细。</summary>
    [JsonPropertyName("hitEvents")]
    public IReadOnlyList<ReplayHitEvent> HitEvents { get; init; } = [];

    /// <summary>逐帧 2D 快照。</summary>
    [JsonPropertyName("frames")]
    public IReadOnlyList<ReplayFrameSnapshot> Frames { get; init; } = [];
}

/// <summary>2D 轨迹与 JSON 报告导出器。</summary>
public static class ReplayTraceExporter
{
    private static readonly Encoding Utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions PrettyJsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>将回放结果封装为 2D 轨迹文档并序列化为 JSON。</summary>
    public static string SerializeTraceJson(CombatReplayReport report)
    {
        ArgumentNullException.ThrowIfNull(report);
        var doc = new ReplayTraceDocument
        {
            FightKey = report.FightKey,
            ModuleKey = report.ModuleKey,
            PerspectivePosition = report.PerspectivePosition,
            StrategyPresetId = report.StrategyPresetId,
            Metrics = report.Metrics,
            HitEvents = report.HitEvents,
            Frames = report.FrameTrace,
        };
        return JsonSerializer.Serialize(doc, PrettyJsonOptions);
    }

    /// <summary>将 2D 轨迹文档原子写入磁盘（<c>replay-trace.json</c>）。</summary>
    public static void WriteTraceFile(string outputPath, CombatReplayReport report) =>
        WriteTextAtomic(outputPath, SerializeTraceJson(report));

    /// <summary>将结构化回放报告原子写入磁盘 JSON 文件。</summary>
    public static void WriteReportFile(string outputPath, CombatReplayReport report) =>
        WriteTextAtomic(outputPath, JsonSerializer.Serialize(report, PrettyJsonOptions));

    /// <summary>将多攻略 A/B 对比报告原子写入磁盘 JSON 文件。</summary>
    public static void WriteComparisonFile(string outputPath, StrategyAbComparisonReport report) =>
        WriteTextAtomic(outputPath, JsonSerializer.Serialize(report, PrettyJsonOptions));

    /// <summary>将四轴自动化评测报告原子写入磁盘 JSON 文件。</summary>
    public static void WriteFourAxisReportFile(string outputPath, FourAxisEvaluationReport report) =>
        WriteTextAtomic(outputPath, FourAxisReportFormatter.ToJson(report, indented: true));

    /// <summary>将离线五场景四轴基准套件报告原子写入磁盘 JSON 文件。</summary>
    public static void WriteFourAxisBenchmarkSuiteFile(string outputPath, FourAxisBenchmarkSuiteReport report) =>
        WriteTextAtomic(outputPath, FourAxisBenchmarkFormatter.ToJson(report, indented: true));

    private static void WriteTextAtomic(string outputPath, string content)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullPath = Path.GetFullPath(outputPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        var tmpPath = $"{fullPath}.{Environment.ProcessId}.{Guid.NewGuid():N}.tmp";
        try
        {
            var bytes = Utf8NoBom.GetBytes(content);
            using (var fs = new FileStream(tmpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                fs.Write(bytes);
                fs.Flush(flushToDisk: true);
            }
            File.Move(tmpPath, fullPath, overwrite: true);
        }
        finally
        {
            if (File.Exists(tmpPath))
            {
                try { File.Delete(tmpPath); } catch { }
            }
        }
    }
}
