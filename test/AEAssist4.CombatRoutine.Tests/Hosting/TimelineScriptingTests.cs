using System.Runtime.CompilerServices;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 时间轴 C# 脚本回归测试：覆盖字节镜像回退编译、内容哈希与 <c>.meta.json</c> 缓存一致性、
/// 开放能力编译（完整 BCL/宿主程序集、<c>unsafe</c>/<c>async</c>/反射/IO/大分配/深递归）与静态形状拦截（<c>TLSC001</c>–<c>TLSC004</c>）、
/// 入口发现（<c>TLSC007</c>–<c>TLSC008</c>）、运行期异常/超时熔断及 <see cref="TimelineScriptLoadContext"/> 卸载回收。
/// </summary>
[Trait("suite", "slow")]
public sealed class TimelineScriptingTests
{
    private const string ValidScriptSource = """
        using AEAssist4.CombatRoutine.Contracts;

        namespace TestScripts;

        public sealed class SampleTimelineScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1");
                plan.DeclareFlag("script_started", false);
                plan.DeclareInt("tick_count", 0);
                plan.OnPhaseEnter("p1").Run(OnEnter);
                plan.AtPhaseTime("p1", 200, windowMs: 1000).Poll(PollCleanse);
                plan.OnPhaseFrame("p1").Run(OnTick);
            }

            private static void OnEnter(in CombatFrame frame, ITimelineJobContext context)
            {
                context.SetFlag("script_started", true);
                context.LogInfo("Entered phase");
            }

            private static bool PollCleanse(in CombatFrame frame, ITimelineJobContext context)
            {
                if (frame.Encounter.CombatElapsedMs < 200)
                    return false;
                context.InvokeCommand("cmd");
                return true;
            }

            private static void OnTick(in CombatFrame frame, ITimelineJobContext context)
            {
                context.SetInt("tick_count", context.GetInt("tick_count") + 1);
                if (frame.Encounter.CombatElapsedMs >= 500)
                    context.HoldBurst(5000, phaseBound: true);
            }
        }
        """;

    [Fact]
    public void CompilesViaCoreAssemblyDirectoryImageFallbackWhenAssemblyLocationIsEmpty()
    {
        using var temp = new TemporaryDirectory();
        var coreDir = Path.Combine(temp.Path, "CoreFallback");
        var cacheDir = Path.Combine(temp.Path, "cache");
        Directory.CreateDirectory(coreDir);

        var contractsPath = typeof(ITimelineJobScript).Assembly.Location;
        var jobsPath = typeof(AEAssist4.Jobs.IJobDefinition).Assembly.Location;
        Assert.False(string.IsNullOrEmpty(contractsPath));
        Assert.False(string.IsNullOrEmpty(jobsPath));

        File.Copy(contractsPath, Path.Combine(coreDir, "AEAssist4.CombatRoutine.Contracts.dll"));
        File.Copy(jobsPath, Path.Combine(coreDir, "AEAssist4.Jobs.dll"));

        var refs = TimelineScriptMetadataReferences.Resolve(coreDir, static _ => string.Empty);
        Assert.NotEmpty(refs);
        var imageRefs = refs.OfType<Microsoft.CodeAnalysis.PortableExecutableReference>()
            .Where(static r => string.IsNullOrEmpty(r.FilePath))
            .ToArray();
        Assert.True(imageRefs.Length >= 2);

        var source = new TimelineScriptSource("scripts/Sample.cs", Path.Combine(temp.Path, "Sample.cs"), ValidScriptSource);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [source],
            cacheDir,
            coreDir,
            assemblyLocationSelector: static _ => string.Empty,
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        Assert.NotNull(compile.Compiled);
        using (compile.Compiled)
        {
            var script = Assert.Single(compile.Compiled!.Scripts);
            Assert.IsAssignableFrom<ITimelineJobScript>(script);
        }
    }

    [Fact]
    public void CacheHitDoesNotRecompileLocksNothingAndPreservesMetaJsonParity()
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var scriptPath = Path.Combine(temp.Path, "Sample.cs");
        File.WriteAllText(scriptPath, ValidScriptSource);
        var source = new TimelineScriptSource("Sample.cs", scriptPath, ValidScriptSource);

