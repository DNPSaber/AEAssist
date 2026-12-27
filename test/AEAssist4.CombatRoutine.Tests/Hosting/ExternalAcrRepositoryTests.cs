using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Repository;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 外部 ACR 仓库规范、URL 解析、Manifest 校验、按需下载安装（Release 优先与 zip 回退）及安全拦截
/// （SHA-256 / 越界路径 / 禁止宿主 DLL / 缺入口程序集）回归测试。
/// </summary>
public sealed class ExternalAcrRepositoryTests : IDisposable
{
    private readonly List<ServiceProvider> _serviceProviders = [];

    public void Dispose()
    {
        foreach (var provider in _serviceProviders)
            provider.Dispose();
        _serviceProviders.Clear();
    }
    [Fact]
    public void UrlResolverParsesGitHubGiteeAndDirectUrlsAndRejectsUnsafeSchemes()
    {
        Assert.True(AcrRepositoryUrlResolver.TryParse("https://github.com/AEAssistDev/ExampleACRs.git/", out var gh, out var err));
        Assert.Null(err);
        Assert.Equal(AcrRepositoryProvider.GitHub, gh!.Provider);
        Assert.Equal("https://github.com/AEAssistDev/ExampleACRs", gh.NormalizedInputUrl);

        var ghProbes = AcrRepositoryUrlResolver.BuildManifestProbeCandidates(gh);
        Assert.Equal(5, ghProbes.Count);
        Assert.Equal("https://raw.githubusercontent.com/AEAssistDev/ExampleACRs/main/acr-repo.json", ghProbes[0].Uri.AbsoluteUri);
        Assert.Equal("https://cdn.jsdelivr.net/gh/AEAssistDev/ExampleACRs@main/acr-repo.json", ghProbes[1].Uri.AbsoluteUri);
        Assert.Equal("https://raw.githubusercontent.com/AEAssistDev/ExampleACRs/master/acr-repo.json", ghProbes[2].Uri.AbsoluteUri);
        Assert.Equal("https://cdn.jsdelivr.net/gh/AEAssistDev/ExampleACRs@master/acr-repo.json", ghProbes[3].Uri.AbsoluteUri);
        Assert.Equal("https://github.com/AEAssistDev/ExampleACRs/releases/latest/download/acr-repo.json", ghProbes[4].Uri.AbsoluteUri);

        Assert.True(AcrRepositoryUrlResolver.TryParse("https://gitee.com/aeassist/acrs/tree/dev", out var gitee, out _));
        Assert.Equal(AcrRepositoryProvider.Gitee, gitee!.Provider);
        Assert.Equal("https://gitee.com/aeassist/acrs/tree/dev", gitee.NormalizedInputUrl);
        var giteeProbes = AcrRepositoryUrlResolver.BuildManifestProbeCandidates(gitee);
        Assert.Equal(2, giteeProbes.Count);
        Assert.Equal("https://gitee.com/aeassist/acrs/raw/dev/acr-repo.json", giteeProbes[0].Uri.AbsoluteUri);
        Assert.True(giteeProbes[1].IsGiteeLatestReleaseApi);

        Assert.True(AcrRepositoryUrlResolver.TryParse("https://example.com/custom/acr-repo.json", out var direct, out _));
        Assert.Equal(AcrRepositoryProvider.Direct, direct!.Provider);

        Assert.False(AcrRepositoryUrlResolver.TryParse("http://example.com/acr-repo.json", out _, out _));
        Assert.False(AcrRepositoryUrlResolver.TryParse("file:///C:/acr-repo.json", out _, out _));
        Assert.True(AcrRepositoryUrlResolver.TryParse("http://127.0.0.1:8080/acr-repo.json", out _, out _));
    }

    [Fact]
    public void ManifestParserValidatesSchemaFoldersChecksumsAndContractRange()
    {
        var validJson = Encoding.UTF8.GetBytes("""
            {
              "schemaVersion": 1,
              "name": "Sample Repo",
              "packages": [
                {
                  "folderName": "SampleAcr",
                  "version": "1.0.0",
                  "contractVersion": 2,
                  "release": { "tag": "v1.0.0", "asset": "SampleAcr-v1.0.0.zip" },
                  "sha256": "0123456789abcdef0123456789abcdef0123456789abcdef0123456789abcdef"
                }
              ]
            }
            """);

        Assert.True(AcrRepositoryManifest.TryParse(validJson, out var manifest, out var err));
        Assert.Null(err);
        var pkg = Assert.Single(manifest!.Packages);
        Assert.Equal("SampleAcr", pkg.DisplayName);
        Assert.True(AcrRepositoryManifest.IsContractCompatible(pkg.ContractVersion));
        Assert.False(AcrRepositoryManifest.IsContractCompatible(CombatRoutineContractVersion.Current + 1));

        var badFolderJson = Encoding.UTF8.GetBytes("""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "../Escape",
                  "downloadUrl": "https://example.com/a.zip"
                }
              ]
            }
            """);
        Assert.False(AcrRepositoryManifest.TryParse(badFolderJson, out _, out _));

        var missingSourceJson = Encoding.UTF8.GetBytes("""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "NoDownload"
                }
              ]
            }
            """);
        Assert.False(AcrRepositoryManifest.TryParse(missingSourceJson, out _, out _));
    }

