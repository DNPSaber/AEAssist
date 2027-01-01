using AEAssist4.Framework.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace AEAssist4.DutyFlow.Repository;

/// <summary>
/// 第三方亲信/副本流程配置仓库的通用 OAuth PKCE 回环认证协议辅助器：
/// 负责 PKCE 挑战生成、401 认证发现解析、同源校验、回环 HTTP 请求解析/响应拼装、
/// 令牌响应解析以及独立凭据文件（<c>DutyFlowRepos/.auth.json</c>）的原子读写。
/// </summary>
internal static class DutyFlowRepositoryAuthProtocol
{
    /// <summary>受支持的浏览器回环 OAuth 认证类型标识。</summary>
    public const string LoopbackOAuthType = "oauth_loopback";

    /// <summary>回环回调路径。</summary>
    public const string CallbackPath = "/callback";

    /// <summary>独立持久化在 <c>DutyFlowRepos/</c> 下的凭据文件名。</summary>
    public const string AuthStoreFileName = ".auth.json";

    /// <summary>解析 401/403 错误体或令牌响应体的最大允许字节数（64 KiB）。</summary>
    public const int MaxAuthPayloadBytes = 64 * 1024;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>生成加密随机的 Base64Url 字符串（用于 <c>state</c> 与 PKCE <c>code_verifier</c>）。</summary>
    public static string CreateRandomBase64Url(int byteLength = 32)
    {
        Span<byte> buffer = stackalloc byte[byteLength];
        RandomNumberGenerator.Fill(buffer);
        return Base64UrlEncode(buffer);
    }

    /// <summary>按 RFC 7636 S256 规则从 <paramref name="codeVerifier"/> 计算 <c>code_challenge</c>。</summary>
    public static string ComputePkceS256Challenge(string codeVerifier)
    {
        var asciiBytes = Encoding.ASCII.GetBytes(codeVerifier);
        Span<byte> hash = stackalloc byte[32];
        SHA256.HashData(asciiBytes, hash);
        return Base64UrlEncode(hash);
    }

    /// <summary>判断两个 URI 是否严格同源（协议、主机、端口完全一致），防止 Bearer 凭据跨源泄漏。</summary>
    public static bool IsSameOrigin(Uri a, Uri b) =>
        string.Equals(a.Scheme, b.Scheme, StringComparison.OrdinalIgnoreCase)
        && string.Equals(a.Host, b.Host, StringComparison.OrdinalIgnoreCase)
        && a.Port == b.Port;

    /// <summary>构造带 PKCE 参数的浏览器授权跳转地址。</summary>
    public static Uri BuildAuthorizeBrowserUri(
        Uri authorizeUri,
        string redirectUri,
        string state,
        string codeChallenge)
    {
        var builder = new UriBuilder(authorizeUri);
        var extraQuery =
            $"redirect_uri={Uri.EscapeDataString(redirectUri)}" +
            $"&state={Uri.EscapeDataString(state)}" +
            $"&code_challenge={Uri.EscapeDataString(codeChallenge)}" +
            "&code_challenge_method=S256";

        var existing = builder.Query;
        if (string.IsNullOrEmpty(existing))
        {
            builder.Query = extraQuery;
        }
        else
        {
            builder.Query = $"{existing.TrimStart('?')}&{extraQuery}";
        }

        return builder.Uri;
    }

