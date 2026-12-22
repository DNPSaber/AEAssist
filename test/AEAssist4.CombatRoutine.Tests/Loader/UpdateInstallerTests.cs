using System.Net;
using System.Security.Cryptography;
using System.Text;
using AEAssist4.Loader.Updater;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Loader;

// 文件应用器：下载校验、原子替换、待恢复日志、回滚与旧受管文件清理。
public sealed class UpdateInstallerTests
{
    [Fact]
    public async Task ManifestReadsAreBoundedAndReleaseTheTransport()
    {
        var payload = Encoding.UTF8.GetBytes("{}");
        using var handler = new MapHandler(new()
        {
            ["manifest.json"] = payload,
            ["oversize.json"] = new byte[UpdateManifestParser.MaxManifestBytes + 1],
        });
        using (var client = new HttpContentClient("AEAssist4.Loader.Tests", handler))
        {
            var token = TestContext.Current.CancellationToken;
            await Assert.ThrowsAsync<InvalidDataException>(() =>
                client.GetManifestAsync(new Uri("https://updates.test/oversize.json"), null, token));
            var result = await client.GetManifestAsync(new Uri("https://updates.test/manifest.json"), null, token);
            Assert.Equal(payload, result.Body);
            Assert.False(handler.Disposed);
        }
        Assert.True(handler.Disposed);
    }

    [Fact]
    public void InvalidUserAgentReleasesTheTransport()
    {
        using var handler = new MapHandler([]);
        Assert.Throws<FormatException>(() => new HttpContentClient("bad\r\nheader", handler));
        Assert.True(handler.Disposed);
    }

    [Theory]
    [InlineData(43)]
    [InlineData(1024)]
    public async Task ManifestErrorDetailReadsAtMost512BytesAcrossShortReads(int length)
    {
        var detail = new string('x', length);
        using var body = new ShortReadStream(Encoding.UTF8.GetBytes(detail));
        using var handler = new MapHandler([]) { ErrorBody = body };
        using var client = new HttpContentClient("AEAssist4.Loader.Tests", handler);
        var error = await Assert.ThrowsAsync<UpdateHttpException>(() => client.GetManifestAsync(
            new Uri("https://updates.test/missing.json"), null, TestContext.Current.CancellationToken));

        Assert.Equal(404, error.StatusCode);
        Assert.EndsWith(detail[..Math.Min(length, 512)], error.Message);
        Assert.Equal(Math.Min(length, 512), body.BytesRead);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DownloadErrorPreservesCallerCancellationOrHttpStatus(bool callerCancelled)
    {
        using var temp = new TemporaryDirectory();
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        using var body = new ShortReadStream("error"u8.ToArray(), () =>
        {
            if (callerCancelled)
                cancel.Cancel();
            throw new OperationCanceledException();
        });
        using var handler = new MapHandler([]) { ErrorBody = body };
        using var client = new HttpContentClient("AEAssist4.Loader.Tests", handler);
        var target = Path.Combine(temp.Path, "missing.dll");
        Task Download() => client.DownloadToAsync(new Uri("https://updates.test/missing.dll"), target, 0, "", null, cancel.Token);

        if (callerCancelled)
            await Assert.ThrowsAnyAsync<OperationCanceledException>(Download);
        else
            Assert.Equal(404, (await Assert.ThrowsAsync<UpdateHttpException>(Download)).StatusCode);
        Assert.False(File.Exists(target));
    }

    [Fact]
    public async Task DownloadsVerifiesAndAppliesManifestFiles()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var content = Encoding.UTF8.GetBytes("core-payload");
        var handler = new MapHandler(new Dictionary<string, byte[]> { ["Core/AEAssist4.dll"] = content });
        var installer = CreateInstaller(temp.Path, handler);
        var state = new UpdateState();
        var manifest = Manifest(Entry("Core/AEAssist4.dll", "core", content));
        var plan = UpdatePlanner.Create(manifest, layout, state);

        var result = await installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        var target = Path.Combine(layout.CoreDirectory, "AEAssist4.dll");
        Assert.True(File.Exists(target));
        Assert.Equal(content, File.ReadAllBytes(target));
        Assert.Equal(1, result.DownloadedFiles);
        Assert.NotNull(state.PendingApply);
        Assert.Contains("Core/AEAssist4.dll", state.ManagedFiles);

        installer.ConfirmCoreLoaded(state, 7);

        Assert.Null(state.PendingApply);
    }

