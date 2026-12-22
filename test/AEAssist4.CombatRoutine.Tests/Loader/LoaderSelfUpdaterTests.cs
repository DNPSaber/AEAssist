using System.Net;
using System.Security.Cryptography;
using System.Text;
using AEAssist4.Loader.Updater;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Loader;

// Loader 自举更新器：rename-aside 第二步失败还原、多文件回滚、图标更新、持续锁定连升与 minLoaderVersion 透传。
public sealed class LoaderSelfUpdaterTests
{
    [Fact]
    public async Task RenameAsideSecondMoveFailureRestoresOriginalDll()
    {
        using var temp = new TemporaryDirectory();
        var loaderDir = Path.Combine(temp.Path, "loader");
        var configDir = Path.Combine(temp.Path, "config");
        Directory.CreateDirectory(loaderDir);
        Directory.CreateDirectory(configDir);

        var oldDll = "old-loader-105"u8.ToArray();
        var newDll = "new-loader-106"u8.ToArray();
        var dllPath = Path.Combine(loaderDir, "AEAssist4.Loader.dll");
        File.WriteAllBytes(dllPath, oldDll);

        var updater = CreateUpdater(
            configDir,
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Loader/AEAssist4.Loader.dll"] = newDll,
            });

        var calls = new List<(string Src, string Dst, bool Overwrite)>();
        updater.MoveFile = (src, dst, overwrite) =>
        {
            calls.Add((src, dst, overwrite));
            if (overwrite && dst.Equals(dllPath, StringComparison.OrdinalIgnoreCase) && calls.Count == 1)
                throw new IOException("Simulated locked running DLL");

            if (!overwrite && dst.Equals(dllPath, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Simulated second-step move failure");

            File.Move(src, dst, overwrite);
        };

        var pkg = BuildLoaderPackage("1.0.6", ("Loader/AEAssist4.Loader.dll", newDll));

        await Assert.ThrowsAsync<IOException>(() => updater.ApplyAsync(
            pkg,
            loaderDir,
            new LoaderConfig(),
            new Uri("https://updates.test/1.0.6/"),
            progress: null,
            TestContext.Current.CancellationToken));

        Assert.True(File.Exists(dllPath));
        Assert.Equal(oldDll, File.ReadAllBytes(dllPath));
        Assert.Empty(Directory.EnumerateFiles(loaderDir, "*.loader-old-*"));
        Assert.Empty(Directory.EnumerateFiles(loaderDir, "*.loader-tmp-*"));
    }

    [Fact]
    public async Task SecondFileFailureRollsBackFirstRenameAsideFile()
    {
        using var temp = new TemporaryDirectory();
        var loaderDir = Path.Combine(temp.Path, "loader");
        var configDir = Path.Combine(temp.Path, "config");
        Directory.CreateDirectory(loaderDir);
        Directory.CreateDirectory(configDir);

        var oldDll = "old-loader-dll"u8.ToArray();
        var oldJson = "{\"v\":1}"u8.ToArray();
        var newDll = "new-loader-dll"u8.ToArray();
        var newJson = "{\"v\":2}"u8.ToArray();

        var dllPath = Path.Combine(loaderDir, "AEAssist4.Loader.dll");
        var jsonPath = Path.Combine(loaderDir, "AEAssist4.Loader.json");
        File.WriteAllBytes(dllPath, oldDll);
        File.WriteAllBytes(jsonPath, oldJson);

        var updater = CreateUpdater(
            configDir,
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Loader/AEAssist4.Loader.dll"] = newDll,
                ["Loader/AEAssist4.Loader.json"] = newJson,
            });

        updater.MoveFile = (src, dst, overwrite) =>
        {
            if (overwrite && dst.Equals(dllPath, StringComparison.OrdinalIgnoreCase) && src.Contains(".loader-tmp-", StringComparison.Ordinal))
                throw new IOException("Simulated DLL lock");

            if (dst.Equals(jsonPath, StringComparison.OrdinalIgnoreCase) && src.Contains(".loader-tmp-", StringComparison.Ordinal))
                throw new IOException("Simulated second file move failure");

            File.Move(src, dst, overwrite);
        };

        var pkg = BuildLoaderPackage(
            "1.0.6",
            ("Loader/AEAssist4.Loader.dll", newDll),
            ("Loader/AEAssist4.Loader.json", newJson));

        await Assert.ThrowsAsync<IOException>(() => updater.ApplyAsync(
            pkg,
            loaderDir,
            new LoaderConfig(),
            new Uri("https://updates.test/1.0.6/"),
            progress: null,
            TestContext.Current.CancellationToken));

        Assert.Equal(oldDll, File.ReadAllBytes(dllPath));
        Assert.Equal(oldJson, File.ReadAllBytes(jsonPath));
        Assert.Empty(Directory.EnumerateFiles(loaderDir, "*.loader-tmp-*"));
    }

    [Fact]
    public async Task UpdatesLoaderIconPngAlongsideRuntimeFiles()
    {
        using var temp = new TemporaryDirectory();
        var loaderDir = Path.Combine(temp.Path, "loader");
        var configDir = Path.Combine(temp.Path, "config");
        Directory.CreateDirectory(loaderDir);
        Directory.CreateDirectory(configDir);

        var dllBytes = "loader-dll"u8.ToArray();
        var jsonBytes = "{\"name\":\"AEAssist4\"}"u8.ToArray();
        var iconBytes = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3, 4 };