    /// <summary>解析 401/403 响应体中的错误文案与可选 <c>oauth_loopback</c> 认证发现描述。</summary>
    public static void ParseAuthErrorPayload(
        ReadOnlySpan<byte> body,
        Uri requestUri,
        HttpStatusCode statusCode,
        out string message,
        out DutyFlowRepositoryAuthDescriptor? descriptor)
    {
        descriptor = null;
        message = statusCode == HttpStatusCode.Unauthorized
            ? "Authorization required by repository server."
            : $"Repository access denied (HTTP {(int)statusCode}).";

        if (body.IsEmpty)
            return;

        AuthErrorEnvelope? payload;
        try
        {
            payload = JsonSerializer.Deserialize<AuthErrorEnvelope>(body, JsonOptions);
        }
        catch (JsonException)
        {
            return;
        }

        if (payload is null)
            return;

        if (!string.IsNullOrWhiteSpace(payload.Message))
            message = payload.Message.Trim();
        else if (!string.IsNullOrWhiteSpace(payload.ErrorDescription))
            message = payload.ErrorDescription.Trim();
        else if (!string.IsNullOrWhiteSpace(payload.Error))
            message = payload.Error.Trim();

        if (payload.Auth is not { } auth)
            return;

        if (!string.Equals(auth.Type?.Trim(), LoopbackOAuthType, StringComparison.OrdinalIgnoreCase))
            return;

        if (!TryResolveSameOriginEndpoint(requestUri, auth.AuthorizeUrl, out var authorizeUri)
            || !TryResolveSameOriginEndpoint(requestUri, auth.TokenUrl, out var tokenUri))
        {
            return;
        }

        Uri? refreshUri = null;
        if (!string.IsNullOrWhiteSpace(auth.RefreshUrl))
        {
            if (!TryResolveSameOriginEndpoint(requestUri, auth.RefreshUrl, out var resolvedRefresh))
                return;
            refreshUri = resolvedRefresh;
        }

        var provider = string.IsNullOrWhiteSpace(auth.Provider) ? "OAuth" : auth.Provider.Trim();
        descriptor = new DutyFlowRepositoryAuthDescriptor(
            LoopbackOAuthType,
            provider,
            authorizeUri!,
            tokenUri!,
            refreshUri);
    }

    /// <summary>尝试将持久化凭据中的端点字符串还原为同源认证描述。</summary>
    public static DutyFlowRepositoryAuthDescriptor? TryRestoreDescriptor(
        DutyFlowSourceAuthCredential credential,
        Uri? originUri)
    {
        if (originUri is null
            || !TryResolveSameOriginEndpoint(originUri, credential.AuthorizeUrl, out var authorizeUri)
            || !TryResolveSameOriginEndpoint(originUri, credential.TokenUrl, out var tokenUri))
        {
            return null;
        }

        Uri? refreshUri = null;
        if (!string.IsNullOrWhiteSpace(credential.RefreshUrl)
            && TryResolveSameOriginEndpoint(originUri, credential.RefreshUrl, out var resolvedRefresh))
        {
            refreshUri = resolvedRefresh;
        }

        var provider = string.IsNullOrWhiteSpace(credential.Provider) ? "OAuth" : credential.Provider.Trim();
        return new DutyFlowRepositoryAuthDescriptor(
            LoopbackOAuthType,
            provider,
            authorizeUri!,
            tokenUri!,
            refreshUri);
    }

    /// <summary>解析令牌端点或刷新端点返回的 JSON 凭据。</summary>
    public static bool TryParseTokenResponse(
        ReadOnlySpan<byte> body,
        DateTimeOffset nowUtc,
        out ParsedTokenPayload? parsed,
        out string? error)
    {
        parsed = null;
        if (body.IsEmpty)
        {
            error = "Empty token response.";
            return false;
        }

        TokenResponsePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<TokenResponsePayload>(body, JsonOptions);
        }
        catch (JsonException ex)
        {
            error = $"Invalid token response JSON: {ex.Message}";
            return false;
        }

        if (payload is null)
        {
            error = "Token response must be a JSON object.";
            return false;
        }
        if (string.IsNullOrWhiteSpace(payload.AccessToken))
        {
            error = !string.IsNullOrWhiteSpace(payload.Message)
                ? payload.Message.Trim()
                : !string.IsNullOrWhiteSpace(payload.ErrorDescription)
                    ? payload.ErrorDescription.Trim()
                    : !string.IsNullOrWhiteSpace(payload.Error)
                        ? payload.Error.Trim()
                        : "Token response did not include an access_token.";
            return false;
        }

        DateTimeOffset? expiresAt = null;
        if (payload.ExpiresIn is > 0)
            expiresAt = nowUtc.AddSeconds(Math.Min(payload.ExpiresIn.Value, 365L * 24 * 3600));

