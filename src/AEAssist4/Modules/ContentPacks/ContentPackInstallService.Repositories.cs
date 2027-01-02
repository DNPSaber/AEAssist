using AEAssist4.Framework.Diagnostics;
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
    private readonly Dictionary<string, (ContentPackRepositorySourceSnapshot Pending, Task<List<string>> Completion)> _repoProbes =
        new(StringComparer.OrdinalIgnoreCase);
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
            var sources = Volatile.Read(ref _repoSourcesSnapshot);
            return Trust?.Merge(sources) ?? sources;
        }
    }

    /// <inheritdoc />
    public event Action? RepositorySourcesChanged;

    /// <inheritdoc />
    public bool TryAddRepositorySource(string indexUrl, string? label, out string? error)
    {
        EnsureRepositoriesLoaded();
        if (Trust is not null && TrustRepositoryManifestAdapter.ResolveSourceUrl(indexUrl) is { } trustUrl)
        {
            if (!HasPackIndex(trustUrl) && !HasPackIndex(indexUrl.Trim()))
                return Trust.Service.AddSource(indexUrl, label, out error);

            error = "Repository URL is already configured.";
            return false;
        }

        if (!_transport.TryParseAllowedInitialUri(indexUrl, out var parsedUri, out error))
            return false;

        var normalizedUrl = parsedUri.AbsoluteUri;

        lock (_reposLock)
        {
            if (Trust?.Owns(normalizedUrl) == true ||
                _repoSources.Any(s => string.Equals(s.Url, normalizedUrl, StringComparison.OrdinalIgnoreCase)))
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
        if (Trust?.Owns(trimmed) == true && !HasPackIndex(trimmed))
            return Trust.Service.RemoveSource(trimmed);
        var removed = false;
        lock (_reposLock)
        {
            removed = _repoSources.RemoveAll(s => string.Equals(s.Url, trimmed, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removed)
            {
                _repoCustomLabels.Remove(trimmed);
                _repoProbes.Remove(trimmed);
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
        if (Trust?.Owns(trimmed) == true && !HasPackIndex(trimmed))
        {
            Trust.Service.ProbeSource(trimmed);
            return;
        }
        _ = StartPackProbe(trimmed);
    }

    private Task<List<string>>? StartPackProbe(string url)
    {
        Task<List<string>> task;
        lock (_reposLock)
        {
            var idx = FindRepoIndexLocked(url);
            if (idx < 0 || !RepositorySourceArbiter.SameIndex(_repoSources[idx].Url, url))
                return null;
            if (_repoProbes.TryGetValue(url, out var active))
                return active.Completion;

            var existing = _repoSources[idx];
            var pending = existing with
            {
                State = ContentPackRepoProbeState.Probing,
                Error = null,
            };
            _repoSources[idx] = pending;
            PublishRepositorySnapshotsLocked();
            task = _work.RunAsync(_ => ProbeRepositorySourceCoreAsync(pending).AsTask());
            _repoProbes[url] = (pending, task);
        }

        NotifyRepositorySourcesChanged();
        return task;
    }

    /// <inheritdoc />
    public void ProbeAllRepositorySources()
    {
        if (_disposed)
            return;

        EnsureRepositoriesLoaded();
        foreach (var source in RepositorySources)
            ProbeRepositorySource(source.Url);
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
        if (Trust?.Owns(trimmedUrl) == true && !HasPackIndex(trimmedUrl))
        {
            PublishJob(new(ContentPackInstallJobState.Running, "install_remote", packId, 0, null, false));
            using var linked = _work.Link(ct);
            try
            {
                var result = await _work.RunAsync(_ => Trust.InstallAsync(trimmedUrl, packId, linked.Token).AsTask()).ConfigureAwait(false);
                PublishJob(new(result.Succeeded ? ContentPackInstallJobState.Succeeded : ContentPackInstallJobState.Failed,
                    "install_remote", packId, result.Succeeded ? 1 : 0, result.Error ?? result.Version, !result.Succeeded));
                return result;
            }
            catch (OperationCanceledException)
            {
                return PublishFailure("install_remote", packId, "installation cancelled");
            }
        }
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

        if (!RepositorySourceArbiter.CanInstall(GetTrackedSource(entry.PackId), trimmedUrl, index.SourceId))
            return PublishFailure("install_remote", packId, DifferentRepository);

        return await InstallArchiveAsync(
            entry.ArchiveUrl,
            entry.ArchiveSha256,
            index.SourceId,
            entry.PackManifestSha256,
            trimmedUrl,
            entry.PackId,
            entry.Version,
            ct);
    }

    private async ContextFreeTask<List<string>> ProbeRepositorySourceCoreAsync(ContentPackRepositorySourceSnapshot pending)
    {
        var indexUrl = pending.Url;
        var errors = new List<string>();
        try
        {
            var fetch = await FetchIndexCoreAsync(indexUrl, pending.Etag, _work.Token);
            var checkedUtc = GetUtcNowIso();
            ContentPackRemoteIndex? readyIndex = null;
            ContentPackRepositorySourceSnapshot published;

            lock (_reposLock)
            {
                var idx = FindRepoIndexLocked(indexUrl);
                if (idx < 0 || !ReferenceEquals(_repoSources[idx], pending))
                    return [$"{indexUrl}: repository was removed during refresh"];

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

                published = _repoSources[idx];
                PublishRepositorySnapshotsLocked();
            }

            if (readyIndex is not null)
                MergeAvailableUpdatesFromIndex(indexUrl, readyIndex, published.Etag, errors, published);
            else
                errors.Add($"{indexUrl}: {published.Error}");
            return errors;
        }
        finally
        {
            lock (_reposLock)
            {
                if (_repoProbes.TryGetValue(indexUrl, out var active) && ReferenceEquals(active.Pending, pending))
                    _repoProbes.Remove(indexUrl);
                var idx = FindRepoIndexLocked(indexUrl);
                if (idx >= 0 && ReferenceEquals(_repoSources[idx], pending))
                {
                    _repoSources[idx] = pending with { State = ContentPackRepoProbeState.Idle };
                    PublishRepositorySnapshotsLocked();
                }
            }

            NotifyRepositorySourcesChanged();
        }
    }

    private void MergeAvailableUpdatesFromIndex(
        string indexUrl, ContentPackRemoteIndex index, string? etag, List<string> errors,
        ContentPackRepositorySourceSnapshot? published = null, ContentPackIndexFetchResult? previous = null)
    {
        var remote = index.Packs.ToDictionary(p => p.PackId, StringComparer.OrdinalIgnoreCase);
        var sources = ListTrackedSources().Where(t => t.IndexUrl is { } url && RepositorySourceArbiter.SameIndex(url, indexUrl)).ToArray();
        if (sources.Length == 0)
            return;

        // Merkle validation can read hundreds of files. Keep it outside the UI's source lock.
        var versions = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sources)
        {
            if (remote.ContainsKey(source.PackId) && RepositorySourceArbiter.MatchesSource(source, indexUrl, index.SourceId)
                && _runtime.Lifecycle.TryGetInstalledPackInfo(source.PackId, out var version, out _, out _))
                versions[source.PackId] = version;
        }

        var now = GetUtcNowIso();
        lock (_sourcesLock)
        {
            if (published is not null
                ? !Volatile.Read(ref _repoSourcesSnapshot).Any(row => ReferenceEquals(row, published))
                : !ReferenceEquals(_checkedIndexes.GetValueOrDefault(indexUrl), previous))
                return;

            if (!TryLoadSourcesStoreLocked(out var tracked))
                return;

            // Publish a delta for this source only. Other repositories can finish probing concurrently.
            var next = new Dictionary<string, ContentPackUpdateInfo>(_availableUpdates, StringComparer.OrdinalIgnoreCase);
            var valid = false;
            foreach (var source in sources)
            {
                if (!tracked.TryGetValue(source.PackId, out var current) || current != source)
                    continue;
                next.Remove(source.PackId);
                if (!RepositorySourceArbiter.MatchesSource(source, indexUrl, index.SourceId))
                {
                    errors.Add($"{source.PackId}: sourceId mismatch (expected '{source.ExpectedSourceId}', index reported '{index.SourceId}')");
                    continue;
                }

                valid = true;
                tracked[source.PackId] = source with { Etag = etag, LastCheckedUtc = now };

                if (!remote.TryGetValue(source.PackId, out var entry)
                    || !versions.TryGetValue(entry.PackId, out var version)
                    || string.Equals(entry.Version, version, StringComparison.Ordinal))
                    continue;

                next[entry.PackId] = new ContentPackUpdateInfo(
                    entry.PackId, version, entry.Version, entry.ArchiveUrl, entry.ArchiveSha256,
                    entry.PackManifestSha256, index.SourceId, indexUrl, entry.MinHostVersion, entry.UpdatedAt);
            }

            if (valid)
            {
                _checkedIndexes[indexUrl] = new(true, index, etag, false, null);
                SaveSourcesStoreLocked(tracked);
            }
            else
                _checkedIndexes.Remove(indexUrl);
            Volatile.Write(ref _availableUpdates, next.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));
        }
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
                if (string.IsNullOrWhiteSpace(url) || !_transport.TryParseAllowedInitialUri(url, out var uri, out _))
                    continue;

                var normalized = uri.AbsoluteUri;
                if (!seen.Add(normalized))
                    continue;

                var label = ReadString(item, "label");
                var customLabel = string.IsNullOrWhiteSpace(label)
                    || RepositoryDisplayNameResolver.IsRawUrl(label)
                    || IsLegacyDefaultRepoLabel(label, uri)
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
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            BackupCorruptRepositoriesFile(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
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
            BoundaryDiagnostics.Record(ex);
        }
    }

    private bool HasPackIndex(string url) =>
        Volatile.Read(ref _repoSourcesSnapshot).Any(s => string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase));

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

    private static bool IsLegacyDefaultRepoLabel(string label, Uri uri) =>
        string.Equals(label.Trim(), BuildDefaultRepoLabel(uri), StringComparison.OrdinalIgnoreCase);

    private static string BuildDefaultRepoLabel(Uri uri)
    {
        var seg = Path.GetFileName(uri.AbsolutePath.TrimEnd('/'));
        return string.IsNullOrWhiteSpace(seg) ? uri.Host : $"{uri.Host}/{seg}";
    }
}
