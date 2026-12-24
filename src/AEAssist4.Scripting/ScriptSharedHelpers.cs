using System.Buffers;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;

namespace AEAssist4.Scripting;

/// <summary>
/// 脚本编译与隔离加载内部共享辅助：
/// 提供确定性源码排序与路径归一化、零分配 UTF-8 哈希追加、文件级元数据引用缓存、
/// 分段并发锁（防同哈希并发写盘撕裂并实现编译去重）、Roslyn/反射一致的回调方法键以及可回收 ALC 过滤。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Process-wide immutable file-backed MetadataReference cache and fixed 64-stripe lock array for atomic disk cache commits and compile deduplication.")]
internal static class ScriptSharedHelpers
{
    private const int StripeCount = 64;
    private static readonly object[] CacheStripes = CreateStripes();
    private static readonly ConcurrentDictionary<FileRefCacheKey, PortableExecutableReference> FileRefCache = new();

    private readonly record struct FileRefCacheKey(string FullPath, long LastWriteUtcTicks, long Length);

    private static object[] CreateStripes()
    {
        var stripes = new object[StripeCount];
        for (var i = 0; i < stripes.Length; i++)
            stripes[i] = new object();
        return stripes;
    }

    internal static object GetCacheLock(string cacheKeyPath)
    {
        var hash = StringComparer.OrdinalIgnoreCase.GetHashCode(cacheKeyPath);
        return CacheStripes[(hash & 0x7FFF_FFFF) % StripeCount];
    }

    internal static string NormalizeRelativePath(string path) =>
        string.IsNullOrEmpty(path) ? string.Empty : path.Replace('\\', '/');

    internal static T[] SortSourcesDeterministic<T>(IReadOnlyList<T> sources, Func<T, string> getRelativePath)
    {
        var copy = new T[sources.Count];
        for (var i = 0; i < sources.Count; i++)
            copy[i] = sources[i];

        if (copy.Length <= 1)
            return copy;

        Array.Sort(copy, (a, b) =>
        {
            var normA = NormalizeRelativePath(getRelativePath(a));
            var normB = NormalizeRelativePath(getRelativePath(b));
            var cmp = StringComparer.OrdinalIgnoreCase.Compare(normA, normB);
            return cmp != 0 ? cmp : StringComparer.Ordinal.Compare(normA, normB);
        });
        return copy;
    }

