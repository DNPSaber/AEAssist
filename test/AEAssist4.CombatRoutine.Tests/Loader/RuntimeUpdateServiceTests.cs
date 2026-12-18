using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using AEAssist4.Loader.Updater;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Loader;

// 更新服务状态机：本地静默启动、在线独立分包管理、进度完成不回退、取消与回滚恢复。
public sealed class RuntimeUpdateServiceTests
{
    [Theory]
    [InlineData("{\"autoUpdate\":false}")]
#if DEBUG
    [InlineData(null)]
    [InlineData("{\"autoUpdate\":true,\"indexUrl\":\"invalid\"}")]
    [InlineData("{\"indexUrl\":\"invalid\"}")]
#endif
    public async Task LocalStartupNeverActivatesUpdateWindow(string? config)
    {
        using var temp = new TemporaryDirectory();
        var path = Path.Combine(temp.Path, "loader.config.json");
        if (config is not null)
            File.WriteAllText(path, config);

        var core = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(core)!);
        File.WriteAllText(core, "installed");
        Assert.True(FileHashing.TryComputeSha256(core, out var size, out var sha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.2.3",
            LocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = size, Sha256 = sha } },
        });

        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log);
        UpdateOutcome? outcome = null;
        service.Completed += result => outcome = result;

        service.Start();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (outcome is null)
        {
            var callback = await callbacks.Reader.ReadAsync(timeout.Token);
            Assert.False(service.Snapshot.IsActive);
            callback();
            Assert.False(service.Snapshot.IsActive);
        }

        Assert.False(outcome.Applied);
#if DEBUG
        Assert.Null(outcome.ReleaseVersion);
#else
        Assert.Equal("1.2.3", outcome.ReleaseVersion);
