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

// 可选内容包的独立安装、更新、卸载与清单预载逻辑。
internal sealed partial class RuntimeUpdateService
{
    private async Task ApplyOptionalModuleAsync(
        long opId,
        string version,
        string moduleId,
        bool uninstall,
        CancellationToken cancellationToken)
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
            if (state.PendingModuleApply is not null)
                _installer.RollbackModule(state, layout);

            UpdateManifest targetManifest;
            string targetVersion;
            string displayName;
            Uri fileBaseUri;

            if (_catalog is not null && _catalog.TryGetModule(moduleId, out var catalogModule) && catalogModule is not null)
            {
                targetManifest = await EnsureModuleManifestAsync(indexUri, catalogModule, cancellationToken).ConfigureAwait(false);
                targetVersion = catalogModule.Version;
                displayName = Localization.Get(catalogModule.DisplayKey);
                fileBaseUri = BuildModuleFileBaseUri(indexUri, catalogModule.Id, catalogModule.Version);
            }
            else
            {
                var cached = await EnsureManifestAsync(indexUri, version, cancellationToken).ConfigureAwait(false);
                var moduleEntry = cached.Manifest.OptionalModules?
                    .FirstOrDefault(entry => string.Equals(entry.Id, moduleId, StringComparison.OrdinalIgnoreCase));
                targetManifest = cached.Manifest;
                targetVersion = version;
                displayName = moduleEntry is not null ? Localization.Get(moduleEntry.DisplayKey) : moduleId;
                fileBaseUri = new Uri(new Uri(indexUri, "./"), version + "/");
            }

            var plan = uninstall
                ? UpdatePlanner.CreateOptionalModuleUninstallPlan(targetManifest, layout, state, moduleId)
                : UpdatePlanner.CreateOptionalModulePlan(targetManifest, layout, state, moduleId);

