using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text;
using System.Text.Json;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>Route B 连续/离散调参规格条目（<c>--param-spec &lt;path.json&gt;</c>）。</summary>
public sealed record OptParamSpec(
    string Name,
    int Index,
    double Min,
    double Max,
    double Step,
    double DefaultValue);

/// <summary>单轮优化账本记录（记录快筛、复核与单调接收状态）。</summary>
public sealed record OptimizeRoundEntry(
    int Round,
    string Strategy,
    int ScreenedCount,
    int VerifiedCount,
    bool Accepted,
    string? AcceptedLabel,
    double FastMeanRpps,
    double FullMeanRpps,
    double FullMeanContribution,
    int GridPassed,
    int GridTotal,
    long ElapsedMs);

/// <summary><c>optimize-acr</c> 统一离线策略优化报告（支持 Route A 残差提升与 Route B 参数搜索）。</summary>
public sealed record AcrOptimizeReport(
    string Job,
    string Mode,
    double BaselineFullRpps,
    double FinalFullRpps,
    double BaselineFullContribution,
    double FinalFullContribution,
    int BaselineGridPassed,
    int FinalGridPassed,
    int GridTotal,
    int FflogsPassed,
    int FflogsTotal,
    IReadOnlyList<OptimizeRoundEntry> Rounds,
    IReadOnlyList<ResidualRuleCandidate>? AcceptedResidualRules,
    Dictionary<string, double>? WinningParameters,
    double[]? WinningVector,
    string? EmittedCsPath,
    long ElapsedMs);

