using System.Text.Json;

namespace AEAssist4.CombatRoutine.Repository;

/// <summary>外部 ACR 仓库源类型。</summary>
public enum AcrRepositoryProvider : byte
{
    /// <summary>GitHub 仓库地址（优先探测 raw 清单与 GitHub Release）。</summary>
    GitHub,
    /// <summary>Gitee 仓库地址（优先探测 raw 清单与 Gitee Release）。</summary>
    Gitee,
    /// <summary>直接指向 <c>acr-repo.json</c> 清单的 HTTP(S) 地址。</summary>
    Direct,
}

/// <summary>解析并归一化后的外部 ACR 仓库位置。</summary>
public sealed record AcrRepositoryLocation(
    AcrRepositoryProvider Provider,
    string NormalizedInputUrl,
    string? Owner,
    string? Repo,
    string? Branch,
    Uri? DirectManifestUri);

/// <summary>清单探测候选地址。</summary>
public sealed record AcrManifestProbeCandidate(
    Uri Uri,
    bool IsGiteeLatestReleaseApi);

/// <summary>单包下载候选地址。</summary>
public sealed record AcrDownloadCandidate(
    Uri Uri,
    bool IsZip,
    bool IsGiteeLatestReleaseApi,
    string? AssetName);

/// <summary>
/// 外部 ACR 仓库地址解析器：支持 GitHub、Gitee 仓库地址与直链 <c>acr-repo.json</c>，
/// 生成清单探测队列与 Release 优先、zip/散文件回退的下载候选队列。
/// </summary>
public static class AcrRepositoryUrlResolver
{
    /// <summary>解析用户输入的仓库地址；仅接受 HTTPS 与本地回环 HTTP。</summary>
    public static bool TryParse(string? rawInput, out AcrRepositoryLocation? location, out string? error)
    {
        location = null;
        if (string.IsNullOrWhiteSpace(rawInput))
        {
            error = "Repository URL cannot be empty.";
            return false;
        }

        var trimmed = rawInput.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "Invalid URL format.";
            return false;
        }

        if (!IsAllowedHttpUri(uri))
        {
            error = "Only HTTPS URLs are supported (HTTP is allowed only for localhost/127.0.0.1).";
            return false;
        }

        var host = uri.Host;
        var path = uri.AbsolutePath.Trim('/');
        if (path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            location = new AcrRepositoryLocation(
                AcrRepositoryProvider.Direct,
                uri.AbsoluteUri,
                Owner: null,
                Repo: null,
                Branch: null,
                DirectManifestUri: uri);
            error = null;
            return true;
        }

        if (IsGitHubHost(host))
        {
            if (!TryParseRepoSegments(uri.AbsolutePath, out var owner, out var repo, out var branch))
            {
                error = "Expected GitHub repository URL: https://github.com/<owner>/<repo>[/tree/<branch>]";
                return false;
            }

            var normalized = branch is null
                ? $"https://github.com/{owner}/{repo}"
                : $"https://github.com/{owner}/{repo}/tree/{branch}";
            location = new AcrRepositoryLocation(
                AcrRepositoryProvider.GitHub,
                normalized,
                owner,
                repo,
                branch,
                DirectManifestUri: null);
            error = null;
            return true;
        }

        if (IsGiteeHost(host))
        {
            if (!TryParseRepoSegments(uri.AbsolutePath, out var owner, out var repo, out var branch))
            {
                error = "Expected Gitee repository URL: https://gitee.com/<owner>/<repo>[/tree/<branch>]";
                return false;
            }

            var normalized = branch is null
                ? $"https://gitee.com/{owner}/{repo}"
                : $"https://gitee.com/{owner}/{repo}/tree/{branch}";
            location = new AcrRepositoryLocation(
                AcrRepositoryProvider.Gitee,
                normalized,
                owner,
                repo,
                branch,
                DirectManifestUri: null);
            error = null;
            return true;
        }

