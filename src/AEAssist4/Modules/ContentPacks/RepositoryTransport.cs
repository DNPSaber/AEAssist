using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using AEAssist4.Framework.Async;

namespace AEAssist4.ContentPacks;

// Redirects are handled here so access tokens cannot follow a download to a different origin.
internal sealed class RepositoryTransport : IDisposable
{
    private const int MaxRedirects = 5;
    private const int CopyBufferSize = 64 * 1024;
    private readonly HttpClient _http;
    private readonly bool _allowLoopback;
    private readonly bool _usingDefaultHandler;

    internal RepositoryTransport(HttpMessageHandler? handler, bool allowLoopback, TimeSpan timeout)
    {
        _allowLoopback = allowLoopback;
        _usingDefaultHandler = handler is null;
        _http = new HttpClient(handler ?? new SocketsHttpHandler
        {
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            AllowAutoRedirect = false,
            UseCookies = false,
        }) { Timeout = timeout };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("AEAssist4/1.0");
        _http.DefaultRequestHeaders.Accept.ParseAdd("application/json, application/zip, application/octet-stream, */*");
    }

    public void Dispose() => _http.Dispose();

    internal async ContextFreeTask<HttpResponseMessage> SendAuthorizationAsync(HttpRequestMessage request, CancellationToken token)
    {
        var uri = request.RequestUri ?? throw new RepositoryEndpointException("Missing authorization endpoint.");
        await ValidateEndpointAsync(uri, uri, uri.IsLoopback, false, token);
        var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
        if (!IsRedirectStatus(response.StatusCode))
            return response;
        response.Dispose();
        throw new RepositoryEndpointException("Authorization endpoint redirects are not supported.");
    }

    internal async ContextFreeTask<HttpResponseMessage> GetAsync(Uri originUri, string? etag, CancellationToken token, string? bearer = null)
    {
        var originIsLoopback = originUri.IsLoopback;
        var currentUri = originUri;

        for (var hop = 0; hop <= MaxRedirects; hop++)
        {
            await ValidateEndpointAsync(currentUri, originUri, originIsLoopback, isRedirect: hop > 0, token);

            using var request = new HttpRequestMessage(HttpMethod.Get, currentUri);
            if (!string.IsNullOrWhiteSpace(etag) && hop == 0)
            {
                if (EntityTagHeaderValue.TryParse(etag, out var parsedEtag))
                    request.Headers.IfNoneMatch.Add(parsedEtag);
            }

            if (!string.IsNullOrEmpty(bearer))
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);

            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.RequestMessage?.RequestUri is { } finalUri && finalUri != currentUri)
            {
                response.Dispose();
                throw new RepositoryEndpointException(currentUri.Scheme == Uri.UriSchemeHttps && finalUri.Scheme != Uri.UriSchemeHttps
                    ? "Blocked unsafe redirect downgrade."
                    : "Unexpected redirect outside the repository transport.");
            }
            response.RequestMessage ??= request;
            if (!IsRedirectStatus(response.StatusCode))
                return response;

            var location = response.Headers.Location;
            response.Dispose();

            if (location is null)
                throw new HttpRequestException($"redirect ({(int)response.StatusCode}) missing Location header");

            if (hop == MaxRedirects)
                throw new HttpRequestException($"exceeded maximum redirect limit ({MaxRedirects})");

