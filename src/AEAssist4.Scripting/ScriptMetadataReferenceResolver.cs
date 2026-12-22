using System.Reflection;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using Microsoft.CodeAnalysis;

namespace AEAssist4.Scripting;

/// <summary>
/// 隔离脚本元数据引用解析器：
/// 仅放行 <c>TRUSTED_PLATFORM_ASSEMBLIES</c>（剔除可能出现在其中的 <c>AEAssist4</c> Core）、
/// 受控契约程序集（<c>AEAssist4.CombatRoutine.Contracts</c>、<c>AEAssist4.Jobs</c>、<c>AEAssist4.Scripting</c>）
/// 以及调用方显式传入的额外契约程序集引用，绝不暴露宿主 Core 或其他插件程序集。
/// </summary>
public static class ScriptMetadataReferenceResolver
{
    private static readonly Lazy<TpaReferenceEntry[]> CachedSafeTpaReferences = new(BuildSafeTpaReferences);

    private readonly record struct TpaReferenceEntry(string SimpleName, PortableExecutableReference Reference);

    /// <summary>解析隔离脚本编译使用的安全元数据引用集合（不包含 <c>AEAssist4</c> Core）。</summary>
    public static IReadOnlyList<MetadataReference> ResolveSafe(
        IReadOnlyList<Assembly>? extraAssemblies = null,
        IReadOnlyList<MetadataReference>? extraReferences = null,
        string? coreAssemblyDirectory = null,
        Func<Assembly, string>? assemblyLocationSelector = null)
    {
        var tpaEntries = CachedSafeTpaReferences.Value;
        var extraCount = (extraAssemblies?.Count ?? 0) + (extraReferences?.Count ?? 0);
        var references = new List<MetadataReference>(tpaEntries.Length + 3 + extraCount);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        AddRequired(references, seen, typeof(ITimelineJobScript).Assembly, "AEAssist4.CombatRoutine.Contracts", coreAssemblyDirectory, assemblyLocationSelector);
        AddRequired(references, seen, typeof(IJobDefinition).Assembly, "AEAssist4.Jobs", coreAssemblyDirectory, assemblyLocationSelector);
        AddRequired(references, seen, typeof(ScriptMetadataReferenceResolver).Assembly, "AEAssist4.Scripting", coreAssemblyDirectory, assemblyLocationSelector);

        if (extraAssemblies is not null)
        {
            for (var i = 0; i < extraAssemblies.Count; i++)
            {
                var asm = extraAssemblies[i];
                if (asm is null)
                    continue;
                var simpleName = asm.GetName().Name;
                if (string.IsNullOrWhiteSpace(simpleName)
                    || string.Equals(simpleName, CollectibleScriptLoadContext.CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!seen.Add(simpleName))
                    continue;

                var resolved = TryCreateFromAssembly(asm, simpleName, coreAssemblyDirectory, assemblyLocationSelector);
                if (resolved is not null)
                    references.Add(resolved);
            }
        }

        if (extraReferences is not null)
        {
            for (var i = 0; i < extraReferences.Count; i++)
            {
                var r = extraReferences[i];
                if (r is null)
                    continue;

                var displayName = string.IsNullOrEmpty(r.Display)
                    ? string.Empty
                    : Path.GetFileNameWithoutExtension(r.Display);
                if (string.Equals(displayName, CollectibleScriptLoadContext.CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!string.IsNullOrEmpty(displayName) && !seen.Add(displayName))
                    continue;

                references.Add(r);
            }
        }

        for (var i = 0; i < tpaEntries.Length; i++)
        {
            var entry = tpaEntries[i];
            if (seen.Add(entry.SimpleName))
                references.Add(entry.Reference);
        }

        return references;
    }

    /// <summary>将指定程序集转为 Roslyn <see cref="PortableExecutableReference"/>（兼容 <c>LoadFromStream</c> 空路径回退）。</summary>
    public static PortableExecutableReference? TryCreateFromAssembly(
        Assembly assembly,
        string simpleName,
        string? coreAssemblyDirectory = null,
        Func<Assembly, string>? assemblyLocationSelector = null)
    {
        ArgumentNullException.ThrowIfNull(assembly);

        var location = assemblyLocationSelector is not null
            ? assemblyLocationSelector(assembly)
            : GetSafeLocation(assembly);

        if (!string.IsNullOrEmpty(location) && File.Exists(location))
            return MetadataReference.CreateFromFile(location);

        var fileName = simpleName + ".dll";
        if (TryFindAssemblyFile(fileName, coreAssemblyDirectory) is { } resolvedPath)
            return MetadataReference.CreateFromImage(File.ReadAllBytes(resolvedPath));

        return null;
    }

    private static void AddRequired(
        List<MetadataReference> references,
        HashSet<string> seen,
        Assembly assembly,
        string simpleName,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector)
    {
        if (!seen.Add(simpleName))
            return;

        var resolved = TryCreateFromAssembly(assembly, simpleName, coreAssemblyDirectory, assemblyLocationSelector);
        if (resolved is null)
        {
            throw new FileNotFoundException(
                $"Unable to resolve contract assembly '{simpleName}.dll' for isolated script compilation.",
                simpleName + ".dll");
        }

        references.Add(resolved);
    }

    private static TpaReferenceEntry[] BuildSafeTpaReferences()
    {
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(tpa))
            throw new InvalidOperationException("TRUSTED_PLATFORM_ASSEMBLIES is unavailable in current AppContext.");

        var resolvedCoreLib = false;
        var resolvedRuntime = false;
        var paths = tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var cached = new List<TpaReferenceEntry>(paths.Length);

        for (var i = 0; i < paths.Length; i++)
        {
            var path = paths[i];
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || !File.Exists(path))
                continue;

            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (string.Equals(simpleName, CollectibleScriptLoadContext.CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.Equals(simpleName, "System.Private.CoreLib", StringComparison.OrdinalIgnoreCase))
                resolvedCoreLib = true;
            else if (string.Equals(simpleName, "System.Runtime", StringComparison.OrdinalIgnoreCase))
                resolvedRuntime = true;

            if (!seen.Add(simpleName))
                continue;

            cached.Add(new TpaReferenceEntry(simpleName, MetadataReference.CreateFromFile(path)));
        }

        if (!resolvedCoreLib || !resolvedRuntime)
            throw new InvalidOperationException("Failed to resolve required BCL metadata references from TRUSTED_PLATFORM_ASSEMBLIES.");

        return cached.ToArray();
    }

    private static string GetSafeLocation(Assembly assembly)
    {
        try
        {
            return assembly.IsDynamic ? string.Empty : assembly.Location;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
        {
            return string.Empty;
        }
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
