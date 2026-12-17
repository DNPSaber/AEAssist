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
/// 按 <c>fast</c> / <c>full</c> / <c>grid-full</c> 套件复用 <see cref="EvalAcrCommand"/> 与 <see cref="AuditAcrCommand"/> 输出统一 JSON 指标。
/// </summary>
public static class EvalWorkerCommand
{
    internal static readonly string[] BlmTuningParameterNames =
    [
        "CycleBaselinePotencyPerGcd",
        "FirestarterTransitionBonus",
        "WindowSafetyMarginMs",
        "InstantFinisherWindowSlackMs",
        "HoldPolyForImminentBurstGcds",
        "PolyOvercapWindowGcds",
        "AmpSoonWindowGcds",
        "PolyDowntimeDumpMaxMs",
        "ThunderRefreshGcdMult",
        "ThunderMinSurviveSingleMs",
        "DeferThunderForFlareStarGcds",
        "MoveThunderMaxRemainingMs",
        "LeyLinesCapGuardMs",
        "LeyLinesMinUsefulFireGcds",
        "LeyLinesSpareChargeSlackMs",
        "LeyLinesEndFightDumpMs",
        "TripleCapGuardGcds",
        "PotionExpectedInMaxMs",
    ];

    /// <summary>武僧 GCD 残差特征名表（51 项，与 <c>MonkResidualOverride.EvaluateGcdFeature</c> 索引 0..50 一一对应）。</summary>
    internal static readonly string[] MonkGcdFeatureNames =
    [
        "level",                      // 0
        "hits",                       // 1
        "within_melee",               // 2
        "melee_reachable",            // 3
        "pb_stacks",                  // 4
        "beast_chakra_count",         // 5
        "beast_all_same",             // 6
        "beast_all_distinct",         // 7
        "beast_has_opo",              // 8
        "beast_has_raptor",           // 9
        "beast_has_coeurl",           // 10
        "lunar_nadi",                 // 11
        "solar_nadi",                 // 12
        "blitz_rem_gcds",             // 13
        "has_formless",               // 14
        "in_opo_form",                // 15
        "in_raptor_form",             // 16
        "in_coeurl_form",             // 17
        "opo_fury",                   // 18
        "raptor_fury",                // 19
        "coeurl_fury",                // 20
        "chakra",                     // 21
        "fires_reply_gcds",           // 22
        "winds_reply_gcds",           // 23
        "rof_active",                 // 24
        "rof_rem_gcds",               // 25
        "rof_cd_gcds",                // 26
        "bh_active",                  // 27
        "hold_winds_for_rof",         // 28
        "fight_rem_gcds",             // 29
        "downtime_in_gcds",           // 30
        "burst_observed",             // 31
        "burst_active",               // 32
        "since_last_burst_gcds",      // 33
        "until_next_burst_gcds",      // 34
        "fires_reply_ready",          // 35
        "winds_reply_ready",          // 36
        "sss_ready",                  // 37
        "prefer_double_lunar",        // 38
        "need_solar_nadi",            // 39
        "pb_target_solar",            // 40
        "pb_missing_opo",             // 41
        "pb_missing_raptor",          // 42
        "pb_missing_coeurl",          // 43
        "need_opo_fury",              // 44
        "need_raptor_fury",           // 45
        "need_coeurl_fury",           // 46
        "reply_urgent",               // 47
        "in_burst_window",            // 48
        "near_fight_end_or_dt",       // 49
        "micro_rollout_pb_next_form", // 50
    ];

