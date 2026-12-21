using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;


namespace AEAssist4.Loader.Updater;

// 清单校验、更新进度节流、Ready 快照构建、文件锁与路径/版本解析辅助方法。
internal sealed partial class RuntimeUpdateService
{
    private async Task<CachedManifest> EnsureManifestAsync(Uri indexUri, string version, CancellationToken cancellationToken)
    {
        if (_manifestCache.TryGetValue(version, out var cached))
            return cached;

        return await LoadAndValidateManifestAsync(indexUri, version, cancellationToken).ConfigureAwait(false);
    }

    private async Task<CachedManifest> LoadAndValidateManifestAsync(
        Uri indexUri,
        string version,
        CancellationToken cancellationToken)
    {
        var manifestUri = new Uri(new Uri(indexUri, "./"), version + "/manifest.json");
        var fetch = await _client.GetManifestAsync(manifestUri, null, cancellationToken).ConfigureAwait(false);
        if (fetch.Body is null)
            throw new UpdateException("Version manifest response did not include a body.");

        if (!UpdateManifestParser.TryParse(fetch.Body, out var manifest, out var manifestError) || manifest is null)
            throw new UpdateException(manifestError ?? "Invalid manifest.");

        if (!string.Equals(manifest.ReleaseVersion, version, StringComparison.Ordinal))
            throw new UpdateException($"Version manifest declares '{manifest.ReleaseVersion}', expected '{version}'.");

        var versionError = UpdateManifestParser.ValidateMinLoaderVersion(manifest.MinLoaderVersion);
        if (versionError is not null)
            _updateLog.Warn(versionError);

        var currentVersion = typeof(Plugin).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        Version? minimumVersion = null;
        var requiresNewerLoader = Version.TryParse(manifest.MinLoaderVersion, out minimumVersion)
            && minimumVersion.CompareTo(currentVersion) > 0;

        var entry = new CachedManifest(manifest, fetch.ETag, requiresNewerLoader, minimumVersion);
        _manifestCache[version] = entry;
        return entry;
    }


    private bool TryGetIndexAndVersion(string version, out Uri indexUri, out string error)
    {
        indexUri = null!;
        error = string.Empty;

        if (_catalog is null || !_catalog.TryGet(version, out _))
        {
            error = $"Version '{version}' is not in versions.json.";
            return false;
        }

        if (!_config.TryGetIndexUri(out var parsed, out var uriError) || parsed is null)
        {
            error = uriError ?? "Invalid version index URL.";
            return false;
        }

        indexUri = parsed;
        return true;
    }

