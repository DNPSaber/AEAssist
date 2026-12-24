using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace AEAssist4.Timeline.Validator;

/// <summary>
/// 与宿主 Core 重复的程序集（Roslyn）不打进 CLI 发布包：运行时从插件根目录或旧式 <c>Core/</c> 目录解析，
/// 由 <c>tools/package-timeline-skills.ps1</c> 在打包时剔除这些 dll。
/// 开发/未打包运行时本地 dll 存在，默认探测优先命中，本解析器只作兜底。
/// </summary>
internal static class SharedAssemblyResolver
{
    private static readonly string[] SharedAssemblyNames =
    [
        "Microsoft.CodeAnalysis",
        "Microsoft.CodeAnalysis.CSharp",
    ];

    [ModuleInitializer]
    internal static void Initialize()
    {
        AppDomain.CurrentDomain.AssemblyResolve += static (_, args) => Resolve(args.Name);
    }

    private static Assembly? Resolve(string? displayName)
    {
        if (string.IsNullOrEmpty(displayName))
            return null;

        string? simpleName;
        try
        {
            simpleName = new AssemblyName(displayName).Name;
        }
        catch (Exception ex) when (ex is ArgumentException or FileLoadException)
        {
            return null;
        }

        if (simpleName is null || Array.IndexOf(SharedAssemblyNames, simpleName) < 0)
            return null;

        foreach (var directory in CandidateDirectories())
        {
            var candidate = Path.Combine(directory, simpleName + ".dll");
            if (File.Exists(candidate))
                return Assembly.LoadFrom(candidate);
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        var baseDirectory = AppContext.BaseDirectory;
        // 独立工具包布局：Tools/TimelineSkills/cli/ 与 Tools/shared/ 同级。
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "shared"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "shared"));
        // 打包布局：TimelineSkills/cli/ 位于插件根目录下的子目录，向上两级即为平铺的插件根目录。
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", ".."));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, ".."));
        // 开发布局：Output/<Cfg>/Tools/Timeline.Validator/ 与 Output/<Cfg>/AEAssist4/（或旧式 Core/ 子目录）。
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "AEAssist4"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "Core"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "Core"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "AEAssist4", "Core"));
        yield return baseDirectory;
    }
}
