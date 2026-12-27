using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using AEAssist4.Mechanics;
using AEAssist4.CombatRoutine.Tests;
using static AEAssist4.CombatRoutine.Tests.SchedulerScaffold;
using ContractErrorCode = AEAssist4.CombatRoutine.Contracts.ErrorCode;
using ResolvedActionTarget = AEAssist4.Framework.MemApi.ResolvedActionTarget;

namespace AEAssist4.CombatRoutine.Benchmarks;

// B14 协作新增热路径交错耗时基准（design §8.2）：
// 同机 Release 下按轮交错运行 A/A（两份旧行为基线）与 B（只打开一个新能力），预热 1 万 / 测量 10 万更新；
// 逐帧计时，分别统计常态帧与重算帧的 P99 / 最大值，另记录同步回退率与排队年龄；取 5 轮 P99 中位数，
// 初始门槛为基线 A 的 110%，A/A 自身超出 110% 则判定环境不合格（不放宽）。结果写
// artifacts/collaboration/b14-performance.json（原始轮次 + 中位数 + 分配/GC + 门槛结论）。
public static class CollaborationPerfBenchmark
{
    private const ulong EnemyId = 8;
    private const long FrameStepMs = 16;
    private const int DefaultRounds = 5;
    private const int DefaultWarmup = 10_000;
    private const int DefaultMeasure = 100_000;
    private const double Threshold = 1.10;
    private const string DefaultOutput = "artifacts/collaboration/b14-performance.json";
    public static int Run(string[] args)
    {
        if (args.Contains("--b14-probe", StringComparer.Ordinal))
        {
            Probe();
            return 0;
        }
        Options options;
        try
        {
            options = ParseOptions(args);
        }
        catch (Exception exception) when (exception is ArgumentException or IOException)
        {
            Console.Error.WriteLine("error: " + exception.Message);
            return 2;
        }

        try
        {
            var report = Execute(options);
            var directory = Path.GetDirectoryName(Path.GetFullPath(options.Output));
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);
            File.WriteAllText(options.Output, JsonSerializer.Serialize(report, ReportJsonOptions));
            PrintSummary(report, options.Output);
            if (!report.EnvironmentQualified)
                return 3;
            return report.GatePassed ? 0 : 1;
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"error: {exception.GetType().Name}: {exception.Message}");
            return 2;
        }
    }

    private static readonly JsonSerializerOptions ReportJsonOptions = new()
    {
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    // 探索用微探针：定位候选最坏分支相对旧路径的增量耗时组成（不参与门禁/报告）。
    private static void Probe()
    {
        const int iterations = 200_000;
        var frame = BuildFrame();
        ICombatFrame iface = frame;
        var catalog = BuildCatalog();
        var batch = ThreeCandidateBatch();
        var invalid = FourItemInvalidBatch();
        var host = new PerfHost { Mode = RangeMode.AllOutOfRange };
        var hostState = State(100, gcd: 400, duration: 2_500, cycle: 1);
        var castGate = new CastSubmissionGate(holdCasts: false, maxCastTimeMs: null);
        var rotation = new CandidateRotation(true, batch, invalid);
        var candidate = batch.First;
        var oldResolve = new ActionIntent(new ActionCatalogKey("action-10"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(EnemyId), Source: "legacy");
        static double Time(Action action, int count)
        {
            for (var i = 0; i < 2_000; i++) action();
            var start = Stopwatch.GetTimestamp();
            for (var i = 0; i < count; i++) action();
            return Stopwatch.GetElapsedTime(start, Stopwatch.GetTimestamp()).TotalMilliseconds * 1_000_000 / count;
        }
        Console.WriteLine($"probe ns/op: DecisionWork={Time(static () => _ = DecisionWorkProbe(), iterations):F1}");
        Console.WriteLine($"probe ns/op: BuildCandidates={Time(() => rotation.BuildCandidates(iface, "Gcd:main", 1), iterations):F1}");
        Console.WriteLine($"probe ns/op: ValidateBatch={Time(() => ResolverCandidateGate.ValidateBatch(in batch, ResolverLane.Gcd, catalog), iterations):F1}");
        Console.WriteLine($"probe ns/op: Evaluate1={Time(() => ResolverCandidateGate.Evaluate(in frame, in hostState, in castGate, host, in candidate, out _), iterations):F1}");
        Console.WriteLine($"probe ns/op: Resolve={Time(() => rotation.Resolve(iface, "Gcd:main", 1), iterations):F1}");
        var target = ActionTarget.ForObjectId(EnemyId);
        var resolved = ResolvedActionTarget.ForObjectId(EnemyId);
        var key = new ActionCatalogKey("action-10");
        Console.WriteLine($"probe ns/op: FrameQuery.Action={Time(() => _ = FrameQuery.Action(in frame, key), iterations):F1}");
        Console.WriteLine($"probe ns/op: TargetResolve={Time(() => _ = ActionTargetResolver.Resolve(in frame, target, false), iterations):F1}");
        Console.WriteLine($"probe ns/op: Facing={Time(() => _ = FacingGateEvaluator.BlocksTargetFacing(in frame, in hostState, target, resolved, 0L), iterations):F1}");
        Console.WriteLine($"probe ns/op: RangePreview={Time(() => _ = host.PreviewCandidateRange(10u, resolved), iterations):F1}");
        _ = oldResolve;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int DecisionWorkProbe()
    {
        var x = 17;
        for (var i = 0; i < 6000; i++)
            x = (x * 31 + i) ^ (x >> 3);
        return x;
    }

    private static Options ParseOptions(string[] args)
    {
        var options = new Options();
        for (var index = 0; index < args.Length; index++)
        {
            var arg = args[index];
            switch (arg)
            {
                case "--collaboration-perf":
                    break;
                case "--rounds":
                    options = options with { Rounds = ReadInt(args, ref index, 1, 100) };
                    break;
                case "--warmup":
                    options = options with { Warmup = ReadInt(args, ref index, 1, 10_000_000) };
                    break;
                case "--measure":
                    options = options with { Measure = ReadInt(args, ref index, 1, 10_000_000) };
                    break;
                case "--output":
                    options = options with { Output = Next(args, ref index) };
                    break;
                default:
                    throw new ArgumentException($"unknown argument '{arg}' for --collaboration-perf.");
            }
        }
        return options;
    }

    private static string Next(string[] args, ref int index)
    {
        if (index + 1 >= args.Length)
            throw new ArgumentException($"missing value for '{args[index]}'.");
        return args[++index];
    }

    private static int ReadInt(string[] args, ref int index, int min, int max)
    {
        var text = Next(args, ref index);
        if (!int.TryParse(text, out var value) || value < min || value > max)
            throw new ArgumentException($"value for '{args[index - 1]}' must be an integer in [{min}, {max}], got '{text}'.");
        return value;
    }

    private static Report Execute(Options options)
    {
        var workloads = new[]
        {
            new Workload("candidates",
                "三候选最坏分支：常态=3 候选全被只读预检跳过（3 次预检后停帧），重算=4 项非法整批拒绝；A=旧 Resolve 路径。",
                static (baseline, measure, warmup, recalcFlags) => RunCandidates(baseline, measure, warmup, recalcFlags)),
            new Workload("forecast",
                "预报投影/查询：常态=缓存命中读取 Query/CanHardcastAt/IsTargetableAt，重算=唤醒点 Collect+Project 重算；A=无预报（默认视图）。",
                static (baseline, measure, warmup, recalcFlags) => RunForecast(baseline, measure, warmup, recalcFlags)),
            new Workload("outlook-budget",
                "v3 Outlook 停步预告+在线运动预算：常态=预告+adapter 预算，重算=每 8 帧显式同源预算 Compute/EvaluateCast；A=无 Outlook/无预算重算。",
                static (baseline, measure, warmup, recalcFlags) => RunOutlook(baseline, measure, warmup, recalcFlags)),
        };

        var report = new Report
        {
            GeneratedAtUtc = DateTimeOffset.UtcNow.ToString("O"),
            WarmupUpdates = options.Warmup,
            MeasureUpdates = options.Measure,
            Rounds = options.Rounds,
            ThresholdPercent = (int)Math.Round(Threshold * 100),
            GateScope = "110% 门槛施加于常态帧 P99 中位数（B 相对同轮基线 A）；A/A 为两份旧行为基线交错测得的常态帧 P99 中位数噪声门限，超出即环境不合格（不放宽）。重算帧 P99/最大值、同步回退率与排队年龄同时记录；重算帧在基线 A 无对应重算路径，仅记录 B/A 比值、增量与是否在 110% 内，不作放行依据、不宣称通过。",
            Workloads = [],
        };

        foreach (var workload in workloads)
        {
            var raw = new List<RoundRecord>(options.Rounds);
            var recalcFlags = workload.CreateRecalcFlags(options.Warmup, options.Measure);
            for (var round = 0; round < options.Rounds; round++)
            {
                // 交错顺序：偶数轮 A1 → B → A2，奇数轮 A2 → B → A1（抵消单调漂移）。
                var order = (round & 1) == 0 ? new[] { 0, -1, 1 } : new[] { 1, -1, 0 };
                var a1 = new ClassStats();
                var a2 = new ClassStats();
                var b = new ClassStats();
                var orderIndex = 0;
                foreach (var slot in order)
                {
                    var isBaseline = slot >= 0;
                    var stats = workload.Run(isBaseline, options.Measure, options.Warmup, recalcFlags);
                    if (slot == 0) a1 = stats;
                    else if (slot == 1) a2 = stats;
                    else b = stats;
                    orderIndex++;
                }
                raw.Add(new RoundRecord
                {
                    Round = round + 1,
                    A1 = a1,
                    A2 = a2,
                    B = b,
                });
            }

            var summary = Summarize(workload, raw);
            report.Workloads.Add(summary);
            if (!summary.EnvironmentQualified)
                report.EnvironmentQualified = false;
            if (!summary.GatePassed)
                report.GatePassed = false;
        }

        return report;
    }

    private static ClassStats RunCandidates(bool baseline, int measure, int warmup, bool[] recalcFlags)
    {
        using var bench = new CandidateBench(enableCandidates: !baseline, diagnosticsEnabled: false);
        bench.Warmup(warmup);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var normal = new List<double>(measure);
        var recalc = new List<double>(measure / 8 + 1);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        var requests = 0;
        var legacy = 0;
        var queueAgeSum = 0L;
        var queueAgeCount = 0;
        for (var i = 0; i < measure; i++)
        {
            var invalid = (i & 15) == 15;
            bench.PrepareFrame(invalid);
            var start = Stopwatch.GetTimestamp();
            var ok = bench.Step(invalid, out var isLegacy, out var queueAgeMs);
            var end = Stopwatch.GetTimestamp();
            if (!ok)
                throw new InvalidOperationException("candidate benchmark frame failed.");
            var ms = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
            if (invalid) recalc.Add(ms); else normal.Add(ms);
            if (isLegacy) legacy++;
            _ = requests;
            if (queueAgeMs > 0) { queueAgeSum += queueAgeMs; queueAgeCount++; }
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return new ClassStats
        {
            NormalP99Ms = P99(normal),
            NormalMaxMs = Max(normal),
            NormalCount = normal.Count,
            RecalcP99Ms = P99(recalc),
            RecalcMaxMs = Max(recalc),
            RecalcCount = recalc.Count,
            AllocatedBytes = allocated,
            Gen0 = GC.CollectionCount(0) - g0,
            Gen1 = GC.CollectionCount(1) - g1,
            Gen2 = GC.CollectionCount(2) - g2,
            SyncFallbackRate = (double)legacy / measure,
            Requests = bench.Host.Requests,
            QueueAgeMs = queueAgeCount == 0 ? 0 : (double)queueAgeSum / queueAgeCount,
        };
    }

    private static ClassStats RunForecast(bool baseline, int measure, int warmup, bool[] recalcFlags)
    {
        var frame = BuildFrame();
        var now = 10_000L;
        // 预热：A 跑默认视图查询，B 跑投影查询。
        var input = ForecastInput(frame, now);
        var projection = EncounterForecastProjector.Project(in input);
        var view = projection.View;
        var nextWake = projection.NextWakeAtMs;
        for (var i = 0; i < warmup; i++)
        {
            var t = now + i * FrameStepMs;
            BaseWork();
            if (baseline)
                QueryDefault(in view, t);
            else
            {
                if (t >= nextWake)
                {
                    input = ForecastInput(frame, t);
                    projection = EncounterForecastProjector.Project(in input);
                    nextWake = projection.NextWakeAtMs;
                }
                var warmView = projection.View;
                QueryView(in warmView, t);
            }
        }
        // 预热后重置时钟与预测状态，使分类与 recalcFlags 对齐。
        var measureStart = 10_000L + (warmup + 1) * FrameStepMs;
        input = ForecastInput(frame, measureStart);
        projection = EncounterForecastProjector.Project(in input);
        view = projection.View;
        nextWake = projection.NextWakeAtMs;

        var normal = new List<double>(measure);
        var recalc = new List<double>(measure / 8 + 1);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        var recalcCount = 0;
        var queueAgeSum = 0L;
        var queueAgeCount = 0;
        for (var i = 0; i < measure; i++)
        {
            var t = measureStart + i * FrameStepMs;
            var isRecalc = recalcFlags[i];
            var start = Stopwatch.GetTimestamp();
            BaseWork();
            if (baseline)
            {
                QueryDefault(in view, t);
                queueAgeSum += 0;
            }
            else
            {
                if (isRecalc)
                {
                    recalcCount++;
                    input = ForecastInput(frame, t);
                    projection = EncounterForecastProjector.Project(in input);
                    queueAgeSum += Math.Max(0L, t - nextWake);
                    nextWake = projection.NextWakeAtMs;
                }
                var currentView = projection.View;
                QueryView(in currentView, t);
                if (!isRecalc)
                {
                    queueAgeSum += t - projection.View.SampledAtMs;
                    queueAgeCount++;
                }
                else
                {
                    queueAgeCount++;
                }
            }
            var end = Stopwatch.GetTimestamp();
            var ms = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
            if (isRecalc) recalc.Add(ms); else normal.Add(ms);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return new ClassStats
        {
            NormalP99Ms = P99(normal),
            NormalMaxMs = Max(normal),
            NormalCount = normal.Count,
            RecalcP99Ms = P99(recalc),
            RecalcMaxMs = Max(recalc),
            RecalcCount = recalc.Count,
            AllocatedBytes = allocated,
            Gen0 = GC.CollectionCount(0) - g0,
            Gen1 = GC.CollectionCount(1) - g1,
            Gen2 = GC.CollectionCount(2) - g2,
            SyncFallbackRate = baseline ? 0 : (double)recalcCount / measure,
            QueueAgeMs = queueAgeCount == 0 ? 0 : (double)queueAgeSum / queueAgeCount,
        };
    }

    private static ClassStats RunOutlook(bool baseline, int measure, int warmup, bool[] recalcFlags)
    {
        using var bench = new OutlookBench(withOutlook: !baseline, diagnosticsEnabled: false);
        bench.Warmup(warmup);
        GC.Collect();
        GC.WaitForPendingFinalizers();
        GC.Collect();
        var normal = new List<double>(measure);
        var recalc = new List<double>(measure / 8 + 1);
        var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
        var g0 = GC.CollectionCount(0);
        var g1 = GC.CollectionCount(1);
        var g2 = GC.CollectionCount(2);
        var legacy = 0;
        var queueAgeSum = 0L;
        var queueAgeCount = 0;
        for (var i = 0; i < measure; i++)
        {
            var isRecalc = (i & 7) == 7;
            bench.PrepareFrame();
            var start = Stopwatch.GetTimestamp();
            var ok = bench.Step(isRecalc, out var isLegacy, out var queueAgeMs);
            var end = Stopwatch.GetTimestamp();
            if (!ok)
                throw new InvalidOperationException("outlook budget benchmark frame failed.");
            var ms = Stopwatch.GetElapsedTime(start, end).TotalMilliseconds;
            if (isRecalc) recalc.Add(ms); else normal.Add(ms);
            if (isLegacy) legacy++;
            if (queueAgeMs > 0) { queueAgeSum += queueAgeMs; queueAgeCount++; }
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        return new ClassStats
        {
            NormalP99Ms = P99(normal),
            NormalMaxMs = Max(normal),
            NormalCount = normal.Count,
            RecalcP99Ms = P99(recalc),
            RecalcMaxMs = Max(recalc),
            RecalcCount = recalc.Count,
            AllocatedBytes = allocated,
            Gen0 = GC.CollectionCount(0) - g0,
            Gen1 = GC.CollectionCount(1) - g1,
            Gen2 = GC.CollectionCount(2) - g2,
            SyncFallbackRate = (double)legacy / measure,
            Requests = bench.Host.Requests,
            QueueAgeMs = queueAgeCount == 0 ? 0 : (double)queueAgeSum / queueAgeCount,
        };
    }

    // ── 统计与摘要 ──

    private static double P99(List<double> samples)
    {
        if (samples.Count == 0)
            return 0;
        samples.Sort();
        var index = Math.Clamp((int)Math.Ceiling(0.99 * samples.Count) - 1, 0, samples.Count - 1);
        return samples[index];
    }

    private static double Max(List<double> samples)
    {
        if (samples.Count == 0)
            return 0;
        var max = double.MinValue;
        foreach (var sample in samples)
            if (sample > max)
                max = sample;
        return max;
    }

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.OrderBy(static v => v).ToArray();
        if (sorted.Length == 0)
            return 0;
        var mid = sorted.Length / 2;
        return (sorted.Length & 1) == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }

    private static WorkloadSummary Summarize(Workload workload, List<RoundRecord> rounds)
    {
        double medianA1Normal = Median(rounds.Select(static r => r.A1.NormalP99Ms));
        double medianA2Normal = Median(rounds.Select(static r => r.A2.NormalP99Ms));
        double medianBNormal = Median(rounds.Select(static r => r.B.NormalP99Ms));
        double medianA1Recalc = Median(rounds.Select(static r => r.A1.RecalcP99Ms));
        double medianA2Recalc = Median(rounds.Select(static r => r.A2.RecalcP99Ms));
        double medianBRecalc = Median(rounds.Select(static r => r.B.RecalcP99Ms));
        double medianANormal = (medianA1Normal + medianA2Normal) / 2;
        double medianARecalc = (medianA1Recalc + medianA2Recalc) / 2;
        var aaNormalRatio = Ratio(Math.Max(medianA1Normal, medianA2Normal), Math.Min(medianA1Normal, medianA2Normal));
        var aaRecalcRatio = Ratio(Math.Max(medianA1Recalc, medianA2Recalc), Math.Min(medianA1Recalc, medianA2Recalc));
        var aaMaxRatio = Ratio(
            Math.Max(Median(rounds.Select(static r => r.A1.NormalMaxMs)), Median(rounds.Select(static r => r.A2.NormalMaxMs))),
            Math.Min(Median(rounds.Select(static r => r.A1.NormalMaxMs)), Median(rounds.Select(static r => r.A2.NormalMaxMs))));
        // A/A 噪声门限：常态帧 P99 中位数（重算帧 A 基线无对应路径，仅记录其 A/A 噪声；最大值仅记录）。
        var environmentQualified = aaNormalRatio <= Threshold;
        var normalRatio = Ratio(medianBNormal, medianANormal);
        var recalcRatio = Ratio(medianBRecalc, medianARecalc);
        var maxRatio = Ratio(
            Median(rounds.Select(static r => r.B.NormalMaxMs)),
            (Median(rounds.Select(static r => r.A1.NormalMaxMs)) + Median(rounds.Select(static r => r.A2.NormalMaxMs))) / 2);
        var gatePassed = environmentQualified && normalRatio <= Threshold;
        return new WorkloadSummary
        {
            Name = workload.Name,
            Description = workload.Description,
            EnvironmentQualified = environmentQualified,
            AaNormalP99Ratio = Round(aaNormalRatio),
            AaRecalcP99Ratio = Round(aaRecalcRatio),
            AaMaxRatio = Round(aaMaxRatio),
            GatePassed = gatePassed,
            NormalP99Ratio = Round(normalRatio),
            RecalcP99Ratio = Round(recalcRatio),
            RecalcP99WithinThreshold = recalcRatio <= Threshold,
            MaxRatio = Round(maxRatio),
            Medians = new MedianSummary
            {
                A1NormalP99Ms = Round(medianA1Normal),
                A2NormalP99Ms = Round(medianA2Normal),
                BNormalP99Ms = Round(medianBNormal),
                A1RecalcP99Ms = Round(medianA1Recalc),
                A2RecalcP99Ms = Round(medianA2Recalc),
                BRecalcP99Ms = Round(medianBRecalc),
                ANormalMaxMs = Round((Median(rounds.Select(static r => r.A1.NormalMaxMs)) + Median(rounds.Select(static r => r.A2.NormalMaxMs))) / 2),
                BNormalMaxMs = Round(Median(rounds.Select(static r => r.B.NormalMaxMs))),
                ARecalcMaxMs = Round((Median(rounds.Select(static r => r.A1.RecalcMaxMs)) + Median(rounds.Select(static r => r.A2.RecalcMaxMs))) / 2),
                BRecalcMaxMs = Round(Median(rounds.Select(static r => r.B.RecalcMaxMs))),
                ASyncFallbackRate = Round((rounds.Average(static r => r.A1.SyncFallbackRate) + rounds.Average(static r => r.A2.SyncFallbackRate)) / 2),
                BSyncFallbackRate = Round(rounds.Average(static r => r.B.SyncFallbackRate)),
                AQueueAgeMs = Round((rounds.Average(static r => r.A1.QueueAgeMs) + rounds.Average(static r => r.A2.QueueAgeMs)) / 2),
                BQueueAgeMs = Round(rounds.Average(static r => r.B.QueueAgeMs)),
                AAllocatedBytes = (long)rounds.Average(static r => r.A1.AllocatedBytes),
                BAllocatedBytes = (long)rounds.Average(static r => r.B.AllocatedBytes),
                AGen0 = (int)Math.Round(rounds.Average(static r => r.A1.Gen0)),
                BGen0 = (int)Math.Round(rounds.Average(static r => r.B.Gen0)),
                AGen1 = (int)Math.Round(rounds.Average(static r => r.A1.Gen1)),
                BGen1 = (int)Math.Round(rounds.Average(static r => r.B.Gen1)),
                AGen2 = (int)Math.Round(rounds.Average(static r => r.A1.Gen2)),
                BGen2 = (int)Math.Round(rounds.Average(static r => r.B.Gen2)),
            },
            Rounds = rounds,
        };
    }

    private static double Ratio(double numerator, double denominator)
        => denominator <= 0 ? (numerator <= 0 ? 1 : double.PositiveInfinity) : numerator / denominator;

    private static double Round(double value) => Math.Round(value, 4);

    private static void PrintSummary(Report report, string output)
    {
        Console.WriteLine($"B14 collaboration perf: warmup={report.WarmupUpdates} measure={report.MeasureUpdates} rounds={report.Rounds} threshold={report.ThresholdPercent}%");
        foreach (var workload in report.Workloads)
        {
            Console.WriteLine($"  [{workload.Name}] envQualified={workload.EnvironmentQualified} gate={workload.GatePassed} " +
                $"normalP99Ratio={workload.NormalP99Ratio:F3} recalcP99Ratio={workload.RecalcP99Ratio:F3} maxRatio={workload.MaxRatio:F3} " +
                $"AA(normal={workload.AaNormalP99Ratio:F3}, recalc={workload.AaRecalcP99Ratio:F3}, max={workload.AaMaxRatio:F3})");
            Console.WriteLine($"    A normP99={workload.Medians.A1NormalP99Ms:F5}/{workload.Medians.A2NormalP99Ms:F5}ms B normP99={workload.Medians.BNormalP99Ms:F5}ms " +
                $"B recalcP99={workload.Medians.BRecalcP99Ms:F5}ms A recalcP99={workload.Medians.A1RecalcP99Ms:F5}/{workload.Medians.A2RecalcP99Ms:F5}ms");
            Console.WriteLine($"    B alloc={workload.Medians.BAllocatedBytes}B GC={workload.Medians.BGen0}/{workload.Medians.BGen1}/{workload.Medians.BGen2} " +
                $"syncFallback A/B={workload.Medians.ASyncFallbackRate:F4}/{workload.Medians.BSyncFallbackRate:F4} queueAge A/B={workload.Medians.AQueueAgeMs:F3}/{workload.Medians.BQueueAgeMs:F3}ms");
        }
        Console.WriteLine($"environmentQualified={report.EnvironmentQualified} gatePassed={report.GatePassed} report={output}");
    }

    // ── 场景夹具（与 Host CollaborationPerfGateTests 同口径；真实调度器/投影/适配器路径） ──

    private static void BaseWork()
    {
        _ = MechanicsSolverHintsAdapter.Convert(in SolverResultValue, in BudgetContextValue);
        var cast = MotionConstraintBudget.EvaluateCast(in SnapshotValue, new MotionConstraintCastQuery
        {
            CastTimeMs = 1_300,
            SlidecastEligible = true,
            VerifiedSlideMs = 400,
        });
        if (!cast.Allowed)
            throw new InvalidOperationException("base budget work unexpectedly rejected.");
    }

    private static readonly SolverResult SolverResultValue = new()
    {
        NeedsMove = false,
        TimeUntilMandatoryMoveSec = 1.8f,
        Tier = SolveTier.L0Stay,
    };

    private static readonly MechanicsSolverHintsContext BudgetContextValue = new()
    {
        SampledAtMs = 10_000,
        ExpectedSafeDwellAtCurrentMs = 1_000,
        IsTurretMode = true,
    };

    private static readonly MotionConstraintSnapshot SnapshotValue = MotionConstraintBudget.Compute(new MotionConstraintContext
    {
        SampledAtMs = 10_000,
        DeadlineAtMs = 11_000,
        DeadlineIsNetSlack = true,
        SafeDwellHereMs = 1_000,
        LegacyMaxCastTimeMs = 2_550,
    });

    private static ActionCatalog BuildCatalog() => new(
    [
        new(new("action-10"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false),
        new(new("action-11"), ActionKind.Gcd, 11, ActionTargetCompatibility.Hostile, false),
        new(new("action-12"), ActionKind.Gcd, 12, ActionTargetCompatibility.Hostile, false),
    ]);

    private static ActionStateSnapshot StateOf(string key, uint resolvedId, long castMs) => new(
        new ActionCatalogKey(key), Availability.Available, resolvedId, resolvedId, true, true,
        2_500, 0, 1, 1, 0, castMs, 0, 0, 25f, ActionTargetCompatibility.Hostile, true, true);

    private static CombatFrame BuildFrame()
    {
        CombatFrame built = default;
        WithFrame(frame =>
        {
            built = frame with
            {
                Header = new CombatFrameHeader(frame.Header.SampledAtMs, frame.Header.TerritoryId, 1),
                Player = frame.Player with { JobId = JobId.Bard, InCombat = true },
                CurrentTarget = new(EnemyId),
                Entities = new[] { CombatRoutineServiceFixture.Enemy(EnemyId, 100) },
                EntityIndex = default,
                ActionStates = new[]
                {
                    StateOf("action-10", 10, 1_300),
                    StateOf("action-11", 11, 0),
                    StateOf("action-12", 12, 0),
                },
                Encounter = new EncounterSnapshot(true, 0, null, 1, 1, DutyState.InProgress, 0, false, false, false, null) { IsBetweenAreas = false },
            };
        }, null, 100);
        return built;
    }

    private static ActionIntent CandidateIntent(string key, int id) => new(
        new ActionCatalogKey(key), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.ForObjectId(EnemyId), Source: "candidate-" + id);

    private static CandidateBatch ThreeCandidateBatch()
    {
        Span<Candidate> items =
        [
            new Candidate(1, CandidateIntent("action-10", 1)),
            new Candidate(2, CandidateIntent("action-11", 2)),
            new Candidate(3, CandidateIntent("action-12", 3)),
        ];
        return CandidateBatch.Create(items);
    }

    private static CandidateBatch FourItemInvalidBatch()
    {
        var batch = ThreeCandidateBatch();
        return new CandidateBatch { Count = 4, First = batch.First, Second = batch.Second, Third = batch.Third };
    }

    private static void QueryDefault(in EncounterForecastView view, long atMs)
    {
        _ = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = atMs, BudgetMs = 30_000 });
        _ = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = atMs });
        _ = view.CanHardcastAt(atMs, 1_300);
        _ = view.IsTargetableAt(EnemyId, atMs);
        _ = view.GetCoverage(ForecastPartition.Movement);
    }

    private static void QueryView(in EncounterForecastView view, long atMs)
    {
        var movement = view.Query(new ForecastQuery { Partition = ForecastPartition.Movement, AtMs = atMs, BudgetMs = 30_000 });
        var hazard = view.Query(new ForecastQuery { Partition = ForecastPartition.Hazard, AtMs = atMs });
        _ = view.CanHardcastAt(atMs, 1_300);
        _ = view.IsTargetableAt(EnemyId, atMs);
        _ = view.GetCoverage(ForecastPartition.Movement);
        if (!movement.GenerationMismatch && !hazard.GenerationMismatch)
            _ = movement.Answer | hazard.Answer;
    }

    private static EncounterForecastInput ForecastInput(CombatFrame frame, long sampledAtMs)
    {
        var hints = new WorldHints
        {
            IsAvailable = true,
            MaxCastTimeMs = 1_500,
            NextDowntimeInMs = 2_000,
            NextDowntimeEndInMs = 5_000,
            NextRaidwideInMs = 3_000,
            NextTankBusterInMs = null,
            NextPersonalDamageInMs = null,
            CasterMobility = new CasterMobilityHints
            {
                Flags = CasterMobilityFlags.IsAvailable | CasterMobilityFlags.HasStochasticPrior,
                TimeUntilMandatoryMoveMs = 3_000,
                RequiredMoveDurationMs = 2_000,
                RequiredMoveDistanceYalms = 8f,
                StochasticMoveProb = 0.8f,
                StochasticStationDwellProb = 0.6f,
                StochasticWindowHorizonMs = 5_000,
                UpcomingMoveDeadlineMs = 4_500,
            },
        };
        return EncounterForecastSourceCollector.Collect(
            frame with { Header = frame.Header with { SampledAtMs = sampledAtMs }, WorldHints = hints },
            schedule: null,
            new TimelinePhaseState("p1", 0, 0),
            runGeneration: 1,
            default,
            annotation: null,
            contentRevision: 1,
            dutyKey: "fixture");
    }

    private enum RangeMode { AllInRange, FirstOutOfRange, AllOutOfRange }

    private sealed class PerfHost : IActionExecutionHost
    {
        public RangeMode Mode { get; set; } = RangeMode.AllInRange;
        public bool RejectValidation { get; set; }
        public int RangeCalls { get; private set; }
        public int FreezeCalls { get; private set; }
        public int ValidateCalls { get; private set; }
        public int Requests { get; private set; }

        public FrozenSubmission Freeze(ActionIntent intent, CombatFrame frame)
        {
            FreezeCalls++;
            return new FrozenSubmission(ContractErrorCode.None, ParseId(intent.ActionKey.Value), ResolvedActionTarget.ForObjectId(EnemyId));
        }

        public ContractErrorCode ValidateLive(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            ValidateCalls++;
            return ContractErrorCode.None;
        }

        public bool Request(ActionIntent intent, uint actualId, ResolvedActionTarget target)
        {
            Requests++;
            return true;
        }

        public CandidateRangePreview PreviewCandidateRange(uint actualId, ResolvedActionTarget target)
        {
            RangeCalls++;
            return Mode switch
            {
                RangeMode.AllOutOfRange => CandidateRangePreview.OutOfRange,
                RangeMode.FirstOutOfRange => actualId == 10u ? CandidateRangePreview.OutOfRange : CandidateRangePreview.InRange,
                _ => CandidateRangePreview.InRange,
            };
        }

        private static uint ParseId(string key) => key switch
        {
            "action-10" => 10u,
            "action-11" => 11u,
            "action-12" => 12u,
            _ => 0u,
        };
    }

    private sealed class CandidateRotation : IRotationCallbackHost
    {
        private readonly IReadOnlyList<ResolverRegistration> _registrations = [new("Gcd:main", ResolverLane.Gcd)];
        private readonly ActionCatalog _catalog = BuildCatalog();

        public CandidateRotation(bool supportsCandidates, CandidateBatch three, CandidateBatch invalid)
        {
            SupportsCandidatesEnabled = supportsCandidates;
            Three = three;
            Invalid = invalid;
            Batch = three;
        }

        public bool SupportsCandidatesEnabled { get; }
        public CandidateBatch Three { get; }
        public CandidateBatch Invalid { get; }
        public CandidateBatch Batch { get; set; }
        public int BuildCalls { get; private set; }
        public int OldCalls { get; private set; }
        public string Name => "perf-candidate";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;
        public ActionCatalog ActionCatalog => _catalog;

        public bool SupportsCandidates(string resolverKey) => SupportsCandidatesEnabled;

        public CandidateBuildResult BuildCandidates(ICombatFrame frame, string resolverKey, long epoch)
        {
            BuildCalls++;
            LastDecisionWork = DecisionWork();
            return new(CandidateBuildOutcome.Candidates, Batch);
        }

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            LastDecisionWork = DecisionWork();
            return ResolverResult.StopForFrame;
        }

        // 共享决策体：模拟旧规则链求值成本（既有基准 BLM decisions 均值约 12.7µs / p99 约 26.7µs），
        // A/B 两边同量执行；差异只剩新增候选机制（批次校验 + 1–3 次只读预检）的开销。
        public int LastDecisionWork { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int DecisionWork()
        {
            var x = 17;
            for (var i = 0; i < 6000; i++)
                x = (x * 31 + i) ^ (x >> 3);
            return x;
        }

        public void Dispose() { }
    }

    private sealed class CandidateBench : IDisposable
    {
        private readonly CandidateBatch _three = ThreeCandidateBatch();
        private readonly CandidateBatch _invalidBatch = FourItemInvalidBatch();
        private readonly CandidateRotation _rotation;
        private CombatFrame _frame;
        private long _nextMs;

        public CandidateBench(bool enableCandidates, bool diagnosticsEnabled)
        {
            Scheduler = new CombatScheduler(diagnosticsEnabled);
            Host = new PerfHost();
            _rotation = new CandidateRotation(enableCandidates, _three, _invalidBatch);
            _frame = BuildFrame();
        }

        public CombatScheduler Scheduler { get; }
        public PerfHost Host { get; }

        public void Warmup(int updates)
        {
            for (var i = 0; i < updates; i++)
            {
                PrepareFrame((i & 15) == 15);
                Step(true, out _, out _);
            }
        }

        public void PrepareFrame(bool invalid)
        {
            _nextMs = _nextMs == 0 ? 101 : _nextMs + FrameStepMs;
            _frame = _frame with { Header = _frame.Header with { SampledAtMs = _nextMs } };
            Host.Mode = invalid ? RangeMode.AllInRange : RangeMode.AllOutOfRange;
            _rotation.Batch = invalid ? _invalidBatch : _three;
        }

        public bool Step(bool invalid, out bool isLegacy, out long queueAgeMs)
        {
            BaseWork();
            var state = State(_nextMs, gcd: 400, duration: 2_500, cycle: 1) with { HoldCasts = false, ManualActionsEnabled = false };
            Scheduler.ExecuteFrame(_frame, state, Host, _rotation, enabled: true, paused: false);
            isLegacy = !_rotation.SupportsCandidatesEnabled;
            queueAgeMs = Scheduler.TryGetPendingQueuedHardcast(_nextMs, out _, out var remaining) ? remaining : 0L;
            return true;
        }

        public void Dispose() => _rotation.Dispose();
    }

    private sealed class OutlookRotation : IRotationCallbackHost
    {
        private readonly IReadOnlyList<ResolverRegistration> _registrations = [new("Gcd:main", ResolverLane.Gcd)];
        private readonly ActionCatalog _catalog = BuildCatalog();
        private readonly OutlookPlan _plan = BuildOutlookPlan();

        public OutlookRotation(bool withOutlook) => WithOutlook = withOutlook;

        public bool WithOutlook { get; }
        public int OutlookCalls { get; private set; }
        public int OldCalls { get; private set; }
        public string Name => "perf-outlook";
        public string Author => "tests";
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => _registrations;
        public ActionCatalog ActionCatalog => _catalog;
        public bool SupportsOutlook => WithOutlook;

        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch)
        {
            OldCalls++;
            LastDecisionWork = DecisionWork();
            return ResolverResult.StopForFrame;
        }

        public OutlookInvocationResult InvokeOutlook(ICombatFrame frame, long epoch)
        {
            OutlookCalls++;
            return new(OutlookInvocationOutcome.Plan, _plan);
        }

        private static OutlookPlan BuildOutlookPlan() => new()
        {
            HorizonMs = 500,
            Gcd = PlannedGcdPlan.Create(new[]
            {
                new PlannedGcdStep
                {
                    ActionKey = new ActionCatalogKey("action-10"),
                    Target = ActionTarget.ForObjectId(EnemyId),
                    StartOffsetMs = 0,
                    EffectOffsetMs = 1_300,
                    CastTimeMs = 1_300,
                },
            }),
        };

        public void Dispose() { }

        public int LastDecisionWork { get; private set; }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static int DecisionWork()
        {
            var x = 17;
            for (var i = 0; i < 6000; i++)
                x = (x * 31 + i) ^ (x >> 3);
            return x;
        }
    }

    private sealed class OutlookBench : IDisposable
    {
        private readonly OutlookCastPreviewChannel _preview;
        private readonly OutlookRotation _rotation;
        private CombatFrame _frame;
        private long _nextMs;
        private bool _outlookWasEnabled;

        public OutlookBench(bool withOutlook, bool diagnosticsEnabled)
        {
            _preview = new OutlookCastPreviewChannel();
            Scheduler = new CombatScheduler(diagnosticsEnabled, _preview);
            Host = new PerfHost();
            _rotation = new OutlookRotation(withOutlook);
            _outlookWasEnabled = withOutlook;
            _frame = BuildFrame();
        }

        public CombatScheduler Scheduler { get; }
        public PerfHost Host { get; }

        public void Warmup(int updates)
        {
            for (var i = 0; i < updates; i++)
            {
                PrepareFrame();
                Step((i & 7) == 7, out _, out _);
            }
        }

        public void PrepareFrame()
        {
            _nextMs = _nextMs == 0 ? 101 : _nextMs + FrameStepMs;
            _frame = _frame with { Header = _frame.Header with { SampledAtMs = _nextMs } };
        }

        public bool Step(bool recalcBudget, out bool isLegacy, out long queueAgeMs)
        {
            BaseWork();
            if (recalcBudget)
            {
                var cast = MotionConstraintBudget.EvaluateCast(in SnapshotValue, new MotionConstraintCastQuery
                {
                    CastTimeMs = 1_300,
                    SlidecastEligible = true,
                    VerifiedSlideMs = 400,
                });
                if (!cast.Allowed)
                    throw new InvalidOperationException("budget recompute unexpectedly rejected.");
            }
            var state = State(_nextMs, gcd: 400, duration: 2_500, cycle: 1) with { HoldCasts = false, ManualActionsEnabled = false };
            Scheduler.ExecuteFrame(_frame, state, Host, _rotation, enabled: true, paused: false);
            isLegacy = !_outlookWasEnabled;
            queueAgeMs = _preview.TryGetLatest(_nextMs, out var preview) ? Math.Max(0L, _nextMs - preview.SampledAtMs) : 0L;
            return true;
        }

        public void Dispose() => _rotation.Dispose();
    }

    private sealed record Options
    {
        public int Rounds { get; init; } = DefaultRounds;
        public int Warmup { get; init; } = DefaultWarmup;
        public int Measure { get; init; } = DefaultMeasure;
        public string Output { get; init; } = DefaultOutput;
    }

    private sealed class Workload
    {
        private readonly Func<bool, int, int, bool[], ClassStats> _run;

        public Workload(string name, string description, Func<bool, int, int, bool[], ClassStats> run)
        {
            Name = name;
            Description = description;
            _run = run;
        }

        public string Name { get; }
        public string Description { get; }

        public bool[] CreateRecalcFlags(int warmup, int measure)
        {
            var flags = new bool[measure];
            if (Name == "forecast")
            {
                var frame = BuildFrame();
                var start = 10_000L + (warmup + 1) * FrameStepMs;
                var input = ForecastInput(frame, start);
                var projection = EncounterForecastProjector.Project(in input);
                var wake = projection.NextWakeAtMs;
                for (var i = 0; i < measure; i++)
                {
                    var at = start + i * FrameStepMs;
                    if (at < wake)
                        continue;
                    flags[i] = true;
                    input = ForecastInput(frame, at);
                    projection = EncounterForecastProjector.Project(in input);
                    wake = projection.NextWakeAtMs;
                }
            }
            return flags;
        }

        public ClassStats Run(bool baseline, int measure, int warmup, bool[] recalcFlags)
            => _run(baseline, measure, warmup, recalcFlags);
    }

    public sealed class Report
    {
        public string GeneratedAtUtc { get; set; } = "";
        public int WarmupUpdates { get; set; }
        public int MeasureUpdates { get; set; }
        public int Rounds { get; set; }
        public int ThresholdPercent { get; set; }
        public string GateScope { get; set; } = "";
        public bool EnvironmentQualified { get; set; } = true;
        public bool GatePassed { get; set; } = true;
        public List<WorkloadSummary> Workloads { get; set; } = [];
    }

    public sealed class WorkloadSummary
    {
        public string Name { get; set; } = "";
        public string Description { get; set; } = "";
        public bool EnvironmentQualified { get; set; }
        public double AaNormalP99Ratio { get; set; }
        public double AaRecalcP99Ratio { get; set; }
        public double AaMaxRatio { get; set; }
        public bool GatePassed { get; set; }
        public double NormalP99Ratio { get; set; }
        public double RecalcP99Ratio { get; set; }
        public bool RecalcP99WithinThreshold { get; set; }
        public double MaxRatio { get; set; }
        public MedianSummary Medians { get; set; } = new();
        public List<RoundRecord> Rounds { get; set; } = [];
    }

    public sealed class MedianSummary
    {
        public double A1NormalP99Ms { get; set; }
        public double A2NormalP99Ms { get; set; }
        public double BNormalP99Ms { get; set; }
        public double A1RecalcP99Ms { get; set; }
        public double A2RecalcP99Ms { get; set; }
        public double BRecalcP99Ms { get; set; }
        public double ANormalMaxMs { get; set; }
        public double BNormalMaxMs { get; set; }
        public double ARecalcMaxMs { get; set; }
        public double BRecalcMaxMs { get; set; }
        public double ASyncFallbackRate { get; set; }
        public double BSyncFallbackRate { get; set; }
        public double AQueueAgeMs { get; set; }
        public double BQueueAgeMs { get; set; }
        public long AAllocatedBytes { get; set; }
        public long BAllocatedBytes { get; set; }
        public int AGen0 { get; set; }
        public int BGen0 { get; set; }
        public int AGen1 { get; set; }
        public int BGen1 { get; set; }
        public int AGen2 { get; set; }
        public int BGen2 { get; set; }
    }

    public sealed class RoundRecord
    {
        public int Round { get; set; }
        public ClassStats A1 { get; set; } = new();
        public ClassStats A2 { get; set; } = new();
        public ClassStats B { get; set; } = new();
    }

    public sealed class ClassStats
    {
        public double NormalP99Ms { get; set; }
        public double NormalMaxMs { get; set; }
        public int NormalCount { get; set; }
        public double RecalcP99Ms { get; set; }
        public double RecalcMaxMs { get; set; }
        public int RecalcCount { get; set; }
        public long AllocatedBytes { get; set; }
        public int Gen0 { get; set; }
        public int Gen1 { get; set; }
        public int Gen2 { get; set; }
        public double SyncFallbackRate { get; set; }
        public int Requests { get; set; }
        public double QueueAgeMs { get; set; }
    }
}
