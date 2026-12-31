namespace AEAssist4.ContentPacks;

/// <summary>
/// 第三方配置仓库与来源分组的友好显示名称解析器：
/// 按「显式自定义备注名 → 已探查清单名称 → URL 干净短名 → 主机名回退」优先级生成可读标题，
/// 并提供页签截断与完整悬停提示文案构造，避免在页签或树节点标题中直接暴露原始长 URL。
/// </summary>
internal static class RepositoryDisplayNameResolver
{
    /// <summary>页签与徽章默认最大可见字符数（超出时末尾追加省略号）。</summary>
    public const int DefaultMaxTabLabelLength = 24;

    private const char EllipsisChar = '\u2026';

    private static readonly HashSet<string> GenericPathSegments = new(StringComparer.OrdinalIgnoreCase)
    {
        "repos",
        "repo",
        "raw",
        "main",
        "master",
        "blob",
        "tree",
        "releases",
        "download",
        "latest",
        "api",
        "v1",
        "v2",
        "v3",
        "v4",
        "v5",
        "refs",
        "heads",
        "tags",
    };

    private static readonly string[] ManifestFileNames =
    [
        "trust-repo.json",
        "index.json",
        "pack-index.json",
        "manifest.json",
        "repo.json",
    ];

    /// <summary>判断文本是否为裸 <c>http://</c> 或 <c>https://</c> 地址。</summary>
    public static bool IsRawUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return false;

        var span = value.AsSpan().Trim();
        return span.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || span.StartsWith("https://", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 按确定优先级解析仓库或配置来源的友好显示名称：
    /// <list type="number">
    ///   <item>显式自定义备注名（非空且非裸 <c>http://</c>/<c>https://</c> URL）。</item>
    ///   <item>已探查清单声明的友好名称（非空且非裸 URL）。</item>
    ///   <item>由仓库地址提炼的干净短名（或主机名回退）。</item>
    ///   <item>调用方提供的非裸 URL 回退名或原始地址。</item>
    /// </list>
    /// </summary>
    public static string Resolve(string? customLabel, string? manifestName, string? url, string? fallback = null)
    {
        if (!string.IsNullOrWhiteSpace(customLabel))
        {
            var trimmedLabel = customLabel.Trim();
            if (!IsRawUrl(trimmedLabel))
                return trimmedLabel;
        }

        if (!string.IsNullOrWhiteSpace(manifestName))
        {
            var trimmedManifest = manifestName.Trim();
            if (!IsRawUrl(trimmedManifest))
                return trimmedManifest;
        }

        var slug = DeriveSlugFromUrl(url);
        if (!string.IsNullOrEmpty(slug))
            return slug;

        if (!string.IsNullOrWhiteSpace(fallback))
        {
            var trimmedFallback = fallback.Trim();
            if (!IsRawUrl(trimmedFallback))
                return trimmedFallback;
        }

        if (!string.IsNullOrWhiteSpace(url))
            return url.Trim();

        return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
    }

    /// <summary>从内部来源标识（如 <c>repo:&lt;url&gt;</c>、<c>pkg:&lt;id&gt;</c>、<c>pack:&lt;id&gt;</c>）解析友好显示名称。</summary>
    public static string ResolveFromSourceId(string? sourceId, string? fallback = null)
    {
        if (string.IsNullOrWhiteSpace(sourceId))
            return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();

        var trimmed = sourceId.Trim();
        if (trimmed.StartsWith("repo:", StringComparison.OrdinalIgnoreCase))
            return Resolve(customLabel: null, manifestName: null, url: trimmed[5..], fallback: fallback);

        if (trimmed.StartsWith("pkg:", StringComparison.OrdinalIgnoreCase))
            return Resolve(customLabel: null, manifestName: null, url: null, fallback: trimmed[4..]);

        if (trimmed.StartsWith("pack:", StringComparison.OrdinalIgnoreCase))
            return Resolve(customLabel: null, manifestName: null, url: null, fallback: trimmed[5..]);

        if (IsRawUrl(trimmed))
            return Resolve(customLabel: null, manifestName: null, url: trimmed, fallback: fallback);

        return trimmed;
    }

    /// <summary>从仓库或清单 URL 提取可读仓库/目录短名；若路径无有效片段则回退至不含端口的主机名。</summary>
    public static string DeriveSlugFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        var trimmed = url.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
            return string.Empty;

        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            return string.Empty;
        }

        var rawSegments = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        var segments = new List<string>(rawSegments.Length);
        for (var i = 0; i < rawSegments.Length; i++)
        {
            var unescaped = Uri.UnescapeDataString(rawSegments[i]).Trim();
            if (unescaped.Length > 0)
                segments.Add(unescaped);
        }

        if (TryExtractGitHostSlug(uri.Host, segments, out var gitSlug))
            return gitSlug;

        // 剥离尾部清单或归档文件名（trust-repo.json、index.json、pack-index.json、*.json、*.zip 等）。
        var end = segments.Count;
        while (end > 0 && IsManifestOrArchiveFile(segments[end - 1]))
            end--;

