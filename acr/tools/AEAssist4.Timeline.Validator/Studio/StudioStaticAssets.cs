using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;

namespace AEAssist4.Timeline.Validator.Studio;

/// <summary>
/// Timeline Studio 内嵌前端静态资源投递器：
/// 将模块化嵌入的 HTML/CSS/JS 资源按路径懒加载并缓存字节与 SHA-256 <c>ETag</c>，支持 <c>If-None-Match</c> 304 响应与零外部依赖本地投递。
/// </summary>
internal static class StudioStaticAssets
{
    private const string ResourcePrefix = "AEAssist4.Timeline.Validator.Studio.";

    private static readonly IReadOnlyDictionary<string, AssetDescriptor> RouteMap =
        new Dictionary<string, AssetDescriptor>(StringComparer.OrdinalIgnoreCase)
        {
            ["/"] = new("index.html", "text/html; charset=utf-8"),
            ["/assets/studio.css"] = new("studio.css", "text/css; charset=utf-8"),
            ["/assets/studio-i18n.js"] = new("studio-i18n.js", "application/javascript; charset=utf-8"),
            ["/assets/studio-gantt.js"] = new("studio-gantt.js", "application/javascript; charset=utf-8"),
            ["/assets/studio-inspector.js"] = new("studio-inspector.js", "application/javascript; charset=utf-8"),
            ["/assets/studio-app.js"] = new("studio-app.js", "application/javascript; charset=utf-8"),
        };

    private static readonly ConcurrentDictionary<string, CachedAsset> AssetCache = new(StringComparer.Ordinal);

    /// <summary>若请求路径命中内置前端静态资源，则附带 <c>ETag</c> 写出（或返回 <c>304 Not Modified</c>）并返回 <c>true</c>。</summary>
    public static async Task<bool> TryServeAsync(
        HttpListenerRequest request,
        HttpListenerResponse response,
        string path,
        string? sessionAuthToken = null,
        string? defaultLang = null,
        string? langSource = null)
    {
        if (!RouteMap.TryGetValue(path, out var desc))
            return false;

        var cached = AssetCache.GetOrAdd(desc.LogicalFileName, static (fileName, assetDesc) => LoadAsset(fileName, assetDesc), desc);
        if (string.Equals(path, "/", StringComparison.Ordinal))
            cached = InjectSessionMetadata(cached, sessionAuthToken, defaultLang, langSource);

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

    private static CachedAsset InjectSessionMetadata(
        CachedAsset baseHtml,
        string? token,
        string? defaultLang,
        string? langSource)
    {
        var html = Encoding.UTF8.GetString(baseHtml.Bytes);
        var effectiveLang = string.IsNullOrWhiteSpace(defaultLang) ? "en" : defaultLang;
        var effectiveSource = string.IsNullOrWhiteSpace(langSource) ? "os" : langSource;

        // 重写 <html lang="..."> 避免首帧语言属性错位。
        var htmlTagStart = html.IndexOf("<html", StringComparison.OrdinalIgnoreCase);
        if (htmlTagStart >= 0)
        {
            var htmlTagEnd = html.IndexOf('>', htmlTagStart);
            if (htmlTagEnd > htmlTagStart)
            {
                var openTag = html[htmlTagStart..htmlTagEnd];
                var langAttrIdx = openTag.IndexOf("lang=\"", StringComparison.OrdinalIgnoreCase);
                if (langAttrIdx >= 0)
                {
                    var valStart = langAttrIdx + "lang=\"".Length;
                    var valEnd = openTag.IndexOf('"', valStart);
                    if (valEnd > valStart)
                    {
                        var replacedTag = string.Concat(
                            openTag.AsSpan(0, valStart),
                            WebUtility.HtmlEncode(effectiveLang),
                            openTag.AsSpan(valEnd));
                        html = string.Concat(html.AsSpan(0, htmlTagStart), replacedTag, html.AsSpan(htmlTagEnd));
                    }
                }
            }
        }

        var metaSb = new StringBuilder();
        if (!string.IsNullOrEmpty(token))
            metaSb.Append($"<meta name=\"ae-studio-token\" content=\"{WebUtility.HtmlEncode(token)}\" />\n");
        metaSb.Append($"<meta name=\"ae-studio-lang\" content=\"{WebUtility.HtmlEncode(effectiveLang)}\" />\n");
        metaSb.Append($"<meta name=\"ae-studio-lang-source\" content=\"{WebUtility.HtmlEncode(effectiveSource)}\" />\n");
        metaSb.Append("</head>");

        var metaBlock = metaSb.ToString();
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
            ?? throw new InvalidOperationException($"Embedded Studio asset resource '{fullResourceName}' not found.");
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
            {
                return true;
            }
        }

        return false;
    }

    private sealed record AssetDescriptor(string LogicalFileName, string ContentType);
    private sealed record CachedAsset(byte[] Bytes, string ContentType, string ETag);
}
