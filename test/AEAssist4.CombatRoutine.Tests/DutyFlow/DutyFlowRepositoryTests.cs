using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Tests.Content;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.DutyFlow;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using AEAssist4.Simulation;
using AEAssist4.Simulator.Mocks;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>第三方亲信/副本流程配置仓库（URL 解析、清单校验、安全暂存、脚本沙箱、四层优先级与热重载）测试。</summary>
[Collection(ContentPackLocatorCollection.Name)]
public sealed class DutyFlowRepositoryTests : IDisposable
{
    private readonly string _tempRoot = Directory.CreateTempSubdirectory("ae4-trust-repo-").FullName;

    public void Dispose()
    {
        ContentPackLocator.InvalidateCache();
        try
        {
            if (Directory.Exists(_tempRoot))
                Directory.Delete(_tempRoot, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    [Fact]
    public void InvalidSourceMetadataPreservesManualFlowsAndCountsRedactedFailures()
    {
        static long Failures(JsonObject snapshot) => snapshot["sites"]!.AsArray()
            .Where(row => row!["source"]!.GetValue<string>() == nameof(DutyFlowPackageInstaller)
                && row["member"]!.GetValue<string>() == nameof(DutyFlowPackageInstaller.ScanInstalledPackages)
                && row["exception"]!.GetValue<string>() == nameof(JsonException))
            .Sum(row => row!["count"]!.GetValue<long>());

        var root = Path.Combine(_tempRoot, "d01");
        var duty = Directory.CreateDirectory(Path.Combine(root, "duties", "d01sastasha")).FullName;
        File.WriteAllText(Path.Combine(duty, "flow.json"), BuildValidFlowJson(1036u, "d01sastasha", 4u, "Manual"));
        var before = Failures(BoundaryDiagnostics.Snapshot());
        Assert.False(DutyFlowPackageInstaller.ScanInstalledPackages(_tempRoot)["d01"].ManagedByRepository);
        Assert.Equal(before, Failures(BoundaryDiagnostics.Snapshot()));

        File.WriteAllText(Path.Combine(root, DutyFlowPackageInstaller.SourceMetadataFileName),
            "{\"private-field\":");
        for (var i = 0; i < 2; i++)
        {
            var package = DutyFlowPackageInstaller.ScanInstalledPackages(_tempRoot)["d01"];
            Assert.False(package.ManagedByRepository);
            Assert.Equal("d01sastasha", Assert.Single(package.Flows).DutyKey);
        }

        var after = BoundaryDiagnostics.Snapshot();
        Assert.Equal(before + 2, Failures(after));
        Assert.DoesNotContain("private-field", after.ToJsonString());
        Assert.DoesNotContain(Path.GetFileName(_tempRoot), after.ToJsonString());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void DuplicateLegacySourcesRemoveOnlyTheVisibleRepository(bool trustFirst)
    {
        const string url = "https://test.example/v1/trust-repo.json";
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var repos = new DutyFlowRepositoryService(new Configuration(), host.PluginInterface,
            Path.Combine(_tempRoot, "Repositories"), new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        using var lifecycle = new ContentPackLifecycleService(Path.Combine(_tempRoot, "Packs"));
        using var runtime = new ContentPackRuntimeService(lifecycle, new StubCharacterIdentityProvider(1));
        using (var legacy = new ContentPackInstallService(runtime, null,
            new StubHttpMessageHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound))))
            Assert.True(legacy.TryAddRepositorySource(url, "Pack", out var error), error);
        using var installer = new ContentPackInstallService(runtime, dutyRepositories: repos);
        Assert.False(installer.TryAddRepositorySource(url, "Duplicate", out _));
        Assert.False(installer.TryAddRepositorySource("https://test.example:443/v1/trust-repo.json", "Duplicate", out _));
        Assert.True(repos.AddSource(url, "Trust", out var sourceError), sourceError);
        Assert.False(Assert.Single(installer.RepositorySources).IsTrustRepository);
        if (trustFirst)
        {
            Assert.True(repos.RemoveSource(url));
            Assert.Empty(repos.Snapshot.Sources);
            Assert.False(Assert.Single(installer.RepositorySources).IsTrustRepository);
            Assert.True(installer.RemoveRepositorySource(url));
            Assert.Empty(installer.RepositorySources);
            return;
        }
        Assert.True(installer.RemoveRepositorySource(url));
        Assert.True(Assert.Single(installer.RepositorySources).IsTrustRepository);
        Assert.Single(repos.Snapshot.Sources);
        Assert.True(installer.RemoveRepositorySource(url));
        Assert.Empty(repos.Snapshot.Sources);
        Assert.Empty(installer.RepositorySources);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LateTrustResponsesCannotReplaceANewerProbeOrReaddedSource(bool readd)
    {
        const string url = "https://test.example/v1/trust-repo.json";
        var ct = TestContext.Current.CancellationToken;
        var config = new Configuration();
        config.DutyFlow.RepositorySources.Add(new() { Url = url, Enabled = true });
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var resume = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var handler = new AsyncStubHttpMessageHandler(async (_, token) =>
        {
            var old = Interlocked.Increment(ref calls) == 1;
            if (old)
            {
                started.SetResult();
                await resume.Task.WaitAsync(TimeSpan.FromSeconds(10), token);
            }
            var name = old ? "Stale" : "Current";
            return BytesResponse(Encoding.UTF8.GetBytes($$"""
                {
                  "schemaVersion": 1, "name": "{{name}}",
                  "packages": [{
                    "packageId": "d01", "version": "1.0.0", "downloadUrl": "d01.zip",
                    "sha256": "{{new string('a', 64)}}"
                  }]
                }
                """));
        });
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var repos = new DutyFlowRepositoryService(config, host.PluginInterface, _tempRoot, handler);
        var oldProbe = repos.ProbeSourceAsync(url, ct);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        try
        {
            if (readd)
            {
                Assert.True(repos.RemoveSource(url));
                Assert.True(repos.AddSource(url, null, out var error), error);
            }
            Assert.True(await repos.ProbeSourceAsync(url, ct));
            Assert.Equal("Current", Assert.Single(repos.Snapshot.Sources).Manifest?.Name);
        }
        finally
        {
            resume.TrySetResult();
        }

        await oldProbe;
        Assert.Equal("Current", Assert.Single(repos.Snapshot.Sources).Manifest?.Name);
    }

    [Fact]
    public async Task ContentPackInstallerRoutesTrustManifestWithoutChangingFlowOrSourceOwnership()
    {
        const string url = "https://test.example/v1/trust-repo.json";
        const string other = "https://test.example/other/trust-repo.json";
        var archive = CreateZipBytes(("duties/d01sastasha/flow.json",
            Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Trust Flow"))));
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{
            "packageId": "d01", "version": "1.0.0", "downloadUrl": "d01.zip",
            "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(archive)}}"
          }]
        }
        """;
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            url or other => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "https://test.example/v1/d01.zip" or "https://test.example/other/d01.zip" => BytesResponse(archive),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var repos = new DutyFlowRepositoryService(new Configuration(), host.PluginInterface,
            Path.Combine(_tempRoot, "Repositories"), handler);
        using var lifecycle = new ContentPackLifecycleService(Path.Combine(_tempRoot, "Packs"));
        using var runtime = new ContentPackRuntimeService(lifecycle, new StubCharacterIdentityProvider(1));
        using var installer = new ContentPackInstallService(runtime, dutyRepositories: repos);
        var ct = TestContext.Current.CancellationToken;

        Assert.True(installer.TryAddRepositorySource(url, "Example", out var error), error);
        Assert.True(await repos.ProbeSourceAsync(url, ct));
        var source = Assert.Single(installer.RepositorySources);
        Assert.True(source.IsTrustRepository);
        Assert.Equal(ContentPackRepoProbeState.Ready, source.State);
        Assert.False(installer.TryAddRepositorySource(url, "Duplicate", out _));
        var installed = await installer.InstallPackFromRepositoryAsync(url, "d01", ct);
        Assert.True(installed.Succeeded, installed.Error);
        Assert.Equal("1.0.0", installed.Version);
        Assert.True(repos.TryResolveFlowFile(1036u, "d01sastasha", 4u, out var path));
        Assert.Contains("Trust Flow", File.ReadAllText(path));
        Assert.True(installer.TryAddRepositorySource(other, "Other", out var otherError), otherError);
        Assert.True(await repos.ProbeSourceAsync(other, ct));
        Assert.False((await installer.InstallPackFromRepositoryAsync(other, "d01", ct)).Succeeded);
        Assert.Equal(url, repos.Snapshot.InstalledByPackageId["d01"].SourceUrl);
        Assert.True(installer.RemoveRepositorySource(other));
        Assert.False(repos.TryResolveFlowFile(1036u, "other", 5u, out _));
        Assert.True(installer.RemoveRepositorySource(url));
        Assert.Empty(installer.RepositorySources);
        Assert.True(File.Exists(path));
        Assert.True(repos.UninstallPackage("d01"));
        Assert.False(File.Exists(path));
    }

    [Theory]
    [InlineData("http://localhost/trust-repo.json")]
    [InlineData("https://127.0.0.1/trust-repo.json")]
    [InlineData("https://[::1]/trust-repo.json")]
    public void RepositoryAddressesUseThePublicEndpointPolicyByDefault(string url)
    {
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(new Configuration(), host.PluginInterface, _tempRoot,
            new StubHttpMessageHandler(_ => new(HttpStatusCode.NotFound)));
        using var lifecycle = new ContentPackLifecycleService(Path.Combine(_tempRoot, "packs"));
        using var runtime = new ContentPackRuntimeService(lifecycle, new StubCharacterIdentityProvider(1));
        using var installer = new ContentPackInstallService(runtime, dutyRepositories: service);

        Assert.False(installer.TryAddRepositorySource(url, null, out _));
        Assert.False(service.AddSource(url, null, out _));
        Assert.Empty(service.Snapshot.Sources);
    }

    [Fact]
    public async Task RemoteSourceCannotUseLocalFilesEvenWithLocalTestTransport()
    {
        const string source = "https://repo.example.test/trust-repo.json";
        var token = TestContext.Current.CancellationToken;
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        var requests = 0;
        using var service = new DutyFlowRepositoryService(new Configuration(), host.PluginInterface, _tempRoot,
            new StubHttpMessageHandler(_ =>
            {
                requests++;
                return BytesResponse([]);
            }), allowLoopbackForTests: true);
        await Assert.ThrowsAsync<RepositoryEndpointException>(() => service.FetchBytesForSourceAsync(
            source, new Uri("https://localhost/fixture.zip"), new Uri(source), token).AsTask());
        Assert.Equal(0, requests);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    public async Task RedirectedAuthorizationFailuresLeaveTheOriginalSourceUnchanged(HttpStatusCode status)
    {
        const string source = "https://repo.example.test/trust-repo.json";
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        var config = new Configuration();
        config.DutyFlow.RepositorySources.Add(new() { Url = source, Enabled = true });
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, _tempRoot,
            new StubHttpMessageHandler(request => request.RequestUri!.Host == "repo.example.test"
                ? new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://cdn.example.test/file") } }
                : new HttpResponseMessage(status) { Content = new StringContent("{}") }));
        var before = Assert.Single(service.Snapshot.Sources).Auth;
        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => service.FetchBytesForSourceAsync(
            source, new Uri(source), new Uri(source), TestContext.Current.CancellationToken).AsTask());
        Assert.Equal(before, Assert.Single(service.Snapshot.Sources).Auth);
    }

    [Fact]
    public async Task RedirectsRetainAuthenticationOnlyWithinTheOriginalAuthority()
    {
        var headers = new List<string?>();
        using var transport = new RepositoryTransport(new StubHttpMessageHandler(req =>
        {
            headers.Add(req.Headers.Authorization?.Scheme);
            var next = req.RequestUri!.AbsolutePath switch
            {
                "/one" => "/two",
                "/two" => "https://other.example/three",
                "/three" => "https://source.example/four",
                _ => null,
            };
            return next is null
                ? BytesResponse([])
                : new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri(next, UriKind.RelativeOrAbsolute) } };
        }), allowLoopback: false, TimeSpan.FromSeconds(2));

        using var response = await transport.GetAsync(new Uri("https://source.example/one"),
            null, TestContext.Current.CancellationToken, "fixture");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(new string?[] { "Bearer", "Bearer", null, null }, headers);
    }

    [Fact]
    public void UrlResolverParsesGitHubGiteeAndDirectUrlsAndRejectsUnsafeSchemes()
    {
        Assert.False(DutyFlowRepositoryUrlResolver.TryParse("", out _, out _));
        Assert.False(DutyFlowRepositoryUrlResolver.TryParse("http://github.com/owner/repo", out _, out _));
        Assert.False(DutyFlowRepositoryUrlResolver.TryParse("file:///C:/trust-repo.json", out _, out _));
        Assert.False(DutyFlowRepositoryUrlResolver.TryParse("https://github.com/only-owner", out _, out _));

        // 本地回环 HTTP 允许用于离线测试。
        Assert.True(DutyFlowRepositoryUrlResolver.TryParse("http://127.0.0.1:8080/trust-repo.json", out var localLoc, out _));
        Assert.Equal(DutyFlowRepositoryProvider.Direct, localLoc!.Provider);

        // GitHub 默认分支探测顺序：main raw -> main jsDelivr -> master raw -> master jsDelivr -> latest release。
        Assert.True(DutyFlowRepositoryUrlResolver.TryParse("https://github.com/alice/trust-flows.git", out var ghLoc, out _));
        Assert.Equal(DutyFlowRepositoryProvider.GitHub, ghLoc!.Provider);
        Assert.Equal("https://github.com/alice/trust-flows", ghLoc.NormalizedInputUrl);
        var ghCandidates = DutyFlowRepositoryUrlResolver.BuildManifestProbeCandidates(ghLoc);
        Assert.Equal(5, ghCandidates.Count);
        Assert.Equal("https://raw.githubusercontent.com/alice/trust-flows/main/trust-repo.json", ghCandidates[0].Uri.AbsoluteUri);
        Assert.Equal("https://cdn.jsdelivr.net/gh/alice/trust-flows@main/trust-repo.json", ghCandidates[1].Uri.AbsoluteUri);
        Assert.Equal("https://raw.githubusercontent.com/alice/trust-flows/master/trust-repo.json", ghCandidates[2].Uri.AbsoluteUri);
        Assert.Equal("https://cdn.jsdelivr.net/gh/alice/trust-flows@master/trust-repo.json", ghCandidates[3].Uri.AbsoluteUri);
        Assert.Equal("https://github.com/alice/trust-flows/releases/latest/download/trust-repo.json", ghCandidates[4].Uri.AbsoluteUri);

        // GitHub 指定分支只探测该分支 + latest release。
        Assert.True(DutyFlowRepositoryUrlResolver.TryParse("https://github.com/alice/trust-flows/tree/dev", out var ghDev, out _));
        Assert.Equal("dev", ghDev!.Branch);
        var ghDevCandidates = DutyFlowRepositoryUrlResolver.BuildManifestProbeCandidates(ghDev);
        Assert.Equal(3, ghDevCandidates.Count);
        Assert.Equal("https://raw.githubusercontent.com/alice/trust-flows/dev/trust-repo.json", ghDevCandidates[0].Uri.AbsoluteUri);
        Assert.Equal("https://cdn.jsdelivr.net/gh/alice/trust-flows@dev/trust-repo.json", ghDevCandidates[1].Uri.AbsoluteUri);

        // Gitee 探测顺序：main raw -> master raw -> Gitee API v5 latest release。
        Assert.True(DutyFlowRepositoryUrlResolver.TryParse("https://gitee.com/bob/trust-flows", out var giteeLoc, out _));
        Assert.Equal(DutyFlowRepositoryProvider.Gitee, giteeLoc!.Provider);
        var giteeCandidates = DutyFlowRepositoryUrlResolver.BuildManifestProbeCandidates(giteeLoc);
        Assert.Equal(3, giteeCandidates.Count);
        Assert.Equal("https://gitee.com/bob/trust-flows/raw/main/trust-repo.json", giteeCandidates[0].Uri.AbsoluteUri);
        Assert.Equal("https://gitee.com/bob/trust-flows/raw/master/trust-repo.json", giteeCandidates[1].Uri.AbsoluteUri);
        Assert.True(giteeCandidates[2].IsGiteeLatestReleaseApi);
        Assert.Equal("https://gitee.com/api/v5/repos/bob/trust-flows/releases/latest", giteeCandidates[2].Uri.AbsoluteUri);

        // 散文件相对 URL 基于清单 URI 解析。
        var manifestUri = new Uri("https://raw.githubusercontent.com/alice/trust-flows/main/trust-repo.json");
        var relFile = new DutyFlowPackageFile { Path = "duties/d01sastasha/flow.json" };
        Assert.True(DutyFlowRepositoryUrlResolver.TryResolvePackageFileUri(manifestUri, relFile, out var resolvedFileUri));
        Assert.Equal("https://raw.githubusercontent.com/alice/trust-flows/main/duties/d01sastasha/flow.json", resolvedFileUri!.AbsoluteUri);
    }

    [Fact]
    public void NullTokenDocumentIsARecoverableAuthenticationFailure()
    {
        Assert.False(DutyFlowRepositoryAuthProtocol.TryParseTokenResponse(
            "null"u8, DateTimeOffset.UnixEpoch, out var token, out var error));
        Assert.Null(token);
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void ManifestParserValidatesSchemaPackageIdsChecksumsAndSemVer()
    {
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId(""));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId("."));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId(".."));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId(".staging"));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId(".backups"));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId("_official"));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId("local"));
        Assert.False(DutyFlowRepositoryManifest.IsValidPackageId("bad/id"));
        Assert.True(DutyFlowRepositoryManifest.IsValidPackageId("dt-trust_pack.v1"));

        // 错误 schemaVersion
        Assert.False(DutyFlowRepositoryManifest.TryParse("""{"schemaVersion":99,"packages":[]}"""u8, out _, out _));

        // 重复 packageId
        var dupJson = """
        {
          "schemaVersion": 1,
          "packages": [
            { "packageId": "pkg-a", "files": [{ "path": "a.flow.json" }] },
            { "packageId": "PKG-A", "files": [{ "path": "b.flow.json" }] }
          ]
        }
        """u8;
        Assert.False(DutyFlowRepositoryManifest.TryParse(dupJson, out _, out _));

        // 无效 sha256
        var badSha = """
        {
          "schemaVersion": 1,
          "packages": [
            { "packageId": "pkg-a", "downloadUrl": "https://example.com/a.zip", "sha256": "not-hex" }
          ]
        }
        """u8;
        Assert.False(DutyFlowRepositoryManifest.TryParse(badSha, out _, out _));

        // 架构版本兼容性
        var futurePkg = new DutyFlowRepositoryPackage { PackageId = "future", FlowSchemaVersion = 99 };
        Assert.False(DutyFlowRepositoryManifest.IsFlowSchemaCompatible(futurePkg));
        var validPkg = new DutyFlowRepositoryPackage { PackageId = "ok", FlowSchemaVersion = 1, MinFlowSchemaVersion = 1 };
        Assert.True(DutyFlowRepositoryManifest.IsFlowSchemaCompatible(validPkg));

        // SemVer 比较
        Assert.True(DutyFlowRepositoryManifest.IsNewerVersion("1.2.0", "1.1.9"));
        Assert.True(DutyFlowRepositoryManifest.IsNewerVersion("v2.0.0", "1.9.9"));
        Assert.True(DutyFlowRepositoryManifest.IsNewerVersion("1.0.0", "1.0.0-beta.2"));
        Assert.True(DutyFlowRepositoryManifest.IsNewerVersion("1.0.0-beta.10", "1.0.0-beta.2"));
        Assert.False(DutyFlowRepositoryManifest.IsNewerVersion("1.0.0", "1.0.0"));
        Assert.False(DutyFlowRepositoryManifest.IsNewerVersion("1.0.0", "1.0.1"));
    }

    [Fact]
    public async Task ProbeAndInstallZipPreferReleaseFallbackToDownloadUrlAndUninstallCleansUp()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-zip");
        var flowV1 = BuildValidFlowJson(1036u, "d01sastasha", 4u, "Repo Sastasha v1");
        var flowV2 = BuildValidFlowJson(1036u, "d01sastasha", 4u, "Repo Sastasha v2");
        var zipV1 = CreateZipBytes(("dt-pack/duties/d01sastasha/flow.json", Encoding.UTF8.GetBytes(flowV1)));
        var zipV2 = CreateZipBytes(("duties/d01sastasha/flow.json", Encoding.UTF8.GetBytes(flowV2)));
        var shaV1 = DutyFlowPackageInstaller.ComputeSha256Hex(zipV1);
        var shaV2 = DutyFlowPackageInstaller.ComputeSha256Hex(zipV2);

        var useV2 = false;
        var hitJsDelivr = false;
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            if (url == "https://raw.githubusercontent.com/alice/trust-repo/main/trust-repo.json")
                return new HttpResponseMessage(HttpStatusCode.NotFound);

            if (url == "https://cdn.jsdelivr.net/gh/alice/trust-repo@main/trust-repo.json")
            {
                hitJsDelivr = true;
                var manifest = useV2
                    ? $$"""
                      {
                        "schemaVersion": 1,
                        "name": "Alice Trust",
                        "author": "Alice",
                        "packages": [{
                          "packageId": "dt-pack",
                          "displayName": "DT Pack",
                          "version": "2.0.0",
                          "duties": ["d01sastasha"],
                          "release": { "tag": "v2.0.0", "asset": "missing.zip" },
                          "downloadUrl": "https://cdn.example.com/dt-pack-v2.zip",
                          "sha256": "{{shaV2}}"
                        }]
                      }
                      """
                    : $$"""
                      {
                        "schemaVersion": 1,
                        "name": "Alice Trust",
                        "author": "Alice",
                        "packages": [{
                          "packageId": "dt-pack",
                          "displayName": "DT Pack",
                          "version": "1.0.0",
                          "duties": ["d01sastasha"],
                          "release": { "tag": "v1.0.0", "asset": "dt-pack-v1.zip" },
                          "downloadUrl": "https://cdn.example.com/fallback.zip",
                          "sha256": "{{shaV1}}"
                        }]
                      }
                      """;
                return BytesResponse(Encoding.UTF8.GetBytes(manifest));
            }

            if (url == "https://github.com/alice/trust-repo/releases/download/v1.0.0/dt-pack-v1.zip")
                return BytesResponse(zipV1);

            if (url == "https://cdn.example.com/dt-pack-v2.zip")
                return BytesResponse(zipV2);

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        var changedCount = 0;
        using var service = new DutyFlowRepositoryService(
            config,
            host.PluginInterface,
            reposDir,
            handler,
            onRepositoriesChanged: () => changedCount++);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource("https://github.com/alice/trust-repo", "Alice", out _));
        Assert.True(await service.ProbeSourceAsync("https://github.com/alice/trust-repo", ct));
        Assert.True(hitJsDelivr);

        // v1：优先命中 Release 资产，剥离 dt-pack/ 外包层。
        Assert.True(await service.InstallOrUpdatePackageAsync("https://github.com/alice/trust-repo", "dt-pack", ct));
        Assert.True(service.Snapshot.InstalledByPackageId.TryGetValue("dt-pack", out var instV1));
        Assert.Equal("1.0.0", instV1!.Version);
        Assert.Single(instV1.Flows);
        Assert.Equal(1036u, instV1.Flows[0].TerritoryId);
        Assert.Equal("duties/d01sastasha/flow.json", instV1.Flows[0].RelativePath);
        Assert.True(File.Exists(Path.Combine(reposDir, "dt-pack", DutyFlowPackageInstaller.SourceMetadataFileName)));
        Assert.True(changedCount >= 1);

        // v2：Release 404 时回退到 downloadUrl。
        useV2 = true;
        Assert.True(await service.ProbeSourceAsync("https://github.com/alice/trust-repo", ct));
        Assert.True(await service.InstallOrUpdatePackageAsync("https://github.com/alice/trust-repo", "dt-pack", ct));
        Assert.Equal("2.0.0", service.Snapshot.InstalledByPackageId["dt-pack"].Version);

        // 卸载清理目录并触发变更事件。
        var prevChanges = changedCount;
        Assert.True(service.UninstallPackage("dt-pack"));
        Assert.False(Directory.Exists(Path.Combine(reposDir, "dt-pack")));
        Assert.False(service.Snapshot.InstalledByPackageId.ContainsKey("dt-pack"));
        Assert.True(changedCount > prevChanges);
    }

    [Fact]
    public async Task GiteeLatestReleaseApiResolvesManifestAndDownloadsAsset()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-gitee");
        var flowJson = BuildValidFlowJson(1040u, "d05haukke", 6u, "Gitee Haukke");
        var zipBytes = CreateZipBytes(("duties/d05haukke/flow.json", Encoding.UTF8.GetBytes(flowJson)));
        var zipSha = DutyFlowPackageInstaller.ComputeSha256Hex(zipBytes);

        var manifestJson = $$"""
        {
          "schemaVersion": 1,
          "name": "Gitee Trust",
          "packages": [{
            "packageId": "gitee-pack",
            "version": "1.0.0",
            "release": { "tag": "latest", "asset": "gitee-pack.zip" },
            "sha256": "{{zipSha}}"
          }]
        }
        """;

        var giteeReleaseApiJson = """
        {
          "tag_name": "v1.0.0",
          "assets": [
            { "name": "trust-repo.json", "browser_download_url": "https://gitee.com/bob/trust/releases/download/v1.0.0/trust-repo.json" },
            { "name": "gitee-pack.zip", "browser_download_url": "https://gitee.com/bob/trust/releases/download/v1.0.0/gitee-pack.zip" }
          ]
        }
        """;

        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "https://gitee.com/api/v5/repos/bob/trust/releases/latest" => BytesResponse(Encoding.UTF8.GetBytes(giteeReleaseApiJson)),
            "https://gitee.com/bob/trust/releases/download/v1.0.0/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifestJson)),
            "https://gitee.com/bob/trust/releases/download/v1.0.0/gitee-pack.zip" => BytesResponse(zipBytes),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource("https://gitee.com/bob/trust", null, out _));
        Assert.True(await service.ProbeSourceAsync("https://gitee.com/bob/trust", ct));
        Assert.True(await service.InstallOrUpdatePackageAsync("https://gitee.com/bob/trust", "gitee-pack", ct));
        Assert.True(service.Snapshot.InstalledByPackageId.TryGetValue("gitee-pack", out var info));
        Assert.Single(info!.Flows);
        Assert.Equal(1040u, info.Flows[0].TerritoryId);
    }

    [Fact]
    public async Task LooseFilesAllowOptionalJsonSha256VerifyMismatchAndRequireScriptSha256()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-loose");
        var flowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Loose Flow"));
        var safeScriptBytes = Encoding.UTF8.GetBytes(BuildSafeFlowScript("9901_custom_script"));
        var safeScriptSha = DutyFlowPackageInstaller.ComputeSha256Hex(safeScriptBytes);

        var manifest = $$"""
        {
          "schemaVersion": 1,
          "name": "Loose Repo",
          "packages": [
            {
              "packageId": "json-no-sha",
              "version": "1.0.0",
              "files": [{ "path": "duties/d01sastasha/flow.json" }]
            },
            {
              "packageId": "json-bad-sha",
              "version": "1.0.0",
              "files": [{ "path": "duties/d01sastasha/flow.json", "sha256": "{{new string('0', 64)}}" }]
            },
            {
              "packageId": "script-missing-sha",
              "version": "1.0.0",
              "containsScripts": true,
              "files": [
                { "path": "duties/d01sastasha/flow.json" },
                { "path": "duties/d01sastasha/flow-script.cs" }
              ]
            },
            {
              "packageId": "script-valid-sha",
              "version": "1.0.0",
              "containsScripts": true,
              "files": [
                { "path": "duties/d01sastasha/flow.json" },
                { "path": "duties/d01sastasha/flow-script.cs", "sha256": "{{safeScriptSha}}" }
              ]
            }
          ]
        }
        """;

        var manifestUrl = "http://127.0.0.1:9001/repo/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9001/repo/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9001/repo/duties/d01sastasha/flow.json" => BytesResponse(flowBytes),
            "http://127.0.0.1:9001/repo/duties/d01sastasha/flow-script.cs" => BytesResponse(safeScriptBytes),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource(manifestUrl, "LocalLoose", out _));
        Assert.True(await service.ProbeSourceAsync(manifestUrl, ct));

        // 1) JSON 省略 sha256 允许通过。
        Assert.True(await service.InstallOrUpdatePackageAsync(manifestUrl, "json-no-sha", ct));

        // 2) JSON 提供错误 sha256 必须拒绝。
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "json-bad-sha", ct));
        Assert.False(service.Snapshot.InstalledByPackageId.ContainsKey("json-bad-sha"));

        // 3) .cs 缺少 sha256 必须拒绝。
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "script-missing-sha", ct));
        Assert.False(service.Snapshot.InstalledByPackageId.ContainsKey("script-missing-sha"));

        // 4) .cs 提供正确 sha256 且通过 ScriptSafetyPolicy 与 IDutyFlowScript 校验则安装成功并索引脚本。
        Assert.True(await service.InstallOrUpdatePackageAsync(manifestUrl, "script-valid-sha", ct));
        var installed = service.Snapshot.InstalledByPackageId["script-valid-sha"];
        Assert.True(installed.ContainsScripts);
        Assert.Contains("9901_custom_script", installed.ScriptKeys);
    }

    [Fact]
    public void InstallerRejectsZipSlipSymlinkRootedPathsDisallowedDllAndInvalidPayloads()
    {
        var staging = Path.Combine(_tempRoot, "stage-sec");

        // Zip-Slip
        var zipSlip = CreateZipBytes(("../escape.flow.json", "{}"u8.ToArray()));
        Assert.False(DutyFlowPackageInstaller.TryStageFromZip(zipSlip, "sec-pkg", staging, out var err, TestContext.Current.CancellationToken));
        Assert.NotNull(err);

        // 绝对路径
        var rooted = CreateZipBytes(("/etc/passwd.json", "{}"u8.ToArray()));
        Assert.False(DutyFlowPackageInstaller.TryStageFromZip(rooted, "sec-pkg", staging, out _, TestContext.Current.CancellationToken));

        // Unix 符号链接
        var symlinkZip = CreateZipWithSymlink("duties/d01sastasha/flow.json", "target");
        Assert.False(DutyFlowPackageInstaller.TryStageFromZip(symlinkZip, "sec-pkg", staging, out var symErr, TestContext.Current.CancellationToken));
        Assert.Contains("symbolic link", symErr!, StringComparison.OrdinalIgnoreCase);

        // 禁止二进制扩展名（.dll / .exe / .pdb）
        var dllZip = CreateZipBytes(("evil.dll", [0x4D, 0x5A]));
        Assert.False(DutyFlowPackageInstaller.TryStageFromZip(dllZip, "sec-pkg", staging, out var dllErr, TestContext.Current.CancellationToken));
        Assert.Contains("extension", dllErr!, StringComparison.OrdinalIgnoreCase);

        // 禁止保留元数据名
        var reservedZip = CreateZipBytes((".trust-source.json", "{}"u8.ToArray()));
        Assert.False(DutyFlowPackageInstaller.TryStageFromZip(reservedZip, "sec-pkg", staging, out _, TestContext.Current.CancellationToken));

        // 无流程文件的包在暂存校验期被拒绝
        var noFlowsDir = Path.Combine(_tempRoot, "stage-noflows");
        Assert.True(DutyFlowPackageInstaller.TryStageFromFiles([("README.md", "# hi"u8.ToArray())], "sec-pkg", noFlowsDir, out _));
        Assert.False(DutyFlowPackageInstaller.TryValidateStagedPackage(noFlowsDir, null, out _, out _, out var noFlowErr, TestContext.Current.CancellationToken));
        Assert.Contains("flow.json", noFlowErr!, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InstallerRejectsInvalidFlowAndUnsafeScriptDuringStagingWithoutOverwritingExisting()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-validate");
        var validFlowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Good Flow"));
        var invalidFlowBytes = Encoding.UTF8.GetBytes("""{"schemaVersion":1,"territoryId":0,"dutyKey":"","nodes":[]}""");
        var unsafeScriptBytes = Encoding.UTF8.GetBytes("""
            using System.IO;
            namespace BadScripts;
            public sealed class EvilScript : IDutyFlowScript
            {
                public string ScriptKey => "9999_evil";
                public void Reset() { }
                public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
                {
                    _ = File.ReadAllText("secret.txt");
                    return DutyFlowScriptResult.Complete();
                }
            }
            """);
        var unsafeScriptSha = DutyFlowPackageInstaller.ComputeSha256Hex(unsafeScriptBytes);

        // 先正常装入一版有效包，用于验证失败更新不会破坏已安装目录。
        var goodZip = CreateZipBytes(("duties/d01sastasha/flow.json", validFlowBytes));
        var goodSha = DutyFlowPackageInstaller.ComputeSha256Hex(goodZip);
        var badFlowZip = CreateZipBytes(("duties/d01sastasha/flow.json", invalidFlowBytes));
        var badFlowSha = DutyFlowPackageInstaller.ComputeSha256Hex(badFlowZip);
        var badScriptZip = CreateZipBytes(
            ("duties/d01sastasha/flow.json", validFlowBytes),
            ("duties/d01sastasha/flow-script.cs", unsafeScriptBytes));
        var badScriptSha = DutyFlowPackageInstaller.ComputeSha256Hex(badScriptZip);

        var manifest = $$"""
        {
          "schemaVersion": 1,
          "name": "Validation Repo",
          "packages": [
            { "packageId": "val-pkg", "version": "1.0.0", "downloadUrl": "good.zip", "sha256": "{{goodSha}}" },
            { "packageId": "bad-flow", "version": "1.0.0", "downloadUrl": "bad-flow.zip", "sha256": "{{badFlowSha}}" },
            { "packageId": "bad-script-zip", "version": "1.0.0", "downloadUrl": "bad-script.zip", "sha256": "{{badScriptSha}}" },
            {
              "packageId": "bad-script-loose",
              "version": "1.0.0",
              "files": [
                { "path": "duties/d01sastasha/flow.json" },
                { "path": "duties/d01sastasha/flow-script.cs", "sha256": "{{unsafeScriptSha}}" }
              ]
            },
            { "packageId": "missing-zip-sha", "version": "1.0.0", "downloadUrl": "good.zip" }
          ]
        }
        """;

        var manifestUrl = "http://127.0.0.1:9002/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9002/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9002/good.zip" => BytesResponse(goodZip),
            "http://127.0.0.1:9002/bad-flow.zip" => BytesResponse(badFlowZip),
            "http://127.0.0.1:9002/bad-script.zip" => BytesResponse(badScriptZip),
            "http://127.0.0.1:9002/duties/d01sastasha/flow.json" => BytesResponse(validFlowBytes),
            "http://127.0.0.1:9002/duties/d01sastasha/flow-script.cs" => BytesResponse(unsafeScriptBytes),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource(manifestUrl, null, out _));
        Assert.True(await service.ProbeSourceAsync(manifestUrl, ct));

        Assert.True(await service.InstallOrUpdatePackageAsync(manifestUrl, "val-pkg", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "bad-flow", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "bad-script-zip", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "bad-script-loose", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "missing-zip-sha", ct));

        Assert.Single(service.Snapshot.InstalledByPackageId);
        Assert.True(service.Snapshot.InstalledByPackageId.ContainsKey("val-pkg"));
    }

    [Fact]
    public void PruneStaleFoldersCleansOnlyExpiredStagingAndBackupDirectories()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-prune");
        var activeDir = Path.Combine(reposDir, "active-pkg");
        var staleStaging = Path.Combine(reposDir, ".staging");
        var staleBak = Path.Combine(reposDir, ".active-pkg.bak.1111");
        var freshBak = Path.Combine(reposDir, ".active-pkg.bak.2222");
        Directory.CreateDirectory(activeDir);
        Directory.CreateDirectory(staleStaging);
        Directory.CreateDirectory(staleBak);
        Directory.CreateDirectory(freshBak);

        var oldUtc = DateTime.UtcNow.AddHours(-3);
        Directory.SetLastWriteTimeUtc(staleStaging, oldUtc);
        Directory.SetLastWriteTimeUtc(staleBak, oldUtc);

        DutyFlowPackageInstaller.PruneStaleFolders(reposDir, maxAgeMinutes: 60);

        Assert.True(Directory.Exists(activeDir));
        Assert.False(Directory.Exists(staleStaging));
        Assert.False(Directory.Exists(staleBak));
        Assert.True(Directory.Exists(freshBak));
    }

    [Fact]
    public async Task ConcurrentInstallIsGuardedAndDisposeCancelsInFlightWorkWithinBound()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-concurrency");
        var flowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Slow Flow"));
        var zipBytes = CreateZipBytes(("duties/d01sastasha/flow.json", flowBytes));
        var sha = DutyFlowPackageInstaller.ComputeSha256Hex(zipBytes);
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{ "packageId": "slow-pkg", "version": "1.0.0", "downloadUrl": "slow.zip", "sha256": "{{sha}}" }]
        }
        """;

        var downloadStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowFinish = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var handler = new AsyncStubHttpMessageHandler(async (req, ct) =>
        {
            if (req.RequestUri!.AbsoluteUri.EndsWith("trust-repo.json", StringComparison.Ordinal))
                return BytesResponse(Encoding.UTF8.GetBytes(manifest));

            downloadStarted.TrySetResult();
            await allowFinish.Task.WaitAsync(ct);
            return BytesResponse(zipBytes);
        });

        var manifestUrl = "http://127.0.0.1:9003/trust-repo.json";
        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource(manifestUrl, null, out _));
        Assert.True(await service.ProbeSourceAsync(manifestUrl, ct));

        var firstInstall = service.InstallOrUpdatePackageAsync(manifestUrl, "slow-pkg", ct);
        await downloadStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), ct);

        // 同包并发安装被去重拦截。
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "slow-pkg", ct));

