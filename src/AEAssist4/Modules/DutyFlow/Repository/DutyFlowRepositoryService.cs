using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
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
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Background Trust repository probing, package downloads, and Roslyn script validation run off the framework thread with bounded shutdown wait; UI reads immutable snapshots.")]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Synchronizes background task tracking, disabled package cache, and per-package in-flight installation guards across worker and framework threads.")]
[SuppressMessage("AEAssist4", "AEAS0008",
    Justification = "Repository status snapshots and installed metadata record wall-clock UTC timestamps for UI status display.")]
public sealed class DutyFlowRepositoryService : IDisposable
{
    private const int MaxHttpResponseBytes = 32 * 1024 * 1024;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly string? _coreAssemblyDirectory;
    private readonly Action? _onRepositoriesChangedOverride;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private readonly HashSet<Task> _inFlightTasks = [];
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
            onRepositoriesChanged: null)
    {
    }

    internal DutyFlowRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string reposRootDirectory,
        HttpMessageHandler? handler = null,
        FrameworkDispatcher? dispatcher = null,
        string? coreAssemblyDirectory = null,
        Action? onRepositoriesChanged = null)
        : this(
            configuration,
            pluginInterface,
            reposRootDirectory,
            coreAssemblyDirectory,
            dispatcher,
            handler,
            onRepositoriesChanged)
    {
    }

    private DutyFlowRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string reposRootDirectory,
        string? coreAssemblyDirectory,
        FrameworkDispatcher? dispatcher,
        HttpMessageHandler? handler,
        Action? onRepositoriesChanged)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _pluginInterface = pluginInterface ?? throw new ArgumentNullException(nameof(pluginInterface));
        _coreAssemblyDirectory = coreAssemblyDirectory;
        _dispatcher = dispatcher;
        _onRepositoriesChangedOverride = onRepositoriesChanged;
        ReposRootDirectory = Path.TrimEndingDirectorySeparator(Path.GetFullPath(reposRootDirectory));

        _configuration.DutyFlow.Normalize();
        SyncDisabledPackagesCacheLocked();

        _http = new HttpClient(handler ?? CreateDefaultHandler(), disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = MaxHttpResponseBytes,
        };

        try
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("AEAssist4/1.0");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, application/zip, application/octet-stream, */*");
            DutyFlowPackageInstaller.PruneStaleFolders(ReposRootDirectory);
            SyncSourcesFromConfiguration();
            RefreshInstalledSnapshot();
        }
        catch
        {
            DisposeTransport();
            throw;
        }
    }

    /// <summary>第三方配置包本地存储根目录（<c>DutyFlowRepos/</c>）。</summary>
    public string ReposRootDirectory { get; }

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
        lock (_gate)
        {
            var entries = _configuration.DutyFlow.RepositorySources;
            if (entries.Any(e => string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                error = "Repository URL is already configured.";
                return false;
            }

            var displayLabel = string.IsNullOrWhiteSpace(label) ? BuildDefaultLabel(location) : label.Trim();
            entries.Add(new DutyFlowRepositorySourceEntry
            {
                Url = normalizedUrl,
                Label = displayLabel,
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

        lock (_gate)
        {
            var entries = _configuration.DutyFlow.RepositorySources;
            var removed = entries.RemoveAll(e => string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase));
            if (removed == 0)
                return false;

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
        if (_disposed || string.IsNullOrWhiteSpace(url))
            return;

        LaunchBackgroundTask(token => ProbeSourceAsync(url, token));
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
    public void InstallOrUpdatePackage(string sourceUrl, string packageId)
    {
        if (_disposed || string.IsNullOrWhiteSpace(sourceUrl) || string.IsNullOrWhiteSpace(packageId))
            return;

        lock (_gate)
        {
            if (_disposed)
                return;

            if (!_inFlightInstalls.Add(packageId))
            {
                CoreLogger.Warning($"Ignored duplicate install request for Trust repository package '{packageId}': an operation is already in progress.");
                return;
            }

            if (!LaunchBackgroundTaskLocked(token => InstallOrUpdatePackageCoreWithGuardAsync(sourceUrl, packageId, token)))
                _inFlightInstalls.Remove(packageId);
        }
    }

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
                var matched = (territoryId != 0u && flow.TerritoryId == territoryId)
                    || (!string.IsNullOrWhiteSpace(dutyKey) && string.Equals(flow.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                    || (conditionId != 0u && flow.ConditionId == conditionId);
                if (!matched)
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
                if (!string.Equals(script.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase))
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

    internal async Task<bool> ProbeSourceAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!DutyFlowRepositoryUrlResolver.TryParse(url, out var location, out var parseError))
        {
            UpdateSourceState(url, DutyFlowSourceProbeState.Failed, null, null, parseError);
            return false;
        }

        UpdateSourceState(url, DutyFlowSourceProbeState.Probing, null, null, null);

        var candidates = DutyFlowRepositoryUrlResolver.BuildManifestProbeCandidates(location!);
        string? lastError = null;

        foreach (var candidate in candidates)
        {
            try
            {
                Uri manifestUri;
                if (candidate.IsGiteeLatestReleaseApi)
                {
                    var releaseJson = await FetchBytesAsync(candidate.Uri, cancellationToken).ConfigureAwait(false);
                    if (!DutyFlowRepositoryUrlResolver.TryExtractGiteeReleaseAssetUrl(
                            releaseJson,
                            DutyFlowRepositoryUrlResolver.ManifestFileName,
                            out var resolvedAsset))
                    {
                        lastError = $"Latest Gitee release does not contain {DutyFlowRepositoryUrlResolver.ManifestFileName} asset.";
                        continue;
                    }
                    manifestUri = resolvedAsset!;
                }
                else
                {
                    manifestUri = candidate.Uri;
                }

                var manifestBytes = await FetchBytesAsync(manifestUri, cancellationToken).ConfigureAwait(false);
                if (!DutyFlowRepositoryManifest.TryParse(manifestBytes, out var manifest, out var manifestError))
                {
                    lastError = manifestError;
                    continue;
                }

                UpdateSourceState(url, DutyFlowSourceProbeState.Ready, manifest, manifestUri, null);
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransientOrFormatError(ex))
            {
                lastError = ex.Message;
            }
        }

        UpdateSourceState(url, DutyFlowSourceProbeState.Failed, null, null, lastError ?? $"Failed to locate {DutyFlowRepositoryUrlResolver.ManifestFileName}.");
        return false;
    }

    internal async Task<bool> InstallOrUpdatePackageAsync(string sourceUrl, string packageId, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(sourceUrl) || string.IsNullOrWhiteSpace(packageId))
            return false;

        lock (_gate)
        {
            if (_disposed)
                return false;

            if (!_inFlightInstalls.Add(packageId))
            {
                CoreLogger.Warning($"Rejected concurrent install request for Trust repository package '{packageId}': an operation is already in progress.");
                return false;
            }
        }

        return await InstallOrUpdatePackageCoreWithGuardAsync(sourceUrl, packageId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<bool> InstallOrUpdatePackageCoreWithGuardAsync(string sourceUrl, string packageId, CancellationToken cancellationToken)
    {
        try
        {
            return await InstallOrUpdatePackageCoreAsync(sourceUrl, packageId, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                _inFlightInstalls.Remove(packageId);
        }
    }

    private async Task<bool> InstallOrUpdatePackageCoreAsync(string sourceUrl, string packageId, CancellationToken cancellationToken)
    {
        CancellationToken shutdownToken;
        try
        {
            shutdownToken = _shutdown.Token;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownToken);
        return await ExecuteInstallPackageAsync(sourceUrl, packageId, cancellationToken, linkedCts.Token).ConfigureAwait(false);
    }

    private async Task<bool> ExecuteInstallPackageAsync(
        string sourceUrl,
        string packageId,
        CancellationToken callerToken,
        CancellationToken effectiveToken)
    {
        var source = Snapshot.Sources.FirstOrDefault(s => string.Equals(s.Url, sourceUrl, StringComparison.OrdinalIgnoreCase));
        if (source?.Manifest is null || source.ResolvedManifestUri is null)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, "Repository manifest is not loaded; refresh source first.");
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

        if (!DutyFlowRepositoryUrlResolver.TryParse(source.Url, out var location, out var urlError))
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, urlError);
            return false;
        }

        SetPackageOperation(packageId, DutyFlowPackageOperationState.Downloading, null);

        var stagingRoot = Path.Combine(ReposRootDirectory, ".staging");
        var stagingDir = Path.Combine(stagingRoot, $"{package.PackageId}-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(stagingRoot);

            string? packageSha256 = null;
            var staged = false;
            var zipIntegrityOrSecurityFailed = false;
            string? lastError = null;

            var zipCandidates = DutyFlowRepositoryUrlResolver.BuildPackageZipCandidates(location!, source.ResolvedManifestUri, package);
            if (zipCandidates.Count > 0 && string.IsNullOrWhiteSpace(package.Sha256))
            {
                zipIntegrityOrSecurityFailed = true;
                lastError = "SHA-256 is required for zip package downloads.";
            }
            else
            {
                foreach (var candidate in zipCandidates)
                {
                    try
                    {
                        var downloadUri = candidate.Uri;
                        if (candidate.IsGiteeLatestReleaseApi)
                        {
                            var releaseJson = await FetchBytesAsync(downloadUri, effectiveToken).ConfigureAwait(false);
                            if (!DutyFlowRepositoryUrlResolver.TryExtractGiteeReleaseAssetUrl(releaseJson, candidate.AssetName ?? string.Empty, out var resolvedAsset))
                            {
                                lastError = $"Latest Gitee release does not contain asset '{candidate.AssetName}'.";
                                continue;
                            }
                            downloadUri = resolvedAsset!;
                        }

                        var zipBytes = await FetchBytesAsync(downloadUri, effectiveToken).ConfigureAwait(false);
                        if (!DutyFlowPackageInstaller.VerifySha256(zipBytes, package.Sha256))
                        {
                            zipIntegrityOrSecurityFailed = true;
                            lastError = "SHA-256 verification failed for downloaded package archive.";
                            break;
                        }

                        if (!DutyFlowPackageInstaller.TryStageFromZip(zipBytes, package.PackageId, stagingDir, out var stageError))
                        {
                            zipIntegrityOrSecurityFailed = true;
                            lastError = stageError;
                            break;
                        }

                        packageSha256 = package.Sha256;
                        staged = true;
                        break;
                    }
                    catch (UnsafeRedirectException ex) when (!effectiveToken.IsCancellationRequested)
                    {
                        zipIntegrityOrSecurityFailed = true;
                        lastError = ex.Message;
                        break;
                    }
                    catch (Exception ex) when (!effectiveToken.IsCancellationRequested && IsTransientOrFormatError(ex))
                    {
                        lastError = ex.Message;
                    }
                }
            }

            if (!staged && !zipIntegrityOrSecurityFailed && package.Files.Count > 0)
            {
                try
                {
                    var downloadedFiles = new List<(string RelativePath, byte[] Bytes)>(package.Files.Count);
                    foreach (var fileEntry in package.Files)
                    {
                        if (!DutyFlowPackageInstaller.TryValidateRelativePath(fileEntry.Path, out var safeRelPath, out var pathError))
                            throw new InvalidDataException(pathError ?? $"Invalid file path '{fileEntry.Path}'.");

                        if (!DutyFlowRepositoryUrlResolver.TryResolvePackageFileUri(source.ResolvedManifestUri, fileEntry, out var fileUri))
                            throw new InvalidDataException($"Invalid file URL for '{safeRelPath}'.");

                        var fileBytes = await FetchBytesAsync(fileUri!, effectiveToken).ConfigureAwait(false);
                        if (DutyFlowPackageInstaller.RequiresSha256ForLooseFile(safeRelPath))
                        {
                            if (!DutyFlowPackageInstaller.VerifySha256(fileBytes, fileEntry.Sha256))
                                throw new InvalidDataException($"SHA-256 is required and must match for script file '{safeRelPath}'.");
                        }
                        else if (!string.IsNullOrWhiteSpace(fileEntry.Sha256))
                        {
                            if (!DutyFlowPackageInstaller.VerifySha256(fileBytes, fileEntry.Sha256))
                                throw new InvalidDataException($"SHA-256 verification failed for '{safeRelPath}'.");
                        }

                        downloadedFiles.Add((safeRelPath, fileBytes));
                    }

                    if (!DutyFlowPackageInstaller.TryStageFromFiles(downloadedFiles, package.PackageId, stagingDir, out var stageError))
                    {
                        lastError = stageError;
                    }
                    else
                    {
                        staged = true;
                    }
                }
                catch (Exception ex) when (!effectiveToken.IsCancellationRequested && IsTransientOrFormatError(ex))
                {
                    lastError = ex.Message;
                }
            }

            if (!staged)
            {
                SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, lastError ?? "Failed to download or stage Trust configuration package.");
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

            DutyFlowPackageInstaller.CommitStagedPackage(ReposRootDirectory, package.PackageId, stagingDir, metadata);
            RefreshInstalledSnapshot();
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Succeeded, null);
            NotifyContentChanged(onFrameworkThread: false);

            CoreLogger.Info($"Installed Trust configuration package '{package.PackageId}' (version={package.Version ?? "-"}, flows={validatedFlows.Count}, scripts={validatedScripts.Count}) from {source.Url}.");
            return true;
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && _shutdown.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex) when (!effectiveToken.IsCancellationRequested)
        {
            SetPackageOperation(packageId, DutyFlowPackageOperationState.Failed, ex.Message);
            CoreLogger.Warning($"Failed to install Trust configuration package '{package.PackageId}': {ex.Message}");
            return false;
        }
        finally
        {
            TryDeleteDirectory(stagingDir);
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        Task[] pending;
        lock (_gate)
        {
            if (_disposed)
                return;

            _disposed = true;
            pending = [.. _inFlightTasks];
        }

        _shutdown.Cancel();
        var allStopped = true;
        try
        {
            if (pending.Length > 0 && !Task.WhenAll(pending).Wait(TimeSpan.FromSeconds(2)))
            {
                allStopped = false;
                CoreLogger.Warning("Trust repository background tasks did not stop within 2 s; deferring transport disposal until completion.");
                _ = Task.WhenAll(pending).ContinueWith(
                    static (completed, state) =>
                    {
                        if (completed.IsFaulted)
                            CoreLogger.Warning($"Trust repository background task failed during deferred disposal: {completed.Exception?.GetBaseException().Message}");
                        ((DutyFlowRepositoryService)state!).DisposeTransport();
                    },
                    this,
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (AggregateException ex) when (ex.Flatten().InnerExceptions.All(static inner => inner is OperationCanceledException))
        {
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Trust repository background task stopped with an error: {ex.Message}");
        }

        if (allStopped)
            DisposeTransport();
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

    private void DisposeTransport()
    {
        try { _shutdown.Dispose(); }
        catch (ObjectDisposedException) { }
        try { _http.Dispose(); }
        catch (ObjectDisposedException) { }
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

        CancellationToken token;
        try
        {
            token = _shutdown.Token;
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        var task = Task.Run(async () =>
        {
            try
            {
                await work(token).ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Trust repository background task failed: {ex.Message}");
            }
        });

        _inFlightTasks.Add(task);
        _ = task.ContinueWith(
            static (completed, state) =>
            {
                if (completed.IsFaulted)
                    CoreLogger.Warning($"Trust repository background task failed: {completed.Exception?.GetBaseException().Message}");
                ((DutyFlowRepositoryService)state!).UntrackTask(completed);
            },
            this,
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
        return true;
    }

    private void UntrackTask(Task task)
    {
        lock (_gate)
            _inFlightTasks.Remove(task);
    }

    private async Task<byte[]> FetchBytesAsync(Uri uri, CancellationToken cancellationToken)
    {
        if (!DutyFlowRepositoryUrlResolver.IsAllowedHttpUri(uri))
            throw new UnsafeRedirectException($"Disallowed URL scheme or host: '{uri}'.");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);

        var finalUri = response.RequestMessage?.RequestUri;
        if (finalUri is not null && !DutyFlowRepositoryUrlResolver.IsAllowedHttpUri(finalUri))
            throw new UnsafeRedirectException($"Blocked unsafe redirect downgrade to '{finalUri}'.");

        var statusCode = (int)response.StatusCode;
        if (statusCode is >= 300 and <= 399 && response.Headers.Location is { } locationHeader)
        {
            var redirectUri = locationHeader.IsAbsoluteUri ? locationHeader : new Uri(uri, locationHeader);
            if (!DutyFlowRepositoryUrlResolver.IsAllowedHttpUri(redirectUri))
                throw new UnsafeRedirectException($"Blocked unsafe redirect downgrade to '{redirectUri}'.");
        }

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > MaxHttpResponseBytes)
            throw new InvalidDataException($"HTTP response exceeds maximum allowed size ({MaxHttpResponseBytes} bytes).");

        var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var _streamScope = stream.ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[16 * 1024];
        long total = 0;
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
                break;

            total += read;
            if (total > MaxHttpResponseBytes)
                throw new InvalidDataException($"HTTP response exceeded maximum allowed size ({MaxHttpResponseBytes} bytes).");

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private sealed class UnsafeRedirectException(string message) : IOException(message);

    private void SyncSourcesFromConfiguration()
    {
        DutyFlowRepositorySourceEntry[] configured;
        lock (_gate)
            configured = [.. _configuration.DutyFlow.RepositorySources];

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
                    nextSources.Add(existing with
                    {
                        Label = string.IsNullOrWhiteSpace(entry.Label) ? existing.Label : entry.Label,
                        Enabled = entry.Enabled,
                    });
                }
                else
                {
                    var label = string.IsNullOrWhiteSpace(entry.Label) ? entry.Url : entry.Label;
                    nextSources.Add(new DutyFlowSourceSnapshot(
                        entry.Url,
                        label,
                        entry.Enabled,
                        DutyFlowSourceProbeState.Idle,
                        Manifest: null,
                        ResolvedManifestUri: null,
                        Error: null,
                        LastProbedAtUtc: null));
                }
            }

            return current with { Sources = nextSources };
        });
    }

    private void UpdateSourceState(
        string url,
        DutyFlowSourceProbeState state,
        DutyFlowRepositoryManifest? manifest,
        Uri? resolvedManifestUri,
        string? error)
    {
        var now = TimeProvider.System.GetUtcNow();
        UpdateSnapshot(current =>
        {
            var next = new List<DutyFlowSourceSnapshot>(current.Sources.Count);
            foreach (var item in current.Sources)
            {
                if (string.Equals(item.Url, url, StringComparison.OrdinalIgnoreCase))
                {
                    next.Add(item with
                    {
                        State = state,
                        Manifest = state == DutyFlowSourceProbeState.Ready ? manifest : state == DutyFlowSourceProbeState.Probing ? item.Manifest : null,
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

    private static string BuildDefaultLabel(DutyFlowRepositoryLocation location) =>
        location.Provider is DutyFlowRepositoryProvider.GitHub or DutyFlowRepositoryProvider.Gitee
            ? $"{location.Owner}/{location.Repo}"
            : location.NormalizedInputUrl;

    private static bool IsTransientOrFormatError(Exception ex) =>
        ex is HttpRequestException or IOException or InvalidDataException or UnauthorizedAccessException or OperationCanceledException;

    private static SocketsHttpHandler CreateDefaultHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
        AllowAutoRedirect = true,
    };

    private static void TryDeleteDirectory(string dir)
    {
        try
        {
            if (Directory.Exists(dir))
                Directory.Delete(dir, recursive: true);
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}
