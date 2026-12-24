namespace AEAssist4.Simulator.Automation;

// ImGui UI 自动化测试与截图流水线的命令行参数模型与解析器。
public sealed record UiTestOptions(
    // 执行套件范围：all / host / combat / bard / tank。
    string Suite,
    // 界面语言（如 zh-CN / en）。
    string Language,
    // 报告与截图输出目录。
    string OutputDir,
    // 离屏渲染视口宽度（像素）。
    int ViewportWidth,
    // 离屏渲染视口高度（像素）。
    int ViewportHeight,
    // 是否显示真实窗口同步预览。
    bool Headed,
    // 是否额外生成带控件包围盒标注的调试截图。
    bool AnnotateScreenshots,
    // 可选视觉回归基准截图目录。
    string? BaselineDir,
    // 是否以当前输出覆盖基准目录。
    bool UpdateBaselines,
    // 可选 ACR 目录。
    string? AcrDirectory,
    // 可选指定目标包目录名。
    string? TargetFolder)
{
    /// <summary>从模拟器命令行参数解析 UI 自动化测试配置。</summary>
    public static UiTestOptions Parse(string[] args, Func<string, string?> parseStringOption, string? acrDirectory, string? targetFolder)
    {
        var suite = parseStringOption("suite") ?? "all";
        var language = parseStringOption("lang") ?? "zh-CN";
        var outputDir = Path.GetFullPath(parseStringOption("out") ?? Path.Combine("artifacts", "ui-tests", "latest"));
        var viewportRaw = parseStringOption("viewport") ?? "1440x900";
        var (vw, vh) = ParseViewport(viewportRaw);
        var headed = args.Contains("--headed", StringComparer.OrdinalIgnoreCase);
        var annotate = args.Contains("--annotate", StringComparer.OrdinalIgnoreCase);
        var baseline = parseStringOption("baseline");
        var baselineDir = string.IsNullOrWhiteSpace(baseline) ? null : Path.GetFullPath(baseline);
        var updateBaselines = args.Contains("--update-baselines", StringComparer.OrdinalIgnoreCase);

        if (updateBaselines && string.IsNullOrWhiteSpace(baselineDir))
            throw new ArgumentException("--update-baselines requires --baseline=<dir>.");

        return new UiTestOptions(
            suite.ToLowerInvariant(),
            language,
            outputDir,
            vw,
            vh,
            headed,
            annotate,
            baselineDir,
            updateBaselines,
            acrDirectory,
            targetFolder);
    }

    private static (int Width, int Height) ParseViewport(string raw)
    {
        var parts = raw.Split('x', 'X');
        if (parts.Length != 2
            || !int.TryParse(parts[0], out var w)
            || !int.TryParse(parts[1], out var h)
            || w < 800
            || h < 600
            || w > 3840
            || h > 2160)
        {
            throw new ArgumentException($"--viewport must be written as <W>x<H> within 800x600..3840x2160: '{raw}'.");
        }
        return (w, h);
    }
}
