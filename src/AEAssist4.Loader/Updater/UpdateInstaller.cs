using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace AEAssist4.Loader.Updater;

// 一次安装事务的结果摘要。
internal sealed record ApplyResult(
    int DownloadedFiles,
    long DownloadedBytes,
    int DeletedFiles,
    string BackupDirectory);

// 文件应用器：备份 → 下载（临时文件+校验）→ 原子替换 → 写作用域状态 → 删旧受管文件。
// 任何一步失败都按作用域对应的事务日志（PendingApply / PendingModuleApply）恢复；崩溃后的恢复由服务在下次启动调用 Rollback/RollbackModule。
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Boot-time content update performs HTTP and file IO before Core starts.")]
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Download worker state is confined to the single background update task.")]
internal sealed class UpdateInstaller
{
    private const int ConcurrentDownloads = 4;
    private const long DiskSpaceHeadroom = 64L * 1024 * 1024;

    private readonly HttpContentClient _client;
    private readonly UpdateStateStore _stateStore;
    private readonly UpdateLog _log;

    public UpdateInstaller(HttpContentClient client, UpdateStateStore stateStore, UpdateLog log)
    {
        _client = client;
        _stateStore = stateStore;
        _log = log;
    }

    public async Task<ApplyResult> ApplyAsync(
        UpdatePlan plan,
        UpdateState state,
        LoaderConfig config,
        Uri fileBaseUri,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken)
    {
        var isModuleScope = plan.Scope is UpdatePlanScope.OptionalModule or UpdatePlanScope.OptionalModuleUninstall;
        var previousPending = isModuleScope ? state.PendingModuleApply : state.PendingApply;
        var backupDirectory = ResolveDistinctBackupDirectory(plan, previousPending);

        EnsureFreeSpace(plan, plan.Layout.RuntimeRoot);

        PendingApply pending;
        try
        {
            pending = CreatePendingApply(plan, state, config, backupDirectory, progress, cancellationToken, previousPending);
        }
        catch
        {
            CleanupNewBackupDirectory(backupDirectory, previousPending);
            throw;
        }

        SetPendingSlot(state, isModuleScope, pending);
        _stateStore.Save(state);

        var results = new DownloadedFile?[plan.ToDownload.Count];
        var completedFiles = 0;
        var completedBytes = 0L;
        var totalFiles = plan.ToDownload.Count;
        var totalBytes = plan.DownloadBytes;

        if (totalFiles > 0)
        {
            var semaphore = new SemaphoreSlim(ConcurrentDownloads, ConcurrentDownloads);
            using var downloadCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.Downloading,
                0,
                totalFiles,
                0,
                totalBytes,
                null));

