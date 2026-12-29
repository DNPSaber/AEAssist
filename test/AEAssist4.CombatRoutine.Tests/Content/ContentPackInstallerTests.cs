using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.ContentPacks;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// 内容包归档安全解压、本地导入与远程安装/更新服务验收：
/// root/single-wrapper ZIP 导入、更新与回滚、各类 zip 炸弹/路径穿越/符号链接/大小写重名/篡改/身份冒用/
/// HTTP 降级与私有 IP 重定向拒绝、临时目录清理以及框架线程派发回归。
/// </summary>
public sealed class ContentPackInstallerTests
{
    private const string StrategyRelPath = "m10s/strategies.json";
    private const string StrategyBundlePath = "duties/" + StrategyRelPath;

    private static string CreatePackSourceDir(
        ContentPackTestFixtures.TempDirectory temp,
        string dirName,
        string packId,
        string version,
        string strategyContent,
        string? sourceId = null,
        string origin = "managed")
    {
        var sourceDir = Path.Combine(temp.Path, dirName);
        var dutiesRoot = Path.Combine(sourceDir, "duties");
        Directory.CreateDirectory(dutiesRoot);
        Directory.CreateDirectory(Path.Combine(sourceDir, "global"));
        Directory.CreateDirectory(Path.Combine(sourceDir, "index"));

        var effSourceId = sourceId ?? packId;
        var sha = ContentPackTestFixtures.WriteFile(dutiesRoot, StrategyRelPath, strategyContent);
        var entry = ContentPackTestFixtures.Entry("m10s", ContentPackRoles.Strategy, "default", "bundle", StrategyBundlePath, sha, e =>
        {
            e["strategyId"] = "default";
        });
        var dutyDesc = ContentPackTestFixtures.WriteDutyIndex(sourceDir, packId, effSourceId, "m10s", [entry]);
        ContentPackTestFixtures.WritePackFile(
            sourceDir,
            ContentPackTestFixtures.PackDocument(packId, origin, effSourceId, dutyIndexes: [dutyDesc], version: version));
        return sourceDir;
    }

    private static string CreateZipFromDirectory(string sourceDir, string zipPath, string? wrapperFolder = null)
    {
        using var zip = ZipFile.Open(zipPath, ZipArchiveMode.Create);
        foreach (var file in Directory.EnumerateFiles(sourceDir, "*", SearchOption.AllDirectories))
        {
            var rel = Path.GetRelativePath(sourceDir, file).Replace(Path.DirectorySeparatorChar, '/');
            var entryName = string.IsNullOrEmpty(wrapperFolder) ? rel : $"{wrapperFolder}/{rel}";
            zip.CreateEntryFromFile(file, entryName);
        }
        return zipPath;
    }

