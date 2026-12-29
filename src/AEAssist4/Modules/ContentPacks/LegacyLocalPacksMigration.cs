namespace AEAssist4.ContentPacks;

/// <summary>旧版 <c>Packs/local/{duties,timeline}</c> 非破坏迁移结果。</summary>
public sealed record LegacyLocalMigrationResult(
    bool Migrated,
    int MovedFileCount,
    int SkippedFileCount,
    IReadOnlyList<string> MovedPaths,
    IReadOnlyList<string> SkippedPaths,
    string TargetDirectory);

/// <summary>
/// 旧版 <c>Packs/local/duties</c> 与 <c>Packs/local/timeline</c> 检测与非破坏迁移工具：
/// 仅识别不含 <c>draft.json</c> 的旧式自由目录，绝不误伤合法本地稿 <c>Packs/local/&lt;draftId&gt;/draft.json</c>；
/// 迁移时按相对路径移入 <c>&lt;studioWorkspaceDir&gt;/migrated-local/{duties,timeline}</c>，绝不删除或覆盖既有文件。
/// </summary>
public static class LegacyLocalPacksMigration
{
    private const string LocalFolderName = "local";
    private const string MigratedFolderName = "migrated-local";
    private const string DraftManifestFileName = "draft.json";

    private static readonly string[] LegacySubFolders = ["duties", "timeline"];

    /// <summary>返回存在且非空、且不是合法本地稿目录的旧版 <c>Packs/local/{duties,timeline}</c> 路径列表。</summary>
    public static IReadOnlyList<string> FindLegacyLocalFolders(string? packsRoot)
    {
        if (string.IsNullOrWhiteSpace(packsRoot))
            return [];

        var localRoot = Path.Combine(packsRoot, LocalFolderName);
        if (!Directory.Exists(localRoot) || OfficialPackTrustAnchor.IsReparsePoint(localRoot))
            return [];

        var found = new List<string>(LegacySubFolders.Length);
        foreach (var sub in LegacySubFolders)
        {
            var candidate = Path.Combine(localRoot, sub);
            if (!IsLegacyFolder(candidate))
                continue;

            if (DirectoryContainsAnyFile(candidate))
                found.Add(candidate);
        }

        return found;
    }

    /// <summary>检测指定 <paramref name="packsRoot"/> 下是否存在旧版 <c>Packs/local/duties</c> 或 <c>Packs/local/timeline</c> 文件。</summary>
    public static bool HasLegacyLocalFolders(string? packsRoot)
        => FindLegacyLocalFolders(packsRoot).Count > 0;

    /// <summary>
    /// 非破坏性地将旧版 <c>Packs/local/{duties,timeline}</c> 文件迁移到
    /// <c>&lt;studioWorkspaceDir&gt;/migrated-local/{duties,timeline}</c>。
    /// 目标位置已存在同名文件时跳过并保留源文件；合法的 <c>Packs/local/&lt;draftId&gt;/draft.json</c> 目录不会被触碰。
    /// </summary>
    public static LegacyLocalMigrationResult MigrateLegacyLocalFolders(string packsRoot, string studioWorkspaceDir)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(packsRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(studioWorkspaceDir);

        var targetRoot = Path.GetFullPath(Path.Combine(studioWorkspaceDir, MigratedFolderName));
        var legacyFolders = FindLegacyLocalFolders(packsRoot);
        if (legacyFolders.Count == 0)
            return new LegacyLocalMigrationResult(false, 0, 0, [], [], targetRoot);

        var moved = new List<string>();
        var skipped = new List<string>();

        foreach (var legacyDir in legacyFolders)
        {
            var subName = Path.GetFileName(Path.TrimEndingDirectorySeparator(legacyDir));
            var destBase = Path.Combine(targetRoot, subName);

            var files = EnumerateFilesSkippingReparsePoints(legacyDir);
            foreach (var sourceFile in files)
            {
                var rel = Path.GetRelativePath(legacyDir, sourceFile);
                var destFile = Path.Combine(destBase, rel);

                if (File.Exists(destFile))
                {
                    skipped.Add(sourceFile);
                    continue;
                }

                var destParent = Path.GetDirectoryName(destFile);
                if (!string.IsNullOrEmpty(destParent))
                    Directory.CreateDirectory(destParent);

                MoveFileSafe(sourceFile, destFile);
                moved.Add(destFile);
            }

            RemoveEmptyDirectoriesBottomUp(legacyDir);
        }

        return new LegacyLocalMigrationResult(
            Migrated: moved.Count > 0,
            MovedFileCount: moved.Count,
            SkippedFileCount: skipped.Count,
            MovedPaths: moved,
            SkippedPaths: skipped,
            TargetDirectory: targetRoot);
    }

