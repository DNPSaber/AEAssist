using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using AEAssist4.Framework.Async;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;

using System.Diagnostics.CodeAnalysis;
namespace AEAssist4.Framework.OnlineData;

// 单份在线 JSON 的后台下载和原子缓存。发布后载荷必须保持不可变，帧线程只读快照。
// 后台缓存与状态面板需要墙上 UTC 时间戳，因此一并豁免 AEAS0008。
[SuppressMessage("AEAssist4", "AEAS0010",
    Justification = "Background refresh loop fetches and validates JSON; consumers read the last valid snapshot.")]
[SuppressMessage("AEAssist4", "AEAS0008",
    Justification = "Background online cache records wall-clock UTC timestamps for cache metadata and UI status display.")]
internal sealed class OnlineJsonResource<T>(Uri source, string cachePath, Func<T, bool> isValid, int cacheFormatVersion = 1)
    : IAsyncDisposable where T : class
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(6);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMinutes(15);
    private readonly AtomicJsonStore<OnlineResourceCache<T>> _cache = new(cachePath, cacheFormatVersion, new(null, null));
    private readonly SemaphoreSlim _refreshGate = new(1, 1);
    private OnlineResourceSnapshot<T> _snapshot = new();
    private volatile EntityTagHeaderValue? _etag;
    private CancellationTokenSource? _delayCts;
    private int _wakePending;
    private long _revision;

    public OnlineResourceSnapshot<T> Snapshot => Volatile.Read(ref _snapshot);
    public T? Current => Snapshot.Data;

    internal void Wake()
    {
        Volatile.Write(ref _wakePending, 1);
        try
        {
            Interlocked.Exchange(ref _delayCts, null)?.Cancel();
        }
        catch (ObjectDisposedException)
        {
        }
    }

    internal async ContextFreeTask RestoreAsync(CancellationToken cancellationToken)
    {
        var cached = await _cache.LoadAsync(cancellationToken);
        Interlocked.Exchange(ref _revision, cached.Revision);
        if (cached.Payload?.Data is not { } data || !isValid(data))
            return;

        // 缓存载荷仍可使用，损坏的标签不能用于条件请求。
        _etag = EntityTagHeaderValue.TryParse(cached.Payload.ETag, out var tag) ? tag : null;
        Publish(new(data, cached.Payload.DownloadedAtUtc));
    }

    internal async ContextFreeTask<bool> RefreshAsync(HttpClient client, CancellationToken cancellationToken)
    {
        await _refreshGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        var previous = Snapshot;
        try
        {
            previous = Snapshot;
            Publish(previous with { IsRefreshing = true });
            using var request = new HttpRequestMessage(HttpMethod.Get, source);
            var etag = _etag;
            if (etag is not null)
                request.Headers.IfNoneMatch.Add(etag);
            using var response = await client.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (response.StatusCode == HttpStatusCode.NotModified && previous.Data is not null)
            {
                Publish(previous with { CheckedAtUtc = TimeProvider.System.GetUtcNow(), Failure = null });
                return false;
            }

            response.EnsureSuccessStatusCode();
            var body = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            var data = JsonSerializer.Deserialize<T>(body);
            if (data is null || !isValid(data))
                throw new InvalidDataException("The online resource did not pass validation.");

            cancellationToken.ThrowIfCancellationRequested();
            // 墙上时钟仅用于状态显示与缓存记录；刷新计划仍用 Task.Delay。
            var now = TimeProvider.System.GetUtcNow();
            var nextEtag = response.Headers.ETag;
            _etag = nextEtag;
            Publish(new(data, now, now));
            await _cache.SaveAsync(new(data, nextEtag?.ToString(), now), Interlocked.Increment(ref _revision), cancellationToken);
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested && IsRefreshFailure(exception))
        {
            Publish(previous with { CheckedAtUtc = TimeProvider.System.GetUtcNow(), Failure = exception.Message });
            throw;
        }
        finally
        {
            if (Snapshot.IsRefreshing)
                Publish(previous);
            _refreshGate.Release();
        }
    }

    internal async ContextFreeTask RunAsync(HttpClient client, CancellationToken cancellationToken)
    {
        try
        {
            await RestoreAsync(cancellationToken);
            var failed = false;
            while (!cancellationToken.IsCancellationRequested)
            {
                Interlocked.Exchange(ref _wakePending, 0);
                try
                {
                    var updated = await RefreshAsync(client, cancellationToken);
                    if (updated || failed)
                        CoreLogger.Info($"Online data refreshed: {source.AbsolutePath}");
                    failed = false;
                }
                catch (Exception exception) when (IsRefreshFailure(exception))
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    if (!failed)
                        CoreLogger.Warning($"Online data refresh failed: {source.AbsolutePath} ({exception.Message})");
                    failed = true;
                }

                using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                Volatile.Write(ref _delayCts, linked);
                if (Interlocked.Exchange(ref _wakePending, 0) != 0)
                {
                    Interlocked.CompareExchange(ref _delayCts, null, linked);
                    continue;
                }
                try
                {
                    await Task.Delay(failed ? RetryInterval : RefreshInterval, linked.Token).ConfigureAwait(false);
                }
                catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                {
                    // 手动触发立即刷新时提前唤醒等待循环。
                }
                finally
                {
                    Interlocked.CompareExchange(ref _delayCts, null, linked);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _cache.DisposeAsync().ConfigureAwait(false);
        _refreshGate.Dispose();
    }

    private void Publish(OnlineResourceSnapshot<T> snapshot) => Volatile.Write(ref _snapshot, snapshot);

    private static bool IsRefreshFailure(Exception exception) =>
        exception is HttpRequestException or IOException or InvalidDataException or JsonException or OperationCanceledException;
}
