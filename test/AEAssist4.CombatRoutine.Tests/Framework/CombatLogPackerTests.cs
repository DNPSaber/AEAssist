using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Log;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Framework;

// 战斗日志打包工具与启动器回归测试：覆盖路径解析、纯托管 ZipArchive 流式打包（含活跃文件 FileShare.ReadWrite 读写）、
// 资源管理器定位调用及离线脚本 ASCII 静态校验。
public sealed class CombatLogPackerTests
{
    [Fact]
    public void ResolvePackScriptPath_PrefersRuntimeRootThenCoreThenDevTools()
    {
        using var root = new TemporaryDirectory();

        var prodRoot = Path.Combine(root.Path, "prod");
        var prodCore = Path.Combine(prodRoot, "Core");
        Directory.CreateDirectory(prodCore);
        var prodCoreScript = Path.Combine(prodCore, "pack-combat-logs.bat");
        File.WriteAllText(prodCoreScript, "@echo off\r\n");

        // 仅 Core/ 下存在脚本时返回 Core/pack-combat-logs.bat。
        Assert.Equal(Path.GetFullPath(prodCoreScript), CombatLogToolsLauncher.ResolvePackScriptPath(prodRoot, prodCore));

        // 运行时根目录也存在脚本时优先返回根目录脚本。
        var prodRootScript = Path.Combine(prodRoot, "pack-combat-logs.bat");
        File.WriteAllText(prodRootScript, "@echo off\r\n");
        Assert.Equal(Path.GetFullPath(prodRootScript), CombatLogToolsLauncher.ResolvePackScriptPath(prodRoot, prodCore));

        // 开发布局 Output/<Cfg>/AEAssist4 向上回溯定位 tools/pack-combat-logs.bat。
        var devRepo = Path.Combine(root.Path, "devrepo");
        var devToolsScript = Path.Combine(devRepo, "tools", "pack-combat-logs.bat");
        var devRuntimeRoot = Path.Combine(devRepo, "Output", "Debug", "AEAssist4");
        var devCoreDir = Path.Combine(devRuntimeRoot, "Core");
        Directory.CreateDirectory(Path.GetDirectoryName(devToolsScript)!);
        Directory.CreateDirectory(devCoreDir);
        File.WriteAllText(devToolsScript, "@echo off\r\n");

        Assert.Equal(Path.GetFullPath(devToolsScript), CombatLogToolsLauncher.ResolvePackScriptPath(devRuntimeRoot, devCoreDir));

        // 无可用脚本时返回 null。
        var emptyDir = Path.Combine(root.Path, "empty");
        Directory.CreateDirectory(emptyDir);
        Assert.Null(CombatLogToolsLauncher.ResolvePackScriptPath(emptyDir, Path.Combine(emptyDir, "Core")));
    }

    [Fact]
    public void OpenLogDirectory_CreatesDirectoryAndStartsShellExecute()
    {
        using var root = new TemporaryDirectory();
        ProcessStartInfo? captured = null;
        var launcher = new CombatLogToolsLauncher(psi =>
        {
            captured = psi;
            return null;
        });

        var emptyResult = launcher.OpenLogDirectory("   ");
        Assert.False(emptyResult.Ok);
        Assert.False(string.IsNullOrWhiteSpace(emptyResult.Error));

        var targetDir = Path.Combine(root.Path, "nested", "Log");
        var okResult = launcher.OpenLogDirectory(targetDir);
        Assert.True(okResult.Ok);
        Assert.Null(okResult.Error);
        Assert.True(Directory.Exists(targetDir));
        Assert.NotNull(captured);
        Assert.Equal(targetDir, captured.FileName);
        Assert.True(captured.UseShellExecute);
    }