    private static bool IsLegacyFolder(string dir)
    {
        if (!Directory.Exists(dir) || OfficialPackTrustAnchor.IsReparsePoint(dir))
            return false;

        // 任何包含 draft.json 的目录视为受管本地稿，绝不误判为旧版自由目录。
        if (File.Exists(Path.Combine(dir, DraftManifestFileName)))
            return false;

        return true;
    }

    private static bool DirectoryContainsAnyFile(string root)
    {
        try
        {
            return EnumerateFilesSkippingReparsePoints(root).Count > 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static List<string> EnumerateFilesSkippingReparsePoints(string root)
    {
        var results = new List<string>();
        var stack = new Stack<string>();
        stack.Push(root);

        while (stack.Count > 0)
        {
            var current = stack.Pop();
            if (OfficialPackTrustAnchor.IsReparsePoint(current))
                continue;

            foreach (var file in Directory.EnumerateFiles(current, "*", SearchOption.TopDirectoryOnly))
            {
                if (!OfficialPackTrustAnchor.IsReparsePoint(file))
                    results.Add(file);
            }

            foreach (var sub in Directory.EnumerateDirectories(current, "*", SearchOption.TopDirectoryOnly))
            {
                if (!OfficialPackTrustAnchor.IsReparsePoint(sub))
                    stack.Push(sub);
            }
        }

        results.Sort(StringComparer.Ordinal);
        return results;
    }

    private static void MoveFileSafe(string sourceFile, string destFile)
    {
        try
        {
            File.Move(sourceFile, destFile, overwrite: false);
        }
        catch (IOException) when (!File.Exists(destFile))
        {
            // 跨卷迁移兜底：先复制并核验 SHA-256，一致后才移除源文件。
            var srcHash = ContentPackPathPolicy.Sha256File(sourceFile);
            var tempDest = $"{destFile}.{Guid.NewGuid():N}.tmp";
            try
            {
                File.Copy(sourceFile, tempDest, overwrite: false);
                var dstHash = ContentPackPathPolicy.Sha256File(tempDest);
                if (!string.Equals(srcHash, dstHash, StringComparison.Ordinal))
                    throw new IOException($"Hash verification failed while migrating '{sourceFile}'.");

                File.Move(tempDest, destFile, overwrite: false);
                File.Delete(sourceFile);
            }
            finally
            {
                if (File.Exists(tempDest))
                {
                    try { File.Delete(tempDest); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }
    }

    private static void RemoveEmptyDirectoriesBottomUp(string root)
    {
        try
        {
            if (!Directory.Exists(root) || OfficialPackTrustAnchor.IsReparsePoint(root))
                return;

            var dirs = Directory.GetDirectories(root, "*", SearchOption.AllDirectories)
                .OrderByDescending(static p => p.Length)
                .ToArray();
            foreach (var dir in dirs)
            {
                if (!Directory.EnumerateFileSystemEntries(dir).Any())
                    Directory.Delete(dir, recursive: false);
            }

            if (!Directory.EnumerateFileSystemEntries(root).Any())
                Directory.Delete(root, recursive: false);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
