using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>
/// 外部时间轴仓库管理服务：用户在界面填写 GitHub / Gitee 地址后，后台探测 <c>timeline-repo.json</c>、
/// 比对本地版本、按需下载整仓归档安装到 <c>Timelines/&lt;repositoryId&gt;/</c>，并支持卸载。
/// </summary>
[Service]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Timeline repository probing and archive downloads run off the framework thread with bounded shutdown wait; UI reads immutable snapshots.")]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Synchronizes background task tracking and per-repository in-flight installation guards across worker and framework threads.")]
[SuppressMessage("AEAssist4", "AEAS0008",
    Justification = "Repository state records wall-clock UTC timestamps for diagnostics only.")]
public sealed class TimelineRepositoryService : IDisposable
{
    private const int MaxHttpResponseBytes = 64 * 1024 * 1024;

    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly TimelineSessionCoordinator? _timelineCoordinator;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly IMemApiAura? _aura;
    private readonly Action? _onRepositoriesChanged;
    private readonly HttpClient _http;
    private readonly CancellationTokenSource _shutdown = new();
    private readonly object _gate = new();
    private readonly HashSet<Task> _inFlightTasks = [];
    private readonly HashSet<string> _inFlightInstalls = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TimelineRepositorySourceState> _states = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, TimelineProbeResult> _probes = new(StringComparer.OrdinalIgnoreCase);
    private TimelineRepositorySnapshot _snapshot = TimelineRepositorySnapshot.Empty;
    private bool _disposed;

