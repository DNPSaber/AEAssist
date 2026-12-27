using System.Diagnostics;
using System.Numerics;
using System.Runtime;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist.ACR.BardAI;
using AEAssist.ACR.MachinistAI;
using AEAssist.ACR.PictomancerAI;
using AEAssist.ACR.WarriorAI;
using AEAssist.ACR.WhiteMageAI;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.CombatRoutine.Tests;
using AEAssist4.Jobs;
using AEAssist4.Jobs.Bard;
using AEAssist4.Jobs.Machinist;
using AEAssist4.Jobs.Pictomancer;
using AEAssist4.Jobs.Warrior;
using AEAssist4.Jobs.WhiteMage;
using Core = AEAssist4.CombatRoutine;
using AEAssist4.Scripting;

// 职业数据由包提供：基准夹具里的世界与动作表都读注册表。

// 帧数默认用门禁那组（一万预热 + 十万测量，本机约十五分钟）；环境变量覆盖只给探索用，
// 报告照原样写出实际帧数，所以 2 000 帧的报告不会被误读成门禁读数。解析失败一律抛出：
// 静默退回默认会让"我在快速迭代"与"其实在跑十五分钟"长得一模一样。
static int BenchFrames(string name, int fallback)
{
    var text = Environment.GetEnvironmentVariable(name);
    if (string.IsNullOrWhiteSpace(text))
        return fallback;
    if (int.TryParse(text, out var frames) is false || frames <= 0)
        throw new ArgumentException($"{name} must be a positive integer, got '{text}'.");
    return frames;
}

static int WarmupFrames() => BenchFrames("AE4_BENCH_WARMUP_FRAMES", 10_000);
static int MeasurementFrames() => BenchFrames("AE4_BENCH_FRAMES", 100_000);
// 绝对地板：低于它的差异一律不算回归；依据与算术见 AGENTS.md 的"回归判定"。
// 必须声明在顶层语句最前面——下面的局部函数看不见它后面声明的局部常量。
const double DefaultMinAbsoluteBytes = 0.05;
const string UsageText = "Usage: AEAssist4.CombatRoutine.Benchmarks [--output <directory>] [--baseline <file>] [--max-regression <percent>] [--min-absolute <bytes>] [--update-baseline]";

if (GCSettings.IsServerGC)
    throw new InvalidOperationException("Benchmarks require Server GC off.");
if (Environment.Is64BitProcess is false)
    throw new InvalidOperationException("Benchmarks require an x64 process.");

// B14 协作新增热路径交错耗时专档：独立模式，不改变默认 40 档分配基准与基线。
if (args.Contains("--collaboration-perf", StringComparer.Ordinal))
    return AEAssist4.CombatRoutine.Benchmarks.CollaborationPerfBenchmark.Run(args);

// 开关解析与仓库根定位必须排在 profiles 数组之前：数组初始化就跑完预热 + 测量，先跑它的话
// `--max-regresion` 要等整轮跑完才报。`options =` 在 try 外声明，Run 看得见、return 2 不会被挡。
BenchmarkOptions options;
try
{
    var root = FindAcrRoot();
    options = ParseOptions(args, root);
}
// 配置类错误（未知开关、参数缺失或非有限、找不到仓库根）落成 exit 2 并带一句话说明。
// 未捕获异常虽然也非零退出，但退出码是 CLR 的 HRESULT（实测 -532462766），看不出是哪一步。
catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or JsonException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 2;
}

var profiles = new[]
{
    Profile("idle", static () => new Scenario()),
    Profile("frame publisher", static () => new PublisherScenario()),
    Profile("full Bard no-decision", static () => new Scenario(rotation: NoDecisionRotation(64))),
    Profile("AoE geometry", static () => new GeometryScenario()),
    Profile("dynamic Plan wait/retry", static () => WaitingPlan()),
    Profile("priority replacement", static () => new ReplacementScenario()),
    Profile("event correlation", static () => Correlation()),
    Profile("Submitted weave reservation", static () => Reservation()),
    Profile("diagnostics-disabled", static () => new Scenario(scheduler: new CombatScheduler(false), rotation: NoDecisionRotation(64))),
    // 可观测性本身的成本，与上一档构成 A/B：同样 64 条全 NoDecision，只差插桩开关。
    // 稳态下一条日志都不发；benchmark 里 CoreLogger 没初始化，所以这一档是真实成本的下界。
    Profile("tracing enabled", static () => new Scenario(scheduler: new CombatScheduler(true), rotation: NoDecisionRotation(64))),
    // 帧查询索引的两档：证明查询侧是零分配且不随表长增长。
    Profile("action lookup", static () => new ActionLookupScenario()),
    Profile("status lookup", static () => new StatusLookupScenario()),
    // 时间轴解释器：一档真实形状的树（并行两轴 + 无限循环 + 条件等待），验证稳态推进零分配。
    Profile("timeline tree advance", static () => new TimelineScenario()),
    // UI 声明面发布与热键采样：两条都在每帧无条件跑，成本必须与"面板/热键有没有变化"解耦。
    Profile("rotation ui publish", static () => new RotationUiPublishScenario()),
    Profile("hotkeys idle", static () => new HotkeyIdleScenario()),
    // 决策高压帧：两层执行面真的决策了一次的那些帧单独统计，以免被 idle 帧稀释。
    // 放最后是因为它建立得最慢，而前面的档必须在同一进程里先量完才保持基线可比。
    Profile("bard decisions", static () => RotationDecisionScenario.Bard()),
    Profile("machinist decisions", static () => RotationDecisionScenario.Machinist()),
    Profile("pictomancer decisions", static () => RotationDecisionScenario.Pictomancer()),
    Profile("white mage decisions", static () => RotationDecisionScenario.WhiteMage()),
    Profile("warrior decisions", static () => RotationDecisionScenario.Warrior()),
    Profile("paladin decisions", static () => RotationDecisionScenario.Paladin()),
    Profile("dark knight decisions", static () => RotationDecisionScenario.DarkKnight()),
    Profile("gunbreaker decisions", static () => RotationDecisionScenario.Gunbreaker()),
    Profile("scholar decisions", static () => RotationDecisionScenario.Scholar()),
    Profile("astrologian decisions", static () => RotationDecisionScenario.Astrologian()),
    Profile("sage decisions", static () => RotationDecisionScenario.Sage()),
    Profile("dancer decisions", static () => RotationDecisionScenario.Dancer()),
    Profile("black mage decisions", static () => RotationDecisionScenario.BlackMage()),
    Profile("summoner decisions", static () => RotationDecisionScenario.Summoner()),
    Profile("red mage decisions", static () => RotationDecisionScenario.RedMage()),
    Profile("monk decisions", static () => RotationDecisionScenario.Monk()),
    Profile("dragoon decisions", static () => RotationDecisionScenario.Dragoon()),
    Profile("ninja decisions", static () => RotationDecisionScenario.Ninja()),
    Profile("samurai decisions", static () => RotationDecisionScenario.Samurai()),
    Profile("reaper decisions", static () => RotationDecisionScenario.Reaper()),
    Profile("viper decisions", static () => RotationDecisionScenario.Viper()),
    Profile("blue mage decisions", static () => RotationDecisionScenario.BlueMage()),
    Profile("beastmaster decisions", static () => RotationDecisionScenario.Beastmaster()),
    Profile("multi-target AoE targeting & mitigation", static () => HighDensityRaidScenario.BlackMageMultiTarget()),
    Profile("8-party healer & raid-buff decisions", static () => HighDensityRaidScenario.ScholarEightParty())
};

// 绝对上限与"相对基线"互补：基线一旦带着某次回归被重新生成，相对门禁就永久放过它；
// 上限是"这一档每帧分配不许超过多少字节"的硬承诺，改它必须连代码一起评审。
// 数值按"当前实测 + 明显余量"取整，别贴着读数写，否则一次 JIT/GC 抖动就会翻红。
var caps = new Dictionary<string, double>(StringComparer.Ordinal)
{
    ["idle"] = 16,
    ["frame publisher"] = 32,
    ["full Bard no-decision"] = 16,
    ["AoE geometry"] = 32,
    ["dynamic Plan wait/retry"] = 32,
    ["priority replacement"] = 800,
    ["event correlation"] = 64,
    ["Submitted weave reservation"] = 64,
    ["diagnostics-disabled"] = 16,
    ["tracing enabled"] = 64,
    ["action lookup"] = 16,
    ["status lookup"] = 16,
    ["timeline tree advance"] = 32,
    ["rotation ui publish"] = 16,
    ["hotkeys idle"] = 16,
    ["bard decisions"] = 64,
    ["machinist decisions"] = 64,
    ["pictomancer decisions"] = 64,
    ["white mage decisions"] = 64,
    ["warrior decisions"] = 64,
    ["paladin decisions"] = 64,
    ["dark knight decisions"] = 64,
    ["gunbreaker decisions"] = 64,
    ["scholar decisions"] = 64,
    ["astrologian decisions"] = 64,
    ["sage decisions"] = 64,
    ["dancer decisions"] = 64,
    ["black mage decisions"] = 64,
    ["summoner decisions"] = 64,
    ["red mage decisions"] = 64,
    ["monk decisions"] = 64,
    ["dragoon decisions"] = 64,
    ["ninja decisions"] = 64,
    ["samurai decisions"] = 64,
    ["reaper decisions"] = 64,
    ["viper decisions"] = 64,
    ["blue mage decisions"] = 64,
    ["beastmaster decisions"] = 64,
    ["multi-target AoE targeting & mitigation"] = 32,
    ["8-party healer & raid-buff decisions"] = 32
};

// 实例缓存复用：每个 JsonSerializerOptions 自带一份元数据缓存，逐文件各 new 一个是明确的坑。
// Encoder 放开成 relaxed，让 note 里的中文原样写回而不是 \uXXXX；不写 null 字段。
var jsonOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};

// 第二个 catch：报告与判定（写报告、读基线、比对）也要把坏基线落成 exit 2 而不是 CLR 的 HRESULT。
try
{
    return Run(options, profiles, caps, jsonOptions);
}
catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or IOException or JsonException or UnauthorizedAccessException)
{
    Console.Error.WriteLine($"error: {exception.Message}");
    return 2;
}