            var next = location.IsAbsoluteUri ? location : new Uri(currentUri, location);
            if (!SameOrigin(currentUri, next))
                bearer = null;
            currentUri = next;
        }

        throw new HttpRequestException($"exceeded maximum redirect limit ({MaxRedirects})");
    }

    internal static bool SameOrigin(Uri first, Uri second) =>
        first.Scheme == second.Scheme && first.Port == second.Port &&
        string.Equals(first.IdnHost, second.IdnHost, StringComparison.OrdinalIgnoreCase);

    private async ContextFreeTask ValidateEndpointAsync(Uri targetUri, Uri originUri, bool originIsLoopback, bool isRedirect, CancellationToken token)
    {
        if (targetUri.UserInfo.Length > 0)
            throw new RepositoryEndpointException("Credentials in repository URLs are not supported.");
        if (targetUri.Scheme != Uri.UriSchemeHttps && targetUri.Scheme != Uri.UriSchemeHttp)
            throw new RepositoryEndpointException($"{(isRedirect ? "redirect to " : string.Empty)}unsupported scheme '{targetUri.Scheme}' rejected");

        if (isRedirect && originUri.Scheme == Uri.UriSchemeHttps && targetUri.Scheme == Uri.UriSchemeHttp)
            throw new RepositoryEndpointException("HTTPS to HTTP downgrade redirect rejected");

        if (targetUri.Scheme == Uri.UriSchemeHttp && !(_allowLoopback && targetUri.IsLoopback))
            throw new RepositoryEndpointException($"{(isRedirect ? "redirect to " : string.Empty)}insecure HTTP endpoint rejected");

        var enforcePublicTarget = !(_allowLoopback && originIsLoopback && targetUri.IsLoopback);
        if (enforcePublicTarget)
        {
            var label = isRedirect ? "redirect to " : string.Empty;
            if (IsDisallowedHostname(targetUri.DnsSafeHost))
                throw new RepositoryEndpointException($"{label}loopback host '{targetUri.DnsSafeHost}' rejected");

            if (IPAddress.TryParse(targetUri.DnsSafeHost, out var literalIp))
            {
                if (IsPrivateOrLoopbackAddress(literalIp))
                    throw new RepositoryEndpointException($"{label}private or loopback IP '{literalIp}' rejected");
            }
            else if (_usingDefaultHandler)
            {
                var addresses = await Dns.GetHostAddressesAsync(targetUri.DnsSafeHost, token).ConfigureAwait(false);
                foreach (var address in addresses)
                {
                    if (IsPrivateOrLoopbackAddress(address))
                        throw new RepositoryEndpointException($"{(isRedirect ? "redirect " : string.Empty)}host '{targetUri.DnsSafeHost}' resolves to private or loopback IP '{address}'");
                }
            }
        }
    }

    internal bool TryParseAllowedInitialUri(string? rawUrl, out Uri uri, out string? error)
    {
        uri = null!;
        if (string.IsNullOrWhiteSpace(rawUrl))
        {
            error = "URL is empty";
            return false;
        }

        if (!Uri.TryCreate(rawUrl.Trim(), UriKind.Absolute, out var parsed) || parsed is null)
        {
            error = "invalid URL format";
            return false;
        }

        if (parsed.UserInfo.Length > 0)
        {
            error = "Credentials in repository URLs are not supported.";
            return false;
        }

        if (!(_allowLoopback && parsed.IsLoopback)
            && (parsed.IsLoopback || IsDisallowedHostname(parsed.DnsSafeHost)
                || IPAddress.TryParse(parsed.DnsSafeHost, out var address) && IsPrivateOrLoopbackAddress(address)))
        {
            error = "Private or loopback repository address rejected.";
            return false;
        }

        if (parsed.Scheme == Uri.UriSchemeHttps)
        {
            uri = parsed;
            error = null;
            return true;
        }

        if (_allowLoopback && parsed.Scheme == Uri.UriSchemeHttp && parsed.IsLoopback)
        {
            uri = parsed;
            error = null;
            return true;
        }

        error = "only HTTPS URLs are allowed";
        return false;
    }

    private static bool IsRedirectStatus(HttpStatusCode statusCode) => statusCode is
        HttpStatusCode.MovedPermanently or
        HttpStatusCode.Found or
        HttpStatusCode.SeeOther or
        HttpStatusCode.TemporaryRedirect or
        HttpStatusCode.PermanentRedirect;

    private static bool IsDisallowedHostname(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
            return true;
        return host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPrivateOrLoopbackAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return true;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            Span<byte> b = stackalloc byte[4];
            address.TryWriteBytes(b, out _);
            return b[0] == 0
                   || b[0] == 10
                   || b[0] == 127
                   || (b[0] == 169 && b[1] == 254)
                   || (b[0] == 172 && b[1] is >= 16 and <= 31)
                   || (b[0] == 192 && b[1] == 168)
                   || b[0] >= 224;
        }

        if (address.AddressFamily == AddressFamily.InterNetworkV6)
        {
            if (address.Equals(IPAddress.IPv6None) || address.IsIPv6LinkLocal || address.IsIPv6Multicast || address.IsIPv6SiteLocal)
                return true;

            Span<byte> b = stackalloc byte[16];
            address.TryWriteBytes(b, out _);
            // fc00::/7 Unique Local Addresses
            return (b[0] & 0xFE) == 0xFC;
        }

        return false;
    }

    internal static async ContextFreeTask<byte[]> ReadBoundedBytesAsync(HttpContent content, long maxBytes, CancellationToken token)
    {
        if (content.Headers.ContentLength > maxBytes)
            throw new InvalidDataException($"response exceeded max allowed size ({maxBytes} bytes)");
        var src = await content.ReadAsStreamAsync(token).ConfigureAwait(false);
        await using var _srcScope = src.ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buffer = new byte[CopyBufferSize];
        long total = 0;

        while (true)
        {
            var read = await src.ReadAsync(buffer, token).ConfigureAwait(false);
            if (read <= 0)
                break;

            total += read;
            if (total > maxBytes)
                throw new InvalidDataException($"response exceeded max allowed size ({maxBytes} bytes)");

            ms.Write(buffer, 0, read);
        }

        return ms.ToArray();
    }
}