            if (plan.IsEmpty)
            {
                string notice;
                if (uninstall)
                {
                    CleanOptionalModuleMetadata(state, moduleId);
                    notice = string.Format(Localization.Get("updater.notice.moduleUninstalled"), displayName);
                }
                else
                {
                    EnsureOptionalModuleMetadata(state, moduleId, targetVersion);
                    notice = string.Format(Localization.Get("updater.notice.moduleUpToDate"), displayName);
                }

                lock (_snapshotSync)
                {
                    if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                        return;

                    _statusNotice = notice;
                    _activeOperation = null;
                }
                PublishReady(layout, expectedOpId: opId);
                return;
            }

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = new UpdateActiveOperation(
                    moduleId,
                    displayName,
                    uninstall ? UpdateOperationPhase.Cleaning : UpdateOperationPhase.Preparing,
                    0,
                    uninstall ? plan.StaleManagedFiles.Count : plan.ToDownload.Count,
                    0,
                    plan.DownloadBytes,
                    null,
                    CanCancel: !uninstall);
            }
            PublishReady(layout, expectedOpId: opId);

            _updateLog.Info(
                uninstall
                    ? $"Uninstalling optional module '{moduleId}': {plan.StaleManagedFiles.Count} file(s)."
                    : $"Updating optional module '{moduleId}' ({targetVersion}): {plan.ToDownload.Count} download(s), {plan.StaleManagedFiles.Count} stale file(s), {plan.DownloadBytes} byte(s).");

            var progress = new SyncProgress<UpdateProgress>(p => OnOperationProgress(opId, moduleId, displayName, p));
            var result = await _installer
                .ApplyAsync(plan, state, _config, fileBaseUri, progress, cancellationToken)
                .ConfigureAwait(false);

            _updateLog.Info(
                $"Completed optional module '{moduleId}': {result.DownloadedFiles} downloaded, {result.DeletedFiles} deleted.");

            lock (_snapshotSync)
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                _activeOperation = null;
                _statusNotice = uninstall
                    ? string.Format(Localization.Get("updater.notice.moduleUninstalled"), displayName)
                    : string.Format(Localization.Get("updater.notice.moduleUpdated"), displayName, targetVersion);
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


    private async Task PreloadIndependentModuleManifestsAsync(
        long opId,
        Uri indexUri,
        UpdateVersionCatalog catalog,
        CancellationToken cancellationToken)
    {
        foreach (var moduleInfo in catalog.Modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            try
            {
                await EnsureModuleManifestAsync(indexUri, moduleInfo, cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex) when (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
            {
                _updateLog.Error($"Failed to load independent module manifest '{moduleInfo.Id}@{moduleInfo.Version}': {ex.Message}");
                lock (_snapshotSync)
                {
                    if (!_disposed && Volatile.Read(ref _activeOperationId) == opId && string.IsNullOrWhiteSpace(_errorMessage))
                        _errorMessage = ex.Message;
                }
            }
        }
    }

    private async Task<UpdateManifest> EnsureModuleManifestAsync(
        Uri indexUri,
        UpdateCatalogModuleInfo moduleInfo,
        CancellationToken cancellationToken)
    {
        var cacheKey = $"{moduleInfo.Id}@{moduleInfo.Version}";
        if (_moduleManifestCache.TryGetValue(cacheKey, out var cached))
            return cached;

        var manifestUri = BuildModuleManifestUri(indexUri, moduleInfo.Id, moduleInfo.Version);
        var fetch = await _client.GetManifestAsync(manifestUri, null, cancellationToken).ConfigureAwait(false);
        if (fetch.Body is null)
            throw new UpdateException($"Module '{moduleInfo.Id}' manifest response did not include a body.");

        if (!UpdateManifestParser.TryParse(fetch.Body, out var manifest, out var manifestError) || manifest is null)
            throw new UpdateException(manifestError ?? $"Invalid module '{moduleInfo.Id}' manifest.");

        if (!UpdateManifestParser.TryValidateIndependentModule(manifest, moduleInfo.Id, moduleInfo.Version, out var scopeError))
            throw new UpdateException(scopeError ?? $"Invalid module '{moduleInfo.Id}' scope.");

        _moduleManifestCache[cacheKey] = manifest;
        return manifest;
    }

    private IReadOnlyList<UpdateIndependentModuleSource> CollectIndependentModuleSources(UpdateVersionCatalog? catalog)
    {
        if (catalog is null || catalog.Modules.Count == 0)
            return [];

        var list = new List<UpdateIndependentModuleSource>(catalog.Modules.Count);
        foreach (var moduleInfo in catalog.Modules)
        {
            var cacheKey = $"{moduleInfo.Id}@{moduleInfo.Version}";
            if (_moduleManifestCache.TryGetValue(cacheKey, out var manifest))
                list.Add(new UpdateIndependentModuleSource(moduleInfo, manifest));
        }

        return list;
    }

    private IEnumerable<string>? GetCatalogModuleIds()
        => _catalog?.Modules.Select(static module => module.Id);

    private static Uri BuildModuleManifestUri(Uri indexUri, string moduleId, string version)
        => new(new Uri(indexUri, "./"), $"modules/{moduleId}/{version}/manifest.json");

    private static Uri BuildModuleFileBaseUri(Uri indexUri, string moduleId, string version)
        => new(new Uri(indexUri, "./"), $"modules/{moduleId}/{version}/");


    private void EnsureOptionalModuleMetadata(UpdateState state, string moduleId, string version)
    {
        var changed = false;
        if (!state.ModuleVersions.TryGetValue(moduleId, out var current)
            || !string.Equals(current, version, StringComparison.Ordinal))
        {
            state.ModuleVersions[moduleId] = version;
            changed = true;
        }

        if (state.EnabledOptionalModules is not null
            && !state.EnabledOptionalModules.Contains(moduleId, StringComparer.OrdinalIgnoreCase))
        {
            state.EnabledOptionalModules.Add(moduleId);
            changed = true;
        }

        if (changed)
            _stateStore.Save(state);
    }

    private void CleanOptionalModuleMetadata(UpdateState state, string moduleId)
    {
        var removed = state.ModuleVersions.Remove(moduleId);
        if (state.EnabledOptionalModules is not null)
        {
            removed |= state.EnabledOptionalModules.RemoveAll(id => string.Equals(id, moduleId, StringComparison.OrdinalIgnoreCase)) > 0;
        }

        if (removed)
            _stateStore.Save(state);
    }
}
