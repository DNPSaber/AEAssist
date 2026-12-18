using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;
using AEAssist4.CombatRoutine;
using AEAssist4.Jobs;
using AEAssist4.Simulation;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>Route A 残差规则单条谓词描述（特征索引或名称 + 比较符 + 阈值）。</summary>
public sealed record ResidualPredicateSpec(
    int FeatureIndex,
    string FeatureName,
    string Op,
    float Threshold);

/// <summary>Route A 残差候选规则条目（支持 GCD 分发、oGCD 分发与 <c>suppress-ogcd</c>）。</summary>
public sealed record ResidualRuleCandidate(
    string RuleId,
    string Lane,
    string ActionKey,
    List<ResidualPredicateSpec> Predicates,
    double? ExpectedDeltaRpps = null);

/// <summary>Route A 残差规则集合（用于 <c>--residual-json</c> 与 <c>--candidates</c>）。</summary>
public sealed record ResidualCandidateSet(
    List<ResidualRuleCandidate> Rules);

/// <summary><c>eval-worker</c> 单进程隔离评估摘要。</summary>
public sealed record EvalWorkerReport(
    string Job,
    string Suite,
    double MeanRpps,
    double MeanContribution,
    double MeanSupportShare,
    int FailedActions,
    int GridPassed,
    int GridTotal,
    int FflogsPassed,
    int FflogsTotal,
    Dictionary<string, double> PerScenarioRpps,
    IReadOnlyList<string> FailedGridCells,
    long ElapsedMs);

/// <summary>
/// <c>eval-worker</c> 独立进程评估命令：
/// 在加载目标 ACR 后于 <c>combat.IsEnabled = true</c> 前通过反射注入 Route A 残差候选或 Route B 参数向量，
/// 按 <c>fast</c> / <c>full</c> / <c>grid-full</c> / <c>stress</c> 套件复用 <see cref="EvalAcrCommand"/> 与 <see cref="AuditAcrCommand"/> 输出统一 JSON 指标。
/// </summary>
public static class EvalWorkerCommand
{
    internal static readonly string[] BlmTuningParameterNames = AcrOptimizationRegistry.BlmTuningParameterNames;

    /// <summary>武僧 GCD 残差特征名表（51 项，与 <c>MonkResidualOverride.EvaluateGcdFeature</c> 索引 0..50 一一对应）。</summary>
    internal static readonly string[] MonkGcdFeatureNames = AcrOptimizationRegistry.MonkGcdFeatureNames;

    /// <summary>武僧 oGCD 残差特征名表（42 项，与 <c>MonkResidualOverride.EvaluateOgcdFeature</c> 索引 0..41 一一对应）。</summary>
    internal static readonly string[] MonkOgcdFeatureNames = AcrOptimizationRegistry.MonkOgcdFeatureNames;

    internal static readonly double[] BlmTuningDefaults = AcrOptimizationRegistry.BlmTuningDefaults;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private static readonly (string Id, string Mode, string ScheduleName, long DurationMs, int TargetCount)[] FastEvalScenarios =
    [
        ("free-390", "reactive", "free", 210_000, 1),
        ("lindwurm", "timeline", "lindwurm", 210_000, 1),
        ("m1s", "timeline", "m1s", 240_000, 1),
        ("m2s", "timeline", "m2s", 240_000, 2),
    ];

    private static readonly (string CellId, string ScheduleName, long DurationMs, bool? PotionOverride, FightSegment? ExtraDowntime, string DowntimeMode)[] FastGridGuards =
    [
        ("free-lv100-nopotion", "free", 120_000, false, null, "no-potion"),
        ("free-lv100-shifted-burst", "free", 150_000, true, new FightSegment(95_000, 130_000, FightWindow.Untargetable), "untargetable-95s-130s"),
    ];

