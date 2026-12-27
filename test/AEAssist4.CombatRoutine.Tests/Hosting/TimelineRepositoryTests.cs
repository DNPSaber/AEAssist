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
    public void PruneOnlyCleansExpiredInstallerFoldersWithRecoverableContents()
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

        var kept = new[]
        {
            MakeOld(".git"),
            MakeOld(".vscode"),
            MakeOld(".staging-copy"),
            MakeOld(".my.repo.bak.manual"),
            MakeOld(".my.repo.bak.123456"),
            MakeOld($".my.repo.bak.20231201-101010.1234567-{Guid.NewGuid():N}-notes"),
            MakeOld($".my.repo.bak.20231301-101010.1234567-{Guid.NewGuid():N}"),
            MakeOld(".my.repo.bak.20231201-101010.1234567-abcdef"),
            MakeOld($".orphan.bak.{Guid.NewGuid():N}"),
            MakeOld($".incomplete.bak.{Guid.NewGuid():N}"),
            Directory.CreateDirectory(Path.Combine(root, $".my.repo.bak.{Guid.NewGuid():N}")).FullName
        };
        Directory.CreateDirectory(Path.Combine(root, "incomplete"));
        var active = Directory.CreateDirectory(Path.Combine(root, "my.repo"));
        File.WriteAllBytes(Path.Combine(active.FullName, TimelineRepositoryLayout.ManifestFileName), Manifest("my.repo", "2.0.0"));
        var staging = MakeOld(".staging");
        var previous = MakeOld($".my.repo.bak.{Guid.NewGuid():N}");

        TimelineRepositoryInstaller.PruneStaleFolders(root);

        Assert.All(kept, directory => Assert.True(Directory.Exists(directory), directory));
        Assert.False(Directory.Exists(staging));
        Assert.False(Directory.Exists(previous));
    }

    [Fact]
    public void EmptyStagedTimelineCannotDisplaceTheInstalledRepository()
    {
        using var temp = new TemporaryDirectory();
        CommitTestVersion(temp.Path, "demo", "1.0.0");
        var stage = Directory.CreateDirectory(Path.Combine(temp.Path, ".staging", "demo"));
        File.WriteAllBytes(Path.Combine(stage.FullName, TimelineRepositoryLayout.ManifestFileName), []);
        Assert.Throws<InvalidDataException>(() => TimelineRepositoryInstaller.CommitStagedFolder(temp.Path, "demo", stage.FullName));
        Assert.Equal(Manifest("demo", "1.0.0"), File.ReadAllBytes(Path.Combine(temp.Path, "demo", TimelineRepositoryLayout.ManifestFileName)));
    }

    [Fact]
    public void BackupFailureKeepsPreviousVersionUntilArchivingCanSucceed()
    {
        using var temp = new TemporaryDirectory();
        var root = temp.Path;
        CommitTestVersion(root, "demo", "1.0.0");
        var backups = Path.Combine(root, TimelineRepositoryInstaller.BackupsFolderName);
        File.WriteAllText(backups, "occupied");
        CommitTestVersion(root, "demo", "2.0.0");

        var previous = Assert.Single(Directory.GetDirectories(root, ".demo.bak.*"));
        Directory.SetLastWriteTimeUtc(previous, DateTime.UtcNow.AddHours(-3));
        var cutoff = DateTime.UtcNow.AddHours(1);
        TimelineRepositoryInstaller.PruneStaleFoldersBefore(root, cutoff);
        Assert.Equal(Manifest("demo", "1.0.0"), File.ReadAllBytes(Path.Combine(previous, TimelineRepositoryLayout.ManifestFileName)));
        Assert.Equal(Manifest("demo", "2.0.0"), File.ReadAllBytes(Path.Combine(root, "demo", TimelineRepositoryLayout.ManifestFileName)));

        File.Move(backups, Path.Combine(root, "occupied"));
        TimelineRepositoryInstaller.PruneStaleFolders(root);
        Assert.True(Directory.Exists(previous));
        TimelineRepositoryInstaller.PruneStaleFoldersBefore(root, cutoff);
        var archived = Assert.Single(Directory.GetDirectories(backups));
        Assert.Equal(Manifest("demo", "1.0.0"), File.ReadAllBytes(Path.Combine(archived, TimelineRepositoryLayout.ManifestFileName)));
        Assert.False(Directory.Exists(previous));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(4)]
    public void DelayedArchiveRotatesByReplacementTimeBetweenEarlierAndLaterUpdates(int lastBlockedUpdate)
    {
        using var temp = new TemporaryDirectory();
        var root = temp.Path;
        var backups = Path.Combine(root, TimelineRepositoryInstaller.BackupsFolderName);
        var saved = Path.Combine(root, "saved");
        CommitTestVersion(root, "demo", "1.0.0");
        CommitTestVersion(root, "demo", "2.0.0");
        Directory.SetLastWriteTimeUtc(Path.Combine(root, "demo"), DateTime.UtcNow.AddDays(-2));

        Directory.Move(backups, saved);
        File.WriteAllText(backups, "occupied");
        for (var i = 3; i <= lastBlockedUpdate; i++)
            CommitTestVersion(root, "demo", $"{i}.0.0");
        var pending = Directory.GetDirectories(root, ".demo.bak.*");
        Assert.Equal(lastBlockedUpdate - 2, pending.Length);
        foreach (var path in pending)
            Directory.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-3));
        File.Move(backups, Path.Combine(root, "occupied"));
        Directory.Move(saved, backups);

        for (var i = lastBlockedUpdate + 1; i <= 5; i++)
            CommitTestVersion(root, "demo", $"{i}.0.0");
        TimelineRepositoryInstaller.PruneStaleFoldersBefore(root, DateTime.UtcNow.AddHours(1));
        Assert.Empty(Directory.GetDirectories(root, ".demo.bak.*"));
        AssertVersions("2.0.0", "3.0.0", "4.0.0");

        CommitTestVersion(root, "demo", "6.0.0");
        AssertVersions("3.0.0", "4.0.0", "5.0.0");

        void AssertVersions(params string[] versions)
        {
            var actual = Directory.GetDirectories(backups)
                .Select(path => File.ReadAllText(Path.Combine(path, TimelineRepositoryLayout.ManifestFileName)));
            Assert.Equal(versions.Select(v => Encoding.UTF8.GetString(Manifest("demo", v))).Order(), actual.Order());
        }
    }

    [Fact]
    public void DelayedArchiveCannotEvictANewerBackup()
    {
        using var temp = new TemporaryDirectory();
        var backups = Path.Combine(temp.Path, TimelineRepositoryInstaller.BackupsFolderName);
        CommitTestVersion(temp.Path, "demo", "1.0.0");
        File.WriteAllText(backups, "occupied");
        CommitTestVersion(temp.Path, "demo", "2.0.0");
        var pending = Assert.Single(Directory.GetDirectories(temp.Path, ".demo.bak.*"));
        Directory.SetLastWriteTimeUtc(pending, DateTime.UtcNow.AddHours(-3));
        File.Move(backups, Path.Combine(temp.Path, "occupied"));
        for (var i = 3; i <= 5; i++)
            CommitTestVersion(temp.Path, "demo", $"{i}.0.0");

        var saved = Path.Combine(temp.Path, "saved");
        Directory.Move(backups, saved);
        File.Move(Path.Combine(temp.Path, "occupied"), backups);
        var cutoff = DateTime.UtcNow.AddHours(1);
        TimelineRepositoryInstaller.PruneStaleFoldersBefore(temp.Path, cutoff);
        Assert.True(Directory.Exists(pending));
        File.Move(backups, Path.Combine(temp.Path, "occupied"));
        Directory.Move(saved, backups);

        TimelineRepositoryInstaller.PruneStaleFoldersBefore(temp.Path, cutoff);
        Assert.False(Directory.Exists(pending));
        var versions = Directory.GetDirectories(backups)
            .Select(path => File.ReadAllText(Path.Combine(path, TimelineRepositoryLayout.ManifestFileName)));
        var expected = new[] { "2.0.0", "3.0.0", "4.0.0" }.Select(v => Encoding.UTF8.GetString(Manifest("demo", v)));
        Assert.Equal(expected.Order(), versions.Order());
        Assert.Equal(Manifest("demo", "5.0.0"), File.ReadAllBytes(Path.Combine(temp.Path, "demo", TimelineRepositoryLayout.ManifestFileName)));
    }

    [Fact]
    public void RotationKeepsLatestVersionsPerRepositoryAndRecognizesLegacyTimestamps()
    {
        using var temp = new TemporaryDirectory();
        var root = temp.Path;
        var backups = Path.Combine(root, TimelineRepositoryInstaller.BackupsFolderName);
        var legacy = Directory.CreateDirectory(Path.Combine(backups, "my-20231201-101010-abcdef")).FullName;
        var unrelated = new[]
        {
            "my-20231301-101010-abcdef",
            "my-20231201-101010-manual",
            "my-20231201-101010-ab",
            "my-notes"
        };
        foreach (var name in unrelated)
            Directory.CreateDirectory(Path.Combine(backups, name));

        foreach (var id in new[] { "my-repo", "my" })
        {
            for (var i = 1; i <= 8; i++)
                CommitTestVersion(root, id, $"{i}.0.0");
        }

        Assert.False(Directory.Exists(legacy));
        Assert.All(unrelated, name => Assert.True(Directory.Exists(Path.Combine(backups, name)), name));
        var versions = Directory.GetDirectories(backups)
            .Where(path => !unrelated.Contains(Path.GetFileName(path)))
            .Select(path => File.ReadAllText(Path.Combine(path, TimelineRepositoryLayout.ManifestFileName)))
            .Order()
            .ToArray();
        var expected = from id in new[] { "my-repo", "my" }
                       from version in new[] { "5.0.0", "6.0.0", "7.0.0" }
                       select Encoding.UTF8.GetString(Manifest(id, version));
        Assert.Equal(expected.Order(), versions);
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