    internal static void AppendLengthPrefixedUtf8(IncrementalHash hash, string value)
    {
        var maxBytes = Encoding.UTF8.GetMaxByteCount(value.Length);
        Span<byte> lenBytes = stackalloc byte[4];

        if (maxBytes <= 256)
        {
            Span<byte> buf = stackalloc byte[256];
            var written = Encoding.UTF8.GetBytes(value, buf);
            BitConverter.TryWriteBytes(lenBytes, written);
            hash.AppendData(lenBytes);
            hash.AppendData(buf[..written]);
            return;
        }

        var rented = ArrayPool<byte>.Shared.Rent(maxBytes);
        try
        {
            var written = Encoding.UTF8.GetBytes(value, rented);
            BitConverter.TryWriteBytes(lenBytes, written);
            hash.AppendData(lenBytes);
            hash.AppendData(rented.AsSpan(0, written));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    internal static string GetSafeLocation(Assembly assembly)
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

    internal static string? TryFindAssemblyFile(string fileName, string? coreAssemblyDirectory)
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

    internal static PortableExecutableReference GetOrCreateFileReference(string path)
    {
        var fullPath = Path.GetFullPath(path);
        var info = new FileInfo(fullPath);
        var key = new FileRefCacheKey(fullPath, info.LastWriteTimeUtc.Ticks, info.Length);
        return FileRefCache.GetOrAdd(key, static k => MetadataReference.CreateFromFile(k.FullPath));
    }

    internal static bool IsIsolatedOrCollectibleContext(AssemblyLoadContext? context)
    {
        if (context is null)
            return false;
        if (CollectibleScriptLoadContext.IsIsolatedContext(context))
            return true;

        var typeName = context.GetType().Name;
        if (string.Equals(typeName, "CoreLoadContext", StringComparison.Ordinal)
            || string.Equals(typeName, "PluginLoadContext", StringComparison.Ordinal))
        {
            return false;
        }

        return context.IsCollectible;
    }

    internal static string GetClrMetadataName(INamedTypeSymbol symbol)
    {
        var orig = symbol.OriginalDefinition;
        if (orig.ContainingType is not null)
            return GetClrMetadataName(orig.ContainingType) + "+" + orig.MetadataName;

        var ns = orig.ContainingNamespace is { IsGlobalNamespace: false } n
            ? n.ToDisplayString()
            : string.Empty;
        return string.IsNullOrEmpty(ns) ? orig.MetadataName : ns + "." + orig.MetadataName;
    }

    internal static string GetClrTypeMetadataName(Type type)
    {
        var orig = type.IsGenericType ? type.GetGenericTypeDefinition() : type;
        if (orig.IsNested && orig.DeclaringType is { } declaring)
            return GetClrTypeMetadataName(declaring) + "+" + orig.Name;

        return string.IsNullOrEmpty(orig.Namespace) ? orig.Name : orig.Namespace + "." + orig.Name;
    }

    internal static string BuildHandlerKey(IMethodSymbol method)
    {
        var orig = method.OriginalDefinition;
        var owner = orig.ContainingType is not null
            ? GetClrMetadataName(orig.ContainingType)
            : "<global>";

        var isOverloaded = false;
        if (orig.ContainingType is { } containing)
        {
            var matchCount = 0;
            var members = containing.GetMembers(orig.MetadataName);
            for (var i = 0; i < members.Length; i++)
            {
                if (members[i] is IMethodSymbol && ++matchCount > 1)
                {
                    isOverloaded = true;
                    break;
                }
            }
        }

        if (orig.Arity == 0 && !isOverloaded)
            return $"{owner}::{orig.MetadataName}";

        var arity = orig.Arity > 0 ? $"`{orig.Arity}" : string.Empty;
        var sb = new StringBuilder(owner.Length + orig.MetadataName.Length + 32);
        sb.Append(owner).Append("::").Append(orig.MetadataName).Append(arity).Append('(');
        for (var i = 0; i < orig.Parameters.Length; i++)
        {
            if (i > 0)
                sb.Append(',');
            var p = orig.Parameters[i];
            AppendRoslynTypeSignature(sb, p.Type);
            if (p.RefKind != RefKind.None)
                sb.Append('&');
        }
        sb.Append(')');
        return sb.ToString();
    }

    internal static string BuildRuntimeHandlerKey(MethodInfo method)
    {
        var orig = method.IsGenericMethod ? method.GetGenericMethodDefinition() : method;
        var declaring = orig.DeclaringType;
        if (declaring is { IsGenericType: true, IsGenericTypeDefinition: false })
        {
            var openDeclaring = declaring.GetGenericTypeDefinition();
            var token = orig.MetadataToken;
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            foreach (var candidate in openDeclaring.GetMethods(flags))
            {
                if (candidate.MetadataToken == token)
                {
                    orig = candidate;
                    declaring = openDeclaring;
                    break;
                }
            }
        }

        var owner = declaring is not null
            ? GetClrTypeMetadataName(declaring)
            : "<global>";

        var isOverloaded = false;
        if (declaring is not null)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            var methods = declaring.GetMethods(flags);
            var matchCount = 0;
            for (var i = 0; i < methods.Length; i++)
            {
                if (string.Equals(methods[i].Name, orig.Name, StringComparison.Ordinal) && ++matchCount > 1)
                {
                    isOverloaded = true;
                    break;
                }
            }
        }

        var genericArgsLen = orig.IsGenericMethodDefinition ? orig.GetGenericArguments().Length : 0;
        if (genericArgsLen == 0 && !isOverloaded)
            return $"{owner}::{orig.Name}";

        var arity = genericArgsLen > 0 ? $"`{genericArgsLen}" : string.Empty;
        var parameters = orig.GetParameters();
        var sb = new StringBuilder(owner.Length + orig.Name.Length + 32);
        sb.Append(owner).Append("::").Append(orig.Name).Append(arity).Append('(');
        for (var i = 0; i < parameters.Length; i++)
        {
            if (i > 0)
                sb.Append(',');
            AppendRuntimeTypeSignature(sb, parameters[i].ParameterType);
        }
        sb.Append(')');
        return sb.ToString();
    }

    private static void AppendRoslynTypeSignature(StringBuilder sb, ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol tp:
                sb.Append(tp.TypeParameterKind == TypeParameterKind.Method ? "!!" : "!");
                sb.Append(tp.Ordinal);
                break;
            case IArrayTypeSymbol arr:
                AppendRoslynTypeSignature(sb, arr.ElementType);
                sb.Append('[');
                if (arr.Rank > 1)
                    sb.Append(',', arr.Rank - 1);
                sb.Append(']');
                break;
            case IPointerTypeSymbol ptr:
                AppendRoslynTypeSignature(sb, ptr.PointedAtType);
                sb.Append('*');
                break;
            case INamedTypeSymbol named:
                sb.Append(GetClrMetadataName(named));
                break;
            default:
                sb.Append(type.MetadataName);
                break;
        }
    }

    private static void AppendRuntimeTypeSignature(StringBuilder sb, Type type)
    {
        if (type.IsByRef)
        {
            AppendRuntimeTypeSignature(sb, type.GetElementType()!);
            sb.Append('&');
            return;
        }

        if (type.IsGenericParameter)
        {
            sb.Append(type.IsGenericMethodParameter ? "!!" : "!");
            sb.Append(type.GenericParameterPosition);
            return;
        }

        if (type.IsArray)
        {
            AppendRuntimeTypeSignature(sb, type.GetElementType()!);
            sb.Append('[');
            var rank = type.GetArrayRank();
            if (rank > 1)
                sb.Append(',', rank - 1);
            sb.Append(']');
            return;
        }

        if (type.IsPointer)
        {
            AppendRuntimeTypeSignature(sb, type.GetElementType()!);
            sb.Append('*');
            return;
        }

        sb.Append(GetClrTypeMetadataName(type));
    }

