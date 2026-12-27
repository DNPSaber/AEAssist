using System.Globalization;
using System.IO.Compression;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>
/// 时间轴仓库归档安装器：把整仓 zip 安全地解包到 <c>Timelines/.staging/</c>，
/// 校验 <c>timeline-repo.json</c> 与目录结构后原子替换 <c>Timelines/&lt;repositoryId&gt;/</c>。
/// </summary>
public static class TimelineRepositoryInstaller
{
    /// <summary>暂存目录名（位于 <c>Timelines/</c> 下，被加载器忽略）。</summary>
    public const string StagingFolderName = ".staging";

    /// <summary>仓库更新前的轮转备份目录名（位于 <c>Timelines/</c> 下，被加载器忽略且不被 <see cref="PruneStaleFolders"/> 清理）。</summary>
    public const string BackupsFolderName = ".backups";

    /// <summary>每个仓库在 <see cref="BackupsFolderName"/> 中最多保留的更新前备份份数。</summary>
    public const int MaxBackupsPerRepository = 3;

    private const string BackupTimeFormat = "yyyyMMdd-HHmmss.fffffff";
    private const string LegacyBackupTimeFormat = "yyyyMMdd-HHmmss";
    private static long _lastRetirementTicks;

    /// <summary>单个归档允许的最大条目数。</summary>
    public const int MaxArchiveEntries = 4096;

    /// <summary>单个文件允许的最大解压字节数。</summary>
    public const long MaxEntryBytes = 64L * 1024 * 1024;

    /// <summary>整仓允许的最大解压字节数。</summary>
    public const long MaxTotalBytes = 256L * 1024 * 1024;

