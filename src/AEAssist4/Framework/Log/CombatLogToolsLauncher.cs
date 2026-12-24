using System.Diagnostics;
using System.Globalization;
using AEAssist4.Framework.Di;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.Log;

// 战斗日志工具启动器：打开日志目录及定位/调用 pack-combat-logs.bat 打包近期战斗日志。
[Service]
public sealed class CombatLogToolsLauncher
{
    private const string PackScriptFileName = "pack-combat-logs.bat";
    private const string EmbeddedPowerShellBootstrap =
        "$raw = [System.IO.File]::ReadAllText($env:AE_SELF_PATH, [System.Text.Encoding]::UTF8); "
        + "$marker = '___POWERSHELL_' + 'SCRIPT___'; "
        + "$idx = $raw.LastIndexOf($marker, [System.StringComparison]::Ordinal); "
        + "if ($idx -lt 0) { throw 'Embedded script marker not found.' }; "
        + "$code = $raw.Substring($idx + $marker.Length); "
        + "& ([scriptblock]::Create($code))";
    private readonly Func<ProcessStartInfo, Process?> _startProcess;

    [ActivatorUtilitiesConstructor]
    public CombatLogToolsLauncher()
        : this(static psi => Process.Start(psi))
    {
    }

    internal CombatLogToolsLauncher(Func<ProcessStartInfo, Process?> startProcess)
    {
        _startProcess = startProcess ?? throw new ArgumentNullException(nameof(startProcess));
    }

    public (bool Ok, string? Error) OpenLogDirectory(string logDir)
    {
        if (string.IsNullOrWhiteSpace(logDir))
            return (false, "Log directory is empty.");

        try
        {
            Directory.CreateDirectory(logDir);
            using var _ = _startProcess(new ProcessStartInfo
            {
                FileName = logDir,
                UseShellExecute = true,
            });
            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    public static string? ResolvePackScriptPath(string? runtimeRoot, string? coreDir)
    {
        if (!string.IsNullOrWhiteSpace(runtimeRoot))
        {
            var directRuntime = Path.Combine(runtimeRoot, PackScriptFileName);
            if (File.Exists(directRuntime))
                return Path.GetFullPath(directRuntime);
        }

        if (!string.IsNullOrWhiteSpace(coreDir))
        {
            var directCore = Path.Combine(coreDir, PackScriptFileName);
            if (File.Exists(directCore))
                return Path.GetFullPath(directCore);
        }

        return SearchToolsInParents(runtimeRoot) ?? SearchToolsInParents(coreDir);
    }

    public (bool Ok, string? Error) LaunchPackRecentLogs(
        string logDir,
        string? runtimeRoot,
        string? coreDir,
        int count = 10,
        int? generalLogCount = null)
    {
        if (string.IsNullOrWhiteSpace(logDir))
            return (false, "Log directory is empty.");

        if (ContainsInvalidControlChars(logDir))
            return (false, "Log directory contains invalid control characters.");

        var scriptPath = ResolvePackScriptPath(runtimeRoot, coreDir);
        if (scriptPath is null)
            return (false, "pack-combat-logs.bat not found.");

        if (ContainsInvalidControlChars(scriptPath))
            return (false, "Pack script path contains invalid control characters.");

        var effectiveCount = count > 0 ? count : 10;
        var args = new List<string>(8)
        {
            "--log-dir",
            logDir,
            "--count",
            effectiveCount.ToString(CultureInfo.InvariantCulture),
        };
        if (generalLogCount is { } explicitLogCount && explicitLogCount >= 0 && explicitLogCount != effectiveCount)
        {
            args.Add("--log-count");
            args.Add(explicitLogCount.ToString(CultureInfo.InvariantCulture));
        }
        args.Add("--select");
        args.Add("--no-pause");

        try
        {
            Directory.CreateDirectory(logDir);
            // 直接拉起 PowerShell 并经环境变量透传参数，彻底绕开 cmd.exe /c 的元字符解释与命令注入面。
            var psi = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-ExecutionPolicy");
            psi.ArgumentList.Add("Bypass");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add(EmbeddedPowerShellBootstrap);

            psi.Environment["AE_SELF_PATH"] = scriptPath;
            var scriptDir = Path.GetDirectoryName(scriptPath);
            if (!string.IsNullOrEmpty(scriptDir))
                psi.Environment["AE_SCRIPT_DIR"] = Path.TrimEndingDirectorySeparator(scriptDir) + Path.DirectorySeparatorChar;
            psi.Environment["AE_ARGC"] = args.Count.ToString(CultureInfo.InvariantCulture);
            for (var i = 0; i < args.Count; i++)
                psi.Environment[$"AE_ARG_{i}"] = args[i];

            using var process = _startProcess(psi);
            if (process is null)
                return (false, "Failed to start pack-combat-logs process.");

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

    private static bool ContainsInvalidControlChars(string value)
        => value.IndexOfAny(['\0', '\r', '\n']) >= 0;

    private static string? SearchToolsInParents(string? startDirectory)
    {
        if (string.IsNullOrWhiteSpace(startDirectory))
            return null;

        DirectoryInfo? current;
        try
        {
            current = new DirectoryInfo(Path.GetFullPath(startDirectory));
        }
        catch (Exception)
        {
            return null;
        }

        var sawBuildOutputDir = false;
        while (current is not null)
        {
            if (sawBuildOutputDir)
            {
                var candidate = Path.Combine(current.FullName, "tools", PackScriptFileName);
                if (File.Exists(candidate))
                    return Path.GetFullPath(candidate);
            }

            if (string.Equals(current.Name, "Output", StringComparison.OrdinalIgnoreCase)
                || string.Equals(current.Name, "bin", StringComparison.OrdinalIgnoreCase))
            {
                sawBuildOutputDir = true;
            }

            current = current.Parent;
        }

        return null;
    }
}
