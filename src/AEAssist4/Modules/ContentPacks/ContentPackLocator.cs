using System.Diagnostics.CodeAnalysis;
using AEAssist4.Framework.Log;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 官方内容包定位辅助（Pack v2）：从显式包目录、<c>Packs</c> 根、运行时根或包内任意子目录
/// （<c>global/...</c>、<c>duties/...</c>、<c>index/...</c>）解析官方包 <c>Packs/_official</c>
/// （或仓库源码 <c>data/packs/_official</c>）并构造 bundle-only 三层惰性解析器。
/// 运行期以 <see cref="ContentPackValidationMode.IndexOnly"/> 仅加载 L0 <c>pack.json</c>（0 个 L1/L2 读盘）；
/// 离线工具、安装生命周期与直接调用 <c>ContentPackResolver.Load</c> 默认仍保持 <see cref="ContentPackValidationMode.Full"/>。
/// 内置轻量快照缓存（按规范包目录路径 + <c>pack.json</c> 修改时间与长度），避免框架线程/加载边界重复校验。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Lightweight pack.json snapshot cache guarded by lock for deterministic reuse and parallel test safety.")]
public static class ContentPackLocator
{
    private static readonly StringComparer PathComparer = OperatingSystem.IsWindows()
        ? StringComparer.OrdinalIgnoreCase
        : StringComparer.Ordinal;

    private static readonly object CacheLock = new();
    private static readonly Dictionary<string, CacheEntry> Cache = new(PathComparer);
    private static readonly Dictionary<string, LoggedFailure> LoggedFailures = new(PathComparer);
    private static long _validationCount;

    private sealed class CacheEntry(long lastWriteTimeUtcTicks, long fileLength, ContentPackResolver resolver)
    {
        public long LastWriteTimeUtcTicks { get; } = lastWriteTimeUtcTicks;
        public long FileLength { get; } = fileLength;
        public ContentPackResolver Resolver { get; } = resolver;
    }

    private readonly record struct LoggedFailure(long LastWriteTimeUtcTicks, long FileLength, string Summary);

    /// <summary>累计执行的整包校验次数（供测试验证缓存复用与失效）。</summary>
    internal static long ValidationCount
    {
        get
        {
            lock (CacheLock)
                return _validationCount;
        }
    }

    /// <summary>清空内容包快照缓存，使下次定位重新校验磁盘上的 <c>pack.json</c> 并重新记录问题告警。</summary>
    public static void InvalidateCache()
    {
        lock (CacheLock)
        {
            Cache.Clear();
            LoggedFailures.Clear();
        }
    }

    /// <summary>由包目录/Packs 根/包内子目录构造解析器；找不到含 <c>pack.json</c> 的包目录返回 false。</summary>
    public static bool TryCreate(string? packPath, out ContentPackResolver resolver)
        => TryCreate(packPath, secondaryPath: null, out resolver);

    /// <summary>
    /// 依次尝试两个候选路径（如用户根与内置根）构造解析器；任一能解析到含 <c>pack.json</c> 的包目录即成功。
    /// 两者都找不到时返回 false，不回退任何旧根。
    /// </summary>
    public static bool TryCreate(string? primaryPath, string? secondaryPath, out ContentPackResolver resolver)
    {
        resolver = null!;
        if (!TryResolvePackDirectory(primaryPath, out var packDirectory)
            && !TryResolvePackDirectory(secondaryPath, out packDirectory))
            return false;
        resolver = GetOrLoadResolver(packDirectory);
        return true;
    }

