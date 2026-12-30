using System.Diagnostics;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using AEAssist4.Framework.Log;

namespace AEAssist4.DutyFlow.Repository;

public sealed partial class DutyFlowRepositoryService
{
    private static readonly TimeSpan DefaultAuthTimeout = TimeSpan.FromMinutes(3);
    private static readonly TimeSpan ProactiveRefreshSkew = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan LoopbackReadTimeout = TimeSpan.FromSeconds(5);

    private readonly Dictionary<string, DutyFlowSourceAuthCredential> _credentials = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, CancellationTokenSource> _activeAuthFlows = new(StringComparer.OrdinalIgnoreCase);
    private readonly Func<Uri, bool> _openBrowser;
    private readonly TimeSpan _authTimeout;

    /// <summary>为需要认证的仓库源启动浏览器回环 OAuth PKCE 授权流程；完成后自动重新探查清单。</summary>
    public bool AuthorizeSource(string url)
    {
        if (_disposed || string.IsNullOrWhiteSpace(url))
            return false;

        if (!TryResolveAuthDescriptor(url, out _))
            return false;

        LaunchBackgroundTask(token => AuthorizeSourceAsync(url, token));
        return true;
    }

    /// <summary>取消指定仓库源正在等待浏览器回调的授权流程。</summary>
    public bool CancelAuthorization(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        CancellationTokenSource? active;
        lock (_gate)
        {
            if (!_activeAuthFlows.Remove(url, out active))
                return false;
        }

        try { active.Cancel(); }
        catch (ObjectDisposedException) { }

        UpdateSourceAuthState(url, current => current with
        {
            State = current.Descriptor is not null ? DutyFlowSourceAuthState.Required : DutyFlowSourceAuthState.None,
            Error = null,
        });
        return true;
    }

    /// <summary>清除指定仓库源已保存的本地访问凭据并退出授权。</summary>
    public bool SignOutSource(string url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return false;

        CancelAuthorization(url);

        bool removed;
        lock (_gate)
        {
            removed = _credentials.Remove(url);
            if (removed)
                PersistCredentialsLocked();
        }

        UpdateSourceAuthState(url, current => current with
        {
            State = current.Descriptor is not null ? DutyFlowSourceAuthState.Required : DutyFlowSourceAuthState.None,
            AccountLabel = null,
            Error = null,
        });
        return removed;
    }

    internal async Task<bool> AuthorizeSourceAsync(string url, CancellationToken cancellationToken = default)
    {
        if (_disposed || string.IsNullOrWhiteSpace(url))
            return false;

        if (!TryResolveAuthDescriptor(url, out var descriptor) || descriptor is null)
            return false;

        CancellationTokenSource? previous;
        CancellationTokenSource flowCts;
        try
        {
            flowCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _shutdown.Token);
        }
        catch (ObjectDisposedException)
        {
            return false;
        }

        lock (_gate)
        {
            if (_disposed)
            {
                flowCts.Dispose();
                return false;
            }

            _activeAuthFlows.TryGetValue(url, out previous);
            _activeAuthFlows[url] = flowCts;
        }

        if (previous is not null)
        {
            try { previous.Cancel(); }
            catch (ObjectDisposedException) { }
        }

