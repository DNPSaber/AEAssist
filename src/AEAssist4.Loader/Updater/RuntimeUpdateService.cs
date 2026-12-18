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

// 更新器完成准备并移交 Core 加载时的结果负载。
internal sealed record UpdateOutcome(bool Applied, string RuntimeRoot, string? ReleaseVersion, string? Error);

// 启动时内容更新与分包管理编排器：版本索引 → 清单巡检 → Core 与各可选包独立更新/卸载 → 加载 Core。
// 这是 Core 启动前的后台 IO 接缝，因此集中豁免 AEAS0010（线程/取消源）与 AEAS0011（互斥/并发原语）。
[SuppressMessage("AEAssist4", "AEAS0010", Justification = "Loader updates Core content before Core starts; HTTP and file IO run on a background task.")]
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "The update service serializes background operations via workflowGate and publishes immutable snapshots.")]
internal sealed class RuntimeUpdateService : IDisposable
{
    private const string LockFileName = "update.lock";
    private static readonly TimeSpan LockAcquireTimeout = TimeSpan.FromSeconds(10);

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly IFramework _framework;
    private readonly IPluginLog _log;
    private readonly LoaderConfig _config;
    private readonly UpdateLog _updateLog;
    private readonly UpdateStateStore _stateStore;
    private readonly HttpContentClient _client;
    private readonly UpdateInstaller _installer;
    private readonly LoaderSelfUpdater _loaderUpdater;
    private readonly string _configDirectory;
    private readonly string? _runningLoaderVersion;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly SemaphoreSlim _workflowGate = new(1, 1);
    private readonly ConcurrentDictionary<string, CachedManifest> _manifestCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, UpdateManifest> _moduleManifestCache = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _snapshotSync = new();

    private UpdateSnapshot _snapshot;
    private CancellationTokenSource? _opCts;
    private FileStream? _lockStream;
    private DateTimeOffset _startedUtc = UpdateClock.UtcNow;
    private long _lastProgressTicks;
    private UpdateOperationPhase? _lastProgressPhase;
    private long _activeOperationId;
    private long _cancelledOperationId;
    private long _completedOperationId;
    private volatile bool _disposed;
    private bool _coreAppliedInSession;
    private UpdateVersionCatalog? _catalog;
    private string? _selectedVersion;
    private string? _installedVersion;
    private UpdateActiveOperation? _activeOperation;
    private string? _statusNotice;
    private string? _errorMessage;
    private string? _loaderError;

    public RuntimeUpdateService(IDalamudPluginInterface pluginInterface, IFramework framework, IPluginLog log)
        : this(pluginInterface, framework, log, httpHandler: null, overrideAutoUpdate: null, overrideLoaderVersion: null)
    {
    }

    internal RuntimeUpdateService(
        IDalamudPluginInterface pluginInterface,
        IFramework framework,
        IPluginLog log,
        HttpMessageHandler? httpHandler,
        bool? overrideAutoUpdate,
        string? overrideLoaderVersion = null)
    {
        _pluginInterface = pluginInterface;
        _framework = framework;
        _log = log;
        _configDirectory = pluginInterface.GetPluginConfigDirectory();
        Directory.CreateDirectory(_configDirectory);

        _config = LoaderConfig.Load(_configDirectory);
        if (overrideAutoUpdate.HasValue)
        {
            _config.AutoUpdate = overrideAutoUpdate.Value;
        }
        else
        {
#if DEBUG
            // 两种构建共用配置目录。Debug 只加载本地内容，不读取线上版本，也不写入 Release 的默认配置。
            _config.AutoUpdate = false;
#else
            _config.SaveDefaultIfMissing(_configDirectory);
#endif
        }

        Localization = new LoaderLocalization(pluginInterface.UiLanguage);
        _updateLog = new UpdateLog(_configDirectory);
        _stateStore = new UpdateStateStore(_configDirectory);
        _client = new HttpContentClient($"AEAssist4.Loader/{typeof(Plugin).Assembly.GetName().Version}", httpHandler);
        _installer = new UpdateInstaller(_client, _stateStore, _updateLog);
        _loaderUpdater = new LoaderSelfUpdater(_client, _configDirectory, _updateLog);
        _runningLoaderVersion = overrideLoaderVersion ?? LoaderSelfUpdater.CurrentReleaseVersion;
        _snapshot = UpdateSnapshot.Idle with { LogPath = _updateLog.LogPath, LoaderVersion = _runningLoaderVersion };
    }