#endif
        Assert.Equal(temp.Path, outcome.RuntimeRoot);
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);
        Assert.Equal(config, File.Exists(path) ? File.ReadAllText(path) : null);

        // 不能通过一律隐藏更新窗口来掩盖本地 Core 加载失败。
        service.ReportCoreLoadFailure("Core load failed");
        Assert.True(service.Snapshot.IsActive);
        Assert.Equal(UpdateStage.Failed, service.Snapshot.Stage);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task QueuedCompletionIsIgnoredAfterRetryOrDispose(bool retry)
    {
        using var temp = new TemporaryDirectory();
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, httpHandler: null, overrideAutoUpdate: false);
        var completions = 0;
        service.Completed += _ => completions++;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        service.Start();
        var old = await callbacks.Reader.ReadAsync(timeout.Token);
        if (retry) service.Retry();
        else service.Dispose();
        old();
        Assert.Equal(0, completions);
        Assert.NotEqual(UpdateStage.Completed, service.Snapshot.Stage);
        if (retry)
        {
            var current = await callbacks.Reader.ReadAsync(timeout.Token);
            current();
            Assert.Equal(1, completions);
        }
    }

    [Fact]
    public async Task OnlineStartupEntersReadyAndSeparatesCoreFromOptionalModules()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        var snapshot = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        Assert.Equal("1.0.2", snapshot.SelectedVersion);
        Assert.NotNull(snapshot.Core);
        Assert.Equal(CoreModuleState.NotInstalled, snapshot.Core.State);
        Assert.Equal(2, snapshot.OptionalModules.Count);
        Assert.Equal(OptionalModuleState.NotInstalled, snapshot.OptionalModules[0].State);
        Assert.Equal(OptionalModuleState.NotInstalled, snapshot.OptionalModules[1].State);
        Assert.False(snapshot.HasBatchUpdates);
    }

    [Fact]
    public async Task OptionalModuleInstallAndUninstallStayInReadyWithoutTouchingCore()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);
        var completedRaised = false;
        service.Completed += _ => completedRaised = true;

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.InstallOrUpdateOptionalModule("timeline-skills");
        var afterInstall = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready
                && s.ActiveOperation is null
                && s.OptionalModules.Any(m => m.Id == "timeline-skills" && m.State == OptionalModuleState.UpToDate));

        Assert.False(completedRaised);
        Assert.Equal(CoreModuleState.NotInstalled, afterInstall.Core!.State);
        Assert.True(File.Exists(Path.Combine(temp.Path, "TimelineSkills", "cli", "tool.dll")));

        service.UninstallOptionalModule("timeline-skills");
        var afterUninstall = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready
                && s.ActiveOperation is null
                && s.OptionalModules.Any(m => m.Id == "timeline-skills" && m.State == OptionalModuleState.NotInstalled));

        Assert.False(completedRaised);
        Assert.False(File.Exists(Path.Combine(temp.Path, "TimelineSkills", "cli", "tool.dll")));
        Assert.Equal(CoreModuleState.NotInstalled, afterUninstall.Core!.State);
    }

    [Fact]
    public async Task UpdateCoreOnlyThenOptionalModuleThenLaunchLocalPreservesPendingApplyUntilConfirmed()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);
        UpdateOutcome? outcome = null;
        service.Completed += result => outcome = result;

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreOnly();
        var afterCore = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready
                && s.ActiveOperation is null
                && s.HasPendingCoreLaunch);

        Assert.Equal(CoreModuleState.PendingLaunch, afterCore.Core!.State);
        Assert.True(File.Exists(Path.Combine(temp.Path, "Core", "AEAssist4.dll")));
        Assert.NotNull(new UpdateStateStore(temp.Path).Load().PendingApply);

        service.InstallOrUpdateOptionalModule("timelines");
        await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready
                && s.ActiveOperation is null
                && s.OptionalModules.Any(m => m.Id == "timelines" && m.State == OptionalModuleState.UpToDate));

        // 可选包操作不应清除 Core 待启动的 PendingApply。
        Assert.NotNull(new UpdateStateStore(temp.Path).Load().PendingApply);

        service.LaunchLocal();
        var cb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        cb();

        Assert.NotNull(outcome);
        Assert.True(outcome.Applied);
        Assert.Equal("1.0.2", outcome.ReleaseVersion);

        service.ConfirmCoreLoaded();
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);
        Assert.False(service.Snapshot.IsActive);
        Assert.Null(new UpdateStateStore(temp.Path).Load().PendingApply);
    }

    [Fact]
    public async Task UpdateCoreAndLaunchNeverRevertsToApplyingAfterCompleted()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);
        UpdateOutcome? outcome = null;
        service.Completed += result => outcome = result;

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreAndLaunch();
        var cb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        cb();

        Assert.NotNull(outcome);
        Assert.True(outcome.Applied);
        service.ConfirmCoreLoaded();

        // 确认加载后快照必须稳定处于 Completed，绝不被滞后进度覆盖。
        await Task.Delay(100, TestContext.Current.CancellationToken);
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);
        Assert.False(service.Snapshot.IsActive);
    }

    [Fact]
    public async Task RollbackAndRetryFollowedByConfirmCoreLoadedTransitionsToCompleted()
    {
        using var temp = new TemporaryDirectory();
        var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
        var oldBytes = "old-core"u8.ToArray();
        File.WriteAllBytes(corePath, oldBytes);
        Assert.True(FileHashing.TryComputeSha256(corePath, out var oldSize, out var oldSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.1",
            ReleaseId = "1.0.1",
            ManagedFiles = ["Core/AEAssist4.dll"],
            LocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = oldSize, Sha256 = oldSha } },
        });

        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreAndLaunch();
        var launchCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        launchCb();

        string? restoredVersion = null;
        service.RollbackAndRetry(v => restoredVersion = v);
        var rollbackCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        rollbackCb();

        Assert.Equal("1.0.1", restoredVersion);
        Assert.Equal(oldBytes, File.ReadAllBytes(corePath));

        service.ConfirmCoreLoaded();
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);
        Assert.False(service.Snapshot.IsActive);
    }

    [Fact]
    public async Task CancelDuringDownloadReturnsCleanlyToReady()
    {
        using var temp = new TemporaryDirectory();
        var downloadEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = CreateReleaseServer("1.0.2", onFileRequest: async (_, ct) =>
        {
            downloadEntered.TrySetResult();
            await Task.Delay(TimeSpan.FromSeconds(30), ct);
            return null;
        });

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.InstallOrUpdateOptionalModule("timeline-skills");
        await downloadEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await WaitForAsync(service, s => s.ActiveOperation is { CanCancel: true });

        service.CancelCurrentOperation();
        var afterCancel = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.StatusNotice is not null);

        Assert.NotNull(afterCancel.StatusNotice);
        Assert.False(File.Exists(Path.Combine(temp.Path, "TimelineSkills", "cli", "tool.dll")));
    }

    [Fact]
    public async Task ReportCoreLoadFailureWithCatalogReturnsToReadyWithErrorBanner()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.ReportCoreLoadFailure("load boom");
        Assert.Equal(UpdateStage.Ready, service.Snapshot.Stage);
        Assert.Equal("load boom", service.Snapshot.Error);
        Assert.True(service.Snapshot.IsActive);
    }

    [Fact]
    public async Task OnlineStartupAutoUpdatesLoaderToPendingReload()
    {
        using var temp = new TemporaryDirectory();
        var loaderDll = Path.Combine(temp.Path, "AEAssist4.Loader.dll");
        var loaderJson = Path.Combine(temp.Path, "AEAssist4.Loader.json");
        File.WriteAllBytes(loaderDll, "old-loader-dll"u8.ToArray());
        File.WriteAllBytes(loaderJson, "{}"u8.ToArray());

        var newLoaderDll = "new-loader-dll-v106"u8.ToArray();
        var newLoaderJson = "{\"name\":\"AEAssist4\"}"u8.ToArray();
        var server = CreateReleaseServer(
            "1.0.6",
            loaderBytes: (newLoaderDll, newLoaderJson));

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            server,
            overrideAutoUpdate: true,
            overrideLoaderVersion: "1.0.5");

        service.Start();
        var snapshot = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        Assert.NotNull(snapshot.Loader);
        Assert.Equal(LoaderUpdateState.PendingReload, snapshot.Loader.State);
        Assert.Equal("1.0.6", snapshot.Loader.TargetVersion);
        Assert.False(snapshot.Loader.RequiresReloadForSelectedCore);
        Assert.Equal(newLoaderDll, File.ReadAllBytes(loaderDll));
        Assert.Equal(newLoaderJson, File.ReadAllBytes(loaderJson));
    }

    [Fact]
    public async Task HighMinLoaderVersionStillAutoUpdatesLoaderAndBlocksCoreUntilReload()
    {
        using var temp = new TemporaryDirectory();
        var loaderDll = Path.Combine(temp.Path, "AEAssist4.Loader.dll");
        var loaderJson = Path.Combine(temp.Path, "AEAssist4.Loader.json");
        File.WriteAllBytes(loaderDll, "old-loader"u8.ToArray());
        File.WriteAllBytes(loaderJson, "{}"u8.ToArray());

        var newLoaderDll = "new-loader-for-minver"u8.ToArray();
        var newLoaderJson = "{}"u8.ToArray();
        var server = CreateReleaseServer(
            "1.0.6",
            minLoaderVersion: "9.9.9.9",
            loaderBytes: (newLoaderDll, newLoaderJson));

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            server,
            overrideAutoUpdate: true,
            overrideLoaderVersion: "1.0.5");

        service.Start();
        var snapshot = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        Assert.NotNull(snapshot.Loader);
        Assert.Equal(LoaderUpdateState.PendingReload, snapshot.Loader.State);
        Assert.True(snapshot.Loader.RequiresReloadForSelectedCore);
        Assert.Equal(newLoaderDll, File.ReadAllBytes(loaderDll));

        // 未重载前，尝试更新 Core 会被拦截并提示需先重载。
        service.UpdateCoreOnly();
        var afterCoreAttempt = await WaitForAsync(service, s => s.Error is not null);
        Assert.Contains("Loader", afterCoreAttempt.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(File.Exists(Path.Combine(temp.Path, "Core", "AEAssist4.dll")));
    }

    [Fact]
    public async Task ManualUpdateLoaderOnlySucceedsWhenAutoUpdateLoaderIsDisabled()
    {
        using var temp = new TemporaryDirectory();
        File.WriteAllText(Path.Combine(temp.Path, "loader.config.json"), "{\"autoUpdate\":true,\"autoUpdateLoader\":false}");
        var loaderDll = Path.Combine(temp.Path, "AEAssist4.Loader.dll");
        var loaderJson = Path.Combine(temp.Path, "AEAssist4.Loader.json");
        var oldBytes = "old-loader"u8.ToArray();
        File.WriteAllBytes(loaderDll, oldBytes);
        File.WriteAllBytes(loaderJson, "{}"u8.ToArray());

        var newLoaderDll = "manual-new-loader"u8.ToArray();
        var newLoaderJson = "{}"u8.ToArray();
        var server = CreateReleaseServer(
            "1.0.6",
            loaderBytes: (newLoaderDll, newLoaderJson));

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            server,
            overrideAutoUpdate: true,
            overrideLoaderVersion: "1.0.5");

        service.Start();
        var ready = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);
        Assert.Equal(LoaderUpdateState.UpdateAvailable, ready.Loader!.State);
        Assert.Equal(oldBytes, File.ReadAllBytes(loaderDll));

        service.UpdateLoaderOnly();
        var afterManual = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.Loader?.State == LoaderUpdateState.PendingReload);

        Assert.Equal(newLoaderDll, File.ReadAllBytes(loaderDll));
        Assert.NotNull(afterManual.StatusNotice);
    }

    [Fact]
    public async Task SwitchingToOlderCoreVersionNeverDowngradesLoader()
    {
        using var temp = new TemporaryDirectory();
        var loaderDll = Path.Combine(temp.Path, "AEAssist4.Loader.dll");
        var loaderJson = Path.Combine(temp.Path, "AEAssist4.Loader.json");
        var currentLoaderBytes = "current-loader-v106"u8.ToArray();
        File.WriteAllBytes(loaderDll, currentLoaderBytes);
        File.WriteAllBytes(loaderJson, "{}"u8.ToArray());

        var oldLoaderDll = "old-loader-v105"u8.ToArray();
        var oldLoaderJson = "{}"u8.ToArray();
        var coreBytes = "core-payload"u8.ToArray();
        var timelineBytes = "timeline-payload"u8.ToArray();
        var skillsBytes = "skills-payload"u8.ToArray();
        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        object BuildManifest(string ver, byte[] lDll, byte[] lJson) => new
        {
            schemaVersion = 1,
            releaseVersion = ver,
            releaseId = ver,
            loader = new
            {
                version = ver,
                files = new object[]
                {
                    new { path = "Loader/AEAssist4.Loader.dll", module = "loader", size = lDll.Length, sha256 = Hash(lDll) },
                    new { path = "Loader/AEAssist4.Loader.json", module = "loader", size = lJson.Length, sha256 = Hash(lJson) },
                },
            },
            files = new object[]
            {
                new { path = "Core/AEAssist4.dll", module = "core", size = coreBytes.Length, sha256 = Hash(coreBytes) },
                new { path = "Timelines/_baseline/m9s.json", module = "timelines", size = timelineBytes.Length, sha256 = Hash(timelineBytes) },
                new { path = "TimelineSkills/cli/tool.dll", module = "timeline-skills", size = skillsBytes.Length, sha256 = Hash(skillsBytes) },
            },
        };

        var indexObj = new
        {
            schemaVersion = 1,
            latest = "1.0.6",
            versions = new[]
            {
                new { version = "1.0.6", releaseId = "1.0.6", fileCount = 3, totalBytes = coreBytes.Length },
                new { version = "1.0.5", releaseId = "1.0.5", fileCount = 3, totalBytes = coreBytes.Length },
            },
        };

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.6", currentLoaderBytes, oldLoaderJson)),
            ["AEAssist4/Release/1.0.5/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.5", oldLoaderDll, oldLoaderJson)),
        };

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            new MockReleaseHandler(routes, null),
            overrideAutoUpdate: true,
            overrideLoaderVersion: "1.0.6");

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.SelectVersion("1.0.5");
        var afterSwitch = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest && s.SelectedVersion == "1.0.5");

        Assert.Equal(LoaderUpdateState.UpToDate, afterSwitch.Loader!.State);
        Assert.Equal(currentLoaderBytes, File.ReadAllBytes(loaderDll));
    }

    [Fact]
    public async Task RefreshAfterUpdateCoreOnlyPreservesPendingLaunchWithoutRollback()
    {
        using var temp = new TemporaryDirectory();
        var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
        var oldCore = "core-101"u8.ToArray();
        File.WriteAllBytes(corePath, oldCore);
        Assert.True(FileHashing.TryComputeSha256(corePath, out var oldSize, out var oldSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.1",
            ReleaseId = "1.0.1",
            ManagedFiles = ["Core/AEAssist4.dll"],
            LocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = oldSize, Sha256 = oldSha } },
        });

        var server = CreateReleaseServer("1.0.2");
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreOnly();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.HasPendingCoreLaunch);

        service.Refresh();
        var afterRefresh = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest && s.ActiveOperation is null);

        Assert.Equal(CoreModuleState.PendingLaunch, afterRefresh.Core!.State);
        Assert.True(afterRefresh.HasPendingCoreLaunch);
        Assert.Equal("core-payload"u8.ToArray(), File.ReadAllBytes(corePath));
        Assert.NotNull(new UpdateStateStore(temp.Path).Load().PendingApply);
    }

    [Fact]
    public async Task SecondCoreSwitchCancelPreservesBaselineAndCompletedSwitchRollsBackToInitialVerified()
    {
        using var temp = new TemporaryDirectory();
        var a105 = "a-105"u8.ToArray();
        var b105 = "b-105"u8.ToArray();
        var a106 = "a-106"u8.ToArray();
        var c106 = "c-106"u8.ToArray();
        var a104 = "a-104"u8.ToArray();
        var b104 = "b-104"u8.ToArray();
        var d104 = "d-104"u8.ToArray();

        var aPath = Path.Combine(temp.Path, "Core", "A.dll");
        var bPath = Path.Combine(temp.Path, "Core", "B.dll");
        var cPath = Path.Combine(temp.Path, "Core", "C.dll");
        var dPath = Path.Combine(temp.Path, "Core", "D.dll");
        var entryPath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        var entryBytes = "core-entry"u8.ToArray();

        Directory.CreateDirectory(Path.GetDirectoryName(aPath)!);
        File.WriteAllBytes(entryPath, entryBytes);
        File.WriteAllBytes(aPath, a105);
        File.WriteAllBytes(bPath, b105);

        Assert.True(FileHashing.TryComputeSha256(entryPath, out var eSize, out var eSha));
        Assert.True(FileHashing.TryComputeSha256(aPath, out var aSize, out var aSha));
        Assert.True(FileHashing.TryComputeSha256(bPath, out var bSize, out var bSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.5",
            ReleaseId = "1.0.5",
            ManagedFiles = ["Core/AEAssist4.dll", "Core/A.dll", "Core/B.dll"],
            LocalFiles =
            {
                ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = eSize, Sha256 = eSha },
                ["Core/A.dll"] = new LocalFileStamp { Size = aSize, Sha256 = aSha },
                ["Core/B.dll"] = new LocalFileStamp { Size = bSize, Sha256 = bSha },
            },
        });

        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        object BuildManifest(string ver, params (string Path, byte[] Bytes)[] coreFiles)
        {
            var files = new List<object>
            {
                new { path = "Core/AEAssist4.dll", module = "core", size = entryBytes.Length, sha256 = Hash(entryBytes) },
            };
            foreach (var (p, bytes) in coreFiles)
                files.Add(new { path = p, module = "core", size = bytes.Length, sha256 = Hash(bytes) });

            return new
            {
                schemaVersion = 1,
                releaseVersion = ver,
                releaseId = ver,
                files,
            };
        }

        var indexObj = new
        {
            schemaVersion = 1,
            latest = "1.0.6",
            versions = new[]
            {
                new { version = "1.0.6", releaseId = "1.0.6", fileCount = 3, totalBytes = entryBytes.Length + a106.Length + c106.Length },
                new { version = "1.0.5", releaseId = "1.0.5", fileCount = 3, totalBytes = entryBytes.Length + a105.Length + b105.Length },
                new { version = "1.0.4", releaseId = "1.0.4", fileCount = 4, totalBytes = entryBytes.Length + a104.Length + b104.Length + d104.Length },
            },
        };

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.6", ("Core/A.dll", a106), ("Core/C.dll", c106))),
            ["AEAssist4/Release/1.0.5/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.5", ("Core/A.dll", a105), ("Core/B.dll", b105))),
            ["AEAssist4/Release/1.0.4/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.4", ("Core/A.dll", a104), ("Core/B.dll", b104), ("Core/D.dll", d104))),
            ["AEAssist4/Release/1.0.6/Core/AEAssist4.dll"] = entryBytes,
            ["AEAssist4/Release/1.0.6/Core/A.dll"] = a106,
            ["AEAssist4/Release/1.0.6/Core/C.dll"] = c106,
            ["AEAssist4/Release/1.0.4/Core/AEAssist4.dll"] = entryBytes,
            ["AEAssist4/Release/1.0.4/Core/A.dll"] = a104,
            ["AEAssist4/Release/1.0.4/Core/B.dll"] = b104,
            ["AEAssist4/Release/1.0.4/Core/D.dll"] = d104,
        };

        var block104 = false;
        var entered104 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new MockReleaseHandler(routes, async (key, ct) =>
        {
            if (block104 && key.Contains("/1.0.4/", StringComparison.Ordinal))
            {
                entered104.TrySetResult();
                await Task.Delay(TimeSpan.FromSeconds(30), ct);
            }
            return null;
        });

        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, handler, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        // 第一步：1.0.5 -> 1.0.6 仅更新不启动。
        service.UpdateCoreOnly();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.HasPendingCoreLaunch);
        Assert.Equal(a106, File.ReadAllBytes(aPath));
        Assert.Equal(c106, File.ReadAllBytes(cPath));
        Assert.False(File.Exists(bPath));

        // 第二步：切到 1.0.4 并在下载时取消，原先 1.0.5 基线 PendingApply 不得被抹除。
        service.SelectVersion("1.0.4");
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest && s.SelectedVersion == "1.0.4");

        block104 = true;
        service.UpdateCoreOnly();
        await entered104.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await WaitForAsync(service, s => s.ActiveOperation is { CanCancel: true });

        service.CancelCurrentOperation();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.StatusNotice is not null);

        var preservedPending = new UpdateStateStore(temp.Path).Load().PendingApply;
        Assert.NotNull(preservedPending);
        Assert.Equal("1.0.5", preservedPending.PreviousReleaseVersion);
        Assert.True(Directory.Exists(preservedPending.BackupDirectory));

        // 第三步：放行 1.0.4 完成切换，再触发 RollbackAndRetry，应准确退回最初已验证的 1.0.5。
        block104 = false;
        service.UpdateCoreOnly();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.StatusNotice is not null);
        Assert.Equal(a104, File.ReadAllBytes(aPath));
        Assert.Equal(b104, File.ReadAllBytes(bPath));
        Assert.Equal(d104, File.ReadAllBytes(dPath));
        Assert.False(File.Exists(cPath));

        string? restoredVersion = null;
        service.RollbackAndRetry(v => restoredVersion = v);
        var rollbackCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        rollbackCb();

        Assert.Equal("1.0.5", restoredVersion);
        Assert.Equal(a105, File.ReadAllBytes(aPath));
        Assert.Equal(b105, File.ReadAllBytes(bPath));
        Assert.False(File.Exists(cPath));
        Assert.False(File.Exists(dPath));
    }

    [Fact]
    public async Task NewLoaderInstancePreservesCompletedUnlaunchedUpdateAndRollsBackCrashAfterLaunch()
    {
        using var temp = new TemporaryDirectory();
        var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
        var oldCore = "core-101"u8.ToArray();
        File.WriteAllBytes(corePath, oldCore);
        Assert.True(FileHashing.TryComputeSha256(corePath, out var oldSize, out var oldSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.1",
            ReleaseId = "1.0.1",
            ManagedFiles = ["Core/AEAssist4.dll"],
            LocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = oldSize, Sha256 = oldSha } },
        });

        var server1 = CreateReleaseServer("1.0.2");
        var (plugin1, framework1, _, log1) = CreateHostStubs(temp.Path);
        using (var instance1 = new RuntimeUpdateService(plugin1, framework1, log1, server1, overrideAutoUpdate: true))
        {
            instance1.Start();
            await WaitForAsync(instance1, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            instance1.UpdateCoreOnly();
            await WaitForAsync(instance1, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.HasPendingCoreLaunch);
        }

        var persistedAfterApply = new UpdateStateStore(temp.Path).Load().PendingApply;
        Assert.NotNull(persistedAfterApply);
        Assert.True(persistedAfterApply.ApplyCompleted);
        Assert.False(persistedAfterApply.LaunchAttempted);

        // 模拟用户重载了新的 Loader 实例：尚未尝试启动 Core，不能误回滚，应以 PendingLaunch 承接。
        var server2 = CreateReleaseServer("1.0.2");
        var (plugin2, framework2, callbacks2, log2) = CreateHostStubs(temp.Path);
        using (var instance2 = new RuntimeUpdateService(plugin2, framework2, log2, server2, overrideAutoUpdate: true))
        {
            instance2.Start();
            var reloaded = await WaitForAsync(instance2, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            Assert.Equal(CoreModuleState.PendingLaunch, reloaded.Core!.State);
            Assert.True(reloaded.HasPendingCoreLaunch);
            Assert.Equal("core-payload"u8.ToArray(), File.ReadAllBytes(corePath));

            // 模拟点击启动但 Core 加载崩在 ConfirmCoreLoaded 之前。
            instance2.LaunchLocal();
            var cb = await callbacks2.Reader.ReadAsync(TestContext.Current.CancellationToken);
            cb();
        }

        var crashedPending = new UpdateStateStore(temp.Path).Load().PendingApply;
        Assert.NotNull(crashedPending);
        Assert.True(crashedPending.LaunchAttempted);

        // 再次启动时应识别 LaunchAttempted == true 并执行回滚。
        var server3 = CreateReleaseServer("1.0.2");
        var (plugin3, framework3, _, log3) = CreateHostStubs(temp.Path);
        using var instance3 = new RuntimeUpdateService(plugin3, framework3, log3, server3, overrideAutoUpdate: true);
        instance3.Start();
        var recovered = await WaitForAsync(instance3, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        Assert.Equal("1.0.1", recovered.ReleaseVersion);
        Assert.Equal(oldCore, File.ReadAllBytes(corePath));
        Assert.Null(new UpdateStateStore(temp.Path).Load().PendingApply);
    }

    [Fact]
    public async Task UpdateAllInstalledUpdatesCoreAndInstalledOptionalsAndSkipsCoreWhenLoaderReloadRequired()
    {
        // 第一部分：Core 与已装可选包同时更新，跳过未装可选包。
        using (var temp = new TemporaryDirectory())
        {
            var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
            var tlPath = Path.Combine(temp.Path, "Timelines", "_baseline", "m9s.json");
            Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(tlPath)!);
            File.WriteAllBytes(corePath, "old-core"u8.ToArray());
            File.WriteAllBytes(tlPath, "old-tl"u8.ToArray());

            new UpdateStateStore(temp.Path).Save(new UpdateState
            {
                RuntimeRoot = temp.Path,
                ReleaseVersion = "1.0.1",
                ReleaseId = "1.0.1",
                ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/m9s.json"],
                ModuleVersions = { ["timelines"] = "1.0.1" },
            });

            var server = CreateReleaseServer("1.0.2");
            var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
            using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

            service.Start();
            await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            service.UpdateAllInstalled();
            var done = await WaitForAsync(
                service,
                s => s.Stage == UpdateStage.Ready
                    && s.ActiveOperation is null
                    && s.HasPendingCoreLaunch
                    && s.OptionalModules.Any(m => m.Id == "timelines" && m.State == OptionalModuleState.UpToDate));

            Assert.Equal("core-payload"u8.ToArray(), File.ReadAllBytes(corePath));
            Assert.Equal("timeline-payload"u8.ToArray(), File.ReadAllBytes(tlPath));
            Assert.False(File.Exists(Path.Combine(temp.Path, "TimelineSkills", "cli", "tool.dll")));
            Assert.Equal(OptionalModuleState.NotInstalled, done.OptionalModules.Single(m => m.Id == "timeline-skills").State);
        }

        // 第二部分：Core 被 minLoaderVersion 阻塞时，仍应更新已安装的可选内容包。
        using (var temp = new TemporaryDirectory())
        {
            var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
            var tlPath = Path.Combine(temp.Path, "Timelines", "_baseline", "m9s.json");
            Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
            Directory.CreateDirectory(Path.GetDirectoryName(tlPath)!);
            var oldCore = "old-core"u8.ToArray();
            File.WriteAllBytes(corePath, oldCore);
            File.WriteAllBytes(tlPath, "old-tl"u8.ToArray());

            new UpdateStateStore(temp.Path).Save(new UpdateState
            {
                RuntimeRoot = temp.Path,
                ReleaseVersion = "1.0.1",
                ReleaseId = "1.0.1",
                ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/m9s.json"],
                ModuleVersions = { ["timelines"] = "1.0.1" },
            });

            var server = CreateReleaseServer("1.0.2", minLoaderVersion: "9.9.9.9");
            var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
            using var service = new RuntimeUpdateService(
                plugin,
                framework,
                log,
                server,
                overrideAutoUpdate: true,
                overrideLoaderVersion: "1.0.1");

            service.Start();
            await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            service.UpdateAllInstalled();
            var done = await WaitForAsync(
                service,
                s => s.Stage == UpdateStage.Ready
                    && s.ActiveOperation is null
                    && s.OptionalModules.Any(m => m.Id == "timelines" && m.State == OptionalModuleState.UpToDate));

            Assert.Equal(oldCore, File.ReadAllBytes(corePath));
            Assert.Equal("timeline-payload"u8.ToArray(), File.ReadAllBytes(tlPath));
            Assert.Null(done.Error);
            Assert.NotNull(done.StatusNotice);
        }
    }

    [Fact]
    public async Task OperationButtonsImmediatelyEnterPreparingAndProgressNeverQuarantinesStateFile()
    {
        using var temp = new TemporaryDirectory();
        var loaderDll = Path.Combine(temp.Path, "AEAssist4.Loader.dll");
        var loaderJson = Path.Combine(temp.Path, "AEAssist4.Loader.json");
        File.WriteAllBytes(loaderDll, "old-loader"u8.ToArray());
        File.WriteAllBytes(loaderJson, "{}"u8.ToArray());
        File.WriteAllText(Path.Combine(temp.Path, "loader.config.json"), "{\"autoUpdate\":true,\"autoUpdateLoader\":false}");

        var downloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var server = CreateReleaseServer(
            "1.0.6",
            onFileRequest: async (_, ct) =>
            {
                downloadGate.TrySetResult();
                await releaseDownload.Task.WaitAsync(ct);
                return null;
            },
            loaderBytes: ("new-loader"u8.ToArray(), "{}"u8.ToArray()));

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            server,
            overrideAutoUpdate: true,
            overrideLoaderVersion: "1.0.5");

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        // Loader 按钮同步进入 Preparing。
        service.UpdateLoaderOnly();
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);
        service.CancelCurrentOperation();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null);

        // 可选包安装与一键更新按钮同步进入 Preparing。
        service.InstallOrUpdateOptionalModule("timelines");
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);
        service.CancelCurrentOperation();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null);

        service.UninstallOptionalModule("timelines");
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);
        Assert.False(service.Snapshot.ActiveOperation?.CanCancel ?? true);
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null);

        service.UpdateAllInstalled();
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);
        service.CancelCurrentOperation();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null);

        Assert.Equal("short.dll", UpdateWindow.EllipsizePathStart("short.dll", 48));
        var truncated = UpdateWindow.EllipsizePathStart(new string('a', 60) + "/Tail.dll", 20);
        Assert.Equal(20, truncated.Length);
        Assert.StartsWith("...", truncated, StringComparison.Ordinal);
        Assert.EndsWith("/Tail.dll", truncated, StringComparison.Ordinal);

        // Core 按钮同步进入 Preparing。
        downloadGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        releaseDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        service.UpdateCoreOnly();
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);

        await downloadGate.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

        // 在 Downloading / Applying 期间故意损坏 runtime-state.json，验证 OnOperationProgress 绝不读盘隔离。
        var statePath = Path.Combine(temp.Path, "runtime-state.json");
        var savedState = File.ReadAllText(statePath);
        File.WriteAllText(statePath, "{broken-state");

        var currentSnap = service.Snapshot;
        var opIdField = typeof(RuntimeUpdateService).GetField("_activeOperationId", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var activeOpId = (long)opIdField.GetValue(service)!;

        service.OnOperationProgress(activeOpId, "core", "Core", new UpdateProgress(UpdateOperationPhase.Applying, 0, 2, 0, 10, "Core/A.dll"));
        Assert.Equal(UpdateOperationPhase.Applying, service.Snapshot.ActiveOperation?.Phase);
        service.OnOperationProgress(activeOpId, "core", "Core", new UpdateProgress(UpdateOperationPhase.Applying, 2, 2, 10, 10, "Core/B.dll"));
        Assert.Equal(2, service.Snapshot.ActiveOperation?.CompletedFiles);
        Assert.Empty(Directory.EnumerateFiles(temp.Path, "runtime-state.json.corrupt-*"));

        File.WriteAllText(statePath, savedState);
        releaseDownload.TrySetResult();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.HasPendingCoreLaunch);
    }

    [Fact]
    public async Task CompleteDispatchFailureAllowsRetryAndRollbackAbortInvokesCallback()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.2");
        var plugin = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "GetPluginConfigDirectory" => temp.Path,
            "get_AssemblyLocation" => new FileInfo(Path.Combine(temp.Path, "AEAssist4.Loader.dll")),
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var callbacks = Channel.CreateUnbounded<Action>();
        var dispatchAttempts = 0;
        var failNextDispatch = true;
        var framework = DispatchProxyStub.Create<IFramework>((method, args) =>
        {
            if (method.Name != nameof(IFramework.RunOnFrameworkThread) || args?[0] is not Action callback)
                return DispatchProxyStub.Default(method.ReturnType);

            dispatchAttempts++;
            if (failNextDispatch)
            {
                failNextDispatch = false;
                throw new InvalidOperationException("Simulated framework thread failure");
            }

            callbacks.Writer.TryWrite(callback);
            return Task.CompletedTask;
        });
        var log = DispatchProxyStub.Create<IPluginLog>((method, _) => DispatchProxyStub.Default(method.ReturnType));

        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);
        UpdateOutcome? outcome = null;
        service.Completed += result => outcome = result;

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        // 首次 Complete 投递框架线程抛异常，恢复 Ready 后仍可重试。
        service.UpdateCoreAndLaunch();
        var failedDispatch = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.Error is not null);
        Assert.Contains("framework thread", failedDispatch.Error, StringComparison.OrdinalIgnoreCase);

        // 再次调用 UpdateCoreAndLaunch 应可正常触发完成回调。
        service.UpdateCoreAndLaunch();
        var launchCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        launchCb();
        Assert.NotNull(outcome);
        service.ConfirmCoreLoaded();
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);

        // RollbackAndRetry 在投递框架线程抛异常时，应调用 onAborted。
        failNextDispatch = true;
        var abortedTcs = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        service.RollbackAndRetry(_ => { }, err => abortedTcs.TrySetResult(err));
        var abortErr = await abortedTcs.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.False(string.IsNullOrWhiteSpace(abortErr));
    }

    [Fact]
    public async Task CancelDuringMultiFileDownloadAndLockWaitNeverThrowsObjectDisposedAndReturnsReady()
    {
        // 第一部分：多文件并发下载及批次切换期间执行取消（含重复取消），不抛出 ObjectDisposedException 且 cleanly 回到 Ready。
        using (var temp = new TemporaryDirectory())
        {
            static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
            var filePayloads = Enumerable.Range(1, 6)
                .ToDictionary(
                    i => i == 1 ? "Core/AEAssist4.dll" : $"Core/Part{i}.dll",
                    i => Encoding.UTF8.GetBytes($"payload-{i}"));

            var manifestObj = new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.2",
                releaseId = "1.0.2",
                files = filePayloads.Select(pair => (object)new
                {
                    path = pair.Key,
                    module = "core",
                    size = pair.Value.Length,
                    sha256 = Hash(pair.Value),
                }).ToArray(),
            };
            var indexObj = new
            {
                schemaVersion = 1,
                latest = "1.0.2",
                versions = new[]
                {
                    new
                    {
                        version = "1.0.2",
                        releaseId = "1.0.2",
                        fileCount = filePayloads.Count,
                        totalBytes = filePayloads.Values.Sum(v => v.Length),
                    },
                },
            };

            var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
                ["AEAssist4/Release/1.0.2/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifestObj),
            };
            foreach (var pair in filePayloads)
                routes[$"AEAssist4/Release/1.0.2/{pair.Key}"] = pair.Value;

            var stalledEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var handler = new MockReleaseHandler(routes, async (key, ct) =>
            {
                if (key.EndsWith("Part4.dll", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith("Part5.dll", StringComparison.OrdinalIgnoreCase)
                    || key.EndsWith("Part6.dll", StringComparison.OrdinalIgnoreCase))
                {
                    stalledEntered.TrySetResult();
                    await Task.Delay(TimeSpan.FromSeconds(30), ct);
                }

                return null;
            });

            var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
            using var service = new RuntimeUpdateService(plugin, framework, log, handler, overrideAutoUpdate: true);

            service.Start();
            await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            service.UpdateCoreOnly();
            await stalledEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
            await WaitForAsync(service, s => s.ActiveOperation is { CanCancel: true });

            service.CancelCurrentOperation();
            service.CancelCurrentOperation();

            var afterCancel = await WaitForAsync(
                service,
                s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.StatusNotice is not null);

            Assert.Null(afterCancel.Error);
            Assert.Equal(service.Localization.Get("updater.notice.cancelled"), afterCancel.StatusNotice);
            if (File.Exists(service.LogPath))
                Assert.DoesNotContain("ObjectDisposedException", File.ReadAllText(service.LogPath), StringComparison.Ordinal);
        }

        // 第二部分：AcquireLockAsync 持锁等待期间取消，同样不抛出 ObjectDisposedException 且 cleanly 回到 Ready。
        using (var temp = new TemporaryDirectory())
        {
            var server = CreateReleaseServer("1.0.2");
            var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
            using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

            service.Start();
            await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

            var lockPath = Path.Combine(temp.Path, "update.lock");
            using var externalLock = new FileStream(
                lockPath,
                FileMode.OpenOrCreate,
                FileAccess.ReadWrite,
                FileShare.None,
                bufferSize: 1,
                options: FileOptions.DeleteOnClose);

            service.UpdateCoreOnly();
            Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation?.Phase);

            await Task.Delay(60, TestContext.Current.CancellationToken);
            service.CancelCurrentOperation();

            var afterLockCancel = await WaitForAsync(
                service,
                s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.StatusNotice is not null);

            Assert.Null(afterLockCancel.Error);
            Assert.Equal(service.Localization.Get("updater.notice.cancelled"), afterLockCancel.StatusNotice);
            if (File.Exists(service.LogPath))
                Assert.DoesNotContain("ObjectDisposedException", File.ReadAllText(service.LogPath), StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task RapidSelectVersionIgnoresStaleManifestAndLaunchLocalEntersPreparingImmediately()
    {
        using var temp = new TemporaryDirectory();
        var core106 = "core-106"u8.ToArray();
        var core105 = "core-105-longer"u8.ToArray();
        var core104 = "core-104-target-payload"u8.ToArray();

        var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
        File.WriteAllBytes(corePath, core106);
        Assert.True(FileHashing.TryComputeSha256(corePath, out var installedSize, out var installedSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.6",
            ReleaseId = "1.0.6",
            ManagedFiles = ["Core/AEAssist4.dll"],
            LocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = installedSize, Sha256 = installedSha } },
        });

        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        static object BuildManifest(string ver, byte[] coreBytes) => new
        {
            schemaVersion = 1,
            releaseVersion = ver,
            releaseId = ver,
            files = new object[]
            {
                new { path = "Core/AEAssist4.dll", module = "core", size = coreBytes.Length, sha256 = Hash(coreBytes) },
            },
        };

        var indexObj = new
        {
            schemaVersion = 1,
            latest = "1.0.6",
            versions = new[]
            {
                new { version = "1.0.6", releaseId = "1.0.6", fileCount = 1, totalBytes = core106.Length },
                new { version = "1.0.5", releaseId = "1.0.5", fileCount = 1, totalBytes = core105.Length },
                new { version = "1.0.4", releaseId = "1.0.4", fileCount = 1, totalBytes = core104.Length },
            },
        };

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.6", core106)),
            ["AEAssist4/Release/1.0.5/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.5", core105)),
            ["AEAssist4/Release/1.0.4/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.4", core104)),
        };

        var manifest105Entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release105 = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new MockReleaseHandler(
            routes,
            onFileRequest: null,
            onJsonRequest: async (key, _) =>
            {
                if (key.Contains("/1.0.5/manifest.json", StringComparison.Ordinal))
                {
                    manifest105Entered.TrySetResult();
                    await release105.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                }

                return null;
            });

        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, handler, overrideAutoUpdate: true);
        var completedCount = 0;
        service.Completed += _ => Interlocked.Increment(ref completedCount);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.SelectVersion("1.0.5");
        await manifest105Entered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.True(service.Snapshot.IsLoadingManifest);
        Assert.Equal("1.0.5", service.Snapshot.SelectedVersion);

        // 在 1.0.5 清单尚未返回时快速切换到 1.0.4，随后再放行慢返回的 1.0.5 清单。
        service.SelectVersion("1.0.4");
        Assert.True(service.Snapshot.IsLoadingManifest);
        Assert.Equal("1.0.4", service.Snapshot.SelectedVersion);

        release105.TrySetResult();
        var afterSwitch = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);
        await Task.Delay(50, TestContext.Current.CancellationToken);

        Assert.Equal("1.0.4", afterSwitch.SelectedVersion);
        Assert.Equal("1.0.4", service.Snapshot.SelectedVersion);
        Assert.Equal("1.0.4", afterSwitch.Core?.TargetVersion);

        // Ready 状态下调用 LaunchLocal() 须同步立即进入不可取消的 Preparing，且拦截连续重入。
        service.LaunchLocal();
        Assert.NotNull(service.Snapshot.ActiveOperation);
        Assert.Equal(UpdateOperationPhase.Preparing, service.Snapshot.ActiveOperation.Phase);
        Assert.False(service.Snapshot.ActiveOperation.CanCancel);

        service.LaunchLocal();
        var cb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        cb();

        Assert.Equal(1, Volatile.Read(ref completedCount));
        service.ConfirmCoreLoaded();
        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);
    }

    [Fact]
    public async Task SecondCoreSwitchMoveFailureRollbackClearsPendingApplyAndResetsSessionPendingFlag()
    {
        using var temp = new TemporaryDirectory();
        var entryBytes = "core-entry"u8.ToArray();
        var a105 = "a-105"u8.ToArray();
        var b105 = "b-105"u8.ToArray();
        var a106 = "a-106"u8.ToArray();
        var c106 = "c-106"u8.ToArray();
        var a104 = "a-104"u8.ToArray();
        var b104 = "b-104"u8.ToArray();
        var d104 = "d-104"u8.ToArray();

        var entryPath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        var aPath = Path.Combine(temp.Path, "Core", "A.dll");
        var bPath = Path.Combine(temp.Path, "Core", "B.dll");
        var cPath = Path.Combine(temp.Path, "Core", "C.dll");
        var dPath = Path.Combine(temp.Path, "Core", "D.dll");

        Directory.CreateDirectory(Path.GetDirectoryName(entryPath)!);
        File.WriteAllBytes(entryPath, entryBytes);
        File.WriteAllBytes(aPath, a105);
        File.WriteAllBytes(bPath, b105);

        Assert.True(FileHashing.TryComputeSha256(entryPath, out var eSize, out var eSha));
        Assert.True(FileHashing.TryComputeSha256(aPath, out var aSize, out var aSha));
        Assert.True(FileHashing.TryComputeSha256(bPath, out var bSize, out var bSha));
        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.5",
            ReleaseId = "1.0.5",
            ManagedFiles = ["Core/AEAssist4.dll", "Core/A.dll", "Core/B.dll"],
            LocalFiles =
            {
                ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = eSize, Sha256 = eSha },
                ["Core/A.dll"] = new LocalFileStamp { Size = aSize, Sha256 = aSha },
                ["Core/B.dll"] = new LocalFileStamp { Size = bSize, Sha256 = bSha },
            },
        });

        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));
        object BuildManifest(string ver, params (string Path, byte[] Bytes)[] coreFiles)
        {
            var files = new List<object>
            {
                new { path = "Core/AEAssist4.dll", module = "core", size = entryBytes.Length, sha256 = Hash(entryBytes) },
            };
            foreach (var (p, bytes) in coreFiles)
                files.Add(new { path = p, module = "core", size = bytes.Length, sha256 = Hash(bytes) });

            return new
            {
                schemaVersion = 1,
                releaseVersion = ver,
                releaseId = ver,
                files,
            };
        }

        var indexObj = new
        {
            schemaVersion = 1,
            latest = "1.0.6",
            versions = new[]
            {
                new { version = "1.0.6", releaseId = "1.0.6", fileCount = 3, totalBytes = entryBytes.Length + a106.Length + c106.Length },
                new { version = "1.0.5", releaseId = "1.0.5", fileCount = 3, totalBytes = entryBytes.Length + a105.Length + b105.Length },
                new { version = "1.0.4", releaseId = "1.0.4", fileCount = 4, totalBytes = entryBytes.Length + a104.Length + b104.Length + d104.Length },
            },
        };

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.6", ("Core/A.dll", a106), ("Core/C.dll", c106))),
            ["AEAssist4/Release/1.0.5/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.5", ("Core/A.dll", a105), ("Core/B.dll", b105))),
            ["AEAssist4/Release/1.0.4/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(BuildManifest("1.0.4", ("Core/A.dll", a104), ("Core/B.dll", b104), ("Core/D.dll", d104))),
            ["AEAssist4/Release/1.0.6/Core/AEAssist4.dll"] = entryBytes,
            ["AEAssist4/Release/1.0.6/Core/A.dll"] = a106,
            ["AEAssist4/Release/1.0.6/Core/C.dll"] = c106,
            ["AEAssist4/Release/1.0.4/Core/AEAssist4.dll"] = entryBytes,
            ["AEAssist4/Release/1.0.4/Core/A.dll"] = a104,
            ["AEAssist4/Release/1.0.4/Core/B.dll"] = b104,
            ["AEAssist4/Release/1.0.4/Core/D.dll"] = d104,
        };

        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(
            plugin,
            framework,
            log,
            new MockReleaseHandler(routes, null),
            overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        // 第一步：1.0.5 -> 1.0.6 更新 Core 不启动，形成会话内待启动态。
        service.UpdateCoreOnly();
        var afterFirst = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.HasPendingCoreLaunch);
        Assert.True(afterFirst.HasPendingCoreLaunch);

        // 第二步：切到 1.0.4 并在目标路径 Core/D.dll 放置同名目录占位，迫使落盘 File.Move 失败回滚至 1.0.5。
        service.SelectVersion("1.0.4");
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest && s.SelectedVersion == "1.0.4");

        Directory.CreateDirectory(dPath);
        service.UpdateCoreOnly();
        var afterFail = await WaitForAsync(
            service,
            s => s.Stage == UpdateStage.Ready && s.ActiveOperation is null && s.Error is not null);

        Assert.False(afterFail.HasPendingCoreLaunch);
        Assert.Equal("1.0.5", afterFail.ReleaseVersion);
        Assert.Null(new UpdateStateStore(temp.Path).Load().PendingApply);
        Assert.Equal(a105, File.ReadAllBytes(aPath));
        Assert.Equal(b105, File.ReadAllBytes(bPath));
        Assert.False(File.Exists(cPath));
    }

    [Fact]
    public async Task ConcurrentDisposeWhileCoreAndLoaderRequestsHangLeavesNoUnobservedErrorsOrLoaderFailureLog()
    {
        var unobserved = new List<Exception>();
        void OnUnobserved(object? sender, UnobservedTaskExceptionEventArgs e)
        {
            var text = e.Exception.ToString();
            if (text.Contains("RuntimeUpdateService", StringComparison.Ordinal)
                || text.Contains("LoaderSelfUpdater", StringComparison.Ordinal)
                || text.Contains("UpdateInstaller", StringComparison.Ordinal)
                || text.Contains("HttpContentClient", StringComparison.Ordinal))
            {
                lock (unobserved)
                    unobserved.Add(e.Exception);
            }
        }

        TaskScheduler.UnobservedTaskException += OnUnobserved;
        try
        {
            // 第一部分：UpdateLoaderOnly 挂起于 HTTP 请求时并发 Dispose，不记录误报错也不产生未观察异常。
            using (var temp = new TemporaryDirectory())
            {
                File.WriteAllText(
                    Path.Combine(temp.Path, "loader.config.json"),
                    "{\"autoUpdate\":true,\"autoUpdateLoader\":false}");
                File.WriteAllBytes(Path.Combine(temp.Path, "AEAssist4.Loader.dll"), "old-loader"u8.ToArray());
                File.WriteAllBytes(Path.Combine(temp.Path, "AEAssist4.Loader.json"), "{}"u8.ToArray());

                var loaderEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var server = CreateReleaseServer(
                    "1.0.6",
                    onFileRequest: async (key, ct) =>
                    {
                        if (key.Contains("AEAssist4.Loader.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            loaderEntered.TrySetResult();
                            await Task.Delay(TimeSpan.FromSeconds(30), ct);
                        }

                        return null;
                    },
                    loaderBytes: ("new-loader"u8.ToArray(), "{}"u8.ToArray()));

                var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
                var service = new RuntimeUpdateService(
                    plugin,
                    framework,
                    log,
                    server,
                    overrideAutoUpdate: true,
                    overrideLoaderVersion: "1.0.5");

                service.Start();
                await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

                service.UpdateLoaderOnly();
                await loaderEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

                await Task.WhenAll(
                    Task.Run(() => service.Dispose(), TestContext.Current.CancellationToken),
                    Task.Run(() => service.Dispose(), TestContext.Current.CancellationToken));

                await Task.Delay(80, TestContext.Current.CancellationToken);
                if (File.Exists(service.LogPath))
                {
                    var logText = File.ReadAllText(service.LogPath);
                    Assert.DoesNotContain("Loader self-update failed", logText, StringComparison.Ordinal);
                    Assert.DoesNotContain("ObjectDisposedException", logText, StringComparison.Ordinal);
                }
            }

            // 第二部分：UpdateCoreOnly 挂起超过 Dispose 200ms 等待窗口后才退出，验证跳过门闩销毁不会触发 ObjectDisposedException。
            using (var temp = new TemporaryDirectory())
            {
                var coreEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var releaseCore = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                var server = CreateReleaseServer(
                    "1.0.6",
                    onFileRequest: async (key, _) =>
                    {
                        if (key.Contains("AEAssist4.dll", StringComparison.OrdinalIgnoreCase))
                        {
                            coreEntered.TrySetResult();
                            await releaseCore.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
                        }

                        return null;
                    });

                var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
                var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

                service.Start();
                await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

                service.UpdateCoreOnly();
                await coreEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

                service.Dispose();
                releaseCore.TrySetResult();
                await Task.Delay(80, TestContext.Current.CancellationToken);

                if (File.Exists(service.LogPath))
                    Assert.DoesNotContain("ObjectDisposedException", File.ReadAllText(service.LogPath), StringComparison.Ordinal);
            }

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            lock (unobserved)
                Assert.Empty(unobserved);
        }
        finally
        {
            TaskScheduler.UnobservedTaskException -= OnUnobserved;
        }
    }

    [Fact]
    public async Task IndependentModuleChannelUpdatesAndUpdatesAllWithoutChangingCoreVersion()
    {
        using var temp = new TemporaryDirectory();
        var coreBytesV6 = "core-v6"u8.ToArray();
        var coreBytesV5 = "core-v5"u8.ToArray();
        var tlBytesV6 = "timeline-v6"u8.ToArray();
        var tlBytesV7 = "timeline-v7"u8.ToArray();

        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        var corePath = Path.Combine(temp.Path, "Core", "AEAssist4.dll");
        var tlPath = Path.Combine(temp.Path, "Timelines", "_baseline", "m9s.json");
        Directory.CreateDirectory(Path.GetDirectoryName(corePath)!);
        Directory.CreateDirectory(Path.GetDirectoryName(tlPath)!);
        File.WriteAllBytes(corePath, coreBytesV6);
        File.WriteAllBytes(tlPath, tlBytesV6);

        new UpdateStateStore(temp.Path).Save(new UpdateState
        {
            RuntimeRoot = temp.Path,
            ReleaseVersion = "1.0.6",
            ReleaseId = "1.0.6",
            ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/m9s.json"],
            ModuleVersions = { ["timelines"] = "1.0.6" },
            LocalFiles =
            {
                ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = coreBytesV6.Length, Sha256 = Hash(coreBytesV6) },
            },
        });

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                latest = "1.0.6",
                versions = new[]
                {
                    new { version = "1.0.6", releaseId = "1.0.6", fileCount = 1, totalBytes = coreBytesV6.Length },
                    new { version = "1.0.5", releaseId = "1.0.5", fileCount = 1, totalBytes = coreBytesV5.Length },
                },
                modules = new Dictionary<string, object>
                {
                    ["timelines"] = new
                    {
                        version = "1.0.7",
                        releaseId = "tl107",
                        displayKey = "updater.optional.timelines",
                        defaultSelected = true,
                        fileCount = 1,
                        sizeBytes = tlBytesV7.Length,
                    },
                },
            }),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.6",
                releaseId = "1.0.6",
                optionalModules = Array.Empty<object>(),
                files = new[]
                {
                    new { path = "Core/AEAssist4.dll", module = "core", size = coreBytesV6.Length, sha256 = Hash(coreBytesV6) },
                },
            }),
            ["AEAssist4/Release/1.0.5/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.5",
                releaseId = "1.0.5",
                optionalModules = Array.Empty<object>(),
                files = new[]
                {
                    new { path = "Core/AEAssist4.dll", module = "core", size = coreBytesV5.Length, sha256 = Hash(coreBytesV5) },
                },
            }),
            ["AEAssist4/Release/modules/timelines/1.0.7/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.7",
                releaseId = "tl107",
                optionalModules = new[]
                {
                    new { id = "timelines", displayKey = "updater.optional.timelines", defaultSelected = true, fileCount = 1, sizeBytes = tlBytesV7.Length },
                },
                files = new[]
                {
                    new { path = "Timelines/_baseline/m9s.json", module = "timelines", size = tlBytesV7.Length, sha256 = Hash(tlBytesV7) },
                },
            }),
            ["AEAssist4/Release/1.0.6/Core/AEAssist4.dll"] = coreBytesV6,
            ["AEAssist4/Release/1.0.5/Core/AEAssist4.dll"] = coreBytesV5,
            ["AEAssist4/Release/modules/timelines/1.0.7/Timelines/_baseline/m9s.json"] = tlBytesV7,
        };

        var server = new MockReleaseHandler(routes, null);
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        var ready = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);
        Assert.Equal(CoreModuleState.UpToDate, ready.Core!.State);
        var tlStatus = Assert.Single(ready.OptionalModules);
        Assert.Equal(OptionalModuleState.UpdateAvailable, tlStatus.State);
        Assert.Equal("1.0.6", tlStatus.InstalledVersion);
        Assert.Equal("1.0.7", tlStatus.TargetVersion);

        // 切换 Core 目标版本为旧版，可选包依然锚定独立通道的 1.0.7。
        service.SelectVersion("1.0.5");
        var switched = await WaitForAsync(service, s => s.SelectedVersion == "1.0.5" && !s.IsLoadingManifest);
        Assert.Equal(CoreModuleState.RollbackAvailable, switched.Core!.State);
        Assert.Equal("1.0.7", switched.OptionalModules.Single().TargetVersion);

        service.SelectVersion("1.0.6");
        await WaitForAsync(service, s => s.SelectedVersion == "1.0.6" && !s.IsLoadingManifest);

        service.InstallOrUpdateOptionalModule("timelines");
        var afterMod = await WaitForAsync(
            service,
            s => s.ActiveOperation is null && s.OptionalModules.Single().State == OptionalModuleState.UpToDate);
        Assert.Equal("1.0.7", afterMod.OptionalModules.Single().InstalledVersion);
        Assert.Equal(tlBytesV7, File.ReadAllBytes(tlPath));

        var savedState = new UpdateStateStore(temp.Path).Load();
        Assert.Equal("1.0.6", savedState.ReleaseVersion);
        Assert.Equal("1.0.7", savedState.ModuleVersions["timelines"]);

        // 退回旧版内容后验证 UpdateAllInstalled 能跨通道升级。
        File.WriteAllBytes(corePath, coreBytesV5);
        File.WriteAllBytes(tlPath, tlBytesV6);
        savedState.LocalFiles["Core/AEAssist4.dll"] = new LocalFileStamp { Size = coreBytesV5.Length, Sha256 = Hash(coreBytesV5) };
        savedState.ReleaseVersion = "1.0.5";
        savedState.ModuleVersions["timelines"] = "1.0.6";
        new UpdateStateStore(temp.Path).Save(savedState);

        service.Refresh();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest && s.HasBatchUpdates);

        service.UpdateAllInstalled();
        await WaitForAsync(
            service,
            s => s.ActiveOperation is null
                && s.HasPendingCoreLaunch
                && s.OptionalModules.Single().State == OptionalModuleState.UpToDate);

        Assert.Equal(coreBytesV6, File.ReadAllBytes(corePath));
        Assert.Equal(tlBytesV7, File.ReadAllBytes(tlPath));
    }

    [Fact]
    public async Task IndependentModuleManifestContainingCoreFileIsRejectedWhileCoreStaysLaunchable()
    {
        using var temp = new TemporaryDirectory();
        var coreBytes = "core-v6"u8.ToArray();
        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                latest = "1.0.6",
                versions = new[]
                {
                    new { version = "1.0.6", releaseId = "1.0.6", fileCount = 1, totalBytes = coreBytes.Length },
                },
                modules = new Dictionary<string, object>
                {
                    ["timelines"] = new
                    {
                        version = "1.0.7",
                        releaseId = "bad107",
                        displayKey = "updater.optional.timelines",
                        defaultSelected = true,
                        fileCount = 1,
                        sizeBytes = coreBytes.Length,
                    },
                },
            }),
            ["AEAssist4/Release/1.0.6/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.6",
                releaseId = "1.0.6",
                optionalModules = Array.Empty<object>(),
                files = new[]
                {
                    new { path = "Core/AEAssist4.dll", module = "core", size = coreBytes.Length, sha256 = Hash(coreBytes) },
                },
            }),
            ["AEAssist4/Release/modules/timelines/1.0.7/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = 1,
                releaseVersion = "1.0.7",
                releaseId = "bad107",
                files = new[]
                {
                    new { path = "Core/AEAssist4.dll", module = "core", size = coreBytes.Length, sha256 = Hash(coreBytes) },
                },
            }),
        };

        var server = new MockReleaseHandler(routes, null);
        var (plugin, framework, _, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        var ready = await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);
        Assert.NotNull(ready.Core);
        Assert.Empty(ready.OptionalModules);
        Assert.Contains("out-of-scope", ready.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task FreshInstallRollbackRefreshesReadyStateAndLogsFailureReason()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.9");
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreAndLaunch();
        var launchCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        launchCb();

        string? restoredVersion = "sentinel";
        service.RollbackAndRetry(
            v =>
            {
                restoredVersion = v;
                service.ReportCoreLoadFailure("Core assembly failed to load: FileLoadException: broken dep");
            },
            failureReason: "FileLoadException: broken dep");

        var rollbackCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        rollbackCb();

        Assert.Null(restoredVersion);
        Assert.False(File.Exists(Path.Combine(temp.Path, "Core", "AEAssist4.dll")));
        Assert.Equal(UpdateStage.Ready, service.Snapshot.Stage);
        Assert.NotNull(service.Snapshot.Core);
        Assert.Equal(CoreModuleState.NotInstalled, service.Snapshot.Core.State);
        Assert.False(service.Snapshot.CanContinueWithLocal);
        Assert.False(service.Snapshot.HasPendingCoreLaunch);
        Assert.Equal("Core assembly failed to load: FileLoadException: broken dep", service.Snapshot.Error);

        var logText = File.ReadAllText(service.LogPath);
        Assert.Contains("FileLoadException: broken dep", logText, StringComparison.Ordinal);
        Assert.Contains("Rolled back pending Core update to clean state", logText, StringComparison.Ordinal);
        Assert.Contains("Core load failed: Core assembly failed to load: FileLoadException: broken dep", logText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ReportCoreLoadFailureAfterCompletedWithCatalogReturnsToReadyWithError()
    {
        using var temp = new TemporaryDirectory();
        var server = CreateReleaseServer("1.0.9");
        var (plugin, framework, callbacks, log) = CreateHostStubs(temp.Path);
        using var service = new RuntimeUpdateService(plugin, framework, log, server, overrideAutoUpdate: true);

        service.Start();
        await WaitForAsync(service, s => s.Stage == UpdateStage.Ready && !s.IsLoadingManifest);

        service.UpdateCoreAndLaunch();
        var launchCb = await callbacks.Reader.ReadAsync(TestContext.Current.CancellationToken);
        launchCb();

        Assert.Equal(UpdateStage.Completed, service.Snapshot.Stage);

        service.ReportCoreLoadFailure("load failed");
        Assert.Equal(UpdateStage.Ready, service.Snapshot.Stage);
        Assert.Equal("load failed", service.Snapshot.Error);
        Assert.True(service.Snapshot.IsActive);
        Assert.True(service.Snapshot.CanContinueWithLocal);
    }

    private static (IDalamudPluginInterface Plugin, IFramework Framework, Channel<Action> Callbacks, IPluginLog Log) CreateHostStubs(string dir)
    {
        var plugin = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "GetPluginConfigDirectory" => dir,
            "get_AssemblyLocation" => new FileInfo(Path.Combine(dir, "AEAssist4.Loader.dll")),
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var callbacks = Channel.CreateUnbounded<Action>();
        var framework = DispatchProxyStub.Create<IFramework>((method, args) =>
        {
            if (method.Name != nameof(IFramework.RunOnFrameworkThread) || args?[0] is not Action callback)
                return DispatchProxyStub.Default(method.ReturnType);

            callbacks.Writer.TryWrite(callback);
            return Task.CompletedTask;
        });
        var log = DispatchProxyStub.Create<IPluginLog>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        return (plugin, framework, callbacks, log);
    }

    private static async Task<UpdateSnapshot> WaitForAsync(RuntimeUpdateService service, Func<UpdateSnapshot, bool> predicate)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        cts.CancelAfter(TimeSpan.FromSeconds(5));
        while (!cts.IsCancellationRequested)
        {
            var snap = service.Snapshot;
            if (predicate(snap))
                return snap;
            await Task.Delay(15, cts.Token);
        }

        throw new TimeoutException($"Timed out waiting for snapshot condition. Current stage: {service.Snapshot.Stage}, error: {service.Snapshot.Error}");
    }

    private static MockReleaseHandler CreateReleaseServer(
        string version,
        Func<string, CancellationToken, Task<byte[]?>>? onFileRequest = null,
        string? minLoaderVersion = null,
        (byte[] Dll, byte[] Json)? loaderBytes = null)
    {
        var coreBytes = "core-payload"u8.ToArray();
        var timelineBytes = "timeline-payload"u8.ToArray();
        var skillsBytes = "skills-payload"u8.ToArray();

        static string Hash(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

        object? loaderObj = loaderBytes is { } lb
            ? new
            {
                version,
                files = new object[]
                {
                    new { path = "Loader/AEAssist4.Loader.dll", module = "loader", size = lb.Dll.Length, sha256 = Hash(lb.Dll) },
                    new { path = "Loader/AEAssist4.Loader.json", module = "loader", size = lb.Json.Length, sha256 = Hash(lb.Json) },
                },
            }
            : null;

        var manifestObj = new
        {
            schemaVersion = 1,
            minLoaderVersion,
            releaseVersion = version,
            releaseId = version,
            optionalModules = new object[]
            {
                new
                {
                    id = "timelines",
                    displayKey = "updater.optional.timelines",
                    defaultSelected = true,
                    fileCount = 1,
                    sizeBytes = timelineBytes.Length,
                },
                new
                {
                    id = "timeline-skills",
                    displayKey = "updater.optional.timelineSkills",
                    defaultSelected = false,
                    fileCount = 1,
                    sizeBytes = skillsBytes.Length,
                },
            },
            loader = loaderObj,
            files = new object[]
            {
                new { path = "Core/AEAssist4.dll", module = "core", size = coreBytes.Length, sha256 = Hash(coreBytes) },
                new { path = "Timelines/_baseline/m9s.json", module = "timelines", size = timelineBytes.Length, sha256 = Hash(timelineBytes) },
                new { path = "TimelineSkills/cli/tool.dll", module = "timeline-skills", size = skillsBytes.Length, sha256 = Hash(skillsBytes) },
            },
        };

        var indexObj = new
        {
            schemaVersion = 1,
            latest = version,
            versions = new[]
            {
                new { version, releaseId = version, fileCount = 3, totalBytes = coreBytes.Length + timelineBytes.Length + skillsBytes.Length },
            },
        };

        var routes = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["AEAssist4/Release/versions.json"] = JsonSerializer.SerializeToUtf8Bytes(indexObj),
            [$"AEAssist4/Release/{version}/manifest.json"] = JsonSerializer.SerializeToUtf8Bytes(manifestObj),
            [$"AEAssist4/Release/{version}/Core/AEAssist4.dll"] = coreBytes,
            [$"AEAssist4/Release/{version}/Timelines/_baseline/m9s.json"] = timelineBytes,
            [$"AEAssist4/Release/{version}/TimelineSkills/cli/tool.dll"] = skillsBytes,
        };

        if (loaderBytes is { } lbRoutes)
        {
            routes[$"AEAssist4/Release/{version}/Loader/AEAssist4.Loader.dll"] = lbRoutes.Dll;
            routes[$"AEAssist4/Release/{version}/Loader/AEAssist4.Loader.json"] = lbRoutes.Json;
        }

        return new MockReleaseHandler(routes, onFileRequest);
    }

    private sealed class MockReleaseHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _routes;
        private readonly Func<string, CancellationToken, Task<byte[]?>>? _onFileRequest;
        private readonly Func<string, CancellationToken, Task<byte[]?>>? _onJsonRequest;

        public MockReleaseHandler(
            Dictionary<string, byte[]> routes,
            Func<string, CancellationToken, Task<byte[]?>>? onFileRequest,
            Func<string, CancellationToken, Task<byte[]?>>? onJsonRequest = null)
        {
            _routes = routes;
            _onFileRequest = onFileRequest;
            _onJsonRequest = onJsonRequest;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri?.AbsolutePath.TrimStart('/') ?? string.Empty;
            var isJson = key.EndsWith(".json", StringComparison.OrdinalIgnoreCase);
            var hook = isJson ? _onJsonRequest : _onFileRequest;
            if (hook is not null)
            {
                var overrideBytes = await hook(key, cancellationToken).ConfigureAwait(false);
                if (overrideBytes is not null)
                    return Ok(request, overrideBytes);
            }

            if (!_routes.TryGetValue(key, out var bytes))
                return new HttpResponseMessage(HttpStatusCode.NotFound) { RequestMessage = request };

            return Ok(request, bytes);
        }

        private static HttpResponseMessage Ok(HttpRequestMessage request, byte[] bytes)
        {
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new ByteArrayContent(bytes),
            };
            response.Content.Headers.ContentLength = bytes.Length;
            return response;
        }
    }
}
