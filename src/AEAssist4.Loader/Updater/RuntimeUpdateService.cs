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
internal sealed partial class RuntimeUpdateService : IDisposable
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
    private readonly object _configSync = new();

    private UpdateSnapshot _snapshot;
    private Task? _backgroundTasks;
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

    public void Refresh() => BeginFetchCatalog(clearCache: true, recoverUnconfirmedCore: !IsCoreAppliedInSession());

    public void Retry() => BeginFetchCatalog(clearCache: true, recoverUnconfirmedCore: !IsCoreAppliedInSession());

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
    // onDone 与 onAborted 均通过 IFramework.RunOnFrameworkThread 在框架线程派发（仅派发失败时就地回退）。
    public void RollbackAndRetry(Action<string?> onDone, Action<string>? onAborted = null, string? failureReason = null)
    {
        if (_disposed)
            return;

        var opId = BeginOperationScope();
        SetCoreAppliedInSession(false);
        _ = RunRollbackSerializedAsync(opId, onDone, onAborted, failureReason);
    }

    private async Task RunRollbackSerializedAsync(
        long opId,
        Action<string?> onDone,
        Action<string>? onAborted,
        string? failureReason)
    {
        var dispatched = 0;
        var dispatchFailed = false;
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
                    Volatile.Write(ref dispatchFailed, true);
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
                DispatchRollbackAborted(onAborted, err, skipFrameworkDispatch: Volatile.Read(ref dispatchFailed));
            }
        }
    }

    private void DispatchRollbackAborted(Action<string>? onAborted, string err, bool skipFrameworkDispatch)
    {
        if (_disposed)
            return;

        if (onAborted is null)
        {
            ReportCoreLoadFailure(err);
            return;
        }

        if (skipFrameworkDispatch)
        {
            InvokeRollbackAbortedFallback(onAborted, err);
            return;
        }

        try
        {
            _ = _framework.RunOnFrameworkThread(() =>
            {
                if (_disposed)
                    return;

                try
                {
                    onAborted(err);
                }
                catch (Exception ex)
                {
                    _log.Error($"Rollback abort callback failed: {ex}");
                    ReportCoreLoadFailure(err);
                }
            });
        }
        catch (Exception ex)
        {
            _updateLog.Error($"Rollback abort dispatch failed: {ex}");
            InvokeRollbackAbortedFallback(onAborted, err);
        }
    }

    private void InvokeRollbackAbortedFallback(Action<string> onAborted, string err)
    {
        try
        {
            onAborted(err);
        }
        catch (Exception inner)
        {
            _log.Error($"Rollback abort fallback callback failed: {inner}");
            ReportCoreLoadFailure(err);
        }
    }

    public void ReportCoreLoadFailure(string message)
    {
        long opId;
        bool hasCatalog;
        lock (_snapshotSync)
        {
            if (_disposed)
                return;

            opId = Interlocked.Increment(ref _activeOperationId);
            _activeOperation = null;
            _coreAppliedInSession = false;
            _lastProgressPhase = null;
            hasCatalog = _catalog is not null;
            _errorMessage = hasCatalog ? message : null;
        }

        _updateLog.Error($"Core load failed: {message}");

        if (hasCatalog)
            PublishReady(ResolveLayout(), expectedOpId: opId);
        else
            PublishFailed(message, canContinueWithLocal: false, expectedOpId: opId);
    }

    public void Dispose()
    {
        FileStream? lockStream;
        Task? pending;
        lock (_snapshotSync)
        {
            if (_disposed)
                return;

            _disposed = true;
            Interlocked.Increment(ref _activeOperationId);
            lockStream = _lockStream;
            _lockStream = null;
            pending = _backgroundTasks;
            _backgroundTasks = null;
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

        var allStopped = true;
        try
        {
            if (pending is not null && !pending.Wait(TimeSpan.FromMilliseconds(200)))
            {
                allStopped = false;
                _updateLog.Warn("Background update task did not stop within 200 ms; deferring client disposal until completion.");
                _ = pending.ContinueWith(
                    completed =>
                    {
                        if (completed.IsFaulted)
                            _updateLog.Error($"Deferred update workflow faulted: {completed.Exception?.GetBaseException().Message}");
                        DisposeTransport();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            _updateLog.Warn($"Background update task stopped with error during dispose: {ex.Message}");
        }

        if (allStopped)
            DisposeTransport();
    }

    private void DisposeTransport()
    {
        try
        {
            _client.Dispose();
        }
        catch (ObjectDisposedException)
        {
            // 忽略已释放的客户端。
        }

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

    private bool IsCoreAppliedInSession()
    {
        lock (_snapshotSync)
            return _coreAppliedInSession;
    }

    private void SetCoreAppliedInSession(bool value)
    {
        lock (_snapshotSync)
            _coreAppliedInSession = value;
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

    private Task RunSerializedAsync(long opId, Func<CancellationToken, Task> work)
    {
        lock (_snapshotSync)
        {
            if (_disposed)
                return Task.CompletedTask;

            var task = ExecuteSerializedAsync(opId, work);
            _backgroundTasks = _backgroundTasks is null || _backgroundTasks.IsCompleted
                ? task
                : Task.WhenAll(_backgroundTasks, task);
            return task;
        }
    }

    private Task ExecuteSerializedAsync(long opId, Func<CancellationToken, Task> work) =>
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


    private void PublishStage(
        UpdateStage stage,
        string? message = null,
        bool canContinueWithLocal = false,
        long? expectedOpId = null)
    {
        DateTimeOffset startedUtc;
        lock (_snapshotSync)
            startedUtc = _startedUtc;

        Publish(
            new UpdateSnapshot
            {
                Stage = stage,
                LoaderVersion = _runningLoaderVersion,
                Message = message,
                CanContinueWithLocal = canContinueWithLocal,
                StartedUtc = startedUtc,
                LogPath = _updateLog.LogPath,
            },
            expectedOpId);
    }

    private void PublishCompleted(string? releaseVersion)
    {
        DateTimeOffset startedUtc;
        lock (_snapshotSync)
            startedUtc = _startedUtc;

        Publish(new UpdateSnapshot
        {
            Stage = UpdateStage.Completed,
            ReleaseVersion = releaseVersion,
            LoaderVersion = _runningLoaderVersion,
            StartedUtc = startedUtc,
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
        DateTimeOffset startedUtc;
        lock (_snapshotSync)
        {
            if (_disposed || (expectedOpId.HasValue && Volatile.Read(ref _activeOperationId) != expectedOpId.Value))
                return;

            catalog = _catalog;
            installedVersion = _installedVersion;
            selectedVersion = _selectedVersion;
            startedUtc = _startedUtc;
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
                StartedUtc = startedUtc,
                LogPath = _updateLog.LogPath,
            },
            expectedOpId);
    }

    private void Complete(long opId, UpdateOutcome outcome)
    {
        _ = _framework.RunOnFrameworkThread(() =>
        {
            try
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
            }
            catch (Exception ex)
            {
                _log.Error($"Update completion callback failed: {ex}");
            }
        });
    }

    private sealed record CachedManifest(
        UpdateManifest Manifest,
        string? ETag,
        bool RequiresNewerLoader,
        Version? RequiredLoaderVersion);
}