        // 自后向前跳过常见容器/分支/发布占位段，选取最有意义的目录/仓库名。
        for (var i = end - 1; i >= 0; i--)
        {
            var candidate = StripGitSuffix(segments[i]);
            if (candidate.Length == 0 || IsManifestOrArchiveFile(candidate) || GenericPathSegments.Contains(candidate))
                continue;

            return candidate;
        }

        return string.IsNullOrWhiteSpace(uri.Host) ? string.Empty : uri.Host;
    }

    /// <summary>按最大字符数优雅截断过长显示名，超出时以单个省略号（<c>…</c>）结尾。</summary>
    public static string Truncate(string? value, int maxLength = DefaultMaxTabLabelLength)
    {
        if (string.IsNullOrWhiteSpace(value) || maxLength <= 0)
            return string.Empty;

        var trimmed = value.Trim();
        if (trimmed.Length <= maxLength)
            return trimmed;

        if (maxLength == 1)
            return EllipsisChar.ToString();

        var cut = maxLength - 1;
        if (cut > 0 && char.IsHighSurrogate(trimmed[cut - 1]))
            cut--;

        var prefix = trimmed[..cut].TrimEnd();
        return prefix.Length == 0
            ? EllipsisChar.ToString()
            : string.Concat(prefix, EllipsisChar);
    }

    /// <summary>
    /// 构造页签或来源徽章的悬停说明文案：包含原始地址时展示完整名称与地址；
    /// 否则仅在显示名发生截断时返回完整名称，避免冗余提示。
    /// </summary>
    public static string? BuildTooltip(string? fullDisplayName, string? displayedLabel, string? url)
    {
        var full = string.IsNullOrWhiteSpace(fullDisplayName) ? string.Empty : fullDisplayName.Trim();
        var shown = string.IsNullOrWhiteSpace(displayedLabel) ? string.Empty : displayedLabel.Trim();
        var rawUrl = string.IsNullOrWhiteSpace(url) ? string.Empty : url.Trim();

        if (rawUrl.Length > 0)
        {
            if (full.Length > 0 && !string.Equals(full, rawUrl, StringComparison.OrdinalIgnoreCase))
                return $"{full}\n{rawUrl}";
            return rawUrl;
        }

        if (full.Length > 0 && !string.Equals(full, shown, StringComparison.Ordinal))
            return full;

        return null;
    }

    private static bool TryExtractGitHostSlug(string host, List<string> segments, out string slug)
    {
        slug = string.Empty;
        if (segments.Count < 2)
            return false;

        int ownerIdx;
        int repoIdx;
        var stripAtRef = false;

        if (string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "www.github.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase))
        {
            ownerIdx = 0;
            repoIdx = 1;
        }
        else if (string.Equals(host, "gitee.com", StringComparison.OrdinalIgnoreCase)
            || string.Equals(host, "www.gitee.com", StringComparison.OrdinalIgnoreCase))
        {
            if (segments.Count >= 5
                && string.Equals(segments[0], "api", StringComparison.OrdinalIgnoreCase)
                && string.Equals(segments[1], "v5", StringComparison.OrdinalIgnoreCase)
                && string.Equals(segments[2], "repos", StringComparison.OrdinalIgnoreCase))
            {
                ownerIdx = 3;
                repoIdx = 4;
            }
            else
            {
                ownerIdx = 0;
                repoIdx = 1;
            }
        }
        else if (string.Equals(host, "cdn.jsdelivr.net", StringComparison.OrdinalIgnoreCase)
            && segments.Count >= 3
            && string.Equals(segments[0], "gh", StringComparison.OrdinalIgnoreCase))
        {
            ownerIdx = 1;
            repoIdx = 2;
            stripAtRef = true;
        }
        else
        {
            return false;
        }

        var owner = segments[ownerIdx].Trim();
        var repo = segments[repoIdx].Trim();
        if (stripAtRef)
        {
            var atIdx = repo.IndexOf('@');
            if (atIdx > 0)
                repo = repo[..atIdx];
        }

        repo = StripGitSuffix(repo);
        if (owner.Length == 0
            || repo.Length == 0
            || IsManifestOrArchiveFile(owner)
            || IsManifestOrArchiveFile(repo)
            || GenericPathSegments.Contains(owner)
            || GenericPathSegments.Contains(repo))
        {
            return false;
        }

        var combined = $"{owner}/{repo}";
        slug = combined.Length <= DefaultMaxTabLabelLength ? combined : repo;
        return true;
    }

    private static string StripGitSuffix(string segment)
    {
        var trimmed = segment.Trim();
        if (trimmed.EndsWith(".git", StringComparison.OrdinalIgnoreCase) && trimmed.Length > 4)
            return trimmed[..^4];
        return trimmed;
    }

    private static bool IsManifestOrArchiveFile(string segment)
    {
        for (var i = 0; i < ManifestFileNames.Length; i++)
        {
            if (string.Equals(segment, ManifestFileNames[i], StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return segment.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            || segment.EndsWith(".zip", StringComparison.OrdinalIgnoreCase)
            || segment.EndsWith(".tar.gz", StringComparison.OrdinalIgnoreCase)
            || segment.EndsWith(".tgz", StringComparison.OrdinalIgnoreCase);
    }
}