    private void ApplyCoreNoOpMetadata(CachedManifest cached, UpdateState state, RuntimeLayoutSnapshot layout)
    {
        if (string.Equals(state.ReleaseVersion, cached.Manifest.ReleaseVersion, StringComparison.Ordinal)
            && string.Equals(state.RuntimeRoot, layout.RuntimeRoot, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var extraIds = GetCatalogModuleIds();
        var plan = UpdatePlanner.CreateCorePlan(cached.Manifest, layout, state, extraIds);
        foreach (var pair in plan.LocalFiles)
            state.LocalFiles[pair.Key] = pair.Value;

        var optionalIds = UpdatePathRules.CollectOptionalModuleIds(cached.Manifest, state, extraIds);

        var nextManaged = state.ManagedFiles
            .Where(path =>
            {
                var module = UpdatePathRules.GetModuleForPath(path);
                return module is not null && optionalIds.Contains(module);
            })
            .ToList();

        var seen = new HashSet<string>(nextManaged, StringComparer.OrdinalIgnoreCase);
        foreach (var path in plan.EffectivePaths)
        {
            if (seen.Add(path))
                nextManaged.Add(path);
        }

        state.ReleaseVersion = cached.Manifest.ReleaseVersion ?? state.ReleaseVersion;
        state.ReleaseId = cached.Manifest.ReleaseId ?? state.ReleaseId;
        state.ManifestETag = cached.ETag;
        state.RuntimeRoot = layout.RuntimeRoot;
        state.ManagedFiles = nextManaged;
        state.LastUpdatedUtc = UpdateClock.UtcNow;
        _stateStore.Save(state);
    }


    internal void OnOperationProgress(long opId, string targetId, string targetDisplayName, UpdateProgress progress)
    {
        lock (_snapshotSync)
        {
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            var isThrottledPhase = progress.Phase is UpdateOperationPhase.Downloading
                or UpdateOperationPhase.BackingUp
                or UpdateOperationPhase.Applying
                or UpdateOperationPhase.Cleaning;
            if (isThrottledPhase)
            {
                var now = UpdateClock.UtcDateTime.Ticks;
                var phaseChanged = progress.Phase != _lastProgressPhase;
                var isBoundary = (progress.CompletedFiles == 0 && progress.CompletedBytes == 0)
                    || (progress.TotalFiles > 0 && progress.CompletedFiles >= progress.TotalFiles);
                if (!phaseChanged && !isBoundary && now - _lastProgressTicks < TimeSpan.FromMilliseconds(80).Ticks)
                    return;

                _lastProgressTicks = now;
            }

            _lastProgressPhase = progress.Phase;

            var canCancel = progress.Phase is UpdateOperationPhase.Preparing
                or UpdateOperationPhase.BackingUp
                or UpdateOperationPhase.Downloading;

            var activeOp = new UpdateActiveOperation(
                targetId,
                targetDisplayName,
                progress.Phase,
                progress.CompletedFiles,
                progress.TotalFiles,
                progress.CompletedBytes,
                progress.TotalBytes,
                progress.CurrentFile,
                canCancel);

            _activeOperation = activeOp;
            var current = Volatile.Read(ref _snapshot);
            if (current.Stage == UpdateStage.Ready)
                Volatile.Write(ref _snapshot, current with { ActiveOperation = activeOp });
        }
    }

    private void PublishReady(RuntimeLayoutSnapshot layout, bool isLoadingManifest = false, long? expectedOpId = null)
    {
        UpdateVersionCatalog? catalog;
        string? selectedVersion;
        UpdateActiveOperation? activeOperation;
        string? statusNotice;
        string? errorMessage;
        string? loaderError;
        bool coreAppliedInSession;
        DateTimeOffset startedUtc;

        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            catalog = _catalog;
            selectedVersion = _selectedVersion;
            activeOperation = _activeOperation;
            statusNotice = _statusNotice;
            errorMessage = _errorMessage;
            loaderError = _loaderError;
            coreAppliedInSession = _coreAppliedInSession;
            startedUtc = _startedUtc;
        }

        if (catalog is null || selectedVersion is null)
            return;

        var state = _stateStore.Load();
        if (state.PendingApply is null)
        {
            lock (_snapshotSync)
            {
                if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                    return;

                _coreAppliedInSession = false;
            }

            coreAppliedInSession = false;
        }

        if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
            return;

        var installedVersion = ResolveEffectiveInstalledVersion(state, layout, coreAppliedInSession);

        var options = catalog.Versions
            .Select(item => new UpdateVersionOption(
                item.Version,
                string.Equals(item.Version, catalog.Latest, StringComparison.Ordinal),
                string.Equals(item.Version, installedVersion, StringComparison.Ordinal),
                item.FileCount,
                item.TotalBytes))
            .ToList();

        UpdateCoreStatus? coreStatus = null;
        IReadOnlyList<UpdateOptionalModuleStatus> optionalStatuses = [];
        var requiresReloadForSelectedCore = false;

        if (_manifestCache.TryGetValue(selectedVersion, out var cached))
        {
            var inspection = UpdatePlanner.Inspect(
                cached.Manifest,
                layout,
                state,
                installedVersion,
                coreAppliedInSession,
                CollectIndependentModuleSources(catalog));
            coreStatus = inspection.Core;
            optionalStatuses = inspection.OptionalModules;
            requiresReloadForSelectedCore = cached.RequiresNewerLoader;
        }

        UpdateLoaderPackage? latestLoaderPackage = null;
        if (_manifestCache.TryGetValue(catalog.Latest, out var latestCached))
            latestLoaderPackage = latestCached.Manifest.Loader;
        else if (cached is not null)
            latestLoaderPackage = cached.Manifest.Loader;

        var loaderStatus = LoaderSelfUpdater.Inspect(
            latestLoaderPackage,
            ResolveLoaderDirectory(),
            _runningLoaderVersion,
            requiresReloadForSelectedCore);

        var coreNeedsAction = !requiresReloadForSelectedCore
            && coreStatus is not null
            && coreStatus.State is CoreModuleState.NotInstalled
                or CoreModuleState.UpdateAvailable
                or CoreModuleState.RollbackAvailable
                or CoreModuleState.NeedsRepair;
        var installedOptionalUpdates = optionalStatuses.Count(static mod =>
            mod.State is OptionalModuleState.UpdateAvailable or OptionalModuleState.NeedsRepair);
        var pendingItemCount = (coreNeedsAction ? 1 : 0) + installedOptionalUpdates;

        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            _installedVersion = installedVersion;
        }

        Publish(
            new UpdateSnapshot
            {
                Stage = UpdateStage.Ready,
                ReleaseVersion = installedVersion,
                SelectedVersion = selectedVersion,
                Versions = options,
                Loader = loaderStatus,
                LoaderVersion = _runningLoaderVersion,
                LoaderError = loaderError,
                Core = coreStatus,
                OptionalModules = optionalStatuses,
                IsLoadingManifest = isLoadingManifest,
                ActiveOperation = activeOperation,
                HasPendingCoreLaunch = coreAppliedInSession || coreStatus?.State == CoreModuleState.PendingLaunch,
                HasBatchUpdates = pendingItemCount >= 2,
                StatusNotice = statusNotice,
                Error = errorMessage,
                CanContinueWithLocal = CoreExists(layout),
                CanRetry = true,
                StartedUtc = startedUtc,
                LogPath = _updateLog.LogPath,
            },
            expectedOpId);
    }

