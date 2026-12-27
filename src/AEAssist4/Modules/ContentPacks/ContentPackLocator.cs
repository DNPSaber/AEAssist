namespace AEAssist4.ContentPacks;

/// <summary>
/// 官方内容包定位辅助：从显式包目录、<c>Packs</c> 根、运行时根或包内 <c>duties</c>/<c>timeline</c> 目录解析
/// 官方包 <c>Packs/_official</c>（或仓库源码 <c>data/packs/_official</c>）并构造 bundle-only 解析器。
/// 旧 <c>Duties/</c>、<c>Timelines/_baseline/</c> 根已退役，不参与定位/回退；也不从仓库祖先自动发现（仓库内 <c>.tmp</c> 等临时根不会被误判）。
/// </summary>
public static class ContentPackLocator
{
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
        resolver = ContentPackResolver.Load([new ContentPackSource(Path.GetFullPath(packDirectory))]);
        return true;
    }

    /// <summary>
    /// 将给定路径解析为包含 <c>pack.json</c> 的包目录。接受：包目录本身、其任意子目录（如 <c>.../duties</c>、
    /// <c>.../timeline/jobs/...</c>）、<c>&lt;root&gt;/Packs/_official</c> 或 <c>&lt;root&gt;/Packs</c>、<c>&lt;root&gt;</c>。
    /// 仅按 pack.json 实际存在判定；不从仓库祖先自动探测 <c>data/packs</c>。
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
    /// 由内容包目录解析其声明的 duties 根：static <c>duties/manifest</c> 与 <c>duties/metadata</c> 必须均为
    /// <c>Kind==Pack</c> 且同根存在；bundle 布局下返回 <c>&lt;packDir&gt;/duties</c>（官方包即 <c>Packs/_official/duties</c>）。
    /// 失败返回 false（不再回退旧 Duties 根）。
    /// </summary>
    public static bool TryResolveDutiesRootFromPack(string? path, out string dutiesRoot)
    {
        dutiesRoot = string.Empty;
        if (!TryResolvePackDirectory(path, out var packDirectory))
            return false;
        var resolver = ContentPackResolver.Load([new ContentPackSource(packDirectory)]);
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/manifest", out var manifestResolution)
            || manifestResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(manifestResolution.AbsolutePath))
            return false;
        if (!resolver.TryResolve("@global", ContentPackRoles.Static, "duties/metadata", out var metadataResolution)
            || metadataResolution.Kind != ContentPackResolutionKind.Pack
            || string.IsNullOrWhiteSpace(metadataResolution.AbsolutePath))
            return false;

        var root = Path.GetDirectoryName(Path.GetFullPath(manifestResolution.AbsolutePath));
        if (string.IsNullOrWhiteSpace(root))
            return false;
        var expectedMetadata = Path.GetFullPath(Path.Combine(root, "metadata", "duties.json"));
        if (!string.Equals(Path.GetFullPath(metadataResolution.AbsolutePath), expectedMetadata, StringComparison.OrdinalIgnoreCase)
            || !File.Exists(Path.Combine(root, "manifest.json"))
            || !File.Exists(expectedMetadata))
            return false;
        dutiesRoot = root;
        return true;
    }
}
