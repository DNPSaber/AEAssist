using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AEAssist4.Studio;

/// <summary>
/// Trust Studio 内嵌前端静态资源投递器：
/// 将嵌入程序集的零依赖 HTML/CSS/JS 资源按路由懒加载并缓存 <c>ETag</c>，并在投递首页时注入会话 CSRF 令牌与默认语言元数据。
/// </summary>
[SuppressMessage(
    "AEAssist4",
    "AEAS0010",
    Justification = "Offline local HTTP studio server uses standard async stream I/O.")]
[SuppressMessage(
    "AEAssist4",
    "AEAS0011",
    Justification = "Offline local HTTP studio server caches immutable embedded static asset bytes across requests.")]
internal static class StudioStaticAssets
{
    private const string ResourcePrefix = "AEAssist4.Studio.StudioAssets.";

    private static readonly IReadOnlyDictionary<string, AssetDescriptor> RouteMap = CreateRoutes();

    private static Dictionary<string, AssetDescriptor> CreateRoutes()
    {
        var routes = new Dictionary<string, AssetDescriptor>(StringComparer.OrdinalIgnoreCase)
        {
            ["/"] = new("index.html", "text/html; charset=utf-8"),
            ["/assets/studio.css"] = new("studio.css", "text/css; charset=utf-8"),
        };
        foreach (var name in typeof(StudioStaticAssets).Assembly.GetManifestResourceNames())
        {
            if (!name.StartsWith(ResourcePrefix + "studio-", StringComparison.Ordinal) ||
                !name.EndsWith(".js", StringComparison.Ordinal))
                continue;
            var file = name[ResourcePrefix.Length..];
            routes.Add("/assets/" + file, new(file, "application/javascript; charset=utf-8"));
        }
        return routes;
    }

    private static readonly ConcurrentDictionary<string, CachedAsset> AssetCache = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<(string Token, string Lang), CachedAsset> IndexHtmlCache = new();

    /// <summary>若请求命中内置静态资源路由则写出响应（支持 304 ETag 协商）并返回 <c>true</c>。</summary>
    public static async Task<bool> TryServeAsync(
        HttpListenerRequest request,
        HttpListenerResponse response,
        string path,
        string sessionAuthToken,
        string defaultLang)
    {
        if (!RouteMap.TryGetValue(path, out var desc))
            return false;

        var cached = AssetCache.GetOrAdd(desc.LogicalFileName, static (fileName, assetDesc) => LoadAsset(fileName, assetDesc), desc);
        if (string.Equals(path, "/", StringComparison.Ordinal))
        {
            var effectiveLang = string.IsNullOrWhiteSpace(defaultLang) ? "zh-CN" : defaultLang;
            // 避免无界缓存：单个 Studio 进程通常只有 1 个 token + 1..2 个 lang。
            if (IndexHtmlCache.Count > 16)
                IndexHtmlCache.Clear();
            cached = IndexHtmlCache.GetOrAdd(
                (sessionAuthToken, effectiveLang),
                static (key, baseHtml) => InjectSessionMetadata(baseHtml, key.Token, key.Lang),
                cached);
        }

        response.Headers["Cache-Control"] = string.Equals(path, "/", StringComparison.Ordinal) ? "no-store" : "no-cache";
        response.Headers["ETag"] = cached.ETag;

        var ifNoneMatch = request.Headers["If-None-Match"];
        if (MatchesETag(ifNoneMatch, cached.ETag))
        {
            response.StatusCode = (int)HttpStatusCode.NotModified;
            return true;
        }

        response.StatusCode = (int)HttpStatusCode.OK;
        response.ContentType = cached.ContentType;
        response.ContentLength64 = cached.Bytes.Length;
        await response.OutputStream.WriteAsync(cached.Bytes).ConfigureAwait(false);
        return true;
    }

    private static CachedAsset InjectSessionMetadata(CachedAsset baseHtml, string token, string defaultLang)
    {
        var html = Encoding.UTF8.GetString(baseHtml.Bytes);
        var effectiveLang = string.IsNullOrWhiteSpace(defaultLang) ? "zh-CN" : defaultLang;
        var metaBlock =
            $"<meta name=\"ae-studio-token\" content=\"{WebUtility.HtmlEncode(token)}\" />\n" +
            $"<meta name=\"ae-studio-lang\" content=\"{WebUtility.HtmlEncode(effectiveLang)}\" />\n" +
            "</head>";

        var idx = html.IndexOf("</head>", StringComparison.OrdinalIgnoreCase);
        var injected = idx >= 0
            ? string.Concat(html.AsSpan(0, idx), metaBlock, html.AsSpan(idx + "</head>".Length))
            : metaBlock + html;

        var bytes = Encoding.UTF8.GetBytes(injected);
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(bytes))[..16]}\"";
        return new CachedAsset(bytes, baseHtml.ContentType, etag);
    }

    private static CachedAsset LoadAsset(string fileName, AssetDescriptor desc)
    {
        var fullResourceName = ResourcePrefix + fileName;
        var asm = typeof(StudioStaticAssets).Assembly;
        using var stream = asm.GetManifestResourceStream(fullResourceName)
            ?? throw new InvalidOperationException($"Embedded Trust Studio asset resource '{fullResourceName}' not found.");
        using var ms = new MemoryStream();
        stream.CopyTo(ms);
        var bytes = ms.ToArray();
        var etag = $"\"{Convert.ToHexString(SHA256.HashData(bytes))[..16]}\"";
        return new CachedAsset(bytes, desc.ContentType, etag);
    }

    private static bool MatchesETag(string? ifNoneMatch, string currentETag)
    {
        if (string.IsNullOrWhiteSpace(ifNoneMatch))
            return false;

        foreach (var rawTag in ifNoneMatch.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            if (rawTag == "*" || string.Equals(rawTag, currentETag, StringComparison.Ordinal))
                return true;
            if (rawTag.StartsWith("W/", StringComparison.OrdinalIgnoreCase)
                && string.Equals(rawTag[2..], currentETag, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private sealed record AssetDescriptor(string LogicalFileName, string ContentType);
    private sealed record CachedAsset(byte[] Bytes, string ContentType, string ETag);
}
