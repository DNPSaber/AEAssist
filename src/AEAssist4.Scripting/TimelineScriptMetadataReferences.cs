using System.Collections.Frozen;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;

namespace AEAssist4.Scripting;

/// <summary>
/// 时间轴 C# 脚本的元数据引用解析器：
/// 仅放行安全 <c>TRUSTED_PLATFORM_ASSEMBLIES</c>（剔除 <c>AEAssist4</c> Core）与受控契约程序集
/// （<c>AEAssist4.CombatRoutine.Contracts</c>、<c>AEAssist4.Jobs</c>、<c>AEAssist4.Scripting</c>）；
/// 绝不向时间轴脚本暴露宿主 Core、<c>Dalamud</c>、<c>FFXIVClientStructs</c> 或其他插件程序集。
/// </summary>
public static class TimelineScriptMetadataReferences
{
    private const string CoreAssemblySimpleName = "AEAssist4";

    private static readonly FrozenDictionary<string, string> TrustedPlatformAssemblyPaths = BuildTrustedPlatformAssemblyPaths();
    private static readonly HashDomainAssemblyEntry? CoreTpaFallbackEntry = TryBuildCoreTpaFallbackEntry();

    internal readonly record struct HashDomainAssemblyEntry(
        Assembly? Assembly,
        string FullName,
        string Location,
        Guid FallbackMvid);

    /// <summary>解析时间轴脚本编译可用的安全元数据引用集合（仅安全 TPA + Contracts/Jobs/Scripting，排除 Core/Dalamud/FFXIVClientStructs）。</summary>
    public static IReadOnlyList<MetadataReference> Resolve(
        string? coreAssemblyDirectory = null,
        Func<Assembly, string>? assemblyLocationSelector = null)
        => ScriptMetadataReferenceResolver.ResolveSafe(
            extraAssemblies: null,
            extraReferences: null,
            coreAssemblyDirectory: coreAssemblyDirectory,
            assemblyLocationSelector: assemblyLocationSelector);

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
            var location = ScriptSharedHelpers.GetSafeLocation(assembly);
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
            var location = ScriptSharedHelpers.GetSafeLocation(assembly);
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
            || name.StartsWith("DynScript_", StringComparison.Ordinal)
            || ScriptSharedHelpers.IsIsolatedOrCollectibleContext(AssemblyLoadContext.GetLoadContext(assembly)))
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
}
