using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using AEAssist4.Timeline.Validator.Generation.Job;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>五级校验请求参数。</summary>
public sealed record ValidationRequest
{
    /// <summary>可选副本轴文件路径（<c>.encounter.json</c>）。</summary>
    public string? EncounterPath { get; init; }

    /// <summary>可选职业轴或统一轴文件路径（<c>.job.json</c> / <c>.json</c>）。</summary>
    public string? JobPath { get; init; }

    /// <summary>可选内存副本轴 JSON（未提供时从 <see cref="EncounterPath"/> 读取）。</summary>
    public string? EncounterJson { get; init; }

    /// <summary>可选内存职业轴 JSON（未提供时从 <see cref="JobPath"/> 读取）。</summary>
    public string? JobJson { get; init; }

    /// <summary>要执行的校验层级集合（支持 <c>L1</c>/<c>L2</c>/<c>L3</c>/<c>L4</c>/<c>L5</c>/<c>all</c>）。</summary>
    public string Level { get; init; } = "all";

    /// <summary>可选 ACR 能力清单文件或目录路径。</summary>
    public string? CapabilitiesPath { get; init; }

    /// <summary>可选 ACR 包根目录。</summary>
    public string? AcrDirectory { get; init; }

    /// <summary>可选职业配置档案名或路径。</summary>
    public string? ProfileNameOrPath { get; init; }

    /// <summary>可选 JSON 报告输出路径。</summary>
    public string? JsonReportPath { get; init; }

    /// <summary>是否启用 L5 快速预览模式（仅跑基准 + 主正常轨迹，默认 <c>false</c> 执行全量多路径回归）。</summary>
    public bool FastSimulation { get; init; }

    /// <summary>可选内存脚本覆盖项（供 Studio 未保存草稿校验使用）。</summary>
    public IReadOnlyList<(string RelativePath, string Content)>? ScriptOverrides { get; init; }

    /// <summary>可选预编译脚本实例覆盖项（调用方负责释放生命周期）。</summary>
    public CompiledTimelineScript? CompiledScriptOverride { get; init; }
}

/// <summary>五级时间轴校验调度器：协调 L1（结构指纹）、L2（阶段图与脚本计划提取）、L3（能力绑定与 CD 推演）、L4（脚本安全/性能门禁）与 L5（多路径仿真）。</summary>
public static class TimelineValidatorRunner
{
    /// <summary>解析层级选项；非法层级名称返回 false。</summary>
    public static bool TryParseLevels(string levelSpec, out HashSet<ValidationLevel> levels, out string error)
    {
        levels = [];
        error = string.Empty;

        if (string.IsNullOrWhiteSpace(levelSpec) || string.Equals(levelSpec, "all", StringComparison.OrdinalIgnoreCase))
        {
            levels.Add(ValidationLevel.L1);
            levels.Add(ValidationLevel.L2);
            levels.Add(ValidationLevel.L3);
            levels.Add(ValidationLevel.L4);
            levels.Add(ValidationLevel.L5);
            return true;
        }

        foreach (var token in levelSpec.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (token.ToUpperInvariant())
            {
                case "L1":
                    levels.Add(ValidationLevel.L1);
                    break;
                case "L2":
                    levels.Add(ValidationLevel.L1);
                    levels.Add(ValidationLevel.L2);
                    break;
                case "L3":
                    levels.Add(ValidationLevel.L1);
                    levels.Add(ValidationLevel.L3);
                    break;
                case "L4":
                    levels.Add(ValidationLevel.L1);
                    levels.Add(ValidationLevel.L4);
                    break;
                case "L5":
                    levels.Add(ValidationLevel.L1);
                    levels.Add(ValidationLevel.L5);
                    break;
                case "ALL":
                    levels.Add(ValidationLevel.L1);
                    levels.Add(ValidationLevel.L2);
                    levels.Add(ValidationLevel.L3);
                    levels.Add(ValidationLevel.L4);
                    levels.Add(ValidationLevel.L5);
                    break;
                default:
                    error = $"error: unknown validation level '{token}'. Expected L1|L2|L3|L4|L5|all.";
                    return false;
            }
        }

        if (levels.Count == 0)
        {
            error = "error: validation level cannot be empty.";
            return false;
        }

        return true;
    }

    /// <summary>执行时间轴多级校验并返回结构化报告。</summary>
    public static ValidationReport Run(ValidationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!TryParseLevels(request.Level, out var requestedLevels, out var levelErr))
            throw new ArgumentException(levelErr, nameof(request));