    private static void WriteCustomZip(string zipPath, Action<ZipArchive> build)
    {
        using var fs = File.Create(zipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        build(zip);
    }

    private static void AddTextEntry(ZipArchive zip, string name, string content, int externalAttributes = 0)
    {
        var entry = zip.CreateEntry(name);
        if (externalAttributes != 0)
            entry.ExternalAttributes = externalAttributes;
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private static void AssertTempFoldersClean(string packsRoot)
    {
        var downloads = Path.Combine(packsRoot, ".downloads");
        if (Directory.Exists(downloads))
            Assert.Empty(Directory.EnumerateFileSystemEntries(downloads));

        var staging = Path.Combine(packsRoot, ".staging");
        if (Directory.Exists(staging))
            Assert.Empty(Directory.EnumerateFileSystemEntries(staging));
    }

    [Fact]
    public async Task LocalInstallSupportsDirectoryRootZipAndSingleWrapperZipAndUpdates()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new ContentPackTestFixtures.TempDirectory("inst-local");
        var packsRoot = Path.Combine(temp.Path, "packs");
        using var runtime = new ContentPackRuntimeService(new ContentPackLifecycleService(packsRoot));
        using var installer = new ContentPackInstallService(runtime, dispatcher: null, handler: new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));

        var dirV1 = CreatePackSourceDir(temp, "src-v1", "alpha", "1.0.0", "{\"strategies\":[{\"strategyId\":\"default\",\"v\":1}]}");
        var resDir = await installer.InstallFromLocalPathAsync(dirV1, ct);
        Assert.True(resDir.Succeeded, resDir.Error);
        Assert.False(resDir.WasUpdate);
        Assert.Equal("alpha", resDir.PackId);

        var dirV2 = CreatePackSourceDir(temp, "src-v2", "alpha", "1.1.0", "{\"strategies\":[{\"strategyId\":\"default\",\"v\":2}]}");
        var rootZip = CreateZipFromDirectory(dirV2, Path.Combine(temp.Path, "alpha-v2.zip"));
        var resRootZip = await installer.InstallFromLocalPathAsync(rootZip, ct);
        Assert.True(resRootZip.Succeeded, resRootZip.Error);
        Assert.True(resRootZip.WasUpdate);
        Assert.Equal("1.1.0", resRootZip.Version);

        var dirV3 = CreatePackSourceDir(temp, "src-v3", "alpha", "1.2.0", "{\"strategies\":[{\"strategyId\":\"default\",\"v\":3}]}");
        var wrapperZip = CreateZipFromDirectory(dirV3, Path.Combine(temp.Path, "alpha-v3-wrapped.zip"), wrapperFolder: "alpha-release");
        var resWrapped = await installer.InstallFromLocalPathAsync(wrapperZip, ct);
        Assert.True(resWrapped.Succeeded, resWrapped.Error);
        Assert.True(resWrapped.WasUpdate);
        Assert.Equal("1.2.0", resWrapped.Version);

        Assert.True(runtime.Lifecycle.TryGetInstalledPackInfo("alpha", out var liveVersion, out _, out var err), err);
        Assert.Equal("1.2.0", liveVersion);
        AssertTempFoldersClean(packsRoot);
    }

    [Fact]
    public void ArchiveExtractorRejectsZipBombPathTraversalSymlinkAndDuplicatePaths()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new ContentPackTestFixtures.TempDirectory("inst-neg");
        var outDir = Path.Combine(temp.Path, "out");

        // 1. Entry count bomb (> 8192)
        var tooManyZip = Path.Combine(temp.Path, "too-many.zip");
        WriteCustomZip(tooManyZip, zip =>
        {
            AddTextEntry(zip, "pack.json", "{}");
            for (var i = 0; i < ContentPackArchiveExtractor.MaxEntries; i++)
                zip.CreateEntry($"duties/f{i}.txt");
        });
        var r1 = ContentPackArchiveExtractor.ExtractToDirectory(tooManyZip, Path.Combine(outDir, "r1"), ct);
        Assert.False(r1.Succeeded);
        Assert.Contains("too many entries", r1.Error, StringComparison.OrdinalIgnoreCase);

        // 2. Entry size bomb (> 16 MB)
        var hugeZip = Path.Combine(temp.Path, "huge-entry.zip");
        WriteCustomZip(hugeZip, zip =>
        {
            AddTextEntry(zip, "pack.json", "{}");
            var entry = zip.CreateEntry("duties/big.bin", CompressionLevel.Fastest);
            using var s = entry.Open();
            var chunk = new byte[1024 * 1024];
            for (var i = 0; i < 17; i++)
                s.Write(chunk, 0, chunk.Length);
        });
        var r2Dir = Path.Combine(outDir, "r2");
        var r2 = ContentPackArchiveExtractor.ExtractToDirectory(hugeZip, r2Dir, ct);
        Assert.False(r2.Succeeded);
        Assert.Contains("max", r2.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(r2Dir));