        location = new AcrRepositoryLocation(
            AcrRepositoryProvider.Direct,
            uri.AbsoluteUri,
            Owner: null,
            Repo: null,
            Branch: null,
            DirectManifestUri: uri);
        error = null;
        return true;
    }

    /// <summary>按优先级构建清单（<c>acr-repo.json</c>）探测候选列表。</summary>
    public static IReadOnlyList<AcrManifestProbeCandidate> BuildManifestProbeCandidates(AcrRepositoryLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (location.Provider == AcrRepositoryProvider.Direct)
            return [new AcrManifestProbeCandidate(location.DirectManifestUri!, IsGiteeLatestReleaseApi: false)];

        var branches = string.IsNullOrWhiteSpace(location.Branch)
            ? new[] { "main", "master" }
            : [location.Branch];

        var result = new List<AcrManifestProbeCandidate>(branches.Length + 1);
        if (location.Provider == AcrRepositoryProvider.GitHub)
        {
            foreach (var branch in branches)
            {
                result.Add(new AcrManifestProbeCandidate(
                    new Uri($"https://raw.githubusercontent.com/{location.Owner}/{location.Repo}/{branch}/acr-repo.json"),
                    IsGiteeLatestReleaseApi: false));
                result.Add(new AcrManifestProbeCandidate(
                    new Uri($"https://cdn.jsdelivr.net/gh/{location.Owner}/{location.Repo}@{branch}/acr-repo.json"),
                    IsGiteeLatestReleaseApi: false));
            }

            result.Add(new AcrManifestProbeCandidate(
                new Uri($"https://github.com/{location.Owner}/{location.Repo}/releases/latest/download/acr-repo.json"),
                IsGiteeLatestReleaseApi: false));
            return result;
        }

        foreach (var branch in branches)
        {
            result.Add(new AcrManifestProbeCandidate(
                new Uri($"https://gitee.com/{location.Owner}/{location.Repo}/raw/{branch}/acr-repo.json"),
                IsGiteeLatestReleaseApi: false));
        }

        result.Add(new AcrManifestProbeCandidate(
            new Uri($"https://gitee.com/api/v5/repos/{location.Owner}/{location.Repo}/releases/latest"),
            IsGiteeLatestReleaseApi: true));
        return result;
    }

    /// <summary>为单个 ACR 包构建压缩包下载候选列表（Release 资产优先，其次回退 <c>downloadUrl</c>）。</summary>
    public static IReadOnlyList<AcrDownloadCandidate> BuildPackageZipCandidates(
        AcrRepositoryLocation location,
        Uri resolvedManifestUri,
        AcrRepositoryPackage package)
    {
        ArgumentNullException.ThrowIfNull(location);
        ArgumentNullException.ThrowIfNull(resolvedManifestUri);
        ArgumentNullException.ThrowIfNull(package);

        var candidates = new List<AcrDownloadCandidate>(2);

        if (package.Release is { } release &&
            !string.IsNullOrWhiteSpace(release.Tag) &&
            !string.IsNullOrWhiteSpace(release.Asset))
        {
            var tag = release.Tag.Trim();
            var asset = release.Asset.Trim();
            var isLatest = string.Equals(tag, "latest", StringComparison.OrdinalIgnoreCase);

            if (location.Provider == AcrRepositoryProvider.GitHub)
            {
                var url = isLatest
                    ? $"https://github.com/{location.Owner}/{location.Repo}/releases/latest/download/{Uri.EscapeDataString(asset)}"
                    : $"https://github.com/{location.Owner}/{location.Repo}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(asset)}";
                candidates.Add(new AcrDownloadCandidate(new Uri(url), IsZip: true, IsGiteeLatestReleaseApi: false, AssetName: asset));
            }
            else if (location.Provider == AcrRepositoryProvider.Gitee)
            {
                if (isLatest)
                {
                    candidates.Add(new AcrDownloadCandidate(
                        new Uri($"https://gitee.com/api/v5/repos/{location.Owner}/{location.Repo}/releases/latest"),
                        IsZip: true,
                        IsGiteeLatestReleaseApi: true,
                        AssetName: asset));
                }
                else
                {
                    var url = $"https://gitee.com/{location.Owner}/{location.Repo}/releases/download/{Uri.EscapeDataString(tag)}/{Uri.EscapeDataString(asset)}";
                    candidates.Add(new AcrDownloadCandidate(new Uri(url), IsZip: true, IsGiteeLatestReleaseApi: false, AssetName: asset));
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(package.DownloadUrl) &&
            TryResolveAllowedUri(resolvedManifestUri, package.DownloadUrl.Trim(), out var fallbackUri))
        {
            candidates.Add(new AcrDownloadCandidate(fallbackUri!, IsZip: true, IsGiteeLatestReleaseApi: false, AssetName: null));
        }

        return candidates;
    }

    /// <summary>解析散文件条目对应的实际下载 URI。</summary>
    public static bool TryResolvePackageFileUri(Uri resolvedManifestUri, AcrPackageFile file, out Uri? uri)
    {
        ArgumentNullException.ThrowIfNull(resolvedManifestUri);
        ArgumentNullException.ThrowIfNull(file);

        var raw = string.IsNullOrWhiteSpace(file.Url) ? file.Path : file.Url;
        return TryResolveAllowedUri(resolvedManifestUri, raw, out uri);
    }

    /// <summary>从 Gitee v5 Release API 响应中匹配指定附件名的浏览器下载地址。</summary>
    public static bool TryExtractGiteeReleaseAssetUrl(ReadOnlySpan<byte> releaseJson, string assetName, out Uri? downloadUri)
    {
        downloadUri = null;
        if (string.IsNullOrWhiteSpace(assetName))
            return false;

        try
        {
            using var doc = JsonDocument.Parse(releaseJson.ToArray());
            if (!doc.RootElement.TryGetProperty("assets", out var assets) || assets.ValueKind != JsonValueKind.Array)
                return false;

            foreach (var asset in assets.EnumerateArray())
            {
                if (!asset.TryGetProperty("name", out var nameEl) || nameEl.ValueKind != JsonValueKind.String)
                    continue;
                if (!string.Equals(nameEl.GetString(), assetName, StringComparison.OrdinalIgnoreCase))
                    continue;
                if (!asset.TryGetProperty("browser_download_url", out var urlEl) || urlEl.ValueKind != JsonValueKind.String)
                    continue;

                var rawUrl = urlEl.GetString();
                if (Uri.TryCreate(rawUrl, UriKind.Absolute, out var parsed) && IsAllowedHttpUri(parsed))
                {
                    downloadUri = parsed;
                    return true;
                }
            }
        }
        catch (JsonException)
        {
            return false;
        }

        return false;
    }

    /// <summary>仅允许 HTTPS，以及本地测试用的 localhost/127.0.0.1 HTTP。</summary>
    public static bool IsAllowedHttpUri(Uri uri)
    {
        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return true;

        return string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase)
            && (string.Equals(uri.Host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(uri.Host, "localhost", StringComparison.OrdinalIgnoreCase));
    }

    private static bool TryResolveAllowedUri(Uri baseUri, string rawRelativeOrAbsolute, out Uri? uri)
    {
        uri = null;
        if (string.IsNullOrWhiteSpace(rawRelativeOrAbsolute))
            return false;

        if (!Uri.TryCreate(baseUri, rawRelativeOrAbsolute.Trim(), out var resolved))
            return false;

        if (!IsAllowedHttpUri(resolved))
            return false;

        uri = resolved;
        return true;
    }

    private static bool IsGitHubHost(string host) =>
        string.Equals(host, "github.com", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "www.github.com", StringComparison.OrdinalIgnoreCase);

    private static bool IsGiteeHost(string host) =>
        string.Equals(host, "gitee.com", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "www.gitee.com", StringComparison.OrdinalIgnoreCase);

    private static bool TryParseRepoSegments(string absolutePath, out string owner, out string repo, out string? branch)
    {
        owner = string.Empty;
        repo = string.Empty;
        branch = null;

        var segments = absolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        if (segments.Length < 2)
            return false;

        owner = Uri.UnescapeDataString(segments[0]).Trim();
        repo = Uri.UnescapeDataString(segments[1]).Trim();
        if (repo.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
            repo = repo[..^4];

        if (string.IsNullOrWhiteSpace(owner) || string.IsNullOrWhiteSpace(repo))
            return false;

        if (segments.Length >= 4 && string.Equals(segments[2], "tree", StringComparison.OrdinalIgnoreCase))
            branch = string.Join('/', segments.Skip(3).Select(Uri.UnescapeDataString));

        return true;
    }
}