        parsed = new ParsedTokenPayload(
            payload.AccessToken.Trim(),
            string.IsNullOrWhiteSpace(payload.RefreshToken) ? null : payload.RefreshToken.Trim(),
            expiresAt,
            string.IsNullOrWhiteSpace(payload.AccountLabel) ? null : payload.AccountLabel.Trim());
        error = null;
        return true;
    }

    /// <summary>解析回环 HTTP 请求首行并提取路径与查询参数。</summary>
    public static bool TryParseLoopbackRequestLine(
        string requestLine,
        out string method,
        out string path,
        out Dictionary<string, string> query)
    {
        method = string.Empty;
        path = string.Empty;
        query = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (string.IsNullOrWhiteSpace(requestLine))
            return false;

        var parts = requestLine.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length < 2)
            return false;

        method = parts[0].Trim();
        var rawTarget = parts[1].Trim();
        var qIndex = rawTarget.IndexOf('?');
        if (qIndex < 0)
        {
            path = rawTarget;
            return true;
        }

        path = rawTarget[..qIndex];
        var querySpan = rawTarget[(qIndex + 1)..];
        foreach (var pair in querySpan.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = pair.IndexOf('=');
            if (eq < 0)
            {
                var k = Uri.UnescapeDataString(pair.Replace('+', ' '));
                if (!string.IsNullOrEmpty(k))
                    query[k] = string.Empty;
            }
            else
            {
                var k = Uri.UnescapeDataString(pair[..eq].Replace('+', ' '));
                var v = Uri.UnescapeDataString(pair[(eq + 1)..].Replace('+', ' '));
                if (!string.IsNullOrEmpty(k))
                    query[k] = v;
            }
        }

        return true;
    }

    /// <summary>使用恒定时间比较校验回环 <c>state</c>，防止 CSRF 伪造回调。</summary>
    public static bool FixedTimeEquals(string expected, string? actual)
    {
        if (actual is null)
            return false;

        var a = Encoding.UTF8.GetBytes(expected);
        var b = Encoding.UTF8.GetBytes(actual);
        return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
    }

    /// <summary>构造发送给本地浏览器的简单 HTTP HTML 响应报文。</summary>
    public static byte[] BuildLoopbackHtmlResponse(int statusCode, string reasonPhrase, string title, string detail)
    {
        var safeTitle = WebUtility.HtmlEncode(title);
        var safeDetail = WebUtility.HtmlEncode(detail);
        var body =
            "<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"utf-8\">" +
            $"<title>{safeTitle}</title>" +
            "<style>body{font-family:system-ui,-apple-system,sans-serif;background:#11141a;color:#e8edf5;display:flex;align-items:center;justify-content:center;min-height:100vh;margin:0;}" +
            ".card{background:#1b202b;border:1px solid #2c3547;border-radius:12px;padding:28px 32px;max-width:460px;box-shadow:0 12px 32px rgba(0,0,0,.35);}" +
            "h1{margin:0 0 12px;font-size:20px;}p{margin:0;color:#b2bfd4;line-height:1.5;}</style></head>" +
            $"<body><div class=\"card\"><h1>{safeTitle}</h1><p>{safeDetail}</p></div></body></html>";
        var bodyBytes = Encoding.UTF8.GetBytes(body);
        var header =
            $"HTTP/1.1 {statusCode} {reasonPhrase}\r\n" +
            "Content-Type: text/html; charset=utf-8\r\n" +
            $"Content-Length: {bodyBytes.Length}\r\n" +
            "Cache-Control: no-store\r\n" +
            "Connection: close\r\n\r\n";
        var headerBytes = Encoding.ASCII.GetBytes(header);
        var result = new byte[headerBytes.Length + bodyBytes.Length];
        Buffer.BlockCopy(headerBytes, 0, result, 0, headerBytes.Length);
        Buffer.BlockCopy(bodyBytes, 0, result, headerBytes.Length, bodyBytes.Length);
        return result;
    }

    /// <summary>从 <c>DutyFlowRepos/.auth.json</c> 加载已保存的仓库源凭据（损坏或缺失时安全返回空表）。</summary>
    public static Dictionary<string, DutyFlowSourceAuthCredential> LoadCredentials(string reposRootDirectory)
    {
        var result = new Dictionary<string, DutyFlowSourceAuthCredential>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(reposRootDirectory))
            return result;

        var path = Path.Combine(reposRootDirectory, AuthStoreFileName);
        if (!File.Exists(path))
            return result;

        try
        {
            var json = File.ReadAllText(path, Encoding.UTF8);
            var store = JsonSerializer.Deserialize<AuthStoreFile>(json, JsonOptions);
            if (store?.SchemaVersion != 1 || store.Sources is null)
                return result;

            foreach (var (url, cred) in store.Sources)
            {
                if (string.IsNullOrWhiteSpace(url) || cred is null || string.IsNullOrWhiteSpace(cred.AccessToken))
                    continue;
                result[url.Trim()] = cred;
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            BoundaryDiagnostics.Record(ex);
        }

        return result;
    }

    /// <summary>将仓库源凭据原子写入 <c>DutyFlowRepos/.auth.json</c>（为空时清理旧文件）。</summary>
    public static void SaveCredentials(
        string reposRootDirectory,
        IReadOnlyDictionary<string, DutyFlowSourceAuthCredential> credentials)
    {
        if (string.IsNullOrWhiteSpace(reposRootDirectory))
            return;

        var path = Path.Combine(reposRootDirectory, AuthStoreFileName);
        if (credentials.Count == 0)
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
            return;
        }

        Directory.CreateDirectory(reposRootDirectory);
        var payload = new AuthStoreFile
        {
            SchemaVersion = 1,
            Sources = new Dictionary<string, DutyFlowSourceAuthCredential>(credentials, StringComparer.OrdinalIgnoreCase),
        };
        var json = JsonSerializer.Serialize(payload, JsonOptions);
        var tempPath = $"{path}.tmp.{Guid.NewGuid():N}";
        try
        {
            File.WriteAllText(tempPath, json, Encoding.UTF8);
            File.Move(tempPath, path, overwrite: true);
        }
        finally
        {
            try
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
            catch (IOException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
            catch (UnauthorizedAccessException boundaryError) { BoundaryDiagnostics.Record(boundaryError); }
        }
    }

    private static bool TryResolveSameOriginEndpoint(Uri baseUri, string? rawEndpoint, out Uri? resolved)
    {
        resolved = null;
        if (string.IsNullOrWhiteSpace(rawEndpoint))
            return false;

        var trimmed = rawEndpoint.Trim();
        Uri candidate;
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var abs))
        {
            candidate = abs;
        }
        else if (!Uri.TryCreate(baseUri, trimmed, out candidate!))
        {
            return false;
        }

        if (!DutyFlowRepositoryUrlResolver.IsAllowedHttpUri(candidate))
            return false;

        if (!IsSameOrigin(baseUri, candidate))
            return false;

        resolved = candidate;
        return true;
    }

    private static string Base64UrlEncode(ReadOnlySpan<byte> bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    internal sealed record ParsedTokenPayload(
        string AccessToken,
        string? RefreshToken,
        DateTimeOffset? ExpiresAtUtc,
        string? AccountLabel);

    private sealed class AuthErrorEnvelope
    {
        [JsonPropertyName("error")]
        public string? Error { get; init; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; init; }

        [JsonPropertyName("message")]
        public string? Message { get; init; }

        [JsonPropertyName("auth")]
        public AuthDescriptorJson? Auth { get; init; }
    }

    private sealed class AuthDescriptorJson
    {
        [JsonPropertyName("type")]
        public string? Type { get; init; }

        [JsonPropertyName("provider")]
        public string? Provider { get; init; }

        [JsonPropertyName("authorizeUrl")]
        public string? AuthorizeUrl { get; init; }

        [JsonPropertyName("tokenUrl")]
        public string? TokenUrl { get; init; }

        [JsonPropertyName("refreshUrl")]
        public string? RefreshUrl { get; init; }
    }

    private sealed class TokenResponsePayload
    {
        [JsonPropertyName("access_token")]
        public string? AccessToken { get; init; }

        [JsonPropertyName("refresh_token")]
        public string? RefreshToken { get; init; }

        [JsonPropertyName("expires_in")]
        public long? ExpiresIn { get; init; }

        [JsonPropertyName("account_label")]
        public string? AccountLabel { get; init; }

        [JsonPropertyName("error")]
        public string? Error { get; init; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; init; }

        [JsonPropertyName("message")]
        public string? Message { get; init; }
    }

    private sealed class AuthStoreFile
    {
        [JsonPropertyName("schemaVersion")]
        public int SchemaVersion { get; init; }

        [JsonPropertyName("sources")]
        public Dictionary<string, DutyFlowSourceAuthCredential>? Sources { get; init; }
    }
}
