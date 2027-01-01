using AEAssist4.Framework.Diagnostics;
using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AEAssist4.Framework.Async;
using AEAssist4.DutyFlow.Repository;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.Services;
using Microsoft.Extensions.DependencyInjection;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包本地导入与远程安全安装/更新服务：
/// 支持本地目录与受检 ZIP 导入，以及 HTTPS-only 远程索引/归档下载、流式 SHA-256 校验、
/// 手动重定向防护、独立 <c>sources.json</c> 追踪与有界关闭排空；注册表刷新通过 <see cref="FrameworkDispatcher"/> 切回框架线程。
/// </summary>
[Service]
[SuppressMessage("AEAssist4", "AEAS0011",
    Justification = "Serializes remote source tracking metadata and background install job status across IO and framework threads.")]
public sealed partial class ContentPackInstallService : IContentPackInstallService, IDisposable
{
    /// <summary>远程来源追踪文件名（与 pack.json 物理分离）。</summary>
    public const string SourcesFileName = "sources.json";

    /// <summary>远程索引最大允许字节数（4 MB）。</summary>
    public const long MaxIndexBytes = 4L * 1024 * 1024;

    /// <summary>远程归档最大允许字节数（128 MB）。</summary>
    public const long MaxArchiveBytes = 128L * 1024 * 1024;

    private const int SourcesSchemaVersion = 1;
    private const int CopyBufferSize = 64 * 1024;
    private const int HResultSharingViolation = unchecked((int)0x80070020);
    private const int HResultLockViolation = unchecked((int)0x80070021);
    private static readonly TimeSpan IndexTimeout = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan ArchiveTimeout = TimeSpan.FromMinutes(5);
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly JsonSerializerOptions IndentedJson = new() { WriteIndented = true };

    private readonly IContentPackRuntime _runtime;
    private readonly FrameworkDispatcher? _dispatcher;
    private readonly RepositoryTransport _transport;
    private readonly ManagedBackgroundWorkHost _work = new(nameof(ContentPackInstallService));
    private readonly object _gate = new();
    private readonly object _sourcesLock = new();
    private readonly object _remoteCommitLock = new();
    private const string DifferentRepository = "The installed pack is tracked by a different repository.";
    private readonly Dictionary<string, ContentPackIndexFetchResult> _checkedIndexes = new(StringComparer.Ordinal);
    private ContentPackInstallJobSnapshot _jobStatus = ContentPackInstallJobSnapshot.Idle;
    private FrozenDictionary<string, ContentPackUpdateInfo> _availableUpdates = FrozenDictionary<string, ContentPackUpdateInfo>.Empty;
    private string? _lastCorruptSourcesPathBackedUp;
    private bool _disposed;

    /// <summary>DI 构造函数（严格惰性：不发起网络请求或扫描磁盘）。</summary>
    [ActivatorUtilitiesConstructor]
    public ContentPackInstallService(IContentPackRuntime runtime, FrameworkDispatcher? dispatcher = null,
        DutyFlowRepositoryService? dutyRepositories = null)
        : this(runtime, dispatcher, handler: null, allowLoopbackHttpForTests: false)
    {
        Trust = dutyRepositories?.ManifestAdapter;
        if (Trust is not null)
            Trust.Service.SourcesChanged += NotifyRepositorySourcesChanged;
    }

    internal TrustRepositoryManifestAdapter? Trust { get; }

    /// <summary>供离线单元测试注入自定义 <see cref="HttpMessageHandler"/> 与测试环回 HTTP 标志。</summary>
    internal ContentPackInstallService(
        IContentPackRuntime runtime,
        FrameworkDispatcher? dispatcher,
        HttpMessageHandler? handler,
        bool allowLoopbackHttpForTests = false)
    {
        _runtime = runtime ?? throw new ArgumentNullException(nameof(runtime));
        _dispatcher = dispatcher;
        _transport = new RepositoryTransport(handler, allowLoopbackHttpForTests, Timeout.InfiniteTimeSpan);
    }

    /// <inheritdoc />
    public ContentPackInstallJobSnapshot JobStatus => Volatile.Read(ref _jobStatus);

    /// <inheritdoc />
    public IReadOnlyDictionary<string, ContentPackUpdateInfo> AvailableUpdates => Volatile.Read(ref _availableUpdates);

    /// <inheritdoc />
    public event Action<ContentPackInstallJobSnapshot>? JobStatusChanged;