    /// <summary>
    /// 解包归档到暂存目录并校验清单：<c>timeline-repo.json</c> 必须位于仓库根（允许 GitHub/Gitee 归档的单层外层目录），
    /// <c>id</c> 必须等于 <paramref name="repositoryId"/>，且至少包含 <c>encounters/</c> 或 <c>jobs/</c>。
    /// 失败时清理暂存目录并返回 <see langword="false"/>。
    /// </summary>
    public static bool TryStageArchive(
        Stream archiveStream,
        string timelinesRoot,
        string repositoryId,
        out string? stagedDirectory,
        out TimelineRepositoryManifest? manifest,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(archiveStream);
        ArgumentException.ThrowIfNullOrWhiteSpace(timelinesRoot);

        stagedDirectory = null;
        manifest = null;

        if (!TimelineRepositoryLayout.TryValidateRepositoryId(repositoryId, out var idError))
        {
            error = idError;
            return false;
        }

        if (TimelineRepositoryLayout.IsBaselineRepositoryId(repositoryId))
        {
            error = $"'{TimelineRepositoryLayout.BaselineRepositoryId}' is reserved for the official timeline repository.";
            return false;
        }

        var stagingRoot = Path.Combine(Path.GetFullPath(timelinesRoot), StagingFolderName);
        var staging = Path.Combine(stagingRoot, $"{repositoryId}-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(stagingRoot);
            ExtractArchive(archiveStream, staging, out var extractError);
            if (extractError is not null)
                return Fail(staging, out stagedDirectory, out error, extractError);

            var manifestPath = Path.Combine(staging, TimelineRepositoryLayout.ManifestFileName);
            if (!File.Exists(manifestPath))
            {
                return Fail(staging, out stagedDirectory, out error,
                    $"archive does not contain '{TimelineRepositoryLayout.ManifestFileName}' at repository root");
            }

            byte[] manifestBytes;
            try
            {
                manifestBytes = File.ReadAllBytes(manifestPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                return Fail(staging, out stagedDirectory, out error, $"manifest read failed: {ex.Message}");
            }

            if (!TimelineRepositoryLayout.TryParseManifest(manifestBytes, out manifest, out var manifestError))
                return Fail(staging, out stagedDirectory, out error, manifestError);

            if (!string.Equals(manifest!.Id, repositoryId, StringComparison.OrdinalIgnoreCase))
            {
                return Fail(staging, out stagedDirectory, out error,
                    $"manifest id '{manifest.Id}' does not match requested repository id '{repositoryId}'");
            }

            if (!Directory.Exists(Path.Combine(staging, TimelineRepositoryLayout.EncountersFolderName))
                && !Directory.Exists(Path.Combine(staging, TimelineRepositoryLayout.JobsFolderName)))
            {
                return Fail(staging, out stagedDirectory, out error, "repository has neither encounters/ nor jobs/");
            }

            stagedDirectory = staging;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return Fail(staging, out stagedDirectory, out error, ex.Message);
        }
    }

    /// <summary>原子替换仓库，成功后归档旧版本。</summary>
    public static void CommitStagedFolder(string timelinesRoot, string repositoryId, string stagedDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(timelinesRoot);
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryId);
        ArgumentException.ThrowIfNullOrWhiteSpace(stagedDirectory);
        if (!HasManifest(stagedDirectory))
            throw new InvalidDataException("Missing or empty staged timeline manifest.");

        var root = Path.GetFullPath(timelinesRoot);
        Directory.CreateDirectory(root);

        var target = Path.Combine(root, repositoryId);
        var retiredUtc = NextRetirementTime();
        var stamp = retiredUtc.ToString(BackupTimeFormat, CultureInfo.InvariantCulture);
        var backup = Path.Combine(root, $".{repositoryId}.bak.{stamp}-{Guid.NewGuid():N}");
        var movedOld = false;

        try
        {
            if (Directory.Exists(target))
            {
                Directory.Move(target, backup);
                movedOld = true;
            }

            Directory.Move(stagedDirectory, target);
        }
        catch
        {
            if (movedOld && !Directory.Exists(target) && Directory.Exists(backup))
            {
                try { Directory.Move(backup, target); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
            throw;
        }

        if (movedOld)
            ArchivePreviousBackup(root, repositoryId, backup, retiredUtc);
    }

    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Backup folder timestamps are generated on a background repository installer path, outside any combat frame.")]
    private static DateTime NextRetirementTime()
    {
        // 连续归档受阻时也要区分同一系统时钟刻度内的多次替换。
        var ticks = DateTime.UtcNow.Ticks;
        while (true)
        {
            var last = Volatile.Read(ref _lastRetirementTicks);
            var next = Math.Max(ticks, last + 1);
            if (Interlocked.CompareExchange(ref _lastRetirementTicks, next, last) == last)
                return new DateTime(next, DateTimeKind.Utc);
        }
    }

    private static void ArchivePreviousBackup(string root, string repositoryId, string backupDirectory, DateTime retiredUtc, bool retry = false)
    {
        if (!Directory.Exists(backupDirectory))
            return;

        try
        {
            var backupsRoot = Path.Combine(root, BackupsFolderName);
            Directory.CreateDirectory(backupsRoot);

            var prefix = repositoryId + "-";
            var existing = Directory.EnumerateDirectories(backupsRoot)
                .Select(path => (Path: path, Time: ReadBackupTime(Path.GetFileName(path), prefix)))
                .Where(static entry => entry.Time.HasValue)
                .ToArray();

            // 系统时钟重复同一刻度时，仍按更新顺序排列备份。
            if (!retry && existing.Max(static entry => entry.Time) is { } latest && latest >= retiredUtc)
            {
                if (latest == DateTime.MaxValue)
                    return;
                retiredUtc = latest.AddTicks(1);
            }
            var stamp = retiredUtc.ToString(BackupTimeFormat, CultureInfo.InvariantCulture);
            var suffix = Guid.NewGuid().ToString("N")[..6];
            var archivePath = Path.Combine(backupsRoot, $"{repositoryId}-{stamp}-{suffix}");
            Directory.Move(backupDirectory, archivePath);

            // 延迟归档的旧备份不能挤掉较新的版本。
            foreach (var expired in existing.Append((Path: archivePath, Time: (DateTime?)retiredUtc))
                         .OrderByDescending(static entry => entry.Time)
                         .Skip(MaxBackupsPerRepository))
                TryDelete(expired.Path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 原地保留旧版本，供后续重试归档。
        }
    }

    private static bool HasManifest(string directory) =>
        new FileInfo(Path.Combine(directory, TimelineRepositoryLayout.ManifestFileName)) is { Exists: true, Length: > 0 };

    private static DateTime? ReadBackupTime(string name, string prefix)
    {
        if (name.Length <= prefix.Length + 7 || !name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            || name[^7] != '-' || !name[^6..].All(char.IsAsciiHexDigit))
            return null;

        var stamp = name.AsSpan(prefix.Length, name.Length - prefix.Length - 7);
        var format = stamp.Length == LegacyBackupTimeFormat.Length ? LegacyBackupTimeFormat : BackupTimeFormat;
        return DateTime.TryParseExact(stamp, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var time)
            ? time : null;
    }

    /// <summary>删除第三方仓库目录；官方 <c>_baseline</c> 与无清单目录一律拒绝。</summary>
    public static bool Uninstall(string timelinesRoot, string repositoryId)
    {
        if (!TimelineRepositoryLayout.TryValidateRepositoryId(repositoryId, out _)
            || TimelineRepositoryLayout.IsBaselineRepositoryId(repositoryId))
            return false;

        var target = Path.Combine(Path.GetFullPath(timelinesRoot), repositoryId);
        if (!Directory.Exists(target))
            return false;

        var info = TimelineRepositoryLayout.ReadRepository(target);
        if (!info.HasManifest || info.Official)
            return false;

        TryDelete(target);
        return !Directory.Exists(target);
    }

    /// <summary>清理超过保留期的暂存/备份目录（<paramref name="maxAgeMinutes"/> 之外）。</summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Staging-folder age is evaluated on a background installer path, outside any combat frame.")]
    public static void PruneStaleFolders(string timelinesRoot, int maxAgeMinutes = 60) =>
        PruneStaleFoldersBefore(timelinesRoot, DateTime.UtcNow.AddMinutes(-Math.Max(1, maxAgeMinutes)));

    internal static void PruneStaleFoldersBefore(string timelinesRoot, DateTime cutoffUtc)
    {
        var root = Path.GetFullPath(timelinesRoot);
        if (!Directory.Exists(root))
            return;

        foreach (var directory in Directory.EnumerateDirectories(root, ".*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(Path.TrimEndingDirectorySeparator(directory));
            try
            {
                if (string.Equals(name, StagingFolderName, StringComparison.OrdinalIgnoreCase))
                {
                    if (Directory.GetLastWriteTimeUtc(directory) <= cutoffUtc)
                        TryDelete(directory);
                    continue;
                }

                var marker = name.LastIndexOf(".bak.", StringComparison.OrdinalIgnoreCase);
                if (!name.StartsWith('.') || marker <= 1)
                    continue;

                var token = name.AsSpan(marker + 5);
                if (token.Length < 32 || !Guid.TryParseExact(token[^32..], "N", out _))
                    continue;

                // 目录移动保留安装时的修改时间，只有旧格式需要回退到该时间。
                DateTime retiredUtc;
                if (token.Length == 32)
                    retiredUtc = Directory.GetLastWriteTimeUtc(directory);
                else if (token.Length != BackupTimeFormat.Length + 33 || token[^33] != '-'
                    || !DateTime.TryParseExact(token[..^33], BackupTimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out retiredUtc))
                    continue;
                if (retiredUtc > cutoffUtc)
                    continue;

                var id = name[1..marker];
                if (TimelineRepositoryLayout.TryValidateRepositoryId(id, out _)
                    && !TimelineRepositoryLayout.IsBaselineRepositoryId(id)
                    && HasManifest(Path.Combine(root, id)))
                    ArchivePreviousBackup(root, id, directory, retiredUtc, retry: true);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 清理失败不影响安装流程。
            }
        }
    }

    private static bool Fail(string staging, out string? stagedDirectory, out string? error, string? message = null)
    {
        stagedDirectory = null;
        error = message;
        TryDelete(staging);
        return false;
    }

    private static void ExtractArchive(Stream archiveStream, string staging, out string? error)
    {
        error = null;
        long totalBytes = 0;

        using var archive = new ZipArchive(archiveStream, ZipArchiveMode.Read, leaveOpen: true);
        if (archive.Entries.Count > MaxArchiveEntries)
        {
            error = $"archive contains more than {MaxArchiveEntries} entries";
            return;
        }

        var entries = new List<(ZipArchiveEntry Entry, string Path)>(archive.Entries.Count);
        foreach (var entry in archive.Entries)
        {
            var relativePath = NormalizeEntryPath(entry.FullName);
            if (relativePath is null)
            {
                error = $"archive contains an unsafe entry path '{entry.FullName}'";
                return;
            }

            if (relativePath.Length == 0)
                continue;

            if (IsSymbolicLink(entry))
            {
                error = $"archive contains a symbolic link '{entry.FullName}'";
                return;
            }

            entries.Add((entry, relativePath));
        }

        var prefix = ResolveRootPrefix(entries);
        var stagingRoot = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;

        foreach (var (entry, path) in entries)
        {
            if (path.EndsWith('/') || !path.StartsWith(prefix, StringComparison.Ordinal))
                continue;

            var relativePath = path[prefix.Length..];
            var destination = Path.GetFullPath(Path.Combine(stagingRoot, relativePath));
            if (!destination.StartsWith(stagingRoot, StringComparison.OrdinalIgnoreCase))
            {
                error = $"archive entry '{entry.FullName}' escapes the staging directory";
                return;
            }

            if (entry.Length < 0)
            {
                error = $"archive entry '{entry.FullName}' has a negative length";
                return;
            }

            if (entry.Length > MaxEntryBytes)
            {
                error = $"archive entry '{entry.FullName}' exceeds the {MaxEntryBytes} byte limit";
                return;
            }

            if (entry.Length > MaxTotalBytes - totalBytes)
            {
                error = $"archive exceeds the {MaxTotalBytes} byte extraction limit";
                return;
            }

            var directory = Path.GetDirectoryName(destination);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            using var source = entry.Open();
            using var target = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
            var buffer = new byte[16 * 1024];
            long entryBytes = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                if (read > MaxEntryBytes - entryBytes)
                {
                    error = $"archive entry '{entry.FullName}' exceeds the {MaxEntryBytes} byte limit";
                    return;
                }

                if (read > MaxTotalBytes - totalBytes)
                {
                    error = $"archive exceeds the {MaxTotalBytes} byte extraction limit";
                    return;
                }

                entryBytes += read;
                totalBytes += read;
                target.Write(buffer, 0, read);
            }
        }
    }

    private static string ResolveRootPrefix(List<(ZipArchiveEntry Entry, string Path)> entries)
    {
        // GitHub/Gitee 归档会在所有条目外套一层 `<repo>-<branch>/`；清单只可能出现在根或该单层目录内。
        var firstSegments = new HashSet<string>(StringComparer.Ordinal);
        var rootsWithManifest = new List<string>();

        foreach (var (_, path) in entries)
        {
            var slash = path.IndexOf('/');
            if (slash < 0)
            {
                if (string.Equals(path, TimelineRepositoryLayout.ManifestFileName, StringComparison.OrdinalIgnoreCase))
                    rootsWithManifest.Add(string.Empty);
                continue;
            }

            var first = path[..slash];
            firstSegments.Add(first);
            if (string.Equals(path[(slash + 1)..], TimelineRepositoryLayout.ManifestFileName, StringComparison.OrdinalIgnoreCase))
                rootsWithManifest.Add(first + "/");
        }

        if (rootsWithManifest.Contains(string.Empty, StringComparer.Ordinal))
            return string.Empty;

        if (rootsWithManifest.Count == 1 && firstSegments.Count == 1)
            return rootsWithManifest[0];

        return string.Empty;
    }

    private static string? NormalizeEntryPath(string fullName)
    {
        if (string.IsNullOrWhiteSpace(fullName))
            return null;

        var path = fullName.Replace('\\', '/');
        if (path.StartsWith('/') || path.Contains(':'))
            return null;

        foreach (var ch in path)
        {
            if (ch < 0x20 || ch == 0x7F)
                return null;
        }

        var segments = path.Split('/');
        foreach (var segment in segments)
        {
            if (string.Equals(segment, "..", StringComparison.Ordinal))
                return null;
        }

        return path;
    }

    private static bool IsSymbolicLink(ZipArchiveEntry entry)
    {
        const int UnixFileTypeMask = 0xF000;
        const int UnixSymbolicLink = 0xA000;
        var mode = (entry.ExternalAttributes >> 16) & UnixFileTypeMask;
        return mode == UnixSymbolicLink;
    }

    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
                Directory.Delete(directory, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 尽力而为：残留目录由 PruneStaleFolders 清理。
        }
    }
}