    /// <summary>武僧 oGCD 残差特征名表（42 项，与 <c>MonkResidualOverride.EvaluateOgcdFeature</c> 索引 0..41 一一对应）。</summary>
    internal static readonly string[] MonkOgcdFeatureNames =
    [
        "level",                      // 0
        "has_uptime",                 // 1
        "within_melee",               // 2
        "chakra",                     // 3
        "chakra_line_hits",           // 4
        "beast_chakra_count",         // 5
        "pb_stacks",                  // 6
        "pb_charges",                 // 7
        "pb_next_charge_gcds",        // 8
        "pb_ready",                   // 9
        "has_formless",               // 10
        "rof_active",                 // 11
        "rof_rem_gcds",               // 12
        "rof_cd_gcds",                // 13
        "rof_ready",                  // 14
        "bh_active",                  // 15
        "bh_cd_gcds",                 // 16
        "bh_ready",                   // 17
        "potion_ready",               // 18
        "gcd_rem_gcds",               // 19
        "can_complete_blitz_in_rof",  // 20
        "can_hold_pb_for_rof",        // 21
        "pb_pre_burst_window",        // 22
        "opo_fury",                   // 23
        "yield_chakra_for_burst",     // 24
        "wait_row_for_rof",           // 25
        "fight_rem_gcds",             // 26
        "downtime_in_gcds",           // 27
        "burst_observed",             // 28
        "burst_active",               // 29
        "since_last_burst_gcds",      // 30
        "until_next_burst_gcds",      // 31
        "allow_burst_window",         // 32
        "opener_settled",             // 33
        "wait_for_brotherhood",       // 34
        "wait_for_expected_support",  // 35
        "in_burst_window",            // 36
        "pb_charge_capping_soon",     // 37
        "pb_optimal_window",          // 38
        "chakra_spend_now",           // 39
        "row_good_window",            // 40
        "near_fight_end_or_dt",       // 41
    ];

    internal static readonly double[] BlmTuningDefaults =
    [
        515.0,
        200.0,
        150.0,
        250.0,
        0.0,
        2.5,
        2.0,
        15_000.0,
        1.15,
        21_000.0,
        2.0,
        12_000.0,
        15_000.0,
        4.0,
        5_000.0,
        25_000.0,
        3.0,
        2_500.0,
    ];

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
        if (normalizedSuite is not ("fast" or "full" or "grid-full"))
        {
            Console.Error.WriteLine($"error: invalid --suite '{suite}'; expected 'fast', 'full', or 'grid-full'.");
            return (2, null);
        }

        double[]? blmValues = null;
        if (!string.IsNullOrWhiteSpace(tuningJsonPath))
            blmValues = LoadTuningValues(tuningJsonPath);

        ResidualCandidateSet? mnkResidual = null;
        if (!string.IsNullOrWhiteSpace(residualJsonPath))
            mnkResidual = LoadResidualSet(residualJsonPath);

        var preEnableHook = BuildPreEnableHook(jobKey, blmValues, mnkResidual);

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

        var normalizedJob = jobKey.Trim().ToLowerInvariant();
        return loaded =>
        {
            var asm = ResolveAcrPackageAssembly(loaded);
            if (blmTuningValues is not null && normalizedJob is "blm" or "blackmage" or "black-mage")
            {
                var tuningType = asm.GetType("AEAssist.ACR.BlackMageAI.BlackMageTuning", throwOnError: true)!;
                var setMethod = tuningType.GetMethod("SetValues", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
                setMethod.Invoke(null, [blmTuningValues]);
            }

            if (mnkResidualSet is not null && normalizedJob is "mnk" or "monk")
            {
                var (codes, predCounts, featIdx, ops, thresholds) = PackResidualRules(mnkResidualSet.Rules);
                var overrideType = asm.GetType("AEAssist.ACR.MonkAI.MonkResidualOverride", throwOnError: true)!;
                var setMethod = overrideType.GetMethod("SetCandidateRules", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)!;
                setMethod.Invoke(null, [codes, predCounts, featIdx, ops, thresholds]);
            }
        };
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
        IReadOnlyList<ResidualRuleCandidate> rules)
    {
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
            codes[i] = ResolveLaneAndActionCode(rule.Lane, rule.ActionKey);
            predCounts[i] = rule.Predicates.Count;
            var isOgcdLane = !string.Equals(rule.Lane, "gcd", StringComparison.OrdinalIgnoreCase);

            for (var p = 0; p < rule.Predicates.Count; p++)
            {
                var pred = rule.Predicates[p];
                featIdx[pOffset] = ResolveFeatureIndex(isOgcdLane, pred.FeatureIndex, pred.FeatureName);
                ops[pOffset] = string.Equals(pred.Op.Trim(), ">", StringComparison.Ordinal) || string.Equals(pred.Op.Trim(), "1", StringComparison.Ordinal) ? 1 : 0;
                thresholds[pOffset] = pred.Threshold;
                pOffset++;
            }
        }

