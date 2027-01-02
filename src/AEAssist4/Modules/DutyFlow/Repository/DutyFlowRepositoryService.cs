using AEAssist4.Framework.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using AEAssist4.Config;
using AEAssist4.ContentPacks;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.DutyFlow.Repository;

/// <summary>
/// 第三方亲信/副本流程配置仓库管理服务：负责用户仓库源持久化、后台探查 <c>trust-repo.json</c>、
/// Release/zip/散文件按需下载、流程与脚本安全校验、本地安装/启停/卸载以及框架线程热重载联动。
/// </summary>
[Service]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Synchronizes background task tracking, disabled package cache, and per-package in-flight installation guards across worker and framework threads.")]
[SuppressMessage("AEAssist4", "AEAS0008",
    Justification = "Repository status snapshots and installed metadata record wall-clock UTC timestamps for UI status display.")]
public sealed partial class DutyFlowRepositoryService : IDisposable
{
    private const int MaxHttpResponseBytes = 32 * 1024 * 1024;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly string? _coreAssemblyDirectory;
    private readonly Action? _onRepositoriesChangedOverride;
    private readonly RepositoryTransport _transport;
    private readonly ManagedBackgroundWorkHost _work = new(nameof(DutyFlowRepositoryService));
    private readonly object _gate = new();
    private readonly Dictionary<string, object> _currentProbes = new(StringComparer.OrdinalIgnoreCase);
    private readonly RepositorySourceStore _sourceStore = new();
    private readonly HashSet<string> _inFlightInstalls = new(StringComparer.OrdinalIgnoreCase);
    private HashSet<string> _disabledPackages = new(StringComparer.OrdinalIgnoreCase);
    private DutyFlowRepositorySnapshot _snapshot = DutyFlowRepositorySnapshot.Empty;
    private long _contentRevision;
    private bool _disposed;

