using System;
using System.Buffers;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace AEAssist4.Loader.Updater;

// 清单拉取结果。
internal sealed class ManifestFetchResult
{
    public required HttpStatusCode StatusCode { get; init; }

    public bool NotModified { get; init; }

    public byte[]? Body { get; init; }

    public string? ETag { get; init; }
}

// 更新器的 HTTP 接缝：清单读取限流且支持取消，文件下载按读取不活跃超时并边写边上报增量字节与校验 SHA-256。
// 只被 RuntimeUpdateService / UpdateInstaller 在后台任务里调用。
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Content update runs before Core starts and must use async HTTP on a background task.")]
internal sealed class HttpContentClient : IDisposable
{
    private const int DownloadBufferSize = 128 * 1024;
    private const long ProgressReportStepBytes = 64 * 1024;

    private static readonly TimeSpan ManifestRequestTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ReadInactivityTimeout = TimeSpan.FromSeconds(30);

    private readonly HttpClient _http;

    public HttpContentClient(string userAgent)
        : this(userAgent, null)
    {
    }

    internal HttpContentClient(string userAgent, HttpMessageHandler? handler)
    {
        _http = new HttpClient(handler ?? CreateDefaultHandler(), disposeHandler: true)
        {
            Timeout = Timeout.InfiniteTimeSpan,
        };
        try
        {
            _http.DefaultRequestHeaders.Add("User-Agent", userAgent);
        }
        catch
        {
            _http.Dispose();
            throw;
        }
    }

    private static SocketsHttpHandler CreateDefaultHandler() => new()
    {
        AutomaticDecompression = DecompressionMethods.All,
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
        ConnectTimeout = TimeSpan.FromSeconds(15),
    };

    public async Task<ManifestFetchResult> GetManifestAsync(Uri uri, string? etag, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        request.Headers.Accept.ParseAdd("application/json");
        if (!string.IsNullOrWhiteSpace(etag))
            request.Headers.TryAddWithoutValidation("If-None-Match", etag);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(ManifestRequestTimeout);

        try
        {
            using var response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token)
                .ConfigureAwait(false);

            if (response.StatusCode == HttpStatusCode.NotModified)
            {
                return new ManifestFetchResult
                {
                    StatusCode = response.StatusCode,
                    NotModified = true,
                    ETag = etag,
                };
            }

            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadErrorDetailAsync(response, timeout.Token).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                throw new UpdateHttpException(
                    (int)response.StatusCode,
                    $"Manifest request failed with HTTP {(int)response.StatusCode} ({response.ReasonPhrase}). {detail}".Trim());
            }

            var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            await using var streamLifetime = stream.ConfigureAwait(false);
            var body = await UpdateManifestParser
                .ReadAllBytesBoundedAsync(stream, UpdateManifestParser.MaxManifestBytes, timeout.Token)
                .ConfigureAwait(false);

            return new ManifestFetchResult
            {
                StatusCode = response.StatusCode,
                Body = body,
                ETag = response.Headers.ETag?.Tag,
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException($"Timed out while requesting {uri}.");
        }
    }

    // 下载到临时文件并校验大小与 SHA-256；`progress` 回调自上次上报以来的增量字节数。
    public async Task<long> DownloadToAsync(
        Uri uri,
        string destinationPath,
        long expectedSize,
        string expectedSha256,
        IProgress<long>? progress,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        readCts.CancelAfter(ReadInactivityTimeout);

        HttpResponseMessage response;
        try
        {
            response = await _http
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, readCts.Token)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new UpdateException($"Timed out while connecting to {uri}.");
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                var detail = await ReadErrorDetailAsync(response, readCts.Token).ConfigureAwait(false);
                cancellationToken.ThrowIfCancellationRequested();
                throw new UpdateHttpException(
                    (int)response.StatusCode,
                    $"Download failed with HTTP {(int)response.StatusCode} for {uri}. {detail}".Trim());
            }

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength is > 0 && contentLength != expectedSize)
            {
                throw new UpdateException(
                    $"Remote size {contentLength} does not match the manifest size {expectedSize} for {uri}.");
            }

            var directory = Path.GetDirectoryName(destinationPath);
            if (!string.IsNullOrEmpty(directory))
                Directory.CreateDirectory(directory);

            long total = 0;
            long unreported = 0;
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            var buffer = ArrayPool<byte>.Shared.Rent(DownloadBufferSize);

            try
            {
                var source = await response.Content.ReadAsStreamAsync(readCts.Token).ConfigureAwait(false);
                await using var sourceLifetime = source.ConfigureAwait(false);
                var target = new FileStream(
                    destinationPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    DownloadBufferSize,
                    FileOptions.SequentialScan | FileOptions.Asynchronous);
                await using var targetLifetime = target.ConfigureAwait(false);

                while (true)
                {
                    readCts.CancelAfter(ReadInactivityTimeout);
                    int read;
                    try
                    {
                        read = await source
                            .ReadAsync(buffer.AsMemory(0, DownloadBufferSize), readCts.Token)
                            .ConfigureAwait(false);
                    }
                    catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        throw new UpdateException($"Download stalled for more than {ReadInactivityTimeout.TotalSeconds:0}s while reading {uri}.");
                    }

                    if (read <= 0)
                        break;

                    await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                    hash.AppendData(buffer, 0, read);
                    total += read;
                    unreported += read;

                    if (total > expectedSize)
                    {
                        throw new UpdateException(
                            $"Downloaded content exceeds the manifest size {expectedSize} for {uri}.");
                    }

                    if (unreported >= ProgressReportStepBytes)
                    {
                        progress?.Report(unreported);
                        unreported = 0;
                    }
                }

                await target.FlushAsync(cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                TryDelete(destinationPath);
                throw;
            }
            finally
            {
                ArrayPool<byte>.Shared.Return(buffer);
            }

            var actualSha256 = Convert.ToHexStringLower(hash.GetHashAndReset());
            if (total != expectedSize || !string.Equals(actualSha256, expectedSha256, StringComparison.Ordinal))
            {
                TryDelete(destinationPath);
                throw new UpdateHashMismatchException(
                    $"SHA-256 mismatch for {uri}: expected {expectedSha256}, got {actualSha256} ({total} bytes).");
            }

            if (unreported > 0)
                progress?.Report(unreported);

            return total;
        }
    }

    public void Dispose() => _http.Dispose();

    private static async Task<string> ReadErrorDetailAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
            await using var streamLifetime = stream.ConfigureAwait(false);
            var bytes = new byte[512];
            var length = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false, cancellationToken)
                .ConfigureAwait(false);
            return System.Text.Encoding.UTF8.GetString(bytes, 0, length).ReplaceLineEndings(" ").Trim();
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException or OperationCanceledException)
        {
            return string.Empty;
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // 临时文件删不掉会在下次启动清理。
        }
    }
}
