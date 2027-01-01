using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;

namespace AEAssist4.DutyFlow;

/// <summary>Studio 编辑器启动结果。</summary>
public readonly record struct DutyFlowStudioLaunchResult(bool Succeeded, string ErrorMessage);

/// <summary>
/// 一键启动 AEAssist4.Studio 可视化流程编辑器（同步 <see cref="Process.Start(ProcessStartInfo)"/>，零后台线程）。
/// 若本地回环端口 39480 已在监听，直接用系统默认浏览器打开对应流程页面。
/// </summary>
[Service]
public sealed class DutyFlowStudioLauncher
{
    /// <summary>Studio 默认本地回环端口。</summary>
    public const int DefaultStudioPort = 39480;

    private readonly RuntimePathLayout? _pathLayout;
    private readonly StudioToolsService? _studioTools;

    /// <summary>构造编辑器启动器。</summary>
    public DutyFlowStudioLauncher(RuntimePathLayout? pathLayout = null, StudioToolsService? studioTools = null)
    {
        _pathLayout = pathLayout;
        _studioTools = studioTools;
    }

    /// <summary>探测可执行入口或复用运行中的 Studio 并以 Packs 布局（用户可写 + 可选内置只读）打开目标副本流程。</summary>
    public DutyFlowStudioLaunchResult Launch(
        string? packsDir,
        string? bundledPacksDir,
        string? logsDir,
        string? acrDir,
        string? uiLanguage,
        string? openDutyKeyOrTerritoryId,
        string? userAcrDir = null,
        bool openLatestReplay = false)
    {
        try
        {
            if (IsLoopbackPortListening(DefaultStudioPort))
            {
                var url = BuildStudioUrl(DefaultStudioPort, openDutyKeyOrTerritoryId, openLatestReplay);
                using var _ = Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return new DutyFlowStudioLaunchResult(true, string.Empty);
            }

            var candidate = ResolveLauncherCandidate();
            if (candidate is null)
            {
                var msg = "AEAssist4.Studio executable was not found. Download Studio Tools in Settings.";
                CoreLogger.Warning(msg);
                return new DutyFlowStudioLaunchResult(false, msg);
            }

            ProcessStartInfo startInfo;
            if (candidate.Value.IsDll)
            {
                var launchCmd = DotnetHostResolver.ResolveLaunchCommand(candidate.Value.Path);
                if (!launchCmd.Found)
                {
                    var msg = launchCmd.ErrorMessage ?? "No .NET runtime found to launch AEAssist4.Studio.";
                    CoreLogger.Warning(msg);
                    return new DutyFlowStudioLaunchResult(false, msg);
                }

                startInfo = DotnetHostResolver.CreateProcessStartInfo(
                    launchCmd,
                    Path.GetDirectoryName(candidate.Value.Path) ?? string.Empty);
            }
            else
            {
                startInfo = new ProcessStartInfo
                {
                    FileName = candidate.Value.Path,
                    WorkingDirectory = Path.GetDirectoryName(candidate.Value.Path) ?? string.Empty,
                    UseShellExecute = true
                };
            }

            AppendStudioArguments(
                startInfo.ArgumentList,
                packsDir,
                bundledPacksDir,
                logsDir,
                acrDir,
                uiLanguage,
                openDutyKeyOrTerritoryId,
                userAcrDir,
                _pathLayout?.StudioWorkspaceDirectory,
                openLatestReplay);
            using var proc = Process.Start(startInfo);
            return new DutyFlowStudioLaunchResult(true, string.Empty);
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to launch AEAssist4.Studio: {ex.Message}");
            return new DutyFlowStudioLaunchResult(false, ex.Message);
        }
    }

    /// <summary>构建直达 Flow 标签页与目标副本的浏览器地址。</summary>
    internal static string BuildStudioUrl(int port, string? openDuty, bool openLatestReplay = false)
    {
        if (openLatestReplay)
            return $"http://127.0.0.1:{port}/#tab=replay&latest=1";

        if (string.IsNullOrWhiteSpace(openDuty))
            return $"http://127.0.0.1:{port}/#tab=flow";

        return $"http://127.0.0.1:{port}/#tab=flow&duty={Uri.EscapeDataString(openDuty.Trim())}";
    }