// 报告与判定独立成局部函数，好让上面的 catch 罩住"读基线/比对"。
// 返回退出码而不是 Environment.Exit：退出码在顶层语句里只写一处。
static int Run(BenchmarkOptions options, IReadOnlyList<BenchmarkProfile> profiles, IReadOnlyDictionary<string, double> caps, JsonSerializerOptions jsonOptions)
{
    var result = new BenchmarkArtifact(
        DateTimeOffset.UtcNow,
        WarmupFrames(),
        MeasurementFrames(),
        Environment.Version.ToString(),
        // 没设也写 "unset"：报告必须能看出这一项；.NET 10 的 TieredPGO 默认开着，不是断言它关了。
        Environment.GetEnvironmentVariable("DOTNET_TieredPGO") ?? "unset",
        GCSettings.IsServerGC,
        profiles);
    var output = options.OutputDirectory;
    Directory.CreateDirectory(output);
    var jsonPath = Path.Combine(output, "benchmark-results.json");
    var markdownPath = Path.Combine(output, "benchmark-results.md");
    File.WriteAllText(jsonPath, JsonSerializer.Serialize(result, jsonOptions));
    File.WriteAllText(markdownPath, Markdown(result, caps));
    Console.WriteLine(Markdown(result, caps));

    // --update-baseline 是一次显式的人为动作，不是判定路径：写完即成功退出，绝不在同一次里又判一次。
    if (options.UpdateBaseline)
    {
        var baselineDirectory = Path.GetDirectoryName(options.BaselinePath);
        if (string.IsNullOrEmpty(baselineDirectory) is false)
            Directory.CreateDirectory(baselineDirectory);
        // 读-改-写：note 是这份文件的人读说明（也可能被手工补过），重写时原样保留，不从代码里再塞一份。
        File.WriteAllText(options.BaselinePath, JsonSerializer.Serialize(BaselineFile.From(result.Profiles, ReadNote(options.BaselinePath)), jsonOptions));
        Console.WriteLine($"baseline updated: {options.BaselinePath} ({result.Profiles.Count} profiles)");
        return 0;
    }

    // 基线缺失直接失败并给出下一步提示，禁止静默通过。
    if (File.Exists(options.BaselinePath) is false)
    {
        Console.Error.WriteLine($"error: baseline file not found: {options.BaselinePath}");
        Console.Error.WriteLine("error: run with --update-baseline to record the current measurement as the baseline, or pass --baseline <path>.");
        return 1;
    }

    var failures = Compare(ReadBaseline(options.BaselinePath), result.Profiles, caps, options.MaxRegressionPercent, options.MinAbsoluteBytes);
    if (failures.Count == 0)
    {
        Console.WriteLine($"all {result.Profiles.Count} profiles within the gate (max +{options.MaxRegressionPercent}% or +{options.MinAbsoluteBytes} B/frame).");
        return 0;
    }

    foreach (var failure in failures)
        Console.Error.WriteLine(failure);
    Console.Error.WriteLine($"{failures.Count}/{result.Profiles.Count} profiles over the gate (max +{options.MaxRegressionPercent}% or +{options.MinAbsoluteBytes} B/frame).");
    return 1;
}

static BenchmarkProfile Profile(string name, Func<IFrameScenario> create)
{
    using var scenario = create();
    var warmup = WarmupFrames();
    var measurement = MeasurementFrames();
    for (var i = 0; i < warmup; i++) scenario.Frame();
    if (scenario is RotationDecisionScenario attributionScenario)
        attributionScenario.ResetAttribution();
    var samples = new long[measurement];
    // 高压帧单列：不能用大量 idle 帧降低 p99，也不能把每 250ms 一次的重规划摊进所有帧。
    // 场景自己声明"这一帧是不是高压帧"，两套分布分开统计；没声明的档高压集合为空。
    var heavy = new List<long>(capacity: 1024);
    var heavyClass = scenario as IScenarioFrameClass;
    GC.Collect();
    GC.WaitForPendingFinalizers();
    GC.Collect();
    var gen0Before = GC.CollectionCount(0);
    var gen1Before = GC.CollectionCount(1);
    var gen2Before = GC.CollectionCount(2);
    var allocatedBefore = GC.GetAllocatedBytesForCurrentThread();
    for (var i = 0; i < measurement; i++)
    {
        var start = Stopwatch.GetTimestamp();
        scenario.Frame();
        var elapsed = Stopwatch.GetTimestamp() - start;
        samples[i] = elapsed;
        if (heavyClass is { IsHeavyFrame: true }) heavy.Add(elapsed);
    }
    var allocated = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
    var gen0 = Math.Max(0, GC.CollectionCount(0) - gen0Before);
    var gen1 = Math.Max(0, GC.CollectionCount(1) - gen1Before);
    var gen2 = Math.Max(0, GC.CollectionCount(2) - gen2Before);
    if (scenario is RotationDecisionScenario attributionReport)
        attributionReport.PrintAttribution(name);
    Array.Sort(samples);
    var heavySamples = heavy.ToArray();
    Array.Sort(heavySamples);
    var tickNs = 1_000_000_000d / Stopwatch.Frequency;
    // 场景可以在测完之后补判据读数（如无方案率），拿不到就留空——不必挤进纳秒列或另开测量循环。
    var report = scenario as IScenarioReport;
    return new(
        name,
        allocated / (double)measurement,
        samples.Average() * tickNs,
        Percentile(samples, .95) * tickNs,
        Percentile(samples, .99) * tickNs,
        // 最大值单列：p99 在有界样本上永远看不见尾部，最大观测值才是最坏情况。
        samples[^1] * tickNs,
        measurement,
        report?.NoPlanRate,
        report?.Note,
        heavySamples.Length,
        heavySamples.Length == 0 ? 0 : Percentile(heavySamples, .99) * tickNs,
        heavySamples.Length == 0 ? 0 : heavySamples[^1] * tickNs,
        gen0,
        gen1,
        gen2);
}

static long Percentile(long[] sorted, double percentile) => sorted[(int)Math.Ceiling(sorted.Length * percentile) - 1];

// 只认全部由已知开关组成的参数表：写错一个开关名就当用法错误抛出，而不是被静默当成 --output。
static BenchmarkOptions ParseOptions(string[] arguments, string repositoryRoot)
{
    var output = Path.Combine(repositoryRoot, "artifacts", "CombatRoutineBenchmarks");
    // 默认路径取仓库源路径而不是输出目录：bin/ 被拷走时基线文件不跟着走，但仓库里那份始终在。
    var baseline = Path.Combine(repositoryRoot, "test", "AEAssist4.CombatRoutine.Benchmarks", "Assets", "benchmark-baseline.json");
    var maxRegressionPercent = 20d;
    var minAbsoluteBytes = DefaultMinAbsoluteBytes;
    var updateBaseline = false;
    for (var index = 0; index < arguments.Length; index++)
    {
        var name = arguments[index];
        switch (name)
        {
            case "--update-baseline":
                updateBaseline = true;
                break;
            case "--output":
                output = Path.GetFullPath(NextOptionValue(arguments, ref index), Environment.CurrentDirectory);
                break;
            case "--baseline":
                baseline = Path.GetFullPath(NextOptionValue(arguments, ref index), Environment.CurrentDirectory);
                break;
            case "--max-regression":
                maxRegressionPercent = ParseAmount(name, NextOptionValue(arguments, ref index));
                break;
            case "--min-absolute":
                minAbsoluteBytes = ParseAmount(name, NextOptionValue(arguments, ref index));
                break;
            default:
                throw new ArgumentException($"Unknown argument '{name}'. {UsageText}");
        }
    }

    return new BenchmarkOptions(output, baseline, maxRegressionPercent, minAbsoluteBytes, updateBaseline);
}

static string NextOptionValue(string[] arguments, ref int index)
{
    if (index + 1 >= arguments.Length)
        throw new ArgumentException($"Missing value for '{arguments[index]}'. {UsageText}");
    return arguments[++index];
}

static double ParseAmount(string name, string text) => double.TryParse(text, System.Globalization.CultureInfo.InvariantCulture, out var value) && double.IsFinite(value) && value >= 0
    ? value
    : throw new ArgumentException($"'{name}' expects a finite non-negative number, got '{text}'. {UsageText}");

// 读基线里那段人读说明：文件不存在/不是 JSON/没有 note 时返回 null。
// 这是 --update-baseline 的"读-改-写"那一半，别把手工留下的说明冲掉。
static string? ReadNote(string path)
{
    if (File.Exists(path) is false)
        return null;
    try
    {
        return JsonSerializer.Deserialize<BaselineFile>(File.ReadAllText(path), BenchmarkJsonOptions.Read)?.Note;
    }
    catch (JsonException)
    {
        // 现有文件已经坏了：重写它就是修复，不该因为读不出 note 而失败。
        return null;
    }
}

static IReadOnlyList<BaselineProfile> ReadBaseline(string path)
{
    BaselineFile? baseline;
    try
    {
        baseline = JsonSerializer.Deserialize<BaselineFile>(File.ReadAllText(path), BenchmarkJsonOptions.Read);
    }
    catch (JsonException exception)
    {
        throw new InvalidOperationException($"Baseline file is not valid JSON: {path}", exception);
    }

    if (baseline?.Profiles is not { Count: > 0 } profiles)
        throw new InvalidOperationException($"Baseline file carries no profiles: {path} (regenerate it with --update-baseline).");

    // 基线数值也必须有限：手写的 `1e999` 反序列化成 +Infinity，`actual > baseline * (1+pct/100)`
    // 永远为假、那一档永久免检，而整轮照样 exit 0。命令行那条路径已在 ParseAmount 挡过。
    var infinite = profiles.FirstOrDefault(profile => double.IsFinite(profile.BytesPerFrame) is false);
    if (infinite is not null)
        throw new InvalidOperationException($"Baseline file gives profile '{infinite.Name}' a non-finite bytesPerFrame ({infinite.BytesPerFrame}): {path} (regenerate it with --update-baseline).");

    return profiles;
}