    [ActivatorUtilitiesConstructor]
    public TimelineRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        RuntimePathLayout pathLayout,
        TimelineSessionCoordinator? timelineCoordinator = null,
        FrameworkDispatcher? dispatcher = null,
        IMemApiAura? aura = null)
        : this(
            configuration,
            pluginInterface,
            pathLayout.TimelinesDirectory,
            pathLayout.BundledTimelinesDirectory,
            handler: null,
            timelineCoordinator: timelineCoordinator,
            dispatcher: dispatcher,
            aura: aura,
            onRepositoriesChanged: null)
    {
    }

    internal TimelineRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string timelinesRoot,
        HttpMessageHandler? handler)
        : this(configuration, pluginInterface, timelinesRoot, bundledTimelinesRoot: null, handler)
    {
    }

    internal TimelineRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string timelinesRoot,
        string? bundledTimelinesRoot,
        HttpMessageHandler? handler)
        : this(
            configuration,
            pluginInterface,
            timelinesRoot,
            bundledTimelinesRoot,
            handler,
            timelineCoordinator: null,
            dispatcher: null,
            aura: null,
            onRepositoriesChanged: null)
    {
    }

    internal TimelineRepositoryService(
        Configuration configuration,
        IDalamudPluginInterface pluginInterface,
        string timelinesRoot,
        string? bundledTimelinesRoot,
        HttpMessageHandler? handler,
        TimelineSessionCoordinator? timelineCoordinator,
        FrameworkDispatcher? dispatcher,
        IMemApiAura? aura,
        Action? onRepositoriesChanged)
    {
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _timelineCoordinator = timelineCoordinator;
        _dispatcher = dispatcher;
        _aura = aura;
        _onRepositoriesChanged = onRepositoriesChanged;
        _configuration.CombatRoutine.TimelineRepositorySources ??= [];
        TimelinesRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(timelinesRoot));
        if (!string.IsNullOrWhiteSpace(bundledTimelinesRoot))
        {
            var normalizedBundled = Path.TrimEndingDirectorySeparator(Path.GetFullPath(bundledTimelinesRoot));
            BundledTimelinesRoot = string.Equals(normalizedBundled, TimelinesRoot, StringComparison.OrdinalIgnoreCase)
                ? null
                : normalizedBundled;
        }
        _http = new HttpClient(handler ?? CreateDefaultHandler(), disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(30),
            MaxResponseContentBufferSize = MaxHttpResponseBytes,
        };
        try
        {
            _http.DefaultRequestHeaders.UserAgent.ParseAdd("AEAssist4/1.0");
            _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, application/zip, application/octet-stream, */*");
            TimelineRepositoryInstaller.PruneStaleFolders(TimelinesRoot);
            RebuildSnapshot();
        }
        catch
        {
            DisposeTransport();
            throw;
        }
    }

    /// <summary>宿主运行期可写时间轴根目录（<c>Timelines/</c>；第三方仓库仅安装与卸载于此目录）。</summary>
    public string TimelinesRoot { get; }

    /// <summary>插件内置只读时间轴根目录（生产布局位于插件安装目录下的 <c>Timelines/</c>，与 <see cref="TimelinesRoot"/> 相同时为 null）。</summary>
    public string? BundledTimelinesRoot { get; }

    /// <summary>当前仓库源与操作状态的不可变快照。</summary>
    public TimelineRepositorySnapshot Snapshot => Volatile.Read(ref _snapshot);

    /// <summary>添加一条时间轴仓库源并立即在后台探测清单。</summary>
    public bool AddSource(string rawUrl, string? label, out string? error)
    {
        if (!TimelineRepositoryUrlResolver.TryParse(rawUrl, out var location, out error))
            return false;

        var normalizedUrl = location!.NormalizedInputUrl;
        lock (_gate)
        {
            var entries = _configuration.CombatRoutine.TimelineRepositorySources;
            if (entries.Any(e => string.Equals(e.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                error = "Repository URL is already configured.";
                return false;
            }

            entries.Add(new TimelineRepositorySourceEntry
            {
                Url = normalizedUrl,
                Label = string.IsNullOrWhiteSpace(label) ? BuildDefaultLabel(location) : label.Trim(),
            });
        }
        _configuration.Save(_pluginInterface);

        RebuildSnapshot();
        ProbeSource(normalizedUrl);
        error = null;
        return true;
    }

    /// <summary>移除一条仓库源（不删除已安装的本地仓库目录）。</summary>
    public bool RemoveSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        lock (_gate)
        {
            var entries = _configuration.CombatRoutine.TimelineRepositorySources;
            var removed = entries.RemoveAll(e => string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase));
            if (removed == 0)
                return false;

            _states.Remove(url);
            _probes.Remove(url);
        }

        _configuration.Save(_pluginInterface);
        RebuildSnapshot();
        return true;
    }

    /// <summary>刷新全部仓库源。</summary>
    public void ProbeAllSources()
    {
        string[] urls;
        lock (_gate)
            urls = [.. _configuration.CombatRoutine.TimelineRepositorySources.Select(static e => e.Url)];

        foreach (var url in urls)
            ProbeSource(url);
    }

    /// <summary>在后台探测单条仓库源的清单与版本。</summary>
    public void ProbeSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        LaunchBackgroundTask(token => ProbeSourceAsync(url, token));
    }

    /// <summary>在后台下载并安装/更新指定仓库；未探测成功时会先探测。</summary>
    public void InstallSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return;

        LaunchBackgroundTask(token => InstallSourceAsync(url, token));
    }

    /// <summary>卸载本地第三方仓库目录（官方 <c>_baseline</c> 与无清单目录拒绝）。</summary>
    public bool Uninstall(string repositoryId)
    {
        if (string.IsNullOrWhiteSpace(repositoryId))
            return false;

        lock (_gate)
        {
            if (_disposed)
                return false;

            if (!_inFlightInstalls.Add(repositoryId))
            {
                CoreLogger.Warning($"Ignored uninstall request for timeline repository '{repositoryId}': an installation or uninstall is already in progress.");
                return false;
            }
        }

        try
        {
            if (!TimelineRepositoryInstaller.Uninstall(TimelinesRoot, repositoryId))
                return false;

            CoreLogger.Info($"Uninstalled timeline repository '{repositoryId}'.");

            List<KeyValuePair<string, TimelineProbeResult>> affected;
            bool disposed;
            lock (_gate)
            {
                disposed = _disposed;
                affected = [.. _probes.Where(pair => string.Equals(pair.Value.RepositoryId, repositoryId, StringComparison.OrdinalIgnoreCase))];
            }

            foreach (var pair in affected)
            {
                SetState(pair.Key, TimelineRepositoryState.Ready, pair.Value.Manifest,
                    localVersion: null, installed: false, hasUpdate: false, error: null);
            }

            if (!disposed)
            {
                RefreshLocalVersions();
                NotifyRepositoriesChanged();
            }

            return true;
        }
        finally
        {
            lock (_gate)
                _inFlightInstalls.Remove(repositoryId);
        }
    }

    private void NotifyRepositoriesChanged()
    {
        if (_onRepositoriesChanged is not null)
        {
            _onRepositoriesChanged();
            return;
        }

        if (_timelineCoordinator is null || _dispatcher is null)
            return;

        _dispatcher.Post(() =>
        {
            // 仅在脱战状态自动重载候选列表，避免打断正在进行的战斗时间轴。
            if (_aura?.IsInCombat() != true)
                _timelineCoordinator.Reload();
        });
    }

    /// <summary>本地仓库目录（未安装时仍返回预期路径，供界面展示）。</summary>
    public string ResolveRepositoryDirectory(string repositoryId)
        => Path.Combine(TimelinesRoot, repositoryId);

    internal async Task<bool> ProbeSourceAsync(string url, CancellationToken cancellationToken = default)
    {
        if (!TimelineRepositoryUrlResolver.TryParse(url, out var location, out var parseError))
        {
            SetState(url, TimelineRepositoryState.Failed, error: parseError);
            return false;
        }

        SetState(url, TimelineRepositoryState.Probing, error: null);
        var candidates = TimelineRepositoryUrlResolver.BuildManifestCandidates(location!);
        string? lastError = null;

        foreach (var candidate in candidates)
        {
            try
            {
                var manifestBytes = await FetchBytesAsync(candidate.Uri, TimeSpan.FromSeconds(10), cancellationToken).ConfigureAwait(false);
                if (!TimelineRepositoryLayout.TryParseManifest(manifestBytes, out var manifest, out var manifestError))
                {
                    lastError = manifestError;
                    continue;
                }

                var repositoryId = manifest!.Id!;
                var conflict = FindConflictingSource(url, repositoryId);
                if (conflict is not null)
                {
                    SetState(url, TimelineRepositoryState.Failed, error: $"repository id '{repositoryId}' is already used by '{conflict}'");
                    return false;
                }

                var local = ReadLocalRepository(repositoryId);
                if (local.Invalid)
                {
                    SetState(url, TimelineRepositoryState.Failed, manifest, error: local.Error);
                    return false;
                }

                var hasUpdate = local.Installed && IsNewerVersion(manifest.Version, local.Version);
                var state = local.Installed
                    ? hasUpdate ? TimelineRepositoryState.UpdateAvailable : TimelineRepositoryState.Installed
                    : TimelineRepositoryState.Ready;

                lock (_gate)
                    _probes[url] = new TimelineProbeResult(repositoryId, manifest, candidate.Branch);

                SetState(url, state, manifest,
                    localVersion: local.Version,
                    installed: local.Installed,
                    hasUpdate: hasUpdate,
                    error: null);
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransientOrFormatError(ex))
            {
                lastError = ex.Message;
            }
        }

        SetState(url, TimelineRepositoryState.Failed, error: lastError ?? "Failed to locate timeline-repo.json.");
        return false;
    }

    internal async Task<bool> InstallSourceAsync(string url, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(url))
            return false;

        CancellationToken shutdownToken;
        lock (_gate)
        {
            if (_disposed)
                return false;
            try
            {
                shutdownToken = _shutdown.Token;
            }
            catch (ObjectDisposedException)
            {
                return false;
            }
        }

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdownToken);
        var effectiveToken = linkedCts.Token;

        TimelineProbeResult? probe;
        lock (_gate)
            _probes.TryGetValue(url, out probe);

        if (probe is null)
        {
            if (!await ProbeSourceAsync(url, effectiveToken).ConfigureAwait(false))
                return false;

            lock (_gate)
                _probes.TryGetValue(url, out probe);

            if (probe is null)
                return false;
        }

        lock (_gate)
        {
            if (_disposed)
                return false;

            if (!_inFlightInstalls.Add(probe.RepositoryId))
            {
                CoreLogger.Warning($"Ignored duplicate timeline repository install for '{probe.RepositoryId}': installation already in progress.");
                return false;
            }
        }

        try
        {
            return await InstallCoreAsync(url, probe, effectiveToken).ConfigureAwait(false);
        }
        finally
        {
            lock (_gate)
                _inFlightInstalls.Remove(probe.RepositoryId);
        }
    }

    private async Task<bool> InstallCoreAsync(string url, TimelineProbeResult probe, CancellationToken cancellationToken)
    {
        if (!TimelineRepositoryUrlResolver.TryParse(url, out var location, out var parseError))
        {
            SetState(url, TimelineRepositoryState.Failed, error: parseError);
            return false;
        }

        if (location!.Provider == AcrRepositoryProvider.Direct)
        {
            SetState(url, TimelineRepositoryState.Failed, probe.Manifest,
                error: "Direct timeline-repo.json URLs cannot be installed; use a GitHub or Gitee repository URL.");
            return false;
        }

        SetState(url, TimelineRepositoryState.Installing, probe.Manifest);
        var candidates = TimelineRepositoryUrlResolver.BuildArchiveCandidates(location, probe.Branch);
        string? lastError = null;

        foreach (var candidate in candidates)
        {
            var staged = (string?)null;
            try
            {
                var archive = await FetchBytesAsync(candidate.Uri, TimeSpan.FromSeconds(60), cancellationToken).ConfigureAwait(false);
                using var stream = new MemoryStream(archive, writable: false);

                if (!TimelineRepositoryInstaller.TryStageArchive(
                        stream, TimelinesRoot, probe.RepositoryId,
                        out var stagedDirectory, out var manifest, out var stageError))
                {
                    lastError = stageError;
                    continue;
                }

                staged = stagedDirectory;
                TimelineRepositoryInstaller.CommitStagedFolder(TimelinesRoot, probe.RepositoryId, stagedDirectory!);
                staged = null;

                CoreLogger.Info($"Installed timeline repository '{probe.RepositoryId}' (version={manifest?.Version ?? "-"}) from {url}.");
                SetState(url, TimelineRepositoryState.Installed, manifest,
                    localVersion: manifest?.Version,
                    installed: true,
                    hasUpdate: false,
                    error: null);
                RefreshLocalVersions();
                NotifyRepositoriesChanged();
                return true;
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransientOrFormatError(ex))
            {
                lastError = ex.Message;
            }
            finally
            {
                if (staged is not null)
                {
                    try
                    {
                        if (Directory.Exists(staged))
                            Directory.Delete(staged, recursive: true);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        CoreLogger.Warning($"Failed to clean staged timeline repository directory '{staged}': {ex.Message}");
                    }
                }
            }
        }

        SetState(url, TimelineRepositoryState.Failed, probe.Manifest, error: lastError ?? "Failed to download timeline repository archive.");
        return false;
    }

    private (bool Invalid, string? Error, bool Installed, string? Version) ReadLocalRepository(string repositoryId)
    {
        var directory = ResolveRepositoryDirectory(repositoryId);
        if (!Directory.Exists(directory))
        {
            if (!string.IsNullOrWhiteSpace(BundledTimelinesRoot))
            {
                var bundledDirectory = Path.Combine(BundledTimelinesRoot, repositoryId);
                if (Directory.Exists(bundledDirectory))
                {
                    var bundledInfo = TimelineRepositoryLayout.ReadRepository(bundledDirectory);
                    if (bundledInfo.IsValid && bundledInfo.Official)
                        return (true, "official baseline repository already exists", false, null);
                }
            }

            return (false, null, false, null);
        }

        var info = TimelineRepositoryLayout.ReadRepository(directory);
        if (!info.IsValid)
            return (true, info.Error, false, null);

        if (info.Official)
            return (true, "official baseline repository already exists", false, null);

        var manifestPath = Path.Combine(directory, TimelineRepositoryLayout.ManifestFileName);
        if (!File.Exists(manifestPath))
            return (true, $"directory exists without '{TimelineRepositoryLayout.ManifestFileName}'", false, null);

        try
        {
            if (TimelineRepositoryLayout.TryParseManifest(File.ReadAllBytes(manifestPath), out var manifest, out _))
                return (false, null, true, manifest?.Version);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return (true, ex.Message, false, null);
        }

        return (false, null, true, null);
    }

    private string? FindConflictingSource(string url, string repositoryId)
    {
        KeyValuePair<string, TimelineProbeResult>[] probes;
        lock (_gate)
            probes = [.. _probes];

        foreach (var pair in probes)
        {
            if (!string.Equals(pair.Key, url, StringComparison.OrdinalIgnoreCase)
                && string.Equals(pair.Value.RepositoryId, repositoryId, StringComparison.OrdinalIgnoreCase))
                return pair.Key;
        }

        return null;
    }

    private void RefreshLocalVersions()
    {
        string[] urls;
        lock (_gate)
            urls = [.. _configuration.CombatRoutine.TimelineRepositorySources.Select(static e => e.Url)];

        foreach (var url in urls)
        {
            TimelineProbeResult? probe;
            lock (_gate)
                _probes.TryGetValue(url, out probe);

            if (probe is null)
                continue;

            var local = ReadLocalRepository(probe.RepositoryId);
            if (local.Invalid)
                continue;

            var hasUpdate = local.Installed && IsNewerVersion(probe.Manifest.Version, local.Version);
            var state = local.Installed
                ? hasUpdate ? TimelineRepositoryState.UpdateAvailable : TimelineRepositoryState.Installed
                : TimelineRepositoryState.Ready;
            SetState(url, state, probe.Manifest,
                localVersion: local.Version, installed: local.Installed, hasUpdate: hasUpdate, error: null);
        }
    }

    private void SetState(
        string url,
        TimelineRepositoryState state,
        TimelineRepositoryManifest? manifest = null,
        string? localVersion = null,
        bool installed = false,
        bool hasUpdate = false,
        string? error = null)
    {
        lock (_gate)
        {
            var label = _configuration.CombatRoutine.TimelineRepositorySources
                .FirstOrDefault(e => string.Equals(e.Url, url, StringComparison.OrdinalIgnoreCase))?.Label ?? url;

            _states.TryGetValue(url, out var previous);
            _states[url] = new TimelineRepositorySourceState(
                url,
                label,
                manifest?.Id ?? previous?.RepositoryId,
                manifest?.DisplayName ?? previous?.DisplayName,
                manifest?.Version ?? (state is TimelineRepositoryState.Probing or TimelineRepositoryState.Failed ? previous?.RemoteVersion : null),
                localVersion ?? (installed ? previous?.LocalVersion : null),
                installed,
                hasUpdate,
                state,
                error,
                manifest?.DisplayNameI18n ?? previous?.DisplayNameI18n);
        }

        RebuildSnapshot();
    }

    private void RebuildSnapshot()
    {
        List<TimelineRepositorySourceState> sources;
        lock (_gate)
        {
            sources = [];
            foreach (var entry in _configuration.CombatRoutine.TimelineRepositorySources)
            {
                if (_states.TryGetValue(entry.Url, out var state))
                {
                    sources.Add(state);
                    continue;
                }

                sources.Add(new TimelineRepositorySourceState(
                    entry.Url, entry.Label, null, null, null, null, false, false, TimelineRepositoryState.Idle, null));
            }
        }

        Volatile.Write(ref _snapshot, new TimelineRepositorySnapshot(sources));
    }

    private async Task<byte[]> FetchBytesAsync(Uri uri, TimeSpan perRequestTimeout, CancellationToken cancellationToken)
    {
        using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        requestCts.CancelAfter(perRequestTimeout);

        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, requestCts.Token).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            throw new HttpRequestException($"HTTP 404 for {uri}");

        response.EnsureSuccessStatusCode();

        if (response.Content.Headers.ContentLength is > MaxHttpResponseBytes)
            throw new HttpRequestException($"response from {uri} exceeds {MaxHttpResponseBytes} bytes");

        await response.Content.LoadIntoBufferAsync(MaxHttpResponseBytes, requestCts.Token).ConfigureAwait(false);
        return await response.Content.ReadAsByteArrayAsync(requestCts.Token).ConfigureAwait(false);
    }

    internal static bool IsNewerVersion(string? remote, string? local)
        => AcrRepositoryManifest.IsNewerVersion(remote, local);

    private static bool IsTransientOrFormatError(Exception ex)
        => ex is HttpRequestException or TaskCanceledException or IOException or InvalidDataException or JsonException;

    private static string BuildDefaultLabel(AcrRepositoryLocation location)
        => location.Provider == AcrRepositoryProvider.Direct
            ? "timeline-repo"
            : $"{location.Owner}/{location.Repo}";

    private static SocketsHttpHandler CreateDefaultHandler()
        => new()
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate | DecompressionMethods.Brotli,
            AllowAutoRedirect = true,
        };

    private void LaunchBackgroundTask(Func<CancellationToken, Task> work)
    {
        CancellationToken token;
        Task task;
        lock (_gate)
        {
            if (_disposed)
                return;

            try
            {
                token = _shutdown.Token;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            task = Task.Run(() => work(token));
            _inFlightTasks.Add(task);
        }

        _ = task.ContinueWith(
            static (completed, state) =>
            {
                var (service, tracked) = ((TimelineRepositoryService, Task))state!;
                lock (service._gate)
                    service._inFlightTasks.Remove(tracked);
                if (completed.IsFaulted)
                {
                    CoreLogger.Warning($"Timeline repository background task failed: {completed.Exception?.GetBaseException().Message}");
                }
            },
            (this, task),
            CancellationToken.None,
            TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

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
                CoreLogger.Warning("Timeline repository background tasks did not stop within 2 s; deferring transport disposal until completion.");
                _ = Task.WhenAll(pending).ContinueWith(
                    static (completed, state) =>
                    {
                        if (completed.IsFaulted)
                            CoreLogger.Warning($"Timeline repository background task failed during deferred disposal: {completed.Exception?.GetBaseException().Message}");
                        ((TimelineRepositoryService)state!).DisposeTransport();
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
            CoreLogger.Warning($"Timeline repository background task stopped with an error: {ex.Message}");
        }

        if (allStopped)
            DisposeTransport();
    }

    private void DisposeTransport()
    {
        try { _shutdown.Dispose(); }
        catch (ObjectDisposedException) { }
        try { _http.Dispose(); }
        catch (ObjectDisposedException) { }
    }

    private sealed record TimelineProbeResult(string RepositoryId, TimelineRepositoryManifest Manifest, string? Branch);
}