        TcpListener? listener = null;
        try
        {
            flowCts.CancelAfter(_authTimeout);
            var state = DutyFlowRepositoryAuthProtocol.CreateRandomBase64Url(32);
            var codeVerifier = DutyFlowRepositoryAuthProtocol.CreateRandomBase64Url(32);
            var codeChallenge = DutyFlowRepositoryAuthProtocol.ComputePkceS256Challenge(codeVerifier);

            listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var redirectUri = $"http://127.0.0.1:{port}{DutyFlowRepositoryAuthProtocol.CallbackPath}";
            var browserUri = DutyFlowRepositoryAuthProtocol.BuildAuthorizeBrowserUri(
                descriptor.AuthorizeUri,
                redirectUri,
                state,
                codeChallenge);

            UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                DutyFlowSourceAuthState.Authorizing,
                descriptor.Provider,
                AccountLabel: null,
                descriptor,
                Error: null));

            if (!_openBrowser(browserUri))
            {
                UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                    DutyFlowSourceAuthState.Failed,
                    descriptor.Provider,
                    AccountLabel: null,
                    descriptor,
                    Error: "Failed to open browser for authorization."));
                return false;
            }

            var callback = await WaitForLoopbackCallbackAsync(listener, state, flowCts.Token).ConfigureAwait(false);
            StopListenerSafely(listener);
            listener = null;

            if (!callback.Succeeded || string.IsNullOrWhiteSpace(callback.Code))
            {
                UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                    DutyFlowSourceAuthState.Failed,
                    descriptor.Provider,
                    AccountLabel: null,
                    descriptor,
                    Error: callback.Error ?? "Authorization was not completed."));
                return false;
            }

            var exchangeResult = await ExchangeAuthorizationCodeAsync(
                descriptor,
                callback.Code,
                redirectUri,
                codeVerifier,
                flowCts.Token).ConfigureAwait(false);

            if (!exchangeResult.Succeeded || exchangeResult.Credential is null)
            {
                UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                    DutyFlowSourceAuthState.Failed,
                    descriptor.Provider,
                    AccountLabel: null,
                    descriptor,
                    Error: exchangeResult.Error ?? "Failed to exchange authorization code."));
                return false;
            }

            lock (_gate)
            {
                _credentials[url] = exchangeResult.Credential;
                PersistCredentialsLocked();
            }

            UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                DutyFlowSourceAuthState.Authorized,
                descriptor.Provider,
                exchangeResult.Credential.AccountLabel,
                descriptor,
                Error: null));

            CoreLogger.Info($"Authorized Trust repository source '{url}' via {descriptor.Provider}.");
            await ProbeSourceAsync(url, cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (OperationCanceledException)
        {
            var timedOut = !cancellationToken.IsCancellationRequested && !_shutdown.IsCancellationRequested;
            if (timedOut)
            {
                UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                    DutyFlowSourceAuthState.Failed,
                    descriptor.Provider,
                    AccountLabel: null,
                    descriptor,
                    Error: "Authorization timed out. Please try again."));
            }
            return false;
        }
        catch (Exception ex)
        {
            UpdateSourceAuthState(url, _ => new DutyFlowSourceAuthSnapshot(
                DutyFlowSourceAuthState.Failed,
                descriptor.Provider,
                AccountLabel: null,
                descriptor,
                Error: ex.Message));
            CoreLogger.Warning($"Trust repository authorization failed for '{url}': {ex.Message}");
            return false;
        }
        finally
        {
            StopListenerSafely(listener);
            lock (_gate)
            {
                if (_activeAuthFlows.TryGetValue(url, out var current) && ReferenceEquals(current, flowCts))
                    _activeAuthFlows.Remove(url);
            }
            flowCts.Dispose();
        }
    }

    private void LoadPersistedCredentialsLocked()
    {
        _credentials.Clear();
        foreach (var (url, cred) in DutyFlowRepositoryAuthProtocol.LoadCredentials(ReposRootDirectory))
            _credentials[url] = cred;
    }

    private void PersistCredentialsLocked()
    {
        try
        {
            DutyFlowRepositoryAuthProtocol.SaveCredentials(ReposRootDirectory, _credentials);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            CoreLogger.Warning($"Failed to persist Trust repository credentials: {ex.Message}");
        }
    }

    private void CancelAllActiveAuthFlowsLocked()
    {
        foreach (var cts in _activeAuthFlows.Values)
        {
            try { cts.Cancel(); }
            catch (ObjectDisposedException) { }
        }
        _activeAuthFlows.Clear();
    }

    private DutyFlowSourceAuthSnapshot BuildInitialAuthSnapshot(string url)
    {
        DutyFlowSourceAuthCredential? cred;
        lock (_gate)
            _credentials.TryGetValue(url, out cred);

        if (cred is null)
            return DutyFlowSourceAuthSnapshot.None;

        var originUri = TryGetSourceOriginUri(url);
        var descriptor = DutyFlowRepositoryAuthProtocol.TryRestoreDescriptor(cred, originUri);
        return new DutyFlowSourceAuthSnapshot(
            DutyFlowSourceAuthState.Authorized,
            cred.Provider ?? descriptor?.Provider,
            cred.AccountLabel,
            descriptor,
            Error: null);
    }

    private bool TryResolveAuthDescriptor(string url, out DutyFlowRepositoryAuthDescriptor? descriptor)
    {
        var source = Snapshot.Sources.FirstOrDefault(s => string.Equals(s.Url, url, StringComparison.OrdinalIgnoreCase));
        if (source?.Auth?.Descriptor is { } snapDesc)
        {
            descriptor = snapDesc;
            return true;
        }

        DutyFlowSourceAuthCredential? cred;
        lock (_gate)
            _credentials.TryGetValue(url, out cred);

        if (cred is not null)
        {
            var origin = source?.ResolvedManifestUri ?? TryGetSourceOriginUri(url);
            descriptor = DutyFlowRepositoryAuthProtocol.TryRestoreDescriptor(cred, origin);
            return descriptor is not null;
        }

        descriptor = null;
        return false;
    }

    private async Task<byte[]> FetchBytesForSourceAsync(
        string sourceUrl,
        Uri uri,
        Uri? authOriginUri,
        CancellationToken cancellationToken)
    {
        var effectiveOrigin = authOriginUri ?? TryGetSourceOriginUri(sourceUrl);
        var sameOrigin = effectiveOrigin is not null && DutyFlowRepositoryAuthProtocol.IsSameOrigin(uri, effectiveOrigin);

        string? bearerToken = null;
        try
        {
            if (sameOrigin)
                bearerToken = await GetOrRefreshBearerTokenAsync(sourceUrl, effectiveOrigin!, cancellationToken).ConfigureAwait(false);

            var data = await FetchBytesWithOptionalBearerAsync(uri, bearerToken, cancellationToken).ConfigureAwait(false);
            if (sameOrigin && !string.IsNullOrEmpty(bearerToken))
                RestoreAuthorizedAuthStateIfNeeded(sourceUrl);
            return data;
        }
        catch (RepositoryAuthException ex) when (ex.StatusCode == HttpStatusCode.Unauthorized && sameOrigin)
        {
            if (ex.Descriptor is not null)
                RecordDiscoveredAuthDescriptor(sourceUrl, ex.Descriptor);

            // 若持有 refresh_token，仅尝试静默刷新并重试一次；刷新若返回 403 则优先向上保留其具体错误文案。
            if (!string.IsNullOrEmpty(bearerToken))
            {
                var refreshResult = await TryRefreshStoredTokenAsync(sourceUrl, effectiveOrigin!, ex.Descriptor, cancellationToken).ConfigureAwait(false);
                if (refreshResult.Succeeded)
                {
                    string? refreshedToken;
                    lock (_gate)
                        refreshedToken = _credentials.TryGetValue(sourceUrl, out var updated) ? updated.AccessToken : null;

                    if (!string.IsNullOrEmpty(refreshedToken))
                    {
                        try
                        {
                            var retryData = await FetchBytesWithOptionalBearerAsync(uri, refreshedToken, cancellationToken).ConfigureAwait(false);
                            RestoreAuthorizedAuthStateIfNeeded(sourceUrl);
                            return retryData;
                        }
                        catch (RepositoryAuthException retryEx)
                        {
                            HandleTerminalAuthFailure(sourceUrl, retryEx);
                            throw;
                        }
                    }
                }
                else if (refreshResult.AuthError is { StatusCode: HttpStatusCode.Forbidden } refreshForbidden)
                {
                    HandleTerminalAuthFailure(sourceUrl, refreshForbidden, clearAccountLabel: refreshResult.CredentialsCleared);
                    throw refreshForbidden;
                }
            }

            HandleTerminalAuthFailure(sourceUrl, ex);
            throw;
        }
        catch (RepositoryAuthException ex) when (ex.StatusCode == HttpStatusCode.Forbidden && sameOrigin)
        {
            var hasStoredCreds = HasStoredCredentials(sourceUrl);
            HandleTerminalAuthFailure(sourceUrl, ex, clearAccountLabel: !hasStoredCreds);
            throw;
        }
    }

    private async Task<string?> GetOrRefreshBearerTokenAsync(
        string sourceUrl,
        Uri originUri,
        CancellationToken cancellationToken)
    {
        DutyFlowSourceAuthCredential? cred;
        lock (_gate)
            _credentials.TryGetValue(sourceUrl, out cred);

        if (cred is null || string.IsNullOrWhiteSpace(cred.AccessToken))
            return null;

        var now = TimeProvider.System.GetUtcNow();
        if (cred.ExpiresAtUtc is { } exp && exp <= now + ProactiveRefreshSkew && !string.IsNullOrWhiteSpace(cred.RefreshToken))
        {
            var refreshResult = await TryRefreshStoredTokenAsync(sourceUrl, originUri, discoveredDescriptor: null, cancellationToken).ConfigureAwait(false);
            if (refreshResult.Succeeded)
            {
                lock (_gate)
                    return _credentials.TryGetValue(sourceUrl, out var refreshed) ? refreshed.AccessToken : null;
            }

            if (refreshResult.AuthError is { StatusCode: HttpStatusCode.Forbidden } forbiddenError)
                throw forbiddenError;

            if (refreshResult.CredentialsCleared)
                return null;
        }

        return cred.AccessToken;
    }

    private async Task<TokenRefreshResult> TryRefreshStoredTokenAsync(
        string sourceUrl,
        Uri originUri,
        DutyFlowRepositoryAuthDescriptor? discoveredDescriptor,
        CancellationToken cancellationToken)
    {
        DutyFlowSourceAuthCredential? cred;
        lock (_gate)
            _credentials.TryGetValue(sourceUrl, out cred);

        if (cred is null || string.IsNullOrWhiteSpace(cred.RefreshToken))
            return default;

        var descriptor = discoveredDescriptor ?? DutyFlowRepositoryAuthProtocol.TryRestoreDescriptor(cred, originUri);
        var refreshUri = descriptor?.RefreshUri ?? descriptor?.TokenUri;
        if (refreshUri is null || !DutyFlowRepositoryAuthProtocol.IsSameOrigin(refreshUri, originUri))
            return default;

        try
        {
            var bodyJson = JsonSerializer.Serialize(new
            {
                grant_type = "refresh_token",
                refresh_token = cred.RefreshToken,
            });
            using var request = new HttpRequestMessage(HttpMethod.Post, refreshUri)
            {
                Content = new StringContent(bodyJson, Encoding.UTF8, "application/json"),
            };
            using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            var payload = await ReadBoundedBytesAsync(response, DutyFlowRepositoryAuthProtocol.MaxAuthPayloadBytes, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                {
                    ClearStoredCredentials(sourceUrl);
                    DutyFlowRepositoryAuthProtocol.ParseAuthErrorPayload(
                        payload,
                        refreshUri,
                        response.StatusCode,
                        out var errMessage,
                        out var errDescriptor);
                    return new TokenRefreshResult(
                        Succeeded: false,
                        CredentialsCleared: true,
                        AuthError: new RepositoryAuthException(response.StatusCode, errMessage, errDescriptor));
                }

                return default;
            }

            var now = TimeProvider.System.GetUtcNow();
            if (!DutyFlowRepositoryAuthProtocol.TryParseTokenResponse(payload, now, out var parsed, out _))
                return default;

            var updated = cred with
            {
                AccessToken = parsed!.AccessToken,
                RefreshToken = parsed.RefreshToken ?? cred.RefreshToken,
                ExpiresAtUtc = parsed.ExpiresAtUtc,
                AccountLabel = parsed.AccountLabel ?? cred.AccountLabel,
                Provider = descriptor?.Provider ?? cred.Provider,
                AuthorizeUrl = descriptor?.AuthorizeUri.AbsoluteUri ?? cred.AuthorizeUrl,
                TokenUrl = descriptor?.TokenUri.AbsoluteUri ?? cred.TokenUrl,
                RefreshUrl = descriptor?.RefreshUri?.AbsoluteUri ?? cred.RefreshUrl,
            };

            lock (_gate)
            {
                _credentials[sourceUrl] = updated;
                PersistCredentialsLocked();
            }

            UpdateSourceAuthState(sourceUrl, current => new DutyFlowSourceAuthSnapshot(
                DutyFlowSourceAuthState.Authorized,
                updated.Provider ?? current.Provider,
                updated.AccountLabel ?? current.AccountLabel,
                descriptor ?? current.Descriptor,
                Error: null));
            return new TokenRefreshResult(Succeeded: true, CredentialsCleared: false, AuthError: null);
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested && IsTransientOrFormatError(ex))
        {
            return default;
        }
    }

    private void RestoreAuthorizedAuthStateIfNeeded(string sourceUrl)
    {
        var existing = Snapshot.Sources.FirstOrDefault(s => string.Equals(s.Url, sourceUrl, StringComparison.OrdinalIgnoreCase));
        if (existing?.Auth is { State: DutyFlowSourceAuthState.Authorized, Error: null })
            return;

        DutyFlowSourceAuthCredential? cred;
        lock (_gate)
            _credentials.TryGetValue(sourceUrl, out cred);

        UpdateSourceAuthState(sourceUrl, current => new DutyFlowSourceAuthSnapshot(
            DutyFlowSourceAuthState.Authorized,
            current.Provider ?? cred?.Provider,
            current.AccountLabel ?? cred?.AccountLabel,
            current.Descriptor,
            Error: null));
    }

    private bool HasStoredCredentials(string sourceUrl)
    {
        lock (_gate)
            return _credentials.ContainsKey(sourceUrl);
    }

    private void RecordDiscoveredAuthDescriptor(string sourceUrl, DutyFlowRepositoryAuthDescriptor descriptor)
    {
        UpdateSourceAuthState(sourceUrl, current => current with
        {
            Provider = descriptor.Provider,
            Descriptor = descriptor,
        });
    }

    private void HandleTerminalAuthFailure(string sourceUrl, RepositoryAuthException ex, bool clearAccountLabel = false)
    {
        if (ex.StatusCode == HttpStatusCode.Unauthorized)
            ClearStoredCredentials(sourceUrl);

        UpdateSourceAuthState(sourceUrl, current =>
        {
            var descriptor = ex.Descriptor ?? current.Descriptor;
            var provider = descriptor?.Provider ?? current.Provider;
            var nextState = ex.StatusCode == HttpStatusCode.Unauthorized && descriptor is not null
                ? DutyFlowSourceAuthState.Required
                : DutyFlowSourceAuthState.Failed;
            return new DutyFlowSourceAuthSnapshot(
                nextState,
                provider,
                AccountLabel: ex.StatusCode == HttpStatusCode.Unauthorized || clearAccountLabel ? null : current.AccountLabel,
                descriptor,
                Error: ex.Message);
        });
    }

    private readonly record struct TokenRefreshResult(
        bool Succeeded,
        bool CredentialsCleared,
        RepositoryAuthException? AuthError);

    private void ClearStoredCredentials(string sourceUrl)
    {
        lock (_gate)
        {
            if (_credentials.Remove(sourceUrl))
                PersistCredentialsLocked();
        }
    }

    private async Task<(bool Succeeded, DutyFlowSourceAuthCredential? Credential, string? Error)> ExchangeAuthorizationCodeAsync(
        DutyFlowRepositoryAuthDescriptor descriptor,
        string code,
        string redirectUri,
        string codeVerifier,
        CancellationToken cancellationToken)
    {
        var bodyJson = JsonSerializer.Serialize(new
        {
            grant_type = "authorization_code",
            code,
            redirect_uri = redirectUri,
            code_verifier = codeVerifier,
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, descriptor.TokenUri)
        {
            Content = new StringContent(bodyJson, Encoding.UTF8, "application/json"),
        };
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        var payload = await ReadBoundedBytesAsync(response, DutyFlowRepositoryAuthProtocol.MaxAuthPayloadBytes, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            DutyFlowRepositoryAuthProtocol.ParseAuthErrorPayload(payload, descriptor.TokenUri, response.StatusCode, out var errMsg, out _);
            return (false, null, errMsg);
        }

        var now = TimeProvider.System.GetUtcNow();
        if (!DutyFlowRepositoryAuthProtocol.TryParseTokenResponse(payload, now, out var parsed, out var parseErr))
            return (false, null, parseErr);

        var cred = new DutyFlowSourceAuthCredential(
            parsed!.AccessToken,
            parsed.RefreshToken,
            parsed.ExpiresAtUtc,
            parsed.AccountLabel,
            descriptor.Provider,
            descriptor.AuthorizeUri.AbsoluteUri,
            descriptor.TokenUri.AbsoluteUri,
            descriptor.RefreshUri?.AbsoluteUri);
        return (true, cred, null);
    }

    private static async Task<(bool Succeeded, string? Code, string? Error)> WaitForLoopbackCallbackAsync(
        TcpListener listener,
        string expectedState,
        CancellationToken cancellationToken)
    {
        while (true)
        {
            using var client = await listener.AcceptTcpClientAsync(cancellationToken).ConfigureAwait(false);
            client.NoDelay = true;
            using var stream = client.GetStream();
            using var readCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            readCts.CancelAfter(LoopbackReadTimeout);

            var requestLine = await ReadHttpRequestLineAsync(stream, readCts.Token).ConfigureAwait(false);
            if (requestLine is null
                || !DutyFlowRepositoryAuthProtocol.TryParseLoopbackRequestLine(requestLine, out var method, out var path, out var query))
            {
                await WriteLoopbackResponseAsync(
                    stream,
                    DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                        400,
                        "Bad Request",
                        "Invalid Request",
                        "Could not read authorization callback request."),
                    readCts.Token).ConfigureAwait(false);
                continue;
            }

            if (!string.Equals(method, "GET", StringComparison.OrdinalIgnoreCase)
                || !string.Equals(path, DutyFlowRepositoryAuthProtocol.CallbackPath, StringComparison.OrdinalIgnoreCase))
            {
                await WriteLoopbackResponseAsync(
                    stream,
                    DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                        404,
                        "Not Found",
                        "Not Found",
                        "Waiting for authorization callback."),
                    readCts.Token).ConfigureAwait(false);
                continue;
            }

            query.TryGetValue("state", out var actualState);
            if (!DutyFlowRepositoryAuthProtocol.FixedTimeEquals(expectedState, actualState))
            {
                await WriteLoopbackResponseAsync(
                    stream,
                    DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                        400,
                        "Bad Request",
                        "Authorization Rejected",
                        "State verification failed. Please start authorization again from AEAssist4."),
                    readCts.Token).ConfigureAwait(false);
                return (false, null, "Authorization state verification failed.");
            }

            if (query.TryGetValue("error", out var errorCode) && !string.IsNullOrWhiteSpace(errorCode))
            {
                query.TryGetValue("error_description", out var errorDesc);
                var message = !string.IsNullOrWhiteSpace(errorDesc) ? errorDesc : errorCode;
                await WriteLoopbackResponseAsync(
                    stream,
                    DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                        200,
                        "OK",
                        "Authorization Denied",
                        message),
                    readCts.Token).ConfigureAwait(false);
                return (false, null, message);
            }

            if (!query.TryGetValue("code", out var code) || string.IsNullOrWhiteSpace(code))
            {
                await WriteLoopbackResponseAsync(
                    stream,
                    DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                        400,
                        "Bad Request",
                        "Missing Authorization Code",
                        "The callback did not include an authorization code."),
                    readCts.Token).ConfigureAwait(false);
                return (false, null, "Callback did not include an authorization code.");
            }

            await WriteLoopbackResponseAsync(
                stream,
                DutyFlowRepositoryAuthProtocol.BuildLoopbackHtmlResponse(
                    200,
                    "OK",
                    "Authorization Complete",
                    "You can close this browser tab and return to AEAssist4."),
                readCts.Token).ConfigureAwait(false);
            return (true, code, null);
        }
    }

    private static async Task<string?> ReadHttpRequestLineAsync(NetworkStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[4096];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken).ConfigureAwait(false);
            if (read <= 0)
                break;

            total += read;
            var text = Encoding.ASCII.GetString(buffer, 0, total);
            var lineEnd = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (lineEnd >= 0)
                return text[..lineEnd];

            var lfEnd = text.IndexOf('\n');
            if (lfEnd >= 0)
                return text[..lfEnd];
        }

        return null;
    }

    private static async Task WriteLoopbackResponseAsync(NetworkStream stream, byte[] responseBytes, CancellationToken cancellationToken)
    {
        try
        {
            await stream.WriteAsync(responseBytes, cancellationToken).ConfigureAwait(false);
            await stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (IOException) { }
        catch (SocketException) { }
    }

    private static void StopListenerSafely(TcpListener? listener)
    {
        if (listener is null)
            return;

        try { listener.Stop(); }
        catch (SocketException) { }
        catch (ObjectDisposedException) { }
    }

    private async Task<byte[]> FetchBytesWithOptionalBearerAsync(Uri uri, string? bearerToken, CancellationToken cancellationToken)
    {
        if (!DutyFlowRepositoryUrlResolver.IsAllowedHttpUri(uri))
            throw new UnsafeRedirectException($"Disallowed URL scheme or host: '{uri}'.");

        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (!string.IsNullOrWhiteSpace(bearerToken))
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);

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

        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            var errPayload = await ReadBoundedBytesAsync(response, DutyFlowRepositoryAuthProtocol.MaxAuthPayloadBytes, cancellationToken).ConfigureAwait(false);
            DutyFlowRepositoryAuthProtocol.ParseAuthErrorPayload(
                errPayload,
                finalUri ?? uri,
                response.StatusCode,
                out var message,
                out var descriptor);
            throw new RepositoryAuthException(response.StatusCode, message, descriptor);
        }

        response.EnsureSuccessStatusCode();
        return await ReadBoundedBytesAsync(response, MaxHttpResponseBytes, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<byte[]> ReadBoundedBytesAsync(HttpResponseMessage response, int maxBytes, CancellationToken cancellationToken)
    {
        if (response.Content.Headers.ContentLength is { } len && len > maxBytes)
            throw new InvalidDataException($"HTTP response exceeds maximum allowed size ({maxBytes} bytes).");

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
            if (total > maxBytes)
                throw new InvalidDataException($"HTTP response exceeded maximum allowed size ({maxBytes} bytes).");

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }

    private void UpdateSourceAuthState(string url, Func<DutyFlowSourceAuthSnapshot, DutyFlowSourceAuthSnapshot> transform)
    {
        UpdateSnapshot(current =>
        {
            var next = new List<DutyFlowSourceSnapshot>(current.Sources.Count);
            foreach (var item in current.Sources)
            {
                if (string.Equals(item.Url, url, StringComparison.OrdinalIgnoreCase))
                {
                    var currentAuth = item.Auth ?? DutyFlowSourceAuthSnapshot.None;
                    next.Add(item with { Auth = transform(currentAuth) });
                }
                else
                {
                    next.Add(item);
                }
            }
            return current with { Sources = next };
        });
    }

    private static Uri? TryGetSourceOriginUri(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri : null;

    private static bool OpenBrowserDefault(Uri uri)
    {
        try
        {
            using var _ = Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true,
            });
            return true;
        }
        catch (Exception ex)
        {
            CoreLogger.Warning($"Failed to open authorization URL in default browser: {ex.Message}");
            return false;
        }
    }

    private sealed class RepositoryAuthException(
        HttpStatusCode statusCode,
        string message,
        DutyFlowRepositoryAuthDescriptor? descriptor)
        : UnauthorizedAccessException(message)
    {
        public HttpStatusCode StatusCode { get; } = statusCode;
        public DutyFlowRepositoryAuthDescriptor? Descriptor { get; } = descriptor;
    }
}
