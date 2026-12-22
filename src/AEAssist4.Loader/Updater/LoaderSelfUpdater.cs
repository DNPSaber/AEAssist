using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

namespace AEAssist4.Loader.Updater;

// Loader 自举替换结果摘要。
internal sealed record LoaderApplyResult(int UpdatedFiles, long UpdatedBytes, bool UsedRenameAside);

// Loader 自举更新器：只升级不降级，Windows 下遇到已映射 DLL 占用时走同目录改名旁路（rename-aside），并在下次启动清理残余。
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Loader self-update performs async HTTP and file IO on the boot-time background task.")]
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Loader self-update runs strictly serialized inside RuntimeUpdateService workflow gate.")]
internal sealed class LoaderSelfUpdater
{
    private const string OldFileMarker = ".loader-old-";
    private const string TempFileMarker = ".loader-tmp-";

    private readonly HttpContentClient _client;
    private readonly string _configDirectory;
    private readonly UpdateLog _log;

    public LoaderSelfUpdater(HttpContentClient client, string configDirectory, UpdateLog log)
    {
        _client = client;
        _configDirectory = configDirectory;
        _log = log;
    }

    // 允许单元测试确定性注入文件移动故障以覆盖 rename-aside 还原路径。
    internal Action<string, string, bool> MoveFile { get; set; } =
        static (src, dst, overwrite) => File.Move(src, dst, overwrite);

    // 读取嵌入在当前运行中 Loader 程序集里的发布版本号（由 csproj 从 version.json 写入）。
    public static string? CurrentReleaseVersion
    {
        get
        {
            foreach (var attr in typeof(Plugin).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>())
            {
                if (string.Equals(attr.Key, "LoaderReleaseVersion", StringComparison.Ordinal)
                    && UpdateVersionNumber.TryParse(attr.Value, out _))
                {
                    return attr.Value;
                }
            }

            return null;
        }
    }

    // 启动时尽最大努力清理上次自举改名旁路留下的 `.loader-old-*` 与未完成的 `.loader-tmp-*`。
    public static void CleanupArtifacts(string? loaderDirectory)
    {
        if (string.IsNullOrWhiteSpace(loaderDirectory) || !Directory.Exists(loaderDirectory))
            return;

        var directories = new[]
        {
            loaderDirectory,
            Path.Combine(loaderDirectory, "images"),
        };

        foreach (var dir in directories)
        {
            if (!Directory.Exists(dir))
                continue;

            DeleteMatchingFiles(dir, "*" + OldFileMarker + "*");
            DeleteMatchingFiles(dir, "*" + TempFileMarker + "*");
        }
    }

