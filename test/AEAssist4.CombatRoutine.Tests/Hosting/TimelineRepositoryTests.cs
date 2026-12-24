using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Repository;
using AEAssist4.Config;
using Dalamud.Plugin;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 外部时间轴仓库：地址解析、清单探测、版本比对、整仓归档安装/回滚、Zip Slip 与官方仓库名拦截回归测试。
/// </summary>
public sealed class TimelineRepositoryTests
{
    [Fact]
    public void GitHubUrlProducesMainAndMasterManifestCandidates()
    {
        Assert.True(TimelineRepositoryUrlResolver.TryParse("https://github.com/example/timelines", out var location, out var error), error);
        var candidates = TimelineRepositoryUrlResolver.BuildManifestCandidates(location!);

        Assert.Collection(
            candidates,
            first => Assert.Equal("https://raw.githubusercontent.com/example/timelines/main/timeline-repo.json", first.Uri.AbsoluteUri),
            second => Assert.Equal("https://cdn.jsdelivr.net/gh/example/timelines@main/timeline-repo.json", second.Uri.AbsoluteUri),
            third => Assert.Equal("https://raw.githubusercontent.com/example/timelines/master/timeline-repo.json", third.Uri.AbsoluteUri),
            fourth => Assert.Equal("https://cdn.jsdelivr.net/gh/example/timelines@master/timeline-repo.json", fourth.Uri.AbsoluteUri));
    }

    [Fact]
    public void ExplicitBranchIsUsedForManifestAndArchive()
    {
        Assert.True(TimelineRepositoryUrlResolver.TryParse("https://github.com/example/timelines/tree/dev", out var location, out var error), error);

        var manifests = TimelineRepositoryUrlResolver.BuildManifestCandidates(location!);
        Assert.Equal(2, manifests.Count);
        Assert.All(manifests, candidate => Assert.Equal("dev", candidate.Branch));

        var archives = TimelineRepositoryUrlResolver.BuildArchiveCandidates(location!, "release");
        Assert.Equal("https://codeload.github.com/example/timelines/zip/refs/heads/release", archives[0].Uri.AbsoluteUri);
        Assert.Equal("release", archives[0].Branch);
        Assert.Contains(archives, candidate => candidate.Uri.AbsoluteUri.EndsWith("/zip/refs/heads/dev", StringComparison.Ordinal));
    }

    [Fact]
    public void DirectManifestUrlHasNoArchiveCandidates()
    {
        Assert.True(TimelineRepositoryUrlResolver.TryParse("https://example.com/timeline-repo.json", out var location, out _), "direct manifest url should parse");

        var manifests = TimelineRepositoryUrlResolver.BuildManifestCandidates(location!);
        Assert.Single(manifests);
        Assert.Null(manifests[0].Branch);
        Assert.Empty(TimelineRepositoryUrlResolver.BuildArchiveCandidates(location!, null));
    }

