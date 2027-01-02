namespace AEAssist4.ContentPacks;

/// <summary>
/// 统一仓库源条目：显式分离用户自撰备注（<see cref="UserNote"/>，清单同步绝不覆盖）
/// 与计算所得展示名（<see cref="DisplayName"/>，经 <see cref="RepositoryDisplayNameResolver"/> 解析）。
/// </summary>
internal readonly record struct RepositorySourceRecord(
    string Url,
    string UserNote,
    string? ManifestName,
    bool Enabled,
    string DisplayName);

/// <summary>
/// 内容包仓库与亲信流程仓库共用的源条目存储与查找辅助器：
/// 集中管理 URL 归一化、条目查重/查找，以及 <see cref="RepositorySourceRecord.UserNote"/>
/// 与 <see cref="RepositorySourceRecord.DisplayName"/> 的显式隔离，避免清单同步覆写用户备注。
/// </summary>
internal sealed class RepositorySourceStore
{
    private readonly List<RepositorySourceRecord> _entries = [];
    private readonly Dictionary<string, int> _indexByUrl = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>当前存储的源条目数量。</summary>
    public int Count => _entries.Count;

    /// <summary>按添加顺序返回的只读条目列表。</summary>
    public IReadOnlyList<RepositorySourceRecord> Entries => _entries;

    /// <summary>归一化仓库 URL：去除首尾空白；若为合法 HTTP/HTTPS 绝对地址则输出规范 <see cref="Uri.AbsoluteUri"/>。</summary>
    public static string NormalizeUrl(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return string.Empty;

        var trimmed = rawUrl.Trim();
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            return uri.AbsoluteUri;
        }