            var tasks = new Task[totalFiles];
            var started = 0;
            var allCompleted = false;
            try
            {
                for (var i = 0; i < totalFiles; i++)
                {
                    var index = i;
                    var file = plan.ToDownload[i];
                    tasks[i] = Task.Run(
                        async () =>
                        {
                            await semaphore.WaitAsync(downloadCts.Token).ConfigureAwait(false);
                            try
                            {
                                var target = UpdatePlanner.MapTarget(plan.Layout, file.Path);
                                var tempPath = target + ".tmp-" + Guid.NewGuid().ToString("N");
                                var directory = Path.GetDirectoryName(target);
                                if (!string.IsNullOrEmpty(directory))
                                    Directory.CreateDirectory(directory);

                                var fileUri = BuildFileUri(fileBaseUri, file.Path);
                                progress?.Report(new UpdateProgress(
                                    UpdateOperationPhase.Downloading,
                                    Volatile.Read(ref completedFiles),
                                    totalFiles,
                                    Volatile.Read(ref completedBytes),
                                    totalBytes,
                                    file.Path));

                                var perFileProgress = new SyncProgress<long>(delta =>
                                {
                                    var written = Interlocked.Add(ref completedBytes, delta);
                                    progress?.Report(new UpdateProgress(
                                        UpdateOperationPhase.Downloading,
                                        Volatile.Read(ref completedFiles),
                                        totalFiles,
                                        written,
                                        totalBytes,
                                        file.Path));
                                });

                                var bytes = await _client.DownloadToAsync(
                                    fileUri,
                                    tempPath,
                                    file.Size,
                                    file.Sha256,
                                    perFileProgress,
                                    downloadCts.Token).ConfigureAwait(false);

                                results[index] = new DownloadedFile(file, tempPath, bytes);

                                var files = Interlocked.Increment(ref completedFiles);
                                progress?.Report(new UpdateProgress(
                                    UpdateOperationPhase.Downloading,
                                    files,
                                    totalFiles,
                                    Volatile.Read(ref completedBytes),
                                    totalBytes,
                                    file.Path));
                            }
                            catch
                            {
                                try { downloadCts.Cancel(); }
                                catch (ObjectDisposedException) { }
                                throw;
                            }
                            finally
                            {
                                semaphore.Release();
                            }
                        },
                        downloadCts.Token);
                    started = i + 1;
                }

                await Task.WhenAll(tasks).ConfigureAwait(false);
                allCompleted = true;
                cancellationToken.ThrowIfCancellationRequested();
            }
            catch
            {
                if (!allCompleted && started > 0)
                {
                    try { downloadCts.Cancel(); }
                    catch (ObjectDisposedException) { }

                    var running = new List<Task>(started);
                    for (var i = 0; i < started; i++)
                    {
                        if (tasks[i] is { } task)
                            running.Add(task);
                    }

                    if (running.Count > 0)
                    {
                        try
                        {
                            await Task.WhenAll(running).ConfigureAwait(false);
                        }
                        catch
                        {
                            // Preserve the original failure while draining started workers before releasing shared primitives.
                        }
                    }
                }

                DeleteTemporaryFiles(results);
                SetPendingSlot(state, isModuleScope, previousPending);
                _stateStore.Save(state);
                CleanupNewBackupDirectory(backupDirectory, previousPending);
                throw;
            }
            finally
            {
                semaphore.Dispose();
            }
        }

        if (cancellationToken.IsCancellationRequested)
        {
            DeleteTemporaryFiles(results);
            SetPendingSlot(state, isModuleScope, previousPending);
            _stateStore.Save(state);
            CleanupNewBackupDirectory(backupDirectory, previousPending);
            cancellationToken.ThrowIfCancellationRequested();
        }

        var applied = new List<DownloadedFile>(results.Length);
        if (results.Length > 0)
        {
            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.Applying,
                0,
                results.Length,
                completedBytes,
                totalBytes,
                null));

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                foreach (var item in results)
                {
                    if (item is null)
                        throw new UpdateException("A download completed without producing a file.");

                    var target = UpdatePlanner.MapTarget(plan.Layout, item.Entry.Path);
                    Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
                    File.Move(item.TempPath, target, overwrite: true);
                    applied.Add(item);

                    progress?.Report(new UpdateProgress(
                        UpdateOperationPhase.Applying,
                        applied.Count,
                        results.Length,
                        completedBytes,
                        totalBytes,
                        item.Entry.Path));
                }
            }
            catch (Exception ex)
            {
                _log.Error($"Apply failed, rolling back: {ex.Message}");
                RollbackInternal(state, plan.Layout, applied, results, isModuleScope);
                throw;
            }
        }

        var deleted = DeleteStaleFiles(plan, progress, completedBytes, totalBytes);
        if (plan.Scope is UpdatePlanScope.All or UpdatePlanScope.CoreOnly)
            deleted += MigrateLegacyFlatCoreFiles(plan, state);

        CommitStateForScope(plan, state, config);
        if (!isModuleScope && state.PendingApply is not null)
            state.PendingApply.ApplyCompleted = true;

        _stateStore.Save(state);

        if (isModuleScope)
            CleanupBackups(config.KeepBackupsDays, state);

        return new ApplyResult(plan.ToDownload.Count, plan.DownloadBytes, deleted, backupDirectory);
    }

    // 恢复 Core 的 `pendingApply`；返回 false 表示有文件恢复失败，保留日志供下次启动重试。
    public bool Rollback(UpdateState state, RuntimeLayoutSnapshot layout)
    {
        var pending = state.PendingApply;
        if (pending is null)
            return true;

        if (!RestorePendingEntries(pending, layout))
            return false;

        if (pending.HasPreviousSnapshot)
        {
            if (pending.Scope == UpdatePlanScope.CoreOnly)
            {
                RestoreCoreOnlySnapshot(state, pending);
            }
            else
            {
                state.ReleaseVersion = pending.PreviousReleaseVersion;
                state.ReleaseId = pending.PreviousReleaseId;
                state.ManagedFiles = [.. pending.PreviousManagedFiles];
                state.LocalFiles = pending.PreviousLocalFiles.ToDictionary(
                    pair => pair.Key,
                    pair => pair.Value,
                    StringComparer.OrdinalIgnoreCase);
            }
        }

        state.PendingApply = null;
        _stateStore.Save(state);
        return true;
    }

    // 恢复可选内容包的 `pendingModuleApply`；绝不触碰 Core 的版本、受管文件与 PendingApply。
    public bool RollbackModule(UpdateState state, RuntimeLayoutSnapshot layout)
    {
        var pending = state.PendingModuleApply;
        if (pending is null)
            return true;

        if (!RestorePendingEntries(pending, layout))
            return false;

        if (pending.HasPreviousSnapshot && !string.IsNullOrWhiteSpace(pending.TargetModuleId))
            RestoreOptionalModuleSnapshot(state, pending, pending.TargetModuleId);

        state.PendingModuleApply = null;
        _stateStore.Save(state);
        return true;
    }

    public void ConfirmCoreLoaded(UpdateState state, int keepBackupsDays)
    {
        if (state.PendingApply is not null)
        {
            state.PendingApply = null;
            _stateStore.Save(state);
        }

        CleanupBackups(keepBackupsDays, state);
    }

    public static void CleanupTemporaryFiles(RuntimeLayoutSnapshot layout)
    {
        foreach (var root in new[]
                 {
                     layout.CoreDirectory,
                     layout.ResourcesDirectory,
                     layout.TimelineSkillsDirectory,
                     layout.AcrRootDirectory,
                     layout.TimelinesDirectory,
                 })
        {
            try
            {
                if (!Directory.Exists(root))
                    continue;

                foreach (var path in Directory.EnumerateFiles(root, "*.tmp-*", SearchOption.AllDirectories))
                {
                    var info = new FileInfo(path);
                    if (UpdateClock.UtcDateTime - info.LastWriteTimeUtc > TimeSpan.FromHours(1))
                        info.Delete();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 清理是尽力而为。
            }
        }
    }

    private string ResolveDistinctBackupDirectory(UpdatePlan plan, PendingApply? previousPending)
    {
        var backupRoot = Path.TrimEndingDirectorySeparator(
            Path.GetFullPath(Path.Combine(_stateStore.ConfigDirectory, "RuntimeBackup")));
        var backupRootPrefix = backupRoot + Path.DirectorySeparatorChar;
        var baseName = ResolveBackupFolderName(plan);
        var candidate = EnsureUnderBackupRoot(Path.Combine(backupRoot, baseName), backupRoot, backupRootPrefix);

        var previousDir = !string.IsNullOrWhiteSpace(previousPending?.BackupDirectory)
            ? NormalizeDirectoryPath(previousPending.BackupDirectory)
            : null;

        if (!string.Equals(NormalizeDirectoryPath(candidate), previousDir, StringComparison.OrdinalIgnoreCase)
            && !Directory.Exists(candidate))
        {
            return candidate;
        }

        var stamp = UpdateClock.UtcDateTime.ToString("yyyyMMddHHmmssfff");
        for (var i = 0; i < 1000; i++)
        {
            var suffix = i == 0 ? stamp : $"{stamp}-{i}";
            var next = EnsureUnderBackupRoot(Path.Combine(backupRoot, $"{baseName}-{suffix}"), backupRoot, backupRootPrefix);
            if (!string.Equals(NormalizeDirectoryPath(next), previousDir, StringComparison.OrdinalIgnoreCase)
                && !Directory.Exists(next))
            {
                return next;
            }
        }

        return EnsureUnderBackupRoot(
            Path.Combine(backupRoot, $"{baseName}-{Guid.NewGuid().ToString("N")[..8]}"),
            backupRoot,
            backupRootPrefix);
    }

    private static string EnsureUnderBackupRoot(string candidatePath, string backupRoot, string backupRootPrefix)
    {
        var full = Path.GetFullPath(candidatePath);
        if (!full.StartsWith(backupRootPrefix, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException($"Backup directory '{full}' escapes '{backupRoot}'.");

        return full;
    }

    private static string ResolveBackupFolderName(UpdatePlan plan)
    {
        var baseId = !string.IsNullOrEmpty(plan.Manifest.ReleaseId)
            ? plan.Manifest.ReleaseId
            : UpdateClock.UtcDateTime.ToString("yyyyMMddHHmmss");
        if (!UpdateManifestParser.TryValidateReleaseId(baseId, out var releaseIdError))
            throw new UpdateException(releaseIdError ?? "Invalid manifest releaseId.");

        if (plan.Scope is UpdatePlanScope.OptionalModule or UpdatePlanScope.OptionalModuleUninstall)
        {
            var moduleId = string.IsNullOrEmpty(plan.TargetModuleId) ? "unknown" : plan.TargetModuleId;
            if (!UpdateManifestParser.TryValidateReleaseId(moduleId, out var moduleIdError))
                throw new UpdateException(moduleIdError ?? "Invalid target module id.");

            return $"{baseId}-mod-{moduleId}-{UpdateClock.UtcDateTime:yyyyMMddHHmmssfff}";
        }

        return baseId;
    }

    private static void SetPendingSlot(UpdateState state, bool isModuleScope, PendingApply? pending)
    {
        if (isModuleScope)
            state.PendingModuleApply = pending;
        else
            state.PendingApply = pending;
    }

    private bool RestorePendingEntries(PendingApply pending, RuntimeLayoutSnapshot layout)
    {
        var succeeded = true;
        foreach (var entry in pending.Entries)
        {
            try
            {
                var target = ResolvePendingTarget(layout, entry);
                if (entry.Existed)
                {
                    if (string.IsNullOrWhiteSpace(entry.BackupPath) || !File.Exists(entry.BackupPath))
                    {
                        // 用户关闭备份时没有可恢复副本：保留当前文件并视为已处理，避免 pendingApply 永久卡住。
                        _log.Warn($"Rollback backup missing for {entry.Path}; leaving the current file in place.");
                        continue;
                    }

                    Directory.CreateDirectory(Path.GetDirectoryName(target) ?? ".");
                    File.Copy(entry.BackupPath, target, overwrite: true);
                }
                else if (File.Exists(target))
                {
                    File.Delete(target);
                    RemoveEmptyDirectories(layout, Path.GetDirectoryName(target));
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException)
            {
                succeeded = false;
                _log.Error($"Rollback failed for {entry.Path}: {ex.Message}");
            }
        }

        return succeeded;
    }

    private static void RestoreCoreOnlySnapshot(UpdateState state, PendingApply pending)
    {
        var touchedPaths = new HashSet<string>(
            pending.Entries.Select(static entry => entry.Path),
            StringComparer.OrdinalIgnoreCase);

        var optionalIds = UpdatePathRules.CollectOptionalModuleIds(manifest: null, state);
        foreach (var key in pending.PreviousModuleVersions.Keys)
        {
            if (!string.Equals(key, "core", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "resources", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(key, "acr", StringComparison.OrdinalIgnoreCase))
            {
                optionalIds.Add(key);
            }
        }

        bool IsCorePath(string path)
        {
            if (touchedPaths.Contains(path))
                return true;

            var module = UpdatePathRules.GetModuleForPath(path);
            return module is not null && !optionalIds.Contains(module);
        }

        state.ReleaseVersion = pending.PreviousReleaseVersion;
        state.ReleaseId = pending.PreviousReleaseId;

        var mergedManaged = state.ManagedFiles
            .Where(path => !IsCorePath(path))
            .ToList();
        var seenManaged = new HashSet<string>(mergedManaged, StringComparer.OrdinalIgnoreCase);
        foreach (var prev in pending.PreviousManagedFiles)
        {
            if (IsCorePath(prev) && seenManaged.Add(prev))
                mergedManaged.Add(prev);
        }
        state.ManagedFiles = mergedManaged;

        var mergedLocal = new Dictionary<string, LocalFileStamp>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in state.LocalFiles)
        {
            if (!IsCorePath(pair.Key))
                mergedLocal[pair.Key] = pair.Value;
        }
        foreach (var pair in pending.PreviousLocalFiles)
        {
            if (IsCorePath(pair.Key))
                mergedLocal[pair.Key] = pair.Value;
        }
        state.LocalFiles = mergedLocal;
    }

    private static void RestoreOptionalModuleSnapshot(UpdateState state, PendingApply pending, string moduleId)
    {
        bool IsTargetModulePath(string path) =>
            string.Equals(UpdatePathRules.GetModuleForPath(path), moduleId, StringComparison.OrdinalIgnoreCase);

        var mergedManaged = state.ManagedFiles
            .Where(path => !IsTargetModulePath(path))
            .ToList();
        var seenManaged = new HashSet<string>(mergedManaged, StringComparer.OrdinalIgnoreCase);
        foreach (var prev in pending.PreviousManagedFiles)
        {
            if (IsTargetModulePath(prev) && seenManaged.Add(prev))
                mergedManaged.Add(prev);
        }
        state.ManagedFiles = mergedManaged;

        var mergedLocal = new Dictionary<string, LocalFileStamp>(StringComparer.OrdinalIgnoreCase);
        foreach (var pair in state.LocalFiles)
        {
            if (!IsTargetModulePath(pair.Key))
                mergedLocal[pair.Key] = pair.Value;
        }
        foreach (var pair in pending.PreviousLocalFiles)
        {
            if (IsTargetModulePath(pair.Key))
                mergedLocal[pair.Key] = pair.Value;
        }
        state.LocalFiles = mergedLocal;

        if (pending.PreviousModuleVersions.TryGetValue(moduleId, out var prevVersion))
            state.ModuleVersions[moduleId] = prevVersion;
        else
            state.ModuleVersions.Remove(moduleId);
    }

    private static void CommitStateForScope(UpdatePlan plan, UpdateState state, LoaderConfig config)
    {
        switch (plan.Scope)
        {
            case UpdatePlanScope.All:
                state.ReleaseVersion = plan.Manifest.ReleaseVersion;
                state.ReleaseId = plan.Manifest.ReleaseId;
                state.ManifestETag = plan.ManifestETag;
                state.RuntimeRoot = plan.Layout.RuntimeRoot;
                state.ManagedFiles = [.. plan.EffectivePaths];
                state.LastUpdatedUtc = UpdateClock.UtcNow;
                UpdateLocalFiles(plan, state);
                break;

            case UpdatePlanScope.CoreOnly:
                var optionalIds = UpdatePathRules.CollectOptionalModuleIds(plan.Manifest, state);

                bool IsPreservedOptional(string path)
                {
                    var module = UpdatePathRules.GetModuleForPath(path);
                    return module is not null && optionalIds.Contains(module);
                }

                var nextManaged = state.ManagedFiles
                    .Where(IsPreservedOptional)
                    .ToList();
                var seen = new HashSet<string>(nextManaged, StringComparer.OrdinalIgnoreCase);
                foreach (var path in plan.EffectivePaths)
                {
                    if (seen.Add(path))
                        nextManaged.Add(path);
                }

                var nextLocal = new Dictionary<string, LocalFileStamp>(StringComparer.OrdinalIgnoreCase);
                foreach (var pair in state.LocalFiles)
                {
                    if (IsPreservedOptional(pair.Key))
                        nextLocal[pair.Key] = pair.Value;
                }
                foreach (var file in plan.EffectiveFiles)
                {
                    var target = UpdatePlanner.MapTarget(plan.Layout, file.Path);
                    if (!FileHashing.TryReadStamp(target, out var stamp))
                        continue;

                    stamp.Size = file.Size;
                    stamp.Sha256 = file.Sha256;
                    nextLocal[file.Path] = stamp;
                }

                state.ReleaseVersion = plan.Manifest.ReleaseVersion;
                state.ReleaseId = plan.Manifest.ReleaseId;
                state.ManifestETag = plan.ManifestETag;
                state.RuntimeRoot = plan.Layout.RuntimeRoot;
                state.ManagedFiles = nextManaged;
                state.LocalFiles = nextLocal;
                state.LastUpdatedUtc = UpdateClock.UtcNow;
                break;

            case UpdatePlanScope.OptionalModule:
                if (string.IsNullOrWhiteSpace(plan.TargetModuleId))
                    break;

                CommitOptionalModuleInstall(plan, state, plan.TargetModuleId);
                state.PendingModuleApply = null;
                break;

            case UpdatePlanScope.OptionalModuleUninstall:
                if (string.IsNullOrWhiteSpace(plan.TargetModuleId))
                    break;

                CommitOptionalModuleUninstall(plan, state, plan.TargetModuleId);
                state.PendingModuleApply = null;
                break;
        }
    }

    private static void CommitOptionalModuleInstall(UpdatePlan plan, UpdateState state, string moduleId)
    {
        bool IsTarget(string path) =>
            string.Equals(UpdatePathRules.GetModuleForPath(path), moduleId, StringComparison.OrdinalIgnoreCase);

        var nextManaged = state.ManagedFiles.Where(path => !IsTarget(path)).ToList();
        var seen = new HashSet<string>(nextManaged, StringComparer.OrdinalIgnoreCase);
        foreach (var path in plan.EffectivePaths)
        {
            if (seen.Add(path))
                nextManaged.Add(path);
        }

        foreach (var key in state.LocalFiles.Keys.Where(IsTarget).ToList())
            state.LocalFiles.Remove(key);

        foreach (var file in plan.EffectiveFiles)
        {
            var target = UpdatePlanner.MapTarget(plan.Layout, file.Path);
            if (!FileHashing.TryReadStamp(target, out var stamp))
                continue;

            stamp.Size = file.Size;
            stamp.Sha256 = file.Sha256;
            state.LocalFiles[file.Path] = stamp;
        }

        state.ManagedFiles = nextManaged;
        state.RuntimeRoot ??= plan.Layout.RuntimeRoot;
        if (!string.IsNullOrWhiteSpace(plan.Manifest.ReleaseVersion))
            state.ModuleVersions[moduleId] = plan.Manifest.ReleaseVersion;

        if (state.EnabledOptionalModules is not null
            && !state.EnabledOptionalModules.Contains(moduleId, StringComparer.OrdinalIgnoreCase))
        {
            state.EnabledOptionalModules.Add(moduleId);
        }

        state.LastUpdatedUtc = UpdateClock.UtcNow;
    }

    private static void CommitOptionalModuleUninstall(UpdatePlan plan, UpdateState state, string moduleId)
    {
        bool IsTarget(string path) =>
            string.Equals(UpdatePathRules.GetModuleForPath(path), moduleId, StringComparison.OrdinalIgnoreCase);

        state.ManagedFiles = state.ManagedFiles.Where(path => !IsTarget(path)).ToList();

        foreach (var key in state.LocalFiles.Keys.Where(IsTarget).ToList())
            state.LocalFiles.Remove(key);

        state.ModuleVersions.Remove(moduleId);
        state.EnabledOptionalModules?.RemoveAll(id => string.Equals(id, moduleId, StringComparison.OrdinalIgnoreCase));
        state.LastUpdatedUtc = UpdateClock.UtcNow;
    }

    private static PendingApply CreatePendingApply(
        UpdatePlan plan,
        UpdateState state,
        LoaderConfig config,
        string backupDirectory,
        IProgress<UpdateProgress>? progress,
        CancellationToken cancellationToken,
        PendingApply? previousPending)
    {
        var isModuleScope = plan.Scope is UpdatePlanScope.OptionalModule or UpdatePlanScope.OptionalModuleUninstall;
        var inheritPrevious = !isModuleScope && previousPending is { HasPreviousSnapshot: true };

        var pending = new PendingApply
        {
            Scope = plan.Scope,
            TargetModuleId = plan.TargetModuleId,
            BackupDirectory = backupDirectory,
            HasPreviousSnapshot = true,
            PreviousReleaseVersion = inheritPrevious ? previousPending!.PreviousReleaseVersion : state.ReleaseVersion,
            PreviousReleaseId = inheritPrevious ? previousPending!.PreviousReleaseId : state.ReleaseId,
            PreviousManagedFiles = inheritPrevious ? [.. previousPending!.PreviousManagedFiles] : [.. state.ManagedFiles],
            PreviousLocalFiles = (inheritPrevious ? previousPending!.PreviousLocalFiles : state.LocalFiles).ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.OrdinalIgnoreCase),
            PreviousModuleVersions = (inheritPrevious ? previousPending!.PreviousModuleVersions : state.ModuleVersions).ToDictionary(
                pair => pair.Key,
                pair => pair.Value,
                StringComparer.OrdinalIgnoreCase),
        };

        Dictionary<string, PendingApplyEntry>? previousByPath = null;
        if (inheritPrevious)
        {
            previousByPath = new Dictionary<string, PendingApplyEntry>(StringComparer.OrdinalIgnoreCase);
            foreach (var prevEntry in previousPending!.Entries)
            {
                if (string.IsNullOrWhiteSpace(prevEntry.Path))
                    continue;

                if (!IsLegacyFlatPendingEntry(plan.Layout, prevEntry))
                    previousByPath.TryAdd(prevEntry.Path, prevEntry);
            }
        }

        var addedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var totalToBackup = plan.ToDownload.Count + plan.StaleManagedFiles.Count;
        var backedUp = 0;

        if (totalToBackup > 0)
        {
            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.BackingUp,
                0,
                totalToBackup,
                0,
                plan.DownloadBytes,
                null));
        }

        foreach (var file in plan.ToDownload)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddBackupEntry(pending, plan.Layout, config, backupDirectory, file.Path, previousByPath, addedPaths);
            backedUp++;
            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.BackingUp,
                backedUp,
                totalToBackup,
                0,
                plan.DownloadBytes,
                file.Path));
        }

        foreach (var stale in plan.StaleManagedFiles)
        {
            cancellationToken.ThrowIfCancellationRequested();
            AddBackupEntry(pending, plan.Layout, config, backupDirectory, stale, previousByPath, addedPaths);
            backedUp++;
            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.BackingUp,
                backedUp,
                totalToBackup,
                0,
                plan.DownloadBytes,
                stale));
        }

        if (!isModuleScope)
        {
            foreach (var managed in state.ManagedFiles)
            {
                cancellationToken.ThrowIfCancellationRequested();
                AddLegacyFlatCoreBackupEntry(pending, plan.Layout, backupDirectory, managed);
            }
        }

        if (inheritPrevious)
        {
            var existingTargets = new HashSet<string>(
                pending.Entries.Select(entry => Path.GetFullPath(
                    !string.IsNullOrWhiteSpace(entry.TargetPath)
                        ? entry.TargetPath
                        : UpdatePlanner.MapTarget(plan.Layout, entry.Path))),
                StringComparer.OrdinalIgnoreCase);

            foreach (var prevEntry in previousPending!.Entries)
            {
                if (string.IsNullOrWhiteSpace(prevEntry.Path))
                    continue;

                var isLegacyFlat = IsLegacyFlatPendingEntry(plan.Layout, prevEntry);
                if (!isLegacyFlat)
                {
                    if (!addedPaths.Add(prevEntry.Path))
                        continue;
                }
                else
                {
                    var prevTarget = Path.GetFullPath(prevEntry.TargetPath!);
                    if (!existingTargets.Add(prevTarget))
                        continue;
                }

                cancellationToken.ThrowIfCancellationRequested();
                ClonePreviousBackupEntry(pending, plan.Layout, backupDirectory, prevEntry, isLegacyFlat);
            }
        }

        return pending;
    }

    private static bool IsLegacyFlatPendingEntry(RuntimeLayoutSnapshot layout, PendingApplyEntry entry)
    {
        if (string.IsNullOrWhiteSpace(entry.TargetPath) || string.IsNullOrWhiteSpace(entry.Path))
            return false;

        var canonical = UpdatePlanner.MapTarget(layout, entry.Path);
        return !string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.TargetPath)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(canonical)),
            StringComparison.OrdinalIgnoreCase);
    }

    private static void AddBackupEntry(
        PendingApply pending,
        RuntimeLayoutSnapshot layout,
        LoaderConfig config,
        string backupDirectory,
        string path,
        Dictionary<string, PendingApplyEntry>? previousByPath,
        HashSet<string> addedPaths)
    {
        if (!addedPaths.Add(path))
            return;

        if (previousByPath is not null && previousByPath.TryGetValue(path, out var prevEntry))
        {
            ClonePreviousBackupEntry(pending, layout, backupDirectory, prevEntry, isLegacyFlat: false);
            return;
        }

        var target = UpdatePlanner.MapTarget(layout, path);
        var existed = File.Exists(target);
        string? backupPath = null;

        if (existed && config.BackupBeforeUpdate)
        {
            var backupDirPrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(backupDirectory))
                + Path.DirectorySeparatorChar;
            backupPath = Path.GetFullPath(
                Path.Combine(backupDirectory, "files", path.Replace('/', Path.DirectorySeparatorChar)));
            if (!backupPath.StartsWith(backupDirPrefix, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException($"Backup path '{backupPath}' escapes '{backupDirectory}'.");

            Directory.CreateDirectory(Path.GetDirectoryName(backupPath) ?? ".");
            File.Copy(target, backupPath, overwrite: true);
        }

        pending.Entries.Add(new PendingApplyEntry
        {
            Path = path,
            Existed = existed,
            BackupPath = backupPath,
            TargetPath = target,
        });
    }

    private static void AddLegacyFlatCoreBackupEntry(
        PendingApply pending,
        RuntimeLayoutSnapshot layout,
        string backupDirectory,
        string path)
    {
        if (!path.StartsWith("Core/", StringComparison.Ordinal))
            return;

        var relativeCore = path["Core/".Length..];
        if (relativeCore.Length == 0)
            return;

        string target;
        try
        {
            target = UpdatePlanner.MapTarget(layout, path);
        }
        catch (ArgumentException)
        {
            return;
        }
        var legacy = Path.Combine(
            layout.RuntimeRoot,
            relativeCore.Replace('/', Path.DirectorySeparatorChar));
        if (string.Equals(
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(target)),
                Path.TrimEndingDirectorySeparator(Path.GetFullPath(legacy)),
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!File.Exists(legacy))
            return;

        foreach (var entry in pending.Entries)
        {
            if (!string.IsNullOrWhiteSpace(entry.TargetPath)
                && string.Equals(entry.TargetPath, legacy, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }
        }

        var backupDirPrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(backupDirectory))
            + Path.DirectorySeparatorChar;
        var backupPath = Path.GetFullPath(
            Path.Combine(backupDirectory, "legacy-flat", relativeCore.Replace('/', Path.DirectorySeparatorChar)));
        if (!backupPath.StartsWith(backupDirPrefix, StringComparison.OrdinalIgnoreCase))
            throw new UpdateException($"Backup path '{backupPath}' escapes '{backupDirectory}'.");

        Directory.CreateDirectory(Path.GetDirectoryName(backupPath) ?? ".");
        File.Copy(legacy, backupPath, overwrite: true);

        pending.Entries.Add(new PendingApplyEntry
        {
            Path = path,
            Existed = true,
            BackupPath = backupPath,
            TargetPath = legacy,
        });
    }

    private static void ClonePreviousBackupEntry(
        PendingApply pending,
        RuntimeLayoutSnapshot layout,
        string backupDirectory,
        PendingApplyEntry prevEntry,
        bool isLegacyFlat)
    {
        string? newBackupPath = null;
        if (prevEntry.Existed
            && !string.IsNullOrWhiteSpace(prevEntry.BackupPath)
            && File.Exists(prevEntry.BackupPath))
        {
            var backupDirPrefix = Path.TrimEndingDirectorySeparator(Path.GetFullPath(backupDirectory))
                + Path.DirectorySeparatorChar;
            var relative = isLegacyFlat && prevEntry.Path.StartsWith("Core/", StringComparison.Ordinal)
                ? prevEntry.Path["Core/".Length..]
                : prevEntry.Path;
            var subFolder = isLegacyFlat ? "legacy-flat" : "files";
            newBackupPath = Path.GetFullPath(
                Path.Combine(backupDirectory, subFolder, relative.Replace('/', Path.DirectorySeparatorChar)));
            if (!newBackupPath.StartsWith(backupDirPrefix, StringComparison.OrdinalIgnoreCase))
                throw new UpdateException($"Backup path '{newBackupPath}' escapes '{backupDirectory}'.");

            Directory.CreateDirectory(Path.GetDirectoryName(newBackupPath) ?? ".");
            File.Copy(prevEntry.BackupPath, newBackupPath, overwrite: true);
        }

        var target = !string.IsNullOrWhiteSpace(prevEntry.TargetPath)
            ? prevEntry.TargetPath
            : UpdatePlanner.MapTarget(layout, prevEntry.Path);

        pending.Entries.Add(new PendingApplyEntry
        {
            Path = prevEntry.Path,
            Existed = prevEntry.Existed,
            BackupPath = newBackupPath,
            TargetPath = target,
        });
    }

    // 旧版把 `Core/*` 平铺在运行时根目录（Loader 旁边）；规范布局要求它们位于 `{root}/Core`。
    // 成功应用后清掉这些平铺副本，使更新后的目录布局与本地构建、发布包一致；只删除「上次受管且
    // 规范位置已存在新副本」的文件，失败仅告警（下次更新重试），删除边界仍是运行时根目录内的文件。
    private int MigrateLegacyFlatCoreFiles(UpdatePlan plan, UpdateState state)
    {
        var migrated = 0;
        foreach (var path in state.ManagedFiles)
        {
            if (!path.StartsWith("Core/", StringComparison.Ordinal))
                continue;

            try
            {
                var target = UpdatePlanner.MapTarget(plan.Layout, path);
                var legacy = Path.Combine(
                    plan.Layout.RuntimeRoot,
                    path["Core/".Length..].Replace('/', Path.DirectorySeparatorChar));
                if (string.Equals(
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(target)),
                        Path.TrimEndingDirectorySeparator(Path.GetFullPath(legacy)),
                        StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!File.Exists(legacy))
                    continue;

                // 规范位置已有新副本才迁移；本次不再发布的文件（旧平铺副本）也一并清掉。
                var published = plan.EffectivePaths.Contains(path, StringComparer.OrdinalIgnoreCase);
                if (published && !File.Exists(target))
                    continue;

                File.Delete(legacy);
                migrated++;
                RemoveEmptyDirectories(plan.Layout, Path.GetDirectoryName(legacy));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException or ArgumentException)
            {
                _log.Warn($"Could not move legacy flat core file {path} into Core/: {ex.Message}");
            }
        }

        return migrated;
    }

    private static string ResolvePendingTarget(RuntimeLayoutSnapshot layout, PendingApplyEntry entry)
    {
        if (!string.IsNullOrWhiteSpace(entry.TargetPath))
            return entry.TargetPath;

        // 旧状态文件没有 TargetPath：可能是平铺布局写入的，优先回滚到仍然存在的平铺副本。
        var target = UpdatePlanner.MapTarget(layout, entry.Path);
        if (File.Exists(target) || !entry.Path.StartsWith("Core/", StringComparison.Ordinal))
            return target;

        var legacy = Path.Combine(
            layout.RuntimeRoot,
            entry.Path["Core/".Length..].Replace('/', Path.DirectorySeparatorChar));
        return File.Exists(legacy) ? legacy : target;
    }

    private int DeleteStaleFiles(
        UpdatePlan plan,
        IProgress<UpdateProgress>? progress,
        long completedBytes,
        long totalBytes)
    {
        var totalStale = plan.StaleManagedFiles.Count;
        if (totalStale == 0)
            return 0;

        progress?.Report(new UpdateProgress(
            UpdateOperationPhase.Cleaning,
            0,
            totalStale,
            completedBytes,
            totalBytes,
            null));

        var deleted = 0;
        var processed = 0;
        foreach (var stale in plan.StaleManagedFiles)
        {
            processed++;
            try
            {
                var target = UpdatePlanner.MapTarget(plan.Layout, stale);
                if (File.Exists(target))
                {
                    File.Delete(target);
                    deleted++;
                }

                RemoveEmptyDirectories(plan.Layout, Path.GetDirectoryName(target));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or UpdateException)
            {
                _log.Warn($"Could not delete stale managed file {stale}: {ex.Message}");
            }

            progress?.Report(new UpdateProgress(
                UpdateOperationPhase.Cleaning,
                processed,
                totalStale,
                completedBytes,
                totalBytes,
                stale));
        }

        return deleted;
    }

    private static void UpdateLocalFiles(UpdatePlan plan, UpdateState state)
    {
        state.LocalFiles = new Dictionary<string, LocalFileStamp>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in plan.EffectiveFiles)
        {
            var target = UpdatePlanner.MapTarget(plan.Layout, file.Path);
            if (!FileHashing.TryReadStamp(target, out var stamp))
                continue;

            stamp.Size = file.Size;
            stamp.Sha256 = file.Sha256;
            state.LocalFiles[file.Path] = stamp;
        }
    }

    private void RollbackInternal(
        UpdateState state,
        RuntimeLayoutSnapshot layout,
        List<DownloadedFile> applied,
        DownloadedFile?[] results,
        bool isModuleScope)
    {
        foreach (var item in applied)
        {
            try
            {
                var target = UpdatePlanner.MapTarget(layout, item.Entry.Path);
                if (File.Exists(target))
                    File.Delete(target);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _log.Warn($"Could not remove partially applied file {item.Entry.Path}: {ex.Message}");
            }
        }

        foreach (var item in results)
        {
            if (item is null || applied.Contains(item))
                continue;

            try
            {
                if (File.Exists(item.TempPath))
                    File.Delete(item.TempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 临时文件留在下次启动清理。
            }
        }

        var restored = isModuleScope ? RollbackModule(state, layout) : Rollback(state, layout);
        if (!restored)
            _log.Warn("Rollback did not fully restore all files; the next launch will retry.");
    }

    private static void DeleteTemporaryFiles(DownloadedFile?[] results)
    {
        foreach (var item in results)
        {
            if (item is null)
                continue;

            try
            {
                if (File.Exists(item.TempPath))
                    File.Delete(item.TempPath);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 留给启动清理。
            }
        }
    }

    private static void RemoveEmptyDirectories(RuntimeLayoutSnapshot layout, string? directory)
    {
        if (string.IsNullOrEmpty(directory))
            return;

        var roots = new[]
        {
            Path.GetFullPath(layout.CoreDirectory),
            Path.GetFullPath(layout.ResourcesDirectory),
            Path.GetFullPath(layout.TimelineSkillsDirectory),
            Path.GetFullPath(layout.AcrRootDirectory),
            Path.GetFullPath(layout.TimelinesDirectory),
        };

        var current = Path.GetFullPath(directory);
        while (true)
        {
            if (roots.Any(root => string.Equals(Path.TrimEndingDirectorySeparator(root), Path.TrimEndingDirectorySeparator(current), StringComparison.OrdinalIgnoreCase)))
                return;

            if (!Directory.Exists(current) || Directory.EnumerateFileSystemEntries(current).Any())
                return;

            Directory.Delete(current);
            current = Path.GetDirectoryName(current) ?? string.Empty;
            if (string.IsNullOrEmpty(current))
                return;
        }
    }

    private static Uri BuildFileUri(Uri fileBaseUri, string relativePath)
    {
        var segments = relativePath.Split('/').Select(Uri.EscapeDataString);
        return new Uri(fileBaseUri, string.Join('/', segments));
    }

    private static void EnsureFreeSpace(UpdatePlan plan, string runtimeRoot)
    {
        try
        {
            var existingBytes = 0L;
            foreach (var file in plan.ToDownload)
            {
                var target = UpdatePlanner.MapTarget(plan.Layout, file.Path);
                var info = new FileInfo(target);
                if (info.Exists)
                    existingBytes += info.Length;
            }

            foreach (var stale in plan.StaleManagedFiles)
            {
                var info = new FileInfo(UpdatePlanner.MapTarget(plan.Layout, stale));
                if (info.Exists)
                    existingBytes += info.Length;
            }

            var required = plan.DownloadBytes + existingBytes + DiskSpaceHeadroom;
            var root = Path.GetPathRoot(Path.GetFullPath(runtimeRoot));
            if (string.IsNullOrEmpty(root))
                return;

            var drive = new DriveInfo(root);
            if (drive.AvailableFreeSpace < required)
            {
                throw new UpdateException(
                    $"Not enough disk space on {root}: need about {UpdateManifestParser.FormatSize(required)}, " +
                    $"available {UpdateManifestParser.FormatSize(drive.AvailableFreeSpace)}.");
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 拿不到磁盘信息时不阻断；实际写入失败会走回滚。
        }
    }

    private static void CleanupNewBackupDirectory(string backupDirectory, PendingApply? previousPending)
    {
        try
        {
            var fullBackup = NormalizeDirectoryPath(backupDirectory);
            var fullPrevious = !string.IsNullOrWhiteSpace(previousPending?.BackupDirectory)
                ? NormalizeDirectoryPath(previousPending.BackupDirectory)
                : null;
            if (string.Equals(fullBackup, fullPrevious, StringComparison.OrdinalIgnoreCase))
                return;

            if (Directory.Exists(fullBackup))
                Directory.Delete(fullBackup, recursive: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            // 清理临时备份目录是尽力而为。
        }
    }

    private static void AddProtectedBackupDir(HashSet<string> set, string? path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return;

        try
        {
            set.Add(NormalizeDirectoryPath(path));
        }
        catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
        {
            // 忽略非法路径。
        }
    }

    private static string NormalizeDirectoryPath(string path) =>
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));

    private void CleanupBackups(int keepBackupsDays, UpdateState? state = null)
    {
        try
        {
            var root = Path.Combine(_stateStore.ConfigDirectory, "RuntimeBackup");
            if (!Directory.Exists(root))
                return;

            var protectedDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            AddProtectedBackupDir(protectedDirs, state?.PendingApply?.BackupDirectory);
            AddProtectedBackupDir(protectedDirs, state?.PendingModuleApply?.BackupDirectory);

            var directories = new DirectoryInfo(root)
                .GetDirectories()
                .Where(dir => !dir.Name.StartsWith("loader-", StringComparison.OrdinalIgnoreCase)
                    && !protectedDirs.Contains(NormalizeDirectoryPath(dir.FullName)))
                .OrderByDescending(static directory => directory.CreationTimeUtc)
                .ToArray();

            var cutoff = UpdateClock.UtcDateTime.AddDays(-keepBackupsDays);
            for (var i = 3; i < directories.Length; i++)
            {
                var directory = directories[i];
                if (keepBackupsDays > 0 && directory.CreationTimeUtc >= cutoff)
                    continue;

                try
                {
                    directory.Delete(recursive: true);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 备份清理失败不影响结果。
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 同上。
        }
    }

    private sealed record DownloadedFile(UpdateFileEntry Entry, string TempPath, long Bytes);
}