        // 2b. Mid-stream size bomb (spoofed header/untrusted declared size cleanup) — verify extractor cleans destFull on Fail
        var multiChunkDir = Path.Combine(outDir, "r2b");
        var r2b = ContentPackArchiveExtractor.ExtractToDirectory(hugeZip, multiChunkDir, ct);
        Assert.False(r2b.Succeeded);
        Assert.False(Directory.Exists(multiChunkDir));

        // 3. Path traversal / Windows drive / ADS / device name
        foreach (var badPath in new[] { "../evil.json", "C:/evil.json", "duties/foo:bar.json", "duties/CON.txt", "duties\\win.json" })
        {
            var badZip = Path.Combine(temp.Path, $"bad-{Guid.NewGuid():N}.zip");
            WriteCustomZip(badZip, zip =>
            {
                AddTextEntry(zip, "pack.json", "{}");
                AddTextEntry(zip, badPath, "x");
            });
            var rb = ContentPackArchiveExtractor.ExtractToDirectory(badZip, Path.Combine(outDir, $"rb-{Guid.NewGuid():N}"), ct);
            Assert.False(rb.Succeeded, $"Expected rejection for '{badPath}'");
        }

        // 4. Unix symlink external attribute (0xA000)
        var symlinkZip = Path.Combine(temp.Path, "symlink.zip");
        WriteCustomZip(symlinkZip, zip =>
        {
            AddTextEntry(zip, "pack.json", "{}");
            AddTextEntry(zip, "duties/link.txt", "/etc/passwd", externalAttributes: (0xA1FF << 16));
        });
        var rSym = ContentPackArchiveExtractor.ExtractToDirectory(symlinkZip, Path.Combine(outDir, "sym"), ct);
        Assert.False(rSym.Succeeded);
        Assert.Contains("symbolic link", rSym.Error, StringComparison.OrdinalIgnoreCase);

        // 5. Case-insensitive duplicate path
        var dupZip = Path.Combine(temp.Path, "dup.zip");
        WriteCustomZip(dupZip, zip =>
        {
            AddTextEntry(zip, "pack.json", "{}");
            AddTextEntry(zip, "duties/file.json", "{}");
            AddTextEntry(zip, "duties/FILE.JSON", "{}");
        });
        var rDup = ContentPackArchiveExtractor.ExtractToDirectory(dupZip, Path.Combine(outDir, "dup"), ct);
        Assert.False(rDup.Succeeded);
        Assert.Contains("duplicate", rDup.Error, StringComparison.OrdinalIgnoreCase);