    private static ContentPackResolver GetOrLoadResolver(string packDirectory)
    {
        var fullDir = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packDirectory));
        var manifestPath = Path.Combine(fullDir, "pack.json");

        long ticks = -1;
        long length = -1;
        var hasManifest = false;
        try
        {
            var info = new FileInfo(manifestPath);
            if (info.Exists)
            {
                hasManifest = true;
                ticks = info.LastWriteTimeUtc.Ticks;
                length = info.Length;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            hasManifest = false;
        }

        if (hasManifest)
        {
            lock (CacheLock)
            {
                if (Cache.TryGetValue(fullDir, out var cached)
                    && cached.LastWriteTimeUtcTicks == ticks
                    && cached.FileLength == length)
                {
                    return cached.Resolver;
                }
            }
        }

        var loaded = ContentPackResolver.Load([new ContentPackSource(fullDir)], ContentPackValidationMode.IndexOnly);
        string? warningSummary = null;

        lock (CacheLock)
        {
            _validationCount++;
            if (hasManifest && loaded.LoadIssues.Count == 0)
            {
                Cache[fullDir] = new CacheEntry(ticks, length, loaded);
                LoggedFailures.Remove(fullDir);
            }
            else
            {
                Cache.Remove(fullDir);
                if (loaded.LoadIssues.Count > 0)
                {
                    var summary = loaded.FormatLoadIssuesSummary();
                    var currentFailure = new LoggedFailure(ticks, length, summary);
                    if (!LoggedFailures.TryGetValue(fullDir, out var previous) || previous != currentFailure)
                    {
                        LoggedFailures[fullDir] = currentFailure;
                        warningSummary = summary;
                    }
                }
                else
                {
                    LoggedFailures.Remove(fullDir);
                }
            }
        }

        if (warningSummary is not null)
            CoreLogger.Warning($"Content pack validation failed for '{fullDir}': {warningSummary}");

        return loaded;
    }

    /// <summary>
    /// 将给定路径解析为包含 <c>pack.json</c> 的包目录。接受：包目录本身、其任意 Pack v2 子目录
    /// （如 <c>.../global/...</c>、<c>.../duties/&lt;dutyKey&gt;/timeline/jobs/&lt;acrId&gt;</c>、<c>.../index/...</c>）、
    /// <c>&lt;root&gt;/Packs/_official</c>、<c>&lt;root&gt;/Packs</c> 或 <c>&lt;root&gt;</c>。
    /// 仅按 <c>pack.json</c> 实际存在判定；不从仓库祖先自动探测 <c>data/packs</c>。
    /// </summary>
    public static bool TryResolvePackDirectory(string? path, out string packDirectory)
    {
        packDirectory = string.Empty;
        if (string.IsNullOrWhiteSpace(path))
            return false;
        string full;
        try
        {
            full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }

        if (!Directory.Exists(full))
            return false;

        var cursor = new DirectoryInfo(full);
        for (var depth = 0; depth < 8 && cursor is not null; depth++, cursor = cursor.Parent)
        {
            if (File.Exists(Path.Combine(cursor.FullName, "pack.json")))
            {
                packDirectory = cursor.FullName;
                return true;
            }

            var official = Path.Combine(cursor.FullName, "_official");
            if (File.Exists(Path.Combine(official, "pack.json")))
            {
                packDirectory = official;
                return true;
            }

            var nested = Path.Combine(cursor.FullName, "Packs", "_official");
            if (File.Exists(Path.Combine(nested, "pack.json")))
            {
                packDirectory = nested;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 由内容包目录校验其声明的全局 <c>duties/manifest</c>（<c>global/duties/manifest.json</c>）与
    /// <c>duties/metadata</c>（<c>global/duties/metadata.json</c>）均有效且共享同一包根，并返回包根 <c>&lt;packRoot&gt;</c>
    /// （供 <c>DutyDataCatalog.LoadFromDirectory(packRoot)</c> 直接消费）。
    /// </summary>
    public static bool TryResolvePackRootFromPack(string? path, out string packRoot)
    {
        packRoot = string.Empty;
        if (!TryResolvePackDirectory(path, out var packDirectory))
            return false;
        var resolver = GetOrLoadResolver(packDirectory);
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestResolution)
            || manifestResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(manifestResolution.AbsolutePath))
            return false;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/metadata", out var metadataResolution)
            || metadataResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(metadataResolution.AbsolutePath))
            return false;

        var normalizedPack = Path.TrimEndingDirectorySeparator(Path.GetFullPath(packDirectory));
        var expectedManifest = Path.GetFullPath(Path.Combine(normalizedPack, "global", "duties", "manifest.json"));
        var expectedMetadata = Path.GetFullPath(Path.Combine(normalizedPack, "global", "duties", "metadata.json"));
        var pathComparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;
        if (!string.Equals(Path.GetFullPath(manifestResolution.AbsolutePath), expectedManifest, pathComparison)
            || !string.Equals(Path.GetFullPath(metadataResolution.AbsolutePath), expectedMetadata, pathComparison)
            || !File.Exists(expectedManifest)
            || !File.Exists(expectedMetadata))
            return false;

        packRoot = normalizedPack;
        return true;
    }

    /// <summary>
    /// 兼容入口：校验包内 <c>duties/manifest</c> 与 <c>duties/metadata</c> 有效后返回 Pack v2 包根 <c>&lt;packRoot&gt;</c>
    /// （<c>DutyDataCatalog</c> 在 Pack v2 中以包根直接装载 <c>global/duties/manifest.json</c>）。
    /// </summary>
    public static bool TryResolveDutiesRootFromPack(string? path, out string dutiesRoot)
        => TryResolvePackRootFromPack(path, out dutiesRoot);
}
