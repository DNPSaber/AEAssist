using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.Config;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.Framework.OnlineData;

// 后台拉取并缓存 AEAssist GitHub 仓库贡献者名单与头像；框架线程只读不可变快照。
[Service]
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Background HTTP fetch and avatar disk cache run off the framework thread; UI reads immutable snapshots.")]
[SuppressMessage("AEAssist4", "AEAS0008",
    Justification = "Records wall-clock UTC timestamps for contributor cache freshness checks.")]
internal sealed class GitHubContributorsService : IDisposable
{
    internal const int MaxContributors = 30;
    internal const int MaxAvatarBytes = 512 * 1024;
    internal static readonly TimeSpan CacheTtl = TimeSpan.FromHours(6);
    internal static readonly Uri ContributorsGraphDataUri = new("https://github.com/AEAssistDev/AEAssist/graphs/contributors-data");
    internal static readonly Uri ContributorsApiUri = new("https://api.github.com/repos/AEAssistDev/AEAssist/contributors?per_page=30");

    private const string CacheFileName = "GitHubContributors.json";
    private const string AvatarsFolderName = "Avatars";
    private const string UserAgentProduct = "AEAssist4";

    private readonly string _avatarsDirectory;
    private readonly AtomicJsonStore<CachedContributorsDocument> _cacheStore;
    private readonly HttpClient _httpClient;
    private readonly bool _ownsHttpClient;
    private readonly CancellationTokenSource _shutdown = new();

    private GitHubContributorsSnapshot _snapshot = GitHubContributorsSnapshot.Empty;
    private EntityTagHeaderValue? _graphETag;
    private EntityTagHeaderValue? _apiETag;
    private long _cacheRevision;
    private int _initialized;
    private int _fetchInFlight;
    private int _disposed;
    private Task? _backgroundTask;

    /// <summary>由宿主在真实插件入口启用在线拉取；离线模拟器保持为 false。</summary>
    internal bool OnlineFetchEnabled { get; set; }

    /// <summary>当前最新的不可变贡献者快照。</summary>
    public GitHubContributorsSnapshot Snapshot => Volatile.Read(ref _snapshot);

    public GitHubContributorsService(IDalamudPluginInterface pluginInterface)
        : this(pluginInterface, configuration: null, pathLayout: null)
    {
    }

    [ActivatorUtilitiesConstructor]
    public GitHubContributorsService(
        IDalamudPluginInterface pluginInterface,
        Configuration? configuration,
        RuntimePathLayout? pathLayout)
        : this(
            OnlineDataCenter.ResolveOnlineDataDirectory(pluginInterface, configuration, pathLayout),
            new HttpClient
            {
                Timeout = TimeSpan.FromSeconds(10),
                MaxResponseContentBufferSize = 2 * 1024 * 1024,
            },
            ownsHttpClient: true)
    {
    }

