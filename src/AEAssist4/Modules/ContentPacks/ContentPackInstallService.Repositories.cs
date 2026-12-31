using System.Collections.Frozen;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Framework.Async;

namespace AEAssist4.ContentPacks;

// ContentPackInstallService 的配置仓库源管理部分：负责持久化 repositories.json、按需后台探查远程索引与按包安装。
public sealed partial class ContentPackInstallService
{
    /// <summary>配置仓库源列表持久化文件名（与 pack.json、sources.json 物理分离）。</summary>
    public const string RepositoriesFileName = "repositories.json";

    private const int RepositoriesSchemaVersion = 1;

    private readonly object _reposLock = new();
    private bool _reposLoaded;
    private List<ContentPackRepositorySourceSnapshot> _repoSources = [];
    private readonly Dictionary<string, string> _repoCustomLabels = new(StringComparer.OrdinalIgnoreCase);
    private IReadOnlyList<ContentPackRepositorySourceSnapshot> _repoSourcesSnapshot = [];
    private string? _lastCorruptReposPathBackedUp;

    /// <inheritdoc />
    public IReadOnlyList<ContentPackRepositorySourceSnapshot> RepositorySources
    {
        get
        {
            EnsureRepositoriesLoaded();
            return Volatile.Read(ref _repoSourcesSnapshot);
        }
    }

    /// <inheritdoc />
    public event Action? RepositorySourcesChanged;