/// <summary>
/// <c>optimize-acr</c> 统一离线闭环优化命令：
/// 1) Route A（<c>--mode residual</c>）：加载 <c>--candidates</c> 外部残差候选集 + 并行 <c>eval-worker --suite fast</c> 贪心单调提升 + <c>full</c>/<c>grid-full</c> 严格门禁 + 零分配 <c>&lt;Job&gt;ResidualRules.g.cs</c> 发射；
/// 2) Route B（<c>--mode param</c>）：加载 <c>--param-spec</c>，交替执行坐标模式搜索（带步长衰减 <c>*= 0.6</c>）与 <c>(1+λ)</c> 演化搜索，并经严格门禁单调接收。
/// </summary>
public static class OptimizeAcrCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>执行 <c>optimize-acr</c> 离线闭环优化。</summary>
    public static (int ExitCode, AcrOptimizeReport? Report) Run(
        string jobKey,
        string mode,
        string? explicitAcrDir,
        string? schedulesDir,
        string? fflogsDir,
        int workers,
        int rounds,
        int population,
        int seed,
        string? candidatesPath,
        string? paramSpecPath,
        string? emitCsPath,
        string? jsonPath,
        string? markdownPath,
        IReadOnlyDictionary<string, string>? settingOverrides = null)
    {
        var sw = Stopwatch.StartNew();
        var normMode = mode.Trim().ToLowerInvariant();
        if (normMode is not ("residual" or "param"))
        {
            Console.Error.WriteLine($"error: invalid --mode '{mode}'; expected 'residual' or 'param'.");
            return (2, null);
        }

        if (AcrOptimizationRegistry.TryResolveDescriptor(jobKey) is null)
        {
            Console.Error.WriteLine($"error: unsupported --job '{jobKey}'.");
            return (2, null);
        }

        if (workers <= 0 || rounds <= 0 || population <= 0)
        {
            Console.Error.WriteLine("error: --workers, --rounds, and --population must be positive integers.");
            return (2, null);
        }

        var resolvedAcrDir = CapabilitiesCommand.TryResolveAcrDirectory(explicitAcrDir);
        if (resolvedAcrDir is null)
        {
            Console.Error.WriteLine($"error: ACR directory not found ({explicitAcrDir ?? "Output/Release/ACR or Output/Debug/ACR"}).");
            return (2, null);
        }

        var resolvedSchedulesDir = AuditAcrCommand.ResolveSchedulesDir(schedulesDir);
        if (resolvedSchedulesDir is null || !Directory.Exists(resolvedSchedulesDir))
        {
            Console.Error.WriteLine($"error: Schedules directory not found ({schedulesDir ?? "test/AEAssist4.Simulation/Schedules"}).");
            return (2, null);
        }

        AcrOptimizeReport report;
        if (normMode == "residual")
        {
            if (string.IsNullOrWhiteSpace(candidatesPath) || !File.Exists(candidatesPath))
            {
                Console.Error.WriteLine($"error: --mode residual requires a valid --candidates <path.json> (got '{candidatesPath ?? "(null)"}').");
                return (2, null);
            }

            var candidateSet = EvalWorkerCommand.LoadResidualSet(candidatesPath);
            if (candidateSet.Rules.Count == 0)
            {
                Console.Error.WriteLine($"error: --candidates '{candidatesPath}' contained no residual rules.");
                return (2, null);
            }

            report = RunRouteA(
                jobKey,
                resolvedAcrDir,
                resolvedSchedulesDir,
                fflogsDir,
                workers,
                rounds,
                candidateSet.Rules,
                emitCsPath,
                settingOverrides,
                sw);
        }
        else
        {
            if (string.IsNullOrWhiteSpace(paramSpecPath) || !File.Exists(paramSpecPath))
            {
                Console.Error.WriteLine($"error: --mode param requires a valid --param-spec <path.json> (got '{paramSpecPath ?? "(null)"}').");
                return (2, null);
            }

            var paramSpecs = LoadParamSpecs(paramSpecPath);
            if (paramSpecs.Count == 0)
            {
                Console.Error.WriteLine($"error: --param-spec '{paramSpecPath}' contained no parameters.");
                return (2, null);
            }

            report = RunRouteB(
                jobKey,
                resolvedAcrDir,
                resolvedSchedulesDir,
                fflogsDir,
                workers,
                rounds,
                population,
                seed,
                paramSpecs,
                settingOverrides,
                sw);
        }

        if (!string.IsNullOrWhiteSpace(jsonPath))
            WriteTextFile(jsonPath, JsonSerializer.Serialize(report, JsonOptions));

        if (!string.IsNullOrWhiteSpace(markdownPath))
            WriteTextFile(markdownPath, RenderMarkdown(report));

        PrintConsoleSummary(report);
        return (0, report);
    }

    private static AcrOptimizeReport RunRouteA(
        string jobKey,
        string acrDir,
        string schedulesDir,
        string? fflogsDir,
        int workers,
        int rounds,
        List<ResidualRuleCandidate> initialCandidates,
        string? emitCsPath,
        IReadOnlyDictionary<string, string>? settingOverrides,
        Stopwatch sw)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae-opt-a-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var baseFastTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "fast", null, null, settingOverrides, Path.Combine(tempDir, "base-fast.json"));
            var baseFullTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "full", null, null, settingOverrides, Path.Combine(tempDir, "base-full.json"));
            var baseGridTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "grid-full", null, null, settingOverrides, Path.Combine(tempDir, "base-grid.json"));
            Task.WaitAll(baseFastTask, baseFullTask, baseGridTask);

            var baseFast = baseFastTask.Result;
            var baseFull = baseFullTask.Result;
            var baseGrid = baseGridTask.Result;

            var incumbentFastRpps = baseFast.MeanRpps;
            var incumbentFull = baseFull;
            var incumbentGrid = baseGrid;

            var pool = DeduplicateCandidates(initialCandidates);

            var accepted = new List<ResidualRuleCandidate>();
            var ledger = new List<OptimizeRoundEntry>();

            for (var round = 1; round <= rounds && pool.Count > 0; round++)
            {
                var roundSw = Stopwatch.StartNew();
                var screenResults = ScreenResidualCandidates(
                    jobKey, acrDir, schedulesDir, fflogsDir, workers, accepted, pool, settingOverrides, tempDir, round);

                var winners = screenResults
                    .Where(r => r.Report.FailedActions == 0
                        && r.Report.GridPassed == r.Report.GridTotal
                        && r.Report.MeanRpps > incumbentFastRpps + 0.01)
                    .OrderByDescending(static r => r.Report.MeanRpps)
                    .Take(3)
                    .ToList();

                if (winners.Count == 0)
                {
                    roundSw.Stop();
                    ledger.Add(new OptimizeRoundEntry(
                        round, "residual-greedy", pool.Count, 0, Accepted: false, AcceptedLabel: null,
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                    break;
                }

                ResidualRuleCandidate? bestAccepted = null;
                EvalWorkerReport? bestAcceptedFull = null;
                EvalWorkerReport? bestAcceptedGrid = null;
                double bestAcceptedFastRpps = incumbentFastRpps;

                foreach (var w in winners)
                {
                    var trialList = new List<ResidualRuleCandidate>(accepted.Count + 1);
                    trialList.AddRange(accepted);
                    trialList.Add(w.Candidate);
                    var trialJson = Path.Combine(tempDir, $"verify-r{round}-{w.Index}.json");
                    File.WriteAllText(trialJson, JsonSerializer.Serialize(new ResidualCandidateSet(trialList), JsonOptions));

                    var fullTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "full", null, trialJson, settingOverrides, Path.Combine(tempDir, $"verify-r{round}-{w.Index}-full.json"));
                    var gridTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "grid-full", null, trialJson, settingOverrides, Path.Combine(tempDir, $"verify-r{round}-{w.Index}-grid.json"));
                    Task.WaitAll(fullTask, gridTask);

                    var fullRes = fullTask.Result;
                    var gridRes = gridTask.Result;

                    var passesGate = fullRes.FailedActions == 0
                        && gridRes.FailedActions == 0
                        && gridRes.GridPassed == gridRes.GridTotal
                        && (gridRes.FflogsTotal == 0 || gridRes.FflogsPassed == gridRes.FflogsTotal)
                        && fullRes.MeanRpps > incumbentFull.MeanRpps + 0.05
                        && fullRes.MeanContribution >= incumbentFull.MeanContribution;

                    if (passesGate && (bestAcceptedFull is null || fullRes.MeanRpps > bestAcceptedFull.MeanRpps))
                    {
                        bestAccepted = w.Candidate;
                        bestAcceptedFull = fullRes;
                        bestAcceptedGrid = gridRes;
                        bestAcceptedFastRpps = w.Report.MeanRpps;
                    }
                }

                roundSw.Stop();
                if (bestAccepted is not null && bestAcceptedFull is not null && bestAcceptedGrid is not null)
                {
                    accepted.Add(bestAccepted);
                    pool.RemoveAll(c => string.Equals(c.RuleId, bestAccepted.RuleId, StringComparison.Ordinal));
                    incumbentFull = bestAcceptedFull;
                    incumbentGrid = bestAcceptedGrid;
                    incumbentFastRpps = bestAcceptedFastRpps;

                    ledger.Add(new OptimizeRoundEntry(
                        round, "residual-greedy", screenResults.Count, winners.Count, Accepted: true,
                        AcceptedLabel: $"{bestAccepted.Lane}:{bestAccepted.ActionKey} ({bestAccepted.RuleId})",
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                }
                else
                {
                    ledger.Add(new OptimizeRoundEntry(
                        round, "residual-greedy", screenResults.Count, winners.Count, Accepted: false,
                        AcceptedLabel: null,
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                    break;
                }
            }

            string? resolvedEmitPath = null;
            if (!string.IsNullOrWhiteSpace(emitCsPath))
            {
                resolvedEmitPath = Path.GetFullPath(emitCsPath);
                WriteTextFile(resolvedEmitPath, EmitResidualCs(jobKey, acrDir, accepted));
            }

            sw.Stop();
            return new AcrOptimizeReport(
                Job: baseFull.Job,
                Mode: "residual",
                BaselineFullRpps: baseFull.MeanRpps,
                FinalFullRpps: incumbentFull.MeanRpps,
                BaselineFullContribution: baseFull.MeanContribution,
                FinalFullContribution: incumbentFull.MeanContribution,
                BaselineGridPassed: baseGrid.GridPassed,
                FinalGridPassed: incumbentGrid.GridPassed,
                GridTotal: incumbentGrid.GridTotal,
                FflogsPassed: incumbentGrid.FflogsPassed,
                FflogsTotal: incumbentGrid.FflogsTotal,
                Rounds: ledger,
                AcceptedResidualRules: accepted,
                WinningParameters: null,
                WinningVector: null,
                EmittedCsPath: resolvedEmitPath,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static AcrOptimizeReport RunRouteB(
        string jobKey,
        string acrDir,
        string schedulesDir,
        string? fflogsDir,
        int workers,
        int rounds,
        int population,
        int seed,
        List<OptParamSpec> paramSpecs,
        IReadOnlyDictionary<string, string>? settingOverrides,
        Stopwatch sw)
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"ae-opt-b-{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempDir);

        try
        {
            var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
            string[] metaNames;
            double[] metaDefaults;
            var metaAsm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(acrDir, desc);
            try
            {
                AcrOptimizationRegistry.TryReadTuningMetadata(metaAsm, desc, out metaNames, out metaDefaults);
            }
            finally
            {
                if (metaAsm is not null)
                    AssemblyLoadContext.GetLoadContext(metaAsm)?.Unload();
            }

            var maxSpecIndex = -1;
            foreach (var spec in paramSpecs)
            {
                if (spec.Index > maxSpecIndex)
                    maxSpecIndex = spec.Index;
            }

            var vectorLength = Math.Max(metaDefaults.Length, maxSpecIndex + 1);
            var currentVector = new double[vectorLength];
            if (metaDefaults.Length > 0)
                Array.Copy(metaDefaults, currentVector, metaDefaults.Length);

            foreach (var spec in paramSpecs)
            {
                if (spec.Index >= 0 && spec.Index < currentVector.Length)
                    currentVector[spec.Index] = Math.Clamp(spec.DefaultValue, spec.Min, spec.Max);
            }

            var baseTuningPath = Path.Combine(tempDir, "base-tuning.json");
            File.WriteAllText(baseTuningPath, JsonSerializer.Serialize(currentVector, JsonOptions));

            var baseFastTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "fast", baseTuningPath, null, settingOverrides, Path.Combine(tempDir, "base-fast.json"));
            var baseFullTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "full", baseTuningPath, null, settingOverrides, Path.Combine(tempDir, "base-full.json"));
            var baseGridTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "grid-full", baseTuningPath, null, settingOverrides, Path.Combine(tempDir, "base-grid.json"));
            Task.WaitAll(baseFastTask, baseFullTask, baseGridTask);

            var baseFast = baseFastTask.Result;
            var baseFull = baseFullTask.Result;
            var baseGrid = baseGridTask.Result;

            var incumbentFastRpps = baseFast.MeanRpps;
            var incumbentFull = baseFull;
            var incumbentGrid = baseGrid;

            var steps = new double[paramSpecs.Count];
            for (var i = 0; i < paramSpecs.Count; i++)
                steps[i] = paramSpecs[i].Step;

            var rng = new Random(seed);
            var ledger = new List<OptimizeRoundEntry>();

            for (var round = 1; round <= rounds; round++)
            {
                var roundSw = Stopwatch.StartNew();
                var isCoordRound = (round % 2) == 1;
                var strategyName = isCoordRound ? "coordinate-pattern" : "evolution-1plusLambda";
                var candidates = new List<(string Label, double[] Vector)>();

                if (isCoordRound)
                {
                    for (var p = 0; p < paramSpecs.Count; p++)
                    {
                        var spec = paramSpecs[p];
                        if (spec.Index < 0 || spec.Index >= currentVector.Length)
                            continue;
                        var step = steps[p];
                        foreach (var sign in new[] { -1.0, 1.0 })
                        {
                            var nextVal = Math.Clamp(Math.Round(currentVector[spec.Index] + sign * step, 4), spec.Min, spec.Max);
                            if (Math.Abs(nextVal - currentVector[spec.Index]) < 1e-6)
                                continue;
                            var vec = (double[])currentVector.Clone();
                            vec[spec.Index] = nextVal;
                            candidates.Add(($"{spec.Name}={nextVal:G}", vec));
                        }
                    }
                }
                else
                {
                    for (var k = 0; k < population; k++)
                    {
                        var vec = (double[])currentVector.Clone();
                        var changed = 0;
                        var sbLabel = new StringBuilder();
                        for (var p = 0; p < paramSpecs.Count; p++)
                        {
                            var spec = paramSpecs[p];
                            if (spec.Index < 0 || spec.Index >= vec.Length)
                                continue;
                            if (rng.NextDouble() > 0.35)
                                continue;
                            var mult = rng.Next(-2, 3);
                            if (mult == 0)
                                mult = rng.Next(0, 2) == 0 ? -1 : 1;
                            var nextVal = Math.Clamp(Math.Round(vec[spec.Index] + mult * steps[p], 4), spec.Min, spec.Max);
                            if (Math.Abs(nextVal - vec[spec.Index]) >= 1e-6)
                            {
                                vec[spec.Index] = nextVal;
                                if (changed++ < 3)
                                {
                                    if (sbLabel.Length > 0) sbLabel.Append(',');
                                    sbLabel.Append(CultureInfo.InvariantCulture, $"{spec.Name}={nextVal:G}");
                                }
                            }
                        }

                        if (changed > 0)
                            candidates.Add((sbLabel.ToString(), vec));
                    }
                }

                if (candidates.Count == 0)
                    break;

                var fastResults = ScreenParamCandidates(
                    jobKey, acrDir, schedulesDir, fflogsDir, workers, candidates, settingOverrides, tempDir, round);

                var winners = fastResults
                    .Where(r => r.Report.FailedActions == 0
                        && r.Report.GridPassed == r.Report.GridTotal
                        && r.Report.MeanRpps > incumbentFastRpps + 0.01)
                    .OrderByDescending(static r => r.Report.MeanRpps)
                    .Take(3)
                    .ToList();

                if (winners.Count == 0)
                {
                    if (isCoordRound)
                    {
                        for (var i = 0; i < steps.Length; i++)
                            steps[i] *= 0.6;
                    }

                    roundSw.Stop();
                    ledger.Add(new OptimizeRoundEntry(
                        round, strategyName, candidates.Count, 0, Accepted: false, AcceptedLabel: null,
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                    continue;
                }

                (string Label, double[] Vector, EvalWorkerReport Full, EvalWorkerReport Grid, double FastRpps)? bestVerified = null;
                foreach (var w in winners)
                {
                    var verifyTuningPath = Path.Combine(tempDir, $"verify-b-r{round}-{w.Index}.json");
                    File.WriteAllText(verifyTuningPath, JsonSerializer.Serialize(w.Vector, JsonOptions));

                    var fullTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "full", verifyTuningPath, null, settingOverrides, Path.Combine(tempDir, $"verify-b-r{round}-{w.Index}-full.json"));
                    var gridTask = RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "grid-full", verifyTuningPath, null, settingOverrides, Path.Combine(tempDir, $"verify-b-r{round}-{w.Index}-grid.json"));
                    Task.WaitAll(fullTask, gridTask);

                    var fullRes = fullTask.Result;
                    var gridRes = gridTask.Result;
                    var passesGate = fullRes.FailedActions == 0
                        && gridRes.FailedActions == 0
                        && gridRes.GridPassed == gridRes.GridTotal
                        && (gridRes.FflogsTotal == 0 || gridRes.FflogsPassed == gridRes.FflogsTotal)
                        && fullRes.MeanRpps > incumbentFull.MeanRpps + 0.02
                        && fullRes.MeanContribution >= incumbentFull.MeanContribution;

                    if (passesGate && (bestVerified is null || fullRes.MeanRpps > bestVerified.Value.Full.MeanRpps))
                        bestVerified = (w.Label, w.Vector, fullRes, gridRes, w.Report.MeanRpps);
                }

                roundSw.Stop();
                if (bestVerified is { } acceptedWinner)
                {
                    currentVector = acceptedWinner.Vector;
                    incumbentFull = acceptedWinner.Full;
                    incumbentGrid = acceptedWinner.Grid;
                    incumbentFastRpps = acceptedWinner.FastRpps;

                    ledger.Add(new OptimizeRoundEntry(
                        round, strategyName, candidates.Count, winners.Count, Accepted: true,
                        AcceptedLabel: acceptedWinner.Label,
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                }
                else
                {
                    if (isCoordRound)
                    {
                        for (var i = 0; i < steps.Length; i++)
                            steps[i] *= 0.6;
                    }

                    ledger.Add(new OptimizeRoundEntry(
                        round, strategyName, candidates.Count, winners.Count, Accepted: false,
                        AcceptedLabel: null,
                        incumbentFastRpps, incumbentFull.MeanRpps, incumbentFull.MeanContribution,
                        incumbentGrid.GridPassed, incumbentGrid.GridTotal, roundSw.ElapsedMilliseconds));
                }
            }

            var winningDict = new Dictionary<string, double>(StringComparer.Ordinal);
            for (var i = 0; i < metaNames.Length && i < currentVector.Length; i++)
                winningDict[metaNames[i]] = currentVector[i];
            foreach (var spec in paramSpecs)
            {
                if (spec.Index >= 0 && spec.Index < currentVector.Length && !string.IsNullOrWhiteSpace(spec.Name))
                    winningDict.TryAdd(spec.Name, currentVector[spec.Index]);
            }

            sw.Stop();
            return new AcrOptimizeReport(
                Job: baseFull.Job,
                Mode: "param",
                BaselineFullRpps: baseFull.MeanRpps,
                FinalFullRpps: incumbentFull.MeanRpps,
                BaselineFullContribution: baseFull.MeanContribution,
                FinalFullContribution: incumbentFull.MeanContribution,
                BaselineGridPassed: baseGrid.GridPassed,
                FinalGridPassed: incumbentGrid.GridPassed,
                GridTotal: incumbentGrid.GridTotal,
                FflogsPassed: incumbentGrid.FflogsPassed,
                FflogsTotal: incumbentGrid.FflogsTotal,
                Rounds: ledger,
                AcceptedResidualRules: null,
                WinningParameters: winningDict,
                WinningVector: currentVector,
                EmittedCsPath: null,
                ElapsedMs: sw.ElapsedMilliseconds);
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }

    private static List<(int Index, ResidualRuleCandidate Candidate, EvalWorkerReport Report)> ScreenResidualCandidates(
        string jobKey,
        string acrDir,
        string schedulesDir,
        string? fflogsDir,
        int workers,
        List<ResidualRuleCandidate> accepted,
        List<ResidualRuleCandidate> pool,
        IReadOnlyDictionary<string, string>? settingOverrides,
        string tempDir,
        int round)
    {
        using var sem = new SemaphoreSlim(workers);
        var tasks = new Task<(int Index, ResidualRuleCandidate Candidate, EvalWorkerReport Report)>[pool.Count];

        for (var i = 0; i < pool.Count; i++)
        {
            var idx = i;
            var cand = pool[i];
            tasks[i] = Task.Run(async () =>
            {
                await sem.WaitAsync().ConfigureAwait(false);
                try
                {
                    var trialList = new List<ResidualRuleCandidate>(accepted.Count + 1);
                    trialList.AddRange(accepted);
                    trialList.Add(cand);
                    var resPath = Path.Combine(tempDir, $"screen-a-r{round}-c{idx}.json");
                    var outPath = Path.Combine(tempDir, $"screen-a-r{round}-c{idx}-out.json");
                    await File.WriteAllTextAsync(resPath, JsonSerializer.Serialize(new ResidualCandidateSet(trialList), JsonOptions)).ConfigureAwait(false);
                    var rep = await RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "fast", null, resPath, settingOverrides, outPath).ConfigureAwait(false);
                    return (idx, cand, rep);
                }
                finally
                {
                    sem.Release();
                }
            });
        }

        Task.WaitAll(tasks);
        return tasks.Select(static t => t.Result).ToList();
    }

    private static List<(int Index, string Label, double[] Vector, EvalWorkerReport Report)> ScreenParamCandidates(
        string jobKey,
        string acrDir,
        string schedulesDir,
        string? fflogsDir,
        int workers,
        List<(string Label, double[] Vector)> candidates,
        IReadOnlyDictionary<string, string>? settingOverrides,
        string tempDir,
        int round)
    {
        using var sem = new SemaphoreSlim(workers);
        var tasks = new Task<(int Index, string Label, double[] Vector, EvalWorkerReport Report)>[candidates.Count];

        for (var i = 0; i < candidates.Count; i++)
        {
            var idx = i;
            var (label, vec) = candidates[i];
            tasks[i] = Task.Run(async () =>
            {
                await sem.WaitAsync().ConfigureAwait(false);
                try
                {
                    var tunePath = Path.Combine(tempDir, $"screen-b-r{round}-c{idx}.json");
                    var outPath = Path.Combine(tempDir, $"screen-b-r{round}-c{idx}-out.json");
                    await File.WriteAllTextAsync(tunePath, JsonSerializer.Serialize(vec, JsonOptions)).ConfigureAwait(false);
                    var rep = await RunWorkerAsync(jobKey, acrDir, schedulesDir, fflogsDir, "fast", tunePath, null, settingOverrides, outPath).ConfigureAwait(false);
                    return (idx, label, vec, rep);
                }
                finally
                {
                    sem.Release();
                }
            });
        }

        Task.WaitAll(tasks);
        return tasks.Select(static t => t.Result).ToList();
    }

    private static async Task<EvalWorkerReport> RunWorkerAsync(
        string jobKey,
        string acrDir,
        string schedulesDir,
        string? fflogsDir,
        string suite,
        string? tuningJsonPath,
        string? residualJsonPath,
        IReadOnlyDictionary<string, string>? settingOverrides,
        string outPath)
    {
        var args = new List<string>
        {
            "eval-worker",
            "--job", jobKey,
            "--acr-dir", acrDir,
            "--schedules-dir", schedulesDir,
            "--suite", suite,
            "--out", outPath,
        };
        if (!string.IsNullOrWhiteSpace(fflogsDir))
        {
            args.Add("--fflogs-dir");
            args.Add(fflogsDir);
        }
        if (!string.IsNullOrWhiteSpace(tuningJsonPath))
        {
            args.Add("--tuning-json");
            args.Add(tuningJsonPath);
        }
        if (!string.IsNullOrWhiteSpace(residualJsonPath))
        {
            args.Add("--residual-json");
            args.Add(residualJsonPath);
        }
        if (settingOverrides is not null)
        {
            foreach (var kv in settingOverrides)
            {
                args.Add("--setting");
                args.Add($"{kv.Key}={kv.Value}");
            }
        }

        var (exitCode, _, stderr) = await EvalWorkerCommand.RunChildValidatorAsync(args).ConfigureAwait(false);
        if ((exitCode != 0 && exitCode != 1) || !File.Exists(outPath))
            throw new InvalidOperationException($"eval-worker failed (suite={suite}, exit={exitCode}): {stderr}");

        var json = await File.ReadAllTextAsync(outPath).ConfigureAwait(false);
        return JsonSerializer.Deserialize<EvalWorkerReport>(json, JsonOptions)
            ?? throw new InvalidOperationException($"Failed to deserialize eval-worker output '{outPath}'.");
    }

    private static List<ResidualRuleCandidate> DeduplicateCandidates(List<ResidualRuleCandidate> list)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ResidualRuleCandidate>(list.Count);
        foreach (var item in list)
        {
            var sig = $"{item.Lane}|{item.ActionKey}|" + string.Join("&", item.Predicates.Select(static p => $"{p.FeatureIndex}:{p.FeatureName}:{p.Op}:{p.Threshold:G}"));
            if (seen.Add(sig))
                result.Add(item);
        }
        return result;
    }

    /// <summary>按职业描述符与已采纳残差规则集合生成零分配 C# <c>&lt;Job&gt;ResidualRules</c> 源码。</summary>
    public static string EmitResidualCs(
        string jobKey,
        string? explicitAcrDir,
        IReadOnlyList<ResidualRuleCandidate> accepted)
    {
        var desc = AcrOptimizationRegistry.ResolveDescriptor(jobKey);
        string[] gcdFeatures;
        string[] ogcdFeatures;
        Func<string, string, int> resolveCode;

        var asm = AcrOptimizationRegistry.TryLoadJobPackageAssembly(explicitAcrDir, desc);
        try
        {
            (gcdFeatures, ogcdFeatures, resolveCode) = AcrOptimizationRegistry.ResolveResidualMetadata(asm, desc);
        }
        finally
        {
            if (asm is not null)
                AssemblyLoadContext.GetLoadContext(asm)?.Unload();
        }

        return EmitResidualCsWithMetadata(desc, gcdFeatures, ogcdFeatures, resolveCode, accepted);
    }

    /// <summary>使用显式传入的特征名表与动作编码器生成零分配 <c>&lt;Job&gt;ResidualRules</c> 源码。</summary>
    public static string EmitResidualCsWithMetadata(
        OptimizationJobDescriptor desc,
        string[] gcdFeatures,
        string[] ogcdFeatures,
        Func<string, string, int> resolveCode,
        IReadOnlyList<ResidualRuleCandidate> accepted)
    {

        var gcdRules = new List<ResidualRuleCandidate>();
        var ogcdRules = new List<ResidualRuleCandidate>();
        var suppressRules = new List<ResidualRuleCandidate>();

        foreach (var r in accepted)
        {
            if (string.Equals(r.Lane, "suppress-ogcd", StringComparison.OrdinalIgnoreCase)
                || string.Equals(r.Lane, "suppress", StringComparison.OrdinalIgnoreCase))
                suppressRules.Add(r);
            else if (string.Equals(r.Lane, "ogcd", StringComparison.OrdinalIgnoreCase))
                ogcdRules.Add(r);
            else
                gcdRules.Add(r);
        }

        var overrideClass = $"{desc.ClassPrefix}ResidualOverride";
        var sb = new StringBuilder(8 * 1024);
        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine("using System;");
        sb.AppendLine("using AEAssist4.ACR.Common;");
        sb.AppendLine("using AEAssist4.CombatRoutine.Contracts;");
        sb.AppendLine();
        sb.AppendLine($"namespace {desc.Namespace};");
        sb.AppendLine();
        sb.AppendLine($"/// <summary>Layer 4 residual-boosted zero-allocation priority rule table for {desc.ClassPrefix}.</summary>");
        sb.AppendLine($"internal static class {desc.ClassPrefix}ResidualRules");
        sb.AppendLine("{");

        sb.AppendLine($"    public static readonly PriorityRule<{desc.GcdContextType}>[] GcdRules =");
        sb.AppendLine("    [");
        for (var i = 0; i < gcdRules.Count; i++)
            sb.AppendLine(CultureInfo.InvariantCulture, $"        new(\"{gcdRules[i].RuleId}\", RuleGcd{i + 1:D2}),");
        sb.AppendLine("    ];");
        sb.AppendLine();

        sb.AppendLine($"    public static readonly PriorityRule<{desc.OgcdContextType}>[] OgcdRules =");
        sb.AppendLine("    [");
        for (var i = 0; i < ogcdRules.Count; i++)
            sb.AppendLine(CultureInfo.InvariantCulture, $"        new(\"{ogcdRules[i].RuleId}\", RuleOgcd{i + 1:D2}),");
        sb.AppendLine("    ];");
        sb.AppendLine();

        sb.AppendLine($"    public static bool HasSuppressedOgcdRules => {(suppressRules.Count > 0 ? "true" : "false")};");
        sb.AppendLine();
        sb.AppendLine($"    public static ulong GetSuppressedOgcdMask(in {desc.OgcdContextType} ctx)");
        sb.AppendLine("    {");
        if (suppressRules.Count == 0)
        {
            sb.AppendLine("        return 0UL;");
        }
        else
        {
            sb.AppendLine("        ulong mask = 0UL;");
            foreach (var sr in suppressRules)
            {
                var code = resolveCode(sr.Lane, sr.ActionKey);
                var bit = -code - 1;
                if (bit is < 0 or >= 64)
                    throw new ArgumentOutOfRangeException(nameof(accepted), $"Suppressed oGCD action code {code} ('{sr.ActionKey}') produced out-of-range bit {bit}.");
                sb.Append("        if (");
                AppendPredicatesExpr(sb, desc, sr.Predicates, isOgcd: true, ogcdFeatures);
                sb.AppendLine(")");
                sb.AppendLine(CultureInfo.InvariantCulture, $"            mask |= 1UL << {bit};");
            }
            sb.AppendLine("        return mask;");
        }
        sb.AppendLine("    }");

        for (var i = 0; i < gcdRules.Count; i++)
        {
            var r = gcdRules[i];
            var code = resolveCode(r.Lane, r.ActionKey);
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"    private static ResolverResult RuleGcd{i + 1:D2}(in {desc.GcdContextType} ctx)");
            sb.AppendLine("    {");
            if (r.Predicates.Count > 0)
            {
                sb.Append("        if (!(");
                AppendPredicatesExpr(sb, desc, r.Predicates, isOgcd: false, gcdFeatures);
                sb.AppendLine("))");
                sb.AppendLine("            return ResolverResult.NoDecision;");
            }
            sb.AppendLine(CultureInfo.InvariantCulture, $"        return {overrideClass}.TryDispatchGcdByCode(in ctx, {code}, out var res) ? res : ResolverResult.NoDecision;");
            sb.AppendLine("    }");
        }

        for (var i = 0; i < ogcdRules.Count; i++)
        {
            var r = ogcdRules[i];
            var code = resolveCode(r.Lane, r.ActionKey);
            sb.AppendLine();
            sb.AppendLine(CultureInfo.InvariantCulture, $"    private static ResolverResult RuleOgcd{i + 1:D2}(in {desc.OgcdContextType} ctx)");
            sb.AppendLine("    {");
            if (r.Predicates.Count > 0)
            {
                sb.Append("        if (!(");
                AppendPredicatesExpr(sb, desc, r.Predicates, isOgcd: true, ogcdFeatures);
                sb.AppendLine("))");
                sb.AppendLine("            return ResolverResult.NoDecision;");
            }
            sb.AppendLine(CultureInfo.InvariantCulture, $"        return {overrideClass}.TryDispatchOgcdByCode(in ctx, {code}, out var res) ? res : ResolverResult.NoDecision;");
            sb.AppendLine("    }");
        }

        sb.AppendLine("}");
        return sb.ToString();
    }

    private static void AppendPredicatesExpr(
        StringBuilder sb,
        OptimizationJobDescriptor desc,
        List<ResidualPredicateSpec> preds,
        bool isOgcd,
        string[] featureTable)
    {
        var method = isOgcd
            ? $"{desc.ClassPrefix}ResidualOverride.EvaluateOgcdFeature"
            : $"{desc.ClassPrefix}ResidualOverride.EvaluateGcdFeature";
        for (var i = 0; i < preds.Count; i++)
        {
            if (i > 0)
                sb.Append(" && ");
            var p = preds[i];
            var featIdx = p.FeatureIndex >= 0
                ? p.FeatureIndex
                : Array.FindIndex(featureTable, f => string.Equals(f, p.FeatureName, StringComparison.OrdinalIgnoreCase));
            if (featIdx < 0)
                throw new ArgumentException($"Unknown {desc.Key.ToUpperInvariant()} {(isOgcd ? "oGCD" : "GCD")} feature '{p.FeatureName}'.");
            var op = string.Equals(p.Op.Trim(), ">", StringComparison.Ordinal) || string.Equals(p.Op.Trim(), "1", StringComparison.Ordinal) ? ">" : "<=";
            sb.Append(CultureInfo.InvariantCulture, $"{method}(in ctx, {featIdx}) {op} {p.Threshold:0.####}f");
        }
    }

    private static List<OptParamSpec> LoadParamSpecs(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (doc.RootElement.ValueKind == JsonValueKind.Array)
            return JsonSerializer.Deserialize<List<OptParamSpec>>(json, JsonOptions) ?? [];

        if (doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty("parameters", out var arr))
            return JsonSerializer.Deserialize<List<OptParamSpec>>(arr.GetRawText(), JsonOptions) ?? [];

        throw new FormatException($"Invalid --param-spec JSON format in '{path}'.");
    }

    private static void WriteTextFile(string path, string content)
    {
        var full = Path.GetFullPath(path);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);
        File.WriteAllText(full, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
    }

    private static string RenderMarkdown(AcrOptimizeReport report)
    {
        var sb = new StringBuilder();
        sb.AppendLine(CultureInfo.InvariantCulture, $"# ACR Optimize Report (`{report.Job}` / `{report.Mode}`)");
        sb.AppendLine();
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Baseline Full rPPS: `{report.BaselineFullRpps:F2}` (contrib `{report.BaselineFullContribution:F1}`)");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Final Full rPPS: `{report.FinalFullRpps:F2}` (contrib `{report.FinalFullContribution:F1}`, delta `{report.FinalFullRpps - report.BaselineFullRpps:+0.00;-0.00;0.00}`)");
        sb.AppendLine(CultureInfo.InvariantCulture, $"- Grid: `{report.FinalGridPassed}/{report.GridTotal}` | FFLogs: `{report.FflogsPassed}/{report.FflogsTotal}` | Elapsed: `{report.ElapsedMs}ms`");
        sb.AppendLine();
        sb.AppendLine("| Round | Strategy | Screened | Verified | Accepted | Candidate | Fast rPPS | Full rPPS | Full Contrib | Grid | Elapsed |");
        sb.AppendLine("|---:|---|---:|---:|:---:|---|---:|---:|---:|---|---:|");
        foreach (var r in report.Rounds)
        {
            sb.AppendLine(CultureInfo.InvariantCulture,
                $"| {r.Round} | {r.Strategy} | {r.ScreenedCount} | {r.VerifiedCount} | {(r.Accepted ? "YES" : "-")} | {r.AcceptedLabel ?? "-"} | {r.FastMeanRpps:F2} | {r.FullMeanRpps:F2} | {r.FullMeanContribution:F1} | {r.GridPassed}/{r.GridTotal} | {r.ElapsedMs}ms |");
        }
        return sb.ToString();
    }

    private static void PrintConsoleSummary(AcrOptimizeReport report)
    {
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"OPTIMIZE-ACR [{report.Job}:{report.Mode}] base={report.BaselineFullRpps:F2} -> final={report.FinalFullRpps:F2} " +
            $"(delta={report.FinalFullRpps - report.BaselineFullRpps:+0.00;-0.00;0.00}) " +
            $"grid={report.FinalGridPassed}/{report.GridTotal} fflogs={report.FflogsPassed}/{report.FflogsTotal} elapsed={report.ElapsedMs}ms"));
    }
}