        string? encounterJson = request.EncounterJson ?? (request.EncounterPath is not null ? File.ReadAllText(request.EncounterPath) : null);
        string? jobJson = request.JobJson ?? (request.JobPath is not null ? File.ReadAllText(request.JobPath) : null);

        if (encounterJson is null && jobJson is null)
            throw new ArgumentException("Either EncounterPath/EncounterJson or JobPath/JobJson must be provided.", nameof(request));

        var allFindings = new List<ValidationFinding>();
        var levelResults = new List<ValidationLevelResult>();
        Dictionary<string, double>? metrics = null;

        // L1：始终运行，解析 schedule、jobRoot 与脚本源码清单。
        var (l1Findings, context) = TimelineL1Validator.Validate(
            encounterJson,
            request.EncounterPath,
            jobJson,
            request.JobPath,
            request.ScriptOverrides);
        allFindings.AddRange(l1Findings);
        levelResults.Add(SummarizeLevel("L1", l1Findings));

        var canContinue = context.Schedule is not null || context.JobRoot is not null;
        var needsScriptCompile = canContinue
            && context.JobRoot is not null
            && (context.ResolvedScriptSources.Count > 0 || request.CompiledScriptOverride is not null)
            && (requestedLevels.Contains(ValidationLevel.L2)
                || requestedLevels.Contains(ValidationLevel.L3)
                || requestedLevels.Contains(ValidationLevel.L4)
                || requestedLevels.Contains(ValidationLevel.L5));

        var needsEncounterScriptCompile = canContinue
            && context.ResolvedEncounterScriptSources.Count > 0
            && (requestedLevels.Contains(ValidationLevel.L2)
                || requestedLevels.Contains(ValidationLevel.L4)
                || requestedLevels.Contains(ValidationLevel.L5));

        CompiledTimelineScript? ownedCompiled = null;
        CompiledTimelineScript? ownedEncounterCompiled = null;

        try
        {
            if (needsScriptCompile)
            {
                var sharedCacheDir = ResolvePersistentScriptCacheDirectory("job");
                context = CompileAndExtractContext(context, sharedCacheDir, request.CompiledScriptOverride);
                if (request.CompiledScriptOverride is null)
                    ownedCompiled = context.CompiledScript;
            }

            if (needsEncounterScriptCompile)
            {
                var sharedEncounterCacheDir = ResolvePersistentScriptCacheDirectory("encounter");
                context = CompileAndExtractEncounterContext(context, sharedEncounterCacheDir);
                ownedEncounterCompiled = context.CompiledEncounterScript;
            }

            TimelinePublication? publication = null;
            if (canContinue && requestedLevels.Contains(ValidationLevel.L2))
            {
                var (l2Findings, lowered) = TimelineL2Validator.Validate(context, request.JobPath);
                publication = lowered;
                allFindings.AddRange(l2Findings);
                levelResults.Add(SummarizeLevel("L2", l2Findings));
            }

            AcrCapabilityManifest? manifest = null;
            IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null;
            if (canContinue && (requestedLevels.Contains(ValidationLevel.L3) || requestedLevels.Contains(ValidationLevel.L4))
                && !string.IsNullOrWhiteSpace(context.AcrId))
            {
                (manifest, commandSpecs) = ResolveCapabilitiesAndSpecs(
                    context.AcrId!,
                    request.CapabilitiesPath,
                    request.AcrDirectory);
            }

            if (canContinue && requestedLevels.Contains(ValidationLevel.L3))
            {
                JobProfileDocument? explicitProfile = null;
                if (!string.IsNullOrWhiteSpace(request.ProfileNameOrPath))
                    explicitProfile = JobProfileLoader.Load(request.ProfileNameOrPath);

                var l3Findings = TimelineL3Validator.Validate(
                    context,
                    publication,
                    manifest,
                    explicitProfile,
                    request.JobPath,
                    commandSpecs);
                allFindings.AddRange(l3Findings);
                levelResults.Add(SummarizeLevel("L3", l3Findings));
            }

            if (canContinue && requestedLevels.Contains(ValidationLevel.L4))
            {
                var (l4Findings, l4Metrics) = TimelineL4Validator.Validate(
                    context,
                    publication,
                    manifest,
                    request.JobPath,
                    commandSpecs,
                    request.CompiledScriptOverride);
                allFindings.AddRange(l4Findings);
                levelResults.Add(SummarizeLevel("L4", l4Findings));
                if (l4Metrics.Count > 0)
                {
                    metrics ??= new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var (k, v) in l4Metrics)
                        metrics[k] = v;
                }
            }