    /// <inheritdoc />
    public bool TryAddRepositorySource(string indexUrl, string? label, out string? error)
    {
        if (!TryParseAllowedInitialUri(indexUrl, out var parsedUri, out error))
            return false;

        var normalizedUrl = parsedUri.AbsoluteUri;
        EnsureRepositoriesLoaded();

        lock (_reposLock)
        {
            if (_repoSources.Any(s => string.Equals(s.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
            {
                error = "Repository URL is already configured.";
                return false;
            }

            var customLabel = string.IsNullOrWhiteSpace(label) ? string.Empty : label.Trim();
            _repoCustomLabels[normalizedUrl] = customLabel;
            var displayLabel = RepositoryDisplayNameResolver.Resolve(customLabel, manifestName: null, normalizedUrl);

            _repoSources.Add(new ContentPackRepositorySourceSnapshot(
                normalizedUrl,
                displayLabel,
                ContentPackRepoProbeState.Idle,
                Index: null,
                Error: null,
                Etag: null,
                LastProbedUtc: null));

            SaveRepositoriesStoreLocked();
            PublishRepositorySnapshotsLocked();
        }

        NotifyRepositorySourcesChanged();
        ProbeRepositorySource(normalizedUrl);
        error = null;
        return true;
    }

    /// <inheritdoc />
    public bool RemoveRepositorySource(string indexUrl)
    {
        if (string.IsNullOrWhiteSpace(indexUrl))
            return false;

        EnsureRepositoriesLoaded();
        var trimmed = indexUrl.Trim();
        var removed = false;
        lock (_reposLock)
        {
            removed = _repoSources.RemoveAll(s => string.Equals(s.Url, trimmed, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                _repoCustomLabels.Remove(trimmed);
                SaveRepositoriesStoreLocked();
                PublishRepositorySnapshotsLocked();
            }
        }

        if (removed)
            NotifyRepositorySourcesChanged();
        return removed;
    }

    /// <inheritdoc />
    public void ProbeRepositorySource(string indexUrl)
    {
        if (_disposed || string.IsNullOrWhiteSpace(indexUrl))
            return;

        EnsureRepositoriesLoaded();
        var trimmed = indexUrl.Trim();
        string? etag = null;
        lock (_reposLock)
        {
            var idx = FindRepoIndexLocked(trimmed);
            if (idx < 0)
                return;

            var existing = _repoSources[idx];
            if (existing.State == ContentPackRepoProbeState.Probing)
                return;

            etag = existing.Etag;
            _repoSources[idx] = existing with
            {
                State = ContentPackRepoProbeState.Probing,
                Error = null,
            };
            PublishRepositorySnapshotsLocked();
        }

        NotifyRepositorySourcesChanged();
        var task = ProbeRepositorySourceCoreAsync(trimmed, etag);
        TrackTask(task);
    }

    /// <inheritdoc />
    public void ProbeAllRepositorySources()
    {
        if (_disposed)
            return;

        EnsureRepositoriesLoaded();
        string[] urls;
        lock (_reposLock)
        {
            urls = _repoSources.Select(s => s.Url).ToArray();
        }

        for (var i = 0; i < urls.Length; i++)
            ProbeRepositorySource(urls[i]);
    }

    /// <inheritdoc />
    public async ContextFreeTask<ContentPackInstallResult> InstallPackFromRepositoryAsync(
        string indexUrl,
        string packId,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(indexUrl) || string.IsNullOrWhiteSpace(packId))
            return PublishFailure("install_remote", packId, "repository URL or packId is empty");

        EnsureRepositoriesLoaded();
        ContentPackRemoteIndex? index = null;
        var trimmedUrl = indexUrl.Trim();
        lock (_reposLock)
        {
            var idx = FindRepoIndexLocked(trimmedUrl);
            if (idx >= 0)
                index = _repoSources[idx].Index;
        }

        if (index is null)
        {
            var fetched = await FetchRemoteIndexAsync(trimmedUrl, etag: null, ct);
            if (!fetched.Succeeded || fetched.Index is null)
                return PublishFailure("install_remote", packId, fetched.Error ?? "failed to fetch repository index");
            index = fetched.Index;
        }

        var entry = index.Packs.FirstOrDefault(p => string.Equals(p.PackId, packId, StringComparison.OrdinalIgnoreCase));
        if (entry is null)
            return PublishFailure("install_remote", packId, $"pack '{packId}' not found in repository index");

        return await InstallFromRemoteArchiveAsync(
            entry.ArchiveUrl,
            entry.ArchiveSha256,
            index.SourceId,
            entry.PackManifestSha256,
            trimmedUrl,
            ct);
    }

    private async Task ProbeRepositorySourceCoreAsync(string indexUrl, string? etag)
    {
        try
        {
            var fetch = await FetchRemoteIndexAsync(indexUrl, etag, _shutdown.Token);
            var checkedUtc = GetUtcNowIso();
            ContentPackRemoteIndex? readyIndex = null;

            lock (_reposLock)
            {
                var idx = FindRepoIndexLocked(indexUrl);
                if (idx < 0)
                    return;

                var current = _repoSources[idx];
                if (!fetch.Succeeded)
                {
                    _repoSources[idx] = current with
                    {
                        State = ContentPackRepoProbeState.Failed,
                        Error = fetch.Error ?? "probe failed",
                        LastProbedUtc = checkedUtc,
                    };
                }
                else if (fetch.NotModified && current.Index is not null)
                {
                    readyIndex = current.Index;
                    _repoSources[idx] = current with
                    {
                        State = ContentPackRepoProbeState.Ready,
                        Error = null,
                        Etag = fetch.Etag ?? current.Etag,
                        LastProbedUtc = checkedUtc,
                    };
                }
                else if (fetch.Index is not null)
                {
                    readyIndex = fetch.Index;
                    _repoCustomLabels.TryGetValue(current.Url, out var customLabel);
                    var resolvedLabel = RepositoryDisplayNameResolver.Resolve(customLabel, fetch.Index.DisplayName, current.Url);
                    _repoSources[idx] = current with
                    {
                        Label = resolvedLabel,
                        State = ContentPackRepoProbeState.Ready,
                        Index = fetch.Index,
                        Error = null,
                        Etag = fetch.Etag,
                        LastProbedUtc = checkedUtc,
                    };
                }
                else
                {
                    _repoSources[idx] = current with
                    {
                        State = ContentPackRepoProbeState.Failed,
                        Error = "empty repository index",
                        LastProbedUtc = checkedUtc,
                    };
                }

                PublishRepositorySnapshotsLocked();
            }

            if (readyIndex is not null)
                MergeAvailableUpdatesFromIndex(indexUrl, readyIndex);

            NotifyRepositorySourcesChanged();
        }
        catch (OperationCanceledException)
        {
            lock (_reposLock)
            {
                var idx = FindRepoIndexLocked(indexUrl);
                if (idx >= 0 && _repoSources[idx].State == ContentPackRepoProbeState.Probing)
                {
                    _repoSources[idx] = _repoSources[idx] with
                    {
                        State = ContentPackRepoProbeState.Idle,
                    };
                    PublishRepositorySnapshotsLocked();
                }
            }
        }
    }

    private void MergeAvailableUpdatesFromIndex(string indexUrl, ContentPackRemoteIndex index)
    {
        var installedIds = _runtime.Lifecycle.ListInstalledPacks();
        if (installedIds.Count == 0)
            return;

        var current = Volatile.Read(ref _availableUpdates);
        var next = new Dictionary<string, ContentPackUpdateInfo>(current, StringComparer.OrdinalIgnoreCase);
        var changed = false;

        foreach (var entry in index.Packs)
        {
            if (!_runtime.Lifecycle.TryGetInstalledPackInfo(entry.PackId, out var installedVersion, out _, out _))
                continue;

            var tracked = GetTrackedSource(entry.PackId);
            if (tracked is not null && !string.Equals(tracked.ExpectedSourceId, index.SourceId, StringComparison.Ordinal))
                continue;

            if (!string.Equals(entry.Version, installedVersion, StringComparison.Ordinal))
            {
                next[entry.PackId] = new ContentPackUpdateInfo(
                    entry.PackId,
                    installedVersion,
                    entry.Version,
                    entry.ArchiveUrl,
                    entry.ArchiveSha256,
                    entry.PackManifestSha256,
                    index.SourceId,
                    indexUrl,
                    entry.MinHostVersion,
                    entry.UpdatedAt);
                changed = true;
            }
            else if (next.Remove(entry.PackId))
            {
                changed = true;
            }
        }

        if (changed)
            Volatile.Write(ref _availableUpdates, next.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
    }

    private void EnsureRepositoriesLoaded()
    {
        if (Volatile.Read(ref _reposLoaded))
            return;

        lock (_reposLock)
        {
            if (_reposLoaded)
                return;

            var loaded = LoadRepositoriesStoreLocked();
            _repoSources = loaded;
            PublishRepositorySnapshotsLocked();
            Volatile.Write(ref _reposLoaded, true);
        }
    }

    private List<ContentPackRepositorySourceSnapshot> LoadRepositoriesStoreLocked()
    {
        var list = new List<ContentPackRepositorySourceSnapshot>();
        var file = Path.Combine(_runtime.Lifecycle.PacksRoot, RepositoriesFileName);
        if (!File.Exists(file))
            return list;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                BackupCorruptRepositoriesFile(file);
                return list;
            }

            var sv = root.TryGetProperty("schemaVersion", out var svEl) && svEl.ValueKind == JsonValueKind.Number && svEl.TryGetInt32(out var parsedSv)
                ? parsedSv
                : 0;
            if (sv != RepositoriesSchemaVersion || !root.TryGetProperty("repositories", out var reposEl) || reposEl.ValueKind != JsonValueKind.Array)
            {
                BackupCorruptRepositoriesFile(file);
                return list;
            }

            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in reposEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;

                var url = ReadString(item, "url");
                if (string.IsNullOrWhiteSpace(url) || !TryParseAllowedInitialUri(url, out var uri, out _))
                    continue;

                var normalized = uri.AbsoluteUri;
                if (!seen.Add(normalized))
                    continue;

                var label = ReadString(item, "label");
                var customLabel = string.IsNullOrWhiteSpace(label) || RepositoryDisplayNameResolver.IsRawUrl(label)
                    ? string.Empty
                    : label.Trim();
                _repoCustomLabels[normalized] = customLabel;
                list.Add(new ContentPackRepositorySourceSnapshot(
                    normalized,
                    RepositoryDisplayNameResolver.Resolve(customLabel, manifestName: null, normalized),
                    ContentPackRepoProbeState.Idle,
                    Index: null,
                    Error: null));
            }
        }
        catch (JsonException)
        {
            BackupCorruptRepositoriesFile(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }

        return list;
    }

    private void SaveRepositoriesStoreLocked()
    {
        var packsRoot = _runtime.Lifecycle.PacksRoot;
        Directory.CreateDirectory(packsRoot);
        var array = new JsonArray(_repoSources.Select(s =>
        {
            _repoCustomLabels.TryGetValue(s.Url, out var customLabel);
            return (JsonNode)new JsonObject
            {
                ["url"] = s.Url,
                ["label"] = customLabel ?? string.Empty,
            };
        }).ToArray());

        var json = new JsonObject
        {
            ["schemaVersion"] = RepositoriesSchemaVersion,
            ["repositories"] = array,
        }.ToJsonString(IndentedJson) + "\n";

        var file = Path.Combine(packsRoot, RepositoriesFileName);
        var temp = Path.Combine(packsRoot, $".{RepositoriesFileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, json, Utf8NoBom);
            File.Move(temp, file, overwrite: true);
            _lastCorruptReposPathBackedUp = null;
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
    }

    private void BackupCorruptRepositoriesFile(string file)
    {
        if (string.Equals(_lastCorruptReposPathBackedUp, file, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var backup = $"{file}.corrupt-{Guid.NewGuid():N}.bak";
            File.Copy(file, backup, overwrite: false);
            _lastCorruptReposPathBackedUp = file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    private int FindRepoIndexLocked(string url)
    {
        for (var i = 0; i < _repoSources.Count; i++)
        {
            if (string.Equals(_repoSources[i].Url, url, StringComparison.OrdinalIgnoreCase))
                return i;
        }

        return -1;
    }

    private void PublishRepositorySnapshotsLocked()
        => Volatile.Write(ref _repoSourcesSnapshot, _repoSources.ToArray());

    private void NotifyRepositorySourcesChanged()
    {
        var handlers = RepositorySourcesChanged;
        if (handlers is null)
            return;

        if (_dispatcher is { } dispatcher && !dispatcher.IsFrameworkThread)
        {
            dispatcher.Post(() =>
            {
                if (!_disposed)
                    handlers.Invoke();
            });
            return;
        }

        handlers.Invoke();
    }
}