    [Fact]
    public async Task ProbeAndInstallPreferReleaseAndFallbackToDownloadUrlAndUninstallCleansUp()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");
        var zipBytes = BuildZip(
            ("DemoAcr/DemoAcr.dll", [1, 2, 3, 4]),
            ("DemoAcr/AEAssist4.ACR.Common.dll", [5, 6, 7, 8]));
        var zipHash = Sha256Hex(zipBytes);

        var manifestJson = $$"""
            {
              "schemaVersion": 1,
              "name": "Demo Repo",
              "packages": [
                {
                  "folderName": "DemoAcr",
                  "packageId": "DemoAcr",
                  "version": "1.2.3",
                  "jobs": ["BRD"],
                  "contractVersion": 2,
                  "release": { "tag": "v1.2.3", "asset": "DemoAcr-v1.2.3.zip" },
                  "downloadUrl": "https://cdn.example.com/DemoAcr-v1.2.3.zip",
                  "sha256": "{{zipHash}}"
                }
              ]
            }
            """;

        var requestedUrls = new List<string>();
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            requestedUrls.Add(url);
            return url switch
            {
                "https://raw.githubusercontent.com/owner/repo/main/acr-repo.json"
                    => StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson),
                // 模拟 Release 404，验证自动回退到 downloadUrl。
                "https://github.com/owner/repo/releases/download/v1.2.3/DemoAcr-v1.2.3.zip"
                    => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
                "https://cdn.example.com/DemoAcr-v1.2.3.zip"
                    => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zipBytes),
                _ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
            };
        });

        var reloaded = new List<string>();
        var unloaded = new List<string>();
        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, reloaded.Add, folder =>
        {
            unloaded.Add(folder);
            return true;
        });

        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://github.com/owner/repo", "Demo", out var addErr));
            Assert.Null(addErr);
            Assert.True(await service.ProbeSourceAsync("https://github.com/owner/repo", ct));

            var snap = service.Snapshot;
            var source = Assert.Single(snap.Sources);
            Assert.Equal(AcrSourceProbeState.Ready, source.State);
            Assert.NotNull(source.Manifest);

            Assert.True(await service.InstallPackageAsync("https://github.com/owner/repo", "DemoAcr", ct));
            Assert.Equal(["DemoAcr"], unloaded);
            Assert.Single(reloaded, "DemoAcr");

            var installedDll = Path.Combine(acrRoot, "DemoAcr", "DemoAcr.dll");
            Assert.True(File.Exists(installedDll));
            Assert.True(File.Exists(Path.Combine(acrRoot, "DemoAcr", AcrPackageInstaller.SourceMetadataFileName)));

            var installedMeta = service.Snapshot.InstalledByFolder["DemoAcr"];
            Assert.Equal("1.2.3", installedMeta.Version);
            Assert.True(installedMeta.ManagedByRepository);

            Assert.Contains("https://github.com/owner/repo/releases/download/v1.2.3/DemoAcr-v1.2.3.zip", requestedUrls);
            Assert.Contains("https://cdn.example.com/DemoAcr-v1.2.3.zip", requestedUrls);

            Assert.True(service.UninstallPackage("DemoAcr"));
            Assert.Equal(["DemoAcr", "DemoAcr"], unloaded);
            Assert.False(Directory.Exists(Path.Combine(acrRoot, "DemoAcr")));
            Assert.False(service.Snapshot.InstalledByFolder.ContainsKey("DemoAcr"));
        }
    }

    [Fact]
    public async Task GiteeLatestReleaseApiResolvesAndDownloadsAsset()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");
        var zipBytes = BuildZip(("GiteeAcr.dll", [9, 8, 7, 6]));
        var zipHash = Sha256Hex(zipBytes);

        var manifestJson = $$"""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "GiteeAcr",
                  "version": "2.0.0",
                  "contractVersion": 2,
                  "release": { "tag": "latest", "asset": "GiteeAcr-v2.0.0.zip" },
                  "sha256": "{{zipHash}}"
                }
              ]
            }
            """;

        var giteeLatestJson = """
            {
              "tag_name": "v2.0.0",
              "assets": [
                {
                  "name": "GiteeAcr-v2.0.0.zip",
                  "browser_download_url": "https://gitee.com/owner/acrs/releases/download/v2.0.0/GiteeAcr-v2.0.0.zip"
                }
              ]
            }
            """;

        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://gitee.com/owner/acrs/raw/main/acr-repo.json"
                => StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson),
            "https://gitee.com/api/v5/repos/owner/acrs/releases/latest"
                => StubHttpMessageHandler.Text(HttpStatusCode.OK, giteeLatestJson),
            "https://gitee.com/owner/acrs/releases/download/v2.0.0/GiteeAcr-v2.0.0.zip"
                => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zipBytes),
            _ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
        });

        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => true);
        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://gitee.com/owner/acrs", null, out _));
            Assert.True(await service.ProbeSourceAsync("https://gitee.com/owner/acrs", ct));
            Assert.True(await service.InstallPackageAsync("https://gitee.com/owner/acrs", "GiteeAcr", ct));
            Assert.True(File.Exists(Path.Combine(acrRoot, "GiteeAcr", "GiteeAcr.dll")));
        }
    }

    [Fact]
    public async Task RejectsChecksumMismatchForbiddenHostAssembliesZipSlipAndMissingEntry()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");

        var validZip = BuildZip(("SafeAcr/SafeAcr.dll", [1, 2]));
        var forbiddenZip = BuildZip(
            ("ForbiddenAcr/ForbiddenAcr.dll", [1]),
            ("ForbiddenAcr/AEAssist4.CombatRoutine.Contracts.dll", [2]));
        var slipZip = BuildZip(("../../../evil.dll", [1]));
        var missingEntryZip = BuildZip(("NoEntryAcr/Other.dll", [1]));

        var manifestJson = $$"""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "SafeAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/safe.zip",
                  "sha256": "{{new string('a', 64)}}"
                },
                {
                  "folderName": "ForbiddenAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/forbidden.zip",
                  "sha256": "{{Sha256Hex(forbiddenZip)}}"
                },
                {
                  "folderName": "SlipAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/slip.zip",
                  "sha256": "{{Sha256Hex(slipZip)}}"
                },
                {
                  "folderName": "NoEntryAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/noentry.zip",
                  "sha256": "{{Sha256Hex(missingEntryZip)}}"
                }
              ]
            }
            """;

        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://127.0.0.1/acr-repo.json" => StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson),
            "https://127.0.0.1/safe.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, validZip),
            "https://127.0.0.1/forbidden.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, forbiddenZip),
            "https://127.0.0.1/slip.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, slipZip),
            "https://127.0.0.1/noentry.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, missingEntryZip),
            _ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
        });

        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => true);
        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            Assert.True(await service.ProbeSourceAsync("https://127.0.0.1/acr-repo.json", ct));

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "SafeAcr", ct));
            Assert.Contains("SHA-256", service.Snapshot.OperationsByFolder["SafeAcr"].Error, StringComparison.OrdinalIgnoreCase);

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "ForbiddenAcr", ct));
            Assert.Contains("Forbidden host assembly", service.Snapshot.OperationsByFolder["ForbiddenAcr"].Error, StringComparison.OrdinalIgnoreCase);

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "SlipAcr", ct));
            Assert.False(File.Exists(Path.Combine(dir.Path, "evil.dll")));

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "NoEntryAcr", ct));
            Assert.Contains("entry assembly", service.Snapshot.OperationsByFolder["NoEntryAcr"].Error, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task RejectsMissingSha256DuringZipAndFileInstallation()
    {
        Assert.False(AcrPackageInstaller.VerifySha256([1, 2, 3], null));
        Assert.False(AcrPackageInstaller.VerifySha256([1, 2, 3], string.Empty));
        Assert.False(AcrPackageInstaller.VerifySha256([1, 2, 3], "   "));

        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");

        var validZip = BuildZip(("NoHashZipAcr/NoHashZipAcr.dll", [1, 2]));
        var dllBytes = new byte[] { 3, 4 };

        var manifestJson = """
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "NoHashZipAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/nohash.zip"
                },
                {
                  "folderName": "NoHashFilesAcr",
                  "contractVersion": 2,
                  "files": [
                    { "path": "NoHashFilesAcr.dll", "url": "https://127.0.0.1/NoHashFilesAcr.dll" }
                  ]
                }
              ]
            }
            """;

        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://127.0.0.1/acr-repo.json" => StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson),
            "https://127.0.0.1/nohash.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, validZip),
            "https://127.0.0.1/NoHashFilesAcr.dll" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, dllBytes),
            _ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
        });

        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => true);
        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            Assert.True(await service.ProbeSourceAsync("https://127.0.0.1/acr-repo.json", ct));

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "NoHashZipAcr", ct));
            Assert.Contains("SHA-256", service.Snapshot.OperationsByFolder["NoHashZipAcr"].Error, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(Path.Combine(acrRoot, "NoHashZipAcr")));

            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "NoHashFilesAcr", ct));
            Assert.Contains("SHA-256", service.Snapshot.OperationsByFolder["NoHashFilesAcr"].Error, StringComparison.OrdinalIgnoreCase);
            Assert.False(Directory.Exists(Path.Combine(acrRoot, "NoHashFilesAcr")));
        }
    }

    [Fact]
    public async Task ConcurrentInstallForSameFolderIsGuardedAndSequentialRetrySucceeds()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");
        var zipBytes = BuildZip(("GuardAcr/GuardAcr.dll", [1, 2, 3]));
        var zipHash = Sha256Hex(zipBytes);

        var manifestJson = $$"""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "GuardAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/guard.zip",
                  "sha256": "{{zipHash}}"
                }
              ]
            }
            """;

        var downloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseDownload = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var zipRequestCount = 0;

        var handler = new AsyncStubHttpMessageHandler(async (req, token) =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            if (url == "https://127.0.0.1/acr-repo.json")
                return StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson);

            if (url == "https://127.0.0.1/guard.zip")
            {
                Interlocked.Increment(ref zipRequestCount);
                downloadStarted.TrySetResult();
                await releaseDownload.Task.WaitAsync(token);
                return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zipBytes);
            }

            return StubHttpMessageHandler.Empty(HttpStatusCode.NotFound);
        });

        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => true);
        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            Assert.True(await service.ProbeSourceAsync("https://127.0.0.1/acr-repo.json", ct));

            var firstTask = service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "GuardAcr", ct);
            await downloadStarted.Task.WaitAsync(ct);

            // 同名包在途安装期间，并发安装请求应被立即拒绝且不覆盖进行中的状态。
            Assert.False(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "guardacr", ct));
            Assert.Equal(AcrPackageOperationState.Downloading, service.Snapshot.OperationsByFolder["GuardAcr"].State);

            releaseDownload.TrySetResult();
            Assert.True(await firstTask);
            Assert.Equal(1, Volatile.Read(ref zipRequestCount));
            Assert.Equal(AcrPackageOperationState.Succeeded, service.Snapshot.OperationsByFolder["GuardAcr"].State);

            // 安装完成后保护锁已释放，后续重新安装应可再次执行。
            Assert.True(await service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "GuardAcr", ct));
            Assert.Equal(2, Volatile.Read(ref zipRequestCount));
        }
    }

    private static HttpMessageHandler CreateDispatchAcrHandler()
    {
        var zipBytes = BuildZip(("DispatchAcr/DispatchAcr.dll", [7, 8, 9]));
        var zipHash = Sha256Hex(zipBytes);

        var manifestJson = $$"""
            {
              "schemaVersion": 1,
              "packages": [
                {
                  "folderName": "DispatchAcr",
                  "contractVersion": 2,
                  "downloadUrl": "https://127.0.0.1/dispatch.zip",
                  "sha256": "{{zipHash}}"
                }
              ]
            }
            """;

        return new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://127.0.0.1/acr-repo.json" => StubHttpMessageHandler.Text(HttpStatusCode.OK, manifestJson),
            "https://127.0.0.1/dispatch.zip" => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zipBytes),
            _ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound),
        });
    }

    [Theory]
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task InterruptedCommitRestoresThePreviousRotation(bool dispatch, bool cancelDuringUnload, bool failReload)
    {
        const string url = "https://127.0.0.1/acr-repo.json";
        const string folder = "DispatchAcr";
        var ct = TestContext.Current.CancellationToken;
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var dir = new TemporaryDirectory();
        var root = Path.Combine(dir.Path, "ACR");
        var installed = Directory.CreateDirectory(Path.Combine(root, folder));
        var entryPath = Path.Combine(installed.FullName, folder + ".dll");
        File.WriteAllText(entryPath, "previous");
        var dispatcher = dispatch ? new FrameworkDispatcher() : null;
        dispatcher?.MarkFrameworkThread();
        var calls = new List<string>();
        var (manager, config, pluginInterface) = CreateManagerCore(dir.Path, root);
        using var ownedManager = manager;
        using var service = new AcrRepositoryService(config, pluginInterface, manager, dispatcher, CreateDispatchAcrHandler(),
            reloadOverride: name =>
            {
                calls.Add($"reload {name} {File.ReadAllText(entryPath)}");
                if (failReload)
                    throw new InvalidOperationException("Restore failed.");
            },
            unloadOverride: name =>
            {
                calls.Add($"unload {name}");
                if (cancelDuringUnload)
                    cancel.Cancel();
                else
                {
                    var staged = Directory.EnumerateDirectories(Path.Combine(root, ".staging"), folder + "-*").Single();
                    Directory.Move(staged, Path.Combine(dir.Path, "interrupted"));
                }
                return true;
            });
        Assert.True(service.AddSource(url, "Local", out _));
        Assert.True(await service.ProbeSourceAsync(url, ct));

        var install = service.InstallPackageAsync(url, folder, cancel.Token);
        if (dispatcher is not null)
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!install.IsCompleted && sw.Elapsed < TimeSpan.FromSeconds(5))
            {
                dispatcher.OnFrameworkUpdate();
                await Task.Delay(10, ct);
            }
        }

        if (cancelDuringUnload)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => install.WaitAsync(TimeSpan.FromSeconds(5), ct));
        else
            Assert.False(await install.WaitAsync(TimeSpan.FromSeconds(5), ct));
        var operation = service.Snapshot.OperationsByFolder[folder];
        Assert.Equal(cancelDuringUnload ? AcrPackageOperationState.Idle : AcrPackageOperationState.Failed, operation.State);
        if (!cancelDuringUnload)
            Assert.Contains(folder + ".dll", operation.Error, StringComparison.OrdinalIgnoreCase);
        Assert.Equal("previous", File.ReadAllText(entryPath));
        Assert.Equal(new[] { "unload DispatchAcr", "reload DispatchAcr previous" }, calls);
        Assert.Empty(Directory.EnumerateDirectories(Path.Combine(root, ".staging")));
    }

    [Fact]
    public async Task ReloadFailureAfterCommitReportsTheInstalledPackageAndOriginalError()
    {
        const string url = "https://127.0.0.1/acr-repo.json";
        const string folder = "DispatchAcr";
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var root = Path.Combine(dir.Path, "ACR");
        var installed = Directory.CreateDirectory(Path.Combine(root, folder));
        var entry = Path.Combine(installed.FullName, folder + ".dll");
        File.WriteAllText(entry, "previous");
        var (service, manager) = CreateRepositoryService(dir.Path, root, CreateDispatchAcrHandler(),
            _ => throw new InvalidOperationException("Reload failed."), _ => true);
        using (manager)
        using (service)
        {
            Assert.False(service.Snapshot.InstalledByFolder[folder].ManagedByRepository);
            Assert.True(service.AddSource(url, "Local", out _));
            Assert.True(await service.ProbeSourceAsync(url, ct));
            Assert.False(await service.InstallPackageAsync(url, folder, ct));

            var snapshot = service.Snapshot;
            Assert.Equal(AcrPackageOperationState.Failed, snapshot.OperationsByFolder[folder].State);
            Assert.Equal("Reload failed.", snapshot.OperationsByFolder[folder].Error);
            Assert.Equal(new byte[] { 7, 8, 9 }, File.ReadAllBytes(entry));
            var committed = AcrPackageInstaller.ScanInstalledMetadata(root)[folder];
            Assert.True(committed.ManagedByRepository);
            Assert.Equal(url, committed.SourceUrl);
            Assert.Equal(committed, snapshot.InstalledByFolder[folder]);
        }
    }

    [Fact]
    public async Task InstallUnloadsViaFrameworkDispatcherBeforeCommitAndAbortsWhenUnloadFails()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");
        var handler = CreateDispatchAcrHandler();

        // 1. 验证 unloadOverride 返回 false 时禁止落盘覆盖。
        var (blockedService, blockedManager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => false);
        using (blockedManager)
        using (blockedService)
        {
            Assert.True(blockedService.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            Assert.True(await blockedService.ProbeSourceAsync("https://127.0.0.1/acr-repo.json", ct));
            Assert.False(await blockedService.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "DispatchAcr", ct));
            Assert.Equal(AcrPackageOperationState.Failed, blockedService.Snapshot.OperationsByFolder["DispatchAcr"].State);
            Assert.False(Directory.Exists(Path.Combine(acrRoot, "DispatchAcr")));
        }

        // 2. 验证经 FrameworkDispatcher 投递卸载后才执行 CommitStagedFolder，然后再投递 Reload。
        var dispatcher = new FrameworkDispatcher();
        dispatcher.MarkFrameworkThread();

        var (service, manager) = CreateRepositoryServiceWithDispatcher(dir.Path, acrRoot, dispatcher, handler);
        using (manager)
        using (service)
        {
            Assert.True(service.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            Assert.True(await service.ProbeSourceAsync("https://127.0.0.1/acr-repo.json", ct));

            using var cancel = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var queued = service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "DispatchAcr", cancel.Token);
            cancel.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => queued.WaitAsync(TimeSpan.FromSeconds(5), ct));
            dispatcher.OnFrameworkUpdate();
            Assert.False(Directory.Exists(Path.Combine(acrRoot, "DispatchAcr")));
            Assert.Equal(AcrPackageOperationState.Idle, service.Snapshot.OperationsByFolder["DispatchAcr"].State);

            var installTask = service.InstallPackageAsync("https://127.0.0.1/acr-repo.json", "DispatchAcr", ct);

            // 在首次排空 FrameworkDispatcher 之前，卸载尚未执行，目标目录绝不应落盘。
            await Task.Delay(30, ct);
            Assert.False(installTask.IsCompleted);
            Assert.False(File.Exists(Path.Combine(acrRoot, "DispatchAcr", "DispatchAcr.dll")));

            // 持续排空 FrameworkDispatcher 直至安装完成（避免固定 i==3 单次排空在并发下死锁）。
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (!installTask.IsCompleted && sw.Elapsed < TimeSpan.FromSeconds(5))
            {
                dispatcher.OnFrameworkUpdate();
                await Task.Delay(10, ct);
            }

            Assert.True(await installTask.WaitAsync(TimeSpan.FromSeconds(5), ct));
            Assert.True(File.Exists(Path.Combine(acrRoot, "DispatchAcr", "DispatchAcr.dll")));

            // 排空提交后投递的 Reload 回调：未完整编译为 ACR DLL，应留下 PrepareFailed 记录而非未处理异常。
            dispatcher.OnFrameworkUpdate();
        }
    }

    [Fact]
    public async Task DisposeCancelsAndWaitsForInFlightBackgroundTasksBeforeDisposingTransport()
    {
        var ct = TestContext.Current.CancellationToken;
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");

        var requestStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var cancellationObserved = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var workerFinished = 0;

        var handler = new AsyncStubHttpMessageHandler(async (_, token) =>
        {
            requestStarted.TrySetResult();
            try
            {
                await Task.Delay(Timeout.Infinite, token);
            }
            catch (OperationCanceledException)
            {
                cancellationObserved.TrySetResult();
                await Task.Delay(40, CancellationToken.None);
                Volatile.Write(ref workerFinished, 1);
                throw;
            }

            return StubHttpMessageHandler.Empty(HttpStatusCode.OK);
        });

        var (service, manager) = CreateRepositoryService(dir.Path, acrRoot, handler, _ => { }, _ => true);
        using (manager)
        {
            Assert.True(service.AddSource("https://127.0.0.1/acr-repo.json", "Local", out _));
            await requestStarted.Task.WaitAsync(ct);

            service.Dispose();

            await cancellationObserved.Task.WaitAsync(ct);
            Assert.Equal(1, Volatile.Read(ref workerFinished));
        }
    }

    [Fact]
    public void InstallerRejectsRootedEntrySymlinkAndForbiddenScriptingAssembly()
    {
        using var dir = new TemporaryDirectory();
        var acrRoot = Path.Combine(dir.Path, "ACR");
        Directory.CreateDirectory(acrRoot);

        // 1. 前导斜杠根路径条目。
        var rootedZip = BuildZip(("/RootedAcr.dll", [1, 2]));
        var rootedStage = Path.Combine(acrRoot, ".staging", "RootedAcr");
        Assert.False(AcrPackageInstaller.TryStageFromZip(rootedZip, "RootedAcr", rootedStage, out var rootedErr));
        Assert.False(string.IsNullOrWhiteSpace(rootedErr));
        Assert.False(Directory.Exists(rootedStage));

        // 2. Unix 符号链接条目（mode = 0xA000）。
        byte[] symlinkZip;
        using (var ms = new MemoryStream())
        {
            using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                var dll = archive.CreateEntry("LinkAcr.dll");
                using (var s = dll.Open())
                    s.Write([1, 2]);

                var link = archive.CreateEntry("link.dll");
                link.ExternalAttributes = unchecked((int)(0xA1FFu << 16));
                using (var s = link.Open())
                    s.Write(Encoding.UTF8.GetBytes("/etc/passwd"));
            }
            symlinkZip = ms.ToArray();
        }
        var linkStage = Path.Combine(acrRoot, ".staging", "LinkAcr");
        Assert.False(AcrPackageInstaller.TryStageFromZip(symlinkZip, "LinkAcr", linkStage, out var linkErr));
        Assert.Contains("symbolic link", linkErr, StringComparison.OrdinalIgnoreCase);

        // 3. 禁止捆绑宿主 AEAssist4.Scripting.dll。
        var scriptingZip = BuildZip(
            ("ScriptAcr/ScriptAcr.dll", [1]),
            ("ScriptAcr/AEAssist4.Scripting.dll", [2]));
        var scriptStage = Path.Combine(acrRoot, ".staging", "ScriptAcr");
        Assert.False(AcrPackageInstaller.TryStageFromZip(scriptingZip, "ScriptAcr", scriptStage, out var scriptErr));
        Assert.Contains("Forbidden host assembly", scriptErr, StringComparison.OrdinalIgnoreCase);

        // 4. 伪造超大 entry.Length。
        var bigZip = BuildZip(("BigAcr.dll", [1]));
        const uint spoofedSize = 600u * 1024u * 1024u;
        for (var i = 0; i <= bigZip.Length - 28; i++)
        {
            if (bigZip[i] == 0x50 && bigZip[i + 1] == 0x4B && bigZip[i + 2] == 0x03 && bigZip[i + 3] == 0x04)
                BitConverter.TryWriteBytes(bigZip.AsSpan(i + 22, 4), spoofedSize);
            else if (bigZip[i] == 0x50 && bigZip[i + 1] == 0x4B && bigZip[i + 2] == 0x01 && bigZip[i + 3] == 0x02)
                BitConverter.TryWriteBytes(bigZip.AsSpan(i + 24, 4), spoofedSize);
        }
        var bigStage = Path.Combine(acrRoot, ".staging", "BigAcr");
        Assert.False(AcrPackageInstaller.TryStageFromZip(bigZip, "BigAcr", bigStage, out var bigErr));
        Assert.Contains("limit", bigErr, StringComparison.OrdinalIgnoreCase);
    }

    private (AcrRepositoryService Service, RotationManager Manager) CreateRepositoryService(
        string rootDir,
        string acrRoot,
        HttpMessageHandler handler,
        Action<string> reloadCallback,
        Func<string, bool> unloadCallback)
    {
        var (manager, config, pluginInterface) = CreateManagerCore(rootDir, acrRoot);
        var service = new AcrRepositoryService(config, pluginInterface, manager, handler, reloadCallback, unloadCallback);
        return (service, manager);
    }

    [Fact]
    public void ReloadAllIgnoresHiddenStagingAndBackupDirectoriesAndPruneCleansOnlyStaleOnes()
    {
        using var temp = new TemporaryDirectory();
        var acrRoot = Path.Combine(temp.Path, "ACR");
        var stagingDir = Path.Combine(acrRoot, ".staging");
        var bakDir = Path.Combine(acrRoot, ".FakeAcr.bak.123456");
        var realDir = Path.Combine(acrRoot, "RealAcr");
        Directory.CreateDirectory(stagingDir);
        Directory.CreateDirectory(bakDir);
        Directory.CreateDirectory(realDir);

        // Make staging & backup old enough to prune; keep realDir untouched.
        var oldUtc = DateTime.UtcNow.AddHours(-3);
        Directory.SetLastWriteTimeUtc(stagingDir, oldUtc);
        Directory.SetLastWriteTimeUtc(bakDir, oldUtc);
        Directory.SetLastWriteTimeUtc(realDir, oldUtc);

        using var manager = CreateManagerCore(temp.Path, acrRoot).Manager;
        manager.ReloadAll();

        // Hidden .staging and .bak directories must NOT appear in load records.
        Assert.DoesNotContain(manager.Snapshot.Records, r => r.FolderName.StartsWith('.'));
        Assert.Contains(manager.Snapshot.Records, r => r.FolderName == "RealAcr");

        AcrPackageInstaller.PruneStaleFolders(acrRoot, maxAgeMinutes: 60);
        Assert.False(Directory.Exists(stagingDir));
        Assert.False(Directory.Exists(bakDir));
        Assert.True(Directory.Exists(realDir));
    }

    [Fact]
    public void PruneOnlyRemovesRecognizedAcrBackupsWithAnInstalledCopy()
    {
        using var temp = new TemporaryDirectory();
        var root = temp.Path;
        var old = DateTime.UtcNow.AddHours(-3);
        string MakeOld(string name)
        {
            var directory = Directory.CreateDirectory(Path.Combine(root, name)).FullName;
            File.WriteAllText(Path.Combine(directory, "entry"), name);
            Directory.SetLastWriteTimeUtc(directory, old);
            return directory;
        }

        var installed = Directory.CreateDirectory(Path.Combine(root, "Example.Acr"));
        File.WriteAllBytes(Path.Combine(installed.FullName, "Example.Acr.dll"), [1]);
        var kept = new[]
        {
            MakeOld(".Example.Acr.bak.manual"),
            MakeOld(".Example.Acr.bak.1234567"),
            MakeOld(".Example.Acr.bak.123456.copy"),
            MakeOld(".Example.Acr.bak.1234567890123456789012345678901Z"),
            MakeOld(".Orphan.bak.123456"),
            MakeOld($".Orphan.bak.{Guid.NewGuid():N}"),
            Directory.CreateDirectory(Path.Combine(root, $".Example.Acr.bak.{Guid.NewGuid():N}")).FullName
        };
        var legacy = MakeOld(".Example.Acr.bak.123456");
        var modern = MakeOld($".Example.Acr.bak.{Guid.NewGuid():N}");

        AcrPackageInstaller.PruneStaleFolders(root);

        Assert.All(kept, directory => Assert.True(Directory.Exists(directory), directory));
        Assert.False(Directory.Exists(legacy));
        Assert.False(Directory.Exists(modern));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void IncompleteEntryCannotReplaceOrRetireTheLastPackage(bool emptyFile)
    {
        using var temp = new TemporaryDirectory();
        var root = temp.Path;
        const string folder = "Example.Acr";
        var active = Directory.CreateDirectory(Path.Combine(root, folder)).FullName;
        var entry = Path.Combine(active, folder + ".dll");
        var backup = Directory.CreateDirectory(Path.Combine(root, $".{folder}.bak.{Guid.NewGuid():N}")).FullName;
        var previous = Path.Combine(backup, folder + ".dll");
        File.WriteAllText(previous, "working");
        Directory.SetLastWriteTimeUtc(backup, DateTime.UtcNow.AddHours(-3));
        if (emptyFile)
            File.WriteAllBytes(entry, []);

        AcrPackageInstaller.PruneStaleFolders(root);
        Assert.Equal("working", File.ReadAllText(previous));

        File.WriteAllText(entry, "working");
        var stage = Directory.CreateDirectory(Path.Combine(root, ".staging", folder)).FullName;
        if (emptyFile)
            File.WriteAllBytes(Path.Combine(stage, folder + ".dll"), []);
        var metadata = new AcrInstalledMetadata(folder, null, null, null, null, 1, default);
        Assert.Throws<InvalidDataException>(() => AcrPackageInstaller.CommitStagedFolder(root, folder, stage, metadata));
        Assert.False(File.Exists(Path.Combine(stage, AcrPackageInstaller.SourceMetadataFileName)));
        Assert.Equal("working", File.ReadAllText(entry));
    }

    [Fact]
    public void UninstallPackageRestoresBundledAcrWhenSameNameExists()
    {
        using var temp = new TemporaryDirectory();
        var userAcr = Path.Combine(temp.Path, "user", "ACR");
        var bundledAcr = Path.Combine(temp.Path, "bundled", "ACR");
        Directory.CreateDirectory(Path.Combine(userAcr, "DemoAcr"));
        File.WriteAllBytes(Path.Combine(userAcr, "DemoAcr", "DemoAcr.dll"), [1, 2, 3]);
        Directory.CreateDirectory(Path.Combine(bundledAcr, "DemoAcr"));
        File.WriteAllBytes(Path.Combine(bundledAcr, "DemoAcr", "DemoAcr.dll"), [4, 5, 6]);

        var (manager, config, pluginInterface) = CreateManagerCore(temp.Path, userAcr);
        manager.SetAcrRootDirectories(userAcr, bundledAcr);

        var reloaded = new List<string>();
        using var service = new AcrRepositoryService(
            config,
            pluginInterface,
            manager,
            new StubHttpMessageHandler(_ => StubHttpMessageHandler.Empty(HttpStatusCode.NotFound)),
            reloadOverride: reloaded.Add,
            unloadOverride: _ => true);

        Assert.True(service.UninstallPackage("DemoAcr"));
        Assert.False(Directory.Exists(Path.Combine(userAcr, "DemoAcr")));
        Assert.True(Directory.Exists(Path.Combine(bundledAcr, "DemoAcr")));
        Assert.Equal(["DemoAcr"], reloaded);
    }

    [Fact]
    public void VersionComparisonAndGitHubMirrorFallbackWorkAsExpected()
    {
        Assert.False(AcrRepositoryManifest.IsNewerVersion("v1.0.0", "1.0.0"));
        Assert.True(AcrRepositoryManifest.IsNewerVersion("1.2.0", "1.1.0"));
        Assert.False(AcrRepositoryManifest.IsNewerVersion("1.0.0", "1.1.0"));
        Assert.True(AcrRepositoryManifest.IsNewerVersion("1.0.0", null));
        Assert.False(AcrRepositoryManifest.IsNewerVersion(null, "1.0.0"));

        Assert.True(AcrRepositoryUrlResolver.TryParse("https://github.com/example/acrs", out var loc, out var err), err);
        var candidates = AcrRepositoryUrlResolver.BuildManifestProbeCandidates(loc!);
        Assert.Contains(candidates, c => c.Uri.Host == "raw.githubusercontent.com");
        Assert.Contains(candidates, c => c.Uri.Host == "cdn.jsdelivr.net");
        Assert.Contains(candidates, c => c.Uri.AbsolutePath.Contains("/releases/latest/download/acr-repo.json", StringComparison.Ordinal));
    }

    private (AcrRepositoryService Service, RotationManager Manager) CreateRepositoryServiceWithDispatcher(
        string rootDir,
        string acrRoot,
        FrameworkDispatcher dispatcher,
        HttpMessageHandler handler)
    {
        var (manager, config, pluginInterface) = CreateManagerCore(rootDir, acrRoot);
        var service = new AcrRepositoryService(config, pluginInterface, manager, dispatcher, handler);
        return (service, manager);
    }

    private (RotationManager Manager, Configuration Config, IDalamudPluginInterface PluginInterface) CreateManagerCore(
        string rootDir,
        string acrRoot)
    {
        var pluginDir = Path.Combine(rootDir, "plugin");
        var configDir = Path.Combine(rootDir, "config");
        Directory.CreateDirectory(pluginDir);
        Directory.CreateDirectory(configDir);

        var pluginInterface = DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "get_AssemblyLocation" => new FileInfo(Path.Combine(pluginDir, "AEAssist4.dll")),
            "GetPluginConfigDirectory" => configDir,
            "SavePluginConfig" => null,
            "get_UiLanguage" => "en",
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

        var combatRoutine = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
        typeof(CombatRoutineService).GetField("_execution", BindingFlags.Instance | BindingFlags.NonPublic)!
            .SetValue(combatRoutine, new CombatScheduler());

        var client = DispatchProxyStub.Create<IMemApiClient>((method, _) =>
            method.Name == "get_CurrentJob" ? (JobId?)JobId.Bard : DispatchProxyStub.Default(method.ReturnType));
        var commands = DispatchProxyStub.Create<ICommandManager>((method, _) =>
            method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
        var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var services = new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();
        _serviceProviders.Add(services);
        var config = new Configuration();

        var duty = DispatchProxyStub.Create<IMemApiDuty>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var manager = new RotationManager(
            combatRoutine,
            client,
            new RotationUiService(),
            new StubLocalization(),
            pluginInterface,
            commands,
            chatGui,
            toastGui,
            config,
            services,
            new TimelineInterpreter(),
            pathLayout: null,
            duty: duty);
        manager.SetAcrRootDirectory(acrRoot);

        return (manager, config, pluginInterface);
    }

    private static byte[] BuildZip(params (string Path, byte[] Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var stream = entry.Open();
                stream.Write(content, 0, content.Length);
            }
        }
        return ms.ToArray();
    }

    private static string Sha256Hex(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));

        public static HttpResponseMessage Text(HttpStatusCode code, string content) =>
            new(code) { Content = new StringContent(content, Encoding.UTF8, "application/json") };

        public static HttpResponseMessage Bytes(HttpStatusCode code, byte[] bytes) =>
            new(code) { Content = new ByteArrayContent(bytes) };

        public static HttpResponseMessage Empty(HttpStatusCode code) => new(code);
    }

    private sealed class AsyncStubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }

    private sealed class StubLocalization : ILocalization
    {
        public string CurrentLanguage => "en";
        public event Action? LanguageChanged
        {
            add { }
            remove { }
        }
        public string Translate(string key, params object?[] args) => args.Length == 0 ? key : $"{key}:{string.Join(",", args)}";
        public void RegisterTranslations(string sourceId, Assembly assembly) { }
        public void UnregisterTranslations(string sourceId) { }
        public void Reload() { }
    }
}