    internal GitHubContributorsService(string cacheDirectory, HttpClient httpClient, bool ownsHttpClient = false)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(cacheDirectory);
        _avatarsDirectory = Path.Combine(cacheDirectory, AvatarsFolderName);
        _cacheStore = new AtomicJsonStore<CachedContributorsDocument>(
            Path.Combine(cacheDirectory, CacheFileName),
            currentFormatVersion: 1,
            defaults: new([], null, null));
        _httpClient = httpClient;
        _ownsHttpClient = ownsHttpClient;
    }

    /// <summary>首次进入关于页时按需触发一次缓存恢复，并在缓存缺失或过期时发起后台刷新。</summary>
    internal void EnsureLoaded()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        if (Interlocked.CompareExchange(ref _initialized, 1, 0) != 0)
            return;

        if (Interlocked.CompareExchange(ref _fetchInFlight, 1, 0) != 0)
            return;

        if (Volatile.Read(ref _disposed) != 0)
        {
            Interlocked.Exchange(ref _fetchInFlight, 0);
            return;
        }

        CancellationToken token;
        try
        {
            token = _shutdown.Token;
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref _fetchInFlight, 0);
            return;
        }

        TrackBackgroundTask(Task.Run(() => InitializeAndRefreshAsync(token), token));
        if (Volatile.Read(ref _disposed) != 0)
            Interlocked.Exchange(ref _backgroundTask, null);
    }

    /// <summary>手动触发一次立即刷新；若已有刷新在进行中则直接忽略。</summary>
    internal void RefreshNow()
    {
        if (Volatile.Read(ref _disposed) != 0)
            return;

        Volatile.Write(ref _initialized, 1);
        if (Interlocked.CompareExchange(ref _fetchInFlight, 1, 0) != 0)
            return;

        if (Volatile.Read(ref _disposed) != 0)
        {
            Interlocked.Exchange(ref _fetchInFlight, 0);
            return;
        }

        CancellationToken token;
        try
        {
            token = _shutdown.Token;
        }
        catch (ObjectDisposedException)
        {
            Interlocked.Exchange(ref _fetchInFlight, 0);
            return;
        }

        TrackBackgroundTask(Task.Run(async () =>
        {
            try
            {
                await RestoreFromCacheAsync(token);
                if (OnlineFetchEnabled)
                    await FetchAndCacheAsync(token);
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested)
            {
            }
            catch (Exception ex)
            {
                CoreLogger.Warning($"Manual contributors refresh failed: {ex.Message}");
            }
            finally
            {
                Interlocked.Exchange(ref _fetchInFlight, 0);
            }
        }, token));
        if (Volatile.Read(ref _disposed) != 0)
            Interlocked.Exchange(ref _backgroundTask, null);
    }

    /// <summary>供离线模拟器/测试注入确定性快照，避免发起真实网络请求。</summary>
    internal void SeedSnapshot(GitHubContributorsSnapshot snapshot)
    {
        Volatile.Write(ref _initialized, 1);
        Publish(snapshot);
    }

    internal async ContextFreeTask RestoreFromCacheAsync(CancellationToken cancellationToken)
    {
        var loaded = await _cacheStore.LoadAsync(cancellationToken);
        Volatile.Write(ref _cacheRevision, loaded.Revision);
        var doc = loaded.Payload;
        if (doc.Items is not { Count: > 0 })
            return;

        // 仅恢复按端点隔离的 ETag；旧版单一 ETag 无法区分来源端点，迁移时丢弃。
        Volatile.Write(ref _graphETag, EntityTagHeaderValue.TryParse(doc.GraphETag, out var parsedGraphTag) ? parsedGraphTag : null);
        Volatile.Write(ref _apiETag, EntityTagHeaderValue.TryParse(doc.ApiETag, out var parsedApiTag) ? parsedApiTag : null);
        var restored = AttachCachedAvatars(doc.Items);
        var current = Snapshot;
        if (current.Contributors.IsDefaultOrEmpty)
            Publish(new GitHubContributorsSnapshot(restored, current.IsLoading, doc.UpdatedAtUtc, current.Failure));
    }

    internal async ContextFreeTask<bool> FetchAndCacheAsync(CancellationToken cancellationToken)
    {
        var previous = Snapshot;
        Publish(previous with { IsLoading = true, Failure = null });

        try
        {
            var graphOutcome = await TryFetchSourceAsync(
                ContributorsGraphDataUri,
                acceptHeader: "application/json",
                includeXmlHttpHeader: true,
                retryOnAccepted: true,
                Volatile.Read(ref _graphETag),
                ParseGraphContributors,
                previous,
                cancellationToken);

            var usedApiEndpoint = graphOutcome.Kind == FetchOutcomeKind.Failed;
            var outcome = usedApiEndpoint
                ? await TryFetchSourceAsync(
                    ContributorsApiUri,
                    acceptHeader: "application/vnd.github+json",
                    includeXmlHttpHeader: false,
                    retryOnAccepted: false,
                    Volatile.Read(ref _apiETag),
                    ParseContributors,
                    previous,
                    cancellationToken)
                : graphOutcome;

            var now = TimeProvider.System.GetUtcNow();

            if (outcome.Kind == FetchOutcomeKind.NotModified)
            {
                var updated = previous with { IsLoading = false, UpdatedAtUtc = now, Failure = null };
                Publish(updated);
                await PersistCacheAsync(
                    previous.Contributors,
                    Volatile.Read(ref _graphETag)?.ToString(),
                    Volatile.Read(ref _apiETag)?.ToString(),
                    now,
                    cancellationToken);
                await DownloadMissingAvatarsAsync(previous.Contributors, cancellationToken);
                return false;
            }

            if (outcome.Kind == FetchOutcomeKind.Failed)
            {
                var failureMessage = graphOutcome.Error == outcome.Error
                    ? outcome.Error ?? "Unknown error"
                    : $"graph: {graphOutcome.Error}; api: {outcome.Error}";
                CoreLogger.Warning($"Failed to fetch GitHub contributors ({failureMessage}).");
                Publish(previous with { IsLoading = false, Failure = outcome.Error });
                return false;
            }

            var withAvatars = AttachCachedAvatars(outcome.Contributors);
            if (usedApiEndpoint)
            {
                var nextApiEtag = outcome.ETag ?? Volatile.Read(ref _apiETag);
                Volatile.Write(ref _apiETag, nextApiEtag);
            }
            else
            {
                var nextGraphEtag = outcome.ETag ?? Volatile.Read(ref _graphETag);
                Volatile.Write(ref _graphETag, nextGraphEtag);
            }
            Publish(new GitHubContributorsSnapshot(withAvatars, IsLoading: false, UpdatedAtUtc: now, Failure: null));
            await PersistCacheAsync(
                withAvatars,
                Volatile.Read(ref _graphETag)?.ToString(),
                Volatile.Read(ref _apiETag)?.ToString(),
                now,
                cancellationToken);
            await DownloadMissingAvatarsAsync(withAvatars, cancellationToken);
            return true;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            Publish(previous with { IsLoading = false });
            throw;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to fetch GitHub contributors: {ex.Message}");
            Publish(previous with { IsLoading = false, Failure = ex.Message });
            return false;
        }
    }

    private async ContextFreeTask<SourceFetchOutcome> TryFetchSourceAsync(
        Uri endpoint,
        string acceptHeader,
        bool includeXmlHttpHeader,
        bool retryOnAccepted,
        EntityTagHeaderValue? etag,
        Func<byte[], ImmutableArray<GitHubContributor>> parser,
        GitHubContributorsSnapshot previous,
        CancellationToken cancellationToken)
    {
        try
        {
            for (var attempt = 0; attempt < (retryOnAccepted ? 2 : 1); attempt++)
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
                request.Headers.UserAgent.ParseAdd(UserAgentProduct);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue(acceptHeader));
                if (includeXmlHttpHeader)
                    request.Headers.Add("X-Requested-With", "XMLHttpRequest");
                if (etag is not null && !previous.Contributors.IsDefaultOrEmpty)
                    request.Headers.IfNoneMatch.Add(etag);

                using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);

                if (retryOnAccepted && response.StatusCode == HttpStatusCode.Accepted && attempt == 0)
                {
                    await Task.Delay(1200, cancellationToken).ConfigureAwait(false);
                    continue;
                }

                if (response.StatusCode == HttpStatusCode.NotModified && !previous.Contributors.IsDefaultOrEmpty)
                    return SourceFetchOutcome.NotModified();

                if (!response.IsSuccessStatusCode)
                    return SourceFetchOutcome.Failed($"HTTP {(int)response.StatusCode}");

                var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
                var parsed = parser(body);
                if (parsed.IsDefaultOrEmpty)
                    return SourceFetchOutcome.Failed("Empty contributors payload");

                return SourceFetchOutcome.Success(parsed, response.Headers.ETag);
            }

            return SourceFetchOutcome.Failed("HTTP 202");
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return SourceFetchOutcome.Failed(ex.Message);
        }
    }

    internal static ImmutableArray<GitHubContributor> ParseGraphContributors(byte[] utf8Json)
    {
        List<GitHubGraphContributorDto>? rawItems;
        try
        {
            rawItems = JsonSerializer.Deserialize<List<GitHubGraphContributorDto>>(utf8Json);
        }
        catch (JsonException)
        {
            return [];
        }

        if (rawItems is null || rawItems.Count == 0)
            return [];

        var valid = new List<GitHubContributor>(Math.Min(rawItems.Count, MaxContributors));
        foreach (var item in rawItems)
        {
            if (item is null || item.Author is not { } author || author.Id <= 0 || item.Total <= 0 || string.IsNullOrWhiteSpace(author.Login))
                continue;

            var login = author.Login.Trim();
            if (login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase))
                continue;

            var htmlUrl = BuildGitHubProfileUrl(login, author.Path);
            if (!IsAllowedHttpsHost(htmlUrl, "github.com")
                || !IsAllowedHttpsHost(author.Avatar, "avatars.githubusercontent.com"))
            {
                continue;
            }

            valid.Add(new GitHubContributor(
                author.Id,
                login,
                item.Total,
                author.Avatar.Trim(),
                htmlUrl));
        }

        return SortAndCap(valid);
    }

    internal static ImmutableArray<GitHubContributor> ParseContributors(byte[] utf8Json)
    {
        List<GitHubContributorApiDto>? rawItems;
        try
        {
            rawItems = JsonSerializer.Deserialize<List<GitHubContributorApiDto>>(utf8Json);
        }
        catch (JsonException)
        {
            return [];
        }

        if (rawItems is null || rawItems.Count == 0)
            return [];

        var valid = new List<GitHubContributor>(Math.Min(rawItems.Count, MaxContributors));
        foreach (var item in rawItems)
        {
            if (item is null || item.Id <= 0 || item.Contributions <= 0 || string.IsNullOrWhiteSpace(item.Login))
                continue;
            if (!string.Equals(item.Type, "User", StringComparison.OrdinalIgnoreCase)
                || item.Login.EndsWith("[bot]", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (!IsAllowedHttpsHost(item.HtmlUrl, "github.com")
                || !IsAllowedHttpsHost(item.AvatarUrl, "avatars.githubusercontent.com"))
            {
                continue;
            }

            valid.Add(new GitHubContributor(
                item.Id,
                item.Login.Trim(),
                item.Contributions,
                item.AvatarUrl.Trim(),
                item.HtmlUrl.Trim()));
        }

        return SortAndCap(valid);
    }

    private static ImmutableArray<GitHubContributor> SortAndCap(List<GitHubContributor> valid)
    {
        valid.Sort(static (a, b) =>
        {
            var cmp = b.Contributions.CompareTo(a.Contributions);
            return cmp != 0 ? cmp : string.Compare(a.Login, b.Login, StringComparison.OrdinalIgnoreCase);
        });

        if (valid.Count > MaxContributors)
            valid.RemoveRange(MaxContributors, valid.Count - MaxContributors);

        return [.. valid];
    }

    private static string BuildGitHubProfileUrl(string login, string? path)
    {
        if (!string.IsNullOrWhiteSpace(path))
        {
            var trimmed = path.Trim();
            if (trimmed.StartsWith('/')
                && !trimmed.Contains("..", StringComparison.Ordinal)
                && !trimmed.Contains('?', StringComparison.Ordinal)
                && !trimmed.Contains('#', StringComparison.Ordinal)
                && !trimmed.Any(char.IsWhiteSpace))
            {
                return $"https://github.com{trimmed}";
            }
        }

        return $"https://github.com/{Uri.EscapeDataString(login)}";
    }

    internal static Uri BuildAvatarDownloadUri(string avatarUrl)
    {
        var baseUri = new Uri(avatarUrl, UriKind.Absolute);
        var query = baseUri.Query;
        if (string.IsNullOrEmpty(query))
            return new Uri($"{avatarUrl}?s=128");

        var trimmed = query.TrimStart('?');
        var parts = trimmed.Split('&', StringSplitOptions.RemoveEmptyEntries);
        var filtered = new List<string>(parts.Length + 1);
        for (var i = 0; i < parts.Length; i++)
        {
            if (!parts[i].StartsWith("s=", StringComparison.OrdinalIgnoreCase))
                filtered.Add(parts[i]);
        }
        filtered.Add("s=128");

        var builder = new UriBuilder(baseUri)
        {
            Query = string.Join("&", filtered),
        };
        return builder.Uri;
    }

    internal static string? DetectAvatarExtension(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length >= 4 && bytes[0] == 0x89 && bytes[1] == 0x50 && bytes[2] == 0x4E && bytes[3] == 0x47)
            return ".png";
        if (bytes.Length >= 3 && bytes[0] == 0xFF && bytes[1] == 0xD8 && bytes[2] == 0xFF)
            return ".jpg";
        return null;
    }

    private async ContextFreeTask InitializeAndRefreshAsync(CancellationToken cancellationToken)
    {
        try
        {
            await RestoreFromCacheAsync(cancellationToken);
            var current = Snapshot;
            var cacheExpired = current.Contributors.IsDefaultOrEmpty
                || current.UpdatedAtUtc is not { } updatedAt
                || TimeProvider.System.GetUtcNow() - updatedAt > CacheTtl;

            if (OnlineFetchEnabled && cacheExpired)
            {
                await FetchAndCacheAsync(cancellationToken);
            }
            else if (OnlineFetchEnabled && !current.Contributors.IsDefaultOrEmpty)
            {
                await DownloadMissingAvatarsAsync(current.Contributors, cancellationToken);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Contributors initialization failed: {ex.Message}");
        }
        finally
        {
            Interlocked.Exchange(ref _fetchInFlight, 0);
        }
    }

    private async ContextFreeTask DownloadMissingAvatarsAsync(ImmutableArray<GitHubContributor> contributors, CancellationToken cancellationToken)
    {
        if (contributors.IsDefaultOrEmpty)
            return;

        Directory.CreateDirectory(_avatarsDirectory);
        var currentList = contributors;

        for (var i = 0; i < currentList.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var contributor = currentList[i];
            if (!string.IsNullOrEmpty(contributor.AvatarFilePath) && File.Exists(contributor.AvatarFilePath))
                continue;

            var existingPath = FindCachedAvatarPath(contributor.Id);
            if (existingPath is not null)
            {
                currentList = UpdateAvatarPath(contributor.Id, existingPath);
                continue;
            }

            try
            {
                var avatarUri = BuildAvatarDownloadUri(contributor.AvatarUrl);
                using var request = new HttpRequestMessage(HttpMethod.Get, avatarUri);
                request.Headers.UserAgent.ParseAdd(UserAgentProduct);
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/png"));
                request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("image/jpeg"));

                using var response = await _httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                    continue;

                if (response.Content.Headers.ContentLength is > MaxAvatarBytes)
                    continue;

                var bytes = await ReadBoundedBytesAsync(response.Content, MaxAvatarBytes, cancellationToken).ConfigureAwait(false);
                if (bytes is null || bytes.Length == 0)
                    continue;

                var extension = DetectAvatarExtension(bytes);
                if (extension is null)
                    continue;

                var targetPath = Path.Combine(_avatarsDirectory, $"{contributor.Id}{extension}");
                var tempPath = Path.Combine(_avatarsDirectory, $"{contributor.Id}.{Guid.NewGuid():N}.tmp");
                try
                {
                    await File.WriteAllBytesAsync(tempPath, bytes, cancellationToken).ConfigureAwait(false);
                    File.Move(tempPath, targetPath, overwrite: true);
                }
                finally
                {
                    if (File.Exists(tempPath))
                    {
                        try { File.Delete(tempPath); }
                        catch (IOException) { }
                    }
                }

                // 仅在头像文件原子落盘后再写进快照，避免渲染层看到尚未写完的路径。
                currentList = UpdateAvatarPath(contributor.Id, targetPath);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                CoreLogger.Debug($"Failed to download avatar for '{contributor.Login}': {ex.Message}");
            }
        }
    }

    private ImmutableArray<GitHubContributor> UpdateAvatarPath(long contributorId, string avatarPath)
    {
        while (true)
        {
            var current = Snapshot;
            if (current.Contributors.IsDefaultOrEmpty)
                return current.Contributors;

            var builder = current.Contributors.ToBuilder();
            var changed = false;
            for (var i = 0; i < builder.Count; i++)
            {
                if (builder[i].Id == contributorId && !string.Equals(builder[i].AvatarFilePath, avatarPath, StringComparison.Ordinal))
                {
                    builder[i] = builder[i] with { AvatarFilePath = avatarPath };
                    changed = true;
                }
            }

            if (!changed)
                return current.Contributors;

            var updated = builder.DrainToImmutable();
            var next = current with { Contributors = updated };
            if (ReferenceEquals(Interlocked.CompareExchange(ref _snapshot, next, current), current))
                return updated;
        }
    }

    private static async Task<byte[]?> ReadBoundedBytesAsync(HttpContent content, int maxBytes, CancellationToken cancellationToken)
    {
        var stream = await content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        await using var _streamScope = stream.ConfigureAwait(false);
        using var ms = new MemoryStream(Math.Min(maxBytes, 32 * 1024));
        var buffer = new byte[16 * 1024];
        var total = 0;
        while (true)
        {
            var read = await stream.ReadAsync(buffer, cancellationToken).ConfigureAwait(false);
            if (read <= 0)
                return ms.ToArray();

            total += read;
            if (total > maxBytes)
                return null;

            ms.Write(buffer, 0, read);
        }
    }

    private async ContextFreeTask PersistCacheAsync(
        ImmutableArray<GitHubContributor> contributors,
        string? graphETag,
        string? apiETag,
        DateTimeOffset updatedAtUtc,
        CancellationToken cancellationToken)
    {
        var records = new List<CachedContributorRecord>(contributors.Length);
        for (var i = 0; i < contributors.Length; i++)
        {
            var c = contributors[i];
            records.Add(new CachedContributorRecord(c.Id, c.Login, c.Contributions, c.AvatarUrl, c.HtmlUrl));
        }

        await _cacheStore.SaveAsync(
            new CachedContributorsDocument(records, null, updatedAtUtc, graphETag, apiETag),
            Interlocked.Increment(ref _cacheRevision),
            cancellationToken);
    }

    private ImmutableArray<GitHubContributor> AttachCachedAvatars(List<CachedContributorRecord> items)
    {
        var builder = ImmutableArray.CreateBuilder<GitHubContributor>(items.Count);
        for (var i = 0; i < items.Count; i++)
        {
            var item = items[i];
            if (item is null || item.Id <= 0 || item.Contributions <= 0 || string.IsNullOrWhiteSpace(item.Login))
                continue;
            if (!IsAllowedHttpsHost(item.HtmlUrl, "github.com")
                || !IsAllowedHttpsHost(item.AvatarUrl, "avatars.githubusercontent.com"))
            {
                continue;
            }

            builder.Add(new GitHubContributor(
                item.Id,
                item.Login,
                item.Contributions,
                item.AvatarUrl,
                item.HtmlUrl,
                FindCachedAvatarPath(item.Id)));
        }

        return builder.DrainToImmutable();
    }

    private ImmutableArray<GitHubContributor> AttachCachedAvatars(ImmutableArray<GitHubContributor> items)
    {
        var builder = ImmutableArray.CreateBuilder<GitHubContributor>(items.Length);
        for (var i = 0; i < items.Length; i++)
        {
            var item = items[i];
            var path = !string.IsNullOrEmpty(item.AvatarFilePath) && File.Exists(item.AvatarFilePath)
                ? item.AvatarFilePath
                : FindCachedAvatarPath(item.Id);
            builder.Add(item with { AvatarFilePath = path });
        }

        return builder.MoveToImmutable();
    }

    private string? FindCachedAvatarPath(long contributorId)
    {
        var png = Path.Combine(_avatarsDirectory, $"{contributorId}.png");
        if (File.Exists(png))
            return png;
        var jpg = Path.Combine(_avatarsDirectory, $"{contributorId}.jpg");
        return File.Exists(jpg) ? jpg : null;
    }

    private static bool IsAllowedHttpsHost([NotNullWhen(true)] string? rawUrl, string requiredHost)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out var uri))
            return false;

        return string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)
            && string.Equals(uri.Host, requiredHost, StringComparison.OrdinalIgnoreCase);
    }

    private void TrackBackgroundTask(Task task)
    {
        while (true)
        {
            var existing = Volatile.Read(ref _backgroundTask);
            var next = existing is null || existing.IsCompleted ? task : Task.WhenAll(existing, task);
            if (Interlocked.CompareExchange(ref _backgroundTask, next, existing) == existing)
                return;
        }
    }

    private void Publish(GitHubContributorsSnapshot snapshot) => Volatile.Write(ref _snapshot, snapshot);

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
            return;

        _shutdown.Cancel();
        var stopped = true;
        try
        {
            if (Interlocked.Exchange(ref _backgroundTask, null) is { } task && !task.Wait(TimeSpan.FromMilliseconds(1500)))
            {
                stopped = false;
                _ = task.ContinueWith(
                    completed =>
                    {
                        if (completed.IsFaulted)
                            CoreLogger.Warning($"Contributors background worker failed during deferred disposal: {completed.Exception?.GetBaseException().Message}");
                        DisposeResources();
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Contributors background worker stopped with error: {ex.Message}");
        }

        if (stopped)
            DisposeResources();
    }

    private void DisposeResources()
    {
        try
        {
            _cacheStore.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(1));
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Contributors cache store disposal failed: {ex.Message}");
        }
        finally
        {
            try { _shutdown.Dispose(); }
            catch (ObjectDisposedException) { }
            if (_ownsHttpClient)
            {
                try { _httpClient.Dispose(); }
                catch (ObjectDisposedException) { }
            }
        }
    }

    private enum FetchOutcomeKind : byte
    {
        Success,
        NotModified,
        Failed,
    }

    private readonly record struct SourceFetchOutcome(
        FetchOutcomeKind Kind,
        ImmutableArray<GitHubContributor> Contributors,
        EntityTagHeaderValue? ETag,
        string? Error)
    {
        public static SourceFetchOutcome Success(ImmutableArray<GitHubContributor> contributors, EntityTagHeaderValue? etag)
            => new(FetchOutcomeKind.Success, contributors, etag, null);

        public static SourceFetchOutcome NotModified()
            => new(FetchOutcomeKind.NotModified, [], null, null);

        public static SourceFetchOutcome Failed(string error)
            => new(FetchOutcomeKind.Failed, [], null, error);
    }

    private sealed class GitHubGraphContributorDto
    {
        [JsonPropertyName("total")]
        public int Total { get; set; }

        [JsonPropertyName("author")]
        public GitHubGraphAuthorDto? Author { get; set; }
    }

    private sealed class GitHubGraphAuthorDto
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("avatar")]
        public string? Avatar { get; set; }

        [JsonPropertyName("path")]
        public string? Path { get; set; }
    }

    private sealed class GitHubContributorApiDto
    {
        [JsonPropertyName("id")]
        public long Id { get; set; }

        [JsonPropertyName("login")]
        public string? Login { get; set; }

        [JsonPropertyName("contributions")]
        public int Contributions { get; set; }

        [JsonPropertyName("avatar_url")]
        public string? AvatarUrl { get; set; }

        [JsonPropertyName("html_url")]
        public string? HtmlUrl { get; set; }

        [JsonPropertyName("type")]
        public string? Type { get; set; }
    }

    internal sealed record CachedContributorRecord(
        long Id,
        string Login,
        int Contributions,
        string AvatarUrl,
        string HtmlUrl);

    internal sealed record CachedContributorsDocument(
        List<CachedContributorRecord> Items,
        string? ETag,
        DateTimeOffset? UpdatedAtUtc,
        string? GraphETag = null,
        string? ApiETag = null);
}
