using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary><see cref="DutyFlowScriptHost"/> 后台异步预编译、框架线程提交与取消卸载测试。</summary>
public sealed class DutyFlowScriptHostAsyncTests
{
    private const uint SastashaTerritoryId = 1036u;

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return Assert.IsType<DirectoryInfo>(dir).FullName;
    }

    private static string CreateTempDirectory(string prefix)
    {
        var path = Path.Combine(Path.GetTempPath(), $"{prefix}_{Guid.NewGuid():N}");
        Directory.CreateDirectory(path);
        return path;
    }

    private static void TryDeleteDirectory(string path)
    {
        try
        {
            if (Directory.Exists(path))
                Directory.Delete(path, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Ignore transient unloaded assembly file locks on Windows.
        }
    }

    [Fact]
    public async Task TryResolveNonBlockingReturnsPendingAndPromotesToReadyViaFrameworkDispatcher()
    {
        var tempRoot = CreateTempDirectory("df_async_host");
        var scriptsDir = Path.Combine(tempRoot, "flow-scripts");
        var cacheDir = Path.Combine(tempRoot, "cache");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "demo_async.cs"), """
            namespace DemoFlowScripts;

            public sealed class DemoAsyncScript : IDutyFlowScript
            {
                public string ScriptKey => "demo_async";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
            }
            """);

        try
        {
            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();
            using var host = DutyFlowScriptHost.CreateForDirectory(scriptsDir, cacheDir, dispatcher);

            var status = host.TryResolveNonBlocking("demo_async", null, 0u, out var script, out var error);
            Assert.Equal(DutyFlowScriptResolveStatus.Pending, status);
            Assert.Null(script);
            Assert.Equal(string.Empty, error);

            // 重复触发 Prewarm 应幂等去重，不抛异常。
            host.Prewarm(["demo_async"]);

            for (var i = 0; i < 400; i++)
            {
                dispatcher.OnFrameworkUpdate();
                status = host.TryResolveNonBlocking("demo_async", null, 0u, out script, out error);
                if (status != DutyFlowScriptResolveStatus.Pending)
                    break;
                await Task.Delay(25, TestContext.Current.CancellationToken);
            }

            Assert.Equal(DutyFlowScriptResolveStatus.Ready, status);
            Assert.NotNull(script);
            Assert.Equal("demo_async", script!.ScriptKey);
            Assert.Equal(1, host.LoadedScriptCount);
        }
        finally
        {
            TryDeleteDirectory(tempRoot);
        }
    }

    [Fact]
    public async Task UnloadAllAndDisposeDuringInFlightCompileCleanlyDiscardAndReleaseContexts()
    {
        var tempRoot = CreateTempDirectory("df_async_cancel");
        var scriptsDir = Path.Combine(tempRoot, "flow-scripts");
        var cacheDir = Path.Combine(tempRoot, "cache");
        Directory.CreateDirectory(scriptsDir);
        File.WriteAllText(Path.Combine(scriptsDir, "cancel_me.cs"), """
            namespace DemoFlowScripts;

            public sealed class CancelMeScript : IDutyFlowScript
            {
                public string ScriptKey => "cancel_me";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
            }
            """);

        try
        {
            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();
            var host = DutyFlowScriptHost.CreateForDirectory(scriptsDir, cacheDir, dispatcher);

            host.Prewarm(["cancel_me"]);
            // 立即卸载取消在途编译。
            host.UnloadAll();
            Assert.True(host.WaitForPendingForTest(15_000));
            dispatcher.OnFrameworkUpdate();
            Assert.Equal(0, host.LoadedScriptCount);

            // 再次预热后立即 Dispose，不得抛 ObjectDisposedException 或残留载荷。
            host.Prewarm(["cancel_me"]);
            host.Dispose();
            await Task.Delay(100, TestContext.Current.CancellationToken);
            dispatcher.OnFrameworkUpdate();
            Assert.Equal(0, host.LoadedScriptCount);
        }
        finally
        {
            TryDeleteDirectory(tempRoot);
        }
    }

    [Fact]
    public async Task PrewarmForTerritoryResolvesOfficialPackFlowScriptAsynchronously()
    {
        var repoRoot = FindRepoRoot();
        var tempConfigDir = CreateTempDirectory("df_pack_prewarm");
        try
        {
            var layout = new RuntimePathLayout(
                RuntimeRoot: tempConfigDir,
                CoreDirectory: AppContext.BaseDirectory,
                ResourcesDirectory: tempConfigDir,
                AcrRootDirectory: tempConfigDir,
                TimelineSkillsDirectory: tempConfigDir,
                LogDirectory: Path.Combine(tempConfigDir, "Log"),
                PacksDirectory: Path.Combine(tempConfigDir, "Packs"),
                BundledAcrRootDirectory: null,
                ToolsDirectory: null,
                DataRootDirectory: tempConfigDir,
                BundledPacksDirectory: Path.Combine(repoRoot, "data", "packs"));

            var dispatcher = new FrameworkDispatcher();
            dispatcher.MarkFrameworkThread();
            using var host = new DutyFlowScriptHost(new Configuration(), layout, dispatcher);

            host.PrewarmForTerritory(SastashaTerritoryId);

            DutyFlowScriptResolveStatus status = DutyFlowScriptResolveStatus.Pending;
            IDutyFlowScript? script = null;
            var error = string.Empty;
            for (var i = 0; i < 400; i++)
            {
                dispatcher.OnFrameworkUpdate();
                status = host.TryResolveNonBlocking("1036_sastasha", "d01sastasha", SastashaTerritoryId, out script, out error);
                if (status != DutyFlowScriptResolveStatus.Pending)
                    break;
                await Task.Delay(25, TestContext.Current.CancellationToken);
            }

            Assert.True(status == DutyFlowScriptResolveStatus.Ready, $"Expected Ready for 1036_sastasha, got {status}: {error}");
            Assert.NotNull(script);
            Assert.Equal("1036_sastasha", script!.ScriptKey);
        }
        finally
        {
            TryDeleteDirectory(tempConfigDir);
        }
    }
}