        return (codes, predCounts, featIdx, ops, thresholds);
    }

    internal static int ResolveLaneAndActionCode(string lane, string actionKey)
    {
        var normLane = lane.Trim().ToLowerInvariant();
        var normKey = actionKey.Trim().ToLowerInvariant();

        if (normLane is "suppress-ogcd" or "suppress")
        {
            return normKey switch
            {
                "brotherhood" => -1,
                "riddle-of-fire" => -2,
                "potion" => -3,
                "steel-peak" or "chakra-spender" => -4,
                "riddle-of-wind" => -5,
                "perfect-balance" => -6,
                _ => throw new ArgumentException($"Unsupported suppress-ogcd action key '{actionKey}'."),
            };
        }

        if (normLane == "ogcd")
        {
            return normKey switch
            {
                "brotherhood" => 101,
                "riddle-of-fire" => 102,
                "potion" => 103,
                "steel-peak" => 104,
                "howling-fist" => 105,
                "riddle-of-wind" => 106,
                "perfect-balance" => 107,
                _ => throw new ArgumentException($"Unsupported MNK oGCD residual action key '{actionKey}'."),
            };
        }

        return normKey switch
        {
            "bootshine" => 1,
            "dragon-kick" => 2,
            "true-strike" => 3,
            "twin-snakes" => 4,
            "snap-punch" => 5,
            "demolish" => 6,
            "arm-of-the-destroyer" => 7,
            "four-point-fury" => 8,
            "rockbreaker" => 9,
            "fires-reply" => 10,
            "winds-reply" => 11,
            "six-sided-star" => 12,
            "phantom-rush" or "tornado-kick" => 13,
            "elixir-burst" or "elixir-field" => 14,
            "rising-phoenix" or "flint-strike" => 15,
            "celestial-revolution" => 16,
            "form-shift" => 17,
            "steeled-meditation" => 18,
            _ => throw new ArgumentException($"Unsupported MNK GCD residual action key '{actionKey}'."),
        };
    }

    private static int ResolveFeatureIndex(bool isOgcd, int explicitIndex, string featureName)
    {
        if (explicitIndex >= 0)
            return explicitIndex;

        var table = isOgcd ? MonkOgcdFeatureNames : MonkGcdFeatureNames;
        for (var i = 0; i < table.Length; i++)
        {
            if (string.Equals(table[i], featureName, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        throw new ArgumentException($"Unknown MNK {(isOgcd ? "oGCD" : "GCD")} feature '{featureName}'.");
    }

    internal static double[] LoadTuningValues(string path)
    {
        var json = File.ReadAllText(path);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        var root = doc.RootElement;
        var result = (double[])BlmTuningDefaults.Clone();

        if (root.ValueKind == JsonValueKind.Array)
        {
            var idx = 0;
            foreach (var item in root.EnumerateArray())
            {
                if (idx >= result.Length)
                    break;
                result[idx++] = item.GetDouble();
            }
            return result;
        }

        if (root.ValueKind == JsonValueKind.Object)
        {
            if (root.TryGetProperty("values", out var valsEl) && valsEl.ValueKind == JsonValueKind.Array)
            {
                var idx = 0;
                foreach (var item in valsEl.EnumerateArray())
                {
                    if (idx >= result.Length)
                        break;
                    result[idx++] = item.GetDouble();
                }
                return result;
            }

            foreach (var prop in root.EnumerateObject())
            {
                for (var i = 0; i < BlmTuningParameterNames.Length; i++)
                {
                    if (string.Equals(BlmTuningParameterNames[i], prop.Name, StringComparison.OrdinalIgnoreCase))
                    {
                        result[i] = prop.Value.GetDouble();
                        break;
                    }
                }
            }
            return result;
        }

        throw new FormatException($"Invalid tuning JSON format in '{path}'.");
    }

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