// 判定是"相对倍数 + 绝对地板"两条腿：纯百分比在基线为 0 的 5 档上算出 (1+20%)*0 = 0，任何非零
// 读数都算超阈值；只有地板没有倍数，1177 B/frame 那档涨 5 倍也照样绿。依据见 AGENTS.md 的"回归判定"。
static List<string> Compare(
    IReadOnlyList<BaselineProfile> baselineProfiles,
    IReadOnlyList<BenchmarkProfile> actualProfiles,
    IReadOnlyDictionary<string, double> caps,
    double maxRegressionPercent,
    double minAbsoluteBytes)
{
    // 每一档都必须有绝对上限：漏写一档就是留了一个"基线被重新生成后永久隐身"的口子。
    var uncapped = actualProfiles.Select(profile => profile.Name).Where(name => caps.ContainsKey(name) is false).Order(StringComparer.Ordinal).ToArray();
    if (uncapped.Length > 0)
        throw new InvalidOperationException($"profiles without an absolute cap: {string.Join(", ", uncapped)}. Add a cap next to the profile list.");

    var baseline = new Dictionary<string, double>(StringComparer.Ordinal);
    foreach (var profile in baselineProfiles)
    {
        // TryAdd 而不是索引器赋值：重名会让后者静默盖掉前者，而下面的集合比对看不见这种重复。
        if (baseline.TryAdd(profile.Name, profile.BytesPerFrame) is false)
            throw new InvalidOperationException($"Baseline file lists profile '{profile.Name}' more than once: {string.Join(", ", baselineProfiles.Where(item => string.Equals(item.Name, profile.Name, StringComparison.Ordinal)).Select(item => item.BytesPerFrame))}.");
    }

    // profile 集合必须两边完全一致：任一边多出来的档都是"这个门禁盖不到它"，不能静默放过。
    var missing = baseline.Keys.Where(name => actualProfiles.Any(profile => string.Equals(profile.Name, name, StringComparison.Ordinal)) is false).Order(StringComparer.Ordinal).ToArray();
    var added = actualProfiles.Select(profile => profile.Name).Where(name => baseline.ContainsKey(name) is false).Order(StringComparer.Ordinal).ToArray();
    if (missing.Length > 0 || added.Length > 0)
    {
        var detail = string.Join("; ", new[]
        {
            missing.Length > 0 ? $"missing from this run: {string.Join(", ", missing)}" : null,
            added.Length > 0 ? $"not in the baseline: {string.Join(", ", added)}" : null
        }.Where(part => part is not null));
        throw new InvalidOperationException($"Baseline profile set does not match this run ({detail}). Regenerate it with --update-baseline.");
    }

    var failures = new List<string>();
    foreach (var profile in actualProfiles)
    {
        // 所有档都进分配门禁：`scenario decisions` 不按计算时钟展开节点，每帧分配是确定量。
        var value = baseline[profile.Name];
        var overshoot = profile.BytesPerFrame - value;
        if (overshoot > minAbsoluteBytes && profile.BytesPerFrame > value * (1 + maxRegressionPercent / 100))
        {
            var percent = value > 0 ? $"{overshoot / value * 100:F1}% over baseline" : "baseline is 0, so any allocation is a regression";
            failures.Add($"profile '{profile.Name}': baseline {value:F5} B/frame, actual {profile.BytesPerFrame:F5} B/frame, +{overshoot:F5} B/frame ({percent}); gate is +{maxRegressionPercent}% or +{minAbsoluteBytes} B/frame");
        }

        // 绝对上限与基线无关：基线被 --update-baseline 重新生成时，这一条仍然会红。
        var cap = caps[profile.Name];
        if (profile.BytesPerFrame > cap)
            failures.Add($"profile '{profile.Name}': actual {profile.BytesPerFrame:F2} B/frame exceeds the absolute cap {cap:F2} B/frame");

        // 零分配档（cap <= 32）在测量窗口内不允许触发任何 GC（Gen0/1/2 均必须为 0）；其余档不允许触发 Gen2。
        if (cap <= 32 && (profile.Gen0Collections > 0 || profile.Gen1Collections > 0 || profile.Gen2Collections > 0))
            failures.Add($"profile '{profile.Name}': zero-alloc-capped profile (cap {cap:F0} <= 32) triggered GC during measurement (Gen0={profile.Gen0Collections}, Gen1={profile.Gen1Collections}, Gen2={profile.Gen2Collections})");
        else if (profile.Gen2Collections > 0)
            failures.Add($"profile '{profile.Name}': triggered Gen2 GC during measurement (Gen0={profile.Gen0Collections}, Gen1={profile.Gen1Collections}, Gen2={profile.Gen2Collections})");
    }

    return failures;
}

static HarnessRotation NoDecisionRotation(int count) => new(
    Enumerable.Range(0, count).Select(index => new ResolverRegistration($"resolver-{index}", ResolverLane.Ogcd)).ToArray(),
    static _ => ResolverResult.NoDecision);
static Scenario WaitingPlan()
{
    var scheduler = new CombatScheduler(false);
    scheduler.RegisterPlans([PlanDefinition.Create("waiting", PlanKind.Sequence, PlanActivationPolicy.Explicit)
        .WithSteps(Enumerable.Range(0, 30).Select(index => new PlanStepDeclaration($"wait-{index}")))
        .WithCallback((_, _) => PlanStepResult.Wait)]);
    scheduler.RequestPlan(new("waiting", "benchmark"));
    return new(scheduler: scheduler);
}
static Scenario Correlation()
{
    var scheduler = new CombatScheduler(false);
    var scenario = new Scenario(scheduler: scheduler, rotation: new HarnessRotation([new("submit", ResolverLane.Ogcd)], static _ => ResolverResult.Execute(Intent())));
    scenario.Frame();
    scenario.Rotation = null;
    scenario.Harness.Events.Add(new(CombatEventKind.ActionEffect, 7, 10, 101, 1, 1));
    return scenario;
}
static Scenario Reservation()
{
    var scheduler = new CombatScheduler(false);
    var scenario = new Scenario(scheduler: scheduler, rotation: new HarnessRotation([new("submit", ResolverLane.Ogcd)], static _ => ResolverResult.Execute(Intent())));
    scenario.Frame();
    return scenario;
}
static ActionIntent Intent() => new(new("benchmark-action"), ActionKind.Ogcd, ActionLane.Ogcd, AEAssist4.CombatRoutine.Contracts.ActionTarget.Self, Source: "benchmark");
static string Markdown(BenchmarkArtifact artifact, IReadOnlyDictionary<string, double> caps) => $"""
# Combat Execution Benchmark

- UTC: {artifact.Utc:O}
- Runtime: .NET {artifact.Runtime}
- Process: x64
- TieredPGO: {artifact.TieredPgo}
- Server GC: {artifact.ServerGc}
- Warmup: {artifact.WarmupFrames:N0} frames
- Measurement: {artifact.MeasurementFrames:N0} frames

| Profile | B/frame | Cap (B/frame) | GC (0/1/2) | Mean (ns) | p95 (ns) | p99 (ns) | Max (ns) |
|---|---:|---:|---:|---:|---:|---:|---:|
{string.Join(Environment.NewLine, artifact.Profiles.Select(item => $"| {item.Name} | {item.BytesPerFrame:F2} | {CapText(caps, item.Name)} | {item.Gen0Collections}/{item.Gen1Collections}/{item.Gen2Collections} | {item.MeanNanoseconds:F2} | {item.P95Nanoseconds:F2} | {item.P99Nanoseconds:F2} | {item.MaxNanoseconds:F2} |"))}
{HeavySection(artifact.Profiles)}
""";

static string CapText(IReadOnlyDictionary<string, double> caps, string name) => caps.TryGetValue(name, out var cap) ? cap.ToString("F0") : "-";

// 高压帧与判据读数单列一段：p99/max 混进上表会被 idle 帧掩盖，无方案率也不是耗时。
// 只有真报了读数的档才出现；其余留空而不是写 0——0 是一个会被误读的肯定断言。
static string HeavySection(IReadOnlyList<BenchmarkProfile> profiles)
{
    var reported = profiles.Where(profile => profile.HeavyFrames > 0 || profile.NoPlanRate is not null || profile.Note is not null).ToArray();
    if (reported.Length == 0)
        return string.Empty;

    var lines = new List<string>
    {
        string.Empty,
        "## Heavy frames and liveness",
        string.Empty,
        "| Profile | Heavy frames | Heavy p99 (ns) | Heavy max (ns) | No-plan rate | Note |",
        "|---|---:|---:|---:|---:|---:|---|"
    };
    foreach (var item in reported)
    {
        var share = item.Samples > 0 ? item.HeavyFrames / (double)item.Samples : 0;
        var noPlan = item.NoPlanRate is { } rate ? $"{rate:P2}" : "-";
        var note = string.IsNullOrEmpty(item.Note) ? "-" : item.Note.Replace("|", "\\|");
        lines.Add($"| {item.Name} | {item.HeavyFrames:N0} ({share:P2}) | {(item.HeavyFrames > 0 ? item.HeavyP99Nanoseconds.ToString("F2") : "-")} | {(item.HeavyFrames > 0 ? item.HeavyMaxNanoseconds.ToString("F2") : "-")} | {noPlan} | {note} |");
    }

    return string.Join(Environment.NewLine, lines);
}

static string FindAcrRoot()
{
    var directory = new DirectoryInfo(AppContext.BaseDirectory);
    while (directory is not null)
    {
        if (File.Exists(Path.Combine(directory.FullName, "AEAssist.ACR.sln")))
            return directory.FullName;

        var nested = Path.Combine(directory.FullName, "acr", "AEAssist.ACR.sln");
        if (File.Exists(nested))
            return Path.GetDirectoryName(nested)!;

        directory = directory.Parent;
    }

    throw new DirectoryNotFoundException($"AEAssist.ACR.sln not found above {AppContext.BaseDirectory}.");
}

// 缓存基线反序列化配置，避免重复构造 JsonSerializerOptions 元数据缓存。
static class BenchmarkJsonOptions
{
    public static readonly JsonSerializerOptions Read = new() { PropertyNameCaseInsensitive = true };
}

// 最小每帧场景：空帧喂给调度器、空 rotation 不产方案，测调度器自己的每帧开销。
sealed class Scenario : IDisposable
    , IFrameScenario
{
    private readonly Action<CombatFrame> _execute;
    public Scenario(CombatScheduler? scheduler = null, IRotationCallbackHost? rotation = null) { Scheduler = scheduler ?? new CombatScheduler(false); Rotation = rotation; _execute = Execute; }
    public HeadlessCombatHarness Harness { get; } = new();
    public HarnessExecutionHost Host { get; } = new();
    public CombatScheduler Scheduler { get; }
    public IRotationCallbackHost? Rotation { get; set; }
    public void Frame() { Harness.NowMs++; Harness.Publish(_execute); }
    private void Execute(CombatFrame frame) => Scheduler.ExecuteFrame(frame, Harness.OpenState(), Host, Rotation, true, false);
    public void Dispose() => Rotation?.Dispose();
}

// 各类每帧场景的统一口子：只要能推一帧、能释放。
interface IFrameScenario : IDisposable { void Frame(); }

// 帧发布路径的每帧成本：来源只回空表，测发布本身。
sealed class PublisherScenario : IFrameScenario
{
    private readonly CombatFramePublisher _publisher = new(new PublisherSource(), new TargetMemory(), 8, 8, 8, 8, [new ActionSamplerEntry(new("10"), 10, 0, 0, false)], 8);
    public void Frame() => _publisher.TryPublish(static frame => _ = frame.Header.SampledAtMs);
    public void Dispose() { }

    // 仅返回最小有效快照的帧发布基准源，用于隔离测量发布器自身开销。
    internal sealed class PublisherSource : ICombatFrameSnapshotSource
    {
        private long _now;
        public long MonotonicTimeMs => ++_now;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        public PlayerSnapshot? ReadPlayer() => new(7, null, null, default, 0, 100, 100, null, null);
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return true; }
        public int CopyEvents(long start, long end, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Complete, null); return 0; }
        public bool TryReadGauge(out JobGaugePayload gauge) { gauge = default; return false; }
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count) { count = entries.Length; for (var index = 0; index < count; index++) destination[index] = new(entries[index].Key, Availability.Available, entries[index].CanonicalId, entries[index].CanonicalId, true, true, 0, 0, 1, 1, 0, 0, 0, 0, 25, (ActionTargetCompatibility)entries[index].TargetCompatibility); return true; }
    }
}

// 时间轴解释器：装载已编译脚本计划（OnPhaseFrame 条件回调 + 阶段时间命令监听），逐帧推进。
// 稳态应当是 0 B/frame——这条正是 docs/combat-routine-performance.md 的口径。
sealed class TimelineScenario : IFrameScenario
{
    private const string BenchScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts.Bench;