    public static string MapLoaderTarget(string loaderDirectory, string manifestPath)
    {
        if (!UpdatePathRules.TryNormalizeLoaderPath(manifestPath, out var normalized, out var error))
            throw new ArgumentException($"Invalid loader path '{manifestPath}': {error}", nameof(manifestPath));

        var relative = normalized["Loader/".Length..];
        var root = Path.GetFullPath(loaderDirectory);
        var combined = Path.GetFullPath(Path.Combine(root, relative.Replace('/', Path.DirectorySeparatorChar)));
        var rootPrefix = Path.TrimEndingDirectorySeparator(root) + Path.DirectorySeparatorChar;
        if (!combined.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException($"Loader path '{manifestPath}' escapes loader directory.", nameof(manifestPath));

        return combined;
    }

    // 巡检远端 Loader 包与本地运行版本及磁盘文件：严格单向（只升级，永不因切换旧版 Core 而降级）。
    public static UpdateLoaderStatus Inspect(
        UpdateLoaderPackage? package,
        string loaderDirectory,
        string? runningLoaderVersion,
        bool requiresReloadForSelectedCore)
    {
        if (package is null)
        {
            return new UpdateLoaderStatus(
                LoaderUpdateState.UpToDate,
                runningLoaderVersion,
                null,
                0,
                0,
                requiresReloadForSelectedCore);
        }

        if (UpdateVersionNumber.TryParse(runningLoaderVersion, out var runningVer)
            && UpdateVersionNumber.TryParse(package.Version, out var remoteVer)
            && remoteVer.CompareTo(runningVer) <= 0)
        {
            return new UpdateLoaderStatus(
                LoaderUpdateState.UpToDate,
                runningLoaderVersion,
                package.Version,
                0,
                0,
                requiresReloadForSelectedCore);
        }

        var pendingFiles = 0;
        long pendingBytes = 0;
        foreach (var file in package.Files)
        {
            var target = MapLoaderTarget(loaderDirectory, file.Path);
            if (!FileHashing.Matches(target, file.Size, file.Sha256))
            {
                pendingFiles++;
                pendingBytes += file.Size;
            }
        }

        if (pendingFiles > 0)
        {
            return new UpdateLoaderStatus(
                LoaderUpdateState.UpdateAvailable,
                runningLoaderVersion,
                package.Version,
                pendingFiles,
                pendingBytes,
                requiresReloadForSelectedCore);
        }

        return new UpdateLoaderStatus(
            LoaderUpdateState.PendingReload,
            runningLoaderVersion,
            package.Version,
            0,
            0,
            requiresReloadForSelectedCore);
    }

    public async Task<LoaderApplyResult> ApplyAsync(
        UpdateLoaderPackage package,
        string loaderDirectory,
        LoaderConfig config,
        Uri versionBaseUri,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var pending = new List<(UpdateFileEntry Entry, string Target)>();
        long totalBytes = 0;

        foreach (var file in package.Files)
        {
            var target = MapLoaderTarget(loaderDirectory, file.Path);
            if (FileHashing.Matches(target, file.Size, file.Sha256))
                continue;

            pending.Add((file, target));
            totalBytes += file.Size;
        }

        if (pending.Count == 0)
            return new LoaderApplyResult(0, 0, false);

        EnsureDirectoryWritable(loaderDirectory);

        var downloaded = new List<(UpdateFileEntry Entry, string Target, string TempPath)>(pending.Count);
        var completedFiles = 0;
        long completedBytes = 0;
        var totalFiles = pending.Count;

        progress?.Report(new UpdateProgress(
            UpdateOperationPhase.Downloading,
            0,
            totalFiles,
            0,
            totalBytes,
            null));

        try
        {
            foreach (var (entry, target) in pending)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var directory = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(directory))
                    Directory.CreateDirectory(directory);

                var tempPath = target + TempFileMarker + Guid.NewGuid().ToString("N")[..8];
                var fileUri = BuildFileUri(versionBaseUri, entry.Path);

                progress?.Report(new UpdateProgress(
                    UpdateOperationPhase.Downloading,
                    completedFiles,
                    totalFiles,
                    completedBytes,
                    totalBytes,
                    entry.Path));

                var perFileProgress = new SyncProgress<long>(delta =>
                {
                    var written = Interlocked.Add(ref completedBytes, delta);
                    progress?.Report(new UpdateProgress(
                        UpdateOperationPhase.Downloading,
                        Volatile.Read(ref completedFiles),
                        totalFiles,
                        written,
                        totalBytes,
                        entry.Path));
                });

                await _client.DownloadToAsync(
                    fileUri,
                    tempPath,
                    entry.Size,
                    entry.Sha256,
                    perFileProgress,
                    cancellationToken).ConfigureAwait(false);

                downloaded.Add((entry, target, tempPath));
                completedFiles++;

                progress?.Report(new UpdateProgress(
                    UpdateOperationPhase.Downloading,
                    completedFiles,
                    totalFiles,
                    Volatile.Read(ref completedBytes),
                    totalBytes,
                    entry.Path));
            }

            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.Applying,
                0,
                downloaded.Count,
                completedBytes,
                totalBytes,
                null));
            // 面板关闭取消入口后再检查一次，开始替换后必须完成整批文件。
            cancellationToken.ThrowIfCancellationRequested();
        }
        catch
        {
            DeleteTempList(downloaded.Select(static item => item.TempPath));
            throw;
        }

        var stamp = UpdateClock.UtcDateTime.ToString("yyyyMMddHHmmssfff");
        var backupDir = Path.Combine(_configDirectory, "RuntimeBackup", $"loader-{package.Version}-{stamp}");
        var applied = new List<AppliedEntry>(downloaded.Count);
        var usedRenameAside = false;

        try
        {
            foreach (var (entry, target, tempPath) in downloaded)
            {
                var existed = File.Exists(target);
                string? backupPath = null;
                if (existed && config.BackupBeforeUpdate)
                {
                    backupPath = Path.Combine(backupDir, "files", entry.Path.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(backupPath) ?? ".");
                    File.Copy(target, backupPath, overwrite: true);
                }

                string? renameAsidePath = null;
                var targetDir = Path.GetDirectoryName(target);
                if (!string.IsNullOrEmpty(targetDir))
                    Directory.CreateDirectory(targetDir);

                try
                {
                    MoveFile(tempPath, target, true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    if (!existed)
                        throw;

                    // Windows 允许对内存映射的运行中 DLL 执行同目录改名旁路，随后即可写入新文件。
                    renameAsidePath = $"{target}{OldFileMarker}{stamp}-{Guid.NewGuid().ToString("N")[..6]}";
                    MoveFile(target, renameAsidePath, true);
                    try
                    {
                        MoveFile(tempPath, target, false);
                    }
                    catch (Exception moveEx)
                    {
                        _log.Error($"Failed to place new Loader file into {target} after rename-aside: {moveEx.Message}");
                        if (File.Exists(renameAsidePath) && !File.Exists(target))
                        {
                            try
                            {
                                MoveFile(renameAsidePath, target, true);
                            }
                            catch (Exception restoreEx)
                            {
                                _log.Error($"Failed to restore Loader file from {renameAsidePath} to {target}: {restoreEx.Message}");
                            }
                        }

                        throw;
                    }

                    usedRenameAside = true;
                }

                applied.Add(new AppliedEntry(target, renameAsidePath, backupPath, existed));
                progress?.Report(new UpdateProgress(
                    UpdateOperationPhase.Applying,
                    applied.Count,
                    downloaded.Count,
                    completedBytes,
                    totalBytes,
                    entry.Path));
            }
        }
        catch (Exception ex)
        {
            _log.Error($"Loader self-update apply failed, rolling back: {ex.Message}");
            RollbackApplied(applied, downloaded);
            throw;
        }

        if (config.BackupBeforeUpdate)
            CleanupOldLoaderBackups(config.KeepBackupsDays);

        _log.Info($"Self-updated Loader to {package.Version} ({pending.Count} file(s), renameAside={usedRenameAside}).");
        return new LoaderApplyResult(pending.Count, totalBytes, usedRenameAside);
    }

    private void RollbackApplied(
        List<AppliedEntry> applied,
        List<(UpdateFileEntry Entry, string Target, string TempPath)> downloaded)
    {
        for (var i = applied.Count - 1; i >= 0; i--)
        {
            var entry = applied[i];
            try
            {
                if (!string.IsNullOrEmpty(entry.RenameAsidePath) && File.Exists(entry.RenameAsidePath))
                {
                    if (File.Exists(entry.TargetPath))
                    {
                        var discard = $"{entry.TargetPath}{TempFileMarker}rollback-{Guid.NewGuid().ToString("N")[..6]}";
                        MoveFile(entry.TargetPath, discard, true);
                        try
                        {
                            File.Delete(discard);
                        }
                        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                        {
                            // 下次启动清理。
                        }
                    }

                    MoveFile(entry.RenameAsidePath, entry.TargetPath, true);
                }
                else if (entry.Existed && !string.IsNullOrEmpty(entry.BackupPath) && File.Exists(entry.BackupPath))
                {
                    File.Copy(entry.BackupPath, entry.TargetPath, overwrite: true);
                }
                else if (!entry.Existed && File.Exists(entry.TargetPath))
                {
                    File.Delete(entry.TargetPath);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn($"Failed to rollback Loader file {entry.TargetPath}: {ex.Message}");
            }
        }

        DeleteTempList(downloaded.Select(static item => item.TempPath));
    }

    private static void EnsureDirectoryWritable(string loaderDirectory)
    {
        try
        {
            Directory.CreateDirectory(loaderDirectory);
            var probe = Path.Combine(loaderDirectory, $".write-probe-{Guid.NewGuid():N}{TempFileMarker}probe");
            using var _ = new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new UpdateException($"Loader directory is not writable for self-update: {loaderDirectory} ({ex.Message})");
        }
    }

    private static void DeleteTempList(IEnumerable<string> paths)
    {
        foreach (var path in paths)
        {
            try
            {
                if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 留给启动清理。
            }
        }
    }

    private static void DeleteMatchingFiles(string directory, string pattern)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(directory, pattern, SearchOption.TopDirectoryOnly))
            {
                try
                {
                    File.Delete(file);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 若仍被进程锁定，留待下次启动清理。
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 清理是尽力而为。
        }
    }

    private void CleanupOldLoaderBackups(int keepBackupsDays)
    {
        try
        {
            var root = Path.Combine(_configDirectory, "RuntimeBackup");
            if (!Directory.Exists(root))
                return;

            var loaderBackups = new DirectoryInfo(root)
                .GetDirectories("loader-*")
                .OrderByDescending(static dir => dir.CreationTimeUtc)
                .ToArray();

            var cutoff = UpdateClock.UtcDateTime.AddDays(-keepBackupsDays);
            for (var i = 3; i < loaderBackups.Length; i++)
            {
                var dir = loaderBackups[i];
                if (keepBackupsDays > 0 && dir.CreationTimeUtc >= cutoff)
                    continue;

                try
                {
                    dir.Delete(recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 清理失败不影响主流程。
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 同上。
        }
    }

    private static Uri BuildFileUri(Uri fileBaseUri, string relativePath)
    {
        var segments = relativePath.Split('/').Select(Uri.EscapeDataString);
        return new Uri(fileBaseUri, string.Join('/', segments));
    }

    private sealed record AppliedEntry(string TargetPath, string? RenameAsidePath, string? BackupPath, bool Existed);
}
