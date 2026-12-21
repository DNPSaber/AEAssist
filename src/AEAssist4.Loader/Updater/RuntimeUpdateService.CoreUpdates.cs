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

// Core 内容更新、版本切换、批量更新、本地启动与待确认事务恢复流程。
internal sealed partial class RuntimeUpdateService
{
    private Task LoadLocalOnlyAsync(long opId, CancellationToken cancellationToken)
    {
        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return Task.CompletedTask;

        cancellationToken.ThrowIfCancellationRequested();
        var layout = ResolveLayout();
        _updateLog.Info("Version selection is disabled; loading the installed content.");
#if DEBUG
        string? localVersion = null;
#else
        var localVersion = ResolveInstalledVersion(_stateStore.Load(), layout);
#endif
        Complete(opId, new UpdateOutcome(false, layout.RuntimeRoot, localVersion, Localization.Get("updater.disabled")));
        return Task.CompletedTask;
    }

    private async Task FetchCatalogAndInspectAsync(long opId, bool recoverUnconfirmedCore, CancellationToken cancellationToken)
    {
        var layout = ResolveLayout();

        if (!_config.TryGetIndexUri(out var indexUri, out var uriError) || indexUri is null)
        {
            Fail(new UpdateException(uriError ?? "Invalid version index URL."), layout, expectedOpId: opId);
            return;
        }

        if (!await AcquireLockAsync(cancellationToken).ConfigureAwait(false))
        {
            Fail(new UpdateException(Localization.Get("updater.busy")), layout, expectedOpId: opId);
            return;
        }

        try
        {
            var state = _stateStore.Load();
            if (!TryRecoverPendingTransactions(opId, state, layout, forCoreCheck: recoverUnconfirmedCore))
                return;

            _installedVersion = ResolveEffectiveInstalledVersion(state, layout);

            var fetch = await _client.GetManifestAsync(indexUri, null, cancellationToken).ConfigureAwait(false);
            if (fetch.Body is null)
            {
                Fail(new UpdateException("Version index response did not include a body."), layout, expectedOpId: opId);
                return;
            }

            if (!UpdateVersionCatalog.TryParse(fetch.Body, out var catalog, out var catalogError) || catalog is null)
            {
                Fail(new UpdateException(catalogError ?? "Invalid versions.json."), layout, expectedOpId: opId);
                return;
            }

            string preferred;
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _catalog = catalog;
                preferred = !string.IsNullOrWhiteSpace(_selectedVersion) && catalog.TryGet(_selectedVersion, out _)
                    ? _selectedVersion
                    : catalog.Latest;
                _selectedVersion = preferred;
            }

            await LoadAndValidateManifestAsync(indexUri, preferred, cancellationToken).ConfigureAwait(false);
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            var latestCached = await EnsureManifestAsync(indexUri, catalog.Latest, cancellationToken).ConfigureAwait(false);
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            await PreloadIndependentModuleManifestsAsync(opId, indexUri, catalog, cancellationToken).ConfigureAwait(false);
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            await TryAutoUpdateLoaderAsync(opId, indexUri, catalog.Latest, latestCached, layout, cancellationToken).ConfigureAwait(false);
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            PublishReady(layout, expectedOpId: opId);
        }
        finally
        {
            ReleaseLock();
        }
    }


    private async Task SelectVersionAsync(long opId, string version, CancellationToken cancellationToken)
    {
        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        var layout = ResolveLayout();
        lock (_configSync)
        {
            _config.SelectedVersion = version;
            _config.Save(_configDirectory);
        }

        if (_manifestCache.ContainsKey(version))
        {
            if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                PublishReady(layout, expectedOpId: opId);
            return;
        }

        if (!_config.TryGetIndexUri(out var indexUri, out var uriError) || indexUri is null)
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _errorMessage = uriError ?? "Invalid version index URL.";
            }

            PublishReady(layout, expectedOpId: opId);
            return;
        }

        try
        {
            await LoadAndValidateManifestAsync(indexUri, version, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex) when (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
        {
            _updateLog.Error(ex.ToString());
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _errorMessage = ex.Message;
            }
        }

        if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
            PublishReady(layout, expectedOpId: opId);
    }

    private async Task ApplyCoreAsync(long opId, string version, bool launchAfter, CancellationToken cancellationToken)
    {
        var layout = ResolveLayout();
        var targetName = Localization.Get("updater.core.title");

        if (!TryGetIndexAndVersion(version, out var indexUri, out var error))
        {
            Fail(new UpdateException(error), layout, expectedOpId: opId);
            return;
        }

        if (!await AcquireLockAsync(cancellationToken).ConfigureAwait(false))
        {
            Fail(new UpdateException(Localization.Get("updater.busy")), layout, expectedOpId: opId);
            return;
        }

        try
        {
            var state = _stateStore.Load();
            if (!TryRecoverPendingTransactions(opId, state, layout, forCoreCheck: !IsCoreAppliedInSession()))
                return;

            var cached = await EnsureManifestAsync(indexUri, version, cancellationToken).ConfigureAwait(false);
            if (cached.RequiresNewerLoader)
            {
                Fail(new UpdateException(BuildLoaderReloadRequiredError(cached.RequiredLoaderVersion)), layout, expectedOpId: opId);
                return;
            }

            var plan = UpdatePlanner.CreateCorePlan(cached.Manifest, layout, state, GetCatalogModuleIds());
            plan.ManifestETag = cached.ETag;

            foreach (var skipped in plan.SkippedExternalAcrPackages)
                _updateLog.Info($"Skipping externally managed ACR package '{skipped}'.");

            if (plan.IsEmpty)
            {
                ApplyCoreNoOpMetadata(cached, state, layout);
                bool coreApplied;
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _installedVersion = version;
                    coreApplied = _coreAppliedInSession;
                    if (!launchAfter)
                    {
                        _activeOperation = null;
                        _statusNotice = Localization.Get("updater.notice.coreUpToDate");
                    }
                }

                if (launchAfter)
                    BeginCoreLaunchOutcome(opId, version, coreApplied, layout);
                else
                    PublishReady(layout, expectedOpId: opId);

                return;
            }

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = new UpdateActiveOperation(
                    "core",
                    targetName,
                    UpdateOperationPhase.Preparing,
                    0,
                    plan.ToDownload.Count,
                    0,
                    plan.DownloadBytes,
                    null,
                    CanCancel: true);
            }
            PublishReady(layout, expectedOpId: opId);

            _updateLog.Info(
                $"Updating Core to release {version}: " +
                $"{plan.ToDownload.Count} download(s), {plan.StaleManagedFiles.Count} stale file(s), " +
                $"{plan.DownloadBytes} byte(s).");

            var fileBaseUri = new Uri(new Uri(indexUri, "./"), version + "/");
            var progress = new SyncProgress<UpdateProgress>(p => OnOperationProgress(opId, "core", targetName, p));
            ApplyResult result;
            try
            {
                result = await _installer
                    .ApplyAsync(plan, state, _config, fileBaseUri, progress, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                ResetCoreAppliedIfPendingCleared(opId);
                throw;
            }

            _updateLog.Info($"Applied Core {version}: {result.DownloadedFiles} downloaded, {result.DeletedFiles} deleted.");

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _coreAppliedInSession = true;
                _installedVersion = version;
                if (!launchAfter)
                {
                    _activeOperation = null;
                    _statusNotice = string.Format(Localization.Get("updater.notice.coreUpdated"), version);
                }
            }

            if (launchAfter)
                BeginCoreLaunchOutcome(opId, version, applied: true, layout);
            else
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
        finally
        {
            ReleaseLock();
        }
    }


    private async Task UpdateAllInstalledAsync(long opId, string version, CancellationToken cancellationToken)
    {
        var layout = ResolveLayout();

        if (!TryGetIndexAndVersion(version, out var indexUri, out var error))
        {
            Fail(new UpdateException(error), layout, expectedOpId: opId);
            return;
        }

        if (!await AcquireLockAsync(cancellationToken).ConfigureAwait(false))
        {
            Fail(new UpdateException(Localization.Get("updater.busy")), layout, expectedOpId: opId);
            return;
        }

        try
        {
            var state = _stateStore.Load();
            if (!TryRecoverPendingTransactions(opId, state, layout, forCoreCheck: !IsCoreAppliedInSession()))
                return;

            var cached = await EnsureManifestAsync(indexUri, version, cancellationToken).ConfigureAwait(false);
            var fileBaseUri = new Uri(new Uri(indexUri, "./"), version + "/");
            var updatedCount = 0;

            var corePlan = UpdatePlanner.CreateCorePlan(cached.Manifest, layout, state, GetCatalogModuleIds());
            corePlan.ManifestETag = cached.ETag;
            var coreBlockedByLoader = !corePlan.IsEmpty && cached.RequiresNewerLoader;

            if (!corePlan.IsEmpty && !coreBlockedByLoader)
            {
                var coreName = Localization.Get("updater.core.title");
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _activeOperation = new UpdateActiveOperation(
                        "core",
                        coreName,
                        UpdateOperationPhase.Preparing,
                        0,
                        corePlan.ToDownload.Count,
                        0,
                        corePlan.DownloadBytes,
                        null,
                        CanCancel: true);
                }
                PublishReady(layout, expectedOpId: opId);

                var coreProgress = new SyncProgress<UpdateProgress>(p => OnOperationProgress(opId, "core", coreName, p));
                try
                {
                    await _installer.ApplyAsync(corePlan, state, _config, fileBaseUri, coreProgress, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    ResetCoreAppliedIfPendingCleared(opId);
                    throw;
                }

                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _coreAppliedInSession = true;
                    _installedVersion = version;
                }
                updatedCount++;
            }

            var updatedIndependentDistinct = false;
            if (_catalog is not null)
            {
                foreach (var catMod in _catalog.Modules)
                    await EnsureModuleManifestAsync(indexUri, catMod, cancellationToken).ConfigureAwait(false);
            }

            var independentSources = CollectIndependentModuleSources(_catalog);
            var inspection = UpdatePlanner.Inspect(cached.Manifest, layout, state, _installedVersion, IsCoreAppliedInSession(), independentSources);
            foreach (var mod in inspection.OptionalModules)
            {
                if (mod.State is not (OptionalModuleState.UpdateAvailable or OptionalModuleState.NeedsRepair))
                    continue;

                cancellationToken.ThrowIfCancellationRequested();
                UpdateManifest modSourceManifest;
                Uri modFileBaseUri;
                string modTargetVersion;

                if (_catalog is not null && _catalog.TryGetModule(mod.Id, out var catMod) && catMod is not null)
                {
                    modSourceManifest = await EnsureModuleManifestAsync(indexUri, catMod, cancellationToken).ConfigureAwait(false);
                    modFileBaseUri = BuildModuleFileBaseUri(indexUri, catMod.Id, catMod.Version);
                    modTargetVersion = catMod.Version;
                }
                else
                {
                    modSourceManifest = cached.Manifest;
                    modFileBaseUri = fileBaseUri;
                    modTargetVersion = version;
                }

                var modPlan = UpdatePlanner.CreateOptionalModulePlan(modSourceManifest, layout, state, mod.Id);
                if (modPlan.IsEmpty)
                    continue;

                var modName = Localization.Get(mod.DisplayKey);
                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _activeOperation = new UpdateActiveOperation(
                        mod.Id,
                        modName,
                        UpdateOperationPhase.Preparing,
                        0,
                        modPlan.ToDownload.Count,
                        0,
                        modPlan.DownloadBytes,
                        null,
                        CanCancel: true);
                }
                PublishReady(layout, expectedOpId: opId);

                var modProgress = new SyncProgress<UpdateProgress>(p => OnOperationProgress(opId, mod.Id, modName, p));
                await _installer.ApplyAsync(modPlan, state, _config, modFileBaseUri, modProgress, cancellationToken).ConfigureAwait(false);
                if (!string.Equals(modTargetVersion, version, StringComparison.Ordinal))
                    updatedIndependentDistinct = true;
                updatedCount++;
            }

            if (coreBlockedByLoader && updatedCount == 0)
            {
                Fail(new UpdateException(BuildLoaderReloadRequiredError(cached.RequiredLoaderVersion)), layout, expectedOpId: opId);
                return;
            }

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                if (coreBlockedByLoader)
                {
                    _statusNotice =
                        $"{string.Format(Localization.Get("updater.notice.optionalUpdatedCoreBlocked"), updatedCount)} " +
                        $"{BuildLoaderReloadRequiredError(cached.RequiredLoaderVersion)}";
                }
                else if (updatedCount > 0)
                {
                    _statusNotice = updatedIndependentDistinct
                        ? Localization.Get("updater.notice.allUpdatedIndependent")
                        : string.Format(Localization.Get("updater.notice.allUpdated"), version);
                }
                else
                {
                    _statusNotice = Localization.Get("updater.notice.coreUpToDate");
                }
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
        finally
        {
            ReleaseLock();
        }
    }


    private async Task LaunchLocalAsync(long opId, CancellationToken cancellationToken)
    {
        var layout = ResolveLayout();
        string? localVersion = null;

        if (await AcquireLockAsync(cancellationToken).ConfigureAwait(false))
        {
            try
            {
                var state = _stateStore.Load();
                if (state.PendingModuleApply is not null)
                    _installer.RollbackModule(state, layout);

                if (state.PendingApply is { } pending && !IsCoreAppliedInSession())
                {
                    if (pending.ApplyCompleted && !pending.LaunchAttempted)
                    {
                        SetCoreAppliedInSession(true);
                    }
                    else
                    {
                        if (_catalog is not null)
                        {
                            lock (_snapshotSync)
                            {
                                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                                    return;

                                _activeOperation = new UpdateActiveOperation(
                                    "core",
                                    Localization.Get("updater.core.title"),
                                    UpdateOperationPhase.RollingBack,
                                    0,
                                    0,
                                    0,
                                    0,
                                    null,
                                    CanCancel: false);
                            }

                            PublishReady(layout, expectedOpId: opId);
                        }
                        else
                        {
                            PublishStage(UpdateStage.Checking, Localization.Get("updater.rollback"), expectedOpId: opId);
                        }

                        _installer.Rollback(state, layout);
                    }
                }

                localVersion = ResolveEffectiveInstalledVersion(state, layout);
                if (!_disposed
                    && Volatile.Read(ref _activeOperationId) == opId
                    && state.PendingApply is { LaunchAttempted: false } launchPending)
                {
                    launchPending.LaunchAttempted = true;
                    _stateStore.Save(state);
                }
            }
            catch (Exception ex)
            {
                _updateLog.Warn($"Cleanup before launching local content failed: {ex.Message}");
            }
            finally
            {
                ReleaseLock();
            }
        }
        else
        {
            localVersion = ResolveEffectiveInstalledVersion(_stateStore.Load(), layout);
        }

        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        if (_catalog is not null)
        {
            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = new UpdateActiveOperation(
                    "core",
                    Localization.Get("updater.core.title"),
                    UpdateOperationPhase.LoadingCore,
                    0,
                    0,
                    0,
                    0,
                    null,
                    CanCancel: false);
            }
            PublishReady(layout, expectedOpId: opId);
        }

        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        Complete(opId, new UpdateOutcome(IsCoreAppliedInSession(), layout.RuntimeRoot, localVersion, Localization.Get("updater.cancelled")));
    }

    private void BeginCoreLaunchOutcome(long opId, string version, bool applied, RuntimeLayoutSnapshot layout)
    {
        MarkPendingCoreLaunchAttempted();
        lock (_snapshotSync)
        {
            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                return;

            _activeOperation = new UpdateActiveOperation(
                "core",
                Localization.Get("updater.core.title"),
                UpdateOperationPhase.LoadingCore,
                0,
                0,
                0,
                0,
                null,
                CanCancel: false);
        }

        PublishReady(layout, expectedOpId: opId);
        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        Complete(opId, new UpdateOutcome(applied, layout.RuntimeRoot, version, null));
    }

    private void MarkPendingCoreLaunchAttempted()
    {
        try
        {
            var state = _stateStore.Load();
            if (state.PendingApply is { LaunchAttempted: false } pending)
            {
                pending.LaunchAttempted = true;
                _stateStore.Save(state);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            _updateLog.Warn($"Could not mark pending core launch attempted: {ex.Message}");
        }
    }

    private void ResetCoreAppliedIfPendingCleared(long opId)
    {
        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        if (_stateStore.Load().PendingApply is null)
        {
            lock (_snapshotSync)
            {
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                    _coreAppliedInSession = false;
            }
        }
    }

    private bool TryRecoverPendingTransactions(long opId, UpdateState state, RuntimeLayoutSnapshot layout, bool forCoreCheck)
    {
        if (state.PendingModuleApply is not null)
        {
            _updateLog.Warn("Found an interrupted optional-module apply; rolling back.");
            if (!_installer.RollbackModule(state, layout))
                _updateLog.Warn("Optional-module rollback did not complete cleanly; continuing.");
        }

        if (forCoreCheck && state.PendingApply is { } pending)
        {
            if (pending.ApplyCompleted && !pending.LaunchAttempted)
            {
                _updateLog.Info("Found a completed Core update awaiting launch; preserving pending launch state.");
                lock (_snapshotSync)
                {
                    if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                        _coreAppliedInSession = true;
                }
                return true;
            }

            _updateLog.Warn("Found an interrupted or failed Core apply; rolling back.");
            PublishStage(UpdateStage.Checking, Localization.Get("updater.rollback"), CoreExists(layout), expectedOpId: opId);
            if (!_installer.Rollback(state, layout))
            {
                Fail(new UpdateException(Localization.Get("updater.rollbackFailed")), layout, expectedOpId: opId);
                return false;
            }

            lock (_snapshotSync)
            {
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                    _coreAppliedInSession = false;
            }
        }

        return true;
    }
}