        var updater = CreateUpdater(
            configDir,
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["Loader/AEAssist4.Loader.dll"] = dllBytes,
                ["Loader/AEAssist4.Loader.json"] = jsonBytes,
                ["Loader/images/icon.png"] = iconBytes,
            });

        var pkg = BuildLoaderPackage(
            "1.0.6",
            ("Loader/AEAssist4.Loader.dll", dllBytes),
            ("Loader/AEAssist4.Loader.json", jsonBytes),
            ("Loader/images/icon.png", iconBytes));

        var result = await updater.ApplyAsync(
            pkg,
            loaderDir,
            new LoaderConfig(),
            new Uri("https://updates.test/1.0.6/"),
            progress: null,
            TestContext.Current.CancellationToken);

        Assert.Equal(3, result.UpdatedFiles);
        var iconTarget = Path.Combine(loaderDir, "images", "icon.png");
        Assert.True(File.Exists(iconTarget));
        Assert.Equal(iconBytes, File.ReadAllBytes(iconTarget));
    }

    [Fact]
    public async Task ConsecutiveUpdatesSucceedWhileRunning105RemainsLocked()
    {
        using var temp = new TemporaryDirectory();
        var loaderDir = Path.Combine(temp.Path, "loader");
        var configDir = Path.Combine(temp.Path, "config");
        Directory.CreateDirectory(loaderDir);
        Directory.CreateDirectory(configDir);

        var dll105 = "loader-105"u8.ToArray();
        var dll106 = "loader-106"u8.ToArray();
        var dll107 = "loader-107"u8.ToArray();

        var dllPath = Path.Combine(loaderDir, "AEAssist4.Loader.dll");
        File.WriteAllBytes(dllPath, dll105);

        using var runningLock = new FileStream(dllPath, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);

        var updater = CreateUpdater(
            configDir,
            new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
            {
                ["1.0.6/Loader/AEAssist4.Loader.dll"] = dll106,
                ["1.0.7/Loader/AEAssist4.Loader.dll"] = dll107,
            },
            stripFirstSegment: false);

        var res106 = await updater.ApplyAsync(
            BuildLoaderPackage("1.0.6", ("Loader/AEAssist4.Loader.dll", dll106)),
            loaderDir,
            new LoaderConfig(),
            new Uri("https://updates.test/1.0.6/"),
            progress: null,
            TestContext.Current.CancellationToken);

        // POSIX 允许覆盖已打开文件，仅 Windows 文件锁会触发 rename-aside 回退。
        if (OperatingSystem.IsWindows())
            Assert.True(res106.UsedRenameAside);
        Assert.Equal(dll106, File.ReadAllBytes(dllPath));

        var res107 = await updater.ApplyAsync(
            BuildLoaderPackage("1.0.7", ("Loader/AEAssist4.Loader.dll", dll107)),
            loaderDir,
            new LoaderConfig(),
            new Uri("https://updates.test/1.0.7/"),
            progress: null,
            TestContext.Current.CancellationToken);

        Assert.Equal(1, res107.UpdatedFiles);
        Assert.Equal(dll107, File.ReadAllBytes(dllPath));

        var status = LoaderSelfUpdater.Inspect(
            BuildLoaderPackage("1.0.7", ("Loader/AEAssist4.Loader.dll", dll107)),
            loaderDir,
            runningLoaderVersion: "1.0.5",
            requiresReloadForSelectedCore: true);

        Assert.Equal(LoaderUpdateState.PendingReload, status.State);
        Assert.True(status.RequiresReloadForSelectedCore);
    }

    [Fact]
    public void InspectPreservesRequiresReloadForSelectedCoreWhenRemoteVersionIsNotNewer()
    {
        using var temp = new TemporaryDirectory();
        var pkg = BuildLoaderPackage("1.0.5", ("Loader/AEAssist4.Loader.dll", "dll"u8.ToArray()));

        var status = LoaderSelfUpdater.Inspect(
            pkg,
            temp.Path,
            runningLoaderVersion: "1.0.6",
            requiresReloadForSelectedCore: true);

        Assert.Equal(LoaderUpdateState.UpToDate, status.State);
        Assert.True(status.RequiresReloadForSelectedCore);
    }

    private static LoaderSelfUpdater CreateUpdater(
        string configDir,
        Dictionary<string, byte[]> files,
        bool stripFirstSegment = true)
    {
        var client = new HttpContentClient("AEAssist4.Loader.Tests", new RouteHandler(files, stripFirstSegment));
        return new LoaderSelfUpdater(client, configDir, new UpdateLog(configDir));
    }

    private static UpdateLoaderPackage BuildLoaderPackage(string version, params (string Path, byte[] Bytes)[] files) => new()
    {
        Version = version,
        Files = files
            .Select(item => new UpdateFileEntry
            {
                Path = item.Path,
                Module = "loader",
                Size = item.Bytes.Length,
                Sha256 = Convert.ToHexStringLower(SHA256.HashData(item.Bytes)),
            })
            .ToList(),
    };

    private sealed class RouteHandler : HttpMessageHandler
    {
        private readonly Dictionary<string, byte[]> _files;
        private readonly bool _stripFirstSegment;

        public RouteHandler(Dictionary<string, byte[]> files, bool stripFirstSegment)
        {
            _files = files;
            _stripFirstSegment = stripFirstSegment;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var key = request.RequestUri?.AbsolutePath.TrimStart('/') ?? string.Empty;
            if (_stripFirstSegment)
            {
                var slash = key.IndexOf('/');
                if (slash >= 0)
                    key = key[(slash + 1)..];
            }

            if (!_files.TryGetValue(key, out var bytes))
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
                {
                    RequestMessage = request,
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
}