        // Dispose 取消在途请求并在有界时间内返回。
        var sw = System.Diagnostics.Stopwatch.StartNew();
        service.Dispose();
        sw.Stop();
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5));

        Assert.False(await firstInstall);
    }

    [Fact]
    public async Task FourTierPriorityCustomOverLocalOverRepoOverOfficialAndDisableUninstallFallback()
    {
        const ulong charA = 0x1111_2222_3333_4444UL;
        using var packTemp = new ContentPackTestFixtures.TempDirectory("trust-prio");
        var installedRoot = Path.Combine(packTemp.Path, "Installed");
        var bundledPacksDir = Path.Combine(installedRoot, "Packs");
        var officialRoot = Path.Combine(bundledPacksDir, "_official");
        Directory.CreateDirectory(Path.Combine(officialRoot, "global"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "duties"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "index"));
        var roots = new ContentPackRoots(officialRoot);

        // 构造官方包：d01sastasha (T=1036, CFC=4)
        var officialFlowJson = BuildValidFlowJson(1036u, "d01sastasha", 4u, "Official Sastasha");
        var officialSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow.json", officialFlowJson);
        var officialEntry = ContentPackTestFixtures.Entry(
            "d01sastasha",
            ContentPackRoles.Flow,
            "default",
            "bundle",
            "duties/d01sastasha/flow.json",
            officialSha,
            e =>
            {
                e["territoryId"] = 1036u;
                e["cfcId"] = 4u;
            });
        ContentPackTestFixtures.WritePackV2(officialRoot, "_official", "official", "_official", [officialEntry], priority: 0);

        var packsDir = Path.Combine(packTemp.Path, "UserData", "Packs");
        var reposDir = Path.Combine(packTemp.Path, "DutyFlowRepos");
        var layout = new RuntimePathLayout(
            RuntimeRoot: installedRoot,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: installedRoot,
            AcrRootDirectory: Path.Combine(packTemp.Path, "ACR"),
            TimelineSkillsDirectory: Path.Combine(packTemp.Path, "TimelineSkills"),
            LogDirectory: Path.Combine(packTemp.Path, "Log"),
            PacksDirectory: packsDir,
            BundledPacksDirectory: bundledPacksDir,
            DutyFlowReposDirectoryOverride: reposDir);

        // 构造两个存在重叠副本的第三方配置包：alpha-pack 与 beta-pack（alpha 确定性优先于 beta，且均高于官方）。
        var alphaZip = CreateZipBytes(("duties/d01sastasha/flow.json", Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Alpha Repo Sastasha"))));
        var betaZip = CreateZipBytes(("duties/d01sastasha/flow.json", Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Beta Repo Sastasha"))));
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [
            { "packageId": "alpha-pack", "version": "1.0.0", "downloadUrl": "alpha.zip", "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(alphaZip)}}" },
            { "packageId": "beta-pack", "version": "1.0.0", "downloadUrl": "beta.zip", "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(betaZip)}}" }
          ]
        }
        """;

        var manifestUrl = "http://127.0.0.1:9004/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9004/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9004/alpha.zip" => BytesResponse(alphaZip),
            "http://127.0.0.1:9004/beta.zip" => BytesResponse(betaZip),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var world = new SimulatedCombatWorld();
        world.SetHeader(132u, 1);
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.None });
        var host = new MockDalamudHost(world);
        ((MockPlayerState)host.PlayerState).ContentId = charA;
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };

        using var repoService = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);

        using var provider = services.BuildServiceProvider();
        var dutyService = provider.GetRequiredService<DutyFlowService>();
        var packRuntime = provider.GetRequiredService<IContentPackRuntime>();
        var charIdentity = provider.GetRequiredService<CharacterIdentityService>();
        charIdentity.SyncNow();

        // 0) 初始仅官方包。
        var flows0 = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Official Sastasha", Assert.Single(flows0).DisplayName);

        // 1) 安装 beta-pack 后覆盖官方包。
        var ct = TestContext.Current.CancellationToken;
        Assert.True(repoService.AddSource(manifestUrl, null, out _));
        Assert.True(await repoService.ProbeSourceAsync(manifestUrl, ct));
        Assert.True(await repoService.InstallOrUpdatePackageAsync(manifestUrl, "beta-pack", ct));
        Assert.True(dutyService.WaitForPendingPreviewFlows());
        var flowsBeta = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Beta Repo Sastasha", Assert.Single(flowsBeta).DisplayName);

        // 2) 再安装 alpha-pack：双包重叠无重复键错误，且按 PackageId 序数 alpha 确定性胜出。
        Assert.True(await repoService.InstallOrUpdatePackageAsync(manifestUrl, "alpha-pack", ct));
        Assert.True(dutyService.WaitForPendingPreviewFlows());
        var flowsAlpha = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Alpha Repo Sastasha", Assert.Single(flowsAlpha).DisplayName);

        // 单图惰性加载路径同样命中 alpha-pack。
        var runtimeCatalog = provider.GetRequiredService<DutyFlowCatalog>();
        var runPlan = config.DutyFlow.GetActiveRunPlan();
        runPlan.SelectionMode = DutySelectionMode.SpecificDuty;
        runPlan.TargetTerritoryId = 1036u;
        runPlan.TargetDutyKey = "d01sastasha";
        dutyService.StartCycle();
        Assert.True(runtimeCatalog.TryGetMetadata(1036u, out var runtimeMeta));
        Assert.Contains("alpha-pack", runtimeMeta.FilePath, StringComparison.OrdinalIgnoreCase);
        dutyService.StopCycle();

        // 3) 停用 alpha-pack 后自动回退至 beta-pack。
        Assert.True(repoService.SetPackageEnabled("alpha-pack", enabled: false));
        Assert.True(dutyService.WaitForPendingPreviewFlows());
        var flowsAfterDisableAlpha = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Beta Repo Sastasha", Assert.Single(flowsAfterDisableAlpha).DisplayName);

        // 4) 未授权的旧版 Packs/local/duties/ 覆写不得自动生效；显式授权的内容包本地稿高于仓库与官方，删除后回退仓库。
        provider.GetRequiredService<FrameworkDispatcher>().MarkFrameworkThread();
        var legacyLocalFlowPath = Path.Combine(layout.LocalDutiesDirectory, "d01sastasha", "flow.json");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyLocalFlowPath)!);
        File.WriteAllText(legacyLocalFlowPath, BuildValidFlowJson(1036u, "d01sastasha", 4u, "Unauthorized Legacy Sastasha"));
        var flowsLegacyIgnored = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Beta Repo Sastasha", Assert.Single(flowsLegacyIgnored).DisplayName);

        var draft = packRuntime.Lifecycle.SaveLocalDraft(
            OfficialPackTrustAnchor.OfficialPackId,
            "local-flow-draft",
            "bundle",
            "duties/d01sastasha/flow.json",
            BuildValidFlowJson(1036u, "d01sastasha", 4u, "Draft Sastasha"));
        Assert.NotNull(draft);
        // 未授权草稿不得生效。
        var flowsUnauthDraft = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Beta Repo Sastasha", Assert.Single(flowsUnauthDraft).DisplayName);

        Assert.NotNull(packRuntime.Lifecycle.AuthorizeDraft("local-flow-draft", [ContentPackRoles.Flow], charA));
        var flowsDraft = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Draft Sastasha", Assert.Single(flowsDraft).DisplayName);
        Assert.True(dutyService.TryLoadSingleFlowForTarget(new DutyFlowCatalog(), 1036u, null, 4u,
            keepLastValidOnError: false, out var draftFlow, out var draftError), draftError?.Message);
        Assert.Equal("Draft Sastasha", draftFlow!.DisplayName);

        Assert.True(packRuntime.Lifecycle.DeleteLocalDraft("local-flow-draft"));
        var flowsAfterDraftDeleted = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Beta Repo Sastasha", Assert.Single(flowsAfterDraftDeleted).DisplayName);

        const string managedKey = "sastasha_setpos";
        const string managedPath = "duties/sastasha_setpos/flow.json";
        var managedDir = Path.Combine(packTemp.Path, "managed-source");
        var managedHash = ContentPackTestFixtures.WriteFile(managedDir, managedPath,
            BuildValidFlowJson(1036u, managedKey, 4u, "Managed Sastasha"));
        var managedEntry = ContentPackTestFixtures.Entry(managedKey, ContentPackRoles.Flow, "default",
            "bundle", managedPath, managedHash, e =>
            {
                e["territoryId"] = 1036u;
                e["cfcId"] = 4u;
            });
        ContentPackTestFixtures.WritePackV2(managedDir, "managed-flow", "managed", "managed-flow", [managedEntry]);
        var installed = packRuntime.Lifecycle.InstallPack(managedDir);
        Assert.True(installed.Succeeded, installed.Error);
        Assert.NotNull(packRuntime.Lifecycle.AuthorizePack("managed-flow", [ContentPackRoles.Flow], charA));
        Assert.True(dutyService.TryLoadSingleFlowForTarget(new DutyFlowCatalog(), 1036u, null, 0u,
            keepLastValidOnError: false, out var managedFlow, out var managedError), managedError?.Message);
        Assert.Equal("Managed Sastasha", managedFlow!.DisplayName);
        Assert.True(packRuntime.Lifecycle.UninstallPack("managed-flow"));

        // 5) CustomFlowsDirectory 完全替代 Local/Repo/Official。
        var customDir = Path.Combine(_tempRoot, "custom-flows");
        Directory.CreateDirectory(customDir);
        File.WriteAllText(Path.Combine(customDir, "d01sastasha.flow.json"), BuildValidFlowJson(1036u, "d01sastasha", 4u, "Custom Sastasha"));
        config.DutyFlow.CustomFlowsDirectory = customDir;
        var flowsCustom = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Custom Sastasha", Assert.Single(flowsCustom).DisplayName);

        // 6) 清除自定义目录与旧版文件、卸载两个仓库包后回退官方包。
        config.DutyFlow.CustomFlowsDirectory = string.Empty;
        File.Delete(legacyLocalFlowPath);
        Uninstall("alpha-pack");
        Uninstall("beta-pack");
        var flowsBackToOfficial = dutyService.GetAvailableFlows(forceReload: true);
        Assert.Equal("Official Sastasha", Assert.Single(flowsBackToOfficial).DisplayName);

        void Uninstall(string id)
        {
            var removed = repoService.UninstallPackage(id);
            Assert.True(removed, repoService.Snapshot.OperationsByPackageId.GetValueOrDefault(id)?.Error);
            Assert.True(dutyService.WaitForPendingPreviewFlows());
        }
    }

    [Fact]
    public async Task ScriptHostResolvesRepoScriptBetweenLocalAndOfficialAndFallsBackOnUninstall()
    {
        const ulong charA = 0x1111_2222_3333_4444UL;
        using var packTemp = new ContentPackTestFixtures.TempDirectory("trust-script-prio");
        var installedRoot = Path.Combine(packTemp.Path, "Installed");
        var bundledPacksDir = Path.Combine(installedRoot, "Packs");
        var officialRoot = Path.Combine(bundledPacksDir, "_official");
        Directory.CreateDirectory(Path.Combine(officialRoot, "global"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "duties"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "index"));
        var roots = new ContentPackRoots(officialRoot);

        const string scriptKey = "1036_test_script";
        var officialScript = BuildSafeFlowScript(scriptKey, marker: "official");
        var officialSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow-script.cs", officialScript);
        var officialFlowSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow.json", BuildValidFlowJson(1036u, "d01sastasha", 4u, "Official Sastasha"));
        var scriptEntry = ContentPackTestFixtures.Entry(
            "d01sastasha",
            ContentPackRoles.FlowScript,
            scriptKey,
            "bundle",
            "duties/d01sastasha/flow-script.cs",
            officialSha,
            e =>
            {
                e["territoryId"] = 1036u;
                e["scriptKey"] = scriptKey;
                e["scriptSteps"] = new JsonArray("step_1");
                e["unknownStepResult"] = "fail";
            });
        var flowEntry = ContentPackTestFixtures.Entry(
            "d01sastasha",
            ContentPackRoles.Flow,
            "default",
            "bundle",
            "duties/d01sastasha/flow.json",
            officialFlowSha,
            e =>
            {
                e["territoryId"] = 1036u;
                e["cfcId"] = 4u;
                e["scriptNodes"] = new JsonArray(new JsonObject
                {
                    ["id"] = "script_step_1",
                    ["scriptKey"] = scriptKey,
                    ["scriptStep"] = "step_1",
                    ["scriptTimeoutSec"] = 15,
                });
            });
        ContentPackTestFixtures.WritePackV2(officialRoot, "_official", "official", "_official", [scriptEntry, flowEntry], priority: 0);

        var packsDir = Path.Combine(packTemp.Path, "UserData", "Packs");
        var reposDir = Path.Combine(packTemp.Path, "DutyFlowRepos");
        var layout = new RuntimePathLayout(
            RuntimeRoot: installedRoot,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: installedRoot,
            AcrRootDirectory: Path.Combine(packTemp.Path, "ACR"),
            TimelineSkillsDirectory: Path.Combine(packTemp.Path, "TimelineSkills"),
            LogDirectory: Path.Combine(packTemp.Path, "Log"),
            PacksDirectory: packsDir,
            BundledPacksDirectory: bundledPacksDir,
            DutyFlowReposDirectoryOverride: reposDir);

        var repoFlowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Repo Sastasha"));
        var repoScriptBytes = Encoding.UTF8.GetBytes(BuildSafeFlowScript(scriptKey, marker: "repo"));
        var repoZip = CreateZipBytes(
            ("duties/d01sastasha/flow.json", repoFlowBytes),
            ("duties/d01sastasha/flow-script.cs", repoScriptBytes));
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{
            "packageId": "script-pack",
            "version": "1.0.0",
            "containsScripts": true,
            "downloadUrl": "script-pack.zip",
            "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(repoZip)}}"
          }]
        }
        """;

        var manifestUrl = "http://127.0.0.1:9005/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9005/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9005/script-pack.zip" => BytesResponse(repoZip),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        var charProvider = new StubCharacterIdentityProvider(charA);
        using var lifecycle = new ContentPackLifecycleService(packsDir, officialRoot);
        using var packRuntime = new ContentPackRuntimeService(lifecycle, charProvider);
        using var repoService = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);
        using var scriptHost = new DutyFlowScriptHost(config, layout, frameworkDispatcher: null, repositoryService: repoService, contentPackRuntime: packRuntime);

        // 1) 初始命中官方脚本。
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var officialInstance, out var err1), err1);
        Assert.Equal("MarkerScript_official", officialInstance!.GetType().Name);
        Assert.False(packRuntime.Current.TryResolveFlowScript(scriptKey, "unrelated", 1036u, out _));
        Assert.True(packRuntime.Current.TryResolveFlowScript(scriptKey, "d01sastasha", 1036u, out var first));
        Assert.True(packRuntime.Current.TryResolveFlowScript(scriptKey.ToUpperInvariant(), "D01SASTASHA", 1036u, out var cached));
        Assert.Same(first, cached);

        // 2) 安装仓库包后命中仓库脚本。
        var ct = TestContext.Current.CancellationToken;
        Assert.True(repoService.AddSource(manifestUrl, null, out _));
        Assert.True(await repoService.ProbeSourceAsync(manifestUrl, ct));
        Assert.True(await repoService.InstallOrUpdatePackageAsync(manifestUrl, "script-pack", ct));
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var repoInstance, out var err2), err2);
        Assert.Equal("MarkerScript_repo", repoInstance!.GetType().Name);
        Assert.False(repoService.TryResolveScriptFile(scriptKey, "unrelated", out _));

        // 3) 未授权的旧版 Packs/local/duties/ 脚本不得自动加载；显式授权的内容包本地稿高于仓库脚本。
        var legacyLocalScriptPath = Path.Combine(layout.LocalDutiesDirectory, "d01sastasha", "flow-script.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(legacyLocalScriptPath)!);
        File.WriteAllText(legacyLocalScriptPath, BuildSafeFlowScript(scriptKey, marker: "legacy"));
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var stillRepoInstance, out var errLegacy), errLegacy);
        Assert.Equal("MarkerScript_repo", stillRepoInstance!.GetType().Name);

        Assert.NotNull(lifecycle.SaveLocalDraft(
            OfficialPackTrustAnchor.OfficialPackId,
            "local-script-draft",
            "bundle",
            "duties/d01sastasha/flow-script.cs",
            BuildSafeFlowScript(scriptKey, marker: "draft")));
        Assert.NotNull(lifecycle.AuthorizeDraft("local-script-draft", [ContentPackRoles.FlowScript], charA));
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var draftInstance, out var errDraft), errDraft);
        Assert.Equal("MarkerScript_draft", draftInstance!.GetType().Name);

        Assert.True(lifecycle.DeleteLocalDraft("local-script-draft"));
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var backToRepoInstance, out var errBackRepo), errBackRepo);
        Assert.Equal("MarkerScript_repo", backToRepoInstance!.GetType().Name);

        // 显式 CustomDutiesDirectory 完全替代仓库与官方脚本。
        var customDutiesDir = Path.Combine(packTemp.Path, "custom-duties");
        var customScriptPath = Path.Combine(customDutiesDir, "flow-scripts", $"{scriptKey}.cs");
        Directory.CreateDirectory(Path.GetDirectoryName(customScriptPath)!);
        File.WriteAllText(customScriptPath, BuildSafeFlowScript(scriptKey, marker: "custom"));
        config.Mechanics.CustomDutiesDirectory = customDutiesDir;
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var customInstance, out var errCustom), errCustom);
        Assert.Equal("MarkerScript_custom", customInstance!.GetType().Name);

        // 4) 清除自定义目录、删除旧版文件并卸载仓库包后回退官方脚本。
        config.Mechanics.CustomDutiesDirectory = string.Empty;
        File.Delete(legacyLocalScriptPath);
        Assert.True(repoService.UninstallPackage("script-pack"));
        scriptHost.UnloadAll();
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var fallbackInstance, out var err4), err4);
        Assert.Equal("MarkerScript_official", fallbackInstance!.GetType().Name);
    }

    [Fact]
    public async Task MidDutyRepositoryChangePreservesActiveCatalogAndScriptAndFlushesAfterDutyExit()
    {
        using var packTemp = new ContentPackTestFixtures.TempDirectory("trust-midduty");
        var installedRoot = Path.Combine(packTemp.Path, "Installed");
        var bundledPacksDir = Path.Combine(installedRoot, "Packs");
        var officialRoot = Path.Combine(bundledPacksDir, "_official");
        Directory.CreateDirectory(Path.Combine(officialRoot, "global"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "duties"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "index"));

        const string scriptKey = "1036_mid_duty_script";
        var officialScriptSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow-script.cs", BuildSafeFlowScript(scriptKey, marker: "official"));
        var officialFlowSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow.json", BuildValidFlowJson(1036u, "d01sastasha", 4u, "Official Sastasha"));
        var scriptEntry = ContentPackTestFixtures.Entry("d01sastasha", ContentPackRoles.FlowScript, scriptKey, "bundle", "duties/d01sastasha/flow-script.cs", officialScriptSha, e =>
        {
            e["territoryId"] = 1036u;
            e["scriptKey"] = scriptKey;
            e["scriptSteps"] = new JsonArray("step_1");
            e["unknownStepResult"] = "fail";
        });
        var flowEntry = ContentPackTestFixtures.Entry("d01sastasha", ContentPackRoles.Flow, "default", "bundle", "duties/d01sastasha/flow.json", officialFlowSha, e =>
        {
            e["territoryId"] = 1036u;
            e["cfcId"] = 4u;
            e["scriptNodes"] = new JsonArray(new JsonObject
            {
                ["id"] = "script_step_1",
                ["scriptKey"] = scriptKey,
                ["scriptStep"] = "step_1",
                ["scriptTimeoutSec"] = 15,
            });
        });
        ContentPackTestFixtures.WritePackV2(officialRoot, "_official", "official", "_official", [scriptEntry, flowEntry], priority: 0);

        var packsDir = Path.Combine(packTemp.Path, "UserData", "Packs");
        var reposDir = Path.Combine(packTemp.Path, "DutyFlowRepos");
        var layout = new RuntimePathLayout(
            RuntimeRoot: installedRoot,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: installedRoot,
            AcrRootDirectory: Path.Combine(packTemp.Path, "ACR"),
            TimelineSkillsDirectory: Path.Combine(packTemp.Path, "TimelineSkills"),
            LogDirectory: Path.Combine(packTemp.Path, "Log"),
            PacksDirectory: packsDir,
            BundledPacksDirectory: bundledPacksDir,
            DutyFlowReposDirectoryOverride: reposDir);

        var repoZip = CreateZipBytes(
            ("duties/d01sastasha/flow.json", Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Repo Sastasha"))),
            ("duties/d01sastasha/flow-script.cs", Encoding.UTF8.GetBytes(BuildSafeFlowScript(scriptKey, marker: "repo"))));
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{
            "packageId": "mid-pack",
            "version": "1.0.0",
            "containsScripts": true,
            "downloadUrl": "mid-pack.zip",
            "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(repoZip)}}"
          }]
        }
        """;
        var manifestUrl = "http://127.0.0.1:9006/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9006/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9006/mid-pack.zip" => BytesResponse(repoZip),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var world = new SimulatedCombatWorld();
        world.SetHeader(1036u, 1);
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.InProgress, IsDutyStarted = true });
        var host = new MockDalamudHost(world);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };

        using var repoService = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);

        using var provider = services.BuildServiceProvider();
        var dutyService = provider.GetRequiredService<DutyFlowService>();
        var runtimeCatalog = provider.GetRequiredService<DutyFlowCatalog>();
        var scriptHost = provider.GetRequiredService<DutyFlowScriptHost>();
        var routine = provider.GetRequiredService<CombatRoutineService>();

        // 进本启动并加载官方脚本与官方流程。
        var runPlan = config.DutyFlow.GetActiveRunPlan();
        runPlan.TargetRunCount = 2;
        runPlan.SelectionMode = DutySelectionMode.SpecificDuty;
        runPlan.TargetTerritoryId = 1036u;
        runPlan.TargetDutyKey = "d01sastasha";
        dutyService.StartCycle();
        Assert.True(runtimeCatalog.TryGetByTerritory(1036u, out var activeOfficialDoc));
        Assert.Equal("Official Sastasha", activeOfficialDoc.DisplayName);
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var loadedOfficialScript, out var err), err);
        Assert.Equal(1, scriptHost.LoadedScriptCount);

        // 副本进行中安装仓库包并触发 NotifyRepositoriesChanged：不得清空活跃 _catalog 或卸载运行中脚本。
        var ct = TestContext.Current.CancellationToken;
        Assert.True(repoService.AddSource(manifestUrl, null, out _));
        Assert.True(await repoService.ProbeSourceAsync(manifestUrl, ct));
        Assert.True(await repoService.InstallOrUpdatePackageAsync(manifestUrl, "mid-pack", ct));

        Assert.True(runtimeCatalog.TryGetByTerritory(1036u, out var stillActiveDoc));
        Assert.Equal("Official Sastasha", stillActiveDoc.DisplayName);
        Assert.Equal(1, scriptHost.LoadedScriptCount);
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var stillLoadedScript, out _));
        Assert.Same(loadedOfficialScript, stillLoadedScript);

        // 退出副本后首帧自动冲刷延迟的仓库失效标记，清空旧脚本并重载新仓库流程。
        world.SetHeader(132u, 1);
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.None, IsDutyStarted = null });
        world.Advance(100);
        routine.ProcessFrame(
            provider.GetRequiredService<CombatRoutineHotkeys>(),
            provider.GetRequiredService<TimelineInterpreter>(),
            provider.GetRequiredService<IBindingDispatcher>());
        ((IFrameworkUpdate)dutyService).OnFrameworkUpdate();

        Assert.Equal(0, scriptHost.LoadedScriptCount);
        Assert.True(runtimeCatalog.TryGetByTerritory(1036u, out var reloadedDoc));
        Assert.Equal("Repo Sastasha", reloadedDoc.DisplayName);
        Assert.True(scriptHost.TryResolve(scriptKey, "d01sastasha", 1036u, out var reloadedRepoScript, out _));
        Assert.Equal("MarkerScript_repo", reloadedRepoScript!.GetType().Name);
    }

    [Theory]
    [InlineData("d01sastasha", "d01sastasha", 1036u, 4u)]
    [InlineData("sastasha_setpos", "sastasha_setpos", 1036u, 4u)]
    [InlineData("sastasha_setpos", null, 1036u, 0u)]
    [InlineData("sastasha_setpos", null, 0u, 4u)]
    public async Task SingleFlowUpsertOfRepoFlowOverridesExistingOfficialEntryWithoutReplaceFlag(
        string repoKey, string? requestedKey, uint territory, uint condition)
    {
        using var packTemp = new ContentPackTestFixtures.TempDirectory("trust-upsert-prio");
        var installedRoot = Path.Combine(packTemp.Path, "Installed");
        var bundledPacksDir = Path.Combine(installedRoot, "Packs");
        var officialRoot = Path.Combine(bundledPacksDir, "_official");
        Directory.CreateDirectory(Path.Combine(officialRoot, "global"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "duties"));
        Directory.CreateDirectory(Path.Combine(officialRoot, "index"));

        var officialSha = ContentPackTestFixtures.WriteFile(officialRoot, "duties/d01sastasha/flow.json", BuildValidFlowJson(1036u, "d01sastasha", 4u, "Official Sastasha"));
        var officialEntry = ContentPackTestFixtures.Entry("d01sastasha", ContentPackRoles.Flow, "default", "bundle", "duties/d01sastasha/flow.json", officialSha, e =>
        {
            e["territoryId"] = 1036u;
            e["cfcId"] = 4u;
        });
        ContentPackTestFixtures.WritePackV2(officialRoot, "_official", "official", "_official", [officialEntry], priority: 0);

        var packsDir = Path.Combine(packTemp.Path, "UserData", "Packs");
        var reposDir = Path.Combine(packTemp.Path, "DutyFlowRepos");
        var layout = new RuntimePathLayout(
            RuntimeRoot: installedRoot,
            CoreDirectory: AppContext.BaseDirectory,
            ResourcesDirectory: installedRoot,
            AcrRootDirectory: Path.Combine(packTemp.Path, "ACR"),
            TimelineSkillsDirectory: Path.Combine(packTemp.Path, "TimelineSkills"),
            LogDirectory: Path.Combine(packTemp.Path, "Log"),
            PacksDirectory: packsDir,
            BundledPacksDirectory: bundledPacksDir,
            DutyFlowReposDirectoryOverride: reposDir);

        var repoZip = CreateZipBytes(($"duties/{repoKey}/flow.json", Encoding.UTF8.GetBytes(
            BuildValidFlowJson(1036u, repoKey, 4u, "Repo Sastasha"))));
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{
            "packageId": "override-pack",
            "version": "1.0.0",
            "downloadUrl": "override.zip",
            "sha256": "{{DutyFlowPackageInstaller.ComputeSha256Hex(repoZip)}}"
          }]
        }
        """;
        var manifestUrl = "http://127.0.0.1:9007/trust-repo.json";
        var handler = new StubHttpMessageHandler(req => req.RequestUri!.AbsoluteUri switch
        {
            "http://127.0.0.1:9007/trust-repo.json" => BytesResponse(Encoding.UTF8.GetBytes(manifest)),
            "http://127.0.0.1:9007/override.zip" => BytesResponse(repoZip),
            _ => new HttpResponseMessage(HttpStatusCode.NotFound),
        });

        var world = new SimulatedCombatWorld();
        world.SetHeader(132u, 1);
        world.SetEncounter(default(EncounterSnapshot) with { DutyState = DutyState.None });
        var host = new MockDalamudHost(world);
        var config = new Configuration { Probe = new ProbeSettings { Enabled = false } };

        using var repoService = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);
        var services = new ServiceCollection();
        services.AddSingleton<IDalamudHost>(host);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);
        ServiceRegistrar.Register(services);
        SimulatorEnvironment.Apply(services, world);
        services.AddSingleton(config);
        services.AddSingleton(layout);
        services.AddSingleton(repoService);

        using var provider = services.BuildServiceProvider();
        var dutyService = provider.GetRequiredService<DutyFlowService>();

        // 先在目标目录装入官方流程（priority=0）。
        var catalog = new DutyFlowCatalog();
        Assert.True(dutyService.TryLoadSingleFlowForTarget(catalog, 1036u, "d01sastasha", 4u, keepLastValidOnError: false, out var officialDoc, out var err1, replaceDifferentPath: false), err1?.Message);
        Assert.Equal("Official Sastasha", officialDoc!.DisplayName);

        // 安装仓库包后，以 replaceDifferentPath=false 再次单图 upsert：仓库优先级(1)应干净覆盖官方(0)，绝不报 Duplicate TerritoryId。
        var ct = TestContext.Current.CancellationToken;
        Assert.True(repoService.AddSource(manifestUrl, null, out _));
        Assert.True(await repoService.ProbeSourceAsync(manifestUrl, ct));
        Assert.True(await repoService.InstallOrUpdatePackageAsync(manifestUrl, "override-pack", ct));

        Assert.True(dutyService.TryLoadSingleFlowForTarget(catalog, territory, requestedKey, condition, keepLastValidOnError: false, out var repoDoc, out var err2, replaceDifferentPath: false), err2?.Message);
        Assert.Equal("Repo Sastasha", repoDoc!.DisplayName);
        if (repoKey != "d01sastasha")
        {
            Assert.True(dutyService.TryLoadSingleFlowForTarget(new DutyFlowCatalog(), 1036u, "d01sastasha", 4u,
                keepLastValidOnError: false, out var pinned, out var pinError), pinError?.Message);
            Assert.Equal("Official Sastasha", pinned!.DisplayName);
        }
    }

    [Fact]
    public async Task BadZipSha256OrZipSlipDoesNotFallBackToLooseFiles()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-no-fallback");
        var validFlowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Fallback Flow"));
        var goodZip = CreateZipBytes(("duties/d01sastasha/flow.json", validFlowBytes));
        var zipSlipZip = CreateZipBytes(("../evil.flow.json", validFlowBytes));
        var zipSlipSha = DutyFlowPackageInstaller.ComputeSha256Hex(zipSlipZip);

        var looseFileRequested = false;
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [
            {
              "packageId": "bad-sha-with-files",
              "version": "1.0.0",
              "downloadUrl": "good.zip",
              "sha256": "{{new string('a', 64)}}",
              "files": [{ "path": "duties/d01sastasha/flow.json" }]
            },
            {
              "packageId": "missing-sha-with-files",
              "version": "1.0.0",
              "downloadUrl": "good.zip",
              "files": [{ "path": "duties/d01sastasha/flow.json" }]
            },
            {
              "packageId": "zipslip-with-files",
              "version": "1.0.0",
              "downloadUrl": "zipslip.zip",
              "sha256": "{{zipSlipSha}}",
              "files": [{ "path": "duties/d01sastasha/flow.json" }]
            }
          ]
        }
        """;

        var manifestUrl = "http://127.0.0.1:9008/trust-repo.json";
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            if (url == "http://127.0.0.1:9008/trust-repo.json")
                return BytesResponse(Encoding.UTF8.GetBytes(manifest));
            if (url == "http://127.0.0.1:9008/good.zip")
                return BytesResponse(goodZip);
            if (url == "http://127.0.0.1:9008/zipslip.zip")
                return BytesResponse(zipSlipZip);
            if (url == "http://127.0.0.1:9008/duties/d01sastasha/flow.json")
            {
                looseFileRequested = true;
                return BytesResponse(validFlowBytes);
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler, allowLoopbackForTests: true);

        var ct = TestContext.Current.CancellationToken;
        Assert.True(service.AddSource(manifestUrl, null, out _));
        Assert.True(await service.ProbeSourceAsync(manifestUrl, ct));

        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "bad-sha-with-files", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "missing-sha-with-files", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync(manifestUrl, "zipslip-with-files", ct));
        Assert.False(looseFileRequested);
        Assert.Empty(service.Snapshot.InstalledByPackageId);
    }

    [Fact]
    public async Task FetchBlocksHttpsToHttpRedirectDowngradeOnManifestAndPackageDownloads()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-redirect");
        var validFlowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(1036u, "d01sastasha", 4u, "Downgraded"));
        var zipBytes = CreateZipBytes(("duties/d01sastasha/flow.json", validFlowBytes));
        var zipSha = DutyFlowPackageInstaller.ComputeSha256Hex(zipBytes);
        var manifest = $$"""
        {
          "schemaVersion": 1,
          "packages": [{
            "packageId": "redir-pkg",
            "version": "1.0.0",
            "downloadUrl": "https://cdn.example.com/redir-pkg.zip",
            "sha256": "{{zipSha}}",
            "files": [{ "path": "duties/d01sastasha/flow.json" }]
          }]
        }
        """;

        var looseRequested = false;
        var handler = new StubHttpMessageHandler(req =>
        {
            var url = req.RequestUri!.AbsoluteUri;
            if (url == "https://evil.example.com/downgrade-manifest.json")
            {
                var resp = BytesResponse(Encoding.UTF8.GetBytes(manifest));
                resp.RequestMessage = new HttpRequestMessage(HttpMethod.Get, new Uri("http://insecure.example.com/downgrade-manifest.json"));
                return resp;
            }

            if (url == "https://safe.example.com/trust-repo.json")
                return BytesResponse(Encoding.UTF8.GetBytes(manifest));

            if (url == "https://cdn.example.com/redir-pkg.zip")
            {
                var resp = BytesResponse(zipBytes);
                resp.RequestMessage = new HttpRequestMessage(HttpMethod.Get, new Uri("http://insecure.example.com/redir-pkg.zip"));
                return resp;
            }

            if (url.EndsWith("/flow.json", StringComparison.Ordinal))
            {
                looseRequested = true;
                return BytesResponse(validFlowBytes);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler);
        var ct = TestContext.Current.CancellationToken;

        // 1) 清单探测遇到 HTTPS -> HTTP 降级重定向必须拒绝。
        Assert.True(service.AddSource("https://evil.example.com/downgrade-manifest.json", "Evil", out _));
        Assert.False(await service.ProbeSourceAsync("https://evil.example.com/downgrade-manifest.json", ct));
        var evilSource = service.Snapshot.Sources.Single(s => s.Url == "https://evil.example.com/downgrade-manifest.json");
        Assert.Equal(DutyFlowSourceProbeState.Failed, evilSource.State);
        Assert.Contains("redirect downgrade", evilSource.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        // 2) 包下载遇到 HTTPS -> HTTP 降级重定向必须拒绝，且不得回退至 files[]。
        Assert.True(service.AddSource("https://safe.example.com/trust-repo.json", "Safe", out _));
        Assert.True(await service.ProbeSourceAsync("https://safe.example.com/trust-repo.json", ct));
        Assert.False(await service.InstallOrUpdatePackageAsync("https://safe.example.com/trust-repo.json", "redir-pkg", ct));
        Assert.False(looseRequested);
        Assert.Empty(service.Snapshot.InstalledByPackageId);
    }

    [Fact]
    public async Task LoopbackOAuthFlowDiscoversAuthorizesPersistsRefreshesAndProtectsCrossOrigin()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-auth-e2e");
        const string sourceUrl = "https://gateway.example.com/trust-repo.json";

        var flowBytes = Encoding.UTF8.GetBytes(BuildValidFlowJson(2042, "d42ext", 2042, "External Flow"));
        var zipBytes = CreateZipBytes(("duties/d42ext/flow.json", flowBytes));
        var zipSha = DutyFlowPackageInstaller.ComputeSha256Hex(zipBytes);
        var manifestBytes = Encoding.UTF8.GetBytes($$"""
        {
          "schemaVersion": 1,
          "name": "External Flows",
          "author": "ExampleAuthor",
          "packages": [
            {
              "packageId": "ext-pack",
              "displayName": "External Pack",
              "version": "1.0.0",
              "duties": ["d42ext"],
              "downloadUrl": "https://gateway.example.com/downloads/ext-pack.zip",
              "sha256": "{{zipSha}}"
            },
            {
              "packageId": "cdn-pack",
              "displayName": "CDN Pack",
              "version": "1.0.0",
              "duties": ["d42ext"],
              "downloadUrl": "https://cdn.other-origin.example.com/cdn-pack.zip",
              "sha256": "{{zipSha}}"
            }
          ]
        }
        """);

        var auth401Json = """
        {
          "error": "auth_required",
          "message": "Repository authorization required.",
          "auth": {
            "type": "oauth_loopback",
            "provider": "ExampleOAuth",
            "authorizeUrl": "https://gateway.example.com/auth/start",
            "tokenUrl": "https://gateway.example.com/auth/token",
            "refreshUrl": "https://gateway.example.com/auth/refresh"
          }
        }
        """;

        string? capturedCodeChallenge = null;
        string? capturedRedirectUri = null;
        var activeToken = "token-v1";
        var activeRefresh = "refresh-v1";
        var refreshCalls = 0;
        var crossOriginSawAuthHeader = false;
        var sameOriginDownloadSawAuthHeader = false;

        var handler = new AsyncStubHttpMessageHandler(async (req, token) =>
        {
            var uri = req.RequestUri!;
            if (uri.Host.Equals("cdn.other-origin.example.com", StringComparison.OrdinalIgnoreCase))
            {
                if (req.Headers.Authorization is not null)
                    crossOriginSawAuthHeader = true;
                return BytesResponse(zipBytes);
            }

            if (uri.AbsolutePath == "/auth/token" && req.Method == HttpMethod.Post)
            {
                var body = await req.Content!.ReadAsStringAsync(token);
                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                Assert.Equal("authorization_code", root.GetProperty("grant_type").GetString());
                Assert.Equal("one-time-code-123", root.GetProperty("code").GetString());
                Assert.Equal(capturedRedirectUri, root.GetProperty("redirect_uri").GetString());
                var verifier = root.GetProperty("code_verifier").GetString()!;
                Assert.Equal(capturedCodeChallenge, DutyFlowRepositoryAuthProtocol.ComputePkceS256Challenge(verifier));

                var tokenResp = $$"""
                {
                  "access_token": "{{activeToken}}",
                  "token_type": "Bearer",
                  "expires_in": 3600,
                  "refresh_token": "{{activeRefresh}}",
                  "account_label": "SponsorUser#0001"
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(tokenResp, Encoding.UTF8, "application/json"),
                };
            }

            if (uri.AbsolutePath == "/auth/refresh" && req.Method == HttpMethod.Post)
            {
                refreshCalls++;
                var body = await req.Content!.ReadAsStringAsync(token);
                using var doc = JsonDocument.Parse(body);
                var incomingRefresh = doc.RootElement.GetProperty("refresh_token").GetString();
                if (incomingRefresh != activeRefresh)
                {
                    return new HttpResponseMessage(HttpStatusCode.Forbidden)
                    {
                        Content = new StringContent("""{"error":"role_expired","message":"Sponsor role expired."}""", Encoding.UTF8, "application/json"),
                    };
                }

                activeToken = "token-v2";
                activeRefresh = "refresh-v2";
                var refreshResp = $$"""
                {
                  "access_token": "{{activeToken}}",
                  "token_type": "Bearer",
                  "expires_in": 3600,
                  "refresh_token": "{{activeRefresh}}",
                  "account_label": "SponsorUser#0001"
                }
                """;
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(refreshResp, Encoding.UTF8, "application/json"),
                };
            }

            var authHeader = req.Headers.Authorization;
            if (authHeader is null
                || !string.Equals(authHeader.Scheme, "Bearer", StringComparison.Ordinal)
                || !string.Equals(authHeader.Parameter, activeToken, StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent(auth401Json, Encoding.UTF8, "application/json"),
                };
            }

            if (uri.AbsolutePath == "/trust-repo.json")
                return BytesResponse(manifestBytes);

            if (uri.AbsolutePath == "/downloads/ext-pack.zip")
            {
                sameOriginDownloadSawAuthHeader = true;
                return BytesResponse(zipBytes);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var ct = TestContext.Current.CancellationToken;
        Task? browserCallbackTask = null;

        bool FakeOpenBrowser(Uri browserUri)
        {
            var query = ParseQueryString(browserUri.Query);
            capturedRedirectUri = query["redirect_uri"];
            capturedCodeChallenge = query["code_challenge"];
            var state = query["state"];
            Assert.Equal("S256", query["code_challenge_method"]);

            browserCallbackTask = Task.Run(async () =>
            {
                using var http = new HttpClient();
                var baseLoopback = new Uri(capturedRedirectUri);
                // 先发一个无关的 /favicon.ico，验证监听循环忽略它并继续等待 /callback。
                using var favResp = await http.GetAsync(new Uri(baseLoopback, "/favicon.ico"), ct);
                Assert.Equal(HttpStatusCode.NotFound, favResp.StatusCode);

                var cbUri = $"{capturedRedirectUri}?code=one-time-code-123&state={Uri.EscapeDataString(state)}";
                using var cbResp = await http.GetAsync(cbUri, ct);
                Assert.Equal(HttpStatusCode.OK, cbResp.StatusCode);
            }, ct);
            return true;
        }

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using (var service = new DutyFlowRepositoryService(
                   config,
                   host.PluginInterface,
                   reposDir,
                   handler,
                   openBrowser: FakeOpenBrowser,
                   authTimeout: TimeSpan.FromSeconds(15)))
        {
            // 1) 未授权探查应返回 401 并发现 oauth_loopback。
            Assert.True(service.AddSource(sourceUrl, "External Flows", out _));
            Assert.False(await service.ProbeSourceAsync(sourceUrl, ct));
            var srcAfter401 = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceProbeState.Failed, srcAfter401.State);
            Assert.NotNull(srcAfter401.Auth);
            Assert.Equal(DutyFlowSourceAuthState.Required, srcAfter401.Auth!.State);
            Assert.Equal("ExampleOAuth", srcAfter401.Auth.Provider);
            Assert.NotNull(srcAfter401.Auth.Descriptor);

            // 2) 执行浏览器 PKCE 回环授权：完成后自动探查成功。
            Assert.True(await service.AuthorizeSourceAsync(sourceUrl, ct));
            Assert.NotNull(browserCallbackTask);
            await browserCallbackTask!;

            var srcAuthorized = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceProbeState.Ready, srcAuthorized.State);
            Assert.Equal(DutyFlowSourceAuthState.Authorized, srcAuthorized.Auth!.State);
            Assert.Equal("SponsorUser#0001", srcAuthorized.Auth.AccountLabel);
            Assert.True(File.Exists(Path.Combine(reposDir, ".auth.json")));

            // 3) 同源包下载携带 Bearer；跨源包下载严禁携带 Bearer。
            Assert.True(await service.InstallOrUpdatePackageAsync(sourceUrl, "ext-pack", ct));
            Assert.True(sameOriginDownloadSawAuthHeader);
            Assert.True(await service.InstallOrUpdatePackageAsync(sourceUrl, "cdn-pack", ct));
            Assert.False(crossOriginSawAuthHeader);

            // 4) 服务端轮换使旧 access_token 失效后，探查自动触发一次静默 refresh 并成功。
            activeToken = "token-rotated-server-side";
            Assert.True(await service.ProbeSourceAsync(sourceUrl, ct));
            Assert.Equal(1, refreshCalls);
            Assert.Equal("token-v2", activeToken);
        }

        // 5) 重启服务后自动从 .auth.json 恢复凭据；SignOut 清除凭据并删除文件。
        using (var restarted = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler))
        {
            var restored = restarted.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceAuthState.Authorized, restored.Auth!.State);
            Assert.Equal("SponsorUser#0001", restored.Auth.AccountLabel);
            Assert.True(await restarted.ProbeSourceAsync(sourceUrl, ct));

            // 模拟身份组过期：当前 token 失效触发 refresh，refresh 返回 403 时应清空凭据并保留服务端 403 具体错误文案。
            activeToken = "revoked-access";
            activeRefresh = "revoked-refresh";
            Assert.False(await restarted.ProbeSourceAsync(sourceUrl, ct));
            var afterRevoke = restarted.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceAuthState.Failed, afterRevoke.Auth!.State);
            Assert.Equal("Sponsor role expired.", afterRevoke.Auth.Error);
            Assert.Null(afterRevoke.Auth.AccountLabel);
            Assert.NotNull(afterRevoke.Auth.Descriptor);
            Assert.False(File.Exists(Path.Combine(reposDir, ".auth.json")));
        }
    }

    [Fact]
    public async Task RefreshForbiddenErrorPropagatesProactivelyAndDirectForbiddenRecoversOnNextSuccess()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-auth-403-recovery");
        const string sourceUrl = "https://gateway.example.com/repos/external-repo/trust-repo.json";

        var manifestBytes = Encoding.UTF8.GetBytes("""
        {
          "schemaVersion": 1,
          "name": "External Flows",
          "author": "ExampleAuthor",
          "packages": []
        }
        """);

        var authDescriptorJson = """
        {
          "type": "oauth_loopback",
          "provider": "ExampleOAuth",
          "authorizeUrl": "https://gateway.example.com/repos/external-repo/auth/start",
          "tokenUrl": "https://gateway.example.com/repos/external-repo/auth/token",
          "refreshUrl": "https://gateway.example.com/repos/external-repo/auth/refresh"
        }
        """;

        var manifestForbidden = true;
        var refreshStatus = HttpStatusCode.OK;
        var refreshMessage = "Tier expired on refresh.";
        var manifestRequestsWithStaleBearer = 0;
        var staleAccessToken = "expiring-access-token";

        var handler = new AsyncStubHttpMessageHandler(async (req, token) =>
        {
            var uri = req.RequestUri!;
            if (uri.AbsolutePath.EndsWith("/auth/refresh", StringComparison.Ordinal) && req.Method == HttpMethod.Post)
            {
                _ = await req.Content!.ReadAsStringAsync(token);
                if (refreshStatus == HttpStatusCode.Forbidden)
                {
                    var body = $$"""{"error":"tier_expired","message":"{{refreshMessage}}","auth":{{authDescriptorJson}}}""";
                    return new HttpResponseMessage(HttpStatusCode.Forbidden)
                    {
                        Content = new StringContent(body, Encoding.UTF8, "application/json"),
                    };
                }

                if (refreshStatus == HttpStatusCode.Unauthorized)
                {
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent("""{"error":"invalid_grant","message":"Refresh token expired."}""", Encoding.UTF8, "application/json"),
                    };
                }
            }

            if (uri.AbsolutePath.EndsWith("/trust-repo.json", StringComparison.Ordinal))
            {
                if (req.Headers.Authorization is null)
                {
                    var body401 = $$"""{"error":"auth_required","message":"Login required.","auth":{{authDescriptorJson}}}""";
                    return new HttpResponseMessage(HttpStatusCode.Unauthorized)
                    {
                        Content = new StringContent(body401, Encoding.UTF8, "application/json"),
                    };
                }

                if (string.Equals(req.Headers.Authorization.Parameter, staleAccessToken, StringComparison.Ordinal))
                    manifestRequestsWithStaleBearer++;

                if (manifestForbidden)
                {
                    var body403 = $$"""{"error":"tier_required","message":"Requires higher member tier.","auth":{{authDescriptorJson}}}""";
                    return new HttpResponseMessage(HttpStatusCode.Forbidden)
                    {
                        Content = new StringContent(body403, Encoding.UTF8, "application/json"),
                    };
                }

                return BytesResponse(manifestBytes);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        var ct = TestContext.Current.CancellationToken;
        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());

        // 1) 清单直接返回 403（有效令牌但身份等级暂不足）：保留凭据、切为 Failed 并展示 403 文案；
        //    恢复身份后再次点刷新成功，Auth 自动恢复 Authorized 并清空 Error。
        DutyFlowRepositoryAuthProtocol.SaveCredentials(reposDir, new Dictionary<string, DutyFlowSourceAuthCredential>(StringComparer.OrdinalIgnoreCase)
        {
            [sourceUrl] = new DutyFlowSourceAuthCredential(
                AccessToken: "valid-access-token",
                RefreshToken: "valid-refresh-token",
                ExpiresAtUtc: TimeProvider.System.GetUtcNow().AddHours(1),
                AccountLabel: "TierUser",
                Provider: "ExampleOAuth",
                AuthorizeUrl: "https://gateway.example.com/repos/external-repo/auth/start",
                TokenUrl: "https://gateway.example.com/repos/external-repo/auth/token",
                RefreshUrl: "https://gateway.example.com/repos/external-repo/auth/refresh"),
        });

        using (var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler))
        {
            Assert.True(service.AddSource(sourceUrl, "External Flows", out _));
            Assert.False(await service.ProbeSourceAsync(sourceUrl, ct));
            var after403 = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceAuthState.Failed, after403.Auth!.State);
            Assert.Equal("Requires higher member tier.", after403.Auth.Error);
            Assert.Equal("TierUser", after403.Auth.AccountLabel);
            Assert.True(File.Exists(Path.Combine(reposDir, ".auth.json")));

            // 恢复身份等级后再次刷新：应自动清除 Failed 与错误横幅并恢复 Authorized。
            manifestForbidden = false;
            Assert.True(await service.ProbeSourceAsync(sourceUrl, ct));
            var recovered = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceProbeState.Ready, recovered.State);
            Assert.Equal(DutyFlowSourceAuthState.Authorized, recovered.Auth!.State);
            Assert.Null(recovered.Auth.Error);
            Assert.Equal("TierUser", recovered.Auth.AccountLabel);
            Assert.Equal("ExampleOAuth", recovered.Auth.Provider);
            Assert.NotNull(recovered.Auth.Descriptor);
        }

        // 2) 主动续期（令牌已临近过期）遇到刷新接口返回 403：清空凭据、不发送旧 access_token、直接透传 403 错误文案。
        DutyFlowRepositoryAuthProtocol.SaveCredentials(reposDir, new Dictionary<string, DutyFlowSourceAuthCredential>(StringComparer.OrdinalIgnoreCase)
        {
            [sourceUrl] = new DutyFlowSourceAuthCredential(
                AccessToken: staleAccessToken,
                RefreshToken: "expiring-refresh-token",
                ExpiresAtUtc: TimeProvider.System.GetUtcNow().AddSeconds(5),
                AccountLabel: "TierUser",
                Provider: "ExampleOAuth",
                AuthorizeUrl: "https://gateway.example.com/repos/external-repo/auth/start",
                TokenUrl: "https://gateway.example.com/repos/external-repo/auth/token",
                RefreshUrl: "https://gateway.example.com/repos/external-repo/auth/refresh"),
        });
        refreshStatus = HttpStatusCode.Forbidden;
        manifestRequestsWithStaleBearer = 0;

        using (var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler))
        {
            Assert.False(await service.ProbeSourceAsync(sourceUrl, ct));
            Assert.Equal(0, manifestRequestsWithStaleBearer);
            var afterProactive403 = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceAuthState.Failed, afterProactive403.Auth!.State);
            Assert.Equal(refreshMessage, afterProactive403.Auth.Error);
            Assert.Null(afterProactive403.Auth.AccountLabel);
            Assert.NotNull(afterProactive403.Auth.Descriptor);
            Assert.False(File.Exists(Path.Combine(reposDir, ".auth.json")));
        }

        // 3) 主动续期遇到刷新接口返回 401：清空凭据且不得再携带旧 access_token，请求无令牌触发 401 发现并退回 Required。
        DutyFlowRepositoryAuthProtocol.SaveCredentials(reposDir, new Dictionary<string, DutyFlowSourceAuthCredential>(StringComparer.OrdinalIgnoreCase)
        {
            [sourceUrl] = new DutyFlowSourceAuthCredential(
                AccessToken: staleAccessToken,
                RefreshToken: "dead-refresh-token",
                ExpiresAtUtc: TimeProvider.System.GetUtcNow().AddSeconds(5),
                AccountLabel: "TierUser",
                Provider: "ExampleOAuth",
                AuthorizeUrl: "https://gateway.example.com/repos/external-repo/auth/start",
                TokenUrl: "https://gateway.example.com/repos/external-repo/auth/token",
                RefreshUrl: "https://gateway.example.com/repos/external-repo/auth/refresh"),
        });
        refreshStatus = HttpStatusCode.Unauthorized;
        manifestRequestsWithStaleBearer = 0;

        using (var service = new DutyFlowRepositoryService(config, host.PluginInterface, reposDir, handler))
        {
            Assert.False(await service.ProbeSourceAsync(sourceUrl, ct));
            Assert.Equal(0, manifestRequestsWithStaleBearer);
            var afterProactive401 = service.Snapshot.Sources.Single(s => s.Url == sourceUrl);
            Assert.Equal(DutyFlowSourceAuthState.Required, afterProactive401.Auth!.State);
            Assert.Null(afterProactive401.Auth.AccountLabel);
            Assert.False(File.Exists(Path.Combine(reposDir, ".auth.json")));
        }
    }

    [Fact]
    public async Task LoopbackOAuthRejectsCrossOriginDiscoveryStateMismatchAndDeniedError()
    {
        var reposDir = Path.Combine(_tempRoot, "repos-auth-errors");
        const string badOriginUrl = "https://gateway.example.com/bad-discovery.json";
        const string deniedUrl = "https://gateway.example.com/denied-repo.json";

        var crossOrigin401 = """
        {
          "error": "auth_required",
          "message": "Auth required",
          "auth": {
            "type": "oauth_loopback",
            "provider": "Evil",
            "authorizeUrl": "https://evil.example.com/auth/start",
            "tokenUrl": "https://evil.example.com/auth/token"
          }
        }
        """;

        var valid401 = """
        {
          "error": "auth_required",
          "message": "Authorization required",
          "auth": {
            "type": "oauth_loopback",
            "provider": "ExampleOAuth",
            "authorizeUrl": "https://gateway.example.com/auth/start",
            "tokenUrl": "https://gateway.example.com/auth/token"
          }
        }
        """;

        var handler = new StubHttpMessageHandler(req =>
        {
            var body = req.RequestUri!.AbsolutePath.Contains("bad-discovery", StringComparison.Ordinal)
                ? crossOrigin401
                : valid401;
            return new HttpResponseMessage(HttpStatusCode.Unauthorized)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
        });

        var ct = TestContext.Current.CancellationToken;
        var mode = "wrong_state";
        Task? cbTask = null;

        bool FakeOpenBrowser(Uri browserUri)
        {
            var query = ParseQueryString(browserUri.Query);
            var redirectUri = query["redirect_uri"];
            var state = query["state"];
            cbTask = Task.Run(async () =>
            {
                using var http = new HttpClient();
                var target = mode == "wrong_state"
                    ? $"{redirectUri}?code=abc&state=forged-state"
                    : $"{redirectUri}?error=access_denied&error_description=Member+role+required&state={Uri.EscapeDataString(state)}";
                using var _ = await http.GetAsync(target, ct);
            }, ct);
            return true;
        }

        var config = new Configuration();
        var host = new MockDalamudHost(new SimulatedCombatWorld());
        using var service = new DutyFlowRepositoryService(
            config,
            host.PluginInterface,
            reposDir,
            handler,
            openBrowser: FakeOpenBrowser,
            authTimeout: TimeSpan.FromSeconds(10));

        // 1) 跨源认证端点发现必须被忽略（descriptor 为 null，不得允许跳转至第三方主机）。
        Assert.True(service.AddSource(badOriginUrl, "Bad", out _));
        Assert.False(await service.ProbeSourceAsync(badOriginUrl, ct));
        var badSrc = service.Snapshot.Sources.Single(s => s.Url == badOriginUrl);
        Assert.Null(badSrc.Auth?.Descriptor);
        Assert.False(service.AuthorizeSource(badOriginUrl));

        // 2) 同源 401 发现成功，但回调 state 不匹配时拒绝授权。
        Assert.True(service.AddSource(deniedUrl, "Denied", out _));
        Assert.False(await service.ProbeSourceAsync(deniedUrl, ct));
        Assert.False(await service.AuthorizeSourceAsync(deniedUrl, ct));
        await cbTask!;
        var afterStateFail = service.Snapshot.Sources.Single(s => s.Url == deniedUrl);
        Assert.Equal(DutyFlowSourceAuthState.Failed, afterStateFail.Auth!.State);
        Assert.Contains("state", afterStateFail.Auth.Error ?? string.Empty, StringComparison.OrdinalIgnoreCase);

        // 3) 回调携带 error=access_denied 时应透传服务端错误说明。
        mode = "denied";
        Assert.False(await service.AuthorizeSourceAsync(deniedUrl, ct));
        await cbTask!;
        var afterDenied = service.Snapshot.Sources.Single(s => s.Url == deniedUrl);
        Assert.Equal(DutyFlowSourceAuthState.Failed, afterDenied.Auth!.State);
        Assert.Equal("Member role required", afterDenied.Auth.Error);
    }

    private static Dictionary<string, string> ParseQueryString(string query)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq < 0)
                result[Uri.UnescapeDataString(pair)] = string.Empty;
            else
                result[Uri.UnescapeDataString(pair[..eq])] = Uri.UnescapeDataString(pair[(eq + 1)..]);
        }
        return result;
    }

    private static string BuildValidFlowJson(uint territoryId, string dutyKey, uint cfcId, string displayName) =>
        $$"""
        {
          "schemaVersion": 1,
          "territoryId": {{territoryId}},
          "contentFinderConditionId": {{cfcId}},
          "dutyKey": "{{dutyKey}}",
          "displayName": "{{displayName}}",
          "minLevel": 15,
          "partySize": 4,
          "supportsTrust": true,
          "supportsDutySupport": true,
          "supportsDutyFinder": true,
          "nodes": [
            { "id": "pull_1", "kind": "PullAnchor", "position": { "x": 10.0, "y": 2.0, "z": 5.0 }, "toleranceYalms": 2.5 },
            { "id": "boss_1", "kind": "BossArena", "position": { "x": 30.0, "y": 2.0, "z": 5.0 }, "toleranceYalms": 2.5, "primaryBossDataId": 100 }
          ]
        }
        """;

    private static string BuildSafeFlowScript(string scriptKey, string marker = "safe") =>
        $$"""
        namespace AEAssist4.DutyFlow.Scripts;

        public sealed class MarkerScript_{{marker}} : IDutyFlowScript
        {
            public string ScriptKey => "{{scriptKey}}";
            public void Reset() { }
            public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx) => DutyFlowScriptResult.Complete();
        }
        """;

    private static byte[] CreateZipBytes(params (string EntryName, byte[] Content)[] entries)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (name, content) in entries)
            {
                var entry = archive.CreateEntry(name, CompressionLevel.Fastest);
                using var s = entry.Open();
                s.Write(content, 0, content.Length);
            }
        }
        return ms.ToArray();
    }

    private static byte[] CreateZipWithSymlink(string entryName, string target)
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(entryName, CompressionLevel.NoCompression);
            entry.ExternalAttributes = (0xA1FF << 16);
            using var s = entry.Open();
            var bytes = Encoding.UTF8.GetBytes(target);
            s.Write(bytes, 0, bytes.Length);
        }
        return ms.ToArray();
    }

    private static HttpResponseMessage BytesResponse(byte[] bytes) =>
        new(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(bytes),
        };

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }

    private sealed class AsyncStubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => responder(request, cancellationToken);
    }

    private sealed class StubCharacterIdentityProvider(ulong contentId) : ICharacterIdentityProvider
    {
        public ulong CurrentContentId => contentId;
        public bool IsLoggedIn => contentId != 0UL;
        public event Action<ulong, ulong>? CharacterChanged { add { } remove { } }
    }
}
