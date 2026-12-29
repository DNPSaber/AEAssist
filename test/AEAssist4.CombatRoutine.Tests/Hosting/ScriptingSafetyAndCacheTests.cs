using System.Reflection;
using System.Runtime.CompilerServices;
using AEAssist4.Mechanics;
using AEAssist4.Scripting;
using Microsoft.CodeAnalysis;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

// Tests for unified AEAssist4.Scripting base:
// 1) Strict negative cache (2nd query returns O(1) failure without invoking Roslyn);
// 2) Corrupt .cache/*.dll self-healing;
// 3) SemanticModel ScriptSafetyScanner blocks alias bypass (using S = System; S.IO.File...) & Core assembly ref;
// 4) Collectible ALC WeakReference GC unload;
// 5) Real compilation + instantiation + ALC unload of all 6 ultimate scripts under data/packs/_official/duties/<dutyKey>/scripts/.
public sealed class ScriptingSafetyAndCacheTests
{
    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
                return dir.FullName;
            dir = dir.Parent;
        }
        throw new DirectoryNotFoundException("Unable to locate repository root (AEAssist4.sln).");
    }

    private static RoslynScriptCompileOptions BuildMechanicsScriptOptions()
    {
        var mechAsm = typeof(IEncounterScript).Assembly;
        var extraShared = new Dictionary<string, Assembly>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4.Mechanics"] = mechAsm
        };
        var extraRefs = new List<MetadataReference>
        {
            MetadataReference.CreateFromFile(mechAsm.Location)
        };

        return new RoslynScriptCompileOptions
        {
            CacheVersionSalt = "encounter-script-test-v1",
            AssemblyNamePrefix = "EncScriptTest_",
            LoadContextPrefix = "EncScriptTest",
            SafetyPolicy = ScriptSafetyPolicy.CreateTrustPolicy(),
            AllowUnsafe = false,
            ImplicitGlobalUsingsSource = "global using System;\nglobal using System.Numerics;\n",
            ExtraSharedAssemblies = extraShared,
            ExtraMetadataReferences = extraRefs
        };
    }

    [Fact]
    [Trait("suite", "slow")]
    public void RoslynScriptCompilerNegativeCachesCompileFailureAndSecurityBlock()
    {
        var tempCache = Path.Combine(Path.GetTempPath(), $"ae4_neg_cache_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCache);
        try
        {
            var compiler = new RoslynScriptCompiler();
            var options = BuildMechanicsScriptOptions();

            // 1) Syntax/compile failure latches in negative cache.
            var brokenSources = new[] { new ScriptSource("Broken.cs", "Broken.cs", "public class Broken { public void X( { } }") };
            var firstBroken = compiler.CompileOrLoadFromCache(brokenSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.False(firstBroken.Success);
            Assert.False(firstBroken.FromNegativeCache);
            Assert.Equal(1, compiler.NegativeCacheCount);

            var secondBroken = compiler.CompileOrLoadFromCache(brokenSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.False(secondBroken.Success);
            Assert.True(secondBroken.FromNegativeCache);

            // 2) Security violation latches in negative cache.
            var unsafeSources = new[]
            {
                new ScriptSource("AliasBypass.cs", "AliasBypass.cs", """
                    using S = System;
                    public sealed class AliasBypass
                    {
                        public bool Run() => S.IO.File.Exists("x");
                    }
                    """)
            };
            var firstBlocked = compiler.CompileOrLoadFromCache(unsafeSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.False(firstBlocked.Success);
            Assert.False(firstBlocked.FromNegativeCache);
            Assert.Contains(firstBlocked.Diagnostics, d => d.Code == ScriptSafetyScanner.CodeForbiddenSymbol);
            Assert.Equal(2, compiler.NegativeCacheCount);

            var secondBlocked = compiler.CompileOrLoadFromCache(unsafeSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.False(secondBlocked.Success);
            Assert.True(secondBlocked.FromNegativeCache);
        }
        finally
        {
            if (Directory.Exists(tempCache))
                Directory.Delete(tempCache, recursive: true);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void RoslynScriptCompilerBlocksCoreAssemblyAndSelfHealsCorruptDiskCache()
    {
        var tempCache = Path.Combine(Path.GetTempPath(), $"ae4_cache_heal_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCache);
        try
        {
            var compiler = new RoslynScriptCompiler();
            var options = BuildMechanicsScriptOptions();

            // Verify ScriptSafetyScanner rejects AEAssist4 Core namespace access.
            var coreRefAttempt = new[]
            {
                new ScriptSource("CoreRef.cs", "CoreRef.cs", """
                    public sealed class CoreRef
                    {
                        public void Bad() { var t = typeof(AEAssist4.Framework.Di.ServiceAttribute); }
                    }
                    """)
            };
            var coreBlocked = compiler.CompileOrLoadFromCache(coreRefAttempt, tempCache, options, TestContext.Current.CancellationToken);
            Assert.False(coreBlocked.Success);

            // Verify corrupt .cache/*.dll self-heals on subsequent compile/load.
            var validSources = new[]
            {
                new ScriptSource("Valid.cs", "Valid.cs", """
                    public sealed class ValidSample
                    {
                        public int Add(int a, int b) => a + b;
                    }
                    """)
            };
            var first = compiler.CompileOrLoadFromCache(validSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.True(first.Success, first.ErrorSummary);
            first.LoadContext?.Unload();

            var hash = RoslynScriptCompiler.ComputeSourceHash(validSources, options);
            var cachedDll = Path.Combine(tempCache, $"{hash}.dll");
            Assert.True(File.Exists(cachedDll));
            File.WriteAllBytes(cachedDll, [0xDE, 0xAD, 0xBE, 0xEF, 0x00, 0x01]);

            var healed = compiler.CompileOrLoadFromCache(validSources, tempCache, options, TestContext.Current.CancellationToken);
            Assert.True(healed.Success, healed.ErrorSummary);
            Assert.NotNull(healed.Assembly?.GetType("ValidSample"));
            healed.LoadContext?.Unload();
        }
        finally
        {
            if (Directory.Exists(tempCache))
                Directory.Delete(tempCache, recursive: true);
        }
    }

    [Fact]
    [Trait("suite", "slow")]
    public void CollectibleScriptLoadContextIsGarbageCollectedAfterUnload()
    {
        var tempCache = Path.Combine(Path.GetTempPath(), $"ae4_alc_gc_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCache);
        try
        {
            var weakRef = CompileAndUnloadInNonInlinedFrame(tempCache);
            for (var i = 0; i < 10 && weakRef.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
            }
            Assert.False(weakRef.IsAlive);
        }
        finally
        {
            if (Directory.Exists(tempCache))
                Directory.Delete(tempCache, recursive: true);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileAndUnloadInNonInlinedFrame(string tempCache)
    {
        var compiler = new RoslynScriptCompiler();
        var options = BuildMechanicsScriptOptions();
        var sources = new[] { new ScriptSource("Unloadable.cs", "Unloadable.cs", "public sealed class Unloadable { public int Value => 42; }") };
        var result = compiler.CompileOrLoadFromCache(sources, tempCache, options);
        Assert.True(result.Success, result.ErrorSummary);
        var weak = new WeakReference(result.LoadContext, trackResurrection: true);
        result.LoadContext!.Unload();
        return weak;
    }

    [Fact]
    [Trait("suite", "slow")]
    public void AllSixRealUltimateEncounterScriptsCompileInstantiateAndUnloadCleanly()
    {
        var repoRoot = FindRepoRoot();
        var dutiesRoot = Path.Combine(repoRoot, "data", "packs", "_official", "duties");
        string[] ultimates = ["ucob", "uwu", "tea", "dsw2", "top", "fru"];

        var tempCache = Path.Combine(Path.GetTempPath(), $"ae4_ult_scripts_{Guid.NewGuid():N}");
        Directory.CreateDirectory(tempCache);
        try
        {
            var compiler = new RoslynScriptCompiler();
            var options = BuildMechanicsScriptOptions();

            foreach (var key in ultimates)
            {
                var dir = Path.Combine(dutiesRoot, key, "scripts");
                Assert.True(Directory.Exists(dir), $"Missing script directory for ultimate '{key}'.");

                var csFiles = Directory.GetFiles(dir, "*.cs", SearchOption.TopDirectoryOnly)
                    .OrderBy(Path.GetFileName, StringComparer.Ordinal)
                    .ToArray();
                Assert.NotEmpty(csFiles);

                var sources = csFiles
                    .Select(p => new ScriptSource(Path.GetFileName(p), p, File.ReadAllText(p)))
                    .ToArray();

                var weak = CompileInstantiateAndUnloadUltimate(compiler, sources, tempCache, options, key);
                for (var i = 0; i < 10 && weak.IsAlive; i++)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }
                Assert.False(weak.IsAlive, $"Collectible ALC for ultimate '{key}' was not GC collected.");
            }
        }
        finally
        {
            if (Directory.Exists(tempCache))
                Directory.Delete(tempCache, recursive: true);
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileInstantiateAndUnloadUltimate(
        RoslynScriptCompiler compiler,
        ScriptSource[] sources,
        string cacheDir,
        RoslynScriptCompileOptions options,
        string expectedDutyKey)
    {
        var compile = compiler.CompileOrLoadFromCache(sources, cacheDir, options);
        Assert.True(compile.Success, $"[{expectedDutyKey}] Compile failed: {compile.ErrorSummary}");
        Assert.NotNull(compile.Assembly);
        Assert.DoesNotContain(compile.Diagnostics, d => d.Severity == ScriptDiagnosticSeverity.Error);

        var scriptType = compile.Assembly!.GetExportedTypes()
            .FirstOrDefault(t => !t.IsAbstract && !t.IsInterface && typeof(IEncounterScript).IsAssignableFrom(t));
        Assert.NotNull(scriptType);

        var instance = Assert.IsAssignableFrom<IEncounterScript>(Activator.CreateInstance(scriptType!));
        Assert.Equal(expectedDutyKey, instance.DutyKey, ignoreCase: true);

        var weak = new WeakReference(compile.LoadContext, trackResurrection: true);
        compile.LoadContext?.Unload();

        // Also verify host EncounterScriptCompiler wrapper compiles & activates cleanly via cached/shared refs.
        var hostCompiler = new EncounterScriptCompiler();
        using var hostLoaded = hostCompiler.CompileFromFiles(sources.Select(s => s.FullPath).ToArray(), cacheDir);
        Assert.True(hostLoaded.Succeeded, $"[{expectedDutyKey}] EncounterScriptCompiler failed: {hostLoaded.ErrorSummary}");
        Assert.NotNull(hostLoaded.Script);
        Assert.Equal(expectedDutyKey, hostLoaded.Script!.DutyKey, ignoreCase: true);

        return weak;
    }
}