        return trimmed;
    }

    /// <summary>归一化用户自撰备注：剔除空白、裸 URL 与遗留默认占位名，仅保留真实用户输入。</summary>
    public static string NormalizeUserNote(string? userNote, Uri? uri = null, Func<string, Uri, bool>? isLegacyDefault = null)
    {
        if (string.IsNullOrWhiteSpace(userNote))
            return string.Empty;

        var trimmed = userNote.Trim();
        if (RepositoryDisplayNameResolver.IsRawUrl(trimmed))
            return string.Empty;

        if (uri is not null && isLegacyDefault is not null && isLegacyDefault(trimmed, uri))
            return string.Empty;

        return trimmed;
    }

    /// <summary>依据用户备注、清单名称与 URL 计算展示名（不修改任何存储状态）。</summary>
    public static string ComputeDisplayName(string? userNote, string? manifestName, string url) =>
        RepositoryDisplayNameResolver.Resolve(userNote, manifestName, url);

    /// <summary>查找指定 URL 对应的条目索引（大小写无关，兼容规范 <see cref="Uri.AbsoluteUri"/> 匹配）。</summary>
    public int IndexOf(string? rawUrl)
    {
        if (string.IsNullOrWhiteSpace(rawUrl))
            return -1;

        var trimmed = rawUrl.Trim();
        if (_indexByUrl.TryGetValue(trimmed, out var idx))
            return idx;

        var normalized = NormalizeUrl(trimmed);
        if (!string.Equals(normalized, trimmed, StringComparison.OrdinalIgnoreCase)
            && _indexByUrl.TryGetValue(normalized, out idx))
        {
            return idx;
        }

        return -1;
    }

    /// <summary>判断是否已包含指定 URL。</summary>
    public bool Contains(string? rawUrl) => IndexOf(rawUrl) >= 0;

    /// <summary>尝试按 URL 读取条目。</summary>
    public bool TryGet(string? rawUrl, out RepositorySourceRecord record)
    {
        var idx = IndexOf(rawUrl);
        if (idx >= 0)
        {
            record = _entries[idx];
            return true;
        }

        record = default;
        return false;
    }

    /// <summary>尝试新增条目；若 URL 已存在则返回 <c>false</c> 且不覆盖已有记录。</summary>
    public bool TryAdd(
        string rawUrl,
        string? userNote,
        bool enabled,
        out RepositorySourceRecord added,
        string? manifestName = null)
    {
        var trimmedUrl = rawUrl.Trim();
        if (string.IsNullOrEmpty(trimmedUrl) || IndexOf(trimmedUrl) >= 0)
        {
            added = default;
            return false;
        }

        var cleanNote = NormalizeUserNote(userNote);
        var cleanManifest = string.IsNullOrWhiteSpace(manifestName) ? null : manifestName.Trim();
        added = new RepositorySourceRecord(
            trimmedUrl,
            cleanNote,
            cleanManifest,
            enabled,
            ComputeDisplayName(cleanNote, cleanManifest, trimmedUrl));
        _indexByUrl[trimmedUrl] = _entries.Count;
        var normalized = NormalizeUrl(trimmedUrl);
        if (!string.Equals(normalized, trimmedUrl, StringComparison.OrdinalIgnoreCase))
            _indexByUrl.TryAdd(normalized, _entries.Count);
        _entries.Add(added);
        return true;
    }

    /// <summary>按 URL 移除条目。</summary>
    public bool Remove(string? rawUrl)
    {
        var idx = IndexOf(rawUrl);
        if (idx < 0)
            return false;

        _entries.RemoveAt(idx);
        RebuildIndex();
        return true;
    }

    /// <summary>更新指定 URL 对应的清单声明名称，并严格保留既有 <see cref="RepositorySourceRecord.UserNote"/>。</summary>
    public bool UpdateManifestName(string rawUrl, string? manifestName, out RepositorySourceRecord updated)
    {
        var idx = IndexOf(rawUrl);
        if (idx < 0)
        {
            updated = default;
            return false;
        }

        var current = _entries[idx];
        var cleanManifest = string.IsNullOrWhiteSpace(manifestName) ? null : manifestName.Trim();
        updated = current with
        {
            ManifestName = cleanManifest,
            DisplayName = ComputeDisplayName(current.UserNote, cleanManifest, current.Url),
        };
        _entries[idx] = updated;
        return true;
    }

    /// <summary>显式修改用户备注并重算展示名。</summary>
    public bool SetUserNote(string rawUrl, string? userNote, out RepositorySourceRecord updated)
    {
        var idx = IndexOf(rawUrl);
        if (idx < 0)
        {
            updated = default;
            return false;
        }

        var current = _entries[idx];
        var cleanNote = NormalizeUserNote(userNote);
        updated = current with
        {
            UserNote = cleanNote,
            DisplayName = ComputeDisplayName(cleanNote, current.ManifestName, current.Url),
        };
        _entries[idx] = updated;
        return true;
    }

    /// <summary>更新启用状态。</summary>
    public bool SetEnabled(string rawUrl, bool enabled, out RepositorySourceRecord updated)
    {
        var idx = IndexOf(rawUrl);
        if (idx < 0)
        {
            updated = default;
            return false;
        }

        var current = _entries[idx];
        updated = current with { Enabled = enabled };
        _entries[idx] = updated;
        return true;
    }

    /// <summary>清空全部条目。</summary>
    public void Clear()
    {
        _entries.Clear();
        _indexByUrl.Clear();
    }

    /// <summary>
    /// 与外部配置列表对齐：保留已存在条目的 <see cref="RepositorySourceRecord.ManifestName"/>，
    /// 并始终以配置中的用户备注刷新 <see cref="RepositorySourceRecord.UserNote"/>。
    /// </summary>
    public void SyncFromConfigured(IEnumerable<(string Url, string? UserNote, bool Enabled)> configured)
    {
        var prevManifestByUrl = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < _entries.Count; i++)
        {
            var e = _entries[i];
            prevManifestByUrl.TryAdd(e.Url, e.ManifestName);
            var norm = NormalizeUrl(e.Url);
            if (!string.Equals(norm, e.Url, StringComparison.OrdinalIgnoreCase))
                prevManifestByUrl.TryAdd(norm, e.ManifestName);
        }

        Clear();
        foreach (var (url, userNote, enabled) in configured)
        {
            if (string.IsNullOrWhiteSpace(url))
                continue;

            var trimmed = url.Trim();
            if (!prevManifestByUrl.TryGetValue(trimmed, out var prevManifest))
                prevManifestByUrl.TryGetValue(NormalizeUrl(trimmed), out prevManifest);
            TryAdd(trimmed, userNote, enabled, out _, prevManifest);
        }
    }

    private void RebuildIndex()
    {
        _indexByUrl.Clear();
        for (var i = 0; i < _entries.Count; i++)
        {
            var url = _entries[i].Url;
            _indexByUrl.TryAdd(url, i);
            var normalized = NormalizeUrl(url);
            if (!string.Equals(normalized, url, StringComparison.OrdinalIgnoreCase))
                _indexByUrl.TryAdd(normalized, i);
        }
    }
}
