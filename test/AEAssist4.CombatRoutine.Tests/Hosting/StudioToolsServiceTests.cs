using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework;
using AEAssist4.Framework.Services;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 独立编辑器工具包下载管理与 dotnet 运行时解析器单元测试。
public sealed class StudioToolsServiceTests
{
    [Fact]
    public async Task InstallsVerifiesAndDetectsUpdatesFromToolsArchive()
    {
        using var root = new TemporaryDirectory();
        var installDir = Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0");
        var dataDir = Path.Combine(root.Path, "pluginConfigs", "AEAssist4");
        var layout = RuntimePathLayout.Resolve(installDir, dataDir);

        var zipBytes = CreateToolsArchive("1.4.0");
        using var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(zipBytes)
        });

        using var service = new StudioToolsService(layout, "1.4.0", "https://example.invalid/tools.zip", "https://example.invalid/latest.zip", handler);
        Assert.Equal(StudioToolsState.NotInstalled, service.Snapshot.State);
        Assert.Null(service.ResolveDutyFlowStudioDllPath());

        Assert.True(service.StartInstallOrUpdate());
        await service.WaitForCurrentInstallAsync();

        Assert.Equal(StudioToolsState.Installed, service.Snapshot.State);
        Assert.Equal("1.4.0", service.Snapshot.InstalledVersion);
        Assert.NotNull(service.ResolveTimelineStudioDllPath());
        Assert.NotNull(service.ResolveDutyFlowStudioDllPath());

        // runtime-paths.json 指针应落盘在 {DataRoot}/Tools/ 供离线编辑器发现内置只读目录。
        var pointerPath = Path.Combine(dataDir, "Tools", StudioToolsService.RuntimePathsFileName);
        Assert.True(File.Exists(pointerPath));
        var pointer = JsonSerializer.Deserialize<StudioRuntimePathsPointer>(File.ReadAllText(pointerPath));
        Assert.NotNull(pointer);
        Assert.Equal(3, pointer!.SchemaVersion);
        Assert.Equal(installDir, pointer!.InstallDir);
        Assert.Equal(layout.StudioWorkspaceDirectory, pointer.StudioWorkspaceDir);
        Assert.Equal(Path.Combine(installDir, "Packs"), pointer.BundledPacksDir);
        Assert.Equal(Path.Combine(dataDir, "Packs"), pointer.PacksDir);
        Assert.Equal(Path.Combine(installDir, "ACR"), pointer.BundledAcrDir);
        Assert.Equal(Path.Combine(dataDir, "ACR"), pointer.AcrDir);

        // 插件版本升级后应检测到可更新状态。
        using var upgraded = new StudioToolsService(layout, "1.5.0", "https://example.invalid/tools.zip", "https://example.invalid/latest.zip", handler);
        Assert.Equal(StudioToolsState.UpdateAvailable, upgraded.Snapshot.State);
        Assert.Equal("1.4.0", upgraded.Snapshot.InstalledVersion);
        Assert.Equal("1.5.0", upgraded.Snapshot.TargetVersion);
    }

    [Theory]
    [InlineData(null, "new", "new")]
    [InlineData(" ", "new", "new")]
    [InlineData("1.5.0", "", "new")]
    [InlineData("1.5.0", "new", "")]
    public async Task IncompleteToolsNeverReplaceAnInstalledVersion(string? version, string timeline, string duty)
    {
        using var root = new TemporaryDirectory();
        var layout = RuntimePathLayout.Resolve(Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.5.0.0"),
            Path.Combine(root.Path, "pluginConfigs", "AEAssist4"));
        var archive = CreateToolsArchive("1.4.0");
        using var handler = new StubHttpHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ByteArrayContent(archive)
        });
        using var service = new StudioToolsService(layout, "1.5.0", "https://example.invalid/tools.zip", "https://example.invalid/latest.zip", handler);
        Assert.True(service.StartInstallOrUpdate());
        await service.WaitForCurrentInstallAsync();
        Assert.Equal(StudioToolsState.UpdateAvailable, service.Snapshot.State);

        archive = CreateToolsArchive(version, timeline, duty);
        Assert.True(service.StartInstallOrUpdate());
        await service.WaitForCurrentInstallAsync();
        Assert.Equal(StudioToolsState.Failed, service.Snapshot.State);
        Assert.Equal("1.4.0", service.RefreshStatus().InstalledVersion);
        Assert.Equal("fake", File.ReadAllText(service.ResolveTimelineStudioDllPath()!));
        Assert.Equal("fake", File.ReadAllText(service.ResolveDutyFlowStudioDllPath()!));

        var path = Path.Combine(root.Path, "broken.zip");
        File.WriteAllBytes(path, archive);
        var brokenLayout = RuntimePathLayout.Resolve(layout.RuntimeRoot, Path.Combine(root.Path, "other"));
        Assert.NotNull(brokenLayout.ToolsDirectory);
        StudioToolsService.ExtractArchiveSafely(path, brokenLayout.ToolsDirectory, TestContext.Current.CancellationToken);
        using var broken = new StudioToolsService(brokenLayout, "1.5.0", null, null, handler);
        Assert.Equal(StudioToolsState.NotInstalled, broken.Snapshot.State);
        if (timeline.Length == 0)
            Assert.Null(broken.ResolveTimelineStudioDllPath());
        if (duty.Length == 0)
            Assert.Null(broken.ResolveDutyFlowStudioDllPath());
    }

    [Fact]
    public async Task InstallReportsFailureWhenParentDirectoryCannotBeCreated()
    {
        using var root = new TemporaryDirectory();
        var dataDir = Path.Combine(root.Path, "blocked");
        File.WriteAllText(dataDir, "preserve");
        var layout = RuntimePathLayout.Resolve(Path.Combine(root.Path, "installedPlugins", "AEAssist4", "1.4.0.0"), dataDir);
        using var handler = new StubHttpHandler(_ => throw new InvalidOperationException("Unexpected download"));
        using var service = new StudioToolsService(layout, "1.4.0", "https://example.invalid/tools.zip", null, handler);

        Assert.True(service.StartInstallOrUpdate());
        await service.WaitForCurrentInstallAsync();

        Assert.Equal(StudioToolsState.Failed, service.Snapshot.State);
        Assert.Equal("preserve", File.ReadAllText(dataDir));
    }

    [Fact]
    public void SafeExtractRejectsPathTraversalEntries()
    {
        using var root = new TemporaryDirectory();
        var zipPath = Path.Combine(root.Path, "evil.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("../escape.txt");
            using var stream = entry.Open();
            var data = Encoding.UTF8.GetBytes("bad");
            stream.Write(data, 0, data.Length);
        }

        var extractDir = Path.Combine(root.Path, "out");
        Assert.Throws<InvalidDataException>(() => StudioToolsService.ExtractArchiveSafely(zipPath, extractDir, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(Path.Combine(root.Path, "escape.txt")));
    }

    [Theory]
    [InlineData(@"..\escape.txt")]
    [InlineData(@"C:\escape.txt")]
    [InlineData("/escape.txt")]
    public void SafeExtractRejectsBackslashAndRootedPaths(string entryName)
    {
        using var root = new TemporaryDirectory();
        var zipPath = Path.Combine(root.Path, "evil-path.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry(entryName);
            using var stream = entry.Open();
            var data = Encoding.UTF8.GetBytes("bad");
            stream.Write(data, 0, data.Length);
        }

        var extractDir = Path.Combine(root.Path, "out");
        Assert.Throws<InvalidDataException>(() => StudioToolsService.ExtractArchiveSafely(zipPath, extractDir, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void SafeExtractRejectsOversizedDeclaredEntryLength()
    {
        using var root = new TemporaryDirectory();
        var zipPath = Path.Combine(root.Path, "bomb.zip");
        using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("payload.bin", CompressionLevel.NoCompression);
            using var stream = entry.Open();
            stream.WriteByte(0x42);
        }

        // 将本地头与中央目录头中的 uncompressed size 篡改为 600MB（超过 512MB 单文件上限）。
        var bytes = File.ReadAllBytes(zipPath);
        const uint spoofedSize = 600u * 1024u * 1024u;
        var patched = 0;
        for (var i = 0; i <= bytes.Length - 28; i++)
        {
            // Local file header signature: 0x04034b50 -> uncompressed size at +22
            if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x03 && bytes[i + 3] == 0x04)
            {
                BitConverter.TryWriteBytes(bytes.AsSpan(i + 22, 4), spoofedSize);
                patched++;
            }
            // Central directory header signature: 0x02014b50 -> uncompressed size at +24
            else if (bytes[i] == 0x50 && bytes[i + 1] == 0x4B && bytes[i + 2] == 0x01 && bytes[i + 3] == 0x02)
            {
                BitConverter.TryWriteBytes(bytes.AsSpan(i + 24, 4), spoofedSize);
                patched++;
            }
        }
        Assert.Equal(2, patched);
        File.WriteAllBytes(zipPath, bytes);

        var extractDir = Path.Combine(root.Path, "out");
        Assert.Throws<InvalidDataException>(() => StudioToolsService.ExtractArchiveSafely(zipPath, extractDir, TestContext.Current.CancellationToken));
    }

    [Fact]
    public void DotnetHostResolverPrefersDotnetRootThenApphostAndRejectsMissingRuntime()
    {
        var dll = OperatingSystem.IsWindows() ? @"C:\Tools\Studio\AEAssist4.Studio.dll" : "/tools/Studio/AEAssist4.Studio.dll";
        var apphost = OperatingSystem.IsWindows() ? @"C:\Tools\Studio\AEAssist4.Studio.exe" : "/tools/Studio/AEAssist4.Studio";
        var coreClr = OperatingSystem.IsWindows()
            ? @"C:\XL\runtime\shared\Microsoft.NETCore.App\10.0.0\System.Private.CoreLib.dll"
            : "/xl/runtime/shared/Microsoft.NETCore.App/10.0.0/System.Private.CoreLib.dll";
        var dotnetExe = OperatingSystem.IsWindows()
            ? @"C:\XL\runtime\dotnet.exe"
            : "/xl/runtime/dotnet";

        // 1. 命中宿主 CoreCLR 同目录 dotnet.exe。
        var fromHost = DotnetHostResolver.ResolveLaunchCommand(
            dll,
            fileExists: p => string.Equals(p, dll, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p, dotnetExe, StringComparison.OrdinalIgnoreCase),
            environmentDotnetRoot: null,
            programFilesDir: null,
            pathEnv: null,
            coreClrAssemblyLocation: coreClr);
        Assert.True(fromHost.Found);
        Assert.Equal(dotnetExe, fromHost.FileName);
        Assert.Equal(Path.GetFullPath(dll), fromHost.EntryArgument);

        // 2. 无 dotnet.exe 时回退同目录原生 apphost。
        var fromApphost = DotnetHostResolver.ResolveLaunchCommand(
            dll,
            fileExists: p => string.Equals(p, dll, StringComparison.OrdinalIgnoreCase)
                || string.Equals(p, apphost, StringComparison.OrdinalIgnoreCase),
            environmentDotnetRoot: null,
            programFilesDir: null,
            pathEnv: null,
            coreClrAssemblyLocation: null);
        Assert.True(fromApphost.Found);
        Assert.Equal(apphost, fromApphost.FileName);
        Assert.Null(fromApphost.EntryArgument);

        // 3. 均不存在时返回明确未找到错误。
        var missing = DotnetHostResolver.ResolveLaunchCommand(
            dll,
            fileExists: p => string.Equals(p, dll, StringComparison.OrdinalIgnoreCase),
            environmentDotnetRoot: null,
            programFilesDir: null,
            pathEnv: null,
            coreClrAssemblyLocation: null);
        Assert.False(missing.Found);
        Assert.False(string.IsNullOrWhiteSpace(missing.ErrorMessage));
    }

    private static byte[] CreateToolsArchive(string? version, string timeline = "fake", string duty = "fake")
    {
        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteTextEntry(archive, "tools-manifest.json", JsonSerializer.Serialize(new
            {
                schemaVersion = 1,
                version,
                timelineStudioEntry = "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll",
                dutyFlowStudioEntry = "Studio/AEAssist4.Studio.dll",
            }));
            WriteTextEntry(archive, "TimelineSkills/cli/AEAssist4.Timeline.Validator.dll", timeline);
            WriteTextEntry(archive, "Studio/AEAssist4.Studio.dll", duty);
        }
        return ms.ToArray();
    }

    private static void WriteTextEntry(ZipArchive archive, string name, string content)
    {
        var entry = archive.CreateEntry(name);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }

    private sealed class StubHttpHandler(Func<HttpRequestMessage, HttpResponseMessage> responder) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(responder(request));
    }
}