    public event Action<UpdateOutcome>? Completed;

    public LoaderLocalization Localization { get; }

    public UpdateSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public string LogPath => _updateLog.LogPath;

    // 仅在线更新进入检查阶段；本地加载期间保持窗口隐藏，失败仍可显示诊断。
    public void Start() => BeginFetchCatalog(clearCache: true, recoverUnconfirmedCore: true);

    public void Refresh() => BeginFetchCatalog(clearCache: true, recoverUnconfirmedCore: !_coreAppliedInSession);

    public void Retry() => BeginFetchCatalog(clearCache: true, recoverUnconfirmedCore: !_coreAppliedInSession);

    // 切换目标版本：立即发布选中状态并排入后台线程保存配置与按需拉取清单，期间不自动下载任何文件。
    public void SelectVersion(string version)
    {
        long opId;
        lock (_snapshotSync)
        {
            if (_disposed || _catalog is null || _activeOperation is not null)
                return;

            if (!UpdateVersionNumber.TryParse(version, out _) || !_catalog.TryGet(version, out _))
                return;

            if (string.Equals(_selectedVersion, version, StringComparison.Ordinal)
                && _manifestCache.ContainsKey(version))
            {
                return;
            }

            opId = Interlocked.Increment(ref _activeOperationId);
            _selectedVersion = version;
            _statusNotice = null;
            _errorMessage = null;
            var current = Volatile.Read(ref _snapshot);
            if (current.Stage == UpdateStage.Ready)
            {
                Volatile.Write(
                    ref _snapshot,
                    current with
                    {
                        SelectedVersion = version,
                        IsLoadingManifest = true,
                        StatusNotice = null,
                        Error = null,
                    });
            }
        }

        CancelCurrentOperationToken();
        _ = RunSerializedAsync(opId, ct => SelectVersionAsync(opId, version, ct));
    }

    // 仅更新/切换/安装 Core 必需组件，完成后停留在版本管理面板供用户继续管理可选包或手动启动。
    public void UpdateCoreOnly()
    {
        if (!CanStartReadyOperation(out var version))
            return;

        var opId = BeginOperationScope();
        PublishImmediateOperation("core", Localization.Get("updater.core.title"));
        _ = RunSerializedAsync(opId, ct => ApplyCoreAsync(opId, version, launchAfter: false, ct));
    }

    // 更新/切换/安装 Core（若有差异）并直接加载启动 AEAssist4。
    public void UpdateCoreAndLaunch()
    {
        if (!CanStartReadyOperation(out var version))
            return;

        var opId = BeginOperationScope();
        PublishImmediateOperation("core", Localization.Get("updater.core.title"));
        _ = RunSerializedAsync(opId, ct => ApplyCoreAsync(opId, version, launchAfter: true, ct));
    }