        public sealed class BenchTimelineScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("global");
                plan.AtPhaseTime("global", 10_000_000, windowMs: 1_000)
                    .UseCommand("tick");
                plan.OnPhaseFrame("global")
                    .Run(CheckHpAndDispatch);
            }

            private static void CheckHpAndDispatch(in CombatFrame frame, ITimelineJobContext ctx)
            {
                if (frame.Player.CurrentHp is > 0 && ctx.CombatElapsedMs == long.MaxValue)
                    ctx.InvokeCommand("hotkey.bench");
            }
        }
        """;

    private readonly TimelineInterpreter _interpreter = new();
    private readonly CompiledTimelineScript _compiled;
    private readonly TimelineScriptHost _scriptHost;
    private readonly TimelinePublication _publication;
    private readonly PublisherScenario.PublisherSource _source = new();
    private readonly CombatFramePublisher _publisher;
    private readonly string _cacheDir;
    private bool _loaded;

    public TimelineScenario()
    {
        var owner = AEAssist4.CombatRoutine.PackageSessionKey.Create("timeline-bench");
        _cacheDir = Path.Combine(Path.GetTempPath(), "ae-bench-tl-" + Guid.NewGuid().ToString("N"));
        var source = new TimelineScriptSource("BenchTimelineScript.cs", "BenchTimelineScript.cs", BenchScriptSource);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache([source], _cacheDir);
        if (!compile.Success || compile.Compiled is null)
            throw new InvalidOperationException($"Benchmark timeline script failed to compile: {string.Join("; ", compile.Diagnostics)}");

        _compiled = compile.Compiled;
        var extraction = TimelineScriptPlanExtractor.Extract(_compiled, encounterSchedule: null);
        if (!extraction.Success || extraction.Plan is null)
            throw new InvalidOperationException($"Benchmark timeline plan extraction failed: {string.Join("; ", extraction.Diagnostics)}");

        _scriptHost = new TimelineScriptHost(
            _compiled,
            extraction.Plan,
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(["tick", "hotkey.bench"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal));
        _publication = new(owner, Schedule: null, ScriptPaths: ["BenchTimelineScript.cs"], JobPlan: extraction.Plan, CompiledScript: _compiled);
        _publisher = new CombatFramePublisher(_source, new TargetMemory(), 8, 8, 8, 8, [], 8);
    }

    // 委托缓存在字段里：方法组/捕获 this 的 lambda 每次转换都新建委托对象，会把"稳态零分配"
    // 测歪（其它档用的是编译期缓存的 static lambda）。
    private Action<CombatFrame>? _pass;
    public void Frame()
    {
        if (!_loaded)
        {
            GC.Collect();
            var reason = _interpreter.Publish(_publication, _publication.OwnerSessionKey);
            if (reason != TimelineRejectionReason.None)
                throw new InvalidOperationException($"Benchmark timeline publish rejected: {reason}");
            _loaded = true;
        }
        _pass ??= Pass;
        _publisher.TryPublish(_pass);
    }

    private void Pass(CombatFrame frame)
    {
        var combatFrame = frame with { Encounter = new EncounterSnapshot { InCombat = true } };
        _interpreter.Tick(in combatFrame, null, _scriptHost);
        _ = _interpreter.DrainDispatched().Length;
        _scriptHost.ClearBufferedOutputs();
    }

    public void Dispose()
    {
        _interpreter.Clear();
        _scriptHost.Dispose();
        _compiled.Dispose();
        if (Directory.Exists(_cacheDir))
        {
            try { Directory.Delete(_cacheDir, recursive: true); }
            catch { }
        }
    }
}

// 逐实体几何判定：32 个实体对同一个 AoE 锥逐帧数包含。
sealed class GeometryScenario : IFrameScenario
{
    private readonly AEAssist4.CombatRoutine.Contracts.EntitySnapshot[] _entities = Enumerable.Range(1, 32).Select(index => new AEAssist4.CombatRoutine.Contracts.EntitySnapshot((ulong)index, 1, CombatEntityCategory.Hostile, new(index % 8, 0, index / 8), 1, 0, false, false, null, null, true, true, false, true, 1, 1, 0, 0, null)).ToArray();
    // 形状建在循环外：这一档测的是逐实体的距离/包含判定，不是形状构造。
    private readonly AEAssist4.CombatRoutine.Contracts.AoeCone _cone = new(default, 0, 12, 1.2f);
    public void Frame()
    {
        var count = 0;
        foreach (var entity in _entities)
            if (_cone.Contains(entity)) count++;
        _ = count;
    }
    public void Dispose() { }
}

// 动作表查询：37 条声明（Demo 的规模），每帧把整张表按 key 问一遍。
sealed class ActionLookupScenario : IFrameScenario
{
    private const int ActionCount = 37;
    private readonly CombatFramePublisher _publisher;
    private readonly ActionCatalogKey[] _keys;
    // 委托缓存在字段里：`TryPublish(Query)` 每次调用都会新建一个委托，那 64 B/frame 会盖住想测的东西。
    private readonly Action<CombatFrame> _query;
    private long _sink;

    public ActionLookupScenario()
    {
        _query = Query;
        _keys = Enumerable.Range(0, ActionCount).Select(index => new ActionCatalogKey($"bard-action-{index}")).ToArray();
        _publisher = new CombatFramePublisher(
            new LookupSource(1), new TargetMemory(), 8, 8, 8, 8,
            _keys.Select((key, index) => new ActionSamplerEntry(key, (uint)(index + 1), 0, 0, false)).ToArray(),
            ActionCount);
        // 自检：查询键必须真能命中。问不中就只是在测"未命中路径"，测的不是索引能带来什么。
        var hits = 0;
        _publisher.TryPublish(frame =>
        {
            foreach (var key in _keys)
                if (FrameQuery.Action(frame, key) is not null) hits++;
        });
        if (hits != _keys.Length)
            throw new InvalidOperationException($"action lookup 基准的查询键没命中（{hits}/{_keys.Length}）：声明与查询用的 key 不一致。");
    }

    public void Frame() => _publisher.TryPublish(_query);

    private void Query(CombatFrame frame)
    {
        long sink = 0;
        for (var index = 0; index < _keys.Length; index++)
        {
            if (FrameQuery.Action(frame, _keys[index]) is { } state)
                sink += state.CanonicalId;
        }
        _sink = sink;
    }

    public void Dispose() { }
}

// 状态表查询：512 条条目（容量上限）铺在 8 个战斗对象上、每 4 条共用一个键（共 128 个键），
// 每帧问 31 次（Demo 的调用密度）。问的是槽位 480 起那组——线扫时代价随槽位增长，索引后应当平。
sealed class StatusLookupScenario : IFrameScenario
{
    private const int StatusCapacity = 512;
    private const int QueriesPerFrame = 31;
    private readonly CombatFramePublisher _publisher = new(new LookupSource(StatusCapacity), new TargetMemory(), 8, 8, StatusCapacity, 8, null, 8);
    private readonly (ulong Target, uint Status)[] _keys = Enumerable.Range(0, QueriesPerFrame)
        .Select(index => ((ulong)(1 + index % StatusLayout.TargetsPerGroup), StatusLayout.LastStatusId(StatusCapacity) - (uint)(index % StatusLayout.DuplicatesPerKey)))
        .ToArray();
    // 同上：委托缓存，别让每帧新建委托的分配混进测量。
    private readonly Action<CombatFrame> _query;
    private long _sink;

    public StatusLookupScenario()
    {
        _query = Query;
        // 自检：查询键必须真能命中，否则这两档会静默退化成"全查不中"，测的就不是命中路径了。
        var hits = 0;
        _publisher.TryPublish(frame =>
        {
            foreach (var (target, status) in _keys)
                if (FrameQuery.Status(frame, target, status) is not null) hits++;
        });
        if (hits != _keys.Length)
            throw new InvalidOperationException($"status lookup 基准的查询键没命中（{hits}/{_keys.Length}）：状态表布局与查询键不一致。");
    }

    public void Frame() => _publisher.TryPublish(_query);

    private void Query(CombatFrame frame)
    {
        long sink = 0;
        for (var index = 0; index < _keys.Length; index++)
        {
            var (target, status) = _keys[index];
            if (FrameQuery.Status(frame, target, status) is { } found)
                sink += found.RemainingMs ?? 0;
            // 玩家自身不持有这些状态，这条查询会沿同键链走到底——是最坏路径。
            if (FrameQuery.OwnedStatusRemaining(frame, target, status) is { } remaining)
                sink += remaining;
        }
        _sink = sink;
    }

    public void Dispose() { }
}

// 状态表的构造规则：查询侧与来源侧必须用同一套，否则查询键与表里的键差一个数量级，
// 31 条查询只中 2 条，静默退化成测未命中路径。每组 = TargetsPerGroup 个目标 × DuplicatesPerKey 条同键重复。
static class StatusLayout{
    public const int TargetsPerGroup = 8;
    public const int DuplicatesPerKey = 4;
    private const uint FirstStatusId = 1000;

    public static ulong TargetFor(int index) => (ulong)(1 + index % TargetsPerGroup);
    public static uint StatusFor(int index) => FirstStatusId + (uint)(index / (TargetsPerGroup * DuplicatesPerKey));
    public static uint LastStatusId(int capacity) => StatusFor(capacity - 1);
}

// 这两档共用的最小帧来源：动作表照声明顺序回填，状态表铺满指定条数。
sealed class LookupSource(int statusCount) : ICombatFrameSnapshotSource
{
    private long _now;

    public long MonotonicTimeMs => ++_now;
    public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
    public PlayerSnapshot? ReadPlayer() => new(7, null, null, default, 0, 100, 100, null, null);
    public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return true; }
    public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
    public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
    {
        count = statusCount;
        for (var index = 0; index < statusCount; index++)
        {
            // 施加者取 1..3，与玩家（ObjectId 7）错开：OwnedStatusRemaining 要走完整条同键链才返回 null，
            // 那是最坏路径。
            destination[index] = new StatusSnapshot(StatusLayout.TargetFor(index), StatusLayout.StatusFor(index), (ulong)(index % 3 + 1), 10_000 - index, 1);
        }
        return true;
    }

    public int CopyEvents(long start, long end, Span<CombatEvent> destination, out EventLoss loss)
    {
        loss = new(EventLossKind.Complete, null);
        return 0;
    }

    public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
    {
        count = entries.Length;
        for (var index = 0; index < count; index++)
            destination[index] = new(entries[index].Key, Availability.Available, entries[index].CanonicalId, entries[index].CanonicalId, true, true, 0, 0, 1, 1, 0, 0, 0, 0, 25, (ActionTargetCompatibility)entries[index].TargetCompatibility);
        return true;
    }
}

// 通用全职业决策热路径基准场景：通过生产 IRoutinePackage 冻结循环，按 60 fps GCD 相位驱动
// OnUpdate + 全执行轨 Resolver（经可复用 FrameView，零装箱），单独统计高压 GCD 决策帧延迟与每帧 GC 分配。
sealed class RotationDecisionScenario : IFrameScenario, IScenarioReport, IScenarioFrameClass
{
    private const int GcdFramesPerCycle = 156;
    private readonly HeadlessCombatHarness _harness = new();
    private readonly FrameView _view = new();
    private readonly FrozenRotation _rotation;
    private readonly Action<CombatFrame> _publish;
    private readonly LifecycleContext _lifecycleContext;
    private readonly (ResolverLane Lane, ResolverCallback Handler, IResolverContext Context)[] _resolvers;
    private readonly string[] _resolverKeys;
    private readonly bool _attributeEnabled = Environment.GetEnvironmentVariable("AE4_BENCH_ATTRIBUTE") == "1";
    private readonly long[] _attrResolver;
    private long _attrFrames;
    private long _attrTotal;
    private long _attrPreamble;
    private long _attrView;
    private long _attrUpdate;

    private long _frames;
    private long _heavyCalls;
    private long _heavyNone;
    private long _gcdDecisions;
    private long _ogcdDecisions;
    private bool _heavy;

    private RotationDecisionScenario(
        IRoutinePackage package,
        RotationId rotationId,
        JobId jobId,
        JobRole role,
        JobGaugePayload gauge,
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null)
    {
        _publish = Publish;
        _rotation = package.CreateRotation(rotationId).Freeze();

        var settings = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        if (_rotation.Ui is { } ui)
        {
            foreach (var control in ui.Controls)
                settings[control.Key] = control.DefaultValue;
            foreach (var setting in ui.Settings)
                settings[setting.Key] = setting.DefaultValue;
        }

        var identity = new RotationIdentity(package.PackageId, rotationId);
        var factStore = new RotationFactStore(_rotation.Facts, new TimelineInterpreter());
        _lifecycleContext = new LifecycleContext(1, new InvocationIdentity(identity, InvocationKind.Update, "benchmark"), settings, factStore);
        _resolvers = _rotation.Resolvers
            .Where(registration => registration.Lane is ResolverLane.Always or ResolverLane.Gcd or ResolverLane.Ogcd)
            .Select(registration => (
                registration.Lane,
                _rotation.ResolverHandlers[registration.Key],
                (IResolverContext)new ResolverContext(
                    1,
                    new InvocationIdentity(identity, InvocationKind.Resolver, registration.Key),
                    settings,
                    factStore)))
            .ToArray();
        _resolverKeys = _rotation.Resolvers
            .Where(registration => registration.Lane is ResolverLane.Always or ResolverLane.Gcd or ResolverLane.Ogcd)
            .Select(static registration => registration.Key)
            .ToArray();
        _attrResolver = new long[_resolvers.Length];

        _harness.NowMs = 3_000;
        _harness.ConfigureActions([.. _rotation.ActionCatalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry)]);

        byte level = jobId switch
        {
            JobId.Beastmaster => 50,
            JobId.BlueMage => 80,
            _ => 100,
        };

        _harness.Player = new PlayerSnapshot(
            ObjectId: 1,
            JobId: jobId,
            Level: level,
            PositionYalms: Vector3.Zero,
            FacingRadians: 0,
            CurrentHp: 100_000,
            MaxHp: 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: false,
            InCombat: true,
            CurrentTargetObjectId: 7)
        {
            HitboxRadiusYalms = 0.5f,
            Role = role,
        };
        _harness.Encounter = new EncounterSnapshot(true, 10_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, level);
        _harness.Gauge = gauge;
        _harness.CurrentTarget = new CurrentTargetSnapshot(7);

        _harness.Entities.Clear();
        _harness.Entities.Add(new(
            ObjectId: 1,
            DataId: 1,
            Category: CombatEntityCategory.Friendly,
            PositionYalms: Vector3.Zero,
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: false,
            IsDead: false,
            InCombat: true,
            CurrentHp: 100_000,
            MaxHp: 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            CurrentTargetObjectId: 7));
        _harness.Entities.Add(new(
            ObjectId: 7,
            DataId: 1,
            Category: CombatEntityCategory.Hostile,
            PositionYalms: new Vector3(0, 0, 2.5f),
            HitboxRadiusYalms: 0.5f,
            FacingRadians: 0,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsTargetable: true,
            IsHostile: true,
            IsDead: false,
            InCombat: true,
            CurrentHp: 1_000_000,
            MaxHp: 1_000_000,
            CurrentMp: 0,
            MaxMp: 0,
            CurrentTargetObjectId: 1) { IsBoss = true });

        _harness.Party.Clear();
        if (party is { Length: > 0 })
        {
            foreach (var member in party)
            {
                _harness.Party.Add(member);
                _harness.Entities.Add(new(
                    ObjectId: member.ObjectId,
                    DataId: (uint)member.ObjectId,
                    Category: CombatEntityCategory.PartyMember,
                    PositionYalms: member.PositionYalms,
                    HitboxRadiusYalms: member.HitboxRadiusYalms ?? 0.5f,
                    FacingRadians: 0,
                    IsMoving: false,
                    IsCasting: false,
                    CastActionId: null,
                    CastRemainingMs: null,
                    IsTargetable: true,
                    IsHostile: false,
                    IsDead: member.IsDead == true,
                    InCombat: true,
                    CurrentHp: member.CurrentHp,
                    MaxHp: member.MaxHp,
                    CurrentMp: member.CurrentMp,
                    MaxMp: member.MaxMp,
                    CurrentTargetObjectId: 7));
            }
        }

        _harness.Statuses.Clear();
        if (statuses is { Length: > 0 })
            _harness.Statuses.AddRange(statuses);

        _rotation.Enter?.Invoke(_lifecycleContext);
    }

    public static RotationDecisionScenario Bard() => new(
        new BardAiPackageEntry(),
        new RotationId(BardAiRotationEntry.RotationId),
        JobId.Bard,
        JobRole.RangedDps,
        new JobGaugePayload(JobGaugeKind.Bard, 1, new BardGauge(
            BardSong.WanderersMinuet, 30_000, 2, 80, BardCoda.Wanderer, BardCoda.None, BardCoda.None)));

    public static RotationDecisionScenario Machinist() => new(
        new MachinistPackageEntry(),
        new RotationId("ai.mch"),
        JobId.Machinist,
        JobRole.RangedDps,
        new JobGaugePayload(JobGaugeKind.Machinist, 1, null) { Machinist = new(50, 50, false, false, 0, 0, 0) });

    public static RotationDecisionScenario Pictomancer() => new(
        new PictomancerPackageEntry(),
        new RotationId("ai.pct"),
        JobId.Pictomancer,
        JobRole.MagicDps,
        new JobGaugePayload(JobGaugeKind.Pictomancer, 1, null)
        {
            Pictomancer = new PictomancerGauge(
                50, 2,
                PictomancerCanvasFlags.Pom | PictomancerCanvasFlags.Weapon | PictomancerCanvasFlags.Landscape,
                PictomancerCreatureFlags.MooglePortrait)
        });

    public static RotationDecisionScenario WhiteMage() => new(
        new WhiteMagePackageEntry(),
        new RotationId("ai.whm"),
        JobId.WhiteMage,
        JobRole.Healer,
        new JobGaugePayload(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(2, 1, 10_000) },
        [
            new(2, 20, JobId.Paladin, 100, 62_000, 100_000, 10_000, 10_000, false)
            { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(4, 0, 0), Role = JobRole.Tank },
            new(3, 21, JobId.Monk, 100, 64_000, 100_000, 10_000, 10_000, false)
            { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(5, 0, 0), Role = JobRole.MeleeDps },
            new(4, 22, JobId.Bard, 100, 82_000, 100_000, 10_000, 10_000, false)
            { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(6, 0, 0), Role = JobRole.RangedDps },
        ]);

    public static RotationDecisionScenario Warrior() => new(
        new WarriorPackageEntry(),
        new RotationId("ai.war"),
        JobId.Warrior,
        JobRole.Tank,
        new JobGaugePayload(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) },
        statuses: [new StatusSnapshot(1, 2677, 1, 25_000, 1)]);

    public static RotationDecisionScenario Paladin() => FromPackage(
        new AEAssist.ACR.PaladinAI.PaladinPackageEntry(),
        JobId.Paladin,
        JobRole.Tank,
        CreateGauge(JobId.Paladin, (0, 100)));

    public static RotationDecisionScenario DarkKnight() => FromPackage(
        new AEAssist.ACR.DarkKnightAI.DarkKnightPackageEntry(),
        JobId.DarkKnight,
        JobRole.Tank,
        CreateGauge(JobId.DarkKnight, (0, 50), (2, 30_000)));

    public static RotationDecisionScenario Gunbreaker() => FromPackage(
        new AEAssist.ACR.GunbreakerAI.GunbreakerPackageEntry(),
        JobId.Gunbreaker,
        JobRole.Tank,
        CreateGauge(JobId.Gunbreaker, (0, 3)));

    public static RotationDecisionScenario Scholar() => FromPackage(
        new AEAssist.ACR.ScholarAI.ScholarPackageEntry(),
        JobId.Scholar,
        JobRole.Healer,
        new JobGaugePayload(JobGaugeKind.Scholar, 1, null)
        {
            Scholar = new ScholarGauge(2, 50, 0, ScholarDismissedFairy.None) { HasPet = true }
        },
        HealerParty());

    public static RotationDecisionScenario Astrologian() => FromPackage(
        new AEAssist.ACR.AstrologianAI.AstrologianPackageEntry(),
        JobId.Astrologian,
        JobRole.Healer,
        CreateGauge(JobId.Astrologian, (0, 1)),
        HealerParty());

    public static RotationDecisionScenario Sage() => FromPackage(
        new AEAssist.ACR.SageAI.SagePackageEntry(),
        JobId.Sage,
        JobRole.Healer,
        CreateGauge(JobId.Sage, (0, 2), (1, 1)),
        HealerParty());

    public static RotationDecisionScenario Dancer() => FromPackage(
        new AEAssist.ACR.DancerAI.DancerPackageEntry(),
        JobId.Dancer,
        JobRole.RangedDps,
        CreateGauge(JobId.Dancer, (0, 50), (1, 2)));

    public static RotationDecisionScenario BlackMage() => FromPackage(
        new AEAssist.ACR.BlackMageAI.BlackMagePackageEntry(),
        JobId.BlackMage,
        JobRole.MagicDps,
        CreateGauge(JobId.BlackMage, (0, 2), (2, 3), (3, 3)));

    public static RotationDecisionScenario Summoner() => FromPackage(
        new AEAssist.ACR.SummonerAI.SummonerPackageEntry(),
        JobId.Summoner,
        JobRole.MagicDps,
        CreateGauge(JobId.Summoner, (0, 2), (2, 2)));

    public static RotationDecisionScenario RedMage() => FromPackage(
        new AEAssist.ACR.RedMageAI.RedMagePackageEntry(),
        JobId.RedMage,
        JobRole.MagicDps,
        CreateGauge(JobId.RedMage, (0, 55), (1, 55)));

    public static RotationDecisionScenario Monk() => FromPackage(
        new AEAssist.ACR.MonkAI.MonkPackageEntry(),
        JobId.Monk,
        JobRole.MeleeDps,
        CreateGauge(JobId.Monk, (0, 5), (5, 1), (6, 1), (7, 1)));

    public static RotationDecisionScenario Dragoon() => FromPackage(
        new AEAssist.ACR.DragoonAI.DragoonPackageEntry(),
        JobId.Dragoon,
        JobRole.MeleeDps,
        CreateGauge(JobId.Dragoon, (0, 2), (1, 2)));

    public static RotationDecisionScenario Ninja() => FromPackage(
        new AEAssist.ACR.NinjaAI.NinjaPackageEntry(),
        JobId.Ninja,
        JobRole.MeleeDps,
        CreateGauge(JobId.Ninja, (0, 50)));

    public static RotationDecisionScenario Samurai() => FromPackage(
        new AEAssist.ACR.SamuraiAI.SamuraiPackageEntry(),
        JobId.Samurai,
        JobRole.MeleeDps,
        CreateGauge(JobId.Samurai, (0, 50), (1, 3)));

    public static RotationDecisionScenario Reaper() => FromPackage(
        new AEAssist.ACR.ReaperAI.ReaperPackageEntry(),
        JobId.Reaper,
        JobRole.MeleeDps,
        CreateGauge(JobId.Reaper, (0, 50), (1, 50)));

    public static RotationDecisionScenario Viper() => FromPackage(
        new AEAssist.ACR.ViperAI.ViperPackageEntry(),
        JobId.Viper,
        JobRole.MeleeDps,
        CreateGauge(JobId.Viper, (0, 2), (1, 50)));

    public static RotationDecisionScenario BlueMage() => FromPackage(
        new AEAssist.ACR.BlueMageAI.BlueMagePackageEntry(),
        JobId.BlueMage,
        JobRole.MagicDps,
        CreateGauge(JobId.BlueMage));

    public static RotationDecisionScenario Beastmaster() => FromPackage(
        new AEAssist.ACR.BeastmasterAI.BeastmasterPackageEntry(),
        JobId.Beastmaster,
        JobRole.MeleeDps,
        CreateGauge(JobId.Beastmaster, (0, 120), (1, 120), (2, 1)));

    private static RotationDecisionScenario FromPackage(
        IRoutinePackage package,
        JobId jobId,
        JobRole role,
        JobGaugePayload gauge,
        PartyMemberSnapshot[]? party = null,
        StatusSnapshot[]? statuses = null) =>
        new(package, package.GetRotations()[0].RotationId, jobId, role, gauge, party, statuses);

    private static JobGaugePayload CreateGauge(JobId jobId, params (int Slot, int Value)[] fields)
    {
        var model = JobCatalog.For(jobId)!.World.CreateGaugeModel();
        foreach (var (slot, value) in fields)
            model.TryWriteCustomField((byte)slot, value);
        return model.GetPayload();
    }

    private static PartyMemberSnapshot[] HealerParty() =>
    [
        new(2, 20, JobId.Paladin, 100, 62_000, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(4, 0, 0), Role = JobRole.Tank },
        new(3, 21, JobId.Monk, 100, 64_000, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(5, 0, 0), Role = JobRole.MeleeDps },
        new(4, 22, JobId.Bard, 100, 82_000, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(6, 0, 0), Role = JobRole.RangedDps },
    ];

    public bool IsHeavyFrame => _heavy;

    public double? NoPlanRate => _heavyCalls == 0 ? null : _heavyNone / (double)_heavyCalls;

    public string? Note => $"calls={_heavyCalls}, gcd={_gcdDecisions}, ogcd={_ogcdDecisions}, none={_heavyNone}";

    public void Frame()
    {
        _frames++;
        _harness.NowMs += 16;
        var before = _attributeEnabled ? GC.GetAllocatedBytesForCurrentThread() : 0;
        if (_harness.Publish(_publish) is false)
            throw new InvalidOperationException($"the benchmark harness refused to publish frame {_frames}.");
        if (_attributeEnabled)
            _attrTotal += GC.GetAllocatedBytesForCurrentThread() - before;
    }

    private void Publish(CombatFrame frame)
    {
        var attribute = _attributeEnabled;
        var before = attribute ? GC.GetAllocatedBytesForCurrentThread() : 0;
        var phase = _frames % GcdFramesPerCycle;
        _heavy = phase == 0;
        var ready = frame with
        {
            ExecutionWindow = frame.ExecutionWindow with
            {
                GcdCycle = _frames / GcdFramesPerCycle,
                GcdDurationMs = 2_500,
                GcdRemainingMs = _heavy ? 0 : 2_500 - (phase * 16),
                GcdQueueOpenMs = 0,
                AnimationLockRemainingMs = 0,
                EstimatedLatencyMs = 0,
                SafetyMarginMs = 0,
                WeaveLockBudgetMs = 600,
                WeavesThatFit = 2,
                AllowedWeaves = 2,
                ConfirmedWeaveCount = 0,
                SubmittedWeaveReservations = 0,
                SubmittedReservations = 0,
                RemainingWeaveCapacity = 2,
                CanSubmitGcd = _heavy,
                OgcdQueueOpen = true,
                CanSubmitOgcd = true,
                SecondHalfOpen = false,
                ClosedForCycle = false,
            },
        };
        if (attribute)
        {
            var now = GC.GetAllocatedBytesForCurrentThread();
            _attrPreamble += now - before;
            before = now;
        }
        _view.Update(in ready);
        if (attribute)
        {
            var now = GC.GetAllocatedBytesForCurrentThread();
            _attrView += now - before;
            before = now;
        }
        _rotation.Update?.Invoke(_view, _lifecycleContext);
        if (attribute)
        {
            var now = GC.GetAllocatedBytesForCurrentThread();
            _attrUpdate += now - before;
            before = now;
        }

        var decidedGcd = false;
        var decidedOgcd = false;
        for (var index = 0; index < _resolvers.Length; index++)
        {
            var (lane, handler, context) = _resolvers[index];
            if (lane == ResolverLane.Gcd && !_heavy)
                continue;
            if (attribute)
                before = GC.GetAllocatedBytesForCurrentThread();
            var outcome = handler(_view, context).Outcome;
            if (attribute)
                _attrResolver[index] += GC.GetAllocatedBytesForCurrentThread() - before;
            if (outcome != ResolverOutcome.Execute)
                continue;
            if (lane == ResolverLane.Gcd)
                decidedGcd = true;
            else
                decidedOgcd = true;
        }

        if (_heavy)
        {
            _heavyCalls++;
            if (decidedGcd)
                _gcdDecisions++;
            else
                _heavyNone++;
        }

        if (decidedOgcd)
            _ogcdDecisions++;
        if (attribute)
            _attrFrames++;
    }

    // 分配归因（AE4_BENCH_ATTRIBUTE=1，仅探索用）：按帧阶段累计测量窗口内的当前线程分配。
    public void ResetAttribution()
    {
        if (!_attributeEnabled)
            return;
        _attrFrames = 0;
        _attrTotal = 0;
        _attrPreamble = 0;
        _attrView = 0;
        _attrUpdate = 0;
        Array.Clear(_attrResolver, 0, _attrResolver.Length);
    }

    public void PrintAttribution(string name)
    {
        if (!_attributeEnabled || _attrFrames == 0)
            return;
        var frames = (double)_attrFrames;
        long resolverSum = 0;
        foreach (var bytes in _attrResolver)
            resolverSum += bytes;
        var other = _attrTotal - _attrPreamble - _attrView - _attrUpdate - resolverSum;
        Console.WriteLine($"[attr] {name}: total={_attrTotal / frames:F2} B/frame preamble={_attrPreamble / frames:F2} view={_attrView / frames:F2} update={_attrUpdate / frames:F2} other={other / frames:F2}");
        for (var index = 0; index < _resolvers.Length; index++)
            if (_attrResolver[index] > 0)
                Console.WriteLine($"[attr]   {_resolverKeys[index]}={_attrResolver[index] / frames:F2} B/frame");
    }

    public void Dispose()
    {
        _rotation.Dispose?.Invoke();
        _rotation.ClearDelegates();
    }
}

/// <summary>高密度多目标与八人团本综合压测场景：8名队友、8个敌对实体、≥32条状态与活跃时间轴，每帧零堆分配驱动AoeTargeting、Mitigation、OnUpdate与全执行轨决策。</summary>
sealed class HighDensityRaidScenario : IFrameScenario, IScenarioReport, IScenarioFrameClass
{
    private const int GcdFramesPerCycle = 156;
    private const ulong BossObjectId = 101;
    private readonly HeadlessCombatHarness _harness = new();
    private readonly FrameView _view = new();
    private readonly ICombatRoutinePackageHost? _packageHost;
    private readonly FrozenRotation _rotation;
    private readonly Action<CombatFrame> _publish;
    private readonly LifecycleContext _lifecycleContext;
    private readonly ResolverContext _callbackContext;
    private readonly (ResolverLane Lane, ResolverCallback Handler, IResolverContext Context)[] _resolvers;
    private readonly AoeTargetCandidate[] _aoeCandidates;
    private readonly EntitySnapshot[] _aoeEnemies;
    private readonly EntitySnapshot[] _aoeExcluded = [];
    private readonly AoeTargetingContext _aoeContext;

    private long _frames;
    private long _heavyCalls;
    private long _heavyNone;
    private long _gcdDecisions;
    private long _ogcdDecisions;
    private bool _heavy;

    private HighDensityRaidScenario(
        IRoutinePackage package,
        RotationId rotationId,
        JobId jobId,
        JobRole role,
        JobGaugePayload gauge,
        PartyMemberSnapshot[] party,
        EntitySnapshot[] enemies,
        StatusSnapshot[] statuses)
    {
        _publish = Publish;

        var timeline = new StaticTimeline(BuildActiveSchedule());
        if (package is ICombatRoutinePackageHost packageHost)
        {
            _packageHost = packageHost;
            packageHost.Start(new BenchmarkHostAbilities(timeline));
        }

        _rotation = package.CreateRotation(rotationId).Freeze();

        var settings = new Dictionary<string, SettingValue>(StringComparer.Ordinal);
        if (_rotation.Ui is { } ui)
        {
            foreach (var control in ui.Controls)
                settings[control.Key] = control.DefaultValue;
            foreach (var setting in ui.Settings)
                settings[setting.Key] = setting.DefaultValue;
        }

        var identity = new RotationIdentity(package.PackageId, rotationId);
        var factStore = new RotationFactStore(_rotation.Facts, new TimelineInterpreter());
        _lifecycleContext = new LifecycleContext(1, new InvocationIdentity(identity, InvocationKind.Update, "benchmark-raid"), settings, factStore);
        _callbackContext = new ResolverContext(1, new InvocationIdentity(identity, InvocationKind.Resolver, "benchmark-raid-cb"), settings, factStore);
        _resolvers = _rotation.Resolvers
            .Where(registration => registration.Lane is ResolverLane.Always or ResolverLane.Gcd or ResolverLane.Ogcd)
            .Select(registration => (
                registration.Lane,
                _rotation.ResolverHandlers[registration.Key],
                (IResolverContext)new ResolverContext(
                    1,
                    new InvocationIdentity(identity, InvocationKind.Resolver, registration.Key),
                    settings,
                    factStore)))
            .ToArray();

        _harness.NowMs = 15_000;
        _harness.ConfigureActions([.. _rotation.ActionCatalog.Entries.Select(ActionSamplerEntry.FromCatalogEntry)]);

        var selfMember = party[0];
        _harness.Player = new PlayerSnapshot(
            ObjectId: selfMember.ObjectId,
            JobId: jobId,
            Level: 100,
            PositionYalms: selfMember.PositionYalms ?? Vector3.Zero,
            FacingRadians: 0,
            CurrentHp: selfMember.CurrentHp ?? 100_000,
            MaxHp: selfMember.MaxHp ?? 100_000,
            CurrentMp: 10_000,
            MaxMp: 10_000,
            IsMoving: false,
            IsCasting: false,
            CastActionId: null,
            CastRemainingMs: null,
            IsDead: false,
            InCombat: true,
            CurrentTargetObjectId: BossObjectId)
        {
            HitboxRadiusYalms = 0.5f,
            Role = role,
        };
        _harness.Encounter = new EncounterSnapshot(true, 15_000, null, 1, 1, DutyState.InProgress, 1, false, false, false, 100)
        {
            InBossBattle = true
        };
        _harness.Gauge = gauge;
        _harness.CurrentTarget = new CurrentTargetSnapshot(BossObjectId);

        _harness.Party.Clear();
        _harness.Entities.Clear();
        for (var index = 0; index < party.Length; index++)
        {
            var member = party[index];
            _harness.Party.Add(member);
            _harness.Entities.Add(new(
                ObjectId: member.ObjectId,
                DataId: (uint)member.ObjectId,
                Category: index == 0 ? CombatEntityCategory.Friendly : CombatEntityCategory.PartyMember,
                PositionYalms: member.PositionYalms ?? Vector3.Zero,
                HitboxRadiusYalms: member.HitboxRadiusYalms ?? 0.5f,
                FacingRadians: 0,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: false,
                IsDead: member.IsDead == true,
                InCombat: true,
                CurrentHp: member.CurrentHp,
                MaxHp: member.MaxHp,
                CurrentMp: member.CurrentMp,
                MaxMp: member.MaxMp,
                CurrentTargetObjectId: BossObjectId));
        }

        _aoeEnemies = enemies;
        _aoeCandidates = new AoeTargetCandidate[enemies.Length];
        for (var index = 0; index < enemies.Length; index++)
        {
            _harness.Entities.Add(enemies[index]);
            _aoeCandidates[index] = new AoeTargetCandidate(enemies[index], 100.0 - index);
        }
        _aoeContext = new AoeTargetingContext(_aoeCandidates, _aoeEnemies, _aoeExcluded, BossObjectId);

        _harness.Statuses.Clear();
        _harness.Statuses.AddRange(statuses);

        _rotation.Enter?.Invoke(_lifecycleContext);
    }

    /// <summary>多目标AoE选敌与减伤高负载压测档（BlackMage + 8队友 + 8敌对 + 36状态 + 活跃时间轴）。</summary>
    public static HighDensityRaidScenario BlackMageMultiTarget()
    {
        var model = JobCatalog.For(JobId.BlackMage)!.World.CreateGaugeModel();
        model.TryWriteCustomField(0, 2);
        model.TryWriteCustomField(2, 3);
        model.TryWriteCustomField(3, 3);

        var party = BuildEightParty(JobId.BlackMage, JobRole.MagicDps, injured: false);
        var enemies = BuildEightEnemies();
        var statuses = BuildDenseStatuses(includeHealerAuras: false);
        return new(
            new AEAssist.ACR.BlackMageAI.BlackMagePackageEntry(),
            new RotationId("ai.blm"),
            JobId.BlackMage,
            JobRole.MagicDps,
            model.GetPayload(),
            party,
            enemies,
            statuses);
    }

    /// <summary>八人小队治疗与团辅减伤决策压测档（Scholar + 8带伤队友 + 8敌对 + 36状态 + 活跃时间轴）。</summary>
    public static HighDensityRaidScenario ScholarEightParty()
    {
        var gauge = new JobGaugePayload(JobGaugeKind.Scholar, 1, null)
        {
            Scholar = new ScholarGauge(2, 50, 0, ScholarDismissedFairy.None) { HasPet = true }
        };

        var party = BuildEightParty(JobId.Scholar, JobRole.Healer, injured: true);
        var enemies = BuildEightEnemies();
        var statuses = BuildDenseStatuses(includeHealerAuras: true);
        return new(
            new AEAssist.ACR.ScholarAI.ScholarPackageEntry(),
            new RotationId("ai.sch"),
            JobId.Scholar,
            JobRole.Healer,
            gauge,
            party,
            enemies,
            statuses);
    }

    public bool IsHeavyFrame => _heavy;

    public double? NoPlanRate => _heavyCalls == 0 ? null : _heavyNone / (double)_heavyCalls;

    public string? Note => $"calls={_heavyCalls}, gcd={_gcdDecisions}, ogcd={_ogcdDecisions}, none={_heavyNone}";

    public void Frame()
    {
        _frames++;
        _harness.NowMs += 16;
        if (_harness.Publish(_publish) is false)
            throw new InvalidOperationException($"the high-density benchmark harness refused to publish frame {_frames}.");
    }

    private void Publish(CombatFrame frame)
    {
        var phase = _frames % GcdFramesPerCycle;
        _heavy = phase == 0;
        var ready = frame with
        {
            AutoMitigationEnabled = true,
            ExecutionWindow = frame.ExecutionWindow with
            {
                GcdCycle = _frames / GcdFramesPerCycle,
                GcdDurationMs = 2_500,
                GcdRemainingMs = _heavy ? 0 : 2_500 - (phase * 16),
                GcdQueueOpenMs = 0,
                AnimationLockRemainingMs = 0,
                EstimatedLatencyMs = 0,
                SafetyMarginMs = 0,
                WeaveLockBudgetMs = 600,
                WeavesThatFit = 2,
                AllowedWeaves = 2,
                ConfirmedWeaveCount = 0,
                SubmittedWeaveReservations = 0,
                SubmittedReservations = 0,
                RemainingWeaveCapacity = 2,
                CanSubmitGcd = _heavy,
                OgcdQueueOpen = true,
                CanSubmitOgcd = true,
                SecondHalfOpen = false,
                ClosedForCycle = false,
            },
        };
        _view.Update(in ready);
        _rotation.Update?.Invoke(_view, _lifecycleContext);

        if (_rotation.AoeTargeting is { } aoeTargeting)
        {
            var decision = aoeTargeting(_view, _callbackContext, _aoeContext);
            ready = ready with { AoeTargeting = decision };
            _view.Update(in ready);
        }

        if (_rotation.Mitigation is { } mitigation)
        {
            var request = new MitigationRequest(BossObjectId, 1001u, ready.Header.SampledAtMs + 2_500)
            {
                MarkerKind = DamageMarkerKind.Stack,
                MarkerTargetObjectId = 2,
                Severity = TimelineEventSeverity.High
            };
            _ = mitigation(_view, _callbackContext, request);
        }

        var decidedGcd = false;
        var decidedOgcd = false;
        for (var index = 0; index < _resolvers.Length; index++)
        {
            var (lane, handler, context) = _resolvers[index];
            if (lane == ResolverLane.Gcd && !_heavy)
                continue;
            var outcome = handler(_view, context).Outcome;
            if (outcome != ResolverOutcome.Execute)
                continue;
            if (lane == ResolverLane.Gcd)
                decidedGcd = true;
            else
                decidedOgcd = true;
        }

        if (_heavy)
        {
            _heavyCalls++;
            if (decidedGcd)
                _gcdDecisions++;
            else
                _heavyNone++;
        }

        if (decidedOgcd)
            _ogcdDecisions++;
    }

    public void Dispose()
    {
        _rotation.Dispose?.Invoke();
        _rotation.ClearDelegates();
        _packageHost?.Stop();
    }

    private static PartyMemberSnapshot[] BuildEightParty(JobId selfJob, JobRole selfRole, bool injured) =>
    [
        new(1, 1, selfJob, 100, injured ? 88_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = Vector3.Zero, Role = selfRole },
        new(2, 2, JobId.Paladin, 100, injured ? 58_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(2, 0, 1), Role = JobRole.Tank },
        new(3, 3, JobId.Warrior, 100, injured ? 72_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(2, 0, -1), Role = JobRole.Tank },
        new(4, 4, JobId.WhiteMage, 100, injured ? 78_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(-2, 0, 1), Role = JobRole.Healer },
        new(5, 5, JobId.Monk, 100, injured ? 64_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(3, 0, 0), Role = JobRole.MeleeDps },
        new(6, 6, JobId.Dragoon, 100, injured ? 68_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(3, 0, 2), Role = JobRole.MeleeDps },
        new(7, 7, JobId.Bard, 100, injured ? 76_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(-3, 0, -2), Role = JobRole.RangedDps },
        new(8, 8, JobId.RedMage, 100, injured ? 82_000u : 100_000u, 100_000, 10_000, 10_000, false)
        { IsTargetable = true, HitboxRadiusYalms = 0.5f, PositionYalms = new Vector3(-4, 0, 1), Role = JobRole.MagicDps },
    ];

    private static EntitySnapshot[] BuildEightEnemies()
    {
        var enemies = new EntitySnapshot[8];
        for (var index = 0; index < enemies.Length; index++)
        {
            var id = BossObjectId + (ulong)index;
            enemies[index] = new EntitySnapshot(
                ObjectId: id,
                DataId: (uint)(1000 + index),
                Category: CombatEntityCategory.Hostile,
                PositionYalms: new Vector3(5f + (index % 3) * 1.2f, 0f, (index / 3 - 1) * 1.2f),
                HitboxRadiusYalms: 0.5f,
                FacingRadians: 0f,
                IsMoving: false,
                IsCasting: false,
                CastActionId: null,
                CastRemainingMs: null,
                IsTargetable: true,
                IsHostile: true,
                IsDead: false,
                InCombat: true,
                CurrentHp: 1_000_000,
                MaxHp: 1_000_000,
                CurrentMp: 0,
                MaxMp: 0,
                CurrentTargetObjectId: 2)
            {
                IsBoss = index == 0
            };
        }
        return enemies;
    }

    private static StatusSnapshot[] BuildDenseStatuses(bool includeHealerAuras)
    {
        var statuses = new List<StatusSnapshot>(36);
        for (ulong member = 1; member <= 8; member++)
        {
            // 每名队友挂载 2 条常驻团辅/热键监控类状态（共 16 条），测试高密度状态表查询。
            statuses.Add(new StatusSnapshot(member, 1878u, 7, 14_000, 1)); // Divination
            statuses.Add(new StatusSnapshot(member, includeHealerAuras ? 150u : 786u, 6, 12_000, 1)); // MedicaII / BattleLitany
        }
        for (ulong enemy = BossObjectId; enemy < BossObjectId + 8; enemy++)
        {
            // 每个敌对目标挂载 2 条减益/DoT 状态（共 16 条）。
            statuses.Add(new StatusSnapshot(enemy, 3871u, 1, 18_000, 1)); // HighThunder
            statuses.Add(new StatusSnapshot(enemy, 1221u, 8, 12_000, 1)); // ChainStratagem
        }
        // 额外 4 条玩家自身状态，总计 36 条（>= 32）。
        statuses.Add(new StatusSnapshot(1, 3685u, 8, 15_000, 1));
        statuses.Add(new StatusSnapshot(1, 1185u, 4, 10_000, 1));
        statuses.Add(new StatusSnapshot(1, 2599u, 5, 16_000, 1));
        statuses.Add(new StatusSnapshot(1, 3008u, 2, 10_000, 1));
        return [.. statuses];
    }

    private static TimelineSchedule BuildActiveSchedule() => new(
        lengthMs: 300_000,
        segments: [new TimelineSegment(120_000, 128_000, TimelineWindowFlags.Untargetable)],
        dotBlacklist: [new TimelineDotBlacklistEntry(9999u, "bench-blacklist")],
        targets: [new TimelineTarget("boss", 1000u, TimelineTargetRole.Focus, 0, 300_000, [])],
        burstWindows: [new TimelineBurstWindow(0, 25_000, TimelineBurstMode.Allowed), new TimelineBurstWindow(130_000, 155_000, TimelineBurstMode.Allowed)],
        events: [new TimelineEncounterEvent("raidwide", 100, 9002u, "Raidwide", 17_000, 18_000, TimelineEncounterEventKind.Raidwide, TimelineDamageType.Magical, TimelineEventSeverity.High)]);

    private sealed class StaticTimeline(TimelineSchedule current) : ICombatTimeline
    {
        public TimelineSchedule? Current => current;
        public TimelinePhaseState PhaseState => default;
    }

    private sealed class BenchmarkHostAbilities(ICombatTimeline timeline) : ICombatRoutineHostAbilities
    {
        public ICombatRoutineHostServices Services { get; } = new HostServices(timeline);
        public IChatCommandHost Commands { get; } = new NoopCommands();
        public IInterPluginHost Ipc { get; } = new NoopIpc();
        public IGameChatHost Chat { get; } = new NoopChat();
        public IGameLogHost Log { get; } = new NoopLog();

        private sealed class HostServices(ICombatTimeline timeline) : ICombatRoutineHostServices
        {
            public T? Get<T>() where T : class => typeof(T) == typeof(ICombatTimeline) ? timeline as T : null;
            public object? Get(Type serviceType) => serviceType == typeof(ICombatTimeline) ? timeline : null;
        }

        private sealed class NoopCommands : IChatCommandHost
        {
            public ChatCommandRegistration Register(string command, ChatCommandHandler handler) => new NoopRegistration(command);
            public void Unregister(string command) { }

            private sealed class NoopRegistration(string command) : ChatCommandRegistration
            {
                public override string Command => command;
                public override void Dispose() { }
            }
        }

        private sealed class NoopIpc : IInterPluginHost
        {
            public IpcSubscription Subscribe(string channel, IpcMessageHandler handler) => new NoopSubscription(channel);
            public void Unsubscribe(IpcSubscription subscription) { }
            public void Send(string channel, string message) { }

            private sealed class NoopSubscription(string channel) : IpcSubscription
            {
                public override string Channel => channel;
                public override void Dispose() { }
            }
        }

        private sealed class NoopChat : IGameChatHost
        {
            public void Print(string message) { }
            public void ShowError(string message) { }
            public void ShowToast(string message) { }
        }

        private sealed class NoopLog : IGameLogHost
        {
            public void Debug(string message) { }
            public void Info(string message) { }
            public void Warning(string message) { }
            public void Error(string message) { }
        }
    }
}

// 优先级请求替换路径：同一模板每帧提交两次，测替换与合并的开销。
sealed class ReplacementScenario : IFrameScenario
{
    private readonly CombatScheduler _scheduler = new(false);
    private readonly HeadlessCombatHarness _harness = new();
    private readonly HarnessExecutionHost _host = new();
    private readonly ReplacementRotation _rotation = new();
    private readonly PriorityRequestTemplate _template = new("benchmark", new("benchmark-action"), ActionLane.Ogcd, PriorityClass.High, 1, AEAssist4.CombatRoutine.Contracts.ActionTarget.Self, WeaveTiming.Asap, 1000, null, "replace", PriorityInterruptionPolicy.PreservePlan);
    public ReplacementScenario() => _scheduler.InstallPublication(_rotation);
    public void Frame()
    {
        _harness.NowMs++;
        _harness.Publish(frame =>
        {
            var source = new InvocationIdentity(_rotation.Identity, InvocationKind.PriorityRequestSource, "benchmark");
            _scheduler.SubmitPriorityRequest(_template, _rotation.SessionKey, _scheduler.Epoch, source, frame, _host, _rotation);
            _scheduler.SubmitPriorityRequest(_template, _rotation.SessionKey, _scheduler.Epoch, source, frame, _host, _rotation);
        });
    }
    public void Dispose() => _scheduler.UnloadPublication();

    private sealed class ReplacementRotation : IRotationCallbackHost
    {
        public string Name => "replacement";
        public string Author => "benchmark";
        public string Kind => "Combat";
        public IReadOnlyList<JobId> SupportedJobs => [JobId.Bard];
        public int MinLevel => 1;
        public int MaxLevel => 100;
        public IReadOnlyList<ResolverRegistration> ResolverRegistrations => [new("none", ResolverLane.Always)];
        public IReadOnlyList<PlanDefinition> Plans => [];
        public IReadOnlyList<Command> NamedCommands => [];
        public PackageSessionKey SessionKey { get; } = PackageSessionKey.Create("benchmark");
        public RotationIdentity Identity { get; } = new(new("benchmark"), new("replacement"));
        public ActionCatalog ActionCatalog { get; } = new([new(new("benchmark-action"), ActionKind.Ogcd, 10, ActionTargetCompatibility.Self, false)]);
        public TimelinePublication? Timeline => null;
        public IReadOnlyList<ICustomUiTab> CustomUiTabs => [];
        public IReadOnlyDictionary<string, SettingValue>? SettingsValues { get; set; }
        public ResolverResult Resolve(ICombatFrame frame, string resolverKey, long epoch) => ResolverResult.NoDecision;
        public void Dispose() { }
    }
}

// 一次基准运行的产物：样本设置、运行时信息与逐档读数。
sealed record BenchmarkArtifact(DateTimeOffset Utc, int WarmupFrames, int MeasurementFrames, string Runtime, string? TieredPgo, bool ServerGc, IReadOnlyList<BenchmarkProfile> Profiles);
// `MaxNanoseconds`、`Samples`、`NoPlanRate`、`Note` 是报告字段，不参与 `Compare`
//（门禁只比 `BytesPerFrame`），也不写进基线——基线里多一列就多一处需要维护的伪阈值。
sealed record BenchmarkProfile(
    string Name,
    double BytesPerFrame,
    double MeanNanoseconds,
    double P95Nanoseconds,
    double P99Nanoseconds,
    double MaxNanoseconds = 0,
    int Samples = 0,
    double? NoPlanRate = null,
    string? Note = null,
    int HeavyFrames = 0,
    double HeavyP99Nanoseconds = 0,
    double HeavyMaxNanoseconds = 0,
    int Gen0Collections = 0,
    int Gen1Collections = 0,
    int Gen2Collections = 0);

// 场景可以在 `Frame()` 之外额外报判据读数。用可选接口而不是给 `IFrameScenario` 加成员：
// 只读分配的 13 档没有这些概念，强迫它们各写空实现只会让接口变成噪声。
interface IScenarioReport
{
    /// <summary>没有交出方案的帧占比；null = 这一档不适用。</summary>
    double? NoPlanRate { get; }

    /// <summary>一句话说明这一档的判据读数（写进报告表下方）。</summary>
    string? Note { get; }
}

// 声明"当前这一帧是不是高压帧"，让高压帧的分布单列统计：不能用大量 idle 帧压低 p99，
// 也不能把每 250ms 一次的重规划摊进所有帧。
interface IScenarioFrameClass
{
    bool IsHeavyFrame { get; }
}

// 基线文件的形状：只有 `name` 与 `bytesPerFrame`，不留耗时——耗时不可跨机器或跨次直接当阈值。
// `note` 是文件自带的人读说明：写回时原样保留（由调用方读出来传进来），不从代码里另造一份。
// 每帧无条件发布一次 UI 声明面快照（生产里由 CombatRoutineService.ProcessFrame 调）。
sealed class RotationUiPublishScenario : IFrameScenario
{
    private readonly RotationUiService _ui = new();
    private readonly IRotationUiSession _session;

    public RotationUiPublishScenario()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ae4-bench-ui");
        Directory.CreateDirectory(directory);
        var declarations = BardAiSettings.Ui;
        _session = _ui.CreateSession(
            new RotationIdentity(new("bench.pkg"), new("bench.rot")),
            PackageSessionKey.Create("bench-ui"),
            directory,
            declarations,
            declarations.Hotkeys.Where(static item => item.Binding.Kind == BindingKind.Command).Select(static item => item.Binding.Name).ToHashSet(StringComparer.Ordinal));
    }

    public void Frame() => _session.PublishFrame();

    public void Dispose()
    {
    }
}

// 每帧跑一次热键采样与候选派发（生产里由 CombatRoutineService.ProcessFrame 调），全程没有按键。
sealed class HotkeyIdleScenario : IFrameScenario
{
    private readonly RotationUiService _ui = new();
    private readonly CombatRoutineHotkeys _hotkeys;

    public HotkeyIdleScenario()
    {
        var directory = Path.Combine(Path.GetTempPath(), "ae4-bench-hotkeys");
        Directory.CreateDirectory(directory);
        var declarations = BardAiSettings.Ui;
        _ui.SetCurrent(_ui.CreateSession(
            new RotationIdentity(new("bench.pkg"), new("bench.rot")),
            PackageSessionKey.Create("bench-hotkeys"),
            directory,
            declarations,
            declarations.Hotkeys.Where(static item => item.Binding.Kind == BindingKind.Command).Select(static item => item.Binding.Name).ToHashSet(StringComparer.Ordinal)));
        _hotkeys = new CombatRoutineHotkeys(_ui, new NoopBindingDispatcher(), new NoInput(), new HotkeyCapture());
    }

    public void Frame() => _hotkeys.Process(true, false, false, true, 1000);

    public void Dispose()
    {
    }
}

sealed class NoopBindingDispatcher : IBindingDispatcher
{
    public BindingDispatchResult Dispatch(Binding binding, PackageSessionKey? sessionKey = null, string? invokerKey = null) => default;
}

sealed class NoInput : ICombatHotkeyInput
{
    private readonly HashSet<int> _keys = [];
    public HostInputState Capture(bool isPaused, bool inCombat) => new(true, false, isPaused, inCombat, _keys, false, false, false, 1000);
}

sealed record BaselineFile(string? Note, IReadOnlyList<BaselineProfile> Profiles)
{
    public static BaselineFile From(IReadOnlyList<BenchmarkProfile> profiles, string? note) => new(
        note,
        profiles.Select(profile => new BaselineProfile(profile.Name, profile.BytesPerFrame)).ToArray());
}

// 基线文件里的一行：只记名字与每帧字节数。
sealed record BaselineProfile(string Name, double BytesPerFrame);

// 命令行开关的解析结果。--min-absolute 与 --max-regression 是两个独立旋钮，别合成一个。
sealed record BenchmarkOptions(string OutputDirectory, string BaselinePath, double MaxRegressionPercent, double MinAbsoluteBytes, bool UpdateBaseline);
