using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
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
    private const string CoreAssemblySimpleName = "AEAssist4";

    private static readonly FrozenDictionary<string, string> TrustedPlatformAssemblyPaths = BuildTrustedPlatformAssemblyPaths();
    private static readonly Lazy<TpaReferenceEntry[]> CachedTrustedPlatformReferences = new(BuildTrustedPlatformReferences);
    private static readonly HashDomainAssemblyEntry? CoreTpaFallbackEntry = TryBuildCoreTpaFallbackEntry();

    private readonly record struct TpaReferenceEntry(string SimpleName, PortableExecutableReference Reference);

    internal readonly record struct HashDomainAssemblyEntry(
        Assembly? Assembly,
        string FullName,
        string Location,
        Guid FallbackMvid);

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

    /// <summary>收集并确定性排序当前应用域中已加载的非 TPA 程序集（含宿主 Core 与插件程序集，不含额外磁盘 IO）。</summary>
    internal static IReadOnlyList<Assembly> CollectNonTpaLoadedDomainAssemblies()
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies();
        var candidates = new List<(Assembly Item, string SimpleName, string FullName, string Location)>(loaded.Length);

        for (var i = 0; i < loaded.Length; i++)
        {
            var assembly = loaded[i];
            if (!IsEligibleLoadedDomainAssembly(assembly, out var simpleName))
                continue;

            if (IsExplicitlyHashedContractAssembly(simpleName) || TrustedPlatformAssemblyPaths.ContainsKey(simpleName))
                continue;

            var fullName = GetSafeFullName(assembly, simpleName);
            var location = GetSafeLocation(assembly);
            candidates.Add((assembly, simpleName, fullName, location));
        }

        return SortAndDeduplicateBySimpleName(candidates);
    }

    /// <summary>收集用于源码缓存指纹的非 TPA 域程序集与宿主 Core 程序集（Core 位于 TPA 时亦纳入且对延迟加载确定性一致）。</summary>
    internal static IReadOnlyList<HashDomainAssemblyEntry> CollectHashDomainAssemblies()
    {
        var loaded = AppDomain.CurrentDomain.GetAssemblies();
        var candidates = new List<(HashDomainAssemblyEntry Item, string SimpleName, string FullName, string Location)>(loaded.Length + 1);
        var sawCoreAssembly = false;

        for (var i = 0; i < loaded.Length; i++)
        {
            var assembly = loaded[i];
            if (!IsEligibleLoadedDomainAssembly(assembly, out var simpleName))
                continue;

            if (IsExplicitlyHashedContractAssembly(simpleName))
                continue;

            var isCoreAssembly = string.Equals(simpleName, CoreAssemblySimpleName, StringComparison.OrdinalIgnoreCase);
            if (!isCoreAssembly && TrustedPlatformAssemblyPaths.ContainsKey(simpleName))
                continue;

            if (isCoreAssembly)
                sawCoreAssembly = true;

            var fullName = GetSafeFullName(assembly, simpleName);
            var location = GetSafeLocation(assembly);
            candidates.Add((new HashDomainAssemblyEntry(assembly, fullName, location, Guid.Empty), simpleName, fullName, location));
        }

        if (!sawCoreAssembly && CoreTpaFallbackEntry is { } coreFallback)
            candidates.Add((coreFallback, CoreAssemblySimpleName, coreFallback.FullName, coreFallback.Location));

        return SortAndDeduplicateBySimpleName(candidates);
    }

    /// <summary>对显式传入的域程序集列表做合规过滤、确定性排序与简单名去重。</summary>
    internal static IReadOnlyList<HashDomainAssemblyEntry> NormalizeExplicitHashDomainAssemblies(IReadOnlyList<Assembly> assemblies)
    {
        ArgumentNullException.ThrowIfNull(assemblies);

        var candidates = new List<(HashDomainAssemblyEntry Item, string SimpleName, string FullName, string Location)>(assemblies.Count);
        for (var i = 0; i < assemblies.Count; i++)
        {
            var assembly = assemblies[i];
            if (assembly is null || !IsEligibleLoadedDomainAssembly(assembly, out var simpleName))
                continue;

            var fullName = GetSafeFullName(assembly, simpleName);
            var location = GetSafeLocation(assembly);
            candidates.Add((new HashDomainAssemblyEntry(assembly, fullName, location, Guid.Empty), simpleName, fullName, location));
        }

        return SortAndDeduplicateBySimpleName(candidates);
    }

    private static bool IsExplicitlyHashedContractAssembly(string simpleName)
        => string.Equals(simpleName, "AEAssist4.CombatRoutine.Contracts", StringComparison.OrdinalIgnoreCase)
           || string.Equals(simpleName, "AEAssist4.Jobs", StringComparison.OrdinalIgnoreCase);

    private static List<T> SortAndDeduplicateBySimpleName<T>(
        List<(T Item, string SimpleName, string FullName, string Location)> candidates)
    {
        candidates.Sort(static (a, b) =>
        {
            var fullNameCmp = StringComparer.Ordinal.Compare(a.FullName, b.FullName);
            if (fullNameCmp != 0)
                return fullNameCmp;
            return StringComparer.Ordinal.Compare(a.Location, b.Location);
        });

        var seenSimpleNames = new HashSet<string>(candidates.Count, StringComparer.OrdinalIgnoreCase);
        var result = new List<T>(candidates.Count);
        for (var i = 0; i < candidates.Count; i++)
        {
            if (seenSimpleNames.Add(candidates[i].SimpleName))
                result.Add(candidates[i].Item);
        }

        return result;
    }

    private static FrozenDictionary<string, string> BuildTrustedPlatformAssemblyPaths()
    {
        var tpa = AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") as string;
        if (string.IsNullOrWhiteSpace(tpa))
            return FrozenDictionary<string, string>.Empty;

        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var paths = tpa.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < paths.Length; i++)
        {
            var path = paths[i];
            if (!path.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                continue;

            var simpleName = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrWhiteSpace(simpleName))
                map.TryAdd(simpleName, path);
        }

        return map.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    private static HashDomainAssemblyEntry? TryBuildCoreTpaFallbackEntry()
    {
        if (!TrustedPlatformAssemblyPaths.TryGetValue(CoreAssemblySimpleName, out var path) || !File.Exists(path))
            return null;

        try
        {
            var fullName = AssemblyName.GetAssemblyName(path).FullName;
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var peReader = new PEReader(stream);
            if (!peReader.HasMetadata)
                return null;

            var metadataReader = peReader.GetMetadataReader();
            var mvid = metadataReader.GetGuid(metadataReader.GetModuleDefinition().Mvid);
            return new HashDomainAssemblyEntry(null, fullName, path, mvid);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException or InvalidOperationException or System.Security.SecurityException)
        {
            return null;
        }
    }

    private static void ResolveTrustedPlatformAssemblies(
        List<MetadataReference> references,
        HashSet<string> seenAssemblyNames)
    {
        var entries = CachedTrustedPlatformReferences.Value;
        for (var i = 0; i < entries.Length; i++)
        {
            var entry = entries[i];
            if (!seenAssemblyNames.Add(entry.SimpleName))
                continue;

            references.Add(entry.Reference);
        }
    }

    private static TpaReferenceEntry[] BuildTrustedPlatformReferences()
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
            if (string.Equals(simpleName, "System.Private.CoreLib", StringComparison.OrdinalIgnoreCase))
                resolvedCoreLib = true;
            else if (string.Equals(simpleName, "System.Runtime", StringComparison.OrdinalIgnoreCase))
                resolvedRuntime = true;

            if (!seen.Add(simpleName))
                continue;

            // TPA 程序集为进程生命周期内不可变平台库，缓存引用安全且不影响可回收 ALC 卸载。
            cached.Add(new TpaReferenceEntry(simpleName, MetadataReference.CreateFromFile(path)));
        }

        if (!resolvedCoreLib || !resolvedRuntime)
            throw new InvalidOperationException("Failed to resolve required BCL metadata references from TRUSTED_PLATFORM_ASSEMBLIES.");

        return cached.ToArray();
    }

    private static void ResolveLoadedDomainAssemblies(
        List<MetadataReference> references,
        HashSet<string> seenAssemblyNames,
        string? coreAssemblyDirectory,
        Func<Assembly, string>? assemblyLocationSelector)
    {
        var candidates = CollectNonTpaLoadedDomainAssemblies();
        for (var i = 0; i < candidates.Count; i++)
        {
            var assembly = candidates[i];
            var simpleName = assembly.GetName().Name!;
            if (!seenAssemblyNames.Add(simpleName))
                continue;

            var metadataRef = TryResolveOptionalAssembly(assembly, simpleName, coreAssemblyDirectory, assemblyLocationSelector);
            if (metadataRef is not null)
                references.Add(metadataRef);
        }
    }

    private static bool IsEligibleLoadedDomainAssembly(Assembly assembly, out string simpleName)
    {
        simpleName = string.Empty;
        if (assembly.IsDynamic)
            return false;

        var name = assembly.GetName().Name;
        if (string.IsNullOrWhiteSpace(name)
            || name.EndsWith(".resources", StringComparison.OrdinalIgnoreCase)
            || name.StartsWith("TimelineScript_", StringComparison.Ordinal)
            || name.StartsWith("PhaseSpecScript_", StringComparison.Ordinal)
            || IsIsolatedScriptOrPackageContext(AssemblyLoadContext.GetLoadContext(assembly)))
        {
            return false;
        }

        simpleName = name;
        return true;
    }

    private static string GetSafeFullName(Assembly assembly, string fallbackSimpleName)
    {
        try
        {
            return assembly.FullName ?? fallbackSimpleName;
        }
        catch (Exception ex) when (ex is NotSupportedException or InvalidOperationException)
        {
            return fallbackSimpleName;
        }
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

    private static bool IsIsolatedScriptOrPackageContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;
        if (context is TimelineScriptLoadContext)
            return true;

        var typeName = context.GetType().Name;
        if (string.Equals(typeName, "PackageAssemblyLoadContext", StringComparison.Ordinal)
            || string.Equals(typeName, "PhaseSpecLoadContext", StringComparison.Ordinal))
        {
            return true;
        }

        if (string.Equals(typeName, "CoreLoadContext", StringComparison.Ordinal)
            || string.Equals(typeName, "PluginLoadContext", StringComparison.Ordinal))
        {
            return false;
        }

        return context.IsCollectible;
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