            if (canContinue && requestedLevels.Contains(ValidationLevel.L5))
            {
                var (l5Findings, l5Metrics) = TimelineL5Simulator.Simulate(
                    context,
                    publication,
                    encounterJson,
                    jobJson,
                    request.AcrDirectory,
                    request.JobPath,
                    request.FastSimulation);
                allFindings.AddRange(l5Findings);
                levelResults.Add(SummarizeLevel("L5", l5Findings));
                if (l5Metrics.Count > 0)
                {
                    metrics ??= new Dictionary<string, double>(StringComparer.Ordinal);
                    foreach (var (k, v) in l5Metrics)
                        metrics[k] = v;
                }
            }
        }
        finally
        {
            ownedCompiled?.Dispose();
            ownedEncounterCompiled?.Dispose();
        }

        var errorCount = allFindings.Count(static f => f.Severity == ValidationSeverity.Error);
        var warnCount = allFindings.Count(static f => f.Severity == ValidationSeverity.Warning);
        var passed = errorCount == 0;

        var positionalPlan = context.PositionalScriptPlan
            ?? (context.ResolvedScriptSources.Count > 0
                ? TimelinePositionalScriptAnalyzer.Analyze(context.ResolvedScriptSources, context.JobPlan)
                : null);
        var positionalSummary = TimelinePositionalScriptAnalyzer.BuildSummary(context.Schedule, positionalPlan);

        var report = new ValidationReport
        {
            Passed = passed,
            EncounterPath = request.EncounterPath,
            JobPath = request.JobPath,
            AcrId = context.AcrId,
            Levels = levelResults,
            Findings = allFindings,
            Metrics = metrics,
            PositionalPlan = positionalSummary,
            Summary = $"{(passed ? "PASS" : "FAIL")} levels=[{string.Join(",", levelResults.Select(static l => l.Level))}] errors={errorCount} warnings={warnCount}",
        };

        if (!string.IsNullOrWhiteSpace(request.JsonReportPath))
        {
            var outDir = Path.GetDirectoryName(Path.GetFullPath(request.JsonReportPath));
            if (!string.IsNullOrEmpty(outDir))
                Directory.CreateDirectory(outDir);
            File.WriteAllText(request.JsonReportPath, ValidationReportSerializer.Serialize(report));
        }

        return report;
    }

    /// <summary>解析跨 CLI 调用复用的持久化 Roslyn 脚本缓存目录（原子写盘 + SHA-256 提交标记，多进程与并发线程安全）。</summary>
    internal static string ResolvePersistentScriptCacheDirectory(string kind)
    {
        var dir = AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrEmpty(dir); i++)
        {
            if (File.Exists(Path.Combine(dir, "AEAssist4.sln"))
                || File.Exists(Path.Combine(dir, "acr", "AEAssist.ACR.sln")))
            {
                return Path.Combine(dir, "artifacts", "timeline-script-cache", kind);
            }

            var parent = Directory.GetParent(dir);
            dir = parent?.FullName ?? string.Empty;
        }

        return Path.Combine(Path.GetTempPath(), "AEAssist4", "timeline-script-cache", kind);
    }

    /// <summary>编译一次脚本并提取 <see cref="TimelineCompiledJobPlan"/>，供跨级别共享。</summary>
    internal static ParsedValidationContext CompileAndExtractContext(
        ParsedValidationContext context,
        string cacheDir,
        CompiledTimelineScript? compiledOverride)
    {
        if (compiledOverride is not null)
        {
            var extraction = TimelineScriptPlanExtractor.Extract(compiledOverride, context.Schedule);
            var posPlan = TimelinePositionalScriptAnalyzer.Analyze(context.ResolvedScriptSources, extraction.Plan);
            return context with
            {
                CompiledScript = compiledOverride,
                JobPlan = extraction.Plan,
                PositionalScriptPlan = posPlan,
                ScriptCompileDiagnostics = compiledOverride.Warnings,
                PlanExtractionDiagnostics = extraction.Diagnostics,
                ScriptCompileAttempted = true,
                ScriptCompileSucceeded = true,
                SharedScriptCacheDir = cacheDir,
            };
        }

        if (context.ResolvedScriptSources.Count == 0)
        {
            return context with
            {
                ScriptCompileAttempted = true,
                ScriptCompileSucceeded = false,
                SharedScriptCacheDir = cacheDir,
            };
        }

        Directory.CreateDirectory(cacheDir);
        var compileResult = TimelineScriptCompiler.CompileOrLoadFromCache(
            context.ResolvedScriptSources,
            cacheDir,
            bypassCache: false);

        if (!compileResult.Success || compileResult.Compiled is null)
        {
            compileResult.Compiled?.Dispose();
            return context with
            {
                CompiledScript = null,
                JobPlan = null,
                ScriptCompileDiagnostics = compileResult.Diagnostics,
                PlanExtractionDiagnostics = [],
                ScriptCompileAttempted = true,
                ScriptCompileSucceeded = false,
                SharedScriptCacheDir = cacheDir,
            };
        }

        var planExtraction = TimelineScriptPlanExtractor.Extract(compileResult.Compiled, context.Schedule);
        var positionalPlan = TimelinePositionalScriptAnalyzer.Analyze(context.ResolvedScriptSources, planExtraction.Plan);
        return context with
        {
            CompiledScript = compileResult.Compiled,
            JobPlan = planExtraction.Plan,
            PositionalScriptPlan = positionalPlan,
            ScriptCompileDiagnostics = compileResult.Diagnostics,
            PlanExtractionDiagnostics = planExtraction.Diagnostics,
            ScriptCompileAttempted = true,
            ScriptCompileSucceeded = true,
            SharedScriptCacheDir = cacheDir,
        };
    }

    /// <summary>编译一次副本感知脚本并提取 <see cref="TimelineCompiledEncounterPlan"/>，供跨级别共享。</summary>
    internal static ParsedValidationContext CompileAndExtractEncounterContext(
        ParsedValidationContext context,
        string cacheDir)
    {
        if (context.ResolvedEncounterScriptSources.Count == 0)
        {
            return context with
            {
                EncounterScriptCompileAttempted = true,
                EncounterScriptCompileSucceeded = false,
                SharedEncounterScriptCacheDir = cacheDir,
            };
        }

        Directory.CreateDirectory(cacheDir);
        var compileResult = TimelineScriptCompiler.CompileOrLoadFromCache(
            context.ResolvedEncounterScriptSources,
            cacheDir,
            TimelineScriptKind.Encounter,
            bypassCache: false);

        if (!compileResult.Success || compileResult.Compiled is null)
        {
            compileResult.Compiled?.Dispose();
            return context with
            {
                CompiledEncounterScript = null,
                EncounterPlan = null,
                EncounterScriptCompileDiagnostics = compileResult.Diagnostics,
                EncounterPlanExtractionDiagnostics = [],
                EncounterScriptCompileAttempted = true,
                EncounterScriptCompileSucceeded = false,
                SharedEncounterScriptCacheDir = cacheDir,
            };
        }

        var planExtraction = TimelineEncounterPlanExtractor.Extract(compileResult.Compiled, context.Schedule);
        return context with
        {
            CompiledEncounterScript = compileResult.Compiled,
            EncounterPlan = planExtraction.Plan,
            EncounterScriptCompileDiagnostics = compileResult.Diagnostics,
            EncounterPlanExtractionDiagnostics = planExtraction.Diagnostics,
            EncounterScriptCompileAttempted = true,
            EncounterScriptCompileSucceeded = true,
            SharedEncounterScriptCacheDir = cacheDir,
        };
    }

    /// <summary>解析指定 ACR 的能力清单与命令参数规格表。</summary>
    internal static (AcrCapabilityManifest? Manifest, IReadOnlyDictionary<string, CommandSpec>? CommandSpecs) ResolveCapabilitiesAndSpecs(
        string acrId,
        string? capabilitiesPath,
        string? acrDir)
    {
        var manifest = CapabilitiesCommand.ResolveManifestForAcr(acrId, capabilitiesPath, acrDir);
        IReadOnlyDictionary<string, CommandSpec>? specs = null;

        try
        {
            var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(acrDir);
            if (resolvedAcrDir is not null)
            {
                var exported = CapabilitiesCommand.ExportFromAcrDirectory(resolvedAcrDir, acrId);
                if (exported.Count > 0 && exported[0].ApiDocument is { } apiDoc)
                {
                    var dict = new Dictionary<string, CommandSpec>(apiDoc.Commands.Count, StringComparer.Ordinal);
                    foreach (var cmd in apiDoc.Commands)
                    {
                        if (cmd.Spec is not null)
                            dict[cmd.Name] = cmd.Spec;
                    }
                    if (dict.Count > 0)
                        specs = dict;
                    manifest ??= exported[0].Manifest;
                }
            }
        }
        catch
        {
        }

        return (manifest, specs);
    }

    private static ValidationLevelResult SummarizeLevel(string levelName, List<ValidationFinding> findings)
    {
        var errors = findings.Count(static f => f.Severity == ValidationSeverity.Error);
        var warnings = findings.Count(static f => f.Severity == ValidationSeverity.Warning);
        return new ValidationLevelResult(levelName, errors == 0, errors, warnings, findings);
    }
}
