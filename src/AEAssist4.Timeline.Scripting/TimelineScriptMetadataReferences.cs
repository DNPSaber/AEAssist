using System.Reflection;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Microsoft.CodeAnalysis;

namespace AEAssist4.Timeline.Scripting;

/// <summary>
/// 时间轴 C# 脚本的元数据引用解析器：
/// 1. 放行全部 <c>TRUSTED_PLATFORM_ASSEMBLIES</c>（完整 BCL 与运行时程序集）；
/// 2. 放行 <c>AEAssist4.CombatRoutine.Contracts</c>、<c>AEAssist4.Jobs</c> 以及当前进程中已加载的宿主/插件/游戏程序集；
/// 3. 兼容 Loader <c>LoadFromStream</c> 导致 <see cref="Assembly.Location"/> 为空字符串的场景，回退从核心目录或基目录读取字节流构建内存引用。
/// </summary>
public static class TimelineScriptMetadataReferences
{
    /// <summary>解析脚本编译可用的完整元数据引用集合。</summary>
    public static IReadOnlyList<MetadataReference> Resolve(
        string? coreAssemblyDirectory = null,
        Func<Assembly, string>? assemblyLocationSelector = null)
    {
        var references = new List<MetadataReference>(160);
        var seenAssemblyNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        references.Add(ResolveRequiredAssembly(
            typeof(ITimelineJobScript).Assembly,
            "AEAssist4.CombatRoutine.Contracts",
            coreAssemblyDirectory,
            assemblyLocationSelector));
        seenAssemblyNames.Add("AEAssist4.CombatRoutine.Contracts");

        references.Add(ResolveRequiredAssembly(
            typeof(IJobDefinition).Assembly,
            "AEAssist4.Jobs",
            coreAssemblyDirectory,
            assemblyLocationSelector));
        seenAssemblyNames.Add("AEAssist4.Jobs");

        ResolveTrustedPlatformAssemblies(references, seenAssemblyNames);
        ResolveLoadedDomainAssemblies(references, seenAssemblyNames, coreAssemblyDirectory, assemblyLocationSelector);

        return references;
    }

    private static void ResolveTrustedPlatformAssemblies(
        List<MetadataReference> references,
        HashSet<string> seenAssemblyNames)
    {
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(tpa))
            throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is unavailable in current AppContext.");

        var resolvedCoreLib = false;
        var resolvedRuntime = false;
        var paths = tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < paths.Length; i++)
        {
            var path = paths[i];
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                continue;

            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(simpleName, "System.Private.CoreLib", StringComparison.OrdinalIgnoreCase))
                resolvedCoreLib = true;
            else if (string.Equals(simpleName, "System.Runtime", StringComparison.OrdinalIgnoreCase))
                resolvedRuntime = true;

            if (!seenAssemblyNames.Add(simpleName))
                continue;

            references.Add(MetadataReference.CreateFromFile(path));
        }

        if (!resolvedCoreLib || !resolvedRuntime)
            throw new InvalidOperationException("Failed to resolve required BCL metadata references from TRUSTED_PLATFORM_ASSEMBLIES.");
    }

    private static void ResolveLoadedDomainAssemblies(
        List<MetadataReference> references,
        HashSet<string> seenAssemblyNames,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector)
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies();
        for (var i = 0; i < loaded.Length; i++)
        {
            var assembly = loaded[i];
            if (assembly.IsDynamic)
                continue;

            var simpleName = assembly.GetName().Name;
            if (string.IsNullOrWhiteSpace(simpleName)
                || simpleName.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)
                || simpleName.StartsWith("TimelineScript_", StringComparison.Ordinal)
                || simpleName.StartsWith("PhaseSpecScript_", StringComparison.Ordinal)
                || IsIsolatedScriptOrPackageContext(AssemblyLoadContext.GetLoadContext(assembly)))
            {
                continue;
            }

            if (!seenAssemblyNames.Add(simpleName))
                continue;

            var metadataRef = TryResolveOptionalAssembly(assembly, simpleName, coreAssemblyDirectory, assemblyLocationSelector);
            if (metadataRef is not null)
                references.Add(metadataRef);
        }
    }

    private static bool IsIsolatedScriptOrPackageContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;
        if (context is TimelineScriptLoadContext)
            return true;

        var typeName = context.GetType().Name;
        return string.Equals(typeName, "PackageAssemblyLoadContext", StringComparison.Ordinal)
            || string.Equals(typeName, "PhaseSpecLoadContext", StringComparison.Ordinal);
    }

    private static PortableExecutableReference ResolveRequiredAssembly(
        Assembly assembly,
        string simpleName,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector)
    {
        var resolved = TryResolveOptionalAssembly(assembly, simpleName, coreAssemblyDirectory, assemblyLocationSelector);
        if (resolved is not null)
            return resolved;

        var fileName = simpleName + ".dll";
        throw new FileNotFoundException(
            $"Unable to resolve contract assembly '{fileName}' for timeline script compilation (Assembly.Location was empty and fallback directories had no match).",
            fileName);
    }

    private static PortableExecutableReference? TryResolveOptionalAssembly(
        Assembly assembly,
        string simpleName,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector)
    {
        var location = assemblyLocationSelector is not null
            ? assemblyLocationSelector(assembly)
            : assembly.Location;

        if (!string.IsNullOrEmpty(location) && File.Exists(location))
            return MetadataReference.CreateFromFile(location);

        // Loader 通过 LoadFromStream 加载 Core/Contracts 时 Assembly.Location 为空：从核心目录或基目录读取字节镜像。
        var fileName = simpleName + ".dll";
        if (TryFindAssemblyFile(fileName, coreAssemblyDirectory) is { } resolvedPath)
        {
            var bytes = File.ReadAllBytes(resolvedPath);
            return MetadataReference.CreateFromImage(bytes);
        }

        return null;
    }

    private static string? TryFindAssemblyFile(string fileName, string? coreAssemblyDirectory)
    {
        if (!string.IsNullOrWhiteSpace(coreAssemblyDirectory))
        {
            var direct = Path.Combine(coreAssemblyDirectory, fileName);
            if (File.Exists(direct))
                return direct;

            var inCore = Path.Combine(coreAssemblyDirectory, "Core", fileName);
            if (File.Exists(inCore))
                return inCore;

            var nested = Path.Combine(coreAssemblyDirectory, "AEAssist4", fileName);
            if (File.Exists(nested))
                return nested;
        }

        var baseDir = AppContext.BaseDirectory;
        if (!string.IsNullOrWhiteSpace(baseDir))
        {
            var inBase = Path.Combine(baseDir, fileName);
            if (File.Exists(inBase))
                return inBase;

            var inCoreBase = Path.Combine(baseDir, "Core", fileName);
            if (File.Exists(inCoreBase))
                return inCoreBase;

            var inNestedBase = Path.Combine(baseDir, "AEAssist4", fileName);
            if (File.Exists(inNestedBase))
                return inNestedBase;
        }

        return null;
    }
}