    internal static bool VerifyPdbSidecar(string cachePdbPath, byte[] pdbBytes)
    {
        var pdbShaPath = cachePdbPath + ".sha256";
        if (!File.Exists(pdbShaPath))
            return true;

        var expected = File.ReadAllText(pdbShaPath, Encoding.UTF8).Trim();
        if (expected.Length != 64)
            return false;

        var actual = Convert.ToHexStringLower(SHA256.HashData(pdbBytes));
        return string.Equals(expected, actual, StringComparison.OrdinalIgnoreCase);
    }

    internal static void TryWriteFileAtomic(string cacheDirectory, string targetPath, string shaPath, byte[] bytes)
    {
        string? tmpData = null;
        string? tmpSha = null;
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            tmpData = targetPath + suffix;
            tmpSha = shaPath + suffix;
            var shaHex = Convert.ToHexStringLower(SHA256.HashData(bytes));

            File.WriteAllBytes(tmpData, bytes);
            File.WriteAllText(tmpSha, shaHex, Encoding.ASCII);

            File.Move(tmpData, targetPath, overwrite: true);
            tmpData = null;
            File.Move(tmpSha, shaPath, overwrite: true);
            tmpSha = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 缓存回写失败不影响当前装载结果。
        }
        finally
        {
            TryDeleteTempFile(tmpData);
            TryDeleteTempFile(tmpSha);
        }
    }

    internal static void TryWriteCacheBundleAtomic(
        string cacheDirectory,
        string cacheDllPath,
        string cachePdbPath,
        string cacheShaPath,
        byte[] dllBytes,
        byte[] pdbBytes,
        string? cacheMetaPath = null,
        string? cacheMetaShaPath = null,
        byte[]? metaBytes = null)
    {
        string? tmpDll = null;
        string? tmpPdb = null;
        string? tmpPdbSha = null;
        string? tmpSha = null;
        string? tmpMeta = null;
        string? tmpMetaSha = null;
        try
        {
            Directory.CreateDirectory(cacheDirectory);
            var suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            var cachePdbShaPath = cachePdbPath + ".sha256";
            tmpDll = cacheDllPath + suffix;
            tmpPdb = cachePdbPath + suffix;
            tmpPdbSha = cachePdbShaPath + suffix;
            tmpSha = cacheShaPath + suffix;

            var dllShaHex = Convert.ToHexStringLower(SHA256.HashData(dllBytes));
            var pdbShaHex = Convert.ToHexStringLower(SHA256.HashData(pdbBytes));

            File.WriteAllBytes(tmpDll, dllBytes);
            File.WriteAllBytes(tmpPdb, pdbBytes);
            File.WriteAllText(tmpPdbSha, pdbShaHex, Encoding.ASCII);
            File.WriteAllText(tmpSha, dllShaHex, Encoding.ASCII);

            if (cacheMetaPath is not null && cacheMetaShaPath is not null && metaBytes is not null)
            {
                tmpMeta = cacheMetaPath + suffix;
                tmpMetaSha = cacheMetaShaPath + suffix;
                var metaShaHex = Convert.ToHexStringLower(SHA256.HashData(metaBytes));
                File.WriteAllBytes(tmpMeta, metaBytes);
                File.WriteAllText(tmpMetaSha, metaShaHex, Encoding.ASCII);
            }

            File.Move(tmpDll, cacheDllPath, overwrite: true);
            tmpDll = null;
            File.Move(tmpPdb, cachePdbPath, overwrite: true);
            tmpPdb = null;
            File.Move(tmpPdbSha, cachePdbShaPath, overwrite: true);
            tmpPdbSha = null;

            if (tmpMeta is not null && tmpMetaSha is not null && cacheMetaPath is not null && cacheMetaShaPath is not null)
            {
                File.Move(tmpMeta, cacheMetaPath, overwrite: true);
                tmpMeta = null;
                File.Move(tmpMetaSha, cacheMetaShaPath, overwrite: true);
                tmpMetaSha = null;
            }

            // .sha256 作为最终提交标记，确保 .dll / .pdb / .pdb.sha256 / .meta.json 完整落盘后才允许缓存命中。
            File.Move(tmpSha, cacheShaPath, overwrite: true);
            tmpSha = null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 磁盘缓存写盘失败不影响当前内存编译产物的正常使用。
        }
        finally
        {
            TryDeleteTempFile(tmpDll);
            TryDeleteTempFile(tmpPdb);
            TryDeleteTempFile(tmpPdbSha);
            TryDeleteTempFile(tmpMeta);
            TryDeleteTempFile(tmpMetaSha);
            TryDeleteTempFile(tmpSha);
        }
    }

    internal static void TryDeleteTempFile(string? path)
    {
        if (path is null)
            return;
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理临时文件失败不影响主流程。
        }
    }
}