    /// <inheritdoc />
    public async ContextFreeTask<ContentPackInstallResult> InstallFromLocalPathAsync(string zipOrDirectoryPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(zipOrDirectoryPath))
            return PublishFailure("install_local", null, "local path is empty");

        using var linked = _work.Link(ct);
        var token = linked.Token;
        var fullPath = Path.GetFullPath(zipOrDirectoryPath.Trim());
        var targetName = Path.GetFileName(Path.TrimEndingDirectorySeparator(fullPath));
        PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "install_local", targetName, 0.1f, null, false));

        var task = _work.RunAsync(_ => Task.FromResult(InstallFromLocalCore(fullPath, token)));
        try
        {
            var result = await task.ConfigureAwait(false);
            if (result.Succeeded)
            {
                MarshalRefresh(ContentPackChangeReason.PackChanged);
                PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Succeeded, "install_local", result.PackId, 1f, result.Version, false));
            }
            else
            {
                PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Failed, "install_local", string.IsNullOrEmpty(result.PackId) ? targetName : result.PackId, 0f, result.Error, true));
            }
            return result;
        }
        catch (OperationCanceledException)
        {
            return PublishFailure("install_local", targetName, "installation cancelled");
        }
    }

    /// <inheritdoc />
    public async ContextFreeTask<ContentPackIndexFetchResult> FetchRemoteIndexAsync(string indexUrl, string? etag = null, CancellationToken ct = default)
    {
        try { return await _work.RunAsync(_ => FetchIndexCoreAsync(indexUrl, etag, ct).AsTask()).ConfigureAwait(false); }
        catch (OperationCanceledException) { return new(false, null, null, false, "remote index request cancelled"); }
    }

    private async ContextFreeTask<ContentPackIndexFetchResult> FetchIndexCoreAsync(string indexUrl, string? etag, CancellationToken ct)
    {
        if (!_transport.TryParseAllowedInitialUri(indexUrl, out var originUri, out var uriError))
            return new ContentPackIndexFetchResult(false, null, null, false, uriError);

        using var linked = _work.Link(ct, IndexTimeout);
        var token = linked.Token;
        try
        {
            using var response = await _transport.GetAsync(originUri, etag, token);
            if (response.StatusCode == HttpStatusCode.NotModified)
                return new ContentPackIndexFetchResult(true, null, response.Headers.ETag?.Tag ?? etag, true, null);

            if (!response.IsSuccessStatusCode)
                return new ContentPackIndexFetchResult(false, null, null, false, $"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})");

            var contentLength = response.Content.Headers.ContentLength;
            if (contentLength is > MaxIndexBytes)
                return new ContentPackIndexFetchResult(false, null, null, false, $"remote index exceeds max size ({contentLength.Value} > {MaxIndexBytes})");

            var payload = await RepositoryTransport.ReadBoundedBytesAsync(response.Content, MaxIndexBytes, token);
            if (!TryParseRemoteIndex(payload, out var index, out var parseError))
                return new ContentPackIndexFetchResult(false, null, null, false, parseError);

            return new ContentPackIndexFetchResult(true, index, response.Headers.ETag?.Tag, false, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested && !_work.Token.IsCancellationRequested)
        {
            return new ContentPackIndexFetchResult(false, null, null, false, "remote index request timed out");
        }
        catch (OperationCanceledException)
        {
            return new ContentPackIndexFetchResult(false, null, null, false, "remote index request cancelled");
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or JsonException or InvalidOperationException)
        {
            return new ContentPackIndexFetchResult(false, null, null, false, ex.Message);
        }
    }

    /// <inheritdoc />
    public ContextFreeTask<ContentPackInstallResult> InstallFromRemoteArchiveAsync(
        string archiveUrl,
        string? expectedSha256,
        string? expectedSourceId,
        string? expectedPackManifestSha256 = null,
        string? indexUrl = null,
        CancellationToken ct = default) =>
        InstallArchiveAsync(archiveUrl, expectedSha256, expectedSourceId, expectedPackManifestSha256, indexUrl,
            expectedPackId: null, expectedVersion: null, ct);

    private async ContextFreeTask<ContentPackInstallResult> InstallArchiveAsync(
        string archiveUrl,
        string? expectedSha256,
        string? expectedSourceId,
        string? expectedPackManifestSha256,
        string? indexUrl,
        string? expectedPackId,
        string? expectedVersion,
        CancellationToken ct)
    {
        if (!_transport.TryParseAllowedInitialUri(archiveUrl, out var originUri, out var uriError))
            return PublishFailure("install_remote", archiveUrl, uriError);

        string? normalizedExpectedSha = null;
        if (!string.IsNullOrWhiteSpace(expectedSha256))
        {
            normalizedExpectedSha = expectedSha256.Trim().ToLowerInvariant();
            if (!ContentPackPathPolicy.IsSha256Hex(normalizedExpectedSha))
                return PublishFailure("install_remote", archiveUrl, "expected archive SHA-256 must be a 64-character hex string");
        }

        string? normalizedExpectedManifestSha = null;
        if (!string.IsNullOrWhiteSpace(expectedPackManifestSha256))
        {
            normalizedExpectedManifestSha = expectedPackManifestSha256.Trim().ToLowerInvariant();
            if (!ContentPackPathPolicy.IsSha256Hex(normalizedExpectedManifestSha))
                return PublishFailure("install_remote", archiveUrl, "expected pack.json SHA-256 must be a 64-character hex string");
        }

        if (!string.IsNullOrWhiteSpace(indexUrl) && !_transport.TryParseAllowedInitialUri(indexUrl, out _, out var indexUriError))
            return PublishFailure("install_remote", archiveUrl, $"invalid index URL: {indexUriError}");

        using var linked = _work.Link(ct, ArchiveTimeout);
        var token = linked.Token;
        var label = Path.GetFileName(originUri.AbsolutePath);
        if (string.IsNullOrWhiteSpace(label))
            label = originUri.Host;
        PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "install_remote", label, 0.05f, null, false));

        var task = _work.RunAsync(_ => InstallFromRemoteCoreAsync(
            originUri,
            archiveUrl.Trim(),
            normalizedExpectedSha,
            expectedSourceId?.Trim(),
            normalizedExpectedManifestSha,
            indexUrl?.Trim(),
            expectedPackId,
            expectedVersion,
            label,
            token).AsTask());

        ContentPackInstallResult result;
        try { result = await task.ConfigureAwait(false); }
        catch (OperationCanceledException)
        {
            return PublishFailure("install_remote", label, "installation cancelled");
        }
        if (result.Succeeded)
        {
            ClearAvailableUpdate(result.PackId);
            MarshalRefresh(ContentPackChangeReason.PackChanged);
            PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Succeeded, "install_remote", result.PackId, 1f, result.Version, false));
        }
        else
        {
            PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Failed, "install_remote", string.IsNullOrEmpty(result.PackId) ? label : result.PackId, 0f, result.Error, true));
        }

        return result;
    }

    /// <inheritdoc />
    public async ContextFreeTask<ContentPackUpdateCheckResult> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        using var linked = _work.Link(ct);
        var token = linked.Token;
        return await _work.RunAsync(_ => CheckTrackedUpdatesAsync(token).AsTask()).ConfigureAwait(false);
    }

    private async ContextFreeTask<ContentPackUpdateCheckResult> CheckTrackedUpdatesAsync(CancellationToken ct)
    {
        EnsureRepositoriesLoaded();
        PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "check_updates", null, 0.1f, null, false));
        var errors = new List<string>();
        var indexes = ListTrackedSources()
            .Select(t => t.IndexUrl)
            .OfType<string>()
            .Where(url => !string.IsNullOrWhiteSpace(url))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        for (var i = 0; i < indexes.Length; i++)
        {
            ct.ThrowIfCancellationRequested();
            var indexUrl = indexes[i];
            if (StartPackProbe(indexUrl) is { } probe)
            {
                errors.AddRange(await probe.WaitAsync(ct).ConfigureAwait(false));
                PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "check_updates", indexUrl,
                    (float)(i + 1) / indexes.Length, null, false));
                continue;
            }

            ContentPackIndexFetchResult? previous;
            lock (_sourcesLock)
                _checkedIndexes.TryGetValue(indexUrl, out previous);

            // A persisted ETag alone cannot reconstruct an outstanding update after a restart.
            var fetch = await FetchIndexCoreAsync(indexUrl, previous?.Etag, ct);
            ct.ThrowIfCancellationRequested();
            PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "check_updates", indexUrl,
                (float)(i + 1) / indexes.Length, null, false));
            var index = fetch.NotModified ? previous?.Index : fetch.Index;
            if (!fetch.Succeeded || index is null)
            {
                errors.Add($"{indexUrl}: {fetch.Error ?? "empty repository index"}");
                continue;
            }

            MergeAvailableUpdatesFromIndex(indexUrl, index, fetch.Etag, errors, previous: previous);
        }

        var updateList = AvailableUpdates.Values.OrderBy(u => u.PackId, StringComparer.OrdinalIgnoreCase).ToArray();
        var succeeded = errors.Count == 0;
        PublishJob(new ContentPackInstallJobSnapshot(
            succeeded ? ContentPackInstallJobState.Succeeded : ContentPackInstallJobState.Failed,
            "check_updates",
            null,
            1f,
            errors.Count > 0 ? string.Join(" | ", errors.Take(3)) : null,
            !succeeded));
        return new ContentPackUpdateCheckResult(succeeded, updateList, errors);
    }

    /// <inheritdoc />
    public async ContextFreeTask<ContentPackInstallResult> UpdateInstalledPackAsync(string packId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(packId))
            return PublishFailure("update", null, "packId is empty");

        if (!AvailableUpdates.TryGetValue(packId, out var update))
            return PublishFailure("update", packId, $"no pending update found for '{packId}'");

        if (update.IndexUrl is null || !RepositorySourceArbiter.MatchesSource(GetTrackedSource(packId), update.IndexUrl, update.ExpectedSourceId))
            return PublishFailure("update", packId, "repository source has changed");

        return await InstallArchiveAsync(
            update.ArchiveUrl,
            update.ArchiveSha256,
            update.ExpectedSourceId,
            update.PackManifestSha256,
            update.IndexUrl,
            update.PackId,
            update.AvailableVersion,
            ct);
    }

    /// <inheritdoc />
    public IReadOnlyList<ContentPackSourceTracking> ListTrackedSources()
    {
        lock (_sourcesLock)
        {
            if (!TryLoadSourcesStoreLocked(out var map))
                return [];
            return map.Values.OrderBy(s => s.PackId, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }

    /// <inheritdoc />
    public ContentPackSourceTracking? GetTrackedSource(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId))
            return null;

        lock (_sourcesLock)
        {
            if (!TryLoadSourcesStoreLocked(out var map))
                return null;
            return map.TryGetValue(packId, out var tracked) ? tracked : null;
        }
    }

    /// <inheritdoc />
    public bool RemoveTrackedSource(string packId)
    {
        if (string.IsNullOrWhiteSpace(packId))
            return false;

        lock (_sourcesLock)
        {
            if (!TryLoadSourcesStoreLocked(out var map))
                return false;
            if (!map.Remove(packId, out var removed))
                return false;
            if (removed.IndexUrl is { } url && !map.Values.Any(s => s.IndexUrl == url))
                _checkedIndexes.Remove(url);
            SaveSourcesStoreLocked(map);
            ClearAvailableUpdate(packId);
            return true;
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
        }
        if (Trust is not null)
            Trust.Service.SourcesChanged -= NotifyRepositorySourcesChanged;
        _work.Stop(_transport.Dispose);
    }

    private ContentPackInstallResult InstallFromLocalCore(string fullPath, CancellationToken token)
    {
        if (Directory.Exists(fullPath))
        {
            token.ThrowIfCancellationRequested();
            var dirResult = _runtime.Lifecycle.InstallPack(fullPath);
            return EnrichFileLockError(dirResult);
        }

        if (!File.Exists(fullPath))
            return new ContentPackInstallResult(false, string.Empty, null, null, "local file or directory not found", false);

        if (!string.Equals(Path.GetExtension(fullPath), ".zip", StringComparison.OrdinalIgnoreCase))
            return new ContentPackInstallResult(false, string.Empty, null, null, "only a pack directory or .zip archive can be imported", false);

        var stagingDir = Path.Combine(_runtime.Lifecycle.PacksRoot, ".staging", $"import-{Guid.NewGuid():N}");
        try
        {
            var extracted = ContentPackArchiveExtractor.ExtractToDirectory(fullPath, stagingDir, token);
            if (!extracted.Succeeded || string.IsNullOrWhiteSpace(extracted.PackRootDirectory))
                return new ContentPackInstallResult(false, string.Empty, null, null, extracted.Error ?? "archive extraction failed", false);

            token.ThrowIfCancellationRequested();
            var result = _runtime.Lifecycle.InstallPack(extracted.PackRootDirectory);
            return EnrichFileLockError(result);
        }
        finally
        {
            ContentPackArchiveExtractor.TryDeleteDirectory(stagingDir);
        }
    }

    private async ContextFreeTask<ContentPackInstallResult> InstallFromRemoteCoreAsync(
        Uri originUri,
        string archiveUrl,
        string? expectedSha256,
        string? expectedSourceId,
        string? expectedPackManifestSha256,
        string? indexUrl,
        string? expectedPackId,
        string? expectedVersion,
        string label,
        CancellationToken token)
    {
        var packsRoot = _runtime.Lifecycle.PacksRoot;
        var downloadZip = Path.Combine(packsRoot, ".downloads", $"{Guid.NewGuid():N}.zip");
        var stagingDir = Path.Combine(packsRoot, ".staging", $"remote-{Guid.NewGuid():N}");

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(downloadZip)!);
            var actualSha256 = await DownloadArchiveWithHashAsync(originUri, downloadZip, label, token);
            if (expectedSha256 is not null && !FixedTimeEqualsAscii(actualSha256, expectedSha256))
                return new ContentPackInstallResult(false, string.Empty, null, null, $"archive SHA-256 mismatch (expected {expectedSha256[..12]}..., got {actualSha256[..12]}...)", false);

            var extracted = ContentPackArchiveExtractor.ExtractToDirectory(downloadZip, stagingDir, token);
            if (!extracted.Succeeded || string.IsNullOrWhiteSpace(extracted.PackRootDirectory))
                return new ContentPackInstallResult(false, string.Empty, null, null, extracted.Error ?? "archive extraction failed", false);

            var manifestPath = Path.Combine(extracted.PackRootDirectory, "pack.json");
            if (expectedPackManifestSha256 is not null)
            {
                var actualManifestSha = ContentPackPathPolicy.Sha256File(manifestPath);
                if (!FixedTimeEqualsAscii(actualManifestSha, expectedPackManifestSha256))
                    return new ContentPackInstallResult(false, string.Empty, null, null, $"pack.json SHA-256 mismatch (expected {expectedPackManifestSha256[..12]}..., got {actualManifestSha[..12]}...)", false);
            }

            if (!TryReadManifestIdentity(manifestPath, out var packId, out var origin, out var sourceId, out var version, out var readError))
                return new ContentPackInstallResult(false, string.Empty, null, null, readError, false);

            if (OfficialPackTrustAnchor.ClaimsOfficialIdentity(packId, origin))
                return new ContentPackInstallResult(false, packId, version, null, "_official is read-only and cannot be installed/uninstalled or spoofed", false);

            if (!string.IsNullOrWhiteSpace(expectedSourceId) && !string.Equals(sourceId, expectedSourceId, StringComparison.Ordinal))
                return new ContentPackInstallResult(false, packId, version, null, $"sourceId mismatch (expected '{expectedSourceId}', pack reported '{sourceId}')", false);

            if (expectedPackId is not null && !string.Equals(expectedPackId, packId, StringComparison.OrdinalIgnoreCase))
                return new ContentPackInstallResult(false, packId, version, null, "packId does not match the selected index entry", false);
            if (expectedVersion is not null && !string.Equals(expectedVersion, version, StringComparison.Ordinal))
                return new ContentPackInstallResult(false, packId, version, null, "version does not match the selected index entry", false);

            // Serialize the final check and tracking update across concurrent downloads.
            lock (_remoteCommitLock)
            {
                token.ThrowIfCancellationRequested();
                if (!string.IsNullOrWhiteSpace(indexUrl)
                    && !RepositorySourceArbiter.CanInstall(GetTrackedSource(packId), indexUrl, sourceId))
                    return new ContentPackInstallResult(false, packId, version, null, DifferentRepository, false);

                var installResult = EnrichFileLockError(_runtime.Lifecycle.InstallPack(extracted.PackRootDirectory));
                if (installResult.Succeeded)
                {
                    UpsertTrackedSource(new ContentPackSourceTracking(
                        installResult.PackId,
                        indexUrl,
                        archiveUrl,
                        sourceId,
                        installResult.Version ?? version,
                        Etag: null,
                        LastCheckedUtc: GetUtcNowIso()));
                }

                return installResult;
            }
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested || _work.Token.IsCancellationRequested)
        {
            return new ContentPackInstallResult(false, string.Empty, null, null, "remote download cancelled or timed out", false);
        }
        catch (OperationCanceledException)
        {
            return new ContentPackInstallResult(false, string.Empty, null, null, "remote download timed out or cancelled", false);
        }
        catch (Exception ex) when (ex is HttpRequestException or InvalidDataException or IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
        {
            BoundaryDiagnostics.Record(ex);
            return new ContentPackInstallResult(false, string.Empty, null, null, FormatActionableIoError(ex), false);
        }
        finally
        {
            TryDeleteFile(downloadZip);
            ContentPackArchiveExtractor.TryDeleteDirectory(stagingDir);
        }
    }

    private async ContextFreeTask<string> DownloadArchiveWithHashAsync(Uri originUri, string destinationZip, string label, CancellationToken token)
    {
        using var response = await _transport.GetAsync(originUri, etag: null, token);
        if (!response.IsSuccessStatusCode)
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} ({response.ReasonPhrase})");

        var contentLength = response.Content.Headers.ContentLength;
        if (contentLength is > MaxArchiveBytes)
            throw new InvalidDataException($"archive exceeds max allowed size ({contentLength.Value} > {MaxArchiveBytes} bytes)");

        using var hasher = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var src = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var _srcScope = src.ConfigureAwait(false);
        var dst = new FileStream(destinationZip, FileMode.Create, FileAccess.Write, FileShare.None, CopyBufferSize, useAsync: true);
        await using var _dstScope = dst.ConfigureAwait(false);

        var buffer = new byte[CopyBufferSize];
        long totalRead = 0;
        var lastPct = -1;
        while (true)
        {
            var read = await src.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read <= 0)
                break;

            totalRead += read;
            if (totalRead > MaxArchiveBytes)
                throw new InvalidDataException($"archive exceeded max allowed download size ({MaxArchiveBytes} bytes)");

            hasher.AppendData(buffer, 0, read);
            await dst.WriteAsync(buffer.AsMemory(0, read), token).ConfigureAwait(false);

            if (contentLength is > 0)
            {
                var pct = (int)Math.Clamp((totalRead * 100L) / contentLength.Value, 0L, 100L);
                if (pct != lastPct)
                {
                    lastPct = pct;
                    PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Running, "install_remote", label, pct / 100f, null, false));
                }
            }
        }

        return Convert.ToHexString(hasher.GetHashAndReset()).ToLowerInvariant();
    }

    private bool TryParseRemoteIndex(byte[] utf8Json, out ContentPackRemoteIndex? index, out string? error)
    {
        index = null;
        try
        {
            using var doc = JsonDocument.Parse(utf8Json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "remote index root must be a JSON object";
                return false;
            }

            var schema = ReadString(root, "schema");
            var schemaVersion = root.TryGetProperty("schemaVersion", out var sv) && sv.ValueKind == JsonValueKind.Number && sv.TryGetInt32(out var v)
                ? v
                : 0;
            if (!string.Equals(schema, ContentPackRemoteIndex.ExpectedSchema, StringComparison.Ordinal)
                || schemaVersion != ContentPackRemoteIndex.ExpectedSchemaVersion)
            {
                error = $"unsupported remote index schema '{schema}' v{schemaVersion}";
                return false;
            }

            var sourceId = ReadString(root, "sourceId");
            if (string.IsNullOrWhiteSpace(sourceId))
            {
                error = "remote index sourceId is required";
                return false;
            }

            if (OfficialPackTrustAnchor.ClaimsOfficialIdentity(sourceId, origin: null))
            {
                error = "remote index cannot claim reserved _official identity";
                return false;
            }

            var displayName = ReadString(root, "displayName") ?? sourceId;
            if (!root.TryGetProperty("packs", out var packsEl) || packsEl.ValueKind != JsonValueKind.Array)
            {
                error = "remote index packs array is required";
                return false;
            }

            var packs = new List<ContentPackRemoteEntry>();
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in packsEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                {
                    error = "remote index pack entry must be an object";
                    return false;
                }

                var packId = ReadString(item, "packId");
                var version = ReadString(item, "version");
                var archiveUrl = ReadString(item, "archiveUrl");
                var archiveSha = ReadString(item, "archiveSha256")?.ToLowerInvariant();
                var manifestSha = ReadString(item, "packManifestSha256")?.ToLowerInvariant();

                if (string.IsNullOrWhiteSpace(packId) || !ContentPackPathPolicy.IsValidPackId(packId, out _)
                    || OfficialPackTrustAnchor.ClaimsOfficialIdentity(packId, origin: null))
                {
                    error = $"remote index contains invalid or reserved packId '{packId}'";
                    return false;
                }

                if (!ids.Add(packId))
                {
                    error = $"duplicate packId '{packId}' in remote index";
                    return false;
                }
                if (string.IsNullOrWhiteSpace(version))
                {
                    error = $"remote index pack '{packId}' is missing version";
                    return false;
                }

                if (!_transport.TryParseAllowedInitialUri(archiveUrl, out _, out var urlErr))
                {
                    error = $"remote index pack '{packId}' has invalid archiveUrl: {urlErr}";
                    return false;
                }

                if (!ContentPackPathPolicy.IsSha256Hex(archiveSha))
                {
                    error = $"remote index pack '{packId}' is missing a valid archiveSha256";
                    return false;
                }

                if (manifestSha is not null && !ContentPackPathPolicy.IsSha256Hex(manifestSha))
                {
                    error = $"remote index pack '{packId}' has an invalid packManifestSha256";
                    return false;
                }

                packs.Add(new ContentPackRemoteEntry(
                    packId,
                    version,
                    archiveUrl!,
                    archiveSha!,
                    manifestSha,
                    ReadString(item, "minHostVersion"),
                    ReadString(item, "updatedAt")));
            }

            index = new ContentPackRemoteIndex(schema!, schemaVersion, sourceId, displayName, packs);
            error = null;
            return true;
        }
        catch (JsonException ex)
        {
            error = $"invalid remote index JSON: {ex.Message}";
            return false;
        }
    }

    private static bool TryReadManifestIdentity(
        string manifestPath,
        out string packId,
        out string origin,
        out string sourceId,
        out string version,
        out string? error)
    {
        packId = string.Empty;
        origin = string.Empty;
        sourceId = string.Empty;
        version = string.Empty;
        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(manifestPath));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                error = "pack.json root must be a JSON object";
                return false;
            }

            packId = ReadString(root, "packId") ?? string.Empty;
            origin = ReadString(root, "origin") ?? string.Empty;
            sourceId = ReadString(root, "sourceId") ?? string.Empty;
            version = ReadString(root, "version") ?? string.Empty;
            if (string.IsNullOrWhiteSpace(sourceId))
                sourceId = packId;
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            error = $"pack.json invalid: {ex.Message}";
            return false;
        }
    }

    private bool TryLoadSourcesStoreLocked(out Dictionary<string, ContentPackSourceTracking> map)
    {
        map = new Dictionary<string, ContentPackSourceTracking>(StringComparer.OrdinalIgnoreCase);
        var file = Path.Combine(_runtime.Lifecycle.PacksRoot, SourcesFileName);
        if (!File.Exists(file))
            return true;

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                BackupCorruptSourcesFile(file);
                return false;
            }

            var sv = root.TryGetProperty("schemaVersion", out var svEl) && svEl.ValueKind == JsonValueKind.Number && svEl.TryGetInt32(out var parsedSv)
                ? parsedSv
                : 0;
            if (sv != SourcesSchemaVersion || !root.TryGetProperty("sources", out var sourcesEl) || sourcesEl.ValueKind != JsonValueKind.Array)
            {
                BackupCorruptSourcesFile(file);
                return false;
            }

            foreach (var item in sourcesEl.EnumerateArray())
            {
                if (item.ValueKind != JsonValueKind.Object)
                    continue;
                var packId = ReadString(item, "packId");
                var archiveUrl = ReadString(item, "archiveUrl");
                var expectedSourceId = ReadString(item, "expectedSourceId");
                var installedVersion = ReadString(item, "installedVersion");
                if (string.IsNullOrWhiteSpace(packId) || string.IsNullOrWhiteSpace(archiveUrl) || string.IsNullOrWhiteSpace(expectedSourceId))
                    continue;

                map[packId] = new ContentPackSourceTracking(
                    packId,
                    ReadString(item, "indexUrl"),
                    archiveUrl,
                    expectedSourceId,
                    installedVersion ?? string.Empty,
                    ReadString(item, "etag"),
                    ReadString(item, "lastCheckedUtc"));
            }

            return true;
        }
        catch (JsonException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            BackupCorruptSourcesFile(file);
            return false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
            return false;
        }
    }

    private void UpsertTrackedSource(ContentPackSourceTracking record)
    {
        lock (_sourcesLock)
        {
            if (!TryLoadSourcesStoreLocked(out var map))
                return;
            if (map.TryGetValue(record.PackId, out var old) && old.IndexUrl is { } url && url != record.IndexUrl
                && !map.Values.Any(s => s != old && s.IndexUrl == url))
                _checkedIndexes.Remove(url);
            map[record.PackId] = record;
            SaveSourcesStoreLocked(map);
        }
    }

    private void SaveSourcesStoreLocked(Dictionary<string, ContentPackSourceTracking> map)
    {
        var packsRoot = _runtime.Lifecycle.PacksRoot;
        Directory.CreateDirectory(packsRoot);
        var array = new JsonArray(map.Values
            .OrderBy(s => s.PackId, StringComparer.OrdinalIgnoreCase)
            .Select(s => (JsonNode)new JsonObject
            {
                ["packId"] = s.PackId,
                ["indexUrl"] = s.IndexUrl,
                ["archiveUrl"] = s.ArchiveUrl,
                ["expectedSourceId"] = s.ExpectedSourceId,
                ["installedVersion"] = s.InstalledVersion,
                ["etag"] = s.Etag,
                ["lastCheckedUtc"] = s.LastCheckedUtc,
            }).ToArray());

        var json = new JsonObject
        {
            ["schemaVersion"] = SourcesSchemaVersion,
            ["sources"] = array,
        }.ToJsonString(IndentedJson) + "\n";

        var file = Path.Combine(packsRoot, SourcesFileName);
        var temp = Path.Combine(packsRoot, $".{SourcesFileName}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(temp, json, Utf8NoBom);
            File.Move(temp, file, overwrite: true);
            _lastCorruptSourcesPathBackedUp = null;
        }
        catch
        {
            TryDeleteFile(temp);
            throw;
        }
    }

    private void BackupCorruptSourcesFile(string file)
    {
        if (string.Equals(_lastCorruptSourcesPathBackedUp, file, StringComparison.OrdinalIgnoreCase))
            return;

        try
        {
            var backup = $"{file}.corrupt-{Guid.NewGuid():N}.bak";
            File.Copy(file, backup, overwrite: false);
            _lastCorruptSourcesPathBackedUp = file;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }

    private void ClearAvailableUpdate(string packId)
    {
        lock (_sourcesLock)
        {
            var current = Volatile.Read(ref _availableUpdates);
            if (!current.ContainsKey(packId))
                return;
            var next = current.Where(kv => !string.Equals(kv.Key, packId, StringComparison.OrdinalIgnoreCase))
                .ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
            Volatile.Write(ref _availableUpdates, next);
        }
    }

    private ContentPackInstallResult PublishFailure(string operation, string? target, string? error)
    {
        PublishJob(new ContentPackInstallJobSnapshot(ContentPackInstallJobState.Failed, operation, target, 0f, error, true));
        return new ContentPackInstallResult(false, string.Empty, null, null, error, false);
    }

    private void PublishJob(ContentPackInstallJobSnapshot snapshot)
    {
        Volatile.Write(ref _jobStatus, snapshot);
        var handlers = JobStatusChanged;
        if (handlers is null)
            return;

        if (_dispatcher is { } dispatcher && !dispatcher.IsFrameworkThread)
        {
            dispatcher.Post(() =>
            {
                if (!_disposed)
                    handlers.Invoke(snapshot);
            });
            return;
        }

        handlers.Invoke(snapshot);
    }

    private void MarshalRefresh(ContentPackChangeReason reason)
    {
        if (_dispatcher is { } dispatcher && !dispatcher.IsFrameworkThread)
        {
            dispatcher.Post(() =>
            {
                if (!_disposed)
                    _runtime.Refresh(reason);
            });
            return;
        }

        _runtime.Refresh(reason);
    }

    private static ContentPackInstallResult EnrichFileLockError(ContentPackInstallResult result)
    {
        if (result.Succeeded || string.IsNullOrWhiteSpace(result.Error))
            return result;

        if (result.Error.Contains("being used by another process", StringComparison.OrdinalIgnoreCase)
            || result.Error.Contains("Access to the path", StringComparison.OrdinalIgnoreCase))
        {
            return result with
            {
                Error = $"{result.Error} (files may be locked by an editor or antivirus; close conflicting programs and retry — rollback backup preserved)",
            };
        }

        return result;
    }

    private static string FormatActionableIoError(Exception ex)
    {
        if (ex is IOException io && (io.HResult == HResultSharingViolation || io.HResult == HResultLockViolation))
            return $"{io.Message} (files may be locked by another process; close conflicting programs and retry — rollback backup preserved)";
        return ex.Message;
    }

    private static string? ReadString(JsonElement obj, string property)
        => obj.TryGetProperty(property, out var el) && el.ValueKind == JsonValueKind.String ? el.GetString() : null;

    private static bool FixedTimeEqualsAscii(string left, string right)
        => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(left), Encoding.ASCII.GetBytes(right));

    [SuppressMessage("AEAssist4", "AEAS0008",
        Justification = "Records wall-clock LastCheckedUtc metadata on low-frequency remote index checks outside combat frames.")]
    private static string GetUtcNowIso() => DateTime.UtcNow.ToString("O");

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
                File.Delete(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            BoundaryDiagnostics.Record(ex);
        }
    }
}