    private async Task<bool> AcquireLockAsync(CancellationToken cancellationToken)
    {
        var lockPath = Path.Combine(_configDirectory, LockFileName);
        var deadline = UpdateClock.UtcDateTime.Add(LockAcquireTimeout);

        while (UpdateClock.UtcDateTime < deadline)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                var stream = new FileStream(
                    lockPath,
                    FileMode.OpenOrCreate,
                    FileAccess.ReadWrite,
                    FileShare.None,
                    bufferSize: 1,
                    options: FileOptions.DeleteOnClose);

                lock (_snapshotSync)
                {
                    if (_disposed)
                    {
                        stream.Dispose();
                        return false;
                    }

                    _lockStream = stream;
                }

                return true;
            }
            catch (IOException)
            {
                await Task.Delay(200, cancellationToken).ConfigureAwait(false);
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }
        }

        return false;
    }

    private void ReleaseLock()
    {
        FileStream? stream;
        lock (_snapshotSync)
        {
            stream = _lockStream;
            _lockStream = null;
        }

        try
        {
            stream?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // 文件锁释放失败不影响后续启动。
        }
    }

    private string? ResolveEffectiveInstalledVersion(UpdateState state, RuntimeLayoutSnapshot layout) =>
        ResolveEffectiveInstalledVersion(state, layout, IsCoreAppliedInSession());

    private static string? ResolveEffectiveInstalledVersion(
        UpdateState state,
        RuntimeLayoutSnapshot layout,
        bool coreAppliedInSession) =>
        ResolveInstalledVersion(state, layout) ?? (coreAppliedInSession ? state.ReleaseVersion : null);

    // 本地包与在线安装可能共用配置目录；仅当实际 Core 匹配安装记录时才采用其版本。
    internal static string? ResolveInstalledVersion(UpdateState state, RuntimeLayoutSnapshot layout)
    {
        if (!UpdateVersionNumber.TryParse(state.ReleaseVersion, out _) || state.PendingApply is not null
            || !string.Equals(state.RuntimeRoot, layout.RuntimeRoot, StringComparison.OrdinalIgnoreCase)
            || !state.LocalFiles.TryGetValue("Core/AEAssist4.dll", out var stamp) || stamp is null)
            return null;

        var path = Path.Combine(layout.CoreDirectory, "AEAssist4.dll");
        return FileHashing.Matches(path, stamp.Size, stamp.Sha256) ? state.ReleaseVersion : null;
    }

    private string ResolveLoaderDirectory() =>
        _pluginInterface.AssemblyLocation.Directory?.FullName ?? AppContext.BaseDirectory;

    private RuntimeLayoutSnapshot ResolveLayout()
    {
        var loaderDirectory = _pluginInterface.AssemblyLocation.Directory?.FullName;
        return RuntimeLayout.Resolve(loaderDirectory, _configDirectory);
    }

    private static bool CoreExists(RuntimeLayoutSnapshot layout) =>
        RuntimeLayout.HasInstalledCore(layout.RuntimeRoot);
}