    /// <summary>构造使用宿主配置与运行时路径布局的配置仓库服务。</summary>
    [ActivatorUtilitiesConstructor]
    public DutyFlowRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        RuntimePathLayout? pathLayout = null,
        FrameworkDispatcher? dispatcher = null)
        : this(
            configuration,
            pluginInterface,
            ResolveReposRootDirectory(pathLayout),
            pathLayout?.CoreDirectory,
            dispatcher,
            handler: null,
            onRepositoriesChanged: null,
            openBrowser: null,
            authTimeout: null,
            allowLoopbackForTests: false)
    {
    }

    internal DutyFlowRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string reposRootDirectory,
        HttpMessageHandler? handler = null,
        FrameworkDispatcher? dispatcher = null,
        string? coreAssemblyDirectory = null,
        Action? onRepositoriesChanged = null,
        Func<Uri, bool>? openBrowser = null,
        TimeSpan? authTimeout = null,
        bool allowLoopbackForTests = false)
        : this(
            configuration,
            pluginInterface,
            reposRootDirectory,
            coreAssemblyDirectory,
            dispatcher,
            handler,
            onRepositoriesChanged,
            openBrowser,
            authTimeout,
            allowLoopbackForTests)
    {
    }

    private DutyFlowRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string reposRootDirectory,
        string? coreAssemblyDirectory,
        FrameworkDispatcher? dispatcher,
        HttpMessageHandler? handler,
        Action? onRepositoriesChanged,
        Func<Uri, bool>? openBrowser,
        TimeSpan? authTimeout,
        bool allowLoopbackForTests)
    {
        ManifestAdapter = new TrustRepositoryManifestAdapter(this);
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));
        _coreAssemblyDirectory = coreAssemblyDirectory;
        _dispatcher = dispatcher;
        _onRepositoriesChangedOverride = onRepositoriesChanged;
        _openBrowser = openBrowser ?? OpenBrowserDefault;
        _authTimeout = authTimeout ?? DefaultAuthTimeout;
        ReposRootDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(reposRootDirectory));

        _configuration.DutyFlow.Normalize();
        SyncDisabledPackagesCacheLocked();
        LoadPersistedCredentialsLocked();

        _transport = new RepositoryTransport(handler,
            allowLoopback: handler is not null && allowLoopbackForTests, TimeSpan.FromSeconds(30));
        try
        {
            DutyFlowPackageInstaller.PruneStaleFolders(ReposRootDirectory);
            SyncSourcesFromConfiguration();
            RefreshInstalledSnapshot();
        }
        catch
        {
            _work.Stop(_transport.Dispose);
            throw;
        }
    }

    /// <summary>第三方配置包本地存储根目录（<c>DutyFlowRepos/</c>）。</summary>
    public string ReposRootDirectory { get; }

    internal TrustRepositoryManifestAdapter ManifestAdapter { get; }
    internal event Action? SourcesChanged;

    /// <summary>当前仓库源、已安装包与操作状态的不可变快照。</summary>
    public DutyFlowRepositorySnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>已安装或启停状态变更时的单调递增版本号（用于通知 <see cref="DutyFlowService"/> 刷新缓存）。</summary>
    public long ContentRevision => Interlocked.Read(ref _contentRevision);

    /// <summary>在安装、更新、卸载或切换启用状态后触发（存在 <see cref="FrameworkDispatcher"/> 时在框架线程派发）。</summary>
    public event Action? RepositoriesChanged;

    /// <summary>添加一条第三方配置仓库源并立即在后台发起清单探查。</summary>
    public bool AddSource(string rawUrl, string? label, out string? error)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(rawUrl, out var location, out error))
            return false;

        var normalizedUrl = location!.NormalizedInputUrl;
        if (!_transport.TryParseAllowedInitialUri(normalizedUrl, out _, out error))
            return false;

        lock (_gate)
        {
            var entries = _configuration.DutyFlow.RepositorySources;
            if (entries.Any(e => string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                error = "Repository URL is already configured.";
                return false;
            }

            var userNote = RepositorySourceStore.NormalizeUserNote(label);
            entries.Add(new DutyFlowRepositorySourceEntry
            {
                Url = normalizedUrl,
                Label = userNote,
                Enabled = true,
            });
            _configuration.DutyFlow.Normalize();
            _configuration.Save(_pluginInterface);
        }

        SyncSourcesFromConfiguration();
        ProbeSource(normalizedUrl);
        error = null;
        return true;
    }

    /// <summary>移除指定第三方配置仓库源（不自动删除已安装的本地配置包）。</summary>
    public bool RemoveSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        CancelAuthorization(url);

        lock (_gate)
        {
            var entries = _configuration.DutyFlow.RepositorySources;
            var removed = entries.RemoveAll(e => string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase));
            if (removed == 0)
                return false;

            _currentProbes.Remove(url);
            if (_credentials.Remove(url))
                PersistCredentialsLocked();

            _configuration.Save(_pluginInterface);
        }

        SyncSourcesFromConfiguration();
        return true;
    }

    /// <summary>切换已安装配置包的启用状态并触发热重载。</summary>
    public bool SetPackageEnabled(string packageId, bool enabled)
    {
        if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
            return false;

        var changed = false;
        lock (_gate)
        {
            var disabled = _configuration.DutyFlow.DisabledRepositoryPackages;
            if (enabled)
            {
                changed = disabled.RemoveAll(id => string.Equals(id, packageId, StringComparison.OrdinalIgnoreCase)) > 0;
            }
            else if (!disabled.Any(id => string.Equals(id, packageId, StringComparison.OrdinalIgnoreCase)))
            {
                disabled.Add(packageId);
                changed = true;
            }

            if (changed)
            {
                _configuration.DutyFlow.Normalize();
                SyncDisabledPackagesCacheLocked();
                _configuration.Save(_pluginInterface);
            }
        }

        if (!changed)
            return false;

        RefreshInstalledSnapshot();
        NotifyContentChanged(onFrameworkThread: true);
        return true;
    }

    /// <summary>刷新本地 <c>DutyFlowRepos/</c> 目录的已安装配置包快照。</summary>
    public void RefreshInstalledSnapshot()
    {
        HashSet<string> disabledCopy;
        lock (_gate)
            disabledCopy = new HashSet<string>(_disabledPackages, StringComparer.OrdinalIgnoreCase);

        var installed = DutyFlowPackageInstaller.ScanInstalledPackages(ReposRootDirectory, disabledCopy);
        UpdateSnapshot(current => current with { InstalledByPackageId = installed });
    }

    /// <summary>触发单个仓库源的后台清单探查。</summary>
    public void ProbeSource(string url)
    {
        if (BeginProbe(url) is { } probe)
            LaunchBackgroundTask(token => ManifestAdapter.ProbeAsync(url, probe, token).AsTask());
    }

    /// <summary>触发全部启用仓库源的后台清单探查与本地已安装包扫描。</summary>
    public void ProbeAllSources()
    {
        if (_disposed)
            return;

        RefreshInstalledSnapshot();
        var sources = Snapshot.Sources;
        foreach (var source in sources)
        {
            if (source.Enabled)
                ProbeSource(source.Url);
        }
    }

    /// <summary>后台下载、校验并安装（或更新）指定仓库源中的配置包，成功后自动通知热重载。</summary>
    public void InstallOrUpdatePackage(string sourceUrl, string packageId) =>
        _ = InstallOrUpdatePackageAsync(sourceUrl, packageId);

    /// <summary>卸载并删除本地 <c>DutyFlowRepos/&lt;packageId&gt;/</c> 目录，并清理其禁用标记与触发热重载。</summary>
    public bool UninstallPackage(string packageId)
    {
        if (!DutyFlowRepositoryManifest.IsValidPackageId(packageId))
            return false;

        lock (_gate)
        {
            if (_disposed)
                return false;

            if (!_inFlightInstalls.Add(packageId))
            {
                CoreLogger.Warning($"Ignored uninstall request for Trust repository package '{packageId}': an operation is already in progress.");
                SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, "Another install or uninstall is already in progress.");
                return false;
            }
        }

        try
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Uninstalling, null);
            DutyFlowPackageInstaller.UninstallPackage(ReposRootDirectory, packageId);

            lock (_gate)
            {
                var removedDisabled = _configuration.DutyFlow.DisabledRepositoryPackages
                    .RemoveAll(id => string.Equals(id, packageId, StringComparison.OrdinalIgnoreCase));
                if (removedDisabled > 0)
                {
                    SyncDisabledPackagesCacheLocked();
                    _configuration.Save(_pluginInterface);
                }
            }

            RefreshInstalledSnapshot();
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Succeeded, null);
            NotifyContentChanged(onFrameworkThread: true);
            CoreLogger.Info($"Uninstalled Trust repository package '{packageId}'.");
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, ex.Message);
            CoreLogger.Warning($"Failed to uninstall Trust repository package '{packageId}': {ex.Message}");
            return false;
        }
        finally
        {
            lock (_gate)
                _inFlightInstalls.Remove(packageId);
        }
    }

    /// <summary>返回所有已启用且已安装的第三方配置包（按 <c>PackageId</c> 序数确定性升序排列）。</summary>
    public IReadOnlyList<DutyFlowInstalledPackageInfo> GetEnabledInstalledPackages()
    {
        var installed = Snapshot.InstalledByPackageId;
        if (installed.Count == 0)
            return [];

        var list = new List<DutyFlowInstalledPackageInfo>(installed.Count);
        foreach (var pkg in installed.Values)
        {
            if (pkg.Enabled)
                list.Add(pkg);
        }

        list.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.PackageId, b.PackageId));
        return list;
    }

    /// <summary>从已启用的第三方配置包索引中 O(1) 解析匹配目标副本的单份流程文件路径（按 <c>PackageId</c> 升序确定性优先）。</summary>
    public bool TryResolveFlowFile(uint territoryId, string? dutyKey, uint conditionId, out string filePath)
        => TryResolveFlowFile(territoryId, dutyKey, conditionId, null, out filePath);

    internal bool TryResolveFlowFile(
        uint territoryId, string? dutyKey, uint conditionId, string? officialDuty, out string filePath)
    {
        filePath = string.Empty;
        if (territoryId == 0u && string.IsNullOrWhiteSpace(dutyKey) && conditionId == 0u)
            return false;

        var packages = GetEnabledInstalledPackages();
        for (var i = 0; i < packages.Count; i++)
        {
            var pkg = packages[i];
            for (var j = 0; j < pkg.Flows.Count; j++)
            {
                var flow = pkg.Flows[j];
                if (!RepositorySourceArbiter.MatchesDuty(territoryId, dutyKey, conditionId,
                        flow.TerritoryId, flow.DutyKey, flow.ConditionId, officialDuty))
                    continue;

                if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, flow.RelativePath, out var candidate)
                    && File.Exists(candidate))
                {
                    filePath = candidate;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>从已启用的第三方配置包索引中解析指定 <paramref name="scriptKey"/> 对应的脚本文件路径。</summary>
    public bool TryResolveScriptFile(string scriptKey, string? dutyKey, out string filePath)
    {
        filePath = string.Empty;
        if (string.IsNullOrWhiteSpace(scriptKey))
            return false;

        var packages = GetEnabledInstalledPackages();
        for (var i = 0; i < packages.Count; i++)
        {
            var pkg = packages[i];
            for (var j = 0; j < pkg.Scripts.Count; j++)
            {
                var script = pkg.Scripts[j];
                if (!string.Equals(script.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase)
                    || !string.IsNullOrWhiteSpace(dutyKey) && !string.IsNullOrWhiteSpace(script.DutyKey)
                    && !string.Equals(dutyKey, script.DutyKey, StringComparison.OrdinalIgnoreCase))
                    continue;

                if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, script.RelativePath, out var candidate)
                    && File.Exists(candidate))
                {
                    filePath = candidate;
                    return true;
                }
            }

            // 兼容手动放入的无索引配置包：按规范路径查找 duties/<dutyKey>/flow-script.cs 或 flow-scripts/<scriptKey>.cs。
            if (!pkg.ManagedByRepository)
            {
                if (!string.IsNullOrWhiteSpace(dutyKey)
                    && DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, $"duties/{dutyKey}/flow-script.cs", out var byDuty)
                    && File.Exists(byDuty))
                {
                    filePath = byDuty;
                    return true;
                }

                if (DutyFlowPackageInstaller.TryResolvePackageRelativeFile(pkg.PackageDirectory, $"flow-scripts/{scriptKey}.cs", out var flat)
                    && File.Exists(flat))
                {
                    filePath = flat;
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>收集已启用第三方配置包中与指定 <paramref name="territoryId"/> 关联的脚本键（供进本预热编译）。</summary>
    public void CollectScriptKeysForTerritory(uint territoryId, List<string> targetKeys, out string? matchedDutyKey)
    {
        matchedDutyKey = null;
        if (territoryId == 0u || targetKeys is null)
            return;

        var packages = GetEnabledInstalledPackages();
        for (var i = 0; i < packages.Count; i++)
        {
            var pkg = packages[i];
            string? pkgDutyKey = null;
            for (var j = 0; j < pkg.Flows.Count; j++)
            {
                if (pkg.Flows[j].TerritoryId == territoryId)
                {
                    pkgDutyKey = pkg.Flows[j].DutyKey;
                    matchedDutyKey ??= pkgDutyKey;
                    break;
                }
            }

            if (pkgDutyKey is null || pkg.Scripts.Count == 0)
                continue;

            for (var s = 0; s < pkg.Scripts.Count; s++)
            {
                var script = pkg.Scripts[s];
                if (string.IsNullOrWhiteSpace(script.DutyKey)
                    || string.Equals(script.DutyKey, pkgDutyKey, StringComparison.OrdinalIgnoreCase))
                {
                    if (!targetKeys.Contains(script.ScriptKey, StringComparer.OrdinalIgnoreCase))
                        targetKeys.Add(script.ScriptKey);
                }
            }
        }
    }

    internal Task<bool> ProbeSourceAsync(string url, CancellationToken cancellationToken = default)
        => BeginProbe(url) is { } probe
            ? ManifestAdapter.ProbeAsync(url, probe, cancellationToken).AsTask()
            : Task.FromResult(false);

    private object? BeginProbe(string url)
    {
        lock (_gate)
        {
            if (_disposed || string.IsNullOrWhiteSpace(url)
                || !_configuration.DutyFlow.RepositorySources.Any(s => string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase)))
                return null;

            // Reserve the request before dispatch so a delayed worker cannot supersede a newer click.
            return _currentProbes[url] = new object();
        }
    }

    internal Task<bool> InstallOrUpdatePackageAsync(string sourceUrl, string packageId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(sourceUrl) || string.IsNullOrWhiteSpace(packageId))
            return Task.FromResult(false);

        lock (_gate)
        {
            if (_disposed)
                return Task.FromResult(false);
            if (!_inFlightInstalls.Add(packageId))
            {
                CoreLogger.Warning($"Rejected concurrent install request for Trust repository package '{packageId}': an operation is already in progress.");
                return Task.FromResult(false);
            }

            return _work.RunAsync(_ => InstallOrUpdatePackageCoreWithGuardAsync(sourceUrl, packageId, cancellationToken).AsTask());
        }
    }

    private async ContextFreeTask<bool> InstallOrUpdatePackageCoreWithGuardAsync(string sourceUrl, string packageId, CancellationToken cancellationToken)
    {
        try
        {
            return await InstallOrUpdatePackageCoreAsync(sourceUrl, packageId, cancellationToken);
        }
        finally
        {
            lock (_gate)
                _inFlightInstalls.Remove(packageId);
        }
    }

    private async ContextFreeTask<bool> InstallOrUpdatePackageCoreAsync(string sourceUrl, string packageId, CancellationToken cancellationToken)
    {
        using var linkedCts = _work.Link(cancellationToken);
        return await ExecuteInstallPackageAsync(sourceUrl, packageId, cancellationToken, linkedCts.Token);
    }

    private async ContextFreeTask<bool> ExecuteInstallPackageAsync(
        string sourceUrl,
        string packageId,
        CancellationToken callerToken,
        CancellationToken effectiveToken)
    {
        var source = Snapshot.Sources.FirstOrDefault(s => string.Equals(s.Url, sourceUrl, StringComparison.OrdinalIgnoreCase));
        if (source is not { Enabled: true } || source.Manifest is null || source.ResolvedManifestUri is null)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, "Repository manifest is not loaded; refresh source first.");
            return false;
        }

        if (Snapshot.InstalledByPackageId.TryGetValue(packageId, out var installed)
            && !RepositorySourceArbiter.CanManageTrust(installed, source.Url))
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, "The package is already installed from a different source.");
            return false;
        }

        var package = source.Manifest.Packages.FirstOrDefault(p => string.Equals(p.PackageId, packageId, StringComparison.OrdinalIgnoreCase));
        if (package is null)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, $"Package '{packageId}' was not found in repository manifest.");
            return false;
        }

        if (!DutyFlowRepositoryManifest.IsFlowSchemaCompatible(package))
        {
            SetPackageOperation(
                packageId,
                DutyFlowPackageOperationState.Failed,
                $"Incompatible flowSchemaVersion {package.FlowSchemaVersion} (supported <= {DutyFlowRepositoryManifest.CurrentFlowSchemaVersion}).");
            return false;
        }

        SetPackageOperation(packageId, DutyFlowPackageOperationState.Downloading, null);

        var stagingRoot = Path.Combine(ReposRootDirectory, ".staging");
        var stagingDir = Path.Combine(stagingRoot, $"{package.PackageId}-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(stagingRoot);

            var (packageSha256, stageError) = await ManifestAdapter.StageAsync(
                source.Url, source.ResolvedManifestUri, package, stagingDir, effectiveToken);
            if (stageError is not null)
            {
                SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, stageError);
                return false;
            }

            SetPackageOperation(packageId, DutyFlowPackageOperationState.Validating, null);
            if (!DutyFlowPackageInstaller.TryValidateStagedPackage(
                    stagingDir,
                    _coreAssemblyDirectory,
                    out var validatedFlows,
                    out var validatedScripts,
                    out var validationError,
                    effectiveToken))
            {
                SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, validationError ?? "Package validation failed.");
                return false;
            }

            SetPackageOperation(packageId, DutyFlowPackageOperationState.Installing, null);
            var scriptKeys = validatedScripts.Select(static s => s.ScriptKey).ToArray();
            var metadata = new DutyFlowInstalledMetadata(
                package.PackageId,
                package.DisplayName,
                package.Version,
                source.Url,
                packageSha256,
                ContainsScripts: validatedScripts.Count > 0 || package.ContainsScripts,
                InstalledAtUtc: TimeProvider.System.GetUtcNow(),
                Flows: validatedFlows,
                Scripts: validatedScripts,
                ScriptKeys: scriptKeys);

            effectiveToken.ThrowIfCancellationRequested();
            DutyFlowPackageInstaller.CommitStagedPackage(ReposRootDirectory, package.PackageId, stagingDir, metadata);
            RefreshInstalledSnapshot();
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Succeeded, null);
            NotifyContentChanged(onFrameworkThread: false);

            CoreLogger.Info($"Installed Trust configuration package '{package.PackageId}' (version={package.Version ?? "-"}, flows={validatedFlows.Count}, scripts={validatedScripts.Count}) from {source.Url}.");
            return true;
        }
        catch (OperationCanceledException) when (effectiveToken.IsCancellationRequested)
        {
            if (!callerToken.IsCancellationRequested)
                return false;
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, "Installation cancelled.");
            throw;
        }
        catch (Exception ex) when (!effectiveToken.IsCancellationRequested)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, ex.Message);
            CoreLogger.Warning($"Failed to install Trust configuration package '{package.PackageId}': {ex.Message}");
            return false;
        }
        finally
        {
            ContentPackArchiveExtractor.TryDeleteDirectory(stagingDir);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            _currentProbes.Clear();
            CancelAllActiveAuthFlowsLocked();
        }
        _work.Stop(_transport.Dispose);
    }

    private void NotifyContentChanged(bool onFrameworkThread)
    {
        Interlocked.Increment(ref _contentRevision);
        if (_disposed)
            return;

        if (!onFrameworkThread && _dispatcher is not null)
        {
            try
            {
                _dispatcher.Post(InvokeRepositoriesChanged);
            }
            catch (Exception ex) when (ex is InvalidOperationException or ObjectDisposedException)
            {
                BoundaryDiagnostics.Record(ex);
            }
        }
        else
        {
            InvokeRepositoriesChanged();
        }
    }

    private void InvokeRepositoriesChanged()
    {
        if (_disposed)
            return;

        try
        {
            _onRepositoriesChangedOverride?.Invoke();
            RepositoriesChanged?.Invoke();
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Trust repository change handler failed: {ex.Message}");
        }
    }

    private void SyncDisabledPackagesCacheLocked()
    {
        var next = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var list = _configuration.DutyFlow.DisabledRepositoryPackages;
        for (var i = 0; i < list.Count; i++)
        {
            if (!string.IsNullOrWhiteSpace(list[i]))
                next.Add(list[i].Trim());
        }
        _disabledPackages = next;
    }

    private void LaunchBackgroundTask(Func<CancellationToken, Task> work)
    {
        lock (_gate)
            LaunchBackgroundTaskLocked(work);
    }

    private bool LaunchBackgroundTaskLocked(Func<CancellationToken, Task> work)
    {
        if (_disposed)
            return false;

        _ = _work.RunAsync(work);
        return true;
    }

    private void SyncSourcesFromConfiguration()
    {
        DutyFlowRepositorySourceEntry[] configured;
        lock (_gate)
        {
            configured = [.. _configuration.DutyFlow.RepositorySources];
            _sourceStore.SyncFromConfigured(configured
                .Where(e => !string.IsNullOrWhiteSpace(e.Url))
                .Select(e => (e.Url, (string?)e.Label, e.Enabled)));

            UpdateSnapshot(current =>
            {
                var existingByUrl = new Dictionary<string, DutyFlowSourceSnapshot>(StringComparer.OrdinalIgnoreCase);
                foreach (var source in current.Sources)
                    existingByUrl.TryAdd(source.Url, source);

                var nextSources = new List<DutyFlowSourceSnapshot>(configured.Length);
                foreach (var entry in configured)
                {
                    if (string.IsNullOrWhiteSpace(entry.Url))
                        continue;

                    if (existingByUrl.TryGetValue(entry.Url, out var existing))
                    {
                        var resolvedLabel = _sourceStore.TryGet(entry.Url, out var stored)
                            ? RepositorySourceStore.ComputeDisplayName(stored.UserNote, existing.Manifest?.Name, entry.Url)
                            : RepositorySourceStore.ComputeDisplayName(entry.Label, existing.Manifest?.Name, entry.Url);
                        nextSources.Add(existing with
                        {
                            Label = resolvedLabel,
                            Enabled = entry.Enabled,
                        });
                    }
                    else
                    {
                        var resolvedLabel = _sourceStore.TryGet(entry.Url, out var stored)
                            ? stored.DisplayName
                            : RepositorySourceStore.ComputeDisplayName(entry.Label, manifestName: null, entry.Url);
                        nextSources.Add(new DutyFlowSourceSnapshot(
                            entry.Url,
                            resolvedLabel,
                            entry.Enabled,
                            DutyFlowSourceProbeState.Idle,
                            Manifest: null,
                            ResolvedManifestUri: null,
                            Error: null,
                            LastProbedAtUtc: null,
                            Auth: BuildInitialAuthSnapshot(entry.Url)));
                    }
                }

                return current with { Sources = nextSources };
            });
        }
        SourcesChanged?.Invoke();
    }

    internal bool UpdateSourceState(
        string url,
        object probe,
        DutyFlowSourceProbeState state,
        DutyFlowRepositoryManifest? manifest,
        Uri? resolvedManifestUri,
        string? error)
    {
        var now = TimeProvider.System.GetUtcNow();
        var labelChanged = false;
        lock (_gate)
        {
            if (!_currentProbes.TryGetValue(url, out var currentProbe) || !ReferenceEquals(currentProbe, probe))
                return false;
            if (state != DutyFlowSourceProbeState.Probing)
                _currentProbes.Remove(url);

            var explicitUserLabel = _configuration.DutyFlow.RepositorySources
                .FirstOrDefault(entry => string.Equals(entry.Url, url, StringComparison.OrdinalIgnoreCase))?.Label;
            if (!_sourceStore.Contains(url))
                _sourceStore.TryAdd(url, explicitUserLabel, enabled: true, out _);
            UpdateSnapshot(current =>
            {
                var next = new List<DutyFlowSourceSnapshot>(current.Sources.Count);
                foreach (var item in current.Sources)
                {
                    if (string.Equals(item.Url, url, StringComparison.OrdinalIgnoreCase))
                    {
                        var nextManifest = state == DutyFlowSourceProbeState.Ready ? manifest : state == DutyFlowSourceProbeState.Probing ? item.Manifest : null;
                        // 经 RepositorySourceStore 更新清单名，绝不覆写 UserNote。
                        var nextLabel = _sourceStore.UpdateManifestName(item.Url, nextManifest?.Name, out var updated)
                            ? updated.DisplayName
                            : RepositorySourceStore.ComputeDisplayName(explicitUserLabel, nextManifest?.Name, item.Url);
                        if (!string.Equals(item.Label, nextLabel, StringComparison.Ordinal))
                            labelChanged = true;

                        next.Add(item with
                        {
                            Label = nextLabel,
                            State = state,
                            Manifest = nextManifest,
                            ResolvedManifestUri = state == DutyFlowSourceProbeState.Ready ? resolvedManifestUri : state == DutyFlowSourceProbeState.Probing ? item.ResolvedManifestUri : null,
                            Error = error,
                            LastProbedAtUtc = state is DutyFlowSourceProbeState.Ready or DutyFlowSourceProbeState.Failed ? now : item.LastProbedAtUtc,
                        });
                    }
                    else
                    {
                        next.Add(item);
                    }
                }
                return current with { Sources = next };
            });
        }

        SourcesChanged?.Invoke();
        if (labelChanged && state == DutyFlowSourceProbeState.Ready)
            Interlocked.Increment(ref _contentRevision);
        return true;
    }

    private void SetPackageOperation(string packageId, DutyFlowPackageOperationState state, string? error)
    {
        var now = TimeProvider.System.GetUtcNow();
        UpdateSnapshot(current =>
        {
            var next = new Dictionary<string, DutyFlowPackageOperationStatus>(current.OperationsByPackageId, StringComparer.OrdinalIgnoreCase)
            {
                [packageId] = new DutyFlowPackageOperationStatus(state, error, now),
            };
            return current with { OperationsByPackageId = next };
        });
    }

    private void UpdateSnapshot(Func<DutyFlowRepositorySnapshot, DutyFlowRepositorySnapshot> transform)
    {
        while (true)
        {
            var observed = Volatile.Read(ref _snapshot);
            var updated = transform(observed);
            if (ReferenceEquals(Interlocked.CompareExchange(ref _snapshot, updated, observed), observed))
                return;
        }
    }

    private static string ResolveReposRootDirectory(RuntimePathLayout? pathLayout)
    {
        if (pathLayout is not null && !string.IsNullOrWhiteSpace(pathLayout.DutyFlowReposDirectory))
            return pathLayout.DutyFlowReposDirectory;

        return Path.Combine(App.BaseDirectory, "DutyFlowRepos");
    }

    internal static bool IsTransientOrFormatError(Exception ex) =>
        ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException;
}
