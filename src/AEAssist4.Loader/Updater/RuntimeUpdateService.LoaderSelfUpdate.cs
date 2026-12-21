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

// Loader 自举自动/手动更新流程及版本重加载提示。
internal sealed partial class RuntimeUpdateService
{
    private async Task TryAutoUpdateLoaderAsync(
        long opId,
        Uri indexUri,
        string latestVersion,
        CachedManifest latestCached,
        RuntimeLayoutSnapshot layout,
        CancellationToken cancellationToken)
    {
        if (!_config.AutoUpdateLoader || latestCached.Manifest.Loader is not { } loaderPackage)
            return;

        var loaderDir = ResolveLoaderDirectory();
        var status = LoaderSelfUpdater.Inspect(loaderPackage, loaderDir, _runningLoaderVersion, requiresReloadForSelectedCore: false);
        if (status.State != LoaderUpdateState.UpdateAvailable)
            return;

        PublishStage(UpdateStage.Checking, Localization.Get("updater.loader.autoUpdating"), CoreExists(layout), expectedOpId: opId);
        try
        {
            var fileBaseUri = new Uri(new Uri(indexUri, "./"), latestVersion + "/");
            await _loaderUpdater
                .ApplyAsync(loaderPackage, loaderDir, _config, fileBaseUri, progress: null, cancellationToken)
                .ConfigureAwait(false);
            lock (_snapshotSync)
            {
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                    _loaderError = null;
            }
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (!_disposed && !_shutdown.IsCancellationRequested && Volatile.Read(ref _activeOperationId) == opId)
        {
            _updateLog.Error($"Loader auto-update failed: {ex}");
            lock (_snapshotSync)
            {
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                    _loaderError = ex.Message;
            }
        }
    }


    private async Task ApplyLoaderOnlyAsync(long opId, CancellationToken cancellationToken)
    {
        var layout = ResolveLayout();
        if (_catalog is null)
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _loaderError = "Version catalog is not loaded.";
            }
            PublishReady(layout, expectedOpId: opId);
            return;
        }

        if (!_config.TryGetIndexUri(out var indexUri, out var uriError) || indexUri is null)
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _loaderError = uriError ?? "Invalid version index URL.";
            }
            PublishReady(layout, expectedOpId: opId);
            return;
        }

        if (!await AcquireLockAsync(cancellationToken).ConfigureAwait(false))
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _loaderError = Localization.Get("updater.busy");
            }
            PublishReady(layout, expectedOpId: opId);
            return;
        }

        var loaderName = Localization.Get("updater.loader.title");
        try
        {
            var latestVersion = _catalog.Latest;
            var latestCached = await EnsureManifestAsync(indexUri, latestVersion, cancellationToken).ConfigureAwait(false);
            if (latestCached.Manifest.Loader is not { } loaderPackage)
            {
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _activeOperation = null;
                    _statusNotice = Localization.Get("updater.notice.loaderUpToDate");
                }
                PublishReady(layout, expectedOpId: opId);
                return;
            }

            var loaderDir = ResolveLoaderDirectory();
            var status = LoaderSelfUpdater.Inspect(loaderPackage, loaderDir, _runningLoaderVersion, requiresReloadForSelectedCore: false);
            if (status.State == LoaderUpdateState.UpToDate)
            {
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _activeOperation = null;
                    _statusNotice = Localization.Get("updater.notice.loaderUpToDate");
                }
                PublishReady(layout, expectedOpId: opId);
                return;
            }

            if (status.State == LoaderUpdateState.PendingReload)
            {
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _activeOperation = null;
                    _statusNotice = string.Format(Localization.Get("updater.notice.loaderUpdated"), loaderPackage.Version);
                }
                PublishReady(layout, expectedOpId: opId);
                return;
            }

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = new UpdateActiveOperation(
                    "loader",
                    loaderName,
                    UpdateOperationPhase.Preparing,
                    0,
                    status.PendingFiles,
                    0,
                    status.PendingBytes,
                    null,
                    CanCancel: true);
            }
            PublishReady(layout, expectedOpId: opId);

            var fileBaseUri = new Uri(new Uri(indexUri, "./"), latestVersion + "/");
            var progress = new SyncProgress<UpdateProgress>(p => OnOperationProgress(opId, "loader", loaderName, p));
            await _loaderUpdater
                .ApplyAsync(loaderPackage, loaderDir, _config, fileBaseUri, progress, cancellationToken)
                .ConfigureAwait(false);

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _loaderError = null;
                _statusNotice = string.Format(Localization.Get("updater.notice.loaderUpdated"), loaderPackage.Version);
            }
            PublishReady(layout, expectedOpId: opId);
        }
        catch (OperationCanceledException) when (!_disposed && !_shutdown.IsCancellationRequested && Volatile.Read(ref _activeOperationId) == opId)
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _statusNotice = Localization.Get("updater.notice.cancelled");
            }
            PublishReady(layout, expectedOpId: opId);
        }
        catch (Exception ex) when (!_disposed && !_shutdown.IsCancellationRequested && ex is not OperationCanceledException && Volatile.Read(ref _activeOperationId) == opId)
        {
            _updateLog.Error($"Loader self-update failed: {ex}");
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _loaderError = ex.Message;
            }
            PublishReady(layout, expectedOpId: opId);
        }
        finally
        {
            ReleaseLock();
        }
    }


    private string BuildLoaderReloadRequiredError(Version? requiredLoaderVersion)
    {
        var currentVersion = typeof(Plugin).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        return requiredLoaderVersion is not null
            ? $"{Localization.Get("updater.minLoader")} {requiredLoaderVersion} (current {currentVersion})."
            : Localization.Get("updater.minLoader");
    }
}
