using System.Diagnostics;
using AEAssist4.Framework.Di;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.Log;

// 战斗日志工具启动器：打开日志目录及定位/调用 pack-combat-logs.bat 打包近期战斗日志。
[Service]
public sealed class CombatLogToolsLauncher
{
    private const string PackScriptFileName = "pack-combat-logs.bat";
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

        var scriptPath = ResolvePackScriptPath(runtimeRoot, coreDir);
        if (scriptPath is null)
            return (false, "pack-combat-logs.bat not found.");

        var effectiveCount = count > 0 ? count : 10;
        var logCountArg = generalLogCount is { } explicitLogCount && explicitLogCount >= 0 && explicitLogCount != effectiveCount
            ? $" --log-count {explicitLogCount}"
            : string.Empty;
        try
        {
            Directory.CreateDirectory(logDir);
            var arguments = $"/c \"\"{scriptPath}\" --log-dir \"{logDir}\" --count {effectiveCount}{logCountArg} --select --no-pause\"";
            using var process = _startProcess(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
            });

            if (process is null)
                return (false, "Failed to start pack-combat-logs process.");

            return (true, null);
        }
        catch (Exception ex)
        {
            return (false, ex.Message);
        }
    }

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
