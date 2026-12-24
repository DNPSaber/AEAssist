using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace AEAssist4.Studio;

/// <summary>
/// 独立工具包共享程序集解析器：打包进 <c>AEAssist4-Tools.zip</c> 时，将 Roslyn 等与
/// <c>TimelineSkills/cli/</c> 共用的托管程序集集中放在 <c>../shared/</c> 中，避免双倍入包且支持脱离插件安装目录独立运行。
/// 开发环境本地 DLL 存在时默认探测优先命中，本解析器仅作兜底。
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
            {
                using var stream = File.OpenRead(candidate);
                return AssemblyLoadContext.Default.LoadFromStream(stream);
            }
        }

        return null;
    }

    private static IEnumerable<string> CandidateDirectories()
    {
        var baseDirectory = AppContext.BaseDirectory;
        // 独立工具包布局：Tools/Studio/ 与 Tools/shared/ 同级。
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "shared"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "TimelineSkills", "cli"));
        // 开发布局：Output/Tools/Studio/ 与 Output/<Cfg>/AEAssist4/ 或 Output/Tools/Timeline.Validator/。
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "Timeline.Validator"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "Release", "AEAssist4"));
        yield return Path.GetFullPath(Path.Combine(baseDirectory, "..", "..", "Debug", "AEAssist4"));
        yield return baseDirectory;
    }
}