    /// <summary>执行 <c>eval-worker</c> 并返回退出码与评估摘要。</summary>
    public static (int ExitCode, EvalWorkerReport? Report) Run(
        string jobKey,
        string? explicitAcrDir,
        string? schedulesDir,
        string? fflogsDir,
        string suite,
        string? tuningJsonPath,
        string? residualJsonPath,
        string? outPath,
        IReadOnlyDictionary<string, string>? settingOverrides = null)
    {
        var sw = Stopwatch.StartNew();
        var normalizedSuite = suite.Trim().ToLowerInvariant();
        if (normalizedSuite is not ("fast" or "full" or "grid-full" or "stress"))
        {
            Console.Error.WriteLine($"error: invalid --suite '{suite}'; expected 'fast', 'full', 'grid-full', or 'stress'.");
            return (2, null);
        }

        if (AcrOptimizationRegistry.TryResolveDescriptor(jobKey) is null)
        {
            Console.Error.WriteLine($"error: unsupported --job '{jobKey}'.");
            return (2, null);
        }

        var preEnableHook = BuildPreEnableHook(jobKey, tuningJsonPath, residualJsonPath);

        EvalWorkerReport report;
        if (normalizedSuite == "fast")
        {
            var evalReport = EvalAcrCommand.RunCustomScenarios(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                [1UL],
                FastEvalScenarios,
                settingOverrides,
                preEnableHook);

            var gridResults = AuditAcrCommand.RunCustomGridCells(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                potionEnabled: true,
                FastGridGuards,
                settingOverrides,
                preEnableHook);

            var failedGridCells = gridResults.Where(static c => !c.Passed).Select(static c => c.CellId).ToArray();
            var gridPassed = gridResults.Count - failedGridCells.Length;
            var totalFailed = evalReport.Aggregate.TotalFailedActions + gridResults.Sum(static c => c.FailedActions);
            var perScen = evalReport.Scenarios.ToDictionary(static s => s.ScenarioId, static s => s.RatedPotencyPerSec, StringComparer.Ordinal);
            sw.Stop();

            report = new EvalWorkerReport(
                Job: evalReport.Job,
                Suite: "fast",
                MeanRpps: evalReport.Aggregate.MeanRatedPotencyPerSec,
                MeanContribution: evalReport.Aggregate.MeanContribution,
                MeanSupportShare: evalReport.Aggregate.MeanSupportWindowShare,
                FailedActions: totalFailed,
                GridPassed: gridPassed,
                GridTotal: gridResults.Count,
                FflogsPassed: 0,
                FflogsTotal: 0,
                PerScenarioRpps: perScen,
                FailedGridCells: failedGridCells,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        else if (normalizedSuite == "full")
        {
            var (exitCode, evalReport) = EvalAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                [1UL, 2UL, 3UL],
                scenarioFilter: null,
                tag: "worker-full",
                jsonPath: null,
                markdownPath: null,
                comparePath: null,
                failBelowBaseline: false,
                settingOverrides: settingOverrides,
                workers: 1,
                preEnableHook: preEnableHook,
                quiet: true);

            if (evalReport is null)
                return (exitCode, null);

            var perScen = evalReport.Scenarios.ToDictionary(static s => s.ScenarioId, static s => s.RatedPotencyPerSec, StringComparer.Ordinal);
            sw.Stop();

            report = new EvalWorkerReport(
                Job: evalReport.Job,
                Suite: "full",
                MeanRpps: evalReport.Aggregate.MeanRatedPotencyPerSec,
                MeanContribution: evalReport.Aggregate.MeanContribution,
                MeanSupportShare: evalReport.Aggregate.MeanSupportWindowShare,
                FailedActions: evalReport.Aggregate.TotalFailedActions,
                GridPassed: 0,
                GridTotal: 0,
                FflogsPassed: 0,
                FflogsTotal: 0,
                PerScenarioRpps: perScen,
                FailedGridCells: [],
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        else if (normalizedSuite == "stress")
        {
            var (evalExitCode, evalReport) = EvalAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                [1UL],
                scenarioFilter: null,
                tag: "worker-stress",
                jsonPath: null,
                markdownPath: null,
                comparePath: null,
                failBelowBaseline: false,
                settingOverrides: settingOverrides,
                workers: 1,
                preEnableHook: preEnableHook,
                quiet: true,
                suite: "stress");

            if (evalReport is null)
                return (evalExitCode, null);

            var (gridExitCode, auditReport) = AuditAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                scenarioName: "free-390",
                horizonSec: 150,
                beamWidth: 96,
                potionEnabled: true,
                runGrid: true,
                jsonPath: null,
                markdownPath: null,
                settingOverrides: settingOverrides,
                workers: 1,
                gridCellFilter: null,
                skipOracle: true,
                preEnableHook: preEnableHook,
                quiet: true,
                gridSuite: "stress");

            if (auditReport is null)
                return (gridExitCode, null);

            var gs = auditReport.GridSummary;
            var failedGrid = gs?.FailureCellIds ?? [];
            var totalFailed = evalReport.Aggregate.TotalFailedActions + (gs?.TotalFailedActions ?? 0);
            var perScen = new Dictionary<string, double>(evalReport.Scenarios.Count + auditReport.GridCells.Count, StringComparer.Ordinal);
            foreach (var s in evalReport.Scenarios)
                perScen[s.ScenarioId] = s.RatedPotencyPerSec;
            foreach (var c in auditReport.GridCells)
                perScen[c.CellId] = c.Rpps;
            sw.Stop();

            report = new EvalWorkerReport(
                Job: evalReport.Job,
                Suite: "stress",
                MeanRpps: evalReport.Aggregate.MeanRatedPotencyPerSec,
                MeanContribution: evalReport.Aggregate.MeanContribution,
                MeanSupportShare: evalReport.Aggregate.MeanSupportWindowShare,
                FailedActions: totalFailed,
                GridPassed: gs?.PassedCells ?? 0,
                GridTotal: gs?.TotalCells ?? 0,
                FflogsPassed: 0,
                FflogsTotal: 0,
                PerScenarioRpps: perScen,
                FailedGridCells: failedGrid,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        else
        {
            var (exitCode, auditReport) = AuditAcrCommand.Run(
                jobKey,
                explicitAcrDir,
                schedulesDir,
                fflogsDir,
                scenarioName: "free-390",
                horizonSec: 150,
                beamWidth: 96,
                potionEnabled: true,
                runGrid: true,
                jsonPath: null,
                markdownPath: null,
                settingOverrides: settingOverrides,
                workers: 1,
                gridCellFilter: null,
                skipOracle: false,
                preEnableHook: preEnableHook,
                quiet: true);

            if (auditReport is null)
                return (exitCode, null);

            var gs = auditReport.GridSummary;
            var ff = auditReport.FflogsAudit;
            var ffPassed = ff?.Invariants.Count(static i => i.Passed) ?? 0;
            var ffTotal = ff?.Invariants.Count ?? 0;
            var failedGrid = gs?.FailureCellIds ?? [];
            var totalFailed = auditReport.OracleComparison.AcrFailedActions + (gs?.TotalFailedActions ?? 0);
            var perScen = auditReport.GridCells.ToDictionary(static c => c.CellId, static c => c.Rpps, StringComparer.Ordinal);
            sw.Stop();

            report = new EvalWorkerReport(
                Job: auditReport.Job,
                Suite: "grid-full",
                MeanRpps: auditReport.OracleComparison.AcrRpps,
                MeanContribution: auditReport.OracleComparison.AcrExpectedContribution,
                MeanSupportShare: auditReport.OracleComparison.AcrSupportWindowShare,
                FailedActions: totalFailed,
                GridPassed: gs?.PassedCells ?? 0,
                GridTotal: gs?.TotalCells ?? 0,
                FflogsPassed: ffPassed,
                FflogsTotal: ffTotal,
                PerScenarioRpps: perScen,
                FailedGridCells: failedGrid,
                ElapsedMs: sw.ElapsedMilliseconds);
        }

        if (!string.IsNullOrWhiteSpace(outPath))
        {
            var full = Path.GetFullPath(outPath);
            var dir = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(dir))
                Directory.CreateDirectory(dir);
            File.WriteAllText(full, JsonSerializer.Serialize(report, JsonOptions), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"EVAL-WORKER [{report.Job}:{report.Suite}] rPPS={report.MeanRpps:F2} contrib={report.MeanContribution:F1} " +
            $"supp={report.MeanSupportShare:P2} failed={report.FailedActions} " +
            $"grid={report.GridPassed}/{report.GridTotal} fflogs={report.FflogsPassed}/{report.FflogsTotal} elapsed={report.ElapsedMs}ms"));

        var ok = report.FailedActions == 0
            && (report.GridTotal == 0 || report.GridPassed == report.GridTotal)
            && (report.FflogsTotal == 0 || report.FflogsPassed == report.FflogsTotal);
        return (ok ? 0 : 1, report);
    }

    internal static Action<LoadedRotation>? BuildPreEnableHook(
        string jobKey,
        double[]? blmTuningValues,
        ResidualCandidateSet? mnkResidualSet)
    {
        if (blmTuningValues is null && mnkResidualSet is null)
            return null;

        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
        return BuildPreEnableHookCore(desc, blmTuningValues, tuningJsonPath: null, mnkResidualSet);
    }

    internal static Action<LoadedRotation>? BuildPreEnableHook(
        string jobKey,
        string? tuningJsonPath,
        string? residualJsonPath)
    {
        var hasTuning = !string.IsNullOrWhiteSpace(tuningJsonPath);
        var hasResidual = !string.IsNullOrWhiteSpace(residualJsonPath);
        if (!hasTuning && !hasResidual)
            return null;

        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);

        if (hasTuning)
        {
            if (!File.Exists(tuningJsonPath))
                throw new FileNotFoundException($"Tuning JSON file not found: '{tuningJsonPath}'.", tuningJsonPath);

            var rawTuning = File.ReadAllText(tuningJsonPath!);
            using var _ = JsonDocument.Parse(rawTuning, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }

        ResidualCandidateSet? residualSet = null;
        if (hasResidual)
        {
            if (!File.Exists(residualJsonPath))
                throw new FileNotFoundException($"Residual JSON file not found: '{residualJsonPath}'.", residualJsonPath);

            residualSet = LoadResidualSet(residualJsonPath!);
        }

        return BuildPreEnableHookCore(desc, tuningValues: null, tuningJsonPath, residualSet);
    }

    private static Action<LoadedRotation> BuildPreEnableHookCore(
        OptimizationJobDescriptor desc,
        double[]? tuningValues,
        string? tuningJsonPath,
        ResidualCandidateSet? residualSet) =>
        loaded =>
        {
            var asm = ResolveAcrPackageAssembly(loaded);
            if (tuningValues is not null || !string.IsNullOrWhiteSpace(tuningJsonPath))
            {
                var values = tuningValues ?? AcrOptimizationRegistry.LoadTuningValues(tuningJsonPath!, desc.Key, asm);
                var tuningType = AcrOptimizationRegistry.ResolveTuningType(asm, desc)
                    ?? throw new InvalidOperationException(
                        $"Failed to locate tuning type '{desc.Namespace}.{desc.ClassPrefix}Tuning' in assembly '{asm.GetName().Name}'.");
                var setMethod = tuningType.GetMethod(
                    "SetValues",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    binder: null,
                    types: [typeof(double[])],
                    modifiers: null)
                    ?? throw new InvalidOperationException($"Tuning type '{tuningType.FullName}' does not expose static SetValues(double[]).");
                InvokeStatic(setMethod, [values]);
            }

            if (residualSet is not null)
            {
                var (codes, predCounts, featIdx, ops, thresholds) = PackResidualRules(desc.Key, asm, residualSet.Rules);
                var overrideType = AcrOptimizationRegistry.ResolveResidualOverrideType(asm, desc)
                    ?? throw new InvalidOperationException(
                        $"Failed to locate residual override type '{desc.Namespace}.{desc.ClassPrefix}ResidualOverride' in assembly '{asm.GetName().Name}'.");
                var setMethod = overrideType.GetMethod(
                    "SetCandidateRules",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static,
                    binder: null,
                    types: [typeof(int[]), typeof(int[]), typeof(int[]), typeof(int[]), typeof(float[])],
                    modifiers: null)
                    ?? throw new InvalidOperationException($"Residual override type '{overrideType.FullName}' does not expose static SetCandidateRules(...).");
                InvokeStatic(setMethod, [codes, predCounts, featIdx, ops, thresholds]);
            }
        };

    private static void InvokeStatic(MethodInfo method, object?[] args)
    {
        try
        {
            method.Invoke(null, args);
        }
        catch (TargetInvocationException tie) when (tie.InnerException is not null)
        {
            throw tie.InnerException;
        }
    }

    private static Assembly ResolveAcrPackageAssembly(LoadedRotation loaded)
    {
        var asmFileName = Path.GetFileNameWithoutExtension(loaded.AssemblyPath);
        if (string.IsNullOrWhiteSpace(asmFileName))
            asmFileName = loaded.FolderName;

        var expectedAlcName = $"AEAssist4.ACR.{asmFileName}.{loaded.SessionKey.Generation}";
        foreach (var alc in AssemblyLoadContext.All)
        {
            if (!string.Equals(alc.Name, expectedAlcName, StringComparison.Ordinal))
                continue;
            foreach (var candidate in alc.Assemblies)
            {
                if (string.Equals(candidate.GetName().Name, asmFileName, StringComparison.Ordinal))
                    return candidate;
            }
        }

        foreach (var alc in AssemblyLoadContext.All)
        {
            foreach (var candidate in alc.Assemblies)
            {
                if (string.Equals(candidate.GetName().Name, asmFileName, StringComparison.Ordinal))
                    return candidate;
            }
        }

        throw new InvalidOperationException(
            $"Failed to resolve ACR package assembly '{asmFileName}' in ALC '{expectedAlcName}'.");
    }

    internal static (int[] Codes, int[] PredCounts, int[] FeatIdx, int[] Ops, float[] Thresholds) PackResidualRules(
        IReadOnlyList<ResidualRuleCandidate> rules) =>
        PackResidualRules("mnk", asm: null, rules);

    internal static (int[] Codes, int[] PredCounts, int[] FeatIdx, int[] Ops, float[] Thresholds) PackResidualRules(
        string jobKey,
        Assembly? asm,
        IReadOnlyList<ResidualRuleCandidate> rules)
    {
        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
        var (gcdFeatures, ogcdFeatures, resolveCode) = AcrOptimizationRegistry.ResolveResidualMetadata(asm, desc);

        var totalPreds = 0;
        for (var i = 0; i < rules.Count; i++)
            totalPreds += rules[i].Predicates.Count;

        var codes = new int[rules.Count];
        var predCounts = new int[rules.Count];
        var featIdx = new int[totalPreds];
        var ops = new int[totalPreds];
        var thresholds = new float[totalPreds];

        var pOffset = 0;
        for (var i = 0; i < rules.Count; i++)
        {
            var rule = rules[i];
            codes[i] = resolveCode(rule.Lane, rule.ActionKey);
            predCounts[i] = rule.Predicates.Count;
            var isOgcdLane = !string.Equals(rule.Lane, "gcd", StringComparison.OrdinalIgnoreCase);
            var featureTable = isOgcdLane ? ogcdFeatures : gcdFeatures;

            for (var p = 0; p < rule.Predicates.Count; p++)
            {
                var pred = rule.Predicates[p];
                featIdx[pOffset] = ResolveFeatureIndex(desc.Key, isOgcdLane, featureTable, pred.FeatureIndex, pred.FeatureName);
                ops[pOffset] = string.Equals(pred.Op.Trim(), ">", StringComparison.Ordinal) || string.Equals(pred.Op.Trim(), "1", StringComparison.Ordinal) ? 1 : 0;
                thresholds[pOffset] = pred.Threshold;
                pOffset++;
            }
        }

        return (codes, predCounts, featIdx, ops, thresholds);
    }

    internal static int ResolveLaneAndActionCode(string lane, string actionKey) =>
        AcrOptimizationRegistry.ResolveMonkLaneAndActionCode(lane, actionKey);

    private static int ResolveFeatureIndex(
        string jobKey,
        bool isOgcd,
        string[] featureTable,
        int explicitIndex,
        string featureName)
    {
        if (explicitIndex >= 0)
            return explicitIndex;

        for (var i = 0; i < featureTable.Length; i++)
        {
            if (string.Equals(featureTable[i], featureName, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        throw new ArgumentException($"Unknown {jobKey.ToUpperInvariant()} {(isOgcd ? "oGCD" : "GCD")} feature '{featureName}'.");
    }

    internal static double[] LoadTuningValues(string path) =>
        AcrOptimizationRegistry.LoadTuningValues(path, "blm");

    internal static double[] LoadTuningValues(string path, string jobKey, Assembly? asm = null) =>
        AcrOptimizationRegistry.LoadTuningValues(path, jobKey, asm);

    internal static ResidualCandidateSet LoadResidualSet(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
        {
            var list = JsonSerializer.Deserialize<List<ResidualRuleCandidate>>(json, JsonOptions) ?? [];
            return new ResidualCandidateSet(list);
        }

        var set = JsonSerializer.Deserialize<ResidualCandidateSet>(json, JsonOptions);
        return set ?? new ResidualCandidateSet([]);
    }

    internal static async Task<(int ExitCode, string Stdout, string Stderr)> RunChildValidatorAsync(IReadOnlyList<string> args)
    {
        var entryAssemblyPath = typeof(Program).Assembly.Location;
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        psi.ArgumentList.Add("exec");
        psi.ArgumentList.Add(entryAssemblyPath);
        for (var i = 0; i < args.Count; i++)
            psi.ArgumentList.Add(args[i]);

        using var proc = Process.Start(psi)
            ?? throw new InvalidOperationException("Failed to start child dotnet exec process.");

        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        await Task.WhenAll(stdoutTask, stderrTask).ConfigureAwait(false);
        await proc.WaitForExitAsync().ConfigureAwait(false);
        return (proc.ExitCode, stdoutTask.Result, stderrTask.Result);
    }
}