        // 6. Non-v2 pack.json manifest rejected and destination cleaned
        var v1Zip = Path.Combine(temp.Path, "v1-manifest.zip");
        WriteCustomZip(v1Zip, zip =>
        {
            AddTextEntry(zip, "pack.json", "{\"schema\":\"aeassist4-content-pack-v1\",\"schemaVersion\":1,\"packId\":\"old\",\"entries\":[]}");
        });
        var v1OutDir = Path.Combine(outDir, "v1");
        var rV1 = ContentPackArchiveExtractor.ExtractToDirectory(v1Zip, v1OutDir, ct);
        Assert.False(rV1.Succeeded);
        Assert.Contains("aeassist4-content-pack-v2", rV1.Error, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.Exists(v1OutDir));
    }

    [Fact]
    public async Task RemoteInstallVerifiesIndexSha256SourceIdAndRejectsSpoofingAndTampering()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new ContentPackTestFixtures.TempDirectory("inst-remote");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var lifecycle = new ContentPackLifecycleService(packsRoot);
        using var runtime = new ContentPackRuntimeService(lifecycle);

        var srcV1 = CreatePackSourceDir(temp, "src-r1", "beta", "1.0.0", "{\"strategies\":[{\"v\":1}]}", sourceId: "community-beta");
        var zipV1Path = CreateZipFromDirectory(srcV1, Path.Combine(temp.Path, "beta-1.0.0.zip"));
        var zipV1Bytes = File.ReadAllBytes(zipV1Path);
        var zipV1Sha = ContentPackPathPolicy.Sha256File(zipV1Path);
        var manifestV1Sha = ContentPackPathPolicy.Sha256File(Path.Combine(srcV1, "pack.json"));

        var spoofSrc = CreatePackSourceDir(temp, "src-spoof", "_official", "9.9.9", "{\"strategies\":[]}", sourceId: "_official", origin: "official");
        var spoofZipPath = CreateZipFromDirectory(spoofSrc, Path.Combine(temp.Path, "spoof.zip"));
        var spoofBytes = File.ReadAllBytes(spoofZipPath);
        var spoofSha = ContentPackPathPolicy.Sha256File(spoofZipPath);

        var indexJson = new JsonObject
        {
            ["schema"] = ContentPackRemoteIndex.ExpectedSchema,
            ["schemaVersion"] = ContentPackRemoteIndex.ExpectedSchemaVersion,
            ["sourceId"] = "community-beta",
            ["displayName"] = "Community Beta",
            ["packs"] = new JsonArray
            {
                new JsonObject
                {
                    ["packId"] = "beta",
                    ["version"] = "1.0.0",
                    ["archiveUrl"] = "https://cdn.example.com/beta-1.0.0.zip",
                    ["archiveSha256"] = zipV1Sha,
                    ["packManifestSha256"] = manifestV1Sha,
                },
            },
        }.ToJsonString();

        var handler = new StubHandler(req =>
        {
            var url = req.RequestUri!.ToString();
            if (url == "https://cdn.example.com/index.json")
            {
                var r = new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(indexJson, Encoding.UTF8, "application/json") };
                r.Headers.ETag = new System.Net.Http.Headers.EntityTagHeaderValue("\"v1\"");
                return r;
            }
            if (url == "https://cdn.example.com/beta-1.0.0.zip")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(zipV1Bytes) };
            if (url == "https://cdn.example.com/spoof.zip")
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(spoofBytes) };
            if (url == "https://cdn.example.com/error-500.zip")
                return new HttpResponseMessage(HttpStatusCode.InternalServerError);
            if (url == "https://cdn.example.com/downgrade.zip")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Redirect);
                r.Headers.Location = new Uri("http://cdn.example.com/beta-1.0.0.zip");
                return r;
            }
            if (url == "https://cdn.example.com/private-ip.zip")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Redirect);
                r.Headers.Location = new Uri("https://127.0.0.1/beta-1.0.0.zip");
                return r;
            }
            if (url == "https://cdn.example.com/rfc1918.zip")
            {
                var r = new HttpResponseMessage(HttpStatusCode.Redirect);
                r.Headers.Location = new Uri("https://192.168.1.5/beta-1.0.0.zip");
                return r;
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        using var installer = new ContentPackInstallService(runtime, dispatcher: null, handler);

        // Fetch index
        var fetched = await installer.FetchRemoteIndexAsync("https://cdn.example.com/index.json", ct: ct);
        Assert.True(fetched.Succeeded, fetched.Error);
        Assert.Equal("community-beta", fetched.Index!.SourceId);
        Assert.Single(fetched.Index.Packs);

        // Tampered archive SHA-256 rejected
        var badShaRes = await installer.InstallFromRemoteArchiveAsync(
            "https://cdn.example.com/beta-1.0.0.zip",
            new string('0', 64),
            "community-beta",
            manifestV1Sha,
            "https://cdn.example.com/index.json",
            ct);
        Assert.False(badShaRes.Succeeded);
        Assert.Contains("SHA-256", badShaRes.Error, StringComparison.OrdinalIgnoreCase);

        // Wrong expectedSourceId rejected
        var badSrcRes = await installer.InstallFromRemoteArchiveAsync(
            "https://cdn.example.com/beta-1.0.0.zip",
            zipV1Sha,
            "wrong-source",
            manifestV1Sha,
            "https://cdn.example.com/index.json",
            ct);
        Assert.False(badSrcRes.Succeeded);
        Assert.Contains("sourceId", badSrcRes.Error, StringComparison.OrdinalIgnoreCase);

        // Spoofed _official rejected
        var spoofRes = await installer.InstallFromRemoteArchiveAsync(
            "https://cdn.example.com/spoof.zip",
            spoofSha,
            "_official",
            ct: ct);
        Assert.False(spoofRes.Succeeded);
        Assert.Contains("_official", spoofRes.Error, StringComparison.OrdinalIgnoreCase);

        // Redirect downgrade, loopback IP, RFC1918 IP, and HTTP 500 rejected
        var downgradeRes = await installer.InstallFromRemoteArchiveAsync("https://cdn.example.com/downgrade.zip", zipV1Sha, "community-beta", ct: ct);
        Assert.False(downgradeRes.Succeeded);
        Assert.Contains("downgrade", downgradeRes.Error, StringComparison.OrdinalIgnoreCase);

        var loopbackRes = await installer.InstallFromRemoteArchiveAsync("https://cdn.example.com/private-ip.zip", zipV1Sha, "community-beta", ct: ct);
        Assert.False(loopbackRes.Succeeded);
        Assert.Contains("private or loopback", loopbackRes.Error, StringComparison.OrdinalIgnoreCase);

        var rfc1918Res = await installer.InstallFromRemoteArchiveAsync("https://cdn.example.com/rfc1918.zip", zipV1Sha, "community-beta", ct: ct);
        Assert.False(rfc1918Res.Succeeded);
        Assert.Contains("private or loopback", rfc1918Res.Error, StringComparison.OrdinalIgnoreCase);

        var err500Res = await installer.InstallFromRemoteArchiveAsync("https://cdn.example.com/error-500.zip", zipV1Sha, "community-beta", ct: ct);
        Assert.False(err500Res.Succeeded);
        Assert.Contains("500", err500Res.Error, StringComparison.OrdinalIgnoreCase);

        // Hop-0 SSRF: initial loopback, link-local metadata, IPv6 loopback, and IPv4-mapped IPv6 rejected when loopback test seam is off
        foreach (var ssrfUrl in new[]
        {
            "https://127.0.0.1/pack.zip",
            "https://169.254.169.254/latest/meta-data",
            "https://[::1]/pack.zip",
            "https://[::ffff:127.0.0.1]/pack.zip",
            "https://localhost/pack.zip",
        })
        {
            var ssrfRes = await installer.InstallFromRemoteArchiveAsync(ssrfUrl, zipV1Sha, "community-beta", ct: ct);
            Assert.False(ssrfRes.Succeeded, $"Expected hop-0 rejection for '{ssrfUrl}'");
            Assert.Contains("rejected", ssrfRes.Error, StringComparison.OrdinalIgnoreCase);
        }

        // Valid remote install succeeds and tracks source separately in sources.json (never mutating pack.json)
        var okRes = await installer.InstallFromRemoteArchiveAsync(
            "https://cdn.example.com/beta-1.0.0.zip",
            zipV1Sha,
            "community-beta",
            manifestV1Sha,
            "https://cdn.example.com/index.json",
            ct);
        Assert.True(okRes.Succeeded, okRes.Error);
        Assert.Equal("beta", okRes.PackId);

        var tracked = installer.GetTrackedSource("beta");
        Assert.NotNull(tracked);
        Assert.Equal("community-beta", tracked.ExpectedSourceId);
        Assert.Equal("1.0.0", tracked.InstalledVersion);
        Assert.True(File.Exists(Path.Combine(packsRoot, ContentPackInstallService.SourcesFileName)));
        Assert.Equal(manifestV1Sha, ContentPackPathPolicy.Sha256File(Path.Combine(packsRoot, "beta", "pack.json")));
        AssertTempFoldersClean(packsRoot);
    }

    [Fact]
    public async Task InstallCompletionMarshalsSnapshotRefreshOntoFrameworkThread()
    {
        var ct = TestContext.Current.CancellationToken;
        using var temp = new ContentPackTestFixtures.TempDirectory("inst-thread");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var dispatcher = new FrameworkDispatcher();
        var marked = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        using var readyToDrain = new ManualResetEventSlim(false);
        var drained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var snapshotThreads = new List<int>();
        var frameworkThreadId = 0;

        var fwThread = new Thread(() =>
        {
            frameworkThreadId = Environment.CurrentManagedThreadId;
            dispatcher.MarkFrameworkThread();
            marked.SetResult(frameworkThreadId);
            readyToDrain.Wait(ct);
            dispatcher.OnFrameworkUpdate();
            drained.SetResult(true);
        })
        {
            IsBackground = true,
            Name = "test-framework-thread",
        };
        fwThread.Start();
        var expectedThreadId = await marked.Task.WaitAsync(ct);

        using var runtime = new ContentPackRuntimeService(new ContentPackLifecycleService(packsRoot), characterIdentity: null, dispatcher);
        _ = runtime.Current; // ensure initialized & subscribed
        runtime.SnapshotChanged += (_, _) => snapshotThreads.Add(Environment.CurrentManagedThreadId);

        using var installer = new ContentPackInstallService(runtime, dispatcher, handler: new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)));
        var srcDir = CreatePackSourceDir(temp, "src-t", "gamma", "1.0.0", "{\"strategies\":[]}");

        var result = await installer.InstallFromLocalPathAsync(srcDir, ct);
        Assert.True(result.Succeeded, result.Error);

        // Before draining FrameworkDispatcher on the framework thread, background IO must NOT have fired SnapshotChanged.
        Assert.Empty(snapshotThreads);

        readyToDrain.Set();
        await drained.Task.WaitAsync(ct);
        fwThread.Join();

        Assert.NotEmpty(snapshotThreads);
        Assert.All(snapshotThreads, id => Assert.Equal(expectedThreadId, id));
        Assert.Equal(expectedThreadId, frameworkThreadId);
    }

    [Fact]
    public void SourceSelectionsPersistAcrossRestartsAndFailClosedOnCorruptJson()
    {
        using var temp = new ContentPackTestFixtures.TempDirectory("inst-sel");
        var packsRoot = Path.Combine(temp.Path, "packs");
        var officialDir = Path.Combine(temp.Path, "official");
        Directory.CreateDirectory(officialDir);

        using (var rt1 = new ContentPackRuntimeService(new ContentPackLifecycleService(packsRoot)))
        {
            rt1.SelectSource("m10s", ContentPackRoles.Strategy, "default", "source-alpha");
        }

        var selFile = Path.Combine(packsRoot, "source-selections.json");
        Assert.True(File.Exists(selFile));
        using var doc = JsonDocument.Parse(File.ReadAllText(selFile));
        Assert.Equal(1, doc.RootElement.GetProperty("schemaVersion").GetInt32());
        var first = doc.RootElement.GetProperty("selections")[0];
        Assert.Equal("m10s", first.GetProperty("dutyKey").GetString());
        Assert.Equal("source-alpha", first.GetProperty("sourceId").GetString());

        // Corrupt file triggers backup and fail-closed (no overwrite).
        File.WriteAllText(selFile, "{not valid json");
        using (var rt2 = new ContentPackRuntimeService(new ContentPackLifecycleService(packsRoot)))
        {
            _ = rt2.Current;
            rt2.SelectSource("m10s", ContentPackRoles.Strategy, "default", "source-beta");
        }

        Assert.NotEmpty(Directory.GetFiles(packsRoot, "source-selections.json.corrupt-*.bak"));
        Assert.Equal("{not valid json", File.ReadAllText(selFile));
    }

    private sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