    [Fact]
    public void LaunchPackRecentLogs_PacksArchiveAndLocatesInExplorer()
    {
        using var root = new TemporaryDirectory();
        var logDir = Path.Combine(root.Path, "Log");
        var combatsDir = Path.Combine(logDir, "combats");
        Directory.CreateDirectory(combatsDir);

        var failingLauncher = new CombatLogToolsLauncher(_ => throw new InvalidOperationException("should not run"));
        var emptyResult = failingLauncher.LaunchPackRecentLogs(logDir, null, null);
        Assert.False(emptyResult.Ok);

        File.WriteAllText(Path.Combine(combatsDir, "fight-01.jsonl"), "{\"ok\":true}\n", new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(logDir, "Log-2026020101.log"), "hello\n", new UTF8Encoding(false));

        ProcessStartInfo? captured = null;
        var launcher = new CombatLogToolsLauncher(psi =>
        {
            captured = psi;
            return new Process();
        });

        var okResult = launcher.LaunchPackRecentLogs(logDir, null, null, count: 10);
        Assert.True(okResult.Ok, okResult.Error);
        Assert.NotNull(captured);
        Assert.Equal("explorer.exe", captured.FileName);
        Assert.False(captured.UseShellExecute);
        Assert.Equal(string.Empty, captured.Arguments);
        Assert.Equal(2, captured.ArgumentList.Count);
        Assert.Equal("/select,", captured.ArgumentList[0]);
        var zipPath = captured.ArgumentList[1];
        Assert.True(File.Exists(zipPath), $"Expected packed archive at {zipPath}");

        using (var archive = ZipFile.OpenRead(zipPath))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(1, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(1, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
        }

        // generalLogCount = 0 时跳过常规日志。
        var onlyCombatResult = launcher.LaunchPackRecentLogs(logDir, null, null, count: 12, generalLogCount: 0);
        Assert.True(onlyCombatResult.Ok, onlyCombatResult.Error);
        using (var archive = ZipFile.OpenRead(captured.ArgumentList[1]))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(1, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(0, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.DoesNotContain(archive.Entries, static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal));
        }
    }

    [Fact]
    public void OfflinePackCombatLogsScriptRemainsAsciiOnly()
    {
        var scriptPath = LocateRepoPackScript();
        var scriptBytes = File.ReadAllBytes(scriptPath);
        Assert.All(scriptBytes, static b => Assert.True(b <= 0x7F, "pack-combat-logs.bat must remain strictly ASCII-only."));
    }

    [Fact]
    public void PackRecentLogs_PacksNewestTenWithFileShareReadWriteAndManifest()
    {
        using var root = new TemporaryDirectory();
        var logDir = Path.Combine(root.Path, "Log");
        var combatsDir = Path.Combine(logDir, "combats");
        Directory.CreateDirectory(combatsDir);

        var baseTime = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);
        var expectedContentByName = new Dictionary<string, string>(StringComparer.Ordinal);
        long expectedTenTotalBytes = 0;

        // 构造 12 个场次日志，确保仅打包最新的 10 个（fight-03 .. fight-12）。
        for (var i = 1; i <= 12; i++)
        {
            var fileName = $"fight-{i:D2}.jsonl";
            var filePath = Path.Combine(combatsDir, fileName);
            var sb = new StringBuilder();
            for (var line = 0; line < 80; line++)
                sb.Append("{\"seq\":").Append(line).Append(",\"fight\":").Append(i).Append(",\"action\":\"HeavyShot\",\"damage\":12345}\n");
            var content = sb.ToString();
            File.WriteAllText(filePath, content, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.SetLastWriteTimeUtc(filePath, baseTime.AddMinutes(i));

            if (i >= 3)
            {
                expectedContentByName[fileName] = content;
                expectedTenTotalBytes += Encoding.UTF8.GetByteCount(content);
            }
        }

        var outZip = Path.Combine(root.Path, "out", "packed-logs.zip");
        var newestFile = Path.Combine(combatsDir, "fight-12.jsonl");

        // 模拟战斗进行中：以 FileShare.ReadWrite 持住最新日志文件句柄不放。
        using var activeFightLock = new FileStream(newestFile, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        var result = CombatLogToolsLauncher.PackRecentLogs(logDir, count: 10, outputZipPath: outZip);

        Assert.True(result.Ok, result.Error);
        Assert.Equal(Path.GetFullPath(outZip), result.ZipPath);
        Assert.Equal(10, result.CombatLogCount);
        Assert.Equal(0, result.GeneralLogCount);
        Assert.True(File.Exists(outZip), $"Expected zip at {outZip}");
        Assert.True(new FileInfo(outZip).Length < expectedTenTotalBytes, "Expected zip output to be smaller than raw payload.");

        using var archive = ZipFile.OpenRead(outZip);
        var manifestEntry = archive.GetEntry("bundle-manifest.json");
        Assert.NotNull(manifestEntry);

        using (var manifestStream = manifestEntry.Open())
        using (var manifestDoc = JsonDocument.Parse(manifestStream))
        {
            var rootElem = manifestDoc.RootElement;
            Assert.True(DateTimeOffset.TryParse(rootElem.GetProperty("packedAtUtc").GetString(), out _));
            Assert.Equal(10, rootElem.GetProperty("count").GetInt32());
            var level = rootElem.GetProperty("compressionLevel").GetString();
            Assert.True(level is "Optimal" or "SmallestSize", $"Unexpected compressionLevel: {level}");

            var manifestFiles = rootElem.GetProperty("files");
            Assert.Equal(10, manifestFiles.GetArrayLength());

            var manifestNames = new List<string>();
            foreach (var item in manifestFiles.EnumerateArray())
            {
                var name = item.GetProperty("name").GetString()!;
                manifestNames.Add(name);
                Assert.True(expectedContentByName.TryGetValue(name, out var expectedBody), $"Unexpected file in manifest: {name}");
                Assert.Equal(Encoding.UTF8.GetByteCount(expectedBody), item.GetProperty("size").GetInt64());
                Assert.True(DateTimeOffset.TryParse(item.GetProperty("lastWriteTimeUtc").GetString(), out _));
            }

            // 按最新修改时间倒序，首项应为 fight-12.jsonl，末项为 fight-03.jsonl。
            Assert.Equal("fight-12.jsonl", manifestNames[0]);
            Assert.Equal("fight-03.jsonl", manifestNames[^1]);
        }

        var combatEntries = archive.Entries
            .Where(static e => e.FullName.StartsWith("combats/", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(10, combatEntries.Count);
        Assert.DoesNotContain(combatEntries, static e => e.Name is "fight-01.jsonl" or "fight-02.jsonl");

        foreach (var entry in combatEntries)
        {
            Assert.True(expectedContentByName.TryGetValue(entry.Name, out var expectedBody));
            using var entryStream = entry.Open();
            using var reader = new StreamReader(entryStream, Encoding.UTF8);
            var actualBody = reader.ReadToEnd();
            Assert.Equal(expectedBody, actualBody);
        }
    }

    [Fact]
    public void PackRecentLogs_AlsoPacksNewestGeneralLogsFiltersArtifactsAndHandlesGeneralOnly()
    {
        using var root = new TemporaryDirectory();
        var logDir = Path.Combine(root.Path, "Log");
        var combatsDir = Path.Combine(logDir, "combats");
        Directory.CreateDirectory(combatsDir);

        var baseTime = new DateTime(2026, 2, 1, 12, 0, 0, DateTimeKind.Utc);
        var expectedGeneral = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i <= 12; i++)
        {
            var fightPath = Path.Combine(combatsDir, $"fight-{i:D2}.jsonl");
            File.WriteAllText(fightPath, $"{{\"i\":{i}}}\n", new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(fightPath, baseTime.AddMinutes(i));

            var generalName = $"Log-20260201{i:D2}.log";
            var generalPath = Path.Combine(logDir, generalName);
            var generalBody = $"2026-02-01 12:{i:D2}:00.000 | INF | general log {i}\n";
            File.WriteAllText(generalPath, generalBody, new UTF8Encoding(false));
            File.SetLastWriteTimeUtc(generalPath, baseTime.AddMinutes(i));
            if (i >= 3)
                expectedGeneral[generalName] = generalBody;
        }

        // 无关文件（Error-*.log、历史 zip、tmp 文件）不应进入 logs/。
        File.WriteAllText(Path.Combine(logDir, "Error-2026020101.log"), "err\n");
        File.WriteAllText(Path.Combine(logDir, "combat-logs-old.zip"), "zip");
        File.WriteAllText(Path.Combine(logDir, "Log-2026020199.log.tmp-123"), "tmp");

        var newestGeneral = Path.Combine(logDir, "Log-2026020112.log");
        using var activeLogLock = new FileStream(newestGeneral, FileMode.Open, FileAccess.ReadWrite, FileShare.ReadWrite);

        // 1) 默认 count = 10：同时打包最近 10 场战斗日志与最近 10 份 Log-* 常规日志。
        var defaultZip = Path.Combine(root.Path, "out", "default.zip");
        var defResult = CombatLogToolsLauncher.PackRecentLogs(logDir, count: 10, outputZipPath: defaultZip);
        Assert.True(defResult.Ok, defResult.Error);
        using (var archive = ZipFile.OpenRead(defaultZip))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(10, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(10, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.Equal(10, manifestDoc.RootElement.GetProperty("generalLogs").GetArrayLength());

            var logEntries = archive.Entries.Where(static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal)).ToList();
            Assert.Equal(10, logEntries.Count);
            Assert.DoesNotContain(logEntries, static e => e.Name is "Log-2026020101.log" or "Log-2026020102.log" or "Error-2026020101.log");
            Assert.DoesNotContain(archive.Entries, static e => e.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) || e.Name.Contains(".tmp-", StringComparison.Ordinal));
            foreach (var entry in logEntries)
            {
                Assert.True(expectedGeneral.TryGetValue(entry.Name, out var body));
                using var entryStream = entry.Open();
                using var reader = new StreamReader(entryStream, Encoding.UTF8);
                Assert.Equal(body, reader.ReadToEnd());
            }
        }

        // 2) 显式 count = 5, generalLogCount = 3。
        var customZip = Path.Combine(root.Path, "out", "custom.zip");
        var cusResult = CombatLogToolsLauncher.PackRecentLogs(logDir, count: 5, generalLogCount: 3, outputZipPath: customZip);
        Assert.True(cusResult.Ok, cusResult.Error);
        using (var archive = ZipFile.OpenRead(customZip))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(5, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(3, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.Equal(5, archive.Entries.Count(static e => e.FullName.StartsWith("combats/", StringComparison.Ordinal)));
            Assert.Equal(3, archive.Entries.Count(static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal)));
        }

        // 3) 显式 count = 5, generalLogCount = 0：只打包战斗日志。
        var zeroZip = Path.Combine(root.Path, "out", "zero.zip");
        var zeroResult = CombatLogToolsLauncher.PackRecentLogs(logDir, count: 5, generalLogCount: 0, outputZipPath: zeroZip);
        Assert.True(zeroResult.Ok, zeroResult.Error);
        using (var archive = ZipFile.OpenRead(zeroZip))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(5, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(0, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.DoesNotContain(archive.Entries, static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal));
        }

        // 4) 无 combats/ 目录但存在 Log-*.log 时仍可成功打包。
        var generalOnlyDir = Path.Combine(root.Path, "GeneralOnly");
        Directory.CreateDirectory(generalOnlyDir);
        File.WriteAllText(Path.Combine(generalOnlyDir, "Log-only.log"), "hello\n", new UTF8Encoding(false));
        var onlyZip = Path.Combine(root.Path, "out", "only.zip");
        var onlyResult = CombatLogToolsLauncher.PackRecentLogs(generalOnlyDir, count: 5, outputZipPath: onlyZip);
        Assert.True(onlyResult.Ok, onlyResult.Error);
        using (var archive = ZipFile.OpenRead(onlyZip))
        {
            using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
            using var manifestDoc = JsonDocument.Parse(manifestStream);
            Assert.Equal(0, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(1, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.NotNull(archive.GetEntry("logs/Log-only.log"));
            Assert.False(string.IsNullOrWhiteSpace(manifestDoc.RootElement.GetProperty("coreVersion").GetString()));
            Assert.False(string.IsNullOrWhiteSpace(manifestDoc.RootElement.GetProperty("versionNumber").GetString()));
            Assert.True(manifestDoc.RootElement.TryGetProperty("isDebug", out var isDebugElem)
                && isDebugElem.ValueKind is JsonValueKind.True or JsonValueKind.False);
        }

        // 5) 空目录应明确失败。
        var emptyLogDir = Path.Combine(root.Path, "EmptyLog");
        Directory.CreateDirectory(Path.Combine(emptyLogDir, "combats"));
        var emptyResult = CombatLogToolsLauncher.PackRecentLogs(emptyLogDir);
        Assert.False(emptyResult.Ok);
        Assert.False(string.IsNullOrWhiteSpace(emptyResult.Error));
    }

    private static string LocateRepoPackScript()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "tools", "pack-combat-logs.bat");
            if (File.Exists(candidate))
                return candidate;
            dir = dir.Parent;
        }

        throw new FileNotFoundException("Could not locate tools/pack-combat-logs.bat from test output directory.");
    }

    [Fact]
    public void LaunchPackRecentLogs_WritesVersionPackAndRedactedOverrideMetadata()
    {
        using var root = new TemporaryDirectory();
        var runtimeRoot = Path.Combine(root.Path, "runtime");
        var officialPackDir = Path.Combine(runtimeRoot, "Packs", "_official");
        var logDir = Path.Combine(root.Path, "Log");
        Directory.CreateDirectory(officialPackDir);
        Directory.CreateDirectory(logDir);

        File.WriteAllText(
            Path.Combine(officialPackDir, "pack.json"),
            "{\"schemaVersion\":2,\"packId\":\"_official\",\"version\":\"2.3.4\"}\n",
            new UTF8Encoding(false));
        File.WriteAllText(Path.Combine(logDir, "Log-2027010101.log"), "line1\n", new UTF8Encoding(false));

        var config = new Configuration();
        config.Mechanics.CustomDutiesDirectory = @"C:\Users\SecretUser\AppData\Roaming\XIVLauncher\pluginConfigs\AEAssist4\CustomDuties\EnuoHector-1.8.1.0\duties\";
        config.DutyFlow.CustomFlowsDirectory = @"C:\Users\SecretUser\Flows\MyRoutes";
        var versionInfo = new CoreVersionInfo(
            DisplayText: "v1.8.5 · 2026-12-31",
            VersionNumber: "1.8.5",
            IsDebug: false,
            BuildDate: "2026-12-31",
            GitCommit: "6b42933a1");

        ProcessStartInfo? captured = null;
        var launcher = new CombatLogToolsLauncher(
            psi =>
            {
                captured = psi;
                return new Process();
            },
            versionInfo,
            config);

        var ok = launcher.LaunchPackRecentLogs(logDir, runtimeRoot, coreDir: null, count: 5);
        Assert.True(ok.Ok, ok.Error);
        Assert.NotNull(captured);

        using var archive = ZipFile.OpenRead(captured.ArgumentList[1]);
        using var manifestStream = archive.GetEntry("bundle-manifest.json")!.Open();
        var rawManifest = new StreamReader(manifestStream, Encoding.UTF8).ReadToEnd();
        Assert.DoesNotContain("SecretUser", rawManifest, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(@"C:\", rawManifest, StringComparison.OrdinalIgnoreCase);

        using var manifestDoc = JsonDocument.Parse(rawManifest);
        var elem = manifestDoc.RootElement;
        Assert.Equal("v1.8.5 · 2026-12-31", elem.GetProperty("coreVersion").GetString());
        Assert.Equal("1.8.5", elem.GetProperty("versionNumber").GetString());
        Assert.False(elem.GetProperty("isDebug").GetBoolean());
        Assert.Equal("2026-12-31", elem.GetProperty("buildDate").GetString());
        Assert.Equal("6b42933a1", elem.GetProperty("gitCommit").GetString());
        Assert.Equal("2.3.4", elem.GetProperty("officialPackVersion").GetString());
        Assert.True(elem.GetProperty("hasCustomDutiesOverride").GetBoolean());
        Assert.Equal("EnuoHector-1.8.1.0/duties", elem.GetProperty("customDutiesOverrideName").GetString());
        Assert.True(elem.GetProperty("hasCustomFlowsOverride").GetBoolean());
        Assert.Equal("Flows/MyRoutes", elem.GetProperty("customFlowsOverrideName").GetString());
    }

    [Fact]
    public void CoreLogger_WritesVersionHeaderOnlyOnNewEmptyLogFile()
    {
        using var dir = new TemporaryDirectory();
        var header = new CoreVersionInfo("v1.8.5 Debug · 2026-12-31", "1.8.5", true, "2026-12-31", "abcdef123")
            .FormatLogHeader("2027-01-01T05:59:00Z");

        try
        {
            CoreLogger.Initialize(dir.Path, enableFileSinks: true, fileHeader: header);
            CoreLogger.Info("first-entry");
            CoreLogger.Shutdown();

            // 同小时再次初始化写入，应追加正文而不在文件中段重复插入版本头。
            CoreLogger.Initialize(dir.Path, enableFileSinks: true, fileHeader: header);
            CoreLogger.Info("second-entry");
            CoreLogger.Shutdown();

            var logFile = Assert.Single(Directory.GetFiles(dir.Path, "Log-*.log"));
            var lines = File.ReadAllLines(logFile, Encoding.UTF8);
            Assert.NotEmpty(lines);
            Assert.Equal(header, lines[0]);
            Assert.Single(lines, l => l == header);
            Assert.Contains(lines, l => l.Contains("first-entry", StringComparison.Ordinal));
            Assert.Contains(lines, l => l.Contains("second-entry", StringComparison.Ordinal));
        }
        finally
        {
            CoreLogger.Shutdown();
        }
    }
}