        var first = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.Success, string.Join(" | ", first.Diagnostics));
        Assert.False(first.FromCache);
        Assert.NotNull(first.Compiled);

        var cacheDll = first.Compiled!.CacheDllPath;
        var metaPath = Path.ChangeExtension(cacheDll, ".meta.json");
        var metaShaPath = metaPath + ".sha256";
        Assert.True(File.Exists(cacheDll));
        Assert.True(File.Exists(metaPath));
        Assert.True(File.Exists(metaShaPath));

        var coldMetaJson = File.ReadAllText(metaPath);
        var coldClassMeta = Assert.Single(first.Compiled.StaticMetadata.Classes);
        Assert.Equal(3, coldClassMeta.RegistrationSpans.Count);
        Assert.Equal(3, first.Compiled.StaticMetadata.Handlers.Count);
        first.Compiled.Dispose();

        // 二次加载必须命中缓存且不重写磁盘文件，同时还原完全一致的静态元数据。
        var originalWriteUtc = File.GetLastWriteTimeUtc(cacheDll);
        var second = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(second.Success, string.Join(" | ", second.Diagnostics));
        Assert.True(second.FromCache);
        Assert.NotNull(second.Compiled);
        Assert.Equal(originalWriteUtc, File.GetLastWriteTimeUtc(cacheDll));
        Assert.Equal(coldClassMeta.RegistrationSpans, Assert.Single(second.Compiled!.StaticMetadata.Classes).RegistrationSpans);
        Assert.Equal(first.Compiled!.StaticMetadata.Handlers.Count, second.Compiled.StaticMetadata.Handlers.Count);
        second.Compiled.Dispose();

        // 若 .meta.json 缺失或校验篡改，缓存命中路径必须从源码重算并落盘等价的 .meta.json。
        File.WriteAllText(metaPath, "{ tampered");
        var repaired = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(repaired.Success, string.Join(" | ", repaired.Diagnostics));
        Assert.True(repaired.FromCache);
        Assert.Equal(coldMetaJson, File.ReadAllText(metaPath));

        // 在脚本仍处于加载状态时删除磁盘缓存 DLL，确认 LoadFromStream 绝不锁定文件。
        File.Delete(cacheDll);
        Assert.False(File.Exists(cacheDll));
        repaired.Compiled!.Dispose();
    }

    [Fact]
    public void TamperedOrMissingSha256CacheTriggersCleanRecompile()
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var decoyCacheDir = Path.Combine(temp.Path, ".decoy-cache");
        var scriptPath = Path.Combine(temp.Path, "Sample.cs");
        File.WriteAllText(scriptPath, ValidScriptSource);
        var source = new TimelineScriptSource("Sample.cs", scriptPath, ValidScriptSource);

        var first = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(first.Success, string.Join(" | ", first.Diagnostics));
        Assert.False(first.FromCache);
        var cacheDll = first.Compiled!.CacheDllPath;
        var cacheSha = cacheDll + ".sha256";
        Assert.True(File.Exists(cacheSha));
        first.Compiled.Dispose();

        const string decoySourceText = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace DecoyScripts;

            public sealed class TamperedDecoyScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseEnter("*").UseCommand("tampered");
                }
            }
            """;
        var decoyPath = Path.Combine(temp.Path, "Decoy.cs");
        File.WriteAllText(decoyPath, decoySourceText);
        var decoyCompile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Decoy.cs", decoyPath, decoySourceText)],
            decoyCacheDir,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(decoyCompile.Success, string.Join(" | ", decoyCompile.Diagnostics));
        var decoyBytes = File.ReadAllBytes(decoyCompile.Compiled!.CacheDllPath);
        decoyCompile.Compiled.Dispose();

        File.WriteAllBytes(cacheDll, decoyBytes);

        var recompiled = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(recompiled.Success, string.Join(" | ", recompiled.Diagnostics));
        Assert.False(recompiled.FromCache);
        Assert.NotNull(recompiled.Compiled);
        Assert.Equal(["TestScripts.SampleTimelineScript"], recompiled.Compiled!.Metadata.ScriptClassNames);
        var restoredBytes = File.ReadAllBytes(cacheDll);
        Assert.NotEqual(decoyBytes, restoredBytes);
        Assert.Equal(
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(restoredBytes)),
            File.ReadAllText(cacheSha).Trim(),
            ignoreCase: true);
        recompiled.Compiled.Dispose();

        File.Delete(cacheSha);
        var missingShaResult = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(missingShaResult.Success, string.Join(" | ", missingShaResult.Diagnostics));
        Assert.False(missingShaResult.FromCache);
        Assert.True(File.Exists(cacheSha));
        missingShaResult.Compiled!.Dispose();

        var cacheHit = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(cacheHit.Success, string.Join(" | ", cacheHit.Diagnostics));
        Assert.True(cacheHit.FromCache);
        cacheHit.Compiled!.Dispose();
    }

    [Theory]
    [InlineData("using System.IO; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = File.Exists(\"a\"); } }", "SSEC003")]
    [InlineData("public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static unsafe void H(in CombatFrame f, ITimelineJobContext c) { int x = 0; int* ptr = &x; *ptr = 1; } }", "SSEC001")]
    [InlineData("using System.Threading.Tasks; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = Task.CompletedTask; } }", "SSEC003")]
    [InlineData("using System.Reflection; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = typeof(Bad).GetMethods(); } }", "SSEC003")]
    [InlineData("using System.Runtime.InteropServices; public sealed class Bad : ITimelineJobScript { [DllImport(\"sample_native.dll\")] private static extern int SampleNativeCall(); public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "SSEC005")]
    [InlineData("using System.Runtime.CompilerServices; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { int x = 1; _ = Unsafe.As<int, float>(ref x); } }", "SSEC003")]
    [InlineData("using System.Runtime.CompilerServices; public sealed class Bad : ITimelineJobScript { [ModuleInitializer] internal static void Init() {} public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "SSEC003")]
    [InlineData("using System.Runtime.CompilerServices; public sealed class Bad : ITimelineJobScript { [UnsafeAccessor(UnsafeAccessorKind.Method, Name = \"ToString\")] private static extern string CallToString(object o); public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "SSEC005")]
    [InlineData("using System; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = AppContext.BaseDirectory; } }", "SSEC003")]
    [InlineData("using System.Diagnostics; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { Debug.WriteLine(\"hi\"); } }", "SSEC003")]
    [InlineData("using System.Runtime.ExceptionServices; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = ExceptionDispatchInfo.Capture(new System.Exception()); } }", "SSEC003")]
    [InlineData("public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } private async void H() { await System.Threading.Tasks.Task.Yield(); } }", "SSEC003")]
    [InlineData("public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { dynamic d = 1; _ = d; } }", "SSEC004")]
    [InlineData("using System.Net.Http; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = typeof(HttpClient); } }", "SSEC003")]
    [InlineData("using AEAssist4.Framework.Log; public class BadCoreAccess : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { CoreLogger.Info(\"ok\"); } }", "CS0234")]
    [InlineData("using AEAssist4.Modules.CombatRoutine; public class BadModulesAccess : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "CS0234")]
    [InlineData("using Dalamud.Plugin; public class BadDalamudAccess : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "CS0246")]
    [InlineData("using FFXIVClientStructs.FFXIV.Client.Game; public class BadClientStructsAccess : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }", "CS0246")]
    [InlineData("using System; public sealed class Bad : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = Environment.GetEnvironmentVariable(\"PATH\"); } }", "SSEC003")]
    public void CompilerRejectsDangerousApisAndHostAssemblies(string body, string expectedCode)
    {
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("Bad.cs", Path.Combine(temp.Path, "Bad.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache([source], cacheDir, cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, d => d.Severity == TimelineScriptDiagnosticSeverity.Error && d.Code == expectedCode);
        Assert.False(Directory.Exists(cacheDir) && Directory.EnumerateFiles(cacheDir, "*.dll").Any());
    }

    [Theory]
    [InlineData("using AEAssist4.Jobs; public sealed class Good : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = JobCatalog.Has(JobId.Bard); } }")]
    [InlineData("public sealed class Good : ITimelineJobScript { ~Good() {} public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }")]
    [InlineData("using System; public sealed class Good : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = Array.CreateInstanceFromArrayType(typeof(int[]), 10); } }")]
    [InlineData("using System; public sealed class Good : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = string.Create(4, 0, static (s, _) => s.Clear()); } }")]
    [InlineData("public sealed class Good : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); p.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { _ = new int[1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1,1]; } }")]
    [InlineData("public class GoodNonSealed : ITimelineJobScript { public void Configure(ITimelineJobPlan p) { p.Phases(\"*\"); } }")]
    public void CompilerAllowsSafeLanguageFeaturesAndJobCatalog(string body)
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("Good.cs", Path.Combine(temp.Path, "Good.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache([source], Path.Combine(temp.Path, ".cache"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));
        Assert.NotNull(result.Compiled);
        result.Compiled!.Dispose();
    }

    [Fact]
    public void OfficialTimelineScriptsCompileUnderTimelinePolicy()
    {
        var repoRoot = FindRepoRoot();
        var officialDutiesDir = Path.Combine(repoRoot, "data", "packs", "_official", "duties");
        Assert.True(Directory.Exists(officialDutiesDir), $"Official duties directory missing: {officialDutiesDir}");

        var allScripts = Directory.EnumerateFiles(officialDutiesDir, "*.cs", SearchOption.AllDirectories)
            .Where(p =>
            {
                var rel = Path.GetRelativePath(officialDutiesDir, p).Replace('\\', '/');
                return rel.Contains("/timeline/jobs/", StringComparison.OrdinalIgnoreCase);
            })
            .OrderBy(p => p, StringComparer.Ordinal)
            .ToArray();
        Assert.NotEmpty(allScripts);

        // Compile a representative sample across job directories through full TimelineScriptCompiler pipeline.
        using var temp = new TemporaryDirectory();
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var sampled = allScripts.Where((_, i) => i % Math.Max(1, allScripts.Length / 10) == 0).Take(10).ToArray();
        foreach (var path in sampled)
        {
            var rel = Path.GetRelativePath(officialDutiesDir, path).Replace('\\', '/');
            var src = new TimelineScriptSource(rel, path, File.ReadAllText(path));
            var result = TimelineScriptCompiler.CompileOrLoadFromCache([src], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
            Assert.True(result.Success, $"Official script failed under sandbox '{rel}': {string.Join(" | ", result.Diagnostics)}");
            result.Compiled!.Dispose();
        }
    }

    private static string FindRepoRoot()
    {
        var cursor = new DirectoryInfo(AppContext.BaseDirectory);
        while (cursor is not null)
        {
            if (File.Exists(Path.Combine(cursor.FullName, "AEAssist4.sln")))
                return cursor.FullName;
            cursor = cursor.Parent;
        }
        throw new DirectoryNotFoundException("Repository root containing AEAssist4.sln not found.");
    }

    [Theory]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); if (true) { plan.OnPhaseEnter(\"*\").UseCommand(\"cmd\"); } } }", "TLSC001")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); for (var i = 0; i < 1; i++) { plan.OnPhaseEnter(\"*\").UseCommand(\"cmd\"); } } }", "TLSC001")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").Note(\"incomplete\"); } }", "TLSC002")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").Run((in CombatFrame f, ITimelineJobContext c) => c.InvokeCommand(\"cmd\")); } }", "TLSC003")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); plan.OnPhaseFrame(\"*\").Poll((in CombatFrame f, ITimelineJobContext c) => true); } }", "TLSC003")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { var cmd = \"cmd\"; plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").UseCommand(cmd); } }", "TLSC001")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").Run(H); } private static void H(in CombatFrame f, ITimelineJobContext c) { var key = \"cmd\" + \"1\"; c.InvokeCommand(key); } }", "TLSC004")]
    [InlineData("public sealed class BadShape : ITimelineJobScript { public void Configure(ITimelineJobPlan plan) { plan.Phases(\"*\"); plan.OnPhaseEnter(\"*\").UseCommand(\"\"); } }", "TLSC004")]
    public void ShapeAnalyzerRejectsControlFlowLambdasAndNonConstantIdentifiers(string body, string expectedShapeCode)
    {
        using var temp = new TemporaryDirectory();
        var code = "using AEAssist4.CombatRoutine.Contracts;\n" + body;
        var source = new TimelineScriptSource("BadShape.cs", Path.Combine(temp.Path, "BadShape.cs"), code);

        var result = TimelineScriptCompiler.CompileOrLoadFromCache([source], Path.Combine(temp.Path, ".cache"), cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Null(result.Compiled);
        Assert.Contains(result.Diagnostics, d => d.Severity == TimelineScriptDiagnosticSeverity.Error && d.Code == expectedShapeCode);
    }

    [Fact]
    public void EntryDiscoveryRequiresPublicClassWithParameterlessConstructor()
    {
        using var temp = new TemporaryDirectory();
        const string noDefaultCtor = """
            using AEAssist4.CombatRoutine.Contracts;
            public class NeedsArg : ITimelineJobScript
            {
                public NeedsArg(int x) { _ = x; }
                public void Configure(ITimelineJobPlan plan) { plan.Phases("*"); }
            }
            """;
        var result = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("NeedsArg.cs", Path.Combine(temp.Path, "NeedsArg.cs"), noDefaultCtor)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.False(result.Success);
        Assert.Contains(result.Diagnostics, static d => d.Code is "TLSC007" or "TLSC008");
    }

    [Fact]
    public void ComputeSourceHashIsStableAndSensitiveToLoadedDomainAssemblyMvids()
    {
        var coreAssembly = typeof(AEAssist4.Framework.Log.CoreLogger).Assembly;
        var testAssembly = typeof(TimelineScriptingTests).Assembly;
        var source = new TimelineScriptSource("scripts/Sample.cs", "scripts/Sample.cs", ValidScriptSource);

        var baseline = TimelineScriptCompiler.ComputeSourceHash([source]);
        var repeated = TimelineScriptCompiler.ComputeSourceHash([source]);
        Assert.Equal(64, baseline.Length);
        Assert.Equal(baseline, repeated);
        Assert.Equal("entry-v1", TimelineScriptEntryAnalyzer.EntryRuleVersion);

        var explicitDefault = TimelineScriptCompiler.ComputeSourceHash(
            [source],
            TimelineScriptKind.Job,
            static a => a.ManifestModule.ModuleVersionId);
        Assert.Equal(baseline, explicitDefault);

        var perturbedCoreMvid = Guid.NewGuid();
        var withDifferentCoreMvid = TimelineScriptCompiler.ComputeSourceHash(
            [source],
            TimelineScriptKind.Job,
            a => ReferenceEquals(a, coreAssembly) ? perturbedCoreMvid : a.ManifestModule.ModuleVersionId);
        Assert.NotEqual(baseline, withDifferentCoreMvid);

        var explicitAssembliesBaseline = TimelineScriptCompiler.ComputeSourceHash(
            [source],
            TimelineScriptKind.Job,
            static a => a.ManifestModule.ModuleVersionId,
            [coreAssembly, testAssembly]);
        var perturbedExplicitCoreMvid = Guid.NewGuid();
        var withDifferentExplicitCoreMvid = TimelineScriptCompiler.ComputeSourceHash(
            [source],
            TimelineScriptKind.Job,
            a => ReferenceEquals(a, coreAssembly) ? perturbedExplicitCoreMvid : a.ManifestModule.ModuleVersionId,
            [coreAssembly, testAssembly]);
        Assert.NotEqual(explicitAssembliesBaseline, withDifferentExplicitCoreMvid);

        var perturbedDomainMvid = Guid.NewGuid();
        var withDifferentDomainMvid = TimelineScriptCompiler.ComputeSourceHash(
            [source],
            TimelineScriptKind.Job,
            a => ReferenceEquals(a, testAssembly) ? perturbedDomainMvid : a.ManifestModule.ModuleVersionId,
            [coreAssembly, testAssembly]);
        Assert.NotEqual(explicitAssembliesBaseline, withDifferentDomainMvid);
    }

    [Fact]
    public void CircuitBreakerTripsOnThreeConsecutiveExceptionsWithoutDisruptingDeclarativeWatches()
    {
        const string source = """
            using System;
            using AEAssist4.CombatRoutine.Contracts;

            namespace BreakerScripts;

            public sealed class MixedScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.OnPhaseFrame("*").UseCommand("cmd");
                    plan.OnPhaseFrame("*").Run(ThrowOnFrame);
                }

                private static void ThrowOnFrame(in CombatFrame frame, ITimelineJobContext context)
                    => throw new InvalidOperationException("boom");
            }
            """;

        using var temp = new TemporaryDirectory();
        var scriptPath = Path.Combine(temp.Path, "Mixed.cs");
        File.WriteAllText(scriptPath, source);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("Mixed.cs", scriptPath, source)],
            Path.Combine(temp.Path, ".cache"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;

        var extraction = TimelineScriptPlanExtractor.Extract(compiled);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        var warnings = new List<string>();
        using var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule: null,
            mutationKeys: new HashSet<string>(["burst.on"], StringComparer.Ordinal),
            commandNames: new HashSet<string>(["cmd"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            logWarning: msg => warnings.Add(msg));

        var interpreter = new TimelineInterpreter();
        var owner = PackageSessionKey.Create("test");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, null, ["Mixed.cs"], plan, compiled), owner));

        for (var i = 0; i < 5; i++)
        {
            var frame = MakeCombatFrame(1000 + i * 100, elapsedMs: i * 100L);
            interpreter.Tick(in frame, null, host);
            var dispatched = interpreter.DrainDispatched();
            host.ClearBufferedOutputs();

            // 声明式监听链（OnPhaseFrame -> UseCommand）每帧照常派发，不受脚本回调异常熔断影响。
            var act = Assert.Single(dispatched.ToArray());
            Assert.Equal("cmd", Assert.IsType<NamedCommandInvocationAction>(act).Name);
        }

        Assert.True(host.IsTripped);
        Assert.False(host.IsActive);
        Assert.Equal(3, warnings.Count(static w => w.Contains("threw InvalidOperationException", StringComparison.Ordinal)));
        Assert.Contains(warnings, static w => w.Contains("circuit breaker tripped", StringComparison.Ordinal));
    }

    [Fact]
    public void CircuitBreakerTripsOnOneConstructorException()
    {
        var warnings = new List<string>();
        using var host = TimelineScriptHost.CreateWithInitializer(
            static () => throw new InvalidOperationException("ctor boom"),
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            logWarning: msg => warnings.Add(msg));

        Assert.True(host.IsTripped);
        Assert.False(host.IsActive);
        Assert.Contains(warnings, static w => w.Contains("initialization exception", StringComparison.Ordinal));
    }

    [Fact]
    public void CircuitBreakerTripsAfterFiveConsecutiveSlowFrames()
    {
        var calls = 0;
        TimelineActionCallback slowCallback = (in CombatFrame _, ITimelineJobContext _) =>
        {
            calls++;
            var target = System.Diagnostics.Stopwatch.GetTimestamp()
                + (long)(2.0 * System.Diagnostics.Stopwatch.Frequency / 1000.0);
            while (System.Diagnostics.Stopwatch.GetTimestamp() < target)
            {
            }
        };

        using var host = TimelineScriptHost.CreateWithInitializer(
            static () => new EmptyJobScript(),
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal),
            logWarning: _ => { });

        for (var i = 0; i < 6; i++)
        {
            var frame = MakeCombatFrame(1000 + i * 100, elapsedMs: i * 100L);
            host.BeginFrame(in frame, default);
            host.InvokeActionCallback(slowCallback, in frame);
            host.EndFrame();
            host.ClearBufferedOutputs();
        }

        Assert.True(host.IsTripped);
        Assert.Equal(TimelineScriptHost.MaxConsecutiveSlowFrames, calls);
    }

    [Fact]
    public void CompilerAllowsDeepRecursionLargeLoopsAndLargeAllocationsWithoutGuardLimits()
    {
        using var temp = new TemporaryDirectory();

        const string unrestrictedSource = """
            using System.Collections.Generic;
            using AEAssist4.CombatRoutine.Contracts;

            public class UnrestrictedRun : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("*");
                    plan.DeclareFlag("ok");
                    plan.OnPhaseEnter("*").Run(RunCheck);
                }

                private static void RunCheck(in CombatFrame frame, ITimelineJobContext c)
                {
                    var sized = new int[3] { 1, 2, 3 };
                    var bigArray = new int[100_000];
                    var padded = "a".PadLeft(100_000);
                    var list = new List<int>(100_000);
                    var sum = 0;
                    for (var i = 0; i < 150_000; i++)
                        sum += i & 1;

                    var depthResult = Recurse(200);
                    if (sized.Length == 3 && bigArray.Length == 100_000 && padded.Length == 100_000 && list.Capacity >= 100_000 && sum > 0 && depthResult == 200)
                        c.SetFlag("ok", true);
                }

                private static int Recurse(int remaining) => remaining <= 0 ? 0 : 1 + Recurse(remaining - 1);
            }
            """;

        var file = Path.Combine(temp.Path, "UnrestrictedRun.cs");
        File.WriteAllText(file, unrestrictedSource);
        var compile = TimelineScriptCompiler.CompileOrLoadFromCache(
            [new TimelineScriptSource("UnrestrictedRun.cs", file, unrestrictedSource)],
            Path.Combine(temp.Path, ".cache-unrestricted"),
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(compile.Success, string.Join(" | ", compile.Diagnostics));
        using var compiled = compile.Compiled!;
        var extraction = TimelineScriptPlanExtractor.Extract(compiled);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        using var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule: null,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal));

        var frame = MakeCombatFrame(1000, 0);
        host.BeginFrame(in frame, default);
        host.InvokeActionCallback(plan.Watches[0].ActionCallback!, in frame);
        host.EndFrame();
        host.ClearBufferedOutputs();

        Assert.False(host.IsTripped);
        Assert.True(host.Variables["ok"].Bool);
    }

    [Fact]
    public void CollectibleLoadContextUnloadsCleanlyOnDispose()
    {
        using var temp = new TemporaryDirectory();
        var weakRef = CompileRunAndDisposeInIsolatedFrame(temp.Path);

        for (var i = 0; i < 12 && weakRef.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(weakRef.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileRunAndDisposeInIsolatedFrame(string tempRoot)
    {
        var scriptPath = Path.Combine(tempRoot, "Sample.cs");
        File.WriteAllText(scriptPath, ValidScriptSource);
        var source = new TimelineScriptSource("Sample.cs", scriptPath, ValidScriptSource);
        var result = TimelineScriptCompiler.CompileOrLoadFromCache([source], Path.Combine(tempRoot, ".cache"));
        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));

        var compiled = result.Compiled!;
        var weakRef = compiled.CreateLoadContextWeakReference();
        Assert.True(weakRef.IsAlive);

        var schedule = new TimelineSchedule(
            60_000, [], [], [], [], [],
            new TimelinePhaseGraph("p1", [new TimelinePhase("p1", "Phase 1", null, [], [], [], [])]));
        var extraction = TimelineScriptPlanExtractor.Extract(compiled, schedule);
        Assert.True(extraction.Success, string.Join(" | ", extraction.Diagnostics));
        var plan = extraction.Plan!;

        var interpreter = new TimelineInterpreter();
        var owner = PackageSessionKey.Create("alc");
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(new TimelinePublication(owner, schedule, ["Sample.cs"], plan, compiled), owner));

        using (var host = new TimelineScriptHost(
            compiled,
            plan,
            schedule,
            mutationKeys: new HashSet<string>(StringComparer.Ordinal),
            commandNames: new HashSet<string>(["cmd"], StringComparer.Ordinal),
            hotkeyKeys: new HashSet<string>(StringComparer.Ordinal)))
        {
            var frame = MakeCombatFrame(1500, 500);
            interpreter.Tick(in frame, null, host);
            Assert.True(interpreter.Variables["script_started"].Bool);
            Assert.Equal(1L, interpreter.Variables["tick_count"].Int64);
            Assert.True(interpreter.ScopeHoldsBurst);
            host.ClearBufferedOutputs();

            var frame2 = MakeCombatFrame(1800, 800);
            interpreter.Tick(in frame2, null, host);
            Assert.Equal("cmd", Assert.Single(host.PendingCommands));
        }

        interpreter.Clear();
        return weakRef;
    }

    [Fact]
    public void ValidatorAndLoaderRejectPathTraversalAndCompileAndDriveValidJobScripts()
    {
        using var dir = new TemporaryDirectory();
        var encDir = TimelinePackTestFixture.DutyTimelineDir(dir.Path, "m2s");
        Directory.CreateDirectory(encDir);
        const string encJson = """
            {
              "schemaVersion": 4,
              "kind": "encounter",
              "id": "m2s",
              "schedule": {
                "lengthMs": 60000,
                "phaseGraph": {
                  "initialPhaseId": "p1",
                  "phases": [
                    {
                      "id": "p1",
                      "events": [
                        { "id": "rw-1", "offsetMs": 1000, "actionId": 10001, "kind": "Raidwide" }
                      ]
                    }
                  ]
                }
              }
            }
            """;
        var encPath = Path.Combine(encDir, "encounter.json");
        File.WriteAllText(encPath, encJson);
        using var encDoc = JsonDocument.Parse(encJson);
        var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), encPath));

        var jobDir = TimelinePackTestFixture.JobDir(dir.Path, "m2s", "bard");
        var scriptsDir = Path.Combine(jobDir, "scripts");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "Sample.cs"), ValidScriptSource);
        var jobPath = Path.Combine(jobDir, "test.job.json");

        var traversalJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encHash}}",
              "scripts": [ "../outside.cs" ]
            }
            """;
        Assert.Throws<FormatException>(() => TimelineDocumentValidator.Validate(traversalJson, jobPath, requireAcrId: true));

        var validJson = $$"""
            {
              "schemaVersion": 4,
              "kind": "job",
              "acrId": "bard",
              "encounterId": "m2s",
              "encounterHash": "{{encHash}}",
              "scripts": [ "scripts/Sample.cs" ]
            }
            """;
        File.WriteAllText(jobPath, validJson);
        TimelineDocumentValidator.Validate(validJson, jobPath, requireAcrId: true);
        TimelinePackTestFixture.EnsureIndex(dir.Path);

        var loader = new EncounterTimelineLoader();
        var mutKeys = new HashSet<string>(["burst.on"], StringComparer.Ordinal);
        var cmdNames = new HashSet<string>(["cmd"], StringComparer.Ordinal);
        var hkKeys = new HashSet<string>(StringComparer.Ordinal);
        var actKeys = new HashSet<string>(StringComparer.Ordinal);
        var factNames = new HashSet<string>(StringComparer.Ordinal);
        var owner = PackageSessionKey.Create("bard");

        var loadResult = loader.Load(jobPath, owner, mutKeys, cmdNames, hkKeys, actKeys, factNames);
        Assert.Equal(EncounterTimelineLoadOutcome.Loaded, loadResult.Outcome);
        Assert.NotNull(loadResult.CompiledScript);
        Assert.NotNull(loadResult.Publication?.JobPlan);

        using var host = new TimelineScriptHost(
            loadResult.CompiledScript!,
            loadResult.Publication!.JobPlan,
            loadResult.Publication.Schedule,
            mutKeys,
            cmdNames,
            hkKeys);

        var interpreter = new TimelineInterpreter();
        Assert.Equal(TimelineRejectionReason.None, interpreter.Publish(loadResult.Publication, owner));

        var frame1 = MakeCombatFrame(1000, elapsedMs: 0);
        interpreter.Tick(in frame1, null, host);
        Assert.True(interpreter.Variables["script_started"].Bool);
        Assert.Empty(host.PendingCommands);
        host.ClearBufferedOutputs();

        var frame2 = MakeCombatFrame(1250, elapsedMs: 250);
        interpreter.Tick(in frame2, null, host);
        Assert.Equal("cmd", Assert.Single(host.PendingCommands));
    }

    [Fact]
    public void ShapeAnalyzerDetectsMonotonicOnceGuardFlagsAndPreservesAcrossWarmCache()
    {
        const string src = """
            using AEAssist4.CombatRoutine.Contracts;

            namespace TestOnceGuardScripts;

            public sealed class OnceGuardScript : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan)
                {
                    plan.Phases("p1", "p2", "p3");
                    plan.DeclareFlag("earlyUsed", false);
                    plan.DeclareFlag("negUsed", false);
                    plan.DeclareFlag("resettable", false);

                    plan.OnPhaseEnter("p1").Run(EarlyReturnLatch);
                    plan.OnPhaseEnter("p2").Run(NegatedIfLatch);
                    plan.OnPhaseEnter("p3").Run(ClearedFlagHandler);
                }

                private static void EarlyReturnLatch(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (ctx.GetFlag("earlyUsed"))
                        return;

                    ctx.SetFlag("earlyUsed", true);
                    ctx.InvokeCommand("mit.a");
                }

                private static void NegatedIfLatch(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (!ctx.GetFlag("negUsed"))
                    {
                        ctx.SetFlag("negUsed", true);
                        ctx.InvokeCommand("mit.b");
                    }
                }

                private static void ClearedFlagHandler(in CombatFrame frame, ITimelineJobContext ctx)
                {
                    if (ctx.GetFlag("resettable"))
                        return;

                    ctx.SetFlag("resettable", false);
                    ctx.InvokeCommand("mit.c");
                }
            }
            """;

        using var dir = new TemporaryDirectory();
        var cacheDir = Path.Combine(dir.Path, ".cache");
        var scriptPath = Path.Combine(dir.Path, "OnceGuard.cs");
        File.WriteAllText(scriptPath, src);
        var sources = new[] { new TimelineScriptSource("OnceGuard.cs", scriptPath, src) };

        var cold = TimelineScriptCompiler.CompileOrLoadFromCache(
            sources, cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(cold.Success, string.Join(" | ", cold.Diagnostics));
        Assert.False(cold.Compiled!.FromCache);

        var warm = TimelineScriptCompiler.CompileOrLoadFromCache(
            sources, cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(warm.Success, string.Join(" | ", warm.Diagnostics));
        Assert.True(warm.Compiled!.FromCache);

        foreach (var compiled in new[] { cold.Compiled, warm.Compiled })
        {
            var handlers = compiled.StaticMetadata.Handlers.ToDictionary(static h => h.HandlerKey, StringComparer.Ordinal);
            var early = handlers["TestOnceGuardScripts.OnceGuardScript::EarlyReturnLatch"].Effects;
            Assert.Equal(["earlyUsed"], early.OnceGuardFlags ?? []);
            Assert.Empty(early.FlagsCleared ?? []);

            var neg = handlers["TestOnceGuardScripts.OnceGuardScript::NegatedIfLatch"].Effects;
            Assert.Equal(["negUsed"], neg.OnceGuardFlags ?? []);
            Assert.Empty(neg.FlagsCleared ?? []);

            var cleared = handlers["TestOnceGuardScripts.OnceGuardScript::ClearedFlagHandler"].Effects;
            Assert.Empty(cleared.OnceGuardFlags ?? []);
            Assert.Equal(["resettable"], cleared.FlagsCleared ?? []);
        }

        cold.Compiled.Dispose();
        warm.Compiled.Dispose();
    }

    private static CombatFrame MakeCombatFrame(long sampledAtMs, long elapsedMs) =>
        default(CombatFrame) with
        {
            Header = new CombatFrameHeader(sampledAtMs, 1, 1),
            Encounter = new EncounterSnapshot(true, elapsedMs, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100),
            Player = new PlayerSnapshot(1, JobId.Bard, 100, System.Numerics.Vector3.Zero, 0f, 100_000, 100_000, 10_000, 10_000),
        };

    private sealed class EmptyJobScript : ITimelineJobScript
    {
        public void Configure(ITimelineJobPlan plan) => plan.Phases("*");
    }
}