    /// <summary>按约定拼装 Studio CLI 的工作区与 Packs 布局参数（可写工作区 + 只读 Packs 基线）。</summary>
    internal static void AppendStudioArguments(
        IList<string> args,
        string? packsDir,
        string? bundledPacksDir,
        string? logsDir,
        string? acrDir,
        string? uiLanguage,
        string? openDuty,
        string? userAcrDir = null,
        string? workspaceDir = null,
        bool openLatestReplay = false)
    {
        if (!string.IsNullOrWhiteSpace(packsDir))
        {
            args.Add("--packs-dir");
            args.Add(packsDir);
        }

        var effectiveWorkspaceDir = !string.IsNullOrWhiteSpace(workspaceDir)
            ? workspaceDir
            : !string.IsNullOrWhiteSpace(packsDir)
                ? ResolveSiblingWorkspaceDirectory(packsDir)
                : null;
        if (!string.IsNullOrWhiteSpace(effectiveWorkspaceDir))
        {
            args.Add("--workspace-dir");
            args.Add(effectiveWorkspaceDir);
        }

        if (!string.IsNullOrWhiteSpace(bundledPacksDir))
        {
            args.Add("--bundled-packs-dir");
            args.Add(bundledPacksDir);
        }

        if (!string.IsNullOrWhiteSpace(logsDir))
        {
            args.Add("--logs-dir");
            args.Add(logsDir);
        }

        if (!string.IsNullOrWhiteSpace(acrDir))
        {
            args.Add("--acr-dir");
            args.Add(acrDir);
        }

        if (!string.IsNullOrWhiteSpace(userAcrDir)
            && (string.IsNullOrWhiteSpace(acrDir)
                || !string.Equals(
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(userAcrDir)),
                    Path.TrimEndingDirectorySeparator(Path.GetFullPath(acrDir)),
                    StringComparison.OrdinalIgnoreCase)))
        {
            args.Add("--user-acr-dir");
            args.Add(userAcrDir);
        }

        if (!string.IsNullOrWhiteSpace(uiLanguage))
        {
            args.Add("--lang");
            args.Add(uiLanguage.Trim());
        }

        if (openLatestReplay)
            args.Add("--open-latest-replay");
        else if (!string.IsNullOrWhiteSpace(openDuty))
        {
            args.Add("--open-duty");
            args.Add(openDuty.Trim());
        }
    }

    private static string ResolveSiblingWorkspaceDirectory(string packsDir)
    {
        var trimmed = packsDir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        var parent = Path.GetDirectoryName(trimmed);
        return !string.IsNullOrEmpty(parent)
            ? Path.Combine(parent, "StudioWorkspace")
            : Path.Combine(trimmed, "..", "StudioWorkspace");
    }

    private (string Path, bool IsDll)? ResolveLauncherCandidate()
    {
        if (_studioTools?.ResolveDutyFlowStudioDllPath() is { } managedDll)
            return (managedDll, true);

        if (!string.IsNullOrWhiteSpace(_pathLayout?.ToolsDirectory))
        {
            var fromTools = Path.Combine(_pathLayout.ToolsDirectory, "Studio", "AEAssist4.Studio.dll");
            if (File.Exists(fromTools))
                return (fromTools, true);
        }

        var runtimeRoot = !string.IsNullOrWhiteSpace(_pathLayout?.RuntimeRoot)
            ? _pathLayout.RuntimeRoot
            : App.BaseDirectory;

        // 1. {RuntimeRoot}/Studio/AEAssist4.Studio.dll
        if (!string.IsNullOrWhiteSpace(runtimeRoot))
        {
            var bundled = Path.Combine(runtimeRoot, "Studio", "AEAssist4.Studio.dll");
            if (File.Exists(bundled))
                return (bundled, true);

            // 2. {OutputCfgParent}/../Tools/Studio/AEAssist4.Studio.dll
            var parent = Directory.GetParent(runtimeRoot.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
            if (parent is not null)
            {
                var siblingTools = Path.Combine(parent.FullName, "Tools", "Studio", "AEAssist4.Studio.dll");
                if (File.Exists(siblingTools))
                    return (siblingTools, true);

                var grandParent = parent.Parent;
                if (grandParent is not null)
                {
                    var outputTools = Path.Combine(grandParent.FullName, "Tools", "Studio", "AEAssist4.Studio.dll");
                    if (File.Exists(outputTools))
                        return (outputTools, true);
                }
            }
        }

        // 3. 向上探测仓库根目录下的 Output/Tools/Studio/AEAssist4.Studio.dll 与 open-studio.bat
        var repoRoot = TryFindRepoRoot(runtimeRoot);
        if (!string.IsNullOrWhiteSpace(repoRoot))
        {
            var repoDll = Path.Combine(repoRoot, "Output", "Tools", "Studio", "AEAssist4.Studio.dll");
            if (File.Exists(repoDll))
                return (repoDll, true);

            var bat = Path.Combine(repoRoot, "open-studio.bat");
            if (File.Exists(bat))
                return (bat, false);
        }

        return null;
    }

    private static string? TryFindRepoRoot(string? startDir)
    {
        var current = !string.IsNullOrWhiteSpace(startDir) ? startDir : AppContext.BaseDirectory;
        for (var i = 0; i < 8 && !string.IsNullOrWhiteSpace(current); i++)
        {
            if (File.Exists(Path.Combine(current, "AEAssist4.sln")))
                return current;

            current = Directory.GetParent(current.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar))?.FullName;
        }

        return null;
    }

    private static bool IsLoopbackPortListening(int port)
    {
        try
        {
            var listeners = IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners();
            for (var i = 0; i < listeners.Length; i++)
            {
                var ep = listeners[i];
                if (ep.Port != port)
                    continue;
                if (IPAddress.IsLoopback(ep.Address) || ep.Address.Equals(IPAddress.Any) || ep.Address.Equals(IPAddress.IPv6Any))
                    return true;
            }
        }
        catch (NetworkInformationException)
        {
        }

        return false;
    }
}
