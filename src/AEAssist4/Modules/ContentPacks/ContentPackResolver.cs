using System.Diagnostics.CodeAnalysis;

namespace AEAssist4.ContentPacks;

/// <summary>
/// 内容包解析入口：加载一个或多个内容包（逐包完整校验，损坏包整包拒绝），
/// 按 <c>(dutyKey, role, variant, sourceId?)</c> 查询并复核 bundle 根内路径/哈希；
/// 在 <see cref="ContentPackValidationMode.IndexOnly"/> 模式下启动仅解析根 <c>pack.json</c>，
/// 并按查询条件（角色/副本键/territoryId/encounterId/acrId/相对路径）惰性校验并加载匹配分片。
/// 所有条目只允许 <c>root=bundle</c>（包自身物理根）。不同 sourceId 的同名同哈希条目并存、不折叠；
/// 野外 194 条绝不从包激活，旧 root 回退已移除（缺失/无效即找不到）。
/// </summary>
[SuppressMessage("AEAssist4", "AEAS0011", Justification = "Lazy shard loading cache guarded by lock for deterministic on-demand materialization and parallel test safety.")]
public sealed class ContentPackResolver
{
    private sealed class PendingShard(
        ContentPackShardDescriptor descriptor,
        string packDirectory,
        ContentPackRoots roots,
        HashSet<string> overworldKeys,
        IReadOnlyList<ContentPackEntry> rootContextEntries)
    {
        public ContentPackShardDescriptor Descriptor { get; } = descriptor;
        public string PackDirectory { get; } = packDirectory;
        public ContentPackRoots Roots { get; } = roots;
        public HashSet<string> OverworldKeys { get; } = overworldKeys;
        public IReadOnlyList<ContentPackEntry> RootContextEntries { get; } = rootContextEntries;
        public bool IsLoaded { get; set; }
    }

    private readonly object _shardLock = new();
    private readonly List<ContentPackEntry> _entries;
    private readonly HashSet<string> _loadedIdentityKeys = new(StringComparer.OrdinalIgnoreCase);
    private readonly IReadOnlyList<ContentPackLoadedSource> _sources;
    private readonly IReadOnlyList<ContentPackValidationIssue> _loadIssues;
    private readonly Dictionary<string, ContentPackRoots> _rootsByPackId;
    private readonly HashSet<string> _overworldKeys;
    private readonly IReadOnlyList<ContentPackShardDescriptor> _declaredShards;
    private readonly List<PendingShard> _pendingShards;
    private int _loadedShardCount;
    private ContentPackEntry[]? _sortedEntriesSnapshot;

