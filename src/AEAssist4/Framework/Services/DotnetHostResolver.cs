using System.Diagnostics;

namespace AEAssist4.Framework.Services;

/// <summary>外部 .NET 工具进程启动命令解析结果。</summary>
public readonly record struct DotnetLaunchCommand(
    bool Found,
    string FileName,
    string? EntryArgument,
    string? DotnetRoot,
    string? ErrorMessage);

/// <summary>
/// 外部 .NET 编辑器启动器解析器：
/// 优先探测同目录原生 apphost（<c>.exe</c>）与当前宿主已加载的 CoreCLR 运行时（可复用 XIVLauncher/Dalamud 运行时），
/// 其次回退 <c>DOTNET_ROOT</c>、<c>%ProgramFiles%\dotnet</c> 与系统 <c>PATH</c> 中的 <c>dotnet</c>。
/// </summary>
public static class DotnetHostResolver
{
    /// <summary>为指定托管工具 DLL 解析可执行的启动命令。</summary>
    public static DotnetLaunchCommand ResolveLaunchCommand(string dllPath)
        => ResolveLaunchCommand(
            dllPath,
            fileExists: File.Exists,
            environmentDotnetRoot: Environment.GetEnvironmentVariable("DOTNET_ROOT"),
            programFilesDir: Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            pathEnv: Environment.GetEnvironmentVariable("PATH"),
            coreClrAssemblyLocation: typeof(object).Assembly.Location);

    /// <summary>纯函数解析入口（便于单元测试隔离文件系统与环境变量）。</summary>
    internal static DotnetLaunchCommand ResolveLaunchCommand(
        string dllPath,
        Func<string, bool> fileExists,
        string? environmentDotnetRoot,
        string? programFilesDir,
        string? pathEnv,
        string? coreClrAssemblyLocation)
    {
        if (string.IsNullOrWhiteSpace(dllPath) || !fileExists(dllPath))
            return new DotnetLaunchCommand(false, string.Empty, null, null, $"Tool entry not found: {dllPath}");

        var fullDll = Path.GetFullPath(dllPath);
        var detectedRoot = DetectDotnetRoot(coreClrAssemblyLocation, environmentDotnetRoot, programFilesDir, fileExists);
        var exeName = OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet";

        // 1. 优先复用已知 DOTNET_ROOT 或系统 PATH 下的 dotnet 可执行文件直接运行托管 DLL（仅将 DOTNET_ROOT 绑定至实际选中的 dotnet 所在目录）。
        var resolvedDotnet = FindDotnetExecutable(detectedRoot, programFilesDir, pathEnv, exeName, fileExists);
        if (resolvedDotnet is not null)
        {
            var rootForEnv = Path.GetDirectoryName(resolvedDotnet);
            return new DotnetLaunchCommand(true, resolvedDotnet, fullDll, rootForEnv, null);
        }

        // 2. 其次探测同目录原生 apphost 可执行文件（如 AEAssist4.Studio.exe）。
        var apphostPath = Path.ChangeExtension(fullDll, OperatingSystem.IsWindows() ? ".exe" : string.Empty);
        if (!string.IsNullOrWhiteSpace(apphostPath)
            && !string.Equals(apphostPath, fullDll, StringComparison.OrdinalIgnoreCase)
            && fileExists(apphostPath))
        {
            return new DotnetLaunchCommand(true, apphostPath, null, detectedRoot, null);
        }

        return new DotnetLaunchCommand(
            false,
            string.Empty,
            null,
            detectedRoot,
            "No .NET 10 runtime or dotnet executable was found. Install .NET 10 Desktop/Runtime or set DOTNET_ROOT.");
    }

    /// <summary>基于解析结果构建 <see cref="ProcessStartInfo"/>（注入 <c>DOTNET_ROOT</c> 时自动禁用 ShellExecute）。</summary>
    public static ProcessStartInfo CreateProcessStartInfo(DotnetLaunchCommand command, string workingDirectory)
    {
        if (!command.Found || string.IsNullOrWhiteSpace(command.FileName))
            throw new InvalidOperationException(command.ErrorMessage ?? "Cannot create ProcessStartInfo for an unresolved dotnet launch command.");

        var injectDotnetRoot = !string.IsNullOrWhiteSpace(command.DotnetRoot);
        var psi = new ProcessStartInfo
        {
            FileName = command.FileName,
            WorkingDirectory = workingDirectory,
            UseShellExecute = !injectDotnetRoot,
        };

        if (injectDotnetRoot)
            psi.Environment["DOTNET_ROOT"] = command.DotnetRoot!;

        if (!string.IsNullOrWhiteSpace(command.EntryArgument))
            psi.ArgumentList.Add(command.EntryArgument);

        return psi;
    }

    internal static string? DetectDotnetRoot(
        string? coreClrAssemblyLocation,
        string? environmentDotnetRoot,
        string? programFilesDir,
        Func<string, bool> fileExists)
    {
        // 从当前加载的 System.Private.CoreLib.dll 路径回溯 shared/Microsoft.NETCore.App/<ver>/ 的上三级目录。
        if (!string.IsNullOrWhiteSpace(coreClrAssemblyLocation))
        {
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(coreClrAssemblyLocation));
                for (var i = 0; i < 4 && !string.IsNullOrEmpty(dir); i++)
                {
                    if (string.Equals(Path.GetFileName(dir), "shared", StringComparison.OrdinalIgnoreCase))
                    {
                        var candidateRoot = Path.GetDirectoryName(dir);
                        if (!string.IsNullOrEmpty(candidateRoot))
                            return candidateRoot;
                    }
                    dir = Path.GetDirectoryName(dir);
                }
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
            }
        }

        if (!string.IsNullOrWhiteSpace(environmentDotnetRoot))
        {
            var trimmed = environmentDotnetRoot.Trim();
            if (fileExists(Path.Combine(trimmed, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet")))
                return trimmed;
        }

        if (!string.IsNullOrWhiteSpace(programFilesDir))
        {
            var defaultRoot = Path.Combine(programFilesDir, "dotnet");
            if (fileExists(Path.Combine(defaultRoot, OperatingSystem.IsWindows() ? "dotnet.exe" : "dotnet")))
                return defaultRoot;
        }

        return null;
    }

    private static string? FindDotnetExecutable(
        string? detectedRoot,
        string? programFilesDir,
        string? pathEnv,
        string exeName,
        Func<string, bool> fileExists)
    {
        if (!string.IsNullOrWhiteSpace(detectedRoot))
        {
            var fromRoot = Path.Combine(detectedRoot, exeName);
            if (fileExists(fromRoot))
                return fromRoot;
        }

        if (!string.IsNullOrWhiteSpace(programFilesDir))
        {
            var fromProgramFiles = Path.Combine(programFilesDir, "dotnet", exeName);
            if (fileExists(fromProgramFiles))
                return fromProgramFiles;
        }

        if (!string.IsNullOrWhiteSpace(pathEnv))
        {
            foreach (var rawDir in pathEnv.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
            {
                var dir = rawDir.Trim().Trim('"');
                if (dir.Length == 0)
                    continue;
                try
                {
                    var candidate = Path.Combine(dir, exeName);
                    if (fileExists(candidate))
                        return candidate;
                }
                catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
                {
                }
            }
        }

        return null;
    }
}
