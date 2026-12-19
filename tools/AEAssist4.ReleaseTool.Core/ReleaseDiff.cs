namespace AEAssist4.ReleaseTool.Core;

// 本地清单与远端清单的差异：按 path+sha256 判定上传，只清理受管目录内的旧文件。
public static class ReleaseDiff
{
    public static ReleasePlan Compute(ReleaseManifest local, ReleaseManifest? remote, ReleaseDiffOptions options)
    {
        ArgumentNullException.ThrowIfNull(local);
        ArgumentNullException.ThrowIfNull(options);

        var plan = new ReleasePlan { FirstPublish = remote is null };
        var remoteByPath = (remote?.Files ?? [])
            .Concat(remote?.Loader?.Files ?? [])
            .ToDictionary(f => f.Path, StringComparer.OrdinalIgnoreCase);

        var localEntries = local.Files
            .Concat(local.Loader?.Files ?? []);

        var localPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in localEntries.OrderBy(f => f.Path, StringComparer.Ordinal))
        {
            localPaths.Add(file.Path);
            if (remoteByPath.TryGetValue(file.Path, out var existing)
                && existing.Size == file.Size
                && string.Equals(existing.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                plan.Unchanged.Add(file);
            }
            else
            {
                plan.AddUpload(file);
            }
        }

        if (remote is null || options.KeepStale)
            return plan;

        var activeAcrPackages = options.SelectedAcrPackages ?? ExtractLocalAcrPackages(local.Files);
        var staleFiles = remoteByPath.Values
            .Where(f => !localPaths.Contains(f.Path) && ShouldDelete(f.Path, activeAcrPackages))
            .OrderBy(f => f.Path, StringComparer.Ordinal);
        foreach (var file in staleFiles)
            plan.AddDelete(file);

        return plan;
    }

    // 只清理客户端受管目录（含官方 Timelines/_baseline/ 与 Loader/）；ACR 仅清理本次发布的包作用域，未选中或外部包保持原样。
    public static bool ShouldDelete(string path, IReadOnlyCollection<string>? selectedAcrPackages)
    {
        if (path.StartsWith("Core/", StringComparison.Ordinal)
            || path.StartsWith("Resources/", StringComparison.Ordinal)
            || path.StartsWith("TimelineSkills/", StringComparison.Ordinal)
            || path.StartsWith("Loader/", StringComparison.Ordinal)
            || (path.StartsWith("Timelines/_baseline/", StringComparison.Ordinal)
                && path.Length > "Timelines/_baseline/".Length))
        {
            return true;
        }

        if (!TryGetAcrPackageName(path, out var packageName))
            return false;

        return selectedAcrPackages is { Count: > 0 }
            && selectedAcrPackages.Contains(packageName, StringComparer.OrdinalIgnoreCase);
    }

    private static HashSet<string> ExtractLocalAcrPackages(IReadOnlyList<ReleaseFileEntry> files)
    {
        var packages = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in files)
        {
            if (TryGetAcrPackageName(file.Path, out var packageName))
                packages.Add(packageName);
        }

        return packages;
    }

    private static bool TryGetAcrPackageName(string path, out string packageName)
    {
        packageName = string.Empty;
        if (!path.StartsWith("ACR/", StringComparison.Ordinal))
            return false;

        var remainder = path["ACR/".Length..];
        var slash = remainder.IndexOf('/');
        if (slash <= 0 || slash == remainder.Length - 1)
            return false;

        packageName = remainder[..slash];
        return true;
    }
}
