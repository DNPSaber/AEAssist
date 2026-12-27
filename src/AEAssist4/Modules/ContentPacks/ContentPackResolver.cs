using System.Text.Json;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包解析入口：加载一个或多个内容包（逐包完整校验，损坏包整包拒绝），
/// 按 <c>(dutyKey, role, variant, sourceId?)</c> 查询并复核 bundle 根内路径/哈希；
/// 所有条目只允许 <c>root=bundle</c>（包自身物理根）。不同 sourceId 的同名同哈希条目并存、不折叠；
/// 野外 194 条绝不从包激活，旧 root 回退已移除（缺失/无效即找不到）。
/// </summary>
public sealed class ContentPackResolver
{
    private readonly IReadOnlyList<ContentPackEntry> _entries;
    private readonly IReadOnlyList<ContentPackLoadedSource> _sources;
    private readonly IReadOnlyList<ContentPackValidationIssue> _loadIssues;
    private readonly Dictionary<string, ContentPackRoots> _rootsByPackId;
    private readonly HashSet<string> _overworldKeys;

    private ContentPackResolver(
        IReadOnlyList<ContentPackEntry> entries,
        IReadOnlyList<ContentPackLoadedSource> sources,
        IReadOnlyList<ContentPackValidationIssue> loadIssues,
        Dictionary<string, ContentPackRoots> rootsByPackId,
        HashSet<string> overworldKeys)
    {
        _entries = entries;
        _sources = sources;
        _loadIssues = loadIssues;
        _rootsByPackId = rootsByPackId;
        _overworldKeys = overworldKeys;
    }

    /// <summary>所有通过完整校验且未发生同源冲突的包条目（按 dutyKey/role/variant/sourceId/path 排序）。</summary>
    public IReadOnlyList<ContentPackEntry> Entries => _entries;

    /// <summary>本次加载的每个来源及其校验结果（含失败的来源）。</summary>
    public IReadOnlyList<ContentPackLoadedSource> Sources => _sources;

    /// <summary>打包加载/合并阶段的问题（整包校验失败或跨包同源冲突）。</summary>
    public IReadOnlyList<ContentPackValidationIssue> LoadIssues => _loadIssues;

    /// <summary>是否没有任何可用内容包条目（包缺失或整包校验失败）。</summary>
    public bool IsEmpty => _entries.Count == 0;

    /// <summary>按仓库根加载官方内容包 <c>data/packs/_official</c>；包缺失/损坏时返回空解析器（不再回退旧根）。</summary>
    public static ContentPackResolver LoadOfficial(string repositoryRoot, string? packDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var packDir = packDirectory ?? Path.Combine(Path.GetFullPath(repositoryRoot), "data", "packs", "_official");
        return Load([new ContentPackSource(Path.GetFullPath(packDir))]);
    }