    // 单独安装、更新或修复指定可选内容包，绝不修改 Core 与其他可选包。
    public void InstallOrUpdateOptionalModule(string moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId) || !CanStartReadyOperation(out var version))
            return;

        var opId = BeginOperationScope();
        PublishImmediateOperation(moduleId, ResolveModuleDisplayName(moduleId));
        _ = RunSerializedAsync(opId, ct => ApplyOptionalModuleAsync(opId, version, moduleId, uninstall: false, ct));
    }

    // 单独卸载指定可选内容包（仅删除该包受管文件），绝不修改 Core 与其他可选包。
    public void UninstallOptionalModule(string moduleId)
    {
        if (string.IsNullOrWhiteSpace(moduleId) || !CanStartReadyOperation(out var version))
            return;

        var opId = BeginOperationScope();
        PublishImmediateOperation(moduleId, ResolveModuleDisplayName(moduleId), UpdateOperationPhase.Preparing, canCancel: false);
        _ = RunSerializedAsync(opId, ct => ApplyOptionalModuleAsync(opId, version, moduleId, uninstall: true, ct));
    }

    // 一键更新：依次更新 Core（若需）及所有「已安装且有更新/需修复」的可选包，不安装未安装的可选包。
    public void UpdateAllInstalled()
    {
        if (!CanStartReadyOperation(out var version))
            return;

        var opId = BeginOperationScope();
        PublishImmediateOperation("all", Localization.Get("updater.updateAllInstalled"));
        _ = RunSerializedAsync(opId, ct => UpdateAllInstalledAsync(opId, version, ct));
    }

    // 手动触发或重试 Loader 自举更新（只从 latest 清单升级，完成后需重载插件生效）。
    public void UpdateLoaderOnly()
    {
        if (_disposed || _catalog is null || _activeOperation is not null)
            return;

        var opId = BeginOperationScope();
        lock (_snapshotSync)
            _loaderError = null;
        PublishImmediateOperation("loader", Localization.Get("updater.loader.title"));
        _ = RunSerializedAsync(opId, ct => ApplyLoaderOnlyAsync(opId, ct));
    }

    // 直接使用本地已安装 Core 启动（若本会话未更新 Core 且存在未确认残留则先回滚）。
    public void LaunchLocal()
    {
        long opId;
        bool isReady;
        lock (_snapshotSync)
        {
            var current = Volatile.Read(ref _snapshot);
            if (_disposed || !current.CanContinueWithLocal || _activeOperation is { CanCancel: false })
                return;

            _statusNotice = null;
            _errorMessage = null;
            isReady = current.Stage == UpdateStage.Ready;
        }

        opId = BeginOperationScope();
        if (isReady)
        {
            PublishImmediateOperation(
                "core",
                Localization.Get("updater.core.title"),
                UpdateOperationPhase.Preparing,
                canCancel: false);
        }

        _ = RunSerializedAsync(opId, ct => LaunchLocalAsync(opId, ct));
    }

    // 取消当前进行中的可取消操作（准备/备份/下载），清理临时文件并回到 Ready 面板。
    public void CancelCurrentOperation()
    {
        lock (_snapshotSync)
        {
            if (_disposed || _activeOperation is not { CanCancel: true })
                return;

            Volatile.Write(ref _cancelledOperationId, Volatile.Read(ref _activeOperationId));
        }

        CancelCurrentOperationToken();
    }

    public void DismissNoticeOrError()
    {
        lock (_snapshotSync)
        {
            if (_disposed || _catalog is null)
                return;

            _statusNotice = null;
            _errorMessage = null;
            var current = Volatile.Read(ref _snapshot);
            if (current.Stage == UpdateStage.Ready)
                Volatile.Write(ref _snapshot, current with { StatusNotice = null, Error = null });
        }
    }

    public void ConfirmCoreLoaded()
    {
        Interlocked.Increment(ref _activeOperationId);
        lock (_snapshotSync)
        {
            _activeOperation = null;
            _coreAppliedInSession = false;
            _errorMessage = null;
            _lastProgressPhase = null;
        }

        try
        {
            var state = _stateStore.Load();
            _installedVersion = ResolveInstalledVersion(state, ResolveLayout()) ?? state.ReleaseVersion;
            _installer.ConfirmCoreLoaded(state, _config.KeepBackupsDays);
            UpdateInstaller.CleanupTemporaryFiles(ResolveLayout());
        }
        catch (Exception ex)
        {
            _updateLog.Warn($"Post-load cleanup failed: {ex.Message}");
        }

        PublishCompleted(_installedVersion);
    }

    // Core 加载失败（刚应用过更新）时由 Plugin 调用：恢复备份后重新加载。
    public void RollbackAndRetry(Action<string?> onDone, Action<string>? onAborted = null, string? failureReason = null)
    {
        if (_disposed)
            return;

        var opId = BeginOperationScope();
        _coreAppliedInSession = false;
        _ = RunRollbackSerializedAsync(opId, onDone, onAborted, failureReason);
    }

    private async Task RunRollbackSerializedAsync(
        long opId,
        Action<string?> onDone,
        Action<string>? onAborted,
        string? failureReason)
    {
        var dispatched = 0;
        string? abortReason = null;

        try
        {
            await RunSerializedAsync(opId, _ =>
            {
                if (_disposed)
                    return Task.CompletedTask;

                string? restoredVersion = null;
                var layout = ResolveLayout();
                try
                {
                    var state = _stateStore.Load();
                    if (_catalog is not null)
                    {
                        lock (_snapshotSync)
                        {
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

                    _updateLog.Warn(string.IsNullOrWhiteSpace(failureReason)
                        ? "Core load failed; rolling back the pending Core update."
                        : $"Core load failed ({failureReason}); rolling back the pending Core update.");

                    if (_installer.Rollback(state, layout))
                    {
                        restoredVersion = ResolveInstalledVersion(state, layout) ?? state.ReleaseVersion;
                        lock (_snapshotSync)
                        {
                            if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                                _installedVersion = restoredVersion;
                        }

                        _updateLog.Info(string.IsNullOrWhiteSpace(restoredVersion)
                            ? "Rolled back pending Core update to clean state (no previous Core)."
                            : $"Rolled back pending Core update to release {restoredVersion}.");
                    }
                    else
                    {
                        _updateLog.Error("Core rollback did not restore all files cleanly.");
                    }

                    if (_catalog is not null && !_disposed)
                        PublishReady(layout, expectedOpId: opId);
                }
                catch (Exception ex)
                {
                    _updateLog.Error($"Rollback failed: {ex}");
                }

                if (_disposed)
                    return Task.CompletedTask;

                try
                {
                    _framework.RunOnFrameworkThread(() =>
                    {
                        if (_disposed)
                            return;

                        try
                        {
                            onDone(restoredVersion);
                        }
                        catch (Exception ex)
                        {
                            _log.Error($"Reload after rollback failed: {ex}");
                            if (!_disposed && onAborted is not null)
                                onAborted($"Reload after rollback failed: {ex.Message}");
                        }
                    });
                    Volatile.Write(ref dispatched, 1);
                }
                catch (Exception ex)
                {
                    abortReason = ex.Message;
                    _updateLog.Error($"Rollback reload dispatch failed: {ex}");
                }

                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }
        catch (ObjectDisposedException) when (_disposed)
        {
            // 服务已释放，静默退出。
        }
        catch (Exception ex)
        {
            abortReason = ex.Message;
        }
        finally
        {
            if (Volatile.Read(ref dispatched) == 0 && !_disposed)
            {
                var err = string.IsNullOrWhiteSpace(abortReason)
                    ? "Core rollback was aborted before reload."
                    : $"Core rollback failed: {abortReason}";
                if (onAborted is not null)
                    onAborted(err);
                else
                    ReportCoreLoadFailure(err);
            }
        }
    }

    public void ReportCoreLoadFailure(string message)
    {
        var opId = Interlocked.Increment(ref _activeOperationId);
        _updateLog.Error($"Core load failed: {message}");

        bool hasCatalog;
        lock (_snapshotSync)
        {
            _activeOperation = null;
            _coreAppliedInSession = false;
            _lastProgressPhase = null;
            hasCatalog = _catalog is not null;
            _errorMessage = hasCatalog ? message : null;
        }

        if (hasCatalog)
            PublishReady(ResolveLayout(), expectedOpId: opId);
        else
            PublishFailed(message, canContinueWithLocal: false, expectedOpId: opId);
    }

    public void Dispose()
    {
        FileStream? lockStream;
        lock (_snapshotSync)
        {
            if (_disposed)
                return;

            _disposed = true;
            Interlocked.Increment(ref _activeOperationId);
            lockStream = _lockStream;
            _lockStream = null;
        }

        try
        {
            _shutdown.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 忽略已释放的令牌源。
        }

        CancelCurrentOperationToken();

        try
        {
            lockStream?.Dispose();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            // 文件锁释放失败不影响关闭流程。
        }

        _client.Dispose();

        var gateAcquired = false;
        try
        {
            gateAcquired = _workflowGate.Wait(TimeSpan.FromMilliseconds(200));
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        if (!gateAcquired)
            return;

        try
        {
            _workflowGate.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // 忽略已释放的信号量。
        }

        try
        {
            _shutdown.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // 忽略已释放的令牌源。
        }
    }

    private void BeginFetchCatalog(bool clearCache, bool recoverUnconfirmedCore)
    {
        if (_disposed)
            return;

        LoaderSelfUpdater.CleanupArtifacts(ResolveLoaderDirectory());

        var opId = BeginOperationScope();
        lock (_snapshotSync)
        {
            _startedUtc = UpdateClock.UtcNow;
            _activeOperation = null;
            _statusNotice = null;
            _errorMessage = null;
            _loaderError = null;
            _lastProgressPhase = null;
            _lastProgressTicks = 0;
        }

        if (clearCache)
        {
            _manifestCache.Clear();
            _moduleManifestCache.Clear();
        }

        if (!_config.AutoUpdate)
        {
            PublishStage(UpdateStage.Idle, expectedOpId: opId);
            _ = RunSerializedAsync(opId, ct => LoadLocalOnlyAsync(opId, ct));
            return;
        }

        PublishStage(UpdateStage.Checking, Localization.Get("updater.checking"), CoreExists(ResolveLayout()), expectedOpId: opId);
        _ = RunSerializedAsync(opId, ct => FetchCatalogAndInspectAsync(opId, recoverUnconfirmedCore, ct));
    }

    private void PublishImmediateOperation(
        string targetId,
        string targetDisplayName,
        UpdateOperationPhase phase = UpdateOperationPhase.Preparing,
        bool canCancel = true)
    {
        lock (_snapshotSync)
        {
            var op = new UpdateActiveOperation(
                targetId,
                targetDisplayName,
                phase,
                0,
                0,
                0,
                0,
                null,
                canCancel);
            _activeOperation = op;
            _statusNotice = null;
            _errorMessage = null;
            _lastProgressPhase = null;
            _lastProgressTicks = 0;

            var current = Volatile.Read(ref _snapshot);
            if (current.Stage == UpdateStage.Ready)
            {
                Volatile.Write(
                    ref _snapshot,
                    current with
                    {
                        ActiveOperation = op,
                        StatusNotice = null,
                        Error = null,
                        LoaderError = _loaderError,
                    });
            }
        }
    }

    private string ResolveModuleDisplayName(string moduleId)
    {
        var fromSnapshot = Snapshot.OptionalModules
            .FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.OrdinalIgnoreCase));
        if (fromSnapshot is not null)
            return Localization.Get(fromSnapshot.DisplayKey);

        if (_catalog is not null && _catalog.TryGetModule(moduleId, out var catalogModule) && catalogModule is not null)
            return Localization.Get(catalogModule.DisplayKey);

        if (_selectedVersion is not null && _manifestCache.TryGetValue(_selectedVersion, out var cached))
        {
            var entry = cached.Manifest.OptionalModules?
                .FirstOrDefault(m => string.Equals(m.Id, moduleId, StringComparison.OrdinalIgnoreCase));
            if (entry is not null)
                return Localization.Get(entry.DisplayKey);
        }

        return moduleId;
    }

    private bool CanStartReadyOperation(out string version)
    {
        version = string.Empty;
        if (_disposed || _catalog is null || _activeOperation is not null || string.IsNullOrWhiteSpace(_selectedVersion))
            return false;

        version = _selectedVersion;
        return true;
    }

    private long BeginOperationScope()
    {
        var opId = Interlocked.Increment(ref _activeOperationId);
        CancelCurrentOperationToken();
        return opId;
    }

    private void CancelCurrentOperationToken()
    {
        try
        {
            Volatile.Read(ref _opCts)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 忽略已释放的令牌源。
        }
    }

    private Task RunSerializedAsync(long opId, Func<CancellationToken, Task> work) =>
        Task.Run(async () =>
        {
            if (_disposed)
                return;

            try
            {
                await _workflowGate.WaitAsync(_shutdown.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                return;
            }
            catch (ObjectDisposedException) when (_disposed)
            {
                return;
            }

            CancellationTokenSource? opCts = null;
            try
            {
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                    return;

                opCts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
                var old = Interlocked.Exchange(ref _opCts, opCts);
                old?.Dispose();

                if (Volatile.Read(ref _cancelledOperationId) == opId)
                    opCts.Cancel();

                await work(opCts.Token).ConfigureAwait(false);
            }
            catch (ObjectDisposedException) when (_disposed)
            {
                // 服务已释放，静默退出。
            }
            catch (OperationCanceledException) when (_disposed)
            {
                // 服务已释放，静默退出。
            }
            catch (OperationCanceledException oce)
            {
                // 若是用户主动取消当前操作且尚未有新操作接管，负责把状态从 Preparing/Running 恢复回 Ready。
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                {
                    if (Volatile.Read(ref _cancelledOperationId) == opId)
                    {
                        lock (_snapshotSync)
                        {
                            if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
                                return;

                            _activeOperation = null;
                            _statusNotice = Localization.Get("updater.notice.cancelled");
                        }

                        if (_catalog is not null)
                            PublishReady(ResolveLayout(), expectedOpId: opId);
                    }
                    else if (!_shutdown.IsCancellationRequested)
                    {
                        Fail(oce, ResolveLayout(), expectedOpId: opId);
                    }
                }
            }
            catch (Exception ex)
            {
                if (!_disposed && Volatile.Read(ref _activeOperationId) == opId)
                    Fail(ex, ResolveLayout(), expectedOpId: opId);
            }
            finally
            {
                if (opCts is not null)
                {
                    Interlocked.CompareExchange(ref _opCts, null, opCts);
                    opCts.Dispose();
                }

                try
                {
                    _workflowGate.Release();
                }
                catch (ObjectDisposedException)
                {
                    // 服务已释放，忽略。
                }
            }
        });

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

    private async Task SelectVersionAsync(long opId, string version, CancellationToken cancellationToken)
    {
        if (_disposed || Volatile.Read(ref _activeOperationId) != opId)
            return;

        var layout = ResolveLayout();
        _config.SelectedVersion = version;
        _config.Save(_configDirectory);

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
            if (!TryRecoverPendingTransactions(opId, state, layout, forCoreCheck: !_coreAppliedInSession))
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
            if (!TryRecoverPendingTransactions(opId, state, layout, forCoreCheck: !_coreAppliedInSession))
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
            var inspection = UpdatePlanner.Inspect(cached.Manifest, layout, state, _installedVersion, _coreAppliedInSession, independentSources);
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

                if (state.PendingApply is { } pending && !_coreAppliedInSession)
                {
                    if (pending.ApplyCompleted && !pending.LaunchAttempted)
                    {
                        _coreAppliedInSession = true;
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

        Complete(opId, new UpdateOutcome(_coreAppliedInSession, layout.RuntimeRoot, localVersion, Localization.Get("updater.cancelled")));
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

    private string BuildLoaderReloadRequiredError(Version? requiredLoaderVersion)
    {
        var currentVersion = typeof(Plugin).Assembly.GetName().Version ?? new Version(0, 0, 0, 0);
        return requiredLoaderVersion is not null
            ? $"{Localization.Get("updater.minLoader")} {requiredLoaderVersion} (current {currentVersion})."
            : Localization.Get("updater.minLoader");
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
                StartedUtc = _startedUtc,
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
        ResolveEffectiveInstalledVersion(state, layout, _coreAppliedInSession);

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

    private void PublishStage(
        UpdateStage stage,
        string? message = null,
        bool canContinueWithLocal = false,
        long? expectedOpId = null)
    {
        Publish(
            new UpdateSnapshot
            {
                Stage = stage,
                LoaderVersion = _runningLoaderVersion,
                Message = message,
                CanContinueWithLocal = canContinueWithLocal,
                StartedUtc = _startedUtc,
                LogPath = _updateLog.LogPath,
            },
            expectedOpId);
    }

    private void PublishCompleted(string? releaseVersion)
    {
        Publish(new UpdateSnapshot
        {
            Stage = UpdateStage.Completed,
            ReleaseVersion = releaseVersion,
            LoaderVersion = _runningLoaderVersion,
            StartedUtc = _startedUtc,
            LogPath = _updateLog.LogPath,
        });
    }

    private void Publish(UpdateSnapshot snapshot, long? expectedOpId = null)
    {
        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            if (snapshot.ActiveOperation is null)
                _lastProgressPhase = null;

            // 不可变快照可直接发布，避免排队的旧阶段在 Completed 之后才覆盖 UI 状态。
            Volatile.Write(ref _snapshot, snapshot);
        }
    }

    private void Fail(Exception exception, RuntimeLayoutSnapshot layout, long? expectedOpId = null)
    {
        if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
            return;

        _updateLog.Error(exception.ToString());
        _log.Warning($"AEAssist4 update failed: {exception.Message}");

        bool hasCatalog;
        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            _activeOperation = null;
            hasCatalog = _catalog is not null;
            if (hasCatalog)
                _errorMessage = exception.Message;
        }

        if (hasCatalog)
        {
            PublishReady(layout, expectedOpId: expectedOpId);
            return;
        }

        PublishFailed(exception.Message, CoreExists(layout), expectedOpId);
    }

    private void PublishFailed(string message, bool canContinueWithLocal, long? expectedOpId = null)
    {
        UpdateVersionCatalog? catalog;
        string? installedVersion;
        string? selectedVersion;
        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            catalog = _catalog;
            installedVersion = _installedVersion;
            selectedVersion = _selectedVersion;
        }

        var versions = catalog is null
            ? Snapshot.Versions
            : catalog.Versions
                .Select(item => new UpdateVersionOption(
                    item.Version,
                    string.Equals(item.Version, catalog.Latest, StringComparison.Ordinal),
                    string.Equals(item.Version, installedVersion, StringComparison.Ordinal),
                    item.FileCount,
                    item.TotalBytes))
                .ToList();

        Publish(
            new UpdateSnapshot
            {
                Stage = UpdateStage.Failed,
                ReleaseVersion = installedVersion,
                SelectedVersion = selectedVersion,
                Versions = versions,
                LoaderVersion = _runningLoaderVersion,
                Error = message,
                CanContinueWithLocal = canContinueWithLocal,
                CanRetry = true,
                StartedUtc = _startedUtc,
                LogPath = _updateLog.LogPath,
            },
            expectedOpId);
    }

    private void Complete(long opId, UpdateOutcome outcome)
    {
        _framework.RunOnFrameworkThread(() =>
        {
            lock (_snapshotSync)
            {
                // 排队期间可能已经重试或卸载，只有当前操作可以发布一次完成结果。
                if (_disposed || Volatile.Read(ref _activeOperationId) != opId || _completedOperationId == opId)
                    return;

                _completedOperationId = opId;
                _activeOperation = null;
                PublishCompleted(outcome.ReleaseVersion);
            }

            Completed?.Invoke(outcome);
        });
    }

    private sealed record CachedManifest(
        UpdateManifest Manifest,
        string? ETag,
        bool RequiresNewerLoader,
        Version? RequiredLoaderVersion);
}
