using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using AEAssist4.Config;
using AEAssist4.Framework.Log;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Framework;

// 战斗日志打包工具与启动器回归测试：覆盖路径解析、启动器参数拼接、bat 端到端压缩打包（含活跃文件 FileShare.ReadWrite 读写）及本地化键一致性。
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
    public void LaunchPackRecentLogs_FormatsExpectedCommandArguments()
    {
        using var root = new TemporaryDirectory();
        var logDir = Path.Combine(root.Path, "Log");
        var missingRoot = Path.Combine(root.Path, "missing");
        Directory.CreateDirectory(missingRoot);

        var failingLauncher = new CombatLogToolsLauncher(_ => throw new InvalidOperationException("should not run"));
        var missingResult = failingLauncher.LaunchPackRecentLogs(logDir, missingRoot, Path.Combine(missingRoot, "Core"));
        Assert.False(missingResult.Ok);

        var runtimeRoot = Path.Combine(root.Path, "runtime");
        Directory.CreateDirectory(runtimeRoot);
        var scriptPath = Path.Combine(runtimeRoot, "pack-combat-logs.bat");
        File.WriteAllText(scriptPath, "@echo off\r\n");

        ProcessStartInfo? captured = null;
        var launcher = new CombatLogToolsLauncher(psi =>
        {
            captured = psi;
            return new Process();
        });

        var okResult = launcher.LaunchPackRecentLogs(logDir, runtimeRoot, null, count: 10);
        Assert.True(okResult.Ok);
        Assert.NotNull(captured);
        Assert.Equal("cmd.exe", captured.FileName);
        Assert.False(captured.UseShellExecute);
        Assert.True(captured.CreateNoWindow);
        Assert.Contains(scriptPath, captured.Arguments, StringComparison.Ordinal);
        Assert.Contains($"--log-dir \"{logDir}\"", captured.Arguments, StringComparison.Ordinal);
        Assert.Contains("--count 10", captured.Arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("--log-count", captured.Arguments, StringComparison.Ordinal);
        Assert.Contains("--select", captured.Arguments, StringComparison.Ordinal);
        Assert.Contains("--no-pause", captured.Arguments, StringComparison.Ordinal);

        // generalLogCount 与 count 相同时省略 --log-count；不相同时显式透传。
        var equalResult = launcher.LaunchPackRecentLogs(logDir, runtimeRoot, null, count: 12, generalLogCount: 12);
        Assert.True(equalResult.Ok);
        Assert.Contains("--count 12", captured!.Arguments, StringComparison.Ordinal);
        Assert.DoesNotContain("--log-count", captured.Arguments, StringComparison.Ordinal);

        var explicitResult = launcher.LaunchPackRecentLogs(logDir, runtimeRoot, null, count: 12, generalLogCount: 5);
        Assert.True(explicitResult.Ok);
        Assert.Contains("--count 12 --log-count 5", captured.Arguments, StringComparison.Ordinal);
    }

    [Fact]
    public void PackCombatLogsBatch_PacksNewestTenWithFileShareReadWriteAndManifest()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows cmd.exe to execute pack-combat-logs.bat.");
        var scriptPath = LocateRepoPackScript();
        var scriptBytes = File.ReadAllBytes(scriptPath);
        Assert.All(scriptBytes, static b => Assert.True(b <= 0x7F, "pack-combat-logs.bat must remain strictly ASCII-only."));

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

        var (exitCode, stdout, stderr) = RunBatchScript(
            scriptPath,
            $"--log-dir \"{logDir}\" --count 10 --out \"{outZip}\" --no-pause",
            root.Path);

        Assert.True(exitCode == 0, $"Batch exited with {exitCode}. stdout={stdout} stderr={stderr}");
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
    public void PackCombatLogsBatch_AutoDiscoversSiblingLogAndFailsOnEmptyCombats()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows cmd.exe to execute pack-combat-logs.bat.");
        var sourceScript = LocateRepoPackScript();
        using var root = new TemporaryDirectory();

        var pluginRoot = Path.Combine(root.Path, "AEAssist4");
        var coreDir = Path.Combine(pluginRoot, "Core");
        var logDir = Path.Combine(pluginRoot, "Log");
        var combatsDir = Path.Combine(logDir, "combats");
        Directory.CreateDirectory(coreDir);
        Directory.CreateDirectory(combatsDir);

        var copiedScript = Path.Combine(coreDir, "pack-combat-logs.bat");
        File.Copy(sourceScript, copiedScript);
        File.WriteAllText(Path.Combine(combatsDir, "auto-discovered.jsonl"), "{\"ok\":true}\n");

        var (okCode, okOut, okErr) = RunBatchScript(copiedScript, "--count 1 --no-pause", pluginRoot);
        Assert.True(okCode == 0, $"Auto-discovery failed ({okCode}): stdout={okOut} stderr={okErr}");

        var generatedZips = Directory.GetFiles(logDir, "combat-logs-*.zip");
        Assert.Single(generatedZips);
        using (var archive = ZipFile.OpenRead(generatedZips[0]))
        {
            Assert.NotNull(archive.GetEntry("bundle-manifest.json"));
            Assert.NotNull(archive.GetEntry("combats/auto-discovered.jsonl"));
        }

        var emptyLogDir = Path.Combine(root.Path, "EmptyLog");
        Directory.CreateDirectory(Path.Combine(emptyLogDir, "combats"));
        var (failCode, _, failErr) = RunBatchScript(copiedScript, $"--log-dir \"{emptyLogDir}\" --no-pause", pluginRoot);
        Assert.NotEqual(0, failCode);
        Assert.False(string.IsNullOrWhiteSpace(failErr));
    }

    [Fact]
    public void PackCombatLogsBatch_AlsoPacksNewestGeneralLogsWithFileShareReadWrite()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Requires Windows cmd.exe to execute pack-combat-logs.bat.");
        var scriptPath = LocateRepoPackScript();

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

        // 1) 默认 --count 10：同时打包最近 10 场战斗日志与最近 10 份 Log-* 常规日志。
        var defaultZip = Path.Combine(root.Path, "out", "default.zip");
        var (defCode, defOut, defErr) = RunBatchScript(scriptPath, $"--log-dir \"{logDir}\" --count 10 --out \"{defaultZip}\" --no-pause", root.Path);
        Assert.True(defCode == 0, $"Default pack failed ({defCode}): stdout={defOut} stderr={defErr}");
        using (var archive = ZipFile.OpenRead(defaultZip))
        {
            using var manifestDoc = JsonDocument.Parse(archive.GetEntry("bundle-manifest.json")!.Open());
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
                using var reader = new StreamReader(entry.Open(), Encoding.UTF8);
                Assert.Equal(body, reader.ReadToEnd());
            }
        }

        // 2) 显式 --count 5 --log-count 3。
        var customZip = Path.Combine(root.Path, "out", "custom.zip");
        var (cusCode, cusOut, cusErr) = RunBatchScript(scriptPath, $"--log-dir \"{logDir}\" --count 5 --log-count 3 --out \"{customZip}\" --no-pause", root.Path);
        Assert.True(cusCode == 0, $"Custom pack failed ({cusCode}): stdout={cusOut} stderr={cusErr}");
        using (var archive = ZipFile.OpenRead(customZip))
        {
            using var manifestDoc = JsonDocument.Parse(archive.GetEntry("bundle-manifest.json")!.Open());
            Assert.Equal(5, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(3, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.Equal(5, archive.Entries.Count(static e => e.FullName.StartsWith("combats/", StringComparison.Ordinal)));
            Assert.Equal(3, archive.Entries.Count(static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal)));
        }

        // 3) 显式 --count 5 --log-count 0：只打包战斗日志。
        var zeroZip = Path.Combine(root.Path, "out", "zero.zip");
        var (zeroCode, zeroOut, zeroErr) = RunBatchScript(scriptPath, $"--log-dir \"{logDir}\" --count 5 --log-count 0 --out \"{zeroZip}\" --no-pause", root.Path);
        Assert.True(zeroCode == 0, $"Zero general pack failed ({zeroCode}): stdout={zeroOut} stderr={zeroErr}");
        using (var archive = ZipFile.OpenRead(zeroZip))
        {
            using var manifestDoc = JsonDocument.Parse(archive.GetEntry("bundle-manifest.json")!.Open());
            Assert.Equal(5, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(0, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.DoesNotContain(archive.Entries, static e => e.FullName.StartsWith("logs/", StringComparison.Ordinal));
        }

        // 4) 无 combats/ 目录但存在 Log-*.log 时仍可成功打包。
        var generalOnlyDir = Path.Combine(root.Path, "GeneralOnly");
        Directory.CreateDirectory(generalOnlyDir);
        File.WriteAllText(Path.Combine(generalOnlyDir, "Log-only.log"), "hello\n", new UTF8Encoding(false));
        var onlyZip = Path.Combine(root.Path, "out", "only.zip");
        var (onlyCode, onlyOut, onlyErr) = RunBatchScript(scriptPath, $"--log-dir \"{generalOnlyDir}\" --count 5 --out \"{onlyZip}\" --no-pause", root.Path);
        Assert.True(onlyCode == 0, $"General-only pack failed ({onlyCode}): stdout={onlyOut} stderr={onlyErr}");
        using (var archive = ZipFile.OpenRead(onlyZip))
        {
            using var manifestDoc = JsonDocument.Parse(archive.GetEntry("bundle-manifest.json")!.Open());
            Assert.Equal(0, manifestDoc.RootElement.GetProperty("count").GetInt32());
            Assert.Equal(1, manifestDoc.RootElement.GetProperty("generalLogCount").GetInt32());
            Assert.NotNull(archive.GetEntry("logs/Log-only.log"));
        }
    }

    [Fact]
    public void LocResources_ContainMatchingCombatLogKeysAndPlaceholders()
    {
        string[] requiredKeys =
        [
            "config.combat_log_section",
            "config.combat_log_hint",
            "config.combat_log_open_dir",
            "config.combat_log_pack_recent",
            "config.combat_log_action_failed",
            "command.ae_help",
            "command.ae_usage",
            "command.log_usage",
            "command.log_pack_started",
        ];

        using var zhDoc = LoadEmbeddedLocJson("zh-cn.json");
        using var enDoc = LoadEmbeddedLocJson("en.json");

        foreach (var key in requiredKeys)
        {
            var zhVal = zhDoc.RootElement.GetProperty(key).GetString();
            var enVal = enDoc.RootElement.GetProperty(key).GetString();
            Assert.False(string.IsNullOrWhiteSpace(zhVal), $"zh-cn.json key '{key}' must be non-empty.");
            Assert.False(string.IsNullOrWhiteSpace(enVal), $"en.json key '{key}' must be non-empty.");
        }

        Assert.Contains("{0}", zhDoc.RootElement.GetProperty("config.combat_log_action_failed").GetString(), StringComparison.Ordinal);
        Assert.Contains("{0}", enDoc.RootElement.GetProperty("config.combat_log_action_failed").GetString(), StringComparison.Ordinal);
        Assert.Contains("{0}", zhDoc.RootElement.GetProperty("command.log_pack_started").GetString(), StringComparison.Ordinal);
        Assert.Contains("{1}", zhDoc.RootElement.GetProperty("command.log_pack_started").GetString(), StringComparison.Ordinal);
        Assert.Contains("{0}", enDoc.RootElement.GetProperty("command.log_pack_started").GetString(), StringComparison.Ordinal);
        Assert.Contains("{1}", enDoc.RootElement.GetProperty("command.log_pack_started").GetString(), StringComparison.Ordinal);
        Assert.Contains("log", zhDoc.RootElement.GetProperty("command.ae_help").GetString(), StringComparison.Ordinal);
        Assert.Contains("log", enDoc.RootElement.GetProperty("command.ae_help").GetString(), StringComparison.Ordinal);
        Assert.Contains("log", zhDoc.RootElement.GetProperty("command.ae_usage").GetString(), StringComparison.Ordinal);
        Assert.Contains("log", enDoc.RootElement.GetProperty("command.ae_usage").GetString(), StringComparison.Ordinal);
    }

    private static JsonDocument LoadEmbeddedLocJson(string fileName)
    {
        var assembly = typeof(ResourcePaths).Assembly;
        using var stream = assembly.GetManifestResourceStream(ResourcePaths.LocPrefix + fileName)
            ?? throw new InvalidOperationException($"Missing embedded localization resource '{fileName}'.");
        return JsonDocument.Parse(stream);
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

    private static (int ExitCode, string Stdout, string Stderr) RunBatchScript(string scriptPath, string args, string workingDir)
    {
        var psi = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"\"{scriptPath}\" {args}\"",
            WorkingDirectory = workingDir,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var proc = Process.Start(psi) ?? throw new InvalidOperationException("Failed to start cmd.exe.");
        var stdoutTask = proc.StandardOutput.ReadToEndAsync();
        var stderrTask = proc.StandardError.ReadToEndAsync();
        Assert.True(proc.WaitForExit(30_000), "pack-combat-logs.bat timed out.");
        return (proc.ExitCode, stdoutTask.GetAwaiter().GetResult(), stderrTask.GetAwaiter().GetResult());
    }
}