    [Fact]
    public async Task HashMismatchLeavesTargetUntouchedAndClearsPendingApply()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var expected = Encoding.UTF8.GetBytes("expected-payload");
        var handler = new MapHandler(new Dictionary<string, byte[]> { ["Core/AEAssist4.dll"] = Encoding.UTF8.GetBytes("tampered") });
        var installer = CreateInstaller(temp.Path, handler);
        var state = new UpdateState();
        var manifest = Manifest(Entry("Core/AEAssist4.dll", "core", expected));
        var plan = UpdatePlanner.Create(manifest, layout, state);

        await Assert.ThrowsAsync<UpdateException>(() => installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken));

        var target = Path.Combine(layout.CoreDirectory, "AEAssist4.dll");
        Assert.False(File.Exists(target));
        Assert.Null(state.PendingApply);
        Assert.Empty(Directory.EnumerateFiles(layout.CoreDirectory, "*.tmp-*", SearchOption.AllDirectories));
    }

    [Fact]
    public void RollbackRestoresBackedUpFileAndDeletesNewFile()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var installer = CreateInstaller(temp.Path, new MapHandler(new Dictionary<string, byte[]>()));
        var backupRoot = Path.Combine(temp.Path, "config", "RuntimeBackup", "r1", "files", "Core");
        Directory.CreateDirectory(backupRoot);
        var backupPath = Path.Combine(backupRoot, "AEAssist4.dll");
        File.WriteAllText(backupPath, "old");

        var target = Path.Combine(layout.CoreDirectory, "AEAssist4.dll");
        var added = Path.Combine(layout.CoreDirectory, "Added.dll");
        Directory.CreateDirectory(layout.CoreDirectory);
        File.WriteAllText(target, "new");
        File.WriteAllText(added, "new");

        Assert.True(FileHashing.TryComputeSha256(backupPath, out var size, out var sha));
        var state = new UpdateState
        {
            RuntimeRoot = layout.RuntimeRoot,
            ReleaseVersion = "1.0.3",
            PendingApply = new PendingApply
            {
                HasPreviousSnapshot = true,
                PreviousReleaseVersion = "1.0.2",
                PreviousLocalFiles = { ["Core/AEAssist4.dll"] = new LocalFileStamp { Size = size, Sha256 = sha } },
                BackupDirectory = Path.Combine(temp.Path, "config", "RuntimeBackup", "r1"),
                Entries =
                [
                    new PendingApplyEntry { Path = "Core/AEAssist4.dll", Existed = true, BackupPath = backupPath },
                    new PendingApplyEntry { Path = "Core/Added.dll", Existed = false },
                ],
            },
        };

        var ok = installer.Rollback(state, layout);

        Assert.True(ok);
        Assert.Equal("old", File.ReadAllText(target));
        Assert.False(File.Exists(added));
        Assert.Null(state.PendingApply);
        Assert.Equal("1.0.2", RuntimeUpdateService.ResolveInstalledVersion(state, layout));
        File.WriteAllText(target, "zip");
        Assert.Null(RuntimeUpdateService.ResolveInstalledVersion(state, layout));
    }

    [Fact]
    public async Task DeletesOnlyPreviouslyManagedFilesMissingFromManifest()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        Directory.CreateDirectory(layout.CoreDirectory);
        var stale = Path.Combine(layout.CoreDirectory, "Old.dll");
        File.WriteAllText(stale, "old");

        var installer = CreateInstaller(temp.Path, new MapHandler(new Dictionary<string, byte[]>()));
        var state = new UpdateState { ManagedFiles = ["Core/Old.dll"] };
        var plan = UpdatePlanner.Create(Manifest(), layout, state);

        var result = await installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, result.DeletedFiles);
        Assert.False(File.Exists(stale));
    }

    [Fact]
    public async Task MigratesLegacyFlatCoreFilesIntoCoreDirectory()
    {
        using var temp = new TemporaryDirectory();
        var root = Path.Combine(temp.Path, "AEAssist4");
        var layout = RuntimeLayout.ResolveForRoot(root);
        Directory.CreateDirectory(root);
        var legacyCore = Path.Combine(root, "AEAssist4.dll");
        var legacyDependency = Path.Combine(root, "AEAssist4.Jobs.dll");
        File.WriteAllText(legacyCore, "old-core");
        File.WriteAllText(legacyDependency, "old-jobs");

        var content = Encoding.UTF8.GetBytes("new-core");
        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]> { ["Core/AEAssist4.dll"] = content }));
        var state = new UpdateState
        {
            ManagedFiles = ["Core/AEAssist4.dll", "Core/AEAssist4.Jobs.dll"],
        };
        var plan = UpdatePlanner.Create(Manifest(Entry("Core/AEAssist4.dll", "core", content)), layout, state);

        var result = await installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        var migrated = Path.Combine(root, "Core", "AEAssist4.dll");
        Assert.True(File.Exists(migrated));
        Assert.Equal(content, File.ReadAllBytes(migrated));
        Assert.False(File.Exists(legacyCore));
        Assert.False(File.Exists(legacyDependency));
        Assert.Equal(2, result.DeletedFiles);
    }

    [Fact]
    public async Task VersionSwitchRollbackRestoresDeletedStaleFileAndPreviousRelease()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        Directory.CreateDirectory(layout.CoreDirectory);
        var stale = Path.Combine(layout.CoreDirectory, "Old.dll");
        File.WriteAllText(stale, "old");

        var content = Encoding.UTF8.GetBytes("new-core");
        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]> { ["Core/New.dll"] = content }));
        var state = new UpdateState
        {
            ReleaseVersion = "1.0.0",
            ReleaseId = "r1",
            ManagedFiles = ["Core/Old.dll"],
        };
        var manifest = new UpdateManifest
        {
            SchemaVersion = 1,
            ReleaseId = "r2",
            ReleaseVersion = "1.0.1",
            Files = [Entry("Core/New.dll", "core", content)],
        };
        var plan = UpdatePlanner.Create(manifest, layout, state);

        await installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.False(File.Exists(stale));
        Assert.True(File.Exists(Path.Combine(layout.CoreDirectory, "New.dll")));
        Assert.Equal("1.0.1", state.ReleaseVersion);

        Assert.True(installer.Rollback(state, layout));

        Assert.Equal("old", File.ReadAllText(stale));
        Assert.False(File.Exists(Path.Combine(layout.CoreDirectory, "New.dll")));
        Assert.Equal("1.0.0", state.ReleaseVersion);
        Assert.Equal("r1", state.ReleaseId);
        Assert.Contains("Core/Old.dll", state.ManagedFiles);
        Assert.Null(state.PendingApply);
    }

    [Fact]
    public async Task OptionalModuleInstallAndUninstallDoNotTouchCoreOrCorePendingApply()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var tlBytes = Encoding.UTF8.GetBytes("timeline-v2");
        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]> { ["Timelines/_baseline/m9s.json"] = tlBytes }));

        var existingCorePending = new PendingApply
        {
            Scope = UpdatePlanScope.CoreOnly,
            HasPreviousSnapshot = true,
            PreviousReleaseVersion = "1.0.0",
        };
        var state = new UpdateState
        {
            ReleaseVersion = "1.0.1",
            ReleaseId = "r-core",
            ManagedFiles = ["Core/AEAssist4.dll"],
            PendingApply = existingCorePending,
        };
        var manifest = new UpdateManifest
        {
            SchemaVersion = 1,
            ReleaseId = "r2",
            ReleaseVersion = "1.0.2",
            OptionalModules =
            [
                new UpdateOptionalModuleEntry
                {
                    Id = "timelines",
                    DisplayKey = "updater.optional.timelines",
                    DefaultSelected = true,
                    FileCount = 1,
                    SizeBytes = tlBytes.Length,
                },
            ],
            Files =
            [
                Entry("Core/AEAssist4.dll", "core", Encoding.UTF8.GetBytes("core")),
                Entry("Timelines/_baseline/m9s.json", "timelines", tlBytes),
            ],
        };

        var installPlan = UpdatePlanner.CreateOptionalModulePlan(manifest, layout, state, "timelines");
        await installer.ApplyAsync(
            installPlan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.Equal("1.0.1", state.ReleaseVersion);
        Assert.Same(existingCorePending, state.PendingApply);
        Assert.Null(state.PendingModuleApply);
        Assert.Equal("1.0.2", state.ModuleVersions["timelines"]);
        Assert.Contains("Core/AEAssist4.dll", state.ManagedFiles);
        Assert.Contains("Timelines/_baseline/m9s.json", state.ManagedFiles);

        var uninstallPlan = UpdatePlanner.CreateOptionalModuleUninstallPlan(manifest, layout, state, "timelines");
        await installer.ApplyAsync(
            uninstallPlan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.False(File.Exists(UpdatePlanner.MapTarget(layout, "Timelines/_baseline/m9s.json")));
        Assert.False(state.ModuleVersions.ContainsKey("timelines"));
        Assert.Contains("Core/AEAssist4.dll", state.ManagedFiles);
        Assert.DoesNotContain("Timelines/_baseline/m9s.json", state.ManagedFiles);
        Assert.Same(existingCorePending, state.PendingApply);
        Assert.Null(state.PendingModuleApply);
    }

    [Fact]
    public async Task CoreOnlyUpdateAndRollbackPreserveOptionalModules()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var oldCore = Encoding.UTF8.GetBytes("core-v1");
        var newCore = Encoding.UTF8.GetBytes("core-v2");
        var tlBytes = Encoding.UTF8.GetBytes("timeline-v1");

        var coreTarget = UpdatePlanner.MapTarget(layout, "Core/AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(coreTarget)!);
        File.WriteAllBytes(coreTarget, oldCore);

        var tlTarget = UpdatePlanner.MapTarget(layout, "Timelines/_baseline/m9s.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tlTarget)!);
        File.WriteAllBytes(tlTarget, tlBytes);

        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]> { ["Core/AEAssist4.dll"] = newCore }));

        var state = new UpdateState
        {
            ReleaseVersion = "1.0.0",
            ReleaseId = "r1",
            RuntimeRoot = layout.RuntimeRoot,
            ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/m9s.json"],
            ModuleVersions = { ["timelines"] = "1.0.0" },
        };

        var manifest = new UpdateManifest
        {
            SchemaVersion = 1,
            ReleaseId = "r2",
            ReleaseVersion = "1.0.1",
            OptionalModules =
            [
                new UpdateOptionalModuleEntry
                {
                    Id = "timelines",
                    DisplayKey = "updater.optional.timelines",
                    DefaultSelected = true,
                    FileCount = 1,
                    SizeBytes = tlBytes.Length,
                },
            ],
            Files =
            [
                Entry("Core/AEAssist4.dll", "core", newCore),
                Entry("Timelines/_baseline/m9s.json", "timelines", tlBytes),
            ],
        };

        var corePlan = UpdatePlanner.CreateCorePlan(manifest, layout, state);
        await installer.ApplyAsync(
            corePlan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.Equal("1.0.1", state.ReleaseVersion);
        Assert.Equal(newCore, File.ReadAllBytes(coreTarget));
        Assert.True(File.Exists(tlTarget));
        Assert.Equal("1.0.0", state.ModuleVersions["timelines"]);
        Assert.Contains("Timelines/_baseline/m9s.json", state.ManagedFiles);

        // 模拟同一会话内再安装了一个新可选包，随后 Core 回滚不应丢掉该可选包。
        state.ManagedFiles.Add("TimelineSkills/cli/tool.dll");
        state.ModuleVersions["timeline-skills"] = "1.0.1";

        Assert.True(installer.Rollback(state, layout));
        Assert.Equal("1.0.0", state.ReleaseVersion);
        Assert.Equal(oldCore, File.ReadAllBytes(coreTarget));
        Assert.Contains("Timelines/_baseline/m9s.json", state.ManagedFiles);
        Assert.Contains("TimelineSkills/cli/tool.dll", state.ManagedFiles);
        Assert.Equal("1.0.1", state.ModuleVersions["timeline-skills"]);
    }

    [Fact]
    public async Task OptionalModuleMoveFailureRollsBackModuleWithoutTouchingCore()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var coreBytes = Encoding.UTF8.GetBytes("core-v1");
        var oldTl1 = Encoding.UTF8.GetBytes("tl-v1");
        var newTl1 = Encoding.UTF8.GetBytes("tl-v2-1");
        var newTl2 = Encoding.UTF8.GetBytes("tl-v2-2");

        var coreTarget = UpdatePlanner.MapTarget(layout, "Core/AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(coreTarget)!);
        File.WriteAllBytes(coreTarget, coreBytes);

        var tl1Target = UpdatePlanner.MapTarget(layout, "Timelines/_baseline/f1.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tl1Target)!);
        File.WriteAllBytes(tl1Target, oldTl1);

        // 用同名目录制造第二个文件 File.Move 失败，验证可选包原子回滚。
        var tl2Target = UpdatePlanner.MapTarget(layout, "Timelines/_baseline/f2.json");
        Directory.CreateDirectory(tl2Target);

        var existingCorePending = new PendingApply
        {
            Scope = UpdatePlanScope.CoreOnly,
            HasPreviousSnapshot = true,
            PreviousReleaseVersion = "1.0.0",
        };
        var state = new UpdateState
        {
            ReleaseVersion = "1.0.1",
            RuntimeRoot = layout.RuntimeRoot,
            ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/f1.json"],
            ModuleVersions = { ["timelines"] = "1.0.0" },
            PendingApply = existingCorePending,
        };

        var manifest = new UpdateManifest
        {
            SchemaVersion = 1,
            ReleaseId = "r-mod-fail",
            ReleaseVersion = "1.0.2",
            Files =
            [
                Entry("Core/AEAssist4.dll", "core", coreBytes),
                Entry("Timelines/_baseline/f1.json", "timelines", newTl1),
                Entry("Timelines/_baseline/f2.json", "timelines", newTl2),
            ],
        };

        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]>
            {
                ["Timelines/_baseline/f1.json"] = newTl1,
                ["Timelines/_baseline/f2.json"] = newTl2,
            }));
        var plan = UpdatePlanner.CreateOptionalModulePlan(manifest, layout, state, "timelines");

        await Assert.ThrowsAnyAsync<Exception>(() => installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken));

        Assert.Equal(oldTl1, File.ReadAllBytes(tl1Target));
        Assert.Equal("1.0.0", state.ModuleVersions["timelines"]);
        Assert.Null(state.PendingModuleApply);
        Assert.Equal(coreBytes, File.ReadAllBytes(coreTarget));
        Assert.Same(existingCorePending, state.PendingApply);
    }

    [Fact]
    public async Task CleanupBackupsPreservesUnconfirmedCoreAndLoaderBackupsAcrossOptionalOperations()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var backupRoot = Path.Combine(temp.Path, "config", "RuntimeBackup");
        var loaderBackup = Path.Combine(backupRoot, "loader-1.0.5-20260101000000000");
        var coreBackup = Path.Combine(backupRoot, "r-core-pending");
        Directory.CreateDirectory(loaderBackup);
        Directory.CreateDirectory(coreBackup);
        File.WriteAllText(Path.Combine(loaderBackup, "marker.txt"), "loader");
        File.WriteAllText(Path.Combine(coreBackup, "marker.txt"), "core");

        var state = new UpdateState
        {
            ReleaseVersion = "1.0.1",
            RuntimeRoot = layout.RuntimeRoot,
            ManagedFiles = ["Core/AEAssist4.dll"],
            PendingApply = new PendingApply
            {
                Scope = UpdatePlanScope.CoreOnly,
                BackupDirectory = coreBackup,
                ApplyCompleted = true,
            },
        };

        var tlPath = "Timelines/_baseline/m9s.json";
        for (var i = 1; i <= 5; i++)
        {
            var payload = Encoding.UTF8.GetBytes($"tl-v{i}");
            var installer = CreateInstaller(
                temp.Path,
                new MapHandler(new Dictionary<string, byte[]> { [tlPath] = payload }));
            var manifest = new UpdateManifest
            {
                SchemaVersion = 1,
                ReleaseId = $"r-mod-{i}",
                ReleaseVersion = $"1.0.{i}",
                Files = [Entry(tlPath, "timelines", payload)],
            };
            var plan = UpdatePlanner.CreateOptionalModulePlan(manifest, layout, state, "timelines");
            await installer.ApplyAsync(
                plan,
                state,
                new LoaderConfig { KeepBackupsDays = 0 },
                new Uri("https://updates.test/"),
                null,
                TestContext.Current.CancellationToken);
        }

        Assert.True(Directory.Exists(loaderBackup));
        Assert.True(Directory.Exists(coreBackup));
        var moduleBackups = Directory.GetDirectories(backupRoot)
            .Select(Path.GetFileName)
            .Where(name => !string.Equals(name, "loader-1.0.5-20260101000000000", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(name, "r-core-pending", StringComparison.OrdinalIgnoreCase))
            .ToArray();
        Assert.True(moduleBackups.Length <= 3);
    }

    [Fact]
    public async Task ConcurrentDownloadFailureCancelsSiblingDownloadsImmediately()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var handler = new FailFirstCancelOthersHandler();
        var installer = CreateInstaller(temp.Path, handler);

        var entries = Enumerable.Range(1, 4)
            .Select(i => Entry($"Core/f{i}.dll", "core", Encoding.UTF8.GetBytes($"payload-{i}")))
            .ToArray();
        var plan = UpdatePlanner.Create(Manifest(entries), layout, new UpdateState());

        await Assert.ThrowsAsync<UpdateHttpException>(() => installer.ApplyAsync(
            plan,
            new UpdateState(),
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken));

        Assert.Equal(3, handler.CancelledCount);
    }

    [Fact]
    public async Task NonFirstConcurrentDownloadFailureThrowsUpdateExceptionAndCancelsSiblings()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var handler = new FailFirstCancelOthersHandler("f4.dll");
        var installer = CreateInstaller(temp.Path, handler);

        var entries = Enumerable.Range(1, 4)
            .Select(i => Entry($"Core/f{i}.dll", "core", Encoding.UTF8.GetBytes($"payload-{i}")))
            .ToArray();
        var state = new UpdateState();
        var plan = UpdatePlanner.Create(Manifest(entries), layout, state);

        var ex = await Assert.ThrowsAsync<UpdateHttpException>(() => installer.ApplyAsync(
            plan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken));

        Assert.IsAssignableFrom<UpdateException>(ex);
        Assert.Equal(500, ex.StatusCode);
        Assert.Equal(3, handler.CancelledCount);
        Assert.Null(state.PendingApply);
    }

    [Fact]
    public async Task CoreOnlyCommitAndRollbackPreserveOptionalModulesWhenOldManifestOmitsOptionalModules()
    {
        using var temp = new TemporaryDirectory();
        var layout = RuntimeLayout.ResolveForRoot(Path.Combine(temp.Path, "runtime"));
        var oldCore = Encoding.UTF8.GetBytes("core-new");
        var olderCore = Encoding.UTF8.GetBytes("core-old");
        var tlBytes = Encoding.UTF8.GetBytes("timeline-v2");

        var coreTarget = UpdatePlanner.MapTarget(layout, "Core/AEAssist4.dll");
        Directory.CreateDirectory(Path.GetDirectoryName(coreTarget)!);
        File.WriteAllBytes(coreTarget, oldCore);

        var tlTarget = UpdatePlanner.MapTarget(layout, "Timelines/_baseline/m9s.json");
        Directory.CreateDirectory(Path.GetDirectoryName(tlTarget)!);
        File.WriteAllBytes(tlTarget, tlBytes);

        var installer = CreateInstaller(
            temp.Path,
            new MapHandler(new Dictionary<string, byte[]> { ["Core/AEAssist4.dll"] = olderCore }));

        var state = new UpdateState
        {
            ReleaseVersion = "1.0.6",
            ReleaseId = "r106",
            RuntimeRoot = layout.RuntimeRoot,
            ManagedFiles = ["Core/AEAssist4.dll", "Timelines/_baseline/m9s.json"],
            ModuleVersions = { ["timelines"] = "1.0.6" },
        };

        var oldManifestWithoutOptionalModules = new UpdateManifest
        {
            SchemaVersion = 1,
            ReleaseId = "r100",
            ReleaseVersion = "1.0.0",
            OptionalModules = null,
            Files =
            [
                Entry("Core/AEAssist4.dll", "core", olderCore),
                Entry("Timelines/_baseline/old.json", "timelines", Encoding.UTF8.GetBytes("old-tl")),
            ],
        };

        var corePlan = UpdatePlanner.CreateCorePlan(oldManifestWithoutOptionalModules, layout, state);
        await installer.ApplyAsync(
            corePlan,
            state,
            new LoaderConfig(),
            new Uri("https://updates.test/"),
            null,
            TestContext.Current.CancellationToken);

        Assert.Equal("1.0.0", state.ReleaseVersion);
        Assert.True(File.Exists(tlTarget));
        Assert.Contains("Timelines/_baseline/m9s.json", state.ManagedFiles);
        Assert.Equal("1.0.6", state.ModuleVersions["timelines"]);

        Assert.True(installer.Rollback(state, layout));
        Assert.Equal("1.0.6", state.ReleaseVersion);
        Assert.Contains("Timelines/_baseline/m9s.json", state.ManagedFiles);
        Assert.Equal("1.0.6", state.ModuleVersions["timelines"]);
    }

    private static UpdateInstaller CreateInstaller(string root, HttpMessageHandler handler)
    {
        var configDir = Path.Combine(root, "config");
        Directory.CreateDirectory(configDir);
        return new UpdateInstaller(
            new HttpContentClient("AEAssist4.Loader.Tests", handler),
            new UpdateStateStore(configDir),
            new UpdateLog(configDir));
    }

    private static UpdateManifest Manifest(params UpdateFileEntry[] files) => new()
    {
        SchemaVersion = 1,
        ReleaseId = "r1",
        Files = [.. files],
    };

    private static UpdateFileEntry Entry(string path, string module, byte[] content) => new()
    {
        Path = path,
        Module = module,
        Size = content.Length,
        Sha256 = Convert.ToHexStringLower(SHA256.HashData(content)),
    };

    private sealed class ShortReadStream(byte[] bytes, Action? onRead = null) : MemoryStream(bytes)
    {
        public int BytesRead { get; private set; }

        public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            onRead?.Invoke();
            var count = Read(buffer.Span[..Math.Min(buffer.Length, 17)]);
            BytesRead += count;
            return ValueTask.FromResult(count);
        }
    }

    private sealed class MapHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _files;

        public bool Disposed { get; private set; }
        public Stream? ErrorBody { get; init; }

        protected override void Dispose(bool disposing)
        {
            Disposed = true;
            base.Dispose(disposing);
        }

        public MapHandler(Dictionary<string, byte[]> files)
        {
            _files = files;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri?.AbsolutePath.TrimStart('/') ?? string.Empty;
            if (!_files.TryGetValue(key, out var bytes))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    RequestMessage = request,
                    Content = ErrorBody is null ? null : new StreamContent(ErrorBody),
                });
            }

            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new ByteArrayContent(bytes),
            };
            response.Content.Headers.ContentLength = bytes.Length;
            return Task.FromResult(response);
        }
    }

    private sealed class FailFirstCancelOthersHandler : HttpMessageHandler
    {
        private readonly string _failingSuffix;
        private readonly TaskCompletionSource _allFourEntered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _entered;
        private int _cancelled;

        public FailFirstCancelOthersHandler(string failingSuffix = "f1.dll")
        {
            _failingSuffix = failingSuffix;
        }

        public int CancelledCount => Volatile.Read(ref _cancelled);

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri?.AbsolutePath.TrimStart('/') ?? string.Empty;
            var isFailingFile = key.EndsWith(_failingSuffix, StringComparison.OrdinalIgnoreCase);

            try
            {
                if (Interlocked.Increment(ref _entered) == 4)
                    _allFourEntered.TrySetResult();

                await _allFourEntered.Task.WaitAsync(cancellationToken).ConfigureAwait(false);

                if (isFailingFile)
                {
                    return new HttpResponseMessage(HttpStatusCode.InternalServerError)
                    {
                        RequestMessage = request,
                        ReasonPhrase = "Simulated failure",
                    };
                }

                await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken).ConfigureAwait(false);
                return new HttpResponseMessage(HttpStatusCode.OK) { RequestMessage = request };
            }
            catch (OperationCanceledException) when (!isFailingFile)
            {
                Interlocked.Increment(ref _cancelled);
                throw;
            }
        }
    }
}
