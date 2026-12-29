using System.Runtime.CompilerServices;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Scripting;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// B7 性能与回收门禁（Pack v2 适配）：
/// 1. <see cref="CharacterIdentityService"/> 与 <see cref="IContentPackRuntime"/> 稳态查询 10,000 次严格 0 分配；
/// 2. 构造与 DI 初始化严格惰性（零读盘、零快照构建）；
/// 3. <see cref="TimelineScriptLoadContext"/> 释放后可被 GC 完整回收。
/// </summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class ContentPackRuntimePerfTests
{
    private const int WarmupIterations = 256;
    private const int MeasureIterations = 10_000;

    [Fact]
    [Trait("gate", "perf")]
    public void SteadyStateCharacterPollAndSnapshotResolveAllocateZeroBytes()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("perf-zero-alloc");
        var officialDir = Path.Combine(temp.Path, "official", "_official");
        Directory.CreateDirectory(Path.Combine(officialDir, "duties"));
        var sha = ContentPackTestFixtures.WriteFile(
            Path.Combine(officialDir, "duties"),
            "m10s/strategies.json",
            "{\"strategies\":[{\"strategyId\":\"default\"}]}");
        ContentPackTestFixtures.WritePackV2(
            officialDir,
            "_official",
            "official",
            "_official",
            [
                ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", "duties/m10s/strategies.json", sha, e => e["strategyId"] = "default"),
            ],
            "1.0.0",
            forceDutyIndex: true);

        var packsRoot = Path.Combine(temp.Path, "user", "Packs");
        var world = new SimulatedCombatWorld();
        var client = new MockClientState(world);
        var player = new MockPlayerState(world) { ContentId = 0x1234_5678_9ABC_DEF0UL };
        using var identity = new CharacterIdentityService(client, player);
        using var lifecycle = new ContentPackLifecycleService(packsRoot, officialDir);
        using var runtime = new ContentPackRuntimeService(lifecycle, identity);

        // Warm up snapshot, lazy official cache & JIT.
        for (var i = 0; i < WarmupIterations; i++)
        {
            identity.SyncNow();
            _ = runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out _, out _);
            _ = runtime.TryResolveEncounterAxis("m10s", out _);
            _ = runtime.TryResolveJobAxis("m10s", "ai.sam", out _);
            _ = runtime.TryResolveFlowScript("1062_snowcloak", out _);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < MeasureIterations; i++)
        {
            identity.SyncNow();
            _ = runtime.TryResolve("m10s", ContentPackRoles.Strategy, "default", null, out _, out _);
            _ = runtime.TryResolveEncounterAxis("m10s", out _);
            _ = runtime.TryResolveJobAxis("m10s", "ai.sam", out _);
            _ = runtime.TryResolveFlowScript("1062_snowcloak", out _);
        }
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }

    [Fact]
    [Trait("gate", "perf")]
    public void RuntimeInitializationIsStrictlyLazy()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("perf-lazy");
        var installDir = Path.Combine(temp.Path, "installedPlugins", "AEAssist4", "1.0.0.0");
        var configDir = Path.Combine(temp.Path, "pluginConfigs", "AEAssist4");
        var layout = RuntimePathLayout.Resolve(installDir, configDir);
        using var runtime = new ContentPackRuntimeService(layout);

        Assert.False(runtime.IsInitialized);
        Assert.False(Directory.Exists(layout.PacksDirectory));
    }

    [Fact]
    [Trait("gate", "perf")]
    public void TimelineScriptLoadContextIsCollectibleAfterDispose()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("perf-alc");
        var cacheDir = Path.Combine(temp.Path, ".cache");
        var weakRef = CompileLoadAndUnload(temp.Path, cacheDir);

        for (var i = 0; i < 12 && weakRef.IsAlive; i++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        Assert.False(weakRef.IsAlive, "TimelineScriptLoadContext was retained after Dispose().");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CompileLoadAndUnload(string rootDir, string cacheDir)
    {
        const string code = """
            using AEAssist4.CombatRoutine.Contracts;
            public sealed class CollectibleSample : ITimelineJobScript
            {
                public void Configure(ITimelineJobPlan plan) { plan.Phases("*"); }
            }
            """;
        var src = new TimelineScriptSource("CollectibleSample.cs", Path.Combine(rootDir, "CollectibleSample.cs"), code);
        var result = TimelineScriptCompiler.CompileOrLoadFromCache([src], cacheDir, cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(result.Success, string.Join(" | ", result.Diagnostics));
        var weakRef = result.Compiled!.CreateLoadContextWeakReference();
        result.Compiled.Dispose();
        return weakRef;
    }
}