    /// <summary>加载多个内容包来源；每个来源的 bundle 根即其包目录，独立整包校验，跨包同 sourceId 重复键按同源冲突排除。</summary>
    public static ContentPackResolver Load(IEnumerable<ContentPackSource> sources)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var sourceList = sources.ToList();
        var issues = new List<ContentPackValidationIssue>();
        var loadedSources = new List<ContentPackLoadedSource>();
        var validSources = new List<ContentPackLoadedSource>();
        var overworld = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sourceList)
        {
            var packDir = Path.GetFullPath(source.PackDirectory);
            var roots = new ContentPackRoots(packDir);
            var validation = ContentPackValidator.Validate(packDir, roots, source.ExpectedSourceId);
            var loaded = new ContentPackLoadedSource(source, validation);
            loadedSources.Add(loaded);
            if (validation.IsValid)
            {
                validSources.Add(loaded);
                foreach (var key in LoadOverworldKeys(roots.DutiesRoot))
                    overworld.Add(key);
            }
            else
                issues.AddRange(validation.Issues);
        }

        // 重复 packId（不同来源目录却声明同一包 id）按冲突处理，不参与解析。
        var excludedPackIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in validSources.GroupBy(s => s.Validation.PackId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() <= 1)
                continue;
            excludedPackIds.Add(group.Key);
            issues.Add(new ContentPackValidationIssue(
                "DUPLICATE_PACK",
                $"packId '{group.Key}' is provided by multiple sources; all copies are excluded from resolution.",
                PackId: group.Key));
        }

        var rootsByPackId = new Dictionary<string, ContentPackRoots>(StringComparer.OrdinalIgnoreCase);
        var candidates = new List<ContentPackEntry>();
        foreach (var source in validSources)
        {
            var packId = source.Validation.PackId ?? string.Empty;
            if (excludedPackIds.Contains(packId))
                continue;
            rootsByPackId[packId] = new ContentPackRoots(Path.GetFullPath(source.Source.PackDirectory));
            candidates.AddRange(source.Validation.Entries);
        }

        // 跨包同 sourceId 重复键：同源冲突，全部排除；不同 sourceId 同名同哈希保留并存。
        var accepted = new List<ContentPackEntry>();
        foreach (var group in candidates.GroupBy(e => $"{e.SourceId}\u0000{e.DutyKey}\u0000{e.Role}\u0000{e.Variant}", StringComparer.OrdinalIgnoreCase))
        {
            var list = group.ToList();
            if (list.Count == 1)
            {
                accepted.Add(list[0]);
                continue;
            }

            issues.Add(new ContentPackValidationIssue(
                "SAME_SOURCE_CONFLICT",
                $"same-source duplicate key across packs (sourceId={list[0].SourceId}, dutyKey={list[0].DutyKey}, role={list[0].Role}, variant={list[0].Variant}); all copies excluded.",
                EntryIndex: null,
                DutyKey: list[0].DutyKey,
                Role: list[0].Role,
                Variant: list[0].Variant,
                Path: list[0].Path,
                PackId: list[0].PackId));
        }

        accepted = accepted
            .OrderBy(e => e.DutyKey, StringComparer.Ordinal)
            .ThenBy(e => e.Role, StringComparer.Ordinal)
            .ThenBy(e => e.Variant, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Path, StringComparer.Ordinal)
            .ToList();

        return new ContentPackResolver(accepted, loadedSources, issues, rootsByPackId, overworld);
    }

    /// <summary>判断 dutyKey 是否属于野外登记组（仅历史目录保留、不可从包激活）。</summary>
    public bool IsOverworldDutyKey(string? dutyKey)
    {
        if (string.IsNullOrWhiteSpace(dutyKey))
            return false;
        if (_overworldKeys.Contains(dutyKey))
            return true;
        return dutyKey.StartsWith("fate_", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("hunt_", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("goldsaucer_", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("removed_", StringComparison.OrdinalIgnoreCase)
            || dutyKey.StartsWith("quest_", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 解析单个身份：包内唯一命中且路径/哈希复核通过 → Pack；
    /// 跨越多个来源且未指定 sourceId → 歧义未解析；野外 → 永不解析（overworld-legacy-only）；其余 NotFound。
    /// </summary>
    public bool TryResolve(
        string dutyKey,
        string role,
        string? variant,
        string? sourceId,
        out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "unresolved");
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return false;

        if (IsOverworldDutyKey(dutyKey))
        {
            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "overworld-legacy-only");
            return false;
        }

        var matches = FindPackMatches(dutyKey, role, variant, sourceId);
        if (matches.Count > 1)
        {
            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "ambiguous-sources");
            return false;
        }

        if (matches.Count == 1)
        {
            var entry = matches[0];
            if (TryValidateEntry(entry, out var absolutePath, out var invalidReason))
            {
                resolution = new ContentPackResolution(
                    ContentPackResolutionKind.Pack,
                    dutyKey,
                    role,
                    entry.Variant,
                    entry.SourceId,
                    entry.PackId,
                    entry.RootAlias,
                    entry.Path,
                    absolutePath,
                    entry,
                    null);
                return true;
            }

            resolution = ContentPackResolution.NotFound(dutyKey, role, variant, $"pack-entry-invalid:{invalidReason}");
            return false;
        }

        resolution = ContentPackResolution.NotFound(dutyKey, role, variant, "not-found");
        return false;
    }

    /// <summary>解析单个身份（未指定来源）：<c>(dutyKey, role, variant, out resolution)</c>。</summary>
    public bool TryResolve(
        string dutyKey,
        string role,
        string? variant,
        out ContentPackResolution resolution) =>
        TryResolve(dutyKey, role, variant, sourceId: null, out resolution);

    /// <summary>解析单个身份（省略变体，仅在唯一命中时成功）。</summary>
    public bool TryResolve(
        string dutyKey,
        string role,
        out ContentPackResolution resolution) =>
        TryResolve(dutyKey, role, variant: null, sourceId: null, out resolution);

    /// <summary>
    /// 解析全部匹配项：多来源（不同 sourceId）同名同哈希条目全部返回、不折叠；无有效包匹配时返回空（不回退旧根）。
    /// 结果按 sourceId/packId/variant/path 排序；均不可用返回空列表。
    /// </summary>
    public IReadOnlyList<ContentPackResolution> ResolveAll(
        string dutyKey,
        string role,
        string? variant = null,
        string? sourceId = null)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role) || IsOverworldDutyKey(dutyKey))
            return [];

        var results = new List<ContentPackResolution>();
        foreach (var entry in FindPackMatches(dutyKey, role, variant, sourceId))
        {
            if (TryValidateEntry(entry, out var absolutePath, out _))
            {
                results.Add(new ContentPackResolution(
                    ContentPackResolutionKind.Pack,
                    dutyKey,
                    role,
                    entry.Variant,
                    entry.SourceId,
                    entry.PackId,
                    entry.RootAlias,
                    entry.Path,
                    absolutePath,
                    entry,
                    null));
            }
        }

        if (results.Count > 0)
        {
            return results
                .OrderBy(r => r.SourceId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.PackId, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.Variant, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.RelativePath, StringComparer.Ordinal)
                .ToList();
        }

        return [];
    }

    /// <summary>按 encounterId 查询副本轴（宿主旧加载器接线用；包内命中返回 Pack，否则 false）。</summary>
    public bool TryResolveEncounterAxis(string encounterId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(encounterId, ContentPackRoles.EncounterAxis, encounterId, "unresolved");
        if (string.IsNullOrWhiteSpace(encounterId))
            return false;
        var matches = _entries
            .Where(e => e.Role == ContentPackRoles.EncounterAxis
                && string.Equals(e.EncounterId ?? e.Variant, encounterId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.PackId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (matches.Count != 1)
            return false;
        var entry = matches[0];
        if (!TryValidateEntry(entry, out var absolutePath, out _))
            return false;
        resolution = new ContentPackResolution(ContentPackResolutionKind.Pack, entry.DutyKey, entry.Role, entry.Variant, entry.SourceId, entry.PackId, entry.RootAlias, entry.Path, absolutePath, entry, null);
        return true;
    }

    /// <summary>按 (encounterId, acrId) 查询职业轴（旧加载器接线用；包内命中返回 Pack，否则 false）。</summary>
    public bool TryResolveJobAxis(string encounterId, string acrId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(encounterId, ContentPackRoles.JobAxis, acrId, "unresolved");
        if (string.IsNullOrWhiteSpace(encounterId) || string.IsNullOrWhiteSpace(acrId))
            return false;
        var matches = _entries
            .Where(e => e.Role == ContentPackRoles.JobAxis
                && string.Equals(e.AcrId, acrId, StringComparison.OrdinalIgnoreCase)
                && string.Equals(e.EncounterId, encounterId, StringComparison.OrdinalIgnoreCase))
            .OrderBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.PackId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (matches.Count != 1)
            return false;
        var entry = matches[0];
        if (!TryValidateEntry(entry, out var absolutePath, out _))
            return false;
        resolution = new ContentPackResolution(ContentPackResolutionKind.Pack, entry.DutyKey, entry.Role, entry.Variant, entry.SourceId, entry.PackId, entry.RootAlias, entry.Path, absolutePath, entry, null);
        return true;
    }

    /// <summary>按 flow scriptKey 查询流程脚本条目（DutyFlowScriptHost 接线用；包内唯一命中且路径/哈希复核通过）。</summary>
    public bool TryResolveFlowScript(string scriptKey, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(scriptKey, ContentPackRoles.FlowScript, scriptKey, "unresolved");
        if (string.IsNullOrWhiteSpace(scriptKey))
            return false;
        var matches = _entries
            .Where(e => e.Role == ContentPackRoles.FlowScript
                && (string.Equals(e.ScriptKey, scriptKey, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(e.Variant, scriptKey, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.PackId, StringComparer.OrdinalIgnoreCase)
            .ToList();
        if (matches.Count != 1)
            return false;
        var entry = matches[0];
        if (!TryValidateEntry(entry, out var absolutePath, out _))
            return false;
        resolution = new ContentPackResolution(ContentPackResolutionKind.Pack, entry.DutyKey, entry.Role, entry.Variant, entry.SourceId, entry.PackId, entry.RootAlias, entry.Path, absolutePath, entry, null);
        return true;
    }

    /// <summary>解析多文件编译组的全部文件绝对路径（逐文件复核根内路径/重解析点/哈希）。</summary>
    public bool TryResolveEntryFiles(ContentPackEntry entry, out IReadOnlyList<string> absoluteFiles)
    {
        absoluteFiles = [];
        if (entry.Role != ContentPackRoles.EncounterScript
            || !_rootsByPackId.TryGetValue(entry.PackId, out var roots)
            || !roots.TryGetRoot(entry.RootAlias, out var rootDirectory))
            return false;
        var list = new List<string>(entry.Files.Count);
        foreach (var file in entry.Files)
        {
            if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var full, out _, out _) || !File.Exists(full))
                return false;
            if (!string.Equals(ContentPackPathPolicy.Sha256File(full), file.Sha256, StringComparison.Ordinal))
                return false;
            list.Add(full);
        }

        absoluteFiles = list;
        return list.Count > 0;
    }

    private List<ContentPackEntry> FindPackMatches(string dutyKey, string role, string? variant, string? sourceId)
    {
        var matches = new List<ContentPackEntry>();
        foreach (var entry in _entries)
        {
            if (!string.Equals(entry.DutyKey, dutyKey, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.Equals(entry.Role, role, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrWhiteSpace(variant) && !string.Equals(entry.Variant, variant, StringComparison.OrdinalIgnoreCase))
                continue;
            if (!string.IsNullOrWhiteSpace(sourceId) && !string.Equals(entry.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                continue;
            matches.Add(entry);
        }

        return matches
            .OrderBy(e => e.SourceId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.PackId, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Variant, StringComparer.OrdinalIgnoreCase)
            .ThenBy(e => e.Path, StringComparer.Ordinal)
            .ToList();
    }

    private bool TryValidateEntry(ContentPackEntry entry, out string absolutePath, out string reason)
    {
        absolutePath = string.Empty;
        reason = "unknown";
        if (!_rootsByPackId.TryGetValue(entry.PackId, out var roots) || !roots.TryGetRoot(entry.RootAlias, out var rootDirectory))
        {
            reason = "root-not-configured";
            return false;
        }

        if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, entry.Path, out var fullPath, out var pathCode, out _))
        {
            reason = pathCode;
            return false;
        }

        if (entry.Role == ContentPackRoles.EncounterScript)
        {
            if (!Directory.Exists(fullPath))
            {
                reason = "FILE_NOT_FOUND";
                return false;
            }

            if (entry.Files.Count == 0)
            {
                reason = "FILES_EMPTY";
                return false;
            }

            foreach (var file in entry.Files)
            {
                if (!ContentPackPathPolicy.TryResolveWithinRoot(rootDirectory, file.Path, out var fileFull, out var fileCode, out _))
                {
                    reason = fileCode;
                    return false;
                }

                if (!File.Exists(fileFull))
                {
                    reason = "FILE_NOT_FOUND";
                    return false;
                }

                if (!string.Equals(ContentPackPathPolicy.Sha256File(fileFull), file.Sha256, StringComparison.Ordinal))
                {
                    reason = "HASH_MISMATCH";
                    return false;
                }
            }

            if (!string.Equals(ContentPackPathPolicy.ComputeScriptGroupHash(entry.Files), entry.Sha256, StringComparison.Ordinal))
            {
                reason = "GROUP_HASH_MISMATCH";
                return false;
            }

            absolutePath = fullPath;
            reason = string.Empty;
            return true;
        }

        if (!File.Exists(fullPath))
        {
            reason = "FILE_NOT_FOUND";
            return false;
        }

        if (!string.Equals(ContentPackPathPolicy.Sha256File(fullPath), entry.Sha256, StringComparison.Ordinal))
        {
            reason = "HASH_MISMATCH";
            return false;
        }

        absolutePath = fullPath;
        reason = string.Empty;
        return true;
    }

    private static HashSet<string> LoadOverworldKeys(string dutiesRoot)
    {
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        try
        {
            var registry = Path.Combine(dutiesRoot, "overworld", "overworld.json");
            if (!File.Exists(registry))
                return keys;
            using var document = JsonDocument.Parse(File.ReadAllText(registry));
            if (!document.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
                return keys;
            foreach (var entry in entries.EnumerateArray())
            {
                if (entry.ValueKind == JsonValueKind.Object
                    && entry.TryGetProperty("entryKey", out var value)
                    && value.ValueKind == JsonValueKind.String
                    && !string.IsNullOrWhiteSpace(value.GetString()))
                {
                    keys.Add(value.GetString()!);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // 仅作防御性保护；读取失败时仍由前缀判断与包校验兜底。
        }

        return keys;
    }
}
