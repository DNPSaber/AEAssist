namespace AEAssist4.CombatRoutine.Repository;

/// <summary>时间轴仓库清单探测候选：地址与对应的分支（直链清单为 <c>null</c>）。</summary>
public sealed record TimelineManifestCandidate(Uri Uri, string? Branch);

/// <summary>时间轴仓库整仓归档下载候选：GitHub codeload / Gitee 归档地址与分支。</summary>
public sealed record TimelineArchiveCandidate(Uri Uri, string Branch);

/// <summary>
/// 时间轴仓库地址解析器：复用外部 ACR 仓库的 GitHub / Gitee / 直链解析，
/// 生成 <c>timeline-repo.json</c> 探测队列与整仓 zip 下载候选队列。
/// </summary>
public static class TimelineRepositoryUrlResolver
{
    private static readonly System.Collections.Immutable.ImmutableArray<string> DefaultBranches = ["main", "master"];

    /// <summary>解析用户输入的仓库地址（HTTPS；本地回环允许 HTTP）。</summary>
    public static bool TryParse(string? rawInput, out AcrRepositoryLocation? location, out string? error)
        => AcrRepositoryUrlResolver.TryParse(rawInput, out location, out error);

    /// <summary>按优先级构建 <c>timeline-repo.json</c> 清单探测候选。</summary>
    public static IReadOnlyList<TimelineManifestCandidate> BuildManifestCandidates(AcrRepositoryLocation location)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (location.Provider == AcrRepositoryProvider.Direct)
            return [new TimelineManifestCandidate(location.DirectManifestUri!, Branch: null)];

        var branches = ResolveBranches(location);
        var result = new List<TimelineManifestCandidate>(branches.Count);
        foreach (var branch in branches)
        {
            // GitHub 的 raw CDN 在部分网络不可达，追加 jsDelivr 镜像作为同分支回退。
            if (location.Provider == AcrRepositoryProvider.GitHub)
            {
                result.Add(new TimelineManifestCandidate(
                    new Uri($"https://raw.githubusercontent.com/{location.Owner}/{location.Repo}/{branch}/timeline-repo.json"), branch));
                result.Add(new TimelineManifestCandidate(
                    new Uri($"https://cdn.jsdelivr.net/gh/{location.Owner}/{location.Repo}@{branch}/timeline-repo.json"), branch));
            }
            else
            {
                result.Add(new TimelineManifestCandidate(
                    new Uri($"https://gitee.com/{location.Owner}/{location.Repo}/raw/{branch}/timeline-repo.json"), branch));
            }
        }

        return result;
    }

    /// <summary>构建整仓归档下载候选：优先清单命中的分支，其次用户指定分支或 main/master。</summary>
    public static IReadOnlyList<TimelineArchiveCandidate> BuildArchiveCandidates(
        AcrRepositoryLocation location,
        string? preferredBranch)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (location.Provider == AcrRepositoryProvider.Direct)
            return [];

        var branches = new List<string>();
        if (!string.IsNullOrWhiteSpace(preferredBranch))
            branches.Add(preferredBranch);
        foreach (var branch in ResolveBranches(location))
        {
            if (!branches.Contains(branch, StringComparer.Ordinal))
                branches.Add(branch);
        }

        var result = new List<TimelineArchiveCandidate>(branches.Count * 2);
        foreach (var branch in branches)
        {
            if (location.Provider == AcrRepositoryProvider.GitHub)
            {
                result.Add(new TimelineArchiveCandidate(
                    new Uri($"https://codeload.github.com/{location.Owner}/{location.Repo}/zip/refs/heads/{branch}"), branch));
                result.Add(new TimelineArchiveCandidate(
                    new Uri($"https://github.com/{location.Owner}/{location.Repo}/archive/refs/heads/{branch}.zip"), branch));
                result.Add(new TimelineArchiveCandidate(
                    new Uri($"https://codeload.github.com/{location.Owner}/{location.Repo}/zip/{branch}"), branch));
            }
            else
            {
                result.Add(new TimelineArchiveCandidate(
                    new Uri($"https://gitee.com/{location.Owner}/{location.Repo}/repository/archive/{branch}.zip"), branch));
            }
        }

        return result;
    }

    private static List<string> ResolveBranches(AcrRepositoryLocation location)
    {
        if (!string.IsNullOrWhiteSpace(location.Branch))
            return [location.Branch];

        return [.. DefaultBranches];
    }
}