    private readonly Dictionary<string, List<ContentPackEntry>> _entriesByRole = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string DutyKey, string Role), List<ContentPackEntry>> _entriesByDutyAndRole = new(IgnoreCasePairComparer.Instance);
    private readonly Dictionary<string, List<ContentPackEntry>> _encounterAxesByEncounterId = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<uint, List<ContentPackEntry>> _encounterAxesByTerritory = [];
    private readonly List<ContentPackEntry> _encounterAxesWildcardTerritory = [];
    private readonly Dictionary<(string EncounterId, string AcrId), List<ContentPackEntry>> _jobAxesByEncounterAndAcr = new(IgnoreCasePairComparer.Instance);
    private readonly Dictionary<string, List<ContentPackEntry>> _jobAxesByAcr = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<(string AcrId, uint TerritoryId), List<ContentPackEntry>> _jobAxesByAcrAndTerritory = new(IgnoreCaseStringUIntComparer.Instance);
    private readonly Dictionary<string, List<ContentPackEntry>> _jobAxesWildcardTerritoryByAcr = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ContentPackEntry>> _flowScriptsByKey = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ContentPackEntry>> _jobScriptsByPath = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, List<ContentPackEntry>> _jobScriptsByTimelineRelativePath = new(StringComparer.OrdinalIgnoreCase);

    private ContentPackResolver(
        List<ContentPackEntry> entries,
        IReadOnlyList<ContentPackLoadedSource> sources,
        IReadOnlyList<ContentPackValidationIssue> loadIssues,
        Dictionary<string, ContentPackRoots> rootsByPackId,
        HashSet<string> overworldKeys,
        IReadOnlyList<ContentPackShardDescriptor> declaredShards,
        List<PendingShard> pendingShards,
        int initialLoadedShardCount,
        ContentPackValidationMode validationMode)
    {
        _entries = entries;
        _sources = sources;
        _loadIssues = loadIssues;
        _rootsByPackId = rootsByPackId;
        _overworldKeys = overworldKeys;
        _declaredShards = declaredShards;
        _pendingShards = pendingShards;
        _loadedShardCount = initialLoadedShardCount;
        ValidationMode = validationMode;
        foreach (var entry in entries)
            _loadedIdentityKeys.Add(IdentityKey(entry));
        BuildIndexes(entries);
    }

    /// <summary>所有通过完整校验且未发生同源冲突的包条目（访问时按需物化全部分片并按 dutyKey/role/variant/sourceId/path 排序）。</summary>
    public IReadOnlyList<ContentPackEntry> Entries
    {
        get
        {
            lock (_shardLock)
            {
                EnsureAllShardsLoadedCore();
                if (_sortedEntriesSnapshot is null)
                {
                    var snapshot = _entries.ToArray();
                    Array.Sort(snapshot, CompareCanonicalOrder);
                    _sortedEntriesSnapshot = snapshot;
                }

                return _sortedEntriesSnapshot;
            }
        }
    }

    /// <summary>加载本解析器时使用的校验模式。</summary>
    public ContentPackValidationMode ValidationMode { get; }

    /// <summary>已声明的分片总数。</summary>
    public int DeclaredShardCount => _declaredShards.Count;

    /// <summary>当前已校验并加载进内存索引的分片数量。</summary>
    public int LoadedShardCount
    {
        get
        {
            lock (_shardLock)
                return _loadedShardCount;
        }
    }

    /// <summary>根清单声明的分片路由描述符集合。</summary>
    public IReadOnlyList<ContentPackShardDescriptor> Shards => _declaredShards;

    /// <summary>本次加载的每个来源及其校验结果（含失败的来源）。</summary>
    public IReadOnlyList<ContentPackLoadedSource> Sources => _sources;

    /// <summary>打包加载/合并阶段的问题（整包校验失败或跨包同源冲突）。</summary>
    public IReadOnlyList<ContentPackValidationIssue> LoadIssues => _loadIssues;

    /// <summary>是否没有任何可用内容包条目（不触发惰性分片读盘）。</summary>
    public bool IsEmpty
    {
        get
        {
            lock (_shardLock)
            {
                if (_entries.Count > 0)
                    return false;
                for (var i = 0; i < _pendingShards.Count; i++)
                {
                    if (!_pendingShards[i].IsLoaded && _pendingShards[i].Descriptor.EntryCount > 0)
                        return false;
                }

                return true;
            }
        }
    }

    /// <summary>立即校验并加载全部尚未加载的分片。</summary>
    public void EnsureAllShardsLoaded()
    {
        lock (_shardLock)
            EnsureAllShardsLoadedCore();
    }

    /// <summary>将加载/校验问题格式化为单行摘要（最多展示前 <paramref name="maxIssues"/> 条），无问题时返回空字符串。</summary>
    public string FormatLoadIssuesSummary(int maxIssues = 3)
    {
        if (_loadIssues.Count == 0)
            return string.Empty;

        var take = Math.Clamp(maxIssues, 1, _loadIssues.Count);
        var parts = new string[take];
        for (var i = 0; i < take; i++)
        {
            var issue = _loadIssues[i];
            parts[i] = $"{issue.Code}: {issue.Message}";
        }

        var suffix = _loadIssues.Count > take
            ? $" (+{_loadIssues.Count - take} more)"
            : string.Empty;
        return $"{_loadIssues.Count} issue(s): {string.Join(" | ", parts)}{suffix}";
    }

    /// <summary>按仓库根加载官方内容包 <c>data/packs/_official</c>；包缺失/损坏时返回空解析器（不再回退旧根）。</summary>
    public static ContentPackResolver LoadOfficial(
        string repositoryRoot,
        string? packDirectory = null,
        ContentPackValidationMode validationMode = ContentPackValidationMode.Full)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(repositoryRoot);
        var packDir = packDirectory ?? Path.Combine(Path.GetFullPath(repositoryRoot), "data", "packs", "_official");
        return Load([new ContentPackSource(Path.GetFullPath(packDir))], validationMode);
    }

    /// <summary>加载多个内容包来源；每个来源的 bundle 根即其包目录，独立校验，跨包同 sourceId 重复键按同源冲突排除。</summary>
    public static ContentPackResolver Load(
        IEnumerable<ContentPackSource> sources,
        ContentPackValidationMode validationMode = ContentPackValidationMode.Full)
    {
        ArgumentNullException.ThrowIfNull(sources);

        var sourceList = sources.ToList();
        var issues = new List<ContentPackValidationIssue>();
        var loadedSources = new List<ContentPackLoadedSource>();
        var validSources = new List<(ContentPackLoadedSource Loaded, HashSet<string> OverworldKeys)>();
        var overworld = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var source in sourceList)
        {
            var packDir = Path.GetFullPath(source.PackDirectory);
            var roots = new ContentPackRoots(packDir);
            var sourceOverworld = ContentPackValidator.LoadOverworldKeys(roots.DutiesRoot);
            var validation = ContentPackValidator.ValidateCore(packDir, roots, source.ExpectedSourceId, validationMode, sourceOverworld);
            var loaded = new ContentPackLoadedSource(source, validation);
            loadedSources.Add(loaded);
            if (validation.IsValid)
            {
                validSources.Add((loaded, sourceOverworld));
                foreach (var key in sourceOverworld)
                    overworld.Add(key);
            }
            else
            {
                issues.AddRange(validation.Issues);
            }
        }

        // 重复 packId（不同来源目录却声明同一包 id）按冲突处理，不参与解析。
        var excludedPackIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var group in validSources.GroupBy(s => s.Loaded.Validation.PackId ?? string.Empty, StringComparer.OrdinalIgnoreCase))
        {
            if (group.Count() <= 1)
                continue;
            excludedPackIds.Add(group.Key);
            issues.Add(new ContentPackValidationIssue(
                "DUPLICATE_PACK",
                $"packId '{group.Key}' is provided by multiple sources; all copies are excluded from resolution.",
                PackId: group.Key));
        }

        var activeSources = validSources
            .Where(s => !excludedPackIds.Contains(s.Loaded.Validation.PackId ?? string.Empty))
            .ToList();

        // IndexOnly 模式下若同一 sourceId 出现在多个包且任一包带分片，则预先加载这些同源包的分片以维持精确的跨包同源冲突排除。
        var sharedSourceIds = activeSources
            .GroupBy(s => s.Loaded.Validation.SourceId ?? string.Empty, StringComparer.OrdinalIgnoreCase)
            .Where(g => g.Count() > 1 && g.Any(s => s.Loaded.Validation.Shards.Count > 0))
            .Select(g => g.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rootsByPackId = new Dictionary<string, ContentPackRoots>(StringComparer.OrdinalIgnoreCase);
        var declaredShards = new List<ContentPackShardDescriptor>();
        var pendingShards = new List<PendingShard>();
        var candidates = new List<ContentPackEntry>();
        var loadedShardCount = 0;

        foreach (var (loaded, sourceOverworld) in activeSources)
        {
            var packId = loaded.Validation.PackId ?? string.Empty;
            var sourceId = loaded.Validation.SourceId ?? string.Empty;
            var packDir = Path.GetFullPath(loaded.Source.PackDirectory);
            var packRoots = new ContentPackRoots(packDir);
            rootsByPackId[packId] = packRoots;
            declaredShards.AddRange(loaded.Validation.Shards);

            var rootEntries = loaded.Validation.Entries;
            candidates.AddRange(rootEntries);

            if (validationMode == ContentPackValidationMode.Full)
            {
                loadedShardCount += loaded.Validation.Shards.Count;
                continue;
            }

            if (loaded.Validation.Shards.Count == 0)
                continue;

            var rootContext = rootEntries
                .Where(e => e.Role is ContentPackRoles.EncounterAxis or ContentPackRoles.Flow or ContentPackRoles.FlowScript)
                .ToArray();

            if (sharedSourceIds.Contains(sourceId))
            {
                foreach (var descriptor in loaded.Validation.Shards)
                {
                    if (ContentPackValidator.TryLoadAndValidateShard(
                            packDir,
                            packRoots,
                            descriptor,
                            sourceOverworld,
                            rootContext,
                            verifyFiles: false,
                            out var shardEntries,
                            out var shardIssues))
                    {
                        candidates.AddRange(shardEntries);
                        loadedShardCount++;
                    }
                    else
                    {
                        issues.AddRange(shardIssues);
                    }
                }
            }
            else
            {
                foreach (var descriptor in loaded.Validation.Shards)
                    pendingShards.Add(new PendingShard(descriptor, packDir, packRoots, sourceOverworld, rootContext));
            }
        }

        // 跨包同 sourceId 重复键：同源冲突，全部排除；不同 sourceId 同名同哈希保留并存。
        var accepted = new List<ContentPackEntry>();
        foreach (var group in candidates.GroupBy(IdentityKey, StringComparer.OrdinalIgnoreCase))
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

        accepted.Sort(CompareCanonicalOrder);
        return new ContentPackResolver(
            accepted,
            loadedSources,
            issues,
            rootsByPackId,
            overworld,
            declaredShards,
            pendingShards,
            loadedShardCount,
            validationMode);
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

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureShardsForDutyAndRoleCore(dutyKey, role, sourceId);
            matches = FindPackMatchesCore(dutyKey, role, variant, sourceId);
        }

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

        List<ContentPackEntry> matches;
        lock (_shardLock)
        {
            EnsureShardsForDutyAndRoleCore(dutyKey, role, sourceId);
            matches = FindPackMatchesCore(dutyKey, role, variant, sourceId);
        }

        var results = new List<ContentPackResolution>();
        foreach (var entry in matches)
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

    /// <summary>按角色获取已通过加载校验的全部条目（按需加载对应分片）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEntriesByRole(string role)
    {
        if (string.IsNullOrWhiteSpace(role))
            return [];
        lock (_shardLock)
        {
            EnsureShardsForRoleCore(role);
            return _entriesByRole.TryGetValue(role, out var bucket) ? bucket.ToArray() : [];
        }
    }

    /// <summary>按 (dutyKey, role) 获取已通过加载校验的全部条目（按需加载对应分片）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEntriesByDutyAndRole(string dutyKey, string role)
    {
        if (string.IsNullOrWhiteSpace(dutyKey) || string.IsNullOrWhiteSpace(role))
            return [];
        lock (_shardLock)
        {
            EnsureShardsForDutyAndRoleCore(dutyKey, role, sourceId: null);
            return _entriesByDutyAndRole.TryGetValue((dutyKey, role), out var bucket) ? bucket.ToArray() : [];
        }
    }

    /// <summary>按 territoryId 获取副本轴条目（territoryId 为 0 时返回全部；非 0 时包含未标注 territoryId 的通配条目）。</summary>
    public IReadOnlyList<ContentPackEntry> GetEncounterAxes(uint territoryId = 0u)
    {
        lock (_shardLock)
        {
            EnsureShardsMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.EncounterAxis)
                && (territoryId == 0u || d.TerritoryIds.Count == 0 || d.TerritoryIds.Contains(territoryId)));

            if (territoryId == 0u)
                return _entriesByRole.TryGetValue(ContentPackRoles.EncounterAxis, out var all) ? all.ToArray() : [];

            var hasExact = _encounterAxesByTerritory.TryGetValue(territoryId, out var exact) && exact.Count > 0;
            var hasWildcard = _encounterAxesWildcardTerritory.Count > 0;
            if (!hasExact)
                return hasWildcard ? _encounterAxesWildcardTerritory.ToArray() : [];
            if (!hasWildcard)
                return exact!.ToArray();
            var combined = new ContentPackEntry[exact!.Count + _encounterAxesWildcardTerritory.Count];
            exact.CopyTo(combined, 0);
            _encounterAxesWildcardTerritory.CopyTo(combined, exact.Count);
            return combined;
        }
    }

    /// <summary>按 (acrId, territoryId) 获取职业轴条目（territoryId 为 0 时返回该职业全部；非 0 时包含未标注 territoryId 的通配条目）。</summary>
    public IReadOnlyList<ContentPackEntry> GetJobAxes(string acrId, uint territoryId = 0u)
    {
        if (string.IsNullOrWhiteSpace(acrId))
            return [];
        lock (_shardLock)
        {
            EnsureShardsMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                && (d.AcrIds.Count == 0 || ContainsIgnoreCase(d.AcrIds, acrId))
                && (territoryId == 0u || d.TerritoryIds.Count == 0 || d.TerritoryIds.Contains(territoryId)));

            if (territoryId == 0u)
                return _jobAxesByAcr.TryGetValue(acrId, out var allForAcr) ? allForAcr.ToArray() : [];

            var hasExact = _jobAxesByAcrAndTerritory.TryGetValue((acrId, territoryId), out var exact) && exact.Count > 0;
            var hasWildcard = _jobAxesWildcardTerritoryByAcr.TryGetValue(acrId, out var wildcard) && wildcard.Count > 0;
            if (!hasExact)
                return hasWildcard ? wildcard!.ToArray() : [];
            if (!hasWildcard)
                return exact!.ToArray();
            var combined = new ContentPackEntry[exact!.Count + wildcard!.Count];
            exact.CopyTo(combined, 0);
            wildcard.CopyTo(combined, exact.Count);
            return combined;
        }
    }

    /// <summary>按相对路径（包内 <c>timeline/jobs/...</c>、<c>jobs/...</c> 或尾部子路径）查询唯一 jobScript 并复核路径与哈希。</summary>
    public bool TryResolveJobScriptByRelativePath(string relativePath, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(relativePath ?? string.Empty, ContentPackRoles.JobScript, relativePath, "unresolved");
        if (string.IsNullOrWhiteSpace(relativePath))
            return false;
        var normalized = relativePath.Replace('\\', '/').TrimStart('/');
        if (normalized.Length == 0)
            return false;

        ContentPackEntry? target = null;
        lock (_shardLock)
        {
            // 1) 优先查已加载索引（切换地图后目标分片已常驻时零额外读盘）。
            var matches = FindJobScriptMatchesCore(normalized);

            // 2) 未命中时从路径 /scripts/<slug>/ 提取 (acrId, slug) 仅加载匹配分片。
            if (matches is null)
            {
                TryExtractJobScriptHints(normalized, out var hintAcrId, out var hintSlug);
                if (hintAcrId is not null || hintSlug is not null)
                {
                    var loadedAny = EnsureShardsMatchingCore(d =>
                        ContainsIgnoreCase(d.Roles, ContentPackRoles.JobScript)
                        && (hintSlug is null
                            || (d.EncounterIds.Count == 0 && d.DutyKeys.Count == 0)
                            || ContainsIgnoreCase(d.EncounterIds, hintSlug)
                            || ContainsIgnoreCase(d.DutyKeys, hintSlug))
                        && (hintAcrId is null
                            || d.AcrIds.Count == 0
                            || ContainsIgnoreCase(d.AcrIds, hintAcrId)));
                    if (loadedAny)
                        matches = FindJobScriptMatchesCore(normalized);
                }
            }

            // 3) 若仍未命中（如非标准路径命名），兜底加载剩余 jobScript 分片后重试。
            if (matches is null && EnsureShardsForRoleCore(ContentPackRoles.JobScript))
                matches = FindJobScriptMatchesCore(normalized);

            if (matches is not null && matches.Count == 1)
                target = matches[0];
        }

        if (target is null)
            return false;

        if (!TryValidateEntry(target, out var absolutePath, out _))
            return false;
        resolution = new ContentPackResolution(ContentPackResolutionKind.Pack, target.DutyKey, target.Role, target.Variant, target.SourceId, target.PackId, target.RootAlias, target.Path, absolutePath, target, null);
        return true;
    }

    /// <summary>按 encounterId 查询副本轴（宿主旧加载器接线用；包内命中返回 Pack，否则 false）。</summary>
    public bool TryResolveEncounterAxis(string encounterId, out ContentPackResolution resolution)
    {
        resolution = ContentPackResolution.NotFound(encounterId, ContentPackRoles.EncounterAxis, encounterId, "unresolved");
        if (string.IsNullOrWhiteSpace(encounterId))
            return false;

        ContentPackEntry? entry;
        lock (_shardLock)
        {
            EnsureShardsMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.EncounterAxis)
                && (d.EncounterIds.Count == 0 || ContainsIgnoreCase(d.EncounterIds, encounterId)));
            if (!_encounterAxesByEncounterId.TryGetValue(encounterId, out var matches) || matches.Count != 1)
                return false;
            entry = matches[0];
        }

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

        ContentPackEntry? entry;
        lock (_shardLock)
        {
            EnsureShardsMatchingCore(d =>
                ContainsIgnoreCase(d.Roles, ContentPackRoles.JobAxis)
                && (d.EncounterIds.Count == 0 || ContainsIgnoreCase(d.EncounterIds, encounterId))
                && (d.AcrIds.Count == 0 || ContainsIgnoreCase(d.AcrIds, acrId)));
            if (!_jobAxesByEncounterAndAcr.TryGetValue((encounterId, acrId), out var matches) || matches.Count != 1)
                return false;
            entry = matches[0];
        }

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

        ContentPackEntry? entry;
        lock (_shardLock)
        {
            EnsureShardsForRoleCore(ContentPackRoles.FlowScript);
            if (!_flowScriptsByKey.TryGetValue(scriptKey, out var matches) || matches.Count != 1)
                return false;
            entry = matches[0];
        }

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

    private List<ContentPackEntry>? FindJobScriptMatchesCore(string normalized)
    {
        List<ContentPackEntry>? matches = null;
        if (_jobScriptsByPath.TryGetValue(normalized, out var byFull))
            matches = new List<ContentPackEntry>(byFull);
        if (_jobScriptsByTimelineRelativePath.TryGetValue(normalized, out var byTimeline))
        {
            if (matches is null)
            {
                matches = new List<ContentPackEntry>(byTimeline);
            }
            else
            {
                foreach (var entry in byTimeline)
                {
                    if (!matches.Contains(entry))
                        matches.Add(entry);
                }
            }
        }

        if (matches is null && _entriesByRole.TryGetValue(ContentPackRoles.JobScript, out var allScripts))
        {
            var suffix = "/" + normalized;
            foreach (var entry in allScripts)
            {
                if (entry.Path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                {
                    matches ??= [];
                    matches.Add(entry);
                }
            }
        }

        return matches;
    }

    private static void TryExtractJobScriptHints(string normalizedPath, out string? acrId, out string? slug)
    {
        acrId = null;
        slug = null;
        var segments = normalizedPath.Split('/', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < segments.Length; i++)
        {
            if (string.Equals(segments[i], "scripts", StringComparison.OrdinalIgnoreCase))
            {
                if (i > 0)
                    acrId = segments[i - 1];
                if (i + 1 < segments.Length - 1)
                    slug = segments[i + 1];
                return;
            }
        }
    }

    private List<ContentPackEntry> FindPackMatchesCore(string dutyKey, string role, string? variant, string? sourceId)
    {
        if (!_entriesByDutyAndRole.TryGetValue((dutyKey, role), out var bucket))
            return [];

        var hasVariant = !string.IsNullOrWhiteSpace(variant);
        var hasSourceId = !string.IsNullOrWhiteSpace(sourceId);
        var matches = new List<ContentPackEntry>(bucket.Count);
        foreach (var entry in bucket)
        {
            if (hasVariant && !string.Equals(entry.Variant, variant, StringComparison.OrdinalIgnoreCase))
                continue;
            if (hasSourceId && !string.Equals(entry.SourceId, sourceId, StringComparison.OrdinalIgnoreCase))
                continue;
            matches.Add(entry);
        }

        if (matches.Count <= 1)
            return matches;

        matches.Sort(static (left, right) =>
        {
            var cmp = StringComparer.OrdinalIgnoreCase.Compare(left.SourceId, right.SourceId);
            if (cmp != 0) return cmp;
            cmp = StringComparer.OrdinalIgnoreCase.Compare(left.PackId, right.PackId);
            if (cmp != 0) return cmp;
            cmp = StringComparer.OrdinalIgnoreCase.Compare(left.Variant, right.Variant);
            if (cmp != 0) return cmp;
            return StringComparer.Ordinal.Compare(left.Path, right.Path);
        });
        return matches;
    }

    private void EnsureAllShardsLoadedCore()
    {
        for (var i = 0; i < _pendingShards.Count; i++)
        {
            var pending = _pendingShards[i];
            if (!pending.IsLoaded)
                TryMaterializeShardCore(pending);
        }
    }

    private bool EnsureShardsForRoleCore(string role) =>
        EnsureShardsMatchingCore(d => ContainsIgnoreCase(d.Roles, role));

    private bool EnsureShardsForDutyAndRoleCore(string dutyKey, string role, string? sourceId) =>
        EnsureShardsMatchingCore(d =>
            ContainsIgnoreCase(d.Roles, role)
            && (d.DutyKeys.Count == 0 || ContainsIgnoreCase(d.DutyKeys, dutyKey))
            && (string.IsNullOrWhiteSpace(sourceId) || string.Equals(d.SourceId, sourceId, StringComparison.OrdinalIgnoreCase)));

    private bool EnsureShardsMatchingCore(Func<ContentPackShardDescriptor, bool> predicate)
    {
        var loadedAny = false;
        for (var i = 0; i < _pendingShards.Count; i++)
        {
            var pending = _pendingShards[i];
            if (pending.IsLoaded || !predicate(pending.Descriptor))
                continue;
            if (TryMaterializeShardCore(pending))
                loadedAny = true;
        }

        return loadedAny;
    }

    private bool TryMaterializeShardCore(PendingShard pending)
    {
        if (!ContentPackValidator.TryLoadAndValidateShard(
                pending.PackDirectory,
                pending.Roots,
                pending.Descriptor,
                pending.OverworldKeys,
                pending.RootContextEntries,
                verifyFiles: false,
                out var shardEntries,
                out _))
        {
            // 校验失败时不标记已加载，也不写入任何条目；文件在磁盘修复后无需重启或重写 pack.json 即可恢复。
            return false;
        }

        var accepted = new List<ContentPackEntry>(shardEntries.Count);
        for (var i = 0; i < shardEntries.Count; i++)
        {
            var entry = shardEntries[i];
            if (_loadedIdentityKeys.Add(IdentityKey(entry)))
                accepted.Add(entry);
        }

        if (accepted.Count > 0)
        {
            _entries.AddRange(accepted);
            BuildIndexes(accepted);
            _sortedEntriesSnapshot = null;
        }

        pending.IsLoaded = true;
        _loadedShardCount++;
        return true;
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

    private void BuildIndexes(IReadOnlyList<ContentPackEntry> entries)
    {
        const string TimelinePrefix = "timeline/";
        foreach (var entry in entries)
        {
            AddToBucket(_entriesByRole, entry.Role, entry);
            AddToBucket(_entriesByDutyAndRole, (entry.DutyKey, entry.Role), entry);

            switch (entry.Role)
            {
                case ContentPackRoles.EncounterAxis:
                {
                    var encounterId = entry.EncounterId ?? entry.Variant;
                    if (!string.IsNullOrWhiteSpace(encounterId))
                        AddToBucket(_encounterAxesByEncounterId, encounterId, entry);
                    if (entry.TerritoryId is { } tid && tid != 0u)
                        AddToBucket(_encounterAxesByTerritory, tid, entry);
                    else
                        _encounterAxesWildcardTerritory.Add(entry);
                    break;
                }
                case ContentPackRoles.JobAxis:
                {
                    if (!string.IsNullOrWhiteSpace(entry.AcrId))
                    {
                        if (!string.IsNullOrWhiteSpace(entry.EncounterId))
                            AddToBucket(_jobAxesByEncounterAndAcr, (entry.EncounterId, entry.AcrId), entry);
                        AddToBucket(_jobAxesByAcr, entry.AcrId, entry);
                        if (entry.TerritoryId is { } tid && tid != 0u)
                            AddToBucket(_jobAxesByAcrAndTerritory, (entry.AcrId, tid), entry);
                        else
                            AddToBucket(_jobAxesWildcardTerritoryByAcr, entry.AcrId, entry);
                    }
                    break;
                }
                case ContentPackRoles.FlowScript:
                {
                    if (!string.IsNullOrWhiteSpace(entry.ScriptKey))
                        AddToBucket(_flowScriptsByKey, entry.ScriptKey, entry);
                    if (!string.IsNullOrWhiteSpace(entry.Variant)
                        && !string.Equals(entry.Variant, entry.ScriptKey, StringComparison.OrdinalIgnoreCase))
                    {
                        AddToBucket(_flowScriptsByKey, entry.Variant, entry);
                    }
                    break;
                }
                case ContentPackRoles.JobScript:
                {
                    if (!string.IsNullOrWhiteSpace(entry.Path))
                    {
                        AddToBucket(_jobScriptsByPath, entry.Path, entry);
                        if (entry.Path.StartsWith(TimelinePrefix, StringComparison.OrdinalIgnoreCase))
                            AddToBucket(_jobScriptsByTimelineRelativePath, entry.Path[TimelinePrefix.Length..], entry);
                    }
                    break;
                }
            }
        }
    }

    private static string IdentityKey(ContentPackEntry entry) =>
        $"{entry.SourceId}\u0000{entry.DutyKey}\u0000{entry.Role}\u0000{entry.Variant}";

    private static int CompareCanonicalOrder(ContentPackEntry left, ContentPackEntry right)
    {
        var cmp = StringComparer.Ordinal.Compare(left.DutyKey, right.DutyKey);
        if (cmp != 0) return cmp;
        cmp = StringComparer.Ordinal.Compare(left.Role, right.Role);
        if (cmp != 0) return cmp;
        cmp = StringComparer.OrdinalIgnoreCase.Compare(left.Variant, right.Variant);
        if (cmp != 0) return cmp;
        cmp = StringComparer.OrdinalIgnoreCase.Compare(left.SourceId, right.SourceId);
        if (cmp != 0) return cmp;
        return StringComparer.Ordinal.Compare(left.Path, right.Path);
    }

    private static bool ContainsIgnoreCase(IReadOnlyList<string> list, string value)
    {
        for (var i = 0; i < list.Count; i++)
        {
            if (string.Equals(list[i], value, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }

    private static void AddToBucket<TKey>(Dictionary<TKey, List<ContentPackEntry>> map, TKey key, ContentPackEntry entry)
        where TKey : notnull
    {
        if (!map.TryGetValue(key, out var list))
        {
            list = [];
            map[key] = list;
        }

        list.Add(entry);
    }

    private sealed class IgnoreCasePairComparer : IEqualityComparer<(string Left, string Right)>
    {
        public static readonly IgnoreCasePairComparer Instance = new();

        public bool Equals((string Left, string Right) x, (string Left, string Right) y) =>
            StringComparer.OrdinalIgnoreCase.Equals(x.Left, y.Left)
            && StringComparer.OrdinalIgnoreCase.Equals(x.Right, y.Right);

        public int GetHashCode((string Left, string Right) obj) =>
            HashCode.Combine(
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Left),
                StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Right));
    }

    private sealed class IgnoreCaseStringUIntComparer : IEqualityComparer<(string Key, uint Id)>
    {
        public static readonly IgnoreCaseStringUIntComparer Instance = new();

        public bool Equals((string Key, uint Id) x, (string Key, uint Id) y) =>
            x.Id == y.Id && StringComparer.OrdinalIgnoreCase.Equals(x.Key, y.Key);

        public int GetHashCode((string Key, uint Id) obj) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(obj.Key), obj.Id);
    }
}