    [Fact]
    public void PlainHttpUrlIsRejected()
    {
        Assert.False(TimelineRepositoryUrlResolver.TryParse("http://github.com/example/timelines", out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void StagesArchiveWithSingleRootFolder()
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(
            ("MyTimelines-main/timeline-repo.json", Manifest("my-timelines", "1.2.0")),
            ("archive-info-file-outside.txt", Encoding.UTF8.GetBytes("not part of the repository")),
            ("MyTimelines-main/encounters/arcadion/m9s.encounter.json", Encoding.UTF8.GetBytes("{\"schemaVersion\":4}")),
            ("MyTimelines-main/jobs/arcadion/warrior/m9s.job.json", Encoding.UTF8.GetBytes("{}")));

        using var stream = new MemoryStream(zip);
        Assert.True(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out var staged, out var manifest, out var error), error);

        Assert.NotNull(staged);
        Assert.Equal("my-timelines", manifest!.Id);
        Assert.Equal("1.2.0", manifest.Version);
        Assert.True(File.Exists(Path.Combine(staged!, "encounters", "arcadion", "m9s.encounter.json")));
        Assert.False(Directory.Exists(Path.Combine(staged!, "MyTimelines-main")));
        Assert.Equal("timeline-repo.json", Path.GetFileName(Assert.Single(Directory.EnumerateFiles(staged!))));
        Directory.Delete(staged!, recursive: true);
    }

    [Fact]
    public void RejectsManifestIdMismatch()
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(
            ("timeline-repo.json", Manifest("other-repo", "1.0.0")),
            ("encounters/a.json", Encoding.UTF8.GetBytes("{}")));

        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out var staged, out _, out var error));

        Assert.Null(staged);
        Assert.Contains("does not match", error, StringComparison.OrdinalIgnoreCase);
        Assert.False(Directory.EnumerateDirectories(Path.Combine(temp.Path, ".staging")).Any());
    }

    [Fact]
    public void RejectsBaselineManifestFromThirdParty()
    {
        using var temp = new TemporaryDirectory();
        var manifest = Encoding.UTF8.GetBytes("""
            {"schema":"aeassist4-timeline-repo-v1","id":"_baseline","displayName":"Fake","official":true,"version":"1.0.0"}
            """);
        // 官方清单本身合法（供官方仓库读取），但第三方安装路径必须拒绝 `_baseline`。
        Assert.True(TimelineRepositoryLayout.TryParseManifest(manifest, out var parsed, out var parseError), parseError);
        Assert.True(parsed!.Official);

        var zip = BuildZip(("timeline-repo.json", manifest), ("encounters/a.json", Encoding.UTF8.GetBytes("{}")));
        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(stream, temp.Path, "_baseline", out _, out _, out var stageError));
        Assert.Contains("reserved", stageError, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsZipSlipEntry()
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(
            ("timeline-repo.json", Manifest("my-timelines", "1.0.0")),
            ("encounters/../../../evil.txt", Encoding.UTF8.GetBytes("nope")));

        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out _, out _, out var error));

        Assert.Contains("unsafe entry path", error, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("/encounters/rooted.json")]
    [InlineData("encounters/ads:stream.json")]
    [InlineData("encounters/bad\u0007name.json")]
    public void RejectsUnsafeArchiveEntryNames(string entryName)
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(
            ("timeline-repo.json", Manifest("my-timelines", "1.0.0")),
            (entryName, Encoding.UTF8.GetBytes("{}")));

        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out _, out _, out var error));
        Assert.False(string.IsNullOrWhiteSpace(error));
    }

    [Fact]
    public void RejectsOversizedDeclaredEntryLengthInTimelineArchive()
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(
            ("timeline-repo.json", Manifest("my-timelines", "1.0.0")),
            ("encounters/big.json", Encoding.UTF8.GetBytes("{}")));

        // 篡改 big.json 的未压缩大小字段至 600MB（高于仓库单文件上限）。
        const uint spoofedSize = 600u * 1024u * 1024u;
        var lastLocal = -1;
        var lastCentral = -1;
        for (var i = 0; i <= zip.Length - 28; i++)
        {
            if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x03 && zip[i + 3] == 0x04)
                lastLocal = i;
            else if (zip[i] == 0x50 && zip[i + 1] == 0x4B && zip[i + 2] == 0x01 && zip[i + 3] == 0x02)
                lastCentral = i;
        }
        Assert.True(lastLocal >= 0 && lastCentral >= 0);
        BitConverter.TryWriteBytes(zip.AsSpan(lastLocal + 22, 4), spoofedSize);
        BitConverter.TryWriteBytes(zip.AsSpan(lastCentral + 24, 4), spoofedSize);

        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out _, out _, out var error));
        Assert.Contains("limit", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void RejectsArchiveWithoutEncountersOrJobs()
    {
        using var temp = new TemporaryDirectory();
        var zip = BuildZip(("timeline-repo.json", Manifest("my-timelines", "1.0.0")));

        using var stream = new MemoryStream(zip);
        Assert.False(TimelineRepositoryInstaller.TryStageArchive(
            stream, temp.Path, "my-timelines", out _, out _, out var error));

        Assert.Contains("neither encounters", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CommitReplacesExistingFolderAndKeepsBackupOutOfScan()
    {
        using var temp = new TemporaryDirectory();
        var timelineRoot = Path.Combine(temp.Path, "Timelines");
        Directory.CreateDirectory(Path.Combine(timelineRoot, "my-timelines"));
        File.WriteAllText(Path.Combine(timelineRoot, "my-timelines", "old.txt"), "old");

        var staged = Path.Combine(temp.Path, "staged");
        Directory.CreateDirectory(Path.Combine(staged, "encounters"));
        File.WriteAllText(Path.Combine(staged, "timeline-repo.json"), Encoding.UTF8.GetString(Manifest("my-timelines", "2.0.0")));
        File.WriteAllText(Path.Combine(staged, "encounters", "a.json"), "{}");

        TimelineRepositoryInstaller.CommitStagedFolder(timelineRoot, "my-timelines", staged);

        Assert.False(File.Exists(Path.Combine(timelineRoot, "my-timelines", "old.txt")));
        Assert.True(File.Exists(Path.Combine(timelineRoot, "my-timelines", "encounters", "a.json")));
        Assert.DoesNotContain(Directory.EnumerateDirectories(timelineRoot),
            directory => Path.GetFileName(directory).StartsWith(".my-timelines.bak", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("2.0.0", "1.0.0", true)]
    [InlineData("1.0.0", "1.0.0", false)]
    [InlineData("1.0.0", "2.0.0", false)]
    [InlineData("1.0.10", "1.0.9", true)]
    [InlineData(null, "1.0.0", false)]
    [InlineData("1.0.0", null, true)]
    [InlineData("2024-05-01", "2024-04-01", true)]
    public void VersionComparisonFollowsSemverWhenPossible(string? remote, string? local, bool expected)
        => Assert.Equal(expected, TimelineRepositoryService.IsNewerVersion(remote, local));

    [Fact]
    public async Task ProbeMarksUpdateAvailableForNewerRemoteVersion()
    {
        using var temp = new TemporaryDirectory();
        var timelinesRoot = Path.Combine(temp.Path, "Timelines");
        var installed = Path.Combine(timelinesRoot, "my-timelines");
        Directory.CreateDirectory(Path.Combine(installed, "encounters"));
        File.WriteAllText(Path.Combine(installed, "timeline-repo.json"), Encoding.UTF8.GetString(Manifest("my-timelines", "1.0.0")));

        var config = new Configuration();
        config.CombatRoutine.TimelineRepositorySources.Add(new TimelineRepositorySourceEntry
        {
            Url = "https://github.com/example/timelines",
            Label = "Example",
        });

        using var service = new TimelineRepositoryService(config, NullPluginInterface(), timelinesRoot,
            new StubHttpMessageHandler(request => request.RequestUri!.AbsolutePath.EndsWith("timeline-repo.json", StringComparison.Ordinal)
                ? StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Manifest("my-timelines", "2.0.0"))
                : StubHttpMessageHandler.Empty(HttpStatusCode.NotFound)));

        Assert.True(await service.ProbeSourceAsync("https://github.com/example/timelines", TestContext.Current.CancellationToken));

        var state = Assert.Single(service.Snapshot.Sources);
        Assert.Equal(TimelineRepositoryState.UpdateAvailable, state.State);
        Assert.Equal("my-timelines", state.RepositoryId);
        Assert.Equal("2.0.0", state.RemoteVersion);
        Assert.Equal("1.0.0", state.LocalVersion);
        Assert.True(state.HasUpdate);
    }

    [Fact]
    public async Task ProbeRejectsRepositoryIdCollisionBetweenSources()
    {
        using var temp = new TemporaryDirectory();
        var config = new Configuration();
        config.CombatRoutine.TimelineRepositorySources.Add(new TimelineRepositorySourceEntry { Url = "https://github.com/a/timelines" });
        config.CombatRoutine.TimelineRepositorySources.Add(new TimelineRepositorySourceEntry { Url = "https://github.com/b/timelines" });

        using var service = new TimelineRepositoryService(config, NullPluginInterface(), Path.Combine(temp.Path, "Timelines"),
            new StubHttpMessageHandler(_ => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Manifest("same-id", "1.0.0"))));

        Assert.True(await service.ProbeSourceAsync("https://github.com/a/timelines", TestContext.Current.CancellationToken));
        Assert.False(await service.ProbeSourceAsync("https://github.com/b/timelines", TestContext.Current.CancellationToken));

        var states = service.Snapshot.Sources;
        Assert.Equal(TimelineRepositoryState.Ready, states[0].State);
        Assert.Equal(TimelineRepositoryState.Failed, states[1].State);
        Assert.Contains("already used", states[1].Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task InstallDownloadsArchiveAndUninstallRemovesIt()
    {
        using var temp = new TemporaryDirectory();
        var timelinesRoot = Path.Combine(temp.Path, "Timelines");
        var zip = BuildZip(
            ("timelines-main/timeline-repo.json", Manifest("my-timelines", "1.0.0")),
            ("timelines-main/encounters/arcadion/m9s.encounter.json", Encoding.UTF8.GetBytes("{}")));

        var manifest = Manifest("my-timelines", "1.0.0");
        using var service = new TimelineRepositoryService(
            new Configuration(), NullPluginInterface(), timelinesRoot,
            new StubHttpMessageHandler(request =>
            {
                var url = request.RequestUri!;
                if (url.Host == "raw.githubusercontent.com")
                    return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, manifest);
                if (url.Host == "codeload.github.com")
                    return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zip);
                return StubHttpMessageHandler.Empty(HttpStatusCode.NotFound);
            }));

        var config = service.Snapshot;
        Assert.Empty(config.Sources);

        Assert.True(service.AddSource("https://github.com/example/timelines", "Example", out var addError), addError);
        // AddSource 已启动探测，等待它读完清单，避免第二次探测与卸载并发访问文件。
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        while (Assert.Single(service.Snapshot.Sources).State is TimelineRepositoryState.Idle or TimelineRepositoryState.Probing)
            await Task.Delay(10, timeout.Token);
        Assert.Equal(TimelineRepositoryState.Ready, Assert.Single(service.Snapshot.Sources).State);
        Assert.True(await service.InstallSourceAsync("https://github.com/example/timelines", TestContext.Current.CancellationToken));

        Assert.True(File.Exists(Path.Combine(timelinesRoot, "my-timelines", "encounters", "arcadion", "m9s.encounter.json")));
        Assert.Equal(TimelineRepositoryState.Installed, Assert.Single(service.Snapshot.Sources).State);

        Assert.True(service.Uninstall("my-timelines"));
        Assert.False(Directory.Exists(Path.Combine(timelinesRoot, "my-timelines")));
        Assert.Equal(TimelineRepositoryState.Ready, Assert.Single(service.Snapshot.Sources).State);

        Assert.False(service.Uninstall("_baseline"));
    }

    [Fact]
    public async Task DirectManifestSourceCannotBeInstalled()
    {
        using var temp = new TemporaryDirectory();
        var config = new Configuration();
        config.CombatRoutine.TimelineRepositorySources.Add(new TimelineRepositorySourceEntry { Url = "https://example.com/timeline-repo.json" });

        using var service = new TimelineRepositoryService(config, NullPluginInterface(), Path.Combine(temp.Path, "Timelines"),
            new StubHttpMessageHandler(_ => StubHttpMessageHandler.Bytes(HttpStatusCode.OK, Manifest("my-timelines", "1.0.0"))));

        Assert.True(await service.ProbeSourceAsync("https://example.com/timeline-repo.json", TestContext.Current.CancellationToken));
        Assert.False(await service.InstallSourceAsync("https://example.com/timeline-repo.json", TestContext.Current.CancellationToken));

        var state = Assert.Single(service.Snapshot.Sources);
        Assert.Equal(TimelineRepositoryState.Failed, state.State);
        Assert.Contains("cannot be installed", state.Error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void CommitStagedFolderArchivesAndRotatesBackupsPreservedByPruneStaleFolders()
    {
        using var temp = new TemporaryDirectory();
        var timelinesRoot = Path.Combine(temp.Path, "Timelines");
        Directory.CreateDirectory(timelinesRoot);

        // First commit (v1) has no prior directory to back up.
        CommitTestVersion(timelinesRoot, "my-repo", "1.0.0");
        var backupsRoot = Path.Combine(timelinesRoot, TimelineRepositoryInstaller.BackupsFolderName);
        Assert.False(Directory.Exists(backupsRoot));

        // 4 more updates produce 4 backups, rotated down to MaxBackupsPerRepository (3).
        for (var i = 2; i <= 5; i++)
        {
            Thread.Sleep(20);
            CommitTestVersion(timelinesRoot, "my-repo", $"{i}.0.0");
        }

        var backups = Directory.GetDirectories(backupsRoot, "my-repo-*");
        Assert.Equal(TimelineRepositoryInstaller.MaxBackupsPerRepository, backups.Length);

        // Even when .backups is old, PruneStaleFolders must keep it while pruning .staging.
        var stagingOld = Path.Combine(timelinesRoot, TimelineRepositoryInstaller.StagingFolderName);
        Directory.CreateDirectory(stagingOld);
        var oldUtc = DateTime.UtcNow.AddHours(-3);
        Directory.SetLastWriteTimeUtc(stagingOld, oldUtc);
        Directory.SetLastWriteTimeUtc(backupsRoot, oldUtc);

        TimelineRepositoryInstaller.PruneStaleFolders(timelinesRoot, maxAgeMinutes: 60);
        Assert.False(Directory.Exists(stagingOld));
        Assert.True(Directory.Exists(backupsRoot));
        Assert.Equal(TimelineRepositoryInstaller.MaxBackupsPerRepository, Directory.GetDirectories(backupsRoot, "my-repo-*").Length);
    }

    [Fact]
    public async Task InstallAndUninstallTriggerRepositoriesChangedNotification()
    {
        using var temp = new TemporaryDirectory();
        var timelinesRoot = Path.Combine(temp.Path, "Timelines");
        var manifest = Manifest("my-timelines", "1.0.0");
        var zip = BuildZip(
            ("my-timelines-main/timeline-repo.json", manifest),
            ("my-timelines-main/encounters/arcadion/m9s.encounter.json", Encoding.UTF8.GetBytes("{}")));

        var config = new Configuration();
        config.CombatRoutine.TimelineRepositorySources.Add(new TimelineRepositorySourceEntry
        {
            Url = "https://github.com/example/timelines",
            Label = "Example",
        });

        var notifications = 0;
        using var service = new TimelineRepositoryService(
            config,
            NullPluginInterface(),
            timelinesRoot,
            bundledTimelinesRoot: null,
            handler: new StubHttpMessageHandler(request =>
            {
                var url = request.RequestUri!;
                if (url.Host == "raw.githubusercontent.com")
                    return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, manifest);
                if (url.Host == "codeload.github.com")
                    return StubHttpMessageHandler.Bytes(HttpStatusCode.OK, zip);
                return StubHttpMessageHandler.Empty(HttpStatusCode.NotFound);
            }),
            timelineCoordinator: null,
            dispatcher: null,
            aura: null,
            onRepositoriesChanged: () => notifications++);

        Assert.True(await service.InstallSourceAsync("https://github.com/example/timelines", TestContext.Current.CancellationToken));
        Assert.Equal(1, notifications);

        Assert.True(service.Uninstall("my-timelines"));
        Assert.Equal(2, notifications);
    }

    private static void CommitTestVersion(string timelinesRoot, string repoId, string version)
    {
        var staged = Path.Combine(timelinesRoot, TimelineRepositoryInstaller.StagingFolderName, $"{repoId}-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staged);
        File.WriteAllBytes(Path.Combine(staged, TimelineRepositoryLayout.ManifestFileName), Manifest(repoId, version));
        TimelineRepositoryInstaller.CommitStagedFolder(timelinesRoot, repoId, staged);
    }

    private static byte[] Manifest(string id, string version) => Encoding.UTF8.GetBytes($$"""
        {"schema":"aeassist4-timeline-repo-v1","id":"{{id}}","displayName":"Example","official":false,"version":"{{version}}","updatedAt":"2024-05-01"}
        """);

    private static byte[] BuildZip(params (string Path, byte[] Content)[] entries)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, content) in entries)
            {
                var entry = archive.CreateEntry(path);
                using var target = entry.Open();
                target.Write(content, 0, content.Length);
            }
        }

        return stream.ToArray();
    }

    private static IDalamudPluginInterface NullPluginInterface()
        => DispatchProxyStub.Create<IDalamudPluginInterface>((method, _) => method.Name switch
        {
            "SavePluginConfig" => null,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));

        public static HttpResponseMessage Bytes(HttpStatusCode code, byte[] bytes)
            => new(code) { Content = new ByteArrayContent(bytes) };

        public static HttpResponseMessage Empty(HttpStatusCode code) => new(code);
    }
}
